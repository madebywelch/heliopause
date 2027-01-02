using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // A sliding grid of reusable, local-space basalt meshes. Water-only cells
    // cache their coordinates too, so empty ocean incurs no recurring mesh work.
    sealed partial class IslandStream
    {
        const int RadiusInCells = 3, Width = RadiusInCells * 2 + 1;
        const int Quads = 32, Stride = Quads + 1;
        internal const int Side = Quads * Spacing, ContactMargin = 18;
        const float ClearWater = 5;
        const int Padded = Stride + 2, AtlasSize = Stride * Width;
        static readonly int FloorAtlas = Shader.PropertyToID("_FloorAtlas");
        static readonly int CoastAtlas = Shader.PropertyToID("_CoastAtlas");
        static readonly int FloorOrigin = Shader.PropertyToID("_FloorOrigin");
        static readonly int Coverage = Shader.PropertyToID("_GroundCoverage");
        static readonly int Frame = Shader.PropertyToID("_DuneFrame");

        // One draw per tile as before. Only rewrite the tail of its index
        // buffer when a stone crosses the projected area limit.
        sealed class CopperFaces
        {
            readonly int first;
            readonly List<(Vector3 centre, float size, int near, int far, int end)> pieces = new();
            int[] source, selected;
            bool[] fine;
            bool ready;

            public CopperFaces(int first) => this.first = first;

            public void Add(OreBlock piece, int near, int far, int end) =>
                pieces.Add((piece.centre, piece.size, near - first, far - first, end - first));

            public void Store(ShoreBuilder.Geometry mesh)
            {
                source = new int[mesh.Corners - first];
                mesh.CopyOrder(first, source);
                selected = new int[source.Length];
                fine = new bool[pieces.Count];
            }

            public void Show(Mesh mesh, Vector3 eye, float focal)
            {
                // hp-khp6b measured 0.001196 m² median area at size 0.10 m.
                // Enter a little closer so camera jitter cannot keep flipping it.
                float reach = focal * Mathf.Sqrt(.001196f / 2) / .1f;
                bool changed = !ready;
                for (int i = 0; i < pieces.Count; i++)
                {
                    var piece = pieces[i];
                    float limit = piece.size * reach * (ready && !fine[i] ? .95f : 1);
                    bool close = (piece.centre - eye).sqrMagnitude < limit * limit;
                    changed |= fine[i] != close;
                    fine[i] = close;
                }
                if (!changed) return;
                int count = 0;
                for (int i = 0; i < pieces.Count; i++)
                {
                    var piece = pieces[i];
                    int start = fine[i] ? piece.near : piece.far;
                    int length = (fine[i] ? piece.far : piece.end) - start;
                    System.Array.Copy(source, start, selected, count, length);
                    count += length;
                }
                const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
                mesh.SetIndexBufferData(selected, 0, first, count, flags);
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, first + count) { vertexCount = mesh.vertexCount, bounds = mesh.bounds }, flags);
                ready = true;
            }
        }

        static (Vector3 eye, float focal) CopperView()
        {
            var camera = Camera.main;
            if (!camera) return default;
            var pipeline = UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
            float scale = pipeline ? pipeline.renderScale : 1;
            return (camera.transform.position, .5f * camera.scaledPixelHeight * scale * Mathf.Abs(camera.projectionMatrix.m11));
        }

        sealed class Cell
        {
            public int x = int.MinValue, z, world, reservationEpoch;
            public uint seed;
            public Mesh mesh, outcrops, spare, spareRock, clods, veneer, spareVeneer;
            public MeshRenderer strewn;
            public MeshFilter face;
            public Mesh display;
            public CopperFaces copper, skinCopper;

            public void ShowCopper((Vector3 eye, float focal) view)
            {
                Vector3 eye = rock.transform.InverseTransformPoint(view.eye);
                if (skinCopper != null && face.gameObject.activeSelf) skinCopper.Show(face.sharedMesh, eye, view.focal);
                else copper.Show(display, eye, view.focal);
            }

            public Groundwork work; // While another thread builds it or cuts its rocks
            public MeshCollider collider, rock;
            public MeshRenderer renderer;
            public DuneRocks.Rubble rubble; // Set where a sand sea has been
            public DuneRocks.Rubble gravel;
            public Vector2Int? gravelCentre;
            public int gravelPaving;
            public Vector3 clearing;
            public DuneRocks.Rubble[] stones;
            public MeshCollider loose;
            public Mesh looseMesh;
            public int contactQuarters;
            public (int world, uint seed, int x, int z)? stoneTile;
            public bool stonesReady, stonesUploaded;
            public List<Vector3>[] stoneBeds;
            public int stonePaving;
            public Dictionary<Vector2, RockFall> falls;
            public bool falling;
            public List<Vector3> footprint = new();
            public List<OreBlock> blocks = new();
            public readonly List<Vector2> lumps = new();    // Where each clod lies, in the order of their mesh
            public bool land, ready, reserve, changed, shiftRock, desert, ore, worn, replacesRock;
            public bool sunk, waded; // Under deep water, and somebody has gone in there
            public bool undercut; // Somebody has dug below what lies loose here
            public readonly float[] heights = new float[Padded * Padded];
            public Vector4[] cover;
            public float lowest, highest, away;
            public Vector2 tile; // Corner from the ship
            public float[] cuts, before; // The holes now, and as they were seen when they last changed
            public float since = float.NegativeInfinity;
            public bool hollow; // Built round the cabin of a wreck
            public bool calm; // Changed, but nothing rests on it that could not wait a frame
            public bool trail; // Changed by the rut of a hull that slides on
            public bool scatter; // Its clods still lie as they did before that
            public Vector2[] coast;
            public bool surveyed, river;
            public int holes;

            // Share of the last change that has yet to be seen.
            public float Lag => before == null ? 0 : Mathf.Clamp01(1 - (Time.time - since) / ImpactField.Ease);

            public bool Current => ready && world == World && seed == Seed(World)
                && reservationEpoch == LandingSite.ReservationEpoch;

            public bool Matches(int i, int j) => x == i && z == j && Current;
            // The same tile, whether or not it stands yet.
            public bool Holds(int i, int j) => x == i && z == j && world == World && seed == Seed(World)
                && reservationEpoch == LandingSite.ReservationEpoch;

            public void Retire()
            {
                if (land) collider.gameObject.SetActive(false);
                if (loose) loose.gameObject.SetActive(false);
                contactQuarters = 0;
                land = ready = changed = shiftRock = surveyed = calm = trail = scatter = sunk = waded = undercut = false;
                x = int.MinValue;
                gravelCentre = null;
                // The thread that builds it still holds its lists. It ends here too.
                if (work != null) return;
                cuts = before = null;
                since = float.NegativeInfinity;
                hollow = false;
                holes = 0;
                rubble?.Clear();
            }
        }
        readonly Cell[] cells = new Cell[Width * Width];
        // A ship can straddle at most four cells. Keep only those colliders
        // when a walking observer has carried the visible grid beyond them.
        readonly Cell[] parked = new Cell[4];
        // Tiles on their way. Four are enough for one new tile in every update.
        // The first one of all works for whoever cannot wait.
        readonly Groundwork hand;
        readonly ReliefView ranges;
        readonly Groundwork[] crews = new Groundwork[4];
        int turn, frame;
        readonly Texture2D floor, shore;
        readonly Vector2[] atlas = new Vector2[AtlasSize * AtlasSize];
        readonly half2[] coasts = new half2[AtlasSize * AtlasSize];
        readonly int[] indices = new int[6 * Quads * Quads];
        static readonly Vector4[] whole = new Vector4[Stride * Stride];
        readonly Material basalt;
        readonly Transform root;
        readonly RegionalTerrain region;
        readonly DugGround dug;
        internal bool InTube => dug.InTube;
        static readonly Unity.Profiling.ProfilerMarker Cost = new("Heliopause.Terrain");
        readonly DuneRelief dunes = new();
        readonly CrestDrift crests = new();
        readonly DuneRocks rocks;
        internal readonly CragField Crags;
        readonly DuneSkin skin;
        readonly DuneSkin.Lay carve;
        bool atlasDirty, shoreDirty, chartsPublished, recut;
        // Ruts whose tiles are still on their way.
        readonly List<(int world, double east, double north, float reach)> ruts = new();
        bool standing;
        // The ship in the grid of the last update, for tiles built in it and for
        // whoever waits until the ring is complete.
        int ringX, ringZ;
        Vector2 corner;

        public IslandStream(Material material)
        {
            // A stock lit depth prepass would draw the unmodified mesh past
            // the regional handover. The contact pass writes its own depth.
            Shader.SetGlobalFloat("_BeachLand", BeachLand(1) ? 1 : 0);
            Shader.SetGlobalFloat("_BiomeLand", ReliefMap.Revision >= 4 ? 1 : 0);
            Shader.SetGlobalFloat("_SunFloor", ReliefMap.Revision >= 4 ? 1 : 0);
            basalt = new Material(material) { name = "Streamed basalt" };
            basalt.SetShaderPassEnabled("DepthOnly", false);
            region = new RegionalTerrain(material);
            if (Highland(0)) ranges = ReliefView.Create();
            rocks = new DuneRocks(material);
            skin = new DuneSkin(material);
            carve = Carve;
            static Texture2D Chart(string name, GraphicsFormat format) =>
                new(AtlasSize, AtlasSize, format, TextureCreationFlags.None)
                {
                    name = name, hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
                };
            floor = Chart("Coastal bathymetry", GraphicsFormat.R32G32_SFloat);
            shore = Chart("Distance to the waterline", GraphicsFormat.R16G16_SFloat);
            System.Array.Fill(atlas, Unknown);
            System.Array.Fill(coasts, OpenSea);
            Shader.SetGlobalTexture(FloorAtlas, floor);
            Shader.SetGlobalTexture(CoastAtlas, shore);
            root = new GameObject("Volcanic islands").transform;
            Crags = new CragField(root, material);
            // Other threads read the wind-blown sand and cannot load it.
            _ = SandTile.Ridges;
            hand = new Groundwork(this);
            for (int i = 0; i < crews.Length; i++) crews[i] = new Groundwork(this);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                root.gameObject.AddComponent<Desert>().draw = DrawDesert;
            dug = new DugGround(root, basalt);
            dug.Turned += (east, north) => OnImpact(World, east, north, Spacing * .5f);
            FloorProbe = Probe;
            RockProbe = Overlaps;
            LateProbe = Lagging;
            RockSurvey = Rocks;
            GroundJudge.Islands = this;
            CoastProbe = Coastline;
            ImpactField.Changed += OnCrash;
            GroundLedger.Moved += OnImpact;
            GroundLedger.Published += OnDug;
            Homes.Stood += OnHome;
            for (int i = 0; i < cells.Length; i++) cells[i] = new Cell();
            int k = 0;
            for (int j = 0; j < Quads; j++)
            for (int i = 0; i < Quads; i++)
            {
                int a = j * Stride + i;
                indices[k++] = a;
                indices[k++] = a + Stride;
                indices[k++] = a + 1;
                indices[k++] = a + 1;
                indices[k++] = a + Stride;
                indices[k++] = a + Stride + 1;
            }
        }

        static readonly Vector2 Unknown = new(-100, 0);
        static readonly half2 OpenSea = (half2)(float2)Shoreline.Open;
        static int Slot(int i) => (i % Width + Width) % Width;
        static int AtlasSlot(int x, int z) => Slot(x) * Stride + Slot(z) * Stride * AtlasSize;

        // Query only published data from the current world. A gap during
        // prefetch or a world handover falls back to the analytical sampler.
        Cell Find(double east, double north, out int x, out int z)
        {
            x = z = 0;
            if (!double.IsFinite(east) || !double.IsFinite(north)) return null;
            x = (int)System.Math.Floor(east / Side);
            z = (int)System.Math.Floor(north / Side);
            return Find(x, z);
        }

        Cell Find(int x, int z)
        {
            var cell = cells[Slot(z) * Width + Slot(x)];
            if (cell.Matches(x, z)) return cell;
            cell = parked[FootSlot(x, z)];
            return cell != null && cell.Matches(x, z) ? cell : null;
        }

        // The hull, the boots and the shaders blend the same samples.
        Vector2 Coastline(double east, double north)
        {
            var cell = Find(east, north, out int x, out int z);
            if (cell is not { surveyed: true }) return Shoreline.Open;
            float u = (float)((east - x * (double)Side) / Spacing), v = (float)((north - z * (double)Side) / Spacing);
            int i = Mathf.Min((int)u, Quads - 1), j = Mathf.Min((int)v, Quads - 1), n = j * Stride + i;
            return Vector2.Lerp(Vector2.Lerp(cell.coast[n], cell.coast[n + 1], u - i),
                Vector2.Lerp(cell.coast[n + Stride], cell.coast[n + Stride + 1], u - i), v - j);
        }

        void Survey(Cell cell)
        {
            cell.coast ??= new Vector2[Stride * Stride];
            cell.surveyed = Shoreline.Survey(cell.x, cell.z, cell.heights, Padded, cell.coast, Stride, cell.river);
            if (!cell.surveyed || cell.reserve) return;
#if UNITY_EDITOR
            // SeaSurface uses this fetch for both breakers and swell. Match
            // SeaState.Surface in the test pool, including the underwater pass.
            if (Freshwater.Origin.y != 0)
                for (int j = 0; j < Stride; j++)
                for (int i = 0; i < Stride; i++)
                    if (Freshwater.Water(cell.x * (double)Side + i * Spacing, cell.z * (double)Side + j * Spacing, out _))
                        cell.coast[j * Stride + i].y = 0;
#endif
            if (BeachLand(2)) cell.gravelCentre = null;
            int slot = AtlasSlot(cell.x, cell.z);
            for (int j = 0; j < Stride; j++)
            for (int i = 0; i < Stride; i++)
                coasts[slot + j * AtlasSize + i] = (half2)(float2)cell.coast[j * Stride + i];
            shoreDirty = true;
        }

        // Metres by which the ground is still seen above where it already lies.
        internal static float Late(double east, double north) => LateProbe?.Invoke(east, north) ?? 0;
        static System.Func<double, double, float> LateProbe;
        float Lagging(double east, double north)
        {
            var cell = Find(east, north, out int x, out int z);
            if (cell?.before == null || cell.cuts == null || cell.Lag is not (> 0 and float lag)) return 0;
            float u = (float)(east - x * (double)Side), v = (float)(north - z * (double)Side);
            return lag * (ImpactPatch.Delta(cell.before, u, v) - ImpactPatch.Delta(cell.cuts, u, v));
        }

        bool Probe(double east, double north, out float ground)
        {
            ground = 0;
            var cell = Find(east, north, out int x, out int z);
            if (cell == null) return false;
            float u = (float)((east - x * (double)Side) / Spacing);
            float v = (float)((north - z * (double)Side) / Spacing);
            int i = Mathf.Min((int)u, Quads - 1), j = Mathf.Min((int)v, Quads - 1);
            ground = Triangle(cell.heights, (j + 1) * Padded + i + 1, Padded, u - i, v - j);
            if (cell.cuts != null) ground += ImpactPatch.Delta(cell.cuts, u * Spacing, v * Spacing);
            ground = GroundLedger.Top(east, north, ground);
            return true;
        }

        const float Overhang = 7;

        static bool Touches(List<Vector3> footprints, double x, double z, float radius)
        {
            foreach (var rock in footprints)
            {
                double dx = x - rock.x, dz = z - rock.z, r = rock.y + radius;
                if (dx * dx + dz * dz <= r * r) return true;
            }
            return false;
        }

        // Footprints are available before the colliders enter the scene.
        // Include neighbouring beds whose shoulders overhang the tile edge.
        bool Overlaps(double east, double north, float radius)
        {
            float margin = radius + Overhang;
            foreach (var cell in cells)
            {
                if (!cell.land || !cell.Current) continue;
                double x = east - cell.x * (double)Side, z = north - cell.z * (double)Side;
                if (x < -margin || z < -margin || x > Side + margin || z > Side + margin) continue;
                if (Touches(cell.footprint, x, z, radius)) return true;
            }
            return Crags.Overlaps(east, north, radius);
        }

        // A footprint keeps landings clear of a rock and reaches 1.72 times as
        // far as the rock itself.
        int Rocks(double east, double north, float reach, Vector3[] found)
        {
            int count = 0;
            foreach (var cell in cells)
            {
                if (!cell.land || !cell.Current) continue;
                double x = east - cell.x * (double)Side, z = north - cell.z * (double)Side;
                if (x < -reach || z < -reach || x > Side + reach || z > Side + reach) continue;
                foreach (var rock in cell.footprint)
                {
                    double dx = rock.x - x, dz = rock.z - z;
                    if (dx * dx + dz * dz > reach * reach) continue;
                    if (count == found.Length) return count;
                    found[count++] = new Vector3((float)dx, (float)dz, rock.y / 1.72f);
                }
            }
            return Crags.Survey(east, north, reach, found, count);
        }

        // Beside a pit the tiles wait until the volume has the crater too.
        void OnCrash(int world, double east, double north, float radius)
        {
            if (ImpactField.Trailing) ruts.Add((world, east, north, radius));
            if (!GroundLedger.Waits(world, east, north, radius)) OnImpact(world, east, north, radius);
        }

        // Whatever stands on the ground asks the published tiles for its height.
        void Stand()
        {
            if (ruts.Count == 0) return;
            foreach (var cell in cells)
                if (cell.ready && cell.land && cell.trail && (cell.changed || cell.work is { Grounding: true })) return;
            standing = true;
            foreach (var rut in ruts) GroundLedger.Stand(rut.world, rut.east, rut.north, rut.reach);
            standing = false;
            ruts.Clear();
        }

        void OnImpact(int world, double east, double north, float radius) => Flag(world, east, north, radius, true);

        // A tool changes no tile, but stones and clods go with the ground below.
        void OnDug(int world, double east, double north, float radius) { if (!standing) Flag(world, east, north, radius, false); }

        // Only the rocks of a tile are laid again, and only where one is in the way.
        void OnHome(HomeSite site)
        {
            void Mark(Cell[] group)
            {
                foreach (var cell in group)
                {
                    if (cell == null || cell.world != site.Anchor.World || cell.x == int.MinValue) continue;
                    double dx = cell.x * (double)Side - site.Anchor.East, dz = cell.z * (double)Side - site.Anchor.North;
                    if (System.Math.Abs(dx) > 140 + Side || System.Math.Abs(ImpactField.Wrap(cell.world, dz)) > 140 + Side) continue;
                    cell.stonesReady = false;
                    // It was begun before this home stood.
                    if (cell.work != null) { cell.shiftRock = true; continue; }
                    if (!cell.land) continue;
                    foreach (var rock in cell.footprint)
                    {
                        if (!site.KeepsClear(cell.x * (double)Side + rock.x, cell.z * (double)Side + rock.z, rock.y)) continue;
                        cell.shiftRock = true;
                        break;
                    }
                }
            }
            Mark(cells);
            Mark(parked);
        }

        // A sweep can register several marks. Never replace its colliders
        // mid-query. Coalesce the work until the next scenery update.
        void Flag(int world, double east, double north, float radius, bool land)
        {
            void Mark(Cell[] group)
            {
                foreach (var cell in group)
                {
                    if (cell == null || !cell.land && cell.work == null || cell.world != world) continue;
                    double x = east - cell.x * (double)Side;
                    double z = System.Math.IEEERemainder(north - cell.z * (double)Side, 2 * System.Math.PI * Radius);
                    float reach = radius + 7;
                    if (x < -reach || z < -reach || x > Side + reach || z > Side + reach) continue;
                    if (land) cell.calm = ImpactField.Calm && (cell.calm || !cell.changed);
                    if (land) cell.trail = ImpactField.Trailing && (cell.trail || !cell.changed);
                    cell.changed |= land;
                    cell.undercut = true;
                    cell.gravelCentre = null;
                    cell.stonesReady = false;
                    if (ImpactField.Slumping) continue;
                    // It was begun without this stroke.
                    if (cell.work != null) { cell.shiftRock = true; continue; }
                    // The gravel of a desert is not in the footprint.
                    if (cell.rubble != null) { cell.shiftRock |= land; continue; }
                    if (Touches(cell.footprint, x, z, radius) || LooseOre(cell.blocks, x, z, radius))
                        cell.shiftRock = cell.changed = true;
                }
            }
            Mark(cells);
            Mark(parked);
        }

        static float Triangle(float[] field, int n, int stride, float u, float v)
        {
            float right = field[n + 1], top = field[n + stride];
            return u + v <= 1
                ? field[n] * (1 - u - v) + u * right + v * top
                : field[n + stride + 1] * (u + v - 1) + (1 - u) * top + (1 - v) * right;
        }

        // The same split over the published bed.
        float Bed(int n, float u, float v)
        {
            float right = atlas[n + 1].x, top = atlas[n + AtlasSize].x;
            return u + v <= 1
                ? atlas[n].x * (1 - u - v) + u * right + v * top
                : atlas[n + AtlasSize + 1].x * (u + v - 1) + (1 - u) * top + (1 - v) * right;
        }

        static int FootSlot(int x, int z) => (x & 1) + 2 * (z & 1);

        // Cover the walk around a landed hull across tile edges, plus two transition rows.
        const int WalkMargin = 24 + 2 * Spacing;
        const float SeaBedRange = 46;
        static bool Within(Vector2 delta, float reach) => delta.x <= reach && delta.y <= reach
            && delta.x >= -Side - reach && delta.y >= -Side - reach;

        static bool Underfoot(Vector2 delta) => delta.x <= WalkMargin && delta.y <= WalkMargin
            && delta.x >= -Side - WalkMargin && delta.y >= -Side - WalkMargin;

        void RetainHull(double east, double north, int x, int z, bool walking)
        {
            int retained = 0;
            if (walking)
            {
                int minX = (int)System.Math.Floor((east - ContactMargin) / Side);
                int minZ = (int)System.Math.Floor((north - ContactMargin) / Side);
                int maxX = (int)System.Math.Floor((east + ContactMargin) / Side);
                int maxZ = (int)System.Math.Floor((north + ContactMargin) / Side);
                for (int j = minZ; j <= maxZ; j++)
                for (int i = minX; i <= maxX; i++)
                {
                    if (System.Math.Abs(i - x) <= RadiusInCells && System.Math.Abs(j - z) <= RadiusInCells) continue;
                    int slot = FootSlot(i, j);
                    retained |= 1 << slot;
                    var cell = parked[slot] ??= new Cell { reserve = true };
                    if (!cell.Matches(i, j))
                    {
                        // The ring still has it until it moves on, a little further down.
                        ref var old = ref cells[Slot(j) * Width + Slot(i)];
                        if (old.Matches(i, j) && old.work == null && cell.work == null)
                        {
                            (old, parked[slot]) = (cell, old);
                            (old.reserve, parked[slot].reserve) = (false, true);
                            old.Retire();
                            Blank(i, j);
                            cell = parked[slot];
                        }
                        else
                        {
                            cell.work?.Finish();
                            cell.Retire();
                            Build(hand, cell, i, j);
                            hand.Finish();
                        }
                    }
                    if (cell.changed) hand.Regrade(cell);
                    if (cell.shiftRock && cell.work == null) Idle()?.Begin(cell, false);
                    while (!cell.surveyed) Survey(cell);
                    if (cell.undercut && cell.work == null) Sink(cell);
                    if (cell.land) cell.collider.transform.localPosition =
                        new Vector3((float)(i * (double)Side - east), 0, (float)(j * (double)Side - north));
                }
            }
            for (int i = 0; i < parked.Length; i++)
                if ((retained & (1 << i)) == 0 && parked[i] != null && parked[i].ready) parked[i].Retire();
        }

        public void Update(double east, double north, float altitude, Quaternion inverse, Vector3 velocity,
            Vector3 observer = default, Vector3 wind = default, float rain = 0, float low = float.PositiveInfinity)
        {
            using var _ = Cost.Auto();
            // Somebody can be on the ground far below the ship.
            low = Mathf.Min(low, altitude);
            AirlessGround.Dress(basalt, false);
            ImpactField.Upload(east, north, observer);
            LodeView.Upload(east, north, low, observer);
            var sun = RenderSettings.sun;
            dunes.Update(east, north, altitude, observer,
                sun ? Quaternion.Inverse(inverse) * -sun.transform.forward : Vector3.up);
            region.Update(east, north, altitude, inverse, dunes.Active, ranges != null && Highland(World), observer);
            ranges?.Update(east, north, altitude, inverse, observer);
            low -= Shoulder(east, north);
            dug.Update(east, north, altitude, observer);
            bool active = low < LocalRange;
            if (!active && root.gameObject.activeSelf)
            {
                root.gameObject.SetActive(false);
                Shader.SetGlobalVector(FloorOrigin, Vector4.zero);
                Shader.SetGlobalFloat(Coverage, 0);
            }
            if (!NearApproach(low, velocity)) return;

            // Move the same 49 slots to the estimated interception point.
            // Hidden geometry is prepared in that local frame. Once visible,
            // retain the ship as the origin even if the ring still leads it.
            var target = Approach(east, north, altitude - Shoulder(east, north), velocity);
            var viewer = new Vector2(observer.x, observer.z);
            target.east += viewer.x;
            target.north += viewer.y;
            int x = (int)System.Math.Floor(target.east / Side), z = (int)System.Math.Floor(target.north / Side);
            var centre = new Vector2((float)(target.east - x * (double)Side), (float)(target.north - z * (double)Side));
            var offset = active
                ? new Vector2((float)(east - x * (double)Side),
                    (float)System.Math.IEEERemainder(north - z * (double)Side, 2 * System.Math.PI * Radius)) : centre;
            if (active)
            {
                root.SetPositionAndRotation(inverse * (Vector3.down * altitude), inverse);
                Shader.SetGlobalVector(FloorOrigin, new Vector4(offset.x, offset.y, 1 + Slot(x), 1 + Slot(z)));
            }

            if (active) Crags.Update(east, north, observer, velocity);
            (ringX, ringZ, corner) = (x, z, offset);
            Advance();
            // Keep landing contact immediate, even on an intersection of four
            // cells. Spend the remaining budget nearest the projected track.
            var lead = active ? viewer + Vector2.ClampMagnitude(new Vector2(velocity.x, velocity.z) * .8f, Side * 1.5f)
                : Vector2.zero;
            RetainHull(east, north, x, z, active && viewer != Vector2.zero);
            // Warm the contact corridor first. A changing course at high
            // altitude should not keep cooking complete 49-tile coastlines.
            int warm = low > 2500 ? 1 : low > 1500 ? 2 : RadiusInCells;
            bool urgent = false, bedded = false;
            // Whoever comes to rest does so on the ground as it is by now.
            bool slides = velocity.sqrMagnitude > 1;
            bool Late(Cell cell) => cell.ready && cell.trail && (slides || !cell.work.Grounding);
            Cell shifting = null;
            var first = (cell: (Cell)null, i: 0, j: 0, distance: float.MaxValue);
            var coastal = (cell: (Cell)null, distance: float.MaxValue);
            for (int dz = -RadiusInCells; dz <= RadiusInCells; dz++)
            for (int dx = -RadiusInCells; dx <= RadiusInCells; dx++)
            {
                int i = x + dx, j = z + dz;
                var cell = cells[Slot(j) * Width + Slot(i)];
                var delta = new Vector2(dx * Side, dz * Side) - offset;
                float gap = (delta + Vector2.one * (Side * .5f) - lead).sqrMagnitude;
                bool near = Underfoot(delta) || Underfoot(delta - viewer);
                if (cell.work != null && near && !Late(cell)) cell.work.Finish();
                if (cell.work != null && cell.Holds(i, j) && !cell.ready) continue;
                if (!cell.Matches(i, j))
                {
                    if (cell.x != int.MinValue)
                    {
                        // Do not draw the previous coast in a reused slot while
                        // a newly visible tile waits for its streaming budget.
                        Blank(i, j);
                    }
                    cell.Retire();
                    // Its thread has to come to an end before the slot is free.
                    if (cell.work != null) continue;
                    if (low > (Highland(World) ? 180 : Summit + 30) || !near)
                    {
                        if (Mathf.Abs(dx) > warm || Mathf.Abs(dz) > warm) continue;
                        if (gap < first.distance) first = (cell, i, j, gap);
                        continue;
                    }
                    // All that are needed at once are built side by side.
                    Build(Idle() ?? Relieve(), cell, i, j);
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) < RadiusInCells) Latecomers.Tiles++;
                    urgent = true;
                    continue;
                }
                if (cell.shiftRock && !cell.changed && cell.work == null) shifting ??= cell;
                if (cell.changed && cell.land)
                {
                    // One that is being worked on has its turn after that.
                    if (cell.work != null) { }
                    else if (cell.trail && (slides || !near)) Idle()?.Trail(cell);
                    else if (!cell.calm && near)
                    {
                        hand.Regrade(cell);
                        urgent = true;
                    }
                    else if (first.distance > -1) first = (cell, i, j, -1);
                }
                else if (cell.scatter && cell.work == null && first.distance >= 0) first = (cell, i, j, -.5f);
                if (cell.undercut && !cell.changed && cell.work == null) Sink(cell);
                if (!cell.surveyed && gap < coastal.distance) coastal = (cell, gap);
                // Open water needs no bed until somebody wades out to it. Then
                // it has to be under them before they can see or touch it.
                if (cell.sunk && !cell.land && active && viewer != Vector2.zero && Within(delta - viewer, SeaBedRange))
                {
                    bool now = Within(delta - viewer, 12);
                    if (cell.work == null && (now || !urgent && !bedded) && (now ? hand : Idle()) is Groundwork crew)
                    {
                        cell.waded = bedded = true;
                        crew.Begin(cell, true);
                    }
                    if (now) cell.work?.Finish();
                }
                if (cell.land) cell.collider.transform.localPosition = new Vector3(delta.x, 0, delta.y);
            }

            // Begin one tile in each update except when contact is already
            // imminent. Never defer a tile directly under the hull.
            if (urgent)
                for (int dz = -RadiusInCells; dz <= RadiusInCells; dz++)
                for (int dx = -RadiusInCells; dx <= RadiusInCells; dx++)
                {
                    var cell = cells[Slot(z + dz) * Width + Slot(x + dx)];
                    var delta = new Vector2(dx * Side, dz * Side) - offset;
                    if (cell.work != null && (Underfoot(delta) || Underfoot(delta - viewer)) && !Late(cell)) cell.work.Finish();
                    if (cell.land && cell.Holds(x + dx, z + dz)) cell.collider.transform.localPosition = new Vector3(delta.x, 0, delta.y);
                }
            else if (first.distance < 0)
            {
                if (first.cell.changed) hand.Regrade(first.cell);
                else hand.Scatter(first.cell);
            }
            else
            {
                if (coastal.cell != null && coastal.distance <= first.distance) Survey(coastal.cell);
                if (Idle() is Groundwork crew)
                {
                    if (shifting != null) crew.Begin(shifting, false);
                    else if (first.cell != null)
                    {
                        Build(crew, first.cell, first.i, first.j);
                        if (Mathf.Max(Mathf.Abs(first.i - x), Mathf.Abs(first.j - z)) < RadiusInCells) Latecomers.Tiles++;
                    }
                }
            }
            Stand();
            if (!active) return;
            FollowFalls(east,north,x,z,viewer);
            // Suppress regional triangles only where the physical ring has
            // actually published the replacement. A leading grid can leave
            // less than three tiles behind the observer even when full.
            var focus = offset + viewer;
            float radius = Mathf.Min(RadiusInCells*Side,
                Width*Side*.5f-Mathf.Max(Mathf.Abs(focus.x-Side*.5f),Mathf.Abs(focus.y-Side*.5f)));
            for (int dz = -RadiusInCells; dz <= RadiusInCells; dz++)
            for (int dx = -RadiusInCells; dx <= RadiusInCells; dx++)
            {
                if (cells[Slot(z+dz)*Width+Slot(x+dx)].Matches(x+dx,z+dz)) continue;
                float gapX = Mathf.Abs((dx+.5f)*Side-focus.x)-Side*.5f;
                float gapZ = Mathf.Abs((dz+.5f)*Side-focus.y)-Side*.5f;
                radius = Mathf.Min(radius,Mathf.Max(gapX,gapZ));
            }
            Shader.SetGlobalFloat(Coverage, Mathf.Max(0, radius));
            if (Highland(World) && ReliefMap.Revision >= 4)
                StandOnStones(focus, altitude + observer.y);
            Wear(x, z, focus, altitude + observer.y);
            if (dunes.Active) FollowDesert(east, north, altitude, observer, offset, x, z, radius);
            if (dunes.Active) crests.Update(east, north, altitude, inverse, observer, new Vector2(wind.x, wind.z), rain, radius);
            if (atlasDirty || shoreDirty || x != riverX || z != riverZ)
            {
#if UNITY_EDITOR
                bool crossing = x != riverX || z != riverZ;
                ulong previous = wetSlots, published = newWater;
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
                TraceWater(x, z);
#if UNITY_EDITOR
                WaterTiming?.Invoke(crossing, (previous ^ wetSlots) != 0 || (published & wetSlots) != 0,
                    (System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency);
#endif
            }
            if (atlasDirty || shoreDirty)
            {
                // Publish both default fills even if the first survey is still in progress.
                if (atlasDirty || !chartsPublished)
                {
                    floor.SetPixelData(atlas, 0);
                    floor.Apply(false);
                }
                if (shoreDirty || !chartsPublished)
                {
                    shore.SetPixelData(coasts, 0);
                    shore.Apply(false);
                }
                chartsPublished = true;
                atlasDirty = shoreDirty = false;
            }
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        }

        // A sparse copy of the contact triangles. Use the published atlas so
        // the sheet and the bed arrive together, even during a fast approach.
        // Keep one draw. Each atlas slot owns a stable vertex range, so a
        // new tile never renumbers the others. 49 * 33 * 33 fits in ushort.
        const int WaterCapacity = Stride * Stride;
        struct WaterVertex
        {
            public Vector3 point;
            public Vector2 slope;
        }

        sealed class WaterTile
        {
            public readonly WaterVertex[] vertices = new WaterVertex[WaterCapacity];
            public readonly List<ushort> faces = new();
            public readonly List<(int index, int i, int j)> edges = new();
            public int count;
            public Bounds bounds;
        }

