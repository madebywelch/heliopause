using System;
using UnityEngine;

namespace Heliopause
{
    [Serializable]
    public sealed class FlightSettings
    {
        const string Key="Heliopause.preferences";
        public float look=.26f, steering=1, volume=.86f, engine=.8f, ambience=.85f, cues=.85f;
        public float music=.65f;
        public bool steer=true, inverted;
        // The controller has its own speeds and its own sense of up. Nothing vibrates yet.
        public float padLook=1, padSteer=1;
        public bool padInvertLook, padInvertSteer, vibration=true;

        // Batch runs exercise real sources and mixers. Mute only the final
        // output, including play-on-awake sources before the first scene.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void PreparePlayer()
        {
            if(Application.isBatchMode) { AudioListener.volume=0; return; }
            if(Application.platform!=RuntimePlatform.OSXPlayer) return;
            Application.targetFrameRate=60;
            // Direct launches and macOS session restore can bypass the
            // launcher's window flags and reuse a saved fullscreen preference.
            if(Screen.fullScreen) Windowed();
        }

        internal static void Windowed()
        {
            if(Application.isBatchMode || Application.isEditor) return;
            Screen.SetResolution(1280,800,FullScreenMode.Windowed);
        }

        public void ApplyVolume() => AudioListener.volume=Application.isBatchMode?0:volume;

        public static FlightSettings Read() => Parse(PlayerPrefs.GetString(Key,""));

        public static FlightSettings Parse(string saved)
        {
            var options=new FlightSettings();
            if(!string.IsNullOrEmpty(saved))
            {
                try { JsonUtility.FromJsonOverwrite(saved,options); }
                catch(ArgumentException) { Debug.LogWarning("Unreadable flight preferences. Using defaults."); return new(); }
            }
            float Bounded(float value,float fallback,float min=0,float max=1) =>
                float.IsFinite(value)?Mathf.Clamp(value,min,max):fallback;
            options.look=Bounded(options.look,.26f,.05f,.65f);
            options.steering=Bounded(options.steering,1,.35f,1.8f);
            options.padLook=Bounded(options.padLook,1,.3f,2);
            options.padSteer=Bounded(options.padSteer,1,.3f,2);
            options.volume=Bounded(options.volume,.86f);
            options.engine=Bounded(options.engine,.8f);
            options.music=Bounded(options.music,.65f);
            options.ambience=Bounded(options.ambience,.85f);
            options.cues=Bounded(options.cues,.85f);
            return options;
        }

        public void Save()
        {
            try
            {
                PlayerPrefs.SetString(Key,JsonUtility.ToJson(this));
                PlayerPrefs.Save();
            }
            catch(PlayerPrefsException error)
            {
                Debug.LogWarning($"Cannot save flight settings. {error.Message}");
            }
        }
    }
}
