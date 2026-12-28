using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The shapes of every suit, cut into the rigid parts of SuitRig. The field suit
    // came with the scene. Tools/Blender/suits.py writes the others.
    internal sealed class SuitModel : IDisposable
    {
        const float Unit=1f/16000;
        internal static readonly string[] Limbs={"Chest","LeftArm","LeftForearm","LeftGlove","LeftLeg","LeftShin","LeftBoot",
            "RightArm","RightForearm","RightGlove","RightLeg","RightShin","RightBoot","SuitHelmet",BubbleHelmet.Ring,BubbleHelmet.Face};

        sealed class Cut
        {
            internal string Part;
            internal byte[] Points;
            internal int Count;
            internal readonly List<(string layer,int first,int[] faces)> Layers=new();
        }

        readonly Dictionary<string,(Mesh mesh,Material[] coat)>[] racks=new Dictionary<string,(Mesh,Material[])>[Outfits.Count];
        readonly List<UnityEngine.Object> owned=new();
        readonly SuitFinish finish;
        readonly Task<List<(Outfit,List<Cut>)>> reading;

        internal SuitModel(Transform suit,SuitFinish finish)
        {
            this.finish=finish;
            var field=racks[(int)Outfit.Field]=new(StringComparer.Ordinal);
            foreach(var part in suit.GetComponentsInChildren<MeshRenderer>(true))
                if(Array.IndexOf(Limbs,part.name)>=0) field[part.name]=(part.GetComponent<MeshFilter>().sharedMesh,part.sharedMaterials);
            var asset=Resources.Load<TextAsset>("Suits");
            if(!asset) throw new FileNotFoundException("Missing Resources/Suits.bytes. Run Tools/Blender/suits.py");
            var bytes=asset.bytes;
            Resources.UnloadAsset(asset);
            reading=Task.Run(()=>Read(bytes));
        }

        static List<(Outfit,List<Cut>)> Read(byte[] bytes)
        {
            using var gzip=new GZipStream(new MemoryStream(bytes,false),CompressionMode.Decompress);
            using var input=new BinaryReader(new BufferedStream(gzip,1<<16));
            if(input.ReadUInt32()!=0x31545553) throw new InvalidDataException("Expected SUT1 suits");
            string Name() => System.Text.Encoding.ASCII.GetString(input.ReadBytes(input.ReadByte()));
            int suits=input.ReadByte();
            var layers=new string[input.ReadByte()];
            for(int i=0;i<layers.Length;i++) layers[i]=Name();
            var all=new List<(Outfit,List<Cut>)>();
            for(int s=0;s<suits;s++)
            {
                var outfit=(Outfit)input.ReadByte();
                var parts=new List<Cut>();
                for(int n=input.ReadByte();n>0;n--)
                {
                    var cut=new Cut { Part=Name() };
                    var points=new MemoryStream();
                    for(int k=input.ReadByte();k>0;k--)
                    {
                        string layer=layers[input.ReadByte()];
                        int count=input.ReadInt32(), corners=input.ReadInt32();
                        if(count is <=0 or >400000 || corners is <=0 or >2400000 || corners%3!=0) throw new InvalidDataException("Unexpected suit geometry");
                        var at=input.ReadBytes(count*6);
                        var normal=input.ReadBytes(count*3);
                        var raw=input.ReadBytes(corners*4);
                        if(raw.Length!=corners*4) throw new EndOfStreamException();
                        // Position and normal in floats, and the mark for cloth with folds of its own.
                        var block=new float[count*10];
                        for(int i=0;i<count;i++)
                        {
                            for(int c=0;c<3;c++)
                            {
                                block[10*i+c]=(short)(at[6*i+2*c]|at[6*i+2*c+1]<<8)*Unit;
                                block[10*i+3+c]=(sbyte)normal[3*i+c]/127f;
                            }
                            block[10*i+9]=3;
                        }
                        var faces=new int[corners];
                        Buffer.BlockCopy(raw,0,faces,0,raw.Length);
                        cut.Layers.Add((layer,cut.Count,faces));
                        var bytes_=new byte[block.Length*4];
                        Buffer.BlockCopy(block,0,bytes_,0,bytes_.Length);
                        points.Write(bytes_,0,bytes_.Length);
                        cut.Count+=count;
                    }
                    cut.Points=points.ToArray();
                    parts.Add(cut);
                }
                all.Add((outfit,parts));
            }
            return all;
        }

        // Tailored when somebody first needs one of them, which is behind the loading view.
        internal void Tailor()
        {
            if(racks[(int)Outfit.Cabin]!=null) return;
            var field=racks[(int)Outfit.Field];
            var back=finish.Pose.inverse;
            foreach(var (outfit,cuts) in reading.Result)
            {
                if((int)outfit==Fittings)
                {
                    foreach(var cut in cuts) furniture[cut.Part]=Sew("Closet",cut,Matrix4x4.identity,Joiner);
                    continue;
                }
                var rack=new Dictionary<string,(Mesh,Material[])>(StringComparer.Ordinal);
                foreach(var cut in cuts) rack[cut.Part]=Sew(Outfits.Of(outfit).Name,cut,back,layer=>finish.Coat(outfit,layer));
                // One hand, one dome and one face serve all of them.
                foreach(var name in Limbs)
                {
                    if(rack.ContainsKey(name) || !field.TryGetValue(name,out var same)) continue;
                    var coat=same.coat;
                    if(name.EndsWith("Glove",StringComparison.Ordinal)) coat=Array.ConvertAll(coat,m=>m?finish.Coat(outfit,m.name)??m:m);
                    rack[name]=(same.mesh,coat);
                }
                racks[(int)outfit]=rack;
            }
        }

        // The closet comes in the same file, in the paints of a home.
        const int Fittings=9;
        readonly Dictionary<string,(Mesh,Material[])> furniture=new(StringComparer.Ordinal);
        readonly Dictionary<string,Material> paints=new(StringComparer.Ordinal);
        internal (Mesh mesh,Material[] coat) Furniture(string name) { Tailor(); return furniture[name]; }

        Material Joiner(string layer)
        {
            if(paints.TryGetValue(layer,out var m)) return m;
            var (kind,hex,rough,metal)=layer switch
            {
                "Ivory"=>(HullFinish.Kind.Paint,0xa39d8fu,.52f,0f), "HullDark"=>(HullFinish.Kind.Paint,0x39403fu,.5f,0f),
                "DarkSteel"=>(HullFinish.Kind.Metal,0x6a6965u,.45f,1f), "Steel"=>(HullFinish.Kind.Metal,0xa9aaa6u,.34f,1f),
                "SuitLamp"=>(HullFinish.Kind.Glaze,0xf4e4c6u,.5f,0f), _=>(HullFinish.Kind.Rubber,0x24282au,.7f,0f)
            };
            m=HullFinish.Create("Closet "+layer,kind,HullFinish.Place.Cabin,HullFinish.Rgb(hex),HullFinish.Rgb(hex),metal,rough,0);
            m.hideFlags=HideFlags.HideAndDontSave;
            if(layer=="SuitLamp") m.SetColor("_EmissionColor",new Color(1,.81f,.58f)*5);
            owned.Add(m);
            return paints[layer]=m;
        }

        (Mesh,Material[]) Sew(string name,Cut cut,Matrix4x4 back,Func<string,Material> paint)
        {
            var points=new NativeArray<byte>(cut.Points,Allocator.Temp).Reinterpret<float>(1);
            var turn=back;
            for(int i=0;i<points.Length;i+=10)
            {
                var p=turn.MultiplyPoint3x4(new(points[i],points[i+1],points[i+2]));
                var n=turn.MultiplyVector(new(points[i+3],points[i+4],points[i+5])).normalized;
                (points[i],points[i+1],points[i+2],points[i+3],points[i+4],points[i+5])=(p.x,p.y,p.z,n.x,n.y,n.z);
            }
            var mesh=new Mesh { name=name+" "+cut.Part, hideFlags=HideFlags.HideAndDontSave };
            mesh.SetVertexBufferParams(cut.Count,new VertexAttributeDescriptor(VertexAttribute.Position),new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,4));
            mesh.SetVertexBufferData(points,0,0,points.Length);
            mesh.indexFormat=cut.Count>ushort.MaxValue?IndexFormat.UInt32:IndexFormat.UInt16;
            mesh.subMeshCount=cut.Layers.Count;
            var coat=new Material[cut.Layers.Count];
            // The export looks along -Z, so the rest pose may be a mirror of it.
            bool flip=turn.determinant<0;
            for(int i=0;i<coat.Length;i++)
            {
                var (layer,first,faces)=cut.Layers[i];
                if(flip) for(int k=0;k<faces.Length;k+=3) (faces[k],faces[k+1])=(faces[k+1],faces[k]);
                mesh.SetTriangles(faces,i,false,first);
                coat[i]=paint(layer);
            }
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            owned.Add(mesh);
            return (mesh,coat);
        }

        // Puts a suit on any figure that has the parts, or only on some of them.
        internal void Dress(Transform figure,Outfit outfit,Predicate<string> only=null)
        {
            if(!figure) return;
            if(outfit!=Outfit.None) Tailor();
            foreach(var part in figure.GetComponentsInChildren<MeshRenderer>(true))
            {
                string name=part.name=="PilotHelmet"?"SuitHelmet":part.name;
                if(Array.IndexOf(Limbs,name)<0 || only?.Invoke(name)==false) continue;
                // The marks of the crew lie on numbered layers of the old mesh.
                part.SetPropertyBlock(null);
                for(int i=part.sharedMaterials.Length-1;i>=0;i--) part.SetPropertyBlock(null,i);
                var filter=part.GetComponent<MeshFilter>();
                if(outfit==Outfit.None) { if(name!=BubbleHelmet.Face) filter.sharedMesh=null; continue; }
                if(!racks[(int)outfit].TryGetValue(name,out var cut)) continue;
                filter.sharedMesh=cut.mesh;
                // The man hides the gloves while he wears nothing, and leaves it to the suit to show them again.
                if(part.forceRenderingOff) part.forceRenderingOff=false;
                part.sharedMaterials=cut.coat;
            }
            if(only!=null) return;
            foreach(var dome in figure.GetComponentsInChildren<BubbleHelmet>(true)) dome.Become(outfit);
            Hands(figure,outfit);
            PilotBody.Wear(figure,outfit);
        }

        // A suit without anybody in it has no face behind the glass.
        internal void Empty(Transform figure)
        {
            foreach(var part in figure.GetComponentsInChildren<MeshRenderer>(true))
                if(part.name==BubbleHelmet.Face) part.GetComponent<MeshFilter>().sharedMesh=null;
        }

        // A sleeve on its way over the hand. 0 is where it belongs, 1 is off.
        readonly Dictionary<Transform,Vector3> seated=new();
        internal void Slide(Transform figure,bool left,float off)
        {
            string hand=left?"Left":"Right";
            var arm=figure.Find("Spine/"+hand+"Arm pivot");
            if(!arm) return;
            var elbow=arm.Find(hand+"Forearm pivot");
            var wrist=elbow.Find(hand+"Glove pivot");
            var way=elbow.TransformDirection(wrist.localPosition.normalized);
            foreach(var part in arm.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool upper=part.name==hand+"Arm", lower=part.name==hand+"Forearm";
                if(!upper && !lower && part.name!=hand+"Glove") continue;
                var t=part.transform;
                if(!seated.TryGetValue(t,out var home)) seated[t]=home=t.localPosition;
                // The upper part gathers first and goes last.
                float mine=upper?Mathf.Clamp01(off*1.5f-.5f):Mathf.Clamp01(off*1.2f);
                t.localPosition=mine==0?home:home+t.parent.InverseTransformVector(way*((upper?.20f:.34f)*mine));
                bool gone=mine>=(upper?.65f:.92f);
                if(part.forceRenderingOff!=gone) part.forceRenderingOff=gone;
            }
            PilotBody.Bare(figure,left,off>0);
        }

        // Hands closed on a tool, a stick or a case are casts of the same glove.
        internal void Hands(Transform root,Outfit outfit)
        {
            if(outfit!=Outfit.None) Tailor();
            var glove=racks[(int)(outfit==Outfit.None?Outfit.Field:outfit)]["RightGlove"].coat;
            foreach(var part in root.GetComponentsInChildren<Renderer>(true))
                if((part.name.EndsWith("grip",StringComparison.OrdinalIgnoreCase) || part.name=="Working hand") &&
                    part.sharedMaterials.Length==Glove.Layers.Length) part.sharedMaterials=glove;
        }

        public void Dispose()
        {
            foreach(var item in owned) UnityEngine.Object.Destroy(item);
            owned.Clear();
            racks[(int)Outfit.Cabin]=null;
        }
    }
}
