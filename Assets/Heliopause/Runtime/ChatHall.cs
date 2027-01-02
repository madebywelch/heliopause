using System;
using System.Collections.Generic;

namespace Heliopause
{
    // The host's side of chat: who hears a line, how fast somebody may talk and
    // what a newcomer may still read. It knows people and metres and nothing of a
    // screen, so a server without one can run it.
    internal sealed class ChatHall
    {
        // Suit radio. Walls, water, helmets and vacuum change nothing.
        internal const double Reach=100;
        internal const int Recall=5;
        const double RecallFor=300, RepeatFor=60;
        // Lines arrive in bursts, so an honest writer can seem a little early.
        const double Slack=.5;
        // A reader whose link is stuck may have this many lines on the way, and
        // Ship and Party this many. A link with a little loss is stuck for half
        // a second now and then, and that must not cost a line.
        const int Few=8, Backlog=32;
        // Nobody can read more than this from a crowd around them.
        const int Crowd=8;
        const double CrowdEvery=1/3d, TellEvery=10;

        sealed class Seat
        {
            internal ChatPace Near,Wide,Around;
            internal double ToldAt=double.NegativeInfinity;
            internal int Number=-1,Hidden,Missed,Waiting;
            internal string Last;
            internal double LastAt=double.NegativeInfinity;
            internal readonly HashSet<int> Muted=new(),Blocked=new();
            internal bool Reads(int speaker) => !Muted.Contains(speaker) && !Blocked.Contains(speaker);
        }

        sealed class Kept
        {
            internal ChatWire.Line Line;
            internal int Group;
            internal double At;
            // Who has read it, or must not.
            internal readonly HashSet<int> Done=new();
        }

        // Roster indices only. Prepending in reverse keeps delivery in roster order
        // without allocating a list for every solo deck on every publish.
        sealed class Members
        {
            readonly Dictionary<int,(int first,int count)> groups=new();
            internal int[] Next=Array.Empty<int>();

            internal void Reset(int size)
            {
                groups.Clear();
                if(Next.Length<size) Next=new int[Math.Max(size,Next.Length*2)];
            }
            internal void Add(int group,int index)
            {
                Next[index]=groups.TryGetValue(group,out var chain)?chain.first:-1;
                groups[group]=(index,chain.count+1);
            }
            internal int First(int group,int minimum) =>
                groups.TryGetValue(group,out var chain) && chain.count>=minimum?chain.first:-1;
        }

        readonly Members decks=new(),parties=new();
        internal (int roster,int members) RecallVisits;

        readonly Func<int,int,double> apart;
        readonly Func<int,bool> stuck,absent;
        readonly Action<int,ChatWire.Line> give;
        readonly Action<int,int> missed;
        readonly Dictionary<int,Seat> seats=new();
        readonly List<Kept> kept=new();
        CrewPilot[] people=Array.Empty<CrewPilot>();
        internal bool GlobalOn=true;

        // Metres between two people, whether a link is stuck, a line for one
        // reader, and how many lines a reader did not get.
        internal ChatHall(Func<int,int,double> apart,Func<int,bool> stuck,Action<int,ChatWire.Line> give,Action<int,int> missed,Func<int,bool> absent=null) =>
            (this.apart,this.stuck,this.give,this.missed,this.absent)=(apart,stuck,give,missed,absent);

        // The host knows the link broke before Away reaches the roster.
        internal static bool Live(CrewPilot reader,Func<int,bool> absent) =>
            !reader.Away && absent?.Invoke(reader.Peer)!=true;

        // The one rule. The writer's screen counts with it, too.
        internal static bool Hears(int channel,CrewPilot speaker,CrewPilot reader,double metres) => channel switch
        {
            ChatText.Nearby => Together(speaker,reader) || metres<=Reach,
            ChatText.Ship => speaker.Aboard==reader.Aboard,
            ChatText.Party => speaker.Leader==reader.Leader,
            ChatText.Global => true,
            _ => false
        };
        // On one deck. In a warp this is the only place somebody has.
        internal static bool Together(CrewPilot a,CrewPilot b) => a.Aboard==b.Aboard && !a.Frame.Outside && !b.Frame.Outside;
        static int Group(int channel,CrewPilot p) => channel==ChatText.Ship?p.Aboard:p.Leader;

        Seat At(int peer)
        {
            if(!seats.TryGetValue(peer,out var seat)) seats.Add(peer,seat=new Seat());
            return seat;
        }

        CrewPilot Find(int peer)
        {
            foreach(var p in people) if(p.Peer==peer) return p;
            return null;
        }

        internal void Left(int peer)
        {
            seats.Remove(peer);
            // Coming back starts with an empty page, so they may read these again.
            foreach(var line in kept) line.Done.Remove(peer);
        }

        internal void Listen(int peer,in ChatWire.Ears ears)
        {
            var seat=At(peer);
            seat.Hidden=ears.Hidden;
            seat.Muted.Clear();
            seat.Blocked.Clear();
            foreach(var (pilot,block) in ears.Closed) (block?seat.Blocked:seat.Muted).Add(pilot);
        }

        // Global alone grows with the number of people. The more of them speak,
        // the longer each waits, which keeps it near two lines a second.
        internal double WideEvery(double now)
        {
            int talking=0;
            foreach(var seat in seats.Values) if(now-seat.LastAt<60) talking++;
            return Math.Max(ChatPace.WideEvery,talking*.5);
        }

