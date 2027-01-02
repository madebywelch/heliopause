using System;
using System.Collections.Generic;
using System.Threading;

namespace Heliopause
{
    // Latest state only. The sender keeps the newest encoding of every part of
    // every pilot, once for everybody. Each link remembers what it has been
    // given and gets what is newer, nearest first and within its budget.
    // Joining, stalling and resuming are therefore one case: nothing given yet.
    //
    // About once a second a moving pilot has a key, a whole pose that every
    // close listener gets. The samples in between are small changes from it.
    // See CrewChange.
    internal sealed class CrewSnapshots
    {
        // A snapshot in flight per 66 ms allows for half a second of round
        // trip. Beyond that the peer is stalled and gets one current picture
        // when it comes back, not a queue of old ones.
        internal const int Window=8, Budget=16384;
        // Bump when the packet around the parts changes.
        internal const int Layout=2;
        // Fifteen a second is a send. Allow for one that comes a little early.
        const double Grain=1d/(1<<20), Oldest=60, Early=.02;
        // A pose that has not changed for this long is sent exactly.
        const double Settled=.2;
        const int Hull=(int)CrewFrame.Part.Hull, Body=(int)CrewFrame.Part.Body, All=(1<<CrewFrame.Parts)-1;
        const int Slow=1<<(int)CrewFrame.Part.Drive, Moves=1<<Hull|1<<Body, Inside=1<<(int)CrewFrame.Part.Passage|1<<(int)CrewFrame.Part.Cabin;

        // A whole pose as the peers have it, and the way on from it. A size of
        // zero means the newest pose is the key itself.
        internal sealed class Lead
        {
            internal uint Key,Stamp;
            internal double Epoch,Since;
            internal CrewFrame Frame;
            internal readonly byte[] Bits=new byte[64],Change=new byte[64];
            internal int Size,ChangeSize;
        }

        internal sealed class Source
        {
            internal readonly int Pilot;
            internal readonly byte[][] Bits=new byte[CrewFrame.Parts][],Next=new byte[CrewFrame.Parts][];
            internal readonly int[] Size=new int[CrewFrame.Parts],NextSize=new int[CrewFrame.Parts];
            internal readonly uint[] Stamp=new uint[CrewFrame.Parts];
            internal readonly double[] Changed=new double[CrewFrame.Parts];
            internal readonly Lead[] Leads={ new(),new() };
            internal double Epoch;
            internal bool Passage,Gone;
            // Records as they leave, by what is in them. Everybody who needs
            // the same news in the same round gets the same bytes. Whoever
            // needs one first makes it, under the lock of this source. Those
            // below Made are finished and only read until the next round.
            internal volatile (int what,byte[] bytes,int size)[] Records=Array.Empty<(int,byte[],int)>();
            internal volatile int Made;
            internal Source(int pilot)
            {
                Pilot=pilot;
                for(int i=0;i<CrewFrame.Parts;i++) { Bits[i]=new byte[64]; Next[i]=new byte[64]; }
            }

            // Twice the stamp, and one more once it is to be exact.
            internal ulong Wanted(int part,double now) => 2ul*Stamp[part]+(now-Changed[part]>=Settled?1u:0u);
        }

        // What one link has been given about one pilot.
        internal sealed class Track
        {
            internal readonly Source Source;
            internal readonly ulong[] Known=new ulong[CrewFrame.Parts];
            internal readonly uint[] Keys=new uint[2];
            internal double Told=double.NegativeInfinity, Slow=double.NegativeInfinity;
            internal bool Fresh=true;
            internal Track(Source source) => Source=source;
        }

        // Who a link listens to and how often, in seconds between samples.
        internal struct Interest
        {
            internal int Pilot;
            internal float Every,Metres;
            internal bool Aboard;
        }

        // Whose next sample is due. One bit per rank keeps the packet order,
        // including ties when the budget runs out. Pilots sent together at the
        // same interval can wake together.
        internal sealed class Turns
        {
            internal uint[] Ready=Array.Empty<uint>();
            readonly List<(int word,uint mask,double told,float every)> sleeping=new();

