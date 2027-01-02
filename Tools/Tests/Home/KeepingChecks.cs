using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // What a home must survive: new ground under it, a save that nobody can
    // read, friends, walls against furniture, and players who look for a gain.
    public static partial class HomeChecks
    {
        static void Keeping() => All(Ground,DigUnderFloor,OldPit,Unread,Friends,Furniture,Shelves,Charges,Racks,HandPacking,Press,Rotors,Fence,Colours,Mending);

        static HomeLedger Built(Hill hill,out HomeSite site,int w=2,int d=2)
        {
            var ledger=Started(hill,out site);
            for(int pass=0;pass<4;pass++) foreach(var p in Box(w,d).Values) if(!site.Parts.ContainsKey(p.Key)) Do(ledger,hill,site,p.Kind,p.Key);
            Quiet(site.Rooms.Count==1 && site.Bearing.Count==site.Parts.Count,"a box to try things on");
            return ledger;
        }

        static HomeRefusal Fit(HomeLedger ledger,IHomeWorld world,HomeSite site,HomeKind kind,Vector3 at,float yaw=0,HomeMount mount=HomeMount.Floor,int peer=0)
        {
            var spot=new HomeFitting { Kind=kind, Mount=mount };
            spot.Set(at,yaw);
            return ledger.Commit(new HomeEdit { Action=HomeAction.Place, Peer=peer, Site=site.Id, Revision=site.Revision, Kind=kind, Spot=spot },world,out _);
        }

        static void Ground()
        {
            foreach(float rise in new[]{.005f,.05f,.12f,.20f,.30f,1.4f,-.5f,-2.5f,-6f})
            {
                var hill=new Hill();
                var ledger=Built(hill,out var site);
                float before=site.Anchor.Level;
                hill.Level+=rise;
                // Even before anybody has come near, what stands still stands.
                Quiet(Do(ledger,hill,site,HomeKind.Window,K(0,0,2,HomeShape.West))==(rise<-2.6f?HomeRefusal.Loose:HomeRefusal.None),$"a wall for a window with the ground {rise} m higher");
                ledger.Reseat(site,hill);
                Quiet(site.Bearing.Count==site.Parts.Count && Do(ledger,hill,site,HomeKind.Deck,K(2,0))==HomeRefusal.None &&
                    Do(ledger,hill,site,HomeKind.Window,K(0,1,2,HomeShape.West))==HomeRefusal.None && Do(ledger,hill,site,HomeKind.Wall,K(2,0,2,HomeShape.South))==HomeRefusal.None,
                    $"all of it holds and grows with the ground {rise} m higher, level {before} to {site.Anchor.Level}");
                Quiet(Mathf.Abs(site.Anchor.Level-before)<=Mathf.Abs(rise)+.02f,"and it moves no more than the ground did");
                float level=site.Anchor.Level;
                Quiet(!ledger.Reseat(site,hill) && site.Anchor.Level==level,"once is enough");
            }
            Check(true,"a home follows ground that is up to 1.4 m higher or 6 m lower, keeps every part and can be built on");
            var still=new Hill();
            var reach=Started(still,out var bridge);
            Do(reach,still,bridge,HomeKind.Deck,K(1,0));
            still.Drop=2;
            Quiet(Do(reach,still,bridge,HomeKind.Deck,K(2,0))==HomeRefusal.None,"a deck over a drop");
            Check(!reach.Reseat(bridge,still) && bridge.Anchor.Level==20.4f,"a deck that reaches out over a drop is no reason to move");
        }

        static void DigUnderFloor()
        {
            var previous=Homes.Ledger;
            int world=OceanWorld.World;
            try
            {
                OceanWorld.World=0;
                var berth=LandingSite.Find(1);
                float y=OceanWorld.IntactHeight(berth.East,berth.North);
                var hill=new Hill();
                var ledger=Built(hill,out var site);
                site.Anchor=new HomeAnchor { East=berth.East, North=berth.North, Level=y+.4f, Heading=37 };
                hill.Level=y;
                int parts=site.Parts.Count;
                HomeRecord.Restore(HomeRecord.Capture(ledger,0),ledger,0,hill);
                Homes.Ledger=ledger;
                site=ledger.Sites[0];
                GroundChange Cut(float x,float z,float depth,float radius)
                {
                    site.Plan(new Vector3(x,0,z),out double e,out double n);
                    return new GroundChange(GroundKind.Dig,GroundForm.Round,new Unity.Mathematics.double3(e,y-depth,n),default,radius,0,0);
                }
                int before=GroundLog.Order.Count;
                var corner=GroundJudge.Now(0,Cut(-1.8f,-1.8f,0,.8f));
                var whole=GroundJudge.Now(0,Cut(1.5f,1.5f,0,5));
                Check(corner.refusal!=null && corner.refusal==GroundJudge.FloorRefusal && whole.refusal==corner.refusal &&
                    corner.Volume==0 && whole.Volume==0 && GroundLog.Order.Count==before &&
                    site.Parts.Count==parts && site.Rooms.Count==1,"corner and whole floor refuse digging under a restored home");
                Check(!ledger.Undercuts(0,GroundLedger.Shape(0,Cut(-4,0,0,.5f))) &&
                    !ledger.Undercuts(0,GroundLedger.Shape(0,Cut(0,0,6,.5f))),"clear of the deck or below its legs");
                Check(!ledger.Undercuts(0,GroundLedger.Shape(0,Cut(-9,0,0,.5f))) &&
                    Fit(ledger,hill,site,HomeKind.PowerPost,new Vector3(-9,-.4f,0),0,HomeMount.Ground)==HomeRefusal.None &&
                    ledger.Undercuts(0,GroundLedger.Shape(0,Cut(-9,0,0,.5f))) && GroundJudge.Now(0,Cut(-9,0,0,.5f)).refusal==GroundJudge.FloorRefusal &&
                    !ledger.Undercuts(0,GroundLedger.Shape(0,Cut(-9,3.2f,0,.5f))) && !ledger.Undercuts(0,GroundLedger.Shape(0,Cut(-9,0,6,.5f))),
                    "the ground under a power post refuses digging, beside it and far below it does not");
            }
            finally
            {
                Homes.Ledger=previous;
                GroundLedger.Reset();
                GroundLedger.Release();
                OceanWorld.World=world;
            }
        }

        public static void OldPit()
        {
            var previous=Homes.Ledger;
            int world=OceanWorld.World;
            try
            {
                OceanWorld.World=0;
                var berth=LandingSite.Find(1);
                float y=OceanWorld.IntactHeight(berth.East,berth.North);
                var hill=new Hill();
                var ledger=Built(hill,out var site,1,1);
                site.Anchor=new HomeAnchor { East=berth.East, North=berth.North, Level=y+.4f, Heading=37 };
                var saved=HomeRecord.Capture(ledger,0);
                // A stroke made before the floor veto. Replay it before the
                // home, in the same order as RestoreJourney.
                GroundChange Brush(GroundKind kind,float x,float depth,float radius)
                {
                    site.Plan(new Vector3(x,0,0),out double e,out double n);
                    return new GroundChange(kind,kind==GroundKind.Dig?GroundForm.Round:GroundForm.Lump,
                        new Unity.Mathematics.double3(e,y-depth,n),default,radius,0,0);
                }
                GroundLedger.Reset();
                GroundLog.Take(new GroundRecord(0,Brush(GroundKind.Dig,0,0,4.5f)));
                var pit=GroundLog.Capture();
                hill.Dug=true;
                Homes.Ledger=ledger;
                void Load()
                {
                    GroundLog.Restore(pit);
                    HomeRecord.Restore(saved,ledger,0,hill);
                    site=ledger.Sites[0];
                }
                Load();
                hill.Ground(0,berth.East,berth.North,out float bottom);
                Check(bottom<y-4 && !ledger.Reseat(site,hill) && !ledger.Reseat(site,hill) &&
                    site.Anchor.Level==saved.Sites[0].Anchor.Level && site.Bearing.Count==0 && site.Rooms.Count==1 &&
                    HomeRecord.Capture(ledger,0).Sites[0].Panels==saved.Sites[0].Panels && GroundLog.Capture()==pit,
                    $"saved room stays over a {y-bottom:F2} m pit through two wakes");
                // Half a deck plus the .5 m brush and its .16 m blend margin.
                var near=GroundJudge.Now(0,Brush(GroundKind.Dig,2.13f,0,.5f));
                var far=GroundJudge.Now(0,Brush(GroundKind.Dig,2.19f,0,.5f));
                Check(near.refusal!=null && far.refusal==null && GroundLog.Order.Count==1,
                    "rotated deck refuses only the overlapping brush at its edge");
                ushort wall=K(0,0,2,HomeShape.West);
                Check(Do(ledger,hill,site,HomeKind.Window,wall)==HomeRefusal.Loose,
                    "no unsupported addition over the pit");
                var fill=Brush(GroundKind.Fill,0,2.3f,2.3f);
                Check(GroundJudge.Now(0,fill).poured>0 && !ledger.Reseat(site,hill) &&
                    Do(ledger,hill,site,HomeKind.Window,wall)==HomeRefusal.None,
                    "filling under the home supports building again");
                Load();
                ledger.Reseat(site,hill);
                foreach(var key in new List<ushort>(site.Parts.Keys))
                    Quiet(Do(ledger,hill,site,HomeKind.None,key,action:HomeAction.Remove)==HomeRefusal.None,"remove unsupported panel "+key);
                Check(site.Parts.Count==0 && GroundJudge.Now(0,fill).poured>0 &&
                    GroundLedger.Top(berth.East,berth.North,y)>y-.2f && GroundLog.Order.Count==2,
                    "dismantle the unsupported room and fill its pit");
            }
            finally
            {
                Homes.Ledger=previous;
                GroundLedger.Reset();
                GroundLedger.Release();
                OceanWorld.World=world;
            }
        }

        static void Unread()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            site.Name="Kept";
            var record=HomeRecord.Capture(ledger,0);
            var broken=record.Sites[0];
            broken.Id=2;
            broken.Name="From later";
            broken.Panels=Convert.ToBase64String(new byte[]{1,2,250,0});
            var lost=record.Sites[0];
            lost.Id=3;
            lost.Radius=0;
            lost.Anchor.East=OceanWorld.Radius*9;
            record.Sites=new[]{record.Sites[0],broken,lost};
            for(int flight=0;flight<3;flight++)
            {
                HomeRecord.Restore(record,ledger,0,hill);
                Quiet(ledger.Sites.Count==1 && ledger.Unread.Count==2,"one of three can be read");
                record=HomeRecord.Capture(ledger,0);
            }
            Check(record.Sites.Length==3 && record.Sites[1].Name=="From later" && record.Sites[1].Panels==broken.Panels && record.Sites[2].Anchor.Equals(lost.Anchor),
                "homes that cannot be read go through three saves as they were");
            Check(Do(ledger,hill,null,HomeKind.Deck,HomeShape.Origin)!=HomeRefusal.None && ledger.Create(Anchor(),0).Id==4,"and their numbers are not given away");
            var wide=HomeRecord.Capture(ledger,0);
            wide.Sites=new[]{wide.Sites[0]};
            double half=OceanWorld.Radius*Math.PI*.25;
            wide.Sites[0].Radius=OceanWorld.Radius*2;
            wide.Sites[0].Anchor.East=half*2;
            wide.Sites[0].Anchor.North=-3000;
            HomeRecord.Restore(wide,ledger,0,hill);
            Check(ledger.Sites.Count==1 && Math.Abs(ledger.Sites[0].Anchor.East-half)<1e-6 && Math.Abs(ledger.Sites[0].Anchor.North+1500)<1e-6,
                "on a planet of half the size a home keeps its latitude and longitude");
        }

        static void Friends()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            ledger.Provision(0,500);
            ledger.Provision(1);
            int all=500+HomeLedger.Issued+site.StandingKg+site.Stock;
            hill.Home=false;
            Check(Do(ledger,hill,site,HomeKind.None,K(0,0,3),0,HomeAction.Remove,1)==HomeRefusal.Absent && Do(ledger,hill,site,HomeKind.Window,K(0,0,2,HomeShape.West),0,HomeAction.Place,1)==HomeRefusal.None,
                "a friend builds along while the owner is out, but takes nothing down");
            hill.Home=true;
            for(int pass=0;pass<4;pass++) foreach(var key in new List<ushort>(site.Parts.Keys)) Do(ledger,hill,site,HomeKind.None,key,0,HomeAction.Remove,1);
            Check(ledger.Sites.Count==0 && ledger.Stock(0)+ledger.Stock(1)==all && ledger.Stock(1)<HomeLedger.Issued,"what a friend takes down comes back to the owner's ship");
            ledger=Built(hill,out site);
            ledger.Provision(1,400);
            HomeRefusal Haul(int peer,int kg) => ledger.Commit(new HomeEdit { Action=HomeAction.Haul, Peer=peer, Site=site.Id, Revision=site.Revision, Amount=kg },hill,out _);
            Check(Haul(1,100)==HomeRefusal.None && Haul(1,-100)==HomeRefusal.Owner && Haul(0,-50)==HomeRefusal.None && site.Stock==50 && ledger.Stock(1)==300,"a friend may bring stock and only the owner takes it away");
            ledger.Commit(new HomeEdit { Action=HomeAction.Place, Peer=1, Kind=HomeKind.Deck, Key=HomeShape.Origin, Anchor=new HomeAnchor { East=60, Level=20.4f } },hill,out var theirs);
            ledger.Depart(1,0);
            Check(theirs.Owner==0 && ledger.Sites.Count==2,"what a friend built stays with the host when the friend goes");
        }

        static void Crowded(Expedition game,HomeField home)
        {
            var hill=new Hill();
            var ledger=new HomeLedger();
            ledger.Provision(0,100000);
            HomeRefusal Start(int i) => ledger.Commit(new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Deck, Key=HomeShape.Origin, Anchor=new HomeAnchor { East=40*(i%20), North=40*(i/20), Level=20.4f } },hill,out _);
            const int count=301;
            for(int i=0;i<count;i++) Quiet(Start(i)==HomeRefusal.None,$"home {i+1} on one world");
            var saved=Saved(HomeRecord.Capture(ledger,0));
            Check(SchemaOf(saved)==JourneyRecord.WideHomes,"older builds recognise a save with wide home numbers as newer");
            HomeRecord.Restore(saved,ledger,0,hill);
            var ids=new HashSet<ushort>();
            foreach(var site in ledger.Sites) ids.Add(site.Id);
            Check(ids.Count==count && !ids.Contains(0) && ids.Contains(256),"301 distinct homes survive Continue");

            using var guest=new CrewHomes(new CrewSession(game),game);
            foreach(var site in ledger.Sites)
            {
                using var packet=new BinaryReader(new MemoryStream(CrewHomes.Encode(site,default,null,null,true)));
                Quiet(guest.Receive(0,packet)==Verdict.Applied && home.Ledger.Find(site.Id)?.Anchor.Equals(site.Anchor)==true,
                    $"late join receives home {site.Id} at its own anchor");
            }
            Check(home.Ledger.Sites.Count==count,"a late guest keeps all 301 homes");

            // These homes have the same low byte and the same local sockets.
            var cells=new CellLedger();
            cells.Issue(0);
            var cell=cells.All[0];
            foreach(int id in new[]{45,301,256})
            {
                var yard=ledger.Find(id);
                yard.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.Dock, State=HomeShape.Socket(0,14) };
                int slot=yard.Slot(15);
                Quiet(cells.Take(cell.Id,cell.Revision,0),"take the cell back");
                var ask=new CellRequest { Action=CellAction.Fit, Id=cell.Id, Revision=cell.Revision, Place=CellPlace.Home, Ship=-1, Slot=slot };
                using var r=new BinaryReader(new MemoryStream(CrewCells.Encode(ask)));
                r.ReadByte();
                Check(CrewCells.Decode(r,out var move) && HomeField.Seat(ledger,move.Slot,out var target,out _) && target==yard &&
                    cells.Commit(0,move)==CellRefusal.None && cell.Slot==slot && cell.Valid,$"the cell reaches home {id}");
            }
            Check(new HomeSite { Id=HomeLedger.Homes }.Slot(15)==ushort.MaxValue,"the last socket fits the cell address");
            while(ledger.Sites.Count+ledger.Unread.Count<HomeLedger.Homes)
                ledger.Unread.Add(new HomeRecord.SiteRecord { Id=ledger.Sites.Count+ledger.Unread.Count+1 });
            Check(Start(count)==HomeRefusal.Homes,"unread homes keep their numbers when the ledger fills");
        }

        // Shot 29: a shelf had no room well above the units, and none beside the corner.
        static void Shelves()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site,2,1);
            Check(Fit(ledger,hill,site,HomeKind.AirUnit,new Vector3(0,0,-1.2f))==HomeRefusal.None && Fit(ledger,hill,site,HomeKind.Shelf,new Vector3(0,1.1f,-1.45f),0,HomeMount.Wall)==HomeRefusal.Room,
                "no shelf hangs through an air unit");
            Check(Fit(ledger,hill,site,HomeKind.Shelf,new Vector3(0,1.25f,-1.45f),0,HomeMount.Wall)==HomeRefusal.None,"it hangs right above one");
            Check(Fit(ledger,hill,site,HomeKind.Shelf,new Vector3(0,1.85f,-1.45f),0,HomeMount.Wall)==HomeRefusal.Room && Fit(ledger,hill,site,HomeKind.Shelf,new Vector3(0,1.95f,-1.45f),0,HomeMount.Wall)==HomeRefusal.None,
                "and a second one above the books of the first");
            foreach(float x in new[]{4.45f,3.9f,3.2f})
            {
                var at=new Vector3(x,1.25f,-1.45f);
                var beside=HomeBuild.Within(site,HomeKind.Shelf,at,0,at+Vector3.forward*.3f,true);
                Check(beside.z==at.z && beside.y==at.y && beside.x<=3.86f && (x>3.8f || beside.x==x),"a shelf slides out of the corner along its own wall");
            }
            var corner=new Vector3(4.45f,1.25f,-1.45f);
            Check(Fit(ledger,hill,site,HomeKind.Shelf,corner,0,HomeMount.Wall)==HomeRefusal.Room &&
                Fit(ledger,hill,site,HomeKind.Shelf,HomeBuild.Within(site,HomeKind.Shelf,corner,0,corner+Vector3.forward*.3f,true),0,HomeMount.Wall)==HomeRefusal.None,"and hangs there");
        }

        static void Furniture()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site,2,1);
            Check(Fit(ledger,hill,site,HomeKind.Locker,new Vector3(4.4f,0,0),90)==HomeRefusal.Room && Fit(ledger,hill,site,HomeKind.Battery,new Vector3(0,0,1.35f))==HomeRefusal.Room &&
                Fit(ledger,hill,site,HomeKind.Bunk,new Vector3(0,0,-1.2f),45)==HomeRefusal.Room,"nothing stands in a wall");
            Check(Fit(ledger,hill,site,HomeKind.Locker,new Vector3(0,0,1.2f),180)==HomeRefusal.None && Fit(ledger,hill,site,HomeKind.Bunk,new Vector3(3,0,1.05f),180)==HomeRefusal.None &&
                Fit(ledger,hill,site,HomeKind.Shelf,new Vector3(3,1.4f,-1.45f),0,HomeMount.Wall)==HomeRefusal.None && Fit(ledger,hill,site,HomeKind.Lamp,new Vector3(0,2.75f,0),0,HomeMount.Ceiling)==HomeRefusal.None,
                "with its back to one it does");
            Check(Fit(ledger,hill,site,HomeKind.Table,new Vector3(1.5f,0,-.9f))==HomeRefusal.None && Do(ledger,hill,site,HomeKind.Wall,K(1,0,2,HomeShape.West))==HomeRefusal.Room,"and no wall goes up through a table");
            Check(Do(ledger,hill,site,HomeKind.Door,K(0,0,2,HomeShape.West))==HomeRefusal.None && Fit(ledger,hill,site,HomeKind.Chair,new Vector3(-1,0,0))==HomeRefusal.Doorway &&
                Fit(ledger,hill,site,HomeKind.Chair,new Vector3(-1,0,-1))==HomeRefusal.None,"a doorway stays clear");
            Check(Do(ledger,hill,site,HomeKind.Door,K(0,1,2,HomeShape.South))==HomeRefusal.Doorway,"and no door opens onto a locker");
            hill.Boots=new Vector3(3,0,0);
            Check(Fit(ledger,hill,site,HomeKind.Chair,new Vector3(3,0,0))==HomeRefusal.Occupied && Fit(ledger,hill,site,HomeKind.Lamp,new Vector3(3,2.75f,0),0,HomeMount.Ceiling)==HomeRefusal.None,"nobody gets furniture on their feet");
        }

        static void Charges()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            Check(Do(ledger,hill,site,HomeKind.FieldDoor,K(0,0,2,HomeShape.South))==HomeRefusal.Changed,"a shelter's door is no part to buy alone");
            ledger=new HomeLedger();
            ledger.Provision(0);
            var pack=new ItemStore(ItemStore.Pack);
            pack.Add(Tool.Kit);
            pack.Add(new ItemStack { Item=Tool.Kit, Count=1 });
            double used=0, had=HomePower.Reserve;
            for(int i=0;i<50;i++)
            {
                double spent=pack.Spent(Tool.Kit);
                Quiet(ledger.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Anchor=Anchor(), Amount=2|HomePower.PackedCharge(spent)<<4, Kind=HomeKind.FieldFloor },hill,out var tent)==HomeRefusal.None,"unfold");
                pack.Take(Tool.Kit);
                ushort door=K(0,0,2,HomeShape.South);
                double full=tent.Power.Small(door);
                tent.Power.Step(600,0,0,new HomePower.Load { Air=.3 });
                used+=full-tent.Power.Small(door);
                var kit=ItemStack.Of(Tool.Kit);
                kit.Charge=HomePower.Reserve-tent.Power.Small(door);
                Quiet(Do(ledger,hill,tent,HomeKind.None,door,0,HomeAction.Fold)==HomeRefusal.None && pack.Add(kit) && ItemStore.Valid(pack.Slots,ItemStore.Pack),"fold");
            }
            Check(used<=had+1e-9 && used>had*.5,$"two kits unfolded fifty times gave {used:F2} of the {had:F1} kWh that they came with");
            var other=new ItemStore(ItemStore.Locker);
            int at=Array.FindIndex(pack.Slots,s=>s.Item==Tool.Kit);
            double whole=pack.Slots[at].Charge;
            Quiet(Items.Move(pack,at,pack.Revision,other,0,other.Revision,1),"one of two");
            Check(Math.Abs(pack.Slots[at].Charge+other.Slots[0].Charge-whole)<1e-12 && Items.Move(other,0,other.Revision,pack,at,pack.Revision) && Math.Abs(pack.Slots[at].Charge-whole)<1e-12,
                "a stack of kits parts and joins with what it has used");
            Check(new ItemStack { Item=Tool.Kit, Count=1 }.Valid && !new ItemStack { Item=Tool.Kit, Count=1, Charge=1.3 }.Valid,"a kit from an older save is full");
        }

        static void Racks()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            ledger.Provision(0,700);
            ledger.Commit(new HomeEdit { Action=HomeAction.Haul, Site=site.Id, Revision=site.Revision, Amount=600 },hill,out _);
            int all=site.StandingKg+site.Stock+ledger.Stock(0)+Items.KitKg;
            for(int flight=0;flight<4;flight++)
            {
                // Journey.Start, with the one kit of every new pack.
                var saved=HomeRecord.Capture(ledger,0);
                HomeRecord.Restore(saved,ledger,0,hill);
                ledger.Provision(0,HomeRecord.Racks(saved.Stock,1));
                site=ledger.Sites[0];
                ledger.Commit(new HomeEdit { Action=HomeAction.Haul, Site=site.Id, Revision=site.Revision, Amount=5000 },hill,out _);
            }
            Check(site.StandingKg+site.Stock+ledger.Stock(0)+Items.KitKg==all,"four new flights bring no stock out of nothing");
            Check(HomeRecord.Racks(300,0)==270 && HomeRecord.Racks(300,3)==360 && HomeRecord.Racks(0,0)==0,"a kit that was used comes out of the racks, and one that was left goes back");
            ledger.Visitors["ab"]=440;
            HomeRecord.Restore(HomeRecord.Capture(ledger,0),ledger,0,hill);
            Check(ledger.Visitors["ab"]==440,"what a friend had left in the ship is remembered with the world");
        }

        static void HandPacking()
        {
            var kit=new Inventory();
            var pack=kit.Store;
            pack.Clear();
            float soil=0;
            kit.Packing.Running=true;
            kit.PackSoil(ref soil,150);
            Check(pack.Empty && !kit.Packing.Running,"no soil makes no blocks");
            GroundTool.Bank(ref soil,new GroundJudge.Yield { soil=.1f });
            float dug=soil;
            pack.Open=0;
            kit.Packing.Running=true;
            kit.PackSoil(ref soil,150);
            Check(pack.Empty && soil==dug && !kit.Packing.Running,"no free slot takes no soil");
            pack.Open=uint.MaxValue;
            kit.Packing.Running=true;
            kit.PackSoil(ref soil,75);
            kit.Packing.Stop();
            kit.PackSoil(ref soil,75);
            Check(pack.Empty && soil==dug && kit.Packing.Seconds==0,"stop halfway keeps the whole load");

            var save=new JourneyRecord { Version=JourneyRecord.Schema, Credits=120, LooseSoil=soil };
            kit.Packing.Running=true;
            kit.PackSoil(ref soil,75);
            kit.Capture(save);
            save=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(save));
            kit.Restore(save);
            soil=save.LooseSoil;
            Check(kit.Packing.Seconds==75 && kit.Packing.Running && soil==dug && HomeLedger.Carried(pack)==0,
                "Continue halfway has neither paid nor collected");
            kit.PackSoil(ref soil,75);
            Check(HomeLedger.Carried(pack)==30 && Close(soil,dug-SoilPacking.Soil,1e-6),"Continue pays once");

            var book=new CrewGroundBook();
            book.Admit(Convert.ToBase64String(new byte[32]),1);
            book.For(1).Hopper=dug;
            var guest=new Inventory();
            guest.Store.Clear();
            guest.Packing.Running=true;
            Check(!guest.Packing.Advance(75,dug,guest.Store),"no request before a guest finishes");
            var checkpoint=new JourneyRecord();
            guest.Capture(checkpoint);
            book=CrewGroundBook.Restore(book.Hashes.ToArray(),book.Capture());
            guest.Restore(checkpoint);
            Check(guest.Packing.Advance(75,book.For(1).Available,guest.Store) && book.For(1).Available==dug &&
                HomeLedger.Carried(guest.Store)==0,"a guest leaving halfway keeps the soil and the work");
            var slip=CrewTerrain.PackAward(book,1,1,1);
            book=CrewGroundBook.Restore(book.Hashes.ToArray(),book.Capture());
            Check(slip!=null && book.For(1).Owed.Count==1 && Close(book.For(1).Available,soil,1e-6) &&
                book.Save(1,1) && book.Save(1,1) && book.For(1).Owed.Count==0,"one crate survives a lost reply and settles once");

            var hill=new Hill();
            var ledger=Built(hill,out var site);
            ledger.Provision(0,0);
            site.Stock=0;
            var press=Print.Table[Print.SavedRow(256+(byte)HomeKind.Press)-1];
            for(int i=1;i<4;i++) kit.PackSoil(ref soil,150);
            Check(HomeLedger.Carried(pack)==120 && press.Blocks==100 && Close(dug-soil,4*SoilPacking.Soil,1e-6),
                "ten minutes from zero blocks buys the press");
            foreach(var (what,count) in press.Cost) pack.Put(Stuff.Item(what),count,-1);
            Crafting.SpendBlocks(ledger,0,pack,press.Blocks);
            foreach(var (what,count) in press.Cost)
                for(int i=0;i<count;i++) Quiet(pack.Take(Stuff.Item(what)),"pay printer bars");
            pack.Slots[0]=press.Thing;
            var spot=new HomeFitting { Kind=HomeKind.Press, Mount=HomeMount.Ground };
            spot.Set(new Vector3(-6,-.4f,0),0);
            var place=new HomeEdit { Action=HomeAction.Unpack, Kind=spot.Kind, Spot=spot, Site=site.Id, Revision=site.Revision };
            Check(ledger.Commit(place,hill,out _,pack)==HomeRefusal.None && ledger.Stock(0)==20 && HomeLedger.Carried(pack)==0 &&
                save.Credits==120,"place the printed press with the change and credits intact");
            site.Power.Step(15,3,0,HomePower.Idle(site));
            HomeLedger.Yield(site);
            Check(site.Stock==30,"spare power makes a crate in fifteen seconds");
        }

        static void Press()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            Check(Fit(ledger,hill,site,HomeKind.Press,Vector3.zero)==HomeRefusal.Loose && Fit(ledger,hill,site,HomeKind.Press,new Vector3(-6,-.4f,0),0,HomeMount.Ground)==HomeRefusal.None &&
                Fit(ledger,hill,site,HomeKind.Battery,Vector3.zero)==HomeRefusal.None && site.Power.Presses==1,"a press stands on the ground it lifts");
            ushort bank=site.Power.Batteries[0].Id;
            site.Stock=0;
            site.Power.Set(bank,true,12);
            var load=new HomePower.Load { Air=.25, Press=HomePower.PressKW };
            void Hour(double sun,double wind,HomeLever lever=HomeLever.Off,double line=0)
            {
                for(int i=0;i<60;i++) { if(line>0) site.Power.Book(line/60); site.Power.Step(60,sun,wind,load,lever); HomeLedger.Yield(site); }
            }
            Hour(0,0);
            Check(site.Stock==0 && site.Power.Now.Press==0 && Close(site.Power.Of(bank),11.75,1e-6),"it never runs on a battery");
            Hour(.6,.65);
            Check(site.Stock is 4799 or 4800 && Close(site.Power.Now.Press,1,1e-6),$"one spare kilowatt makes {site.Stock} kg in an hour");
            site.Stock=0;
            for(int i=0;i<10;i++) { site.Power.Step(60,3,3,load); HomeLedger.Yield(site); }
            Check(site.Stock is >=1199 and <=1201,"and one and a half is all it takes");
            site.Power.Set(bank,true,1);
            int stock=site.Stock;
            for(int i=0;i<30;i++) { site.Power.Step(60,2,0,load); HomeLedger.Yield(site); }
            Check(site.Stock<=stock+1 && site.Power.Of(bank)>1.5,"a bank below a quarter comes first");
            site.Stock=HomeLedger.Heap-3;
            Hour(3,3);
            Hour(3,3);
            Check(site.Stock==HomeLedger.Heap && HomePower.Idle(site).Press==0,"a full yard stops it");
            site.Stock=0;
            Hour(0,0,HomeLever.FromShip,5);
            Check(site.Stock<=1,"it does not run on a ship");
            site.Stock=0;
            Fit(ledger,hill,site,HomeKind.Turbine,new Vector3(-12,-.4f,0),0,HomeMount.Ground);
            Fit(ledger,hill,site,HomeKind.Solar,new Vector3(-12,-.4f,8),0,HomeMount.Ground);
            Fit(ledger,hill,site,HomeKind.Lamp,new Vector3(0,2.75f,3),0,HomeMount.Ceiling);
            site.Power.Set(bank,true,12);
            site.Clock(0,40000);
            double made=site.Power.Produced;
            site.Power.Settle(site,36000,76000);
            HomeLedger.Yield(site);
            Check(site.Stock>50 && site.Stock<=(site.Power.Produced-made)*HomePower.Pressing+1 && site.Power.Of(bank)>=12-1e-6,$"ten hours alone made {site.Stock} kg and took nothing from the battery, lamps and all");
        }

        static void Rotors()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            Fit(ledger,hill,site,HomeKind.Turbine,new Vector3(-9,-.4f,0),0,HomeMount.Ground);
            ushort first=site.Power.Makers[0];
            Quiet(site.Power.Room(first)==1,"one alone has the whole wind");
            Fit(ledger,hill,site,HomeKind.Turbine,new Vector3(-9,-.4f,2),0,HomeMount.Ground);
            float two=site.Power.Room(first);
            Fit(ledger,hill,site,HomeKind.Turbine,new Vector3(-9,-.4f,18),0,HomeMount.Ground);
            Check(two is >.7f and <.78f && site.Power.Room(first)==two && site.Power.Room(site.Power.Makers[2])==1,"two side by side take a quarter from each other, and at 15 m nothing");
            var field=new HomeSite { Id=1 };
            for(int i=0;i<121;i++) { var f=new HomeFitting { Id=(ushort)(i+1), Kind=HomeKind.Turbine, Mount=HomeMount.Ground }; f.Set(new Vector3(i%11*1.95f,0,i/11*1.95f),0); field.Fittings[f.Id]=f; }
            field.Power.Follow(field);
            float all=0;
            foreach(ushort id in field.Power.Makers) all+=field.Power.Room(id);
            Check(all<8,$"a thicket of 121 turbines gives as much as {all:F1} with room around them");
        }

        // Animals ask this before every step.
        static void Fence()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            Fit(ledger,hill,site,HomeKind.Press,new Vector3(-9,-.4f,0),0,HomeMount.Ground);
            var before=Homes.Ledger;
            Homes.Ledger=ledger;
            try
            {
                float At(double x,double z) => Homes.Inside(0,x,z,1.3f);
                bool shut=true;
                for(double t=-2.5;t<=5.5;t+=.1) shut&=At(-1.5,t)>0 && At(4.5,t)>0 && At(t,-1.5)>0 && At(t,4.5)>0;
                Check(shut && At(1,1)>1.3f && At(-2.9,1)==0 && At(1,6)==0,"no way leads through the outline of a home, and right beside it is free");
                Check(At(-9,.5)>0 && At(-9,3)==0 && Homes.Inside(1,1,1,1.3f)==0,"nor through what stands in its yard");
            }
            finally { Homes.Ledger=before; }
        }

        static void Colours()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            int stock=ledger.Stock(0);
            ushort wall=K(0,0,2,HomeShape.West);
            byte slate=HomePart.Coat(2);
            Check(Do(ledger,hill,site,HomeKind.Wall,wall,slate)==HomeRefusal.None && site.Parts[wall].Colour==2 && ledger.Stock(0)==stock && Do(ledger,hill,site,HomeKind.Wall,wall,slate)==HomeRefusal.Changed,"paint is free");
            HomeRecord.Restore(HomeRecord.Capture(ledger,0),ledger,0,hill);
            Check(ledger.Sites[0].Parts[wall].Colour==2,"and is kept in the save");
            site=ledger.Sites[0];
            Do(ledger,hill,site,HomeKind.Deck,K(2,0),0xff&~HomePart.Frame);
            Check(site.Parts[K(2,0)].State==HomePart.Flipped || site.Parts[K(2,0)].State==0,"a deck has none");
        }

        static void Mending()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            ledger.Provision(0,0);
            site.Stock=100;
            HomeRefusal Mend(int kg,int peer=0) => ledger.Commit(new HomeEdit { Action=HomeAction.Repair, Peer=peer, Site=site.Id, Revision=site.Revision, Amount=kg },hill,out _);
            Check(Mend(40)==HomeRefusal.Changed,"a ship is mended on the cable");
            site.Cable=new HomeCable { Carrier=-1, Ship=0 };
            Check(Mend(140)==HomeRefusal.Stock && Mend(-5)==HomeRefusal.Changed && Mend(40,1)==HomeRefusal.Changed && Mend(40)==HomeRefusal.None && site.Stock==60,"for the stock it takes, and only its own pilot asks");
        }
    }
}
