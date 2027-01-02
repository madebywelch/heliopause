using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Terrain v11. The baseline lives only inside this packet. A join or return
    // can therefore split the same order at entirely different boundaries.
    internal static class CrewCuts
    {
        // GroundRecord.Write for a fine round dig: world, head, xyz (east,
        // north, height), run, girth, material, time. Keep the original bytes
        // for all fields except the three integer differences and short runs.
        const int Size=GroundRecord.Least, Position=2, Run=14, Girth=20;
        const byte FineDig=32, ShortRun=64, MixedRun=128, Literal=192;

        static int Width(int d) => d is >=-128 and <=127 ? 1 : d is >=-32768 and <=32767 ? 2 :
            d is >=-8388608 and <=8388607 ? 3 : 4;

        internal static int Pack(ReadOnlySpan<byte> raw,Span<byte> output)
        {
            var previous=raw.Slice(0,Size);
            previous.CopyTo(output);
            int used=Size;
            for(int i=Size;i<raw.Length;i+=Size)
            {
                var cut=raw.Slice(i,Size);
                if(!cut.Slice(0,Position).SequenceEqual(previous.Slice(0,Position)) ||
                    !cut.Slice(Girth).SequenceEqual(previous.Slice(Girth)))
                {
                    if(used+1+Size>output.Length) return 0;
                    output[used++]=Literal;
                    cut.CopyTo(output.Slice(used));
                    used+=Size;
                }
                else
                {
                    // Prior literals can consume more than one record each.
                    // Allow a tag, three full differences and a mixed run.
                    if(used+1+12+7>output.Length) return 0;
                    int tag=used++, flags=0;
                    for(int axis=0;axis<3;axis++)
                    {
                        int offset=Position+axis*4;
                        int d=unchecked(BinaryPrimitives.ReadInt32LittleEndian(cut.Slice(offset))-
                            BinaryPrimitives.ReadInt32LittleEndian(previous.Slice(offset)));
                        int width=Width(d);
                        flags|=(width-1)<<(axis*2);
                        for(int b=0;b<width;b++) output[used++]=(byte)(d>>(8*b));
                    }
                    var run=cut.Slice(Run,6);
                    if(!run.SequenceEqual(previous.Slice(Run,6)))
                    {
                        // Most strokes fit three signed bytes. For longer
                        // strokes omit zero components and widen only as needed.
                        int sizes=0;
                        for(int j=0;j<6;j+=2)
                        {
                            short value=BinaryPrimitives.ReadInt16LittleEndian(run.Slice(j));
                            if(value!=0) sizes|=Width(value)<<j;
                        }
                        bool small=(sizes&0x2a)==0;
                        flags|=small?ShortRun:MixedRun;
                        if(!small) output[used++]=(byte)sizes;
                        for(int j=0;j<6;j+=2)
                        {
                            int width=small?1:(sizes>>j)&3;
                            for(int b=0;b<width;b++) output[used++]=run[j+b];
                        }
                    }
                    output[tag]=(byte)flags;
                }
                previous=cut;
            }
            return used<raw.Length ? used : 0;
        }

        internal static bool Expand(BinaryReader r,int count,byte[] raw)
        {
            for(int i=0;i<count;i++)
            {
                int tag=i==0 ? Literal : r.ReadByte();
                var cut=raw.AsSpan(i*Size,Size);
                if(tag==Literal)
                {
                    if(r.Read(raw,i*Size,Size)!=Size || cut[1]!=FineDig) return false;
                    continue;
                }
                if(tag>Literal) return false;
                raw.AsSpan((i-1)*Size,Size).CopyTo(cut);
                for(int axis=0;axis<3;axis++)
                {
                    int width=1+((tag>>(axis*2))&3);
                    int d=0;
                    for(int b=0;b<width;b++) d|=r.ReadByte()<<(8*b);
                    int shift=32-width*8;
                    d=(d<<shift)>>shift;
                    var field=cut.Slice(Position+axis*4);
                    BinaryPrimitives.WriteInt32LittleEndian(field,unchecked(BinaryPrimitives.ReadInt32LittleEndian(field)+d));
                }
                if((tag&(MixedRun|ShortRun))==0) continue;
                int sizes=(tag&MixedRun)!=0 ? r.ReadByte() : 0x15;
                if(sizes>=64) return false;
                for(int j=0;j<6;j+=2)
                {
                    int width=(sizes>>j)&3;
                    if(width==3) return false;
                    short value=width==2 ? r.ReadInt16() : width==1 ? r.ReadSByte() : (short)0;
                    BinaryPrimitives.WriteInt16LittleEndian(cut.Slice(Run+j),value);
                }
            }
            return true;
        }
    }

    // The host owns the ground. Guests report contact impulses, the strokes
    // their own ships ploughed and the bites their pilots would like to take.
    // The host checks each, gives it a place in the one order of GroundLog and
    // sends the same record to everybody, the author included, who sees it only
    // then. A late join can start at a settled block snapshot. What a cutter brought up
    // stays on the host's account of that pilot, who gets a copy to read. A
    // still world sends nothing.
    internal sealed class CrewTerrain : CrewReplica
    {
        const int Batch=96, Head=6, Receipt=24, Words=80, StrikeBytes=54, WishBytes=GroundStroke.Bytes+6;
        const int BalanceBytes=9, SavedBytes=5, PackingBytes=6;
        const byte Crate=64; // Receipt head, distinct from a dig, crumb or block.
        // Two cuts per frame cover normal traffic at 60 Hz. Allow a full
        // packet when behind, leaving 0.2 ms of the 2 ms for finishing up.
        const int ReplayLimit=96, ReplayFloor=2;
        const double ReplayMs=1.8;
        readonly System.Diagnostics.Stopwatch replay=new();
        // One tool makes two strokes a second. The rest is a margin for lag.
        const float Rate=4, Burst=12;
        const byte Packed=0x10;
        readonly byte[] scratch=new byte[Batch*GroundRecord.Least];
        const byte Slip=0x80;       // Marks a receipt, which is not part of the order

        const byte Image=GroundChange.Version|0x40, Landing=GroundChange.Version|0x20;
        // First landing page also names the shared image boundary and the
        // hull slots there. Live records can then pass between distant pages.
        const int LandingHead=1+4+2*WorldCount;
        readonly int[] prefixMarks=new int[WorldCount];
        readonly List<GroundRecord> tail=new();
        int landing=-1, localEnd, prefix, history;
        readonly int[] historyMarks=new int[WorldCount];
        GroundLedger.CatchUp rebuilding;
        bool localPage;
        internal const int ImageHead=13;
        const int Page=4096, Threshold=512;
        // Nearby arrivals share immutable bytes, each followed by its own tail.
        Task<byte[]> snapshot;
        int through;
        MemoryStream partialImage;
        int expected, total;

        // Where a receipt keeps what the server's file and a later offer need.
        // GroundJournal holds these bytes. Change them only with its version.
        const int AtRequest=1, AtNumber=5, AtDecision=9, AtHead=13, AtOre=20;
        const byte BlockDig=(byte)GroundKind.Dig|32;
        internal const int LongestSlip=Receipt+Words;
        internal static bool Numbered(byte[] slip,uint decision) => slip.Length>=Receipt &&
            slip[0]==(GroundChange.Version|Slip) && BitConverter.ToUInt32(slip,AtDecision)==decision;
        internal static bool Pays(byte[] slip) => slip[AtHead]==Crate || BitConverter.ToUInt16(slip,AtOre)!=0;

        internal static bool ReadAward(BinaryReader reader,out byte[] slip,out uint id)
        {
            slip=reader.ReadBytes(Receipt);
            id=slip.Length==Receipt ? BitConverter.ToUInt32(slip,AtDecision) : 0;
            return Numbered(slip,id) && Pays(slip) && slip[Receipt-1]==0 &&
                (slip[AtHead]&15)<=(int)GroundKind.Fill && slip[AtHead+1]<=(byte)Matter.Diamond;
        }

        internal const string StoppedRefusal="Pour stopped. Release the hose and try again";
        sealed class Cursor
        {
            internal int sent, historyEnd, through, offset, replayed;
            internal Task<byte[]> image, nearby;
            internal int planet;
            internal int[] slots;
            internal bool nextBatch;
            internal uint request, issued;
            internal int judging;
            internal readonly Queue<(uint number,byte[] bytes)> receipts=new();
            // Requests may be missing after a broken line, never repeated.
            internal bool gap;
            internal float credit=Burst, hopper;
            internal CrewGroundBook.Balance balance;
            // Pours of this pilot that came to nothing, 0 before the first.
            internal byte refusals;

            // An award whose stroke belongs to an earlier seat. Request zero says so.
            internal byte[] Offer(byte[] slip)
            {
                var bytes=(byte[])slip.Clone();
                BitConverter.TryWriteBytes(bytes.AsSpan(AtRequest),0u);
                BitConverter.TryWriteBytes(bytes.AsSpan(AtNumber),++issued);
                receipts.Enqueue((issued,bytes));
                return bytes;
            }
        }

        readonly Dictionary<int,Cursor> cursors=new();
        // Only a temporary server without a book parks unacknowledged blocks on Bye.
        readonly Dictionary<int,List<byte[]>> unpaid=new();
        // GroundLog only appends. Joins can see a shorter tail before the
        // next publish, so both ends of the range identify a packet.
        readonly Dictionary<(int start,int count),byte[]> batches=new();
        readonly Queue<byte[]> pending=new();
        readonly Queue<GroundRecord> arrived=new();
        readonly GroundRecord[] incoming=new GroundRecord[Batch];
        // Hull strokes of each world, those that still wait included.
        readonly int[] marks=new int[WorldCount], checkedMarks=new int[WorldCount];
        // A guest's order holds what the host has told him and nothing else. After
        // a broken line the host may tell it again from the start.
        int Ordered => GroundLog.Order.Count+arrived.Count;
        int Known => landing>=0 && history<prefix ? prefix+tail.Count : Ordered;
        uint received, interrupted;
        // Guest. The last durable award that the inventory of this pilot holds, and
        // the last one the server was told is in a save. The server keeps the
        // rest and offers it again to whoever joins with this pilot's secret.
        internal uint Mined;
        uint reported;
        // The last award the server knows of, until the saved inventory is here.
        uint? issued;
        readonly Queue<(uint decision,GroundJudge.Yield got,bool block,bool crate)> offers=new();
        internal uint Submitted { get; private set; }
        // Guest. The host's count of refused pours, as last heard and as it was
        // when he last let go of the hose. A pour that does not know of the last
        // refusal may stand on earth that never came, so the host refuses it too.
        byte refusals, known;
        float listening;
        internal bool Host => crew.IsHost;
        internal bool DedicatedServer => game is null && Host;

        internal CrewTerrain(CrewSession crew,Expedition game):base(crew,game)
        {
            GroundLog.Network=this;
        }

        public override void Dispose()
        {
            if(GroundLog.Network==this) GroundLog.Network=null;
        }

        internal void Interrupted()
        {
            partialImage?.Dispose();
            partialImage=null;
            if(landing>=0)
            {
                if(rebuilding!=null)
                {
                    // Keep the contiguous validated order for duplicate skipping.
                    rebuilding.Publish();
                    rebuilding=null;
                    if(history<prefix) historyMarks.CopyTo(marks,0);
                }
                else GroundLedger.ForgetLanding(landing);
                landing=-1;
                tail.Clear();
            }
            interrupted=Submitted;
            pending.Clear();
            game.Cutter.Interrupted();
        }

        bool Submit(int size,Action<BinaryWriter> body)
        {
            if(Host || crew.Returning || pending.Count>=16) return false;
            using var bytes=new MemoryStream(size);
            using var w=new BinaryWriter(bytes);
            w.Write(++Submitted);
            body(w);
            pending.Enqueue(bytes.ToArray());
            return true;
        }

        uint packingRequest;
        internal bool PackSoil()
        {
            if(interrupted!=0 || crew.RestoringFlight || offers.Count!=0 || !Submit(PackingBytes,w=>
            {
                w.Write((byte)GroundChange.Version);
                w.Write(Crate);
            })) return false;
            packingRequest=Submitted;
            return true;
        }

        // The hull of a visitor is parked elsewhere. Only its own pilot may mark the ground with it.
        internal bool Propose(int world,double x,double z,Vector3 velocity,Vector3 normal,
            float penetration,float impulse,bool gear,bool scrape) => !crew.Visiting && Submit(StrikeBytes,w=>
        {
            w.Write((byte)world);
            w.Write(x);
            w.Write(z);
            w.Write(velocity.x);
            w.Write(velocity.y);
            w.Write(velocity.z);
            w.Write(normal.x);
            w.Write(normal.y);
            w.Write(normal.z);
            w.Write(Mathf.Clamp(penetration,0,2));
            w.Write(Mathf.Clamp(impulse,0,500000));
            w.Write((byte)((gear?1:0)|(scrape?2:0)));
        });

        internal bool Propose(int world,GroundStroke stroke) => !crew.Visiting && Submit(WishBytes,w=>
        {
            w.Write((byte)world);
            stroke.Write(w);
            w.Write(known);
        });

        internal bool Propose(int world,GroundChange change)
        {
            // A visitor still carries their own cutter, hose and pack. The host checks
            // reach from their feet on the current deck and replies to the miner.
            // Terrain normally publishes before Gear. Announce a newly drawn tool
            // before numbering its first stroke so that stroke belongs to it.
            crew.Get<CrewGear>()?.Tick(0,true);
            return Submit(WishBytes,w=>
            {
                w.Write((byte)world);
                change.Write(w);
                w.Write(known);
            });
        }

        // What he pours from here on starts on the ground that he sees now.
        internal void LetGo() => known=refusals;

        internal override void Tick(float dt,bool publish)
        {
            listening+=dt;
            foreach(var cursor in cursors.Values) cursor.credit=Mathf.Min(Burst,cursor.credit+Rate*dt);
            if(arrived.Count>0) Replay();
            if(!Host && (issued!=null || offers.Count!=0))
            {
                bool pendingOffers=offers.Count!=0;
                Reconcile();
                if(pendingOffers) Acknowledge();
            }
            if(!publish) return;
            if(!Host)
            {
                uint saved=Math.Min(Mined,crew.MinedOnDisk);
                if(saved>reported && !crew.Returning)
                {
                    using var bytes=new MemoryStream(5);
                    using var w=new BinaryWriter(bytes);
                    w.Write((byte)GroundChange.Version);
                    w.Write(saved);
                    Send(bytes.ToArray(),0);
                    reported=saved;
                }
                // Keep any missing requests at the tail even if this line
                // breaks again before the host tells us where it stopped.
                if(interrupted!=0) return;
                while(pending.Count>0) Send(pending.Dequeue(),0);
                return;
            }
            // Only the host cuts the ice. Use accepted ship poses, including
            // guests on other worlds. Never accept cuts supplied by a guest.
            foreach(var pilot in crew.Pilots)
            {
                var f=pilot.Frame;
                if(pilot==crew.Me || !pilot.Heard || pilot.Away || pilot.Aboard!=pilot.Peer || f.World!=PackIce.Rime ||
                    f.Orbit || f.InTransfer || f.Landed || !f.Afloat && f.Altitude>0 || f.Altitude is < -2 or > 1) continue;
                double r=RadiusOf(f.World);
                PackIce.Break(pilot.Hull,f.Latitude*r,f.Longitude*r,f.Rotation);
            }
            // Ice and hull strokes have no award to commit them before broadcast.
            if(crew.GroundAccounts?.Trail is { } trail)
            {
                trail.Commit();
                if(trail.Broken) return;
            }
            foreach(var pair in cursors) Flush(pair.Key,pair.Value);
            batches.Clear();
        }

        // A final repeat before Bye covers a line that broke just after pickup.
        // Never release a parked block while the previous pack can still replace it.
        internal void Acknowledge()
        {
            if(received!=0 && offers.Count==0) Send(BitConverter.GetBytes(received),0);
        }

        // Waits for the inventory that the offers go into.
        void Reconcile()
        {
            if(issued==null && offers.Count==0) return;
            var gear=crew.Get<CrewGear>();
            if(!gear.Ready || crew.RestoringFlight || crew.Returning) return;
            // A server on an older copy of its file gives these numbers out again.
            if(issued is uint last) Mined=Math.Min(Mined,last);
            issued=null;
            var lumps=new List<ItemStack>();
            while(offers.TryDequeue(out var offer))
            {
                if(offer.decision==0)
                {
                    gear.CollectBlock(offer.got);
                    continue;
                }
                if(offer.decision<=Mined) continue;
                if(offer.crate)
                {
                    game.Pack.Packing.LastAward=offer.decision;
                    game.Pack.Packing.Finish(game.Pack.Store);
                }
                else game.Goods.Recover(offer.got,offer.block,lumps);
                Mined=offer.decision;
            }
            if(lumps.Count==0) return;
            gear.Owe(lumps);
            game.CrewNotice("Ore you had mined goes to your ship");
        }

        // Only consecutive foreign volume edits can share a lift. Restore
        // previews before a match (Keep, wall or slide), a pickup callback,
        // a different world or a hull. Receipts never wait in this queue.
        void Replay()
        {
            replay.Restart();
            List<GroundChange> held=null;
            int planet=-1;
            int limit=Math.Min(arrived.Count,ReplayLimit);
            double budget=limit<=ReplayFloor ? .5 : ReplayMs;
            double previous=0, longest=0;
            int heavy=0;
            try
            {
                for(int i=0;i<limit;i++)
                {
                    var record=arrived.Peek();
                    if(rebuilding!=null)
                    {
                        if(i>0 && replay.Elapsed.TotalMilliseconds>=ReplayMs) break;
                        arrived.Dequeue();
                        if(record.World==landing) rebuilding.Take(record);
                        else GroundLog.Take(record,true);
                        if(history==prefix && arrived.Count==0)
                        {
                            rebuilding.Publish();
                            rebuilding=null;
                            landing=-1;
                        }
                        continue;
                    }
                    bool volume=!record.Crash && !record.Ice && !record.Change.Block;
                    // Take one for progress. Reserve the slowest stroke so far
                    // before starting another indivisible ground operation.
                    if(i>0 && previous+longest>=budget) break;
                    if(!volume && ++heavy>16) break;
                    if(held!=null)
                    {
                        if(!volume || record.World!=planet) break;
                        bool own=false;
                        foreach(var preview in held) if(preview.Same(record.Change)) { own=true; break; }
                        if(own) break;
                    }
                    else if(volume && GroundLedger.Shown(record.World)>0 && !GroundLedger.Shows(record.World,record.Change))
                    {
                        planet=record.World;
                        held=GroundLedger.Lift(planet);
                    }
                    bool old=arrived.Count>8;
                    arrived.Dequeue();
                    GroundLog.Take(record,old);
                    if(record.Crash && !old && listening>3) game.weather.Crash.Echo(game,record.World,record.Stroke);
                    double elapsed=replay.Elapsed.TotalMilliseconds;
                    longest=Math.Max(longest,elapsed-previous);
                    previous=elapsed;
                }
            }
            finally
            {
                if(held!=null) GroundLedger.Show(planet,held);
            }
        }

        // Also after a broken line. Then all of it goes out again.
        internal override void Joined(int peer)
        {
            // A judgment can finish on either side of the reconnect. Keep
            // the cursor its callback captured, including its outstanding slips.
            bool returning=cursors.ContainsKey(peer);
            var cursor=Track(peer);
            cursor.sent=cursor.offset=cursor.replayed=0;
            cursor.through=0;
            cursor.historyEnd=GroundLog.Order.Count;
            cursor.image=cursor.nearby=null;
            cursor.nextBatch=false;
            // A returning pilot already has a prefix and may have local
            // requests in flight. Keep the usual duplicate-skipping replay.
            // Paged servers build blocks on demand. Their resident blocks
            // cannot describe the whole world, so stream the original order.
            if(!returning && GroundLog.Order.File==null && GroundLog.Order.Count>=Threshold)
            {
                if(through==0 || GroundLog.Order.Count-through>=Threshold)
                {
                    through=GroundLog.Order.Count;
                    for(int i=0;i<WorldCount;i++) prefixMarks[i]=ImpactField.Strokes(i);
                    var raw=GroundLedger.Snapshot();
                    if(raw.Length<=GroundLedger.MaxImage) snapshot=Task.Run(()=>GroundLedger.Compress(raw));
                    else { raw.Dispose(); snapshot=null; }
                }
                cursor.image=snapshot;
                cursor.through=through;
                if((Vessel(peer)??Pilot(peer)) is CrewPilot pilot)
                {
                    var f=pilot.Frame;
                    cursor.planet=f.World;
                    cursor.slots=(int[])prefixMarks.Clone();
                    double radius=RadiusOf(f.World);
                    var local=GroundLedger.Snapshot(f.World,f.Latitude*radius,f.Longitude*radius);
                    if(local.Length<=GroundLedger.MaxImage) cursor.nearby=Task.Run(()=>GroundLedger.Compress(local));
                    else local.Dispose();
                }
            }
            cursor.gap=returning;
            Send(BitConverter.GetBytes(cursor.request),peer);
            if(cursor.balance!=null)
            {
                // Before the offers, which it limits.
                SendBalance(peer,cursor.balance);
                if(!returning) foreach(var award in cursor.balance.Owed) cursor.Offer(award.slip);
            }
            else if(!returning && unpaid.Remove(peer,out var blocks))
                foreach(var block in blocks) cursor.Offer(block);
            foreach(var slip in cursor.receipts) Send(slip.bytes,peer);
            Flush(peer,cursor);
        }

        internal void Leaving(int peer)
        {
            if(!cursors.TryGetValue(peer,out var cursor) || cursor.balance!=null) return;
            List<byte[]> blocks=null;
            foreach(var slip in cursor.receipts)
                if(slip.bytes.Length==Receipt && slip.bytes[AtHead]==BlockDig && slip.bytes[Receipt-1]==0 && Pays(slip.bytes))
                    (blocks??=new()).Add(slip.bytes);
            if(blocks!=null) unpaid[peer]=blocks;
        }

        internal override void Left(int peer) => cursors.Remove(peer);

        Cursor Track(int peer)
        {
            if(!cursors.TryGetValue(peer,out var cursor))
            {
                var balance=crew.GroundAccounts?.For(peer);
                cursors.Add(peer,cursor=new Cursor { balance=balance, hopper=balance?.Available??0 });
            }
            return cursor;
        }

        void SendBalance(int peer,CrewGroundBook.Balance balance)
        {
            using var bytes=new MemoryStream(BalanceBytes);
            using var w=new BinaryWriter(bytes);
            w.Write((byte)GroundChange.Version);
            w.Write(balance.Available);
            w.Write(balance.Issued);
            Send(bytes.ToArray(),peer);
        }

        void Flush(int peer,Cursor cursor)
        {
            if(cursor.image!=null || cursor.nearby!=null || cursor.sent>0 && cursor.replayed<cursor.through)
            {
                if(crew.Listener(peer) is not { } member || !crew.CanReplay(member,Channel)) return;
                // Alternate pages and ordered batches. A busy crew must never
                // starve the rest of the worlds, or wait behind them to dig.
                if(cursor.sent>0 && (cursor.nextBatch || cursor.sent<cursor.historyEnd) && cursor.sent<GroundLog.Order.Count)
                {
                    cursor.nextBatch=false;
                    BatchOut(peer,cursor);
                    return;
                }
                bool local=cursor.nearby!=null;
                // With no shared image, alternate the same live stream with
                // bounded batches strictly below the shared boundary.
                if(!local && cursor.image==null)
                {
                    int n=Math.Min(Batch,cursor.through-cursor.replayed);
                    QueueBatch(peer,cursor.replayed,n,true);
                    cursor.replayed+=n;
                    cursor.nextBatch=true;
                    return;
                }
                var task=cursor.nearby??cursor.image;
                if(!task.IsCompleted)
                {
                    if(cursor.sent>0) BatchOut(peer,cursor);
                    return;
                }
                var image=task.Status==TaskStatus.RanToCompletion?task.Result:null;
                if(image!=null && image.Length<=GroundLedger.MaxImage)
                {
                    var packet=Slice(image,local?cursor.historyEnd:cursor.through,cursor.offset,
                        local?cursor.planet:-1,cursor.through,cursor.slots);
                    crew.Publish(this,crew.Endpoint,packet,peer,true);
                    cursor.offset+=Math.Min(Page,image.Length-cursor.offset);
                    if(!local && cursor.sent!=0) cursor.nextBatch=true;
                    if(cursor.offset<image.Length) return;
                    cursor.offset=0;
                    if(local)
                    {
                        cursor.nearby=null;
                        cursor.sent=cursor.through;
                        cursor.nextBatch=true;
                        return;
                    }
                    if(cursor.sent==0) cursor.sent=cursor.through;
                    cursor.replayed=cursor.through;
                    cursor.historyEnd=GroundLog.Order.Count;
                    cursor.image=null;
                    return;
                }
                if(local) { cursor.nearby=null; return; }
                cursor.image=null;
                if(cursor.sent>0) return;
            }
            if(cursor.sent==0) cursor.through=0;
            BatchOut(peer,cursor);
        }

        void BatchOut(int peer,Cursor cursor)
        {
            int n=Math.Min(Batch,GroundLog.Order.Count-cursor.sent);
            if(n<=0) return;
            QueueBatch(peer,cursor.sent,n,cursor.sent<cursor.historyEnd);
            cursor.sent+=n;
        }

        void QueueBatch(int peer,int start,int n,bool history)
        {
            GroundLog.Order.File?.Commit();
            var range=(start,n);
            if(!batches.TryGetValue(range,out var packet))
            {
                packet=Pack(start,n);
                batches.Add(range,packet);
            }
            crew.QueueGuest(peer,packet,history);
        }

        byte[] Pack(int start,int n)
        {
            using var bytes=new MemoryStream(Head+n*GroundRecord.Most);
            using var w=new BinaryWriter(bytes);
            w.Write((byte)GroundChange.Version);
            w.Write((byte)n);
            w.Write(start);
            bool round=n>1;
            for(int i=0;i<n;i++)
            {
                var record=GroundLog.Order[start+i];
                record.Write(w);
                var c=record.Change;
                round&=c.Fine && c.Kind==GroundKind.Dig && c.Form==GroundForm.Round;
            }
            if(round)
            {
                int size=CrewCuts.Pack(bytes.GetBuffer().AsSpan(Head,(int)bytes.Length-Head),scratch);
                if(size>0)
                {
                    bytes.GetBuffer()[0]|=Packed;
                    bytes.Position=Head;
                    w.Write(scratch,0,size);
                    bytes.SetLength(Head+size);
                }
            }
            return CrewSession.PackReplica(this,crew.Endpoint,bytes.ToArray());
        }

        internal static byte[] Slice(byte[] image,int end,int offset,int planet=-1,int boundary=0,int[] slots=null)
        {
            int n=Math.Min(Page,image.Length-offset);
            var packet=new byte[ImageHead+n+(planet>=0 && offset==0?LandingHead:0)];
            using var writer=new BinaryWriter(new MemoryStream(packet));
            writer.Write(planet>=0?Landing:Image);
            writer.Write(end);
            writer.Write(image.Length);
            writer.Write(offset);
            if(planet>=0 && offset==0)
            {
                writer.Write((byte)planet);
                writer.Write(boundary);
                foreach(int count in slots) writer.Write((ushort)count);
            }
            writer.Write(image,offset,n);
            return packet;
        }

        Verdict PageIn(BinaryReader r,int length,bool local)
        {
            if(rebuilding!=null || GroundLog.Order.Count!=0 || arrived.Count!=0 || length<=ImageHead) return Verdict.Malformed;
            int end=r.ReadInt32(), size=r.ReadInt32(), offset=r.ReadInt32();
            int n=length-ImageHead;
            if(local && offset==0) n-=LandingHead;
            if(n<=0 || n>Page || end<1 || end>180*60*120 || size<n || size>GroundLedger.MaxImage ||
                offset<0 || offset>size-n) return Verdict.Malformed;
            if(partialImage==null)
            {
                if(offset!=0 || landing>=0 && (local || end!=prefix || Known<localEnd)) return Verdict.Malformed;
                localPage=local;
                if(local)
                {
                    landing=r.ReadByte();
                    prefix=r.ReadInt32();
                    localEnd=end;
                    history=0;
                    Array.Clear(historyMarks,0,WorldCount);
                    if(landing>=WorldCount || prefix<1 || prefix>end || end-prefix>=Threshold) return Verdict.Malformed;
                    for(int i=0;i<WorldCount;i++)
                    {
                        marks[i]=prefixMarks[i]=r.ReadUInt16();
                        if(marks[i]>ImpactField.Limit) return Verdict.Malformed;
                    }
                }
                partialImage=new MemoryStream();
                expected=end;
                total=size;
            }
            if(localPage!=local || end!=expected || size!=total || offset!=partialImage.Length) return Verdict.Malformed;
            partialImage.Write(r.ReadBytes(n),0,n);
            if(partialImage.Length<total) return Verdict.Applied;
            using var bytes=partialImage;
            partialImage=null;
            if(local) return GroundLedger.InstallSnapshot(bytes,end,landing)?Verdict.Applied:Verdict.Malformed;
            if(!GroundLedger.InstallSnapshot(bytes,end,-1,landing>=0?prefixMarks:null,landing)) return Verdict.Malformed;
            // The local copy never advanced the permanent order. Install the
            // shared prefix and its exact suffix before the next physics step.
            foreach(var record in tail) GroundLog.Take(record,true);
            tail.Clear();
            landing=-1;
            return Verdict.Applied;
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            long length=reader.BaseStream.Length-reader.BaseStream.Position;
            if(!Host && source==0 && length==BalanceBytes)
            {
                if(reader.ReadByte()!=GroundChange.Version) return Verdict.Malformed;
                float held=reader.ReadSingle();
                if(!(held>=0 && held<=GroundTool.Full)) return Verdict.Malformed;
                game.Cutter.RestoreHopper(held);
                issued=reader.ReadUInt32();
                // The line may have taken the last report with it.
                reported=0;
                Reconcile();
                return Verdict.Applied;
            }
            if(Host && length==PackingBytes) return PackRequest(source,reader);
            if(Host && length==SavedBytes)
                return reader.ReadByte()==GroundChange.Version && crew.GroundAccounts is { } book && cursors.ContainsKey(source) &&
                    book.Save(source,reader.ReadUInt32()) ? Verdict.Applied : Verdict.Malformed;
            // Four bytes alone are a cumulative acknowledgment to the host,
            // or the last request seen on the old line to the returning guest.
            if(length==sizeof(uint))
            {
                uint number=reader.ReadUInt32();
                if(Host)
                {
                    if(source<=0 || !cursors.TryGetValue(source,out var cursor) || number>cursor.issued) return Verdict.Malformed;
                    while(cursor.receipts.TryPeek(out var slip) && slip.number<=number) cursor.receipts.Dequeue();
                }
                else
                {
                    if(source!=0 || number>interrupted) return Verdict.Malformed;
                    if(interrupted!=0)
                    {
                        game.Cutter.ResumeStrokes(number,interrupted);
                        // A request already received still has a receipt on
                        // its way. Only retry one lost before it got there.
                        if(packingRequest>number) game.Pack.Packing.Waiting=false;
                    }
                    interrupted=0;
                }
                return Verdict.Applied;
            }
            if(Host) return source>0 && length is StrikeBytes or WishBytes ?
                Request(source,reader,length==WishBytes) : Verdict.Malformed;
            if(source!=0 || length<Head) return Verdict.Malformed;
            byte version=reader.ReadByte();
            if(version==(GroundChange.Version|Slip)) return length is >=Receipt and <=Receipt+Words && Read(reader,(int)length-Receipt) ? Verdict.Applied : Verdict.Malformed;
            if(version==Image || version==Landing) return PageIn(reader,(int)length,version==Landing);
            if(partialImage!=null && (localPage || landing<0)) return Verdict.Malformed;
            int count=reader.ReadByte(), start=reader.ReadInt32();
            if(count is <1 or >Batch || start<0 || start>Known) return Verdict.Malformed;
            if(version==(GroundChange.Version|Packed))
            {
                if(count<2 || length>=Head+count*GroundRecord.Least || !CrewCuts.Expand(reader,count,scratch) ||
                    reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
                using var expanded=new BinaryReader(new MemoryStream(scratch,0,count*GroundRecord.Least,false));
                return Records(expanded,count,start);
            }
            if(version!=GroundChange.Version ||
                length<Head+count*GroundRecord.Least || length>Head+count*GroundRecord.Most) return Verdict.Malformed;
            return Records(reader,count,start);
        }

        Verdict Records(BinaryReader reader,int count,int start)
        {
            // Nothing touches terrain until every record in this batch validates.
            if(landing>=0 && start<prefix)
            {
                if(partialImage!=null || start!=history || count>prefix-start || Known<localEnd) return Verdict.Malformed;
                historyMarks.CopyTo(checkedMarks,0);
                for(int i=0;i<count;i++)
                    if(!GroundRecord.Read(reader,checkedMarks,out incoming[i])) return Verdict.Malformed;
                bool last=start+count==prefix;
                if(reader.BaseStream.Position!=reader.BaseStream.Length ||
                    last && !checkedMarks.AsSpan().SequenceEqual(prefixMarks)) return Verdict.Malformed;
                rebuilding??=new GroundLedger.CatchUp(landing);
                checkedMarks.CopyTo(historyMarks,0);
                history+=count;
                for(int i=0;i<count;i++) arrived.Enqueue(incoming[i]);
                if(last)
                {
                    foreach(var record in tail) arrived.Enqueue(record);
                    tail.Clear();
                }
                return Verdict.Applied;
            }
            if(landing>=0 && (start!=Known || start>180*60*120-count)) return Verdict.Malformed;
            if(landing<0 && arrived.Count==0) for(int i=0;i<WorldCount;i++) marks[i]=ImpactField.Strokes(i);
            marks.CopyTo(checkedMarks,0);
            for(int i=0;i<count;i++)
            {
                if(landing>=0 && start+i==localEnd && checkedMarks[landing]!=ImpactField.Strokes(landing))
                    return Verdict.Malformed;
                if(!GroundRecord.Read(reader,checkedMarks,out incoming[i])) return Verdict.Malformed;
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
            checkedMarks.CopyTo(marks,0);
            for(int i=Math.Min(count,Known-start);i<count;i++)
            {
                var record=incoming[i];
                if(landing<0) arrived.Enqueue(record);
                else
                {
                    if(history==prefix) arrived.Enqueue(record);
                    else tail.Add(record);
                    if(start+i>=localEnd && record.World==landing) GroundLog.Apply(record,true);
                }
            }
            return Verdict.Applied;
        }

        // Reuse the durable terrain award sequence. The debit and the claim on
        // a crate travel in one journal entry, including after a lost reply.
        internal static byte[] PackAward(CrewGroundBook book,int source,uint request,uint number)
        {
            var balance=book.For(source);
            if(!book.Room || balance.Available<SoilPacking.Soil) return null;
            balance.Hopper-=SoilPacking.Soil;
            var bytes=Write(default,balance.Available,GroundKind.Dig,false,0,request,number,book.Next(source));
            bytes[AtHead]=Crate;
            // A regular receipt rounds the hopper to 10 L. Crates use the
            // unused movement field too, so 25 L can be spent exactly.
            BitConverter.TryWriteBytes(bytes.AsSpan(AtHead+3),balance.Available);
            book.Decide(source,bytes);
            return bytes;
        }

        Verdict PackRequest(int source,BinaryReader reader)
        {
            uint sequence=reader.ReadUInt32();
            if(sequence==0 || reader.ReadByte()!=GroundChange.Version || reader.ReadByte()!=Crate ||
                !cursors.TryGetValue(source,out var cursor) || cursor.balance==null) return Verdict.Malformed;
            if(sequence<=cursor.request) return Verdict.Ignored;
            if(sequence!=cursor.request+1 && !cursor.gap || cursor.receipts.Count>=128) return Verdict.Malformed;
            cursor.gap=false;
            cursor.request=sequence;
            uint number=++cursor.issued;
            var book=crew.GroundAccounts;
            var bytes=PackAward(book,source,sequence,number);
            if(book.Trail?.Broken==true) return Verdict.Ignored;
            cursor.hopper=cursor.balance.Available;
            if(bytes==null)
            {
                bytes=Write(default,cursor.hopper,GroundKind.Dig,false,0,sequence,number,0);
                bytes[AtHead]=Crate;
            }
            cursor.receipts.Enqueue((number,bytes));
            Send(bytes,source);
            return Verdict.Applied;
        }

        Verdict Request(int source,BinaryReader reader,bool wish)
        {
            uint sequence=reader.ReadUInt32();
            int world=reader.ReadByte();
            if(world>=WorldCount) return Verdict.Malformed;
            GroundStroke stroke=default;
            GroundChange change=default;
            double x,z;
            var velocity=Vector3.zero;
            var normal=Vector3.up;
            float penetration=0,impulse=0;
            byte flags=0, heard=0;
            bool ploughed=false;
            if(wish)
            {
                ploughed=(reader.ReadByte()&15)>=(int)GroundStroke.Op.Scar;
                reader.BaseStream.Position--;
                if(ploughed) stroke=GroundStroke.Read(reader,world);
                if(ploughed ? !stroke.Valid : !(GroundChange.Read(reader,out change) && change.On(world))) return Verdict.Malformed;
                heard=reader.ReadByte();
                (x,z)=ploughed ? (stroke.east,stroke.north) : (change.X,change.Z);
            }
            else
            {
                x=reader.ReadDouble();
                z=reader.ReadDouble();
                velocity=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                normal=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                penetration=reader.ReadSingle();
                impulse=reader.ReadSingle();
                flags=reader.ReadByte();
            }
            if(sequence==0 || !Place.Valid(world,x,z) || !(velocity.sqrMagnitude<=360000f*360000f) ||
                !(normal.sqrMagnitude is >=.995f and <=1.005f) || !(penetration is >=0 and <=2) ||
                !(impulse is >=0 and <=500000) || flags>3) return Verdict.Malformed;
            var pilot=Pilot(source);
            if(pilot==null) return Verdict.Ignored;
            var cursor=Track(source);
            if(sequence<=cursor.request) return Verdict.Ignored;
            if(sequence!=cursor.request+1 && !cursor.gap) return Verdict.Malformed;
            // Bound unanswered work per seat before accepting another stroke.
            // Each judgment can also release up to four more receipts for crumbs.
            if(wish && !ploughed && cursor.receipts.Count+cursor.judging>=128) return Verdict.Malformed;
            cursor.gap=false;
            cursor.request=sequence;
            if(wish && !ploughed) return Bite(source,world,cursor,pilot,change,heard);
            var f=pilot.Frame;
            if(pilot.Aboard!=source || f.World!=world || f.InTransfer || f.Orbit) return Verdict.Ignored;
            // The accompanying pose is post-impact. Allow for hull length
            // and a short slide, including from dry land into the water.
            double size=RadiusOf(world);
            double dx=x-f.Latitude*size,dz=Math.IEEERemainder(z-f.Longitude*size,2*Math.PI*size);
            double reach=ploughed ? 160 : 42+Math.Min(200,velocity.magnitude*.12);
            if(dx*dx+dz*dz>reach*reach || !TryLand(world,x,z,out float deck,out _) ||
                Math.Abs(f.Altitude-deck)>reach) return Verdict.Ignored;
            if(!ploughed)
            {
                ImpactField.Strike(world,x,z,velocity,normal,penetration,impulse,(flags&1)!=0,(flags&2)!=0);
                return Verdict.Applied;
            }
            // Only a hull or its crew can have made it.
            if(stroke.radius>60 || stroke.depth is <0 or >80 || stroke.length>80 || stroke.swell>20) return Verdict.Ignored;
            if(ImpactField.Lay(world,stroke)!=ImpactField.Laid.Done) return Verdict.Ignored;
            game?.weather.Crash.Echo(game,world,stroke);
            return Verdict.Applied;
        }

        Verdict Bite(int source,int world,Cursor cursor,CrewPilot pilot,in GroundChange c,byte heard)
        {
            cursor.judging++;
            uint request=cursor.request;
            var kind=c.Kind;
            bool block=c.Block;
            bool fineFill=kind==GroundKind.Fill && c.Fine;
            void Reply(GroundJudge.Yield got)
            {
                if(!got.crumb) cursor.judging--;
                if(fineFill && got.refusal!=null && ++cursor.refusals==0) cursor.refusals=1;
                if(!crew.IsHost) return;
                cursors.TryGetValue(source,out var active);
                bool current=Pilot(source)!=null && active==cursor;
                if(!current && cursor.balance==null) return;
                uint number=++cursor.issued;
                // The wire sequence belongs to the seat. The journal sequence
                // belongs to the pilot even if the seat expired during judgment.
                var book=crew.GroundAccounts;
                var bytes=Write(got,cursor.hopper,kind,block,cursor.refusals,request,number,book?.Next(source)??0);
                book?.Decide(source,bytes);
                if(book?.Trail?.Broken==true) return;
                if(Pays(bytes) && (block || !GroundJudge.Dusty(got)))
                    crew.Get<CrewAttributes>().Award(source,Experience.Ore,(int)got.best);
                if(current)
                {
                    cursor.receipts.Enqueue((number,bytes));
                    if(!crew.Absent(source)) Send(bytes,source);
                }
                else if(active!=null && active!=cursor)
                {
                    active.hopper=cursor.balance.Available;
                    byte[] offer=Pays(bytes) ? active.Offer(bytes) : null;
                    if(crew.Absent(source)) return;
                    SendBalance(source,cursor.balance);
                    if(offer!=null) Send(offer,source);
                }
            }
            Verdict Reject()
            {
                GroundJudge.Reject(got=>
                {
                    if(fineFill) got.refusal=StoppedRefusal;
                    Reply(got);
                },cursor);
                return Verdict.Ignored;
            }

            if(!crew.Get<CrewGear>().For(source).CanDig(cursor.request)) return Reject();
            if(Vessel(source) is not CrewPilot deck || cursor.credit<1) return Reject();
            cursor.credit--;
            var f=deck.Frame;
            if(f.World!=world || f.InTransfer || f.Orbit || !pilot.Frame.Outside) return Reject();
            var eye=f.Rotation*(pilot.Frame.Feet+Vector3.up*1.6f);
            var place=new Unity.Mathematics.double3(f.Latitude*RadiusOf(world)+eye.x,f.Altitude+eye.y,f.Longitude*RadiusOf(world)+eye.z);
            if(!GroundTool.Allowed(c,place,cursor.hopper,world)) return Reject();
            if(!DedicatedServer && !crew.GroundAccounts.Room) return Reject();
            // The load is spent on the way, so two quick pours cannot share it.
            float load=kind==GroundKind.Fill && !c.Fine?GroundJudge.Volume(c.Radius,0):0;
            cursor.hopper-=load;
            if(cursor.balance!=null) cursor.balance.Reserved+=load;
            GroundJudge.Ask(world,new GroundChange(c,game==null ? (uint)BinarySystem.Time : GroundTool.Clock(game)),got=>
            {
                if(cursor.balance!=null)
                {
                    // Unjudged pours reserve earth only until the process stops.
                    cursor.balance.Reserved=Math.Max(0,cursor.balance.Reserved-load);
                    GroundTool.Bank(ref cursor.balance.Hopper,got);
                    cursor.hopper=cursor.balance.Available;
                }
                else
                {
                    cursor.hopper+=load;
                    GroundTool.Bank(ref cursor.hopper,got);
                }
                Reply(got);
            },()=>cursor.refusals!=0 && heard!=cursor.refusals?0:cursor.hopper,who:cursor);
            return Verdict.Applied;
        }

        internal static byte[] Write(in GroundJudge.Yield got,float hopper,GroundKind kind,bool block,byte refusals,uint request,uint number,uint decision)
        {
            using var bytes=new MemoryStream(Receipt);
            using var w=new BinaryWriter(bytes);
            w.Write((byte)(GroundChange.Version|Slip));
            w.Write(request);
            w.Write(number);
            w.Write(decision);
            w.Write((byte)((int)kind|(got.crumb?16:0)|(block && !got.crumb?32:0)));
            w.Write((byte)got.best);
            w.Write((byte)Mathf.RoundToInt(255*Mathf.Clamp01(got.grade)));
            w.Write((ushort)Mathf.Clamp(Mathf.RoundToInt(hopper*100),0,65535));
            w.Write((ushort)Mathf.Clamp(Mathf.RoundToInt((got.Volume+got.poured)*100),0,65535));
            w.Write((ushort)Mathf.Clamp(Mathf.RoundToInt(got.ore*1000),0,65535));
            w.Write(refusals);
            // Why nothing happened, in the words the host would read himself.
            w.Write(got.refusal!=null);
            if(got.refusal!=null) w.Write(Encoding.ASCII.GetBytes(got.refusal),0,Math.Min(Words,got.refusal.Length));
            return bytes.ToArray();
        }

        bool Read(BinaryReader r,int words)
        {
            uint request=r.ReadUInt32(), number=r.ReadUInt32(), decision=r.ReadUInt32();
            if(request>Submitted || number==0 || number>received+1) return false;
            byte head=r.ReadByte();
            var kind=(GroundKind)(head&15);
            var got=new GroundJudge.Yield { crumb=(head&16)!=0, best=(Matter)r.ReadByte(), grade=r.ReadByte()/255f };
            float held,moved=0;
            if(head==Crate && decision!=0)
            {
                held=r.ReadSingle();
                if(!(held>=0 && held<=GroundTool.Full)) return false;
            }
            else
            {
                held=r.ReadUInt16()*.01f;
                moved=r.ReadUInt16()*.01f;
            }
            got.ore=r.ReadUInt16()*.001f;
            byte count=r.ReadByte(), refused=r.ReadByte();
            if(kind>GroundKind.Fill || got.best>Matter.Diamond || refused>1 || refused==0 && words>0) return false;
            if(refused==1) got.refusal=Encoding.ASCII.GetString(r.ReadBytes(words));
            // Only a successful whole block can be offered without a journal number.
            if(request==0 && decision==0 && (head!=BlockDig || refused!=0 || got.best<Matter.Quartz || got.ore<=0)) return false;
            if(number<=received)
            {
                Acknowledge();
                return true;
            }
            if(kind==GroundKind.Fill) got.poured=moved;
            else got.rock=Mathf.Max(0,moved-got.ore);
            if(head==Crate)
            {
                if(request!=0)
                {
                    game.Cutter.RestoreHopper(held);
                    game.Pack.Packing.Waiting=false;
                    if(decision==0) game.Pack.Packing.Stop();
                }
                if(decision!=0) offers.Enqueue((decision,default,false,true));
            }
            else if(request==0) offers.Enqueue((decision,got,(head&32)!=0,false));
            Reconcile();
            if(request!=0 && head!=Crate)
            {
                refusals=count;
                game.Cutter.Receipt(got,held,kind,request);
                if(decision!=0) Mined=decision;
            }
            received=number;
            Acknowledge();
            return true;
        }
    }
}