            internal void Reset(int count)
            {
                sleeping.Clear();
                int words=(count+31)/32;
                if(Ready.Length<words) Ready=new uint[words];
                else Array.Clear(Ready,0,words);
            }

            internal void Schedule(int rank,double told,float every,double now)
            {
                int word=rank>>5;
                uint bit=1u<<(rank&31);
                if(Eligible(told,every,now)) { Ready[word]|=bit; return; }
                Ready[word]&=~bit;
                int last=sleeping.Count-1;
                if(last>=0)
                {
                    var previous=sleeping[last];
                    if(previous.word==word && previous.told==told && previous.every==every)
                    {
                        previous.mask|=bit;
                        sleeping[last]=previous;
                        return;
                    }
                }
                sleeping.Add((word,bit,told,every));
            }

            internal void Wake(double now)
            {
                for(int i=sleeping.Count-1;i>=0;i--)
                {
                    var group=sleeping[i];
                    if(!Eligible(group.told,group.every,now)) continue;
                    Ready[group.word]|=group.mask;
                    int last=sleeping.Count-1;
                    sleeping[i]=sleeping[last];
                    sleeping.RemoveAt(last);
                }
            }

            internal void Drop(int rank) => Ready[rank>>5]&=~(1u<<(rank&31));

            internal static bool Eligible(double told,float every,double now) => now-told>=every-Early;
        }

        internal sealed class Link
        {
            internal sealed class Flight
            {
                internal ushort Number;
                internal readonly List<(Track track,int part,ulong version,uint key)> Carried=new();
            }

            internal readonly Dictionary<int,Track> Tracks=new();
            // The same tracks in the order of the last list, made anew with it.
            internal readonly List<(Track track,Interest who)> Beside=new();
            internal readonly Turns Close=new(),Far=new();
            internal int Version=-1;

            // Everybody in the order of the survey. Those on the list have an
            // interval below zero here. The rest stay as they are from one list
            // to the next, and Around names the few that may not.
            internal struct Row { internal Track Track; internal float Every; }
            internal Row[] Rows=Array.Empty<Row>();
            internal int Others,Listed,Layout=-1,Number,World,Lineup;
            internal readonly List<int> Around=new();
            // Somebody has not said where they are yet.
            internal bool Missing;

            // The rank behind the list. Only the first eight of all matter
            // exactly, after them the order is enough.
            internal int Rank(int row)
            {
                int n=Beside.Count+row;
                if(n-Listed<8) for(int i=0;i<row;i++) if(Rows[i].Every<0) n--;
                return n;
            }

            internal readonly Dictionary<int,Keep[]> Keys=new();
            internal readonly Flight[] Ring=new Flight[Window];
            internal int First,Count;
            internal ushort Next,Heard;
            internal bool Hearing,Owes;
            internal double Sent=double.NegativeInfinity;
            // What is sent arrives, in order, or the link ends. Then nothing is
            // repeated while its acknowledgement is under way.
            internal bool Ordered;
            internal bool Stalled => Count>=Window;
            internal Link(bool ordered=false)
            {
                Ordered=ordered;
                for(int i=0;i<Window;i++) Ring[i]=new();
            }

            static void Give(Track track,int part,ulong version,uint key)
            {
                track.Known[part]=Math.Max(track.Known[part],version);
                if(key!=0) track.Keys[part==Hull?0:1]=key;
            }

            internal void Carry(Flight flight,Track track,int part,ulong version,uint key)
            {
                if(Ordered) Give(track,part,version,key);
                else flight.Carried.Add((track,part,version,key));
            }

            // Each flight remembers what it carried, so an acknowledgement
            // never covers a part that was left out of that packet.
            internal void Acknowledge(ushort number)
            {
                for(int i=0;i<Count;i++)
                {
                    var flight=Ring[(First+i)%Window];
                    if(flight.Number!=number) continue;
                    foreach(var (track,part,version,key) in flight.Carried) Give(track,part,version,key);
                    First=(First+i+1)%Window;
                    Count-=i+1;
                    return;
                }
                // Alive, but answering something older than the whole window. All
                // of it was lost or is about to be repeated. Start again.
                if(Stalled) Count=0;
            }
        }

