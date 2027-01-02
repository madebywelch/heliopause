#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // A first voyage in the Dray or in the ship that PILOT_SHIP names, from the menu to another world and back into
    // the saved flight, with keys and mouse or with the controller alone. Every
    // stage goes on after a fault, so one run tells everything. Copied beside
    // the runtime by run.py. PILOT_PART is keys, pad, outing, lift, lower, slope, crash, foam, blow, host or guest.
    public sealed class PilotChecks : MonoBehaviour
    {
        const BindingFlags Any=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        const string Running="Heliopause.Pilot";
        const float Frame=1f/30;
        static string Output => Environment.GetEnvironmentVariable("PILOT_OUTPUT");
        static string Meeting => Environment.GetEnvironmentVariable("PILOT_MEETING");
        static string Part => Environment.GetEnvironmentVariable("PILOT_PART");
        static ShipType Ship => ShipType.Named(Environment.GetEnvironmentVariable("PILOT_SHIP"))??ShipType.Dray;
        static bool Driller => Ship==ShipType.Turnstone;
        static bool Cutter => Ship==ShipType.Kestrel;
        static bool Van => Ship==ShipType.Swift;
        static bool ByPad => Part=="pad";

        Expedition game;
        EditorWindow view;
        Keyboard keys;
        Mouse mouse;
        Gamepad pad;
        readonly HashSet<Key> held=new();
        readonly HashSet<Btn> pressed=new();
        Vector2 look, left, right, point;
        float l2, r2;
        bool click;
        int faults, shots;
        float hottest;
        string doing="";

        public static void StartTests()
        {
            if(!Application.isBatchMode || string.IsNullOrEmpty(Output)) throw new InvalidOperationException("Run through Tools/Tests/Pilot/run.py.");
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Application.runInBackground=true;
            SessionState.SetBool(Running,true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            EditorApplication.playModeStateChanged+=state=>
            {
                if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running,false)) return;
                SessionState.EraseBool(Running);
                var check=new GameObject("Pilot checks").AddComponent<PilotChecks>();
                DontDestroyOnLoad(check);
                Application.logMessageReceived+=check.Heard;
                check.StartCoroutine(check.Run());
            };
        }

        readonly HashSet<string> told=new();
        void Heard(string message,string stack,LogType type)
        {
            if(type is not (LogType.Exception or LogType.Assert or LogType.Error)) return;
            if(!told.Add(message)) return;
            faults++;
            Debug.Log($"PILOT ERROR while {doing}: {message}\n{stack}");
        }

        // ------------------------------------------------------------- hands

        void Send()
        {
            InputSystem.QueueStateEvent(keys,new KeyboardState(held.ToArray()));
            if(!ByPad)
            {
                var state=new MouseState { delta=game ? look/game.Settings.look : look, position=point };
                InputSystem.QueueStateEvent(mouse,click?state.WithButton(MouseButton.Left):state);
            }
            else
            {
                var state=new GamepadState { leftStick=left, rightStick=right, leftTrigger=l2, rightTrigger=r2 };
                foreach(var (b,g) in new[]{ (Btn.Cross,GamepadButton.South),(Btn.Circle,GamepadButton.East),(Btn.Square,GamepadButton.West),(Btn.Triangle,GamepadButton.North),
                    (Btn.L1,GamepadButton.LeftShoulder),(Btn.R1,GamepadButton.RightShoulder),(Btn.L3,GamepadButton.LeftStick),(Btn.R3,GamepadButton.RightStick),
                    (Btn.Up,GamepadButton.DpadUp),(Btn.Down,GamepadButton.DpadDown),(Btn.Left,GamepadButton.DpadLeft),(Btn.Right,GamepadButton.DpadRight),
                    (Btn.Options,GamepadButton.Start),(Btn.Touch,GamepadButton.Select) }) if(pressed.Contains(b)) state=state.WithButton(g);
                InputSystem.QueueStateEvent(pad,state);
            }
            InputSystem.Update();
            look=Vector2.zero;
        }

        object Step()
        {
            Send();
            view.Repaint();
            if(game && !game.Lost && !game.AtTitle) hottest=Mathf.Max(hottest,Heat);
            return null;
        }
        float Heat => Object.FindAnyObjectByType<EntryHeat>() is EntryHeat h ? h.Flux : 0;

        void Rest()
        {
            held.Clear();
            pressed.Clear();
            look=left=right=Vector2.zero;
            l2=r2=0;
            click=false;
        }

        IEnumerator Frames(int n) { for(int i=0;i<n;i++) yield return Step(); }
        IEnumerator Wait(float seconds) => Frames(Mathf.CeilToInt(seconds/Frame));

        void Press(Key key,Btn button,bool on)
        {
            if(!ByPad) { if(on) held.Add(key); else held.Remove(key); }
            else if(button==Btn.L2) l2=on?1:0;
            else if(button==Btn.R2) r2=on?1:0;
            else if(on) pressed.Add(button);
            else pressed.Remove(button);
        }

        IEnumerator Tap(Key key,Btn button,int frames=2)
        {
            // A button that wants to be held counts the time on the wall.
            double end=Time.realtimeSinceStartupAsDouble+(ByPad && frames>=30?1.1:0);
            Press(key,button,true);
            yield return Frames(frames);
            while(Time.realtimeSinceStartupAsDouble<end) yield return Step();
            Press(key,button,false);
            yield return Frames(2);
        }

        // Some keys have only a line in the controller's list.
        IEnumerator Listed(Key key,Act act)
        {
            if(!ByPad) { yield return Tap(key,Btn.None); yield break; }
            yield return Tap(Key.None,Btn.Down);
            int at=game.Hands.Lines.ToList().FindIndex(i => Hands.Rows[i].Act==act);
            if(!Note(at>=0,$"{act} is in the controller's list")) { yield return Tap(Key.None,Btn.Circle); yield break; }
            for(int i=0;i<at;i++) yield return Tap(Key.None,Btn.Down);
            yield return Tap(Key.None,Btn.Cross);
        }

        IEnumerator Click(Vector2 at)
        {
            if(ByPad) { game.Hands.Put(at); yield return Frames(3); yield return Tap(Key.None,Btn.Cross); yield break; }
            point=at;
            yield return Frames(3);
            click=true;
            yield return Frames(2);
            click=false;
            yield return Frames(3);
        }

        Vector2 Turn(Vector3 direction)
        {
            var level=Quaternion.Inverse(game.Feet.Facing(0));
            var current=Quaternion.LookRotation(level*game.eyes.transform.forward).eulerAngles;
            var wanted=Quaternion.LookRotation(level*direction).eulerAngles;
            return new(Mathf.DeltaAngle(current.y,wanted.y),Mathf.DeltaAngle(wanted.x,current.x));
        }
        static Vector2 Tilt(Vector2 error) => error.magnitude<.25f ? Vector2.zero : error.normalized*Mathf.Clamp(error.magnitude/16,.17f,1);

        IEnumerator Aim(Vector3 at)
        {
            for(int i=0;i<(ByPad?160:5);i++)
            {
                var error=Turn(at-game.eyes.transform.position);
                if(error.magnitude<.6f) break;
                if(ByPad) right=Tilt(error); else look=error;
                yield return Step();
            }
            right=Vector2.zero;
            yield return Frames(2);
        }

        IEnumerator Walk(float x,float z,float near=.12f)
        {
            Vector3 Course() => new(x-game.transform.position.x,0,z-game.transform.position.z);
            int budget=(int)(Course().magnitude/(1.1f*Frame))+(ByPad?260:110);
            while(Course().magnitude>near && --budget>0 && !game.Lost)
            {
                var error=Turn(Course()+Vector3.down*Course().magnitude*.15f);
                if(ByPad)
                {
                    right=Tilt(error);
                    left=Mathf.Abs(error.x)>14?Vector2.zero:new Vector2(0,Course().magnitude<.5f?.45f:1);
                }
                else { look=error; held.Add(Key.W); }
                yield return Step();
            }
            Rest();
            yield return Frames(2);
            Note(Course().magnitude<near+.2f,$"walks to {x:F1}, {z:F1}",true);
        }

        IEnumerator Until(Func<bool> done,float seconds,string what)
        {
            for(float t=0;t<seconds && !done();t+=Frame) yield return Step();
            Note(done(),what);
        }

        // Loading runs on the clock on the wall.
        IEnumerator Real(Func<bool> done,float seconds,string what)
        {
            double end=Time.realtimeSinceStartupAsDouble+seconds;
            while(!done() && Time.realtimeSinceStartupAsDouble<end) yield return Step();
            Must(done(),what);
        }

        IEnumerator Use(Vector3 at,string prompt)
        {
            yield return Aim(at);
            if(Note(game.Prompt.Contains(prompt) || game.Target?.Contains(prompt)==true,$"the hand finds '{prompt}'",true)) yield return Tap(Key.E,Btn.Square);
        }

        // ----------------------------------------------------------- records

        string State() => !game?"no game":$"at {game.transform.position:F2} look {game.eyes.transform.forward:F2} seat {game.Seat} prompt '{game.Prompt}' target '{game.Target}' message '{game.Message}' " +
            $"lost {game.Lost} paused {game.Paused} title {game.AtTitle} world {OceanWorld.World} engine {game.EngineOn} spool {game.EngineSpool:F2} hover {game.Hovering} orbit {game.InOrbit} altitude {game.Altitude:F0} speed {game.PilotSpeed:F0} climb {game.VerticalSpeed:F1} clear {game.Local.Clearance:F1} " +
            $"attitude {game.Rotation.eulerAngles:F1} gear {game.GearDown} legs {game.damage.LegsIntact} integrity {game.damage.Integrity:F0} afloat {game.Afloat} seated {game.Local.Seated} outside {game.Outside} air {game.AirRoom} {game.damage.Pressure:F0} suit {game.OnSuit} power {game.PowerPercent:F0} " +
            $"stairs {game.steps.HatchHint} {game.steps.Deployment:F2} hatch {game.HatchAperture:F2} ramp {game.CargoRamp?.Progress:F2} cell {game.Bay?.Door?.Aperture:F2} hold {game.Bay?.CargoDoor?.Aperture:F2} fall {game.Fall?.Active} walk {game.Walk?.State} recovery {game.Recovery:F1} " +
            $"route active {game.Route.Active} assist {game.Route.Assisting} wait {game.Route.Waiting} clear {game.Route.Clear} set {game.Route.DestinationSet}";

        bool Note(bool ok,string what,bool quiet=false)
        {
            if(ok) { if(!quiet) Debug.Log("PASS "+what); return true; }
            faults++;
            Debug.Log($"PILOT MISSED while {doing}: {what}. {State()}");
            return false;
        }
        void Must(bool ok,string what) { if(!ok) throw new InvalidOperationException(what+". "+State()); Debug.Log("PASS "+what); }
        void Say(string what) => Debug.Log("PILOT "+what);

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

        IEnumerator Shot(string label,int settle=5)
        {
            yield return Frames(settle);
            var type=Type.GetType("UnityEditor.PlayModeView,UnityEditor");
            var target=(RenderTexture)type.GetField("m_TargetTexture",Any).GetValue(view);
            if(!target) { Say("no picture for "+label); yield break; }
            var copy=RenderTexture.GetTemporary(target.width,target.height,0,RenderTextureFormat.ARGB32);
            var prior=RenderTexture.active;
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(target,copy,new Vector2(1,-1),Vector2.up);
            else Graphics.Blit(target,copy);
            RenderTexture.active=copy;
            pixels.ReadPixels(new Rect(0,0,copy.width,copy.height),0,0);
            File.WriteAllBytes(Path.Combine(Output,$"{Part}-{++shots:00}-{label}.jpg"),pixels.EncodeToJPG(90));
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(copy);
            Destroy(pixels);
        }

        // One stage of the voyage. A fault ends the stage and not the run.
        IEnumerator Stage(string name,IEnumerator body)
        {
            doing=name;
            double began=Time.realtimeSinceStartupAsDouble;
            var stack=new Stack<IEnumerator>();
            stack.Push(body);
            while(stack.Count>0)
            {
                object next=null;
                try
                {
                    if(Time.realtimeSinceStartupAsDouble-began>600) throw new TimeoutException("Ten minutes in one stage. "+State());
                    if(!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    next=stack.Peek().Current;
                }
                catch(Exception error)
                {
                    faults++;
                    Debug.Log($"PILOT STOPPED while {name}: {error.Message}\n{error.StackTrace}");
                    break;
                }
                if(next is IEnumerator inner) stack.Push(inner);
                else yield return next;
            }
            Rest();
            yield return Step();
            if(faults>0 && game) yield return Stand();
            Say($"stage {name} took {Time.realtimeSinceStartupAsDouble-began:F0} s, {faults} faults so far");
        }
        IEnumerator Stand() { if(game.Paused && !game.AtTitle) game.SetPaused(false); yield return Step(); }

        IEnumerator Run()
        {
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            keys=InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            mouse=InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            if(ByPad) { pad=InputSystem.AddDevice<Gamepad>(); pad.MakeCurrent(); }
            QualitySettings.vSyncCount=0;
            Time.captureDeltaTime=Frame;
            ShaderUtil.allowAsyncCompilation=false;
            SetView();
            yield return null;
            game=Object.FindAnyObjectByType<Expedition>();
            yield return Frames(20);
            if(Part is "keys" or "pad")
            {
                yield return Stage("menu",Menu());
                yield return Stage("rooms",Rooms());
                if(!Driller && !Van) yield return Stage("cargo",Cargo());
                if(Ship.Ramped) yield return Stage("ramp",Ramp());
                yield return Stage("crew door",CrewDoor());
                yield return Stage("take off",TakeOff());
                if(Environment.GetEnvironmentVariable("PILOT_SHORT")!=null) { yield return Stage("down again",Hop()); if(Van) yield return Stage("on her belly",Belly()); goto done; }
                yield return Stage("climb",Climb());
                yield return Stage("warp",Warp());
                yield return Stage("descent",Descent());
                yield return Stage("landfall",Landfall());
                yield return Stage("abroad",Abroad());
                yield return Stage("continue",Continue());
            }
            else if(Part=="exit" && Van)
            {
                yield return Stage("menu",Menu());
                yield return Stage("helm to side door",SwiftExit());
            }
            else if(Part=="outing")
            {
                yield return Stage("entry heat",Entry());
                yield return Stage("doors in flight",Doors());
                yield return Stage("overboard",Overboard());
                yield return Stage("sea",Sea());
                yield return Stage("orbit walk",Space());
            }
            else if(Part=="slope")
            {
                // The nearest one to the first landing. The stair hangs so low there that
                // the pilot once could not step from it into the ship again.
                yield return Stage("nearest slope",Slope(.09f,.17f));
                // Her crew door is to port, west when her nose points north.
                yield return Stage("low port side",Slope(.08f,.2f,g => g.x>.08f && Mathf.Abs(g.y)<.06f));
                yield return Stage("high port side",Slope(.08f,.2f,g => g.x<-.08f && Mathf.Abs(g.y)<.06f));
                yield return Stage("nose down",Slope(.08f,.2f,g => g.y<-.08f && Mathf.Abs(g.x)<.06f));
                yield return Stage("nose up",Slope(.08f,.2f,g => g.y>.08f && Mathf.Abs(g.x)<.06f));
                yield return Stage("steep",Slope(.2f,.36f));
            }
            else if(Part=="crash")
            {
                yield return Stage("hard landing",Crash(new Vector3(0,-22,6)));
                yield return Stage("dive",Crash(new Vector3(0,-55,30)));
            }
            else if(Part=="lift")
            {
                yield return Stage("menu",Menu());
                yield return Stage("trike on the hook",Lift());
                yield return Stage("saved as it hangs",Hung());
            }
            else if(Part=="lower")
            {
                yield return Stage("menu",Menu());
                yield return Stage("set down and driven",Lowered());
            }
            else if(Part=="foam") yield return Stage("foam",Foam());
            else if(Part=="blow") yield return Stage("blow",Blow());
            else yield return Stage("crew",Crew());
            done:
            Say($"{faults} faults, hottest {hottest:F2}");
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }

        // --------------------------------------------------------- the voyage

        IEnumerator Menu()
        {
            game.OpenTitle();
            yield return Real(() => !TitleView.Current || TitleView.Current.Shown>=1,60,"the menu is up");
            Must(game.PreviewShip==Ship,"the title shows the test pilot's ship");
            if(!ByPad)
            {
                yield return Tap(Key.RightArrow,Btn.None);
                yield return Frames(10);
                Must(game.PreviewShip==Ship,"the title has no ship switcher");
            }
            yield return Frames(60);
            yield return Shot("menu");
            if(ByPad) { yield return Reach("Creative"); yield return Tap(Key.None,Btn.Cross); }
            else yield return ChooseTitle("Creative");
            Must(game.Boarding,"a new session starts");
            yield return Frames(20);
            yield return Shot("loading");
            yield return Real(Aboard,400,"the world opens");
            yield return Frames(40);
            Must(Fleet.Active==Ship && game.Model.Type==Ship && Journey.HasFlight && !game.Outside,"the pilot stands in her, saved");
            yield return Shot("arrival");
        }
        bool Aboard()
        {
            if(!game) game=Object.FindAnyObjectByType<Expedition>();
            return game && game.Crew!=null && !game.AtTitle && !game.Boarding && !game.Paused;
        }

        // A batch GameView receives device events, but GUI.Button needs an IMGUI mouse event.
        sealed class TitleWindow : EditorWindow
        {
            public Vector2 Landed;
            public Action Draw;
            void OnGUI()
            {
                if(Event.current.type==EventType.MouseDown) Landed=Event.current.mousePosition;
                Draw?.Invoke();
            }
        }

        IEnumerator ChooseTitle(string item)
        {
            var hud=game.GetComponent<Instruments>();
            var draw=typeof(Instruments).GetMethod("Menu",Any);
            var window=ScriptableObject.CreateInstance<TitleWindow>();
            try
            {
                window.position=new Rect(0,0,1300,860);
                window.ShowUtility();
                void Send(EventType type,Vector2 at) => window.SendEvent(new Event{type=type,button=0,clickCount=1,mousePosition=at});
                Vector2 Probe(float v)
                {
                    Send(EventType.MouseDown,Vector2.one*v);
                    Send(EventType.MouseUp,Vector2.one*v);
                    return window.Landed;
                }
                yield return Frames(3);
                Vector2 near=Probe(300),far=Probe(500);
                Must(far.x>near.x && far.y>near.y,"the editor takes clicks");
                var target=game.Hands.TitleTarget(item);
                Must(target.width>0,"the title offers "+item);
                float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
                var at=new Vector2(target.center.x,Screen.height-target.center.y)/scale;
                var point=Vector2.one*300+(at-near)*200/(far-near);
                var args=new object[]{target.x/scale,Screen.height/scale};
                window.Draw=()=>{ if(game.AtTitle && !game.Boarding) draw.Invoke(hud,args); };
                yield return Frames(2);
                Send(EventType.MouseDown,point);
                yield return Frames(2);
                Send(EventType.MouseUp,point);
                yield return Frames(2);
                Must((at-window.Landed).magnitude<2,$"clicked {item} at {at:F1}, landed at {window.Landed:F1}");
            }
            finally
            {
                window.Draw=null;
                window.Close();
            }
        }

        IEnumerator Reach(string what)
        {
            var goal=game.Hands.TitleTarget(what);
            for(int i=0;i<24 && !goal.Contains(game.Hands.Point);i++)
            {
                var way=goal.center-game.Hands.Point;
                yield return Tap(Key.None,i%6==5 ? way.x>0?Btn.Right:Btn.Left : Mathf.Abs(way.y)>30?way.y>0?Btn.Up:Btn.Down : way.x>0?Btn.Right:Btn.Left);
            }
            Must(goal.Contains(game.Hands.Point),$"the controller reaches {what}");
        }

        // -------------------------------------------------- the ways through her

        static float Side => Ship.Entry.Out;
        // In front of the crew door, inside, and where its stair ends.
        static Vector2 Step1 => new(Side*(Van?.95f:1.3f),Ship.Entry.Z);
        static Vector2 Foot => new(Side*(Cutter?8.6f:Van?3.3f:Driller?5f:4.7f),Ship.Entry.Z);
        // From where the shut door is in reach: the ground, or the head of the long stair.
        static Vector2 Call => new(Cutter?4.4f:Van?Side*2.95f:Foot.x,Ship.Entry.Z);
        static Vector3 Leaf(bool inside) => new(Side*(Ship.Entry.Seal-.02f),inside?1.2f:1.1f,Ship.Entry.Z);

        IEnumerator Way(params float[] xz) { for(int i=0;i<xz.Length;i+=2) yield return Walk(xz[i],xz[i+1]); }

        // The plate of a door that faces the pilot, wherever the plan has it.
        Vector3 Plate(string door)
        {
            var eye=game.eyes.transform.position;
            return ShipPlan.Load(Ship.Plan).Door(door).panels.Where(p => Vector3.Dot(eye-p.position,p.normal)>0).OrderBy(p => (p.position-eye).sqrMagnitude).First().position;
        }
        IEnumerator Slide(string door,string word,Func<float> aperture,float to)
        {
            if(aperture()==to) yield break;
            yield return Use(Plate(door),(to==1?"Open ":"Close ")+word);
            yield return Until(() => aperture()==to,4,$"{word} {(to==1?"opens":"shuts")}");
        }
        IEnumerator HelmDoor(float to=1) => Slide("Door helm","door to the helm",() => game.Bay.Door.Aperture,to);
        IEnumerator CabinDoor(float to=1) => Slide("Door cabin","door to the cabin",() => game.Bay.CargoDoor.Aperture,to);

        IEnumerator SitDown(Vector3 at,string label)
        {
            yield return Use(at,"Sit down");
            yield return Until(() => game.Seat==Expedition.Station.Window && !game.ChangingSeat,3,"the pilot sits: "+label);
            yield return Frames(20);
            yield return Shot(label);
            yield return Tap(Key.F,Btn.Triangle);
            yield return Until(() => game.Seat==Expedition.Station.Walking && !game.ChangingSeat,4,"and gets up again");
            yield return Wait(.6f);
        }

        IEnumerator SwiftExit()
        {
            yield return Helm();
            Must(game.Seat==Expedition.Station.Helm && game.Bay.Door.Aperture==1,"at Swift's helm with the inner door open");
            yield return Leave();
            var feet=game.transform.position;
            var forward=Vector3.ProjectOnPlane(game.eyes.transform.forward,Vector3.up).normalized;
            var motor=game.GetComponent<CharacterController>();
            float r=motor.radius;
            Must(!Physics.CapsuleCast(feet+Vector3.up*(r+.05f),feet+Vector3.up*(motor.height-r),r,
                forward,out var hit,1.45f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),
                $"straight path clear of walls ({hit.collider?.name})");
            held.Add(Key.W);
            yield return Until(()=>game.transform.position.x>=1,2,"walks straight to Swift's side door");
            Rest();
            yield return Frames(2);
            Must(game.OpenHatchOffered,"side door in reach without steering");
        }

        IEnumerator VanRooms()
        {
            yield return Until(() => game.Local.Seated,10,"the ship stands");
            yield return Aim(new Vector3(-1.4f,1.1f,.6f));
            yield return Shot("porch");
            yield return Use(new(-1.01f,.80f,0),"Open drawer");
            yield return Wait(1);
            yield return Shot("drawer");
            yield return Use(new(-.60f,.80f,0),"Close drawer");
            yield return Walk(.15f,.1f);
            yield return Aim(new Vector3(1.12f,1.35f,1.1f));
            Say($"at the foam: '{game.Prompt}'");
            yield return Shot("foam");
            yield return HelmDoor();
            yield return Way(-.1f,.5f,-.1f,1.62f);
            yield return Aim(new Vector3(0,.9f,3.6f));
            yield return Shot("helm-room");
            yield return Aim(new Vector3(-.74f,.82f,2.83f));
            yield return Shot("screens");
            Note(game.AirRoom==ShipAir.Room.Cabin,"the pilot stands at the helm");
            yield return SitDown(new(.74f,.49f,2.1f),"friend-seat");
            yield return Way(-.1f,1.5f,-.1f,.4f,-.15f,-.1f);
            yield return CabinDoor();
            yield return Way(-.1f,-.6f,-.1f,-1.75f);
            Note(game.AirRoom==ShipAir.Room.Cargo,"the pilot stands in the cabin");
            yield return Aim(new Vector3(-.6f,.9f,-3.6f));
            yield return Shot("cabin");
            yield return Slide("Door washroom","utility room",() => game.joinery.WetAperture,1);
            yield return Way(.05f,-1.8f,.85f,-1.8f);
            Note(game.AirRoom==ShipAir.Room.WetRoom,"the utility room has its own pressure zone");
            var plan=ShipPlan.Load(Ship.Plan);
            var plate=plan.touchPlates.Single(p=>p.fields.Contains("basin"));
            var across=Vector3.Cross(plate.up,-plate.normal).normalized;
            int at=Array.IndexOf(plate.fields,"basin");
            var tap=plate.center+across*((at-.5f*(plate.fields.Length-1))*.072f);
            yield return Aim(tap);
            yield return Tap(Key.E,Btn.Square);
            yield return Wait(.5f);
            yield return Aim(new Vector3(1.5f,.9f,-1.45f));
            yield return Shot("basin");
            Note(game.systems.IsOn("Basin tap"),"basin runs");
            yield return Aim(tap);
            yield return Tap(Key.E,Btn.Square);
            yield return Until(()=>!game.systems.IsOn("Basin tap"),1,"tap shuts");
            yield return Walk(.85f,-1.55f);
            yield return Use(plan.touch.Single(t=>t.name=="Stores drawer").grip,"Open ship stores");
            yield return Real(()=>game.Pack.Open && game.Pack.Beside==game.Stores,4,"the drawer gives access to ship stores");
            yield return Shot("stores");
            yield return Tap(Key.Escape,Btn.Circle);
            yield return Until(()=>!game.Pack.Open && game.Model.Rig.Works["stores drawer"]==1,4,"the drawer stays open when the inventory closes");
            yield return Way(.85f,-1.8f,-.1f,-1.8f);
            yield return Slide("Door washroom","utility room",() => game.joinery.WetAperture,0);
            yield return Walk(-.2f,-2.75f);
            int lies=Array.FindIndex(game.Stores.Slots,x=>x.Item==Inventory.Tool.CabinSuit);
            Must(game.Outfit==Outfit.Clothes && game.SuitSeconds==0 && lies>=0,"clothes, and one cabin suit in the hold");
            yield return Tap(Key.Tab,Btn.Up);
            yield return Real(()=>game.Pack.Open && game.Pack.Beside==game.Stores,4,"the pack opens beside the hold");
            game.Pack.Use(game,Inventory.SlotCount+lies);
            yield return Until(() => game.Outfit==Outfit.Cabin,3,"the cabin suit is on");
            Note(game.Stores.Holds(Inventory.Tool.CabinSuit)==0,"its place in the hold is free");
            Note(game.TakeOff() && game.Outfit==Outfit.Clothes && game.Pack.Store.Holds(Inventory.Tool.CabinSuit)==1,"back in everyday clothes, the suit in the pack");
            yield return Use(new(-1,.85f,-2.75f),"Lie down");
            yield return Wait(2);
            yield return Shot("bunk");
            yield return Tap(Key.F,Btn.Triangle);
            yield return Until(() => game.Seat==Expedition.Station.Walking,4,"out of the bunk");
            yield return Wait(1);
            yield return Roof();
            yield return Way(-.1f,-1.75f,-.1f,-.4f);
            Note(game.Feet.Grounded,"every room was walked");
        }

        IEnumerator Roof()
        {
            IEnumerator Climb(bool up)
            {
                yield return Use(game.Skylight.Middle,up ? "Climb out through the roof" : "Climb in");
                Note(game.Feet.AtWindow,"hands on the window frame");
                if(ByPad) left=up ? Vector2.up : Vector2.down;
                else held.Add(up ? Key.W : Key.S);
                yield return Until(()=>!game.Feet.AtWindow,5,"boots clear of the frame");
                Rest();
                yield return Wait(.5f);
            }

            yield return Walk(-.15f,-2.45f);
            yield return Use(Plate("Roof window"),"Open roof window");
            yield return Until(() => game.Skylight.Aperture==1,5,"the roof window opens");
            yield return Shot("roof-window");
            yield return Climb(true);
            Note(game.Outside && game.Feet.Grounded && game.transform.position.y>2,"the pilot stands on the roof");
            yield return Shot("on-the-roof");
            yield return Climb(false);
            Note(!game.Outside && game.Feet.Grounded,"and in the cabin again");
            yield return Use(Plate("Roof window"),"Close roof window");
            yield return Until(() => game.Skylight.Aperture==0,5,"it shuts");
        }

        IEnumerator Inner(Vector3 at)
        {
            if(!game.Bay.Door.Open) yield return Use(at,Driller?"Open workshop door":"Open engineering door");
            yield return Until(() => game.Bay.Door.Aperture==1,4,"the inner door is open");
        }

        // From the cab down to the crew door.
        IEnumerator ToHatch()
        {
            if(Van)
            {
                if(game.transform.position.z<-1.2f) { yield return Walk(-.1f,-1.75f); yield return CabinDoor(); }
                if(game.transform.position.z>1.1f) { yield return Walk(-.1f,1.62f); yield return HelmDoor(); yield return Walk(-.1f,.4f); }
                yield return Walk(Step1.x,Step1.y);
                yield break;
            }
            if(Driller)
            {
                yield return Way(-.7f,8.3f,-.9f,7.3f,-1.44f,7.18f,-1.44f,5.2f,-.6f,4.95f);
                yield return Inner(new(.27f,1.15f,4.40f));
                yield return Way(-.3f,4.92f,1,4.92f,Step1.x,Step1.y);
                yield break;
            }
            if(Cutter)
            {
                if(game.transform.position.z>7.4f) yield return Walk(0,7.4f);
                if(game.transform.position.z>-1) yield return Way(0,2.6f,0,-2);
                yield return Way(0,-4.1f,Step1.x,Step1.y);
                yield break;
            }
            yield return Walk(.1f,9.9f);
            yield return Inner(new(-.47f,2.52f,8.25f));
            yield return Way(.06f,8.6f,.06f,6.2f,Step1.x,Step1.y);
        }

        IEnumerator DrillerRooms()
        {
            yield return Until(() => game.Local.Seated,10,"the ship stands");
            yield return Walk(1.35f,5.5f);
            yield return Aim(new Vector3(.9f,1.2f,4));
            yield return Shot("lock");
            yield return Walk(1.55f,4.95f);
            yield return Use(new(2.2f,1.15f,4.18f),"Open drill room door");
            yield return Until(() => game.Bay.CargoDoor.Aperture==1,4,"the drill room opens");
            yield return Way(1.64f,4.6f,1.55f,3.78f);
            Note(game.AirRoom==ShipAir.Room.Cargo && !game.Outside,"the pilot stands in the drill room");
            yield return Aim(new Vector3(-.4f,1.2f,1.5f));
            yield return Shot("drill-room");
            yield return Way(1,3.6f,0,3.68f,-1,3.68f,-1.53f,3.6f,-1.53f,2.8f);
            yield return Aim(new Vector3(0,1.1f,2.4f));
            yield return Shot("well");
            yield return Way(-1.535f,1.55f,-1.535f,.95f,-1.535f,1.55f,-1.53f,2.8f,-1.53f,3.6f,-1,3.68f,0,3.68f,1,3.66f,1.54f,3.3f,1.535f,1.55f,1.535f,.95f);
            yield return Aim(new Vector3(.4f,1.1f,3.2f));
            yield return Shot("drums");
            yield return Way(1.535f,1.55f,1.54f,3.3f,1.2f,3.6f,1.55f,3.78f,1.64f,4.6f,1.55f,5.1f);
            yield return Use(new(2.2f,1.15f,4.18f),"Close drill room door");
            yield return Until(() => game.Bay.CargoDoor.Aperture==0,4,"and shuts");
            yield return Walk(1.1f,5);
            yield return Inner(new(.33f,1.15f,4.40f));
            yield return Way(1,4.92f,-.3f,4.92f,-.9f,5);
            yield return Aim(new Vector3(-1.2f,1,6.4f));
            yield return Shot("workshop");
            yield return Way(-1.44f,5.2f,-1.44f,7.18f,-.9f,7.3f,-.7f,8.3f);
            yield return Aim(new Vector3(0,2,10.4f));
            yield return Shot("cab");
            yield return Walk(.05f,7.95f);
            yield return Use(new(.67f,2.45f,7.62f),"Open utility room");
            yield return Until(() => game.joinery.WetAperture==1,4,"the utility room opens");
            yield return Way(.25f,8.45f,1.08f,8.45f,1.09f,7.9f,1.09f,7.46f);
            Note(game.AirRoom==ShipAir.Room.WetRoom,"the utility room has its own pressure zone");
            var plan=ShipPlan.Load(Ship.Plan);
            var tap=plan.touchPlates.Single(p=>p.fields.Contains("basin")).center;
            yield return Aim(tap);
            yield return Tap(Key.E,Btn.Square);
            yield return Wait(.5f);
            Note(game.systems.IsOn("Basin tap"),"basin runs");
            yield return Aim(plan.Washroom.drain);
            yield return Shot("basin");
            yield return Aim(tap);
            yield return Tap(Key.E,Btn.Square);
            Note(!game.systems.IsOn("Basin tap"),"tap shuts");
            yield return Use(plan.touch.Single(t=>t.name=="Stores drawer").grip,"Open ship stores");
            yield return Real(()=>game.Pack.Open && game.Pack.Beside==game.Stores,4,"the drawer gives access to ship stores");
            yield return Shot("stores");
            yield return Tap(Key.Escape,Btn.Circle);
            yield return Until(()=>!game.Pack.Open && game.Model.Rig.Works["stores drawer"]==1,4,"the drawer stays open when the inventory closes");
            yield return Way(1.09f,7.9f,1.08f,8.45f,.25f,8.45f,.05f,7.95f);
            yield return Use(new(.67f,2.45f,7.62f),"Close utility room");
            yield return Until(() => game.joinery.WetAperture==0,4,"and shuts again");
            yield return Walk(-.19f,7.35f);
            yield return Use(new(0,2.68f,5.7f),"Sit at the drill window");
            yield return Until(() => game.Seat==Expedition.Station.Window && !game.ChangingSeat,3,"the pilot sits over the drill");
            yield return Frames(20);
            yield return Shot("drill-seat");
            yield return Tap(Key.F,Btn.Triangle);
            yield return Until(() => game.Seat==Expedition.Station.Walking && !game.ChangingSeat,4,"and gets up again");
            yield return Walk(-.19f,7.2f);
            yield return Use(new(1,2.62f,6.3f),"Lie down");
            yield return Wait(2);
            yield return Shot("bunk");
            yield return Tap(Key.F,Btn.Triangle);
            yield return Until(() => game.Seat==Expedition.Station.Walking,4,"out of the bunk");
            yield return Wait(1);
            yield return Walk(-.7f,8.3f);
            Note(game.Feet.Grounded,"every room was walked");
        }

        IEnumerator CutterRooms()
        {
            yield return Until(() => game.Local.Seated,10,"the ship stands");
            yield return Way(.3f,4,.67f,3.6f);
            yield return Shot("cabin");
            yield return Use(new(2.674f,.4775f,3.5825f),"Sit on the settee");
            yield return Until(() => game.Seat==Expedition.Station.Window && !game.ChangingSeat,3,"the pilot sits on the settee");
            yield return Shot("settee");
            yield return Tap(Key.F,Btn.Triangle);
            yield return Until(() => game.Seat==Expedition.Station.Walking && !game.ChangingSeat,4,"and gets up again");
            yield return Way(0,4.8f,-1.1f,6.6f);
            yield return Use(new(-2.3f,.606f,6.7f),"Lie down");
            yield return Wait(2);
            yield return Shot("berth");
            yield return Tap(Key.F,Btn.Triangle);
            yield return Until(() => game.Seat==Expedition.Station.Walking,4,"out of the berth");
            yield return Wait(1);
            yield return Way(0,6,0,7.6f);
            yield return Aim(new Vector3(.3f,1.3f,11));
            yield return Shot("cab");
            yield return Way(0,-2,-.1f,-3.31f);
            yield return Use(KestrelPlates.Washroom[0].position,"Open utility room");
            yield return Until(() => game.joinery.WetAperture==1,4,"the utility room opens");
            yield return Walk(-2.075f,-3.552f);
            Note(game.AirRoom==ShipAir.Room.WetRoom,"the utility room has its own pressure zone");
            yield return Use(new(-2.947f,.828f,-3.552f),"Open ship stores");
            yield return Real(()=>game.Pack.Open && game.Pack.Beside==game.Stores,4,"the drawer gives access to ship stores");
            yield return Shot("stores");
            yield return Tap(Key.Escape,Btn.Circle);
            yield return Until(()=>!game.Pack.Open && game.joinery.FittingOpen(0),4,"the drawer stays open when the inventory closes");
            yield return Walk(-.1f,-3.31f);
            yield return Use(KestrelPlates.Washroom[0].position,"Close utility room");
            yield return Until(() => game.joinery.WetAperture==0,4,"and shuts again");
            yield return Walk(0,-4.3f);
            yield return Use(new(.2f,1.2f,-5.573f),"Open engineering door");
            yield return Until(() => game.Bay.Door.Aperture==1,4,"the engineering door opens");
            yield return Walk(0,-7.2f);
            Note(game.AirRoom==ShipAir.Room.Engineering,"the pilot stands in the engine room");
            yield return Shot("engine-room");
            yield return Walk(0,-4.3f);
            yield return Use(new(.72f,1.2f,-5.573f),"Close engineering door");
            yield return Until(() => game.Bay.Door.Aperture==0,4,"and shuts again");
        }

        static Shipment BoxAt(int slot,Vector3 at)
        {
            var job=Shipment.EmptyBox();
            (job.Id,job.Slot,job.Stage,job.LoadedOnce,job.Condition,job.Rest,job.Turn)=(Guid.NewGuid().ToString("N"),slot,FreightStage.Secured,true,0,at,Quaternion.identity);
            return job;
        }

        // One case by hand, and one by the crane of a ship that has one.
        IEnumerator Cargo()
        {
            bool crane=Ship.Craned;
            var from=crane ? new Vector3(.5f,.18f,.7f) : new(-1.2f,.2f,1);
            var to=crane ? new Vector3(1.35f,.02f,-1.3f) : new(-1.9f,.02f,3);
            var jobs=new List<Shipment>{ BoxAt(0,from) };
            if(crane) jobs.Add(BoxAt(1,new(.9f,.18f,1.9f)));
            Must(game.Manifest.Restore(jobs.ToArray(),5000),"cases stand aboard");
            if(crane) yield return Way(0,3,-.3f,.7f); else yield return Walk(0,1.2f);
            yield return Aim(from);
            Say($"over a case: '{game.Prompt}'");
            yield return Tap(Key.E,Btn.Square);
            yield return Wait(.6f);
            Note(game.Manifest.CarriedBy(game.FreightPeer)!=null,"the case is in hand");
            if(crane) yield return Walk(.2f,-.6f); else yield return Way(0,2.6f,-.6f,2.6f);
            yield return Aim(to);
            Say($"before the spot: '{game.Prompt}'");
            yield return Shot("case-preview");
            yield return Tap(Key.E,Btn.Square);
            yield return Wait(1);
            Note(game.Manifest.CarriedBy(game.FreightPeer)==null && game.Manifest.SecuredCount==jobs.Count,$"it stands at {game.Manifest[0].Rest:F2}");
            yield return Shot("case-down");
            if(!crane) yield break;
            yield return Way(0,.6f,0,2.6f,.65f,3.8f);
            var hoist=game.Cargo.Crane;
            yield return Use(hoist.Control,"Drive the crane");
            yield return Wait(.4f);
            Must(game.Craning,"the pilot drives the crane");
            yield return Aim(new Vector3(.9f,.4f,1.9f));
            yield return Haul(hoist,.9f,1.9f);
            yield return Drop(hoist,1.8f);
            yield return Tap(Key.F,Btn.Square);
            yield return Wait(.6f);
            Note(game.Manifest.Hoisted?.Slot==1,"the case hangs on the hook");
            yield return Drop(hoist,.5f);
            yield return Shot("crane");
            yield return Haul(hoist,1.35f,.2f);
            yield return Wait(1);
            yield return Drop(hoist,1.8f);
            yield return Tap(Key.F,Btn.Square);
            yield return Wait(1.5f);
            Note(game.Manifest.Hoisted==null && game.Manifest[1].Rest.y<.3f,$"and stands at {game.Manifest[1].Rest:F2}");
            yield return Drop(hoist,.2f);
            yield return Tap(Key.E,Btn.Circle);
            yield return Wait(.5f);
            Note(!game.Craning,"hands off the crane");
            yield return Shot("crane-done");
            yield return Walk(0,3.4f);
        }

        // The trike from the ramp into the hold on the crane, saved on the way, and driven.
        IEnumerator Lift()
        {
            yield return Within();
            yield return Way(1.2f,1,1.2f,-7.15f);
            yield return Use(new(2.17f,1.17f,-8.305f),"stern");
            yield return Until(() => game.CargoRamp.Open,20,"the ramp comes down");
            Must(Load.Lands(new Vector3(.2f,.3f,-10.4f),Quaternion.identity,out var spot,out _) && Load.Place(spot.position,spot.rotation),"the trike stands on the ramp");
            yield return Way(1.2f,-4,.65f,3.8f);
            yield return Use(game.Cargo.Crane.Control,"Take the crane control");
            yield return Wait(.6f);
            Must(game.CraneDriving,"the pilot drives the crane");
            yield return Hooked();
            yield return Shot("lens-hung");
            Must(!Load.Docked && game.VehicleOnRamp,"it hangs over the ramp, which waits");
            var saved=TrikeRecord.Capture(Load);
            Note(saved.Parked && saved.Valid(game.Hull.Garage),$"a save over the ramp stands it in the hold at {saved.Position:F2}");
            yield return Look("over-the-ramp");
            yield return Haul(game.Cargo.Crane,1.2f,-9.4f);
            yield return Haul(game.Cargo.Crane,1.2f,-1.2f);
            yield return Look("in-the-hold");
            // The front wall stops it by its own length, not by that of a case.
            Press(Key.W,Btn.None,true);
            yield return Wait(8);
            Rest();
            yield return Wait(1);
            float nose=Load.Root.position.z+Load.Spec.Shape.BayEnd;
            Note(nose is >3 and <4.6f,$"its nose stops at {nose:F2}");
            yield return Haul(game.Cargo.Crane,1.2f,-1.2f);
        }

        IEnumerator Within()
        {
            yield return Until(() => game.Local.Seated,10,"the ship stands");
            yield return Walk(0,5.6f);
            yield return Use(new(0,1.2f,4.6f),"Open cargo bulkhead");
            yield return Until(() => game.Bay.CargoDoor.Aperture==1,4,"the hold door opens");
            yield return Walk(.3f,3.6f);
        }

        // The trike, or what a trial lifts instead.
        static bool Rover => Environment.GetEnvironmentVariable("PILOT_LOAD")=="Drover" || Environment.GetEnvironmentVariable("PILOT_CREW")=="hoist";
        Vehicle Load => Rover ? game.Drover : game.Trike;

        IEnumerator Hooked()
        {
            var hoist=game.Cargo.Crane;
            var ring=Load.Root.TransformPoint(Load.Ring);
            yield return Haul(hoist,ring.x,ring.z);
            yield return Shot("lens-over");
            Say($"over the vehicle: '{game.Prompt}'");
            Press(Key.F,Btn.Square,true);
            yield return Until(() => game.Cargo.Hanging==Load,12,"the vehicle hangs on the hook");
            Press(Key.F,Btn.Square,false);
            float low=Load.Root.position.y;
            yield return Wait(3);
            Note(Load.Root.position.y>low+.3f && Load.Root.up.y>.99f,$"it comes up from {low:F2} to {Load.Root.position.y:F2} and hangs level");
        }

        // With his own eyes, and back to the lens.
        IEnumerator Look(string label)
        {
            yield return Tap(Key.V,Btn.R3);
            yield return Wait(.7f);
            yield return Aim(Load.Root.position+Vector3.up*.6f);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=false;
            yield return Shot(label);
            hud.enabled=true;
            yield return Tap(Key.V,Btn.R3);
            yield return Wait(.7f);
        }

        IEnumerator Hung()
        {
            Must(game.Cargo.Hanging==Load,"it still hangs");
            var at=Load.Root.position;
            float weight=game.Mass.Kilograms;
            yield return Wait(21);
            Must(Journey.Available && Journey.SavedShip==Ship,"the flight is in the save");
            UnityEngine.SceneManagement.SceneManager.LoadScene(game.gameObject.scene.buildIndex);
            game=null;
            yield return Frames(6);
            yield return Real(() => { if(!game) game=Object.FindAnyObjectByType<Expedition>(); return game && game.Crew!=null; },60,"the menu is a scene away");
            yield return Frames(20);
            if(!game.AtTitle) game.OpenTitle();
            yield return Frames(10);
            yield return Real(() => !TitleView.Current || TitleView.Current.Shown>=1,60,"the menu is back");
            yield return Tap(Key.Enter,Btn.None);
            yield return Real(Aboard,400,"the saved flight opens");
            yield return Frames(40);
            var now=Load.Root.position;
            Must(Load.Docked && new Vector2(now.x-at.x,now.z-at.z).magnitude<.2f && Mathf.Abs(now.y)<.1f,$"the trike hung at {at:F2} and stands at {now:F2}");
            Note(Mathf.Abs(game.Mass.Kilograms-weight)<5,$"the ship weighed {weight:F0} kg with it on the hook and {game.Mass.Kilograms:F0} with it on the deck");
        }

        IEnumerator Lowered()
        {
            yield return Within();
            var hoist=game.Cargo.Crane;
            yield return Way(.65f,3.8f);
            yield return Use(hoist.Control,"Take the crane control");
            yield return Wait(.6f);
            Must(game.CraneDriving,"the pilot drives the crane");
            yield return Hooked();
            yield return Haul(hoist,Rover ? 1.2f : .9f,.4f);
            yield return Shot("lens-down");
            Press(Key.F,Btn.Square,true);
            yield return Until(() => game.Cargo.Hanging==null,12,"the hook lets go");
            Press(Key.F,Btn.Square,false);
            yield return Wait(2);
            Must(Load.Docked,$"the trike stands in the hold at {Load.Root.position:F2}");
            yield return Look("set-down");
            yield return Tap(Key.E,Btn.Circle);
            yield return Wait(.6f);
            var beside=Load.Root.position;
            yield return Way(Rover ? .1f : -.5f,2.6f,beside.x-1.2f,beside.z);
            yield return Aim(beside+Vector3.up*.6f);
            Say($"beside it: '{game.Prompt}'");
            yield return Tap(Key.F,Btn.Square);
            yield return Wait(1);
            Must(Load.Riding,"the pilot sits on it");
            yield return Tap(Key.I,Btn.None);
            Press(Key.S,Btn.None,true);
            yield return Wait(1.5f);
            Rest();
            yield return Wait(1);
            Note((Load.Root.position-beside).magnitude>.5f,$"and drives to {Load.Root.position:F2}");
            yield return Shot("driven");
        }

        IEnumerator Haul(ICrane hoist,float x,float z,float near=.06f)
        {
            for(float t=0;t<24;t+=Frame)
            {
                var e=new Vector3(x-hoist.Pose.At.x,0,z-hoist.Pose.At.y);
                if(Mathf.Abs(e.x)<near && Mathf.Abs(e.z)<near) break;
                // Brake early, she runs on.
                // The keys are the axes of the ship, whichever way he looks.
                var local=new Vector3(Mathf.Abs(e.x)<near?0:e.x,0,Mathf.Abs(e.z)<near?0:e.z);
                if(ByPad) left=Vector2.ClampMagnitude(new Vector2(local.x,local.z)*1.6f,1);
                else
                {
                    bool on=(int)(t/Frame)%6<Mathf.Clamp((int)(local.magnitude*9),1,6);
                    Hold(Key.W,on && local.z>.04f); Hold(Key.S,on && local.z<-.04f); Hold(Key.D,on && local.x>.04f); Hold(Key.A,on && local.x<-.04f);
                }
                yield return Step();
            }
            Rest();
            yield return Wait(.6f);
        }

        IEnumerator Drop(ICrane hoist,float to)
        {
            bool down=to>hoist.Pose.Drop;
            Press(down?Key.LeftCtrl:Key.Space,down?Btn.L2:Btn.R2,true);
            float was=-1;
            int still=0;
            for(float t=0;t<5 && still<13 && (down?hoist.Pose.Drop<to:hoist.Pose.Drop>to);t+=Frame)
            {
                yield return Step();
                still=Mathf.Abs(was-hoist.Pose.Drop)<1e-5f?still+1:0;
                was=hoist.Pose.Drop;
            }
            Rest();
            yield return Frames(4);
        }

        IEnumerator Rooms()
        {
            if(Van) { yield return VanRooms(); yield break; }
            if(Driller) { yield return DrillerRooms(); yield break; }
            if(Cutter) { yield return CutterRooms(); yield break; }
            yield return Until(() => game.Local.Seated,10,"the ship stands");
            yield return Walk(-.6f,6.1f);
            yield return Shot("lock");
            yield return Walk(0,6);
            yield return Use(new(.06f,1.3f,7.72f),"Open engineering door");
            yield return Until(() => game.Bay.Door.Aperture==1,4,"the cell door opens");
            yield return Walk(.06f,7.6f);
            yield return Walk(.1f,9.9f);
            yield return Shot("cell");
            yield return Use(new(.94f,1.87f,9.9f),"Sit at the table");
            yield return Until(() => game.Seat==Expedition.Station.Window,3,"the pilot sits at the table");
            yield return Wait(.5f);
            yield return Shot("table");
            yield return Tap(Key.E,Btn.Square);
            yield return Until(() => game.Seat==Expedition.Station.Walking,3,"and stands up again");
            yield return Wait(.6f);
            yield return Walk(.15f,10.75f);
            var plan=game.Model.Rig.Plan;
            var seal=plan.Door("Toilet door").panels[0].position;
            yield return Use(seal,"Open utility room");
            yield return Until(() => game.joinery.WetAperture==1,4,"the utility room opens");
            yield return Way(-.66f,10.74f,-.88f,10.45f);
            Note(game.AirRoom==ShipAir.Room.WetRoom,"the utility room has its own pressure zone");
            var basin=plan.touchPlates.Single(p=>p.name=="Water").center;
            yield return Aim(basin);
            yield return Tap(Key.E,Btn.Square);
            yield return Wait(.5f);
            Note(game.systems.IsOn("Basin tap"),"the basin runs");
            yield return Tap(Key.E,Btn.Square);
            Note(!game.systems.IsOn("Basin tap"),"the tap shuts");
            yield return Use(plan.touch.Single(t=>t.name=="Stores drawer").grip,"Open ship stores");
            yield return Real(()=>game.Pack.Open && game.Pack.Beside==game.Stores,4,"the drawer gives access to ship stores");
            yield return Shot("stores");
            yield return Tap(Key.Escape,Btn.Circle);
            yield return Until(()=>!game.Pack.Open && game.joinery.FittingOpen(Joinery.StoreSlot(plan)),4,"the drawer stays open when the inventory closes");
            yield return Aim(new Vector3(-1.352f,2.778f,10.54f));
            Say($"at the blind: '{game.Prompt}' '{game.Target}'");
            int shade=game.joinery.Shade;
            yield return Tap(Key.E,Btn.Square);
            yield return Wait(4);
            Note(game.joinery.Shade!=shade,"the blind moves");
            yield return Shot("blind");
            yield return Way(-.66f,10.74f,.15f,10.78f);
            yield return Use(seal,"Close utility room");
            yield return Walk(.05f,12.9f);
            yield return Shot("cab");
            yield return Walk(.1f,9.9f);
            yield return Walk(.06f,8.6f);
            yield return Walk(.06f,6.2f);
            yield return Walk(0,5.6f);
            yield return Use(new(0,1.2f,4.6f),"Open cargo bulkhead");
            yield return Until(() => game.Bay.CargoDoor.Aperture==1,4,"the hold door opens");
            yield return Walk(0,3.4f);
            yield return Shot("hold");
            Note(game.AirRoom==ShipAir.Room.Cargo,"every room was walked");
        }

        IEnumerator Ramp()
        {
            yield return Walk(1.2f,-7.15f);
            yield return Use(new(2.17f,1.17f,-8.305f),"stern");
            yield return Until(() => game.CargoRamp.Open,20,"the ramp comes down");
            yield return Walk(0,-7);
            yield return Aim(new Vector3(0,.3f,-30));
            yield return Shot("ramp-open");
            yield return Walk(0,-11.4f);
            float tip=game.CargoRamp.Tip.z;
            yield return Walk(0,tip-3);
            Note(game.Outside && game.Feet.Grounded,"the pilot stands on the ground behind her");
            yield return Aim(new Vector3(0,2,0));
            yield return Shot("stern");
            yield return Walk(0,-7.0f);
            yield return Walk(1.2f,-7.15f);
            Note(!game.Outside,"back up the ramp");
            yield return Use(new(2.17f,1.17f,-8.305f),"Raise and seal");
            yield return Until(() => game.CargoRamp.Safe,20,"the ramp shuts");
            yield return Walk(0,3.4f);
            yield return Walk(0,5.6f);
        }

        IEnumerator CrewDoor()
        {
            if(Driller || Cutter || Van) yield return ToHatch(); else yield return Walk(Step1.x,Step1.y);
            yield return Use(Leaf(true),"Open side door");
            yield return Until(() => game.HatchAperture==1,5,"the crew door opens");
            yield return Shot("crew-door");
            if(Van)
            {
                yield return Walk(.95f,.1f);
                yield return SitDown(new(1.6f,0,.1f),"sill");
            }
            game.SetHabit(ShipAir.Control.Hatch,true);
            yield return Walk(Foot.x,Foot.y);
            Note(game.Outside && game.Feet.Grounded,"down the stair");
            yield return Until(() => game.HatchAperture==0,8,"set to close behind, the door shuts");
            yield return Way(Side*(Van?4.5f:10),Van?1:12,Side*(Van?5:10),Van?6:12);
            yield return Aim(new Vector3(0,Van?.8f:2,Van?0:2));
            yield return Shot("beside");
            if(Van)
            {
                yield return Way(0,8.5f,-5,6);
                yield return Aim(new Vector3(0,.8f,0));
                yield return Shot("nose-and-port");
                yield return Way(-4.2f,1,-3.9f,-1.4f);
                yield return Aim(Ship.Port.Seat);
                Note(game.Prompt.Contains("power cable"),"the cable socket takes precedence over the slings");
                yield return Shot("socket");
                yield return Way(-5,-6,0,-9);
                yield return Aim(new Vector3(0,.8f,-3));
                yield return Shot("stern");
                yield return Way(5,-6,5,0);
            }
            if(Driller)
            {
                yield return Walk(6,3.86f,.3f);
                yield return Walk(3.75f,3.86f,.25f);
                yield return Use(new(2.8f,.6f,3.86f),"Climb to the deck");
                yield return Wait(3);
                Note(game.Outside && game.Feet.Grounded && game.transform.position.y>2,"the pilot stands on her deck");
                yield return Wait(3);
                yield return Walk(1.76f,.4f);
                yield return Way(1.79f,-.2f,1.79f,-1.3f,1.76f,-4);
                yield return Aim(new Vector3(0,3,3));
                yield return Shot("deck");
                yield return Way(1.79f,-1.3f,1.79f,-.2f,1.76f,.4f,1.76f,3.75f);
                yield return Use(new(2.8f,.8f,3.86f),"Climb down");
                yield return Wait(3);
                Note(game.Outside && game.Feet.Grounded && game.transform.position.y<0,"and on the ground again");
            }
            yield return Walk(Foot.x,Foot.y);
            yield return Walk(Call.x,Call.y);
            yield return Use(Leaf(false),"Open side door");
            yield return Until(() => game.HatchAperture==1,5,"it opens from outside");
            yield return Walk(Step1.x,Step1.y);
            Note(!game.Outside,"and in again");
            yield return Until(() => game.HatchAperture==0,8,"all shut");
            game.SetHabit(ShipAir.Control.Hatch,false);
        }

        IEnumerator Helm()
        {
            if(game.Seat==Expedition.Station.Helm) yield break;
            if(Van)
            {
                if(game.transform.position.z<-1.2f) { yield return Walk(-.1f,-1.75f); yield return CabinDoor(); yield return Walk(-.1f,-.4f); }
                if(game.transform.position.z<1.2f) { yield return Walk(.1f,.1f); yield return HelmDoor(); yield return Way(-.1f,.5f,-.1f,1.62f); }
                yield return Use(KestrelHelm.Seat+new Vector3(.05f,.56f,.05f),"Take the helm");
                yield return Until(() => game.Seat==Expedition.Station.Helm && !game.ChangingSeat,3,"at the helm");
                yield break;
            }
            if(Driller)
            {
                if(game.transform.position.y<1)
                {
                    yield return Walk(1.1f,5);
                    yield return Inner(new(.33f,1.15f,4.40f));
                    yield return Way(1,4.92f,-.3f,4.92f,-.9f,5,-1.44f,5.2f,-1.44f,7.18f,-.9f,7.3f);
                }
                yield return Walk(-.55f,8.35f);
                yield return Use(KestrelHelm.Seat+Vector3.up*.8f,"Take the helm");
                yield return Until(() => game.Seat==Expedition.Station.Helm && !game.ChangingSeat,3,"at the helm");
                yield break;
            }
            if(Cutter)
            {
                if(game.transform.position.z<-3) yield return Way(0,-4.1f,0,-2);
                yield return Way(0,7.4f,.05f,8.2f);
                yield return Use(KestrelHelm.Seat+Vector3.up*.8f,"Take the helm");
                yield return Until(() => game.Seat==Expedition.Station.Helm && !game.ChangingSeat,3,"at the helm");
                yield break;
            }
            // From the hold or the lock.
            if(game.transform.position.z<4.4f) { yield return Walk(0,3.4f); if(!game.Bay.CargoDoor.Open) yield return Use(new(0,1.2f,4.6f),"Open cargo bulkhead"); yield return Wait(2.5f); yield return Walk(0,5.6f); }
            if(game.transform.position.z<7.6f)
            {
                yield return Walk(0,6);
                if(!game.Bay.Door.Open) yield return Use(new(.06f,1.3f,7.72f),"Open engineering door");
                yield return Until(() => game.Bay.Door.Aperture==1,4,"the way to the cab is open");
                yield return Walk(.06f,7.7f);
            }
            yield return Walk(.05f,12.95f);
            yield return Use(KestrelHelm.Seat+Vector3.up*.8f,"Take the helm");
            yield return Until(() => game.Seat==Expedition.Station.Helm && !game.ChangingSeat,3,"at the helm");
        }

        IEnumerator Leave()
        {
            if(game.Seat!=Expedition.Station.Helm) yield break;
            yield return Tap(Key.F,Btn.Triangle,ByPad && game.Flying?30:2);
            yield return Until(() => game.Seat==Expedition.Station.Walking && !game.ChangingSeat,4,"the pilot gets up");
        }

        IEnumerator Engines()
        {
            if(!game.EngineOn) yield return Tap(Key.I,Btn.Left);
            yield return Until(() => game.EngineSpool>=1,40,"the engines run");
        }

        IEnumerator TakeOff()
        {
            yield return Helm();
            yield return Shot("helm");
            yield return Engines();
            Press(Key.Space,Btn.R2,true);
            yield return Until(() => game.Hovering && game.Altitude>60,40,"she lifts off");
            yield return Shot("lifted",0);
            yield return Until(() => game.Altitude>300,40,"and climbs");
            Press(Key.Space,Btn.R2,false);
            if(game.GearDown) yield return Tap(Key.L,Btn.Up);
            yield return Until(() => !game.GearDown,6,"the legs fold");
            Press(Key.W,Btn.None,true);
            left=new(0,1);
            yield return Wait(6);
            Press(Key.W,Btn.None,false);
            left=Vector2.zero;
            yield return Shot("cruise",0);
            yield return Tap(Key.V,Btn.R3);
            yield return Frames(20);
            if(Van)
            {
                Press(Key.W,Btn.None,true);
                yield return Wait(3);
                yield return Shot("engines-push",0);
                Press(Key.W,Btn.None,false);
                yield return Wait(2);
            }
            yield return Shot("outside-view",0);
            yield return Tap(Key.V,Btn.R3);
        }

        // Down with the legs in, out and in, and up again on the legs.
        IEnumerator Belly()
        {
            yield return Helm();
            yield return Engines();
            Press(Key.Space,Btn.R2,true);
            yield return Until(() => game.Hovering && game.Altitude>120,40,"up once more");
            Press(Key.Space,Btn.R2,false);
            if(game.GearDown) yield return Tap(Key.L,Btn.Up);
            yield return Until(() => !game.GearDown,6,"the legs are in");
            yield return Tap(Key.X,Btn.Circle,20);
            yield return Until(() => game.PilotSpeed<2,20,"she stands in the air");
            Press(Key.C,Btn.L2,true);
            for(float t=0;t<90 && game.Hovering && !game.Lost;t+=Frame) yield return Step();
            Press(Key.C,Btn.L2,false);
            yield return Wait(4);
            Say($"on her belly: hover {game.Hovering}, legs {game.damage.LegsIntact}, integrity {game.damage.Integrity:F0}, tilt {Vector3.Angle(game.Rotation*Vector3.up,Vector3.up):F1}, prone {game.Local.Prone}, buried {game.Local.Buried:F2}, speed {game.PilotSpeed:F2}, '{game.Message}' '{game.Stuck}'");
            yield return Tap(Key.V,Btn.R3);
            yield return Frames(30);
            yield return Shot("belly",0);
            yield return Tap(Key.V,Btn.R3);
            yield return Leave();
            yield return ToHatch();
            yield return Aim(Leaf(true));
            Say($"at the door on her belly: '{game.Prompt}' '{game.steps.HatchHint}'");
            yield return Shot("belly-door");
            yield return Tap(Key.E,Btn.Square);
            yield return Wait(4);
            Say($"door {game.HatchAperture:F2}, outside {game.Outside}");
            if(!game.Outside) yield return Walk(Foot.x,Foot.y,.5f);
            Note(game.Outside,"out beside her on her belly");
            yield return Shot("belly-beside");
            yield return Aim(Leaf(false));
            Say($"back: '{game.Prompt}'");
            if(game.HatchAperture<1) { yield return Tap(Key.E,Btn.Square); yield return Wait(4); }
            if(game.Outside) yield return Walk(Step1.x,Step1.y,.3f);
            Note(!game.Outside,"and in again");
            yield return Helm();
            yield return Engines();
            yield return Tap(Key.L,Btn.Up);
            yield return Wait(8);
            Say($"after the leg key: gear {game.GearDown}, legs {game.damage.LegsIntact}, height {game.Local.Position.y:F2}, seated {game.Local.Seated}, prone {game.Local.Prone}, '{game.Message}'");
            yield return Tap(Key.V,Btn.R3);
            yield return Frames(30);
            yield return Shot("on-her-legs-again",0);
            yield return Tap(Key.V,Btn.R3);
            Press(Key.Space,Btn.R2,true);
            yield return Until(() => game.Hovering && game.Altitude>60,60,"and she flies on");
            Press(Key.Space,Btn.R2,false);
        }

        // Back onto the ground beside where she stood, without the long way.
        IEnumerator Hop()
        {
            yield return Shot("over-land",0);
            yield return SetDown();
            yield return Shot("landed");
            Note(game.damage.LegsIntact==4 && game.Local.Seated,"she stands on her four legs");
            yield return Leave();
            yield return CrewDoor();
        }

        IEnumerator Climb()
        {
            hottest=0;
            Press(Key.Space,Btn.R2,true);
            yield return Until(() => game.Altitude>12000,120,"through the clouds");
            yield return Shot("high",0);
            yield return Until(() => game.InOrbit,200,"out of the air");
            yield return Until(() => game.Altitude>120000,120,"up to orbit");
            Press(Key.Space,Btn.R2,false);
            Say($"hottest on the way up {hottest:F2}, legs {game.damage.LegsIntact}, integrity {game.damage.Integrity:F0}");
            yield return Tap(Key.X,Btn.Circle,20);
            yield return Until(() => game.PilotSpeed<30,60,"she holds in orbit");
            yield return Shot("orbit");
        }

        IEnumerator Warp()
        {
            int home=OceanWorld.World;
            for(int way=1;way<OceanWorld.WorldCount && !game.Route.Active;way++)
            {
                int world=(home+way)%OceanWorld.WorldCount;
                yield return Tap(Key.M,Btn.Touch);
                yield return Frames(6);
                Must(game.Map.Open,"the map opens at the helm");
                for(int i=0;i<OceanWorld.WorldCount && game.Map.SelectedWorld!=world;i++)
                    if(ByPad) yield return Tap(Key.None,Btn.R1);
                    else yield return Click(game.Map.WorldPixel(world));
                Note(game.Map.SelectedWorld==world,"the map selects "+OceanWorld.Name(world));
                yield return Frames(4);
                if(!game.Route.DestinationSet || game.Route.TargetWorld!=world) yield return Click(game.Map.WaypointButton.center);
                yield return Frames(4);
                if(way==1) yield return Shot("map");
                Note(game.Route.DestinationSet && game.Route.TargetWorld==world,"a course to "+OceanWorld.Name(world));
                yield return Tap(Key.M,Btn.Touch);
                yield return Frames(4);
                Note(!game.Map.Open,"the map closes");
                yield return Tap(Key.J,Btn.Right,ByPad?30:2);
                Say($"asked for the warp to {OceanWorld.Name(world)}: '{game.Message}' assisting {game.Route.Assisting} waiting {game.Route.Waiting} active {game.Route.Active} clear {game.Route.Clear} eclipsed {game.Route.Eclipsed}");
                if(!game.Route.Assisting && !game.Route.Active) continue;
                yield return Shot("align");
                for(float t=0;t<500 && !game.Route.Active && game.Route.Assisting;t+=Frame) yield return Step();
                Say($"the turn ended with active {game.Route.Active} after waiting, '{game.Message}'");
            }
            Must(game.Route.Active,"the warp begins");
            int target=game.Route.TargetWorld;
            yield return Until(() => game.Route.Progress>.3f || !game.Route.Active,200,"under way");
            yield return Shot("warp",0);
            yield return Until(() => !game.Route.Active,400,"the crossing ends");
            Must(OceanWorld.World==target && game.InOrbit && !game.Lost && target!=home,$"in orbit around {OceanWorld.Name(target)}");
            yield return Shot("arrived");
        }

        IEnumerator Descent()
        {
            hottest=0;
            yield return Listed(Key.R,Act.Level);
            yield return Wait(4);
            bool seen=false,glow=false;
            Press(Key.C,Btn.L2,true);
            for(float t=0;t<400 && game.Altitude>1600;t+=Frame)
            {
                yield return Step();
                if(!glow && Heat>.25f) { glow=true; yield return Wait(1.5f); yield return Shot("entry",0); }
                if(!seen && game.Altitude<14000) { seen=true; yield return Shot("below",0); }
            }
            Press(Key.C,Btn.L2,false);
            Must(!game.InOrbit && game.Altitude<=1700 && !game.Lost,"down through the air of "+OceanWorld.Name(OceanWorld.World));
            Say($"hottest on the way down {hottest:F2}, integrity {game.damage.Integrity:F0}, legs {game.damage.LegsIntact}");
            yield return Tap(Key.X,Btn.Circle,20);
            yield return Until(() => game.PilotSpeed<3,60,"she stops in the air");
            yield return Shot("over-new-world");
        }

        // The nearest dry clearing that a pilot would pick by eye.
        bool Clearing(double reach,Func<int,int,bool> fit,out double east,out double north)
        {
            (east,north)=(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius);
            for(double r=0;r<reach;r+=r<6000?150:500)
                for(int i=0,n=Mathf.Max(1,(int)(r/250));i<n;i++)
                {
                    double a=2*Math.PI*i/n;
                    int x=(int)((east+r*Math.Sin(a))/4)*4, z=(int)((north+r*Math.Cos(a))/4)*4;
                    if(!fit(x,z)) continue;
                    (east,north)=(x,z);
                    return true;
                }
            return false;
        }

        IEnumerator Steer(double east,double north,float height)
        {
            // Turn, go, brake, as one does with a mark on the windscreen.
            for(float t=0;t<400;t+=Frame)
            {
                double x=east-game.Latitude*OceanWorld.Radius, z=north-game.SurfaceAngle*OceanWorld.Radius;
                float far=(float)Math.Sqrt(x*x+z*z);
                if(far<30) break;
                float error=Mathf.DeltaAngle(game.Attitude.x,(float)(Math.Atan2(x,z)*Mathf.Rad2Deg));
                bool go=Mathf.Abs(error)<8 && far>ProximityFlight.BrakeDistance(game.PilotSpeed)*1.3f+20;
                bool stop=!go && game.PilotSpeed>4;
                if(ByPad)
                {
                    right=new(Mathf.Clamp(error/12,-1,1),0);
                    left=new(0,go?far<200?.4f:1:0);
                    if(stop && !game.Holding) pressed.Add(Btn.Circle); else pressed.Remove(Btn.Circle);
                }
                else
                {
                    Hold(Key.RightArrow,error>1.5f);
                    Hold(Key.LeftArrow,error<-1.5f);
                    Hold(Key.W,go);
                    Hold(Key.X,stop);
                }
                float low=game.Local.Clearance;
                Press(Key.Space,Btn.R2,low<height*.7f);
                yield return Step();
            }
            Rest();
            if(!game.Holding) yield return Tap(Key.X,Btn.Circle,20);
            yield return Until(() => game.PilotSpeed<2,30,"she stands over the clearing");
        }
        void Hold(Key key,bool on) { if(on) held.Add(key); else held.Remove(key); }

        IEnumerator SetDown(float seconds=240)
        {
            // Fast air folds the legs again, so they come out low.
            Press(Key.C,Btn.L2,true);
            for(float t=0;t<90 && game.Local.Clearance>110 && !game.Lost;t+=Frame) yield return Step();
            Press(Key.C,Btn.L2,false);
            yield return Until(() => game.PilotSpeed<25,20,"slow over the ground");
            if(!game.GearDown) yield return Tap(Key.L,Btn.Up);
            yield return Until(() => game.GearDown,5,"legs out");
            yield return Wait(3);
            Press(Key.C,Btn.L2,true);
            for(float t=0;t<seconds && game.Hovering && !game.Lost;t+=Frame) yield return Step();
            Press(Key.C,Btn.L2,false);
            yield return Until(() => !game.Hovering && (game.Local.Seated || game.Afloat),25,"she is down");
            yield return Wait(2);
            Say($"down on {OceanWorld.Name(OceanWorld.World)}, tilt {Vector3.Angle(game.Rotation*Vector3.up,Vector3.up):F1}, legs {game.damage.LegsIntact}, integrity {game.damage.Integrity:F0}, landed {game.FreightLanded}, afloat {game.Afloat}");
        }

        bool Dry(int x,int z)
        {
            float y=OceanWorld.Height(x,z);
            return y>3 && LandingSite.Survey(OceanWorld.World,x,z,y,out _,out _);
        }

        IEnumerator Landfall()
        {
            bool found=Clearing(60000,Dry,out double east,out double north);
            Must(found,"there is dry land within sixty kilometres");
            Say($"heading for a clearing {Math.Sqrt(Math.Pow(east-game.Latitude*OceanWorld.Radius,2)+Math.Pow(north-game.SurfaceAngle*OceanWorld.Radius,2)):F0} m away");
            yield return Steer(east,north,900);
            yield return SetDown();
            Must(game.FreightLanded && !game.Lost && game.damage.LegsIntact==4,"landed on "+OceanWorld.Name(OceanWorld.World));
            yield return Shot("landed");
            yield return Tap(Key.I,Btn.Left);
            Note(!game.EngineOn,"engines off");
        }

        IEnumerator Abroad()
        {
            yield return Leave();
            yield return ToHatch();
            yield return Until(() => game.steps.CanOpen,15,"the stair is down");
            // Where the ground falls away from the door there is only the climb.
            bool climb=game.steps.Fallback;
            yield return Use(Leaf(true),climb ? "Climb out" : "Open side door");
            if(climb) yield return Wait(4);
            else yield return Until(() => game.HatchAperture==1,5,"the door opens on another world");
            if(!climb) yield return Walk(Foot.x,Foot.y);
            yield return Walk(Side*11,13,.5f);
            Note(game.Outside && game.Feet.Grounded,"on foot on another world"+(climb ? ", without the stair" : ""));
            yield return Aim(new Vector3(0,2,2));
            yield return Shot("abroad");
            yield return Walk(Foot.x,Foot.y,.3f);
            if(climb)
            {
                if(Van) yield return Walk(Call.x,Call.y,.2f);
                yield return Use(Leaf(false),"Climb aboard");
                yield return Wait(4);
            }
            else
            {
                yield return Walk(Call.x,Call.y);
                if(game.HatchAperture<1) yield return Use(Leaf(false),"Open side door");
                yield return Until(() => game.HatchAperture==1,5,"open again");
                yield return Walk(Step1.x,Step1.y);
            }
            Note(!game.Outside,"back aboard");
        }

        IEnumerator Continue()
        {
            int world=OceanWorld.World, cases=game.Manifest.SecuredCount;
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            // The pause page, as before leaving.
            yield return Tap(Key.Escape,Btn.Options);
            yield return Frames(6);
            Note(game.Paused,"the game pauses");
            yield return Shot("pause");
            yield return Tap(Key.Escape,Btn.Options);
            yield return Wait(21);
            Must(Journey.Available && Journey.SavedShip==Ship && Journey.Port.World==world,"the landing is in the save");
            UnityEngine.SceneManagement.SceneManager.LoadScene(game.gameObject.scene.buildIndex);
            game=null;
            yield return Frames(6);
            yield return Real(() => { if(!game) game=Object.FindAnyObjectByType<Expedition>(); return game && game.Crew!=null; },60,"the menu is a scene away");
            yield return Frames(20);
            if(!game.AtTitle) game.OpenTitle();
            yield return Frames(10);
            yield return Real(() => !TitleView.Current || TitleView.Current.Shown>=1,60,"the menu is back");
            yield return Shot("menu-saved");
            if(ByPad) { yield return Reach("Continue"); yield return Tap(Key.None,Btn.Cross); }
            else yield return Tap(Key.Enter,Btn.None);
            yield return Real(Aboard,400,"the saved flight opens");
            yield return Frames(40);
            yield return Shot("continued");
            double off=Math.Sqrt(Math.Pow(game.Latitude*OceanWorld.Radius-east,2)+Math.Pow(game.SurfaceAngle*OceanWorld.Radius-north,2));
            Must(OceanWorld.World==world && Fleet.Active==Ship && off<3 && game.damage.LegsIntact==4 && !game.Lost,$"the same ship on the same spot, {off:F1} m off");
            Note(game.Manifest.SecuredCount==cases,$"{cases} cases are still aboard");
            yield return Helm();
            yield return Engines();
            Press(Key.Space,Btn.R2,true);
            yield return Until(() => game.Hovering && game.Altitude>40,40,"and she flies on");
            Press(Key.Space,Btn.R2,false);
            yield return Shot("flying-on");
        }

        // ---------------------------------------------------------- the outing

        void Put(string name,object value) => typeof(Expedition).GetProperty(name,Any).SetValue(game,value);

        IEnumerator Aloft(double east,double north,float height,Vector3 speed)
        {
            game.damage.Service();
            game.StopTurn(Quaternion.identity);
            game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,height,speed);
            yield return Frames(5);
        }

        IEnumerator Entry()
        {
            yield return Helm();
            yield return Engines();
            var home=LandingSite.Current;
            yield return Aloft(home.East,home.North,73000,new Vector3(0,-600,3800));
            if(game.GearDown) yield return Tap(Key.L,Btn.Up);
            hottest=0;
            float least=100;
            bool half=false,full=false;
            Press(Key.W,Btn.None,true);
            Press(Key.C,Btn.L2,true);
            for(float t=0;t<240 && game.Altitude>1500 && !game.Lost;t+=Frame)
            {
                yield return Step();
                least=Mathf.Min(least,game.damage.Integrity);
                if(!half && Heat>.3f) { half=true; yield return Shot("heat-seat",0); }
                if(!full && Heat>.8f)
                {
                    full=true;
                    yield return Wait(2);
                    yield return Shot("heat-full",0);
                    yield return Tap(Key.V,Btn.R3);
                    yield return Frames(20);
                    yield return Shot("heat-outside",0);
                    yield return Tap(Key.V,Btn.R3);
                }
            }
            Rest();
            var skin=Object.FindAnyObjectByType<EntryHeat>();
            Note(hottest>.3f,$"she was hot, {hottest:F2}");
            Say($"after the entry integrity {game.damage.Integrity:F0}, least {least:F0}, wear {skin.Wear:F2}, legs {game.damage.LegsIntact}");
            Note(!game.Lost && game.damage.Integrity>99 && game.damage.CanSeal,"the entry costs no more than paint");
            yield return Tap(Key.X,Btn.Circle,20);
            yield return Until(() => game.PilotSpeed<3,60,"and stops");
            yield return Tap(Key.V,Btn.R3);
            yield return Frames(30);
            yield return Shot("scorched",0);
            yield return Tap(Key.V,Btn.R3);
        }

        IEnumerator Hover(float height)
        {
            var home=LandingSite.Current;
            yield return Helm();
            yield return Engines();
            yield return Aloft(home.East,home.North,home.Deck+height,Vector3.zero);
            yield return Tap(Key.X,Btn.Circle,20);
            yield return Until(() => game.Hovering && game.Holding && game.PilotSpeed<1,20,$"she hovers at {height:F0} m");
        }

        IEnumerator Doors()
        {
            yield return Hover(400);
            yield return Leave();
            yield return ToHatch();
            yield return Aim(Leaf(true));
            Say($"at the crew door in the air: '{game.Prompt}'");
            yield return Tap(Key.E,Btn.Square);
            yield return Until(() => game.HatchAperture==1,60,"the crew door opens in the air");
            yield return Aim(new Vector3(Side*20,0,Foot.y));
            yield return Shot("door-in-flight");
            if(Ship.Ramped)
            {
                yield return Walk(0,5.6f);
                if(!game.Bay.CargoDoor.Open) yield return Use(new(0,1.2f,4.6f),"Open cargo bulkhead");
                yield return Until(() => game.Bay.CargoDoor.Aperture==1,6,"the hold door opens beside it");
                yield return Walk(0,3.4f);
                yield return Walk(1.2f,-7.15f);
                yield return Use(new(2.17f,1.17f,-8.305f),"stern");
                yield return Until(() => game.CargoRamp.Open,60,"the ramp opens in the air");
                yield return Walk(0,-6);
                yield return Aim(new Vector3(0,-3,-30));
                yield return Shot("ramp-in-flight");
                Note(!game.Outside && !game.Lost,"the pilot looks out of the open stern");
                yield return Walk(0,3.4f);
                if(!game.Bay.CargoDoor.Open) yield return Use(new(0,1.2f,4.6f),"Open cargo bulkhead");
                yield return Wait(2.5f);
                yield return Walk(0,5.6f);
                yield return Walk(0,6.2f);
                if(!game.Bay.Door.Open) yield return Use(new(.06f,1.3f,7.72f),"Open engineering door");
                yield return Wait(2.5f);
                yield return Walk(.06f,7.7f);
                yield return Aim(new Vector3(.1f,1.4f,-20));
                yield return Shot("all-open");
                Note(game.CargoRamp.Open && game.HatchAperture==1 && game.Bay.Door.Open && game.Bay.CargoDoor.Open,"every door stands open in the air");
            }
            else if(Driller)
            {
                yield return Walk(1.55f,5.05f);
                yield return Use(new(2.2f,1.15f,4.18f),"Open drill room door");
                yield return Until(() => game.Bay.CargoDoor.Aperture==1,6,"the drill room opens beside it");
                yield return Way(1.64f,4.6f,1.55f,3.78f);
                yield return Shot("drill-room-in-flight");
                Note(!game.Outside && !game.Lost,"the pilot stands in the open drill room in flight");
                yield return Way(1.64f,4.6f,1.55f,5.1f);
                Note(game.HatchAperture==1 && game.Bay.CargoDoor.Open,"both doors of the lock stand open in the air");
            }
            yield return Helm();
            yield return Wait(1);
            Press(Key.W,Btn.None,true);
            yield return Wait(8);
            Press(Key.W,Btn.None,false);
            Note(!game.Lost,$"she flies {game.PilotSpeed:F0} m/s with every door open, integrity {game.damage.Integrity:F0}, '{game.Message}'");
            yield return Shot("flying-open",0);
            yield return Tap(Key.X,Btn.Circle,20);
            yield return Until(() => game.PilotSpeed<1,30,"and stops");
            game.damage.Service();
        }

        IEnumerator Overboard()
        {
            if(!game.Hovering) yield return Hover(400);
            yield return Leave();
            yield return ToHatch();
            if(game.HatchAperture<1)
            {
                yield return Aim(Leaf(true));
                yield return Tap(Key.E,Btn.Square);
                yield return Until(() => game.HatchAperture==1,60,"the crew door opens again");
            }
            held.Add(Key.W);
            yield return Aim(new Vector3(Side*20,-2,Foot.y));
            for(float t=0;t<8 && !game.Fall.Active;t+=Frame) { held.Add(Key.W); yield return Step(); }
            Rest();
            Note(game.Outside && game.Fall.Active,"the pilot steps out of the open door in the air");
            yield return Wait(1);
            yield return Shot("fallen",0);
            Say($"outside in the air: fall {game.Fall.Active} loose {game.Fall.Loose} '{game.Prompt}' '{game.Message}'");
            for(float t=0;t<40 && game.Outside && !game.ClimbOffered && !game.PickupOffered;t+=Frame) yield return Step();
            if(game.Outside)
            {
                Note(game.ClimbOffered || game.PickupOffered,"a way back is offered");
                if(game.PickupOffered)
                {
                    Press(Key.E,Btn.Square,true);
                    for(float t=0;t<4 && game.Outside && !game.PickupConfirmed;t+=Frame) yield return Step();
                    Press(Key.E,Btn.Square,false);
                }
                else if(game.ClimbOffered) yield return Tap(Key.E,Btn.Square);
            }
            yield return Until(() => !game.Outside && !game.Lost,30,"and is back aboard");
            yield return Wait(1);
            yield return Shot("returned");
            Say($"back at {game.transform.position:F2} in {game.AirRoom}");
            if(Ship.Ramped)
            {
                if(game.transform.position.z>4.6f) yield return Walk(0,5.6f);
                if(!game.Bay.CargoDoor.Open) yield return Use(new(0,1.2f,4.6f),"Open cargo bulkhead");
                yield return Wait(2);
                yield return Walk(0,3.4f);
                if(!game.CargoRamp.Open)
                {
                    yield return Walk(1.2f,-7.15f);
                    yield return Use(new(2.17f,1.17f,-8.305f),"stern");
                    yield return Until(() => game.CargoRamp.Open,60,"the ramp opens again");
                }
                yield return Walk(0,-7);
                yield return Aim(new Vector3(0,-6,-40));
                for(float t=0;t<14 && !game.Fall.Active;t+=Frame) { held.Add(Key.W); yield return Step(); }
                Rest();
                yield return Wait(1);
                Note(game.Outside,"the pilot walks off the ramp in the air");
                yield return Shot("off-the-ramp",0);
                for(float t=0;t<40 && !game.Prompt.Contains("return") && game.Outside;t+=Frame) yield return Step();
                if(game.Outside) yield return Tap(Key.E,Btn.Square);
                yield return Until(() => !game.Outside && !game.Lost,30,"and is back aboard again");
            }
            yield return Helm();
            Note(game.SealDoors(),"the helm seals her");
            yield return Until(() => !game.DoorOpen,40,"every door shuts");
        }

        IEnumerator Slope(float least,float most,Func<Vector2,bool> lie=null)
        {
            yield return Helm();
            yield return Engines();
            bool Fits(int x,int z)
            {
                float y=OceanWorld.Height(x,z);
                if(y<6) return false;
                Vector2 At(int a,int b) => new((OceanWorld.Height(a+8,b)-OceanWorld.Height(a-8,b))/16,(OceanWorld.Height(a,b+8)-OceanWorld.Height(a,b-8))/16);
                var middle=At(x,z);
                return (lie==null || lie(middle)) && middle.magnitude>least && middle.magnitude<most && (At(x,z+12)-middle).magnitude<.09f && (At(x,z-12)-middle).magnitude<.09f && (At(x+10,z)-middle).magnitude<.09f && (At(x-10,z)-middle).magnitude<.09f;
            }
            var home=LandingSite.Current;
            yield return Aloft(home.East,home.North,home.Deck+300,Vector3.zero);
            yield return Until(() => !game.DoorOpen,40,"every door is shut");
            Must(Clearing(26000,Fits,out double east,out double north),$"there is a slope of {Mathf.Atan(least)*Mathf.Rad2Deg:F0} to {Mathf.Atan(most)*Mathf.Rad2Deg:F0} degrees");
            yield return Aloft(east,north,OceanWorld.Height(east,north)+45,Vector3.zero);
            yield return SetDown();
            Note(!game.Lost && game.damage.LegsIntact==4 && game.damage.Integrity>99,"she stands on the slope unhurt");
            yield return Shot("slope-seat");
            yield return Tap(Key.V,Btn.R3);
            yield return Frames(30);
            yield return Shot("slope-outside",0);
            yield return Tap(Key.V,Btn.R3);
            var before=game.Local.Position;
            yield return Tap(Key.I,Btn.Left);
            yield return Leave();
            yield return ToHatch();
            Say($"at the crew door on the slope: '{game.Prompt}' {game.steps.HatchHint} deployment {game.steps.Deployment:F2} blocked {!game.steps.CanOpen} fallback {game.steps.Fallback}");
            yield return Until(() => game.steps.CanOpen,15,"the stair comes down on the slope");
            // Over a rock or a hole the stair is no way out. Then one climbs.
            bool climb=game.steps.Fallback;
            yield return Use(Leaf(true),climb ? "Climb out" : "Open side door");
            if(climb) yield return Wait(4);
            else yield return Until(() => game.HatchAperture==1,5,"the crew door opens on the slope");
            Say($"the stair stands {game.steps.RampTip.y+1.25f:F2} m above its parked place, '{game.steps.HatchHint}'");
            if(!climb) yield return Walk(Foot.x+Side*.9f,Foot.y,.4f);
            yield return Wait(.5f);
            Note(game.Outside && game.Feet.Grounded,"out on the slope");
            yield return Aim(new Vector3(0,1,-2));
            yield return Shot("slope-foot");
            if(climb)
            {
                if(Van) yield return Walk(Call.x,Call.y,.2f);
                yield return Use(Leaf(false),"Climb aboard");
                yield return Wait(4);
            }
            else
            {
                yield return Walk(Foot.x,Foot.y,.3f);
                yield return Walk(Call.x,Call.y,.3f);
                if(game.HatchAperture<1) yield return Use(Leaf(false),"Open side door");
                yield return Until(() => game.HatchAperture==1,5,"open again");
                yield return Walk(Step1.x,Step1.y);
            }
            Note(!game.Outside,"back in from the slope");
            if(Ship.Ramped)
            {
                yield return Walk(0,5.6f);
                if(!game.Bay.CargoDoor.Open) yield return Use(new(0,1.2f,4.6f),"Open cargo bulkhead");
                yield return Wait(2.5f);
                yield return Walk(0,3.4f);
                yield return Walk(1.2f,-7.15f);
                yield return Use(new(2.17f,1.17f,-8.305f),"stern");
                yield return Until(() => game.CargoRamp.Open,25,"the ramp comes down on the slope");
                yield return Walk(0,-7);
                yield return Walk(0,game.CargoRamp.Tip.z-2.5f,.4f);
                Note(game.Outside && game.Feet.Grounded,"down the ramp on the slope");
                yield return Walk(0,-7);
                yield return Walk(1.2f,-7.15f);
                Note(!game.Outside,"and up again");
                yield return Use(new(2.17f,1.17f,-8.305f),"Raise and seal");
                yield return Until(() => game.CargoRamp.Safe,25,"it shuts");
            }
            Note((game.Local.Position-before).magnitude<1,$"she has not slid, {(game.Local.Position-before).magnitude:F2} m");
            yield return Helm();
            yield return Engines();
            Press(Key.Space,Btn.R2,true);
            yield return Until(() => game.Hovering && game.Local.Clearance>20,30,"and lifts off the slope");
            Press(Key.Space,Btn.R2,false);
        }

        // She falls. Whatever is left of her, the pilot gets out at the crew door and in again.
        IEnumerator Crash(Vector3 speed)
        {
            yield return Helm();
            var home=LandingSite.Current;
            yield return Aloft(home.East+300,home.North+300,OceanWorld.Height(home.East+300,home.North+300)+30,speed);
            yield return Until(() => !game.Hovering && game.Local.Velocity.magnitude<.2f,60,"she comes to rest");
            yield return Wait(4);
            Say($"crashed, tilt {Vector3.Angle(game.Rotation*Vector3.up,Vector3.up):F1}, legs {game.damage.LegsIntact}, integrity {game.damage.Integrity:F0}, buried {game.Local.Buried:F2}, overturned {game.steps.Overturned}, lost {game.Lost}, '{game.Message}'");
            yield return Shot("crashed-seat");
            yield return Tap(Key.V,Btn.R3);
            yield return Frames(30);
            yield return Shot("crashed",0);
            yield return Tap(Key.V,Btn.R3);
            if(game.steps.Overturned) yield break;
            yield return Leave();
            yield return ToHatch();
            for(int i=0;i<6 && !game.Outside;i++)
            {
                yield return Aim(Leaf(true));
                yield return Frames(5);
                Physics.Raycast(game.eyes.transform.position,game.eyes.transform.forward,out var met,2.45f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                Say($"at the crew door: '{game.Prompt}' {game.steps.HatchHint}, the eye meets {(met.collider ? met.collider.name : "nothing")} at {met.point:F2}");
                if(i==0) yield return Shot("crashed-door",0);
                bool stair=game.OpenHatchOffered || game.OpenBuriedHatchOffered;
                yield return Tap(Key.E,Btn.Square);
                yield return Wait(5);
                if(stair && game.HatchAperture==1) yield return Walk(Foot.x+Side*.9f,Foot.y,.5f);
            }
            Note(game.Outside && game.Feet.Grounded,"out of the wreck");
            yield return Aim(new Vector3(0,1,3));
            yield return Shot("wreck");
            for(int i=0;i<4 && game.Outside;i++)
            {
                yield return Aim(Leaf(false));
                yield return Frames(5);
                Say($"beside the wreck: '{game.Prompt}'");
                bool stair=!game.ClimbOffered && !game.HatchBuried;
                if(!stair || game.HatchAperture<1) yield return Tap(Key.E,Btn.Square);
                yield return Wait(5);
                if(stair) { yield return Walk(Foot.x,Foot.y,.4f); yield return Walk(Step1.x,Step1.y); }
            }
            Note(!game.Outside && game.Feet.Grounded,"and back into it");
        }

        // A hole in space, shut with the can from the belt.
        IEnumerator Foam()
        {
            yield return Until(() => game.Local.Seated,10,"the ship stands");
            Note(game.SealDoors() || !game.DoorOpen,"sealed for space");
            yield return Until(() => !game.DoorOpen,20,"doors shut");
            Put("Path",new Orbit(.4,.2,0));
            Put("InOrbit",true);
            yield return Wait(1);
            foreach(var at in Driller ? new Vector3[]{ new(-2.85f,1.1f,5.7f),new(-2.8f,1.4f,6.2f),new(-2.2f,2.6f,8.2f),new(2.2f,2.6f,6.2f),new(-2.2f,2.4f,9.2f) } : Cutter ? new Vector3[]{ new(4.34f,1.05f,-1.2f),new(4.3f,1.1f,1) } : new Vector3[]{ new(2.75f,1.35f,1.2f),new(2.7f,1.2f,-2.6f),new(2.6f,1.5f,4) })
            {
                if(game.damage.LeakCount>0) break;
                game.damage.Contact(at,Vector3.left*Mathf.Sign(at.x),32,0);
                Say($"a stone at {at:F1} leaves {game.damage.LeakCount} holes, '{game.damage.Fault}'");
            }
            for(int i=0;i<300 && !game.damage.skin.Settled;i++) yield return Step();
            yield return Wait(.3f);
            Must(game.damage.LeakCount>0 && game.damage.Mouths.Count>0,"a stone went through the hull");
            var m=game.damage.Mouths[0];
            Say($"outer {m.Hole.Point:F2} inner {m.Inner:F2} front {m.Front} into {m.Into:F2}");
            var feet=m.Inner+Vector3.ProjectOnPlane(m.Into,Vector3.up).normalized*1.1f;
            feet.y=m.Inner.y>1.9f && Ship.Plan!=null ? Ship.Deck.Helm.y+.05f : .06f;
            var body=game.GetComponent<CharacterController>();
            body.enabled=false;
            game.transform.position=feet;
            body.enabled=true;
            Physics.SyncTransforms();
            yield return Wait(.5f);
            yield return Aim(m.Inner);
            yield return Shot("hole");
            if(game.Pack.Store.Holds(Inventory.Tool.Foam)==0) game.Pack.Store.Add(Inventory.Tool.Foam,5);
            if(game.Pack.Held!=Inventory.Tool.Foam) yield return Tap(Key.Digit6,Btn.None);
            yield return Wait(.6f);
            Note(game.Pack.Held==Inventory.Tool.Foam,"the can is in hand");
            float least=game.damage.Pressure;
            click=true;
            for(float t=0;t<9 && game.damage.LeakCount>0;t+=Frame) { look=Turn(m.Inner+.03f*new Vector3(Mathf.Sin(t*3),Mathf.Sin(t*2),Mathf.Cos(t*2.6f))-game.eyes.transform.position); yield return Step(); }
            click=false;
            Note(game.damage.LeakCount==0,$"the hole is shut, {game.damage.LeakCount} left");
            yield return Wait(2);
            yield return Shot("sealed");
            Say($"air {least:F0} then {game.damage.Pressure:F0} kPa, pumping {game.Pumping}");
        }

        // The driller struck from below and from the side, and every way through her walked after that.
        IEnumerator Blow()
        {
            Must(Driller,"this part knows only the rooms of the driller");
            yield return Until(() => game.Local.Seated,10,"the ship stands");
            void Measure(string mark)
            {
                float Reach(Vector3 from,Vector3 way) => Physics.Raycast(from,way,out var hit,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ? hit.distance : -1;
                Say($"{mark}: from the middle of the lock {Reach(new(1.35f,1.1f,5.3f),Vector3.down):F2} down and {Reach(new(1.35f,1.1f,5.3f),Vector3.up):F2} up, from the middle of the workshop {Reach(new(-1.2f,1.1f,5.5f),Vector3.left):F2} to its wall, " +
                    $"{game.damage.LeakCount} leaks, integrity {game.damage.Integrity:F0}, {Object.FindObjectsByType<BoxCollider>().Count(b=>b.transform.parent && b.transform.parent.name=="Buckled deck")} buckled plates");
            }
            IEnumerator Settle() { for(int i=0;i<600 && !game.damage.skin.Settled;i++) yield return Step(); yield return Wait(1); }
            Measure("whole");
            game.damage.Contact(new(1.35f,-.35f,5.3f),Vector3.up,58,0);
            yield return Settle();
            Measure("struck from below");
            game.damage.Contact(new(-2.7f,1.1f,5.5f),Vector3.right,58,0);
            yield return Settle();
            Measure("struck from port");
            yield return Aim(new Vector3(1.35f,.1f,4.6f));
            yield return Shot("lock-floor");
            yield return Walk(1.55f,4.95f);
            yield return Aim(new Vector3(1.35f,.1f,6.2f));
            yield return Shot("lock-back");
            yield return Walk(1.1f,5);
            yield return Inner(new(.33f,1.15f,4.40f));
            yield return Way(1,4.92f,-.3f,4.92f,-.6f,4.95f);
            yield return Aim(new Vector3(-2.4f,1,5.6f));
            yield return Shot("workshop-wall");
            yield return Way(-1.44f,5.2f,-1.44f,7.18f,-.9f,7.3f,-.7f,8.3f);
            yield return Shot("cab");
            yield return Way(-.19f,7.35f);
            yield return Aim(new Vector3(-1.4f,3,5.2f));
            yield return Shot("loft");
            yield return ToHatch();
            yield return Use(new(2.2f,1.15f,4.18f),"Open drill room door");
            yield return Until(() => game.Bay.CargoDoor.Aperture==1,4,"the drill room opens");
            yield return Way(1.64f,4.6f,1.55f,3.78f);
            yield return Aim(new Vector3(0,.6f,2.4f));
            yield return Shot("drill-room");
            yield return Way(1.64f,4.6f,Step1.x,Step1.y);
            yield return Aim(Leaf(true));
            Say($"at the crew door: '{game.Prompt}'");
            bool climb=game.steps.Fallback;
            yield return Tap(Key.E,Btn.Square);
            yield return Wait(4);
            if(!climb) yield return Walk(Foot.x,Foot.y,.3f);
            Note(game.Outside,"and out of her");
            yield return Walk(8,8,.5f);
            yield return Aim(new Vector3(1.4f,-.2f,5.3f));
            yield return Shot("belly");
            yield return Way(6,14,-6,14,-9,6);
            yield return Aim(new Vector3(-2.6f,1,5.5f));
            yield return Shot("side");
        }

        IEnumerator Sea()
        {
            yield return Helm();
            yield return Engines();
            yield return Aloft(0,2800,90,Vector3.zero);
            yield return Tap(Key.X,Btn.Circle,20);
            Press(Key.C,Btn.L2,true);
            for(float t=0;t<120 && !game.Afloat && !game.Lost;t+=Frame) yield return Step();
            Press(Key.C,Btn.L2,false);
            yield return Wait(8);
            Must(game.Afloat && !game.Lost && game.damage.CanSeal,"she floats");
            yield return Shot("afloat-seat");
            yield return Tap(Key.V,Btn.R3);
            yield return Frames(30);
            yield return Shot("afloat-outside",0);
            yield return Tap(Key.V,Btn.R3);
            yield return Leave();
            yield return ToHatch();
            yield return Aim(Leaf(true));
            Say($"at the crew door afloat: '{game.Prompt}'");
            yield return Tap(Key.E,Btn.Square);
            yield return Until(() => game.HatchAperture==1,40,"the crew door opens on the sea");
            yield return Aim(new Vector3(Side*20,-1,Foot.y));
            yield return Shot("sea-door");
            for(float t=0;t<9 && game.Feet.Water<=.05f;t+=Frame) { look=Turn(new Vector3(Side*20,-1,Foot.y)-game.eyes.transform.position); held.Add(Key.W); yield return Step(); }
            for(float t=0;t<(Van?2:5);t+=Frame) { held.Add(Key.W); yield return Step(); }
            Rest();
            Note(game.Outside && game.Feet.Water>.05f,"the pilot swims");
            yield return Aim(new Vector3(0,1.5f,Foot.y));
            yield return Shot("swimming");
            // Back to her side, as anybody would.
            for(float t=0;t<30 && !game.ClimbOffered && game.Outside;t+=Frame) { look=Turn(Leaf(false)-game.eyes.transform.position); held.Add(Key.W); yield return Step(); }
            Rest();
            Say($"beside her in the water at {game.transform.position:F2}: '{game.Prompt}'");
            yield return Shot("ladder");
            if(Van && game.PickupOffered)
            {
                // A storm takes a small ship away faster than anybody swims. She comes when she is called.
                Press(Key.E,Btn.Square,true);
                for(float t=0;t<60 && game.Outside && !game.ClimbOffered;t+=Frame) yield return Step();
                Press(Key.E,Btn.Square,false);
                yield return Frames(4);
                Say($"called her: '{game.Prompt}' '{game.Message}' outside {game.Outside}");
            }
            for(int i=0;i<4 && game.Outside;i++) { yield return Tap(Key.E,Btn.Square); yield return Wait(3); }
            Note(!game.Outside && !game.Lost,"and climbs back aboard");
            Say($"aboard at {game.transform.position:F2} in {game.AirRoom}");
            if(Ship.Ramped)
            {
                // The low stern as well.
                yield return Walk(0,5.6f);
                if(!game.Bay.CargoDoor.Open) yield return Use(new(0,1.2f,4.6f),"Open cargo bulkhead");
                yield return Wait(2.5f);
                yield return Walk(0,3.4f);
                yield return Walk(1.2f,-7.15f);
                yield return Use(new(2.17f,1.17f,-8.305f),"stern");
                yield return Until(() => game.CargoRamp.Open,40,"the ramp opens on the sea");
                yield return Walk(0,-6);
                yield return Aim(new Vector3(0,0,-30));
                yield return Shot("sea-ramp");
                yield return Walk(1.2f,-7.15f);
                yield return Use(new(2.17f,1.17f,-8.305f),"Raise and seal");
                yield return Until(() => game.CargoRamp.Safe,40,"and shuts");
            }
            yield return Helm();
            yield return Engines();
            Press(Key.Space,Btn.R2,true);
            yield return Until(() => game.Hovering && game.Local.Position.y>30,40,"and she lifts off the water");
            Press(Key.Space,Btn.R2,false);
        }

        IEnumerator Space()
        {
            yield return Helm();
            yield return Engines();
            Note(game.SealDoors(),"sealed for space");
            Put("Path",new Orbit(.4,.2,0));
            Put("InOrbit",true);
            yield return Until(() => !game.DoorOpen,20,"doors shut");
            yield return Leave();
            yield return ToHatch();
            yield return Use(Leaf(true),"The air goes out");
            yield return Until(() => game.HatchAperture==1,60,"the lock opens to space");
            Say($"pressure in the lock {game.Atmosphere.Pressure(ShipAir.Room.Engineering):0}, cabin {game.Atmosphere.Pressure(ShipAir.Room.Cabin):0}, behind the lock {game.Atmosphere.Pressure(ShipAir.Room.Cargo):0}, washroom {game.Atmosphere.Pressure(ShipAir.Room.WetRoom):0}");
            yield return Aim(new Vector3(Side*20,1,Foot.y));
            yield return Shot("space-door");
            for(float t=0;t<8 && !game.Outside;t+=Frame) { look=Turn(new Vector3(Side*20,1,Foot.y)-game.eyes.transform.position); held.Add(Key.W); yield return Step(); }
            Rest();
            yield return Tap(Key.Space,Btn.Cross);
            yield return Until(() => game.Walk.Floating,8,"the pilot pushes off");
            yield return Wait(5);
            held.Add(Key.LeftShift);
            yield return Wait(3);
            Rest();
            for(int i=0;i<60;i++) { var e=(Vector2)(Quaternion.Inverse(game.Walk.View)*(-game.Walk.Position).normalized); look=new Vector2(e.x,-e.y)*8; yield return Step(); }
            yield return Shot("spacewalk");
            held.Add(Key.F);
            for(float t=0;t<90 && (game.Walk.Floating || game.Outside);t+=Frame) yield return Step();
            Rest();
            Note(!game.Outside && !game.Lost,"the line brings the pilot home");
            Say($"home with recovery {game.Recovery:F1} at {game.transform.position:F2}");
            yield return Until(() => game.HatchAperture==0 && game.Atmosphere.Pressure(ShipAir.Room.Engineering)>90,120,"the lock shuts and fills");
            yield return Shot("home-from-space");
        }

        // ------------------------------------------------------------- the crew

        bool Hosting => Part=="host";
        CrewSession crew;
        CrewPilot Pilot(int peer) => crew.Pilots==null ? null : Array.Find(crew.Pilots,p=>p!=null && p.Peer==peer);

        // Empty files keep the two games in step. Everything else crosses the wire.
        IEnumerator Sync(string mark)
        {
            File.WriteAllText(Path.Combine(Meeting,Part+"."+mark),"");
            string other=Path.Combine(Meeting,(Hosting?"guest":"host")+"."+mark);
            double end=Time.realtimeSinceStartupAsDouble+300;
            while(!File.Exists(other))
            {
                if(Time.realtimeSinceStartupAsDouble>end) throw new TimeoutException("the other pilot never reached "+mark+". "+State());
                yield return Step();
            }
        }
        IEnumerator Clock(Func<bool> done,float seconds,string what)
        {
            double end=Time.realtimeSinceStartupAsDouble+seconds;
            while(!done() && Time.realtimeSinceStartupAsDouble<end) yield return Step();
            Note(done(),$"{Part}: {what}");
        }

        // The host's laden Drover on her crane, as both of them see it. PILOT_CREW=hoist.
        IEnumerator Hoisted()
        {
            var load=Load;
            string told=Path.Combine(Meeting,"hung");
            if(Hosting)
            {
                var jobs=new Shipment[2];
                for(int i=0;i<2;i++)
                    jobs[i]=new Shipment { Id=Guid.NewGuid().ToString("N"),Slot=i,Name=Shipment.OreBox,Kind=FreightKind.Ore,Origin=-1,Destination=-1,LoadedOnce=true,Condition=1,
                        Stage=FreightStage.Strapped,Bed=load.Serial*VehicleBed.Receivers+i,Lumps=Ore() };
                Must(game.Manifest.Restore(jobs,1000) && jobs[0].Kilograms>190,"two full boxes on the bed");
            }
            // The host opens the door for both.
            if(Hosting) yield return Within();
            else
            {
                yield return Walk(0,5.6f);
                yield return Clock(() => game.Bay.CargoDoor.Aperture==1,30,"the hold door opens");
                yield return Way(.3f,3.6f,1.2f,2,1.35f,.9f);
            }
            yield return Clock(() => game.Freight.Count==2,20,"both boxes are known");
            yield return Wait(2);
            float before=game.Mass.Kilograms;
            yield return Sync("ready");
            if(Hosting)
            {
                Say($"the Drover weighs {load.Kilograms:F0} kg and carries {load.FreightKg:F0}, its ring is at {load.Ring:F3}");
                yield return Way(.65f,3.8f);
                yield return Use(game.Cargo.Crane.Control,"Take the crane control");
                yield return Wait(1);
                Must(game.CraneDriving,"the host drives the crane");
                yield return Hooked();
                yield return Haul(game.Cargo.Crane,-.2f,-3.2f);
                yield return Wait(3);
                yield return Shot("lens-hung");
                yield return Look("drover-hung");
                Note(game.Cargo.Lift(game.Cargo.Crane.Hook,false,out _)==null && !load.Mount(),"nobody boards it there");
                File.WriteAllText(told,FormattableString.Invariant($"{load.Root.position.x} {load.Root.position.y} {load.Root.position.z} {load.Root.eulerAngles.y}"));
            }
            yield return Sync("hung");
            Note(Mathf.Abs(game.Mass.Kilograms-before)<2,$"{Part}: the ship weighs {before:F1} kg before and {game.Mass.Kilograms:F1} with it on the hook");
            if(!Hosting)
            {
                var seen=GameObject.Find("Crew drover frame 0 1").transform.Find("Drover");
                var said=Array.ConvertAll(File.ReadAllText(told).Split(' '),v=>float.Parse(v,System.Globalization.CultureInfo.InvariantCulture));
                var at=new Vector3(said[0],said[1],said[2]);
                Note((seen.localPosition-at).magnitude<.03f && Mathf.Abs(Mathf.DeltaAngle(seen.localEulerAngles.y,said[3]))<1 && at.y>.3f,
                    $"the host has it at {at:F3}, the guest at {seen.localPosition:F3}");
                Note(seen.GetComponentsInChildren<Transform>().Any(t=>t.name=="Lifting straps"),"the guest sees the straps");
                yield return Aim(seen.position+Vector3.up*.7f);
                Say($"the guest looks at it: '{game.Prompt}'");
                var hud=game.GetComponent<Instruments>();
                hud.enabled=false;
                yield return Shot("friend-sees-it");
                hud.enabled=true;
                yield return Way(1.2f,2.4f,.65f,3.6f);
                yield return Aim(crew.Deck.Rig.Root.TransformPoint(game.Cargo.Crane.Control));
                Say($"the guest at the crane control: '{game.Prompt}'");
                // Under it, where it must not come down.
                yield return Way(1.2f,2.4f,1.2f,-2.35f,.82f,-2.35f);
                Say($"the guest stands at {game.transform.position:F2}");
            }
            yield return Sync("near");
            if(Hosting)
            {
                yield return Wait(1);
                Say($"a friend stands beside it: '{game.Prompt}'");
                float high=load.Root.position.y;
                Press(Key.F,Btn.Square,true);
                yield return Wait(3);
                Press(Key.F,Btn.Square,false);
                Note(game.Cargo.Hanging==load && Mathf.Abs(load.Root.position.y-high)<.05f,"it does not come down beside a friend");
            }
            yield return Sync("held");
            if(!Hosting) yield return Way(1.35f,-2.2f,1.35f,.9f);
            yield return Sync("clear");
            if(Hosting)
            {
                yield return Wait(1);
                Press(Key.F,Btn.Square,true);
                yield return Until(() => game.Cargo.Hanging==null,14,"the hook lets go");
                Press(Key.F,Btn.Square,false);
                yield return Wait(2);
                Must(load.Docked,$"it stands in the hold at {load.Root.position:F2}");
                yield return Look("drover-down");
                File.WriteAllText(told,FormattableString.Invariant($"{load.Root.position.x} {load.Root.position.y} {load.Root.position.z} {load.Root.eulerAngles.y}"));
            }
            yield return Sync("down");
            Note(Mathf.Abs(game.Mass.Kilograms-before)<2 && game.Freight.Count==2,$"{Part}: and {game.Mass.Kilograms:F1} kg with it on the deck again");
            if(!Hosting)
            {
                yield return Wait(2);
                var seen=GameObject.Find("Crew drover frame 0 1").transform.Find("Drover");
                var said=Array.ConvertAll(File.ReadAllText(told).Split(' '),v=>float.Parse(v,System.Globalization.CultureInfo.InvariantCulture));
                var at=new Vector3(said[0],said[1],said[2]);
                Note((seen.localPosition-at).magnitude<.03f && !seen.GetComponentsInChildren<Transform>().Any(t=>t.name=="Lifting straps"),
                    $"set down at {at:F3} for the host and {seen.localPosition:F3} for the guest, without straps");
            }
            else
            {
                yield return Tap(Key.E,Btn.Circle);
                yield return Walk(0,3.6f);
            }
            yield return Sync("handoff");
            if(!Hosting)
            {
                yield return Way(1.35f,3.6f,.65f,3.8f);
                var crane=game.Cargo.Crane;
                yield return Use(crane.Deck.TransformPoint(crane.Control),"Take the crane control");
                yield return Wait(1);
                Note(game.CraneDriving,"the guest drives the crane");
                Press(Key.F,Btn.Square,true);
                yield return Until(() => crane.Carried!=null,12,"the guest hooks the Drover");
                Press(Key.F,Btn.Square,false);
                yield return Wait(3);
                Note(crane.Carried!=null && crane.Case().position.y>.3f,$"the guest lifts the Drover to {crane.Case().position:F3}");
                yield return Haul(crane,-.2f,-1.2f);
                yield return Wait(2);
                Press(Key.F,Btn.Square,true);
                yield return Until(() => crane.Carried==null,14,"the guest sets down the Drover");
                Press(Key.F,Btn.Square,false);
            }
            yield return Sync("placed");
            yield return Wait(2);
            if(Hosting)
            {
                Note(load.Docked && load.Root.position.z>-2,$"the captain sees the Drover moved and parked at {load.Root.position:F3}");
                File.WriteAllText(told,FormattableString.Invariant($"{load.Root.position.x} {load.Root.position.y} {load.Root.position.z} {load.Root.eulerAngles.y}"));
            }
            yield return Sync("compare");
            if(!Hosting)
            {
                var seen=GameObject.Find("Crew drover frame 0 1").transform.Find("Drover");
                var said=Array.ConvertAll(File.ReadAllText(told).Split(' '),v=>float.Parse(v,System.Globalization.CultureInfo.InvariantCulture));
                var at=new Vector3(said[0],said[1],said[2]);
                Note((seen.localPosition-at).magnitude<.03f && Mathf.Abs(Mathf.DeltaAngle(seen.localEulerAngles.y,said[3]))<1,
                    $"guest set down at {seen.localPosition:F3}, captain sees {at:F3}");
            }
            yield return Sync("done");
        }

        static ItemStack[] Ore()
        {
            var box=new List<ItemStack>();
            for(int left=Shipment.Most;left>0;left-=Stuff.Lumps) box.Add(new ItemStack { Item=Inventory.Tool.Ore,Count=(byte)Mathf.Min(left,Stuff.Lumps) });
            return box.ToArray();
        }

        IEnumerator Crew()
        {
            Time.captureDeltaTime=0;
            Application.targetFrameRate=30;
            crew=game.Crew;
            game.OpenTitle();
            yield return Frames(10);
            if(!Hosting) while(!File.Exists(Path.Combine(Meeting,"host.listening"))) yield return Step();
            crew.Shelf=Part+".";
            crew.OpenMenu();
            crew.Name=Hosting?"Rowan":"Linden";
            crew.Address="127.0.0.1";
            yield return Frames(10);
            yield return Shot("crew-menu");
            if(Hosting) crew.Host(); else crew.Join();
            yield return Real(() => { if(!game) { game=Object.FindAnyObjectByType<Expedition>(); if(game) crew=game.Crew; } return game && crew is { Active:true, Me:not null } && !game.AtTitle && !game.Boarding; },400,Part+": in the session");
            if(crew.MenuOpen) crew.CloseMenu();
            if(Hosting) File.WriteAllText(Path.Combine(Meeting,"host.listening"),"");
            yield return Clock(() => crew.Pilots?.Length==2,300,"two pilots");
            Must(Pilot(0)?.Hull==Ship && Pilot(1)?.Hull==Ship,"both fly the same ship");
            yield return Sync("met");
            yield return Clock(() => GameObject.Find("Remote "+Ship.Name),60,"the other ship is there");
            yield return Shot("cabin");
            if(!Hosting)
            {
                // Out of the own ship to look at the friend's.
                yield return Walk(Step1.x,Step1.y);
                yield return Use(Leaf(true),"Open side door");
                yield return Clock(() => game.HatchAperture==1,10,"the guest's door opens");
                yield return Walk(Foot.x,Foot.y,.3f);
                var other=GameObject.Find("Remote "+Ship.Name).transform;
                Say($"the host's ship stands {other.position.magnitude:F0} m away at {other.position:F1}");
                yield return Aim(other.position+Vector3.up*2);
                yield return Shot("friend");
            }
            yield return Sync("seen");
            if(Hosting) crew.Act(CrewAction.Invite,1);
            else
            {
                yield return Clock(() => Pilot(1)?.InvitedBy==0,60,"invited");
                yield return Tap(Key.F2,Btn.None);
                yield return Frames(8);
                yield return Shot("invitation");
                yield return Tap(Key.F2,Btn.None);
                crew.Act(CrewAction.Accept,0);
            }
            yield return Clock(() => Pilot(1)?.Leader==0,60,"one party");
            yield return Sync("party");
            if(!Hosting)
            {
                Must(crew.Can(CrewAction.Board,0),"the guest may board her");
                crew.Act(CrewAction.Board,0);
            }
            yield return Clock(() => Pilot(1)?.Aboard==0,60,"the guest is aboard");
            if(!Hosting)
            {
                yield return Clock(() => crew.Visiting && !game.Outside && game.Feet.Grounded,30,"the guest stands in her");
                yield return Wait(2);
                yield return Shot("aboard-her");
            }
            else
            {
                yield return Wait(3);
                if(GameObject.Find("Crew 1") is GameObject friend)
                {
                    yield return Aim(friend.transform.position+Vector3.up*1.3f);
                    yield return Shot("visitor");
                }
            }
            yield return Sync("aboard");
            if(Environment.GetEnvironmentVariable("PILOT_CREW")=="hoist") { yield return Hoisted(); yield break; }
            if(Van)
            {
                // The guest opens her doors, walks through her and takes the seat beside the pilot.
                if(!Hosting)
                {
                    yield return Walk(-.1f,-.1f);
                    yield return Use(Plate("Door cabin"),"Open door to the cabin");
                    yield return Clock(() => game.Bay.CargoDoor.Aperture==1,10,"the guest opens her cabin");
                    yield return Way(-.1f,-.6f,-.1f,-1.75f);
                    yield return Shot("her-cabin");
                    yield return Way(-.1f,-.6f,.1f,.1f);
                    yield return Use(Plate("Door helm"),"Open door to the helm");
                    yield return Clock(() => game.Bay.Door.Aperture==1,10,"the guest opens the door to her helm");
                    yield return Way(-.1f,.5f,-.1f,1.62f);
                    yield return Use(new(.74f,.49f,2.1f),"Sit down");
                    yield return Clock(() => game.Seat==Expedition.Station.Window,10,"the guest sits beside the pilot");
                    yield return Shot("her-helm");
                }
                yield return Clock(() => game.Bay.CargoDoor.Open && game.Bay.Door.Open,90,"both see her doors open");
            }
            else if(Driller)
            {
                if(!Hosting)
                {
                    yield return Walk(1.1f,5);
                    yield return Use(new(.33f,1.15f,4.40f),"Open workshop door");
                    yield return Wait(3);
                    yield return Way(1,4.92f,-.3f,4.92f,-.9f,5,-1.44f,5.2f,-1.44f,7.18f,-.9f,7.3f,-.7f,8.3f);
                    yield return Shot("her-cab");
                    yield return Way(-.9f,7.3f,-1.44f,7.18f,-1.44f,5.2f,-.6f,4.95f,-.3f,4.92f,1,4.92f,1.35f,5.05f);
                    yield return Use(new(2.2f,1.15f,4.18f),"Open drill room door");
                    yield return Wait(3);
                    yield return Way(1.64f,4.6f,1.55f,3.78f);
                    yield return Shot("her-drill-room");
                    yield return Way(1.64f,4.6f,1.55f,5.2f);
                }
                // Where the air outside is thinner, this one shuts the door to the workshop.
                yield return Clock(() => game.Bay.CargoDoor.Open,90,"both see her drill room open");
            }
            else if(Ship.Ramped)
            {
                // The guest opens her doors and walks through every room.
                if(!Hosting)
                {
                    yield return Walk(0,6);
                    yield return Use(new(.06f,1.3f,7.72f),"Open engineering door");
                    yield return Wait(3);
                    yield return Walk(.06f,7.7f);
                    yield return Walk(.1f,9.9f);
                    yield return Walk(.05f,12.6f);
                    yield return Shot("her-cab");
                    yield return Walk(.1f,9.9f);
                    yield return Walk(.06f,8.6f);
                    yield return Walk(.06f,6.2f);
                    yield return Walk(0,5.6f);
                    yield return Use(new(0,1.2f,4.6f),"Open cargo bulkhead");
                    yield return Wait(3);
                    yield return Walk(0,3.4f);
                    yield return Walk(1.2f,-7.15f);
                    yield return Use(new(2.17f,1.17f,-8.305f),"stern");
                }
                yield return Clock(() => game.ObservedRamp.Open,40,"both see her ramp open");
                if(!Hosting)
                {
                    yield return Walk(0,-7);
                    yield return Walk(0,game.ObservedRamp.Tip.z-2.5f,.4f);
                    Note(game.Outside && game.Feet.Grounded,"the guest walks down her ramp");
                    yield return Aim(new Vector3(0,2,0));
                    yield return Shot("her-stern");
                    yield return Walk(0,-7);
                    yield return Walk(1.2f,-7.15f);
                    Note(!game.Outside,"and up again");
                    yield return Use(new(2.17f,1.17f,-8.305f),"Raise and seal");
                }
                yield return Clock(() => game.ObservedRamp.Safe,40,"both see it shut");
                if(!Hosting)
                {
                    yield return Walk(0,3.4f);
                    yield return Walk(0,5.6f);
                    yield return Walk(-1,6.4f);
                }
            }
            yield return Sync("walked");
            if(Hosting)
            {
                yield return Helm();
                yield return Engines();
                Press(Key.Space,Btn.R2,true);
                yield return Clock(() => game.Hovering && game.Altitude>150,60,"she lifts off with a guest");
                Press(Key.Space,Btn.R2,false);
                Press(Key.W,Btn.None,true);
                yield return Wait(6);
                Press(Key.W,Btn.None,false);
                yield return Tap(Key.X,Btn.Circle,20);
            }
            else yield return Clock(() => Pilot(0).Frame.Altitude>140,120,"the guest is carried up");
            yield return Sync("flying");
            Note(!game.Lost && (Hosting || crew.Visiting && !game.Outside),"nobody fell out");
            Say($"{Part} in flight at {game.transform.position:F2} in {game.AirRoom}, altitude {game.Altitude:F0}");
            yield return Shot("flight");
            yield return Sync("pictured");
            if(Hosting)
            {
                Press(Key.C,Btn.L2,true);
                double end=Time.realtimeSinceStartupAsDouble+120;
                while(game.Hovering && Time.realtimeSinceStartupAsDouble<end) yield return Step();
                Press(Key.C,Btn.L2,false);
                yield return Clock(() => !game.Hovering,20,"down again");
                Say($"landed with a guest, legs {game.damage.LegsIntact}, integrity {game.damage.Integrity:F0}, afloat {game.Afloat}");
            }
            yield return Sync("landed");
            yield return Wait(4);
            if(!Hosting)
            {
                Note(!game.Outside && !game.Lost && crew.Visiting,"the guest came down with her");
                if(game.Afloat==false)
                {
                    if(Van)
                    {
                        yield return Tap(Key.F,Btn.Triangle);
                        yield return Clock(() => game.Seat==Expedition.Station.Walking && !game.ChangingSeat,6,"the guest gets up");
                        yield return Way(-.1f,1.5f,-.1f,.4f);
                    }
                    yield return Walk(Step1.x,Step1.y);
                    yield return Clock(() => game.steps.CanOpen,20,"her stair is down");
                    yield return Use(Leaf(true),"Open side door");
                    yield return Clock(() => game.HatchAperture==1,10,"the guest opens her crew door");
                    yield return Walk(Foot.x,Foot.y,.3f);
                    Note(game.Outside && game.Feet.Grounded,"and steps down from it");
                    yield return Shot("her-side");
                }
                crew.Act(CrewAction.Return,1);
            }
            yield return Clock(() => Pilot(1)?.Aboard==1,60,"the guest is back in the own ship");
            yield return Wait(2);
            if(!Hosting) { Note(!crew.Visiting && !game.Outside,"home"); yield return Shot("home"); }
            yield return Sync("done");
        }
    }
}
#endif
