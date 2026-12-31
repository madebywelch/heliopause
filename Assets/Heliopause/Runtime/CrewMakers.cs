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
            // The last wish that was answered, and whether it came true.
            internal int Peer;
            internal byte Answered;
            internal bool Granted;
            // What this pilot would like of which ship: a row to print, or the thing in the tray.
            internal int Ship;
            internal byte Wish, Number, Tray;
            internal ushort Can; // The canister he puts on the printer for it, as in MakerState.
            // The printer draws from these two stores. Send only their mass, when it changes.
            internal float PackKg, StoreKg;
            internal readonly bool Same(in Record o) => State.Same(o.State) && Peer==o.Peer && Answered==o.Answered && Granted==o.Granted &&
                Ship==o.Ship && Wish==o.Wish && Number==o.Number && Tray==o.Tray && Can==o.Can && PackKg==o.PackKg && StoreKg==o.StoreKg;
        }
        readonly Dictionary<int,Record> records=new();
        readonly Dictionary<int,byte> served=new();
        Record mine=new() { Peer=-1, Ship=-1 }, sent=new() { Peer=-2, Ship=-1 };
        int hoped; // The row that is paid for and not answered yet, or Fetch.
        int taking, pocket=-1;
        internal bool Asking => hoped!=0;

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

        internal void Ask(int wish,ushort can=0,int caseSlot=-1)
        {
            hoped=wish;
            pocket=caseSlot;
            if(pocket>=0) game.Pack.Store.Reserved=pocket;
            taking=Seen(crew.Me.Aboard)?.Recipe??0;
            mine.Ship=crew.Me.Aboard;
            mine.Wish=(byte)wish;
            mine.Tray=wish==Fetch?(byte)taking:(byte)0;
            mine.Can=can;
            mine.Number++;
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
            mine.State=game.Goods.Own;
            mine.PackKg=game.Pack.Store.Kg;
            mine.StoreKg=game.Stores.Kg;
            if(mine.Same(sent)) return;
            sent=mine;
            using var stream=new MemoryStream(32);
            using var w=new BinaryWriter(stream);
            mine.State.Write(w);
            w.Write(mine.Peer); w.Write(mine.Answered); w.Write(mine.Granted);
            w.Write(mine.Ship); w.Write(mine.Wish); w.Write(mine.Number);
            w.Write(mine.Tray); w.Write(mine.Can); w.Write(mine.PackKg); w.Write(mine.StoreKg);
            Send(stream.ToArray());
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            var next=new Record();
            if(!MakerState.Read(r,out next.State) || next.State.Kind!=MakerState.Printer) return Verdict.Malformed;
            next.Peer=r.ReadInt32(); next.Answered=r.ReadByte(); next.Granted=r.ReadBoolean();
            next.Ship=r.ReadInt32(); next.Wish=r.ReadByte(); next.Number=r.ReadByte();
            if(next.Peer is < -1 or >65535 || next.Ship is < -1 or >65535 || next.Wish>Print.Table.Length && next.Wish!=Fetch) return Verdict.Malformed;
            next.Tray=r.ReadByte(); next.Can=r.ReadUInt16(); next.PackKg=r.ReadSingle(); next.StoreKg=r.ReadSingle();
            if(next.Tray>Print.Table.Length || next.Can>ItemStack.OilCapacity+1 || next.Can>0 && (next.Wish is 0 or Fetch || Print.Table[next.Wish-1].OilGrams==0) || !(next.PackKg>=0 && next.PackKg<=100000 && next.StoreKg>=0 && next.StoreKg<=100000)) return Verdict.Malformed;
            if(source==crew.LocalPeer) return Verdict.Ignored;
            records[source]=next;
            if(hoped!=0 && source==mine.Ship && next.Peer==crew.LocalPeer && next.Answered==mine.Number) Settle(next.Granted);
            if(next.Ship==crew.LocalPeer) Serve(source,next);
            return Verdict.Applied;
        }

        // Only somebody who is aboard, and every number once.
        void Serve(int source,in Record r)
        {
            if(r.Wish==0 || served.TryGetValue(source,out byte last) && last==r.Number) return;
            served[source]=r.Number;
            bool aboard=Pilot(source) is { Away:false } p && p.Aboard==crew.LocalPeer && !p.Frame.Outside;
            mine.Peer=source;
            mine.Answered=r.Number;
            int recipe=r.Wish==Fetch?game.Goods.Own.Recipe:r.Wish;
            mine.Granted=aboard && (r.Wish!=Fetch || r.Tray==recipe) && recipe!=Print.Row(Inventory.Tool.Box) && recipe!=Print.Row(Inventory.Tool.Satellite) &&
                (r.Wish==Fetch?game.Goods.Clear(out _):(game.Creative || Print.Table[r.Wish-1].Blocks==0) && game.Goods.Start(r.Wish,r.Can));
        }

        // There is always an answer, however late a slow machine reads it. Giving the
        // goods back after some seconds once made them twice.
        void Settle(bool granted)
        {
            int wish=hoped;
            hoped=0;
            if(wish==Fetch)
            {
                if(pocket>=0 && game.Pack.Store.Reserved==pocket) game.Pack.Store.Reserved=-1;
                if(granted && taking!=0) game.Goods.Hand(taking,pocket);
                pocket=-1;
            }
            else game.Goods.Settle(wish,granted);
        }

        internal override void Left(int peer)
        {
            records.Remove(peer);
            served.Remove(peer);
            // Her captain is gone and will never say.
            if(hoped!=0 && peer==mine.Ship) Settle(false);
        }
        public override void Dispose() { if(hoped!=0) Settle(false); }
    }
}
