using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    internal sealed partial class CrewHomes
    {
        internal IHomeWorld ServerYard => world;

        // A paid job near completion. A fitted cell runs life support, but
        // only a battery or a generating source can feed the printer.
        internal void PrepareServerPrint()
        {
            var site=Ledger.Sites.Single();
            void Place(HomeKind kind,short x,short z,byte yaw)
            {
                var edit=new HomeEdit { Peer=site.Owner, Site=site.Id, Revision=site.Revision, Action=HomeAction.Place, Kind=kind,
                    Spot=new HomeFitting { Kind=kind, Mount=HomeMount.Floor, X=x, Z=z, Yaw=yaw } };
                var result=Ledger.Commit(edit,new TwoPilots.Flat(),out _);
                if(result!=HomeRefusal.None) throw new InvalidOperationException($"{kind} refused: {result}");
            }
            Place(HomeKind.Battery,20,-18,0);
            Place(HomeKind.Printer,0,19,12);
            site.Power.Set(site.Power.Batteries.Single().Id,true,9);
            ushort id=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Printer).Id;
            Benches.Restore(site,id,(int)Tool.FieldSuit,.9f,false);
        }
    }

    public sealed partial class TwoPilots
    {
        HomeLedger Land => game.Home.Ledger;

        // The captain has a solo flight with a home on another planet.
        internal sealed class Flat : IHomeWorld
        {
            public bool Ground(int world,double east,double north,out float height) { height=5; return true; }
            public HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind) => HomeRefusal.None;
            public bool Reaches(int peer,HomeSite site,Vector3 local) => true;
            public bool ShipNear(int peer,int world,double east,double north) => true;
            public bool MayBuild(int peer,int owner) => true;
            public HomeRefusal Standing(HomeSite site,in HomeFitting spot) => HomeRefusal.None;
            public bool Celled(int slot) => false;
            public HomeRefusal AtPort(int peer,int ship,HomeSite site) => HomeRefusal.Reach;
            public bool Trodden(HomeSite site,in HomeFitting spot) => false;
            public bool Present(int peer,HomeSite site) => true;
        }
        static string Saves => Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
        static void SaveFlight(int terrain=0)
        {
            var ledger=new HomeLedger();
            ledger.Provision(0);
            var ask=new HomeEdit { Action=HomeAction.Bundle, Kind=HomeKind.FieldFloor, Key=HomeShape.Origin, Amount=2, Anchor=new HomeAnchor { World=2, East=1200, North=-800, Level=5.2f } };
            if(ledger.Commit(ask,new Flat(),out var site)!=HomeRefusal.None) throw new InvalidOperationException("No home for the solo flight");
            site.Name="Far Camp";
            var data=new JourneyRecord { Version=JourneyRecord.Schema, Terrain=terrain, Seed=7, Ship=ShipType.Dray.Id, Credits=640, Target=1, Epoch=5000, Weather=6000, Charge=900, Integrity=88, Pressure=94, Suit=600, Oxygen=90,
                Port=new Mooring { World=1, East=40, North=-90, Deck=6, Pose=Quaternion.identity }, Cargo=Array.Empty<Shipment>(), Strikes=Array.Empty<HullDamage.StrikeRecord>(),
                Pack=(ItemStack[])new Inventory().Store.Slots.Clone(), Homes=HomeRecord.Capture(ledger,0) };
            var store=new JourneyStore(Saves);
            if(!store.Write(data)) throw new InvalidOperationException("No solo flight for the captain. "+store.Problem);
        }

        // Level ground beside this pilot's own ship, clear of trees and hulls, and with
        // room to spare to the homes that stand already.
        HomeAnchor Plot(float heading,float apart=0)
        {
            for(int i=0;i<700;i++)
            {
                float r=17+i%35, a=i*2.399963f;
                var draft=new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius+Mathf.Sin(a)*r,
                    North=game.SurfaceAngle*OceanWorld.Radius+Mathf.Cos(a)*r, Heading=heading } };
                if(!HomeLedger.Relief(draft,HomeShape.Origin,game.Home,out float low,out float high) || low<.5f || high-low>1) continue;
                draft.Anchor.Level=high+.2f;
                if(apart>0 && Land.Sites.Any(s=>s.Standing && s.Anchor.World==draft.Anchor.World && s.Local(draft.Anchor.East,draft.Anchor.North).magnitude<=apart)) continue;
                if(HomeLedger.Grounded(draft,HomeShape.Origin,game.Home) && game.Home.Blocked(draft,HomeShape.Origin,HomeKind.Deck)==HomeRefusal.None &&
                    game.Home.Blocked(draft,HomeShape.Key(HomeShape.First+1,HomeShape.First,HomeShape.Ground,HomeShape.Floor),HomeKind.Deck)==HomeRefusal.None) return draft.Anchor;
            }
            throw new InvalidOperationException("No plot beside the ship");
        }

        void StandBy(HomeAnchor anchor,Vector3 local)
        {
            game.Home.Locate(new HomeSite { Anchor=anchor },out var at,out var turn);
            Place(at+turn*local);
        }

        IEnumerator ServerArrays()
        {
            var world=crew.Get<CrewHomes>().ServerYard;
            HomeSite Yard(int peer)
            {
                var at=Heliopause.Place.Of(Find(peer).Frame);
                return new HomeSite { Anchor=new HomeAnchor { World=at.World,East=at.East,North=at.North,Heading=37 } };
            }
            var site=Yard(1);
            var array=new HomeFitting { Kind=HomeKind.SolarArray,Mount=HomeMount.Ground };
            bool Transfer(bool pack) => world.TransferArray(1,site,array,pack);
            Verify(!Transfer(true),"closed ramp refuses the pallet");
            yield return Sync("open-ramp");
            yield return Sync("blocked");
            Verify(Find(1).Frame.RampProgress==1 && !Transfer(true),"blocked ramp refuses the pallet");
            yield return Sync("refused");
            yield return Wait("server packs one array",()=>Transfer(true));
            Verify(!Transfer(true) && !Transfer(false),"one transfer per ramp report");
            yield return Sync("packed");
            yield return Sync("second");
            yield return Wait("second captain on listener",()=>Find(2)?.Frame.RampProgress==1);
            var crane=crew.Get<CrewCrane>();
            Verify(!world.TransferArray(2,Yard(2),array,false) && crane.ArrayOn(2).Where==SolarPallet.Place.None &&
                crane.ArrayOn(1).Where==SolarPallet.Place.Ramp && ShipCargo.ArrayLift.Dry==900,"one 900 kg pallet on the first Dray");
            yield return Sync("second-checked");
            yield return Wait("second captain left",()=>Find(2)==null);
            crew.CutGuest();
            yield return Wait("loaded captain absent",()=>crew.Absent(1));
            Verify(!Transfer(false),"absent captain cannot deploy");
            yield return Wait("loaded captain back",()=>!crew.Absent(1) && crane.ArrayOn(1).Where==SolarPallet.Place.Ramp);
            array.Set(Vector3.right*(HomeLedger.Hose+5),0);
            Verify(!Transfer(false),"array beyond ship reach stays aboard");
            array.Set(Vector3.right*10,0);
            yield return Wait("server takes the released array",()=>Transfer(false));
            Verify(!Transfer(false) && crane.ArrayOn(1).Where==SolarPallet.Place.None,"empty ramp refuses a second deployment");
        }

        IEnumerator ServerShelter(CrewCells cells,int id,int revision)
        {
            cells.Request(new CellRequest { Action=CellAction.Take,Id=id,Revision=revision });
            yield return Wait("guest carries spare to shelter",()=>cells.Ledger.Held(1)?.Id==id);
            var plot=Plot(37);
            StandBy(plot,new Vector3(0,0,4));
            yield return new WaitForSecondsRealtime(.5f);
            game.Home.Submit(new HomeEdit { Action=HomeAction.Bundle,Kind=HomeKind.FieldFloor,Key=HomeShape.Origin,Anchor=plot,Amount=2 });
            yield return Wait("server accepted shelter",()=>Land.Sites.Count==1 && Land.Sites[0].Parts.Count==6);
            var site=Land.Sites[0];
            var door=site.Parts.Values.Single(p=>p.Kind==HomeKind.FieldDoor);
            int slot=site.Slot(HomeShape.Socket(door.State));
            Verify(game.Home.Seat(slot,out _,out _),"shelter door has a socket");
            StandBy(plot,Vector3.zero);
            yield return new WaitForSecondsRealtime(.5f);
            cells.Request(new CellRequest { Action=CellAction.Fit,Id=id,Revision=revision+1,Place=CellPlace.Home,Ship=-1,Slot=slot });
            yield return Wait("server fitted spare into shelter door",()=>cells.Ledger.At(CellPlace.Home,-1,slot)?.Id==id);
            double fitted=cells.Ledger.Find(id).Charge;
            yield return Wait("shelter draws power for air and lights",()=>site.Power.Now.Air>0 && site.Power.Now.Lights>0 && site.Power.Now.Draining>0);
            yield return new WaitForSecondsRealtime(.6f);
            cells.Request(new CellRequest { Action=CellAction.Take,Id=id,Revision=revision+2 });
            yield return Wait("server returned spare from shelter door",()=>cells.Ledger.Held(1)?.Id==id && cells.Ledger.Find(id).Revision==revision+3);
            Verify(cells.Ledger.Find(id).Charge<fitted,"returned cell has spent charge on the shelter");
            cells.Request(new CellRequest { Action=CellAction.Fit,Id=id,Revision=revision+3,Place=CellPlace.Home,Ship=-1,Slot=slot });
            yield return Wait("guest left spare in shelter",()=>cells.Ledger.At(CellPlace.Home,-1,slot)?.Id==id);
            yield return Sync("shelter-powered");
            yield return Wait("server printer draws from the bank",()=>site.Has(HomeKind.Printer) && site.Power.Now.Heat>0);
            ushort printer=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Printer).Id;
            yield return Wait("one finished field suit in the guest's view of the tray",()=>
                Benches.State(site,printer).Finished && site.Lockers[printer].Holds(Tool.FieldSuit)==1);

            void SetDoor(byte flag) => game.Home.Submit(new HomeEdit { Action=HomeAction.SetState,Site=site.Id,
                Revision=site.Revision,Key=door.Key,Amount=flag,State=flag });
            bool Open() => site.Parts[door.Key].Is(HomePart.Open);
            var threshold=HomeShape.Centre(door.Key);
            var outside=threshold.normalized*4;
            StandBy(plot,outside);
            yield return new WaitForSecondsRealtime(.5f);
            SetDoor(HomePart.Open);
            yield return Wait("guest opened shelter door",Open);
            yield return new WaitForSecondsRealtime(2.5f);
            Verify(Open() && !site.Parts[door.Key].Is(HomePart.AutoClose),"unattended door stays open by default");
            StandBy(plot,threshold);
            yield return new WaitForSecondsRealtime(.5f);
            SetDoor(HomePart.AutoClose);
            yield return Wait("guest enabled close behind",()=>site.Parts[door.Key].Is(HomePart.AutoClose));
            yield return new WaitForSecondsRealtime(2.5f);
            Verify(Open(),"guest in the doorway holds it open");
            StandBy(plot,outside);
            yield return Wait("server closes behind guest",()=>!Open());
            Verify(site.Parts[door.Key].Is(HomePart.AutoClose),"door keeps the guest's setting");
        }

        void DrawBuilder()
        {
            var pack=game.Pack;
            if(pack.Function!=Tool.Builder)
            {
                pack.Stow();
                int slot=pack.GripIndex;
                if(slot<0) slot=Array.FindIndex(pack.Store.Slots,s=>s.Item==Tool.Builder);
                else
                {
                    pack.Store.Slots[slot].Mode=GripMode.Build;
                    pack.Store.Revision++;
                }
                pack.Use(game,slot);
            }
            Verify(pack.Function==Tool.Builder,"the pilot holds the builder");
        }

        IEnumerator SharedCompost(HomeSite site)
        {
            if(!IsHost) game.Home.Submit(new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Compost,
                Site=site.Id, Revision=site.Revision, Spot=new HomeFitting { Kind=HomeKind.Compost, Mount=HomeMount.Floor } });
            yield return Wait("both see the compost bin",()=>site.Has(HomeKind.Compost));
            ushort id=site.Lockers.Keys.Single();
            var bin=site.Lockers[id];
            if(IsHost) bin.Put(Tool.Dung,16,0);
            yield return Wait("the host adds dung",()=>bin.Holds(Tool.Dung)==16);
            int slot=-1;
            if(!IsHost)
            {
                var pack=game.Pack;
                slot=pack.Store.Free(Tool.Cuttings);
                pack.Store.Put(Tool.Cuttings,16,slot);
                pack.Unlock(game,site,id);
                pack.Remote=crew.Get<CrewHomes>().Swap;
                Verify(pack.BeginDrag(slot) && pack.Drop(Inventory.SlotCount+1),"guest adds dry sedge");
            }
            yield return Wait("both see equal weights",()=>bin.Holds(Tool.Cuttings)==16);
            if(IsHost) HomeCompost.Step(site,true,true);
            yield return Wait("both see steam",()=>site.Fittings[id].State>0);
            yield return Sync("compost-working");
            if(IsHost) for(int i=0;i<6;i++) HomeCompost.Step(site,true,true);
            yield return Wait("both see one yield",()=>site.Fittings[id].State==0 && bin.Holds(Tool.Compost)==16 && bin.Used==1);
            if(!IsHost)
            {
                var pack=game.Pack;
                int ready=Array.FindIndex(bin.Slots,s=>s.Item==Tool.Compost);
                Verify(pack.BeginDrag(Inventory.SlotCount+ready) && pack.Drop(slot),"guest claims compost");
                yield return Wait("one stack reaches the guest",()=>pack.Store.Holds(Tool.Compost)==16);
                pack.Close(game);
                DrawBuilder();
                pack.Store.Draw(slot,16);
            }
            yield return Wait("nothing left to claim",()=>bin.Empty);
            yield return Sync("compost-empty");
            if(!IsHost) game.Home.Submit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id,
                Revision=site.Revision, Fitting=id, Found=HomeKind.Compost });
            yield return Wait("empty bin packs up",()=>!site.Has(HomeKind.Compost) && Land.Stock(guest)==HomeLedger.Issued-55);
        }

        // Each pilot starts a home beside their own ship. The host decides, and
        // both see the same walls, stock, names and lockers.
        IEnumerator SharedHome()
        {
            var home=game.transform.position;
            yield return Wait("both ships bring building stock",()=>Land.Stock(host)==HomeLedger.Issued && Land.Stock(guest)==HomeLedger.Issued);
            yield return Wait("the captain's own home stands in the shared world",()=>Land.Sites.Count==1 && Land.Sites[0] is { Name:"Far Camp" } old && old.Parts.Count==6 && old.Anchor.World==2 && old.Owner==host);
            var plot=Plot(IsHost?20:55);
            StandBy(plot,new Vector3(0,.35f,-3.4f));
            yield return Wait("both pilots stand outside",()=>Find(host).Frame.Outside && Find(guest).Frame.Outside);
            yield return new WaitForSeconds(.4f);
            yield return Sync("home-outside");
            HomeEdit Deck() => new() { Action=HomeAction.Place, Kind=HomeKind.Deck, Key=HomeShape.Origin, Anchor=plot };
            if(!IsHost)
            {
                var pack=game.Pack;
                int toolSlot=pack.GripIndex;
                if(toolSlot<0) toolSlot=Array.FindIndex(pack.Store.Slots,s=>s.Item==Tool.Builder);
                var original=pack.Store.Slots[toolSlot];
                pack.Stow();
                pack.Store.Slots[toolSlot]=ItemStack.Of(Tool.Grip);
                pack.Store.Slots[toolSlot].Mode=GripMode.Scan;
                pack.Store.Revision++;
                pack.Use(game,toolSlot);
                HomeLedger.Shift(pack.Store,null,HomeCost.Frames(1));
                var orders=crew.Get<CrewHomes>();
                Verify(pack.Function==Tool.Detector && game.Home.Submit(Deck())==HomeRefusal.None && orders.Building!=0,"the deck request arrives in Scan");
                yield return Wait("the late deck has a receipt",()=>!orders.Busy);
                Verify(game.Build.Last==HomeRefusal.Changed && Land.Sites.Count==1 && Land.Stock(guest)==HomeLedger.Issued &&
                    HomeLedger.Bars(pack.Store,null).Steel==HomeCost.Frames(1).Steel,"Scan leaves the plot, stock and steel untouched");
                DrawBuilder();
                game.Home.Submit(Deck());
                yield return Wait("the guest has the deck receipt",()=>!orders.Busy);
                pack.Stow();
                pack.Store.Slots[toolSlot]=original;
                pack.Store.Revision++;
                DrawBuilder();
            }
            yield return Wait("the guest's deck stands on both machines",()=>Land.Sites.Count==2 && Land.Sites.Any(s=>s.Parts.Count==1 && s.Owner==guest) &&
                Land.Stock(guest)==HomeLedger.Issued-55 && Land.Stock(host)==HomeLedger.Issued);
            yield return Sync("home-first");
            if(IsHost) Verify(game.Home.Submit(new HomeEdit { Action=HomeAction.Bundle, Kind=HomeKind.FieldFloor, Key=HomeShape.Origin, Anchor=plot, Amount=2 })==HomeRefusal.None,"the captain unfolds a shelter");
            yield return Wait("both see the captain's shelter closed",()=>Land.Sites.Count==3 && Land.Sites.Count(s=>s.Parts.Count==6 && s.Rooms.Count==1)==2);
            yield return Sync("home-shelter");
            var mine=Land.Sites.First(s=>s.Owner==guest);
            yield return SharedCompost(mine);
            var turbine=HomeCost.Of(HomeKind.Turbine);
            var homes=crew.Get<CrewHomes>();
            var turbineAsk=new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Turbine, Site=mine.Id, Revision=mine.Revision,
                Spot=new HomeFitting { Kind=HomeKind.Turbine, Mount=HomeMount.Floor } };
            if(!IsHost)
            {
                yield return Wait("the guest has the compost bin refund",()=>!homes.Busy);
                HomeLedger.Shift(game.Pack.Store,null,new HomeCost(0,steel:12));
                Verify(game.Home.Submit(turbineAsk)==HomeRefusal.None && homes.Building!=0,"the guest asks without wire");
                yield return Wait("the guest has the turbine reply",()=>!homes.Busy);
                // Another notice can replace the text before the next frame.
                Verify(game.Build.Last==HomeRefusal.Wire,$"the turbine needs wire, got {game.Build.Last}");
                Verify(game.Home.Bars(mine).Steel==12 && Land.Stock(guest)==HomeLedger.Issued-55,"refusal leaves steel and stock alone");
            }
            yield return Sync("turbine-refused");
            if(!IsHost)
            {
                HomeLedger.Shift(game.Pack.Store,null,new HomeCost(0,wire:4));
                Verify(game.Home.Submit(turbineAsk)==HomeRefusal.None && homes.Building!=0,"the guest asks with wire");
            }
            yield return Wait("the turbine stands for both pilots",()=>!homes.Busy && mine.Has(HomeKind.Turbine) && Land.Stock(guest)==HomeLedger.Issued-55-turbine.Blocks);
            yield return Sync("turbine");
            if(!IsHost)
            {
                Verify(game.Home.Bars(mine).Kg==0,"the turbine took twelve steel and four wire");
                game.Home.Submit(new HomeEdit { Action=HomeAction.Remove, Site=mine.Id, Revision=mine.Revision,
                    Fitting=mine.Fittings.Keys.Single(), Found=HomeKind.Turbine });
            }
            yield return Wait("both see the turbine taken down",()=>!homes.Busy && !mine.Has(HomeKind.Turbine) && Land.Stock(guest)==HomeLedger.Issued-55);
            if(!IsHost)
            {
                Verify(game.Home.Bars(mine) is { Steel:12, Wire:4 },"the guest gets the turbine bars back");
                HomeLedger.Shift(game.Pack.Store,null,HomeCost.Frames(1)+new HomeCost(0,cells:12));
            }
            ushort wall=HomeShape.Key(HomeShape.First,HomeShape.First,HomeShape.Ground,HomeShape.West);
            if(!IsHost)
            {
                var ask=new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Wall, Key=wall, Site=mine.Id, Revision=mine.Revision };
                game.Home.Submit(ask);
                yield return Wait("the guest's wall comes back solid",()=>mine.Parts.ContainsKey(wall));
                int stock=Land.Stock(guest), revision=mine.Revision;
                // The same ask again, from the old picture.
                game.Home.Submit(ask);
                yield return Wait("the second ask is turned down in words",()=>game.Message==HomeLedger.Explain(HomeRefusal.Changed));
                Verify(Land.Stock(guest)==stock && mine.Revision==revision,"and changes nothing");
                game.Home.Submit(new HomeEdit { Action=HomeAction.Name, Site=mine.Id, Revision=mine.Revision, Name="Two Pilots" });
            }
            yield return Wait("wall and name on both machines",()=>mine.Parts.ContainsKey(wall) && mine.Name=="Two Pilots" && Land.Stock(guest)==HomeLedger.Issued-85);
            yield return Sync("home-wall");
            if(!IsHost)
            {
                var spot=new HomeFitting { Kind=HomeKind.Locker, Mount=HomeMount.Floor };
                game.Home.Submit(new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Locker, Site=mine.Id, Revision=mine.Revision, Spot=spot });
            }
            yield return Wait("a locker on both machines",()=>mine.Lockers.Count==1);
            ushort id=mine.Lockers.Keys.First();
            // A building crate would join the stock of the home, so a used can goes in.
            int slot=Array.FindIndex(game.Pack.Store.Slots,s=>s.Item==Tool.Foam);
            const double used=3;
            if(!IsHost)
            {
                Verify(slot>=0,"the guest has a can of foam");
                game.Pack.Store.Slots[slot].Charge=used;
                game.Pack.Unlock(game,mine,id);
                game.Pack.Remote=crew.Get<CrewHomes>().Swap;
                Verify(game.Pack.BeginDrag(slot) && game.Pack.Drop(Inventory.SlotCount+3) && game.Pack.Store.Holds(Tool.Foam)==0,"the guest hands the can over");
            }
            yield return Wait("both see it in the locker",()=>mine.Lockers[id].Slots[3] is { Item:Tool.Foam, Charge:used });
            yield return Sync("home-locker");
            if(!IsHost)
            {
                yield return new WaitForSeconds(.3f);
                Verify(game.Pack.BeginDrag(Inventory.SlotCount+3) && game.Pack.Drop(slot),"the guest reaches for it again");
                yield return Wait("and has it",()=>game.Pack.Store.Holds(Tool.Foam)==1 && game.Pack.Store.Slots[slot].Charge==used);
                game.Pack.Close(game);
            }
            yield return Wait("the locker is empty for both",()=>mine.Lockers[id].Empty);
            Verify(game.Home.Of(mine).Pieces.Count>6,"both machines draw it with its own legs and rims");
            yield return Sync("home-done");
            yield return FedHome(mine);
            yield return SharedPrinter(mine);
            yield return SharedFrames();
            if(IsHost)
            {
                JourneyRecord Disk() => new JourneyStore(Saves).Latest;
                yield return Wait("all three homes are in the captain's solo flight",()=>Disk()?.Homes.Sites.Length==3 && Disk().Homes.Sites.Any(s=>s.Name=="Two Pilots"),30);
                Verify(Disk() is { Credits:640, Integrity:88 } solo && solo.Port.World==1 && solo.Homes.Sites.All(s=>s.Epoch==5000) && crew.Get<CrewHomes>().Keeping.Contains("solo flight"),"and nothing else of it has changed");
            }
            else Verify(crew.Get<CrewHomes>().Keeping.Contains("host"),"the guest is told whose world it is");
            Place(home);
            yield return new WaitForSeconds(.3f);
        }

        // The guest draws a room in steel. Both close it at the same time after the
        // guest closes a door and window, and then all of it is taken back.
        IEnumerator SharedFrames()
        {
            int before=Land.Sites.Count, own=Land.Stock(host), theirs=Land.Stock(guest), sum=own+theirs;
            var homes=crew.Get<CrewHomes>();
            HomeSite room=null;
            ushort first=HomeShape.Origin, second=HomeShape.Key(HomeShape.First+1,HomeShape.First,HomeShape.Ground,HomeShape.Floor);
            ushort wall=HomeShape.Edge(first,3,HomeShape.Ground), door=HomeShape.Edge(first,2,HomeShape.Ground);
            HomeWish Want(ushort key,HomeKind kind,byte state=HomePart.Frame) => new(new HomePart(key,kind,state),new HomePart(key,HomeKind.None));
            HomePart There(ushort key) => room.Parts.TryGetValue(key,out var p)?p:new HomePart(key,HomeKind.None);
            if(!IsHost)
            {
                // Another heading alone often ends on the same ground again, so the search goes on past it.
                var plot=Plot(130,18);
                StandBy(plot,new Vector3(1.5f,.35f,-3.6f));
                yield return new WaitForSeconds(.5f);
                var run=new System.Collections.Generic.List<HomeWish> { Want(first,HomeKind.Deck), Want(second,HomeKind.Deck) };
                foreach(ushort cell in new[]{first,second})
                    for(int side=0;side<4;side++)
                        if(!HomeShape.Next(cell,side,out var next) || next!=first && next!=second)
                        {
                            ushort key=HomeShape.Edge(cell,side,HomeShape.Ground);
                            run.Add(Want(key,key==door?HomeKind.Door:key==wall?HomeKind.Window:HomeKind.Wall));
                        }
                foreach(ushort cell in new[]{first,second}) run.Add(Want((ushort)(cell+(1<<10)),HomeKind.Roof));
                DrawBuilder();
                HomeLedger.Shift(game.Pack.Store,null,HomeCost.Frames(run.Count));
                game.Home.Submit(new HomeEdit { Action=HomeAction.Set, Anchor=plot, Run=run.ToArray() });
            }
            yield return Wait("ten frames stand on both machines after one ask",()=>Land.Sites.Count==before+1 && (room=Land.Sites.FirstOrDefault(s=>s.Waiting(out _)==10))!=null && Land.Stock(host)+Land.Stock(guest)==sum);
            if(IsHost) StandBy(room.Anchor,new Vector3(1.5f,.35f,4.6f));
            yield return new WaitForSeconds(.5f);
            yield return Sync("frames-drawn");
            // The host sees the guest take the builder and then the kit.
            foreach(var tool in new[]{Tool.Grip,Tool.Kit,Tool.None})
            {
                if(!IsHost)
                {
                    game.Pack.Stow();
                    if(tool==Tool.Grip) DrawBuilder();
                    else if(tool!=Tool.None) game.Pack.Use(game,game.BeltTool(tool));
                }
                if(tool==Tool.Grip)
                    yield return Wait("the guest holds the multi-tool in Build mode on both machines",()=>
                        crew.Get<CrewGear>().For(guest) is { Held:Tool.Grip, CanBuild:true } &&
                        (IsHost?GameObject.Find($"Crew {guest}/Tool grip/Multi-tool/Driver")!=null:
                            game.Tools.Current==Tool.Grip && game.Tools.InHand?.Mode==HeldTools.ClawMode.Build));
                else yield return Wait($"the guest holds {tool} on both machines",()=>IsHost?crew.Get<CrewGear>().For(guest).Held==tool:game.Pack.Function==tool);
                // Long enough to be drawn in the glove of the other suit.
                yield return new WaitForSeconds(.4f);
                if(IsHost && tool!=Tool.None) Verify(GameObject.Find($"Crew {guest}/Tool grip") is { activeInHierarchy:true } grip && grip.GetComponentsInChildren<MeshRenderer>().Length>1,$"and the host sees {tool} in the glove");
                yield return Sync("frames-tool-"+tool);
            }
            if(!IsHost)
            {
                DrawBuilder();
                void Set(params HomeWish[] run) => game.Home.Submit(new HomeEdit { Action=HomeAction.Set, Site=room.Id, Revision=room.Revision, Run=run });
                // Of the steel from the turbine, the locker and the battery took their price.
                int left=HomeCost.Of(HomeKind.Turbine).Steel-HomeCost.Of(HomeKind.Locker).Steel-HomeCost.Of(HomeKind.Battery).Steel;
                var bars=game.Home.Bars(room);
                Verify(There(door).Framed && There(wall).Framed && bars.Steel==left && bars.Glass==0,$"a door and window await bars, {bars.Steel} steel of {left} and {bars.Glass} glass in the pack");
                HomeLedger.Shift(game.Pack.Store,null,new HomeCost(0,steel:HomeCost.Due(There(door)).Steel-left));
                Set(new HomeWish(new HomePart(door,HomeKind.Door),There(door)),new HomeWish(new HomePart(wall,HomeKind.Window),There(wall)));
                yield return Wait("only the door is paid for",()=>!There(door).Framed && There(wall).Framed && !homes.Busy,8);
                Verify(game.Home.Bars(room).Kg==0 && Land.Stock(host)+Land.Stock(guest)==sum-30,"only ten steel and thirty blocks went into closing it");
                HomeLedger.Shift(game.Pack.Store,null,new HomeCost(0,glass:10));
                Set(new HomeWish(new HomePart(wall,HomeKind.Window),There(wall)));
            }
            yield return Wait("both see the door and window closed",()=>There(door) is { Kind:HomeKind.Door, Framed:false } && There(wall) is { Kind:HomeKind.Window, Framed:false });
            if(!IsHost) Verify(game.Home.Bars(room).Kg==0,"the guest spent ten glass");
            yield return Sync("frames-glazed");
            // The host takes one after another, the guest four at once, from the other end.
            DrawBuilder();
            float until=Time.unscaledTime+25;
            int asks=0;
            var refusals=new System.Collections.Generic.Dictionary<HomeRefusal,int>();
            while(room.Waiting(out _)>0 && Time.unscaledTime<until)
            {
                var open=room.Parts.Values.Where(p=>p.Framed).OrderBy(p=>IsHost?p.Key:-p.Key).Take(IsHost?1:4).ToArray();
                if(open.Length>0 && !homes.Busy)
                {
                    var no=game.Home.Submit(new HomeEdit { Action=HomeAction.Set, Site=room.Id, Revision=room.Revision,
                        Run=open.Select(p=>new HomeWish(new HomePart(p.Key,p.Kind,(byte)(p.State&~HomePart.Frame)),p)).ToArray() });
                    if(IsHost && no==HomeRefusal.None) no=Land.Left;
                    if(no!=HomeRefusal.None)
                    {
                        refusals.TryGetValue(no,out int count);
                        refusals[no]=count+1;
                    }
                    asks++;
                }
                yield return new WaitForSeconds(IsHost?.15f:.05f);
            }
            yield return Wait("both have closed it together",()=>room.Waiting(out _)==0 && room.Rooms.Count==1 && room.Parts.Count==10,
                details:()=>$"waiting={room.Waiting(out _)}, rooms={room.Rooms.Count}, parts={room.Parts.Count}, asks={asks}, busy={homes.Busy}, refusals=[{string.Join(",",refusals)}], last heard={game.Build.Last}, panels=[{string.Join(",",room.Parts.Values.Select(p=>$"{p.Key}:{p.Kind}:{p.State}"))}]");
            yield return Sync("frames-closed");
            yield return new WaitForSeconds(.6f);
            int kg=room.StandingKg;
            Verify(kg==2*100+4*35+45+40 && Land.Stock(host)+Land.Stock(guest)==sum-kg+70,$"every panel was paid for once, {kg} kg, wall {There(wall).Kind}, {asks} asks");
            string note=Path.Combine(Run,"frames-"+(IsHost?"host":"guest")), other=Path.Combine(Run,"frames-"+(IsHost?"guest":"host"));
            File.WriteAllText(note,string.Join(" ",room.Parts.Values.OrderBy(p=>p.Key).Select(p=>$"{p.Key}:{p.Kind}:{p.State&~HomePart.Open}")));
            yield return Sync("frames-noted");
            Verify(File.ReadAllText(note)==File.ReadAllText(other),"and both see the same ten parts");
            if(!IsHost)
            {
                yield return Wait("the line is free",()=>!homes.Busy);
                game.Home.Submit(new HomeEdit { Action=HomeAction.Set, Site=room.Id, Revision=room.Revision, Run=room.Parts.Values.Select(p=>new HomeWish(new HomePart(p.Key,HomeKind.None),p)).ToArray() });
            }
            yield return Wait("one ask takes all of it back",()=>Land.Sites.Count==before && Land.Stock(host)+Land.Stock(guest)==sum);
            if(!IsHost) Verify(game.Home.Bars(room) is { Steel:60, Glass:10 },"the guest recovered the frames, door and window bars");
            yield return Sync("frames-gone");
            // The refund went to the guest, whose home it was. Put both ships as they were.
            if(IsHost) { Land.Provision(host,own); Land.Provision(guest,theirs); }
            yield return Wait("both ships hold what they held before",()=>Land.Stock(host)==own && Land.Stock(guest)==theirs);
        }

        // The guest's ship feeds a home whose bus the host runs, then takes some
        // of it back. Each side counts what passes its own end of the cable.
        IEnumerator FedHome(HomeSite site)
        {
            if(!IsHost)
            {
                DrawBuilder();
                game.Home.Submit(new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Battery, Site=site.Id, Revision=site.Revision,
                    Spot=new HomeFitting { Kind=HomeKind.Battery, Mount=HomeMount.Floor, X=18, Z=-18 } });
                yield return Wait("the guest's battery stands",()=>site.Has(HomeKind.Battery));
                var port=game.Home.Into(site,game.Hull.Port.Contact);
                bool set=false;
                string why="";
                for(int i=0;i<200 && !set;i++)
                {
                    // Round the middle of the way, wider with every try.
                    var p=new Vector3(port.x,0,port.z)*.45f+Quaternion.Euler(0,i*137.5f,0)*Vector3.right*(.55f*Mathf.Sqrt(i));
                    site.Plan(p,out double e,out double n);
                    if(!game.Home.Ground(OceanWorld.World,e,n,out float y)) continue;
                    var spot=new HomeFitting { Kind=HomeKind.PowerPost, Mount=HomeMount.Ground };
                    spot.Set(new Vector3(p.x,y-site.Anchor.Level,p.z),0);
                    StandBy(site.Anchor,spot.Position+new Vector3(0,.1f,1.4f));
                    var no=Land.TestFit(site,spot,guest,game.Home);
                    if(no!=HomeRefusal.None) { if(i<12) why+=no+" "; continue; }
                    yield return new WaitForSeconds(.4f);
                    game.Home.Submit(new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.PowerPost, Site=site.Id, Revision=site.Revision, Spot=spot });
                    yield return new WaitForSeconds(1.7f);
                    set=site.Has(HomeKind.PowerPost);
                }
                Verify(set,FormattableString.Invariant($"the guest sets up a post, port at {port:F1}, {why}"));
            }
            yield return Wait("a post and a battery on both machines",()=>site.Has(HomeKind.PowerPost) && site.Has(HomeKind.Battery),60);
            yield return Sync("power-post");
            if(!IsHost) game.Home.Ask(site,CableAsk.Take);
            yield return Wait("both see the plug in the guest's hands",()=>site.Cable.Carrier==guest && (IsHost || game.Home.Carried==site));
            if(!IsHost)
            {
                // On the ground in front of the socket of whatever ship this is.
                var socket=game.Hull.Port;
                Place(socket.Contact+socket.Facing*Vector3.forward*1.28f+Vector3.down*1.43f);
                yield return new WaitForSeconds(.5f);
                game.Home.Ask(site,CableAsk.Connect,guest,HomeLever.FromShip);
            }
            yield return Wait("the plug sits in the guest's ship",()=>site.Cable.Ship==guest && site.Cable.Lever==HomeLever.FromShip);
            yield return Sync("power-plugged");
            double before=site.Power.Received;
            // The bus shows this tick's draw. The host can still be charging from
            // energy in the cable when its next battery reading reaches the guest.
            if(!IsHost)
            {
                var link=crew.Get<CrewHomes>().Of(site);
                yield return Wait("the guest's bus shows the transfer",()=>link.Given>.12 && game.Power.Draw>40,40);
            }
            yield return Wait("the guest's ship fills the home",()=>site.Power.Batteries.Count==1 && site.Power.Batteries[0].Charge>.12,40);
            yield return Sync("power-fed");
            string note=Path.Combine(Run,"cable-given");
            if(!IsHost)
            {
                StandBy(site.Anchor,site.Fittings.Values.First(f=>f.Kind==HomeKind.PowerPost).Position+new Vector3(0,.1f,1.4f));
                yield return new WaitForSeconds(.5f);
                game.Home.Ask(site,CableAsk.Lever,0,HomeLever.Off);
            }
            yield return Wait("the lever is off on both machines",()=>site.Cable.Lever==HomeLever.Off);
            yield return new WaitForSeconds(1.5f);
            if(!IsHost) File.WriteAllText(note,crew.Get<CrewHomes>().Of(site).Given.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
            yield return Sync("power-off");
            if(IsHost)
            {
                double paid=double.Parse(File.ReadAllText(note),System.Globalization.CultureInfo.InvariantCulture), got=site.Power.Received-before;
                Verify(got<=paid+1e-9 && got>paid*.8,FormattableString.Invariant($"{paid:F4} kWh left the guest's ship and {got:F4} arrived"));
                site.Power.Set(site.Power.Batteries[0].Id,true,9);
            }
            double pack=game.Power.Charge;
            if(!IsHost) { game.Power.Give(30); pack=game.Power.Charge; game.Home.Ask(site,CableAsk.Lever,0,HomeLever.ToShip); }
            yield return Wait("the home feeds the guest's ship",()=>site.Cable.Lever==HomeLever.ToShip && (IsHost?site.Power.Batteries[0].Charge<8.9:crew.Get<CrewHomes>().Of(site).Taken>.05),40);
            Verify(crew.Get<CrewHomes>().Of(site).Taken<=crew.Get<CrewHomes>().Of(site).Sent+1e-9,"which takes no more than was sent");
            yield return Sync("power-back");
            if(!IsHost) { yield return new WaitForSeconds(.3f); game.Home.Ask(site,CableAsk.Stow); }
            yield return Wait("the cable is back on its reel for both",()=>site.Cable.Free);
            yield return Sync("power-done");
        }

        // The guest builds a large printer, pays for a suit out of its own pack and takes it. The host does the work.
        IEnumerator SharedPrinter(HomeSite site)
        {
            int stock=Land.Stock(guest);
            var homes=crew.Get<CrewHomes>();
            var suit=Print.Table[Print.Row(Tool.FieldSuit)-1];
            var machine=HomeCost.Of(HomeKind.Printer);
            if(!IsHost)
            {
                StandBy(site.Anchor,new Vector3(0,.35f,-3.4f));
                yield return new WaitForSeconds(.5f);
                DrawBuilder();
                HomeLedger.Shift(game.Pack.Store,null,machine-new HomeCost(machine.Blocks));
                var spot=new HomeFitting { Kind=HomeKind.Printer, Mount=HomeMount.Floor };
                spot.Set(new Vector3(0,0,.95f),180);
                game.Home.Submit(new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Printer, Site=site.Id, Revision=site.Revision, Spot=spot });
            }
            yield return Wait("the guest's large printer stands for both",()=>site.Has(HomeKind.Printer));
            ushort id=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Printer).Id;
            yield return Sync("printer-stands");
            if(IsHost) site.Power.Set(site.Power.Batteries[0].Id,true,9);
            else
            {
                yield return Wait("the line is free for a print",()=>!homes.Busy);
                int bars=game.Home.Bars(site).Kg;
                HomeLedger.Shift(game.Pack.Store,null,suit.Price);
                var ask=new HomeEdit { Action=HomeAction.Print, Site=site.Id, Revision=site.Revision, Fitting=id, State=(byte)Print.Row(Tool.FieldSuit) };
                game.Home.Submit(ask);
                yield return Wait("the guest has paid for a field suit",()=>!homes.Busy);
                Verify(game.Home.Bars(site).Kg==bars,"with fourteen bars out of its own pack");
                HomeLedger.Shift(game.Pack.Store,null,suit.Price);
                game.Home.Submit(ask);
                yield return Wait("a second ask is turned down",()=>!homes.Busy);
                Verify(game.Home.Bars(site).Kg==bars+suit.Price.Kg,"and costs nothing");
                HomeLedger.Shift(game.Pack.Store,null,default(HomeCost)-suit.Price);
            }
            yield return Wait("both see it at work",()=>Benches.State(site,id) is { Running:true, Done:>.05f and <1 });
            yield return Wait("both see it ready",()=>Benches.State(site,id).Finished && site.Lockers[id].Holds(Tool.FieldSuit)==1,90);
            yield return Sync("printer-ready");
            int suits=game.Pack.Store.Holds(Tool.FieldSuit);
            if(!IsHost)
            {
                yield return Wait("the line is free to take it",()=>!homes.Busy);
                game.Goods.Use(site,id);
                yield return Wait("the guest has the suit in its pack",()=>game.Pack.Store.Holds(Tool.FieldSuit)==suits+1);
            }
            yield return Wait("the printer is free for both",()=>site.Lockers[id].Empty && Benches.State(site,id).Recipe==0);
            Verify(game.Pack.Store.Holds(Tool.FieldSuit)==suits+(IsHost?0:1),"one suit, in one pack");
            yield return Sync("printer-taken");
            if(!IsHost)
            {
                yield return Wait("the line is free to pack up",()=>!homes.Busy);
                DrawBuilder();
                game.Home.Submit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Fitting=id, Found=HomeKind.Printer });
            }
            yield return Wait("the printer is taken down again",()=>!site.Has(HomeKind.Printer) && Land.Stock(guest)==stock);
            if(!IsHost)
            {
                yield return Wait("its bars are back in the pack",()=>!homes.Busy);
                HomeLedger.Shift(game.Pack.Store,null,new HomeCost(machine.Blocks)-machine);
                while(game.Pack.Store.Holds(Tool.FieldSuit)>suits) game.Pack.Store.Take(Tool.FieldSuit);
            }
            yield return Sync("printer-gone");
        }

        // Somebody who comes back gets every home whole.
        IEnumerator ReplayedHomes()
        {
            yield return Wait("homes replayed on rejoin",()=>Land.Sites.Count==3 && Land.Stock(guest) is >0 and <HomeLedger.Issued-200 && Land.Sites.Any(s=>s.Name=="Two Pilots" && s.Owner==host && s.Parts.Count==2 && s.Lockers.Count==1 && s.Has(HomeKind.PowerPost) && s.Power.Batteries.Count==1) &&
                Land.Sites.Any(s=>s.Parts.Count==6 && s.Rooms.Count==1));
            yield return Sync("homes-replayed");
        }
    }
}
