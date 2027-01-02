using System;
using System.Collections.Generic;

namespace Heliopause
{
    // What one line may carry. It fills at the pace the line takes bytes, and
    // holds a quarter of a second, so a pause never turns into a flood.
    internal sealed class CrewBudget
    {
        // Bytes a second. The floor still carries a small party smoothly.
        internal const double Most=64000, Floor=12000, Hold=.25;
        double rate=Most, saved=Most, at=double.NaN;
        internal int Room => (int)Math.Max(0,saved);
        internal double Rate => rate;

        // Waiting is what the socket has not taken yet, share what the host can
        // spend on this one listener.
        internal void Tick(double now,int waiting,double share)
        {
            double dt=Math.Clamp(now-at,0,Hold);
            if(double.IsNaN(dt)) dt=0;
            at=now;
            if(waiting>rate*Hold) rate=Math.Max(Floor,rate*(1-2*dt));
            else rate=Math.Min(Most,rate*(1+.25*dt));
            double pace=Math.Min(rate,share);
            // The first round may be larger. It holds a whole new neighbourhood.
            saved=Math.Min(saved+pace*dt,Math.Max(saved,pace*Hold));
        }

        internal void Spend(int bytes) => saved-=bytes;
    }

    // The newest record of every fact with a reach, once for everybody. Each
    // link gets a fact when it comes near enough to matter, however long ago it
    // was written. So nobody misses one by arriving late or from far away, and
    // nobody pays for one they could not notice.
    internal sealed class CrewFacts
    {
        internal sealed class Entry
        {
            internal int Channel,Slot;
            // The record that this one amends. It always comes earlier in the list.
            internal Entry Whole;
            internal int WholeAt;
            internal byte[] Packet;
            internal uint Stamp;
            // Everybody hears of what stands apart from its owner. Whoever was
            // told before Back must also hear that it no longer does.
            internal bool Apart;
            internal uint Back;
            internal bool Included => Whole!=null && Stamp<Whole.Stamp;
        }
        internal sealed class Owner
        {
            internal uint Newest;
            internal bool Gone;
            internal readonly List<Entry> Entries=new();
        }

        internal sealed class Link
        {
            internal sealed class Given
            {
                internal Owner Owner;
                internal double Due;
                internal int Rank;
                internal bool Pending;
                // Everything up to here has been sent, and what beyond it.
                internal uint All;
                internal uint[] Stamp;
            }
            internal readonly Dictionary<int,Given> Pilots=new();
            internal readonly List<(Given given,CrewSnapshots.Interest who)> Beside=new();
            internal readonly List<byte[]> Packets=new();
            internal readonly List<int> Arrivals=new();
            internal int Version=-1;
            internal uint Seen;

            // As in CrewSnapshots, one bit per rank keeps the nearest first.
            // Each pending owner is either ready or asleep until its own deadline.
            internal uint[] Ready=Array.Empty<uint>();
            readonly List<Given> sleeping=new();
            double next;

            internal void Reset(int count)
            {
                sleeping.Clear();
                next=double.PositiveInfinity;
                int words=(count+31)/32;
                if(Ready.Length<words) Ready=new uint[words];
                else Array.Clear(Ready,0,Ready.Length);
            }

            internal void Schedule(Given given,double now)
            {
                given.Pending=true;
                if(given.Due<=now) Ready[given.Rank>>5]|=1u<<(given.Rank&31);
                else
                {
                    next=Math.Min(next,given.Due);
                    sleeping.Add(given);
                }
            }

            internal void Wake(double now)
            {
                if(now<next) return;
                next=double.PositiveInfinity;
                for(int i=sleeping.Count-1;i>=0;i--)
                {
                    var given=sleeping[i];
                    if(given.Due>now) { next=Math.Min(next,given.Due); continue; }
                    Ready[given.Rank>>5]|=1u<<(given.Rank&31);
                    sleeping[i]=sleeping[sleeping.Count-1];
                    sleeping.RemoveAt(sleeping.Count-1);
                }
            }
        }

        readonly float[] reach;
        readonly Dictionary<int,Owner> owners=new();
        // Frozen during dispatch. A link that missed a publication catches
        // up from its own list, even if its interest ranks have not changed.
        readonly HashSet<int> changed=new();
        uint stamp,published;

        internal void Published()
        {
            published=stamp;
            changed.Clear();
        }

        // Metres by channel. Zero is a channel that is not kept here.
        internal CrewFacts(float[] reach) => this.reach=reach;

        internal void Keep(int channel,int slot,int pilot,byte[] packet,bool apart=false)
        {
            var owner=Of(pilot);
            var entry=owner.Entries[At(owner,channel,slot)];
            entry.Packet=packet;
            changed.Add(pilot);
            owner.Newest=entry.Stamp=++stamp;
            if(entry.Apart && !apart) entry.Back=stamp;
            entry.Apart=apart;
        }