        void Give(int reader,ChatWire.Line line,double now)
        {
            var seat=At(reader);
            if(line.Channel==ChatText.Nearby)
            {
                if(seat.Around.Wait(now,Crowd,CrowdEvery)>0) { seat.Missed++; return; }
                seat.Around.Take(now,CrowdEvery);
            }
            if(stuck(reader) && ++seat.Waiting>(line.Channel is ChatText.Nearby or ChatText.Global?Few:Backlog)) { seat.Missed++; return; }
            give(reader,line);
        }

        // Before anything said in this round, so that a newcomer reads in order.
        internal void Tick(CrewPilot[] roster,double now)
        {
            people=roster;
            foreach(var entry in seats)
            {
                var seat=entry.Value;
                if(seat.Missed==0 && seat.Waiting==0 || stuck(entry.Key) || absent?.Invoke(entry.Key)==true) continue;
                seat.Waiting=0;
                if(seat.Missed==0 || now-seat.ToldAt<TellEvery) continue;
                missed(entry.Key,seat.Missed);
                seat.ToldAt=now;
                seat.Missed=0;
            }
            RecallVisits=default;
            if(kept.Count==0) return;
            decks.Reset(people.Length);
            parties.Reset(people.Length);
            // A reserved seat keeps its group alive even while the link is down.
            for(int i=people.Length-1;i>=0;i--)
            {
                RecallVisits.roster++;
                decks.Add(people[i].Aboard,i);
                parties.Add(people[i].Leader,i);
            }
            // Compact in place, keeping Ship and Party interleaved by time.
            int retained=0;
            for(int i=0;i<kept.Count;i++)
            {
                var old=kept[i];
                if(now-old.At>RecallFor) continue;
                bool party=old.Line.Channel==ChatText.Party;
                var members=party?parties:decks;
                int first=members.First(old.Group,party?2:1);
                if(first<0) continue;
                kept[retained++]=old;
                for(int j=first;j>=0;j=members.Next[j])
                {
                    RecallVisits.members++;
                    var p=people[j];
                    if(old.Done.Contains(p.Peer) || !Live(p,absent)) continue;
                    old.Done.Add(p.Peer);
                    var seat=At(p.Peer);
                    if((seat.Hidden>>old.Line.Channel&1)!=0 || !seat.Reads(old.Line.Speaker)) continue;
                    var line=old.Line;
                    line.Earlier=true;
                    line.Ago=(int)Math.Clamp(now-old.At,0,ChatWire.LongestWait);
                    Give(p.Peer,line,now);
                }
            }
            kept.RemoveRange(retained,kept.Count-retained);
        }

        // False if there is nothing to answer: a stranger, or a number that is
        // not newer than the last one. Then the line has been judged before.
        internal bool Say(int speaker,in ChatWire.Say say,double now,out ChatWire.Receipt receipt)
        {
            receipt=new() { Number=say.Number };
            var from=Find(speaker);
            if(from==null) return false;
            var seat=At(speaker);
            if(seat.Number>=0 && (ushort)(say.Number-seat.Number) is 0 or >32767) return false;
            seat.Number=say.Number;
            string text=ChatText.Fit(say.Text);
            bool wide=say.Channel==ChatText.Global;
            double every=wide?WideEvery(now):ChatPace.CloseEvery;
            double wait=wide?seat.Wide.Wait(now,ChatPace.Wide,every):seat.Near.Wait(now,ChatPace.Close,every);
            receipt.Result=(uint)say.Channel>=ChatText.Channels || text.Length==0 ? ChatResult.Unfit :
                wide && !GlobalOn ? ChatResult.Off :
                wait>Slack ? ChatResult.Fast :
                wide && seat.Last==text && now-seat.LastAt<RepeatFor ? ChatResult.Repeat : ChatResult.Said;
            if(receipt.Result==ChatResult.Fast) receipt.Wait=(int)Math.Clamp(Math.Ceiling(wait),1,ChatWire.LongestWait);
            if(receipt.Result!=ChatResult.Said) return true;
            if(wide) { seat.Wide.Take(now,every); seat.Last=text; seat.LastAt=now; }
            else seat.Near.Take(now,every);

            var line=new ChatWire.Line { Channel=say.Channel,Speaker=speaker,Name=from.Name,Text=text };
            Kept keep=null;
            if(say.Channel is ChatText.Ship or ChatText.Party)
            {
                kept.Add(keep=new Kept { Line=line,Group=Group(say.Channel,from),At=now });
                keep.Done.Add(speaker);
                foreach(int peer in seat.Blocked) keep.Done.Add(peer);
                int same=0;
                for(int i=kept.Count-1;i>=0;i--)
                    if(kept[i].Line.Channel==say.Channel && kept[i].Group==keep.Group && ++same>Recall) kept.RemoveAt(i);
            }
            foreach(var p in people)
            {
                if(p.Peer==speaker || !Live(p,absent)) continue;
                double metres=say.Channel==ChatText.Nearby?apart(speaker,p.Peer):0;
                if(!Hears(say.Channel,from,p,metres) || seat.Blocked.Contains(p.Peer)) continue;
                keep?.Done.Add(p.Peer);
                // Nobody is told that somebody does not listen, so this counts them.
                receipt.Heard++;
                var ears=At(p.Peer);
                if((ears.Hidden>>say.Channel&1)!=0 || !ears.Reads(speaker)) continue;
                line.Metres=Together(from,p)?ChatWire.Aboard:(int)Math.Clamp(Math.Round(metres),0,ChatWire.Farthest);
                Give(p.Peer,line,now);
            }
            return true;
        }
    }
}
