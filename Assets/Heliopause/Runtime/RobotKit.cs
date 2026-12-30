using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;
using Kind=Heliopause.HullFinish.Kind;

namespace Heliopause
{
    // Meshes, finishes and hard points of the building robot, read once and
    // shared by all of them. Tools/Blender/robot.py owns every number in here.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class RobotKit
    {
        internal enum Part
        {
            Hull, Blade, Turret, Upper, Elbow, Fore, Extension, Wrist, Head, Pads, Plate, Shoe, Road, Idler, Sprocket, Rocker, Push, PushRod
        }

        const int Parts=18, Gear=Parts, Vertex=28; // Position, normal and four bytes of wear.
        internal const int Ring=11, Lamp=12;
        const int Finishes=15;

        // Metres on right, up and forward.
        internal struct Points { internal Vector3 Turret,Hinge,PushBody,PushBlade,Rack; }
        internal static Points At;
        internal static float UpperStroke,ForeStroke,Shoulder,Long,Short,Roll,Face,Tip,Between,Pitch,Thick,Side,Pin;
        internal static readonly Vector3[] Wheels=new Vector3[6]; // Ahead, height and radius. Idler, sprocket, then the four that carry.
        internal static int Shoes,Teeth;
        internal static float[] Slack;

        // All that turns under the hull and every ram is one skinned mesh, a
        // bone to a part. The belts alone would otherwise be a hundred draws.
        internal static (Part part,int side)[] Bones { get; private set; }

        struct Raw { internal byte[] Vertices; internal (int finish,int first,ushort[] indices)[] Runs; }
        static Mesh[,] meshes;
        static int[,][] used;
        static Material[] coats;
        internal static Material Wire { get; private set; }
        static Color earth=Color.clear;

        internal static void Load()
        {
            if(meshes!=null && meshes[0,0]) return;
            var asset=Resources.Load<TextAsset>("Robot");
            if(!asset) throw new FileNotFoundException("Missing Resources/Robot.bytes. Run Tools/Blender/robot.py");
            try
            {
                using var packed=new MemoryStream(asset.bytes,false);
                using var gzip=new GZipStream(packed,CompressionMode.Decompress);
                using var input=new BinaryReader(gzip);
                if(input.ReadUInt32()!=0x32544252) throw new InvalidDataException("Expected RBT2 robot");
                float One() => input.ReadSingle();
                Vector3 Point() => new(One(),One(),One());
                At=new Points { Turret=Point(),Hinge=Point(),PushBody=Point(),PushBlade=Point(),Rack=Point() };
                (UpperStroke,ForeStroke)=(One(),One());
                (Shoulder,Long,Short,Roll,Face,Tip,Between,Pitch,Thick,Side)=(One(),One(),One(),One(),One(),One(),One(),One(),One(),One());
                for(int i=0;i<Wheels.Length;i++) Wheels[i]=Point();
                One(); One(); One();
                Pin=One();
                One();
                (Shoes,Teeth)=(input.ReadInt32(),input.ReadInt32());
                Slack=new[]{One(),One(),One(),One()};
                meshes=new Mesh[Parts+1,Slack.Length];
                used=new int[Parts+1,Slack.Length][];
                var raw=new Raw[Parts,Slack.Length];
                for(int part=0;part<Parts;part++)
                    for(int level=0;level<Slack.Length;level++) raw[part,level]=Read(input,(Part)part,level);
                if(gzip.ReadByte()!=-1) throw new InvalidDataException("Unexpected trailing robot geometry");
                var bones=new List<(Part,int)>();
                for(int s=-1;s<=1;s+=2)
                {
                    for(int i=0;i<Shoes;i++) bones.Add((Part.Shoe,s));
                    bones.Add((Part.Idler,s));
                    bones.Add((Part.Sprocket,s));
                    for(int i=0;i<4;i++) bones.Add((Part.Road,s));
                    for(int i=0;i<2;i++) bones.Add((Part.Rocker,s));
                    bones.Add((Part.Push,s));
                    bones.Add((Part.PushRod,s));
                }
                Bones=bones.ToArray();
                RobotTrack.Outline();
                for(int level=0;level<Slack.Length;level++) Join(raw,level);
            }
            finally { Resources.UnloadAsset(asset); }
        }

        static Raw Read(BinaryReader input,Part part,int level)
        {
            int count=input.ReadInt32(),slots=input.ReadInt32();
            if(count==0 && slots==0 && level>0) return default;
            if(count<=0 || count>8*ushort.MaxValue || slots<=0 || slots>Finishes) throw new InvalidDataException($"Invalid {part} geometry");
            var raw=new Raw{Vertices=input.ReadBytes(count*Vertex),Runs=new (int,int,ushort[])[slots]};
            if(raw.Vertices.Length!=count*Vertex) throw new EndOfStreamException();
            for(int i=0;i<slots;i++)
            {
                int finish=input.ReadInt32(),n=input.ReadInt32(),first=input.ReadInt32();
                if(finish<0 || finish>=Finishes || n<=0 || n>600000 || n%3!=0 || first<0 || first>=count) throw new InvalidDataException($"Invalid {part} finish or triangles");
                var indices=new ushort[n];
                Buffer.BlockCopy(input.ReadBytes(n*2),0,indices,0,n*2);
                raw.Runs[i]=(finish,first,indices);
            }
            if(part>Part.Plate) return raw;
            var mesh=Blank((int)part,level,raw.Vertices,slots);
            for(int i=0;i<slots;i++)
            {
                used[(int)part,level][i]=raw.Runs[i].finish;
                mesh.SetIndices(raw.Runs[i].indices,MeshTopology.Triangles,i,false,raw.Runs[i].first);
            }
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return default;
        }

        static Mesh Blank(int row,int level,byte[] vertices,int slots)
        {
            var mesh=meshes[row,level]=new Mesh{name=row==Gear?$"Robot running gear {level}":$"Robot {(Part)row} {level}"};
            used[row,level]=new int[slots];
            mesh.SetVertexBufferParams(vertices.Length/Vertex,new VertexAttributeDescriptor(VertexAttribute.Position),new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord5,VertexAttributeFormat.UNorm8,4));
            mesh.SetVertexBufferData(vertices,0,0,vertices.Length);
            if(row==Gear) mesh.indexFormat=IndexFormat.UInt32;
            mesh.subMeshCount=slots;
            return mesh;
        }

