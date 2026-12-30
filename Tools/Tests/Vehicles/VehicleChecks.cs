#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Installed in a disposable Editor project by freight-tests.sh, beside the
    // game code because it needs its internals.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class VehicleChecks
    {
        const string Running="Heliopause.VehicleTests";
        static Expedition game;
        static Keyboard keys;

        public static void Start()
        {
            if(!Application.isBatchMode || !Application.productName.StartsWith("HeliopauseFreightQA"))
                throw new InvalidOperationException("Use the isolated freight-tests.sh runner.");
            SessionState.SetBool(Running,true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            ShaderUtil.allowAsyncCompilation=false;
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
                QualitySettings.realtimeReflectionProbes=false;
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            Application.logMessageReceived+=(message,stack,type)=>
            {
                if(!SessionState.GetBool(Running,false) ||
                   type is not (LogType.Error or LogType.Exception or LogType.Assert)) return;
                SessionState.SetBool(Running,false);
                Debug.Log($"FAIL {message}\n{stack}");
                EditorApplication.Exit(1);
            };
            EditorApplication.playModeStateChanged+=state=>
            {
                if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running,false)) return;
                game=Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(Run());
            };
        }

        static void Require(bool condition,string check)
        {
            if(!condition) throw new InvalidOperationException(check);
            Debug.Log("PASS "+check);
        }

        // Look imports our helpers too. Only the drive runner owns this berth.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void PrepareDrive()
        {
            if(SessionState.GetBool(Running,false)) LandingSite.DriveStart();
        }

        internal static bool FirstDrive => Environment.GetEnvironmentVariable("HELIOPAUSE_FIRST_DRIVE")=="1";

        static IEnumerator Run()
        {
            // The game reads these keys in its own frames too, with no window in front.
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            Application.runInBackground=true;
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            keys=InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            InputSystem.AddDevice<Mouse>().MakeCurrent();
            InputSystem.Update();
            Time.captureDeltaTime=1f/30;
            for(int i=0;i<20;i++) yield return null;
            for(int i=0;i<40;i++) yield return null;
            Require(game.Hull==ShipType.Dray && game.Trike!=null,"a Dray carries its trike");
            if(FirstDrive) FirstLanding();
            else yield return RecordedLanding();
            SessionState.SetBool(Running,false);
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }

        static IEnumerator RecordedLanding()
        {
            Require(LandingSite.Current.East==LandingSite.DriveEast && LandingSite.Current.North==LandingSite.DriveNorth,
                $"the recorded trike clearing is available, landed at {LandingSite.Current.East}, {LandingSite.Current.North}");
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_SOLAR")=="1")
            {
                yield return SolarTravel();
                yield break;
            }
            // The replay wants the ship exactly as it lands, so it goes first.
            Require(Outside(game,game.Drover),"the Drover makes way for the recorded drive");
            // Without its weight the ship stands a hair higher on its legs.
            for(int i=0;i<150;i++) yield return null;
            yield return Recorded();
            Slant();
            game.Trike.Return();
            game.Trike.RestoreCharge(Vehicle.BatteryKWh);
            game.Drover.Return();
            yield return Stowage();
            yield return RoverDrives();
        }
    }
}
#endif
