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

            internal readonly bool Valid
            {
                get
                {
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
            state.Stay.PrinterSerial=serial;
            state.Stay.PrinterOrder=order;
            if(served.Count>0) state.Stay.PrinterReceipts=new List<Receipt>(served.Values).ToArray();
        }

        internal void Restore(StayRecord stay)
        {
            served.Clear();
            foreach(var receipt in stay.PrinterReceipts??Array.Empty<Receipt>()) served[receipt.Pilot]=receipt;
            serial=stay.PrinterSerial;
            answer=null;
            order=stay.PrinterOrder;
            if(!Asking) return;
            if(order.Fetch) game.Pack.Store.Reserved=order.Pocket;
            else game.Goods.RestoreOil(order.Oil);
            retry=0;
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
            if(number==receipt.Number && crew.Keep(true)) Orders.Reply(receipt);
        }

        internal void Answer(int source,long number,bool granted)
        {
            if(Asking && source==order.Ship && number==order.Number) Settle(granted);
        }

        void Settle(bool granted)
        {
            bool first=!answer.HasValue;
            answer=granted;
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
            if(Asking && order.Fetch && game.Pack.Store.Reserved==order.Pocket) game.Pack.Store.Reserved=-1;
        }
    }

    // Printer state is only sent nearby. Receipts must reach even a visitor
    // who came back on another world, and two visitors can ask in one tick.
    internal sealed class CrewPrinterOrders : CrewReplica
    {
        enum Kind : byte { Ask, Check, Answer }
        internal CrewPrinterOrders(CrewSession crew,Expedition game):base(crew,game) {}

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
            Send(stream.ToArray());
        }

        internal void Reply(CrewMakers.Receipt receipt)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Kind.Answer); w.Write(receipt.Pilot); w.Write(receipt.Number); w.Write(receipt.Granted);
            Send(stream.ToArray());
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            var kind=(Kind)r.ReadByte();
            int target=r.ReadInt32();
            long number=r.ReadInt64();
            if(target is <0 or >65535 || number<=0 || source==target) return Verdict.Malformed;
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
            if(target!=crew.LocalPeer) return Verdict.Ignored;
            var makers=crew.Get<CrewMakers>();
            if(kind==Kind.Answer) makers.Answer(source,number,granted);
            else makers.Serve(source,number,fetch?CrewMakers.Fetch:row,row,can);
            return Verdict.Applied;
        }
    }
}
