using System.Collections.Generic;
using Stopwatch=System.Diagnostics.Stopwatch;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal bool ShowDrifts=true;
        LavaTubes.Cave driftCave;
        IEnumerator<Mesh> driftWork;
        int driftFrame=-1;
        double3 driftBed;
        float driftRadius;
        Mesh driftMesh;

        void ClearDrift()
        {
            driftWork?.Dispose();
            driftWork=null;
            if(driftMesh) Destroy(driftMesh);
            driftMesh=null;
            driftCave=null;
            driftRadius=0;
        }

        // As in Stem, use the standing trees already grown on the opened
        // ground. Wait for every patch before caching even a negative answer.
        bool DriftSource(double x,double z,out int line,out float supply)
        {
            var layer=layers[0];
            line=-1;
            supply=0;
            double nearest=400;
            for(int j=(int)math.floor((z-20)/TreeSide);j<=math.floor((z+20)/TreeSide);j++)
            for(int i=(int)math.floor((x-20)/TreeSide);i<=math.floor((x+20)/TreeSide);i++)
            {
                var patch=layer.At(i,j);
                if(patch.x!=i || patch.z!=j || patch.disturbed || patch.refill) return false;
                for(int k=0;k<patch.count;k++)
                {
                    ref readonly var tree=ref patch.plants[k];
                    double dx=i*(double)TreeSide+tree.root.x-x,dz=j*(double)TreeSide+tree.root.z-z;
                    double square=dx*dx+dz*dz;
                    if(square>nearest || game.Flora.confirmed.ContainsKey((world,seed,
                        i*layer.rows+tree.site%layer.rows,j*layer.rows+tree.site/layer.rows))) continue;
                    nearest=square;
                    line=tree.line;
                }
            }
            supply=1-(float)math.sqrt(nearest)/20;
            return true;
        }

        IEnumerator<Mesh> BuildDrift(double x,double z,FloraLineage line,float supply)
        {
            // Follow the hall back towards the mouth, off the fallen slabs.
            // Pick the shadier pocket on either side of that line.
            var tube=driftCave.tube;
            int hall=tube.rings.Length-3;
            var back=math.normalize(tube.rings[hall-1].at.xz-tube.hole.xz);
            float sky=1,level=tube.floor+tube.slabs[0].at.y;
            for(int i=-2;i<=2;i++)
            {
                yield return null;
                var delta=math.normalize(back+i*.42f*new float2(-back.y,back.x))*(tube.heap+.36f);
                double a=x+delta.x,b=z+delta.y;
                float y=GroundLedger.Floor(a,level+1.4f,b,level+4);
                if(y<level-1 || y>level+.65f) continue;
                if(!GroundLedger.TryField(x,z,out var field)) yield break;
                float light=field.Ask(GroundField.Query.Sky,a,b,y+.08f);
                if(light>=sky) continue;
                sky=light;
                driftBed=new double3(a,y,b);
            }
            if(sky>=1) yield break;
            driftRadius=1.05f+.35f*supply;
            yield return null;
            foreach(var mesh in FloraGeometry.WillowLitter(line,x,z,driftBed,driftRadius,supply))
                yield return mesh;
        }

        // A pending drift answers false. Drawing and fauna share one slice
        // per frame, starting well outside the 32 m draw distance.
        internal bool WillowDrift(double east,double north,out double3 bed,out float radius) =>
            WillowDrift(east,north,out bed,out radius,40);

        bool WillowDrift(double east,double north,out double3 bed,out float radius,float reach)
        {
            bed=default;
            radius=0;
            if(world!=OceanWorld.World || LavaTubes.Of(world,east,north) is not {} cave) return false;
            ref var tube=ref cave.tube;
            double x=tube.x+tube.hole.x,z=tube.z+tube.hole.z;
            if(math.lengthsq(new double2(x-east,z-north))>reach*reach) return false;
            if(cave!=driftCave || driftWork!=null)
            {
                if(driftFrame==Time.frameCount) return false;
                driftFrame=Time.frameCount;
                // Leave room in the 2 ms target for the final batch or mesh upload.
                long until=Stopwatch.GetTimestamp()+Stopwatch.Frequency/1500;
                if(cave!=driftCave)
                {
                    ClearDrift();
                    if(!GroundLedger.TryField(x,z,out var field) || !field.tube.active ||
                        !DriftSource(x,z,out int line,out float supply)) return false;
                    driftCave=cave;
                    if(line<0) return false;
                    driftWork=BuildDrift(x,z,lines[line],supply);
                }
                while(Stopwatch.GetTimestamp()<until)
                {
                    if(driftWork.MoveNext())
                    {
                        driftMesh=driftWork.Current;
                        if(!driftMesh) continue;
                    }
                    driftWork.Dispose();
                    driftWork=null;
                    break;
                }
            }
            if(!driftMesh) return false;
            bed=driftBed;
            radius=driftRadius;
            return true;
        }

        void DrawDrift(Vector3 camera,Quaternion inv)
        {
            if(!WillowDrift(east+camera.x,north+camera.z,out var bed,out _,80)) return;
            var p=new Vector3((float)(bed.x-east),(float)bed.y-height,(float)(bed.z-north));
            if((p-camera).sqrMagnitude<32*32)
                Graphics.RenderMesh(farParams,driftMesh,0,Matrix4x4.TRS(inv*p,inv,Vector3.one));
        }
    }

    public sealed partial class FloraGeometry
    {
        // Sample the same signed distance as the cave mesh. Reject steep rock
        // and unsupported ends instead of bridging a cut with a floating leaf.
        [BurstCompile]
        struct SettleLeaves : IJob
        {
            [ReadOnly] public GroundField field;
            public double3 bed;
            public NativeArray<float3> points;

            public void Execute()
            {
                for(int i=0;i<points.Length;i++)
                {
                    var p=points[i];
                    float y=(float)bed.y+.55f;
                    for(int j=0;j<14;j++)
                    {
                        float gap=field.Distance(bed.x+p.x,y,bed.z+p.z);
                        if(math.abs(gap)<.003f)
                        {
                            p.y=y-(float)bed.y;
                            points[i]=p;
                            break;
                        }
                        if(gap<0 || y<bed.y-.55) break;
                        y-=math.min(.3f,gap);
                    }
                }
            }
        }

        internal static IEnumerable<Mesh> WillowLitter(FloraLineage line,double x,double z,double3 bed,float radius,float supply)
        {
            var litter=new FloraGeometry(line,1) { name="Wet Tidewillow leaves" };
            int count=64+(int)(160*supply);
            using var storage=new NativeArray<float3>(count*2,Allocator.Persistent);
            var ends=storage;
            var random=new Unity.Mathematics.Random(line.Seed|1);
            for(int i=0;i<count;i++)
            {
                var p=Ray(random.NextFloat(0,2*Mathf.PI))*(random.NextFloat()*(radius-.24f));
                float3 half=Ray(random.NextFloat(0,2*Mathf.PI))*random.NextFloat(.09f,.21f)*line.Length;
                p.y=2;
                ends[2*i]=(float3)p-half;
                ends[2*i+1]=(float3)p+half;
            }
            // A dig can replace the native field between frames. Borrow it
            // only for this batch and keep the original random draw order.
            for(int start=0;start<ends.Length;start+=16)
            {
                yield return null;
                if(!GroundLedger.TryField(x,z,out var field)) yield break;
                var batch=ends.GetSubArray(start,math.min(16,ends.Length-start));
                new SettleLeaves { field=field, bed=bed, points=batch }.Run();
            }
            for(int i=0;i<count;i++)
            {
                if(i%8==0) yield return null;
                Vector3 a=ends[2*i],b=ends[2*i+1];
                var span=b-a;
                if(a.y>1 || b.y>1 || Mathf.Abs(span.y)>.5f*span.magnitude) continue;
                var side=Vector3.Cross(span,Vector3.up).normalized;
                float age=random.NextFloat();
                var tip=Color.Lerp(litter.light,new Color(.78f,.47f,.14f),age*.83f);
                float layer=(1-Mathf.Clamp01(a.magnitude/radius))*supply*random.NextFloat(0,.08f);
                var path=new Shoot(a+Vector3.up*(.016f+layer),span,
                    Vector3.up*random.NextFloat(.003f,.024f)+side*random.NextFloat(-.04f,.04f));
                litter.Blade(path,side,.15f*span.magnitude,.24f,age-.5f,litter.shade,tip,0,5,true,pairs:7);
            }
            if(litter.points.Count==0) yield break;
            for(int i=0;i<litter.points.Count;i++)
            {
                if(i%512==0) yield return null;
                litter.Shelter(i,-.32f,Vector3.up);
                var uv=litter.uv[i];
                uv.w=32;
                litter.uv[i]=uv;
            }
            yield return null;
            yield return litter.Finish();
        }
    }
}
