using System;
using UnityEngine;

namespace Heliopause
{
    // The export splits the original staircase at its bearing and gives each
    // moving member a pivot in deck space. All motion shares the crew ramp clock.
    public sealed partial class BoardingSteps
    {
        const float EntryZ=-4.10f, SealX=2.6815f, ClearHalf=.816f;
        static readonly Vector3 Landing=new(3.795f,0,EntryZ);
        static readonly Vector3 Heel=new(3.757f,-.135f,EntryZ);
        static readonly Vector3 Run=new Vector3(.289f,-.1875f,0).normalized;
        static readonly float Grade=Mathf.Atan2(Run.y,Run.x)*Mathf.Rad2Deg;
        static readonly Vector3 Lip=new(7.142f,-2.25f,EntryZ);
        static readonly Vector3 SealCenter=new(SealX,1.016f,EntryZ);
        Transform upperFlight, lowerFlight, leadingSeal;
        Transform[] handrails,shutter;
        // On the fore jamb of the hatch, and on the wall of the porch before it.
        internal static ShipPlan.Panel[] HatchPanels => hatchPanels;
        static readonly ShipPlan.Panel[] hatchPanels={ new(){position=new(2.466f,1.2f,EntryZ+1.025f),normal=Vector3.left}, new(){position=new(3.15f,1.3f,EntryZ+.914f),normal=Vector3.back} };

        internal static Vector3 StairOrigin => Landing-Heel;
        internal static Vector3 StairRun => Run;
        internal Transform UpperFlight => upperFlight;
        internal Transform LowerFlight => lowerFlight;
        internal Transform Handrail => handrails[0];
        public bool Kestrel => upperFlight;
        public Vector3 RampStart => Laddered ? ladder.Hinge : Folding ? stairTop : Kestrel ? Landing : Hinge;
        public Bounds HatchBounds => Hoisted ? new(hoist.Plan.Door(Door).center,new(.3f,hoist.Plan.Door(Door).size.y,hoist.Plan.Door(Door).size.z)) : Kestrel ? new(SealCenter,new(.14f,2.032f,ClearHalf*2)) :
            new(new(1.83f,1,-3.32f),new(.24f,2.1f,1.12f));

        // The shoe passes horizontal before settling to the slope. Its arc
        // reaches farther than the footprint on the ground.
        bool InStairSweep => Folding ? HoistSweep(game.transform.position) : game.transform.position.x<8.13f &&
            Mathf.Abs(game.transform.position.z-EntryZ)<1.30f;

        // Allow a stride at both ends, across the landing and turning at the foot.
        // The telescoping gangway can end well short of the full walking sweep.
        // Clear the hatch once both boots are past the wheels or inside the lock.
        internal bool OnOuterStair(Vector3 feet) => OnDrop(feet) || (Folding ? Grounded && Ready && OwnFlight(feet) &&
            (!Gangway || feet.x>game.Hull.Entry.Seal && feet.x<RampTip.x+.3f) :
            (Kestrel || flight.Count>0) && Grounded && Ready &&
            Mathf.Abs(feet.z-RampStart.z)<1 && ((deck.ClosestPoint(feet)-feet).sqrMagnitude<.65f*.65f ||
                (toe.ClosestPoint(feet)-feet).sqrMagnitude<.65f*.65f));

        public bool ReachShutter(Ray ray,float clear) => Moves && ReachShutter(ray,clear,game.Outside);

        internal bool ReachShutter(Ray ray,float clear,bool outside)
        {
            if(Folding) return outside && ReachHoist(ray,clear);
            if(!Kestrel || !outside || !Grounded || game.SideHatchOpen || CanOpen ||
               ray.direction.x>-.25f || ray.origin.x<4.60f) return false;
            var cover=new Bounds(new(4.53f,.46f,EntryZ),new(.11f,3.16f,1.95f));
            return cover.IntersectRay(ray,out float d) && d>0 && d<clear;
        }

