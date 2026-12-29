using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Profiling;

namespace Heliopause
{
    public static partial class LookViews
    {
        // HELIOPAUSE_SHIP=Swift orrery picture parked-dray
        [LookView("parked-dray")]
        static IEnumerator ParkedDray(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Swift || game.Crew.Active) throw new InvalidOperationException("Use a solo Swift");
            var type=ShipType.Dray;
            var gear=type.Gear;
            // Find a second patch of level ground without changing terrain.
            bool Site(out Place place)
            {
                place=default;
                var site=LandingSite.Current;
                for(int x=16;x<=28;x+=4)
                for(int z=0;z<=12;z+=4)
                {
                    double e=site.East+x,n=site.North+z;
                    if(!OceanWorld.TryLand(site.World,e,n,out float deck,out var normal)) continue;
                    float floor=deck+LandingGear.Feet[0].y;
                    if(floor<2 || OceanWorld.OverlapsRock(e,n,10)) continue;
                    bool flat=true;
                    foreach(var foot in gear.Feet)
                        if(!OceanWorld.TryLand(site.World,e+foot.x,n+foot.z,out float pad,out _) ||
                            Mathf.Abs(pad-deck+(normal.x*foot.x+normal.z*foot.z)/normal.y)>.065f) flat=false;
                    if(!flat) continue;
                    place=new Place(site.World,e,n,floor-gear.Feet[0].y);
                    return true;
                }
                return false;
            }
            Helmet(false);
            BinarySystem.Reset(0);
            Place place=default;
            for(uint seed=1;seed<=60;seed++)
            {
                game.Local.Park(LandingSite.Find(seed));
                if(Site(out place)) break;
            }
            if(place.Level==0) throw new InvalidOperationException("No flat second berth");
            game.StopTurn(LandingSite.Current.Pose);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return Frames(150);
            game.enabled=false;
            if(!CrewCoordinates.Relative(game.Berth,place,out var at,out _)) throw new InvalidOperationException("Wrong planet");
            var camera=game.eyes;
            var eye=at+new Vector3(-22,2.3f,24);
            var target=at*.55f+Vector3.up*1.5f;
            var home=game.transform.position;
            game.transform.position=eye;
            camera.fieldOfView=42;
            void Look(Vector3 from) => camera.transform.SetPositionAndRotation(from,Quaternion.LookRotation(target-from));
            Look(eye);
            yield return Frames(30);
            long Memory()
            {
                GC.Collect();
                return Profiler.GetTotalAllocatedMemoryLong();
            }
            long baseline=Memory();
            game.Crew.ParkForCheck(type.Id,place);
            game.Crew.PresentParked();
            Physics.SyncTransforms();
            var root=GameObject.Find("Remote Dray").transform;
            var hits=new RaycastHit[24];
            for(int i=0;i<4;i++)
            {
                float travel=gear.GroundLimit(i,ref hits,out _,root);
                Debug.Log($"LOOK Dray foot {i} travel {travel:F3} m");
                if(!(travel>=gear.LoadedStop && travel<=gear.UnloadedTravel)) throw new InvalidOperationException("Foot beyond travel");
            }
            var rootPosition=root.position;
            var turn=root.rotation;
            float Walk()
            {
                var walker=new GameObject("Walker").AddComponent<CharacterController>();
                walker.height=1.75f;
                walker.radius=.3f;
                walker.stepOffset=.2f;
                walker.transform.position=rootPosition+turn*(gear.Feet[0]+new Vector3(-2,.95f,0));
                Physics.SyncTransforms();
                var start=walker.transform.position;
                for(int i=0;i<40;i++) walker.Move(turn*new Vector3(.1f,-.02f,0));
                float distance=Vector3.Dot(walker.transform.position-start,turn*Vector3.right);
                UnityEngine.Object.Destroy(walker.gameObject);
                return distance;
            }
            float blocked=Walk();
            bool timing=Environment.GetEnvironmentVariable("HELIOPAUSE_SHARED")=="0";
            IEnumerator Measure(string label,Vector3 from)
            {
                Look(from);
                game.Crew.PresentParked();
                yield return Frames(35);
                while(UnityEditor.ShaderUtil.anythingCompiling) yield return Frames(1);
                long bytes=Memory()-baseline;
                Debug.Log($"LOOK parked {label} distance={Vector3.Distance(from,at):F1} memory={bytes} draws={UnityEditor.UnityStats.drawCalls} triangles={UnityEditor.UnityStats.triangles}");
                if(!timing) yield break;
                var sample=new FrameTiming[1];
                var watch=new System.Diagnostics.Stopwatch();
                double gpu=0;
                int count=0;
                for(int i=0;i<90;i++)
                {
                    watch.Start();
                    game.Crew.PresentParked();
                    watch.Stop();
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(FrameTimingManager.GetLatestTimings(1,sample)>0 && sample[0].gpuFrameTime>0)
                    {
                        gpu+=sample[0].gpuFrameTime;
                        count++;
                    }
                }
                Debug.Log($"LOOK parked {label} present={watch.Elapsed.TotalMilliseconds/90:F4} ms GPU={gpu/count:F3} ms n={count}");
            }
            var far=at+(eye-at).normalized*300;
            yield return Measure("near",eye);
            if(!timing) Save("parked-dray");
            yield return Measure("far",far);
            game.Crew.ParkForCheck(null);
            yield return Frames(2);
            float clear=Walk();
            Debug.Log($"LOOK parked Dray {place.East},{place.North},{place.Level} walk on={blocked:F2} off={clear:F2}");
            if(root || blocked>=2 || clear<3.8f) throw new InvalidOperationException("Walker must stop at the leg only while parked");
            yield return Measure("off far",far);
            yield return Measure("off near",eye);
            game.transform.position=home;
            game.enabled=true;
        }
    }
}
