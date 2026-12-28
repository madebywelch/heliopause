using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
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

        sealed class Cell
        {
            public int x = int.MinValue, z, world, reservationEpoch;
            public uint seed;
            public Mesh mesh, outcrops, spare, spareRock, clods;
            public MeshRenderer strewn;
            public MeshCollider collider, rock;
            public MeshRenderer renderer;
            public DuneRocks.Rubble rubble; // Set where a sand sea has been
            public readonly List<Vector3> footprint = new();
            public readonly List<(int first, int end, Vector3 centre)> stones = new();
            public readonly List<Vector2> lumps = new();    // Where each clod lies, in the order of their mesh
            public bool land, ready, reserve, changed, shiftRock, sunk;
            public bool undercut; // Somebody has dug below what lies loose here
            public readonly float[] heights = new float[Padded * Padded];
            public Vector4[] cover;
            public float lowest, highest, away;
            public Vector2 tile; // Corner from the ship
            public float[] cuts, before; // The holes now, and as they were seen when they last changed
            public float since = float.NegativeInfinity;
            public bool hollow; // Built round the cabin of a wreck
            public bool calm; // Changed, but nothing rests on it that could not wait a frame
            public bool scatter; // Its clods still lie as they did before that
            public Vector2[] coast;
            public bool surveyed;
            public int holes;

            // Share of the last change that has yet to be seen.
            public float Lag => before == null ? 0 : Mathf.Clamp01(1 - (Time.time - since) / ImpactField.Ease);

            public bool Current => ready && world == World && seed == Seed(World)
                && reservationEpoch == LandingSite.ReservationEpoch;

            public bool Matches(int i, int j) => x == i && z == j && Current;

            public void Retire()
            {
                if (land) collider.gameObject.SetActive(false);
                land = ready = changed = shiftRock = surveyed = calm = scatter = hollow = false;
                cuts = before = null;
                since = float.NegativeInfinity;
                rubble?.Clear();
                holes = 0;
                sunk = undercut = false;
                x = int.MinValue;
            }
        }
        readonly Cell[] cells = new Cell[Width * Width];
        // A ship can straddle at most four cells. Keep only those colliders
        // when a walking observer has carried the visible grid beyond them.
        readonly Cell[] parked = new Cell[4];
        readonly Vector3[] points = new Vector3[Stride * Stride];
        readonly Vector3[] normals = new Vector3[Stride * Stride];
        readonly Color32[] colors = new Color32[Stride * Stride];
        float[] heights;
        readonly ImpactPatch patch = new();
        readonly ShoreBuilder.Geometry fractures;
        Cell strewing;
        readonly Texture2D floor, shore;
        readonly Vector2[] atlas = new Vector2[AtlasSize * AtlasSize];
        readonly half2[] coasts = new half2[AtlasSize * AtlasSize];
        readonly int[] indices = new int[6 * Quads * Quads];
        static readonly Vector2[] whole = new Vector2[Stride * Stride];
        readonly Material basalt;
        readonly Transform root;
        readonly RegionalTerrain region;
        readonly DugGround dug;
        static readonly Unity.Profiling.ProfilerMarker Cost = new("Heliopause.Terrain");
        readonly DuneRelief dunes = new();
        readonly CrestDrift crests = new();
        readonly DuneRocks rocks;
        readonly DuneSkin skin;
        readonly DuneSkin.Lay carve;
        bool atlasDirty, recut;
        // The ship in the grid of the last update, for tiles built in it and for
        // whoever waits until the ring is complete.
        int ringX, ringZ;
        Vector2 corner;

        public IslandStream(Material material)
        {
            // A stock lit depth prepass would draw the unmodified mesh past
            // the regional handover. The contact pass writes its own depth.
            basalt = new Material(material) { name = "Streamed basalt" };
            basalt.SetShaderPassEnabled("DepthOnly", false);
            region = new RegionalTerrain(material);
            rocks = new DuneRocks(material);
            skin = new DuneSkin(material);
            carve = Carve;
            fractures = new ShoreBuilder.Geometry(Ground, streamed: true);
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
            root.gameObject.AddComponent<Desert>().draw = DrawDesert;
            dug = new DugGround(root, basalt);
            dug.Turned += (east, north) => OnImpact(World, east, north, Spacing * .5f);
            FloorProbe = Probe;
            RockProbe = Overlaps;
            RockSurvey = Rocks;
            CoastProbe = Coastline;
            ImpactField.Changed += OnCrash;
            GroundLedger.Moved += OnImpact;
            GroundLedger.Published += OnDug;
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
            cell.surveyed = Shoreline.Survey(cell.x, cell.z, cell.heights, Padded, cell.coast, Stride);
            if (!cell.surveyed || cell.reserve) return;
            int slot = AtlasSlot(cell.x, cell.z);
            for (int j = 0; j < Stride; j++)
            for (int i = 0; i < Stride; i++)
                coasts[slot + j * AtlasSize + i] = (half2)(float2)cell.coast[j * Stride + i];
            atlasDirty = true;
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

        // Footprints are available before the colliders enter the scene.
        // Include neighbouring beds whose shoulders overhang the tile edge.
        bool Overlaps(double east, double north, float radius)
        {
            float margin = radius + 7;
            foreach (var cell in cells)
            {
                if (!cell.land || !cell.Current) continue;
                double x = east - cell.x * (double)Side, z = north - cell.z * (double)Side;
                if (x < -margin || z < -margin || x > Side + margin || z > Side + margin) continue;
                foreach (var rock in cell.footprint)
                {
                    double dx = x - rock.x, dz = z - rock.z, r = rock.y + radius;
                    if (dx * dx + dz * dz <= r * r) return true;
                }
            }
            return false;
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
            return count;
        }

        // Beside a pit the tiles wait until the volume has the crater too.
        void OnCrash(int world, double east, double north, float radius)
        {
            if (!GroundLedger.Waits(world, east, north, radius)) OnImpact(world, east, north, radius);
        }

        void OnImpact(int world, double east, double north, float radius) => Flag(world, east, north, radius, true);

        // A tool changes no tile, but stones and clods go with the ground below.
        void OnDug(int world, double east, double north, float radius) => Flag(world, east, north, radius, false);

        // A sweep can register several marks. Never replace its colliders
        // mid-query. Coalesce the work until the next scenery update.
        void Flag(int world, double east, double north, float radius, bool land)
        {
            void Mark(Cell[] group)
            {
                foreach (var cell in group)
                {
                    if (cell == null || !cell.land || cell.world != world) continue;
                    double x = east - cell.x * (double)Side;
                    double z = System.Math.IEEERemainder(north - cell.z * (double)Side, 2 * System.Math.PI * Radius);
                    float reach = radius + 7;
                    if (x < -reach || z < -reach || x > Side + reach || z > Side + reach) continue;
                    if (land) cell.calm = ImpactField.Calm && (cell.calm || !cell.changed);
                    cell.changed |= land;
                    cell.undercut = true;
                    if (ImpactField.Slumping) continue;
                    // The gravel of a desert is not in the footprint.
                    if (cell.rubble != null) { cell.shiftRock |= land; continue; }
                    foreach (var rock in cell.footprint)
                    {
                        double dx = x - rock.x, dz = z - rock.z, r = radius + rock.y;
                        if (dx * dx + dz * dz > r * r) continue;
                        cell.shiftRock = cell.changed = true;
                        break;
                    }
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

        // Publish the whole walk from the landing mark to the cabinet on
        // arrival, even when that path crosses a tile edge. Two extra rows
        // leave room for the transition into the regional grid.
        const int WalkMargin = FreightRoute.Apron + 2 * Spacing;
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
                        cell.Retire();
                        Build(cell, i, j);
                    }
                    if (cell.changed) Publish(cell);
                    while (!cell.surveyed) Survey(cell);
                    if (cell.undercut) Sink(cell);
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
            ImpactField.Upload(east, north, observer);
            var sun = RenderSettings.sun;
            dunes.Update(east, north, altitude, observer,
                sun ? Quaternion.Inverse(inverse) * -sun.transform.forward : Vector3.up);
            region.Update(east, north, altitude, inverse, dunes.Active, observer);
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
            var target = Approach(east, north, altitude, velocity);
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

            (ringX, ringZ, corner) = (x, z, offset);
            // Keep landing contact immediate, even on an intersection of four
            // cells. Spend the remaining budget nearest the projected track.
            var lead = active ? viewer + Vector2.ClampMagnitude(new Vector2(velocity.x, velocity.z) * .8f, Side * 1.5f)
                : Vector2.zero;
            RetainHull(east, north, x, z, active && viewer != Vector2.zero);
            // Warm the contact corridor first. A changing course at high
            // altitude should not keep cooking complete 49-tile coastlines.
            int warm = low > 2500 ? 1 : low > 1500 ? 2 : RadiusInCells;
            bool urgent = false, bedded = false;
            var first = (cell: (Cell)null, i: 0, j: 0, distance: float.MaxValue);
            var coastal = (cell: (Cell)null, distance: float.MaxValue);
            for (int dz = -RadiusInCells; dz <= RadiusInCells; dz++)
            for (int dx = -RadiusInCells; dx <= RadiusInCells; dx++)
            {
                int i = x + dx, j = z + dz;
                var cell = cells[Slot(j) * Width + Slot(i)];
                var delta = new Vector2(dx * Side, dz * Side) - offset;
                float gap = (delta + Vector2.one * (Side * .5f) - lead).sqrMagnitude;
                if (!cell.Matches(i, j))
                {
                    if (cell.x != int.MinValue)
                    {
                        // Do not draw the previous coast in a reused slot while
                        // a newly visible tile waits for its streaming budget.
                        atlasDirty = true;
                        int start = AtlasSlot(i, j);
                        for (int row = 0; row < Stride; row++)
                        {
                            System.Array.Fill(atlas, Unknown, start + row * AtlasSize, Stride);
                            System.Array.Fill(coasts, OpenSea, start + row * AtlasSize, Stride);
                        }
                    }
                    cell.Retire();
                    if (low > Summit(World) + 30 || !(Underfoot(delta) || Underfoot(delta - viewer)))
                    {
                        if (Mathf.Abs(dx) > warm || Mathf.Abs(dz) > warm) continue;
                        if (gap < first.distance) first = (cell, i, j, gap);
                        continue;
                    }
                    Build(cell, i, j);
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) < RadiusInCells) Latecomers.Tiles++;
                    urgent = true;
                }
                if (cell.changed)
                {
                    if (!cell.calm && (Underfoot(delta) || Underfoot(delta - viewer)))
                    {
                        Publish(cell);
                        urgent = true;
                    }
                    else if (first.distance > -1) first = (cell, i, j, -1);
                }
                else if (cell.scatter && first.distance >= 0) first = (cell, i, j, -.5f);
                if (cell.undercut && !cell.changed) Sink(cell);
                if (!cell.surveyed && gap < coastal.distance) coastal = (cell, gap);
                // Open water needs no bed until somebody wades out to it. Then
                // it has to be under them before they can see or touch it.
                if (cell.sunk && !cell.land && active && viewer != Vector2.zero && Within(delta - viewer, SeaBedRange))
                {
                    if (Within(delta - viewer, 12) || !urgent && !bedded)
                    {
                        cell.land = bedded = true;
                        Publish(cell);
                    }
                }
                if (cell.land) cell.collider.transform.localPosition = new Vector3(delta.x, 0, delta.y);
            }

            // One upload and collider cook per update except when contact is
            // already imminent. Never defer a tile directly under the hull.
            if (!urgent && coastal.cell != null && coastal.distance <= first.distance) Survey(coastal.cell);
            else if (!urgent && first.cell != null)
            {
                if (first.cell.changed) Publish(first.cell);
                else if (first.distance < 0) Strew(first.cell);
                else
                {
                    Build(first.cell, first.i, first.j);
                    if (Mathf.Max(Mathf.Abs(first.i - x), Mathf.Abs(first.j - z)) < RadiusInCells) Latecomers.Tiles++;
                }
            }
            if (!active) return;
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
            if (dunes.Active) FollowDesert(east, north, altitude, observer, offset, x, z, radius);
            if (dunes.Active) crests.Update(east, north, altitude, inverse, observer, new Vector2(wind.x, wind.z), rain, radius);
            if (atlasDirty)
            {
                floor.SetPixelData(atlas, 0);
                floor.Apply(false);
                shore.SetPixelData(coasts, 0);
                shore.Apply(false);
                atlasDirty = false;
            }
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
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
                cell.Retire();
                Build(cell, i, j);
                if (cell.land) cell.collider.transform.localPosition = new Vector3(dx * Side - corner.x, 0, dz * Side - corner.y);
            }
        }

        // Submits the desert last in every frame, so that its rocks stay in view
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

        void DrawDesert()
        {
            if (!dunes.Active) return;
            skin.Draw(root);
            crests.Draw();
            foreach (var cell in cells)
                if (cell.land && cell.Current && cell.rubble != null)
                    rocks.Draw(cell.rubble, cell.tile, new Bounds(root.TransformPoint(cell.tile.x + Side * .5f,
                        (cell.lowest + cell.highest) * .5f, cell.tile.y + Side * .5f),
                        Vector3.one * (Side * 1.5f + cell.highest - cell.lowest)), cell.away);
        }

        // Unity can coalesce null and same-mesh assignments when a pooled
        // collider returns. Swap distinct meshes without clearing the active
        // physics shape until its replacement is ready. While the ring sleeps
        // it is the other way round. Of two meshes handed to a sleeping
        // collider the first one stays solid, a hill from earlier in the
        // approach that nobody sees. Refill the mesh it already holds.
        void Turn(MeshCollider collider, ref Mesh mesh, ref Mesh spare)
        {
            if (collider.sharedMesh != mesh || !root.gameObject.activeInHierarchy) return;
            spare ??= new Mesh { name = mesh.name };
            (mesh, spare) = (spare, mesh);
        }

        // What lies loose on a tile where somebody has dug since.
        void Sink(Cell cell)
        {
            cell.undercut = false;
            if (GroundLedger.Count == 0) return;
            if (cell.strewn && cell.strewn.enabled) patch.Sink(cell);
            if (cell.rubble == null || !cell.rubble.Sink((x, z) =>
                GroundLedger.Disturbed(cell.x * (double)Side + x, cell.z * (double)Side + z)) || !cell.rock) return;
            (cell.outcrops, cell.spareRock) = (cell.spareRock ? cell.spareRock : new Mesh { name = "Exposed beds" }, cell.outcrops);
            cell.rubble.Fill(cell.outcrops);
            if (cell.rubble.Colliding == 0) cell.rock.gameObject.SetActive(false);
            else PrepareCollider(cell.outcrops, cell.rock);
        }

        // Upload and cook as part of each tile's bounded build, before the
        // whole ring becomes visible. Keep CPU data for the next reuse.
        static void PrepareCollider(Mesh mesh, MeshCollider collider)
        {
            collider.GetComponent<MeshFilter>().sharedMesh = mesh;
            mesh.UploadMeshData(false);
            Physics.BakeMesh(mesh.GetEntityId(), false, collider.cookingOptions);
            collider.sharedMesh = mesh;
            collider.gameObject.SetActive(true);
        }

        void Build(Cell cell, int x, int z)
        {
            heights = cell.heights;
            cell.x = x;
            cell.z = z;
            cell.world = World;
            cell.seed = Seed(World);
            cell.reservationEpoch = LandingSite.ReservationEpoch;
            float lowest = float.MaxValue, highest = float.MinValue;
            for (int j = 0; j < Padded; j++)
            for (int i = 0; i < Padded; i++)
            {
                double east = x * (double)Side + (i - 1) * Spacing;
                double north = z * (double)Side + (j - 1) * Spacing;
                float y = IntactHeight(east, north);
                heights[j * Padded + i] = y;
                highest = Mathf.Max(highest, y);
                lowest = Mathf.Min(lowest, y);
            }
            // Shallow water shows its bed.
            cell.land = highest >= -ClearWater;
            cell.sunk = !cell.land;
            (cell.lowest, cell.highest) = (lowest, highest);
            Publish(cell);
        }

        // Squares that the volume draws are left out of the terrain mesh. Such
        // a tile needs its own index list even where no crash has marked it.
        bool Pierced(Cell cell)
        {
            if (!dug.Any && cell.holes == 0) return false;
            int holes = 0;
            const int n = Side / Spacing;
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
                if (dug.Published(cell.x * n + i, cell.z * n + j)) holes++;
            bool altered = holes != cell.holes;
            cell.holes = holes;
            if (holes > 0) cell.cuts ??= new float[(Side + 1) * (Side + 1)];
            return altered;
        }

        void Publish(Cell cell)
        {
            heights = cell.heights;
            int x = cell.x, z = cell.z;
            if (cell.land && !(patch.Sample(cell) | Pierced(cell)) && cell.changed && !cell.hollow && !Wreck.Near(x * (double)Side, z * (double)Side, Side))
            {
                // A long skid can pass beside a tile within the event radius.
                // Leave its mesh and collider live when no sample moved. A cabin that
                // was cut out of it has to be filled in once the wreck has moved.
                if (cell.shiftRock) Outcrops(cell);
                cell.changed = cell.shiftRock = false;
                return;
            }
            if (!cell.reserve)
            {
                int slot = AtlasSlot(x, z);
                for (int j = 0; j < Stride; j++)
                for (int i = 0; i < Stride; i++)
                {
                    float floorY = heights[(j + 1) * Padded + i + 1];
                    if (cell.cuts != null)
                    {
                        // This atlas is the bed of the sea. A dry hole is no part of it.
                        float dry = Mathf.Min(floorY, -OpenOcean.Draft + .05f);
                        floorY = Mathf.Max(floorY + ImpactPatch.Delta(cell.cuts, i * Spacing, j * Spacing), dry > -OpenOcean.Draft ? dry : -100);
                    }
                    atlas[slot + j * AtlasSize + i] = new Vector2(floorY,
                        Waterline(x * (double)Side + i * Spacing, z * (double)Side + j * Spacing));
                }
                atlasDirty = recut = true;
            }
            if (!cell.land)
            {
                cell.ready = true;
                return;
            }
            if (!cell.mesh)
            {
                var island = new GameObject("Ocean island") { layer = Sightlines.Landscape };
                island.transform.SetParent(root, false);
                cell.mesh = new Mesh { name = "Island surface" };
                island.AddComponent<MeshFilter>().sharedMesh = cell.mesh;
                cell.renderer = island.AddComponent<MeshRenderer>();
                cell.renderer.sharedMaterial = basalt;
                cell.collider = island.AddComponent<MeshCollider>();
            }
            if (!cell.reserve) cell.cover ??= new Vector4[Stride * Stride];
            // The extra border provides matching normals across independently loaded edges.
            for (int j = 0; j < Stride; j++)
            for (int i = 0; i < Stride; i++)
            {
                int k = j * Stride + i, n = (j + 1) * Padded + i + 1;
                float y = heights[n];
                var normal = new Vector3(heights[n - 1] - heights[n + 1], 2 * Spacing,
                    heights[n - Padded] - heights[n + Padded]).normalized;
                points[k] = new Vector3(i * Spacing, y, j * Spacing);
                normals[k] = normal;
                // Evaluate both sides of a tile edge at the same planetary coordinates.
                if (!cell.reserve && !cell.changed)
                    cell.cover[k] = Habitat.Sample(x * (double)Side + i * Spacing,
                        z * (double)Side + j * Spacing, y, normal).Cover;
                colors[k] = new Color(.57f + normal.y * .35f, .20f + .38f * Mathf.Clamp01(.6f - y), 1);
            }
            Turn(cell.collider, ref cell.mesh, ref cell.spare);
            // Without its old layout. A tile that was dug up keeps channels which intact
            // ground never fills, and their leftovers would throw its corners about.
            cell.mesh.Clear(false);
            cell.hollow = false;
            if (cell.cuts != null) patch.Fill(cell, points, normals, colors, dug);
            else
            {
                cell.mesh.vertices = points;
                cell.mesh.normals = normals;
                cell.mesh.colors32 = colors;
                if (!cell.reserve)
                {
                    cell.mesh.SetUVs(1, cell.cover);
                    // A shader that asks for a channel that is missing gets the cover instead.
                    cell.mesh.SetUVs(2, whole);
                }
                cell.mesh.triangles = indices;
            }
            // Physics takes a collider where it stands when it is switched on. A
            // reused tile would leave a ghost of itself at its last place.
            cell.collider.transform.localPosition =
                new Vector3((x - ringX) * Side - corner.x, 0, (z - ringZ) * Side - corner.y);
            PrepareCollider(cell.mesh, cell.collider);
            cell.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (!cell.changed || cell.shiftRock) Outcrops(cell);
            // The clods of ground that sinks under a hull follow in a frame of their own.
            cell.scatter = cell.changed && cell.calm;
            if (!cell.scatter) Strew(cell);
            // Publish only after the renderer, collider and outcrops are
            // ready. A failed build remains ineligible for flora and retries.
            cell.changed = cell.shiftRock = false;
            cell.ready = true;
        }

        // Use the exact diagonal of the just-built collider for every rock
        // root. The padded rim supports fractures that overhang a cell edge.
        float Ground(float x, float z)
        {
            float u = Mathf.Clamp(x / Spacing + 1, 0, Padded - 1);
            float v = Mathf.Clamp(z / Spacing + 1, 0, Padded - 1);
            int i = Mathf.Min((int)u, Padded - 2), j = Mathf.Min((int)v, Padded - 2);
            return Triangle(heights, j * Padded + i, Padded, u - i, v - j);
        }

        float Surface(float x, float z) => Ground(x, z) + (strewing.cuts == null ? 0 :
            ImpactPatch.Delta(strewing.cuts, Mathf.Clamp(x, 0, Side), Mathf.Clamp(z, 0, Side)));

        void Strew(Cell cell)
        {
            strewing = cell;
            heights = cell.heights;
            cell.scatter = false;
            bool any = !cell.reserve && cell.cuts != null && patch.Strew(cell, Surface);
            if (cell.strewn) cell.strewn.enabled = any;
            if (!any) return;
            if (!cell.strewn)
            {
                var pile = new GameObject("Clods") { layer = Sightlines.Landscape };
                pile.transform.SetParent(cell.collider.transform, false);
                cell.clods = new Mesh { name = "Clods" };
                pile.AddComponent<MeshFilter>().sharedMesh = cell.clods;
                cell.strewn = pile.AddComponent<MeshRenderer>();
                cell.strewn.sharedMaterial = basalt;
            }
            patch.Upload(cell.clods);
        }

        void Outcrops(Cell cell)
        {
            fractures.Clear();
            cell.footprint.Clear();
            cell.stones.Clear();
            var random = new System.Random(unchecked((int)SiteSeed(World, cell.x, cell.z)));
            float Unit() => (float)random.NextDouble();
            var geology = Geology(World);
            var province = Province((cell.x + .5) * Side, (cell.z + .5) * Side);
            // Wind and brine bury all but the most exposed fragments. The
            // walls of volcanic valleys reveal resistant vertical joints.
            bool sediment = province is Landform.SaltFlats or Landform.Dunes;
            bool columns = province is Landform.Calderas or Landform.Rifts;
            bool bedding = province == Landform.Folds;
            bool ejecta = province == Landform.ImpactBasins;
            // Waves undermine shallow slopes. Exposed ledges shed fragments
            // along the regional bedding. Leave smooth terraces clear to land.
            const int vertexBudget = 4500;
            bool desert = World == Ochre && province == Landform.Dunes;
            if (desert)
            {
                cell.rubble ??= new DuneRocks.Rubble();
                cell.rubble.Clear();
                Blocks(cell, random);
                if (GroundLedger.Count > 0) cell.rubble.Sink((x, z) => GroundLedger.Disturbed(cell.x * (double)Side + x, cell.z * (double)Side + z));
                cell.rubble.Upload();
            }
            for (int i = 0; i < 120 && !desert && fractures.Count < vertexBudget; i++)
            {
                float x = Side * Unit(), z = Side * Unit();
                float h = Ground(x, z);
                if (h < -1.3f && !cell.sunk) continue;
                float dx = Ground(x + 1, z) - Ground(x - 1, z);
                float dz = Ground(x, z + 1) - Ground(x, z - 1);
                float grade = .5f * Mathf.Sqrt(dx * dx + dz * dz);
                float shore = 1 - Mathf.Clamp01(Mathf.Abs(h) / 6);
                if (grade > .3f || (grade < .06f && shore < .1f)) continue;
                var p = Point((cell.x * Side + x) / Radius, (cell.z * Side + z) / Radius);
                float joint = Noise(RotateBand(p) * .023f);
                if (joint + .32f * shore + .45f * grade < (sediment ? .98f : .64f)) continue;
                float yaw = Mathf.Atan2(-dx, dz) + (ejecta ? 3.1f : .35f) * (Unit() - .5f);
                float size = .8f + (joint + .21f * shore) * (.85f + 1.66f * Unit());
                if (sediment) size *= .47f;
                float edge = Mathf.Min(Mathf.Min(x, Side - x), Mathf.Min(z, Side - z));
                size = Mathf.Min(size, .66f * (Spacing + edge));
                float rise = size * (1.07f - .57f * geology.z) * (.6f + Unit());
                rise *= columns ? 1.35f : bedding || sediment ? .43f : 1;
                if (!bedding && !sediment && joint > .76f && Unit() < (columns ? .48f : .18f))
                {
                    if (LandingSite.Clear(cell.x * (double)Side + x, cell.z * (double)Side + z, size * 1.23f)) continue;
                    var centre = new Vector3(x, h - rise * .24f, z);
                    // The outer ring plus its basal flare spans 1.91 radii.
                    cell.footprint.Add(new Vector3(x, size * 1.23f, z));
                    int bottom = fractures.Count;
                    fractures.Stack(random, centre, size * .63f, rise * 1.8f, yaw);
                    cell.stones.Add((bottom, fractures.Count, new Vector3(x, h, z)));
                    continue;
                }

                // Split the ledge into a low fan of overlapping beds, with
                // individually grounded fragments along its exposed toe.
                float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw);
                for (int k = 0; k < 4; k++)
                {
                    float along = k == 0 ? 0 : size * (2.7f * Unit() - 1.35f);
                    float down = k == 0 ? 0 : size * (.42f + Unit() * .47f);
                    float px = x + c * along - s * down, pz = z + s * along + c * down;
                    if (px < 0 || px > Side || pz < 0 || pz > Side) continue;
                    float radius = k == 0 ? size : size * (.17f + .41f * Unit());
                    if (LandingSite.Clear(cell.x * (double)Side + px, cell.z * (double)Side + pz, radius * 1.72f)) continue;
                    float height = rise * (k == 0 ? 1 : .2f + .34f * Unit());
                    var basePoint = new Vector3(px, Ground(px, pz) - height * .21f, pz);
                    float breadth = (bedding ? .19f : ejecta ? .65f : .34f) + .33f * Unit();
                    cell.footprint.Add(new Vector3(px, radius * 1.72f, pz));
                    int start = fractures.Count;
                    fractures.Rock(random, basePoint, radius, radius * breadth, height,
                        yaw + .38f * (Unit() - .5f), k == 0 ? 10 : 7);
                    cell.stones.Add((start, fractures.Count, new Vector3(px, Ground(px, pz), pz)));
                }
            }
            if (desert ? cell.rubble.Colliding == 0 : fractures.Count == 0)
            {
                if (cell.rock) cell.rock.gameObject.SetActive(false);
                return;
            }
            if (!cell.rock)
            {
                var rocks = new GameObject("Fractured basalt") { layer = Sightlines.Landscape };
                rocks.transform.SetParent(cell.collider.transform, false);
                cell.outcrops = new Mesh { name = "Exposed beds" };
                rocks.AddComponent<MeshFilter>().sharedMesh = cell.outcrops;
                rocks.AddComponent<MeshRenderer>().sharedMaterial = basalt;
                cell.rock = rocks.AddComponent<MeshCollider>();
            }
            Turn(cell.rock, ref cell.outcrops, ref cell.spareRock);
            // The GPU draws the desert's rocks. Their mesh is only there to stand on.
            cell.rock.GetComponent<MeshRenderer>().enabled = !desert;
            if (desert) cell.rubble.Fill(cell.outcrops);
            else fractures.Fill(cell.outcrops);
            double east = cell.x * (double)Side, north = cell.z * (double)Side;
            if (!desert && ImpactField.Intersects(east - 7, north - 7, east + Side + 7, north + Side + 7))
                patch.Settle(cell);
            if (!desert && GroundLedger.Count > 0) patch.Drop(cell);
            PrepareCollider(cell.outcrops, cell.rock);
        }

        // Hard beds break into ledges where they come out of the wall. Below them lie
        // the blocks that have fallen, half buried, and gravel in long patches.
        void Blocks(Cell cell, System.Random random)
        {
            float Unit() => (float)random.NextDouble();
            double east = cell.x * (double)Side, north = cell.z * (double)Side;
            bool cut = ImpactField.Intersects(east - 7, north - 7, east + Side + 7, north + Side + 7);
            float Floor(float x, float z) => Ground(x, z) + (cut ? ImpactField.Sample(east + x, north + z) : 0);
            // What lay where the ground was turned over went under with it.
            bool Gone(float x, float z) => cut && ImpactField.Intensity(east + x, north + z) > .42f;
            var rubble = cell.rubble;
            bool wall = Ledges(cell, random, Floor);
            var wind = Trade(World);
            float lee = Mathf.Atan2(wind.y, wind.x);
            for (int i = 0; i < 520; i++)
            {
                float x = Side * Unit(), z = Side * Unit(), chance = Unit();
                float dx = (Ground(x + 2, z) - Ground(x - 2, z)) / 4, dz = (Ground(x, z + 2) - Ground(x, z - 2)) / 4;
                float grade = Mathf.Sqrt(dx * dx + dz * dz);
                if (grade > .75f || grade < .10f && chance > .40f) continue;
                var (share, loose) = SandAt(World, east + x, north + z);
                if (share < .5f || loose > .95f && chance > (wall ? .11f : .010f)) continue;
                float size = .20f + 2.5f * Mathf.Pow(Unit(), 4.5f);
                size = Mathf.Min(size, .66f * (Spacing + Mathf.Min(Mathf.Min(x, Side - x), Mathf.Min(z, Side - z))));
                if (LandingSite.Clear(east + x, north + z, size * 1.4f)) continue;
                var half = new Vector3(size * (.85f + .5f * Unit()), size * (.50f + .32f * Unit()), size * (.70f + .3f * Unit()));
                float floor = Floor(x, z), buried = .28f + .34f * Unit();
                var kind = size > 1 ? DuneRocks.Kind.Boulder : size > .34f ? DuneRocks.Kind.Block : DuneRocks.Kind.Stone;
                bool gone = Gone(x, z);
                if (size > .3f && !gone) cell.footprint.Add(new Vector3(x, size * 1.4f, z));
                // On a slope a block settles flat against it, its short side uphill.
                float turn = grade > .10f ? Mathf.Atan2(-dx, dz) + .7f * (Unit() - .5f) : 6.28f * Unit();
                rubble.Add(kind, new Vector3(x, floor + half.y * (1 - 2 * buried), z), half, turn,
                    .4f * (Unit() - .5f) - (grade > .10f ? Mathf.Atan(grade) : 0),
                    random.Next(1000), 90 * Unit(), 90 + 400 * size, size > .3f, gone);
                if (size > .55f && loose > .5f)
                    rubble.Add(DuneRocks.Kind.Drift, new Vector3(x, floor, z),
                        new Vector3(size, half.y * (.12f + .14f * Unit()), size * .95f), lee + .2f * (Unit() - .5f), 0, 0, 0, 1000, false, gone);
            }
            for (int i = 0; i < 90; i++)
            {
                float x = Side * Unit(), z = Side * Unit();
                float grade = Mathf.Max(Mathf.Abs(Ground(x + 2, z) - Ground(x - 2, z)), Mathf.Abs(Ground(x, z + 2) - Ground(x, z - 2))) / 4;
                if (grade > .30f) continue;
                var (share, loose) = SandAt(World, east + x, north + z);
                if (share < .5f || loose > .95f && Unit() > .42f) continue;
                int stones = 5 + (int)(26 * Unit() * Unit());
                float spread = 1.2f + 5 * Unit();
                for (int k = 0; k < stones; k++)
                {
                    float a = spread * (Unit() + Unit() + Unit() - 1.5f) * 2.4f, b = spread * (Unit() + Unit() - 1);
                    float px = x + wind.x * a - wind.y * b, pz = z + wind.y * a + wind.x * b;
                    if (px < 0 || pz < 0 || px > Side || pz > Side) continue;
                    float size = .022f + .15f * Mathf.Pow(Unit(), 3.2f);
                    var half = new Vector3(size * (.9f + .7f * Unit()), size * (.45f + .35f * Unit()), size);
                    rubble.Add(DuneRocks.Kind.Stone, new Vector3(px, Floor(px, pz) + half.y * (.1f + .5f * Unit()), pz), half,
                        6.28f * Unit(), .6f * (Unit() - .5f), random.Next(1000), 90 * Unit(),
                        Mathf.Min(DuneRocks.StoneReach, 10 + 650 * size), false, Gone(px, pz));
                }
            }
        }

        const int Contour = Side / Spacing + 1;
        readonly float[] beds = new float[Contour * Contour];

        // Follow the rim of each hard bed and three courses in its face across the
        // squares of the tile. Every crossing carries one length of ledge.
        bool Ledges(Cell cell, System.Random random, System.Func<float, float, float> floor)
        {
            float Unit() => (float)random.NextDouble();
            double east = cell.x * (double)Side, north = cell.z * (double)Side;
            bool rock = false;
            for (int j = 0; j <= 8 && !rock; j++)
            for (int i = 0; i <= 8 && !rock; i++) rock = !float.IsNaN(BedAt(east + 16 * i, north + 16 * j));
            if (!rock) return false;
            for (int j = 0; j < Contour; j++)
            for (int i = 0; i < Contour; i++) beds[j * Contour + i] = BedAt(east + i * Spacing, north + j * Spacing);
            for (int j = 0; j < Contour - 1; j++)
            for (int i = 0; i < Contour - 1; i++)
            {
                int n = j * Contour + i;
                float a = beds[n], b = beds[n + 1], c = beds[n + Contour], d = beds[n + Contour + 1];
                float least = Mathf.Min(Mathf.Min(a, b), Mathf.Min(c, d)), most = Mathf.Max(Mathf.Max(a, b), Mathf.Max(c, d));
                if (float.IsNaN(a + b + c + d) || most <= least) continue;
                for (int bed = Mathf.FloorToInt(least); bed <= Mathf.FloorToInt(most); bed++)
                {
                    float end = ShelfEnd(Seed(World), bed);
                    if (end == 0) continue;
                    for (int course = 0; course < 3; course++)
                    {
                        float level = bed + .97f - .27f * course;
                        if (level <= least || level >= most || Unit() < .05f) continue;
                        // Where the level meets the sides of the square.
                        Vector2 from = default, to = default;
                        int met = 0;
                        void Cross(float p, float q, float px, float pz, float qx, float qz)
                        {
                            if (p < level == q < level) return;
                            float t = (level - p) / (q - p);
                            var at = new Vector2(Mathf.Lerp(px, qx, t), Mathf.Lerp(pz, qz, t));
                            if (met++ == 0) from = at; else to = at;
                        }
                        Cross(a, b, 0, 0, 1, 0);
                        Cross(b, d, 1, 0, 1, 1);
                        Cross(c, d, 0, 1, 1, 1);
                        Cross(a, c, 0, 0, 0, 1);
                        if (met < 2) continue;
                        var fall = -new Vector2(b + d - a - c, c + d - a - b).normalized;
                        float proud = 1.2f + 1.0f * Unit();
                        var middle = new Vector2(i, j) * Spacing + (from + to) * (.5f * Spacing);
                        if (SandAt(World, east + middle.x, north + middle.y).loose > .35f) continue;
                        float thick = 3.1f + 1.5f * Unit(), top = floor(middle.x, middle.y) + .2f + .5f * Unit();
                        // Reach the ground where that falls away in front.
                        thick = Mathf.Clamp(top - floor(middle.x + fall.x * (proud + 1), middle.y + fall.y * (proud + 1)) + .5f, thick, 8);
                        var root = new Vector3(middle.x + fall.x * proud, top, middle.y + fall.y * proud);
                        bool gone = ImpactField.Count > 0 && ImpactField.Intensity(east + middle.x, north + middle.y) > .42f;
                        if (!gone) cell.footprint.Add(new Vector3(middle.x, 2.5f, middle.y));
                        cell.rubble.Add(DuneRocks.Kind.Ledge, root, new Vector3((to - from).magnitude * Spacing + 2.2f, thick, 5.5f + 1.5f * Unit()),
                            Mathf.Atan2(-fall.x, fall.y) + .10f * (Unit() - .5f), 0, random.Next(1000), 2.4f * (Unit() - .5f), 1000, true, gone);
                    }
                }
            }
            return true;
        }

        public void Dispose()
        {
            ImpactField.Changed -= OnCrash;
            GroundLedger.Moved -= OnImpact;
            GroundLedger.Published -= OnDug;
            region.Dispose();
            dunes.Dispose();
            crests.Dispose();
            rocks.Dispose();
            skin.Dispose();
            dug.Dispose();
            if (FloorProbe == Probe) FloorProbe = null;
            if (RockProbe == Overlaps) RockProbe = null;
            if (RockSurvey == Rocks) RockSurvey = null;
            if (CoastProbe == Coastline) CoastProbe = null;
            Shader.SetGlobalTexture(FloorAtlas, null);
            Shader.SetGlobalTexture(CoastAtlas, null);
            Shader.SetGlobalVector(FloorOrigin, Vector4.zero);
            Shader.SetGlobalFloat(Coverage, 0);
            Object.Destroy(floor);
            Object.Destroy(shore);
            Object.Destroy(basalt);
            foreach (var group in new[] { cells, parked })
            foreach (var cell in group)
            {
                if (cell == null) continue;
                cell.rubble?.Dispose();
                if (cell.mesh) Object.Destroy(cell.mesh);
                if (cell.outcrops) Object.Destroy(cell.outcrops);
                if (cell.spare) Object.Destroy(cell.spare);
                if (cell.spareRock) Object.Destroy(cell.spareRock);
                if (cell.clods) Object.Destroy(cell.clods);
            }
            if (root) Object.Destroy(root.gameObject);
        }
    }
}
