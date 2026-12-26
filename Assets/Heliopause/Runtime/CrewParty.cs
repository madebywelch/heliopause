namespace Heliopause
{
    public static class CrewParty
    {
        public const float BoardingRange = 250;

        // Peer IDs come from the connection, not the order of the roster.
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

        public static bool Can(CrewPilot[] pilots, int sender, CrewAction action, int peer)
        {
            var actor = Find(pilots, sender);
            if (actor == null) return false;
            if (sender == peer)
            {
                if (action == CrewAction.Return) return actor.Aboard != sender;
                return action == CrewAction.Leave && (actor.Leader != sender || HasParty(pilots, sender));
            }

            var target = Find(pilots, peer);
            if (target == null) return false;
            switch (action)
            {
                case CrewAction.Invite:
                    return actor.Leader == sender && actor.InvitedBy == -1 && target.Leader == peer &&
                        target.InvitedBy == -1 && target.Aboard == peer && !HasParty(pilots, peer);
                case CrewAction.Accept:
                    return actor.InvitedBy == peer && actor.Leader == sender && actor.Aboard == sender &&
                        target.Leader == peer && target.InvitedBy == -1 && !HasParty(pilots, sender);
                case CrewAction.Decline:
                    return actor.InvitedBy == peer;
                case CrewAction.Remove:
                    return actor.Leader == sender && (target.Leader == sender || target.InvitedBy == sender);
                case CrewAction.Board:
                case CrewAction.Hatch:
                    if (actor.Leader != target.Leader || actor.InvitedBy != -1 || target.InvitedBy != -1 ||
                        target.Aboard != peer || target.Frame.Lost) return false;
                    var leader = Find(pilots, actor.Leader);
                    if (leader == null || leader.Leader != leader.Peer) return false;
                    if (action == CrewAction.Hatch)
                        return actor.Aboard == peer && !actor.Frame.Seated && !target.Frame.DoorsLocked &&
                            (target.Frame.HatchOpen || Landed(target.Frame));
                    if (actor.Aboard != sender || !Landed(actor.Frame) || !Landed(target.Frame)) return false;
                    foreach (var p in pilots)
                        if (p != null && p.Peer != sender && p.Aboard == sender) return false;
                    return CrewCoordinates.Distance(actor.Frame, target.Frame) <= BoardingRange;
                default:
                    return false;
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
