using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // What a large grass eater leaves. Bison and elk on green feed drop soft lumps that
    // slump into one another, with chopped stalks through all of it. Drier feed gives
    // looser clods. The lumps are one field of distances, so they run together at the
    // creases, and the Dung shader lays the fibre on them. In the colours red is how
    // open a place lies to the sky, green below one marks a stalk and its own shade.
    static class DungForm
    {
        internal const int Shapes=3;
        internal const float Near=5; // Metres. Beyond it a coarse body without stalks
        const float Floor=-.010f;    // Below the ground, so that no rim shows
        const float Blend=.006f;

        struct Lump { public Vector3 at,half; public Quaternion turn; public float reach; }

        const float Fine=.0044f,Coarse=.011f;

        sealed class Cast
        {
            public readonly List<Vector3> points=new(),normals=new();
            public readonly List<Color> colours=new();
            public readonly List<int> body=new(),straw=new();

            public Mesh Mesh()
            {
                var mesh=new Mesh{name="Grazer dung",subMeshCount=2};
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                mesh.SetColors(colours);
                mesh.SetTriangles(body,0);
                mesh.SetTriangles(straw,1);
                return mesh;
            }
        }

        static readonly Mesh[] heaps=new Mesh[2*Shapes];
        static readonly Task<Cast>[] casts=new Task<Cast>[2*Shapes];

        // Null for the moment until it is shaped, which another thread does.
        internal static Mesh Heap(int shape,bool near)
        {
            int i=2*shape+(near?0:1);
            if(!heaps[i])
            {
                casts[i]??=Task.Run(()=>Form(shape,near?Fine:Coarse,near?110:0));
                if(!casts[i].IsCompleted) return null;
                heaps[i]=casts[i].Result.Mesh();
                heaps[i].hideFlags=HideFlags.HideAndDontSave;
            }
            return heaps[i];
        }

        // As a good of its own. The base colours are only for the drawing in the pack.
        internal static Mesh Ware(Wares.Finish finish,out Material[] used)
        {
            var shader=Resources.Load<Shader>("Dung");
            used=new[]{finish(0x66502f,0,.1f),finish(0xb79a62,0,.1f)};
            foreach(var m in used)
            {
                m.shader=shader;
                m.SetVector("_State",new Vector4(.45f,0,0,0));
            }
            for(int i=0;i<2*Shapes;i++) Heap(i/2,i%2==0);
            return Form(0,Fine,150).Mesh();
        }

        static List<Lump> Lumps(int shape,System.Random random)
        {
            float Any(float low,float high) => Lerp(low,high,(float)random.NextDouble());
            var lumps=new List<Lump>();
            void Add(float x,float y,float z,float half,float flat,float tilt=16)
            {
                var size=new Vector3(half*Any(.92f,1.22f),half*flat,half*Any(.84f,1.05f));
                lumps.Add(new Lump{at=new Vector3(x,y,z),half=size,reach=Max(size.x,Max(size.y,size.z)),
                    turn=Quaternion.Inverse(Quaternion.Euler(Any(-tilt,tilt),Any(0,360),Any(-tilt,tilt)))});
            }
            switch(shape)
            {
                case 0: // Dropped in one place, the last lumps on top
                    Add(-.012f,.010f,.004f,.066f,.44f,5);
                    Add(.052f,.013f,.026f,.040f,.66f); Add(.018f,.014f,.062f,.034f,.72f); Add(-.046f,.012f,.047f,.039f,.62f);
                    Add(-.070f,.011f,-.012f,.031f,.70f); Add(-.034f,.013f,-.055f,.042f,.60f); Add(.034f,.012f,-.046f,.036f,.68f);
                    Add(-.016f,.040f,.014f,.036f,.66f); Add(.026f,.036f,-.012f,.029f,.74f); Add(-.022f,.040f,-.026f,.024f,.76f);
                    break;
                case 1: // Let fall in a step, so it lies in a row and has come apart
                    Add(-.052f,.009f,-.006f,.044f,.52f,6); Add(.026f,.008f,.010f,.040f,.50f,6);
                    Add(-.080f,.013f,.020f,.030f,.74f); Add(-.045f,.014f,-.042f,.032f,.68f); Add(-.034f,.034f,.004f,.030f,.72f);
                    Add(.006f,.014f,-.022f,.027f,.80f); Add(.050f,.014f,-.014f,.032f,.70f); Add(.036f,.030f,.016f,.024f,.80f);
                    Add(.088f,.012f,.028f,.023f,.82f); Add(.012f,.010f,.056f,.019f,.86f);
                    break;
                default: // Soft from wet sedge. It spread, fold over fold
                    Add(0,.003f,0,.092f,.22f,2); Add(.014f,.013f,-.008f,.070f,.24f,4); Add(-.012f,.023f,.006f,.050f,.30f,6);
                    Add(.058f,.007f,.042f,.034f,.46f); Add(-.066f,.007f,-.036f,.036f,.42f); Add(.006f,.034f,-.006f,.029f,.44f);
                    Add(-.062f,.008f,.048f,.025f,.60f); Add(.050f,.010f,-.058f,.027f,.58f);
                    break;
            }
            // Crumbs that broke off and rolled a hand's breadth.
            for(int i=0;i<7;i++)
            {
                float a=Any(0,2*PI),r=Any(.092f,.128f),half=Any(.0055f,.0115f);
                Add(r*Cos(a),half*.35f,r*Sin(a),half,.8f,40);
            }
            return lumps;
        }

        static float Rough(Vector3 p)
        {
            p+=Vector3.one*7.3f;
            return PerlinNoise(p.x,p.y+p.z*.7f)+PerlinNoise(p.z+9.1f,p.x-p.y*.8f)-.94f;
        }

        // Metres to the surface, true near it and only roughly so further off.
        static float Distance(List<Lump> lumps,Vector3 p)
        {
            float d=1;
            foreach(var lump in lumps)
            {
                var q=p-lump.at;
                float far=q.magnitude-lump.reach;
                if(far>d+Blend) continue;
                if(far<.02f)
                {
                    q=lump.turn*q;
                    var a=new Vector3(q.x/lump.half.x,q.y/lump.half.y,q.z/lump.half.z);
                    var b=new Vector3(a.x/lump.half.x,a.y/lump.half.y,a.z/lump.half.z);
                    float k=a.magnitude;
                    far=k*(k-1)/Max(1e-4f,b.magnitude);
                }
                float mix=Max(Blend-Abs(d-far),0)/Blend;
                d=Min(d,far)-mix*mix*Blend*.25f;
            }
            if(Abs(d)<.014f) d+=.0052f*Rough(p*58)+.0026f*Rough(p*150);
            return Max(d,Floor-p.y);
        }

        static readonly Vector3[] corners={new(1,1,1),new(1,-1,-1),new(-1,1,-1),new(-1,-1,1)};
        static Vector3 Slope(List<Lump> lumps,Vector3 p)
        {
            const float e=.0012f;
            var n=Vector3.zero;
            foreach(var way in corners) n+=way*Distance(lumps,p+way*e);
            return n.sqrMagnitude>0?n.normalized:Vector3.up;
        }

        // One corner for each cell that the surface passes through, a face across each
        // edge of the lattice that it cuts.
        static Cast Form(int shape,float cell,int stalks)
        {
            var random=new System.Random(31+shape);
            var lumps=Lumps(shape,random);
            var from=new Vector3(-.15f,Floor-1.5f*cell,-.15f);
            int nx=CeilToInt(.30f/cell),ny=CeilToInt(.105f/cell),nz=nx;
            var field=new float[nx*ny*nz];
            var corner=new int[field.Length];
            int At(int x,int y,int z) => x+nx*(y+ny*z);
            // Blocks that lie well clear of the surface need one look only.
            const int block=5;
            for(int bz=0;bz<nz;bz+=block) for(int by=0;by<ny;by+=block) for(int bx=0;bx<nx;bx+=block)
            {
                float middle=Distance(lumps,from+new Vector3(bx+2,by+2,bz+2)*cell);
                bool clear=Abs(middle)>.016f+6*cell;
                for(int z=bz;z<Min(nz,bz+block);z++) for(int y=by;y<Min(ny,by+block);y++) for(int x=bx;x<Min(nx,bx+block);x++)
                    field[At(x,y,z)]=clear?middle:Distance(lumps,from+new Vector3(x,y,z)*cell);
            }
            var cast=new Cast();
            var (points,normals,colours,body,straw)=(cast.points,cast.normals,cast.colours,cast.body,cast.straw);
            for(int z=0;z<nz-1;z++) for(int y=0;y<ny-1;y++) for(int x=0;x<nx-1;x++)
            {
                var sum=Vector3.zero;
                int cuts=0;
                for(int a=0;a<8;a++) for(int axis=0;axis<3;axis++)
                {
                    if((a>>axis&1)!=0) continue;
                    int b=a|1<<axis;
                    float u=field[At(x+(a&1),y+(a>>1&1),z+(a>>2))],v=field[At(x+(b&1),y+(b>>1&1),z+(b>>2))];
                    if(u<0==v<0) continue;
                    var p=new Vector3(a&1,a>>1&1,a>>2);
                    p[axis]+=u/(u-v);
                    sum+=p;
                    cuts++;
                }
                if(cuts==0) continue;
                corner[At(x,y,z)]=points.Count;
                Point(from+(new Vector3(x,y,z)+sum/cuts)*cell);
            }
            void Point(Vector3 p)
            {
                var n=Slope(lumps,p);
                points.Add(p);
                normals.Add(n);
                float open=.5f*Clamp01(Distance(lumps,p+n*.006f)/.006f)+.5f*Clamp01(Distance(lumps,p+(n+Vector3.up)*.011f)/.016f);
                colours.Add(new Color(open,1,0,1));
            }
            for(int z=1;z<nz-1;z++) for(int y=1;y<ny-1;y++) for(int x=1;x<nx-1;x++)
            for(int axis=0;axis<3;axis++)
            {
                int i=At(x,y,z),j=axis==0?i+1:axis==1?i+nx:i+nx*ny;
                if(field[i]<0==field[j]<0) continue;
                int u=axis==0?nx:axis==1?nx*ny:1,v=axis==0?nx*ny:axis==1?1:nx;
                int a=corner[i-u-v],b=corner[i-v],c=corner[i],d=corner[i-u];
                if(field[i]>=0) (b,d)=(d,b);
                body.AddRange(new[]{a,b,c,a,c,d});
            }

            // Stalks as they came through, bitten to the length of a finger's breadth.
            int skin=points.Count;
            for(int i=0,trial=0;i<stalks && trial<20*stalks;trial++)
            {
                int root=random.Next(skin);
                var p=points[root];
                var n=normals[root];
                if(p.y<.002f || n.y<-.1f) continue;
                i++;
                float Any(float low,float high) => Lerp(low,high,(float)random.NextDouble());
                var way=Vector3.ProjectOnPlane(new Vector3(Any(-1,1),Any(-.4f,.4f),Any(-1,1)),n).normalized;
                float length=Any(.008f,.030f),half=Any(.0006f,.0013f),bend=Any(-14,14),lift=Any(0,1)<.3f?Any(.002f,.007f):0,shade=Any(0,.85f);
                const int steps=5;
                int first=points.Count;
                for(int k=0;k<steps;k++)
                {
                    n=Slope(lumps,p);
                    p-=n*Distance(lumps,p);
                    way=Vector3.ProjectOnPlane(Quaternion.AngleAxis(bend,n)*way,n).normalized;
                    var side=Vector3.Cross(n,way);
                    float end=k is 0 or steps-1?.55f:1,s=k/(steps-1f);
                    // Split blades lie flat. Both ends sink in unless one stands off.
                    var middle=p+n*(half*(k==0?-.6f:.25f)+lift*s*s);
                    Edge(middle-side*half*end,(n*.5f-side).normalized);
                    Edge(middle+n*half*.6f,n);
                    Edge(middle+side*half*end,(n*.5f+side).normalized);
                    if(k>0) for(int e=0;e<2;e++)
                    {
                        int q=first+3*(k-1)+e;
                        straw.AddRange(new[]{q,q+3,q+1,q+1,q+3,q+4});
                    }
                    p+=way*(length/(steps-1));
                }
                void Edge(Vector3 at,Vector3 normal)
                {
                    points.Add(at);
                    normals.Add(normal);
                    colours.Add(new Color(1,shade,0,1));
                }
            }
            return cast;
        }
    }
}
