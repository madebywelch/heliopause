using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The same frozen cameras can run against the dry build, before
        // Waterline existed. Keep all three on the same streamed tiles.
        [LookView("vesper-water-cost")]
        static IEnumerator RiverCost(Vector3 spot,Vector3 light)
        {
            var site=LandingSite.Current;
            if(ReliefMap.Revision!=3 || game.Hull!=ShipType.Swift || !site.Valid ||
                site.East!=-49972 || site.North!=37708)
                throw new InvalidOperationException("Expected Swift in the western bay on terrain 3");
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.Revision++;
            game.Settings=low;
            PictureOptions.Forced=true;
            yield return Frames(4);
            PictureOptions.Forced=false;
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Call(game,"RequestHatch",true);
            yield return Frames(120);
            Helmet(false);
            game.enabled=false;
            game.weather.GetComponent<FloraField>().Refresh(true);
            var camera=game.eyes;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            Vector3 Point(float x,float y,float z) => Place(site.East+x,site.North+z,y);
            IEnumerator Measure(string name,Vector3 eye,Vector3 target,float fov)
            {
                camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
                camera.fieldOfView=fov;
                yield return Frames(48);
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                var timing=new FrameTiming[1];
                var samples=new List<double>();
                for(int frame=-20;frame<160;frame++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(frame>=0 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                        samples.Add(timing[0].gpuFrameTime);
                }
                if(samples.Count==0) throw new InvalidOperationException("No GPU time received");
                samples.Sort();
                Debug.Log($"LOOK river Low {Screen.width}x{Screen.height} {name} GPU median {samples[samples.Count/2]:F3} ms p95 {samples[samples.Count*95/100]:F3} ms n={samples.Count}");
            }
            yield return Measure("bank",Point(63,14.25f,44),Point(94,15,102),56);
            yield return Measure("lip",Point(87,21.8f,109),Point(96,16,101),64);
            yield return Measure("flight",Point(326,116,-65),Point(120,13,57),48);
            game.enabled=true;
        }
    }
}
