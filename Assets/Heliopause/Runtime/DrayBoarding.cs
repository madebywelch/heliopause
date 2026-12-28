using UnityEngine;

namespace Heliopause
{
    // The stair of a hull with a plan, steep and in one piece, under its crew door.
    // The hauler's hangs on two masts and hoists clear of the ground for flight, the
    // driller's swings up on a hinge at its head. Either lowers until its foot finds
    // the ground. The door is a plug: it comes out of its seal and then runs along
    // the hull.
    public sealed partial class BoardingSteps
    {
        // Lowest and highest foot of the lowered stair, from its parked place.
        const float HoistLow=-.30f, HoistHigh=.35f;
        // The same for one that swings, in degrees. Any higher and the open door
        // would stand in its way.
        const float SwingLow=-13, SwingHigh=36;
        // Crews send the extension as less than one, whichever way a stair goes.
        const float SwingSpan=50;
        const float PlugOut=.135f, PlugAft=1.24f;
        ShipRig hoist;
        string Door => game.Hull.Air.Leaf(ShipAir.Control.Hatch);
        int deckFace;
        // The axis across the treads, which is the thinnest of their box.
        static int Thin(Vector3 size) => size.x<size.y ? size.x<size.z ? 0 : 2 : size.y<size.z ? 1 : 2;
        BoxCollider plugLeaf;
        TouchPlate panel;
        Vector3 stairFoot,stairTop;
        float posed=float.PositiveInfinity;
        // Where it turns, for a stair that swings, and how far to its folded place.
        ShipPlan.Body swing;
        float Low => swing!=null ? SwingLow : HoistLow;
        float High => swing!=null ? SwingHigh : HoistHigh;
        float Span => swing!=null ? SwingSpan : 1;
        float Folded => swing!=null ? -swing.min : hoist.Plan.stair.stowed;
        int Out => game.Hull.Entry.Out;

        internal bool Hoisted => hoist!=null;

        void InitializeHoist(ShipRig rig)
        {
            hoist=rig;
            var door=rig.Leaf(Door);
            game.hatch=rig.Body(Door);
            game.seal=door;
            // Once it has slid away the plug is a plate beside the opening. The
            // seal is off then, as on every ship.
            plugLeaf=new GameObject("Crew door leaf").AddComponent<BoxCollider>();
            plugLeaf.transform.SetParent(game.hatch,false);
            plugLeaf.transform.localPosition=door.transform.localPosition;
            plugLeaf.size=door.size;
            panel=rig.Control(Door);
            deck=rig.Solid("Stair","Steps");
            deckFace=Thin(deck.size);
            (stairFoot,stairTop)=(rig.Plan.stair.foot,rig.Plan.stair.top);
            var body=rig.Plan.Find(rig.Plan.bodies,b=>b.name=="Stair","stair");
            swing=body.kind=="hinge" ? body : null;
            pitch=0;
            extension=-Low/Span;
            Slide(0);
            PoseHoist();
        }

        // The stair cannot bring anyone in or out. The line from the door does,
        // as from a wreck.
        internal bool Stranded => hoist!=null && Grounded && sampled && (Parked || Fallback || pathBlocked);

        // The control beside the door, on either face of the wall, or its open leaf.
        internal bool IsSwitch(Collider hit) => panel?.Owns(hit)==true || hoist!=null && hit==plugLeaf;

        // The treads stand too steep for the walking capsule. Whoever sets foot
        // on them climbs by the same sweep as on a banked hull.
        internal bool Steep(Vector3 feet) => hoist!=null && Deployment==1 && OnFlight(game.ObservedHull,feet) && feet.y<.2f && feet.y>stairFoot.y-.8f;

        // Beside the hull, over the treads or just before them.
        internal static bool OnFlight(ShipType ship,Vector3 feet)
        {
            if(ship.Plan==null) return false;
            float x=feet.x*ship.Entry.Out;
            return Mathf.Abs(feet.z-ship.Entry.Z)<.62f && x>2.6f && x<Mathf.Abs(ShipPlan.Load(ship.Plan).stair.foot.x)+.75f;
        }

        // Where the ground falls away the stair hangs lower than its parked place,
        // and its top tread up to 0.37 m under the sill. That is one long step.
        internal const float SillStep=.45f;
        internal bool AtSill(Vector3 feet) => Steep(feet) && feet.x*Out<Mathf.Abs(stairTop.x)+.35f;

        // A foot that swings goes further out than it comes to stand.
        bool HoistSweep(Vector3 feet) => Mathf.Abs(feet.z-stairFoot.z)<.85f && feet.x*Out>2.4f && feet.x*Out<Mathf.Abs(stairFoot.x)+(swing!=null ? .95f : .55f);

