using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Reserved for stellar destruction. A mechanical failure leaves the
    // vessel, its damaged panels and cabin colliders in the ship frame.
    public sealed class Wreckage : MonoBehaviour
    {
        readonly List<(Rigidbody body, float buoyancy, float draft)> bodies = new();
        readonly List<Mesh> fragments = new();
        Vector3 gravity;
        float elapsed;
        bool broken, offshore;
        public int Count => bodies.Count;

        internal void Disintegrate(Expedition game, Vector3 point, Vector3 normal)
        {
            if (broken || !game || !game.damage || !Application.isPlaying) return;
            var hull = game.damage.skin ? game.damage.skin.transform : null;
            if (!game.Model && !hull) return;
            broken = true;
            if (!float.IsFinite(point.sqrMagnitude)) point = Vector3.zero;
            if (!float.IsFinite(normal.sqrMagnitude) || normal.sqrMagnitude < .0001f) normal = Vector3.up;
            normal.Normalize();
            var inverse = Quaternion.Inverse(game.Rotation);
            offshore = !game.InOrbit && game.WaterSite;
            gravity = game.InOrbit ? Vector3.zero : inverse * Orbit.Pull(game.Latitude,game.SurfaceAngle,game.Altitude);
            var drift = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(inverse * game.Local.Velocity, normal), 8);
            if (hull && hull.TryGetComponent<LandingGear>(out var gear)) gear.enabled = false;

            // New renderers contain only snapshots of the current visual meshes.
            // The live flight scripts and scene lighting stay on their original roots.
            var groups = new Dictionary<string, List<MeshRenderer>>();
            void Carry(string id, MeshRenderer source, Mesh mesh, Material[] paint)
            {
                if (!groups.TryGetValue(id, out var group)) groups[id] = group = new();
                var part = new GameObject(source.name);
                var pose = source.transform;
                part.transform.SetPositionAndRotation(pose.position, pose.rotation);
                part.transform.localScale = pose.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = paint;
                renderer.shadowCastingMode = source.shadowCastingMode;
                group.Add(renderer);
            }

            if (game.Model)
                BreakModel(game.Model, Carry);
            else
                BreakSurveyor();

            void BreakSurveyor()
            {
                // The bind transform is common to all FBX meshes. Split the four
                // engines in that frame, then apply the actual hover articulation.
                var rest = hull.Find("Gear");
                var bind = rest ? rest.localToWorldMatrix : hull.localToWorldMatrix;
                foreach (var source in hull.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!source.enabled || !source.TryGetComponent<MeshFilter>(out var filter)) continue;
                    var mesh = ShipDetail.PhysicalMesh(filter);
                    if (!mesh) continue;
                    string id = source.name;
                    bool drive = id is "VectorDrive" or "Nozzles";
                    if (drive || id == "Hull" || id is "WindowFront" or "WindowSide")
                    {
                        if (!mesh.isReadable)
                        {
                            Debug.LogError($"Cannot break {id}. Enable Read/Write for Hull.fbx in Shipyard.", this);
                            if (id != "Hull") Carry(id, source, mesh, source.sharedMaterials);
                            continue;
                        }
                        var cut = new Cut(mesh, source.sharedMaterials, drive ? bind : source.localToWorldMatrix);
                        cut.Divide(id, (key, piece, paint) =>
                        {
                            fragments.Add(piece);
                            Carry(key, source, piece, paint);
                        });
                    }
                    else
                    {
                        if (id.StartsWith("Gear", StringComparison.Ordinal) && id.Length > 6) id = id.Substring(0, 6);
                        Carry(id, source, mesh, source.sharedMaterials);
                    }
                }

                // Cabin.fbx has CPU reads disabled. Salvage individual furnishings,
                // leaving out the continuous floor/roof and procedural cockpit UI.
                if (game.avionics)
                    foreach (var source in game.avionics.GetComponentsInChildren<MeshRenderer>())
                    {
                        if (!source.enabled || !source.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                        string id = Furniture(source.name);
                        if (id != null) Carry(id, source, ShipDetail.PhysicalMesh(filter), source.sharedMaterials);
                    }
            }

            // Weather may toggle the original accessories again later this frame.
            // forceRenderingOff prevents static geometry and live jets resurfacing.
            var rain = game.weather ? game.weather.shower : null;
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
                if (!renderer.transform.IsChildOf(game.transform) && (!rain || renderer.transform != rain.transform))
                    renderer.forceRenderingOff = true;
            foreach (var light in GetComponentsInChildren<Light>(true))
                if (light.type != LightType.Directional && !light.transform.IsChildOf(game.transform)) light.enabled = false;
            foreach (var collider in GetComponentsInChildren<Collider>(true))
                if (!collider.transform.IsChildOf(game.transform)) collider.enabled = false;

            var pilot = game.GetComponent<CharacterController>();
            var random = new System.Random(41837);
            float Noise() => (float)random.NextDouble() * 2 - 1;
            var colliders = new List<BoxCollider>();
            foreach (var entry in groups)
            {
                var parts = entry.Value;
                var bounds = parts[0].bounds;
                for (int i = 1; i < parts.Count; i++) bounds.Encapsulate(parts[i].bounds);
                var root = new GameObject("Wreckage " + entry.Key);
                root.transform.position = bounds.center;
                foreach (var part in parts) part.transform.SetParent(root.transform, true);
                var body = root.AddComponent<Rigidbody>();
                var box = root.AddComponent<BoxCollider>();
                box.size = Vector3.Max(bounds.size * .86f, Vector3.one * .055f);
                if (pilot && pilot.enabled) Physics.IgnoreCollision(box, pilot);
                // Neighbouring fragments start nested, particularly in the cabin.
                // Avoid a solver explosion while retaining collisions with the site.
                foreach (var other in colliders)
                    if (other.bounds.Intersects(bounds)) Physics.IgnoreCollision(box, other);
                colliders.Add(box);
                body.useGravity = false;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.maxDepenetrationVelocity = 3;
                var size = bounds.size;
                float area = size.x * size.y + size.x * size.z + size.y * size.z;
                body.mass = entry.Key.StartsWith("Drive", StringComparison.Ordinal) ? 380 :
                    Mathf.Clamp(area * 14, .4f, 520);
                // Most torn panels flood. Only part of the collision envelope
                // displaces water, with dense drive machinery sinking first.
                float displacement = 1000 * .12f * box.size.x * box.size.y * box.size.z;
                bodies.Add((body, Mathf.Min(2.2f, displacement / body.mass), Mathf.Max(.11f, .46f * box.size.y)));
                var offset = bounds.center - point;
                float exposure = 1 / (1 + .14f * offset.magnitude);
                float impulse = 3.8f * exposure * Mathf.Clamp(Mathf.Sqrt(95 / body.mass), .68f, 2);
                var spray = new Vector3(Noise(), Noise(), Noise());
                var radial = bounds.center - new Vector3(0, 1.15f, -.7f);
                radial.z *= .35f;
                var direction = (radial.normalized + .52f * offset.normalized + spray * .63f).normalized;
                body.linearVelocity = drift + direction * impulse + normal * (1.9f + .27f * impulse);
                body.angularVelocity = new Vector3(Noise(), Noise(), Noise()) * Mathf.Min(7, impulse * .69f);
            }
        }

        // ShipPack batches distant parts by finish. Split wide batches across
        // six bays, port/starboard and upper/lower, at most 24 bodies per ship.
        void BreakModel(KestrelModel model, Action<string, MeshRenderer, Mesh, Material[]> carry)
        {
            float bay = model.Type.Size.z / 6;
            int Region(Vector3 p) =>
                4 * Mathf.Clamp(Mathf.FloorToInt(p.z / bay + 3), 0, 5) +
                (p.x > 0 ? 1 : 0) + (p.y > 1 ? 2 : 0);

            foreach (var source in model.GetComponentsInChildren<MeshRenderer>())
            {
                if (!source.enabled || source.forceRenderingOff || !source.TryGetComponent<MeshFilter>(out var filter)) continue;
                var mesh = filter.sharedMesh;
                if (!mesh || mesh.vertexCount == 0) continue;
                var paint = source.sharedMaterials;
                if (paint.Length == 0) continue;
                var bounds = source.bounds;
                // Damaged plating can already have discarded its CPU copy.
                if (!mesh.isReadable || mesh.subMeshCount > paint.Length || bounds.size.sqrMagnitude <= bay * bay)
                {
                    carry("Hull " + Region(bounds.center), source, mesh, paint);
                    continue;
                }
                var cut = new Cut(mesh, paint, source.localToWorldMatrix);
                cut.Divide("Hull", (key, piece, materials) =>
                {
                    fragments.Add(piece);
                    carry(key, source, piece, materials);
                }, Region);
            }
        }

        static string Furniture(string name)
        {
            if (name.StartsWith("SternLocker", StringComparison.Ordinal)) return "AftLockers";
            if (name.StartsWith("BunkDrawer", StringComparison.Ordinal)) return "Berth";
            if (name.StartsWith("BridgeDrawer", StringComparison.Ordinal)) return "FlightDeck";
            if (name.StartsWith("GalleyDrawer", StringComparison.Ordinal)) return "Galley";
            if (name.StartsWith("WetPanel", StringComparison.Ordinal)) return "Shower";
            return name switch
            {
                "FlightDeck" or "PilotSeat" or "AftLockers" or "Galley" or "Berth" or "WindowDesk" or
                    "Head" or "GalleyRack" or "Stow" => name,
                "Engineering" or "DriveIsolator" => "Engineering",
                "BobbleHelmet" or "BobbleSuit" => "Mascot",
                "ShowerValve" or "ShowerHeat" or "ToiletLid" or "FlushButton" => "Head",
                _ => null
            };
        }

        void FixedUpdate()
        {
            if (!broken || elapsed >= 4) return;
            // Weather.Simulate can still run on the final flight frame.
            // Clear the thrust field after that final flight update.
            if (elapsed == 0 && TryGetComponent<EngineWash>(out var exhaust)) exhaust.enabled = false;
            elapsed += Time.fixedDeltaTime;
            // Weather publishes the same banked water plane used by the glass.
            Vector4 surface = offshore ? Shader.GetGlobalVector("_WaterPlane") : Vector4.zero;
            Vector3 up = surface;
            foreach (var (body, buoyancy, draft) in bodies)
            {
                if (!body) continue;
                if (elapsed >= 4) { body.isKinematic = true; continue; }
                if (body.IsSleeping()) continue;
                var acceleration = gravity;
                if (offshore)
                {
                    float depth = -Vector3.Dot(up, body.worldCenterOfMass) - surface.w;
                    float wet = Mathf.InverseLerp(-draft, draft, depth);
                    acceleration += wet * (up * (gravity.magnitude * buoyancy) - 3.5f * body.linearVelocity);
                    body.angularDamping = .05f + 2.3f * wet;
                }
                body.AddForce(acceleration, ForceMode.Acceleration);
            }
        }

        void OnDestroy()
        {
            foreach (var part in bodies) if (part.body) Destroy(part.body.gameObject);
            foreach (var mesh in fragments) if (mesh) Destroy(mesh);
        }

        sealed class Cut
        {
            readonly List<Vector3> points = new(), normals = new();
            readonly List<Vector4> tangents = new();
            readonly List<Vector2> uv = new();
            readonly List<Vector4> wear = new();
            readonly Mesh mesh;
            readonly Material[] materials;
            readonly Matrix4x4 frame;
            readonly Dictionary<(int, int), int> edges = new();
            readonly Dictionary<int, List<int>[]> pieces = new();

            public Cut(Mesh mesh, Material[] materials, Matrix4x4 frame)
            {
                this.mesh = mesh;
                this.materials = materials;
                this.frame = frame;
                mesh.GetVertices(points);
                mesh.GetNormals(normals);
                mesh.GetTangents(tangents);
                mesh.GetUVs(0, uv);
                if (mesh.HasVertexAttribute(VertexAttribute.TexCoord5)) mesh.GetUVs(5, wear);
            }

            public void Divide(string id, Action<string, Mesh, Material[]> emit, Func<Vector3, int> regionOf = null)
            {
                bool drive = id is "VectorDrive" or "Nozzles";
                bool window = id is "WindowSide" or "WindowFront";
                // The FBX may store centimetres with a compensating import scale.
                float limit = (window ? .19f : 1.9f) / frame.MultiplyVector(Vector3.right).sqrMagnitude;
                int Region(Vector3 p)
                {
                    if (regionOf != null) return regionOf(p);
                    if (drive)
                    {
                        const float split = (DriveLayout.Inner + DriveLayout.Outer) * .5f;
                        return (p.x > 0 ? 1 : 0) + (Mathf.Abs(p.x) > split ? 2 : 0);
                    }
                    if (window)
                    {
                        float u = id == "WindowSide" ? p.z + .8f : p.x;
                        return Mathf.FloorToInt((u + .21f * p.y) / .84f) * 2 + (p.y > 1.62f + .13f * u ? 1 : 0);
                    }
                    // Oblique, alternating seams across seven pressure hull bays.
                    int bay = Mathf.Clamp(Mathf.FloorToInt((p.z + 7.8f + .21f * p.x - .23f * p.y) / 2.19f), 0, 6);
                    float skew = (bay & 1) == 0 ? .24f : -.24f;
                    return bay * 4 + (p.x > skew * (p.y - 1) ? 1 : 0) + (p.y > 1.15f + skew * p.x ? 2 : 0);
                }
                void Triangle(int slot, int a, int b, int c, int depth)
                {
                    if (regionOf == null && !drive && depth < 12)
                    {
                        // Split sparse deck and glazing polygons so a single triangle
                        // cannot drag half a wall along with its fragment.
                        float ab = (points[a] - points[b]).sqrMagnitude;
                        float bc = (points[b] - points[c]).sqrMagnitude;
                        float ca = (points[c] - points[a]).sqrMagnitude;
                        if (ab > limit || bc > limit || ca > limit)
                        {
                            if (bc > ab && bc >= ca) (a, b, c) = (b, c, a);
                            else if (ca > ab) (a, b, c) = (c, a, b);
                            int m = Midpoint(a, b);
                            Triangle(slot, a, m, c, depth + 1);
                            Triangle(slot, m, b, c, depth + 1);
                            return;
                        }
                    }
                    int region = Region(frame.MultiplyPoint3x4((points[a] + points[b] + points[c]) / 3));
                    if (!pieces.TryGetValue(region, out var slots)) pieces[region] = slots = new List<int>[materials.Length];
                    var indices = slots[slot] ??= new List<int>();
                    indices.Add(a);
                    indices.Add(b);
                    indices.Add(c);
                }
                var triangles = new List<int>();
                for (int slot = 0; slot < mesh.subMeshCount; slot++)
                {
                    mesh.GetTriangles(triangles, slot);
                    for (int j = 0; j < triangles.Count; j += 3)
                        Triangle(slot, triangles[j], triangles[j + 1], triangles[j + 2], 0);
                }

                // A single sparse remap is reused by every piece. Only seam
                // vertices appear in more than one uploaded vertex buffer.
                int[] index = new int[points.Count];
                var used = new List<int>();
                var vertices = new List<Vector3>();
                var ns = new List<Vector3>();
                var ts = new List<Vector4>();
                var tex = new List<Vector2>();
                var worn = new List<Vector4>();
                var paint = new List<Material>();
                foreach (var piece in pieces)
                {
                    foreach (int v in used) index[v] = 0;
                    used.Clear();
                    vertices.Clear();
                    ns.Clear();
                    ts.Clear();
                    tex.Clear();
                    worn.Clear();
                    paint.Clear();
                    var slots = piece.Value;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        var ids = slots[i];
                        if (ids == null) continue;
                        paint.Add(materials[i]);
                        for (int j = 0; j < ids.Count; j++)
                        {
                            int k = ids[j];
                            if (index[k] == 0)
                            {
                                used.Add(k);
                                index[k] = used.Count;
                                vertices.Add(points[k]);
                                if (normals.Count > 0) ns.Add(normals[k]);
                                if (tangents.Count > 0) ts.Add(tangents[k]);
                                if (uv.Count > 0) tex.Add(uv[k]);
                                if (wear.Count > 0) worn.Add(wear[k]);
                            }
                            ids[j] = index[k] - 1;
                        }
                    }
                    string key = (drive ? "Drive" : id) + " " + piece.Key;
                    var chunk = new Mesh { name = key };
                    if (vertices.Count > 65535) chunk.indexFormat = IndexFormat.UInt32;
                    chunk.SetVertices(vertices);
                    if (ns.Count > 0) chunk.SetNormals(ns);
                    if (ts.Count > 0) chunk.SetTangents(ts);
                    if (tex.Count > 0) chunk.SetUVs(0, tex);
                    if (wear.Count > 0) chunk.SetUVs(5, worn);
                    chunk.subMeshCount = paint.Count;
                    int sub = 0;
                    foreach (var ids in slots) if (ids != null) chunk.SetTriangles(ids, sub++, false);
                    chunk.RecalculateBounds();
                    chunk.UploadMeshData(true);
                    emit(key, chunk, paint.ToArray());
                }
            }

            int Midpoint(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (edges.TryGetValue(key, out int index)) return index;
                index = points.Count;
                edges.Add(key, index);
                points.Add((points[a] + points[b]) * .5f);
                if (normals.Count > 0) normals.Add((normals[a] + normals[b]).normalized);
                if (tangents.Count > 0) tangents.Add(Vector4.Lerp(tangents[a], tangents[b], .5f));
                if (wear.Count > 0) wear.Add(Vector4.Lerp(wear[a], wear[b], .5f));
                if (uv.Count > 0) uv.Add((uv[a] + uv[b]) * .5f);
                return index;
            }
        }
    }
}
