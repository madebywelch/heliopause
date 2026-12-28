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
    }
}
