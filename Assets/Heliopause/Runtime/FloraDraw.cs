using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Every root around an observer is considered in every frame and only some
    // are drawn. Workers choose them and write their matrices, one job for
    // each layer, while the main thread only submits the finished arrays.
    public sealed partial class FloraField
    {
        // How far plants keep their full shape and are drawn at all, against
        // the full picture. Everybody keeps the same plants and trunks.
        internal static float Shape=1, Distance=1;

        // One patch as the workers see it, relative to the ship in arc metres.
        struct Bed
        {
            public float3 offset;
            public int first,count;
            public float age;
            public uint close;
            // Shared time, for the plants that something has run over.
            public bool trodden;
            public double clock;
        }

        struct TreePose
        {
            public Vector3 position;
            public Quaternion rotation,stump;
        }

        // Three detail levels each for standing trees, logs and stumps.
        static int TreeSlots => LineCount*3;
        readonly Batch[] cutWillows=new Batch[2*TreeSlots];

        Batch CutBatch(int slot) => cutWillows[slot]??=new Batch(0,grazers);

        struct Shoot
        {
            public float3 root;
            public quaternion turn;
            public Vector2 brush;
            public Vector4 life;
            public float scale,coverage,mix,hidden;
            public int batch,contact;
        }

        [BurstCompile]
        struct Sprout : IJob
        {
            // Trees next to a player lean, fall and carry colliders, so the
            // main thread poses those. A zero rotation means the root is as grown.
            [ReadOnly] public NativeArray<TreePose> posed;
            [ReadOnly] public NativeArray<Bed> beds;
            [ReadOnly] public NativeArray<Hooves> hooves;
            public NativeArray<Specimen> plants;
            public NativeList<Shoot> shoots;
            public NativeList<Matrix4x4> poses;
            public NativeList<Vector4> weights,life;
            // For each mesh, where its instances begin and how many there are.
            public NativeArray<int2> ranges;
            public NativeArray<int> tally;
            public PlantView view;
            public quaternion inverse;
            public float3 camera;
            public SunClock sun;
            public double now;
            public float near,mid,far;
            public FixedList64Bytes<Vector2> matSpans;
            public float twoPixelRange;
            public bool meadow, pumpSet;
            public float2 pump;
            public float distantCoverage;
            public int species,firstLine,patches,treeSlots;

            public void Execute()
            {
                bool survey=view.cone==Vector3.zero;
                float margin=species==0?35:species==1?5:species==2?2.4f:1.6f;
                float shadows=mid*1.1f*(mid*1.1f), limit=far*far;
                // Regional.Canopy stops trusting recorded sites over the last 62 m.
                if(distantCoverage>0) limit=(far+62)*(far+62);
                int visible=0,crossing=0;
                shoots.Clear();
                for(int i=0;i<ranges.Length;i++) ranges[i]=default;
                for(int b=0;b<patches;b++)
                {
                    var bed=beds[b];
                    for(int i=bed.first;i<bed.first+bed.count;i++)
                    {
                        var plant=plants[i];
                        float3 p=(float3)plant.root+bed.offset;
                        quaternion turn=plant.rotation;
                        bool cut=false;
                        if(species==0 && math.any(((quaternion)posed[i].rotation).value!=0))
                        {
                            p=posed[i].position;
                            turn=posed[i].rotation;
                            cut=math.any(((quaternion)posed[i].stump).value!=0);
                        }
                        byte drawn=0;
                        if(Choose(in plant,in bed,p,turn,limit,margin,shadows,survey,out var shoot))
                        {
                            if(cut) shoot.batch+=treeSlots;
                            int lod=shoot.batch%3;
                            if(shoot.mix>0 && shoot.mix<1) crossing++;
                            visible++;
                            drawn=(byte)(1+lod+(shoot.mix>=.5f?1:0));
                            Add(shoot);
                            if(cut)
                            {
                                shoot.batch+=treeSlots;
                                shoot.root=(float3)plant.root+bed.offset;
                                shoot.turn=posed[i].stump;
                                Add(shoot);
                            }
                        }
                        if(plant.drawn==drawn) continue;
                        plant.drawn=drawn;
                        plants[i]=plant;
                    }
                }
                tally[0]=visible;
                tally[1]=crossing;
                Gather();
            }

            void Add(Shoot shoot)
            {
                if(shoot.mix<1) Count(shoot.batch);
                if(shoot.mix>0) Count(shoot.batch+1);
                shoots.Add(shoot);
            }

            void Count(int batch)
            {
                var range=ranges[batch];
                range.y++;
                ranges[batch]=range;
            }

            bool Choose(in Specimen plant,in Bed bed,float3 p,quaternion turn,float limit,float margin,
                float shadows,bool survey,out Shoot shoot)
            {
                shoot=default;
                if(plant.unsupported) return false;
                bool harmed=bed.trodden && plant.harm.Any;
                if(harmed && plant.harm.lost>.95f) return false;
                float hidden=plant.shy ? Shy.Hidden(in plant,in sun,now) : 0;
                if(hidden>.9f) return false;
                float3 delta=p-camera;
                float distance=math.lengthsq(delta);
                // Tree crowns viewed from above retain their silhouette well
                // beyond ground range.
                float range=species==0 ? distance-(1-VerticalTreeScale*VerticalTreeScale)*delta.y*delta.y : distance;
                if(range>=limit || !survey && !view.Visible(delta,distance,margin,shadows)) return false;
                if(pumpSet)
                {
                    // SitePump's frame fits a 27 cm radius at any yaw. Turf's
                    // outer tillers can cross the pan even with roots outside it.
                    float clearance=.27f+.45f*plant.scale;
                    if(math.lengthsq(p.xz-pump)<clearance*clearance) return false;
                }
                float end=far;
                if(twoPixelRange>0 && !plant.redArch)
                {
                    // Retain the usual soft fade, even for a small or bitten runner.
                    var dimensions=matSpans[plant.line-firstLine];
                    float span=dimensions.x;
                    if(hidden>0)
                    {
                        Shy.Pose(hidden,out float fold,out float tall,out _);
                        // Only the vertical part can stretch as the leaves fold.
                        span=math.sqrt(fold*fold*span*span+(tall*tall-fold*fold)*dimensions.y*dimensions.y);
                    }
                    end=math.min(end,twoPixelRange*plant.scale*span);
                    if(range>=end*end || end<=0) return false;
                }
                float reach=math.sqrt(range)/end;
                // A ragged limit keeps the meadow from ending on an arc.
                if(meadow) reach/=math.lerp(SedgeInner/SedgeOuter,1,Hash01(plant.lineageSite));
                else if(species==3) reach/=.80f+.20f*math.frac(plant.site*.754878f);
                // A broad crown must never turn into the shared hanging willow fans.
                bool distinct=species==0 && plant.line>=BaseLines;
                float coverage=distinct && distantCoverage>0
                    ? 1-Blend(.75f,1+62*distantCoverage/far,reach)
                    : 1-Blend(.75f,1,reach);
                float arrival=1;
                // Stagger late arrivals per plant, not per square. The opening
                // frame and plants prepared before the approach are complete.
                if(!survey && bed.age<.58f)
                {
                    float delay=.18f*math.frac(plant.site*.618034f);
                    arrival=Blend(delay,delay+.4f,bed.age);
                }
                // Fill only the missing grazing silhouette from an existing root.
                // Leave the actual plant's LOD, visibility and contact state alone.
                if(!distinct && distantCoverage>0 && coverage<1 && plant.ecology.LeafLoss<1)
                {
                    float grazing=1-Blend(.06f,.32f,math.abs(delta.y)*math.rsqrt(distance));
                    // The fans open while the real trunk still stands. Everything else sinks
                    // the whole tree into its root, as narrow fans alone hang in the sky.
                    float weight=1-coverage;
                    float size=distantCoverage*grazing*(1-Blend(far,far+62,reach*far))*arrival
                        *Blend(0,.25f,1-plant.ecology.LeafLoss);
                    if(size>.02f)
                    {
                        int slot=ranges.Length-1;
                        Count(slot);
                        // Keep a permanent lean per site. Thin reads the sign to
                        // exchange which fans narrow first, without another draw.
                        uint form=plant.lineageSite;
                        var lean=new Vector2((form>>8)&255,form>>24);
                        lean=(lean-Vector2.one*127.5f)*(.05f/127.5f);
                        shoots.Add(new Shoot {
                            batch=slot,root=p,turn=turn,scale=plant.scale*size,brush=lean,
                            coverage=(form&1)==0?weight:-weight,
                            life=plant.Life(species,harmed?plant.harm.Pack((int)plant.ecology.Mutation,bed.clock):(int)plant.ecology.Mutation)
                        });
                    }
                }
                coverage*=arrival;
                if(coverage<=0) return false;
                // Thin blades along each tuft's own approach to the horizon.
                // Keep submission and the flower handoff at their old distances.
                if(meadow && !plant.bloom) coverage*=1-.62f*Blend(.48f,1,reach);
                float metres=math.sqrt(distance);
                // Short sedge runners occupy fewer pixels. Keep the same
                // crossfades at the same apparent blade size.
                if(meadow && !plant.bloom) metres/=math.clamp(plant.scale,.42f,1);
                // Resolve the individual succulent leaves only inside a few
                // strides. Their dense skin becomes relief a little farther out.
                float closeUp=plant.ecology.Role==FloraRole.Cushion?near*(4f/18f):near;
                // Bare boughs need no close leaf detail. Only bias the first
                // fade: the far mesh casts no shadow and WillowShade takes
                // over at the actual distance from the eye.
                float detail=metres;
                if(plant.ecology.LeafLoss>0)
                    detail+=plant.ecology.LeafLoss*(1.1f*near+.45f*metres);
                int lod=detail<closeUp*1.1f?0:1;
                if(lod==0) metres=detail;
                float boundary=lod==0?closeUp:mid;
                int contact=0;
                float best=species==1?16:6.25f;
                for(uint rest=bed.close;rest!=0;rest&=rest-1)
                {
                    int k=math.tzcnt(rest);
                    float square=math.distancesq(p,hooves[k].site);
                    if(square>=best) continue;
                    best=square;
                    contact=k+1;
                }
                shoot=new Shoot {
                    root=p,turn=turn,scale=plant.scale,hidden=hidden,coverage=coverage,mix=Blend(.86f*boundary,1.1f*boundary,metres),
                    batch=(plant.redArch ? LinesPerSpecies : plant.shrub!=0 ? LinesPerSpecies+plant.shrub-1 :
                        plant.bloom ? LinesPerSpecies+plant.flowerForm : plant.line-firstLine)*3+lod,contact=contact,brush=plant.brush,
                    life=plant.Life(species,harmed?plant.harm.Pack((int)plant.ecology.Mutation,bed.clock):(int)plant.ecology.Mutation)
                };
                return true;
            }

            // Lay the instances of each mesh side by side, in root order.
            void Gather()
            {
                int total=0;
                for(int i=0;i<ranges.Length;i++)
                {
                    int count=ranges[i].y;
                    ranges[i]=new int2(total,0);
                    total+=count;
                }
                poses.ResizeUninitialized(total);
                weights.ResizeUninitialized(total);
                life.ResizeUninitialized(total);
                foreach(var shoot in shoots)
                {
                    float3 root=shoot.root,size=shoot.scale;
                    if(shoot.hidden>0)
                    {
                        Shy.Pose(shoot.hidden,out float fold,out float tall,out float sink);
                        size*=new float3(fold,tall,fold);
                        root-=math.rotate(shoot.turn,new float3(0,sink*shoot.scale,0));
                    }
                    Matrix4x4 pose=float4x4.TRS(math.rotate(inverse,root),math.mul(inverse,shoot.turn),size);
                    for(int next=0;next<2;next++)
                    {
                        float weight=shoot.coverage*(next==0?1-shoot.mix:shoot.mix);
                        if(next==0?shoot.mix>=1:shoot.mix<=0) continue;
                        int batch=shoot.batch+next;
                        var range=ranges[batch];
                        int at=range.x+range.y++;
                        ranges[batch]=range;
                        poses[at]=pose;
                        life[at]=shoot.life;
                        weights[at]=new Vector4(batch%3==1?-weight:weight,shoot.contact,shoot.brush.x,shoot.brush.y);
                    }
                }
            }
        }

        // Everything the workers need to know about one animal near the plants.
        struct Hooves
        {
            public float3 site;
            public float2 forward,drift;
            public float travel,scale,posture;
            public FixedList128Bytes<float4> feet;

            // Low blades brush the shins. Only a planted foot bears weight.
            public float2 Stroke(float3 delta)
            {
                var right=new float2(forward.y,-forward.x);
                float2 offset=delta.xz/scale;
                float x=math.dot(offset,right),z=math.dot(offset,forward),side=0,load=0;
                foreach(var hoof in feet)
                {
                    float dx=x-hoof.x,dz=z-hoof.y,d=dx*dx+dz*dz;
                    if(d>.16f) continue;
                    float contact=1-Blend(.005f,.16f,d);
                    side+=contact*math.clamp(7*dx,-1,1)*(.16f+.12f*travel);
                    load=math.max(load,hoof.z*(1-Blend(.002f,.052f,d)));
                }
                float swept=(1-Blend(.25f,.72f,math.abs(x)))*(1-Blend(.42f,1,math.abs(z)));
                float rest=math.abs(posture-math.saturate(posture));
                side+=swept*(.14f*travel+.24f*rest)*math.clamp(x*6,-1,1);
                return right*side+drift*(.12f*swept)+forward*(.19f*load);
            }
        }

        [BurstCompile]
        struct Bend : IJob
        {
            [ReadOnly] public NativeArray<Hooves> hooves;
            [ReadOnly] public NativeArray<Bed> beds;
            public NativeArray<Specimen> plants;
            // Set for each bed that still has a bent plant.
            public NativeArray<bool> bent;
            public float rise,release;
            public int patches;

            public void Execute()
            {
                for(int b=0;b<patches;b++)
                {
                    var bed=beds[b];
                    bool any=false;
                    for(int i=bed.first;i<bed.first+bed.count;i++)
                    {
                        var plant=plants[i];
                        float2 target=default,brush=plant.brush;
                        for(uint rest=bed.close;rest!=0;rest&=rest-1)
                        {
                            var hoof=hooves[math.tzcnt(rest)];
                            float3 delta=(float3)plant.root+bed.offset-hoof.site;
                            if(math.lengthsq(delta)<3.24f) target+=hoof.Stroke(delta);
                        }
                        float before=math.lengthsq(brush),after=math.lengthsq(target);
                        if(before==0 && after==0) continue;
                        if(after>.46f*.46f) target*=.46f/math.sqrt(after);
                        brush=math.lerp(brush,target,after>before?rise:release);
                        if(math.lengthsq(brush)<.000001f) brush=default;
                        else any=true;
                        plant.brush=brush;
                        plants[i]=plant;
                    }
                    bent[b]=any;
                }
            }
        }

        // The roots and working memory of one layer, reused every frame.
        sealed class Soil : IDisposable
        {
            public NativeArray<Specimen> plants;
            public NativeArray<TreePose> posed;
            readonly Patch[] pressed;
            NativeArray<Bed> beds;
            NativeArray<bool> bent;
            NativeArray<int2> ranges;
            NativeArray<int> tally;
            NativeList<Shoot> shoots;
            NativeList<Matrix4x4> poses;
            NativeList<Vector4> weights,life;
            JobHandle handle;

            public Soil(int species,int patches,int roots,int lines)
            {
                plants=new(patches*roots,Allocator.Persistent);
                posed=new(species==0?patches*roots:1,Allocator.Persistent);
                beds=new(patches,Allocator.Persistent);
                bent=new(patches,Allocator.Persistent);
                pressed=new Patch[patches];
                ranges=new(lines*3+(species==0?2*TreeSlots+1:0),Allocator.Persistent);
                tally=new(2,Allocator.Persistent);
                shoots=new(1024,Allocator.Persistent);
                poses=new(1024,Allocator.Persistent);
                weights=new(1024,Allocator.Persistent);
                life=new(1024,Allocator.Persistent);
            }

            public void Begin(FloraField field,Layer layer,int species,Vector3 camera)
            {
                int count=0;
                float now=Time.unscaledTime,half=layer.side*.5f;
                bool meadow=field.Meadow(species);
                float reach=meadow?SedgeOuter:layer.far;
                // Everything within the sphere around a patch has to pass, so
                // widen the test by its radius along and across the view cone.
                float spread=1+field.view.cone.magnitude;
                foreach(var patch in layer.patches)
                {
                    patch.submitted=false;
                    if(patch.count==0) continue;
                    // It fades in from here, once the nursery has all its meshes.
                    if(patch.nursing && (patch.nursing=!field.Equipped(patch))) patch.born=now;
                    var offset=new Vector3((float)(patch.x*(double)layer.side-field.east),-field.height,
                        (float)(patch.z*(double)layer.side-field.north));
                    // The sliding cache includes a prefetch ring. Trees still
                    // need contacts there, everything else can be left out.
                    if(species==0) field.PoseTrees(patch,layer,offset,camera);
                    var centre=offset+new Vector3(half,.5f*(patch.low+patch.high),half)-camera;
                    float radius=new Vector3(half,.5f*(patch.high-patch.low),half).magnitude+1;
                    if(species!=0)
                    {
                        float x=Mathf.Max(0,Mathf.Abs(centre.x)-half),z=Mathf.Max(0,Mathf.Abs(centre.z)-half);
                        if(x*x+z*z>=reach*reach) continue;
                    }
                    float margin=species==0?35+20:species==1?5:species==2?2.4f:1.6f, shadow=layer.mid*1.1f+radius;
                    if(field.shut || field.view.cone!=Vector3.zero &&
                        !field.view.Visible(centre,centre.sqrMagnitude,margin+radius*spread,shadow*shadow)) continue;
                    patch.submitted=true;
                    beds[count++]=new Bed{offset=offset,first=patch.first,count=patch.count,age=now-patch.born,
                        close=species is 0 or 4?0:field.Close(offset,layer.side),trodden=patch.trodden,clock=field.game.EcologyTime};
                }
                // Follow the deployed kit each frame so packing it uncovers the same grass.
                ref var kit=ref field.game.Drill.Portable;
                bool pumpSet=species==3 && kit.Set && kit.Site.World==field.world;
                handle=new Sprout {
                    pumpSet=pumpSet,
                    pump=pumpSet?new float2((float)(kit.Site.East-field.east),
                        (float)Math.IEEERemainder(kit.Site.North-field.north,2*Math.PI*OceanWorld.Radius)):default,
                    posed=posed,beds=beds,hooves=field.hooves,plants=plants,shoots=shoots,poses=poses,weights=weights,life=life,
                    ranges=ranges,tally=tally,view=field.view,inverse=field.forest.rotation,camera=camera,
                    // At 1080p two pixels subtend 2 / focal length in metres per metre.
                    matSpans=field.matSpans,
                    twoPixelRange=species==2 && field.matSpans.Length>0
                        ? 270f/Mathf.Tan(.5f*Mathf.Deg2Rad*field.game.eyes.fieldOfView) : 0,
                    near=layer.near*Shape,mid=layer.mid*Shape,far=reach*(species==0?1:Distance),meadow=meadow,
                    // Fade the silhouette above the horizon before dropping the extra range.
                    distantCoverage=species==0 && field.world==0 && field.view.cone!=Vector3.zero
                        ? 1-Blend(0,.12f,field.view.cone.normalized.y) : 0,
                    treeSlots=TreeSlots,
                    species=species,firstLine=species==4?LineCount:species*LinesPerSpecies,sun=field.sun,now=field.game.EcologyTime,
                    patches=count
                }.Schedule();
            }

            // Integrate in the simulation tick, including off-camera movement.
            // Per-root arc-space offsets survive camera turns and ship rotation.
            public void Brush(FloraField field,Layer layer,double x,double z,float dt)
            {
                int count=0;
                foreach(var patch in layer.patches)
                {
                    if(patch.count==0) continue;
                    var offset=new Vector3((float)(patch.x*(double)layer.side-x),-field.game.Local.Position.y,
                        (float)(patch.z*(double)layer.side-z));
                    uint close=field.Close(offset,layer.side);
                    if(close==0 && !patch.recovering) continue;
                    pressed[count]=patch;
                    beds[count++]=new Bed{offset=offset,first=patch.first,count=patch.count,close=close};
                }
                if(count==0) return;
                new Bend {
                    hooves=field.hooves,beds=beds,plants=plants,bent=bent,patches=count,
                    rise=1-Mathf.Exp(-18*dt),release=1-Mathf.Exp(-1.95f*dt)
                }.Run();
                for(int i=0;i<count;i++) pressed[i].recovering=bent[i];
            }

            public void Submit(FloraField field,Layer layer,int species)
            {
                handle.Complete();
                layer.visible=tally[0];
                layer.crossing=tally[1];
                int regular=species==0?ranges.Length-1:ranges.Length;
                if(species==0 && ranges[regular].y>0)
                {
                    var batch=field.distantWillows??=new Batch(0,field.grazers);
                    if(!batch.mesh) batch.mesh=FloraGeometry.DistantWillow(field.lines[0]);
                    batch.Draw(field.farParams,poses.AsArray(),weights.AsArray(),life.AsArray(),ranges[regular].x,ranges[regular].y);
                }
                for(int i=0;i<regular;i++)
                {
                    if(ranges[i].y==0) continue;
                    if(species==0 && i>=TreeSlots)
                    {
                        int slot=i-TreeSlots;
                        if(!field.cutsReady[slot%TreeSlots/3]) continue;
                        var batch=field.CutBatch(slot);
                        batch.Draw(i%3==2?field.farParams:field.nearParams,poses.AsArray(),weights.AsArray(),life.AsArray(),ranges[i].x,ranges[i].y);
                        continue;
                    }
                    int local=i/3;
                    int model=species switch {
                        4 => LineCount+local,
                        2 when local==LinesPerSpecies => ArchModel,
                        3 when local>=LinesPerSpecies => KnotFirst+local-LinesPerSpecies,
                        1 when local>=LinesPerSpecies => FirstKeepnut+local-LinesPerSpecies,
                        _ => species*LinesPerSpecies+local
                    };
                    field.Submit(model,i%3,poses.AsArray(),weights.AsArray(),life.AsArray(),ranges[i].x,ranges[i].y);
                }
            }

            public void Dispose()
            {
                handle.Complete();
                plants.Dispose();
                posed.Dispose();
                beds.Dispose();
                bent.Dispose();
                ranges.Dispose();
                tally.Dispose();
                shoots.Dispose();
                poses.Dispose();
                weights.Dispose();
                life.Dispose();
            }
        }

        NativeArray<Hooves> hooves;

        uint Close(Vector3 offset,int side)
        {
            uint close=0;
            for(int i=0;i<herd;i++)
            {
                var delta=grazingSites[i]-offset;
                if(delta.x>=-4 && delta.x<=side+4 && delta.z>=-4 && delta.z<=side+4) close|=1u<<i;
            }
            return close;
        }

        // Only stems within reach of a body and felled trunks move. A felled
        // one marks its patch, so the rest of the forest stays with the workers.
        void PoseTrees(Patch patch,Layer layer,Vector3 offset,Vector3 camera)
        {
            var plants=patch.plants;
            var posed=soils[0].posed.AsSpan().Slice(patch.first,patch.count);
            for(int i=0;i<posed.Length;i++)
            {
                ref var plant=ref plants[i];
                var p=plant.root+offset;
                if(!patch.cut && plant.solid==0 && Mathf.Min((p-camera).sqrMagnitude,p.sqrMagnitude)>52*52)
                {
                    posed[i]=default;
                    continue;
                }
                var turn=plant.rotation;
                Tree(ref plant,patch,layer.rows,ref p,camera,ref turn,out var stump);
                posed[i]=new TreePose {position=p,rotation=turn,stump=stump};
            }
        }

        void Submit(int line,int lod,NativeArray<Matrix4x4> poses,NativeArray<Vector4> weights,NativeArray<Vector4> life,int first,int count)
        {
            var batch=batches[line*3+lod];
            if(!batch.mesh)
            {
                // Out of sight every mesh comes from Raise. A flight that turns up
                // over other plants cannot wait for them.
                if(Nursed) return;
                // A turn may have overtaken the nursery during descent.
                int slot=line*3+lod;
                var pending=line<LineCount?seedlings[slot]:null;
                if(line<LineCount) seedlings[slot]=null;
                batch.mesh=pending is { IsCompleted:true } ? pending.Result.Finish() : Build(line,lod);
                Latecomers.Meshes++;
            }
            batch.Draw(lod==2?farParams:nearParams,poses,weights,life,first,count);
        }
    }
}
