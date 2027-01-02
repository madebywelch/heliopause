using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Why an edit was turned down. Sent as one byte, shown as one sentence.
    internal enum HomeRefusal : byte
    {
        None, Stock, Reach, Steep, Water, GroundHigh, Tree, Rock, Ship, Loose, Bearing, Occupied, Owner, LockerFull, Changed,
        Room, PartsFull, Homes, Pack, Far, Sky, Cell, Single, Sockets, Cable, Port, Plugged, Doorway, Absent, Hung, Framed, Busy, Lane, Power, Unsettled, ShortCable, Steel, Glass, Aluminium, Wire, Cells,
        BayUneven, BayWater, BayBlocked, BayUnsupported, Carbon, Alloy, FittingsFull, YardFull, ShipOrdered, ShipSupply, ShipBerth, BedRoom, BedPit, SolarRamp, Paving, Load, BuilderUnavailable,
        PadOverlap, PadCharger, PadEquipment, PadDeck, PadHome, PadBlocked, SwiftTooFar, CatchingUp, LockerAbove
    }
    internal enum HomeAction : byte { Place, Remove, Move, Bundle, SetState, Name, Haul, Fold, Cable, Repair, Set, Lift, Lay, Strip, Section, Frame, Expand, Print, ShipOrder, Oil, PackArray, DeployArray, TakeBread, Unpack, Repack, Craft } // Lay is never asked for.
    internal enum CableAsk : byte { Take, Connect, Stow, Lever }
    internal enum CableEnd : byte { None, Stretched, Left }

    // The heavy cable of the ground post. In somebody's hands, in the port of
    // one ship, on the ground where it was let go, or on its reel.
    internal struct HomeCable
    {
        internal const float Length=30;
        internal int Carrier, Ship;
        internal HomeLever Lever;
        internal byte Count; // Rises with every connection.
        internal bool Lies;
        // Host only. A guest ship can be absent while its pilot rejoins.
        internal string GuestPilot;
        // In the axes of the home: where the plug lies, or would if it slipped now.
        internal Vector3 Spot;
        internal static readonly HomeCable Reeled=new() { Carrier=-1, Ship=-1 };
        internal readonly bool Free => Carrier<0 && Ship<0 && !Lies;
        internal readonly bool Plugged => Ship>=0;
    }

    // One face as somebody wants it, and as they saw it. No kind clears the face.
    internal struct HomeWish
    {
        internal const int Most=64; // In one run.
        internal ushort Key;
        internal HomeKind Kind, Seen;
        internal byte State, SeenState;
        internal HomeWish(in HomePart want,in HomePart seen) => (Key,Kind,State,Seen,SeenState)=(want.Key,want.Kind,want.State,seen.Kind,seen.State);
        internal readonly HomePart Want => new(Key,Kind,State);
    }

    // Everything one edit needs. Found is what the player saw at the address,
    // so two people building at once only meet where they touch the same face.
    internal struct HomeEdit
    {
        internal HomeAction Action;
        internal int Peer, Revision, Amount;
        internal ushort Site;            // 0 starts a new home at Anchor.
        internal ushort Key, From, Fitting;
        internal HomeKind Kind, Found;
        internal byte State, FoundState;
        internal HomeFitting Spot;
        internal HomeAnchor Anchor;
        internal string Name;
        internal HomeWish[] Run; // With Set alone.
        internal int MissingSteel; // Local room preview before payment. Never sent to the host.
    }

    // Where the lattice stands. Arc metres like a mooring, on fixed ground.
    [Serializable]
    internal struct HomeAnchor
    {
        public int World;
        public double East, North;
        public float Level, Heading;
        internal readonly bool Valid => (uint)World<OceanWorld.WorldCount && Math.Abs(East)<=OceanWorld.RadiusOf(World)*Math.PI*.5+100 &&
            Math.Abs(North)<=OceanWorld.RadiusOf(World)*Math.PI+.01 && Level is >=-10 and <=10000 && Heading is >=0 and <360;
    }

    // What the ledger has to ask the world. Checks run it on a drawn hill.
    internal interface IHomeWorld
    {
        bool Ground(int world,double east,double north,out float height);
        // Trees, rock, ships and people in the way of one part.
        HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind);
        bool Reaches(int peer,HomeSite site,Vector3 local);
        bool Beside(int peer,HomeSite site,Vector3 local,float reach) => Reaches(peer,site,local);
        // The asker's own ship, landed within the length of a stock hose.
        bool ShipNear(int peer,int world,double east,double north);
        bool ShipAtFeet(int peer) => false;
        bool AtStock(int peer,HomeSite site) => false;
        // A dedicated server can still be applying production from time away.
        bool Ready(HomeSite site) => true;
        bool TransferArray(int peer,HomeSite site,in HomeFitting array,bool pack) => false;
        bool MayBuild(int peer,int owner);
        bool HasFounders(ushort site,ushort fitting) => false;
        // Rocks, trees and ships in the way of a part in the yard.
        HomeRefusal Standing(HomeSite site,in HomeFitting spot);
        // A fuel cell sits in this socket.
        bool Celled(int slot);
        // This pilot stands at the port of that ship, and the cable reaches it.
        HomeRefusal AtPort(int peer,int ship,HomeSite site);
        // A pilot's boots where this would stand.
        bool Trodden(HomeSite site,in HomeFitting spot);
        // This pilot is at the home, near enough to say no.
        bool Present(int peer,HomeSite site);
        // An order must fit a complete home snapshot and checkpoint before payment.
        bool CanReserve(HomeSite site) => false;
        HomeRefusal CheckBay(HomeSite site,in HomeFitting charger) => HomeRefusal.BayBlocked;
        // A track to this frame, chosen by the host and never by the caller.
        HomeRefusal Worker(HomeSite site,ushort key,RobotUnit recall,out RobotCrew crew,out int i,out Vector2[] way)
        {
            crew=null;
            i=0;
            way=null;
            return HomeRefusal.Lane;
        }
        // Trees, rocks, ships and whatever else is solid over a pad.
        HomeRefusal Paves(HomeSite site,in HomeFitting spot,PadWork pad)
        {
            // Without a physics scene, ask the yard about the edges too. A ship
            // can cover the outer plates while leaving the centre clear.
            var sample=spot;
            for(int i=0;i<9;i++)
            {
                sample.Set(PadWork.Probe(spot,i),spot.Yaw*HomeFitting.Turn);
                var no=Standing(site,sample);
                if(no!=HomeRefusal.None) return no;
            }
            return HomeRefusal.None;
        }
    }

    internal sealed partial class HomeSite
    {
        internal const int NameLimit=24;
        internal ushort Id;
        internal int Owner, Revision, Stock;
        internal int Told=-1; // Stock when somebody was last here. Not saved.
        internal HomeAnchor Anchor;
        internal string Name="";
        internal bool Unsettled=true;
        internal bool KeepSavedLevel;
        internal readonly Dictionary<ushort,HomePart> Parts=new();
        internal readonly Dictionary<ushort,HomeFitting> Fittings=new();
        internal readonly Dictionary<ushort,FloraStarterTray> Beds=new();
        internal readonly Dictionary<ushort,ItemStore> Lockers=new();
        // A furnace keeps ore and bars in a locker of its own, and its fire here.
        internal readonly Dictionary<ushort,Furnace> Furnaces=new();
        // The same for a printer. What is ready lies in its locker.
        internal readonly Dictionary<ushort,Bench> Printers=new();
        internal readonly HomeAir Air=new();
        internal readonly HomePower Power=new();
        // The planets' clock and the weather's, when the power was last worked out.
        internal double Epoch=double.NaN, Weather;
        internal HomeCable Cable=HomeCable.Reeled;
        internal readonly List<HomeShape.Room> Rooms=new();
        internal readonly Dictionary<ushort,HomeShape.Room> Cells=new();
        internal readonly Dictionary<ushort,int> Bearing=new();
        // Columns with a floor on any storey, a bit for each cell. Plants, rain
        // and animals ask for them far more often than anybody builds.
        readonly uint[] columns=new uint[HomeShape.Decks];

        internal bool Standing => Parts.Count>0;
        internal int StandingKg
        {
            get
            {
                int kg=0;
                foreach(var p in Parts.Values) kg+=HomeShape.Kg(p);
                foreach(var f in Fittings.Values) kg+=HomeShape.Kg(f);
                foreach(var pad in Pads.Values) kg+=pad.Count*(int)PadWork.PlateKg;
                return kg;
            }
        }

        // Frames that wait, and the kilograms that would close them all.
        internal int Waiting(out int kg)
        {
            int n=0;
            foreach(var p in Parts.Values) if(p.Framed) n++;
            kg=Owed.Kg;
            return n;
        }
        // The same in blocks and bars, without what is paid and waits for a robot.
        internal HomeCost Owed
        {
            get
            {
                var due=default(HomeCost);
                foreach(var p in Parts.Values) due+=HomeCost.Due(p);
                foreach(var pending in Orders) due-=HomeCost.Due(pending);
                foreach(var crew in Crews.Values)
                    foreach(var u in crew.Units) if(u.Task==RobotTask.Frame) due-=HomeCost.Due(u.Frame);
                return due;
            }
        }

        // Plain metres, as the terrain mesh is laid out flat.
        internal void Plan(Vector3 local,out double east,out double north)
        {
            double a=Anchor.Heading*Math.PI/180, c=Math.Cos(a), s=Math.Sin(a);
            east=Anchor.East+local.x*c+local.z*s;
            north=Math.IEEERemainder(Anchor.North-local.x*s+local.z*c,2*Math.PI*OceanWorld.RadiusOf(Anchor.World));
        }

        internal Vector2 Local(double east,double north)
        {
            double x=east-Anchor.East, z=Math.IEEERemainder(north-Anchor.North,2*Math.PI*OceanWorld.RadiusOf(Anchor.World));
            double a=Anchor.Heading*Math.PI/180, c=Math.Cos(a), s=Math.Sin(a);
            return new((float)(x*c-z*s),(float)(x*s+z*c));
        }

        internal bool Covers(double east,double north,float margin,float floorMargin=0)
        {
            double x=east-Anchor.East, z=Math.IEEERemainder(north-Anchor.North,2*Math.PI*OceanWorld.RadiusOf(Anchor.World));
            if(Math.Abs(x)>140 || Math.Abs(z)>140) return false;
            var p=Local(east,north);
            floorMargin=Mathf.Max(margin,floorMargin);
            return Gap(p,floorMargin)<=floorMargin || Paved(p)<=margin || Piled(p)<=margin;
        }

        // Rock that a berth held back grows once the ship has moved. It must not come
        // up through a floor, where the builder refuses it, nor across the way to a door.
        // Tiles ask from another thread, so a change replaces both lists whole.
        const float Porch=3.5f, Passage=1.1f;
        Vector2[] ground=Array.Empty<Vector2>();
        (Vector2 sill,Vector2 way)[] porches=Array.Empty<(Vector2,Vector2)>();

        internal bool KeepsClear(double east,double north,float radius)
        {
            var p=Local(east,north);
            foreach(var middle in ground)
                if((p-middle).sqrMagnitude<(HomeShape.Cell/2+radius)*(HomeShape.Cell/2+radius)) return true;
            foreach(var (sill,way) in porches)
            {
                var q=p-sill;
                float along=Vector2.Dot(q,way), aside=q.x*way.y-q.y*way.x;
                var past=new Vector2(along-Mathf.Clamp(along,0,Porch),aside-Mathf.Clamp(aside,-Passage,Passage));
                if(past.sqrMagnitude<radius*radius || past==Vector2.zero) return true;
            }
            return false;
        }

        // Metres to the nearest floor in plan, as far as the margin reaches.
        // Less than zero above or under one.
        float Gap(Vector2 p,float margin)
        {
            int reach=Mathf.CeilToInt((HomeShape.Cell/2+margin)/HomeShape.Cell);
            int cx=Mathf.RoundToInt(p.x/HomeShape.Cell)+HomeShape.First, cz=Mathf.RoundToInt(p.y/HomeShape.Cell)+HomeShape.First;
            float gap=float.PositiveInfinity;
            for(int j=cz-reach;j<=cz+reach;j++)
            for(int i=cx-reach;i<=cx+reach;i++)
                if((uint)i<HomeShape.Decks && (uint)j<HomeShape.Decks && (columns[j]>>i&1)!=0)
                    gap=Mathf.Min(gap,Mathf.Max(Mathf.Abs(p.x-(i-HomeShape.First)*HomeShape.Cell),Mathf.Abs(p.y-(j-HomeShape.First)*HomeShape.Cell))-HomeShape.Cell/2);
            return gap;
        }

        // Metres to the nearest plate that lies.
        internal float Paved(Vector2 p)
        {
            float gap=float.PositiveInfinity;
            foreach(var pair in Pads)
            {
                if(pair.Value.Laid==0 || !Fittings.TryGetValue(pair.Key,out var f)) continue;
                var q=pair.Value.In(f,p);
                if(q.sqrMagnitude>20*20) continue;
                for(int i=0;i<PadWork.Plates;i++)
                    if(pair.Value.Has(i)) { var m=PadWork.Middle(i); gap=Mathf.Min(gap,Mathf.Max(Mathf.Abs(q.x-m.x),Mathf.Abs(q.y-m.y))-PadWork.Plate/2); }
            }
            return gap;
        }

        internal bool Driven(double east,double north)
        {
            var p=Local(east,north);
            foreach(var pair in Pads)
            {
                if(!pair.Value.Sided && pair.Value.Pile[0]+pair.Value.Pile[1]==0 || !Fittings.TryGetValue(pair.Key,out var f)) continue;
                var q=pair.Value.In(f,p);
                if(Mathf.Abs(q.x)<RobotPlan.Outer+1.8f && q.y>RobotPlan.Apron-1.8f && q.y<PadWork.Half+1) return true;
            }
            return false;
        }

        // Metres to the nearest place where the plates of a pad lay ready. Nothing grew under them.
        float Piled(Vector2 p)
        {
            float gap=float.PositiveInfinity;
            foreach(var pair in Pads)
            {
                if(!pair.Value.Sided && pair.Value.Pile[0]+pair.Value.Pile[1]==0 || !Fittings.TryGetValue(pair.Key,out var f)) continue;
                var q=pair.Value.In(f,p);
                for(int half=0;half<2;half++) { var m=RobotPlan.Stack(half); gap=Mathf.Min(gap,Mathf.Max(Mathf.Abs(q.x-m.x),Mathf.Abs(q.y-m.y))-PadWork.Plate/2); }
            }
            return gap;
        }

        // The same for a body that walks, with what stands in the yard.
        internal float Clearance(double east,double north,float margin)
        {
            double x=east-Anchor.East, z=Math.IEEERemainder(north-Anchor.North,2*Math.PI*OceanWorld.RadiusOf(Anchor.World));
            if(Math.Abs(x)>140 || Math.Abs(z)>140) return float.PositiveInfinity;
            var p=Local(east,north);
            float gap=Mathf.Min(Gap(p,margin),Paved(p));
            foreach(var f in Fittings.Values)
                if(f.Mount==HomeMount.Ground && HomeShape.Stands(f.Kind))
                    gap=Mathf.Min(gap,new Vector2(p.x-f.Position.x,p.y-f.Position.z).magnitude-(f.Kind==HomeKind.SolarArray?HomeArray.Reach:f.Kind==HomeKind.Solar?1.25f:.5f));
            return gap;
        }

        internal void Survey()
        {
            Array.Clear(columns,0,columns.Length);
            var floors=new List<Vector2>();
            var doors=new List<(Vector2,Vector2)>();
            foreach(var part in Parts.Values)
            {
                ushort key=part.Key;
                var at=HomeShape.Centre(key);
                var middle=new Vector2(at.x,at.z);
                if(HomeShape.Slot(key)==HomeShape.Floor)
                {
                    columns[HomeShape.Z(key)]|=1u<<HomeShape.X(key);
                    if(HomeShape.Storey(key)<=HomeShape.Ground) floors.Add(middle);
                }
                if(!HomeShape.Doorway(part.Kind)) continue;
                var way=HomeShape.Slot(key)==HomeShape.West?Vector2.right:Vector2.up;
                for(int side=0;side<2;side++)
                    if(!(HomeShape.Beside(key,side,out var next) && Parts.ContainsKey(next))) doors.Add((middle,side==0?way:-way));
            }
            ground=floors.ToArray();
            porches=doors.ToArray();
        }

        internal HomeShape.Room RoomAt(Vector3 local) =>
            HomeShape.CellAt(local,out var cell) && Cells.TryGetValue(cell,out var room)?room:null;
        internal bool Has(HomeKind kind) => Find(kind,out _);
        internal bool Find(HomeKind kind,out HomeFitting fitting)
        {
            foreach(var f in Fittings.Values) if(f.Kind==kind) { fitting=f; return true; }
            fitting=default;
            return false;
        }

        // A finished door into the open has a raised frame outside. An older home
        // may have a lamp in its place, and that lamp stays.
        internal bool Rimmed(in HomePart door)
        {
            if(door.Kind!=HomeKind.Door || door.Framed || HomeShape.Beside(door.Key,door.Is(HomePart.Flipped)?0:1,out var outer) && Cells.ContainsKey(outer)) return false;
            foreach(var f in Fittings.Values)
                if(HomeShape.Host(f,out var host) && host==door.Key && !HomeShape.HoldsPlate(door,f,true)) return false;
            return true;
        }

        // One ship cable per grid. A separate post moves its outlet out into the yard.
        internal bool CableOutlet(out HomeFitting outlet)
        {
            if(Find(HomeKind.PowerPost,out outlet)) return true;
            foreach(var part in Parts.Values)
            {
                if(part.Kind!=HomeKind.FieldDoor || part.Framed) continue;
                outlet=DoorOutlet(part);
                return true;
            }
            return false;
        }

        internal static HomeFitting DoorOutlet(in HomePart part)
        {
            float yaw=HomeShape.Yaw(part)+180;
            var outlet=new HomeFitting { Kind=HomeKind.FieldDoor, Id=part.Key };
            outlet.Set(HomeShape.Centre(part.Key)+Quaternion.Euler(0,yaw,0)*new Vector3(-.9f,.65f,.05f),yaw);
            return outlet;
        }

        internal bool WiredDoor(ushort key) => !Cable.Free && CableOutlet(out var outlet) &&
            outlet.Kind==HomeKind.FieldDoor && outlet.Id==key;

        internal void Clock(double epoch,double weather) => (Epoch,Weather)=(epoch,weather);

        ushort RoomId(ushort cell) => Cells.TryGetValue(cell,out var room)?room.Id:HomeAir.Outdoors;

        internal ushort Side(ushort key,int side)
        {
            if(HomeShape.Slot(key)!=HomeShape.Floor)
                return HomeShape.Beside(key,side,out var cell)?RoomId(cell):HomeAir.Outdoors;
            if(side==0) return RoomId(key);
            return HomeShape.Storey(key)>0?RoomId((ushort)(key-(1<<10))):HomeAir.Outdoors;
        }

        internal bool OnWindow(in HomeFitting f) => HomeShape.Host(f,out var key) &&
            Parts.TryGetValue(key,out var face) && face.Kind==HomeKind.Window;

        // State zero keeps the original reading on the side facing the display.
        internal HomeAir.Gas Facing(in HomeFitting f)
        {
            bool through=f.Kind==HomeKind.Thermometer && (f.State&HomeFitting.On)!=0;
            return Air.At(RoomAt(f.Position+f.Rotation*Vector3.forward*(through?-.3f:.3f)));
        }

        bool OutletBlocked(HomeFitting cooler)
        {
            var back=cooler.Rotation*Vector3.back;
            if(RoomAt(cooler.Position+back*.3f)!=null) return true;
            var outlet=cooler.Outlet;
            foreach(var other in Fittings.Values)
                if(other.Id!=cooler.Id && HomeShape.Meets(outlet,other)) return true;
            return false;
        }

        // Also used while nobody is here to animate the doors.
        internal void ThermalPlan()
        {
            Air.ResetHeat();
            foreach(var f in Fittings.Values)
            {
                if(f.Kind is not (HomeKind.Heater or HomeKind.Cooler) || Facing(f) is not HomeAir.Gas g) continue;
                // Taking out a partition can put two thermostats in one room.
                if(g.Heater!=0 && g.Heater<f.Id) continue;
                g.Heater=f.Id;
                g.Cooling=f.Kind==HomeKind.Cooler;
                g.Blocked=g.Cooling && OutletBlocked(f);
                g.Target=Math.Min((int)f.Target,HomeAir.MaxTarget);
            }
            foreach(var g in Air.Rooms)
                if(g.Cooling) g.Loss=.01*g.Cells;
            foreach(var p in Parts.Values)
            {
                bool door=HomeShape.Doorway(p.Kind);
                bool open=p.Condition==PanelCondition.Torn || door && p.Is(HomePart.Open);
                if(!open && !door && p.Kind!=HomeKind.Window) continue;
                var a=Air.Of(Side(p.Key,0));
                var b=Air.Of(Side(p.Key,1));
                if(a==b) continue;
                if(a!=null && b!=null)
                {
                    if(open) Air.Passages.Add((a,b));
                    continue;
                }
                var room=a??b;
                // The cold-room allowance already includes closed glazing and doors.
                if(open || !room.Cooling) room.Loss+=open?.08:door?.001:.002;
                room.Venting|=open;
            }
            Air.TraceLeaks();
        }

        // Count air units and collect leaks in the same pass over the panels.
        internal void Machines(List<HomeAir.Door> openings=null)
        {
            foreach(var g in Air.Rooms) g.Units=0;
            foreach(var f in Fittings.Values)
                if(f.Kind==HomeKind.AirUnit && Air.At(RoomAt(f.Position+Vector3.up*.3f)) is HomeAir.Gas gas) gas.Units++;
            foreach(var p in Parts.Values)
            {
                if(openings!=null && p.Condition==PanelCondition.Torn)
                {
                    ushort a=Side(p.Key,0), b=Side(p.Key,1);
                    if(a!=b) openings.Add(new HomeAir.Door { A=a, B=b, Aperture=1 });
                }
                if(p.Kind==HomeKind.FieldDoor && HomeShape.Beside(p.Key,p.Is(HomePart.Flipped)?1:0,out var cell) &&
                    Cells.TryGetValue(cell,out var room) && Air.At(room) is HomeAir.Gas gas) gas.Units++;
            }
        }

        // The number that the cell ledger knows a socket by.
        internal int Slot(int socket) => Id<<4|socket;
        internal static int SiteOf(int slot) => slot>>4;

        // First number of so many free ones in a row, or less than zero.
        internal int FreeSocket(int count)
        {
            int taken=0;
            foreach(var f in Fittings.Values) if(f.Kind==HomeKind.Dock && HomeShape.Socket(f.State) is >=0 and int n) taken|=3<<n;
            foreach(var p in Parts.Values) if(p.Kind==HomeKind.FieldDoor && HomeShape.Socket(p.State) is >=0 and int n) taken|=1<<n;
            // Docks sit on even numbers, so that single doors never split a pair.
            for(int i=count==1?HomeShape.Sockets-1:0;i>=0 && i<HomeShape.Sockets;i+=count==1?-1:2)
                if((taken>>i&(1<<count)-1)==0) return i;
            return -1;
        }

        // Shelter doors from before the sockets, and new ones, get a number.
        internal void Number()
        {
            List<ushort> bare=null;
            foreach(var p in Parts.Values) if(p.Kind==HomeKind.FieldDoor && HomeShape.Socket(p.State)<0) (bare??=new()).Add(p.Key);
            if(bare==null) return;
            bare.Sort();
            foreach(var key in bare)
            {
                var p=Parts[key];
                p.State=HomeShape.Socket(p.State,FreeSocket(1));
                Parts[key]=p;
            }
        }

        // Shortest way from a point on the ground to the edge of a deck.
        internal float Lead(Vector3 from,out Vector3 edge)
        {
            float best=float.PositiveInfinity;
            edge=default;
            foreach(var p in Parts.Values)
            {
                if(HomeShape.Slot(p.Key)!=HomeShape.Floor || !HomeShape.Legged(p.Kind)) continue;
                var at=HomeShape.Centre(p.Key);
                const float half=HomeShape.Cell/2;
                var near=new Vector3(Mathf.Clamp(from.x,at.x-half,at.x+half),at.y,Mathf.Clamp(from.z,at.z-half,at.z+half));
                float d=new Vector2(near.x-from.x,near.z-from.z).magnitude;
                if(d>=best) continue;
                best=d;
                edge=near;
            }
            return best;
        }
    }

    // The only place where a home changes. The host runs it, alone or for a
    // crew. Every kilogram taken from the stock stands somewhere afterwards.
    internal sealed partial class HomeLedger
    {
        internal bool Creative;
        internal const int Homes=ushort.MaxValue/HomeShape.Sockets, Issued=1200; // Cell slots reserve four low bits for the socket.
        internal const float Hose=60, Neighbour=10;
        readonly List<HomeSite> sites=new();
        // Building stock in each pilot's own ship.
        readonly Dictionary<int,int> stores=new();
        readonly Dictionary<ushort,int> probe=new();
        // Homes drawn from the ledger follow this, never a call from inside it.
        internal event Action<HomeSite,HomeChange> Changed;
        internal IReadOnlyList<HomeSite> Sites => sites;
        // Homes in the save that this build cannot read. They keep their number
        // and go back into the next save as they were.
        internal readonly List<HomeRecord.SiteRecord> Unread=new();
        // By the identity of a friend, not the number of one visit.
        internal readonly Dictionary<string,int> Visitors=new();
        // Until the captain confirms a print, Visitors holds the refundable balance.
        internal readonly Dictionary<string,(int number,int paid)> PrintDebits=new();
        // Cases have no serial number. The next furnace placed anywhere in this
        // world gets the last pot put away, even if its old home is gone.
        internal readonly List<MakerRecord> StoredPots=new();
        internal readonly Dictionary<string,HomeRecord.LockerReceipt> LockerReceipts=new();

        internal struct HomeChange
        {
            internal HomeAction Action;
            internal ushort Key, Fitting;
            internal HomeKind Kind;
            internal byte State;
            // What a run has changed, in its order. A guest works it out from what is new to him.
            internal (HomePart was,HomePart now)[] Faces;
        }

        internal HomeSite Find(int id)
        {
            foreach(var s in sites) if(s.Id==id) return s;
            return null;
        }

        internal bool SetTorn(ushort id,ushort key,bool torn)
        {
            var site=Find(id);
            if(site==null || !site.Parts.TryGetValue(key,out var part) || !part.CanTear ||
                (part.Condition==PanelCondition.Torn)==torn) return false;
            part.FoamSeconds=0;
            part.Condition=torn?PanelCondition.Torn:PanelCondition.Patched;
            site.Parts[key]=part;
            site.ThermalPlan();
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.Set, Key=key, Kind=part.Kind });
            return true;
        }

        internal int Stock(int peer) => stores.TryGetValue(peer,out int kg)?kg:0;
        internal bool Provisioned(int peer) => stores.ContainsKey(peer);
        internal void Provision(int peer,int kg=Issued) => stores[peer]=kg;
        // The world belongs to the host, and so does what a friend leaves in it.
        internal void Depart(int peer,int heir)
        {
            stores.Remove(peer);
            foreach(var s in sites) if(s.Owner==peer) s.Owner=heir;
        }
        internal void Clear() { Workshop=0; StoredPots.Clear(); sites.Clear(); stores.Clear(); Unread.Clear(); Visitors.Clear(); PrintDebits.Clear(); LockerReceipts.Clear(); }

        internal void Adopt(HomeSite site,IHomeWorld world)
        {
            sites.RemoveAll(s=>s.Id==site.Id);
            sites.Add(site);
            site.KeepSavedLevel=true;
            Bear(site,world);
            site.Yardwork(world);
            Settle(site);
            Heliopause.Homes.Stand(site);
            // Continue and whole crew snapshots can arrive after the plants.
            // They have no placement edits to clear an already streamed patch.
            if(Heliopause.Homes.Ledger==this)
                foreach(var part in site.Parts.Values)
                    if(!part.Framed && HomeShape.Legged(part.Kind)) Heliopause.Homes.Clear(site,part.Key);
        }
        internal void Drop(HomeSite site) => sites.Remove(site);

        internal HomeSite Create(HomeAnchor anchor,int owner)
        {
            ushort id=1;
            while(id<Homes && (Find(id)!=null || Unread.Exists(s=>s.Id==id))) id++;
            return new HomeSite { Id=id, Anchor=anchor, Owner=owner };
        }

        // Rooms follow from the parts. New rooms take the mean air of their cells.
        internal static void Settle(HomeSite site)
        {
            HomeShape.Rooms(site.Parts,site.Rooms,site.Cells);
            site.Survey();
            site.Air.Follow(site.Rooms,OutsideAir.Fair(site.Anchor.World,site.Anchor.Level),HomePower.Outside(site,BinarySystem.Time));
            FloraStarterTray.Follow(site);
            site.Number();
            site.Machines();
            site.ThermalPlan();
            site.Power.Follow(site);
        }

        // Sweep the brush (including any sliding bank) through the band where
        // the legs can reach. A tunnel below that band leaves the home alone.
        // What stands in the yard keeps its height, so its own ground stays too.
        internal bool Undercuts(int world,in GroundOp cut)
        {
            cut.Reach(out var low,out var high);
            float width=high.x-Mathf.Max(0,cut.run.x);
            float reach=HomeShape.Cell/2+width;
            foreach(var site in sites)
            {
                if(site.Anchor.World!=world) continue;
                var a=site.Local(cut.x,cut.z);
                var b=site.Local(cut.x+cut.run.x,cut.z+cut.run.z);
                var mid=(a+b)*.5f;
                var half=(b-a)*.5f;
                float dx=Mathf.Abs(half.x), dz=Mathf.Abs(half.y);
                // Separate on the two deck axes and the stroke normal.
                bool Under(Vector3 at,float wide)
                {
                    float x=mid.x-at.x, z=mid.y-at.z;
                    return Mathf.Abs(x)<=wide+dx && Mathf.Abs(z)<=wide+dz && Mathf.Abs(x*half.y-z*half.x)<=wide*(dx+dz);
                }
                // A builder's blade only shaves the bed of a pad and may pass close by.
                if(cut.form!=GroundForm.Passage)
                    foreach(var f in site.Fittings.Values)
                    {
                        if(f.Mount!=HomeMount.Ground || f.Kind is HomeKind.Pad or HomeKind.DrayOutline) continue;
                        float level=site.Anchor.Level+f.Position.y;
                        if(cut.y+high.y<level-HomeShape.Footing || cut.y+low.y>level) continue;
                        var bulk=HomeShape.Bulk(f.Kind);
                        float foot=f.Kind==HomeKind.SolarArray?HomeArray.Reach:Mathf.Max(bulk.x,bulk.z);
                        if(Under(f.Position,foot+width)) return true;
                    }
                if(Mathf.Abs(mid.x)>HomeShape.First*HomeShape.Cell+reach+dx ||
                    Mathf.Abs(mid.y)>HomeShape.First*HomeShape.Cell+reach+dz) continue;
                foreach(var part in site.Parts.Values)
                {
                    if(!HomeShape.Legged(part.Kind)) continue;
                    var at=HomeShape.Centre(part.Key);
                    float level=site.Anchor.Level+at.y;
                    if(cut.y+high.y<level-HomeShape.HighLeg || cut.y+low.y>level) continue;
                    if(Under(at,reach)) return true;
                }
            }
            return false;
        }

        // Ground under the four corners of a deck, close enough for its legs. A
        // new deck needs room below. One that stands already may lie in ground
        // that has risen since.
        internal static bool Grounded(HomeSite site,ushort key,IHomeWorld world,bool standing=false)
        {
            var at=HomeShape.Centre(key);
            float deck=site.Anchor.Level+at.y;
            for(int i=0;i<4;i++)
            {
                site.Plan(at+new Vector3(i<2?-1.4f:1.4f,0,i%2==0?-1.4f:1.4f),out double e,out double n);
                if(!world.Ground(site.Anchor.World,e,n,out float y) || !standing && deck-y<HomeShape.LowLeg-.001f || deck-y>HomeShape.HighLeg+.001f) return false;
            }
            return true;
        }

        // The ground may have changed since the home was built, by an impact, by
        // digging or by a new version of the planet. If it has come up under a
        // deck, or gone from under all of them, the home moves to the level
        // where the most decks find ground again, by the shortest way.
        internal bool Reseat(HomeSite site,IHomeWorld world)
        {
            var spans=new List<(float low,float high)>();
            float level=site.Anchor.Level;
            bool risen=false;
            Spans(site,world.Ground,spans);
            foreach(var s in spans) risen|=level<s.low-.001f;
            int best=Held(spans,level);
            // Waking a saved home over an old pit is not a new excavation.
            // Keep its height until a deck finds support again. Recompute
            // bearings even in the meantime so edits use the real ground.
            if(best>0) site.KeepSavedLevel=false;
            bool moved=false;
            if(spans.Count>0 && (risen || best==0))
                foreach(var s in spans)
                    foreach(float l in new[]{s.low+.01f,s.high-.01f})
                    {
                        if(site.KeepSavedLevel && l<level) continue;
                        int held=Held(spans,l);
                        if(held<best || held==best && (!moved || Mathf.Abs(l-level)>=Mathf.Abs(site.Anchor.Level-level))) continue;
                        best=held;
                        site.Anchor.Level=l;
                        moved=true;
                    }
            // Plates lie on the ground and do not rise with the house.
            if(moved) foreach(var pad in site.Pads.Values) pad.Lift=(short)Mathf.Clamp(pad.Lift+(level-site.Anchor.Level)*1000,-32000,32000);
            Bear(site,world);
            return moved;
        }

        internal delegate bool GroundAt(int world,double east,double north,out float height);
        internal static int Held(List<(float low,float high)> spans,float l) { int n=0; foreach(var s in spans) if(l>=s.low-.001f && l<=s.high+.001f) n++; return n; }

        // The levels at which the legs of each lowest deck find ground. Says how
        // many decks there are, also those over water.
        internal static int Spans(HomeSite site,GroundAt ground,List<(float low,float high)> spans)
        {
            int decks=0;
            foreach(var p in site.Parts.Values)
            {
                if(HomeShape.Slot(p.Key)!=HomeShape.Floor || !HomeShape.Legged(p.Kind)) continue;
                bool lowest=true;
                for(int s=HomeShape.Storey(p.Key)-1;s>=0 && lowest;s--) lowest=!site.Parts.ContainsKey(HomeShape.Key(HomeShape.X(p.Key),HomeShape.Z(p.Key),s,HomeShape.Floor));
                if(!lowest) continue;
                decks++;
                var at=HomeShape.Centre(p.Key);
                float least=float.NegativeInfinity, most=float.PositiveInfinity;
                bool dry=true;
                for(int i=0;i<9 && dry;i++)
                {
                    site.Plan(at+new Vector3((i%3-1)*1.4f,0,(i/3-1)*1.4f),out double e,out double n);
                    if(!(dry=ground(site.Anchor.World,e,n,out float y))) break;
                    bool corner=i%3!=1 && i/3!=1;
                    least=Mathf.Max(least,y+(corner?HomeShape.LowLeg:.10f)-at.y);
                    if(corner) most=Mathf.Min(most,y+HomeShape.HighLeg-at.y);
                }
                if(dry) spans.Add((least,most));
            }
            return decks;
        }

        // Highest of 25 samples, so that no hump comes up through a floor.
        internal static bool Relief(HomeSite site,ushort key,IHomeWorld world,out float low,out float high)
        {
            var at=HomeShape.Centre(key);
            low=float.PositiveInfinity;
            high=float.NegativeInfinity;
            for(int i=0;i<25;i++)
            {
                site.Plan(at+new Vector3((i%5-2)*.75f,0,(i/5-2)*.75f),out double e,out double n);
                if(!world.Ground(site.Anchor.World,e,n,out float y)) return false;
                low=Mathf.Min(low,y);
                high=Mathf.Max(high,y);
            }
            return true;
        }

        internal static int Carried(ItemStore pack) => (pack?.Holds(Inventory.Tool.Kit)??0)*Items.KitKg;

        internal HomeRefusal Commit(in HomeEdit edit,IHomeWorld world,out HomeSite site) => Commit(edit,world,out site,null);

        // Bars within reach: the pack, and the stores of the own ship if it stands near.
        internal static HomeCost Bars(ItemStore pack,ItemStore ship) => new(0,Held(pack,ship,Substance.Steel),Held(pack,ship,Substance.Glass),
            Held(pack,ship,Substance.Aluminium),Held(pack,ship,Substance.Wire),Held(pack,ship,Substance.Cells),
            Held(pack,ship,Substance.Carbon),Held(pack,ship,Substance.Alloy));
        static int Held(ItemStore pack,ItemStore ship,Substance s) => (pack?.Holds(Stuff.Item(s))??0)+(ship?.Holds(Stuff.Item(s))??0);
        // Moves bars after a run. Says how many found no room.
        static int Shift(ItemStore pack,ItemStore ship,Substance s,int n)
        {
            var item=Stuff.Item(s);
            for(;n<0;n++) if(!pack.Take(item)) ship?.Take(item);
            if(n>0) n-=pack.Put(item,n,-1,Inventory.BeltSize);
            if(n>0 && ship!=null) n-=ship.Put(item,n,-1);
            return n;
        }
        // Bars of the last edit that found no room and lie in the building stock now, by their weight.
        internal int Spilled { get; private set; }

        internal static int Shift(ItemStore pack,ItemStore ship,in HomeCost delta) =>
            Shift(pack,ship,Substance.Steel,delta.Steel)+Shift(pack,ship,Substance.Glass,delta.Glass)+
            Shift(pack,ship,Substance.Aluminium,delta.Aluminium)+Shift(pack,ship,Substance.Wire,delta.Wire)+
            Shift(pack,ship,Substance.Cells,delta.Cells)+Shift(pack,ship,Substance.Carbon,delta.Carbon)+
            Shift(pack,ship,Substance.Alloy,delta.Alloy);

        // Guest building runs transfer crates separately. Pack crafting settles them in its numbered receipt.
        internal HomeRefusal Commit(in HomeEdit edit,IHomeWorld world,out HomeSite site,ItemStore pack,ItemStore ship=null,bool carry=true)
        {
            Spilled=0;
            if(edit.Action==HomeAction.Craft) return Craft(edit,world,pack,out site);
            site=Find(edit.Site);
            if(edit.Site==0)
            {
                if(edit.Action is not (HomeAction.Place or HomeAction.Bundle or HomeAction.Set or HomeAction.Strip or HomeAction.Section) || !edit.Anchor.Valid) return HomeRefusal.Changed;
                site=Create(edit.Anchor,edit.Peer);
            }
            else if(site==null) return HomeRefusal.Changed;
            else if(!world.Ready(site)) return HomeRefusal.CatchingUp;
            if(edit.Action is not (HomeAction.SetState or HomeAction.Cable or HomeAction.Lift or HomeAction.Print or HomeAction.ShipOrder or HomeAction.Oil) && !world.MayBuild(edit.Peer,site.Owner)) return HomeRefusal.Owner;
            var change=new HomeChange { Action=edit.Action, Key=edit.Key, Fitting=edit.Fitting, Kind=edit.Kind,
                State=edit.Action==HomeAction.Bundle?(byte)(edit.Amount&15):edit.State };
            // A run can roll back if the last affordable face leaves a roof unsupported.
            // Reserve whole crates here and open them only once the work stands.
            int carried=carry && edit.Action is HomeAction.Place or HomeAction.Set or HomeAction.Frame or HomeAction.Expand or HomeAction.Print?Carried(pack):0, left=carried;
            // Bars are only counted until then as well, so a run that rolls back has moved none.
            if(ship!=null)
            {
                site.Plan(Vector3.zero,out double e,out double n);
                if(!world.ShipNear(edit.Peer,site.Anchor.World,e,n)) ship=null;
            }
            var had=Creative?default:Bars(pack,ship);
            // A null purse skips bar checks. Pay also skips both debits and refunds.
            HomeCost? bars=!Creative && pack!=null?had:null;
            var no=edit.Action switch
            {
                HomeAction.Unpack when edit.Site!=0 && edit.Fitting==0 && edit.Revision==site.Revision &&
                    pack!=null && edit.State<Inventory.BeltSize && pack.Takes(edit.State,Inventory.Tool.Fitting) &&
                    pack.Slots[edit.State].Valid && pack.Slots[edit.State].Item==Inventory.Tool.Fitting && pack.Slots[edit.State].Fitting==edit.Kind=>
                    Fit(site,edit,world,ref change,ref left,ref bars),
                HomeAction.Repack when edit.Revision==site.Revision && pack!=null=>
                    Unfit(site,edit,world,ref change,ref bars,pack),
                HomeAction.DeployArray when edit.Kind==HomeKind.SolarArray && edit.Revision==site.Revision=>
                    Fit(site,edit,world,ref change,ref left,ref bars),
                HomeAction.PackArray when edit.Found==HomeKind.SolarArray && edit.Revision==site.Revision=>
                    Unfit(site,edit,world,ref change,ref bars),
                HomeAction.Place=>HomeShape.Fitted(edit.Kind)?Fit(site,edit,world,ref change,ref left,ref bars):Set(site,One(edit,edit.Kind),world,ref change,ref left,ref bars),
                HomeAction.Remove=>edit.Fitting!=0?Unfit(site,edit,world,ref change,ref bars):Set(site,One(edit,HomeKind.None),world,ref change,ref left,ref bars),
                HomeAction.Set=>Set(site,edit,world,ref change,ref left,ref bars),
                HomeAction.Move=>Move(site,edit,world),
                HomeAction.Bundle=>Bundle(site,edit,world),
                HomeAction.SetState=>SetState(site,edit,world,ref change),
                HomeAction.Name=>Rename(site,edit,world),
                HomeAction.Haul=>Haul(site,edit,world),
                HomeAction.Fold=>Fold(site,edit,world,ref change),
                HomeAction.Cable=>Cable(site,edit,world,ref change),
                HomeAction.Repair=>Repair(site,edit,world),
                HomeAction.Lift=>Lift(site,edit,world),
                HomeAction.Expand=>Expand(site,edit,world,ref left,ref bars),
                HomeAction.Oil=>Oil(site,edit,world,pack),
                HomeAction.ShipOrder=>ShipOrder(site,edit,world,ref bars),
                HomeAction.Print=>Print(site,edit,world,ref left,ref bars),
                HomeAction.Frame=>Order(site,edit,world,ref left,ref bars),
                HomeAction.Strip or HomeAction.Section=>Strip(site,edit,world,ref change),
                _=>HomeRefusal.Changed
            };
            if(no!=HomeRefusal.None) return no;
            if(edit.Action==HomeAction.Unpack)
            {
                pack.Slots[edit.State]=default;
                pack.Revision++;
            }
            for(int kg=left;kg<carried;kg+=Items.KitKg) pack.Take(Inventory.Tool.Kit);
            if(bars is HomeCost now)
            {
                Spilled=Shift(pack,ship,now-had);
                if(Spilled>0) Pay(site,edit.Peer,-Spilled,world,!site.Standing && site.Fittings.Count==0);
            }
            site.Revision++;
            if(edit.Site==0) Open(site,edit.Peer);
            if(edit.Action is HomeAction.Unpack or HomeAction.Repack or HomeAction.PackArray or HomeAction.DeployArray or HomeAction.Place or HomeAction.Strip or HomeAction.Section or HomeAction.Remove or HomeAction.Move or HomeAction.Bundle or HomeAction.Fold or HomeAction.Set)
            {
                Settle(site);
                Heliopause.Homes.Stand(site);
                CheckWorkshop(site);
            }
            if(edit.Action==HomeAction.Bundle) Reward?.Invoke(edit.Peer,Experience.Build,(int)HomeKind.FieldFloor);
            if(edit.Action==HomeAction.Place) Reward?.Invoke(edit.Peer,Experience.Build,(int)edit.Kind);
            if(edit.Action==HomeAction.Set && edit.Run!=null)
                foreach(var wish in edit.Run)
                    if(wish.Seen==HomeKind.None) Reward?.Invoke(edit.Peer,Experience.Build,(int)wish.Kind);
            if(edit.Action==HomeAction.Cable && site.Has(HomeKind.Furnace)) CheckPower(site);
            if(edit.Action==HomeAction.SetState) site.ThermalPlan();
            // A shelter opens with the charge that it was folded with.
            if(edit.Action==HomeAction.Bundle && edit.Amount>>4 is >0 and <=120)
                foreach(var part in Kit(edit.Key,edit.Amount&3,edit.Amount>>2&3))
                    if(part.Kind==HomeKind.FieldDoor) site.Power.Set(part.Key,false,(edit.Amount>>4)*.01);
            Changed?.Invoke(site,change);
            // Nothing is left of a home whose last part and last kilogram are gone.
            if(!site.Kept && site.Stock==0) sites.Remove(site);
            return HomeRefusal.None;
        }

        // A new home takes over what an earlier one nearby left lying in stock.
        void Open(HomeSite site,int peer)
        {
            for(int i=sites.Count-1;i>=0;i--)
            {
                var old=sites[i];
                if(old.Kept || old.Owner!=peer || old.Anchor.World!=site.Anchor.World ||
                    old.Local(site.Anchor.East,site.Anchor.North).magnitude>Hose) continue;
                site.Stock+=old.Stock;
                sites.RemoveAt(i);
            }
            sites.Add(site);
        }

        static bool Seen(HomeSite site,in HomeEdit edit)
        {
            if(site.Revision==edit.Revision) return true;
            var now=site.Parts.TryGetValue(edit.Key,out var p)?p:default;
            return now.Kind==edit.Found && now.State==edit.FoundState;
        }

        // From the home, the asker's ship, then carried crates. A refund goes to the
        // owner's ship if it is near and otherwise stays with the home, whoever
        // took the part down.
        HomeRefusal Pay(HomeSite site,int peer,int kg,IHomeWorld world,bool last=false)
        {
            int carried=0;
            return Pay(site,peer,kg,world,ref carried,last);
        }

        HomeRefusal Pay(HomeSite site,int peer,int kg,IHomeWorld world,ref int carried,bool last=false)
        {
            if(Creative) return HomeRefusal.None;
            site.Plan(Vector3.zero,out double e,out double n);
            if(kg<=0) peer=site.Owner;
            bool ship=stores.ContainsKey(peer) && world.ShipNear(peer,site.Anchor.World,e,n);
            if(kg<=0)
            {
                if(ship && last)
                {
                    stores[peer]+=site.Stock-kg;
                    site.Stock=0;
                }
                else if(ship) stores[peer]-=kg;
                else site.Stock-=kg;
                return HomeRefusal.None;
            }
            int near=site.Stock;
            // The first deck may use what an earlier home left lying here.
            if(site.Revision==0)
                foreach(var old in sites)
                    if(!old.Kept && old.Owner==peer && old.Anchor.World==site.Anchor.World && old.Local(e,n).magnitude<=Hose) near+=old.Stock;
            return Spend(site,peer,kg,near,ship?stores[peer]:0,ref carried);
        }

        internal static (int home,int ship,int shortfall,int opened) BlockPayment(int kg,int near,int aboard)
        {
            int own=Math.Min(near,kg), shipped=Math.Min(aboard,kg-own), shortfall=kg-own-shipped;
            int opened=(shortfall+Items.KitKg-1)/Items.KitKg*Items.KitKg;
            return (own,shipped,shortfall,opened);
        }

        HomeRefusal Spend(HomeSite site,int peer,int kg,int near,int aboard,ref int carried)
        {
            var (own,shipped,shortfall,opened)=BlockPayment(kg,near,aboard);
            if(shortfall>carried) return HomeRefusal.Stock;
            // Away from a home, keep change on the pilot's stock account.
            if(site==null && opened>shortfall && !Provisioned(peer)) return HomeRefusal.Changed;
            carried-=opened;
            if(site==null)
            {
                if(opened>shortfall) stores[peer]+=opened-shortfall;
            }
            else site.Stock+=opened-shortfall-own;
            if(shipped>0) stores[peer]-=shipped;
            return HomeRefusal.None;
        }

        internal int Within(int peer,HomeSite site,IHomeWorld world)
        {
            site.Plan(Vector3.zero,out double e,out double n);
            int kg=site.Stock;
            if(site.Revision==0)
                foreach(var old in sites)
                    if(!old.Kept && old.Owner==peer && old.Anchor.World==site.Anchor.World && old.Local(e,n).magnitude<=Hose) kg+=old.Stock;
            return kg+(world.ShipNear(peer,site.Anchor.World,e,n)?Stock(peer):0);
        }

        // Everything that one face has to do with the world and with what hangs
        // there. Whether the rest carries it is asked for all of a run at once.
        // Quest guidance checks a destination before the pilot walks into reach.
        HomeRefusal Check(HomeSite site,int peer,in HomePart was,in HomePart now,IHomeWorld world,bool moving=false,bool guidance=false)
        {
            var at=HomeShape.Centre(now.Key);
            if(!guidance && !world.Reaches(peer,site,at)) return HomeRefusal.Reach;
            if(was.Framed && site.Reserved(was.Key)) return HomeRefusal.Busy;
            bool had=was.Kind!=HomeKind.None, other=was.Kind!=now.Kind;
            if(other && was.Kind==HomeKind.FieldDoor && site.WiredDoor(was.Key)) return HomeRefusal.Plugged;
            if(now.Kind==HomeKind.None || !was.Framed && now.Framed && had)
                if(Strips(site,peer,world) is var no && no!=HomeRefusal.None) return no;
            if(now.Kind==HomeKind.None) return Hung(site,now.Key)?HomeRefusal.Hung:Celled(site,was,world)?HomeRefusal.Cell:HomeRefusal.None;
            if(site.Revision==0 && sites.Count+Unread.Count>=Homes) return HomeRefusal.Homes;
            if(HomeShape.Upright(now.Kind) && other)
                foreach(var f in site.Fittings.Values)
                    if(HomeShape.Cuts(f,now.Key,now.Kind) is var cut && cut!=HomeRefusal.None) return cut;
            if(had && (other && HomeShape.Upright(now.Kind) || now.Framed) && Hung(site,now.Key)) return HomeRefusal.Hung;
            if(!other && now.Kind is HomeKind.Door or HomeKind.Window && was.Is(HomePart.Flipped)!=now.Is(HomePart.Flipped))
                foreach(var f in site.Fittings.Values)
                    if(HomeShape.Host(f,out var host) && host==now.Key && !HomeShape.HoldsPlate(now,f,false)) return HomeRefusal.Hung;
            if(had && other && Celled(site,was,world)) return HomeRefusal.Cell;
            if(had)
            {
                // Something may have come to stand in an open frame. Whoever walks
                // through it is no reason, since a wall turns solid behind them.
                if(!was.Framed || now.Framed || !HomeShape.Upright(now.Kind)) return HomeRefusal.None;
                var inside=world.Blocked(site,now.Key,now.Kind);
                return inside is HomeRefusal.Occupied or HomeRefusal.Tree?HomeRefusal.None:inside;
            }
            if(HomeShape.Slot(now.Key)==HomeShape.Floor && (Over(site,at) || Paved(site,at))) return HomeRefusal.Room;
            if(HomeShape.Level(now.Kind))
            {
                if(Beside(site,now.Key) is var foreign && foreign!=HomeRefusal.None) return foreign;
                bool dry=Relief(site,now.Key,world,out float low,out float high);
                if(HomeShape.Storey(now.Key)<=HomeShape.Ground && (!dry || low<.25f)) return HomeRefusal.Water;
                if(dry && high>site.Anchor.Level+at.y-.10f) return HomeRefusal.GroundHigh;
            }
            var way=world.Blocked(site,now.Key,now.Kind);
            return way==HomeRefusal.Occupied && now.Framed && HomeShape.Upright(now.Kind) && !moving?HomeRefusal.None:way;
        }

        // Check without changing anything. The preview asks this every frame
        // that its place changes, and Commit asks it again.
        internal HomeRefusal Test(HomeSite site,in HomeEdit edit,IHomeWorld world,bool guidance=false)
        {
            if(!HomeShape.Fits(edit.Kind,edit.Key)) return HomeRefusal.Loose;
            if(!world.MayBuild(edit.Peer,site.Owner)) return HomeRefusal.Owner;
            bool had=site.Parts.TryGetValue(edit.Key,out var old), moving=edit.Action==HomeAction.Move;
            if(!had && !moving && site.Parts.Count>=HomeShape.Parts) return HomeRefusal.PartsFull;
            if(moving && had) return HomeRefusal.Room;
            var now=new HomePart(edit.Key,edit.Kind,edit.State);
            var no=Check(site,edit.Peer,old,now,world,moving,guidance);
            if(no!=HomeRefusal.None || had && old.Kind==edit.Kind) return no;
            // Support with the part in place, and without the one it came from.
            site.Parts[edit.Key]=now;
            HomePart lifted=default;
            if(moving && site.Parts.TryGetValue(edit.From,out lifted)) site.Parts.Remove(edit.From);
            ushort asked=edit.Key;
            HomeShape.Support(site.Parts,key=>Grounded(site,key,world,had || key!=asked),probe);
            bool held=probe.ContainsKey(edit.Key), rests=Fell(site);
            if(moving && lifted.Kind!=HomeKind.None) site.Parts[edit.From]=lifted;
            if(had) site.Parts[edit.Key]=old;
            else site.Parts.Remove(edit.Key);
            if(!held) return HomeShape.Legged(edit.Kind) && site.Parts.Count==0?HomeRefusal.Steep:HomeRefusal.Loose;
            return rests?HomeRefusal.Bearing:HomeRefusal.None;
        }

        static bool Celled(HomeSite site,in HomePart part,IHomeWorld world) =>
            part.Kind==HomeKind.FieldDoor && HomeShape.Socket(part.State) is >=0 and int n && world.Celled(site.Slot(n));
        static bool Celled(HomeSite site,in HomeFitting dock,IHomeWorld world) => dock.Kind==HomeKind.Dock &&
            HomeShape.Socket(dock.State) is >=0 and int n && (world.Celled(site.Slot(n)) || world.Celled(site.Slot(n+1)));

        // A new floor would cut through a panel, a mast or whatever stands on
        // the ground there, or take its sky.
        static bool Over(HomeSite site,Vector3 floor)
        {
            foreach(var f in site.Fittings.Values)
            {
                if(f.Mount!=HomeMount.Ground && !HomeShape.Skyward(f.Kind) || f.Kind is HomeKind.Pad or HomeKind.Charger) continue;
                if(f.Kind==HomeKind.Greenhouse)
                {
                    if(Greenhouse.AcrossCell(f,floor)) return true;
                    continue;
                }
                var p=f.Position-floor;
                var bulk=HomeShape.Bulk(f.Kind);
                if(Mathf.Abs(p.x)<1.5f+bulk.x && Mathf.Abs(p.z)<1.5f+bulk.z && (p.y<-.1f || f.Mount==HomeMount.Ground)) return true;
            }
            return false;
        }

        static bool Hung(HomeSite site,ushort key)
        {
            foreach(var f in site.Fittings.Values) if(HomeShape.Host(f,out var host) && host==key) return true;
            return false;
        }

        // True if a part that was held no longer is.
        bool Fell(HomeSite site)
        {
            foreach(var key in site.Bearing.Keys)
                if(site.Parts.ContainsKey(key) && !probe.ContainsKey(key)) return true;
            return false;
        }

        void Bear(HomeSite site,IHomeWorld world) => HomeShape.Support(site.Parts,key=>Grounded(site,key,world,true),site.Bearing);

        // Two lattices may stand side by side but never through each other.
        // Strangers leave ten metres.
        HomeRefusal Beside(HomeSite site,ushort key)
        {
            var at=HomeShape.Centre(key);
            site.Plan(at,out double e,out double n);
            foreach(var other in sites)
            {
                if(other.Id==site.Id || other.Anchor.World!=site.Anchor.World || !other.Standing) continue;
                var p=other.Local(e,n);
                if(p.sqrMagnitude>150*150) continue;
                bool own=other.Owner==site.Owner;
                float half=HomeShape.Cell/2, room=own?0:Neighbour;
                foreach(var part in other.Parts.Keys)
                {
                    if(HomeShape.Slot(part)!=HomeShape.Floor) continue;
                    var q=HomeShape.Centre(part);
                    if(HomeShape.Crossed(new Vector2(q.x,q.z),0,Vector2.one*(half+room),p,site.Anchor.Heading-other.Anchor.Heading,Vector2.one*half))
                        return own?HomeRefusal.Room:HomeRefusal.Owner;
                }
            }
            return HomeRefusal.None;
        }

        // One panel is a run of one.
        static HomeEdit One(HomeEdit edit,HomeKind kind)
        {
            edit.Run=new[]{ new HomeWish { Key=edit.Key, Kind=kind, State=edit.State, Seen=edit.Found, SeenState=edit.FoundState } };
            return edit;
        }

        // How many faces the last run has changed, and why the first of the others was left as it is.
        internal int Faces { get; private set; }
        internal HomeRefusal Left { get; private set; }
        readonly List<(HomePart was,HomePart now)> plan=new(), waiting=new();
        readonly Dictionary<ushort,bool> footing=new();
        readonly HashSet<ushort> once=new();

        // The faces of a run that can be as they are wanted, in the order in which
        // they are paid. The preview of a room asks this, and so does Set. Faces that
        // cannot are left out and the rest stands.
        internal IReadOnlyList<(HomePart was,HomePart now)> Weigh(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            plan.Clear();
            waiting.Clear();
            footing.Clear();
            once.Clear();
            Left=HomeRefusal.None;
            void No(HomeRefusal why) { if(Left==HomeRefusal.None) Left=why; }
            if(edit.Run==null || edit.Run.Length is 0 or >HomeWish.Most) { No(HomeRefusal.Changed); return plan; }
            if(!world.MayBuild(edit.Peer,site.Owner)) { No(HomeRefusal.Owner); return plan; }
            bool same=site.Revision==edit.Revision, shape=false;
            int count=site.Parts.Count;
            foreach(var wish in edit.Run)
            {
                var now=wish.Want;
                if(!once.Add(now.Key)) { No(HomeRefusal.Changed); continue; }
                if(!site.Parts.TryGetValue(now.Key,out var was)) was=new HomePart(now.Key,HomeKind.None);
                if(!same && !was.Alike(new HomePart(wish.Key,wish.Seen,wish.SeenState))) { No(HomeRefusal.Changed); continue; }
                // The panels of a shelter only come out of a kit.
                if(HomeShape.Fabric(now.Kind) || now.Kind==HomeKind.None && was.Kind==HomeKind.None) { No(HomeRefusal.Changed); continue; }
                if(now.Kind!=HomeKind.None && !HomeShape.Fits(now.Kind,now.Key)) { No(HomeRefusal.Loose); continue; }
                now.State=(byte)(now.Kind==HomeKind.None?0:now.State&(HomePart.Flipped|(HomeShape.Painted(now.Kind)?HomePart.Paint:0)|(HomeShape.Framable(now.Kind)?HomePart.Frame:0)));
                // Keep the door's position and setting when repainting or turning it.
                if(was.Kind==now.Kind && !was.Framed && !now.Framed)
                {
                    now.State|=(byte)(was.State&(HomePart.Open|HomePart.AutoClose));
                    now.Condition=was.Condition;
                    now.FoamSeconds=was.FoamSeconds;
                }
                if(was.Kind==now.Kind && was.State==now.State) { No(HomeRefusal.Changed); continue; }
                if(was.Kind==HomeKind.None && count>=HomeShape.Parts) { No(HomeRefusal.PartsFull); continue; }
                var no=Check(site,edit.Peer,was,now,world);
                if(no!=HomeRefusal.None) { No(no); continue; }
                count+=(now.Kind!=HomeKind.None?1:0)-(was.Kind!=HomeKind.None?1:0);
                shape|=was.Kind!=now.Kind;
                waiting.Add((was,now));
            }
            // Closing and painting leave every load where it is.
            if(!shape) { plan.AddRange(waiting); return plan; }
            Bearings(site,world);
            void Put(in HomePart part) { if(part.Kind==HomeKind.None) site.Parts.Remove(part.Key); else site.Parts[part.Key]=part; }
            void Hold() => HomeShape.Support(site.Parts,key=>Stands(site,key,world),probe);
            // What stands on the ground nearby still belongs to a home.
            bool Falls() => Fell(site) || site.Parts.Count==0 && site.Leaning;
            foreach(var (_,now) in waiting) Put(now);
            Hold();
            if(!Falls())
            {
                foreach(var pair in waiting)
                {
                    if(pair.now.Kind==HomeKind.None || probe.ContainsKey(pair.now.Key)) { plan.Add(pair); continue; }
                    No(HomeShape.Legged(pair.now.Kind) && site.Bearing.Count==0?HomeRefusal.Steep:HomeRefusal.Loose);
                }
                foreach(var (was,_) in waiting) Put(was);
                Order();
                return plan;
            }
            // Something would come down. Then one after another, from the top, as
            // long as another one can go.
            foreach(var (was,_) in waiting) Put(was);
            waiting.Sort((a,b)=>Turn(a).CompareTo(Turn(b)));
            var fault=HomeRefusal.None;
            for(bool more=true;more && waiting.Count>0;)
            {
                more=false;
                fault=HomeRefusal.None;
                for(int i=0;i<waiting.Count;i++)
                {
                    var (was,now)=waiting[i];
                    Put(now);
                    Hold();
                    bool carried=now.Kind==HomeKind.None || probe.ContainsKey(now.Key), held=carried && !Falls();
                    foreach(var done in plan) held&=done.now.Kind==HomeKind.None || probe.ContainsKey(done.now.Key);
                    if(!held)
                    {
                        if(fault==HomeRefusal.None) fault=carried?HomeRefusal.Bearing:HomeRefusal.Loose;
                        Put(was);
                        continue;
                    }
                    plan.Add((was,now));
                    waiting.RemoveAt(i--);
                    more=true;
                }
            }
            if(waiting.Count>0) No(fault);
            Hold();
            foreach(var (was,_) in plan) Put(was);
            Order();
            return plan;

            // Down from the top, then what is changed in place, then up from the ground.
            static int Turn(in (HomePart was,HomePart now) face)
            {
                int height=2*HomeShape.Storey(face.now.Key)+(HomeShape.Slot(face.now.Key)==HomeShape.Floor?0:1);
                return face.now.Kind==HomeKind.None?-height:face.was.Kind!=HomeKind.None?100:200+height;
            }
            // Of new floors, first those that carry the others. So whatever the stock
            // reaches stands by itself.
            void Order()
            {
                waiting.Clear();
                waiting.AddRange(plan);
                plan.Clear();
                var place=new int[waiting.Count];
                var by=new int[waiting.Count];
                for(int i=0;i<by.Length;i++)
                {
                    by[i]=i;
                    int load=probe.TryGetValue(waiting[i].now.Key,out int b)?HomeShape.Bearing-b:0;
                    place[i]=(Turn(waiting[i])*8+(waiting[i].now.Key==HomeShape.Origin?0:1+load))*HomeWish.Most+i;
                }
                Array.Sort(place,by);
                foreach(int i in by) plan.Add(waiting[i]);
            }
        }

        // Bearing as it was before the run, over the same ground.
        void Bearings(HomeSite site,IHomeWorld world) { foreach(var p in site.Parts.Values) if(HomeShape.Legged(p.Kind)) footing[p.Key]=Grounded(site,p.Key,world,true); }
        bool Stands(HomeSite site,ushort key,IHomeWorld world)
        {
            if(!footing.TryGetValue(key,out bool stands)) footing[key]=stands=Grounded(site,key,world);
            return stands;
        }

        HomeRefusal Set(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change,ref int carried,ref HomeCost? bars)
        {
            Faces=0;
            change.Action=HomeAction.Set;
            change.Fitting=0;
            // A home begins with the deck that its lattice is measured from.
            if(site.Parts.Count==0 && (edit.Site!=0 || edit.Run==null || !Array.Exists(edit.Run,w=>w.Key==HomeShape.Origin && HomeShape.Legged(w.Kind)))) return HomeRefusal.Changed;
            Weigh(site,edit,world);
            if(plan.Count==0 || site.Parts.Count==0 && plan[0].now.Key!=HomeShape.Origin) return Left!=HomeRefusal.None?Left:HomeRefusal.Changed;
            int before=site.Stock, mine=Stock(edit.Peer), theirs=Stock(site.Owner), last=site.Parts.Count, paid=0;
            var broke=HomeRefusal.None;
            bool cleared=false, shape=false;
            foreach(var (was,now) in plan)
            {
                last+=(now.Kind!=HomeKind.None?1:0)-(was.Kind!=HomeKind.None?1:0);
                var cost=HomeCost.Of(now)-HomeCost.Of(was);
                broke=bars is HomeCost have?cost.Short(have):HomeRefusal.None;
                if(broke==HomeRefusal.None) broke=Pay(site,edit.Peer,bars.HasValue?cost.Blocks:cost.Kg,world,ref carried,last==0 && site.Fittings.Count==0);
                if(broke!=HomeRefusal.None) { if(Left==HomeRefusal.None) Left=broke; break; }
                if(bars.HasValue) bars=bars.Value-cost;
                cleared|=now.Kind==HomeKind.None || was.Kind!=HomeKind.None && was.Kind!=now.Kind;
                shape|=was.Kind!=now.Kind;
                paid++;
            }
            if(paid==0) return Left;
            var faces=plan.GetRange(0,paid);
            foreach(var (_,now) in faces) { if(now.Kind==HomeKind.None) site.Parts.Remove(now.Key); else site.Parts[now.Key]=now; }
            // What was to carry the rest may be what the stock did not reach.
            if(cleared && paid<plan.Count)
            {
                HomeShape.Support(site.Parts,key=>Stands(site,key,world),probe);
                if(probe.Count<site.Parts.Count && Fell(site))
                {
                    foreach(var (was,_) in faces) { if(was.Kind==HomeKind.None) site.Parts.Remove(was.Key); else site.Parts[was.Key]=was; }
                    site.Stock=before;
                    if(stores.ContainsKey(edit.Peer)) stores[edit.Peer]=mine;
                    if(stores.ContainsKey(site.Owner)) stores[site.Owner]=theirs;
                    return broke;
                }
            }
            if(shape) Bear(site,world);
            Faces=paid;
            change.Faces=faces.ToArray();
            (change.Key,change.Kind,change.State)=(faces[0].now.Key,faces[0].now.Kind,faces[0].now.State);
            return HomeRefusal.None;
        }

        // A friend builds along at any time, but takes nothing down behind the
        // owner's back.
        internal static HomeRefusal Strips(HomeSite site,int peer,IHomeWorld world) =>
            peer==site.Owner || world.Present(site.Owner,site)?HomeRefusal.None:HomeRefusal.Absent;

        HomeRefusal Move(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            if(edit.Fitting!=0)
            {
                if(!site.Fittings.TryGetValue(edit.Fitting,out var fitting)) return HomeRefusal.Changed;
                if(fitting.Kind==HomeKind.Greenhouse || world.HasFounders(site.Id,fitting.Id)) return HomeRefusal.Load;
                if(fitting.Kind==HomeKind.DrayOutline && (site.SlipState(fitting.Id)>0 ||
                    HomeShipOrder.Builder(site,fitting.Id)!=null)) return HomeRefusal.ShipOrdered;
                // Plates that lie are taken up, not shifted, and robots move from their bays.
                if(fitting.Kind==HomeKind.Pad || site.Crews.TryGetValue(edit.Fitting,out var crew) && !crew.Idle) return HomeRefusal.Busy;
                var spot=edit.Spot;
                (spot.Id,spot.Kind,spot.State)=(fitting.Id,fitting.Kind,fitting.State);
                if(spot.Kind==HomeKind.Thermometer && !site.OnWindow(spot)) spot.State&=HomeFitting.FromCase;
                spot.OilGrams=fitting.OilGrams;
                spot.PackedBin=fitting.PackedBin;
                var bad=TestFit(site,spot,edit.Peer,world);
                if(bad!=HomeRefusal.None) return bad;
                site.Fittings[edit.Fitting]=spot;
                return HomeRefusal.None;
            }
            if(edit.Key==edit.From || !Seen(site,edit) || !site.Parts.TryGetValue(edit.From,out var part) || part.Kind!=edit.Kind) return HomeRefusal.Changed;
            if(part.Framed && site.Reserved(part.Key)) return HomeRefusal.Busy;
            if(Hung(site,edit.From)) return HomeRefusal.Hung;
            if(site.WiredDoor(part.Key)) return HomeRefusal.Plugged;
            if(Celled(site,part,world)) return HomeRefusal.Cell;
            var no=Test(site,edit,world);
            if(no!=HomeRefusal.None) return no;
            site.Parts.Remove(edit.From);
            if(part.Kind==HomeKind.FieldDoor) site.Power.MoveReserve(edit.From,edit.Key);
            part.Key=edit.Key;
            part.State=(byte)(edit.State&HomePart.Flipped|part.State&~HomePart.Flipped);
            site.Parts[edit.Key]=part;
            Bear(site,world);
            return HomeRefusal.None;
        }

        static HomePart KitSide(ushort cell,int side,HomeKind kind) =>
            new(HomeShape.Edge(cell,side,HomeShape.Storey(cell)),kind,(byte)(side is 0 or 1?HomePart.Flipped:0));

        internal static HomePart KitDoor(ushort cell,int door) => KitSide(cell,door,HomeKind.FieldDoor);

        // The six faces of a folded shelter, in the order they open: floor,
        // the wall that takes the wind, the others, the door and the roof.
        internal static HomePart[] Kit(ushort cell,int door,int windward)
        {
            var parts=new HomePart[6];
            int n=0;
            parts[n++]=new HomePart(cell,HomeKind.FieldFloor);
            if(windward==door) windward=(door+2)%4;
            parts[n++]=KitSide(cell,windward,HomeKind.FieldWall);
            for(int side=0;side<4;side++) if(side!=windward && side!=door) parts[n++]=KitSide(cell,side,HomeKind.FieldWall);
            parts[n++]=KitDoor(cell,door);
            parts[n]=new HomePart((ushort)(cell+(1<<10)),HomeKind.FieldRoof);
            return parts;
        }

        // Amount carries the side of the door, the side the wind is on and the
        // hundredths of a kWh left in a kit from an older journey.
        internal HomeRefusal TestBundle(HomeSite site,in HomeEdit edit,IHomeWorld world,bool guidance=false)
        {
            if(!HomeShape.Legal(edit.Key) || HomeShape.Slot(edit.Key)!=HomeShape.Floor || HomeShape.Storey(edit.Key)+1>=HomeShape.Storeys) return HomeRefusal.Loose;
            if(site.Parts.Count+6>HomeShape.Parts) return HomeRefusal.PartsFull;
            foreach(var part in Kit(edit.Key,edit.Amount&3,edit.Amount>>2&3))
                if(site.Parts.ContainsKey(part.Key)) return HomeRefusal.Room;
            var floor=edit;
            floor.Kind=HomeKind.FieldFloor;
            var no=Test(site,floor,world,guidance);
            return no!=HomeRefusal.None?no:world.Blocked(site,(ushort)(edit.Key+(1<<10)),HomeKind.FieldRoof);
        }

        HomeRefusal Bundle(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            if(edit.Site==0 && edit.Key!=HomeShape.Origin) return HomeRefusal.Changed;
            var no=TestBundle(site,edit,world);
            if(no!=HomeRefusal.None) return no;
            foreach(var part in Kit(edit.Key,edit.Amount&3,edit.Amount>>2&3)) site.Parts[part.Key]=part;
            Bear(site,world);
            return HomeRefusal.None;
        }

        // The cell of an untouched shelter that this panel belongs to.
        internal static bool Whole(HomeSite site,ushort key,out ushort cell)
        {
            cell=0;
            if(!site.Parts.TryGetValue(key,out var part) || !HomeShape.Fabric(part.Kind)) return false;
            Span<ushort> near=stackalloc ushort[2];
            int n=0, slot=HomeShape.Slot(key), s=HomeShape.Storey(key);
            if(slot==HomeShape.Floor) { near[n++]=key; if(s>0) near[n++]=(ushort)(key-(1<<10)); }
            else for(int side=0;side<2;side++) if(HomeShape.Beside(key,side,out var floor)) near[n++]=floor;
            for(int i=0;i<n;i++)
            {
                HomeKind Of(ushort k) => site.Parts.TryGetValue(k,out var p)?p.Kind:HomeKind.None;
                int doors=0, walls=0;
                for(int side=0;side<4;side++)
                {
                    var kind=Of(HomeShape.Edge(near[i],side,HomeShape.Storey(near[i])));
                    if(kind==HomeKind.FieldDoor) doors++;
                    else if(kind==HomeKind.FieldWall) walls++;
                }
                if(Of(near[i])!=HomeKind.FieldFloor || doors!=1 || walls!=3 || HomeShape.Storey(near[i])+1>=HomeShape.Storeys ||
                    Of((ushort)(near[i]+(1<<10)))!=HomeKind.FieldRoof) continue;
                cell=near[i];
                return true;
            }
            return false;
        }

        // All six panels come down together, if nothing else needs them.
        internal HomeRefusal TestFold(HomeSite site,ushort cell,IHomeWorld world)
        {
            var kit=Kit(cell,0,2);
            foreach(var part in kit)
            {
                if(site.WiredDoor(part.Key)) return HomeRefusal.Plugged;
                if(Hung(site,part.Key)) return HomeRefusal.Bearing;
                if(Celled(site,site.Parts[part.Key],world)) return HomeRefusal.Cell;
            }
            if(site.Parts.Count==6 && site.Leaning) return HomeRefusal.Bearing;
            Span<HomePart> kept=stackalloc HomePart[6];
            for(int i=0;i<6;i++) { kept[i]=site.Parts[kit[i].Key]; site.Parts.Remove(kit[i].Key); }
            HomeShape.Support(site.Parts,k=>Grounded(site,k,world,true),probe);
            bool rests=Fell(site);
            foreach(var part in kept) site.Parts[part.Key]=part;
            return rests?HomeRefusal.Bearing:HomeRefusal.None;
        }

        HomeRefusal Fold(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change)
        {
            if(!Seen(site,edit) || !Whole(site,edit.Key,out var cell)) return HomeRefusal.Changed;
            if(!world.Reaches(edit.Peer,site,HomeShape.Centre(edit.Key))) return HomeRefusal.Reach;
            var no=Strips(site,edit.Peer,world);
            if(no==HomeRefusal.None) no=TestFold(site,cell,world);
            if(no!=HomeRefusal.None) return no;
            foreach(var part in Kit(cell,0,2)) site.Parts.Remove(part.Key);
            change.Key=cell;
            if(!site.Standing) Pay(site,edit.Peer,0,world,site.Fittings.Count==0);
            Bear(site,world);
            return HomeRefusal.None;
        }

        static bool CarriesLocker(HomeSite site,in HomeFitting lower)
        {
            if(lower.Kind==HomeKind.Locker)
                foreach(var other in site.Fittings.Values)
                    if(HomeShape.Stacked(other,lower)) return true;
            return false;
        }

        internal HomeRefusal TestFit(HomeSite site,in HomeFitting spot,int peer,IHomeWorld world,ushort edge=0,bool guidance=false) =>
            TestFit(site,spot,peer,world,out _,edge,guidance);

        internal HomeRefusal TestFit(HomeSite site,in HomeFitting spot,int peer,IHomeWorld world,out ushort blocker,ushort edge=0,bool guidance=false)
        {
            blocker=0;
            if(!HomeShape.Fitted(spot.Kind) || spot.Yaw>23 || spot.Mount>HomeMount.Ground) return HomeRefusal.Changed;
            if(spot.Kind is HomeKind.Compost or HomeKind.OilTank && spot.Mount!=HomeMount.Floor) return HomeRefusal.Loose;
            if(HomeShape.Bed(spot.Kind))
            {
                // The floor address survives a split or merge. Only placement needs a closed room.
                if(spot.Mount!=HomeMount.Floor || spot.Yaw!=0 || !HomeShape.Host(spot,out var cell) ||
                    spot.Position!=HomeShape.Centre(cell) || !site.Cells.ContainsKey(cell) ||
                    !site.Parts.TryGetValue(cell,out var deck) || deck.Kind!=HomeKind.Deck) return HomeRefusal.BedRoom;
                if(spot.Kind==HomeKind.SandBed && (!Relief(site,cell,world,out _,out float high) ||
                    site.Anchor.Level+HomeShape.Low(spot)<high)) return HomeRefusal.BedPit;
            }
            if(spot.Kind is HomeKind.DrayOutline or HomeKind.Greenhouse && spot.Mount!=HomeMount.Ground) return HomeRefusal.Loose;
            if(spot.Kind is HomeKind.Locker or HomeKind.Bunk or HomeKind.Closet or HomeKind.SuitStand && spot.Mount!=HomeMount.Floor) return HomeRefusal.Loose;
            if(spot.Kind is HomeKind.Panel or HomeKind.Heater or HomeKind.Cooler or HomeKind.Thermometer or HomeKind.Shelf && spot.Mount!=HomeMount.Wall) return HomeRefusal.Loose;
            if(spot.Kind is HomeKind.Charger or HomeKind.Pad) return TestWork(site,spot,peer,world,null,out blocker,edge);
            if(!guidance && !world.Reaches(peer,site,spot.Position)) return HomeRefusal.Reach;
            if(spot.Mount==HomeMount.Ground)
            {
                site.Plan(spot.Position,out double e,out double n);
                if(spot.Kind==HomeKind.Greenhouse)
                {
                    if(!site.Paved(spot,1,2)) return HomeRefusal.Paving;
                    foreach(var id in site.Ships.Keys)
                        if(Greenhouse.InBerth(spot,site.Fittings[id])) return HomeRefusal.Room;
                    foreach(var part in site.Parts.Values)
                        if(HomeShape.Slot(part.Key)==HomeShape.Floor && Greenhouse.AcrossCell(spot,HomeShape.Centre(part.Key))) return HomeRefusal.Room;
                }
                else if(spot.Kind==HomeKind.DrayOutline)
                {
                    if(site.Kept && site.Span(spot.Position)>Hose) return HomeRefusal.Far;
                }
                else if(site.Lead(spot.Position,out _)>HomeShape.Reach) return HomeRefusal.Far;
                if(spot.Kind is HomeKind.DrayOutline or HomeKind.Greenhouse && site.DrayDeck(spot,out var deck,out _))
                {
                    if(Mathf.RoundToInt(deck.y/HomeFitting.Step)!=spot.Y) return HomeRefusal.Loose;
                }
                else
                {
                    if(!world.Ground(site.Anchor.World,e,n,out float y) || Mathf.Abs(y-site.Anchor.Level-spot.Position.y)>.3f) return HomeRefusal.Loose;
                    if(y<.25f) return HomeRefusal.Water;
                }
            }
            else if(!HomeShape.Host(spot,out var host) || !site.Parts.TryGetValue(host,out var face) || face.Kind is HomeKind.Steps or HomeKind.FieldDoor) return HomeRefusal.Loose;
            else if(face.Framed) return HomeRefusal.Framed;
            else if(face.Kind is HomeKind.Door or HomeKind.Window && !HomeShape.HoldsPlate(face,spot,site.Rimmed(face))) return HomeRefusal.Loose;
            else if(face.Kind is HomeKind.Roof or HomeKind.FieldRoof && spot.Kind!=HomeKind.Solar && HomeShape.Wired(spot.Kind)) return HomeRefusal.Loose;
            else if(spot.Kind==HomeKind.Locker)
            {
                if(site.Fittings.TryGetValue(spot.Id,out var old) && CarriesLocker(site,old)) return HomeRefusal.LockerAbove;
                float rise=spot.Position.y-HomeShape.Centre(host).y;
                if(rise!=0)
                {
                    if(rise!=HomeShape.LockerHeight) return HomeRefusal.Room;
                    bool supported=false;
                    foreach(var lower in site.Fittings.Values)
                        if(HomeShape.Stacked(spot,lower)) { supported=true; break; }
                    if(!supported) return HomeRefusal.Loose;
                }
            }
            if(HomeShape.Stands(spot.Kind) && spot.Mount is HomeMount.Wall or HomeMount.Ceiling) return HomeRefusal.Loose;
            // The press lifts the ground that it stands on.
            if(spot.Kind is HomeKind.Press or HomeKind.SolarArray && spot.Mount!=HomeMount.Ground) return HomeRefusal.Loose;
            if(HomeShape.Yard(spot.Kind) || spot.Kind==HomeKind.Greenhouse)
            {
                if(HomeShape.Skyward(spot.Kind) && Roofed(site,spot)) return HomeRefusal.Sky;
                var no=world.Standing(site,spot);
                if(no!=HomeRefusal.None) return no;
            }
            foreach(var other in site.Fittings.Values)
                if(other.Id!=spot.Id && HomeShape.Meets(spot,other))
                {
                    blocker=other.Id;
                    return HomeRefusal.Room;
                }
            foreach(var part in site.Parts.Values)
                if(HomeShape.Cuts(spot,part.Key,part.Kind) is var cut && cut!=HomeRefusal.None) return cut;
            return HomeShape.Stands(spot.Kind) && world.Trodden(site,spot)?HomeRefusal.Occupied:HomeRefusal.None;
        }

        // Another floor or roof over any corner of it.
        static bool Roofed(HomeSite site,in HomeFitting spot)
        {
            var bulk=HomeShape.Bulk(spot.Kind);
            foreach(var p in site.Parts.Values)
            {
                if(HomeShape.Slot(p.Key)!=HomeShape.Floor) continue;
                var at=HomeShape.Centre(p.Key)-spot.Position;
                if(at.y>.3f && Mathf.Abs(at.x)<1.5f+bulk.x*.8f && Mathf.Abs(at.z)<1.5f+bulk.z*.8f) return true;
            }
            return false;
        }

        HomeRefusal Fit(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change,ref int carried,ref HomeCost? bars)
        {
            bool work=edit.Kind is HomeKind.Charger or HomeKind.Pad;
            // Yard work and a ship outline can start a home.
            if(edit.Site==0 && !work && edit.Kind!=HomeKind.DrayOutline) return HomeRefusal.Loose;
            if(edit.Site==0 && sites.Count+Unread.Count>=Homes) return HomeRefusal.Homes;
            if(site.Fittings.Count>=HomeShape.Fittings) return HomeRefusal.FittingsFull;
            if(work && !site.YardFits(edit.Kind,1)) return HomeRefusal.YardFull;
            var spot=edit.Spot;
            spot.Kind=edit.Kind;
            spot.OilGrams=0;
            spot.PackedBin=false;
            spot.State=edit.Kind switch { HomeKind.Lamp or HomeKind.SolarArray=>HomeFitting.On, HomeKind.Heater=>26, HomeKind.Cooler=>8, HomeKind.Charger=>HomeFitting.OneBay, _=>(byte)0 };
            ushort id=1;
            while(site.Fittings.ContainsKey(id)) id++;
            spot.Id=id;
            var no=TestFit(site,spot,edit.Peer,world,edit.Fitting);
            // One panel speaks for the home.
            if(no==HomeRefusal.None && edit.Kind is HomeKind.Panel or HomeKind.PowerPost && site.Has(edit.Kind)) no=HomeRefusal.Single;
            if(edit.Kind==HomeKind.PowerPost && !site.Cable.Free) return HomeRefusal.Plugged;
            if(no==HomeRefusal.None && edit.Kind==HomeKind.Dock)
            {
                int socket=site.FreeSocket(2);
                if(socket<0) no=HomeRefusal.Sockets;
                spot.State=HomeShape.Socket(0,socket);
            }
            if(no!=HomeRefusal.None) return no;
            if(edit.Action==HomeAction.Unpack)
            {
                if(edit.Kind==HomeKind.Compost) spot.PackedBin=true;
                else spot.State|=spot.CaseFlag;
                change.Action=HomeAction.Place;
                change.State=spot.State;
            }
            else if(edit.Action==HomeAction.DeployArray)
            {
                // All placement checks have passed. Never fall back to buying parts.
                if(!world.TransferArray(edit.Peer,site,spot,false)) return HomeRefusal.SolarRamp;
                change.Action=HomeAction.Place;
            }
            else
            {
                var cost=HomeCost.Of(edit.Kind);
                if(bars is HomeCost have) no=cost.Short(have);
                if(no==HomeRefusal.None) no=Pay(site,edit.Peer,bars.HasValue?cost.Blocks:cost.Kg,world,ref carried);
                if(no!=HomeRefusal.None) return no;
                if(bars.HasValue) bars=bars.Value-cost;
            }
            site.Fittings[id]=spot;
            if(HomeShape.Store(edit.Kind) is ItemStore store) site.Lockers[id]=store;
            if(edit.Kind==HomeKind.Furnace && StoredPots.Count>0)
            {
                int last=StoredPots.Count-1;
                Furnaces.Of(site,id).Restore(StoredPots[last]);
                StoredPots.RemoveAt(last);
            }
            // Friends still know the number of the last one that stood under it.
            if(edit.Kind==HomeKind.Printer) site.Printers[id]=new Bench();
            if(edit.Kind==HomeKind.Pad) site.Pads[id]=surveyed;
            if(edit.Kind==HomeKind.Charger) site.Crews[id]=new RobotCrew(id,spot.Solo);
            change.Fitting=id;
            return HomeRefusal.None;
        }

        // Anyone may print, as with every other machine. An incomplete order takes nothing.
        HomeRefusal Print(HomeSite site,in HomeEdit edit,IHomeWorld world,ref int carried,ref HomeCost? bars)
        {
            if(!site.Fittings.TryGetValue(edit.Fitting,out var fitting) || fitting.Kind!=HomeKind.Printer ||
                !site.Lockers.TryGetValue(fitting.Id,out var tray) || !Creative && !bars.HasValue) return HomeRefusal.Changed;
            if(!world.Reaches(edit.Peer,site,fitting.Position)) return HomeRefusal.Reach;
            var state=Benches.State(site,fitting.Id);
            if(edit.State==0)
            {
                if(!state.Waiting || state.Recipe!=edit.FoundState || edit.Revision!=site.Revision) return HomeRefusal.Changed;
                Benches.Of(site,fitting.Id).State=new MakerState { Kind=MakerState.HomePrinter };
                return HomeRefusal.None;
            }
            if(state.Recipe!=0 || !Heliopause.Print.AtHome(edit.State)) return HomeRefusal.Changed;
            ref readonly var row=ref Heliopause.Print.Table[edit.State-1];
            if(tray.Free(row.Makes)<0) return HomeRefusal.LockerFull;
            if(Creative)
            {
                if(!tray.Add(row.Thing)) return HomeRefusal.LockerFull;
                Benches.Of(site,fitting.Id).State=new MakerState { Kind=MakerState.HomePrinter, Recipe=edit.State, Done=1 };
                return HomeRefusal.None;
            }
            var have=bars.Value;
            var cost=row.Price;
            var rest=cost.Beyond(Bars(tray,null));
            var missing=rest.Short(have);
            // Furnace orders can wait for bars. A fitting needs its whole price now,
            // while the pilot and any ship supplying stock are still in reach.
            if(row.Fitting!=HomeKind.None && missing!=HomeRefusal.None) return missing;
            bool paid=missing==HomeRefusal.None;
            if(paid)
            {
                if(cost.Blocks>0)
                {
                    var no=Pay(site,edit.Peer,cost.Blocks,world,ref carried);
                    if(no!=HomeRefusal.None) return no;
                }
                Shift(tray,null,rest-cost);
                bars=have-rest;
            }
            Benches.Of(site,fitting.Id).State=new MakerState { Kind=MakerState.HomePrinter, Recipe=edit.State, Running=paid };
            return HomeRefusal.None;
        }

        HomeRefusal Expand(HomeSite site,in HomeEdit edit,IHomeWorld world,ref int carried,ref HomeCost? bars)
        {
            if(edit.Revision!=site.Revision || edit.Kind!=HomeKind.Charger ||
                !site.Fittings.TryGetValue(edit.Fitting,out var bay) || !bay.Solo ||
                !site.Crews.TryGetValue(bay.Id,out var crew) || !crew.Solo) return HomeRefusal.Changed;
            if(!world.Reaches(edit.Peer,site,bay.Position)) return HomeRefusal.Reach;
            if(crew.Pad!=0 || site.Queued.HasValue && !RobotCode.CanPair(site,out _,out _)) return HomeRefusal.Busy;
            var blocked=world.CheckBay(site,bay);
            if(blocked!=HomeRefusal.None) return blocked;
            if(!world.CanReserve(site)) return HomeRefusal.Busy;
            var cost=HomeCost.Of(bay);
            var no=bars is HomeCost have?cost.Short(have):HomeRefusal.None;
            if(no==HomeRefusal.None) no=Pay(site,edit.Peer,bars.HasValue?cost.Blocks:cost.Kg,world,ref carried);
            if(no!=HomeRefusal.None) return no;
            if(bars.HasValue) bars=bars.Value-cost;
            bay.State=0;
            site.Fittings[bay.Id]=bay;
            crew.Expand(bay);
            return HomeRefusal.None;
        }

        // Positive grams go into the tank. A second pilot may have changed the space left.
        HomeRefusal Oil(HomeSite site,in HomeEdit edit,IHomeWorld world,ItemStore pack)
        {
            if(pack==null || edit.State>=Inventory.BeltSize || !site.Fittings.TryGetValue(edit.Fitting,out var tank) ||
                tank.Kind!=HomeKind.OilTank) return HomeRefusal.Changed;
            if(!world.Reaches(edit.Peer,site,tank.Inlet)) return HomeRefusal.Reach;
            ref var can=ref pack.Slots[edit.State];
            if(can.Item!=Inventory.Tool.Canister || !can.Valid) return HomeRefusal.Changed;
            int grams=(int)can.Charge;
            if(edit.Amount!=(edit.Amount<0?grams-ItemStack.OilCapacity:grams)) return HomeRefusal.Changed;
            int moved=Math.Clamp(edit.Amount,-tank.OilGrams,HomeFitting.OilLimit-tank.OilGrams);
            if(moved==0) return HomeRefusal.Changed;
            can.Charge-=moved;
            pack.Revision++;
            tank.OilGrams+=moved;
            if(moved>0) Workshop|=QuestBits.Oil;
            site.Fittings[tank.Id]=tank;
            return HomeRefusal.None;
        }

        HomeRefusal Unfit(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change,ref HomeCost? bars,ItemStore pack=null)
        {
            if(!site.Fittings.TryGetValue(edit.Fitting,out var fitting) || fitting.Kind!=edit.Found) return HomeRefusal.Changed;
            if(!world.Reaches(edit.Peer,site,fitting.Position)) return HomeRefusal.Reach;
            if(CarriesLocker(site,fitting)) return HomeRefusal.LockerAbove;
            if(Strips(site,edit.Peer,world) is var no && no!=HomeRefusal.None) return no;
            if(fitting.Kind==HomeKind.Greenhouse || world.HasFounders(site.Id,fitting.Id)) return HomeRefusal.Load;
            if(fitting.Kind==HomeKind.Pad)
                foreach(var house in site.Fittings.Values)
                    if(house.Kind==HomeKind.Greenhouse && Greenhouse.Across(house,fitting)) return HomeRefusal.Load;
            if(site.Crews.TryGetValue(edit.Fitting,out var working) && (working.Fitting || site.Queued.HasValue ||
                Array.Exists(working.Units,u=>u.Task is RobotTask.Keel or RobotTask.Greenhouse && u.Ship!=0))) return HomeRefusal.Busy;
            if(site.Ships.ContainsKey(edit.Fitting)) return HomeRefusal.ShipOrdered;
            // A furnace at work has an empty tray once its last lumps are in the pot. They come back out first.
            if(site.Furnaces.TryGetValue(edit.Fitting,out var fire) && fire.State.Recipe!=0 && site.Lockers.TryGetValue(edit.Fitting,out var tray))
            {
                if(tray.Empty) fire.Unload(tray);
                return HomeRefusal.LockerFull;
            }
            if(fitting.Kind==HomeKind.SandBed && KeeperSupply.Skins(fitting)>0 || fitting.OilGrams!=0 || site.Lockers.TryGetValue(edit.Fitting,out var locker) && !locker.Empty) return HomeRefusal.LockerFull;
            if(Celled(site,fitting,world)) return HomeRefusal.Cell;
            if(fitting.Kind==HomeKind.PowerPost && !site.Cable.Free) return HomeRefusal.Plugged;
            if(fitting.Packed && fitting.Kind==HomeKind.Printer && Benches.State(site,fitting.Id).Recipe!=0) return HomeRefusal.LockerFull;
            if(fitting.Packed!=(edit.Action==HomeAction.Repack)) return HomeRefusal.Changed;
            if(fitting.Packed)
            {
                if(edit.State>=pack.Slots.Length || !pack.Slots[edit.State].Empty || !pack.Takes(edit.State,Inventory.Tool.Fitting)) return HomeRefusal.Pack;
                pack.Slots[edit.State]=ItemStack.Case(fitting.Kind);
                pack.Revision++;
                change.Action=HomeAction.Remove;
            }
            if(edit.Action==HomeAction.PackArray)
            {
                if(!fitting.Folded) return HomeRefusal.Changed;
                if(!world.TransferArray(edit.Peer,site,fitting,true)) return HomeRefusal.SolarRamp;
                site.Fittings.Remove(fitting.Id);
                change.Action=HomeAction.Remove;
                change.Kind=fitting.Kind;
                return HomeRefusal.None;
            }
            // A grade still in progress reserved both beds without buying
            // either. Pulling up either outline cancels that one job.
            if(site.Pads.TryGetValue(fitting.Id,out var pad) && pad.Partner!=0)
            {
                Returned(site,site.Fittings[pad.Partner]);
                site.Fittings.Remove(pad.Partner);
                site.Pads.Remove(pad.Partner);
            }
            int plates=Returned(site,fitting);
            site.Fittings.Remove(edit.Fitting);
            site.Lockers.Remove(edit.Fitting);
            if(site.Furnaces.Remove(edit.Fitting,out var pot) && pot.HasContents)
                StoredPots.Add(pot.Capture());
            // What is not ready yet comes back as the bars that went in.
            var paid=Benches.Paid(site,edit.Fitting);
            site.Printers.Remove(edit.Fitting);
            site.Pads.Remove(edit.Fitting);
            if(site.Crews.Remove(edit.Fitting))
            {
                site.ClearIdlePiles();
                Unload(site,world);
            }
            change.Kind=fitting.Kind;
            if(fitting.Packed) return HomeRefusal.None;
            var cost=HomeCost.Of(fitting)+paid;
            if(bars.HasValue) bars=bars.Value+cost;
            // Pad plates are blocks and come back as blocks.
            Pay(site,edit.Peer,-plates*(int)PadWork.PlateKg-(bars.HasValue?cost.Blocks:cost.Kg),world,!site.Standing && site.Fittings.Count==0);
            return HomeRefusal.None;
        }

        // The host runs the closer even when only a guest is near this home.
        internal void CloseBehind(HomeSite site,ushort key)
        {
            if(!site.Parts.TryGetValue(key,out var part) || !HomeShape.Doorway(part.Kind) || part.Framed ||
                !part.Is(HomePart.Open) || !part.Is(HomePart.AutoClose)) return;
            part.State=(byte)(part.State&~HomePart.Open);
            site.Parts[key]=part;
            site.ThermalPlan();
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.SetState, Key=key, State=part.State });
        }

        // One long side meets two decks. The short-end door trades places with
        // the first side window. Keep the second shared panel in the home.
        internal HomeRefusal GreenhouseEdge(HomeSite site,ushort aft,int forward,int across,byte state,
            IHomeWorld world,HomePart[] faces)
        {
            int level=HomeShape.Storey(aft);
            if(level+1>=HomeShape.Storeys || !HomeShape.Next(aft,forward,out var fore)) return HomeRefusal.Loose;
            if(site.Parts.Count+8>HomeShape.Parts) return HomeRefusal.PartsFull;
            HomePart Face(ushort cell,int side,HomeKind kind) =>
                new(HomeShape.Edge(cell,side,level),kind,(byte)(side<2?HomePart.Flipped:0));
            faces[0]=new(aft,HomeKind.Deck);
            faces[1]=new(fore,HomeKind.Deck);
            faces[2]=new((ushort)(aft+(1<<10)),HomeKind.Roof);
            faces[3]=new((ushort)(fore+(1<<10)),HomeKind.Roof);
            faces[4]=Face(aft,forward^2,HomeKind.Window);
            faces[5]=Face(fore,forward,HomeKind.Window);
            faces[6]=Face(aft,across^2,HomeKind.Window);
            faces[7]=Face(fore,across^2,HomeKind.Window);
            faces[8]=Face(aft,across,HomeKind.Door);
            if(state==Greenhouse.Open) faces[8].State|=HomePart.Open;
            for(int i=0;i<2;i++)
            {
                ushort cell=faces[i].Key, seam=HomeShape.Edge(cell,across,level);
                if(!HomeShape.Next(cell,across,out var inside) || !site.Cells.ContainsKey(inside) ||
                    !site.Parts.TryGetValue(inside,out var floor) || floor.Kind!=HomeKind.Deck || floor.Framed ||
                    !site.Parts.TryGetValue(seam,out var panel) || panel.Framed || panel.Condition!=PanelCondition.Intact ||
                    panel.Kind!=HomeKind.Wall && (i==0 || panel.Kind!=HomeKind.Window)) return HomeRefusal.Loose;
                if(Hung(site,seam)) return HomeRefusal.Hung;
                var at=HomeShape.Centre(cell);
                for(int s=0;s<HomeShape.Storeys;s++)
                    if(site.Parts.ContainsKey(HomeShape.Key(HomeShape.X(cell),HomeShape.Z(cell),s,HomeShape.Floor))) return HomeRefusal.Room;
                if(Over(site,at) || Paved(site,at) || Beside(site,cell)!=HomeRefusal.None) return HomeRefusal.Room;
                if(!Grounded(site,cell,world) || !Relief(site,cell,world,out float low,out float high) ||
                    low<.25f || high>site.Anchor.Level+at.y-.10f) return HomeRefusal.Steep;
            }
            if(site.Parts.ContainsKey(HomeShape.Edge(aft,forward,level))) return HomeRefusal.Room;
            foreach(var face in faces)
            {
                if(face.Kind!=HomeKind.Door && site.Parts.ContainsKey(face.Key)) return HomeRefusal.Room;
                foreach(var f in site.Fittings.Values)
                    if(HomeShape.Cuts(f,face.Key,face.Kind) is var cut && cut!=HomeRefusal.None) return cut;
            }
            return site.Stock>1000000-SparePanels?HomeRefusal.Stock:HomeRefusal.None;
        }

        static int SparePanels => HomeShape.Kg(HomeKind.Wall)+HomeShape.Kg(HomeKind.Window);

        // Called synchronously after the same frame's clearance and pin checks.
        internal void JoinGreenhouse(HomeSite site,HomePart[] faces,IHomeWorld world)
        {
            foreach(var part in faces) site.Parts[part.Key]=part;
            site.Stock+=SparePanels;
            Bear(site,world);
            Settle(site);
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.Set, Kind=HomeKind.Greenhouse, Key=faces[0].Key });
        }

        internal void TransferGreenhouse(HomeSite site,HomeFitting house,bool take)
        {
            if(take) site.Fittings.Remove(house.Id);
            else
            {
                // The builder can reuse an id while the ship is away.
                house.Id=1;
                while(site.Fittings.ContainsKey(house.Id)) house.Id++;
                site.Fittings.Add(house.Id,house);
            }
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=take?HomeAction.Remove:HomeAction.Place, Kind=house.Kind, Fitting=house.Id });
        }

        internal void FinishGreenhouse(HomeSite site,HomeFitting house)
        {
            house.State=Greenhouse.Closed;
            site.Fittings[house.Id]=house;
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.Place, Kind=house.Kind, Fitting=house.Id });
        }

        HomeRefusal SetState(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change)
        {
            if(edit.Fitting!=0)
            {
                if(!site.Fittings.TryGetValue(edit.Fitting,out var fitting)) return HomeRefusal.Changed;
                if(edit.Kind==HomeKind.SandBed)
                {
                    if(fitting.Kind!=HomeKind.SandBed || edit.Revision!=site.Revision) return HomeRefusal.Changed;
                    if(!world.Reaches(edit.Peer,site,fitting.Position)) return HomeRefusal.Reach;
                    var refusal=KeeperSupply.Stock(site,ref fitting,edit.Amount);
                    if(refusal!=HomeRefusal.None) return refusal;
                    change.State=fitting.State;
                    site.Fittings[edit.Fitting]=fitting;
                    return HomeRefusal.None;
                }
                if(!(fitting.Kind switch
                {
                    HomeKind.Greenhouse=>fitting.State!=Greenhouse.Frame && edit.State is Greenhouse.Open or Greenhouse.Closed,
                    HomeKind.Thermometer=>site.Power.PanelsPowered && site.OnWindow(fitting) && edit.State<=HomeFitting.On,
                    HomeKind.Lamp or HomeKind.SolarArray or HomeKind.SandBed=>edit.State<=HomeFitting.On,
                    HomeKind.Heater or HomeKind.Cooler=>edit.State<=HomeAir.MaxTarget,
                    _=>false
                })) return HomeRefusal.Changed;
                if(!world.Reaches(edit.Peer,site,fitting.Position)) return HomeRefusal.Reach;
                fitting.State=change.State=fitting.Kind switch
                {
                    HomeKind.SolarArray or HomeKind.SandBed or HomeKind.Lamp or HomeKind.Thermometer=>(byte)(fitting.State&~HomeFitting.On|edit.State),
                    HomeKind.Heater or HomeKind.Cooler when fitting.Packed=>(byte)(fitting.CaseFlag|edit.State),
                    _=>edit.State
                };
                site.Fittings[edit.Fitting]=fitting;
                return HomeRefusal.None;
            }
            if(!site.Parts.TryGetValue(edit.Key,out var part) || !HomeShape.Doorway(part.Kind) || part.Framed) return HomeRefusal.Changed;
            if(!world.Reaches(edit.Peer,site,HomeShape.Centre(edit.Key))) return HomeRefusal.Reach;
            // A guest changing the setting may have seen the door before somebody opened it.
            byte mask=edit.Amount==HomePart.AutoClose?HomePart.AutoClose:HomePart.Open;
            part.State=change.State=(byte)(part.State&~mask|edit.State&mask);
            site.Parts[edit.Key]=part;
            return HomeRefusal.None;
        }

        internal static string Clean(string name)
        {
            if(name==null) return "";
            var text=new System.Text.StringBuilder(HomeSite.NameLimit);
            foreach(char c in name)
                if(text.Length<HomeSite.NameLimit && Typed(c) && !(c==' ' && (text.Length==0 || text[^1]==' '))) text.Append(c);
            return text.ToString().TrimEnd();
        }
        internal static bool Typed(char c) => c is >='A' and <='Z' or >='a' and <='z' or >='0' and <='9' or ' ' or '-' or '\'' or '.';

        HomeRefusal Rename(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            if(edit.Site==0) return HomeRefusal.Changed;
            site.Name=Clean(edit.Name);
            return HomeRefusal.None;
        }

        // Positive amounts go from the ship to the home. Only the owner loads the
        // other way, or a friend would fly off with the house.
        HomeRefusal Haul(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            site.Plan(Vector3.zero,out double e,out double n);
            if(edit.Site==0 || !stores.ContainsKey(edit.Peer) || !world.ShipNear(edit.Peer,site.Anchor.World,e,n)) return HomeRefusal.Reach;
            if(edit.Amount<0 && edit.Peer!=site.Owner) return HomeRefusal.Owner;
            int kg=edit.Amount>0?Math.Min(edit.Amount,stores[edit.Peer]):-Math.Min(-edit.Amount,site.Stock);
            if(kg==0) return HomeRefusal.Stock;
            stores[edit.Peer]-=kg;
            site.Stock+=kg;
            return HomeRefusal.None;
        }

        // The ship on the cable is mended with building stock. Its own pilot
        // knows the damage and puts it right once the stock is paid.
        HomeRefusal Repair(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            if(edit.Site==0 || edit.Amount<=0 || !site.Cable.Plugged || site.Cable.Ship!=edit.Peer) return HomeRefusal.Changed;
            if(!world.Present(edit.Peer,site)) return HomeRefusal.Reach;
            return Pay(site,edit.Peer,edit.Amount,world);
        }

        // What the presses have finished. The yard holds only so much.
        internal const int Heap=5000;
        internal static int Yield(HomeSite site)
        {
            int kg=Math.Clamp(site.Power.Harvest(),0,Math.Max(0,Heap-site.Stock));
            site.Stock+=kg;
            return kg;
        }

        // The plug and the lever. Everyone may use them, like a door. State is
        // the lever as the asker saw it, or as their ship would like it.
        HomeRefusal Cable(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change)
        {
            if(edit.Site==0 || !site.CableOutlet(out var post)) return HomeRefusal.Changed;
            ref var cable=ref site.Cable;
            bool near=world.Reaches(edit.Peer,site,post.Position);
            var ask=(CableAsk)(edit.Amount&3);
            int ship=edit.Amount>>2;
            change.Key=(ushort)ask;
            change.State=0;
            switch(ask)
            {
                case CableAsk.Take:
                    if(cable.Carrier>=0) return HomeRefusal.Changed;
                    if(cable.Plugged)
                    {
                        var why=world.AtPort(edit.Peer,cable.Ship,site);
                        if(why!=HomeRefusal.None) return why;
                    }
                    else if(cable.Lies?!world.Reaches(edit.Peer,site,cable.Spot):!near) return HomeRefusal.Reach;
                    if(CarryingCable(edit.Peer)) return HomeRefusal.Cable;
                    site.Power.Unplug();
                    cable=new HomeCable { Carrier=edit.Peer, Ship=-1, Count=cable.Count, Spot=cable.Free?post.Position:cable.Spot };
                    return HomeRefusal.None;
                case CableAsk.Connect:
                    if(cable.Carrier!=edit.Peer || edit.State>(byte)HomeLever.ToShip) return HomeRefusal.Changed;
                    foreach(var other in sites) if(other.Cable.Ship==ship) return HomeRefusal.Port;
                    var refusal=world.AtPort(edit.Peer,ship,site);
                    if(refusal!=HomeRefusal.None) return refusal;
                    cable=new HomeCable { Carrier=-1, Ship=ship, Lever=post.Kind==HomeKind.FieldDoor?HomeLever.FromShip:(HomeLever)edit.State, Count=(byte)(cable.Count+1), Spot=cable.Spot };
                    return HomeRefusal.None;
                case CableAsk.Stow:
                    if(cable.Free) return HomeRefusal.Changed;
                    if(edit.State==(byte)LetGo)
                    {
                        if(cable.Carrier!=edit.Peer) return HomeRefusal.Changed;
                        Lay(site);
                        change.State=(byte)CableEnd.Stretched;
                        return HomeRefusal.None;
                    }
                    if(cable.Carrier!=edit.Peer && !near)
                    {
                        if(!cable.Plugged) return HomeRefusal.Reach;
                        var why=world.AtPort(edit.Peer,cable.Ship,site);
                        if(why!=HomeRefusal.None) return why;
                    }
                    Reel(site);
                    return HomeRefusal.None;
                default:
                    if(!cable.Plugged || (byte)cable.Lever!=edit.FoundState || edit.State>(byte)HomeLever.ToShip) return HomeRefusal.Changed;
                    if(!near) return HomeRefusal.Reach;
                    cable.Lever=(HomeLever)edit.State;
                    if(cable.Lever!=HomeLever.ToShip) site.Power.Unplug();
                    return HomeRefusal.None;
            }
        }

        static void Reel(HomeSite site)
        {
            site.Power.Unplug();
            site.Cable=new HomeCable { Carrier=-1, Ship=-1, Count=site.Cable.Count };
        }

        internal void WaitForShip(HomeSite site)
        {
            var cable=site.Cable;
            if(!cable.Plugged || string.IsNullOrEmpty(cable.GuestPilot)) return;
            Lay(site);
            site.Cable.GuestPilot=cable.GuestPilot;
            site.Cable.Lever=cable.Lever;
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.Cable, Key=(ushort)CableAsk.Stow });
        }

        internal void ReturnShip(HomeSite site,int peer,Vector3 port)
        {
            ref var cable=ref site.Cable;
            cable.Ship=peer;
            cable.Lies=false;
            cable.Spot=port;
            cable.Count++;
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.Cable, Key=(ushort)CableAsk.Connect });
        }

        // Asked for instead of stowing: the plug slips from the hand.
        internal const HomeLever LetGo=(HomeLever)1;
        static void Lay(HomeSite site)
        {
            site.Power.Unplug();
            site.Cable=new HomeCable { Carrier=-1, Ship=-1, Count=site.Cable.Count, Lies=true, Spot=site.Cable.Spot };
        }

        // The ship moved off or the pilot was carried away. Nothing breaks, and
        // the plug lies where that happened.
        internal void Release(HomeSite site,CableEnd why)
        {
            if(site.Cable.Free) return;
            if(why==CableEnd.None) Reel(site);
            else Lay(site);
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.Cable, Key=(ushort)CableAsk.Stow, State=(byte)why });
        }

        // Bought at SITE. The racks of a ship hold what it came with.
        internal int Restock(int peer,int kg)
        {
            int room=Math.Clamp(Issued-Stock(peer),0,kg);
            if(stores.ContainsKey(peer)) stores[peer]+=room;
            return room;
        }

        internal static string Explain(HomeRefusal why) => why switch
        {
            HomeRefusal.Aluminium=>"Need aluminium in pack or nearby ship",
            HomeRefusal.Wire=>"Need wire in pack or nearby ship",
            HomeRefusal.Cells=>"Need cells in pack or nearby ship",
            HomeRefusal.Carbon=>"Need carbon in pack or nearby ship",
            HomeRefusal.Alloy=>"Need hard alloy in pack or nearby ship",
            HomeRefusal.Steel=>"Need steel in pack or nearby ship", HomeRefusal.Glass=>"Need glass in pack or nearby ship",
            HomeRefusal.Stock=>"Not enough blocks", HomeRefusal.Reach=>"Out of reach", HomeRefusal.Steep=>"Too steep",
            HomeRefusal.Water=>"Too close to the water", HomeRefusal.GroundHigh=>"Ground too high here", HomeRefusal.Tree=>"Tree in the way",
            HomeRefusal.Rock=>"Rock in the way", HomeRefusal.Ship=>"Too close to the ship", HomeRefusal.Loose=>"Nothing holds it up",
            HomeRefusal.Bearing=>"Something rests on this", HomeRefusal.Occupied=>"Someone is standing there",
            HomeRefusal.Owner=>"Somebody else's home", HomeRefusal.LockerFull=>"Take everything out first",
            HomeRefusal.LockerAbove=>"Take the top locker down first",
            HomeRefusal.CatchingUp=>"Home catching up. Try again shortly.",
            HomeRefusal.Changed=>"That had already changed", HomeRefusal.Room=>"No room here",
            HomeRefusal.PartsFull=>"Parts full. Start another home",
            HomeRefusal.FittingsFull=>"Fittings full. Remove a lamp",
            HomeRefusal.SolarRamp=>"Land the Dray within 60 m, open the ramp and clear the hook",
            HomeRefusal.ShipBerth=>"Centre the outline on a continuous 36 x 18 m deck with one slope",
            HomeRefusal.BedRoom=>"Aim at a deck inside a closed room",
            HomeRefusal.Paving=>"Needs 3 x 6 m of finished paving",
            HomeRefusal.Load=>"Keep greenhouse and platform together",
            HomeRefusal.BedPit=>"Dig out 1 m below the deck for sand",
            HomeRefusal.ShipSupply=>"Put missing goods in the tray or bring building stock nearby",
            HomeRefusal.ShipOrdered=>"Cancel the ship order and collect the returns first",
            HomeRefusal.YardFull=>"Yard full. Start another yard",
            HomeRefusal.Homes=>"This save holds no more homes", HomeRefusal.Pack=>"No room in the pack",
            HomeRefusal.Far=>"Too far from the home", HomeRefusal.Sky=>"Needs open sky", HomeRefusal.Cell=>"Take the fuel cell out first",
            HomeRefusal.Single=>"This home has one already", HomeRefusal.Sockets=>"No more sockets in this home", HomeRefusal.Cable=>"You hold a cable already",
            HomeRefusal.Port=>"This ship is already connected", HomeRefusal.Plugged=>"Stow the power cable first",
            HomeRefusal.Doorway=>"In the way of the door", HomeRefusal.Absent=>"Only while its owner is here",
            HomeRefusal.Hung=>"Take down what hangs there first", HomeRefusal.Framed=>"Close the frame first",
            HomeRefusal.Lane=>"Clear a path out from the charger",
            HomeRefusal.Power=>"No robot has enough charge",
            HomeRefusal.Unsettled=>"Wait for the ship to settle", HomeRefusal.ShortCable=>"The cable is too short",
            HomeRefusal.SwiftTooFar=>"Swift is too far. Park closer.",
            HomeRefusal.BayUnsupported=>"Right dock needs dry land",
            HomeRefusal.BayUneven=>"Right dock needs level ground",
            HomeRefusal.BayWater=>"Right dock needs higher ground",
            HomeRefusal.BayBlocked=>"Clear the right side of the charger",
            HomeRefusal.PadOverlap=>"Move the outline clear of the other pad",
            HomeRefusal.PadCharger=>"Move the outline clear of the charger",
            HomeRefusal.PadEquipment=>"Move the outline clear of the equipment",
            HomeRefusal.PadDeck=>"Move the outline clear of the deck",
            HomeRefusal.PadHome=>"Move the outline clear of the home",
            HomeRefusal.PadBlocked=>"Move the whole outline onto clear ground",
            HomeRefusal.BuilderUnavailable=>"On this server robots can only finish home frames",
            HomeRefusal.Busy=>"Wait until every robot is back", _=>""
        };
    }
}
