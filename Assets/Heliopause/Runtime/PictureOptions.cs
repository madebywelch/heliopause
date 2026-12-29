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
        Shade normal;
        float crisp;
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
            if(!film) Prepare();
            if(!film) return;
            KeepWindow();
            Judge.Tick();
            // Another screen, or one that was unplugged, keeps another time.
            var rate=Screen.currentResolution.refreshRateRatio;
            if(shown==game.Settings && revision==shown.Revision && rate.Equals(beat)) return;
            beat=rate;
            shown=game.Settings;
            revision=shown.Revision;
            Show(shown);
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

        internal static void Frame(FlightSettings s)
        {
            if(Application.isBatchMode || Application.isEditor) return;
            if(!s.fullscreen) { Window(last.x>0?last:new(1280,800)); return; }
            tries=0;
            var desk=Screen.currentResolution;
            Screen.SetResolution(desk.width,desk.height,FullScreenMode.FullScreenWindow);
        }

        // The window as it was before it filled the screen, and the one asked for.
        static Vector2Int last, wish;
        static int tries;
        static float again;

        internal static void Window(Vector2Int size)
        {
            (wish,tries,again)=(size,4,Time.unscaledTime+1);
            Screen.SetResolution(size.x,size.y,FullScreenMode.Windowed);
        }

        // macOS leaves the full screen in its own time and then opens the
        // window as large as the screen was. Ask again once it is there.
        static void KeepWindow()
        {
            if(Application.isEditor || Application.isBatchMode) return;
            var now=new Vector2Int(Screen.width,Screen.height);
            bool full=Screen.fullScreen;
            if(!full && (tries==0 || now==wish)) { tries=0; last=now; return; }
            if(tries==0 || Time.unscaledTime<again) return;
            tries--;
            again=Time.unscaledTime+1.5f;
            Debug.Log($"Window asks again for {wish.x} x {wish.y}, now {now.x} x {now.y}, full screen {full}");
            if(full) Screen.fullScreen=false;
            else Screen.SetResolution(wish.x,wish.y,FullScreenMode.Windowed);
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
            if(corners) corners.SetActive(true);
            foreach(var part in film.components) CoreUtils.Destroy(part);
            CoreUtils.Destroy(film);
            Shader.SetGlobalFloat("_CloudPace",1);
            FloraField.Shape=FloraField.Distance=1;
        }
    }
}
