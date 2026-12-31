using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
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
        float broken;
        int lastReceipt;

        internal Crafting(Expedition game) => this.game=game;


        // -------------------------------------------------------------- ore

        // The best pieces of a bite fly off one after the other, into a box or the pack. The rest is
        // spoil in the hopper. True for what a furnace can use, for then the lumps speak for themselves.
        OreFlight flight;
        internal OreFlight Flight => flight??=new OreFlight(game) { Landed=item => { if(!held.Contains(item)) Tell(item); } };
        internal bool Found(in GroundJudge.Yield got)
        {
            // Gold dust in the soil is a trace on the way to a vein. A handful of dirt is no ore.
            if(!Smelt.Uses(got.best) || GroundJudge.Dusty(got)) return false;
            // GroundTool records a claw catch before it credits this bite.
            var receipt=game.Cutter.ClawContact;
            Break(got.best,got.grade,got.ore/Face,receipt.Serial!=lastReceipt && receipt.PieceOre==got.best);
            lastReceipt=receipt.Serial;
            return true;
        }
        void Break(Matter ore,float grade,float lumps,bool caught=false)
        {
            for(broken+=lumps;broken>=1;broken--) Flight.Offer(Stuff.Lump(ore,grade),caught);
        }

        // A block that stands in the open is ore itself, also where its vein is a thin one. It
        // gives lumps as long as it stands, and it is gone when the ground under it is.
        const float Chips=.8f; // A second
        internal void Chip(Matter ore,float grade,float dt)
        {
            if(ore!=Matter.Air && Smelt.Uses(ore) && (ore!=Matter.Gold || grade>=2*GroundJudge.Dust)) Break(ore,grade,Chips*dt);
        }

        // -------------------------------------------------------- learning

        internal bool Knows(Substance s)
        {
            if(held.Contains(Stuff.Item(s)) || s==Substance.Carbon && held.Contains(Tool.Keepnut)) return true;
            foreach(var item in held) if(Stuff.IsOre(item) && Smelt.From(s,Stuff.Ore(item))) return true;
            return false;
        }
        // Seen from the first of its materials on, or by somebody who has one.
        internal bool Knows(in Print row)
        {
            if(!row.Real) return false;
            if(game.Creative || held.Contains(row.Makes)) return true;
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

        // Name the first use of a discovery while the pilot still has the rock in sight.
        void Tell(Tool item)
        {
            var before=new List<string>();
            void Gather(List<string> into)
            {
                for(var s=Substance.Steel;s<=Substance.Alloy;s++) if(Knows(s)) into.Add(Items.Of(Stuff.Item(s)).Name.ToLowerInvariant());
                foreach(var row in Print.Table) if(row.Real && Array.TrueForAll(row.Cost,c=>Knows(c.what))) into.Add(Plural(row.Makes));
            }
            Gather(before);
            held.Add(item);
            if(Stuff.IsOre(item)) game.NameFinds(Plain(Stuff.Ore(item)));
            // Whoever holds steel needs no word about steel.
            var now=new List<string>();
            Gather(now);
            now.RemoveAll(name=>before.Contains(name) || name==Items.Of(item).Name.ToLowerInvariant());
            seen=-1; // Another new thing may have come with it.
            string use=game.Poor && Stuff.IsOre(item)?FirstUse(Stuff.Ore(item)):null;
            if(now.Count==0 && use==null) return;
            string name=Stuff.IsOre(item)?Plain(Stuff.Ore(item)):Items.Of(item).Name;
            var at=game.transform.position;
            game.Suggest(use??$"{name}. You can now make {List(now)}.",
                ()=>game.Pack.Store.Holds(item)>0 && (game.transform.position-at).sqrMagnitude<100,priority:2);
        }

        static string FirstUse(Matter ore)
        {
            int row=Smelt.Row(ore)-1;
            if(row<0) return null;
            var material=Smelt.Table[row].Makes;
            foreach(var print in Print.Table)
            {
                if(!print.Real || !Array.Exists(print.Cost,c=>c.what==material)) continue;
                string made=Items.Of(Stuff.Item(material)).Name.ToLowerInvariant();
                string tool=Items.Of(print.Makes).Name.ToLowerInvariant();
                return $"{Plain(ore)}. A furnace makes {made} for the {tool}. Check the recipe at {(print.Home?"a large printer in a home":"your ship printer")}.";
            }
            return null;
        }

        static string Plural(Tool item) => item switch
        {
            Tool.Tripod=>"tripod drills", Tool.Canister=>"oil canisters", Tool.Lamp=>"lamps", Tool.Box=>"ore boxes", Tool.Satellite=>"satellites", Tool.Mover=>"soil hoses", Tool.Cartridge=>"spare air", Tool.Monocular=>"monoculars", Tool.Detector=>"life detectors", Tool.FoamCharge=>"foam refills", Tool.Strap=>"cargo straps",
            Tool.HullPlate=>"hull plates", Tool.FieldSuit=>"field suits", Tool.ColdSuit=>"deep cold suits",
            _=>Items.Of(item).Name.ToLowerInvariant()
        };
        internal static string Plain(Matter ore) => ore switch
        {
            Matter.Copper=>"Copper", Matter.Iron=>"Iron", Matter.Quartz=>"Quartz", Matter.Gold=>"Gold", Matter.Graphite=>"Graphite", Matter.Nickel=>"Nickel",
            Matter.Tin=>"Tin", Matter.Lithium=>"Lithium", Matter.Silver=>"Silver and cobalt", _=>Ore.Of(ore).Name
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

        internal bool Affords(in Print row)
        {
            if(game.Creative) return true;
            foreach(var (what,count) in row.Cost) if(Has(what)<count) return false;
            return MissingOil(row)==0;
        }

        internal bool Begin(int index)
        {
            ref readonly var row=ref Print.Table[index];
            if(Yard is HomeSite site) return Begin(site,index);
            if(row.Home) return false;
            if(Guest && row.Makes is Tool.Box or Tool.Satellite) { game.CrewNotice("Only the captain can print a box"); return false; }
            if(game.Crew?.Get<CrewHomes>() is { Building: not 0 }) return false;
            if(State.Recipe!=0 || !row.Real || !Affords(row) || Guest && (Remote==null || Remote.Asking)) return false;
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

        // What stands on the glass of a printer: the job, how it goes, and what the buttons do.
        internal static DoorReading Door(in MakerState state,HomeSite site=null,ushort machine=0)
        {
            string store=site==null?null:$"Storage   {site.Lockers[machine].Kg:0} kg";
            bool dark=site?.Power.Dark==true;
            if(state.Recipe==0)
                return new(site==null?"Printer":"Large printer",dark?"No power. "+HomeField.PowerTip(site):"Choose what to print",dark,"Open",store);
            ref readonly var row=ref Print.Table[state.Recipe-1];
            string name=Items.Of(row.Makes).Name;
            if(state.Finished) return new(name,"Ready",false,"Take",store);
            if(state.Waiting)
            {
                string missing=Benches.Missing(site.Lockers[machine],state);
                return new(name,missing,missing!=Benches.Complete,"Open",store);
            }
            if(state.Starved || dark) return new(name,site==null?"Waits for power from the ship":"Needs power. "+HomeField.PowerTip(site),true,"Open",store);
            int left=Mathf.CeilToInt(Left(row,state));
            return new(name,$"Printing     {left/60}:{left%60:00} left",false,"Open",store);
        }

        // Seconds. A home may give less than it wants, and then it takes longer.
        internal static float Left(in Print row,in MakerState state) => (1-state.Done)*row.Seconds/(row.Home?Mathf.Max(.05f,state.Heat):1);

        // The glass says it all to whoever stands before it. From the side the visor names the keys.
        internal string PromptAt(HomeField.View view,ushort machine)
        {
            if(view.Stoves.TryGetValue(machine,out var stove) && stove.model is MakerPrinter { Legible:true }) return "";
            if(game.HandsFull) return "Hands full";
            var site=view.Site;
            return Keys(Door(Benches.State(site,machine),site,machine),"large printer");
        }
        static string Keys(in DoorReading door,string machine) =>
            "E   "+door.Act+" the "+(door.Act=="Take"?door.Job.ToLowerInvariant():machine)+(door.Store==null?"":"     F   "+door.Store);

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
            var suit=Print.Table[state.Recipe-1].Makes;
            int slot=Array.FindIndex(tray.Slots,s=>s.Item==suit);
            if(slot<0) return;
            var pack=game.Pack.Store;
            var item=tray.Slots[slot].Item;
            int free=0, own=pack.Free(item,Inventory.BeltSize);
            for(int i=0;i<pack.Slots.Length;i++) if(pack.Slots[i].Empty && pack.Takes(i,item)) free++;
            if(free<(Outfits.Is(item)?2:1)) { game.CrewNotice("No room in the pack. A suit takes two places"); return; }
            if(game.Crew?.Active==true && !game.Crew.IsHost) { if(game.Crew.Get<CrewHomes>().Fetch(site,machine,slot,own)) game.SwitchSound(true); return; }
            if(!Items.Move(tray,slot,tray.Revision,pack,own,pack.Revision)) return;
            game.Pack.Recount();
            game.Home.Touch();
            game.CrewNotice(Items.Of(item).Name+" taken",2);
            game.SwitchSound(true);
        }

        // Keep room for a refund until the captain answers.
        internal bool OilReserved(int slot)
        {
            foreach(var part in pendingOil) if(part.slot==slot) return true;
            return false;
        }

        internal void Settle(int recipe,bool granted)
        {
            if(recipe<1 || recipe>Print.Table.Length) return;
            if(granted || game.Creative) { pendingOil.Clear(); return; }
            var pack=game.Pack.Store;
            int left=0;
            foreach(var (slot,grams) in pendingOil) left+=Return(slot,grams);
            pendingOil.Clear();
            // The pilot may have moved a can while the captain was answering.
            for(int i=0;left>0 && i<pack.Slots.Length;i++) left=Return(i,left);
            if(left>0) game.CrewNotice($"No canister space to return {left} g of oil");
            foreach(var (what,count) in Print.Table[recipe-1].Cost)
                for(int i=0;i<count;i++) pack.Add(Stuff.Item(what),Inventory.BeltSize);

            int Return(int slot,int grams)
            {
                ref var can=ref pack.Slots[slot];
                if(can.Item!=Tool.Canister) return grams;
                int put=Math.Min(grams,ItemStack.OilCapacity-(int)can.Charge);
                can.Charge+=put;
                pack.Revision++;
                return grams-put;
            }
        }

        // The canister on the own printer is one of this pilot's, not a guest's.
        bool lent;
        internal bool Start(int recipe,ushort can=0)
        {
            if(own.Recipe!=0 || recipe<1 || !Print.Aboard(recipe) || !Print.Table[recipe-1].Real) return false;
            own=new MakerState { Kind=MakerState.Printer, Recipe=(byte)recipe, Running=true, Can=can };
            lent=false;
            return true;
        }

        internal bool Take()
        {
            var state=State;
            if(!state.Finished) return false;
            var makes=Print.Table[state.Recipe-1].Makes;
            if(makes is Tool.Box or Tool.Satellite) return TakeBox(makes);
            var thing=Print.Table[state.Recipe-1].Thing;
            if(game.Pack.Store.Room(thing.Item)<0) { game.CrewNotice("No room in the pack"); return false; }
            if(Guest) { if(Remote==null || Remote.Asking) return false; Remote.Ask(CrewMakers.Fetch); return true; }
            Hand(state.Recipe);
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
        internal void Hand(int recipe)
        {
            var thing=Print.Table[recipe-1].Thing;
            // A new tool goes to a free place under the keys.
            game.Pack.Store.Add(thing,Stuff.Loose(thing.Item)?Inventory.BeltSize:0);
            held.Add(thing.Item);
            game.CrewNotice(Items.Of(thing.Item).Name+" taken",2);
            game.SwitchSound(true);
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
                own.Starved=share<.9f;
                own.Done=game.Creative?1:own.Done+share*dt/row.Seconds;
                if(own.Done>=1)
                {
                    own.Done=1;
                    own.Running=own.Starved=false;
                    if(!Guest && !(game.AtPrinter() && Prompt.Length==0)) game.CrewNotice(Items.Of(row.Makes).Name+" is ready in the printer",5);
                }
            }
            Present(dt);
            flight?.Tick(dt);
        }

        // The machine stands in whichever ship this pilot is in or beside.
        Transform root;
        internal Transform Machine => root;
        MakerModel model;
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
                var printer=new MakerPrinter(root,MakerPlaces.Canister(fitted));
                if(fitted.PrinterSocket) printer.IntoWall();
                model=printer;
            }
            if(!root) return;
            model.Show(State,dt);
            if(model is MakerPrinter { Close:true } door) door.Tell(Door(State),State,game.AtPrinter(),game.HandsFull);
        }

        internal bool Aim(Ray ray)
        {
            if(!root || game.Outside || game.Seat!=Expedition.Station.Walking) return false;
            return model.Reach.Raycast(ray,out var hit,2.3f) &&
                !(Physics.Raycast(ray,out var wall,hit.distance-.02f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && !wall.transform.IsChildOf(root));
        }

        internal string Prompt => model is MakerPrinter { Legible:true }?"":Keys(Door(State),"printer");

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
            state.Printing=own.Recipe==0?0:(int)Print.Table[own.Recipe-1].Makes;
            state.Printed=own.Done;
        }

        internal void Restore(JourneyRecord state)
        {
            held.Clear();
            broken=0;
            flight?.Forget();
            seen=-1;
            if(state.Learned?.Length>0) { foreach(int item in state.Learned) if(item is >0 and <Stuff.Range && Items.Known((Tool)item)) held.Add((Tool)item); }
            // A journey from before the printer knows what it already owned.
            else foreach(var store in new[]{game.Pack.Store,game.Stores}) foreach(var s in store.Slots) if(!s.Empty) held.Add(s.Item);
            own=new MakerState { Kind=MakerState.Printer };
            int row=state.Printing is >0 and <Stuff.Range?Print.Row((Tool)state.Printing):0;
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
            if(Cells.Held!=null || Freight?.CarriedBy(FreightPeer)!=null || !Goods.Aim(ray)) return false;
            focus=Use.Printer;
            Prompt=Goods.Prompt;
            return true;
        }
    }
}
