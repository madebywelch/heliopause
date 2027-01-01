using System;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // The player keeps one callback across Continue's scene reload. Each
    // command gets a fresh process, just like the editor's -executeMethod.
    public sealed class JourneyRunner : MonoBehaviour
    {
        internal static bool Active => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HELIOPAUSE_JOURNEY_CHECK"));

#if UNITY_EDITOR
        static UnityEditor.EditorApplication.CallbackFunction callback;
        internal static UnityEditor.EditorApplication.CallbackFunction Tick
        {
            set
            {
                UnityEditor.EditorApplication.update-=callback;
                callback=value;
                UnityEditor.EditorApplication.update+=callback;
            }
        }

        internal static void Exit(int code)
        {
            Tick=null;
            UnityEditor.EditorApplication.Exit(code);
        }
#else
        internal static Action Tick;

        internal static void Exit(int code)
        {
            Tick=null;
            Application.Quit(code);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            string method=Environment.GetEnvironmentVariable("HELIOPAUSE_JOURNEY_CHECK");
            if(string.IsNullOrEmpty(method)) return;
            try
            {
                if(!Application.isBatchMode || !Path.IsPathRooted(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT")))
                    throw new InvalidOperationException("Use Journey/run.py with an isolated save directory.");
                switch(method)
                {
                    case "JourneyChecks.CheckFiles": JourneyChecks.CheckFiles(); Exit(0); return;
                    case "JourneyPlayChecks.WriteFlight": JourneyPlayChecks.WriteFlight(); break;
                    case "JourneyPlayChecks.ReadFlight": JourneyPlayChecks.ReadFlight(); break;
                    case "OldSaveChecks.Resume": OldSaveChecks.Resume(); break;
                    case "JourneyPlayChecks.DoorHabits": JourneyPlayChecks.DoorHabits(); break;
                    case "JourneyPlayChecks.SwapShips": JourneyPlayChecks.SwapShips(); break;
                    case "JourneyPlayChecks.Hands": JourneyPlayChecks.Hands(); break;
                    case "JourneyPlayChecks.ToppledHands": JourneyPlayChecks.ToppledHands(); break;
                    default: throw new InvalidOperationException("Unknown journey check "+method);
                }
                var runner=new GameObject("Journey checks");
                DontDestroyOnLoad(runner);
                runner.AddComponent<JourneyRunner>();
            }
            catch(Exception error)
            {
                Debug.Log("FAIL "+error);
                Exit(1);
            }
        }

        void Update() => Tick?.Invoke();
#endif
    }
}
