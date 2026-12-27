using System;
using System.Collections.Generic;

namespace Heliopause
{
    // Latest state only. The sender keeps the newest encoding of every part of
    // every pilot. Each link gets the parts newer than those it acknowledged,
    // whole. Joining, stalling and resuming are therefore one case: nothing
    // acknowledged yet. Lost, late and repeated packets are safe here even
    // though TCP never produces them.
    internal sealed class CrewSnapshots
    {
        // A snapshot in flight per 66 ms allows for half a second of round
        // trip. Beyond that the peer is stalled and gets one current picture
        // when it comes back, not a queue of old ones.
        internal const int Window=8, Budget=16384;
        const double Grain=1d/(1<<20), Oldest=60;

        sealed class Source
        {
            internal readonly byte[][] Bits=new byte[CrewFrame.Parts][],Next=new byte[CrewFrame.Parts][];
            internal readonly int[] Size=new int[CrewFrame.Parts],NextSize=new int[CrewFrame.Parts];
            internal readonly uint[] Stamp=new uint[CrewFrame.Parts];
            internal double Epoch;
        }

        internal sealed class Link
        {
            internal sealed class Flight
            {
                internal ushort Number;
                internal readonly List<(int pilot,int part,uint stamp)> Carried=new();
            }

            internal readonly Dictionary<int,uint[]> Known=new();
            // When this peer was last sent anything about each pilot.
            internal readonly Dictionary<int,double> Told=new();
            internal readonly Flight[] Ring=new Flight[Window];
            internal int First,Count;
            internal ushort Next,Heard;
            internal bool Hearing,Owes;
            internal double Sent=double.NegativeInfinity;
            internal bool Stalled => Count>=Window;
            internal Link() { for(int i=0;i<Window;i++) Ring[i]=new(); }

            // Each flight remembers what it carried, so an acknowledgement
            // never covers a part that was left out of that packet.
            internal void Acknowledge(ushort number)
            {
                for(int i=0;i<Count;i++)
                {
                    var flight=Ring[(First+i)%Window];
                    if(flight.Number!=number) continue;
                    foreach(var (pilot,part,stamp) in flight.Carried)
                        if(Known.TryGetValue(pilot,out var known)) known[part]=Math.Max(known[part],stamp);
                    First=(First+i+1)%Window;
                    Count-=i+1;
                    return;
                }
                // Alive, but answering something older than the whole window. All
                // of it was lost or is about to be repeated. Start again.
                if(Stalled) Count=0;
            }
        }

        // One pilot's news, applied to a copy until the packet proves whole.
        internal struct Update
        {
            internal CrewPilot Pilot;
            internal int Parts;
            internal CrewFrame Frame;
        }

        readonly Dictionary<int,Source> sources=new();
        readonly List<int> order=new();
        readonly CrewWire scratch=CrewWire.Writer(256),output=CrewWire.Writer(Budget+512),input=new();
        uint stamp;
        // Frames this machine could not express. Nothing is sent for them.
        internal int Unfit { get; private set; }

        internal void Observe(int pilot,in CrewFrame frame)
        {
            if(!sources.TryGetValue(pilot,out var source))
            {
                source=new Source();
                for(int i=0;i<CrewFrame.Parts;i++) { source.Bits[i]=new byte[64]; source.Next[i]=new byte[64]; }
                sources.Add(pilot,source);
                order.Add(pilot);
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
                }
            }
            source.Epoch=frame.Epoch;
        }

        internal void Forget(int pilot)
        {
            if(sources.Remove(pilot)) order.Remove(pilot);
        }

