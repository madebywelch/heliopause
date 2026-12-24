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
    [InitializeOnLoad, Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class RunChecks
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
            ShaderUtil.allowAsyncCompilation=false;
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

        // Offscreen readback catches blown-out cloud layers and the magenta
        // error shader even when motion, physics and input all pass.
        static void CheckCloudLayers(Expedition e)
        {
            const int width=256,height=144;
            var c=e.eyes;
            var prior=(c.targetTexture,c.transform.position,c.transform.rotation,RenderTexture.active,OceanWorld.World);
            var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var frame=new Texture2D(width,height,TextureFormat.RGBA32,false);
            try
            {
                c.targetTexture=target;
                c.transform.SetPositionAndRotation(new(0,5,0),Quaternion.identity);
                foreach(int world in new[]{0,1})
                {
                    OceanWorld.World=world;
                    foreach(int altitude in new[]{390,639,641,870,1150,1500,1850,2200,2600,4550})
                    {
                        e.Local.ManualEntry(altitude,.017,0);
                        e.weather.Simulate(e,1f/60);
                        c.Render();
                        RenderTexture.active=target;
                        frame.ReadPixels(new Rect(0,0,width,height),0,0);
                        frame.Apply();
                        int white=0,magenta=0;
                        long light=0;
                        foreach(var pixel in frame.GetRawTextureData<Color32>())
                        {
                            if(pixel.r>244 && pixel.g>244 && pixel.b>244) white++;
                            if(pixel.r>240 && pixel.g<12 && pixel.b>240) magenta++;
                            light+=pixel.g;
                        }
                        int mean=(int)(light/(width*height));
                        Check(magenta==0 && white<width*height/10 && mean>4 && mean<225,
                            $"{e.Route.Origin} cloud layer {altitude} m, mean green {mean}, clipped {white}, shader errors {magenta}");
                    }
                }
            }
            finally
            {
                OceanWorld.World=prior.World;
                c.targetTexture=prior.targetTexture;
                c.transform.SetPositionAndRotation(prior.position,prior.rotation);
                RenderTexture.active=prior.active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(frame);
            }
        }

        static IEnumerator CheckLandingFeet(Expedition e)
        {
            yield return new WaitForSeconds(1.5f);
            Physics.SyncTransforms();
            var gear=e.damage.skin.GetComponent<LandingGear>();
            for(int i=0;i<4;i++)
            {
                var shoe=gear.Parts(i)[4];
                var sole=new Vector3(0,float.PositiveInfinity,0);
                var matrix=shoe.localToWorldMatrix;
                foreach(var vertex in shoe.GetComponent<MeshFilter>().sharedMesh.vertices)
                {
                    var p=matrix.MultiplyPoint3x4(vertex);
                    if(p.y<sole.y) sole=p;
                }
                float gap=float.PositiveInfinity;
                foreach(var hit in Physics.RaycastAll(sole+Vector3.up,Vector3.down,2,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(hit.collider.name is "Tide pools" or "Ocean island")
                        gap=Mathf.Min(gap,hit.distance-1);
                Check(Mathf.Abs(gap)<.01f,$"{e.Route.Origin} {shoe.name} signed ground gap {gap*1000:F2} mm");
            }
        }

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

            var prefs=FlightSettings.Parse("{\"look\":5,\"inverted\":true,\"volume\":-12}");
            Check(prefs.look==.65f && prefs.inverted && prefs.volume==0,"settings restore clamps invalid values");
            e.Settings=new FlightSettings();
            Check(e.Settings.look>.23f && e.Settings.steer,"trackpad sensitivity and mouse steering defaults");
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
            // Change the starting location only. Drive sight lines and actions
            // through the same mouse and E events used during a normal walk.
            var gaze=InputSystem.AddDevice<Mouse>();
            var motor=e.GetComponent<CharacterController>();
            IEnumerator LookFrom(Vector3 feet,Vector3 point)
            {
                motor.enabled=false;
                e.transform.position=feet;
                motor.enabled=true;
                var offset=point-feet;
                float yaw=Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg;
                var horizontal=new Vector2(offset.x,offset.z).magnitude-e.eyes.transform.localPosition.z;
                float pitch=Mathf.Atan2(e.eyes.transform.localPosition.y-offset.y,horizontal)*Mathf.Rad2Deg;
                var turn=new Vector2(Mathf.DeltaAngle(e.transform.eulerAngles.y,yaw),
                    -Mathf.DeltaAngle(e.eyes.transform.localEulerAngles.x,pitch));
                InputSystem.QueueStateEvent(gaze,new MouseState{delta=turn/e.Settings.look});
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(gaze,new MouseState());
                InputSystem.Update();
                yield return null;
            }

            var aisle=new Vector3(.13f,.035f,-3.49f);
            yield return LookFrom(aisle,new(.13f,1.62f,-2));
            yield return Tap(Key.E);
            Check(!e.DoorOpen && e.seal.enabled && e.Prompt=="","facing away beside hatch leaves it sealed and hides prompt");
            yield return Tap(Key.V);
            Check(e.Exterior && !e.pilot.gameObject.activeSelf,"cabin observation has no duplicate pilot");
            yield return Tap(Key.V);
            // The line to the edge of the hatch passes through the outside
            // starboard wall. The old proximity check let this open the hatch.
            yield return LookFrom(new(2.4f,-1.06f,-2.31f),new(1.71f,1.23f,-2.92f));
            yield return Tap(Key.E);
            Check(!e.DoorOpen && e.Prompt=="","cannot open hatch through side wall");
            var hatchCenter=new Vector3(1.83f,1.17f,-3.32f);
            yield return LookFrom(aisle,hatchCenter);
            Check(e.Prompt.Contains("Open hatch"),"looking at sealed hatch offers entry");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(1.4f);
            Check(e.DoorOpen && !e.seal.enabled && e.Prompt.Contains("Close hatch"),"aimed hatch opens and leaves its aperture usable");
            yield return LookFrom(aisle,new(.13f,1.62f,-2));
            yield return Tap(Key.E);
            Check(e.DoorOpen && e.Prompt=="","looking away cannot close an open hatch");
            yield return LookFrom(aisle,hatchCenter);
            yield return Tap(Key.E);
            yield return new WaitForSeconds(1.4f);
            Check(!e.DoorOpen && e.seal.enabled,"aimed hatch seals");

            var rain=e.weather.Contact;
            Check(rain.Impacts>0 && rain.RunoffCount>0 && rain.DripCount>0,"rain strikes hull, drains over skin and drips at edges");
            bool Catches(Vector3 from,Vector3 to,string name) =>
                rain.Trace(from,to,out var hit) && hit.collider is MeshCollider skinCollider &&
                skinCollider.sharedMesh==e.damage.skin.transform.Find(name).GetComponent<MeshFilter>().sharedMesh;
            Check(Catches(new(0,6,0),Vector3.zero,"Hull") &&
                Catches(new(6,1.45f,-1),new(.6f,1.45f,-1),"WindowSide") &&
                Catches(new(6,1.2f,-3.32f),new(.6f,1.1f,-3.32f),"Hatch") &&
                Catches(new(0,1.5f,9),new(0,1.11f,0),"WindowFront"),"roof, glazing and shut hatch catch rain on visible meshes");
            static bool CabinDry(ParticleSystem shower)
            {
                var drops=new ParticleSystem.Particle[shower.main.maxParticles];
                int count=shower.GetParticles(drops);
                for(int i=0;i<count;i++)
                {
                    // Unity keeps expired collision particles until its next step.
                    var p=drops[i].position;
                    if(drops[i].remainingLifetime>0 && Mathf.Abs(p.x)<1.52f && Mathf.Abs(p.z)<3.95f &&
                        p.y>.05f && p.y<2.17f) return false;
                }
                return count>0;
            }
            Check(CabinDry(e.weather.shower),"live rain stays outside the cabin");
            int priorHits=rain.Impacts;
            e.weather.shower.gameObject.SetActive(false);
            yield return new WaitForSeconds(.25f);
            Check(rain.Impacts>priorHits && CabinDry(e.weather.shower),"returning to rain restores collision before emission");

            var recorder=e.sample.transform.position;
            var path=e.probe.position+new Vector3(-.82f,.035f,-.99f);
            yield return LookFrom(path,recorder+new Vector3(-2,0,-2));
            yield return Tap(Key.E);
            Check(!e.HasData && e.sample.activeSelf && e.Prompt=="","recorder stays put when approached facing away");
            yield return LookFrom(path,recorder);
            yield return Tap(Key.E);
            Check(e.HasData && !e.sample.activeSelf && !e.beacon.enabled,"aimed retrieval stows recorder and disables beacon");
            yield return LookFrom(new(3.05f,-.34f,-3.32f),hatchCenter);
            yield return Tap(Key.E);
            yield return new WaitForSeconds(1.4f);
            Check(e.DoorOpen && !e.seal.enabled,"exterior approach opens hatch from steps");
            yield return LookFrom(aisle,hatchCenter);
            yield return new WaitForSeconds(1.4f);
            Check(!e.DoorOpen && e.seal.enabled,"boarding and clearing doorway reseals hatch");

            yield return LookFrom(aisle,new(-.689f,1.12f,-3.84f));
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.85f);
            yield return LookFrom(aisle,new(-.689f,1.12f,-2.98f));
            Check(e.Target=="Close wet room","wet room opens with aimed use");
            cabin.Toggle("Shower");
            yield return new WaitForSeconds(.6f);
            Check(cabin.IsOn("Shower") && cabin.LoadKW>baseline+1 && cabin.DeflectedJets==0,"empty shower runs with heater load and unobstructed jets");
            yield return LookFrom(new(-1.165f,.095f,-2.959f),new(-1.165f,1.55f,-2.5f));
            yield return new WaitForSeconds(.3f);
            Check(cabin.DeflectedJets==36,$"helmet intercepts all jets, observed {cabin.DeflectedJets}");
            int partialHits=0;
            for(int shift=0;shift<12;shift++)
            {
                var feet=new Vector3(-1.14f,.095f,-3.04f-.04f*shift);
                yield return LookFrom(feet,feet+Vector3.left);
                if(cabin.DeflectedJets>0 && cabin.DeflectedJets<36) { partialHits=cabin.DeflectedJets; break; }
            }
            Check(partialHits>0,$"stepping out of spray intercepts {partialHits} of 36 jets");
            yield return LookFrom(aisle,new(-.689f,1.12f,-2.98f));
            yield return new WaitForSeconds(.6f);
            Check(cabin.DeflectedJets==0,"unoccupied shower clears the deflection");
            cabin.Toggle("Shower");
            cabin.Toggle("Toilet lid");
            Check(cabin.IsOn("Toilet lid"),"operable toilet lid");
            cabin.Toggle("Toilet lid");
            cabin.Toggle("Flush");
            Check(cabin.IsOn("Flush"),"flush cycle started");
            yield return new WaitForSeconds(.4f);
            float flushPhase=cabin.FlushProgress;
            yield return new WaitForSeconds(.4f);
            Check(flushPhase>0 && cabin.FlushProgress>flushPhase && cabin.FlushProgress<1,"water animation advances during flush");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.85f);
            yield return LookFrom(aisle,new(-.689f,1.12f,-3.84f));
            Check(e.Target=="Open wet room","wet room closes with aimed use");

            IEnumerator Hinge(string door,Vector3 front)
            {
                var locker=e.joinery.transform.Find(door).GetComponent<BoxCollider>();
                var rest=locker.transform.rotation;
                var pin=locker.transform.position;
                Check(locker.bounds.SqrDistance(pin)<.0025f,door+" has a hinge at the door");
                yield return LookFrom(front,locker.bounds.center);
                yield return Tap(Key.E);
                yield return new WaitForSeconds(.7f);
                Check(Quaternion.Angle(rest,locker.transform.rotation)>75 &&
                    Vector3.Distance(locker.transform.position,pin)<.001f,door+" swings around a stationary hinge");
                yield return LookFrom(front,locker.bounds.center);
                yield return Tap(Key.E);
                yield return new WaitForSeconds(.7f);
                Check(Quaternion.Angle(rest,locker.transform.rotation)<.1f,door+" returns flush");
            }
            yield return Hinge("SternLocker11",new(.13f,.035f,-2.84f));
            yield return Hinge("LinenLocker1",new(-.15f,.035f,1.048f));
            Check(!cabin.IsOn("Flush") && cabin.FlushProgress==0,"flush cycle ended");

            var drawer=e.joinery.transform.Find("BunkDrawer1").GetComponent<BoxCollider>();
            float shut=drawer.bounds.min.x;
            Vector3 Pull()=>new(drawer.bounds.min.x+.018f,drawer.bounds.center.y,drawer.bounds.center.z);
            var bunk=new Vector3(-.24f,.035f,.54f);
            yield return LookFrom(bunk,Pull());
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.6f);
            Check(shut-drawer.bounds.min.x>.3f,"berth drawer extends into aisle");
            yield return LookFrom(bunk,Pull());
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.6f);
            Check(Mathf.Abs(drawer.bounds.min.x-shut)<.001f,"berth drawer closes on its runners");

            var chart=new Vector3(0,.035f,-1.24f);
            yield return LookFrom(chart,new(0,1.6f,.6f));
            yield return Tap(Key.E);
            Check(e.Seat==Expedition.Station.Walking && e.Prompt=="","proximity to chart table does not seat player");
            yield return LookFrom(chart,new(1.18f,.74f,-1.24f));
            yield return Tap(Key.E);
            Check(e.Seat==Expedition.Station.Window,"looking at desk seats player");
            yield return Tap(Key.F);
            Check(!e.Logged,"looking at window cannot archive a recording");
            InputSystem.QueueStateEvent(gaze,new MouseState{delta=new Vector2(6,-28)/e.Settings.look});
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(gaze,new MouseState());
            yield return Tap(Key.F);
            Check(e.Logged,"aimed chart table archives recording");
            yield return Tap(Key.E);
            var cockpit=new Vector3(0,.035f,1.1f);
            yield return LookFrom(cockpit,new(0,1.6f,-1));
            yield return Tap(Key.E);
            Check(e.Seat==Expedition.Station.Walking && e.Prompt=="","facing away beside helm does not seat player");
            yield return LookFrom(cockpit,new(0,1.08f,2.22f));
            yield return Tap(Key.E);
            Check(e.Seat==Expedition.Station.Helm,"looking at the pilot chair engages helm");
            InputSystem.RemoveDevice(gaze);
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
            e.SetThrottle(.36f);
            yield return Tap(Key.H);
            yield return new WaitForSeconds(1.2f);
            Check(e.Hovering && e.Altitude>1,"lift and hold");
            yield return Tap(Key.H);
            yield return new WaitForSeconds(.45f);
            Check(e.weather.exhaust.VectorAngle>82,"rear drives vector down to support hover");
            e.SetThrottle(.83f);
            Press(Key.LeftShift);
            yield return new WaitForSeconds(.25f);
            Press();
            Check(e.Throttle>.83f,"Shift raises throttle");
            float throttle=e.Throttle;
            Press(Key.LeftCtrl);
            yield return new WaitForSeconds(.25f);
            Press();
            Check(e.Throttle<throttle,"Ctrl reduces throttle");
            e.SetThrottle(.42f);
            float low=e.Altitude;
            Press(Key.Space);
            yield return new WaitForSeconds(.85f);
            Press();
            yield return new WaitForSeconds(.6f);
            Check(e.Altitude>low+2 && e.Local.Guidance==0,"manual climb");
            float high=e.Altitude;
            Press(Key.C);
            yield return new WaitForSeconds(.45f);
            Press();
            Check(e.Local.Velocity.y<0 && e.Altitude<high,$"manual descent {e.Local.Velocity.y:F2} m/s at {e.Altitude:F2} m, prior {high:F2} m");
            yield return Tap(Key.H);
            Check(e.Holding && e.Throttle==.2f,"H brakes to station keeping");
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

            e.SetThrottle(.83f);
            float pack=e.PowerPercent;
            yield return Tap(Key.R);
            Check(e.Local.Guidance==1 && e.Hovering,"ascent guidance engaged");
            yield return Tap(Key.H);
            Check(e.Hovering && e.Local.Guidance==0,"H returns guidance to manual control");
            yield return Tap(Key.O);
            Check(e.Local.Guidance<0,"O can start landing without entering orbit");
            yield return Tap(Key.H);
            e.SetThrottle(.83f);
            yield return Tap(Key.R);
            Check(e.Local.Guidance==1,"guidance resumes");
            yield return Cruise("orbital insertion",()=>e.InOrbit,350);
            Check(Mathf.Abs(e.Altitude-ProximityFlight.OrbitHeight)<10,"orbital altitude");
            Check(e.Local.Position.z>60000 && Mathf.Abs(e.Attitude.y)<3,"guided turn builds a downrange orbit");
            Check(e.PowerPercent<pack && e.PowerDraw>0,"thrust consumes stored power");
            Check(!e.GearDown,"ascent guidance stows skids");
            mouse=InputSystem.AddDevice<Mouse>();
            float heading=e.Attitude.x;
            InputSystem.QueueStateEvent(mouse,new MouseState{delta=new Vector2(45,0)});
            InputSystem.Update();
            yield return null;
            float step=Mathf.Abs(Mathf.DeltaAngle(heading,e.Attitude.x));
            InputSystem.QueueStateEvent(mouse,new MouseState());
            InputSystem.Update();
            yield return new WaitForSeconds(.65f);
            Check(Mathf.DeltaAngle(heading,e.Attitude.x)>step+.05f,"mouse input builds turn rate without an instant turn");
            InputSystem.RemoveDevice(mouse);
            float yaw=e.Attitude.x;
            Press(Key.RightArrow);
            yield return new WaitForSeconds(.45f);
            Press();
            Check(Mathf.DeltaAngle(yaw,e.Attitude.x)>0,"right arrow yaws right");
            float level=e.Bank;
            Press(Key.E);
            yield return new WaitForSeconds(.10f);
            Check(e.RollTorque<0 && e.weather.exhaust.PortDrive>e.weather.exhaust.StarboardDrive,"roll fires port bank");
            yield return new WaitForSeconds(.08f);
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
            Check(damage.GlassOpen,"windshield has a real opening");
            yield return new WaitForSeconds(.8f);
            Check(pressure>80 && damage.Pressure<pressure,$"breach vents cabin from {pressure:F2} to {damage.Pressure:F2} kPa");
            damage.Service();
            Check(damage.Integrity==100 && damage.CanSeal && !damage.GlassOpen && skin.sharedMesh==original,"repair pressure hull");
            damage.Contact(new Vector3(1.8f,1,-3.32f),Vector3.left,11,0);
            Check(!damage.CanSeal && damage.Fault.ToLowerInvariant().Contains("gasket"),"hatch gasket failure");
            damage.Service();

            yield return Tap(Key.R);
            Check(!e.InOrbit && !e.WaterSite && e.Local.Guidance==-1,"R begins descent to basalt");
            yield return Cruise("return to basalt",()=>!e.InOrbit && !e.Hovering && !e.Afloat && e.Altitude<1,300);
            Check(e.GearDown && damage.CanSeal && damage.LegsIntact==4,"guided landing on intact gear");
            yield return CheckLandingFeet(e);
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
            Check(e.Route.Clear && !e.Route.Aligned && OceanWorld.World==0,"the second world is visible off the bow");
            yield return Tap(Key.J);
            Check(!e.Route.Active,"misaligned jump rejected");
            var orbitBefore=e.Path;
            e.StopTurn(Quaternion.LookRotation(e.Route.Target));
            yield return Tap(Key.J);
            Check(e.Route.Active && e.Route.DistanceKm>20000,"aimed jump engages warp");
            yield return new WaitForSeconds(.7f);
            float outbound=e.Route.Progress;
            yield return Tap(Key.J);
            Check(e.Route.Returning && e.Route.Progress<outbound,"turnaround reverses course in transit");
            yield return new WaitForSeconds(1.2f);
            Check(!e.Route.Active && OceanWorld.World==0 && orbitBefore==e.Path,"reversing recovers the same orbit");
            yield return Tap(Key.J);
            float drive=e.Throttle;
            yield return Tap(Key.I);
            yield return Tap(Key.C);
            yield return Tap(Key.T);
            Check(e.Route.Active && e.EngineOn && e.Throttle==drive && e.Warp==1,"warp locks cutoff, time acceleration and entry");
            yield return Tap(Key.F);
            yield return Cruise("warp to Ochre",()=>!e.Route.Active,70);
            Check(OceanWorld.World==1 && e.InOrbit && e.Seat==Expedition.Station.Walking,"warp reaches Ochre with the pilot away from the controls");
            Station(e,Expedition.Station.Helm);
            yield return Tap(Key.T);
            double phase=e.SurfaceAngle;
            yield return new WaitForSeconds(.8f);
            yield return Tap(Key.T);
            Check(e.Warp==1 && Math.Abs(Mathf.DeltaAngle((float)phase*Mathf.Rad2Deg,(float)e.SurfaceAngle*Mathf.Rad2Deg))>1,"orbital time advances the selectable entry point");
            double entryAngle=e.SurfaceAngle,entryLat=e.Latitude;
            yield return Tap(Key.C);
            Check(!e.InOrbit && e.Hovering && !e.InTransit && Math.Abs(e.SurfaceAngle-entryAngle)<.001 &&
                  Math.Abs(e.Latitude-entryLat)<.001 && e.VerticalSpeed<0,"manual entry retains the selected longitude and latitude");
            e.SetThrottle(.85f);
            yield return Tap(Key.R);
            yield return Cruise("circularize after manual entry",()=>e.InOrbit,120);
            yield return Tap(Key.R);
            yield return Cruise("Ochre mesa",()=>!e.InOrbit && !e.Hovering,340);
            Check(!e.Afloat && e.GearDown && e.damage.CanSeal && e.damage.LegsIntact==4 &&
                !e.weather.landscape.gameObject.activeInHierarchy && e.Altitude>10,"Ochre landing on streamed terrain without Vesper scenery");
            yield return CheckLandingFeet(e);
            e.SetThrottle(.83f);
            yield return Tap(Key.R);
            yield return Cruise("ascent from Ochre",()=>e.InOrbit,355);
            if(!e.Route.Clear)
            {
                yield return Tap(Key.T);
                yield return Cruise("unobstructed return lane",()=>e.Route.Clear && e.Route.Target.y>-.23f,240);
                yield return Tap(Key.T);
            }
            e.StopTurn(Quaternion.LookRotation(e.Route.Target));
            yield return Tap(Key.J);
            Check(e.Route.Active,"return jump engages");
            yield return Cruise("warp back to Vesper",()=>!e.Route.Active,70);
            Check(OceanWorld.World==0 && e.InOrbit,"returned to Vesper");
            yield return Tap(Key.O);
            Check(!e.InOrbit && e.WaterSite && e.Local.Guidance==-1,"O begins descent to sea");
            yield return Cruise("splashdown",()=>e.Afloat && !e.Hovering,300);
            Check(e.weather.sea.gameObject.activeInHierarchy && !e.InOrbit && !e.GearDown,"afloat with skids stowed");
            Check(OceanWorld.TryLand(392,205,out float deck,out var norm) && deck>20 && Mathf.Abs(norm.sqrMagnitude-1)<.001f
                && !OceanWorld.TryLand(0,1000,out _,out _),"streamed headland and deep water share the surface sampler");
            var seam=OceanWorld.Point(.14,System.Math.PI)-OceanWorld.Point(.14,-System.Math.PI);
            Check(seam.magnitude<.001f,"sphere joins across the antimeridian");
            yield return Tap(Key.F);
            Check(e.Seat==Expedition.Station.Walking && e.ChangingSeat,"F starts standing animation");
            yield return new WaitForSeconds(.45f);
            Check(!e.ChangingSeat && e.suit.gameObject.activeSelf,"stand completes and walking body returns");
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
            float launchTimeout=Time.time+5;
            while(e.Local.Lifting && Time.time<launchTimeout) yield return null;
            Check(!e.Local.Lifting,"vertical launch clears the ground");
            e.SetThrottle(1);
            yield return new WaitForSeconds(.25f);
            Check(e.Local.Velocity.z>1,"full throttle accelerates without W");
            yield return Tap(Key.F);
            float moving=e.Local.Velocity.z;
            yield return new WaitForSeconds(.48f);
            Check(e.Seat==Expedition.Station.Walking && e.Local.Velocity.z>moving && e.Throttle==1,
                "leaving the helm preserves sustained forward thrust");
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
            e.damage.Service();
            // Put the same pinnacle just off the beam. Turning in place through
            // its flank must stop the bow even without a translation vector.
            Station(e,Expedition.Station.Helm);
            if(e.EngineOn) e.HelmAction("Engine");
            Check(!e.EngineOn,"unpowered before ocean entry");
            e.Local.ManualEntry(3,16.4/OceanWorld.Radius,0);
            var beam=Quaternion.Euler(0,90,0);
            e.StopTurn(beam);
            e.weather.Simulate(e,1f/60);
            Physics.SyncTransforms();
            e.StopTurn(Quaternion.identity);
            var velocity=Vector3.zero;
            var travel=Vector3.zero;
            new HullSweep().Resolve(e,beam,ref velocity,ref travel,1);
            Check(Mathf.Abs(e.Attitude.x)>1 && !e.Lost,$"rotating bow stopped at {e.Attitude.x:F1} degrees");
            e.damage.Service();

            e.Local.ManualEntry(144998,1.7,0);
            for(int i=0;i<30;i++) e.Local.Tick(e,Vector3.zero,.001f,e.Rotation);
            Check(e.Local.Position.y<144997.9f,"high-altitude sub-centimetre steps accumulate");

            CheckCloudLayers(e);
            e.weather.Simulate(e,1f/60);
            // Inject a narrow, invisible rock beside the aft drive bank in an isolated pose.
            // The old central box misses a wing contact by over a metre.
            var block=GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.GetComponent<Renderer>().enabled=false;
            block.GetComponent<BoxCollider>().enabled=false;
            block.AddComponent<MeshCollider>().sharedMesh=block.GetComponent<MeshFilter>().sharedMesh;
            block.transform.localScale=Vector3.one*.15f;
            var swept=new HullSweep();
            var still=Vector3.zero;
            e.StopTurn(Quaternion.identity);
            foreach(float side in new[]{-1f,1f})
            {
                block.transform.position=new Vector3(side*4.32f,DriveLayout.Height,-7.5f);
                Physics.SyncTransforms();
                var drift=Vector3.right*side*1.4f;
                swept.Resolve(e,Quaternion.identity,ref still,ref drift,2);
                Check(drift.magnitude<1 && drift.magnitude>.2f,$"outer engine blocks side contact at {drift.x:F2} m");
            }
            block.transform.position=new Vector3(4.45f,DriveLayout.Height,-7.05f);
            Physics.SyncTransforms();
            e.StopTurn(Quaternion.Euler(0,-15,0));
            var zero=Vector3.zero;
            swept.Resolve(e,Quaternion.identity,ref still,ref zero,3);
            Check(e.Attitude.x> -14 && e.Attitude.x< -1,$"aft bank bounds rotation at {e.Attitude.x:F1} degrees");
            block.SetActive(false);
            Object.Destroy(block);
            Check(Mathf.Abs(HullSweep.GroundOffset(Vector3.up,true))<.001f &&
                HullSweep.GroundOffset(Vector3.right,true)>2.25f,"ground contact follows deployed feet and wide shoulders");

            // Ballistic impact from 12 m, well clear of the landing shelf.
            e.StopTurn(Quaternion.identity);
            e.Local.ManualEntry(12,1000/OceanWorld.Radius,0);
            e.weather.Simulate(e,1f/60);
            float depth=0;
            for(int i=0;i<480 && e.Hovering;i++)
            {
                e.Local.Tick(e,Vector3.zero,1f/60,e.Rotation);
                depth=Mathf.Min(e.Local.Position.y,depth);
            }
            Check(depth< -1 && !e.Lost && e.damage.Integrity<100,$"hard ocean entry immerses hull {depth:F2} m");
            Check(e.Afloat && Mathf.Abs(e.Local.Position.y)<.03f,"buoyancy settles to waterline");
            Check(e.damage.CanSeal && !e.damage.GlassOpen && e.damage.DishIntact && e.damage.LegsIntact==4,
                "splashdown preserves pressure and attachments");
            e.damage.Service();
            e.damage.Touchdown(86,Vector3.down,true,true);
            Check(e.damage.CanSeal && e.damage.Integrity>=87 && e.damage.DishIntact && !e.damage.Debris &&
                !e.damage.GlassOpen,"high-speed inverted water slap cannot puncture hull");
            e.damage.Service();
            e.damage.Contact(new Vector3(-1,1,4),Vector3.back,34,0);
            Check(e.Lost && e.damage.Debris && e.damage.Debris.Count>10,"pressure hull fragments on catastrophic impact");
            yield return new WaitForFixedUpdate();
            Check(skin.GetComponent<Renderer>().forceRenderingOff,"intact hull removed after breakup");
            InputSystem.RemoveDevice(keyboard);
            SessionState.SetBool(Running, false);
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }
    }
}