        // A key on the receiving side.
        internal struct Keep
        {
            internal bool Live;
            internal byte Id;
            internal double Epoch;
            internal CrewFrame Frame;
        }

        // One pilot's news, applied to a copy until the packet proves whole.
        internal struct Update
        {
            internal CrewPilot Pilot;
            internal int Id,Parts;
            internal CrewFrame Frame;
            internal Keep Hull,Body;
        }

        readonly Dictionary<int,Source> sources=new();
        readonly List<Source> order=new();
        readonly CrewWire scratch=CrewWire.Writer(256),input=new();
        uint stamp,keys;
        // Changes when a pilot is first heard or forgotten.
        int lineup;
        // Frames this machine could not express. Nothing is sent for them.
        internal int Unfit { get; private set; }

        internal void Observe(int pilot,in CrewFrame frame) => Observe(pilot,frame,frame.Epoch);
        internal void Observe(int pilot,in CrewFrame frame,double now)
        {
            if(!sources.TryGetValue(pilot,out var source))
            {
                sources.Add(pilot,source=new Source(pilot));
                order.Add(source);
                lineup++;
            }
            var copy=frame;
            int changed=0;
            for(int i=0;i<CrewFrame.Parts;i++)
            {
                CrewFrame.Walk((CrewFrame.Part)i,scratch.Write(),ref copy);
                if(!scratch.Ok) { Unfit++; return; }
                var bits=scratch.Written;
                bits.CopyTo(source.Next[i]);
                source.NextSize[i]=bits.Length;
                if(!bits.SequenceEqual(source.Bits[i].AsSpan(0,source.Size[i]))) changed|=1<<i;
            }
            if(changed!=0)
            {
                // Rounding can carry a pair of values across a rule that spans
                // them. Judge what the peer will read, or it would hang up.
                var received=new CrewFrame { Epoch=Math.Max(0,frame.Epoch) };
                for(int i=0;i<CrewFrame.Parts;i++)
                    CrewFrame.Walk((CrewFrame.Part)i,input.Read(source.Next[i],source.NextSize[i],0),ref received);
                if(!CrewFrame.Valid(received)) { Unfit++; return; }
                stamp++;
                for(int i=0;i<CrewFrame.Parts;i++)
                {
                    if((changed&(1<<i))==0) continue;
                    (source.Bits[i],source.Next[i])=(source.Next[i],source.Bits[i]);
                    source.Size[i]=source.NextSize[i];
                    source.Stamp[i]=stamp;
                    source.Changed[i]=now;
                }
                source.Passage=received.InTransfer;
                recordsAt=double.NaN;
                for(int n=0;n<2;n++) if((changed&1<<Part(n))!=0) Follow(source,source.Leads[n],Part(n),received,frame);
            }
            if(source.Epoch!=frame.Epoch) recordsAt=double.NaN;
            source.Epoch=frame.Epoch;
        }

        static int Part(int lead) => lead==0 ? Hull : Body;

        // Say the new pose as a change from the key, or make it the key.
        void Follow(Source source,Lead lead,int index,in CrewFrame received,in CrewFrame exact)
        {
            var part=(CrewFrame.Part)index;
            lead.Since=Math.Round((exact.Epoch-lead.Epoch)/CrewChange.Tick)*CrewChange.Tick;
            if(lead.Key!=0 && lead.Since>=0 && lead.Since<CrewChange.Life && CrewChange.Suits(lead.Frame,received,part))
            {
                var goal=exact;
                CrewChange.Walk(part,scratch.Write(),lead.Frame,ref goal,lead.Since);
                if(scratch.Ok)
                {
                    scratch.Written.CopyTo(lead.Change);
                    lead.ChangeSize=scratch.Written.Length;
                    // What a peer makes of it must stand up to its own rules.
                    var seen=received;
                    CrewChange.Walk(part,input.Read(lead.Change,lead.ChangeSize,0),lead.Frame,ref seen,lead.Since);
                    if(input.Finished && CrewFrame.Fits(part,seen)) return;
                }
            }
            if(++keys==0) keys=1;
            lead.Key=keys;
            lead.Epoch=exact.Epoch;
            lead.Frame=received;
            lead.Stamp=source.Stamp[index];
            source.Bits[index].CopyTo(lead.Bits,0);
            lead.Size=source.Size[index];
            lead.ChangeSize=0;
        }

