using System;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // One row per thing that fits in a slot. The numbers are saved and sent,
    // so rows are only ever added at the end.
    internal static class Items
    {
        internal readonly struct Info
        {
            internal readonly string Name, Purpose, Spec;
            internal readonly int Limit;
            internal readonly float Kg;
            internal Info(string name,string purpose,string spec,int limit,float kg)
            {
                Name=name;
                Purpose=purpose;
                Spec=spec;
                Limit=limit;
                Kg=kg;
            }
        }

        // Seconds of breathing in a full bottle, as much as the suit carries.
        internal const double Bottle=600;
        // Seconds of spray in a full can. A stack counts what is gone from it.
        internal const double Can=20;
        // One crate of the building stock, which also folds out into a shelter.
        internal const int KitKg=30;

        static readonly Info[] table={
            default,
            new("Spare air","One more full suit. Opens by itself when the suit runs dry, and refills wherever the suit does.",AirMinutes(Tool.Cartridge,0),1,3.2f),
            new("Field monocular","Hold right click to zoom in.","6×   /   Optical magnification",1,.9f),
            new("Handheld life detector","Hold right click to identify plants, animals or ore. Aim at bare rock within 64 m to read its grade.","64 m   /   Automatic sweep",1,1.4f),
            new("Builder","Hold Q to build rooms or deploy robots to lay pads.","Draws from the stock within 60 m",1,2.6f),
            new("Building crate","Building stock for rooms and machines. The builder draws from home, ship, then pack. Guests unload first. Hold X to fold.","30 kg   /   Opens into a shelter of 3 × 3 m",CrateShelf.Stack,KitKg),
            new("Sealing foam","Hold left click until the hiss dies. T changes colour. Dries in ten minutes and leaves a weld.","About six holes   /   Fill it at the foam socket aboard or at home",1,2.1f),
            new("Soil hose","Left button takes, right button gives, R levels, the wheel sets the width.","0.4 to 3 m wide   /   Holds 40 m³",1,7.4f)
        };

        internal static int Count => table.Length;
        // What a thing holds when it is full, in seconds of breathing.
        internal static double Tank(Tool item) => item==Tool.Cartridge?Bottle:Outfits.Is(item)?Outfits.Of(Outfits.Worn(item)).Tank:0;
        // The amount in it is saved and sent.
        internal static bool Charged(Tool item) => item is Tool.Lamp or Tool.Fitting or Tool.Kit or Tool.Foam or Tool.Canister or Tool.Tripod or Tool.Thread or Tool.CoatedThread or >=Tool.Ore || Tank(item)>0;
        // Materials, ores, suits and what only a printer makes have a table of their own.
        internal static bool Known(Tool item) => item>Tool.None && ((int)item<table.Length || Stuff.Known(item));
        internal static ref readonly Info Of(Tool item) => ref (int)item<table.Length?ref table[(int)item]:ref Stuff.Of(item);

        // Item cards describe a full tank under ordinary demand.
        internal static string AirMinutes(Tool item,int breathing) =>
            $"{Tank(item)/PilotEffects.AirRate(breathing,0)/60:0.#} minutes";

        internal static string Specification(Tool item,int breathing)
        {
            string spec=Of(item).Spec;
            if(breathing==0 || Tank(item)<=0) return spec;
            return spec.Replace(AirMinutes(item,0),AirMinutes(item,breathing));
        }

        // Follow the same recipes as the machines, including secondary ores.
        internal static string Detail(Tool item,int breathing=0)
        {
            if(Stuff.IsOre(item))
            {
                var outputs=new System.Collections.Generic.List<string>();
                foreach(var row in Smelt.Table)
                    if(row.Touches(Stuff.Ore(item)))
                    {
                        string name=Of(Stuff.Item(row.Makes)).Name;
                        if(!outputs.Contains(name)) outputs.Add(name);
                    }
                return "Makes   "+string.Join(", ",outputs);
            }
            int recipe=Print.Row(item);
            if(recipe==0 || item==Tool.Grip) return Specification(item,breathing);
            ref readonly var print=ref Print.Table[recipe-1];
            var parts=new System.Collections.Generic.List<string>();
            foreach(var (what,count) in print.Cost) parts.Add($"{count} {Of(Stuff.Item(what)).Name}");
            if(print.OilGrams>0) parts.Add($"{print.OilGrams} g oil");
            return "Print with   "+string.Join(", ",parts);
        }

        // Both sides change together or neither does. Each side may have been
        // moved by somebody else since the player saw it.
        internal static bool Move(ItemStore from,int slot,int seenFrom,ItemStore to,int target,int seenTo,int count=int.MaxValue)
        {
            if(from==null || to==null || from.Revision!=seenFrom || to.Revision!=seenTo ||
                (uint)slot>=(uint)from.Slots.Length || (uint)target>=(uint)to.Slots.Length ||
                from==to && slot==target || count<=0 || from.Reserved==slot || to.Reserved==target) return false;
            ref var a=ref from.Slots[slot];
            ref var b=ref to.Slots[target];
            if(a.Empty || !to.Takes(target,a.Item) || !b.Empty && b.Item!=a.Item && !from.Takes(slot,b.Item)) return false;
            count=Math.Min(count,a.Count);
            // Only the pieces that fit carry their grade or used energy across.
            bool merge=!b.Empty && b.Item==a.Item && Of(a.Item).Limit>1;
            if(merge)
            {
                count=Math.Min(count,Of(a.Item).Limit-b.Count);
                if(count<=0) return false;
            }
            double share=count==a.Count?a.Charge:a.Charge*count/a.Count;
            if(b.Empty)
            {
                b=a;
                b.Count=(byte)count;
                b.Charge=share;
            }
            else if(merge)
            {
                b.Count+=(byte)count;
                b.Charge+=share;
            }
            else
            {
                if(count!=a.Count) return false;
                (a,b)=(b,a);
                from.Revision++;
                if(to!=from) to.Revision++;
                return true;
            }
            a.Count-=(byte)count;
            a.Charge=Math.Max(0,a.Charge-share);
            if(a.Count==0) a=default;
            from.Revision++;
            if(to!=from) to.Revision++;
            return true;
        }
    }

    internal enum GripMode { Dig, Scan, LegacyBuild, Look }

    // Saved in the grip's existing per-item number. Zero is an original claw.
    internal enum ClawFit { Original, Basic, Upgraded }

    // A bottle holds this many seconds, because the suit counts in them. For
    // shelter kits it is the kWh that are missing from the whole stack, so old kits
    // keep their charge and new ones start completely spent. For ore it is the sum of the grades.
    [Serializable]
    internal struct ItemStack
    {
        public Tool Item;
        public byte Count;
        public double Charge;
        public GripMode Mode;
        public bool Level;

        internal readonly ClawFit Fit => Item==Tool.Grip?(ClawFit)(int)Charge:ClawFit.Original;
        internal readonly bool HasGripData => Item==Tool.Grip || Mode!=default || Level;

        // The existing per-item number stores the switch. Zero keeps old and new lamps lit.
        internal readonly bool LampOn => Item==Tool.Lamp && Charge==0;

        // Canisters hold whole grams. The drill meters its reservoir in millilitres.
        internal const int DrillMl=100;
        internal static int OilCapacity => 20*Pool.Density(Pool.Oil);
        internal readonly float OilLevel => (float)Charge/OilCapacity;
        // The case uses the existing per-slot number on disk and on the crew wire.
        internal static ItemStack Case(HomeKind kind) => new() { Item=Tool.Fitting, Count=1, Charge=(byte)kind };
        internal readonly HomeKind Fitting => Item==Tool.Fitting?(HomeKind)Charge:HomeKind.None;
        internal readonly float Kg => Item==Tool.Fitting?HomeCost.Of(Fitting).Kg:Count*Items.Of(Item).Kg+(Item==Tool.Canister?(float)Charge*.001f:Item==Tool.Tripod?(float)Charge*Pool.Density(Pool.Oil)*1e-6f:0);
        internal readonly bool Empty => Item==Tool.None;
        internal readonly bool Valid => Item==Tool.None ? Count==0 && Charge==0 && !HasGripData :
            (Item==Tool.Grip ? Mode is >=GripMode.Dig and <=GripMode.Look : !HasGripData) &&
            Items.Known(Item) && Count>0 && Count<=Items.Of(Item).Limit &&
            (Item switch
            {
                Tool.Thread or Tool.CoatedThread=>Charge>=0 && Charge<Stuff.ThreadLife(Item) && Charge==Math.Truncate(Charge),
                Tool.Fitting=>Charge==(byte)Fitting && HomeFitting.Packable(Fitting),
                Tool.Grip=>Charge is 0 or 1 or 2,
                Tool.Lamp=>Charge is 0 or 1,
                Tool.Tripod=>Charge is >=0 and <=DrillMl,
                Tool.Canister=>Charge>=0 && Charge<=OilCapacity && Charge==Math.Truncate(Charge),
                Tool.Cartridge or Tool.CabinSuit or Tool.FieldSuit or Tool.ColdSuit=>Charge>=0 && Charge<=Items.Tank(Item),
                Tool.Kit=>Charge>=0 && Charge<=Count*HomePower.Reserve+1e-6, Tool.Foam=>Charge is >=0 and <=Items.Can,
                >=Tool.Ore=>Charge>=0 && Charge<=Count*Stuff.Richest+1e-6, _=>Charge==0
            });
        internal static ItemStack Of(Tool item,int count=1) =>
            new() { Item=item, Count=(byte)count, Charge=item==Tool.Grip?(int)ClawFit.Basic:item==Tool.Kit?HomePower.Reserve*count:Items.Tank(item) };
    }

    internal sealed class ItemStore
    {
        internal const int Pack=32, Ship=24, Locker=24;
        internal readonly ItemStack[] Slots;
        int revision;
        internal Action Changed;
        internal int Revision
        {
            get => revision;
            set { revision=value; Changed?.Invoke(); }
        }
        // The first places of a closet are hangers.
        internal readonly int Hangers;
        internal bool Bin;
        // One bit for every place that takes something. A pack has as many as the suit has pockets.
        internal uint Open=uint.MaxValue;
        // A locker transfer, canister fill or foam gun transfer is waiting for the owner to answer.
        internal int Reserved=-1;

        internal ItemStore(int size,int hangers=0) => (Slots,Hangers)=(new ItemStack[size],hangers);
        internal static ItemStore Closet() => new(Locker,3);

        // What lies in a place that is shut can still be taken out of it.
        internal bool Takes(int slot,Tool item) => slot!=Reserved && (Open>>slot&1)!=0 && (!Bin || item is Tool.Dung or Tool.Cuttings or Tool.Cellarbread or Tool.Compost) && (slot>=Hangers || Outfits.Is(item));

        internal bool Empty => Used==0;
        internal int Used
        {
            get
            {
                int n=0;
                foreach(var s in Slots) if(!s.Empty) n++;
                return n;
            }
        }
        internal float Kg
        {
            get
            {
                float kg=0;
                foreach(var s in Slots) kg+=s.Kg;
                return kg;
            }
        }
        // Fitted heads count for advice, but cannot be spent or moved as loose items.
        internal bool Owns(Tool item) => Holds(item)>0 || Hands.ModeIndex(item)>=0 && Holds(Tool.Grip)>0;

        internal int Holds(Tool item)
        {
            int n=0;
            foreach(var s in Slots) if(s.Item==item) n+=s.Count;
            return n;
        }

        // Where one more of these would go. A started stack comes first.
        internal int Room(Tool item,int first=0)
        {
            int limit=Items.Of(item).Limit;
            for(int i=0;i<Slots.Length;i++) if(i!=Reserved && Slots[i].Item==item && Slots[i].Count<limit) return i;
            return Free(item,first);
        }
        // An empty place that takes it.
        internal int Free(Tool item,int first=0)
        {
            for(int i=first;i<Slots.Length;i++) if(Slots[i].Empty && Takes(i,item)) return i;
            for(int i=0;i<first;i++) if(Slots[i].Empty && Takes(i,item)) return i;
            return -1;
        }

        internal bool Add(Tool item,int first=0) => Add(ItemStack.Of(item),first);
        internal bool Add(in ItemStack one,int first=0)
        {
            var item=one.Item;
            int at=Room(item,first);
            if(at<0) return false;
            if(Slots[at].Empty) Slots[at]=one;
            else
            {
                Slots[at].Count++;
                Slots[at].Charge+=one.Charge;
            }
            Revision++;
            return true;
        }

        // How many more of these would go in.
        internal int Fits(Tool item)
        {
            int limit=Items.Of(item).Limit, n=0;
            for(int i=0;i<Slots.Length;i++) if(i!=Reserved) n+=Slots[i].Empty?Takes(i,item)?limit:0:Slots[i].Item==item?limit-Slots[i].Count:0;
            return n;
        }

        // Fresh ones, the given slot first. Says how many found room.
        internal int Put(Tool item,int count,int slot,int first=0)
        {
            int limit=Items.Of(item).Limit, left=count;
            for(;left>0;slot=-1)
            {
                if((uint)slot>=(uint)Slots.Length || slot==Reserved || (Slots[slot].Empty ? !Takes(slot,item) : Slots[slot].Item!=item || Slots[slot].Count>=limit)) slot=Room(item,first);
                if(slot<0) break;
                int n=Math.Min(left,limit-Slots[slot].Count);
                var fresh=ItemStack.Of(item,n);
                if(Slots[slot].Empty) Slots[slot]=fresh;
                else { Slots[slot].Count+=fresh.Count; Slots[slot].Charge+=fresh.Charge; }
                left-=n;
            }
            if(left<count) Revision++;
            return count-left;
        }

        // Out of one slot. Says how many there were.
        internal int Draw(int slot,int count)
        {
            if((uint)slot>=(uint)Slots.Length || Slots[slot].Empty) return 0;
            ref var s=ref Slots[slot];
            count=Math.Min(count,s.Count);
            s.Charge-=s.Charge*count/s.Count;
            s.Count-=(byte)count;
            if(s.Count==0) s=default;
            Revision++;
            return count;
        }

        // What the next one out of the last stack has used.
        internal double Spent(Tool item)
        {
            for(int i=Slots.Length-1;i>=0;i--) if(Slots[i].Item==item) return Slots[i].Charge/Slots[i].Count;
            return 0;
        }

        internal bool Take(Tool item)
        {
            for(int i=Slots.Length-1;i>=0;i--)
            {
                if(Slots[i].Item!=item) continue;
                Slots[i].Charge-=Slots[i].Charge/Slots[i].Count;
                if(--Slots[i].Count==0) Slots[i]=default;
                Revision++;
                return true;
            }
            return false;
        }

        internal void Clear()
        {
            Array.Clear(Slots,0,Slots.Length);
            Revision++;
        }

        internal bool Load(ItemStack[] saved)
        {
            if(!Valid(saved,Slots.Length)) return false;
            saved.CopyTo(Slots,0);
            // Keep Look at 3 on disk. A former Build head folds back to Dig.
            foreach(ref var slot in Slots.AsSpan())
                if(slot.Mode==GripMode.LegacyBuild) slot.Mode=GripMode.Dig;
            Revision++;
            return true;
        }

        internal static bool Valid(ItemStack[] saved,int size)
        {
            if(saved?.Length!=size) return false;
            foreach(var s in saved) if(!s.Valid) return false;
            return true;
        }
    }
}
