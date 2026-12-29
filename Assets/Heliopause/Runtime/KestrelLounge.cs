using UnityEngine;

namespace Heliopause
{
    internal static class KestrelLounge
    {
        // The two end cushions carry loose pillows. The middle pair sit
        // 77 mm lower than the helm relative to the same carpet.
        public const float Drop=.077f;
        public static Vector3 Aft => (Fleet.Active.Deck??ShipType.Kestrel.Deck).LoungeAft;
        public static Vector3 Fore => (Fleet.Active.Deck??ShipType.Kestrel.Deck).LoungeFore;
        // Where one sits in the open side door of a ship that has room for it.
        internal static Vector3 Sill => (Fleet.Active.Deck??ShipType.Kestrel.Deck).Sill;
        public static bool Contains(Vector3 feet) => Contains(feet,Fleet.Active.Deck??ShipType.Kestrel.Deck);
        internal static bool Contains(Vector3 feet,ShipType.Layout deck) =>
            Same(feet,deck.LoungeAft) || Same(feet,deck.LoungeFore) || Same(feet,deck.Sill);
        public static bool Same(Vector3 a,Vector3 b) => (a-b).sqrMagnitude<=.001f*.001f;

        public static float Yaw(Vector3 seat) => Same(seat,Sill) ? 90*Fleet.Active.Entry.Out : (Fleet.Active.Deck??ShipType.Kestrel.Deck).LoungeYaw;
        // Rise above the helm pose. Turnstone's foot rail tops out at 2.355 m,
        // 229.5 mm above the seat origin. The helm sole starts at 31.5 mm.
        internal static float Heel(ShipType.Layout deck) =>
            deck==ShipType.Layout.Builder ? 0 : deck==ShipType.Layout.Driller ? .20f : Drop;

        public static bool Aim(Ray ray,out Vector3 seat)
        {
            // Heron has a single aft chair. Its high back is what one sees from the aisle.
            if(Fleet.Active==ShipType.Heron) { seat=Aft; return true; }
            seat=default;
            if(ray.direction.y>=-.08f) return false;
            float best=3.1f;
            foreach(var place in new[]{Aft,Fore,Sill})
            {
                // The walking collider stands proud of the actual upholstery.
                // Require the sight line to land on the exposed cushion itself.
                float distance=(place.y+.5545f-ray.origin.y)/ray.direction.y;
                if(!(distance>0 && distance<=best)) continue;
                var on=Quaternion.Euler(0,-Yaw(place),0)*(ray.GetPoint(distance)-place);
                if(on.z is <-.166f or >.284f || Mathf.Abs(on.x)>=.38f) continue;
                (seat,best)=(place,distance);
            }
            return seat!=default;
        }

        public static bool Exit(Expedition game,out Vector3 feet)
        {
            // The knee space between settee and tea table is too narrow for
            // the standing capsule. Test the aisle and the open end in turn.
            var seat=game.transform.position;
            feet=default;
            // Nearest first, and never one across the other seat's knees.
            var exits=(Vector3[])(Fleet.Active.Deck??ShipType.Kestrel.Deck).LoungeExits.Clone();
            System.Array.Sort(exits,(a,b)=>(a-seat).sqrMagnitude.CompareTo((b-seat).sqrMagnitude));
            foreach(var exit in exits)
            {
                if(Same(seat,Fore) && exit.z==Aft.z || Same(seat,Aft) && exit.z==Fore.z) continue;
                // Nor through a wall or into another room.
                if(seat.x*exit.x<0 || (seat-exit).sqrMagnitude>2.4f*2.4f) continue;
                if(!game.Feet.TryStand(exit,out feet)) continue;
                bool taken=false;
                foreach(var peer in game.Crew.Pilots)
                    if(game.Crew.Active && peer!=game.Crew.Me && peer.Aboard==game.Crew.Me.Aboard &&
                       (peer.Frame.Feet-feet).sqrMagnitude<.76f*.76f) taken=true;
                if(!taken) return true;
            }
            return false;
        }
    }
}
