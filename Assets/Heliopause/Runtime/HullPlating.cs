using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The fixed outside of a ship, bent, torn and scraped by its wounds. Each
    // sheet is always rebuilt from its rest shape on a worker, so a scrape
    // of many contacts costs one rebuild and the main thread only copies
    // finished buffers, a few sheets a frame.
    sealed partial class HullPlating : IDisposable
    {
        internal const int Limit=64;
        const int Batch=144, Budget=90000;
        // Leave the other cores to the frame that shows the crash.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly ParallelOptions Share=new() { MaxDegreeOfParallelism=Math.Max(2,Environment.ProcessorCount/3) };

        [StructLayout(LayoutKind.Sequential)]
        internal struct Vertex
        {
            internal Vector3 p,n;
            internal Color32 batch,wear;  // crush, scrape, eaten, soil
            internal Vector3 rest;
            internal Color32 way,dust;    // course and scorching, soil
            internal Color32 used;        // what the mesh knew before any damage
        }
        static readonly VertexAttributeDescriptor[] layout={
            new(VertexAttribute.Position), new(VertexAttribute.Normal),
            new(VertexAttribute.TexCoord0,VertexAttributeFormat.UNorm8,4), new(VertexAttribute.TexCoord1,VertexAttributeFormat.UNorm8,4),
            new(VertexAttribute.TexCoord2,VertexAttributeFormat.Float32,3),
            new(VertexAttribute.TexCoord3,VertexAttributeFormat.UNorm8,4), new(VertexAttribute.TexCoord4,VertexAttributeFormat.UNorm8,4),
            new(VertexAttribute.TexCoord5,VertexAttributeFormat.UNorm8,4)
        };

        // Rest shape, with a box round every 48 triangles so that a wound only
        // visits the metal that it reaches.
        internal sealed class Shape
        {
            internal Vector3[] p,n;
            internal int[][] faces;
            internal Bounds[][] boxes;
            internal Color32 batch;
            internal Color32[] used; // null without a wear map

            internal Shape(Mesh.MeshData data)
            {
                int count=data.vertexCount;
                using(var points=new NativeArray<Vector3>(count,Allocator.Persistent))
                {
                    data.GetVertices(points);
                    p=points.ToArray();
                    data.GetNormals(points);
                    n=points.ToArray();
                }
                if(data.HasVertexAttribute(VertexAttribute.TexCoord0) && data.GetVertexAttributeFormat(VertexAttribute.TexCoord0)==VertexAttributeFormat.UNorm8)
                    using(var uv=new NativeArray<Vector2>(count,Allocator.Persistent))
                    {
                        data.GetUVs(0,uv);
                        byte number=(byte)Mathf.RoundToInt(uv[0].x*255);
                        batch=new Color32(number,number,number,number);
                    }
                if(data.HasVertexAttribute(VertexAttribute.TexCoord5))
                    used=data.GetVertexData<Color32>(data.GetVertexAttributeStream(VertexAttribute.TexCoord5)).ToArray();
                faces=new int[data.subMeshCount][];
                for(int k=0;k<faces.Length;k++)
                {
                    using var list=new NativeArray<int>(data.GetSubMesh(k).indexCount,Allocator.Persistent);
                    data.GetIndices(list,k);
                    faces[k]=list.ToArray();
                }
            }

            internal void BuildBoxes()
            {
                boxes=new Bounds[faces.Length][];
                for(int k=0;k<faces.Length;k++)
                {
                    var face=faces[k];
                    var box=boxes[k]=new Bounds[(face.Length+Batch-1)/Batch];
                    for(int i=0;i<box.Length;i++)
                    {
                        var b=new Bounds(p[face[i*Batch]],Vector3.zero);
                        for(int j=i*Batch;j<Math.Min(face.Length,(i+1)*Batch);j++) b.Encapsulate(p[face[j]]);
                        box[i]=b;
                    }
                }
            }
        }

        internal sealed class Sheet
        {
            internal MeshFilter filter;
            internal MeshRenderer renderer;
            internal Mesh rest,bent;
            internal Material[] finish;
            internal Shape shape;
            internal bool plate,shell,door;
            internal bool pane;     // a window: it never bends, but it breaks
            internal bool leaf;     // on a side door that can tear, which feels only the blows on that door
            internal bool girder;   // holds until a blow wrecks what it carries
            internal Bounds reach;  // wounds that touch this box bend the sheet
            internal Vector3? core; // middle of a drive, which is stiffer than skin
            internal int state; // hash of the wounds that it shows
        }

        internal sealed class Cut
        {
            internal Sheet sheet;
            internal int state;
            internal List<Vertex> vertices;
            internal List<int>[] faces;
            internal Bounds bounds;
            internal Material[] paint; // cabin trim only
            internal Vector4[] faults; // of a pane: its cracks, and where each corner lies from them
            internal List<Vector3> crazed;
            internal List<Vector3> roots; // what each loose cable hangs from, on the whole ship
        }

        readonly List<Sheet> sheets=new();
        // The painted outside of such a door, also among the sheets. HullLinings cuts the rest of it.
        readonly List<Sheet> leaves=new();
        readonly List<MeshRenderer> weathered=new();
        readonly List<HullWound> wounds=new(),doorBlows=new();
        HullWound[] shown=Array.Empty<HullWound>();
        readonly List<HullDamage.Opening> gaskets=new();
        int pierced;
        HullPuncture[] holes=Array.Empty<HullPuncture>(), leafHoles=Array.Empty<HullPuncture>();
        readonly Dictionary<Material,Material> crumpled=new();
        readonly HullWalls walls;
        readonly Transform root;
        readonly Queue<Cut> ready=new();
        Task<List<Cut>> work;
        Task preload;
        bool dirty;
        MaterialPropertyBlock block;
        WreckFx fx;
        Expedition game;
        float erosion;
        HullDamage.ScourRecord scoured;
        Material primer,dark,brace,girder,cavity,strap,batting,shards;
        Sheet loose,trim;
        internal readonly List<Vector3> hungOutside=new(),hungInside=new();
        readonly KestrelModel cabin;
        readonly HullLinings bays;
        KestrelModel.Part[] linings;
        Shape[] rooms;
        int trimmed;

        // Whether a sheet feels this wound at all.
        static bool Yields(Sheet sheet,in HullWound w) => !sheet.girder || w.kind is not (HullWound.Kind.Blow or HullWound.Kind.Slap) || w.speed>=22;

        // Blows that met no sheet of the skin, but may reach the floor of a room.
        readonly List<HullWound> blunt=new();
        HullWound[] Felt()
        {
            var all=new List<HullWound>(wounds);
            all.AddRange(blunt);
            return all.ToArray();
        }

        internal bool Bent => wounds.Count+doorBlows.Count>0;
        internal bool Working => dirty || work!=null || ready.Count>0 || bays?.Working==true;
        // How far the lining of a room has come in with the skin behind it.
        internal Vector3 Buckled(Vector3 p) => bays?.Displacement(p) ?? Vector3.zero;

        internal HullPlating(KestrelModel model,MeshRenderer ports,Dictionary<KestrelModel.Part,MeshRenderer> copies,KestrelModel cabin)
        {
            this.cabin=cabin;
            if(cabin && cabin.Type.Walls!=null) bays=new(cabin);
            walls=model.Type.Walls;
            var skin=model.Type.Skin;
            foreach(var part in model.Parts)
            {
                var renderer=part.Renderer;
                if(copies!=null && !copies.TryGetValue(part,out renderer)) continue;
                if(skin.Weathers(part)) weathered.Add(renderer);
                bool door=skin==HullSkin.Cutter && part.Parent=="Side door";
                if(skin.Rends && skin.Glass(part))
                    sheets.Add(new Sheet { filter=renderer.GetComponent<MeshFilter>(),renderer=renderer,rest=part.Mesh,pane=true });
                if(skin.Leaf(part))
                {
                    var own=new Sheet { filter=renderer.GetComponent<MeshFilter>(),renderer=renderer,rest=part.Mesh,leaf=true,pane=HullSkin.Clear(part) };
                    if(!own.pane && !skin.Weathers(part)) continue;
                    sheets.Add(own);
                    if(!own.pane) leaves.Add(own);
                    continue;
                }
                if(!door && !skin.Fixed(part)) continue;
                bool plate=!door && skin.Plate(part);
                sheets.Add(new Sheet { filter=renderer.GetComponent<MeshFilter>(), renderer=renderer, rest=part.Mesh,
                    door=door, plate=plate, shell=plate && skin.Shell(part), girder=skin.Girder(part) });
            }
            if(copies!=null && leaves.Count>0) bays=new(model,copies);
            // The control jets are bolted to the skin and go where it goes.
            if(ports) sheets.Add(new Sheet { filter=ports.GetComponent<MeshFilter>(), renderer=ports, rest=ports.GetComponent<MeshFilter>().sharedMesh });
            foreach(var sheet in sheets) sheet.reach=sheet.rest.bounds;
            // Every finish of a drive has to move as one engine.
            foreach(var drive in new[]{ "Port  /  Twin fixed thrust","Starboard  /  Twin fixed thrust" })
            {
                var pod=sheets.FindAll(s=>s.renderer.name==drive);
                if(pod.Count==0) continue;
                var box=pod[0].reach;
                foreach(var sheet in pod) box.Encapsulate(sheet.reach);
                foreach(var sheet in pod) (sheet.reach,sheet.core)=(box,box.center);
            }
            // The first contact has to find the skin at once.
            var plates=sheets.FindAll(s=>s.plate || s.pane);
            root=plates.Find(s=>s.plate).filter.transform.parent; // in ship axes, or on a body at rest
            plates.AddRange(leaves);
            var shapes=ReadShapes(plates.ConvertAll(s=>s.rest));
            for(int i=0;i<plates.Count;i++) plates[i].shape=shapes[i];
            preload=Task.Run(()=>Parallel.For(0,shapes.Length,Share,i=>shapes[i].BuildBoxes()));
        }

        // Finish borrowing Unity buffers before the scene can change. Only the
        // managed copies travel to workers, even when a cut spans two models.
        static Shape[] ReadShapes(List<Mesh> meshes)
        {
            if(meshes.Count==0) return Array.Empty<Shape>();
            using var data=Mesh.AcquireReadOnlyMeshData(meshes);
            var shapes=new Shape[meshes.Count];
            for(int i=0;i<shapes.Length;i++) shapes[i]=new Shape(data[i]);
            return shapes;
        }

        internal void Loaded()
        {
            preload?.Wait();
            preload=null;
        }

        // Nearest plate along a line. The swept proxy can stand off the skin.
        bool Trace(Vector3 from,Vector3 way,float reach,bool shellOnly,out Vector3 contact,bool panes=false,bool leaf=false)
        {
            float best=reach;
            var ray=new Ray(from,way);
            foreach(var sheet in leaf && !panes ? leaves : sheets)
            {
                if(panes ? !sheet.pane || sheet.leaf!=leaf : !leaf && (!sheet.plate || shellOnly && !sheet.shell)) continue;
                var shape=sheet.shape;
                for(int k=0;k<shape.faces.Length;k++)
                for(int i=0;i<shape.boxes[k].Length;i++)
                {
                    var box=shape.boxes[k][i];
                    box.Expand(.01f);
                    if(!box.IntersectRay(ray,out float entry) || entry>best) continue;
                    var face=shape.faces[k];
                    for(int j=i*Batch;j<Math.Min(face.Length,(i+1)*Batch);j+=3)
                    {
                        var a=shape.p[face[j]];
                        var ab=shape.p[face[j+1]]-a;
                        var ac=shape.p[face[j+2]]-a;
                        var h=Vector3.Cross(way,ac);
                        float det=Vector3.Dot(ab,h);
                        if(Mathf.Abs(det)<1e-9f) continue;
                        var offset=from-a;
                        float u=Vector3.Dot(offset,h)/det;
                        if(u<-.0001f || u>1.0001f) continue;
                        var q=Vector3.Cross(offset,ab);
                        float v=Vector3.Dot(way,q)/det;
                        if(v<-.0001f || u+v>1.0001f) continue;
                        float t=Vector3.Dot(ac,q)/det;
                        if(t<0 || t>=best || Vector3.Dot(shape.n[face[j]],way)>-.2f) continue;
                        best=t;
                    }
                }
            }
            contact=from+way*best;
            return best<reach;
        }

        bool Nearest(Vector3 point,float reach,out Vector3 contact)
        {
            float best=reach*reach;
            contact=point;
            foreach(var sheet in sheets)
            {
                if(!sheet.plate) continue;
                var shape=sheet.shape;
                for(int k=0;k<shape.faces.Length;k++)
                for(int i=0;i<shape.boxes[k].Length;i++)
                {
                    if(shape.boxes[k][i].SqrDistance(point)>=best) continue;
                    var face=shape.faces[k];
                    for(int j=i*Batch;j<Math.Min(face.Length,(i+1)*Batch);j++)
                    {
                        float distance=(shape.p[face[j]]-point).sqrMagnitude;
                        if(distance>=best) continue;
                        best=distance;
                        contact=shape.p[face[j]];
                    }
                }
            }
            return best<reach*reach;
        }

        // A door is a heavy leaf of its own that a tear in the skin does not run into. The
        // tear still goes through the place that was struck, but ends before the frame.
        Vector3 BesideDoors(Vector3 at,Vector3 inward,in HullGash gash)
        {
            const int Steps=12;
            float overlap=0;
            var shift=Vector3.zero;
            foreach(var leaf in walls.Doors)
            {
                var door=leaf;
                door.Expand(new Vector3(.5f,.06f,.12f));
                if(door.Contains(at)) return at;
                for(int sign=-1;sign<=1;sign+=2)
                for(int i=1;i<=Steps;i++)
                {
                    if(!door.Contains(at+gash.Along*(sign*i/(float)Steps))) continue;
                    float over=(Steps+1-i)/(float)Steps;
                    if(over>overlap) (overlap,shift)=(over,gash.Along*(-sign*over));
                    break;
                }
            }
            return overlap>0 && Trace(at+shift-inward*.42f,inward,.84f,true,out var beside) &&
                (beside-walls.Inside(beside)).sqrMagnitude>.14f*.14f ? beside : at;
        }

        internal bool Leafed => leaves.Count>0;
        // How far the side door stands from its place in the frame.
        internal Vector3 LeafShift
        {
            get
            {
                if(leaves.Count==0 || !root || !leaves[0].filter) return Vector3.zero;
                var shift=root.InverseTransformPoint(leaves[0].filter.transform.position);
                return shift.sqrMagnitude<1e-6f ? Vector3.zero : shift;
            }
        }

        // Whether a blow lands on the leaf of the side door, wherever that stands. The place on
        // its skin comes in the pose of the shut door.
        internal bool OnLeaf(Vector3 point,Vector3 inward,float reach,out Vector3 rest,out bool glass)
        {
            (rest,glass)=(point,false);
            if(leaves.Count==0) return false;
            Loaded();
            var shift=LeafShift;
            if(!LeafAt(point-shift,inward,reach,out rest,out glass) || !walls.OnLeaf(rest)) return false;
            return !(Trace(point-inward*reach,inward,2*reach,false,out var hull) && Vector3.Dot(hull-rest-shift,inward)<0);
        }
        bool LeafAt(Vector3 rest,Vector3 inward,float reach,out Vector3 contact,out bool glass)
        {
            var from=rest-inward*reach;
            bool metal=Trace(from,inward,2*reach,false,out contact,false,true);
            glass=Trace(from,inward,2*reach,false,out var pane,true,true) && !(metal && Vector3.Dot(contact-pane,inward)<0);
            if(glass) contact=pane;
            return metal || glass;
        }

        // Kept in the pose of the shut door, so that the hole travels with the leaf. The frame
        // round it takes the load as well, and bends as it would beside any other blow.
        bool StrikeLeaf(in HullDamage.StrikeRecord hit,bool rupture,out Vector3 contact,out bool opened,out bool pane)
        {
            var frame=hit;
            frame.OuterDoor=frame.Torn=false;
            Strike(frame,false,out _,out _,out _);
            var inward=hit.Normal.normalized;
            opened=pane=false;
            if(!LeafAt(hit.Point,inward,.42f,out contact,out bool glass)) return false;
            opened=rupture;
            pane=glass && (opened || hit.Speed>=HullWound.Crazing);
            // A window that holds without a crack leaves nothing to keep.
            if(!pane && glass || HullWound.Dent(hit.Speed)<=0) return true;
            if(doorBlows.Count>=Limit)
            {
                // Mere dents make room first, a hole has to stay in sight.
                static float Weight(in HullWound w) => w.speed+(w.torn || w.pane ? 1000 : 0);
                int weakest=0;
                for(int i=1;i<doorBlows.Count;i++) if(Weight(doorBlows[i])<Weight(doorBlows[weakest])) weakest=i;
                if(!opened && !pane && Weight(doorBlows[weakest])>=hit.Speed) return true;
                doorBlows.RemoveAt(weakest);
            }
            doorBlows.Add(HullWound.Blow(contact,inward,hit.Slide,hit.Speed,hit.Ground,opened,hit.Patched,
                opened ? HullGash.Of(hit) : pane ? HullGash.Star(inward,contact) : default,pane));
            Changed();
            return true;
        }

        // Whether a blow lands on a window and not on the metal before it.
        internal bool Glazed(Vector3 point,Vector3 inward,out Vector3 contact)
        {
            Loaded();
            var from=point-inward*.42f;
            return Trace(from,inward,.84f,false,out contact,true) &&
                !(Trace(from,inward,.84f,false,out var metal) && Vector3.Dot(metal-contact,inward)<0);
        }

        // Whether a blow that is hard enough lets the air out here: through a window, or
        // through the shell where a room lies behind it.
        internal bool Opens(Vector3 point,Vector3 inward,bool windows,out Vector3 contact,out bool pane)
        {
            if(pane=Glazed(point,inward,out contact) && windows) return true;
            return Trace(point-inward*.42f,inward,.84f,true,out contact) && (contact-walls.Inside(contact)).sqrMagnitude>.14f*.14f;
        }

        // The skin or the window that the boxes of the sweep only stand for.
        internal bool Touch(Vector3 point,Vector3 inward,float reach,out Vector3 contact)
        {
            Loaded();
            var from=point-inward*reach;
            bool metal=Trace(from,inward,2*reach,false,out contact);
            if(!Trace(from,inward,2*reach,false,out var pane,true) || metal && Vector3.Dot(contact-pane,inward)<0) return metal;
            contact=pane;
            return true;
        }

        // Reports where the skin was hit, in its new shape, and whether the
        // pressure shell is open there. A pane that is not open only cracked.
        // False means that nothing was struck.
        internal bool Strike(in HullDamage.StrikeRecord hit,bool rupture,out Vector3 contact,out bool opened,out bool pane)
        {
            Loaded();
            if(hit.OuterDoor && leaves.Count>0) return StrikeLeaf(hit,rupture,out contact,out opened,out pane);
            opened=pane=false;
            var point=hit.Point;
            var inward=hit.Normal.normalized;
            float speed=hit.Speed;
            contact=point;
            if(!hit.OuterDoor)
            {
                opened=rupture && Opens(point,inward,hit.Torn,out contact,out pane);
                var hole=contact;
                // Too weak to break the window, it leaves cracks where it fell.
                if(!opened && !hit.Slap && speed>=HullWound.Crazing && Glazed(point,inward,out var glass)) (pane,contact)=(true,glass);
                if(!pane && !Trace(point-inward*.42f,inward,.84f,false,out contact) && !Nearest(point,.36f+1.02f*HullWound.Dent(speed),out contact))
                {
                    // The bare frame under the hold took it. The deck above still feels it.
                    if(!hit.Slap && blunt.Count<Limit) { blunt.Add(HullWound.Blow(point,inward,Vector3.zero,speed,0,false,hit.Patched)); Changed(); }
                    return false;
                }
                if(opened) contact=hole;
            }
            var gash=opened ? HullGash.Of(hit) : pane ? HullGash.Star(inward,contact) : default;
            if(opened && !pane) contact=BesideDoors(contact,inward,gash);
            var wound=hit.Slap ? HullWound.Slap(contact,inward,speed) :
                HullWound.Blow(contact,inward,hit.Slide,speed,hit.Ground,opened,hit.Patched,gash,pane);
            // Drop the same contact as the saved record does, so that a loaded
            // ship keeps its shape. Broken frames are saved beside the contacts.
            var target=hit.OuterDoor ? doorBlows : wounds;
            int blows=0,weakest=-1;
            for(int i=0;i<target.Count;i++)
            {
                if(target[i].kind is not (HullWound.Kind.Blow or HullWound.Kind.Slap)) continue;
                blows++;
                if(weakest<0 || target[i].speed<target[weakest].speed) weakest=i;
            }
            if(blows>=Limit)
            {
                if(target[weakest].speed>=speed) { if(!hit.OuterDoor) contact+=Displacement(contact); return true; }
                target.RemoveAt(weakest);
            }
            target.Add(wound);
            if(hit.OuterDoor) dirty=true;
            else Changed();
            if(!hit.OuterDoor) contact+=Displacement(contact);
            return true;
        }

        // Height of the plates over a point of the plan. Any thread may ask once the
        // shapes are loaded.
        internal bool Deck(Vector3 plan,out float height)
        {
            bool found=Trace(new Vector3(plan.x,9,plan.z),Vector3.down,12,false,out var point);
            height=point.y;
            return found;
        }

        internal bool Surface(Vector3 from,Vector3 way,out Vector3 point)
        {
            Loaded();
            return Trace(from,way,14,false,out point);
        }

        // Acid storms and heat strip the paint from the whole skin at once.
        // Ground that the ship was driven into scours all that went under.
        internal void Weather(float eroded,in HullDamage.ScourRecord scour)
        {
            if(scour.Equals(scoured) && (eroded==erosion || eroded>0 && Mathf.Abs(eroded-erosion)<.004f)) return;
            erosion=eroded;
            scoured=scour;
            block ??= new MaterialPropertyBlock();
            block.SetFloat("_Eroded",eroded);
            block.SetVector("_Scour",scour.Line);
            Color dust=HullWound.Ground.Tint(scour.Ground);
            block.SetVector("_ScourDust",scour.Any ? dust : Color.clear);
            foreach(var face in weathered) if(face) face.SetPropertyBlock(eroded>0 || scour.Any ? block : null);
        }

        internal void Fail(Vector3 anchor,bool eroded,bool braced)
        {
            var wound=HullWound.Failure(anchor,eroded,braced,walls);
            wounds.Add(wound);
            Changed();
            fx?.Dispose();
            fx=null;
            if(braced || eroded) return;
            if(!game) game=Object.FindAnyObjectByType<Expedition>();
            var opening=anchor+Displacement(anchor)-wound.inward*.10f;
            fx=new WreckFx(root,game,opening,-wound.inward,cabin && Inside.Reached(wound));
        }

        // The same place has broken again, through its old brace.
        internal void Forget(Vector3 anchor,bool eroded)
        {
            var old=HullWound.Failure(anchor,eroded,true,walls);
            wounds.RemoveAll(w=>w.kind==old.kind && w.point==old.point);
        }

        // What a part looks like on a whole ship. Other crews' ships copy it.
        internal bool Whole(MeshRenderer renderer,out Mesh mesh,out Material[] paint)
        {
            var sheet=sheets.Find(s=>s.renderer==renderer && s.bent);
            mesh=sheet?.rest;
            paint=sheet?.finish;
            return sheet!=null;
        }

        void Changed()
        {
            dirty=true;
            shown=wounds.ToArray();
            var felt=Felt();
            holes=HullPuncture.Of(felt,gaskets,walls);
            leafHoles=leaves.Count>0 ? HullPuncture.OfLeaf(doorBlows,walls) : Array.Empty<HullPuncture>();
            var all=new HullPuncture[holes.Length+leafHoles.Length];
            holes.CopyTo(all,0);
            leafHoles.CopyTo(all,holes.Length);
            // Without a cabin only the inside of the side door is drawn there, and that never bends.
            bays?.Set(cabin ? felt : Array.Empty<HullWound>(),all);
        }

        // Doors leak at the rim without a blow on any plate.
        internal void Gaskets(IReadOnlyList<HullDamage.Opening> leaks)
        {
            int count=0;
            bool same=true;
            for(int i=0;i<leaks.Count;i++)
            {
                if(!leaks[i].Hatch) continue;
                same&=count<gaskets.Count && gaskets[count].Point==leaks[i].Point;
                count++;
            }
            if(same && count==gaskets.Count) return;
            gaskets.Clear();
            foreach(var hole in leaks) if(hole.Hatch) gaskets.Add(hole);
            Changed();
        }

        Vector3 Displacement(Vector3 p) => wounds.Count==0 ? Vector3.zero : HullWound.Move(p,shown,walls,out _);

        // HullForge stops the folded plate at the lining after shaping the crater.
        internal Vector3 WetSurface(Vector3 p)
        {
            var shift=Displacement(p);
            return shift==Vector3.zero ? p : walls.Behind(p,p+shift);
        }

        internal void Clear()
        {
            if(wounds.Count+doorBlows.Count+blunt.Count==0) return;
            wounds.Clear();
            doorBlows.Clear();
            blunt.Clear();
            fx?.Dispose();
            fx=null;
            Changed();
        }

        int State(Sheet sheet)
        {
            int hash=0;
            if(sheet.pane)
            {
                foreach(var hole in sheet.leaf ? leafHoles : holes) if(hole.Pane && hole.Near(sheet.reach)) hash=HashCode.Combine(hash,hole.State);
                return hash;
            }
            foreach(var w in sheet.door || sheet.leaf ? doorBlows : wounds)
                if(w.Near(sheet.reach) && Yields(sheet,w)) hash=HashCode.Combine(hash,w.point,w.inward,w.speed,w.way,w.torn,w.mended,w.kind);
            if(sheet.door) return hash;
            if(sheet.leaf) foreach(var hole in leafHoles) if(hole.Near(sheet.reach)) hash=HashCode.Combine(hash,hole.State);
            foreach(var hole in holes) if(hole.Gasket && hole.Near(sheet.reach)) hash=HashCode.Combine(hash,hole.State);
            return hash;
        }

        // Called once a frame by whoever owns the ship on screen.
        internal void Pump(bool wait=false)
        {
            if(preload?.IsCompleted==true) Loaded();
            fx?.Tick();
            if(fx?.Finished==true)
            {
                fx.Dispose();
                fx=null;
            }
            bays?.Pump(wait);
            do
            {
                if(work!=null && (wait || work.IsCompleted))
                {
                    var cuts=work.Result;
                    work=null;
                    foreach(var cut in cuts) ready.Enqueue(cut);
                }
                int spent=0;
                while(ready.Count>0 && (wait || spent<Budget))
                {
                    var cut=ready.Dequeue();
                    spent+=cut.vertices?.Count??0;
                    Show(cut);
                }
                if(dirty && work==null && ready.Count==0) Launch();
            }
            while(wait && Working);
        }

        void Launch()
        {
            dirty=false;
            Loaded();
            var jobs=new List<Sheet>();
            var states=new List<int>();
            foreach(var sheet in sheets)
            {
                if(!sheet.filter || !sheet.renderer) continue;
                int state=State(sheet);
                if(state==sheet.state) continue;
                if(state==0) { Restore(sheet); continue; }
                jobs.Add(sheet);
                states.Add(state);
            }
            var injuries=shown;
            var door=doorBlows.ToArray();
            var through=holes;
            var leaf=leafHoles;
            // The gasket parts together with the metal of the leaf beside it.
            var metal=new List<HullPuncture>(leaf);
            foreach(var hole in through) if(hole.Gasket) metal.Add(hole);
            var leafMetal=metal.ToArray();
            int cut=0;
            foreach(var hole in through) cut=HashCode.Combine(cut,hole.State);
            bool other=cut!=pierced;
            pierced=cut;
            int torn=0;
            if(cabin) foreach(var w in injuries) if(Inside.Reached(w)) torn=HashCode.Combine(torn,w.point,w.kind,w.mended,w.speed);
            if(torn==0) Drop(ref trim);
            bool open=torn!=0 && torn!=trimmed;
            trimmed=torn;
            if(!Bent && through.Length==0) { Drop(ref loose); return; }
            if(jobs.Count==0 && !open && !other) return;
            // Linings are read only once the cabin is damaged, near its wounds.
            if(open && linings==null)
            {
                linings=new List<KestrelModel.Part>(cabin.Parts).FindAll(cabin.Type.Skin.Lining).ToArray();
                rooms=new Shape[linings.Length];
            }
            var near=new List<int>();
            if(open) for(int i=0;i<linings.Length;i++)
            {
                var b=linings[i].Bounds;
                if(rooms[i]==null && Array.Exists(injuries,w=>Inside.Reached(w) && Inside.Spans(w,b))) near.Add(i);
            }
            var looks=open ? Array.ConvertAll(linings,p=>p.Renderer.sharedMaterial) : null;
            // Lamps were split into one slot per lens after this list was made.
            var missing=jobs.FindAll(s=>s.shape==null);
            foreach(var sheet in missing) if(!sheet.bent) sheet.rest=sheet.filter.sharedMesh;
            var meshes=missing.ConvertAll(s=>s.rest);
            foreach(int i in near) meshes.Add(linings[i].Mesh);
            var shapes=ReadShapes(meshes);
            work=Task.Run(()=>
            {
                Parallel.For(0,shapes.Length,Share,i=>
                {
                    var shape=shapes[i];
                    shape.BuildBoxes();
                    if(i<missing.Count) missing[i].shape=shape;
                    else rooms[near[i-missing.Count]]=shape;
                });
                var plan=new Tears(this,injuries);
                var cuts=new Cut[jobs.Count];
                var wool=new HullPuncture.Sleeve[jobs.Count];
                Parallel.For(0,jobs.Count,Share,i=>
                {
                    var own=new HullPuncture.Sleeve();
                    var sheet=jobs[i];
                    cuts[i]=sheet.pane ? Glaze(sheet,states[i],sheet.leaf ? leaf : through) : new Forge(sheet,sheet.door || sheet.leaf ? door : injuries,plan,walls)
                        .Build(states[i],sheet.door ? Array.Empty<HullPuncture>() : sheet.leaf ? leafMetal : through,own);
                    // That of the leaf hangs in the leaf and goes where it goes.
                    wool[i]=sheet.leaf ? new() : own;
                });
                Array.Sort(cuts,(a,b)=>b.sheet.shell.CompareTo(a.sheet.shell));
                var list=new List<Cut>(cuts);
                var extra=new Fittings(this,injuries,plan).Build();
                Pierce(extra.vertices,extra.faces,through,extra.bounds,0,null);
                foreach(var own in wool) Line(extra,own);
                list.Add(extra);
                if(open)
                {
                    var known=new List<int>();
                    for(int i=0;i<rooms.Length;i++) if(rooms[i]!=null) known.Add(i);
                    list.Add(new Inside(known.ConvertAll(i=>linings[i]).ToArray(),known.ConvertAll(i=>rooms[i]).ToArray(),
                        known.ConvertAll(i=>looks[i]).ToArray(),HullBuckle.Of(injuries,walls),walls).Build(injuries,torn,through));
                }
                return list;
            });
        }

        sealed class Metal : HullPuncture.Stock
        {
            readonly List<Vertex> all;
            internal Metal(List<Vertex> all) => this.all=all;
            internal override Vector3 Place(int i) => all[i].p;
            internal override Vector3 Normal(int i) => all[i].n;
            internal override int Add(int a,int b,int c,Vector3 share,Vector3 p,Vector3 n,float torn)
            {
                // The marks of the nearest corner are close enough on so small a piece.
                var v=share.x>=share.y && share.x>=share.z ? all[a] : share.y>=share.z ? all[b] : all[c];
                v.rest=all[a].rest*share.x+all[b].rest*share.y+all[c].rest*share.z;
                if(torn>0)
                {
                    v.wear.g=Math.Max(v.wear.g,(byte)(255*Mathf.Clamp01(1.6f*torn)));
                    v.way=new Color32(128,255,128,v.way.a);
                }
                (v.p,v.n)=(p,n);
                all.Add(v);
                return all.Count-1;
            }
        }

        sealed class Quartz : HullPuncture.Stock
        {
            internal readonly List<Vector3> p,n;
            internal Quartz(Shape shape) => (p,n)=(new(shape.p),new(shape.n));
            internal override Vector3 Place(int i) => p[i];
            internal override Vector3 Normal(int i) => n[i];
            internal override int Add(int a,int b,int c,Vector3 share,Vector3 at,Vector3 normal,float torn)
            {
                p.Add(at);
                n.Add(normal);
                return p.Count-1;
            }
        }

        // A window with its shards out. Each triangle knows the nearest hole, whose cracks
        // Glass.shader draws on it. The last mark stays empty for glass that is whole.
        const int Marks=12;
        static Cut Glaze(Sheet sheet,int state,HullPuncture[] holes)
        {
            var through=new List<HullPuncture>(Array.FindAll(holes,h=>h.Pane && h.Near(sheet.reach)));
            // Mere cracks make room first, a hole that leaks has to stay in sight.
            while(through.Count>=Marks) through.RemoveAt(Mathf.Max(0,through.FindIndex(h=>h.Whole)));
            var stock=new Quartz(sheet.shape);
            var whole=new List<int>();
            foreach(var part in sheet.shape.faces) whole.AddRange(part);
            var shards=new List<int>();
            foreach(var hole in through) hole.Cut(stock,whole,false,false,shards,null,true);
            int clear=whole.Count;
            whole.AddRange(shards);
            var cut=new Cut { sheet=sheet,state=state,vertices=new(whole.Count),crazed=new(whole.Count),faults=new Vector4[Marks],
                faces=new[]{ new List<int>(clear),shards },bounds=sheet.rest ? sheet.reach : default };
            shards=cut.faces[1]=new List<int>(shards.Count);
            for(int j=0;j<through.Count;j++) cut.faults[j]=through[j].Fault;
            var known=new Dictionary<(int corner,int mark),int>();
            for(int i=0;i<whole.Count;i+=3)
            {
                var middle=(stock.p[whole[i]]+stock.p[whole[i+1]]+stock.p[whole[i+2]])/3;
                int mark=0;
                for(int j=1;j<through.Count;j++) if(through[j].Away(middle)<through[mark].Away(middle)) mark=j;
                var chart=through[mark];
                if(!chart.Reaches(middle)) mark=Marks-1;
                for(int k=0;k<3;k++)
                {
                    int corner=whole[i+k];
                    if(!known.TryGetValue((corner,mark),out int now))
                    {
                        known.Add((corner,mark),now=cut.vertices.Count);
                        cut.vertices.Add(new Vertex { p=stock.p[corner],n=stock.n[corner] });
                        Vector3 place=chart.Chart(stock.p[corner]);
                        place.z=mark;
                        cut.crazed.Add(place);
                    }
                    (i<clear ? cut.faces[0] : shards).Add(now);
                }
            }
            return cut;
        }

        void ShowPane(Cut cut)
        {
            var sheet=cut.sheet;
            var prior=sheet.bent;
            sheet.finish??=sheet.renderer.sharedMaterials;
            var mesh=sheet.bent=new Mesh { name="Broken window",indexFormat=IndexFormat.UInt32 };
            mesh.SetVertices(cut.vertices.ConvertAll(v=>v.p));
            mesh.SetNormals(cut.vertices.ConvertAll(v=>v.n));
            mesh.SetUVs(0,cut.crazed);
            mesh.subMeshCount=2;
            for(int k=0;k<2;k++) mesh.SetTriangles(cut.faces[k],k,false);
            mesh.bounds=cut.bounds;
            sheet.filter.sharedMesh=mesh;
            sheet.renderer.sharedMaterials=new[]{ sheet.finish[0],Shards };
            Craze(sheet,cut.faults,1);
            if(prior) Object.Destroy(prior);
        }

        static void Craze(Sheet sheet,Vector4[] faults,int count)
        {
            var look=new MaterialPropertyBlock();
            sheet.renderer.GetPropertyBlock(look);
            if(faults!=null) look.SetVectorArray("_Faults",faults);
            look.SetFloat("_FaultCount",count);
            sheet.renderer.SetPropertyBlock(look);
        }

        // The holes through one mesh. The first few slots are sheet that bends at the
        // hole, its back is primed, and a sleeve asks for the insulation behind it.
        static void Pierce(List<Vertex> vertices,List<int>[] faces,HullPuncture[] holes,in Bounds reach,int bends,HullPuncture.Sleeve sleeve)
        {
            var stock=new Metal(vertices);
            foreach(var hole in holes)
            {
                if(!hole.Near(reach)) continue;
                // From the back, so that a tongue is not cut again as part of a later slot.
                for(int k=faces.Length-1;k>=0;k--)
                    hole.Cut(stock,faces[k],false,k<bends,k<bends ? faces[bends] : null,bends>0 && k!=bends ? sleeve : null);
            }
        }

        static void Line(Cut cut,HullPuncture.Sleeve wool)
        {
            int first=cut.vertices.Count;
            for(int i=0;i<wool.p.Count;i++)
            {
                cut.vertices.Add(new Vertex { p=wool.p[i],n=wool.n[i],rest=wool.p[i],batch=new Color32(90,90,90,90) });
                if(first+i==0) cut.bounds=new Bounds(wool.p[i],Vector3.zero);
                else cut.bounds.Encapsulate(wool.p[i]);
            }
            foreach(int i in wool.faces) cut.faces[^1].Add(first+i);
        }

        void Show(Cut cut)
        {
            var sheet=cut.sheet;
            if(sheet==null)
            {
                bool inside=cut.paint!=null;
                ref var own=ref (inside ? ref trim : ref loose);
                (inside ? hungInside : hungOutside).Clear();
                (inside ? hungInside : hungOutside).AddRange(cut.roots);
                Drop(ref own);
                if(cut.vertices.Count==0 || !root) return;
                var child=new GameObject(inside ? "Sprung cabin trim" : "Hull wreckage");
                child.transform.SetParent(root,false);
                child.layer=root.gameObject.layer;
                own=sheet=new Sheet { filter=child.AddComponent<MeshFilter>(), renderer=child.AddComponent<MeshRenderer>(), finish=Array.Empty<Material>() };
                sheet.renderer.shadowCastingMode=ShadowCastingMode.TwoSided;
            }
            if(!sheet.filter || !sheet.renderer) return;
            if(cut.vertices==null)
            {
                Restore(sheet);
                sheet.state=cut.state;
                return;
            }
            sheet.state=cut.state;
            if(sheet.pane) { ShowPane(cut); return; }
            var prior=sheet.bent;
            var mesh=sheet.bent=new Mesh { name=(sheet.rest ? sheet.rest.name : "Wreckage")+" dent" };
            if(!prior)
            {
                sheet.finish??=sheet.renderer.sharedMaterials;
                var paint=new List<Material>();
                foreach(var finish in sheet.finish) paint.Add(Crumple(finish));
                if(cut.paint!=null)
                {
                    paint.AddRange(cut.paint);
                    paint[0]=girder ? girder : girder=Paint("Bent frame",new Color(.17f,.20f,.095f),.62f,HullFinish.Place.Cabin);
                    paint[1]=cavity ? cavity : cavity=Paint("Behind the lining",new Color(.012f,.012f,.013f),.9f,HullFinish.Place.Cabin);
                    paint[2]=strap ? strap : strap=Paint("Splice",new Color(.62f,.20f,.012f),.42f,HullFinish.Place.Cabin);
                }
                else
                {
                    paint.Add(Primer);
                    paint.Add(sheet.leaf ? Batting : Hollow);
                    if(sheet==loose) { paint.Add(Brace); paint.Add(Batting); }
                }
                sheet.renderer.sharedMaterials=paint.ToArray();
            }
            mesh.SetVertexBufferParams(cut.vertices.Count,layout);
            const MeshUpdateFlags quiet=MeshUpdateFlags.DontRecalculateBounds|MeshUpdateFlags.DontValidateIndices|MeshUpdateFlags.DontNotifyMeshUsers;
            mesh.SetVertexBufferData(cut.vertices,0,0,cut.vertices.Count,0,quiet);
            int total=0;
            foreach(var face in cut.faces) total+=face.Count;
            mesh.SetIndexBufferParams(total,IndexFormat.UInt32);
            mesh.subMeshCount=cut.faces.Length;
            int start=0;
            for(int k=0;k<cut.faces.Length;k++)
            {
                mesh.SetIndexBufferData(cut.faces[k],0,start,cut.faces[k].Count,quiet);
                mesh.SetSubMesh(k,new SubMeshDescriptor(start,cut.faces[k].Count) { vertexCount=cut.vertices.Count, bounds=cut.bounds },quiet);
                start+=cut.faces[k].Count;
            }
            mesh.bounds=cut.bounds;
            mesh.UploadMeshData(!sheet.shell && !sheet.leaf); // Foam follows the cut pressure shell.
            sheet.filter.sharedMesh=mesh;
            if(prior) Object.Destroy(prior);
        }

        // The same paint with the folds, scrapes and soil of the shader switched on.
        Material Crumple(Material finish)
        {
            if(!finish || finish.shader.name!="Heliopause/Hull surface") return finish;
            if(crumpled.TryGetValue(finish,out var bent)) return bent;
            bent=new Material(finish);
            bent.EnableKeyword("_CRUMPLED");
            return crumpled[finish]=bent;
        }

        // Bare frames and the backs of plates carry a green anticorrosive primer.
        Material Primer => primer ? primer : primer=Paint("Wreck primer",new Color(.17f,.20f,.095f),.62f,HullFinish.Place.Gear);
        // Behind the plates, with no gloss to mirror the sky.
        Material Hollow => dark ? dark : dark=Paint("Wreck cavity",new Color(.014f,.014f,.015f),.95f,HullFinish.Place.Cabin,HullFinish.Kind.Rubber);
        Material Brace => brace ? brace : brace=Paint("Field brace",new Color(.62f,.20f,.012f),.42f,HullFinish.Place.Gear);
        // Glass is white where it is crushed.
        Material Shards => shards ? shards : shards=HullFinish.Create("Broken glass",HullFinish.Kind.Rubber,HullFinish.Place.Cabin,
            new Color(.42f,.52f,.52f),new Color(.42f,.52f,.52f),0,.35f,0);
        // The insulation that a puncture went through.
        Material Batting
        {
            get
            {
                if(!batting) (batting=HullPuncture.Batting("Torn insulation")).EnableKeyword("_CRUMPLED");
                return batting;
            }
        }
        static Material Paint(string name,Color tone,float roughness,HullFinish.Place place,HullFinish.Kind kind=HullFinish.Kind.Paint)
        {
            var paint=HullFinish.Create(name,kind,place,tone,tone,0,roughness,0);
            paint.EnableKeyword("_CRUMPLED");
            return paint;
        }

        // Somebody is about to cut this part into more slots. It gets its own mesh and
        // paint back for that, and the next cut starts from what it has become.
        internal void Release(MeshRenderer renderer)
        {
            var sheet=sheets.Find(s=>s.renderer==renderer);
            if(sheet==null || sheet.plate) return;
            // A cut on its way still counts the old slots.
            if(work!=null || ready.Count>0) Pump(true);
            Restore(sheet);
            (sheet.finish,sheet.shape)=(null,null);
            dirty|=wounds.Count>0;
        }

        static void Restore(Sheet sheet)
        {
            sheet.state=0;
            if(!sheet.bent) return;
            if(sheet.filter) sheet.filter.sharedMesh=sheet.rest;
            if(sheet.renderer) sheet.renderer.sharedMaterials=sheet.finish;
            if(sheet.renderer && sheet.pane) Craze(sheet,null,0);
            Object.Destroy(sheet.bent);
            sheet.bent=null;
        }

        static void Drop(ref Sheet own)
        {
            if(own==null) return;
            if(own.filter) Object.Destroy(own.filter.gameObject);
            Object.Destroy(own.bent);
            own=null;
        }

        public void Dispose()
        {
            Loaded();
            work?.Wait();
            work=null;
            ready.Clear();
            bays?.Dispose();
            wounds.Clear();
            doorBlows.Clear();
            fx?.Dispose();
            fx=null;
            Weather(0,default);
            foreach(var sheet in sheets) Restore(sheet);
            Drop(ref loose);
            Drop(ref trim);
            foreach(var paint in crumpled.Values) Object.Destroy(paint);
            crumpled.Clear();
            foreach(var paint in new[]{ primer,dark,brace,girder,cavity,strap,batting,shards }) if(paint) Object.Destroy(paint);
        }
    }
}
