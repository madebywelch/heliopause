using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class BoardingSteps
    {
        const float EntryZ=-4.10f, SealX=2.6815f, ClearHalf=.816f;
        static readonly Vector3 SealCenter=new(SealX,1.016f,EntryZ);
        static readonly Bounds Threshold=new(new(3.625f,-.62f,EntryZ),new(2.07f,1.24f,1.85f));
        Transform leadingSeal;
        Transform[] shutter;
        // On the fore jamb of the hatch, and on the wall of the porch before it.
        internal static ShipPlan.Panel[] HatchPanels => hatchPanels;
        static readonly ShipPlan.Panel[] hatchPanels={ new(){position=new(2.466f,1.2f,EntryZ+1.025f),normal=Vector3.left}, new(){position=new(3.15f,1.3f,EntryZ+.914f),normal=Vector3.back} };

        public bool Kestrel => leadingSeal;
        // The porch and the hull under it fill the space of the first few old treads.
        internal Vector3 ResumePorch(Vector3 feet) =>
            Kestrel && feet.x>=3.79f && feet.y<0 && Threshold.Contains(feet)
                ? new(4.02f,.035f,EntryZ) : feet;

        // Between the pressure door and the outer cover, which close together.
        internal bool OnPorch(Vector3 feet) => Kestrel && feet.y>-.3f && feet.y<2.2f &&
            feet.x>SealX && feet.x<Threshold.max.x && Mathf.Abs(feet.z-EntryZ)<Threshold.extents.z;

        public Vector3 RampStart => Laddered ? ladder.Hinge : Folding ? stairTop : Hinge;
        public Bounds HatchBounds => Hoisted ? new(hoist.Plan.Door(Door).center,new(.3f,hoist.Plan.Door(Door).size.y,hoist.Plan.Door(Door).size.z)) : Kestrel ? new(SealCenter,new(.14f,2.032f,ClearHalf*2)) :
            new(new(1.83f,1,-3.32f),new(.24f,2.1f,1.12f));

        // Allow a stride at both ends, across the landing and turning at the foot.
        internal bool OnOuterStair(Vector3 feet) => OnDrop(feet) || (Folding ? Grounded && Ready && OwnFlight(feet) :
            flight.Count>0 && Grounded && Ready &&
            Mathf.Abs(feet.z-RampStart.z)<1 && ((deck.ClosestPoint(feet)-feet).sqrMagnitude<.65f*.65f ||
                (toe.ClosestPoint(feet)-feet).sqrMagnitude<.65f*.65f));

        public bool ReachShutter(Ray ray,float clear) => ReachShutter(ray,clear,game.Outside);

        internal bool ReachShutter(Ray ray,float clear,bool outside)
        {
            if(Folding) return outside && ReachHoist(ray,clear);
            // Open or shut. From the ground the pressure door is out of reach.
            // The ladder hangs before the opening and is no obstacle to the hand.
            if(!Kestrel || !outside ||
               ray.direction.x>-.25f || ray.origin.x<4.60f) return false;
            // Shut, the hull under the sill takes the hand too. Its face stands at 4.66.
            var cover=new Bounds(new(game.SideHatchOpen ? 4.80f : 4.65f,.46f,EntryZ),new(.11f,3.16f,1.95f));
            return cover.IntersectRay(ray,out float d) && d>0 && d<clear;
        }

        public void Initialize(Expedition owner,KestrelModel model)
        {
            game=owner;
            if(model.Rig!=null) { InitializeHoist(model.Rig); return; }
            var rig=BuildKestrelEntry(model.transform,model.transform,model,
                part=>part.Transform);
            game.hatch=rig.aft;
            leadingSeal=rig.fore;
            game.seal=rig.seal;
            shutter=BuildShutter(model.transform,model,part=>part.Transform);
            panel=new TouchPlate(model.transform,hatchPanels,Sign.Door);
            InitializeLadder(model.transform);
        }

        static (Transform aft,Transform fore)
            EntryJoints(Transform frame,KestrelModel model,Func<KestrelModel.Part,Transform> partTransform)
        {
            Transform Joint(string name)
            {
                var joint=new GameObject(name).transform;
                joint.SetParent(frame,false);
                joint.localPosition=SealCenter;
                return joint;
            }
            var aft=Joint("Pressure door");
            var leadingSeal=Joint("Leading stile");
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
                    default: continue;
                }
                item.SetParent(pivot,true);
            }
            if(aft.childCount==0 || leadingSeal.childCount==0)
                throw new InvalidOperationException("Missing Kestrel entry rig. Rebuild Kestrel.bytes with Game/boarding.py.");
            return (aft,leadingSeal);
        }

        internal static (Transform aft,Transform fore,BoxCollider seal)
            BuildKestrelEntry(Transform frame,Transform solids,KestrelModel model,
                Func<KestrelModel.Part,Transform> partTransform)
        {
            BoxCollider Wall(string name,Vector3 center,Vector3 size)
            {
                var b=new GameObject(name).AddComponent<BoxCollider>();
                b.transform.SetParent(solids,false);
                b.transform.position=frame.TransformPoint(center);
                b.size=size;
                return b;
            }

            var (aft,leadingSeal)=EntryJoints(frame,model,partTransform);
            var seal=Wall("Pressure seal",SealCenter,new(.073f,2.032f,2*ClearHalf));
            Wall("Hatch lintel",new(2.66f,2.10f,EntryZ),new(.18f,.14f,2.24f));
            Wall("Vestibule overhead",new(3.545f,2.145f,EntryZ),new(1.59f,.14f,2.3f));
            Wall("Threshold",Threshold.center,Threshold.size);
            for(int side=-1;side<=1;side+=2)
            {
                Wall("Pressure jamb",new(2.67f,1,EntryZ+side*1.008f),new(.16f,2.06f,.384f));
                Wall("Entry reveal",new(3.685f,.48f,EntryZ+side*1.055f),new(1.87f,3.4f,.29f));
                Wall("Entry handhold",new(3.196f,.875f,EntryZ+side*.856f),new(.16f,.496f,.102f));
            }
            return (aft,leadingSeal,seal);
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
            float aperture=Mathf.SmoothStep(0,1,t);
            Slide(game.hatch,leadingSeal,game.seal,aperture);
            OpenShutter(shutter,aperture,ladder);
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

        internal static void OpenShutter(Transform[] shutter,float aperture,BoardingLadder ladder=null)
        {
            // The nested wind cover must be parked at the jambs before
            // the ladder guides slide out through the opening.
            if(ladder!=null) aperture=Mathf.Max(aperture,Mathf.Max(ladder.Rails,ladder.Out));
            float open=Mathf.SmoothStep(0,1,aperture/.18f);
            for(int i=0;i<shutter.Length;i++)
                shutter[i].localPosition=Vector3.forward*((i<2 ? -1 : 1)*open*(i%2==0 ? .991f : .526f));
        }
    }
}
