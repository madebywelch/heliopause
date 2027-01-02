using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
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
        static readonly int Sky=Shader.PropertyToID("_FaunaSky");
        static readonly int Coat=Shader.PropertyToID("_FaunaCoat");
        static readonly int Life=Shader.PropertyToID("_FaunaLife");
        // Metres at a 60 degree field of view where each level hands over.
        static readonly float[] Reach={7.5f,20,52,160};

        // Queue in the order OpenNext consumes the rigs. Only the current worker
        // touches the gzip buffer, and the batch can go away after the last read.
        internal sealed class Batch
        {
            internal Task tail=Task.CompletedTask;
            internal byte[] buffer=Array.Empty<byte>();
        }

        // build.py writes one little-endian FAN1 payload in a single gzip member.
        // Reading bone indices directly from gzip allocates per byte on Mono.
        internal struct Reader
        {
            readonly byte[] data;
            readonly int size;
            int at;

            public Reader(byte[] packed,Batch batch)
            {
                if(packed.Length<18) throw new InvalidDataException("Missing creature gzip header or trailer");
                size=BitConverter.ToInt32(packed,packed.Length-4);
                if(size<12 || size>64*1024*1024) throw new InvalidDataException($"Invalid creature size {size}");
                if(batch.buffer.Length<size) batch.buffer=new byte[size];
                data=batch.buffer;
                at=0;
                using var gzip=new GZipStream(new MemoryStream(packed,false),CompressionMode.Decompress);
                for(int n=0;n<size;)
                {
                    int read=gzip.Read(data,n,size-n);
                    if(read==0) throw new EndOfStreamException("Truncated creature");
                    n+=read;
                }
                if(gzip.Read(data,0,1)!=0) throw new InvalidDataException("Unexpected trailing creature data");
            }

            public int Remaining => size-at;
            public byte Byte() => data[at++];
            public short Short() { at+=2; return BitConverter.ToInt16(data,at-2); }
            public int Int() { at+=4; return BitConverter.ToInt32(data,at-4); }
            public float Float() { at+=4; return BitConverter.ToSingle(data,at-4); }
            public Vector3 Three() => new(Float(),Float(),Float());
            public Vector4 Four() => new(Float(),Float(),Float(),Float());
            public string Name()
            {
                if(Remaining<1) throw new EndOfStreamException("Missing creature bone");
                int length=Byte();
                if(Remaining<length+30) throw new EndOfStreamException("Truncated creature bone");
                string name=Encoding.UTF8.GetString(data,at,length);
                at+=length;
                return name;
            }
        }

        internal readonly struct Bone
        {
            public readonly string Name;
            public readonly int Parent;
            public readonly Vector3 Pivot,Axis;
            // Turn about the axis that returns the sculpted pose to neutral.
            public readonly float Neutral;
            public Bone(ref Reader r)
            {
                Name=r.Name();
                Parent=r.Short();
                Pivot=r.Three();
                Axis=r.Three();
                Neutral=r.Float();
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
            public int submesh;
            public RenderParams render;
            public readonly Matrix4x4[] poses=new Matrix4x4[Slots];
            public readonly Vector4[] coat=new Vector4[Slots],life=new Vector4[Slots];
            public readonly float[] row=new float[Slots],sky=new float[Slots];
            public int count;
        }

        // Distant herds wear shared poses: three ways to stand, four to graze, one
        // to lie, and eight steps each of a walk and a run.
        internal const int Standing=0,Grazing=3,Lying=7,Walking=8,Running=16,Poses=24,Crowd=240;
        readonly Matrix4x4[] crowd=new Matrix4x4[Crowd];
        readonly Vector4[] crowdCoat=new Vector4[Crowd],crowdLife=new Vector4[Crowd];
        readonly float[] crowdRow=new float[Crowd],crowdSky=new float[Crowd];
        RenderParams crowdRender;
        int gathered;
        int posed; // Shared poses that are ready

        readonly string name;
        readonly Expedition game;
        readonly FaunaBuild build;
        readonly Material material;
        Task<(Bone[] bones,Skin[] skins)> reading;
        readonly Dictionary<uint,IFaunaPose> minds=new();
        readonly List<uint> gone=new();
        Bone[] bones;
        Level[] levels;
        Level[] bodies,manes;
        GraphicsBuffer buffer;
        Vector4[] rows;
        readonly uint[] riders=new uint[Slots]; // Whose rows lie in each slot
        int used;
        float swept;

        internal Bone[] Skeleton => bones;
        internal bool Read => levels!=null || reading.IsCompleted;
        internal Mesh MeshAt(int level) => Open()[level].mesh;
        internal Bounds Rest { get; private set; }

        internal Material Material => material;

        public FaunaRig(FaunaBuild build,Expedition game=null,Batch batch=null)
        {
            this.game=game;
            this.build=build;
            name=build.Name;
            material=Resources.Load<Material>(name+"Skin");
            var asset=Resources.Load<TextAsset>(name);
            if(!asset || !material) throw new FileNotFoundException($"Missing Resources/{name}.bytes. Run Tools/Blender/fauna/build.py");
            var packed=asset.bytes;
            Resources.UnloadAsset(asset);
            batch??=new Batch();
            reading=batch.tail.ContinueWith(_=>Unpack(packed,batch),TaskScheduler.Default);
            batch.tail=reading;
        }

        // Written by Tools/Blender/fauna/build.py.
        static (Bone[],Skin[]) Unpack(byte[] packed,Batch batch)
        {
            var r=new Reader(packed,batch);
            if(r.Int()!=Magic) throw new InvalidDataException("Expected a FAN1 creature");
            int joints=r.Int(),levels=r.Int();
            if(joints is <1 or >256 || levels<1 || levels>Reach.Length+1)
                throw new InvalidDataException("Invalid creature skeleton or level count");
            var bones=new Bone[joints];
            var skins=new Skin[levels];
            for(int i=0;i<bones.Length;i++) bones[i]=new Bone(ref r);
            for(int k=0;k<skins.Length;k++)
            {
                if(r.Remaining<8) throw new EndOfStreamException("Missing creature level");
                int n=r.Int(),indices=r.Int();
                // Twenty floats and four bone indices per vertex, then 32-bit faces.
                if(n<0 || indices<0 || 84L*n+4L*indices>r.Remaining)
                    throw new InvalidDataException("Invalid creature geometry size");
                var s=skins[k]=new Skin {
                    points=new Vector3[n],normals=new Vector3[n],tangents=new Vector4[n],uv=new Vector2[n],
                    weights=new Vector4[n],bones=new Vector4[n],extra=new Vector4[n],faces=new int[indices]
                };
                for(int i=0;i<n;i++)
                {
                    s.points[i]=r.Three();
                    s.normals[i]=r.Three();
                    s.tangents[i]=r.Four();
                    s.uv[i]=new(r.Float(),r.Float());
                    s.weights[i]=r.Four();
                    s.extra[i]=r.Four();
                }
                for(int i=0;i<n;i++) s.bones[i]=new(r.Byte(),r.Byte(),r.Byte(),r.Byte());
                for(int i=0;i<indices;i++) s.faces[i]=r.Int();
            }
            if(r.Remaining!=0) throw new InvalidDataException("Unexpected trailing FAN1 data");
            return (bones,skins);
        }

        // anatomy.locks stores each hank as triangular rings from root to tip.
        // Give each ring one displacement so the ribbon keeps its width when
        // raised. The shader blends to this pose before the neck bones turn.
        static void ReedhartRidge(Skin skin,int level)
        {
            int vertices=level==2?9:12;
            Vector3 Centre(int j)=>(skin.points[j]+skin.points[j+1]+skin.points[j+2])/3;
            for(int i=0;i+vertices<=skin.points.Length;i++)
            {
                var part=skin.extra[i];
                if(part.x!=2 || part.y!=0 || part.w<=.02f) continue;
                if(skin.uv[i].y!=1) continue;
                var root=Centre(i);
                if(root.z<.12f || root.z>1.04f) continue;
                float neck=Mathf.InverseLerp(.45f,.82f,root.z);
                float taper=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.4f,root.z));
                var rise=new Vector3(0,.22f-.08f*neck,-.13f-.07f*neck);
                rise*=(.84f+.2f*part.z)*Mathf.SmoothStep(.25f,1,Mathf.InverseLerp(.2f,.57f,root.z));
                for(int j=i;j<i+vertices;j+=3)
                {
                    float t=skin.extra[j].y;
                    var shift=root+rise*t-Centre(j);
                    for(int k=j;k<j+3;k++)
                    {
                        Vector3 normal=skin.tangents[k];
                        var delta=Vector3.Lerp(normal*(t*Mathf.Sqrt(t)*part.w*.9f),shift,taper);
                        skin.tangents[k]=new Vector4(delta.x,delta.y,delta.z,2);
                    }
                }
                i+=vertices-1;
            }
        }

        // Keep submesh zero whole for sleepers and for matching body and mane levels.
        // Other batches share its vertices, bone rows and shadow settings.
        void SplitMane(Skin skin,Level level,int k)
        {
            var body=new List<int>();
            var hair=new List<int>();
            var crest=new List<int>();
            for(int i=0;i<skin.faces.Length;i+=3)
            {
                int a=skin.faces[i],b=skin.faces[i+1],c=skin.faces[i+2];
                var part=skin.extra[a].x==2?hair:body;
                part.Add(a); part.Add(b); part.Add(c);
                if(k!=2 || part!=hair) continue;
                // anatomy.locks builds three vertices per ring. Pinch the buried
                // root and pointed tip to one vertex each, retaining the full
                // middle ring and the shader's lift and sway on every hank.
                int Pinch(int v) => skin.extra[v].y==.5f?v:v+(int)skin.uv[v].y;
                a=Pinch(a); b=Pinch(b); c=Pinch(c);
                if(a==b || b==c || c==a) continue;
                crest.Add(a); crest.Add(b); crest.Add(c);
            }
            Level Slice(List<int> faces,int index)
            {
                level.mesh.SetTriangles(faces,index,false);
                var render=level.render;
                render.matProps=new MaterialPropertyBlock();
                if(buffer!=null) render.matProps.SetBuffer(Bones,buffer);
                return new Level{mesh=level.mesh,render=render,submesh=index};
            }
            level.mesh.subMeshCount=k==2?4:k==1?3:2;
            bodies[k]=Slice(body,1);
            if(k>0) manes[k]=Slice(hair,2);
            if(k==2) manes[3]=Slice(crest,3);
        }

        Level[] Open()
        {
            if(levels!=null) return levels;
            Skin[] skins;
            (bones,skins)=reading.Result;
            rows=new Vector4[(Slots+Poses)*bones.Length*3];
            // A player without a screen poses animals and draws none.
            if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
                buffer=new GraphicsBuffer(GraphicsBuffer.Target.Structured,rows.Length,16) {name=name+" bones"};
            levels=new Level[skins.Length];
            if(build==FaunaBuild.All[FaunaKinds.Reedhart])
            {
                bodies=new Level[3];
                manes=new Level[4];
            }
            for(int k=0;k<skins.Length;k++)
            {
                var s=skins[k];
                var mesh=new Mesh{name=$"{name} {k}",indexFormat=IndexFormat.UInt32};
                mesh.SetVertices(s.points);
                mesh.SetNormals(s.normals);
                if(bodies!=null && k<3) ReedhartRidge(s,k);
                mesh.SetTangents(s.tangents);
                mesh.SetUVs(0,s.uv);
                mesh.SetUVs(1,s.weights);
                mesh.SetUVs(2,s.bones);
                mesh.SetUVs(3,s.extra);
                mesh.SetTriangles(s.faces,0);
                mesh.RecalculateBounds();
                if(k==0) Rest=mesh.bounds;
                // Room for a full stride, a raised head and a body on its side.
                float tall=Rest.max.y, wing=Rest.size.x>2*tall?Rest.size.x:0;
                mesh.bounds=build.MotionBounds??new Bounds(new Vector3(0,.5f*tall,Rest.center.z),
                    new Vector3(Mathf.Max(2*tall,wing)+.6f,Mathf.Max(1.4f*tall,wing)+.6f,Mathf.Max(Rest.size.z+1.6f,wing)));
                var level=levels[k]=new Level{mesh=mesh};
                level.render=new RenderParams(material) {
                    shadowCastingMode=k<3?ShadowCastingMode.On:ShadowCastingMode.Off,
                    receiveShadows=true,lightProbeUsage=LightProbeUsage.Off,matProps=new MaterialPropertyBlock()
                };
                if(buffer!=null) level.render.matProps.SetBuffer(Bones,buffer);
                if(bodies!=null && k<3) SplitMane(s,level,k);
                mesh.UploadMeshData(true);
            }
            reading=null; // Uploaded meshes no longer need the task holding the skin arrays.
            crowdRender=levels[^1].render;
            crowdRender.shadowCastingMode=ShadowCastingMode.Off;
            crowdRender.matProps=new MaterialPropertyBlock();
            if(buffer!=null) crowdRender.matProps.SetBuffer(Bones,buffer);
            return levels;
        }

        internal static int LevelAt(float metres)
        {
            int level=0;
            while(level<Reach.Length && metres>Reach[level]) level++;
            return level;
        }

        IFaunaPose Poser(uint id) => build.Pose?.Invoke(bones,build,id)??new FaunaMotion(bones,build,id);

        // One short step towards a species that nobody has seen yet, so that its
        // first herd does not cost a frame. False when nothing is left to do.
        internal bool Prepare()
        {
            if(posed==Poses) return false;
            if(levels!=null) Rehearse(posed+1);
            else if(reading.IsCompleted) Open();
            return true;
        }

        // The shared poses never change. They are filled once, for good.
        void Rehearse(int until)
        {
            int size=bones.Length*3,species=Array.IndexOf(FaunaBuild.All,build),first=posed;
            for(;posed<until;posed++)
            {
                int i=posed;
                var a=new FaunaContact{Species=species,Id=(uint)i*7919+3,Scale=1,Normal=Vector3.up,Up=Vector3.up,Forward=Vector3.forward,
                    Direction=Vector2.up,Travel=Vector2.up,Maturity=1,Vitality=1};
                if(i>=Running) { a.Speed=4.2f; a.Running=true; a.Alarm=1; a.Phase=(i-Running)*(Mathf.PI/4); }
                else if(i>=Walking) { a.Speed=1; a.Phase=(i-Walking)*(Mathf.PI/4); }
                else if(i==Lying) a.Rest=1;
                else if(i>=Grazing) { a.Graze=1; a.Feeding=true; a.Attention=(i-Grazing-1.5f)*.4f; }
                else { a.Vigilance=i==0?1:0; a.Attention=i-1; }
                var mind=Poser(a.Id);
                mind.Advance(in a,1+i);
                mind.Write(rows.AsSpan((Slots+i)*size,size));
            }
            buffer?.SetData(rows,(Slots+first)*size,(Slots+first)*size,(until-first)*size);
        }

        // A sleeper follows its case through late glove and crew adjustments.
        // Bind the fixed lying pose once, outside the per-frame wildlife batch.
        internal void Resting(MeshRenderer body,uint id)
        {
            body.GetComponent<MeshFilter>().sharedMesh=MeshAt(0);
            body.sharedMaterial=material;
            if(posed<=Lying) Rehearse(Lying+1);
            var props=new MaterialPropertyBlock();
            if(buffer!=null) props.SetBuffer(Bones,buffer);
            props.SetFloat(Row,(Slots+Lying)*bones.Length*3);
            props.SetFloat(Sky,1);
            props.SetVector(Coat,Colour(id,0,0));
            props.SetVector(Life,Vector4.zero);
            body.SetPropertyBlock(props);
        }

        static Vector4 Colour(uint id,float lungs,float crest)
        {
            uint seed=id*2654435761u;
            return new Vector4((seed>>16)/65535f,(seed&65535)/65535f,lungs,crest);
        }

        // Wall dwellers and flyers may only have a render position. Sample inside
        // the body so the ground at its feet does not block the low sky rays.
        float SkyAt(in Matrix4x4 pose)
        {
            if(!game || game.InOrbit) return 1;
            var offset=game.Rotation*pose.MultiplyPoint3x4(Rest.center);
            return GroundLedger.Sky(game.Latitude*OceanWorld.Radius+offset.x,
                game.Local.Position.y+offset.y,game.SurfaceAngle*OceanWorld.Radius+offset.z);
        }

        internal void DrawFar(uint id,in Matrix4x4 pose,int stance,float young,float old)
        {
            Open();
            if(gathered==Crowd) return;
            if(posed<Poses) Rehearse(Poses);
            int i=gathered++;
            crowd[i]=pose;
            crowdSky[i]=SkyAt(pose);
            crowdRow[i]=(Slots+stance)*bones.Length*3;
            crowdCoat[i]=Colour(id,0,0);
            crowdLife[i]=new Vector4(young,old,0,0);
        }

        internal void Draw(in FaunaContact animal,in Matrix4x4 pose,int level,float seconds,int mane=0,float metres=0)
        {
            var open=Open();
            if(used==Slots) return;
            if(!minds.TryGetValue(animal.Id,out var mind))
                minds[animal.Id]=mind=Poser(animal.Id);
            mind.Advance(in animal,seconds);
            var skin=rows.AsSpan(used*bones.Length*3,bones.Length*3);
            mind.Write(skin);
            if(mind is ShyMotion diver) diver.SpreadFlag(skin,metres,animal.Alarm);
            riders[used]=animal.Id;
            float sky=SkyAt(pose);
            var coat=Colour(animal.Id,mind.Lungs,mind.Crest);
            var life=new Vector4(mind.Young,mind.Old,mind.Flush,mind.Dead);
            void Add(Level batch,in Matrix4x4 transform)
            {
                int i=batch.count++;
                batch.poses[i]=transform;
                batch.sky[i]=sky;
                batch.row[i]=used*bones.Length*3;
                batch.coat[i]=coat;
                batch.life[i]=life;
            }
            if(mane>level && bodies!=null)
            {
                Add(bodies[level],pose);
                Add(manes[mane],pose);
            }
            else
            {
                Add(open[Mathf.Min(level,open.Length-1)],pose);
                // The two distant bodies have no hair of their own.
                if(bodies!=null && level>=3 && mind.Crest>.55f) Add(manes[3],pose);
            }
            used++;
            swept=Mathf.Max(swept,seconds);
        }

        // Moves a point of the sculpt with a bone of an animal already drawn in this frame.
        internal bool Carried(uint id,int bone,ref Vector3 point)
        {
            int i=Array.IndexOf(riders,id,0,used);
            if(i<0) return false;
            int row=(i*bones.Length+bone)*3;
            var p=new Vector4(point.x,point.y,point.z,1);
            point=new(Vector4.Dot(rows[row],p),Vector4.Dot(rows[row+1],p),Vector4.Dot(rows[row+2],p));
            return true;
        }

        internal void Flush(Camera mirror)
        {
            if(gathered>0 && !mirror)
            {
                crowdRender.layer=FloraField.Scenery;
                crowdRender.matProps.SetFloatArray(Row,crowdRow);
                crowdRender.matProps.SetFloatArray(Sky,crowdSky);
                crowdRender.matProps.SetVectorArray(Coat,crowdCoat);
                crowdRender.matProps.SetVectorArray(Life,crowdLife);
                Graphics.RenderMeshInstanced(crowdRender,levels[^1].mesh,0,crowd,gathered);
                gathered=0;
            }
            if(used==0) return;
            buffer?.SetData(rows,0,0,used*bones.Length*3);
            void Submit(Level level)
            {
                if(level.count==0) return;
                // Animals for the player's eyes sit with the plants, on the layer
                // that a helmet reflection leaves out.
                level.render.camera=mirror;
                level.render.layer=mirror?0:FloraField.Scenery;
                level.render.matProps.SetFloatArray(Row,level.row);
                level.render.matProps.SetFloatArray(Sky,level.sky);
                level.render.matProps.SetVectorArray(Coat,level.coat);
                level.render.matProps.SetVectorArray(Life,level.life);
                Graphics.RenderMeshInstanced(level.render,level.mesh,level.submesh,level.poses,level.count);
                level.count=0;
            }
            foreach(var level in levels) Submit(level);
            if(bodies!=null)
            {
                foreach(var body in bodies) Submit(body);
                for(int i=1;i<manes.Length;i++) Submit(manes[i]);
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
