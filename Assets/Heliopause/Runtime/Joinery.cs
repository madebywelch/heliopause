using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Locker origins are on the two physical pins exported by cabin.py.
    // Translation is reserved for drawer runners and the telescoping door.
    public sealed partial class Joinery : MonoBehaviour
    {
        [SerializeField] Expedition game;
        [SerializeField] BoxCollider[] leaves;
        Part[] parts;
        Part[] panels;
        Part[] fittings;
        readonly Dictionary<string,int> keys=new();
        // Crews exchange one byte for each of the cutter's lockers. A hull whose
        // lockers do not open sends as many zeros, so all of them agree on the size.
        internal const int CutterFittings=35;
        static Vector3 CutterDrawer => Vector3.right*.370f;
        // After the lockers comes one byte for each blind. No hull has more of them.
        const int Blinds=4;
        internal const int CrewFittings=CutterFittings+Blinds;
        internal int FittingCount => toilet!=null || fittings!=null ? CrewFittings : 0;
        Part obstruction;
        internal bool WetOpen => panels is { Length: >0 } && panels[0].open;
        internal float WetProgress => panels is { Length: >0 } ? panels[0].progress : 0;
        public float WetAperture => Mathf.SmoothStep(0,1,WetProgress);
        internal static Vector3 PrivacyOffset(int index,float progress) =>
            Vector3.forward*((index==0?.565f:-.565f)*Mathf.SmoothStep(0,1,progress));
        const int CapsuleSegments = 8;
        float lowerY, sampleStep, radiusSquared;
        float obstructionUntil, partitionTime=.72f;

        sealed class Part
        {
            public BoxCollider shape;
            public Bounds closed;
            public Vector3 origin, slide, axis, hinge;
            public Quaternion orientation;
            public float angle, progress;
            public bool open, bathroom;
            public string title;
            public Part[] interlock;
            // A body of a hull with a plan, how far it goes, and what to call that
            // when it is not simply opened.
            public string body, forth, back;
            public float travel;
            public RollerBlind blind;

            public void Pose(float progress, out Vector3 position, out Quaternion rotation)
            {
                float t = Mathf.SmoothStep(0,1,progress);
                rotation = angle==0 ? Quaternion.identity : Quaternion.AngleAxis(angle*t,axis);
                position = origin + slide*t + (hinge-rotation*hinge);
            }
        }

#if UNITY_EDITOR
        public void Initialize(Expedition expedition)
        {
            game = expedition;
            var moving = new List<BoxCollider>();
            foreach (var mesh in GetComponentsInChildren<MeshRenderer>())
            {
                string name = mesh.name;
                if (!name.Contains("Drawer") && !name.Contains("Locker") && name!="GalleyRack" &&
                    !name.StartsWith("WetPanel",StringComparison.Ordinal)) continue;
                if (name=="AftLockers") continue;
                if (name.Contains("Locker") && mesh.transform.localPosition.sqrMagnitude<.01f)
                    throw new InvalidOperationException($"Missing hinge origin on {name}. Re-export Cabin.fbx.");
                var shape = mesh.gameObject.AddComponent<BoxCollider>();
                shape.center = mesh.localBounds.center;
                shape.size = mesh.localBounds.size;
                moving.Add(shape);
            }
            leaves = moving.ToArray();
        }
#endif

        void Awake()
        {
            if (!game || (!Kestrel.Active && (leaves==null || leaves.Length==0 || Array.Exists(leaves,leaf=>!leaf))))
            {
                Debug.LogError("Cabin joinery is unbound. Rebuild the scene with Shipyard.",this);
                enabled=false;
                return;
            }
            var motor=game.GetComponent<CharacterController>();
            sampleStep=(motor.height-2*motor.radius)/CapsuleSegments;
            lowerY=motor.center.y-(motor.height*.5f-motor.radius);
            // Expand each sample to cover the capsule midway to the next one.
            radiusSquared=motor.radius*motor.radius+sampleStep*sampleStep*.25f;
            if (Kestrel.Active) return;
            Physics.SyncTransforms();
            parts = Array.ConvertAll(leaves,Bind);
            BindSurveyorStores();
            IndexParts();
        }

        // The hauler's rooms have one moving leaf that holds air, with a plate on
        // each side of it. Everything else that opens stands in the plan, and there
        // are no more of them than the cutter has.
        internal void BindRig(ShipRig rig,KestrelModel model)
        {
            leaf=game.Hull.Air.Leaf(ShipAir.Control.WetRoom);
            var opening=rig.Plan.Door(leaf);
            if(game.Hull==ShipType.Heron) partitionTime=EngineeringDoor.TravelTime(rig,opening);
            var shape=rig.Leaf(leaf);
            var swing=rig.Plan.Find(rig.Plan.bodies,b=>b.name==opening.body,opening.body);
            string room=game.Hull.UtilityRoom ? "utility room" : game.Hull.Air.Title(ShipAir.Control.WetRoom)??"toilet";
            // A door on hinges turns about them. Its origin stays where it is.
            var moving=new List<Part>{ swing.kind=="hinge" ?
                new Part{shape=shape,closed=new Bounds(opening.center,opening.size),orientation=Quaternion.identity,title=room,axis=swing.axis,angle=swing.min,hinge=swing.pivot,bathroom=true} :
                new Part{shape=shape,closed=new Bounds(opening.center,opening.size),origin=shape.transform.position,orientation=shape.transform.rotation,
                    slide=swing.axis*swing.max,title=room,axis=Vector3.up,bathroom=true} };
            foreach(var touch in rig.Plan.touch)
            {
                if(!IsFitting(touch) || moving.Count>CutterFittings) continue;
                var body=rig.Plan.Find(rig.Plan.bodies,b=>b.name==touch.body,touch.body);
                Bounds? extent=null;
                void Reach(KestrelModel.Part piece)
                {
                    if(piece.Parent!=body.name) return;
                    var box=extent??piece.Bounds;
                    box.Encapsulate(piece.Bounds);
                    extent=box;
                }
                foreach(var whole in model.Parts)
                {
                    // A hull with channels draws every body by itself.
                    if(rig.Works!=null || body.name==StoreBody) Reach(whole);
                    else foreach(var piece in rig.Pieces(whole)) Reach(piece);
                }
                // The box of a drawer lies behind its front. A hand finds the front.
                if((rig.Works!=null || body.name==StoreBody) && extent is Bounds all && body.kind=="slide")
                {
                    var direction=body.axis*body.max;
                    int along=Mathf.Abs(direction.x)>Mathf.Abs(direction.z)?0:2;
                    var low=all.min;
                    var high=all.max;
                    if(direction[along]<0) high[along]=Mathf.Min(high[along],low[along]+.05f);
                    else low[along]=Mathf.Max(low[along],high[along]-.05f);
                    all.SetMinMax(low,high);
                    extent=all;
                }
                if(extent is not Bounds closed) continue;
                // Something to aim at. It stops nobody and moves with its front.
                var target=new GameObject(body.name+" front").AddComponent<BoxCollider>();
                target.isTrigger=true;
                target.transform.SetParent(rig.Body(body.name),false);
                (target.center,target.size)=(closed.center,closed.size);
                bool turns=body.kind=="hinge";
                float travel=body.max;
                var part=new Part{ shape=target,closed=closed,orientation=Quaternion.identity,body=body.name,travel=travel,
                    title=touch.label.StartsWith("Open ",StringComparison.Ordinal) ? touch.label[5..].ToLowerInvariant() : body.name.ToLowerInvariant(),
                    axis=body.axis,angle=turns ? travel : 0,hinge=turns ? body.pivot : default,slide=turns ? default : body.axis*travel };
                if(body.name=="Table") (part.forth,part.back)=("Fold the table away","Fold the table out");
                if(body.name==StoreBody) (stores,bin)=(part,rig.Solid(body.name,body.name));
                moving.Add(part);
            }
            foreach(var blind in RollerBlind.Fit(rig))
            {
                Bounds? span=null;
                foreach(var part in model.Parts)
                    if(part.Parent==blind.name) span=part.Bounds;
                if(span is not Bounds cloth || blinds.Count==Blinds) continue;
                blind.Offer(cloth.size.z);
                blinds.Add(new Part{ shape=blind.Reach,blind=blind,title="blind" });
            }
            moving.AddRange(blinds);
            parts=moving.ToArray();
            toilet=rig;
            // The drill ship's washroom wall already follows the visible panel.
            // A full-depth pad blocks the only space to stand between the bowl and sink.
            panel=rig.Works!=null ? new TouchPlate(rig.Root,opening.panels,Sign.Door,reach:TouchPlate.Proud*2) : rig.Control(leaf);
            panel.Show(0);
            IndexParts();
        }
        ShipRig toilet;
        string leaf;
        TouchPlate panel;
        internal TouchPlate WetPanel => panel;
        internal ShipRig Rig => toilet;
        // The front that covers a point, or its blind, for foam that sticks to it.
        internal Transform Under(Vector3 at)
        {
            if(parts==null) return null;
            foreach(var part in parts)
            {
                if(!part.shape || !part.shape.enabled || (part.shape.ClosestPoint(at)-at).sqrMagnitude>.0004f) continue;
                return part.blind ? part.blind.transform : part.shape.transform;
            }
            return null;
        }
        readonly List<Part> blinds=new();
        // Changes when a blind has come to rest elsewhere, for the light it lets in.
        internal int Shade
        {
            get
            {
                foreach(var part in blinds) if(!part.blind.Moving) shade=Mathf.RoundToInt(part.blind.Progress*15);
                return shade;
            }
        }
        int shade;

        internal void BindInterior(KestrelInterior cabin)
        {
            var moving=new List<Part>();
            void Attach(string name,string title,Vector3 slide,float angle=0,Vector3 hinge=default,bool bathroom=false)
            {
                var shape=cabin.Shape(name);
                moving.Add(new Part {shape=shape,closed=cabin.Envelope(name),orientation=Quaternion.identity,
                    slide=slide,title=title,axis=Vector3.up,angle=angle,hinge=hinge,bathroom=bathroom});
            }
            for(int i=0;i<2;i++)
            {
                Attach("Privacy"+i,"utility room",PrivacyOffset(i,1),bathroom:true);
                if(i==0)
                {
                    Attach(StoreBody,"ship stores",CutterDrawer);
                    stores=moving[^1];
                    bin=stores.shape;
                }
                Attach("Cold"+i,"pantry",default,83,new(-1.295f-.589f*i,0,-.309f));
            }
            for(int i=0;i<3;i++)
            {
                Attach("Boot"+i,"boot drawer",Vector3.left*.432f);
                Attach("Side"+i,"sideboard drawer",Vector3.forward*.381f);
                Attach("Locker"+i,"equipment locker",default,74,new(2.818f,0,-1.4835f-.455f*i));
                // The suit closet stands in the place of these six. They keep their numbers for the crew.
                moving.Find(p=>p.shape.name=="Boot"+i).shape.enabled=moving[^1].shape.enabled=false;
                Attach("Upper"+i,"sideboard locker",default,82,new(3.4045f-.701f*i,0,-.655f));
                Attach("Tall"+i,"galley locker",default,-82,new(-2.807f,0,1.8555f-.697f*i));
            }
            for(int i=0;i<8;i++)
                if(i>=3 && i<=6)
                {
                    for(int j=0;j<3;j++) Attach("Pan"+i+j,"galley drawer",Vector3.right*.332f);
                }
                else Attach("Galley"+i,"galley cupboard",default,-85,new(-2.541f,0,5.3825f-.687f*i));
            // Three leaves turn across the same corner at different heights.
            // Keep both sweeps clear until the competing door is fully latched.
            var pantry=moving.Find(p=>p.shape.name=="Cold1");
            pantry.interlock=moving.FindAll(p=>p.shape.name is "Galley7" or "Tall2").ToArray();
            foreach(var other in pantry.interlock) other.interlock=new[]{pantry};
            parts=moving.ToArray();
            panel=new TouchPlate(cabin.Root,KestrelPlates.Washroom,Sign.Door);
            // The former vanity drawers were numbered 0 and 2, interleaved
            // with the pantry. Reuse 0 and leave 2 unbound in saves and crew.
            IndexParts(retired:2);
        }

        void IndexParts(int retired=-1)
        {
            panels=Array.FindAll(parts,part=>part.bathroom);
            var ordered=new List<Part>(parts);
            ordered.RemoveAll(part=>part.bathroom || part.blind!=null);
            if(retired>=0) ordered.Insert(retired,null);
            fittings=ordered.ToArray();
            keys.Clear();
            for(int i=0;i<fittings.Length;i++)
                if(fittings[i] is Part p) keys[p.body??p.shape.name]=i;
        }

        // Each fitting has one target bit and seven bits of measured travel.
        internal bool CaptureFittings(byte[] target)
        {
            bool changed=false;
            for(int i=0;i<fittings.Length;i++)
            {
                var p=fittings[i];
                byte next=p==null ? (byte)0 : (byte)((p.open?128:0) | Mathf.RoundToInt(p.progress*127));
                changed|=target[i]!=next;
                target[i]=next;
            }
            for(int i=0;i<blinds.Count;i++)
            {
                var blind=blinds[i].blind;
                byte next=(byte)((blind.Pulls?128:0) | Mathf.RoundToInt(blind.Progress*127));
                changed|=target[CutterFittings+i]!=next;
                target[CutterFittings+i]=next;
            }
            return changed;
        }

        internal bool FittingPose(string key,byte[] state,out Vector3 position,out Quaternion rotation)
        {
            position=default;
            rotation=Quaternion.identity;
            // CrewKestrel draws another pilot's cutter. A Swift observer
            // also has a stores drawer, but on a different slot and axis.
            if(key==StoreBody && state.Length>0)
            {
                position=CutterDrawer*Mathf.SmoothStep(0,1,(state[0]&127)/127f);
                return true;
            }
            if(!keys.TryGetValue(key,out int slot)) return false;
            var part=fittings[slot];
            part.Pose((state[slot]&127)/127f,out position,out rotation);
            rotation*=part.orientation;
            return true;
        }

        internal void FollowFittings(byte[] state,bool boarding)
        {
            for(int i=0;i<fittings.Length;i++)
            {
                var p=fittings[i];
                if(p==null) continue;
                bool open=state[i]>=128;
                if(!boarding && p.open!=open && game.sounds) game.sounds.Locker(open);
                p.open=open;
                float stroke=(state[i]&127)/127f;
                if(stroke==p.progress) continue;
                Move(p,boarding?stroke:Mathf.MoveTowards(p.progress,stroke,Time.deltaTime*3));
            }
            for(int i=0;i<blinds.Count;i++)
            {
                byte value=state[CutterFittings+i];
                if(blinds[i].blind.Follow(value>=128,(value&127)/127f,boarding) && game.sounds) game.sounds.Blind();
            }
        }

        internal static Vector3 SurveyorPanel(string name) =>
            Vector3.forward*(name=="WetPanel0" ? 1f : name=="WetPanel1" ? .61f : .22f);

        static Part Bind(BoxCollider shape)
        {
            string name = shape.name;
            var b = shape.bounds;
            float side = Mathf.Sign(b.center.x);
            var part = new Part
            {
                shape=shape, origin=shape.transform.position, orientation=shape.transform.rotation, closed=b
            };
            if (name.StartsWith("WetPanel",StringComparison.Ordinal))
            {
                part.bathroom=true;
                part.slide=SurveyorPanel(name);
                part.title="utility room";
            }
            else if (name.StartsWith("Stern",StringComparison.Ordinal))
            {
                part.axis=Vector3.up;
                part.angle=83;
                part.title="aft locker";
            }
            else if (name.Contains("Drawer") || name=="GalleyRack")
            {
                bool bridge = name.StartsWith("Bridge",StringComparison.Ordinal);
                part.slide=Vector3.left*side*(bridge ? .224f : .344f);
                part.title=bridge ? "tool drawer" : side>0 ? "berth drawer" : "galley drawer";
            }
            else if (name.StartsWith("Port",StringComparison.Ordinal) || name.StartsWith("Starboard",StringComparison.Ordinal))
            {
                part.axis=Vector3.up;
                part.angle=side*82;
                part.title="bridge locker";
            }
            else
            {
                part.axis=Vector3.forward;
                part.angle=-side*83;
                part.title=side<0 ? "pantry" : "overhead locker";
            }
            return part;
        }

        Part Aim(Ray ray) => Aim(ray,out _);

        Part Aim(Ray ray,out RaycastHit contact)
        {
            contact=default;
            // An open leaf runs close behind the wall that carries a plate.
            if (parts==null || TouchPlate.Room(ray)) return null;
            float best=Expedition.HandReach;
            Part choice=null;
            foreach (var part in parts)
            {
                if (!part.shape.bounds.IntersectRay(ray,out float d) || d>best ||
                    !part.shape.Raycast(ray,out var hit,best)) continue;
                // The panels slide behind the fixed partition.
                if (!Kestrel.Active && part.bathroom && ray.origin.x>-.62f && hit.point.z> -2.906f) continue;
                best=hit.distance;
                contact=hit;
                choice=part;
            }
            if (panel!=null)
            {
                if (Physics.Raycast(ray,out var hit,best,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && panel.Owns(hit.collider))
                {
                    best=hit.distance;
                    contact=hit;
                    choice=panels[0];
                }
            }
            if (choice==null) return null;
            if (Physics.Raycast(ray,out var blocker,best,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                blocker.collider!=choice.shape && !(choice.bathroom && panel?.Owns(blocker.collider)==true) && blocker.distance<best-(toilet!=null && !choice.bathroom?.16f:Kestrel.Active?.012f:.108f)) return null;
            return choice;
        }

        // A visitor can operate the door even when the captain is seated.
        internal bool AimWet(Ray ray) => Aim(ray)?.bathroom==true;

        bool handPartition;
        internal void SetWet(bool open)
        {
            if (panels==null || WetOpen==open) return;
            SetOpen(panels[0],open);
            obstructionUntil=0;
            handPartition=game.ManualDoors;
            if (!handPartition && game.sounds) game.sounds.Partition(open);
        }

        internal void FollowWet(bool open,float progress,bool boarding)
        {
            if (panels==null) return;
            if (!boarding && !game.ManualDoors && WetOpen!=open && game.sounds) game.sounds.Partition(open);
            if (WetOpen!=open) SetOpen(panels[0],open);
            if (WetProgress!=progress)
                foreach (var panel in panels) Move(panel,progress);
        }

        public string PointAt(Vector3 origin, Vector3 direction, bool activate)
        {
            if (game.Seat!=Expedition.Station.Walking) return null;
            var ray=new Ray(origin,direction);
            var part=Aim(ray,out var hit);
            if(part!=null && part==stores && !CanUseBin(ray)) return null;
            if(activate && part!=null && game.Crew?.Visiting!=true)
            {
                var hand=game.Tools.Touch;
                if(!hand.Reaching) hand.Begin(hit);
                var fitting=part;
                hand.Then(()=>
                {
                    if(fitting==stores) presentStores=!fitting.open;
                    Use(fitting,true);
                });
            }
            return Use(part,false);
        }

        internal string GuestTarget(Ray ray,out int slot,out bool open,out RaycastHit contact)
        {
            var p=Aim(ray,out contact);
            if(p!=null && p==stores && !CanUseBin(ray)) p=null;
            slot=p==null || p.bathroom?-1:p.blind ? CutterFittings+blinds.IndexOf(p) : Array.IndexOf(fittings,p);
            open=p!=null && !(p.blind ? p.blind.Pulls : p.open);
            return Use(p,false);
        }

        Part Fitting(int slot) => (uint)slot<fittings.Length ? fittings[slot] :
            (uint)(slot-CutterFittings)<blinds.Count ? blinds[slot-CutterFittings] : null;
        internal bool FittingOpen(int slot) => Fitting(slot) is Part p && (p.blind ? p.blind.Pulls : p.open);

        // False when the ray misses. An interlocked neighbour can still
        // hold the panel shut after a good aim.
        internal bool RequestFitting(Ray ray,int slot,bool open)
        {
            if(Fitting(slot) is not Part part || Aim(ray)!=part) return false;
            if(FittingOpen(slot)!=open) Use(part,true);
            return true;
        }

        string Use(Part choice,bool activate)
        {
            if (choice==null) return null;
            if (choice.blind)
            {
                if (activate)
                {
                    choice.blind.Pull();
                    if (game.sounds) game.sounds.Blind();
                }
                return choice.blind.Prompt;
            }
            if (!choice.open && choice.interlock!=null)
                foreach (var other in choice.interlock)
                    if (other.open || other.progress>0) return "Close "+other.title+" first";
            if (activate)
            {
                if (choice.bathroom)
                {
                    SetWet(!choice.open);
                }
                else
                {
                    SetOpen(choice,!choice.open);
                    obstructionUntil=0;
                    if (game.sounds) game.sounds.Locker(choice.open);
                }
            }
            if (Time.time<obstructionUntil && (choice==obstruction || choice.bathroom && obstruction.bathroom))
                return "Step clear";
            return (choice.open ? choice.back : choice.forth)??(choice.open ? "Close " : "Open ")+choice.title;
        }

        void SetOpen(Part part,bool open)
        {
            part.open=open;
            if (part.bathroom)
                foreach (var panel in panels) panel.open=open;
        }

        void Update()
        {
            if (parts==null || game.Halted || game.Lost) return;
            if(game.Crew?.Visiting==true)
            {
                if(Time.unscaledTime<guestDrawerUntil && AtBin)
                {
                    guestDrawerUntil=0;
                    game.Pack.OpenStores(game);
                }
                return;
            }
            guestDrawerUntil=0;
            if(stores!=null && PresentStores()) return;
            foreach (var part in parts)
            {
                if (part.blind) { part.blind.Tick(Time.deltaTime); continue; }
                // The sliding leaves advance or reverse as one door.
                if (part.bathroom && part!=panels[0]) continue;
                float desired=part.open ? 1 : 0;
                if (part.progress==desired) continue;
                float duration=(part.bathroom ? partitionTime : part.angle!=0 ? .57f : .43f)/Drag(part);
                if(game.Power.Live) handPartition=false;
                float next=part.bathroom ? game.DoorTravel(part.progress,desired,Time.deltaTime,duration,handPartition)
                    : Mathf.MoveTowards(part.progress,desired,Time.deltaTime/duration);
                if(next==part.progress) continue;
                bool walking=game.Seat==Expedition.Station.Walking;
                bool blocked=part.bathroom
                    ? walking && BlocksWet(game.transform.position,next) || game.Crew?.WetDoorBlocked(next)==true
                    : walking && Blocked(part,next,game.transform.position) || GuestBlocked(part,next);
                if (blocked)
                {
                    SetOpen(part,!part.open);
                    obstruction=part;
                    obstructionUntil=Time.time+1.2f;
                    continue;
                }
                if (part.bathroom)
                    foreach (var panel in panels) Move(panel,next);
                else Move(part,next);
            }
        }

        // Foam between a drawer and its frame costs time.
        float Drag(Part part) => game.Foam==null ? 1 : game.Foam.Drag(toilet==null || part.body==null ? part.shape.transform : toilet.Body(part.body));

        bool GuestBlocked(Part part,float next)
        {
            var crew=game.Crew;
            if(crew?.Active!=true) return false;
            foreach(var p in crew.Pilots)
                if(p.Peer!=crew.LocalPeer && p.Aboard==crew.LocalPeer && Blocked(part,next,p.Frame.Feet)) return true;
            return false;
        }

        void Move(Part part,float progress)
        {
            part.progress=progress;
            if (toilet!=null)
            {
                float stroke=Mathf.SmoothStep(0,1,progress);
                if (part.body==null)
                {
                    toilet.Open(leaf,stroke);
                    panel.Show(progress);
                }
                else if(part==stores) toilet.Drawer(stroke);
                else if (toilet.Works!=null) toilet.Works.Send(part.body.ToLowerInvariant(),stroke>0 ? 1 : 0,stroke);
                else if (part.angle!=0) toilet.Turn(part.body,part.travel*stroke);
                else toilet.Slide(part.body,part.travel*stroke);
                return;
            }
            if (part.bathroom && part==panels[0]) panel?.Show(progress);
            part.Pose(progress,out var position,out var rotation);
            part.shape.transform.SetPositionAndRotation(position,rotation*part.orientation);
        }

        internal bool BlocksWet(Vector3 feet,float next)
        {
            foreach (var panel in panels)
                if (Blocked(panel,next,feet)) return true;
            return false;
        }

        bool Blocked(Part part,float next,Vector3 feet)
        {
            // CharacterController skin can already touch the door. Allow it to
            // slide past or move away, otherwise it could reverse indefinitely.
            int steps=Mathf.Max(1,Mathf.CeilToInt(Mathf.Abs(next-part.progress)*12));
            float previous=ClearanceSquared(part,part.progress,feet);
            for(int i=1;i<=steps;i++)
            {
                float clearance=ClearanceSquared(part,Mathf.Lerp(part.progress,next,(float)i/steps),feet);
                if(clearance<radiusSquared && clearance<previous-.000001f) return true;
                previous=clearance;
            }
            return false;
        }

        float ClearanceSquared(Part part,float progress,Vector3 foot)
        {
            part.Pose(progress,out var position,out var rotation);
            Quaternion inverse=Quaternion.Inverse(rotation);
            float distance=float.PositiveInfinity;
            for (int i=0; i<=CapsuleSegments; i++)
            {
                Vector3 point=foot+Vector3.up*(lowerY+i*sampleStep);
                distance=Mathf.Min(distance,part.closed.SqrDistance(part.origin+inverse*(point-position)));
            }
            return distance;
        }
    }
}
