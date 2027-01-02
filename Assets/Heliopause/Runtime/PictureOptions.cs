using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // Turns the chosen settings into what is drawn. High changes nothing at
    // all: every part of it is what the scene and its film already ask for.
    [DefaultExecutionOrder(-600), Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public sealed partial class PictureOptions : MonoBehaviour
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        const float Glow=.23f, Grain=.5f;

        Expedition game;
        UniversalRenderPipelineAsset asset;
        UniversalAdditionalCameraData eyes;
        FlightSettings shown;
        int revision=-1;
        RefreshRate beat;
        Vector2Int pixels;
        // Settings are edited in place. Keep the values that affect the picture
        // or its workload, including effects drawn outside Show.
        ((int frames,bool vsync,bool fullscreen,bool racing) display,
         (float size,float floor,int enlarge,float sharpness) scale,
         (int shadows,int corners,int clouds,int plants,int edges,bool reflections,bool haze,bool keepGround) scene,
         (float glow,float grain,float brightness,bool vignette,int sight,float blur) film,
         (float foot,float seat) view) applied;
        Shade normal;
        float crisp, originalScale;
        ScriptableRendererFeature corners;
        VolumeProfile film;
        Bloom glow;
        Vignette rim;
        FilmGrain grain;
        ChannelMixer hues;
        LiftGammaGain light;
        ScreenSpaceReflectionVolumeSettings mirrors;
        ScreenSpaceAmbientOcclusionVolumeOverride rough;
        internal Measure Judge { get; private set; }

        // The picture tests and the editor share one pipeline asset with the
        // sources. Only a player, or a check that asks for it, may change it.
        internal static bool Forced;
        internal static bool Live => Forced || !Application.isEditor && !Application.isBatchMode;

        // While Automatic measures, nothing may hold the machine back.
        internal static bool Racing;

        // Never one cascade or none. The build has no shaders for that.
        internal readonly struct Shade
        {
            static readonly FieldInfo Filter=typeof(UniversalRenderPipelineAsset).GetField("m_SoftShadowQuality",Hidden);
            internal readonly int Map, Lamps, Steps, Soft;
            internal readonly float Reach;
            internal Shade(int map,float reach,int steps,int lamps,int soft) => (Map,Reach,Steps,Lamps,Soft)=(map,reach,steps,lamps,soft);
            internal Shade(UniversalRenderPipelineAsset from) : this(from.mainLightShadowmapResolution,from.shadowDistance,
                from.shadowCascadeCount,from.additionalLightsShadowmapResolution,Convert.ToInt32(Filter.GetValue(from))) {}
            internal void Apply(UniversalRenderPipelineAsset to)
            {
                to.mainLightShadowmapResolution=Map;
                to.shadowDistance=Reach;
                to.shadowCascadeCount=Steps;
                to.additionalLightsShadowmapResolution=Lamps;
                Filter.SetValue(to,Enum.ToObject(Filter.FieldType,Soft));
            }
        }

        static readonly Shade Low=new(2048,60,2,1024,1), Medium=new(2048,110,3,1024,2), Ultra=new(8192,110,4,4096,3);

        public static PictureOptions Install(Expedition game)
        {
            var options=game.gameObject.AddComponent<PictureOptions>();
            options.game=game;
            return options;
        }

        void Prepare()
        {
            asset=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if(!asset) return;
            eyes=game.eyes.GetUniversalAdditionalCameraData();
            normal=new Shade(asset);
            crisp=asset.fsrSharpness;
            originalScale=asset.renderScale;
            foreach(var data in asset.rendererDataList)
                foreach(var feature in data.rendererFeatures)
                    if(feature && feature.name.Contains("Occlusion")) corners=feature;
            var volume=new GameObject("Chosen picture").AddComponent<Volume>();
            volume.transform.SetParent(transform,false);
            // Above the film, so that nothing there has to change.
            volume.isGlobal=true;
            volume.priority=100;
            if(GameObject.Find("Exposure") is {} exposure) volume.gameObject.layer=exposure.layer;
            volume.profile=film=ScriptableObject.CreateInstance<VolumeProfile>();
            film.name="Chosen picture";
            T Add<T>() where T : VolumeComponent { var part=film.Add<T>(); part.active=false; return part; }
            glow=Add<Bloom>();
            rim=Add<Vignette>();
            grain=Add<FilmGrain>();
            hues=Add<ChannelMixer>();
            light=Add<LiftGammaGain>();
            mirrors=Add<ScreenSpaceReflectionVolumeSettings>();
            rough=Add<ScreenSpaceAmbientOcclusionVolumeOverride>();
            rim.intensity.Override(0);
            grain.type.Override(FilmGrainLookup.Thin1);
            mirrors.mode.Override(ScreenSpaceReflectionVolumeSettings.ReflectionMode.Disabled);
            var samples=typeof(ScreenSpaceAmbientOcclusionVolumeOverride).GetField("m_SampleCount",Hidden).GetValue(rough);
            ((VolumeParameter)samples).overrideState=true;
            samples.GetType().GetProperty("value").SetValue(samples,ScreenSpaceAmbientOcclusionSampleCount.Low);
            Judge=new Measure(game);
        }

        void Update()
        {
            if(!game || game.Settings==null) return;
            KeyMap.Load(game.Settings);
            KeyMap.Follow(game);
            if(!Live) return;
            if(KeyMap.TakeScreenToggle()) game.GetComponent<Instruments>()?.ToggleScreen();
            if(!film) Prepare();
            if(!film) return;
            KeepWindow();
            Judge.Tick();
            // Another screen, or one that was unplugged, keeps another time.
            Refresh(Screen.currentResolution.refreshRateRatio,new(Screen.width,Screen.height));
        }

        internal bool Refresh(RefreshRate rate,Vector2Int size)
        {
            var s=game.Settings;
            bool restart=shown!=s || !rate.Equals(beat) || size!=pixels || Racing!=applied.display.racing;
            if(!restart && revision==s.Revision) return false;
            revision=s.Revision;
            var next=((s.frames,s.vsync,s.fullscreen,Racing),
                      (s.size,s.floor,s.enlarge,s.sharpness),
                      (s.shadows,s.corners,s.clouds,s.plants,s.edges,s.reflections,s.haze,s.keepGround),
                      (s.glow,s.grain,s.brightness,s.vignette,s.sight,s.blur),
                      (s.viewFoot,s.viewSeat));
            if(!restart && applied==next) return false;
            (shown,beat,pixels,applied)=(s,rate,size,next);
            Show(s);
            return true;
        }

        // The temporal filter compares with the last picture. In flight the
        // world slides past the ship and that picture belongs to other ground.
        internal static bool Calm(Expedition game) => !game.AtTitle && !game.Hovering && !game.InOrbit && !game.Route.Active &&
            !game.Exterior && !game.Lost;

        void LateUpdate()
        {
            if(!eyes || shown==null) return;
            var wanted=shown.edges==0 ? AntialiasingMode.None : shown.edges==2 && Calm(game) ?
                AntialiasingMode.TemporalAntiAliasing : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            if(eyes.antialiasing==wanted) return;
            eyes.antialiasing=wanted;
            eyes.taaSettings.contrastAdaptiveSharpening=.4f;
        }

        void Show(FlightSettings s)
        {
            (s.shadows switch { 0=>Low, 1=>Medium, 3=>Ultra, _=>normal }).Apply(asset);
            if(corners) corners.SetActive(s.corners>0);
            rough.active=s.corners==1;
            mirrors.active=!s.reflections;
            glow.active=s.glow!=100;
            glow.intensity.Override(Glow*s.glow*.01f);
            rim.active=!s.vignette;
            grain.active=s.grain>0;
            grain.intensity.Override(Grain*s.grain*.01f);
            light.active=s.brightness!=0;
            light.gamma.Override(new Vector4(1,1,1,s.brightness*.01f));
            Mix(s.sight);
            Shader.SetGlobalFloat("_CloudPace",3-s.clouds);
            FloraField.Shape=s.plants==0?.75f:s.plants==1?.85f:1;
            FloraField.Distance=s.plants==2?1:.75f;
            RenderScale.Choose(asset,s);
            Pace(s,Application.isFocused || Forced);
        }

        // Moves what one eye cannot tell apart into colours it can.
        void Mix(int sight)
        {
            hues.active=sight>0;
            bool red=sight==1;
            hues.redOutGreenIn.Override(red?0:-20);
            hues.redOutBlueIn.Override(red?0:20);
            hues.greenOutRedIn.Override(red?28:0);
            hues.greenOutGreenIn.Override(red?72:100);
            hues.blueOutRedIn.Override(red?-28:0);
            hues.blueOutGreenIn.Override(red?28:0);
        }

        // How often the screen has to refresh for each picture, or nothing when
        // the two do not divide and following it would make motion uneven.
        internal static int Beats(int frames,double refresh)
        {
            if(frames<=0) return 1;
            double beats=refresh/frames;
            int whole=(int)Math.Round(beats);
            return whole is >=1 and <=4 && Math.Abs(beats-whole)<.03 ? whole : 0;
        }

        // Unity forgets the limit while it follows the screen, so both at once.
        internal static void Pace(FlightSettings s,bool focused)
        {
            int beats=focused && s.vsync && !Racing ? Beats(s.frames,Screen.currentResolution.refreshRateRatio.value) : 0;
            QualitySettings.vSyncCount=beats;
            Application.targetFrameRate=!focused ? 15 : s.frames>0 && beats==0 && !Racing ? s.frames : -1;
        }

        const string WindowKey="Heliopause.window";
        [Serializable]
        internal struct Placement
        {
            public string display;
            public int index;
            public Vector2Int size, position;

            internal readonly RectInt Fit(string target,RectInt room)
            {
                bool restore=target==display && size.x>0 && size.y>0;
                var extent=restore?Vector2Int.Min(size,room.size):Vector2Int.RoundToInt((Vector2)room.size*.8f);
                var at=restore?position:room.position+(room.size-extent)/2;
                return new(Vector2Int.Max(room.min,Vector2Int.Min(at,room.max-extent)),extent);
            }
        }

        internal static RectInt Room(DisplayInfo desk)
        {
            var room=desk.workArea;
            if(room.width<=0 || room.height<=0) room=new(0,0,desk.width,desk.height);
            room.height=Mathf.Max(1,room.height-(Screen.dpi>150?64:32));
            return room;
        }

        static readonly System.Collections.Generic.List<DisplayInfo> screens=new();
        static Placement last;
        static DisplayInfo target;
        static RectInt wish;
        static int tries;
        static float again, sampleAt;
        static AsyncOperation moving;

        internal static void Frame(FlightSettings s,bool starting=false)
        {
            if(!FlightSettings.Desktop || Application.isBatchMode) return;
            if(s.fullscreen)
            {
                if(!starting) Remember();
                tries=0;
                var desk=Screen.mainWindowDisplayInfo;
                if(Screen.fullScreenMode!=FullScreenMode.FullScreenWindow || Screen.width!=desk.width || Screen.height!=desk.height)
                    Screen.SetResolution(desk.width,desk.height,FullScreenMode.FullScreenWindow);
                return;
            }
            if(last.size.x==0 && PlayerPrefs.GetString(WindowKey,"") is {Length:>0} saved)
            {
                try { last=JsonUtility.FromJson<Placement>(saved); }
                catch(ArgumentException) { Debug.LogWarning("Unreadable window position. Centering the window."); }
            }
            var screen=Screen.mainWindowDisplayInfo;
            if(!string.IsNullOrEmpty(last.display))
            {
                // Two displays can have the same name, and unplugging one can reorder them.
                Screen.GetDisplayLayout(screens);
                if((uint)last.index<(uint)screens.Count && screens[last.index].name==last.display)
                    screen=screens[last.index];
                else foreach(var other in screens)
                    if(other.name==last.display) { screen=other; break; }
            }
            Window(screen,last.Fit(screen.name,Room(screen)));
        }

        internal static void Window(Vector2Int size)
        {
            var desk=Screen.mainWindowDisplayInfo;
            var placement=new Placement { display=desk.name,size=size,position=Screen.mainWindowPosition };
            Window(desk,placement.Fit(desk.name,Room(desk)));
        }

        static void Window(DisplayInfo desk,RectInt bounds)
        {
            (target,wish,tries,again)=(desk,bounds,4,Time.unscaledTime+1);
            Screen.SetResolution(wish.width,wish.height,FullScreenMode.Windowed);
        }

        // macOS can leave full screen several frames before accepting a resize.
        // Move only once windowed, since Unity snaps a full screen move to (0,0).
        void KeepWindow()
        {
            if(!FlightSettings.Desktop || Application.isBatchMode || moving is {isDone:false}) return;
            if(tries>0)
            {
                var now=new Vector2Int(Screen.width,Screen.height);
                if(!Screen.fullScreen && now==wish.size)
                {
                    tries=0;
                    moving=Screen.MoveMainWindowTo(target,wish.position);
                    return;
                }
                if(Time.unscaledTime<again) return;
                tries--;
                again=Time.unscaledTime+1.5f;
                Debug.Log($"Window asks again for {wish.size}, now {now}, full screen {Screen.fullScreen}");
                if(Screen.fullScreen) Screen.fullScreen=false;
                else Screen.SetResolution(wish.width,wish.height,FullScreenMode.Windowed);
                return;
            }
            if(game.Settings.fullscreen || Time.unscaledTime<sampleAt) return;
            sampleAt=Time.unscaledTime+.25f;
            Remember();
        }

        static void Remember()
        {
            if(Screen.fullScreen || FlightSettings.TestWindow || tries>0 || moving is {isDone:false}) return;
            var now=new Vector2Int(Screen.width,Screen.height);
            if(now.x<=0 || now.y<=0) return;
            var at=Screen.mainWindowPosition;
            var desk=Screen.mainWindowDisplayInfo;
            Screen.GetDisplayLayout(screens);
            int index=screens.IndexOf(desk);
            if(last.size==now && last.position==at && last.display==desk.name && last.index==index) return;
            last=new Placement { size=now,position=at,display=desk.name,index=index };
            try { PlayerPrefs.SetString(WindowKey,JsonUtility.ToJson(last)); }
            catch(PlayerPrefsException error) { Debug.LogWarning($"Cannot save window position. {error.Message}"); }
        }

        void OnApplicationQuit()
        {
            if(FlightSettings.Desktop && !Application.isBatchMode) Remember();
        }

        void OnApplicationFocus(bool focused)
        {
            if(!focused) KeyMap.Forget();
        }

        // The pipeline and its features are files of the project. Leave them as
        // they were, or the editor saves the choice of whoever played last.
        void OnDestroy()
        {
            if(!film) return;
            normal.Apply(asset);
            asset.fsrSharpness=crisp;
            asset.renderScale=originalScale;
            if(corners) corners.SetActive(true);
            foreach(var part in film.components) CoreUtils.Destroy(part);
            CoreUtils.Destroy(film);
            Shader.SetGlobalFloat("_CloudPace",1);
            FloraField.Shape=FloraField.Distance=1;
        }
    }
}