#if UNITY_EDITOR
        internal System.Action<bool,bool,double> WaterTiming;
        internal int WaterBufferBytes()
        {
            int bytes = 2*waterFaces.Capacity + 4*waterIndex.Length;
            foreach (var tile in waterTiles)
                if (tile != null) bytes += 20*tile.vertices.Length + 2*tile.faces.Capacity + 12*tile.edges.Capacity;
            return bytes;
        }
#endif
        Mesh river;
        int riverX, riverZ, riverIndexCapacity;
        ulong newWater, wetSlots;
        readonly WaterTile[] waterTiles = new WaterTile[Width * Width];
        readonly List<ushort> waterFaces = new();
        readonly int[] waterIndex = new int[WaterCapacity];
        internal Mesh River => root.gameObject.activeSelf && wetSlots != 0 ? river : null;
        static ulong WaterBit(int x, int z) => 1UL << (Slot(z)*Width + Slot(x));

        void TraceWater(int x, int z)
        {
            int shiftX = (riverX-x)*Side, shiftZ = (riverZ-z)*Side;
            (riverX, riverZ) = (x, z);
            ulong wet = 0;
            if (RiverArea(World, (x-RadiusInCells)*(double)Side, (z-RadiusInCells)*(double)Side, Width*Side))
            {
                for (int k=0; k<cells.Length; k++)
                {
                    var cell = cells[k];
                    int dx = cell.x-x, dz = cell.z-z;
                    if (!cell.river || !cell.Current || dx < -RadiusInCells || dx > RadiusInCells ||
                        dz < -RadiusInCells || dz > RadiusInCells) continue;
                    if (RiverArea(World, cell.x*(double)Side, cell.z*(double)Side, Side)) wet |= 1UL << k;
                }
            }
            // A dry or absent neighbour contributes the same flat bank.
            ulong changed = (wet ^ wetSlots) | (newWater & wet);
            wetSlots = wet;
            newWater = 0;
            bool moved = shiftX != 0 || shiftZ != 0;
            if (wet == 0 || (changed == 0 && !moved)) return;

            if (!river)
            {
                river = new Mesh { name = "Running water" };
                river.MarkDynamic();
                river.SetVertexBufferParams(cells.Length*WaterCapacity,
                    new VertexAttributeDescriptor(VertexAttribute.Position),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2));
            }
            const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            if (changed != 0) waterFaces.Clear();
            Bounds bounds = default;
            bool first = true;
            for (int k=0; k<cells.Length; k++)
            {
                ulong bit = 1UL << k;
                if ((wet & bit) == 0) continue;
                var cell = cells[k];
                var tile = waterTiles[k] ??= new WaterTile();
                int tx = cell.x, tz = cell.z;
                bool build = (changed & bit) != 0;
                ulong neighbours = WaterBit(tx-1,tz) | WaterBit(tx+1,tz) | WaterBit(tx,tz-1) | WaterBit(tx,tz+1);
                bool edge = (changed & neighbours) != 0;
                if (build) TraceTile(tile, k, tx, tz);
                else
                {
                    if (moved)
                    {
                        var shift = new Vector3(shiftX,0,shiftZ);
                        for (int i=0; i<tile.count; i++) tile.vertices[i].point += shift;
                        tile.bounds.center += shift;
                    }
                    if (edge)
                    {
                        foreach (var (index,i,j) in tile.edges)
                        {
                            ref var vertex = ref tile.vertices[index];
                            vertex.slope = WaterSlope(tx,tz,i,j,vertex.point.y);
                        }
                    }
                }
                if (build || moved || edge)
                    river.SetVertexBufferData(tile.vertices,0,k*WaterCapacity,tile.count,0,flags);
                if (changed != 0) waterFaces.AddRange(tile.faces);
                if (first) bounds = tile.bounds;
                else bounds.Encapsulate(tile.bounds);
                first = false;
            }
            if (changed != 0)
            {
                if (riverIndexCapacity < waterFaces.Count)
                {
                    riverIndexCapacity = waterFaces.Capacity;
                    river.SetIndexBufferParams(riverIndexCapacity,IndexFormat.UInt16);
                }
                river.SetIndexBufferData(waterFaces,0,0,waterFaces.Count,flags);
            }
            river.subMeshCount = 1;
            river.SetSubMesh(0,new SubMeshDescriptor(0,waterFaces.Count)
                { bounds=bounds, vertexCount=river.vertexCount },flags);
            river.bounds = bounds;
        }

        void TraceTile(WaterTile tile, int slot, int tx, int tz)
        {
            int start = AtlasSlot(tx,tz);
            int dx = tx-riverX, dz = tz-riverZ;
            tile.count = 0;
            tile.edges.Clear();
            var faces = tile.faces;
            faces.Clear();
            System.Array.Fill(waterIndex, -1);
            for (int j=0; j<Quads; j++)
            for (int i=0; i<Quads; i++)
            {
                int n = start+j*AtlasSize+i;
                if (atlas[n].y <= 0 && atlas[n+1].y <= 0 &&
                    atlas[n+AtlasSize].y <= 0 && atlas[n+AtlasSize+1].y <= 0) continue;
                ushort a = Vertex(i,j), b = Vertex(i+1,j), c = Vertex(i,j+1), d = Vertex(i+1,j+1);
                faces.Add(a); faces.Add(c); faces.Add(b);
                faces.Add(b); faces.Add(c); faces.Add(d);
            }

            ushort Vertex(int i, int j)
            {
                ref int index = ref waterIndex[j*Stride+i];
                if (index >= 0) return (ushort)index;
                int local = tile.count++;
                index = slot*WaterCapacity + local;
                float level = atlas[start+j*AtlasSize+i].y;
                ref var vertex = ref tile.vertices[local];
                vertex.point = new Vector3(dx*Side+i*Spacing, level, dz*Side+j*Spacing);
                vertex.slope = WaterSlope(tx,tz,i,j,level);
                if (level > 0 && (i==0 || j==0 || i==Quads || j==Quads)) tile.edges.Add((local,i,j));
                if (local == 0) tile.bounds = new Bounds(vertex.point,Vector3.zero);
                else tile.bounds.Encapsulate(vertex.point);
                return (ushort)index;
            }
        }

        Vector2 WaterSlope(int tx, int tz, int i, int j, float level)
        {
            if (level <= 0) return Vector2.zero;
            int start = AtlasSlot(tx,tz);
            // A dry neighbour is a bank, never a waterfall.
            float Stage(int u, int v)
            {
                int slot = start;
                if (u<0 || u>=Stride || v<0 || v>=Stride)
                {
                    int a = u<0 ? -1 : u>=Stride ? 1 : 0;
                    int b = v<0 ? -1 : v>=Stride ? 1 : 0;
                    if (!cells[Slot(tz+b)*Width+Slot(tx+a)].Matches(tx+a,tz+b)) return level;
                    slot = AtlasSlot(tx+a,tz+b);
                    u -= a*Quads;
                    v -= b*Quads;
                }
                float h = atlas[slot+v*AtlasSize+u].y;
                return h > 0 ? h : level;
            }
            return new Vector2(Stage(i+1,j)-Stage(i-1,j),Stage(i,j+1)-Stage(i,j-1))/(2*Spacing);
        }

        internal (int ready, int all) Laid
        {
            get
            {
                int ready = 0;
                for (int dz = -RadiusInCells; dz <= RadiusInCells; dz++)
                for (int dx = -RadiusInCells; dx <= RadiusInCells; dx++)
                    if (corner != default && cells[Slot(ringZ + dz) * Width + Slot(ringX + dx)].Matches(ringX + dx, ringZ + dz)) ready++;
                return (ready, cells.Length);
            }
        }

        // Build from the middle outwards until the time is up, while nobody
        // flies. The next update draws the tiles and uploads their heights.
        internal void Lay(double until)
        {
            for (int ring = 0; ring <= RadiusInCells; ring++)
            for (int dz = -ring; dz <= ring; dz++)
            for (int dx = -ring; dx <= ring; dx++)
            {
                if (Time.realtimeSinceStartupAsDouble >= until) return;
                int i = ringX + dx, j = ringZ + dz;
                var cell = cells[Slot(j) * Width + Slot(i)];
                if (cell.Matches(i, j)) continue;
                if (cell.work != null && cell.Holds(i, j)) continue;
                cell.work?.Finish();
                cell.Retire();
                if (Idle() == null) foreach (var crew in crews) crew.Finish();
                Build(Idle(), cell, i, j);
            }
            foreach (var crew in crews) if (Time.realtimeSinceStartupAsDouble < until) crew.Finish();
        }

        // From farther off the weathered faces of a block look like the plain ones
        // inside it, and a hill of them costs a millisecond in a view from the air.
        void Wear(int x, int z, Vector2 eye, float height)
        {
            (Vector3 eye, float focal)? view = null;
            foreach (var cell in cells)
            {
                if ((!cell.worn && cell.copper == null) || !cell.land || !cell.Current) continue;
                if (cell.worn)
                {
                    var gap = new Vector3(Mathf.Abs((cell.x - x + .5f) * Side - eye.x) - Side * .5f, height - cell.highest,
                        Mathf.Abs((cell.z - z + .5f) * Side - eye.y) - Side * .5f);
                    var face = cell.face.gameObject;
                    bool close = Vector3.Max(gap, Vector3.zero).magnitude < (face.activeSelf ? 130 : 120);
                    if (face.activeSelf != close)
                    {
                        if (cell.replacesRock) cell.rock.GetComponent<MeshRenderer>().enabled = !close;
                        face.SetActive(close);
                    }
                }
                if (cell.copper != null) cell.ShowCopper(view ??= CopperView());
            }
        }

        // Submits loose rock and dunes last in every frame, so that its rocks stay in view
        // while the game is paused.
        [DefaultExecutionOrder(32000)]
        sealed class Desert : MonoBehaviour
        {
            public System.Action draw;
            void LateUpdate() => draw();
        }

        // Keep in step with the contact tiles.
        void FollowDesert(double east, double north, float altitude, Vector3 observer, Vector2 offset, int x, int z, float radius)
        {
            Shader.SetGlobalMatrix(Frame, root.localToWorldMatrix);
            skin.Update(east, north, altitude, observer, radius);
            // The finer grid has no memory of its own and is filled anew while it moves.
            skin.Carve(recut || Time.time - ImpactField.Stirred < ImpactField.Ease + .1f, east, north, carve);
            recut = false;
            // The skin throws its own shadow. Two surfaces a hand apart would shade
            // one another.
            var mode = skin.Shown ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            var viewer = new Vector2(observer.x, observer.z);
            foreach (var cell in cells)
            {
                if (!cell.land || !cell.Current) continue;
                if (cell.renderer.shadowCastingMode != mode) cell.renderer.shadowCastingMode = mode;
                cell.tile = new Vector2((cell.x - x) * Side, (cell.z - z) * Side) - offset;
                var middle = cell.tile + Vector2.one * (Side * .5f) - viewer;
                cell.away = Mathf.Max(0, Mathf.Max(Mathf.Abs(middle.x), Mathf.Abs(middle.y)) - Side * .5f);
            }
        }

        // Lets a person aboard pass through the ground, or touch it again. Tiles come
        // and go, so this has to be asked for in every frame while it lasts.
        public void Part(Collider body, bool open)
        {
            foreach (var cell in cells)
            {
                if (cell.collider && cell.collider.enabled) Physics.IgnoreCollision(body, cell.collider, open);
                if (cell.rock && cell.rock.enabled) Physics.IgnoreCollision(body, cell.rock, open);
            }
            dug.Part(body, open);
            Crags.Part(body, open);
        }

        // The metre lattice of every published hole, for the finer grid.
        bool Carve(double east, double north, Vector2[] into, int row)
        {
            bool any = false;
            foreach (var cell in cells)
            {
                if (!cell.land || !cell.Current || cell.cuts == null) continue;
                double dx = east - cell.x * (double)Side, dz = north - cell.z * (double)Side;
                if (dx > Side || dz > Side || dx + row <= 0 || dz + row <= 0) continue;
                float lag = cell.Lag;
                int x0 = (int)dx, z0 = (int)dz, slot = AtlasSlot(cell.x, cell.z);
                for (int z = System.Math.Max(0, z0); z <= System.Math.Min(Side, z0 + row - 1); z++)
                for (int x = System.Math.Max(0, x0); x <= System.Math.Min(Side, x0 + row - 1); x++)
                {
                    int i = Mathf.Min(x / Spacing, Quads - 1), j = Mathf.Min(z / Spacing, Quads - 1);
                    float u = x / (float)Spacing - i, v = z / (float)Spacing - j, cut = cell.cuts[z * (Side + 1) + x];
                    if (lag > 0) cut += lag * (cell.before[z * (Side + 1) + x] - cut);
                    float whole = Triangle(cell.heights, (j + 1) * Padded + i + 1, Padded, u, v);
                    float bed = Bed(slot + j * AtlasSize + i, u, v);
                    into[(z - z0) * row + x - x0] = new Vector2(whole + cut - bed, cut);
                }
                for (int j = 0; j < Quads && cell.holes > 0; j++)
                for (int i = 0; i < Quads; i++)
                {
                    if (!dug.Published(cell.x * Quads + i, cell.z * Quads + j)) continue;
                    for (int z = System.Math.Max(0, j * Spacing - z0); z <= System.Math.Min(row - 1, (j + 1) * Spacing - z0); z++)
                    for (int x = System.Math.Max(0, i * Spacing - x0); x <= System.Math.Min(row - 1, (i + 1) * Spacing - x0); x++)
                        if (into[z * row + x].y < DuneSkin.Open * .5f) into[z * row + x].y += DuneSkin.Open;
                }
                any = true;
            }
            return any;
        }

        readonly List<GroundStroke> gravelStrokes = new();
        const int GravelRange = 3; // Four-metre squares beyond the one under the eye.

        void DrawGravel(Vector3 eye)
        {
            Shader.SetGlobalMatrix(Frame, root.localToWorldMatrix);
            foreach (var cell in cells)
            {
                if (!cell.land || !cell.Current || eye.y > cell.highest + StoneRange + 1) continue;
                var origin = cell.collider.transform.localPosition;
                var tile = new Vector2(origin.x, origin.z);
                var delta = tile - new Vector2(eye.x, eye.z);
                if (ReliefMap.Revision >= 4 && Within(delta, StoneRange))
                    DrawStones(cell, tile, delta);
                if (eye.y > cell.highest + GravelRange * Spacing || !Within(delta, GravelRange * Spacing)) continue;
                var centre = new Vector2Int(Mathf.FloorToInt((eye.x - origin.x) / Spacing),
                    Mathf.FloorToInt((eye.z - origin.z) / Spacing));
                if ((cell.gravelCentre != centre || cell.gravelPaving != RobotYard.PavingRevision) && cell.work == null)
                {
                    ScatterGravel(cell, centre);
                    cell.gravelCentre = centre;
                    cell.gravelPaving = RobotYard.PavingRevision;
                }
                if (cell.gravel != null) rocks.Draw(cell.gravel, tile, cell.renderer.bounds, 0);
            }
        }

        static float GrassCover(Cell cell, int k, float u, float v)
        {
            var cover = cell.cover;
            return Mathf.Lerp(Mathf.Lerp(cover[k].x, cover[k + 1].x, u),
                Mathf.Lerp(cover[k + Stride].x, cover[k + Stride + 1].x, u), v);
        }

        static bool Steep(Cell cell, int n, float u, float v)
        {
            int corner = u + v <= 1 ? n : n + Padded + 1;
            float dx = cell.heights[n + 1] - cell.heights[corner], dz = cell.heights[n + Padded] - cell.heights[corner];
            return dx * dx + dz * dz > .25f * Spacing * Spacing;
        }

        const int StoneRange = 184;

        const int StoneStep = 16, StoneRows = Side / StoneStep;
        const float MaxLooseRadius = .5f;

        readonly DuneRocks.Rubble looseHull = new();
        Mesh spareLoose;

        void StandOnStones(Vector2 focus, float height)
        {
            foreach (var cell in cells)
            {
                if (!cell.land || !cell.Current) continue;
                var delta = new Vector2((cell.x - ringX) * Side, (cell.z - ringZ) * Side) - focus;
                int quarters = 0;
                if (height <= cell.highest + WalkMargin && Underfoot(delta))
                {
                    const int half = Side / 2;
                    for (int q = 0; q < 4; q++)
                    {
                        float x = delta.x + (q & 1) * half, z = delta.y + (q >> 1) * half;
                        if (x <= ContactMargin && x >= -half - ContactMargin &&
                            z <= ContactMargin && z >= -half - ContactMargin) quarters |= 1 << q;
                    }
                }
                if (quarters == 0 || !PrepareStones(cell, visible: true))
                {
                    if (cell.contactQuarters != 0 && cell.loose) cell.loose.gameObject.SetActive(false);
                    cell.contactQuarters = 0;
                    continue;
                }
                if (cell.contactQuarters == quarters) continue;
                cell.contactQuarters = quarters;
                SetStoneContact(cell);
            }
        }

        void SetStoneContact(Cell cell)
        {
            looseHull.Clear();
            for (int q = 0; q < 4; q++)
                if ((cell.contactQuarters & (1 << q)) != 0) looseHull.AddStones(cell.stones[q]);
            if (looseHull.Colliding == 0)
            {
                if (cell.loose) cell.loose.gameObject.SetActive(false);
                return;
            }
            if (!cell.loose)
            {
                // GroundBed and the tools recognise bare rock by this name.
                var stone = new GameObject("Fractured basalt") { layer = Sightlines.Landscape };
                stone.SetActive(false);
                stone.transform.SetParent(cell.collider.transform, false);
                cell.loose = stone.AddComponent<MeshCollider>();
            }
            // Swap a distinct mesh into PhysX even when a dig only removes one stone.
            spareLoose ??= new Mesh { name = "Loose basalt" };
            looseHull.Fill(spareLoose);
            cell.loose.sharedMesh = spareLoose;
            (cell.looseMesh, spareLoose) = (spareLoose, cell.looseMesh);
            cell.loose.gameObject.SetActive(true);
        }

        // Heath beds can be surveyed before the tile enters drawing range.
        // Share the scatter with the renderer, but leave GPU uploads until first use.
        bool PrepareStones(Cell cell, bool visible)
        {
            var key = (cell.world, cell.seed, cell.x, cell.z);
            // Drawing and moving animals may reuse the previous batch through a dig on this tile.
            if (cell.work != null) return visible && cell.stoneTile == key;
            if (cell.stoneTile == key && cell.stonesReady && cell.stonePaving == RobotYard.PavingRevision) return true;
            ScatterStones(cell);
            if (cell.contactQuarters != 0) SetStoneContact(cell);
            cell.stoneTile = key;
            cell.stonePaving = RobotYard.PavingRevision;
            cell.stonesReady = true;
            cell.stonesUploaded = false;
            return true;
        }

        internal bool OverlapsLooseStone(double east, double north, float radius, bool visible = false)
        {
            if (ReliefMap.Revision < 4 || !Highland(World)) return false;
            // The longest half axis bounds every tilt. Include stones across tile edges.
            double margin = radius + MaxLooseRadius * rocks.MaxStoneRadius;
            int left = (int)System.Math.Floor((east - margin) / Side);
            int right = (int)System.Math.Floor((east + margin) / Side);
            int bottom = (int)System.Math.Floor((north - margin) / Side);
            int top = (int)System.Math.Floor((north + margin) / Side);
            for (int j = bottom; j <= top; j++)
            for (int i = left; i <= right; i++)
            {
                var cell = cells[Slot(j) * Width + Slot(i)];
                if (!cell.Matches(i, j) || !cell.land) continue;
                // A worker still owns the ground. Do not promise a root an empty bed.
                if (!PrepareStones(cell, visible))
                {
                    if (visible) continue; // No previous batch to draw on this tile.
                    return true;
                }
                double x = east - i * (double)Side, z = north - j * (double)Side;
                int Bin(double value) => Mathf.Clamp((int)(value / StoneStep), 0, StoneRows - 1);
                for (int row = Bin(z - margin); row <= Bin(z + margin); row++)
                for (int col = Bin(x - margin); col <= Bin(x + margin); col++)
                    if (cell.stoneBeds[row * StoneRows + col] is { } bed && Touches(bed, x, z, radius)) return true;
            }
            return false;
        }

        // Cache four quarters of a contact tile. Cull against their nearest point,
        // beyond the shader's shrink in both the colour and shadow passes.
        void DrawStones(Cell cell, Vector2 tile, Vector2 delta)
        {
            if (!PrepareStones(cell, visible: true)) return;
            if (!cell.stonesUploaded)
            {
                foreach (var batch in cell.stones) batch.Upload();
                cell.stonesUploaded = true;
            }
            const int half = Side / 4;
            for (int q = 0; q < 4; q++)
            {
                var centre = new Vector2(half + (q & 1) * 2 * half, half + (q >> 1) * 2 * half);
                var gap = delta + centre;
                float x = Mathf.Max(0, Mathf.Abs(gap.x) - half), z = Mathf.Max(0, Mathf.Abs(gap.y) - half);
                if (x * x + z * z > StoneRange * StoneRange) continue;
                var bounds = new Bounds(root.TransformPoint(tile.x + centre.x, (cell.lowest + cell.highest) * .5f,
                    tile.y + centre.y), Vector3.one * (3 * half + cell.highest - cell.lowest));
                rocks.Draw(cell.stones[q], tile, bounds, 0);
            }
        }

        static bool OverlapsBlock(List<OreBlock> blocks, float x, float z, float radius)
        {
            foreach (var block in blocks)
            {
                float dx = x - block.centre.x, dz = z - block.centre.z, reach = radius + block.size;
                if (dx * dx + dz * dz <= reach * reach) return true;
            }
            return false;
        }

        void ScatterStones(Cell cell)
        {
            cell.stoneBeds ??= new List<Vector3>[StoneRows * StoneRows];
            foreach (var bed in cell.stoneBeds) bed?.Clear();
            cell.stones ??= new DuneRocks.Rubble[4];
            for (int q = 0; q < 4; q++) (cell.stones[q] ??= new DuneRocks.Rubble()).Clear();
            double east = cell.x * (double)Side, north = cell.z * (double)Side;
            ImpactField.Gather(east, north, gravelStrokes);
            // One loose group per 16 m square, with gaps. Test each stone on
            // its own ground and consume all its random draws before rejecting it.
            const int step = StoneStep;
            for (int j = 0; j < Side; j += step)
            for (int i = 0; i < Side; i += step)
            {
                uint seed = SiteSeed(World, (cell.x * Side + i) / step, (cell.z * Side + j) / step) ^ 0x6ab953f1u;
                float Unit() => Hash(unchecked(++seed));
                if (Unit() < .2f) continue;
                float cx = i + step * Unit(), cz = j + step * Unit();
                float radius = .32f + (MaxLooseRadius - .32f) * Unit(), angle = 6.2832f * Unit();
                int count = 3 + (int)(4 * Unit());
                for (int a = 0; a < count; a++)
                {
                    angle += 2 + Unit();
                    float offset = a == 0 ? 0 : .55f + .55f * a + 1.3f * Unit();
                    float x = cx + offset * Mathf.Cos(angle), z = cz + offset * Mathf.Sin(angle);
                    float r = a == 0 ? radius : .15f + (radius - .15f) * Unit();
                    var half = new Vector3(r, r * (.52f + .4f * Unit()), r * (.58f + .4f * Unit()));
                    float yaw = Unit() * 6.2832f, lean = .8f * (Unit() - .5f), tone = Unit();
                    int shape = (int)(1000 * Unit());
                    // Small chips recede first. The largest stones still have a silhouette at 150 m.
                    float reach = StoneRange - 76 + 144 * r + 4 * Unit();
                    if (x < 0 || z < 0 || x >= Side || z >= Side) continue;
                    int col = (int)(x / Spacing), row = (int)(z / Spacing);
                    float u = x / Spacing - col, v = z / Spacing - row;
                    int k = row * Stride + col, n = (row + 1) * Padded + col + 1;
                    if (GrassCover(cell, k, u, v) > .32f || Steep(cell, n, u, v)) continue;
                    float floor = Triangle(cell.heights, n, Padded, u, v);
                    if (cell.cuts != null) floor += ImpactPatch.Delta(cell.cuts, x, z);
                    if (floor < .5f || OverlapsBlock(cell.blocks, x, z, r)
                        || Groundwork.InClearing(cell.clearing, cell.x, cell.z, x, z, r)
                        || LandingSite.Clear(World, east + x, north + z, r) || Homes.KeepClear(World, east + x, north + z, r)
                        || Buried(east + x, north + z, r) || LavaTubes.Around(World, east + x, north + z, r + 6).active) continue;
                    int q = (x >= Side / 2 ? 1 : 0) + (z >= Side / 2 ? 2 : 0);
                    int bin = (int)(z / step) * StoneRows + (int)(x / step);
                    (cell.stoneBeds[bin] ??= new List<Vector3>()).Add(new Vector3(x, r * rocks.StoneRadius(shape), z));
                    cell.stones[q].Add(DuneRocks.Kind.Stone, new Vector3(x, floor, z), half,
                        yaw, lean, shape, tone, reach, false);
                }
            }
        }

        // Soil.hlsl Scatter.x on the two rows of Crumb used by the gravel bank
        // in BasaltFrag. Ignore the small texture warp and face relief on the CPU.
        static float GravelDrift(float x, float z)
        {
            float Grain(float i, float j)
            {
                var p = math.frac(new float4(i, j, i, j) * new float4(.1031f, .1030f, .0973f, .1099f));
                p += math.dot(p, p.wzxy + 33.33f);
                return math.frac((p.x + p.y) * p.z);
            }

            float along = (3 * x - 4 * z) * .075f, across = (4 * x + 3 * z) * .23f;
            float i = Mathf.Floor(along), j = Mathf.Floor(across);
            float t = Mathf.SmoothStep(0, 1, along - i);
            float Row(float row) => Mathf.Lerp(Grain(i, row), Grain(i + 1, row), t);
            float contrast = Row(j + 1) - Row(j);
            // Pull towards the richer row, leaving weak bands scattered.
            return ((contrast > 0 ? j + 1 : j) - across) * Mathf.Min(.85f, 2 * Mathf.Abs(contrast)) / 1.15f;
        }

        // Keep the same runs as the window slides. Only the outer row
        // changes, beyond the last stone's fade in both colour and shadow.
        void ScatterGravel(Cell cell, Vector2Int centre)
        {
            var gravel = cell.gravel ??= new DuneRocks.Rubble();
            gravel.Clear();
            double east = cell.x * (double)Side, north = cell.z * (double)Side;
            ImpactField.Gather(east, north, gravelStrokes);
            for (int j = Mathf.Max(0, centre.y - GravelRange); j <= Mathf.Min(Quads - 1, centre.y + GravelRange); j++)
            for (int i = Mathf.Max(0, centre.x - GravelRange); i <= Mathf.Min(Quads - 1, centre.x + GravelRange); i++)
            {
                uint seed = SiteSeed(World, cell.x * Quads + i, cell.z * Quads + j);
                if (BeachLand(2) && cell.surveyed && Mathf.Abs(cell.coast[j * Stride + i].x) < 16)
                    Wrack(cell, i, j, seed ^ 92813u, east, north);
                float Unit() => Hash(unchecked(++seed));
                int k = j * Stride + i, n = (j + 1) * Padded + i + 1;
                for (int heap = 0; heap < 5; heap++)
                {
                    float u = Unit(), v = Unit();
                    float drift = GravelDrift((float)(east % 4000) + (i + u) * Spacing,
                        (float)(north % 4000) + (j + v) * Spacing) / Spacing;
                    // Keep each anchor in its source quad for the cover and slope tests.
                    float du = u + .8f * drift, dv = v + .6f * drift;
                    if (du >= 0 && du < 1 && dv >= 0 && dv < 1)
                    {
                        u = du;
                        v = dv;
                    }
                    float height = Triangle(cell.heights, n, Padded, u, v);
                    if (height < .3f || GrassCover(cell, k, u, v) > .12f + .32f * Unit() || Steep(cell, n, u, v)) continue;
                    int count = Unit() < .32f ? 1 : 3 + (int)(Unit() * 5);
                    float radius = .08f + .13f * Unit();
                    for (int a = 0; a < count; a++)
                    {
                        // Alternate sides of the largest stone along the mineral band.
                        // Narrow the tail and leave the smallest fragments at its tips.
                        float jitter = Unit() - .5f;
                        float reach = a == 0 ? 0 : ((a + 1) / 2 - .65f + .65f * Unit()) / (count / 2);
                        float along = a == 0 ? 0 : (radius + reach) * ((a & 1) == 0 ? 1 : -1);
                        float across = a == 0 ? 0 : jitter * (.66f - .45f * reach);
                        float x = (i + u) * Spacing + .6f * along + .8f * across;
                        float z = (j + v) * Spacing - .8f * along + .6f * across;
                        float r = a == 0 ? radius : .045f + .55f * radius * Unit() * (1 - .65f * reach);
                        var half = new Vector3(r, r * (.46f + .46f * Unit()), r * (.53f + .46f * Unit()));
                        float yaw = Unit() * 6.2832f, lean = .8f * (Unit() - .5f), tone = Unit();
                        int shape = (int)(1000 * Unit());
                        if (x < 0 || z < 0 || x >= Side || z >= Side || Buried(east + x, north + z, r)) continue;
                        int col = (int)(x / Spacing), row = (int)(z / Spacing);
                        float floor = Triangle(cell.heights, (row + 1) * Padded + col + 1, Padded,
                            x / Spacing - col, z / Spacing - row);
                        if (cell.cuts != null) floor += ImpactPatch.Delta(cell.cuts, x, z);
                        gravel.Add(DuneRocks.Kind.Stone, new Vector3(x, floor + half.y * .25f, z), half,
                            yaw, lean, shape, tone, Mathf.Min(GravelRange * Spacing - 1, 6 + 32 * r), false);
                    }
                }
            }
            gravel.Upload();
        }

        bool Buried(double east, double north, float radius)
        {
            if (Homes.Occupied(World, east, north, radius) || GroundLedger.Disturbed(east, north)) return true;
            float shift = 0, turned = 0;
            foreach (var stroke in gravelStrokes)
            {
                stroke.Sample(east, north, ref shift, ref turned);
                if (stroke.Crushes(east, north) || turned > .42f) return true;
            }
            return false;
        }

        void DrawDesert()
        {
            foreach (var cell in cells)
                if (cell.falling && cell.Current && cell.rock && cell.rock.gameObject.activeInHierarchy)
                    Landings(cell);
            if (Highland(World))
            {
                var camera = Camera.main;
                if (!camera) return;
                DrawGravel(root.InverseTransformPoint(camera.transform.position));
                Crags.Draw(camera);
                return;
            }
            if (!dunes.Active) return;
            skin.Draw(root);
            crests.Draw();
            foreach (var cell in cells)
                if (cell.land && cell.Current && cell.rubble != null)
                    rocks.Draw(cell.rubble, cell.tile, new Bounds(root.TransformPoint(cell.tile.x + Side * .5f,
                        (cell.lowest + cell.highest) * .5f, cell.tile.y + Side * .5f),
                        Vector3.one * (Side * 1.5f + cell.highest - cell.lowest)), cell.away);
        }

        // What lies loose on a tile where somebody has dug since.
        void Sink(Cell cell)
        {
            cell.undercut = false;
            if (!GroundLedger.Pierced) return;
            if (cell.strewn && cell.strewn.enabled) hand.Sink(cell);
            if (cell.rubble == null || !cell.rubble.Sink(cell.footprint, (x, z) =>
                GroundLedger.Disturbed(cell.world, cell.x * (double)Side + x, cell.z * (double)Side + z)) || !cell.rock) return;
            if (cell.rubble.Colliding == 0) { cell.rock.gameObject.SetActive(false); return; }
            hand.Clear(cell);
        }

        void Blank(int x, int z)
        {
            int start = AtlasSlot(x, z);
            for (int row = 0; row < Stride; row++)
            {
                System.Array.Fill(atlas, Unknown, start + row * AtlasSize, Stride);
                System.Array.Fill(coasts, OpenSea, start + row * AtlasSize, Stride);
            }
            atlasDirty = shoreDirty = true;
        }

        Groundwork Idle()
        {
            foreach (var crew in crews) if (!crew.Busy) return crew;
            return null;
        }

        Groundwork Relieve()
        {
            crews[0].Finish();
            return crews[0];
        }

        static void Build(Groundwork crew, Cell cell, int x, int z)
        {
            (cell.x, cell.z) = (x, z);
            cell.world = World;
            cell.seed = Seed(World);
            cell.reservationEpoch = LandingSite.ReservationEpoch;
            crew.Begin(cell, true);
        }

        // At most one step of each tile in an update, and no more of them once half
        // a millisecond is gone. The next in line comes first the next time.
        void Advance()
        {
            // Whoever runs the clock ahead of the frames gets every tile in its turn.
            bool ahead = frame == Time.frameCount;
            frame = Time.frameCount;
            if (ahead)
            {
                foreach (var crew in crews) crew.Finish();
                return;
            }
            double end = Time.realtimeSinceStartupAsDouble + .0005;
            for (int i = 0; i < crews.Length; i++)
            {
                int k = (turn + i) % crews.Length;
                if (!crews[k].Advance() || Time.realtimeSinceStartupAsDouble < end) continue;
                turn = k + 1;
                return;
            }
        }

        public void Dispose()
        {
            foreach (var crew in crews) crew.Release();
            ImpactField.Changed -= OnCrash;
            GroundLedger.Moved -= OnImpact;
            GroundLedger.Published -= OnDug;
            Homes.Stood -= OnHome;
            ranges?.Dispose();
            region.Dispose();
            dunes.Dispose();
            crests.Dispose();
            rocks.Dispose();
            DisposeFalls();
            Crags.Dispose();
            skin.Dispose();
            dug.Dispose();
            if (FloorProbe == Probe) FloorProbe = null;
            if (RockProbe == Overlaps) RockProbe = null;
            if (LateProbe == Lagging) LateProbe = null;
            if (GroundJudge.Islands == this) GroundJudge.Islands = null;
            if (RockSurvey == Rocks) RockSurvey = null;
            if (CoastProbe == Coastline) CoastProbe = null;
            Shader.SetGlobalTexture(FloorAtlas, null);
            Shader.SetGlobalTexture(CoastAtlas, null);
            Shader.SetGlobalVector(FloorOrigin, Vector4.zero);
            Shader.SetGlobalFloat(Coverage, 0);
            if (river) Object.Destroy(river);
            Object.Destroy(floor);
            Object.Destroy(shore);
            Object.Destroy(basalt);
            if (spareLoose) Object.Destroy(spareLoose);
            foreach (var group in new[] { cells, parked })
            foreach (var cell in group)
            {
                if (cell == null) continue;
                cell.rubble?.Dispose();
                cell.gravel?.Dispose();
                if (cell.stones != null)
                    foreach (var batch in cell.stones) batch.Dispose();
                if (cell.looseMesh) Object.Destroy(cell.looseMesh);
                if (cell.mesh) Object.Destroy(cell.mesh);
                if (cell.outcrops) Object.Destroy(cell.outcrops);
                if (cell.display) Object.Destroy(cell.display);
                if (cell.spare) Object.Destroy(cell.spare);
                if (cell.spareRock) Object.Destroy(cell.spareRock);
                if (cell.clods) Object.Destroy(cell.clods);
                if (cell.veneer) Object.Destroy(cell.veneer);
                if (cell.spareVeneer) Object.Destroy(cell.spareVeneer);
            }
            if (root) Object.Destroy(root.gameObject);
        }
    }
}
