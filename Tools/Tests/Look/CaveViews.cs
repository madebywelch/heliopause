using System;
using System.Collections;
using Stopwatch=System.Diagnostics.Stopwatch;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // The lava tubes of the third land as a pilot finds them: twenty mouths in
    // two halves, so that two machines can share them, and one tube all the way.
    public static partial class LookViews
    {
        [LookView("cave-mouths-a")]
        static IEnumerator CaveMouthsFirst(Vector3 spot,Vector3 light) => CaveMouths(1,10);
        [LookView("cave-mouths-b")]
        static IEnumerator CaveMouthsSecond(Vector3 spot,Vector3 light) => CaveMouths(11,20);

        static LavaTube CaveOf(uint seed,out double far)
        {
            var at=LandingSite.Find(seed);
            return CaveChecks.Nearest(at.East,at.North,out far)?.tube ?? throw new InvalidOperationException($"No tube for seed {seed}");
        }

        static IEnumerator CaveMouths(uint from,uint to)
        {
            deadline+=1200;
            CaveQuiet();
            var seen=new System.Collections.Generic.Dictionary<(double,double),uint>();
            for(uint seed=1;seed<=to;seed++)
            {
                var tube=CaveOf(seed,out double far);
                bool known=seen.TryGetValue((tube.x,tube.z),out uint same);
                if(!known) seen.Add((tube.x,tube.z),seed);
                if(seed<from) continue;
                if(known) { Debug.Log(FormattableString.Invariant($"LOOK cave seed {seed} at {far:F0} m, the tube of seed {same}")); continue; }
                yield return CaveArrive(tube,true);
                Debug.Log(FormattableString.Invariant($"LOOK cave seed {seed} at {far:F0} m, length {tube.length:F1}"));
                yield return CavePicture($"cave-mouth-{seed:00}",CaveTurf(tube,-11,1.5f,1.7f),CaveIn(tube,3,0,1.4f),56,50);
            }
            game.enabled=true;
        }

        static void CaveQuiet()
        {
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Call(game,"SetStation",Expedition.Station.Walking);
            game.GetComponent<CharacterController>().enabled=false;
        }

        static float2 CaveWay(in LavaTube tube) => math.normalize(tube.rings[1].at.xz-tube.rings[0].at.xz);

        static double3 CaveIn(in LavaTube tube,float metres,float right,float up)
        {
            var p=CaveChecks.Along(tube,metres);
            var q=CaveChecks.Along(tube,metres+.5f);
            var way=math.normalizesafe((float2)(q.xz-p.xz),CaveWay(tube));
            return p+new double3(way.y*right,up,-way.x*right);
        }

        static double3 CaveTurf(in LavaTube tube,float metres,float right,float up)
        {
            var way=CaveWay(tube);
            double x=tube.x+way.x*metres+way.y*right, z=tube.z+way.y*metres-way.x*right;
            return new double3(x,OceanWorld.IntactHeight(x,z)+up,z);
        }

        // Low sun into the mouth, or the highest there is for the hole.
        static IEnumerator CaveArrive(LavaTube tube,bool low,bool night=false)
        {
            var berth=CaveTurf(tube,-45,40,0);
            game.Local.ManualEntry(berth.x/OceanWorld.Radius,berth.z/OceanWorld.Radius,math.max(0,(float)berth.y)-LandingGear.Feet[0].y,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            double best=0;
            float fit=-9;
            for(int i=0;i<3000;i++)
            {
                double t=i*SolarSystem.Period/1500;
                var sun=SolarSystem.Surface(0,tube.x/OceanWorld.Radius,tube.z/OceanWorld.Radius,0,t).Direction;
                if(low && sun.y is <.3f or >.6f) continue;
                float score=low?-math.dot(math.normalize(new float2(sun.x,sun.z)),CaveWay(tube)):night?-sun.y:sun.y;
                if(score>fit) (fit,best)=(score,t);
            }
            BinarySystem.Reset(best);
            // Clear holds only from the clock it was set at.
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return CaveWait(60);
            if(!GroundLedger.TryField(tube.x,tube.z,out _)) throw new InvalidOperationException("The mouth is not cut");
        }

        static void CaveTick(bool stream=true)
        {
            BinarySystem.Advance(1d/30);
            Set("Sun",SolarSystem.Observe(game));
            game.weather.Simulate(game,1f/30);
            if(stream) game.weather.GetComponent<FloraField>().Refresh(false);
            // The lamp comes on by itself in the dark, as for a pilot.
            Call(game.Cutter,"Lamp",false);
        }

        static IEnumerator CaveWait(int frames)
        {
            for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling || !DugGround.Idle && i<1500;i++)
            {
                CaveTick();
                yield return Frames(1);
            }
        }

        static void CaveLook(double3 from,double3 to,float fov)
        {
            var eye=Place(from.x,from.z,(float)from.y);
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            game.transform.position=eye-up*1.6f;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(Place(to.x,to.z,(float)to.y)-eye,up));
            game.eyes.fieldOfView=fov;
        }

        static IEnumerator CavePicture(string name,double3 from,double3 to,float fov,int settle)
        {
            CaveLook(from,to,fov);
            yield return CaveWait(settle);
            Save(name);
            Debug.Log(FormattableString.Invariant($"LOOK {name} cover {GroundLedger.Cover(from.x,(float)from.y,from.z):F1} m, sky {GroundLedger.Sky(from.x,(float)from.y,from.z):F2}, idle {DugGround.Idle}"));
        }

        [LookView("cave-willow-cost")]
        static IEnumerator CaveWillowCost(Vector3 spot,Vector3 light) => CaveWillow(spot,light);

        [LookView("cave-willow")]
        static IEnumerator CaveWillow(Vector3 spot,Vector3 light)
        {
            CaveQuiet();
            LandingSite.Find(1);
            var tube=LavaTubes.Of(0,-32284,32732).tube;
            var flora=game.weather.GetComponent<FloraField>();
            bool measure=Wanted("cave-willow-cost");
            flora.ShowDrifts=false;
            yield return CaveArrive(tube,false);
            double x=tube.x+tube.hole.x,z=tube.z+tube.hole.z;
            double3 bed;
            float radius;
            int frames=0,slowest=0;
            double peak=0,total=0;
            var watch=new Stopwatch();
            while(true)
            {
                watch.Restart();
                bool ready=flora.WillowDrift(x,z,out bed,out radius);
                watch.Stop();
                double ms=watch.Elapsed.TotalMilliseconds;
                total+=ms;
                frames++;
                if(ms>peak) (peak,slowest)=(ms,frames);
                if(ready) break;
                if(frames>=120) throw new InvalidOperationException($"No willow drift at {x},{z} after {frames} frames");
                CaveTick();
                yield return Frames(1);
            }
            flora.ShowDrifts=true;
            if(measure)
            {
                Debug.Log(FormattableString.Invariant($"LOOK willow first query and mesh peak {peak:F3} ms frame {slowest}/{frames}, total {total:F3} ms"));
                // The original cave-willow picture, before spreading the work.
                if(math.distance(bed,new double3(-32272.136,105.477,32749.420))>.002 || Math.Abs(radius-1.23f)>.005f)
                    throw new InvalidOperationException($"Willow drift moved to {bed}, radius {radius}");
            }
            var way=math.normalize(new double2(x,z)-bed.xz);
            var from=bed-new double3(way.x,0,way.y)*1.48;
            from.y=GroundLedger.Floor(from.x,(float)bed.y+1.3f,from.z,(float)bed.y+4)+.79;
            var to=bed+new double3(0,.14,0);
            Debug.Log($"LOOK willow drift {bed} radius {radius:F2} sky {GroundLedger.Sky(bed.x,(float)bed.y+.08f,bed.z):F3}");
            if(measure) yield return CaveGpu("willow",from,to,true);
            else yield return CavePicture("cave-willow",from,to,57,160);
            game.enabled=true;
        }

        [LookView("cave-cost")]
        static IEnumerator CaveCost(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            CaveQuiet();
            var tube=CaveOf(1,out _);
            yield return CaveArrive(tube,false);
            float middle=tube.length-10;
            var hole=new double3(tube.x+tube.hole.x,tube.floor+tube.hole.y,tube.z+tube.hole.z);
            var hall=CaveIn(tube,middle-6,-.8f,1.7f);
            yield return CaveGpu("meadow",CaveTurf(tube,-12,0,1.7f),CaveTurf(tube,-28,0,1.4f));
            yield return CaveGpu("mouth",CaveTurf(tube,-9,1,1.7f),CaveIn(tube,3,0,1.4f));
            var bend=CaveIn(tube,10,.3f,1.65f);
            yield return CaveGpu("bend",bend,CaveIn(tube,15,.2f,1.3f));
            // The forward view can include the shaft. Check both walls at eye
            // level too, so the control still submits trees near the horizon.
            yield return CaveGpu("bend-left",bend,CaveIn(tube,10,-2,1.65f));
            yield return CaveGpu("bend-right",bend,CaveIn(tube,10,2,1.65f));
            yield return CaveGpu("hall",hall,hole-new double3(0,2.4,0));
            yield return CaveGpu("wet-floor",hall,CaveIn(tube,middle-4,0,0));
            game.enabled=true;
        }

        static IEnumerator CaveGpu(string name,double3 from,double3 to,bool willow=false)
        {
            CaveLook(from,to,68);
            yield return CaveWait(240);
            var flora=game.weather.GetComponent<FloraField>();
            var frame=new FrameTiming[1];
            var gpu=new[]{new System.Collections.Generic.List<double>(),new System.Collections.Generic.List<double>()};
            int skipped=0,trees=0;
            // Alternate full frames with and without the portal test. Let LateUpdate
            // own streaming and drawing, and drain delayed GPU samples at each switch.
            try
            {
                for(int block=0;block<8;block++)
                {
                    // Reverse each pair to balance drift as the scene settles.
                    int arm=block%4 is 1 or 2 ? 1 : 0;
                    if(willow) flora.ShowDrifts=arm==1;
                    else flora.CullInTubes=arm==1;
                    for(int i=0;i<60;i++)
                    {
                        CaveTick(false);
                        FrameTimingManager.CaptureFrameTimings();
                        yield return Frames(1);
                        if(i<12) continue;
                        if(arm==1 && flora.BehindRock) skipped++;
                        if(arm==0) trees=Math.Max(trees,flora.Count(0));
                        if(FrameTimingManager.GetLatestTimings(1,frame)>0 && frame[0].gpuFrameTime>0)
                            gpu[arm].Add(frame[0].gpuFrameTime);
                    }
                }
            }
            finally { flora.CullInTubes=true; flora.ShowDrifts=true; }
            foreach(var samples in gpu)
            {
                if(samples.Count==0) throw new InvalidOperationException($"Missing GPU timings at {name}");
                samples.Sort();
            }
            double full=gpu[0][gpu[0].Count/2], normal=gpu[1][gpu[1].Count/2];
            if(willow)
            {
                Debug.Log(FormattableString.Invariant($"LOOK willow-cost {Screen.width}x{Screen.height} GPU median bare {full:F3} ms drift {normal:F3} ms added {normal-full:F3} ms samples {gpu[0].Count}/{gpu[1].Count}"));
                yield break;
            }
            Debug.Log(FormattableString.Invariant($"LOOK cave-cost {name} {Screen.width}x{Screen.height} cover {GroundLedger.Cover(from.x,(float)from.y,from.z):F1} m, peak trees {trees}, culled {skipped}/192, GPU median forest {full:F3} ms game {normal:F3} ms saved {full-normal:F3} ms samples {gpu[0].Count}/{gpu[1].Count}"));
        }

        static IEnumerator CaveBuild(LavaTube tube,float metres,string where)
        {
            var spot=CaveTurf(tube,metres,30,0);
            game.Local.ManualEntry(spot.x/OceanWorld.Radius,spot.z/OceanWorld.Radius,math.max(0,(float)spot.y)-LandingGear.Feet[0].y,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            yield return CaveWait(240);
            var watch=new Stopwatch();
            var plain=new float[120];
            for(int i=0;i<plain.Length;i++) { watch.Restart(); CaveTick(); yield return Frames(1); plain[i]=(float)watch.Elapsed.TotalMilliseconds; }
            // A reset also sends every plant and tile looking again. The same call
            // with the tube left standing shows what of the cost is not the tube's.
            GroundLedger.Stand(0,0,0,float.PositiveInfinity);
            var control=new float[90];
            for(int i=0;i<control.Length;i++) { watch.Restart(); CaveTick(); yield return Frames(1); control[i]=(float)watch.Elapsed.TotalMilliseconds; }
            GroundLog.Reset();
            LavaTubes.Forget();
            // Whoever comes on foot knows the square he walks in.
            if(metres<-100) LavaTubes.Of(0,spot.x,spot.z);
            DugGround.Peak=DugGround.Spent=0;
            DugGround.Frames=0;
            Array.Clear(DugGround.Phases,0,DugGround.Phases.Length);
            var built=new float[90];
            int stood=-1;
            for(int i=0;i<built.Length;i++)
            {
                watch.Restart();
                CaveTick();
                yield return Frames(1);
                built[i]=(float)watch.Elapsed.TotalMilliseconds;
                if(stood<0 && DugGround.Idle && GroundLedger.Current?.tubes.Exists(c => c.tube.x==tube.x && c.tube.z==tube.z)==true) stood=i+1;
            }
            string Sum(float[] v)
            {
                Array.Sort(v);
                return FormattableString.Invariant($"{v[^1]:F1} worst, {Array.FindAll(v,x => x>33).Length} over 33, {v[v.Length/2]:F1} median");
            }
            string text=FormattableString.Invariant($"LOOK cave-built {where}: stands after {stood} frames, {GroundLedger.Current.chunks.Count} chunks, main thread of the ground {DugGround.Peak:F2} ms worst, phases begin {DugGround.Phases[0]:F2} schedule {DugGround.Phases[1]:F2} upload {DugGround.Phases[2]:F2} contact {DugGround.Phases[3]:F2} swap {DugGround.Phases[4]:F2}. Whole frames: at rest {Sum(plain)}; reset without the tube {Sum(control)}; reset and the tube built {Sum(built)}");
            Debug.Log(text);
            System.IO.File.AppendAllText(System.IO.Path.Combine(Folder,"cave-built.txt"),text+"\n");
            if(stood<0) throw new InvalidOperationException("The tube never came back");
        }

        [LookView("cave-tube")]
        static IEnumerator CaveTube(Vector3 spot,Vector3 light) => CaveVisit(false);

        [LookView("cave-pool")]
        static IEnumerator CavePool(Vector3 spot,Vector3 light)
        {
            CaveQuiet();
            var tube=CaveOf(1,out _);
            if(tube.pool.w<=0) throw new InvalidOperationException("Missing sky pool");
            yield return CaveArrive(tube,false);
            var water=new double3(tube.x+tube.pool.x,tube.floor+tube.pool.y,tube.z+tube.pool.z);
            var along=math.normalize(tube.rings[tube.rings.Length-3].at.xz-tube.pool.xz);
            var eye=water-new double3(along.x,0,along.y)*(tube.pool.w*.84);
            eye.y=GroundLedger.Floor(eye.x,(float)water.y+1,eye.z,(float)water.y+3)+1.65;
            yield return CavePicture("cave-pool",eye,water+new double3(0,.59,0),92,240);
            game.enabled=true;
        }

        [LookView("cave-reflection")]
        static IEnumerator CaveReflection(Vector3 spot,Vector3 light)
        {
            CaveQuiet();
            var tube=CaveOf(1,out _);
            yield return CaveArrive(tube,true);
            yield return CavePicture("cave-ten-out",CaveIn(tube,10,.3f,1.65f),CaveIn(tube,1,0,1.5f),68,120);
            yield return CaveArrive(tube,false);
            // From here the reflected opening clears the pilot's suit.
            var eye=CaveIn(tube,tube.length-22,-.9f,1.65f);
            var toward=math.normalize(new double2(tube.x,tube.z)+tube.hole.xz-eye.xz);
            yield return CavePicture("cave-reflection",eye,eye+new double3(toward.x,-.52,toward.y),45,240);
            game.enabled=true;
        }

        [LookView("cave-light")]
        static IEnumerator CaveLight(Vector3 spot,Vector3 light) => CaveVisit(true);

        static IEnumerator CaveVisit(bool lighting)
        {
            deadline+=600;
            CaveQuiet();
            var tube=CaveOf(1,out _);
            yield return CaveArrive(tube,true);
            yield return CavePicture("cave-front",CaveTurf(tube,-9,1,1.7f),CaveIn(tube,3,0,1.4f),58,120);
            if(!lighting) yield return CavePicture("cave-ten-in",CaveIn(tube,8,-.4f,1.65f),CaveIn(tube,15,.2f,1.3f),68,120);
            yield return CavePicture("cave-ten-out",CaveIn(tube,10,.3f,1.65f),CaveIn(tube,1,0,1.5f),68,60);
            yield return CaveArrive(tube,false);
            float middle=tube.length-10;
            var hole=new double3(tube.x+tube.hole.x,tube.floor+tube.hole.y,tube.z+tube.hole.z);
            yield return CavePicture("cave-hall",CaveIn(tube,middle-6,-.8f,1.7f),hole-new double3(0,2.4,0),78,240);
            if(lighting)
            {
                var eye=CaveIn(tube,middle-6,-.8f,1.7f);
                var floor=CaveIn(tube,middle,0,1);
                if(!game.weather.DebugPanel.Set(game,WeatherPreset.Rain)) throw new InvalidOperationException("Rain unavailable");
                yield return CavePicture("cave-rain",eye,hole-new double3(0,2.4,0),78,270);
                yield return CaveArrive(tube,false,true);
                yield return CavePicture("cave-lamp",eye,floor,72,180);
                game.enabled=true;
                yield break;
            }
            yield return CavePicture("cave-hall-back",CaveIn(tube,tube.length-3.5f,.6f,1.7f),hole-new double3(0,3.4,0),74,90);

            // Take the tube away and let it come again while everything else rests,
            // once from afar, as on foot, and once beside it, as from a save.
            yield return CaveBuild(tube,-380,"from 380 m");
            yield return CaveBuild(tube,-45,"beside it");
            game.enabled=true;
        }
    }
}
