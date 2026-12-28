using UnityEngine;

namespace Heliopause
{
    public sealed partial class Joinery
    {
        const string StoreBody="Stores drawer";
        Part stores;
        BoxCollider bin;
        bool presentStores;

        // Use the physical bin, including its open top. The ray over its pull
        // lands inside the drawer as it approaches a stationary observer.
        bool CanUseBin(Ray ray) => game.Crew?.Visiting!=true && Inventory.OnFoot(game) &&
            !game.Outside && game.AirRoom==ShipAir.Room.WetRoom &&
            Physics.Raycast(ray,out var hit,1.5f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
            hit.collider==bin;

        internal bool AtBin => stores is { open:true, progress:1 } &&
            CanUseBin(new Ray(game.eyes.transform.position,game.eyes.transform.forward));

        // Let the runner finish before the inventory pauses movement. Losing
        // sight of it, a blocked opening, or closing the pack cancels the use.
        bool PresentStores()
        {
            if(!stores.open) presentStores=false;
            if(!stores.open || stores.progress<1) return false;
            if(presentStores)
            {
                presentStores=false;
                if(game.Pack.OpenSwiftStores(game)) return true;
            }
            if(game.Pack.Beside!=game.Stores && !Blocked(stores,0,game.transform.position) &&
                !GuestBlocked(stores,0)) Use(stores,true);
            return false;
        }
    }
}
