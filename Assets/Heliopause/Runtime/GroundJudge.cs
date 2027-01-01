using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Decides for the owner of the ground what a stroke does. One wish after
    // the other is measured on a worker thread against the ground that the one
    // before it has left, so nobody is paid twice for the same earth, no client
    // reports its own find, and no frame waits for the count.
    [AutoStaticsCleanup]
    static partial class GroundJudge
    {
        internal const string FloorRefusal="This ground supports a floor. Dig farther away";

        // What came out of one stroke or went into a heap, in cubic metres.
        internal struct Yield
        {
            internal float soil, rock, spoil, ore, grade, poured;
            internal Matter best;
            internal string refusal;
            internal bool crumb;        // A piece that fell after the stroke
            internal float Volume => soil+rock+spoil+ore;
        }

        // A cone of loose earth takes this much more room than firm ground.
        internal const float Bulk=1.25f;
        internal const double Seam=60;
        const int Kinds=(int)Matter.Diamond+1, Crumbs=4;
        // The richest soil that running water has left gold in. A vein has more.
        internal const float Dust=.0601f;
        // Soil with a trace of gold in it, and with a crumb of another ore at most.
        internal static bool Dusty(in Yield got) => got.best==Matter.Gold && got.grade<2*Dust;

        // A machine can keep the fractions of several ores between strokes.
        [Serializable]
        internal struct Sample
        {
            public double volume, assay;
        }

        sealed class Case
        {
            internal int world;
            internal GroundChange wish;
            internal Action<Yield> done;
            internal Func<float> available;
            internal bool crumb, measure, rejected;
            internal Sample[] samples;
        }

        [NoAutoStaticsCleanup] static readonly LinkedList<Case> waiting=new();
        [NoAutoStaticsCleanup] static readonly List<Lode> near=new();
        static Case current;
        static byte stage;                  // 0 count, 1 heap, 2 crumbs
        static int struck;                  // Records when the question was put
        [NoAutoStaticsCleanup] static JobHandle handle;
        static GroundLedger.Plot plot;
        [NoAutoStaticsCleanup] static Count count;
        [NoAutoStaticsCleanup] static Pour pour;
        [NoAutoStaticsCleanup] static Sift sift;
        // Asks whether a finished heap may stay where it would lie. The game
        // knows where ships, pilots and depots are.
        [NoAutoStaticsCleanup] internal static Func<int,GroundChange,string> Veto;

        [NoAutoStaticsCleanup] internal static IslandStream Islands;

        internal static bool Idle => current==null && waiting.Count==0;

        internal static void Ask(int world,in GroundChange wish,Action<Yield> done,Func<float> available=null,Sample[] samples=null)
        {
            if(samples!=null && samples.Length!=Kinds) throw new ArgumentException(nameof(samples));
            waiting.AddLast(new Case { world=world, wish=wish, done=done, available=available, samples=samples });
            Tick();
        }

        // A rejected stroke still owes a receipt behind any earlier strokes.
        internal static void Reject(Action<Yield> done)
        {
            if(Idle) done(default);
            else waiting.AddLast(new Case { rejected=true, done=done });
        }

        // A blade first finds two strokes with identical loose volume. Run
        // the same survey on the worker, without touching either location.
        internal static void Measure(int world,in GroundChange wish,Action<Yield> done)
        {
            if(!wish.Fine) throw new ArgumentException(nameof(wish));
            waiting.AddLast(new Case { world=world, wish=wish, done=done, measure=true });
        }

        // Checks and machines that cannot wait for a worker.
        internal static Yield Now(int world,in GroundChange wish,Sample[] samples=null)
        {
            Yield sum=default;
            Ask(world,wish,got=>
            {
                got.soil+=sum.soil;
                got.rock+=sum.rock;
                got.spoil+=sum.spoil;
                got.grade=got.ore+sum.ore>0?(got.ore*got.grade+sum.ore*sum.grade)/(got.ore+sum.ore):0;
                if(sum.ore>got.ore) got.best=sum.best;
                got.ore+=sum.ore;
                got.poured+=sum.poured;
                got.refusal??=sum.refusal;
                sum=got;
            },samples:samples);
            while(!Idle)
            {
                handle.Complete();
                Tick();
            }
            return sum;
        }

        [NoAutoStaticsCleanup] static readonly Unity.Profiling.ProfilerMarker Cost=new("Heliopause.GroundJudge");
        internal static void Tick()
        {
            using var _=Cost.Auto();
            while(true)
            {
                if(current==null)
                {
                    if(waiting.Count==0) return;
                    current=waiting.First.Value;
                    waiting.RemoveFirst();
                    Begin();
                }
                if(current==null) continue;
                if(!handle.IsCompleted) { JobHandle.ScheduleBatchedJobs(); return; }
                handle.Complete();
                plot.readers--;
                plot=null;
                if(stage<2 && struck!=GroundLog.Order.Count)
                {
                    // A hull came down there meanwhile. Measure what is left.
                    if(stage==0) count.Dispose(); else pour.Dispose();
                    Begin();
                    continue;
                }
                if(stage==0) Dug();
                else if(stage==1) Poured();
                else Sifted();
            }
        }

        // Drop what has not been decided. The ground it was meant for is gone.
        internal static void Reset()
        {
            if(current!=null)
            {
                handle.Complete();
                plot.readers--;
                plot=null;
                if(stage==0) count.Dispose();
                else if(stage==1) pour.Dispose();
                else sift.Dispose();
            }
            var left=new List<Case>(waiting);
            if(current!=null && stage!=2) left.Insert(0,current);
            waiting.Clear();
            current=null;
            foreach(var c in left) if(!c.crumb) c.done(new Yield { refusal="" });
        }

        static GroundField Read(double x,double z,bool bare=true)
        {
            plot=GroundLedger.At(current.world,GroundLedger.For(current.world),(int)Math.Floor(x/GroundLedger.Chunk),(int)Math.Floor(z/GroundLedger.Chunk));
            plot.readers++;
            var field=plot.field;
            // A bank that is still sliding already belongs to whoever undercut it.
            field.rest=true;
            // Nor does what somebody has yet to finish count, this stroke itself above all.
            field.bare=bare;
            return field;
        }

        static void Begin()
        {
            var c=current;
            if(c.rejected)
            {
                current=null;
                c.done(default);
                return;
            }
            struck=GroundLog.Order.Count;
            // Only the world that is simulated here has plants and animals to
            // disturb, and a pilot who digs there is in it.
            if(!c.wish.On(c.world) || c.world!=OceanWorld.World || GroundLog.Full)
            {
                current=null;
                if(!c.crumb) c.done(!c.wish.Valid?default:new Yield { refusal=GroundLog.Full?
                    "This expedition has moved all the ground it can":"Not here yet. The host is on another world" });
                return;
            }
            // The count of metres starts again at the date line, and no lattice of
            // blocks fits on both sides of it. A stroke across would lie on two.
            string reason=Math.PI*Radius-Math.Abs(c.wish.Z)<Seam?"The ground cannot be surveyed at the date line":
                c.wish.Kind==GroundKind.Dig || c.wish.Fine?Veto?.Invoke(c.world,c.wish):null;
            if(reason!=null)
            {
                current=null;
                if(!c.crumb) c.done(new Yield { refusal=reason });
                return;
            }
            if(c.wish.Block)
            {
                var block=Islands?.Collect(c.world,c.wish)??default;
                current=null;
                c.done(block.ore>0 && (c.measure || GroundLedger.Commit(c.world,c.wish))?block:default);
                return;
            }
            if(!c.measure) c.wish=GroundLedger.Retain(c.world,c.wish);
            var op=GroundLedger.Shape(c.world,c.wish);
            double x=c.wish.X+c.wish.Run.x*.5, z=c.wish.Z+c.wish.Run.z*.5;
            var field=Read(x,z);
            stage=0;
            if(c.wish.Kind==GroundKind.Fill && !c.wish.Fine)
            {
                // More earth on a heap raises that heap, not a second beside it.
                var (x0,z0)=GroundLedger.Axis(c.world,c.wish);
                stage=1;
                pour=new Pour { field=field, x=x0, y=c.wish.Y, z=z0, run=c.wish.Run, volume=Volume(c.wish.Radius,c.wish.Run),
                    answer=new NativeArray<float>(6,Allocator.Persistent) };
                handle=pour.Schedule();
                return;
            }
            op.Reach(out var low,out var high);
            low.xz=math.max(low.xz,-15);
            high.xz=math.min(high.xz,op.run.xz+15);
            var extent=high-low;
            float step=math.max(.1f,math.pow(extent.x*extent.y*extent.z/24000,1/3f)), surface=field.At(x,z).height;
            Strata.Near(c.world,x,z,math.cmax(extent.xz)*.5f+1,near);
            count=new Count { field=field, op=op, x=op.x+low.x, y=op.y+low.y, z=op.z+low.z, step=step, size=(int3)math.ceil(extent/step),
                placer=Strata.Placer(c.world,x,z,surface), sand=Strata.Sand(c.world,x,z,surface), lodes=new NativeArray<Lode>(near.ToArray(),Allocator.Persistent),
                tally=new NativeArray<float>(Kinds+3+(c.samples==null?0:Kinds),Allocator.Persistent) };
            handle=count.Schedule();
        }

        static void Dug()
        {
            var c=current;
            var tally=count.tally;
            var got=new Yield { soil=tally[(int)Matter.Soil], rock=tally[(int)Matter.Rock], spoil=tally[(int)Matter.Spoil] };
            // Beside a real ore the dust is only dirt.
            float ore=0, dust=tally[Kinds+1];
            for(int i=(int)Matter.Quartz;i<Kinds;i++) ore+=tally[i];
            if(dust>0 && ore-dust>.02f*dust)
            {
                tally[(int)Matter.Gold]-=dust;
                tally[Kinds]-=tally[Kinds+2];
                got.soil+=dust;
            }
            for(int i=(int)Matter.Quartz;i<Kinds;i++)
            {
                got.ore+=tally[i];
                if(tally[i]>tally[(int)got.best]) got.best=(Matter)i;
            }
            got.grade=got.ore>0?tally[Kinds]/got.ore:0;
            got.poured=c.wish.Kind==GroundKind.Fill?tally[(int)Matter.Air]:0;
            got.crumb=c.crumb;
            if(c.measure)
            {
                count.Dispose();
                current=null;
                c.done(got);
                return;
            }
            // A floor can go up while the worker counts. Check on the owner
            // just before committing, never while replaying a saved stroke.
            if(c.wish.Kind==GroundKind.Dig && Homes.Ledger?.Undercuts(c.world,count.op)==true)
            {
                count.Dispose();
                current=null;
                if(!c.crumb) c.done(new Yield { refusal=FloorRefusal });
                return;
            }
            // A fine fill is measured here. Read the pilot's balance at commit
            // because another stroke can spend it while this one waits.
            if(got.poured>.002f && c.available!=null && !(got.poured<=c.available()))
            {
                count.Dispose();
                current=null;
                c.done(new Yield { refusal="Not enough earth. Use a smaller brush" });
                return;
            }
            // A stroke through empty air is not worth a record for ever.
            if(got.Volume+got.poured<=(c.wish.Fine?.002f:0) || !GroundLedger.Commit(c.world,c.wish))
            {
                count.Dispose();
                current=null;
                if(!c.crumb) c.done(default);
                return;
            }
            if(c.samples!=null)
            {
                for(int i=(int)Matter.Quartz;i<Kinds;i++)
                {
                    c.samples[i].volume+=tally[i];
                    c.samples[i].assay+=tally[Kinds+3+i];
                }
            }
            count.Dispose();
            if(c.crumb || c.wish.Filter>=Matter.Quartz || c.wish.Kind==GroundKind.Fill || c.wish.Fine && c.wish.Form!=GroundForm.Round || c.wish.Radius>1.7f || math.length(c.wish.Run)>6) { current=null; c.done(got); return; }
            // Neither is a shard hanging in the air worth looking at.
            stage=2;
            var op=GroundLedger.Shape(c.world,c.wish);
            var low=op.low-1.1f;
            var extent=op.high+1.1f-low;
            float step=math.max(.125f,math.pow(extent.x*extent.y*extent.z/(c.wish.Fine?26000:60000),1/3f));
            sift=new Sift { field=Read(op.x+op.run.x*.5,op.z+op.run.z*.5,false), x=op.x+low.x, y=op.y+low.y, z=op.z+low.z, step=step,
                size=(int3)math.ceil(extent/step), crumbs=new NativeArray<float4>(2*Crumbs,Allocator.Persistent) };
            handle=sift.Schedule();
            c.done(got);
        }

        static void Sifted()
        {
            var c=current;
            // Each piece that falls is one more small stroke in the list, so
            // nobody else has to look for it. It belongs to the same digger.
            for(int i=Crumbs-1;i>=0;i--)
            {
                float4 a=sift.crumbs[2*i], b=sift.crumbs[2*i+1];
                if(a.w<=0) continue;
                waiting.AddFirst(new Case { world=c.world, done=c.done, samples=c.samples, crumb=true, wish=c.wish.Fine ?
                    new GroundChange(GroundKind.Dig,GroundForm.Round,new double3(sift.x+a.x,sift.y+a.y,sift.z+a.z),b.xyz-a.xyz,a.w,0,c.wish.Time,only:c.wish.Filter) :
                    new GroundChange(GroundKind.Dig,sift.x+a.x,sift.y+a.y,sift.z+a.z,b.xyz-a.xyz,a.w,c.wish.Time) });
            }
            sift.Dispose();
            current=null;
        }

        static void Poured()
        {
            var c=current;
            var a=pour.answer;
            var got=new Yield { poured=a[0] };
            var heap=new GroundChange(GroundKind.Fill,pour.x+a[1],c.wish.Y+a[2],pour.z+a[3],c.wish.Run,a[4],c.wish.Time,added:Matter.Spoil);
            pour.Dispose();
            if(got.poured<=0 || !heap.Valid) got=new Yield { refusal="No room for more earth here" };
            else if(Veto?.Invoke(c.world,heap) is string reason) got=new Yield { refusal=reason };
            else if(!GroundLedger.Submit(c.world,heap)) got=default;
            current=null;
            c.done(got);
        }

        // A wish to pour names the place and a free heap of the right size.
        internal static GroundChange Heap(double x,double y,double z,float volume,float run,float yaw,uint time)
        {
            var axis=new float3(math.sin(yaw),0,math.cos(yaw))*run;
            float tan=math.tan(GroundField.Heap), radius=1;
            for(int i=0;i<12;i++) radius=math.pow(volume/(tan*(1.047f+run/radius)),1/3f);
            return new GroundChange(GroundKind.Fill,x,y,z,axis,radius,time,added:Matter.Spoil);
        }

        internal static float Volume(float radius,float3 run) =>
            math.tan(GroundField.Heap)*radius*radius*(1.047f*radius+math.length(run));

        // Counts the ground that a stroke would still find there.
        [BurstCompile(FloatPrecision.Standard,FloatMode.Strict)]
        struct Count : IJob
        {
            [ReadOnly] internal GroundField field;
            [ReadOnly] internal NativeArray<Lode> lodes;
            internal GroundOp op;
            internal double x, z;
            internal float y, step, placer, sand;
            internal int3 size;
            // Cubic metres by matter, then the sum of volume times grade, and both once more for gold dust in the soil.
            internal NativeArray<float> tally;

            internal void Dispose()
            {
                lodes.Dispose();
                tally.Dispose();
            }

            public void Execute()
            {
                // Only material inside the bit counts as drill cuttings. Blending
                // the wall on a repeat pass would otherwise yield fresh ore.
                bool drill=tally.Length>Kinds+3;
                bool blend=op.fine && !drill;
                float unit=step*step*step;
                for(int k=0;k<size.z;k++)
                for(int i=0;i<size.x;i++)
                {
                    double px=x+(i+.5)*step, pz=z+(k+.5)*step;
                    var c=field.At(px,pz);
                    for(int j=0;j<size.y;j++)
                    {
                        // Most of the box is out of reach of the new stroke.
                        // Ask about it first and about the history only then.
                        float py=y+(j+.5f)*step;
                        var p=new float3((float)(px-op.x),py-op.y,(float)(pz-op.z));
                        if(GroundField.Box(p,op)>0) continue;
                        if(op.kind==GroundKind.Fill)
                        {
                            // Only fine fills come here, and those melt into the ground.
                            float pile=GroundField.Pile(p,op,px,py,pz);
                            if(pile>=GroundField.Swell) continue;
                            float ground=field.Evaluate(px,py,pz,c).distance;
                            if(ground>=0 && GroundField.Pour(pile,ground,p,op)<0) tally[(int)Matter.Air]+=unit;
                            continue;
                        }
                        var grain=new GroundField.Grain();
                        float firm=GroundField.Cut(p,op,px,py,pz,c,false,ref grain), loose=GroundField.Cut(p,op,px,py,pz,c,true,ref grain);
                        if(!GroundField.CanCut(math.min(firm,loose),blend)) continue;
                        var s=field.Evaluate(px,py,pz,c);
                        if(s.distance>=0 || GroundField.AfterCut(s.distance,s.spoil?loose:firm,blend)<0) continue;
                        if(op.filter!=Matter.Air && GroundField.Boundary(op.filter,px,py,pz,c,s.spoil,lodes)>=0) continue;
                        var matter=Lode.At(px,py,pz,c.height,c.head,s.spoil,placer,lodes,out float grade,sand);
                        // Drill cuttings exclude loose gold dust, even in a mixed sample.
                        if(drill && matter==Matter.Gold && grade<=Dust) { matter=Matter.Soil; grade=0; }
                        tally[(int)matter]+=unit;
                        tally[Kinds]+=unit*grade;
                        if(drill) tally[Kinds+3+(int)matter]+=unit*grade;
                        if(matter!=Matter.Gold || grade>Dust) continue;
                        tally[Kinds+1]+=unit;
                        tally[Kinds+2]+=unit*grade;
                    }
                }
            }
        }

        // Loose earth from one place: it first rolls down to where it can lie,
        // then a cone rises there until it holds the given volume. Only the air
        // that it fills counts, so a second pour raises the same heap.
        [BurstCompile(FloatPrecision.Standard,FloatMode.Strict)]
        struct Pour : IJob
        {
            [ReadOnly] internal GroundField field;
            internal double x, z;
            internal float y, volume;
            internal float3 run;
            // Volume, then the crest from the place it was poured at, then the radius of the foot
            internal NativeArray<float> answer;

            internal void Dispose() => answer.Dispose();

            const int Side=56;

            // The floor under a point in the open, however many roofs are above.
            float Ground(double east,double north,float from,out float roof)
            {
                var c=field.At(east,north);
                float at=from;
                roof=from+3;
                for(int i=0;i<40 && field.Evaluate(east,at,north,c).distance<0;i++) at+=.15f;
                float up=at;
                for(int i=0;i<30 && up<at+4;i++)
                {
                    float d=field.Evaluate(east,up,north,c).distance;
                    if(d<=.02f && i>0) break;
                    up+=math.max(.1f,.6f*math.min(GroundField.Near,d));
                }
                roof=up;
                for(int i=0;i<200;i++)
                {
                    float d=math.min(GroundField.Near,field.Evaluate(east,at,north,c).distance);
                    if(d<=.004f) return at-d;
                    at-=math.max(.6f*d,.01f);
                }
                return at;
            }

            public void Execute()
            {
                float tan=math.tan(GroundField.Heap), length=math.length(run), bed=Ground(x,z,y+.25f,out _);
                double px=x, pz=z;
                // A steeper slope than its own cannot hold it.
                for(int step=0;step<24 && length<.01f;step++)
                {
                    float lowest=bed, best=0;
                    for(int i=0;i<8;i++)
                    {
                        math.sincos(i*math.PI/4,out float s,out float k);
                        float h=Ground(px+.35*k,pz+.35*s,bed+.25f,out _);
                        if(h<lowest) { lowest=h; best=i*math.PI/4; }
                    }
                    if(bed-lowest<.35f*tan*1.15f || bed-lowest>12) break;
                    px+=.35*math.cos(best);
                    pz+=.35*math.sin(best);
                    bed=lowest;
                }
                float free=math.pow(volume/(tan*1.047f),1/3f), half=math.min(14,1.5f*free+1.2f);
                float2 low=math.min(0,run.xz)-half, high=math.max(0,run.xz)+half;
                float grid=math.cmax(high-low)/Side, cell=math.max(.08f,grid);
                int2 size=(int2)math.ceil((high-low)/grid);
                var ground=new NativeArray<float>(size.x*size.y,Allocator.Temp);
                var ceiling=new NativeArray<float>(size.x*size.y,Allocator.Temp);
                var reach=new NativeArray<float>(size.x*size.y,Allocator.Temp);
                for(int k=0;k<size.y;k++)
                for(int i=0;i<size.x;i++)
                {
                    var q=low+(new float2(i,k)+.5f)*grid;
                    float t=length>0?math.saturate(math.dot(q,run.xz)/(length*length)):0;
                    reach[k*size.x+i]=math.distance(q,run.xz*t);
                    ground[k*size.x+i]=Ground(px+q.x,pz+q.y,bed+.35f,out float roof);
                    ceiling[k*size.x+i]=roof;
                }
                // Raise the crest until the cone is full.
                float from=bed-1.5f, to=bed+2.2f*free*tan+2, foot=bed, radius=0, held=0;
                for(int turn=0;turn<18;turn++)
                {
                    float crest=.5f*(from+to), full=Fill(crest,tan,grid,ground,ceiling,reach,out float lowest,out float wide);
                    if(full>volume) { to=crest; continue; }
                    from=crest;
                    held=full;
                    foot=lowest;
                    radius=wide;
                }
                if(held<.05f*volume || radius<.1f) return;
                answer[0]=held;
                answer[1]=(float)(px-x);
                answer[2]=foot+radius*tan-y;
                answer[3]=(float)(pz-z);
                answer[4]=radius;
            }

            // What a cone with this crest would add. Its foot is the lowest
            // ground that it can run down to without crossing a gap.
            float Fill(float crest,float tan,float grid,NativeArray<float> ground,NativeArray<float> ceiling,NativeArray<float> reach,
                out float lowest,out float wide)
            {
                lowest=crest;
                for(int n=0;n<ground.Length;n++)
                    if(ground[n]<crest-reach[n]*tan) lowest=math.min(lowest,ground[n]);
                wide=math.max(.05f,(crest-lowest)/tan);
                float sum=0;
                for(int n=0;n<ground.Length;n++)
                {
                    float face=math.min(ceiling[n],crest-math.sqrt(reach[n]*reach[n]+GroundField.Blunt*wide*wide)*tan);
                    sum+=math.max(0,face-ground[n]);
                }
                return sum*grid*grid;
            }
        }

        // Looks round a fresh cut for pieces that hang in the air or only hold
        // on by a blade too thin to carry them.
        [BurstCompile(FloatPrecision.Standard,FloatMode.Strict)]
        struct Sift : IJob
        {
            [ReadOnly] internal GroundField field;
            internal double x, z;
            internal float y, step;
            internal int3 size;
            // Two ends of each piece from the corner of the box, and its girth
            internal NativeArray<float4> crumbs;
            const float Thin=.085f;

            internal void Dispose() => crumbs.Dispose();

            int At(int3 p) => (p.y*size.z+p.z)*size.x+p.x;

            public void Execute()
            {
                int all=size.x*size.y*size.z;
                // 0 air, 1 a skin or a blade, 2 a body, 3 held by the ground around
                var kind=new NativeArray<byte>(all,Allocator.Temp);
                var queue=new NativeList<int3>(all/4,Allocator.Temp);
                for(int k=0;k<size.z;k++)
                for(int i=0;i<size.x;i++)
                {
                    double px=x+i*(double)step, pz=z+k*(double)step;
                    var c=field.At(px,pz);
                    for(int j=0;j<size.y;j++)
                    {
                        float d=field.Evaluate(px,y+j*step,pz,c).distance;
                        kind[At(new int3(i,j,k))]=(byte)(d>=0?0:d>-Thin?1:2);
                    }
                }
                for(int j=0;j<size.y;j++)
                for(int k=0;k<size.z;k++)
                for(int i=0;i<size.x;i++)
                {
                    var p=new int3(i,j,k);
                    if(math.all(p>0) && math.all(p<size-1) || kind[At(p)]==0) continue;
                    kind[At(p)]=3;
                    queue.Add(p);
                }
                // The body spreads through itself, then two cells into its skin.
                for(int n=0;n<queue.Length;n++) Spread(kind,queue,queue[n],2,false);
                for(int layer=0;layer<2;layer++)
                {
                    int end=queue.Length;
                    for(int n=0;n<end;n++) Spread(kind,queue,queue[n],1,false);
                }
                int found=0;
                for(int j=1;j<size.y-1 && found<Crumbs;j++)
                for(int k=1;k<size.z-1 && found<Crumbs;k++)
                for(int i=1;i<size.x-1 && found<Crumbs;i++)
                {
                    var p=new int3(i,j,k);
                    if(kind[At(p)] is 0 or 3) continue;
                    queue.Clear();
                    kind[At(p)]=0;
                    queue.Add(p);
                    for(int n=0;n<queue.Length;n++) Spread(kind,queue,queue[n],1,true);
                    if(queue.Length*step*step*step<.005f) continue;
                    if(!Wrap(queue,out var a,out var b)) continue;
                    crumbs[2*found]=a;
                    crumbs[2*found+1]=b;
                    found++;
                }
            }

            // Hold the neighbours of this kind, or take every loose one out.
            void Spread(NativeArray<byte> kind,NativeList<int3> queue,int3 p,byte what,bool take)
            {
                for(int j=-1;j<=1;j++)
                for(int k=-1;k<=1;k++)
                for(int i=-1;i<=1;i++)
                {
                    if(!take && math.abs(i)+math.abs(j)+math.abs(k)!=1) continue;
                    var q=p+new int3(i,j,k);
                    if(math.any(q<0) || math.any(q>=size)) continue;
                    byte here=kind[At(q)];
                    if(take?here is 0 or 3:here!=what) continue;
                    kind[At(q)]=(byte)(take?0:3);
                    queue.Add(q);
                }
            }

            // The stroke that takes a loose piece away: a line through its two
            // ends, wide enough for everything beside it.
            bool Wrap(NativeList<int3> cells,out float4 a,out float4 b)
            {
                float3 Furthest(float3 p)
                {
                    float3 best=p;
                    foreach(var cell in cells) if(math.distancesq(cell,p)>math.distancesq(best,p)) best=cell;
                    return best;
                }
                float3 head=Furthest(cells[0]), tail=Furthest(head), along=tail-head;
                float length=math.max(1e-3f,math.length(along)), girth=0;
                along/=length;
                foreach(var cell in cells) girth=math.max(girth,math.length((float3)cell-head-along*math.dot((float3)cell-head,along)));
                float radius=math.min(.9f,(girth+.6f)*step+.05f), pull=math.min(.5f*length*step,.6f*radius);
                a=new float4(head*step+along*pull,radius);
                b=new float4(tail*step-along*pull,radius);
                return length*step<4;
            }
        }
    }
}
