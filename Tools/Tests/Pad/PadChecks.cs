using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.HID;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using Object=UnityEngine.Object;
using ButtonKey=UnityEngine.InputSystem.Key;

namespace Heliopause
{
    internal sealed partial class HomeField
    {
        internal void PadHome(HomeSite site) => Here=site;
    }

    public sealed partial class Expedition
    {
        // Stand at an isolated pan without waiting for rain or a breeding season.
        internal void PadBed(HomeSite site)
        {
            homeView=site==null?null:new HomeField.View { Site=site };
            homeFitting=(ushort)(site==null?0:1);
            focus=site==null?Use.None:Use.Home;
        }

        internal string PadReading() => SandPrompt(homeView,homeView.Site.Fittings[1],new FloraStarterTray());
        internal void PadTend()
        {
            PadReading();
            TendSand(Hands);
            Fauna.HoldPair(false,.1f);
        }
    }

    // An evening with nothing but a controller: title, walk, fly, land, map,
    // builder, trike, pause and quit. The DualSense is a virtual one that sends
    // the 64 byte reports of a real one on a cable. Copied beside the runtime
    // by run.py, so it also reads what is internal.
    public sealed class PadChecks : MonoBehaviour
    {
        const BindingFlags Any=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        const string Key="Heliopause.CheckPad", Done="Heliopause.PadDone";
        const int Rate=30; // Frames in a second of the game
        static string Output => Environment.GetEnvironmentVariable("HELIOPAUSE_PAD_OUTPUT");

        [StructLayout(LayoutKind.Explicit,Size=64)]
        struct Report : IInputStateTypeInfo
        {
            public FourCC format => new('H','I','D');
            [FieldOffset(0)] public byte Id;
            [FieldOffset(1)] public byte LX;
            [FieldOffset(2)] public byte LY;
            [FieldOffset(3)] public byte RX;
            [FieldOffset(4)] public byte RY;
            [FieldOffset(5)] public byte L2;
            [FieldOffset(6)] public byte R2;
            [FieldOffset(8)] public byte Face;
            [FieldOffset(9)] public byte Back;
            [FieldOffset(10)] public byte Extra;
        }

        Expedition game;
#if UNITY_EDITOR
        EditorWindow view;
#endif
        Gamepad sony, plain, pad;
        Vector2 left, right;
        float l2, r2;
        readonly HashSet<Btn> down=new();
        readonly List<string> misses=new();
        readonly HashSet<Act> reached=new();
        static readonly FieldInfo Fired=typeof(Hands).GetField("fired",Any), Kept=typeof(Hands).GetField("kept",Any);

#if UNITY_EDITOR
        public static void StartTests()
        {
            if(!Application.isBatchMode || string.IsNullOrEmpty(Output) || Directory.Exists(Path.Combine(Output,"profile")))
                throw new InvalidOperationException("Use a fresh, isolated output directory.");
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Application.runInBackground=true;
            // Start from a fresh domain and scene even when the project skips both for fast iteration.
            EditorSettings.enterPlayModeOptions=EnterPlayModeOptions.None;
            SessionState.SetBool(Key,true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            EditorApplication.playModeStateChanged+=state=>
            {
                if(state==PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Done,false)) EditorApplication.Exit(0);
                if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false)) return;
                SessionState.EraseBool(Key);
                Install();
            };
        }
