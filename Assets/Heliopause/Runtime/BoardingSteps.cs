using System;
using UnityEngine;

namespace Heliopause
{
    // The fixed sill is also the FBX bind reference for landing gear and debris.
    // The moving pieces use a common frame at the hinge, in ship metres.
    public sealed partial class BoardingSteps : MonoBehaviour
    {
        static readonly Vector3 Hinge = new(2.218f,-.064f,-3.32f);
        const float Stroke = .989f, BaseLength = 1.552f, Length = BaseLength+Stroke, Sole = .083f;
        const float Duration = 1.5f;
        const float RampLow=-39;
        [SerializeField] Expedition game;
        [SerializeField] BoxCollider deck, toe;
        [SerializeField] BoxCollider[] guards;
        readonly Collider[] contacts = new Collider[32];
        readonly RaycastHit[] hits = new RaycastHit[16];
        readonly Transform[] posts = new Transform[4], grips = new Transform[4];
        Transform ramp, tongue;
        Quaternion bind, lastRotation;
        Vector3 lastPosition;
        float pitch, extension=Stroke;
        bool sampled, manualStow, pathBlocked, handSteps;
        float retry;

        public float Deployment { get; private set; } = 1;
        public bool Stowed => Deployment == 0;
        public bool Overturned => Grounded && (game.Rotation*Vector3.up).y < -.70f;
        // The ground holds the ship in a pose the stairs were not made for, or
        // leaves them no room. They stay folded clear of the opening.
        internal bool Parked => Overturned || parked;
        bool parked;
        public bool Requested => Laddered || Grounded && (Parked || !manualStow) || game.SpaceSteps;
        public bool Fallback { get; private set; }
        public bool CanOpen => Laddered || Deployment==1 && Requested && !pathBlocked && flight.Latched;
        public bool Ready => CanOpen && !Parked;
        internal string FlightState => Parked || pathBlocked ? "STEPS BLOCKED" :
            !Requested ? Stowed ? "STEPS STOWED" : "STEPS RETRACTING" :
            !Ready ? "STEPS DEPLOYING" : Fallback ? "STEPS / DROP" : "STEPS DOWN";
        public float Incline => pitch;
        public Vector3 RampTip { get; private set; }
        internal bool IsTread(in RaycastHit hit) =>
            hit.collider && (hit.collider==deck || hit.collider==toe || hit.collider==flight.Surface || visiting.ContainsKey(hit.collider)) &&
            Vector3.Dot(hit.normal,hit.transform.up)>.995f;
        bool Grounded => !game.Hovering && !game.InOrbit && !game.WaterSite;
        public string HatchHint => !Grounded ? game.Local.Sprung ? "Hold C at the helm to set down" : "Land before lowering the steps" :
            Overturned ? CanOpen ? "Top of the door is clear" : "Clearing the side door" :
            game.SideHatchOpen ? "Close side door before moving steps" : pathBlocked ? "Steps blocked" :
            Folding && game.Outside && !CanOpen && InStairSweep ? "Stand clear of steps" :
            Occupied && Ready ? "Stand clear of steps" :
            game.ManualDoors && !CanOpen ? handSteps ? "Lowering steps by hand" : "E   Lower steps by hand" :
            !Requested ? Stowed ? "E   Lower steps" : "Raising steps" :
            !Ready ? "Lowering steps" : Fallback ? "Check drop at steps" : "Steps down";

        public void Initialize(Expedition owner)
        {
            game = owner;
            BoxCollider Part(string name, Vector3 size)
            {
                var part = new GameObject(name).AddComponent<BoxCollider>();
                part.transform.SetParent(transform.parent,false);
                part.size = size;
                return part;
            }
            deck = Part("Steps",new(1.312f,.10f,1.026f));
            toe = Part("Toe board",new(1.392f,.058f,.944f));
            guards = new[] { Part("Rail",Vector3.one), Part("Rail",Vector3.one) };
            Bind();
            Pose();
#if UNITY_EDITOR
            foreach(Transform child in transform)
                if(child.name.StartsWith("Boarding ",StringComparison.Ordinal))
                    UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(child);
#endif
        }

