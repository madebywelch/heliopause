using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // What the outside view with O released costs, from the place of shot 0159. Turnstone hangs on her drill string there.
    // HELIOPAUSE_SHIP=Turnstone HELIOPAUSE_SITE_SEED=987735 HELIOPAUSE_LOOK_SIZE=3456x2168 HELIOPAUSE_LOOK_VIEWS=outside-cost
    public static partial class LookViews
    {
        [LookView("outside-cost")]
        static IEnumerator OutsideCost(Vector3 spot,Vector3 light)
        {
            // His own settings in that shot.
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.size=1;
            low.Revision++;
            game.Settings=low;
            // The editor draws High whatever is chosen, unless a check asks. This project is a copy of its own.
            PictureOptions.Forced=true;
            yield return Frames(3);
            PictureOptions.Forced=false;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            var pipeline=(UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            pipeline.renderScale=1;
            Debug.Log($"LOOK outside drawn as {low.preset}, shadows to {pipeline.shadowDistance} m, clouds {Shader.GetGlobalFloat("_CloudPace")}, plants {FloraField.Distance}, {game.eyes.pixelWidth} x {game.eyes.pixelHeight} at {pipeline.renderScale}");
            if(pipeline.shadowDistance!=60 || FloraField.Distance!=.75f) throw new InvalidOperationException("Low was not taken");
            Call(game,"SetStation",Expedition.Station.Walking);
            if(game.Hull==ShipType.Turnstone)
            {
                var state=game.Drill.Own;
                (state.Phase,state.Clock,state.Bed)=(Pump.Stopped,WellState.Raise+10.5f*WellState.Feed,game.Drill.Finder.First);
                game.Drill.Own=state;
            }
            yield return Frames(60);
            game.enabled=false;
            game.eyes.fieldOfView=64;
            var eyes=game.eyes;
            if(game.Hull!=ShipType.Turnstone || eyes.pixelWidth!=3456 || eyes.pixelHeight!=2168)
                throw new InvalidOperationException("Use Turnstone at 3456x2168");
            var flora=UnityEngine.Object.FindAnyObjectByType<FloraField>();
            var sea=game.weather.sea;
            var surface=sea.GetComponent<MeshRenderer>();
            var band=sea.transform.Find("Ocean horizon").GetComponent<MeshRenderer>();
            var clouds=Part<CloudMarch>(game.weather,"clouds");
            // Skip the march and reuse the last sky. Keep the same sky shader and cloud shadows.
            var far=typeof(CloudMarch).GetField("far",Instance);
            var timing=new FrameTiming[1];
            var ways=new[]{"all","plants","ground","local","regional","water","march","shadows","plants+shadows","control"};
            var shot=new Vector3(-17.490923f,14.980019f,19.965645f);
            var rotation=new Quaternion(.084486954f,.90863788f,-.22465479f,.34171560f);
            eyes.transform.SetPositionAndRotation(shot,rotation);
            for(int i=0;i<150;i++)
            {
                game.weather.Simulate(game,1e-6f);
                yield return Frames(1);
            }
            var ground=UnityEngine.Object.FindObjectsByType<MeshRenderer>()
                .Where(r=>r.sharedMaterial && !r.forceRenderingOff && r.sharedMaterial.shader.name is "Heliopause/Wet Basalt" or "Heliopause/Regional rock")
                .Select(r=>(renderer:r,local:r.sharedMaterial.shader.name=="Heliopause/Wet Basalt")).ToArray();
            Debug.Log($"LOOK outside {game.Latitude} {game.SurfaceAngle} height {game.Local.Position.y}, local {ground.Count(g=>g.local)} regional {ground.Count(g=>!g.local)}, sea {surface.isVisible}, flora {flora.enabled}");
            if(ground.Length==0 || !flora.enabled || clouds==null) throw new InvalidOperationException("Missing outdoor draws");
            for(int round=0;round<2;round++)
            {
                foreach(string way in round==0 ? ways : ways.Reverse())
                {
                    flora.enabled=!way.Contains("plants");
                    pipeline.shadowDistance=way.Contains("shadows") ? .01f : 60;
                    foreach(var (renderer,local) in ground)
                        renderer.forceRenderingOff=way=="ground" || way==(local?"local":"regional");
                    var samples=new List<double>();
                    for(int i=-24;i<80;i++)
                    {
                        game.weather.Simulate(game,1e-6f);
                        if(way=="water") surface.enabled=band.enabled=false;
                        if(way=="march") far.SetValue(clouds,1f);
                        FrameTimingManager.CaptureFrameTimings();
                        yield return Frames(1);
                        if(i>=0 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                            samples.Add(timing[0].gpuFrameTime);
                    }
                    if(samples.Count<60) throw new InvalidOperationException("Missing GPU timings for "+way);
                    samples.Sort();
                    Debug.Log(FormattableString.Invariant($"LOOK outside {round} {way} GPU median {samples[samples.Count/2]:F3} mean {samples.Average():F3} p95 {samples[samples.Count*95/100]:F3} ms n={samples.Count}"));
                }
            }
            game.enabled=true;
        }
    }
}
