using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // What each class of ship is. The menu, the flight model, saves and crews
    // read the same entry. Metres in ship axes, with +X to starboard, +Z ahead
    // and the deck at Y = 0.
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
            // The eye is relative to the helm.
            public Vector3 Helm {get;private set;}
            public Vector3 Eye {get;private set;}
            public Vector3 HelmExit {get;private set;}
            public Vector3 LoungeAft {get;private set;}
            public Vector3 LoungeFore {get;private set;}
            public Vector3 BerthApproach {get;private set;}

            internal static readonly Layout Cutter=new()
            {
                Spawn=new(0,.06f,4.4f),
                Helm=new(.91f,0,8.83f), Eye=new(0,1.35f,.09f), HelmExit=new(0,.045f,8.54f),
                LoungeAft=new(2.674f,-KestrelLounge.Drop,2.7775f), LoungeFore=new(2.674f,-KestrelLounge.Drop,3.5825f),
                BerthApproach=new(-1.28f,.03f,6.77f)
            };
        }

        // Saves and crews carry this number. Never change one or use it again,
        // even after a ship is gone. Zero is the old Surveyor rig, and also what
        // a save written before ship numbers reads as.
        public int Id {get;private set;}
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

        public Layout Deck {get;private set;}
        public Rooms Volumes {get;private set;}
        public string Stowage {get;private set;}
        // One plain line on what it is for.
        public string Purpose {get;private set;}
        // Carries a trike, its fuel cells and their dock.
        public bool Trike {get;private set;}
        // A stern ramp lies on the ground with its armoured leaf and four slides.
        public float RampLeafKg {get;private set;}
        public float RampSlideKg {get;private set;}
        public Tread Shoe {get;private set;}

        Leg[] legs=Array.Empty<Leg>();
        Vector3[] bays;
        public ReadOnlySpan<Leg> Legs => legs;
        public int Bays => bays.Length;
        public Vector3 Bay(int slot) => (uint)slot<bays.Length?bays[slot]:throw new ArgumentOutOfRangeException(nameof(slot));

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
        static readonly Vector3[] hatchRack={new(1.737f,1.292f,-5.1f)};

        public static readonly ShipType Surveyor=new()
        {
            Id=0, Name="Surveyor", DryKg=14500, Volumes=new(42,5,3), bays=hatchRack
        };

        public static readonly ShipType Kestrel=new()
        {
            Id=1, Name="Kestrel", Role="Survey cutter", Model="Kestrel",
            Size=new(11.9f,6.0f,27.0f), DryKg=14500,
            Deck=Layout.Cutter, Volumes=new(160,29,14), legs=cutterLegs, Shoe=cutterShoe,
            bays=hatchRack, Stowage="1 cargo rack",
            Purpose="Quick trips, surveys and small deliveries"
        };

        public static readonly ShipType Sounder=new()
        {
            Id=2, Name="Sounder", Role="Freighter", Model="Sounder", Donor=Kestrel,
            // The wider freighter presents more area to the air. Its hold hangs
            // aft of the gear, so freight there also resists a turn.
            Size=new(14.4f,7.0f,33.2f), DryKg=16300, Drag=1.10f, CargoArm=-12, CargoInertia=1,
            Deck=Layout.Cutter, Volumes=new(160,29,14,64), legs=cutterLegs, Shoe=cutterShoe,
            RampLeafKg=520, RampSlideKg=170,
            // Leave the port wheel track open all the way to the ramp and
            // room aft of the last receiver to reach the starboard ramp switch.
            bays=new Vector3[]{new(-1.5f,.58f,-11.15f),new(1.5f,.58f,-13.45f),new(1.5f,.58f,-15.48f)},
            Stowage="3 pallet bays", Trike=true,
            Purpose="Bulk freight, with a trike for the last mile"
        };

        static readonly ShipType[] all={Surveyor,Kestrel,Sounder};
        // The ships a pilot can pick, in the order the menu shows them.
        static readonly ShipType[] offered={Kestrel,Sounder};
        public static ReadOnlySpan<ShipType> All => all;
        public static ReadOnlySpan<ShipType> Offered => offered;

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

        // For callers that still know the ships as a flag.
        internal static ShipType Of(bool sounder) => sounder?Sounder:Kestrel;
    }

    // The ship this pilot flies. Changing it reloads the scene, so a rig never
    // changes under a flight.
    [AutoStaticsCleanup]
    public static partial class Fleet
    {
        // Null until something names a ship. Unity builds the scene's objects
        // before it allows Kestrel.Rig to ask whether this is a batch editor,
        // so field initializers must read this and not Active.
        internal static ShipType Chosen {get;private set;} =
            ShipType.Named(Environment.GetEnvironmentVariable("HELIOPAUSE_SHIP"));

        public static ShipType Active => Chosen??Kestrel.Rig;
        // Null returns to the rig the session began with.
        public static void Select(ShipType ship) => Chosen=ship;
    }

    public sealed partial class Expedition
    {
        // The pilot's own ship, also while aboard another. Kept apart from the
        // model, because the last save of a flight runs after Unity destroys it.
        public ShipType Hull {get;private set;}=ShipType.Surveyor;
    }
}
