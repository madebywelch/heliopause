using NurseryFault=Heliopause.KeeperNursery.Fault;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Condition=Heliopause.CellarerRoom.Condition;
using Fault=Heliopause.CellarerRoom.Fault;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The rules of a home on a drawn hill. No scene, no camera, no terrain.
    public static partial class HomeChecks
    {
        // These components have no scene references. Keep their Awake methods
        // dormant as in edit mode, while the walker and its colliders stay live.
        static Weather TestHull()
        {
            var hull=new GameObject("Hull");
            hull.SetActive(false);
            return hull.AddComponent<Weather>();
        }

#if !UNITY_EDITOR
        static string Suite => Environment.GetEnvironmentVariable("HELIOPAUSE_HOME_SUITE");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Isolate()
        {
            if(!Application.isBatchMode || string.IsNullOrEmpty(Suite)) return;
            // Keep the flight scene out of the physics probes before Awake.
            foreach(var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                root.SetActive(false);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void RunPlayer()
        {
            if(!Application.isBatchMode || string.IsNullOrEmpty(Suite)) return;
            try
            {
                if(Suite==nameof(FirstRoom)) FirstRoom.Run();
                else if(Suite==nameof(HomeChecks)) Run();
                else throw new ArgumentException(Suite);
                Application.Quit(0);
            }
            catch(Exception error)
            {
                Debug.Log("FAIL "+error);
                Application.Quit(1);
            }
        }
#endif

        sealed class Hill : IHomeWorld
        {
            internal float Slope, Hump, Level=20, Drop;
            internal bool Near=true, Friends=true, Dug;
            internal ushort Tree, Far; // What stands in the way of this face, and what is out of reach.
            internal HomeRefusal Way=HomeRefusal.Tree, Paving;
            public HomeRefusal Paves(HomeSite site,in HomeFitting spot,PadWork pad) => Paving;
            public bool Ground(int world,double east,double north,out float height)
            {
                if(Dug)
                {
                    height=GroundLedger.Top(world,east,north,OceanWorld.IntactHeight(east,north));
                    return true;
                }
                height=Level+(float)(east*Slope)+Hump*Mathf.Max(0,1-(float)(east*east+north*north))-(east>4.6?Drop:0);
                return true;
            }
            public HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind) => Tree!=0 && key==Tree?Way:HomeRefusal.None;
            public bool Reaches(int peer,HomeSite site,Vector3 local) => Far==0 || local!=HomeShape.Centre(Far);
            public bool ShipNear(int peer,int world,double east,double north) => Near;
            public bool MayBuild(int peer,int owner) => Friends || peer==owner;
            internal SolarPallet Load;
            internal bool BlockedRamp;
            internal int RampPeer;
            public bool TransferArray(int peer,HomeSite site,in HomeFitting array,bool pack)
            {
                if(BlockedRamp || peer!=RampPeer || Load.Where!=(pack?SolarPallet.Place.None:SolarPallet.Place.Ramp)) return false;
                Load=pack?new SolarPallet { Where=SolarPallet.Place.Ramp, Foot=new(0,0,-11.4f) }:default;
                return true;
            }
            internal bool Port=true;
            internal readonly HashSet<int> Cells=new();
            public HomeRefusal Standing(HomeSite site,in HomeFitting spot) => HomeRefusal.None;
            public bool Celled(int slot) => Cells.Contains(slot);
            public HomeRefusal AtPort(int peer,int ship,HomeSite site) => Port?HomeRefusal.None:HomeRefusal.Reach;
            internal bool Home=true;
            internal Vector3? Boots;
            internal bool Lane=true;
            internal int Searches;
            public HomeRefusal Worker(HomeSite site,ushort key,RobotUnit recall,out RobotCrew crew,out int i,out Vector2[] way)
            {
                (crew,i,way)=(null,0,null);
                foreach(var c in site.Crews.Values)
                {
                    var u=c.Units[0];
                    if(u.Out) return HomeRefusal.Busy;
                    if(u.Charging || u.Charge<RobotUnit.Ready) return HomeRefusal.Power;
                    Searches++;
                    if(!Lane) return HomeRefusal.Lane;
                    (crew,way)=(c,new[]{ Vector2.zero });
                    return HomeRefusal.None;
                }
                return HomeRefusal.Busy;
            }
            public bool Trodden(HomeSite site,in HomeFitting spot) => Boots is Vector3 b && (b-spot.Position).magnitude<.6f;
            public bool Present(int peer,HomeSite site) => Home;
        }

        static void Check(bool ok,string what)
        {
            if(!ok) throw new InvalidOperationException("Home: "+what);
            Debug.Log("PASS "+what);
        }
        // An error that the game logs between two checks fails the run too.
        static void Hear(string message,string stack,LogType type)
        {
            if(type is LogType.Error or LogType.Exception or LogType.Assert) Debug.Log($"FAIL {message}\n{stack}");
        }
        static void Quiet(bool ok,string what) { if(!ok) throw new InvalidOperationException("Home: "+what); }

        static HomeAnchor Anchor(float level=20.4f) => new() { World=0, Level=level };
        static ushort K(int x,int z,int storey=2,int slot=HomeShape.Floor) => HomeShape.Key(HomeShape.First+x,HomeShape.First+z,storey,slot);

        static HomeRefusal Do(HomeLedger ledger,IHomeWorld world,HomeSite site,HomeKind kind,ushort key,byte state=0,HomeAction action=HomeAction.Place,int peer=0,ushort fitting=0,HomeKind found=HomeKind.None)
        {
            var edit=new HomeEdit { Action=action, Peer=peer, Site=site?.Id??0, Revision=site?.Revision??0, Key=key, Kind=kind, State=state, Anchor=Anchor(), Fitting=fitting, Found=found };
            return ledger.Commit(edit,world,out _);
        }

        static HomeLedger Started(Hill hill,out HomeSite site,int stock=1000000)
        {
            var ledger=new HomeLedger();
            ledger.Provision(0,stock);
            Quiet(Do(ledger,hill,null,HomeKind.Deck,HomeShape.Origin)==HomeRefusal.None,"first deck");
            site=ledger.Sites[0];
            return ledger;
        }

        // One run tells everything that is wrong, and not only the first of it.
        static readonly List<string> misses=new();
        static void All(params Action[] groups)
        {
            foreach(var group in groups)
                try { group(); }
                catch(Exception why) { misses.Add(why.Message); Debug.Log($"MISSED {group.Method.Name}: {why.Message}\n{why.StackTrace}"); }
        }

        public static void Run()
        {
            misses.Clear();
            Application.logMessageReceived+=Hear;
            All(Addresses,Bearing,Rooms,DoorRims,Slopes,Refusals,Kits,Edits,Order,Air,Founders,Nursery,Goods,Records,Wire,WideStores,Power,Keeping,Frames,Sounds,StairProbe,PadEdges,RobotBump,Solos,Printers,ArrayCargo,ArrayTransfer,ListenerRocks);
            if(misses.Count>0) throw new InvalidOperationException(string.Join("\n",misses));
            Debug.Log("PASS home checks completed");
        }

        // A ship that was parked here held the rock back. Its berth moves with the save.
        static void DoorRock(HomeAnchor outcrop)
        {
            double east=0, north=0;
            bool found=false;
            for(int i=0;i<169 && !found;i++)
            {
                (east,north)=(outcrop.East+.25*(i%13-6),outcrop.North+.25*(i/13-6));
                found=OceanWorld.OverlapsRock(0,east,north,.05f);
            }
            Check(found,"a rock stands on the outcrop");
            var last=Homes.Ledger;
            var ledger=new HomeLedger();
            try
            {
                Homes.Ledger=ledger;
                // The rock lies 2.5 m out from the wall on the south side.
                var home=new HomeSite { Id=1, Anchor=new HomeAnchor { East=east, North=north+HomeShape.Cell/2+2.5, Level=20 } };
                var floor=K(0,0);
                var wall=K(0,0,HomeShape.Ground,HomeShape.South);
                home.Parts[floor]=new HomePart(floor,HomeKind.FieldFloor);
                home.Parts[wall]=new HomePart(wall,HomeKind.FieldWall);
                ledger.Adopt(home,new Hill());
                Check(!home.KeepsClear(east,north,.05f),"rock may stand outside a wall");
                home.Parts[wall]=new HomePart(wall,HomeKind.FieldDoor);
                HomeLedger.Settle(home);
                Check(home.KeepsClear(east,north,.05f) && !OceanWorld.OverlapsRock(0,east,north,.05f),"no rock grows across a door");
                Check(home.KeepsClear(home.Anchor.East,home.Anchor.North,.05f),"no rock grows through a floor");
            }
            finally { Homes.Ledger=last; }
        }

        static void ListenerRocks()
        {
            using var crew=new CrewSession(null);
            var ledger=new HomeLedger();
            var world=new CrewHomes.ServerWorld(crew,ledger);
            var press=new HomeFitting { Kind=HomeKind.Press, Mount=HomeMount.Ground };
            var pad=new HomeFitting { Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            var site=new HomeSite();
            void Expect(HomeRefusal expected)
            {
                Check(world.Blocked(site,K(0,0),HomeKind.Deck)==expected,$"listener ground deck: {expected}");
                Check(world.Standing(site,press)==expected,$"listener press: {expected}");
                Check(world.Paves(site,pad,new PadWork())==expected,$"listener pad: {expected}");
            }

            try
            {
                OceanWorld.World=0;
                ReliefMap.Use(2);
                var berth=LandingSite.Find(1);
                // Dry outcrop verified against streamed tiles by Relief/RockChecks.
                site.Anchor=new HomeAnchor { East=-15125.347160339355, North=3683.2458724975586 };
                Expect(HomeRefusal.Rock);
                Check(world.Blocked(site,K(0,0,HomeShape.Ground+1),HomeKind.Deck)==HomeRefusal.None,"listener allows the deck above a rock");
                DoorRock(site.Anchor);
                site.Anchor=new HomeAnchor { East=berth.East, North=berth.North };
                Expect(HomeRefusal.None);

                var other=ledger.Create(site.Anchor,1);
                other.Anchor.Heading=37;
                ledger.Adopt(other,new Hill());
                var wall=K(0,0,HomeShape.Ground,HomeShape.West);
                other.Parts[wall]=new HomePart(wall,HomeKind.Wall,0);
                pad.Yaw=3;
                Check(world.Paves(site,pad,new PadWork())==HomeRefusal.Room,"a neighbouring wall crosses the turned pad");
                other.Parts[wall]=new HomePart(wall,HomeKind.Wall,HomePart.Frame);
                Check(world.Paves(site,pad,new PadWork())==HomeRefusal.None,"an empty wall frame lets the pad through");
                other.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.Locker };
                Check(world.Standing(site,press)==HomeRefusal.Room,"the neighbour's locker blocks the press");
                other.Anchor.Level+=4;
                Check(world.Standing(site,press)==HomeRefusal.None,"a locker upstairs leaves room for the press");
                ledger.Drop(other);

                var slope=HomeField.PadClearance(new HomeFitting { Kind=HomeKind.Pad, State=PadWork.Edge, Yaw=6 },
                    new PadWork { LeanZ=1000 });
                Check(HomeClearance.Trunk(slope,new(-2,0),-1,.15f,.1f) &&
                    !HomeClearance.Trunk(slope,new(2,0),-1,.15f,.1f) &&
                    !HomeClearance.Trunk(slope,new(0,2),0,5,.1f),"only the low end of a turned half pad catches a stump");

                berth=LandingSite.Find(160);
                var trees=new List<FloraField.StandingTrunk>();
                FloraField.SolidTrunks(0,berth.East,berth.North,100,crew.Flora,OceanWorld.OverlapsRock,trees);
                Check(trees.Count>0,"standing trees near the Vesper landing");
                var tree=trees[0];
                site.Anchor=new HomeAnchor { East=tree.East, North=tree.North, Level=tree.Root+.2f, Heading=37 };
                Check(world.Standing(site,press)==HomeRefusal.Tree,"a standing trunk blocks the press");
                site.Anchor.Level=tree.Top+1;
                Check(world.Standing(site,press)==HomeRefusal.None,"the same press clears the treetop");

                // Ochre sites from Relief/RockChecks, with Vesper still active.
                site.Anchor=new HomeAnchor { World=OceanWorld.Ochre, East=424718, North=135822.42681694031 };
                Check(world.Blocked(site,K(0,0),HomeKind.Deck)==HomeRefusal.Rock,"listener refuses deck on Ochre rock");
                site.Anchor=new HomeAnchor { World=OceanWorld.Ochre, East=424768, North=136000 };
                Check(world.Blocked(site,K(0,0),HomeKind.Deck)==HomeRefusal.None,"listener allows deck on clear Ochre ground");
                Check(OceanWorld.World==0,"listener keeps Vesper active");
            }
            finally { GroundLedger.Release(); ReliefMap.Use(0); }
        }

        static void ArrayCargo()
        {
            HomeParts.Load();
            var parts=new List<(HomeParts.Part part,Matrix4x4 pose)>();
            HomeArray.Pose(0,0,0,default,parts);
            var size=HomeArray.CargoSize;
            var load=new Bounds(Vector3.up*(size.y/2),size);
            var measured=new Bounds(load.center,Vector3.zero);
            foreach(var (part,pose) in parts)
                for(int level=0;level<HomeParts.Levels;level++)
                {
                    var box=HomeParts.Of(part,level).bounds;
                    var travel=HomeArray.CargoPose*pose;
                    for(int i=0;i<8;i++)
                    {
                        var corner=new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                        measured.Encapsulate(travel.MultiplyPoint3x4(box.center+Vector3.Scale(box.extents,corner)));
                    }
                }
            Debug.Log($"HOME folded array in hold axes {measured.min:F4} to {measured.max:F4}");
            Quiet(measured.size.sqrMagnitude>0 && load.Contains(measured.min) && load.Contains(measured.max),"folded array inside cargo bounds");
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_TEST_FLEET")!="1") return;
            var hold=ShipType.Dray.Garage;
            // Centreline lift over the bridge plate, allowing 6 cm for a lifting eye and 6 cm under the load.
            float top=size.y+.06f;
            Quiet(top+.06f<=DrayCrane.Seat && top<DrayRamp.Opening.y && load.extents.x<DrayRamp.Opening.x,
                "array clears the open stern below the hook");
            Quiet(DrayCrane.Least.y+load.extents.z<hold.Hinge.z && DrayCrane.Least.y-load.extents.z>hold.Tip(1,0).z,
                "array fits on the level ramp under the hook");
            Check(hold.Room.Contains(load.min) && hold.Room.Contains(load.max) && ShipType.Dray.LoadKg>=900,
                "empty Dray holds one folded 900 kg array at deck centre");
        }

        static void ArrayTransfer()
        {
            const HomeKind array=HomeKind.SolarArray;
            var hill=new Hill();
            var ledger=Started(hill,out var site);
            int deck=site.StandingKg;
            var pack=new ItemStore(ItemStore.Pack);
            var ship=new ItemStore(ItemStore.Ship);
            var price=HomeCost.Of(array);
            ledger.Provision(0,price.Blocks);
            Quiet(HomeLedger.Shift(pack,ship,price)==0,"supply array bars");
            var spot=new HomeFitting { Kind=array, Mount=HomeMount.Ground };
            spot.Set(new Vector3(14,-.4f,0),0);
            void Mass(string step)
            {
                int kg=ledger.Stock(0)+site.Stock+HomeLedger.Bars(pack,ship).Kg+site.StandingKg-deck;
                if(hill.Load.Where!=SolarPallet.Place.None) kg+=(int)ShipCargo.ArrayLift.Dry;
                Quiet(kg*1000==900000 && hill.Load.Valid,$"{step} left {kg} kg");
            }
            HomeEdit Guest(HomeAction action)
            {
                bool put=action==HomeAction.PackArray;
                var edit=new HomeEdit { Action=action, Site=site.Id, Revision=site.Revision, Kind=put?HomeKind.None:array,
                    Found=put?array:HomeKind.None, Fitting=(ushort)(put?1:0), Spot=put?default:spot };
                using var reader=new BinaryReader(new MemoryStream(CrewHomes.Encode(edit)));
                reader.ReadByte();
                Quiet(CrewHomes.Decode(reader,out var decoded),"array guest request");
                decoded.Peer=2;
                return decoded;
            }
            HomeRefusal Ask(HomeEdit edit) => ledger.Commit(edit,hill,out _,pack,carry:false);
            Mass("materials");
            Quiet(ledger.Commit(new HomeEdit { Site=site.Id, Kind=array, Spot=spot },hill,out _,pack,ship)==HomeRefusal.None,"assemble array");
            Mass("assembly");
            Quiet(Ask(Guest(HomeAction.PackArray))==HomeRefusal.Changed,"extended array stays");
            Quiet(Do(ledger,hill,site,HomeKind.None,0,action:HomeAction.SetState,fitting:1)==HomeRefusal.None,"fold array");
            var load=Guest(HomeAction.PackArray);
            hill.RampPeer=3;
            Quiet(Ask(load)==HomeRefusal.SolarRamp && site.Fittings[1].Folded,"cannot pack onto a different ramp");
            hill.RampPeer=2;
            hill.BlockedRamp=true;
            Quiet(Ask(load)==HomeRefusal.SolarRamp && site.Fittings[1].Folded,"occupied ramp");
            Mass("blocked");
            hill.BlockedRamp=false;
            Quiet(Ask(load)==HomeRefusal.None && Ask(load)==HomeRefusal.Changed,"lost packing receipt");
            Mass("packed");
            hill.Load=new SolarPallet { Where=SolarPallet.Place.Deck, Foot=new(0,VehicleHold.Hauler.Deck,-6.75f) };
            Quiet(Ask(Guest(HomeAction.DeployArray))==HomeRefusal.SolarRamp,"cannot take from deck");
            Mass("depart");
            var vessel=JsonUtility.FromJson<VesselRecord>(JsonUtility.ToJson(new VesselRecord { Present=true, Solar=hill.Load }));
            hill.Load=vessel.Solar;
            var saved=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(ledger,0)));
            ledger=new HomeLedger();
            HomeRecord.Restore(saved,ledger,0,hill);
            site=ledger.Sites[0];
            Mass("restore");
            hill.Load=new SolarPallet { Where=SolarPallet.Place.Ramp, Foot=new(0,0,-11.4f) };
            var deploy=Guest(HomeAction.DeployArray);
            hill.RampPeer=3;
            Quiet(Ask(deploy)==HomeRefusal.SolarRamp && hill.Load.Where==SolarPallet.Place.Ramp,"cannot deploy from a different ramp");
            hill.RampPeer=2;
            hill.Boots=spot.Position;
            Quiet(Ask(deploy)==HomeRefusal.Occupied && hill.Load.Where==SolarPallet.Place.Ramp,"blocked delivery");
            hill.Boots=null;
            Quiet(Ask(deploy)==HomeRefusal.None && !site.Fittings[1].Folded && Ask(deploy)==HomeRefusal.Changed,"lost deployment receipt");
            Mass("deploy");
            Quiet(Do(ledger,hill,site,HomeKind.None,0,action:HomeAction.SetState,fitting:1)==HomeRefusal.None &&
                Ask(Guest(HomeAction.PackArray))==HomeRefusal.None,"recover folded array");
            Mass("recover");
            Quiet(Ask(Guest(HomeAction.DeployArray))==HomeRefusal.None &&
                ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Fitting=1, Found=array },hill,out _,pack,ship)==HomeRefusal.None,"dismantle array");
            Mass("dismantle");
            Check(HomeLedger.Bars(pack,ship).Kg==price.Kg-price.Blocks && ledger.Stock(0)==price.Blocks,"array keeps 900000 g through guest transfers and returns parts once");
        }

        static void Addresses()
        {
            var seen=new HashSet<ushort>();
            for(int s=0;s<8;s++) for(int z=0;z<32;z++) for(int x=0;x<32;x++) for(int slot=0;slot<3;slot++)
            {
                ushort key=HomeShape.Key(x,z,s,slot);
                Quiet(seen.Add(key) && HomeShape.X(key)==x && HomeShape.Z(key)==z && HomeShape.Storey(key)==s && HomeShape.Slot(key)==slot && key<0x8000,"one key for each face");
            }
            Check(!HomeShape.Legal(HomeShape.Key(31,4,2,HomeShape.Floor)) && HomeShape.Legal(HomeShape.Key(31,4,2,HomeShape.West)) && HomeShape.Legal(HomeShape.Origin),
                "every face has one address and the last row only holds walls");
            var site=new HomeSite { Anchor=new HomeAnchor { East=1000, North=-400, Heading=35, Level=9 } };
            var p=new Vector3(7.5f,0,-12);
            site.Plan(p,out double e,out double n);
            var back=site.Local(e,n);
            var turned=Quaternion.Euler(0,35,0)*p;
            Check(Mathf.Abs(back.x-p.x)<.001f && Mathf.Abs(back.y-p.z)<.001f && Math.Abs(e-1000-turned.x)<.001 && Math.Abs(n+400-turned.z)<.001,
                "a point goes to the planet and back, turned as Unity turns it");
            site.Anchor.North=Math.PI*OceanWorld.Radius-1;
            site.Plan(new Vector3(0,0,9),out e,out n);
            Check(Math.Abs(n)<=Math.PI*OceanWorld.Radius && site.Local(e,n).magnitude<13,"a home lies across the date line");
            foreach(HomeKind kind in Enum.GetValues(typeof(HomeKind)))
            {
                if(kind==HomeKind.None) continue;
                int kg=HomeShape.Kg(kind);
                Quiet(HomeShape.Name(kind).Length>0,$"{kind} needs a name");
                if(kind is HomeKind.Pad or HomeKind.DrayOutline)
                    Quiet(kg==0,$"{kind} must weigh 0 kg. Pads are paid plate by plate and the Dray outline is free");
                else Quiet(kg>0,$"{kind} needs a positive weight");
            }
            int home=4*60+4*40+8*0+(2*4-3)*35+45+2*40+30+5+2*3+15;
            Check(home==756,"the home on the plan weighs 756 kg");
            var fitting=new HomeFitting { Id=7, Kind=HomeKind.Lamp, State=1, Mount=HomeMount.Wall };
            fitting.Set(new Vector3(-1.45f,2.2f,40.05f),-90);
            var bytes=new byte[HomeCode.FittingBytes];
            HomeCode.Write(bytes,fitting);
            Check(HomeCode.Read(bytes,out var read) && read.Equals(fitting) && read.Yaw==18 && (read.Position-new Vector3(-1.45f,2.2f,40.05f)).magnitude<.001f,
                "a fitting keeps its place in twelve bytes");
            Check(HomeShape.Host(read,out var wall)==false || HomeShape.Slot(wall)!=HomeShape.Floor,"a wall fitting hangs on a wall");
            read.Set(new Vector3(-1.45f,2.2f,0),90);
            Check(HomeShape.Host(read,out wall) && wall==K(0,0,2,HomeShape.West),"the west wall of the first cell carries a lamp that looks east");
        }

        static void Bearing()
        {
            var parts=new Dictionary<ushort,HomePart>();
            var bearing=new Dictionary<ushort,int>();
            void Put(ushort key,HomeKind kind) => parts[key]=new HomePart(key,kind);
            // Two walls, six cells apart, on ground of their own.
            bool Hall(int cells)
            {
                parts.Clear();
                Put(K(-1,0),HomeKind.Deck);
                Put(K(cells,0),HomeKind.Deck);
                Put(K(0,0,2,HomeShape.West),HomeKind.Wall);
                Put(K(cells,0,2,HomeShape.West),HomeKind.Wall);
                for(int i=0;i<cells;i++) Put(K(i,0,3),HomeKind.Roof);
                HomeShape.Support(parts,key=>key==K(-1,0) || key==K(cells,0),bearing);
                for(int i=0;i<cells;i++) if(!bearing.ContainsKey(K(i,0,3))) return false;
                return true;
            }
            Check(Hall(6) && !Hall(7),"six cells of roof hold between two walls and seven do not");
            parts.Clear();
            Put(K(0,0),HomeKind.Deck);
            for(int i=1;i<=4;i++) Put(K(i,0),HomeKind.Deck);
            HomeShape.Support(parts,key=>key==K(0,0),bearing);
            Check(bearing[K(2,0)]==1 && !bearing.ContainsKey(K(3,0)),"a deck reaches two cells past its legs");
            Put(K(0,0,2,HomeShape.South),HomeKind.Steps);
            Put(K(0,0,3),HomeKind.Roof);
            HomeShape.Support(parts,key=>key==K(0,0),bearing);
            Check(!bearing.ContainsKey(K(0,0,3)),"steps carry no roof");
            Put(K(0,0,2,HomeShape.South),HomeKind.Window);
            HomeShape.Support(parts,key=>key==K(0,0),bearing);
            Check(bearing[K(0,0,3)]==3,"a window carries one");
            // Legs do not pass through a lower room.
            Put(K(0,0,4),HomeKind.Deck);
            HomeShape.Support(parts,key=>true,bearing);
            Check(!bearing.ContainsKey(K(0,0,4)),"legs do not go through a lower roof");
        }

        // A box of w by d cells, h storeys high, open at the storeys between.
        static Dictionary<ushort,HomePart> Box(int w,int d,int h=1)
        {
            var parts=new Dictionary<ushort,HomePart>();
            void Put(ushort key,HomeKind kind) => parts[key]=new HomePart(key,kind);
            for(int x=0;x<w;x++) for(int z=0;z<d;z++)
            {
                Put(K(x,z),HomeKind.Deck);
                Put(K(x,z,2+h),HomeKind.Roof);
                for(int s=0;s<h;s++)
                {
                    if(x==0) Put(K(0,z,2+s,HomeShape.West),HomeKind.Wall);
                    if(x==w-1) Put(K(w,z,2+s,HomeShape.West),HomeKind.Wall);
                    if(z==0) Put(K(x,0,2+s,HomeShape.South),HomeKind.Wall);
                    if(z==d-1) Put(K(x,d,2+s,HomeShape.South),HomeKind.Wall);
                }
            }
            return parts;
        }

        static void DoorRims()
        {
            var hill=new Hill();
            var ledger=Started(hill,out var site);
            ushort front=K(0,0,2,HomeShape.South), between=K(1,0,2,HomeShape.West);
            var plan=Box(2,1);
            plan[front]=new HomePart(front,HomeKind.Door);
            plan[between]=new HomePart(between,HomeKind.Door);
            for(int t=0;t<9;t++) foreach(var p in plan.Values) if(!site.Parts.ContainsKey(p.Key)) Do(ledger,hill,site,p.Kind,p.Key);
            Check(site.Parts.Count==plan.Count && site.Rooms.Count==2,"two rooms with a door between them");
            Check(site.Rimmed(site.Parts[front]) && !site.Rimmed(site.Parts[between]),"only the door into the open has a raised frame");
            Check(!site.Rimmed(new HomePart(front,HomeKind.Door,HomePart.Frame)) && !site.Rimmed(new HomePart(front,HomeKind.Door,HomePart.Flipped)),
                "neither a bare frame nor a door that faces inwards has one");
            HomeRefusal Hang(float x,float y) => Fit(ledger,hill,site,HomeKind.Lamp,new Vector3(x,y,-1.55f),180,HomeMount.Wall);
            Check(Hang(1,2)==HomeRefusal.Loose && Hang(0,2.4f)==HomeRefusal.Loose,"no lamp goes into the raised frame");
            Check(Hang(1.25f,2)==HomeRefusal.None && site.Rimmed(site.Parts[front]),"a lamp beside it fits");
            var old=new HomeFitting { Id=99, Kind=HomeKind.Lamp, Mount=HomeMount.Wall };
            old.Set(new Vector3(0,2.4f,-1.55f),180);
            site.Fittings[old.Id]=old;
            Check(!site.Rimmed(site.Parts[front]),"a lamp from an older save stays in sight");
        }

        static List<HomeShape.Room> Rooms(Dictionary<ushort,HomePart> parts,out Dictionary<ushort,HomeShape.Room> cells)
        {
            var rooms=new List<HomeShape.Room>();
            HomeShape.Rooms(parts,rooms,cells=new());
            return rooms;
        }

        static void Rooms()
        {
            var parts=Box(2,2);
            var rooms=Rooms(parts,out var cells);
            Check(rooms.Count==1 && rooms[0].Cells.Count==4 && rooms[0].Id==K(0,0) && cells.Count==4,"four closed cells make one room, named after its lowest cell");
            foreach(var key in new List<ushort>(parts.Keys))
            {
                var part=parts[key];
                parts.Remove(key);
                Quiet(Rooms(parts,out _).Count==0,"a room with one panel missing is open");
                parts[key]=part;
            }
            Check(true,"any one missing panel opens the room, the floor included");
            parts[K(0,0,2,HomeShape.South)]=new HomePart(K(0,0,2,HomeShape.South),HomeKind.Door);
            Check(Rooms(parts,out _).Count==1,"a door closes a room");
            parts[K(0,0,2,HomeShape.South)]=new HomePart(K(0,0,2,HomeShape.South),HomeKind.Steps);
            Check(Rooms(parts,out _).Count==0,"steps do not");
            parts=Box(2,1);
            parts[K(1,0,2,HomeShape.West)]=new HomePart(K(1,0,2,HomeShape.West),HomeKind.Door);
            rooms=Rooms(parts,out _);
            Check(rooms.Count==2 && rooms[1].Id==K(1,0),"a door inside parts an airlock from the room behind it");
            Check(Rooms(Box(2,2,2),out _)[0].Cells.Count==8,"a hall two storeys high is one room");
            var far=new Dictionary<ushort,HomePart>();
            foreach(var p in Box(1,1).Values) far[(ushort)(p.Key+15*33)]=new HomePart((ushort)(p.Key+15*33-0),p.Kind);
            Check(Rooms(Box(31-HomeShape.First,1),out _).Count==1,"a room can reach the last cell of the lattice");
        }

        static void Slopes()
        {
            var hill=new Hill();
            foreach(int degrees in new[]{0,10,20,30,40,60})
            {
                hill.Slope=Mathf.Tan(degrees*Mathf.Deg2Rad);
                var draft=new HomeSite { Anchor=Anchor() };
                HomeLedger.Relief(draft,HomeShape.Origin,hill,out float low,out float high);
                draft.Anchor.Level=high+HomeShape.LowLeg+.01f;
                var ledger=new HomeLedger();
                ledger.Provision(0);
                var edit=new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Deck, Key=HomeShape.Origin, Anchor=draft.Anchor };
                var answer=ledger.Commit(edit,hill,out var site);
                if(degrees<=40)
                    Check(answer==HomeRefusal.None && HomeLedger.Grounded(site,HomeShape.Origin,hill) && high<site.Anchor.Level-.1f && site.Anchor.Level-low<HomeShape.HighLeg,
                        $"a deck stands clear of a slope of {degrees} degrees on legs of {site.Anchor.Level-low:F2} m at most");
                else Check(answer==HomeRefusal.Steep,$"a slope of {degrees} degrees is refused in words");
            }
            hill.Slope=0;
            hill.Hump=1;
            var humped=new HomeLedger();
            humped.Provision(0);
            Check(humped.Commit(new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Deck, Key=HomeShape.Origin, Anchor=Anchor(20.5f) },hill,out _)==HomeRefusal.GroundHigh,
                "a hump under the middle of a deck is not built over");
        }

        static void Refusals()
        {
            var hill=new Hill();
            var ledger=Started(hill,out var site,240);
            Check(ledger.Stock(0)==180 && site.StandingKg==60,"the deck is paid from the ship");
            Check(Do(ledger,hill,site,HomeKind.Roof,K(0,0,3))==HomeRefusal.Loose,"a roof needs a wall");
            Check(Do(ledger,hill,site,HomeKind.Wall,K(4,4,2,HomeShape.West))==HomeRefusal.Loose,"a wall needs a floor");
            Check(Do(ledger,hill,site,HomeKind.Wall,K(0,0,2,HomeShape.West))==HomeRefusal.None && Do(ledger,hill,site,HomeKind.Roof,K(0,0,3))==HomeRefusal.None,"both go up in order");
            Check(Do(ledger,hill,site,HomeKind.None,K(0,0,2,HomeShape.West),0,HomeAction.Remove)==HomeRefusal.Bearing &&
                Do(ledger,hill,site,HomeKind.None,K(0,0),0,HomeAction.Remove)==HomeRefusal.Bearing && site.Parts.Count==3,"what carries something stays");
            hill.Tree=K(1,0);
            Check(Do(ledger,hill,site,HomeKind.Deck,K(1,0))==HomeRefusal.Tree,"a tree is named");
            hill.Tree=0;
            Check(Do(ledger,hill,site,HomeKind.Deck,K(1,0))==HomeRefusal.None && Do(ledger,hill,site,HomeKind.Deck,K(2,0))==HomeRefusal.Stock,"an empty store refuses the next deck");
            int stock=ledger.Stock(0);
            Check(Do(ledger,hill,site,HomeKind.Window,K(0,0,2,HomeShape.West))==HomeRefusal.None && ledger.Stock(0)==stock-5,"changing a wall for a window costs the difference");
            hill.Near=false;
            Check(Do(ledger,hill,site,HomeKind.None,K(0,0,3),0,HomeAction.Remove)==HomeRefusal.None && site.Stock==40 && ledger.Stock(0)==stock-5,"far from the ship a refund stays with the home");
            hill.Near=true;
            // Two pilots ask for one face at the same moment.
            int seen=site.Revision;
            HomeEdit Ask(int peer) => new() { Action=HomeAction.Place, Peer=peer, Site=site.Id, Revision=seen, Key=K(0,0,2,HomeShape.South), Kind=HomeKind.Wall };
            ledger.Provision(1);
            Check(ledger.Commit(Ask(0),hill,out _)==HomeRefusal.None && ledger.Commit(Ask(1),hill,out _)==HomeRefusal.Changed && ledger.Stock(1)==HomeLedger.Issued,
                "two asks for one face give one part and one refusal");
            var beside=Ask(1);
            beside.Key=K(1,0,2,HomeShape.South);
            Check(ledger.Commit(beside,hill,out _)==HomeRefusal.None,"an ask for another face still goes through");
            hill.Friends=false;
            Check(Do(ledger,hill,site,HomeKind.Wall,K(0,1,2,HomeShape.South),0,HomeAction.Place,1)==HomeRefusal.Owner,"a stranger builds nothing here");
            var close=new HomeEdit { Action=HomeAction.Place, Peer=1, Kind=HomeKind.Deck, Key=HomeShape.Origin, Anchor=new HomeAnchor { East=12, Level=20.4f, Heading=30 } };
            Check(ledger.Commit(close,hill,out _)==HomeRefusal.Owner,"nor within ten metres");
            close.Anchor.East=40;
            Check(ledger.Commit(close,hill,out _)==HomeRefusal.None,"but beyond that");
            hill.Friends=true;
            var turned=new HomeEdit { Action=HomeAction.Place, Peer=0, Kind=HomeKind.Deck, Key=HomeShape.Origin, Anchor=new HomeAnchor { East=1, North=3.4, Level=20.4f, Heading=45 } };
            ledger.Provision(0);
            Check(ledger.Commit(turned,hill,out _)==HomeRefusal.Room,"two lattices never pass through each other");
            turned.Anchor.North=9;
            Check(ledger.Commit(turned,hill,out _)==HomeRefusal.None,"they stand side by side at any angle");
            // Fittings.
            var lamp=new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=HomeKind.Locker, Spot=new HomeFitting { Mount=HomeMount.Floor } };
            Check(ledger.Commit(lamp,hill,out _)==HomeRefusal.None && ledger.Commit(lamp,hill,out _)==HomeRefusal.Room,"two lockers do not share a spot");
            Check(Do(ledger,hill,site,HomeKind.None,K(1,0),0,HomeAction.Remove)==HomeRefusal.Bearing,"walls hold their deck");
            site.Lockers[1].Add(Tool.Kit);
            Check(Do(ledger,hill,site,HomeKind.None,0,0,HomeAction.Remove,0,1,HomeKind.Locker)==HomeRefusal.LockerFull,"a full locker stays");
            site.Lockers[1].Take(Tool.Kit);
            Check(Do(ledger,hill,site,HomeKind.None,0,0,HomeAction.Remove,0,1,HomeKind.Locker)==HomeRefusal.None && site.Lockers.Count==0,"an empty one goes");
            for(byte why=1;why<=(byte)HomeRefusal.Framed;why++) Quiet(HomeLedger.Explain((HomeRefusal)why).Length>0,"every refusal has a sentence");
            Check(HomeLedger.Clean("  Low  Harbour\u2014 3'<b>") == "Low Harbour 3'b" && HomeLedger.Clean(new string('a',60)).Length==HomeSite.NameLimit,"names keep to letters that every font has");
        }

        static void Kits()
        {
            var hill=new Hill();
            var ledger=new HomeLedger();
            ledger.Provision(0,100);
            var ask=new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Anchor=Anchor(), Amount=2|1<<2, Kind=HomeKind.FieldFloor };
            Check(ledger.Commit(ask,hill,out var site)==HomeRefusal.None && site.Parts.Count==6 && site.Rooms.Count==1 && ledger.Stock(0)==100 && site.StandingKg==30,
                "one click closes a room of six panels and costs no stock");
            Check(site.Parts[K(0,0,2,HomeShape.South)].Kind==HomeKind.FieldDoor,"its door is on the side that was asked for");
            Check(HomeLedger.Kit(HomeShape.Origin,2,1)[1].Key==K(1,0,2,HomeShape.West),"the windward wall follows the floor");
            Check(HomeLedger.Whole(site,K(0,0,3),out var cell) && cell==HomeShape.Origin,"it knows itself as a kit from any panel");
            Check(Do(ledger,hill,site,HomeKind.None,K(0,0,3),0,HomeAction.Fold)==HomeRefusal.None && ledger.Sites.Count==0 && ledger.Stock(0)==100,"and folds again without a trace");
            ledger.Commit(ask,hill,out site);
            Check(Do(ledger,hill,site,HomeKind.Wall,K(0,0,2,HomeShape.West))==HomeRefusal.None && ledger.Stock(0)==69 && site.Rooms.Count==1 &&
                Do(ledger,hill,site,HomeKind.None,K(0,0,3),0,HomeAction.Fold)==HomeRefusal.Changed,"a hard wall takes the place of cloth and the kit is a home from then on");
            ledger.Commit(ask,hill,out var second);
            hill.Tree=(ushort)(HomeShape.Origin+(1<<10));
            ask.Anchor.East=300;
            int before=ledger.Sites.Count;
            Check(ledger.Commit(ask,hill,out _)==HomeRefusal.Tree && ledger.Sites.Count==before,"a kit goes up whole or not at all");
        }

        static readonly HomeKind[] Kinds={ HomeKind.Deck, HomeKind.Wall, HomeKind.Window, HomeKind.Door, HomeKind.Roof, HomeKind.Steps,
            HomeKind.FieldFloor, HomeKind.FieldWall, HomeKind.FieldRoof, HomeKind.FieldDoor, HomeKind.Lamp, HomeKind.Locker, HomeKind.AirUnit, HomeKind.Panel,
            HomeKind.Solar, HomeKind.Turbine, HomeKind.Battery, HomeKind.PowerPost, HomeKind.Dock };

        static void Edits()
        {
            var hill=new Hill { Slope=.05f };
            var ledger=new HomeLedger();
            var random=new System.Random(20026);
            ledger.Provision(0,2600);
            ledger.Provision(1,1500);
            int kits=3, applied=0;
            int Total()
            {
                int kg=ledger.Stock(0)+ledger.Stock(1)+kits*Items.KitKg;
                foreach(var s in ledger.Sites) kg+=s.Stock+s.StandingKg;
                return kg;
            }
            int law=Total();
            var bearing=new Dictionary<ushort,int>();
            var rooms=new List<HomeShape.Room>();
            var cells=new Dictionary<ushort,HomeShape.Room>();
            // Five kinds more than before there was power, so more tries for as many hits.
            for(int i=0;i<16000;i++)
            {
                hill.Near=random.Next(4)!=0;
                var site=ledger.Sites.Count>0 && random.Next(40)!=0?ledger.Sites[random.Next(ledger.Sites.Count)]:null;
                var kind=Kinds[random.Next(Kinds.Length)];
                ushort key=HomeShape.Key(14+random.Next(5),14+random.Next(5),2+random.Next(3),HomeShape.Upright(kind)?1+random.Next(2):0);
                var edit=new HomeEdit { Action=(HomeAction)random.Next(8), Peer=random.Next(2), Site=site?.Id??0, Revision=site?.Revision??0, Key=key, Kind=kind,
                    State=(byte)random.Next(4), Amount=random.Next(-300,300), Name="Home "+i,
                    Anchor=new HomeAnchor { East=random.Next(-80,80), North=random.Next(-80,80), Level=24.6f, Heading=random.Next(72)*5 } };
                // Aim removals and moves at what stands, or most would miss.
                if(site!=null && edit.Action is HomeAction.Remove or HomeAction.Move or HomeAction.Fold)
                {
                    if(site.Fittings.Count>0 && random.Next(3)==0)
                    {
                        var all=new List<HomeFitting>(site.Fittings.Values);
                        var f=all[random.Next(all.Count)];
                        (edit.Fitting,edit.Found,edit.Kind)=(f.Id,f.Kind,f.Kind);
                    }
                    else if(site.Parts.Count>0)
                    {
                        var all=new List<HomePart>(site.Parts.Values);
                        var p=all[random.Next(all.Count)];
                        if(edit.Action==HomeAction.Move) (edit.From,edit.Kind)=(p.Key,p.Kind);
                        else edit.Key=p.Key;
                    }
                }
                if(edit.Site==0) edit.Key=HomeShape.Origin;
                if(edit.Action==HomeAction.Bundle) { edit.Amount=random.Next(16); if(kits==0) continue; }
                edit.Spot=new HomeFitting { Kind=kind, Mount=(HomeMount)random.Next(4) };
                edit.Spot.Set(new Vector3(random.Next(-60,60)*.1f,random.Next(3)*3+(random.Next(2)==0?0:1.5f),random.Next(-60,60)*.1f),random.Next(24)*15);
                if(ledger.Commit(edit,hill,out var changed)==HomeRefusal.None)
                {
                    applied++;
                    if(edit.Action==HomeAction.Bundle) kits--;
                    if(edit.Action==HomeAction.Fold) kits++;
                    Quiet(changed.Stock>=0 && ledger.Stock(0)>=0 && ledger.Stock(1)>=0,"no stock below zero");
                    HomeShape.Support(changed.Parts,k=>HomeLedger.Grounded(changed,k,hill),bearing);
                    foreach(var part in changed.Parts.Keys) Quiet(bearing.ContainsKey(part),$"part {part} floats after {edit.Action} {edit.Kind}");
                }
                if(random.Next(300)==0 && ledger.Crates(0,0,1,hill,out _)==HomeRefusal.None) kits++;
                Quiet(Total()==law,$"stock law broken by {edit.Action} {edit.Kind} at edit {i}, {Total()} for {law}");
            }
            Check(applied>1500,$"16,000 random edits, {applied} of them valid, kept every kilogram and left nothing floating");
        }

        static void Order()
        {
            // The same parts in any order of building give the same answer.
            var hill=new Hill();
            var plan=new List<(ushort key,HomeKind kind)>();
            foreach(var p in Box(3,2,2)) plan.Add((p.Key,p.Value.Kind));
            plan.Add((K(1,0,3),HomeKind.Deck));
            string first=null;
            for(int run=0;run<12;run++)
            {
                var random=new System.Random(run);
                var ledger=Started(hill,out var site);
                var left=new List<(ushort key,HomeKind kind)>(plan);
                left.RemoveAll(p=>p.key==HomeShape.Origin);
                for(int tries=0;left.Count>0 && tries<20000;tries++)
                {
                    int i=random.Next(left.Count);
                    if(Do(ledger,hill,site,left[i].kind,left[i].key)==HomeRefusal.None) left.RemoveAt(i);
                }
                Quiet(left.Count==0,$"a plan can be built in any order, {left.Count} parts left");
                var text=new System.Text.StringBuilder();
                var keys=new List<ushort>(site.Bearing.Keys);
                keys.Sort();
                foreach(var key in keys) text.Append(key).Append('=').Append(site.Bearing[key]).Append(' ');
                foreach(var room in site.Rooms) text.Append(room.Id).Append(':').Append(string.Join(",",room.Cells)).Append(' ');
                first??=text.ToString();
                Quiet(first==text.ToString(),"support and rooms depend on the order of building");
                while(site.Parts.Count>0)
                {
                    int before=site.Parts.Count;
                    foreach(var key in new List<ushort>(site.Parts.Keys)) Do(ledger,hill,site,HomeKind.None,key,0,HomeAction.Remove);
                    Quiet(site.Parts.Count<before,"a home can be taken down to the last deck");
                }
                Quiet(ledger.Stock(0)==1000000 && ledger.Sites.Count==0,"and all of it comes back");
            }
            Check(true,"twelve orders of building give equal support and rooms, and every kilogram comes back");
        }

        static void Founders()
        {
            var site=new HomeSite { Anchor=Anchor() };
            foreach(var part in Box(3,1)) site.Parts.Add(part.Key,part.Value);
            HomeLedger.Settle(site);
            var gas=site.Air.Rooms[0];
            var mouth=K(0,0);
            var tray=K(1,0);
            (Condition,Fault) Read() => CellarerRoom.Read(site,mouth,tray);
            Quiet(CellarerRoom.Read(site,mouth,mouth).State==Condition.Unsupported &&
                  CellarerRoom.Read(site,mouth,K(2,0)).State==Condition.Unsupported,"adjacent Cellarer bed cells required");
            gas.Exposed=true;
            gas.Pressure=55;
            gas.Oxygen=15;
            gas.Celsius=26;
            Check(Read()==(Condition.Suffers,Fault.Oxygen),"low oxygen overrides a seal warning and marginal pressure");
            gas.Oxygen=25;
            gas.Pressure=60;
            Quiet(Read()==(Condition.Copes,Fault.Oxygen),"filtered reserve is a percentage");
            gas.Oxygen=100;
            Quiet(Read()==(Condition.Copes,Fault.Seal),"open shelter pauses breeding");
            gas.Exposed=false;
            gas.Celsius=17;
            Quiet(Read()==(Condition.Copes,Fault.Temperature),"five cold degrees are tolerable");
            gas.Celsius=33.1;
            Quiet(Read()==(Condition.Suffers,Fault.Temperature),"overheated nursery");
            gas.Celsius=22;
            Quiet(Read()==(Condition.Fine,Fault.None),"lower edge of the nursery band");
            gas.Celsius=28;
            gas.Pressure=105;
            Quiet(Read()==(Condition.Fine,Fault.None),"upper edge of the nursery band");
            var sand=new HomeFitting { Id=1, Kind=HomeKind.SandBed };
            sand.Set(HomeShape.Centre(mouth),0);
            site.Fittings.Add(1,sand);
            NurseryFault Preview()
            {
                KeeperNursery.Preview(site,sand,out var cause);
                return cause;
            }
            Quiet(Preview()==NurseryFault.Space,"one bed cannot hold a pair");
            var second=new HomeFitting { Id=2, Kind=HomeKind.SandBed };
            second.Set(HomeShape.Centre(tray),0);
            site.Fittings.Add(2,second);
            gas.Celsius=16;
            Quiet(Preview()==NurseryFault.Room,"show measured room heat before missing sand");
            gas.Celsius=28;
            Quiet(Preview()==NurseryFault.SandHeat,"room air cannot stand in for sand");
            var bed=new KeeperNursery.Readings { Drained=true, SandC=26, SandWater=.18, TraySandC=26, TraySandWater=.18, Day=false,
                MouthLight=0, DrinkingWater=true, SkinGrams=30, Covered=true, StarterC=15, StarterWater=.58 };
            var cold=KeeperNursery.Check(site,mouth,tray,bed);
            Quiet(cold.Pair==Condition.Fine && cold.Cause==NurseryFault.StarterHeat && cold.Starter!=null,
                "cold starter blocks founding without hurting the pair");
            bed.StarterC=25;
            Quiet(KeeperNursery.Check(site,mouth,tray,bed).Issue==null,"dark mouth at night");
            Quiet(KeeperNursery.Read(site,mouth,tray,bed).Cause==NurseryFault.Clock,"never trust cached darkness without a clock");
            double day=SolarSystem.DayOf(site.Anchor.World);
            bool night=false,lit=false;
            for(int i=0;i<24 && !(night && lit);i++)
            {
                site.Clock(i*day/24,0);
                var sky=new HomeSky(HomePower.Spot(site),site.Epoch,0);
                if(sky.Star.Direction.y>.1f && HomeSources.Daylight(sky)>0) lit=true;
                if(night || sky.Star.Direction.y>=-.1f) continue;
                night=true;
                Quiet(KeeperNursery.Read(site,mouth,tray,bed).Cause==NurseryFault.Water,"unreserved supplies at night");
                sand.State=HomeFitting.On;
                site.Fittings[1]=sand;
                float runoff=0;
                Quiet(!KeeperSupply.Catch(site,1,0,10,ref runoff) && !KeeperSupply.Catch(site,0,26,10,ref runoff),
                    "neither frost nor dry weather fills the drinker");
                Quiet(KeeperSupply.Catch(site,1,26,6,ref runoff),"roof fills the drinker");
                sand=site.Fittings[1];
                var locker=site.Lockers[4]=new ItemStore(ItemStore.Locker);
                site.Fittings[4]=new HomeFitting { Id=4, Kind=HomeKind.Locker };
                locker.Put(Tool.PaneSkin,29,-1);
                Quiet(KeeperSupply.Stock(site,ref sand,30)==HomeRefusal.Stock && locker.Holds(Tool.PaneSkin)==29,
                    "leave a short ration in the locker");
                locker.Put(Tool.PaneSkin,1,-1);
                Quiet(KeeperNursery.Read(site,mouth,tray,bed).Cause==NurseryFault.Skins,"loose skins are not reserved");
                Quiet(KeeperSupply.Stock(site,ref sand,30)==HomeRefusal.None && locker.Empty && KeeperSupply.Skins(sand)==30 &&
                    KeeperSupply.Stock(site,ref second,30)==HomeRefusal.Stock,"one pair owns the ration");
                var saved=new byte[HomeCode.FittingBytes];
                HomeCode.Write(saved,sand);
                Quiet(HomeCode.Read(saved,out sand) && (sand.State&HomeFitting.On)!=0,"read the stocked mouth");
                site.Fittings[1]=sand;
                Quiet(KeeperNursery.Read(site,mouth,tray,bed).Issue==null,"stocked mouth at night");
                var lamp=new HomeFitting { Id=3, Kind=HomeKind.Lamp, Mount=HomeMount.Floor, State=HomeFitting.On };
                lamp.Set(HomeShape.Centre(mouth),0);
                site.Fittings.Add(3,lamp);
                var load=HomePower.Idle(site);
                site.Power.Step(1,0,0,load);
                Quiet(KeeperNursery.Read(site,mouth,tray,bed).Issue==null,"unpowered lamp leaves the bed dark");
                site.Power.Book(site.Power.Want(1));
                site.Power.Step(1,0,0,load,HomeLever.FromShip);
                Quiet(KeeperNursery.Read(site,mouth,tray,bed).Cause==NurseryFault.Light,"powered lamp disturbs the dark bed");
                site.Fittings.Remove(3);
                site.Power.Unplug();
                site.Power.Step(1,0,0,HomePower.Idle(site));
                Quiet(KeeperSupply.Stock(site,ref sand,-30)==HomeRefusal.None && KeeperSupply.Skins(sand)==0 &&
                    locker.Holds(Tool.PaneSkin)==30,"recover the whole ration");
                site.Fittings[1]=sand;
                site.Lockers.Remove(4);
                site.Fittings.Remove(4);
            }
            Check(night && lit,"read local night and sunlight across a day");
            bed.MouthLight=null;
            Quiet(KeeperNursery.Check(site,mouth,tray,bed).Cause==NurseryFault.Light,"missing light is not darkness");
            bed.SandC=16;
            Quiet(KeeperNursery.Check(site,mouth,tray,bed).Pair==Condition.Suffers,"cold sand despite warm air");
            var wall=K(1,0,2,HomeShape.West);
            site.Clock(double.NaN,0);
            HomeLedger.Settle(site);
            var firstPan=site.Beds[sand.Id];
            var secondPan=site.Beds[second.Id];
            firstPan.Restore(16,28,.18,.58);
            Quiet(Preview()==NurseryFault.SandHeat,"cold mouth sand in a warm room");
            firstPan.Restore(26,15,.18,.1);
            secondPan.Restore(26,26,.4,.58);
            Quiet(Preview()==NurseryFault.TrayWater,"wet sand under the starter");
            secondPan.Restore(16,26,.18,.58);
            Quiet(Preview()==NurseryFault.TrayHeat,"cold sand under the starter");
            site.Parts[wall]=new HomePart(wall,HomeKind.Wall);
            HomeLedger.Settle(site);
            Quiet(Preview()==NurseryFault.Space,"partition blocks bed preview");
            Quiet(Read()==(Condition.Unsupported,Fault.Space),"wall separates the starter from the mouth");
            site.Parts.Remove(wall);
            HomeLedger.Settle(site);
            Check(Read()==(Condition.Fine,Fault.None) && Preview()==NurseryFault.TrayHeat,"repair preserves the cold half");
            secondPan.Restore(26,15,.18,.58);
            Quiet(Preview()==NurseryFault.StarterHeat,"starter heat before missing light");
            second.State=HomeFitting.On;
            site.Fittings[second.Id]=second;
            FloraStarterTray.Step(site,900);
            Quiet(Preview()==NurseryFault.StarterWater && firstPan.SandWater==secondPan.SandWater,
                "stopped wick dries only the covered tray");
            second.State=0;
            site.Fittings[second.Id]=second;
            FloraStarterTray.Step(site,300);
            Check(Preview()==NurseryFault.Clock,"restored wick leaves both sands in range and light unknown");
            site.Fittings.Clear();
            site.Parts.Clear();
            foreach(var part in Box(2,2)) site.Parts.Add(part.Key,part.Value);
            site.Parts[wall]=new HomePart(wall,HomeKind.Wall);
            HomeLedger.Settle(site);
            Check(site.Rooms.Count==1 && Read()==(Condition.Unsupported,Fault.Space),"a bed cannot cross a partition in one room");
        }

        static void Air()
        {
            // On Ochre, where a home has to make all of its air.
            var ochre=new HomeAnchor { World=1, Level=9 };
            var site=new HomeSite { Anchor=ochre };
            void Set(Dictionary<ushort,HomePart> parts)
            {
                site.Parts.Clear();
                foreach(var p in parts) site.Parts[p.Key]=p.Value;
                HomeLedger.Settle(site);
            }
            double Held()
            {
                double sum=0;
                foreach(var g in site.Air.Rooms) sum+=g.Oxygen*g.Cells;
                return sum;
            }
            var none=new List<HomeAir.Door>();
            site.Air.Ambient=94;
            Set(Box(1,1));
            var room=site.Air.Rooms[0];
            Check(room.Pressure==94 && room.Oxygen==0,"a new room starts with the air outside, which nobody can breathe");
            room.Units=1;
            float seconds=0;
            while(room.Oxygen<HomeAir.Breathable && seconds<60) { site.Air.Step(1/60f,94,none,1); seconds+=1/60f; }
            Check(seconds is >12 and <13,$"one cell is breathable after {seconds:F1} s");
            Set(Box(3,1));
            Check(site.Air.Rooms[0].Cells==3 && Math.Abs(site.Air.Rooms[0].Oxygen-room.Oxygen/3)<1e-9,"adding two cells of outside air thins it by three");
            for(int i=0;i<200;i++) { site.Air.Rooms[0].Units=1; site.Air.Step(1,94,none,1); }
            Check(site.Air.Rooms[0].Pressure>101 && site.Air.Rooms[0].Oxygen>99,"it fills to sea level");
            double held=Held();
            var parted=Box(3,1);
            parted[K(1,0,2,HomeShape.West)]=new HomePart(K(1,0,2,HomeShape.West),HomeKind.Door);
            Set(parted);
            Check(site.Air.Rooms.Count==2 && Math.Abs(Held()-held)<1e-6,"a wall across the room parts its air and loses none");
            site.Air.Rooms[0].Oxygen=20;
            held=Held();
            var between=new List<HomeAir.Door> { new() { A=site.Air.Rooms[0].Room.Id, B=site.Air.Rooms[1].Room.Id, Aperture=1 } };
            for(int i=0;i<600;i++) site.Air.Step(1/60f,94,between,0);
            Check(Math.Abs(Held()-held)<1e-6 && Math.Abs(site.Air.Rooms[0].Oxygen-site.Air.Rooms[1].Oxygen)<.5,"an open door between two rooms evens them out and loses nothing");
            Set(Box(3,1));
            Check(Math.Abs(Held()-held)<1e-6,"taking the wall away joins their air again");
            var outside=new List<HomeAir.Door> { new() { A=site.Air.Rooms[0].Room.Id, B=HomeAir.Outdoors, Aperture=1 } };
            site.Air.Rooms[0].Oxygen=99;
            site.Air.Rooms[0].Units=1;
            site.Air.Step(2,94,outside,1);
            Check(site.Air.Rooms[0].Oxygen is >90 and <95 && !site.Air.Rooms[0].Pumping,"walking through a door costs a twentieth of the air, not all of it");
            var hut=new HomeSite { Anchor=ochre };
            foreach(var p in Box(1,1).Values) hut.Parts[p.Key]=p;
            HomeLedger.Settle(hut);
            hut.Air.Rooms[0].Oxygen=hut.Air.Rooms[0].Pressure=99;
            var way=new List<HomeAir.Door> { new() { A=hut.Air.Rooms[0].Room.Id, B=HomeAir.Outdoors, Aperture=1 } };
            // Slide, three metres on foot, and until the door has closed behind.
            hut.Air.Step(5,94,way,0);
            Check(hut.Air.Rooms[0].Oxygen is >HomeAir.Breathable and <80,$"out of a single cell and it still holds {hut.Air.Rooms[0].Oxygen:F0} percent, enough to breathe");
            for(int i=0;i<40;i++) site.Air.Step(1,94,outside,1);
            Check(site.Air.Rooms[0].Oxygen==0 && Math.Abs(site.Air.Rooms[0].Pressure-94)<.01,"left open, the room goes back to the air outside");
            site.Air.Rooms[0].Oxygen=80;
            for(int i=0;i<3600;i++) site.Air.Step(1,94,none,0);
            Check(site.Air.Rooms[0].Oxygen==80,"closed air stays good without any power");
            site.Air.Step(double.NaN,94,none,1);
            site.Air.Step(1,double.PositiveInfinity,none,1);
            site.Air.Step(1,94,none,1,double.NaN);
            Check(site.Air.Rooms[0].Oxygen==80,"bad numbers change nothing");
            Set(parted);
            var porch=site.Air.Rooms[0];
            var hall=site.Air.Rooms[1];
            porch.Pressure=hall.Pressure=HomeAir.Standard;
            porch.Oxygen=hall.Oxygen=100;
            var doors=new List<HomeAir.Door> {
                new() { A=porch.Room.Id, B=HomeAir.Outdoors, Aperture=1 },
                new() { A=porch.Room.Id, B=hall.Room.Id, Aperture=0 }
            };
            site.Air.CatchUp(3600,94,doors,0,0);
            Check(porch.Oxygen==0 && porch.Pressure==94 && hall.Oxygen==100 && hall.Pressure==HomeAir.Standard,
                "an hour away without power vents the porch but a closed inner door protects the hall");
            doors[1]=new HomeAir.Door { A=porch.Room.Id, B=hall.Room.Id, Aperture=1 };
            site.Air.CatchUp(3600,94,doors,0,0);
            Check(porch.Oxygen<.01 && hall.Oxygen<.01 && Math.Abs(hall.Pressure-94)<.01,
                "an open inner door lets the hall vent through the porch while away");
            // Vesper has good air of its own. A home there only makes it better.
            var cabin=new HomeSite { Anchor=new HomeAnchor { World=0, Level=9 } };
            foreach(var p in Box(1,1).Values) cabin.Parts[p.Key]=p;
            HomeLedger.Settle(cabin);
            var den=cabin.Air.Rooms[0];
            double fair=den.Oxygen;
            Check(fair is >78 and <83,$"a new room on Vesper holds {fair:F0} percent and can be lived in without a machine");
            den.Units=1;
            for(int i=0;i<60;i++) cabin.Air.Step(1,94,none,1,fair);
            Check(den.Oxygen>99,"an air unit still fills it to sea level");
            var ajar=new List<HomeAir.Door> { new() { A=den.Room.Id, B=HomeAir.Outdoors, Aperture=1 } };
            for(int i=0;i<60;i++) cabin.Air.Step(1,94,ajar,1,fair);
            Check(Math.Abs(den.Oxygen-fair)<.01,"and an open door only lets Vesper back in");
            den.Oxygen=0;
            for(int i=0;i<60;i++) cabin.Air.Step(1,94,ajar,1,fair);
            Check(Math.Abs(den.Oxygen-fair)<.01,"which also clears a room of bad air");
        }

        static void Goods()
        {
            var pack=new ItemStore(ItemStore.Pack);
            var stores=new ItemStore(ItemStore.Ship);
            pack.Slots[0]=ItemStack.Of(Tool.Cartridge);
            pack.Slots[0].Charge=101.75;
            pack.Slots[4]=ItemStack.Of(Tool.Kit,3);
            const int limit=CrateShelf.Stack;
            stores.Slots[2]=ItemStack.Of(Tool.Kit,limit-1);
            stores.Slots[3]=ItemStack.Of(Tool.Monocular);
            int Kits() => pack.Holds(Tool.Kit)+stores.Holds(Tool.Kit);
            Check(Items.Move(pack,4,pack.Revision,stores,2,stores.Revision) && stores.Slots[2].Count==limit && pack.Slots[4].Count==2 && Kits()==limit+2,"a stack fills to its limit and the rest stays");
            Check(!Items.Move(pack,4,pack.Revision,stores,2,stores.Revision) && Kits()==limit+2,"a full stack takes no more");
            int seen=stores.Revision;
            Check(Items.Move(pack,0,pack.Revision,stores,3,stores.Revision) && stores.Slots[3].Charge==101.75 && pack.Slots[0].Item==Tool.Monocular,"unlike things change places with their charge");
            Check(!Items.Move(stores,3,seen,pack,9,pack.Revision),"a move from an old picture is turned down");
            Check(Items.Move(pack,4,pack.Revision,pack,20,pack.Revision,1) && pack.Slots[4].Count==1 && pack.Slots[20].Count==1,"one of a stack can go alone");
            Check(!Items.Move(pack,9,pack.Revision,pack,10,pack.Revision) && !Items.Move(pack,4,pack.Revision,pack,99,pack.Revision),"nothing comes from an empty slot or goes to one that is not there");
            Check(!new ItemStack { Item=Tool.Kit, Count=limit+1 }.Valid && !new ItemStack { Item=(Tool)99, Count=1 }.Valid && !new ItemStack { Item=Tool.Cartridge, Count=1, Charge=601 }.Valid &&
                !new ItemStack { Item=Tool.Monocular, Count=1, Charge=1 }.Valid && default(ItemStack).Valid,"impossible stacks are invalid");
            var own=new Inventory();
            Check(own[0]==Tool.Cartridge && own[4]==Tool.Kit && own[5]==Tool.None && own[6]==Tool.Grip &&
                own[7]==Tool.Builder && own.Store.Used==4 && own.Reserve==600,
                "the default pack has a claw, a Builder, a crate and ten minutes of spare air");
            Check(own.Draw(250)==250 && own.Reserve==350 && own.Draw(900)==350 && own.Reserve==0,"spare air gives what it holds and no more");
            own.Fill(90);
            Check(own.Reserve==90 && own.Room==510,"and fills again");
            own.LoadBelt(poor:true);
            Check(own[0]==Tool.Grip && own[1]==Tool.Builder && own[2]==Tool.Kit && own[3]==Tool.Cartridge &&
                own.Store.Used==4 && own.Reserve==600,
                "a new journey starts with a claw, a Builder, a crate and ten minutes of spare air");
        }

        static void Records()
        {
            var hill=new Hill();
            var ledger=Started(hill,out var site);
            foreach(var p in Box(2,2)) if(p.Key!=HomeShape.Origin) for(int t=0;t<3;t++) if(Do(ledger,hill,site,p.Value.Kind,p.Key)==HomeRefusal.None) break;
            foreach(var p in Box(2,2)) if(!site.Parts.ContainsKey(p.Key)) Do(ledger,hill,site,p.Value.Kind,p.Key);
            ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=HomeKind.Locker, Spot=new HomeFitting { Mount=HomeMount.Floor } },hill,out _);
            ledger.Commit(new HomeEdit { Action=HomeAction.Name, Site=site.Id, Name="Low Harbour" },hill,out _);
            foreach(var kind in new[]{HomeKind.Heater,HomeKind.Thermometer})
            {
                var spot=new HomeFitting { Kind=kind, Mount=HomeMount.Wall };
                spot.Set(new Vector3(-1.45f,1.5f,kind==HomeKind.Heater?0:1),90);
                Check(ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=kind, Spot=spot },hill,out _)==HomeRefusal.None,$"mount {kind}");
            }
            ledger.Commit(new HomeEdit { Action=HomeAction.Haul, Site=site.Id, Amount=250 },hill,out _);
            site.Lockers[1].Add(Tool.Kit);
            site.Lockers[1].Add(Tool.Monocular);
            site.Air.Set(site.Rooms[0].Id,99.5,88.25);
            site.Air.Rooms[0].Celsius=-7.25;
            var record=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(ledger,0)));
            var copy=new HomeLedger();
            HomeRecord.Restore(record,copy,0,hill);
            var back=copy.Sites[0];
            Check(copy.Stock(0)==ledger.Stock(0) && back.Name=="Low Harbour" && back.Parts.Count==site.Parts.Count && back.StandingKg==site.StandingKg &&
                back.Bearing.Count==site.Bearing.Count && back.Rooms.Count==1 && back.Lockers[1].Holds(Tool.Monocular)==1 && back.Anchor.Equals(site.Anchor),"a home comes back as it was");
            Check((byte)back.Fittings[2].Kind==36 && back.Fittings[2].Kind==HomeKind.Heater && back.Fittings[2].State==26 &&
                (byte)back.Fittings[3].Kind==37 && back.Fittings[3].Kind==HomeKind.Thermometer,"Continue keeps the wall heater and thermometer distinct");
            Check(back.Stock==250+Items.KitKg && back.Lockers[1].Holds(Tool.Kit)==0,"a locker crate joins home stock on load");
            Check(Math.Abs(back.Air.Rooms[0].Oxygen-88.25)<.001 && Math.Abs(back.Air.Rooms[0].Pressure-99.5)<.001,"with the air in its rooms");
            Check(record.Sites[0].Panels.Length<=(site.Parts.Count*4+2)/3*4,"a panel takes four bytes");
            Check(back.Air.Rooms[0].Celsius==-7.25,"Continue keeps the cold room cold");
            record.Sites[0].Temperatures=null;
            HomeRecord.Restore(record,copy,0,hill);
            Check(copy.Sites[0].Air.Rooms[0].Oxygen==88.25,"a home from before room temperatures keeps its air");
            record.Sites[0].Panels="not base64!";
            copy=new HomeLedger();
            HomeRecord.Restore(record,copy,0,hill);
            Check(copy.Sites.Count==0 && copy.Stock(0)==ledger.Stock(0),"a damaged home is left out and the rest is kept");
            HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>("{}"),copy,0,hill);
            Check(copy.Sites.Count==0 && copy.Stock(0)==HomeLedger.Issued,"a journey from before homes gets its first stock once");

            var wall=site.Fittings[3];
            HomeRefusal Select(byte side) => Do(ledger,hill,site,HomeKind.None,0,side,HomeAction.SetState,fitting:wall.Id);
            Check(back.Facing(back.Fittings[3])==back.Air.Rooms[0],"a solid wall reads only its facing room");
            Check(Do(ledger,hill,site,HomeKind.Window,K(1,0,2,HomeShape.West))==HomeRefusal.None &&
                Do(ledger,hill,site,HomeKind.Wall,K(1,1,2,HomeShape.West))==HomeRefusal.None,"split the room with a window");
            HomeRefusal MovePlate(HomeFitting plate) => ledger.Commit(new HomeEdit { Action=HomeAction.Move, Site=site.Id,
                Revision=site.Revision, Fitting=wall.Id, Kind=wall.Kind, Spot=plate },hill,out _);
            var meter=wall;
            meter.Set(new Vector3(1.45f,1.5f,1.1f),270);
            Check(MovePlate(meter)==HomeRefusal.Loose,"the plate cannot overlap the glass");
            meter.Set(new Vector3(1.45f,.3f,0),270);
            Check(MovePlate(meter)==HomeRefusal.None && site.Facing(site.Fittings[3])==site.Air.Of(K(0,0)),"a thermometer below the window reads the display side first");
            Check(!site.Power.PanelsPowered && Select(1)==HomeRefusal.Changed && site.Fittings[3].State==0 &&
                site.Facing(site.Fittings[3])==site.Air.Of(K(0,0)),"without power the thermometer stays on the display side");
            var load=HomePower.Idle(site);
            site.Power.Step(1,load.Air+load.Lights,0,load);
            Check(site.Power.PanelsPowered && Select(2)==HomeRefusal.Changed && Select(1)==HomeRefusal.None &&
                site.Facing(site.Fittings[3])==site.Air.Of(K(1,0)),"read the room behind the glass");
            var saved=new HomeLedger();
            HomeRecord.Restore(HomeRecord.Capture(ledger,0),saved,0,hill);
            var restored=saved.Sites[0];
            Check(restored.Air.Of(K(0,0))!=restored.Air.Of(K(1,0)) &&
                restored.Facing(restored.Fittings[3])==restored.Air.Of(K(1,0)),"Continue keeps the chosen room");
            Check(MovePlate(wall)==HomeRefusal.None && site.Fittings[3].State==0,"moving to a solid wall resets the reading");
            Check(Select(1)==HomeRefusal.Changed,"a powered thermometer cannot read through a solid wall");
        }

        static void WideStores()
        {
            var site=new HomeSite { Id=1, Anchor=Anchor() };
            var copy=new HomeSite { Id=1, Anchor=Anchor() };
            for(ushort id=1;id<=512;id++)
            {
                var kind=id<=256?HomeKind.Pad:HomeKind.Battery;
                site.Fittings[id]=copy.Fittings[id]=new HomeFitting { Id=id, Kind=kind };
                if(kind==HomeKind.Pad) site.Pads[id]=new PadWork();
            }
            site.Power.Follow(site);
            copy.Power.Follow(copy);
            site.Power.Set(512,true,HomePower.Battery);
            HomeCode.Power(copy,HomeCode.Power(site),5,6);
            Check(copy.Power.Of(512)==HomePower.Battery,"battery 256 keeps its charge");
            Check(RobotCode.Read(copy,RobotCode.Write(site),network:true) && copy.Pads.Count==256,"pad 256 crosses the wire");
            var bytes=new byte[PadWork.Bytes];
            new PadWork { Pass=1, Partner=1024 }.Write(bytes,1023);
            Check(PadWork.Read(bytes,out var key,out var pad) && key==1023 && pad.Partner==1024,"grading partners keep all their ID bits");
        }

        static void Wire()
        {
            var edit=new HomeEdit { Action=HomeAction.Name, Site=3, Revision=9, Amount=-250, Key=K(1,2,3,1), From=K(2,2), Fitting=6, Kind=HomeKind.Door, Found=HomeKind.Wall,
                State=1, FoundState=5, Name="Low Harbour" };
            bool Through(byte[] packet,out HomeEdit read)
            {
                using var r=new BinaryReader(new MemoryStream(packet));
                r.ReadByte();
                read=default;
                try { return CrewHomes.Decode(r,out read) && r.BaseStream.Position==packet.Length; }
                catch(EndOfStreamException) { return false; }
            }
            var bytes=CrewHomes.Encode(edit);
            Check(Through(bytes,out var got) && got.Equals(edit),"an ask crosses the wire whole");
            Check(!Through(bytes[..^3],out _),"and not in pieces");
            edit.Site=0;
            edit.Action=HomeAction.Bundle;
            edit.Name=null;
            edit.Anchor=new HomeAnchor { World=2, East=1234.5, North=-99, Level=12.5f, Heading=35 };
            Check(Through(CrewHomes.Encode(edit),out got) && got.Anchor.Equals(edit.Anchor),"a new home carries its place");
            edit.Anchor.Heading=float.NaN;
            Check(!Through(CrewHomes.Encode(edit),out _),"a place that is no place is turned down");
            var site=new HomeSite { Id=1, Revision=4, Anchor=Anchor() };
            for(int i=0;i<HomeShape.Parts;i++) { ushort key=HomeShape.Key(i%31,i/31%31,2+i/(31*31),0); site.Parts[key]=new HomePart(key,HomeKind.Deck); }
            for(ushort i=1;i<=HomeShape.Fittings;i++) site.Fittings[i]=new HomeFitting { Id=i, Kind=HomeKind.Lamp };
            int size=CrewHomes.Encode(site,default,null,null,true).Length;
            Check(site.Parts.Count==HomeShape.Parts && size<=CrewSession.HomeBytes,$"the largest home fits one record, {size} bytes");
            var parts=new Dictionary<ushort,HomePart>(site.Parts);
            var fittings=new Dictionary<ushort,HomeFitting>(site.Fittings);
            int unchanged=CrewHomes.Encode(site,default,parts,fittings,false).Length;
            ushort wall=K(0,0,2,1);
            site.Parts[wall]=new HomePart(wall,HomeKind.Wall);
            size=CrewHomes.Encode(site,default,parts,fittings,false).Length;
            Check(size==unchanged+5 && size<=89,$"one wall adds five bytes to a {unchanged} byte update, {size} bytes total");
        }
    }
}
