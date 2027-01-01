using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // A view of LookViews that also runs in a built player, for machines without
    // the editor. Both take the camera and the waiting times from here, so a view
    // has one definition. perf.py view starts it with HELIOPAUSE_LOOK (an output
    // folder), HELIOPAUSE_LOOK_VIEWS and HELIOPAUSE_LOOK_SIZE, as render.sh does.
    sealed class PlayerViews : MonoBehaviour
    {
        internal const int Opening=30, Clearing=60, Settling=45+3+60;
        // The sky keeps the clouds of the weather before for several seconds, and
        // what was drawn before differs between the title and the editor.
        internal const int Turning=CloudAtlas.Turnover;

        // lit is the side of the ship in the sun, 1 or -1.
        internal static bool Find(string name,float lit,out (Vector3 eye,Vector3 target,float fov) view)
        {
            view=name switch
            {
                "quarter" => (new(lit*17,5.5f,21),new(0,.8f,0),44),
                _ => default
            };
            return view.fov>0;
        }

        internal static float Lit => RenderSettings.sun.transform.forward.x<0 ? 1 : -1;

        // What has to agree before two pictures can be compared.
        internal static string State(Expedition game) => FormattableString.Invariant(
            $"ship {game.Hull.Name} at {game.Latitude*OceanWorld.Radius:F2},{game.SurfaceAngle*OceanWorld.Radius:F2} relief {ReliefMap.Revision} time {BinarySystem.Time:F2} sun {RenderSettings.sun.transform.forward:F4} eye {game.eyes.transform.position:F3} size {game.eyes.pixelWidth}x{game.eyes.pixelHeight} scale {UniversalRenderPipeline.asset.renderScale:F2} edges {game.eyes.GetUniversalAdditionalCameraData().antialiasing} ev {game.eyes.GetComponent<CameraResponse>()?.ExposureEV:F2} air {game.weather.Airflow.Seconds:F2} drift {game.weather.Airflow.Drift:F2} front {game.weather.DebugPanel.Capture().Start:F2} heading {game.weather.DebugPanel.Capture().Direction:F3} seat {game.Seat} outside {game.Outside} ground {game.weather.GroundObserver:F2} picture {game.Settings.preset} clouds {Shader.GetGlobalFloat("_CloudPace"):F0} plants {FloraField.Shape:F2},{FloraField.Distance:F2} shadows {UniversalRenderPipeline.asset.shadowDistance:F0},{UniversalRenderPipeline.asset.mainLightShadowmapResolution} lod {QualitySettings.lodBias:F2} level {QualitySettings.GetQualityLevel()} on {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType}");

        static string Setting(string name,string fallback) =>
            Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK"+name) is {Length:>0} value ? value : fallback;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if(Application.isEditor || Setting("","").Length==0) return;
            DontDestroyOnLoad(new GameObject("Player views").AddComponent<PlayerViews>().gameObject);
        }

        bool failed;

        void Awake()
        {
            Application.runInBackground=true;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            Application.logMessageReceived+=(message,trace,type)=>{
                if(type is LogType.Exception or LogType.Error or LogType.Assert) failed=true;
            };
            StartCoroutine(Take());
        }

        IEnumerator Take()
        {
            yield return Guard(Run());
            Debug.Log(failed ? "LOOK FAIL" : "LOOK PASS");
            Application.Quit(failed ? 1 : 0);
        }

        // Unity abandons a coroutine that throws. Quit instead of waiting for the timeout.
        IEnumerator Guard(IEnumerator run)
        {
            while(true)
            {
                object next;
                try
                {
                    if(!run.MoveNext()) break;
                    next=run.Current;
                }
                catch(Exception e)
                {
                    Debug.LogException(e);
                    failed=true;
                    Application.Quit(1);
                    yield break;
                }
                yield return next is IEnumerator inner ? Guard(inner) : next;
            }
        }

        static IEnumerator Frames(int count) { for(int i=0;i<count;i++) yield return null; }

        IEnumerator Run()
        {
            string name=Setting("_VIEWS","");
            if(!Find(name,1,out _)) throw new ArgumentException($"No player view is called '{name}'");
            var size=Setting("_SIZE","1920x1080").Split('x');
            int width=int.Parse(size[0]), height=int.Parse(size[1]);
            Expedition game;
            // The title grows the site and builds the shaders, which the editor does as it draws.
            for(float t=0;!(game=FindAnyObjectByType<Expedition>()) || !game.AtTitle || !game.MayRehearse;t+=Time.unscaledDeltaTime)
            {
                if(t>600) throw new TimeoutException("The title never finished the site");
                yield return null;
            }
            // Preferences of an earlier run on this machine must not choose the picture.
            // The editor draws the project's own, which is High, and never a smaller image.
            game.Settings=new FlightSettings();
            game.Settings.Choose("High");
            game.Settings.size=1;
            // From here on as LookViews.Run: the same weather, clock and number of frames.
            // The hour of the storm is chosen by the sun, so the clock goes first.
            BinarySystem.Reset();
            game.StageWeather(true);
            game.BeginSession();
            UnityEngine.Random.InitState(271828);
            Time.captureDeltaTime=1f/30;
            yield return Frames(Opening);
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Clear)) throw new InvalidOperationException("Clear weather unavailable");
            game.GetComponent<Instruments>().enabled=false;
            yield return Frames(Clearing);

            Find(name,Lit,out var view);
            yield return Frames(Turning);
            // The exposure adapts in real seconds, which a faster machine has fewer of.
            game.eyes.GetComponent<CameraResponse>().Snap();
            game.enabled=false;
            game.eyes.transform.SetPositionAndRotation(view.eye,Quaternion.LookRotation(view.target-view.eye));
            game.eyes.fieldOfView=view.fov;
            yield return Frames(Settling);
            yield return new WaitForEndOfFrame();
            Debug.Log($"LOOK {name} {State(game)}");
            var image=ScreenCapture.CaptureScreenshotAsTexture();
            if(image.width!=width || image.height!=height)
                throw new InvalidOperationException($"Asked for {width}x{height}, the window gave {image.width}x{image.height}");
            File.WriteAllBytes(Path.Combine(Setting("",""),name+".png"),image.EncodeToPNG());
            Destroy(image);
        }
    }
}