        public void Initialize(Expedition owner,KestrelModel model)
        {
            game=owner;
            if(model.Rig!=null) { InitializeHoist(model.Rig); return; }
            var rig=BuildKestrelEntry(model.transform,model.transform,model,
                part=>part.Transform,deck,toe,guards);
            game.hatch=rig.aft;
            leadingSeal=rig.fore;
            game.seal=rig.seal;
            upperFlight=rig.upper;
            lowerFlight=rig.lower;
            handrails=rig.rails;
            shutter=BuildShutter(model.transform,model,part=>part.Transform);
            pitch=Grade;
            panel=new TouchPlate(model.transform,hatchPanels,Sign.Door);
            Slide(0);
            Pose();
        }

        // The inspection viewer articulates the same joints without a physics scene.
        internal static (Transform aft,Transform fore,Transform upper,Transform lower,Transform[] rails)
            EntryJoints(Transform frame,KestrelModel model,Func<KestrelModel.Part,Transform> partTransform)
        {
            Transform Joint(string name,Vector3 pivot,Transform parent)
            {
                var joint=new GameObject(name).transform;
                joint.SetParent(parent,false);
                joint.position=frame.TransformPoint(pivot);
                return joint;
            }
            var upperFlight=Joint("Inboard stair",Heel,frame);
            var aft=Joint("Pressure door",SealCenter,frame);
            var leadingSeal=Joint("Leading stile",SealCenter,frame);
            Transform lowerFlight=null;
            var handrails=new Transform[4];
            foreach(var part in model.Parts)
            {
                if(!part.Path.StartsWith("Kestrel/Boarding",StringComparison.Ordinal)) continue;
                if(part.Parent.StartsWith("Wind shutter ",StringComparison.Ordinal)) continue;
                var item=partTransform(part);
                Transform pivot;
                switch(part.Parent)
                {
                    case "Aft leaf": pivot=aft; break;
                    case "Fore leaf": pivot=leadingSeal; break;
                    case "Inner flight": pivot=upperFlight; break;
                    case "Outer flight": pivot=Lower(part.Pivot); break;
                    case "Inner aft rail": pivot=Rail(0,part.Pivot,upperFlight); break;
                    case "Inner fore rail": pivot=Rail(1,part.Pivot,upperFlight); break;
                    case "Outer aft rail": pivot=Rail(2,part.Pivot,upperFlight); break;
                    case "Outer fore rail": pivot=Rail(3,part.Pivot,upperFlight); break;
                    default: continue;
                }
                item.SetParent(pivot,true);
            }
            Transform Lower(Vector3 point)
            {
                if(!lowerFlight) lowerFlight=Joint("Outboard stair",point,upperFlight);
                return lowerFlight;
            }
            Transform Rail(int i,Vector3 point,Transform parent)
            {
                if(!handrails[i]) handrails[i]=Joint("Rail bearing",point,parent);
                return handrails[i];
            }
            if(!lowerFlight || Array.Exists(handrails,x=>!x) || aft.childCount==0
                || leadingSeal.childCount==0)
                throw new InvalidOperationException("Missing Kestrel entry rig. Rebuild Kestrel.bytes with Game/boarding.py.");
            // Export order is independent of the parent-child hierarchy.
            for(int i=2;i<4;i++) handrails[i].SetParent(lowerFlight,true);

            return (aft,leadingSeal,upperFlight,lowerFlight,handrails);
        }

