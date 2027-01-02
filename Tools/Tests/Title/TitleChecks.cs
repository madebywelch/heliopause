using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public sealed partial class Hands
    {
        // Walk the same focus graph as Steps without pressing Quit or starting a flight.
        internal IEnumerable<string> TitleButtons()
        {
            int first=spots.FindIndex(s=>s.First);
            if(first<0) throw new InvalidOperationException("No initial title focus");
            var reached=new HashSet<int> { first };
            var pending=new Queue<int>();
            pending.Enqueue(first);
            var directions=new[]{Vector2Int.up,Vector2Int.down,Vector2Int.left,Vector2Int.right};
            while(pending.Count>0)
            {
                int at=pending.Dequeue();
                foreach(var direction in directions)
                {
                    int next=Beyond(spots[at].Box,direction,at);
                    if(reached.Add(next)) pending.Enqueue(next);
                }
            }
            var screen=new Rect(0,0,Screen.width,Screen.height);
            for(int i=0;i<spots.Count;i++)
            {
                var spot=spots[i];
                if(!screen.Contains(spot.Box.center) || Under(spot.Box.center)!=i)
                    throw new InvalidOperationException($"Cannot point at {spot.Name} at {spot.Box}");
                if(!reached.Contains(i))
                    throw new InvalidOperationException("Cannot navigate to "+spot.Name);
                yield return spot.Name ?? throw new InvalidOperationException("Unnamed title button at "+spot.Box);
            }
        }
    }

    // Follow the same pilot through replacement, cancellation and saved-flight scene changes.
    public sealed class TitleChecks : MonoBehaviour
    {
        const BindingFlags Instance=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        static string Output => Environment.GetEnvironmentVariable("HELIOPAUSE_TITLE_OUTPUT");
        Expedition game;
        int repaints;

        static void CheckProfile()
        {
            if(string.IsNullOrEmpty(Output) ||
                Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT")!=Path.Combine(Output,"profile") ||
                Directory.Exists(Path.Combine(Output,"profile")))
                throw new InvalidOperationException("Use a fresh, isolated title test directory.");
        }

#if UNITY_EDITOR
        const string Key="Heliopause.CheckTitle", Done="Heliopause.TitleDone";
        EditorWindow view;

        public static void Build()
        {
            var shader=Resources.Load<Shader>("Title");
            if(!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Title shader failed");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{"Assets/Scenes/Heliopause.unity"},
                locationPathName=Environment.GetEnvironmentVariable("HELIOPAUSE_TITLE_APP"),
                target=BuildTarget.StandaloneOSX
            });
            if(report.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new InvalidOperationException("Title test build failed");
            Debug.Log("PASS completed");
        }

        public static void StartTests()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Run in batch mode.");
            CheckProfile();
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
                Begin();
            };
        }
#else
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            CheckProfile();
            PlayerPrefs.DeleteKey("Heliopause.preferences");
            Application.runInBackground=true;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            Hands.Awake=()=>true;
            Begin();
        }
#endif

        static void Begin()
        {
            var check=new GameObject("Title checks").AddComponent<TitleChecks>();
            DontDestroyOnLoad(check);
            bool exiting=false;
            Application.logMessageReceived+=(message,stack,type)=>{
                if(type is LogType.Exception or LogType.Assert or LogType.Error)
                {
                    File.AppendAllText(Path.Combine(Output,"failure.txt"),message+"\n"+stack+"\n");
                    if(exiting) return;
                    exiting=true;
#if UNITY_EDITOR
                    EditorApplication.Exit(1);
#else
                    Application.Quit(1);
#endif
                }
            };
            check.StartCoroutine(check.Run());
        }

        void OnGUI()
        {
            if(Event.current.type==EventType.Repaint) repaints++;
        }

        void Repaint()
        {
#if UNITY_EDITOR
            view.Repaint();
#endif
        }

