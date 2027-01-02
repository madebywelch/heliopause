using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public struct FaunaContact
    {
        public uint Id, Herd;
        public int Rank, FamilySize; // Order by age, 0 leads
        public byte Seat;            // Place in the roster, for life
        public ushort Generation;
        public bool Male;
        public uint Mother;
        public FaunaAct Act;
        public float ActAge, Trust, Leap; // Leap runs from 0 to 1 in the air
        public Vector2 Focus;        // Metres east and north to what it attends to
        public Vector4 Air;          // Spread, flap, bank, pitch
        public byte Dependents;      // Young that keep to it
        public bool Waiting;         // Its turn at the water has not come
        internal Vector2 Notice;     // To what it noticed with its own senses, or zero
        internal uint Guardian;      // The grown one a calf keeps to
        internal uint Partner;       // The one it nurses, courts or fights
        internal bool Exposed; // Clear of the burrow mouth
        internal float BladeAhead, BladeTurn; // Distance to fallen sedge, in metres, and radians off the nose
        internal float CaseTravel; // Signed metres along the Cellarer release channel.
        internal float Lip;          // Height above the stance that the lips reach for, in body scales
        internal readonly bool OnFan => Act==FaunaAct.Graze && Lip>=FaunaGestures.FanLip;

        // Scale the ordinary bow by the fraction of the way down to turf.
        internal readonly float HeadGraze(FaunaBuild build) => OnFan
            ? Mathf.InverseLerp(build.Head.y+build.Lip.y,build.Crop,Lip) : Graze;

        internal float Dry;          // Least height above the waterline that it will stand at now
        internal bool Wedged;        // Already against a rock, and allowed out
        internal double Fell;        // The moment it died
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
        internal bool CarryingFrost, Nut, Empty; // Nut: a Keepnut lies in the pouch. Empty: the larva has left its case
        internal float Throat;       // How full of nectar, from 0 to 1
        internal float Split;        // How far an empty case has torn open along its back, from 0 to 1
        internal float Grip;         // Radius of the stem it clings to, in metres
        internal Vector4 Reed;       // Foot of that stem in the world, and the phase it sways with (ReedSway.hlsl)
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
        internal Vector4[] Arm; // Longhand in bore space, w is distance along the wall
        public Vector2 RearSoles;
        public int Species;
        public string Name => Species switch {
            0=>"REEDHART",1=>"SAILBACK",2=>"TIDECROWN",3=>"FROSTBACK",
            FaunaPopulation.Riftstalker=>"RIFTSTALKER",
            FaunaKinds.Ledgehorn=>"LEDGEHORN",FaunaKinds.Stonepip=>"STONEPIP",
            FaunaKinds.Ferndiver=>"FERNDIVER",FaunaKinds.Galekite=>"GALEKITE",FaunaKinds.Lowmane=>"LOWMANE",FaunaKinds.Mender=>"MENDER",
            FaunaKinds.Thimbleback=>"THIMBLEBACK",
            FaunaKinds.Thatchcurl=>"THATCHCURL",FaunaKinds.Longhand=>"LONGHAND",
            FaunaKinds.Hemling=>"HEMLING",FaunaKinds.Dewneck=>"DEWNECK",FaunaKinds.Cellarer=>"CELLARER",FaunaKinds.Pocketbill=>"POCKETBILL",FaunaKinds.Stitchcase or FaunaKinds.StitchcaseAdult=>"STITCHCASE",FaunaKinds.Leafturner=>"LEAFTURNER",FaunaKinds.Foldray=>"FOLDRAY",FaunaKinds.Tuftling=>"TUFTLING",
            _=>throw new ArgumentOutOfRangeException(nameof(Species))
        };
        // A hunter closing on prey takes long, slow steps from a crouch.
        public float Stride => Scale*(FaunaModels.Build(Species).Stride+(Predator?.42f*Vigilance:0));
        public double East, North;
        public Vector3 Position, Forward, Normal;
        public float Scale, Speed, Graze, Alarm, Phase;
        internal Vector2 Breath; // phase, exertion
        internal FaunaGaze Gaze; // How the head is carried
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
        const float Tau=2*Mathf.PI;

        struct Animal
        {
            public FaunaContact pose;
            public double homeX,homeZ;
            public Vector3 slope;
            public float ground,heading,turn;
            public Corridor path;
            public Vector2 plant,shove;
            public int displaced;
            public bool food,crop,down,wet; // At a plant, at the turf, wants to lie, stands in the shallows
            public bool gathered,shipward,placed;
            public float exposure;
            public int band;
            public Will mind;
            public FaunaAct shown;          // What it can be seen to do on the way to what it is about
            public float shownAge,menace;   // The last is above nought when a hunter or a person is the alarm
            public double menaceEast,menaceNorth;
            public Herd.Member member;
            public Hunter hunt;
            public Forage forage;
            public float forageGrams,dungWait;
            public LowmaneDung dung;
            public Trail trail;
            public Feet feet;
            public Vector2 breath;
            public FaunaGaze gaze;
            public float fan; // Where the lips hold a fan, in body scales above the stance. Nought when they do not
            public Hop hop;
            public bool spent; // Kept from a natural end by the eyes on it
            public bool witness; // Runs from what it has seen itself
            public Vector2 wood; // Away from the tree that has turned up in it
            public double stoodEast,stoodNorth;
            public float stood;  // Seconds it has wanted to go and got nowhere. Below nought it walks out
            public Vector2 way;
        }

        struct Hop
        {
            public Vector3 velocity;
            public double east,north;
            public float age,span,gather;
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

        readonly Expedition game;
        readonly Herd herd=new();
        readonly FloraField flora;
        readonly FaunaModels models;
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

        int world=-1,first;
        uint seed;
        int terrain;
        double east,north,eyeX,eyeZ;
        float height,avoid;
        Vector3 pilot;
        Quaternion inverse;
        bool walking,disposed;
        Vector3 velocity;

        // Each body and each mind that needs more than the common step hooks in here.
        partial void DecideClimber(int index,float dt,ref bool decided);
        partial void DecideShy(int index,float dt,ref bool decided);
        partial void Leap(int index,float dt,ref bool aloft);
        partial void ShowFar(bool draw,Vector3 camera);
        partial void TickColonies(float dt,bool draw);
        partial void TickKites(float dt,bool draw);
        partial void ClearColonies();
        partial void ClearKites();

        // What was called out since the last tick, newest over oldest. Loud is the
        // distance in metres at which it can still be made out.
        const int HeardCapacity=16;
        readonly FaunaCue[] heard=new FaunaCue[HeardCapacity];
        int calls;
        internal void Hear(in FaunaCue cue) => heard[calls++&(HeardCapacity-1)]=cue;
        // What there is to notice in this tick.
        internal int CueCount => cueCount;
        internal ref readonly FaunaCue Cue(int index) => ref cues[index];

        public FaunaField(Expedition game)
        {
            this.game=game;
            Homes.Cleared+=Built;
            models=new FaunaModels(game);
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

        bool Support(double x,double z,in FaunaTemper.Footing foot,out float y,out Vector3 slope)
        {
            slope=Vector3.up;
            const float span=.54f;
            if(!TryFloor(x,z,out y) || y+OpenOcean.Draft<Waterline(x,z)+foot.Dry ||
                !TryFloor(x-span,z,out float left) || !TryFloor(x+span,z,out float right) ||
                !TryFloor(x,z-span,out float back) || !TryFloor(x,z+span,out float front)) return false;
            slope=new Vector3(left-right,2*span,back-front).normalized;
            return slope.y>foot.MinUp && Mathf.Abs(left+right-2*y)<foot.Rough &&
                Mathf.Abs(front+back-2*y)<foot.Rough;
        }

        bool Holds(int species,double x,double z,out float y,out Vector3 slope) =>
            species==FaunaKinds.Ledgehorn?Ledge(x,z,out y,out slope):Support(x,z,in FaunaTemper.Of(species).Foot,out y,out slope);

        // The footing of a common grazer, for whoever looks for a place to put one.
        bool Support(double x,double z,out float y,out Vector3 slope) =>
            Support(x,z,in FaunaTemper.Of(FaunaKinds.Reedhart).Foot,out y,out slope);

        // A body leans with the ground only so far. The legs take up the rest.
        static Vector3 Lean(Vector3 slope,int species) =>
            Vector3.RotateTowards(Vector3.up,slope,FaunaTemper.Of(species).Foot.Tilt*Mathf.Deg2Rad,0);

        // A walker can bolt or pivot without moving its centre. Keep the same
        // turning circle through that change, including the stalker's long tail.
        static float Girth(in FaunaContact p)
        {
            if(p.Species==FaunaKinds.Ledgehorn) return Slim*p.Scale;
            if(World==0) return p.Species==FaunaKinds.Riftstalker?1.2f*p.Scale:p.Scale;
            return p.Act==FaunaAct.Walk?Slim*p.Scale:p.Scale;
        }

        internal const float TurnRadius=1.55f;
        static float RunRadius(float scale) => (World==0?TurnRadius:1.3f)*scale;

        // FloraWillowFoot.Crest reaches 1.66 before the bend of the stem, drift
        // and the narrow tip of the keel. Stem scales this with each tree.
        internal const float WillowFoot=2f;

        // Follow the visible batch through a dig. A root can wait for the new
        // scatter, but an animal already on the tile needs a way out now.
        internal static bool LooseStone(double x,double z,float radius) =>
            GroundJudge.Islands?.OverlapsLooseStone(x,z,radius,visible:true) == true;

        // An opened terrain tile is four metres wide. Reject the actual cut,
        // leaving intact rims, tunnel roofs and refilled ground walkable.
        static bool CutAway(double x,double z)
        {
            if(!GroundLedger.Open(x,z)) return false;
            float land=GroundLedger.Land(World,x,z);
            return GroundLedger.Top(x,z,land)<land-.12f;
        }

        internal static bool SiteBlocked(double x,double z,float scale,Vector3 offset,
            float prior=float.MaxValue,Vector3 from=default)
        {
            if(offset.sqrMagnitude<10*10 && offset.sqrMagnitude<=prior) return true;
            if(World==0 && CutAway(x,z)) return true;
            float margin=RunRadius(scale), inside=Homes.Inside(World,x,z,margin);
            if(inside<=0) return false;
            if(prior==float.MaxValue) return true;
            // A floor built around a walker must still let it leave.
            float before=Homes.Inside(World,x+(from.x-offset.x),z+(from.z-offset.z),margin);
            return before<=margin && inside>=before;
        }

        // Clock-driven animals have no steering tick. Check the whole outing
        // before they emerge, including the ground between successive hops.
        internal static bool ClearRun(double x,double z,Vector2 leg,float scale,Vector3 offset,FloraField trees=null)
        {
            bool vesper=World==0;
            float radius=vesper?RunRadius(scale):Mathf.Min(.2f,scale);
            int steps=Mathf.CeilToInt(leg.magnitude/.2f);
            for(int i=0;i<=steps;i++)
            {
                var d=i==0?Vector2.zero:leg*((float)i/steps);
                double e=x+d.x,n=z+d.y;
                if(SiteBlocked(e,n,scale,offset+new Vector3(d.x,0,d.y)) || LooseStone(e,n,radius) ||
                    vesper && (OverlapsRock(e,n,radius) || trees && trees.Stem(e,n,radius,out _,out _,WillowFoot))) return false;
            }
            return true;
        }

        internal bool ClearRun(double x,double z,Vector2 leg,float scale,float ground)
        {
            var offset=Relative(x,z,ground);
            for(int i=0;i<visitors;i++)
            {
                var start=offset-observers[i].hull;
                var travel=new Vector3(leg.x,0,leg.y);
                float t=Mathf.Clamp01(-Vector3.Dot(start,travel)/Mathf.Max(.00001f,leg.sqrMagnitude));
                if((start+t*travel).sqrMagnitude<10*10) return false;
            }
            return ClearRun(x,z,leg,scale,offset,flora);
        }

        bool Blocked(double x,double z,float ground,float scale,float prior=float.MaxValue,Vector3 from=default,bool wedged=false)
        {
            var offset=Relative(x,z,ground);
            // If the craft overtook the herd, allow the animals to move
            // outward even while they are inside the normal stand-off radius.
            if(SiteBlocked(x,z,scale,offset,prior,from)) return true;
            for(int i=0;i<visitors;i++)
            {
                var hull=observers[i].hull;
                float distance=(offset-hull).sqrMagnitude;
                if(distance<10*10 && (prior==float.MaxValue || distance<=(from-hull).sqrMagnitude)) return true;
            }
            if(!wedged && OverlapsRock(x,z,Mathf.Max(1.1f,TurnRadius*scale))) return true;
            bool placing=prior==float.MaxValue;
            // Keep the stance clear of low basalt. Allow a walker caught by
            // a newly streamed stone to step out without ignoring solid rocks.
            bool vesper=World==0;
            float stance=vesper?RunRadius(scale):.54f*scale;
            if(LooseStone(x,z,stance) && (placing || !LooseStone(east+from.x,north+from.z,stance))) return true;
            // A tree that turned out to stand in an animal lets it out, never further in.
            if(flora && flora.Stem(x,z,vesper?stance:1.25f*scale,out double stemX,out double stemZ,
                vesper?WillowFoot:.5f) &&
                (placing || DistanceSq(x-stemX,z-stemZ)<=DistanceSq(east+from.x-stemX,north+from.z-stemZ))) return true;
            if(DistanceSq(x-eyeX,z-eyeZ)>56*56 && offset.sqrMagnitude>56*56) return false;
            // Include the full sweep of a grazing muzzle and an extended
            // stride, without excluding paths above buried basalt.
            int count=Around(offset,scale);
            bool ship=false,wood=false;
            for(int i=0;i<count;i++)
            {
                var c=obstacles[i];
                if(c.TryGetComponent<FloraTrunk>(out _)) wood=true;
                else ship|=c.transform.IsChildOf(game.damage.transform);
            }
            if(count==obstacles.Length) return true;
            // Felled ones too, which lie across more ground than their root says.
            if(wood && (placing || !Wooded(from,scale))) return true;
            // The ship reaches past the stand-off radius. Whoever it came down on may walk out.
            return ship && (offset.sqrMagnitude<=prior || placing || !Aboard(from,scale));
        }

        int Around(Vector3 offset,float scale) => Physics.OverlapBoxNonAlloc(inverse*(offset+Vector3.up*(.94f*scale)),
            new Vector3(1.62f,.95f,1.62f)*scale,obstacles,inverse,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);

        // The solid stems near a player, felled ones too, which lie across more
        // ground than their root says.
        bool Wooded(Vector3 offset,float scale)
        {
            for(int i=Around(offset,scale)-1;i>=0;i--) if(obstacles[i].TryGetComponent<FloraTrunk>(out _)) return true;
            return false;
        }

        bool Aboard(Vector3 offset,float scale)
        {
            for(int i=Around(offset,scale)-1;i>=0;i--) if(obstacles[i].transform.IsChildOf(game.damage.transform)) return true;
            return false;
        }

        // A sleeper takes no step to recheck its footing. Move it to solid
        // ground if a dig took its support or a new floor enclosed it.
        // Widen the search over successive frames on a crowded building site.
        void ClearFloor(ref Animal a)
        {
            ref var p=ref a.pose;
            float size=Girth(in p);
            bool enclosed=p.Species is (FaunaKinds.Reedhart or FaunaKinds.Ferndiver) &&
                Homes.Inside(World,p.East,p.North,RunRadius(size))>0;
            if(!enclosed && !CutAway(p.East,p.North)) { a.displaced=0; return; }
            for(int k=0;k<8;k++)
            {
                int i=a.displaced++;
                if(a.displaced==4096) a.displaced=0;
                var step=Bearing(i*2.399963f)*(1.6f+1.35f*Mathf.Sqrt(i));
                double x=p.East+step.x,z=p.North+step.y;
                if(!Holds(p.Species,x,z,out float y,out var up) || Blocked(x,z,y,size) || Occupied(x,z,p.Id,3)) continue;
                (p.East,p.North,a.ground,a.slope)=(x,z,y,up);
                a.displaced=0;
                a.trail.Clear();
                a.forage.Reject();
                Array.Clear(a.feet.anchors,0,a.feet.anchors.Length);
                Array.Clear(a.feet.offsets,0,a.feet.offsets.Length);
                return;
            }
        }

        // A sleeper may take no step between pouring a heap and digging it
        // away. Compare with its feet even when the top is back at land level.
        void SettleSpoil(ref Animal a)
        {
            ref var p=ref a.pose;
            if(a.hop.span>0) return;
            float top=GroundLedger.Top(p.East,p.North,a.ground);
            if(Mathf.Abs(top-a.ground)<=.01f) return;
            float land=GroundLedger.Land(World,p.East,p.North);
            // Leave lost support to ClearFloor. An intact roof alone is no heap.
            if(top<land-.12f || Mathf.Max(top,a.ground)<=land+.01f) return;
            a.ground=top;
            if(Holds(p.Species,p.East,p.North,out _,out var up)) a.slope=up;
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

        // A crag can stream in around a walker. Keep the way out open, but
        // never let the exemption for a trapped animal take it through a slab.
        readonly Vector3[] closeCrags=new Vector3[128];
        int cragFrame=-1,cragCount;
        double cragEast,cragNorth;

        bool LeavingCrag(in FaunaContact p,double x,double z)
        {
            var crags=GroundJudge.Islands?.Crags;
            float room=Mathf.Max(1.1f,1.55f*Girth(in p));
            if(crags==null || !crags.Overlaps(x,z,room)) return true;
            if(cragFrame!=Time.frameCount || cragEast!=p.East || cragNorth!=p.North)
            {
                (cragFrame,cragEast,cragNorth)=(Time.frameCount,p.East,p.North);
                cragCount=crags.Survey(cragEast,cragNorth,20,closeCrags,0);
            }
            if(cragCount==closeCrags.Length) return false;
            double dx=x-p.East,dz=z-p.North;
            bool leaving=false;
            for(int i=0;i<cragCount;i++)
            {
                var rock=closeCrags[i];
                float r=rock.z+room;
                if(DistanceSq(dx-rock.x,dz-rock.y)>=r*r) continue;
                if(rock.x*dx+rock.y*dz>0) return false;
                leaving=true;
            }
            return leaving;
        }

        bool Free(in FaunaContact p,double x,double z,float clearance,out float y,out Vector3 slope,bool planning=false)
        {
            return (p.Species==FaunaKinds.Ledgehorn?Ledge(x,z,out y,out slope):Support(x,z,FaunaTemper.Of(p.Species).Foot.Above(p.Dry),out y,out slope)) &&
                Spaced(in p,x,z,planning) && (!p.Wedged || LeavingCrag(in p,x,z)) &&
                !Blocked(x,z,y,Girth(in p),clearance,Relative(p.East,p.North,y),p.Wedged);
        }

        internal static float ShipReach(float output,Vector3 speed) =>
            output>.01f || speed.sqrMagnitude>1 ? 12+42*output+Mathf.Min(22,speed.magnitude) : 0;

        // A ship under way. People and trikes are a matter for the senses.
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
            for(int i=0;i<visitors;i++)
            {
                ref var remote=ref observers[i];
                var relative=hull-remote.hull;
                float speed=remote.velocity.sqrMagnitude;
                if(speed>4) relative-=remote.velocity*Mathf.Clamp(Vector3.Dot(relative,remote.velocity)/speed,0,2.5f);
                if(relative.sqrMagnitude<remote.avoid*remote.avoid && (!flee || relative.sqrMagnitude<threat.sqrMagnitude))
                {
                    threat=relative;
                    flee=true;
                }
            }
            if(!flee) return Vector2.zero;
            // Directly under a vertical descent there is no horizontal bearing.
            var away=new Vector2(threat.x,threat.z).normalized;
            return away==Vector2.zero?Vector2.right:away;
        }

        void Decide(int index,float dt)
        {
            ref var a=ref animals[index];
            ref var p=ref a.pose;
            a.plant=default;
            a.food=a.crop=a.down=a.wet=false;
            a.shownAge+=dt;
            bool decided=false;
            if(p.Species==FaunaKinds.Ledgehorn) DecideClimber(index,dt,ref decided);
            else if(p.Species==FaunaKinds.Ferndiver)
            {
                var previous=p.Act;
                DecideShy(index,dt,ref decided);
                p.ActAge=p.Act==previous?p.ActAge+dt:0;
            }
            if(decided) return;
            if(p.Predator) { Hunt(index,dt); return; }
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            var band=bands[a.band];
            Need(ref a,dt);
            m.Goal=m.Facing=Vector2.zero;
            m.Pace=m.Alarm=0;
            m.Running=m.Dash=m.Watching=m.Regrouping=m.Feeding=false;
            ref readonly var near=ref herd.Near(index);
            m.Sentinel=near.sentinel;
            m.Guardian=near.guardianId;
            // A calf in the grass trusts to stillness until it is nearly trodden
            // on. Its mother trusts to a trick.
            bool hiding=mind.act==FaunaAct.Freeze && !a.shipward && (p.Alert==Vector2.zero ||
                To(in p,a.menaceEast,a.menaceNorth).sqrMagnitude>5.5f*5.5f);
            bool luring=!a.shipward && (mind.act==FaunaAct.Limp && !mind.done || !hiding && Allowed(FaunaAct.Limp,in a,band) && Lure(index,in a,band));
            var home=To(in p,a.homeX,a.homeZ);
            bool fetching=near.dependent.sqrMagnitude>24*24 && Fawn(in p)<0;
            bool ring=band.ring>0 && !a.shipward && To(in p,band.ringEast,band.ringNorth).sqrMagnitude<45*45;
            if(ring)
            {
                a.shown=FaunaAct.Ring;
                Ring(index,ref a,band,dt);
            }
            else if(luring)
            {
                if(mind.act!=FaunaAct.Limp) Begin(ref a,FaunaAct.Limp);
                a.shown=FaunaAct.Limp;
                Limp(ref a,band);
            }
            else if(!hiding && herd.Alarmed(ref m,in p,index,dt,p.Alert,FaunaTemper.Of(p.Species).Sprint))
            {
                if(mind.act!=FaunaAct.Free || m.Running && !p.Running) Begin(ref a,FaunaAct.Free);
                a.shown=m.Watching?FaunaAct.Watch:FaunaAct.Free;
                if(m.Running) Jink(index,ref a,dt);
                // A witness looks back at what it runs from, the others at the one that calls.
                p.Focus=p.Alert!=Vector2.zero?a.menace>0?To(in p,a.menaceEast,a.menaceNorth):-8*p.Alert:m.Running?Vector2.zero:near.caller;
                mind.think=1;
            }
            else if(!hiding && !fetching && mind.suspicion>=Stare && mind.partner==0) Heed(ref a,p.Notice,mind.suspicion,dt);
            else if(!hiding && !fetching && Follow(ref mind,in near,p.Id,dt) && mind.partner==0) Heed(ref a,near.notice,Stare,dt);
            else
            {
                if(mind.act==FaunaAct.Ring) mind.done=true;
                // A lost calf has one thing on its mind, and so has its mother.
                if((near.guardian.sqrMagnitude>15*15 || fetching) && mind.act is not (FaunaAct.Freeze or FaunaAct.Free or FaunaAct.Walk)) Begin(ref a,FaunaAct.Free);
                Think(index,ref a,band,dt);
                a.shown=mind.act;
                Perform(index,ref a,band,home,dt);
                if((index+senseTurn&31)==0) a.wood=flora && flora.Stem(p.East,p.North,.8f*p.Scale,out double stemX,out double stemZ)?-To(in p,stemX,stemZ):Vector2.zero;
                if(Held(ref a,dt)) a.way=Clearest(in a);
                var way=a.wood!=Vector2.zero?a.wood:a.stood<0?a.way:Vector2.zero;
                if(way!=Vector2.zero) { a.food=a.crop=a.down=m.Feeding=false; m.Goal=way.normalized*3; m.Pace=.9f; }
            }
            p.Waiting=band.pool!=Pool.None && !mind.called && !m.Running;
            Lie(ref a,m.Running || m.alertDelay>0,dt);
            m.Pace*=p.PaceFactor*(mind.lame>0?.72f:1)*(Torpid(in p)?.5f:1);
            Show(ref a,dt);
        }

        // Rocks and companions can shut in one that has set its mind on a tuft behind
        // them. After a while it lets that be and walks where there is room.
        static bool Held(ref Animal a,float dt)
        {
            ref readonly var p=ref a.pose;
            if(a.stood<0) { a.stood=Mathf.Min(0,a.stood+dt); return false; }
            if(a.member.Goal.sqrMagnitude<1 || a.member.Pace<.3f || To(in p,a.stoodEast,a.stoodNorth).sqrMagnitude>.4f*.4f)
                (a.stood,a.stoodEast,a.stoodNorth)=(0,p.East,p.North);
            else if((a.stood+=dt)>12) { a.stood=-5; a.forage.Reject(); a.trail.Clear(); return true; }
            return false;
        }

        Vector2 Clearest(in Animal a)
        {
            ref readonly var p=ref a.pose;
            float clearance=Relative(p.East,p.North,a.ground).sqrMagnitude,most=0;
            var best=Vector2.zero;
            for(int k=0;k<12;k++)
            {
                var dir=Bearing(k*(Tau/12));
                float far=0;
                while(far<4 && Passage(in p,dir*(far+.4f),clearance)) far+=.4f;
                far+=.3f*Vector2.Dot(dir,p.Direction); // Rather ahead than back
                if(far>most) (most,best)=(far,dir);
            }
            return best;
        }

        static bool WildHart(in Animal a) => a.pose.Species==FaunaKinds.Reedhart && !a.placed && a.pose.Trust<=0;

        // A short clear step lets Herd.Drive keep the nose on the walker.
        bool BackAway(ref Animal a,float size)
        {
            ref var p=ref a.pose;
            var step=-a.member.Facing*(.8f*size);
            if(!Passage(in p,step,Relative(p.East,p.North,a.ground).sqrMagnitude)) return false;
            // Count one full step away as progress before the trail planner
            // turns a slow retreat into a detour.
            var trail=a.trail;
            var moved=new Vector2((float)(p.East-trail.originX),(float)(p.North-trail.originZ));
            if(Vector2.Dot(moved,step)>=step.sqrMagnitude) trail.duration=0;
            a.member.Goal=step;
            a.member.Pace=.78f;
            return true;
        }

        // Head up, ears out, then a few steps back. The body turns last.
        void Heed(ref Animal a,Vector2 from,float suspicion,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            m.Watching=true;
            m.Alarm=.1f+.35f*suspicion;
            p.Focus=from;
            if(a.shown!=FaunaAct.Watch) (a.shown,a.shownAge)=(FaunaAct.Watch,0);
            if(suspicion<Uneasy) { a.down=m.Rest>.4f; if(a.shownAge>1.2f && !a.down) m.Facing=(from.normalized+p.Direction).normalized; return; }
            m.Facing=from.normalized;
            if(Mathf.Repeat(a.shownAge,4.5f)<=2.2f) return;
            if(WildHart(in a)) BackAway(ref a,p.Scale);
            else { m.Goal=-m.Facing*4; m.Pace=.95f; m.Facing=Vector2.zero; }
        }

        // One stare makes the others look the same way, each in its own time. The slow
        // ones have not got round to it before the stare is over.
        static bool Follow(ref Will mind,in Herd.Neighbours near,uint id,float dt)
        {
            if(near.stare<=0) { mind.heed=Mathf.MoveTowards(mind.heed,0,dt*.4f); return false; }
            mind.heed+=dt;
            if(mind.heed>7+4*Herd.Vigilance(id^0x77u)) mind.heed=-14;
            return mind.heed>1.5f+.1f*near.stare+5*Herd.Vigilance(id);
        }

        // Brake and plant all feet before lowering the body.
        static void Lie(ref Animal a,bool alarm,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            bool rest=a.down && !alarm && Bedded(in a) && p.Graze<.05f;
            if(rest) { m.Facing=m.Goal=Vector2.zero; m.Pace=0; }
            if(Herd.Settle(ref m,rest && p.Speed<.001f && Mathf.Abs(m.Turn)<.001f,alarm,dt)<=0) return;
            m.Feeding=a.crop=false;
            m.Goal=m.Facing=Vector2.zero;
            m.Pace=0;
        }

        static void Show(ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            ref var state=ref a.member;
            if(p.Act!=a.shown) a.shownAge=0;
            p.Act=a.shown;
            p.ActAge=a.shown==a.mind.act?a.mind.age:a.shownAge;
            p.Partner=a.mind.partner;
            p.Guardian=state.Guardian;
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
            if(a.exposure>0)
            {
                p.Alarm=1;
                if(a.exposure>.6f)
                {
                    p.Speed=p.Graze=0;
                    p.Feeding=p.Running=false;
                    p.Rest=Mathf.InverseLerp(.6f,.85f,a.exposure);
                    p.Act=FaunaAct.Lie;
                    p.Breathe(dt);
                    return;
                }
            }
            bool aloft=false;
            Leap(index,dt,ref aloft);
            if(aloft) { p.AdvanceStride(dt); return; }
            // One that stands lower than it likes may still walk out.
            float depth=Depth(p.East,p.North,a.ground);
            p.Dry=Mathf.Min(a.wet?-.34f:float.PositiveInfinity,-depth-.03f);
            p.Wedged=OverlapsRock(p.East,p.North,Mathf.Max(1.1f,TurnRadius*Girth(in p)));
            if(depth>0) state.Pace*=Mathf.Lerp(1,.7f,depth/.7f);
            float clearance=Relative(p.East,p.North,a.ground).sqrMagnitude;
            // The family runs down one corridor, unless that leads past what this one flees from.
            bool shared=p.Running && !p.Predator && (p.Alert==Vector2.zero || Vector2.Dot(a.path.forward,p.Alert)>.3f);
            var route=Navigate(ref a,shared?Lane(in a):state.Goal,dt,clearance);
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
                int pieces=step.sqrMagnitude<=.15f*.15f?1:2;
                if(World==0 && step.sqrMagnitude>.4f*.4f) pieces=Mathf.CeilToInt(step.magnitude/.2f);
                int part=1;
                while(part<pieces && Passage(in p,step*((float)part/pieces),clearance)) part++;
                if(part==pieces &&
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
            // One that lifts its head over a planted tuft takes nothing until it is down again.
            float chewed=0;
            int seeds=0;
            if(p.Graze>=.80f && !p.Running && p.Speed<.10f)
            {
                if(feeding)
                {
                    bool raised=(a.forage.Drawn || p.Species==FaunaKinds.Ferndiver) && p.Gaze.Bow<.7f;
                    chewed=a.forage.Bite(raised?0:dt,out seeds);
                }
                else if(a.crop && a.mind.act==FaunaAct.Graze) chewed=dt;
            }
            if(world==0) Digest(ref a,chewed,dt);
            else if(p.Species==FaunaKinds.Lowmane && feeding && chewed>0)
                a.dung.Eat(chewed,seeds);
            // DecideShy owns its meal. Rejecting an empty search every
            // frame would keep resetting its retry timer.
            if(p.Species==FaunaKinds.Ferndiver)
            {
                if(!a.food && a.forage.HasTarget) a.forage.Reject();
            }
            else if(!feeding && (p.Feeding || !a.food && a.mind.act!=FaunaAct.Graze)) a.forage.Reject();
            p.Feeding=feeding;
            p.FeedingOn=feeding?a.forage.PlantName:null;
            p.Plant=feeding?plant:Vector2.zero;
            p.Graze=Mathf.MoveTowards(p.Graze,feeding || a.crop?1:0,dt*(p.Running?5:1.4f));
            if(p.Species!=FaunaKinds.Ledgehorn)
                p.Leap=a.mind.act==FaunaAct.Play && a.mind.span>0 && p.Speed>.8f?Mathf.Sin(Mathf.PI*Mathf.Clamp01(a.mind.span/.44f)):Mathf.MoveTowards(p.Leap,0,dt*4);
            // A climber on its shelf turns its head by itself. A lookout with nothing
            // to stare at sweeps the country from side to side.
            if(p.Species!=FaunaKinds.Ledgehorn || feeding || p.Alert!=Vector2.zero) p.Attention=Mathf.MoveTowards(p.Attention,
                feeding?FaunaSight.Aside(p.Direction,plant.normalized):p.Focus!=Vector2.zero?FaunaSight.Aside(p.Direction,p.Focus.normalized):
                p.Alert!=Vector2.zero?FaunaSight.Aside(p.Direction,-p.Alert):p.Watching?.67f*p.Gaze.Sway:0,dt*4);
        }

        // Keep each supporting sole fixed in arc metres until it unloads.
        // Resolve the actual triangle under it, not just the centre-plane
        // normal. Bounds limit extension when a hoof approaches a ledge.
        static void PlantFeet(ref Animal a,Vector3 up,Vector3 forward,float dt)
        {
            ref var p=ref a.pose;
            float span=FaunaTemper.Of(p.Species).Foot.Reach;
            Vector3 right=Vector3.Cross(up,forward);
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
                    elevation=Mathf.Clamp(Vector3.Dot(delta,up),-span,span);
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
                        elevation=Mathf.Clamp(elevation+(y-a.ground-ground.y)*up.y/p.Scale,-span,span);
                }
                elevation+=.075f*Mathf.Sin(Mathf.PI*anchor.step);
                if(i<4) p.Soles[i]=elevation;
                else p.RearSoles[i-4]=elevation;
            }
        }

        void Remove(int i)
        {
            uint group=animals[i].pose.Herd;
            Release(in animals[i]);
            var spare=new Animal{trail=animals[i].trail,feet=animals[i].feet};
            animals[i].forage.Reject();
            animals[i]=animals[--Count];
            animals[Count]=spare;
            Census(group);
        }

        void Clear()
        {
            hart=default;
            shoreCount=0; shoreReport=0;
            banks=0; surveyAt=0; lastBankReport=-1; warnings.Clear(); taken.Clear(); missedTips.Clear();
            while(Count>0) Remove(Count-1);
            herd.Reset();
            Detours=Rendered=first=0;
            world=-1;
            tracked=false;
            CarcassCount=0;
            Unstage();
            ClearColonies();
            ClearKites();
            leafturners?.Clear();
            LeaveRays();
            LeavePocketbills();
            LeaveTuftlings();
            wings?.Dispose(); tubes?.Dispose();
            wings=tubes=null;
            WickEyes.Clear();
            wickNests.Clear();
            wickReport=float.PositiveInfinity;
            calls=cueCount=bandCount=sighted=senseTurn=0;
            Array.Clear(cries,0,cries.Length);
            sunCheck=0;
            Array.Clear(heard,0,heard.Length);
            Array.Clear(shies,0,shies.Length);
            Array.Clear(known,0,known.Length);
            Detector.Reset();
        }

        public void Tick(float dt,bool draw=true)
        {
            draw&=SystemInfo.supportsInstancing;
            if(disposed) return;
            CheckFeedingSites();
            if(dt>0) MeasureFrame();
            colonies?.ExpireCellars();
            Tend(dt,draw);
            Rim(draw);
            if(World==Ochre && draw && !game.InOrbit && !game.Route.Active && !game.Lost && game.OverGround<60)
            {
                Gardens();
                Cellars(dt);
                Colonies.Duskflakes();
            }
            if(game.InOrbit || game.Route.Active || game.OverGround>Ceiling || game.Lost)
            {
                if(world!=-1) Clear();
                if(dt>0) Detector.Tick(game,this,dt);
                return;
            }
            east=game.Latitude*Radius;
            north=game.SurfaceAngle*Radius;
            var observer=game.weather.GroundObserver;
            double x=east+observer.x,z=north+observer.y;
            if(world!=World || seed!=Seed(World) || terrain!=ReliefMap.Revision || DistanceSq(x-eyeX,z-eyeZ)>Range*Range)
            {
                if(world!=-1) Clear();
                seed=Seed(World); terrain=ReliefMap.Revision;
                world=World;
                dug=GroundLedger.Count;
            }
            eyeX=x;
            eyeZ=z;
            bool native=HasHerds(world);
            if(native && dt>0)
            {
                // A guest can start moving before the landing survey is warm.
                bool landing=arriving && World==0 && KeepnutPair.Arrived;
                LifeAtlas.Tick(x,z,landing?LandingSurveyMs:arriving?ArriveMs:SurveyMs);
                arriving=landing && !LifeAtlas.Settled(x,z);
            }
            height=game.Local.Position.y;
            var rotation=game.Rotation;
            inverse=Quaternion.Inverse(rotation);
            walking=game.Outside;
            pilot=rotation*game.transform.position;
            velocity=game.Local.Velocity;
            avoid=ShipReach(game.Output,velocity);
            dt=Mathf.Min(dt,.1f);
            if(dt>0)
            {
                if(world==0 && hart.pose.Id==0 && flora && flora.pairs.hart.claim.Held)
                {
                    int wild=Live(flora.pairs.hart.claim.first);
                    if(wild>=0 && Claimed(animals[wild].pose.Id)) LeaveHerd(wild);
                }
                StrikeAnimals(dt);
                flora?.AdvanceForage(dt);
            }
            bool followed=dt>0 && game.Crew?.Get<CrewWildlife>()?.Follow(this,dt)==true;
            if(!native && Count==0 && CarcassCount==0)
            {
                Rendered=0;
                if(dt>0) Detector.Tick(game,this,dt);
                return;
            }
            if(dt>0) { ObserveCrew(); Listen(dt); for(int i=0;i<cries.Length;i++) cries[i].age+=dt; }
            Gather(x,z,followed || dt<=0);
            if(dt>0 && !followed)
            {
                Stage(dt);
                searches=2;
                if(world==0) for(int i=0;i<Count;i++)
                {
                    SettleSpoil(ref animals[i]);
                    ClearFloor(ref animals[i]);
                }
                Muster(dt);
                Sense(dt);
                for(int i=0;i<Count;i++)
                {
                    ref var a=ref animals[i];
                    var ship=a.shove!=Vector2.zero?a.shove:Danger(in a);
                    a.shipward=ship!=Vector2.zero;
                    a.pose.Alert=a.shipward?ship:a.mind.flee;
                    a.menace=!a.shipward && a.mind.flee!=Vector2.zero?1:0;
                    (a.menaceEast,a.menaceNorth)=(a.mind.fromEast,a.mind.fromNorth);
                    a.shove=default;
                    if(a.shipward && velocity.sqrMagnitude>25*25) Offend(i);
                }
                PerceiveHunters(dt);
                herd.Prepare(this,dt);
                for(int i=0;i<Count;i++) Decide(i,dt);
                PlotFamilies(dt);
                // Rotate the first planning slot when several members need
                // the shared search in the same frame.
                for(int i=0;i<Count;i++) Move((first+i)%Count,dt);
                ResolveHunts(dt);
                Tow();
                if(Count>0) first=(first+2)%Count;
            }
            draw&=!Sightlines.Of(game,game.eyes).Empty;
            if(draw) GeometryUtility.CalculateFrustumPlanes(game.eyes,planes);
            if(world==0) PastureFloor(dt,draw);
            Rendered=0;
            int detailed=0;
            var camera=game.eyes.transform.position;
            if(draw)
            {
                models.Look(game.eyes);
                Hearths?.DrawThatchcurls(models,game.EcologyTime);
                DrawStitchcases(camera);
                if(world==0 && flora) DrawLeafturners(camera);
            }
            var pulse=new FaunaBeat(LifeClock.Now,dt);
            for(int i=0;i<Count;i++) animals[i].pose.Dependents=0;
            for(int i=0;i<Count;i++)
            {
                ref readonly var calf=ref animals[i].pose;
                int mother=calf.Age==FaunaAge.Juvenile?Live(calf.Predator?calf.Mother:calf.Guardian):-1;
                if(mother>=0) animals[mother].pose.Dependents++;
            }
            for(int i=0;i<Count;i++)
            {
                ref var animal=ref animals[i];
                ref var p=ref animal.pose;
                p.Position=inverse*Relative(p.East,p.North,animal.ground);
                var up=Lean(animal.slope,p.Species);
                p.Normal=inverse*up;
                p.Up=inverse*Vector3.up;
                var dir=Bearing(animal.heading);
                var forward=Vector3.ProjectOnPlane(new Vector3(dir.x,0,dir.y),up).normalized;
                p.Forward=inverse*forward;
                if(followed)
                {
                    // A packet replaces the whole pose. Breath is local.
                    p.Breath=animal.breath;
                    p.Breathe(dt);
                    p.Gaze=animal.gaze;
                }
                if(dt>0) FaunaSight.Advance(ref p,animal.heading,Night || Torpid(in p),in pulse);
                (animal.breath,animal.gaze)=(p.Breath,p.Gaze);
                if(dt>0) Call(ref animal);
                if(dt>0) PlantFeet(ref animal,up,forward,dt);
                p.Lip=Lips(ref animal);
                if(world==2 && p.Species==FaunaKinds.Lowmane)
                    LowmaneFloor(ref animal,followed?0:dt,draw);
                if(!draw) continue;
                float distance=(p.Position-camera).sqrMagnitude;
                if(distance>Range*Range ||
                    !GeometryUtility.TestPlanesAABB(planes,new Bounds(p.Position+p.Normal*.87f,Vector3.one*4))) continue;
                bool near=distance<54*54 && detailed<8;
                if(near) detailed++;
                models.Draw(in p,near);
                Rendered++;
            }
            if(world==0) PastureStep(dt,draw,in pulse);
            ShowCarcasses(draw,camera,ref detailed);
            if(dt>0) flora?.Brush(this,dt);
            if(draw) DrawBanks();
            if(!native)
            {
                if(draw) models.Flush();
                if(dt>0) Detector.Tick(game,this,dt);
                return;
            }
            TickColonies(dt,draw);
            TickKites(dt,draw);
            Foldrays(dt,draw);
            Pocketbills(x,z,draw);
            Tuftlings(dt,draw);
            Wickwings(draw);
            if(dt>0) Rove(dt,followed);
            ShowFar(draw,camera);
            if(draw) models.Flush();
            if(dt>0) Detector.Tick(game,this,dt);
        }

        // Where the lips are wanted. Guests work it out from the act and their
        // own ground, so the surface of a pool is never sent.
        float Lips(ref Animal a)
        {
            ref readonly var p=ref a.pose;
            // The mouth follows the edge of a fan down as it shortens, and stays at
            // that height until the head has come up again.
            if(p.Act!=FaunaAct.Graze || p.Graze<.02f && !p.Feeding) a.fan=0;
            else if(p.Feeding) a.fan=flora && flora.FanRim(p.East+p.Plant.x,p.North+p.Plant.y,out float rim)?
                Mathf.Clamp((rim-a.ground-.03f)/p.Scale,FaunaGestures.FanLip,.9f):0;
            if(a.fan>0) return a.fan;
            switch(p.Act)
            {
                case FaunaAct.Drink: case FaunaAct.Wade:
                    return Mathf.Clamp((Depth(p.East+p.Focus.x,p.North+p.Focus.y,a.ground)-(p.Act==FaunaAct.Wade?.10f:.015f))/p.Scale,-.45f,.7f);
                case FaunaAct.Nurse: return p.Maturity<1?.60f/p.Scale:0;
                default: return .1f;
            }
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
            Homes.Cleared-=Built;
            Clear();
            Hearths?.Dispose();
            Hearths=null;
            frost?.Dispose();
            frost=null;
            UnityEngine.Object.Destroy(clutch);
            UnityEngine.Object.Destroy(eggSkin);
            UnityEngine.Object.Destroy(entrance);
            UnityEngine.Object.Destroy(earth);
            models.Dispose();
            disposed=true;
        }
    }
}