        void Awake()
        {
            if(!Kestrel) Bind();
        }

        void Bind()
        {
            Transform Part(string name) => transform.Find("Boarding "+name)
                ?? throw new InvalidOperationException("Missing boarding mesh "+name+". Rebuild Hull.fbx.");
            bind = transform.Find("Gear").rotation;
            ramp = Part("ramp");
            tongue = Part("tongue");
            for(int i=0;i<4;i++)
            {
                string key = (i<2 ? "Aft " : "Fore ") + (i%2==0 ? "In" : "Out");
                posts[i] = Part(key+" post");
                grips[i] = Part(key+" grip");
            }
            pitch = AngleFor(-1.096f);
        }

        static float AngleFor(float floor) =>
            (Mathf.Atan2(Sole,Length)-Mathf.Asin((Hinge.y-floor) /
                Mathf.Sqrt(Length*Length+Sole*Sole)))*Mathf.Rad2Deg;

        static Quaternion Tilt(float degrees) => Quaternion.AngleAxis(degrees,Vector3.forward);

        bool HitsGround(Vector3 center,Vector3 half,Quaternion pose) => HitsGround(center,half,pose,contacts);

        static bool HitsGround(Vector3 center,Vector3 half,Quaternion pose,Collider[] contacts)
        {
            int n=Physics.OverlapBoxNonAlloc(center,half,contacts,pose,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++) if(HullSweep.Firm(contacts[i])) return true;
            return n==contacts.Length;
        }

        bool InStairSweep => HoistSweep(game.transform.position);

        bool Occupied => Folding ? game.Outside && InStairSweep || !game.Outside && game.transform.position.x*Out>game.Hull.Entry.Seal-.56f && Mathf.Abs(game.transform.position.z-stairFoot.z)<1.1f :
            game.Outside || game.transform.position.x>1.47f && Mathf.Abs(game.transform.position.z-RampStart.z)<.84f;

        internal void Settle(float deployment,bool stowed,float incline,float reach,bool climbed=false)
        {
            // A ladder follows its door. A save from the time of the stairs has nothing to say.
            // One that somebody hangs on is out as it was, or it would go from under him.
            if(Laddered)
            {
                if(climbed) { Set(incline,deployment,reach); return; }
                float open=game.HatchRequested ? 1 : 0;
                Set(open,Deployment,0);
                return;
            }
            handSteps=false;
            (Deployment,manualStow,pitch,extension)=(deployment,stowed,incline,reach);
            Pose();
        }

        public bool Toggle()
        {
            if(Laddered || game.ManualDoors || !Grounded || Overturned || game.Lost || game.SideHatchOpen || game.Outside || pathBlocked ||
                !manualStow && Occupied) return false;
            manualStow=!manualStow;
            return true;
        }

        public void Deploy()
        {
            if(Laddered || !Grounded || game.Lost || game.SideHatchOpen || game.Outside && (!Folding || InStairSweep)) return;
            manualStow=false;
            handSteps=game.ManualDoors;
        }

        // Query the whole panel and handrail envelope. A sparse line of rays
        // can miss a boulder between the hinge and the toe. Keep ship colliders
        // out of this query, including the isolated rain catchment layer.
        bool Obstructed(float angle,float length)
        {
            var turn=Quaternion.AngleAxis(angle,Vector3.forward);
            const float halfHeight=(.935f+Sole)*.5f;
            var center=Hinge+turn*new Vector3(length*.5f,halfHeight-Sole,0);
            return HitsGround(center,new(length*.5f,halfHeight,.603f),turn);
        }

        // Test the boot path just beyond the last tread. A high corner may
        // carry the toe even on cross slopes, provided the centre is walkable.
        float Drop(Vector3 tip) => Gap(tip,Quaternion.identity,hits);

