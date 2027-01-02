using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // On Vesper a plateau can stand kilometres above the sea. What lives there
    // and what a pilot must avoid follow from the ground nearby, not the datum.
    // The other worlds are low enough for the two to be the same.
    public static partial class OceanWorld
    {
        const int Coarse = 32;
        static (double east, double north, ulong key, float under, float near, float broad) below;

        public static bool Highland(int world) => ReliefMap.Covers(world);

        // A cached physical sample depends on both the world seed and the
        // terrain revision. The procedural site hashes keep using Seed alone.
        internal static ulong GroundKey(int world) => Seed(world) | (Highland(world) ? (ulong)ReliefMap.Revision << 32 : 0);

        // Height as soil, plants and animals feel it. Up to ten metres above
        // the valley floor it is the true height, so wet ground stays by the
        // water. Above, sixteen metres count as one: woods climb some 600 m.
        public static float AboveValley(int world, double east, double north, float height) =>
            !Highland(world) || height <= 10 ? height : AboveValley(world, east, north, height, out _, out _);

        internal static float AboveValley(int world, double east, double north, float height, out float flow, out float cut)
        {
            flow = cut = 0;
            if (!Highland(world)) return height;
            double u = east / Coarse, v = north / Coarse;
            long x = (long)Math.Floor(u), z = (long)Math.Floor(v);
            float s = (float)(u - x), t = (float)(v - z);
            static Vector3 Floor(long x, long z) => ReliefMap.ValleyFloor(x, z, Coarse);
            Vector3 ground = Vector3.Lerp(Vector3.Lerp(Floor(x, z), Floor(x + 1, z), s),
                Vector3.Lerp(Floor(x, z + 1), Floor(x + 1, z + 1), s), t);
            flow = ground.y;
            cut = ground.z;
            return height <= 10 ? height : Life(height - ground.x);
        }

        public static float Life(float rise) => rise <= 10 ? rise : 10 + (rise - 10) / 16;

        // Roots hold wet, forested soil on slopes that would be bare elsewhere.
        public static Vector3 Footing(int world, Vector3 normal) =>
            Highland(world) ? new Vector3(normal.x, normal.y + .4f * (1 - normal.y), normal.z) : normal;

        static void Below(double east, double north)
        {
            if (below.east == east && below.north == north && below.key == GroundKey(World)) return;
            float under = Mathf.Max(0, ReliefMap.Sample(east, north, 30).height), near = under, broad = under;
            // A ridge beside the ship matters before it lies underneath.
            for (int i = 0; i < 4; i++)
            {
                float side = Mathf.Max(0, ReliefMap.Sample(east + (i - 1) % 2 * 320, north + (i - 2) % 2 * 320, 120).height);
                near = Mathf.Max(near, side);
                broad += side;
            }
            below = (east, north, GroundKey(World), under, near, broad / 5);
        }

        // A square of bare ground on the contact lattice, from its lowest corner.
        internal static void Survey(int world, float[] heights, int side, double east, double north, float[] tide = null)
        {
            if (!Highland(world))
            {
                for (int j = 0; j < side; j++)
                for (int i = 0; i < side; i++) heights[j * side + i] = IntactHeight(world, east + i * Spacing, north + j * Spacing, 0);
                return;
            }
            using var points = new NativeArray<double2>(side * side, Allocator.TempJob);
            using var ground = new NativeArray<Relief.Terrain>(side * side, Allocator.TempJob);
            var place = points;
            for (int k = 0; k < place.Length; k++) place[k] = new double2(east + k % side * Spacing, north + k / side * Spacing);
            ReliefMap.Sample(points, ground, 0);
            for (int k = 0; k < heights.Length; k++) heights[k] = ground[k].height;
            if (tide == null || ReliefMap.SurfaceRevision != 4) return;
            // The job includes a one-vertex border for normals. SeaBed does not.
            for (int j = 1; j < side - 1; j++)
            for (int i = 1; i < side - 1; i++)
            {
                var point = ground[j * side + i];
                tide[(j - 1) * (side - 2) + i - 1] = point.standing;
                ReliefMap.RiverPoint((int)east + i * Spacing, (int)north + j * Spacing, point);
            }
        }

        // Ground under a ship, nought where the worlds are low.
        internal static float Ground(double east, double north)
        {
            if (!Highland(World)) return 0;
            Below(east, north);
            return below.under;
        }

        // Mean height of the ground around. Speed limits follow it, so that a
        // low pass over ridges does not pump the throttle.
        internal static float Broad(double east, double north)
        {
            if (!Highland(World)) return 0;
            Below(east, north);
            return below.broad;
        }

        // The highest ground within reach of the next seconds of flight.
        internal static float Shoulder(double east, double north)
        {
            if (!Highland(World)) return 0;
            Below(east, north);
            return below.near;
        }
    }

    public sealed partial class Expedition
    {
        // What decides whether scenery, wildlife and depots are worth waking.
        internal float OverGround => Altitude - OceanWorld.Shoulder(Latitude * OceanWorld.Radius, SurfaceAngle * OceanWorld.Radius);
    }
}
