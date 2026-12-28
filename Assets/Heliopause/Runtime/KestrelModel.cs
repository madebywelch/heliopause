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
            public readonly MeshRenderer Renderer;
            public Transform Transform => Renderer.transform;
            public Bounds Bounds => Mesh.bounds;

            internal Part(Transform root,string path,string name,string parent,Vector3 pivot,Mesh mesh,Material material)
            {
                Name=name;
                Path=path;
                Parent=parent;
                Pivot=pivot;
                Material=material.name;
                Mesh=mesh;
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
        readonly List<Texture2D> maps=new();
        public IReadOnlyList<Part> Parts => parts;

        public static Vector3 Point(float x,float y,float z) => new(-y,z-2.25f,-x);
        public static Vector3 Direction(float x,float y,float z) => new(-y,z,-x);

        public ShipType Type {get;private set;}
        // The moving bodies of a hull with a plan. Null for Kestrel's family,
        // whose scripts find their own parts.
        internal ShipRig Rig {get;private set;}

        // Keep the omitted donor components on the layer as well. A guest
        // changing ships must hide them even when there is no replacement.
        readonly HashSet<(string path,string name,string finish)> replaced=new();
        public bool Replaces(Part part) => replaced.Contains((part.Path,part.Name,part.Material));
        internal Material Finish(string name) => finishes.TryGetValue(name,out var finish) ? finish : null;

        public static KestrelModel Load(Transform parent,ShipType type) => Build(parent,type,false);
        // Only what a ship shows on the outside, or the parts it does not share
        // with its donor.
        public static KestrelModel LoadPreview(Transform parent,ShipType type) => Build(parent,type,true);

        // Another level of a hull with a plan, on the same moving bodies. Nothing
        // draws it until its owner says so.
        internal static KestrelModel LoadLevel(KestrelModel hull,string asset)
        {
            var root=new GameObject(asset);
            root.transform.SetParent(hull.transform,false);
            var model=root.AddComponent<KestrelModel>();
            model.Type=hull.Type;
            model.Unpack(asset);
            foreach(var part in model.parts)
            {
                part.Renderer.enabled=false;
                hull.Rig.Hang(part);
            }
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
                if(type.Donor!=null)
                {
                    model.Unpack(type.Model);
                    foreach(var part in model.parts)
                        model.replaced.Add((part.Path,part.Name,part.Material));
                }
                if(type.Donor==null) model.Unpack(type.Model,false,preview);
                else if(!preview) model.Unpack(type.Donor.Model,true);
                if(type.Fitout!=null && !preview) model.Unpack(type.Fitout);
                if(type.Plan==null) return model;
                model.Rig=new(root.transform,ShipPlan.Load(type.Plan));
                foreach(var part in model.parts) model.Rig.Hang(part);
                return model;
            }
            catch
            {
                root.SetActive(false);
                Release(root);
                throw;
            }
        }

        void Unpack(string name,bool shared=false,bool hullOnly=false)
        {
            var pack=ShipPack.Ahead.Take(name,Type.Donor!=null && !shared);
            try { Assemble(pack,shared,hullOnly); }
            finally { pack.Dispose(); }
        }

        internal const string Silver="Kestrel  /  Silvered glass";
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

        void Assemble(ShipPack pack,bool shared,bool hullOnly)
        {
            replaced.UnionWith(pack.Replaced);
            var lit=Shader.Find("Universal Render Pipeline/Lit");
            var pane=Shader.Find("Heliopause/Pressure glass");
            if(!lit || !pane) throw new InvalidOperationException("Kestrel requires URP Lit and Pressure glass");
            foreach(var paint in pack.Paints)
                // The rooms of a hull come in the same paints as its outside.
                if(!finishes.ContainsKey(paint.Name)) finishes.Add(paint.Name,Finish(paint,lit,pane));
            parts.Capacity=parts.Count+pack.Pieces.Count;
            foreach(var piece in pack.Pieces)
            {
                if(hullOnly && !HullPath(piece.Path) || shared && replaced.Contains((piece.Path,piece.Name,piece.Finish))) continue;
                var material=finishes[piece.Finish];
                if(HullFinish.Engineering(piece.Name,material.name) is {} place && ageing.TryGetValue(material.name,out var create))
                {
                    if(!aged.TryGetValue((material.name,place),out var dull)) aged.Add((material.name,place),dull=create(place));
                    material=dull;
                }
                parts.Add(new Part(transform,piece.Path,piece.Name,piece.Parent,piece.Pivot,pack.Take(piece),material));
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
            foreach(var part in parts) if(part.Mesh) Release(part.Mesh);
            foreach(var finish in finishes.Values) if(finish) Release(finish);
            foreach(var dull in aged.Values) if(dull) Release(dull);
            foreach(var map in maps) if(map) Release(map);
        }
    }
}
