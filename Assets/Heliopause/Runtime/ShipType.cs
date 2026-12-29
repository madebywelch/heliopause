using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // What each class of ship is. The menu, the flight model, saves and crews
    // read the same entry. Metres in ship axes, with +X to starboard, +Z ahead
    // and Y up. Deck height is per hull.
    [NoAutoStaticsCleanup]
    public sealed class ShipType
    {
        // An ideal strut. The sole is where the export shows it, before load.
        public readonly struct Leg
        {
            public readonly Vector3 Sole, Socket;
            internal Leg(Vector3 sole,Vector3 socket) { Sole=sole; Socket=socket; }
        }

        // The underside of a shoe: half its width and length, the cut at its
        // corners, and how far its middle lies past the ankle towards the toe.
        public readonly struct Tread
        {
            public readonly Vector2 Half;
            public readonly float Corner, Lead;
            internal Tread(Vector2 half,float corner,float lead) { Half=half; Corner=corner; Lead=lead; }
        }

        // Free volume in cubic metres, excluding equipment. Zero means no such room.
        public readonly struct Rooms
        {
            public readonly float Cabin, Engineering, Washroom, Hold;
            internal Rooms(float cabin,float engineering,float washroom,float hold=0)
            {
                Cabin=cabin;
                Engineering=engineering;
                Washroom=washroom;
                Hold=hold;
            }
        }

        // Where people stand and sit. Two ships with the same layout share one
        // object, so a visitor can keep their own forward cabin on screen.
        [NoAutoStaticsCleanup]
        public sealed class Layout
        {
            public Vector3 Spawn {get;private set;}
            // Which way one looks there, in degrees from the bow.
            internal float Facing {get;private set;}
            // For whoever arrives while the captain stands there.
            internal Vector3 Beside {get;private set;}
            // The eye is relative to the helm.
            public Vector3 Helm {get;private set;}
            public Vector3 Eye {get;private set;}
            public Vector3 HelmExit {get;private set;}
            internal float Gaze {get;private set;}=4.2f;
            // How far the way behind him has to be free. The van has a door there.
            internal float Retreat {get;private set;}=.7f;
            public Vector3 LoungeAft {get;private set;}
            public Vector3 LoungeFore {get;private set;}
            // Which way the benches face, and where one stands up from them.
            internal float LoungeYaw {get;private set;}
            internal Vector3[] LoungeExits {get;private set;}
            // Where one sits in the open side door with the boots on the step.
            internal Vector3 Sill {get;private set;}=Vector3.positiveInfinity;
            public Vector3 BerthApproach {get;private set;}
            // Where one lies: the eyes, the feet, and the edge to sit on in
            // between, which way the sleeper looks and which way the aisle is.
            internal Vector3 Pillow {get;private set;}
            internal Vector3 Foot {get;private set;}
            internal Vector3 Edge {get;private set;}
            internal float Window {get;private set;}
            internal int Aisle {get;private set;}
            // Height of the ceiling over the helm, and how far aft of it a capsized
            // pilot may also stand.
            internal float Overhead {get;private set;}
            internal float Aft {get;private set;}

            internal static readonly Layout Cutter=new()
            {
                Spawn=new(0,.06f,4.4f), Beside=new(0,.04f,6),
                Helm=new(.91f,0,8.83f), Eye=new(0,1.35f,.09f), HelmExit=new(0,.045f,8.54f),
                LoungeAft=new(2.674f,-KestrelLounge.Drop,2.7775f), LoungeFore=new(2.674f,-KestrelLounge.Drop,3.5825f),
                LoungeYaw=-90, LoungeExits=new Vector3[]{ new(.67f,.045f,2.7775f),new(.67f,.045f,3.5825f),new(1.91f,.045f,4.60f) },
                BerthApproach=new(-1.28f,.03f,6.77f),
                Pillow=new(-2.27f,.97f,7.42f), Foot=new(-2.384f,.733f,5.922f), Edge=new(-1.837f,1.42f,6.87f), Window=247, Aisle=1,
                Overhead=2.34f, Aft=7.48f
            };
            internal static readonly Layout Driller=new()
            {
                // Both doors are in view.
                Spawn=new(1.35f,.06f,5.45f), Facing=205, Beside=new(1.35f,.06f,4.7f),
                Helm=new(0,1.28f,9.3f), Eye=new(0,1.24f,.15f), HelmExit=new(0,1.295f,8.55f),
                // The seat at the window over the drill faces aft.
                LoungeAft=new(0,2.1255f,5.62f), LoungeFore=Vector3.positiveInfinity,
                LoungeYaw=180, LoungeExits=new Vector3[]{ new(-.19f,1.295f,7.35f),new(-.7f,1.295f,8.2f) },
                BerthApproach=new(-.19f,1.295f,7.15f),
                Pillow=new(1.41f,2.92f,6.30f), Foot=new(1.445f,2.687f,4.80f), Edge=new(.98f,3.34f,5.75f), Window=113, Aisle=-1,
                Overhead=3.6f, Aft=7.4f
            };
            internal static readonly Layout Builder=new()
            {
                // Heron is drawn from the soles of her feet, with the cabin 2.45 m above them.
                Spawn=new(-.27f,2.5f,9.6f), Beside=new(1.05f,2.50f,9.72f),
                Helm=new(0,2.45f,11), Eye=new(0,1.24f,.20f), HelmExit=new(-.27f,2.47f,10.15f), Retreat=.4f, Gaze=18,
                LoungeAft=new(0,2.45f,7.02f), LoungeFore=Vector3.positiveInfinity, LoungeYaw=180,
                LoungeExits=new Vector3[]{new(-.12f,2.47f,7.85f),new(-.12f,2.47f,8.35f)},
                BerthApproach=new(-.45f,2.47f,8.55f),
                Pillow=new(0,5.45f,7.15f), Foot=new(0,5.22f,5.70f), Edge=new(-.29f,5.52f,7.8f), Window=260, Aisle=-1,
                Overhead=4.8f, Aft=8.45f
            };
            internal static readonly Layout Van=new()
            {
                // In the porch, before the side door.
                Spawn=new(-.05f,.06f,.35f), Facing=110, Beside=new(.45f,.06f,-.45f),
                Helm=new(-.74f,-.03f,2.05f), Eye=new(0,1.34f,.11f), Gaze=15, Retreat=.05f, HelmExit=new(-.02f,.015f,1.60f),
                // The friend's seat beside the pilot and the sill in the open side door.
                LoungeAft=new(.74f,-.065f,2.05f), LoungeFore=Vector3.positiveInfinity, Sill=new(1.50f,-.545f,.10f),
                LoungeExits=new Vector3[]{ new(.02f,.015f,1.60f),new(1.05f,.015f,.12f) },
                BerthApproach=new(-.25f,.015f,-2.55f),
                // The pillow peaks at .987 m. Keep the suit above the quilt and the eyes above its collar.
                Pillow=new(-1.19f,1.23f,-2.10f), Foot=new(-1.19f,.99f,-3.60f), Edge=new(-.72f,1.36f,-2.75f), Window=250, Aisle=1,
                Overhead=2.33f, Aft=1.35f
            };
            internal static readonly Layout Hauler=new()
            {
                Spawn=new(0,.06f,6.4f), Beside=new(0,.06f,5.3f),
                Helm=new(0,1.4f,14.05f), Eye=new(0,1.24f,.17f), HelmExit=new(0,1.415f,13.25f),
                LoungeAft=new(.94f,1.4f-KestrelLounge.Drop,9.86f), LoungeFore=Vector3.positiveInfinity,
                LoungeExits=new Vector3[]{ new(.18f,1.415f,9.95f),new(.18f,1.415f,10.6f),new(.18f,1.415f,11.4f) },
                BerthApproach=new(.18f,1.415f,11.7f),
                Pillow=new(.985f,2.32f,12.43f), Foot=new(1.02f,2.087f,10.93f), Edge=new(.55f,2.74f,11.88f), Window=113, Aisle=-1,
                Overhead=3.5f, Aft=12.4f
            };
        }

        // The side door, in the plane of its closed seal. Out is the side of the
        // ship it opens to, and distances from the centre line count that way.
        internal readonly struct Doorway
        {
            internal readonly int Out;
            // Seal, how near its middle one blocks it, and how far in or out one
            // has to be before it shuts behind a boarding or a leaving pilot.
            internal readonly float Seal, Z, Reach, Inside, Clear;
            internal Doorway(int side,float seal,float z,float reach,float inside,float clear)
            {
                Out=side;
                Seal=seal;
                Z=z;
                Reach=reach;
                Inside=inside;
                Clear=clear;
            }
            internal bool Blocked(Vector3 feet) => Mathf.Abs(feet.x*Out-Seal)<.55f && Mathf.Abs(feet.z-Z)<Reach;
            internal bool Crossed(Vector3 feet,bool boarding) => boarding ? feet.x*Out<Inside : feet.x*Out>Clear;
        }

        // What the pilot of a hull with a plan sees between the uprights, as slopes
        // from the seated eye: half the pane ahead, from where to where a side pane
        // goes, how much further out all of that lies a unit higher up, the sill ahead
        // and at the sides, the head, the middle of a side pane and when the head is turned to it.
        internal readonly struct Glazing
        {
            readonly float bow,from,to,rake,low,flank,high;
            internal readonly float Side,Turn;
            // One upright a little to starboard of the pilot, where he sits to port of it.
            readonly float? post;
            internal Glazing(float bow,float from,float to,float rake,float low,float flank,float high,float side,float turn,float? post=null)
            {
                this.post=post;
                (this.bow,this.from,this.to,this.rake)=(bow,from,to,rake);
                (this.low,this.flank,this.high,Side,Turn)=(low,flank,high,side,turn);
            }
            // 1 ahead, 2 to port, 3 to starboard, 0 on an upright.
            internal int Bay(float x,float y)
            {
                if(post is float p)
                {
                    p+=rake*y;
                    return x<p-from && x>-bow ? 1 : x>p+from && x<to ? 3 : 0;
                }
                float side=Mathf.Abs(x), lean=rake*Mathf.Max(0,y);
                return side<bow+lean ? 1 : side>from+lean && side<to ? x<0 ? 2 : 3 : 0;
            }
            float Sill(float x) => Mathf.Abs(x)<bow ? low : flank;
            internal int Pane(float x,float y) => y<Sill(x) || y>high ? 0 : Bay(x,y);
            // A world is seen right up to the frames.
            internal bool Window(float x,float y) => y>Sill(x)-.02f && y<high+.02f && Mathf.Abs(x)<to+.05f;
        }

        // A way out into space: where the safety line hooks on, the middle of the
        // air just outside the opening, the feet of someone back inside, the edge
        // where soil starts to cover it, and the direction that leads out.
        internal readonly struct Exit
        {
            internal readonly Vector3 Hook, Doorway, Landing, Sill, Out;
            internal Exit(Vector3 hook,Vector3 doorway,Vector3 landing,Vector3 sill,Vector3 outward)
            {
                Hook=hook;
                Doorway=doorway;
                Landing=landing;
                Sill=sill;
                Out=outward;
            }
        }

        // Saves and crews carry this number. Never change one or use it again,
        // even after a ship is gone. Zero is the old Surveyor rig, and also what
        // a save written before ship numbers reads as.
        public int Id {get;private set;}
        // Scanner radii in metres. Older hulls carry the Swift array.
        internal float OreRange {get;private set;}=1500;
        internal float WildlifeRange {get;private set;}=LifeDetector.Range;
        public string Name {get;private set;}
        public string Role {get;private set;}
        // As the instruments and the title write it, made once for the frame loop.
        string plate, masthead;
        public string Plate => plate??=Name.ToUpperInvariant();
        public string Masthead => masthead??=string.Join<char>(" ",Plate)+(Role==null?"":"    /    "+Role);
        // The model under Resources. A ship with a donor holds only the parts
        // that differ from it.
        public string Model {get;private set;}
        public ShipType Donor {get;private set;}
        // A hull with a table of its own moving parts, and the model of its
        // rooms if that is a file of its own.
        internal string Plan {get;private set;}
        internal string Fitout {get;private set;}
        // Width, height above level ground on parked legs, and length of the hull,
        // without its stair and stern ramp. The ship check measures the model.
        public Vector3 Size {get;private set;}

        public float DryKg {get;private set;}
        // As delivered, with full tanks and building stock. A quarter of it stands on each shoe.
        internal float ParkedKg => DryKg+WaterState.FreshCapacity+HomeLedger.Issued;
        // Air drag per kilogram against Kestrel's.
        public float Drag {get;private set;}=1;
        // Metres ahead of the centre of the gear where cargo rides, and how much
        // of it adds to the inertia in a turn.
        public float CargoArm {get;private set;}
        public float CargoInertia {get;private set;}
        // Metres that the empty ship balances ahead of the middle of its gear,
        // height of that point above the deck, and its principal moments per
        // unit mass (m²).
        internal float Balance {get;private set;}
        internal float Heart {get;private set;}=1;
        internal Vector3 Inertia {get;private set;}=new(61,68,11);
        // Thrust against Kestrel's engines, and how fast the ship may turn against
        // Kestrel. Weight alone decides how slowly a turn gathers and stops.
        internal float Drive {get;private set;}=1;
        // The pitch of her one living tone. A heavier ship is lower. It stays 1 for a ship
        // with a recording of her own, Resources/Ship/Engine and her name.
        internal float Tone {get;private set;}=1;
        internal float Agility {get;private set;}=1;
        // What the lift engines can hold up together, in kilonewtons.
        internal float LiftKN {get;private set;}=float.PositiveInfinity;
        // Kilograms of goods that she flies with as if they were not there. With twice as
        // much she stays on the ground on Vesper. A ship without a figure has no such limit.
        internal float LoadKg {get;private set;}=float.PositiveInfinity;
        // Beam and length of the hull where it floats.
        internal Vector2 Waterplane {get;private set;}=new(6.38f,18.3f);

        public Layout Deck {get;private set;}
        internal bool UtilityRoom => this==Surveyor || Deck==Layout.Cutter || Plumbing==Pipes.Basin;
        internal Doorway Entry {get;private set;}
        internal Exit Side {get;private set;}=new(BoardingSteps.SafetyRail,new(4.05f,1.08f,-4.10f),new(1.62f,.05f,-4.10f),new(4.5f,.05f,KestrelWalk.Entrance),Vector3.right);
        internal Exit Aft {get;private set;}=new(CargoRamp.SafetyRail,new(0,1.25f,-18.15f),new(0,.05f,-16.1f),CargoRamp.Hinge,Vector3.back);
        internal Exit Way(Lifeline.Rail rail) => rail==Lifeline.Rail.Stern ? Aft : Side;
        // The ground power socket, on an upright face that a person can reach.
        internal PowerPort.Socket Port {get;private set;}=PowerPort.Beside;
        // The bodies are driven by named channels with rules for what waits for what:
        // the table of them, and the class that draws the ship.
        internal Func<ChannelPlan> Table {get;private set;}
        internal Func<GameObject,ChannelHull> Hangs {get;private set;}
        internal bool Channels => Table!=null;
        // Coarser files of the same hull, read ahead with it, and the one whose
        // plates stop the rain.
        internal string[] Coarser {get;private set;}=Array.Empty<string>();
        internal string Catchment {get;private set;}
        // The glass in the plan that shows the map, the flight and the systems, and
        // the small screens with a page of their own.
        internal string[] Displays {get;private set;}
        // Whether there is room for keys under each page.
        internal bool Strips {get;private set;}=true;
        internal (string screen,string page)[] Boards {get;private set;}=Array.Empty<(string,string)>();
        internal Glazing Panes {get;private set;}
        // Where the machines of a hull with a plan stand, for the ear.
        internal ShipAcoustics.Plant Machines {get;private set;}
        // The pictures of her rooms that shiny things in them mirror.
        internal RoomImages.Image[] Radiance {get;private set;}
        // Carries an eye that finds ore, see OreEye.
        internal bool OreEye {get;private set;}
        // What runs with water in her: nothing, a full wet cell, or just a basin.
        internal enum Pipes { None, WetCell, Basin }
        internal Pipes Plumbing {get;private set;}
        // Where her printer and the socket for foam are built in, back to the wall.
        internal Pose? Printer {get;private set;}
        internal Pose? Foam {get;private set;}
        // Has a crane under its roof that people drive.
        internal bool Craned => Machines?.Crane!=null;
        // The rooms, the doors between them and where one ends and the next begins.
        public ShipAir.Layout Air {get;private set;}
        public Rooms Volumes => Air.Volumes;
        // The surfaces that keep the air in and that people walk on. Null for the
        // old rig, whose scene and scripts hold them.
        internal HullWalls Walls {get;private set;}
        // What the ground and other ships meet, and the farthest that any of it
        // lies from the origin.
        KestrelHull.Form form;
        internal KestrelHull.Form Form
        {
            // Unity reads no table while it builds the scene's objects.
            get => form??=ShipPlan.Load(Plan).Form(this==Heron ? -3.92f : .388f);
            private set => form=value;
        }
        internal float Reach {get;private set;}
        // Where the attitude jets sit in the skin.
        internal KestrelDrives.Port[] Ports {get;private set;}
        // Four main outlets from port to starboard, then the lift outlets, port
        // and starboard, fore and aft. An outlet without a bore is not there.
        internal KestrelDrives.Bore[] Outlets {get;private set;}
        // The middle of the starboard engines, for their soot.
        internal Vector3 Exhaust => .5f*((Outlets[2].Radius>0 ? Outlets[2] : Outermost).Point+Outermost.Point);
        // Her lift engines turn on shafts and also push her along.
        internal bool Turning {get;private set;}
        // The starboard one of the main bells, or the only one.
        internal KestrelDrives.Bore Outermost => Outlets[Outlets[3].Radius>0?3:Outlets[0].Radius>0?0:7];
        // Arm of the fore lift and side jets over that of the aft ones.
        internal float LiftArms {get;private set;}=5.2f/7.1f;
        internal float SideArms {get;private set;}=8.76f/9.1f;
        // How the struts are built. Null for the old rig.
        internal Undercarriage Gear {get;private set;}
        // Which parts are plate, frame or lining.
        internal HullSkin Skin {get;private set;}=HullSkin.Cutter;
        // The aft body is the closed hold that CargoInterior fits out, behind the
        // doors of CargoDoor and CargoRamp. A ship with any other hold leaves this
        // false and brings its own.
        internal bool Stern {get;private set;}
        // Opens its hold with a ramp, of whichever kind.
        internal bool Ramped => Stern || Plan!=null && Air.Leaf(ShipAir.Control.Ramp)!=null;
        // How the reactor and its stations stand, from their place on Kestrel.
        internal Vector3 ReactorShift {get;private set;}
        internal float ReactorTurn {get;private set;}
        // The number by which ShipVolume.hlsl knows the hull, the rows in its
        // section map at 32 to a metre, and whether the foredeck lies open under a
        // visor, which takes a second section through the bow.
        internal int ShellKind {get;private set;}
        internal int ShellRows {get;private set;}
        internal bool Visor {get;private set;}
        public string Stowage {get;private set;}
        // One plain line on what it is for.
        public string Purpose {get;private set;}
        // Open floor where cargo comes aboard, half a case above it. Guidance leads here,
        // and a case that has lost its place looks for one from here.
        internal Vector3 Floor {get;private set;}
        // What carries freight below the belly, if she has that. Only a plan can say so.
        bool sought;
        ShipPlan.Slings slings;
        internal ShipPlan.Slings Slings
        {
            get
            {
                if(!sought)
                {
                    sought=true;
                    var plan=Plan==null ? null : ShipPlan.Load(Plan);
                    if(plan?.slings?.eyes is { Length:>5 }) slings=plan.slings.Fit(plan,Entry.Out);
                }
                return slings;
            }
        }
        // Carries a trike, its fuel cells and their dock, and where they stand.
        public bool Trike => Garage!=null;
        internal VehicleHold Garage {get;private set;}
        // A stern ramp lies on the ground with its armoured leaf and four slides.
        public float RampLeafKg {get;private set;}
        public float RampSlideKg {get;private set;}
        public Tread Shoe {get;private set;}

        Leg[] legs=Array.Empty<Leg>();
        public ReadOnlySpan<Leg> Legs => legs;

        public override string ToString() => Name;

        // Port, starboard, fore then aft. KestrelGear stands every ship on these.
        static readonly Leg[] cutterLegs={
            new(new(-2.37f,-2.25f,8.78f),new(-2.1f,-.68f,8.1f)),
            new(new(2.37f,-2.25f,8.78f),new(2.1f,-.68f,8.1f)),
            new(new(-3.77f,-2.25f,-9.52f),new(-3.25f,-.39f,-8.7f)),
            new(new(3.77f,-2.25f,-9.52f),new(3.25f,-.39f,-8.7f))
        };
        // From gear.py.
        static readonly Tread cutterShoe=new(new(.446f,.7245f),.163f,.0175f);
        static readonly Vector3 cutterFloor=new(.9f,.18f,-4.75f);
        static readonly Doorway cutterEntry=new(1,KestrelWalk.Seal,KestrelWalk.Entrance,1.15f,2.1f,3.3f);

        public static readonly ShipType Surveyor=new()
        {
            Id=0, Name="Surveyor", DryKg=14500, Reach=9.5f,
            Air=new(new(42,5,3),ShipAir.SurveyorDoors,ShipAir.SurveyorPlan), Floor=new(0,.18f,-1.5f),
            // Other ships meet it as a Kestrel. Its own sections are in HullSweep.
            Form=KestrelHull.Cutter, Inertia=new(18,21,5), Waterplane=new(3.7f,9.8f)
        };

        public static readonly ShipType Kestrel=new()
        {
            OreRange=3500, WildlifeRange=212,
            Id=1, Name="Kestrel", Role="Survey cutter", Model="Kestrel",
            Size=new(11.9f,6.0f,27.0f), DryKg=14500, LoadKg=3000,
            Deck=Layout.Cutter, Air=new(new(160,29,14),ShipAir.CutterDoors,ShipAir.CutterPlan), legs=cutterLegs, Shoe=cutterShoe,
            Entry=cutterEntry, Walls=new KestrelWalls(false), Form=KestrelHull.Cutter, Reach=14.75f, Ports=KestrelDrives.CutterPorts,
            Outlets=KestrelDrives.CutterOutlets, Gear=new CutterGear(),
            ShellKind=1, ShellRows=1024,
            Floor=cutterFloor, Stowage="Cargo anywhere on her decks",
            // On the bare wall between the lounge and the entry, clear of the arch
            // on one side and of the locker doors on the other.
            Printer=new(new(1.56f,.952f,-1.441f),Quaternion.Euler(0,180,0)),
            // On the bare lining opposite the hatch.
            Foam=new(new(-1.03f,1.2f,-4.62f),Quaternion.LookRotation(Vector3.right)),
            Purpose="Quick trips and surveys"
        };

        public static readonly ShipType Sounder=new()
        {
            OreRange=4000, WildlifeRange=218,
            Id=2, Name="Sounder", Role="Freighter", Model="Sounder", Donor=Kestrel,
            // The wider freighter presents more area to the air. Its hold hangs
            // aft of the gear, so freight there also resists a turn.
            Size=new(14.4f,7.0f,33.2f), DryKg=16300, Drag=1.10f, CargoArm=-12, CargoInertia=1,
            Deck=Layout.Cutter, Air=new(new(160,29,14,64),ShipAir.FreightDoors,ShipAir.FreightPlan), legs=cutterLegs, Shoe=cutterShoe,
            RampLeafKg=520, RampSlideKg=170,
            Entry=cutterEntry, Walls=new KestrelWalls(true), Form=KestrelHull.Freighter, Reach=KestrelHull.FreightRadius, Ports=KestrelDrives.FreightPorts,
            Outlets=KestrelDrives.FreightOutlets, Gear=new CutterGear(),
            Stern=true, ReactorShift=new(-7.515f,.04f,-11.12f), ReactorTurn=-90,
            // The ramp threshold sits beyond the cutter's last row.
            ShellKind=2, ShellRows=1152, Visor=true, Tone=.84f,
            Floor=new(0,.2f,-13.4f), Stowage="One open hold", Garage=VehicleHold.Freighter,
            Foam=new(new(-1.03f,1.2f,-4.62f),Quaternion.LookRotation(Vector3.right)),
            Purpose="Bulk freight, with a trike for the last mile"
        };

        // Port and starboard, fore and aft. The numbers of DrayPlan.json, which
        // cannot be read this early. The Dray checks compare the two.
        static readonly Leg[] haulerLegs={
            new(new(-5.05f,-1.25f,8.2f),new(-5.05f,3.45f,8.2f)),
            new(new(5.05f,-1.25f,8.2f),new(5.05f,3.45f,8.2f)),
            new(new(-5.55f,-1.25f,-11.3f),new(-5.55f,2.61f,-11.3f)),
            new(new(5.55f,-1.25f,-11.3f),new(5.55f,2.61f,-11.3f))
        };

        public static readonly ShipType Dray=new()
        {
            OreRange=4500, WildlifeRange=224,
            Id=3, Name="Dray", Role="Hauler", Model="Dray", Fitout="DrayInside", Plan="DrayPlan",
            Size=new(13.08f,7.48f,33.86f), DryKg=34000, LoadKg=24000, Drag=1.6f, CargoArm=.95f, CargoInertia=.6f,
            Balance=1.979f, Heart=2.762f, Inertia=new(84.4f,90.8f,10.6f),
            Drive=1.45f, Agility=.62f, LiftKN=784, Waterplane=new(5.4f,24),
            Deck=Layout.Hauler, Entry=new(-1,2.51f,6.5f,.92f,2.0f,3.0f),
            Side=new(new(-2.6f,1.27f,7.295f),new(-3.9f,1.08f,6.5f),new(-1.6f,.05f,6.5f),new(-2.9f,.05f,6.5f),Vector3.left),
            Aft=new(new(1.97f,1.2f,-8.57f),new(0,1.25f,-9.2f),new(0,.05f,-7.1f),new(0,0,-8.6f),Vector3.back),
            Port=new(new(2.522f,.5f,7.25f),Quaternion.LookRotation(Vector3.right)),
            Air=new(new(38,32.8f,4.2f,158.5f),ShipAir.HaulerDoors,ShipAir.HaulerPlan), legs=haulerLegs,
            // Round, so eight sides.
            Shoe=new(new(.8f,.8f),.469f,0),
            Walls=new DrayWalls(), Reach=KestrelHull.FreightRadius, Ports=KestrelDrives.HaulerPorts, Outlets=KestrelDrives.HaulerOutlets,
            LiftArms=7.771f/7.579f, SideArms=7.591f/12.679f, Gear=new RoundGear(()=>Dray,.36f,.14f,.24f,12.3f), Skin=HullSkin.Hauler,
            Coarser=new[]{"DrayNear","DrayFar","DrayVeryFar","DrayInsideNear","DrayInsideFar"}, Catchment="DrayNear",
            Displays=new[]{"Screen port 2","Screen starboard 1","Screen starboard 2"},
            Boards=new[]{("Screen port 1","load"),("Rear view port","stern"),("Rear view starboard","doors")},
            // Her screens stand before the lower part of the side panes.
            Panes=new(.36f,.60f,1,0,-.29f,-.20f,.29f,.76f,.47f), Machines=ShipAcoustics.Plant.Hauler,
            ShellKind=3, ShellRows=1152,
            Floor=new(.7f,.18f,-1.5f), Stowage="A crane you drive", Garage=VehicleHold.Hauler,
            // On the workbench in the lock, under its hood. The lamp keeps the other end.
            Printer=new(new(2.165f,.92f,6.72f),Quaternion.Euler(0,-90,0)),
            // Beside the crew door in the lock, over the rubber rail. The corner
            // aft of it, up to 5.42, is for the closet with the suits.
            Foam=new(new(-2.245f,1.3f,5.585f),Quaternion.LookRotation(Vector3.right)), Plumbing=Pipes.Basin,
            Radiance=new RoomImages.Image[]{ new("Cabin radiance",new(0,2.5f,13),RoomImages.Cell,256,12), new("Lock radiance",new(0,1.35f,6.2f),RoomImages.Lock,64,5),
                new("Hold radiance",new(0,1.4f,-.4f),RoomImages.Bay,128,12) },
            Purpose="A hauler for heavy loads, with a crane of her own"
        };

        // Port and starboard, fore and aft. The numbers of TurnstonePlan.json.
        static readonly Leg[] drillerLegs={
            new(new(-5.04f,-1.22f,7.25f),new(-4.55f,2.08f,7.25f)),
            new(new(5.04f,-1.22f,7.25f),new(4.55f,2.08f,7.25f)),
            new(new(-5.04f,-1.22f,-2.75f),new(-4.612f,1.7f,-2.75f)),
            new(new(5.04f,-1.22f,-2.75f),new(4.612f,1.7f,-2.75f))
        };

        // Balance and inertia are sums over the 18 lumps of her mass table, and Drive
        // is what her two main engines give that weight. CargoArm is the middle of
        // the two tanks.
        public static readonly ShipType Turnstone=new()
        {
            OreRange=3000, WildlifeRange=206,
            Id=4, Name="Turnstone", Role="Driller", Model="Turnstone", Plan="TurnstonePlan",
            Size=new(11.68f,7.42f,22.39f), DryKg=25000, Drag=1.4f, CargoArm=-6.17f, CargoInertia=.4f,
            Balance=-1.721f, Heart=1.641f, Inertia=new(29.6f,34f,6.4f),
            Drive=.85f, Agility=.75f, LiftKN=500, Waterplane=new(5.2f,20),
            Deck=Layout.Driller, Entry=new(1,2.575f,5.05f,.92f,2.1f,3.1f),
            Side=new(new(2.72f,1.27f,4.4f),new(4,1.08f,5.05f),new(1.6f,.05f,5.05f),new(2.95f,.05f,5.05f),Vector3.right),
            Port=new(new(2.642f,.5f,.7f),Quaternion.LookRotation(Vector3.right)),
            Air=new(new(34.5f,9.6f,2.1f,22),ShipAir.DrillerDoors,ShipAir.DrillerPlan,true), legs=drillerLegs,
            Shoe=new(new(.8f,.8f),.469f,0),
            Walls=new DrillerWalls(), Reach=12.2f, Ports=KestrelDrives.DrillerPorts, Outlets=KestrelDrives.DrillerOutlets,
            LiftArms=6.871f/5.579f, SideArms=6.721f/8.029f, Skin=HullSkin.Driller,
            Gear=new RoundGear(()=>Turnstone,.24f,.14f,.22f,14),
            ShellKind=3, ShellRows=1152,
            Table=TurnstonePlan.Load, Hangs=at=>at.AddComponent<TurnstoneModel>(), Coarser=new[]{"TurnstoneNear","TurnstoneMid","TurnstoneLow","TurnstoneFar","TurnstoneVeryFar"}, Catchment="TurnstoneMid",
            Displays=new[]{"scan 2","well 3","tanks 1"}, Panes=new(.58f,.80f,1.6f,.7f,-.38f,-.38f,.8f,1.2f,.6f), Machines=ShipAcoustics.Plant.Driller,
            Floor=new(1.35f,.18f,5.3f), Stowage="14,000 L   /   12 t",
            // Over the bench in the lock. Its hoses end at the ceiling.
            Printer=new(new(-.52f,.92f,6.58f),Quaternion.Euler(0,180,0)),
            // On the bulkhead of the workshop, between its window and the hull.
            Foam=new(new(-2.2f,1.25f,4.18f),Quaternion.LookRotation(Vector3.forward)), Plumbing=Pipes.Basin,
            Radiance=new RoomImages.Image[]{ new("Cabin radiance",new(0,2.6f,8.2f),RoomImages.House,256,8), new("Lock radiance",new(-.2f,1.35f,5.4f),RoomImages.Shop,64,5),
                new("Drill room radiance",new(1.3f,1.5f,2.9f),RoomImages.Well,128,12) },
            Purpose="Open WELL at the helm to find oil on Vesper or lithium brine on Ochre"
        };

        static readonly Leg[] builderLegs={
            new(new(-5.05f,0,4.8f),new(-5.05f,6.95f,4.8f)),
            new(new(5.05f,0,4.8f),new(5.05f,6.95f,4.8f)),
            new(new(-5.05f,0,-9),new(-5.05f,6.95f,-9)),
            new(new(5.05f,0,-9),new(5.05f,6.95f,-9))
        };

        // HeronPlan's empty mass includes the water the flight model adds separately.
        // The centre is relative to the midway point between the legs, Z = -2.1.
        public static readonly ShipType Heron=new()
        {
            Id=5, Name="Heron", Role="Base builder", Model="Heron", Plan="HeronPlan",
            Size=new(14.594f,8.001f,26.316f), DryKg=20840, LoadKg=15000, Drag=1.5f, CargoArm=0, CargoInertia=.6f,
            Balance=.5876f, Heart=5.2483f, Inertia=new(55.65f,66.31f,12.95f),
            Drive=1.16f, Tone=.8f, Agility=.68f, LiftKN=772, Waterplane=new(3.5f,6.5f),
            Deck=Layout.Builder, Entry=new(1,1.8f,9.7f,.8f,1.23f,2.34f),
            Side=new(new(1.83f,3.56f,10.22f),new(2.7f,3.5f,9.7f),new(1.1f,2.49f,9.7f),new(1.98f,2.45f,9.7f),Vector3.right),
            Port=new(new(1.899f,2.95f,8.86f),Quaternion.LookRotation(Vector3.right)),
            Printer=new(new(-1.677f,3.3505f,10.03f),Quaternion.Euler(0,90,0)),
            Foam=new(new(-1.667f,3.7f,8.84f),Quaternion.LookRotation(Vector3.right)),
            Air=new(new(35.5f,4,2.6f),ShipAir.HeronDoors,ShipAir.HeronPlan), legs=builderLegs,
            Shoe=new(new(.8f,.8f),.469f,0), Gear=new RoundGear(()=>Heron,.33f,.14f,.24f,14),
            Walls=new HeronWalls(), Reach=14.7f, Ports=KestrelDrives.BuilderPorts, Outlets=KestrelDrives.BuilderOutlets,
            LiftArms=6.3124f/7.4876f, SideArms=6.3124f/7.4876f, Turning=true, Skin=HullSkin.Builder,
            ShellKind=3, ShellRows=1152,
            Table=HeronPlan.Load, Hangs=at=>at.AddComponent<HeronModel>(),
            Coarser=new[]{"HeronNear","HeronMid","HeronLow","HeronFar","HeronVeryFar"}, Catchment="HeronMid",
            Displays=new[]{"Screen starboard","Screen port",null}, Strips=false,
            Boards=new[]{("Crane screen port","frame"),("Crane screen starboard 1","payload"),("Crane screen starboard 2","jacks")},
            Panes=new(.80f,.9f,1.7f,.17f,-.48f,-.48f,1,1.1f,.55f), Machines=ShipAcoustics.Plant.Builder,
            Floor=new(1.05f,2.63f,8.1f), Stowage="External lifting frame",
            Radiance=new RoomImages.Image[]{
                new("Cabin radiance",new(0,3.8f,9.6f),new(new(0,3.625f,9.35f),new(3.9f,2.75f,6.9f)),256,8),
                new("Lock radiance",new(1.1f,3.6f,9.74f),new(new(1.135f,3.625f,9.74f),new(1.63f,2.75f,1.84f)),64,4),
                new("Bunk radiance",new(0,5.85f,6.8f),new(new(0,5.96f,6.825f),new(2.8f,2.28f,3.25f)),128,5) },
            Purpose="A lifting frame for building bases"
        };

        // Port and starboard, fore and aft. The numbers of SwiftPlan.json.
        static readonly Leg[] vanLegs={
            new(new(-1.56f,-1,3.70f),new(-1.08f,-.304f,3.22f)),
            new(new(1.56f,-1,3.70f),new(1.08f,-.304f,3.22f)),
            new(new(-1.56f,-1,-4.10f),new(-1.08f,-.186f,-3.62f)),
            new(new(1.56f,-1,-4.10f),new(1.08f,-.186f,-3.62f))
        };

        // The first ship of a new player. Number 5 belongs to the Heron. Balance, heart and
        // inertia are sums over her mass table in check.py of the drawing. The table counts 160 kg
        // of water, which every ship adds by itself.
        public static readonly ShipType Swift=new()
        {
            Id=6, Name="Swift", Role="Runabout", Model="Swift", Plan="SwiftPlan",
            Size=new(4.74f,3.56f,9.42f), DryKg=5650, Drag=.32f, CargoArm=.05f, CargoInertia=.5f,
            Balance=-.20f, Heart=.51f, Inertia=new(8.3f,9.1f,2.3f),
            Drive=.46f, Agility=1.3f, LiftKN=30, Waterplane=new(3.1f,7.8f),
            Deck=Layout.Van, Entry=new(1,1.80f,0,1.0f,1.35f,2.3f),
            Side=new(new(1.95f,1.05f,.80f),new(3.2f,1.08f,0),new(1.05f,.05f,0),new(2.15f,.05f,0),Vector3.right),
            Port=new(new(-1.845f,.25f,-1.5f),Quaternion.LookRotation(new(-1,-.12f,-.01f),Vector3.up)),
            Air=new(new(18.2f,16.8f,3.6f,14.5f),ShipAir.VanDoors,ShipAir.VanPlan), legs=vanLegs,
            Shoe=new(new(.33f,.33f),.193f,0),
            Walls=new VanWalls(), Reach=5.4f, Ports=KestrelDrives.VanPorts, Outlets=KestrelDrives.VanOutlets,
            LiftArms=2.92f/2.63f, SideArms=3.7f/3.6f, Skin=HullSkin.Van,
            Gear=new RoundGear(()=>Swift,.13f,.08f,.10f,14,.4f),
            ShellKind=3, ShellRows=1152, Turning=true, OreEye=true,
            Table=()=>ChannelPlan.Load<ChannelPlan>("SwiftPlan"), Hangs=at=>at.AddComponent<SwiftModel>(),
            Coarser=new[]{"SwiftNear","SwiftMid","SwiftLow","SwiftFar","SwiftVeryFar"}, Catchment="SwiftMid",
            Displays=new[]{"Screen starboard","Screen port",null}, Strips=false, Panes=new(.80f,.03f,1.7f,.17f,-.48f,-.48f,1,1.0f,.55f,.39f), Machines=ShipAcoustics.Plant.Van,
            Floor=new(.75f,.18f,.6f), Stowage="Crates inside, slings below",
            // On the fore end of the bench in the porch, and on the wall to the helm over the crates.
            Printer=new(new(-1.66f,.90f,.72f),Quaternion.Euler(0,90,0)),
            Foam=new(new(1.12f,1.35f,1.098f),Quaternion.LookRotation(Vector3.back)), Plumbing=Pipes.Basin,
            Radiance=new RoomImages.Image[]{ new("Cabin radiance",new(0,1.4f,2.2f),RoomImages.Helm,256,7), new("Lock radiance",new(.2f,1.35f,0),RoomImages.Porch,128,5),
                new("Berth radiance",new(-.2f,1.4f,-2.5f),RoomImages.Berth,128,5) },
            Purpose="A small van that flies. Your first ship"
        };

        static readonly ShipType[] all={Surveyor,Kestrel,Sounder,Dray,Turnstone,Heron,Swift};
        // Keep the fleet in ascending wire ID order. Throng sizes its tables from the last entry.
        public static ReadOnlySpan<ShipType> All => all;

        // Null for a number this build does not know.
        public static ShipType Find(int id)
        {
            foreach(var ship in all) if(ship.Id==id) return ship;
            return null;
        }

        public static ShipType Named(string name)
        {
            foreach(var ship in all) if(ship.Name==name) return ship;
            return null;
        }
    }

    // The ship this pilot flies. Changing it reloads the scene, so a rig never
    // changes under a flight.
    [AutoStaticsCleanup]
    public static partial class Fleet
    {
        // Unity deserializes scene objects before its Application APIs are safe.
        static ShipType Requested => ShipType.Named(Environment.GetEnvironmentVariable("HELIOPAUSE_SHIP"));
        static ShipType fallback=ShipType.Kestrel;
        internal static ShipType Chosen {get;private set;} = Requested;
        internal static ShipType Starter => Requested??ShipType.Swift;

        public static ShipType Active => Chosen??fallback;
        // Null returns to the rig the session began with.
        public static void Select(ShipType ship) => Chosen=ship;
    }

    public sealed partial class Expedition
    {
        // The pilot's own ship, also while aboard another. Kept apart from the
        // model, because the last save of a flight runs after Unity destroys it.
        public ShipType Hull {get;private set;}=ShipType.Surveyor;
        // The ship whose deck this is, which is a captain's while visiting.
        public ShipType ObservedHull => Crew?.Visiting==true && Crew.Deck is KestrelModel deck ? deck.Type : Hull;
    }
}