        internal static (Transform aft,Transform fore,BoxCollider seal,Transform upper,Transform lower,Transform[] rails)
            BuildKestrelEntry(Transform frame,Transform solids,KestrelModel model,
                Func<KestrelModel.Part,Transform> partTransform,BoxCollider deck,BoxCollider toe,BoxCollider[] guards)
        {
            BoxCollider Wall(string name,Vector3 center,Vector3 size)
            {
                var b=new GameObject(name).AddComponent<BoxCollider>();
                b.transform.SetParent(solids,false);
                b.transform.position=frame.TransformPoint(center);
                b.size=size;
                return b;
            }

            var (aft,leadingSeal,upperFlight,lowerFlight,handrails)=EntryJoints(frame,model,partTransform);
            var seal=Wall("Pressure seal",SealCenter,new(.073f,2.032f,2*ClearHalf));
            Wall("Hatch lintel",new(2.66f,2.10f,EntryZ),new(.18f,.14f,2.24f));
            Wall("Vestibule overhead",new(3.545f,2.145f,EntryZ),new(1.59f,.14f,2.3f));
            Wall("Threshold",new(3.1925f,-.6f,EntryZ),new(1.205f,1.2f,1.85f));
            // The casing under the stair. Stay below its steepest pitch.
            Wall("Entry casing",new(4.045f,-.85f,EntryZ),new(.51f,.7f,2.4f));
            for(int side=-1;side<=1;side+=2)
            {
                Wall("Pressure jamb",new(2.67f,1,EntryZ+side*1.008f),new(.16f,2.06f,.384f));
                Wall("Entry reveal",new(3.685f,.48f,EntryZ+side*1.055f),new(1.87f,3.4f,.29f));
                Wall("Entry handhold",new(3.196f,.875f,EntryZ+side*.856f),new(.16f,.496f,.102f));
            }
            deck.size=new(3.797f,.109f,1.60f);
            toe.size=new(.46f,.11f,1.83f);
            foreach(var rail in guards) rail.size=new(3.4f,.89f,.083f);
            return (aft,leadingSeal,seal,upperFlight,lowerFlight,handrails);
        }

        internal static Transform[] BuildShutter(Transform frame,KestrelModel model,
            Func<KestrelModel.Part,Transform> partTransform)
        {
            var blades=new Transform[4];
            foreach(var part in model.Parts)
            {
                if(!part.Parent.StartsWith("Wind shutter ",StringComparison.Ordinal)) continue;
                int index=part.Parent switch
                {
                    "Wind shutter Aft 0" => 0,
                    "Wind shutter Aft 1" => 1,
                    "Wind shutter Fore 0" => 2,
                    "Wind shutter Fore 1" => 3,
                    _ => throw new InvalidOperationException(
                        $"Unexpected wind shutter part '{part.Parent}'. Rebuild Kestrel.bytes with Game/boarding.py.")
                };
                if(!blades[index])
                {
                    blades[index]=new GameObject(part.Parent).transform;
                    blades[index].SetParent(frame,false);
                }
                partTransform(part).SetParent(blades[index],true);
            }
            if(Array.Exists(blades,x=>!x))
                throw new InvalidOperationException("Missing wind shutter blade. Rebuild Kestrel.bytes with Game/boarding.py.");
            return blades;
        }

        public void Slide(float t)
        {
            if(Hoisted) SlidePlug(t);
            else SlideLeaves(t);
        }

        void SlideLeaves(float t)
        {
            Slide(game.hatch,leadingSeal,game.seal,Mathf.SmoothStep(0,1,t));
            panel?.Show(t,Deployment is >0 and <1);
        }

        internal static void Slide(Transform aft,Transform fore,Collider seal,float t)
        {
            // The fore storage bay occupies the other pocket. The complete door
            // and its leading seal translate aft in a single in-wall channel.
            var offset=Vector3.back*(t*1.653f);
            aft.localPosition=fore.localPosition=SealCenter+offset;
            seal.enabled=t<Mathf.SmoothStep(0,1,.98f);
        }

        static Quaternion Tilt(float degrees) => Quaternion.AngleAxis(degrees,Vector3.forward);

        static Vector3 Swing(Vector3 point,Quaternion rotate) => Heel+rotate*(point-Heel);

        bool KestrelHits(Vector3 center,Vector3 half,Quaternion pose) => HitsGround(center,half,pose,contacts);

        static bool HitsGround(Vector3 center,Vector3 half,Quaternion pose,Collider[] contacts)
        {
            int n=Physics.OverlapBoxNonAlloc(center,half,contacts,pose,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++) if(HullSweep.Firm(contacts[i])) return true;
            return n==contacts.Length;
        }

        bool Touching(float angle)
        {
            var rotation=Tilt(angle-Grade);
            // The nitrile pads, sole rim and inclined shield have different
            // support planes. A single long box leaves the shoe floating.
            return KestrelHits(Swing(new(6.8975f,-2.224f,EntryZ),rotation),new(.1865f,.026f,.879f),rotation)
                || KestrelHits(Swing(new(6.868f,-2.099f,EntryZ),rotation),new(.274f,.099f,.928f),rotation)
                || KestrelHits(Swing(new(5.216f,-.985f,EntryZ),rotation),new(1.65f,.19f,.931f),Tilt(angle));
        }

