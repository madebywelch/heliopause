using UnityEngine;

namespace Heliopause
{
    public static class CrewParty
    {
        public const float BoardingRange = 250;

        internal static Vector3 Aisle(Vector3 captain,ShipType ship)
        {
            if(ship.Deck is ShipType.Layout deck) return Mathf.Abs(captain.z-deck.Spawn.z)<.9f ? deck.Beside : deck.Spawn;
            var feet=new Vector3(0,.035f,-2.72f);
            if(Mathf.Abs(captain.z-feet.z)<.9f) feet.z=-.86f;
            return feet;
        }

        // Pilot numbers come from the session, not the order of the roster.
        static CrewPilot Find(CrewPilot[] pilots, int peer)
        {
            if (pilots == null || peer < 0) return null;
            CrewPilot match = null;
            foreach (var pilot in pilots)
            {
                if (pilot == null || pilot.Peer != peer) continue;
                if (match != null) return null;
                match = pilot;
            }
            return match;
        }

        static bool HasParty(CrewPilot[] pilots, int peer)
        {
            foreach (var p in pilots)
                if (p != null && p.Peer != peer && (p.Leader == peer || p.InvitedBy == peer)) return true;
            return false;
        }

        static bool Landed(in CrewFrame frame) =>
            frame.Landed && !frame.InTransfer && !frame.Lost && !frame.Orbit;

        // The lock at the helm keeps people out. On the ground nobody is kept in:
        // the side door always opens from the inside. In flight it stays shut.
        internal static bool LockedFor(in CrewFrame ship, bool outside) => ship.DoorsLocked && (outside || !Landed(ship));

        public static bool Can(CrewPilot[] pilots, int sender, CrewAction action, int peer) =>
            Judge(pilots, sender, action, peer) == CrewAnswer.Done;

        // The one set of rules. A refusal names the first that failed.
        internal static CrewAnswer Judge(CrewPilot[] pilots, int sender, CrewAction action, int peer)
        {
            static CrewAnswer Rule(bool ok, CrewAnswer reason) => ok ? CrewAnswer.Done : reason;
            var actor = Find(pilots, sender);
            if (actor == null) return CrewAnswer.Gone;
            if (sender == peer)
                return Rule(action == CrewAction.Return && actor.Aboard != sender ||
                    action == CrewAction.Leave && (actor.Leader != sender || HasParty(pilots, sender)), CrewAnswer.Stale);

            var target = Find(pilots, peer);
            if (target == null) return CrewAnswer.Gone;
            // A held seat preserves existing commitments, but its last frame cannot start a new one.
            if ((actor.Away || target.Away) && action is CrewAction.Invite or CrewAction.Accept or CrewAction.Board)
                return CrewAnswer.Gone;
            switch (action)
            {
                case CrewAction.Invite:
                    if (actor.Leader != sender || target.Leader != peer || HasParty(pilots, peer)) return CrewAnswer.Party;
                    if (actor.InvitedBy != -1 || target.InvitedBy != -1) return CrewAnswer.Invited;
                    return Rule(target.Aboard == peer, CrewAnswer.Passenger);
                case CrewAction.Accept:
                    if (actor.InvitedBy != peer) return CrewAnswer.Stale;
                    if (actor.Leader != sender || target.Leader != peer || HasParty(pilots, sender)) return CrewAnswer.Party;
                    if (target.InvitedBy != -1) return CrewAnswer.Invited;
                    return Rule(actor.Aboard == sender, CrewAnswer.Passenger);
                case CrewAction.Decline:
                    return Rule(actor.InvitedBy == peer, CrewAnswer.Stale);
                case CrewAction.Remove:
                    return Rule(actor.Leader == sender && (target.Leader == sender || target.InvitedBy == sender), CrewAnswer.Party);
                case CrewAction.Board:
                case CrewAction.Hatch:
                    if (actor.Leader != target.Leader) return CrewAnswer.Party;
                    if (actor.InvitedBy != -1 || target.InvitedBy != -1) return CrewAnswer.Invited;
                    if (target.Aboard != peer) return CrewAnswer.Passenger;
                    if (target.Frame.Lost) return CrewAnswer.Gone;
                    var leader = Find(pilots, actor.Leader);
                    if (leader == null || leader.Leader != leader.Peer) return CrewAnswer.Party;
                    if (action == CrewAction.Hatch)
                        return actor.Aboard != peer ? CrewAnswer.Aboard : LockedFor(target.Frame, actor.Frame.Outside) ? CrewAnswer.Locked :
                            Rule(!actor.Frame.Seated, CrewAnswer.Unfit);
                    if (actor.Aboard != sender) return CrewAnswer.Stale;
                    if (!Landed(actor.Frame) || !Landed(target.Frame)) return CrewAnswer.Landing;
                    foreach (var p in pilots)
                        if (p != null && p.Peer != sender && p.Aboard == sender) return CrewAnswer.Passenger;
                    return Rule(CrewCoordinates.Distance(actor.Frame, target.Frame) <= BoardingRange, CrewAnswer.Distance);
                default:
                    return CrewAnswer.Unfit;
            }
        }

        // The host rechecks every request against the current roster.
        public static bool Apply(CrewPilot[] pilots, int sender, CrewAction action, int peer)
        {
            if (!Can(pilots, sender, action, peer)) return false;
            var actor = Find(pilots, sender);
            switch (action)
            {
                case CrewAction.Invite: Find(pilots, peer).InvitedBy = sender; break;
                case CrewAction.Accept: actor.Leader = peer; actor.InvitedBy = -1; break;
                case CrewAction.Decline: actor.InvitedBy = -1; break;
                case CrewAction.Leave:
                case CrewAction.Remove: Depart(pilots, peer); break;
                case CrewAction.Board: actor.Aboard = peer; break;
                case CrewAction.Return: actor.Aboard = sender; break;
                case CrewAction.Hatch: break; // The visited ship owns the hatch mechanism.
            }
            return true;
        }

        // Also works if the transport has already dropped the departing pilot.
        public static void Depart(CrewPilot[] pilots, int peer)
        {
            if (pilots == null || peer < 0) return;
            foreach (var p in pilots)
            {
                if (p == null) continue;
                if (p.Peer == peer || p.Leader == peer)
                {
                    p.Leader = p.Aboard = p.Peer;
                    p.InvitedBy = -1;
                }
                else
                {
                    if (p.Aboard == peer) p.Aboard = p.Peer;
                    if (p.InvitedBy == peer) p.InvitedBy = -1;
                }
            }
        }
    }
}
