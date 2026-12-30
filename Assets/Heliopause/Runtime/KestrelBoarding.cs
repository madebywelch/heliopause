using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class BoardingSteps
    {
        const float EntryZ=-4.10f, SealX=2.6815f, ClearHalf=.816f;
        static readonly Vector3 SealCenter=new(SealX,1.016f,EntryZ);
        // The floor between the pressure door and the skin of the hull.
        static readonly Bounds Threshold=new(new(3.35f,-.12f,EntryZ),new(1.52f,.24f,1.85f));
        Transform leadingSeal;
        SideDoor sideDoor;
        internal BoxCollider OuterPlate => sideDoor?.Plate;
        internal Transform OuterLeaf => sideDoor?.Leaf;
        // On the fore jamb of the hatch, and on the wall of the porch before it.
        internal static ShipPlan.Panel[] HatchPanels => hatchPanels;
        static readonly ShipPlan.Panel[] hatchPanels={ new(){position=new(2.466f,1.2f,EntryZ+1.025f),normal=Vector3.left}, new(){position=new(3.15f,1.3f,EntryZ+.914f),normal=Vector3.back} };

        public bool Kestrel => leadingSeal;
        // Until build 0237 the porch and the hull under it reached 0.56 m further out. Who
        // was saved there, on it or in the space of the first few old treads, stands inside.
        internal Vector3 ResumePorch(Vector3 feet) =>
            Kestrel && feet.x is >=3.79f and <=4.66f && feet.y is >-1.24f and <.3f && (feet.y<0 || feet.x>4.05f) &&
                Mathf.Abs(feet.z-EntryZ)<Threshold.extents.z ? new(3.60f,.035f,EntryZ) : feet;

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
               ray.direction.x>-.25f || ray.origin.x<4.40f) return false;
            // Just before the bulge of the hull. The plates under the sill take the hand too.
            var cover=new Bounds(new(4.32f,.46f,EntryZ),new(.10f,3.16f,1.4f));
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
            sideDoor=new SideDoor(model.transform,model,part=>part.Transform,true);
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
            Wall("Vestibule overhead",new(3.31f,2.175f,EntryZ),new(1.12f,.14f,2.3f));
            // The narrow way through the hull.
            Wall("Door head",new(4.02f,2.13f,EntryZ),new(.36f,.16f,2.3f));
            Wall("Threshold",Threshold.center,Threshold.size);
            for(int side=-1;side<=1;side+=2)
            {
                Wall("Pressure jamb",new(2.67f,1,EntryZ+side*1.008f),new(.16f,2.06f,.384f));
                Wall("Entry reveal",new(3.31f,1.04f,EntryZ+side*1.055f),new(1.12f,2.3f,.2f));
                Wall("Door jamb",new(4.05f,1.04f,EntryZ+side*.855f),new(.42f,2.3f,.65f));
                Wall("Entry handhold",new(3.196f,.875f,EntryZ+side*.856f),new(.16f,.496f,.102f));
            }
            return (aft,leadingSeal,seal);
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
            sideDoor.Open(aperture,ladder);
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

        // The leaf in the skin of the hull with the two bodies that carry it, and the lid
        // over the slot of the ladder. check_boarding.py repeats these strokes.
        internal sealed class SideDoor
        {
            const float Lift=.15f, Run=1.27f, Beam=.60f;
            static readonly string[] bodies={ "Side door","Side door beam","Side door carrier","Ladder lid" };
            readonly Transform[] parts=new Transform[bodies.Length];
            readonly BoxCollider plate;
            internal BoxCollider Plate => plate;
            internal Transform Leaf => parts[0];

            internal SideDoor(Transform frame,KestrelModel model,Func<KestrelModel.Part,Transform> partTransform,bool solid=false)
            {
                foreach(var part in model.Parts)
                {
                    int i=Array.IndexOf(bodies,part.Parent);
                    if(i<0) continue;
                    if(!parts[i])
                    {
                        parts[i]=new GameObject(bodies[i]).transform;
                        parts[i].SetParent(frame,false);
                    }
                    partTransform(part).SetParent(parts[i],true);
                }
                if(Array.Exists(parts,x=>!x))
                    throw new InvalidOperationException("Missing side door. Rebuild Kestrel.bytes with Game/boarding.py.");
                if(!solid) return;
                plate=parts[0].gameObject.AddComponent<BoxCollider>();
                plate.center=new(4.26f,1.035f,EntryZ);
                plate.size=new(.20f,2.06f,1.10f);
                plate.enabled=false;
            }

            static float Part(float t,float from,float to) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(from,to,t));

            // It stays out of the way until the ladder and its grips are home.
            internal void Open(float aperture,BoardingLadder ladder=null,bool solid=true)
            {
                if(ladder!=null) aperture=Mathf.Max(aperture,Mathf.Clamp01(ladder.Rails/BoardingLadder.Leaf));
                float lift=Lift*Part(aperture,0,.2f), run=Part(aperture,.18f,1);
                parts[0].localPosition=new(lift,0,Run*run);
                parts[1].localPosition=new(lift,0,Beam*run);
                parts[2].localPosition=new(lift,0,0);
                // Solid only where it comes to rest, so that it never pushes anybody.
                if(plate) plate.enabled=solid && run==1;
                // The lid gives way before the ladder comes, straight in and then down behind the plates.
                float lid=ladder!=null ? Mathf.InverseLerp(0,.18f,ladder.Out) : aperture;
                float sink=Part(lid,.25f,1);
                parts[3].localPosition=new(-.035f*Part(lid,0,.25f)-.150f*sink,-.185f*sink,0);
            }
        }
    }
}
