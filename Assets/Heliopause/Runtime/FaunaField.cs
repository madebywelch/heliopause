using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public struct FaunaContact
    {
        public uint Id, Herd;
        public int Rank;
        public bool Sentinel, Running, Watching, Regrouping, Feeding;
        public string FeedingOn;
        public Vector2 Alert, Plant, Direction;
        public float Vigilance, Attention;
        public int Species;
        public string Name => Species==0 ? "REEDHART" : "SAILBACK";
        public float Stride => Scale*(Species==0?1.55f:1.8f);
        public double East, North;
        public Vector3 Position, Forward, Normal;
        public float Scale, Speed, Graze, Alarm, Phase;
    }

    // The simulation lives in the same arc metres as IslandStream. Only the
    // published poses are transformed back into the moving ship's frame.
    public sealed partial class FaunaField : IDisposable
    {
        public const int Capacity=24;
        const int Side=128;
        const float Range=250;
        const float Tau=2*Mathf.PI;

        struct Animal
        {
            public FaunaContact pose;
            public double homeX,homeZ;
            public Vector3 slope;
            public float ground,heading;
            public Herd.Member member;
            public Forage forage;
            public Trail trail;
        }

        readonly Expedition game;
        readonly Herd herd=new();
        readonly FloraField flora;
        readonly FaunaModels models=new();
        readonly Animal[] animals=new Animal[Capacity];
        readonly Plane[] planes=new Plane[6];
        readonly Collider[] obstacles=new Collider[12];
        readonly MeshCollider shelf,ledges,cliffs;
        public LifeDetector Detector { get; }=new();
        public int Count { get; private set; }
        public int Detours { get; private set; }
        public int Rendered { get; private set; }
        public FaunaContact this[int index] => (uint)index<(uint)Count
            ? animals[index].pose : throw new ArgumentOutOfRangeException(nameof(index));

        int world=-1,search,first;
        uint seed;
        double east,north,eyeX,eyeZ;
        float height,avoid;
        Vector3 pilot;
        Quaternion inverse;
        bool walking,disposed;
        Vector3 velocity,previousShelf;
        Quaternion previousTurn;

        public FaunaField(Expedition game)
        {
            this.game=game;
            flora=game.weather.GetComponent<FloraField>();
            for(int i=0;i<Capacity;i++) animals[i].trail=new Trail();
            var home=game.weather.landscape.Find("Basalt shelf");
            shelf=home.Find("Tide pools").GetComponent<MeshCollider>();
            ledges=home.Find("Lava benches").GetComponent<MeshCollider>();
            cliffs=home.Find("Fractured basalt").GetComponent<MeshCollider>();
        }

        static float Sample(ref uint state)
        {
            state^=state<<13;
            state^=state>>17;
            state^=state<<5;
            return (state>>8)*(1f/16777216);
        }

        static float DistanceSq(double x,double z) => (float)(x*x+z*z);
        static Vector2 Bearing(float angle) => new(Mathf.Sin(angle),Mathf.Cos(angle));
        static float Angle(Vector2 direction) => Mathf.Atan2(direction.x,direction.y);
        Vector3 Relative(double x,double z,float y) => new((float)(x-east),y-height,(float)(z-north));

        // On the home shelf, 4 m atlas samples miss the irregular rock mesh
        // under the feet. Elsewhere TryFloor uses the exact streamed triangle.
        bool Floor(double x,double z,out float y)
        {
            if(world!=0 || x*x+z*z>=ShelfRadius*ShelfRadius) return TryFloor(x,z,out y);
            var t=shelf.transform;
            // Weather can rotate the terrain after the last physics step.
            // Only publish that transform to PhysX when the frame changes.
            if(t.position!=previousShelf || t.rotation!=previousTurn)
            {
                Physics.SyncTransforms();
                previousShelf=t.position;
                previousTurn=t.rotation;
            }
            var ray=new Ray(t.TransformPoint((float)x,70,(float)z),-t.up);
            y=0;
            if(!shelf.Raycast(ray,out var hit,73)) return false;
            y=70-hit.distance;
            return true;
        }

        bool Support(double x,double z,out float y,out Vector3 slope)
        {
            slope=Vector3.up;
            const float span=.54f;
            if(!Floor(x,z,out y) || y+OpenOcean.Draft<Waterline(x,z)+.22f ||
                !Floor(x-span,z,out float left) || !Floor(x+span,z,out float right) ||
                !Floor(x,z-span,out float back) || !Floor(x,z+span,out float front)) return false;
            slope=new Vector3(left-right,2*span,back-front).normalized;
            return slope.y>.92f && Mathf.Abs(left+right-2*y)<.14f &&
                Mathf.Abs(front+back-2*y)<.14f;
        }

        bool Blocked(double x,double z,float ground,float scale,float prior=float.MaxValue)
        {
            var offset=Relative(x,z,ground);
            // If the craft overtook the herd, allow the animals to move
            // outward even while they are inside the normal stand-off radius.
            if(offset.sqrMagnitude<10*10 && offset.sqrMagnitude<=prior) return true;
            if(OverlapsRock(x,z,1.55f*scale)) return true;
            bool home=world==0 && x*x+z*z<ShelfRadius*ShelfRadius;
            if(!home && DistanceSq(x-eyeX,z-eyeZ)>56*56) return false;
            // Include the full sweep of a grazing muzzle and an extended
            // stride, without excluding paths above buried basalt.
            int count=Physics.OverlapBoxNonAlloc(inverse*(offset+Vector3.up*(.94f*scale)),
                new Vector3(1.62f,.95f,1.62f)*scale,obstacles,inverse,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var c=obstacles[i];
                if(c==ledges || c==cliffs || c.TryGetComponent<FloraTrunk>(out _)) return true;
            }
            return count==obstacles.Length;
        }

        bool Occupied(double x,double z,uint id,float space)
        {
            for(int i=0;i<Count;i++)
            {
                ref var p=ref animals[i].pose;
                if(p.Id!=id && DistanceSq(x-p.East,z-p.North)<space*space) return true;
            }
            return false;
        }

        // Revisit one fixed patch each tick. Never seed from camera position,
        // and defer a patch while its ground or rock footprints are streaming.
        void Populate(int i,int j)
        {
            uint group=SiteSeed(world,i,j)^0xb3ed46afu;
            int size=2+(int)(group&1);
            uint state=group|1;
            double cx=i*(double)Side+76*(Sample(ref state)-.5f);
            double cz=j*(double)Side+76*(Sample(ref state)-.5f);
            if(i==0 && j==0)
            {
                // The landing basin has a sheltered strip of forage between
                // the approach pad and the first dyke.
                cx=(world==0?7:1)+2*Sample(ref state);
                cz=(world==0?13.3f:16)+3*Sample(ref state);
                size=3;
            }
            if(DistanceSq(cx-eyeX,cz-eyeZ)>(Range+16)*(Range+16)) return;
            for(int slot=0;slot<size && Count<Capacity;slot++)
            {
                uint id=unchecked(group+0x9e3779b9u*(uint)slot);
                if(id==0) id=1;
                bool present=false;
                for(int k=0;k<Count;k++) if(animals[k].pose.Id==id) { present=true; break; }
                if(present) continue;
                uint rng=id;
                float scale=.80f+.27f*Sample(ref rng);
                for(int trial=0;trial<9;trial++)
                {
                    float spread=1+trial*3;
                    double x=cx+(slot-1)*5.6f+spread*(Sample(ref rng)-.5f);
                    double z=cz+(slot==1?3.8f:0)+spread*(Sample(ref rng)-.5f);
                    if(DistanceSq(x-eyeX,z-eyeZ)>Range*Range || Occupied(x,z,id,4) ||
                        !Support(x,z,out float y,out var normal) || Blocked(x,z,y,scale)) continue;
                    var food=Habitat.Sample(x,z,y,normal);
                    if(food.Wind>.68f || y>72 || (world==0
                        ? food.Grass<.19f || food.Moisture<.44f
                        : food.Soil<.22f && food.Cracks<.46f)) continue;
                    float bearing=(Sample(ref rng)-.5f)*Tau;
                    var member=Herd.Family(group,world,slot);
                    var trail=animals[Count].trail;
                    trail.Clear();
                    trail.duration=trail.attempt=0;
                    animals[Count++]=new Animal {
                        pose=new FaunaContact{ Id=id,Herd=group,Rank=slot,Species=world,East=x,North=z,Scale=scale,
                            Phase=Sample(ref rng)*Tau,Direction=Bearing(bearing),Sentinel=member.Sentinel },
                        homeX=x,homeZ=z,ground=y,slope=normal,heading=bearing,member=member,trail=trail
                    };
                    break;
                }
            }
        }

        bool Free(in FaunaContact p,double x,double z,float clearance,out float y,out Vector3 slope)
        {
            return Support(x,z,out y,out slope) && !Occupied(x,z,p.Id,3.2f) &&
                !Blocked(x,z,y,p.Scale,clearance);
        }

        Vector2 Danger(in Animal a)
        {
            ref readonly var p=ref a.pose;
            var hull=Relative(p.East,p.North,a.ground);
            var threat=hull;
            // Run across a low flight path instead of racing down it. Only
            // project forward, so a departing ship stops displacing herds.
            if(velocity.sqrMagnitude>4)
            {
                float time=Mathf.Clamp(Vector3.Dot(hull,velocity)/velocity.sqrMagnitude,0,2.5f);
                threat-=velocity*time;
                if(time>0 && threat.x*threat.x+threat.z*threat.z<.01f)
                    threat+=new Vector3(velocity.z,0,-velocity.x).normalized;
            }
            bool flee=threat.sqrMagnitude<avoid*avoid;
            if(walking)
            {
                var walker=hull-pilot;
                if(walker.sqrMagnitude<a.member.AlertRadius*a.member.AlertRadius && (!flee || walker.sqrMagnitude<threat.sqrMagnitude))
                {
                    threat=walker;
                    flee=true;
                }
            }
            return flee?new Vector2(threat.x,threat.z).normalized:Vector2.zero;
        }

        void Move(int index,float dt)
        {
            ref var a=ref animals[index];
            ref var p=ref a.pose;
            ref var state=ref a.member;
            var home=new Vector2((float)(a.homeX-p.East),(float)(a.homeZ-p.North));
            Vector2 plant=default;
            bool food=p.Alert==Vector2.zero && state.WantsFood &&
                a.forage.TryGoal(flora,this,index,dt,out plant,a.ground,a.slope);
            herd.Steer(ref state,this,index,dt,home,p.Alert,food,plant);
            p.Sentinel=state.Sentinel;
            p.Watching=state.Watching;
            p.Running=state.Running;
            p.Regrouping=state.Regrouping;
            p.Alarm=Mathf.MoveTowards(p.Alarm,state.Alarm,dt*(p.Running?4:.7f));
            p.Vigilance=Mathf.MoveTowards(p.Vigilance,p.Watching || p.Running?1:0,
                dt*(p.Watching || p.Running?4.2f:1.42f));

            float clearance=Relative(p.East,p.North,a.ground).sqrMagnitude;
            var route=Navigate(ref a,state.Goal,dt,clearance);
            bool advancing=route.sqrMagnitude>.001f && state.Pace>0;
            var aim=advancing?route:state.Facing;
            float angle=aim.sqrMagnitude<.0001f?0:
                Mathf.DeltaAngle(a.heading*Mathf.Rad2Deg,Angle(aim)*Mathf.Rad2Deg)*Mathf.Deg2Rad;
            float turn=dt*(p.Running?5.6f:2.1f);
            a.heading+=Mathf.Clamp(angle,-turn,turn);
            p.Direction=Bearing(a.heading);
            // At a wall the animal has no turning radius. Pivot first;
            // moving along the old heading would invalidate every new route.
            if(Mathf.Abs(angle)<=turn+.02f) a.trail.pivot=false;
            float pace=advancing && !a.trail.pivot?state.Pace*p.Scale*Mathf.Max(0,Mathf.Cos(angle)):0;
            p.Speed=Mathf.MoveTowards(p.Speed,pace,dt*(p.Running?10:3));
            var step=p.Direction*Mathf.Min(dt*p.Speed,advancing?route.magnitude:float.MaxValue);
            if(p.Speed>0)
            {
                double x=p.East+step.x,z=p.North+step.y;
                // A long frame must not carry the body across a rock lip
                // between two individually clear foot placements.
                if((step.sqrMagnitude<=.15f*.15f || Passage(in p,step*.5f,clearance)) &&
                    Free(in p,x,z,clearance,out float y,out var normal))
                {
                    p.East=x;
                    p.North=z;
                    a.ground=y;
                    a.slope=normal;
                    p.Phase=(p.Phase+step.magnitude*Tau/p.Stride)%Tau;
                    plant-=step;
                }
                else
                {
                    p.Speed=0;
                    if(!a.trail.pivot)
                    {
                        a.trail.Clear();
                        a.trail.pivot=true;
                        a.trail.block=p.Direction;
                        a.trail.avoid=.65f;
                    }
                }
            }

            bool feeding=food && state.Feeding && !p.Running && p.Speed<.10f &&
                Vector2.Dot(p.Direction,plant.normalized)>.95f;
            if(feeding && p.Graze>=.80f) a.forage.Bite();
            if(!feeding && (p.Feeding || !state.WantsFood)) a.forage.Reject();
            p.Feeding=feeding;
            p.FeedingOn=feeding?a.forage.PlantName:null;
            p.Plant=feeding?plant:Vector2.zero;
            p.Graze=Mathf.MoveTowards(p.Graze,feeding?1:0,dt*(p.Running?5:1.4f));
            var right=new Vector2(p.Direction.y,-p.Direction.x);
            p.Attention=Mathf.MoveTowards(p.Attention,
                Vector2.Dot(right,feeding?plant.normalized:-p.Alert),dt*4);
        }

        void Remove(int i)
        {
            var spare=animals[i].trail;
            animals[i].forage.Reject();
            animals[i]=animals[--Count];
            animals[Count]=new Animal{trail=spare};
        }

        void Clear()
        {
            while(Count>0) Remove(Count-1);
            herd.Reset();
            Detours=Rendered=search=first=0;
            world=-1;
            Detector.Reset();
        }

        public void Tick(float dt,bool draw=true)
        {
            if(disposed) return;
            if(game.InOrbit || game.Route.Active || game.Altitude>Range+120 || game.Lost)
            {
                if(world!=-1) Clear();
                if(dt>0) Detector.Tick(game,this,dt);
                return;
            }
            east=game.Latitude*Radius;
            north=game.SurfaceAngle*Radius;
            var observer=game.weather.GroundObserver;
            double x=east+observer.x,z=north+observer.y;
            if(world!=World || seed!=Seed(World) || DistanceSq(x-eyeX,z-eyeZ)>Range*Range)
            {
                if(world!=-1) Clear();
                seed=Seed(World);
                world=World;
            }
            eyeX=x;
            eyeZ=z;
            height=game.Local.Position.y;
            var rotation=game.Rotation;
            inverse=Quaternion.Inverse(rotation);
            walking=game.Outside;
            pilot=rotation*game.transform.position;
            velocity=game.Local.Velocity;
            avoid=game.Output>.01f || velocity.sqrMagnitude>1?
                12+42*game.Output+Mathf.Min(22,velocity.magnitude):0;
            dt=Mathf.Min(dt,.1f);
            if(dt>0)
            {
                for(int i=Count-1;i>=0;i--)
                {
                    ref var p=ref animals[i].pose;
                    if(DistanceSq(p.East-x,p.North-z)>(Range+8)*(Range+8))
                        Remove(i);
                }
                int cellX=(int)Math.Floor(x/Side+.5),cellZ=(int)Math.Floor(z/Side+.5);
                int k=(search+12)%25;
                Populate(cellX+k%5-2,cellZ+k/5-2);
                search=(search+1)%25;
                searches=2;
                flora?.AdvanceForage(dt);
                for(int i=0;i<Count;i++) animals[i].pose.Alert=Danger(in animals[i]);
                herd.Prepare(this,dt);
                // Rotate the first planning slot when several members need
                // the shared search in the same frame.
                for(int i=0;i<Count;i++) Move((first+i)%Count,dt);
                if(Count>0) first=(first+2)%Count;
            }
            if(draw) GeometryUtility.CalculateFrustumPlanes(game.eyes,planes);
            Rendered=0;
            int detailed=0;
            var camera=game.eyes.transform.position;
            for(int i=0;i<Count;i++)
            {
                ref var animal=ref animals[i];
                ref var p=ref animal.pose;
                p.Position=inverse*Relative(p.East,p.North,animal.ground);
                p.Normal=inverse*animal.slope;
                var dir=Bearing(animal.heading);
                p.Forward=inverse*Vector3.ProjectOnPlane(new Vector3(dir.x,0,dir.y),animal.slope).normalized;
                if(!draw) continue;
                float distance=(p.Position-camera).sqrMagnitude;
                if(distance>Range*Range ||
                    !GeometryUtility.TestPlanesAABB(planes,new Bounds(p.Position+p.Normal*.87f,Vector3.one*4))) continue;
                bool near=distance<54*54 && detailed<8;
                if(near) detailed++;
                models.Draw(in p,near);
                Rendered++;
            }
            if(draw) models.Flush();
            if(dt>0) Detector.Tick(game,this,dt);
        }

        public void Dispose()
        {
            if(disposed) return;
            Clear();
            models.Dispose();
            disposed=true;
        }
    }
}
