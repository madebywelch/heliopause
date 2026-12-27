using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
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
        readonly Dictionary<string,(Material material,Vector3 grain)> finishes=new();
        // The same finishes again, as they age around working machinery.
        readonly Dictionary<string,Func<HullFinish.Place,Material>> ageing=new();
        readonly Dictionary<(string,HullFinish.Place),Material> aged=new();
        readonly List<Texture2D> maps=new();
        public IReadOnlyList<Part> Parts => parts;

        public static Vector3 Point(float x,float y,float z) => new(-y,z-2.25f,-x);
        public static Vector3 Direction(float x,float y,float z) => new(-y,z,-x);

        public ShipType Type {get;private set;}
        public bool IsSounder => Type==ShipType.Sounder;
        public static KestrelModel Load(Transform parent) => Load(parent,Sounder.Active);

        // Keep the omitted donor components on the layer as well. A guest
        // changing ships must hide them even when there is no replacement.
        readonly HashSet<(string path,string name,string finish)> replaced=new();
        public bool Replaces(Part part) => replaced.Contains((part.Path,part.Name,part.Material));
        internal Material Finish(string name) => finishes.TryGetValue(name,out var finish) ? finish.material : null;

        public static KestrelModel Load(Transform parent,bool sounder) => Build(parent,ShipType.Of(sounder),false);
        public static KestrelModel LoadOverlay(Transform parent) => Build(parent,ShipType.Sounder,true);
        public static KestrelModel LoadHull(Transform parent) => Build(parent,ShipType.Kestrel,true);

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
            var resource=Resources.Load<TextAsset>(name);
            if(!resource) throw new FileNotFoundException($"Missing playable ship Resources/{name}.bytes");
            try
            {
                using var packed=new MemoryStream(resource.bytes,false);
                using var stream=new GZipStream(packed,CompressionMode.Decompress);
                using var reader=new BinaryReader(stream);
                Read(reader,shared,hullOnly);
            }
            finally { Resources.UnloadAsset(resource); }
        }

        static int Count(BinaryReader file,int max)
        {
            int n=file.ReadInt32();
            if(n<=0 || n>max) throw new InvalidDataException($"Invalid Kestrel geometry count {n}");
            return n;
        }

        static string Tag(BinaryReader file)
        {
            int size=file.ReadInt32();
            if(size<0 || size>4096) throw new InvalidDataException("Invalid Kestrel part name");
            return Encoding.UTF8.GetString(file.ReadBytes(size));
        }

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

        // Preserve the Blender noise scale along all three deck axes. A 60°
        // projection gives equal density on the floor, bulkheads and ceiling.
        // Bake once in rest space so the grain follows rigging and hull dents.
        static void MapUV(Vector3 grain,byte[] buffer,Vector2[] uv,int count)
        {
            var data=MemoryMarshal.Cast<byte,Vector3>(buffer.AsSpan(0,count*24));
            grain/=Tile;
            for(int i=0;i<count;i++)
            {
                var p=Vector3.Scale(data[i*2],grain);
                uv[i]=new Vector2(p.x+.5f*(p.y-p.z),.8660254f*(p.y+p.z));
            }
        }

        // Keep one export format. Narrow the 32-bit file indices in place
        // whenever the mesh fits, saving both CPU and GPU buffer space.
        static void SetIndices(Mesh mesh,byte[] scratch,int count)
        {
            bool small=mesh.vertexCount<=ushort.MaxValue;
            if(small)
            {
                var bytes=scratch.AsSpan(0,count*4);
                var wide=MemoryMarshal.Cast<byte,uint>(bytes);
                var narrow=MemoryMarshal.Cast<byte,ushort>(bytes);
                for(int i=0;i<count;i++) narrow[i]=checked((ushort)wide[i]);
            }
            mesh.SetIndexBufferParams(count,small ? IndexFormat.UInt16 : IndexFormat.UInt32);
            mesh.SetIndexBufferData(scratch,0,0,count*(small ? 2 : 4));
        }

        (Material,Vector3) Finish(BinaryReader file,string name,Shader lit,Shader pane)
        {
            float F()=>file.ReadSingle();
            Color RGB()=>new(F(),F(),F());
            var baseColor=RGB();
            var tint=RGB();
            float metal=F(), roughness=F(), coat=F(), glow=F();
            var grain=new Vector3(F(),F(),F());
            bool glass=F()>.5f;
            if(glass && name=="K / silica laminate") return (new Material(pane){name=name},Vector3.zero);
            // Lamps, mirrors and glass keep the stock shader. Circuits and
            // damage drive their colours through property blocks.
            if(!glass && glow==0 && name!="Kestrel  /  Silvered glass")
            {
                var kind=HullFinish.Classify(name);
                var surface=HullFinish.Create(name,kind,HullFinish.Site(name),baseColor,tint,metal,roughness,coat);
                surface.SetVector("_Engines",.5f*(KestrelDrives.Outlet(2,IsSounder)+KestrelDrives.Outlet(3,IsSounder)));
                if(kind!=HullFinish.Kind.Veneer)
                {
                    ageing[name]=place=>HullFinish.Create(name,kind,place,baseColor,tint,metal,roughness,coat);
                    return (surface,Vector3.zero);
                }
                Figure(surface,baseColor,tint);
                surface.SetFloat("_Turn",grain.y<grain.z ? 1 : 0);
                return (surface,grain);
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
            return (m,Vector3.zero);
        }

        // One batch number per part, stable between crews and sessions.
        static byte Batch(string path,string name)
        {
            uint h=2166136261;
            foreach(char c in path) h=(h^c)*16777619;
            foreach(char c in name) h=(h^c)*16777619;
            return (byte)(1+(h^(h>>15))%255);
        }

        static bool HullPath(string path) => path is "Kestrel/Upper aeroshell" or "Kestrel/Lower monocoque"
            or "Kestrel/Drives/Engine cowls" or "Kestrel/Pressure deck" || path.StartsWith("Kestrel/Engineering/",StringComparison.Ordinal);

        void Read(BinaryReader file,bool shared,bool hullOnly)
        {
            uint magic=file.ReadUInt32();
            if(Type.Donor!=null && !shared)
            {
                // A legacy additive layer would leave the original transom across the new hold.
                if(magic!=0x31444e53) throw new InvalidDataException("Expected SND1. Rebuild Sounder.bytes");
                int removed=Count(file,4096);
                for(int i=0;i<removed;i++) replaced.Add((Tag(file),Tag(file),Tag(file)));
                magic=file.ReadUInt32();
            }
            if(magic!=0x3154534b) throw new InvalidDataException("Expected KST1 ship geometry");
            var lit=Shader.Find("Universal Render Pipeline/Lit");
            var pane=Shader.Find("Heliopause/Pressure glass");
            if(!lit || !pane) throw new InvalidOperationException("Kestrel requires URP Lit and Pressure glass");
            int paintCount=Count(file,1024);
            for(int i=0;i<paintCount;i++)
            {
                string name=Tag(file);
                if(shared && finishes.ContainsKey(name))
                {
                    // A KST1 finish has two RGBs, four surface controls, XYZ grain and glass.
                    for(int k=0;k<14;k++) file.ReadSingle();
                    continue;
                }
                var (material,grain)=Finish(file,name,lit,pane);
                finishes.Add(material.name,(material,grain));
            }
            var layout=new[]{new VertexAttributeDescriptor(VertexAttribute.Position),new VertexAttributeDescriptor(VertexAttribute.Normal)};
            var mapped=new[]{layout[0],layout[1],new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2,1)};
            var numbered=new[]{layout[0],layout[1],new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.UNorm8,4,1)};
            var uv=Array.Empty<Vector2>();
            var batch=Array.Empty<Color32>();
            int count=Count(file,4096);
            parts.Capacity=parts.Count+count;
            // Transfer whole interleaved buffers. No vertex-by-vertex marshalling.
            byte[] scratch=Array.Empty<byte>();
            void Fill(int bytes)
            {
                if(scratch.Length<bytes) scratch=new byte[Mathf.NextPowerOfTwo(bytes)];
                int offset=0;
                while(offset<bytes)
                {
                    int read=file.Read(scratch,offset,bytes-offset);
                    if(read==0) throw new EndOfStreamException("Truncated Kestrel mesh buffer");
                    offset+=read;
                }
            }
            for(int i=0;i<count;i++)
            {
                string path=Tag(file),name=Tag(file),parent=Tag(file);
                var (material,grain)=finishes[Tag(file)];
                var pivot=new Vector3(file.ReadSingle(),file.ReadSingle(),file.ReadSingle());
                int vertices=Count(file,1000000),indices=Count(file,6000000);
                if(indices%3!=0) throw new InvalidDataException($"Incomplete triangles for {name}");
                if((hullOnly && !HullPath(path)) || (shared && replaced.Contains((path,name,material.name))))
                {
                    Fill(vertices*24);
                    Fill(indices*4);
                    continue;
                }
                if(HullFinish.Engineering(name,material.name) is {} place && ageing.TryGetValue(material.name,out var create))
                {
                    if(!aged.TryGetValue((material.name,place),out var dull)) aged.Add((material.name,place),dull=create(place));
                    material=dull;
                }
                var mesh=new Mesh{name=name};
                try
                {
                    bool veneer=grain.sqrMagnitude>0;
                    mesh.SetVertexBufferParams(vertices,veneer?mapped:numbered);
                    Fill(vertices*24);
                    mesh.SetVertexBufferData(scratch,0,0,vertices*24);
                    if(veneer)
                    {
                        if(uv.Length<vertices) uv=new Vector2[Mathf.NextPowerOfTwo(vertices)];
                        MapUV(grain,scratch,uv,vertices);
                        mesh.SetVertexBufferData(uv,0,0,vertices,1);
                    }
                    else
                    {
                        if(batch.Length<vertices) batch=new Color32[Mathf.NextPowerOfTwo(vertices)];
                        byte number=Batch(path,name);
                        Array.Fill(batch,new Color32(number,number,number,number),0,vertices);
                        mesh.SetVertexBufferData(batch,0,0,vertices,1);
                    }
                    Fill(indices*4);
                    SetIndices(mesh,scratch,indices);
                    mesh.subMeshCount=1;
                    mesh.SetSubMesh(0,new SubMeshDescriptor(0,indices));
                    mesh.RecalculateBounds();
                    parts.Add(new Part(transform,path,name,parent,pivot,mesh,material));
                }
                catch
                {
                    Release(mesh);
                    throw;
                }
            }
            if(file.BaseStream.ReadByte()!=-1) throw new InvalidDataException("Unexpected trailing Kestrel data");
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
            foreach(var finish in finishes.Values) if(finish.material) Release(finish.material);
            foreach(var dull in aged.Values) if(dull) Release(dull);
            foreach(var map in maps) if(map) Release(map);
        }
    }
}
