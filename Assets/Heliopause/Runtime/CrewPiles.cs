using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    internal partial struct CrewRequest
    {
        // A guest has one reserved pocket. Zero count asks for the saved answer.
        internal struct Pile
        {
            internal int Number,Seen,Count,Slot;
            internal DroppedPile Place;
            internal ItemStack Deposit;
        }
    }

    internal sealed partial class CrewHomes
    {
        internal bool ReachPile(int peer,in DroppedPile p) => p.Home==0 ||
            Ledger.Find(p.Home) is { } site && site.Anchor.World==p.Spot.World &&
            world.Ready(site) && world.Reaches(peer,site,p.Local);
    }

    // A revision names immutable contents. A moving pile keeps its id. Taking part replaces its revision too.
    internal sealed class PileBook
    {
        internal const int Capacity=3072, Range=60;
        internal enum Result : byte { Done, Gone, Full, Far, Missed }
        internal struct Receipt
        {
            internal int Number,Remainder;
            internal Result Answer;
            internal ItemStack Given;
            internal readonly void Write(BinaryWriter w)
            {
                w.Write(Number); w.Write(Remainder);
                w.Write((byte)Answer);
                CrewGear.State.Write(w,Given);
            }
            internal static Receipt Read(BinaryReader r) =>
                new() { Number=r.ReadInt32(), Remainder=r.ReadInt32(), Answer=(Result)r.ReadByte(), Given=CrewGear.State.Stack(r) };
        }
        internal sealed class Entry
        {
            internal int Id,Deck;
            internal DroppedPile Data;
            internal byte[] Packet;
            internal float Lift;
        }
        readonly Dictionary<int,Entry> piles=new();
        internal readonly Dictionary<int,Receipt> Last=new();
        int serial,records;
        internal int Changes { get; private set; }
        internal IEnumerable<Entry> All => piles.Values;

        // Perch uses a flat grid. Wrap the last north cell into the first.
        readonly Dictionary<(int world,int x,int z),List<Entry>> cells=new();
        static (int world,int x,int z) Cell(in Perch p,int dx=0,int dz=0)
        {
            double turn=2*Math.PI*OceanWorld.RadiusOf(p.World);
            int n=Math.Max(1,(int)(turn/Range));
            int z=(int)Math.Floor((p.North/turn+.5)*n);
            return (p.World,(int)Math.Floor(p.East/Range)+dx,(z+dz+n)%n);
        }
        static (int,int,int) Key(Entry e) => e.Data.Ship!=0 ? (-1,e.Deck,0) : Cell(e.Data.Spot);

        void Replace(int old,Entry next)
        {
            Changes++;
            if(old!=0)
            {
                var was=piles[old];
                var key=Key(was);
                cells[key].Remove(was);
                if(cells[key].Count==0) cells.Remove(key);
                records-=was.Data.Stacks.Length;
                piles.Remove(old);
            }
            if(next==null) return;
            piles.Add(next.Id,next);
            var cell=Key(next);
            if(!cells.TryGetValue(cell,out var list)) cells[cell]=list=new();
            list.Add(next);
            records+=next.Data.Stacks.Length;
        }

        internal static double Distance(in Perch a,in Perch b)
        {
            double x=a.East-b.East,y=a.Level-b.Level,z=a.North-b.North;
            double turn=2*Math.PI*OceanWorld.RadiusOf(a.World);
            if(Math.Abs(z)>turn*.5) z-=Math.Sign(z)*turn;
            return x*x+y*y+z*z;
        }

        internal void Around(in Perch at,double squared,List<Entry> found)
        {
            for(int x=-1;x<=1;x++) for(int z=-1;z<=1;z++)
                if(cells.TryGetValue(Cell(at,x,z),out var list))
                    foreach(var p in list) if(Distance(at,p.Data.Spot)<=squared) found.Add(p);
        }

        internal void Deck(int peer,Vector3 feet,double squared,List<Entry> found)
        {
            if(cells.TryGetValue((-1,peer,0),out var list))
                foreach(var p in list) if((feet-p.Data.Local).sqrMagnitude<=squared) found.Add(p);
        }

        readonly List<Entry> close=new();
        internal bool Find(int id,out Entry pile) => piles.TryGetValue(id,out pile);

        internal Receipt Decide(int peer,int deck,in CrewRequest.Pile q,bool reaches,out int old,out Entry next)
        {
            old=0;
            next=null;
            if(Last.TryGetValue(peer,out var prior) && q.Number<=prior.Number) return prior;
            var slip=new Receipt { Number=q.Number };
            slip.Answer=Move(deck,q,reaches,ref slip,out old,out next);
            if(slip.Answer==Result.Done)
            {
                Replace(old,next);
                if(q.Deposit.Empty && next!=null) slip.Remainder=next.Id;
            }
            Last[peer]=slip;
            return slip;
        }

        Result Move(int deck,in CrewRequest.Pile q,bool reaches,ref Receipt slip,out int old,out Entry next)
        {
            old=0;
            next=null;
            if(q.Count==0) return Result.Missed;
            if(q.Deposit.Empty && !piles.ContainsKey(q.Seen)) return Result.Gone;
            if(!reaches) return Result.Far;
            DroppedPile data;
            if(q.Deposit.Empty)
            {
                var pile=piles[q.Seen];
                data=pile.Data;
                var from=new ItemStore(1);
                from.Slots[0]=data.First;
                var hand=new ItemStore(1);
                if(!Items.Move(from,0,0,hand,0,0,q.Count)) return Result.Gone;
                slip.Given=hand.Slots[0];
                old=pile.Id;
                int skip=from.Slots[0].Empty?1:0;
                var left=new ItemStack[data.Stacks.Length-skip];
                Array.Copy(data.Stacks,skip,left,0,left.Length);
                if(skip==0) left[0]=from.Slots[0];
                if(left.Length==0) return Result.Done;
                data.Stacks=left;
                deck=pile.Deck;
            }
            else
            {
                data=q.Place;
                close.Clear();
                if(data.Ship!=0) Deck(deck,data.Local,100,close);
                else Around(data.Spot,100,close);
                Entry merge=null;
                bool blocked=false;
                foreach(var p in close)
                {
                    double d=data.Ship!=0?(data.Local-p.Data.Local).sqrMagnitude:Distance(data.Spot,p.Data.Spot);
                    var (join,clash)=DroppedPile.Spacing(data,p.Data);
                    if(d<join && data.Home==p.Data.Home && p.Data.Matches(q.Deposit)) merge=p;
                    else if(d<clash) blocked=true;
                }
                if(merge==null && blocked) return Result.Gone;
                if(merge==null && close.Count>=DroppedPile.Nearby) return Result.Full;
                if(merge!=null) data=merge.Data;
                data.Append(q.Deposit);
                if(data.Stacks.Length>DroppedPile.Capacity ||
                    records+data.Stacks.Length-(merge?.Data.Stacks.Length??0)>Capacity) return Result.Full;
                old=merge?.Id??0;
            }
            next=new Entry { Id=checked(++serial), Deck=data.Ship==0?0:deck, Data=data,
                Lift=old==0?0:piles[old].Lift };
            return Result.Done;
        }

        static void Turn(BinaryWriter w,Quaternion q)
        {
            w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w);
        }
        static Quaternion Turn(BinaryReader r) => new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());

        internal static void WritePlace(BinaryWriter w,in DroppedPile p)
        {
            w.Write((ushort)p.Ship);
            w.Write((ushort)p.Home);
            if(p.Ship==0)
            {
                var s=p.Spot;
                w.Write((byte)s.World); w.Write(s.East); w.Write(s.North); w.Write(s.Level);
                Turn(w,s.Pose);
            }
            if(p.Ship!=0 || p.Home!=0)
            {
                w.Write(p.Local.x); w.Write(p.Local.y); w.Write(p.Local.z);
                Turn(w,p.Facing);
            }
        }
        internal static DroppedPile ReadPlace(BinaryReader r)
        {
            var p=new DroppedPile { Ship=r.ReadUInt16(),Home=r.ReadUInt16() };
            if(p.Ship==0)
            {
                p.Spot=new Perch { World=r.ReadByte(),East=r.ReadDouble(),North=r.ReadDouble(),
                    Level=r.ReadSingle(),Pose=Turn(r),Floored=p.Home!=0 };
                if((uint)p.Spot.World<OceanWorld.WorldCount) p.Spot.Radius=OceanWorld.RadiusOf(p.Spot.World);
            }
            if(p.Ship!=0 || p.Home!=0)
            {
                p.Local=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                p.Facing=Turn(r);
            }
            return p;
        }
        internal static void Write(BinaryWriter w,Entry e)
        {
            w.Write(e.Id); w.Write((ushort)e.Deck);
            WritePlace(w,e.Data);
            w.Write((ushort)e.Data.Stacks.Length);
            foreach(var s in e.Data.Stacks) CrewGear.State.Write(w,s);
        }
        internal static Entry Read(BinaryReader r)
        {
            var e=new Entry { Id=r.ReadInt32(),Deck=r.ReadUInt16(),Data=ReadPlace(r) };
            int n=r.ReadUInt16();
            if(n<1 || n>DroppedPile.Capacity || e.Id<=0) throw new InvalidDataException();
            e.Data.Stacks=new ItemStack[n];
            for(int i=0;i<n;i++) e.Data.Stacks[i]=CrewGear.State.Stack(r);
            if(!DroppedPile.Valid(new[]{e.Data})) throw new InvalidDataException();
            return e;
        }

        internal string Capture()
        {
            if(Last.Count==0) return null;
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write(serial);
            w.Write(Last.Count);
            foreach(var pair in Last) { w.Write(pair.Key); pair.Value.Write(w); }
            foreach(var pile in piles.Values) Write(w,pile);
            return Convert.ToBase64String(bytes.ToArray());
        }

        internal static PileBook Restore(string saved)
        {
            var book=new PileBook();
            if(string.IsNullOrEmpty(saved)) return book;
            try
            {
                using var r=new BinaryReader(new MemoryStream(Convert.FromBase64String(saved)));
                book.serial=r.ReadInt32();
                int n=r.ReadInt32();
                if(n<1 || n>65536 || book.serial<0) return null;
                while(n-->0)
                {
                    int peer=r.ReadInt32();
                    var slip=Receipt.Read(r);
                    if(peer<0 || peer>65535 || slip.Number<=0 || !slip.Given.Valid ||
                        slip.Answer>Result.Missed || !book.Last.TryAdd(peer,slip)) return null;
                }
                while(r.BaseStream.Position<r.BaseStream.Length)
                {
                    var e=Read(r);
                    if(e.Id>book.serial || book.piles.ContainsKey(e.Id)) return null;
                    book.Replace(0,e);
                    if(book.records>Capacity) return null;
                }
                return book;
            }
            catch(Exception e) when(e is IOException or InvalidDataException or FormatException or ArgumentException) { return null; }
        }

        internal void Replay(BinaryReader r,int peer)
        {
            var slip=Receipt.Read(r);
            int old=r.ReadInt32();
            var next=r.ReadBoolean()?Read(r):null;
            if(next!=null && next.Id!=++serial || !slip.Given.Valid || slip.Number<=0) throw new InvalidDataException();
            Replace(old,next);
            Last[peer]=slip;
        }
    }

    internal sealed class CrewPiles : CrewReplica
    {
        enum Kind : byte { Ask, Answer, Show, Hide, Reset, Shift }
        readonly PileBook transient=new();
        PileBook Book => crew.GroundAccounts?.Piles??transient;
        readonly List<(int peer,PileBook.Receipt slip,int old,PileBook.Entry next)> batch=new();
        readonly HashSet<int> pending=new();
        // Capture reach and the offered slot on arrival. A disconnect while queued
        // must not change whose deck the pilot was standing on.
        internal const int Decisions=24;
        readonly Queue<(int peer,int deck,CrewRequest.Pile ask,bool allowed)> inbox=new();
        readonly Dictionary<int,View> visible=new();
        int cursor;
        System.Threading.Tasks.Task writing;
        int floor;
        bool greeted;
        int number,pocket=-1;
        ItemStack deposit,taking;
        int continueAt;
        double retry;
        internal int Settled => pocket<0?number:number-1;

        internal CrewPiles(CrewSession crew,Expedition game):base(crew,game)
        {
            game?.LoadPiles(null);
        }
        public override void Dispose() => game?.LoadPiles(null);

        internal void Save(JourneyRecord record)
        {
            record.Piles=null;
            if(crew.IsHost) record.Stay.SharedPiles=Book.Capture();
            else
            {
                record.Stay.PileSerial=number;
                record.Stay.PilePending=pocket>=0;
                record.Stay.PilePocket=pocket;
                record.Stay.PileDeposit=deposit;
            }
        }

        internal bool Restore(in StayRecord saved)
        {
            if(crew.IsHost) return false;
            number=saved.PilePending?saved.PileSerial:Math.Max(floor,saved.PileSerial);
            if(!saved.PilePending) return false;
            game.Pack.Store.Reserved=pocket=saved.PilePocket;
            deposit=saved.PileDeposit;
            retry=0;
            return true;
        }

        static byte[] Message(Kind kind,Action<BinaryWriter> write=null)
        {
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write((byte)kind);
            write?.Invoke(w);
            return bytes.ToArray();
        }

        internal bool Drop(int slot,int count,DroppedPile place,out string reason)
        {
            reason="Move it into your pack first";
            if((uint)slot>=Inventory.SlotCount || game.Pack.Crated(slot,out _,out _)) return false;
            if(!Ready(out reason)) return false;
            continueAt=0;
            if(!crew.IsHost) crew.Get<CrewGear>().Tick(0,true);
            if(!game.Pack.LiftToGround(game,slot,count,out var stack,out reason)) return false;
            return Ask(new CrewRequest.Pile { Slot=slot,Count=count,Place=place,Deposit=stack },out reason);
        }

        internal void Take(int id,ItemStack first,bool more=false)
        {
            continueAt=0;
            if(!Ready(out var reason)) { game.CrewNotice(reason); return; }
            var pack=game.Pack.Store;
            int slot=pack.Room(first.Item,Inventory.BeltSize);
            if(slot>=0 && !pack.Takes(slot,first.Item)) slot=pack.Free(first.Item,Inventory.BeltSize);
            if(slot<0 || Outfits.Is(first.Item) && pack.Fits(first.Item)<2) { if(!more) game.PileFull(first.Item); return; }
            taking=first;
            int count=Items.Of(first.Item).Limit-pack.Slots[slot].Count;
            if(!Ask(new CrewRequest.Pile { Slot=slot,Count=count,Seen=id },out reason)) game.CrewNotice(reason);
        }

        bool Ready(out string reason)
        {
            reason="Wait for the last move";
            return (crew.IsHost || greeted) && pocket<0 && game.Pack.Store.Reserved<0 && !crew.Returning && !crew.RestoringFlight && !game.Boarding;
        }

        bool Ask(CrewRequest.Pile q,out string reason)
        {
            reason=null;
            int peer=crew.LocalPeer;
            if(crew.IsHost && Book.Last.TryGetValue(peer,out var prior)) number=prior.Number;
            q.Number=++number;
            game.Pack.Store.Reserved=pocket=q.Slot;
            deposit=q.Deposit;
            game.Pack.Recount();
            if(crew.IsHost)
            {
                var slip=Book.Decide(peer,crew.Me.Aboard,q,CanMove(peer,q),out _,out _);
                crew.FreightChanged();
                reason=Finish(slip);
                return reason==null;
            }
            // Save the empty pocket and its refund before the host can spend it.
            if(!crew.KeepTip())
            {
                Finish(new PileBook.Receipt { Answer=PileBook.Result.Missed });
                number--;
                reason="Could not save the move";
                return false;
            }
            retry=Time.unscaledTimeAsDouble+CrewRequest.Patience;
            Send(Message(Kind.Ask,w=>
            {
                w.Write(q.Number); w.Write((byte)q.Count); w.Write((byte)q.Slot); w.Write(q.Seen);
                if(q.Seen==0) { PileBook.WritePlace(w,q.Place); CrewGear.State.Write(w,q.Deposit); }
            }),0);
            return true;
        }

        string Finish(PileBook.Receipt slip)
        {
            bool ok=slip.Answer==PileBook.Result.Done;
            var stack=ok?slip.Given:deposit;
            var pack=game.Pack.Store;
            if(!stack.Empty)
            {
                ref var target=ref pack.Slots[pocket];
                if(target.Empty) target=stack;
                else
                {
                    if(target.Item!=stack.Item || target.Count+stack.Count>Items.Of(stack.Item).Limit)
                        return "Make room in your pack";
                    target.Count+=stack.Count;
                    target.Charge+=stack.Charge;
                }
                pack.Revision++;
                if(ok)
                {
                    game.ShowPickup(stack,stack.Count);
                    if(!taking.Empty) continueAt=slip.Remainder;
                }
            }
            deposit=default;
            pack.Reserved=pocket=-1;
            game.Pack.Recount();
            return slip.Answer switch {
                PileBook.Result.Done=>null, PileBook.Result.Full=>"Too many items here",
                PileBook.Result.Gone=>"That pile has changed", PileBook.Result.Far=>"Move closer",
                _=>"Move interrupted. Try again."
            };
        }

        static bool Feet(CrewPilot pilot,CrewPilot ship,out Perch at)
        {
            at=default;
            if(ship==null || ship.Frame.Orbit || !CrewCoordinates.Valid(ship.Frame)) return false;
            var f=ship.Frame;
            var d=f.Rotation.normalized*pilot.Frame.Feet;
            double r=OceanWorld.RadiusOf(f.World);
            at=new Perch { World=f.World,East=f.Latitude*r+d.x,
                North=Math.IEEERemainder(f.Longitude*r+d.z,2*Math.PI*r), Level=(float)f.Altitude+d.y };
            return true;
        }

        bool CanMove(int peer,CrewRequest.Pile q)
        {
            var actor=Pilot(peer);
            var ship=Vessel(peer);
            if(actor==null || ship==null || actor.Frame.Lost || actor.Frame.Seated || actor.Frame.Floating) return false;
            var p=q.Place;
            if(q.Seen!=0)
            {
                if(!Book.Find(q.Seen,out var e) || e.Data.Ship!=0 && e.Deck!=actor.Aboard) return false;
                p=e.Data;
            }
            else if(peer!=crew.LocalPeer)
            {
                var state=crew.Get<CrewGear>().For(peer);
                if(state[q.Slot]!=q.Deposit.Item) return false;
                var s=state.Pack[q.Slot];
                if(s.Count<q.Count || s.Level!=q.Deposit.Level || s.Mode!=q.Deposit.Mode ||
                    Math.Abs(s.Charge*q.Count/s.Count-q.Deposit.Charge)>1e-6 &&
                    s.Item is not (Inventory.Tool.Cartridge or Inventory.Tool.Foam)) return false;
            }
            if(p.Ship!=0)
            {
                var at=p.Local;
                if(q.Seen!=0 && Book.Find(q.Seen,out var seen)) at+=Vector3.up*seen.Lift;
                return ship.Ship==p.Ship && (actor.Frame.Feet-at).sqrMagnitude<=9;
            }
            return Feet(actor,ship,out var feet) && feet.World==p.Spot.World && PileBook.Distance(feet,p.Spot)<=9 &&
                crew.Get<CrewHomes>().ReachPile(peer,p);
        }

        void Answer(int peer,PileBook.Receipt slip) => Send(Message(Kind.Answer,slip.Write),peer);

        internal override Verdict Receive(int source,BinaryReader r)
        {
            var kind=(Kind)r.ReadByte();
            if(crew.IsHost)
            {
                if(kind!=Kind.Ask) return Verdict.Malformed;
                var q=new CrewRequest.Pile { Number=r.ReadInt32(),Count=r.ReadByte() };
                if(q.Number<=0) return Verdict.Malformed;
                if(q.Count>0)
                {
                    q.Slot=r.ReadByte();
                    q.Seen=r.ReadInt32();
                    if(q.Slot>=ItemStore.Pack || q.Seen<0) return Verdict.Malformed;
                    if(q.Seen==0)
                    {
                        q.Place=PileBook.ReadPlace(r);
                        q.Deposit=CrewGear.State.Stack(r);
                        var test=q.Place;
                        test.Stacks=new[]{q.Deposit};
                        if(q.Deposit.Count!=q.Count || !DroppedPile.Valid(new[]{test})) return Verdict.Malformed;
                    }
                }
                if(r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
                if(pending.Contains(source)) return Verdict.Ignored;
                if(Book.Last.TryGetValue(source,out var last) && last.Number>=q.Number)
                {
                    if(last.Number==q.Number) Answer(source,last);
                    return Verdict.Ignored;
                }
                pending.Add(source);
                inbox.Enqueue((source,Pilot(source).Aboard,q,q.Count>0 && CanMove(source,q)));
                return Verdict.Applied;
            }
            if(source!=0) return Verdict.Malformed;
            switch(kind)
            {
                case Kind.Reset:
                    floor=r.ReadInt32();
                    if(pocket<0) number=Math.Max(number,floor);
                    greeted=true;
                    game.LoadPiles(null);
                    break;
                case Kind.Hide: game.HidePile(r.ReadInt32()); break;
                case Kind.Shift:
                    int id=r.ReadInt32();
                    var deck=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    float lift=r.ReadSingle();
                    if(!(deck.sqrMagnitude<1e6f && lift>=0 && lift<=1.8f)) return Verdict.Malformed;
                    game.ShiftPile(id,deck,lift);
                    break;
                case Kind.Show:
                    try { game.ShowPile(PileBook.Read(r)); }
                    catch(InvalidDataException) { return Verdict.Malformed; }
                    break;
                case Kind.Answer:
                    var slip=PileBook.Receipt.Read(r);
                    if(!slip.Given.Valid || slip.Answer>PileBook.Result.Missed) return Verdict.Malformed;
                    if(pocket>=0 && slip.Number==number)
                    {
                        string reason=Finish(slip);
                        if(reason!=null) game.CrewNotice(reason);
                        crew.FreightChanged();
                    }
                    break;
                default: return Verdict.Malformed;
            }
            return Verdict.Applied;
        }

        internal override void Joined(int peer)
        {
            visible.Remove(peer);
            Book.Last.TryGetValue(peer,out var last);
            Send(Message(Kind.Reset,w=>w.Write(last.Number)),peer);
        }
        internal override void Left(int peer) => visible.Remove(peer);

        // Coalesce motion between network ticks. Neither a pickup receipt nor
        // the cached stack packet needs to be sent again for a change of pose.
        readonly HashSet<int> shifted=new();
        internal void Shift(int id,Vector3 deck,float lift)
        {
            if(!crew.IsHost || !Book.Find(id,out var e)) return;
            e.Data.Local=deck;
            e.Lift=lift;
            e.Packet=null;
            shifted.Add(id);
        }

        void SendPosition(int peer,PileBook.Entry e) => Send(Message(Kind.Shift,w=>
        {
            var deck=e.Data.Local;
            w.Write(e.Id);
            w.Write(deck.x); w.Write(deck.y); w.Write(deck.z); w.Write(e.Lift);
        }),peer);

        internal override void Tick(float dt,bool publish)
        {
            if(crew.RestoringFlight) return;
            if(continueAt!=0 && !crew.Returning && !game.Boarding)
                Take(continueAt,taking,true);
            if(!publish && inbox.Count==0 && batch.Count==0) return;
            double now=Time.unscaledTimeAsDouble;
            if(!crew.IsHost)
            {
                if(pocket>=0 && now>=retry)
                {
                    Send(Message(Kind.Ask,w=>{ w.Write(number); w.Write((byte)0); }),0);
                    retry=now+CrewRequest.Patience;
                }
                return;
            }
            if(publish && shifted.Count>0)
            {
                foreach(int id in shifted)
                    if(Book.Find(id,out var e))
                        foreach(var pair in visible)
                            if(pair.Key!=crew.LocalPeer && pair.Value.Sees(id)) SendPosition(pair.Key,e);
                shifted.Clear();
            }
            while(writing==null && batch.Count<Decisions && inbox.TryDequeue(out var move))
            {
                var slip=Book.Decide(move.peer,move.deck,move.ask,move.allowed,out int old,out var next);
                batch.Add((move.peer,slip,old,next));
            }
            if(batch.Count>0)
            {
                // Publish only after both halves are durable. One flush for the tick.
                if(game==null)
                {
                    writing??=crew.GroundAccounts?.CommitPiles(batch);
                    if(writing is { IsCompleted:false }) return;
                    writing?.GetAwaiter().GetResult();
                    writing=null;
                }
                else if(!crew.KeepTip()) return;
                foreach(var change in batch)
                {
                    pending.Remove(change.peer);
                    if(Pilot(change.peer)!=null) Answer(change.peer,change.slip);
                }
                batch.Clear();
            }
        }

        // Phase over frames even when many pilots arrive together. Cache one encoded
        // packet per revision, shared by every listener including late arrivals.
        internal const int Listeners=24, Updates=32;
        internal static byte[] Show(CrewPiles channel,PileBook.Entry e) =>
            e.Packet??=CrewSession.PackReplica(channel,0,Message(Kind.Show,w=>PileBook.Write(w,e)));

        internal sealed class View
        {
            readonly HashSet<int> seen=new();
            internal bool Sees(int id) => seen.Contains(id);
            readonly List<PileBook.Entry> found=new();
            readonly List<int> gone=new();
            int changes=-1,aboard,index;
            Perch origin;
            Vector3 position;
            bool onGround;

            internal void Refresh(PileBook book,bool ground,Perch at,int deck,Vector3 feet,
                Action<PileBook.Entry> show,Action<int> hide)
            {
                if(changes!=book.Changes || aboard!=deck || onGround!=ground ||
                    (feet-position).sqrMagnitude>1 || ground &&
                    (at.World!=origin.World || PileBook.Distance(at,origin)>1))
                {
                    changes=book.Changes;
                    aboard=deck;
                    origin=at;
                    position=feet;
                    onGround=ground;
                    found.Clear();
                    index=0;
                    const double r2=PileBook.Range*PileBook.Range;
                    if(ground) book.Around(at,r2,found);
                    book.Deck(deck,feet,r2,found);
                    gone.Clear();
                    foreach(int id in seen)
                        if(!book.Find(id,out var e) || (e.Data.Ship!=0 ?
                            e.Deck!=deck || (e.Data.Local-feet).sqrMagnitude>r2 :
                            !ground || at.World!=e.Data.Spot.World || PileBook.Distance(at,e.Data.Spot)>r2))
                            gone.Add(id);
                }
                int budget=Updates;
                while(gone.Count>0)
                {
                    int i=gone.Count-1,id=gone[i];
                    gone.RemoveAt(i);
                    seen.Remove(id);
                    hide(id);
                    if(--budget==0) return;
                }
                while(index<found.Count)
                {
                    var e=found[index++];
                    if(!seen.Add(e.Id)) continue;
                    show(e);
                    if(--budget==0) return;
                }
            }
        }

        internal void Survey()
        {
            if(!crew.IsHost || crew.RestoringFlight || batch.Count>0) return;
            var pilots=crew.Pilots;
            for(int i=0;i<Math.Min(Listeners,pilots.Length);i++)
            {
                if(cursor>=pilots.Length) cursor=0;
                var pilot=pilots[cursor++];
                if(!pilot.Heard || pilot.Away) continue;
                int peer=pilot.Peer;
                bool ground=Feet(pilot,Vessel(peer),out var at);
                if(!visible.TryGetValue(peer,out var view)) visible[peer]=view=new();
                view.Refresh(Book,ground,at,pilot.Aboard,pilot.Frame.Feet,
                    e=>{
                        if(peer==crew.LocalPeer) game.ShowPile(e);
                        else
                        {
                            crew.QueueGuest(peer,Show(this,e),true);
                            if(e.Lift>0) SendPosition(peer,e);
                        }
                    },
                    id=>{
                        if(peer==crew.LocalPeer) game.HidePile(id);
                        else Send(Message(Kind.Hide,w=>w.Write(id)),peer);
                    });
            }
        }
    }
}
