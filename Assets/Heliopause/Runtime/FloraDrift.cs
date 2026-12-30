using System.Collections.Generic;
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
        readonly List<StandingTrunk> driftTrees=new();
        double3 driftBed;
        float driftRadius;
        Mesh driftMesh;

        void ClearDrift()
        {
            if(driftMesh) Destroy(driftMesh);
            driftMesh=null;
            driftCave=null;
            driftRadius=0;
        }

        // One opening per 640 m square. Ask from the hall or its approach,
        // in world metres. The radius includes the scattered outer leaves.
        internal bool WillowDrift(double east,double north,out double3 bed,out float radius)
        {
            bed=default;
            radius=0;
            if(LavaTubes.Of(OceanWorld.World,east,north) is not {} cave) return false;
            ref var tube=ref cave.tube;
            double x=tube.x+tube.hole.x,z=tube.z+tube.hole.z;
            if(math.lengthsq(new double2(x-east,z-north))>40*40) return false;
            if(cave!=driftCave)
            {
                ClearDrift();
                GroundLedger.PrepareTube(0,x,z,1);
                SolidTrunks(0,x,z,20,game.Flora,OceanWorld.OverlapsRock,driftTrees);
                driftCave=cave;
                double nearest=400;
                StandingTrunk source=default;
                foreach(var tree in driftTrees)
                {
                    double square=math.lengthsq(new double2(tree.East-x,tree.North-z));
                    if(square>nearest) continue;
                    nearest=square;
                    source=tree;
                }
                if(source.Radius<=0 || !GroundLedger.TryField(x,z,out var field)) return false;

                // Follow the hall back towards the mouth, off the fallen slabs.
                // Pick the shadier pocket on either side of that line.
                int hall=tube.rings.Length-3;
                var back=math.normalize(tube.rings[hall-1].at.xz-tube.hole.xz);
                float sky=1,level=tube.floor+tube.slabs[0].at.y;
                for(int i=-2;i<=2;i++)
                {
                    var delta=math.normalize(back+i*.42f*new float2(-back.y,back.x))*(tube.heap+.36f);
                    double a=x+delta.x,b=z+delta.y;
                    float y=GroundLedger.Floor(a,level+1.4f,b,level+4);
                    if(y<level-1 || y>level+.65f) continue;
                    float light=field.Ask(GroundField.Query.Sky,a,b,y+.08f);
                    if(light>=sky) continue;
                    sky=light;
                    driftBed=new double3(a,y,b);
                }
                if(sky>=1) return false;
                float supply=1-(float)math.sqrt(nearest)/20;
                driftRadius=1.05f+.35f*supply;
                var line=FloraLineage.For(0,0,source.Variant,source.Population);
                driftMesh=FloraGeometry.WillowLitter(line,field,driftBed,driftRadius,supply);
            }
            if(!driftMesh) return false;
            bed=driftBed;
            radius=driftRadius;
            return true;
        }

        void DrawDrift(Vector3 camera,Quaternion inv)
        {
            if(!WillowDrift(east+camera.x,north+camera.z,out var bed,out _)) return;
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

        internal static Mesh WillowLitter(FloraLineage line,GroundField field,double3 bed,float radius,float supply)
        {
            var litter=new FloraGeometry(line,1) { name="Wet Tidewillow leaves" };
            int count=64+(int)(160*supply);
            using var storage=new NativeArray<float3>(count*2,Allocator.TempJob);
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
            new SettleLeaves { field=field, bed=bed, points=ends }.Run();
            for(int i=0;i<count;i++)
            {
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
            if(litter.points.Count==0) return null;
            for(int i=0;i<litter.points.Count;i++)
            {
                litter.Shelter(i,-.32f,Vector3.up);
                var uv=litter.uv[i];
                uv.w=32;
                litter.uv[i]=uv;
            }
            return litter.Finish();
        }
    }
}
