using UnityEngine;

namespace Heliopause
{
    // A steep stair on two masts under the port crew door. It hoists clear of
    // the ground for flight, and lowers until its foot finds the ground. The
    // door is a plug: it comes out of its seal and then runs aft along the hull.
    public sealed partial class BoardingSteps
    {
        // Lowest and highest foot of the lowered stair, from its parked place.
        const float HoistLow=-.30f, HoistHigh=.35f;
        const float PlugOut=.135f, PlugAft=1.24f;
        ShipRig hoist;
        BoxCollider plugLeaf;
        TouchPlate panel;
        Vector3 stairFoot;

        internal bool Hoisted => hoist!=null;

        void InitializeHoist(ShipRig rig)
        {
            hoist=rig;
            var door=rig.Solid("Crew door","Crew door");
            game.hatch=rig.Body("Crew door");
            game.seal=door;
            // Once it has slid away the plug is a plate beside the opening. The
            // seal is off then, as on every ship.
            plugLeaf=new GameObject("Crew door leaf").AddComponent<BoxCollider>();
            plugLeaf.transform.SetParent(game.hatch,false);
            plugLeaf.transform.localPosition=door.transform.localPosition;
            plugLeaf.size=door.size;
            panel=new TouchPlate(rig.Root,rig.Plan.Door("Crew door").panels,Sign.Door);
            deck=rig.Solid("Stair","Steps");
            stairFoot=rig.Plan.stair.foot;
            pitch=0;
            extension=-HoistLow;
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
        internal bool Steep(Vector3 feet) => hoist!=null && Deployment==1 && Mathf.Abs(feet.z-stairFoot.z)<.62f &&
            feet.x>stairFoot.x-.75f && feet.x<-2.6f && feet.y<.2f && feet.y>stairFoot.y-.8f;

        // Where the ground falls away the stair hangs lower than its parked place,
        // and its top tread up to 0.37 m under the sill. That is one long step.
        internal const float SillStep=.45f;
        internal bool AtSill(Vector3 feet) => Steep(feet) && feet.x>stairFoot.x+.45f;

        bool HoistSweep(Vector3 feet) => Mathf.Abs(feet.z-stairFoot.z)<.85f && feet.x<-2.4f && feet.x>stairFoot.x-.55f;

        internal bool ReachHoist(Ray ray,float clear) => Grounded && !game.SideHatchOpen && !CanOpen &&
            ray.direction.x>.25f && ray.origin.x<-3 &&
            new Bounds(new(-2.95f,.7f,stairFoot.z),new(1.1f,2.7f,1.6f)).IntersectRay(ray,out float d) && d>0 && d<clear;

        // Out of the seal first, then aft, in one stroke of the visible aperture.
        internal static Vector3 Plug(float stroke)
        {
            float aft=Mathf.Clamp01((stroke-.18f)/.82f);
            return new(-PlugOut*Mathf.Min(1,stroke/.18f),0,-PlugAft*aft*aft*(3-2*aft));
        }

        // Metres of the stair above its parked place.
        internal static float Hoist(ShipPlan.Flight stair,float deployment,float extension) =>
            Mathf.Lerp(stair.stowed,HoistLow+extension,Mathf.SmoothStep(0,1,deployment));

        void SlidePlug(float t)
        {
            game.hatch.localPosition=Plug(Mathf.SmoothStep(0,1,t));
            game.seal.enabled=t<.98f;
            plugLeaf.enabled=!game.seal.enabled;
            panel.Show(t,Deployment is >0 and <1);
        }

        bool HoistHits(float lift)
        {
            // The treads, and the shoe at their foot.
            var frame=deck.transform;
            var parked=frame.localPosition+Vector3.up*lift;
            return KestrelHits(hoist.Root.TransformPoint(parked),deck.size*.5f,frame.rotation) ||
                KestrelHits(hoist.Root.TransformPoint(stairFoot+new Vector3(.02f,.07f+lift,0)),new(.16f,.06f,.42f),hoist.Root.rotation);
        }

        void FitHoist()
        {
            Physics.SyncTransforms();
            Fallback=false;
            pathBlocked=HoistHits(HoistHigh);
            if(pathBlocked) return;
            float low=HoistLow, high=HoistHigh;
            bool supported=HoistHits(low);
            if(supported)
                for(int i=0;i<12;i++)
                {
                    float middle=(low+high)*.5f;
                    if(HoistHits(middle)) low=middle;
                    else high=middle;
                }
            else high=low;
            extension=high-HoistLow;
            Fallback=!supported || HoistDrop(stairFoot+Vector3.up*high)>.2f;
        }

        float HoistDrop(Vector3 foot)
        {
            float ground=float.NegativeInfinity;
            int count=Physics.RaycastNonAlloc(foot+new Vector3(-.12f,.26f,0),Vector3.down,hits,3,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(hits[i].collider is MeshCollider) ground=Mathf.Max(ground,hits[i].point.y);
            return Mathf.Abs(foot.y-ground);
        }

        void PoseHoist()
        {
            float lift=Hoist(hoist.Plan.stair,Deployment,extension);
            hoist.Slide("Stair",lift);
            RampTip=stairFoot+Vector3.up*lift;
        }

        // Centre, direction and half length of the treads, for the plants below.
        internal (Vector3 center,Vector3 run,float half) HoistFlight
        {
            get
            {
                var frame=deck.transform;
                bool across=Mathf.Abs(frame.right.y)>Mathf.Abs(frame.up.y);
                var run=across ? frame.right : frame.up;
                if(run.y>0) run=-run;
                return (frame.position,run,(across?deck.size.x:deck.size.y)*.5f);
            }
        }
    }
}
