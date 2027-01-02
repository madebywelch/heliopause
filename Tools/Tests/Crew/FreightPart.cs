using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        IEnumerator FreightPart()
        {
            if(IsHost) Take(Expedition.Station.Helm);
            yield return Wait("captain at helm",()=>Find(host).Frame.Seated);
            yield return FormParty();
            yield return Freight();
            yield return Sync("complete");
        }

        static Shipment Box(int slot,FreightStage stage)
        {
            var hold=new CourierManifest();
            Verify(hold.Box(0),"printed an ore box");
            var box=hold[0];
            (box.Slot,box.Stage,box.Carrier)=(slot,stage,-1);
            return box;
        }

        Vector3 SharedFloor => game.ObservedHull.Floor;

        void BesideCase()
        {
            var hull=game.ObservedHull;
            var spot=game.Freight[0] is { Stage:FreightStage.Secured } job ? job.Rest : SharedFloor;
            Place(hull==ShipType.Swift ? hull.Deck.Beside : Hauls(hull) ? new Vector3(-.3f,.09f,spot.z) : new Vector3(1.45f,.06f,-3.75f));
            Verify(!game.Outside,"standing on the shared deck");
        }

        // Whoever leaves from another deck wakes up there, in the same party (CrewStay.Rouse).
        IEnumerator BackAboard()
        {
            yield return Wait("both pilots connected",()=>crew.Pilots?.Length==2,60);
            yield return Wait("returning helper wakes on the captain's deck in the same party",()=>
                crew.LocalPeer==(IsHost?host:guest) && Find(host)?.Aboard==host && Find(guest)?.Aboard==host &&
                Find(guest).Leader==host && Find(guest).InvitedBy<0 && crew.Visiting==!IsHost);
            yield return Wait("both are close enough to share the captain's animals",()=>
                crew.Nearby(host,guest,30) && crew.Authority(guest,30)==host);
        }

        IEnumerator JoinFreighter(string id)
        {
            if(Helper && crew.Me.Aboard!=Owner) Act(CrewAction.Board,Owner);
            yield return Wait("freight crew aboard",()=>Find(Handler).Aboard==Owner &&
                game.Freight!=null && game.ObservedHull==Find(Owner).Hull && game.FreightLanded);
            if(Helper)
            {
                yield return Wait("visiting exterior matches the captain",()=>
                    game.Model.transform.parent.Find(OwnerHull.Name).gameObject.activeSelf);
                Verify((game.ObservedRamp!=null)==Freighter &&
                    (game.CargoRamp==null || game.ObservedRamp!=game.CargoRamp),
                    "only the occupied vessel supplies a cargo ramp");
                Verify(game.Manifest!=game.Freight && game.Manifest.Count==0,
                    "parked ship's manifest is independent");
            }
            yield return Sync(id);
        }

        IEnumerator Freight()
        {
            yield return JoinFreighter("loading");
            if(Reverse)
            {
                if(Helper)
                {
                    var door=Engineering(game.ObservedHull);
                    Place(door.feet);
                    LookAt(door.aim);
                    yield return Wait("host sees guest's engineering door",()=>game.Prompt.Contains("Open engineering"));
                    yield return Tap(Key.E);
                }
                yield return Wait("guest captain grants host access to engineering",()=>game.Bay.Door.Aperture>.995f);
            }
            int before=game.Manifest.Credits;
            if(!Helper)
            {
                var spot=game.Ashore(new Pose(new Vector3(10,0,4),Quaternion.identity));
                Verify(game.Manifest.Box(Owner) && game.Manifest.Act(game,0,FreightAction.SetDown,Owner,-1,spot,default),
                    "captain puts an ore box outside");
            }
            yield return Wait("box on the ground",()=>game.Freight[0] is { Own:true,Stage:FreightStage.Ground });
            var order=game.Freight[0];
            int revision=order.Revision;
            string id=order.Id;
            yield return Sync("ready-to-lift");
            if(Helper)
            {
                Verify(!crew.RequestFreight(0,FreightAction.Lift) && !crew.RequestFreight(-1,FreightAction.Lift) &&
                    !crew.RequestFreight(game.Freight.Capacity,FreightAction.Lift),"aisle and invalid slot cannot lift");
                Verify(order.Spot.Locate(game,out var at),"box on this planet");
                Place(at.position+Vector3.right);
                yield return Wait("helper outside beside the box",()=>game.Outside && Find(Handler).Frame.Outside);
                Verify(crew.RequestFreight(0,FreightAction.Lift) && crew.RequestFreight(0,FreightAction.Lift),
                    "repeated lift on the same revision sent");
            }
            yield return Wait("one lift and carrier assignment",()=>game.Freight[0]?.Carrier==Handler);
            Verify(game.Freight[0].Revision==revision+1,"stale request had no effect");
            // The helper sets the case down next. A slow host has to look first.
            yield return Sync("picked");
            Verify(game.Mass.CargoKg==0,"case in helper's hand outside the ship contributes no mass");
            if(!Helper) yield return Wait("case visible in helper hand",()=>GameObject.Find("Crew "+Handler+"/Transit case"));
            if(IsHost && !Helper)
            {
                if(!game.EngineOn) yield return Tap(Key.I);
                yield return Wait("captain ready with passenger carrying",()=>game.DriveReady &&
                    game.Seat==Expedition.Station.Helm && !game.DoorOpen && game.damage.CanSeal);
            }
            yield return Sync("carrier-seen");
            yield return CaseOnGround();
            order=game.Freight[0];
            yield return Sync("collected");
            if(Helper)
            {
                Verify(!crew.RequestFreight(0,FreightAction.Secure),"outside avatar cannot secure through the hull");
                BesideCase();
                yield return AimControl(SharedFloor);
                yield return Wait("crew can set the case on deck",()=>game.Prompt.Contains("Set down"));
                yield return Tap(Key.E);
            }
            yield return Wait("captain and helper see secured case",()=>game.Freight[0]?.Stage==FreightStage.Secured);
            Verify(game.Mass.CargoKg==order.Kilograms,"both account for a single secured case");
            yield return Sync("secured");
            if(Helper) Verify(crew.RequestFreight(0,FreightAction.Release),"helper removes case for departure test");
            yield return Wait("helper carrying again",()=>game.Freight[0]?.Carrier==Handler);
            Verify(game.Mass.CargoKg==order.Kilograms,"unlatching a case on deck preserves total cargo mass");
            yield return Sync("carrying");
            yield return StrapFreight(order);
            if(Reverse)
            {
                if(Helper) Act(CrewAction.Return,Handler);
                yield return Wait("helper returns to own ship",()=>Find(Handler).Aboard==Handler);
            }
            else if(Helper)
            {
                Debug.Log($"CREW LINK {Role} leaving {crew.DepartureLink(Owner)}");
                crew.Disconnect();
                yield return Title();
            }
            else yield return Wait("helper connection closed",()=>crew.Pilots.Length==1);
            if(!Helper) yield return Wait("orphaned case automatically returned",()=>
                game.Manifest[0]?.Id==id && game.Manifest[0].Stage==FreightStage.Secured && game.Manifest[0].Carrier<0);
            yield return Sync("recalled");
            if(!Reverse)
            {
                if(Helper) yield return Connect();
                yield return BackAboard();
                if(Part=="") yield return ReplayedWorld();
            }
            yield return JoinFreighter("again");
            yield return Wait("same box after return",()=>game.Freight[0]?.Id==id &&
                game.Freight[0].Stage==FreightStage.Secured);
            Verify(game.Manifest.Credits==before,"handling cargo leaves both balances alone");
        }
    }
}
