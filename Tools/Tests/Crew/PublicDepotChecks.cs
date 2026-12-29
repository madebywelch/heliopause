using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        // Observe the other captain's counter before either pilot has invited
        // the other. Matching slot numbers are deliberately not permission.
        IEnumerator CheckPublicDepots()
        {
            yield return Wait("ships ready for separate dispatches",()=>game.FreightLanded &&
                !crew.Visiting && game.Manifest.Count==0);
            int credits=game.Manifest.Credits;
            Verify(CourierManifest.CargoFixture.RestorePickup(game,2,FreightKind.Dispatch),"independent dispatch restored");
            string mine=game.Manifest[0].Id;
            yield return Wait("both physical depots and landing clearings",()=>
            {
                if(Find(Other).Mirror?[0] is not Shipment parcel) return false;
                return game.Depot.Terminal(0) && game.Depot.HasSite(parcel.PickupEast,parcel.PickupNorth) &&
                    game.Guidance.Clear(parcel.PickupEast,parcel.PickupNorth,0);
            });
            var other=Find(Other);
            var job=other.Mirror[0];
            var offset=FreightRoute.Offset(game,job.PickupEast,job.PickupNorth);
            Physics.SyncTransforms();
            MeshCollider terminal=null;
            int copies=0;
            foreach(var collider in Object.FindObjectsByType<MeshCollider>())
            {
                if(!collider.sharedMesh || collider.sharedMesh.name!="Freight contact") continue;
                var delta=game.Rotation*collider.transform.position;
                if(Vector2.Distance(new Vector2(delta.x,delta.z),offset)>.08f) continue;
                terminal=collider;
                copies++;
            }
            Verify(copies==1 && terminal && terminal.enabled && terminal.transform!=game.Depot.Terminal(0) &&
                terminal.GetComponentInChildren<MeshRenderer>() && LandingSite.Clear(job.PickupEast,job.PickupNorth,0),
                "one visible collidable terminal at the other pilot's surveyed site");
            var station=terminal.transform;
            float bay=other.Hull==ShipType.Sounder?-.59f:0;
            var eye=station.TransformPoint(bay,1.056f,-1.6f);
            var ray=new Ray(eye,station.forward);
            Verify(terminal.Raycast(ray,out _,2) && !game.Depot.Aim(game,ray,out _,out _,out _) &&
                !game.Depot.CanReach(station.TransformPoint(bay,.05f,-1.6f),0) &&
                !game.Depot.CanReach(game.Depot.Terminal(0).TransformPoint(0,.05f,-1.6f),0,job.Id) &&
                !crew.RequestFreight(0,FreightAction.PickUp) && game.Manifest[0].Id==mine &&
                game.Manifest[0].Stage==FreightStage.Pickup && mine!=job.Id,
                "another captain's bay cannot claim, overwrite or collect this pilot's dispatch");
            yield return Sync("public-depots");
            Verify(game.Manifest.Cancel(game,0) && game.Manifest.Credits==credits,
                "each captain cancels only their own order");
            yield return Wait("both counters have released their orders",()=>Find(Other).Mirror?.Count==0 &&
                !game.Depot.Terminal(0) && game.Guidance.Terminals.Count==0);
            yield return Sync("public-depots-cleared");
        }
    }
}
