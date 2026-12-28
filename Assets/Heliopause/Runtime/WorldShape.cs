namespace Heliopause
{
    // The body underneath the terrain. A new world is one row here, one in the
    // catalogue and one column of the ephemeris. Satellites follow the planets.
    // Light still knows one: SatelliteLight, and _AirlessSeed and _PlanetLight
    // in FlightScenery, read the first satellite.
    public static partial class OceanWorld
    {
        public const int PlanetCount = 4;

        internal sealed class Body
        {
            // Metres. Summit is the highest ground that warnings and streaming
            // have to expect. Contact flight begins at Contact, Ceiling is
            // where local flight hands over to an orbit and Parking is the
            // capture orbit.
            internal double Radius;
            internal float Summit = 150, Contact = 420, Parking = 145_000, Deep = 500_000, Ceiling;
            internal bool Air = true, Sea = true, Flora, Fauna;
            // Parent is the planet of a small airless moon, which is entered and
            // flown its own way. Host is the planet that any moon circles.
            internal int Parent = -1, Host = -1;
        }

        // Lumen's horizon is the widest and Cinder's the closest. Terrain noise
        // is measured in metres from the first landing, so hills and beaches
        // keep their scale and a larger world simply has more of them.
        const double OchreRadius = 1_500_000;
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Body[] Bodies =
        {
            new() { Radius = 2_000_000, Flora = true, Fauna = true }, // Vesper
            new() { Radius = OchreRadius, Summit = 240 }, // Ochre, where sandstone outgrows the strata
            new() { Radius = 2_600_000, Flora = true, Fauna = true }, // Lumen
            new() { Radius = 1_100_000, Host = 2 }, // Rime
            new() { Radius = 400_000, Summit = 700, Contact = 970, Parking = 45_000, Deep = 120_000, Ceiling = 10_000, // Cinder
                Air = false, Sea = false, Parent = 0, Host = 0 }
        };

        public static int World { get; set; }

        // Of the world underfoot. Anything that may refer to another world
        // must ask for that one by index.
        public static double Radius => Bodies[World].Radius;
        public static double RadiusOf(int world) => Bodies[world].Radius;
        // Bounds a message that does not say which world it comes from.
        public static double Widest
        {
            get
            {
                double widest = 0;
                foreach (var body in Bodies) widest = System.Math.Max(widest, body.Radius);
                return widest;
            }
        }
        public static bool HasAir(int world) => Bodies[world].Air;
        public static bool HasSea(int world) => Bodies[world].Sea;
        // Plants and animals belong to the world that made them. A world without its
        // own is bare: no field grows, no ground is painted green, nobody lives there.
        internal static bool HasHerds(int world) => Bodies[world].Fauna;
        internal static bool HasSeaLife(int world) => world==0;
        internal static bool HasKeepers(int world) => world==2;
        public static bool HasFauna(int world) => HasHerds(world) || HasKeepers(world);
        public static bool HasLife(int world) => Bodies[world].Flora || HasFauna(world);
        public static int Parent(int world) => Bodies[world].Parent;
        public static int Host(int world) => Bodies[world].Host;
        // The moon of a planet, or -1.
        public static int Moon(int world) => System.Array.FindIndex(Bodies, b => b.Host == world);
        internal static Body Shape(int world) => Bodies[world];

        public static float Summit => Highland(World) ? 5400 : Bodies[World].Summit;
        internal static float ContactHeight => Bodies[World].Contact;
        public static float LocalRange => ContactHeight + 220;
        // How much higher all of that begins than on the planets.
        internal static float Rise => ContactHeight - 420;
    }
}
