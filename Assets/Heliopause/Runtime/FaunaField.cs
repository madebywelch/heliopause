using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public struct FaunaContact
    {
        public uint Id, Herd;
        public int Rank, FamilySize;
        public FaunaAge Age;
        public FaunaRole Role;
        public float AgeYears, LifespanYears, Maturity, Boldness, Vitality, PaceFactor;
        internal double Born;
        internal float FullScale;
        public HuntPhase Hunt;
        public float Hunger, Stamina, Pounce;
        public uint Quarry;
        public bool Predator => Species==FaunaPopulation.Riftstalker;
        public int BodyPlan => FaunaPopulation.BodyPlan(Species);
        public bool Sentinel, Running, Watching, Regrouping, Feeding;
        public bool Dead;
        public float DeathTime, Clearance;
        public Vector2 Impact;
        public string FeedingOn;
        public Vector2 Alert, Plant, Direction;
        public float Vigilance, Attention;
        public Vector2 Travel;
        public float Side, Reverse, Turn, TurnRate, Rest;
        public Vector4 Soles;
        public Vector2[] Scuffs;
        public Vector2 RearSoles;
        public int Species;
        public string Name => Species switch {
            0=>"REEDHART",1=>"SAILBACK",2=>"TIDECROWN",3=>"FROSTBACK",
            FaunaPopulation.Riftstalker=>"RIFTSTALKER",
            _=>throw new ArgumentOutOfRangeException(nameof(Species))
        };
        // A hunter closing on prey takes long, slow steps from a crouch.
        public float Stride => Scale*(FaunaModels.Build(Species).Stride+(Predator?.42f*Vigilance:0));
        public double East, North;
        public Vector3 Position, Forward, Normal;
        public float Scale, Speed, Graze, Alarm, Phase;
        internal Vector2 Breath; // phase, exertion
        internal Vector3 Up; // Against gravity, in the same frame as Normal

        // The field and the specimen stage advance the same support cycle.
        internal void AdvanceStride(float dt)
        {
            const float tau=2*Mathf.PI;
            float pace=FaunaModels.Pace(in this);
            Phase=(Phase+dt*pace*tau/Stride)%tau;
            Breathe(dt);
        }

        // Wind comes back slowly after a chase. Integrate the phase, because
        // a changing rate multiplied by the clock would make the ribs jump.
        internal void Breathe(float dt)
        {
            const float tau=2*Mathf.PI;
            float effort=Mathf.Max(FaunaModels.Run(this),.6f*Alarm);
            Breath.y=Mathf.Lerp(effort,Breath.y,Mathf.Exp(-dt/(effort>Breath.y?4:25)));
            Breath.x=(Breath.x+dt*tau*Mathf.Lerp(.27f,1.7f,Breath.y)/Mathf.Sqrt(Mathf.Max(.2f,Scale)))%tau;
        }
    }

    // The simulation lives in the same arc metres as IslandStream. Only the
    // published poses are transformed back into the moving ship's frame.
    public sealed partial class FaunaField : IDisposable
    {
        public const int Capacity=32;
        const int Side=128;
        const float Range=250;
        const float Tau=2*Mathf.PI;

        struct Animal
        {
            public FaunaContact pose;
            public double homeX,homeZ;
            public Vector3 slope;
            public float ground,heading,turn;
            public Corridor path;
            public Vector2 plant,shove;
            public bool food;
            public Herd.Member member;
            public Hunter hunt;
            public Forage forage;
            public Trail trail;
            public Feet feet;
            public Vector2 breath;
        }

        struct Footprint
        {
            public double east,north;
            public bool planted;
            public float heel,side,step;
        }

        sealed class Feet
        {
            public readonly Footprint[] anchors=new Footprint[6];
            public readonly Vector2[] offsets=new Vector2[6];
        }

        // A family can outrun its streaming radius while its original
        // pasture remains visible. Keep that patch empty until it unloads.
        readonly (uint id,double x,double z)[] departed=new (uint,double,double)[7*7*(FaunaPopulation.MaxFamily+1)];
        int departures;
        readonly Expedition game;
        readonly Herd herd=new();
        readonly FloraField flora;
        readonly FaunaModels models=new();
        readonly Animal[] animals=new Animal[Capacity];
        readonly Plane[] planes=new Plane[6];
        readonly Collider[] obstacles=new Collider[12];
        public LifeDetector Detector { get; }=new();
        public int Count { get; private set; }
        public int Detours { get; private set; }
        public int Rendered { get; private set; }
        internal ref readonly Herd.Member Mind(int index) => ref animals[index].member;
        public FaunaContact this[int index] => (uint)index<(uint)Count
            ? animals[index].pose : throw new ArgumentOutOfRangeException(nameof(index));

        int world=-1,search,first;
        uint seed;
        double east,north,eyeX,eyeZ;
        float height,avoid;
        Vector3 pilot;
        Quaternion inverse;
        bool walking,disposed;
        Vector3 velocity;

        public FaunaField(Expedition game)
        {
            this.game=game;
            flora=game.weather.GetComponent<FloraField>();
            for(int i=0;i<Capacity;i++) animals[i]=new Animal{trail=new Trail(),feet=new Feet()};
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
        Vector3 Relative(double x,double z,float y) => new((float)(x-east),y-height,(float)(z-north));

        bool Support(double x,double z,out float y,out Vector3 slope)
        {
            slope=Vector3.up;
            const float span=.54f;
            if(!TryFloor(x,z,out y) || y+OpenOcean.Draft<Waterline(x,z)+.22f ||
                !TryFloor(x-span,z,out float left) || !TryFloor(x+span,z,out float right) ||
                !TryFloor(x,z-span,out float back) || !TryFloor(x,z+span,out float front)) return false;
            slope=new Vector3(left-right,2*span,back-front).normalized;
            return slope.y>.92f && Mathf.Abs(left+right-2*y)<.14f &&
                Mathf.Abs(front+back-2*y)<.14f;
        }

        bool Blocked(double x,double z,float ground,float scale,float prior=float.MaxValue,Vector3 from=default)
        {
            var offset=Relative(x,z,ground);
            // If the craft overtook the herd, allow the animals to move
            // outward even while they are inside the normal stand-off radius.
            if(offset.sqrMagnitude<10*10 && offset.sqrMagnitude<=prior) return true;
            for(int i=0;i<visitors;i++)
            {
                var hull=observers[i].hull;
                float distance=(offset-hull).sqrMagnitude;
                if(distance<10*10 && (prior==float.MaxValue || distance<=(from-hull).sqrMagnitude)) return true;
            }
            if(OverlapsRock(x,z,Mathf.Max(1.1f,1.55f*scale))) return true;
            // Nothing grazes through a wall. Whatever a new floor has caught may
            // walk out.
            float margin=1.3f*scale, inside=Homes.Inside(World,x,z,margin);
            if(inside>0 && (prior==float.MaxValue || Homes.Inside(World,east+from.x,north+from.z,margin) is var before && before<=margin && inside>=before)) return true;
            bool placing=prior==float.MaxValue;
            // A tree that turned out to stand in an animal lets it out, never further in.
            if(flora && flora.Stem(x,z,1.75f*scale,out double stemX,out double stemZ) &&
                (placing || DistanceSq(x-stemX,z-stemZ)<=DistanceSq(east+from.x-stemX,north+from.z-stemZ))) return true;
            if(DistanceSq(x-eyeX,z-eyeZ)>56*56 && offset.sqrMagnitude>56*56) return false;
            // Include the full sweep of a grazing muzzle and an extended
            // stride, without excluding paths above buried basalt.
            return Wooded(offset,scale) && (placing || !Wooded(from,scale));
        }

        // The solid stems near a player, felled ones too, which lie across more
        // ground than their root says.
        bool Wooded(Vector3 offset,float scale)
        {
            int count=Physics.OverlapBoxNonAlloc(inverse*(offset+Vector3.up*(.94f*scale)),
                new Vector3(1.62f,.95f,1.62f)*scale,obstacles,inverse,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(obstacles[i].TryGetComponent<FloraTrunk>(out _)) return true;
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

        bool Free(in FaunaContact p,double x,double z,float clearance,out float y,out Vector3 slope,bool planning=false)
        {
            return Support(x,z,out y,out slope) && Spaced(in p,x,z,planning) &&
                !Blocked(x,z,y,p.Scale,clearance,Relative(p.East,p.North,y));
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
            float radius=a.member.AlertRadius;
            void AvoidWalker(Vector3 walker)
            {
                if(walker.sqrMagnitude<radius*radius && (!flee || walker.sqrMagnitude<threat.sqrMagnitude))
                {
                    threat=walker;
                    flee=true;
                }
            }
            if(walking) AvoidWalker(hull-pilot);
            for(int i=0;i<visitors;i++)
            {
                ref var remote=ref observers[i];
                if(remote.walking) AvoidWalker(hull-remote.feet);
                var relative=hull-remote.hull;
                float speed=remote.velocity.sqrMagnitude;
                if(speed>4) relative-=remote.velocity*Mathf.Clamp(Vector3.Dot(relative,remote.velocity)/speed,0,2.5f);
                if(relative.sqrMagnitude<remote.avoid*remote.avoid && (!flee || relative.sqrMagnitude<threat.sqrMagnitude))
                {
                    threat=relative;
                    flee=true;
                }
            }
            return flee?new Vector2(threat.x,threat.z).normalized:Vector2.zero;
        }

        void Decide(int index,float dt)
        {
            ref var a=ref animals[index];
            ref var p=ref a.pose;
            if(p.Predator) { Hunt(index,dt); return; }
            ref var state=ref a.member;
            var home=new Vector2((float)(a.homeX-p.East),(float)(a.homeZ-p.North));
            a.plant=default;
            a.food=p.Alert==Vector2.zero && state.WantsFood &&
                a.forage.TryGoal(flora,this,index,dt,out a.plant,a.ground,a.slope);
            bool settle=a.slope.y>.99f && a.ground+OpenOcean.Draft>.48f;
            herd.Steer(ref state,this,index,dt,home,p.Alert,a.food,a.plant,settle);
            state.Pace*=p.PaceFactor;
            p.Hunger=state.Appetite;
            p.Sentinel=state.Sentinel;
            p.Role=FaunaPopulation.Role(in p);
            p.Rest=state.Rest;
            p.Watching=state.Watching;
            p.Running=state.Running;
            p.Regrouping=state.Regrouping;
            p.Alarm=Mathf.MoveTowards(p.Alarm,state.Alarm,dt*(p.Running?4:.7f));
            p.Vigilance=Mathf.MoveTowards(p.Vigilance,p.Watching || p.Running?1:0,
                dt*(p.Watching || p.Running?4.2f:1.42f));
        }

        void Move(int index,float dt)
        {
            ref var a=ref animals[index];
            ref var p=ref a.pose;
            ref var state=ref a.member;
            float clearance=Relative(p.East,p.North,a.ground).sqrMagnitude;
            var route=Navigate(ref a,p.Running && !p.Predator?Lane(in a):state.Goal,dt,clearance);
            bool advancing=route.sqrMagnitude>.001f && state.Pace>0;
            float heading=a.heading;
            var travel=Herd.Drive(ref state,route,ref a.heading,ref a.turn,ref p.Speed,
                p.Scale,a.trail.pivot,dt);
            p.TurnRate=(a.heading-heading)/dt;
            p.Direction=Bearing(a.heading);
            p.Turn=state.Turn;
            p.Side=state.Side;
            p.Reverse=state.Reverse;
            if(!advancing || Vector2.Dot(p.Direction,route.normalized)>.998f) a.trail.pivot=false;
            var step=travel*dt;
            if(advancing) step=Vector2.ClampMagnitude(step,route.magnitude);
            if(step.sqrMagnitude>0)
            {
                // Follow the chosen line precisely on a narrow ledge, even
                // if the torso is still settling onto the new bearing.
                if(a.trail.count>0 && Vector2.Dot(travel.normalized,route.normalized)>.97f)
                    step=route.normalized*step.magnitude;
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
                    p.Speed=step.magnitude/dt;
                    var along=step.normalized;
                    if(along.sqrMagnitude>.5f)
                        p.Travel=new Vector2(Vector2.Dot(Across(p.Direction),along),Vector2.Dot(p.Direction,along));
                    a.plant-=step;
                }
                else
                {
                    p.Speed=0;
                    if(!a.trail.pivot)
                    {
                        a.trail.Clear();
                        a.trail.pivot=true;
                        a.trail.block=step.normalized;
                        a.trail.avoid=.65f;
                    }
                }
            }

            else p.Speed=0;
            // A pivot is a step even if the centre of mass stays still.
            p.AdvanceStride(dt);
            if(p.Predator) { Stance(ref a,dt); return; }
            var plant=a.plant;
            bool feeding=a.food && state.Feeding && !p.Running && p.Speed<.10f &&
                Vector2.Dot(p.Direction,plant.normalized)>.95f;
            if(feeding && p.Graze>=.80f) a.forage.Bite(dt);
            if(!feeding && (p.Feeding || !state.WantsFood)) a.forage.Reject();
            p.Feeding=feeding;
            p.FeedingOn=feeding?a.forage.PlantName:null;
            p.Plant=feeding?plant:Vector2.zero;
            p.Graze=Mathf.MoveTowards(p.Graze,feeding?1:0,dt*(p.Running?5:1.4f));
            var right=new Vector2(p.Direction.y,-p.Direction.x);
            p.Attention=Mathf.MoveTowards(p.Attention,
                Vector2.Dot(right,feeding?plant.normalized:-p.Alert),dt*4);
        }

        // Keep each supporting sole fixed in arc metres until it unloads.
        // Resolve the actual triangle under it, not just the centre-plane
        // normal. Bounds limit extension when a hoof approaches a ledge.
        static void PlantFeet(ref Animal a,Vector3 forward,float dt)
        {
            ref var p=ref a.pose;
            Vector3 up=a.slope,right=Vector3.Cross(up,forward);
            var build=FaunaModels.Build(p.Species);
            int feet=2*build.Rows;
            float along=feet==6?.42f:.48f;
            const float across=.175f;
            float release=dt*Mathf.Max(2,FaunaModels.Pace(in p));
            for(int i=0;i<feet;i++)
            {
                ref var anchor=ref a.feet.anchors[i];
                ref var shift=ref p.Scuffs[i];
                var raw=FaunaModels.Step(in p,i);
                float weight=FaunaModels.Stance(in p,i);
                // At a gallop even a small part of the recovery arc spans
                // several centimetres. Lock only once the toe bears weight.
                anchor.step=Mathf.Max(0,anchor.step-dt*7);
                bool loaded=weight>.96f && p.Rest<.1f && anchor.step==0;
                bool limited=false;
                if(!loaded) shift=Vector2.MoveTowards(shift,Vector2.zero,release);
                var ground=(right*(raw.x+shift.x)+forward*(raw.z+shift.y))*p.Scale;
                if(!anchor.planted || !loaded)
                {
                    anchor.east=p.East+ground.x;
                    anchor.north=p.North+ground.z;
                }
                anchor.planted=loaded;
                float elevation=0;
                if(TryFloor(anchor.east,anchor.north,out float y))
                {
                    var delta=new Vector3((float)(anchor.east-p.East),y-a.ground,
                        (float)(anchor.north-p.North))/p.Scale;
                    if(loaded)
                    {
                        // Limit actual reach about the hip, independent of the
                        // animated target that recentres when the animal stops.
                        var hip=FaunaModels.Foot(p.Species,i);
                        var reach=new Vector2((Vector3.Dot(right,delta)-hip.x)/across,
                            (Vector3.Dot(forward,delta)-hip.z)/along);
                        limited=reach.sqrMagnitude>1;
                        if(limited) reach.Normalize();
                        // Pick up a foot that the body has outrun. It takes a
                        // short step to its place instead of being dragged.
                        if(limited) anchor.step=1;
                        shift=new Vector2(hip.x+reach.x*across-raw.x,hip.z+reach.y*along-raw.z);
                    }
                    elevation=Mathf.Clamp(Vector3.Dot(delta,up),-.16f,.16f);
                }
                // Keep a swinging toe behind the preceding heel and clear
                // of the opposing foot when sidestepping or backing up.
                var toe=new Vector2(raw.x+shift.x,raw.z+shift.y);
                var placed=toe;
                placed.x=(i&1)==0?Mathf.Min(toe.x,-build.Track):Mathf.Max(toe.x,build.Track);
                // A narrower track can step up beside the foot in front.
                if(i>=2 && Mathf.Abs(placed.x-a.feet.anchors[i-2].side)<.07f)
                    placed.y=Mathf.Min(toe.y,a.feet.anchors[i-2].heel-build.Gap);
                anchor.heel=placed.y;
                anchor.side=placed.x;
                if(limited || placed!=toe)
                {
                    shift=placed-new Vector2(raw.x,raw.z);
                    ground=(right*placed.x+forward*placed.y+up*elevation)*p.Scale;
                    if(TryFloor(p.East+ground.x,p.North+ground.z,out y))
                        elevation=Mathf.Clamp(elevation+(y-a.ground-ground.y)*up.y/p.Scale,-.16f,.16f);
                }
                elevation+=.075f*Mathf.Sin(Mathf.PI*anchor.step);
                if(i<4) p.Soles[i]=elevation;
                else p.RearSoles[i-4]=elevation;
            }
        }

        void Remove(int i)
        {
            uint group=animals[i].pose.Herd;
            var spare=new Animal{trail=animals[i].trail,feet=animals[i].feet};
            animals[i].forage.Reject();
            animals[i]=animals[--Count];
            animals[Count]=spare;
            Census(group);
        }

        void Clear()
        {
            while(Count>0) Remove(Count-1);
            herd.Reset();
            Detours=Rendered=search=first=departures=0;
            world=-1;
            tracked=false;
            CarcassCount=0;
            Detector.Reset();
        }

        public void Tick(float dt,bool draw=true)
        {
            draw&=SystemInfo.supportsInstancing;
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
                StrikeAnimals(dt);
                flora?.AdvanceForage(dt);
            }
            bool followed=dt>0 && game.Crew?.Get<CrewWildlife>()?.Follow(this,dt)==true;
            if(dt>0 && !followed)
            {
                ObserveCrew();
                const float retention=Range+32;
                for(int i=departures-1;i>=0;i--)
                    if(DistanceSq(departed[i].x-x,departed[i].z-z)>retention*retention)
                        departed[i]=departed[--departures];
                for(int i=Count-1;i>=0;i--)
                {
                    ref var a=ref animals[i];
                    if(!FaunaPopulation.Grow(ref a.pose,game.EcologyTime))
                    {
                        Collapse(i,Vector2.zero,default,dt);
                        continue;
                    }
                    if(DistanceSq(a.pose.East-x,a.pose.North-z)<=(Range+8)*(Range+8)) continue;
                    if(departures<departed.Length && DistanceSq(a.homeX-x,a.homeZ-z)<=retention*retention)
                        departed[departures++]=(a.pose.Id,a.homeX,a.homeZ);
                    Remove(i);
                }
                int cellX=(int)Math.Floor(x/Side+.5),cellZ=(int)Math.Floor(z/Side+.5);
                int k=(search+12)%25;
                Populate(cellX+k%5-2,cellZ+k/5-2);
                search=(search+1)%25;
                searches=2;
                for(int i=0;i<Count;i++)
                {
                    ref var a=ref animals[i];
                    a.pose.Alert=a.shove!=Vector2.zero?a.shove:Danger(in a);
                    a.shove=default;
                }
                PerceiveHunters(dt);
                herd.Prepare(this,dt);
                for(int i=0;i<Count;i++) Decide(i,dt);
                PlotFamilies(dt);
                // Rotate the first planning slot when several members need
                // the shared search in the same frame.
                for(int i=0;i<Count;i++) Move((first+i)%Count,dt);
                ResolveHunts(dt);
                if(Count>0) first=(first+2)%Count;
            }
            draw&=!Sightlines.Of(game,game.eyes).Empty;
            if(draw) GeometryUtility.CalculateFrustumPlanes(game.eyes,planes);
            Rendered=0;
            int detailed=0;
            var camera=game.eyes.transform.position;
            if(draw) models.Look(game.eyes);
            for(int i=0;i<Count;i++)
            {
                ref var animal=ref animals[i];
                ref var p=ref animal.pose;
                p.Position=inverse*Relative(p.East,p.North,animal.ground);
                p.Normal=inverse*animal.slope;
                p.Up=inverse*Vector3.up;
                var dir=Bearing(animal.heading);
                var forward=Vector3.ProjectOnPlane(new Vector3(dir.x,0,dir.y),animal.slope).normalized;
                p.Forward=inverse*forward;
                if(followed)
                {
                    // A packet replaces the whole pose. Breath is local.
                    p.Breath=animal.breath;
                    p.Breathe(dt);
                }
                animal.breath=p.Breath;
                if(dt>0) PlantFeet(ref animal,forward,dt);
                if(!draw) continue;
                float distance=(p.Position-camera).sqrMagnitude;
                if(distance>Range*Range ||
                    !GeometryUtility.TestPlanesAABB(planes,new Bounds(p.Position+p.Normal*.87f,Vector3.one*4))) continue;
                bool near=distance<54*54 && detailed<8;
                if(near) detailed++;
                models.Draw(in p,near);
                Rendered++;
            }
            ShowCarcasses(draw,camera,ref detailed);
            if(dt>0) flora?.Brush(this,dt);
            if(draw) models.Flush();
            if(dt>0) Detector.Tick(game,this,dt);
        }

        // The herd as one helmet sees it, wherever the player looks. No herd
        // around a single wearer comes close to filling a batch.
        internal void Reflect(Camera lens)
        {
            if(disposed || !SystemInfo.supportsInstancing) return;
            GeometryUtility.CalculateFrustumPlanes(lens,planes);
            void Draw(in FaunaContact p)
            {
                float square=(p.Position-lens.transform.position).sqrMagnitude;
                if(square<90*90 && GeometryUtility.TestPlanesAABB(planes,new Bounds(p.Position+p.Normal*.87f,Vector3.one*4)))
                    models.Draw(in p,square<12*12);
            }
            for(int i=0;i<Count;i++) Draw(in animals[i].pose);
            for(int i=0;i<CarcassCount;i++) Draw(in remains[i].pose);
            models.Flush(lens);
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
