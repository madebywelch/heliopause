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
        // Cubic metres of ore face for one good lump, and the most that one bite gives.
        const float Face=.2f;
        const int Handful=3;
        readonly Expedition game;
        readonly HashSet<Tool> held=new();
        // Everything this pilot has ever had in the pack, as numbers of Tool.
        internal IReadOnlyCollection<Tool> Held => held;
        int seen=-1;
        float broken, quiet, crowded;

        internal Crafting(Expedition game) => this.game=game;

        internal bool Telling => Time.time<quiet;

        // -------------------------------------------------------------- ore

        // The best pieces of a bite go into the pack. The rest is spoil in the hopper. True when that
        // is all there is to say about it.
        internal bool Found(in GroundJudge.Yield got)
        {
            if(!Smelt.Uses(got.best)) return false;
            broken+=got.ore/Face;
            int lumps=Math.Min(Handful,(int)broken), taken=0;
            broken=Math.Min(1,broken-lumps);
            for(;taken<lumps;taken++) if(!game.Pack.Store.Add(Stuff.Lump(got.best,got.grade),Inventory.BeltSize)) break;
            Learn();
            if(Telling) return true;
            if(taken<lumps && Time.time>crowded) { crowded=Time.time+6; game.CrewNotice("No room for more ore in the pack"); return true; }
            if(taken==0) return false;
            int all=game.Pack.Store.Holds(Stuff.Item(got.best));
            game.CrewNotice($"{Ore.Of(got.best).Name}    {Stuff.Word(got.grade).ToLowerInvariant()} grade    {all} in the pack");
            return true;
        }

        // -------------------------------------------------------- learning

        internal bool Knows(Substance s)
        {
            if(held.Contains(Stuff.Item(s))) return true;
            foreach(var item in held) if(Stuff.IsOre(item) && Smelt.From(s,Stuff.Ore(item))) return true;
            return false;
        }
        // Seen from the first of its materials on, or by somebody who has one.
        internal bool Knows(in Print row)
        {
            if(!row.Real) return false;
            if(held.Contains(row.Makes)) return true;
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

        // "Copper. You can now make wire and lamps."
        void Tell(Tool item)
        {
            var before=new List<string>();
            void Gather(List<string> into)
            {
                for(var s=Substance.Steel;s<=Substance.Alloy;s++) if(Knows(s)) into.Add(Items.Of(Stuff.Item(s)).Name.ToLowerInvariant());
                foreach(var row in Print.Table) if(Knows(row)) into.Add(Plural(row.Makes));
            }
            Gather(before);
            held.Add(item);
            // Whoever holds steel needs no word about steel.
            var now=new List<string>();
            Gather(now);
            now.RemoveAll(name=>before.Contains(name) || name==Items.Of(item).Name.ToLowerInvariant());
            seen=-1; // Another new thing may have come with it.
            if(now.Count==0) return;
            string name=Stuff.IsOre(item)?Plain(Stuff.Ore(item)):Items.Of(item).Name;
            quiet=Time.time+7;
            game.CrewNotice($"{name}. You can now make {List(now)}.",7);
        }

        static string Plural(Tool item) => item switch
        {
            Tool.Lamp=>"lamps", Tool.Cartridge=>"spare air", Tool.Monocular=>"monoculars", Tool.Detector=>"life detectors", Tool.FoamCharge=>"foam refills",
            _=>Items.Of(item).Name.ToLowerInvariant()
        };
        static string Plain(Matter ore) => ore switch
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

        // What a pilot can reach for a print: the pack, and aboard the own ship its stores.
        internal int Has(Substance s) => game.Pack.Store.Holds(Stuff.Item(s))+(Guest?0:game.Stores.Holds(Stuff.Item(s)));
        internal bool Affords(in Print row)
        {
            foreach(var (what,count) in row.Cost) if(Has(what)<count) return false;
            return true;
        }

        internal bool Begin(int index)
        {
            ref readonly var row=ref Print.Table[index];
            if(State.Recipe!=0 || !row.Real || !Affords(row) || Guest && (Remote==null || Remote.Asking)) return false;
            foreach(var (what,count) in row.Cost)
                for(int i=0;i<count;i++) if(!game.Pack.Store.Take(Stuff.Item(what)) && !Guest) game.Stores.Take(Stuff.Item(what));
            if(Guest) Remote.Ask(index+1);
            else Start(index+1);
            game.SwitchSound(true);
            return true;
        }
        // A friend's print was not to be. What went in comes out again.
        internal void Refund(int recipe)
        {
            if(recipe<1 || recipe>Print.Table.Length) return;
            foreach(var (what,count) in Print.Table[recipe-1].Cost)
                for(int i=0;i<count;i++) game.Pack.Store.Add(Stuff.Item(what),Inventory.BeltSize);
        }

        internal bool Start(int recipe)
        {
            if(own.Recipe!=0 || recipe<1 || recipe>Print.Table.Length || !Print.Table[recipe-1].Real) return false;
            own=new MakerState { Kind=MakerState.Printer, Recipe=(byte)recipe, Running=true };
            return true;
        }

        internal bool Take()
        {
            var state=State;
            if(!state.Finished) return false;
            var thing=Print.Table[state.Recipe-1].Thing;
            if(game.Pack.Store.Room(thing.Item)<0) { game.CrewNotice("No room in the pack"); return false; }
            if(Guest) { if(Remote==null || Remote.Asking) return false; Remote.Ask(CrewMakers.Fetch); return true; }
            Hand(state.Recipe);
            own=new MakerState { Kind=MakerState.Printer };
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
            game.Pack.Store.Add(thing);
            held.Add(thing.Item);
            game.CrewNotice(Items.Of(thing.Item).Name+" taken",2);
            game.SwitchSound(true);
        }

        internal void Tick(float dt)
        {
            Learn();
            if(own.Running)
            {
                ref readonly var row=ref Print.Table[own.Recipe-1];
                double want=row.KWh*dt/row.Seconds;
                float share=want>0?(float)(game.Power.Give(want)/want):0;
                own.Starved=share<.9f;
                own.Done+=share*dt/row.Seconds;
                if(own.Done>=1)
                {
                    own.Done=1;
                    own.Running=own.Starved=false;
                    if(!Guest) game.CrewNotice(Items.Of(row.Makes).Name+" is ready in the printer",5);
                }
            }
            Present(dt);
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
                model=MakerModel.Build(MakerState.Printer,root);
            }
            if(root) model.Show(State,dt);
        }

        internal bool Aim(Ray ray)
        {
            if(!root || game.Outside || game.Seat!=Expedition.Station.Walking) return false;
            return model.Reach.Raycast(ray,out var hit,2.3f) &&
                !(Physics.Raycast(ray,out var wall,hit.distance-.02f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && !wall.transform.IsChildOf(root));
        }

        internal string Prompt
        {
            get
            {
                var state=State;
                if(state.Recipe==0) return "E   Open the printer";
                string name=Items.Of(Print.Table[state.Recipe-1].Makes).Name.ToLowerInvariant();
                return state.Finished?"E   Take the "+name:$"E   Open the printer     {char.ToUpperInvariant(name[0])+name[1..]}, {100*state.Done:0}%";
            }
        }

        internal void Use()
        {
            if(State.Finished) Take();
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
            quiet=broken=0;
            seen=-1;
            if(state.Learned?.Length>0) { foreach(int item in state.Learned) if(item is >0 and <Stuff.Range && Items.Known((Tool)item)) held.Add((Tool)item); }
            // A journey from before the printer knows what it already owned.
            else foreach(var store in new[]{game.Pack.Store,game.Stores}) foreach(var s in store.Slots) if(!s.Empty) held.Add(s.Item);
            own=new MakerState { Kind=MakerState.Printer };
            int row=state.Printing is >0 and <Stuff.Range?Print.Row((Tool)state.Printing):0;
            if(row==0 || !Print.Table[row-1].Real || !(state.Printed is >=0 and <=1)) return;
            own.Recipe=(byte)row;
            own.Done=state.Printed;
            own.Running=own.Done<1;
        }
    }

    public sealed partial class Expedition
    {
        Crafting goods;
        internal Crafting Goods => goods??=new Crafting(this);

        bool AimPrinter(Ray ray)
        {
            if(Cells.Held!=null || Freight?.CarriedBy(FreightPeer)!=null || !Goods.Aim(ray)) return false;
            focus=Use.Printer;
            Prompt=Goods.Prompt;
            return true;
        }
    }
}
