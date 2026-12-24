using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // Copied only into an isolated editor project by render.sh.
    [InitializeOnLoad, Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class LightingChecks
    {
        const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.FlattenHierarchy;
        const int Frames=180;
        static string Folder=>Environment.GetEnvironmentVariable("HELIOPAUSE_LIGHTING");
        static Expedition game;
        static EditorWindow view;
        static readonly long[] ticks=new long[Frames+1];
        static readonly double[] gpu=new double[Frames];
        static readonly FrameTiming[] timing=new FrameTiming[1];
        static int rendered,samples,previousFrame;
        static bool measuring;
        static double deadline;
        static bool failed;

        static LightingChecks()
        {
            if(string.IsNullOrEmpty(Folder)) return;
            EditorApplication.playModeStateChanged+=state=>{
                if(state!=PlayModeStateChange.EnteredPlayMode) return;
                deadline=EditorApplication.timeSinceStartup+300;
                EditorApplication.update+=Watchdog;
                game=UnityEngine.Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(Run());
            };
            Application.logMessageReceived+=(message,trace,type)=>{
                if(type is not (LogType.Exception or LogType.Error or LogType.Assert))return;
                // In batch mode the editor indexer can start before its search database exists.
                if(message.StartsWith("ArgumentOutOfRangeException",StringComparison.Ordinal) &&
                    trace.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup") && !trace.Contains("Heliopause."))return;
                failed=true;
                File.AppendAllText(Path.Combine(Folder,"failure.txt"),message+"\n"+trace+"\n");
                if(type==LogType.Exception) EditorApplication.Exit(1);
            };
        }

        public static void Start()
        {
            if(string.IsNullOrEmpty(Folder) || !File.Exists(".lighting-cache"))throw new InvalidOperationException();
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Application.runInBackground=true;
            ShaderUtil.allowAsyncCompilation=false;
            EditorApplication.EnterPlaymode();
        }

        static void Watchdog()
        {
            if(EditorApplication.timeSinceStartup<deadline)return;
            Debug.LogError($"LIGHTING timeout after {rendered} rendered frames");
            EditorApplication.Exit(1);
        }

        // Use the Game view so render features, UI and camera stacking remain intact.
        static void SetResolution()
        {
            view=EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"),false,null,false);
            view.Show();
            view.ShowTab();
            var sizes=Type.GetType("UnityEditor.GameViewSizes,UnityEditor");
            var instance=typeof(ScriptableSingleton<>).MakeGenericType(sizes).GetProperty("instance",Static).GetValue(null);
            var group=sizes.GetProperty("currentGroup",Instance).GetValue(instance);
            var labels=(string[])group.GetType().GetMethod("GetDisplayTexts",Instance).Invoke(group,null);
            int index=Array.FindIndex(labels,s=>s.Contains("1920x1080"));
            if(index<0)throw new InvalidOperationException("No Full HD Game view preset.");
            view.GetType().GetProperty("selectedSizeIndex",Instance).SetValue(view,index);
            view.Repaint();
        }

        static void Rendered(ScriptableRenderContext context,Camera camera)
        {
            if(camera!=game.eyes || previousFrame==Time.frameCount)return;
            previousFrame=Time.frameCount;
            rendered++;
            if(measuring && samples<=Frames)
            {
                ticks[samples]=Stopwatch.GetTimestamp();
                if(samples>0 && FrameTimingManager.GetLatestTimings(1,timing)>0)
                    gpu[samples-1]=timing[0].gpuFrameTime;
                samples++;
            }
            FrameTimingManager.CaptureFrameTimings();
        }

        static void Save(string label)
        {
            var type=Type.GetType("UnityEditor.PlayModeView,UnityEditor");
            var rt=(RenderTexture)type.GetField("m_TargetTexture",Instance).GetValue(view);
            if(!rt || rt.width!=1920 || rt.height!=1080 || game.eyes.pixelWidth!=1920 || game.eyes.pixelHeight!=1080)
                throw new InvalidOperationException($"Expected 1920x1080, got {rt?.width}x{rt?.height}, camera {game.eyes.pixelWidth}x{game.eyes.pixelHeight}.");
            var prior=RenderTexture.active;
            var copy=RenderTexture.GetTemporary(rt.width,rt.height,0,RenderTextureFormat.ARGB32);
            var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            try
            {
                if(SystemInfo.graphicsUVStartsAtTop)Graphics.Blit(rt,copy,new Vector2(1,-1),Vector2.up);
                else Graphics.Blit(rt,copy);
                RenderTexture.active=copy;
                image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(Folder,label+".png"),image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=prior;
                RenderTexture.ReleaseTemporary(copy);
                UnityEngine.Object.Destroy(image);
            }
        }

        static string Quantile(double[] values,float q) => values.Length==0 ? "NA" :
            values[(int)Math.Ceiling(values.Length*q)-1].ToString("F3",CultureInfo.InvariantCulture);

        static IEnumerator Measure(string label)
        {
            int start=rendered;
            while(ShaderUtil.anythingCompiling || rendered-start<40)
            {
                if(ShaderUtil.anythingCompiling)start=rendered;
                view.Repaint();
                yield return null;
            }
            var camera=game.eyes.transform;
            if(Math.Abs(Time.timeAsDouble-3)>.0001)
                throw new InvalidOperationException("Unexpected simulation time "+Time.timeAsDouble);
            var position=camera.position;
            var rotation=camera.rotation;
            Debug.Log($"LIGHTING {label} sim={Time.timeAsDouble:F5} position={position:F4} rotation={rotation:F5} FOV={game.eyes.fieldOfView:F3} wind={game.weather.Airflow.Wind:F4} rain={game.weather.shower.randomSeed} drops={game.weather.shower.particleCount}");
            samples=0;
            Array.Clear(gpu,0,gpu.Length);
            measuring=true;
            while(samples<=Frames)
            {
                view.Repaint();
                yield return null;
            }
            measuring=false;
            if(camera.position!=position || camera.rotation!=rotation || ShaderUtil.anythingCompiling)
                throw new InvalidOperationException("Camera moved or shader compilation resumed during "+label);
            Save(label);
            var wall=new double[Frames];
            using(var raw=new StreamWriter(Path.Combine(Folder,label+".csv")))
            {
                raw.WriteLine("frame,wall_ms,gpu_ms");
                for(int i=0;i<Frames;i++)
                {
                    wall[i]=(ticks[i+1]-ticks[i])*1000.0/Stopwatch.Frequency;
                    raw.WriteLine(FormattableString.Invariant($"{i+1},{wall[i]:F6},{gpu[i]:F6}"));
                }
            }
            var valid=Array.FindAll(gpu,x=>double.IsFinite(x) && x>0);
            Array.Sort(wall);
            Array.Sort(valid);
            string line=$"{label},{Frames},{Quantile(wall,.5f)},{Quantile(wall,.95f)},{valid.Length},{Quantile(valid,.5f)},{Quantile(valid,.95f)}";
            File.AppendAllText(Path.Combine(Folder,"timings.csv"),line+"\n");
            Debug.Log("LIGHTING "+line);
        }

        static IEnumerator Run()
        {
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            InputSystem.AddDevice<Keyboard>().MakeCurrent();
            InputSystem.AddDevice<Mouse>().MakeCurrent();
            InputSystem.Update();
            UnityEngine.Random.InitState(271828);
            // Shuriken assigns per-emitter seeds independently of UnityEngine.Random.
            var rain=game.weather.shower;
            if(!rain.isStopped)rain.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            rain.randomSeed=271828;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            Time.captureDeltaTime=1f/30;
            ShaderUtil.allowAsyncCompilation=false;
            SetResolution();
            RenderPipelineManager.endCameraRendering+=Rendered;
            game.GetComponent<Instruments>().enabled=false;
            for(int i=0;i<90;i++)yield return null;
            Time.timeScale=0;
            Time.captureDeltaTime=0;
            if(GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset pipeline || pipeline.renderScale!=1)
                throw new InvalidOperationException("Native 1:1 URP render scale required.");
            Debug.Log($"LIGHTING {Application.unityVersion} {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType} pipeline={GraphicsSettings.currentRenderPipeline} quality={QualitySettings.GetQualityLevel()} Vesper={OceanWorld.Seed(0)}");
            // The asset setting alone cannot tell us if the runtime accepted GPU-driven draws.
            var drawer=typeof(GPUResidentDrawer);
            Debug.Log($"LIGHTING drawer configured={drawer.GetMethod("IsEnabledFromSettings",Static)?.Invoke(null,null)} initialized={drawer.GetMethod("IsInitialized",Static)?.Invoke(null,null)}");
            File.WriteAllText(Path.Combine(Folder,"timings.csv"),"view,frames,wall_p50_ms,wall_p95_ms,gpu_samples,gpu_p50_ms,gpu_p95_ms\n");
            yield return Measure("Cabin");
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Measure("Helm");
            typeof(Expedition).GetProperty("Exterior",Instance).SetValue(game,true);
            typeof(Expedition).GetField("azimuth",Instance).SetValue(game,-149f);
            typeof(Expedition).GetField("elevation",Instance).SetValue(game,14f);
            yield return Measure("Quarter");
            game.eyes.transform.SetPositionAndRotation(new Vector3(8,3,1),Quaternion.Euler(8,84,0));
            // The player controller normally resets the exterior camera each frame.
            // Its OnDisable unfreezes time, so restore the frozen clock immediately.
            game.enabled=false;
            Time.timeScale=0;
            yield return Measure("Landscape");
            RenderPipelineManager.endCameraRendering-=Rendered;
            Debug.Log(failed?"LIGHTING FAIL":"LIGHTING PASS");
            EditorApplication.Exit(failed?1:0);
        }
    }
}
