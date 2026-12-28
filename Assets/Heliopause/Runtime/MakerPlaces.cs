using UnityEngine;

namespace Heliopause
{
    // Where the printer of a ship is built in. Deck metres, its back on the wall
    // and its front along the forward axis.
    internal static class MakerPlaces
    {
        internal static bool Of(ShipType ship,out Pose pose)
        {
            // On the bare wall between the lounge and the entry, clear of the arch
            // on one side and of the locker doors on the other.
            if(ship==ShipType.Kestrel) pose=new(new(1.56f,.952f,-1.441f),Quaternion.Euler(0,180,0));
            // On the workbench in the hauler's lock, under its hood. The lamp keeps the other end.
            else if(ship==ShipType.Dray) pose=new(new(2.165f,.92f,6.72f),Quaternion.Euler(0,-90,0));
            // Over the bench in the driller's lock. Its hoses end at the ceiling.
            else if(ship==ShipType.Turnstone) pose=new(new(1.45f,1.02f,6.66f),Quaternion.Euler(0,180,0));
            else { pose=default; return false; }
            return true;
        }
    }
}
