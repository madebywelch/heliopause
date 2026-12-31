using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public enum MarineSpecies { Glassfin, Veilray, Ridgewhale }

    public struct MarineContact
    {
        public uint Id, Group;
        public MarineSpecies Species;
        public double East, North;
        public Vector3 Position, Forward, Up;
        public float Speed, Depth, Scale, Phase, Alarm, Hurt, Rest;
        public bool Feeding, Caring, Juvenile;
        // Wild school members always have a nonzero offset from their group.
        internal const uint ReleaseSlot=125;
        internal bool Placed => Id==Group && (Group&127)==ReleaseSlot;
        internal bool Stranded;
        internal Vector2 course;
        public string Name => Species switch
        {
            MarineSpecies.Glassfin=>"GLASSFIN",
            MarineSpecies.Veilray=>"VEILRAY",
            _=>"RIDGEWHALE"
        };
        public string Activity => Stranded?"STRANDED":Hurt>.4f?"INJURED":Alarm>.4f?"FLEEING":
            Caring?"ESCORTING":Feeding?"FILTER FEEDING":Rest>.65f?"DRIFTING":
            Species==MarineSpecies.Glassfin?"SCHOOLING":"CRUISING";

        // Local radii exclude the thin trailing edges of the fins.
        internal Vector3 Body => Scale*(Species switch
        {
            MarineSpecies.Glassfin=>new Vector3(.11f,.17f,.53f),
            MarineSpecies.Veilray=>new Vector3(1.43f,.24f,1.07f),
            _=>new Vector3(.87f,.88f,3.91f)
        });
    }

    public sealed partial class MarineField : IDisposable
    {
        internal const int Capacity=48;
        const int Cell=68;
        const float Reach=228, Tau=2*Mathf.PI;
        internal struct Swimmer
        {
            public MarineContact contact;
            public double homeX,homeZ;
            public Vector2 heading;
            public float exposure,y,offset,bank,climb,turn,avoid;
        }

        readonly Expedition game;
        readonly Swimmer[] animals=new Swimmer[Capacity];
        readonly SeaState waves=new();
        readonly MarineModels models=new();
        readonly Plane[] planes=new Plane[6];
        int world=-1,search;
        uint seed;
        int terrain;
        double east,north,eyeX,eyeZ;
        float height;
        Quaternion inverse;
        Vector3 current;
        bool disposed;

        public int Count { get; private set; }
        public int Rendered { get; private set; }
        public MarineContact this[int i] => (uint)i<(uint)Count ? animals[i].contact :
            throw new ArgumentOutOfRangeException(nameof(i));
        internal MarineField(Expedition owner) => game=owner;

        static Vector2 Direction(float angle) => new(Mathf.Sin(angle),Mathf.Cos(angle));
        static float Square(double x,double z) => (float)(x*x+z*z);
        static float Unit(uint h) => (h&65535)/65535f;
        static bool Bed(double x,double z,out float floor) => TryFloor(x,z,out floor);
        static float Room(MarineSpecies species) => species switch
        {
            MarineSpecies.Glassfin=>1.65f,MarineSpecies.Veilray=>3.95f,_=>8.8f
        };

        // The share of homes the light in the water can feed. A tenth of what
        // grows per km² and day against what the groups of that depth eat, each
        // taken at the shallow end of its band: 4.3 of 6.7 GJ where rays live,
        // 7.0 of 32.5 where whales do. Glassfin alone need less than grows.
        static float Fed(float column) => column>Room(MarineSpecies.Ridgewhale)?.21f:
            column>Room(MarineSpecies.Veilray)?.63f:1;

        // Bound the entire stroke, including banked wingtips and the fluke,
        // against the same water surface and floor triangles the ship uses.
        bool WaterColumn(in MarineContact animal,Vector2 heading,double x,double z,out float bottom,out float top)
        {
            float scale=animal.Scale;
            var side=new Vector2(heading.y,-heading.x);
            float low=float.NegativeInfinity,high=float.PositiveInfinity;
            void Limit(Vector2 offset,float margin)
            {
                double u=x+scale*offset.x,v=z+scale*offset.y;
                if(!TryFloor(u,v,out float ground)) { low=float.PositiveInfinity; return; }
                var here=new Vector3((float)(u-east),0,(float)(v-north));
                low=Mathf.Max(low,ground+margin*scale);
                high=Mathf.Min(high,waves.Surface(here)-OpenOcean.Draft-margin*scale);
            }
            switch(animal.Species)
            {
                case MarineSpecies.Glassfin:
                    Limit(default,.35f);
                    break;
                case MarineSpecies.Veilray:
                    Limit(default,.5f);
                    Limit(1.74f*side-.59f*heading,1.14f);
                    Limit(-1.74f*side-.59f*heading,1.14f);
                    Limit(-2.18f*heading,.57f);
                    break;
                default:
                    Limit(default,1.32f);
                    Limit(3.3f*heading,1.36f);
                    Limit(-3.8f*heading,1.93f);
                    Limit(2*side,1.4f);
                    Limit(-2*side,1.4f);
                    break;
            }
            bottom=low+.14f;
            top=high-.1f;
            return top>bottom;
        }

        // Visit the centre first, then expand through the surrounding rings.
        // A reef's home and inhabitants are functions of the world seed alone.
        void Populate(int index)
        {
            int ring=((int)Mathf.Sqrt(index)+1)/2;
            int dx=0,dz=0;
            if(ring>0)
            {
                int k=index-(2*ring-1)*(2*ring-1), leg=k/(2*ring), j=k%(2*ring)-ring;
                dx=leg switch {0=>j,1=>ring,2=>-j,_=>-ring};
                dz=leg switch {0=>-ring,1=>j,2=>ring,_=>-j};
            }
            int cx=(int)Math.Floor(eyeX/Cell+.5)+dx,cz=(int)Math.Floor(eyeZ/Cell+.5)+dz;
            uint group=SiteSeed(world,cx,cz);
            double x=(double)cx*Cell+42*(Unit(group)-.5f);
            double z=(double)cz*Cell+42*(Unit(group>>16)-.5f);
            if(Square(x-eyeX,z-eyeZ)>Reach*Reach || !Bed(x,z,out float bed)) return;
            float column=-OpenOcean.Draft-bed;
            if(column<Room(MarineSpecies.Glassfin) || Unit(SiteSeed(world,cx-877,cz+263))>=Fed(column)) return;
            for(int i=0;i<Count;i++) if(animals[i].contact.Group==group) return;
            uint key=SiteSeed(world,cz+531,cx-309);
            float trait=Unit(key);
            var species=column>Room(MarineSpecies.Ridgewhale) && trait>.74f?MarineSpecies.Ridgewhale:
                column>Room(MarineSpecies.Veilray) && trait>.34f?MarineSpecies.Veilray:MarineSpecies.Glassfin;
            int size=species switch {MarineSpecies.Glassfin=>5+(int)(key%3), MarineSpecies.Veilray=>2, _=>1+(int)(key%2)};
            float space=species switch {MarineSpecies.Glassfin=>1.35f, MarineSpecies.Veilray=>4.4f, _=>8.4f};
            var heading=Direction(Unit(key>>16)*Tau);
            var side=new Vector2(heading.y,-heading.x);
            for(int j=0;j<size && Count<Capacity;j++)
            {
                uint id=unchecked(group+0xa511e9b3u+0x9e3779b9u*(uint)j);
                var p=space*(side*((j+1)/2*(j%2==0?1:-1))-heading*(j*.54f));
                double tx=x+p.x,tz=z+p.y;
                if(!Bed(tx,tz,out float bottom) || -bottom-OpenOcean.Draft<Room(species) ||
                    OverlapsRock(tx,tz,space*.48f)) continue;
                if(height<7 && Square(tx-east,tz-north)<(Kestrel.Active?324:145)) continue;
                bool young=j>0 && (species==MarineSpecies.Ridgewhale || Unit(id>>16)<.30f);
                var contact=new MarineContact
                {
                    Id=id,Group=group,Species=species,East=tx,North=tz,
                    Scale=(young?.66f:1f)*Mathf.Lerp(.91f,1.07f,Unit(id)),
                    Phase=Tau*Unit(id>>16), Juvenile=young
                };
                if(!WaterColumn(contact,heading,tx,tz,out float deep,out float shallow)) continue;
                animals[Count++]=new Swimmer
                {
                    homeX=x,homeZ=z, heading=heading, contact=contact,
                    offset=contact.Phase, turn=(group&1)==0?1:-1,
                    y=Mathf.Clamp(Mathf.Max(bottom*.56f,-Room(species)*.84f),deep,shallow)
                };
            }
        }

        void Move(int index,float dt)
        {
            ref var a=ref animals[index];
            ref var p=ref a.contact;
            var body=p.Body;
            var toHome=new Vector2((float)(a.homeX-p.East),(float)(a.homeZ-p.North));
            var ship=new Vector2((float)(p.East-east),(float)(p.North-north));
            var toShip=new Vector3(ship.x,a.y-height,ship.y);
            var distance=toShip.magnitude;
            float danger=Mathf.Max(game.Output,Mathf.Clamp01(game.Local.Velocity.magnitude/10));
            float hullRadius=Kestrel.Active?14:9;
            float warning=1-Mathf.InverseLerp(hullRadius+body.z,hullRadius+9+danger*38,distance);
            var swimmer=ship-game.weather.GroundObserver;
            if(game.Outside) warning=Mathf.Max(warning,1-Mathf.InverseLerp(2,9,swimmer.magnitude));
            var escape=game.Outside && swimmer.sqrMagnitude<ship.sqrMagnitude?swimmer:ship;
            game.Crew?.Get<CrewMarine>()?.Alert(p,a.y,ref warning,ref escape);
            p.Alarm=Mathf.MoveTowards(p.Alarm,warning,dt*(warning>p.Alarm?3:.34f));
            p.Hurt=Mathf.Max(0,p.Hurt-dt*.35f);
            float cycle=(float)(game.EcologyTime*.13%Tau)+Unit(p.Group)*Tau;
            p.Rest=(1-p.Alarm)*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.72f,.96f,Mathf.Sin(cycle)));
            p.Feeding=p.Alarm<.15f && p.Rest<.1f && Mathf.Cos(cycle)>.43f;
            p.Caring=false;
            var goal=toHome*.064f+new Vector2(toHome.y,-toHome.x)*(.083f*a.turn);
            goal+=Direction(cycle*a.turn+a.offset*.16f)*.76f;
            Vector2 separation=default;
            for(int i=0;i<Count;i++)
            {
                if(i==index) continue;
                ref var peer=ref animals[i];
                ref var q=ref peer.contact;
                var delta=new Vector2((float)(q.East-p.East),(float)(q.North-p.North));
                float d2=delta.sqrMagnitude;
                if(d2>16*16) continue;
                float apart=Mathf.Max(body.x+q.Body.x,body.z+q.Body.z)*1.2f;
                if(d2<apart*apart && Mathf.Abs(peer.y-a.y)<1+body.y+q.Body.y)
                    separation-=delta*(apart*apart/Mathf.Max(.04f,d2)-1);
                if(q.Group!=p.Group) continue;
                if(q.Juvenile && !p.Juvenile && p.Alarm<.2f && d2>apart*apart*1.4f)
                {
                    p.Caring=true;
                    goal+=delta*.13f;
                }
                goal+=peer.heading*.34f+delta*.08f;
            }
            goal+=Vector2.ClampMagnitude(separation,4);
            if(p.Alarm>0) goal+=escape.normalized*(p.Alarm*5);
            float pace=p.Species switch {MarineSpecies.Glassfin=>1.2f,MarineSpecies.Veilray=>1.54f,_=>2.38f};
            pace*=Mathf.Lerp(1,.15f,p.Rest)*(p.Feeding?.63f:1)*(1+2.7f*p.Alarm);
            var forward=a.heading;
            var look=forward*(body.z+1+.85f*pace);
            a.avoid=Mathf.Max(0,a.avoid-dt);
            if(a.avoid>0 || !Bed(p.East+look.x,p.North+look.y,out float ahead) || ahead>Mathf.Min(-1, a.y-body.y-.43f))
            {
                goal=new Vector2(forward.y,-forward.x)*a.turn-forward*.37f;
                pace*=.45f;
            }
            float maxTurn=170/(.73f+body.z);
            float steer=Mathf.Clamp(Vector2.SignedAngle(forward,goal),-maxTurn*dt,maxTurn*dt);
            float angle=Mathf.Atan2(forward.x,forward.y)-steer*Mathf.Deg2Rad;
            a.heading=Direction(angle);
            a.bank=Mathf.MoveTowards(a.bank,Mathf.Clamp(steer/Mathf.Max(.0001f,dt)*.26f,-22,22),dt*70);
            var velocity=a.heading*pace+new Vector2(current.x,current.z)*.63f;
            double tx=p.East+velocity.x*dt,tz=p.North+velocity.y*dt;
            bool open=WaterColumn(p,a.heading,tx,tz,out float deep,out float shallow) &&
                !OverlapsRock(tx,tz,Mathf.Max(body.z,body.x));
            if(open)
            {
                p.East=tx;p.North=tz;
                p.course=velocity.normalized;
            }
            else
            {
                velocity=Vector2.zero;
                // A turning ray may no longer fit its wings through a channel.
                // Turn back into open water without crossing the shoal.
                a.avoid=.85f;
                if(!WaterColumn(p,a.heading,p.East,p.North,out deep,out shallow))
                {
                    a.heading=forward;
                    a.turn=-a.turn;
                    if(!WaterColumn(p,forward,p.East,p.North,out deep,out shallow))
                    {
                        if(!Bed(p.East,p.North,out float floor)) return;
                        deep=shallow=Mathf.Max(floor+body.y+.1f,shallow);
                    }
                }
            }
            float top=waves.Surface(new Vector3((float)(p.East-east),0,(float)(p.North-north)))-OpenOcean.Draft;
            float target=-Room(p.Species)*(.81f+.32f*Mathf.Sin(cycle+a.offset*.4f)+p.Alarm*.65f);
            if(p.Species==MarineSpecies.Veilray && p.Feeding) target=Mathf.Max(-8.5f,deep+.52f);
            float wanted=Mathf.Clamp(target,deep,shallow);
            float old=a.y;
            a.y=Mathf.Clamp(Mathf.MoveTowards(old,wanted,dt*(.52f+2.6f*p.Alarm)),deep,shallow);
            // A pressure wave can arrive before the animal has time to steer.
            // Dive below the keel and carry the alert through the next stroke.
            if(distance<hullRadius+body.z+3 && height<4)
            {
                var local=inverse*new Vector3((float)(p.East-east),a.y-height,(float)(p.North-north));
                var span=inverse*new Vector3(a.heading.x,0,a.heading.y)*(body.z*.73f);
                float radius=Mathf.Max(body.x,body.y)+.18f;
                foreach(var hull in HullSweep.Hull)
                {
                    if(hull.SqrDistance(local)>radius*radius && hull.SqrDistance(local+span)>radius*radius &&
                        hull.SqrDistance(local-span)>radius*radius) continue;
                    a.y=Mathf.Max(deep,Mathf.Min(a.y,height-1.35f-radius));
                    p.Alarm=1;
                    if(game.Local.Velocity.sqrMagnitude>9) p.Hurt=1;
                    break;
                }
            }
            a.climb=Mathf.MoveTowards(a.climb,Mathf.Clamp((a.y-old)/dt,-pace*.27f,pace*.27f),dt*1.2f);
            p.Depth=top-a.y;
            p.Speed=Mathf.Sqrt(velocity.sqrMagnitude+a.climb*a.climb);
            p.Phase=(p.Phase+dt*(1.6f+4.85f*pace/(.71f+body.z)))%Tau;
        }

        public void Tick(float dt,bool draw=true)
        {
            draw&=SystemInfo.supportsInstancing;
            if(disposed) return;
            if(game.InOrbit || game.Route.Active || game.OverGround>270 || game.Lost)
            {
                Count=Rendered=search=0;
                world=-1;
                models.Hide();
                return;
            }
            east=game.Latitude*Radius;north=game.SurfaceAngle*Radius;
            height=game.Local.Position.y;
            var observer=game.weather.GroundObserver;
            double x=east+observer.x,z=north+observer.y;
            if(world!=World || seed!=Seed(World) || terrain!=ReliefMap.Revision || Square(x-eyeX,z-eyeZ)>Reach*Reach)
            {
                Count=search=0;
                world=World;
                seed=Seed(World); terrain=ReliefMap.Revision;
            }
            eyeX=x;eyeZ=z;
            inverse=Quaternion.Inverse(game.Rotation);
            if(dt>0 && float.IsFinite(dt) && game.Crew?.Get<CrewMarine>()?.Follow(this,dt)!=true)
            {
                dt=Mathf.Min(dt,.1f);
                bool wild=HasSeaLife(world);
                if(HasSea(world) && (wild || Count>0))
                {
                    waves.Sample(east,north,game.weather.Airflow,game.weather.Airflow.SeaTime);
                    current=OceanCurrent.Sample(world,game.Latitude,game.SurfaceAngle,game.weather.Airflow.SeaTime);
                }
                for(int i=Count-1;i>=0;i--)
                {
                    ref var a=ref animals[i];
                    ref var p=ref a.contact;
                    if(Square(p.East-x,p.North-z)>Reach*Reach || !Bed(p.East,p.North,out var floor) ||
                        (!p.Placed && (!wild || floor>-.85f)))
                    {
                        a=animals[--Count];
                        continue;
                    }
                    if(!p.Placed || (!p.Stranded && wild)) continue;
                    a.exposure+=dt/(!HasAir(world)?15f:p.Stranded?60f:300f);
                    if(a.exposure>=1) { a=animals[--Count]; continue; }
                    if(p.Stranded)
                    {
                        p.Phase=(p.Phase+dt*6*(1-a.exposure))%Tau;
                        a.bank=12*Mathf.Sin(p.Phase)*(1-a.exposure);
                        a.y=floor+p.Body.y;
                    }
                    p.Hurt=.5f+.5f*a.exposure;
                }
                if(wild)
                    for(int j=0;j<2;j++) { Populate(search);search=(search+1)%49; }
                for(int i=0;i<Count;i++) if(!animals[i].contact.Stranded) Move(i,dt);
            }
            Rendered=0;
            if(draw) GeometryUtility.CalculateFrustumPlanes(game.eyes,planes);
            for(int i=0;i<Count;i++)
            {
                ref var a=ref animals[i];
                ref var p=ref a.contact;
                p.Position=inverse*new Vector3((float)(p.East-east),a.y-height,(float)(p.North-north));
                var forward=new Vector3(a.heading.x,a.climb/Mathf.Max(.6f,p.Speed),a.heading.y).normalized;
                p.Forward=inverse*forward;
                p.Up=inverse*(Quaternion.AngleAxis(a.bank,forward)*Vector3.ProjectOnPlane(Vector3.up,forward).normalized);
                if(!draw || (p.Position-game.eyes.transform.position).sqrMagnitude>100*100 ||
                    !GeometryUtility.TestPlanesAABB(planes,new Bounds(p.Position,Vector3.one*(2.7f*p.Body.magnitude)))) continue;
                models.Draw(p);
                Rendered++;
            }
            if(draw) models.Flush(game,waves);
        }

        public void Dispose()
        {
            disposed=true;
            Count=0;
            models.Dispose();
        }
    }
}