#else
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Preferences()
        {
            if(!string.IsNullOrEmpty(Output)) FlightSettings.Fresh().Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
#endif
        static void Install()
        {
            if(string.IsNullOrEmpty(Output)) return;
            Application.runInBackground=true;
            var check=new GameObject("Controller checks").AddComponent<PadChecks>();
            DontDestroyOnLoad(check);
            Application.logMessageReceived+=(message,stack,type)=>
            {
                if(type is not (LogType.Exception or LogType.Assert or LogType.Error)) return;
                File.AppendAllText(Path.Combine(Output,"failure.txt"),message+"\n"+stack+"\n");
#if UNITY_EDITOR
                EditorApplication.Exit(1);
#else
                Application.Quit(1);
#endif
            };
            check.StartCoroutine(check.Guard());
        }

        void Require(bool ok,string what)
        {
            if(ok) { Debug.Log("PASS "+what); return; }
            // Go on, so one run tells everything that is wrong.
            misses.Add(what);
            Debug.Log($"PAD MISSED {what}. {State()}");
        }

        string State() => !game?"no game":$"at {game.transform.position:F2} look {game.eyes.transform.forward:F2} seat {game.Seat} on {game.Hands.Context} pad {game.Hands.OnPad} prompt '{game.Prompt}' " +
            $"target '{game.Target}' message '{game.Message}' paused {game.Paused} title {game.AtTitle} engine {game.EngineOn} hover {game.Hovering} orbit {game.InOrbit} speed {game.PilotSpeed:F1} climb {game.VerticalSpeed:F1} " +
            $"clear {game.Local.Clearance:F1} holding {game.Holding} cruising {game.Cruising} menuRow {game.Hands.Line} walk {game.Walk?.State} rail {game.Walk?.Line.On} gear {game.GearDown} map {game.Map.Open} pack {game.Pack.Open} held {game.Pack.Held}";

        IEnumerator Guard()
        {
            // An exception inside a nested coroutine reaches the log handler above.
            yield return Run();
        }

        // What the game was told in this frame, whoever asked.
        void LateUpdate()
        {
            if(!game) return;
            var hands=game.Hands;
            bool[] fired=(bool[])Fired.GetValue(hands), kept=(bool[])Kept.GetValue(hands);
            for(int i=0;i<fired.Length;i++) if(fired[i] || kept[i]) reached.Add((Act)i);
            if(hands.Walk!=Vector3.zero || hands.Go!=0 || hands.Side!=0) reached.Add(Act.Move);
            if(hands.Gaze(game.Settings,1)!=Vector2.zero) reached.Add(Act.Look);
            if(hands.Steer(game.Settings)!=Vector2.zero) reached.Add(Act.Steer);
        }

        // --- the hands -------------------------------------------------------

        static byte Axis(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(127.5f+v*127.5f),0,255);

        void Send()
        {
            if(pad==null || !pad.added) return;
            bool On(Btn b) => down.Contains(b);
            if(pad==plain)
            {
                var state=new GamepadState { leftStick=left, rightStick=right, leftTrigger=l2, rightTrigger=r2 };
                foreach(var (b,g) in new[]{ (Btn.Cross,GamepadButton.South),(Btn.Circle,GamepadButton.East),(Btn.Square,GamepadButton.West),(Btn.Triangle,GamepadButton.North),
                    (Btn.L1,GamepadButton.LeftShoulder),(Btn.R1,GamepadButton.RightShoulder),(Btn.L3,GamepadButton.LeftStick),(Btn.R3,GamepadButton.RightStick),
                    (Btn.Up,GamepadButton.DpadUp),(Btn.Down,GamepadButton.DpadDown),(Btn.Left,GamepadButton.DpadLeft),(Btn.Right,GamepadButton.DpadRight),
                    (Btn.Options,GamepadButton.Start),(Btn.Touch,GamepadButton.Select) }) if(On(b)) state=state.WithButton(g);
                InputSystem.QueueStateEvent(pad,state);
            }
            else
            {
                int hat=On(Btn.Up)?0:On(Btn.Right)?2:On(Btn.Down)?4:On(Btn.Left)?6:8;
                InputSystem.QueueStateEvent(pad,new Report
                {
                    Id=1, LX=Axis(left.x), LY=Axis(-left.y), RX=Axis(right.x), RY=Axis(-right.y),
                    L2=(byte)Mathf.RoundToInt(255*l2), R2=(byte)Mathf.RoundToInt(255*r2),
                    Face=(byte)(hat|(On(Btn.Square)?16:0)|(On(Btn.Cross)?32:0)|(On(Btn.Circle)?64:0)|(On(Btn.Triangle)?128:0)),
                    Back=(byte)((On(Btn.L1)?1:0)|(On(Btn.R1)?2:0)|(l2>.5f?4:0)|(r2>.5f?8:0)|(On(Btn.Create)?16:0)|(On(Btn.Options)?32:0)|(On(Btn.L3)?64:0)|(On(Btn.R3)?128:0)),
                    Extra=(byte)(On(Btn.Touch)?2:0)
                });
            }
            InputSystem.Update();
        }

        void Rest()
        {
            left=right=Vector2.zero;
            l2=r2=0;
            down.Clear();
            Send();
        }

        IEnumerator Frames(int n)
        {
            for(int i=0;i<n;i++) { Repaint(); yield return null; }
        }

        // The seconds have to pass on the clock and in the game. A busy machine
        // draws less than a frame a second, and a warp then takes minutes.
        IEnumerator Until(Func<bool> done,float seconds,string what)
        {
            double end=Time.realtimeSinceStartupAsDouble+seconds;
            int last=Time.frameCount+Mathf.CeilToInt(seconds*Rate);
            while(!done() && (Time.realtimeSinceStartupAsDouble<end || Time.frameCount<last)) { Repaint(); yield return null; }
            Require(done(),what);
        }

        // Sticks and triggers move the map by real time, so a number of frames
        // is a long way on one machine and nothing on another.
        IEnumerator Push(Func<bool> done,string what)
        {
            Send();
            yield return Until(done,10,what);
            Rest();
            yield return Frames(2);
        }

        void Set(Btn b,bool on)
        {
            if(b==Btn.L2) l2=on?1:0;
            else if(b==Btn.R2) r2=on?1:0;
            else if(on) down.Add(b);
            else down.Remove(b);
            Send();
        }

        IEnumerator Tap(Btn b)
        {
            Set(b,true);
            yield return Frames(2);
            Set(b,false);
            yield return Frames(2);
        }

        // As long as the game wants, which its own clock decides.
        IEnumerator Keep(Btn b,float seconds=1.2f)
        {
            Set(b,true);
            double end=Time.realtimeSinceStartupAsDouble+seconds;
            int frames=0;
            while(Time.realtimeSinceStartupAsDouble<end || frames<14) { frames++; yield return Frames(1); }
            Set(b,false);
            yield return Frames(2);
        }

        Vector2 Turn(Vector3 direction)
        {
            var level=Quaternion.Inverse(game.Feet.Facing(0));
            var current=Quaternion.LookRotation(level*game.eyes.transform.forward).eulerAngles;
            var wanted=Quaternion.LookRotation(level*direction).eulerAngles;
            return new(Mathf.DeltaAngle(current.y,wanted.y),Mathf.DeltaAngle(wanted.x,current.x));
        }

        static Vector2 Tilt(Vector2 error)
        {
            if(error.magnitude<.25f) return Vector2.zero;
            return error.normalized*Mathf.Clamp(error.magnitude/16,.17f,1);
        }

        // The right stick alone turns the head on to a point.
        IEnumerator Aim(Vector3 point)
        {
            for(int i=0;i<150;i++)
            {
                var error=Turn(point-game.eyes.transform.position);
                if(error.magnitude<.7f) break;
                right=Tilt(error);
                Send();
                yield return Frames(1);
            }
            Rest();
            yield return Frames(2);
            Require(Turn(point-game.eyes.transform.position).magnitude<3,$"the right stick aims at {point:F1}");
        }

        IEnumerator Walk(float x,float z)
        {
            Vector3 Course() => new(x-game.transform.position.x,0,z-game.transform.position.z);
            for(int i=0;i<500 && Course().magnitude>.12f;i++)
            {
                var error=Turn(Course()+Vector3.down*(Course().magnitude*.16f));
                right=Tilt(error);
                left=Mathf.Abs(error.x)>14?Vector2.zero:new Vector2(0,Course().magnitude<.5f?.45f:1);
                Send();
                yield return Frames(1);
            }
            Rest();
            yield return Frames(2);
            Require(Course().magnitude<.3f,$"both sticks walk to {x:F1}, {z:F1}");
        }

        void Stand(Vector3 feet)
        {
            var hits=Physics.RaycastAll(feet+Vector3.up*30,Vector3.down,80,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            var ground=hits.First(h=>h.collider is MeshCollider).point;
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=ground+Vector3.up*.05f;
            motor.enabled=true;
            Physics.SyncTransforms();
        }

        // --- pictures --------------------------------------------------------

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        void Repaint()
        {
#if UNITY_EDITOR
            view.Repaint();
#endif
        }

#if UNITY_EDITOR
        void SetView()
        {
            view=EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"),false,null,false);
            view.ShowTab();
            var sizes=Type.GetType("UnityEditor.GameViewSizes,UnityEditor");
            var instance=typeof(ScriptableSingleton<>).MakeGenericType(sizes).GetProperty("instance",Any|BindingFlags.Static|BindingFlags.FlattenHierarchy).GetValue(null);
            var group=sizes.GetProperty("currentGroup",Any).GetValue(instance);
            var labels=(string[])group.GetType().GetMethod("GetDisplayTexts",Any).Invoke(group,null);
            view.GetType().GetProperty("selectedSizeIndex",Any).SetValue(view,Array.FindIndex(labels,s=>s.Contains("1920x1080")));
        }

#endif
        IEnumerator Shot(string label)
        {
            yield return Frames(6);
#if UNITY_EDITOR
            var type=Type.GetType("UnityEditor.PlayModeView,UnityEditor");
            var target=(RenderTexture)type.GetField("m_TargetTexture",Any).GetValue(view);
            if(!target) yield break;
            var copy=RenderTexture.GetTemporary(target.width,target.height,0,RenderTextureFormat.ARGB32);
            var prior=RenderTexture.active;
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(target,copy,new Vector2(1,-1),Vector2.up);
            else Graphics.Blit(target,copy);
            RenderTexture.active=copy;
            pixels.ReadPixels(new Rect(0,0,copy.width,copy.height),0,0);
            File.WriteAllBytes(Path.Combine(Output,label+".png"),pixels.EncodeToPNG());
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(copy);
#else
            yield return new WaitForEndOfFrame();
            Debug.Log($"PAD window {Screen.width}x{Screen.height} focused {Application.isFocused} at {label}");
            var pixels=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Output,label+".png"),pixels.EncodeToPNG());
#endif
            Destroy(pixels);
        }

        // --- the evening -----------------------------------------------------

        IEnumerator Run()
        {
            // In the background a device is switched off unless focus is ignored first.
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            InputSystem.AddDevice<Keyboard>().MakeCurrent();
            InputSystem.AddDevice<Mouse>().MakeCurrent();
            sony=(Gamepad)InputSystem.AddDevice(new InputDeviceDescription
            {
                interfaceName="HID", product="DualSense Wireless Controller", manufacturer="Sony Interactive Entertainment",
                capabilities=new HID.HIDDeviceDescriptor { vendorId=0x54C, productId=0xCE6, usage=5, usagePage=HID.UsagePage.GenericDesktop, inputReportSize=64, outputReportSize=48 }.ToJson()
            });
            pad=sony;
            QualitySettings.vSyncCount=0;
            Time.captureDeltaTime=1f/Rate;
#if UNITY_EDITOR
            ShaderUtil.allowAsyncCompilation=false;
            SetView();
#endif
            yield return null;
            game=Object.FindAnyObjectByType<Expedition>();
            Table();
            Shapes();
            Require(sony is DualSenseGamepadHID,"a DualSense on a cable is known by its numbers");
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_PAD_PART")=="quests")
            {
                yield return FirstQuests();
                yield return Quit();
                yield break;
            }
            yield return Title();
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_PAD_PART")=="keepers")
            {
                yield return Keepers();
                yield return Quit();
                yield break;
            }
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_PAD_PART")=="drift")
            {
                yield return Drift();
                yield return Quit();
                yield break;
            }
            // HELIOPAUSE_PAD_PART=lose tries only the way back after a loss.
            if(System.Environment.GetEnvironmentVariable("HELIOPAUSE_PAD_PART")=="lose")
            {
                yield return Lose();
                yield return Quit();
                yield break;
            }
            // And =dig only the soil hose.
            if(System.Environment.GetEnvironmentVariable("HELIOPAUSE_PAD_PART")=="dig")
            {
                Stand(new Vector3(20,0,20));
                yield return Until(() => game.Outside && game.Feet.Grounded,5,"on open ground");
                yield return Digging();
                yield return Quit();
                yield break;
            }
            // The hauler carries the vehicles and the crane.
            if(Fleet.Active==ShipType.Dray)
            {
                yield return Crane();
                yield return Trike();
                yield return Drover();
                Seat(Expedition.Station.Helm);
                yield return Frames(10);
                Require(game.Hands.Say("G   Open the stern ramp")==Hands.Sign(Btn.Down)+"   Open the stern ramp","the helm says where the ramp is");
                yield return Choose(Act.Ramp);
                yield return Shot("11b-helm-list");
                yield return Tap(Btn.Cross);
                Require(game.RampRequested,"the list opens the stern ramp from the helm");
                yield return Until(() => game.CargoRamp.Open,30,"it comes down");
                yield return Choose(Act.Ramp);
                yield return Tap(Btn.Cross);
                yield return Until(() => !game.RampRequested && !game.CargoRamp.Moving && !game.CargoRamp.Open,30,"and closes again");
                Seat(Expedition.Station.Walking);
                yield return Quit();
                yield break;
            }
            yield return OnFoot();
            HullState("parked");
            yield return Flight();
            HullState("cruise");
            yield return Screens();
            HullState("screens");
            yield return Feeling();
            HullState("feeling");
            yield return Lists();
            HullState("lists");
            yield return Land();
            yield return Map();
            yield return Warp();
            yield return Pack();
            yield return Builder();
            yield return Digging();
            yield return Devices();
            yield return Pause();
            yield return Outing();
            yield return Voyage();
            yield return Lose();
            Reached();
            // Starting fresh replaces the flight used by Lose and Continue.
            if(game.Hull==ShipType.Swift) yield return FirstQuests();
            yield return Quit();
        }

        void Table()
        {
            var faults=Hands.Faults();
            Require(faults.Count==0,"every action has a button of its own or a line in the list"+string.Join(". ",faults.Prepend("")));
            foreach(var on in new[]{Ctx.Foot,Ctx.Flight,Ctx.Trike,Ctx.Build})
                foreach(var (act,hold) in new[]{(Act.Warp,true),(Act.Leave,true),(Act.Engine,true)})
                    foreach(var row in Hands.Rows)
                        if((row.On & on)!=0 && row.Act==act && row.When==null && row.Hold<=0) Require(!hold,$"{act} asks for a hold or a reason");
        }

        // Words that look like keys and are none, and keys in every shape the game writes them.
        void Words()
        {
            string sq=Hands.Sign(Btn.Square).ToString(), tri=Hands.Sign(Btn.Triangle).ToString(), dn=Hands.Sign(Btn.Down).ToString();
            foreach(var same in new[]{ "H E L I O P A U S E","N A V","V E S P E R","0.0 M/S","V/S","L 0.2°","R 144.5°","45.6° S    34.1° E","12 M","18.3% O2","AT SPEED","SUIT / NAV","A closed door","E" })
                Require(game.Hands.Say(same)==same,$"\"{same}\" has no key in it");
            foreach(var (keys,signs) in new[]{ ("E   Open side door     Check drop",sq+"   Open side door     Check drop"), ("Press E or F to stand.",$"Press {sq} or {tri} to stand."),
                ("F   Ride cargo trike     R   Connect charger and O2",$"{tri}   Ride cargo trike     {Hands.Sign(Btn.Right)}   Connect charger and O2"),
                ("Press B to deploy the boarding steps.",$"Press {dn} to deploy the boarding steps."), ("Hold Shift to run or Ctrl to crouch.",$"Hold {Hands.Sign(Btn.L3)} to run or {Hands.Sign(Btn.Circle)} to crouch."),
                ("Option + E send robot",$"Hold {Hands.Sign(Btn.Circle)}, press {sq} to send robot"),
                ("Alt + E recall",$"Hold {Hands.Sign(Btn.Circle)}, press {sq} to recall"),
                ("[ E ]   Start",sq+"   Start"), ("Tab or Esc",$"{Hands.Sign(Btn.Up)} or {Hands.Sign(Btn.Options)}") })
                Require(game.Hands.Say(keys)==signs,$"\"{keys}\" becomes \"{Hands.Print(keys)}\"");
        }

        IEnumerator Keepers()
        {
            var site=new HomeSite { Id=1 };
            site.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.SandBed };
            var bed=new FounderBed { id="389aa664693d4e478af82e046ad6e447", visits=2, departing=true };
            bed.Claim(3196677835);
            var pair=new FounderCargo { town=3196677835, bed=bed, site=1, fitting=1, tray=2, breadSeconds=FounderCargo.PortionTime };
            var prior=game.Home.Here;
            game.enabled=false;
            game.Home.PadHome(site);
            game.FounderCases.Add(bed.id,pair);
            game.PadBed(site);
            try
            {
                yield return Frames(2);
                var keys=game.Hands;
                foreach(string action in new[]{"Claim both Thimblebacks","Claim Reedhart here","Wake both","Rewrap both","Claim both Cellarers","Put both Cellarers and their starter into cold sleep"})
                {
                    Set(Btn.Square,true);
                    yield return Frames(3);
                    Require(keys.Held(Act.Use) && keys.Say("Hold E   "+action)=="Hold "+Hands.Sign(Btn.Square)+"   "+action,"hold Square to "+action);
                    Set(Btn.Square,false);
                    yield return Frames(2);
                    Require(!keys.Held(Act.Use),"release Square before the next hold");
                }
                foreach(string action in new[]{"Load sealed Cellarers onto Drover and take tray","Add skin","Take tray"})
                    Require(keys.Say("E   "+action)==Hands.Sign(Btn.Square)+"   "+action,action+" on Square");
                foreach(string action in new[]{"Load sealed case","Unload sealed case"})
                    Require(keys.Say("R   "+action)==Hands.Sign(Btn.Right)+"   "+action,action+" on Right");
                Require(keys.Say("Hold N   Wake Cellarers")=="Hold "+Hands.Sign(Btn.Left)+"   Wake Cellarers","Left wakes the pair");
                string prompt=keys.Say(game.PadReading());
                Require(prompt.Count(c=>c=='\n')==1 && prompt.Contains("Hold "+Hands.Sign(Btn.Left)+"   Cold sleep") &&
                    prompt.Contains(Hands.Sign(Btn.Right)+"   Take Cellarbread") && prompt.Contains(Hands.Sign(Btn.Square)+"   Stop wick"),
                    "sleep, bread and wick have separate buttons on two rows");
                Set(Btn.Triangle,true);
                yield return Frames(1);
                Require(keys.Down(Act.Mount) && prompt.Contains(Hands.Sign(Btn.Triangle)+"   Reserve") &&
                    keys.Say("F   Take tray")==Hands.Sign(Btn.Triangle)+"   Take tray","Triangle stocks the bed or recovers a tray");
                Rest();
                yield return Frames(2);
                Require(game.FounderLabel().Contains(Hands.Sign(Btn.Down)+"   Name"),"Down offers names");
                yield return Choose(Act.NamePair);
                yield return Tap(Btn.Cross);
                Require(reached.Contains(Act.NamePair),"Cross selects Name Cellarers");
                int before=game.Pack.Store.Holds(Inventory.Tool.Cellarbread);
                Set(Btn.Right,true);
                yield return Frames(1);
                game.PadTend();
                Require(!game.FounderCases[bed.id].Bread && game.Pack.Store.Holds(Inventory.Tool.Cellarbread)==before+1,"Right takes one bread");
                Rest();
                yield return Frames(2);
                Set(Btn.Left,true);
                yield return Frames(1);
                game.PadTend();
                Require(!keys.Held(Act.Survey) && game.Fauna.SleepProgress>0 && game.FounderCases[bed.id].Awake,
                    "Left starts cold sleep without surveying");
                Rest();
                yield return null;
                game.PadTend();
                Require(game.Fauna.SleepProgress==0 && game.FounderCases[bed.id].Awake,"release Left to cancel");
                for(int attempt=0;attempt<2;attempt++)
                {
                    Set(Btn.Left,true);
                    for(int frame=0;frame<21;frame++)
                    {
                        yield return null;
                        game.PadTend();
                    }
                    Require(!game.FounderCases[bed.id].Awake,attempt==0?"hold Left to seal the pair":"Left cannot wake the pair without a second bed");
                    Rest();
                    yield return null;
                    game.PadTend();
                }
            }
            finally
            {
                Rest();
                game.FounderCases.Remove(bed.id);
                game.Home.PadHome(prior);
                game.PadBed(null);
                game.enabled=true;
            }
            yield return Frames(3);
        }

        void Shapes()
        {
            Require(Hands.Shape(new Vector2(.1f,0))==Vector2.zero && Hands.Shape(new Vector2(.12f,0)).x is >0 and <.02f && Hands.Shape(new Vector2(1,0)).x==1 &&
                Hands.Shape(new Vector2(float.NaN,0))==Vector2.zero,"the dead zone ends without a jump and full tilt is all of it");
            float last=0;
            bool rising=true;
            for(float t=0;t<=1.001f;t+=.02f) { float v=Hands.Curve(new Vector2(t,0),.6f).x; rising&=v>=last && v<=t+.001f; last=v; }
            Require(rising && Mathf.Abs(last-1)<.01f,"the curve is finer in the middle, never falls and ends at one");
        }

        IEnumerator Title()
        {
            game.OpenTitle();
            yield return Frames(8);
            Require(!game.Hands.OnPad && game.Hands.Say("E   Open side door")=="E   Open side door","keys are shown until a button is pressed");
            // Settings and back, down the menu and up again.
            yield return Tap(Btn.Options);
            Require(game.Hands.OnPad && game.TitleSettings,"Options opens the settings from the title");
            yield return Shot("1-title-settings");
            yield return Tap(Btn.Circle);
            Require(!game.TitleSettings,"Circle goes back");
            yield return Shot("2-title");
            yield return Tap(Btn.Circle);
            Require(!game.TitleSettings,"Circle on the title itself does nothing");
            for(int i=0;i<8 && !Over("What is new");i++) yield return Tap(Btn.Up);
            Require(Over("What is new"),"the title footer is reachable");
            yield return Tap(Btn.Cross);
            var news=game.GetComponent<WhatsNew>();
            Require(game.Hands.TitleAsks && news.Latest,"the footer opens on the latest changes");
            yield return Tap(Btn.Cross);
            Require(!news.Latest,"Cross pages through changes");
            yield return Tap(Btn.Circle);
            Require(!game.Hands.TitleAsks && Over("What is new"),"Circle returns to the footer");
            for(int i=0;i<12 && !game.Boarding;i++)
            {
                if(Over("Creative")) yield return Tap(Btn.Cross);
                else yield return Tap(Over("New journey") ? Btn.Down : Btn.Up);
            }
            Require(game.Boarding,"Cross starts free flight");
            yield return Until(() => { if(!game) game=Object.FindAnyObjectByType<Expedition>(); return game && game.Crew!=null && !game.AtTitle && !game.Boarding; },60,"the world opens");
            game=Object.FindAnyObjectByType<Expedition>();
            yield return Frames(20);
            Require(!game.Poor && !game.Paused && game.Seat==Expedition.Station.Walking && Journey.HasFlight,"a flight begins and is saved");
            // Expedition already surveyed and reserved this flight's seeded clearing.
            clearing=LandingSite.Current;
            if(!clearing.Valid) throw new InvalidOperationException("Free flight has no surveyed clearing");
            yield return Until(() => game.weather.Ground is var ground && ground.ready==ground.all && !game.weather.GetComponent<FloraField>().Growing,30,"the ground around it stands");
            yield return Frames(20);
        }

        bool Over(string what) => game.Hands.TitleTarget(what).Contains(game.Hands.Point);

        IEnumerator HullScan(bool picture)
        {
            Set(Btn.Left,true);
            yield return Frames(4);
            Require(game.damage.Surveying && !game.Hands.Staying,"holding left scans the hull");
            if(picture) yield return Shot("3-hull-scan");
            Set(Btn.Left,false);
            yield return Frames(3);
            Require(!game.damage.Surveying && !game.Hands.Staying,"releasing left closes the hull scan");
        }

        IEnumerator HelmDoor()
        {
            if(game.Hull!=ShipType.Swift || game.Bay.Door.Open) yield break;
            var eye=game.eyes.transform.position;
            var plate=game.Model.Rig.Plan.Door("Door helm").panels.First(p=>Vector3.Dot(eye-p.position,p.normal)>0);
            yield return Aim(plate.position+plate.normal*.055f);
            Require(game.AtClosedHelmDoor,"the helm door switch is in reach");
            yield return Tap(Btn.Square);
            yield return Until(()=>game.Bay.Door.Aperture==1,4,"Square opens the helm door");
        }

        Vector3 Chair => KestrelHelm.Seat+(game.Hull==ShipType.Swift ? new Vector3(.05f,.56f,.05f) : Vector3.up*.7f);

        IEnumerator OnFoot()
        {
            Words();
            yield return Keepers();
            // Leave room ahead for the two walking speeds in Swift's short aisle.
            yield return Walk(0,game.Hull==ShipType.Swift ? -.5f : 2);
            float Speed() => game.Feet.Pace;
            yield return Aim(new Vector3(0,1.5f,9));
            left=new(0,.5f);
            Send();
            yield return Frames(12);
            float slow=Speed();
            left=new(0,1);
            Send();
            yield return Frames(12);
            float full=Speed();
            Require(slow>.3f && full>slow*1.6f,$"half a stick strolls at {slow:F2}, all of it walks at {full:F2} m/s");
            yield return Walk(0,-1);
            yield return Aim(new Vector3(0,1.5f,9));
            left=new(0,1);
            Send();
            yield return Tap(Btn.L3);
            left=new(0,1);
            Send();
            yield return Frames(10);
            float run=Speed();
            Rest();
            yield return Frames(4);
            Require(run>full*1.2f && !game.Hands.Held(Act.Run),$"a press of the stick runs at {run:F2} until it is let go of");
            yield return Tap(Btn.Circle);
            yield return Frames(12);
            Require(game.Feet.Crouched,"Circle crouches");
            yield return Tap(Btn.Circle);
            yield return Frames(12);
            Require(!game.Feet.Crouched,"and stands up again");
            int jumps=game.Feet.Jumps;
            yield return Tap(Btn.Cross);
            yield return Until(() => game.Feet.Jumps==jumps+1 && game.Feet.Grounded,5,"Cross jumps once");
            // A stick that rests a little off its middle, as an old one does.
            var look=game.eyes.transform.forward;
            var stood=game.transform.position;
            left=new(.09f,-.05f);
            right=new(-.08f,.06f);
            Send();
            yield return Frames(20);
            Require(Vector3.Angle(look,game.eyes.transform.forward)<.01f && (game.transform.position-stood).magnitude<.01f,"a worn stick neither turns nor walks");
            Rest();
            yield return HullScan(true);

            var plants=game.weather.GetComponent<FloraField>();
            var before=plants.CaptureDamage();
            game.Pack.Stow();
            plants.PutSedge(new CrewPlants.Change {kind=CrewPlants.Change.Sedge,seed=OceanWorld.Seed(0),
                line=3*FloraField.LinesPerSpecies,caseId=1,revision=1,loose=true,size=1,clipped=1});
            yield return Frames(2);
            yield return Tap(Btn.Left);
            Require(plants.InHand(out var sealedPlant) && sealedPlant.Sealed && !game.damage.Surveying,
                "left seals the plant without scanning");
            plants.RestoreDamage(plants.CaptureDamage());
            yield return Tap(Btn.Left);
            Require(plants.InHand(out var clod) && clod.loose && clod.reserveWh==0 && clod.caseId==sealedPlant.caseId,
                "left takes the same plant out after Continue");
            plants.RestoreDamage(before);
            yield return Frames(2);
            yield return Tap(Btn.R3);
            Require(game.Exterior,"the right stick opens the outside camera");
            var eye=game.eyes.transform.position;
            right=new(1,0);
            Send();
            yield return Frames(10);
            Rest();
            Require((game.eyes.transform.position-eye).magnitude>1,"and turns it");
            yield return Tap(Btn.R3);
            Require(!game.Exterior,"and closes it");
            float wide=game.eyes.fieldOfView;
            Set(Btn.L2,true);
            yield return Frames(20);
            Require(game.eyes.fieldOfView<wide*.7f,"L2 looks closely");
            Set(Btn.L2,false);
            yield return Frames(20);
            if(game.Hull==ShipType.Swift)
            {
                yield return Walk(-.1f,.45f);
                yield return HelmDoor();
            }
            var helm=game.Hull.Deck.HelmExit;
            yield return Walk(helm.x,helm.z);
            yield return Aim(Chair);
            Require(game.Prompt=="E   Take the helm" && game.Hands.Say(game.Prompt)==Hands.Sign(Btn.Square)+"   Take the helm","the prompt shows a square");
            yield return Shot("4-chair");
            yield return Tap(Btn.Options);
            var menu=game.GetComponent<Instruments>();
            menu.OpenPage(SettingsTable.Pad);
            int options=Array.FindAll(SettingsTable.All,o=>o.Page==SettingsTable.Pad).Length;
            for(int i=0;i<options+1;i++) yield return Tap(Btn.Down);
            yield return Tap(Btn.Cross);
            yield return Tap(Btn.Right);
            yield return Tap(Btn.Right);
            yield return Tap(Btn.Cross);
            var saved=FlightSettings.Parse(game.Settings.Write());
            Require(saved.Physical(Ctx.Foot,Btn.Cross)==Btn.Square && saved.Physical(Ctx.Foot,Btn.Square)==Btn.Cross &&
                saved.Physical(Ctx.Menu,Btn.Cross)==Btn.Cross && saved.Physical(Ctx.Build,Btn.Square)==Btn.Square,
                "the swap survives reloading and only moves on-foot buttons");
            yield return Tap(Btn.Circle);
            Require(game.Hands.Say("E   Take the helm")==Hands.Sign(Btn.Cross)+"   Take the helm","the prompt follows Use to Cross");
            yield return Tap(Btn.Cross);
            yield return Until(() => game.Seat==Expedition.Station.Helm && !game.ChangingSeat,5,"Cross takes the helm");
            yield return Tap(Btn.Options);
            yield return Tap(Btn.Down);
            yield return Tap(Btn.Cross);
            Require(game.Settings.Physical(Ctx.Foot,Btn.Cross)==Btn.Cross && game.Settings.Physical(Ctx.Foot,Btn.Square)==Btn.Square,
                "one choice restores the buttons");
            menu.OpenPage(SettingsTable.Display);
            yield return Tap(Btn.Circle);
        }

        void HullState(string stage)
        {
            var hull=game.damage;
            var hits=game.Local.Contacts.Latest();
            string last=hits.Length==0 ? "none" : $"{hits[0].What} at {hits[0].Speed:F2} m/s {hits[0].Ago:F2} s ago";
            Debug.Log($"PAD hull {stage} integrity {hull.Integrity:R} legs {hull.LegsIntact} lost {game.Lost} erosion {hull.Erosion:R} last contact {last}");
        }

        IEnumerator Flight()
        {
            Require(!game.EngineOn,"the engines are off");
            yield return Shot("5-helm-parked");
            l2=r2=.1f;
            Send();
            yield return Frames(3);
            for(int i=0;i<4;i++)
            {
                Require(game.Hands.Held(Act.Rise) && game.Hands.Held(Act.Sink) &&
                    !game.Hands.Down(Act.Rise) && !game.Hands.Down(Act.Sink),"steady triggers do not press again");
                yield return null;
            }
            Rest();
            yield return Frames(2);
            yield return Tap(Btn.Left);
            Require(game.EngineOn,"left starts the engines");
            yield return Until(() => game.EngineSpool>=1,20,"the turbines spin up");
            float ground=game.Altitude;
            r2=1;
            Send();
            yield return Until(() => game.Hovering && game.Altitude>ground+160,90,"R2 lifts off and climbs");
            float quick=game.VerticalSpeed;
            r2=.45f;
            Send();
            yield return Frames(60);
            float soft=game.VerticalSpeed;
            Rest();
            Require(soft>.3f && soft<quick*.75f,$"half a trigger climbs at {soft:F1} instead of {quick:F1} m/s");
            // Slow enough to stay over the ground that is known.
            game.SetLimiter(Expedition.LimiterAt(60));
            yield return Tap(Btn.Up);
            yield return Until(() => !game.GearDown,5,"up stows the gear");
            // By degree, both the turn and the way ahead.
            float Swing(float tilt) { right=new(tilt,0); Send(); return game.Attitude.x; }
            float from=Swing(.45f);
            yield return Frames(24);
            float little=Mathf.DeltaAngle(from,game.Attitude.x);
            from=Swing(1);
            yield return Frames(24);
            float much=Mathf.DeltaAngle(from,game.Attitude.x);
            Rest();
            Require(little>.5f && much>little*2,$"the right stick turns {little:F1} degrees at half and {much:F1} at full tilt");
            yield return Frames(30);
            float still=game.Attitude.x;
            yield return Frames(20);
            Require(Mathf.Abs(Mathf.DeltaAngle(still,game.Attitude.x))<.4f,"and the ship stops turning when it is let go of");
            float nose=game.Attitude.y;
            right=new(0,1);
            Send();
            yield return Frames(14);
            Rest();
            Require(game.Attitude.y<nose-2,"up on the stick lifts the nose");
            yield return Frames(20);
            nose=game.Attitude.y;
            game.Settings.padInvertSteer=true;
            right=new(0,1);
            Send();
            yield return Frames(14);
            Rest();
            game.Settings.padInvertSteer=false;
            Require(game.Attitude.y>nose+2,"inverted it lowers it");
            yield return Frames(20);
            float bank=game.Bank;
            Set(Btn.L1,true);
            yield return Frames(12);
            Set(Btn.L1,false);
            float rolled=Mathf.DeltaAngle(bank,game.Bank);
            Set(Btn.R1,true);
            yield return Frames(12);
            Set(Btn.R1,false);
            Require(rolled>2,$"L1 rolls left by {rolled:F0} degrees and R1 back");
            yield return Frames(20);
            Set(Btn.Circle,true);
            yield return Frames(20);
            Set(Btn.Circle,false);
            yield return Until(() => game.Holding && game.PilotSpeed<1.5f,30,"Circle brakes to a stop and holds");
            yield return Tap(Btn.Circle);
            Require(!game.Holding,"a second press lets go");
            left=new(0,.5f);
            Send();
            yield return Frames(150);
            float half=game.PilotSpeed;
            left=new(0,1);
            Send();
            yield return Frames(90);
            float whole=game.PilotSpeed;
            Require(half>2 && whole>half*1.4f,$"half a stick flies {half:F0}, all of it {whole:F0} m/s");
            yield return Tap(Btn.L3);
            Require(game.Boosting,"a press of the stick boosts");
            HullState("boost");
            yield return Frames(20);
            Require(game.Boosting,"and goes on while the stick is pushed");
            yield return Shot("6-boost");
            Rest();
            yield return Frames(3);
            Require(!game.Boosting,"until it is let go of");
            yield return Tap(Btn.Cross);
            Require(game.Cruising,"Cross cruises");
            game.SetLimiter(1);
            left=new(0,-.2f);
            Send();
            yield return Frames(6);
            Require(game.Cruising,"a brush of the stick does not end it");
            Rest();
            // Leaving the chair in flight takes a hold, and shows it.
            yield return Tap(Btn.Triangle);
            Require(game.Seat==Expedition.Station.Helm,"a short press of Triangle does not leave the chair in flight");
            Set(Btn.Triangle,true);
            yield return Frames(3);
            Require(game.Hands.Charging>=0 && game.Hands.Charge is >0 and <1,"the hold is on the screen");
            yield return Until(() => game.Seat==Expedition.Station.Walking,5,"holding it does");
            Set(Btn.Triangle,false);
            yield return Until(() => !game.ChangingSeat,5,"the pilot stands");
            Require(game.Cruising,"the ship flies on");
            yield return Shot("7-walking-in-flight");
            yield return Aim(Chair);
            yield return Tap(Btn.Square);
            yield return Until(() => game.Seat==Expedition.Station.Helm && !game.ChangingSeat,5,"back in the chair");
            bool engine=game.EngineOn;
            yield return Tap(Btn.Left);
            Require(engine && game.EngineOn,"a short press does not cut the engines in flight");
            Require(game.Cruising && Silent(600),"ten minutes of cruise stay silent");
            yield return Tap(Btn.R3);
            Require(game.Exterior,"outside view in flight");
            float heading=game.Attitude.x;
            right=new(1,0);
            Send();
            yield return Frames(12);
            Rest();
            Require(Mathf.Abs(Mathf.DeltaAngle(heading,game.Attitude.x))<2,"the stick turns the camera there, not the ship");
            yield return Shot("8-outside");
            yield return Tap(Btn.R3);
            Set(Btn.Circle,true);
            yield return Frames(4);
            Set(Btn.Circle,false);
            Require(!game.Cruising && game.Holding,"Circle ends the cruise");
        }

        IEnumerator Screens()
        {
            yield return Until(() => game.PilotSpeed<3,60,"the ship stands in the air");
            yield return Tap(Btn.Square);
            yield return Frames(2);
            Require(game.pointer.Free && game.Hands.Context==Ctx.Aim,"Square brings the pointer");
            var marks=new List<Vector2>();
            game.avionics.Marks(game.eyes,marks);
            // Swift has a touch plate at the helm and the porch switch behind the pilot.
            bool swift=game.Hull==ShipType.Swift;
            if(swift) game.systems.Board.Marks(game.eyes,marks);
            Require(marks.Count>(swift?4:12),$"{marks.Count} keys and tabs draw the pointer to them");
            string circuit=swift?"Landing":"Porch";
            bool LightKey(string name) => swift ? name?.StartsWith("Head lamps    ")==true : name=="Porch light";
            bool lit=game.systems.IsOn(circuit);
            Vector2 key=default;
            float best=float.PositiveInfinity;
            foreach(var m in marks) if(LightKey(Named(m)) && (m-game.pointer.Cursor).magnitude<best) { key=m; best=(m-game.pointer.Cursor).magnitude; }
            Require(best<float.PositiveInfinity,"the light switch is in sight");
            for(int i=0;i<300 && (game.pointer.Cursor-key).magnitude>12;i++)
            {
                var way=key-game.pointer.Cursor;
                right=way.normalized*Mathf.Clamp(way.magnitude/260,.24f,1);
                Send();
                yield return Frames(1);
            }
            Rest();
            yield return Frames(20);
            Require(LightKey(game.Target) && (game.pointer.Cursor-key).magnitude<10,"the stick finds the light switch and rests on it");
            yield return Shot("9-screens");
            yield return Tap(Btn.Cross);
            Require(game.systems.IsOn(circuit)!=lit,"Cross presses it");
            yield return Tap(Btn.Square);
            Require(game.systems.IsOn(circuit)==lit && game.pointer.Free,"Square presses it too");
            var before=game.pointer.Cursor;
            yield return Tap(Btn.Left);
            Require(game.pointer.Cursor.x<before.x-4,"the directions jump to the next key");
            // Against the edge the head turns.
            float yaw=game.transform.eulerAngles.y;
            right=new(-1,0);
            Send();
            yield return Until(() => Mathf.Abs(Mathf.DeltaAngle(yaw,game.transform.eulerAngles.y))>8,8,"a push against the edge looks further");
            Rest();
            yield return Tap(Btn.Circle);
            yield return Frames(3);
            Require(!game.pointer.Free && game.Hands.Context==Ctx.Flight,"Circle puts the pointer away");
        }

        string Named(Vector2 pixel) => game.avionics.PointAt(game.eyes.transform.position,game.eyes.ScreenPointToRay(pixel).direction,false,false);

        IEnumerator Choose(Act act)
        {
            yield return Tap(Btn.Down);
            Require(game.Hands.Line==0,"down opens the list");
            int at=game.Hands.Lines.ToList().FindIndex(i => Hands.Rows[i].Act==act);
            Require(at>=0,$"{act} is in the list");
            for(int i=0;i<at;i++) yield return Tap(Btn.Down);
            Require(game.Hands.Line==at,"the directions walk along it");
        }

        IEnumerator Lists()
        {
            game.StopTurn(Quaternion.Euler(6,game.Attitude.x,14));
            yield return Choose(Act.Level);
            yield return Shot("10-list");
            yield return Tap(Btn.Cross);
            yield return Until(() => Mathf.Abs(game.Bank)<1 && !game.Leveling,30,"the list levels the ship");
            float limit=game.Limiter;
            yield return Choose(Act.LimitDown);
            yield return Tap(Btn.Cross);
            yield return Tap(Btn.Cross);
            Require(game.Limiter<limit-.1f && game.Hands.Line>=0,"the speed limit goes down step by step with the list open");
            yield return Tap(Btn.Up);
            for(int i=0;i<5;i++) yield return Tap(Btn.Cross);
            Require(game.Limiter==1,"and up again");
            yield return Tap(Btn.Circle);
            Require(game.Hands.Line<0 && !game.Paused,"Circle closes it and nothing else");
            yield return Choose(Act.Survey);
            yield return Tap(Btn.Cross);
            Require(game.damage.Surveying,"the hull scan stays on from the list");
            yield return Tap(Btn.Circle);
            Require(!game.damage.Surveying,"until Circle");
            // Change over and back before trying the wildlife pulse.
            for(int i=0;i<2;i++)
            {
                yield return Choose(Act.ScanMode);
                yield return Tap(Btn.Cross);
                Require(game.Hands.Line<0 && reached.Contains(Act.ScanMode),"scanner mode from the flight list");
            }
            yield return Choose(Act.Layer);
            yield return Tap(Btn.Cross);
            yield return Choose(Act.Layer);
            yield return Tap(Btn.Cross);
            yield return Choose(Act.Layer);
            yield return Tap(Btn.Cross);
            yield return Keep(Btn.Touch);
            Require(game.Reading,"hold the map button for the Almanac");
            yield return Tap(Btn.Cross);
            Require(game.Book.Page!=null,"open the selected article");
            yield return Tap(Btn.Circle);
            Require(game.Reading && game.Book.Page==null,"back to the index");
            yield return Tap(Btn.Circle);
            Require(!game.Reading,"close the Almanac");
            yield return Choose(Act.Quests);
            yield return Tap(Btn.Cross);
            Require(game.QuestsOpen && !game.Paused,"Quests from More keeps flying");
            var pin=game.QuestPin;
            yield return Tap(Btn.Down);
            yield return Tap(Btn.Cross);
            yield return Tap(Btn.Circle);
            Require(game.QuestsOpen && game.QuestPin==pin,"preview keeps the pin");
            yield return Tap(Btn.Circle);
            Require(!game.QuestsOpen && !game.Paused,"close Quests");
            yield return Choose(Act.News);
            yield return Tap(Btn.Cross);
            yield return Shot("11-news");
            yield return Choose(Act.Chat);
            yield return Tap(Btn.Cross);
            Require(game.Chat.Open && game.Writing,"the chat opens from the list");
            yield return Tap(Btn.Circle);
            Require(!game.Chat.Open && !game.Paused,"Circle closes the chat and nothing else");
            yield return Choose(Act.News);
            yield return Tap(Btn.Cross);
            yield return Choose(Act.Weather);
            yield return Tap(Btn.Cross);
            yield return Frames(6);
            Require(game.weather.DebugPanel.Open,"Creative");
            yield return Tap(Btn.L1);
            float stock=game.Home.Ledger.Stock(game.FreightPeer);
            yield return Tap(Btn.Cross);
            Require(game.Home.Ledger.Stock(game.FreightPeer)>stock,"building stock in Weather and time");
            for(int i=0;i<5;i++) yield return Tap(Btn.Down);
            yield return Tap(Btn.Cross);
            Require(game.weather.DebugPanel.Selected==WeatherPreset.Clear,"weather is chosen there");
            yield return Tap(Btn.Circle);
            Require(!game.weather.DebugPanel.Open && !game.Paused,"and closed");
            yield return Choose(Act.Window);
            yield return Tap(Btn.Cross);
            Require(game.Paused,"back to a window opens the menu");
            // Back to a window restores the desktop's saved size. Keep the rest
            // of the route at the same size as the editor's Game View.
            if(FlightSettings.Desktop)
            {
                PictureOptions.Window(new(1920,1080));
                for(int i=0;i<Rate*5 && !TestSize;i++) yield return null;
                if(!TestSize) throw new InvalidOperationException($"Could not restore the controller window, got {Screen.width}x{Screen.height}, fullscreen {Screen.fullScreen}");
            }
            yield return Tap(Btn.Circle);
            Require(!game.Paused,"Circle resumes");
            int shots=Snapshots.Next(Path.Combine(Output,"profile","Shots"));
            yield return Tap(Btn.Create);
            yield return Until(() => Snapshots.Next(Path.Combine(Output,"profile","Shots"))>shots,10,"Create takes a numbered picture");
        }

        static bool TestSize => Screen.width==1920 && Screen.height==1080 && !Screen.fullScreen;

        IEnumerator Land()
        {
            yield return Tap(Btn.Up);
            yield return Until(() => game.GearDown,10,"up lowers the gear");
            yield return Frames(90);
            void BrakeState(string stage)
            {
                var local=game.Local;
                Debug.Log($"PAD Circle {stage} clear {local.Clearance:F2} velocity {local.Velocity:F2} holding {game.Holding}");
            }
            // The clearing reserves a lane along the parked heading. A heading left
            // over from cruise can swing the hull into basalt beside the lane.
            game.StopTurn(clearing.Pose);
            game.Local.ManualEntry(clearing.Latitude,clearing.Longitude,clearing.Deck+24,Vector3.zero);
            HullState("descent");
            // Coast between squeezes. A held trigger keeps driving down to impact.
            float felt=0;
            bool Descend(float clearance,float speed)
            {
                felt=Mathf.Max(felt,game.Hands.Motors.x);
                if(!game.Hovering || game.Local.Clearance<clearance) return true;
                if(l2==0 && game.VerticalSpeed>-.7f*speed) Set(Btn.L2,true);
                else if(l2>0 && game.VerticalSpeed<=-speed) Set(Btn.L2,false);
                return false;
            }
            // Leave room for Circle to arrest the fast descent.
            yield return Until(() => Descend(8,10),200,"L2 brings the ship close to the ground");
            Rest();
            BrakeState("press");
            yield return Tap(Btn.Circle);
            BrakeState("release");
            yield return Until(() => game.Hovering && game.Holding && game.PilotSpeed<.5f,10,"Circle arrests the descent above the ground");
            BrakeState("result");
            HullState("braked");
            // At cruise height the ground can be beyond the life detector's reach.
            // Use the hold above the clearing while the helm is still in flight.
            yield return Choose(Act.Pulse);
            yield return Tap(Btn.Cross);
            Require(game.avionics.LifeMap && !game.avionics.OreMode,"life map on the helm");
            Require(game.avionics.GroundSeen,"life scan shows the ground grid within range");
            // Braking stops the ship wherever the wind carried her. Start the
            // final half metre at rest directly over the surveyed parking spot.
            game.StopTurn(clearing.Pose);
            game.Local.ManualEntry(clearing.Latitude,clearing.Longitude,clearing.Deck+.5f,Vector3.zero);
            // Ground contact can reach the hull before the feet. Leave room
            // below the 2 m/s damage threshold for drift and trigger overshoot.
            yield return Until(() => Descend(0,.6f),30,"short L2 taps set the ship down");
            Rest();
            // Solid contact can end hover in the same frame. LateUpdate sends that frame's knock.
            yield return null;
            felt=Mathf.Max(felt,game.Hands.Motors.x);
            HullState("touchdown");
            double east=game.Local.Latitude*OceanWorld.Radius-clearing.East;
            double north=ImpactField.Wrap(clearing.World,game.Local.Longitude*OceanWorld.Radius-clearing.North);
            double offset=Math.Sqrt(east*east+north*north);
            Require(!game.Hovering && offset<1,$"landed inside the clearing, {offset:F2} m from the parked spot");
            Require(felt<=.15f,$"a good landing is at most a light tap in the hands at {felt:F2}");
            Require(!game.Lost && game.damage.LegsIntact==4 && game.damage.Integrity==100,"without a scratch");
            yield return Tap(Btn.Left);
            Require(!game.EngineOn,"on the ground a press is enough to stop the engines");
            // A rock beside her keeps ramp and steps shut, as it should.
            Settle();
            yield return Frames(10);
            yield return Until(() => game.weather.Ground is var ground && ground.ready==ground.all,30,"the ground at the clearing stands");
            yield return Tap(Btn.Triangle);
            yield return Until(() => game.Seat==Expedition.Station.Walking && !game.ChangingSeat,5,"and to leave the chair");
            if(!game.steps.Laddered)
            {
                for(int i=game.steps.Requested?0:1;i<2;i++)
                {
                    yield return Choose(Act.Steps);
                    yield return Tap(Btn.Cross);
                    yield return Frames(20);
                }
                yield return Until(() => game.steps.Requested && game.steps.CanOpen,20,"the list lowers the steps");
            }
            yield return HelmDoor();
            var landing=game.Hull.Side.Landing;
            yield return Walk(0,landing.z);
            yield return Walk(landing.x,landing.z);
            yield return Aim(game.steps.HatchBounds.center);
            Require(game.OpenHatchOffered,"the hatch is in reach");
            yield return Tap(Btn.Square);
            yield return Until(() => game.HatchAperture==1,5,"Square opens the hatch");
            if(game.steps.Laddered)
                yield return Until(() => game.steps.Deployment==1,5,"the ladder drops with the hatch on the ground");
            yield return Walk(game.steps.RampTip.x+1.5f,landing.z);
            // Walk checks horizontal distance. The ground can drop away past the last tread.
            yield return Until(() => game.Outside && game.Feet.Grounded,5,"the player walks out on to the ground");
        }

        IEnumerator Map()
        {
            yield return Tap(Btn.Touch);
            Require(game.Map.Open && game.Hands.Context==Ctx.Map,"the touchpad opens the map");
            yield return Frames(4);
            Require((game.Hands.Point-game.Map.HerePixel(game)).magnitude<6,"the pointer starts where the player stands");
            yield return Shot("12-map");
            yield return Tap(Btn.Triangle);
            yield return Frames(4);
            Require(game.Map.Naming && game.Map.SurfacePinCount(OceanWorld.World)==1,"Triangle marks the spot");
            yield return Shot("13-name");
            string named=game.Map.Draft;
            yield return Tap(Btn.Cross);
            Require(!game.Map.Naming && game.Map.PinName(OceanWorld.World,0)==named && named.Length>0,$"Cross keeps the name \"{named}\"");
            float zoom=game.Map.Zoom;
            r2=1;
            yield return Push(() => game.Map.Zoom>zoom*1.1f,"R2 comes closer");
            l2=1;
            yield return Push(() => game.Map.Zoom<=zoom,"L2 goes back out");
            // Far enough that Square there means new ground. Near the player it
            // names the place that is already marked.
            var ground=new Vector2(Screen.width*.45f,Screen.height*.5f);
            var here=game.Map.HerePixel(game);
            right=new(1,.4f);
            yield return Push(() => (game.Map.HerePixel(game)-here).magnitude>20 && (game.Map.HerePixel(game)-ground).magnitude>60,"the right stick turns the globe");
            var at=game.Hands.Point;
            left=new(.8f,.6f);
            yield return Push(() => (game.Hands.Point-at).magnitude>30,"the left stick moves the pointer");
            game.Hands.Put(ground);
            yield return Frames(2);
            int pins=game.Map.SurfacePinCount(OceanWorld.World);
            yield return Tap(Btn.Square);
            yield return Frames(3);
            Require(game.Map.Naming && game.Map.SurfacePinCount(OceanWorld.World)==pins+1,"Square names the place under the pointer");
            yield return Tap(Btn.Circle);
            Require(!game.Map.Naming && game.Map.Open && game.Map.SurfacePinCount(OceanWorld.World)==pins,"Circle takes it away again and leaves the map open");
            yield return Frames(2);
            yield return Tap(Btn.Square);
            yield return Frames(3);
            yield return Tap(Btn.Square);
            Require(!game.Map.Naming && game.Map.SurfacePinCount(OceanWorld.World)==pins+1,"a second Square saves it");
            yield return Tap(Btn.R1);
            yield return Tap(Btn.L1);
            yield return Tap(Btn.Touch);
            Require(!game.Map.Open,"the touchpad closes the map");
            yield return Choose(Act.Mark);
            yield return Tap(Btn.Cross);
            Require(game.Map.SurfacePinCount(OceanWorld.World)>=pins+1,"a spot is marked from the list");
        }

        // From orbit, because the climb is a minute of nothing.
        IEnumerator Warp()
        {
            var stood=game.transform.position;
            var parked=(game.Local.Latitude,game.Local.Longitude);
            Seat(Expedition.Station.Helm);
            yield return Frames(4);
            yield return Tap(Btn.Left);
            yield return Until(() => game.EngineSpool>=1,20,"engines on again");
            typeof(Expedition).GetProperty("Path").SetValue(game,new Orbit());
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,true);
            Require(game.SealDoors(),"doors shut for space");
            yield return Until(() => !game.DoorOpen,20,"sealed");
            yield return Choose(Act.Time);
            yield return Tap(Btn.Cross);
            Require(game.Warp==30,"time runs from the list");
            yield return Choose(Act.Time);
            yield return Tap(Btn.Cross);
            Require(game.Warp==1,"and stops");
            yield return Tap(Btn.Touch);
            yield return Frames(4);
            int home=game.Map.SelectedWorld;
            yield return Tap(Btn.R1);
            if(game.Map.SelectedWorld==OceanWorld.World) yield return Tap(Btn.R1);
            Require(game.Map.SelectedWorld!=home || home!=OceanWorld.World,"R1 chooses the next world");
            game.Hands.Put(game.Map.WaypointButton.center);
            yield return Frames(3);
            yield return Shot("14-system-map");
            yield return Tap(Btn.Cross);
            Require(game.Route.DestinationSet,"Cross sets the waypoint");
            yield return Tap(Btn.Circle);
            Require(game.Map.Open && game.Route.DestinationSet && game.Route.TargetWorld==game.Map.SelectedWorld,
                "Circle dismisses the world card and keeps the waypoint");
            yield return Tap(Btn.Circle);
            Require(!game.Map.Open && game.Hands.Context==Ctx.Flight,"Circle returns to flight controls at the helm");
            yield return Tap(Btn.Right);
            Require(!game.Route.Assisting && !game.Route.Active,"a short press does not warp");
            // Looking the other way, so that aligning takes a while. With the
            // stick still tilted, as it is when somebody flies.
            game.StopTurn(Quaternion.LookRotation(-game.Route.Target));
            left=new(0,.8f);
            right=new(.5f,0);
            Send();
            yield return Frames(3);
            yield return Keep(Btn.Right);
            Require(game.Route.Assisting || game.Route.Active,"holding right aligns for the warp");
            yield return Frames(10);
            Require(game.Route.Assisting || game.Route.Active,"and a stick that was tilted before does not cancel it");
            yield return Shot("15-align");
            Rest();
            yield return Frames(4);
            Require(game.Route.Assisting,"still aligning");
            yield return Tap(Btn.Right);
            Require(!game.Route.Assisting && !game.Route.Active,"a press cancels the approach");
            // A slow machine has turned her most of the way by now.
            game.StopTurn(Quaternion.LookRotation(-game.Route.Target));
            yield return Keep(Btn.Right);
            Require(game.Route.Assisting,"asked for once more");
            left=new(0,1);
            Send();
            yield return Frames(4);
            Rest();
            Require(!game.Route.Assisting,"a firm push of the stick cancels it as well");
            game.Route.ClearDestination();
            game.Route.LeaveOrbit();
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
            Settle();
            yield return Frames(10);
            game.UnlockDoors();
            if(game.EngineOn) yield return Tap(Btn.Left);
            Seat(Expedition.Station.Walking);
            yield return Until(() => !game.ChangingSeat,5,"on foot again");
        }

        // The hand flown landing ends somewhere else every time. What follows
        // needs the same ground in every run.
        LandingSite clearing;
        void Settle()
        {
            game.Local.Park(clearing);
            game.StopTurn(clearing.Pose);
        }

        void Seat(Expedition.Station seat) => typeof(Expedition).GetMethod("SetStation",Any).Invoke(game,new object[]{seat});

        IEnumerator Pack()
        {
            game.Pack.Store.Add(Inventory.Tool.Foam,5);
            yield return Tap(Btn.Up);
            yield return Frames(6);
            Require(game.Pack.Open && game.Hands.Context==Ctx.Pack,"up opens the inventory");
            yield return Shot("16-inventory");
            int slot=game.Pack.Hover;
            var box=game.Pack.ScreenSlot(Mathf.Max(0,slot));
            Require(slot>=0 && (box.center-game.Pack.Pointer).magnitude<1,"something in it is chosen, right in its middle");
            yield return Tap(Btn.Right);
            Require(game.Pack.Hover!=slot,"the directions choose the next slot");
            yield return FindGrip();
            int from=game.Pack.Hover;
            Require(game.Pack.At(from).Item==Inventory.Tool.Grip,"the multi-tool");
            yield return Tap(Btn.Square);
            Require(game.Pack.Dragging==from,"Square picks it up");
            // The field suit has only four open pockets in the row above the belt.
            yield return Tap(Btn.Left);
            int to=game.Pack.Hover;
            yield return Tap(Btn.Square);
            Require(game.Pack.At(to).Item==Inventory.Tool.Grip && game.Pack.At(from).Item==Inventory.Tool.Foam,"Square swaps the multi-tool with foam");
            yield return Tap(Btn.Square);
            yield return Tap(Btn.Right);
            yield return Tap(Btn.Square);
            Require(game.Pack.At(from).Item==Inventory.Tool.Grip && game.Pack.At(to).Item==Inventory.Tool.Foam,"both back in their belt slots");
            yield return Tap(Btn.Triangle);
            yield return Tap(Btn.Square);
            if(game.Pack.Dragging>=0) yield return Tap(Btn.Circle);
            yield return Tap(Btn.L2);
            yield return Tap(Btn.R2);
            Require(game.Pack.Open && game.Pack.Dragging<0,"Circle puts back what is in hand first");
            yield return Tap(Btn.Circle);
            Require(!game.Pack.Open && !game.Paused,"then it closes the inventory");
            yield return Tap(Btn.Up);
            yield return Frames(4);
            yield return FindGrip();
            yield return Tap(Btn.Cross);
            Require(!game.Pack.Open && game.Pack.Held==Inventory.Tool.Grip,"Cross takes the multi-tool in hand and closes the inventory");
            var seen=new HashSet<Inventory.Tool>();
            string next=Hands.Sign(game.Settings.Physical(Ctx.Foot,Btn.R1)).ToString(), pack=Hands.Sign(game.Settings.Physical(Ctx.Foot,Btn.Up)).ToString();
            for(int i=0;i<Inventory.BeltSize+1;i++)
            {
                string button=game.BeltButton(game.BeltTool(Inventory.Tool.Kit));
                bool builder=game.Hands.Context==Ctx.Build, had=game.Pack.Held==Inventory.Tool.Kit;
                yield return StepTool(Btn.R1);
                seen.Add(game.Pack.Held);
                Require((button==next)==(!builder && !had && game.Pack.Held==Inventory.Tool.Kit) && (!builder || button==pack),
                    $"the quest names R1 only when one press takes the building, now {game.Pack.Held}");
            }
            Require(seen.Contains(Inventory.Tool.Kit),"R1 passes the building");
            Require(seen.Contains(Inventory.Tool.Builder) && seen.Contains(Inventory.Tool.None) && seen.Contains(Inventory.Tool.Grip) && !seen.Contains(Inventory.Tool.Cartridge),"R1 goes through the tools and empty hands: "+string.Join(", ",seen));
            yield return SelectMode(GripMode.Scan,Vector2.right);
            Set(Btn.L2,true);
            yield return Frames(6);
            Require(game.Pack.Scanner.Aiming,"L2 aims the scanner");
            Set(Btn.L2,false);
            yield return Hold(Inventory.Tool.None,Btn.L1);
            yield return Hold(Inventory.Tool.Foam,Btn.L1);
            Require(game.Pack.Held==Inventory.Tool.Foam,"L1 draws the foam gun from the belt");
            yield return Choose(Act.FoamColour);
            yield return Tap(Btn.Cross);
            Require(game.Hands.Line<0 && reached.Contains(Act.FoamColour),"foam colour from the tool list");
            yield return Hold(Inventory.Tool.None,Btn.R1);
            // Loose ends on foot that the walk did not need.
            yield return Tap(Btn.R2);

            // Drop the foam gun on clear ground after trying it on the belt.
            Stand(new Vector3(20,0,20));
            yield return Until(()=>game.Outside && game.Feet.Grounded,5,"on open ground to drop the foam gun");
            yield return Tap(Btn.Up);
            yield return Frames(6);
            yield return FindGrip();
            yield return Tap(Btn.Left);
            Require(game.Pack.Hover==to && game.Pack.At(to).Item==Inventory.Tool.Foam,"foam gun selected for drop");
            yield return Tap(Btn.R3);
            Require(game.Pack.At(to).Empty && game.SavePiles().Any(p=>p.First.Item==Inventory.Tool.Foam),
                "R3 drops the foam gun on the ground");
            yield return Tap(Btn.Circle);
        }

        IEnumerator FindGrip()
        {
            int grip=game.BeltTool(Inventory.Tool.Grip);
            for(int i=0;i<Inventory.SlotCount && game.Pack.Hover!=grip;i++)
                yield return Tap(game.Pack.Hover>=Inventory.BeltSize?Btn.Down:game.Pack.Hover>grip?Btn.Left:Btn.Right);
        }

        IEnumerator SelectMode(GripMode mode,Vector2 direction,bool triggers=false)
        {
            Set(Btn.Down,true);
            yield return Until(()=>game.Hands.ToolRing,3,"choose "+mode);
            right=direction;
            if(triggers) l2=r2=1;
            Send();
            yield return Frames(2);
            Set(Btn.Down,false);
            yield return Frames(1);
            right=default;
            Send();
            yield return Frames(2);
            Require(game.Pack.Held==Inventory.Tool.Grip && game.Pack.Mode==mode,"multi-tool in "+mode);
        }

        // Only build mode borrows the bumpers. Aboard ship Circle crouches even with the Builder held.
        IEnumerator StepTool(Btn step) => Tap(game.Hands.Context==Ctx.Build?Btn.Circle:step);

        IEnumerator Hold(Inventory.Tool tool,Btn step)
        {
            for(int i=0;i<=Inventory.BeltSize && game.Pack.Held!=tool;i++)
                yield return StepTool(step);
        }

        IEnumerator Trike()
        {
            var trike=game.Trike;
            Place(trike.Root.position+new Vector3(trike.Root.position.x>0?-1.2f:1.2f,.05f,0));
            yield return Frames(10);
            yield return Aim(trike.Root.position+Vector3.up*.67f);
            Require(game.Prompt.Contains(trike.Spec.Verb),"the trike is in reach");
            trike.RestoreCharge(CargoTrike.BatteryKWh*.8f);
            yield return Tap(Btn.Right);
            Require(reached.Contains(Act.Service) && trike.Servicing,"right connects its charger");
            yield return Tap(Btn.Right);
            Require(!trike.Servicing,"and takes it off");
            yield return Tap(Btn.Triangle);
            yield return Frames(4);
            Require(trike.Riding,"Triangle mounts it");
            yield return Tap(Btn.Left);
            Require(trike.Powered,"left starts the motor");
            yield return Tap(Btn.Up);
            Require(trike.Headlamp,"up switches the lamp");
            yield return Shot("17-trike");
            float Drive(float r,float l) { r2=r; l2=l; Send(); return trike.Speed; }
            Drive(.4f,0);
            yield return Frames(5);
            float easy=Mathf.Abs(trike.Throttle);
            Drive(1,0);
            yield return Frames(3);
            Require(easy is >.1f and <.7f && trike.Throttle>.95f && trike.Speed>0,$"R2 drives by degree, {easy:F2} of the throttle");
            left=new(.5f,0);
            Send();
            yield return Frames(3);
            float steer=trike.Steer;
            Set(Btn.Circle,true);
            r2=0;
            left=Vector2.zero;
            Send();
            yield return Until(() => Mathf.Abs(trike.Speed)<.05f,10,"Circle brakes");
            Set(Btn.Circle,false);
            Require(steer>1,"the left stick steers");
            Drive(0,.6f);
            yield return Frames(4);
            Require(trike.Throttle<-.2f,"L2 backs up");
            Set(Btn.L2,false);
            Set(Btn.Circle,true);
            yield return Until(() => Mathf.Abs(trike.Speed)<.05f,10,"stopped");
            Set(Btn.Circle,false);
            yield return Tap(Btn.L1);
            yield return Tap(Btn.L1);
            yield return Tap(Btn.Right);
            Set(Btn.R1,true);
            yield return Frames(6);
            Set(Btn.R1,false);
            yield return Frames(10);
            bool lamp=trike.Headlamp;
            yield return Tap(Btn.Square);
            yield return Frames(2);
            Require(game.pointer.Free && game.Hands.Context==Ctx.Dash,"Square brings the pointer to the display");
            for(int i=0;i<4 && !game.pointer.Hot;i++) yield return Tap(Btn.Down);
            Require(game.pointer.Hot,"the directions find a key on it");
            yield return Tap(Btn.Cross);
            Require(trike.Headlamp!=lamp || !trike.Powered,"Cross presses it");
            yield return Tap(Btn.Circle);
            yield return Frames(2);
            Require(!game.pointer.Free,"Circle puts it away");
            yield return Tap(Btn.R3);
            Require(game.Behind,"the right stick looks at the trike from behind");
            float trail=game.Settings.trail;
            yield return Tap(Btn.Square);
            Require(game.Settings.trail!=trail,"Square moves that camera");
            yield return Tap(Btn.R3);
            Require(!game.Behind,"and the right stick goes back to the saddle");
            yield return Tap(Btn.Triangle);
            yield return Until(() => !trike.Riding,5,"Triangle gets off");
        }

        void Place(Vector3 feet)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=feet;
            motor.enabled=true;
            Physics.SyncTransforms();
        }

        static readonly MethodInfo Overturn=typeof(Vehicle).GetMethod("Overturn",Any);

        // Out on the grass: drive, roll over, climb out, heave it back, strap a
        // case to it and have the winch fetch it from the ramp switch.
        IEnumerator Drover()
        {
            Settle();
            yield return Frames(10);
            yield return Until(() => game.weather.Ground is var ground && ground.ready==ground.all,30,"the clearing stands again");
            var rover=game.Drover;
            bool parked=false;
            for(int i=0;i<60 && !parked;i++)
            {
                float a=i*2.399963f, r=24+i;
                parked=rover.Park(new Vector3(Mathf.Sin(a)*r,0,Mathf.Cos(a)*r),90);
            }
            Require(parked,"the Drover stands on level ground");
            if(!parked) yield break;
            rover.RestoreCharge(Vehicle.BatteryKWh*.8f);
            // To the side of the seat, wherever the ground lies.
            void Beside() => Stand(rover.Root.position-rover.Root.right*(.5f*rover.Spec.Shape.Size.x+.9f));
            Vector3 Middle() => rover.Root.TransformPoint(rover.Spec.Shape.Center);
            Beside();
            yield return Frames(20);
            yield return Aim(Middle());
            Require(game.Prompt.Contains(rover.Spec.Verb) && game.Hands.Say(game.Prompt).Contains(Hands.Sign(Btn.Triangle)),"Triangle offers the Drover");
            yield return Tap(Btn.Triangle);
            yield return Frames(4);
            Require(rover.Riding && game.Hands.Context==Ctx.Trike,"and takes its seat");
            yield return Tap(Btn.Left);
            yield return Tap(Btn.Up);
            Require(rover.Powered && rover.Headlamp,"motor and work lamps have the buttons of the trike");
            yield return Frames(4);
            yield return Shot("17b-drover");
            r2=1;
            Send();
            yield return Frames(30);
            float fast=rover.Speed;
            r2=0;
            Set(Btn.Circle,true);
            yield return Until(() => Mathf.Abs(rover.Speed)<.05f,10,"Circle brakes it");
            Set(Btn.Circle,false);
            Require(fast>.8f,$"R2 drives it at {fast:F1} m/s");
            // On its side, as after a corner taken too fast.
            Overturn.Invoke(rover,null);
            rover.Root.SetPositionAndRotation(rover.Root.position+Vector3.up*1.4f,rover.Root.rotation*Quaternion.Euler(0,0,95));
            Physics.SyncTransforms();
            yield return Until(() => rover.Resting,30,"it lies on its side");
            yield return Frames(4);
            Require((game.Target??"").Contains("Climb out") && game.Hands.Say(game.Target).Contains(Hands.Sign(Btn.Triangle)),"the driver is told how to climb out");
            yield return Tap(Btn.Triangle);
            yield return Until(() => !rover.Riding && game.Seat==Expedition.Station.Walking,5,"Triangle climbs out");
            Beside();
            yield return Frames(20);
            yield return Aim(rover.Root.TransformPoint(0,.5f,0));
            Require(game.Toppled && game.Hands.Say(game.Prompt).StartsWith("Hold "+Hands.Sign(Btn.Triangle)),"it asks for a hold: "+Hands.Print(game.Prompt));
            yield return Shot("17c-rolled");
            yield return Tap(Btn.Triangle);
            yield return Frames(10);
            Require(rover.Resting,"a short press does not heave");
            yield return Keep(Btn.Triangle);
            yield return Until(() => !rover.Loose,20,"holding Triangle rights it");
            // One case, down and up again.
            var slots=(Shipment[])typeof(CourierManifest).GetField("slots",Any).GetValue(game.Manifest);
            var kept=slots[0];
            slots[0]=Shipment.EmptyBox();
            (slots[0].Stage,slots[0].Carrier)=(FreightStage.Carried,game.FreightPeer);
            Beside();
            yield return Frames(20);
            yield return Aim(rover.Frame.Mounts[0].position);
            Require(game.Prompt.Contains("Strap down") && game.Hands.Say(game.Prompt).StartsWith(Hands.Sign(Btn.Square).ToString()),"Square offers to strap a case down");
            yield return Tap(Btn.Square);
            yield return Frames(4);
            Require(slots[0].Stage==FreightStage.Strapped,"it is on the bed");
            yield return Aim(rover.Frame.Mounts[slots[0].Bed%VehicleBed.Receivers].position);
            Require(game.Prompt.Contains("Unstrap"),"and is offered again");
            yield return Tap(Btn.Square);
            yield return Frames(4);
            Require(slots[0].Stage==FreightStage.Carried,"Square takes it off");
            slots[0]=kept;
            yield return Frames(4);
            // Home by the winch.
            typeof(Expedition).GetProperty("RampRequested").SetValue(game,true);
            yield return Until(() => game.CargoRamp.Open,30,"the ramp is down");
            Place(new Vector3(1.2f,.09f,-7.15f));
            yield return Frames(10);
            var inside=game.Model.Rig.Plan.Door("Ramp").panels.OrderByDescending(p=>p.position.z).First();
            yield return Aim(inside.position);
            Require(game.Prompt.Contains("Winch") && game.Hands.Say(game.Prompt).Contains(Hands.Sign(Btn.Right)),"right offers the winch: "+Hands.Print(game.Prompt));
            yield return Tap(Btn.Right);
            yield return Frames(4);
            Require(rover.Inside,"right winches the Drover home");
            yield return Tap(Btn.Square);
            yield return Until(() => !game.RampRequested && !game.CargoRamp.Moving,30,"Square shuts the ramp");
        }

        void Orbiting(bool on)
        {
            if(on) typeof(Expedition).GetProperty("Path").SetValue(game,new Orbit(.4,.2,OceanWorld.World));
            else { game.Route.ClearDestination(); game.Route.LeaveOrbit(); }
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,on);
            if(on) return;
            Settle();
        }

        // One trip out of the hatch and back, everything by thumb.
        IEnumerator Outing()
        {
            yield return Hold(Inventory.Tool.None,Btn.L1);
            if(game.Hull==ShipType.Swift)
            {
                Place(new Vector3(-.2f,.05f,-2.75f));
                // Place moves the controller, but Grounded still describes the previous spot
                // until Footing moves again. ChangeInto needs both feet on the deck.
                yield return Frames(2);
                yield return Until(() => !game.Outside && game.Feet.Grounded,5,"in Swift's cabin");
                int lies=System.Array.FindIndex(game.Stores.Slots,s=>s.Item==Inventory.Tool.CabinSuit);
                Require(lies>=0 && game.ChangeInto(game.Stores,lies,true) && game.Outfit==Outfit.Cabin,
                    $"the cabin suit comes out of the hold, slot {lies}, grounded {game.Feet.Grounded}");
            }
            game.SpendAir(game.SuitSeconds*.5);
            yield return Frames(2);
            float airBefore=game.Air;
            double reserve=game.Pack.Reserve;
            yield return Choose(Act.Refill);
            yield return Tap(Btn.Cross);
            Require(game.Air>airBefore+20 && game.Pack.Reserve<reserve,"a spare bottle fills the suit from the list");
            yield return Frames(50);

            var landing=game.Hull.Side.Landing;
            Place(new Vector3(0,.05f,landing.z));
            Orbiting(true);
            game.SealDoors();
            yield return Until(() => !game.DoorOpen && !game.Venting,40,"sealed in orbit");
            yield return Walk(landing.x,landing.z);
            yield return Aim(game.steps.HatchBounds.center);
            Require(game.Prompt.Contains("Open the side door") && game.Prompt.Contains("The air goes out"),"the hatch opens to space and says what it costs, "+game.Prompt);
            yield return Tap(Btn.Square);
            // The cabin suit can trigger a warning. Once venting starts another tap would force the door.
            yield return Until(() => game.Forewarned || game.Venting,5,"Square warns about the suit or starts venting");
            if(game.Forewarned && !game.Venting)
            {
                Require(!game.HatchRequested && game.Message.Contains("again to open"),"the door waits for confirmation, "+game.Message);
                yield return Tap(Btn.Square);
            }
            yield return Until(() => game.Venting && !game.HatchRequested,5,"Square lets the air out before the hatch moves");
            Require(game.Hands.Say("Opening with air inside. Hold Ctrl to brace.").Contains($"Hold {Hands.Sign(Btn.Circle)} to brace"),"the hint names the button to brace with");
            yield return Tap(Btn.Circle);
            yield return Frames(12);
            Require(game.Feet.Crouched,"Circle braces while the air goes out");
            yield return Until(() => game.HatchAperture>.99f && (game.steps.Laddered ? game.steps.Stowed : game.steps.Deployment==1),60,"the hatch is open for a spacewalk");
            yield return Tap(Btn.Circle);
            yield return Frames(12);
            var walk=game.Walk;
            var sill=game.Hull.Side.Sill;
            yield return Walk(sill.x,sill.z);
            Require(walk.State==Spacewalk.Phase.Clipped && walk.Holds(Lifeline.Rail.Hatch) && game.CrewOutside,"the line is on and the pilot outside");
            // Show the spacewalk greeting again for the picture.
            var greetings=(HashSet<Ctx>)typeof(Instruments).GetField("greetings",Any).GetValue(game.GetComponent<Instruments>());
            greetings.Remove(Ctx.Space);
            yield return Aim(game.eyes.transform.position+new Vector3(1,.35f,.2f));
            yield return Tap(Btn.Cross);
            yield return Until(() => walk.State==Spacewalk.Phase.Adrift,5,"Cross pushes off");
            Require(game.Hands.Context==Ctx.Space,"adrift the buttons are those of a spacewalk");
            string help=game.Hands.Say("Hold F   Haul in        W A S D   Gas        Shift   Brake        R   Level");
            Require(help==$"Hold {Hands.Sign(Btn.L2)}   Haul in        {Hands.Sign(Btn.LS)}   Gas        {Hands.Sign(Btn.Circle)}   Brake        {Hands.Sign(Btn.Triangle)}   Level","the hints outside name them: "+Hands.Print(help));
            yield return Frames(20);
            yield return Shot("26-spacewalk");
            Set(Btn.Circle,true);
            yield return Until(() => walk.Velocity.magnitude<.06f,20,"Circle brakes with gas");
            Set(Btn.Circle,false);
            var view=walk.View;
            right=new(.6f,0);
            Send();
            yield return Frames(12);
            Rest();
            Require(Quaternion.Angle(view,walk.View)>8,"the right stick looks about");
            // By degree, forwards and to the side, then up and down.
            float Along(Vector3 way) => Vector3.Dot(walk.Velocity,walk.View*way);
            float before=Along(Vector3.forward), thrust=walk.Thrust, air=game.SuitSeconds;
            left=new(0,.5f);
            Send();
            yield return Frames(20);
            Rest();
            float gentle=Along(Vector3.forward)-before;
            before=Along(Vector3.forward);
            left=new(0,1);
            Send();
            yield return Frames(20);
            Rest();
            float hard=Along(Vector3.forward)-before;
            Require(gentle>.04f && hard>gentle*1.5f && walk.Thrust>thrust && game.SuitSeconds<air-(walk.Thrust-thrust)*Spacewalk.Breath*.9f,$"the left stick fires the jets by degree, {gentle:F2} and {hard:F2} m/s");
            before=Along(Vector3.up);
            Set(Btn.Square,true);
            yield return Frames(20);
            Set(Btn.Square,false);
            Require(Along(Vector3.up)<before-.1f,"Square goes down");
            before=Along(Vector3.up);
            Set(Btn.Cross,true);
            yield return Frames(20);
            Set(Btn.Cross,false);
            Require(Along(Vector3.up)>before+.1f,"Cross goes up");
            var up=walk.View*Vector3.up;
            Set(Btn.L1,true);
            yield return Frames(30);
            Set(Btn.L1,false);
            yield return Frames(20);
            Require(Vector3.Angle(up,walk.View*Vector3.up)>10 && !walk.Level,"L1 rolls");
            Set(Btn.R1,true);
            yield return Frames(10);
            Set(Btn.R1,false);
            yield return Frames(20);
            yield return Tap(Btn.Triangle);
            yield return Until(() => walk.Level,20,"Triangle levels with the ship");
            yield return HullScan(false);
            float wide=game.eyes.fieldOfView;
            Set(Btn.Right,true);
            yield return Frames(20);
            Require(game.eyes.fieldOfView<wide*.7f,"right looks closely");
            Set(Btn.Right,false);
            yield return Frames(20);
            Set(Btn.Circle,true);
            yield return Until(() => walk.Velocity.magnitude<.06f,20,"at rest again");
            Set(Btn.Circle,false);
            yield return Choose(Act.SendOff);
            reached.Remove(Act.SendOff);
            yield return Tap(Btn.Cross);
            // With the engine off the refusal is a sound. Only a powered ship asks for confirmation.
            Require(reached.Contains(Act.SendOff) && game.Hands.Line<0 && !walk.Left &&
                (!game.Powered || game.Message.Contains("The ship leaves without you")),
                "Send from the list leaves the line attached on the first press, "+game.Message);
            yield return Frames(50);
            yield return Tap(Btn.Options);
            yield return Frames(6);
            Require(game.Paused,"Options pauses outside");
            yield return Shot("27-spacewalk-page");
            yield return Tap(Btn.Circle);
            // Back to the hull beside the hatch, to climb along it.
            typeof(Spacewalk).GetField("at",Any).SetValue(walk,game.Hull.Side.Doorway+new Vector3(-.2f,.32f,game.Hull==ShipType.Swift ? -1.5f : -2.5f));
            walk.Shove(Vector3.zero);
            yield return Frames(3);
            yield return Until(() => { var hull=walk.Position+Vector3.left; var error=(Vector2)(Quaternion.Inverse(walk.View)*(hull-game.eyes.transform.position).normalized); right=Tilt(error*50); Send(); return error.magnitude<.12f; },20,"the pilot faces the hull");
            Rest();
            if(!walk.Within) { left=new(0,.6f); Send(); yield return Until(() => walk.Within,15,"and drifts to it"); Rest(); }
            Set(Btn.R2,true);
            yield return Until(() => walk.Gripping && walk.Velocity.magnitude<.1f,10,"R2 holds on to the hull");
            var held=walk.Position;
            left=new(0,1);
            Send();
            yield return Frames(45);
            Require(walk.Gripping && (walk.Position-held).magnitude>.25f,$"the left stick climbs {(walk.Position-held).magnitude:F2} m along it");
            yield return Shot("28-climbing");
            left=Vector2.zero;
            Send();
            Set(Btn.Cross,true);
            Set(Btn.R2,false);
            yield return Frames(3);
            Set(Btn.Cross,false);
            Require(!walk.Gripping && walk.Velocity.magnitude>.8f,"Cross pushes off from the hull");
            yield return Frames(20);
            Set(Btn.L2,true);
            yield return Frames(4);
            Require(walk.Hauling,"L2 hauls in along the line");
            game.SetHabit(ShipAir.Control.Hatch,true);
            yield return Until(() => !walk.Floating && !game.Outside,90,"all the way back on to the deck");
            Rest();
            yield return Frames(2);
            Require(game.Recovery==0 && game.Hands.Context==Ctx.Foot,"without a rescue, and on foot again");
            yield return Until(() => !game.DoorOpen,40,"the hatch closes behind them where it is set to");
            game.SetHabit(ShipAir.Control.Hatch,false);
        }

        // A whole warp to the next world, then one that is left half way.
        IEnumerator Voyage()
        {
            Seat(Expedition.Station.Helm);
            yield return Until(() => !game.ChangingSeat,5,"at the helm in orbit");
            yield return Tap(Btn.Left);
            yield return Until(() => game.EngineSpool>=1,20,"the drives run");
            int home=OceanWorld.World, first=(home+1)%OceanWorld.WorldCount;
            foreach(bool leave in new[]{false,true})
            {
                if(leave) typeof(Expedition).GetProperty("Path").SetValue(game,new Orbit(.4,.2,OceanWorld.World));
                int from=OceanWorld.World, to=leave?home:first;
                Require(game.Route.Select(to),$"a course from {OceanWorld.Name(from)} to {OceanWorld.Name(to)}");
                yield return Frames(4);
                yield return Keep(Btn.Right);
                yield return Until(() => game.Route.Active,400,"holding right takes the ship into warp");
                yield return Until(() => game.Route.Progress>.2f,120,"under way");
                yield return Shot(leave?"30-leaving-warp":"29-warp");
                if(leave)
                {
                    yield return Tap(Btn.Right);
                    Require(game.Route.Active,"a slip of the thumb does not end a warp");
                    yield return Keep(Btn.Right);
                    Require(!game.Route.Active && game.InOrbit,"holding right leaves it half way");
                    continue;
                }
                yield return Until(() => !game.Route.Active,300,"the crossing ends by itself");
                Require(OceanWorld.World==to && game.InOrbit && !game.Lost,$"in orbit around {OceanWorld.Name(to)}");
            }
            yield return Frames(10);
            OceanWorld.World=home;
            Orbiting(false);
            yield return Frames(20);
            game.UnlockDoors();
            Seat(Expedition.Station.Walking);
            yield return Until(() => !game.ChangingSeat,5,"on foot at home");
        }

        IEnumerator Builder()
        {
            var ledger=game.Home.Ledger;
            ledger.Provision(0);
            bool ready=false;
            for(int i=0;i<40 && !ready;i++)
            {
                float a=i*2.399963f, r=20+i;
                Stand(new Vector3(Mathf.Sin(a)*r,0,Mathf.Cos(a)*r));
                yield return Frames(4);
                if(i==0) yield return Hold(Inventory.Tool.Builder,Btn.R1);
                yield return Aim(game.eyes.transform.position+Quaternion.Euler(0,a*Mathf.Rad2Deg,0)*new Vector3(0,-1.5f,4.2f));
                yield return Frames(8);
                ready=game.Build.Active && game.Build.Aimed && game.Build.Why==HomeRefusal.None;
            }
            Require(ready && game.Build.Kind==HomeWheel.Room,"the builder in hand finds clear ground, with a room to draw");
            if(!ready) yield break;
            int sitesBefore=ledger.Sites.Count;
            yield return Keep(Btn.Down);
            Require(reached.Contains(Act.Tools) && game.Pack.Function==Inventory.Tool.Builder &&
                !game.Hands.Covering && ledger.Sites.Count==sitesBefore,"release at centre keeps the Builder and sets nothing");
            yield return Tap(Btn.Down);
            Require(game.Hands.Covering && !game.Hands.ToolRing,"tap Down opens More");
            yield return Tap(Btn.Circle);
            Set(Btn.Down,true);
            yield return Until(()=>game.Hands.ToolRing,3,"hold Down from Build");
            right=Vector2.up;
            Set(Btn.R2,true);
            yield return Frames(3);
            Require(game.Hands.Candidate==0,"right stick points at Dig");
            right=default;
            yield return Tap(Btn.Square);
            Require(game.Hands.ToolRing && !game.Hands.Down(Act.Use) && game.Pack.Held==Inventory.Tool.Builder,
                "Square leaves the ring open and the Builder in hand");
            Set(Btn.Down,false);
            yield return Frames(15);
            Require(game.Pack.Held==Inventory.Tool.Builder && !game.Hands.Covering && !game.Hands.ToolRing &&
                !game.Hands.Held(Act.Click) && ledger.Sites.Count==sitesBefore,"centre cancels without More or a build");
            Set(Btn.R2,false);
            yield return Frames(2);
            yield return Hold(Inventory.Tool.Builder,Btn.R1);
            yield return Frames(8);
            yield return Shot("18-builder");
            Require(!game.Hands.Say(game.Build.Keys).Contains("Click") && Hands.Signed(game.Hands.Say(game.Build.Keys)),"its hints show buttons");
            yield return Tap(Btn.Right);
            yield return Tap(Btn.Left);
            // The wheel: hold L1, push the right stick, let go. The view stays where it is.
            var gaze=game.eyes.transform.forward;
            yield return Wheel(HomeKind.Deck,false);
            Require(Vector3.Angle(gaze,game.eyes.transform.forward)<.5f,"the wheel takes the stick and the head keeps still");
            yield return Frames(4);
            yield return Tap(Btn.R2);
            yield return Until(() => ledger.Sites.Count==1 && ledger.Sites[0].Parts.Count==1,5,"R2 sets a deck");
            if(ledger.Sites.Count==0) yield break;
            var site=ledger.Sites[0];
            Require(site.Parts.Values.First().Framed && site.StandingKg==HomeShape.FrameKg,"as a frame of 5 kg");
            yield return Wheel(HomeKind.Charger,true);
            yield return Wheel(HomeKind.Wall,false);
            yield return Tap(Btn.L1);
            Require(game.Build.Kind==HomeKind.Charger,"a short L1 goes back to the part before");
            yield return Tap(Btn.L1);
            Require(game.Build.Kind==HomeKind.Wall,"and forth again");
            Set(Btn.L1,true);
            yield return Frames(12);
            Set(Btn.L1,false);
            yield return Frames(2);
            Require(game.Build.Kind==HomeKind.Wall && !game.Build.Choosing,"in the middle of the wheel nothing changes");
            int colour=game.Build.Colour;
            yield return Choose(Act.Colour);
            yield return Tap(Btn.Cross);
            Require(game.Build.Colour!=colour,"Colour in More changes the paint");
            game.Home.Locate(site,out var at,out var turn);
            foreach(var side in new[]{new Vector3(0,.3f,1.5f),new(1.5f,.3f,0),new(0,.3f,-1.5f),new(-1.5f,.3f,0)})
            {
                yield return Aim(at+turn*side);
                yield return Frames(4);
                if(game.Build.Ready) break;
            }
            Require(game.Build.Ready,"a wall fits an edge of the deck");
            yield return Tap(Btn.R2);
            yield return Until(() => site.Parts.Count==2,5,"R2 sets the wall");
            yield return Frames(30);
            // On foot L2 presses above .38 and releases at .12 or below.
            void Pull(float pressure) { l2=pressure; Send(); }
            Pull(.25f);
            yield return Frames(2);
            Require(!game.Hands.Held(Act.TakeDown) && site.Parts.Count==2,"resting on L2 leaves the wall alone");
            Pull(.45f);
            yield return Frames(5);
            Pull(.10f);
            yield return Frames(1);
            Require(game.Hands.Down(Act.TakeBack),"a partial L2 tap undoes on release");
            Rest();
            yield return Frames(1);
            Require(site.Parts.Count==1,"a short L2 takes it back");
            yield return Frames(4);
            if(game.Build.Offered>1)
            {
                var other=game.Build.Aimed;
                yield return Tap(Btn.R1);
                Require(other && game.Build.Aimed,"R1 goes to the next place");
                for(int i=1;i<game.Build.Offered;i++) yield return Tap(Btn.R1);
            }
            else yield return Tap(Btn.R1);
            yield return Tap(Btn.R2);
            yield return Until(() => site.Parts.Count==2,5,"and R2 sets it again");
            yield return Frames(20);
            // Square held closes both, without any aim.
            int framed=site.Waiting(out int due), standing=site.StandingKg, had=game.Home.BuildStock(site);
            yield return Aim(game.eyes.transform.position+new Vector3(0,.6f,3));
            Set(Btn.Square,true);
            yield return Until(() => site.Waiting(out _)==0,2,$"holding Square closes {framed} frames");
            Set(Btn.Square,false);
            yield return Frames(2);
            Require(framed==2 && site.Waiting(out _)==0 && site.StandingKg==standing+due,
                $"holding Square closes both frames and adds {due} kg to the structure");
            Require(game.Creative && game.Home.BuildStock(site)==had,"closing frames in Creative leaves building stock unchanged");
            yield return Shot("19b-closed");
            var wall=site.Parts.Values.FirstOrDefault(p => p.Kind==HomeKind.Wall);
            Require(wall.Kind==HomeKind.Wall,"the wall is still on the deck after closing the frames");
            if(wall.Kind!=HomeKind.Wall) yield break;
            yield return Aim(at+turn*(HomeMiddle(wall.Key)+Vector3.up*1.2f));
            yield return Frames(20);
            // The deck again: copy it, lift it, put it back, take it down.
            yield return Aim(at+turn*new Vector3(0,.02f,0));
            yield return Tap(Btn.R3);
            Require(game.Build.Kind is HomeKind.Deck or HomeKind.Wall,"a press of the right stick copies a part");
            yield return Tap(Btn.Triangle);
            Require(game.Build.Moving,"Triangle lifts a part");
            yield return Tap(Btn.Triangle);
            Require(!game.Build.Moving,"and leaves it");
            Set(Btn.Circle,true);
            yield return Frames(3);
            Require(game.Hands.Held(Act.Free),"holding Circle builds freely");
            // A tap is counted in real seconds, and frames are short here.
            yield return Keep(Btn.Circle);
            Require(game.Pack.Function==Inventory.Tool.Builder,"and keeps the tool");
            wall=site.Parts.Values.FirstOrDefault(p => p.Kind==HomeKind.Wall);
            Require(wall.Kind==HomeKind.Wall,"the wall is still on the deck after moving a part");
            if(wall.Kind!=HomeKind.Wall) yield break;
            yield return Aim(at+turn*(HomeMiddle(wall.Key)+Vector3.up*1.2f));
            int parts=site.Parts.Count;
            // Keep the same wall in sight through both choices.
            yield return SelectMode(GripMode.Dig,Vector2.up);
            Set(Btn.R2,true);
            Set(Btn.L2,true);
            yield return Hold(Inventory.Tool.Builder,Btn.R1);
            yield return Keep(Btn.L2,1.6f);
            Set(Btn.R2,false);
            yield return Frames(4);
            Require(site.Parts.Count==parts && site.Parts.ContainsKey(wall.Key) && game.Build.Undoing==0,
                "held triggers neither build nor remove the wall on switch or release");
            Pull(.45f);
            yield return Until(()=>game.Build.Undoing>=.65f,2,"L2 starts taking the wall down");
            float worked=game.Build.Undoing;
            Pull(.25f);
            yield return Frames(1);
            Require(game.Build.Undoing>worked,"easing L2 between the thresholds keeps removing");
            worked=game.Build.Undoing;
            Pull(.10f);
            yield return Frames(1);
            Require(game.Build.Undoing==worked && !game.Hands.Down(Act.TakeBack) && site.Parts.Count==parts,
                "a short slip pauses removal without taking back the last edit");
            Pull(.25f);
            yield return Frames(1);
            Require(game.Build.Undoing==worked && !game.Hands.Down(Act.TakeBack),"L2 between thresholds stays released after a slip");
            Pull(.45f);
            yield return Frames(1);
            Require(game.Build.Undoing>worked,"L2 continues on the same wall");
            yield return Until(()=>game.Build.Undoing>=.85f,2,"almost through the wall");
            Pull(.10f);
            yield return Frames(1);
            Require(!game.Hands.Down(Act.TakeBack) && site.Parts.Count==parts,"a short resumed hold cannot undo");
            Set(Btn.L2,true);
            yield return Until(()=>site.Parts.Count==parts-1,2,"a short last press finishes the wall");
            Set(Btn.L2,false);
            yield return Frames(1);
            Require(!game.Hands.Down(Act.TakeBack),"letting go cannot undo the removal");
            yield return Frames(4);
            Require(site.Parts.Count==parts-1,"holding L2 takes one part down");
            game.Board.StartTyping(site);
            yield return Frames(2);
            Require(game.Board.Typing && game.Board.Text=="Home","a home has a name to keep");
            yield return Tap(Btn.Cross);
            Require(!game.Board.Typing && site.Name=="Home","Cross keeps it");
            yield return Tap(Btn.Up);
            yield return Frames(3);
            Require(game.Pack.Open,"Up opens inventory while building");
            yield return Tap(Btn.Circle);
            yield return Tap(Btn.Circle);
            Require(game.Pack.Held==Inventory.Tool.None && !game.Build.Active,"a short Circle puts the builder away");
        }

        // Holds L1, turns to the page and pushes towards the part.
        IEnumerator Wheel(HomeKind kind,bool picture)
        {
            HomeWheel.Find(kind,out int page,out int place);
            Set(Btn.L1,true);
            yield return Frames(6);
            Require(game.Build.Choosing,"L1 opens the wheel");
            for(int i=0;i<HomeWheel.Pages.Length && game.Build.Wheel.Page!=page;i++) yield return Tap(Btn.R1);
            float way=place*Mathf.PI*2/HomeWheel.Places;
            right=new Vector2(Mathf.Sin(way),Mathf.Cos(way));
            Send();
            yield return Frames(picture?30:4);
            Require(game.Build.Wheel.Choice==kind,$"the stick chooses {HomeWheel.Name(kind)}");
            if(picture) yield return Shot("19-parts");
            Set(Btn.L1,false);
            yield return Frames(2);
            Rest();
            yield return Frames(3);
            Require(game.Build.Kind==kind && !game.Build.Choosing,$"and letting go takes {HomeWheel.Name(kind)}");
        }

        // The earth mover, on the open side of what the builder has set.
        IEnumerator Digging()
        {
            yield return SelectMode(GripMode.Dig,Vector2.up);
            yield return Frames(30);
            Require(game.Cutter.Free && game.Hands.Context==Ctx.Earth && game.Cutter.Hopper==0,"Dig opens the earth mover, still empty");
            var way=game.eyes.transform.forward;
            way.y=0;
            way=Quaternion.Euler(0,100,0)*way.normalized;
            yield return Aim(game.transform.position+way*2.6f);
            float brush=game.Cutter.Brush;
            yield return Tap(Btn.Right);
            Require(game.Cutter.Brush>brush,"right makes it wider");
            yield return Tap(Btn.Left);
            Require(Mathf.Abs(game.Cutter.Brush-brush)<.01f,"left makes it narrower");
            yield return Tap(Btn.R3);
            Require(game.Cutter.Levels,"the right stick changes to levelling");
            yield return Tap(Btn.R3);
            Require(!game.Cutter.Levels,"and back to digging");
            Set(Btn.R2,true);
            float felt=0;
            yield return Until(() => { felt=Mathf.Max(felt,game.Hands.Motors.magnitude); return game.Cutter.Hopper>.3f; },10,"holding R2 takes earth");
            Require(game.Outside && felt==0 && Silent(300),"five minutes of digging stay silent");
            game.Hands.Bump(9);
            game.Hands.Feel(game,.001f);
            Require(game.Hands.Motors.x==0,"a blow to the parked ship is not");
            Set(Btn.R2,false);
            // What is still in the hose arrives first.
            yield return Frames(60);
            Require(game.Hands.Motors==Vector2.zero,"and the hands are still when the hose rests");
            float load=game.Cutter.Hopper;
            // Beside the hole, whose floor is out of reach by now.
            yield return Aim(game.transform.position+Quaternion.Euler(0,55,0)*way*3);
            Set(Btn.L2,true);
            yield return Until(() => game.Cutter.Hopper<load-.1f,10,"holding L2 gives it back");
            Require(game.Hands.Motors==Vector2.zero,"pouring stays silent");
            Set(Btn.L2,false);
            yield return Hold(Inventory.Tool.None,Btn.R1);
        }

        // The middle of a wall, from the corner that its key names.
        static Vector3 HomeMiddle(ushort key)
        {
            float x=(HomeShape.X(key)-HomeShape.First)*3, z=(HomeShape.Z(key)-HomeShape.First)*3;
            return HomeShape.Slot(key)==1?new Vector3(x-1.5f,0,z):new Vector3(x,0,z-1.5f);
        }

        // HELIOPAUSE_SHIP=Swift HELIOPAUSE_PAD_PART=quests
        IEnumerator FirstQuests()
        {
            game.OpenTitle();
            yield return Frames(8);
            game.RequestJourney();
            yield return Until(()=>{
                if(!game) game=Object.FindAnyObjectByType<Expedition>();
                return game && game.Crew!=null && !game.AtTitle && !game.Boarding && game.Poor;
            },90,"new journey");
            yield return Frames(30);
            Require(game.Hull==ShipType.Swift,"first iron aboard Swift");
            if(game.Seat==Expedition.Station.Berth)
            {
                yield return Until(()=>!game.Bunk.Moving,5,"awake");
                yield return Tap(Btn.Square);
            }
            yield return Until(()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat && game.steps.CanOpen,10,"standing with steps down");
            clearing=LandingSite.Current;
            var hatch=game.steps.HatchBounds;
            var spot=new Vector3(hatch.min.x-1.15f,.05f,hatch.center.z);
            Place(spot);
            game.Feet.Reset();
            yield return Frames(20);
            yield return Aim(hatch.center+Vector3.up*.32f);
            var hands=game.Hands;
            Require(hands.OnPad && hands.Sony && game.DoorChoices && game.PointingAtDoor &&
                hands.Prompt(game.Prompt).StartsWith(Hands.Sign(Btn.Square).ToString()) &&
                game.QuestText((int)Quest.Iron).Current.Contains(Hands.Sign(Btn.Square).ToString()),
                "Square on the door and in First iron");
            yield return Tap(Btn.Square);
            yield return Until(()=>game.HatchAperture==1,4,"tap Square opens the door");
            // The open doorway is empty. The inside switch stays in reach for both states.
            var plate=game.Model.Rig.Plan.Door(game.Hull.Air.Leaf(ShipAir.Control.Hatch)).panels.First(p=>p.normal.x<0);
            yield return Aim(plate.position+plate.normal*.055f);
            Require(game.PointingAtDoor && game.DoorChoices,"inside switch offers the open door controls");
            yield return Tap(Btn.Square);
            yield return Until(()=>game.HatchAperture==0,4,"tap Square shuts it");
            yield return Frames(5);
            Set(Btn.Square,true);
            yield return Until(()=>hands.ActionPending && !hands.ActionWheel,2,"Square waits for the wheel");
            yield return Until(()=>hands.ActionWheel,3,"hold Square for options");
            Require(hands.ActionChoice==0 && !game.HatchRequested,"Open waits for release");
            Rest();
            yield return Until(()=>game.HatchAperture==1,4,"release without steering opens the door");
            yield return Tap(Btn.Square);
            yield return Until(()=>game.HatchAperture==0,4,"door shut again");
            yield return Frames(5);
            Set(Btn.Square,true);
            yield return Until(()=>hands.ActionWheel,3,"wheel ready for the stick");
            right=Vector2.down;
            Send();
            yield return Frames(3);
            Require(hands.ActionChoice==1,"right stick selects auto-close");
            Set(Btn.Square,false);
            yield return Frames(2);
            Rest();
            Require(game.DoorChoices && game.DoorAutomatic && !game.HatchRequested,"auto-close alone changes");

            yield return RimTap();
            Place(spot);
            game.Feet.Reset();
            yield return Frames(15);
            Seat(Expedition.Station.Helm);
            yield return Until(()=>!game.ChangingSeat,5,"at the helm");
            if(!game.EngineOn) game.HelmAction("Engine");
            yield return Frames(150);
            typeof(Expedition).GetProperty("Holding").SetValue(game,true);
            game.Local.ManualEntry(clearing.Latitude,clearing.Longitude,clearing.Deck+16,Vector3.zero);
            game.StopTurn(clearing.Pose);
            yield return Frames(45);
            Require(game.Hovering && hands.Prompt("Hold C to descend.")==$"Hold {Hands.Sign(Btn.L2)} to descend.","L2 to descend");
            l2=1;
            yield return Push(()=>game.Local.Clearance<=13,"L2 lowers Swift");
            Set(Btn.Triangle,true);
            yield return Until(()=>hands.Charge>=.35f,2,"Triangle hold in progress");
            float partial=hands.Charge;
            Require(hands.Charging>=0 && Hands.Rows[hands.Charging].Act==Act.Leave &&
                hands.Prompt("F   Leave the helm")==$"Hold {Hands.Sign(Btn.Triangle)}   Leave the helm","hold Triangle to leave");
            Rest();
            yield return Frames(2);
            Require(hands.Charge==partial,"a slip keeps progress without adding time");
            Set(Btn.Triangle,true);
            yield return Frames(1);
            Require(hands.Charge>partial,"Triangle resumes the same hold");
            yield return Until(()=>game.Answer.Contains($"Hold {Hands.Sign(Btn.Triangle)} again to leave the helm"),3,"first hold asks for Triangle again");
            Rest();
            yield return Frames(3);
            Require(game.Seat==Expedition.Station.Helm && game.Answer.StartsWith("Still ") && game.Answer.Contains(" m up."),"still seated with height shown");
            yield return Keep(Btn.Triangle);
            yield return Until(()=>game.Hovering && game.Seat==Expedition.Station.Walking && !game.ChangingSeat,5,"second Triangle hold stands up in hover");
        }

        IEnumerator RimTap()
        {
            // Isolate a measured two-metre rim above the landscape, as in Walk.Hops.
            var origin=new Vector3(80,300,0);
            var frame=Quaternion.Inverse(game.Rotation);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);
            var rim=GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name=rim.name="Fractured basalt";
            floor.transform.SetPositionAndRotation(origin,frame);
            rim.transform.SetPositionAndRotation(origin+frame*new Vector3(0,1,2.5f),frame);
            rim.transform.localScale=new Vector3(6,2,4);
            rim.GetComponent<BoxCollider>().enabled=false;
            rim.AddComponent<MeshCollider>().sharedMesh=rim.GetComponent<MeshFilter>().sharedMesh;
            int world=OceanWorld.World;
            var held=new List<GroundChange>(GroundLedger.Current?.live ?? new());
            try
            {
                var p=game.Rotation*origin;
                GroundLedger.Show(world,new(){new GroundChange(GroundKind.Dig,game.Latitude*OceanWorld.Radius+p.x,
                    game.Local.Position.y+p.y,game.SurfaceAngle*OceanWorld.Radius+p.z,default,.5f)});
                Place(origin+frame*Vector3.up*.08f);
                typeof(Expedition).GetField("yaw",Any).SetValue(game,0f);
                game.Feet.Reset();
                yield return Frames(20);
                Require(game.Feet.OnSoil && game.Feet.Grounded,"boots on dug ground");
                Require(game.Hands.Prompt("Space   Jump")==Hands.Sign(Btn.Cross)+"   Jump","Cross for jump");
                left=Vector2.up;
                Set(Btn.Cross,true);
                yield return Frames(1);
                Set(Btn.Cross,false);
                yield return Until(()=>game.Feet.Hoisting && !game.Hands.Held(Act.Jump),3,"a tap catches the rim after Cross is up");
                Rest();
                yield return Until(()=>game.Feet.Grounded && floor.transform.InverseTransformPoint(game.transform.position) is { y:>1.95f,z:>.5f },4,
                    "boots land beyond the two-metre rim");
            }
            finally
            {
                Rest();
                GroundLedger.Show(world,held);
                Destroy(rim);
                Destroy(floor);
            }
        }

        // HELIOPAUSE_SHIP=Swift HELIOPAUSE_PAD_PART=drift
        IEnumerator Drift()
        {
            IEnumerator Keys(params ButtonKey[] keys)
            {
                InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(keys));
                InputSystem.Update();
                yield return Frames(1);
            }
            Require(game.Hull==ShipType.Swift,"aboard Swift");
            left=new(.15f,0);
            Send();
            yield return Keys(ButtonKey.W);
            Require(game.Hands.Walk.z==1,"keyboard takes the stride");
            yield return Keys();
            Require(!game.Hands.OnPad && game.Hands.ShapedLeft.x>0 && game.Hands.Walk==Vector3.zero,"a resting .15 stick cannot walk after the keys");
            left=new(.8f,0);
            Send();
            yield return Frames(1);
            Require(game.Hands.OnPad && game.Hands.Walk.x>.7f,"a push takes over in one frame");
            Rest();
            yield return Keys(ButtonKey.D);
            var awake=Hands.Awake;
            Hands.Awake=()=>false;
            yield return Frames(2);
            Require(game.Hands.Walk==Vector3.zero,"no walking in the background");
            Hands.Awake=awake;
            yield return Frames(2);
            Require(game.Hands.Walk==Vector3.zero,"focus cannot resume a held key");
            yield return Keys();
            yield return Keys(ButtonKey.D);
            Require(game.Hands.Walk.x==1,"release and press walks again");
            string folder=Path.Combine(Output,"profile","Shots");
            int number=Snapshots.Next(folder);
            yield return Keys(ButtonKey.D,ButtonKey.U);
            yield return Keys();
            Require(game.Hands.Walk==Vector3.zero,"release during a shot stops the stride");
            var shot=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(folder,$"{number:0000}.json")));
            var latest=shot["Before"][0];
            Require(((int)latest["MoveKeys"]&8)!=0 && (int)latest["Devices"]>=7 && (int)latest["OnPad"]==0 &&
                shot["Before"].Any(m=>((int)m["Causes"]&1)!=0),"U includes the latest movement key, devices and walking cause");
            foreach(var key in new[]{ButtonKey.F4,ButtonKey.M})
            {
                yield return Keys(ButtonKey.D,key);
                yield return Keys(ButtonKey.D);
                Require((key==ButtonKey.M?game.Map.Open:game.weather.DebugPanel.Open) && game.Hands.Walk==Vector3.zero,$"{key} takes the keys");
                yield return Keys(ButtonKey.D,key);
                yield return Keys(ButtonKey.D);
                Require(!game.Map.Open && !game.weather.DebugPanel.Open && game.Hands.Walk==Vector3.zero,$"no stale stride after {key}");
                yield return Keys();
            }
            Seat(Expedition.Station.Helm);
            yield return Frames(4);
            yield return Keys(ButtonKey.W);
            Seat(Expedition.Station.Walking);
            yield return Until(()=>!game.ChangingSeat,5,"standing after the helm");
            yield return Frames(3);
            Require(game.Hands.Walk==Vector3.zero,"throttle does not become a stride");
            yield return Keys();
            // Exercise the deck motor at the reported cruise velocity without rendering 36,000 frames.
            game.Local.ManualEntry(0,0,42000,Vector3.forward*1574);
            typeof(Expedition).GetProperty("Cruising").SetValue(game,true);
            Place(new(.03f,.02f,-.24f));
            game.Feet.Reset();
            for(int i=0;i<30;i++) game.Feet.Walk(game.Hands,1f/60,true);
            var start=game.transform.position;
            float drift=0;
            for(int i=0;i<600*60;i++)
            {
                if(i%60==0) game.StopTurn(Quaternion.Euler(0,i/60,0));
                game.Feet.Walk(game.Hands,1f/60,true);
                drift=Mathf.Max(drift,Vector3.Distance(start,game.transform.position));
            }
            Require(game.Feet.Grounded && game.Cruising && drift<.0001f,$"ten minutes on the turning Swift deck, maximum displacement {drift*1000:F4} mm");
            Settle();
            yield return Tap(Btn.Circle);
        }

        IEnumerator Devices()
        {
            // A second controller lies on the table with a stick that leans.
            plain=InputSystem.AddDevice<Gamepad>();
            pad=plain;
            left=new(0,.25f);
            Send();
            pad=sony;
            left=Vector2.zero;
            yield return Frames(3);
            Require(game.Hands.OnPad && game.Hands.Sony && game.Hands.Walk==Vector3.zero,"a second controller with a leaning stick changes nothing");
            pad=plain;
            Rest();
            yield return Tap(Btn.Circle);
            yield return Tap(Btn.Circle);
            Require(!game.Hands.Sony && Hands.Print("H   BRAKE")!="H   BRAKE" && Hands.Word(Btn.Cross,false)=="A","whichever is used takes over, with its own names");
            yield return Tap(Btn.Touch);
            Require(game.Map.Open,"View opens the map on an Xbox controller");
            yield return Tap(Btn.Circle);
            Require(!game.Map.Open && !game.Paused,"one press of B returns to walking");
            yield return Choose(Act.Picture);
            yield return Shot("20-xbox");
            yield return Tap(Btn.Cross);
            yield return Tap(Btn.Options);
            yield return Frames(4);
            Require(game.Paused,"Menu pauses");
            yield return Tap(Btn.Circle);
            pad=sony;
            yield return Tap(Btn.Circle);
            yield return Tap(Btn.Circle);
            Require(game.Hands.Sony,"and back");
            // The mouse moves and the hints change with it, once.
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { delta=new Vector2(5,0) });
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(Mouse.current,new MouseState());
            InputSystem.Update();
            yield return Frames(3);
            Require(game.Hands.OnPad,"a palm on the trackpad changes nothing");
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { delta=new Vector2(40,0) });
            InputSystem.Update();
            yield return Frames(1);
            Require(!game.Hands.OnPad && game.Hands.Say("E   Open")=="E   Open","the mouse brings the keys back");
            InputSystem.QueueStateEvent(Mouse.current,new MouseState());
            InputSystem.Update();
            yield return Frames(10);
            Require(!game.Hands.OnPad,"and they stay while nobody touches the controller");
            // Somebody else has the screen.
            left=new(0,1);
            Send();
            yield return Frames(4);
            Require(game.Hands.OnPad && game.Hands.Walk.z>.9f,"walking");
            var awake=Hands.Awake;
            Hands.Awake=() => false;
            down.Add(Btn.Cross);
            Send();
            yield return Frames(4);
            Require(game.Hands.Walk==Vector3.zero && !game.Hands.Held(Act.Jump),"behind another window nothing reaches the game");
            int jumps=game.Feet.Jumps;
            Hands.Awake=awake;
            yield return Frames(4);
            Require(game.Feet.Jumps==jumps,"a button that is still down when it returns does nothing");
            down.Clear();
            left=Vector2.zero;
            Send();
            yield return Until(() => game.Feet.Grounded,5,"standing");
            yield return Tap(Btn.Cross);
            yield return Until(() => game.Feet.Jumps==jumps+1,4,"until it is pressed again");
            // The cable comes out in the middle of a step and a turn.
            left=new(0,1);
            right=new(1,0);
            Send();
            yield return Frames(4);
            Require(!game.Paused,"playing");
            InputSystem.RemoveDevice(sony);
            InputSystem.Update();
            yield return Frames(3);
            Require(game.Paused && game.Hands.Unplugged && !game.Hands.OnPad,"the game pauses when the controller goes");
            yield return Shot("21-unplugged");
            var facing=game.eyes.transform.forward;
            game.SetPaused(false);
            yield return Frames(12);
            Require(game.Hands.Walk==Vector3.zero && Vector3.Angle(facing,game.eyes.transform.forward)<.01f,"nothing goes on turning or walking");
            left=right=Vector2.zero;
            InputSystem.AddDevice(sony);
            yield return Tap(Btn.Circle);
            yield return Tap(Btn.Circle);
            Require(game.Hands.OnPad && !game.Hands.Unplugged && !game.Paused,"plugged in again it plays on");
            InputSystem.RemoveDevice(plain);
            InputSystem.Update();
            yield return Frames(3);
            Require(game.Hands.OnPad && !game.Paused,"taking away the one that nobody uses changes nothing");
        }

        // Replay the motor update at 60 Hz with the current game state held steady.
        bool Silent(int seconds)
        {
            var hands=game.Hands;
            for(int i=0;i<seconds*60;i++)
            {
                hands.Feel(game,1/60f);
                if(hands.Motors!=Vector2.zero) return false;
            }
            return true;
        }

        // Every way in which the motors have to stop at once, tried from the chair in flight.
        IEnumerator Feeling()
        {
            var hands=game.Hands;
            bool Runs() { hands.Bump(9); hands.Feel(game,11); return hands.Motors.x>.15f; }
            bool Rests() { hands.Bump(9); hands.Feel(game,.001f); return hands.Motors==Vector2.zero; }
            void Told(string name,params object[] with) => typeof(Expedition).GetMethod(name,Any).Invoke(game,with);
            Require(Runs(),"a hard blow is felt in the hands");
            game.SetPaused(true);
            Require(Rests(),"nothing is felt in the pause");
            game.SetPaused(false);
            Require(Runs(),"and again after it");
            game.Book.Input(hands);
            Require(game.Reading && Rests(),"opening the Almanac stops the motors before the next input frame");
            game.Book.Close();
            Require(Runs(),"a new blow is felt after closing the Almanac");
            game.Settings.rumble=false;
            Require(Rests(),"nor with the switch off");
            game.Settings.rumble=true;
            var awake=Hands.Awake;
            Hands.Awake=() => false;
            Require(Runs()==false && Rests(),"nor behind another window");
            Hands.Awake=awake;
            var used=typeof(Hands).GetProperty(nameof(Hands.OnPad));
            used.SetValue(hands,false);
            Require(Rests(),"nor with keyboard and mouse");
            used.SetValue(hands,true);
            Require(Runs(),"it is felt before the window goes");
            Told("OnApplicationFocus",false);
            Require(hands.Motors==Vector2.zero,"and stops with it, without another frame");
            // A windowed player also pauses on focus loss. Restore the flight
            // before testing quit, which needs running motors of its own.
            Told("OnApplicationFocus",true);
            if(game.Paused) game.SetPaused(false);
            Require(Runs(),"it is felt before the game ends");
            Told("OnApplicationQuit");
            Require(hands.Motors==Vector2.zero,"and nothing runs on after quitting");
            yield return Frames(2);
        }

        IEnumerator Pause()
        {
            // Automatic locks sliders and Reset while measuring in a player.
            // Use the editor's High preset for the controller settings checks.
            if(game.Settings.Unmeasured) game.Settings.Choose("High");
            yield return Tap(Btn.Options);
            yield return Frames(6);
            Require(game.Paused && game.Hands.Context==Ctx.Menu,"Options pauses");
            yield return Shot("22-pause");
            var menu=game.GetComponent<Instruments>();
            for(int i=0;i<12 && menu.SettingsPage!=SettingsTable.Pad;i++) yield return Tap(Btn.R1);
            Require(menu.SettingsPage==SettingsTable.Pad,"the shoulders walk through the pages");
            yield return Tap(Btn.L1);
            Require(menu.SettingsPage==SettingsTable.Keys,"and back again");
            yield return Tap(Btn.R1);
            float look=game.Settings.padLook;
            yield return Tap(Btn.Down);
            Require(menu.Selected?.Id=="padLook","down chooses the first line");
            yield return Tap(Btn.Right);
            yield return Tap(Btn.Right);
            Require(game.Settings.padLook>look+.15f,$"right moves a slider, look speed {look:F2} to {game.Settings.padLook:F2}");
            yield return Tap(Btn.Left);
            yield return Tap(Btn.Left);
            Require(Mathf.Abs(game.Settings.padLook-look)<.01f,"left moves it back");
            int options=Array.FindAll(SettingsTable.All,o=>o.Page==SettingsTable.Pad).Length;
            for(int i=0;i<options+2;i++) yield return Tap(Btn.Down);
            var shown=new HashSet<Ctx>();
            for(int i=0;i<7;i++)
            {
                shown.Add((Ctx)typeof(Instruments).GetField("shownLayout",Any).GetValue(menu));
                yield return Shot($"22b-layout-{i}");
                yield return Tap(Btn.Right);
            }
            Require(shown.Count==7,$"right walks through all layouts, {shown.Count} seen");
            // The buttons at the foot come after the last line. The first one plays on.
            for(int i=0;i<4 && Foot(menu)<0;i++) yield return Tap(Btn.Down);
            Require(Foot(menu)==0 && menu.Selected==null,"the directions reach the buttons at the foot");
            yield return Tap(Btn.Right);
            yield return Tap(Btn.Cross);
            yield return Shot("22c-reset");
            Require(game.Paused && Foot(menu)==1,"Cross asks before it resets a page");
            yield return Tap(Btn.Circle);
            Require(game.Paused,"Circle takes the question back and stays");
            yield return Tap(Btn.Left);
            yield return Tap(Btn.Cross);
            Require(!game.Paused,"Resume plays on");
            yield return Tap(Btn.Options);
            Require(game.Paused,"Options pauses again");
            yield return Tap(Btn.Circle);
            Require(!game.Paused,"Circle resumes");
            yield return Tap(Btn.Options);
            yield return Tap(Btn.Options);
            Require(!game.Paused,"Options closes what it opened");
        }

        static int Foot(Instruments menu) => (int)typeof(Instruments).GetField("foot",Any).GetValue(menu);

        // From the lock into the hold, a case on the deck, and the crane that moves it.
        IEnumerator Crane()
        {
            IEnumerator Use(Vector3 point,string prompt)
            {
                yield return Aim(point);
                Require(game.Prompt.Contains(prompt) || game.Target?.Contains(prompt)==true,$"the hand finds '{prompt}'");
                yield return Tap(Btn.Square);
            }
            yield return Walk(0,5.6f);
            yield return Use(new(0,1.2f,4.6f),"Open cargo bulkhead");
            yield return Until(() => game.Bay.CargoDoor.Aperture==1,5,"Square opens the hold");
            yield return Walk(.15f,2.9f);
            var job=Shipment.EmptyBox();
            (job.Id,job.Stage,job.LoadedOnce)=(1.ToString("x32"),FreightStage.Secured,true);
            Require(game.Manifest.Restore(new[]{job},1200) && game.Manifest.Act(game,0,FreightAction.Release,game.FreightPeer),"a case in hand");
            yield return Frames(2);
            yield return Use(new(1.23f,0,2.42f),"Set down");
            yield return Until(() => game.Manifest[0].Stage==FreightStage.Secured,3,"Square sets it on the deck");
            yield return Frames(20);
            var from=game.Manifest[0].Rest;
            yield return Aim(from);
            int Straps() => game.Pack.Store.Holds(Inventory.Tool.Strap);
            Require(Straps()==0 && game.Prompt.Contains("No strap in your pack. The ship printer makes them"),$"the empty pack hint points to the printer, '{Hands.Print(game.Prompt)}'");
            game.Goods.Restore(new JourneyRecord { Printing=(int)Inventory.Tool.Strap, Printed=1 });
            Require(game.Goods.Take() && Straps()==1,"the printer puts one strap in the pack");
            yield return Frames(2);
            Require(game.Lashing && game.Hands.Say(game.Prompt).Contains($"{Hands.Sign(Btn.Right)}   Lash down"),$"the hint shows right to lash it down, '{Hands.Print(game.Prompt)}'");
            yield return Keep(Btn.Right);
            bool lashed=game.Manifest[0].Lashed;
            Require(lashed && Straps()==0,"holding right lashes it down with the strap from the pack");
            yield return Keep(Btn.Right);
            Require(lashed && !game.Manifest[0].Lashed && Straps()==1 && reached.Contains(Act.Lash),"holding right again frees the case and returns the strap to the pack");

            var crane=game.Cargo.Crane;
            yield return Walk(.6f,3.9f);
            yield return Use(crane.Control,"Take the crane control");
            yield return Until(() => game.CraneDriving && game.Hands.Context==Ctx.Crane,3,"Square takes the crane control");
            // The left stick carries the hook, and let go of she stops and centres herself.
            IEnumerator Haul(float x,float z)
            {
                Vector2 Off() => new Vector2(x,z)-crane.Pose.At;
                for(int i=0;i<400 && Off().magnitude>.12f;i++)
                {
                    left=Off().normalized*Mathf.Clamp(Off().magnitude*2,.45f,1);
                    Send();
                    yield return Frames(1);
                }
                Rest();
                yield return Frames(45);
                Require(Off().magnitude<.3f,$"the left stick brings the hook to {x:F1}, {z:F1}, it is at {crane.Pose.At:F2}");
            }
            float drop=crane.Pose.Drop;
            Set(Btn.L2,true);
            yield return Until(() => crane.Pose.Drop>drop+.15f,4,"L2 lets the hook down");
            Set(Btn.L2,false);
            yield return Frames(20);
            drop=crane.Pose.Drop;
            Set(Btn.R2,true);
            yield return Until(() => crane.Pose.Drop<drop-.1f,4,"R2 pulls it up");
            Set(Btn.R2,false);
            yield return Haul(from.x,from.z);
            string said=game.Hands.Say(game.Prompt);
            Require(game.Prompt.Contains("Hold F   Grab") && said.Contains($"Hold {Hands.Sign(Btn.Square)}   Grab") && said.Contains($"{Hands.Sign(Btn.Circle)}   Put back"),
                $"over the case the hint shows Square to grab and Circle to put back, '{Hands.Print(game.Prompt)}'");
            Set(Btn.Square,true);
            yield return Until(() => game.Manifest.Hoisted!=null,8,"holding Square grabs the case");
            yield return Frames(30);
            Require(game.Manifest.Hoisted!=null,"and the same hold does not let go of it again");
            Set(Btn.Square,false);
            yield return Until(() => crane.Pose.Drop<=.25f,6,"she lifts it clear of the deck by herself");
            yield return Haul(from.x-.1f,from.z+.55f);
            yield return Shot("26-crane");
            Require(game.Hands.Say(game.Prompt).Contains($"Hold {Hands.Sign(Btn.Square)}   Set down"),"there the hint shows Square to set down");
            Set(Btn.Square,true);
            yield return Until(() => game.Manifest.Hoisted==null && game.Manifest[0]?.Stage==FreightStage.Secured,8,"holding Square sets the case down");
            Set(Btn.Square,false);
            yield return Frames(30);
            Require(game.Manifest[0].Rest.z>from.z+.3f && Mathf.Abs(game.Manifest[0].Rest.y-from.y)<.03f,$"it stands on the deck where the hook was, {from:F2} to {game.Manifest[0].Rest:F2}");
            yield return Tap(Btn.Circle);
            yield return Until(() => !game.CraneInHand,3,"Circle puts the control back");
            Require(game.Hands.Context==Ctx.Foot && !game.Feet.Crouched,"and the pilot stands with free hands");
            Require(reached.Contains(Act.Grab) && reached.Contains(Act.Rise) && reached.Contains(Act.Sink),"Grab, Rise and Sink were heard from the controller");
        }

        IEnumerator Lose()
        {
            typeof(Expedition).GetField("suitSeconds",Any).SetValue(game,0d);
            Stand(new Vector3(24,0,6));
            game.Pack.Draw(1e9);
            // The air of this world can be breathed.
            FoulAir.Set(game,true);
            yield return Until(() => game.Fainting,10,"the air runs out");
            FoulAir.Set(game,false);
            yield return Until(() => !game.Fainting && !game.Lost && game.Air>0 && game.Recovery==0,15,"the pilot recovers without losing the flight");

            // Only a lost ship offers Restart.
            game.CrashKilled();
            yield return Frames(4);
            Require(game.Hands.Context==Ctx.Lost && game.Hands.Say("Enter    Restart flight").StartsWith(Hands.Sign(Btn.Cross).ToString()),"Cross offers to restart the flight");
            yield return Shot("23-lost");
            yield return Tap(Btn.Cross);
            yield return Until(() => { var next=Object.FindAnyObjectByType<Expedition>(); if(next && next!=game) game=next; return game && game.Crew!=null && !game.Lost && !game.Boarding; },60,"Cross starts again");
            Require(!game.AtTitle && !game.Paused && game.Air>90,"the pilot wakes in the saved ship");
            UnityEngine.SceneManagement.SceneManager.LoadScene(game.gameObject.scene.buildIndex);
            game=null;
            yield return Frames(4);
            yield return Until(() => { if(!game) game=Object.FindAnyObjectByType<Expedition>(); return game && game.Crew!=null; },40,"the menu is a scene away");
            yield return Frames(20);
            if(!game.AtTitle) game.OpenTitle();
            yield return Frames(10);
            Require(game.AtTitle && Journey.Available,"the title offers the saved flight");
            // The menu comes up with its picture.
            yield return Until(() => !TitleView.Current || TitleView.Current.Shown>=1,40,"the title is up");
            // The first press only lands on the menu. From there it wraps round.
            for(int i=0;i<12 && !Over("Continue");i++) yield return Tap(Btn.Down);
            yield return Shot("24-continue");
            yield return Tap(Btn.Cross);
            yield return Until(() => { var next=Object.FindAnyObjectByType<Expedition>(); if(next) game=next; return game && game.Crew!=null && !game.AtTitle && !game.Boarding; },60,"Cross continues it");
            yield return Frames(30);
            Require(!game.Lost && !game.Paused,"the saved flight goes on");
        }

        // Everything in the table arrived through the real loop, but for the crew and what only another ship has.
        void Reached()
        {
            var alone=new HashSet<Act> { Act.Crew };
            if(game.Trike==null) alone.UnionWith(new[]{Act.Service,Act.Ramp,Act.Drive,Act.Reverse,Act.TrikeBrake,Act.Dismount,Act.Power,Act.Lamp,Act.Goal,Act.Page,Act.Distance,Act.Inspect});
            if(game.steps.Laddered) { alone.Add(Act.Steps); Debug.Log("PAD Steps not tried, the hatch controls the ladder"); }
            // Only a hull with a crane has something to grab with.
            if(game.Cargo.Crane==null) { alone.Add(Act.Grab); Debug.Log("PAD Grab not tried, this ship has no crane"); }
            // Only the Dray has rails for a strap. Her own run ties one.
            if(game.Hull!=ShipType.Dray) { alone.Add(Act.Lash); Debug.Log("PAD Lash not tried, this ship has no rails"); }
            var missing=Hands.Rows.Select(r => r.Act).Distinct().Where(a => !reached.Contains(a) && !alone.Contains(a)).ToArray();
            Require(missing.Length==0,"every action was reached with the controller"+(missing.Length>0?", missing "+string.Join(", ",missing):""));
            Debug.Log($"PAD {reached.Count} of {Hands.Acts} actions were heard");
            var silent=Enumerable.Range(0,Hands.Acts).Select(i => (Act)i).Where(a => !reached.Contains(a)).ToArray();
            if(silent.Length>0) Debug.Log("PAD not tried here: "+string.Join(", ",silent));
        }

        IEnumerator Quit()
        {
            File.Delete(Path.Combine(Output,"profile","Journey.sav"));
            yield return Tap(Btn.Options);
            yield return Frames(6);
            var menu=game.GetComponent<Instruments>();
            for(int i=0;i<40 && Foot(menu)<0;i++) yield return Tap(Btn.Down);
            for(int i=0;i<4;i++) yield return Tap(Btn.Right);
            yield return Tap(Btn.Cross);
            yield return Shot("25-quit");
            if(misses.Count>0) throw new InvalidOperationException($"{misses.Count} checks missed: "+string.Join(" | ",misses));
            Debug.Log("PASS controller checks completed");
#if UNITY_EDITOR
            SessionState.SetBool(Done,true);
#endif
            // The report button disappears on confirmation. Select the new last button.
            yield return Tap(Btn.Right);
            // The second press ends the flight and leaves play mode, which saves it.
            yield return Tap(Btn.Cross);
            yield return Frames(200);
            throw new InvalidOperationException("The controller did not quit the game");
        }
    }
}
