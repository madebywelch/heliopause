using UnityEngine;

namespace Heliopause
{
    // Where the printer of a ship is built in. Deck metres, its back on the wall
    // and its front along the forward axis.
    internal static class MakerPlaces
    {
        internal static bool Of(ShipType ship,out Pose pose)
        {
            pose=ship?.Printer??default;
            return ship?.Printer!=null;
        }

        // Where the canister stands that pays for a refill, in metres from the printer: on the
        // bench at its free side, so far out and turned that the cheek does not hide its litres.
        // Kestrel's printer hangs on a wall without a bench, there it is the deck below.
        internal static Pose Canister(ShipType ship)
        {
            if(ship==ShipType.Kestrel) return new(new(.33f,-.934f,.235f),Quaternion.identity);
            int side=ship==ShipType.Swift || ship==ShipType.Heron ? 1 : -1;
            return new(new(side*.6f,0,.33f),Quaternion.Euler(0,side*-15,0));
        }
    }
}
