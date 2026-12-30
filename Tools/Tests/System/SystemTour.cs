#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using math=Unity.Mathematics.math;
using float3=Unity.Mathematics.float3;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The star, its worlds, their climate and the map, looked at in the running
    // game. PILOT_PART is map, worlds, warp or heat. Copied beside the runtime by run.py.
    public sealed class SystemTour : MonoBehaviour
    {
        const BindingFlags Any=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        const string Running="Heliopause.SystemTour";
        const float Frame=1f/30;
        static string Output => Environment.GetEnvironmentVariable("PILOT_OUTPUT");
        static string Meeting => Environment.GetEnvironmentVariable("PILOT_MEETING");
        static string Part => Environment.GetEnvironmentVariable("PILOT_PART");
        static ShipType Ship => ShipType.Kestrel;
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
        float notch;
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
                var check=new GameObject("System tour").AddComponent<SystemTour>();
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
                var state=new MouseState { delta=game ? look/game.Settings.look : look, position=point, scroll=new Vector2(0,120*notch) };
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
            notch=0;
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
            for(double end=Time.realtimeSinceStartupAsDouble+900;ShaderUtil.anythingCompiling && Time.realtimeSinceStartupAsDouble<end;) yield return Step();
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
                    if(Time.realtimeSinceStartupAsDouble-began>2400) throw new TimeoutException("Ten minutes in one stage. "+State());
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
            yield return Stage("menu",Begin());
            if(Part=="satellite") yield return Stage("satellite",SatelliteOrbits());
            else yield return Stage("numbers",Numbers());
            if(Part=="worlds") yield return Stage("worlds",Worlds());
            else if(Part=="last") { yield return Stage("warp",Warp()); yield return Stage("heat",Hot()); yield return Stage("worlds",Worlds()); }
            else if(Part=="final") { yield return Stage("map",Map()); yield return Stage("heat",Hot()); yield return Stage("warp",Warp()); yield return Stage("worlds",Worlds()); }
            else if(Part=="warp") yield return Stage("warp",Warp());
            else if(Part=="heat") { yield return Stage("heat",Hot()); yield return Stage("warp",Warp()); }
            else if(Part=="all") { yield return Stage("map",Map()); yield return Stage("worlds",Worlds()); yield return Stage("heat",Hot()); yield return Stage("warp",Warp()); }
            else if(Part=="noon") yield return Stage("noon",Weathered(1,.62f,true));
            else if(Part=="cold") { yield return Stage("cold",Weathered(3,-.6f,true)); yield return Stage("lanes",Lanes()); }
            else if(Part=="drill") yield return Stage("drill",DrillRoom());
            else if(Part=="lanes") yield return Stage("lanes",Lanes());
            else if(Part=="wheel") { yield return Stage("wheel",ByWheel()); }
            else if(Part=="pad") yield return Stage("pad",ByStick());
            else if(Part!="satellite") yield return Stage("map",Map());
            Say($"{faults} faults");
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }

        void Put(string name,object value) => typeof(Expedition).GetProperty(name,Any).SetValue(game,value);
        void Sit(Expedition.Station seat) => typeof(Expedition).GetMethod("SetStation",Any).Invoke(game,new object[]{seat});

        IEnumerator Begin()
        {
            game.OpenTitle();
            yield return Real(() => !TitleView.Current || TitleView.Current.Shown>=1,60,"the menu is up");
            yield return Frames(20);
            held.Add(Key.Enter); yield return Frames(2); held.Remove(Key.Enter); yield return Frames(2);
            yield return Real(() => { if(!game) game=Object.FindAnyObjectByType<Expedition>(); return game && game.Crew!=null && !game.AtTitle && !game.Boarding && !game.Paused; },400,"the world opens");
            yield return Frames(30);
        }

        static string C(FormattableString s) => FormattableString.Invariant(s);

        SatelliteForecast Forecast(Orbit release,Unity.Mathematics.double3 home,string expected)
        {
            double radius=OceanWorld.RadiusOf(release.World);
            var anchor=new HomeAnchor { World=release.World, East=radius*Math.Asin(home.x), North=radius*Math.Atan2(home.z,home.y) };
            var forecast=new SatelliteForecast();
            string lines="";
            for(int frame=0;frame<700;frame++)
            {
                lines=forecast.Read(release,anchor,"Ridge Camp");
                if(lines!="Checking orbit") break;
            }
            Must(lines.Split('\n').Length==4 && lines.Contains(expected),lines.Replace('\n',' '));
            return forecast;
        }

        IEnumerator SatelliteOrbits()
        {
            var sun=math.normalize(SolarSystem.Centre(0)-BinarySystem.Centre(0,0));
            var tangent=math.normalize(math.cross(BinarySystem.Pole,sun));
            var face=(Vector3)(float3)sun;
            foreach(int height in new[]{145000,1000000})
            {
                double radius=OceanWorld.RadiusOf(0)+height;
                double speed=Math.Sqrt(BinarySystem.Mu(0)/radius);
                int period=(int)Math.Round(2*Math.PI*radius/speed);
                var release=new Orbit(0,sun*radius,tangent*speed,0);
                var forecast=Forecast(release,tangent,height==145000?"Low":"Medium");
                double pass=height==145000?14.4:54.3;
                Must(Math.Abs(forecast.Round-period)<60 && Math.Abs(forecast.BestPass-pass*60)<30 &&
                    Math.Abs(forecast.NextPass-(period*.25-pass*30))<30,"round and overhead pass match Vesper plan");
                Forecast(release,math.normalize(math.cross(sun,tangent)),"Misses Ridge Camp");
                var slow=new Satellite(1,2,release,face,true);
                var fast=new Satellite(1,2,release,face,true);
                var edge=new Satellite(2,2,release,(Vector3)(float3)math.cross(sun,tangent),true);
                int shadows=0,dark=0;
                bool inside=false;
                double low=Satellite.Capacity;
                for(int t=1;t<=period;t++)
                {
                    slow.Advance(t+.25,1);
                    var light=SolarSystem.At(slow.Path.BarycentricPosition,t);
                    if(light.Visibility<.5f)
                    {
                        if(!inside) shadows++;
                        dark++;
                    }
                    inside=light.Visibility<.5f;
                    low=Math.Min(low,slow.Charge);
                }
                // A stationary sun and circular orbit give the central shadow.
                // Allow two minutes for the moving star and the other worlds.
                double expected=period*Math.Asin(OceanWorld.RadiusOf(0)/radius)/Math.PI;
                Must(shadows==1 && Math.Abs(dark-expected)<120 && low>0,
                    $"{height/1000} km: {shadows} shadow, {dark} s of {period}, minimum {low:F0} J");
                Must(Math.Abs(forecast.LongestDark-dark)<30,"forecast matches moving shadow");
                Must(fast.Advance(period,17)==17 && fast.Path.Epoch==17,"catch-up respects the frame budget");
                var save=new JourneyRecord { Version=JourneyRecord.Schema, Epoch=period, Satellites=new[]{fast.Capture()} };
                var read=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(save));
                Must(read.SchemaForOrders()==JourneyRecord.Relays && read.Satellites[0].Home==2,"relay survives journey JSON");
                fast=new Satellite(read.Satellites[0]);
                fast.Advance(period,period);
                Must(math.distance(slow.Path.RelativePosition,fast.Path.RelativePosition)<.001 &&
                    math.distance(slow.Path.RelativeVelocity,fast.Path.RelativeVelocity)<1e-6 &&
                    Math.Abs(slow.Charge-fast.Charge)<.01 && fast.Path.Epoch==period && release.Epoch==0,
                    "saved catch-up agrees within 1 mm, 1 micrometre/s and .01 J, leaving the ship alone");
                edge.Advance(period,period);
                Must(!edge.Transmitting && edge.Charge==0,"edge-on leaves drain the battery");
                edge.Normal=face;
                edge.Advance(period+1,1);
                Must(edge.Transmitting,"sun on the leaves wakes the radio");
                yield return null;
            }
            var fall=new Orbit(0,sun*(OceanWorld.RadiusOf(0)+Squall.TopFor(0)+5),-10*sun,0);
            Forecast(fall,sun,"Enters air in 1 s");
            Forecast(new Orbit(4,sun*(OceanWorld.RadiusOf(4)-1000),-sun,0),sun,"Hits ground now");
            var lost=new Satellite(3,2,fall,face,false);
            lost.Advance(10,10);
            lost=new Satellite(lost.Capture());
            Must(lost.Lost && !lost.Transmitting && lost.Advance(20,10)==0 && lost.Path.Epoch==1,"air entry freezes the loss epoch");
        }

        IEnumerator Numbers()
        {
            for(int w=0;w<OceanWorld.WorldCount;w++)
            {
                var light=SolarSystem.AtWorld(w,0);
                var (hot,cold)=WorldClimate.Range(w);
                Say(C($"{OceanWorld.Name(w)} star {light.Distance*1e-6:F1} Mm light {light.Irradiance:F2} bright {light.Brightness:F2} disc {2*light.AngularRadius*Mathf.Rad2Deg:F2} deg, mean {WorldClimate.Mean(w):F1} index {WorldClimate.Base(w):F2} day {hot:F0} night {cold:F0} reach {BinarySystem.Reach(w)*1e-6:F2} Mm"));
                // The day of a place told ahead against what comes to pass.
                double lat=.3,lon=1.1;
                var day=WorldClimate.DayAt(w,lat,lon,20,20000);
                float worst=0;
                for(int i=0;i<=8;i++)
                {
                    double t=i*day.Length/16;
                    float told=day.At(t), real=WorldClimate.Celsius(w,lat,lon,20,20,20000+t);
                    worst=Mathf.Max(worst,Mathf.Abs(told-real));
                    if(i%2==0) Say(C($"   +{t/3600:F0} h told {told:F1} real {real:F1} sun {SolarSystem.Surface(w,lat,lon,0,20000+t).Direction.y:F2} told {day.Sun(t):F2}"));
                }
                Say(C($"   high {day.High:F1} low {day.Low:F1} sunrise {day.Sunrise/3600:F1} h sunset {day.Sunset/3600:F1} h deadly {day.UntilDeadly/3600:F1} h safe {day.UntilSafe/3600:F1} h, told wrong by up to {worst:F1}"));
            }
            for(int a=0;a<5;a++) for(int b=a+1;b<5;b++)
            {
                double least=double.MaxValue,most=0;
                for(double t=0;t<200*86400;t+=7200) { double d=math_length(BinarySystem.Separation(a,b,t)); least=Math.Min(least,d); most=Math.Max(most,d); }
                Say(C($"200 days {OceanWorld.Name(a)} to {OceanWorld.Name(b)} {least*1e-6:F1} to {most*1e-6:F1} Mm"));
            }
            yield return Step();
        }
        static double math_length(Unity.Mathematics.double3 v) => Unity.Mathematics.math.length(v);

        IEnumerator Map()
        {
            Sit(Expedition.Station.Helm);
            yield return Frames(20);
            yield return Tap(Key.M,Btn.Touch);
            var map=game.Map;
            Must(map.Open,"the map opens");
            if(map.FocusedWorld>=0) { yield return Tap(Key.Escape,Btn.Circle); yield return Tap(Key.Escape,Btn.Circle); if(!map.Open) yield return Tap(Key.M,Btn.Touch); }
            yield return Shot("system",20);
            foreach(int w in new[]{3,4,1})
            {
                point=map.WorldPixel(w); yield return Frames(20);
                yield return Click(map.WorldPixel(w));
                yield return Shot("select-"+OceanWorld.Name(w));
                yield return Frames(20);
            }
            held.Add(Key.T);
            yield return Wait(1.5f); yield return Shot("ahead-a",0);
            yield return Wait(2.5f); yield return Shot("ahead-b",0);
            held.Remove(Key.T);
            yield return Wait(2);
            foreach(int w in new[]{0,2})
            {
                IEnumerator Twice(int x) { point=map.WorldPixel(x); yield return Frames(3); for(int i=0;i<2;i++) { click=true; yield return Frames(1); click=false; yield return Frames(1); } yield return Frames(2); }
                yield return Twice(w);
                yield return Frames(8); yield return Shot("coming-"+OceanWorld.Name(w),0);
                yield return Wait(1.2f); yield return Shot("pair-"+OceanWorld.Name(w));
                int moon=OceanWorld.Moon(w);
                yield return Twice(moon);
                Note(map.FocusedWorld==moon,"the second double click goes to the moon");
                yield return Shot("globe-"+OceanWorld.Name(moon));
                yield return Tap(Key.Escape,Btn.Circle); yield return Frames(20);
                Note(map.FocusedWorld<0 && map.Open,"one step back shows the pair");
                yield return Shot("back-"+OceanWorld.Name(w));
                yield return Tap(Key.Escape,Btn.Circle); yield return Wait(1.2f);
                Note(map.Open,"the next step shows the system");
            }
            point=map.WorldPixel(1); yield return Frames(3); for(int i=0;i<2;i++) { click=true; yield return Frames(1); click=false; yield return Frames(1); } yield return Frames(2);
            Note(map.FocusedWorld==1,"a planet without a moon opens at once");
            yield return Shot("globe-OCHRE");
            yield return Tap(Key.Escape,Btn.Circle);
            yield return Shot("end");
        }

        // A level clearing where the star stands at this height, morning or evening.
        bool Clearing(int world,float sine,bool evening,out LandingSite site)
        {
            var light=SolarSystem.AtWorld(world,BinarySystem.Time).PlanetDirection;
            var pole=new Vector3((float)BinarySystem.Pole.x,(float)BinarySystem.Pole.y,(float)BinarySystem.Pole.z);
            var side=Vector3.Cross(pole,light).normalized*(evening?1:-1);
            var up=light*sine-side*Mathf.Sqrt(1-sine*sine);
            double r=OceanWorld.RadiusOf(world),east=Math.Asin(up.x)*r,north=Math.Atan2(up.z,up.y)*r;
            for(int i=0;i<40000;i++)
            {
                double range=40+i*(1+.01*i),turn=i*2.39996323;
                int x=(int)Math.Round((east+Math.Cos(turn)*range)/4)*4,z=(int)Math.Round((north+Math.Sin(turn)*range)/4)*4;
                float h=OceanWorld.IntactHeight(world,x,z,0);
                if(h<4 || h>40) continue;
                if(LandingSite.Survey(world,x,z,h,out site,out _)) return true;
            }
            site=default;
            return false;
        }

        IEnumerator Settle(LandingSite site)
        {
            game.InOrbitOff();
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            yield return Frames(90);
        }

        IEnumerator Worlds()
        {
            Sit(Expedition.Station.Helm);
            foreach(int w in new[]{1,0,2,3})
            foreach(var (name,sine,evening) in new[]{("noon",.93f,false),("low",.12f,true),("night",-.5f,true)})
            {
                if(w==0 && name=="low") continue;
                OceanWorld.World=w;
                if(!Note(Clearing(w,sine,evening,out var site),$"ground on {OceanWorld.Name(w)} at {name}",true)) continue;
                yield return Settle(site);
                if(!game.Exterior) yield return Tap(Key.V,Btn.None);
                double lat=site.Latitude,lon=site.Longitude;
                yield return Wait(2);
                var day=WorldClimate.DayAt(w,lat,lon,site.Deck,BinarySystem.Time);
                Say(C($"{OceanWorld.Name(w)} {name}: sun {game.Sun.Direction:F2} light {game.Sun.Irradiance:F2} air {game.Elements.Open:F1} high {day.High:F0} low {day.Low:F0} biome {Habitat.Sample(site.East,site.North,site.Deck,Vector3.up).BiomeName} zone {Habitat.Sample(site.East,site.North,site.Deck,Vector3.up).Zone.Celsius:F1} ev {game.eyes.GetComponent<CameraResponse>().ExposureEV:F2} lum {game.eyes.GetComponent<CameraResponse>().MeteredLuminance:F3}"));
                yield return Shot($"{OceanWorld.Name(w)}-{name}",30);
                // Toward the star from the cockpit.
                yield return Tap(Key.V,Btn.None);
                game.StopTurn(site.Pose*Quaternion.Euler(0,Mathf.Atan2(game.Sun.Direction.x,game.Sun.Direction.z)*Mathf.Rad2Deg,0));
                yield return Shot($"{OceanWorld.Name(w)}-{name}-star",60);
            }
            foreach(int w in new[]{1,0,2,3})
            {
                OceanWorld.World=w;
                var sun=SolarSystem.AtWorld(w,BinarySystem.Time).PlanetDirection;
                var up=(sun+new Vector3(.5f,.6f,-.3f)).normalized;
                game.Local.ManualEntry(Math.Asin(up.x),Math.Atan2(up.z,up.y),600000,Vector3.zero);
                Put("Path",game.Local.Exit()); Put("InOrbit",true);
                game.StopTurn(Quaternion.Euler(48,40,0));
                if(!game.Exterior) yield return Tap(Key.V,Btn.None);
                yield return Shot($"{OceanWorld.Name(w)}-orbit",60);
                yield return Tap(Key.V,Btn.None);
                var d=game.Sun.Direction;
                game.StopTurn(Quaternion.LookRotation(d));
                yield return Shot($"{OceanWorld.Name(w)}-sun",60);
            }
        }

        IEnumerator Warp()
        {
            Sit(Expedition.Station.Helm);
            if(!game.EngineOn) yield return Tap(Key.I,Btn.None);
            yield return Until(() => game.EngineOn && game.DriveReady,30,"the engines run");
            // When Ochre stands behind the star, seen from Vesper.
            double when=0,best=2;
            for(double t=0;t<900000;t+=600)
            {
                var star=SolarSystem.Centre(t)-BinarySystem.Centre(0,t); var there=BinarySystem.Separation(0,1,t);
                double c=Unity.Mathematics.math.dot(star,there)/math_length(star)/math_length(there);
                if(-c<best) { best=-c; when=t; }
            }
            Say(C($"Ochre behind the star at {when/3600:F1} h, {Math.Acos(-best)*57.3:F2} degrees off"));
            foreach(var (from,to,epoch) in new[]{(0,1,when),(1,2,20000.0),(2,3,20000.0),(3,0,20000.0),(0,4,20000.0)}) yield return Cross(from,to,epoch);
        }

        IEnumerator Cross(int from,int to,double epoch)
        {
            BinarySystem.Reset(epoch);
            OceanWorld.World=from;
            var toward=BinarySystem.Separation(from,to,epoch);
            var up=new Vector3((float)toward.x,(float)toward.y,(float)toward.z).normalized;
            up=(up+Vector3.Cross(up,Vector3.right)*.8f).normalized;
            var path=new Orbit(Math.Atan2(up.z,up.y),Math.Asin(up.x),from);
            Put("Path",path); Put("InOrbit",true);
            game.StopTurn(Quaternion.identity);
            yield return Frames(20);
            if(!Note(game.Route.Select(to),$"{OceanWorld.Name(to)} can be chosen",true)) yield break;
            game.Route.Observe(game.Path,game.Attitude);
            game.StopTurn(Quaternion.LookRotation(game.Route.Target));
            yield return Frames(3);
            Say($"{OceanWorld.Name(from)} to {OceanWorld.Name(to)} clear {game.Route.Clear} aligned {game.Route.Aligned} eclipsed {game.Route.Eclipsed} obstacle {game.Route.Obstacle}");
            yield return Tap(Key.J,Btn.None);
            yield return Until(() => game.Route.Active,20,$"warp to {OceanWorld.Name(to)} begins");
            if(!game.Route.Active) yield break;
            float all=game.Route.SecondsLeft,turn=0,integrity=game.damage.Integrity; double near=1e18,close=1e18,power=game.PowerPercent; var was=game.Rotation; bool shown=false;
            while(game.Route.Active)
            {
                yield return Step();
                near=Math.Min(near,game.Sun.Distance);
                if(watched>=0 && game.Route.Active) close=Math.Min(close,math_length(BinarySystem.Centre(watched,BinarySystem.Time)-game.Route.BarycentricPosition)-OceanWorld.RadiusOf(watched));
                if(game.Route.Active) turn=Mathf.Max(turn,Quaternion.Angle(was,game.Rotation)*30); was=game.Rotation;
                if(!shown && to==1 && game.Route.Progress>.42f) { shown=true; yield return Shot("past-the-star",0); }
            }
            Say(C($"{OceanWorld.Name(from)} to {OceanWorld.Name(to)} took {all:F0} s, nearest to the star {near*1e-6:F1} Mm, to the body in the lane {(close<1e17?close*1e-3:-1):F0} km above its ground, turned at most {turn:F0} deg/s, hull {integrity:F0} to {game.damage.Integrity:F0}, power {power:F0} to {game.PowerPercent:F0}, arrived at {OceanWorld.Name(OceanWorld.World)} altitude {game.Path.Altitude:F0} safe {game.Path.OrbitSafe}"));
            yield return Shot("arrived-"+OceanWorld.Name(to),40);
        }

        IEnumerator Lanes()
        {
            Sit(Expedition.Station.Helm);
            if(!game.EngineOn) yield return Tap(Key.I,Btn.None);
            yield return Until(() => game.EngineOn && game.DriveReady,30,"the engines run");
            // When Cinder stands in the lane from Rime to Vesper, and Vesper in that from Ochre to Lumen.
            double Meets(int from,int to,int body,out double least)
            {
                double when=0; least=1e18;
                for(double t=0;t<200*86400;t+=300)
                {
                    var ray=BinarySystem.Separation(from,to,t); var off=BinarySystem.Separation(from,body,t);
                    double range=math_length(ray),foot=Unity.Mathematics.math.dot(off,ray)/range;
                    if(foot<=0 || foot>=range) continue;
                    double wide=math_length(off-ray/range*foot);
                    if(wide<least) { least=wide; when=t; }
                }
                return when;
            }
            foreach(var (from,to,body) in new[]{(3,0,4),(0,3,2),(1,2,0)})
            {
                double when=Meets(from,to,body,out double least);
                Say(C($"{OceanWorld.Name(body)} stands {least*1e-3:F0} km from the lane {OceanWorld.Name(from)} to {OceanWorld.Name(to)} at {when/3600:F1} h"));
                watched=body;
                yield return Cross(from,to,when);
                watched=-1;
            }
            foreach(var (from,to) in new[]{(0,1),(1,0),(0,2),(2,0),(0,3),(3,0),(0,4),(4,0)}) yield return Cross(from,to,43000);
        }
        int watched=-1;

        // Somebody outside in a deadly hour: in the open, in the shade of the ship, in a
        // tunnel, in a home with power and in one without.
        sealed class Land : IHomeWorld
        {
            public bool Ground(int world,double east,double north,out float height) { height=OceanWorld.IntactHeight(world,east,north,0); return true; }
            public HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind) => HomeRefusal.None;
            public bool Reaches(int peer,HomeSite site,Vector3 local) => true;
            public bool ShipNear(int peer,int world,double east,double north) => true;
            public bool MayBuild(int peer,int owner) => true;
            public HomeRefusal Standing(HomeSite site,in HomeFitting spot) => HomeRefusal.None;
            public bool Celled(int slot) => false;
            public HomeRefusal AtPort(int peer,int ship,HomeSite site) => HomeRefusal.None;
            public bool Trodden(HomeSite site,in HomeFitting spot) => false;
            public bool Present(int peer,HomeSite site) => true;
        }
        void Place(Vector3 at,float heading,float gaze=2)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false; game.transform.position=at; motor.enabled=true;
            typeof(Expedition).GetField("yaw",Any).SetValue(game,heading); typeof(Expedition).GetField("pitch",Any).SetValue(game,gaze);
        }
        Vector3 Down(Vector3 at)
        {
            Physics.SyncTransforms();
            foreach(var hit in Physics.RaycastAll(at+Vector3.up*40,Vector3.down,90,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) if(GroundBed.Terrain(hit.collider)) at=hit.point;
            return at+Vector3.up*.05f;
        }
        void Read(string where) => Say(C($"{where}: open {game.Elements.Open:F1} felt {game.Elements.Felt:F1} strain {game.Elements.Strain:F2} body {game.Elements.Body:F2} air {game.Air:F0}% drain {game.Exposure.SuitDrain:F2} acid {game.Exposure.Acid:F2} indoors {game.Home.Indoors} outside {game.Outside} message '{game.Message}'"));
        IEnumerator Spend(float seconds)
        {
            Time.captureDeltaTime=.1f;
            for(float t=0;t<seconds && game.Outside && !game.Lost;t+=.1f) yield return Step();
            Time.captureDeltaTime=Frame;
        }

        IEnumerator Weathered(int world,float sine,bool evening)
        {
            OceanWorld.World=world;
            Must(Clearing(world,sine,evening,out var site),"ground");
            if(game.EngineOn) game.IsolateDrive();
            Sit(Expedition.Station.Walking);
            yield return Settle(site);
            for(int k=0;k<900 && (game.weather.LocalAir.Rain>.01f || game.weather.LocalAir.Severity>.05f);k++) yield return Step();
            string name=OceanWorld.Name(world);
            Read(name+" aboard");
            Place(Down(new Vector3(16,0,4)),200);
            yield return Wait(4); Read(name+" in the open"); yield return Shot(name+"-open",0);
            float open=game.Elements.Felt;
            // Where the ship stands before the sun.
            var sun=Quaternion.Inverse(game.Rotation)*game.Sun.Direction; sun.y=0;
            if(world==1)
            {
                Vector3 dark=default; bool found=false;
                var beam=Quaternion.Inverse(game.Rotation)*game.Sun.Direction;
                for(int i=0;i<400 && !found;i++)
                {
                    dark=Down(Quaternion.Euler(0,i*11,0)*new Vector3(4.5f+.012f*i,0,0));
                    found=Physics.Raycast(dark+Vector3.up*1.2f,beam,40) && Physics.Raycast(dark+Vector3.up*.3f,beam,40) && !Physics.CheckSphere(dark+Vector3.up*1.2f,.9f) && !Physics.Raycast(dark+Vector3.up*1.2f,Vector3.up,8);
                }
                Say(C($"shade at {dark:F1} found {found}")); game.Rescue(); yield return Wait(2);
                Place(dark,Mathf.Atan2(-sun.x,-sun.z)*Mathf.Rad2Deg);
                yield return Wait(4); Read(name+" in the shade of the ship"); yield return Shot(name+"-shade",0);
                Note(game.Elements.Felt<open-10,"shade is cooler than the open");
            }
            // The earth mover, by hand, for a while.
            Place(Down(new Vector3(20,0,-6)),90,28);
            yield return Wait(1);
            foreach(var key in new[]{Key.Digit1,Key.Digit2,Key.Digit3,Key.Digit4,Key.Digit5,Key.Digit6,Key.Digit7,Key.Digit8})
            {
                if(game.Pack.Held==Inventory.Tool.Mover) break;
                yield return Tap(key,Btn.None); yield return Wait(.8f);
            }
            Note(game.Pack.Held==Inventory.Tool.Mover,"the earth mover is in the hand");
            click=true; yield return Wait(4); yield return Shot(name+"-digging",0); held.Add(Key.W); yield return Wait(9); held.Clear(); click=false;
            yield return Wait(3); Read(name+" where he dug by hand"); yield return Shot(name+"-dug",0);
            // The same strokes, but enough of them for a tunnel of twenty metres. He walks in.
            var from=Down(new Vector3(24,0,8)); var way=Vector3.right;
            double ox=game.Latitude*OceanWorld.Radius, oz=game.SurfaceAngle*OceanWorld.Radius; float level=game.Local.Position.y;
            void Bite(Vector3 a) { var p=game.Rotation*a; GroundJudge.Now(OceanWorld.World,new GroundChange(GroundKind.Dig,ox+p.x,level+p.y,oz+p.z,default,1.05f)); }
            for(int i=0;i<=26;i++)
            {
                float far=i*.8f, deep=Mathf.Min(far,15)*Mathf.Tan(17*Mathf.Deg2Rad);
                Bite(from+way*far+Vector3.up*(.85f-deep)); Bite(from+way*far+Vector3.up*(1.4f-deep));
                yield return Step();
            }
            for(int i=0;i<900 && !(i>150 && DugGround.Laid);i++) yield return Step();
            Place(from-way*1.5f,90,8);
            yield return Wait(2);
            for(int i=0;i<520 && game.transform.position.x<from.x+18.5f;i++)
            {
                var error=Turn(new Vector3(from.x+20,0,from.z)-new Vector3(game.transform.position.x,0,game.transform.position.z)+Vector3.down*.6f);
                look=error*.5f; held.Add(Key.W); yield return Step();
            }
            held.Clear();
            yield return Wait(4); Read(C($"{name} in the tunnel, {game.transform.position.x-from.x:F1} m in and {from.y-game.transform.position.y:F1} m down")); yield return Shot(name+"-tunnel",0);
            Note(game.Elements.Strain<.8f,"a tunnel saves him");
            // A shelter beside the ship.
            HomeSite camp=null;
            game.Home.Ledger.Provision(game.FreightPeer,5000);
            var refusal=HomeRefusal.Changed;
            for(int i=0;i<24 && refusal!=HomeRefusal.None;i++)
            {
                var spot=Quaternion.Euler(0,i*31,0)*new Vector3(26+i,0,0); var p=game.Rotation*spot;
                refusal=game.Home.Ledger.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor, Anchor=new HomeAnchor { World=world,
                    East=ox+p.x, North=oz+p.z, Level=OceanWorld.IntactHeight(world,ox+p.x,oz+p.z,0)+.6f, Heading=70 } },new Land(),out camp);
            }
            if(!Note(refusal==HomeRefusal.None,"a shelter stands, "+refusal)) yield break;
            yield return Wait(3);
            var root=game.Home.Of(camp).Root;
            Place(root.TransformPoint(HomeShape.Centre(HomeShape.Origin)+Vector3.up*.15f),root.eulerAngles.y+180);
            Physics.SyncTransforms();
            yield return Wait(12); Read(C($"{name} in a shelter with power, share {camp.Power.Share:F2} stored {camp.Power.Stored:F2} kWh")); yield return Shot(name+"-shelter",0);
            Note(game.Home.Indoors && game.Elements.Strain<.4f,"a home with power saves him");
            foreach(var part in camp.Parts.Values.ToArray()) if(part.Kind==HomeKind.FieldDoor) camp.Power.Set(part.Key,false,0);
            yield return Wait(20); Read(C($"{name} in the same shelter without power, share {camp.Power.Share:F2} stored {camp.Power.Stored:F2} kWh"));
            foreach(var part in camp.Parts.Values.ToArray()) if(part.Kind==HomeKind.FieldDoor) camp.Power.Set(part.Key,false,0);
            float felt=game.Elements.Felt;
            Note(Mathf.Abs(felt-20)<Mathf.Abs(open-20)-10,"without power it is still better than the open");
            // The last air in the deadly open. He must wake up aboard.
            Place(Down(new Vector3(16,0,4)),200);
            yield return Wait(6);
            for(int i=0;i<30;i++) game.Pack.Draw(600);
            typeof(Expedition).GetField("suitSeconds",Any).SetValue(game,1.5);
            Read(name+" with the last breath");
            yield return Spend(20);
            Read(name+" afterwards");
            Note(!game.Lost && !game.Outside,"an empty bottle in the weather ends aboard");
            yield return Wait(4); yield return Shot(name+"-aboard",0);
            // And the long way: fainting.
            Place(Down(new Vector3(16,0,4)),200);
            typeof(Expedition).GetField("suitSeconds",Any).SetValue(game,600.0);
            double clock=BinarySystem.Time;
            bool half=false;
            for(int i=0;i<6 && game.Outside && !game.Lost;i++) { yield return Spend(60); Read(C($"{name} outside for {BinarySystem.Time-clock:F0} s")); if(!half && game.Elements.Body>.5f) { half=true; yield return Shot(name+"-swimming",0); } }
            Note(!game.Lost,"nothing is lost");
        }

        // The driller's open room has the weather of the ground below it.
        IEnumerator DrillRoom()
        {
            OceanWorld.World=1;
            Must(Clearing(1,.62f,true,out var site),"ground");
            if(game.EngineOn) game.IsolateDrive();
            Sit(Expedition.Station.Walking);
            yield return Settle(site);
            Read($"{game.Hull.Name} cabin, room {game.AirRoom}");
            bool found=false;
            for(float z=-3;z<4.2f && !found;z+=.2f) for(float x=-2.2f;x<2.3f && !found;x+=.2f)
            {
                var at=new Vector3(x,.05f,z);
                if(game.ObservedHull.Air.At(at)!=ShipAir.Room.Cargo || Engineering.Outside(at) || !Physics.Raycast(at+Vector3.up*.5f,Vector3.down,.8f) || Physics.CheckSphere(at+Vector3.up,.35f)) continue;
                found=true; Place(at,180); Say(C($"stands at {at:F1}"));
            }
            Note(found,"a place to stand in the drill room");
            yield return Wait(5); Read($"in the drill room, room {game.AirRoom}, suit {game.OnSuit}"); yield return Shot("drill-room",0);
            Note(game.Elements.Strain>1,"the open room is as hot as the shade");
            Time.captureDeltaTime=.1f; for(int i=0;i<4000 && game.AirRoom==ShipAir.Room.Cargo && !game.Lost;i++) yield return Step(); Time.captureDeltaTime=Frame;
            yield return Wait(1); Read($"at last, room {game.AirRoom}"); Note(!game.Lost && game.AirRoom!=ShipAir.Room.Cargo,"he wakes up in the cabin");
        }

        IEnumerator Notches(int n,int each=9) { for(int i=0;i<Mathf.Abs(n);i++) { notch=Mathf.Sign(n); yield return Step(); yield return Frames(each); } yield return Wait(1.2f); }
        string Chart() => C($"open {game.Map.Open} world {game.Map.FocusedWorld} family {((StarPlot)typeof(StarMap).GetField("plot",Any).GetValue(game.Map)).Family} chosen {game.Map.SelectedWorld}");
        IEnumerator ByWheel()
        {
            Sit(Expedition.Station.Helm);
            yield return Frames(20);
            yield return Tap(Key.M,Btn.Touch);
            var map=game.Map;
            Must(map.Open,"the map opens");
            for(int i=0;i<3 && map.FocusedWorld>=0;i++) { yield return Tap(Key.Escape,Btn.Circle); yield return Wait(1); }
            Say("start "+Chart());
            foreach(int w in new[]{2,0,1})
            {
                point=map.WorldPixel(w); yield return Frames(5);
                for(int i=0;i<16 && map.FocusedWorld<0;i++) { yield return Notches(3); if(map.FocusedWorld<0) { point=map.WorldPixel(w); yield return Frames(3); } if(i%3==0) Say($"in {i} "+Chart()); }
                Note(map.FocusedWorld==w,$"the wheel goes in to {OceanWorld.Name(w)}, "+Chart()); yield return Shot("wheel-in-"+OceanWorld.Name(w),0);
                for(int i=0;i<24 && (map.FocusedWorld>=0 || Chart().Contains("family -1")==false);i++) { yield return Notches(-3); if(i%3==0) Say($"out {i} "+Chart()); }
                yield return Notches(-12);
                Note(map.Open && map.FocusedWorld<0,$"the wheel comes back out of {OceanWorld.Name(w)}, "+Chart()); yield return Shot("wheel-out-"+OceanWorld.Name(w),0);
            }
            if(map.Open) yield return Tap(Key.M,Btn.Touch);
        }

        IEnumerator ByStick()
        {
            Sit(Expedition.Station.Helm);
            yield return Frames(20);
            yield return Tap(Key.M,Btn.Touch);
            var map=game.Map;
            Must(map.Open,"the map opens");
            for(int i=0;i<3 && map.FocusedWorld>=0;i++) { yield return Tap(Key.Escape,Btn.Circle); yield return Wait(1); }
            Say("start "+Chart()+$" pad {game.Hands.OnPad}"); yield return Shot("pad-system",0);
            foreach(int w in new[]{2,0,1})
            {
                game.Hands.Put(map.WorldPixel(w)); yield return Frames(5);
                yield return Tap(Key.None,Btn.Cross); yield return Wait(.6f); Say("one press "+Chart());
                game.Hands.Put(map.WorldPixel(w)); yield return Frames(3);
                yield return Tap(Key.None,Btn.Cross,1); yield return Tap(Key.None,Btn.Cross,1); yield return Wait(1.6f);
                Say("two presses "+Chart()); yield return Shot("pad-pair-"+OceanWorld.Name(w),0);
                if(OceanWorld.Moon(w)>=0)
                {
                    game.Hands.Put(map.WorldPixel(OceanWorld.Moon(w))); yield return Frames(3);
                    yield return Tap(Key.None,Btn.Cross,1); yield return Tap(Key.None,Btn.Cross,1); yield return Wait(1.6f);
                    Note(map.FocusedWorld==OceanWorld.Moon(w),"the pad goes in to the moon, "+Chart()); yield return Shot("pad-moon-"+OceanWorld.Name(w),0);
                    yield return Tap(Key.None,Btn.Circle); yield return Wait(1.2f); Say("one step back "+Chart());
                }
                else Note(map.FocusedWorld==w,"the pad goes in, "+Chart());
                yield return Tap(Key.None,Btn.Circle); yield return Wait(1.4f);
                Note(map.Open && map.FocusedWorld<0 && Chart().Contains("family -1"),"the pad comes back to the system, "+Chart());
            }
            // The triggers are the wheel.
            game.Hands.Put(map.WorldPixel(2)); yield return Frames(5);
            r2=1; for(int i=0;i<240 && map.FocusedWorld<0;i++) yield return Step(); r2=0; yield return Wait(1);
            Say("held trigger "+Chart()); yield return Shot("pad-trigger",0);
            l2=1; for(int i=0;i<300 && (map.FocusedWorld>=0 || !Chart().Contains("family -1"));i++) yield return Step(); l2=0; yield return Wait(1);
            Say("other trigger "+Chart());
            Note(map.Open,"the map stays open");
            yield return Tap(Key.None,Btn.Circle); Note(!map.Open,"circle closes the system");
        }

        IEnumerator Hot()
        {
            bool proven=false;
            const BindingFlags hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            foreach(var (world,name,sine,evening) in new[]{(1,"noon",.62f,true),(1,"noon2",.75f,true),(1,"noon3",.5f,true),(1,"noon4",.9f,true)})
            {
                OceanWorld.World=world;
                if(!Note(Clearing(world,sine,evening,out var site),"ground",true)) continue;
                game.enabled=true;
                if(game.EngineOn) game.IsolateDrive();
                Sit(Expedition.Station.Walking);
                yield return Settle(site);
                // Fair weather, so that only the heat is at work.
                for(int k=0;k<900 && (game.weather.LocalAir.Rain>.01f || game.weather.LocalAir.Severity>.05f);k++) yield return Step();
                Say(C($"severity {game.weather.LocalAir.Severity:F2} rain {game.weather.LocalAir.Rain:F2}"));
                if(game.weather.LocalAir.Severity>.05f || proven) continue;
                proven=true;
                var motor=game.GetComponent<CharacterController>();
                Physics.SyncTransforms();
                // Fair weather, so that only the heat is at work.
                for(int k=0;k<400 && (game.weather.LocalAir.Rain>.01f || game.Exposure.Acid>0);k++) yield return Step();
                var at=new Vector3(16,0,4);
                foreach(var hit in Physics.RaycastAll(at+Vector3.up*40,Vector3.down,90,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) if(GroundBed.Terrain(hit.collider)) at=hit.point;
                motor.enabled=false; game.transform.position=at+Vector3.up*.05f; motor.enabled=true;
                typeof(Expedition).GetField("yaw",hidden).SetValue(game,200f); typeof(Expedition).GetField("pitch",hidden).SetValue(game,1f);
                yield return Frames(60);
                yield return Shot($"{OceanWorld.Name(world)}-{name}-a",0);
                Time.captureDeltaTime=.1f;
                float spent=0; bool swim=false; double began=game.SuitSeconds;
                Say(C($"{OceanWorld.Name(world)} open {game.Elements.Open:F1} felt {game.Elements.Felt:F1} strain {game.Elements.Strain:F2} drain {game.Exposure.SuitDrain:F2} outside {game.Outside} suit {game.OnSuit}"));
                while(spent<(world==1?420:120) && game.Outside && !game.Lost)
                {
                    yield return Step(); spent+=.1f;
                    if(!swim && game.Elements.Body>.7f) { swim=true; Time.captureDeltaTime=Frame; yield return Shot($"{OceanWorld.Name(world)}-{name}-b",8); Time.captureDeltaTime=.1f; }
                    if(Mathf.Abs(spent%60)<.05f) Say(C($"   {spent:F0} s body {game.Elements.Body:F2} felt {game.Elements.Felt:F1} air {game.Air:F0} pace {game.Elements.Vigour:F2} message '{game.Message}'"));
                }
                Time.captureDeltaTime=Frame;
                Say(C($"{OceanWorld.Name(world)} after {spent:F0} s: outside {game.Outside} lost {game.Lost} body {game.Elements.Body:F2} air {game.Air:F0} used {began-game.SuitSeconds:F0} s message '{game.Message}'"));
                yield return Shot($"{OceanWorld.Name(world)}-{name}-c",30);
            }
        }
    }

    static class SystemTourTools
    {
        internal static void InOrbitOff(this Expedition game)
        {
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
            game.Route.LeaveOrbit();
        }
    }
}
#endif
