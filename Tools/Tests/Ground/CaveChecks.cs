#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Collections;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // The tubes of twenty flights by number: how far, how long, whether a pilot
    // fits through, and that host, guest and older flights keep their ground.
    // Tools/Tests/Relief/run.py --caves runs it, the picture views find with it.
    public static class CaveChecks
    {
        internal const int Seeds=20;

        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
            Debug.Log("PASS "+message);
        }

        // The nearest mouth, looking at whole rings of squares until none can be nearer.
        internal static LavaTubes.Cave Nearest(double east,double north,out double far)
        {
            LavaTubes.Cave best=null;
            far=double.MaxValue;
            for(int ring=0;ring<12 && (ring-1)*LavaSeek.Side<far;ring++)
            for(int i=-ring;i<=ring;i++)
            for(int k=-ring;k<=ring;k++)
            {
                if(Math.Max(Math.Abs(i),Math.Abs(k))!=ring) continue;
                if(LavaTubes.Of(0,east+i*(double)LavaSeek.Side,north+k*(double)LavaSeek.Side) is not {} cave) continue;
                double d=math.length(new double2(cave.tube.x-east,cave.tube.z-north));
                if(d<far) (far,best)=(d,cave);
            }
            return best;
        }

        // A point so many metres in, on the floor of the plan.
        internal static double3 Along(in LavaTube tube,float metres)
        {
            for(int i=0;i+1<tube.rings.Length;i++)
            {
                var a=tube.rings[i].at;
                var b=tube.rings[i+1].at;
                float step=math.length(b.xz-a.xz);
                if(i==0) metres+=math.length(a.xz);      // The first ring stands before the mouth
                if(metres<=step || i+2==tube.rings.Length)
                {
                    var p=math.lerp(a,b,math.saturate(metres/step));
                    return new double3(tube.x+p.x,tube.floor+p.y,tube.z+p.z);
                }
                metres-=step;
            }
            return default;
        }

        static float Gap(double3 p) => GroundLedger.At(0,GroundLedger.For(0)??GroundLedger.Drawn,(int)Math.Floor(p.x/8),(int)Math.Floor(p.z/8))
            .field.Ask(GroundField.Query.Gap,p.x,p.z,(float)p.y);

        // Every bit of the ground in and around a tube.
        static ulong Digest(in LavaTube tube)
        {
            ulong hash=14695981039346656037;
            for(float x=tube.low.x-3;x<=tube.high.x+3;x+=1.7f)
            for(float z=tube.low.z-3;z<=tube.high.z+3;z+=1.7f)
            for(float y=-2;y<=tube.high.y+1;y+=1.3f)
                hash=(hash^(uint)BitConverter.SingleToInt32Bits(Gap(new double3(tube.x+x,tube.floor+y,tube.z+z))))*1099511628211UL;
            return hash;
        }

        static string Bits(LavaTubes.Cave cave)
        {
            var t=cave.tube;
            var text=new System.Text.StringBuilder();
            void Add(float v) => text.Append(BitConverter.SingleToInt32Bits(v).ToString("x8"));
            text.Append($"{t.x},{t.z},");
            Add(t.floor); Add(t.length); Add(t.shaft);
            for(int k=0;k<3;k++) { Add(t.hole[k]); Add(t.low[k]); Add(t.high[k]); }
            foreach(var r in t.rings) { Add(r.half); Add(r.tall); for(int k=0;k<3;k++) Add(r.at[k]); }
            foreach(var s in t.slabs) for(int k=0;k<4;k++) { Add(s.turn.value[k]); if(k<3) { Add(s.at[k]); Add(s.half[k]); } }
            foreach(var s in cave.squares) { text.Append($"{s.x},{s.z},"); Add(s.gap); Add(s.low); Add(s.high); }
            return text.ToString();
        }

        public static void Run()
        {
            int workers=JobsUtility.JobWorkerCount;
            try
            {
                OceanWorld.World=0;
                ReliefMap.Use(2);
                LandingSite.Find(1);
                LavaTubes.Forget();
                var clock=Stopwatch.StartNew();
                var site=LandingSite.Current;
                LavaTubes.Of(0,site.East,site.North);
                Debug.Log($"RELIEF first square {clock.Elapsed.TotalMilliseconds:F1} ms with compiling");
                var caves=new List<LavaTubes.Cave>();
                var ways=new List<double>();
                for(uint seed=1;seed<=Seeds;seed++)
                {
                    var at=LandingSite.Find(seed);
                    var cave=Nearest(at.East,at.North,out double far);
                    if(cave==null) { Debug.Log($"RELIEF seed {seed} NO TUBE within {12*LavaSeek.Side} m of {at.East},{at.North}"); continue; }
                    var t=cave.tube;
                    ways.Add(far);
                    caves.Add(cave);
                    Debug.Log(FormattableString.Invariant($"RELIEF seed {seed} landing {at.East},{at.North} mouth {t.x},{t.z} distance {far:F0} m, length {t.length:F1} m, sill {t.floor:F1}, roof of the hall {t.hole.y:F1}, hole {2*t.shaft:F1} wide, {OceanWorld.IntactHeight(0,t.x+t.hole.x,t.z+t.hole.z,0)-t.floor-t.hole.y:F1} m of rock at the hole"));
                }
                int squares=0, found=0;
                clock.Restart();
                for(int i=-4;i<4;i++)
                for(int k=-4;k<4;k++,squares++) if(LavaTubes.Of(0,site.East+(i+.5)*LavaSeek.Side+40000,site.North+(k+.5)*LavaSeek.Side)!=null) found++;
                Debug.Log($"RELIEF {found} of {squares} squares elsewhere have a tube, {clock.Elapsed.TotalMilliseconds/squares:F1} ms a square on {workers} workers");
                ways.Sort();
                Check(caves.Count==Seeds,$"{caves.Count} of {Seeds} flights have a tube");
                Debug.Log($"RELIEF distances {string.Join(" ",ways.ConvertAll(w=>w.ToString("F0")))}");
                Check(ways[0]>60,$"No tube begins under a landing, the nearest is {ways[0]:F0} m away");
                Check(ways[^1]<2.65*600,$"The farthest is {ways[^1]:F0} m away, ten minutes on foot are 1590");

                // Another machine: nothing cached, other threads, another order.
                var first=caves.ConvertAll(Bits);
                LavaTubes.Forget();
                JobsUtility.JobWorkerCount=1;
                for(int i=caves.Count-1;i>=0;i--)
                    if(Bits(LavaTubes.Of(0,caves[i].tube.x,caves[i].tube.z))!=first[i]) throw new InvalidOperationException($"Tube {i} came out another one");
                JobsUtility.JobWorkerCount=workers;
                Check(true,"Every tube is the same to the last bit on one worker, in the other order");

                var narrow=new List<string>();
                for(int i=0;i<caves.Count;i++) if(caves.IndexOf(caves[i])==i) Walk(i+1,caves[i].tube,narrow);
                Check(narrow.Count==0,"A pilot fits through every tube "+string.Join("; ",narrow));
                Crew(caves[0].tube);
                Old(caves);
                Debug.Log("PASS completed");
            }
            catch(Exception e)
            {
                Debug.LogError("FAIL "+e);
                throw;
            }
            finally
            {
                JobsUtility.JobWorkerCount=workers;
                GroundLog.Reset();
                GroundLedger.Unload();
                ReliefMap.Use(0);
            }
        }

        // Floods the floor from the mouth in steps that boots can take, with room
        // for a suit, and asks how far in that leads. Then what is overhead.
        static void Walk(int seed,in LavaTube tube,List<string> narrow)
        {
            const float cell=.4f, climb=.5f;
            var t=tube;
            var floors=new Dictionary<(int,int),float>();
            var queue=new Queue<(int,int)>();
            float Floor(int i,int k,float from)
            {
                double x=t.x+i*cell, z=t.z+k*cell;
                float y=from+climb+.3f;
                if(Gap(new double3(x,y,z))<.02f) return float.NaN;
                for(int n=0;n<40;n++)
                {
                    float d=Gap(new double3(x,y,z));
                    if(d<=.02f) break;
                    y-=math.clamp(.7f*d,.02f,.3f);
                }
                bool room=math.abs(y-from)<=climb && Gap(new double3(x,y+1,z))>.3f && Gap(new double3(x,y+1.75f,z))>.08f;
                return room?y:float.NaN;
            }
            float start=(float)Along(t,1).y+.2f;
            var first=Along(t,1);
            var begin=((int)math.round((first.x-t.x)/cell),(int)math.round((first.z-t.z)/cell));
            floors[begin]=Floor(begin.Item1,begin.Item2,start);
            if(!float.IsNaN(floors[begin])) queue.Enqueue(begin);
            var goal=(float2)(Along(t,t.length-4.5f).xz-new double2(t.x,t.z));
            float near=float.MaxValue;
            while(queue.Count>0 && near>1)
            {
                var (i,k)=queue.Dequeue();
                near=math.min(near,math.distance(goal,new float2(i,k)*cell));
                foreach(var (a,b) in new[]{(1,0),(-1,0),(0,1),(0,-1)})
                {
                    var at=(i+a,k+b);
                    // Stay inside, the open slope before the mouth has no end.
                    if(floors.ContainsKey(at) || t.Smooth(new float3((i+a)*cell,floors[(i,k)]-t.floor+1,(k+b)*cell))>0) continue;
                    floors[at]=Floor(i+a,k+b,floors[(i,k)]);
                    if(!float.IsNaN(floors[at])) queue.Enqueue(at);
                }
            }
            double hx=tube.x+tube.hole.x, hz=tube.z+tube.hole.z;
            float land=OceanWorld.IntactHeight(0,hx,hz,0);
            var plot=GroundLedger.At(0,GroundLedger.Drawn,(int)Math.Floor(hx/8),(int)Math.Floor(hz/8)).field;
            float drop=land-plot.Ask(GroundField.Query.Top,hx,hz), sky=plot.Ask(GroundField.Query.Sky,hx,hz,tube.floor+tube.hole.y-1);
            var bend=Along(tube,13);
            float covered=OceanWorld.IntactHeight(0,bend.x,bend.z,0)-GroundLedger.At(0,GroundLedger.Drawn,(int)Math.Floor(bend.x/8),(int)Math.Floor(bend.z/8)).field.Ask(GroundField.Query.Top,bend.x,bend.z);
            Debug.Log(FormattableString.Invariant($"RELIEF walk {seed} comes within {near:F1} m of the far end over {floors.Count} places, hole {drop:F1} m deep with {sky:F2} sky, turf over the bend moved {covered:F2}"));
            if(near>1 || drop<4 || sky<.05f || math.abs(covered)>.3f) narrow.Add($"seed {seed}");
        }

        // The host digs in and pours. The guest gets the record at once, having
        // drawn nothing of the tube before.
        static void Crew(in LavaTube tube)
        {
            GroundLog.Reset();
            GroundLedger.Tubes(GroundLedger.Drawn,tube.x,tube.floor+2,tube.z);
            for(int i=0;i<200 && GroundLedger.Drawn.tubes.Count==0;i++) { System.Threading.Thread.Sleep(5); GroundLedger.Tubes(GroundLedger.Drawn,tube.x,tube.floor+2,tube.z); }
            var clock=Stopwatch.StartNew();
            Check(GroundLedger.Drawn.tubes.Count>0 && GroundLedger.Drawn.open.Count>0,$"The volume has {GroundLedger.Drawn.open.Count} squares and {GroundLedger.Drawn.chunks.Count} chunks of the tube");
            ulong untouched=Digest(tube);
            var room=Along(tube,9)+new double3(0,1.2,0);
            var ahead=Along(tube,10)-Along(tube,9);
            var side=math.normalize(new double3(ahead.z,0,-ahead.x));
            double wall=0;
            while(Gap(room+side*wall)>0 && wall<9) wall+=.1;
            var beyond=room+side*(wall+1.2);
            Check(Gap(beyond)<0,$"Rock stands {wall:F1} m beside the way");
            Submit(GroundKind.Dig,beyond,.9f);
            for(int i=0;i<4;i++) Submit(GroundKind.Dig,room+side*(wall+.3+.5*i),.9f);
            Check(Gap(beyond)>0 && Gap(room+side*(wall+.3))>0,"Digging breaks through the wall");
            var sill=Along(tube,5);
            var held=new[]{sill+new double3(0,.8,0),sill+new double3(0,1.6,0)};
            Check(Gap(held[0])>0 && Gap(held[1])>0,"The passage is open");
            for(int i=0;i<9;i++)
            for(int n=0;n<4;n++) Submit(GroundKind.Fill,sill+new double3(.3*(n-1.5),.6+.35*i,.2*(i%3-1)),1.6f);
            Check(Gap(held[0])<0 && Gap(held[1])<0,"Filling closes the passage");
            ulong host=Digest(tube);
            string record=GroundLog.Capture();
            GroundLog.Restore(record);
            Check(Digest(tube)==host && host!=untouched,"A guest who gets the record stands on the same ground to the last bit");
            for(int i=0;i<600 && GroundLedger.For(0).crowded.Count>0;i++) { GroundLedger.Tend(); System.Threading.Thread.Sleep(5); }
            Check(GroundLedger.For(0).crowded.Count==0 && Gap(held[0])<0 && Gap(held[1])<0 && Gap(beyond)>0,"Thinned lists keep the filled passage and the new way");
            GroundLog.Reset();
            Check(Digest(tube)==untouched,"A new flight finds the tube as it was");
            Debug.Log($"RELIEF crew part {clock.ElapsedMilliseconds} ms");
        }

        static void Submit(GroundKind kind,double3 p,float radius)
        {
            if(!GroundLedger.Submit(0,new GroundChange(kind,p.x,p.y,p.z,float3.zero,radius,0,false,kind==GroundKind.Fill?Matter.Spoil:Matter.Air)))
                throw new InvalidOperationException($"{kind} refused");
        }

        // The lands of older flights hold no tube, even where the third one has it.
        static void Old(List<LavaTubes.Cave> caves)
        {
            for(int revision=0;revision<=1;revision++)
            {
                GroundLog.Reset();
                ReliefMap.Use(revision);
                Check(!LavaTubes.Grow(0) && GroundLedger.Drawn==null,$"Land {revision} asks for no tube and opens nothing");
                // A stroke far off gives the ledger a world to answer from.
                Submit(GroundKind.Dig,new double3(caves[0].tube.x+900,OceanWorld.IntactHeight(0,caves[0].tube.x+900,caves[0].tube.z,0),caves[0].tube.z),1);
                int points=0;
                foreach(var cave in caves)
                {
                    var t=cave.tube;
                    for(int n=0;n<64;n++)
                    {
                        double x=t.x+(n%8-3)*4, z=t.z+(n/8-3)*4;
                        var field=GroundLedger.At(0,GroundLedger.For(0),(int)Math.Floor(x/8),(int)Math.Floor(z/8)).field;
                        float land=OceanWorld.IntactHeight(0,x,z,0);
                        if(field.tube.active || BitConverter.SingleToInt32Bits(field.Ask(GroundField.Query.Top,x,z))!=BitConverter.SingleToInt32Bits(land) || field.Ask(GroundField.Query.Gap,x,z,land-3)>=0)
                            throw new InvalidOperationException($"Land {revision} has changed at {x},{z}");
                        points++;
                    }
                }
                Check(true,$"Land {revision} keeps {points} heights bit for bit and solid rock three metres down");
            }
        }
    }
}
#endif