        internal void Forget(int pilot)
        {
            if(!sources.Remove(pilot,out var gone)) return;
            gone.Gone=true;
            lineup++;
            order.Remove(gone);
        }

        // One record that could be sent now.
        internal struct Due
        {
            internal Track Track;
            // Parts sent whole, whole as the key, and as a change from it.
            internal int Whole,Keyed,Changes,Size,Rank;
            // Its place in which of the link's turns, and how long it then rests.
            internal Turns Turns;
            internal float Every;
        }

        // What it takes to write one packet. Every thread that writes has its own.
        internal sealed class Writer
        {
            internal readonly CrewWire Scratch=CrewWire.Writer(256),Output=CrewWire.Writer(Budget+512);
            internal readonly List<Interest> Everybody=new();
            Due[] due=new Due[16];
            float[] turn=new float[16];
            internal (Due[] due,float[] turn) Room(int count)
            {
                if(due.Length<count) { Array.Resize(ref due,2*count); Array.Resize(ref turn,2*count); }
                return (due,turn);
            }
        }
        readonly Writer own=new();
        double recordsAt=double.NaN;

        // The records of the last round are void. After this and until the next
        // Observe, Forget or Read, several threads may write, each for links of
        // its own.
        internal void Ready(double now)
        {
            if(recordsAt==now) return;
            recordsAt=now;
            foreach(var source in order) source.Made=0;
        }

        // Which parts of a pilot this link should get now, and in what form.
        static bool Pick(Track track,in Interest who,double now,out Due d)
        {
            d=default;
            var s=track.Source;
            bool quick=who.Every<.5f;
            int stale=0;
            for(int i=0;i<CrewFrame.Parts;i++) if(s.Wanted(i,now)>track.Known[i]) stale|=1<<i;
            if(stale==0) return false;
            if(!track.Fresh && !who.Aboard)
            {
                // Air, water and power are for people inside. The drive only
                // glows, and doors can wait a moment farther off.
                stale&=~(Inside|(now-track.Slow<Math.Clamp(2*who.Every,.2,5)-Early?Slow:0));
                if(s.Passage && (stale&1<<Hull)!=0) stale|=1<<(int)CrewFrame.Part.Passage;
                if(stale==0) return false;
            }
            d.Track=track;
            d.Whole=stale&~Moves;
            for(int n=0;n<2;n++)
            {
                int part=Part(n),bit=1<<part;
                if((stale&bit)==0) continue;
                var lead=s.Leads[n];
                // Rarely heard pilots only ever get whole poses. A close
                // listener without the key gets it, and the way on from it.
                if(!quick || lead.ChangeSize!=0 && (s.Wanted(part,now)&1)!=0) { d.Whole|=bit; continue; }
                if(lead.ChangeSize!=0) { d.Changes|=bit; d.Size+=lead.ChangeSize+3; }
                if(lead.ChangeSize==0 || track.Keys[n]!=lead.Key) { d.Keyed|=bit; d.Size+=lead.Size+4; }
            }
            d.Size+=(d.Whole|d.Keyed)!=0?7:3;
            for(int i=0;i<CrewFrame.Parts;i++) if((d.Whole&1<<i)!=0) d.Size+=s.Size[i];
            return true;
        }

