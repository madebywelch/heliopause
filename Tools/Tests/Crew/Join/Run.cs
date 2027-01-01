partial class FloraTread
{
    internal void Fill()
    {
        var random=new Random(42);
        for(int i=0;i<1024;i++)
        {
            var tile=new Tile { last=50000-i };
            tiles.Add((0,1,i,0),tile);
            for(int j=0;j<14;j++)
                tile.marks[j]=new Mark { last=tile.last, press=(byte)random.Next(1,256),
                    sweep=(byte)random.Next(256), wear=(byte)random.Next(256), fresh=(byte)random.Next(256),
                    trod=(byte)random.Next(256), way=(byte)random.Next(64), herb=(ushort)random.Next(10000),
                    shrub=(ushort)random.Next(10000), tired=(ushort)random.Next(10000) };
        }
    }
}

static partial class Run
{
    const int Upload=12500000,Live=1600,Ack=4+7+4,Dig=96*27+17,Trees=48*82+12;
    static readonly FloraTread ground=new();

    internal class Member
    {
        internal readonly CrewBudget Budget=new();
        internal readonly Queue<byte[]> Behind=new();
        internal readonly Dictionary<byte,int> Waits=new();
        internal int Reserved,Bytes,Start,Missed;
        internal bool Complete;
        internal void Add(byte[] packet)
        {
            Behind.Enqueue(packet);
            Waits[packet[1]]=Waits.GetValueOrDefault(packet[1])+1;
        }
    }

    static byte[] Packet(int wire,byte channel)
    {
        var packet=new byte[wire-4];
        packet[1]=channel;
        return packet;
    }

    static List<byte[]> Tread(int limit)
    {
        var records=new List<byte[]>();
        ground.Write(records,50000,limit);
        // Fill the last partial bundle to compare equal compressed byte loads.
        int tail=limit-records.Sum(r=>r.Length);
        if(tail>0) records.Add(new byte[tail]);
        var result=new List<byte[]>();
        foreach(var record in records)
        {
            var payload=new byte[record.Length+1];
            record.CopyTo(payload,1);
            var packet=Packet(payload.Length+11,13);
            payload.CopyTo(packet,7);
            result.Add(packet);
        }
        return result;
    }

    static void Soak(bool old,int burst,int limit)
    {
        int permanent=burst==300?0:100,joins=burst==0?200:burst;
        var peers=new List<Member>();
        for(int i=0;i<permanent;i++) peers.Add(new Member { Complete=true });
        var history=new History();
        int peak=0,tickBytes=0,encodes=0,peakEncodes=0,expected=0,done=0;
        long peakAlloc=0;
        double maxWait=0,backlog=0,liveDelay=0;
        void Send(Member m,byte[] packet)
        {
            int size=packet.Length+4;
            tickBytes+=size;
            history.Spend(size);
            m.Budget.Spend(size);
            m.Bytes+=size;
        }
        int ticks=0;
        for(;ticks<1800;ticks++)
        {
            int t=ticks;
            long before=GC.GetAllocatedBytesForCurrentThread();
            tickBytes=encodes=0;
            int add=burst>0?(t==0?joins:0):((t%9==0 || t%9==4) && t<900?1:0);
            for(int i=0;i<add;i++) peers.Add(new Member { Start=t });
            history.Tick(t/15d,Upload);
            foreach(var m in peers)
            {
                m.Budget.Tick(t/15d,0,(double)Upload/peers.Count);
                if(m.Budget.Room<Live) m.Missed++;
                m.Budget.Spend(Live);
                history.Spend(Live);
                tickBytes+=Live;
            }
            liveDelay=Math.Max(liveDelay,(backlog+tickBytes)/Upload);
            List<byte[]> shared=null;
            foreach(var m in peers)
            {
                if(m.Complete) continue;
                int age=t-m.Start;
                if(age==0)
                {
                    // Last terrain request number, with no outstanding receipts.
                    m.Add(Packet(Ack,0));
                    m.Add(Packet(Dig,0));
                    m.Add(Packet(14,1));
                    for(int i=0;i<10;i++) m.Add(Packet(Trees,1));
                    if(old || shared==null) { shared=Tread(limit); encodes++; }
                    foreach(var packet in shared) m.Add(packet);
                    expected=Ack+10*Dig+14+10*Trees+limit+12*shared.Count;
                }
                // Joined and the first published Tick both flush 96 digs.
                if(age<9)
                {
                    var packet=Packet(Dig,0);
                    if(old && !m.Waits.ContainsKey(0)) Send(m,packet);
                    else m.Add(packet);
                }
                if(!old && m.Behind.Count!=0) history.Waiting.Add(m);
                if(old) while(m.Behind.Count!=0 && m.Budget.Room>0)
                {
                    var packet=m.Behind.Dequeue();
                    if(--m.Waits[packet[1]]==0) m.Waits.Remove(packet[1]);
                    Send(m,packet);
                }
            }
            if(!old) history.Flush(Send);
            foreach(var m in peers)
                if(!m.Complete && m.Bytes==expected)
                {
                    if(m.Waits.Count!=0 || m.Reserved!=0) throw new Exception("queue accounting");
                    maxWait=Math.Max(maxWait,(t-m.Start)/15d+(backlog+tickBytes)/Upload);
                    m.Complete=true;
                    done++;
                }
            backlog=Math.Max(0,backlog+tickBytes-Upload/15d);
            peak=Math.Max(peak,tickBytes);
            peakAlloc=Math.Max(peakAlloc,GC.GetAllocatedBytesForCurrentThread()-before);
            peakEncodes=Math.Max(peakEncodes,encodes);
            if(done==joins && t>=899) break;
        }
        int missed=peers.Sum(m=>m.Missed);
        if(done!=joins || peers.Take(permanent).Any(m=>m.Missed!=0) ||
           !old && (missed!=0 || peak>Upload/15+15012 || maxWait>20 || peakEncodes>1))
            throw new Exception($"soak failed old={old} done={done} missed={missed} peak={peak} wait={maxWait}");
        Console.WriteLine($"{(old?"old":"new")} burst={burst} cap={limit} each={expected} complete={done} short={missed} peak={peak} encodes={peakEncodes} alloc={peakAlloc} last={maxWait:F3}s live={liveDelay:F4}s");
    }

    static void Main()
    {
        ground.Fill();
        foreach(int limit in new[]{160*1024,192*1024})
            foreach(int burst in new[]{0,200,300})
                foreach(bool old in new[]{true,false}) Soak(old,burst,limit);
    }
}
