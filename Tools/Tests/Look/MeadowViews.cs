using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("knotbloom-patch")]
        static IEnumerator MeadowPatch(Vector3 spot,Vector3 light) => WildFlowers(MeadowView.Patch);

        [LookView("knotbloom-cost")]
        static IEnumerator MeadowCost(Vector3 spot,Vector3 light) => WildFlowers(MeadowView.Cost);

        [LookView("wick-flight")]
        static IEnumerator WickFlightView(Vector3 spot,Vector3 light) => WildFlowers(MeadowView.Film);

        [LookView("meadow-pair")]
        static IEnumerator MeadowPairView(Vector3 spot,Vector3 light) => WildFlowers(MeadowView.Probe);

        [LookView("wick-nest")]
        static IEnumerator WickNestView(Vector3 spot,Vector3 light) => WildFlowers(MeadowView.Nest);

        enum MeadowView { Patch, Cost, Film, Probe, Nest }

        static IEnumerator WildFlowers(MeadowView view)
        {
            bool cost=view==MeadowView.Cost;
            deadline+=600;
            Helmet(false);
            game.Pack.Stow();
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            RunChecks.Planting t=null;
            int seed=int.Parse(Environment.GetEnvironmentVariable("KNOT_SEEDS")??"722");
            foreach(var step in RunChecks.Plant(game,seed,4,true,x=>t=x)) yield return step;
            if(t.fault!=null) throw new InvalidOperationException(t.fault);
            var field=t.plants;
            var eyes=game.eyes;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            for(double d=0;d<SolarSystem.DayOf(0)*1.2;d+=300)
            {
                float Sun(double time) => SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,time).Direction.y;
                if(Sun(BinarySystem.Time+d)<.25f || Sun(BinarySystem.Time+d+300)>=.25f) continue;
                BinarySystem.Advance(d);
                break;
            }
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            game.weather.Simulate(game,1f/60);
            Debug.Log($"LOOK meadow seed {seed} herd {t.Herd()}");
            try
            {
                var f=field.CheckMeadow(t);
                if(view!=MeadowView.Patch)
                {
                    yield return WickFilm(field,f,view);
                    if(!cost) yield break;
                }
                var inv=Quaternion.Inverse(game.Rotation);
                var ahead=Quaternion.AngleAxis(120,up)*Vector3.ProjectOnPlane(inv*game.Sun.Direction,up).normalized;
                var at=inv*new Vector3((float)(f.east-game.Latitude*OceanWorld.Radius),f.height-game.Local.Position.y,
                    (float)(f.north-game.SurfaceAngle*OceanWorld.Radius));
                var head=at+inv*(f.rotation*Knotbloom.Heads(f.form)[0].centre)*f.scale;
                eyes.nearClipPlane=.02f;
                eyes.fieldOfView=cost?58:46;
                var eye=head-ahead*(cost?2.6f:.62f)+up*(cost?1.35f:.21f);
                eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(head+ahead*(cost?3:.12f)-eye,up));
                for(int i=0;i<80 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    yield return Frames(1);
                }
                if(!cost) { Save("knotbloom-patch"); yield break; }
                field.enabled=false;
                var cpu=new[]{new List<double>(),new List<double>()};
                var gpu=new[]{new List<double>(),new List<double>()};
                var timing=new FrameTiming[1];
                var watch=new System.Diagnostics.Stopwatch();
                for(int block=0;block<8;block++)
                {
                    int arm=block%2;
                    field.SowMeadow(arm==1);
                    for(int i=0;i<48;i++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        watch.Restart();
                        field.MeadowFrame();
                        game.Fauna.Tick(0);
                        watch.Stop();
                        if(i==47) Debug.Log($"LOOK meadow block {block} flights {game.Fauna.WickEyes.Count}");
                        yield return Frames(1);
                        if(i<16) continue;
                        cpu[arm].Add(watch.Elapsed.TotalMilliseconds);
                        if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                            gpu[arm].Add(timing[0].gpuFrameTime);
                    }
                }
                double Median(List<double> list) { list.Sort(); return list.Count==0?double.NaN:list[list.Count/2]; }
                for(int i=0;i<2;i++)
                    Debug.Log($"LOOK meadow on={i} flora and fauna CPU {Median(cpu[i]):F3} ms frame GPU {Median(gpu[i]):F3} ms n={gpu[i].Count}");
            }
            finally
            {
                field.enabled=true;
                if(!MeadowPair.Arrived) field.SowMeadow(true);
            }
        }
    }
}
