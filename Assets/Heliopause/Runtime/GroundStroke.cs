using System;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // One change to the ground: a round-ended tool drawn along a straight line,
    // from where it entered to where it stopped. Crashes, digging, blasting and
    // building up are all strokes. It is read as a height field, and the volume
    // of GroundField starts from that. Heights add up, so among themselves these
    // strokes give one ground in any order. GroundLog orders them with the rest.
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
            // The tool is still in the ground and soil has closed round it. While
            // it is pulled out, enter is the share of the heap that still stands
            // against it, and depth is that of the pit which opens beneath.
            Press,
            Pit,     // Open hole with slumped walls. Negative depth builds up.
            Fracture // Through ice only. Kept out of the height field.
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
        internal readonly int world;

        internal const int Bytes = 26;
        const float Agreement = .03f; // Metres. Less than a boot sole.
        const float ScarReach = 1.6f; // 1.46 / (1 - .085) bounds the rough rim.
        // Shape of the pit that a hull leaves: depth at the near end, and what
        // stays on the banks when the rest has run back into the hole.
        const float Shallow = 191 / 255f, Kept = .8f;
        // The same since hulls are torn out along the way they came: a ramp down to the
        // deep end with steeper walls and a ragged rim. Older saves keep the round one.
        const float Torn = 190 / 255f, Ramped = .20f, Widen = .5f;

        internal float Extent => length + (op == Op.Scar ? ScarReach * radius : radius + reach + (Opening ? depth : 0));
        internal bool Opening => op == Op.Press && enter < 1;
        // Nobody digs with this taper, so such a pit is known to come from a hull.
        internal bool Left => op == Op.Pit && (enter == Shallow || enter == Torn);
        bool Ragged => op == Op.Press || op == Op.Pit && enter == Torn;
        // Half width and banks as the tool itself made them.
        internal float Girth => Left ? radius - (Ragged ? Widen : 1) * depth : radius;
        internal float Thrown => Left ? swell / Kept : swell;
        // Share of the depth at the near end. A pit no longer than it is wide has
        // none of it, or its floor would break off in a step.
        internal float Taper => op != Op.Press && !Left ? enter : 1 - (1 - (Ragged ? Ramped : Shallow)) * Mathf.Min(1, .5f * length / Girth);

        internal GroundStroke(Op op, int world, double east, double north, float depth, float radius,
            Vector2 axis, float length, float enter = 1, float swell = 0, float reach = 0, uint? time = null) :
            this(op, world, (int)Math.Round(east * 100), (int)Math.Round(ImpactField.Wrap(world, north) * 100), Centi(depth),
                Centi(-axis.x * length), Centi(swell), Centi(-axis.y * length), (ushort)Mathf.Clamp(Mathf.RoundToInt(radius * 100), 0, 65535),
                (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(enter)), time ?? (uint)BinarySystem.Time,
                (ushort)Mathf.Clamp(Mathf.RoundToInt(reach * 100), 0, 65535)) { }

        // Up to 327 m each way, far beyond the deepest dive the flight model allows.
        static short Centi(float metres) => (short)Mathf.Clamp(Mathf.RoundToInt(metres * 100), -32767, 32767);

        GroundStroke(Op op, int world, int east, int north, short depth, short backEast, short swell, short backNorth,
            ushort radius, byte enter, uint time, ushort reach)
        {
            this.op = op;
            this.world = world;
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
            (uint)world < WorldCount &&
            Math.Abs(east) <= Math.PI * RadiusOf(world) * .5 && Math.Abs(north) <= Math.PI * RadiusOf(world) + .01;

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

        // The hole a hull leaves takes the place of the stroke that held it, and so
        // does every state on the way there.
        internal bool Replaces(in GroundStroke o) => op is Op.Pit or Op.Press && o.op == Op.Press && east == o.east && north == o.north;

        // Fields add, so a stroke can grow by one that lies on it. The sum has to
        // agree with the two on every node of the metre lattice that carries
        // feet and wheels, or the ground would jump under them.
        internal bool Absorbs(int world, in GroundStroke o, out GroundStroke sum)
        {
            sum = default;
            double dx = east - o.east, dz = ImpactField.Wrap(world, north - o.north);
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

        // The same hull, or the place where it was, without a trace on the land.
        internal GroundStroke Quiet(int world) => op == Op.Press ?
            new(op, world, east, north, depth, radius, axis, length, 1, time: time) : new(op, world, east, north, .01f, 1, axis, 0, time: time);

        // The tool lets go. The walls run down into the hole that it leaves until
        // they rest, and what lay round it goes with them. Earth is only moved: the
        // pit is as deep as it takes to hold what the tool held, in cubic metres.
        internal GroundStroke Loosen(int world, float held)
        {
            float before = Net(radius, 0, swell, true), low = .05f, high = 60;
            for (int i = 0; i < 18; i++)
            {
                float middle = .5f * (low + high);
                if (Net(radius + Widen * middle, middle, Kept * swell, false) > before - held) low = middle;
                else high = middle;
            }
            // It never gets deeper than the hull was.
            return new GroundStroke(op, world, east, north, Mathf.Min(high, depth), radius, axis, length, 1, swell, reach, time);
        }

        // Cubic metres that run back into the hole on the way from the heap to the pit.
        internal float Loose => Net(radius, 0, swell, true) - Net(radius + Widen * depth, depth, Kept * swell, false);

        // On the way out, with this share of the heap still standing.
        internal GroundStroke Slump(int world, float share) =>
            new(op, world, east, north, depth, radius, axis, length, Mathf.Min(share, 254 / 255f), swell, reach, time);

        internal GroundStroke Vacate(int world) =>
            new(Op.Pit, world, east, north, depth, radius + Widen * depth, axis, length, Torn, Kept * swell, reach);

        // Volume above the old surface less the hole below it.
        float Net(float radius, float depth, float swell, bool press)
        {
            const int slices = 6;
            float near = press ? 1 : Taper;
            float all = Across(radius, depth, swell, 1, press, true) + Across(radius, depth, swell, near, press, true);
            for (int i = 0; i < slices && length > 0; i++)
                all += Across(radius, depth, swell, Mathf.Lerp(1, near, (i + .5f) / slices), press, false) * length / slices;
            return all;
        }

        // The section across the stroke, or half a turn of it about one end.
        float Across(float radius, float depth, float swell, float share, bool press, bool round)
        {
            const int rings = 28;
            float span = Span(radius, share), sum = 0, step = (span + reach) / rings;
            for (int i = 0; i < rings; i++)
            {
                float d = (i + .5f) * step;
                sum += share * (swell * Banked(d / span, d - span, press) - depth * Hole(d / span, press)) * (round ? Mathf.PI * d : 2) * step;
            }
            return sum;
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
            float a = (float)(x - east), b = (float)ImpactField.Wrap(world, z - north);
            float back = Mathf.Clamp(-(a * axis.x + b * axis.y), 0, length);
            a += axis.x * back;
            b += axis.y * back;
            float range = Extent - length + margin;
            return a * a + b * b <= range * range;
        }

        // Whether a hull that lay here took along what stood at this place. The hole
        // that it leaves reaches at least as far, so nothing stands up again.
        internal bool Crushes(double x, double z)
        {
            if (op is not (Op.Press or Op.Pit)) return false;
            float a = (float)(x - east), b = (float)ImpactField.Wrap(world, z - north), back = Mathf.Clamp(-(a * axis.x + b * axis.y), 0, length);
            return new Vector2(a + axis.x * back, b + axis.y * back).magnitude < radius + .67f * reach;
        }

        // Accumulate only over the capsule's bounds. Each lattice node receives
        // each stroke once, in the same order as point sampling.
        internal bool Rasterize(double x, double z, float[] field)
        {
            const int Tile = IslandStream.Side;
            double a = east - x, b = ImpactField.Wrap(world, north - z);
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
            float a = (float)(x - east), b = (float)ImpactField.Wrap(world, z - north);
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
            float d = q.magnitude;
            if (d >= Extent - length) return;
            float along = d > .01f ? Vector2.Dot(q, axis) / d : 0;
            // The crust breaks into plates two metres across, with steep edges,
            // over slumps of a few metres. Both are fixed to the planet.
            float plate = Mathf.Sin(1.7f * a + 6.3f * seed + 1.2f * Mathf.Sin(.9f * b)) * Mathf.Sin(2.1f * b - 4.1f * seed + 1.1f * Mathf.Sin(1.1f * a));
            float rough = .75f * plate / (Mathf.Abs(plate) + .25f) + .4f * Mathf.Sin(.63f * a + .41f * b + 9 * seed);
            if (op != Op.Press) { Add(d, along, rough, radius, depth, swell, Mathf.Lerp(1, Taper, t), 1, false, ref offset, ref intensity); return; }
            float turned = 0;
            Add(d, along, rough, radius, 0, swell, 1, enter, true, ref offset, ref turned);
            if (Opening) Add(d, along, rough, radius + Widen * depth, depth, Kept * swell, Mathf.Lerp(1, Taper, t), 1 - enter, false, ref offset, ref turned);
            intensity = Mathf.Max(intensity, turned);
        }

        void Add(float d, float along, float rough, float radius, float depth, float swell, float share, float weight, bool press, ref float offset, ref float intensity)
        {
            float span = Span(radius, share);
            if (d >= span + reach) return;
            bool torn = Ragged && !press;
            float edge = d / span * (1 + (torn ? .13f : .07f) * rough), hole = Hole(edge, press), bank = Banked(edge, d - span, press);
            offset += weight * share * (swell * bank * (1 + .3f * along) * (1 + (torn ? .7f : .42f) * rough) - depth * hole);
            float turned = Mathf.Clamp01(Mathf.Max(hole, 1.6f * bank) * Mathf.Min(1, 1.3f * Mathf.Sqrt(share)));
            intensity = op == Op.Press ? intensity + weight * turned : Mathf.Max(intensity, turned);
        }

        static float Span(float radius, float share) => radius * (.35f + .65f * Mathf.Sqrt(share));
        float Banked(float edge, float beyond, bool press) =>
            Bank(Mathf.Max(0, beyond) / Mathf.Max(reach, .001f), press) * (press ? 1 : Ramp((edge - .5f) * 2));
        static float Hole(float edge, bool press) => press ? 0 : 1 - Ramp((edge - .35f) / .73f);

        static float Ramp(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3 - 2 * t);
        }
    }
}
