using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // Crates between the stock that the host keeps and the pack that its pilot keeps.
    // An order has a number. It is asked again until its answer comes, and the host
    // does each number once. The guest says when the crates are in the pack. If it
    // is gone before that, they go back to the stock. So a line that breaks in the
    // middle neither doubles a crate nor loses one.
    internal sealed partial class CrewHomes
    {
        // Guest. The one order that waits for its answer.
        (bool open,int number,ushort site,int crates,int slot,float again) order;
        int orders=Environment.TickCount;
        // Host. The last order of every guest and what came of it.
        readonly Dictionary<int,(int number,int moved,HomeRefusal no,bool due)> served=new();

        internal bool Order(ushort site,int crates,int slot)
        {
            if(Building!=0 || pocket>=0 || order.open || crates==0) return false;
            // Out of the hand first, so they are never in two places.
            if(crates<0) crates=-game.Pack.Store.Draw(slot,-crates);
            if(crates==0) return false;
            Ask(site,crates,slot);
            return true;
        }

        void Ask(ushort site,int crates,int slot)
        {
            order=(true,++orders,site,crates,slot,0);
            Repeat();
        }

        void Repeat()
        {
            if(!order.open || crew.Returning || Time.unscaledTime<order.again) return;
            order.again=Time.unscaledTime+Patience;
            Send(Pack(w=> { w.Write((byte)Kind.Order); w.Write(order.number); w.Write(order.site); w.Write((sbyte)order.crates); }),0);
        }

        bool Fulfil(int source,BinaryReader r)
        {
            int number=r.ReadInt32();
            ushort site=r.ReadUInt16();
            int crates=r.ReadSByte();
            if(crates==0 || Math.Abs(crates)>Items.Of(Inventory.Tool.Kit).Limit) return false;
            if(!served.TryGetValue(source,out var last) || last.number!=number)
            {
                // Somebody who asks again has the last ones.
                if(last.due) Arrived(source,last.number);
                var no=Ledger.Crates(source,site,crates,world,out int moved);
                served[source]=last=(number,moved,no,moved>0);
                if(moved<0) Alter(source,moved);
            }
            Send(Pack(w=> { w.Write((byte)Kind.Answer); w.Write(last.number); w.Write((sbyte)last.moved); w.Write((byte)last.no); w.Write(Ledger.Stock(source)); }),source);
            return true;
        }

        void Arrived(int source,int number)
        {
            if(!served.TryGetValue(source,out var last) || last.number!=number || !last.due) return;
            last.due=false;
            served[source]=last;
            Alter(source,last.moved);
        }

        // The pack of a guest as the host knows it, for the case that it is the last
        // that was heard of it. Their next word replaces it.
        void Alter(int peer,int crates)
        {
            var pack=crew.Get<CrewGear>().For(peer).Pack;
            if(pack==null) return;
            var copy=new ItemStore(ItemStore.Pack);
            if(!copy.Load(pack)) return;
            if(crates>0) copy.Put(Inventory.Tool.Kit,crates,-1,Inventory.BeltSize);
            else for(;crates<0;crates++) copy.Take(Inventory.Tool.Kit);
            copy.Slots.CopyTo(pack,0);
        }

        bool Answered(BinaryReader r)
        {
            int number=r.ReadInt32(), moved=r.ReadSByte();
            var no=(HomeRefusal)r.ReadByte();
            int stock=r.ReadInt32();
            if(!order.open || number!=order.number) return true;
            var done=order;
            order.open=false;
            if(stock>=0) Ledger.Provision(crew.LocalPeer,stock);
            // Above zero they have arrived. Below, whatever was not taken comes back.
            int put=moved>0?moved:moved-done.crates, left=put;
            if(put>0) left-=game.Pack.Store.Put(Inventory.Tool.Kit,put,done.slot,Inventory.BeltSize);
            if(moved>0) Send(Pack(w=> { w.Write((byte)Kind.Got); w.Write(number); }),0);
            if(left>0) Ask(0,-left,-1);
            if(no!=HomeRefusal.None) game.CrewNotice(HomeLedger.Explain(no));
            game.Pack.Recount();
            game.Pack.ContinueBatch(no==HomeRefusal.None && left==0);
            return true;
        }

        // Host. A guest who left before the crates were in the pack.
        void Recall(int peer)
        {
            if(served.Remove(peer,out var last) && last.due && Ledger.Provisioned(peer))
                Ledger.Provision(peer,Ledger.Stock(peer)+last.moved*Items.KitKg);
        }

        // The stock that a pilot gets on joining goes with a new pack and its one crate,
        // and what was in the last pack is counted in it. Whoever comes back with that
        // pack has those crates already. Kilograms are from the slots of an older save.
        readonly Dictionary<int,int> packCredit=new();
        internal void Bring(int kits,int kg)
        {
            if(!crew.IsHost) { Send(Pack(w=> { w.Write((byte)Kind.Bring); w.Write((ushort)kits); w.Write(kg); }),0); return; }
            Settle(crew.LocalPeer,kits,kg);
        }
        // The word can come before the host has given the pilot a stock.
        readonly Dictionary<int,(int kits,int kg)> early=new();
        internal static int ReturnedStock(int stock,int credit,int kits) => Math.Max(0,stock+credit-Items.KitKg*kits);

        void Settle(int peer,int kits,int kg)
        {
            if(!Ledger.Provisioned(peer)) { early[peer]=(kits,kg); return; }
            if(packCredit.Remove(peer,out int credit))
            {
                Ledger.Provision(peer,ReturnedStock(Ledger.Stock(peer),credit,kits));
                if(guests.TryGetValue(peer,out var guest)) guests[peer]=(guest.id,kits);
            }
            if(kg>0) Ledger.Provision(peer,Ledger.Stock(peer)+kg);
        }
    }
}