        static void Join(Raw[,] raw,int level)
        {
            int size=0;
            foreach(var (part,_) in Bones) size+=raw[(int)part,level].Vertices?.Length??0;
            var vertices=new byte[size];
            var weights=new BoneWeight[size/Vertex];
            var runs=new List<int>[Finishes];
            int at=0;
            for(int bone=0;bone<Bones.Length;bone++)
            {
                var one=raw[(int)Bones[bone].part,level];
                if(one.Vertices==null) continue;
                Buffer.BlockCopy(one.Vertices,0,vertices,at*Vertex,one.Vertices.Length);
                for(int i=0;i<one.Vertices.Length/Vertex;i++) weights[at+i]=new BoneWeight{boneIndex0=bone,weight0=1};
                foreach(var (finish,first,indices) in one.Runs)
                {
                    var run=runs[finish]??=new List<int>();
                    foreach(ushort i in indices) run.Add(at+first+i);
                }
                at+=one.Vertices.Length/Vertex;
            }
            var mesh=Blank(Gear,level,vertices,Array.FindAll(runs,run=>run!=null).Length);
            int slot=0;
            for(int finish=0;finish<Finishes;finish++)
            {
                if(runs[finish]==null) continue;
                used[Gear,level][slot]=finish;
                mesh.SetIndices(runs[finish],MeshTopology.Triangles,slot++,false);
            }
            // Vertices stay in the frame of their own bone.
            mesh.boneWeights=weights;
            var binds=new Matrix4x4[Bones.Length];
            Array.Fill(binds,Matrix4x4.identity);
            mesh.bindposes=binds;
            mesh.UploadMeshData(true);
        }

        // Unity turns the running gear on the GPU with a compute kernel that no list of
        // pipeline states can hold. Metal built it for 28 ms at the first robot, so
        // hang the gear before the covered eyes, all its bones in one place.
        internal static GameObject Rehearse(Transform eyes)
        {
            Load();
            var gear=new GameObject("Robot rehearsal").AddComponent<SkinnedMeshRenderer>();
            gear.transform.SetParent(eyes,false);
            gear.transform.localPosition=3*Vector3.forward;
            var bones=new Transform[Bones.Length];
            Array.Fill(bones,gear.transform);
            (gear.bones,gear.rootBone,gear.quality)=(bones,gear.transform,SkinQuality.Bone1);
            gear.sharedMesh=Shape(null,0);
            gear.sharedMaterials=Coats(null,0);
            gear.localBounds=new Bounds(default,2*Vector3.one);
            return gear.gameObject;
        }

        // No part means the joined running gear.
        internal static Mesh Shape(Part? part,int level) => meshes[(int?)part??Gear,level];

        internal static Material Coat(int finish) => Coatings()[finish];

