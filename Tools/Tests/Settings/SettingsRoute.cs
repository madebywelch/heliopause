using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // The part of the settings only a finished release player can show: the
    // window, the shaders that made it into the build, the pace, the choice of
    // Automatic and what each preset costs. player.py copies it beside the game.
    sealed partial class SettingsRoute : MonoBehaviour
    {
        static string Folder => Environment.GetEnvironmentVariable("HELIOPAUSE_SETTINGS_ROUTE");
        static bool Wants(string leg) => Array.IndexOf((Environment.GetEnvironmentVariable("HELIOPAUSE_SETTINGS_LEGS") is {Length:>0} s?s:
            "saved,pages,window,pictures,automatic,cost").Split(','),leg)>=0;
        Expedition game;
        Instruments hud;
        Keyboard keys;
        int failures;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if(string.IsNullOrEmpty(Folder)) return;
            Application.runInBackground=true;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            // Nobody clicks the window on a farm Mac, so it has no focus.
            PictureOptions.Forced=true;
            var route=new GameObject("Settings route").AddComponent<SettingsRoute>();
            DontDestroyOnLoad(route.gameObject);
            route.StartCoroutine(route.Guard(route.Run()));
        }

        IEnumerator Guard(IEnumerator run)
        {
            while(true)
            {
                object next=null;
                bool more=false;
                try { more=run.MoveNext(); next=run.Current; }
                catch(Exception e) { Debug.LogException(e); failures++; }
                if(!more) break;
                yield return next is IEnumerator inner ? Guard(inner) : next;
            }
        }

        void Check(bool ok,string what)
        {
            Debug.Log((ok?"PASS ":"FAIL ")+what);
            if(!ok) failures++;
        }

        float loud;
        void Update() => AudioListener.volume=loud;

        static IEnumerator For(float seconds)
        {
            for(float end=Time.realtimeSinceStartup+seconds;Time.realtimeSinceStartup<end;) yield return null;
        }

        IEnumerator Shot(string name)
        {
            yield return For(.6f);
            ScreenCapture.CaptureScreenshot(Path.Combine(Folder,name+".png"));
            yield return For(.4f);
        }

        IEnumerator Run()
        {
            keys=InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            while(!(game=FindAnyObjectByType<Expedition>()) || !game.AtTitle) yield return null;
            hud=game.GetComponent<Instruments>();
            yield return For(4);
            Debug.Log($"ROUTE {SystemInfo.graphicsDeviceName} window {Screen.width} x {Screen.height} full {Screen.fullScreen} screen {Screen.currentResolution} room {Screen.mainWindowDisplayInfo.workArea} focus {Application.isFocused}");
            if(Wants("desktop"))
            {
                yield return Desktop();
                Debug.Log(failures==0?"ROUTE PASS":$"ROUTE FAILED {failures}");
                Application.Quit();
                yield break;
            }
            if(Wants("every"))
            {
                bool first=!File.Exists(Path.Combine(Folder,"every.txt"));
                Every(first);
                if(!first) new FlightSettings().Save();
                Debug.Log(failures==0?"ROUTE PASS":$"ROUTE FAILED {failures}");
                Application.Quit();
                yield break;
            }
            if(Wants("saved"))
            {
                bool first=!File.Exists(Path.Combine(Folder,"wrote.txt"));
                Saved();
                // Leaving the menus from here on would save other values.
                if(first) { Debug.Log("ROUTE PASS"); Application.Quit(); yield break; }
            }
            hud.OpenTitleSettings();
            yield return Shot("title-settings");
            game.TitleSettings=false;
            game.BeginSession();
            keys.MakeCurrent();
            yield return For(5);
            var body=game.GetComponent<CharacterController>();
            if(Wants("pages")) yield return Pages();
            if(Wants("window")) yield return Window();
            if(Wants("pictures")) yield return Pictures(body);
            if(Wants("automatic")) yield return Automatic();
            if(Wants("cost")) yield return Costs();
            if(Wants("captures")) yield return Captures();
            yield return Try();
            game.Settings=new FlightSettings();
            Debug.Log(failures==0?"ROUTE PASS":$"ROUTE FAILED {failures}");
            Application.Quit();
        }

        [Serializable]
        struct ShotPace
        {
            public int SelectedFps, TargetFrameRate, VSyncCount;
        }

        IEnumerator Captures()
        {
            string folder=Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT"),"Shots");
            var shots=game.GetComponent<Snapshots>();
            var previous=game.Settings;
            try
            {
                foreach(int frames in new[]{30,60,0})
                {
                    game.Settings=new FlightSettings { frames=frames, vsync=frames!=60 };
                    PictureOptions.Pace(game.Settings,true);
                    yield return null;
                    int target=Application.targetFrameRate, sync=QualitySettings.vSyncCount;
                    string path=Path.Combine(folder,Snapshots.Next(folder).ToString("0000")+".json");
                    yield return Tap(Key.U);
                    while(shots.Busy) yield return null;
                    var shot=JsonUtility.FromJson<ShotPace>(File.ReadAllText(path));
                    Check(shot.SelectedFps==frames && shot.TargetFrameRate==target && shot.VSyncCount==sync,
                        $"U captured {shot.SelectedFps} fps, target {shot.TargetFrameRate}, sync {shot.VSyncCount}, expected {frames}, {target}, {sync}");
                }
            }
            finally
            {
                game.Settings=previous;
                PictureOptions.Pace(previous,true);
            }
        }

        // Written by the run before this one, so it went through a real restart.
        void Saved()
        {
            string marker=Path.Combine(Folder,"wrote.txt");
            if(!File.Exists(marker))
            {
                var s=game.Settings=new FlightSettings { fullscreen=false };
                SettingsTable.Find("clouds").Change(s,1);
                SettingsTable.Find("nature").Change(s,.35f);
                SettingsTable.Find("frames").Change(s,3);
                KeyMap.Assign(s,Array.FindIndex(KeyMap.Deeds,d=>d.Id=="foot.use"),Key.G);
                s.Save();
                File.WriteAllText(marker,s.Write());
                Debug.Log("PASS settings written for the next start");
                return;
            }
            var back=FlightSettings.Read();
            Check(back.Write()==File.ReadAllText(marker) && back.clouds==1 && back.frames==120 && back.keys=="foot.use=G","settings survive closing the game");
            Check(Application.targetFrameRate==120,"and are in force before the first picture, limit "+Application.targetFrameRate);
            new FlightSettings().Save();
            game.Settings=new FlightSettings();
        }

        IEnumerator Pages()
        {
            game.SetPaused(true);
            foreach(string name in SettingsTable.Pages)
            {
                hud.OpenPage(name);
                yield return Shot("page-"+name.Replace(" ","").ToLowerInvariant());
            }
            hud.OpenPage(SettingsTable.Graphics);
            for(int i=0;i<12;i++) hud.Do(Instruments.MenuStep.Down);
            yield return Shot("page-graphics-down");
            hud.OpenPage(SettingsTable.Keys);
            for(int i=0;i<KeyMap.Deeds.Length-1;i++) hud.Do(Instruments.MenuStep.Down);
            yield return Shot("page-keys-down");
            hud.Do(Instruments.MenuStep.Use);
            yield return Shot("page-keys-waiting");
            hud.OpenPage(SettingsTable.Display);
            hud.Do(Instruments.MenuStep.Down);
            hud.Do(Instruments.MenuStep.More);
            yield return Shot("page-keep");
            hud.Do(Instruments.MenuStep.Back);
            game.Settings.text=2;
            hud.OpenPage(SettingsTable.Comfort);
            yield return Shot("page-largest");
            game.Settings=new FlightSettings();
            // A moved key in the hints on foot, at the helm and in the menu.
            foreach(var (id,key) in new[]{("foot.use",Key.G),("foot.crouch",Key.LeftBracket),("ship.hover",Key.F5),("ship.rise",Key.RightShift),("ship.engine",Key.N)})
                Check(KeyMap.Assign(game.Settings,Array.FindIndex(KeyMap.Deeds,d=>d.Id==id),key)==null,$"{id} moves to {key}");
            yield return Shot("moved-menu");
            game.SetPaused(false);
            yield return Shot("moved-foot");
            typeof(Expedition).GetMethod("SetStation",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return For(1.5f);
            yield return Shot("moved-helm");
            KeyMap.Reset(game.Settings);
            yield return For(1);
            yield return Shot("plain-helm");
            typeof(Expedition).GetMethod("SetStation",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Walking});
            yield return For(1);
        }

        IEnumerator Desktop()
        {
            Check(FlightSettings.Fresh().fullscreen && FlightSettings.Parse("{\"version\":2,\"fullscreen\":false}").fullscreen,
                "first start and old default fill the screen");
            Check(!FlightSettings.Parse(new FlightSettings { fullscreen=false }.Write()).fullscreen,"chosen window survives a restart");
            var oldPace=FlightSettings.Parse("{\"version\":3,\"vsync\":false,\"fullscreen\":false}");
            Check(oldPace.vsync==(Application.platform==RuntimePlatform.OSXPlayer) && !oldPace.fullscreen,
                "only Mac players inherit screen sync and keep their chosen window");
            oldPace.vsync=false;
            Check(!FlightSettings.Parse(oldPace.Write()).vsync,"turning off screen sync survives a restart");
            var placement=new PictureOptions.Placement { display="second",size=new(950,720),position=new(21,55) };
            var room=new RectInt(0,20,1600,1000);
            Check(placement.Fit("second",room)==new RectInt(21,55,950,720),"chosen size and place on second display");
            Check(placement.Fit("remaining",room)==new RectInt(160,120,1280,800),"lost display centers on remaining screen");
            string[] old={"game","-screen-fullscreen","0","-screen-width","1280","-screen-height","800"};
            Check(!FlightSettings.WindowFlags(old) && FlightSettings.WindowFlags(new[]{"game","-logFile","test","-screen-fullscreen","0"}),
                "launcher 2 follows preferences and test flags win");
            var desk=Screen.mainWindowDisplayInfo;
            Check(Screen.fullScreenMode==FullScreenMode.FullScreenWindow && Screen.width==desk.width && Screen.height==desk.height,
                $"first start {Screen.width} x {Screen.height} on {desk.width} x {desk.height}, {Screen.fullScreenMode}");
            foreach(bool full in new[]{false,true})
            {
                Press(Key.LeftCtrl,Key.LeftMeta,Key.F);
                yield return null;
                yield return null;
                Check(!keys.fKey.isPressed,"shortcut consumes F");
                Press();
                yield return For(8);
                Check(game.Settings.fullscreen==full && Screen.fullScreen==full && game.AtTitle,
                    $"toggle to full {full} gives {Screen.width} x {Screen.height}, {Screen.fullScreenMode}, setting {game.Settings.fullscreen}");
            }
        }

        IEnumerator Window()
        {
            game.Settings.fullscreen=false;
            var option=SettingsTable.Find("windowSize");
            for(int i=0;i<4;i++)
            {
                hud.Change(option,s=>option.Change(s,i));
                yield return For(1.5f);
                var want=SettingsTable.Fits(i);
                var most=SettingsTable.Fits(3);
                Check(Screen.width==Mathf.Min(want.x,most.x) && Screen.height==Mathf.Min(want.y,most.y),$"window size {option.Levels[i]} gives {Screen.width} x {Screen.height}");
            }
            game.SetPaused(true);
            yield return For(.5f);
            hud.Change(option,s=>option.Change(s,0));
            yield return For(2);
            int w=Screen.width, h=Screen.height;
            var full=SettingsTable.Find("window");
            hud.Change(full,s=>full.Change(s,1));
            yield return For(4);
            Check(Screen.fullScreen && Screen.width>w,$"full screen gives {Screen.width} x {Screen.height}, {Screen.fullScreenMode}");
            Debug.Log($"ROUTE waiting, pending {hud.Pending}, paused {game.Paused}");
            for(float end=Time.realtimeSinceStartup+20;Time.realtimeSinceStartup<end && (hud.Pending || Screen.fullScreen || Screen.width!=w);) yield return null;
            Debug.Log($"ROUTE after waiting, pending {hud.Pending}, setting {game.Settings.fullscreen}, full {Screen.fullScreen}");
            Check(!hud.Pending && !game.Settings.fullscreen,"nobody keeps the full screen, so the old setting comes back");
            // macOS moves only the program in front in and out of the full
            // screen, and nobody sits at a farm Mac to put this one there.
            if(Screen.fullScreen) Debug.Log("ROUTE NOT PROVEN: this Mac did not let the window out of the full screen. Try it with the game in front.");
            else Check(Screen.width==w && Screen.height==h,$"and so does the window, {Screen.width} x {Screen.height}");
            game.SetPaused(false);
            Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
            yield return For(2);
        }

        IEnumerator Pictures(CharacterController body)
        {
            var light=-RenderSettings.sun.transform.forward;
            var eye=new Vector3((light.x>0?1:-1)*15,0,-4);
            if(Physics.Raycast(eye+Vector3.up*30,Vector3.down,out var ground,80)) eye=ground.point+Vector3.up*.05f;
            body.enabled=false;
            game.transform.position=eye;
            body.enabled=true;
            game.Feet.Reset();
            yield return For(2);
            // The same moment with each setting, with the clock standing still.
            Time.timeScale=0;
            hud.enabled=false;
            Texture2D plain=null;
            foreach(var (name,change) in new (string,Action<FlightSettings>)[]{
                ("today",s=>{}),("again",s=>{}),("low",s=>s.Choose("Low")),("medium",s=>s.Choose("Medium")),("ultra",s=>s.Choose("Ultra")),
                ("brightness",s=>s.brightness=30),("grain",s=>s.grain=100),("rim",s=>s.vignette=false),("glow",s=>s.glow=0),("haze",s=>s.haze=false),
                ("corners",s=>s.corners=0),("shadows",s=>s.shadows=0),("clouds",s=>s.clouds=0),("plants",s=>s.plants=0),("reflections",s=>s.reflections=false),
                ("edges",s=>s.edges=0),("calm",s=>s.edges=2),("half",s=>s.size=.5f),("half-soft",s=>{ s.size=.5f; s.enlarge=1; }),("half-dull",s=>{ s.size=.5f; s.sharpness=0; }),
                ("sight-red",s=>s.sight=1),("sight-blue",s=>s.sight=2)})
            {
                game.Settings=new FlightSettings();
                change(game.Settings);
                yield return For(1.2f);
                yield return new WaitForEndOfFrame();
                var shot=ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(Folder,"set-"+name+".png"),shot.EncodeToPNG());
                if(!plain) { plain=shot; continue; }
                var a=plain.GetPixelData<Color32>(0);
                var b=shot.GetPixelData<Color32>(0);
                long moved=0, sum=0;
                for(int i=0;i<a.Length && a.Length==b.Length;i++)
                {
                    int d=Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);
                    sum+=d;
                    if(d>12) moved++;
                }
                float mean=sum/(3f*a.Length);
                Debug.Log(FormattableString.Invariant($"ROUTE {name} changes {100f*moved/a.Length:F2} % of the picture, {mean:F3} of 255 on average"));
                if(name=="again") noise=mean;
                else Check(mean>noise,$"{name} changes the picture in a release player");
                Destroy(shot);
            }
            Destroy(plain);
            hud.enabled=true;
            Time.timeScale=1;
            game.Settings=new FlightSettings();
        }

        float noise;

        IEnumerator Automatic()
        {
            game.Settings=new FlightSettings();
            game.Settings.Choose(FlightSettings.Automatic);
            game.SetPaused(true);
            yield return For(.4f);
            yield return Shot("measuring");
            for(float end=Time.realtimeSinceStartup+90;Time.realtimeSinceStartup<end && game.Settings.Unmeasured;) yield return null;
            yield return For(.5f);
            Check(!game.Settings.Unmeasured && Application.targetFrameRate==60,$"Automatic chose {game.Settings.level}. {game.Settings.measured}");
            hud.OpenPage(SettingsTable.Display);
            yield return Shot("automatic");
            game.SetPaused(false);
        }

        // The presets take turns in one view. Other programs only ever add
        // time, so the quickest tenth of the pictures is the honest one.
        IEnumerator Costs()
        {
            var latest=new FrameTiming[1];
            // The camera draws into a texture, so a small screen is no limit.
            var picture=new RenderTexture(2974,1466,32,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            game.eyes.targetTexture=picture;
            var presets=FlightSettings.Presets;
            var times=Array.ConvertAll(presets,p=>new List<double>());
            for(int pass=0;pass<13;pass++)
                for(int i=0;i<presets.Length;i++)
                {
                    game.Settings=new FlightSettings();
                    game.Settings.Choose(presets[i].Name);
                    // Hold the size, or the governor would answer to the load.
                    if(game.Settings.size==0) game.Settings.size=1;
                    yield return For(.4f);
                    for(int n=0;n<40;n++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        yield return null;
                        // The first round builds the shaders.
                        if(pass>0 && FrameTimingManager.GetLatestTimings(1,latest)>0 && latest[0].gpuFrameTime>0) times[i].Add(latest[0].gpuFrameTime);
                    }
                }
            game.eyes.targetTexture=null;
            Destroy(picture);
            var quick=new double[presets.Length];
            for(int i=0;i<presets.Length;i++)
            {
                times[i].Sort();
                quick[i]=times[i][times[i].Count/10];
                Debug.Log(FormattableString.Invariant($"ROUTE cost {presets[i].Name} {quick[i]:0.00} ms on the graphics chip at 2974 x 1466, half of the pictures under {times[i][times[i].Count/2]:0.00}"));
            }
            Check(quick[0]<quick[1] && quick[1]<quick[2]*1.03 && quick[3]>quick[2]*1.15,"the presets cost what they say, Low least and Ultra most");
        }
    }
}
