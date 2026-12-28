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
        public static bool Contains(Vector3 feet) => Same(feet,Aft) || Same(feet,Fore) || Same(feet,Sill);
        public static bool Same(Vector3 a,Vector3 b) => (a-b).sqrMagnitude<=.001f*.001f;

        public static float Yaw(Vector3 seat) => Same(seat,Sill) ? 90*Fleet.Active.Entry.Out : (Fleet.Active.Deck??ShipType.Kestrel.Deck).LoungeYaw;
        // How far the boots stand higher than they do in the pilot's chair. The step
        // under the door is only a hand's breadth lower than the seat.
        internal static float Heel(Vector3 seat) => Same(seat,Sill) ? .20f : Drop;

        public static bool Aim(Ray ray,out Vector3 seat)
        {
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

        public static bool Exit(Expedition game,CharacterController motor,out Vector3 feet)
        {
            // The knee space between settee and tea table is too narrow for
            // the standing capsule. Test the aisle and the open end in turn.
            var seat=game.transform.position;
            float radius=motor.radius+motor.skinWidth+.01f;
            bool Clear(Vector3 p)
            {
                foreach(var peer in game.Crew.Pilots)
                    if(game.Crew.Active && peer!=game.Crew.Me && peer.Aboard==game.Crew.Me.Aboard &&
                       (peer.Frame.Feet-p).sqrMagnitude<.76f*.76f) return false;
                return !Physics.CheckCapsule(p+Vector3.up*radius,
                    p+Vector3.up*(game.Feet.StandingHeight-radius),radius,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            }
            feet=default;
            // Nearest first, and never one across the other seat's knees.
            var exits=(Vector3[])(Fleet.Active.Deck??ShipType.Kestrel.Deck).LoungeExits.Clone();
            System.Array.Sort(exits,(a,b)=>(a-seat).sqrMagnitude.CompareTo((b-seat).sqrMagnitude));
            foreach(var exit in exits)
            {
                if(Same(seat,Fore) && exit.z==Aft.z || Same(seat,Aft) && exit.z==Fore.z) continue;
                // Nor through a wall or into another room.
                if(seat.x*exit.x<0 || (seat-exit).sqrMagnitude>2.4f*2.4f) continue;
                feet=exit;
                if(Clear(feet)) return true;
            }
            return false;
        }
    }
}