        static Material[] Coatings()
        {
            if(coats!=null && coats[0]) return coats;
            Material Make(string name,Kind kind,uint hex,float roughness,float coat=0,float wear=1,float soil=.5f)
            {
                var m=HullFinish.Create("Robot "+name,kind,HullFinish.Place.Case,HullFinish.Rgb(hex),HullFinish.Rgb(hex),0,roughness,coat);
                if(m.GetFloat("_Wear")>0) m.SetFloat("_Wear",wear);
                m.SetFloat("_Soil",soil);
                m.SetFloat("_Handled",1);
                return m;
            }
            // In the order of FINISH in robot.py. The ring and the lamp belong to one robot each.
            coats=new[]
            {
                Make("rubber",Kind.Rubber,0x343230,.62f,0,0,.8f), Make("iron",Kind.Paint,0x3b4042,.52f,0,.22f,.6f), Make("steel casting",Kind.Metal,0x5d6263,.46f,0,0,.7f),
                Make("ochre",Kind.Paint,0xc48724,.44f,.12f,.38f,.6f), Make("dull ochre",Kind.Paint,0xa37224,.50f,.04f,.38f,.6f), Make("orange",Kind.Paint,0xd0591a,.42f,.16f,.18f,.35f),
                Make("bright steel",Kind.Metal,0xb4b2aa,.28f,0,0,.3f), Make("window",Kind.Glaze,0x07090b,.14f,.6f,0,.1f), Make("copper",Kind.Metal,0xa4592c,.32f,0,0,.3f),
                Make("scoured steel",Kind.Metal,0x807d76,.36f,0,0,.5f), Make("ceramic",Kind.Paint,0xb9a68c,.60f,0,.2f,.4f), null, null,
                Make("zinc",Kind.Metal,0x85867f,.42f,0,0,.6f), Make("tread plate",Kind.Metal,0x7d7b74,.42f,0,.5f,.55f)
            };
            // Blasted castings. The brushed grain is cut for sheets a metre wide.
            foreach(int i in new[]{2,6,9,13}) coats[i].SetFloat("_Relief",.035f);
            Wire=Make("wire",Kind.Rubber,0xc4541a,.55f,0,0,.3f);
            var grip=coats[14];
            grip.SetFloat("_Grain",HullFinish.Lozenges);
            grip.SetFloat("_Pitch",3.4f);
            grip.SetFloat("_Relief",.38f);
            // Flat on the ground it mirrors only the dark of the zenith, so it needs a body of its own.
            grip.SetFloat("_Metallic",.45f);
            grip.SetColor("_BaseColor",HullFinish.Rgb(0x6f6d67).gamma);
            grip.SetColor("_Tint",HullFinish.Rgb(0xb0ada4).gamma);
            earth=Color.clear;
            return coats;
        }

        // The dust of the country lies on belts, blade and guards.
        internal static void Dust(Color ground)
        {
            if(earth==ground) return;
            earth=ground;
            var pale=Color.Lerp(ground,Color.white,.10f)*1.25f;
            pale.a=1;
            foreach(int i in new[]{1,2,3,4,9})
            {
                Coatings()[i].SetColor("_ScourDust",pale);
                // Up to the axles thickly, a breath of it above.
                coats[i].SetVector("_Scour",new Vector4(0,1,0,-.62f));
            }
            // Rubber has no bare metal to scratch down to. It takes on the colour of the ground.
            var rubber=Color.Lerp(HullFinish.Rgb(0x343230),pale,.16f).gamma;
            coats[0].SetColor("_BaseColor",rubber);
            coats[0].SetColor("_Tint",rubber);
        }

        internal static Material[] Coats(Part? part,int level,Material ring=null,Material lamp=null)
        {
            var finish=used[(int?)part??Gear,level];
            if(finish==null) return null;
            return Array.ConvertAll(finish,f=>f switch { Ring=>ring, Lamp=>lamp, _=>Coatings()[f] });
        }

        // A lamp glass whose light is set by whoever owns it.
        internal static Material Lens(string name,Color color)
        {
            var m=new Material(FreightCase.Palette[FreightCase.Ink]){name=name};
            m.SetColor("_BaseColor",color);
            m.SetFloat("_Smoothness",.8f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor",Color.black);
            return m;
        }

        static Mesh bead;
        // A welded bead 1 m long on z, lying on y 0. Scale it to its length:
        // the scales are drawn for a bead of a quarter metre.
        internal static Mesh Bead
        {
            get
            {
                if(bead) return bead;
                const int scales=34, across=6;
                var points=new List<Vector3>();
                var normals=new List<Vector3>();
                var run=new List<int>();
                for(int i=0;i<=scales*2;i++)
                {
                    // Each drop laps over the one before, high at its front.
                    bool front=i%2==1;
                    float z=(i/2+(front?.86f:0))/(scales+.5f), end=Mathf.Clamp01(8*Mathf.Min(z,1-z)+.25f);
                    float wobble=1+.14f*Mathf.Sin(i*1.7f)+.09f*Mathf.Sin(i*.63f+1);
                    for(int j=0;j<=across;j++)
                    {
                        float a=Mathf.PI*j/across;
                        var n=new Vector3(-Mathf.Cos(a),.55f*Mathf.Sin(a)+.12f,front?.8f:-.35f);
                        points.Add(new(-Mathf.Cos(a)*.0082f*wobble*end,Mathf.Sin(a)*(front?.0052f:.0034f)*end-.0004f,z));
                        normals.Add(n.normalized);
                    }
                }
                for(int i=0;i<scales*2;i++)
                    for(int j=0;j<across;j++)
                    {
                        int a=i*(across+1)+j, b=a+across+1;
                        run.AddRange(new[]{a,b,a+1,a+1,b,b+1});
                    }
                bead=new Mesh{name="Weld bead"};
                bead.SetVertices(points);
                bead.SetNormals(normals);
                bead.SetTriangles(run,0);
                bead.RecalculateBounds();
                bead.UploadMeshData(true);
                return bead;
            }
        }
    }
}
