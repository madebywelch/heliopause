using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Saved and sent. Rows are only ever added.
    internal enum HomeKind : byte
    {
        None, Deck, Wall, Window, Door, Roof, Steps, FieldFloor, FieldWall, FieldRoof, FieldDoor,
        Lamp=32, Locker, AirUnit, Panel, Heater=36, Thermometer=37, Cooler=38,
        Solar=40, Turbine, Battery, PowerPost, Dock, Press, SolarArray=46,
        Bunk=48, Table, Chair, Shelf, Closet, SandBed, PeatBed,
        Furnace=56, Printer=57, Compost=58, OilTank=59,
        Charger=60, Pad, DrayOutline, Greenhouse=65, SuitStand=66 // 63 and 64 retired
    }
    internal enum HomeMount : byte { Floor, Wall, Ceiling, Ground }

    internal enum PanelCondition : byte { Intact, Torn, Patched }

    // One face of the lattice. The key is the address, so two parts in one
    // place, a gap or a wall with two names cannot be written down.
    internal struct HomePart
    {
        // A shelter's door has one socket. Its number is in the upper four bits.
        // The hard panels keep their colour there.
        // A frame is a hard panel that waits for its skin. Bits 8 and 0x80 are free on hard panels.
        internal const byte Flipped=1, Open=2, AutoClose=4, Socketed=8, Paint=0x30, Frame=0x40;
        internal const int Paints=4;
        internal ushort Key;
        internal HomeKind Kind;
        internal byte State;
        internal PanelCondition Condition;
        internal float FoamSeconds; // Host only. Removing or loading a panel starts it dry.
        internal HomePart(ushort key,HomeKind kind,byte state=0)
        {
            Key=key; Kind=kind; State=state; Condition=PanelCondition.Intact; FoamSeconds=0;
        }
        internal readonly bool CanTear => HomeShape.Tight(this) && !HomeShape.Doorway(Kind);
        internal readonly bool ValidCondition => Condition==PanelCondition.Intact ||
            Condition is PanelCondition.Torn or PanelCondition.Patched && CanTear;
        internal readonly bool Is(byte flag) => (State&flag)!=0;
        // The kind comes first, since a shelter's door has its socket number in that bit.
        internal readonly bool Framed => (State&Frame)!=0 && HomeShape.Framable(Kind);
        internal readonly bool Alike(in HomePart other) => Kind==other.Kind && ((State^other.State)&~(Open|AutoClose))==0;
        internal readonly int Colour => HomeShape.Painted(Kind)?(State&Paint)>>4:0;
        internal static byte Coat(int colour) => (byte)(colour<<4&Paint);
    }

    // Small things stand anywhere, in steps of 5 cm and 15 degrees.
    internal struct HomeFitting
    {
        internal const float Step=.05f, Turn=15;
        // Shade is something in the way of the sun or the wind, as last seen.
        internal const byte On=1, Shade=2, Stopped=4, Socketed=8;
        // A charger with one robot, as they are sold now. Every charger from before has state zero and two.
        internal const byte OneBay=16, FromCase=32;
        internal bool PackedBin;
        internal static bool Packable(HomeKind kind) => HomeRecipe.Known(kind) || kind is HomeKind.Printer or HomeKind.Press or HomeKind.SuitStand
            or HomeKind.Panel or HomeKind.Thermometer or HomeKind.Lamp or HomeKind.Heater or HomeKind.Cooler
            or HomeKind.Battery or HomeKind.Dock or HomeKind.AirUnit or HomeKind.Solar or HomeKind.Turbine;
        // Legacy thermostats use all six low bits for targets up to 40 °C.
        const byte ClimateCase=64;
        // A dock uses bits 4 through 7 for its first socket, including the usual FromCase bit.
        internal readonly byte CaseFlag => Kind==HomeKind.Dock?(byte)1:Kind is HomeKind.Heater or HomeKind.Cooler?ClimateCase:FromCase;
        internal readonly byte Target => (byte)(State&~ClimateCase);
        internal readonly bool Packed => Kind==HomeKind.Compost?PackedBin:Packable(Kind) && (State&CaseFlag)!=0;
        internal readonly bool Folded => Kind==HomeKind.SolarArray && (State&On)==0;
        internal int OilGrams;
        internal static int OilLimit => 50*Pool.Density(Pool.Oil);
        internal readonly Vector3 Inlet => Position+Rotation*new Vector3(0,.96f,.16f);
        // A pair uses two ordinary lamps, each facing in from its edge midpoint.
        // The position and facing survive moving, saving and crew replication.
        internal const float PathOffset=1.35f, PostHeight=.6f;
        internal readonly bool PathLamp
        {
            get
            {
                if(Kind!=HomeKind.Lamp || Mount!=HomeMount.Floor || !HomeShape.Host(this,out var cell)) return false;
                var offset=Position+Rotation*Vector3.forward*PathOffset-HomeShape.Centre(cell);
                return offset.x*offset.x+offset.z*offset.z<.0001f;
            }
        }
        internal readonly bool Solo => Kind==HomeKind.Charger && State==OneBay;
        internal ushort Id;
        internal HomeKind Kind;
        internal byte State;
        internal short X, Y, Z;
        internal byte Yaw;
        internal HomeMount Mount;
        // The save and the wire still carry one bit. Use the nearer endpoint
        // until the first local measurement, then keep the measured fraction.
        float partialShade;
        internal float SolarShade
        {
            readonly get => partialShade>0?partialShade:(State&Shade)!=0?1:0;
            set
            {
                partialShade=value<1?value:0;
                State=(byte)(State&~Shade|(value>=.5f?Shade:0));
            }
        }
        internal readonly Vector3 Position => new(X*Step,Y*Step,Z*Step);
        internal readonly Quaternion Rotation => Quaternion.Euler(0,Yaw*Turn,0);
        internal readonly HomeFitting Outlet
        {
            get
            {
                var outlet=this;
                outlet.Set(Position+Rotation*Vector3.back*(2*Step),Yaw*Turn+180);
                return outlet;
            }
        }
        internal void Set(Vector3 p,float yaw)
        {
            X=(short)Mathf.RoundToInt(p.x/Step);
            Y=(short)Mathf.RoundToInt(p.y/Step);
            Z=(short)Mathf.RoundToInt(p.z/Step);
            Yaw=(byte)((Mathf.RoundToInt(yaw/Turn)%24+24)%24);
        }
    }

    // Addresses, support and rooms, worked out in whole numbers from the list
    // of parts alone. Every machine reaches the same answer.
    internal static class HomeShape
    {
        internal const float Cell=3, Pitch=3, Clear=2.75f;
        internal const int First=16, Ground=2, Decks=31, Walls=32, Storeys=8, Bearing=3;
        internal const float LowLeg=.15f, HighLeg=3;
        internal const float Footing=.5f; // Metres of ground that carry what stands in the yard.
        internal const int Parts=2048, Fittings=1024;
        internal const int Floor=0, West=1, South=2;
        internal static readonly ushort Origin=Key(First,First,Ground,Floor);

        internal static ushort Key(int x,int z,int storey,int slot) => (ushort)(x|z<<5|storey<<10|slot<<13);
        internal static int X(ushort key) => key&31;
        internal static int Z(ushort key) => key>>5&31;
        internal static int Storey(ushort key) => key>>10&7;
        internal static int Slot(ushort key) => key>>13;

        internal static bool Legal(ushort key)
        {
            int slot=Slot(key), x=X(key), z=Z(key);
            return slot<=South && x<(slot==West?Walls:Decks) && z<(slot==South?Walls:Decks);
        }

        internal static bool Upright(HomeKind kind) => kind is HomeKind.Wall or HomeKind.Window or HomeKind.Door or HomeKind.Steps
            or HomeKind.FieldWall or HomeKind.FieldDoor;
        internal static bool Level(HomeKind kind) => kind is HomeKind.Deck or HomeKind.Roof or HomeKind.FieldFloor or HomeKind.FieldRoof;
        internal static bool Legged(HomeKind kind) => kind is HomeKind.Deck or HomeKind.FieldFloor;
        internal static bool Doorway(HomeKind kind) => kind is HomeKind.Door or HomeKind.FieldDoor;
        internal static bool Fabric(HomeKind kind) => kind is >=HomeKind.FieldFloor and <=HomeKind.FieldDoor;
        internal static bool Painted(HomeKind kind) => kind is HomeKind.Wall or HomeKind.Window or HomeKind.Door or HomeKind.Roof;
        internal static bool Bed(HomeKind kind) => kind is HomeKind.SandBed or HomeKind.PeatBed;
        internal static bool Fitted(HomeKind kind) => kind is >=HomeKind.Lamp and <=HomeKind.Cooler or >=HomeKind.Solar and <=HomeKind.SolarArray or >=HomeKind.Bunk and <=HomeKind.PeatBed or HomeKind.Furnace or HomeKind.Printer or HomeKind.Compost or HomeKind.OilTank or HomeKind.Charger or HomeKind.Pad or HomeKind.DrayOutline or HomeKind.Greenhouse or HomeKind.SuitStand;
        // What has slots behind its door.
        internal static bool Opens(HomeKind kind) => kind is HomeKind.Locker or HomeKind.Furnace or HomeKind.Printer or HomeKind.Compost;
        // What has places for things in it.
        internal static ItemStore Store(HomeKind kind) => Opens(kind) || kind==HomeKind.DrayOutline ? new ItemStore(ItemStore.Locker) { Bin=kind==HomeKind.Compost } :
            kind==HomeKind.Closet ? ItemStore.Closet() :
            // Keep the locker layout for saves and crew updates. Only the suit slot is open.
            kind==HomeKind.SuitStand ? new ItemStore(ItemStore.Locker,1) { Open=1 } : null;
        internal static bool Yard(HomeKind kind) => kind is HomeKind.Solar or HomeKind.SolarArray or HomeKind.Turbine or HomeKind.PowerPost or HomeKind.Press;
        // What stands on the ground and needs a cable to the home.
        internal static bool Wired(HomeKind kind) => kind is >=HomeKind.Solar and <=HomeKind.SolarArray;
        internal static bool Skyward(HomeKind kind) => kind is HomeKind.Solar or HomeKind.SolarArray or HomeKind.Turbine;
        internal const float Reach=40; // Metres of cable from a yard part to the nearest deck.
        internal const int Sockets=16; // Places for a fuel cell in one home.
        internal static int Socket(byte state) => (state&HomePart.Socketed)!=0?state>>4:-1;
        internal static byte Socket(byte state,int number) => number<0?(byte)(state&7):(byte)(state&7|HomePart.Socketed|number<<4);
        // The air unit in a shelter's door is the same machine, folded flat.
        internal static bool Breathes(HomeKind kind) => kind is HomeKind.AirUnit or HomeKind.FieldDoor;
        internal static bool Framable(HomeKind kind) => kind is >=HomeKind.Deck and <=HomeKind.Roof;
        // What a part weighs as it stands, and what it still takes to close it.
        internal const int FrameKg=5;
        internal static int Kg(in HomeFitting f) => f.Kind==HomeKind.Charger && !f.Solo?2*Kg(f.Kind):Kg(f.Kind);
        internal static int Kg(in HomePart part) => part.Framed?FrameKg:Kg(part.Kind);
        internal static int Due(in HomePart part) => part.Framed?Kg(part.Kind)-FrameKg:0;
        // Everything but a frame and a flight of steps keeps the weather out.
        internal static bool Tight(in HomePart part) => part.Kind is not (HomeKind.None or HomeKind.Steps) && !part.Framed;
        internal static bool Fits(HomeKind kind,ushort key) => Legal(key) && (Slot(key)==Floor ? Level(kind) : Upright(kind));

        internal static int Kg(HomeKind kind) => kind switch
        {
            HomeKind.Deck=>60, HomeKind.Wall=>35, HomeKind.Window=>40, HomeKind.Door=>45, HomeKind.Roof=>40, HomeKind.Steps=>25,
            HomeKind.FieldFloor=>6, HomeKind.FieldWall=>4, HomeKind.FieldRoof=>4, HomeKind.FieldDoor=>8,
            HomeKind.Lamp=>3, HomeKind.Compost=>8, HomeKind.Locker=>15, HomeKind.AirUnit=>30, HomeKind.Panel=>5, HomeKind.Heater or HomeKind.Cooler=>8, HomeKind.Thermometer=>3,
            HomeKind.SolarArray=>900, HomeKind.Solar=>40, HomeKind.Turbine=>70, HomeKind.Battery=>95, HomeKind.PowerPost=>60, HomeKind.Dock=>20,
            HomeKind.Press=>120, HomeKind.Bunk=>14, HomeKind.Table=>9, HomeKind.Chair=>4, HomeKind.Shelf=>6, HomeKind.Closet=>24, HomeKind.SuitStand=>2, HomeKind.Furnace=>110, HomeKind.Printer=>80, HomeKind.OilTank=>18,
            HomeKind.SandBed or HomeKind.PeatBed=>60, HomeKind.Greenhouse=>Greenhouse.Materials.Kg, HomeKind.Charger=>120, _=>0 // With one robot. A pad is paid plate by plate.
        };

        internal static string Name(HomeKind kind) => kind switch
        {
            HomeKind.Deck=>"Deck", HomeKind.Wall=>"Wall", HomeKind.Window=>"Window", HomeKind.Door=>"Door", HomeKind.Roof=>"Roof",
            HomeKind.Steps=>"Steps", HomeKind.FieldFloor=>"Shelter floor", HomeKind.FieldWall=>"Shelter wall",
            HomeKind.FieldRoof=>"Shelter roof", HomeKind.FieldDoor=>"Shelter door", HomeKind.Lamp=>"Room lamp",
            HomeKind.Compost=>"Compost bin", HomeKind.Locker=>"Locker", HomeKind.AirUnit=>"Air unit", HomeKind.Panel=>"Home panel", HomeKind.Heater=>"Wall heater", HomeKind.Cooler=>"Wall cooler", HomeKind.Thermometer=>"Thermometer",
            HomeKind.SolarArray=>"Solar array", HomeKind.Solar=>"Solar panel", HomeKind.Turbine=>"Wind turbine", HomeKind.Battery=>"Battery",
            HomeKind.PowerPost=>"Power post", HomeKind.Dock=>"Cell dock",
            HomeKind.Press=>"Soil press", HomeKind.Bunk=>"Bunk", HomeKind.Table=>"Table", HomeKind.Chair=>"Chair", HomeKind.Shelf=>"Shelf", HomeKind.Closet=>"Suit closet", HomeKind.SuitStand=>"Suit stand", HomeKind.Furnace=>"Furnace", HomeKind.Printer=>"Large printer", HomeKind.OilTank=>"Oil tank",
            HomeKind.SandBed=>"Sand bed", HomeKind.PeatBed=>"Peat bed",
            HomeKind.Greenhouse=>"Greenhouse", HomeKind.Charger=>"Robot", HomeKind.Pad=>"Pad", HomeKind.DrayOutline=>"Dray outline", _=>""
        };
        internal static string Colour(int paint) => paint switch { 1=>"Rust", 2=>"Slate", 3=>"Moss", _=>"Sand" };

        // Metres from the first deck. Walls carry their inside towards +Z of
        // the part, which is the cell that shares their address.
        internal static Vector3 Centre(ushort key)
        {
            int slot=Slot(key);
            return new((X(key)-First)*Cell-(slot==West?Cell/2:0),(Storey(key)-Ground)*Pitch,(Z(key)-First)*Cell-(slot==South?Cell/2:0));
        }
        internal static float Yaw(in HomePart part) => (Slot(part.Key)==West?90:0)+(part.Is(HomePart.Flipped)?180:0);

        // The two cells that a wall parts. The first shares its address.
        internal static bool Beside(ushort wall,int side,out ushort floor)
        {
            int x=X(wall)-(side==1 && Slot(wall)==West?1:0), z=Z(wall)-(side==1 && Slot(wall)==South?1:0);
            floor=0;
            if((uint)x>=Decks || (uint)z>=Decks) return false;
            floor=Key(x,z,Storey(wall),Floor);
            return true;
        }

        // North, east, south and west edge of a cell, as wall addresses.
        internal static ushort Edge(ushort floor,int side,int storey) => side switch
        {
            0=>Key(X(floor),Z(floor)+1,storey,South), 1=>Key(X(floor)+1,Z(floor),storey,West),
            2=>Key(X(floor),Z(floor),storey,South), _=>Key(X(floor),Z(floor),storey,West)
        };
        internal static bool Next(ushort floor,int side,out ushort next)
        {
            int x=X(floor)+(side==1?1:side==3?-1:0), z=Z(floor)+(side==0?1:side==2?-1:0);
            next=0;
            if((uint)x>=Decks || (uint)z>=Decks) return false;
            next=Key(x,z,Storey(floor),Floor);
            return true;
        }

        static HomeKind At(IReadOnlyDictionary<ushort,HomePart> parts,ushort key) => parts.TryGetValue(key,out var p)?p.Kind:HomeKind.None;

        // A floor bears 3 on the ground or on a wall and one less for each cell
        // of reach. Storeys only lean on the ones below, so one pass upwards settles it.
        internal static void Support(IReadOnlyDictionary<ushort,HomePart> parts,Func<ushort,bool> grounded,Dictionary<ushort,int> bearing)
        {
            bearing.Clear();
            var open=new Queue<ushort>();
            for(int storey=0;storey<Storeys;storey++)
            {
                foreach(var p in parts.Values)
                {
                    if(Storey(p.Key)!=storey || Slot(p.Key)!=Floor) continue;
                    bool held=Legged(p.Kind) && !Roofed(parts,p.Key) && grounded(p.Key);
                    for(int side=0;side<4 && !held && storey>0;side++) held=Bears(parts,bearing,Edge(p.Key,side,storey-1));
                    if(!held) continue;
                    bearing[p.Key]=Bearing;
                    open.Enqueue(p.Key);
                }
                while(open.Count>0)
                {
                    var key=open.Dequeue();
                    int reach=bearing[key]-1;
                    if(reach<1) continue;
                    for(int side=0;side<4;side++)
                    {
                        if(!Next(key,side,out var next) || !parts.ContainsKey(next) ||
                            bearing.TryGetValue(next,out int now) && now>=reach) continue;
                        bearing[next]=reach;
                        open.Enqueue(next);
                    }
                }
                foreach(var p in parts.Values)
                {
                    if(Storey(p.Key)!=storey || Slot(p.Key)==Floor) continue;
                    bool held=p.Kind!=HomeKind.Steps && storey>0 && Bears(parts,bearing,(ushort)(p.Key-(1<<10)));
                    for(int side=0;side<2 && !held;side++) held=Beside(p.Key,side,out var floor) && bearing.ContainsKey(floor);
                    if(held) bearing[p.Key]=Bearing;
                }
            }
        }

        static bool Bears(IReadOnlyDictionary<ushort,HomePart> parts,Dictionary<ushort,int> bearing,ushort wall) =>
            bearing.ContainsKey(wall) && At(parts,wall)!=HomeKind.Steps;

        // Legs cannot pass through a floor lower down in the same column.
        static bool Roofed(IReadOnlyDictionary<ushort,HomePart> parts,ushort floor)
        {
            for(int s=Storey(floor)-1;s>=0;s--) if(parts.ContainsKey(Key(X(floor),Z(floor),s,Floor))) return true;
            return false;
        }

        // The floors that no panel parts from this one. Says how many sides and roofs around them
        // are missing, whether a door leads out and whether steel waits there. A frame counts as
        // the panel it will be.
        internal static int Gaps(IReadOnlyDictionary<ushort,HomePart> parts,ushort floor,HashSet<ushort> seen,out bool door,out bool steel)
        {
            int gaps=0;
            door=steel=false;
            var open=new Stack<ushort>();
            open.Push(floor);
            seen.Add(floor);
            while(open.Count>0)
            {
                ushort at=open.Pop();
                int storey=Storey(at);
                steel|=parts[at].Framed;
                if(storey+1<Storeys && parts.TryGetValue((ushort)(at+(1<<10)),out var roof)) steel|=roof.Framed;
                else gaps++;
                for(int side=0;side<4;side++)
                {
                    if(parts.TryGetValue(Edge(at,side,storey),out var wall) && wall.Kind!=HomeKind.Steps)
                    {
                        steel|=wall.Framed;
                        door|=Doorway(wall.Kind);
                    }
                    else if(!Next(at,side,out var next) || !parts.ContainsKey(next)) gaps++;
                    else if(seen.Add(next)) open.Push(next);
                }
            }
            return gaps;
        }

        internal sealed class Room
        {
            internal ushort Id;
            internal readonly List<ushort> Cells=new();
            // Share of the walls and roof that is glass, for the sky inside.
            internal float Glass;
        }

        // Pour water over the outside and see where it cannot go. Bare ground
        // is not a floor. A closed door parts two rooms like a wall.
        internal static void Rooms(IReadOnlyDictionary<ushort,HomePart> parts,List<Room> rooms,Dictionary<ushort,Room> cells)
        {
            rooms.Clear();
            cells.Clear();
            if(parts.Count==0) return;
            int x0=99, x1=-1, z0=99, z1=-1, s0=99, s1=-1;
            foreach(var key in parts.Keys)
            {
                x0=Math.Min(x0,X(key)); x1=Math.Max(x1,X(key));
                z0=Math.Min(z0,Z(key)); z1=Math.Max(z1,Z(key));
                s0=Math.Min(s0,Storey(key)); s1=Math.Max(s1,Storey(key));
            }
            // One empty cell all round lets the outside reach every face.
            int w=x1-x0+3, d=z1-z0+3, h=s1-s0+3;
            var mark=new byte[w*d*h];
            var todo=new Stack<int>();
            bool Shut(int x,int z,int s,int slot) => (uint)x<Walls && (uint)z<Walls && (uint)s<Storeys &&
                parts.TryGetValue(Key(x,z,s,slot),out var p) && Tight(p);
            void Pour(int start,byte with,List<ushort> found)
            {
                todo.Push(start);
                mark[start]=with;
                while(todo.Count>0)
                {
                    int i=todo.Pop();
                    int a=i%w, b=i/w%d, c=i/(w*d);
                    int x=a+x0-1, z=b+z0-1, s=c+s0-1;
                    found?.Add(Key(x,z,s,Floor));
                    void To(bool inside,int j,bool shut)
                    {
                        if(!inside || shut || mark[j]!=0) return;
                        mark[j]=with;
                        todo.Push(j);
                    }
                    To(a>0,i-1,Shut(x,z,s,West));
                    To(a<w-1,i+1,Shut(x+1,z,s,West));
                    To(b>0,i-w,Shut(x,z,s,South));
                    To(b<d-1,i+w,Shut(x,z+1,s,South));
                    To(c>0,i-w*d,Shut(x,z,s,Floor));
                    To(c<h-1,i+w*d,Shut(x,z,s+1,Floor));
                }
            }
            Pour(0,1,null);
            for(int i=0;i<mark.Length;i++)
            {
                if(mark[i]!=0) continue;
                var room=new Room();
                Pour(i,2,room.Cells);
                room.Cells.Sort();
                room.Id=room.Cells[0];
                int faces=0, glass=0;
                foreach(var cell in room.Cells)
                {
                    cells[cell]=room;
                    for(int side=0;side<4;side++)
                        if(parts.TryGetValue(Edge(cell,side,Storey(cell)),out var p) && Tight(p)) { faces++; if(p.Kind==HomeKind.Window) glass++; }
                }
                room.Glass=faces>0?glass/(float)faces:0;
                rooms.Add(room);
            }
            rooms.Sort((a,b)=>a.Id.CompareTo(b.Id));
        }

        internal static bool CellAt(Vector3 local,out ushort cell)
        {
            int x=Mathf.RoundToInt(local.x/Cell)+First, z=Mathf.RoundToInt(local.z/Cell)+First;
            int s=Mathf.FloorToInt((local.y+.02f)/Pitch)+Ground;
            cell=0;
            if((uint)x>=Decks || (uint)z>=Decks || (uint)s>=Storeys) return false;
            cell=Key(x,z,s,Floor);
            return true;
        }

        // The face that carries a fitting. Nothing carries what stands on the ground.
        internal static bool Host(in HomeFitting fitting,out ushort key)
        {
            key=0;
            var p=fitting.Position;
            if(fitting.Mount==HomeMount.Ground) return false;
            if(fitting.Mount==HomeMount.Ceiling)
            {
                if(!CellAt(p-Vector3.up*.3f,out key) || Storey(key)+1>=Storeys) return false;
                key=(ushort)(key+(1<<10));
                return true;
            }
            if(fitting.Mount==HomeMount.Floor) return CellAt(p+Vector3.up*.2f,out key);
            // A wall fitting looks into the room. Step back through its plate.
            var back=p-fitting.Rotation*Vector3.forward*.12f;
            if(!CellAt(p+fitting.Rotation*Vector3.forward*.3f,out var cell)) return false;
            var from=Centre(cell);
            float dx=back.x-from.x, dz=back.z-from.z;
            int side=Mathf.Abs(dx)>Mathf.Abs(dz) ? dx>0?1:3 : dz>0?0:2;
            key=Edge(cell,side,Storey(cell));
            return Legal(key);
        }

        // Picture window in Tools/Blender/home.py, before the glazing gasket.
        internal const float WindowHalf=1.16f, WindowLow=.58f, WindowHigh=Clear-WindowLow;

        // Raised frame outside a door, door_rim in Tools/Blender/home.py.
        internal const float RimHalf=.76f, RimReach=1, RimHead=2.25f, RimTop=2.49f, RimDeep=.4f;

        // Keep the whole plate on fixed skin, clear of the trim in Tools/Blender/home.py.
        internal static bool HoldsPlate(in HomePart face,in HomeFitting plate,bool rimmed)
        {
            if(plate.Mount!=HomeMount.Wall) return false;
            float halfWidth=.168f, halfHeight=.092f;
            if(plate.Kind==HomeKind.Thermometer && face.Kind==HomeKind.Window)
            {
                var size=Bulk(plate);
                halfWidth=size.x;
                halfHeight=size.y/2;
            }
            else if(plate.Kind!=HomeKind.Lamp) return false;
            float yaw=plate.Yaw*HomeFitting.Turn, lining=Yaw(face);
            bool inside=yaw==lining;
            if(!inside && yaw!=(lining+180)%360) return false;
            var p=Quaternion.Inverse(plate.Rotation)*(plate.Position-Centre(face.Key));
            // The fixed shell is 55 mm from the centre, rounded to one step by the builder.
            if(Mathf.Abs(p.z-HomeFitting.Step)>.001f) return false;
            float x=Mathf.Abs(p.x), low=p.y-halfHeight, high=p.y+halfHeight;
            if(x+halfWidth>Cell/2 || low<0 || high>Clear) return false;
            bool Overlaps(float reach,float bottom,float top) => x-halfWidth<reach && low<top && high>bottom;
            if(face.Kind==HomeKind.Window)
            {
                if(Overlaps(WindowHalf+.084f,WindowLow-.084f,WindowHigh+.084f)) return false;
                // The sill projects inside, the drip rail outside.
                return inside ? !Overlaps(WindowHalf+.06f,WindowLow-.118f,WindowLow-.092f)
                              : !Overlaps(WindowHalf+.11f,WindowHigh+.088f,WindowHigh+.1f);
            }
            // Only the lining side carries the sliding leaves and their guide.
            // Each collider reaches .278 + .57/2 past centre, then travels another .5 m.
            if(inside) return !Overlaps(1.063f,0,2.1f) && !Overlaps(1.33f,2.082f,2.186f);
            if(rimmed && Overlaps(RimReach,0,RimTop) && (x+halfWidth>RimHalf || high>RimHead)) return false;
            // The grab rails project from the outer jambs.
            return !Overlaps(.5f,0,2.09f) && !Overlaps(.705f,.885f,1.515f);
        }

        // Half width, height and half depth of what a fitting keeps clear.
        internal const float LockerHeight=1;
        internal static Vector3 FittingScale(HomeKind kind) =>
            kind==HomeKind.Locker?new Vector3(1,LockerHeight/1.864f,1):Vector3.one;

        internal static bool Stacked(in HomeFitting upper,in HomeFitting lower) =>
            upper.Kind==HomeKind.Locker && lower.Kind==HomeKind.Locker && upper.Id!=lower.Id &&
            upper.X==lower.X && upper.Z==lower.Z && upper.Yaw==lower.Yaw &&
            upper.Y-lower.Y==Mathf.RoundToInt(LockerHeight/HomeFitting.Step);

        internal static Vector3 Bulk(in HomeFitting f)
        {
            if(f.PathLamp) return new(.1f,HomeFitting.PostHeight,.17f);
            if(f.Kind!=HomeKind.Pad) return Bulk(f.Kind);
            var half=PadWork.Span(f.State);
            return new Vector3(half.x,.2f,half.y);
        }

        internal static Vector3 Bulk(HomeKind kind) => kind switch
        {
            HomeKind.Greenhouse=>new(1.5f,3.25f,3), HomeKind.SandBed=>new(1.44f,1.9f,1.44f), HomeKind.PeatBed=>new(1.44f,.98f,1.44f),
            HomeKind.Compost=>new(.43f,.78f,.37f), HomeKind.Locker=>new(.45f,LockerHeight,.28f), HomeKind.AirUnit=>new(.36f,1.12f,.29f),
            HomeKind.Thermometer=>new(.155f,.18f,.03f), HomeKind.Heater or HomeKind.Cooler=>new(.425f,.62f,.115f), HomeKind.Panel=>new(.2f,.3f,.06f), HomeKind.Lamp=>new(.17f,.12f,.08f),
            HomeKind.SolarArray=>new(HomeArray.Clearance,8.3f,HomeArray.Clearance),
            HomeKind.Solar=>new(1.28f,2.3f,1.28f), HomeKind.Turbine=>new(.95f,5.7f,.95f), HomeKind.Battery=>new(.45f,1.05f,.27f),
            HomeKind.PowerPost=>new(.3f,1.35f,.3f), HomeKind.Dock=>new(.45f,1.3f,.24f),
            HomeKind.Press=>new(.62f,1.65f,.45f), HomeKind.Bunk=>new(1.01f,.75f,.44f), HomeKind.Table=>new(.61f,.9f,.36f), HomeKind.Chair=>new(.28f,.95f,.31f),
            HomeKind.Shelf=>new(.55f,.66f,.26f), HomeKind.SuitStand=>new(.42f,2.06f,.36f), HomeKind.Closet=>new(.72f,2.06f,.36f), HomeKind.Furnace=>new(.5f,1.55f,.46f), HomeKind.Printer=>new(.85f,1.35f,.43f), HomeKind.OilTank=>new(.33f,.96f,.33f), HomeKind.Charger=>new(1.3f,.9f,1.2f), HomeKind.Pad=>new(3,.2f,3), HomeKind.DrayOutline=>new(.35f,.65f,.35f), _=>new(.2f,.2f,.2f)
        };

        // A heater and a cooler stand out into the room and leave the far side of their wall free.
        static Vector3 Middle(in HomeFitting f) => f.Position+(f.Kind is HomeKind.Heater or HomeKind.Cooler?f.Rotation*Vector3.forward*.105f:Vector3.zero);

        // Where that begins. Wall and ceiling plates are placed by their middle, a shelf by its lower board.
        internal static float Low(in HomeFitting f) => f.Position.y-
            (f.Kind==HomeKind.SandBed?.92f:f.Mount is not (HomeMount.Wall or HomeMount.Ceiling)?0:f.Kind==HomeKind.Shelf?.06f:Bulk(f.Kind).y/2);

        // What stands in the way of a boot. Lamps, panels and shelves hang above it.
        internal static bool Stands(HomeKind kind) => kind is not (HomeKind.Lamp or HomeKind.Panel or HomeKind.Heater or HomeKind.Cooler or HomeKind.Thermometer or HomeKind.Shelf or HomeKind.Pad or HomeKind.DrayOutline);

        // A fitting that a wall would cut, or that would stand in a doorway. The
        // wall that carries it does not count.
        internal static HomeRefusal Cuts(in HomeFitting f,ushort key,HomeKind kind)
        {
            if(kind==HomeKind.Steps || Slot(key)==Floor || Host(f,out var host) && host==key) return HomeRefusal.None;
            var at=Centre(key);
            var p=Middle(f);
            var bulk=Bulk(f);
            float low=Low(f);
            float turn=Slot(key)==West?90:0, yaw=f.Yaw*HomeFitting.Turn;
            bool Meets(float wide,float deep,float high) => low<at.y+high && low+bulk.y>at.y+.05f &&
                Crossed(new(p.x,p.z),yaw,new(bulk.x,bulk.z),new(at.x,at.z),turn,new(wide,deep));
            // Cabinets stand with their backs a finger from the middle of the wall.
            if(Meets(1.5f,.004f,Clear)) return HomeRefusal.Room;
            return Doorway(kind) && Stands(f.Kind) && Meets(.5f,.8f,2.1f)?HomeRefusal.Doorway:HomeRefusal.None;
        }

        internal static bool Meets(in HomeFitting a,in HomeFitting b)
        {
            if(a.Kind is HomeKind.DrayOutline or HomeKind.Greenhouse && b.Kind==HomeKind.Pad || b.Kind is HomeKind.DrayOutline or HomeKind.Greenhouse && a.Kind==HomeKind.Pad) return false;
            var p=Middle(a); var q=Middle(b);
            var m=Bulk(a); var n=Bulk(b);
            float lowA=Low(a), lowB=Low(b);
            if(lowA>=lowB+n.y || lowB>=lowA+m.y) return false;
            return Crossed(new(p.x,p.z),a.Yaw*HomeFitting.Turn,new(m.x,m.z),new(q.x,q.z),b.Yaw*HomeFitting.Turn,new(n.x,n.z));
        }

        // Two turned rectangles in plan, by their four separating axes.
        internal static bool Crossed(Vector2 a,float turnA,Vector2 halfA,Vector2 b,float turnB,Vector2 halfB)
        {
            static Vector2 Axis(float yaw) => new(Mathf.Cos(yaw*Mathf.Deg2Rad),-Mathf.Sin(yaw*Mathf.Deg2Rad));
            Vector2 ax=Axis(turnA), ay=Axis(turnA-90), bx=Axis(turnB), by=Axis(turnB-90), gap=b-a;
            bool Apart(Vector2 n) => Mathf.Abs(Vector2.Dot(gap,n))>=
                Mathf.Abs(Vector2.Dot(ax,n))*halfA.x+Mathf.Abs(Vector2.Dot(ay,n))*halfA.y+
                Mathf.Abs(Vector2.Dot(bx,n))*halfB.x+Mathf.Abs(Vector2.Dot(by,n))*halfB.y-.001f;
            return !(Apart(ax) || Apart(ay) || Apart(bx) || Apart(by));
        }
    }

    // What a part is made of, and what somebody has of it. The weight of a part is
    // HomeShape.Kg and stays that. This only says how much of it is bars, a kilogram each.
    internal readonly struct HomeCost
    {
        const int Fittings=10; // Bars in the leaf of a door or the pane of a window.
        // No part takes carbon or hard alloy. They are here for what the large printer makes.
        internal readonly int Blocks, Steel, Glass, Aluminium, Wire, Cells, Carbon, Alloy;
        internal HomeCost(int blocks,int steel=0,int glass=0,int aluminium=0,int wire=0,int cells=0,int carbon=0,int alloy=0) =>
            (Blocks,Steel,Glass,Aluminium,Wire,Cells,Carbon,Alloy)=(blocks,steel,glass,aluminium,wire,cells,carbon,alloy);
        internal int Kg => Blocks+Steel+Glass+Aluminium+Wire+Cells+Carbon+Alloy;
        // Without what no part is made of.
        internal HomeCost Building => new(Blocks,Steel,Glass,Aluminium,Wire,Cells);

        internal static HomeCost Of(HomeKind kind)
        {
            if(kind==HomeKind.Greenhouse) return Greenhouse.Materials;
            HomeCost bars=kind switch
            {
                HomeKind.Door=>new(0,steel:Fittings),
                HomeKind.Window=>new(0,glass:Fittings),
                HomeKind.SolarArray=>new(0,steel:80,glass:120,aluminium:120,wire:100),
                HomeKind.Solar=>new(0,glass:6,aluminium:6,wire:4),
                HomeKind.Turbine=>new(0,steel:12,wire:4),
                HomeKind.Battery=>new(0,steel:4,wire:4,cells:12),
                HomeKind.Dock=>new(0,steel:4,wire:2),
                HomeKind.Lamp=>new(0,steel:1,glass:1,wire:1),
                HomeKind.Panel or HomeKind.Thermometer=>new(0,glass:2,wire:1),
                HomeKind.Heater or HomeKind.Cooler=>new(0,steel:2,glass:1,wire:3),
                HomeKind.AirUnit=>new(0,steel:5,wire:3),
                HomeKind.Press=>new(0,steel:15,wire:5),
                HomeKind.Printer=>new(0,steel:5,glass:2,wire:3),
                HomeKind.Charger=>new(0,steel:15,wire:5), // With one robot, like its weight.
                HomeKind.Locker or HomeKind.Bunk or HomeKind.OilTank=>new(0,steel:3),
                HomeKind.Closet=>new(0,steel:4),
                HomeKind.SuitStand=>new(0,steel:2),
                HomeKind.Table=>new(0,steel:2),
                HomeKind.Chair or HomeKind.Shelf=>new(0,steel:1),
                // The furnace and the power post stay blocks, or a new journey never gets its first bar.
                _=>default
            };
            // Steps go down in one piece, including their steel frame.
            if(HomeShape.Framable(kind) || kind==HomeKind.Steps) bars+=Frames(1);
            return new HomeCost(HomeShape.Kg(kind)-bars.Kg)+bars;
        }
        // A pair of robots is two times one, and so is what it gives back.
        internal static HomeCost Of(in HomeFitting f) => f.Kind==HomeKind.Charger && !f.Solo?Of(f.Kind)+Of(f.Kind):Of(f.Kind);
        internal static HomeCost Frames(int count) => new(0,steel:count*HomeShape.FrameKg);
        internal static HomeCost Of(in HomePart part) => part.Framed?Frames(1):Of(part.Kind);
        internal static HomeCost Due(in HomePart part) => part.Framed?Of(part.Kind)-Of(part):default;

        public static HomeCost operator +(in HomeCost a,in HomeCost b) => new(a.Blocks+b.Blocks,a.Steel+b.Steel,a.Glass+b.Glass,
            a.Aluminium+b.Aluminium,a.Wire+b.Wire,a.Cells+b.Cells,a.Carbon+b.Carbon,a.Alloy+b.Alloy);
        public static HomeCost operator -(in HomeCost a,in HomeCost b) => new(a.Blocks-b.Blocks,a.Steel-b.Steel,a.Glass-b.Glass,
            a.Aluminium-b.Aluminium,a.Wire-b.Wire,a.Cells-b.Cells,a.Carbon-b.Carbon,a.Alloy-b.Alloy);

        // The bars that are missing. Blocks are HomeRefusal.Stock and counted by the ledger.
        internal HomeRefusal Short(in HomeCost have) => Steel>0 && Steel>have.Steel?HomeRefusal.Steel:Glass>0 && Glass>have.Glass?HomeRefusal.Glass:
            Aluminium>0 && Aluminium>have.Aluminium?HomeRefusal.Aluminium:Wire>0 && Wire>have.Wire?HomeRefusal.Wire:
            Cells>0 && Cells>have.Cells?HomeRefusal.Cells:Carbon>0 && Carbon>have.Carbon?HomeRefusal.Carbon:Alloy>0 && Alloy>have.Alloy?HomeRefusal.Alloy:HomeRefusal.None;
        internal HomeCost Beyond(in HomeCost have) => new(Math.Max(0,Blocks-have.Blocks),Math.Max(0,Steel-have.Steel),Math.Max(0,Glass-have.Glass),
            Math.Max(0,Aluminium-have.Aluminium),Math.Max(0,Wire-have.Wire),Math.Max(0,Cells-have.Cells),
            Math.Max(0,Carbon-have.Carbon),Math.Max(0,Alloy-have.Alloy));

        internal string Words
        {
            get
            {
                string text=Blocks!=0 || Kg==0?$"{Blocks:N0} blocks":"";
                if(Steel>0) text+=(text.Length>0?" + ":"")+$"{Steel:N0} steel";
                if(Glass>0) text+=(text.Length>0?" + ":"")+$"{Glass:N0} glass";
                if(Aluminium>0) text+=(text.Length>0?" + ":"")+$"{Aluminium:N0} aluminium";
                if(Wire>0) text+=(text.Length>0?" + ":"")+$"{Wire:N0} wire";
                if(Cells>0) text+=(text.Length>0?" + ":"")+$"{Cells:N0} cells";
                if(Carbon>0) text+=(text.Length>0?" + ":"")+$"{Carbon:N0} carbon";
                if(Alloy>0) text+=(text.Length>0?" + ":"")+$"{Alloy:N0} hard alloy";
                return text;
            }
        }
    }
}