        internal bool ReachHoist(Ray ray,float clear) => Grounded && !game.SideHatchOpen && !CanOpen &&
            ray.direction.x*Out<-.25f && ray.origin.x*Out>3 &&
            new Bounds(new(2.95f*Out,.7f,stairFoot.z),new(1.1f,2.7f,1.6f)).IntersectRay(ray,out float d) && d>0 && d<clear;

        // Out of the seal first, then aft, in one stroke of the visible aperture.
        internal static Vector3 Plug(float stroke)
        {
            float aft=Mathf.Clamp01((stroke-.18f)/.82f);
            return new(-PlugOut*Mathf.Min(1,stroke/.18f),0,-PlugAft*aft*aft*(3-2*aft));
        }

        // Lift is metres on masts and degrees on a hinge, whose channel waits for the
        // door.
        internal static void Swing(ShipRig rig,float lift,float goal)
        {
            if(rig.Works==null) { rig.Slide("Stair",lift); return; }
            float folded=-rig.Plan.Find(rig.Plan.bodies,b=>b.name=="Stair","stair").min;
            rig.Works.Send("stair",goal/folded,lift/folded);
        }

        // The same for a friend's ship, from what crews send.
        internal static float SwingLift(ShipRig rig,float deployment,float extension) => rig.Works==null ? Hoist(rig.Plan.stair,deployment,extension) :
            Mathf.Lerp(-rig.Plan.Find(rig.Plan.bodies,b=>b.name=="Stair","stair").min,SwingLow+extension*SwingSpan,Mathf.SmoothStep(0,1,deployment));

        // Metres of the stair above its parked place.
        internal static float Hoist(ShipPlan.Flight stair,float deployment,float extension) =>
            Mathf.Lerp(stair.stowed,HoistLow+extension,Mathf.SmoothStep(0,1,deployment));

        void SlidePlug(float t)
        {
            if(hoist.Works!=null) hoist.Open(Door,Mathf.SmoothStep(0,1,t));
            else game.hatch.localPosition=Plug(Mathf.SmoothStep(0,1,t));
            game.seal.enabled=t<.98f;
            plugLeaf.enabled=!game.seal.enabled;
            panel.Show(t,Deployment is >0 and <1);
        }

        bool HoistHits(float lift)
        {
            // The treads, and the shoe at their foot.
            var frame=deck.transform;
            var toe=stairFoot+new Vector3(-.02f*Out,.07f,0);
            var turn=Swung(lift);
            return KestrelHits(hoist.Root.TransformPoint(Moved(frame.localPosition,lift)),deck.size*.5f,hoist.Root.rotation*turn*frame.localRotation) ||
                KestrelHits(hoist.Root.TransformPoint(Moved(toe,lift)),new(.16f,.06f,.42f),hoist.Root.rotation*turn);
        }

        Quaternion Swung(float lift) => swing!=null ? Quaternion.AngleAxis(-lift,swing.axis) : Quaternion.identity;
        // A point of the parked stair once it has lifted, in metres or degrees.
        Vector3 Moved(Vector3 at,float lift) => swing!=null ? swing.pivot+Swung(lift)*(at-swing.pivot) : at+Vector3.up*lift;

        void FitHoist()
        {
            Physics.SyncTransforms();
            Fallback=false;
            pathBlocked=HoistHits(High);
            if(pathBlocked) return;
            float low=Low, high=High;
            bool supported=HoistHits(low);
            if(supported)
                for(int i=0;i<12;i++)
                {
                    float middle=(low+high)*.5f;
                    if(HoistHits(middle)) low=middle;
                    else high=middle;
                }
            else high=low;
            extension=(high-Low)/Span;
            Fallback=!supported || HoistDrop(Moved(stairFoot,high))>.2f;
        }

        float HoistDrop(Vector3 foot)
        {
            float ground=float.NegativeInfinity;
            int count=Physics.RaycastNonAlloc(foot+new Vector3(.12f*Out,.26f,0),Vector3.down,hits,3,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(HullSweep.Firm(hits[i].collider)) ground=Mathf.Max(ground,hits[i].point.y);
            return Mathf.Abs(foot.y-ground);
        }

        void PoseHoist()
        {
            float lift=Mathf.Lerp(Folded,Low+extension*Span,Mathf.SmoothStep(0,1,Deployment));
            // What stands in its way depends on where it goes.
            Swing(hoist,lift,Deployment==1 ? lift : lift<posed ? Low : Folded);
            posed=lift;
            RampTip=Moved(stairFoot,lift);
        }

        // Centre, direction and half length of the treads, for the plants below.
        internal (Vector3 center,Vector3 run,float half) HoistFlight
        {
            get
            {
                var frame=deck.transform;
                bool across=deck.size.x>deck.size.y;
                var run=across ? frame.right : frame.up;
                if(run.y>0) run=-run;
                return (frame.position,run,(across?deck.size.x:deck.size.y)*.5f);
            }
        }
    }
}
