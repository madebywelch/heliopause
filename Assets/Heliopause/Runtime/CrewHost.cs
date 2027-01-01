using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The host owns pilot numbers and seats independently of socket lifetime.
    // Guests reuse the roster index, link state and send cadence.
    internal sealed partial class CrewHost
    {
        internal interface Output
        {
            void Admit(int socket);
            void Reject(int socket,string reason);
            void Refuse(int socket,CrewRefusal reason,string guestBuild);
            int Backlog(int socket);
            void Send(int socket,ReadOnlySpan<byte> bytes);
            void Arrived(CrewPilot pilot,bool resumed);
            void Interrupted(CrewPilot pilot);
            void Leaving(int peer);
            void Departed(CrewPilot pilot);
        }

        readonly Output output;
        const float SnapshotInterval=1f/15f;
        internal const float JoinTimeout=15;
        internal bool urgent,rosterDue;
        double due;
        // The first byte of every message. The three used before admission
        // keep their numbers for good. See CrewHello.
        internal enum Kind : byte { Hello=1, Welcome, Refusal, Cargo, Roster, Snapshot, Probe, Request, Answer, Replica=11, Bye, CircuitCheck, LegacySettlement, ChangeShip }

        // Message 10 was the live share path. Never reuse it.
        internal const int CargoLayout=15;
        // One connection. Guests use endpoint 0 even without a pilot 0.
        internal sealed class Member
        {
            internal readonly int Socket;
            internal readonly CrewSnapshots.Link Frames=new(ordered:true);
            internal readonly CrewMeter Meter=new();
            internal readonly CrewBudget Budget=new();
            internal readonly CrewInterest.List Near=new();
            internal readonly CrewFacts.Link Facts=new();
            internal readonly RosterLink Roster=new();
            // Old records on their way, and how many of them by channel.
            internal readonly Queue<byte[]> Behind=new();
            internal readonly Dictionary<byte,int> Waits=new();
            internal CrewRequest.Allowance Allowance;
            internal double Trip;
            internal int Call;
            internal Member(int socket) => Socket=socket;
        }

        // Pilot number to connection, and a socket's private number back to it.
        internal readonly Dictionary<int,Member> members=new();
        internal readonly Dictionary<int,int> pilots=new();
        readonly HashSet<int> announced=new();
        internal readonly CrewSnapshots frames=new();
        internal readonly CrewInterest interest=new();
        Member serving;
        readonly Func<int> room;
        readonly Action<byte[]> give;

        internal CrewHost(Output output)
        {
            this.output=output;
            room=() => serving.Budget.Room;
            give=packet => Transmit(serving,packet);
        }

        CrewPilot[] pilotList=Array.Empty<CrewPilot>();
        readonly Dictionary<int,CrewPilot> byNumber=new();
        internal CrewPilot[] Pilots
        {
            get => pilotList;
            set
            {
                pilotList=value;
                byNumber.Clear();
                foreach(var p in value) byNumber[p.Peer]=p;
            }
        }
        internal CrewPilot Find(int peer) => byNumber.TryGetValue(peer,out var pilot) ? pilot : null;

        internal static bool ValidName(string s)
        {
            if(string.IsNullOrWhiteSpace(s) || s.Length>20 || s.Trim()!=s) return false;
            foreach(char c in s) if(!char.IsLetterOrDigit(c) && c!=' ' && c!='-') return false;
            return true;
        }

        internal static CrewPilot NewPilot(int number,int dock,string name) =>
            new() { Peer=number,Leader=number,Aboard=number,Dock=dock,Name=name };

        // A visitor walks their own deck in the captain's colours. The hauler shares
        // no deck with the cutters, so its rooms are open to haulers alone for now.
        internal static bool Berths(CrewPilot guest,CrewPilot captain) => guest==null || captain==null || guest.Hull?.Plan==captain.Hull?.Plan;
        internal CrewAnswer Judge(int sender,CrewAction action,int peer,bool driving) =>
            action==CrewAction.Board && driving ? CrewAnswer.Trike :
            action==CrewAction.Board && !Berths(Find(sender),Find(peer)) ? CrewAnswer.Unfit :
            CrewParty.Judge(Pilots,sender,action,peer);

        // Host only.
        internal CrewAnswer Apply(int sender,CrewAction action,int target,bool driving)
        {
            // A hatch belongs to its captain and is asked for by hand.
            if(action==CrewAction.Hatch) return CrewAnswer.Unfit;
            var allowed=Judge(sender,action,target,driving);
            if(allowed!=CrewAnswer.Done) return allowed;
            CrewParty.Apply(Pilots,sender,action,target);
            if(action==CrewAction.Board)
            {
                Settle(Find(sender),Find(target));
            }
            urgent=rosterDue=true;
            return CrewAnswer.Done;
        }

        internal void ReturnFromLostShips()
        {
            foreach(var p in Pilots)
                if(p.Aboard!=p.Peer && Find(p.Aboard).Frame.Lost)
                {
                    p.Aboard=p.Peer;
                    urgent=rosterDue=true;
                }
        }

        // Host. Somebody who slept aboard another ship wakes up there, wherever it is now.
        void Rouse(CrewPilot pilot)
        {
            if(!slept.Remove(pilot.Peer,out var was)) return;
            if(was.leader!=pilot.Peer && Find(was.leader) is { } leader && leader.Leader==leader.Peer) pilot.Leader=was.leader;
            if(was.aboard==pilot.Peer || Find(was.aboard) is not { } deck || deck.Leader!=pilot.Leader || deck.Aboard!=deck.Peer || !Berths(pilot,deck)) return;
            pilot.Aboard=was.aboard;
            Settle(pilot,deck);
        }

        // Suppress the old ship-relative pose until the first sample
        // in the destination cabin arrives.
        static void Settle(CrewPilot pilot,CrewPilot deck)
        {
            ref var body=ref pilot.Frame;
            body.Deck=deck.Peer;
            body.Feet=CrewParty.Aisle(deck.Frame.Feet,deck.Hull);
            body.Facing=Quaternion.identity;
            body.ChairSite=0;
            body.ChairId=0;
            body.Seated=body.Outside=body.Crouched=body.Grounded=false;
            body.Walking=Vector3.zero;
        }

        // Past the door and in the roster.
        internal bool Joined(Member member) => pilots.TryGetValue(member.Socket,out int number) && Find(number)!=null;

        // Where everybody is, for every question about who is near whom.
        internal void Survey()
        {
            interest.Clear();
            foreach(var pilot in Pilots) interest.Add(pilot,Find(pilot.Aboard));
        }

        // The first pose of a new arrival makes them a member of the crew.
        internal void Enter(int socket,CrewPilot pilot,CrewWeather weather,Vector2Int[] sites)
        {
            // Everyone else must see a returning pilot leave before they come
            // back, or their machines would keep the state of the old visit.
            if(announced.Contains(pilot.Peer)) PublishRoster(weather,sites);
            if(announced.Contains(pilot.Peer)) throw new InvalidOperationException("A returning pilot never left.");
            waiting.Remove(socket);
            var roster=Pilots;
            Array.Resize(ref roster,roster.Length+1);
            roster[roster.Length-1]=pilot;
            Pilots=roster;
            Rouse(pilot);
            Survey();
            foreach(var member in members.Values) member.Near.Due=double.NegativeInfinity;
            output.Arrived(pilot,false);
            urgent=rosterDue=true;
        }

        void Release(int socket,int number)
        {
            waiting.Remove(socket);
            pilots.Remove(socket);
            members.Remove(number);
        }

        void Dropped(int peer)
        {
            var pilot=Find(peer);
            absent.Remove(peer);
            if(pilot==null) return;
            slept[peer]=(pilot.Leader,pilot.Aboard);
            CrewParty.Depart(Pilots,peer);
            // Replica cleanup (including cell ownership) needs the departing hull.
            frames.Forget(peer);
            output.Leaving(peer);
            Pilots=Array.FindAll(Pilots,p=>p!=pilot);
            Survey();
            foreach(var member in members.Values)
                if(member.Roster.Told.Remove(peer)) member.Roster.Gone.Add(peer);
            entries.Remove(peer);
            output.Departed(pilot);
            urgent=rosterDue=true;
        }

        internal void Disconnect(int socket,double now,bool keepSeat)
        {
            if(!pilots.TryGetValue(socket,out int peer)) { waiting.Remove(socket); return; }
            Release(socket,peer);
            if(keepSeat && announced.Contains(peer)) Vacate(peer,now);
            else Dropped(peer);
        }

        internal void Tick(double now)
        {
            KeepSeats(now);
            int late=-1;
            foreach(var entry in waiting) if(now>entry.Value.Deadline) late=entry.Key;
            if(late<0) return;
            if(pilots.TryGetValue(late,out int number)) Release(late,number);
            Refuse(late,CrewRefusal.Timeout);
        }

        internal bool Due(double now,double upload)
        {
            if(now<due && !urgent) return false;
            // Count from when this was due, not from the frame that got to it.
            // Otherwise 15 a second becomes 12 at 36 frames a second.
            if(now>=due) due=due+SnapshotInterval>now ? due+SnapshotInterval : now+SnapshotInterval;
            urgent=false;
            foreach(var member in members.Values) member.Budget.Tick(now,output.Backlog(member.Socket),upload/members.Count);
            return true;
        }

        internal void Transmit(Member member,ReadOnlySpan<byte> bytes)
        {
            if(member.Roster.Pending.Count!=0 && bytes[0]!=(byte)Kind.Probe)
            {
                Enqueue(member,null,bytes.ToArray(),bytes.Length+4);
                return;
            }
            SendNow(member,bytes);
        }

        void SendNow(Member member,ReadOnlySpan<byte> bytes)
        {
            member.Meter.Sent(bytes[0]==(byte)Kind.Replica?CrewMeter.Channels+bytes[1]:bytes[0],bytes.Length);
            member.Budget.Spend(bytes.Length+4);
            output.Send(member.Socket,bytes);
        }

        internal void PublishFrames(double now)
        {
            foreach(var pilot in Pilots) if(pilot.Heard) frames.Observe(pilot.Peer,pilot.Frame,now);
            foreach(var entry in members)
            {
                var member=entry.Value;
                if(Find(entry.Key)==null || member.Roster.Pending.Count!=0) continue;
                if(interest.Stale(member.Near,entry.Key,now)) interest.Make(member.Near,entry.Key,now);
                var bytes=frames.Write(member.Frames,now,(byte)Kind.Snapshot,entry.Key,member.Near,member.Budget.Room);
                if(bytes.Length!=0) Transmit(member,bytes);
            }
        }

        internal void PublishFacts(CrewFacts facts,double now)
        {
            foreach(var member in members.Values)
            {
                if(!Joined(member) || member.Roster.Pending.Count!=0) continue;
                serving=member;
                facts.Send(member.Facts,member.Near,now,room,give);
                while(member.Behind.Count!=0 && member.Budget.Room>0)
                {
                    var packet=member.Behind.Dequeue();
                    if(--member.Waits[packet[1]]==0) member.Waits.Remove(packet[1]);
                    Transmit(member,packet);
                }
            }
        }
    }
}
