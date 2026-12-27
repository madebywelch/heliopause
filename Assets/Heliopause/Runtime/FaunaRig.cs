using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // A creature sculpted and bound by Tools/Blender/fauna. The CPU poses one
    // skeleton per animal, and every level of detail skins from the same rows.
    internal sealed class FaunaRig : IDisposable
    {
        // One frame can show every live animal and every carcass.
        internal const int Slots=FaunaField.Capacity*2;
        const uint Magic=0x314e4146; // FAN1
        static readonly int Bones=Shader.PropertyToID("_FaunaBones");
        static readonly int Row=Shader.PropertyToID("_FaunaRow");
        static readonly int Coat=Shader.PropertyToID("_FaunaCoat");
        static readonly int Life=Shader.PropertyToID("_FaunaLife");
        // Metres at a 60 degree field of view where each level hands over.
        static readonly float[] Reach={7.5f,20,52};

        internal readonly struct Bone
        {
            public readonly string Name;
            public readonly int Parent;
            public readonly Vector3 Pivot,Axis;
            // Turn about the axis that returns the sculpted pose to neutral.
            public readonly float Neutral;
            public Bone(BinaryReader r)
            {
                Name=new string(r.ReadChars(r.ReadByte()));
                Parent=r.ReadInt16();
                Pivot=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                Axis=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                Neutral=r.ReadSingle();
            }
        }

        sealed class Skin
        {
            public Vector3[] points,normals;
            public Vector4[] tangents,weights,bones,extra;
            public Vector2[] uv;
            public int[] faces;
        }

        sealed class Level
        {
            public Mesh mesh;
            public RenderParams render;
            public readonly Matrix4x4[] poses=new Matrix4x4[Slots];
            public readonly Vector4[] coat=new Vector4[Slots],life=new Vector4[Slots];
            public readonly float[] row=new float[Slots];
            public int count;
        }

        readonly string name;
        readonly FaunaBuild build;
        readonly Material material;
        readonly Task<(Bone[] bones,Skin[] skins)> reading;
        readonly Dictionary<uint,FaunaMotion> minds=new();
        readonly List<uint> gone=new();
        Bone[] bones;
        Level[] levels;
        GraphicsBuffer buffer;
        Vector4[] rows;
        int used;
        float swept;

        internal Bone[] Skeleton => bones;
        internal Mesh MeshAt(int level) => Open()[level].mesh;
        internal Bounds Rest { get; private set; }

        internal Material Material => material;

        public FaunaRig(FaunaBuild build)
        {
            this.build=build;
            name=build.Name;
            material=Resources.Load<Material>(name+"Skin");
            var asset=Resources.Load<TextAsset>(name);
            if(!asset || !material) throw new FileNotFoundException($"Missing Resources/{name}.bytes. Run Tools/Blender/fauna/build.py");
            var packed=asset.bytes;
            Resources.UnloadAsset(asset);
            reading=Task.Run(()=>Read(packed));
        }

        // Written by Tools/Blender/fauna/build.py.
        static (Bone[],Skin[]) Read(byte[] packed)
        {
            using var gzip=new GZipStream(new MemoryStream(packed,false),CompressionMode.Decompress);
            using var r=new BinaryReader(gzip);
            if(r.ReadUInt32()!=Magic) throw new InvalidDataException("Expected a FAN1 creature");
            var bones=new Bone[r.ReadInt32()];
            var skins=new Skin[r.ReadInt32()];
            for(int i=0;i<bones.Length;i++) bones[i]=new Bone(r);
            for(int k=0;k<skins.Length;k++)
            {
                int n=r.ReadInt32(),indices=r.ReadInt32();
                var s=skins[k]=new Skin {
                    points=new Vector3[n],normals=new Vector3[n],tangents=new Vector4[n],uv=new Vector2[n],
                    weights=new Vector4[n],bones=new Vector4[n],extra=new Vector4[n],faces=new int[indices]
                };
                Vector4 Four() => new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                for(int i=0;i<n;i++)
                {
                    s.points[i]=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    s.normals[i]=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    s.tangents[i]=Four();
                    s.uv[i]=new(r.ReadSingle(),r.ReadSingle());
                    s.weights[i]=Four();
                    s.extra[i]=Four();
                }
                for(int i=0;i<n;i++) s.bones[i]=new(r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte());
                for(int i=0;i<indices;i++) s.faces[i]=r.ReadInt32();
            }
            return (bones,skins);
        }

        Level[] Open()
        {
            if(levels!=null) return levels;
            Skin[] skins;
            (bones,skins)=reading.Result;
            rows=new Vector4[Slots*bones.Length*3];
            buffer=new GraphicsBuffer(GraphicsBuffer.Target.Structured,rows.Length,16) {name=name+" bones"};
            levels=new Level[skins.Length];
            for(int k=0;k<skins.Length;k++)
            {
                var s=skins[k];
                var mesh=new Mesh{name=$"{name} {k}",indexFormat=IndexFormat.UInt32};
                mesh.SetVertices(s.points);
                mesh.SetNormals(s.normals);
                mesh.SetTangents(s.tangents);
                mesh.SetUVs(0,s.uv);
                mesh.SetUVs(1,s.weights);
                mesh.SetUVs(2,s.bones);
                mesh.SetUVs(3,s.extra);
                mesh.SetTriangles(s.faces,0);
                mesh.RecalculateBounds();
                if(k==0) Rest=mesh.bounds;
                // Room for a full stride, a raised head and a body on its side.
                float tall=Rest.max.y;
                mesh.bounds=new Bounds(new Vector3(0,.5f*tall,Rest.center.z),new Vector3(2*tall+.6f,1.4f*tall+.6f,Rest.size.z+1.6f));
                mesh.UploadMeshData(true);
                var level=levels[k]=new Level{mesh=mesh};
                level.render=new RenderParams(material) {
                    shadowCastingMode=k<3?ShadowCastingMode.On:ShadowCastingMode.Off,
                    receiveShadows=true,lightProbeUsage=LightProbeUsage.Off,matProps=new MaterialPropertyBlock()
                };
                level.render.matProps.SetBuffer(Bones,buffer);
            }
            return levels;
        }

        internal static int LevelAt(float metres)
        {
            int level=0;
            while(level<Reach.Length && metres>Reach[level]) level++;
            return level;
        }

        internal void Draw(in FaunaContact animal,in Matrix4x4 pose,int level,float seconds)
        {
            var open=Open();
            if(used==Slots) return;
            if(!minds.TryGetValue(animal.Id,out var mind))
                minds[animal.Id]=mind=new FaunaMotion(bones,build,animal.Id);
            mind.Advance(in animal,seconds);
            mind.Write(rows.AsSpan(used*bones.Length*3,bones.Length*3));
            var batch=open[level];
            int i=batch.count++;
            batch.poses[i]=pose;
            batch.row[i]=used*bones.Length*3;
            uint seed=animal.Id*2654435761u;
            batch.coat[i]=new Vector4((seed>>16)/65535f,(seed&65535)/65535f,mind.Lungs,mind.Crest);
            batch.life[i]=new Vector4(mind.Young,mind.Old,mind.Flush,mind.Dead);
            used++;
            swept=Mathf.Max(swept,seconds);
        }

        internal void Flush(Camera mirror)
        {
            if(used==0) return;
            buffer.SetData(rows,0,0,used*bones.Length*3);
            foreach(var level in levels)
            {
                if(level.count==0) continue;
                // Animals for the player's eyes sit with the plants, on the layer
                // that a helmet reflection leaves out.
                level.render.camera=mirror;
                level.render.layer=mirror?0:FloraField.Scenery;
                level.render.matProps.SetFloatArray(Row,level.row);
                level.render.matProps.SetVectorArray(Coat,level.coat);
                level.render.matProps.SetVectorArray(Life,level.life);
                Graphics.RenderMeshInstanced(level.render,level.mesh,0,level.poses,level.count);
                level.count=0;
            }
            used=0;
            if(minds.Count<=Slots) return;
            // Forget animals that have not been drawn for a while.
            foreach(var (id,mind) in minds) if(swept-mind.Seconds>5) gone.Add(id);
            foreach(uint id in gone) minds.Remove(id);
            gone.Clear();
        }

        public void Dispose()
        {
            if(levels!=null) foreach(var level in levels) Object.Destroy(level.mesh);
            buffer?.Dispose();
        }
    }
}
