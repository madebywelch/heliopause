using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // The great rocks around an observer: which squares are laid out, which of three
    // shapes each rock shows, and which of them are solid. A rock hands over to a
    // plainer shape pixel by pixel and sinks into the ground at the end of its range.
    sealed class CragField : IDisposable
    {
        const int Span = 7, Width = 2 * Span + 1, Batch = 128, Solids = 128;
        static readonly int Look = Shader.PropertyToID("_CragLook"), Foot = Shader.PropertyToID("_CragFoot"), Rain = Shader.PropertyToID("_CragRain");

        sealed class Square
        {
            internal int x = int.MinValue, z, epoch;
            internal uint seed;
            internal Task<List<Crag>> work;
            internal List<Crag> crags;
            // Every rock lies within this reach of the middle, overhang included.
            internal float reach;
            internal double East => (x + .5) * CragRule.Side;
            internal double North => (z + .5) * CragRule.Side;

            internal void Bound()
            {
                double most = 0;
                foreach (var crag in crags)
                {
                    double dx = crag.east - East, dz = crag.north - North;
                    most = Math.Max(most, Math.Sqrt(dx * dx + dz * dz) + crag.Reach);
                }
                // A hand's width for rounding, so the edge is never cut short.
                reach = (float)most + .1f;
            }

            // The slot waits for its last job and unpublishes crags before reuse.
            readonly List<Crag> buffer = new();
            internal readonly Func<List<Crag>> lay;
            internal Square() => lay = Lay;

            List<Crag> Lay()
            {
                buffer.Clear();
                CragRule.Lay(x, z, buffer);
                return buffer;
            }
        }

        // What one draw takes: all rocks of a form that show the same shape.
        sealed class Heap
        {
            internal readonly Matrix4x4[] poses = new Matrix4x4[Batch];
            internal readonly Vector4[] look = new Vector4[Batch], foot = new Vector4[Batch];
            internal readonly MaterialPropertyBlock block = new();
            internal int count;
        }

        readonly Square[] squares = new Square[Width * Width];
        readonly Heap[] heaps = new Heap[CragShapes.Count * CragShapes.Levels];
        readonly Transform root;
        readonly Material basalt;
        Material rock;
        internal readonly FloraCoins Coins = new();
        readonly List<(Crag crag, MeshCollider body)> solid = new();
        readonly Stack<MeshCollider> spare = new();
        readonly List<(float distance, Crag crag)> asked = new();
        CragShapes shapes;
        double east, north;
        bool grown, ready;
        int standFrame = -1, activated;

        // Tests price the rocks by leaving them out.
        internal bool Shown = true;
        internal readonly int[] Drawn = new int[CragShapes.Levels];
        internal int Triangles { get; private set; }
        // Rocks of the last pass: left out with their whole square, and looked at one by one.
        internal int Skipped { get; private set; }
        internal int Weighed { get; private set; }

        internal CragField(Transform ground, Material basalt)
        {
            root = ground;
            this.basalt = basalt;
            for (int i = 0; i < squares.Length; i++) squares[i] = new Square();
        }

        void LoadMaterial()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var shader = Resources.Load<Shader>("Crag");
            if (!shader || !shader.isSupported) { Debug.LogError("Crag is missing or unsupported. The great rocks cannot be seen."); return; }
            rock = new Material(shader) { enableInstancing = true };
            rock.CopyMatchingPropertiesFromMaterial(basalt);
            rock.enableInstancing = true;
        }

        // No rock may show beyond the squares around the observer, or a high one
        // jumps up whole when its square is laid.
        static float Far(float high) => Mathf.Min(60 + 85 * high, Span * CragRule.Side);
        // It goes under while it is a few pixels high.
        internal static float Sunk(float high, float metres) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.86f * Far(high), Far(high), metres));

        static int Slot(int x, int z) => ((z % Width + Width) % Width) * Width + (x % Width + Width) % Width;

        internal void Update(double east, double north, Vector3 observer, Vector3 velocity)
        {
            grown = CragRule.Grow(World);
            (this.east, this.north) = (east, north);
            if (!grown) { Clear(); return; }
            if (shapes == null)
            {
                shapes = new CragShapes();
                LoadMaterial();
            }
            int x = (int)Math.Floor((east + observer.x) / CragRule.Side), z = (int)Math.Floor((north + observer.z) / CragRule.Side);
            // Whoever stands here needs what is around him before anything grows there.
            for (int ring = 0; ring <= Span; ring++)
            for (int j = -ring; j <= ring; j++)
            for (int i = -ring; i <= ring; i += Math.Abs(j) == ring ? 1 : Math.Max(1, 2 * ring))
            {
                var square = squares[Slot(x + i, z + j)];
                bool stale = square.x != x + i || square.z != z + j || square.seed != Seed(World) || square.epoch != LandingSite.ReservationEpoch;
                if (stale)
                {
                    if (square.work is { IsCompleted: false } && ring > 1) continue;
                    square.work?.Wait();
                    (square.x, square.z, square.seed, square.epoch, square.crags) = (x + i, z + j, Seed(World), LandingSite.ReservationEpoch, null);
                    square.work = Task.Run(square.lay);
                }
                if (square.crags != null || square.work == null || !square.work.IsCompleted && ring > 1) continue;
                square.crags = square.work.GetAwaiter().GetResult();
                square.work = null;
                // Berths, homes and the mouth of a cave stay open.
                square.crags.RemoveAll(crag => LandingSite.Clear(World, crag.east, crag.north, crag.Reach) ||
                    Homes.KeepClear(World, crag.east, crag.north, crag.Reach) ||
                    LavaTubes.Around(World, crag.east, crag.north, crag.Reach + 6).active);
                square.Bound();
            }
            Stand(observer, velocity);
        }

        // Solid are the rocks near the ship, near the eye and on the way ahead.
        void Stand(Vector3 observer, Vector3 velocity)
        {
            // Baking can finish between Update and Draw. Show the first rocks only
            // once this pass has given the nearby ones their contact meshes.
            ready = shapes.Ready(false);
            if (!ready) return;
            const int perFrame = 4;
            const float immediate = 30, near = 35;
            if (standFrame != Time.frameCount) (standFrame, activated) = (Time.frameCount, 0);
            var ahead = Vector3.ClampMagnitude(new Vector3(velocity.x, 0, velocity.z), 400);
            float Gap(double e, double n, float reach, out float distance)
            {
                var p = new Vector3((float)(e - east), 0, (float)(n - north));
                float t = ahead.sqrMagnitude > 0 ? Mathf.Clamp01(Vector3.Dot(p, ahead) / ahead.sqrMagnitude) : 0;
                var eye = new Vector3(p.x - observer.x, 0, p.z - observer.z);
                // The projected track requests rocks, but only Swift and the pilot
                // decide which ones cannot wait.
                distance = Mathf.Sqrt(Mathf.Min(p.sqrMagnitude, eye.sqrMagnitude)) - reach;
                return Mathf.Min((p - t * ahead).magnitude - reach, distance);
            }
            void Retire(int k)
            {
                var body = solid[k].body;
                body.gameObject.SetActive(false);
                spare.Push(body);
                solid.RemoveAt(k);
            }
            for (int k = solid.Count - 1; k >= 0; k--)
            {
                var (crag, body) = solid[k];
                if (Gap(crag.east, crag.north, crag.Reach, out _) < near + 12 && Standing(in crag)) Pose(in crag, body);
                else Retire(k);
            }
            Skipped = Weighed = 0;
            foreach (var square in squares)
            {
                if (square.crags == null) continue;
                // No rock can be nearer than the edge of the circle around them all.
                if (Gap(square.East, square.North, square.reach, out _) >= near) { Skipped += square.crags.Count; continue; }
                Weighed += square.crags.Count;
                foreach (var crag in square.crags)
                    if (Gap(crag.east, crag.north, crag.Reach, out float distance) < near && !HasBody(in crag)) asked.Add((distance, crag));
            }
            asked.Sort((a, b) => a.distance.CompareTo(b.distance));
            foreach (var (distance, crag) in asked)
            {
                if (distance > immediate && (activated >= perFrame || solid.Count >= Solids)) break;
                // A full pool of lookahead rocks must never block contact. If all
                // are within reach, allow the pool to grow for those rocks alone.
                if (solid.Count >= Solids)
                {
                    int farthest = -1;
                    float limit = immediate;
                    for (int k = 0; k < solid.Count; k++)
                    {
                        var held = solid[k].crag;
                        Gap(held.east, held.north, held.Reach, out float away);
                        if (away > limit) (farthest, limit) = (k, away);
                    }
                    if (farthest >= 0) Retire(farthest);
                }
                activated++;
                if (!spare.TryPop(out var body))
                {
                    // Boots, hulls, tools and scanners know bedrock by this name.
                    var stone = new GameObject("Fractured basalt") { layer = Sightlines.Landscape };
                    stone.SetActive(false);
                    stone.transform.SetParent(root, false);
                    body = stone.AddComponent<MeshCollider>();
                }
                body.sharedMesh = shapes.Collider(crag.form);
                Pose(in crag, body);
                body.gameObject.SetActive(true);
                solid.Add((crag, body));
            }
            asked.Clear();
        }

        bool HasBody(in Crag crag)
        {
            foreach (var (other, _) in solid)
                if (other.east == crag.east && other.north == crag.north) return true;
            return false;
        }

        // Its square can have been laid anew without it.
        bool Standing(in Crag crag)
        {
            int x = (int)Math.Floor(crag.east / CragRule.Side), z = (int)Math.Floor(crag.north / CragRule.Side);
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                var square = squares[Slot(x + i, z + j)];
                if (square.crags == null) continue;
                foreach (var other in square.crags) if (other.east == crag.east && other.north == crag.north) return true;
            }
            return false;
        }

        void Pose(in Crag crag, MeshCollider body)
        {
            body.transform.SetLocalPositionAndRotation(new Vector3((float)(crag.east - east), crag.height, (float)(crag.north - north)), crag.turn);
            body.transform.localScale = Vector3.one * crag.size;
        }

        internal bool Overlaps(double e, double n, float radius)
        {
            if (!grown) return false;
            int x = (int)Math.Floor(e / CragRule.Side), z = (int)Math.Floor(n / CragRule.Side);
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                var square = squares[Slot(x + i, z + j)];
                if (square.x != x + i || square.z != z + j || square.crags == null) continue;
                foreach (var crag in square.crags)
                {
                    double dx = e - crag.east, dz = n - crag.north, r = crag.Reach + radius;
                    if (dx * dx + dz * dz < r * r) return true;
                }
            }
            return false;
        }

        internal int Survey(double e, double n, float reach, Vector3[] found, int count)
        {
            if (!grown) return count;
            foreach (var square in squares)
            {
                if (square.crags == null) continue;
                foreach (var crag in square.crags)
                {
                    double dx = crag.east - e, dz = crag.north - n;
                    if (dx * dx + dz * dz > reach * reach) continue;
                    if (count == found.Length) return count;
                    found[count++] = new Vector3((float)dx, (float)dz, crag.Reach);
                }
            }
            return count;
        }

        internal bool Owns(Collider body)
        {
            foreach (var (_, stone) in solid) if (stone == body) return true;
            return false;
        }

        internal void Part(Collider body, bool open)
        {
            foreach (var (_, stone) in solid) if (stone.enabled) Physics.IgnoreCollision(body, stone, open);
        }

        // Every rock and its height, for a look at what the rule made of a place.
        internal IEnumerable<Crag> All()
        {
            foreach (var square in squares) if (square.crags != null) foreach (var crag in square.crags) yield return crag;
        }

        internal bool Settled
        {
            get
            {
                if (!grown || !ready) return false;
                foreach (var square in squares) if (square.crags == null) return false;
                return true;
            }
        }

        internal void Draw(Camera camera)
        {
            Array.Clear(Drawn, 0, Drawn.Length);
            Triangles = 0;
            if (!grown || !Shown || !rock || !ready) return;
            var eye = root.InverseTransformPoint(camera.transform.position);
            var view = new FloraField.PlantView(Quaternion.Inverse(root.rotation) * camera.transform.rotation, camera.fieldOfView, camera.aspect);
            var wind = Trade(World).normalized;
            rock.SetVector(Rain, new Vector4(-wind.x, 0, -wind.y, 0));
            const float casting = 120;
            foreach (var square in squares)
            {
                if (square.crags == null) continue;
                foreach (var crag in square.crags)
                {
                    var at = new Vector3((float)(crag.east - east), crag.height, (float)(crag.north - north));
                    var delta = at - eye;
                    float high = crag.High, far = Far(high), away = delta.sqrMagnitude;
                    if (away > far * far) continue;
                    // With a low sun the shade of a rock behind the eye falls into the view.
                    if (away > 70 * 70 && !view.Visible(delta + Vector3.up * (.5f * high), away, high + crag.Reach, casting * casting)) continue;
                    float metres = Mathf.Sqrt(away), near = (12 + 4.5f * high) * FloraField.Shape, mid = (30 + 16 * high) * FloraField.Shape;
                    float sink = Sunk(high, metres) * high;
                    var pose = Matrix4x4.TRS(at + Vector3.down * sink, crag.turn, Vector3.one * crag.size);
                    if (metres < FloraCoins.Range && crag.form >= CragShapes.FirstLedge)
                        Coins.Draw(crag, shapes[crag.form, 0], root.localToWorldMatrix * pose);
                    var foot = new Vector4(crag.grade.x, crag.grade.y, crag.ground, crag.size);
                    float limit = metres < 1.1f * near ? near : mid;
                    int level = metres < 1.1f * near ? 0 : 1;
                    float mix = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.88f * limit, 1.1f * limit, metres));
                    if (mix < 1) Add(crag, level, level == 1 ? mix - 1 : 1 - mix, pose, foot);
                    if (mix > 0) Add(crag, level + 1, level == 0 ? -mix : mix, pose, foot);
                }
            }
            for (int k = 0; k < heaps.Length; k++) Flush(k);
        }

        // The middle shape owns the upper part of the pattern in which two of them
        // share the pixels, its neighbours the lower.
        void Add(in Crag crag, int level, float share, in Matrix4x4 pose, Vector4 foot)
        {
            int k = crag.form * CragShapes.Levels + level;
            var heap = heaps[k] ??= new Heap();
            heap.poses[heap.count] = root.localToWorldMatrix * pose;
            heap.look[heap.count] = new Vector4(share, crag.tone, crag.wet, crag.form);
            heap.foot[heap.count] = foot;
            if (++heap.count == Batch) Flush(k);
        }

        void Flush(int k)
        {
            var heap = heaps[k];
            if (heap == null || heap.count == 0) return;
            int form = k / CragShapes.Levels, level = k % CragShapes.Levels;
            heap.block.SetVectorArray(Look, heap.look);
            heap.block.SetVectorArray(Foot, heap.foot);
            Graphics.RenderMeshInstanced(new RenderParams(rock)
            {
                matProps = heap.block, layer = Sightlines.Landscape, receiveShadows = true,
                worldBounds = new Bounds(root.position, Vector3.one * 4000),
                shadowCastingMode = level < 2 ? ShadowCastingMode.On : ShadowCastingMode.Off
            }, shapes[form, level], 0, heap.poses, heap.count);
            Drawn[level] += heap.count;
            Triangles += heap.count * shapes.Triangles(form, level);
            heap.count = 0;
        }

        void Clear()
        {
            foreach (var (_, body) in solid) { body.gameObject.SetActive(false); spare.Push(body); }
            solid.Clear();
            foreach (var square in squares) if (square.work == null) (square.x, square.crags) = (int.MinValue, null);
        }

        // Its threads read the map of this land, so they end before that goes.
        public void Dispose()
        {
            foreach (var square in squares) square.work?.Wait();
            Coins.Clear();
            shapes?.Dispose();
            if (rock) UnityEngine.Object.Destroy(rock);
        }
    }
}
