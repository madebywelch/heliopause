using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Glazing, hatch, lights and suspension have independent geometry. Only
    // fixed cladding participates in the shared deformation and tear profile.
    public sealed class DentableHull : MonoBehaviour
    {
        MeshFilter skin;
        Mesh original, damaged;
        Panel panel;
        PressureVent vent;
        readonly List<Sheet> sheets=new();
        Material exposed,lining;
        internal Vector3? ContactPoint { get; private set; }

        // Kestrel exports one mesh per finish. Keep untouched plating shared
        // and allocate a writable panel only at the location of an impact.
        sealed class Sheet
        {
            internal MeshFilter Filter;
            internal MeshRenderer Renderer;
            internal Mesh Original, Bent;
            internal Material Finish;
            internal Panel Panel;
            internal bool Shell;
        }

        bool sounder;
        internal void Bind(KestrelModel model,Dictionary<KestrelModel.Part,MeshRenderer> copies=null)
        {
            sheets.Clear();
            sounder=model.IsSounder;
            foreach(var part in model.Parts)
            {
                if(part.Material=="K / gunmetal") exposed=part.Renderer.sharedMaterial;
                if(part.Material=="K / rubber") lining=part.Renderer.sharedMaterial;
                if(part.Path is not ("Kestrel/Upper aeroshell" or "Kestrel/Lower monocoque")) continue;
                if(!KestrelLiner.Plating(part)) continue;
                bool shell=part.Name.StartsWith("Lower shell",StringComparison.Ordinal) ||
                    part.Name.StartsWith("Crown fairing",StringComparison.Ordinal) ||
                    part.Name.StartsWith("Topsides",StringComparison.Ordinal) ||
                    part.Name.StartsWith("Lift well / aperture",StringComparison.Ordinal);
                var renderer=part.Renderer;
                if(copies!=null && !copies.TryGetValue(part,out renderer)) continue;
                sheets.Add(new Sheet { Filter=renderer.GetComponent<MeshFilter>(),
                    Renderer=renderer, Original=part.Mesh, Finish=renderer.sharedMaterial, Shell=shell });
            }
        }

        bool DentSheets(Vector3 point,Vector3 inward,float force,bool rupture,out Vector3 breachPoint)
        {
            breachPoint=point;
            float nearest=float.PositiveInfinity,opening=float.PositiveInfinity;
            float radius=.36f+1.02f*force;
            foreach(var sheet in sheets)
            {
                if(!sheet.Filter || !sheet.Renderer.enabled || !sheet.Filter.gameObject.activeInHierarchy) continue;
                var mesh=sheet.Original;
                if(mesh.bounds.SqrDistance(point)>radius*radius) continue;
                var surface=sheet.Panel??=new Panel(sheet.Filter,mesh,true,sounder);
                if(!surface.Strike(point,inward,force,rupture,out var hole)) continue;
                if(!sheet.Bent)
                {
                    var bounds=mesh.bounds;
                    bounds.Expand(.72f);
                    sheet.Bent=new Mesh { name=mesh.name+" dent", indexFormat=IndexFormat.UInt32, bounds=bounds };
                    sheet.Bent.MarkDynamic();
                    sheet.Renderer.sharedMaterials=new[] { sheet.Finish, exposed, lining };
                }
                surface.Upload(sheet.Bent);
                sheet.Filter.sharedMesh=sheet.Bent;
                if(surface.Nearest<nearest)
                {
                    nearest=surface.Nearest;
                    ContactPoint=surface.Contact;
                }
                if(!sheet.Shell || !hole.HasValue) continue;
                float distance=(hole.Value-point).sqrMagnitude;
                if(distance<opening) { opening=distance; breachPoint=hole.Value; }
            }
            return float.IsFinite(opening);
        }

        void Start()
        {
            if (sheets.Count==0 && panel == null) Prepare();
            vent = new PressureVent(GetComponentInParent<HullDamage>());
        }

        // Cache the readable, full-detail surface before flight. Keep the
        // original asset bound until damage actually moves a vertex.
        bool Prepare()
        {
            var hull = transform.Find("Hull");
            if (!hull || !hull.TryGetComponent(out skin) || !skin.sharedMesh)
            {
                Debug.LogError("Hull.fbx requires a readable Hull mesh. Rebuild the scene with Shipyard.", this);
                return false;
            }
            original = ShipDetail.PhysicalMesh(skin);
            if (!original.isReadable)
            {
                Debug.LogError("Enable Read/Write on Hull.fbx in Shipyard.", this);
                return false;
            }
            panel = new Panel(skin, original);
            var bounds = original.bounds;
            bounds.Expand(.72f * panel.Units);
            damaged = new Mesh { name = "Deformed hull", indexFormat = IndexFormat.UInt32, bounds = bounds };
            damaged.MarkDynamic();
            panel.Upload(damaged);
            return true;
        }

        public void Dent(Vector3 worldPoint, Vector3 inwardNormal, float severity, bool rupture=false) =>
            Dent(worldPoint,inwardNormal,severity,rupture,out _);

        public bool Dent(Vector3 worldPoint, Vector3 inwardNormal, float severity, bool rupture, out Vector3 breachPoint)
        {
            breachPoint=worldPoint;
            ContactPoint=null;
            if (!Application.isPlaying || !float.IsFinite(severity) || severity <= 0 ||
                !float.IsFinite(worldPoint.sqrMagnitude) || !float.IsFinite(inwardNormal.sqrMagnitude) ||
                inwardNormal.sqrMagnitude < .000001f) return false;
            if(sheets.Count>0) return DentSheets(worldPoint,inwardNormal.normalized,Mathf.Clamp01(severity),rupture,out breachPoint);
            if(panel==null && !Prepare()) return false;

            var hit = skin.transform.InverseTransformPoint(worldPoint);
            var inward = skin.transform.InverseTransformDirection(inwardNormal).normalized;
            if (!panel.Strike(hit, inward, Mathf.Clamp01(severity),rupture,out var hole)) return false;

            panel.Upload(damaged);
            skin.sharedMesh = damaged;
            if(float.IsFinite(panel.Nearest)) ContactPoint=skin.transform.TransformPoint(panel.Contact);
            if (!hole.HasValue) return false;
            breachPoint = skin.transform.TransformPoint(hole.Value);
            return true;
        }

        // Runoff travels over the original triangle chart. Move the visible
        // drops onto the corresponding folds of the damaged skin.
        internal Vector3 WetSurface(Vector3 point)
        {
            if(sheets.Count>0)
            {
                Vector3 shift=Vector3.zero;
                foreach(var sheet in sheets)
                {
                    if(!sheet.Bent || sheet.Original.bounds.SqrDistance(point)>1.91f) continue;
                    var v=sheet.Panel.Displacement(point);
                    if(v.sqrMagnitude>shift.sqrMagnitude) shift=v;
                }
                return point+shift;
            }
            if (panel == null || !panel.Changed) return point;
            var pose = skin.transform;
            var offset = panel.Displacement(pose.InverseTransformPoint(point));
            return point + pose.TransformVector(offset);
        }

        public void RestoreHull()
        {
            if(sheets.Count>0) { Release(); return; }
            if (panel == null || !panel.Changed) return;
            Release();
            Prepare();
        }

        void Release()
        {
            ContactPoint=null;
            foreach(var sheet in sheets)
            {
                sheet.Panel=null;
                if(!sheet.Bent) continue;
                if(sheet.Filter) sheet.Filter.sharedMesh=sheet.Original;
                if(sheet.Renderer) sheet.Renderer.sharedMaterials=new[] { sheet.Finish };
                Destroy(sheet.Bent);
                sheet.Bent=null;
            }
            if (skin && damaged && skin.sharedMesh == damaged) skin.sharedMesh = original;
            if (damaged) Destroy(damaged);
            damaged = null;
            panel = null;
        }

        void LateUpdate() => vent?.Draw();

        void OnDestroy()
        {
            vent?.Dispose();
            Release();
        }

        sealed class Panel
        {
            readonly List<Vector3> rest = new(), vertices = new(), normals = new();
            readonly List<Vector4> tangents = new();
            readonly List<Vector2> uv = new();
            readonly List<int>[] indices;
            readonly Dictionary<(int, int), int> midpoints;
            readonly Matrix4x4 toShip;
            readonly float units;
            public float Units => units;
            readonly int reserve;
            readonly bool separate,sounder;
            public Vector3 Contact {get; private set;}
            public float Nearest {get; private set;}
            readonly bool[] painted,lamps,rigid;
            readonly int alloy, black;
            readonly List<int> lining = new();
            readonly Dictionary<int,int> recess = new();
            readonly HashSet<(int a,int b)> rim = new();
            Vector3 center, direction;
            float radius, depth, edgeSquared;
            readonly List<(Vector3 center, Vector3 direction, float radius, float depth)> dents = new();

            public bool Changed => dents.Count > 0;
            const int Batch = 48;
            const int TriBatch = Batch * 3;
            readonly List<Region> points = new();
            List<Region>[] faces;
            bool[] dirty;
            int priorVertexCount, firstChange, lastChange;

            // Imported triangles are clustered by component. Index consecutive
            // ranges so refinement and paint removal can skip distant hardware
            // without reordering any of the authored vertices or material slots.
            struct Region
            {
                Vector3 lo, hi;
                public Region(Vector3 p) { lo = hi = p; }
                public void Include(Vector3 p)
                {
                    lo = Vector3.Min(lo,p);
                    hi = Vector3.Max(hi,p);
                }
                public bool Overlaps(Vector3 p,float r) =>
                    p.x+r >= lo.x && p.x-r <= hi.x && p.y+r >= lo.y && p.y-r <= hi.y &&
                    p.z+r >= lo.z && p.z-r <= hi.z;
            }

            public Panel(MeshFilter skin, Mesh mesh,bool separate=false,bool sounder=false)
            {
                this.sounder=sounder;
                this.separate=separate;
                midpoints=new(separate?512:16384);
                reserve=separate?1024:32768;
                // Kestrel vertices are already in ship metres. Hull.fbx has a half-turn on the root.
                toShip = separate ? Matrix4x4.identity : Matrix4x4.Rotate(Quaternion.Euler(0,180,0)) *
                    skin.transform.parent.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                units = 1 / toShip.MultiplyVector(Vector3.right).magnitude;
                rest.Capacity = vertices.Capacity = normals.Capacity = mesh.vertexCount + reserve;
                tangents.Capacity = uv.Capacity = rest.Capacity;
                mesh.GetVertices(rest);
                vertices.AddRange(rest);
                mesh.GetNormals(normals);
                mesh.GetTangents(tangents);
                mesh.GetUVs(0, uv);
                indices = new List<int>[separate?3:mesh.subMeshCount];
                painted = new bool[indices.Length];
                lamps=new bool[indices.Length];
                var materials = skin.GetComponent<MeshRenderer>().sharedMaterials;
                alloy = separate ? 1 : Array.FindIndex(materials, m => m && m.name == "HullAlloy");
                black = separate ? 2 : Array.FindIndex(materials, m => m && m.name == "HullBlack");
                for (int i = 0; i < indices.Length; i++)
                {
                    if(separate && i>0) { indices[i]=new List<int>(reserve); continue; }
                    indices[i] = new List<int>((int)mesh.GetIndexCount(i) + reserve);
                    mesh.GetTriangles(indices[i], i);
                    if(!separate && materials[i] && materials[i].name=="HullLight")
                    {
                        lamps[i]=true;
                        rigid??=new bool[mesh.vertexCount];
                        foreach(var index in indices[i]) rigid[index]=true;
                    }
                    painted[i] = separate || materials[i] && materials[i].name is "HullIvory" or "HullBone" or "HullOrange" or "HullDark";
                }
                IndexSurface();
            }

            void IndexSurface()
            {
                dirty = new bool[indices.Length];
                faces = new List<Region>[indices.Length];
                for (int i = 0; i < indices.Length; i++)
                {
                    faces[i] = new List<Region>(indices[i].Count / TriBatch + 128);
                    Extend(faces[i], indices[i], 0);
                }
                Extend(points,null,0);
            }

            void Extend(List<Region> ranges,List<int> tris,int start)
            {
                int stride = tris == null ? Batch : TriBatch;
                int count = tris == null ? rest.Count : tris.Count;
                for (int n = start / stride; n * stride < count; n++)
                {
                    int i = n * stride;
                    var region = new Region(rest[tris == null ? i : tris[i]]);
                    int limit = Math.Min(count,i + stride);
                    while (++i < limit) region.Include(rest[tris == null ? i : tris[i]]);
                    if (n == ranges.Count) ranges.Add(region);
                    else ranges[n] = region;
                }
            }

            public bool Strike(Vector3 hit, Vector3 inward, float severity,bool rupture,out Vector3? hole)
            {
                hole = null;
                Nearest=float.PositiveInfinity;
                center = hit;
                direction = inward;
                radius = (.36f + 1.02f * severity) * units;
                depth = (.024f + .32f * severity) * units;
                // A smaller bruise must not continually subdivide a larger
                // existing dent. Limit sampling to the dent profile's scale.
                float spacing = .23f * units;
                edgeSquared = spacing * spacing;
                midpoints.Clear();
                int before = rest.Count;
                float surface = float.PositiveInfinity;
                for (int i = 0; i < indices.Length; i++)
                {
                    if(lamps[i]) continue;
                    var tris = indices[i];
                    int count = tris.Count;
                    for (int n = 0; n * TriBatch < count; n++)
                    {
                        if (!faces[i][n].Overlaps(hit,radius)) continue;
                        int limit = Math.Min(count,(n+1)*TriBatch);
                        bool probe = rupture && (painted[i] || i==alloy) && faces[i][n].Overlaps(hit,.36f*units);
                        for (int j = n*TriBatch; j < limit; j += 3)
                        {
                            if (probe) Trace(tris[j],tris[j+1],tris[j+2],ref surface);
                            Refine(tris,j);
                        }
                    }
                    if (tris.Count == count) continue;
                    dirty[i] = true;
                    Extend(faces[i],tris,count);
                }
                if (before != rest.Count) Extend(points,null,before);

                bool moved = false;
                firstChange = priorVertexCount;
                lastChange = rest.Count > priorVertexCount ? rest.Count : 0;
                for (int i = 0; i < rest.Count; i++)
                {
                    if (i % Batch == 0 && !points[i/Batch].Overlaps(hit,radius))
                    {
                        i += Batch-1;
                        continue;
                    }
                    if(rigid!=null && i<rigid.Length && rigid[i]) continue;
                    var point = rest[i];
                    if ((point - hit).sqrMagnitude >= radius * radius) continue;
                    var previous = vertices[i] - point;
                    var delta = Shift(point,previous,center,direction,radius,depth,out var slope);
                    if (delta.sqrMagnitude < 1e-14f) continue;
                    moved = true;
                    firstChange = Math.Min(i,firstChange);
                    lastChange = Math.Max(i+1,lastChange);
                    vertices[i] += delta;
                    float distance=(point-hit).sqrMagnitude;
                    if(distance<Nearest) { Nearest=distance; Contact=vertices[i]; }
                    // Transform the original normal by the inverse transpose
                    // of the bowl's local displacement, preserving hard edges.
                    var n = normals[i];
                    var normal = (n * (1 + Vector3.Dot(direction,slope)) -
                        slope * Vector3.Dot(n,direction)).normalized;
                    if (Vector3.Dot(normal, n) <= 0) continue;
                    normals[i] = normal;
                    if (tangents.Count == 0) continue;
                    var t = tangents[i];
                    var tangent = Vector3.ProjectOnPlane(t, normal).normalized;
                    tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, t.w);
                }
                if ((moved || rupture) && alloy >= 0) hole = ExposeMetal(surface);
                if (recess.Count > 0)
                {
                    foreach (var (a,b) in rim)
                    {
                        lining.Add(a); lining.Add(b); lining.Add(recess[b]);
                        lining.Add(a); lining.Add(recess[b]); lining.Add(recess[a]);
                    }
                    Extend(points,null,rest.Count-recess.Count);
                    lastChange = rest.Count;
                    dirty[black] = true;
                    recess.Clear();
                    rim.Clear();
                }
                if (moved) dents.Add((center,direction,radius,depth));
                return moved || hole.HasValue;
            }

            public Vector3 Displacement(Vector3 p)
            {
                var offset = Vector3.zero;
                foreach (var dent in dents)
                {
                    if ((p-dent.center).sqrMagnitude >= dent.radius*dent.radius) continue;
                    offset += Shift(p,offset,dent.center,dent.direction,dent.radius,dent.depth,out _);
                }
                return offset;
            }

            Vector3 Shift(Vector3 p, Vector3 previous, Vector3 center, Vector3 direction,
                float radius, float depth, out Vector3 slope)
            {
                slope = Vector3.zero;
                var offset = p - center;
                float r = offset.magnitude / radius;
                if (r >= 1) return Vector3.zero;
                // The pressure liner and the moving door pocket are rigid. Fade to
                // zero before reaching their outer faces, even after repeated hits.
                var ship = toShip.MultiplyPoint3x4(p);
                float clearance;
                if(separate)
                {
                    // Keep the boarding pocket, pressure deck and glazing reveals
                    // clear while allowing the exposed nose and keel to crumple.
                    clearance=KestrelLiner.Clearance(ship,sounder);
                }
                else
                {
                    clearance = Mathf.Max(Mathf.Abs(ship.x) - 1.72f,
                        Mathf.Max(Mathf.Abs(ship.y - 1.17f) - 1.30f, Mathf.Abs(ship.z + .25f) - 4.42f));
                    if (ship.x > 1.35f)
                    {
                        float hatch = Mathf.Abs(ship.z + 3.965f) - 1.335f;
                        float port = Mathf.Max(Mathf.Abs(ship.z + .825f) - 1.26f, Mathf.Abs(ship.y - 1.425f) - .66f);
                        clearance = Mathf.Min(clearance, Mathf.Min(hatch, port));
                    }
                    // The forward canopy and four engine throats have separate renderers.
                    float canopy = Mathf.Max(Mathf.Abs(ship.z - 4.89f) - 1.1f, .94f - ship.y);
                    clearance = Mathf.Min(clearance, Mathf.Min(canopy, ship.z + 7.58f));
                }
                float weight = Mathf.SmoothStep(0, 1, clearance / .26f);
                if (weight <= 0) return Vector3.zero;
                float t = Mathf.Clamp01(r/.79f);
                float bowl = (1-t)*(1-t)*(1+2*t);
                float lip = Mathf.Max(0, 1 - Mathf.Abs(r - .79f) / .21f);
                // Fold paint at the compression ring and keep the impact cavity continuous.
                var local = offset / units;
                float ridge = Mathf.Abs(Mathf.Sin(local.x*14+local.y*8-local.z*9));
                float crease = ridge * ridge * Mathf.Sin(local.y*21-local.x*6+local.z*11);
                float amount = depth * weight * (bowl*(1+.19f*crease) - .145f*lip*lip);
                if (r > .0001f)
                {
                    float radial = 6*t*(t-1)/.79f * (1+.19f*crease) + .29f*lip*Mathf.Sign(r-.79f)/.21f;
                    slope = offset * (depth*weight*radial/(r*radius*radius));
                }
                var sum = previous + direction * amount;
                return Vector3.ClampMagnitude(sum, .36f * units * weight) - previous;
            }

            // Most large panels are just two triangles. Bisect their longest edge
            // near a strike so the dent can fall anywhere, including mid-panel.
            void Refine(List<int> tris, int j)
            {
                int a = tris[j], b = tris[j + 1], c = tris[j + 2];
                var x = rest[a];
                var y = rest[b];
                var z = rest[c];
                float ab = (x-y).sqrMagnitude;
                float bc = (y-z).sqrMagnitude;
                float ca = (z-x).sqrMagnitude;
                if (ab <= edgeSquared && bc <= edgeSquared && ca <= edgeSquared) return;
                var low = Vector3.Min(x, Vector3.Min(y, z));
                var high = Vector3.Max(x, Vector3.Max(y, z));
                var closest = Vector3.Max(low, Vector3.Min(center, high));
                if ((closest - center).sqrMagnitude > radius * radius) return;
                if (bc > ab && bc >= ca) (a,b,c) = (b,c,a);
                else if (ca > ab) (a,b,c) = (c,a,b);
                int m = Midpoint(a,b);
                tris[j] = a;
                tris[j + 1] = m;
                tris[j + 2] = c;
                int next = tris.Count;
                tris.Add(m);
                tris.Add(b);
                tris.Add(c);
                Refine(tris, j);
                Refine(tris, next);
            }

            int Midpoint(int a, int b)
            {
                var key = a < b ? (a,b) : (b,a);
                if (midpoints.TryGetValue(key, out int m)) return m;
                m = rest.Count;
                midpoints.Add(key, m);
                rest.Add((rest[a] + rest[b]) * .5f);
                vertices.Add((vertices[a] + vertices[b]) * .5f);
                normals.Add((normals[a] + normals[b]).normalized);
                if (uv.Count > 0) uv.Add((uv[a] + uv[b]) * .5f);
                if (tangents.Count > 0) tangents.Add(tangents[a]);
                return m;
            }

            // The swept proxy can sit behind the outer plating, especially at
            // the bow. A tangential scrape cannot tear a nearby unrelated panel.
            void Trace(int a,int b,int c,ref float distance)
            {
                var ab = rest[b]-rest[a];
                var ac = rest[c]-rest[a];
                var h = Vector3.Cross(direction,ac);
                float det = Vector3.Dot(ab,h);
                if (Mathf.Abs(det) < 1e-9f*units*units) return;
                var offset = center-rest[a];
                float u = Vector3.Dot(offset,h)/det;
                if (u < -.0001f || u > 1.0001f) return;
                var q = Vector3.Cross(offset,ab);
                float v = Vector3.Dot(direction,q)/det;
                if (v < -.0001f || u+v > 1.0001f) return;
                float t = Vector3.Dot(ac,q)/det;
                if (t >= distance || Mathf.Abs(t) > .36f*units) return;
                var outward = (normals[a]+normals[b]+normals[c]).normalized;
                if (Vector3.Dot(outward,direction) < -.34f) distance = t;
            }

            Vector3? ExposeMetal(float surface)
            {
                bool rupture = float.IsFinite(surface);
                Vector3 aperture = rupture ? direction*surface : Vector3.zero;
                Vector3? hole = null;
                float nearest = float.PositiveInfinity;
                // Check bare metal first. Painted slots can append new faces
                // to the alloy buffer, which is indexed only after this pass.
                int previous = indices[alloy].Count;
                for (int pass = rupture ? -1 : 0; pass < indices.Length; pass++)
                {
                    if (pass >= 0 && (pass == alloy || (!rupture && !painted[pass]))) continue;
                    int i = pass < 0 ? alloy : pass;
                    var tris = indices[i];
                    for (int j = tris.Count - 3; j >= 0; j -= 3)
                    {
                        int n = j / TriBatch;
                        if (!faces[i][n].Overlaps(center,.34f*radius))
                        {
                            j = n*TriBatch;
                            continue;
                        }
                        int a = tris[j], b = tris[j + 1], c = tris[j + 2];
                        var scar = (rest[a] + rest[b] + rest[c]) / 3 - center;
                        if (scar.sqrMagnitude > .115f * radius * radius ||
                            (rest[a] - vertices[a]).sqrMagnitude < depth * depth * .055f) continue;
                        // Remove the pierced layers together, including any trim
                        // in front of the skin. Only shell material can vent.
                        float distance = (scar-aperture).sqrMagnitude;
                        bool cut = rupture && distance <= .023f*radius*radius;
                        if (!cut && !painted[i]) continue;
                        if (cut && (painted[i] || i==alloy) && distance < nearest)
                        {
                            // Place the vent on a removed face in its deformed
                            // position, rather than at the swept box boundary.
                            nearest = distance;
                            hole = (vertices[a]+vertices[b]+vertices[c])/3;
                        }
                        if (cut && black >= 0)
                        {
                            lining.Add(Recess(a));
                            lining.Add(Recess(b));
                            lining.Add(Recess(c));
                            Edge(a,b);
                            Edge(b,c);
                            Edge(c,a);
                        }
                        dirty[i] = true;
                        var region = faces[i][n];
                        for (int k = 0; k < 3; k++)
                        {
                            if (!cut) indices[alloy].Add(tris[j + k]);
                            tris[j + k] = tris[tris.Count - 3 + k];
                            region.Include(rest[tris[j+k]]);
                        }
                        faces[i][n] = region;
                        tris.RemoveRange(tris.Count - 3, 3);
                    }
                    if (i == alloy) previous = tris.Count;
                }
                if (indices[alloy].Count > previous)
                {
                    dirty[alloy] = true;
                    Extend(faces[alloy],indices[alloy],previous);
                }
                return hole;
            }

            // Extrude the missing portion into its own recess. Only boundary
            // edges need turned lips, even when several cut panels overlap.
            void Edge(int a,int b)
            {
                if (!rim.Remove((b,a))) rim.Add((a,b));
            }

            int Recess(int index)
            {
                if (recess.TryGetValue(index,out int next)) return next;
                next = rest.Count;
                recess.Add(index,next);
                var ship = toShip.MultiplyPoint3x4(vertices[index]);
                float space = separate ? KestrelLiner.Clearance(ship,sounder) : Mathf.Max(Mathf.Abs(ship.x)-1.65f,
                    Mathf.Max(Mathf.Abs(ship.y-1.17f)-1.17f,Mathf.Abs(ship.z+1.24f)-4.8f));
                var shift = direction * (Mathf.Clamp(space,.008f,.16f)*units);
                rest.Add(rest[index]+shift);
                vertices.Add(vertices[index]+shift);
                normals.Add(-direction);
                if (uv.Count > 0) uv.Add(uv[index]);
                if (tangents.Count > 0) tangents.Add(tangents[index]);
                return next;
            }

            public void Upload(Mesh mesh)
            {
                // Separate streams let Unity copy the changed span directly.
                // Leave room for local bevel splits. Only indexed faces render.
                int uvStream = tangents.Count > 0 ? 3 : 2;
                bool grow = mesh.vertexCount < rest.Count;
                var bounds = mesh.bounds;
                if (grow)
                {
                    var format = new List<VertexAttributeDescriptor> {
                        new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0),
                        new(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3, 1)
                    };
                    if (tangents.Count > 0)
                        format.Add(new(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4, 2));
                    if (uv.Count > 0)
                        format.Add(new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, uvStream));
                    mesh.SetVertexBufferParams(rest.Count + reserve, format.ToArray());
                    // Unity may scan every position when creating submeshes,
                    // including spare slots recycled from a previous repair.
                    mesh.SetVertexBufferData(new Vector3[reserve],0,rest.Count,reserve,0,
                        MeshUpdateFlags.DontRecalculateBounds);
                    Array.Fill(dirty,true);
                    priorVertexCount = firstChange = 0;
                    lastChange = rest.Count;
                }
                int start = firstChange, count = lastChange - start;
                // A fully compressed panel can lose faces without moving any
                // more vertices. Such a strike only changes the index buffers.
                if (count > 0)
                {
                    mesh.SetVertexBufferData(vertices,start,start,count,0);
                    mesh.SetVertexBufferData(normals,start,start,count,1);
                    if (tangents.Count > 0) mesh.SetVertexBufferData(tangents,start,start,count,2);
                }
                if (uv.Count > 0 && priorVertexCount != rest.Count)
                    mesh.SetVertexBufferData(uv,priorVertexCount,priorVertexCount,rest.Count-priorVertexCount,uvStream);
                if (grow)
                {
                    mesh.bounds = bounds;
                    mesh.subMeshCount = indices.Length;
                }
                for (int i = 0; i < indices.Length; i++)
                {
                    if (!dirty[i]) continue;
                    var triangles = indices[i];
                    int countBefore = triangles.Count;
                    if (i==black) triangles.AddRange(lining);
                    mesh.SetTriangles(triangles, i, false);
                    if (i==black) triangles.RemoveRange(countBefore,lining.Count);
                    dirty[i] = false;
                }
                priorVertexCount = rest.Count;
                if (grow) mesh.bounds = bounds;
            }
        }
    }
}
