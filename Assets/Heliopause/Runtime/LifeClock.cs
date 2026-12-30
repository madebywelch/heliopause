using System;

namespace Heliopause
{
    // One clock for every herd, alone or in a crew. An animal year is six
    // seasons and eight rounds of a herd's day. Nothing here is stored.
    internal static class LifeClock
    {
        public const double YearSeconds=7440, SeasonSeconds=YearSeconds/6, RoundSeconds=930;
        // A new journey opens late in the green-up, so the first calves arrive
        // while the player is still looking around. Whole years keep ages positive.
        const double Epoch=64+.09;

        public static double Now => BinarySystem.Time;
        internal static double YearSpan(int world) => world==2?Raintripe.Year:YearSeconds;
        internal static double Duration => YearSpan(OceanWorld.World);

        // Worlds stand at different seasons. Herds of one world share theirs
        // to within two minutes, so neighbours do not all set off together.
        internal static double Lead(uint herd) => Lead(OceanWorld.World,herd);
        static double Lead(int world,uint herd)
        {
            float phase=LifeHash.UnitOn(world,herd,71);
            return world==2?64+.85*phase:Epoch+world/6d+phase*(120/YearSeconds);
        }
        public static double Year(uint herd,double now) => Year(OceanWorld.World,herd,now);
        internal static double Year(int world,uint herd,double now) => now/YearSpan(world)+Lead(world,herd);
        internal static double At(uint herd,double year) => At(OceanWorld.World,herd,year);
        internal static double At(int world,uint herd,double year) => (year-Lead(world,herd))*YearSpan(world);

        public static LifeSeason Season(uint herd,double now,out float through)
        {
            if(OceanWorld.World!=2) return SeasonOf(Year(herd,now),out through);
            // The long day drives Lumen's herds. There is no seasonal migration.
            through=0;
            return LifeSeason.Plenty;
        }
        internal static LifeSeason SeasonOf(double year,out float through)
        {
            double x=6*(year-Math.Floor(year));
            int season=Math.Min(5,(int)x);
            through=(float)Math.Min(1,x-season);
            return (LifeSeason)season;
        }
        // Year fraction at which a season begins.
        internal static double Opening(LifeSeason season) => (int)season/6d;
    }

    // Every choice follows from the seed of the world, a herd and a purpose.
    internal static class LifeHash
    {
        static uint Stir(uint h)
        {
            unchecked
            {
                h=(h^(h>>16))*0x7feb352du;
                h=(h^(h>>15))*0x846ca68bu;
                return h^(h>>16);
            }
        }
        static uint Join(uint h,uint k) => Stir(unchecked(h*747796405u+k+0x2f0b4c47u));

        internal static uint Of(uint herd,uint a,uint b=0,uint c=0) =>
            Seeded(OceanWorld.Seed(OceanWorld.World),herd,a,b,c);
        internal static uint Seeded(uint seed,uint herd,uint a,uint b=0,uint c=0) =>
            Join(Join(Join(Join(seed,herd),a),b),c);
        internal static float Unit(uint herd,uint a,uint b=0,uint c=0) => UnitOn(OceanWorld.World,herd,a,b,c);
        internal static float UnitOn(int world,uint herd,uint a,uint b=0,uint c=0) =>
            (Seeded(OceanWorld.Seed(world),herd,a,b,c)>>8)*(1f/16777216);
    }
}
