using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Unity.Mathematics;

namespace Heliopause
{
    // The hull as the ground meets it: a half-metre grid of columns, each with an
    // underside and a crown, taken from the same boxes as the collision sweep.
    // Gradients between columns give the skin its slope, so a pointed bow parts
    // the soil and a flat belly does not. The vector areas close exactly.
    internal sealed class HullForm
    {
        internal const float Cell = .5f;
        const int Layers = 6;

        internal readonly struct Skin
        {
            internal readonly Vector3 point, normal;
            internal readonly float area;
            internal Skin(Vector3 point, Vector3 vector)
            {
                this.point = point;
                area = vector.magnitude;
                normal = vector / area;
            }
        }

        readonly struct Column
        {
            internal readonly float x, z, low, high;
            internal Column(float x, float z, float low, float high) { this.x = x; this.z = z; this.low = low; this.high = high; }
        }

        internal readonly Skin[] skin;
        readonly Column[] columns;
        internal readonly float volume, reach;

        static HullForm surveyor;
        static readonly Dictionary<ShipType,HullForm> forms = new();
        // Aboard another pilot's ship its hull counts, which can be of another class.
        static ShipType visited;
        internal static void Board(ShipType captain) => visited = captain;
        internal static HullForm Current => Of(visited ?? Fleet.Active);
        internal static HullForm Of(ShipType ship)
        {
            if (!Kestrel.Active) return surveyor ??= new(HullSweep.Hull, HullSweep.Fairings);
            if (!forms.TryGetValue(ship, out var form)) forms[ship] = form = new(ship.Form.Hull, ship.Form.Fairings);
            return form;
        }
        readonly Bounds[] cabin;

        HullForm(ReadOnlySpan<Bounds> body, ReadOnlySpan<Bounds> wings)
        {
            cabin = body.ToArray();
            var span = new Dictionary<(int,int), Vector2>();
            void Raster(ReadOnlySpan<Bounds> boxes)
            {
                foreach (var b in boxes)
                for (int i = Mathf.CeilToInt(b.min.x / Cell - .5f); (i + .5f) * Cell <= b.max.x; i++)
                for (int k = Mathf.CeilToInt(b.min.z / Cell - .5f); (k + .5f) * Cell <= b.max.z; k++)
                    span[(i,k)] = span.TryGetValue((i,k), out var s)
                        ? new(Mathf.Min(s.x, b.min.y), Mathf.Max(s.y, b.max.y)) : new(b.min.y, b.max.y);
            }
            Raster(body);
            Raster(wings);
            var faces = new List<Skin>(span.Count * 3);
            var cells = new List<Column>(span.Count);
            foreach (var pair in span)
            {
                var (i, k) = pair.Key;
                float low = pair.Value.x, high = pair.Value.y, x = (i + .5f) * Cell, z = (k + .5f) * Cell;
                cells.Add(new Column(x, z, low, high));
                volume += (high - low) * Cell * Cell;
                var under = new Vector3(0, -Cell * Cell, 0);
                var over = new Vector3(0, Cell * Cell, 0);
                for (int side = 0; side < 4; side++)
                {
                    int sign = side < 2 ? 1 : -1, dx = side % 2 == 0 ? sign : 0, dz = side % 2 == 0 ? 0 : sign;
                    var outward = new Vector3(dx, 0, dz);
                    if (span.TryGetValue((i + dx, k + dz), out var next))
                    {
                        under += outward * ((next.x - low) * .5f * Cell);
                        over -= outward * ((next.y - high) * .5f * Cell);
                    }
                    else faces.Add(new Skin(new Vector3(x, .5f * (low + high), z) + outward * (.5f * Cell),
                        outward * ((high - low) * Cell)));
                }
                faces.Add(new Skin(new Vector3(x, low, z), under));
                faces.Add(new Skin(new Vector3(x, high, z), over));
            }
            skin = faces.ToArray();
            columns = cells.ToArray();
            foreach (var s in skin) reach = Mathf.Max(reach, s.point.magnitude);
        }

