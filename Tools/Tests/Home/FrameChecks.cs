using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // Frames: what happens when closing them is cut short, when two people work
    // on one house, and what a look means. Failures come first.
    public static partial class HomeChecks
    {
        static void Frames() => All(PaidPad,RunsOut,PackBuilding,Bars,Fittings,FurnacePlacement,Halfway,Meanwhile,BuiltOn,OpenSteel,RoomRuns,RoomRetry,Redrawn,Openings,Asks,Looks,Meant,Mixed,Large,Before0060);

        const byte Steel=HomePart.Frame;
        static HomeRefusal Lay(HomeLedger ledger,IHomeWorld world,HomeSite site,IEnumerable<HomeWish> run,int peer=0) =>
            ledger.Commit(new HomeEdit { Action=HomeAction.Set, Peer=peer, Site=site?.Id??0, Revision=site?.Revision??0, Anchor=Anchor(), Run=run.ToArray() },world,out _);
        static HomePart There(HomeSite site,ushort key) => site.Parts.TryGetValue(key,out var p)?p:new HomePart(key,HomeKind.None);
        static HomeWish Close(HomeSite site,ushort key) { var p=site.Parts[key]; return new HomeWish(new HomePart(key,p.Kind,(byte)(p.State&~Steel)),p); }
        static HomeWish Clear(HomeSite site,ushort key) => new(new HomePart(key,HomeKind.None),site.Parts[key]);
        static HomeWish Want(ushort key,HomeKind kind,byte state=Steel) => new(new HomePart(key,kind,state),default);

        // A drawn room: decks, walls and roofs of w by d cells as steel, doors and windows where asked.
        static HomeWish[] Drawn(int w,int d,int windows=0,bool door=false)
        {
            var run=new List<HomeWish>();
            foreach(var p in Box(w,d).Values)
            {
                var kind=p.Kind;
                if(kind==HomeKind.Wall && door) { kind=HomeKind.Door; door=false; }
                else if(kind==HomeKind.Wall && windows>0) { kind=HomeKind.Window; windows--; }
                run.Add(Want(p.Key,kind));
            }
            return run.ToArray();
        }
        static HomeLedger Room(Hill hill,out HomeSite site,int w,int d,int stock,int windows=3,bool door=true)
        {
            var ledger=new HomeLedger();
            ledger.Provision(0,stock);
            Quiet(Lay(ledger,hill,null,Drawn(w,d,windows,door))==HomeRefusal.None && ledger.Left==HomeRefusal.None && ledger.Sites.Count==1,$"a room of {w} by {d} in one run, {ledger.Left}");
            site=ledger.Sites[0];
            return ledger;
        }
        static IEnumerable<ushort> Open(HomeSite site) => site.Parts.Values.Where(p=>p.Framed).Select(p=>p.Key).OrderBy(k=>HomeShape.Storey(k)*3+HomeShape.Slot(k)).ToArray();

        // Clear routes on level ground. The ledger still chooses when to pay or queue.
        sealed class BuilderYard : IHomeWorld
        {
            public bool Ground(int world,double east,double north,out float height) { height=20; return true; }
            public HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind) => HomeRefusal.None;
            internal bool Near=true, Room=true;
            internal HomeRefusal Bay;
            internal ushort? Walled;
            public bool Reaches(int peer,HomeSite site,Vector3 local) => Near;
            public bool ShipNear(int peer,int world,double east,double north) => true;
            public bool MayBuild(int peer,int owner) => peer==owner;
            internal Vector3? Ship;
            public HomeRefusal Standing(HomeSite site,in HomeFitting spot) =>
                Ship is Vector3 at && (spot.Position-at).sqrMagnitude<.01f?HomeRefusal.Ship:HomeRefusal.None;
            public bool Celled(int slot) => false;
            public HomeRefusal AtPort(int peer,int ship,HomeSite site) => HomeRefusal.Reach;
            public bool Trodden(HomeSite site,in HomeFitting spot) => false;
            public bool Present(int peer,HomeSite site) => true;
            public bool CanReserve(HomeSite site) => Room;
            public HomeRefusal CheckBay(HomeSite site,in HomeFitting charger) => Bay;
            public HomeRefusal Worker(HomeSite site,ushort key,RobotUnit recall,out RobotCrew crew,out int i,out Vector2[] way)
            {
                crew=site.Crews.Values.FirstOrDefault(c=>c.Pad==0 && c.Units.Any(u=>!u.Out));
                i=crew==null?-1:Array.FindIndex(crew.Units,u=>!u.Out);
                way=new[]{new Vector2(i==0?-3:3,-4)};
                return i<0?HomeRefusal.Busy:key==Walled?HomeRefusal.Lane:HomeRefusal.None;
            }
        }

        public static void PaidPad()
        {
            var world=new BuilderYard();
            var ledger=Room(new Hill(),out var site,1,1,1200,0);
            var bay=new HomeFitting { Id=1, Kind=HomeKind.Charger, Mount=HomeMount.Ground };
            var bed=new HomeFitting { Id=2, Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            bay.Set(new Vector3(0,0,-7),0);
            bed.Set(new Vector3(10,0,0),0);
            site.Fittings.Add(1,bay);
            site.Fittings.Add(2,bed);
            var crew=site.Crews[1]=new RobotCrew(1);
            var pad=site.Pads[2]=new PadWork { Laid=1, Sided=true };
            Check(!RobotCode.CanPair(site,out _,out _),"a partial pad cannot share its builders");
            pad.Laid=pad.Mask;
            crew.Pad=2;
            Check(!RobotCode.CanPair(site,out _,out _),"the pad must release its crew before both robots can take frames");
            crew.Pad=0;
            ushort a=K(0,0,2,HomeShape.South), b=K(0,1,2,HomeShape.South);
            var door=site.Parts.Values.Single(p=>p.Kind==HomeKind.Door).Key;
            HomeRefusal Send(ushort key) => ledger.Commit(new HomeEdit { Action=HomeAction.Frame, Site=site.Id, Revision=site.Revision,
                Key=key, Found=site.Parts[key].Kind, FoundState=site.Parts[key].State },world,out _);
            int stock=ledger.Stock(0);
            Quiet(Send(a)==HomeRefusal.None && Send(b)==HomeRefusal.None && Send(door)==HomeRefusal.None,"two walls and a waiting door");
            Check(Send(door)==HomeRefusal.Busy && ledger.Stock(0)==stock-100,"two walls and the queued door cost 100 kg once");
            crew.Units[0].Charge=.75f;
            var bytes=RobotCode.Write(site);
            var guest=new HomeSite { Id=site.Id };
            Quiet(HomeCode.Panels(guest,HomeCode.Panels(site)) && HomeCode.Fittings(guest,HomeCode.Fittings(site)),"guest yard");
            Check(!RobotCode.Read(guest,bytes[..^1]) && guest.Pads.Count==0 && guest.Crews.Count==0 && guest.Queued==null,
                "a truncated order leaves no partial pad, crew or reservation");
            Quiet(RobotCode.Read(guest,bytes),"the intact order still loads");
            var saved=HomeRecord.Capture(ledger,0);
            var restored=new HomeLedger();
            HomeRecord.Restore(saved,restored,0,world);
            foreach(var yard in new[]{guest,restored.Sites.Single()})
            {
                var pair=yard.Crews[1];
                Quiet(pair!=crew && yard.WorkingOn(a)==pair.Units[0] && yard.WorkingOn(b)==pair.Units[1] &&
                    yard.Queued?.Key==door && yard.WorkingOn(door)==null && yard.Pads[2].Full && RobotCode.Write(yard).SequenceEqual(bytes),
                    "the completed pad, both wall assignments and the waiting door stay together");
            }
            Check(restored.Stock(0)==stock-100 && restored.Sites.Single().Crews[1].Units[0].Charge==.75f,
                "Continue preserves the charge and the paid orders beside all sixteen plates");
            // The same order called back and given again by somebody with a pack. It was paid in blocks before there were bars.
            var pack=new ItemStore(ItemStore.Pack);
            HomeRefusal Ours(byte recall) => ledger.Commit(new HomeEdit { Action=HomeAction.Frame, Site=site.Id, Revision=site.Revision,
                Key=door, Found=HomeKind.Door, FoundState=site.Parts[door].State, State=recall },world,out _,pack);
            Check(Ours(1)==HomeRefusal.None && ledger.Stock(0)==stock-70 && pack.Holds(Inventory.Tool.Steel)==10,"a recalled door gives 30 blocks and ten steel");
            Check(Ours(0)==HomeRefusal.None && site.Queued?.Key==door && ledger.Stock(0)==stock-100 && pack.Empty,"and takes them again when it is ordered");
            Quiet(Ours(1)==HomeRefusal.None,"back once more");
            pack.Clear();
            Check(Ours(0)==HomeRefusal.Steel && site.Queued==null && ledger.Stock(0)==stock-70,"without steel no robot is sent for a door");
        }

        static void RunsOut()
        {
            var hill=new Hill();
            var ledger=Room(hill,out var site,3,3,1170);
            Check(site.Parts.Count==30 && ledger.Stock(0)==1020 && site.StandingKg==150 && site.Rooms.Count==0,"thirty frames of a room of 3 x 3 weigh 150 kg and hold no air");
            Check(site.Waiting(out int due)==30 && due==1195,"and the card can say that 1,195 kg are missing");
            int closed=0;
            HomeRefusal no=HomeRefusal.None;
            foreach(ushort key in Open(site)) { no=Lay(ledger,hill,site,new[]{Close(site,key)}); if(no!=HomeRefusal.None) break; closed++; }
            Check(no==HomeRefusal.Stock && closed is >20 and <30 && ledger.Stock(0)>=0 && ledger.Stock(0)+site.StandingKg==1170,$"the stock runs out after {closed} panels, the rest waits and every kilogram is there");
            int waiting=site.Waiting(out due);
            Check(waiting==30-closed && due==175+ledger.Stock(0),"what is missing is exactly 175 kg");
            // Four at a time, as a guest asks for them, in the same corner.
            int stock=ledger.Stock(0), stands=site.StandingKg;
            ledger.Provision(0,40);
            Quiet(Lay(ledger,hill,site,Open(site).Take(4).Select(k=>Close(site,k)))==HomeRefusal.None && ledger.Faces==1 && ledger.Left==HomeRefusal.Stock && ledger.Stock(0)<35,"a run stops where the stock does and says so");
            ledger.Provision(0,ledger.Stock(0)+stock-40+175);
            foreach(ushort key in Open(site)) Quiet(Lay(ledger,hill,site,new[]{Close(site,key)})==HomeRefusal.None,"the rest closes");
            Check(site.StandingKg==1345 && ledger.Stock(0)==0 && site.Rooms.Count==1 && site.Rooms[0].Cells.Count==9,"with 175 kg more the last panel closes nine cells, for 1,345 kg in all");
            // The stock of the home and that of the ship in one run.
            ledger=Room(hill,out site,2,1,100,0,false);
            ledger.Commit(new HomeEdit { Action=HomeAction.Haul, Site=site.Id, Amount=33 },hill,out _);
            ledger.Provision(0,60);
            Quiet(Lay(ledger,hill,site,Open(site).Select(k=>Close(site,k)))==HomeRefusal.None,"closing from both");
            Check(site.Stock==0 && ledger.Faces==1 && ledger.Stock(0)==60+33-55,"closing takes from the home first and then from the ship");
            // The beam that the rest was to lean on is not paid for.
            ledger=Started(hill,out site);
            Do(ledger,hill,site,HomeKind.Wall,K(0,0,2,HomeShape.West));
            Do(ledger,hill,site,HomeKind.Roof,K(0,0,3));
            ledger.Provision(0,0);
            hill.Near=false;
            site.Stock=2;
            string before=Text(site);
            var instead=Lay(ledger,hill,site,new[]{Clear(site,K(0,0,2,HomeShape.West)),Want(K(0,0,2,HomeShape.South),HomeKind.Window,0)});
            Check(site.Bearing.Count==site.Parts.Count && site.Parts.ContainsKey(K(0,0,3)) && (instead==HomeRefusal.None || Text(site)==before),"a wall is changed for one beside it, and whether it can be paid or not the roof stands");
        }

        static void PackBuilding()
        {
            const Inventory.Tool kit=Inventory.Tool.Kit;
            var hill=new Hill();
            var ledger=new HomeLedger();
            ledger.Provision(0,24);
            var pack=new ItemStore(ItemStore.Pack);
            pack.Add(kit);
            pack.Put(Inventory.Tool.Steel,5,-1);
            int untouched=pack.Revision;
            var deck=new HomeEdit { Key=HomeShape.Origin, Kind=HomeKind.Deck, Anchor=Anchor() };
            Check(ledger.Commit(deck,hill,out _,pack)==HomeRefusal.Stock && ledger.Sites.Count==0 && ledger.Stock(0)==24 &&
                pack.Revision==untouched,"one kilogram short leaves both ship and crate alone");
            hill.Far=deck.Key;
            deck.State=Steel;
            Check(ledger.Commit(deck,hill,out _,pack)==HomeRefusal.Reach && pack.Revision==untouched,"an unreachable frame opens no crate");
            hill.Far=0;
            hill.Near=false;
            Check(ledger.Commit(deck,hill,out var site,pack)==HomeRefusal.None && pack.Holds(kit)==1 && pack.Holds(Inventory.Tool.Steel)==0 && site.Stock==0 && site.StandingKg==5 &&
                ledger.Stock(0)==24,"a frame beyond the hose takes five steel and leaves the crate alone");
            pack.Add(kit);
            untouched=pack.Revision;
            var close=new HomeEdit { Action=HomeAction.Set, Site=site.Id, Revision=site.Revision, Run=new[]{Close(site,deck.Key)} };
            var guest=close;
            guest.Peer=1;
            hill.Friends=false;
            Check(ledger.Commit(guest,hill,out _)==HomeRefusal.Owner,"a stranger cannot close the frame");
            hill.Friends=true;
            Check(ledger.Commit(guest,hill,out _)==HomeRefusal.Stock && !ledger.Fetch(site,hill) && pack.Revision==untouched &&
                site.Stock==0,"a guest request and an automatic plate pickup cannot spend the host's pack");
            var order=new HomeEdit { Action=HomeAction.Frame, Site=site.Id, Revision=site.Revision, Key=deck.Key, Found=deck.Kind, FoundState=Steel };
            hill.Lane=false;
            site.Crews[1]=new RobotCrew(1,true);
            site.Crews[1].Units[0].Charge=1;
            Check(ledger.Commit(order,hill,out _,pack)==HomeRefusal.Lane && pack.Revision==untouched && site.Stock==0,
                "a deliberate frame order sees the pack but leaves it alone if no robot can get there");
            site.Crews.Remove(1);
            hill.Lane=true;
            Check(ledger.Commit(close,hill,out _,pack)==HomeRefusal.None && site.StandingKg==60 && site.Stock==5 && pack.Empty &&
                ledger.Commit(close,hill,out _,pack)==HomeRefusal.Changed,"two crates close the deck once and leave five blocks");
            hill.Near=true;
            site.Stock=4;
            ledger.Provision(0,3);
            pack.Put(Inventory.Tool.Steel,3,-1);
            pack.Add(new ItemStack { Item=kit, Count=2, Charge=.5 });
            var locker=new HomeEdit { Site=site.Id, Kind=HomeKind.Locker, Spot=new HomeFitting { Mount=HomeMount.Floor } };
            Check(ledger.Commit(locker,hill,out _,pack)==HomeRefusal.None && site.Stock==25 && ledger.Stock(0)==0 &&
                pack.Holds(kit)==1 && pack.Spent(kit)==.25,"a locker uses 3 steel, 4 kg at home, 3 aboard and 5 from one crate, leaving the other's charge alone");
            Check(Do(ledger,hill,site,HomeKind.None,0,0,HomeAction.Remove,1,1,HomeKind.Locker)==HomeRefusal.None &&
                Do(ledger,hill,site,HomeKind.None,deck.Key,0,HomeAction.Remove,1)==HomeRefusal.None && ledger.Sites.Count==0 &&
                ledger.Stock(0)==100 && ledger.Stock(1)==0 && pack.Holds(kit)==1,"a helper returns the steel and change to the owner once");
            ledger=new HomeLedger();
            var room=new HomeEdit { Action=HomeAction.Set, Anchor=Anchor(), Run=Drawn(2,1) };
            Check(ledger.Commit(room,hill,out site,pack)==HomeRefusal.Steel && ledger.Sites.Count==0 && pack.Holds(kit)==1,"a crate cannot pay for a steel frame");
            pack.Put(Inventory.Tool.Steel,30,-1);
            Check(ledger.Commit(room,hill,out site,pack)==HomeRefusal.None && ledger.Left==HomeRefusal.Steel && ledger.Faces==6 &&
                site.StandingKg==30 && site.Stock==0 && pack.Holds(kit)==1 && pack.Holds(Inventory.Tool.Steel)==0,"thirty steel buys just the first six frames in a longer run");

            ledger=Started(hill,out site);
            ushort west=K(0,0,2,HomeShape.West);
            Do(ledger,hill,site,HomeKind.Wall,west);
            Do(ledger,hill,site,HomeKind.Roof,K(0,0,3));
            hill.Near=false;
            pack.Put(Inventory.Tool.Steel,5,-1);
            pack.Put(Inventory.Tool.Glass,10,-1);
            untouched=pack.Revision;
            string before=Text(site);
            var swap=new HomeEdit { Action=HomeAction.Set, Site=site.Id, Revision=site.Revision, Run=new[]{
                Clear(site,west),Want(K(1,0),HomeKind.Deck,0),Want(K(0,0,2,HomeShape.South),HomeKind.Window,0)} };
            Check(ledger.Commit(swap,hill,out _,pack)==HomeRefusal.Stock && Text(site)==before && site.Stock==0 &&
                pack.Revision==untouched,"an affordable extra deck rolls back with its crate if the replacement wall cannot carry the roof");
        }

        // Doors take steel and windows glass, and both come back with the same weight.
        static void Bars()
        {
            const Inventory.Tool steel=Inventory.Tool.Steel, glass=Inventory.Tool.Glass;
            var hill=new Hill();
            var ledger=Started(hill,out var site);
            ItemStore pack=new(ItemStore.Pack), ship=new(ItemStore.Ship);
            ushort south=K(0,0,2,HomeShape.South), west=K(0,0,2,HomeShape.West);
            HomeRefusal Send(params HomeWish[] run) => ledger.Commit(new HomeEdit { Action=HomeAction.Set, Site=site.Id, Revision=site.Revision, Run=run },hill,out _,pack,ship);
            int Kg() => ledger.Stock(0)+site.Stock+site.StandingKg+(int)Math.Round(pack.Kg+ship.Kg);
            pack.Put(steel,10,-1);
            int beforeFrames=Kg();
            Check(Send(Want(south,HomeKind.Wall),Want(west,HomeKind.Window))==HomeRefusal.None && pack.Empty && Kg()==beforeFrames,"two frames take ten steel");
            Check(Send(new HomeWish(new HomePart(south,HomeKind.Door,Steel),site.Parts[south]))==HomeRefusal.None && Kg()==beforeFrames,"a wall frame becomes a door frame for free");
            Check(Send(Clear(site,west))==HomeRefusal.None && pack.Holds(steel)==5 && Kg()==beforeFrames,"undoing a frame returns five steel");
            Quiet(Send(Want(west,HomeKind.Window))==HomeRefusal.None,"restore the window frame");
            Check(Send(Close(site,south))==HomeRefusal.Steel && Send(Close(site,west))==HomeRefusal.Glass && site.Waiting(out _)==2,"without bars a door names steel and a window glass");
            pack.Put(steel,4,-1);
            ship.Put(steel,6,-1);
            ship.Put(glass,10,-1);
            int all=Kg(), stock=ledger.Stock(0)+site.Stock;
            hill.Near=false;
            Check(Send(Close(site,south))==HomeRefusal.Steel && Kg()==all,"the stores of a ship that is far away do not count");
            hill.Near=true;
            Check(Send(Close(site,south),Close(site,west))==HomeRefusal.None && ledger.Stock(0)+site.Stock==stock-55 && pack.Empty && ship.Empty && Kg()==all,
                "closing both takes 55 blocks, ten steel out of pack and ship and ten glass");
            Check(Send(Clear(site,south))==HomeRefusal.None && pack.Holds(steel)==15 && ledger.Stock(0)+site.Stock==stock-25 && Kg()==all,"taking the door down gives 30 blocks and fifteen steel");
            Check(Send(Want(south,HomeKind.Door,0))==HomeRefusal.None && pack.Empty && Kg()==all,"and it can be set again with them");
            (pack.Open,ship.Open)=(0,0);
            Check(Send(Clear(site,south))==HomeRefusal.None && pack.Empty && ship.Empty && ledger.Spilled==15 && Kg()==all,"bars without room lose no weight");
            (pack.Open,ship.Open)=(uint.MaxValue,uint.MaxValue);
            Check(ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=HomeKind.Door, Key=south },hill,out _)==HomeRefusal.None && Kg()==all,
                "a guest closes a door for its weight in blocks");
            // A run that rolls back has moved no bar.
            Do(ledger,hill,site,HomeKind.Wall,west);
            Do(ledger,hill,site,HomeKind.Roof,K(0,0,3));
            pack.Put(steel,10,-1);
            int seen=pack.Revision;
            string before=Text(site);
            Check(Send(Clear(site,south),Clear(site,west),Want(K(1,0,2,HomeShape.West),HomeKind.Window,0))==HomeRefusal.Glass && Text(site)==before && pack.Revision==seen,
                "a run that ends without glass rolls back and moves no bar");
        }

        // Machines and furniture: every bar comes back, also for both robots of a pair.
        static void Fittings()
        {
            foreach(var kind in new[]{HomeKind.Lamp,HomeKind.Panel,HomeKind.AirUnit,HomeKind.Press,HomeKind.Charger,HomeKind.Locker,HomeKind.Closet,HomeKind.Bunk,HomeKind.Table,HomeKind.Chair,HomeKind.Shelf})
                Quiet(HomeCost.Of(kind) is var cost && cost.Kg==HomeShape.Kg(kind) && cost.Blocks>=0 && cost.Kg>cost.Blocks,$"{kind} takes bars and keeps its weight");
            foreach(var kind in new[]{HomeKind.Furnace,HomeKind.PowerPost})
                Quiet(HomeCost.Of(kind).Blocks==HomeShape.Kg(kind),$"{kind} is blocks alone, or nobody gets a first bar");
            var hill=new Hill();
            var ledger=Started(hill,out var site);
            ItemStore pack=new(ItemStore.Pack), ship=new(ItemStore.Ship);
            HomeRefusal Send(HomeEdit edit) { (edit.Site,edit.Revision)=(site.Id,site.Revision); return ledger.Commit(edit,new BuilderYard(),out _,pack,ship); }
            int Kg() => ledger.Stock(0)+site.Stock+site.StandingKg+(int)Math.Round(pack.Kg+ship.Kg);
            int Blocks() => ledger.Stock(0)+site.Stock;
            var spot=new HomeFitting { Kind=HomeKind.Charger, Mount=HomeMount.Ground };
            spot.Set(new Vector3(0,-.4f,-9),0);
            var one=new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Charger, Spot=spot };
            ship.Put(Inventory.Tool.Steel,20,-1);
            ship.Put(Inventory.Tool.Wire,10,-1);
            int all=Kg(), stock=Blocks();
            Check(Send(one)==HomeRefusal.None && Blocks()==stock-100 && ship.Holds(Inventory.Tool.Steel)==5 && ship.Holds(Inventory.Tool.Wire)==5 && Kg()==all,"one robot takes 100 blocks, 15 steel and 5 wire");
            ushort bay=site.Crews.Keys.Single();
            var second=new HomeEdit { Action=HomeAction.Expand, Kind=HomeKind.Charger, Fitting=bay };
            Check(Send(second)==HomeRefusal.Steel && site.Fittings[bay].Solo && Blocks()==stock-100 && Kg()==all,"a second one without steel names it and takes nothing");
            ship.Put(Inventory.Tool.Steel,10,-1);
            all=Kg();
            Check(Send(second)==HomeRefusal.None && !site.Fittings[bay].Solo && Blocks()==stock-200 && ship.Empty && Kg()==all,"with steel it costs the same again");
            Check(Send(new HomeEdit { Action=HomeAction.Remove, Fitting=bay, Found=HomeKind.Charger })==HomeRefusal.None && Blocks()==stock &&
                pack.Holds(Inventory.Tool.Steel)==30 && pack.Holds(Inventory.Tool.Wire)==10 && Kg()==all,"a pair gives back 200 blocks, 30 steel and 10 wire");
        }

        static void FurnacePlacement()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site,2,1);
            Quiet(Do(ledger,hill,site,HomeKind.Door,K(0,0,2,HomeShape.West))==HomeRefusal.None &&
                Fit(ledger,hill,site,HomeKind.Locker,new Vector3(3,0,0))==HomeRefusal.None,"a locker across the room from the door");
            var pack=new ItemStore(ItemStore.Pack);
            pack.Slots[0]=ItemStack.Case(HomeKind.Furnace);
            var spot=new HomeFitting { Kind=HomeKind.Furnace, Mount=HomeMount.Floor };
            HomeRefusal Place() => ledger.Commit(new HomeEdit { Action=HomeAction.Unpack, Kind=spot.Kind, Spot=spot,
                Site=site.Id, Revision=site.Revision },hill,out _,pack);
            spot.Set(new Vector3(3,0,0),0);
            Check(Place()==HomeRefusal.Room && HomeBuild.FurnaceObstacle(site,spot)=="Locker in the way","name the locker at the furnace preview");
            spot.Set(Vector3.zero,0);
            Check(ledger.TestFit(site,spot,0,hill)==HomeRefusal.None && HomeBuild.FurnaceObstacle(site,spot)==null,"clear the name on open floor");
            spot.Set(new Vector3(-.75f,0,0),0);
            Check(Place()==HomeRefusal.Doorway && HomeBuild.FurnaceObstacle(site,spot)==null &&
                pack.Slots[0].Fitting==HomeKind.Furnace,"keep the door warning and the packed furnace");
            spot.Set(Vector3.zero,0);
            Check(Place()==HomeRefusal.None && pack.Empty && site.Fittings.Values.Count(f=>f.Kind==HomeKind.Furnace)==1,
                "one valid placement spends one furnace");
            var moved=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Furnace);
            Check(HomeBuild.FurnaceObstacle(site,moved)==null,"a moving furnace ignores itself");
        }

        static string Text(HomeSite site) => string.Join(" ",site.Parts.Values.OrderBy(p=>p.Key).Select(p=>$"{p.Key}:{p.Kind}:{p.State}"));

        // The game is saved or the light goes out between two panels.
        static void Halfway()
        {
            var hill=new Hill();
            var ledger=Room(hill,out var site,3,2,1200);
            Check(site.Parts.Count==22 && site.StandingKg==110,"a room of 3 x 2 is 22 frames and 110 kg");
            var order=Open(site).ToArray();
            for(int i=0;i<order.Length;i++)
            {
                var saved=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(ledger,0)));
                var copy=new HomeLedger();
                HomeRecord.Restore(saved,copy,0,hill);
                var back=copy.Sites[0];
                Quiet(Text(back)==Text(site) && copy.Stock(0)==ledger.Stock(0) && back.StandingKg==site.StandingKg && back.Bearing.Count==back.Parts.Count && back.Rooms.Count==0,$"a save after {i} panels comes back as it was");
                // And goes on from the copy.
                (ledger,site)=(copy,back);
                Quiet(Lay(ledger,hill,site,new[]{Close(site,order[i])})==HomeRefusal.None,"and closing goes on");
            }
            Check(site.StandingKg==975 && ledger.Stock(0)==225 && site.Rooms.Count==1 && site.Waiting(out _)==0,"saved and loaded between any two of 22 panels, the room closes for exactly 975 kg");
            // A house with a store, and a wing that is being closed beside it.
            Quiet(Fit(ledger,hill,site,HomeKind.Battery,new Vector3(0,0,.9f))==HomeRefusal.None && Fit(ledger,hill,site,HomeKind.AirUnit,new Vector3(3,0,-1.2f))==HomeRefusal.None &&
                Fit(ledger,hill,site,HomeKind.Lamp,new Vector3(0,2.75f,0),0,HomeMount.Ceiling)==HomeRefusal.None,"machines");
            ledger.Provision(0,5000);
            site.Power.Set(site.Power.Batteries[0].Id,true,.05);
            site.Air.Set(site.Rooms[0].Id,101,97);
            var wing=new List<HomeWish> { Want(K(3,0),HomeKind.Deck), Want(K(3,1),HomeKind.Deck), Want(K(3,0,2,HomeShape.South),HomeKind.Wall), Want(K(3,2,2,HomeShape.South),HomeKind.Wall),
                Want(K(4,0,2,HomeShape.West),HomeKind.Wall), Want(K(4,1,2,HomeShape.West),HomeKind.Window), Want(K(3,0,3),HomeKind.Roof), Want(K(3,1,3),HomeKind.Roof) };
            Quiet(Lay(ledger,hill,site,wing)==HomeRefusal.None && ledger.Faces==8,"a wing beside it");
            bool dark=false;
            double air=site.Air.Rooms[0].Oxygen;
            foreach(ushort key in Open(site))
            {
                Quiet(Lay(ledger,hill,site,new[]{Close(site,key)})==HomeRefusal.None,"a panel");
                Quiet(Fit(ledger,hill,site,HomeKind.Shelf,new Vector3(99,1,0),0,HomeMount.Wall)!=HomeRefusal.None,"nonsense");
                for(int i=0;i<20;i++) site.Power.Step(60,0,0,new HomePower.Load { Air=.3, Lights=.03 });
                dark|=site.Power.Dark;
                Quiet(site.Power.Batteries.Count==1 && site.Power.Batteries[0].Charge>=0 && site.Air.Rooms[0].Oxygen==air,"the store and the air of the old room are left alone");
            }
            Check(dark && site.Rooms.Count==2 && site.Waiting(out _)==0,"the power goes out while a wing closes. It closes all the same, and the old room keeps its air");
        }

        static void Meanwhile()
        {
            var hill=new Hill();
            var ledger=Room(hill,out var site,2,2,5000,0,false);
            ledger.Provision(1,5000);
            ushort wall=K(0,0,2,HomeShape.West), beside=K(0,1,2,HomeShape.West);
            int all=ledger.Stock(0)+ledger.Stock(1)+site.StandingKg;
            // One changes the wall for a window while the ask of the other to close it is on its way.
            int seen=site.Revision;
            var close=new HomeEdit { Action=HomeAction.Set, Peer=1, Site=site.Id, Revision=seen, Run=new[]{Close(site,wall),Close(site,beside)} };
            var change=new HomeWish(new HomePart(wall,HomeKind.Window,Steel),site.Parts[wall]);
            Quiet(Lay(ledger,hill,site,new[]{change})==HomeRefusal.None && ledger.Stock(0)==5000-80,"one frame for another costs nothing");
            Check(ledger.Commit(close,hill,out _)==HomeRefusal.None && ledger.Faces==1 && ledger.Left==HomeRefusal.Changed && site.Parts[wall].Kind==HomeKind.Window && site.Parts[wall].Framed && !site.Parts[beside].Framed,
                "a friend closes while I change a wall. My window stays a frame and the wall beside it is closed");
            // The other way round: closed before the change arrives.
            seen=site.Revision;
            var late=new HomeEdit { Action=HomeAction.Set, Peer=0, Site=site.Id, Revision=seen, Run=new[]{new HomeWish(new HomePart(wall,HomeKind.Door,Steel),site.Parts[wall])} };
            Quiet(Lay(ledger,hill,site,new[]{Close(site,wall)},1)==HomeRefusal.None,"the friend is first");
            Check(ledger.Commit(late,hill,out _)==HomeRefusal.Changed && site.Parts[wall].Kind==HomeKind.Window && !site.Parts[wall].Framed,"a change to a frame that was closed meanwhile is turned down, and nobody loses a panel");
            // Both close the same corner at the same moment.
            seen=site.Revision;
            var frames=Open(site).Take(4).ToArray();
            HomeEdit Both(int peer) => new() { Action=HomeAction.Set, Peer=peer, Site=site.Id, Revision=seen, Run=frames.Select(k=>Close(site,k)).ToArray() };
            var (mine,theirs)=(Both(0),Both(1));
            int before=ledger.Stock(0)+ledger.Stock(1), due=frames.Sum(k=>HomeShape.Due(site.Parts[k]));
            Check(ledger.Commit(mine,hill,out _)==HomeRefusal.None && ledger.Commit(theirs,hill,out _)==HomeRefusal.Changed && ledger.Stock(0)+ledger.Stock(1)==before-due,"two who close the same panels pay for them once");
            Check(ledger.Stock(0)+ledger.Stock(1)+site.StandingKg==all,"every kilogram is there");
            // Nobody but the owner's own eyes lets a friend open what is closed.
            hill.Home=false;
            ushort shut=site.Parts.Values.First(p=>!p.Framed).Key;
            var open=new HomeWish(new HomePart(shut,site.Parts[shut].Kind,Steel),site.Parts[shut]);
            Check(Lay(ledger,hill,site,new[]{open},1)==HomeRefusal.Absent && Lay(ledger,hill,site,new[]{Close(site,Open(site).First())},1)==HomeRefusal.None,"while the owner is out a friend closes frames and opens nothing");
            hill.Home=true;
            // Something has rolled into an open frame.
            ushort blocked=Open(site).First(k=>HomeShape.Slot(k)!=HomeShape.Floor);
            hill.Tree=blocked;
            hill.Way=HomeRefusal.Ship;
            Check(Lay(ledger,hill,site,Open(site).Select(k=>Close(site,k)))==HomeRefusal.None && ledger.Left==HomeRefusal.Ship && site.Waiting(out _)==1 && site.Parts[blocked].Framed,"a panel does not close on a ship that stands in its frame, and all others do");
            hill.Way=HomeRefusal.Occupied;
            Check(Lay(ledger,hill,site,new[]{Close(site,blocked)})==HomeRefusal.None && site.Rooms.Count==1,"somebody who walks through is no reason to wait");
            hill.Tree=0;
            hill.Way=HomeRefusal.Tree;
        }

        // Taking back is the same run turned round, face by face, against what stands now.
        static HomeRefusal Back(HomeLedger ledger,Hill hill,HomeSite site,Dictionary<ushort,(HomePart was,HomePart now)> past,int peer=0)
        {
            var run=past.Values.Where(f=>There(site,f.now.Key).Alike(f.now)).Select(f=>new HomeWish(f.was,There(site,f.now.Key))).ToArray();
            return run.Length==0?HomeRefusal.Changed:Lay(ledger,hill,site,run,peer);
        }

        static void BuiltOn()
        {
            var hill=new Hill();
            var ledger=new HomeLedger();
            ledger.Provision(0,1200);
            ledger.Provision(1,1200);
            var drawn=Drawn(3,2,3,true);
            Quiet(Lay(ledger,hill,null,drawn)==HomeRefusal.None,"a room");
            var site=ledger.Sites[0];
            var past=drawn.ToDictionary(w=>w.Key,w=>(new HomePart(w.Key,HomeKind.None),w.Want));
            Quiet(Back(ledger,hill,site,past)==HomeRefusal.None,"back");
            Check(ledger.Sites.Count==0 && ledger.Stock(0)==1200,"one press takes a whole drawn room back, and 1,200 kg are in the ship");
            Quiet(Lay(ledger,hill,null,drawn)==HomeRefusal.None,"again");
            site=ledger.Sites[0];
            // A friend hangs a second storey on one corner of it.
            ushort upper=K(0,0,3,HomeShape.West), top=K(0,0,4);
            Quiet(Lay(ledger,hill,site,new[]{Want(upper,HomeKind.Wall),Want(top,HomeKind.Roof)},1)==HomeRefusal.None && ledger.Faces==2,"a friend builds on it");
            Quiet(Back(ledger,hill,site,past)==HomeRefusal.None && ledger.Left==HomeRefusal.Bearing,"it says why some of it stays");
            Check(site.Parts.ContainsKey(upper) && site.Parts.ContainsKey(top) && site.Parts.Count<12 && site.Bearing.Count==site.Parts.Count && site.Parts.ContainsKey(HomeShape.Origin),
                $"after a friend has built on it, what carries his part stays, {site.Parts.Count} of 24 parts, and nothing floats");
            Check(ledger.Stock(0)+ledger.Stock(1)+site.StandingKg==2400,"with every kilogram accounted for");
            // Closed panels go back to steel, but not the one with a lamp on it.
            ledger=Room(hill,out site,2,1,3000,0,false);
            var closing=Open(site).ToDictionary(k=>k,k=>(site.Parts[k],new HomePart(k,site.Parts[k].Kind)));
            Quiet(Lay(ledger,hill,site,closing.Keys.Select(k=>Close(site,k)).ToArray())==HomeRefusal.None && site.Rooms.Count==1,"closed");
            ushort north=K(0,1,2,HomeShape.South);
            Quiet(Fit(ledger,hill,site,HomeKind.Lamp,new Vector3(0,2,1.45f),180,HomeMount.Wall)==HomeRefusal.None,"a lamp on the wall");
            Check(Back(ledger,hill,site,closing)==HomeRefusal.None && ledger.Left==HomeRefusal.Hung && !site.Parts[north].Framed && site.Waiting(out _)==site.Parts.Count-1 && site.Rooms.Count==0,"taking back a closing leaves the wall that somebody has hung a lamp on");
            Check(ledger.Stock(0)+site.StandingKg==3000,"and gives the full weight of the others");
            // Changed since: left alone.
            ushort west=K(0,0,2,HomeShape.West);
            var one=new Dictionary<ushort,(HomePart,HomePart)> { [west]=(site.Parts[west],new HomePart(west,HomeKind.Wall)) };
            Quiet(Lay(ledger,hill,site,new[]{Close(site,west)})==HomeRefusal.None && Do(ledger,hill,site,HomeKind.Window,west)==HomeRefusal.None,"mine, then changed");
            Check(Back(ledger,hill,site,one)==HomeRefusal.Changed && site.Parts[west].Kind==HomeKind.Window,"a face that somebody has changed since is left alone");
        }

        static void OpenSteel()
        {
            var parts=Box(2,2);
            foreach(var key in parts.Keys.ToArray())
            {
                var part=parts[key];
                parts[key]=new HomePart(key,part.Kind,Steel);
                Quiet(Rooms(parts,out _).Count==0,"one frame leaves the room open");
                parts[key]=part;
            }
            Check(Rooms(parts,out _).Count==1,"any one panel that is still a frame leaves a room open, and closing it makes the room");
            foreach(HomeKind kind in Enum.GetValues(typeof(HomeKind)))
                Quiet(new HomePart(0,kind,0xff).Framed==(kind is HomeKind.Deck or HomeKind.Wall or HomeKind.Window or HomeKind.Door or HomeKind.Roof),$"{kind} can be a frame or never");
            Check(!new HomePart(0,HomeKind.FieldDoor,HomeShape.Socket(0,13)).Framed && HomeShape.Socket(new HomePart(0,HomeKind.FieldDoor,HomeShape.Socket(0,13)).State)==13,"the socket of a shelter's door is no frame");
            var hill=new Hill();
            var ledger=Room(hill,out var site,2,2,5000);
            Check(Fit(ledger,hill,site,HomeKind.Lamp,new Vector3(0,2.75f,0),0,HomeMount.Ceiling)==HomeRefusal.Framed && Fit(ledger,hill,site,HomeKind.Locker,Vector3.zero)==HomeRefusal.Framed,"a frame carries no lamp and no locker, and says so");
            var door=site.Parts.Values.First(p=>p.Kind==HomeKind.Door);
            Check(Do(ledger,hill,site,HomeKind.None,door.Key,HomePart.Open,HomeAction.SetState)!=HomeRefusal.None,"a door that is a frame has nothing to open");
            Check(Fit(ledger,hill,site,HomeKind.Battery,new Vector3(-7,-.4f,0),0,HomeMount.Ground)==HomeRefusal.None,"a yard cable leads to a framed deck");
            Check(Do(ledger,hill,site,HomeKind.Window,door.Key,Steel)==HomeRefusal.None && ledger.Stock(0)+site.StandingKg==5000 && site.Parts[door.Key].Framed,"a door frame becomes a window frame for nothing");
            byte rust=HomePart.Coat(1);
            Quiet(Do(ledger,hill,site,HomeKind.Window,door.Key,(byte)(Steel|rust))==HomeRefusal.None && Lay(ledger,hill,site,new[]{Close(site,door.Key)})==HomeRefusal.None,"paint and close");
            Check(site.Parts[door.Key].Colour==1 && !site.Parts[door.Key].Framed,"a frame keeps the colour that it will have");
            ushort roof=K(0,0,3);
            Quiet(ledger.Commit(new HomeEdit { Action=HomeAction.Move, Site=site.Id, Revision=site.Revision, From=roof, Key=K(-1,0,3), Kind=HomeKind.Roof },hill,out _)==HomeRefusal.None,"a move");
            Check(site.Parts[K(-1,0,3)].Framed && ledger.Stock(0)+site.StandingKg==5000,"a frame that is moved stays a frame");
        }

        static void RoomRuns()
        {
            var hill=new Hill();
            var ledger=Room(hill,out var site,4,4,3000);
            Check(site.Parts.Count==48 && site.StandingKg==240 && ledger.Faces==48,"a roof of 4 x 4 stands in one run, though its middle hangs on the outside");
            // A row of roofs that is too long for its walls.
            ledger=Started(hill,out site);
            for(int i=1;i<7;i++) Do(ledger,hill,site,HomeKind.Deck,K(i,0));
            var hall=new List<HomeWish> { Want(K(0,0,2,HomeShape.West),HomeKind.Wall), Want(K(7,0,2,HomeShape.West),HomeKind.Wall) };
            for(int i=0;i<7;i++) hall.Add(Want(K(i,0,3),HomeKind.Roof));
            Check(Lay(ledger,hill,site,hall)==HomeRefusal.None && ledger.Faces==8 && ledger.Left==HomeRefusal.Loose && !site.Parts.ContainsKey(K(3,0,3)),"seven roofs between two walls still leave out the middle one");
            // One changed, one blocked, one out of reach.
            ledger=Room(hill,out site,2,2,3000);
            int seen=site.Revision;
            var run=new List<HomeWish>();
            foreach(int x in new[]{0,1}) foreach(int z in new[]{0,1}) run.Add(Want(K(x,2+z),HomeKind.Deck));
            run.Add(Want(K(2,0),HomeKind.Deck));
            Quiet(Do(ledger,hill,site,HomeKind.Deck,K(0,2),Steel)==HomeRefusal.None,"a friend was faster");
            hill.Tree=K(1,2);
            hill.Far=K(2,0);
            ledger.Commit(new HomeEdit { Action=HomeAction.Set, Site=site.Id, Revision=seen, Run=run.ToArray() },hill,out _);
            Check(ledger.Faces==2 && ledger.Left==HomeRefusal.Changed && site.Parts.ContainsKey(K(0,3)) && site.Parts.ContainsKey(K(1,3)) && !site.Parts.ContainsKey(K(1,2)) && !site.Parts.ContainsKey(K(2,0)),
                "a run with one face changed, one behind a tree and one out of reach sets the others");
            hill.Tree=hill.Far=0;
            // Without a first deck there is no home.
            hill.Tree=HomeShape.Origin;
            var empty=new HomeLedger();
            empty.Provision(0);
            Check(Lay(empty,hill,null,Drawn(2,2))==HomeRefusal.Tree && empty.Sites.Count==0 && empty.Stock(0)==HomeLedger.Issued,"a room whose first deck has no place starts no home and costs nothing");
            hill.Tree=0;
            Check(Lay(empty,hill,null,new[]{Want(K(1,0),HomeKind.Deck)})==HomeRefusal.Changed,"nor does one without its first deck");
            Check(Lay(empty,hill,null,Drawn(2,2).Select(w=> { w.State=0; return w; }).ToArray())==HomeRefusal.None && empty.Sites[0].Rooms.Count==1 && empty.Sites[0].StandingKg==680,"the same run finished at once is a closed room");
        }

        static void Asks()
        {
            bool Through(HomeEdit edit,out HomeEdit read,Func<byte[],byte[]> spoil=null)
            {
                var packet=CrewHomes.Encode(edit);
                if(spoil!=null) packet=spoil(packet);
                using var r=new BinaryReader(new MemoryStream(packet));
                r.ReadByte();
                read=default;
                try { return CrewHomes.Decode(r,out read) && r.BaseStream.Position==packet.Length; }
                catch(EndOfStreamException) { return false; }
            }
            var edit=new HomeEdit { Action=HomeAction.Set, Site=3, Revision=9, Run=Drawn(4,4,3,true) };
            Check(Through(edit,out var got) && got.Run.SequenceEqual(edit.Run) && CrewHomes.Encode(edit).Length<340,$"a drawn room of 48 panels crosses the wire in {CrewHomes.Encode(edit).Length} bytes");
            Check(!Through(edit,out _,b=>b[..^2]),"and not in pieces");
            bool No(params HomeWish[] run) => !Through(new HomeEdit { Action=HomeAction.Set, Site=3, Run=run },out _);
            Check(No(Want(K(0,0),HomeKind.Deck),Want(K(0,0),HomeKind.Deck)) && No(Want(K(0,0),HomeKind.Wall)) && No(Want(K(0,0,2,HomeShape.West),HomeKind.FieldWall)) && No(Want(K(0,0),(HomeKind)200)) &&
                No(Want(HomeShape.Key(31,4,2,HomeShape.Floor),HomeKind.Deck)) && No(Want(K(0,0),HomeKind.Lamp)) && No(Want(0x7fff,HomeKind.Wall)),"the same face twice, a wall for a floor, cloth, nonsense and places off the lattice are turned down");
            var many=Enumerable.Range(0,65).Select(i=>Want(HomeShape.Key(i%31,i/31,2,0),HomeKind.Deck)).ToArray();
            Check(No(many) && !No(many[..64]) && No(),"64 faces are a run, 65 and none are not");
            var hill=new Hill();
            var ledger=Room(hill,out var site,3,2,3000);
            var parts=new Dictionary<ushort,HomePart>(site.Parts);
            foreach(ushort key in Open(site).Take(4)) Quiet(Lay(ledger,hill,site,new[]{Close(site,key)})==HomeRefusal.None,"four panels");
            int size=CrewHomes.Encode(site,new HomeLedger.HomeChange { Action=HomeAction.Set },parts,new(),false).Length;
            Check(size<105,$"four closed panels are told in {size} bytes");
        }

        // The table of the plan: somebody in the middle of nine decks looks round.
        const float Eye=1.62f;
        static Vector3 Way(float yaw,float pitch) => Quaternion.Euler(-pitch,yaw,0)*Vector3.forward;
        static List<HomeAim.Choice> Seen(HomeSite site,HomeKind kind,Vector3 from,Vector3 way,bool run,float ground=-.3f)
        {
            var into=new List<HomeAim.Choice>();
            var open=new List<ushort>();
            HomeAim.Open(site.Parts,kind,open,new HashSet<ushort>());
            float stop=way.y<0?(ground-from.y)/way.y:float.PositiveInfinity;
            float reach=Mathf.Min(stop,HomeAim.Reach), solid=stop;
            ushort? ends=null;
            if(HomeAim.Strike(site.Parts,null,null,from,way,ref reach,out ushort key)) (stop,ends)=(reach,key);
            HomeAim.Rank(site,kind,0,open,null,from,way,stop,solid,ends,run,null,into);
            into.Sort(HomeAim.Compare);
            return into;
        }
        static HomeSite Nine(bool walls=false,bool roofs=false)
        {
            var site=new HomeSite();
            for(int x=-1;x<=1;x++) for(int z=-1;z<=1;z++) site.Parts[K(x,z)]=new HomePart(K(x,z),HomeKind.Deck);
            if(walls) foreach(ushort key in Outer(site)) site.Parts[key]=new HomePart(key,HomeKind.Wall);
            if(roofs) for(int x=-1;x<=1;x++) for(int z=-1;z<=1;z++) site.Parts[K(x,z,3)]=new HomePart(K(x,z,3),HomeKind.Roof);
            return site;
        }
        static HashSet<ushort> Outer(HomeSite site)
        {
            var edge=new HashSet<ushort>();
            foreach(var p in site.Parts.Values.ToArray()) if(HomeShape.Slot(p.Key)==0) for(int side=0;side<4;side++) if(!HomeShape.Next(p.Key,side,out var next) || !site.Parts.ContainsKey(next)) edge.Add(HomeShape.Edge(p.Key,side,HomeShape.Storey(p.Key)));
            return edge;
        }

        static void Looks()
        {
            (int right,int wrong) Sweep(HomeSite site,HomeKind kind,HashSet<ushort> meant,float pitch,float rate,Vector3 at)
            {
                int right=0, wrong=0;
                float last=-9;
                for(int i=0;i<=360/rate*60;i++)
                {
                    float t=i/60f;
                    if(t-last<.15f) continue;
                    var seen=Seen(site,kind,at+Vector3.up*Eye,Way(rate*t,pitch),true);
                    if(seen.Count==0) continue;
                    ushort key=seen[0].Face;
                    site.Parts[key]=new HomePart(key,kind,Steel);
                    last=t;
                    if(meant.Contains(key)) right++; else wrong++;
                }
                return (right,wrong);
            }
            foreach(float rate in new[]{60f,120f}) foreach(float pitch in new[]{-24f,-16f,-8f,0f})
            {
                var site=Nine();
                Quiet(Sweep(site,HomeKind.Wall,Outer(site),pitch,rate,Vector3.zero)==(12,0),$"walls at {rate} degrees a second, {pitch} up");
            }
            Check(true,"one turn with the button held sets the twelve outer walls and none inside");
            foreach(var at in new[]{new Vector3(1.2f,0,1.2f),new Vector3(3,0,3),new Vector3(0,0,3)}) { var site=Nine(); Quiet(Sweep(site,HomeKind.Wall,Outer(site),-8,60,at)==(12,0),$"from {at}"); }
            Check(true,"also from a corner of the room");
            var roofs=new HashSet<ushort>(Nine(true,true).Parts.Keys.Where(k=>HomeShape.Storey(k)==3));
            foreach(float pitch in new[]{20f,25f,30f,35f}) Quiet(Sweep(Nine(true),HomeKind.Roof,roofs,pitch,60,Vector3.zero)==(9,0),$"roofs at {pitch} up");
            Check(true,"one turn looking up lays the nine roofs and none outside");
            var open=Nine();
            int hits=0;
            foreach(ushort key in Outer(open)) foreach(float h in new[]{.1f,.3f,.6f,1,1.3f,1.62f,2,2.6f})
            {
                var to=HomeShape.Centre(key)+Vector3.up*h;
                if(Seen(open,HomeKind.Wall,Vector3.up*Eye,(to-Vector3.up*Eye).normalized,false) is { Count:>0 } seen && seen[0].Face==key) hits++;
            }
            Check(hits==96,"twelve walls, aimed at eight heights from the middle, are the ones that were looked at");
            // A wall inside is one step away, and first once the outer ones stand.
            ushort inside=K(0,1,2,HomeShape.South);
            var look=(new Vector3(0,1,1.5f)-Vector3.up*Eye).normalized;
            Check(Seen(open,HomeKind.Wall,Vector3.up*Eye,look,false) is { Count:>1 } first && first[0].Face!=inside && first[1].Face==inside,"a wall inside is the next place");
            // The part that the eye rests on is what the hand holds. T is the only way on.
            var level=(new Vector3(0,1.3f,4.5f)-Vector3.up*Eye).normalized;
            Check(Seen(Nine(true),HomeKind.Wall,Vector3.up*Eye,level,false) is { Count:>1 } closed && closed[0].Rank==HomeAim.Here && closed[1].Face==inside,"looking at a wall with a wall in the hand sets nothing, and the next place is the one inside");
            var line=(new Vector3(0,.01f,1.5f)-Vector3.up*Eye).normalized;
            Check(Seen(Nine(true),HomeKind.Wall,Vector3.up*Eye,line,false)[0].Face==inside && Seen(open,HomeKind.Door,Vector3.up*Eye,line,false)[0].Face==inside,"looking at its line on the floor means the wall inside at once");
            Check(Seen(open,HomeKind.Wall,Vector3.up*Eye,look,true).All(c=>c.Face!=inside),"a held button never sets one");
            var full=Nine(true,true);
            ushort north=K(0,2,2,HomeShape.South);
            foreach(var from in new[]{new Vector3(0,0,0),new Vector3(0,0,2),new Vector3(0,0,-3),new Vector3(1.6f,0,-2),new Vector3(0,-.3f,7),new Vector3(3,-.3f,8)}) foreach(float h in new[]{.8f,1.6f})
            {
                var eye=from+Vector3.up*Eye;
                var seen=Seen(full,HomeKind.Window,eye,(new Vector3(0,h,4.5f)-eye).normalized,false);
                Quiet(seen.Count>0 && seen[0].Face==north && seen[0].Rank==HomeAim.Swap,$"a window for the wall that is looked at, from {from}");
            }
            foreach(ushort key in full.Parts.Keys.ToArray()) full.Parts[key]=new HomePart(key,full.Parts[key].Kind,Steel);
            Quiet(Seen(full,HomeKind.Window,Vector3.up*Eye,(new Vector3(0,1,4.5f)-Vector3.up*Eye).normalized,false)[0].Face==north,"and for its frame");
            Check(true,"a window takes the place of the wall that the look ends on, from inside and outside, also in steel");
            var through=Seen(full,HomeKind.Window,new Vector3(0,Eye-.3f,-7),new Vector3(0,0,1),false);
            Check(through.Count>1 && through[0].Face==K(0,-1,2,HomeShape.South) && through[1].Face==north,"from outside the near frame comes first, and the one behind it is one step away");
            full.Parts[north]=new HomePart(north,HomeKind.Wall);
            through=Seen(full,HomeKind.Window,new Vector3(0,Eye-.3f,-7),new Vector3(0,0,1),false);
            Quiet(through.Count>1 && through[1].Face==north,"also when that one is finished");
            full.Parts[K(0,-1,2,HomeShape.South)]=new HomePart(K(0,-1,2,HomeShape.South),HomeKind.Wall);
            Check(Seen(full,HomeKind.Window,new Vector3(0,Eye-.3f,-7),new Vector3(0,0,1),false).All(c=>c.Face!=north),"but nobody changes a wall through a finished one");
        }

        // Somebody means one face, looks at it with a hand that shakes by a degree, and
        // gets something. The critic's numbers for this were 27 of 100 for a wall inside.
        static void Meant()
        {
            var dice=new System.Random(7);
            float Any(float a,float b) => a+(b-a)*(float)dice.NextDouble();
            float Shake() => Mathf.Sqrt(-2*Mathf.Log(Mathf.Max(1e-6f,(float)dice.NextDouble())))*Mathf.Cos(2*Mathf.PI*(float)dice.NextDouble());
            float Right(HomeSite site,HomeKind kind,IList<ushort> faces,float low,float high,Action<HomeSite,Vector3,Vector3> then=null)
            {
                int right=0, n=2000;
                for(int i=0;i<n;i++)
                {
                    ushort face=faces[dice.Next(faces.Count)];
                    var middle=HomeShape.Centre(face);
                    Vector3 eye;
                    do eye=new Vector3(Any(-4,4),Eye,Any(-4,4)); while((eye-middle-Vector3.up*Eye).magnitude<1);
                    float along=Any(-1.3f,1.3f);
                    var at=middle+(HomeShape.Slot(face)==HomeShape.West?new Vector3(0,0,along):new Vector3(along,0,0))+Vector3.up*Any(low,high);
                    var way=Quaternion.LookRotation(at-eye)*Quaternion.Euler(Shake(),Shake(),0)*Vector3.forward;
                    if(Seen(site,kind,eye,way,false) is not { Count:>0 } seen || seen[0].Face!=face) continue;
                    right++;
                    // The second click of a double click.
                    site.Parts.TryGetValue(face,out var had);
                    site.Parts[face]=new HomePart(face,kind,Steel);
                    if(high>1 && Strikes(site,eye,way)==face) Quiet(Seen(site,kind,eye,way,false)[0].Rank==HomeAim.Here,$"a second click on {face} sets nothing");
                    if(had.Kind==HomeKind.None) site.Parts.Remove(face); else site.Parts[face]=had;
                }
                return 100f*right/n;
            }
            static ushort? Strikes(HomeSite site,Vector3 eye,Vector3 way) { float reach=HomeAim.Reach; return HomeAim.Strike(site.Parts,null,null,eye,way,ref reach,out ushort key)?key:null; }
            HomeSite Steels(bool full) { var site=Nine(full,full); foreach(ushort key in site.Parts.Keys.ToArray()) site.Parts[key]=new HomePart(key,site.Parts[key].Kind,Steel); return site; }
            var inner=new List<ushort>();
            for(int x=-1;x<=1;x++) for(int z=-1;z<=1;z++) { if(x>-1) inner.Add(K(x,z,2,HomeShape.West)); if(z>-1) inner.Add(K(x,z,2,HomeShape.South)); }
            var outer=Outer(Steels(false)).ToArray();
            float wall=Right(Steels(true),HomeKind.Wall,inner,0,.02f), door=Right(Steels(true),HomeKind.Door,inner,0,.02f), bare=Right(Steels(false),HomeKind.Wall,inner,0,.02f),
                rim=Right(Steels(false),HomeKind.Wall,outer,.1f,2.7f), window=Right(Steels(true),HomeKind.Window,outer,.3f,2.5f);
            Debug.Log(FormattableString.Invariant($"HOME meant and got in nine cells: a wall inside {wall:F1}, a door inside {door:F1}, a wall inside on bare decks {bare:F1}, an outer wall {rim:F1}, a window for an outer wall {window:F1} of 100"));
            Check(wall>90 && door>90 && bare>90,"a look at the line on the floor of a steel room gets the wall or door inside");
            Check(rim>96 && window>96,"and outer walls and windows are as sure as before");
            Check(true,"a second click with the same look never sets another part");
            // With a room in the hand, standing steel is looked through down to the floor.
            var steel=Steels(true);
            int cells=0, all=0;
            foreach(var from in new[]{new Vector3(0,Eye-.3f,-8),new(6,Eye-.3f,-8),new(-8,Eye-.3f,1)})
                foreach(var p in steel.Parts.Values.Where(p=>HomeShape.Slot(p.Key)==0 && HomeShape.Storey(p.Key)==HomeShape.Ground))
                {
                    float reach=99;
                    var to=HomeShape.Centre(p.Key);
                    all++;
                    if(HomeAim.Strike(steel.Parts,null,null,from,(to-from).normalized,ref reach,out ushort key,true) && key==p.Key) cells++;
                }
            Check(cells==all,$"a room begins in the cell under the dot, seen through the bars, {cells} of {all}");
            ushort front=K(0,-1,2,HomeShape.South);
            steel.Parts[front]=new HomePart(front,HomeKind.Wall);
            float far=99;
            Check(HomeAim.Strike(steel.Parts,null,null,new Vector3(0,Eye-.3f,-8),(Vector3.zero-new Vector3(0,Eye-.3f,-8)).normalized,ref far,out ushort shut,true) && shut==front,"and nobody looks through a finished wall");
        }

        // Drawn too small and drawn again over it.
        static void RoomRetry()
        {
            var ledger=new HomeLedger();
            ledger.Provision(0,5000);
            var hill=new Hill();
            var pack=new ItemStore(ItemStore.Pack);
            pack.Put(Inventory.Tool.Steel,7,-1);
            var first=new HomeEdit { Action=HomeAction.Set, Anchor=Anchor(), Run=Drawn(1,1) };
            Check(ledger.Commit(first,hill,out var site,pack)==HomeRefusal.None && ledger.Left==HomeRefusal.Steel &&
                site.Parts.Count==1 && site.Parts.ContainsKey(HomeShape.Origin) && pack.Holds(Inventory.Tool.Steel)==2,
                "seven steel buys only the floor");
            var run=new HomeBuild(null).RetryOnFloor(site,ledger,hill,pack,Check);
            var retry=new HomeEdit { Action=HomeAction.Set, Site=site.Id, Revision=site.Revision, Run=run };
            Check(ledger.Commit(retry,hill,out _,pack)==HomeRefusal.None && ledger.Faces==5 && site.Parts.Count==6 && pack.Empty,
                "the retry pays once for the five missing frames");
        }

        static void Redrawn()
        {
            var hill=new Hill();
            var ledger=Room(hill,out var site,2,2,5000,1,false);
            ushort west=K(2,0,2,HomeShape.West), kept=K(2,1,2,HomeShape.West), south=K(0,2,2,HomeShape.South), beside=K(1,2,2,HomeShape.South);
            Quiet(Lay(ledger,hill,site,new[]{Close(site,kept)})==HomeRefusal.None,"one wall is finished");
            var past=new Dictionary<ushort,(HomePart,HomePart)>();
            var build=new HomeBuild(null);
            var run=build.DragRooms(site,ledger,hill,Quiet);
            Check(run.Where(w=>w.Kind==HomeKind.None).Select(w=>w.Key).SequenceEqual(new[]{west,beside,south}) &&
                run.All(w=>w.Key!=kept),"redrawing removes only the three inside frames in cell and side order");
            foreach(var wish in run) past[wish.Key]=(There(site,wish.Key),wish.Want);
            string before=Text(site);
            int stock=ledger.Stock(0);
            Quiet(Lay(ledger,hill,site,run)==HomeRefusal.None && ledger.Left==HomeRefusal.None,$"drawn over, {ledger.Left}");
            Check(site.Parts.Count==31 && !site.Parts.ContainsKey(west) && site.Parts.ContainsKey(kept) && ledger.Stock(0)+site.StandingKg==5000,"a larger room over a smaller one takes its steel walls out of the middle, with their weight, and leaves the finished one");
            Quiet(Back(ledger,hill,site,past)==HomeRefusal.None,"back");
            Check(Text(site)==before && ledger.Stock(0)==stock,"and taking it back brings them again");
        }

        static void Openings()
        {
            var parts=Box(4,1);
            int Gaps(out bool door,out bool steel) => HomeShape.Gaps(parts,K(0,0),new HashSet<ushort>(),out door,out steel);
            Check(Gaps(out bool door,out bool steel)==0 && !door && !steel,"a closed box has no open side and no door");
            ushort end=K(4,0,2,HomeShape.West);
            parts.Remove(end);
            Check(Gaps(out _,out _)==1,"without its far wall one side is open");
            parts[end]=new HomePart(end,HomeKind.Door,Steel);
            Check(Gaps(out door,out steel)==0 && door && steel,"the frame of a door counts as a door that is coming");
            parts[K(2,0,2,HomeShape.West)]=new HomePart(K(2,0,2,HomeShape.West),HomeKind.Wall);
            Check(Gaps(out door,out _)==0 && !door,"and not for the other side of a wall in the middle");
            parts.Remove(K(1,0,3));
            Check(Gaps(out _,out _)==1,"a missing roof is an open side");
        }

        // The random edits again, with runs, frames, closing and taking back between them.
        static void Mixed()
        {
            var hill=new Hill { Slope=.05f };
            var ledger=new HomeLedger();
            var random=new System.Random(62);
            ledger.Provision(0,2600);
            ledger.Provision(1,1500);
            int Total()
            {
                int kg=ledger.Stock(0)+ledger.Stock(1);
                foreach(var s in ledger.Sites) kg+=s.Stock+s.StandingKg;
                return kg;
            }
            int law=Total(), applied=0, backs=0, part=0;
            var kinds=new[]{HomeKind.Deck,HomeKind.Wall,HomeKind.Window,HomeKind.Door,HomeKind.Roof,HomeKind.Steps};
            var past=new Dictionary<ushort,(HomePart was,HomePart now)>();
            HomeSite pastSite=null;
            var bearing=new Dictionary<ushort,int>();
            for(int i=0;i<12000;i++)
            {
                hill.Near=random.Next(5)!=0;
                hill.Home=random.Next(5)!=0;
                var site=ledger.Sites.Count>0 && random.Next(60)!=0?ledger.Sites[random.Next(ledger.Sites.Count)]:null;
                int peer=random.Next(2), how=random.Next(10);
                if(random.Next(20)==0 && site!=null)
                    ledger.Commit(new HomeEdit { Action=HomeAction.Haul, Peer=peer, Site=site.Id, Amount=random.Next(-200,300) },hill,out _);
                var run=new Dictionary<ushort,HomeWish>();
                if(site!=null && how<3) foreach(ushort key in Open(site).OrderBy(_=>random.Next()).Take(random.Next(1,9))) run[key]=Close(site,key);
                else if(site!=null && how==3 && site==pastSite)
                {
                    foreach(var f in past.Values) if(There(site,f.now.Key).Alike(f.now)) run[f.now.Key]=new HomeWish(f.was,There(site,f.now.Key));
                    backs++;
                }
                else if(site!=null && how==4) foreach(var p in site.Parts.Values.OrderBy(_=>random.Next()).Take(random.Next(1,12))) run[p.Key]=Clear(site,p.Key);
                else
                {
                    int x0=site==null?0:random.Next(-2,3), z0=site==null?0:random.Next(-2,3), w=random.Next(1,5), d=random.Next(1,5), s=site==null?0:random.Next(4)==0?1:0;
                    foreach(var p in Box(w,d).Values)
                    {
                        ushort key=HomeShape.Key(HomeShape.X(p.Key)+x0,HomeShape.Z(p.Key)+z0,HomeShape.Storey(p.Key)+s,HomeShape.Slot(p.Key));
                        if(random.Next(12)==0) continue;
                        var kind=p.Kind==HomeKind.Wall && random.Next(3)==0?kinds[random.Next(1,4)]:random.Next(40)==0?kinds[random.Next(6)]:p.Kind;
                        run[key]=new HomeWish(new HomePart(key,kind,(byte)((random.Next(6)==0?0:Steel)|HomePart.Coat(random.Next(4)))),site==null?default:There(site,key));
                    }
                }
                if(run.Count==0) continue;
                var edit=new HomeEdit { Action=HomeAction.Set, Peer=peer, Site=site?.Id??0, Revision=site==null?0:site.Revision-random.Next(2), Run=run.Values.ToArray(),
                    Anchor=new HomeAnchor { East=random.Next(-80,80), North=random.Next(-80,80), Level=24.6f, Heading=random.Next(72)*5 } };
                var before=site?.Parts.ToDictionary(p=>p.Key,p=>p.Value) ?? new();
                if(ledger.Commit(edit,hill,out var changed)==HomeRefusal.None)
                {
                    applied++;
                    if(ledger.Left!=HomeRefusal.None) part++;
                    (past,pastSite)=(new(),changed);
                    foreach(var p in changed.Parts.Values) if(!before.TryGetValue(p.Key,out var had) || !had.Alike(p)) past[p.Key]=(before.TryGetValue(p.Key,out had)?had:new HomePart(p.Key,HomeKind.None),p);
                    foreach(var p in before.Values) if(!changed.Parts.ContainsKey(p.Key)) past[p.Key]=(p,new HomePart(p.Key,HomeKind.None));
                    Quiet(past.Count==ledger.Faces,$"{ledger.Faces} faces said and {past.Count} changed");
                    Quiet(changed.Stock>=0 && ledger.Stock(0)>=0 && ledger.Stock(1)>=0,"no stock below zero");
                    HomeShape.Support(changed.Parts,k=>HomeLedger.Grounded(changed,k,hill,true),bearing);
                    foreach(ushort key in changed.Parts.Keys) Quiet(bearing.ContainsKey(key) && changed.Bearing.ContainsKey(key),$"part {key} floats after run {i}");
                }
                else if(site!=null) Quiet(before.Count==site.Parts.Count && before.All(p=>site.Parts[p.Key].Alike(p.Value)),"a run that is turned down changes nothing");
                Quiet(Total()==law,$"stock law broken by run {i}, {Total()} for {law}");
            }
            Check(applied>3000 && backs>100 && part>300,$"12,000 random runs, {applied} applied, {part} of them in part, {backs} taken back: every kilogram kept and nothing floats");
        }

        // The house of 200 parts that has to close without a stutter: only the ledger's share is timed here.
        static void Large()
        {
            var hill=new Hill();
            var ledger=new HomeLedger();
            ledger.Provision(0,100000);
            Quiet(Lay(ledger,hill,null,Drawn(4,4))==HomeRefusal.None,"first room");
            var site=ledger.Sites[0];
            for(int x=0;x<4;x++) for(int z=0;z<4;z++)
            {
                if(x+z==0) continue;
                var run=new List<HomeWish>();
                foreach(var p in Box(4,4).Values)
                {
                    int kx=HomeShape.X(p.Key)+4*x, kz=HomeShape.Z(p.Key)+4*z;
                    ushort key=HomeShape.Key(kx,kz,HomeShape.Storey(p.Key),HomeShape.Slot(p.Key));
                    if(kx<HomeShape.Decks && kz<HomeShape.Decks && !site.Parts.ContainsKey(key)) run.Add(Want(key,p.Kind));
                }
                if(run.Count>0) Lay(ledger,hill,site,run);
            }
            Check(site.Parts.Count>512,$"rooms grow past the old limit to {site.Parts.Count} parts");
            var watch=System.Diagnostics.Stopwatch.StartNew();
            int n=0;
            double worst=0;
            foreach(ushort key in Open(site).Take(200)) { double from=watch.Elapsed.TotalMilliseconds; Quiet(Lay(ledger,hill,site,new[]{Close(site,key)})==HomeRefusal.None,"closing"); worst=Math.Max(worst,watch.Elapsed.TotalMilliseconds-from); n++; }
            Debug.Log(FormattableString.Invariant($"HOME closing {n} panels of {site.Parts.Count}: {watch.Elapsed.TotalMilliseconds/n:F2} ms each in the ledger, {worst:F2} at worst"));
        }

        // Written by build 0059: five shelters whose doors have the sockets 15 to 11, and a
        // painted house of two storeys. Its tents carry the bit that a frame has now.
        static void Before0060()
        {
            var hill=new Hill();
            var ledger=new HomeLedger();
            var record=JsonUtility.FromJson<HomeRecord>(Build0059);
            HomeRecord.Restore(record,ledger,0,hill);
            Check(ledger.Sites.Count==2 && ledger.Unread.Count==0 && ledger.Stock(0)==Kept.stock,"both homes of build 0059 load");
            foreach(var site in ledger.Sites)
            {
                var (parts,kg,rooms,stock)=site.Name=="Tents"?Kept.tents:Kept.house;
                Check(site.Parts.Count==parts && site.StandingKg==kg && site.Rooms.Count==rooms && site.Stock==stock && site.Bearing.Count==parts && site.Parts.Values.All(p=>!p.Framed),
                    $"{site.Name}: {parts} parts, {kg} kg and {rooms} rooms as before, and nothing of it is a frame");
            }
            var tents=ledger.Sites.First(s=>s.Name=="Tents");
            Check(tents.Parts.Values.Where(p=>p.Kind==HomeKind.FieldDoor).Select(p=>HomeShape.Socket(p.State)).OrderBy(n=>n).SequenceEqual(new[]{11,12,13,14,15}),"every shelter keeps the number of its socket");
            var old=ledger.Sites.First(s=>s.Name!="Tents");
            Check(old.Fittings.Count==4 && old.Lockers.Count==1 && Math.Abs(old.Power.Batteries[0].Charge-7.5)<.01 && Math.Abs(old.Air.Rooms[0].Oxygen-81.25)<.01 && old.Parts.Values.Select(p=>p.Colour).Distinct().Count()==4,"with its locker, its charge, its air and all four colours");
            var again=HomeRecord.Capture(ledger,0);
            var next=new HomeLedger();
            HomeRecord.Restore(again,next,0,hill);
            var reloaded=next.Sites.First(s=>s.Name=="Old Harbour");
            Check(reloaded.Stock==old.Stock && reloaded.Lockers[1].Holds(Inventory.Tool.Kit)==0,"Old Harbour adds its locker crate to stock only once");
            for(int i=0;i<2;i++) Quiet(again.Sites[i].Panels==record.Sites[i].Panels && again.Sites[i].Fittings==record.Sites[i].Fittings,"byte for byte");
            Check(true,"written again, they are the same bytes");
        }
        static readonly (int stock,(int,int,int,int) tents,(int,int,int,int) house) Kept=(37912,(30,150,5,0),(38,1778,2,310+Items.KitKg));
        const string Build0059=
            "{\"Present\":true,\"Stock\":37912,\"Sites\":[{\"Id\":1,\"Stock\":0,\"Revision\":5,\"Anchor\":{\"World\":0,\"East\":0.0,\"North\":0.0,\"Level\":20.399999618530273,\"Heading\":0.0},\"Radius\":170000"+
            "0.0,\"Name\":\"Tents\",\"Panels\":\"EAoHABEqCAEwSggBECoIABBKCvgQDgkAcAoHAHEqCAGQSggBcCoIAHBKCuhwDgkA0AoHANEqCAHwSggB0CoIANBKCtjQDgkAMAsHADErCAFQSwgBMCsIADBLCsgwDwkAkAsHAJErCAGwS"+
            "wgBkCsIAJBLCriQDwkA\",\"Fittings\":\"\",\"Air\":\"EArgVw4AkFMMAHAK4FcOAJBTDADQCuBXDgCQUwwAMAvgVw4AkFMMAJAL4FcOAJBTDAA=\",\"Epoch\":5000.0,\"Weather\":6000.0,\"Power\":\"AAAQSjMzMzMzM/M/c"+
            "EozMzMzMzPzP9BKMzMzMzMz8z8wSzMzMzMzM/M/kEszMzMzMzPzPw==\",\"Lockers\":[]},{\"Id\":2,\"Stock\":310,\"Revision\":43,\"Anchor\":{\"World\":0,\"East\":60.0,\"North\":0.0,\"Level\":20.3999996185"+
            "30273,\"Heading\":35.0},\"Radius\":1700000.0,\"Name\":\"Old Harbour\",\"Panels\":\"EAoBABAqAgAQSgMREC4CIBBOBDEwCgEAMCoCEVBKAyAwLgIxUE4CABEKAQARSgQgEU4DMTEKAQBRSgIRUU4CIBIKAQATKgMAEk"+
            "oEERMuAiASTgIxMgoBADMqAxFSSgIgMy4CMVJOBAAQDgUQMA4FIBEOBTAxDgUAEg4FEDIOBSAQEgUwMBIFABESBRAxEgUgEhIFMDISBQA=\",\"Fittings\":\"AQAhADwAAAAMAAAAAgAqAAAAAAASAAAAAwAgATwANwAAAAACBA"+
            "ArAIj/+P8AAAAD\",\"Air\":\"EAqY4A4A1GUMABAOmOAOANRlDAA=\",\"Epoch\":5000.0,\"Weather\":6000.0,\"Power\":\"AAECAAAAAAAAAB5A\",\"Lockers\":[{\"Id\":1,\"Slots\":[{\"Item\":5,\"Count\":1,\"Charge\":0"+
            ".0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0"+
            ".0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0"+
            ".0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0"+
            ".0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0"+
            ".0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0},{\"Item\":0,\"Count\":0,\"Charge\":0.0}]}]}],\"Visitors\":[]}";
    }

    // The home-mend retry in one frame, before the room measurement can expire.
    internal sealed partial class HomeBuild
    {
        internal HomeWish[] DragRooms(HomeSite existing,HomeLedger ledger,IHomeWorld world,Action<bool,string> check)
        {
            var empty=new HomeLedger();
            var scratch=floorCells;
            site=draft=new HomeSite();
            key=HomeShape.Origin;
            Aimed=true;
            // Seed the terrain cache so the real retry loop can run without a live field.
            drawnAs.site=site;
            measured=float.PositiveInfinity;
            foreach(int sign in new[]{1,-1})
            {
                rectangle=true;
                ushort Cell(int x,int z) => HomeShape.Key(HomeShape.First+sign*x,HomeShape.First+sign*z,HomeShape.Ground,HomeShape.Floor);
                for(int x=0;x<Side;x++) for(int z=0;z<Side;z++) soil[Cell(x,z)]=(20,20,HomeRefusal.None);
                void Drag(int extent,int width,int depth,HomeRefusal refusal)
                {
                    wide=deep=sign*extent;
                    Measure(empty,world,0,false,5000);
                    check(Size==(width,depth) && grown==refusal && ReferenceEquals(scratch,floorCells) &&
                        floorCells.Count==width*depth,"each retry keeps one set with only the chosen rectangle");
                    var expected=new List<HomeWish>();
                    void Add(ushort face,HomeKind kind,bool flip=false) =>
                        expected.Add(new HomeWish(new HomePart(face,kind,(byte)(HomePart.Frame|(flip?HomePart.Flipped:0))),default));
                    for(int x=0;x<width;x++) for(int z=0;z<depth;z++) Add(Cell(x,z),HomeKind.Deck);
                    for(int x=0;x<width;x++) for(int z=0;z<depth;z++)
                    {
                        void Wall(int side) => Add(HomeShape.Edge(Cell(x,z),side,HomeShape.Ground),HomeKind.Wall,side<2);
                        if(z==(sign>0?depth-1:0)) Wall(0);
                        if(x==(sign>0?width-1:0)) Wall(1);
                        if(z==(sign>0?0:depth-1)) Wall(2);
                        if(x==(sign>0?0:width-1)) Wall(3);
                    }
                    for(int x=0;x<width;x++) for(int z=0;z<depth;z++) Add((ushort)(Cell(x,z)+(1<<10)),HomeKind.Roof);
                    var whole=expected.Aggregate(default(HomeCost),(sum,w)=>sum+HomeCost.Of(w.Kind));
                    check(room.SequenceEqual(expected) && Same(Whole,whole) && Same(Price,HomeCost.Frames(expected.Count)) &&
                        Why==HomeRefusal.None && Frames==expected.Count,"ordered wishes and both prices survive shrinking");
                }
                Drag(Side-1,Side,Side,HomeRefusal.None);
                Drag(0,1,1,HomeRefusal.None);
                soil[Cell(1,0)]=(20,24,HomeRefusal.None);
                Drag(Side-1,1,Side,HomeRefusal.Steep);
                Drag(0,1,1,HomeRefusal.None);
                soil[key]=(0,0,HomeRefusal.Water);
                wide=deep=sign*(Side-1);
                Measure(empty,world,0,false,5000);
                check(Why==HomeRefusal.Water && Size==(1,1) && Price.Kg==0 && floorCells.SetEquals(new[]{key}) &&
                    room.Count==6,"all sixteen rectangles refused leave only the first cell");
                StopDrawing();
            }
            draft=null;
            site=existing;
            key=HomeShape.Key(HomeShape.First+2,HomeShape.First,HomeShape.Ground,HomeShape.Floor);
            Measure(ledger,world,0,false,5000);
            StartDrawing();
            wide=-2;
            deep=2;
            Measure(ledger,world,0,false,5000);
            check(rectangle && Ready && Size==(3,3) && ReferenceEquals(scratch,floorCells),"restart on an existing room reuses the same set");
            return room.ToArray();
        }

        internal HomeWish[] RetryOnFloor(HomeSite floor,HomeLedger ledger,IHomeWorld world,ItemStore pack,Action<bool,string> check)
        {
            site=floor;
            key=HomeShape.Origin;
            void Look()
            {
                Aimed=true;
                Measure(ledger,world,0,false,pack.Holds(Inventory.Tool.Steel));
            }
            Look();
            StartDrawing();
            check(Why==HomeRefusal.Steel && !OfferRoom && !rectangle,"two steel neither offer nor start a drawing");
            set=false;
            Judge();
            check(!Aimed && !OfferRoom,"looking away clears the draw offer");
            Look();
            check(Why==HomeRefusal.Steel && !OfferRoom && pack.Holds(Inventory.Tool.Steel)==2,"looking back still refuses without spending");
            pack.Put(Inventory.Tool.Steel,23,-1);
            Look();
            check(OfferRoom && Price.Steel==25,"restocking in place restores the draw offer");
            StartDrawing();
            check(rectangle,"the retry starts a drawing");
            return room.ToArray();
        }
    }
}
