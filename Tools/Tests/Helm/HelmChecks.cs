#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Flies the production Flight step with real key states and asks one thing
    // of every combination. The ship must go where the held keys say, in any
    // wind, after any takeoff and whichever way up a crash left it.
    // Run HELIOPAUSE_FREIGHT_TEST=helm Tools/Tests/Freight/freight-tests.sh.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class HelmChecks
    {
        const string Running="Heliopause.HelmTests";
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        const float Dt=1f/60;
        static Expedition game;
        static Keyboard keys;
        static Mouse mouse;
        static Action<Hands,float> flight;
        static object charge;
        static double weather;
        static StreamWriter trace;
        static float clock;

        public static void Start()
        {
            SessionState.SetBool(Running,true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            ShaderUtil.allowAsyncCompilation=false;
            QualitySettings.realtimeReflectionProbes=false;
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register() => EditorApplication.playModeStateChanged+=state=>
        {
            if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running,false)) return;
            game=Object.FindAnyObjectByType<Expedition>();
            game.StartCoroutine(Guard(Run()));
        };

        // Unity abandons a coroutine that throws. Exit instead of timing out.
        static IEnumerator Guard(IEnumerator run)
        {
            while(true)
            {
                object next;
                try
                {
                    if(!run.MoveNext()) yield break;
                    next=run.Current;
                }
                catch(Exception error)
                {
                    Debug.Log("FAIL "+error);
                    trace?.Dispose();
                    EditorApplication.Exit(1);
                    yield break;
                }
                yield return next is IEnumerator inner ? Guard(inner) : next;
            }
        }

        static bool failed;
        static void Check(bool ok,string what)
        {
            Debug.Log((ok?"PASS ":"FAIL ")+what);
            failed|=!ok;
        }

        static void Press(params Key[] down)
        {
            InputSystem.QueueStateEvent(keys,new KeyboardState(down));
            InputSystem.Update();
        }

        static void Put(object target,string name,object value)
        {
            var field=target.GetType().GetField(name,Hidden);
            if(field!=null) field.SetValue(target,value);
            else target.GetType().GetProperty(name,Hidden).GetSetMethod(true).Invoke(target,new[]{value});
        }

        static void Step()
        {
            flight(game.Hands,Dt);
            weather+=Dt;
            clock+=Dt;
            Sky(weather);
        }

        static void Sky(double seconds)
        {
            weather=seconds;
            game.weather.Airflow.Follow(seconds,Mathf.Max(0,game.Altitude),OceanWorld.Point(game.Latitude,game.SurfaceAngle));
        }

        static void Fly(float seconds,params Key[] down)
        {
            Press(down);
            for(float t=0;t<seconds;t+=Dt)
            {
                Step();
                if(Mathf.Repeat(clock,.05f)<Dt) Trace(string.Join("+",down));
            }
        }

        // The manoeuvre being recorded, if any.
        static string scene;
        static void Trace(string held)
        {
            if(scene==null) return;
            var body=Body;
            var wind=Quaternion.Inverse(Quaternion.Euler(0,Heading,0))*game.weather.Airflow.Wind;
            trace?.WriteLine(FormattableString.Invariant($"{scene},{held},{clock:F2},{body.x:F3},{body.y:F3},{body.z:F3},{wind.x:F1},{wind.z:F1},{Heading:F1},{game.Attitude.y:F2},{game.Bank:F2},{game.Rotation.eulerAngles.z:F2},{game.Altitude:F2},{game.Translation.x:F2},{game.Translation.y:F2},{game.Translation.z:F2}"));
        }

        static Vector3 Body => Quaternion.Inverse(game.Rotation)*game.Local.Velocity;
        static float Heading { get { var nose=game.Rotation*Vector3.forward; return Mathf.Atan2(nose.x,nose.z)*Mathf.Rad2Deg; } }

        static void Reset(Quaternion pose,double east,double north,float altitude,Vector3 velocity)
        {
            Press();
            game.damage.Service();
            Put(game.Power,"energy",charge);
            foreach(string state in new[]{"Holding","Cruising","Leveling","Boosting","ThrustCut","InOrbit"}) Put(game,state,false);
            Put(game,"EngineOn",true);
            Put(game,"EngineSpool",1f);
            game.SetLimiter(1);
            game.StopTurn(pose);
            game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,altitude,velocity);
            clock=0;
        }

        static readonly Key[] Moves={Key.W,Key.S,Key.A,Key.D,Key.Space,Key.C};
        static (int axis,int sign) Way(Key key) => key switch
        {
            Key.W=>(2,1), Key.S=>(2,-1), Key.D=>(0,1), Key.A=>(0,-1), Key.Space=>(1,1), _=>(1,-1)
        };

        static IEnumerable<Key[]> Orders()
        {
            foreach(var first in Moves)
            {
                yield return new[]{first};
                foreach(var second in Moves) if(Way(first).axis!=Way(second).axis) yield return new[]{first,second};
            }
        }

        // Speed against a key. The lift keys follow gravity, and with one of
        // them held a banked ship also slides level.
        static float Against(Key key,bool level)
        {
            var (axis,sign)=Way(key);
            var way=axis==1 ? Vector3.up : game.Rotation*(axis==0 ? Vector3.right : Vector3.forward);
            if(level && axis!=1) way=Vector3.ProjectOnPlane(way,Vector3.up).normalized;
            return -sign*Vector3.Dot(way,game.Local.Velocity);
        }

        sealed class Tally
        {
            public int flown, wrong;
            public float slowest;
            public string worst="none";
        }

        // Press the keys one after another. A motion against one may only fade,
        // and one that began slower than 20 m/s must be over in 1.5 s.
        static void Hold(Tally tally,string where,Key[] order,bool boost)
        {
            var down=new List<Key>();
            if(boost) down.Add(Key.LeftShift);
            bool level=Array.Exists(order,key=>Way(key).axis==1);
            string fault=null;
            var since=new float[2]; var least=new float[2]; var first=new float[2];
            for(int stage=0;stage<order.Length;stage++)
            {
                down.Add(order[stage]);
                first[stage]=least[stage]=Against(order[stage],level);
                Press(down.ToArray());
                float span=stage+1<order.Length ? .4f : 2.4f;
                for(float t=0;t<span;t+=Dt)
                {
                    Step();
                    for(int i=0;i<=stage;i++)
                    {
                        float against=Against(order[i],level);
                        since[i]+=Dt;
                        least[i]=Mathf.Min(least[i],against);
                        if(against>.3f && first[i]<20) tally.slowest=Mathf.Max(tally.slowest,since[i]);
                        bool grows=against>Mathf.Max(0,least[i])+.5f && since[i]>.5f, stays=against>.3f && first[i]<20 && since[i]>1.5f;
                        if(grows || stays)
                            fault??=$"{where}, {string.Join(" then ",order)}{(boost?" with Shift":"")}, {against:F1} m/s against {order[i]} after {since[i]:F1} s";
                    }
                }
            }
            tally.flown++;
            if(fault==null) return;
            if(tally.wrong++==0) tally.worst=fault;
        }

        static void Report(Tally tally,string what) => Check(tally.wrong==0,
            $"{what}, {tally.flown} held combinations go their own way, slowest answer {tally.slowest:F2} s, {tally.wrong} wrong, first {tally.worst}");

        // Open water near the owner's landing in that report, and the gentlest
        // beach around it as a course and the distance to its three metre line.
        static double East=55680, North=49850;
        static float beachCourse, beachRange;

        static void Survey()
        {
            double Bed(double x,double y) => OceanWorld.ChartHeight(x,y);
            (double x,double y) Along(float course,double range) =>
                (East+range*Math.Sin(course*Mathf.Deg2Rad),North+range*Math.Cos(course*Mathf.Deg2Rad));
            bool Open()
            {
                for(int course=0;course<360;course+=15) for(int range=0;range<=300;range+=25)
                {
                    var (x,y)=Along(course,range);
                    if(Bed(x,y)>-12) return false;
                }
                return true;
            }
            double east=East,north=North;
            for(int ring=0;ring<60 && !Open();ring++) for(int side=0;side<8;side++)
            {
                East=east+ring*150*Math.Sin(side*Math.PI/4);
                North=north+ring*150*Math.Cos(side*Math.PI/4);
                if(Open()) break;
            }
            float widest=0;
            for(int course=0;course<360;course+=5)
            {
                float deep=0;
                for(int range=0;range<9000;range+=2)
                {
                    var (x,y)=Along(course,range);
                    double bed=Bed(x,y);
                    if(bed<-3) deep=range;
                    if(bed<1) continue;
                    if(range-deep>widest) (widest,beachCourse,beachRange)=(range-deep,course,deep);
                    break;
                }
            }
            Check(Open() && widest>0,$"open water at {East:F0}, {North:F0} with a beach {beachRange:F0} m away on {beachCourse:F0}°, {widest:F0} m wide");
        }

        static IEnumerator Run()
        {
            yield return null;
            Time.captureDeltaTime=.05f;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            keys=InputSystem.AddDevice<Keyboard>();
            mouse=InputSystem.AddDevice<Mouse>();
            Press();
            game.OpenTitle();
            yield return null;
            Press(Key.Enter);
            yield return null;
            Press();
            for(double limit=Time.realtimeSinceStartupAsDouble+60;(game.Boarding || game.AtTitle) && Time.realtimeSinceStartupAsDouble<limit;) yield return null;
            yield return new WaitForSeconds(.5f);
            Check(!game.AtTitle && !game.Paused,"a new session is open");
            typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(game,new object[]{Expedition.Station.Helm});
            flight=(Action<Hands,float>)typeof(Expedition).GetMethod("Flight",Hidden).CreateDelegate(typeof(Action<Hands,float>),game);
            charge=typeof(PowerSupply).GetField("energy",Hidden).GetValue(game.Power);
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_HELM_TRACE") is { Length:>0 } file)
            {
                trace=new StreamWriter(file);
                trace.WriteLine("scene,keys,t,side,up,ahead,wind_side,wind_ahead,heading,pitch,bank,roll,altitude,jet_side,jet_up,jet_ahead");
            }

            Survey();
            // The weather over this sea at its calmest and its worst.
            double calm=0,gale=0;
            float low=float.MaxValue,high=0;
            for(double t=0;t<90000;t+=300)
            {
                float wind=game.weather.Airflow.FrontOn(OceanWorld.World,East/OceanWorld.Radius,North/OceanWorld.Radius,
                    (float)(t-game.weather.Airflow.Seconds)).SurfaceWind.magnitude;
                if(wind<low) { low=wind; calm=t; }
                if(wind>high) { high=wind; gale=t; }
            }
            Debug.Log($"HELM wind {low:F1} to {high:F1} m/s over the test sea");
            var skies=new[]{("calm",calm),("gale",gale)};
            var turns=new[]{0f,90f,180f,270f};

            // Tap A, then add W. Build 0039 went forward and to the right.
            foreach(var (sky,at) in skies) foreach(float turn in turns)
            {
                scene=$"A then W {sky} {turn:0}";
                Reset(Quaternion.Euler(0,turn,0),East,North,.4f,Vector3.down*.4f);
                Sky(at);
                Fly(6);
                clock=0;
                Fly(2,Key.Space);
                for(int i=0;i<4;i++) { Fly(.25f,Key.A); Fly(.2f); }
                Fly(.4f,Key.A);
                float slip=Body.x, right=float.MinValue;
                Press(Key.A,Key.W);
                for(float t=0;t<3;t+=Dt)
                {
                    Step();
                    right=Mathf.Max(right,Body.x);
                    if(Mathf.Repeat(clock,.05f)<Dt) Trace("A+W");
                }
                Check(right<Mathf.Max(.3f,slip+.3f) && Body.x<-3 && Body.z>10,
                    $"off a {sky} sea at {turn:0}°, W added to A keeps going left, {slip:F1} to {Body.x:F1} m/s, {Body.z:F1} m/s ahead");
                Fly(1.5f,Key.W);
                Fly(1.5f);
            }
            scene=null;
            yield return null;

            var tally=new Tally();
            foreach(var (sky,at) in skies) foreach(float turn in turns) foreach(float height in new[]{40f,600f})
            foreach(var (pitch,bank) in new[]{(0f,0f),(0f,25f),(10f,-25f)}) foreach(var order in Orders()) foreach(bool boost in new[]{false,true})
            {
                if(boost && bank!=0) continue;
                Reset(Quaternion.Euler(pitch,turn,bank),East,North,height,Vector3.zero);
                Sky(at);
                Hold(tally,$"hover {sky} heading {turn:0} height {height:0} bank {bank:0}",order,boost);
            }
            Report(tally,"from a hover");
            yield return null;

            tally=new();
            foreach(var (sky,at) in skies) foreach(float turn in turns) foreach(float speed in new[]{0f,25f,80f,300f})
            foreach(float side in new[]{-15f,15f}) foreach(var order in Orders())
            {
                var pose=Quaternion.Euler(0,turn,0);
                Reset(pose,East,North,900,pose*new Vector3(side,side*.5f,speed));
                Sky(at);
                Hold(tally,$"{speed:0} m/s ahead {side:0} aside {sky} heading {turn:0}",order,false);
            }
            Report(tally,"at speed with a slip left over");
            yield return null;

            tally=new();
            foreach(var (sky,at) in skies) foreach(float turn in turns) foreach(float up in new[]{.7f,1.6f})
            foreach(var order in Orders())
            {
                // Down is down again, back into the water.
                if(Array.IndexOf(order,Key.C)>=0) continue;
                Reset(Quaternion.Euler(0,turn,0),East,North,.3f,Vector3.down*.3f);
                Sky(at);
                Fly(4+up);
                Fly(up,Key.Space);
                Hold(tally,$"{up:0.0} s off a {sky} sea heading {turn:0}",order,false);
            }
            Report(tally,"straight after leaving the water");
            yield return null;

            tally=new();
            var pad=LandingSite.Current;
            foreach(var order in Orders())
            {
                if(Array.IndexOf(order,Key.C)>=0) continue;
                Reset(pad.Pose,pad.East,pad.North,pad.Deck,Vector3.zero);
                game.Local.Park(pad);
                Sky(gale);
                for(int i=0;i<120;i++) Step();
                Fly(3,Key.Space);
                Hold(tally,"off the pad",order,false);
            }
            Report(tally,"straight after leaving the ground");

            tally=new();
            foreach(string before in new[]{"cruise","hold"}) foreach(float turn in turns) foreach(var order in Orders())
            {
                var pose=Quaternion.Euler(0,turn,0);
                Reset(pose,East,North,900,pose*Vector3.forward*(before=="cruise"?15:0));
                Sky(gale);
                game.HelmAction(before=="cruise"?"Cruise":"Hover");
                Fly(1);
                Hold(tally,$"{before} heading {turn:0}",order,false);
            }
            Report(tally,"out of cruise and a held position");
            yield return null;

            Raised(calm);
            yield return null;
            yield return Steering(calm);
            Bounce(gale);
            yield return Water(calm,gale);

            trace?.Dispose();
            Press();
            SessionState.SetBool(Running,false);
            if(!failed) Debug.Log("PASS completed");
            EditorApplication.Exit(failed?1:0);
        }

        // Fast flight with the nose off the course. Build 0040 dived at up to 205 m/s
        // while W and Space were held under a raised nose, and S threw a fast ship down.
        static void Raised(double at)
        {
            int flown=0,wrong=0,stops=0,thrown=0;
            string first="none",drop="none";
            foreach(float pitch in new[]{-40f,-20f,-10f,10f,20f,40f}) foreach(float bank in new[]{0f,25f}) foreach(float speed in new[]{0f,40f,200f,500f})
            foreach(var held in new[]{new[]{Key.W},new[]{Key.W,Key.A},new[]{Key.W,Key.D},new[]{Key.W,Key.Space},new[]{Key.W,Key.A,Key.Space},
                new[]{Key.W,Key.D,Key.Space},new[]{Key.W,Key.C},new[]{Key.W,Key.LeftShift},new[]{Key.W,Key.LeftShift,Key.Space}})
            {
                bool up=Array.IndexOf(held,Key.Space)>=0, down=Array.IndexOf(held,Key.C)>=0;
                // A banked side key climbs or sinks by itself.
                if(bank!=0 && !up && !down && Array.IndexOf(held,Key.A)+Array.IndexOf(held,Key.D)>-2) continue;
                float way=up ? 1 : down ? -1 : -Mathf.Sign(pitch);
                Reset(Quaternion.Euler(pitch,30,bank),East,North,1500,Quaternion.Euler(0,30,0)*Vector3.forward*speed);
                Sky(at);
                Press(held);
                flown++;
                for(float t=0;t<10 && game.Altitude>300;t+=Dt)
                {
                    Step();
                    if(t<2 || game.Local.Velocity.y*way>(up?3:-1)) continue;
                    if(wrong++==0) first=$"{string.Join("+",held)} at {speed:0} m/s with the nose {-pitch:0}° up and bank {bank:0}°, {game.Local.Velocity.y:F0} m/s up after {t:F1} s";
                    break;
                }
            }
            Check(wrong==0,$"with the nose off the course the ship climbs and sinks as asked in {flown} fast flights, {wrong} wrong, first {first}");
            foreach(float pitch in new[]{-6f,-4f,4f,6f}) foreach(float turn in new[]{0f,6f}) foreach(float speed in new[]{100f,200f,500f})
            {
                Reset(Quaternion.Euler(pitch,30+turn,0),East,North,900,Quaternion.Euler(0,30,0)*Vector3.forward*speed);
                Sky(at);
                Press(Key.S);
                stops++;
                float fastest=0;
                for(float t=0;t<5 && (Quaternion.Euler(0,-30,0)*game.Local.Velocity).z>1;t+=Dt)
                {
                    Step();
                    var v=Quaternion.Euler(0,-30,0)*game.Local.Velocity;
                    fastest=Mathf.Max(fastest,new Vector2(v.x,v.y).magnitude);
                }
                // Once stopped it backs along its nose, which leaves the line by itself.
                if(fastest>30 && thrown++==0) drop=$"{fastest:F0} m/s off the line from {speed:0} m/s, nose {-pitch:0}° up and {turn:0}° aside";
            }
            Check(thrown==0,$"S stops a fast ship on its line in {stops} brakings, {thrown} thrown off it, first {drop}");
        }

        // The nose and the roll as the pilot sees them, in degrees since `from`.
        static (float right,float up,float left) Seen(Quaternion from)
        {
            var turn=Quaternion.Inverse(from)*game.Rotation;
            var nose=turn*Vector3.forward;
            var top=turn*Vector3.up;
            return (Mathf.Asin(nose.x)*Mathf.Rad2Deg,Mathf.Asin(nose.y)*Mathf.Rad2Deg,-Mathf.Asin(top.x)*Mathf.Rad2Deg);
        }

        static string Steer()
        {
            string wrong="";
            var pose=game.Rotation;
            foreach(var (key,axis,sign) in new[]{(Key.RightArrow,0,1),(Key.LeftArrow,0,-1),(Key.UpArrow,1,1),(Key.DownArrow,1,-1),(Key.Q,2,1),(Key.E,2,-1)})
            {
                game.StopTurn(pose);
                Fly(.4f,key);
                var seen=Seen(pose);
                float along=sign*(axis==0?seen.right:axis==1?seen.up:seen.left);
                float across=axis==0?seen.up:axis==1?seen.right:0;
                if(along<.4f || Mathf.Abs(across)>.6f*along) wrong+=$" {key} {along:F1}° its way and {across:F1}° across.";
            }
            game.StopTurn(pose);
            Press();
            return wrong;
        }

        static IEnumerator Steering(double at)
        {
            string wrong="";
            int poses=0;
            foreach(float pitch in new[]{0f,-40f,55f}) for(float bank=-180;bank<180;bank+=30)
            {
                Reset(Quaternion.Euler(pitch,30,bank),East,North,900,Vector3.zero);
                Sky(at);
                string found=Steer();
                poses++;
                if(found!="") wrong+=$" [pitch {pitch:0} bank {bank:0}]{found}";
            }
            Check(wrong=="",$"arrows and Q E turn the picture their own way in {poses} attitudes.{wrong}");
            foreach(float bank in new[]{0f,90f,180f})
            {
                foreach(var push in new[]{Vector2.right,Vector2.up})
                {
                    var pose=Quaternion.Euler(0,30,bank);
                    Reset(pose,East,North,900,Vector3.zero);
                    for(int i=0;i<10;i++)
                    {
                        InputSystem.QueueStateEvent(mouse,new MouseState{delta=push*(1.5f/game.Settings.look)});
                        InputSystem.Update();
                        yield return null;
                    }
                    InputSystem.QueueStateEvent(mouse,new MouseState());
                    InputSystem.Update();
                    var seen=Seen(pose);
                    float along=push.x>0?seen.right:seen.up, across=push.x>0?seen.up:seen.right;
                    Check(along>1 && Mathf.Abs(across)<.6f*along,
                        $"rolled {bank:0}°, a mouse moved {(push.x>0?"right":"up")} turns the nose {along:F1}° that way and {across:F1}° across");
                }
            }
            Reset(Quaternion.Euler(0,30,170),East,North,900,Vector3.zero);
            Step();
            bool told=game.UpsideDown;
            game.HelmAction("Level");
            Fly(8);
            Check(told && !game.UpsideDown && Mathf.Abs(game.Bank)<2,$"an inverted ship is called upside down until R levels it, bank {game.Bank:F1}°");
        }

        // A hard knock in the air leaves the ship anywhere. Once it stops
        // tumbling, every key and the stick have to mean what they always do.
        static void Bounce(double at)
        {
            var tally=new Tally();
            string wrong="";
            int hits=0;
            float steepest=0;
            foreach(var (point,normal,speed) in new[]{(new Vector3(3,1,9),new Vector3(-.5f,.2f,-.84f),14f),(new Vector3(-4,-1,-6),new Vector3(.3f,.95f,0),16f),
                (new Vector3(2,3,0),new Vector3(-.8f,-.6f,0),18f),(new Vector3(0,-1,11),new Vector3(0,1,-.2f),20f)})
            {
                Reset(Quaternion.Euler(0,30,0),East,North,900,Quaternion.Euler(0,30,0)*Vector3.forward*40);
                Sky(at);
                game.Local.ShipImpact(game.Rotation,point,normal.normalized,speed);
                bool tumbled=game.Local.Tumbling;
                for(int i=0;i<900 && game.Local.Tumbling;i++) Step();
                Check(tumbled && !game.Local.Tumbling,$"the ship stops tumbling by itself at pitch {game.Attitude.y:F0}° bank {game.Bank:F0}°");
                Put(game,"ThrustCut",false);
                hits++;
                var pose=game.Rotation;
                steepest=Mathf.Max(steepest,Vector3.Angle(pose*Vector3.up,Vector3.up));
                wrong+=Steer();
                foreach(var order in Orders())
                {
                    Reset(pose,East,North,900,Vector3.zero);
                    Sky(at);
                    Hold(tally,$"after knock {hits}",order,false);
                }
            }
            Check(wrong=="",$"after {hits} knocks that left the ship up to {steepest:F0}° over, the stick still turns the picture its own way.{wrong}");
            Report(tally,"after a tumble");
        }

        static IEnumerator Water(double calm,double gale)
        {
            void Settle(double at,float turn)
            {
                Reset(Quaternion.Euler(0,turn,0),East,North,.3f,Vector3.down*.3f);
                Sky(at);
                Fly(6);
            }
            Vector3 Through() => Quaternion.Inverse(Quaternion.Euler(0,game.Attitude.x,0))*(game.Local.Velocity-game.Local.DriftVelocity);

            scene="harbour";
            Settle(calm,0);
            Check(game.Afloat && game.EngineOn && game.Translation==Vector3.zero,"the ship floats with its engine running and no jet firing");
            float level=game.Local.Position.y;
            clock=0;
            Fly(1,Key.W);
            float early=Through().z;
            float rolled=0, highest=float.MinValue;
            Press(Key.W);
            for(int i=0;i<720;i++)
            {
                Step();
                if(i%3==0) Trace("W");
                rolled=Mathf.Max(rolled,Quaternion.Angle(game.Local.SeaRotation,Quaternion.identity));
                highest=Mathf.Max(highest,game.Local.Position.y-game.Local.WaveHeight);
            }
            float ahead=Through().z, load=game.Output;
            Check(game.Afloat && early is >1 and <4.5f && ahead is >5 and <7.5f && highest<.8f && game.Translation.z>.95f && load>.3f,
                $"W drives a floating ship to {early:F1} m/s in a second and {ahead:F1} m/s in the end, engine load {load:F2}, never higher than {highest:F2} m over its waterline");
            Check(rolled>.3f,$"waves still rock it under way, {rolled:F1}°");
            Fly(12,Key.W,Key.LeftShift);
            float fast=Through().z;
            Check(game.Afloat && fast>ahead+1.5f && fast<11,$"Shift pushes harder, {fast:F1} m/s");
            Fly(4);
            float coast=Through().z;
            Fly(16);
            Check(coast is >1 and <7 && Mathf.Abs(Through().z)<.6f && game.Translation==Vector3.zero,
                $"letting go glides, {coast:F1} m/s after 4 s and {Through().z:F1} after 20");
            Fly(12,Key.S);
            float astern=Through().z;
            Fly(6);
            Fly(6,Key.A);
            float port=Through().x;
            Fly(3);
            Fly(6,Key.D);
            float starboard=Through().x;
            Check(astern is <-2 and >-5 && port is <-1.2f and >-3.5f && starboard is >1.2f and <3.5f,
                $"S backs at {-astern:F1} m/s, A and D move it sideways at {-port:F1} and {starboard:F1}");
            scene=null;
            Fly(3);

            var tally=new Tally();
            foreach(var (sky,at) in new[]{("calm",calm),("gale",gale)}) foreach(float turn in new[]{0f,90f,180f,270f}) foreach(var order in Orders())
            {
                if(Array.Exists(order,key=>Way(key).axis==1)) continue;
                Settle(at,turn);
                Hold(tally,$"afloat {sky} heading {turn:0}",order,false);
            }
            Report(tally,"afloat");
            yield return null;

            Settle(calm,0);
            float heading=game.Attitude.x;
            Fly(5,Key.RightArrow);
            float swung=Mathf.DeltaAngle(heading,game.Attitude.x);
            Fly(3);
            Fly(8,Key.LeftArrow,Key.W);
            var line=Through();
            Check(swung is >15 and <70 && Mathf.Abs(line.x)<.35f*line.z && Mathf.Abs(game.Attitude.y)<4 && Mathf.Abs(game.Bank)<4,
                $"arrows turn a floating ship {swung:F0}° in 5 s, and under way the hull follows its bow, {line.z:F1} m/s ahead and {line.x:F1} aside");

            foreach(float turn in new[]{0f,90f,180f,270f})
            {
                scene=$"hold gale {turn:0}";
                Settle(gale,turn);
                clock=0;
                var start=game.Local.Position;
                Fly(20);
                float loose=Flat(game.Local.Position-start);
                Fly(.3f,Key.X);
                Fly(6);
                start=game.Local.Position;
                Fly(30);
                float held=Flat(game.Local.Position-start);
                Check(game.Afloat && game.Holding && loose>4 && held<2.5f,
                    $"X holds a floating ship in the gale at {turn:0}°, {held:F1} m in 30 s against {loose:F1} m of drift in 20 s");
            }

            scene=null;
            // Others aboard and nearby see the captain's frame, jets included.
            Settle(calm,0);
            Fly(3,Key.W);
            var frame=game.CaptureShip();
            Check(frame.Afloat && !frame.Landed && frame.Translation.z>.9f && frame.Velocity.magnitude>2 && frame.Output>.2f,
                $"the crew's copy of the ship is under way at {frame.Velocity.magnitude:F1} m/s with its drive at {frame.Translation.z:F1}");
            typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(game,new object[]{Expedition.Station.Walking});
            Fly(1);
            Check(game.Afloat && game.Translation==Vector3.zero,"nobody at the helm, no push");
            typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(game,new object[]{Expedition.Station.Helm});
            Settle(calm,0);
            Fly(4,Key.W);
            Fly(2.5f,Key.W,Key.Space);
            Check(game.Hovering && !game.Waterborne && game.Local.Clearance>1 && Body.z>5,
                $"Space takes off from under way, {game.Local.Clearance:F1} m up at {Body.z:F1} m/s");
            game.HelmAction("Cruise");
            bool aloft=game.Cruising;
            Settle(calm,0);
            game.HelmAction("Cruise");
            Check(aloft && !game.Cruising,"cruise stays an airborne control");

            // Sail at the beach.
            scene="beach";
            float reach=beachRange-45;
            Reset(Quaternion.Euler(0,beachCourse,0),East+reach*Math.Sin(beachCourse*Mathf.Deg2Rad),
                North+reach*Math.Cos(beachCourse*Mathf.Deg2Rad),.3f,Vector3.down*.3f);
            Sky(calm);
            for(int i=0;i<20;i++) yield return null;
            Fly(3);
            clock=0;
            float seconds=0;
            for(;seconds<60 && !game.Local.Aground;seconds+=.1f) Fly(.1f,Key.W);
            var stop=game.Local.Position;
            Fly(.5f,Key.W);
            bool idle=game.Translation==Vector3.zero;
            Fly(3,Key.W);
            float shifted=Flat(game.Local.Position-stop);
            Check(seconds<60 && idle && game.Afloat && !game.Local.Tumbling && game.damage.Integrity>95 && shifted<3,
                $"the ship runs aground after {seconds:F0} s and stops pushing, moved {shifted:F1} m by wind and surf, hull {game.damage.Integrity:F0}%");
            Fly(6,Key.S);
            float clear=Flat(game.Local.Position-stop);
            Check(!game.Local.Aground && clear>4,$"S backs it off the sand, {clear:F1} m");
        }

        static float Flat(Vector3 move) => new Vector2(move.x,move.z).magnitude;
    }
}
#endif