        // Empty when there is nothing the peer needs. The span is valid until
        // the next call. Room is what this link may be sent now. Interest names
        // whom it listens to, nearest first, or everybody at full rate.
        internal ReadOnlySpan<byte> Write(Link link,double now,byte tag,int except=-1,CrewInterest.List near=null,int room=Budget)
        {
            Ready(now);
            return Write(own,link,now,tag,except,near,room);
        }

        // Writes the link, the writer and records nobody has made yet. Call
        // Ready before.
        internal ReadOnlySpan<byte> Write(Writer writer,Link link,double now,byte tag,int except,CrewInterest.List near,int room)
        {
            // Datagrams can lose a whole window. One packet a second still
            // goes out, and either gets through or shows the link is dead.
            bool probe=link.Stalled;
            if(probe && now-link.Sent<1) return default;
            link.Far.Wake(now);
            if(near==null || near.Version!=link.Version || link.Missing && link.Lineup!=lineup) Renew(writer,link,now,except,near);
            else link.Close.Wake(now);
            var beside=link.Beside;
            var (due,turn)=writer.Room(beside.Count+link.Others);
            int count=0,total=0;
            for(int part=0;part<2;part++)
            {
                bool far=part==1;
                var turns=far ? link.Far : link.Close;
                int words=((far ? link.Others : beside.Count)+31)/32;
                for(int word=0;word<words;word++)
                for(uint bits=turns.Ready[word];bits!=0;bits&=bits-1)
                {
#if UNITY_5_3_OR_NEWER
                    int n=word*32+Unity.Mathematics.math.tzcnt(bits);
#else
                    int n=word*32+System.Numerics.BitOperations.TrailingZeroCount(bits);
#endif
                    Track track;
                    Interest who=default;
                    if(far)
                    {
                        ref var row=ref link.Rows[n];
                        track=row.Track;
                        who.Every=row.Every;
                        // Woken by what was noted before the interval changed.
                        // What holds now is noted as well.
                        if(row.Every<0 || track==null || !Turns.Eligible(track.Told,row.Every,now)) { turns.Drop(n); continue; }
                    }
                    else (track,who)=beside[n];
                    if(track==null || track.Source.Gone) continue;
                    if(!Pick(track,who,now,out due[count])) continue;
                    due[count].Rank=n;
                    due[count].Turns=turns;
                    due[count].Every=who.Every;
                    if(far) n=link.Rank(n);
                    // The eight closest, then anyone new, then whoever has waited
                    // longest for their share.
                    turn[count]=n<8 ? n : track.Fresh ? 10+n*1e-4f : 1000-(float)Math.Min(900,(now-track.Told)/Math.Max(.066,who.Every));
                    total+=due[count++].Size;
                }
            }
            room=Math.Min(room,Budget);
            if(total>room) Array.Sort(turn,due,0,count);
            var w=writer.Output.Write();
            w.Bits(tag,8);
            bool acks=link.Hearing;
            w.Flag(ref acks);
            if(acks) w.Bits(link.Heard,16);
            bool more=count!=0;
            Link.Flight flight=null;
            for(int n=0;n<count;n++)
            {
                ref var d=ref due[n];
                if(flight!=null && w.Bytes+d.Size>room) continue;
                if(flight==null)
                {
                    if(probe) { link.First=(link.First+1)%Window; link.Count--; }
                    flight=link.Ring[(link.First+link.Count)%Window];
                    flight.Carried.Clear();
                    flight.Number=link.Next;
                    w.Flag(ref more);
                    w.Bits(link.Next,16);
                    w.Step(ref now,0,1e10,Grain);
                }
                Put(w,writer.Scratch,link,flight,d,now);
            }
            bool end=false;
            w.Flag(ref end);
            if(flight==null && !link.Owes) return default;
            if(!w.Ok) throw new InvalidOperationException("A crew snapshot outgrew its buffer.");
            link.Owes=false;
            if(flight!=null)
            {
                link.Count++;
                link.Next++;
                link.Sent=now;
            }
            return w.Written;
        }

