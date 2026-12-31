using System;
using UnityEngine;

namespace Heliopause
{
    [Serializable]
    public sealed partial class FlightSettings
    {
        const string Key="Heliopause.preferences";
        public float useHold=.25f;
        public float look=.26f, steering=1, volume=.86f, engine=.8f;
        public float music=.65f;
        // What the view does by itself on foot: sway, landings and the load in the hands.
        internal float Motion => .005f*bob;
        public bool steer=true, inverted;
        // The controller has its own speeds and its own sense of up.
        public float padLook=1, padSteer=1;
        public bool padInvertLook, padInvertSteer;

        // Each slot names a whole button in Hands.Rows. Only its physical position moves.
        internal static readonly Btn[] FootButtons={ Btn.Cross, Btn.Circle, Btn.Square, Btn.Triangle,
            Btn.L1, Btn.R1, Btn.L2, Btn.R2, Btn.Up, Btn.Left, Btn.Right };
        [SerializeField] Btn[] footButtons=(Btn[])FootButtons.Clone();

        // Only single presses that also work from More can trade places with radar.
        internal static readonly Btn[] RadarButtons={ Btn.List, Btn.Up, Btn.Cross, Btn.L3 };
        [SerializeField] internal Btn radarButton=Btn.List;
        // The ship supplies the action and its list entry together.
        internal static readonly Hands.Row RadarRow=Array.Find(Hands.Rows,
            r=>r.On==Ctx.Flight && r.Btn==Btn.List && r.Act.ToString()=="Radar");

        internal Btn Physical(Ctx on,Hands.Row row)
        {
            if(on==Ctx.Flight && RadarRow.Btn==Btn.List)
            {
                if(row.Act==RadarRow.Act) return radarButton;
                if(row.Btn==radarButton) return Btn.List;
            }
            return Physical(on,row.Btn);
        }

        internal Btn Physical(Ctx on,Btn button)
        {
            int slot=on==Ctx.Foot?Array.IndexOf(FootButtons,button):-1;
            return slot<0?button:footButtons[slot];
        }

        internal Btn Logical(Ctx on,Btn button)
        {
            int slot=on==Ctx.Foot?Array.IndexOf(footButtons,button):-1;
            return slot<0?button:FootButtons[slot];
        }

        internal void SwapButtons(Btn a,Btn b)
        {
            int i=Array.IndexOf(footButtons,a), j=Array.IndexOf(footButtons,b);
            if(i<0 || j<0 || i==j) return;
            (footButtons[i],footButtons[j])=(footButtons[j],footButtons[i]);
            Revision++;
        }

        internal void ResetButtons()
        {
            footButtons=(Btn[])FootButtons.Clone();
            Revision++;
        }

        // Where the keys, the window and the words for the machine differ from a Mac.
        internal static readonly bool Windows=Application.platform is RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsEditor;
        internal static string Machine => Windows?"PC":"Mac";
        // A player with a window of its own, on either system.
        internal static bool Desktop => Application.platform is RuntimePlatform.OSXPlayer or RuntimePlatform.WindowsPlayer;

        internal static bool TestWindow { get; private set; }
        internal static bool Muted => Application.isBatchMode || TestWindow;

        internal static bool WindowFlags(string[] args)
        {
            // Launcher 2 supplied exactly these arguments even for ordinary play.
            if(!Windows && args.Length==7 && string.Join(" ",args,1,6)=="-screen-fullscreen 0 -screen-width 1280 -screen-height 800") return false;
            return Array.Exists(args,a=>a is "-screen-width" or "-screen-height" or "-screen-fullscreen");
        }

        // Launcher 2 asks Unity for a small window. Correct that before the splash.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void PrepareScreen()
        {
            if(!Desktop || Application.isBatchMode) return;
            TestWindow=WindowFlags(Environment.GetCommandLineArgs());
            if(!TestWindow) PictureOptions.Frame(Read(),starting:true);
        }

        // Batch runs exercise real sources and mixers. Mute only the final
        // output, including play-on-awake sources before the first scene.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void PreparePlayer()
        {
            if(Muted) AudioListener.volume=0;
            if(Application.isBatchMode) return;
            if(!Desktop) return;
            var chosen=Read();
            PictureOptions.Pace(chosen,true);
            // Changing the speakers stops every sound, so only before the first.
            if(!chosen.mono) return;
            var ears=AudioSettings.GetConfiguration();
            ears.speakerMode=AudioSpeakerMode.Mono;
            AudioSettings.Reset(ears);
        }

        public void ApplyVolume() => AudioListener.volume=Muted?0:volume;

#if UNITY_EDITOR
        public const string FlightChecksSession="Heliopause.FlightTests";
#endif

        public static FlightSettings Read()
        {
#if UNITY_EDITOR
            // Expedition installs input, graphics and audio before the replay's first frame.
            if(Application.isBatchMode && UnityEditor.SessionState.GetBool(FlightChecksSession,false))
                return Fresh();
#endif
            var options=PlayerPrefs.GetString(Key,"") is { Length:>0 } saved ? Parse(saved) : Fresh();
            if(TestWindow) options.fullscreen=false;
            return options;
        }

        // High is what an M5 Max draws with ease. Nobody knows which card is in a
        // PC, so a new pilot there starts with Automatic, which measures it.
        internal static FlightSettings Fresh()
        {
            var options=Parse("");
            if(Windows) options.Choose(Automatic);
            // The software limiter can wait a second refresh on Metal. Pace
            // new Mac installs against the display when the rate divides it.
            else if(Application.platform==RuntimePlatform.OSXPlayer) options.vsync=true;
            return options;
        }

        public static FlightSettings Parse(string saved)
        {
            var options=new FlightSettings();
            if(!string.IsNullOrEmpty(saved))
            {
                try
                {
                    options.version=1;
                    JsonUtility.FromJsonOverwrite(saved,options);
                    if(options.version<2) options.Carry(JsonUtility.FromJson<Older>(saved));
                }
                catch(ArgumentException) { Debug.LogWarning("Unreadable flight preferences. Using defaults."); return new(); }
            }
            options.useHold=Bounded(options.useHold,.25f,.15f,.75f);
            options.look=Bounded(options.look,.26f,.05f,.65f);
            options.steering=Bounded(options.steering,1,.35f,1.8f);
            options.padLook=Bounded(options.padLook,1,.3f,2);
            options.padSteer=Bounded(options.padSteer,1,.3f,2);
            options.volume=Bounded(options.volume,.86f);
            options.engine=Bounded(options.engine,.8f);
            options.music=Bounded(options.music,.65f);
            if(options.footButtons?.Length!=FootButtons.Length ||
                Array.Exists(FootButtons,b=>Array.IndexOf(options.footButtons,b)<0)) options.ResetButtons();
            if(Array.IndexOf(RadarButtons,options.radarButton)<0) options.radarButton=Btn.List;
            options.Mend();
            return options;
        }

        static float Bounded(float value,float fallback,float min=0,float max=1) =>
            float.IsFinite(value)?Mathf.Clamp(value,min,max):fallback;

        public void Save()
        {
            try
            {
                PlayerPrefs.SetString(Key,Write());
                PlayerPrefs.Save();
            }
            catch(PlayerPrefsException error)
            {
                Debug.LogWarning($"Cannot save flight settings. {error.Message}");
            }
        }
    }
}
