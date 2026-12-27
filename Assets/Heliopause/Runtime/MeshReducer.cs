using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Triangles of one or more rigid parts. A face knows its paint and the bone
    // that carries it. Everything here runs off the main thread.
    internal sealed class Shape
    {
        internal struct Face
        {
            internal int A,B,C;
            internal byte Bone,Paint;
            internal readonly int this[int k] => k==0?A:k==1?B:C;
        }
        internal readonly List<Vector3> Points=new();
        internal readonly List<Face> Faces=new();

        internal void Add(Vector3[] points,int[] corners,byte bone,byte paint)
        {
            // Parts were split wherever a normal or a finish changed. Weld them.
            var seen=new Dictionary<(int,int,int),int>(points.Length);
            var place=new int[points.Length];
            for(int i=0;i<points.Length;i++) place[i]=-1;
            int Weld(int i)
            {
                if(place[i]>=0) return place[i];
                var p=points[i];
                var key=(Mathf.RoundToInt(p.x*2e4f),Mathf.RoundToInt(p.y*2e4f),Mathf.RoundToInt(p.z*2e4f));
                if(!seen.TryGetValue(key,out int at)) { seen[key]=at=Points.Count; Points.Add(p); }
                return place[i]=at;
            }
            for(int i=0;i+2<corners.Length;i+=3)
            {
                int a=Weld(corners[i]), b=Weld(corners[i+1]), c=Weld(corners[i+2]);
                if(a!=b && b!=c && c!=a) Faces.Add(new Face{A=a,B=b,C=c,Bone=bone,Paint=paint});
            }
        }

        // Average every point in a cell. Fast enough for a whole ship, and the
        // last few thousand triangles are left to Reduce.
        internal Shape Cluster(float cell)
        {
            var to=new Shape();
            var cells=new Dictionary<(int,int,int,int),int>();
            var sums=new List<(Vector3 sum,int n)>();
            var kept=new HashSet<(int,int,int)>();
            int Snap(int i,int bone)
            {
                var p=Points[i];
                var key=(Mathf.FloorToInt(p.x/cell),Mathf.FloorToInt(p.y/cell),Mathf.FloorToInt(p.z/cell),bone);
                if(!cells.TryGetValue(key,out int at)) { cells[key]=at=sums.Count; sums.Add(default); }
                sums[at]=(sums[at].sum+p,sums[at].n+1);
                return at;
            }
            foreach(var f in Faces)
            {
                int a=Snap(f.A,f.Bone), b=Snap(f.B,f.Bone), c=Snap(f.C,f.Bone);
                if(a==b || b==c || c==a) continue;
                // Rotate the smallest corner first, so a doubled sheet drops one.
                var key=a<b && a<c?(a,b,c):b<c?(b,c,a):(c,a,b);
                if(kept.Add(key)) to.Faces.Add(new Face{A=a,B=b,C=c,Bone=f.Bone,Paint=f.Paint});
            }
            foreach(var (sum,n) in sums) to.Points.Add(sum/n);
            return to;
        }

        // Quadric edge collapse, cheapest edges first. Rims and the borders
        // between paints are held by planes of their own. One pass on a job
        // thread leaves a copy behind at every number of faces asked for.
        internal sealed class Reduction : IDisposable
        {
            readonly Shape from;
            readonly Collapse job;
            readonly JobHandle handle;
            internal bool Done => handle.IsCompleted;

            internal Reduction(Shape from,int[] targets)
            {
                this.from=from;
                int n=from.Points.Count, m=from.Faces.Count;
                job=new Collapse
                {
                    targets=new(targets,Allocator.Persistent),worst=new(targets.Length,Allocator.Persistent),
                    points=new(n*(1+targets.Length),Allocator.Persistent),faces=new(m*(1+targets.Length),Allocator.Persistent),
                    paint=new(m,Allocator.Persistent),n=n,m=m
                };
                for(int i=0;i<n;i++) job.points[i]=from.Points[i];
                for(int i=0;i<m;i++) { var f=from.Faces[i]; job.faces[i]=new(f.A,f.B,f.C); job.paint[i]=f.Paint; }
                handle=job.Schedule();
            }

            // From the main thread, once Done.
            internal void Finish() => handle.Complete();

            // The shape at one target, and how far its surface moved at worst,
            // as a root mean square in metres.
            internal (Shape,float) Take(int k)
            {
                var to=new Shape();
                var map=new int[job.n];
                Array.Fill(map,-1);
                int Keep(int v) { if(map[v]<0) { map[v]=to.Points.Count; to.Points.Add(job.points[(k+1)*job.n+v]); } return map[v]; }
                for(int i=0;i<job.m;i++)
                {
                    var f=job.faces[(k+1)*job.m+i];
                    if(f.x>=0) to.Faces.Add(new Face{A=Keep(f.x),B=Keep(f.y),C=Keep(f.z),Bone=from.Faces[i].Bone,Paint=from.Faces[i].Paint});
                }
                return (to,Mathf.Sqrt(job.worst[k]));
            }

            public void Dispose()
            {
                handle.Complete();
                job.targets.Dispose(); job.worst.Dispose(); job.points.Dispose(); job.faces.Dispose(); job.paint.Dispose();
            }
        }

        struct Quadric
        {
            double a,b,c,d,e,f,g,h,i,j;
            internal static Quadric Plane(float3 n,double w,double k) => new() {
                a=k*n.x*n.x,b=k*n.x*n.y,c=k*n.x*n.z,d=k*n.x*w,e=k*n.y*n.y,f=k*n.y*n.z,g=k*n.y*w,h=k*n.z*n.z,i=k*n.z*w,j=k*w*w };
            internal void Add(in Quadric q)
            { a+=q.a;b+=q.b;c+=q.c;d+=q.d;e+=q.e;f+=q.f;g+=q.g;h+=q.h;i+=q.i;j+=q.j; }
            internal readonly double Error(float3 p)
            {
                double x=p.x,y=p.y,z=p.z;
                return math.max(0,a*x*x+2*b*x*y+2*c*x*z+2*d*x+e*y*y+2*f*y*z+2*g*y+h*z*z+2*i*z+j);
            }
            internal readonly bool Best(out float3 p)
            {
                double A=e*h-f*f, B=c*f-b*h, C=b*f-c*e, det=a*A+b*B+c*C;
                p=default;
                // Compared with its size, or a small part would look flat.
                double scale=a+e+h;
                if(math.abs(det)<1e-6*scale*scale*scale) return false;
                double D=a*h-c*c, E=b*c-a*f, F=a*e-b*b;
                p=new((float)(-(A*d+B*g+C*i)/det),(float)(-(B*d+D*g+E*i)/det),(float)(-(C*d+E*g+F*i)/det));
                return true;
            }
        }

        // A collapsed face is left behind with a first corner of -1.
        [BurstCompile]
        struct Collapse : IJob
        {
            struct Edge { internal float cost; internal int a,b,seal; }
            internal int n,m;
            [ReadOnly] internal NativeArray<int> targets;
            internal NativeArray<float3> points;
            internal NativeArray<int3> faces;
            [ReadOnly] internal NativeArray<byte> paint;
            internal NativeArray<float> worst;
            [NativeDisableContainerSafetyRestriction] NativeArray<Quadric> quadrics;
            [NativeDisableContainerSafetyRestriction] NativeArray<double> weight;
            [NativeDisableContainerSafetyRestriction] NativeArray<int> head,link,stamp;
            [NativeDisableContainerSafetyRestriction] NativeList<Edge> heap;

            float3 Normal(int3 f) => math.cross(points[f.y]-points[f.x],points[f.z]-points[f.x]);

            void Hold(int v,in Quadric q,double w)
            {
                var sum=quadrics[v];
                sum.Add(q);
                quadrics[v]=sum;
                weight[v]+=w;
            }

            public void Execute()
            {
                int live=m;
                quadrics=new(n,Allocator.Temp);
                weight=new(n,Allocator.Temp);
                head=new(n,Allocator.Temp);
                stamp=new(n,Allocator.Temp);
                link=new(m*3,Allocator.Temp);
                heap=new(m*3,Allocator.Temp);
                // The first face on each edge, or that face turned negative
                // where two paints meet, and how many faces share it.
                var rims=new NativeHashMap<int2,int2>(m*2,Allocator.Temp);
                for(int t=0;t<m;t++)
                {
                    var f=faces[t];
                    var cross=Normal(f);
                    float area=math.length(cross)*.5f;
                    if(area>1e-12f)
                    {
                        var normal=cross/(2*area);
                        var q=Quadric.Plane(normal,-math.dot(normal,points[f.x]),area);
                        Hold(f.x,q,area); Hold(f.y,q,area); Hold(f.z,q,area);
                    }
                    for(int k=0;k<3;k++)
                    {
                        int a=f[k], b=f[(k+1)%3];
                        var key=new int2(math.min(a,b),math.max(a,b));
                        if(!rims.TryGetValue(key,out var other)) { rims.Add(key,new(t,1)); continue; }
                        if(other.x>=0 && paint[other.x]!=paint[t]) other.x=-1-t;
                        rims[key]=new(other.x,other.y+1);
                    }
                }
                var edges=rims.GetKeyValueArrays(Allocator.Temp);
                for(int i=0;i<edges.Length;i++)
                {
                    var key=edges.Keys[i];
                    var use=edges.Values[i];
                    if(use.y==2 && use.x>=0) continue;
                    var edge=points[key.y]-points[key.x];
                    var side=math.normalizesafe(math.cross(edge,Normal(faces[use.x>=0?use.x:-1-use.x])));
                    var q=Quadric.Plane(side,-math.dot(side,points[key.x]),.5*math.lengthsq(edge));
                    Hold(key.x,q,0); Hold(key.y,q,0);
                }
                // Linked lists of the faces round each point.
                for(int i=0;i<n;i++) head[i]=-1;
                for(int c=0;c<link.Length;c++) { int v=faces[c/3][c%3]; link[c]=head[v]; head[v]=c; }
                for(int i=0;i<edges.Length;i++) Push(edges.Keys[i].x,edges.Keys[i].y);
                float most=0;
                int kept=0;
                while(kept<targets.Length)
                {
                    bool more=Pop(out var next);
                    while(kept<targets.Length && (live<=targets[kept] || !more))
                    {
                        worst[kept++]=most;
                        NativeArray<float3>.Copy(points,0,points,kept*n,n);
                        NativeArray<int3>.Copy(faces,0,faces,kept*m,m);
                    }
                    if(!more) break;
                    int x=next.a, y=next.b;
                    if(head[x]==-2 || head[y]==-2 || next.seal!=stamp[x]+stamp[y]) continue;
                    Cost(x,y,out var at);
                    if(Folds(x,y,at) || Folds(y,x,at)) continue;
                    most=math.max(most,next.cost);
                    points[x]=at;
                    Hold(x,quadrics[y],weight[y]);
                    int tail=-1;
                    for(int c=head[y];c>=0;c=link[c])
                    {
                        var f=faces[c/3];
                        if(f.x>=0) { f[c%3]=x; faces[c/3]=f; }
                        tail=c;
                    }
                    if(tail>=0) { link[tail]=head[x]; head[x]=head[y]; }
                    head[y]=-2;
                    int last=-1;
                    for(int c=head[x];c>=0;c=link[c])
                    {
                        var f=faces[c/3];
                        if(f.x>=0 && (f.x==f.y || f.y==f.z || f.z==f.x)) { f.x=-1; faces[c/3]=f; live--; }
                        // Unhook faces that are gone, so the walks stay short.
                        if(f.x>=0) last=c;
                        else if(last<0) head[x]=link[c];
                        else link[last]=link[c];
                    }
                    stamp[x]+=stamp[y]+1;
                    for(int c=head[x];c>=0;c=link[c])
                    {
                        // Each neighbour once: the corner that follows this one,
                        // and the one before it where the surface ends.
                        var f=faces[c/3];
                        Push(x,f[(c%3+1)%3]);
                        int before=f[(c%3+2)%3];
                        bool twice=false;
                        for(int o=head[x];o>=0 && !twice;o=link[o]) twice=o!=c && faces[o/3][(o%3+1)%3]==before;
                        if(!twice) Push(x,before);
                    }
                }
            }

            double Cost(int a,int b,out float3 at)
            {
                var q=quadrics[a];
                q.Add(quadrics[b]);
                double mass=weight[a]+weight[b]+1e-12;
                float3 p=points[a], r=points[b], mid=(p+r)*.5f;
                float reach=math.distancesq(p,r);
                if(!q.Best(out at) || math.distancesq(at,mid)>reach)
                {
                    at=mid;
                    double best=q.Error(mid), left=q.Error(p), right=q.Error(r);
                    if(left<best) { best=left; at=p; }
                    if(right<best) at=r;
                }
                // Mean squared distance, plus a whisper of length to order flats.
                return q.Error(at)/mass+1e-7*reach;
            }

            // Would a face beside this edge turn over?
            bool Folds(int v,int other,float3 at)
            {
                for(int c=head[v];c>=0;c=link[c])
                {
                    var f=faces[c/3];
                    if(f.x<0 || f.x==other || f.y==other || f.z==other) continue;
                    var before=Normal(f);
                    var after=math.cross((f.y==v?at:points[f.y])-(f.x==v?at:points[f.x]),(f.z==v?at:points[f.z])-(f.x==v?at:points[f.x]));
                    if(math.dot(before,after)<.2f*math.length(before)*math.length(after)) return true;
                }
                return false;
            }

            void Push(int a,int b)
            {
                var edge=new Edge{cost=(float)Cost(a,b,out _),a=a,b=b,seal=stamp[a]+stamp[b]};
                heap.Add(edge);
                int i=heap.Length-1;
                for(int up;i>0 && heap[up=(i-1)/2].cost>edge.cost;i=up) heap[i]=heap[up];
                heap[i]=edge;
            }

            bool Pop(out Edge edge)
            {
                edge=default;
                if(heap.Length==0) return false;
                edge=heap[0];
                var last=heap[^1];
                heap.Length--;
                if(heap.Length==0) return true;
                int i=0;
                for(int k;(k=2*i+1)<heap.Length;i=k)
                {
                    if(k+1<heap.Length && heap[k+1].cost<heap[k].cost) k++;
                    if(heap[k].cost>=last.cost) break;
                    heap[i]=heap[k];
                }
                heap[i]=last;
                return true;
            }
        }

        // One closed sleeve round a limb, pushed out to the outermost surface
        // in every direction. Buckles, seams and everything hidden inside are
        // gone, and the outline is still the real one.
        internal void Sleeve(Shape from,int bone,Vector3 low,Vector3 high,int rings,int sides)
        {
            var axis=(high-low).normalized;
            var x=Vector3.Cross(axis,Mathf.Abs(axis.z)>.7f?Vector3.up:Vector3.forward).normalized;
            var y=Vector3.Cross(axis,x);
            var seen=new List<(float r,float area,byte paint)>[rings*sides];
            for(int i=0;i<seen.Length;i++) seen[i]=new();
            float bottom=float.MaxValue, top=float.MinValue;
            foreach(var f in from.Faces)
            {
                if(f.Bone!=bone) continue;
                for(int k=0;k<3;k++)
                {
                    float s=Vector3.Dot(from.Points[f[k]]-low,axis);
                    bottom=Mathf.Min(bottom,s);
                    top=Mathf.Max(top,s);
                }
            }
            if(bottom>=top) return;
            float step=(top-bottom)/rings;
            foreach(var f in from.Faces)
            {
                if(f.Bone!=bone) continue;
                Vector3 a=from.Points[f.A], b=from.Points[f.B], c=from.Points[f.C];
                float area=Vector3.Cross(b-a,c-a).magnitude;
                // A long triangle belongs to every cell it crosses.
                int cuts=Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(area)/(.5f*step)),1,8);
                for(int i=0;i<=cuts;i++)
                for(int j=0;j<=cuts-i;j++)
                {
                    var d=a+(b-a)*((float)i/cuts)+(c-a)*((float)j/cuts)-low;
                    float s=Vector3.Dot(d,axis), u=Vector3.Dot(d,x), v=Vector3.Dot(d,y);
                    int ring=Mathf.Clamp((int)((s-bottom)/step),0,rings-1);
                    int side=Mathf.RoundToInt(Mathf.Atan2(v,u)/(2*Mathf.PI)*sides);
                    seen[ring*sides+(side%sides+sides)%sides].Add((Mathf.Sqrt(u*u+v*v),area/cuts,f.Paint));
                }
            }
            var radius=new float[seen.Length];
            var paint=new byte[seen.Length];
            for(int k=0;k<seen.Length;k++)
            {
                var cell=seen[k];
                if(cell.Count==0) continue;
                cell.Sort((p,q)=>p.r.CompareTo(q.r));
                float r=radius[k]=cell[(int)(.93f*(cell.Count-1))].r;
                var tally=new SortedDictionary<byte,float>();
                foreach(var hit in cell)
                    if(hit.r>.8f*r) { tally.TryGetValue(hit.paint,out float sum); tally[hit.paint]=sum+hit.area; }
                float most=-1;
                foreach(var (p,sum) in tally) if(sum>most) { most=sum; paint[k]=p; }
            }
            // Fill an empty direction from its neighbours round the ring.
            for(int ring=0;ring<rings;ring++)
            for(int side=0;side<sides;side++)
            {
                int k=ring*sides+side;
                if(seen[k].Count>0) continue;
                for(int off=1;off<sides && radius[k]==0;off++)
                {
                    int at=ring*sides+(side+(off%2==0?off/2:sides-(off+1)/2))%sides;
                    if(seen[at].Count>0) { radius[k]=radius[at]*.9f; paint[k]=paint[at]; }
                }
            }
            int first=Points.Count;
            // A ring at each end, pulled in a little, and one through each cell.
            for(int ring=-1;ring<=rings;ring++)
            for(int side=0;side<sides;side++)
            {
                int cell=Mathf.Clamp(ring,0,rings-1)*sides+side;
                float turn=2*Mathf.PI*side/sides, r=radius[cell]*(ring<0 || ring==rings?.72f:1);
                float s=ring<0?bottom:ring==rings?top:bottom+(ring+.5f)*step;
                Points.Add(low+axis*s+(x*Mathf.Cos(turn)+y*Mathf.Sin(turn))*r);
            }
            void Face(int a,int b,int c,int cell) => Faces.Add(new Face{A=a,B=b,C=c,Bone=(byte)bone,Paint=paint[cell]});
            for(int ring=0;ring<=rings;ring++)
            for(int side=0;side<sides;side++)
            {
                int next=(side+1)%sides, a=first+ring*sides+side, b=first+ring*sides+next, c=a+sides, d=b+sides;
                int cell=Mathf.Min(ring,rings-1)*sides+side;
                Face(a,b,c,cell);
                Face(b,d,c,cell);
            }
            int foot=Points.Count;
            Points.Add(low+axis*bottom);
            Points.Add(low+axis*top);
            for(int side=0;side<sides;side++)
            {
                int next=(side+1)%sides, last=first+(rings+1)*sides;
                Face(foot,first+next,first+side,side);
                Face(foot+1,last+side,last+next,(rings-1)*sides+side);
            }
        }

        // Smooth across gentle bends and keep real corners.
        internal (List<Vector3> points,List<Vector3> normals,List<Color32> tags,List<int> corners) Shade(float crease=.55f)
        {
            var points=new List<Vector3>(); var normals=new List<Vector3>(); var tags=new List<Color32>(); var corners=new List<int>();
            var side=new Vector3[Faces.Count];
            var head=new int[Points.Count];
            Array.Fill(head,-1);
            var link=new int[Faces.Count*3];
            for(int t=0;t<side.Length;t++)
            {
                var f=Faces[t];
                side[t]=Vector3.Cross(Points[f.B]-Points[f.A],Points[f.C]-Points[f.A]);
                link[3*t]=head[f.A]; head[f.A]=3*t;
                link[3*t+1]=head[f.B]; head[f.B]=3*t+1;
                link[3*t+2]=head[f.C]; head[f.C]=3*t+2;
            }
            var made=new Dictionary<(int,int,int,int,int),int>();
            for(int t=0;t<side.Length;t++)
            {
                var f=Faces[t];
                float size=side[t].magnitude;
                if(size<1e-14f) continue;
                for(int k=0;k<3;k++)
                {
                    int v=f[k];
                    var n=Vector3.zero;
                    for(int c=head[v];c>=0;c=link[c])
                    {
                        var other=side[c/3];
                        if(Faces[c/3].Bone==f.Bone && Vector3.Dot(other,side[t])>=crease*other.magnitude*size) n+=other;
                    }
                    n.Normalize();
                    var key=(v,f.Bone|f.Paint<<8,Mathf.RoundToInt(n.x*60),Mathf.RoundToInt(n.y*60),Mathf.RoundToInt(n.z*60));
                    if(!made.TryGetValue(key,out int at))
                    {
                        made[key]=at=points.Count;
                        points.Add(Points[v]);
                        normals.Add(n);
                        tags.Add(new Color32(f.Bone,f.Paint,0,0));
                    }
                    corners.Add(at);
                }
            }
            return (points,normals,tags,corners);
        }
    }
}