        // A new list. Those on it are ranked anew. Of the others only those are
        // touched who came, went, changed planets or may fly into sight, unless
        // the crew itself has changed or the listener is on another planet.
        void Renew(Writer writer,Link link,double now,int except,CrewInterest.List near)
        {
            var listed=near?.Pilots;
            if(near==null)
            {
                listed=writer.Everybody;
                listed.Clear();
                foreach(var source in order) if(source.Pilot!=except) listed.Add(new() { Pilot=source.Pilot,Aboard=true });
            }
            var beside=link.Beside;
            beside.Clear();
            link.Close.Reset(listed.Count);
            bool same=near?.Current==true && near.Layout==link.Layout && near.World==link.World && link.Lineup==lineup;
            if(!same) link.Missing=false;
            foreach(var who in listed)
            {
                var track=Follow(link,who.Pilot);
                if(track!=null) link.Close.Schedule(beside.Count,track.Told,who.Every,now);
                beside.Add((track,who));
            }
            if(same)
            {
                near.Moved(link.Number,link.Around);
                foreach(int i in near.Here) Place(link,i,-1,near,now);
                foreach(int i in link.Around) Place(link,i,near.Distant(i),near,now);
                foreach(int i in near.Coming) Place(link,i,near.Distant(i),near,now);
            }
            else
            {
                link.Others=near?.Others ?? 0;
                link.Listed=0;
                if(link.Rows.Length<link.Others) link.Rows=new Link.Row[2*link.Others];
                else Array.Clear(link.Rows,0,link.Rows.Length);
                link.Far.Reset(link.Others);
                for(int i=0;i<link.Others;i++) Place(link,i,near.Distant(i),near,now);
                // The places on an older list say nothing about this survey, so
                // start over next time.
                link.Layout=near?.Current==true ? near.Layout : -1;
                link.World=near?.World ?? -2;
                link.Lineup=lineup;
            }
            link.Number=near?.Number ?? 0;
            link.Around.Clear();
            if(near!=null) { link.Around.AddRange(near.Here); link.Around.AddRange(near.Coming); }
            link.Version=near?.Version ?? -1;
        }

        // What this link has been given about a pilot, or nothing if they have
        // not said where they are yet.
        Track Follow(Link link,int pilot)
        {
            if(!sources.TryGetValue(pilot,out var source)) { link.Missing=true; return null; }
            if(!link.Tracks.TryGetValue(pilot,out var track) || track.Source!=source) link.Tracks[pilot]=track=new Track(source);
            return track;
        }

        void Place(Link link,int i,float every,CrewInterest.List near,double now)
        {
            ref var row=ref link.Rows[i];
            if(row.Every==every) return;
            if(row.Every<0) link.Listed--;
            row.Every=every;
            if(every<0) { link.Listed++; link.Far.Drop(i); return; }
            row.Track??=Follow(link,near.Peer(i));
            if(row.Track!=null) link.Far.Schedule(i,row.Track.Told,every,now);
        }

        static void Put(CrewWire w,CrewWire scratch,Link link,Link.Flight flight,in Due d,double now)
        {
            var track=d.Track;
            var s=track.Source;
            // Read Made once. Another thread may add a record after the search,
            // and that one is somebody else's news.
            int what=d.Whole|d.Keyed<<8|d.Changes<<16,found=0,made=s.Made;
            while(found<made && s.Records[found].what!=what) found++;
            if(found==made) Make(scratch,s,d,now,what,ref found);
            w.Block(s.Records[found].bytes,s.Records[found].size);
            for(int i=0;i<CrewFrame.Parts;i++)
            {
                int bit=1<<i;
                if((d.Whole&bit)!=0) link.Carry(flight,track,i,2ul*s.Stamp[i]+1,0);
                if(((d.Keyed|d.Changes)&bit)==0) continue;
                var lead=s.Leads[i==Hull?0:1];
                if((d.Keyed&bit)!=0) link.Carry(flight,track,i,2ul*lead.Stamp+1,lead.Key);
                if((d.Changes&bit)!=0) link.Carry(flight,track,i,2ul*s.Stamp[i],0);
            }
            if((d.Whole&Slow)!=0) track.Slow=now;
            track.Told=now;
            track.Fresh=false;
            // Only a record that fitted starts a new interval. A missing ACK
            // leaves Known behind, so the next wake will retry it.
            d.Turns.Schedule(d.Rank,now,d.Every,now);
        }