#if UNITY_EDITOR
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
#endif

        IEnumerator Shot(string label)
        {
            for(int start=repaints;repaints-start<24;)
            {
                Repaint();
                yield return null;
            }
            Capture(label);
        }

        void Capture(string label)
        {
            Debug.Log($"LOOK {label} ship {game.Hull.Name} size {Screen.width}x{Screen.height} picture {game.Settings.preset} loading {TitleView.Current?.Loading} site {LandingSite.Current.East},{LandingSite.Current.North}");
#if UNITY_EDITOR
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
#else
            StartCoroutine(ReadFrame(label));
        }

        IEnumerator ReadFrame(string label)
        {
            yield return new WaitForEndOfFrame();
            var pixels=ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                if(pixels.width!=1920 || pixels.height!=1080)
                    throw new InvalidOperationException($"Unexpected player resolution {pixels.width}x{pixels.height}");
                File.WriteAllBytes(Path.Combine(Output,label+".png"),pixels.EncodeToPNG());
            }
            finally { Destroy(pixels); }
#endif
        }

        // What the loading view promised, measured on the live game and not on its
        // own bars.
        void CheckReady(string when)
        {
            var ground=game.weather.Ground;
            var sky=game.weather.Sky;
            var voices=game.weather.Voices;
            var plants=game.weather.GetComponent<FloraField>();
            Require(ground.ready==49 && ground.all==49,$"{when}: every tile of ground around the ship stands");
            Require(!plants.Growing && plants.Raised.ready==plants.Raised.all && plants.Raised.all>50,
                $"{when}: all {plants.Raised.all} plant patches and meshes are there");
            Require(game.Fauna.Rigged,$"{when}: every animal has its meshes");
            Require(Pipelines.Ready,$"{when}: the shaders for the first minute are built");
            Require(sky.ready==sky.all,$"{when}: clouds and reflections have settled");
            Require(voices.ready==voices.all && game.sounds.Prepared,$"{when}: the sounds are loaded");
            Require(game.eyes.GetComponent<CameraResponse>()?.Settled!=false,$"{when}: the exposure has settled");
            Require(Texture.streamingTexturePendingLoadCount==0,$"{when}: no texture level is still to come");
        }

        // Follow one way in to the end. Nothing may lift before the work is done.
        IEnumerator Arrive(bool saved)
        {
            var way=game.Way;
            Require(way!=null && game.Boarding && TitleView.Current.Loading,"the loading view takes over");
            var picture=TitleView.Current;
            var last=new float[way.Parts.Length];
            var moves=new int[way.Parts.Length];
            int stages=0;
            bool complete=false;
            double deadline=Time.realtimeSinceStartupAsDouble+240;
            while(Time.realtimeSinceStartupAsDouble<deadline)
            {
                Repaint();
                yield return null;
                if(!game) game=Object.FindAnyObjectByType<Expedition>();
                if(!game || game.Crew==null) continue;
                if(way.Fault!=null) throw new InvalidOperationException("The way in failed: "+way.Fault);
                for(int i=0;i<last.Length;i++)
                {
                    float now=way.Parts[i].Progress;
                    if(now>last[i]) moves[i]++;
                    if(!(now>=0 && now<=1) || way.Parts[i].Done!=(now==1)) throw new InvalidOperationException(way.Parts[i].Name+" shows a progress it does not have");
                    last[i]=now;
                }
                if(!game.Boarding) break;
                if(TitleView.Current!=picture || !picture.Drawing || !saved && Journey.HasFlight)
                    throw new InvalidOperationException("The picture broke off or the flight was saved before it began");
                if(!picture.Cutting && stages<3 && way.Now>stages*.4f+.3f) Capture("Loading"+(++stages));
                if(picture.Cutting && !complete)
                {
                    complete=true;
                    Require(way.Complete,"the screen goes dark only when every step is done");
                    CheckReady("before the cut");
                }
            }
            Require(game && complete && !game.Boarding && !game.AtTitle && !game.Paused && game.eyes.enabled,"the player stands in the finished ship");
            // The lens has stopped drawing but the curtain still covers the controls.
            bool outside=game.Exterior;
            Tap(UnityEngine.InputSystem.Key.V);
            Repaint();
            yield return null;
            Tap();
            Require(TitleView.Covers && game.Hands.Context==Ctx.Entry && game.Exterior==outside,"V cannot change the camera through the black curtain");
            foreach(var part in way.Parts) Require(part.Done && part.Began>=0 && part.Ended>=part.Began,$"{part.Name} was measured, {part.Began:F2} to {part.Ended:F2} s");
            Require(moves[Array.FindIndex(way.Parts,p=>p.Step==WayIn.Step.Sky)]>8,"the sky counts its own frames");
            Debug.Log("TITLE "+way.Report());
        }

        static void CheckPipelineLists()
        {
            foreach(bool first in new[]{true,false})
            foreach(bool full in new[]{true,false})
            {
                var lists=new Pipelines.Lists();
                int shortLoads=0, surveys=0;
                bool Load(string name)
                {
                    if(name=="PipelinesFirst") { shortLoads++; return first; }
                    Require(name=="Pipelines","known survey name");
                    surveys++;
                    return full;
                }

                lists.LoadNext(1,Load);
                Require(shortLoads==1 && surveys==(first ? 0 : 1) && lists.Ready==(!first && !full),
                    "the first available list gates the cabin");
                if(first || full) lists.Finish(2);
                lists.LoadNext(2,Load);
                Require(lists.Ready && lists.Done==!first && surveys==(first ? 0 : 1),"no survey request on the cabin ready frame");
                // No calls during play. The next quiet pause can take the survey.
                lists.LoadNext(100,Load);
                Require(lists.Ready && surveys==1,"the survey never reopens the cabin gate");
                if(first && full) lists.Finish(101);
                lists.LoadNext(102,Load);
                Require(shortLoads==1 && surveys==1 && lists.Done,"no retry after release or a missing survey");
            }
        }

        IEnumerator EnterWorld()
        {
            CheckPipelineLists();
            var shader=Resources.Load<Shader>("Title");
            bool available=shader && shader.isSupported;
#if UNITY_EDITOR
            available=available && !ShaderUtil.ShaderHasError(shader);
#endif
            Require(available,"title shader available");
            var site=LandingSite.Current;
            float weather=game.weather.Airflow.Seconds;
            game.RequestNew();
            yield return Arrive(false);
            // Weigh the pilot before the walk outside in Aftermath.
            CheckFigures(game.Hull);
            Require(!TitleView.Current.Drawing,"the picture is gone at the cut");
            Require(Mathf.Abs(game.weather.Airflow.Seconds-weather)<5 && LandingSite.Current.East==site.East &&
                LandingSite.Current.North==site.North && OceanWorld.TryFloor(site.East,site.North,out _),
                "landing, forecast and terrain support survived the change of scene");
            yield return Aftermath();
        }

        // Twenty seconds at the ship: once around, down to the ground outside and
        // a short walk. Nothing beside the player may turn up late.
        IEnumerator Aftermath()
        {
            while(TitleView.Current && TitleView.Current.Blacked) { Repaint(); yield return null; }
            Repaint();
            yield return null;
            Capture("Aboard0");
            Require(!TitleView.Covers && TitleView.Current?.Named!=true,"nothing of the loading view stays over the cabin");
            var iris=game.eyes.GetComponent<CameraResponse>();
            float exposure=iris ? iris.ExposureEV : 0;
            var yaw=typeof(Expedition).GetField("yaw",Instance);
            float from=(float)yaw.GetValue(game);
            for(int i=0;i<600;i++)
            {
                // The checks drive the input by hand, so the head turns here.
                yaw.SetValue(game,from+Mathf.Min(360,i*2.4f));
                if(i==200)
                {
                    var body=game.GetComponent<CharacterController>();
                    body.enabled=false;
                    game.transform.position=new Vector3(14,.4f,-4);
                    body.enabled=true;
                    game.Feet.Reset();
                }
                Repaint();
                yield return null;
                if(i==3 && iris) Require(Mathf.Abs(iris.ExposureEV-exposure)<.08f,"the picture keeps its brightness after the cut");
                if(Latecomers.Tiles+Latecomers.Plants+Latecomers.Meshes>0 || Texture.streamingTexturePendingLoadCount>0)
                    throw new InvalidOperationException($"After {i/30f:F1} s {Latecomers.Tiles} tiles, {Latecomers.Plants} patches and {Latecomers.Meshes} plant meshes arrived late");
            }
            Require(!TitleView.Current,"the title is gone");
            Require(true,"nothing arrived late beside the player in the first 20 seconds");
            Capture("Aboard20");
        }

        void Tap(params Key[] down)
        {
            InputSystem.QueueStateEvent(InputSystem.GetDevice<Keyboard>(),new KeyboardState(down));
            InputSystem.Update();
        }

        // Until some scene stands at its menu again.
        IEnumerator Menu(string from,ShipType saved=null)
        {
            for(int i=0;i<30 || !game || game.Crew==null || game.Boarding;i++)
            {
                if(i>900) throw new InvalidOperationException("No way back to the menu from "+from);
                Repaint();
                yield return null;
                if(!game) game=Object.FindAnyObjectByType<Expedition>();
            }
            Require(game.AtTitle && game.Paused && !game.TitleSettings && Journey.HasFlight==(saved!=null) &&
                Journey.SavedShip==saved && TitleView.Current &&
                TitleView.Current.Drawing && !TitleView.Current.Loading,"the menu is back after leaving "+from);
        }

        // A fresh flight uses the rig already at the title. Replacing an older
        // ship with Swift exercises the extra scene-loading step.
        IEnumerator Cancel(WayIn.Step step,ShipType saved=null)
        {
            if(step is WayIn.Step.Ground or WayIn.Step.Plants or WayIn.Step.Animals)
                typeof(Expedition).GetMethod("MoveSite",Instance).Invoke(game,new object[]{7u+(uint)step});
            game.RequestNew();
            var way=game.Way;
            Require(way!=null && way.Ship==Fleet.Starter && way[step]!=null,$"new session prepares the starter at {step}");
            for(int i=0;way[step].Began<0;i++)
            {
                if(i>9000 || way.Fault!=null) throw new InvalidOperationException(step+" never came up. "+way.Fault);
                Repaint();
                yield return null;
                if(!game) game=Object.FindAnyObjectByType<Expedition>();
            }
            Require(!TitleView.Current.Cutting,$"{step} runs before the screen goes dark");
            Tap(UnityEngine.InputSystem.Key.Escape);
            Repaint();
            yield return null;
            Tap();
            yield return Menu(way[step].Name,saved);
        }

        // A step that never ends has to say so and offer the way back.
        IEnumerator Fail()
        {
            game.RequestNew();
            var way=game.Way;
            way.Limit=0;
            for(int i=0;i<20 || !TitleView.Current.Listed;i++) { Repaint(); yield return null; }
            Require(way.Fault!=null && way.Fault.EndsWith("did not finish."),"a step that stands still says so: "+way.Fault);
            Capture("Fault");
            game.LeaveWay();
            yield return Menu("a failed way in");
        }

        // A crew's session runs from the moment it is accepted, so the view covers
        // it. The host stands for a guest too, whose session begins the same way.
        IEnumerator Host(ShipType ship,bool cancel)
        {
            game.OpenCrew();
            // Opening the crew menu on an older ship changes scenes first.
            for(int i=0;!game || game.Crew?.MenuOpen!=true;i++)
            {
                if(i>900) throw new InvalidOperationException("Crew menu did not open");
                Repaint();
                yield return null;
                if(!game) game=Object.FindAnyObjectByType<Expedition>();
            }
            var crew=game.Crew;
            Require(crew.MenuOpen && game.AtTitle && game.Hull==ship && TitleView.Current.Drawing,
                "multiplayer opens on the starter rig");
            crew.Address="127.0.0.1";
            crew.Host();
            for(int i=0;!game.Boarding;i++)
            {
                if(i>9000) throw new InvalidOperationException("No session to join: "+crew.Status);
                // Another check on this machine can hold the one port for a while.
                if(i%90==89 && !crew.Active && !crew.Connecting) crew.Host();
                Repaint();
                yield return null;
            }
            Require(crew.Active && !game.AtTitle && TitleView.Covers,"the loading view covers a crew that has already begun");
            if(cancel)
            {
                for(int i=0;i<4;i++) { Repaint(); yield return null; }
                Tap(UnityEngine.InputSystem.Key.Escape);
                Repaint();
                yield return null;
                Tap();
                for(int i=0;i<30;i++) { Repaint(); yield return null; }
                Require(game.AtTitle && !game.Boarding && !game.Crew.Active && TitleView.Current.Drawing && !TitleView.Current.Loading,
                    "leaving it ends the session and opens the menu");
            }
            else
            {
                yield return Arrive(true);
                Require(game.Crew.Active && game.Hull==ship,"the crew flies the starter ship");
                yield return Aftermath();
            }
        }

        IEnumerator NextTitle()
        {
            game=null;
            for(int i=0;i<30 || !game || game.Crew==null;i++)
            {
                if(i>900) throw new InvalidOperationException("Title scene did not load");
                Repaint();
                yield return null;
                if(!game) game=Object.FindAnyObjectByType<Expedition>();
            }
            game.OpenTitle();
        }

        // A window behind another can stop drawing on the way, and with it all that
        // only an image can finish. The flight has to begin all the same.
        IEnumerator Hidden()
        {
            game.Crew.Disconnect();
            yield return NextTitle();
            game.RequestContinue();
            var way=game.Way;
            Require(way!=null,"the saved flight loads behind another window");
            for(int i=0;!game || game.Crew==null || game.Boarding;i++)
            {
                if(i>3000 || way.Fault!=null) throw new InvalidOperationException("Without an image the flight never began: "+way.Fault+way.Stalled);
                if(game && way.Frames>12 && way.Aboard) game.eyes.enabled=false;
                Repaint();
                yield return null;
                if(!game) game=Object.FindAnyObjectByType<Expedition>();
            }
            Require(way.Resting>=6 && way.Complete && game.eyes.enabled && !game.AtTitle,"an image that never settles does not keep the player out");
            for(int i=0;i<60;i++) { Repaint(); yield return null; }
        }

        static void Require(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
            Debug.Log("PASS "+message);
        }

        // The previous arrow keys and controller navigation must leave the
        // displayed ship, the flight rig and the landing alone.
        IEnumerator NoPicker(ShipType ship)
        {
            // The menu paints once in the dark to cache its glyphs. At that
            // point the changelog control and controller focus are not ready.
            double limit=Time.realtimeSinceStartupAsDouble+30;
            while(TitleView.Current.MenuAlpha<.99f && Time.realtimeSinceStartupAsDouble<limit)
            {
                Repaint();
                yield return null;
            }
            Require(TitleView.Current.MenuAlpha>=.99f,"the menu is visible before using its buttons");
            var terrain=game.weather.landscape;
            var site=LandingSite.Current;
            void Unchanged()
            {
                Require(game && game.AtTitle && !game.Boarding && game.Hull==ship && Fleet.Active==ship &&
                    game.PreviewShip==ship && TitleView.Current.Drawing && TitleView.Current.Ship==ship &&
                    game.weather.landscape==terrain && LandingSite.Current.Equals(site),
                    "title input leaves the ship and landing unchanged");
            }
            var pad=InputSystem.AddDevice<Gamepad>();
            foreach(var direction in new[]{GamepadButton.DpadLeft,GamepadButton.DpadRight})
            {
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(direction));
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return null;
                Unchanged();
            }
            yield return Shot(Journey.Available?"Saved":"Fresh");
            Require(game.Hands.OnPad,"controller input reached the title");
            var expected=new HashSet<string> { "New journey","Creative","Multiplayer","Settings","Almanac","Quit" };
            if(Journey.Available) expected.Add("Continue");
            expected.Add("What is new");
            foreach(string name in game.Hands.TitleButtons())
                Require(expected.Remove(name),"expected, unique title button: "+name);
            Require(expected.Count==0,"no missing title buttons: "+string.Join(", ",expected));
            foreach(var arrow in new[]{UnityEngine.InputSystem.Key.LeftArrow,UnityEngine.InputSystem.Key.RightArrow})
            {
                Tap(arrow);
                yield return null;
                Tap();
                yield return null;
                Unchanged();
            }
            Require(!game.Hands.OnPad,"keyboard input reached the title");
            InputSystem.RemoveDevice(pad);
        }

        void CheckRig(ShipType expected)
        {
            var models=game.weather.GetComponentsInChildren<KestrelModel>(true);
            // The coarser levels of a hull belong to it.
            Require(!game.AtTitle && Array.TrueForAll(models,model=>model.transform.IsChildOf(game.Model.transform)) &&
                game.Hull==expected,
                "only the expected flight rig remains");
        }

        void CheckFigures(ShipType ship)
        {
            var mass=game.Mass;
            Require(ship.DryKg==mass.DryKg && game.Vehicles.Count==(ship.Trike ? 2 : 0),
                $"live ship has the expected dry weight and vehicles, {mass.DryKg:F0} kg, {game.Vehicles.Count} vehicles");
            float socketKg=game.Foam?.Filler.HasGun==true ? Items.Of(Inventory.Tool.Foam).Kg : 0;
            float provisions=HomeLedger.Issued+game.Pack.Store.Kg+game.Stores.Kg+socketKg;
            Require(!game.Poor && Mathf.Abs(mass.StoreKg-provisions)<.1f,
                $"free flight weighs stock, stores, pack and any mounted foam gun exactly once: poor={game.Poor}, outside={game.Outside}, kg={mass.StoreKg}, stock={HomeLedger.Issued}, stores={game.Stores.Kg}, pack={game.Pack.Store.Kg}, socket={socketKg}");
            // A rated load includes provisions. Otherwise weigh the full free flight kit.
            float full=ship.DryKg+WaterState.FreshCapacity;
            float space=0;
            if(float.IsPositiveInfinity(ship.LoadKg))
            {
                full+=HomeLedger.Issued;
                for(int i=1;i<Items.Count;i++) full+=Items.Of((Inventory.Tool)i).Kg;
                foreach(var item in Expedition.FreeGoods) full+=Expedition.FreeBars(item)*Items.Of(item).Kg;
                if(ship.Trike) full+=VehicleSpec.Trike.Kilograms(TrikeTether.Capacity,CellLedger.Issued)
                    +VehicleSpec.Drover.Kilograms(TrikeTether.Capacity,CellLedger.Bays);
            }
            else
            {
                full+=ship.LoadKg;
                space=mass.RatedKg-mass.LoadKg;
            }
            Require(mass.CargoKg==0 && Mathf.Abs(full-space-mass.Kilograms)<1,
                $"full weight is the provisioned ship plus its remaining payload, {full-space:F0} kg stocked, live {mass.DryKg:F0} + water {mass.WaterKg:F0} + vehicles {mass.TrikeKg:F0} + cells {mass.CellKg:F0} + stock {mass.StoreKg:F0}");
            var hull=new Bounds();
            bool any=false;
            foreach(var part in game.Model.Parts)
            {
                if(ship.Plan!=null ? HaulerSkin.Inside(part) : !part.Path.StartsWith("Kestrel/Upper aeroshell") && !part.Path.StartsWith("Kestrel/Lower monocoque")) continue;
                if(any) hull.Encapsulate(part.Bounds); else hull=part.Bounds;
                any=true;
            }
            Debug.Log($"TITLE {ship.Name} hull {hull.size:F2} specified {ship.Size:F2}");
            Require(any && Mathf.Abs(hull.size.z-ship.Size.z)<1.2f && Mathf.Abs(hull.size.x-ship.Size.x)<1.2f,"length and width match the model");
        }

        // The site gets ready out of sight and then stands still.
        IEnumerator Settle()
        {
            double limit=Time.realtimeSinceStartupAsDouble+240;
            while(!game.SiteStands && Time.realtimeSinceStartupAsDouble<limit) { Repaint(); yield return null; }
            Require(game.SiteStands && game.MayRehearse,"the landing site prepared behind the picture");
            yield return null;
            double weather=game.weather.Airflow.Seconds;
            for(int i=0;i<20;i++) { Repaint(); yield return null; }
            Require(game.weather.Airflow.Seconds==weather && !game.eyes.enabled && TitleView.Current.Drawing,
                "nothing of the site runs or draws once it stands");
        }

        IEnumerator Run()
        {
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            InputSystem.AddDevice<Keyboard>().MakeCurrent();
            InputSystem.AddDevice<Mouse>().MakeCurrent();
            InputSystem.Update();
            QualitySettings.vSyncCount=0;
            Time.captureDeltaTime=1f/30;
#if UNITY_EDITOR
            ShaderUtil.allowAsyncCompilation=false;
            SetView();
#endif
            yield return null;
            yield return null;
            game=Object.FindAnyObjectByType<Expedition>();
            const string pilot="HELIOPAUSE_SHIP";
            var named=Environment.GetEnvironmentVariable(pilot);
            var original=ShipType.Named(named);
            Require(original!=null && Fleet.Starter==original && game.Hull==original,"explicit test pilot starts in "+named);
            try
            {
                // Use the ordinary player path once the batch editor has built its initial rig.
                if(original==ShipType.Swift) Environment.SetEnvironmentVariable(pilot,null);
                Require(Fleet.Starter==original,"fresh profile has the expected starter");
                game.OpenTitle();
                Require(!Journey.HasFlight && game.AtTitle,"empty starting profile");
                yield return Settle();
                yield return NoPicker(original);
                yield return Host(original,true);
                UnityEngine.SceneManagement.SceneManager.LoadScene(game.gameObject.scene.buildIndex);
                yield return NextTitle();
                yield return Fail();
                foreach(WayIn.Step step in Enum.GetValues(typeof(WayIn.Step)))
                    if(step!=WayIn.Step.Ship) yield return Cancel(step);
                yield return EnterWorld();
                CheckRig(original);
                Require(Journey.Available && Journey.SavedShip==original,"new flight saved the starter ship");

                // A returning player can still fly an older hull. A new session
                // and a crew must both use Swift, even with that save present.
                Environment.SetEnvironmentVariable(pilot,null);
                Require(Fleet.Starter==ShipType.Swift,"player default is Swift");
                yield return SavedFlight(original);
            }
            finally
            {
                Environment.SetEnvironmentVariable(pilot,named);
            }
            // Quitting has to write this file again. The runner looks for it.
            File.Delete(Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT"),"Journey.sav"));
            Debug.Log("PASS title checks completed");
#if UNITY_EDITOR
            SessionState.SetBool(Done,true);
            EditorApplication.ExitPlaymode();
#else
            Application.Quit();
#endif
        }

        IEnumerator SavedFlight(ShipType saved)
        {
            game.OpenTitle();
            yield return NoPicker(saved);
            var root=Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
            var file=Path.Combine(root,"Journey.sav");
            var before=File.ReadAllBytes(file);
            var backup=File.Exists(file+".bak") ? File.ReadAllBytes(file+".bak") : null;
            yield return Cancel(saved==ShipType.Swift ? WayIn.Step.Flight : WayIn.Step.Ship,saved);
            Require(File.ReadAllBytes(file).AsSpan().SequenceEqual(before),"cancel leaves the solo flight unchanged on disk");
            Require(backup==null ? !File.Exists(file+".bak") : File.ReadAllBytes(file+".bak").AsSpan().SequenceEqual(backup),
                "cancel leaves the backup unchanged");
            var disk=new JourneyStore(root);
            Require(!disk.Recovered && disk.Latest?.Hull==saved,"the primary save reopens in "+saved.Name);
            game.RequestContinue();
            Require(game.Way?.Ship==saved,"continue requests the saved rig");
            yield return Arrive(true);
            CheckRig(saved);
            Require(game.JourneyError==null && Journey.SavedShip==saved,"continue restored the saved ship");
            // The ship ignores every key until the curtain is gone.
            for(int i=0;TitleView.Covers;i++)
            {
                if(i>900) throw new InvalidOperationException("The curtain stays over the cabin");
                Repaint();
                yield return null;
            }
            // A lost ship comes back the same way, where it last stood safely.
            var port=Journey.Port;
            // An empty suit makes the pilot faint. A fatal impact loses the flight.
            game.CrashKilled();
            yield return null;
            Require(game.Lost,"the pilot is lost");
            Tap(UnityEngine.InputSystem.Key.Enter);
            yield return null;
            Tap();
            yield return Arrive(true);
            CheckRig(saved);
            Require(!game.Lost && game.Air>90 && Math.Abs(game.Latitude*OceanWorld.Radius-port.East)<.01 &&
                Math.Abs(game.SurfaceAngle*OceanWorld.Radius-port.North)<.01,"the pilot wakes in the saved ship at its last landing");
            yield return Aftermath();
            game.OpenTitle();
            yield return Host(ShipType.Swift,false);
            Require(Journey.SavedShip==saved,"multiplayer leaves the saved solo flight intact");
            yield return Hidden();
            CheckRig(saved);
        }
    }
}
