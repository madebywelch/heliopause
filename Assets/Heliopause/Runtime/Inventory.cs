using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        public Inventory Pack { get; }=new();
        // The drawer, printer and Tab all open this same hold.
        internal ItemStore Stores { get; }=new(ItemStore.Ship);

        internal double FillSuit(double available)
        {
            if(!Inventory.OnFoot(this) || Paused!=Pack.Open || AtTitle || !Outfits.Suited(Outfit)) return 0;
            double accepted=Math.Min(SuitCapacity-suitSeconds,available);
            if(accepted>0)
            {
                suitSeconds+=accepted;
                if(suitSeconds>=SuitCapacity) RefillingSuit=false;
            }
            if(!Pack.Open && accepted<=0)
                Notify(available>0?"Suit tank full":"Spare air empty",1.75f);
            return accepted;
        }

        // The hold stays within reach aboard and beside the hatch.
        internal bool AtStores => AtShipStock && (!Hull.UtilityRoom || joinery && joinery.AtBin);
        internal bool AtShipStock => (!Outside || Crew?.Visiting!=true && Home!=null && HomeField.Lying(this) &&
            (transform.position-new Vector3(Model?Hull.Side.Sill.x+.6f*Hull.Side.Out.x:2.6f,transform.position.y,Model?Hull.Entry.Z:-3.32f)).sqrMagnitude<36);
    }

    public sealed partial class Inventory
    {
        internal const int Cartridge=(int)Items.Bottle;
        public const int Magnification=6;
        // Vertical view with the button held. Only the monocular goes further.
        internal const float Zoomed=28;
        public const int BeltSize=8, SlotCount=BeltSize*4;
        // The numbers are saved and sent.
        public enum Tool : byte { None, Cartridge, Monocular, Detector, Builder, Kit, Foam, Mover, CabinSuit, FieldSuit, ColdSuit, FoamCharge=11, Lamp=24, Box=25, Strap=26, Canister=27, HullPlate=28, Tripod=29, Grip=30, Satellite=31, Steel=32, Glass, Aluminium, Wire, Carbon, Cells, Circuits, Alloy, Dung=40, Cuttings=41, Compost=42, PaneSkin=43, Hay=44, Keepnut=45, Cellarbread=46, LeafturnerShell=47, Thread=48, CoatedThread=49, Fitting=50, OilPump=51, Ore=64 }
        internal string StoredCount { get; private set; }
        // The world owns placement and removes the source only on success.
        internal delegate bool DropStack(int slot,int count,out string reason);
        internal DropStack GroundDrop;

        internal readonly ItemStore Store=new(ItemStore.Pack);
        // What lies open beside the pack: ship stores or a locker.
        internal ItemStore Beside { get; private set; }
        internal string BesideName { get; private set; }
        Outfit outfit=Outfit.Field;

        // Another suit has other pockets. What lies in one that is gone stays until it is taken out.
        internal void Fit(Outfit worn)
        {
            outfit=worn;
            CountStored();
        }
        internal HomeSite LockerSite { get; private set; }
        internal ushort Locker { get; private set; }
        // The furnace whose door is open, and the printer that the pilot stands at.
        internal Furnace Oven { get; private set; }
        internal Crafting Printer { get; private set; }
        Tool equipped;
        internal int FittingSlot { get; private set; }=-1;
        internal HomeKind HeldFitting => Held==Tool.Fitting && this[FittingSlot]==Tool.Fitting?Store.Slots[FittingSlot].Fitting:HomeKind.None;
        int canisterSlot=-1;
        internal int CanisterSlot => this[canisterSlot]==Tool.Canister ? canisterSlot :
            Array.FindIndex(Store.Slots,0,BeltSize,s=>s.Item==Tool.Canister);
        // Browsing the pack changes Selected without changing the tool in hand.
        int lampSlot=-1;
        internal int LampSlot => this[lampSlot]==Tool.Lamp ? lampSlot :
            Array.FindIndex(Store.Slots,0,BeltSize,s=>s.Item==Tool.Lamp);
        internal bool LampOn => Held==Tool.Lamp && At(LampSlot).LampOn;
        internal void SwitchLamp(Expedition game)
        {
            int slot=LampSlot;
            if(slot<0) return;
            ref var lamp=ref Store.Slots[slot];
            lamp.Charge=lamp.LampOn?1:0;
            Store.Revision++;
            game.sounds?.LampClick(lamp.LampOn);
        }

        int gripSlot=-1;
        internal static int GripSlot(ItemStack[] slots,int selected) =>
            (uint)selected<BeltSize && slots[selected].Item==Tool.Grip ? selected :
            Array.FindIndex(slots,0,BeltSize,s=>s.Item==Tool.Grip);
        internal int GripIndex => GripSlot(Store.Slots,gripSlot);
        internal ClawFit HeldFit => Held==Tool.Grip?At(GripIndex).Fit:ClawFit.Original;
        internal GripMode Mode => At(GripIndex).Mode;
        internal Tool Function => Held==Tool.Grip ? Hands.Function(Mode) : Held;
        internal bool Holding(int slot) => Held==this[slot] && (Held!=Tool.Fitting || slot==FittingSlot) && (Held!=Tool.Canister || slot==CanisterSlot) && (Held!=Tool.Lamp || slot==LampSlot) && (Held!=Tool.Grip || slot==GripIndex);
        // Sitting down puts the tool away until it is asked for again.
        Expedition.Station place;
        bool resting;
        float transferEnd;
        int counted=-1;
        string transferReceipt;
        public bool Open { get; private set; }
        public int Selected { get; internal set; }
        public int Dragging { get; private set; }=-1;
        public Tool this[int slot] => (uint)slot<SlotCount?Store.Slots[slot].Item:Tool.None;
        public Tool Held => Busy?Tool.None:Time.time<transferEnd?Tool.Cartridge:resting?Tool.None:equipped;
        // Both hands hold a ladder. What was in them hangs on the belt until they are free.
        internal bool Busy { get; set; }
        internal static bool NeedsStrap(Tool tool) => tool is Tool.Kit or Tool.Canister;
        internal Tool LadderTool => !resting && NeedsStrap(equipped) ? equipped : Tool.None;
        internal bool KitInHand => LadderTool==Tool.Kit;
        public bool Equipped => Function==Tool.Monocular;
        public bool ScannerEquipped => Function==Tool.Detector;
        public HandheldScanner Scanner { get; }=new();
        public bool Scoped { get; private set; }
        internal string Charge { get; private set; }
        internal string Delivery => transferReceipt!=null && Time.time<transferEnd?transferReceipt:null;
        internal bool Ready { get; private set; }
        internal Vector2 Pointer { get; private set; }
        internal int Hover { get; private set; }=-1;
        internal bool Moving { get; private set; }
        Vector2 pressed;

        // Seconds in every bottle carried. Drawn from and filled in slot order.
        public double Reserve
        {
            get
            {
                double sum=0;
                foreach(var s in Store.Slots) if(s.Item==Tool.Cartridge) sum+=s.Charge;
                return sum;
            }
        }
        internal double Room
        {
            get
            {
                double sum=0;
                foreach(var s in Store.Slots) if(s.Item==Tool.Cartridge) sum+=Items.Bottle-s.Charge;
                return sum;
            }
        }

        internal double Draw(double seconds)
        {
            double left=seconds;
            for(int i=0;i<SlotCount && left>0;i++)
            {
                ref var s=ref Store.Slots[i];
                if(s.Item!=Tool.Cartridge || s.Charge<=0) continue;
                double part=Math.Min(left,s.Charge);
                s.Charge-=part;
                left-=part;
            }
            return seconds-left;
        }

        internal void Fill(double seconds)
        {
            for(int i=0;i<SlotCount && seconds>0;i++)
            {
                ref var s=ref Store.Slots[i];
                if(s.Item!=Tool.Cartridge) continue;
                double part=Math.Min(seconds,Items.Bottle-s.Charge);
                s.Charge+=part;
                seconds-=part;
            }
        }

        public Inventory() => LoadBelt();

        internal void LoadBelt(bool poor=false)
        {
            Packing=default;
            builderDue=false;
            Store.Clear();
            Store.Open=Outfits.Pockets(outfit,0);
            // The claw and Builder share adjacent shortcuts in both starts.
            Store.Slots[poor?0:6]=ItemStack.Of(Tool.Grip);
            Store.Slots[poor?1:7]=ItemStack.Of(Tool.Builder);
            Store.Slots[poor?2:4]=ItemStack.Of(Tool.Kit);
            Store.Slots[poor?3:0]=ItemStack.Of(Tool.Cartridge);
            Selected=0;
            CountStored();
        }

        bool builderDue;

        void CountStored()
        {
            // A packed suit fills its place and shuts the last free one.
            uint open=Outfits.Pockets(outfit,0);
            int bags=0;
            foreach(var s in Store.Slots) if(Outfits.Is(s.Item)) bags++;
            for(int i=SlotCount-1;i>=0 && bags>0;i--)
                if((open>>i&1)!=0 && Store.Slots[i].Empty) { open&=~(1u<<i); bags--; }
            Store.Open=open;
            // A full legacy pack gets its Builder when the first place opens.
            if(builderDue && (Store.Holds(Tool.Builder)>0 || Store.Add(Tool.Builder))) builderDue=false;
            counted=Store.Revision;
            int n=0, places=Outfits.Of(outfit).Pack;
            for(int i=BeltSize;i<SlotCount;i++) if(!Store.Slots[i].Empty) n+=Outfits.Is(Store.Slots[i].Item)?2:1;
            StoredCount=$"{n} / {places}";
        }

        internal void Hide()
        {
            batch.Clear();
            CancelDrag();
            Hover=-1;
            Open=Scoped=ChoosingItems=false;
            StockTab=CraftTab=false;
            RecipeKind=HomeKind.Furnace;
            Beside=null;
            LockerSite=null;
            DropShelves();
            Oven=null;
            Printer=null;
            Scanner.Reset();
        }

        internal bool CanDraw(Expedition game) => OnFoot(game) && !Busy && !Open && !Carrying(game);

        static bool Carrying(Expedition game) =>
            game.RelayHands?.Caught!=null || game.Freight?.CarriedBy(game.FreightPeer)!=null ||
            game.Cells?.Held!=null || game.Home?.Carried!=null || game.Craning;

        bool Bound(Tool item)
        {
            if(item==Tool.Fitting) return this[FittingSlot]==item;
            if(item==Tool.None) return true;
            for(int i=0;i<BeltSize;i++) if(Store.Slots[i].Item==item) return true;
            return false;
        }

        internal void Stow() => equipped=Tool.None;

        // The scanner clears its live reading on release. Keep the find for
        // the quest while the player changes tools at the same spot.
        internal string ScannedOre { get; private set; }
        internal float ScanDistance { get; private set; }
        (int world,double latitude,double longitude) scanSite;

        void RememberOre(Expedition game)
        {
            if(ScannedOre==null && !Scanner.Assay.HasValue) return;
            if(!OnFoot(game) || !game.Outside || game.InOrbit || Function is not (Tool.Detector or Tool.Mover) ||
                !game.Standing(out int world,out double latitude,out double longitude))
            {
                ScannedOre=null;
                return;
            }
            if(Scanner.Assay.HasValue)
            {
                ScannedOre=Scanner.Name;
                ScanDistance=Scanner.Distance;
                scanSite=(world,latitude,longitude);
            }
            else if(world!=scanSite.world || Expedition.Course(game,latitude,longitude,scanSite.latitude,scanSite.longitude).magnitude>GroundTool.Range)
                ScannedOre=null;
        }

        internal void Tick(Expedition game,float dt)
        {
            if(!game.AtTitle && !game.Lost && dt>0) game.Cutter.PackSoil(this,dt);
            if(counted!=Store.Revision)
            {
                CountStored();
                if(!Bound(equipped)) equipped=Tool.None;
            }
            if(Carrying(game))
            {
                equipped=Tool.None;
                transferEnd=0;
                Scoped=false;
                ScannedOre=null;
                if(Scanner.Operating) Scanner.Reset();
                return;
            }
            if(Open && CheckStores()) { RefreshSuit(game); LayCrates(); }
            if(ScannerEquipped && !Open && Handy(game)) Scanner.Tick(game,dt);
            else if(Scanner.Operating) Scanner.Reset();
            RememberOre(game);
        }

        internal void Reset()
        {
            Hide();
            ScannedOre=null;
            LoadBelt();
            transferEnd=0;
            equipped=Tool.None;
        }

        internal static bool OnFoot(Expedition game) => game.Seat==Expedition.Station.Walking &&
            !game.ChangingSeat && !game.Exterior && !game.Lost && !game.AtTitle && !game.Dressing;

        // A tool can be raised from the helm and the lounge as well as on foot.
        internal static bool Handy(Expedition game) => OnFoot(game) ||
            game.Seat is Expedition.Station.Helm or Expedition.Station.Window && !game.Exterior && !game.Lost && !game.AtTitle;

        internal float View(Expedition game,float normal,bool held)
        {
            if(Carrying(game)) held=false;
            Scoped=Equipped && held && Handy(game) && !game.Paused;
            if(!Scoped) return held?game.Peeking?Mathf.Lerp(normal,Zoomed,game.PeekZoom):Zoomed:normal;
            // Magnification scales the focal length, not the field angle.
            return 2*Mathf.Rad2Deg*Mathf.Atan(Mathf.Tan(normal*Mathf.Deg2Rad*.5f)/Magnification);
        }

        int displayedSpare=-1;
        void RefreshSuit(Expedition game)
        {
            // In multiplayer a breath can make a top-up possible before
            // the rounded countdown changes.
            Ready=Reserve>0 && game.Air<100;
            int spare=Mathf.CeilToInt(game.AirTime(Reserve));
            if(displayedSpare!=spare)
            {
                displayedSpare=spare;
                Charge=spare>0?Avionics.TimeLeft(spare)+" remaining":"Empty. Refills with the suit";
            }
        }

        void Inspect(Expedition game,double transferred)
        {
            RefreshSuit(game);
            transferReceipt=transferred>0?Avionics.TimeLeft(game.AirTime(transferred))+" transferred to suit.":null;
        }

        internal void Close(Expedition game)
        {
            if(!Open) return;
            if(LockerSite!=null) game.LockerShut(LockerSite,Locker);
            game.SetPaused(false);
            Hide();
        }

        // One grid holds the pack and whatever lies open beside it.
        internal const int Total=StripStart+Strip;
        internal ItemStack At(int slot) => Crated(slot,out var shelf,out int c)?ItemStack.Of(Tool.Kit,Math.Min(shelf.Count[c],255)):Find(slot,out var store,out int i)?store.Slots[i]:default;
        bool Find(int slot,out ItemStore store,out int index)
        {
            store=slot<SlotCount?Store:Beside;
            index=slot<SlotCount?slot:slot-SlotCount;
            return slot>=0 && store!=null && index<store.Slots.Length;
        }

        ItemStack lifted;
        int liftedCount,seenStore,seenBeside;
        bool StillThere => Dragging>=0 && (Beside==null ||
            Store.Revision==seenStore && Beside.Revision==seenBeside) &&
            lifted.Equals(At(Dragging)) && liftedCount==Crates(Dragging);

        public bool BeginDrag(int slot)
        {
            if(!Open || Dragging>=0 || At(slot).Empty) return false;
            Selected=Dragging=slot;
            lifted=At(slot);
            seenStore=Store.Revision;
            seenBeside=Beside?.Revision??0;
            liftedCount=Amount=Crates(slot);
            pressed=Pointer;
            return true;
        }

        public void CancelDrag()
        {
            Dragging=-1;
            Moving=false;
        }

        // The source stays intact until a valid release. An item is in one
        // place or the other, never a second copy with a separate charge.
        public bool Drop(int slot)
        {
            int from=StillThere?Dragging:-1;
            CancelDrag();
            int count=Amount;
            if(!Open || from<0 || (uint)slot>=Total || slot==from ||
                Beside!=null && (!Shown(slot) || !Resolve(from,ref slot,ref count,out _,out _)) ||
                !Shift(from,slot,count)) return false;
            Selected=slot;
            return true;
        }

        // Set by the crew when the open locker belongs to another machine.
        internal Func<int,int,int,bool> Remote;

        bool Allowed(ItemStore a,int i,ItemStore b,int j,int count)
        {
            // Only the host can rearrange a locker. Across the boundary
            // one request moves in one direction, never an exchange.
            if(Remote!=null && (a==Beside || b==Beside) &&
                (a==b || !b.Slots[j].Empty && (b.Slots[j].Item!=a.Slots[i].Item ||
                 b.Slots[j].Count>=Items.Of(a.Slots[i].Item).Limit))) return false;
            if(user?.Crew?.Get<CrewMakers>() is { Asking:true } &&
                (a==Store && user.Goods.OilReserved(i) || b==Store && user.Goods.OilReserved(j))) return false;
            var item=a.Slots[i].Item;
            if(a!=b && b==Store && Outfits.Is(item))
            {
                int free=0;
                for(int k=0;k<SlotCount;k++) if(Store.Slots[k].Empty && Store.Takes(k,item)) free++;
                if(free<2) return false;
            }
            if(a!=b && LockerSite!=null && Benches.State(LockerSite,Locker).Running &&
                (b==Beside || !b.Slots[j].Empty && (b.Slots[j].Item!=item || !Stacks(item)))) return false;
            return true;
        }

        bool Shift(int from,int to,int count=int.MaxValue)
        {
            if(!CheckStores() || user?.Crew?.Get<CrewHomes>() is { Building: not 0 }) return false;
            if(guestShip>=0 && (from>=SlotCount || to>=SlotCount))
                return (from<SlotCount)!=(to<SlotCount) && Remote(from,to,count);
            if(Carry(from,to,count) is bool carried) return carried;
            if(!Find(from,out var a,out int i) || !Find(to,out var b,out int j)) return false;
            if(!Allowed(a,i,b,j,count)) return false;
            var item=a.Slots[i].Item;
            if(a!=b && Remote!=null) return Remote(from,to,count);
            if(!Items.Move(a,i,a.Revision,b,j,b.Revision,count)) return false;
            if(a!=b && b==Beside && Oven!=null && Stuff.IsOre(item)) Oven.Operator=user.FreightPeer;
            if(item==Tool.Cartridge) transferEnd=0;
            if(!Bound(equipped)) equipped=Tool.None;
            CountStored();
            return true;
        }

        internal bool ChoosingItems { get; private set; }

        internal void ToggleItems(Expedition game)
        {
            if(!game.Creative || Dragging>=0) return;
            if(Beside!=null)
            {
                Close(game);
                Show(game);
            }
            ChoosingItems=!ChoosingItems;
        }

        internal void AddCreativeItem(Expedition game,Tool item)
        {
            if(!game.Creative || Dragging>=0 || Store.Reserved>=0 || game.Crew?.Get<CrewHomes>() is { Building: not 0 }) return;
            var stack=ItemStack.Of(item);
            if(Stuff.IsOre(item)) stack.Charge=1;
            if(item==Tool.Canister) stack.Charge=ItemStack.OilCapacity;
            int slot=Store.Room(item,BeltSize);
            if(slot<0 || Outfits.Is(item) && Store.Fits(item)<2 || !Store.Add(stack,BeltSize))
            {
                game.CrewNotice("No room in the pack");
                return;
            }
            Selected=slot;
            CountStored();
            game.SwitchSound(true);
        }

        internal bool Sew(int slot,int revision,bool coat=false)
        {
            if(!Open || Beside!=null || Printer!=null || Dragging>=0 || Selected!=slot || Store.Revision!=revision ||
                Store.Reserved>=0 || user.Crew?.Get<CrewHomes>() is { Building: not 0 }) return false;
            if(this[slot] is not (Tool.Cuttings or Tool.Thread or Tool.CoatedThread)) return false;

            if(user.Creative)
            {
                int before=Store.Revision;
                AddCreativeItem(user,coat?Tool.CoatedThread:this[slot]==Tool.Cuttings?Tool.Thread:Tool.Strap);
                return Store.Revision!=before;
            }

            // Spend in a copy. The last cutting, bar or length may free the only pocket for the result.
            var next=new ItemStore(SlotCount) { Open=Store.Open };
            if(!next.Load(Store.Slots)) return false;
            ref var spool=ref next.Slots[slot];
            if(coat)
            {
                if(spool.Item!=Tool.Thread || !next.Takes(slot,Tool.CoatedThread) || !next.Take(Tool.LeafturnerShell)) return false;
                spool.Item=Tool.CoatedThread;
                spool.Charge*=2;
            }
            else if(spool.Item==Tool.Cuttings)
            {
                next.Draw(slot,1);
                int at=next.Free(Tool.Thread,BeltSize);
                if(at<0) return false;
                next.Slots[at]=ItemStack.Of(Tool.Thread);
                slot=at;
            }
            else
            {
                foreach(var (what,count) in Print.Table[Print.Row(Tool.Strap)-1].Cost)
                    for(int i=0;i<count;i++) if(!next.Take(Stuff.Item(what))) return false;
                if(++spool.Charge==Stuff.ThreadLife(spool.Item)) spool=default;
                if(!next.Add(Tool.Strap,BeltSize)) return false;
            }
            if(!Store.Load(next.Slots)) return false;
            Selected=slot;
            CountStored();
            return true;
        }

        // Only the three places shown in the pack can be exchanged. The hose
        // keeps its place and GroundTool keeps the soil already on this pilot.
        internal (int revision,int hose,int detector,int lens)? GripOffer()
        {
            if(!Open || Beside!=null || Printer!=null || Dragging>=0 ||
                this[Selected]!=Tool.Mover) return null;
            int Slot(Tool tool) => Array.FindIndex(Store.Slots,s=>s.Item==tool);
            int hose=Selected, detector=Slot(Tool.Detector), lens=Slot(Tool.Monocular);
            bool Ready(int i) => i>=0 && i!=Store.Reserved && Store.Slots[i].Valid;
            if(!Ready(hose) || !Ready(detector) || !Ready(lens) || !Store.Takes(hose,Tool.Grip)) return null;
            return (Store.Revision,hose,detector,lens);
        }

        internal bool MakeGrip((int revision,int hose,int detector,int lens) shown)
        {
            if(GripOffer()!=shown || user.Crew?.Get<CrewHomes>() is { Building: not 0 }) return false;
            var grip=ItemStack.Of(Tool.Grip);
            grip.Level=user.Cutter.LooseLevel;
            Store.Slots[shown.hose]=grip;
            Store.Slots[shown.detector]=Store.Slots[shown.lens]=default;
            Store.Revision++;
            Selected=shown.hose;
            if(!Bound(equipped)) Stow();
            CountStored();
            return true;
        }

        void RefillSuit(Expedition game)
        {
            double accepted=game.FillSuit(Reserve);
            if(accepted>0)
            {
                Draw(accepted);
                transferEnd=Time.time+1.25f;
                Scoped=false;
                Scanner.Reset();
            }
            if(Open) Inspect(game,accepted);
        }

        internal int FreeBelt(Tool item)
        {
            for(int i=0;i<BeltSize;i++) if(Store.Slots[i].Empty && Store.Takes(i,item)) return i;
            return -1;
        }

        // A suit is put on from the pack, and from a hold or locker that is his to change.
        internal bool CanWear(int slot) => Outfits.Is(At(slot).Item) &&
            (slot<SlotCount || Remote==null && Oven==null && Printer==null);

        internal void Use(Expedition game,int slot)
        {
            if(!Handy(game) || Carrying(game) || Open!=game.Paused || Dragging>=0 || At(slot).Empty) return;
            // Only what one looks through comes out in a seat.
            if(!OnFoot(game) && At(slot).Item is not (Tool.Monocular or Tool.Detector) &&
                At(slot) is not { Item:Tool.Grip, Mode:GripMode.Look or GripMode.Scan }) return;
            Selected=slot;
            if(CanWear(slot))
            {
                Find(slot,out var store,out int place);
                Close(game);
                game.ChangeInto(store,place,true);
                return;
            }
            // Ore, materials and straps are never held up, so they go across from the pack as well.
            if(slot>=SlotCount || Stuff.Loose(At(slot).Item))
            {
                if(Beside==null) return;
                if(Single(slot)) SendOne(slot); else SendAcross(slot);
                return;
            }
            if(slot>=BeltSize && !Outfits.Is(this[slot]))
            {
                int free=FreeBelt(this[slot]);
                if(free>=0 && BeginDrag(slot)) Drop(free);
                return;
            }

            var item=this[slot];
            if(item==Tool.Cartridge) { RefillSuit(game); return; }
            if(OnFoot(game)) game.Hands.StopWork();
            equipped=Holding(slot)?Tool.None:item;
            if(item==Tool.Canister) canisterSlot=slot;
            if(item==Tool.Lamp) lampSlot=slot;
            if(item==Tool.Grip) gripSlot=slot;
            if(item==Tool.Fitting) FittingSlot=slot;
            resting=false;
            transferEnd=0;
            Scoped=false;
            Scanner.Reset();
            Close(game);
            int mode=Hands.ModeIndex(equipped);
            if(mode>=0) game.sounds?.ToolLatch((ToolMode)mode);
            else if(equipped==Tool.None) game.sounds?.Pouch();
            else if(!HeldTools.BeltDraw(equipped)) game.SwitchSound(true);
        }

        // All pages share one footprint, including hit testing.
        internal const int Width=1222,Height=740;
        internal int PageWidth => Width;
        internal Rect PageRect(float w,float h) => new((w-PageWidth)*.5f,(h-Height)*.5f,PageWidth,Height);
        internal Rect RightPane => new(628,0,PageWidth-628,Height);
        const float SlotPitch=96/1.35f, SlotSide=88/1.35f;
        const float StorageLeft=925-((BeltSize-1)*SlotPitch+SlotSide)/2;
        // The fourth row sits opposite the belt, below its label.
        static float RowTop(int row) => row<3?122+SlotPitch*row:374+SlotPitch*(row-3);
        static int Rows(int slots) => (slots+BeltSize-1)/BeltSize;
        internal float StorageHeight => Beside==null || Oven!=null?Height:
            RowTop(Mathf.Max(0,Rows(BesideSlots)-1+(Yard!=null?1:0)))+SlotSide+20;
        internal float PageScale => Instruments.WindowScale;

        public static Rect SlotRect(int slot,float w,float h) => SlotRect(slot,w,h,false,ItemStore.Locker);
        static Rect SlotRect(int slot,float w,float h,bool oven,int slots)
        {
            if(slot<0 || slot>=Total) return default;
            float x=(w-Width)*.5f, y=(h-Height)*.5f;
            Rect Cell(float left,int col,int row) => new(x+left+SlotPitch*col,y+RowTop(row),SlotSide,SlotSide);
            if(slot<SlotCount)
                return Cell(24,slot%BeltSize,slot<BeltSize?3:slot/BeltSize-1);
            if(slot>=StripStart)
                return Cell(StorageLeft,BeltSize-Strip+slot-StripStart,Rows(slots));
            int index=slot-SlotCount;
            // Two rows each for ore and bars. Leave two columns for their labels.
            if(oven) return Cell(StorageLeft,2+index%6,index/6);
            return Cell(StorageLeft,index%BeltSize,index/BeltSize);
        }

        internal Rect PageSlot(int slot) => SlotRect(slot,PageWidth,Height,Oven!=null,slot>=StripStart?BesideSlots:0);
        internal Rect ScreenSlot(int slot) => ScreenSlot(slot,PageScale);
        Rect ScreenSlot(int slot,float scale)
        {
            var rect=PageSlot(slot);
            rect.position+=new Vector2(Screen.width/scale-PageWidth,Instruments.WindowHeight/scale-Height)*.5f;
            return rect;
        }

        int HeldSlot => equipped==Tool.Fitting?FittingSlot:equipped==Tool.Grip?GripIndex:equipped==Tool.Lamp?LampSlot:equipped==Tool.Canister?CanisterSlot:equipped==Tool.None?-1:Array.FindIndex(Store.Slots,0,BeltSize,s=>s.Item==equipped);
        internal bool CanDropHeld => Held!=Tool.None && Held==equipped && Function!=Tool.Builder && HeldSlot>=0;

        internal bool OutsidePack
        {
            get
            {
                float scale=PageScale;
                var center=new Vector2(Screen.width,Instruments.WindowHeight)*(.5f/scale);
                var delta=Pointer-center;
                float margin=8/scale;
                if(Mathf.Abs(delta.x)>PageWidth*.5f+margin || Mathf.Abs(delta.y)>Height*.5f+margin) return true;
                return Beside!=null && delta.x+PageWidth*.5f>612+margin && delta.y+Height*.5f>StorageHeight+margin;
            }
        }

        internal ItemStack InHand => HeldSlot<0 ? default : At(HeldSlot);
        internal void PutDownHeld(Expedition game) { if(CanDropHeld) ReleaseToGround(game,HeldSlot,At(HeldSlot).Count); }

        internal static int DropAmount(int count,bool one,bool half) => one?1:half?Math.Max(1,count/2):count;

        void ReleaseToGround(Expedition game,int slot,int count)
        {
            CancelDrag();
            if(game.Writing || !OnFoot(game) || slot<0 || count<=0 || At(slot).Empty) return;
            bool inHand=slot==HeldSlot;
            string reason="No place to drop here";
            if(GroundDrop==null || !GroundDrop(slot,count,out reason))
            {
                game.CrewNotice(reason);
                return;
            }
            if(inHand && At(slot).Empty)
            {
                Stow();
                Scoped=false;
                Scanner.Reset();
                game.Hands.StopWork();
            }
        }

        void ReadPointer(Expedition game,Hands k)
        {
            float scale=PageScale;
            if(!k.Pointing || scale<=0 || !Application.isFocused && !Application.isBatchMode)
            {
                Hover=-1;
                CancelDrag();
                return;
            }
            var pos=k.Point;
            Pointer=new Vector2(pos.x,Screen.height-pos.y)/scale;
            Hover=-1;
            for(int i=0;i<(Beside!=null?Total:SlotCount);i++)
                if(Shown(i) && ScreenSlot(i,scale).Contains(Pointer)) { Hover=i; break; }
            if(Dragging>=0 && !StillThere) { CancelDrag(); return; }
            if(k.Context!=Ctx.Pack) { CancelDrag(); return; }
            if(k.Down(Act.Drop) && Dragging<0)
            {
                if(!At(Hover).Empty)
                    ReleaseToGround(game,Hover,DropAmount(Crates(Hover),k.Held(Act.Crouch),k.Held(Act.Across)));
                return;
            }
            if(k.OnPad && ReadPad(game,k)) return;
            if(k.Down(Act.Inspect)) { CancelDrag(); return; }
            if(!k.OnPad && Dragging<0 && Beside!=null && !At(Hover).Empty && (k.Down(Act.Send) || k.Down(Act.SendKind)))
            {
                Selected=Hover;
                bool shift=k.Held(Act.Across);
                TransferAcross(Hover,k.Down(Act.SendKind)?shift?Transfer.All:Transfer.Kind:
                    k.Held(Act.Crouch)?Transfer.One:shift?Transfer.Half:Transfer.Stack);
                return;
            }
            if(k.Down(Act.Click))
            {
                if(k.Held(Act.Across) && Dragging<0 && Hover>=0) { Selected=Hover; SendAcross(Hover); return; }
                BeginDrag(Hover);
            }
            if(Dragging<0) return;
            Moving|=(Pointer-pressed).sqrMagnitude>16;
            if(!k.OnPad) Weigh(k);
            if(!k.Up(Act.Click)) return;
            if(Moving && !k.OnPad && OutsidePack) { ReleaseToGround(game,Dragging,Amount); return; }
            if(Moving || Hover!=Dragging || !SendOne(Hover)) Drop(Hover);
        }

        // A controller shows what it rests on, and lifts and sets down with
        // two presses instead of a drag.
        bool ReadPad(Expedition game,Hands k)
        {
            if(Dragging<0 && !At(Hover).Empty) Selected=Hover;
            Weigh(k);
            if(Dragging>=0)
            {
                if(k.Down(Act.SendKind)) Amount=1;
                if(k.Down(Act.SendAll)) Amount=DropAmount(Crates(Dragging),false,true);
                if(k.Down(Act.Drop)) { ReleaseToGround(game,Dragging,Amount); return true; }
            }
            if(Hover<0) return false;
            if(k.Down(Act.Lift) || k.Down(Act.Equip) && Dragging>=0)
            {
                if(Dragging>=0) Drop(Hover);
                else Moving=BeginDrag(Hover);
            }
            else if(Dragging<0 && Beside!=null && (k.Down(Act.Send) || k.Down(Act.NextTool) ||
                k.Down(Act.PrevTool) || k.Down(Act.SendKind) || k.Down(Act.SendAll)))
            {
                TransferAcross(Hover,k.Down(Act.Send)?Transfer.Stack:k.Down(Act.PrevTool)?Transfer.One:
                    k.Down(Act.NextTool)?Transfer.Half:k.Down(Act.SendKind)?Transfer.Kind:Transfer.All);
                return true;
            }
            else if(k.Down(Act.Equip)) Use(game,Hover);
            return k.Down(Act.Lift) || k.Down(Act.Send) || k.Down(Act.Equip);
        }

        // The belt slot one step away, or -1 where the hand stays or becomes empty.
        // Bumpers include an empty hand. The wheel wraps directly between tools.
        internal int Neighbour(int way,bool wheel=false) => Neighbour(way,wheel,out _);
        int Neighbour(int way,bool wheel,out int held)
        {
            held=HeldSlot;
            int at=held;
            for(int i=0;i<BeltSize;i++)
            {
                at=(at+1+way+BeltSize+1)%(BeltSize+1)-1;
                if(at<0)
                {
                    if(wheel) continue;
                    return -1;
                }
                var item=this[at];
                if(item is Tool.None or Tool.Cartridge || Stuff.Loose(item)) continue;
                if(wheel && (item==equipped && item is not (Tool.Lamp or Tool.Canister or Tool.Grip or Tool.Fitting) || Outfits.Is(item) || !Store.Takes(at,item))) continue;
                return at;
            }
            held=-1;
            return -1;
        }

        void Change(Expedition game,int way,bool wheel=false)
        {
            int next=Neighbour(way,wheel,out int held);
            // Using what is held puts it away.
            if(next<0) next=held;
            if(next>=0) Use(game,next);
        }

        float scroll, lastScroll;
        int scrollFrame=-2;
        void Cycle(Expedition game,Hands k)
        {
            if(!k.BeltWheel || !OnFoot(game) || Busy || Scoped || game.Stowing || game.damage.Surveying ||
                game.weather.DebugPanel.Open || !Hands.Awake()) return;
            if(k.Wheel!=0 && !game.Outside && game.BareHands && game.Build?.Active!=true && game.avionics &&
                game.avionics.GlassAt(new Ray(game.eyes.transform.position,game.eyes.transform.forward))>=0) return;
            // A partial trackpad gesture cannot cross a menu, pause or direction change.
            if(scrollFrame!=Time.frameCount-1) scroll=0;
            scrollFrame=Time.frameCount;
            float delta=k.Wheel;
            if(delta==0) return;
            if(Time.unscaledTime-lastScroll>.25f || delta*scroll<0) scroll=0;
            lastScroll=Time.unscaledTime;
            scroll+=Mathf.Clamp(delta,-1,1);
            if(Mathf.Abs(scroll)<1) return;
            int step=scroll>0?1:-1;
            scroll-=step;
            Change(game,-step,true);
        }

        internal void Unhang(Expedition game,ItemStore closet)
        {
            if(Open) return;
            Show(game);
            Beside=closet;
            BesideName="Suit closet";
        }

        internal void Unlock(Expedition game,HomeSite site,ushort locker)
        {
            if(Open || !site.Lockers.TryGetValue(locker,out var store)) return;
            Show(game);
            Beside=store;
            BesideName=HomeShape.Name(site.Fittings.TryGetValue(locker,out var thing)?thing.Kind:HomeKind.Locker);
            Oven=thing.Kind==HomeKind.Furnace?Furnaces.Of(site,locker):null;
            LockerSite=site;
            Locker=locker;
            if(thing.Kind==HomeKind.Locker) Yard=new CrateShelf(Strip,Strip,site);
            LayCrates();
        }

        internal void Unlock(Expedition game,Crafting printer)
        {
            if(Open) return;
            Show(game);
            Printer=printer;
            PrintTarget=-1;
            PrintPage=PrintStep=0;
        }

        internal void Unlock(Expedition game,Crafting printer,HomeSite site,ushort machine)
        {
            if(Open || !site.Lockers.ContainsKey(machine)) return;
            Unlock(game,printer);
            LockerSite=site;
            Locker=machine;
        }

        // The recipes of the open printer, not the grid it draws from.
        internal int PrintTarget,PrintPage,PrintStep;
        internal bool Recipes => Printer!=null && Beside==null;
        // A home shares its tray. A ship's stores belong to its captain.
        internal bool PrinterStorage => LockerSite!=null || Printer is { Guest:false };

        internal void SwitchPrinter(Expedition game)
        {
            if(Printer==null || Dragging>=0) return;
            Hover=-1;
            if(Selected>=SlotCount) Selected=0;
            if(Beside!=null)
            {
                Beside=null;
                Remote=null;
                DropShelves();
            }
            else if(LockerSite!=null)
            {
                if(!LockerSite.Lockers.TryGetValue(Locker,out var tray)) return;
                Beside=tray;
                BesideName=HomeShape.Name(HomeKind.Printer);
                game.ShareLocker();
            }
            else if(PrinterStorage) OpenShip(game);
        }

        internal bool StockTab { get; private set; }
        internal bool CraftTab { get; private set; }
        HomeKind recipeKind=HomeKind.Furnace;
        internal HomeKind RecipeKind
        {
            get => recipeKind;
            set { recipeKind=value; ClearCraft(); }
        }
        internal int CraftSlot { get; private set; }=-1;
        internal string CraftError { get; private set; }
        internal (int left,int sent) CraftBalance { get; private set; }

        internal void ClearCraft()
        {
            CraftSlot=-1;
            CraftError=null;
            CraftBalance=default;
        }

        internal void CraftResult(HomeKind kind,int slot,HomeRefusal no,(int left,int sent) balance)
        {
            if(kind!=RecipeKind) return;
            ClearCraft();
            if(no!=HomeRefusal.None) CraftError=HomeLedger.Explain(no);
            else
            {
                CraftSlot=slot;
                CraftBalance=balance;
            }
        }

        void OpenStock(Expedition game)
        {
            if(game.AtShipStock) OpenShip(game);
            else if(game.Home?.Beside() is HomeSite home) OpenHome(game,home);
        }

        // A hidden rack must not receive a click, drag or controller transfer.
        internal void SelectPackPage(bool craft)
        {
            if(Dragging>=0) return;
            Hover=-1;
            if(Selected>=SlotCount) Selected=0;
            if(Beside!=null)
            {
                StockTab=true;
                Beside=null;
                Remote=null;
                DropShelves();
            }
            CraftTab=craft;
        }

        internal void ReturnToStock(Expedition game)
        {
            if(Dragging>=0 || !StockTab) return;
            StockTab=CraftTab=false;
            Hover=-1;
            OpenStock(game);
        }

        void Show(Expedition game)
        {
            Open=true;
            user=game;
            game.SetPaused(true);
            Scoped=false;
            Scanner.Reset();
            Remote=null;
            if(Selected>=SlotCount) Selected=0;
            Inspect(game,0);
        }

        internal bool Handle(Expedition game,Hands k)
        {
            if(game.Seat!=place)
            {
                place=game.Seat;
                resting=place!=Expedition.Station.Walking;
                Scoped=false;
                Scanner.Reset();
            }
            if(!Handy(game) || Carrying(game))
            {
                Scoped=false;
                if(!Open) return false;
                Close(game);
                return true;
            }
            if(Open)
            {
                // Somebody took the locker down while it was open.
                if(LockerSite!=null && !LockerSite.Lockers.ContainsKey(Locker)) { Close(game); return true; }
                if(k.Down(Act.Menu) && Dragging>=0) CancelDrag();
                else if(k.Down(Act.Menu) || k.Down(Act.Pack) || Printer!=null && k.Down(Act.Use)) Close(game);
                else
                {
                    if(Recipes && Dragging<0)
                    {
                        // The pack bumpers adjust a lifted stack or transfer to storage.
                        // Only the free hands on the recipes page can turn a page.
                        PrintPage=k.OnPad?(k.Down(Act.NextTool)?1:k.Down(Act.PrevTool)?-1:0):-k.PageScroll;
                        PrintStep=k.OnPad?0:k.PrintRowStep;
                    }
                    ReadPointer(game,k);
                    int slot=Hands.Digit(BeltSize);
                    if(slot>=0) Use(game,slot);
                }
                return true;
            }
            if(game.Paused || !k.Pointing) Scoped=false;
            if(game.Paused || k.Down(Act.Menu)) return false;
            if(k.Down(Act.Pack) && OnFoot(game))
            {
                Show(game);
                OpenStock(game);
                return true;
            }
            if((k.Context&(Ctx.Feet|Ctx.Space))!=0 && k.Line<0 && k.Down(Act.Drop) && OnFoot(game) && CanDropHeld)
            {
                int slot=HeldSlot;
                ReleaseToGround(game,slot,Crates(slot));
                return false;
            }
            // The builder's part strip borrows the digits while it is open.
            if(game.Build?.Digits(k)==true) return false;
            int shortcut=Hands.Digit(BeltSize), step=(k.Down(Act.NextTool)?1:0)-(k.Down(Act.PrevTool)?1:0);
            if(k.Down(Act.Refill))
            {
                if(Dragging<0 && Array.Exists(Store.Slots,s=>s.Item==Tool.Cartridge)) RefillSuit(game);
            }
            else if(shortcut>=0) Use(game,shortcut);
            else if(step!=0) Change(game,step);
            else if(k.Down(Act.Away) && equipped!=Tool.None) { Stow(); game.sounds?.Pouch(); }
            else Cycle(game,k);
            // A live shortcut must not skip a frame of movement or life support.
            return false;
        }
    }

    public sealed partial class Instruments
    {
        Texture2D aperture;
        static readonly string[] BeltKeys={"1","2","3","4","5","6","7","8"};
        static readonly Color Graphite=CabinLight.Hull,Inset=CabinLight.Recess,
            Lip=CabinLight.Rule,SteelText=CabinLight.Rain,Ivory=CabinLight.Porcelain,
            Brass=CabinLight.Cabin,Burnished=CabinLight.Focus;

        static void Plate(Rect r,Color color,float radius=5,float border=0) =>
            GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,border,radius);

        // Glass controls use the same colours as the pack. Rectangles are in
        // millimetres from the centre of the mount, positive y upwards.
        static void KitPlate(Panel glass,Rect r,Color fill,Color edge)
        {
            glass.Bar(r.x,r.center.y,r.width,r.height,fill);
            glass.Bar(r.x,r.y,r.width,1,edge);
            glass.Bar(r.x,r.yMax,r.width,1,edge);
            glass.Bar(r.x,r.center.y,1,r.height,edge);
            glass.Bar(r.xMax,r.center.y,1,r.height,edge);
        }

        internal static void KitPane(Panel glass,Rect r) => KitPlate(glass,r,Graphite,Lip);
        internal static void KitCard(Panel glass,Rect r) => KitPlate(glass,r,Inset,Lip);
        internal static void KitRow(Panel glass,Rect r) => KitPlate(glass,r,CabinLight.Raised,Lip);

        internal static void KitButton(Panel glass,Rect r,string label,bool hover,bool selected=false,float size=14)
        {
            KitPlate(glass,r,hover?Brass:selected?CabinLight.Selected:Graphite,hover?Brass:selected?CabinLight.Sounding:SteelText);
            var ink=hover?Graphite:selected?CabinLight.Sounding:Ivory;
            float x=r.center.x, width=r.width-6;
            if(hover && Hands.Print("E   Use").StartsWith("SQUARE"))
            {
                // The sign keeps its measure to the letters.
                float left=r.x+5, unit=size/14;
                glass.Bar(left,r.center.y-5*unit,10*unit,1.6f*unit,ink);
                glass.Bar(left,r.center.y+5*unit,10*unit,1.6f*unit,ink);
                glass.Bar(left,r.center.y,1.6f*unit,10*unit,ink);
                glass.Bar(left+10*unit,r.center.y,1.6f*unit,10*unit,ink);
                x+=8*unit;
                width-=16*unit;
            }
            else if(hover) label="E   "+label;
            glass.Text(x,r.center.y-size*.36f,label,size,ink,true,width);
        }

        internal static void KitFrame(Rect pane)
        {
            Plate(pane,Graphite,12);
            Plate(pane,Lip,12,1);
        }

        internal static void KitCard(Rect box,Color edge)
        {
            Plate(box,Inset,8);
            Plate(box,edge,8,1);
        }

        internal static void KitRow(Rect r,bool on,bool over)
        {
            Plate(r,on?CabinLight.Selected:over?Burnished:CabinLight.Raised,7);
            Plate(r,on?Brass:over?SteelText:Lip,7,on?2:1);
        }

        static void SlotPlate(Rect r,bool over,bool selected,bool held=false,bool empty=false) =>
            Well(r,over?Finish.Hover:selected?Finish.Selected:held?Finish.Held:empty?Finish.Empty:Finish.Loaded);

        void CardPlate(Rect box,string title,Color accent)
        {
            WindowFrame(box);
            Text(box.x+16,box.y+7,title,21,accent,box.width-32);
        }

        // A single block of building stock, shared with the Ship page.
        Texture2D blockSign;
        void BlockSign(Rect box) => StockSign(box,ref blockSign);

        internal static void StockSign(Rect box,ref Texture2D sign)
        {
            PrepareBlock(ref sign);
            GUI.DrawTexture(box,sign,ScaleMode.ScaleToFit);
        }

        static void PrepareBlock(ref Texture2D blockSign)
        {
            if(!blockSign)
            {
                const int size=64;
                blockSign=new Texture2D(size,size,TextureFormat.RGBA32,true) { name="Building stock", wrapMode=TextureWrapMode.Clamp };
                var pixels=new Color32[size*size];
                for(int i=0;i<pixels.Length;i++)
                {
                    float x=i%size-31.5f,y=i/size-31.5f, slope=Mathf.Abs(x)*.5f;
                    if(Mathf.Abs(x)>29 || Mathf.Abs(y)>31-slope) continue;
                    if(y>slope+1) pixels[i]=water;
                    else if(y<slope-1 && Mathf.Abs(x)>1)
                    {
                        float shade=x<0?.67f:.44f;
                        pixels[i]=new Color(water.r*shade,water.g*shade,water.b*shade);
                    }
                }
                blockSign.SetPixels32(pixels);
                blockSign.Apply(true,true);
            }
        }

        // Map handles clicks in Update, while inventory consumes IMGUI presses.
        // Both offer the same face to directional navigation.
        internal static Color KitButtonFace(Hands hands,Rect r,bool primary,bool first=false)
        {
            hands.Offer(r,first);
            return PaintKitButton(r,primary,hands.On(r));
        }

        internal static Color KitButtonFace(Rect r,bool hover,bool primary=false) => PaintKitButton(r,primary,hover);

        static Color PaintKitButton(Rect r,bool primary,bool hover)
        {
            var accent=hover?Ivory:Brass;
            Plate(r,primary?accent:hover?Burnished:Graphite);
            if(!primary) Plate(r,hover?Brass:SteelText,5,1);
            return primary?Graphite:Ivory;
        }

        // Lists that walk by line supply their own focus and handle the
        // confirm step once. Other windows use the Hands pointer as usual.
        bool KitButton(Rect r,string label,bool primary=false,bool? focus=null,bool warn=false,bool? first=null,string name=null,int size=17)
        {
            if(!focus.HasValue) game.Hands.Offer(r,first ?? primary,name);
            bool hover=focus ?? game.Hands.On(r);
            var accent=warn?CabinLight.Flare:Brass;
            var fill=primary ? hover && !focus.HasValue?Ivory:accent : hover?Burnished:Graphite;
            Plate(r,CabinLight.Alpha(fill,fill.a*presence));
            if(!primary) Plate(r,CabinLight.Alpha(hover || warn?accent:SteelText,presence),5,1);
            if(focus==true || hover && game.AtTitle && game.Hands.Directional) KitFocus(r);
            Text(r.x,r.y+(r.height-size-14)*.5f,label,size,primary?Graphite:warn?accent:Ivory,r.width,true);
            return focus.HasValue ? GUI.Button(r,GUIContent.none,GUIStyle.none) : game.Hands.Push(r);
        }

        void KitFocus(Rect r)
        {
            r.xMin-=2; r.yMin-=2; r.xMax+=2; r.yMax+=2;
            Plate(r,CabinLight.Alpha(Ivory,presence),6,1.5f);
        }

        // A prompt represents a bound action without taking pointer or pad focus.
        void KitButtonFace(Rect r,string translated,bool primary,bool hover=false)
        {
            var ink=PaintKitButton(r,primary,hover);
            Plain(r.x,r.y+(r.height-31)*.5f,translated,17,ink,r.width,TextAnchor.MiddleCenter);
        }

        // Leave a tenth of the shorter side clear, including room for the portrait shadow.
        static Rect RowIcon(Rect slot)
        {
            float pad=.1f*Mathf.Min(slot.width,slot.height);
            return new Rect(slot.x+pad,slot.y+pad,slot.width-2*pad,slot.height-2*pad);
        }

        const string UpgradedTool="Upgraded multi-tool";

        void KitImage(Inventory.Tool item,Rect r) => KitImage(ItemStack.Of(item),r);

        void KitImage(ItemStack stack,Rect r)
        {
            var image=game.Tools.Portrait(stack);
            if(!image) return;
            var shadow=r;
            shadow.y+=r.height*.034f;
            GUI.color=new Color(0,0,0,.52f);
            GUI.DrawTexture(shadow,image,ScaleMode.ScaleToFit);
            GUI.color=Color.white;
            GUI.DrawTexture(r,image,ScaleMode.ScaleToFit);
            if(stack.Fit==ClawFit.Upgraded)
                Text(r.xMax-16,r.y-5,"+",18,Brass,16,true);
            if(Stuff.IsOre(stack.Item))
                game.Map.Signs.Draw(new Vector2(r.x+8,r.y+8),19,PlaceKind.Ore,Ivory,Crafting.Plain(Stuff.Ore(stack.Item)));
        }

        readonly Inventory.Tool[] visorBelt=new Inventory.Tool[Inventory.BeltSize];
        (Inventory.Tool item,int slot,GripMode mode,bool level) visorHand;
        float beltUntil;

        // Keep both corners inside the same 16:9 frame on a wide display.
        static float VisorInset(float w) => Mathf.Max(36,(w-1422)*.5f+36);

        // Brief reminders beside the held tool on its first two draws this session.
        readonly System.Collections.Generic.Dictionary<Inventory.Tool,int> toolDraws=new();
        string toolKeys;
        float toolUntil;

        void ShowToolKeys(Inventory.Tool tool)
        {
            toolKeys=tool switch
            {
                Inventory.Tool.Mover => "Hold click   Dig",
                Inventory.Tool.Monocular => "Hold right click   Look",
                Inventory.Tool.Detector => "Hold right click   Scan",
                Inventory.Tool.Foam => "Hold click   Spray",
                _ => null
            };
            if(toolKeys==null || !game.Settings.hints) return;
            toolDraws.TryGetValue(tool,out int seen);
            if(seen>=2) { toolKeys=null; return; }
            toolDraws[tool]=seen+1;
            toolUntil=Time.unscaledTime+4;
        }

        void DrawPickups(float right,float bottom)
        {
            // Oldest first in storage, newest against the bottom edge.
            for(int i=game.Pickups.Count-1;i>=0;i--)
            {
                var row=game.Pickups[i];
                if(row.until<=Time.unscaledTime)
                {
                    game.Pickups.RemoveRange(0,i+1);
                    break;
                }
                face.fontSize=15;
                float width=StarMap.Measure(face,row.label)+44;
                float x=right-width;
                VisorStrip(new Rect(x,bottom-32,width,32));
                KitImage(row.item,new Rect(x+4,bottom-30,28,28));
                Text(x+35,bottom-31,row.label,15,Ivory,width-39,literal:true);
                bottom-=35;
            }
        }

        void DrawHotbar(float w,float h,float hudScale)
        {
            var kit=game.Pack;
            var held=kit.Held;
            int slot=-1;
            for(int i=0;i<Inventory.BeltSize;i++)
            {
                if(held!=Inventory.Tool.None && kit.Holding(i)) slot=i;
                if(visorBelt[i]==kit[i]) continue;
                visorBelt[i]=kit[i];
                beltUntil=Time.unscaledTime+3;
            }
            bool level=kit.Function==Inventory.Tool.Mover && game.Cutter.Levels;
            var hand=(held,slot,held==Inventory.Tool.Grip?kit.Mode:default,level);
            if(visorHand!=hand)
            {
                if(visorHand.item!=held || visorHand.mode!=hand.Item3) ShowToolKeys(kit.Function);
                visorHand=hand;
                beltUntil=Time.unscaledTime+3;
            }
            if(kit.ScannerEquipped && kit.Scanner.Aiming) toolKeys=null;
            float inset=VisorInset(w);
            using var type=Printed();
            float pickupBottom=h-112;
            if(held!=Inventory.Tool.None)
            {
                string name=held==Inventory.Tool.Fitting?HomeShape.Name(kit.HeldFitting):
                    kit.HeldFit==ClawFit.Upgraded?UpgradedTool:Crafting.Plain(held);
                string mode=held==Inventory.Tool.Grip?kit.Mode.ToString():"";
                if(game.CanSwitchLamp) mode=game.Hands.Prompt(kit.LampOn?"E   Switch off":"E   Switch on");
                if(level) mode+="   Level";
                var r=new Rect(w-inset-263,h-100,263,64);
                // Reserve the reminder row even after it fades. Leave room for hand
                // motion so the card stays still through ordinary digging strokes.
                var glass=ToolGlass(h,hudScale);
                if(glass.Overlaps(new Rect(r.x,r.y-30,r.width,r.height+30)))
                    r.y=Mathf.Min(h*.68f,glass.yMin)-r.height;
                // Keep the reminder space even when the reminder fades.
                pickupBottom=r.y-36;
                if(game.Pickups.Count>0 && glass.xMax>w-inset-300 && glass.yMax>pickupBottom-175)
                    pickupBottom=Mathf.Min(pickupBottom,glass.yMin-6);
                if(toolKeys!=null && Time.unscaledTime<toolUntil && game.Settings.hints)
                {
                    // The handheld detector rim runs just above the card while aiming.
                    if(held==Inventory.Tool.Detector) mode=toolKeys;
                    else Text(r.x,r.y-30,toolKeys,14,Ivory,r.width,true);
                }
                VisorCard(r,true,true,SteelText,Graphite);
                KitImage(slot>=0?kit.At(slot):ItemStack.Of(held),new Rect(r.x+6,r.y+5,54,54));
                Text(r.x+66,r.y+(mode.Length>0?4:17),name,16,Ivory,192);
                if(mode.Length>0) Text(r.x+66,r.y+31,mode,15,Brass,held==Inventory.Tool.Detector?192:150);
            }
            DrawPickups(w-inset,pickupBottom);
            if(game.FreePoints==0 && Time.unscaledTime>=beltUntil && !(questCard.width>0 && visorPlan.Stage==QuestStage.Select)) return;
            const float span=91*(Inventory.BeltSize-1)+84;
            float scale=Mathf.Min(65f/84,(w-2*(inset+273))/span);
            if(scale<=0) return;
            var matrix=GUI.matrix;
            GUI.matrix=matrix*Matrix4x4.TRS(new Vector3((w-span*scale)*.5f,h-36-84*scale),Quaternion.identity,new Vector3(scale,scale,1));
            for(int i=0;i<Inventory.BeltSize;i++)
            {
                // The belt hangs in the same curve, its ends a little higher.
                float off=Mathf.Abs(i*2-Inventory.BeltSize+1)/(Inventory.BeltSize-1f);
                KitSlot(kit,i,new Rect(i*91,-VisorCurve*off*off,84,84),true);
            }
            if(game.FreePoints>0)
            {
                string key=game.Hands.OnPad?Hands.Sign(game.Settings.Physical(Ctx.Feet,Btn.Up)).ToString():KeyMap.Cap(KeyMap.Place.Foot,"Tab");
                Plate(new Rect(span-74,-49,74,36),Graphite);
                Text(span-74,-48,key,18,Ivory,48,true);
                PointMark(span-15,-31);
            }
            GUI.matrix=matrix;
        }

        void InventorySlot(Inventory kit,int i)
        {
            var r=kit.PageSlot(i);
            KitSlot(kit,i,r,false);
        }

        void KitSlot(Inventory kit,int i,Rect r,bool visor)
        {
            var stack=kit.At(i);
            var item=stack.Item;
            bool empty=stack.Empty;
            bool shut=i<Inventory.SlotCount && !kit.Store.Takes(i,Inventory.Tool.Kit);
            if(shut && empty) return;
            if(!visor) game.Hands.Offer(r,i==kit.Selected);
            bool ghost=!visor && kit.Moving && kit.Dragging==i && kit.Amount>=kit.Crates(i);
            bool over=!visor && kit.Hover==i && !ghost && (kit.Moving || !empty || kit.Printer!=null && game.Hands.OnPad);
            bool belt=i<Inventory.BeltSize;
            bool held=!empty && belt && kit.Holding(i);
            bool selected=visor?held:kit.Selected==i && !ghost;
            float x=r.x,y=r.y,size=r.width/84;
            if(visor) VisorSlot(r,held);
            else if(i>=Inventory.SlotCount && (empty || ghost) && !over && !selected) Well(r,Finish.Vacant);
            else SlotPlate(r,over,selected,held,empty||ghost);
            if(belt) Text(x+1,y-4,BeltKeys[i],13,selected||held?Brass:SteelText,16,true);
            if(empty || ghost)
            {
                if(i>=Inventory.SlotCount && i-Inventory.SlotCount<kit.Beside.Hangers && !over && !ghost)
                    Text(x,y+(r.height-29)*.5f,"Hanger",15,SteelText,r.width,true);
                if(over || ghost)
                {
                    Fill(x+34*size,y+41*size,16,2,over?Brass:SteelText);
                    Fill(x+34*size+7,y+41*size-7,2,16,over?Brass:SteelText);
                }
                return;
            }
            int count=kit.Crates(i)-(!visor && kit.Moving && kit.Dragging==i?kit.Amount:0);
            float top=belt?10:4;
            KitImage(stack,kit.Oven!=null && i>=Inventory.SlotCount && i<Inventory.StripStart?RowIcon(r):
                new Rect(x+4,y+top,r.width-8,r.height-top-(count>1?16:6)));
            var plan=visor?visorPlan:packPlan;
            if((!visor || questCard.width>0) && plan.Stage is QuestStage.Belt or QuestStage.Select or QuestStage.Wear &&
                plan.Slot==i && stack.Fitting==plan.Machine && !kit.Moving &&
                (visor || kit.Selected!=i || kit.Beside!=null))
                MarkQuestControl(r);
            // No pocket any more. It can only be taken out.
            if(shut) Plate(r,CabinLight.Alpha(Inset,.55f));
            if(held && !visor) Fill(r.center.x-11,y+2,22,3,Brass);
            bool crated=kit.Crated(i,out var shelf,out int crate);
            if(over && kit.Dragging<0)
            {
                float kg=crated?shelf.Weight(crate,count):stack.Kg;
                card=(r,item,count,kg,stack.Fit==ClawFit.Upgraded?UpgradedTool:
                    item==Inventory.Tool.Fitting?HomeShape.Name(stack.Fitting):null,
                    Stuff.IsOre(item)?Stuff.Word(Stuff.Grade(stack))+" grade":null);
            }
            bool part=crated && shelf.Part(crate);
            if(count>1)
            {
                string number=count.ToString();
                float width=Measured(number,14)+10, bottom=r.yMax-(part?7:2);
                Plate(new Rect(r.xMax-width-2,bottom-18,width,18),Inset,4);
                Text(r.xMax-width-2,bottom-23,number,14,Ivory,width,true);
            }
            if(part)
            {
                Fill(x+14*size,r.yMax-4,56*size,2,Lip);
                Fill(x+14*size,r.yMax-4,56*size*shelf.Rest/Items.KitKg,2,water);
            }
            if(visor) return;
            if(Items.Tank(item) is >0 and double tank)
            {
                Fill(x+14*size,r.yMax-8,56*size,2,Lip);
                Fill(x+14*size,r.yMax-8,56*size*(float)(stack.Charge/tank),2,water);
            }
            else if(item==Inventory.Tool.Canister)
                Fill(x+14*size,r.yMax-8,56*size*stack.OilLevel,2,Brass);
            else if(item==Inventory.Tool.Foam)
            {
                Fill(x+14*size,r.yMax-8,56*size,2,Lip);
                Fill(x+14*size,r.yMax-8,56*size*(float)(1-stack.Charge/Items.Can),2,water);
            }
        }

        (int revision,int hose,int detector,int lens)? shownGrip;

        // Collect the hit inside the panel, then paint outside its clip after all
        // the controls. The card never takes input or a place in pad navigation.
        (Rect slot,Inventory.Tool item,int count,float kg,string title,string note) card;

        internal Almanac.Entry FocusedEntry(Almanac book)
        {
            var kit=game.Pack;
            if(kit.Dragging>=0) return null;
            var item=CardItem;
            int chosenPrint=kit.LockerSite!=null?suitPrint:shipPrint;
            if(item==Inventory.Tool.None && kit.Recipes && (uint)chosenPrint<Print.Table.Length)
                item=Print.Table[chosenPrint].Makes;
            if(item==Inventory.Tool.None && !kit.Recipes)
                item=kit.At(kit.Hover>=0?kit.Hover:kit.Beside==null?kit.Selected:-1).Item;
            if(item==Inventory.Tool.Fitting) return book.Machine(kit.At(kit.Hover>=0?kit.Hover:kit.Selected).Fitting);
            if(Items.Known(item)) return book.Item(item);
            if(kit.LockerSite!=null && kit.LockerSite.Fittings.TryGetValue(kit.Locker,out var machine))
                return book.Machine(machine.Kind);
            return book.Named(kit.Recipes?"Printer":kit.BesideName);
        }

        void CardAt(Rect r,Inventory.Tool item,int count=1,string note=null)
        {
            if(game.Hands.On(r)) card=(r,item,count,count*Items.Of(item).Kg,null,note);
        }

        readonly System.Collections.Generic.List<(string text,int size,float offset,Color color)> cardLines=new();
        (Inventory.Tool item,bool pad,bool sony,int revision,int breathing) wrappedCard;
        float cardHeight;
        internal Inventory.Tool CardItem { get; private set; }

        void DrawCard(float w,float h)
        {
            if(Event.current.type!=EventType.Repaint) return;
            CardItem=game.Pack.Dragging<0?card.item:Inventory.Tool.None;
            // ReadPad selects the focused stack. Its details already have a place below the belt.
            if(CardItem==Inventory.Tool.None || game.Pack.Beside==null && InlineCard(game.Pack)) return;
            ref readonly var info=ref Items.Of(card.item);
            const float width=374, inner=width-32, gap=10;
            var slot=card.slot;
            slot.position+=new Vector2(w-game.Pack.PageWidth,h-Inventory.Height)*.5f;
            float pointerY=game.Hands.OnPad?slot.center.y:(Screen.height-game.Hands.Point.y)/GUI.matrix.m00;
            // Keep the product and its costs visible when inspecting a recipe.
            float x=slot.xMax+gap;
            if(x+width>w-gap || game.Pack.Recipes && card.slot.x>=612) x=slot.xMin-gap-width;
            var key=(card.item,game.Hands.OnPad,game.Hands.Sony,game.Settings.Revision,game.PilotRanks().breathing);
            if(wrappedCard!=key)
            {
                wrappedCard=key;
                cardLines.Clear();
                cardHeight=48;
                Wrap(info.Purpose,16,Ivory);
                Wrap(Items.Detail(card.item,key.breathing),15,water);
            }
            bool send=game.Pack.CanSend(game.Pack.Hover);
            float height=cardHeight+46+(send?29:0);
            float bottom=game.Pack.Beside==null?h:(h-Inventory.Height)*.5f+649;
            float y=Mathf.Clamp(pointerY-25,gap,bottom-height-gap);
            var box=new Rect(x,y,width,height);
            CardPlate(box,card.title??Crafting.Plain(card.item),Brass);
            foreach(var line in cardLines) Text(x+16,y+line.offset,line.text,line.size,line.color,inner);
            float top=y+cardHeight;
            Fill(x+16,top+6,inner,1,Lip);
            string weight=StackWeight(card.kg);
            Text(x+16,top+10,$"× {card.count}     /     {weight}"+(card.note==null?"":"     /     "+card.note),16,SteelText,inner);

            if(send)
            {
                string sign=game.Hands.OnPad?Hands.Sign(game.Settings.Physical(Ctx.Pack,Btn.Triangle)).ToString():
                    KeyMap.Cap(KeyMap.Place.Foot,"T");
                Text(x+16,top+40,sign+"   Send",15,Brass,inner);
            }

            void Wrap(string words,int size,Color color)
            {
                if(string.IsNullOrEmpty(words)) return;
                face.fontSize=size;
                string line="";
                foreach(string word in words.Split(' ',StringSplitOptions.RemoveEmptyEntries))
                {
                    string next=line.Length==0?word:line+" "+word;
                    if(PadSigns.Measure(game.Hands.Say(next),game.Hands.Sony,face)>inner-6 && line.Length>0)
                    {
                        cardLines.Add((line,size,cardHeight-7,color));
                        cardHeight+=size+5;
                        line=word;
                    }
                    else line=next;
                }
                cardLines.Add((line,size,cardHeight-7,color));
                cardHeight+=size+11;
            }
        }

        int supplyPage;
        readonly System.Collections.Generic.List<Inventory.Tool> supplies=new();

        void DrawSupplies(Inventory kit)
        {
            // Freight goes straight into the hands at the ship printer. It has no pack slot.
            if(supplies.Count==0)
                for(int i=1;i<Stuff.Range;i++)
                {
                    var item=(Inventory.Tool)i;
                    if(Items.Known(item) && item is not (Inventory.Tool.Box or Inventory.Tool.Satellite or Inventory.Tool.Fitting)) supplies.Add(item);
                }
            const int size=ItemStore.Locker;
            int pages=(supplies.Count+size-1)/size;
            Text(648,99,"Add to pack",20,Ivory,215);
            Text(1040,102,$"{supplyPage+1} / {pages}",15,SteelText,84,true);
            for(int i=0;i<size && supplyPage*size+i<supplies.Count;i++)
            {
                var item=supplies[supplyPage*size+i];
                var r=new Rect(648+83*(i%6),145+83*(i/6),77,77);
                game.Hands.Offer(r,false);
                WindowRow(r,hover:game.Hands.On(r));
                KitImage(item,RowIcon(r));
                CardAt(r,item,1,"Free");
                if(game.Hands.Push(r)) kit.AddCreativeItem(game,item);
            }
            if(KitButton(new Rect(648,596,146,42),"Previous")) supplyPage=(supplyPage+pages-1)%pages;
            if(KitButton(new Rect(994,596,146,42),"Next")) supplyPage=(supplyPage+1)%pages;
        }

        void DrawInventory(float w,float h)
        {
            using var type=Printed();
            var kit=game.Pack;
            card=default;
            game.Hands.Page(kit.Recipes?5:4);
            Fill(0,0,w,h,CabinLight.Alpha(Inset,.68f));
            h=WindowHeight/kit.PageScale;
            GUI.BeginGroup(kit.PageRect(w,h));
            bool two=kit.Beside!=null;
            UpdatePackQuest();
            DrawPackPanel(kit);
            var pane=kit.RightPane;
            pane.height=kit.StorageHeight;
            WindowFrame(pane,clipped:true);
            if(kit.Recipes) DrawPrinter(kit.Printer);
            for(int i=0;i<(two?Inventory.Total:Inventory.SlotCount);i++) if(kit.Shown(i)) InventorySlot(kit,i);

            var stack=kit.At(kit.Selected);
            var item=stack.Item;
            var offer=kit.ChoosingItems?null:kit.GripOffer();
            if(kit.Oven!=null) DrawOven(kit);
            if(kit.ChoosingItems)
            {
                DrawSupplies(kit);
                if(packPlan.Stage is QuestStage.Craft or QuestStage.Supplies) QuestDiamond(new Vector2(386,33));
            }
            else if(two && kit.Oven==null) DrawBeside(kit);
            DrawItem(kit,item,two);
            if(offer==null && kit.Printer==null && kit.Oven==null && kit.Dragging<0 && Outfits.Suited(game.Outfit) &&
                item is not (Inventory.Tool.Thread or Inventory.Tool.CoatedThread) &&
                KitButton(new Rect(24,582,273,42),"Take off "+Outfits.Of(game.Outfit).Name)) game.TakeOff();

            if(Event.current.type==EventType.Repaint) shownGrip=offer;
            if(offer is { } parts)
            {
                void Mark(int slot,string label)
                {
                    var r=kit.PageSlot(slot);
                    Plate(new Rect(r.x+3,r.yMax-25,r.width-6,22),Graphite);
                    Text(r.x,r.yMax-26,label,11,Brass,r.width,true);
                }
                Mark(parts.hose,"Multi-tool");
                Mark(parts.detector,"Free");
                Mark(parts.lens,"Free");
                if(KitButton(new Rect(24,582,273,42),"Combine three tools") && shownGrip is { } shown)
                    kit.MakeGrip(shown);
            }
            DrawPackFooter(kit,two);
            if(two && kit.Printer!=null)
            {
                if(kit.Dragging<0 && KitButton(new Rect(648,14,156,44),"Recipes")) kit.SwitchPrinter(game);
            }
            else if(kit.Printer==null && !kit.ChoosingItems && (!two || kit.Racks!=null))
            {
                if(!two)
                {
                    if(kit.CraftTab) DrawPackCraft(kit);
                    else DrawAttributes(kit);
                }
                DrawPackTabs(kit,two);
            }
            GUI.EndGroup();
            DrawCard(w,h);
            if(kit.Moving)
            {
                var pos=kit.Pointer+(game.Hands.OnPad?new Vector2(26,-26):Vector2.zero);
                var tile=new Rect(pos.x-46,pos.y-46,92,92);
                Well(tile,Finish.Selected);
                KitImage(kit.At(kit.Dragging),new Rect(pos.x-39,pos.y-39,78,78));
                if(kit.Crates(kit.Dragging)>1) Text(pos.x-10,pos.y+18,kit.Amount.ToString(),20,Ivory,50,true);
            }
        }

        void DrawPackTabs(Inventory kit,bool storage)
        {
            Fill(648,68,492,1,Lip);
            bool tab(Rect box,string label,bool active)
            {
                if(active || kit.Dragging>=0)
                {
                    KitButtonFace(box,label,false,false);
                    if(active) Fill(box.x,box.yMax-3,box.width,3,Brass);
                    return false;
                }
                return KitButton(box,label);
            }
            var attributes=new Rect(648,14,166,44);
            if(tab(attributes,"Attributes",!storage && !kit.CraftTab)) kit.SelectPackPage(false);
            if(game.FreePoints>0) PointMark(attributes.xMax-5,attributes.y+5);
            var craft=new Rect(824,14,150,44);
            if(game.Build!=null)
            {
                if(tab(craft,"Craft",kit.CraftTab)) kit.SelectPackPage(true);
                if(!kit.CraftTab && packPlan.Stage is QuestStage.Craft or QuestStage.Supplies) MarkQuestControl(craft);
            }
            if((storage || kit.StockTab) && tab(new Rect(984,14,156,44),"Storage",storage))
                kit.ReturnToStock(game);
        }

        void DrawSoilPacking(Inventory kit)
        {
            ref var job=ref kit.Packing;
            float soil=game.Cutter.Hopper;
            bool room=kit.Store.Room(Inventory.Tool.Kit,Inventory.BeltSize)>=0;
            Fill(648,350,492,1,Lip);
            Text(648,370,"Building crate",22,Brass,310);
            Text(958,373,$"{Items.KitKg} blocks",17,Ivory,182,true);
            Text(648,408,"Pack soil by hand. A powered soil press is 10 times faster.",16,SteelText,492);
            KitImage(ItemStack.Of(Inventory.Tool.Kit),new Rect(648,457,80,80));
            Text(744,464,$"{SoilPacking.Soil*1000:0} L of soil per crate",18,Ivory,390);
            Text(744,496,$"{Mathf.FloorToInt(soil*1000):N0} L in the multi-tool",16,water,390);
            int left=Mathf.CeilToInt(SoilPacking.Duration-job.Seconds);
            Text(648,548,job.Waiting?"Finishing crate":job.Running?
                $"Next crate in {left/60}:{left%60:00}":$"{left/60} min {left%60} s per crate",17,Ivory,492);
            Fill(648,582,492,6,Lip);
            if(job.Seconds>0) Fill(648,582,492*job.Seconds/SoilPacking.Duration,6,Brass);
            string why=job.Ready?"Free a slot for the finished crate":!room?"Free a pack slot":
                soil<SoilPacking.Soil?"Dig soil with the multi-tool":null;
            Text(648,605,why??$"{HomeLedger.Carried(kit.Store)} blocks in your pack",17,why==null?water:CabinLight.Flare,492);
            if(kit.Dragging>=0 || job.Waiting || !job.Running && why!=null) return;
            if(KitButton(new Rect(856,666,284,44),job.Running?"Stop packing":"Start packing",true,first:false))
            {
                if(job.Running) job.Stop();
                else job.Running=true;
            }
        }

        void DrawPackCraft(Inventory kit)
        {
            var choices=HomeRecipe.Choices;
            int columns=choices.Length<=5?choices.Length:(choices.Length+1)/2;
            float pitch=500f/columns;
            float height=choices.Length<=5?192:92;
            void Choice(HomeKind kind,int index)
            {
                float x=648+index%columns*pitch, y=86+index/columns*(height+8);
                var tile=new Rect(x,y,pitch-8,height);
                bool selected=kit.RecipeKind==kind;
                bool over=kit.Dragging<0 && game.Hands.On(tile);
                game.Hands.Offer(tile,false);
                WindowRow(tile,selected,over);
                if(over && game.Hands.OnPad) KitFocus(tile);
                KitImage(ItemStack.Case(kind),new Rect(x+5,y+5,tile.width-10,height-36));
                Text(x,tile.yMax-28,HomeShape.Name(kind),columns==5?14:16,selected?Brass:Ivory,tile.width,true);
                if((packPlan.Stage is QuestStage.Craft or QuestStage.Supplies) && packPlan.Machine==kind && !selected)
                    MarkQuestControl(tile);
                if(kit.Dragging<0 && game.Hands.Push(tile) && !selected)
                {
                    kit.RecipeKind=kind;
                }
            }
            for(int i=0;i<choices.Length;i++) Choice(choices[i],i);
            var soil=new Rect(648,286,492,48);
            bool overSoil=kit.Dragging<0 && game.Hands.On(soil);
            game.Hands.Offer(soil,false);
            KitRow(soil,kit.RecipeKind==HomeKind.None,overSoil);
            if(overSoil && game.Hands.OnPad) KitFocus(soil);
            BlockSign(new Rect(656,290,40,40));
            Text(708,297,"Building blocks",17,Ivory,230);
            Text(927,297,kit.Packing.Ready?"Crate ready":kit.Packing.Running?
                $"Packing   {kit.Packing.Seconds/SoilPacking.Duration:P0}":"By hand",17,Brass,195,true);
            if(kit.Dragging<0 && game.Hands.Push(soil)) kit.RecipeKind=HomeKind.None;
            if(kit.RecipeKind==HomeKind.None) { DrawSoilPacking(kit); return; }
            var kind=kit.RecipeKind;
            var quote=game.Build.Recipe(kind,out var sourceHome);
            bool furnace=kind==HomeKind.Furnace;
            string name=HomeShape.Name(kind);
            Fill(648,350,492,1,Lip);
            Text(648,370,name,22,Brass,320);
            Text(1020,373,StackWeight(HomeShape.Kg(kind)),17,Ivory,120,true);
            string detail=kind switch
            {
                HomeKind.Furnace=>"Melts ore into bars.",
                HomeKind.PowerPost=>"Connects a parked ship to home power.",
                HomeKind.Shelf=>"Fits on a wall.",
                _=>"Fits on a floor."
            };
            Text(648,408,detail,16,SteelText,492);

            bool pending=kit.Store.Reserved>=0;
            if(kit.CraftSlot>=0 && kit.At(kit.CraftSlot).Fitting!=kind) kit.ClearCraft();
            bool made=kit.CraftSlot>=0;
            int cost=quote.Cost.Blocks;
            var (remaining,sent)=made?kit.CraftBalance:quote.Balance;
            WindowRow(new Rect(648,463,492,76),false,false);
            BlockSign(new Rect(658,473,56,56));
            Text(728,469,cost==0?"Blocks":made?$"{cost} blocks spent":$"Costs {cost} blocks",18,Ivory,218);
            Text(946,483,cost==0?"Free":$"{quote.Blocks} available",20,!made && remaining<0?CabinLight.Flare:water,182,true);
            if(cost>0)
            {
                string source=quote.Home>0?$"Home {quote.Home}    ":"";
                if(quote.Ship>0) source+=$"{game.Hull.Name} {quote.Ship}    ";
                if(quote.Carried>0) source+=$"Pack {quote.Carried}";
                Text(728,500,source.Length==0?"None in reach":source,14,SteelText,314);
                int post=HomeCost.Of(HomeKind.PowerPost).Blocks;
                string balance=remaining<0?$"Need {-remaining} more blocks":$"{remaining} blocks left";
                if(sent>0) balance=$"{remaining} left here. {sent} {(made?"sent":"go")} to {game.Hull.Name}.";
                if(furnace) balance+=(sent>0?" ":". ")+$"A power post costs {post}.";
                Text(648,554,balance,16,remaining<(furnace?post:0)?Brass:SteelText,492);
                if(quote.Cost.Steel>0)
                {
                    int bars=quote.Cost.Steel;
                    string steel=made?$"{bars} steel spent":$"Steel in pack   {quote.Steel} / {bars}";
                    Text(896,sent>0?576:554,steel,16,!made && quote.Steel<bars?CabinLight.Flare:SteelText,244,true);
                }
            }

            int slot=made?kit.CraftSlot:quote.Slot;
            string destination=slot<0?"Pack full":slot<Inventory.BeltSize?$"Belt {slot+1}":$"Pack slot {slot-Inventory.BeltSize+1}";
            if(made) destination=slot<Inventory.BeltSize?$"{name} on belt {slot+1}":
                kit.FreeBelt(Inventory.Tool.Fitting)<0?$"{name} in pack. Free a belt slot.":$"{name} in pack. Move it to the belt.";
            else if(pending) destination="Waiting for crew";
            else if(quote.Why==HomeRefusal.Stock)
                destination=quote.Ship==0 && game.Home.Ledger.Stock(game.FreightPeer)>0?
                    (game.Build.StopJets(sourceHome)??$"Park within {HomeLedger.Hose} m to use ship blocks")+".":"";
            if(kit.Dragging<0 && slot>=0 && packPlan.Stage is not (QuestStage.Select or QuestStage.Belt) &&
                (made || quote.Why==HomeRefusal.None && !pending))
            {
                var r=kit.PageSlot(slot);
                if(!made && slot<Inventory.BeltSize)
                {
                    KitImage(ItemStack.Case(kind),new Rect(r.x+6,r.y+10,r.width-12,r.height-16));
                    Plate(r,CabinLight.Alpha(Inset,.55f));
                }
                Plate(r,Brass,5,2);
            }
            bool wanted=(packPlan.Stage is QuestStage.Craft or QuestStage.Supplies) && packPlan.Machine==kind;
            if(wanted && quote.Why is HomeRefusal.Stock or HomeRefusal.Steel)
            {
                QuestDiamond(quote.Why==HomeRefusal.Stock?new Vector2(657,473):new Vector2(908,568));
                var lack=quote.Cost.Beyond(new HomeCost(quote.Blocks,quote.Steel));
                WrappedLines(new Rect(648,590,492,0),game.QuestShortfall(lack,game.Home.NearestOwn(120)),15,Ivory);
            }
            else Text(648,599,kit.CraftError??destination,17,slot<0 || kit.CraftError!=null?CabinLight.Flare:Brass,492);
            Fill(648,644,492,1,Lip);
            var button=new Rect(856,666,284,44);
            string label="Craft "+name.ToLowerInvariant();
            bool enabled=quote.Why==HomeRefusal.None && kit.Dragging<0 && !pending;
            if(enabled && game.Hands.OnPad) label=Hands.Sign(game.Settings.Physical(Ctx.Pack,Btn.Cross))+"   "+label;
            if(!enabled)
                Text(button.x,672,quote.Slot<0?"Free a pack slot":label,17,SteelText,button.width,true);
            else if(KitButton(button,label,true,first:false))
            {
                game.Build.Craft(kind);
            }
            if(wanted && (enabled || quote.Why==HomeRefusal.Pack))
                QuestDiamond(new Vector2(button.x-23,button.center.y));
        }

        static string StackWeight(float kg) => kg>0 && kg<.001f?$"{kg*1000000:0} mg":
            kg>0 && kg<1?$"{kg*1000:0.#} g":$"{kg:0.##} kg";

        void DrawPackPanel(Inventory kit)
        {
            var panel=new Rect(0,0,612,Inventory.Height);
            WindowFrame(panel,clipped:true);
            if(!emblem) emblem=Insignia();
            GUI.DrawTexture(new Rect(22,12,44,44),emblem);
            Text(78,14,"Inventory",25,Ivory,130);
            if(game.Creative && kit.Printer==null && kit.Beside==null &&
                KitButton(new Rect(210,12,154,42),kit.ChoosingItems?(kit.CraftTab?"Craft":"Attributes"):"Creative items"))
                kit.ToggleItems(game);
            Fill(24,68,563,1,Lip);
            Text(24,79,"Pack",19,Ivory,90);
            Text(92,82,kit.StoredCount,15,SteelText,72);
            var load=game.Load;
            float allowance=game.AttributeValue(PilotAttribute.Strength);
            float pace=load.PaceAt(allowance);
            Text(164,80,$"Total load   {load.Kg:0.0} kg",17,Ivory,178,true);
            if(pace<1)
            {
                Text(342,81,Burden.Slowdown(pace),15,pace>.6f?Brass:CabinLight.Flare,245,true);
                float excess=load.Kg-allowance;
                bool furnace=excess<=HomeCost.Of(HomeKind.Furnace).Kg &&
                    Array.Exists(kit.Store.Slots,s=>!s.Empty && s.Fitting==HomeKind.Furnace);
                string remedy=furnace?"Place the furnace":
                    game.HandsKg>=excess?"Set down your cargo":
                    $"Store {Mathf.Ceil(excess*10)/10:0.#} kg";
                Text(370,10,$"Full pace up to {allowance:0} kg",15,SteelText,217,true);
                Text(370,34,remedy,15,Brass,217,true);
            }
            Text(24,334,"Belt",19,Ivory,100);
            if(kit.Dragging<0)
            {
                string hint=game.Hands.OnPad?
                    $"Press {Hands.Sign(game.Settings.Physical(Ctx.Pack,Btn.Cross))} to take the selected belt item in hand":
                    "Press a belt number to take that item in hand";
                Text(216,337,hint,14,SteelText,371,true);
            }
            Fill(24,457,563,1,Lip);
        }

        (string item,string action,string effect) TransferPreview(Inventory kit)
        {
            bool pad=game.Hands.OnPad;
            if(!pad && kit.OutsidePack) return ("",$"Release to drop {kit.Amount}","");
            string button=pad?$"{Hands.Sign(game.Settings.Physical(Ctx.Pack,Btn.Square))} ":"";
            return kit.Destination(game.Load,game.AttributeValue(PilotAttribute.Strength),button);
        }

        void DrawPackFooter(Inventory kit,bool two)
        {
            char Sign(Btn button) => Hands.Sign(game.Settings.Physical(Ctx.Pack,button));
            bool pad=game.Hands.OnPad;
            string action=pad?$"{Sign(Btn.Square)} Lift":"Drag to move";
            string back=pad?$"{Sign(Btn.Circle)} Back":$"{KeyMap.Cap(KeyMap.Place.Foot,"Tab")}   Close";
            if(kit.Moving)
            {
                if(two)
                {
                    var preview=TransferPreview(kit);
                    action=preview.item.Length==0?preview.action:$"{preview.item} / {preview.action}";
                    if(preview.effect.Length>0) action+=" / "+preview.effect;
                }
                else if(pad) action=$"{Sign(Btn.Square)} Place {kit.Amount}";
                else action=kit.OutsidePack?$"Release to drop {kit.Amount}":
                    kit.Hover<0 || kit.Hover==kit.Dragging?"Choose a destination":
                    $"Release to place {kit.Amount}   /   "+(kit.Hover<Inventory.BeltSize?"Belt":"Pack");
                back=pad?$"{Sign(Btn.Circle)} Cancel":$"{BackKey}   Cancel";
                if(!pad && kit.Crates(kit.Dragging)>1)
                    back=$"{Hands.MouseWheel} Adjust amount   "+back;
            }
            Fill(24,644,563,1,Lip);
            // Long transfer previews can use the full row above the Close button.
            face.fontSize=15;
            bool wide=kit.Moving && two && PadSigns.Measure(action,game.Hands.Sony,face)>427;
            Text(24,wide?646:656,action,wide?14:15,kit.Moving?Brass:Ivory,wide?563:433,height:wide?20:29);
            Text(24,688,back,14,SteelText,433);
            if(KitButton(new Rect(466,666,121,44),"Close")) kit.Close(game);
        }

        (int slot,int revision,Inventory.Tool item) shownThread;

        void DrawThread(Inventory kit,Inventory.Tool item)
        {
            if(kit.Dragging>=0) return;
            var offer=(kit.Selected,kit.Store.Revision,item);
            if(Event.current.type==EventType.Repaint) shownThread=offer;
            bool spin=item==Inventory.Tool.Cuttings;
            if(item==Inventory.Tool.Thread)
            {
                if(!game.Creative && kit.Store.Holds(Inventory.Tool.LeafturnerShell)==0)
                    Text(24,589,"Coating needs 1 pinch of shells",15,SteelText,300,true);
                else if(KitButton(new Rect(24,582,273,42),game.Creative?"Make coated thread":"Coat with 1 pinch of shells") && shownThread==offer)
                    kit.Sew(kit.Selected,kit.Store.Revision,true);
            }
            if(!game.Creative && !spin && (kit.Store.Holds(Inventory.Tool.Steel)==0 || kit.Store.Holds(Inventory.Tool.Carbon)==0))
                Text(314,589,"Pack 1 steel and 1 carbon",17,SteelText,300,true);
            else if(KitButton(new Rect(314,582,273,42),spin?game.Creative?"Spin thread":"Spin 1 cutting into thread":"Sew cargo strap",true) &&
                shownThread==offer && !kit.Sew(kit.Selected,kit.Store.Revision))
                game.CrewNotice("Check pack space and pending transfers");
        }

        (Inventory.Tool item,string detail,string line) inlineDetail;
        bool InlineCard(Inventory kit) => game.Hands.OnPad && kit.Hover==kit.Selected &&
            kit.Hover>=0 && kit.Dragging<0 && card.item!=Inventory.Tool.None;

        void DrawItem(Inventory kit,Inventory.Tool item,bool two)
        {
            if(item==Inventory.Tool.None) { Text(24,477,"Empty slot",18,SteelText,304); return; }
            ref readonly var about=ref Items.Of(item);
            bool oxygen=item==Inventory.Tool.Cartridge;
            bool held=kit.Holding(kit.Selected);
            bool stored=kit.Selected>=Inventory.BeltSize;
            var stack=kit.At(kit.Selected);
            float kg=kit.Crated(kit.Selected,out var shelf,out int index)?shelf.Weight(index,kit.Crates(kit.Selected)):stack.Kg;
            string title=stack.Fit==ClawFit.Upgraded?UpgradedTool:
                item==Inventory.Tool.Fitting?HomeShape.Name(stack.Fitting):Crafting.Plain(item);
            Text(24,467,title,20,Ivory,405);
            Text(451,470,StackWeight(kg),16,Brass,136,true);
            bool thread=item is Inventory.Tool.Thread or Inventory.Tool.CoatedThread;
            string detail=thread?$"Straps left   {Stuff.ThreadLife(item)-stack.Charge} / {Stuff.ThreadLife(item)}":
                item==Inventory.Tool.Canister?$"{stack.Charge:0} g oil   /   20 L capacity":
                oxygen?kit.Charge:Stuff.IsOre(item)?$"{Stuff.Word(Stuff.Grade(stack))} grade    {about.Spec}":Items.Specification(item,game.PilotRanks().breathing);
            if(two && item==Inventory.Tool.Kit) detail=kit.Sum;
            if(InlineCard(kit))
            {
                if(inlineDetail.item!=item || inlineDetail.detail!=detail)
                {
                    string extra=Items.Detail(item,game.PilotRanks().breathing);
                    string line=detail+"     /     "+extra;
                    inlineDetail=(item,detail,extra!=detail && Measured(line,14)<=563?line:detail);
                }
                detail=inlineDetail.line;
            }
            Text(24,500,detail,14,water,563);
            Paragraph(new Rect(24,532,563,two && !Outfits.Is(item) && !Outfits.Suited(game.Outfit)?96:46),kit.Delivery??about.Purpose,15,SteelText);
            if(two && !kit.CanWear(kit.Selected)) return;
            string action=Outfits.Is(item)?"Put on":stored?"Move to belt":oxygen?!Outfits.Suited(game.Outfit)?"No suit":kit.Ready?"Refill suit":kit.Reserve>0?"Suit full":"Spare air empty":held?"Stow":"Equip";
            if(kit.Printer==null && (thread || item==Inventory.Tool.Cuttings)) DrawThread(kit,item);
            if(Stuff.Loose(item)) return;
            if(stored && !Outfits.Is(item) && kit.FreeBelt(item)<0)
                Text(314,589,"Free a belt slot",17,SteelText,300,true);
            else if(kit.Dragging>=0 || !stored && oxygen && !kit.Ready)
                Text(314,589,action,17,SteelText,300,true);
            else
            {
                var button=new Rect(314,582,273,42);
                if(KitButton(button,action,kit.Printer==null)) kit.Use(game,kit.Selected);
                if(packPlan.Stage is QuestStage.Belt or QuestStage.Select or QuestStage.Wear && packPlan.Slot==kit.Selected &&
                    stack.Fitting==packPlan.Machine) MarkQuestControl(button);
            }
        }

        void DrawBeside(Inventory kit)
        {
            var first=kit.PageSlot(Inventory.SlotCount);
            float x=first.x,y=first.y-43;
            float nameWidth=Mathf.Min(380,Measured(kit.BesideName,19)+6);
            Text(x,y,kit.BesideName,19,Ivory,nameWidth);
            if(kit.Beside.Slots.Length>0)
                Text(x+nameWidth+12,y+3,$"{kit.Beside.Used+(kit.Racks?.Used??0)} / {kit.BesideSlots}",15,SteelText,100);
            if(kit.Beside.Hangers>0) Text(x+338,y+3,"Hangers 1 to "+kit.Beside.Hangers,15,Brass,154);
            if(kit.Yard!=null)
            {
                var blocks=kit.PageSlot(Inventory.StripStart);
                float divider=(blocks.y+kit.PageSlot(Inventory.SlotCount+kit.BesideSlots-1).yMax)*.5f;
                Fill(x,divider,kit.PageSlot(Inventory.StripStart+Inventory.Strip-1).xMax-x,1,Lip);
                Text(x,blocks.center.y-16,kit.YardName+" blocks",17,SteelText,blocks.x-x-12);
            }
        }

        void Paragraph(Rect r,string text,int size,Color color)
        {
            prose??=new GUIStyle(GUI.skin.label) { wordWrap=true, alignment=TextAnchor.UpperLeft, padding=new RectOffset() };
            prose.fontSize=size;
            prose.normal.textColor=prose.hover.textColor=color;
            GUI.Label(r,text,prose);
        }
        GUIStyle prose;

        void DrawMonocular(float w,float h)
        {
            if(!aperture)
            {
                const int size=512;
                var pixels=new Color32[size*size];
                for(int i=0;i<pixels.Length;i++)
                {
                    float x=(2f*(i%size)+1)/size-1,y=(2f*(i/size)+1)/size-1;
                    float r=Mathf.Sqrt(x*x+y*y);
                    float cut=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.943f,.951f,r));
                    float shade=.38f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.72f,.95f,r));
                    pixels[i]=new Color(.003f,.008f,.012f,Mathf.Max(shade,cut));
                }
                aperture=KitTexture(size,size,pixels,"Monocular aperture");
            }
            float cx=w*.5f,cy=h*.5f;
            // Crop the circular mask to the display. The scene and the
            // angular scale below still use the camera's full projection.
            GUI.DrawTexture(new Rect(0,0,w,h),aperture,ScaleMode.ScaleAndCrop);

            // Angle marks are spaced by ten milliradians, calibrated against
            // the actual projection throughout the camera's zoom transition.
            float focal=cy/Mathf.Tan(game.eyes.fieldOfView*Mathf.Deg2Rad*.5f);
            void Mark(float x,float y,float width,float height)
            {
                Fill(x-1,y-1,width+2,height+2,new Color(0,0,0,.55f));
                Fill(x,y,width,height,CabinLight.Alpha(water,.82f));
            }
            for(int i=-5;i<=5;i++)
            {
                float x=focal*Mathf.Tan(i*.01f);
                float length=i==0?12:Mathf.Abs(i)==5?9:5;
                Mark(cx+x-.65f,cy-length*.5f,1.3f,length);
            }
            float span=focal*Mathf.Tan(.05f);
            Mark(cx-span,cy-.6f,2*span,1.2f);
            Fill(cx-84,h*.85f,168,31,panel);
            Text(cx-84,h*.85f,"6×     /     10 mrad",15,frost,168,true);
        }

        static Texture2D KitTexture(int width,int height,Color32[] pixels,string name)
        {
            var texture=new Texture2D(width,height,TextureFormat.RGBA32,true)
            {name=name,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return texture;
        }
    }
}
