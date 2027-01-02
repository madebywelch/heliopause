using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Run relief:clearing-detail at 2560x1440. Pick the slope from the
        // flight's habitats, then stand downhill looking into its trees.
        [LookView("clearing-detail")]
        static IEnumerator ClearingDetail(Vector3 spot,Vector3 light)
        {
            if(ReliefMap.Revision<5) throw new InvalidOperationException("Need the new land");
            Call(game,"MoveSite",LandingSite.First);
            yield return Frames(60);
            game.enabled=false;
            var (x,z,_,way)=CrownSlope();
            double east=x,north=z;
            for(int d=48;d>=0;d-=4)
            {
                east=x-d*way.x;
                north=z-d*way.z;
                if(OceanWorld.Height(east,north)>1 && Grade(east,north)<22) break;
            }
            float bed=OceanWorld.Height(east,north);
            game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,bed+24,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            Call(game,"SetStation",Expedition.Station.Walking);
            Helmet(false);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var eyes=game.eyes;
            var inv=Quaternion.Inverse(game.Rotation);
            var eye=Place(east,north,bed+1.62f);
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=Place(east,north,bed+.05f);
            motor.enabled=true;
            Physics.SyncTransforms();
            float rise=OceanWorld.Height(east+way.x*32,north+way.z*32)-bed;
            var gaze=Quaternion.LookRotation(inv*(way+Vector3.up*Mathf.Clamp(rise/32-.055f,-.16f,.22f)),inv*Vector3.up);
            eyes.transform.SetPositionAndRotation(eye,gaze);
            var chosen=FlightSettings.Parse(game.Settings.Write());
            chosen.Choose("High");
            chosen.size=1;
            chosen.grain=0;
            chosen.Revision++;
            game.Settings=chosen;
            PictureOptions.Forced=true;
            try
            {
                yield return Frames(5);
                eyes.fieldOfView=64;
                var field=game.weather.GetComponent<FloraField>();
                for(int i=0;i<640;i++)
                {
                    game.weather.Simulate(game,1e-6f);
                    yield return Frames(1);
                }
                var response=eyes.GetComponent<CameraResponse>();
                response.Snap();
                yield return Frames(12);
                response.Release();
                Time.timeScale=0;
                var data=eyes.GetUniversalAdditionalCameraData();
                // A 720-line reference doubles the first fade distance at
                // 1440p. Bound the change to stay clear of the second fade.
                float focal=eyes.pixelHeight/(2*Mathf.Tan(eyes.fieldOfView*Mathf.Deg2Rad*.5f));
                float detail=Mathf.Clamp(focal*Mathf.Tan(32*Mathf.Deg2Rad)/360,1,2);
                foreach(string label in new[]{"A1","B1","C1","combined"})
                {
                    FloraField.ClearingDetail=label is "B1" or "combined"?detail:1;
                    chosen.edges=label is "C1" or "combined"?2:1;
                    chosen.Revision++;
                    yield return Frames(6);
                    while(ShaderUtil.anythingCompiling) yield return Frames(1);
                    yield return Frames(32);
                    Debug.Log($"LOOK {label} {PlayerViews.State(game)} detail {FloraField.ClearingDetail} trees {field.Count(0)} crossing {field.Crossing(0)} shrubs {field.Count(1)} crossing {field.Crossing(1)} sun {SolarSystem.Observe(game).Direction} post {data.renderPostProcessing}");
                    Save(label);
                }

                // Test the shared compute path at native size. Do this last
                // so PictureOptions cannot restore bilinear during setup.
                FloraField.ClearingDetail=1;
                chosen.edges=0;
                chosen.Revision++;
                yield return Frames(6);
                if(RenderPipelineManager.currentPipeline is UniversalRenderPipeline pipeline)
                {
                    const string id="unity.stp";
                    var options=UniversalRenderPipeline.asset.GetUpscalerOptions(id);
                    if(options) options.resolutionMode=UpscalerResolutionMode.CustomScaling;
                    bool registered=pipeline.SetUpscaler(id);
                    Debug.Log($"LOOK STP registered {registered} options {options} compute {SystemInfo.supportsComputeShaders}");
                    if(!registered) yield break;
                    yield return Frames(6);
                    while(ShaderUtil.anythingCompiling) yield return Frames(1);
                    yield return Frames(32);
                    var active=typeof(UniversalRenderPipeline).GetProperty("activeUpscalerName",Instance|Static);
                    Debug.Log($"LOOK STP selected {active?.GetValue(pipeline)} {PlayerViews.State(game)}");
                    Save("stp");
                }
            }
            finally
            {
                FloraField.ClearingDetail=1;
                RenderScale.Apply(UniversalRenderPipeline.asset,1);
                Time.timeScale=1;
                PictureOptions.Forced=false;
            }
        }
    }
}
