#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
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
                var mouths=new HashSet<(double,double)>();
                for(int i=0;i<caves.Count;i++)
                {
                    var t=caves[i].tube;
                    if(mouths.Add((t.x,t.z))) Walk(i+1,t,narrow,mouths.Count<=10);
                }
                // Several flights share a clearing. Check neighbouring squares
                // until we have walked ten distinct tubes.
                for(int ring=1;ring<=6 && mouths.Count<10;ring++)
                for(int n=0;n<caves.Count && mouths.Count<10;n++)
                for(int i=-ring;i<=ring && mouths.Count<10;i++)
                for(int k=-ring;k<=ring && mouths.Count<10;k++)
                {
                    if(Math.Max(Math.Abs(i),Math.Abs(k))!=ring) continue;
                    var t=caves[n].tube;
                    var cave=LavaTubes.Of(0,t.x+i*LavaSeek.Side,t.z+k*LavaSeek.Side);
                    if(cave==null || !mouths.Add((cave.tube.x,cave.tube.z))) continue;
                    Debug.Log($"RELIEF extra tube {Seeds+mouths.Count} at {cave.tube.x},{cave.tube.z}");
                    Walk(Seeds+mouths.Count,cave.tube,narrow,true);
                }
                Check(mouths.Count>=10,"At least ten different tubes");
                Check(narrow.Count==0,"A pilot fits through every tube "+string.Join("; ",narrow));
                BuriedExit(LandingSite.Current.East,LandingSite.Current.North);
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
        static void Walk(int seed,in LavaTube tube,List<string> narrow,bool collide,bool tight=false)
        {
            // Over a full cell a slope can rise more than a single vertical
            // step. The controller below distinguishes ramps from ledges.
            const float cell=.4f, climb=.35f;
            var clearance=tight?new float3(.28f,.44f,.4f):new float3(.32f,.52f,.47f);
            var t=tube;
            var floors=new Dictionary<(int,int),float>();
            var previous=new Dictionary<(int,int),(int,int)>();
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
                // Leave steering room for the capsule at knees, chest and helmet.
                if(math.abs(y-from)>climb || Gap(new double3(x,y+.5f,z))<clearance.x ||
                    Gap(new double3(x,y+1,z))<clearance.y || Gap(new double3(x,y+1.5f,z))<clearance.z) return float.NaN;
                return y;
            }
            var first=Along(t,1);
            var begin=((int)math.round((first.x-t.x)/cell),(int)math.round((first.z-t.z)/cell));
            floors[begin]=Floor(begin.Item1,begin.Item2,(float)first.y);
            if(float.IsNaN(floors[begin])) throw new InvalidOperationException($"Tube {seed} has no starting floor at {first}");
            queue.Enqueue(begin);
            var goal=(float2)(Along(t,t.length-4.5f).xz-new double2(t.x,t.z));
            float near=float.MaxValue;
            var end=begin;
            while(queue.Count>0 && near>1)
            {
                var (i,k)=queue.Dequeue();
                end=(i,k);
                near=math.min(near,math.distance(goal,new float2(i,k)*cell));
                foreach(var (a,b) in new[]{(1,0),(-1,0),(0,1),(0,-1)})
                {
                    var at=(i+a,k+b);
                    // Stay inside, the open slope before the mouth has no end.
                    if(floors.ContainsKey(at) || t.Smooth(new float3((i+a)*cell,floors[(i,k)]-t.floor+1,(k+b)*cell))>0) continue;
                    // A slab too high from here can still have a low side.
                    float y=Floor(i+a,k+b,floors[(i,k)]);
                    if(float.IsNaN(y)) continue;
                    floors[at]=y;
                    previous[at]=(i,k);
                    queue.Enqueue(at);
                }
            }
            // Prefer a clear path before squeezing between slabs.
            if(near>1 && !tight)
            {
                Walk(seed,tube,narrow,collide,true);
                return;
            }
            if(collide && near<=1)
            {
                var route=new List<float3>();
                for(var at=end;;at=previous[at])
                {
                    route.Add(new float3(at.Item1*cell,floors[at],at.Item2*cell));
                    if(at==begin) break;
                }
                route.Reverse();
                Crossing(seed,t,route);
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

        // Restore the ground record before the first streamed frame, as Journey
        // and CrewStay do. The roof must never become the floor under the boots.
        static void Crossing(int seed,LavaTube tube,List<float3> route)
        {
            GroundLog.Reset();
            var p=Along(tube,12);
            float roof=GroundLedger.Land(0,p.x,p.z);
            string saved=GroundLog.Capture();
            GroundLog.Restore(saved);
            float floor=GroundLedger.Floor(p.x,(float)p.y+.5f,p.z,roof);
            Check(math.abs(floor-p.y)<.2 && roof-floor>2 && GroundLedger.Gap(p.x,floor+1,p.z)>.3f,
                $"Tube {seed} resumes below the roof before drawing");

            // Start outside the last opened square. Include the intact triangles
            // there with the same diagonal as OceanWorld.TryLand.
            var way=math.normalize(tube.rings[1].at.xz-tube.rings[0].at.xz);
            for(int i=0;i<=40;i++)
            {
                var q=-way*(i*.4f);
                double x=tube.x+q.x,z=tube.z+q.y;
                float y=GroundLedger.Top(x,z,GroundLedger.Land(0,x,z));
                route.Insert(0,new float3(q.x,y,q.y));
                if(!GroundLedger.Open(x,z)) break;
            }
            Check(!GroundLedger.Open(tube.x+route[0].x,tube.z+route[0].z),$"Tube {seed} starts on intact terrain");
            for(int direction=0;direction<2;direction++)
            {
                Collide(seed,tube,route);
                route.Reverse();
            }
            GroundLog.Reset();
            GroundLedger.Release();
        }

        // Cook the collision triangles with the detail levels seen from each
        // end. Probe every ten centimetres, including between the flood steps.
        static void Collide(int seed,LavaTube tube,List<float3> route)
        {
            var world=GroundLedger.Current;
            var centre=(int3)math.floor((new double3(tube.x,0,tube.z)+route[0])/GroundLedger.Chunk);
            var points=new List<Vector3>();
            var indices=new List<int>();
            foreach(var key in world.chunks)
            {
                int level=DugGround.Level(key,centre);
                var job=DugGround.Contour(world,key,level,DugGround.Coarse(key,centre,level),out _);
                try
                {
                    job.Run();
                    int start=points.Count;
                    var shift=new float3((float)(job.x-tube.x),0,(float)(job.z-tube.z));
                    foreach(var v in job.vertices) points.Add(v.position+shift);
                    foreach(int index in job.indices) indices.Add(start+index);
                }
                finally { DugGround.Free(job); }
            }
            const int step=OceanWorld.Spacing;
            for(int i=-5;i<5;i++)
            for(int k=-5;k<5;k++)
            {
                if(GroundLedger.Open(tube.x+i*step,tube.z+k*step)) continue;
                int a=points.Count;
                for(int n=0;n<4;n++)
                {
                    int x=(i+n%2)*step,z=(k+n/2)*step;
                    points.Add(new Vector3(x,OceanWorld.IntactHeight(0,tube.x+x,tube.z+z,0),z));
                }
                indices.AddRange(new[]{a,a+2,a+1,a+1,a+2,a+3});
            }
            var ground=new GameObject("Tube crossing");
            var mesh=new Mesh { indexFormat=UnityEngine.Rendering.IndexFormat.UInt32 };
            try
            {
                mesh.SetVertices(points);
                mesh.SetTriangles(indices,0);
                var body=ground.AddComponent<MeshCollider>();
                body.cookingOptions=MeshColliderCookingOptions.CookForFasterSimulation|MeshColliderCookingOptions.UseFastMidphase;
                body.sharedMesh=mesh;
                for(int i=1;i<route.Count;i++)
                for(int n=0;n<=4;n++)
                {
                    Vector3 at=math.lerp(route[i-1],route[i],n*.25f);
                    if(!body.Raycast(new Ray(at+Vector3.up*.6f,Vector3.down),out var hit,1.2f))
                        throw new InvalidOperationException($"Tube {seed} from {route[0]} has no footing at {at}");
                }
                Boots(seed,route);
                Debug.Log($"PASS Tube {seed} from {route[0]} to {route[^1]} over {indices.Count/3} triangles");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(ground);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        static void Boots(int seed,List<float3> route)
        {
            var pilot=new GameObject("Surveyor");
            try
            {
                pilot.transform.position=(Vector3)route[0]+Vector3.up*.12f;
                // Shipyard's suit and Footing's outside slope limit.
                var motor=pilot.AddComponent<CharacterController>();
                motor.center=Vector3.up*.89f;
                motor.radius=.285f;
                motor.height=1.76f;
                motor.skinWidth=.022f;
                motor.stepOffset=.25f;
                motor.minMoveDistance=0;
                motor.slopeLimit=50;
                Physics.SyncTransforms();
                for(int i=1;i<route.Count;i++)
                {
                    // Jump under the vault and come down on the same floor.
                    if(i==route.Count/2)
                    {
                        float y=pilot.transform.position.y;
                        motor.stepOffset=0;
                        for(int tick=0;tick<20;tick++)
                            if((motor.Move(Vector3.up*.05f)&CollisionFlags.Above)!=0) break;
                        bool landed=false;
                        for(int tick=0;tick<30 && !landed;tick++)
                            landed=(motor.Move(Vector3.down*.05f)&CollisionFlags.Below)!=0;
                        motor.stepOffset=.25f;
                        if(!landed || math.abs(pilot.transform.position.y-y)>.15f)
                            throw new InvalidOperationException($"Tube {seed} missed landing at {pilot.transform.position}");
                    }
                    for(int tick=0;tick<60;tick++)
                    {
                        var step=(Vector3)route[i]-pilot.transform.position;
                        if(math.abs(step.y)>.8f)
                            throw new InvalidOperationException($"Tube {seed} lost footing at {pilot.transform.position} on way to {route[i]}");
                        step.y=0;
                        if(step.magnitude<.18f) break;  // Within a boot length
                        if(tick==59) throw new InvalidOperationException($"Tube {seed} stuck at {pilot.transform.position} on way to {route[i]}");
                        motor.Move(Vector3.ClampMagnitude(step,.045f)-Vector3.up*.04f);
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(pilot); }
        }

        // Test the missing floor first, then cut a way out and replay it for a joiner.
        internal static void BuriedExit(double x,double z)
        {
            GroundLog.Reset();
            float roof=GroundLedger.Land(0,x,z);
            foreach(int depth in new[]{5,30,70})
            {
                float y=roof-depth;
                Check(Expedition.BelowFloor(x,y,z,3),"Unbroken ground above falling boots at "+depth);
                Check(!Expedition.BelowFloor(x,y,z,0),"Supported at the hatch before crossing the lip at "+depth);
                Check(!Expedition.BelowFloor(x,y,z,.1f),"First unsupported step off the sill at "+depth);
                Submit(GroundKind.Dig,new double3(x,y+1.2,z),1.3f);
            }
            // A rising bore from the first doorway. Sample the whole route, including
            // the transition where the top of the cut breaks through the surface.
            for(int i=0;i<=24;i++) Submit(GroundKind.Dig,new double3(x+i,roof-4+.5*i,z),1.45f);
            string record=GroundLog.Capture();
            foreach(string who in new[]{"host","guest"})
            {
                if(who=="guest") GroundLog.Restore(record);
                foreach(int depth in new[]{5,30,70})
                {
                    float y=roof-depth;
                    Check(GroundLedger.Gap(x,y+1,z)>0 && !Expedition.BelowFloor(x,y,z,3),
                        $"{who} can drop onto the dug floor {depth} m down");
                    if(depth>=30)
                        Check(!Expedition.BelowFloor(x,y+2.3f,z,3),$"{who} below the lip of the cut at {depth}");
                }
                for(int i=0;i<=48;i++)
                    if(Expedition.BelowFloor(x+.5*i,roof-5+.25f*i,z,3))
                        throw new InvalidOperationException($"{who} rescued on the way out at {i*.5} m");
                Check(GroundLedger.Cover(x+24,roof+7,z)==0,$"{who} reaches open ground");
            }
            GroundLog.Reset();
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
            float bed=GroundLedger.Floor(room.x,(float)room.y,room.z,GroundLedger.Land(0,room.x,room.z));
            Check(math.abs(room.y-bed-1.2)<.2 && GroundLedger.Gap(room.x,room.y,room.z)>0,"A joining guest stands inside the passage");
            Check(Digest(tube)==host && host!=untouched,"A guest who gets the record stands on the same ground to the last bit");
            for(int i=0;i<600 && GroundLedger.For(0).crowded.Count>0;i++) { GroundLedger.Tend(); System.Threading.Thread.Sleep(5); }
            Check(GroundLedger.For(0).crowded.Count==0 && Gap(held[0])<0 && Gap(held[1])<0 && Gap(beyond)>0,"Thinned lists keep the filled passage and the new way");
            GroundLog.Reset();
            double x=tube.x+tube.hole.x,z=tube.z+tube.hole.z;
            var press=new GroundStroke(GroundStroke.Op.Press,0,x,z,1,2,Vector2.right,0);
            Check(ImpactField.Lay(0,press)==ImpactField.Laid.Done && GroundLedger.Open(0,x,z) && GroundLedger.Current.tubes.Count==1,
                "The host sees the fallen roof under a guest ship before drawing it");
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
