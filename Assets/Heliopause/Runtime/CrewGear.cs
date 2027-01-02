using System;
using System.Collections.Generic;
using System.IO;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Personal equipment follows the pilot, even while the flight frame
    // belongs to another ship. A packet never chooses whose gear it changes.
    internal sealed class CrewGear : CrewReplica
    {
        enum Kind : byte { Update, Begin, Resume }
        internal struct State
        {
            public ItemStack[] Pack;
            // The orders that the host has still to settle in this pack, or zero.
            internal int Building, Dipping, PaidPrint;
            internal bool BuyingPrint;
            // The last durable ore award in this pack, the lumps still on their way
            // to a store and the part of the next one that is already cut.
            internal long LastHold;
            internal uint Mined;
            internal int PileSerial;
            internal bool CrateReady;
            internal float Seam;
            internal GroundJudge.Sample[] Cuts;
            internal ItemStack[] Pending;
            // Shipment.Hold replaces the array on every change. Keep that exact
            // version with the pack until a save holds the award at its destination.
            internal (string id,ItemStack[] lumps)[] Boxes;

            internal void CaptureBoxes(CourierManifest cargo)
            {
                List<(string,ItemStack[])> boxes=null;
                for(int i=0;i<cargo.Capacity;i++)
                    if(cargo[i] is { Kind:FreightKind.Ore } box)
                        (boxes??=new()).Add((box.Id,box.Lumps??Array.Empty<ItemStack>()));
                Boxes=boxes?.ToArray();
            }

            readonly bool SameBoxes(in State other)
            {
                if(Boxes==other.Boxes) return true;
                if(Boxes==null || other.Boxes==null || Boxes.Length!=other.Boxes.Length) return false;
                for(int i=0;i<Boxes.Length;i++)
                {
                    var a=Boxes[i];
                    var b=other.Boxes[i];
                    if(a.id!=b.id || a.lumps.Length!=b.lumps.Length) return false;
                    if(a.lumps==b.lumps) continue;
                    for(int j=0;j<a.lumps.Length;j++)
                        if(a.lumps[j].Item!=b.lumps[j].Item || a.lumps[j].Count!=b.lumps[j].Count ||
                            a.lumps[j].Charge!=b.lumps[j].Charge) return false;
                }
                return true;
            }
            internal uint PendingReport;
            // Ore that a checkpoint can hold too. The number tells which is later.
            internal readonly bool Numbered => Pending is { Length:>0 } || Boxes is { Length:>0 };
            // Last terrain request made before this selection, even if he switched back to Dig.
            internal uint BeforeSelection;
            // Host only. Returning to Build cannot revive the same pending edit.
            internal bool BuildCancelled;
            internal readonly bool CanUnpack => !BuildCancelled && !OnBack && Held==Tool.Fitting;
            internal readonly bool CanBuild => !BuildCancelled && !OnBack && Held==Tool.Builder;
            public byte Selected;
            public Tool Equipped,Held;
            public double Suit;
            public bool FirstIron,FirstGraphite,Scoped,OnSuit,Refilling,OnBack,VisorNeeded;
            public Outfit Outfit;
            public readonly Tool this[int i] => Pack!=null && (uint)i<(uint)Pack.Length?Pack[i].Item:Tool.None;

            internal readonly ClawFit Fit => this[Selected]==Tool.Grip?Pack[Selected].Fit:ClawFit.Original;

            internal readonly GripMode Mode
            {
                get
                {
                    int slot=Inventory.GripSlot(Pack,Selected);
                    return slot<0?default:Pack[slot].Mode;
                }
            }

            internal readonly bool CanDig(uint request) => request>BeforeSelection && !OnBack &&
                (Held==Tool.Mover || Held==Tool.Grip && this[Selected]==Tool.Grip && Mode==GripMode.Dig);

            public readonly double Reserve
            {
                get
                {
                    double sum=0;
                    if(Pack!=null) foreach(var s in Pack) if(s.Item==Tool.Cartridge) sum+=s.Charge;
                    return sum;
                }
            }
            public readonly int Bottles
            {
                get
                {
                    int n=0;
                    if(Pack!=null) foreach(var s in Pack) if(s.Item==Tool.Cartridge) n++;
                    return n;
                }
            }

            public readonly bool Valid
            {
                get
                {
                    if(Equipped==Tool.Fitting && (Selected>=Inventory.BeltSize || this[Selected]!=Tool.Fitting)) return false;
                    if(Selected>=Inventory.SlotCount || !Outfits.Known(Outfit) || !(Suit>=0 && Suit<=Outfits.Of(Outfit).Tank) || OnSuit && !Outfits.Suited(Outfit) || OnSuit && Refilling ||
                        !ItemStore.Valid(Pack,ItemStore.Pack) || !(Seam is >=0 and <1) ||
                        Pending!=null && (Pending.Length>255 || Array.Exists(Pending,s=>!Stuff.IsOre(s.Item) || !s.Valid)) || Equipped==Tool.Cartridge || Equipped!=Tool.None && !Items.Known(Equipped) ||
                        Held!=Tool.None && Held!=Tool.Cartridge && Held!=Equipped ||
                        Scoped && Held!=Tool.Monocular && !(Held==Tool.Grip && Mode==GripMode.Look)) return false;
                    long belt=1;
                    for(int i=0;i<Inventory.BeltSize;i++) if(!Stuff.Loose(Pack[i].Item)) belt|=1L<<(int)Pack[i].Item;
                    return !Stuff.Loose(Equipped) && (belt&(1L<<(int)Equipped))!=0 && (belt&(1L<<(int)Held))!=0;
                }
            }

            public readonly bool Same(in State other,bool air=true)
            {
                if(Pack==null || other.Pack==null || FirstIron!=other.FirstIron || FirstGraphite!=other.FirstGraphite || Outfit!=other.Outfit || Selected!=other.Selected || Held!=other.Held || OnBack!=other.OnBack || Scoped!=other.Scoped || Equipped!=other.Equipped ||
                    VisorNeeded!=other.VisorNeeded || OnSuit!=other.OnSuit || Refilling!=other.Refilling || air && Suit!=other.Suit) return false;
                for(int i=0;i<Pack.Length;i++)
                    if(Pack[i].Item!=other.Pack[i].Item || Pack[i].Count!=other.Pack[i].Count ||
                        Pack[i].Mode!=other.Pack[i].Mode || Pack[i].Level!=other.Pack[i].Level ||
                        (air || Pack[i].Item is not (Tool.Cartridge or Tool.Foam)) && Pack[i].Charge!=other.Pack[i].Charge) return false;
                return true;
            }

            // The air in a suit and in its bottles changes every tick. Others need
            // to know that the tank fills or drains, and its level only for a
            // pilot who loses the connection and comes back. The captain's
            // machine closes the door on a guest who runs out of it.
            public readonly bool LowAir(int breathing) =>
                Suit/PilotEffects.AirRate(breathing,0)<Spacewalk.Recall(Outfit);

            public readonly bool News(in State told,double since,int breathing=0)
            {
                if(CrateReady!=told.CrateReady || LastHold!=told.LastHold || PileSerial!=told.PileSerial || Mined!=told.Mined || Seam!=told.Seam || !SameBoxes(told) || !Same(told,false) || LowAir(breathing)!=told.LowAir(breathing)) return true;
                bool turned=Suit>told.Suit!=told.Filling && Suit!=told.Suit;
                return (Suit!=told.Suit || Reserve!=told.Reserve) && (turned || since>=AirEvery);
            }
            // Kept by the owner only.
            internal bool Filling;

            // Only filled slots travel. Most of a pack is empty.
            public readonly void Write(BinaryWriter writer)
            {
                // The belt and pack use 32 slots. Keep pickup history even if the ore was spent.
                // The third outfit bit shares the selection byte above the 32 slots.
                writer.Write((byte)(Selected|(LastHold!=0?64:0)|((int)Outfit&4)<<3|(FirstGraphite?128:0)));
                if(LastHold!=0) writer.Write(LastHold);
                writer.Write((byte)Equipped);
                writer.Write((byte)Held);
                writer.Write((byte)((Scoped?1:0)|(OnSuit?2:0)|(Refilling?4:0)|((int)Outfit&3)<<3|(OnBack?32:0)|(VisorNeeded?64:0)|(FirstIron?128:0)));
                writer.Write(Suit);
                writer.Write(Mined);
                writer.Write(PileSerial);
                writer.Write(Seam);
                WriteCuts(writer,Cuts);
                writer.Write((byte)(Pending?.Length??0));
                writer.Write((byte)(Boxes?.Length??0));
                if(Numbered) writer.Write(PendingReport);
                if(Pending!=null) foreach(var s in Pending) Write(writer,s);
                if(Boxes!=null) foreach(var box in Boxes)
                {
                    writer.Write(Guid.ParseExact(box.id,"N").ToByteArray());
                    writer.Write((byte)box.lumps.Length);
                    foreach(var lump in box.lumps) Write(writer,lump);
                }
                int filled=0;
                foreach(var s in Pack) if(!s.Empty) filled++;
                // At most 32 occupied slots. The high bit carries a crate awaiting space.
                writer.Write((byte)(filled|(CrateReady?128:0)));
                for(int i=0;i<Pack.Length;i++)
                {
                    if(Pack[i].Empty) continue;
                    writer.Write((byte)i);
                    Write(writer,Pack[i]);
                }
            }

            // Only unfinished minerals travel. Air ends the list.
            internal static void WriteCuts(BinaryWriter writer,GroundJudge.Sample[] cuts)
            {
                for(int i=(int)Matter.Quartz;i<(cuts?.Length??0);i++)
                {
                    if(cuts[i].volume<=0) continue;
                    writer.Write((byte)i);
                    writer.Write(cuts[i].volume);
                    writer.Write(cuts[i].assay);
                }
                writer.Write((byte)0);
            }

            internal static bool ReadCuts(BinaryReader reader,out GroundJudge.Sample[] cuts)
            {
                cuts=null;
                int last=(int)Matter.Quartz-1;
                for(int i=reader.ReadByte();i!=0;i=reader.ReadByte())
                {
                    if(i<=last || i>(int)Matter.Diamond) return false;
                    last=i;
                    cuts??=new GroundJudge.Sample[(int)Matter.Diamond+1];
                    cuts[i]=new GroundJudge.Sample { volume=reader.ReadDouble(), assay=reader.ReadDouble() };
                    if(!Crafting.ValidCut(cuts[i])) return false;
                }
                return true;
            }

            internal static void Write(BinaryWriter writer,in ItemStack stack)
            {
                writer.Write((byte)stack.Item);
                writer.Write(stack.Count);
                if(stack.Item==Tool.Grip) writer.Write((byte)((int)stack.Mode | (int)stack.Fit<<2 | (stack.Level?128:0)));
                if(Items.Charged(stack.Item)) writer.Write(stack.Charge);
            }
            internal static ItemStack Stack(BinaryReader reader)
            {
                var stack=new ItemStack { Item=(Tool)reader.ReadByte(), Count=reader.ReadByte() };
                if(stack.Item==Tool.Grip)
                {
                    byte settings=reader.ReadByte();
                    stack.Mode=(GripMode)(settings&3);
                    stack.Charge=(settings&127)>>2;
                    if(stack.Mode==GripMode.LegacyBuild) stack.Mode=GripMode.Dig;
                    stack.Level=(settings&128)!=0;
                }
                if(Items.Charged(stack.Item)) stack.Charge=reader.ReadDouble();
                return stack;
            }

            public static bool Read(BinaryReader reader,out State state)
            {
                state=default;
                byte selection=reader.ReadByte();
                if((selection&64)!=0 && (state.LastHold=reader.ReadInt64())<=0) return false;
                state.Selected=(byte)(selection&31);
                state.FirstGraphite=(selection&128)!=0;
                state.Equipped=(Tool)reader.ReadByte();
                state.Held=(Tool)reader.ReadByte();
                byte flags=reader.ReadByte();
                state.Scoped=(flags&1)!=0;
                state.OnSuit=(flags&2)!=0;
                state.Refilling=(flags&4)!=0;
                state.VisorNeeded=(flags&64)!=0;
                state.FirstIron=(flags&128)!=0;
                state.OnBack=(flags&32)!=0;
                state.Outfit=(Outfit)(((flags>>3)&3)|((selection>>3)&4));
                state.Suit=reader.ReadDouble();
                state.Mined=reader.ReadUInt32();
                state.PileSerial=reader.ReadInt32();
                state.Seam=reader.ReadSingle();
                if(!ReadCuts(reader,out state.Cuts)) return false;
                int pending=reader.ReadByte(), count=reader.ReadByte();
                if(count>CourierManifest.Limit) return false;
                if(pending+count>0) state.PendingReport=reader.ReadUInt32();
                if(pending>0) state.Pending=new ItemStack[pending];
                for(int i=0;i<pending;i++) state.Pending[i]=Stack(reader);
                if(count>0)
                {
                    state.Boxes=new (string,ItemStack[])[count];
                    var seen=new HashSet<string>();
                    for(int i=0;i<count;i++)
                    {
                        var bytes=reader.ReadBytes(16);
                        if(bytes.Length!=16) return false;
                        string id=new Guid(bytes).ToString("N");
                        int n=reader.ReadByte();
                        if(!seen.Add(id) || n>8) return false;
                        var lumps=new ItemStack[n];
                        int filled=0;
                        for(int j=0;j<n;j++)
                        {
                            var lump=lumps[j]=Stack(reader);
                            if(!Stuff.IsOre(lump.Item) || !lump.Valid || lump.Empty) return false;
                            filled+=lump.Count;
                        }
                        if(filled>Shipment.Most) return false;
                        state.Boxes[i]=(id,lumps);
                    }
                }
                state.Pack=new ItemStack[ItemStore.Pack];
                int last=-1;
                byte slots=reader.ReadByte();
                state.CrateReady=(slots&128)!=0;
                for(int n=slots&127;n>0;n--)
                {
                    int slot=reader.ReadByte();
                    // In order and once each, so no slot is written twice.
                    if(slot<=last || slot>=state.Pack.Length) return false;
                    last=slot;
                    state.Pack[slot]=Stack(reader);
                    if(state.Pack[slot].Empty) return false;
                }
                return state.Valid && reader.BaseStream.Position==reader.BaseStream.Length;
            }
        }

        readonly Dictionary<int,State> active=new();
        // Bound session memory, even if a host cycles through many guests.
        internal const int Retained=320;
        const double AirEvery=10;
        // By pilot number. Only the secret that earned a number can return to
        // it, so nobody can collect someone else's pack.
        readonly Dictionary<int,State> departed=new();
        readonly Queue<int> order=new();
        bool ready;
        internal bool Ready => ready;
        double retryStow;
        ItemStack[] waiting;
        int? triedStores;
        // Last published flight or box covered by the next guest checkpoint.
        internal uint PendingReport { get; private set; }
        // Everything a save has to hold beside the pack. Equal lumps share a stack.
        internal ItemStack[] Pending()
        {
            var all=new List<ItemStack>();
            game.Goods.Flight.Pending(all);
            return Pile(all);
        }
        internal void Owe(List<ItemStack> ore)
        {
            waiting=Pile(ore);
            triedStores=null;
        }
        ItemStack[] Pile(List<ItemStack> ore)
        {
            var all=new List<ItemStack>(waiting??Array.Empty<ItemStack>());
            foreach(var one in ore)
            {
                int at=all.FindIndex(s=>s.Item==one.Item && s.Count+one.Count<=Stuff.Lumps);
                if(at<0) { all.Add(one); continue; }
                var stack=all[at];
                stack.Count+=one.Count;
                stack.Charge+=one.Charge;
                all[at]=stack;
            }
            return all.Count==0?null:all.ToArray();
        }
        // The host remembers settled orders even if their replies never arrived.
        internal State Kept { get; private set; }
        State told;
        double toldAt=double.NegativeInfinity;

        internal CrewGear(CrewSession crew,Expedition game):base(crew,game) => ready=crew.IsHost;

        // Somebody we have heard nothing from yet keeps the visor shut.
        internal bool Sealed(int peer) => !active.TryGetValue(peer,out var gear) || gear.VisorNeeded;
        // Until a pilot has said what he wears, he wears what everybody starts in.
        internal Outfit Worn(int peer) => active.TryGetValue(peer,out var gear)?gear.Outfit:Outfit.Field;
        internal void SpentTool(int peer)
        {
            var gear=active[peer];
            gear.Held=gear.Equipped=Tool.None;
            active[peer]=gear;
        }

        internal State For(int peer) => active.TryGetValue(peer,out var gear)?gear:default;

        internal static byte[] EncodeUpdate(in State state,(int order,int kg) overflow=default) =>
            Encode(Kind.Update,state,overflow);

        static byte[] Encode(Kind kind,in State state,(int order,int kg) overflow=default)
        {
            using var data=new MemoryStream(48);
            using var writer=new BinaryWriter(data);
            writer.Write((byte)kind);
            if(kind==Kind.Update)
            {
                writer.Write(state.BeforeSelection);
                writer.Write(state.Building);
                writer.Write(state.BuyingPrint);
                writer.Write(state.PaidPrint);
                writer.Write(state.Dipping);
                writer.Write((ushort)overflow.kg);
                if(overflow.kg>0) writer.Write(overflow.order);
            }
            state.Write(writer);
            return data.ToArray();
        }

        // A gear update can outlive this process. Only drop the host's
        // pending copy once the guest has committed the matching ship stores.
        internal bool StowWaiting(ItemStore ship,Func<bool> commit)
        {
            var pending=waiting;
            var before=(ItemStack[])ship.Slots.Clone();
            int revision=ship.Revision;
            waiting=Stow(pending,ship);
            if(ship.Revision==revision || commit()) return true;
            waiting=pending;
            ship.Load(before);
            return false;
        }

        internal override void Tick(float dt,bool publish)
        {
            if(!ready || !publish || crew.RestoringFlight) return;
            if(waiting is { Length:>0 } && !crew.Visiting && triedStores!=game.Stores.Revision &&
                UnityEngine.Time.unscaledTimeAsDouble>=retryStow)
            {
                if(StowWaiting(game.Stores,crew.KeepStow)) triedStores=game.Stores.Revision;
                else retryStow=UnityEngine.Time.unscaledTimeAsDouble+20;
            }
            var state=game.Pack.CaptureGear(game);
            state.PileSerial=crew.Get<CrewPiles>().Settled;
            if(!state.Valid) return;
            if(!crew.IsHost) (state.Mined,state.Seam,state.Pending)=(crew.Get<CrewTerrain>().Mined,game.Goods.Seam,Pending());
            if(!crew.IsHost && !crew.OreOnDisk(state.Mined)) state.CaptureBoxes(game.Manifest);
            var homes=crew.Get<CrewHomes>();
            state.LastHold=crew.Get<CrewMakers>().LastHold;
            state.Building=homes.Building;
            state.BuyingPrint=homes.BuyingPrint;
            state.PaidPrint=homes.PaidPrint;
            state.Dipping=crew.Get<CrewWells>().OilOrder;
            bool changed=state.Held!=told.Held || state.Held==Tool.Grip &&
                (state.Selected!=told.Selected || state.Mode!=told.Mode || state.Fit!=told.Fit);
            state.BeforeSelection=changed?crew.Get<CrewTerrain>().Submitted:told.BeforeSelection;
            active[crew.LocalPeer]=state;
            double now=UnityEngine.Time.unscaledTimeAsDouble;
            if(state.Building==told.Building && state.PaidPrint==told.PaidPrint && state.Dipping==told.Dipping && !state.News(told,now-toldAt,game.PilotRanks().breathing)) return;
            state.Filling=state.Suit>told.Suit;
            if(!crew.IsHost) state.Cuts=game.Goods.Cuts;
            if(state.Numbered) state.PendingReport=++PendingReport;
            told=state;
            toldAt=now;
            Send(EncodeUpdate(state,homes.Overflow));
        }

        internal override void Joined(int peer)
        {
            if(Pilot(peer)==null) return;
            // Clients wait for this targeted answer before publishing. Their
            // freshly created belt cannot overwrite a returning pilot's pack.
            // An unanswered print has a temporary pack. The captain's save
            // contains either the refunded bars or the completed payment.
            // A reserved seat still has live gear, even if this pilot also
            // left and came back earlier in the same session.
            if((active.TryGetValue(peer,out var saved) || departed.TryGetValue(peer,out saved)) && !saved.BuyingPrint)
            {
                active[peer]=saved;
                crew.Publish(this,crew.Endpoint,Encode(Kind.Resume,saved),peer);
            }
            else crew.Publish(this,crew.Endpoint,new[]{(byte)Kind.Begin},peer);
        }

        // A checkpoint may still contain material spent since the last autosave.
        internal void Return(JourneyRecord data)
        {
            PendingReport=Math.Max(PendingReport,data.Stay.PendingReport);
            uint mined=data.Stay.Miner==crew.LocalPeer?data.Stay.Mined:0;
            // A pending move needs the exact saved pocket for its refund or withdrawal.
            if(data.Stay.PilePending || data.Stay.PileSerial>Kept.PileSerial) Kept=default;
            bool pocket=data.Stay.PilePending || data.Stay.LastHold>Kept.LastHold || data.Stay.LockerOrder!=0 || data.Stay.PrinterOrder.Number!=0;
            // The awards, the lumps on their way and the pack come from one source.
            // With parts of both an award would count twice or not at all.
            if(Kept.Pack!=null && !pocket && !Superseded(Kept,data,mined))
            {
                // At an equal award too. The checkpoint may hold the lump in the air.
                if(Kept.Boxes!=null)
                {
                    // JourneyRecord.Copy is shallow. Leave the committed checkpoint intact.
                    data.Cargo=(Shipment[])data.Cargo.Clone();
                    foreach(var box in Kept.Boxes)
                    {
                        int i=Array.FindIndex(data.Cargo,c=>c.Kind==FreightKind.Ore && c.Id==box.id);
                        if(i<0)
                        {
                            // The box itself was printed after the checkpoint.
                            if(box.lumps.Length>0) Owe(new List<ItemStack>(box.lumps));
                            continue;
                        }
                        var restored=data.Cargo[i]=data.Cargo[i].Copy();
                        restored.Hold(new List<ItemStack>(box.lumps));
                    }
                }
                data.Stay.Seam=Kept.Seam;
                data.Cuts=Kept.Cuts;
                return;
            }
            // A newer crate may already have been spent or moved. Keep the
            // checkpoint as a whole, including any change on the ship.
            if(data.LastCrateAward>Kept.Mined || data.LastCrateAward!=0 &&
                (data.Stay.Guest==GuestSave.Final || data.CrateReady!=Kept.CrateReady))
                Kept=default;
            if(!pocket) RestoreOre(Kept,data,mined);
            waiting=data.Stay.WaitingOre;
            crew.Get<CrewTerrain>().Mined=mined;
        }

        // Even with the same award, a checkpoint taken
        // after a numbered report already accounts for its lumps in cargo, pack
        // or WaitingOre. A later flight or landing still belongs to the host's snapshot.
        internal static bool Superseded(in State kept,JourneyRecord data,uint mined) =>
            data.Stay.Guest==GuestSave.Final || mined>kept.Mined ||
            mined==kept.Mined && kept.PendingReport!=0 && kept.PendingReport<=data.Stay.PendingReport;

        // There is no longer a contact point for a nearby box. Credit the pack
        // directly and keep any overflow with the pilot's other displaced ore.
        internal void CollectBlock(in GroundJudge.Yield block)
        {
            var lump=Stuff.Lump(block.best,block.grade);
            int count=block.ore>1.5f*IslandStream.OreBlock.Lump?2:1;
            for(int i=0;i<count;i++)
            {
                if(game.Pack.Store.Add(lump,Inventory.BeltSize))
                {
                    game.Collected(lump.Item,null,false);
                    game.Goods.Flight.Landed?.Invoke(lump.Item);
                }
                else
                {
                    int n=waiting?.Length??0;
                    Array.Resize(ref waiting,n+1);
                    waiting[n]=lump;
                    triedStores=null;
                }
            }
        }

        internal static void RestoreOre(in State kept,JourneyRecord data,uint mined=0)
        {
            if(kept.Pack==null || !Superseded(kept,data,mined) || !ItemStore.Valid(data.Pack,ItemStore.Pack)) return;
            var pack=new ItemStore(ItemStore.Pack);
            pack.Load(kept.Pack);
            int bags=0;
            foreach(ref var slot in pack.Slots.AsSpan())
                if(Stuff.IsOre(slot.Item)) slot=default;
                else if(Outfits.Is(slot.Item)) bags++;
            pack.Open=Outfits.Pockets(kept.Outfit,0);
            for(int i=pack.Slots.Length-1;i>=0 && bags>0;i--)
                if(pack.Slots[i].Empty && (pack.Open>>i&1)!=0) { pack.Open&=~(1u<<i); bags--; }

            var displaced=new List<ItemStack>();
            for(int i=0;i<data.Pack.Length;i++)
            {
                var ore=data.Pack[i];
                if(!Stuff.IsOre(ore.Item)) continue;
                if(pack.Slots[i].Empty && pack.Takes(i,ore.Item)) pack.Slots[i]=ore;
                else displaced.Add(ore);
            }
            var excess=Stow(displaced.ToArray(),pack);
            pack.Slots.CopyTo(kept.Pack,0);
            data.Pack=pack.Slots;
            if(excess==null) return;
            var ship=new ItemStore(ItemStore.Ship);
            ship.Load(data.Stores);
            var pending=new List<ItemStack>(data.Stay.WaitingOre??Array.Empty<ItemStack>());
            pending.AddRange(excess);
            data.Stay.WaitingOre=Stow(pending.ToArray(),ship);
            data.Stores=ship.Slots;
        }

        // Move splits the total grade with the count. If the ship is full
        // too, keep the remainder in the same save as its stores.
        internal static ItemStack[] Stow(ItemStack[] ore,ItemStore destination)
        {
            if(ore.Length==0) return null;
            var source=new ItemStore(ore.Length);
            source.Load(ore);
            for(int i=0;i<ore.Length;i++)
                while(!source.Slots[i].Empty && destination.Room(ore[i].Item) is >=0 and var target)
                    if(!Items.Move(source,i,source.Revision,destination,target,destination.Revision)) break;
            return source.Empty?null:Array.FindAll(source.Slots,s=>!s.Empty);
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            var kind=(Kind)reader.ReadByte();
            if(kind is Kind.Begin or Kind.Resume)
            {
                if(source!=0 || crew.IsHost) return Verdict.Malformed;
                if(kind==Kind.Resume)
                {
                    if(!State.Read(reader,out var saved)) return Verdict.Malformed;
                    if(!ready)
                    {
                        game.RestoreGear(saved);
                        Kept=saved;
                        waiting=saved.Pending;
                        PendingReport=saved.PendingReport;
                        game.Goods.RestoreCuts(saved.Seam,saved.Cuts);
                        crew.Get<CrewTerrain>().Mined=saved.Mined;
                    }
                }
                else if(reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
                ready=true;
                return Verdict.Applied;
            }
            if(kind!=Kind.Update || source==crew.LocalPeer || Pilot(source)==null) return Verdict.Malformed;
            uint before=reader.ReadUInt32();
            int number=reader.ReadInt32();
            bool buying=reader.ReadBoolean();
            int paid=reader.ReadInt32(), dip=reader.ReadInt32(), kg=reader.ReadUInt16();
            int order=kg>0?reader.ReadInt32():0;
            if(!State.Read(reader,out var state)) return Verdict.Malformed;
            // A reconnect can replay the pack from before the receipt reached its pilot.
            if(crew.IsHost && number!=0 && crew.Get<CrewHomes>()?.Settled(source,number)!=false) return Verdict.Ignored;
            if(crew.IsHost && dip!=0 && crew.Get<CrewWells>()?.OilSettled(source,dip)!=false) return Verdict.Ignored;
            state.BeforeSelection=before;
            state.Building=number;
            state.BuyingPrint=buying;
            state.PaidPrint=paid;
            state.Dipping=dip;
            var pilot=Pilot(source);
            if(pilot==null) return Verdict.Ignored;
            bool known=active.TryGetValue(source,out var previous);
            if(crew.IsHost && known)
            {
                // Spare air refills with the suit, so only where the suit is not in use.
                if(state.OnSuit && previous.OnSuit && state.Bottles<=previous.Bottles && state.Reserve>previous.Reserve) return Verdict.Ignored;
                if(number!=0 && previous.Building==number) state.BuildCancelled=previous.Held!=state.Held || !(previous.CanBuild || previous.CanUnpack);
            }
            if(crew.IsHost && kg>0) crew.Get<CrewHomes>()?.Overflowed(source,order,kg);
            active[source]=state;
            // Follow a live pickup, never an arriving pilot's old achievement.
            // Leave personal ticks, points and deliberate pin changes alone.
            if(known && pilot.Hull==ShipType.Swift && game is { Poor:true, QuestsHidden:false, ManualOrePin:false } &&
                game.Hull==ShipType.Swift && !game.QuestDone(game.QuestPin))
            {
                if(game.QuestPin==Quest.Iron && !previous.FirstIron && state.FirstIron)
                    game.QuestPin=Quest.Room;
                else if(game.QuestPin==Quest.Graphite && !previous.FirstGraphite && state.FirstGraphite)
                    game.QuestPin=Quest.Power;
            }
            if(crew.IsHost) crew.Get<CrewHomes>()?.ConfirmPrint(source,paid,state.Pack);
            // The owner records the personal quest even when the ore was
            // used between pack updates, or before this crew save was made.
            if(crew.IsHost && state.FirstIron)
                crew.Get<CrewAttributes>().Earn(source,PilotProgress.Iron);
            return Verdict.Applied;
        }

        internal override void Left(int peer)
        {
            if(!active.Remove(peer,out var gear) || !crew.IsHost) return;
            if(!departed.ContainsKey(peer))
            {
                if(order.Count==Retained) departed.Remove(order.Dequeue());
                order.Enqueue(peer);
            }
            departed[peer]=gear;
        }
    }

    public sealed partial class Expedition
    {
        internal double CrewSuitSeconds => suitSeconds;
        internal void RestoreGear(in CrewGear.State state)
        {
            if(Pack.Open) Pack.Close(this);
            Wear(state.Outfit);
            Pack.RestoreGear(state);
            QuietPackQuests();
            suitSeconds=state.Suit;
        }
    }

    public sealed partial class Inventory
    {
        internal CrewGear.State CaptureGear(Expedition game)
        {
            bool back=game.Feet?.OnBack==true;
            Tool hand=!back && Handy(game) && !Open && !Carrying(game)?Held:Tool.None;
            return new CrewGear.State
            {
                CrateReady=Packing.Ready,
                Pack=(ItemStack[])Store.Slots.Clone(), Selected=(byte)(equipped==Tool.Fitting?FittingSlot:equipped==Tool.Grip?GripIndex:equipped==Tool.Lamp?LampSlot:Math.Min(Selected,SlotCount-1)), Equipped=equipped, Held=hand,
                FirstIron=game.QuestDone(Quest.Iron), FirstGraphite=game.QuestDone(Quest.Graphite),
                Scoped=Scoped && hand is Tool.Monocular or Tool.Grip, OnBack=back, VisorNeeded=game.Visor.Needed,
                Outfit=game.Outfit, Suit=game.CrewSuitSeconds, OnSuit=game.OnSuit, Refilling=game.RefillingSuit
            };
        }

        internal void RestoreGear(in CrewGear.State state)
        {
            var job=Packing;
            Reset();
            Packing=job;
            Packing.Ready=state.CrateReady;
            Store.Load(state.Pack);
            Selected=state.Selected;
            equipped=state.Equipped;
            if(equipped==Tool.Grip) gripSlot=Selected;
            if(equipped==Tool.Lamp) lampSlot=Selected;
            if(equipped==Tool.Fitting) FittingSlot=Selected;
            CountStored();
        }
    }
}