        static int At(Owner owner,int channel,int slot)
        {
            int i=owner.Entries.FindIndex(e=>e.Channel==channel && e.Slot==slot);
            if(i>=0) return i;
            int whole=slot<0 ? At(owner,channel,~slot) : -1;
            owner.Entries.Add(new Entry { Channel=channel,Slot=slot,WholeAt=whole,Whole=whole<0?null:owner.Entries[whole] });
            return owner.Entries.Count-1;
        }

        internal void All(int pilot,Action<byte[]> send)
        {
            if(!owners.TryGetValue(pilot,out var owner)) return;
            foreach(var entry in owner.Entries) if(entry.Packet!=null && !entry.Included) send(entry.Packet);
        }

        internal void Forget(int pilot) { if(owners.Remove(pilot,out var owner)) owner.Gone=true; }

        Owner Of(int pilot)
        {
            if(!owners.TryGetValue(pilot,out var owner)) owners.Add(pilot,owner=new Owner());
            return owner;
        }

        // Even pilots without facts need a stable owner before workers look them up.
        internal void Prepare(int pilot) => Of(pilot);

        // Runs on workers, so it only looks up owners and never makes one.
        void Include(Link link,CrewSnapshots.Interest who,double now)
        {
            if(!link.Pilots.TryGetValue(who.Pilot,out var given) || given.Owner.Gone)
            {
                if(!owners.TryGetValue(who.Pilot,out var current)) return; // departed since the list was made
                link.Pilots[who.Pilot]=given=new() { Owner=current };
            }
            given.Rank=link.Beside.Count;
            if(given.Rank>=link.Ready.Length*32) Array.Resize(ref link.Ready,1+(given.Rank>>5));
            given.Pending=false;
            if(given.Owner.Newest!=given.All) link.Schedule(given,now);
            link.Beside.Add((given,who));
        }

        // Pick what is news to this link, nearest pilot first, while there is
        // room. Farther pilots are looked at less often.
        internal void Pick(Link link,CrewInterest.List near,double now,int room,List<CrewSnapshots.Interest> everybody)
        {
            var beside=link.Beside;
            if(link.Version!=near.Version)
            {
                link.Version=near.Version;
                beside.Clear();
                near.Gather(everybody);
                link.Reset(everybody.Count);
                foreach(var who in everybody) Include(link,who,now);
            }
            else
            {
                foreach(int peer in link.Arrivals)
                {
                    if(link.Pilots.TryGetValue(peer,out var known) && !known.Owner.Gone) continue;
                    if(near.Distant(peer,out var who)) Include(link,who,now);
                }
                link.Wake(now);
                if(link.Seen!=published)
                {
                    foreach(var pair in beside)
                    {
                        var g=pair.given;
                        if(!g.Pending && g.Owner.Newest!=g.All) link.Schedule(g,now);
                    }
                }
                // Pilots remembers past ranks too. Only wake a pilot still
                // present at this rank in the current interest list.
                else foreach(int pilot in changed)
                {
                    if(link.Pilots.TryGetValue(pilot,out var g) && !g.Pending && !g.Owner.Gone &&
                        g.Rank<beside.Count && beside[g.Rank].given==g)
                        link.Schedule(g,now);
                }
            }
            link.Arrivals.Clear();
            link.Seen=stamp;
            for(int word=0;word*32<beside.Count;word++)
            for(uint bits=link.Ready[word];bits!=0;bits&=bits-1)
            {
#if UNITY_5_3_OR_NEWER
                int n=word*32+Unity.Mathematics.math.tzcnt(bits);
#else
                int n=word*32+System.Numerics.BitOperations.TrailingZeroCount(bits);
#endif
                var (given,who)=beside[n];
                var owner=given.Owner;
                // Whoever has left is on the list until the next one, but no
                // longer in the roster, and a guest hangs up on a stranger.
                if(owner.Gone) { link.Ready[word]&=~(1u<<(n&31)); continue; }
                float metres=who.Metres;
                Array.Resize(ref given.Stamp,owner.Entries.Count);
                bool all=true;
                for(int i=0;i<owner.Entries.Count;i++)
                {
                    var entry=owner.Entries[i];
                    // An amendment may already be in the newer whole.
                    if(entry.Packet==null || given.Stamp[i]==entry.Stamp || entry.Included) continue;
                    bool heard=entry.Apart || given.Stamp[i]!=0 && given.Stamp[i]<entry.Back;
                    if(metres>reach[entry.Channel] && !heard || entry.Whole!=null && (entry.Whole.Packet==null || given.Stamp[entry.WholeAt]!=entry.Whole.Stamp)) { all=false; continue; }
                    if(room<=0) return;
                    link.Packets.Add(entry.Packet);
                    room-=entry.Packet.Length+4; // same prefix as CrewHost.Transmit
                    given.Stamp[i]=entry.Stamp;
                }
                // A full line returns above with this and later bits intact.
                link.Ready[word]&=~(1u<<(n&31));
                given.Due=now+who.Every-.02;
                if(all) { given.All=owner.Newest; given.Pending=false; }
                else link.Schedule(given,now);
            }
        }
    }
}
