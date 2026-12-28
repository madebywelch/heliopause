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
        public static bool Contains(Vector3 feet) => Same(feet,Aft) || Same(feet,Fore);
        public static bool Same(Vector3 a,Vector3 b) => (a-b).sqrMagnitude<=.001f*.001f;

        public static float Yaw => (Fleet.Active.Deck??ShipType.Kestrel.Deck).LoungeYaw;

        public static bool Aim(Ray ray,out Vector3 seat)
        {
            seat=default;
            if(ray.direction.y>=-.08f) return false;
            // The walking collider stands proud of the actual upholstery.
            // Require the sight line to land on the exposed cushion itself.
            float distance=(Aft.y+.5545f-ray.origin.y)/ray.direction.y;
            if(distance<=0 || distance>3.1f) return false;
            var p=ray.GetPoint(distance);
            seat=(p-Fore).sqrMagnitude<(p-Aft).sqrMagnitude ? Fore : Aft;
            var on=Quaternion.Euler(0,-Yaw,0)*(p-seat);
            return on.z is >=-.166f and <=.284f && Mathf.Abs(on.x)<.38f;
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
            foreach(var exit in (Fleet.Active.Deck??ShipType.Kestrel.Deck).LoungeExits)
            {
                if(Same(seat,Fore) && exit.z==Aft.z || Same(seat,Aft) && exit.z==Fore.z) continue;
                // Nor through the wall of the washroom.
                if(seat.x*exit.x<0) continue;
                feet=exit;
                if(Clear(feet)) return true;
            }
            return false;
        }
    }
}