        void FitKestrel()
        {
            Physics.SyncTransforms();
            float low=KestrelLow,high=-9;
            pathBlocked=Touching(high);
            if(pathBlocked) { Fallback=true; return; }
            bool supported=Touching(low);
            if(supported)
            {
                for(int j=0;j<13;j++)
                {
                    float angle=(low+high)*.5f;
                    if(Touching(angle)) low=angle;
                    else high=angle;
                }
            }
            pitch=supported ? high : low;
            Fallback=!supported || Drop(Swing(Lip,Tilt(pitch-Grade)))>.2f;
        }

        void PoseKestrel()
        {
            RampTip=PoseKestrel(upperFlight.parent,upperFlight,lowerFlight,handrails,
                deck,toe,guards,pitch,Deployment,Parked,pathBlocked,shutter);
            // A wreck in the ground keeps its stairs in their pocket.
            upperFlight.gameObject.SetActive(!parked || !game.Local.Embedded);
        }

        internal static void OpenShutter(Transform[] shutter,float deployment)
        {
            // The nested wind cover must be parked at the jambs before
            // the stair moves through the exterior opening.
            float open=Mathf.SmoothStep(0,1,deployment/.18f);
            for(int i=0;i<shutter.Length;i++)
                shutter[i].localPosition=Vector3.forward*((i<2 ? -1 : 1)*open*(i%2==0 ? .991f : .526f));
        }

        internal static float Articulate(Transform upperFlight,Transform lowerFlight,Transform[] handrails,
            Transform[] shutter,float deployment,bool overturned=false,float? slope=null)
        {
            OpenShutter(shutter,deployment);
            deployment=Mathf.InverseLerp(.18f,1,deployment);
            float Phase(float start,float end) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,deployment));
            // The second flight rotates under the first. Unfold it while the
            // knuckle is high enough that the outer shoe clears the ground.
            float raised=Mathf.Lerp(90,32,Phase(0,.30f));
            float angle=Mathf.Lerp(raised,slope??Grade,Phase(.60f,.89f));
            float grip=overturned ? 90 : 90*(1-Phase(.75f,1));
            upperFlight.localRotation=Tilt(angle-Grade);
            lowerFlight.localRotation=Tilt(-180*(1-Phase(.26f,.62f)));
            for(int i=0;i<handrails.Length;i++)
                handrails[i].localRotation=Quaternion.AngleAxis(i%2==0 ? grip : -grip,Run);

            return angle;
        }

        internal static Vector3 PoseKestrel(Transform frame,Transform upperFlight,Transform lowerFlight,Transform[] handrails,
            BoxCollider deck,BoxCollider toe,BoxCollider[] guards,float pitch,float deployment,bool overturned,bool pathBlocked,
            Transform[] shutter)
        {
            float angle=Articulate(upperFlight,lowerFlight,handrails,shutter,deployment,overturned,pitch);
            var turn=Tilt(angle-Grade);
            void Place(Transform part,Vector3 center,Quaternion orientation) =>
                part.SetPositionAndRotation(frame.TransformPoint(center),frame.rotation*orientation);

            var alignment=Tilt(angle);
            bool deployed=deployment==1 && !overturned && !pathBlocked;
            deck.enabled=toe.enabled=deployed;
            Place(deck.transform,Swing(Landing,turn)+alignment*new Vector3(1.8985f,-.0545f,0),alignment);
            Place(toe.transform,Swing(new(6.912f,-2.174f,EntryZ),turn),turn);
            for(int i=0;i<guards.Length;i++)
            {
                guards[i].enabled=deployed;
                Place(guards[i].transform,Swing(Landing,turn)+alignment*
                    new Vector3(1.702f,.334f,i==0?-.856f:.856f),alignment);
            }
            return lowerFlight.TransformPoint(Lip-Heel-lowerFlight.localPosition);
        }
    }
}
