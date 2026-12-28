using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // What a hull keeps dry, measured from the triangles the ship is drawn with.
    // Outside is every place that air can reach from far away without passing a gap
    // narrower than a forearm. All else is hull: metal, voids and rooms behind
    // closed doors. The sea, the spray and the water on deck share this one answer,
    // so a new ship needs nothing but its model.
    internal sealed partial class HullVolume : IDisposable
    {
        internal const float Cell=.1f;
        // Clearance is kept to this distance, either side of the skin.
        internal const float Reach=1.2f;
        // Cells between the hull and the edge of the grid.
        const int Margin=5;

        internal readonly string Name;
        internal int3 Size { get; private set; }
        internal Vector3 Origin { get; private set; }
        // Signed clearance as a fraction of Reach, negative inside.
        internal NativeArray<short> Clearance => clearance;
        // The lowest surface in each column that water can lie on, how far the column
        // is inside the plan of the hull, the roof above that surface, and what water
        // does there: 1 on a deck, and as many metres more as its rim can hold back, .3 on
        // a side that rises from such a deck, and .3 more for each metre up to .9, 0 on an
        // outer side, where only the open sea can stand.
        internal NativeArray<float4> Deck => deck;
        NativeArray<short> clearance;
        NativeArray<float4> deck;
        Mesh.MeshDataArray meshes;
        NativeArray<float4x4> poses;
        JobHandle work;
        bool built;

        internal bool Ready => built || work.IsCompleted;

        internal static HullVolume Of(KestrelModel model)
        {
            var parts=new List<(Mesh,Matrix4x4)>();
            foreach(var part in model.Parts) parts.Add((part.Mesh,Matrix4x4.identity));
            if(!model.Type.Stern) return new(model.Type.Name,parts);
            // The stern gate is the one closure that is built in code.
            var rig=new GameObject("Stern gate at rest");
            var gate=new CargoRamp(rig.transform,false);
            Gather(rig.transform,parts);
            var volume=new HullVolume(model.Type.Name,parts);
            if(Application.isPlaying) { gate.Dispose(); UnityEngine.Object.Destroy(rig); }
            else UnityEngine.Object.DestroyImmediate(rig);
            return volume;
        }

        [AutoStaticsCleanup] static Mesh box;
        static Mesh Box
        {
            get
            {
                if(box) return box;
                box=new Mesh { name="Unit box", hideFlags=HideFlags.HideAndDontSave };
                var corners=new Vector3[8];
                for(int i=0;i<8;i++) corners[i]=new((i&1)-.5f,(i>>1&1)-.5f,(i>>2)-.5f);
                box.vertices=corners;
                box.triangles=new[]{0,2,1,1,2,3,4,5,6,5,7,6,0,1,4,1,5,4,2,6,3,3,6,7,0,4,2,2,4,6,1,3,5,3,7,5};
                return box;
            }
        }

        // The old rig stands in the scene as separate objects.
        internal static HullVolume Of(string name,params Transform[] roots)
        {
            var parts=new List<(Mesh,Matrix4x4)>();
            foreach(var root in roots) if(root) Gather(root,parts);
            return new(name,parts);
        }

        static void Gather(Transform root,List<(Mesh,Matrix4x4)> parts)
        {
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh=ShipDetail.PhysicalMesh(filter);
                if(!mesh || mesh.GetTopology(0)!=MeshTopology.Triangles) continue;
                var pose=filter.transform.localToWorldMatrix;
                if(mesh.isReadable) parts.Add((mesh,pose));
                // Plates that only the graphics chip still holds count as their box.
                else parts.Add((Box,pose*Matrix4x4.TRS(mesh.bounds.center,Quaternion.identity,mesh.bounds.size)));
            }
        }

        HullVolume(string name,List<(Mesh mesh,Matrix4x4 pose)> parts)
        {
            Name=name;
            var low=Vector3.positiveInfinity;
            var high=Vector3.negativeInfinity;
            poses=new(parts.Count,Allocator.Persistent);
            var shapes=new Mesh[parts.Count];
            for(int i=0;i<parts.Count;i++)
            {
                var (mesh,pose)=parts[i];
                shapes[i]=mesh;
                poses[i]=pose;
                var box=mesh.bounds;
                for(int k=0;k<8;k++)
                {
                    var p=pose.MultiplyPoint3x4(box.center+Vector3.Scale(box.extents,
                        new((k&1)*2-1,(k&2)-1,(k&4)*.5f-1)));
                    low=Vector3.Min(low,p);
                    high=Vector3.Max(high,p);
                }
            }
            Origin=low-Vector3.one*((Margin-.5f)*Cell);
            var span=(high-low)/Cell;
            Size=new int3(Mathf.CeilToInt(span.x),Mathf.CeilToInt(span.y),Mathf.CeilToInt(span.z))+2*Margin-1;
            clearance=new(Size.x*Size.y*Size.z,Allocator.Persistent);
            deck=new(Size.x*Size.z,Allocator.Persistent);
            meshes=Mesh.AcquireReadOnlyMeshData(shapes);
            work=new Survey { meshes=meshes, poses=poses, origin=Origin, size=Size, clearance=clearance, deck=deck }.Schedule();
            JobHandle.ScheduleBatchedJobs();
        }

        // Every reader needs the finished map. A ship that is already on the water waits for it.
        internal void Finish()
        {
            if(built) return;
            work.Complete();
            meshes.Dispose();
            poses.Dispose();
            built=true;
        }

        // Metres to the skin. Rooms and metal are negative.
        internal float Distance(Vector3 p)
        {
            var g=(float3)(p-Origin)/Cell;
            var q=math.clamp(g,0,(float3)Size-1.001f);
            var i=(int3)q;
            var t=q-i;
            float V(int x,int y,int z) => clearance[i.x+x+Size.x*(i.y+y+Size.y*(i.z+z))];
            float Row(int y,int z) => math.lerp(V(0,y,z),V(1,y,z),t.x);
            float d=math.lerp(math.lerp(Row(0,0),Row(1,0),t.y),math.lerp(Row(0,1),Row(1,1),t.y),t.z)*(Reach/short.MaxValue);
            return d+math.length(g-q)*Cell;
        }

        public void Dispose()
        {
            Finish();
            clearance.Dispose();
            deck.Dispose();
        }

        [BurstCompile]
        struct Survey : IJob
        {
            [ReadOnly] internal Mesh.MeshDataArray meshes;
            [ReadOnly] internal NativeArray<float4x4> poses;
            internal float3 origin;
            internal int3 size;
            [WriteOnly] internal NativeArray<short> clearance;
            [WriteOnly] internal NativeArray<float4> deck;

            [NativeDisableContainerSafetyRestriction] NativeArray<byte> touched, inside;
            // For the step from each cell to the next along one axis, where the first
            // and the last skin cross it. Zero in the second means a free way.
            [NativeDisableContainerSafetyRestriction] NativeArray<byte> first, last;
            [NativeDisableContainerSafetyRestriction] NativeArray<int> queue;
            int3 stride;
            int cells;

            public void Execute()
            {
                cells=size.x*size.y*size.z;
                stride=new(1,size.x,size.x*size.y);
                touched=new(cells,Allocator.Temp);
                first=new(cells*3,Allocator.Temp);
                last=new(cells*3,Allocator.Temp);
                for(int i=0;i<first.Length;i++) first[i]=255;
                for(int i=0;i<meshes.Length;i++) Cross(meshes[i],poses[i]);
                queue=new(cells,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
                Flood();
                Measure();
            }

            void Cross(Mesh.MeshData mesh,float4x4 pose)
            {
                var points=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
                mesh.GetVertices(points);
                for(int s=0;s<mesh.subMeshCount;s++)
                {
                    var part=mesh.GetSubMesh(s);
                    var corners=new NativeArray<int>(part.indexCount,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
                    mesh.GetIndices(corners,s);
                    for(int i=0;i+2<corners.Length;i+=3)
                        Cross((math.transform(pose,points[corners[i]])-origin)/Cell,
                            (math.transform(pose,points[corners[i+1]])-origin)/Cell,
                            (math.transform(pose,points[corners[i+2]])-origin)/Cell);
                    corners.Dispose();
                }
                points.Dispose();
            }

            // In cells, with their centres at whole numbers.
            void Cross(float3 a,float3 b,float3 c)
            {
                float3 u=b-a, v=c-a, n=math.cross(u,v);
                float length=math.length(n);
                if(!(length>1e-9f)) return;
                float3 low=math.min(a,math.min(b,c)), high=math.max(a,math.max(b,c));
                int3 from=math.max(0,(int3)math.floor(low+.5f)), to=math.min(size-1,(int3)math.floor(high+.5f));
                float level=math.dot(n,a), reach=.5f*math.csum(math.abs(n));
                bool small=math.csum(to-from)<=1;
                for(int z=from.z;z<=to.z;z++)
                for(int y=from.y;y<=to.y;y++)
                for(int x=from.x;x<=to.x;x++)
                    if(small || math.abs(math.dot(n,new float3(x,y,z))-level)<=reach) touched[x+stride.y*y+stride.z*z]=1;
                for(int axis=0;axis<3;axis++)
                {
                    if(math.abs(n[axis])<1e-6f*length) continue;
                    int p=(axis+1)%3, q=(axis+2)%3;
                    float inverse=1/n[axis];
                    int p1=math.min(size[p]-1,(int)math.floor(high[p])), q1=math.min(size[q]-1,(int)math.floor(high[q]));
                    for(int j=math.max(0,(int)math.ceil(low[q]));j<=q1;j++)
                    for(int i=math.max(0,(int)math.ceil(low[p]));i<=p1;i++)
                    {
                        float dp=i-a[p], dq=j-a[q];
                        float s=(dp*v[q]-dq*v[p])*inverse, t=(dq*u[p]-dp*u[q])*inverse;
                        if(s<-1e-4f || t<-1e-4f || s+t>1.0001f) continue;
                        float height=a[axis]+s*u[axis]+t*v[axis];
                        int cell=(int)math.floor(height);
                        if(cell<0 || cell>=size[axis]-1) continue;
                        int at=3*(cell*stride[axis]+i*stride[p]+j*stride[q])+axis;
                        byte mark=(byte)(1+(int)((height-cell)*253));
                        first[at]=(byte)math.min((int)first[at],mark);
                        last[at]=(byte)math.max((int)last[at],mark);
                    }
                }
            }

            int3 Place(int i) => new(i%size.x,i/size.x%size.y,i/stride.z);

            void Flood()
            {
                // A way is open where a whole cell beside it is free too, so that
                // seams, vents and the slots around doors do not let the sea in.
                var narrow=Grow(touched,1);
                var outside=new NativeArray<byte>(cells,Allocator.Temp);
                int head=0, end=0;
                queue[end++]=0;
                outside[0]=1;
                while(head<end)
                {
                    int i=queue[head++];
                    var p=Place(i);
                    for(int axis=0;axis<3;axis++)
                    for(int side=-1;side<=1;side+=2)
                    {
                        int k=p[axis]+side;
                        if(k<0 || k>=size[axis]) continue;
                        int j=i+side*stride[axis];
                        if(outside[j]!=0 || narrow[j]!=0) continue;
                        outside[j]=1;
                        queue[end++]=j;
                    }
                }
                // Then walk the last cells up to the skin itself, never through it.
                head=0;
                for(int step=0;step<4;step++)
                for(int stop=end;head<stop;)
                {
                    int i=queue[head++];
                    var p=Place(i);
                    for(int axis=0;axis<3;axis++)
                    for(int side=-1;side<=1;side+=2)
                    {
                        int k=p[axis]+side;
                        if(k<0 || k>=size[axis]) continue;
                        int j=i+side*stride[axis];
                        if(outside[j]!=0 || last[3*math.min(i,j)+axis]!=0) continue;
                        outside[j]=1;
                        queue[end++]=j;
                    }
                }
                // Legs, rails and lamps are solid enough to hide the water behind
                // them, and some fold away. Keep bodies more than two cells thick.
                inside=new(cells,Allocator.Temp);
                for(int i=0;i<cells;i++) inside[i]=outside[i];
                var thin=Grow(outside,1);
                head=end=0;
                for(int i=0;i<cells;i++) if(thin[i]==0) { inside[i]=2; queue[end++]=i; }
                for(int step=0;step<3;step++)
                for(int stop=end;head<stop;)
                {
                    int i=queue[head++];
                    var p=Place(i);
                    for(int axis=0;axis<3;axis++)
                    for(int side=-1;side<=1;side+=2)
                    {
                        int k=p[axis]+side;
                        if(k<0 || k>=size[axis]) continue;
                        int j=i+side*stride[axis];
                        if(inside[j]!=0) continue;
                        inside[j]=2;
                        queue[end++]=j;
                    }
                }
                for(int i=0;i<cells;i++) inside[i]=(byte)(inside[i]==2?1:0);
            }

            NativeArray<byte> Grow(NativeArray<byte> from,int by)
            {
                var a=new NativeArray<byte>(from,Allocator.Temp);
                for(int axis=0;axis<3;axis++)
                {
                    var b=new NativeArray<byte>(cells,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
                    for(int i=0;i<cells;i++)
                    {
                        int k=Place(i)[axis];
                        byte any=a[i];
                        for(int r=1;r<=by;r++)
                        {
                            if(k>=r) any|=a[i-r*stride[axis]];
                            if(k<size[axis]-r) any|=a[i+r*stride[axis]];
                        }
                        b[i]=any;
                    }
                    a.Dispose();
                    a=b;
                }
                return a;
            }

            void Measure()
            {
                // The crossings place the skin inside a cell. Three of them make a plane.
                const float Far=Reach/Cell;
                var far=new NativeArray<float>(cells,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
                for(int i=0;i<cells;i++)
                {
                    var p=Place(i);
                    bool within=inside[i]!=0;
                    float sum=0;
                    for(int axis=0;axis<3;axis++)
                    {
                        float best=9;
                        for(int side=-1;side<=1;side+=2)
                        {
                            int k=p[axis]+side;
                            if(k<0 || k>=size[axis]) continue;
                            int j=i+side*stride[axis];
                            if((inside[j]!=0)==within) continue;
                            int at=3*math.min(i,j)+axis;
                            float t=.5f;
                            // The outermost skin counts, seen from the open side.
                            if(last[at]!=0) t=((side>0)==within ? last[at]-1 : first[at]-1)/253f;
                            best=math.min(best,side>0 ? t : 1-t);
                        }
                        if(best<9) sum+=1/math.max(best*best,1e-4f);
                    }
                    far[i]=sum>0 ? 1/math.sqrt(sum) : Far;
                }
                for(int pass=0;pass<8;pass++)
                {
                    bool3 back=new((pass&1)!=0,(pass&2)!=0,(pass&4)!=0);
                    for(int c=0;c<size.z;c++)
                    for(int b=0;b<size.y;b++)
                    for(int a=0;a<size.x;a++)
                    {
                        var p=math.select(new int3(a,b,c),size-1-new int3(a,b,c),back);
                        int i=math.dot(p,stride);
                        float3 near=Far;
                        for(int axis=0;axis<3;axis++)
                        {
                            if(p[axis]>0 && inside[i-stride[axis]]==inside[i]) near[axis]=far[i-stride[axis]];
                            if(p[axis]<size[axis]-1 && inside[i+stride[axis]]==inside[i])
                                near[axis]=math.min(near[axis],far[i+stride[axis]]);
                        }
                        float low=math.cmin(near), high=math.cmax(near), middle=math.csum(near)-low-high;
                        float d=low+1;
                        if(d>middle)
                        {
                            float s=low+middle, e=low*low+middle*middle-1;
                            d=.5f*(s+math.sqrt(math.max(0,s*s-2*e)));
                            if(d>high)
                            {
                                s+=high;
                                e+=high*high;
                                d=(s+math.sqrt(math.max(0,s*s-3*e)))/3;
                            }
                        }
                        if(d<far[i]) far[i]=d;
                    }
                }
                for(int i=0;i<cells;i++)
                {
                    if(inside[i]!=0) far[i]=-far[i];
                    clearance[i]=(short)math.round(math.clamp(far[i]/Far,-1,1)*short.MaxValue);
                }
                Decks(far);
            }

            // Water stands on level metal of some size. Panes, rounded flanks and the
            // sills between them, however long, only let it run.
            NativeArray<bool> Holds(NativeArray<float> floor,float none)
            {
                const float Step=.16f, Slope=.045f;
                int columns=floor.Length;
                var level=new NativeArray<bool>(columns,Allocator.Temp);
                var side=new NativeArray<int>(4,Allocator.Temp);
                (side[0],side[1],side[2],side[3])=(1,-1,size.x,-size.x);
                for(int i=size.x;i<columns-size.x;i++)
                {
                    if(floor[i]==none) continue;
                    level[i]=true;
                    for(int k=0;k<4;k+=2)
                    {
                        float a=floor[i+side[k]], b=floor[i+side[k+1]];
                        if(a!=none && floor[i]-a>Step || b!=none && floor[i]-b>Step) level[i]=false;
                        // The foot of a wall climbs on one side only, a windscreen on both.
                        if(a!=none && b!=none && math.min(math.abs(a-floor[i]),math.abs(b-floor[i]))>Slope &&
                            a>floor[i]==floor[i]>b) level[i]=false;
                    }
                }
                // Half a metre wide somewhere, or it is a sill.
                var broad=new NativeArray<bool>(columns,Allocator.Temp);
                for(int z=2;z<size.z-2;z++)
                for(int x=2;x<size.x-2;x++)
                {
                    bool all=true;
                    for(int b=-2;b<=2 && all;b++)
                    for(int a=-2;a<=2;a++) all&=level[x+a+(z+b)*size.x];
                    broad[x+z*size.x]=all;
                }
                var holds=new NativeArray<bool>(columns,Allocator.Temp);
                var seen=new NativeArray<bool>(columns,Allocator.Temp);
                for(int start=0;start<columns;start++)
                {
                    if(!level[start] || seen[start]) continue;
                    int head=0, end=0;
                    bool wide=false;
                    queue[end++]=start;
                    seen[start]=true;
                    while(head<end)
                    {
                        int i=queue[head++];
                        wide|=broad[i];
                        for(int k=0;k<4;k++)
                        {
                            int j=i+side[k];
                            if(!level[j] || seen[j] || math.abs(floor[i]-floor[j])>Step) continue;
                            seen[j]=true;
                            queue[end++]=j;
                        }
                    }
                    if(wide) for(int i=0;i<end;i++) holds[queue[i]]=true;
                }
                return holds;
            }

            // Panes and lips rise from a deck, so what stands before them came over its
            // rim. An outer side has the sea itself at its foot.
            NativeArray<float> Belongs(NativeArray<float> floor,NativeArray<bool> holds,float none)
            {
                const int Reach=8;
                int columns=floor.Length, head=0, end=0;
                var side=new NativeArray<int>(4,Allocator.Temp);
                (side[0],side[1],side[2],side[3])=(1,-1,size.x,-size.x);
                var share=new NativeArray<float>(columns,Allocator.Temp);
                var foot=new NativeArray<float>(columns,Allocator.Temp);
                // What stands on a deck when the sea is far below: up to the lowest way out.
                var brim=new NativeArray<float>(columns,Allocator.Temp);
                for(int i=0;i<columns;i++) brim[i]=floor[i]==none ? none : 99;
                for(bool more=true;more;)
                {
                    more=false;
                    for(int pass=0;pass<2;pass++)
                    for(int n=0;n<columns;n++)
                    {
                        int i=pass==0 ? n : columns-1-n;
                        if(floor[i]==none) continue;
                        float low=99;
                        for(int k=0;k<4;k++)
                        {
                            int j=i+side[k];
                            low=math.min(low,j<0 || j>=columns ? none : brim[j]);
                        }
                        low=math.max(low,floor[i]);
                        if(low>=brim[i]) continue;
                        brim[i]=low;
                        more=true;
                    }
                }
                for(int i=0;i<columns;i++) if(holds[i]) { share[i]=1+math.min(brim[i]-floor[i],1.5f); foot[i]=floor[i]; queue[end++]=i; }
                for(int step=0;step<Reach;step++)
                for(int stop=end;head<stop;)
                {
                    int i=queue[head++];
                    for(int k=0;k<4;k++)
                    {
                        int j=i+side[k];
                        if(j<0 || j>=columns || floor[j]==none || share[j]>0 || floor[j]<floor[i]-.02f) continue;
                        foot[j]=foot[i];
                        share[j]=.3f+.3f*math.min(floor[j]-foot[j],2);
                        queue[end++]=j;
                    }
                }
                // A slope in the middle of a roof meets no sea. It belongs to the decks around it.
                var open=new NativeArray<bool>(columns,Allocator.Temp);
                head=end=0;
                for(int i=0;i<columns;i++) if(floor[i]==none) { open[i]=true; queue[end++]=i; }
                while(head<end)
                {
                    int i=queue[head++];
                    for(int k=0;k<4;k++)
                    {
                        int j=i+side[k];
                        if(j<0 || j>=columns || open[j] || share[j]>0) continue;
                        open[j]=true;
                        queue[end++]=j;
                    }
                }
                for(int i=0;i<columns;i++) if(!open[i] && share[i]==0) share[i]=.3f;
                return share;
            }

            void Decks(NativeArray<float> far)
            {
                const float None=-99, Clear=2.5f;
                int columns=size.x*size.z;
                var floor=new NativeArray<float>(columns,Allocator.Temp);
                var roof=new NativeArray<float>(columns,Allocator.Temp);
                int keel=size.y;
                for(int i=0;i<cells;i++) if(far[i]<0) keel=math.min(keel,Place(i).y);
                for(int z=0;z<size.z;z++)
                for(int x=0;x<size.x;x++)
                {
                    int c=x+z*size.x;
                    floor[c]=roof[c]=None;
                    int under=0;
                    for(int y=0;y<size.y-1;y++)
                    {
                        int i=x+stride.y*y+stride.z*z;
                        if(far[i]>=0 && far[i+stride.y]<0) under=y;
                        if(!(far[i]<0 && far[i+stride.y]>=0)) continue;
                        float top=origin.y+Cell*(y+far[i]/(far[i]-far[i+stride.y]));
                        roof[c]=top;
                        // Less than a hand of headroom holds no water worth drawing.
                        bool room=true;
                        for(int k=2;k<=3 && y+k<size.y;k++) room&=far[i+k*stride.y]>0;
                        // The sea passes below what hangs higher than it ever floats.
                        if(room && floor[c]==None && (under-keel)*Cell<Clear) floor[c]=top;
                    }
                }
                var share=Belongs(floor,Holds(floor,None),None);
                // How far inside or outside the plan each column lies, in both cases
                // with the nearest deck height carried out over the open water.
                var plan=new NativeArray<float>(columns,Allocator.Temp);
                for(int i=0;i<columns;i++) plan[i]=99;
                for(int z=0;z<size.z;z++)
                for(int x=0;x<size.x;x++)
                {
                    int c=x+z*size.x;
                    bool on=floor[c]!=None;
                    for(int dz=-6;dz<=6;dz++)
                    for(int dx=-6;dx<=6;dx++)
                    {
                        int a=x+dx, b=z+dz;
                        if(a<0 || b<0 || a>=size.x || b>=size.z || floor[a+b*size.x]!=None==on) continue;
                        plan[c]=math.min(plan[c],math.sqrt(dx*dx+dz*dz)-.5f);
                    }
                }
                for(int z=0;z<size.z;z++)
                for(int x=0;x<size.x;x++)
                {
                    int c=x+z*size.x;
                    bool on=floor[c]!=None;
                    // Averaged over a hand's breadth, or the rim would run in steps.
                    float edge=0;
                    int count=0;
                    for(int dz=-2;dz<=2;dz++)
                    for(int dx=-2;dx<=2;dx++)
                    {
                        int a=x+dx, b=z+dz;
                        if(a<0 || b<0 || a>=size.x || b>=size.z || dx*dx+dz*dz>5) continue;
                        float d=math.min(plan[a+b*size.x],6)*Cell;
                        edge+=floor[a+b*size.x]!=None ? d : -d;
                        count++;
                    }
                    edge/=count;
                    float height=floor[c], top=roof[c], kind=share[c], best=99;
                    if(!on)
                        for(int dz=-6;dz<=6;dz++)
                        for(int dx=-6;dx<=6;dx++)
                        {
                            int a=x+dx, b=z+dz;
                            if(a<0 || b<0 || a>=size.x || b>=size.z || floor[a+b*size.x]==None) continue;
                            float d=dx*dx+dz*dz;
                            if(d>=best) continue;
                            (best,height,top,kind)=(d,floor[a+b*size.x],roof[a+b*size.x],share[a+b*size.x]);
                        }
                    // The sign stays with the column, for those who only ask that.
                    deck[c]=new(height,on ? math.max(edge,.002f) : math.min(edge,-.002f),top,kind);
                }
            }
        }
    }
}
