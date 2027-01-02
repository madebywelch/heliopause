using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Carries its own sweep history. Stowing it or losing the ship's
    // instrument bus cannot affect the other receiver.
    public sealed class HandheldScanner
    {
        readonly LifeDetector receiver=new();
        public const float Range=LifeDetector.IdentificationRange;
        // Animals live out to 250 m. Plants are told apart much nearer than that.
        const float Farthest=240, Meadow=150;
        // They still show for a while after that. Then the screen says so.
        const float Horizon=300;
        // Seconds to come to rest, and how fast the view may swing meanwhile.
        const float Rest=1.1f, Swing=5;
        public enum Verdict { None, Read, Steady, TooFar, Blocked }
        public bool Operating => receiver.Operating || Aiming;
        public int Count => receiver.Count;
        public float Heading { get; private set; }
        public float Bearing => receiver.Bearing;
        public int Focus { get; private set; }=-1;
        public LifeDetector.Track this[int index] => receiver[index];

        public bool Aiming { get; private set; }
        public string Name { get; private set; }
        public string Detail { get; private set; }
        // Readings without a full ecology, animal or mineral profile.
        internal const string FloraFamily="FLORA";
        internal string Family { get; private set; }
        public float Distance { get; private set; }
        public FloraEcology? Plant { get; private set; }
        public float Remaining { get; private set; }
        internal float Ripeness { get; private set; }=-1;
        public LifeDetector.Profile? Animal { get; private set; }
        public float? MarineDepth { get; private set; }
        public bool MarineJuvenile { get; private set; }
        // Why there is or is not a reading. Away is how far off its subject is.
        public Verdict State { get; private set; }
        public Lookout.Obstacle Blocker { get; private set; }
        // In the largest letters on the screen, and a line that explains it.
        public string Notice => State switch {
            Verdict.TooFar=>"TOO FAR",Verdict.Blocked=>"BLOCKED",Verdict.Steady=>"HOLD STEADY",_=>null
        };
        public string Reason => State==Verdict.TooFar?$"Reads within {Limit:0} m":State!=Verdict.Blocked?null:Blocker switch {
            Lookout.Obstacle.Ship=>"Hull in the way",Lookout.Obstacle.Ground=>"Ground in the way",
            Lookout.Obstacle.Trunk=>"Tree in the way",_=>"Something in the way"
        };
        public float Away { get; private set; }
        public float Limit { get; private set; }
        public float Steadiness { get; private set; }
        public float Certainty { get; private set; }
        // 2 is everything, 1 leaves out role, age and diet, 0 is a name.
        public int Detailed { get; private set; }
        // An animal under the mark that could be read, before anyone aims.
        public bool Sighted { get; private set; }
        public float? Assay { get; private set; }
        // Where the ore lies when it is not at the mark itself.
        internal string Where { get; private set; }
        // The roof of a hidden stock. It names no metal and has no grade.
        public bool Leached { get; private set; }
        FloraField flora;
        uint? aimedAnimal;
        Vector3 held;
        internal Collider RimRock { get; private set; }
        internal Matter RimOre { get; private set; }
        internal float RimStart { get; private set; }
        internal readonly Vector3[] Rim=new Vector3[64];
        bool flashed;

        readonly RaycastHit[] stones=new RaycastHit[8];

        public void Forget(uint id)
        {
            receiver.Forget(id);
            if(aimedAnimal==id) ClearAim(Aiming);
            ChooseFocus();
        }

        void ClearAim(bool aiming=false)
        {
            aimedAnimal=null;
            Aiming=aiming;
            Name=Detail=Family=null;
            Distance=Remaining=Away=Limit=Certainty=0;
            State=Verdict.None;
            Blocker=Lookout.Obstacle.None;
            Detailed=2;
            Plant=null;
            Ripeness=-1;
            Animal=null;
            MarineDepth=null;
            MarineJuvenile=false;
            Assay=null;
            Where=null;
            Leached=false;
        }

        internal void Reset()
        {
            ClearAim();
            RimRock=null;
            flashed=false;
            Focus=-1;
            Steadiness=0;
            Sighted=false;
            receiver.Reset();
        }

        internal void Tick(Expedition game,float dt)
        {
            if(game.Paused || game.AtTitle)
            {
                Reset();
                return;
            }
            var eye=game.eyes.transform;
            bool surface=!game.InOrbit && !game.Route.Active && game.Fauna!=null;
            if(!surface) Reset();
            var ray=new Ray(eye.position,eye.forward);
            var forward=game.Rotation*eye.forward;
            bool aiming=!game.Writing && game.Zooming && (surface || (game.Model && !game.Outside));
            Steadiness=!aiming?0:Mathf.MoveTowards(Steadiness,Vector3.Angle(held,forward)<=Swing*dt?1:0,dt/Rest);
            held=forward;
            if(aiming)
            {
                Identify(game,ray,surface);
                game.Book?.Remember(this);
            }
            else if(Aiming)
            {
                flashed=false;
                ClearAim();
            }
            Sighted=!aiming && surface && Readable(game,ray);
            if(!surface) return;
            if(forward.x*forward.x+forward.z*forward.z<.0001f)
                forward=game.Rotation*game.transform.forward;
            Heading=Mathf.Repeat(Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg,360);
            receiver.Sweep(game,game.Fauna,dt,Heading,eye.position,true);

            ChooseFocus();
        }

        void ChooseFocus()
        {
            // Look toward any return to read it. Nearer wins a bearing tie.
            Focus=-1;
            float best=181;
            for(int i=0;i<Count;i++)
            {
                float angle=Mathf.Abs(Mathf.DeltaAngle(0,this[i].Bearing));
                if(angle>=best) continue;
                best=angle;
                Focus=i;
            }
        }

        // Broadest outline of a body with these radii, in metres.
        static float Extent(Vector3 radii) => 2*Mathf.Sqrt(radii.x*radii.y*radii.z/Mathf.Min(radii.x,Mathf.Min(radii.y,radii.z)));

        // How far off something of this breadth can be read. A steady hand and
        // a longer lens gather more light from it. Anything reads at the range
        // of the sweep, and past the last animals in the field nothing does.
        internal static float Reach(float extent,float magnification,float steady,float clarity) => clarity*
            Mathf.Clamp(Range*extent*Mathf.Sqrt(magnification)*(1+.8f*steady),Range,Farthest);

        // The view a lens is measured against. The walking eye has it.
        static float Magnify(float fov) => Mathf.Tan(32*Mathf.Deg2Rad)/Mathf.Tan(.5f*fov*Mathf.Deg2Rad);

        // Fine detail goes first, then the outline. The name goes last.
        bool Settle(float distance,float extent,float magnification,float clarity)
        {
            Away=distance;
            Limit=Reach(extent,magnification,1,clarity);
            bool read=distance<=Reach(extent,magnification,Steadiness,clarity);
            State=read?Verdict.Read:distance<=Limit?Verdict.Steady:Verdict.TooFar;
            if(!read) return false;
            Detailed=distance<=Mathf.Max(Range*clarity,.5f*Limit)?2:distance<=.8f*Limit?1:0;
            Certainty=clarity*(1-.35f*Mathf.InverseLerp(.5f*Limit,Limit,distance));
            return true;
        }

        // The nearest body on the line, or failing that one a hair beside it.
        // Nobody holds an instrument stiller than a fifth of a degree.
        const float Tremor=.0035f;
        static (int land,int marine,float distance,bool exact) Body(Expedition game,Ray ray)
        {
            int land=-1,marine=-1;
            float best=Horizon;
            bool exact=false;
            float Off(Vector3 to,out float slack)
            {
                float along=Mathf.Max(0,Vector3.Dot(to,ray.direction));
                slack=Tremor*along;
                return (to-along*ray.direction).magnitude-slack;
            }
            bool Nearer(float struck,float beside)
            {
                bool hit=struck<Horizon;
                float distance=hit?struck:beside;
                if(exact && !hit || exact==hit && !(distance<best) || !(distance<Horizon)) return false;
                best=distance;
                exact=hit;
                return true;
            }
            for(int i=0;i<game.Fauna.Count;i++)
            {
                var animal=game.Fauna[i];
                if(Off(animal.Position-ray.origin,out float slack)>3*animal.Scale) continue;
                if(Nearer(BodyHit(ray,animal,0),BodyHit(ray,animal,slack))) (land,marine)=(i,-1);
            }
            for(int i=0;i<(game.Marine?.Count??0);i++)
            {
                var swimmer=game.Marine[i];
                if(Off(swimmer.Position-ray.origin,out float slack)>swimmer.Body.magnitude) continue;
                var inverse=Quaternion.Inverse(Quaternion.LookRotation(swimmer.Forward,swimmer.Up));
                float Hit(float more) => Ellipsoid(inverse*(ray.origin-swimmer.Position),inverse*ray.direction,swimmer.Body+more*Vector3.one);
                if(Nearer(Hit(0),Hit(slack))) (land,marine)=(-1,i);
            }
            return (land,marine,best,exact);
        }

        static float Size(Expedition game,int land,int marine) => land>=0?
            Extent(FaunaModels.Build(game.Fauna[land].Species).Girth)*game.Fauna[land].Scale:Extent(game.Marine[marine].Body);

        // Whether raising the instrument here would read an animal.
        static bool Readable(Expedition game,Ray ray)
        {
            var (land,marine,distance,_)=Body(game,ray);
            if(game.Fauna.Hearths is { } hearths && hearths.Read(ray,Horizon,out int keeper,out float at,out _))
            {
                var view=game.Lookout.Look(ray,at);
                return view.Distance>=at-.05f && at<=Reach(keeper>=0?.48f:4,Magnify(Inventory.Zoomed),1,view.Clarity);
            }
            if(land<0 && marine<0) return false;
            var sight=game.Lookout.Look(ray,distance);
            return sight.Clear && distance<=Reach(Size(game,land,marine),Magnify(Inventory.Zoomed),1,sight.Clarity);
        }

        void Identify(Expedition game,Ray ray,bool surface)
        {
            ClearAim(true);
            var sight=game.Lookout.Look(ray,Horizon);
            float limit=sight.Distance,magnification=Magnify(game.eyes.fieldOfView);
            // The vessel stays in deck coordinates even during a transfer. Only
            // the living crown above the ceramic collar is a valid specimen.
            if(game.Model && !game.Outside)
            {
                float rangeToLeaves=Ellipsoid(ray.origin-new Vector3(2.11f,1.43f,5.88f),
                    ray.direction,new Vector3(.33f,.31f,.32f));
                if(rangeToLeaves<limit)
                {
                    Distance=Away=rangeToLeaves;
                    Family=FloraFamily;
                    Name="Atrium fern";
                    Detail="Cultivated";
                    State=Verdict.Read;
                    Certainty=1;
                    return;
                }
            }
            if(surface && game.Fauna.Hearths is { } hearths &&
                hearths.Read(ray,limit,out int keeper,out float at,out string activity))
            {
                if(!Settle(at,keeper>=0?.48f:4,magnification,sight.Clarity)) return;
                (Family,Name)=keeper>=0?("FAUNA","Hearthkeeper"):("HABITAT","Keeper hearth");
                if(keeper>=0) aimedAnimal=hearths[keeper].Id;
                Distance=at;
                Detail=activity;
                return;
            }
            // Resolve the nearest visible surface before copying any attributes.
            // Marine and terrestrial IDs are separate namespaces.
            var (land,marine,distance,_)=surface?Body(game,ray):(-1,-1,0,false);
            bool animal=land>=0 || marine>=0,seen=animal && distance<=limit;
            if(surface)
            {
                if(OceanWorld.World==OceanWorld.Ochre &&
                    game.Fauna.Colonies.Chimney(ray,seen?distance:limit,out float chimney,out Matter ore,out float grade))
                {
                    ReadOre(ore,grade,chimney,sight.Clarity);
                    return;
                }
                // Only the simplified trunk physics shell can precede its bark mesh.
                if(!flora) flora=game.weather.GetComponent<FloraField>();
                float reach=Mathf.Min(Meadow,sight.Obstacle==Lookout.Obstacle.Trunk?limit+.04f:limit);
                if(flora && flora.Identify(ray,seen?Mathf.Min(reach,distance):reach,out var plant,out var variety,out float range,
                    out var ecology,out float remaining,out float ripe) &&
                    // The grass around its legs does not hide an animal.
                    !(seen && range>.85f*distance))
                {
                    if(!Settle(range,ecology.Role switch {FloraRole.Canopy=>3,FloraRole.Understory=>1.2f,_=>.6f},magnification,sight.Clarity)) return;
                    Name=plant;
                    Detail=variety;
                    Distance=range;
                    Plant=ecology;
                    Ripeness=ripe;
                    Remaining=remaining;
                    return;
                }
            }
            if(!seen)
            {
                // Say when metal is in the way. A ridge only counts right in
                // front of an animal, or this would find what is hidden behind.
                if(sight.Obstacle is Lookout.Obstacle.Ship or Lookout.Obstacle.Object || animal && distance-limit<8)
                {
                    State=Verdict.Blocked;
                    Blocker=sight.Obstacle;
                    Away=limit;
                }
                else if(surface && sight.Obstacle==Lookout.Obstacle.Ground && limit<=Range) Mineral(game,ray,limit,sight.Clarity);
                return;
            }
            if(!Settle(distance,Size(game,land,marine),magnification,sight.Clarity)) return;
            Distance=distance;
            if(marine>=0)
            {
                var swimmer=game.Marine[marine];
                Name=swimmer.Name;
                Detail=swimmer.Activity;
                MarineDepth=swimmer.Depth;
                MarineJuvenile=swimmer.Juvenile;
            }
            else
            {
                var body=game.Fauna[land];
                aimedAnimal=body.Id;
                Name=body.Name;
                Detail=receiver.Observe(body);
                Animal=receiver.Describe(body);
            }
        }

        // Rock carries its ore with it, even as a loose stone far below the
        // reef. Open ground answers from the bodies that lie under it.
        void Mineral(Expedition game,Ray ray,float limit,float clarity)
        {
            // Look has already passed every pane and stopped at the ground.
            int count=Physics.RaycastNonAlloc(new Ray(ray.origin+ray.direction*(limit-.05f),ray.direction),stones,.1f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore), nearest=-1;
            for(int i=0;i<count;i++)
                if(GroundBed.Terrain(stones[i].collider) && (nearest<0 || stones[i].distance<stones[nearest].distance)) nearest=i;
            if(nearest<0) return;
            var hit=stones[nearest];
            var p=game.Rotation*hit.point;
            double east=game.Latitude*OceanWorld.Radius+p.x, north=game.SurfaceAngle*OceanWorld.Radius+p.z;
            // A mouth in the ground tells who lives below while nobody is to be seen.
            if(limit<=12)
            {
                if(!flora) flora=game.weather.GetComponent<FloraField>();
                if(flora && flora.Opening(east,north,out var plant,out bool down))
                {
                    (Family,Name,Detail)=(FloraFamily,plant,down?"Drawn into the ground":"The mouth of its tube");
                    Read(limit,clarity);
                    return;
                }
                if(OceanWorld.HasHerds(OceanWorld.World) && game.Fauna.Colonies.Opening(east,north,out down))
                {
                    (Family,Name,Detail)=("HABITAT","Stonepip burrow",down?"Stopped from within. They sleep":"Somebody is at home");
                    Read(limit,clarity);
                    return;
                }
            }
            var ore=SurfaceOre(hit,new(east,p.y+game.Local.Position.y,north),game.Rotation*-hit.normal,game.Rotation*ray.direction,
                out float grade,out var way,out float? nearby);
            if(ore==Matter.Rock)
            {
                Name="Bleached rock";
                Detail="Clay, rust. Ore may lie below";
                Leached=true;
                Read(limit,clarity);
                return;
            }
            if(ore<Matter.Quartz) return;
            ReadOre(ore,grade,limit,clarity);
            // A nearby or buried reading has no visible face to trace.
            if(!flashed && game.Outside && limit<=GroundTool.Range && GroundBed.Stone(hit.collider) &&
                Mathf.RoundToInt(GroundBed.OreTag(hit).y)==(int)ore)
                TraceRock(game.eyes.transform,hit,ore);
            float deep=math.length(way);
            if(nearby is float offset)
            {
                if(offset<.05f) Detail=Where="Nearby";
                else OrePosition(offset,"beside");
            }
            else if(deep>=.1f) OrePosition(deep,way.y<-.9f*deep?"down":"in");
        }

        // Once per press, walk out from the reading in the eye plane. Stop at
        // the first different surface, including soil covering the foot of the rock.
        // Keep the last visible points in tile space as the view zooms back out.
        void TraceRock(Transform eye,RaycastHit centre,Matter ore)
        {
            flashed=true;
            RimStart=Time.time;
            RimRock=centre.collider;
            RimOre=ore;
            var frame=RimRock.transform;
            var origin=eye.position;
            var ahead=centre.point-origin;
            for(int i=0;i<Rim.Length;i++)
            {
                float angle=i*(2*Mathf.PI/Rim.Length);
                var across=eye.right*Mathf.Cos(angle)+eye.up*Mathf.Sin(angle);
                var point=centre.point;
                bool Inside(float radius)
                {
                    if(!Physics.Raycast(origin,ahead+across*radius,out var edge,GroundTool.Range+3,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                        !GroundBed.Stone(edge.collider) || Mathf.RoundToInt(GroundBed.OreTag(edge).y)!=(int)ore) return false;
                    point=edge.point;
                    return true;
                }
                float lo=0,hi=.04f;
                while(hi<6 && Inside(hi)) { lo=hi; hi*=1.55f; }
                if(hi>=6) { Rim[i]=Vector3.positiveInfinity; continue; }
                for(int step=0;step<7;step++)
                {
                    float mid=(lo+hi)*.5f;
                    if(Inside(mid)) lo=mid;
                    else hi=mid;
                }
                Rim[i]=frame.InverseTransformPoint(point);
            }
        }

        // ClearAim clears the visible reading each frame. Only a fresh ore hit restores it.
        float lastMetres;
        string lastDigits,lastDirection,lastDetail,lastWhere;

        void OrePosition(float metres,string direction)
        {
            if(lastDigits==null || metres!=lastMetres)
            {
                // Compare the displayed tenths with the same rounding as {metres:0.0}.
                Span<char> digits=stackalloc char[16];
                bool fits=metres.TryFormat(digits,out int length,"0.0");
                if(!fits || !digits[..length].SequenceEqual(lastDigits.AsSpan()))
                {
                    lastDigits=fits?new string(digits[..length]):metres.ToString("0.0");
                    lastDirection=null;
                }
                lastMetres=metres;
            }
            if(direction!=lastDirection)
            {
                lastDirection=direction;
                lastWhere=lastDigits+" m "+direction;
                lastDetail=direction=="beside"?"Nearby · "+lastDigits+" m from aim":lastWhere;
            }
            Detail=lastDetail;
            Where=lastWhere;
        }

        internal static Matter SurfaceOre(RaycastHit hit,double3 face,float3 inward,float3 sight,out float grade,out float3 way,out float? nearby)
        {
            bool rock=hit.collider.name=="Fractured basalt";
            var tag=rock?GroundBed.OreTag(hit):default;
            var ore=(Matter)Mathf.RoundToInt(tag.y);
            nearby=null;
            way=default;
            grade=tag.x;
            int world=OceanWorld.World;
            if(rock && (ore!=Matter.Air || !Strata.Regional(world))) return ore;
            return Strata.Lens(world,face,inward,sight,rock,out grade,out way,out nearby);
        }

        void ReadOre(Matter ore,float grade,float distance,float clarity)
        {
            ref readonly var row=ref Ore.Of(ore);
            Name=row.Name;
            Detail=row.Mineral;
            Assay=grade;
            Read(distance,clarity);
        }

        void Read(float distance,float clarity)
        {
            Distance=Away=distance;
            State=Verdict.Read;
            Certainty=clarity;
        }

        internal static float Ellipsoid(Vector3 start,Vector3 direction,Vector3 radii)
        {
            var scale=new Vector3(1/radii.x,1/radii.y,1/radii.z);
            var o=Vector3.Scale(start,scale);
            var d=Vector3.Scale(direction,scale);
            float b=Vector3.Dot(o,d),k=d.sqrMagnitude,c=o.sqrMagnitude-1,h=b*b-k*c;
            if(h<0 || b>=0) return float.PositiveInfinity;
            return Mathf.Max(0,(-b-Mathf.Sqrt(h))/k);
        }

        // Animals use instanced animation. Fit the torso and feeding head in
        // their current body frame, preserving the ray parameter in metres.
        static float BodyHit(Ray ray,in FaunaContact animal,float slack)
        {
            if(animal.Scale<=0) return float.PositiveInfinity;
            var inverse=Quaternion.Inverse(Quaternion.LookRotation(animal.Forward,animal.Normal));
            float scale=animal.Scale;
            var start=inverse*(ray.origin-animal.Position)/animal.Scale;
            var direction=inverse*ray.direction/animal.Scale;
            float Part(Vector3 center,Vector3 radii) => Ellipsoid(start-center,direction,radii+slack/scale*Vector3.one);
            var build=FaunaModels.Build(animal.Species);
            float rest=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.067f,1,animal.Rest));
            float young=animal.LifespanYears>0?1-Mathf.Clamp01(animal.Maturity):0;
            // A hunter's vigilance is a crouch, not a raised head.
            float stalk=animal.Predator?animal.Vigilance:0, jump=animal.Pounce;
            float watch=animal.Predator?0:Mathf.Max(animal.Alarm,animal.Vigilance);
            float feed=animal.HeadGraze(build)*(1-Mathf.Max(watch,animal.Alarm))*(1-rest);
            float steer=Mathf.Clamp(animal.TurnRate*.44f,-1,1);
            float scan=Time.time*(.75f+.43f*Herd.Vigilance(animal.Id))+
                (animal.Id*2654435761u&65535)*17f/65535f;
            start.y+=.5f*(build.KneelBy+build.SitBy)*rest+FaunaBuild.Haunch*stalk-.285f*jump;
            start.z-=.078f*jump;
            float torso=Part(build.Chest,build.Girth);
            // The shoulders sink further than the hips, and so does the head.
            start.y+=(FaunaBuild.Creep-FaunaBuild.Haunch)*stalk+build.Stoop*feed;
            float pitch=(build.Bow*Mathf.Deg2Rad-.044f)*feed-.2f*watch+.12f*stalk+.10f*rest-.04f*young-.12f*jump;
            float yaw=(.105f+.118f*feed+.095f*watch)*Mathf.Sin(scan)*(1-stalk)+.045f*Mathf.Sin(3.1f*scan)
                -(.57f*Mathf.Max(watch,stalk)+.46f*feed)*animal.Attention-.27f*steer;
            Vector3 neck=build.Nape,skull=build.Head,radii=build.Cranium;

            var undo=Quaternion.Inverse(Quaternion.Euler(pitch*Mathf.Rad2Deg,-yaw*Mathf.Rad2Deg,0));
            start=neck+undo*(start-neck);
            direction=undo*direction;
            float head=Part(skull,Vector3.Scale(radii,Vector3.one+young*new Vector3(.23f,.19f,0)));
            return Mathf.Min(torso,head);
        }
    }

    public sealed partial class Instruments
    {
        void DrawOreRim(float w,float h)
        {
            var scanner=game.Pack.Scanner;
            float age=Time.time-scanner.RimStart;
            if(Event.current.type!=EventType.Repaint || age>=1.6f || !scanner.RimRock ||
                !scanner.RimRock.enabled || !scanner.RimRock.gameObject.activeInHierarchy || !game.Pack.ScannerEquipped) return;
            var frame=scanner.RimRock.transform;
            var rim=scanner.Rim;
            var ink=scanner.RimOre==Matter.Graphite?new Color(.84f,.80f,1):Color.Lerp(OreEye.Tint(scanner.RimOre),Color.white,.4f);
            float alpha=Mathf.SmoothStep(1,0,Mathf.InverseLerp(.55f,1.6f,age));
            lines.Clear();
            Vector3 previous=default;
            for(int i=0;i<=rim.Length;i++)
            {
                var local=rim[i%rim.Length];
                var p=float.IsFinite(local.x)?game.eyes.WorldToViewportPoint(frame.TransformPoint(local)):default;
                if(p.z>.1f && previous.z>.1f)
                {
                    var a=new Vector2(previous.x*w,(1-previous.y)*h);
                    var b=new Vector2(p.x*w,(1-p.y)*h);
                    // Leave a gap instead of bridging separate lobes of the outcrop.
                    if((a-b).sqrMagnitude<h*h*.04f) GlowEdge(a,b,ink,alpha,2.6f);
                }
                previous=p;
            }
            Plot(w,h);
            lines.Clear();
        }

        void DrawScanner(float w,float h)
        {
            var scanner=game.Pack.Scanner;
            float mx=w*.5f,my=h*.5f;
            if(!scanner.Aiming)
            {
                if(!scanner.Sighted) return;
                Fill(mx-3,my-3,6,6,Color.black);
                Fill(mx-2,my-2,4,4,water);
                return;
            }
            DrawOreRim(w,h);
            var tint=scanner.State switch {
                HandheldScanner.Verdict.Read or HandheldScanner.Verdict.Steady=>water,
                HandheldScanner.Verdict.None=>frost, _=>amber
            };
            for(int i=-1;i<=1;i+=2)
            {
                Fill(mx+i*9-5,my-2,10,4,Color.black);
                Fill(mx-2,my+i*9-5,4,10,Color.black);
                Fill(mx+i*9-4,my-1,8,2,tint);
                Fill(mx-1,my+i*9-4,2,8,tint);
            }
        }
    }
}
