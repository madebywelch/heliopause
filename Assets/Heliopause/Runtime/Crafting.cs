using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Unity.Mathematics;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The way from a rock to a thing: lumps that the cutter breaks out, what the
    // pilot has learnt from holding them, and the small printer in the ship.
    internal sealed class Crafting
    {
        // Cubic metres of ore face for one good lump. OreFlight lets one through a second.
        // On a new journey half of it, so that a full box leaves a pit that one climbs out of.
        internal float Face => game.Poor?.07f:.14f;
        readonly Expedition game;
        readonly HashSet<Tool> held=new();
        // Everything this pilot has ever had in the pack, as numbers of Tool.
        internal IReadOnlyCollection<Tool> Held => held;
        int seen=-1;
        // Ore cut from seams that is not yet a whole lump, each kind with its own grade.
        readonly GroundJudge.Sample[] cuts=new GroundJudge.Sample[(int)Matter.Diamond+1];
        int lastReceipt;

        internal Crafting(Expedition game) => this.game=game;


        // -------------------------------------------------------------- ore

        // The best pieces of a bite fly off one after the other, into a box or the pack. The rest is
        // spoil in the hopper. True for what a furnace can use, for then the lumps speak for themselves.
        OreFlight flight;
        internal OreFlight Flight => flight??=new OreFlight(game) { Landed=item => { if(!held.Contains(item)) Tell(item); } };
        // Before taking a snapshot of the flight.
        internal void Settle() => flight?.Settle();
        internal bool Found(in GroundJudge.Yield got,double3? contact=null)
        {
            if(!Useful(got)) return false;
            // GroundTool records a claw catch before it credits this bite.
            var receipt=game.Cutter.ClawContact;
            Break(got.best,got.grade,got.ore,contact,receipt.Serial!=lastReceipt && receipt.PieceOre==got.best);
            lastReceipt=receipt.Serial;
            return true;
        }
        // Gold dust in the soil is a trace on the way to a vein. A handful of dirt is no ore.
        static bool Useful(in GroundJudge.Yield got) => Smelt.Uses(got.best) && !GroundJudge.Dusty(got);

        // The part of the next lump that is already cut. A crew save keeps it with the ore.
        internal float Seam { get; private set; }
        internal GroundJudge.Sample[] Cuts => Array.Exists(cuts,c=>c.volume>0)?(GroundJudge.Sample[])cuts.Clone():null;

        internal void RestoreCuts(float seam,GroundJudge.Sample[] saved)
        {
            Seam=seam;
            Array.Clear(cuts,0,cuts.Length);
            for(int i=(int)Matter.Quartz;i<Math.Min(cuts.Length,saved?.Length??0);i++)
                if(ValidCut(saved[i])) cuts[i]=saved[i];
        }

        internal static bool ValidCut(GroundJudge.Sample cut) =>
            cut.volume is >0 and <1 && cut.assay>=0 && cut.assay<=cut.volume*Stuff.Richest+1e-5;

        // What GroundTool and OreFlight would have given for a cut that this process never
        // saw. Nothing is left to fly off, so the lumps come at once.
        internal void Recover(in GroundJudge.Yield got,bool block,List<ItemStack> into)
        {
            var lump=Stuff.Lump(got.best,got.grade);
            if(block)
            {
                if(got.ore>0) into.Add(lump);
                if(got.ore>1.5f*IslandStream.OreBlock.Lump) into.Add(lump);
                return;
            }
            if(got.ore<=.01f || !Useful(got)) return;
            Break(got.best,got.grade,got.ore,null,recovered:into);
        }

        void Break(Matter ore,float grade,float volume,double3? contact,bool caught=false,List<ItemStack> recovered=null)
        {
            int n=0;
            ref var cut=ref cuts[(int)ore];
            cut.volume+=volume;
            cut.assay+=volume*Mathf.Clamp(grade,0,Stuff.Richest);
            while(cut.volume>=Face)
            {
                double mean=cut.assay/cut.volume;
                var lump=Stuff.Lump(ore,(float)mean);
                if(recovered==null) Flight.Offer(lump,caught,contact);
                else if(n++<OreFlight.Waiting) recovered.Add(lump);
                cut.volume-=Face;
                cut.assay=cut.volume*mean;
            }
            Seam=Math.Min(.99999994f,(float)(cut.volume/Face));
        }

        // A block that stands in the open is ore itself, also where its vein is a thin one. It
        // gives lumps as long as it stands, and it is gone when the ground under it is.
        const float Chips=.8f; // A second
        internal void Chip(Matter ore,float grade,float dt)
        {
            if(ore!=Matter.Air && Smelt.Uses(ore) && (ore!=Matter.Gold || grade>=2*GroundJudge.Dust)) Break(ore,grade,Chips*dt*Face,game.Cutter.CutPoint);
        }

        // -------------------------------------------------------- learning

        internal bool Knows(Substance s)
        {
            if(held.Contains(Stuff.Item(s)) || s==Substance.Carbon && held.Contains(Tool.Keepnut)) return true;
            foreach(var item in held) if(Stuff.IsOre(item) && Smelt.From(s,Stuff.Ore(item))) return true;
            return false;
        }
        // Fit the selected claw first, otherwise the first unfinished one in the pack.
        int UpgradeSlot()
        {
            var pack=game.Pack.Store;
            bool Ready(int i) => i>=0 && i!=pack.Reserved &&
                pack.Slots[i].Item==Tool.Grip && pack.Slots[i].Fit!=ClawFit.Upgraded;
            int selected=game.Pack.GripIndex;
            if(Ready(selected)) return selected;
            for(int i=0;i<pack.Slots.Length;i++) if(Ready(i)) return i;
            return -1;
        }

        // Seen from the first of its materials on, or by somebody who has one.
        internal bool Knows(in Print row)
        {
            if(!row.Real) return false;
            if(row.Makes==Tool.Grip) return game.ObservedHull==ShipType.Swift && game.QuestDone(Quest.Lamp) && UpgradeSlot()>=0;
            if(game.Creative || row.Fitting==HomeKind.None && held.Contains(row.Makes)) return true;
            foreach(var (what,_) in row.Cost) if(Knows(what)) return true;
            return false;
        }

        void Learn()
        {
            var pack=game.Pack.Store;
            if(seen==pack.Revision) return;
            seen=pack.Revision;
            foreach(var s in pack.Slots) if(Stuff.Loose(s.Item) && !held.Contains(s.Item)) { Tell(s.Item); return; }
        }

        void Tell(Tool item)
        {
            seen=-1; // Another new thing may have come with it.
            if(!game.Creative)
            {
                held.Add(item);
                return;
            }

            var before=new List<string>();
            void Gather(List<string> into)
            {
                for(var s=Substance.Steel;s<=Substance.Alloy;s++) if(Knows(s)) into.Add(Items.Of(Stuff.Item(s)).Name.ToLowerInvariant());
                foreach(var row in Print.Table) if(row.Makes!=Tool.Grip && row.Real && Array.TrueForAll(row.Cost,c=>Knows(c.what))) into.Add(row.Fitting==HomeKind.None?Plural(row.Makes):row.Name.ToLowerInvariant());
            }
            Gather(before);
            held.Add(item);
            // Whoever holds steel needs no word about steel.
            var now=new List<string>();
            Gather(now);
            now.RemoveAll(name=>before.Contains(name) || name==Items.Of(item).Name.ToLowerInvariant());
            if(now.Count==0) return;
            string name=Plain(item);
            var at=game.transform.position;
            game.Suggest($"{name}. You can now make {List(now)}.",
                ()=>game.Pack.Store.Holds(item)>0 && (game.transform.position-at).sqrMagnitude<100,priority:2);
        }

        static string Plural(Tool item) => item switch
        {
            Tool.OilPump=>"oil pumps", Tool.Tripod=>"tripod drills", Tool.Canister=>"oil canisters", Tool.Lamp=>"hand lamps", Tool.Box=>"ore boxes", Tool.Satellite=>"satellites", Tool.Mover=>"soil hoses", Tool.Cartridge=>"spare air", Tool.Monocular=>"monoculars", Tool.Detector=>"life detectors", Tool.FoamCharge=>"foam refills", Tool.Strap=>"cargo straps",
            Tool.HullPlate=>"hull plates", Tool.FieldSuit=>"field suits", Tool.ColdSuit=>"deep cold suits",
            _=>Items.Of(item).Name.ToLowerInvariant()
        };
        internal static string Plain(Tool item) => Stuff.IsOre(item)?Plain(Stuff.Ore(item)):Items.Of(item).Name;
        internal static string Plain(Matter ore) => ore switch
        {
            Matter.Gold=>"Gold", Matter.Nickel=>"Nickel",
            Matter.Tin=>"Tin", Matter.Lithium=>"Lithium", Matter.Silver=>"Silver and cobalt", _=>Ore.Of(ore).Name
        };
        // What fits on the small round glass of the multi-tool: the element one mines it for.
        internal static string Sign(Matter ore) => ore switch
        {
            Matter.Quartz=>"Si", Matter.Copper=>"Cu", Matter.Iron=>"Fe", Matter.Gold=>"Au", Matter.Aluminium=>"Al",
            Matter.Titanium=>"Ti", Matter.Graphite or Matter.Diamond=>"C", Matter.Zinc=>"Zn", Matter.Nickel=>"Ni",
            Matter.Tin=>"Sn", Matter.Lithium=>"Li", Matter.Silver=>"Ag", Matter.Uranium=>"U", Matter.Chromite=>"Cr",
            Matter.Meteorite=>"Fe", Matter.RareEarth=>"REE", Matter.Platinum=>"Pt", _=>Plain(ore)
        };
        static string List(List<string> names)
        {
            var text=new StringBuilder();
            int most=Math.Min(names.Count,5);
            for(int i=0;i<most;i++)
            {
                if(i>0) text.Append(i==most-1?" and ":", ");
                text.Append(i==most-1 && names.Count>most?"more":names[i]);
            }
            return text.ToString();
        }

        // --------------------------------------------------------- printer

        // The machine in the pilot's own ship, and what lies in its tray.
        MakerState own=new() { Kind=MakerState.Printer };
        internal MakerState Own => own;
        // The one in front of this pilot, which may be a friend's.
        internal MakerState State => Guest?Remote?.Seen(game.Crew.Me.Aboard)??new MakerState { Kind=MakerState.Printer }:own;
        internal bool Guest => game.Crew?.Visiting==true;
        CrewMakers Remote => game.Crew?.Active==true?game.Crew.Get<CrewMakers>():null;
        ShipType Ship => Guest?game.ObservedHull:game.Hull;

        // The home whose large printer this pilot has open, or null.
        internal HomeSite Yard => game.Pack.Printer==this?game.Pack.LockerSite:null;
        // What the open page is about.
        internal MakerState Shown => Yard is HomeSite site?Benches.State(site,game.Pack.Locker):State;

        // What a pilot can reach for a print: the pack, and aboard the own ship its stores. At a home
        // it is what the ledger will take from, or the page would promise too much.
        int Available(Tool item) => game.Pack.Store.Holds(item)+(Yard is HomeSite site?site.Lockers[game.Pack.Locker].Holds(item)+(game.Home.Aboard(site)?.Holds(item)??0):Guest?0:game.Stores.Holds(item));
        internal int Has(Substance s) => Yard is HomeSite site && Shown.Waiting?site.Lockers[game.Pack.Locker].Holds(Stuff.Item(s)):Available(Stuff.Item(s));
        internal int Raw(Matter ore) => Available(Stuff.Item(ore));

        // Give one working melt, preferring a feedstock the pilot already has.
        internal Smelt Melt(Substance material)
        {
            Smelt first=default;
            foreach(var row in Smelt.Table)
            {
                if(row.Makes!=material || row.Charcoal) continue;
                if(Raw(row.Main)>0) return row;
                if(first.Main==Matter.Air) first=row;
            }
            return first;
        }

        // Guests bring their own feedstock. A ship's stores belong to its captain.
        internal int OilAvailable(bool packOnly=false) => CanisterOil(0,packOnly);
        int CanisterOil(int draw=0,bool packOnly=false)
        {
            int grams=0;
            Visit(game.Pack.Store);
            if(!Guest && !packOnly) Visit(game.Stores);
            return grams;

            void Visit(ItemStore store)
            {
                for(int i=0;i<store.Slots.Length;i++)
                {
                    ref var can=ref store.Slots[i];
                    if(store.Reserved==i || can.Item!=Tool.Canister || !can.Valid || can.Charge==0) continue;
                    grams+=(int)can.Charge;
                    if(draw==0) continue;
                    int take=Math.Min(draw,(int)can.Charge);
                    can.Charge-=take;
                    drained=(ushort)(can.Charge+1);
                    store.Revision++;
                    if(Guest) pendingOil.Add((i,take));
                    draw-=take;
                }
            }
        }

        readonly List<(int slot,int grams)> pendingOil=new();
        // What the last canister that paid has left, as MakerState.Can counts it.
        ushort drained;
        internal int MissingOil(in Print row) => row.OilGrams==0?0:Math.Max(0,row.OilGrams-CanisterOil());

        // The host owns the ship racks. Anyone aboard can collect a finished case.
        internal bool CanSpendBlocks => Yard!=null || game.Creative || !Guest;
        internal int Blocks => Yard!=null?game.Home.BuildStock(Yard):game.Home.Ledger.Stock(game.FreightPeer)+HomeLedger.Carried(game.Pack.Store);

        internal string BlockSource(int need)
        {
            var site=Yard;
            int home=site?.Stock??0, stock=game.Home.BuildStock(site,false);
            string source=home>0?"Home":"";
            if(home<need && stock>home) source+=home>0?" + ship":"Ship";
            if(stock<need && Blocks>stock) source+=source==""?"Carried crates":" + carried crates";
            return source;
        }

        internal static void SpendBlocks(HomeLedger ledger,int peer,ItemStore pack,int count)
        {
            int left=ledger.Stock(peer)-count;
            while(left<0)
            {
                pack.Take(Tool.Kit);
                left+=Items.KitKg;
            }
            ledger.Provision(peer,left);
        }

        internal bool Affords(in Print row)
        {
            if(game.Creative) return true;
            if(row.Blocks>0 && (!CanSpendBlocks || Blocks<row.Blocks)) return false;
            foreach(var (what,count) in row.Cost) if(Has(what)<count) return false;
            return MissingOil(row)==0;
        }

        internal bool Begin(int index)
        {
            ref readonly var row=ref Print.Table[index];
            if(Yard is HomeSite site) return Begin(site,index);
            if(!row.Ship || row.Makes==Tool.Grip && !Knows(row)) return false;
            if(Guest && row.Makes is Tool.Box or Tool.Satellite) { game.CrewNotice("Only the captain can print a box"); return false; }
            if(game.Crew?.Get<CrewHomes>() is { Building: not 0 }) return false;
            if(State.Recipe!=0 || !row.Real || !Affords(row) || Guest && (Remote==null || Remote.Asking)) return false;
            if(!game.Creative && row.Blocks>0)
            {
                if(game.Crew is { Active:true, IsHost:false } crew)
                    return crew.Get<CrewHomes>().BuyPrint(index+1);
                SpendBlocks(game.Home.Ledger,game.FreightPeer,game.Pack.Store,row.Blocks);
            }
            drained=0;
            if(!game.Creative && row.OilGrams>0)
            {
                CanisterOil(row.OilGrams);
                // He puts it on the printer, so it is not in his hands as well.
                if(game.Pack.Held==Tool.Canister) game.Pack.Stow();
            }
            if(!game.Creative) foreach(var (what,count) in row.Cost)
                for(int i=0;i<count;i++) if(!game.Pack.Store.Take(Stuff.Item(what)) && !Guest) game.Stores.Take(Stuff.Item(what));
            if(Guest) Remote.Ask(index+1,drained);
            else Start(index+1,drained);
            lent=!Guest && drained>0;
            game.SwitchSound(true);
            return true;
        }
        // The host either takes all the bars or leaves an unpaid order for the furnace.
        bool Begin(HomeSite site,int index)
        {
            if(!Print.Table[index].Home || Shown.Recipe!=0) return false;
            return Order(site,(byte)(index+1),0);
        }

        internal void CancelOrder(byte recipe)
        {
            if(Yard is HomeSite site) Order(site,0,recipe);
        }

        bool Order(HomeSite site,byte recipe,byte seen)
        {
            var no=game.Home.Submit(new HomeEdit { Action=HomeAction.Print, Site=site.Id, Revision=site.Revision, Fitting=game.Pack.Locker, State=recipe, FoundState=seen });
            if(no!=HomeRefusal.None) { game.CrewNotice(HomeLedger.Explain(no)); return false; }
            game.Pack.Recount();
            game.SwitchSound(true);
            return true;
        }

        string PrinterPrompt(in MakerState state,HomeSite site=null,ushort machine=0)
        {
            string storage=site==null?"":$"     Storage   {site.Lockers[machine].Kg:0} kg";
            string open=site==null?"E   Open the printer":"E   Open the large printer"+storage;
            bool dark=site?.Power.Dark==true;
            if(state.Recipe==0) return dark?"Needs power. "+HomeField.PowerTip(site,game.Creative)+"\n"+open:open;
            ref readonly var row=ref Print.Table[state.Recipe-1];
            string name=row.Name;
            if(state.Finished && row.Makes==Tool.Grip) return "E   Upgrade multi-tool";
            if(state.Finished) return "E   Take the "+name.ToLowerInvariant()+storage;
            if(state.Waiting) return name+"    "+Benches.Missing(site.Lockers[machine],state)+"\n"+open;
            if(state.Starved || dark)
                return name+(site==null?" needs ship power":" needs power. "+HomeField.PowerTip(site,game.Creative))+"\n"+open;
            return $"Printing {name}\n"+open;
        }

        internal string PromptAt(HomeField.View view,ushort machine) =>
            game.HandsFull?"Hands full":PrinterPrompt(Benches.State(view.Site,machine),view.Site,machine);

        internal void Use(HomeSite site,ushort machine)
        {
            if(Benches.State(site,machine).Finished) Take(site,machine);
            else game.Pack.Unlock(game,this,site,machine);
        }

        // A suit fills one place of the pack and shuts another.
        void Take(HomeSite site,ushort machine)
        {
            if(!site.Lockers.TryGetValue(machine,out var tray)) return;
            var state=Benches.State(site,machine);
            if(!state.Finished) return;
            ref readonly var row=ref Print.Table[state.Recipe-1];
            int slot=row.OutputSlot(tray);
            if(slot<0) return;
            var pack=game.Pack.Store;
            var item=tray.Slots[slot].Item;
            int own=item==Tool.Fitting?CaseSlot:pack.Free(item,Inventory.BeltSize);
            if(own<0) { game.CrewNotice("No room in the pack"); return; }
            if(Outfits.Is(item))
            {
                int free=0;
                for(int i=0;i<pack.Slots.Length;i++) if(pack.Slots[i].Empty && pack.Takes(i,item)) free++;
                if(free<2) { game.CrewNotice("Free two pack slots for the suit"); return; }
            }
            if(game.Crew?.Active==true && !game.Crew.IsHost) { if(game.Crew.Get<CrewHomes>().Fetch(site,machine,slot,own)) game.SwitchSound(true); return; }
            if(!Items.Move(tray,slot,tray.Revision,pack,own,pack.Revision)) return;
            game.Reward(game.FreightPeer,Experience.Craft,row.ProductId);
            game.Pack.Recount();
            game.Home.Touch();
            game.CrewNotice(row.Name+" taken",2);
            game.SwitchSound(true);
        }

        // Keep room for a refund until the captain answers.
        internal bool OilReserved(int slot)
        {
            foreach(var part in pendingOil) if(part.slot==slot) return true;
            return false;
        }

        internal int[] SaveOil()
        {
            if(pendingOil.Count==0) return null;
            var oil=new int[ItemStore.Pack];
            foreach(var (slot,grams) in pendingOil) oil[slot]=grams;
            return oil;
        }

        internal void RestoreOil(int[] oil)
        {
            pendingOil.Clear();
            if(oil!=null) for(int i=0;i<oil.Length;i++) if(oil[i]>0) pendingOil.Add((i,oil[i]));
        }

        internal bool Settle(int recipe,bool granted)
        {
            if(granted || game.Creative) { pendingOil.Clear(); return true; }
            // A refusal may come back after other pickups. Stage the whole
            // refund so retrying it can never give the same bar twice.
            var pack=game.Pack.Store;
            var refund=new ItemStore(ItemStore.Pack) { Open=pack.Open, Reserved=pack.Reserved };
            refund.Load(pack.Slots);
            int left=0;
            foreach(var (slot,grams) in pendingOil) left+=Return(slot,grams);
            for(int i=0;left>0 && i<refund.Slots.Length;i++) left=Return(i,left);
            if(left>0) return false;
            foreach(var (what,count) in Print.Table[recipe-1].Cost)
                if(refund.Put(Stuff.Item(what),count,-1,Inventory.BeltSize)!=count) return false;
            pendingOil.Clear();
            return pack.Load(refund.Slots);

            int Return(int slot,int grams)
            {
                ref var can=ref refund.Slots[slot];
                if(can.Item!=Tool.Canister || slot==refund.Reserved) return grams;
                int put=Math.Min(grams,ItemStack.OilCapacity-(int)can.Charge);
                can.Charge+=put;
                return grams-put;
            }
        }

        // The canister on the own printer is one of this pilot's, not a guest's.
        bool lent;
        internal bool Start(int recipe,ushort can=0)
        {
            if(game.Crew?.Get<CrewHomes>()?.BuyingPrint==true || own.Recipe!=0 || recipe<1 || !Print.Aboard(recipe) || !Print.Table[recipe-1].Real) return false;
            own=new MakerState { Kind=MakerState.Printer, Recipe=(byte)recipe, Running=true, Can=can };
            lent=false;
            return true;
        }

        int CaseSlot => game.Build?.CaseSlot??HomeRecipe.Destination(game.Pack.Store,-1);

        internal bool Take()
        {
            var state=State;
            if(!state.Finished) return false;
            var makes=Print.Table[state.Recipe-1].Makes;
            if(makes is Tool.Box or Tool.Satellite) return TakeBox(makes);
            int slot=makes==Tool.Grip?UpgradeSlot():makes==Tool.Fitting?CaseSlot:game.Pack.Store.Room(makes);
            if(makes==Tool.Grip && slot<0) { game.CrewNotice("Bring a multi-tool to upgrade"); return false; }
            if(slot<0) { game.CrewNotice("No room in the pack"); return false; }
            if(Guest)
            {
                if(Remote==null || Remote.Asking) return false;
                if(game.Pack.Store.Reserved>=0) return false;
                Remote.Ask(CrewMakers.Fetch,caseSlot:slot);
                return true;
            }
            if(!Hand(state.Recipe,slot)) return false;
            own=new MakerState { Kind=MakerState.Printer };
            return true;
        }
        // A box is too large for the pack and comes into the hands.
        bool TakeBox(Tool makes)
        {
            if(Guest) { game.CrewNotice("Only the captain can take the box"); return false; }
            if(game.Cells.Held!=null || game.Manifest.CarriedBy(game.FreightPeer)!=null) { game.CrewNotice("Hands full"); return false; }
            if(!game.Manifest.Box(game.FreightPeer,makes==Tool.Satellite)) { game.CrewNotice("No more boxes can be kept"); return false; }
            held.Add(makes);
            own=new MakerState { Kind=MakerState.Printer };
            // A save must never contain both a finished printer and its box.
            game.Manifest.Persist(game);
            game.SwitchSound(true);
            return true;
        }
        internal bool Clear(out byte recipe)
        {
            recipe=own.Recipe;
            if(!own.Finished) return false;
            own=new MakerState { Kind=MakerState.Printer };
            return true;
        }
        internal bool Hand(int recipe,int slot)
        {
            var thing=Print.Table[recipe-1].Thing;
            var pack=game.Pack.Store;
            if(thing.Item==Tool.Grip)
            {
                if(pack.Slots[slot].Item!=Tool.Grip) return false;
                pack.Slots[slot].Charge=(int)ClawFit.Upgraded;
                pack.Revision++;
                game.SwitchSound(true);
                return true;
            }
            if(thing.Item==Tool.Fitting)
            {
                // A guest kept this exact place free while the captain answered.
                if(!pack.Slots[slot].Empty) return false;
                pack.Slots[slot]=thing;
                pack.Revision++;
            }
            else if(!pack.Add(thing,Stuff.Loose(thing.Item)?Inventory.BeltSize:0)) return false;
            held.Add(thing.Item);
            game.CrewNotice(Print.Table[recipe-1].Name+" taken",2);
            game.SwitchSound(true);
            return true;
        }

        internal void Tick(float dt)
        {
            Learn();
            // Who takes the canister in his hands has taken it off the printer.
            if(lent && game.Pack.Held==Tool.Canister) { own.Can=0; lent=false; }
            if(own.Running)
            {
                ref readonly var row=ref Print.Table[own.Recipe-1];
                double want=game.Creative?0:row.KWh*dt/row.Seconds;
                float share=want>0?(float)(game.Power.Give(want)/want):0;
                own.Heat=share;
                own.Starved=share<.9f;
                own.Done=game.Creative?1:own.Done+share*dt/row.Seconds;
                if(own.Done>=1)
                {
                    own.Done=1;
                    own.Running=own.Starved=false;
                    game.Reward(game.FreightPeer,Experience.Craft,row.ProductId);
                    if(!Guest && !game.AtPrinter()) game.CrewNotice((row.Makes==Tool.Grip?"Multi-tool upgrade":row.Name)+" ready at printer",5);
                }
            }
            Present(dt);
            flight?.Tick(dt);
        }

        // The machine stands in whichever ship this pilot is in or beside.
        Transform root;
        internal Transform Machine => root;
        internal Transform SwiftScreen => fitted==ShipType.Swift ? model?.LitScreen : null;
        MakerPrinter model;
        ShipType fitted;
        void Present(float dt)
        {
            if(!root || fitted!=Ship)
            {
                model?.Dispose();
                if(root) UnityEngine.Object.Destroy(root.gameObject);
                root=null;
                model=null;
                fitted=Ship;
                if(!MakerPlaces.Of(fitted,out var pose)) return;
                root=new GameObject("Ship printer").transform;
                root.SetPositionAndRotation(pose.position,pose.rotation);
                var printer=new MakerPrinter(root,MakerPlaces.Canister(fitted),focused:fitted==ShipType.Swift);
                if(fitted.PrinterSocket) printer.IntoWall();
                model=printer;
            }
            if(!root) return;
            // Prints leave the last of the pack alone, so a stalled one can still say so.
            model.Show(State,game.Power.Live,dt);
        }

        internal bool Aim(Ray ray,float reach=Expedition.HandReach)
        {
            if(!root || game.Outside || game.Seat!=Expedition.Station.Walking) return false;
            return model.Reach.Raycast(ray,out var hit,reach) &&
                !(Physics.Raycast(ray,out var wall,hit.distance-.02f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && !wall.transform.IsChildOf(root));
        }

        internal string Prompt => PrinterPrompt(State);

        internal void Use()
        {
            if(Yard is HomeSite site) { if(Shown.Finished) Take(site,game.Pack.Locker); }
            else if(State.Finished) Take();
            else game.Pack.Unlock(game,this);
        }

        // ------------------------------------------------------------ save

        internal void Capture(JourneyRecord state)
        {
            // The first number only says that somebody counted.
            state.Learned=new int[held.Count+1];
            int i=1;
            foreach(var item in held) state.Learned[i++]=(int)item;
            state.Printing=own.Recipe==0?0:Print.Table[own.Recipe-1].ProductId;
            state.Printed=own.Done;
            state.Cuts=Cuts;
        }

        internal void Restore(JourneyRecord state)
        {
            held.Clear();
            pendingOil.Clear();
            RestoreCuts(state.Stay.Seam,state.Cuts);
            flight?.Forget();
            seen=-1;
            if(state.Learned?.Length>0) { foreach(int item in state.Learned) if(item is >0 and <Stuff.Range && Items.Known((Tool)item)) held.Add((Tool)item); }
            // A journey from before the printer knows what it already owned.
            else foreach(var store in new[]{game.Pack.Store,game.Stores}) foreach(var s in store.Slots) if(!s.Empty) held.Add(s.Item);
            own=new MakerState { Kind=MakerState.Printer };
            int row=Print.SavedRow(state.Printing);
            if(!Print.Aboard(row) || !Print.Table[row-1].Real || !(state.Printed is >=0 and <=1)) return;
            own.Recipe=(byte)row;
            own.Done=state.Printed;
            own.Running=own.Done<1;
            // The save knows the canister in the pack or the stores, not which one paid.
            if(Print.Table[row-1].OilGrams>0) foreach(var store in new[]{game.Pack.Store,game.Stores}) foreach(var s in store.Slots)
                if(own.Can==0 && s.Item==Tool.Canister && s.Valid) own.Can=(ushort)(s.Charge+1);
            lent=own.Can>0;
        }
    }

    public sealed partial class Expedition
    {
        Crafting goods;
        internal Crafting Goods => goods??=new Crafting(this);

        // Whether this pilot points at the printer of the ship, or at that one in a home.
        internal bool AtPrinter() => focus==Use.Printer && !Pack.Open;
        internal bool AtPrinter(HomeSite site,ushort machine) => focus==Use.Home && !Pack.Open && promptMachine==HomeKind.Printer && homeView?.Site==site && homeFitting==machine;

        bool AimPrinter(Ray ray)
        {
            if(Cells.Held!=null || Freight?.CarriedBy(FreightPeer)!=null || !Goods.Aim(ray,ReachFor(Use.Printer))) return false;
            focus=Use.Printer;
            Prompt=Goods.Prompt;
            return true;
        }
    }
}
