using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // What somebody wears. The numbers are saved and sent.
    public enum Outfit : byte { None, Cabin, Field, Cold, Clothes }

    // What each suit is good for. Everything a suit changes in play is read from
    // this table, so a new suit is a row here and a model.
    internal static class Outfits
    {
        internal const int Count=5;

        internal readonly struct Info
        {
            internal readonly string Name;
            // Seconds of breathing, and the air in Celsius that it copes with by itself.
            internal readonly double Tank;
            internal readonly float Low, High;
            // Places on the belt and in the pack.
            internal readonly int Belt, Pack;
            // Against the field suit.
            internal readonly float Pace, Jump, Loud;

            internal Info(string name,double tank,float low,float high,int belt,int pack,float pace,float jump,float loud) =>
                (Name,Tank,Low,High,Belt,Pack,Pace,Jump,Loud)=(name,tank,low,high,belt,pack,pace,jump,loud);
        }

        // The tank of nobody is the tank he puts on next, so it only has to be a number.
        static readonly Info[] table={
            new("undergarments",600,10,32,2,0,1.08f,1.05f,.40f),
            new("cabin suit",240,0,38,4,4,1.04f,1,.70f),
            new("field suit",600,-10,50,8,20,1,1,1),
            new("deep cold suit",1200,-130,45,8,24,.80f,.72f,1.18f),
            new("everyday clothes",0,0,35,8,20,1,1,.55f)
        };

        internal static bool Suited(Outfit outfit) => outfit is Outfit.Cabin or Outfit.Field or Outfit.Cold;
        internal static bool Known(Outfit outfit) => (int)outfit<Count;
        internal static ref readonly Info Of(Outfit outfit) => ref table[Known(outfit)?(int)outfit:0];
        // Celsius outside the range of what he wears, below zero for cold.
        internal static float Beyond(Outfit outfit,float celsius)
        {
            ref readonly var kind=ref Of(outfit);
            return celsius<kind.Low?celsius-kind.Low:celsius>kind.High?celsius-kind.High:0;
        }
        internal static double LargestTank => table[(int)Outfit.Cold].Tank;

        // A suit off the body is a thing that hangs, lies or is carried.
        internal static Tool Item(Outfit outfit) => outfit switch
        {
            Outfit.Cabin=>Tool.CabinSuit, Outfit.Field=>Tool.FieldSuit, Outfit.Cold=>Tool.ColdSuit, _=>Tool.None
        };
        internal static Outfit Worn(Tool item) => item switch
        {
            Tool.CabinSuit=>Outfit.Cabin, Tool.FieldSuit=>Outfit.Field, Tool.ColdSuit=>Outfit.Cold, _=>Outfit.None
        };
        internal static bool Is(Tool item) => Worn(item)!=Outfit.None;

        // One bit for every place that takes something. A packed suit fills its own and
        // keeps the last free one shut.
        internal static uint Pockets(Outfit outfit,int bags)
        {
            ref readonly var kind=ref Of(outfit);
            uint open=((1u<<kind.Belt)-1) | (uint)((1UL<<kind.Pack)-1)<<Inventory.BeltSize;
            for(int i=Inventory.SlotCount-1;i>=0 && bags>0;i--)
                if((open>>i&1)!=0) { open&=~(1u<<i); bags--; }
            return open;
        }
    }
}
