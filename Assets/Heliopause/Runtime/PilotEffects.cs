namespace Heliopause
{
    internal static class PilotEffects
    {
        internal static float SlowAt(int rank) => rank switch { 1=>.4f, 2=>.45f, 3=>.5f, 4=>.55f, _=>.35f };
        internal static float CellReach(int rank) => rank switch { 1=>2.25f, 2=>2.5f, 3=>2.7f, 4=>2.9f, _=>Expedition.HandReach };
        internal static int FieldSeconds(int rank) => (int)Outfits.Of(Outfit.Field).Tank+60*rank;

        // Charge stays in seconds at the original rate. Only breathing gets cheaper.
        internal static float AirRate(int rank,float load) => (float)Outfits.Of(Outfit.Field).Tank/FieldSeconds(rank)+load;
    }

    public sealed partial class Expedition
    {
        // The journey record supplies the local pilot (-1) or a particular crew member.
        partial void ReadPilotRanks(int peer,ref int fortitude,ref int breathing,ref int reach);

        internal (int fortitude,int breathing,int reach) PilotRanks(int peer=-1)
        {
            int fortitude=0,breathing=0,reach=0;
            ReadPilotRanks(peer,ref fortitude,ref breathing,ref reach);
            return (fortitude,breathing,reach);
        }

        internal float SuitRate => PilotEffects.AirRate(PilotRanks().breathing,SuitLoad);
        internal float AirTime(double charge) => (float)charge/SuitRate;
    }
}
