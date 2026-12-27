#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Survive scene changes so a preview reload is observed as a failure.
    public sealed class TitleChecks : MonoBehaviour
    {
        const BindingFlags Instance=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        const string Key="Heliopause.CheckTitle", Done="Heliopause.TitleDone";
        static string Output => Environment.GetEnvironmentVariable("HELIOPAUSE_TITLE_OUTPUT");
        Expedition game;
        EditorWindow view;
        int repaints;

        public static void StartTests()
        {
            if(!Application.isBatchMode || string.IsNullOrEmpty(Output) ||
                Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT")!=Path.Combine(Output,"profile") ||
                Directory.Exists(Path.Combine(Output,"profile")))
                throw new InvalidOperationException("Use a fresh, isolated title test directory.");
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Application.runInBackground=true;
            SessionState.SetBool(Key,true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            EditorApplication.playModeStateChanged+=state=>{
                if(state==PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Done,false)) EditorApplication.Exit(0);
                if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false)) return;
                SessionState.EraseBool(Key);
                var check=new GameObject("Title checks").AddComponent<TitleChecks>();
                DontDestroyOnLoad(check);
                Application.logMessageReceived+=(message,stack,type)=>{
                    // Batch indexing can start before the editor's search database exists.
                    if(message.StartsWith("ArgumentOutOfRangeException",StringComparison.Ordinal) &&
                        stack.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup") && !stack.Contains("Heliopause.")) return;
                    if(type==LogType.Exception || type==LogType.Assert || type==LogType.Error)
                    {
                        File.AppendAllText(Path.Combine(Output,"failure.txt"),message+"\n"+stack+"\n");
                        EditorApplication.Exit(1);
                    }
                };
                check.StartCoroutine(check.Run());
            };
        }

        void OnGUI()
        {
            if(Event.current.type==EventType.Repaint) repaints++;
        }

        // Read the rendered Game view, including the title GUI and camera effects.
        void SetView()
        {
            view=EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"),false,null,false);
            view.ShowTab();
            var sizes=Type.GetType("UnityEditor.GameViewSizes,UnityEditor");
            var instance=typeof(ScriptableSingleton<>).MakeGenericType(sizes)
                .GetProperty("instance",Instance|BindingFlags.Static|BindingFlags.FlattenHierarchy).GetValue(null);
            var group=sizes.GetProperty("currentGroup",Instance).GetValue(instance);
            var labels=(string[])group.GetType().GetMethod("GetDisplayTexts",Instance).Invoke(group,null);
            int index=Array.FindIndex(labels,s=>s.Contains("1920x1080"));
            if(index<0) throw new InvalidOperationException("Missing Full HD Game view.");
            view.GetType().GetProperty("selectedSizeIndex",Instance).SetValue(view,index);
        }

        IEnumerator Shot(string label)
        {
            for(int start=repaints;repaints-start<24;)
            {
                view.Repaint();
                yield return null;
            }
            Capture(label);
        }

        void Capture(string label)
        {
            var type=Type.GetType("UnityEditor.PlayModeView,UnityEditor");
            var target=(RenderTexture)type.GetField("m_TargetTexture",Instance).GetValue(view);
            if(!target || target.width!=1920 || target.height!=1080)
                throw new InvalidOperationException("Unexpected Game view resolution.");
            var copy=RenderTexture.GetTemporary(1920,1080,0,RenderTextureFormat.ARGB32);
            var prior=RenderTexture.active;
            var pixels=new Texture2D(1920,1080,TextureFormat.RGB24,false);
            try
            {
                if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(target,copy,new Vector2(1,-1),Vector2.up);
                else Graphics.Blit(target,copy);
                RenderTexture.active=copy;
                pixels.ReadPixels(new Rect(0,0,1920,1080),0,0);
                File.WriteAllBytes(Path.Combine(Output,label+".png"),pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=prior;
                RenderTexture.ReleaseTemporary(copy);
                Destroy(pixels);
            }
        }

        IEnumerator EnterWorld()
        {
            var shader=Resources.Load<Shader>("WorldEntry");
            Require(shader && shader.isSupported && !ShaderUtil.ShaderHasError(shader),"survey shader available");
            var site=LandingSite.Current;
            bool storm=game.StormDeparture;
            float last=0;
            int stages=0;
            double deadline=Time.realtimeSinceStartupAsDouble+45;
            game.RequestWorldEntry();
            Require(game.EnteringWorld && game.AtTitle && game.Paused,"survey begins before saving");
            while(Time.realtimeSinceStartupAsDouble<deadline)
            {
                view.Repaint();
                yield return null;
                if(!game) game=Object.FindAnyObjectByType<Expedition>();
                if(!game || game.Crew==null) continue;
                if(!game.AtTitle) break;
                if(!game.EnteringWorld || !game.Paused || Journey.HasFlight ||
                    game.EntryProgress<last || !(game.EntryProgress<=1))
                    throw new InvalidOperationException("Entry regressed or began gameplay before the reveal");
                last=game.EntryProgress;
                if(stages<3 && last>=.20f+.35f*stages)
                    Capture("Resolve"+(++stages));
            }
            Require(game && !game.EnteringWorld && !game.AtTitle && !game.Paused && stages==3,
                "seeded landscape resolves from the ship outwards before cabin handoff");
            Require(game.StormDeparture==storm && LandingSite.Current.East==site.East &&
                LandingSite.Current.North==site.North && OceanWorld.TryFloor(site.East,site.North,out _),
                "landing, forecast and terrain support survived the rig change");
        }

        static void Require(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
            Debug.Log("PASS "+message);
        }

        IEnumerator Switch(ShipType ship,int index)
        {
            var before=game;
            var terrain=game.weather.landscape;
            var site=LandingSite.Current;
            bool storm=game.StormDeparture;
            var eye=game.eyes.transform;
            var position=eye.position;
            var rotation=eye.rotation;
            int frame=Time.frameCount;
            int paints=repaints;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            game.ChooseShip(ship);
            double cpu=watch.Elapsed.TotalMilliseconds;
            bool immediate=game.PreviewShip==ship;
            do
            {
                view.Repaint();
                yield return null;
            }
            while(repaints==paints);
            double elapsed=watch.Elapsed.TotalMilliseconds;
            Debug.Log($"TITLE switch {index} ship={ship} cpuMs={cpu:F3} paintedMs={elapsed:F2} frames={Time.frameCount-frame} sameScene={game==before}");
            Require(immediate && game==before && game.AtTitle && game.PreviewShip==ship,
                "selection changed in place before next frame");
            Require(eye.position==position && eye.rotation==rotation,"camera stayed fixed");
            Require(terrain==game.weather.landscape && LandingSite.Current.East==site.East &&
                LandingSite.Current.North==site.North && game.StormDeparture==storm,"site and weather stayed live");
        }

        void CheckRig(ShipType expected)
        {
            var models=game.weather.GetComponentsInChildren<KestrelModel>(true);
            Require(!game.AtTitle && models.Length==1 && models[0]==game.Model &&
                game.Hull==expected && game.Manifest.Capacity==expected.Bays,
                "only the chosen flight rig remains");
        }

        IEnumerator Run()
        {
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            InputSystem.AddDevice<Keyboard>().MakeCurrent();
            InputSystem.AddDevice<Mouse>().MakeCurrent();
            InputSystem.Update();
            QualitySettings.vSyncCount=0;
            Time.captureDeltaTime=1f/30;
            ShaderUtil.allowAsyncCompilation=false;
            SetView();
            yield return null;
            yield return null;
            game=Object.FindAnyObjectByType<Expedition>();
            var original=game.Hull;
            var other=original==ShipType.Kestrel?ShipType.Sounder:ShipType.Kestrel;
            int contacts=game.weather.GetComponentsInChildren<Collider>(true).Length;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            game.OpenTitle();
            Debug.Log($"TITLE open cpuMs={watch.Elapsed.TotalMilliseconds:F2}");
            Require(!Journey.HasFlight && game.AtTitle,"empty starting profile");
            yield return Shot("Original");
            yield return Switch(other,1);
            var preview=game.weather.GetComponentsInChildren<KestrelModel>(true);
            Require(preview.Length==2 && game.weather.GetComponentsInChildren<Collider>(true).Length==contacts,
                "preview added no collision geometry");
            var layer=preview[0]==game.Model?preview[1]:preview[0];
            Require(layer.gameObject.activeSelf && layer.GetComponentInChildren<Collider>(true)==null &&
                layer.GetComponentInChildren<HullDamage>(true)==null && layer.Type==other &&
                game.Hull==original && Fleet.Active==original,"only the displayed skin changed");
            if(game.Rack.Interior)
                foreach(var part in game.Rack.Interior.GetComponentsInChildren<Renderer>(true))
                    if(!part.forceRenderingOff) throw new InvalidOperationException("Original hold protrudes through preview");
            if(game.Bay.CargoDoor!=null)
                foreach(var panel in game.Bay.CargoDoor.Root.GetComponentsInChildren<Renderer>(true))
                    Require(panel.forceRenderingOff,"cargo bulkhead hidden on Kestrel preview");
            yield return Shot("Alternate");
            yield return Switch(original,2);
            Require(!layer.gameObject.activeSelf,"original ship hides preview");
            if(game.Bay.CargoDoor!=null)
                foreach(var panel in game.Bay.CargoDoor.Root.GetComponentsInChildren<Renderer>(true))
                    Require(!panel.forceRenderingOff,"cargo bulkhead restored on Sounder preview");
            game.SelectDeparture(true);
            yield return Shot("OriginalStorm");
            yield return Switch(other,3);
            yield return Shot("Storm");
            yield return Switch(original,4);
            game.SelectDeparture(false);
            yield return Shot("OriginalAgain");
            yield return Switch(other,5);
            Require(layer.gameObject.activeSelf,"preview reused across switches");
            yield return EnterWorld();
            yield return null;
            yield return null;
            game=Object.FindAnyObjectByType<Expedition>();
            CheckRig(other);
            Require(Journey.Available && Journey.SavedShip==other,"new flight saved the selected ship");

            game.OpenTitle();
            game.ChooseShip(original);
            game.OpenCrew();
            yield return null;
            yield return null;
            game=Object.FindAnyObjectByType<Expedition>();
            Require(game.AtTitle && game.Crew.MenuOpen && game.Hull==original,
                "LAN opens on selected rig");
            game.Crew.CloseMenu();
            game.ContinueJourney();
            yield return null;
            yield return null;
            game=Object.FindAnyObjectByType<Expedition>();
            CheckRig(other);
            Require(game.JourneyError==null && Journey.SavedShip==other,"continue used saved ship");
            // The crew menu reloaded the scene, so this file was written on the way out.
            Require(new JourneyStore(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT")).Latest?.Ship==other.Id,
                "a flight saved while its scene unloads keeps the ship number");
            // Quitting has to write this file again. The runner looks for it.
            File.Delete(Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT"),"Journey.sav"));
            Debug.Log("PASS title checks completed");
            // Only leaving play mode quits the game the way a player does.
            SessionState.SetBool(Done,true);
            EditorApplication.ExitPlaymode();
        }
    }
}
#endif
