using System;
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using static Unity.Mathematics.math;

namespace Heliopause
{
    [StructLayout(LayoutKind.Sequential)]
    struct GroundVertex
    {
        public float3 position, normal;
        public Color32 weather;
        public float4 cover;
        // Metres below the untouched surface, thickness of the loose layer,
        // the mark plus the hidden share of the sky, and one for spoil.
        public float4 ground;
        public float2 strata; // Slope-adjusted cover and hull displacement for the cut shader.

        internal struct Color32 { public byte r, g, b, a; }
    }

    // Dual contouring of one chunk. A vertex sits where the surface planes in
    // its cell meet, so a broken edge stays an edge. Every value depends only
    // on planet coordinates and the cell size. Two chunks that share a border
    // compute the same vertices there without knowing of each other.
    [BurstCompile(FloatPrecision.Standard,FloatMode.Strict)]
    struct GroundContour : IJob
    {
        [ReadOnly] public GroundField field;
        public int open;   // 4 x 4 squares, from one square outside the chunk
        public double x, z;
        public float y, cell;
        public int cells;
        public uint coarse;                         // Bit per neighbour that uses cells twice as large
        public NativeList<GroundVertex> vertices;
        public NativeList<int> indices;

        const int Apron=2;
        const float Mark=3;     // Tells the shader that this mesh has a TEXCOORD2
        const float size=GroundLedger.Chunk;
        int side, wide, half, grid;
        float step;
        // Scratch that exists only while the job runs.
        [NativeDisableContainerSafetyRestriction] NativeArray<float> values;
        [NativeDisableContainerSafetyRestriction] NativeArray<bool> intact, calm;
        [NativeDisableContainerSafetyRestriction] NativeArray<int> fine, parents, crossings, skies;
        [NativeDisableContainerSafetyRestriction] NativeList<float3x2> planes;
        [NativeDisableContainerSafetyRestriction] NativeList<float> lights;

        [NativeDisableContainerSafetyRestriction] NativeArray<GroundField.Column> columns;

        double X(int i) => x+i*(double)cell;
        double Z(int k) => z+k*(double)cell;
        float Y(int j) => y+j*cell;
        int At(int3 p) => ((p.y+Apron)*side+p.z+Apron)*side+p.x+Apron;

        internal bool IsOpen(int i,int k) => (open & (1<<(k*4+i)))!=0;

        bool Opened(double east,double north)
        {
            int i=(int)Math.Floor((east-x)/GroundField.Spacing)+1, k=(int)Math.Floor((north-z)/GroundField.Spacing)+1;
            return (uint)i<4 && (uint)k<4 && IsOpen(i,k);
        }