        static void Make(CrewWire scratch,Source s,in Due d,double now,int what,ref int found)
        {
            lock(s)
            {
                // Another thread may have been first.
                while(found<s.Made && s.Records[found].what!=what) found++;
                if(found<s.Made) return;
                Encode(scratch.Write(),s,d,now);
                if(!scratch.Ok) throw new InvalidOperationException("A crew record outgrew its buffer.");
                if(found==s.Records.Length)
                {
                    // The others go on reading the old array. Its records stay.
                    var more=new (int what,byte[] bytes,int size)[Math.Max(4,2*found)];
                    s.Records.CopyTo(more,0);
                    for(int i=found;i<more.Length;i++) more[i].bytes=new byte[256];
                    s.Records=more;
                }
                ref var record=ref s.Records[found];
                scratch.Written.CopyTo(record.bytes);
                record.size=scratch.Written.Length;
                record.what=what;
                // Only now can the others see it.
                s.Made++;
            }
        }

        static void Encode(CrewWire w,Source s,in Due d,double now)
        {
            bool another=true,only=(d.Whole|d.Keyed)==0;
            w.Flag(ref another);
            w.Bits((ulong)s.Pilot,16);
            w.Flag(ref only);
            if(!only)
            {
                w.Bits((ulong)(d.Whole|d.Keyed),CrewFrame.Parts);
                double age=Math.Clamp(now-s.Epoch,-Oldest,Oldest);
                w.Step(ref age,-Oldest,Oldest,Grain);
            }
            for(int n=0;n<2;n++)
            {
                bool changes=(d.Changes&1<<Part(n))!=0,keyed=(d.Keyed&1<<Part(n))!=0;
                w.Flag(ref changes);
                if(!only) w.Flag(ref keyed);
            }
            for(int i=0;i<CrewFrame.Parts;i++)
            {
                int bit=1<<i;
                if((d.Whole&bit)!=0) w.Block(s.Bits[i],s.Size[i]);
                if(((d.Keyed|d.Changes)&bit)==0) continue;
                var lead=s.Leads[i==Hull?0:1];
                w.Bits(lead.Key,4);
                if((d.Keyed&bit)!=0)
                {
                    double age=Math.Clamp(now-lead.Epoch,-Oldest,Oldest);
                    w.Step(ref age,-Oldest,Oldest,Grain);
                    w.Block(lead.Bits,lead.Size);
                }
                if((d.Changes&bit)==0) continue;
                double since=lead.Since;
                w.Step(ref since,0,CrewChange.Longest,CrewChange.Tick);
                w.Block(lead.Change,lead.ChangeSize);
            }
            w.Align();
        }

        // Stands in for a pose this machine does not have, only to read past it.
        static readonly CrewFrame Blank=new()
        {
            Warp=1,Rotation=UnityEngine.Quaternion.identity,Facing=UnityEngine.Quaternion.identity,Heading=UnityEngine.Quaternion.identity
        };

        internal enum Result { Applied, Ignored, Malformed }