        static float Gap(Vector3 tip,Quaternion turn,RaycastHit[] hits,float ahead=.08f)
        {
            float nearest=float.PositiveInfinity;
            int count=Physics.RaycastNonAlloc(tip+turn*new Vector3(ahead,.26f,0),turn*Vector3.down,hits,3,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(HullSweep.Firm(hits[i].collider))
                    nearest=Mathf.Min(nearest,hits[i].distance);
            return Mathf.Abs(.26f-nearest);
        }

        void FitToGround()
        {
            Physics.SyncTransforms();
            // Try full reach first. Sweep the actual walking surface down to
            // first contact, then shorten the extension if it bridges a ledge.
            // If there is no reachable ground, leave the hatch accessible from
            // a cantilevered landing and warn the occupant before they step off.
            Fallback=true;
            float best=float.PositiveInfinity;
            for(int i=0;i<=7;i++)
            {
                float stroke=Stroke*(1-i/7f);
                float length=BaseLength+stroke;
                float low=RampLow, high=14;
                if(Obstructed(high,length)) continue;
                bool supported=Obstructed(low,length);
                if(supported)
                {
                    for(int j=0;j<12;j++)
                    {
                        float middle=(low+high)*.5f;
                        if(Obstructed(middle,length)) low=middle;
                        else high=middle;
                    }
                }
                else high=low;
                var end=Hinge+Quaternion.AngleAxis(high,Vector3.forward)*new Vector3(length,-Sole,0);
                float drop=Drop(end);
                bool walkable=supported && drop<.2f;
                float score=Mathf.Min(4,drop) + (walkable ? 0 : 1);
                if(score>=best) continue;
                best=score;
                pitch=high;
                extension=stroke;
                Fallback=!walkable;
                if(walkable) break;
            }
            // No length clears even in the raised position. This is a solid
            // obstruction across the hinge path, distinct from a steep drop.
            pathBlocked=float.IsPositiveInfinity(best);
        }

        void LateUpdate()
        {
            sillLamp?.Show(game.Power.Live && game.HatchAperture>0 && Treadless(Deployment,extension));
            treadLamps?.Show(TreadsDown(Deployment,extension) && game.systems.IsOn("Porch"));
            if(Laddered) { TickLadder(Time.deltaTime); return; }
            // Only someone at the door can lower a dead Swift's steps.
            // In flight the same request also opens the pressure valve.
            if(handSteps && (!game.ManualDoors || CanOpen || !Grounded)) handSteps=false;
            bool manual=handSteps || game.SpaceSteps;
            if(game.ManualDoors && !manual) return;
            // What the steps stood on is behind them once she lifts. At the next touchdown
            // they find the ground again, open hatch or not, until the struts are at rest.
            if(!Grounded) { sampled=false; flight.Stow(); }
            else if(!flight.Latched && Requested) flight.Slide(true,StepTime());
            if(Time.deltaTime<=0 || game.Lost || game.SideHatchOpen && (!Grounded || sampled && game.Local.Settled)) return;
            if(game.Outside && (!Folding || !Requested || Deployment==1 && game.Local.Settled || InStairSweep)) return;
            bool landed=Grounded;
            if(!landed) manualStow=false;
            // Over nothing at all the treads lie level with the deck.
            if(game.SpaceSteps && Deployment<1) pitch=-33;
            var site=game.weather.landscape;
            var position=site.gameObject.activeInHierarchy ? site.position : game.Local.Position;
            bool moved=landed && (!sampled || (lastPosition-position).sqrMagnitude>.000004f
                || Quaternion.Angle(lastRotation,game.Rotation)>.05f || Fallback && Time.time>=retry);
            if(moved)
            {
                lastPosition=position;
                lastRotation=game.Rotation;
                parked=game.Local.Embedded && !Overturned && ((game.Rotation*Vector3.up).y<.93f || !RoomForStairs());
                if(Parked)
                {
                    // The folded deck covers the door. Park it beyond the
                    // sill toward the keel, clear of the opening and terrain.
                    pitch=-68;
                    extension=Folding ? FoldAway : 0;
                    Fallback=pathBlocked=false;
                }
                else if(Folding) FitFold();
                else FitToGround();
                // Terrain colliders can still be streaming at touchdown.
                retry=Time.time+.5f;
            }
            sampled=landed;
            if(!landed) Fallback=pathBlocked=parked=false;
            float goal=Requested && !pathBlocked ? 1 : 0;
            if(goal==0 && Occupied) return;
            if(goal==0 && flight.Visible)
            {
                flight.Slide(false,StepTime());
                // Measure again on the next deployment, even on an unmoved hull.
                if(!flight.Visible) sampled=false;
                return;
            }
            if(Deployment==goal && !moved) return;
            // Finish Swift's powered stroke as the pilot stands up. Any extra
            // treads still have to extend and latch before CanOpen allows entry.
            bool swiftLanding=landed && goal==1 && game.Hull==ShipType.Swift && !game.ManualDoors;
            float duration=swiftLanding ? 1f : Folding ? 3.2f : Duration;
            Deployment=game.DoorTravel(Deployment,goal,Time.deltaTime,duration,manual);
            Pose();
            FitDrop();
        }

        // The underslung treads extend one at a time from the outer shoe.
        // The last one must clear the bank across its width and leave one
        // ordinary step to firm ground just beyond its leading edge.
        static readonly Vector3 Stride=new(.24f,-.155f,0);
        const int MaxTreads=4;
        const float HalfWidth=.43f;
        readonly DropFlight flight=new();

        static Vector3 Edge(Vector3 size) => new(size.x*.5f,size.y*.5f,0);
        internal static Vector3 Shoe(BoxCollider box) => box.transform.TransformPoint(box.center+Edge(box.size));
        internal static Vector3 Shoe(ShipPlan.Solid box) => box.center+box.rotation*Edge(box.size);

        bool OnDrop(Vector3 feet) => flight.Surface is { enabled:true } drop && drop.gameObject.activeInHierarchy &&
            (drop.ClosestPoint(feet)-feet).sqrMagnitude<.65f*.65f;

        float StepTime() => game.DoorSeconds(Time.deltaTime,handSteps || game.SpaceSteps);

        void FitDrop()
        {
            if(!Grounded || Deployment!=1 || !Requested || pathBlocked || Parked || !Fallback || game.Local.Embedded)
            {
                flight.Stow();
                return;
            }
            flight.Fit(deck.transform.parent,Shoe(Folding ? deck : toe),Quaternion.identity,Folding);
            if(flight.Count==0) return;
            flight.Slide(true,StepTime());
            Fallback=false;
        }

        void OnDisable()
        {
            sampled=false;
            flight.Stow();
        }

        // One flight per hull. The pilot's deck is stationary, a visitor sees it
        // translated and rotated. Cast in the same deck axes in both cases.
        internal sealed class DropFlight : IDisposable
        {
            BoxCollider drop;
            readonly Transform[] treads=new Transform[MaxTreads];
            Mesh tread,bracket;
            Material steel,grit,edge;
            float shown;
            Collider[] contacts;
            RaycastHit[] hits;
            float retry;
            Vector3 last;
            internal BoxCollider Surface => drop;
            internal int Count { get; private set; }
            internal bool Latched => shown==Count;
            internal bool Visible => shown>0;

            internal void Fit(Transform parent,Vector3 start,Quaternion turn,bool folding)
            {
                contacts??=new Collider[32];
                hits??=new RaycastHit[16];
                for(int i=1;i<=MaxTreads;i++)
                {
                    var end=start+turn*(Stride*i);
                    if(HitsGround(end+turn*new Vector3(-Stride.x*.5f,.98f,0),new(Stride.x*.5f,1.02f,HalfWidth),turn,contacts)) break;
                    var side=turn*Vector3.forward*.21f;
                    if(Gap(end,turn,hits)>.2f || Gap(end+side,turn,hits)>.2f || Gap(end-side,turn,hits)>.2f) continue;
                    if(!drop) BuildDrop(parent,folding);
                    drop.transform.SetPositionAndRotation(start,turn*Quaternion.FromToRotation(Vector3.right,Stride.normalized));
                    float length=Stride.magnitude*i;
                    drop.size=new(length,.04f,2*HalfWidth);
                    drop.center=new(length*.5f,-.02f,0);
                    Count=i;
                    if(shown>Count) Slide(true,0,true);
                    return;
                }
                Stow();
            }

            // A landed frame says whether the pilot reached the ground. The
            // ordinary stair and the extended stair both count as success.
            // Measure again as terrain streams in, even for an unchanged pose.
            internal void Follow(in CrewFrame frame,Transform parent,Vector3 tip,Vector3 start,Quaternion turn,
                ShipType ship,bool walk,float dt)
            {
                bool folding=ship.Plan!=null;
                if(!frame.Landed || frame.Ramp<=.999f || frame.RampBlocked || frame.RampFallback ||
                    frame.RampPitch< -42 || folding && frame.RampExtension>.9f)
                {
                    Stow();
                    return;
                }
                if(frame.RampStowed)
                {
                    if(Visible) Slide(false,dt);
                    if(!Visible) Stow();
                    return;
                }
                if(Time.time>=retry || (last-start).sqrMagnitude>.000004f)
                {
                    hits??=new RaycastHit[16];
                    // A hinged stair at its lower stop never found contact,
                    // even when the gap is shorter than a normal step.
                    bool atStop=!folding && frame.RampPitch==RampLow;
                    if(atStop || Gap(tip,turn,hits,folding ? .12f*ship.Entry.Out : .08f)>.2f)
                        Fit(parent,start,turn,folding);
                    else Stow();
                    last=start;
                    retry=Time.time+.5f;
                }
                // A late join can see an open door on the first frame. The
                // hatch already unlocked, so the flight is carrying weight.
                if(!Latched) Slide(true,dt,frame.Door>0);
                if(drop) drop.enabled=walk && Latched && Visible;
            }

            internal void Stow()
            {
                retry=0;
                Count=0;
                shown=0;
                if(drop && drop.gameObject.activeSelf) drop.gameObject.SetActive(false);
            }

            // The chain runs out of the shoe before the hatch unlocks. Only
            // the fully latched flight carries weight.
            internal void Slide(bool deploy,float dt,bool complete=false)
            {
                shown=complete ? Count : Mathf.MoveTowards(shown,deploy ? Count : 0,dt*6);
                drop.enabled=Latched;
                for(int i=0;i<MaxTreads;i++)
                {
                    treads[i].gameObject.SetActive(shown>i);
                    treads[i].localPosition=Vector3.right*((shown-i-1)*Stride.magnitude);
                }
                drop.gameObject.SetActive(Visible);
            }

            public void Dispose()
            {
                if(drop) Destroy(drop.gameObject);
                Destroy(tread);
                Destroy(bracket);
                Destroy(steel);
                Destroy(grit);
                Destroy(edge);
            }

            void BuildDrop(Transform parent,bool folding)
            {
                drop=new GameObject("Drop steps").AddComponent<BoxCollider>();
                var frame=drop.transform;
                frame.SetParent(parent,false);
                frame.gameObject.SetActive(false);
                Material Paint(string name,HullFinish.Kind kind,uint color)
                {
                    var rgb=HullFinish.Rgb(color);
                    return HullFinish.Create(name,kind,HullFinish.Place.Gear,rgb,rgb,0,.46f,0);
                }
                steel=Paint("Step frame",HullFinish.Kind.Metal,0x889197);
                grit=Paint("Step grip",HullFinish.Kind.Grit,0x292f32);
                edge=Paint("Step edge",HullFinish.Kind.Paint,0xda651d);
                var finishes=new[]{steel,grit,edge};
                var cast=new FreightCasting();
                var level=Quaternion.FromToRotation(Stride.normalized,Vector3.right);
                void Plate(float along)
                {
                    var at=Vector3.right*along;
                    for(int side=-1;side<=1;side+=2)
                        cast.Body(0,at+level*new Vector3(-114,-18,side*410),236,36,32,5,2,level);
                    for(int j=0;j<3;j++)
                        cast.Body(0,at+level*new Vector3(-38-j*77,-18,0),70,24,806,5,2,level);
                    cast.Body(1,at+level*new Vector3(-36,-5,0),52,10,792,3,1,level);
                    cast.Body(2,at+level*new Vector3(-6,-17,0),14,30,804,4,2,level);
                }
                if(folding)
                {
                    // Swift's smooth collider includes the last stride down to
                    // soil. Tie its new shoe to the lower cross pin (swift/ship.py).
                    var pin=new Vector3(-260,280,0);
                    var span=new Vector3(0,-16,0)-pin;
                    var angle=level*Quaternion.FromToRotation(Vector3.right,span.normalized);
                    for(int side=-1;side<=1;side+=2)
                        cast.Body(0,level*(pin+span*.5f+Vector3.forward*(side*410)),span.magnitude+24,38,32,5,2,angle);
                    Plate(0);
                    bracket=cast.Finish("Step shoe",finishes,out var paints);
                    bracket.UploadMeshData(true);
                    frame.gameObject.AddComponent<MeshFilter>().sharedMesh=bracket;
                    frame.gameObject.AddComponent<MeshRenderer>().sharedMaterials=paints;
                }
                float length=Stride.magnitude*1000;
                for(int side=-1;side<=1;side+=2)
                    cast.Body(0,new(length*.5f,-16,side*410),length,32,32,5,2);
                Plate(length);
                tread=cast.Finish("Drop tread",finishes,out var used);
                tread.UploadMeshData(true);
                for(int i=0;i<MaxTreads;i++)
                {
                    var part=new GameObject("Drop tread");
                    treads[i]=part.transform;
                    treads[i].SetParent(frame,false);
                    part.AddComponent<MeshFilter>().sharedMesh=tread;
                    part.AddComponent<MeshRenderer>().sharedMaterials=used;
                }
            }
        }

        bool RoomForStairs()
        {
            if(Folding) return !FoldHits(FoldHigh);
            FitToGround();
            return !pathBlocked;
        }

        internal static Vector3 RampEnd(Quaternion tilt,float reach) => Hinge+tilt*new Vector3(BaseLength+reach,-Sole,0);

        void Pose()
        {
            if(Folding) { PoseFold(); return; }
            // Unfold the nested deck, slide the tongue, swing the rails upright,
            // then extend the risers. Reverse the same path on departure.
            float Phase(float start,float span) => Mathf.SmoothStep(0,1,(Deployment-start)/span);
            var tilt=Quaternion.AngleAxis(Mathf.Lerp(90,pitch,Phase(0,.84f)),Vector3.forward);
            float reach=extension*Phase(.27f,.61f);
            float fold=Parked ? 90 : 90*(1-Phase(.48f,.27f));
            float rise=Parked ? 0 : .314f*Phase(.75f,.25f);
            var slide=Vector3.right*reach;
            var root=tilt*bind;
            ramp.SetPositionAndRotation(Hinge,root);
            tongue.SetPositionAndRotation(Hinge+tilt*slide,root);
            deck.transform.SetPositionAndRotation(Hinge+tilt*new Vector3(.672f,-.018f,0),tilt);
            toe.transform.SetPositionAndRotation(Hinge+tilt*new Vector3(.856f+reach,-.033f,0),tilt);
            RampTip=RampEnd(tilt,reach);
            for(int i=0;i<4;i++)
            {
                int side=i<2 ? -1 : 1;
                bool outer=i%2==1;
                var pivot=new Vector3(outer?1.465f:.17f,.084f,side*.565f);
                var swing=Quaternion.AngleAxis(-side*fold,Vector3.right);
                var basePoint=Hinge+tilt*(pivot-swing*pivot+(outer?slide:Vector3.zero));
                var turn=tilt*swing;
                posts[i].SetPositionAndRotation(basePoint,turn*bind);
                grips[i].SetPositionAndRotation(basePoint+turn*(Vector3.up*rise),turn*bind);
                if(outer) continue;
                var rail=guards[i/2];
                float span=1.295f+reach, height=.506f+rise;
                rail.size=new(span+.052f,height+.058f,.058f);
                rail.transform.SetPositionAndRotation(Hinge+tilt*pivot+turn*new Vector3(span*.5f,height*.5f,0),turn);
            }
        }
    }
}
