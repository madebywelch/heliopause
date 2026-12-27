using System;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // One change to the ground: a round-ended tool drawn along a straight line,
    // from where it entered to where it stopped. Crashes, digging, blasting and
    // building up are all strokes. The meaning is a volume, so a deeper voxel
    // layer can replay the same list. Today it is read as a height field.
    // Heights add up, so the order of arrival never changes the ground.
    //
    // Stored, sent and saved in whole centimetres, 26 bytes in the layout that
    // the shared ground log uses for its other records. Every machine therefore
    // computes the same shape from the same numbers.
    internal readonly struct GroundStroke
    {
        // Numbers 0 to 3 belong to the volumetric records of the same log.
        internal enum Op : byte
        {
            Scar=4,  // Bowl with a fixed rim, from contact too light to plough.
            Furrow,  // Open trench. Its spoil lies on both banks.
            Press,   // The tool is still in the ground. Soil has closed round it.
            Pit      // Open hole with slumped walls. Negative depth builds up.
        }

        internal readonly Op op;
        // The far end of the stroke, which is where the tool stopped.
        internal readonly double east, north;
        // Depth and half width at that end, in metres. Enter is the share of
        // the depth left at the near end, length metres back along the axis.
        internal readonly float depth, radius, length, enter;
        // Height of the displaced ground beside the tool and how far it runs out.
        internal readonly float swell, reach, seed;
        internal readonly Vector2 axis;
        // World time in seconds, for ground that settles or grows over.
        internal readonly uint time;

        internal const int Bytes = 26;
        const float Agreement = .03f; // Metres. Less than a boot sole.
        const float ScarReach = 1.6f; // 1.46 / (1 - .085) bounds the rough rim.

        internal float Extent => length + (op == Op.Scar ? ScarReach * radius : radius + reach);

        internal GroundStroke(Op op, int world, double east, double north, float depth, float radius,
            Vector2 axis, float length, float enter = 1, float swell = 0, float reach = 0, uint? time = null) :
            this(op, world, (int)Math.Round(east * 100), (int)Math.Round(ImpactField.Wrap(north) * 100), Centi(depth),
                Centi(-axis.x * length), Centi(swell), Centi(-axis.y * length), (ushort)Mathf.Clamp(Mathf.RoundToInt(radius * 100), 0, 65535),
                (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(enter)), time ?? (uint)BinarySystem.Time,
                (ushort)Mathf.Clamp(Mathf.RoundToInt(reach * 100), 0, 65535)) { }

        // Up to 327 m each way, far beyond the deepest dive the flight model allows.
        static short Centi(float metres) => (short)Mathf.Clamp(Mathf.RoundToInt(metres * 100), -32767, 32767);

        GroundStroke(Op op, int world, int east, int north, short depth, short backEast, short swell, short backNorth,
            ushort radius, byte enter, uint time, ushort reach)
        {
            this.op = op;
            this.east = east * .01;
            this.north = north * .01;
            this.depth = depth * .01f;
            this.radius = radius * .01f;
            this.swell = swell * .01f;
            this.reach = reach * .01f;
            this.enter = enter / 255f;
            this.time = time;
            var back = new Vector2(backEast, backNorth) * -.01f;
            length = back.magnitude;
            axis = length > 0 ? back / length : Vector2.right;
            seed = SiteSeed(world, (int)Math.Floor(this.east), (int)Math.Floor(this.north)) * (1f / 4294967296f);
        }

        internal bool Valid => op is >= Op.Scar and <= Op.Pit && depth != 0 && radius > 0 && swell >= 0 &&
            Math.Abs(east) <= Math.PI * Radius * .5 && Math.Abs(north) <= Math.PI * Radius + .01;

        internal void Write(BinaryWriter w)
        {
            w.Write((byte)op);
            w.Write((int)Math.Round(east * 100));
            w.Write((int)Math.Round(north * 100));
            w.Write(Centi(depth));
            w.Write(Centi(-axis.x * length));
            w.Write(Centi(swell));
            w.Write(Centi(-axis.y * length));
            w.Write((ushort)Mathf.RoundToInt(radius * 100));
            w.Write((byte)Mathf.RoundToInt(255 * enter));
            w.Write(time);
            w.Write((ushort)Mathf.RoundToInt(reach * 100));
        }

        internal static GroundStroke Read(BinaryReader r, int world) => new((Op)r.ReadByte(), world, r.ReadInt32(), r.ReadInt32(),
            r.ReadInt16(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16(), r.ReadUInt16(), r.ReadByte(), r.ReadUInt32(), r.ReadUInt16());

        // The hole a hull leaves takes the place of the stroke that held it.
        internal bool Replaces(in GroundStroke o) => op == Op.Pit && o.op == Op.Press && east == o.east && north == o.north;

        // Fields add, so a stroke can grow by one that lies on it. The sum has to
        // agree with the two on every node of the metre lattice that carries
        // feet and wheels, or the ground would jump under them.
        internal bool Absorbs(int world, in GroundStroke o, out GroundStroke sum)
        {
            sum = default;
            double dx = east - o.east, dz = ImpactField.Wrap(north - o.north);
            float near = .3f * Mathf.Min(radius, o.radius);
            if (op != o.op || op == Op.Press || dx * dx + dz * dz > near * near || length >= 1 && o.length >= 1 && Vector2.Dot(axis, o.axis) < .94f ||
                Mathf.Abs(length - o.length) > .25f * Mathf.Max(4, length) || Math.Abs(depth + o.depth) > 300) return false;
            var wide = Math.Abs(depth) >= Math.Abs(o.depth) ? this : o;
            sum = new GroundStroke(op, world, wide.east, wide.north, depth + o.depth, wide.radius, wide.axis, wide.length,
                wide.enter, swell + o.swell, wide.reach, Math.Max(time, o.time));
            if (!sum.Valid) return false;
            float reach = Mathf.Max(Extent, o.Extent) + near;
            for (double z = Math.Ceiling(north - reach); z <= north + reach; z++)
            for (double x = Math.Ceiling(east - reach); x <= east + reach; x++)
            {
                float two = 0, one = 0, ignored = 0;
                Sample(x, z, ref two, ref ignored);
                o.Sample(x, z, ref two, ref ignored);
                sum.Sample(x, z, ref one, ref ignored);
                if (Mathf.Abs(one - two) > Agreement) return false;
            }
            return true;
        }

        // The tool has left. Loose walls run down until they rest, so the hole
        // is wider and shallower than the hull that made it. Whatever was dug
        // here before is part of it.
        internal GroundStroke Vacate(int world, float dug = 0)
        {
            float sink = Mathf.Max(.2f, Mathf.Min(.62f * depth, .9f * radius + .22f * depth) - dug);
            return new GroundStroke(Op.Pit, world, east, north, sink, radius + sink, axis, length, .75f, swell * .8f, reach);
        }

        // Height that spreads a volume of spoil over the banks of this stroke.
        internal static float Heap(float volume, float radius, float length, float reach, bool press = false)
        {
            float area = 0;
            const int rings = 12;
            for (int i = 0; i < rings; i++)
            {
                float e = (i + .5f) / rings;
                area += Bank(e, press) * (2 * Mathf.PI * (radius + e * reach) + 2 * length) * reach / rings;
            }
            return volume / Mathf.Max(1, area);
        }

        // Soil that a hull still holds is folded up against the skin. Beside an
        // open cut it stands highest a little way off. Both thin outwards.
        static float Bank(float e, bool press) => (press ? 1.35f - .35f * Ramp(e * 4) : .72f + .28f * Ramp(e * 7)) * (1 - Ramp(e));

        internal bool Near(double x, double z, float margin)
        {
            float a = (float)(x - east), b = (float)ImpactField.Wrap(z - north);
            float back = Mathf.Clamp(-(a * axis.x + b * axis.y), 0, length);
            a += axis.x * back;
            b += axis.y * back;
            float range = Extent - length + margin;
            return a * a + b * b <= range * range;
        }

        // Accumulate only over the capsule's bounds. Each lattice node receives
        // each stroke once, in the same order as point sampling.
        internal bool Rasterize(double x, double z, float[] field)
        {
            const int Tile = IslandStream.Side;
            double a = east - x, b = ImpactField.Wrap(north - z);
            float r = Extent - length;
            int left = Math.Max(0, (int)Math.Floor(a - Math.Max(0, axis.x * length) - r));
            int right = Math.Min(Tile, (int)Math.Ceiling(a - Math.Min(0, axis.x * length) + r));
            int low = Math.Max(0, (int)Math.Floor(b - Math.Max(0, axis.y * length) - r));
            int high = Math.Min(Tile, (int)Math.Ceiling(b - Math.Min(0, axis.y * length) + r));
            if (left > right || low > high) return false;
            bool moved = false;
            float ignored = 0;
            for (int j = low; j <= high; j++)
            for (int i = left; i <= right; i++)
            {
                ref float height = ref field[j * (Tile + 1) + i];
                Sample(x + i, z + j, ref height, ref ignored);
                moved |= height != 0;
            }
            return moved;
        }

        // Excavation.hlsl mirrors both profiles for the distant ground.
        internal void Sample(double x, double z, ref float offset, ref float intensity)
        {
            float a = (float)(x - east), b = (float)ImpactField.Wrap(z - north);
            float back = Mathf.Clamp(-(a * axis.x + b * axis.y), 0, length);
            float t = back / Mathf.Max(length, .001f);
            var q = new Vector2(a + axis.x * back, b + axis.y * back);
            if (op == Op.Scar)
            {
                // The contact point is the deepest end. The approach extends
                // backwards and narrows as it rises to undisturbed ground.
                float cut = Ramp(t / .62f);
                q /= radius * (1 - .56f * cut);
                if (q.sqrMagnitude >= ScarReach * ScarReach) return;
                float r = q.magnitude * (1 + .085f * Mathf.Sin(4 * q.x + 6 * seed) * Mathf.Sin(5 * q.y - 4 * seed));
                float bowl = Mathf.Clamp01(1 - r * r);
                float rim = 1 - Ramp(Mathf.Abs(r - 1.04f) / .42f);
                float fade = 1 - .54f * cut - .23f * t;
                float lip = .28f * rim * (1 + .30f * Mathf.Clamp(Vector2.Dot(q, axis), -1, 1));
                offset += depth * fade * (lip - bowl * bowl);
                intensity = Mathf.Max(intensity, Mathf.Clamp01((bowl + .70f * rim) * Mathf.Sqrt(fade)));
                return;
            }
            float share = Mathf.Lerp(1, enter, t), span = radius * (.35f + .65f * Mathf.Sqrt(share));
            float d = q.magnitude;
            if (d >= span + reach) return;
            // The crust breaks into plates two metres across, with steep edges,
            // over slumps of a few metres. Both are fixed to the planet.
            float plate = Mathf.Sin(1.7f * a + 6.3f * seed + 1.2f * Mathf.Sin(.9f * b)) * Mathf.Sin(2.1f * b - 4.1f * seed + 1.1f * Mathf.Sin(1.1f * a));
            float rough = .75f * plate / (Mathf.Abs(plate) + .25f) + .4f * Mathf.Sin(.63f * a + .41f * b + 9 * seed);
            float edge = d / span * (1 + .07f * rough);
            float hole = op == Op.Press ? 0 : 1 - Ramp((edge - .35f) / .73f);
            float bank = Bank(Mathf.Max(0, d - span) / Mathf.Max(reach, .001f), op == Op.Press);
            if (op != Op.Press) bank *= Ramp((edge - .5f) * 2);
            float throwOut = d > .01f ? 1 + .3f * Vector2.Dot(q, axis) / d : 1;
            offset += share * (swell * bank * throwOut * (1 + .42f * rough) - depth * hole);
            intensity = Mathf.Max(intensity, Mathf.Clamp01(Mathf.Max(hole, 1.6f * bank) * Mathf.Min(1, 1.3f * Mathf.Sqrt(share))));
        }

        static float Ramp(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3 - 2 * t);
        }
    }
}