        // Lowest and highest point of the hull over each half metre. The ground
        // shader keeps the soil out of another pilot's wreck with it.
        const int Wide = 32, Long = 80;
        Texture2D outline;
        static readonly int Near = Shader.PropertyToID("_WreckNear"), Nearby = Shader.PropertyToID("_WreckNearby"), Outline = Shader.PropertyToID("_WreckOutline");
        internal static void HideNeighbour() => Shader.SetGlobalFloat(Nearby, 0);
        internal void ShowNeighbour(Vector3 position, Quaternion rotation)
        {
            if (!outline)
            {
                outline = new Texture2D(Wide, Long, GraphicsFormat.R16G16_SFloat, TextureCreationFlags.None)
                    { name = "Outline of a wreck", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                var span = new half2[Wide * Long];
                Array.Fill(span, new half2(new float2(100, -100)));
                foreach (var c in columns)
                {
                    int i = Mathf.FloorToInt(c.x / Cell) + Wide / 2, k = Mathf.FloorToInt(c.z / Cell) + Long / 2;
                    if (i >= 0 && k >= 0 && i < Wide && k < Long) span[k * Wide + i] = new half2(new float2(c.low, c.high));
                }
                outline.SetPixelData(span, 0);
                outline.Apply(false, true);
            }
            Shader.SetGlobalTexture(Outline, outline);
            Shader.SetGlobalMatrix(Near, Matrix4x4.TRS(position, rotation, Vector3.one).inverse);
            Shader.SetGlobalFloat(Nearby, this == Current ? 2 : 1);
        }

        // Strictly inside the pressure hull, by at least the margin.
        internal bool Inside(Vector3 p, float margin)
        {
            foreach (var b in cabin)
                if (p.x > b.min.x + margin && p.x < b.max.x - margin && p.z > b.min.z + margin && p.z < b.max.z - margin &&
                    p.y > b.min.y + margin && p.y < b.max.y - margin) return true;
            return false;
        }

        internal struct Rest
        {
            internal float share;     // Part of the hull's volume below the old surface.
            internal float depth;     // Lowest point below the old surface.
            internal float volume;
            internal Vector2 centre, axis; // Outline where the hull crosses the surface.
            internal float half, width;
            internal Vector2 crown;   // The part of the hull that stands highest,
            internal float peak;      // and how far above the old surface.
        }

        // Level gives the old surface height below a horizontal offset, in metres
        // above the hull datum.
        internal Rest Settle(Quaternion pose, Func<float, float, float> level)
        {
            var rest = new Rest();
            var ring = new List<Vector2>(256);
            var sum = Vector2.zero;
            rest.peak = float.NegativeInfinity;
            foreach (var c in columns)
            {
                float step = (c.high - c.low) / Layers, part = step * Cell * Cell;
                float before = 0;
                for (int i = 0; i <= Layers; i++)
                {
                    var p = pose * new Vector3(c.x, c.low + step * i, c.z);
                    float gap = p.y - level(p.x, p.z);
                    rest.depth = Mathf.Max(rest.depth, -gap);
                    if (gap > rest.peak) { rest.peak = gap; rest.crown = new Vector2(p.x, p.z); }
                    if (i > 0) rest.volume += part * Mathf.Clamp01(.5f - .5f * (gap + before) / Mathf.Max(.01f, Mathf.Abs(gap - before)));
                    if (i > 0 && gap <= 0 != before <= 0 || Mathf.Abs(gap) < .5f * Cell)
                    {
                        ring.Add(new Vector2(p.x, p.z));
                        sum += ring[^1];
                    }
                    before = gap;
                }
            }
            rest.share = rest.volume / volume;
            rest.centre = ring.Count > 0 ? sum / ring.Count : rest.crown;
            float xx = 0, xz = 0, zz = 0;
            foreach (var p in ring)
            {
                var d = p - rest.centre;
                xx += d.x * d.x;
                xz += d.x * d.y;
                zz += d.y * d.y;
            }
            float angle = .5f * Mathf.Atan2(2 * xz, xx - zz);
            rest.axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            foreach (var p in ring)
            {
                var d = p - rest.centre;
                rest.half = Mathf.Max(rest.half, Mathf.Abs(Vector2.Dot(d, rest.axis)));
                rest.width = Mathf.Max(rest.width, Mathf.Abs(d.y * rest.axis.x - d.x * rest.axis.y));
            }
            // Nothing shows of a hull that has gone right under.
            rest.width = Mathf.Max(ring.Count > 0 ? 1.2f : 4, rest.width);
            rest.half = Mathf.Max(rest.width, rest.half);
            return rest;
        }
    }
}