        // Pilots come from the roster, which always travels ahead. A packet with
        // a record for anyone else is left unacknowledged and will be sent
        // again. On an ordered link that never happens to a pilot in the roster,
        // so there only the record itself is passed over.
        internal Result Read(Link link,byte[] packet,Func<int,CrewPilot> find,List<Update> news)
        {
            news.Clear();
            var w=input.Read(packet,1);
            bool acks=false,more=false,unknown=false;
            w.Flag(ref acks);
            if(acks) link.Acknowledge((ushort)w.Bits(0,16));
            w.Flag(ref more);
            if(!more) return w.Finished ? Result.Applied : Result.Malformed;
            ushort number=(ushort)w.Bits(0,16);
            double now=0;
            w.Step(ref now,0,1e10,Grain);
            for(;;)
            {
                w.Flag(ref more);
                if(!more || !w.Ok) break;
                bool only=false;
                double age=0;
                int id=(int)w.Bits(0,16),mask=0,changes=0,keyed=0;
                w.Flag(ref only);
                if(!only)
                {
                    mask=(int)w.Bits(0,CrewFrame.Parts);
                    w.Step(ref age,-Oldest,Oldest,Grain);
                }
                for(int n=0;n<2;n++)
                {
                    if(w.Bits(0,1)!=0) changes|=1<<Part(n);
                    if(!only && w.Bits(0,1)!=0) keyed|=1<<Part(n);
                }
                if(!w.Ok || (mask|changes)==0 || (keyed&~mask)!=0) return Result.Malformed;
                var pilot=find(id);
                if(pilot!=null) foreach(var other in news) if(other.Pilot==pilot) return Result.Malformed;
                var update=new Update { Pilot=pilot,Id=id,Parts=mask|changes };
                // The first record of a pilot has to be complete. Part of one
                // is a packet from before they left and came back.
                bool strange=pilot==null || !pilot.Heard && mask!=All;
                update.Frame=pilot!=null ? pilot.Frame : Blank;
                double epoch=only ? 0 : Math.Max(0,now-age);
                link.Keys.TryGetValue(id,out var keeps);
                for(int i=0;i<CrewFrame.Parts;i++)
                {
                    int bit=1<<i;
                    bool own=(keyed&bit)!=0,change=(changes&bit)!=0;
                    if(((mask|changes)&bit)==0) continue;
                    byte key=own || change ? (byte)w.Bits(0,4) : (byte)0;
                    if(own) w.Step(ref age,-Oldest,Oldest,Grain);
                    if((mask&bit)!=0)
                    {
                        w.Align();
                        CrewFrame.Walk((CrewFrame.Part)i,w,ref update.Frame);
                        w.Align();
                    }
                    var keep=own ? new Keep { Live=true,Id=key,Epoch=Math.Max(0,now-age),Frame=update.Frame } : keeps?[i==Hull?0:1]??default;
                    if(own && i==Hull) update.Hull=keep;
                    else if(own) update.Body=keep;
                    if(!change) continue;
                    double since=0;
                    w.Step(ref since,0,CrewChange.Longest,CrewChange.Tick);
                    w.Align();
                    if(!keep.Live || keep.Id!=key) { strange=true; keep=new Keep { Frame=Blank }; }
                    CrewChange.Walk((CrewFrame.Part)i,w,keep.Frame,ref update.Frame,since);
                    w.Align();
                    epoch=Math.Max(epoch,keep.Epoch+since);
                }
                update.Frame.Epoch=epoch;
                if(!w.Ok) return Result.Malformed;
                if(strange) unknown=true;
                else news.Add(update);
            }
            if(!w.Finished) return Result.Malformed;
            // Wrapping arithmetic. Sixty-five thousand snapshots last an hour.
            if(link.Hearing && (short)(number-link.Heard)<=0) { news.Clear(); return Result.Ignored; }
            if(unknown && !link.Ordered) { news.Clear(); return Result.Ignored; }
            foreach(var update in news)
                if(!CrewFrame.Valid(update.Frame)) { news.Clear(); return Result.Malformed; }
            foreach(var update in news)
            {
                if(!update.Hull.Live && !update.Body.Live) continue;
                if(!link.Keys.TryGetValue(update.Id,out var keeps)) link.Keys.Add(update.Id,keeps=new Keep[2]);
                if(update.Hull.Live) keeps[0]=update.Hull;
                if(update.Body.Live) keeps[1]=update.Body;
            }
            link.Heard=number;
            link.Hearing=link.Owes=true;
            return unknown && news.Count==0 ? Result.Ignored : Result.Applied;
        }
    }
}
