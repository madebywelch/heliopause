using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // One shared material per Blender finish. Every mesh starts in deck space,
    // including moving parts, so rigs can reparent without losing the rest pose.
    public sealed class KestrelModel : MonoBehaviour
    {
        public sealed class Part
        {
            public readonly string Name, Path, Parent, Material;
            public readonly Vector3 Pivot;
            public readonly Mesh Mesh;
            // As the ship left the yard. Damage and switches repaint the renderer.
            internal Material Paint {get;private set;}
            public readonly MeshRenderer Renderer;
            public Transform Transform => Renderer.transform;
            public Bounds Bounds => Mesh.bounds;
            // Another part draws its share, or nobody can see it from where he
            // stands. Only hulls with a plan use either.
            bool idle, veiled;
            // Drawn for several bodies at rest, so it does not bend with the hull.
            internal bool Gathered;
            internal bool Idle { get => idle; set { idle=value; Renderer.enabled=!idle && !veiled; } }
            internal void Wear(Material material) => Renderer.sharedMaterial=Paint=material;
            internal bool Veiled { set { if(veiled==value) return; veiled=value; Renderer.enabled=!idle && !veiled; } }

            internal Part(Transform root,string path,string name,string parent,Vector3 pivot,Mesh mesh,Material material)
            {
                Name=name;
                Path=path;
                Parent=parent;
                Pivot=pivot;
                Material=material.name;
                Mesh=mesh;
                Paint=material;
                var child=new GameObject(name);
                child.transform.SetParent(root,false);
                child.AddComponent<MeshFilter>().sharedMesh=mesh;
                Renderer=child.AddComponent<MeshRenderer>();
                Renderer.sharedMaterial=material;
                Renderer.shadowCastingMode=material.renderQueue>=2900 ? ShadowCastingMode.Off : ShadowCastingMode.TwoSided;
                if(material.shader.name!="Heliopause/Hull surface") return;
                uint casts=HullFinish.Casts(Material,mesh.bounds);
                if(casts==0) Renderer.shadowCastingMode=ShadowCastingMode.Off;
                else Renderer.renderingLayerMask=casts;
            }
        }

        readonly List<Part> parts=new();
        readonly Dictionary<string,Material> finishes=new();
        // The same finishes again, as they age around working machinery.
        readonly Dictionary<string,Func<HullFinish.Place,Material>> ageing=new();
        readonly Dictionary<(string,HullFinish.Place),Material> aged=new();
        readonly List<Mesh> pieces=new();
        // Legs that their gear has drawn together. They belong to the full level.
        internal readonly List<MeshRenderer> Struts=new();
        readonly List<Texture2D> maps=new();
        public IReadOnlyList<Part> Parts => parts;

        public static Vector3 Point(float x,float y,float z) => new(-y,z-2.25f,-x);
        public static Vector3 Direction(float x,float y,float z) => new(-y,z,-x);

        public ShipType Type {get;private set;}
        // The moving bodies of a hull with a plan. Null for Kestrel's family,
        // whose scripts find their own parts.
        internal ShipRig Rig {get;private set;}
        // How a hull with channels is drawn, which her own class knows.
        internal ChannelHull Works {get;private set;}

        // Where a part lies on the parked ship. Only on a hull with channels is
        // that not where its mesh has it.
        internal Matrix4x4 Rest(Part part) => Works ? Works.Rest(part.Parent) : Matrix4x4.identity;

        // Takes out what is no part of the hull but a pattern for others. The meshes
        // stay in the care of the model.
        internal List<Part> Withdraw(Predicate<Part> which)
        {
            var taken=parts.FindAll(which);
            parts.RemoveAll(which);
            foreach(var part in taken) pieces.Add(part.Mesh);
            return taken;
        }

        internal Material Finish(string name) => finishes.TryGetValue(name,out var finish) ? finish : null;

        public static KestrelModel Load(Transform parent,ShipType type) => Build(parent,type,false);
        // Only what a ship shows on the outside.
        public static KestrelModel LoadPreview(Transform parent,ShipType type) => Build(parent,type,true);

        // Another level of a hull with a plan, on the same moving bodies and read
        // once. Nothing draws it until HullLevels or the ship's own class says so.
        readonly Dictionary<string,KestrelModel> levels=new();
        internal KestrelModel Level(string asset)
        {
            if(levels.TryGetValue(asset,out var known)) return known;
            var root=new GameObject(asset);
            root.transform.SetParent(transform,false);
            var model=root.AddComponent<KestrelModel>();
            model.Type=Type;
            model.Rig=Rig;
            model.Unpack(asset);
            SuitClosets.MakeRoom(model);
            foreach(var part in model.parts)
            {
                part.Veiled=true;
                Rig.Hang(part);
            }
            return levels[asset]=model;
        }

        // A hull in one file and without a body that moves. Nothing draws it until its
        // own class says so.
        internal static KestrelModel Bare(Transform parent,ShipType type,string asset)
        {
            var root=new GameObject(asset);
            root.transform.SetParent(parent,false);
            var model=root.AddComponent<KestrelModel>();
            model.Type=type;
            model.Unpack(asset);
            foreach(var part in model.parts) part.Veiled=true;
            return model;
        }

        static KestrelModel Build(Transform parent,ShipType type,bool preview)
        {
            var root=new GameObject(type.Name);
            root.transform.SetParent(parent,false);
            var model=root.AddComponent<KestrelModel>();
            model.Type=type;
            try
            {
                if(type.Plan!=null) model.Rig=ShipRig.Of(root.transform,type);
                model.Unpack(type.Model,hullOnly:preview);
                if(type.Fitout!=null && !preview) model.Unpack(type.Fitout);
                if(!preview) SuitClosets.MakeRoom(model);
                if(type.Plan==null) return model;
                foreach(var part in model.parts) model.Rig.Hang(part);
                if(type.Channels)
                {
                    model.Works=type.Hangs(root);
                    model.Works.Assemble(model);
                }
                return model;
            }
            catch
            {
                root.SetActive(false);
                Release(root);
                throw;
            }
        }

        void Unpack(string name,bool hullOnly=false)
        {
            var pack=ShipPack.Ahead.Take(name);
            try { Assemble(pack,hullOnly); }
            finally { pack.Dispose(); }
        }

        internal const string Silver="Kestrel  /  Silvered glass";
        internal const string Reeded="Swift cabin pane / Reeded glass";
        const int Tile=128;

        // Veneer figure. Every other finish draws its relief in the shader.
        // Use a local generator so loading a ship cannot perturb weather or
        // terrain seeds.
        void Figure(Material material,Color low,Color high)
        {
            const int width=Tile*4;
            var texture=new Texture2D(width,Tile,TextureFormat.RGBA32,true,true)
                {name=material.name,anisoLevel=4,filterMode=FilterMode.Trilinear};
            maps.Add(texture);
            Color top=Vector4.Max(low,high);
            top.r=Mathf.Max(.001f,top.r)*1.04f;
            top.g=Mathf.Max(.001f,top.g)*1.04f;
            top.b=Mathf.Max(.001f,top.b)*1.04f;
            var noise=new byte[width*Tile];
            new System.Random(593).NextBytes(noise);
            var pixels=new Color32[noise.Length];
            for(int i=0;i<noise.Length;i++)
            {
                int west=i%width==0 ? i+width-1 : i-1;
                int north=(i+noise.Length-width)%noise.Length;
                float q=(4*noise[i]+noise[west]+noise[north])/(6*255f);
                // Fine annual rings follow the long axis of each veneer.
                // Integer periods keep the grain continuous at tile edges.
                float u=(i%width)*(2*Mathf.PI/width),v=(i/width)*(2*Mathf.PI/Tile);
                float bend=1.7f*Mathf.Sin(7*u+4*v)+.7f*Mathf.Sin(17*u-6*v);
                float ring=Mathf.Sin(93*u+5*Mathf.Sin(11*u)+bend);
                q=.5f+.34f*(q-.5f)+.055f*ring+.043f*Mathf.Sin(23*u+.6f*bend);
                var c=Color.Lerp(low,high,(q-.5f)*1.5f+.5f)*(1+.08f*(q-.5f));
                pixels[i]=new Color(c.r/top.r,c.g/top.g,c.b/top.b,1-.16f*q);
            }
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            top.a=1;
            material.SetTexture("_BaseMap",texture);
            material.SetColor("_BaseColor",top.gamma);
            material.SetColor("_Tint",top.gamma);
            material.SetFloat("_Veneer",1);
        }

        Material Finish(in ShipPack.Paint paint,Shader lit,Shader pane)
        {
            var (name,baseColor,tint)=(paint.Name,paint.Low,paint.High);
            var (metal,roughness,coat,glow)=(paint.Metal,paint.Roughness,paint.Coat,paint.Glow);
            var grain=paint.Grain;
            bool glass=paint.Glass;
            if(glass && name=="K / silica laminate") return new Material(pane){name=name};
            if(glass && name==Reeded)
            {
                var reeds=Resources.Load<Shader>("ReededGlass");
                if(!reeds) throw new InvalidOperationException("Missing Resources/ReededGlass.shader");
                var leaf=new Material(reeds){name=name};
                leaf.SetColor("_Tint",baseColor.gamma);
                return leaf;
            }
            // Lamps, mirrors and glass keep the stock shader. Circuits and
            // damage drive their colours through property blocks.
            if(!glass && glow==0 && name!=Silver)
            {
                var kind=HullFinish.Classify(name);
                var surface=HullFinish.Create(name,kind,HullFinish.Site(name),baseColor,tint,metal,roughness,coat);
                surface.SetVector("_Engines",Type.Exhaust);
                if(kind!=HullFinish.Kind.Veneer)
                {
                    ageing[name]=place=>HullFinish.Create(name,kind,place,baseColor,tint,metal,roughness,coat);
                    return surface;
                }
                Figure(surface,baseColor,tint);
                surface.SetFloat("_Turn",grain.y<grain.z ? 1 : 0);
                return surface;
            }
            var m=new Material(lit){name=name,doubleSidedGI=true};
            m.SetFloat("_Cull",(float)CullMode.Off);
            m.SetFloat("_Metallic",metal);
            m.SetFloat("_Smoothness",Mathf.Clamp01(1-roughness*(1-.18f*coat)));
            var tone=baseColor;
            if(glass)
            {
                m.SetOverrideTag("RenderType","Transparent");
                m.SetFloat("_Surface",1);
                m.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite",0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue=(int)RenderQueue.Transparent;
                tone.a=.14f;
            }
            m.SetColor("_BaseColor",tone.gamma);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor",baseColor*glow);
            return m;
        }

        bool HullPath(string path) => Type.Plan!=null || path is "Kestrel/Upper aeroshell" or "Kestrel/Lower monocoque"
            or "Kestrel/Drives/Engine cowls" or "Kestrel/Pressure deck" || path.StartsWith("Kestrel/Engineering/",StringComparison.Ordinal);

        // The same finish on many small bodies that rest nearly all the time. One
        // mesh draws them until one of them moves.
        sealed class Bundle
        {
            internal string Path,Parent;
            internal Material Material;
            internal int Indices;
            internal readonly List<ShipPack.Piece> All=new();
            internal readonly List<(Part part,int first)> Pieces=new();
        }

        void Assemble(ShipPack pack,bool hullOnly)
        {
            var lit=Shader.Find("Universal Render Pipeline/Lit");
            var pane=Shader.Find("Heliopause/Pressure glass");
            if(!lit || !pane) throw new InvalidOperationException("Kestrel requires URP Lit and Pressure glass");
            foreach(var paint in pack.Paints)
                // The rooms of a hull come in the same paints as its outside.
                if(!finishes.ContainsKey(paint.Name))
                {
                    var finish=Finish(paint,lit,pane);
                    // A mesh without the map reads as soot and oil all over.
                    if(pack.Worn && finish.HasProperty("_Handled")) finish.SetFloat("_Handled",1);
                    finishes.Add(paint.Name,finish);
                }
            var bundles=new Dictionary<(string,string,Material),Bundle>();
            parts.Capacity=parts.Count+pack.Pieces.Count;
            foreach(var piece in pack.Pieces)
            {
                if(Type.Plan!=null && (piece.Empty || piece.Parent==ShipPlan.Stair)) continue;
                if(hullOnly && !HullPath(piece.Path)) continue;
                var material=finishes[piece.Finish];
                var site=HullFinish.Engineering(piece.Name,material.name);
                if(!site.HasValue && Type.Skin.Sheltered(piece.Path) &&
                    HullFinish.Site(material.name) is HullFinish.Place.Skin or HullFinish.Place.Gear or HullFinish.Place.Drive)
                    site=HullFinish.Place.Cabin;
                if(site is {} place && ageing.TryGetValue(material.name,out var create))
                {
                    if(!aged.TryGetValue((material.name,place),out var dull))
                    {
                        aged.Add((material.name,place),dull=create(place));
                        dull.SetFloat("_Handled",material.GetFloat("_Handled"));
                    }
                    material=dull;
                }
                string rest=piece.Parent;
                bool still=false;
                Bundle bundle=null;
                if(Rig!=null && Rig.Rests(piece.Parent,out rest,out still))
                {
                    var key=(still ? piece.Path+" works" : piece.Path,rest,material);
                    if(!bundles.TryGetValue(key,out bundle))
                        bundles.Add(key,bundle=new Bundle{Path=key.Item1,Parent=rest,Material=material});
                    bundle.All.Add(piece);
                    bundle.Indices+=piece.Indices;
                    if(still) continue;
                }
                var part=new Part(transform,piece.Path,piece.Name,piece.Parent,piece.Pivot,pack.Take(piece),material);
                if(bundle==null) { parts.Add(part); continue; }
                // It takes over while its body is away from its place.
                part.Idle=true;
                Rig.Hang(part);
                bundle.Pieces.Add((part,bundle.Indices-piece.Indices));
                pieces.Add(part.Mesh);
            }
            foreach(var b in bundles.Values)
            {
                string name=b.Path[(b.Path.LastIndexOf('/')+1)..];
                var whole=new Part(transform,b.Path,name,b.Parent,Vector3.zero,pack.Join(name,b.All),b.Material){Gathered=true};
                parts.Add(whole);
                if(b.Pieces.Count>0) Rig.Bind(whole,b.Pieces);
            }
        }

        // Geometry checks also load ships while the Editor has no player loop.
        static void Release(UnityEngine.Object owned)
        {
            if(Application.isPlaying) Destroy(owned);
            else DestroyImmediate(owned);
        }

        void OnDestroy()
        {
            DrawnFaces.Halt();
            foreach(var part in parts) if(part.Mesh) Release(part.Mesh);
            foreach(var mesh in pieces) if(mesh) Release(mesh);
            // A coarser level only borrows the rig.
            if(GetComponent<HullLevels>()) Rig.Release();
            foreach(var finish in finishes.Values) if(finish) Release(finish);
            foreach(var dull in aged.Values) if(dull) Release(dull);
            foreach(var map in maps) if(map) Release(map);
        }
    }
}
