using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace Heliopause
{
    [InitializeOnLoad]
    public static class RunChecks
    {
        const string Running = "Heliopause.FlightTests";
        static Keyboard keyboard;

        static RunChecks()
        {
            Application.logMessageReceived += (message, stack, type) =>
            {
                if (type is not (LogType.Error or LogType.Exception or LogType.Assert) ||
                    !SessionState.GetBool(Running, false)) return;

                // Unity 6000.7 can race its own search index during play-mode entry.
                if (message.Contains("ArgumentOutOfRangeException") &&
                    stack.Contains("UnityEditor.Search.SearchDatabase") &&
                    stack.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup") &&
                    !stack.Contains("Heliopause.")) return;
                Check(false, message + "\n" + stack);
            };
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
                var game = Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(Test(game));
            };
        }

        public static void Start()
        {
            SessionState.SetBool(Running, true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            FlightChecks.Validate();
            Debug.Log("PASS vessel");
            EditorApplication.EnterPlaymode();
        }

        static void Check(bool ok, string info)
        {
            Debug.Log((ok ? "PASS " : "FAIL ") + info);
            if (ok) return;
            SessionState.SetBool(Running, false);
            EditorApplication.Exit(1);
        }

        static void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            InputSystem.Update();
        }

        static IEnumerator Tap(Key key)
        {
            Press(key);
            yield return null;
            Press();
            yield return null;
        }

        static void Station(Expedition e, Expedition.Station seat) =>
            typeof(Expedition).GetMethod("SetStation", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(e, new object[] { seat });

        static IEnumerator Test(Expedition e)
        {
            yield return new WaitForSeconds(.25f);
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            keyboard = InputSystem.AddDevice<Keyboard>();

            IEnumerator Cruise(string destination,Func<bool> arrived,float timeout)
            {
                float start=Time.time;
                float realStart=Time.realtimeSinceStartup;
                float oldLimit=Time.maximumDeltaTime;
                Time.maximumDeltaTime=.25f;
                Time.timeScale=14;
                while(!arrived() && !e.Lost && Time.time-start<timeout && Time.realtimeSinceStartup-realStart<timeout)
                    yield return null;
                Time.timeScale=1;
                Time.maximumDeltaTime=oldLimit;
                Check(arrived() && !e.Lost,$"{destination} in {Time.time-start:F1}s, altitude {e.Altitude:F1}m, speed {e.PilotSpeed:F1}m/s, guidance {e.Local.Guidance}, throttle {e.Throttle:F2}, integrity {e.damage.Integrity:F0}, {e.Message}");
                yield return null;
            }

            var cabin=e.systems;
            float baseline=cabin.LoadKW;
            cabin.Toggle("Reading");
            Check(!e.weather.readingLight.enabled && Mathf.Abs(baseline-cabin.LoadKW-.002f)<.00001f,"reading lamp cuts its 2 W draw");
            cabin.Toggle("Reading");
            var eye=new Vector3(-.16f,1.59f,-.96f);
            var direction=(new Vector3(-1.205f,1.16f,-1.17f)-eye).normalized;
            Check(cabin.Target(eye,direction)=="Tap" && cabin.Target(eye-direction*3,direction)==null,"tap requires local reach");
            cabin.Toggle("Tap");
            cabin.Toggle("Aft hob");
            Check(cabin.stream.activeInHierarchy && cabin.hotplates[0].enabled && cabin.LoadKW>baseline+1,"galley water and hob under load");
            cabin.Toggle("Aft hob");
            cabin.Toggle("Tap");
            yield return Tap(Key.V);
            Check(e.Exterior && !e.pilot.gameObject.activeSelf,"cabin observation has no duplicate pilot");
            yield return Tap(Key.V);
            bool Door(float z)=>e.joinery.PointAt(e.eyes.transform.position,(new Vector3(-.689f,1.12f,z)-e.eyes.transform.position).normalized,true)!=null;
            Check(Door(-3.84f),"wet room opens");
            yield return new WaitForSeconds(.85f);
            Check(Door(-2.98f),"wet room closes");
            yield return new WaitForSeconds(.85f);
            Press(Key.E);
            yield return null;
            Press();
            yield return new WaitForSeconds(1.4f);
            Check(e.DoorOpen && !e.seal.enabled,$"hatch released {e.DoorOpen} {e.Target} {e.Prompt} {e.hatch.position}");
            Press(Key.E);
            yield return null;
            Press();
            yield return new WaitForSeconds(1.4f);
            Check(!e.DoorOpen && e.seal.enabled,"hatch sealed");
            Station(e, Expedition.Station.Helm);
            yield return null;
            FlightChecks.ValidateHelm(e);
            Debug.Log("PASS controls");
            var lens=e.eyes;
            foreach(float aspect in new[]{4f/3,16f/10,16f/9,21f/9})
            {
                lens.aspect=aspect;
                Station(e, Expedition.Station.Helm);
                bool Visible(string face,float x,float y)
                {
                    var p=lens.WorldToViewportPoint(e.avionics.transform.Find(face).TransformPoint(x,y,0));
                    return p.z>0 && p.x>0 && p.x<1 && p.y>0 && p.y<1;
                }
                Check(Visible("MFD 0",-.235f,.125f) && Visible("MFD 2",.235f,.125f)
                    && Visible("Controls 0",-.192f,-.022f) && Visible("Controls 2",.192f,-.022f),
                    $"outboard readouts and switches in view at aspect {aspect:F2}");
            }
            lens.ResetAspect();
            Station(e, Expedition.Station.Helm);
            var mouse=InputSystem.AddDevice<Mouse>();
            Press(Key.LeftAlt);
            yield return null;
            Check(e.pointer.Free,"Option engages the free pointer");
            var aim=e.eyes.transform.rotation;
            var screen=e.avionics.transform.Find("MFD 2");
            var screenPoint=(Vector2)e.eyes.WorldToScreenPoint(screen.TransformPoint(-.115f,.010f,0));
            var priorCabin=e.systems.IsOn("Cabin");
            InputSystem.QueueStateEvent(mouse,new MouseState {delta=screenPoint-e.eyes.pixelRect.center}.WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return null;
            Check(e.systems.IsOn("Cabin")!=priorCabin && Quaternion.Angle(aim,e.eyes.transform.rotation)<.01f,"free pointer operates habitat without rotating the camera");
            e.systems.Toggle("Cabin");
            InputSystem.QueueStateEvent(mouse,new MouseState());
            Press();
            yield return null;
            Check(!e.pointer.Free,"Option release restores look");
            InputSystem.RemoveDevice(mouse);
            var seat=e.eyes.transform.position;
            yield return Tap(Key.V);
            Check(e.Exterior && e.pilot.gameObject.activeSelf && Vector3.Distance(e.eyes.transform.position,seat)>5,"V switches to exterior view");
            yield return Tap(Key.V);
            Check(!e.Exterior && !e.pilot.gameObject.activeSelf && Vector3.Distance(e.eyes.transform.position,seat)<.05f,"V restores pilot view");
            var horizon=Shader.Find("Heliopause/Horizon");
            Check(horizon && !ShaderUtil.ShaderHasError(horizon),"horizon shader");
            Check(e.GearDown && !e.EngineOn,"cold vessel on its legs");
            yield return Tap(Key.L);
            Check(e.GearDown,"loaded gear cannot retract");
            yield return Tap(Key.H);
            yield return Tap(Key.R);
            Check(!e.Hovering && !e.InOrbit,"cold engines block departure");
            yield return Tap(Key.I);
            Check(e.EngineOn,"ignition");
            float parked=e.PowerPercent;
            e.SetThrottle(.37f);
            yield return new WaitForSeconds(1.2f);
            Check(!e.Hovering && e.PowerPercent<parked && e.PowerDraw>780 && e.PowerDraw<800,
                $"parked at 37% throttle draws {e.PowerDraw:F1} kW");
            double remaining=e.Power.HoursLeft;
            yield return Tap(Key.I);
            Check(!e.EngineOn && e.PowerDraw<1 && e.Power.HoursLeft>remaining*500,"cutoff extends endurance on cabin loads");
            yield return Tap(Key.I);
            e.SetThrottle(.83f);
            Check(Mathf.Abs(e.Throttle-.83f)<.01f,"continuous throttle");
            yield return Tap(Key.H);
            yield return new WaitForSeconds(1.2f);
            Check(e.Hovering && e.Altitude>1,"lift and hold");
            Press(Key.LeftShift);
            yield return new WaitForSeconds(.25f);
            Press();
            Check(e.Throttle>.83f,"Shift raises throttle");
            float throttle=e.Throttle;
            Press(Key.LeftCtrl);
            yield return new WaitForSeconds(.25f);
            Press();
            Check(e.Throttle<throttle,"Ctrl reduces throttle");
            e.SetThrottle(.83f);
            float low=e.Altitude;
            Press(Key.Space);
            yield return new WaitForSeconds(.85f);
            Press();
            yield return new WaitForSeconds(.6f);
            Check(e.Altitude>low+2 && e.Local.Guidance==0,"manual climb");
            float high=e.Altitude;
            Press(Key.C);
            yield return new WaitForSeconds(.27f);
            Press();
            Check(e.Local.Velocity.y<0 && e.Altitude<high,"manual descent");
            yield return new WaitForSeconds(.4f);
            var gear=e.damage.skin.GetComponent<LandingGear>();
            Check(gear!=null,"landing gear connected to pressure hull");
            var foot=gear.Parts(0)[4].GetComponent<Renderer>();
            float footY=foot.bounds.center.y;
            yield return Tap(Key.L);
            yield return new WaitForSeconds(1.55f);
            Check(!e.GearDown && foot.bounds.center.y>footY+.5f,"gear retracted");
            yield return Tap(Key.L);
            yield return new WaitForSeconds(1.55f);
            Check(e.GearDown && Mathf.Abs(foot.bounds.center.y-footY)<.1f,"gear deployed");
            Press(Key.D,Key.W);
            yield return new WaitForSeconds(.22f);
            Check(e.Translation.x>0 && e.Translation.z>0,"forward and lateral thrust");
            Press(Key.A,Key.S);
            yield return new WaitForSeconds(.22f);
            Check(e.Translation.x<0 && e.Translation.z<0,"reverse and lateral thrust");
            Press();
            yield return new WaitForSeconds(.4f);

            float pack=e.PowerPercent;
            yield return Tap(Key.R);
            Check(e.Local.Guidance==1 && e.Hovering,"ascent guidance engaged");
            yield return Tap(Key.H);
            Check(e.Hovering && e.Local.Guidance==0,"H returns guidance to manual control");
            yield return Tap(Key.R);
            Check(e.Local.Guidance==1,"guidance resumes");
            yield return Cruise("orbital insertion",()=>e.InOrbit,350);
            Check(Mathf.Abs(e.Altitude-ProximityFlight.OrbitHeight)<10,"orbital altitude");
            Check(e.PowerPercent<pack && e.PowerDraw>0,"thrust consumes stored power");
            float yaw=e.Attitude.x;
            Press(Key.RightArrow);
            yield return new WaitForSeconds(.45f);
            Press();
            Check(Mathf.DeltaAngle(yaw,e.Attitude.x)>0,"right arrow yaws right");
            float level=e.Bank;
            Press(Key.E);
            yield return new WaitForSeconds(.18f);
            Press();
            Check(e.Seat==Expedition.Station.Helm && Mathf.Abs(Mathf.DeltaAngle(level,e.Bank))>.05f,"E maneuvers without leaving helm");
            Press(Key.Q);
            yield return new WaitForSeconds(.18f);
            Press();
            yield return new WaitForSeconds(.45f);

            var damage=e.damage;
            var skin=damage.skin.transform.Find("Hull").GetComponent<MeshFilter>();
            var original=skin.sharedMesh;
            float pressure=damage.Pressure;
            damage.Contact(Vector3.zero,Vector3.up,float.NaN,1);
            damage.Contact(Vector3.zero,Vector3.up,1.9f,2);
            Check(damage.DishIntact && damage.LegsIntact==4 && damage.CanSeal && skin.sharedMesh==original,"invalid and low speed contacts ignored");
            damage.Contact(new Vector3(0,.74f,6.8f),Vector3.back,11,0);
            Check(!damage.CanSeal && damage.Integrity<100 && skin.sharedMesh!=original,"windscreen impact dents hull and fails seal");
            yield return new WaitForSeconds(.8f);
            Check(pressure>80 && damage.Pressure<pressure,$"breach vents cabin from {pressure:F2} to {damage.Pressure:F2} kPa");
            damage.Service();
            Check(damage.Integrity==100 && damage.CanSeal && skin.sharedMesh==original,"repair pressure hull");
            damage.Contact(new Vector3(1.8f,1,-3.32f),Vector3.left,11,0);
            Check(!damage.CanSeal && damage.Fault.ToLowerInvariant().Contains("gasket"),"hatch gasket failure");
            damage.Service();

            yield return Tap(Key.R);
            Check(!e.InOrbit && !e.WaterSite && e.Local.Guidance==-1,"R begins descent to basalt");
            yield return Cruise("return to basalt",()=>!e.InOrbit && !e.Hovering && !e.Afloat && e.Altitude<1,300);
            Check(e.GearDown && damage.CanSeal && damage.LegsIntact==4,"guided landing on intact gear");
            var dish=damage.skin.transform.Find("Dish");
            damage.Contact(new Vector3(0,3.54f,-2.73f),Vector3.down,11,1);
            Check(!damage.DishIntact && damage.LegsIntact==4 && dish && !dish.gameObject.activeSelf,"dish detached independently");
            damage.Service();
            Check(damage.DishIntact && dish.gameObject.activeSelf,"dish restored");
            for(int i=0;i<4;i++)
            {
                damage.Contact(LandingGear.Feet[i],Vector3.up,11,i+2);
                var pieces=gear.Parts(i);
                Check(!damage.LegIntact(i) && damage.LegsIntact==3 && damage.DishIntact
                    && Array.TrueForAll(pieces,t=>!t.gameObject.activeSelf),$"leg {i} detached independently");
                damage.Service();
                yield return null;
                Check(damage.LegsIntact==4 && damage.LegIntact(i)
                    && Array.TrueForAll(pieces,t=>t.gameObject.activeSelf),$"leg {i} restored");
            }

            if(!e.EngineOn) yield return Tap(Key.I);
            e.SetThrottle(.83f);
            yield return Tap(Key.R);
            yield return Cruise("second ascent",()=>e.InOrbit,350);
            yield return Tap(Key.O);
            Check(!e.InOrbit && e.WaterSite && e.Local.Guidance==-1,"O begins descent to sea");
            yield return Cruise("splashdown",()=>e.Afloat && !e.Hovering,300);
            Check(e.weather.sea.gameObject.activeInHierarchy && !e.InOrbit,"afloat on open water");
            yield return Tap(Key.F);
            Check(e.Seat==Expedition.Station.Walking,"F leaves helm");
            Press(Key.W);
            yield return new WaitForSeconds(1.55f);
            Press();
            yield return null;
            Check(e.transform.position.z<-.9f,"walk on water "+e.transform.position);
            Station(e, Expedition.Station.Window);
            yield return Tap(Key.E);
            Check(e.Seat==Expedition.Station.Walking,"E leaves window seat");
            Station(e, Expedition.Station.Window);
            yield return Tap(Key.S);
            Check(e.Seat==Expedition.Station.Walking,"movement releases seat on water");

            // Leave the last fraction of a second to the real flight loop so
            // the same frame that empties the pack must cut the systems out.
            Station(e, Expedition.Station.Helm);
            e.SetThrottle(.36f);
            yield return new WaitForSeconds(.6f);
            Check(e.EngineOn && e.Power.Live && e.systems.IsOn("Ventilation"),"powered before depletion");
            e.Power.Tick(e.Power.HoursLeft*3600-.001,e.PowerDraw,false,0,0);
            yield return new WaitForSeconds(.25f);
            Check(!e.Power.Live && !e.EngineOn && e.Throttle==0 && e.PowerDraw==0 && !e.systems.IsOn("Ventilation")
                && !e.weather.readingLight.enabled && e.Air<100,"depletion cuts engines, lights and ventilation");
            yield return Tap(Key.I);
            Check(!e.EngineOn && !e.Power.Live,"empty pack blocks restart");

            // Reset the actual scene so prior attitude, wind and repairs cannot bias impact.
            SceneManager.sceneLoaded += OnReload;
            SceneManager.LoadScene(e.gameObject.scene.buildIndex);
        }

        static void OnReload(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnReload;
            var game = Object.FindAnyObjectByType<Expedition>();
            game.StartCoroutine(Collision(game));
        }

        static IEnumerator Collision(Expedition e)
        {
            Time.captureDeltaTime = 1f / 60;
            yield return new WaitForSeconds(.25f);
            Station(e, Expedition.Station.Helm);
            yield return Tap(Key.I);
            e.SetThrottle(.36f);
            yield return Tap(Key.H);
            yield return new WaitForSeconds(1.6f);
            Physics.SyncTransforms();

            // Confirm that the bow is pointed at the real central pinnacle.
            var rock = GameObject.Find("Lava benches").GetComponent<MeshCollider>();
            var bow = new Ray(new Vector3(0, .65f, 6.24f), Vector3.forward);
            bool inPath = rock.Raycast(bow, out var hit, 20);
            float z = e.weather.landscape.InverseTransformPoint(hit.point).z;
            Check(inPath && z > 18 && z < 24, $"basalt obstacle ahead at z={z:F1}");

            var skin = e.damage.skin.transform.Find("Hull").GetComponent<MeshFilter>();
            var original = skin.sharedMesh;
            Check(e.damage.Integrity == 100 && e.Hovering, "undamaged hull before impact");
            e.SetThrottle(1);
            Press(Key.W);
            float peak = 0, deadline = Time.time + 4;
            while (e.damage.Integrity == 100 && Time.time < deadline)
            {
                peak = Mathf.Max(peak, e.Local.Velocity.z);
                yield return null;
            }
            Press();
            Check(peak > 10 && e.damage.Integrity < 100 && e.Local.Impact > 0,
                $"basalt collision at {peak:F1} m/s, {e.damage.Integrity:F1} hull remaining");
            Check(skin.sharedMesh != original && skin.sharedMesh.vertexCount > original.vertexCount &&
                skin.GetComponent<Renderer>().enabled, "impact visibly deformed the hull mesh");
            InputSystem.RemoveDevice(keyboard);
            SessionState.SetBool(Running, false);
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }
    }
}
