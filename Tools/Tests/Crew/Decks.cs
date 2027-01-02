using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        // As a client that skips its own refusal would ask.
        internal void DemandBoarding(int captain) =>
            Ask(new CrewRequest { What=CrewAsk.Party,Ship=LocalPeer,Action=CrewAction.Board,Target=captain });
        internal bool SamePlan(int captain) => CrewHost.Berths(Me,Find(captain));
    }

    // The ships of this pair, and where one stands and reaches on each. Kestrel
    // brings the cabin and the side hatch, Dray the hold, its vehicles and the ramp.
    public sealed partial class TwoPilots
    {
        static readonly string[] hulls=(Environment.GetEnvironmentVariable("CREW_HULLS") ?? "Kestrel,Kestrel").Split(',');
        static ShipType HostHull => ShipType.Named(hulls[0]);
        static ShipType GuestHull => ShipType.Named(hulls[1]);
        static ShipType OwnerHull => Reverse ? GuestHull : HostHull;

        static Vector3 Panel(string door,int side) => ShipPlan.Load(ShipType.Dray.Plan).Door(door).panels[side].position;
        static bool Hauls(ShipType ship) => ship==ShipType.Dray;

        // In the side doorway, so far from the centre line towards the door.
        static Vector3 AtHatch(ShipType ship,float across) => new(ship.Entry.Out*across,.06f,ship.Entry.Z);
        static Vector3 PastSill(ShipType ship) => AtHatch(ship,ship.Entry.Seal+.83f);
        // Away from the ship at its side door, with some drift along and up.
        static Vector3 Off(ShipType ship,float across,float up,float along) => new(ship.Entry.Out*across,up,along);
        // Inside, clear of the side door and of the draught through it.
        static Vector3 Forward(ShipType ship) => ship==ShipType.Swift ? ship.Deck.Spawn : Hauls(ship) ? new(1.3f,.06f,5.2f) : new(0,.06f,-2.8f);
        // Aft of the engineering door, on the deck in front of it.
        static (Vector3 feet,Vector3 aim,Vector3 sill) Engineering(ShipType ship) => Hauls(ship) ?
            (new(0,.08f,6),new(.06f,1.3f,7.72f),new(.06f,.08f,7.72f)) :
            (new(.10f,.08f,-4.32f),new(.16f,1.32f,-5.57f),new(0,.08f,-5.57f));
        // On the hold deck beside the inner switch of the ramp.
        static readonly Vector3 RampSwitch=new(1.2f,.06f,-7.15f);

        static bool Has(Transform ship,string part) => Array.Exists(ship.GetComponentsInChildren<Transform>(true),t=>t.name==part);

        // Pilots of different plans see each other's ship and party up, but
        // neither side lets one walk the deck of the other.
        IEnumerator MixedPlans()
        {
            Verify(HostHull.Plan!=GuestHull.Plan && !crew.SamePlan(Other),"two ships with different plans");
            // The building before this ends out on the ground, at two different moments.
            Place(Forward(game.Hull));
            yield return Sync("mixed-ready");
            yield return Wait("remote vessel materialized",()=>GameObject.Find(RemoteName));
            Verify(Has(GameObject.Find(RemoteName).transform,"Ramp inner")==Hauls(Find(Other).Hull),
                "the ramp belongs only to the remote freighter");
            yield return FormParty();
            yield return Sync("mixed-party");
            Verify(!crew.Can(CrewAction.Board,Other),"the other deck is closed to this pilot");
            if(!IsHost)
            {
                crew.Act(CrewAction.Board,host);
                Verify(game.Message.Contains($"between a {GuestHull.Name} and a {HostHull.Name}"),"and the pilot is told why, "+game.Message);
                crew.DemandBoarding(host);
                yield return Wait("the host answers the demand",()=>crew.Unanswered==0);
            }
            yield return new WaitForSeconds(.5f);
            yield return Sync("mixed-asked");
            Verify(!crew.Visiting && Find(guest).Aboard==guest && Find(host).Aboard==host,"the host refuses it as well");
            yield return Sync("mixed-refused");
            if(!IsHost) Act(CrewAction.Leave,guest);
            yield return Wait("the mixed party parts",()=>Find(guest).Leader!=Find(host).Leader);
            yield return Sync("mixed-left");
        }
    }
}
