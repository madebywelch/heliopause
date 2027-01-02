using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // A quote reserves nothing. The host checks the same pocket and sources
    // again when the pilot asks to assemble one fitting.
    internal readonly struct HomeRecipe
    {
        internal readonly HomeKind Kind;
        internal readonly HomeCost Cost;
        internal readonly int Home, Ship, Carried, Steel, Slot;
        internal readonly (int left,int sent) Balance;
        internal int Blocks => Home+Ship+Carried;
        internal static readonly HomeKind[] Choices={
            HomeKind.Furnace, HomeKind.PowerPost,
            HomeKind.Locker, HomeKind.Bunk,
            HomeKind.Shelf, HomeKind.Closet,
            HomeKind.Table, HomeKind.Chair,
            HomeKind.OilTank, HomeKind.Compost,
        };
        internal static bool Known(HomeKind kind) => System.Array.IndexOf(Choices,kind)>=0;
        internal HomeRefusal Why => !Known(Kind)?HomeRefusal.Changed:Slot<0?HomeRefusal.Pack:
            Blocks<Cost.Blocks?HomeRefusal.Stock:Steel<Cost.Steel?HomeRefusal.Steel:HomeRefusal.None;

        internal HomeRecipe(HomeKind kind,bool free,int home,int ship,bool awayFromBoth,ItemStore pack,int belt)
        {
            Kind=kind;
            Cost=free || !Known(kind)?default:HomeCost.Of(kind);
            Home=home;
            Ship=ship;
            Carried=HomeLedger.Carried(pack);
            Steel=pack.Holds(Tool.Steel);
            Slot=Destination(pack,belt);
            var payment=HomeLedger.BlockPayment(Cost.Blocks,home,ship);
            int sent=awayFromBoth && payment.opened<=Carried?payment.opened-payment.shortfall:0;
            Balance=(home+ship+Carried-Cost.Blocks-sent,sent);
        }

        internal static int Destination(ItemStore pack,int belt)
        {
            bool Free(int i) => pack.Slots[i].Empty && pack.Takes(i,Tool.Fitting);
            if((uint)belt<Inventory.BeltSize && Free(belt)) return belt;
            // ItemStore.Free wraps back to the belt. Leave those slots for the pilot.
            for(int i=Inventory.BeltSize;i<pack.Slots.Length;i++) if(Free(i)) return i;
            return -1;
        }
    }

    internal sealed partial class HomeBuild
    {
        int shelterSlot=-1;
        internal int CaseSlot => HomeRecipe.Destination(game.Pack.Store,shelterSlot);

        internal HomeRecipe Recipe(HomeKind kind) => Recipe(kind,out _);

        internal HomeRecipe Recipe(HomeKind kind,out HomeSite home) =>
            Ledger.Recipe(game.FreightPeer,kind,Field,game.Pack.Store,shelterSlot,out home);

        internal HomeRefusal Craft(HomeKind kind)
        {
            var recipe=Recipe(kind);
            game.Pack.ClearCraft();
            var no=recipe.Why;
            if(no==HomeRefusal.None) no=Field.Submit(new HomeEdit { Action=HomeAction.Craft, Kind=kind, State=(byte)recipe.Slot });
            if(no!=HomeRefusal.None || !Guest)
                game.Pack.CraftResult(kind,recipe.Slot,no,Ledger.CraftBalance);
            if(no==HomeRefusal.None && !Guest)
            {
                game.Pack.Recount();
                Field.Touch();
            }
            return no;
        }
    }

    internal sealed partial class HomeLedger
    {
        internal HomeRecipe Recipe(int peer,HomeKind kind,IHomeWorld world,ItemStore pack,int belt,out HomeSite home)
        {
            home=null;
            foreach(var site in sites)
                if(world.MayBuild(peer,site.Owner) && world.AtStock(peer,site)) { home=site; break; }
            bool near=home==null?world.ShipAtFeet(peer):world.ShipNear(peer,home.Anchor.World,home.Anchor.East,home.Anchor.North);
            return new HomeRecipe(kind,Creative,home?.Stock??0,near?Stock(peer):0,home==null && !near,pack,belt);
        }

        internal (int left,int sent) CraftBalance { get; private set; }

        HomeRefusal Craft(in HomeEdit edit,IHomeWorld world,ItemStore pack,out HomeSite home)
        {
            home=null;
            if(pack==null || !HomeRecipe.Known(edit.Kind) || edit.Site!=0) return HomeRefusal.Changed;
            var recipe=Recipe(edit.Peer,edit.Kind,world,pack,edit.State,out home);
            if(home!=null && !world.Ready(home)) return HomeRefusal.CatchingUp;
            if(recipe.Slot!=edit.State) return HomeRefusal.Pack;
            if(recipe.Why!=HomeRefusal.None) return recipe.Why;

            // No callback or further refusal between payment and filling the checked slot.
            int left=recipe.Carried;
            if(!Creative)
            {
                var no=Spend(home,edit.Peer,recipe.Cost.Blocks,recipe.Home,recipe.Ship,ref left);
                if(no!=HomeRefusal.None) return no;
                for(int kg=left;kg<recipe.Carried;kg+=Items.KitKg) pack.Take(Tool.Kit);
                for(int i=0;i<recipe.Cost.Steel;i++) pack.Take(Tool.Steel);
            }
            pack.Slots[recipe.Slot]=ItemStack.Case(edit.Kind);
            pack.Revision++;
            CraftBalance=recipe.Balance;
            Reward?.Invoke(edit.Peer,Experience.Craft,256+(int)edit.Kind);
            if(home!=null && home.Stock!=recipe.Home)
            {
                home.Revision++;
                Changed?.Invoke(home,new HomeChange { Action=HomeAction.Haul });
            }
            return HomeRefusal.None;
        }
    }

    internal sealed partial class HomeField
    {
        public bool AtStock(int peer,HomeSite site) => Feet(peer,site,out var p) && AtStock(site,p);

        public bool ShipAtFeet(int peer)
        {
            if(peer!=game.FreightPeer || game.Crew?.Visiting==true)
                return CrewHomes.ShipAtFeet(game.Crew,peer,this);
            return Lying(game) && WithinHose();
        }

        internal bool WithinHose()
        {
            var p=game.Rotation*game.transform.position;
            return p.x*p.x+p.z*p.z<=HomeLedger.Hose*HomeLedger.Hose;
        }
    }

    internal sealed partial class CrewHomes
    {
        internal static bool ShipAtFeet(CrewSession crew,int peer,IHomeWorld world)
        {
            if(crew?.Pilot(peer) is not CrewPilot pilot || pilot.Frame.Lost ||
                crew.Pilot(pilot.Aboard) is not CrewPilot deck || deck.Frame.Orbit || deck.Frame.Lost ||
                !CrewCoordinates.Valid(deck.Frame)) return false;
            var origin=Place.Of(deck.Frame);
            var p=deck.Frame.Rotation.normalized*pilot.Frame.Feet;
            return world.ShipNear(peer,origin.World,origin.East+p.x,origin.North+p.z);
        }
    }
}