        public void Execute()
        {
            side=cells+Apron+1;
            wide=cells+Apron;
            half=wide/2;
            values=new NativeArray<float>(side*side*side,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
            intact=new NativeArray<bool>(side*side*side,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
            calm=new NativeArray<bool>(side*side*side,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
            columns=new NativeArray<GroundField.Column>(side*side,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
            crossings=new NativeArray<int>(3*side*side*side,Allocator.Temp);
            planes=new NativeList<float3x2>(8192,Allocator.Temp);
            step=max(.5f,cell);
            grid=(int)(size/step)+7;
            skies=new NativeArray<int>(grid*grid*grid,Allocator.Temp);
            lights=new NativeList<float>(1024,Allocator.Temp);
            for(int k=-Apron;k<=cells;k++)
            for(int i=-Apron;i<=cells;i++) columns[(k+Apron)*side+i+Apron]=field.At(X(i),Z(k));
            Fill();
            fine=new NativeArray<int>(wide*wide*wide,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
            parents=new NativeArray<int>(half*half*half,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
            for(int i=0;i<fine.Length;i++) fine[i]=-1;
            for(int i=0;i<parents.Length;i++) parents[i]=-1;
            for(int j=0;j<cells;j++)
            for(int k=0;k<cells;k++)
            for(int i=0;i<cells;i++)
            {
                var p=int3(i,j,k);
                int a=At(p);
                bool solid=values[a]<0;
                for(int axis=0;axis<3;axis++)
                {
                    var next=p;
                    next[axis]++;
                    int b=At(next);
                    if(values[b]<0!=solid) Edge(p,axis,solid,intact[a]&&intact[b]);
                }
            }
        }

        // Most of a chunk is plain rock or plain air. Ask first whether any
        // stroke comes near a small group of cells, then test one point of it
        // and keep that value where no surface can reach the others.
        void Fill()
        {
            int block=cell>.2f?2:4;
            float reach=.5f*(block-1)*1.733f*cell;
            for(int bj=-Apron;bj<=cells;bj+=block)
            for(int bk=-Apron;bk<=cells;bk+=block)
            for(int bi=-Apron;bi<=cells;bi+=block)
            {
                double cx=x+(bi+.5*(block-1))*cell, cz=z+(bk+.5*(block-1))*cell;
                float cy=y+(bj+.5f*(block-1))*cell;
                bool bare=field.Bare(cx,cy,cz,.5f*(block-1)*cell+GroundField.Near), plain=false;
                GroundField.Sample s=default;
                if(!bare && reach*1.25f+.35f<GroundField.Near)
                {
                    var c=field.At(cx,cz);
                    s=field.Evaluate(cx,cy,cz,c);
                    // The rule for standing ground changes at the top of the rock.
                    plain=abs(s.distance)>reach*1.25f+.35f && (s.touch>reach+2 || abs(cy-c.head)>reach*1.5f+.4f);
                }
                int3 end=min(int3(bi,bj,bk)+block-1,cells);
                for(int j=bj;j<=end.y;j++)
                for(int k=bk;k<=end.z;k++)
                for(int i=bi;i<=end.x;i++)
                {
                    int at=At(int3(i,j,k));
                    var column=columns[(k+Apron)*side+i+Apron];
                    var here=bare?new GroundField.Sample { distance=(Y(j)-column.height)*column.steep, touch=1e3f }:
                        plain?s:field.Evaluate(X(i),Y(j),Z(k),column);
                    float d=here.distance;
                    values[at]=d;
                    calm[at]=here.touch>1.8f*cell+.1f;
                    intact[at]=d<0==Y(j)<column.height;
                }
            }
        }

        void Edge(int3 p,int axis,bool solid,bool ground)
        {
            var u=int3(0);
            var v=int3(0);
            u[(axis+1)%3]=1;
            v[(axis+2)%3]=1;
            var a=p-u-v; var b=p-v; var d=p-u;
            // The terrain mesh still draws untouched ground in closed squares.
            if(ground && !Inside(a) && !Inside(b) && !Inside(p) && !Inside(d)) return;
            int i=Vertex(a), j=Vertex(b), k=Vertex(p), l=Vertex(d);
            if(!solid) (j,l)=(l,j);
            bool turn=lengthsq(vertices[i].position-vertices[k].position)>lengthsq(vertices[j].position-vertices[l].position);
            if(turn) { Face(i,j,l); Face(j,k,l); }
            else { Face(i,j,k); Face(i,k,l); }
        }

        void Face(int a,int b,int c)
        {
            if(a==b || b==c || c==a) return;
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        bool Inside(int3 c) => Opened(X(c.x)+cell*.5,Z(c.z)+cell*.5);

        // Along a coarser neighbour, use the vertex of the parent cell. The
        // neighbour computes that same vertex as one of its own, so the seam
        // closes without a transition mesh.
        bool Shared(int3 c)
        {
            if(coarse==0) return false;
            int3 low=select(select(int3(0),-1,c<2),-1,c<0), high=select(select(int3(0),1,c>=cells-2),0,c<0);
            for(int j=low.y;j<=high.y;j++)
            for(int k=low.z;k<=high.z;k++)
            for(int i=low.x;i<=high.x;i++)
                if((coarse>>((j+1)*9+(k+1)*3+i+1)&1)!=0) return true;
            return false;
        }

        int Vertex(int3 c)
        {
            if(Shared(c))
            {
                var p=(c+Apron)/2;
                int slot=(p.y*half+p.z)*half+p.x;
                if(parents[slot]<0)
                {
                    p=p*2-Apron;
                    parents[slot]=vertices.Length;
                    Build(X(p.x),Y(p.y),Z(p.z),cell*2,-1);
                }
                return parents[slot];
            }
            c+=Apron;
            int own=(c.y*wide+c.z)*wide+c.x;
            if(fine[own]<0)
            {
                c-=Apron;
                fine[own]=vertices.Length;
                Build(X(c.x),Y(c.y),Z(c.z),cell,At(c));
            }
            return fine[own];
        }

        static int3 Corner(int i) => int3(i&1,i>>1&1,i>>2&1);

        // One place where the surface crosses an edge, with its plane there.
        // Four cells share each edge, so the answer is kept.
        float3x2 Cross(double ex,float ey,double ez,int axis,float da,float db,float length,int slot)
        {
            if(slot>=0 && crossings[slot]>0) return planes[crossings[slot]-1];
            float3 along=0;
            along[axis]=length;
            float a=0, b=1, t=.5f, e=0;
            for(int n=0;n<4;n++)
            {
                // Bisect in turns, since a joint can be a step in the field.
                t=(n&1)==0?a+(b-a)*clamp(da/(da-db),.03f,.97f):.5f*(a+b);
                e=field.Distance(ex+along.x*t,ey+along.y*t,ez+along.z*t);
                if(abs(e)<.0015f) break;
                if(e<0==da<0) { a=t; da=e; }
                else { b=t; db=e; }
            }
            var q=along*t;
            var plane=float3x2(q,field.Gradient(ex+q.x,ey+q.y,ez+q.z,e,min(.05f,.12f*length)));
            if(slot<0) return plane;
            planes.Add(plane);
            crossings[slot]=planes.Length;
            return plane;
        }

        void Build(double ox,float oy,double oz,float size,int first)
        {
            // Eight corners and the twelve edges between them.
            Span<float> d=stackalloc float[8];
            Span<int> at=stackalloc int[8];
            bool untouched=true, crossed=false, quiet=true;
            for(int i=0;i<8;i++)
            {
                var corner=Corner(i);
                if(first>=0)
                {
                    at[i]=first+(corner.y*side+corner.z)*side+corner.x;
                    d[i]=values[at[i]];
                    untouched&=intact[at[i]];
                    quiet&=calm[at[i]];
                }
                else
                {
                    var o=(float3)corner*size;
                    var c=field.At(ox+o.x,oz+o.z);
                    var s=field.Evaluate(ox+o.x,oy+o.y,oz+o.z,c);
                    d[i]=s.distance;
                    untouched&=s.distance<0==oy+o.y<c.height;
                    quiet&=s.touch>1.8f*size+.1f;
                }
                crossed|=d[i]<0!=d[0]<0;
            }
            if(untouched && !Opened(ox+size*.5,oz+size*.5))
            {
                Border(ox,oy,oz,size);
                return;
            }
            float3x3 m=default;
            float3 mass=0, slope=0;
            int count=0;
            Span<float3> points=stackalloc float3[12], normals=stackalloc float3[12];
            for(int i=0;i<8;i++)
            for(int axis=0;axis<3;axis++)
            {
                int k=i|1<<axis;
                if(k==i || d[i]<0==d[k]<0) continue;
                var q=(float3)Corner(i)*size;
                if(quiet)
                {
                    // Nothing was cut here. The terrain is flat between nodes.
                    q[axis]+=size*d[i]/(d[i]-d[k]);
                    mass+=q;
                    count++;
                    continue;
                }
                var plane=Cross(ox+q.x,oy+q.y,oz+q.z,axis,d[i],d[k],size,first>=0?3*at[i]+axis:-1);
                points[count]=q+plane.c0;
                normals[count]=plane.c1;
                mass+=points[count++];
                slope+=plane.c1;
            }
            if(quiet && count>0)
            {
                var o=mass/count;
                double ex=ox+o.x, ez=oz+o.z;
                var c=field.At(ex,ez);
                field.Paint(ex,ez,out var up,out var paint,out float rock);
                Add(o+float3((float)(ox-x),oy-y,(float)(oz-z)),up,paint,float4(0,c.height-c.head,Mark,0),c.height,c.moved,c.steep,rock);
                return;
            }
            float3 p;
            if(!crossed || count==0)
            {
                // The large cell misses a detail that the small ones caught.
                p=size*.5f;
                for(int n=0;n<3;n++)
                {
                    float here=field.Distance(ox+p.x,oy+p.y,oz+p.z);
                    slope=field.Gradient(ox+p.x,oy+p.y,oz+p.z,here,.1f*size);
                    p=clamp(p-slope*here,0,size);
                }
            }
            else
            {
                mass/=count;
                float3 r=0;
                for(int i=0;i<count;i++)
                {
                    var n=normals[i];
                    float e=dot(n,points[i]-mass);
                    m.c0+=n*n.x;
                    m.c1+=n*n.y;
                    m.c2+=n*n.z;
                    r+=n*e;
                }
                float hold=.04f*count;
                m.c0.x+=hold;
                m.c1.y+=hold;
                m.c2.z+=hold;
                p=clamp(mass+mul(inverse(m),r),0,size);
            }
            Emit(ox+p.x,oy+p.y,oz+p.z,p+float3((float)(ox-x),oy-y,(float)(oz-z)),normalizesafe(slope,float3(0,1,0)),untouched);
        }

        void Emit(double ex,float ey,double ez,float3 local,float3 normal,bool untouched)
        {
            var c=field.At(ex,ez);
            var s=field.Evaluate(ex,ey,ez,c);
            field.Paint(ex,ez,out var up,out var cover,out float rock);
            float depth=c.height-ey;
            bool surface=abs(depth)<.012f && s.touch>.02f;
            // A fitted vertex can miss the crease between two terrain triangles
            // by centimetres. Keep the hillside paint when the cell is intact
            // and the nearest cut is farther away than that fit error.
            surface|=untouched && field.tube.active && s.touch>abs(depth)+.02f;
            if(surface) { normal=up; depth=0; }
            var inside=field.Evaluate(ex-normal.x*.05,ey-normal.y*.05f,ez-normal.z*.05,c);
            // Poured ground has no vegetation. Use its cover channel for the cuttings.
            if(inside.spoil) cover=(float4)field.ops[inside.fill-1].tint;
            float sky=Light(local+normal*.3f)*(.72f+.28f*normal.y);
            // Negative loose thickness marks the ice face for Strata.hlsl.
            bool ice=field.pit.active && (normal.y<.3f || ey>field.pit.low+RimePit.Landing+.2f) && !inside.spoil && abs(field.pit.Cut(ex,ey,ez,c.height))<.12f;
            Add(local,normal,cover,float4(depth,ice?-1:c.height-c.head,Mark+1-sky,inside.spoil?1:0),ey,c.moved,c.steep,rock,
                !inside.spoil && !ice && normal.y>.6f && abs(depth)<.04f?saturate(s.rim):0);
        }

        // Light changes slowly. Measure it on a coarse lattice in the open air
        // and blend, instead of sending rays from every vertex.
        float Light(float3 p)
        {
            var at=p/step+3;
            var low=clamp((int3)floor(at),0,grid-2);
            var t=saturate(at-low);
            float sum=0, total=1e-4f;
            for(int i=0;i<8;i++)
            {
                var corner=Corner(i);
                var w=select(1-t,t,corner==1);
                float weight=w.x*w.y*w.z;
                if(weight<.004f) continue;
                var key=low+corner;
                int slot=(key.y*grid+key.z)*grid+key.x;
                if(skies[slot]==0)
                {
                    double ex=x+(key.x-3)*(double)step, ez=z+(key.z-3)*(double)step;
                    float ey=y+(key.y-3)*step;
                    lights.Add(field.Distance(ex,ey,ez)>.02f?field.Sky(ex,ey,ez):-1);
                    skies[slot]=lights.Length;
                }
                float light=lights[skies[slot]-1];
                if(light<0) continue;
                sum+=weight*light;
                total+=weight;
            }
            return saturate(sum/total);
        }

        void Add(float3 local,float3 normal,float4 cover,float4 ground,float height,float moved,float steep,float rock,float rim=0)
        {
            // Height counts from the datum, as in the tiles. The shader paints by it.
            local.y+=y;
            vertices.Add(new GroundVertex
            {
                position=local, normal=normal, cover=cover, ground=ground,
                strata=float2(ground.y*smoothstep(.55f,.75f,steep),moved),
                weather=new GroundVertex.Color32 { r=(byte)(255*saturate(.57f+normal.y*.35f)),
                    // Tiles keep here how wet the ground lies. The shader knows that from the height.
                    g=(byte)(255*saturate(rock)),
                    // Blue above half identifies the island. Its upper range carries
                    // the distance fade across the lip on the actual ground mesh.
                    b=(byte)(255-112*rim),
                    // The floor of a hole in dry land is dry, however deep it is.
                    a=(byte)(height+max(0,ground.x)-moved>-OpenOcean.Draft?255:204) }
            });
        }

        // The last row stands exactly on the edge of the terrain triangles
        // that are still there.
        void Border(double ox,float oy,double oz,float size)
        {
            double cx=ox+size*.5, cz=oz+size*.5;
            bool west=Opened(cx-size,cz), east=Opened(cx+size,cz), south=Opened(cx,cz-size), north=Opened(cx,cz+size);
            if(!west && !east && !south && !north)
            {
                west=Opened(cx-size,cz-size)||Opened(cx-size,cz+size);
                east=!west;
                south=Opened(cx-size,cz-size)||Opened(cx+size,cz-size);
                north=!south;
            }
            double px=west?ox:east?ox+size:cx, pz=south?oz:north?oz+size:cz;
            // A free coordinate follows the surface through this cell, so that
            // a steep edge keeps one vertex per level.
            if(px==cx) px=Follow(ox,oy,pz,size,true);
            else if(pz==cz) pz=Follow(px,oy,oz,size,false);
            var c=field.At(px,pz);
            field.Paint(px,pz,out var up,out var cover,out float rock);
            Add(float3((float)(px-x),c.height-y,(float)(pz-z)),up,cover,float4(0,c.height-c.head,Mark,0),c.height,c.moved,c.steep,rock);
        }

        double Follow(double ox,float oy,double oz,float size,bool alongX)
        {
            float a=field.At(ox,oz).height, b=field.At(alongX?ox+size:ox,alongX?oz:oz+size).height, t=.5f;
            // Level ground has one cell per column. Steeper ground must stay
            // within the part of the edge that this cell covers.
            if(abs(b-a)>size*.25f) t=.5f*(saturate((oy-a)/(b-a))+saturate((oy+size-a)/(b-a)));
            return (alongX?ox:oz)+t*size;
        }
    }

    // Use the final triangles so a second scoop removes the clods it cuts
    // through. The detail mesh shares the ground material but never the collider.
    [BurstCompile(FloatPrecision.Standard,FloatMode.Strict)]
    struct SoilClods : IJob
    {
        [ReadOnly] internal GroundField field;
        internal int3 key;
        [ReadOnly] internal NativeList<GroundVertex> surface;
        [ReadOnly] internal NativeList<int> faces;
        internal NativeList<GroundVertex> vertices;
        internal NativeList<int> indices;

        public void Execute()
        {
            for(int i=0;i<faces.Length;i+=3)
            {
                var a=surface[faces[i]];
                var b=surface[faces[i+1]];
                var c=surface[faces[i+2]];
                if(a.weather.b+b.weather.b+c.weather.b>3*220 ||
                   a.ground.w+b.ground.w+c.ground.w>0) continue;
                var p=(a.position+b.position+c.position)/3;
                var n=cross(b.position-a.position,c.position-a.position);
                if(n.y<.65f*length(n) || n.y<.002f) continue;
                var rand=new Unity.Mathematics.Random((hash(int3(floor(p*64)))^hash(key)) | 1u);
                if(rand.NextFloat()>.34f || !field.HoseLip(key.x*(double)GroundLedger.Chunk+p.x,p.y,
                    key.z*(double)GroundLedger.Chunk+p.z)) continue;

                n=normalize(n);
                var along=normalize(cross(n,float3(0,0,1)));
                var across=cross(n,along);
                float radius=rand.NextFloat(.043f,.105f);
                a.ground.x=.10f; // Exposed soil rather than intact grass.
                Clod(a,p,n,along,across,radius,ref rand);
                if(rand.NextBool())
                    Clod(a,p+along*radius*.95f,n,along,across,radius*.52f,ref rand);
            }
        }

        void Clod(GroundVertex v,float3 p,float3 n,float3 along,float3 across,float r,ref Unity.Mathematics.Random rand)
        {
            int start=vertices.Length;
            float phase=rand.NextFloat(0,6.28f);
            v.position=p+r*(n*rand.NextFloat(.48f,.93f)+along*rand.NextFloat(-.3f,.3f));
            v.normal=n;
            vertices.Add(v);
            for(int j=0;j<5;j++)
            {
                sincos(phase+j*(2*PI/5),out float s,out float c);
                var side=along*c+across*(.78f*s);
                v.position=p+r*(side*rand.NextFloat(.62f,1.18f)+n*rand.NextFloat(.06f,.36f));
                v.normal=normalize(side+n*.54f);
                vertices.Add(v);
                v.position=p+r*(side*.73f-n*.65f);
                vertices.Add(v);
                int here=start+1+2*j, next=start+1+2*((j+1)%5);
                Triangle(start,here,next);
                Triangle(here,here+1,next);
                Triangle(next,here+1,next+1);
            }
        }

        void Triangle(int a,int b,int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }
    }
}
