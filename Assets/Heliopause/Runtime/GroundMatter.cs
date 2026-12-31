using UnityEngine;

namespace Heliopause
{
    internal sealed partial class LifeTown
    {
        // Placed beds can cross plot edges. A wild bed lies wholly inside
        // its plot, even when the survey has not reached it yet.
        internal static bool UnderBed(double east,double north)
        {
            foreach(var placed in Placed)
                if(placed.Grows(east,north) && !placed.Taken) return true;
            var town=At((int)System.Math.Floor(east/Block),(int)System.Math.Floor(north/(Turn/Rows)));
            return town!=null && town.Grows(east,north) && !town.Taken;
        }
    }

    // What a hull or a tool pushes against, in SI units. The pressure on skin
    // that moves into the ground is strength, which grows with depth, plus inertia
    // times the square of the speed at which it parts the soil. Strength, stiffness
    // and friction are field values for loose, wet material. Inertia is far below
    // the bulk density: soil at these pressures flows round a body. It was fitted
    // to a hard arrival at 90 m/s, which puts about half a ship into the ground.
    internal readonly struct GroundMatter
    {
        internal readonly float strength;  // Pa at the surface
        internal readonly float gradient;  // Pa per metre of depth
        internal readonly float inertia;   // kg/m³ of soil accelerated by the skin
        internal readonly float friction;  // Share of the pressure
        internal readonly float cling;     // Pa of shear on a sliding face
        internal readonly float drag;      // Pa per (m/s)² of shear on a sliding face
        internal readonly float suction;   // Pa that holds a face against leaving
        internal readonly float slip;      // m/s of sliding that halves the strength
        internal readonly float spoil;     // Share of the volume that is not compacted
        internal readonly float blow;      // Share of the speed the hull feels as a blow
        internal readonly float bulk;      // kg/m³ of the ground as it lies, all of it moved by a slow blade

        GroundMatter(float strength, float gradient, float inertia, float friction, float cling, float drag,
            float suction, float slip, float spoil, float blow, float bulk)
        {
            this.strength = strength;
            this.gradient = gradient;
            this.inertia = inertia;
            this.friction = friction;
            this.cling = cling;
            this.drag = drag;
            this.suction = suction;
            this.slip = slip;
            this.spoil = spoil;
            this.blow = blow;
            this.bulk = bulk;
        }

        internal static readonly GroundMatter
            Soil = new(.6e5f, 2.5e4f, 56, .08f, 4e3f, 1f, 2e4f, 15, .60f, .70f, 1500),
            Sand = new(.4e5f, 3.5e4f, 62, .12f, 2e3f, 1.2f, 1e4f, 15, .80f, .62f, 1600),
            Snow = new(.3e5f, 1.8e4f, 38, .06f, 2e3f, .7f, 1e4f, 15, .50f, .48f, 450),
            Rock = new(2.5e7f, 3e4f, 2000, .4f, 5e4f, 5, 0, 1000, 1, 1.1f, 2600);

        // Strengths span three decades, so mix their logarithms.
        internal static GroundMatter Mix(in GroundMatter a, in GroundMatter b, float t)
        {
            float Log(float x, float y) => Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(1, x)), Mathf.Log(Mathf.Max(1, y)), t));
            return new(Log(a.strength, b.strength), Mathf.Lerp(a.gradient, b.gradient, t), Log(a.inertia, b.inertia),
                Mathf.Lerp(a.friction, b.friction, t), Log(a.cling, b.cling), Mathf.Lerp(a.drag, b.drag, t),
                Mathf.Lerp(a.suction, b.suction, t), Log(a.slip, b.slip), Mathf.Lerp(a.spoil, b.spoil, t), Mathf.Lerp(a.blow, b.blow, t),
                Mathf.Lerp(a.bulk, b.bulk, t));
        }

        internal static float Bedrock(int world, double east, double north, float height, Vector3 normal)
        {
            var bed = OceanWorld.Substrate(world, east, north, height, normal);
            float rock = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.28f, .66f, bed.y - .35f * bed.x));
            // In a sand sea only the outcrops are rock, however high a dune stands.
            var (share, loose) = OceanWorld.SandAt(world, east, north);
            return rock * (1 - share) + share - loose;
        }

        internal static bool Sandy(int world, double east, double north) => OceanWorld.Biome(world) == 1 ||
            world == OceanWorld.World && OceanWorld.Province(east, north) is OceanWorld.Landform.Dunes or OceanWorld.Landform.SaltFlats;

        // Dry sand many metres deep, which no wall stands in. Strata.Soil has the depth.
        internal static bool Runs(int world, double east, double north) => OceanWorld.SandAt(world, east, north).loose > .5f;

        internal static GroundMatter Loose(int world, double east, double north) => world == 3 ? Snow : Sandy(world, east, north) ? Sand : Soil;
    }
}