        // Empty when there is nothing the peer needs. The span is valid until
        // the next call. Pace says how many seconds may pass between two
        // records of a pilot for this peer, zero for every time. A whole record
        // never waits, so whoever joins or returns is somewhere at once.
        internal ReadOnlySpan<byte> Write(Link link,double now,byte tag,int except=-1,Func<int,double> pace=null)
        {
            // Datagrams can lose a whole window. One packet a second still
            // goes out, and either gets through or shows the link is dead.
            bool probe=link.Stalled;
            if(probe && now-link.Sent<1) return default;
            var w=output.Write();
            w.Bits(tag,8);
            bool acks=link.Hearing;
            w.Flag(ref acks);
            if(acks) w.Bits(link.Heard,16);
            Span<byte> parts=stackalloc byte[CrewFrame.Parts];
            Link.Flight flight=null;
            int sent=0;
            for(int n=0;n<order.Count && w.Bytes<Budget;n++)
            {
                // Start somewhere else each time, so a full packet cannot
                // starve the pilots at the end of the list.
                int pilot=order[(n+link.Next)%order.Count];
                if(pilot==except) continue;
                var source=sources[pilot];
                if(!link.Known.TryGetValue(pilot,out var known)) link.Known.Add(pilot,known=new uint[CrewFrame.Parts]);
                int mask=0;
                for(int i=0;i<CrewFrame.Parts;i++) if(source.Stamp[i]>known[i]) mask|=1<<i;
                if(mask==0) continue;
                if(pace!=null && mask!=(1<<CrewFrame.Parts)-1 && link.Told.TryGetValue(pilot,out double told) && now-told<pace(pilot)-.02) continue;
                if(flight==null)
                {
                    if(probe) { link.First=(link.First+1)%Window; link.Count--; }
                    flight=link.Ring[(link.First+link.Count)%Window];
                    flight.Carried.Clear();
                    flight.Number=link.Next;
                    bool more=true;
                    w.Flag(ref more);
                    w.Bits(link.Next,16);
                    w.Step(ref now,0,1e10,Grain);
                }
                bool another=true;
                w.Flag(ref another);
                w.Int(ref pilot,0,65535);
                w.Bits((ulong)mask,CrewFrame.Parts);
                double age=Math.Clamp(now-source.Epoch,-Oldest,Oldest);
                w.Step(ref age,-Oldest,Oldest,Grain);
                w.Align();
                for(int i=0;i<CrewFrame.Parts;i++)
                {
                    if((mask&(1<<i))==0) continue;
                    for(int b=0;b<source.Size[i];b++) w.Bits(source.Bits[i][b],8);
                    flight.Carried.Add((pilot,i,source.Stamp[i]));
                }
                link.Told[pilot]=now;
                sent++;
            }
            bool end=false;
            w.Flag(ref end);
            if(sent==0 && !link.Owes) return default;
            if(!w.Ok) throw new InvalidOperationException("A crew snapshot outgrew its buffer.");
            link.Owes=false;
            if(sent!=0)
            {
                link.Count++;
                link.Next++;
                link.Sent=now;
            }
            return w.Written;
        }

        internal enum Result { Applied, Ignored, Malformed }

        // Pilots come from the roster, which always travels ahead. A record for
        // anyone else is left unacknowledged and will be sent again.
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
                int id=0;
                double age=0;
                w.Int(ref id,0,65535);
                int mask=(int)w.Bits(0,CrewFrame.Parts);
                w.Step(ref age,-Oldest,Oldest,Grain);
                w.Align();
                if(!w.Ok || mask==0) return Result.Malformed;
                var update=new Update { Pilot=find(id),Parts=mask };
                // The first record of a pilot has to be complete. Part of one
                // is a packet from before they left and came back.
                unknown|=update.Pilot==null || !update.Pilot.Heard && mask!=(1<<CrewFrame.Parts)-1;
                foreach(var other in news) if(other.Pilot==update.Pilot && update.Pilot!=null) return Result.Malformed;
                if(update.Pilot!=null) update.Frame=update.Pilot.Frame;
                for(int i=0;i<CrewFrame.Parts;i++)
                {
                    if((mask&(1<<i))==0) continue;
                    CrewFrame.Walk((CrewFrame.Part)i,w,ref update.Frame);
                    w.Align();
                }
                update.Frame.Epoch=Math.Max(0,now-age);
                if(!w.Ok) return Result.Malformed;
                news.Add(update);
            }
            if(!w.Finished) return Result.Malformed;
            // Wrapping arithmetic. Sixty-five thousand snapshots last an hour.
            if(link.Hearing && (short)(number-link.Heard)<=0) { news.Clear(); return Result.Ignored; }
            if(unknown) { news.Clear(); return Result.Ignored; }
            foreach(var update in news)
                if(!CrewFrame.Valid(update.Frame)) { news.Clear(); return Result.Malformed; }
            link.Heard=number;
            link.Hearing=link.Owes=true;
            return Result.Applied;
        }
    }
}
