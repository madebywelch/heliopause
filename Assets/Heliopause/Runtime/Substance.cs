using System;
using System.Collections.Generic;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // What a home melts out of the ground. Blocks are the building stock, which
    // is counted in kilograms and never carried.
    internal enum Substance : byte { Blocks, Steel, Glass, Aluminium, Wire, Carbon, Cells, Circuits, Alloy }

    // Materials and ores as things in a slot. Their numbers stand far from those
    // of the tools, so that a new tool never moves one of them in a save.
    internal static class Stuff
    {
        internal const int Range=96, FirstGood=(int)Tool.Lamp, FirstOre=(int)Tool.Ore, Ores=(int)Matter.Diamond-(int)Matter.Quartz+1, Kinds=(int)Substance.Alloy+1;
        // A lump is what one hand picks off the face. The richest is a little over 1.
        internal const float LumpKg=3, Richest=1.4f;
        internal const int Lumps=20, Bars=50;

        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Items.Info[] table=Table();
        internal static ref readonly Items.Info Of(Tool item) => ref table[(int)item<Range?(int)item:0];
        internal static bool Known(Tool item) => (int)item<Range && table[(int)item].Name!=null;

        internal static Tool Item(Substance s) => s==Substance.Blocks?Tool.None:(Tool)((int)Tool.Steel-1+(int)s);
        internal static Substance Made(Tool item) => IsMaterial(item)?(Substance)((int)item-(int)Tool.Steel+1):Substance.Blocks;
        internal static bool IsMaterial(Tool item) => item is >=Tool.Steel and <=Tool.Alloy;
        internal static bool IsOre(Tool item) => (int)item>=FirstOre && (int)item<FirstOre+Ores;
        // Goods are carried and worked, but no hand holds them up like a tool.
        internal static bool Loose(Tool item) => IsMaterial(item) || IsOre(item) || item is Tool.Strap or Tool.Dung or Tool.HullPlate or Tool.Cuttings or Tool.Compost or Tool.PaneSkin or Tool.Hay or Tool.Keepnut or Tool.Cellarbread or Tool.LeafturnerShell or Tool.Thread or Tool.CoatedThread;
        // Charge counts straps already sewn. Coating doubles both capacity and spent uses.
        internal static int ThreadLife(Tool item) => item==Tool.CoatedThread?4:2;
        internal static Tool Item(Matter ore) => (Tool)(FirstOre+(int)ore-(int)Matter.Quartz);
        internal static Matter Ore(Tool item) => IsOre(item)?(Matter)((int)item-FirstOre+(int)Matter.Quartz):Matter.Air;

        internal static ItemStack Lump(Matter ore,float grade) => new() { Item=Item(ore), Count=1, Charge=Math.Clamp(grade,0,Richest) };
        // The mean grade of a stack of lumps.
        internal static float Grade(in ItemStack stack) => stack.Count>0?(float)(stack.Charge/stack.Count):0;
        internal static string Word(float grade) => grade<.22f?"Trace":grade<.42f?"Poor":grade<.68f?"Good":"Rich";

        static Items.Info[] Table()
        {
            var rows=new Items.Info[Range];
            void Row(Tool item,string name,string purpose,string spec,int limit,float kg) => rows[(int)item]=new Items.Info(name,purpose,spec,limit,kg);
            // It goes into the socket of a ship and never into a can.
            Row(Tool.FoamCharge,"Foam refill","Press it into the foam socket of the ship. It gives one full can.","One can of foam",6,2+Print.RefillOil*.001f);
            // Every ship brings its own, so nobody is handed one.
            Row(Tool.CabinSuit,"Cabin suit","Thin and light, for the hours at the helm. Its hood folds out by itself when the air goes. Takes two places.",Items.AirMinutes(Tool.CabinSuit,0)+"   /   0 to 38 °C",1,5.5f);
            Row(Tool.FieldSuit,"Field suit","For long walks where it is mild. Takes two places.",Items.AirMinutes(Tool.FieldSuit,0)+"   /   -10 to 50 °C",1,14);
            Row(Tool.ColdSuit,"Deep cold suit","For nights on ice and for open space. Heavy, slow and full of pockets. Takes two places.",Items.AirMinutes(Tool.ColdSuit,0)+"   /   -130 to 45 °C",1,31);
            Row(Tool.Lamp,"Hand lamp","Switch it on or off in your hand.","60 m",1,.7f);
            Row(Tool.Satellite,"Satellite","Take it out on the safety line in orbit. Open both leaves. After release, gas jets turn the case to the sun.","20 kg   /   One hour on battery",1,20);
            Row(Tool.Fitting,"Home fitting","Select it on the belt to place it.","Turn to adjust its position",1,0);
            Row(Tool.Box,"Ore box","Set it down where you dig and the lumps go in. Beside a furnace it empties in one go.","200 kg when full   /   Carried like a case",1,5);
            Row(Tool.Canister,"Oil canister","Aim at the wet centre of an oil seep and hold left click to fill. Keep oil for the tripod drill, or pour it into an Oil tank at home to free the canister.","20 L   /   Light oil",1,3);
            Row(Tool.OilPump,"Oil pump","Place on level ground near oil. Aim at a wet seep or a drilled hole to lay the hose. The ship powers the pump. Oil goes into the pillow tank.","5 L/s   /   Needs 2 kW",1,10);
            Row(Tool.Tripod,"Tripod drill","E on ground to unfold. Fit rods at the head. Stand an ore box under the chute. Aim at the base to fold.","40 × 1 m rods   /   Needs 31 kW and oil",1,18);
            Row(Tool.Grip,"Multi-tool","In Dig, a ring fills as the blue beam cuts ore. Scan shows dots or ore grade. Look shows distance and zoom.","Three modes",1,
                Items.Of(Tool.Mover).Kg+Items.Of(Tool.Detector).Kg+Items.Of(Tool.Monocular).Kg);
            Row(Tool.Strap,"Cargo strap","In the Dray, aim at a case or a parked vehicle on the floor and press L. The strap holds it in a crash, and comes back when you undo it.","One for each case or vehicle",10,1.9f);
            Row(Tool.HullPlate,"Hull plate","A replacement steel panel for a torn ship hull.","Reinforced steel",1,4);
            Row(Tool.PaneSkin,"Shed Panewort skin","Leave it in a tray beside a Cellarer mouth. Bring one aluminium to fold the tray.","Dry husk   /   1 g",30,.001f);
            Row(Tool.Cellarbread,"Cellarbread",$"A fed Cellarer family leaves this fungus on the sand. Compost {HomeCompost.Portions} portions with one grazer dung.","Dry weight   /   1 g",30,.001f);
            Row(Tool.LeafturnerShell,"Leafturner shells","Split backs sifted from wet Tidewillow leaves. Crush into a fine coating for thread.","One pinch   /   50 mg",50,.00005f);
            Row(Tool.Thread,"Sedge thread","Sew a cargo strap with 1 steel and 1 carbon. Leafturner shells double the life of the remaining thread.","",1,.005f);
            Row(Tool.CoatedThread,"Coated thread","Sew a cargo strap with 1 steel and 1 carbon. A coat of Leafturner shells slows fraying.","",1,.00505f);
            Row(Tool.Dung,"Grazer dung","Mix with dry cuttings for compost. Keep out of water.","Dry weight   /   5 g",100,DungPat.Grams*.001f);
            Row(Tool.Cuttings,"Dry cuttings","Spin into thread or mix with an equal weight of grazer dung in a compost bin.","Dry weight   /   5 g",100,.005f);
            Row(Tool.Hay,"Rich hay","Knotbloom cut above the crown. A third stays in flower for Wickwings.","Dry weight   /   5 g",100,.005f);
            Row(Tool.Compost,"Cured compost","Dark crumbs for the roots of Ribbon Sedge.","Dry weight   /   6 g",100,.006f);
            Row(Tool.Keepnut,"Keepnut",$"Gathered in Thinning. Char {Smelt.Nuts} in a furnace for one Carbon bar.","Whole nut   /   10 g",100,.01f);
            Row(Tool.Steel,"Steel","For bottles, housings and anything that has to hold.","Iron melted with a little graphite",Bars,1);
            Row(Tool.Glass,"Glass","For lamps, lenses and windows.","Molten quartz",Bars,1);
            Row(Tool.Aluminium,"Aluminium","Light and tight. For tool housings.","Out of bauxite, with a lot of power",Bars,1);
            Row(Tool.Wire,"Wire","For everything with power in it.","Drawn copper",Bars,1);
            Row(Tool.Carbon,"Carbon","For fibre, foam and filters.","Pressed graphite or Keepnut charcoal",Bars,1);
            Row(Tool.Cells,"Cells","Store the power of small tools.","Lithium with nickel or cobalt, on graphite",Bars,1);
            Row(Tool.Circuits,"Circuits","The brains of instruments.","Silicon, tin and silver or gold",Bars,1);
            Row(Tool.Alloy,"Hard alloy","For cutter heads and deep cold.","Nickel with chromium and titanium",Bars,1);
            for(int i=0;i<Ores;i++)
            {
                ref readonly var ore=ref Heliopause.Ore.Of((Matter)((int)Matter.Quartz+i));
                if(!Smelt.Uses(ore.Matter)) continue;
                string name=Crafting.Plain(ore.Matter);
                string purpose=name==ore.FullName?"Goes into the furnace at home.":$"{ore.FullName}. Goes into the furnace at home.";
                rows[FirstOre+i]=new Items.Info(name,purpose,ore.Mineral,Lumps,LumpKg);
            }
            return rows;
        }
    }

    // One row for each way to a material. The main ore is counted in whole lumps.
    // What goes in with it is a share of a lump and may be one of two ores.
    //
    // Per lump of 3 kg: rich hematite holds two thirds iron, and taking its oxygen
    // away and carburising it uses about a quarter of its weight in graphite.
    // Meteoric iron is metal already and only lacks the trace of carbon. Quartz melts
    // whole, at 1,700 degrees. Bauxite gives a quarter of its weight in aluminium,
    // split by current between anodes that do not burn, for six times the power that
    // copper takes. Cells need nickel or cobalt beside the lithium, and graphite for
    // the other pole. Silicon for circuits is quartz that graphite has reduced.
    // Nickel, chromium and titanium together are the alloy of turbine blades.
    // All energies are a tenth of the real ones, as days here are short as well.
    internal readonly struct Smelt
    {
        internal readonly struct Part
        {
            internal readonly Matter Ore, Or;
            internal readonly float Share;
            internal Part(Matter ore,float share,Matter or=Matter.Air) { Ore=ore; Share=share; Or=or; }
        }
        internal readonly Substance Makes;
        internal readonly Matter Main;
        internal readonly float Bars, KWh; // Per batch, at good grade for ore.
        internal const int Nuts=400;
        internal bool Charcoal => Main==Matter.Air;
        internal Tool Input => Charcoal?Tool.Keepnut:Stuff.Item(Main);
        internal int Batch => Charcoal?Nuts:1;
        internal float Output(float grade) => Charcoal?Bars:Bars*Yield(grade);
        // Positive keys in existing saves are Matter numbers. Keep other inputs distinct.
        internal int SaveKey => Charcoal?-(int)Input:(int)Main;
        internal readonly Part[] With;
        Smelt(Substance makes,Matter main,float bars,float kWh,params Part[] with) => (Makes,Main,Bars,KWh,With)=(makes,main,bars,kWh,with);

        // What needs most comes first, so quartz and graphite are kept for
        // something better that can be made of them.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        internal static readonly Smelt[] Table=
        {
            new(Substance.Alloy,Matter.Nickel,1.5f,.30f,new Part(Matter.Chromite,.5f),new Part(Matter.Titanium,.25f)),
            new(Substance.Circuits,Matter.Tin,2,.15f,new Part(Matter.Silver,.25f,Matter.Gold),new Part(Matter.Quartz,.5f),new Part(Matter.Graphite,.1f)),
            new(Substance.Cells,Matter.Lithium,2,.12f,new Part(Matter.Nickel,.5f,Matter.Silver),new Part(Matter.Graphite,.25f)),
            new(Substance.Steel,Matter.Iron,2,.08f,new Part(Matter.Graphite,.25f)),
            new(Substance.Steel,Matter.Meteorite,2.7f,.05f,new Part(Matter.Graphite,.02f)),
            new(Substance.Aluminium,Matter.Aluminium,.8f,.25f),
            new(Substance.Wire,Matter.Copper,1.5f,.04f),
            new(Substance.Glass,Matter.Quartz,2,.06f),
            new(Substance.Carbon,Matter.Graphite,2,.02f),
            // Four kg of whole nuts leave one kg of charcoal after water and volatiles escape.
            new(Substance.Carbon,Matter.Air,1,.08f)
        };

        // A poor grade gives less, never nothing. Good ore, at 0.6, gives what the row says.
        internal static float Yield(float grade) => Math.Clamp(.5f+.85f*grade,.5f,1.6f);

        internal static bool Uses(Matter ore)
        {
            foreach(var row in Table) if(row.Touches(ore)) return true;
            return false;
        }
        internal static int Row(Matter main) => SavedRow((int)main);
        internal static int SavedRow(int key) => Array.FindIndex(Table,row => row.SaveKey==key)+1;
        internal bool Touches(Matter ore)
        {
            if(Charcoal) return false;
            if(Main==ore) return true;
            foreach(var part in With) if(part.Ore==ore || part.Or==ore && ore!=Matter.Air) return true;
            return false;
        }
        internal static bool From(Substance s,Matter ore)
        {
            // Graphite goes into steel as well, but what one has to find for steel is iron.
            if(ore==Matter.Air) return false;
            bool leads=Array.Exists(Table,row=>row.Main==ore);
            foreach(var row in Table) if(row.Makes==s && (leads?row.Main==ore:row.Touches(ore))) return true;
            return false;
        }
    }

    // What the small printer in a ship makes, and what only the large one at home does.
    internal readonly struct Print
    {
        internal readonly Tool Makes;
        internal readonly HomeKind Fitting;
        internal string Name => Makes==Tool.Grip?"Upgrade multi-tool":Fitting==HomeKind.None?Items.Of(Makes).Name:HomeShape.Name(Fitting);
        internal int Blocks => Fitting==HomeKind.None?0:HomeCost.Of(Fitting).Blocks;
        // Tools keep their byte IDs. Folded items also identify the saved HomeKind.
        internal int ProductId => Fitting==HomeKind.None?(int)Makes:256+(byte)Fitting;
        internal static int SavedRow(int id) => id<=0?0:Array.FindIndex(Table,row=>row.ProductId==id)+1;
        internal readonly float Seconds, KWh;
        internal bool Home => Fitting!=HomeKind.None || Outfits.Is(Makes);
        internal bool Ship => !Outfits.Is(Makes);
        internal int OutputSlot(ItemStore tray)
        {
            for(int i=0;i<tray.Slots.Length;i++)
                if(tray.Slots[i].Item==Makes && tray.Slots[i].Fitting==Fitting) return i;
            return -1;
        }
        internal readonly (Substance what,int count)[] Cost;
        internal static int RefillOil => Pool.Density(Pool.Oil); // One litre per refill, in grams.
        internal int OilGrams => Makes==Tool.FoamCharge?RefillOil:0;
        const float Bar=3; // Seconds that one bar takes.
        Print(Tool makes,float kWh,params (Substance,int)[] cost)
        {
            (Makes,KWh,Cost,Seconds)=(makes,kWh,cost,0);
            Fitting=HomeKind.None;
            foreach(var (_,count) in cost) Seconds+=Bar*count;
        }

        Print(HomeKind kind,float kWh) : this(Tool.Fitting,kWh,Bars(HomeCost.Of(kind))) => Fitting=kind;

        static (Substance,int)[] Bars(HomeCost cost)
        {
            var bars=new List<(Substance,int)>();
            void Add(Substance what,int count) { if(count>0) bars.Add((what,count)); }
            Add(Substance.Steel,cost.Steel);
            Add(Substance.Glass,cost.Glass);
            Add(Substance.Aluminium,cost.Aluminium);
            Add(Substance.Wire,cost.Wire);
            Add(Substance.Cells,cost.Cells);
            return bars.ToArray();
        }

        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        internal static readonly Print[] Table=
        {
            new(Tool.Lamp,.05f,(Substance.Steel,1),(Substance.Glass,1),(Substance.Wire,1)),
            new(Tool.Cartridge,.10f,(Substance.Steel,2),(Substance.Carbon,2)),
            // The foam teams bring the can and its refill. A row sleeps until its name is in Inventory.Tool.
            new(Named("Foam"),.10f,(Substance.Steel,1),(Substance.Carbon,2)),
            new(Named("FoamCharge"),.08f,(Substance.Carbon,2)),
            new(Tool.Monocular,.15f,(Substance.Glass,4),(Substance.Steel,2)),
            new(Tool.Detector,.50f,(Substance.Circuits,4),(Substance.Cells,2),(Substance.Glass,2),(Substance.Wire,2),(Substance.Aluminium,2)),
            new(Tool.Box,.10f,(Substance.Steel,4),(Substance.Carbon,1)),
            new(Tool.Builder,.30f,(Substance.Steel,6),(Substance.Circuits,2)),
            new(Tool.Mover,.30f,(Substance.Steel,6),(Substance.Circuits,2)),
            new(Tool.Strap,.04f,(Substance.Steel,1),(Substance.Carbon,1)),
            // A kilogram of suit for each bar. Both draw a little less than a furnace.
            new(Tool.FieldSuit,.20f,(Substance.Carbon,8),(Substance.Steel,2),(Substance.Glass,2),(Substance.Wire,2)),
            new(Tool.ColdSuit,.50f,(Substance.Carbon,14),(Substance.Alloy,8),(Substance.Aluminium,3),(Substance.Glass,2),(Substance.Wire,4)),
            new(Tool.Canister,.10f,(Substance.Steel,3)),
            new(Tool.Tripod,.5f,(Substance.Steel,15),(Substance.Circuits,2),(Substance.Wire,1)),
            new(Tool.HullPlate,.10f,(Substance.Steel,4)),
            new(Tool.Satellite,.75f,(Substance.Aluminium,8),(Substance.Glass,4),(Substance.Cells,4),(Substance.Circuits,2),(Substance.Wire,2)),
            new(HomeKind.Printer,.30f),
            new(HomeKind.Panel,.05f),
            new(HomeKind.Thermometer,.05f),
            new(HomeKind.Lamp,.05f),
            new(HomeKind.Heater,.15f),
            new(HomeKind.Cooler,.15f),
            new(HomeKind.Battery,.60f),
            new(HomeKind.Dock,.18f),
            new(HomeKind.AirUnit,.24f),
            new(HomeKind.Solar,.40f),
            new(HomeKind.Turbine,.40f),
            new(HomeKind.Press,.30f),
            new(Tool.OilPump,.30f,(Substance.Steel,6),(Substance.Wire,2),(Substance.Carbon,2)),
            new(Tool.Grip,.05f,(Substance.Steel,1)),
            new(HomeKind.SuitStand,.05f)
        };
        static Tool Named(string name) => Enum.TryParse(name,out Tool tool)?tool:Tool.None;
        // Saves know a row by what it makes, so the list can change.
        internal static int Row(Tool makes) => SavedRow((int)makes);
        internal bool Real => Items.Known(Makes);
        // Rows as machines count them, from one.
        internal static bool AtHome(int recipe) => recipe>0 && recipe<=Table.Length && Table[recipe-1].Home;
        internal static bool Aboard(int recipe) => recipe>0 && recipe<=Table.Length && Table[recipe-1].Ship;
        // In kW, while it has all it wants.
        internal double KW => KWh*3600/Seconds;
        int Count(Substance s) { foreach(var (what,count) in Cost) if(what==s) return count; return 0; }
        internal HomeCost Price => new(Blocks,Count(Substance.Steel),Count(Substance.Glass),Count(Substance.Aluminium),Count(Substance.Wire),
            Count(Substance.Cells),Count(Substance.Carbon),Count(Substance.Alloy));
        internal bool Needs(Substance s) { foreach(var (what,_) in Cost) if(what==s) return true; return false; }

        // A new bottle is empty. It fills wherever the suit does. A multi-tool is only ever upgraded.
        internal ItemStack Thing => Fitting!=HomeKind.None?ItemStack.Case(Fitting):Makes==Tool.Cartridge?new ItemStack { Item=Makes, Count=1 }:
            Makes==Tool.Grip?new ItemStack { Item=Makes, Count=1, Charge=(int)ClawFit.Upgraded }:ItemStack.Of(Makes);
    }
}
