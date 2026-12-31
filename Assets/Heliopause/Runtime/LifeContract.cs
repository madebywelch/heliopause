namespace Heliopause
{
    // The words that every part of the living world shares. Places decides who
    // lives where and when, Lives decides what an animal near a player does,
    // and the bodies draw it. Additions only.
    public enum LifeSeason:byte { Greenup,Birth,Plenty,Rut,Thinning,Hard }
    public enum LifeStation:byte { None,Feed,Water,Bed,Lookout,Nursery,Display,Salt,Den,Crossing,Bask,Refuge }
    public enum LifeCause:byte { None,Young,Hunter,Hardship,Age,Fall,People }
    public enum LifeEventKind:byte { None,Birth,Contest,Hunt,Crossing }
    public enum FaunaAct:byte { Free,Graze,Walk,Drink,Wade,Lick,Lie,Watch,Bask,Nurse,Nuzzle,Play,Display,Parallel,Clash,Shove,Court,Guard,Mark,Call,Stalk,Ambush,Drag,Carry,Stand,Limp,Rear,Ring,Freeze,Soar,Perch,Dig,Tamp,Sew,Roll }
    public enum FaunaCueKind:byte { Person,Trike,Ship,Tool,Hunter,Carcass,SkyAlarm,GroundAlarm,Kite }

    internal static class FaunaKinds
    {
        public const int Reedhart=0,Sailback=1,Tidecrown=2,Frostback=3,Riftstalker=4,Ledgehorn=5,Stonepip=6,Ferndiver=7,Galekite=8,Lowmane=9,Count=10;
        // Slot 127 is outside surveyed herds. Only single adult releases use
        // it, always in the first seat, even when far from their home world.
        internal const uint PlacedSlot=127;
        internal static bool Released(uint herd,int species,int seat) =>
            (herd&PlacedSlot)==PlacedSlot && seat==0 &&
            species is Reedhart or Frostback or Riftstalker or Ledgehorn or Ferndiver or Lowmane;

        // Bodies only. No herd seats, ledger entries or network species yet.
        public const int Mender=Count,Thimbleback=Count+1,Thatchcurl=Count+2,Longhand=Count+3,Hemling=Count+4,Dewneck=Count+5,Cellarer=Count+6,Pocketbill=Count+7,Stitchcase=Count+8,Foldray=Count+9,StitchcaseAdult=Count+10,Leafturner=Count+11,Tuftling=Count+12;
    }

    // Metres, degrees and shares of 0 to 1. Water is height above the waterline
    // and negative below it. Stream, Trail and Steep are metres to the nearest
    // drink, worn path and ground over 40 degrees.
    internal struct LifeGround
    {
        public float Height,Life,Water,Slope,Relief,Bedrock,Soil,Cracks,Moisture,Grass,Fed,Canopy,Fringe,Temperature,Frost,Heat,Wind,Sand,Stream,Trail,Steep;
        public float Mean,Lichen,Cushion;
    }

    internal struct LifeSite
    {
        public double East,North;
        public float Height,Score,Heading;
        public float Room; // How far from the middle a body may stand
        public LifeStation Kind;
        public int Species;
        public ushort Index;
    }

    // What a herd is doing at one moment. Through runs from 0 to 1 over the season.
    internal struct HerdPlan
    {
        public uint Herd;
        public int Species,Seats;
        public double East,North,NextEast,NextNorth;
        public float Heading,Speed,Through,ActAge,ActLeft;
        public LifeSeason Season;
        public LifeStation Station;
        public ushort Site;
        public FaunaAct Act;
        public bool Moving;
    }

    internal struct LifeEvent
    {
        public LifeEventKind Kind;
        public double Start,East,North;
        public float Length;
        public uint HerdA,HerdB;
        public byte SeatA,SeatB;
        public bool Success;
    }

    internal struct FaunaCue
    {
        public FaunaCueKind Kind;
        public double East,North;
        public float Height,Loud,Age;
        public uint Id;
    }

    // Degrees added to the carriage. Rear, Kneel, Crest and Swell run from 0 to
    // 1. With Reach the neck is solved so that the lips meet LipHeight.
    internal struct FaunaGesture
    {
        public float Neck,NeckYaw,Face,Jaw,Rear,Kneel,Lean,Tail,Crest,Swell,LipHeight;
        public bool Reach;
    }

    internal interface IFaunaPose
    {
        void Advance(in FaunaContact a,float seconds);
        void Write(System.Span<UnityEngine.Vector4> rows);
        float Seconds {get;}
        float Lungs {get;}
        float Crest {get;}
        float Young {get;}
        float Old {get;}
        float Flush {get;}
        float Dead {get;}
    }
}
