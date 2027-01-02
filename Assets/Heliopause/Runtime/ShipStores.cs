using UnityEngine;

namespace Heliopause
{
    public sealed partial class Joinery
    {
        internal const string StoreBody="Stores drawer";

        static bool IsFitting(ShipPlan.Touch touch) => touch.kind=="touch" || touch.name=="Table";

        // Derive this from the other pilot's plan. The very same drawer
        // can be fitting 0, 13 or 34 depending on the hull being observed.
        internal static int StoreSlot(ShipPlan plan)
        {
            int slot=0;
            foreach(var touch in plan.touch)
            {
                if(!IsFitting(touch)) continue;
                if(touch.body==StoreBody) return slot;
                slot++;
            }
            return -1;
        }

        Part stores;
        BoxCollider bin;
        bool presentStores;
        float guestDrawerUntil;

        internal void GuestDrawer(int slot,bool open)
        {
            if(Fitting(slot)==stores && stores!=null)
                guestDrawerUntil=open?Time.unscaledTime+CrewRequest.Patience:0;
        }

        // Surveyor is the scene rig. Its first 27 fittings are serialized,
        // so append the replacement for the vacuum unit after the old leaves.
        internal const int SurveyorStore=27;
        internal static Vector3 SurveyorSlide => Vector3.forward*.280f;

        void BindSurveyorStores()
        {
            var tray=transform.Find(StoreBody).GetComponent<MeshRenderer>();
            bin=tray.gameObject.AddComponent<BoxCollider>();
            bin.center=tray.localBounds.center;
            bin.size=tray.localBounds.size;
            stores=new Part
            {
                shape=bin, origin=tray.transform.position, orientation=tray.transform.rotation,
                closed=bin.bounds, title="ship stores", slide=SurveyorSlide
            };
            System.Array.Resize(ref parts,parts.Length+1);
            parts[^1]=stores;
        }

        // A drawer is an access point, never a second save of its contents.
        // Resume with its front flush so no pilot wakes inside the tray.
        internal void RestoreFittings(byte[] state)
        {
            int slot=stores==null ? -1 : System.Array.IndexOf(fittings,stores);
            if(slot>=0) state[slot]=0;
            FollowFittings(state,true);
        }

        // Legacy seats and footprints overlap some new cases. Keep the
        // player on the same side of the sealed utility door.
        internal static Vector3 ResumeStores(ShipType hull,Vector3 feet,CharacterController pilot)
        {
            if(hull.Deck==ShipType.Layout.Cutter) return KestrelWalk.ClearStores(feet,pilot);
            if(hull==ShipType.Swift && feet.y is >-.25f and <1.0f &&
                feet.x is >.44f and <1.75f && feet.z is >=-2.66f and <-1.87f)
                return new(.85f,.015f,-1.58f);
            float radius=pilot.radius+pilot.skinWidth;
            bool InCase(Vector3 low,Vector3 high)
            {
                if(feet.y<low.y-.2f || feet.y>=high.y) return false;
                var nearest=new Vector3(Mathf.Clamp(feet.x,low.x,high.x),feet.y,Mathf.Clamp(feet.z,low.z,high.z));
                return (feet-nearest).sqrMagnitude<radius*radius;
            }
            if(hull==ShipType.Surveyor && hull.Air.At(feet)==ShipAir.Room.WetRoom &&
                InCase(new(-1.49f,.094f,-4.20f),new(-.87f,1.055f,-3.789f)))
                return new(-1.18f,.105f,-3.10f);
            if(hull==ShipType.Turnstone && hull.Air.At(feet)!=ShipAir.Room.WetRoom) return feet;
            if(hull==ShipType.Turnstone && InCase(new(1.612f,1.28f,6.797f),new(1.923f,2.388f,7.752f)))
                return new(1.09f,1.29f,7.46f);
            if(hull==ShipType.Dray && InCase(new(-1.222f,1.406f,9.065f),new(-.592f,3.460f,9.690f)))
                return new(-.905f,1.415f,10.450f);
            return feet;
        }

        // Use the physical bin, including its open top. The ray over its pull
        // lands inside the drawer as it approaches a stationary observer.
        bool CanUseBin(Ray ray) => Inventory.OnFoot(game) &&
            !game.Outside && game.AirRoom==ShipAir.Room.WetRoom &&
            Physics.Raycast(ray,out var hit,1.5f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
            hit.collider==bin;

        internal bool AtBin => stores is { open:true, progress:1 } &&
            CanUseBin(new Ray(game.eyes.transform.position,game.eyes.transform.forward));

        // Let the runner finish before the inventory pauses movement. The drawer
        // stays open when the pack closes.
        bool PresentStores()
        {
            if(!stores.open) presentStores=false;
            if(!stores.open || stores.progress<1) return false;
            if(presentStores)
            {
                presentStores=false;
                if(game.Pack.OpenStores(game)) return true;
            }
            return false;
        }
    }
}
