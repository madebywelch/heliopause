using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Unity.Collections;
using UnityEngine.InputSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // What the see-through view behind O costs, from the place of shot 0159, apart from the outside camera it brings. Turnstone hangs on her drill string there.
    // HELIOPAUSE_SHIP=Turnstone HELIOPAUSE_SITE_SEED=987735 HELIOPAUSE_LOOK_SIZE=3456x2168 HELIOPAUSE_LOOK_VIEWS=survey-cost
    public static partial class LookViews
    {
        [LookView("survey-eyes")]
        static IEnumerator SurveyEyes(Vector3 spot,Vector3 light)
        {
            // Kestrel, first on her feet and then in the recorded crash crater.
            game.Settings.hud=true;
            game.Settings.music=0;
            game.GetComponent<Instruments>().enabled=true;
            Call(game,"SetStation",Expedition.Station.Helm);
            game.damage.Contact(new(0,-.12f,13.35f),Vector3.back,34,0);
            game.damage.Contact(new(4.34f,1.05f,-1.2f),Vector3.left,38,0);
            yield return Frames(100);
            IEnumerator Scan(string name)
            {
                Press(Key.O);
                yield return Frames(16);
                Debug.Log($"LOOK {name} scan {game.damage.Surveying} exterior {game.Exterior} eye {game.eyes.transform.position} ground rise {game.Local.SurfaceRise}");
                Save(name);
                Press();
                yield return Frames(5);
            }
            yield return Scan("survey-helm");
            Call(game,"SetStation",Expedition.Station.Walking);
            yield return Frames(24);
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=Kestrel.Spawn;
            motor.enabled=true;
            Face(177,7);
            yield return Frames(32);
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using(var film=File.Create(Path.Combine(Folder,"survey-film.txt")))
            using(var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"survey-audio.txt"))))
            {
                File.WriteAllText(Path.Combine(Folder,"survey-rate.txt"),AudioSettings.outputSampleRate.ToString());
                if(!AudioRenderer.Start()) throw new InvalidOperationException("Missing audio renderer");
                AudioListener.volume=game.Settings.volume;
                try
                {
                    for(int i=0;i<165;i++)
                    {
                        if(i==30) Press(Key.O);
                        if(i==50) Press(Key.O,Key.W);
                        if(i==86) Press(Key.O);
                        if(i==132) Press();
                        Face(Mathf.SmoothStep(177,139,(i-39)/78f),7);
                        yield return Frames(1);
                        int n=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
                        if(n>0 && AudioRenderer.Render(buffer))
                            foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                        if(i==106) Save("survey-cabin");
                        Grab(image);
                        var jpg=image.EncodeToJPG(92);
                        film.Write(jpg,0,jpg.Length);
                    }
                }
                finally { AudioRenderer.Stop(); UnityEngine.Object.Destroy(image); }
            }
            Place(new(11,0,4),-126);
            Face(-126,-6);
            yield return Frames(30);
            yield return Scan("survey-beside");
            Call(game,"SetStation",Expedition.Station.Helm);
            yield return CrashChecks.Owned(game);
            yield return Scan("survey-buried-helm");
            Set(game,"Exterior",true);
            Set(game,"azimuth",-53f);
            Set(game,"elevation",28f);
            yield return Frames(10);
            yield return Scan("survey-buried-outside");
        }

        [LookView("survey-cost")]
        static IEnumerator SurveyCost(Vector3 spot,Vector3 light)
        {
            var hull=game.damage;
            var root=game.Model.transform;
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
            Debug.Log($"LOOK survey drawn as {low.preset}, shadows to {pipeline.shadowDistance} m, clouds {Shader.GetGlobalFloat("_CloudPace")}, plants {FloraField.Distance}, {game.eyes.pixelWidth} x {game.eyes.pixelHeight} at {pipeline.renderScale}");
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
            Dictionary<MeshRenderer,Material[]> Paint() => root.GetComponentsInChildren<MeshRenderer>(true).ToDictionary(r=>r,r=>r.sharedMaterials);

            // The camera that O gives to a pilot in the cabin, somebody on foot beside the hull, and the cabin he left.
            var places=new (string name,Vector3 eye,Quaternion look)[]
            {
                ("shot",new(-17.490922927856445f,14.980018615722656f,19.96564483642578f),
                    new(.0844869539141655f,.9086378812789917f,-.22465479373931885f,.34171560406684875f)),
                ("beside",new(9,1.9f,8),Quaternion.LookRotation(new(-9,-.2f,-7))),
                ("cabin",new(-1.56f,1.85f,3.6f),Quaternion.LookRotation(new(.4f,-.1f,1)))
            };
            var timing=new FrameTiming[1];
            // "bare" holds O and draws nothing of the ship: what is left is the land that a solid hull would hide.
            var ways=new[]{"released","held","bare"};
            var hidden=new List<MeshRenderer>();
            var survey=Resources.Load<Shader>("DamageSurvey");
            void Hold(string way)
            {
                foreach(var skin in hidden) skin.forceRenderingOff=false;
                hidden.Clear();
                hull.SetSurvey(game,way!="released");
                if(way!="bare") return;
                foreach(var skin in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
                    if(skin.enabled && !skin.forceRenderingOff && skin.sharedMaterial && skin.sharedMaterial.shader==survey)
                    {
                        skin.forceRenderingOff=true;
                        hidden.Add(skin);
                    }
            }
            foreach(bool torn in new[]{false,true})
            {
                if(torn)
                {
                    hull.Contact(new(2.2f,1.05f,3.2f),new(-1,0,0),26,0);
                    yield return Frames(90);
                }
                var before=Paint();
                foreach(var (place,eye,look) in places)
                {
                    if(torn && place=="cabin") continue;
                    game.eyes.transform.SetPositionAndRotation(eye,look);
                    yield return Frames(40);
                    var tried=place=="cabin" ? new[]{"released"} : ways;
                    var spent=tried.ToDictionary(w=>w,_=>new List<double>());
                    for(int round=0;round<4;round++)
                        foreach(var way in round%2==0 ? tried : Enumerable.Reverse(tried))
                        {
                            Hold(way);
                            yield return Frames(10);
                            for(int i=0;i<20;i++)
                            {
                                FrameTimingManager.CaptureFrameTimings();
                                yield return Frames(1);
                                if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) spent[way].Add(timing[0].gpuFrameTime);
                            }
                            if(round==0)
                            {
                                Save($"survey-{game.Hull.Name}-{(torn?"torn":"whole")}-{place}-{way}");
                                if(way=="held") Layers(root,place+" "+way);
                            }
                            Hold("released");
                            yield return Frames(2);
                        }
                    double Median(string name) { var list=spent[name]; list.Sort(); return list.Count>0 ? list[list.Count/2] : 0; }
                    // On a shared Studio the quick frames are the undisturbed ones.
                    double Tenth(string name) => spent[name].Count>0 ? spent[name][spent[name].Count/10] : 0;
                    double free=Median("released");
                    foreach(var way in tried)
                        Debug.Log(FormattableString.Invariant($"LOOK survey {game.Hull.Name} {(torn?"torn":"whole")} {place} {way}: GPU {Median(way):F2} ms, {Median(way)-free:+0.00;-0.00} ms, best tenth {Tenth(way):F2} ms, {Tenth(way)-Tenth("released"):+0.00;-0.00} ms, of {spent[way].Count}"));
                }
                var after=Paint();
                foreach(var (skin,paint) in before)
                    if(!skin || !after[skin].SequenceEqual(paint)) throw new InvalidOperationException("O did not give back "+(skin ? skin.name : "a part"));
                Debug.Log($"LOOK survey {game.Hull.Name} gave back {before.Count} parts");
            }
            game.enabled=true;
        }

        // How many surfaces lie over one pixel, counted on the side at the size of the picture.
        static void Layers(Transform root,string way)
        {
            var eyes=game.eyes;
            var target=RenderTexture.GetTemporary(eyes.pixelWidth,eyes.pixelHeight,0,RenderTextureFormat.RFloat);
            var count=new Material(Shader.Find("Hidden/Look/SurveyLayers"));
            var survey=Resources.Load<Shader>("DamageSurvey");
            using var draw=new CommandBuffer();
            draw.SetRenderTarget(target);
            draw.ClearRenderTarget(false,true,Color.clear);
            draw.SetViewProjectionMatrices(eyes.worldToCameraMatrix,eyes.projectionMatrix);
            int parts=0;
            long corners=0;
            foreach(var skin in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
            {
                if(!skin.enabled || skin.forceRenderingOff || !skin.sharedMaterial || skin.sharedMaterial.shader!=survey) continue;
                var mesh=skin.GetComponent<MeshFilter>().sharedMesh;
                parts++;
                for(int i=0;i<mesh.subMeshCount;i++)
                {
                    corners+=mesh.GetIndexCount(i);
                    draw.DrawRenderer(skin,count,i,0);
                }
            }
            Graphics.ExecuteCommandBuffer(draw);
            var read=AsyncGPUReadback.Request(target,0,TextureFormat.RFloat);
            read.WaitForCompletion();
            var deep=read.GetData<float>().ToArray().Where(v=>v>0).ToArray();
            Array.Sort(deep);
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(count);
            Debug.Log(FormattableString.Invariant($"LOOK survey layers {game.Hull.Name} {way}: {parts} parts, {corners/3} triangles, {deep.Length} pixels, mean {(deep.Length>0?deep.Average():0):F1}, median {(deep.Length>0?deep[deep.Length/2]:0)}, 99% {(deep.Length>0?deep[deep.Length*99/100]:0)}, most {(deep.Length>0?deep[^1]:0)}"));
        }
    }
}
