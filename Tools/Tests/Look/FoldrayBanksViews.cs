using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("foldray-meadow")]
        static IEnumerator FoldrayMeadow(Vector3 spot,Vector3 light) => Neighbours(false);

        [LookView("foldray-neighbours")]
        static IEnumerator FoldrayNeighbours(Vector3 spot,Vector3 light) => Neighbours(true);

        static IEnumerator Neighbours(bool cost)
        {
            deadline+=600;
            Helmet(false);
            game.Pack.Stow();
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            RunChecks.Planting t=null;
            foreach(var step in RunChecks.Plant(game,722,4,true,x=>t=x)) yield return step;
            if(t.fault!=null) throw new InvalidOperationException(t.fault);
            // First pair logged by LifeTour.FoldrayMeadows on the first landing.
            const int e=-50300,n=37780;
            const float dt=1f/60;
            OceanWorld.TryLand(e+60,n,out float deck,out _);
            game.Local.ManualEntry((e+60)/OceanWorld.Radius,n/OceanWorld.Radius,deck+1.4f,Vector3.zero);
            (t.east,t.north)=(e,n-20);
            (t.feetEast,t.feetNorth)=(e+21,n-20);
            for(double d=0;d<SolarSystem.DayOf(0)*1.2;d+=300)
                if(SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+d).Direction.y>.36f)
                { BinarySystem.Advance(d); break; }
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            t.plants.SowMeadow(true);
            LifeLedger.Clear();
            var eyes=game.eyes;
            var inv=Quaternion.Inverse(game.Rotation);
            var up=inv*Vector3.up;
            void Frame(bool close)
            {
                BinarySystem.Advance(dt);
                t.Stand(true);
                game.weather.Simulate(game,dt);
                var origin=t.At(e,n,0);
                var from=close?origin+inv*new Vector3(-.014f,.035f,.17f):t.At(e+21,n-20,6);
                var to=close?origin+inv*new Vector3(-.030f,.014f,-.098f):t.At(e,n-20,0);
                eyes.fieldOfView=close?20:68;
                eyes.nearClipPlane=.015f;
                eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from,up));
                t.plants.Refresh(true);
                game.Fauna.Tick(dt);
            }
            for(int i=0;i<150 || UnityEditor.ShaderUtil.anythingCompiling;i++) { Frame(false); yield return Frames(1); }
            var first=game.Fauna.MeadowFamily(e,n);
            var second=game.Fauna.MeadowFamily(e,n-40);
            t.plants.CheckNeighbours(first,second);
            if(cost)
            {
                var cpu=new System.Collections.Generic.List<double>();
                var gpu=new System.Collections.Generic.List<double>();
                var watch=new System.Diagnostics.Stopwatch();
                var timing=new FrameTiming[1];
                for(int i=0;i<300;i++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    watch.Restart();
                    Frame(false);
                    watch.Stop();
                    cpu.Add(watch.Elapsed.TotalMilliseconds);
                    yield return Frames(1);
                    if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) gpu.Add(timing[0].gpuFrameTime);
                }
                cpu.Sort(); gpu.Sort();
                Debug.Log($"LOOK Foldray pair 300 frames weather, plants and fauna CPU median {cpu[150]:F3} p95 {cpu[285]:F3} ms, GPU {gpu.Count} samples median {(gpu.Count==0?double.NaN:gpu[gpu.Count/2]):F3} ms");
                yield break;
            }
            (t.feetEast,t.feetNorth)=(e,n+.5);
            for(int i=0;i<90 || UnityEditor.ShaderUtil.anythingCompiling;i++) { Frame(true); yield return Frames(1); }
            ClearNest(t.plants,e-FoldrayNest.Lip.x,n-FoldrayNest.Lip.z,Vector3.forward,t.plants.Blooms(BinarySystem.Time));
            for(int i=0;i<6;i++) { Frame(true); yield return Frames(1); }
            Save("foldray-meadow");
        }

        [LookView("foldray-paid")]
        static IEnumerator FoldrayPaid(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            RunChecks.Planting t=null;
            // 821 sets the survey epoch. Meadow 72 is a spiral index, not a planting seed.
            foreach(var step in RunChecks.Plant(game,821,4,true,x=>t=x)) yield return step;
            if(t.fault!=null) throw new InvalidOperationException(t.fault);
            var (bank,east,north)=FoldrayFamily.Bank;
            t.feetEast=east;
            t.feetNorth=north;
            for(int i=0;i<90;i++)
            {
                t.Stand(true);
                game.weather.Simulate(game,1f/60);
                t.plants.Refresh(false);
                if(i%6==0) yield return null;
            }
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Live))
                throw new InvalidOperationException("Cannot restore live weather");
            double start=BinarySystem.Time;
            t.plants.FoldrayBank(bank,east,north,start,true);
            if(!FoldrayFamily.Here) yield break;
            t.plants.ClearHistory();
            LifeLedger.Clear();
            // Only an old flight has a family at the fixed bank.
            var family=t.plants.CheckReturn(start);
            double age=family.age;
            t.feetEast+=200;
            for(int pass=0;pass<2;pass++)
            {
                for(int i=0;i<90;i++)
                {
                    t.Stand(true);
                    game.weather.Simulate(game,1f/60);
                    t.plants.Refresh(false);
                    if(i%6==0) yield return null;
                }
                if(pass==0)
                {
                    BinarySystem.Advance(400000);
                    game.Fauna.Tick(.1f,false);
                    if(family.age!=age || !family.paid) throw new InvalidOperationException("Away delivery");
                    t.feetEast=east;
                }
            }
            for(int i=0;i<25;i++) { BinarySystem.Advance(.1); game.Fauna.Tick(.1f,false); }
            if(family.paid || family.sugar is <159 or >160) throw new InvalidOperationException("Streamed delivery lost or doubled");
            Debug.Log("LOOK Foldray streamed return passed");
        }

        [LookView("foldray-banks")]
        static IEnumerator FoldrayBanks(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            // Pasture setup loads the meadow but moves the lip with the wind.
            // Compare the same stones surveyed in hp-i0y0a.
            foreach(var (seed,east,north) in new[]
            {
                FoldrayFamily.Bank821,
                (991,1516.0372157096863,-75416.563123226166),
                (1047,17884.266324996948,-73725.99356508255),
                (1002,-70540.4198770523,-42011.554539203644)
            })
            {
                RunChecks.Planting t=null;
                foreach(var step in RunChecks.Plant(game,seed,4,true,x=>t=x)) yield return step;
                if(t.fault!=null) throw new InvalidOperationException(t.fault);
                if(!game.weather.DebugPanel.Set(game,WeatherPreset.Live))
                    throw new InvalidOperationException("Cannot restore live weather");
                t.plants.FoldrayBank(seed,east,north,BinarySystem.Time);
            }
        }
    }
}
