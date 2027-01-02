using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // The printer in every ship. Her captain's machine runs it and says how far it
    // is. A guest aboard says what he would like, with a number that rises, and
    // the captain answers with that number. So nothing is printed or taken twice.
    internal sealed class CrewMakers : CrewReplica
    {
        internal const int Fetch=255;
        struct Record
        {
            internal MakerState State;
            // The printer draws from these two stores. Send only their mass, when it changes.
            internal float PackKg, StoreKg;
            internal readonly bool Same(in Record o) => State.Same(o.State) && PackKg==o.PackKg && StoreKg==o.StoreKg;
        }
        readonly Dictionary<int,Record> records=new();
        Record mine, sent=new() { PackKg=-1 };
        internal CrewMakers(CrewSession crew,Expedition game):base(crew,game) {}

        internal MakerState? Seen(int ship) => records.TryGetValue(ship,out var r)?r.State:null;

        internal float GuestKg(int owner)
        {
            float kg=0;
            foreach(var pair in records)
            {
                if(pair.Key==owner) kg+=pair.Value.StoreKg;
                if(Pilot(pair.Key) is { Away:false } pilot && pilot.Aboard==owner && !pilot.Frame.Outside)
                    kg+=pair.Value.PackKg;
            }
            return kg;
        }

        internal override void Tick(float dt,bool publish)
        {
            // A friend's machine works on between two of its reports.
            foreach(int peer in new List<int>(records.Keys))
            {
                var r=records[peer];
                if(!r.State.Running || r.State.Starved || r.State.Recipe==0) continue;
                r.State.Done=Mathf.Min(.995f,r.State.Done+dt/Print.Table[r.State.Recipe-1].Seconds);
                records[peer]=r;
            }
            if(!publish) return;
            if(view!=null && game.Pack.Beside==view && crew.Visiting && crew.Me.Aboard==viewed &&
                !crew.Returning && Time.unscaledTime>=refresh)
            {
                refresh=Time.unscaledTime+1;
                Orders.Watch(viewed,view.Revision,loaded);
            }
            if(Asking && !crew.RestoringFlight && !crew.Returning && Time.unscaledTime>=retry)
            {
                retry=Time.unscaledTime+3;
                if(answer.HasValue) Settle(answer.Value);
                else if(Pilot(order.Ship) is { Away:false }) Orders.SendOrder(order,true);
            }
            mine.State=game.Goods.Own;
            mine.PackKg=game.Pack.Store.Kg;
            mine.StoreKg=game.Stores.Kg;
            if(mine.Same(sent)) return;
            sent=mine;
            using var stream=new MemoryStream(32);
            using var w=new BinaryWriter(stream);
            mine.State.Write(w);
            w.Write(mine.PackKg); w.Write(mine.StoreKg);
            Send(stream.ToArray());
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            var next=new Record();
            if(!MakerState.Read(r,out next.State) || next.State.Kind!=MakerState.Printer) return Verdict.Malformed;
            next.PackKg=r.ReadSingle(); next.StoreKg=r.ReadSingle();
            if(!(next.PackKg>=0 && next.PackKg<=100000 && next.StoreKg>=0 && next.StoreKg<=100000)) return Verdict.Malformed;
            if(source==crew.LocalPeer) return Verdict.Ignored;
            records[source]=next;
            if(crew.IsHost && next.State.Finished && Print.Aboard(next.State.Recipe))
            {
                var attributes=crew.Get<CrewAttributes>();
                attributes.Award(source,Experience.Craft,Print.Table[next.State.Recipe-1].ProductId);
                if(next.State.Recipe==Print.Row(Inventory.Tool.Canister)) attributes.Earn(source,QuestBits.Canister);
            }
            return Verdict.Applied;
        }

        internal override void Left(int peer) => records.Remove(peer);

        [Serializable]
        internal struct Order
        {
            public long Number;
            public int Ship, Product, Pocket;
            public bool Fetch;
            public ushort Can;
            public int[] Oil;
            public ItemStack Hold;

            internal readonly bool Valid
            {
                get
                {
                    if(!Hold.Empty) return Number>0 && Ship is >=0 and <=65535 && (uint)Pocket<ItemStore.Pack &&
                        Hold.Valid && Can==0 && Product==0 && !(Oil?.Length>0);
                    int row=Print.SavedRow(Product);
                    if(Number<=0 || Ship is <0 or >65535 || !Print.Aboard(row)) return false;
                    var print=Print.Table[row-1];
                    if(!print.Real || print.Makes is Inventory.Tool.Box or Inventory.Tool.Satellite) return false;
                    if(Fetch) return (uint)Pocket<ItemStore.Pack && Can==0 && !(Oil?.Length>0);
                    if(Pocket!=-1 || Can>ItemStack.OilCapacity+1) return false;
                    if(Can==0) return !(Oil?.Length>0);
                    if(Oil?.Length!=ItemStore.Pack || print.OilGrams==0) return false;
                    int total=0;
                    foreach(int grams in Oil)
                    {
                        if(grams<0 || grams>ItemStack.OilCapacity) return false;
                        total+=grams;
                    }
                    return total==print.OilGrams;
                }
            }
        }

        [Serializable]
        internal struct Receipt
        {
            public int Pilot;
            public long Number;
            public bool Granted;
        }

        readonly Dictionary<int,Receipt> served=new();
        long serial;
        Order order;
        bool? answer;
        float retry;
        CrewPrinterOrders Orders => crew.Get<CrewPrinterOrders>();
        internal bool Asking => order.Number!=0;

        internal void Save(JourneyRecord state)
        {
            if(Asking || served.Count>0) state.Stay.PrinterPilot=crew.LocalPeer;
            state.Stay.LastHold=LastHold;
            state.Stay.PrinterSerial=serial;
            state.Stay.PrinterOrder=order;
            if(served.Count>0) state.Stay.PrinterReceipts=new List<Receipt>(served.Values).ToArray();
        }

        internal void Restore(StayRecord stay)
        {
            served.Clear();
            foreach(var receipt in stay.PrinterReceipts??Array.Empty<Receipt>()) served[receipt.Pilot]=receipt;
            LastHold=stay.LastHold;
            serial=stay.PrinterSerial;
            answer=null;
            order=stay.PrinterOrder;
            if(!Asking) return;
            if(order.Fetch || !order.Hold.Empty) game.Pack.Store.Reserved=order.Pocket;
            else game.Goods.RestoreOil(order.Oil);
            retry=0;
        }

        // A view only. The pilot's own Stores never changes identity while visiting.
        ItemStore view;
        int viewed=-1;
        bool loaded;
        float refresh;
        internal long LastHold { get; private set; }

        internal ItemStore OpenHold(int ship)
        {
            viewed=ship;
            loaded=false;
            view=new ItemStore(ItemStore.Ship);
            refresh=0;
            return view;
        }

        internal void See(int ship,int revision,ItemStack[] slots)
        {
            if(ship!=viewed || game.Pack.Beside!=view || !crew.Visiting || crew.Me.Aboard!=ship) return;
            if(view.Load(slots))
            {
                loaded=true;
                view.Revision=revision;
                game.Pack.LayCrates();
            }
        }

        internal bool MoveHold(int from,int to,int count)
        {
            var inventory=game.Pack;
            var pack=inventory.Store;
            if(!loaded || inventory.Beside!=view || !crew.Visiting || crew.Me.Aboard!=viewed ||
                game.Outside || Asking || pack.Reserved>=0 || crew.Get<CrewHomes>().LockerBusy) return false;
            bool fetch=from>=Inventory.SlotCount;
            int pocket=fetch?to:from, slot=(fetch?from:to)-Inventory.SlotCount;
            var stack=inventory.At(from);
            if(stack.Empty || count<=0 || count>stack.Count || (uint)pocket>=ItemStore.Pack) return false;
            bool blocks=stack.Item==Inventory.Tool.Kit;
            var hand=new ItemStore(1);
            if(!fetch)
            {
                if(!Items.Move(pack,pocket,pack.Revision,hand,0,0,count)) return false;
                inventory.Recount();
            }
            else if(blocks) hand.Slots[0]=ItemStack.Of(Inventory.Tool.Kit,count);
            else
            {
                var sample=new ItemStore(1);
                sample.Slots[0]=stack;
                if(!Items.Move(sample,0,0,hand,0,0,count)) return false;
            }
            serial=Math.Max(serial+1,DateTime.UtcNow.Ticks);
            order=new Order { Number=serial, Ship=blocks?0:viewed, Pocket=pocket, Fetch=fetch, Hold=hand.Slots[0] };
            pack.Reserved=pocket;
            retry=Time.unscaledTime+CrewRequest.Patience;
            // When the host visits, the pack and the block ledger change in
            // the same call. Never leave a saved question addressed to self.
            bool local=order.Ship==crew.LocalPeer;
            if(!local && !crew.KeepTip()) { Settle(false); return false; }
            crew.AskHold(new CrewRequest { What=CrewAsk.Hold, Ship=viewed, Transfer=serial, Open=fetch,
                Slot=slot, Stack=order.Hold, Revision=blocks?inventory.Racks.Kg:view.Revision,
                Target=blocks?pack.Holds(Inventory.Tool.Kit):0 });
            if(local && Asking && order.Ship==crew.LocalPeer) Settle(false);
            return true;
        }

        // The same numbered receipt book as the printer. The host owns block
        // balances, even when the vessel itself belongs to another guest.
        internal CrewAnswer ServeHold(in CrewRequest r)
        {
            if(crew.RestoringFlight) return CrewAnswer.Busy;
            bool blocks=r.Stack.Item==Inventory.Tool.Kit;
            if(!served.TryGetValue(r.Actor,out var receipt) || r.Transfer>receipt.Number)
            {
                bool granted;
                if(blocks)
                {
                    var ledger=game.Home.Ledger;
                    int n=r.Open?r.Stack.Count:-r.Stack.Count;
                    granted=crew.IsHost && ledger.Stock(r.Ship)==r.Revision && r.Revision>=n*Items.KitKg &&
                        ledger.Crates(r.Ship,0,n,game.Home,out int moved)==HomeRefusal.None && moved==n;
                    if(granted)
                    {
                        game.Home.Touch();
                        crew.Get<CrewHomes>().HoldBalance(r.Actor,r.Transfer,r.Target+(r.Open?n:0),r.Ship);
                    }
                }
                else granted=Transfer(game.Stores,r);
                served[r.Actor]=receipt=new Receipt { Pilot=r.Actor, Number=r.Transfer, Granted=granted };
            }
            if(receipt.Number!=r.Transfer) return CrewAnswer.Stale;
            if(r.Actor==crew.LocalPeer) Settle(receipt.Granted);
            else if(crew.KeepTip())
            {
                if(!blocks) Orders.Show(r.Actor);
                Orders.Reply(receipt);
            }
            return CrewAnswer.Done;
        }

        // One whole, exact parcel. Never acknowledge a partial merge or swap.
        internal static bool Transfer(ItemStore stores,in CrewRequest r)
        {
            if(stores.Revision!=r.Revision || (uint)r.Slot>=stores.Slots.Length || r.Stack.Empty || !r.Stack.Valid) return false;
            var current=stores.Slots[r.Slot];
            var hand=new ItemStore(1);
            if(r.Open)
            {
                if(current.Item!=r.Stack.Item || current.Count<r.Stack.Count) return false;
                var copy=new ItemStore(1);
                copy.Slots[0]=current;
                if(!Items.Move(copy,0,0,hand,0,0,r.Stack.Count) || !hand.Slots[0].Equals(r.Stack)) return false;
                return Items.Move(stores,r.Slot,r.Revision,new ItemStore(1),0,0,r.Stack.Count);
            }
            if(!current.Empty && (current.Item!=r.Stack.Item ||
                current.Count+r.Stack.Count>Items.Of(current.Item).Limit)) return false;
            hand.Slots[0]=r.Stack;
            return Items.Move(hand,0,0,stores,r.Slot,r.Revision);
        }

        int? returningStock;
        internal void BringStock(int legacy)
        {
            // Count the pack just once, after the host has accounted for
            // any blocks in transit when the visitor disconnected.
            if(order.Hold.Item==Inventory.Tool.Kit) returningStock=legacy;
            else crew.Get<CrewHomes>().Bring(game.Pack.Store.Holds(Inventory.Tool.Kit),legacy);
        }

        // Restore reserves the same pocket before a receipt can arrive.
        // Clearing the saved order makes a repeated answer harmless.
        internal static bool Deliver(ItemStore pack,ref Order order,bool granted)
        {
            if(order.Hold.Empty || pack.Reserved!=order.Pocket) return false;
            if(order.Fetch==granted)
            {
                ref var slot=ref pack.Slots[order.Pocket];
                var parcel=order.Hold;
                if(slot.Empty) slot=parcel;
                else
                {
                    if(slot.Item!=parcel.Item || slot.Count+parcel.Count>Items.Of(parcel.Item).Limit) return false;
                    slot.Count+=parcel.Count;
                    slot.Charge+=parcel.Charge;
                }
                pack.Revision++;
            }
            pack.Reserved=-1;
            order=default;
            return true;
        }

        void FinishHold(bool granted)
        {
            long number=order.Number;
            if(!Deliver(game.Pack.Store,ref order,granted)) return;
            LastHold=number;
            answer=null;
            if(returningStock is int legacy)
            {
                returningStock=null;
                BringStock(legacy);
            }
            game.Pack.Recount();
            if(!granted) game.CrewNotice(CrewRequest.Describe(CrewAnswer.Stale));
            refresh=0;
            crew.KeepTip();
            if(view!=null && game.Pack.Beside==view) game.Pack.ContinueBatch(granted);
        }

        internal void Ask(int wish,ushort can=0,int caseSlot=-1)
        {
            int ship=crew.Me.Aboard;
            int row=wish==Fetch?records[ship].State.Recipe:wish;
            serial=Math.Max(serial+1,DateTime.UtcNow.Ticks);
            order=new Order { Number=serial, Ship=ship, Fetch=wish==Fetch,
                Product=Print.Table[row-1].ProductId, Pocket=caseSlot, Can=can, Oil=game.Goods.SaveOil() };
            if(order.Fetch) game.Pack.Store.Reserved=caseSlot;
            retry=Time.unscaledTime+3;
            // Save the paid pack before any other pilot can act on it.
            if(!crew.Keep(true)) { Settle(false); return; }
            Orders.SendOrder(order,false);
        }

        // A check for an unseen number closes it as refused. Even a late
        // original request then gets the same answer without touching the tray.
        internal void Serve(int source,long number,int wish,int tray,ushort can)
        {
            if(crew.RestoringFlight || crew.Me==null) return;
            if(!served.TryGetValue(source,out var receipt) || number>receipt.Number)
            {
                bool aboard=Pilot(source) is { Away:false } p && p.Aboard==crew.LocalPeer && !p.Frame.Outside;
                int recipe=wish==Fetch?tray:wish;
                bool granted=aboard && Print.Aboard(recipe) &&
                    Print.Table[recipe-1].Makes is not (Inventory.Tool.Box or Inventory.Tool.Satellite) &&
                    (wish==Fetch?game.Goods.Own.Recipe==tray && game.Goods.Clear(out _):
                        (game.Creative || Print.Table[recipe-1].Blocks==0) && game.Goods.Start(recipe,can));
                served[source]=receipt=new Receipt { Pilot=source, Number=number, Granted=granted };
            }
            if(number==receipt.Number && crew.KeepTip()) Orders?.Reply(receipt);
        }

        internal void Answer(int source,long number,bool granted)
        {
            if(Asking && source==order.Ship && number==order.Number) Settle(granted);
        }

        void Settle(bool granted)
        {
            bool first=!answer.HasValue;
            answer=granted;
            if(!order.Hold.Empty) { FinishHold(granted); return; }
            int row=Print.SavedRow(order.Product);
            if(order.Fetch)
            {
                var pack=game.Pack.Store;
                if(pack.Reserved==order.Pocket) pack.Reserved=-1;
                if(granted && !game.Goods.Hand(row,order.Pocket))
                {
                    pack.Reserved=order.Pocket;
                    if(first) game.CrewNotice("No room in the pack");
                    return;
                }
            }
            else if(!game.Goods.Settle(row,granted))
            {
                if(first) game.CrewNotice("No room in the pack");
                return;
            }
            order=default;
            answer=null;
            crew.Keep(true);
        }

        public override void Dispose()
        {
            if(Asking && (order.Fetch || !order.Hold.Empty) && game.Pack.Store.Reserved==order.Pocket) game.Pack.Store.Reserved=-1;
        }
    }

    // Printer state is only sent nearby. Receipts must reach even a visitor
    // who came back on another world, and two visitors can ask in one tick.
    internal sealed class CrewPrinterOrders : CrewReplica
    {
        enum Kind : byte { Ask, Check, Answer, Watch, View }
        internal CrewPrinterOrders(CrewSession crew,Expedition game):base(crew,game) {}

        // A visitor polls only while the grid is open. An unchanged revision
        // costs one short question and no snapshot.
        internal void Watch(int ship,int revision,bool loaded)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Kind.Watch); w.Write(ship); w.Write(revision); w.Write(loaded);
            Direct(stream.ToArray(),ship);
        }

        internal void Show(int peer)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Kind.View); w.Write(peer); w.Write(game.Stores.Revision);
            foreach(var stack in game.Stores.Slots) CrewGear.State.Write(w,stack);
            Direct(stream.ToArray(),peer);
        }

        void Direct(byte[] data,int target) => Send(data,crew.IsHost?target:-1);

        Verdict Hold(int source,int target,Kind kind,BinaryReader r)
        {
            int revision=r.ReadInt32();
            bool loaded=false;
            ItemStack[] slots=null;
            if(kind==Kind.Watch) loaded=r.ReadBoolean();
            else
            {
                slots=new ItemStack[ItemStore.Ship];
                for(int i=0;i<slots.Length;i++)
                {
                    slots[i]=CrewGear.State.Stack(r);
                    if(!slots[i].Valid || slots[i].Item==Inventory.Tool.Kit) return Verdict.Malformed;
                }
            }
            if(r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
            int ship=kind==Kind.Watch?target:source;
            int visitor=kind==Kind.Watch?source:target;
            if(Pilot(visitor) is not { Away:false } p || p.Aboard!=ship || p.Frame.Outside ||
                Pilot(ship) is not { Away:false } owner || owner.Aboard!=ship) return Verdict.Ignored;
            if(target!=crew.LocalPeer)
            {
                if(crew.IsHost) Replay(source,((MemoryStream)r.BaseStream).ToArray(),target);
                return Verdict.Ignored;
            }
            if(kind==Kind.View) crew.Get<CrewMakers>().See(ship,revision,slots);
            else if(!loaded || revision!=game.Stores.Revision) Show(source);
            return Verdict.Applied;
        }

        internal void SendOrder(CrewMakers.Order order,bool check)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)(check?Kind.Check:Kind.Ask));
            w.Write(order.Ship); w.Write(order.Number);
            if(!check)
            {
                w.Write(order.Fetch); w.Write((byte)Print.SavedRow(order.Product)); w.Write(order.Can);
            }
            Direct(stream.ToArray(),order.Ship);
        }

        internal void Reply(CrewMakers.Receipt receipt)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Kind.Answer); w.Write(receipt.Pilot); w.Write(receipt.Number); w.Write(receipt.Granted);
            Direct(stream.ToArray(),receipt.Pilot);
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            var kind=(Kind)r.ReadByte();
            int target=r.ReadInt32();
            if(target is <0 or >65535 || source==target) return Verdict.Malformed;
            if(kind is Kind.Watch or Kind.View) return Hold(source,target,kind,r);
            long number=r.ReadInt64();
            if(number<=0) return Verdict.Malformed;
            bool granted=false, fetch=false;
            int row=0;
            ushort can=0;
            if(kind==Kind.Answer) granted=r.ReadBoolean();
            else if(kind==Kind.Ask)
            {
                fetch=r.ReadBoolean(); row=r.ReadByte(); can=r.ReadUInt16();
                if(!Print.Aboard(row) || can>ItemStack.OilCapacity+1 ||
                    can>0 && (fetch || Print.Table[row-1].OilGrams==0)) return Verdict.Malformed;
            }
            else if(kind!=Kind.Check) return Verdict.Malformed;
            if(r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
            if(target!=crew.LocalPeer)
            {
                if(crew.IsHost) Replay(source,((MemoryStream)r.BaseStream).ToArray(),target);
                return Verdict.Ignored;
            }
            var makers=crew.Get<CrewMakers>();
            if(kind==Kind.Answer) makers.Answer(source,number,granted);
            else makers.Serve(source,number,fetch?CrewMakers.Fetch:row,row,can);
            return Verdict.Applied;
        }
    }
}
