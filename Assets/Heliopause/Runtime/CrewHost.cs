using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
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
        const double SnapshotInterval=1d/15;
        internal const float JoinTimeout=15;
        const double LoadTimeout=60;
        internal bool urgent,rosterDue;
        const int Phases=4;
        readonly double[] due=new double[Phases];
        int phases;
        internal bool PublishChannels { get; private set; }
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
            internal int Reserved;
            internal CrewRequest.Allowance Allowance;
            internal double Trip;
            internal int Call;
            // This round's snapshot, until it is sent. See PublishFrames.
            internal byte[] Page=Array.Empty<byte>();
            internal int Written;
            internal Member(int socket) => Socket=socket;
        }

        // Pilot number to connection, and a socket's private number back to it.
        internal readonly Dictionary<int,Member> members=new();
        internal readonly Dictionary<int,int> pilots=new();
        readonly HashSet<int> announced=new();
        internal readonly CrewSnapshots frames=new();
        internal readonly CrewInterest interest=new();
        readonly Action<Member,byte[]> sendHistory;

        internal CrewHost(Output output)
        {
            this.output=output;
            sendHistory=(member,packet)=>Transmit(member,packet);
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
            foreach(var entry in members)
            {
                var member=entry.Value;
                if(interest.InSight(entry.Key,pilot.Peer)) member.Near.Due=double.NegativeInfinity;
                else member.Facts.Arrivals.Add(pilot.Peer);
            }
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
            bool wasAnnounced=announced.Contains(peer);
            foreach(var member in members.Values)
            {
                // Rebuild from the new survey before a stale list can recreate
                // the departed pilot. Flights still refer to their original tracks.
                member.Near.Due=double.NegativeInfinity;
                member.Frames.Tracks.Remove(peer);
                member.Facts.Pilots.Remove(peer);
                if(wasAnnounced && member.Roster.HasRoster) member.Roster.Gone.Add(peer);
            }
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

        bool Serving(int peer) => (phases & (1<<(peer%Phases)))!=0;

        internal bool Due(double now,double upload,bool host=true)
        {
            // Phase zero also clocks the roster, contacts and guest sends.
            // At lower frame rates several groups can fall due together.
            int groups=host ? Phases : 1;
            if(due[0]==0)
                for(int i=0;i<groups;i++) due[i]=now+i*SnapshotInterval/groups;
            phases=0;
            for(int i=0;i<groups;i++)
            {
                if(now+1e-7<due[i]) continue;
                phases|=1<<i;
                // Keep the spacing even after a hitch. Send only the latest pose.
                due[i]+=SnapshotInterval*(1+Math.Floor((now+1e-7-due[i])/SnapshotInterval));
            }
            if(phases==0 && !urgent) return false;
            if(urgent || !host) phases=(1<<Phases)-1;
            urgent=false;
            PublishChannels=Serving(0);
            bool any=PublishChannels;
            foreach(var entry in members)
            {
                if(!Serving(entry.Key)) continue;
                any=true;
                var member=entry.Value;
                member.Budget.Tick(now,output.Backlog(member.Socket),upload/members.Count);
            }
            if(any) history.Tick(now,upload);
            return any;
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
            history.Spend(bytes.Length+4);
            output.Send(member.Socket,bytes);
        }

        // What one thread needs to serve a listener. No two share one.
        sealed class Hand
        {
            internal readonly CrewInterest.Sorter Sorter=new();
            internal readonly CrewSnapshots.Writer Writer=new();
            internal readonly List<CrewSnapshots.Interest> Everybody=new();
        }
        // With fewer listeners one thread is faster, measured on one square in
        // plain .NET: eight lose at 150 and win at 200. A thread takes a few
        // listeners at a time, because some cost more than others.
        const int Crowd=175,Handful=4;
        internal static int Threads=Math.Clamp(Environment.ProcessorCount-1,1,8);
        readonly List<Hand> hands=new();
        readonly List<(int peer,Member member)> listeners=new();
        Action<int> serve;
        CrewFacts roundFacts;
        double round;
        int taken;

        // Poses come in on the game thread and stand still while every listener
        // is served, on several threads when there are many. A thread writes
        // only its hand, the list, link and page of the listeners it took, and
        // a pose record nobody has made yet. Everything is sent from here, in
        // the order of the members.
        internal void PublishFrames(double now)
        {
            foreach(var pilot in Pilots) if(pilot.Heard) frames.Observe(pilot.Peer,pilot.Frame,now);
            listeners.Clear();
            foreach(var entry in members)
                if(Serving(entry.Key) && Find(entry.Key)!=null && entry.Value.Roster.Pending.Count==0) listeners.Add((entry.Key,entry.Value));
            interest.Ready();
            frames.Ready(now);
            Dispatch(now,null);
            foreach(var (_,member) in listeners)
                if(member.Written!=0) Transmit(member,member.Page.AsSpan(0,member.Written));
        }

        void Dispatch(double now,CrewFacts facts)
        {
            roundFacts=facts;
            round=now;
            taken=0;
            int threads=listeners.Count<Crowd ? 1 : Threads;
            while(hands.Count<threads) hands.Add(new());
            if(threads==1) Serve(0);
            else
                try { Parallel.For(0,threads,serve??=Serve); }
                catch(AggregateException e) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
        }

        void Serve(int number)
        {
            var hand=hands[number];
            for(;;)
            {
                int end=Interlocked.Add(ref taken,Handful),first=end-Handful;
                if(first>=listeners.Count) return;
                for(int i=first;i<Math.Min(end,listeners.Count);i++)
                {
                    var (peer,member)=listeners[i];
                    if(roundFacts!=null)
                    {
                        roundFacts.Pick(member.Facts,member.Near,round,member.Budget.Room,hand.Everybody);
                        continue;
                    }
                    member.Written=0;
                    if(interest.Stale(member.Near,peer,round)) interest.Make(member.Near,peer,round,hand.Sorter);
                    var bytes=frames.Write(hand.Writer,member.Frames,round,(byte)Kind.Snapshot,peer,member.Near,member.Budget.Room);
                    if(member.Page.Length<bytes.Length) member.Page=new byte[2*bytes.Length];
                    bytes.CopyTo(member.Page);
                    member.Written=bytes.Length;
                }
            }
        }

        internal void PublishFacts(CrewFacts facts,double now)
        {
            // Channels may have spent more of each budget since PublishFrames.
            // Freeze owners here. Workers only write their own link and scratch.
            foreach(var pilot in Pilots) facts.Prepare(pilot.Peer);
            listeners.Clear();
            foreach(var entry in members)
                if(Serving(entry.Key) && Joined(entry.Value) && entry.Value.Roster.Pending.Count==0) listeners.Add((entry.Key,entry.Value));
            Dispatch(now,facts);
            facts.Published();
            foreach(var (_,member) in listeners)
            {
                foreach(var selected in member.Facts.Packets) Transmit(member,selected);
                member.Facts.Packets.Clear();
                if(member.Behind.Count!=0) history.Waiting.Add(member);
            }
            if(history.Waiting.Count!=0) history.Flush(sendHistory);
        }

        // A new socket starts with a whole neighbourhood of credit. Hundreds
        // of those credits must never become one burst of old ground. Charge
        // all live traffic first, including sends between publications.
        readonly History history=new();
        internal sealed class History
        {
            internal readonly List<Member> Waiting=new();
            double left,at=double.NaN;
            int next;

            internal void Tick(double now,double upload)
            {
                double dt=double.IsNaN(at)?SnapshotInterval:Math.Max(0,now-at);
                at=now;
                left=Math.Min(upload*SnapshotInterval,left+upload*dt);
            }

            internal void Spend(int bytes) => left-=bytes;

            // One packet per turn. Allow the last
            // packet to cross zero and repay that debt before sending more.
            internal void Flush(Action<Member,byte[]> send)
            {
                int idle=0;
                while(left>0 && idle<Waiting.Count)
                {
                    if(next>=Waiting.Count) next=0;
                    var member=Waiting[next++];
                    if(member.Behind.Count==0 || member.Budget.Room<=0) { idle++; continue; }
                    // A compressed bundle can exceed a quarter second of
                    // credit. Save spare bytes for it without borrowing from
                    // the next pose. Transmit charges the full packet once.
                    int size=member.Behind.Peek().Length+4;
                    if(member.Reserved+member.Budget.Room<size)
                    {
                        member.Reserved+=member.Budget.Room;
                        member.Budget.Spend(member.Budget.Room);
                        idle++;
                        continue;
                    }
                    member.Budget.Spend(-member.Reserved);
                    member.Reserved=0;
                    idle=0;
                    var packet=member.Behind.Dequeue();
                    if(--member.Waits[packet[1]]==0) member.Waits.Remove(packet[1]);
                    send(member,packet);
                }
                Waiting.Clear();
            }
        }
    }
}
