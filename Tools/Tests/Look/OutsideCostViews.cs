using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // What the outside view with O released costs, from the place of shot 0159. Turnstone hangs on her drill string there.
    // HELIOPAUSE_SHARED=0 HELIOPAUSE_SHIP=Turnstone HELIOPAUSE_SITE_SEED=987735 HELIOPAUSE_LOOK_SIZE=3456x2168 HELIOPAUSE_LOOK_VIEWS=outside-cost bash Tools/Tests/Look/render.sh . "$OUT/look"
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
            // The seed alone lands her elsewhere today. Go to the place his picture names.
            const int east=-20640,north=-64364;
            if(!LandingSite.Survey(OceanWorld.World,east,north,OceanWorld.Height(east,north),out var site,out _))
                throw new InvalidOperationException("No landing at the place of shot 0159");
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Clear)) throw new InvalidOperationException("Clear weather unavailable");
            yield return Frames(240);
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
            // Skipping the march also blacks out the sky, so the timing includes the sky lookup.
            var far=typeof(CloudMarch).GetField("far",Instance);
            var timing=new FrameTiming[1];
            // half draws a quarter of the pixels: what stays is triangles and work of a fixed size.
            var kinds=new[]{"willows","shrubs","beds","sedge","fungi"};
            var ways=new[]{"all","plants","ground","local","regional","water","march","shadows","plants+shadows","half"}
                .Concat(kinds).Append("control").ToArray();
            var shot=new Vector3(-17.490923f,14.980019f,19.965645f);
            var rotation=new Quaternion(.084486954f,.90863788f,-.22465479f,.34171560f);
            eyes.transform.SetPositionAndRotation(shot,rotation);
            for(int i=0;i<300;i++)
            {
                game.weather.Simulate(game,1e-6f);
                yield return Frames(1);
            }
            var ground=UnityEngine.Object.FindObjectsByType<MeshRenderer>()
                .Where(r=>r.sharedMaterial && !r.forceRenderingOff && r.sharedMaterial.shader.name is "Heliopause/Wet Basalt" or "Heliopause/Highland")
                .Select(r=>(renderer:r,local:r.sharedMaterial.shader.name=="Heliopause/Wet Basalt")).ToArray();
            Debug.Log($"LOOK outside {game.Latitude} {game.SurfaceAngle} height {game.Local.Position.y}, local {ground.Count(g=>g.local)} regional {ground.Count(g=>!g.local)}, sea {surface.enabled}, flora {flora.enabled}, cloud {game.weather.LocalAir.Coverage:F2} rain {game.weather.LocalAir.Rain:F2}");
            if(Math.Abs(game.Latitude+.010320)>1e-5 || Math.Abs(game.SurfaceAngle+.032182)>1e-5 || Math.Abs(game.Local.Position.y-23.9)>.5)
                throw new InvalidOperationException("Not the place of shot 0159");
            if(!ground.Any(g=>g.local) || ground.All(g=>g.local) || !surface.enabled || game.weather.LocalAir.Rain>0 || !flora.enabled || clouds==null) throw new InvalidOperationException("Missing outdoor draws");
            // One kind of plant goes by an empty triangle in its place. Its roots are chosen and submitted as before.
            var none=new Mesh{vertices=new Vector3[3],normals=new Vector3[3],triangles=new[]{0,1,2}};
            var batches=Part<Array>(flora,"batches").Cast<object>().ToList();
            var shape=batches.First(b=>b!=null).GetType().GetField("mesh");
            int each=FloraField.LinesPerSpecies*3;
            var grown=new List<(object batch,Mesh mesh,int kind)>();
            for(int i=0;i<batches.Count;i++)
                if(batches[i]!=null && shape.GetValue(batches[i]) is Mesh mesh && mesh) grown.Add((batches[i],mesh,Math.Min(i/each,4)));
            if(Part<object>(flora,"distantWillows") is {} distant && shape.GetValue(distant) is Mesh crown && crown) grown.Add((distant,crown,0));
            Debug.Log("LOOK outside plants drawn "+string.Join(", ",kinds.Select((kind,i)=>$"{kind} {flora.Count(i)} in {grown.Count(g=>g.kind==i)} meshes")));
            Save("outside-cost");
            // Times count only on a Studio alone. A shared one shows with a picture what each way leaves out.
            bool rehearsal=Environment.GetEnvironmentVariable("HELIOPAUSE_SHARED")!="0";
            for(int round=0;round<(rehearsal ? 1 : 2);round++)
            {
                foreach(string way in round==0 ? ways : ways.Reverse())
                {
                    flora.enabled=!way.Contains("plants");
                    pipeline.shadowDistance=way.Contains("shadows") ? .01f : 60;
                    foreach(var (renderer,local) in ground)
                        renderer.forceRenderingOff=way=="ground" || way==(local?"local":"regional");
                    pipeline.renderScale=way=="half" ? .5f : 1;
                    foreach(var (batch,mesh,kind) in grown) shape.SetValue(batch,way==kinds[kind] ? none : mesh);
                    var samples=new List<double>();
                    // The clouds take 76 frames for a round of their work, so every way sees one whole round.
                    for(int i=-12;i<(rehearsal ? 0 : 76);i++)
                    {
                        game.weather.Simulate(game,1e-6f);
                        if(way=="water") surface.enabled=band.enabled=false;
                        if(way=="march") far.SetValue(clouds,1f);
                        FrameTimingManager.CaptureFrameTimings();
                        yield return Frames(1);
                        if(i>=0 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                            samples.Add(timing[0].gpuFrameTime);
                    }
                    if(rehearsal)
                    {
                        Save("outside-cost-"+way);
                        continue;
                    }
                    if(samples.Count<60) throw new InvalidOperationException("Missing GPU timings for "+way);
                    samples.Sort();
                    Debug.Log(FormattableString.Invariant($"LOOK outside {round} {way} GPU median {samples[samples.Count/2]:F3} mean {samples.Average():F3} p95 {samples[samples.Count*95/100]:F3} ms n={samples.Count}"));
                }
            }
            UnityEngine.Object.Destroy(none);
            game.enabled=true;
        }
    }
}
