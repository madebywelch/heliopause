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
                // Everything up to here has been sent, and what beyond it.
                internal uint All;
                internal uint[] Stamp;
            }
            internal readonly Dictionary<int,Given> Pilots=new();
            internal readonly List<(Given given,CrewSnapshots.Interest who)> Beside=new();
            internal readonly List<byte[]> Packets=new();
            internal readonly List<int> Arrivals=new();
            internal int Version=-1;
        }

        readonly float[] reach;
        readonly Dictionary<int,Owner> owners=new();
        uint stamp;

        // Metres by channel. Zero is a channel that is not kept here.
        internal CrewFacts(float[] reach) => this.reach=reach;

        internal void Keep(int channel,int slot,int pilot,byte[] packet,bool apart=false)
        {
            var owner=Of(pilot);
            var entry=owner.Entries[At(owner,channel,slot)];
            entry.Packet=packet;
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
        void Include(Link link,CrewSnapshots.Interest who)
        {
            if(!link.Pilots.TryGetValue(who.Pilot,out var given) || given.Owner.Gone)
            {
                if(!owners.TryGetValue(who.Pilot,out var current)) return; // departed since the list was made
                link.Pilots[who.Pilot]=given=new() { Owner=current };
            }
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
                foreach(var who in everybody) Include(link,who);
            }
            else
            {
                // Places and records apart from their owner reach even distant
                // listeners before their next scheduled proximity sort.
                foreach(int peer in link.Arrivals)
                {
                    if(link.Pilots.TryGetValue(peer,out var known) && !known.Owner.Gone) continue;
                    if(near.Distant(peer,out var who)) Include(link,who);
                }
            }
            link.Arrivals.Clear();
            for(int n=0;n<beside.Count;n++)
            {
                var (given,who)=beside[n];
                var owner=given.Owner;
                // Whoever has left is on the list until the next one, but no
                // longer in the roster, and a guest hangs up on a stranger.
                if(owner.Gone || owner.Newest==given.All || now<given.Due) continue;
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
                if(all) given.All=owner.Newest;
                given.Due=now+who.Every-.02;
            }
        }
    }
}
