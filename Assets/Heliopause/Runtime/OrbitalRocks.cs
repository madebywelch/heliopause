using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The simulation supplies the centres and spin in ship space. Every
    // level of detail samples the same radial field as the collision solver.
    internal sealed class OrbitalRocks : IDisposable
    {
        const int Shapes=12;
        const int NearGrid=32, GiantGrid=96;
        const float Giant=100;
        static int Grid(float radius) => radius>Giant?GiantGrid:NearGrid;
        const int Capacity=128;
        sealed class Batch
        {
            public readonly Matrix4x4[] poses=new Matrix4x4[Capacity];
            public Mesh mesh;
            public int count;
            public void Flush(Material material,bool close)
            {
                if(count==0) return;
                var parameters=new RenderParams(material)
                {
                    shadowCastingMode=close ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows=true, lightProbeUsage=LightProbeUsage.Off
                };
                if(SystemInfo.supportsInstancing) Graphics.RenderMeshInstanced(parameters,mesh,0,poses,count);
                count=0;
            }
        }

        // A detailed level takes up to 40 ms to shape, two missed frames. One
        // worker does that, coarse levels first, while the level below stands
        // in. The main thread uploads one finished mesh a frame.
        sealed class Geometry
        {
            public Vector3[] vertices,normals;
            public Color32[] colors;
            public int[] triangles;
        }

        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly int[] Detail={5,12,NearGrid,GiantGrid};
        readonly Batch[] batches=new Batch[Shapes*4];
        readonly Geometry[] shaped=new Geometry[Shapes*4];
        Task worker;
        int asked;
        Material material;

        // Start as the belt comes into sight, long before a rock of it fills
        // the window.
        internal void Prepare(bool great)
        {
            int all=(great?4:3)*Shapes,from=asked;
            if(from>=all || worker is { IsCompleted:false }) return;
            asked=all;
            worker=Task.Run(()=>
            {
                for(int i=from;i<all;i++) Volatile.Write(ref shaped[i],Shaped(i%Shapes,Detail[i/Shapes],i/Shapes==3));
            });
        }

        bool Ready(int shape,int level) => batches[shape+level*Shapes]!=null;
        internal bool Complete => Array.TrueForAll(batches,b=>b!=null);

        public void Begin()
        {
            if(!material)
            {
                var shader=Resources.Load<Shader>("Regolith");
                if(!shader) throw new InvalidOperationException("Missing Resources/Regolith.shader");
                material=new Material(shader) { enableInstancing=true, name="Orbital regolith" };
            }
            if(worker is { IsFaulted:true }) throw worker.Exception;
            bool uploaded=false;
            for(int i=0;i<batches.Length;i++)
            {
                if(batches[i]!=null) { batches[i].count=0; continue; }
                if(uploaded || Volatile.Read(ref shaped[i]) is not { } done) continue;
                batches[i]=new Batch { mesh=Upload(i%Shapes,done) };
                shaped[i]=null;
                uploaded=true;
            }
        }

        public void Add(int id,Vector3 centre,Quaternion orientation,float radius)
        {
            if(!(radius>0) || !float.IsFinite(radius) || !float.IsFinite(centre.sqrMagnitude)) return;
            float range=centre.sqrMagnitude/(radius*radius);
            int lod=range<16*16?radius>Giant?3:2:range<66*66?radius>Giant?2:1:0;
            int shape=Shape(id);
            while(lod>0 && !Ready(shape,lod)) lod--;
            var batch=batches[shape+lod*Shapes];
            if(batch==null) return; // The coarsest level, in the first frames of all
            batch.poses[batch.count++]=Matrix4x4.TRS(centre,orientation,Vector3.one*radius);
            if(batch.count==Capacity) batch.Flush(material,lod>0);
        }

        public void Draw()
        {
            for(int i=0;i<batches.Length;i++) batches[i]?.Flush(material,i>=Shapes);
        }

        public void Dispose()
        {
            foreach(var batch in batches)
                if(batch!=null && batch.mesh) UnityEngine.Object.Destroy(batch.mesh);
            if(material) UnityEngine.Object.Destroy(material);
        }

        static int Shape(int id) => (int)(unchecked((uint)id*2654435761u)>>16)%Shapes;
        // Intersect the exact near triangle instead of evaluating the field
        // between vertices. On car-sized fragments this matters at the lip
        // of a crater. Octahedral coordinates give its three weights directly.
        public static float Radius(int id,Vector3 unitDirection,float size=1)
        {
            int NearGrid=Grid(size);
            bool great=size>Giant;
            var d=unitDirection;
            float sum=Mathf.Abs(d.x)+Mathf.Abs(d.y)+Mathf.Abs(d.z);
            if(!(sum>0) || !float.IsFinite(sum)) return 1;
            int shape=Shape(id);
            float x=Mathf.Abs(d.x)*NearGrid/sum, y=Mathf.Abs(d.y)*NearGrid/sum;
            int a=Mathf.Min((int)x,NearGrid-1);
            int b=Mathf.Min((int)y,NearGrid-1-a);
            float u=x-a, v=y-b;
            float Inverse(int i,int j)
            {
                var p=new Vector3(d.x<0?-i:i,d.y<0?-j:j,(d.z<0?-1:1)*(NearGrid-i-j));
                float length=p.magnitude;
                return length/Surface(shape,p/length,great);
            }
            float left=Inverse(a+1,b), right=Inverse(a,b+1);
            float inverse=u+v<=1 || a+b==NearGrid-1
                ? left*u+right*v+Inverse(a,b)*(1-u-v)
                : left*(1-v)+right*(1-u)+Inverse(a+1,b+1)*(u+v-1);
            return Mathf.Clamp(NearGrid/(sum*inverse),.5f,1);
        }

        static float Noise(Vector3 p)
        {
            static float Hash(uint n)
            {
                n=unchecked((n^(n>>16))*0x7feb352du);
                n=unchecked((n^(n>>15))*0x846ca68bu);
                return (n>>8)*(1f/16777216);
            }
            var grid=Vector3Int.FloorToInt(p);
            uint key=unchecked((uint)(grid.x+137*grid.y+1571*grid.z));
            var f=p-(Vector3)grid;
            float Row(uint a) => Mathf.LerpUnclamped(Hash(a),Hash(a+1),f.x);
            float Plane(uint a) => Mathf.LerpUnclamped(Row(a),Row(a+137),f.y);
            return Mathf.LerpUnclamped(Plane(key),Plane(key+1571),f.z);
        }

        // Broad faces where a great rock split, worn round at the edges and
        // spread over the sphere, so one is always near for a ship to stand on.
        const int Faces=9;
        const float Wear=.06f;
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Lazy<Vector4[]> Splits=new(()=>
        {
            var splits=new Vector4[Shapes*Faces];
            for(int i=0;i<splits.Length;i++)
            {
                int shape=i/Faces,k=i%Faces;
                float turn=2.399963f*k+(shape+1)*3.119952f,y=1-(2*k+1f)/Faces,r=Mathf.Sqrt(1-y*y);
                var axis=new Vector3(r*Mathf.Cos(turn),y,r*Mathf.Sin(turn));
                var side=Vector3.Cross(axis,Mathf.Abs(y)<.9f?Vector3.up:Vector3.right).normalized;
                var other=Vector3.Cross(axis,side);
                // Cut down to the lowest ground around the rim of the face.
                float level=Surface(shape,axis,false);
                for(int n=0;n<24;n++)
                {
                    float a=n*(Mathf.PI/12);
                    var d=(axis+.24f*(side*Mathf.Cos(a)+other*Mathf.Sin(a))).normalized;
                    level=Mathf.Min(level,Surface(shape,d,false)*Vector3.Dot(d,axis));
                }
                splits[i]=new Vector4(axis.x,axis.y,axis.z,level);
            }
            return splits;
        });

        static float Surface(int shape,Vector3 d,bool great)
        {
            if(great)
            {
                float reach=Surface(shape,d,false);
                var splits=Splits.Value;
                for(int i=shape*Faces;i<(shape+1)*Faces;i++)
                {
                    var face=splits[i];
                    float along=d.x*face.x+d.y*face.y+d.z*face.z;
                    if(along<=.5f) continue;
                    float flat=face.w/along,t=Mathf.Clamp01(.5f+.5f*(flat-reach)/Wear);
                    reach=Mathf.LerpUnclamped(flat,reach,t)-Wear*t*(1-t);
                }
                return Mathf.Max(reach,.501f);
            }
            // Intersect an asymmetric parent shard with several shear planes.
            // The last two cuts take separate bites out of opposite flanks.
            float phase=(shape+1)*2.399963f;
            float width=.805f+.18f*Mathf.Cos(phase);
            float depth=.80f+.15f*Mathf.Sin(phase*1.7f);
            float shear=.17f*Mathf.Sin(phase);
            float x=d.x+shear*d.z, y=d.y/width, z=d.z/depth;
            float inverse=.89f*Mathf.Sqrt(x*x+y*y+z*z);
            inverse=Mathf.Max(inverse,Mathf.Abs(1.18f*y+shear*x+.19f*z)+.09f*x);
            inverse=Mathf.Max(inverse,Mathf.Abs(z+.26f*x)+.12f*y);
            inverse=Mathf.Max(inverse,1.03f*x-.43f*y+(.33f+shear)*z);
            inverse=Mathf.Max(inverse,-.79f*x+.77f*y-(.45f-shear)*z);
            inverse=Mathf.Max(inverse,(.75f+.48f*Mathf.Cos(phase*3))*x+.83f*z-.49f*y);
            inverse=Mathf.Max(inverse,-(.81f+.42f*Mathf.Sin(phase*3))*x-.72f*z+.24f*y);
            Vector3 p=d+new Vector3(7,13,17)*(shape+1);
            float mass=Noise(p*1.9f);
            float ridge=Mathf.Abs(Noise(p*4.1f)-.54f);
            float fracture=Mathf.Abs(Noise(p*9.3f)-.45f);
            float chip=Noise(p*16.7f);
            float height=1.02f-.245f*mass-.15f*ridge-.082f*fracture-.036f*chip;
            // A shallow impact basin with a broken raised lip.
            float distance=2*(1-d.x*Mathf.Cos(phase)-d.z*Mathf.Sin(phase));
            float r=distance/(.073f+.029f*Mathf.Cos(3*phase));
            height-=.108f*Mathf.Max(0,1-r)+.025f*Mathf.Min(0,4*Mathf.Abs(r-1)-1);
            // Keep the chords of the contact mesh inside the promised radial range.
            return Mathf.Clamp(height/inverse,.501f,1);
        }

        // Octahedral subdivision with welded edge vertices. The integer
        // lattice is shared across all octants, including the poles.
        static Geometry Shaped(int shape,int n,bool great)
        {
            int count=4*n*n+2;
            var index=new Dictionary<Vector3Int,int>(count);
            var vertices=new Vector3[count];
            var colors=new Color32[count];
            var triangles=new int[24*n*n];
            int t=0;
            for(int face=0;face<8;face++)
            {
                int sx=(face&1)==0?1:-1, sy=(face&2)==0?1:-1, sz=(face&4)==0?1:-1;
                int Vertex(int a,int b)
                {
                    var key=new Vector3Int(a*sx,b*sy,(n-a-b)*sz);
                    if(index.TryGetValue(key,out int at)) return at;
                    at=index.Count;
                    index.Add(key,at);
                    var d=((Vector3)key).normalized;
                    float radius=Surface(shape,d,great);
                    vertices[at]=d*radius;
                    colors[at]=new Color32((byte)(255*radius),(byte)(shape*23),0,255);
                    return at;
                }
                void Triangle(int a,int b,int c)
                {
                    triangles[t++]=a;
                    triangles[t++]=sx*sy*sz>0?b:c;
                    triangles[t++]=sx*sy*sz>0?c:b;
                }
                for(int i=0;i<n;i++)
                for(int j=0;j<n-i;j++)
                {
                    int a=Vertex(i,j), b=Vertex(i+1,j), c=Vertex(i,j+1);
                    Triangle(a,b,c);
                    if(i+j<n-1) Triangle(b,Vertex(i+1,j+1),c);
                }
            }
            var normals=new Vector3[count];
            for(int i=0;i<t;i+=3)
            {
                int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                var normal=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]);
                normals[a]+=normal; normals[b]+=normal; normals[c]+=normal;
            }
            for(int i=0;i<count;i++) normals[i]=normals[i].normalized;
            return new Geometry { vertices=vertices,normals=normals,colors=colors,triangles=triangles };
        }

        static Mesh Upload(int shape,Geometry g)
        {
            var mesh=new Mesh
            {
                indexFormat=g.vertices.Length>65535?IndexFormat.UInt32:IndexFormat.UInt16,
                name=$"Regolith {shape} / {g.vertices.Length}", vertices=g.vertices, normals=g.normals, colors32=g.colors, triangles=g.triangles
            };
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
