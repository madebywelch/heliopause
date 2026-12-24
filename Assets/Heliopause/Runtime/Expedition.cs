using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class Expedition : MonoBehaviour
    {
        public Camera eyes;
        public HullDamage damage;
        public CabinSystems systems;
        public Avionics avionics;
        public Joinery joinery;
        public Vector3 Translation { get; private set; }
        public Vector2 Attitude { get; private set; }
        public Vector2 Torque { get; private set; }
        Vector2 turnRate,mouseAim;
        float rollRate, gait, standing;
        Vector3 seatedEye;
        Quaternion seatedLook;
        public float RollTorque {get; private set;}
        public FlightSettings Settings {get;set;}=new();
        public AudioSource switches;
        public AudioClip release, envelope, splash;
        public double Latitude => InOrbit?Path.Latitude:Local.Latitude;
        public Transfer Route {get;}=new();
        public bool Holding {get;private set;}
        bool manualEntry;
        public bool ManualEntry => manualEntry;
        public double SurfaceAngle => InOrbit?Path.Angle:Local.Longitude;
        public bool ChangingSeat => standing>0;
        public void SwitchSound(bool engaged)
        {
            if(switches) switches.PlayOneShot(engaged?switches.clip:release,.66f*Settings.cues);
        }
        public AudioClip boot, gravel, startup;
        public AudioSource foley, engines;
        AudioLowPassFilter engineFilter;
        public ProximityFlight Local { get; } = new();
        public bool Hovering => Local.Active;
        public bool Afloat => Local.Offshore && !Local.Active && !InOrbit;
        public float Altitude => InOrbit ? (float)Path.Altitude : Mathf.Max(0,Local.Position.y);
        public float VerticalSpeed => InOrbit ? Path.LocalVelocity.y : Local.Velocity.y;
        public float PilotSpeed => InOrbit ? (float)Path.Speed : Local.Velocity.magnitude;
        public PowerSupply Power { get; } = new();
        public float PowerPercent => Power.Percent;
        public float PowerDraw => Power.Draw;
        public bool GearDown {get;private set;}=true;
        public float Bank {get;private set;}
        public Quaternion Rotation => Quaternion.Euler(Attitude.y,Attitude.x,Bank)*Local.SeaRotation;
        public readonly HelmPointer pointer=new();
        public bool Exterior {get;private set;}
        float azimuth, elevation, seaCameraOffset;
        readonly RaycastHit[] viewHits=new RaycastHit[24];
        Transform helmet;
        Quaternion helmetBase;
        Vector2 spring, springRate;
        Vector3 previousVelocity;
        public bool EngineOn { get; private set; }
        public float Throttle { get; private set; }
        public float Output { get; private set; }
        public bool WaterSite => Local.Offshore;
        public string Target { get; private set; }
        public bool Lost => damage.Integrity<=0 || Air<=0;
        float footstep, strain;

        public Weather weather;
        public Transform hatch, suit, probe, pilot;
        public Collider seal;
        public Light beacon;
        public GameObject sample;
        public enum Station { Walking, Window, Helm }
        public Station Seat { get; private set; }
        static readonly Vector3 HelmEye = new(0,1.36f,.055f);
        const float HelmPitch = .6f;
        float ViewAngle => Seat switch
        {
            Station.Helm => Mathf.Clamp(Camera.HorizontalToVerticalFieldOfView(72,eyes.aspect),52,87),
            Station.Window => 66,
            _ => 64
        };
        public float Air { get; private set; } = 100;
        public bool Paused { get; private set; }
        public bool Outside => transform.position.x > 1.78f || Mathf.Abs(transform.position.x)>1.9f ||
                               transform.position.z < -4.6f || transform.position.z > 4 || transform.position.y < -.3f;
        public bool InOrbit {get;private set;}
        public bool InTransit => Local.Guidance!=0;
        public bool DoorOpen => open || slide > 0;
        public bool HasData { get; private set; }
        public bool Logged { get; private set; }
        public string Prompt { get; private set; }
        public string Message => Time.time < until ? notice : "";
        public Orbit Path { get; private set; } = new();
        public int Warp { get; private set; } = 1;
        public float Progress => Mathf.Clamp01(Altitude/ProximityFlight.OrbitHeight);
        public bool Departing => Local.Guidance>0;
        public float Recovery { get; private set; }
        const float Height = 1.62f;
        CharacterController motor;
        Vector3 closed;
        float yaw, pitch, vertical, slide, stride, until;
        bool open, boarding;
        float hatchTimer;
        string notice;
        Transform leftArm,rightArm,leftLeg,rightLeg,leftForearm,rightForearm,leftShin,rightShin,suitHelmet;
        enum Use { None, Hatch, Desk, Chair, Probe, Rise, Analyze }
        Use focus;

        void Start()
        {
            OceanWorld.World=0;
            Settings=FlightSettings.Read();
            engineFilter=engines.GetComponent<AudioLowPassFilter>();
            AudioListener.volume=Settings.volume;
            motor = GetComponent<CharacterController>();
            closed = hatch.position;
            helmet=avionics.transform.Find("BobbleHelmet");
            if(helmet) helmetBase=helmet.localRotation;
            yaw = transform.eulerAngles.y;
            pitch = 5;
            if (suit)
            {
                suitHelmet=suit.Find("SuitHelmet");
                foreach(int side in new[]{-1,1})
                {
                    string name=side<0?"Left":"Right";
                    var arm=Joint(name+"Arm",side*.224f,1.343f,-.008f,suit);
                    var fore=Joint(name+"Forearm",side*.290f,1.063f,.042f,arm);
                    Joint(name+"Glove",side*.272f,.893f,.256f,fore);
                    var leg=Joint(name+"Leg",side*.114f,.875f,0,suit);
                    var shin=Joint(name+"Shin",side*.139f,.486f,.031f,leg);
                    if(side<0) (leftArm,leftForearm,leftLeg,leftShin)=(arm,fore,leg,shin);
                    else (rightArm,rightForearm,rightLeg,rightShin)=(arm,fore,leg,shin);
                }
            }
            SetPaused(false);
        }

        Transform Joint(string part, float x, float y,float z,Transform parent)
        {
            foreach (var mesh in suit.GetComponentsInChildren<MeshRenderer>())
            {
                if (!mesh.name.StartsWith(part)) continue;
                var pivot = new GameObject(part + " pivot").transform;
                pivot.SetParent(suit,false);
                pivot.localPosition = new Vector3(-x,y,-z);
                if(parent && parent!=suit) pivot.SetParent(parent,true);
                mesh.transform.SetParent(pivot,true);
                return pivot;
            }
            return null;
        }

        void Notify(string text, float duration=3)
        {
            until = Time.time + duration;
            notice = text;
        }

        public void SetPaused(bool value)
        {
            pointer.Release();
            if(Paused && !value) Settings.Save();
            AudioListener.pause=value;
            mouseAim=Vector2.zero;
            Paused = value;
            Time.timeScale = value ? 0 : 1;
            Cursor.lockState = value ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = value;
        }

        void OnDisable()
        {
            AudioListener.pause=false;
            Time.timeScale = 1;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (!Lost && (k.escapeKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame)) SetPaused(!Paused);
            if (Paused) return;
            if (Lost)
            {
                if(engines.isPlaying) engines.Stop();
                if(damage.Debris)
                {
                    if(suit && suit.gameObject.activeSelf) suit.gameObject.SetActive(false);
                    float t=Mathf.SmoothStep(0,1,(Time.time-damage.LossTime)/4);
                    var side=damage.LossPoint.x<0?-1:1;
                    var direction=new Vector3(side*(13+t*6),4+t*4,damage.LossPoint.z*.74f-5);
                    var here=Quaternion.Inverse(Rotation)*new Vector3(0,1,0)+direction;
                    eyes.fieldOfView=61;
                    eyes.transform.SetPositionAndRotation(here,Quaternion.LookRotation(Vector3.up-here));
                }
                if (k.enterKey.wasPressedThisFrame)
                    UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.buildIndex);
                return;
            }
            float dt = Time.deltaTime;
            if(!Outside && !ChangingSeat && k.vKey.wasPressedThisFrame)
            {
                pointer.Release();
                Exterior=!Exterior;
                azimuth=-27; elevation=14;
                if(!Exterior)
                    eyes.transform.localPosition=Seat switch
                    {
                        Station.Helm=>HelmEye,
                        Station.Window=>new(0,1.21f,0),
                        _=>new(0,Height,.11f)
                    };
            }
            if (Mouse.current is Mouse mouse && (Seat!=Station.Helm || Exterior || !k.leftAltKey.isPressed && !pointer.Free))
            {
                if (mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
                float normal = ViewAngle;
                eyes.fieldOfView=Mathf.Lerp(eyes.fieldOfView,mouse.rightButton.isPressed?28:normal,1-Mathf.Exp(-16*dt));
                var look = mouse.delta.ReadValue() * (Settings.look * eyes.fieldOfView/normal);
                if(Exterior)
                {
                    azimuth+=look.x;
                    elevation=Mathf.Clamp(elevation-look.y,-75,80);
                }
                else if(Seat==Station.Helm && Settings.steer && (Hovering || InOrbit)
                    && EngineOn && !mouse.rightButton.isPressed && !InTransit)
                {
                    if(Route.Assisting && look.sqrMagnitude>.16f) Route.CancelAssist(this);
                    mouseAim=Vector2.ClampMagnitude(mouseAim+new Vector2(look.x,look.y*(Settings.inverted?1:-1)),36);
                    yaw=Mathf.LerpAngle(yaw,0,1-Mathf.Exp(-8*dt));
                    pitch=Mathf.Lerp(pitch,HelmPitch,1-Mathf.Exp(-8*dt));
                }
                else if(!ChangingSeat)
                {
                    yaw += look.x;
                    pitch = Mathf.Clamp(pitch-look.y,-84,85);
                }
            }
            if (!Exterior && Afloat && Seat==Station.Window &&
                (k.wKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame))
                SetStation(Station.Walking);
            if (Seat == Station.Walking)
            {
                if (!Exterior && !ChangingSeat) Walk(k,dt);
            }
            else
            {
                var home = Seat == Station.Window ? 69 : 0;
                yaw = home + Mathf.Clamp(Mathf.DeltaAngle(home,yaw),-102,102);
            }
            transform.rotation = Quaternion.Euler(0,yaw,0);
            eyes.transform.localRotation = Quaternion.Euler(pitch,0,0);
            Focus();
            bool click=Mouse.current!=null && Mouse.current.leftButton.wasPressedThisFrame ||
                Seat==Station.Walking && k.eKey.wasPressedThisFrame;
            Target=null;
            if (Seat==Station.Helm)
            {
                if(!Exterior) Target=pointer.Use(this,Mouse.current,k);
            }
            else if (!Outside && !Exterior && !ChangingSeat)
            {
                Target=joinery.PointAt(eyes.transform.position,eyes.transform.forward,click);
                var localSwitch=Target==null ? systems.Target(eyes.transform.position,eyes.transform.forward) : null;
                if (localSwitch!=null)
                {
                    if (click) systems.Toggle(localSwitch);
                    Target=systems.Describe(localSwitch);
                }
            }
            if (Seat==Station.Helm)
            {
                if (k.iKey.wasPressedThisFrame) HelmAction("Engine");
                float rate=(k.leftShiftKey.isPressed?1:0)-(k.leftCtrlKey.isPressed?1:0);
                if(EngineOn && rate!=0) SetThrottle(Throttle+rate*dt*.36f);
                if(k.lKey.wasPressedThisFrame) HelmAction("Gear");
                if (k.fKey.wasPressedThisFrame) SetStation(Station.Walking);
                if (k.rKey.wasPressedThisFrame) HelmAction("Orbit");
                if (k.oKey.wasPressedThisFrame) HelmAction(InOrbit?"Ocean":"Return");
                if (k.hKey.wasPressedThisFrame) HelmAction("Hover");
                if (k.tKey.wasPressedThisFrame) HelmAction("Warp");
                if (k.jKey.wasPressedThisFrame) HelmAction("Jump");
            }
            if (!Exterior && Target==null && focus==Use.Hatch && damage.Integrity<100 && k.fKey.wasPressedThisFrame)
            {
                damage.Service();
                Notify("HULL RESTORED");
            }
            if(!Exterior && !ChangingSeat && (Seat==Station.Walking && Target==null && click ||
                Seat==Station.Window && k.eKey.wasPressedThisFrame)) Interact();
            if (!Exterior && k.fKey.wasPressedThisFrame && focus==Use.Analyze && Target==null)
            {
                Logged = true;
                Notify("Survey archived    /    A second pulse repeats beneath the storm.",6);
            }
            if (open)
            {
                hatchTimer += dt;
                float x = transform.position.x;
                bool crossed = boarding ? x < 1.1f : x > 2.65f;
                if (crossed || (hatchTimer>7 && (x<1.1f || x>2.65f))) ToggleHatch();
            }
            slide = Mathf.MoveTowards(slide,open ? 1 : 0,dt*.85f);
            hatch.position = closed + HatchTravel(slide);
            seal.enabled = slide < .98f;
            Flight(k,dt);
            LifeSupport(dt);
            UpdateView(dt);
            weather.Simulate(this,dt);
            weather.rain.volume*=Settings.ambience;
            weather.outside.volume*=Settings.ambience;
            if(ChangingSeat)
            {
                standing=Mathf.Max(0,standing-dt);
                float t=Mathf.SmoothStep(0,1,1-standing/.42f);
                var end=transform.TransformPoint(new Vector3(0,Height,.11f));
                var eye=Vector3.Lerp(seatedEye,end,t)+Vector3.up*(.39f*Mathf.Sin(Mathf.PI*t));
                eyes.transform.SetPositionAndRotation(eye,Quaternion.Slerp(seatedLook,Quaternion.Euler(pitch,yaw,0),t));
                if(!ChangingSeat && suit) suit.gameObject.SetActive(true);
            }
        }

        public static Vector3 HatchTravel(float t) => Vector3.back * (1.146f * Mathf.SmoothStep(0,1,t));

        void Walk(Keyboard k, float dt)
        {
            var motion = new Vector3((k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0),0,
                                     (k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0)).normalized;
            bool fast=k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;
            float speed=Outside ? (fast ? 4.6f : 2.65f) : (fast ? 3.12f : 1.76f);
            vertical = motor.isGrounded ? -3.5f : Mathf.Max(vertical-14*dt,-14);
            var step=transform.TransformDirection(motion)*(speed*dt);
            if(Outside && motor.isGrounded && step.sqrMagnitude>0 && !CanStepOntoShore(step)) step=Vector3.zero;
            motor.Move(step+Vector3.up*(vertical*dt));
            float desired=Mathf.Clamp01(new Vector2(motor.velocity.x,motor.velocity.z).magnitude / 1.6f);
            gait=Mathf.Lerp(gait,desired,1-Mathf.Exp(-(desired>gait?11:8)*dt));
            float moving=gait;
            stride += dt * 4.2f * Mathf.Min(speed,3) * moving;
            eyes.transform.localPosition = new Vector3(0, Height + .003f*Mathf.Sin(2*stride)*moving,.11f);
            if (desired>.22f && moving>.22f && motor.isGrounded && Time.time>=footstep)
            {
                footstep = Time.time + (speed>3?.315f:.48f);
                foley.PlayOneShot(Outside ? gravel : boot,.63f);
            }
            float swing = Mathf.Sin(stride)*moving;
            if (leftArm && rightArm && leftLeg && rightLeg)
            {
                float breath=Mathf.Sin(Time.time*1.52f)*.8f;
                leftArm.localRotation=Quaternion.Euler(swing*12+breath,0,moving*1.5f);
                rightArm.localRotation=Quaternion.Euler(-swing*12+breath,0,-moving*1.5f);
                leftLeg.localRotation=Quaternion.Euler(-swing*19,0,0);
                rightLeg.localRotation=Quaternion.Euler(swing*19,0,0);
                float bend=Mathf.Sin(stride+1.05f)*moving;
                if(leftForearm) leftForearm.localRotation=Quaternion.Euler(4*moving+3*bend,0,0);
                if(rightForearm) rightForearm.localRotation=Quaternion.Euler(4*moving-3*bend,0,0);
                if(leftShin) leftShin.localRotation=Quaternion.Euler(-23*Mathf.Max(0,bend),0,0);
                if(rightShin) rightShin.localRotation=Quaternion.Euler(-23*Mathf.Max(0,-bend),0,0);
            }
        }

        bool CanStepOntoShore(Vector3 step)
        {
            // Check the leading boot rather than fencing the player into a fixed patch of coast.
            var to=transform.position+step+step.normalized*.12f;
            if(!Physics.Raycast(to+Vector3.up*.52f,Vector3.down,out var hit,1.12f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            if(!hit.transform.IsChildOf(weather.landscape) && hit.collider.name!="Ocean island") return true;
            var surface=Rotation*hit.point;
            float line=OceanWorld.Waterline(Latitude*OceanWorld.Radius+surface.x, SurfaceAngle*OceanWorld.Radius+surface.z);
            return surface.y+Local.Position.y>=line-OpenOcean.Draft-.2f;
        }

        void Focus()
        {
            focus = Use.None;
            Prompt = "";
            if (ChangingSeat || Exterior) return;
            if (Seat != Station.Walking)
            {
                focus = Use.Rise;
                if(Seat==Station.Window && HasData && !Logged &&
                    Physics.Raycast(eyes.transform.position,eyes.transform.forward,out var desk,1.6f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && desk.collider.name=="Chart desk")
                    focus=Use.Analyze;
                Prompt=focus==Use.Analyze?"F   Analyze recording     E   Stand":"E   Stand";
            }
            else
            {
                var ray=new Ray(eyes.transform.position,eyes.transform.forward);
                bool hit=Physics.Raycast(ray,out var surface,2.45f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                // Once retracted the door is inside its pocket. Keep the aperture
                // addressable, but never let the use ray pass through a partition.
                bool aperture=open && Mathf.Abs(ray.direction.x)>.35f &&
                    new Bounds(new(1.83f,1,-3.32f),new(.24f,2.1f,1.12f)).IntersectRay(ray,out float d)
                    && d>0 && d<2.45f && (!hit || surface.distance>d);
                bool grounded=!InOrbit && !WaterSite && !Hovering;
                if((aperture || hit && surface.collider==seal) && (grounded || damage.Integrity<100))
                {
                    focus=Use.Hatch;
                    if(grounded) Prompt=DoorOpen?"E   Close hatch":"E   Open hatch";
                    if(damage.Integrity<100) Prompt+=(Prompt.Length>0?"      ":"")+"F   Repair hull";
                }
                else if(hit && !Outside && surface.collider.name=="Helm")
                {
                    focus=Use.Chair;
                    Prompt="E   Take the helm";
                }
                else if(hit && !Outside && (surface.collider.name is "Chart desk" or "Folding seat"))
                {
                    focus=Use.Desk;
                    Prompt="E   Sit by the window";
                }
                else if(hit && Outside && !HasData && surface.collider.transform.IsChildOf(probe))
                {
                    focus=Use.Probe;
                    Prompt="E   Retrieve weather recording";
                }
            }
        }

        void Interact()
        {
            switch (focus)
            {
                case Use.Hatch: ToggleHatch(); break;
                case Use.Desk: SetStation(Station.Window); break;
                case Use.Chair: SetStation(Station.Helm); break;
                case Use.Analyze:
                case Use.Rise: SetStation(Station.Walking); break;
                case Use.Probe:
                    HasData = true;
                    beacon.enabled = false;
                    sample.SetActive(false);
                    Notify("Recorder retrieved    /    Analyze it at the chart table.",5);
                    break;
            }
        }

        void ToggleHatch()
        {
            if (InOrbit || WaterSite || Hovering) return;
            if (open && transform.position.x>1.28f && transform.position.x<2.36f)
            {
                Notify("Step clear of the hatch.");
                return;
            }
            boarding = Outside;
            hatchTimer = 0;
            open = !open;
            weather.latch.Play();
        }

        void SetStation(Station next)
        {
            standing=0;
            if(next==Station.Walking && Seat==Station.Helm && !Exterior)
            {
                seatedEye=eyes.transform.position;
                seatedLook=eyes.transform.rotation;
                standing=.42f;
            }
            gait=0;
            mouseAim=Vector2.zero;
            pointer.Release();
            Exterior=false;
            bool helm = next == Station.Helm;
            bool walking = next == Station.Walking;
            var feet = walking ? (Seat == Station.Helm ? new Vector3(0,.035f,1.19f) : new Vector3(0,.035f,-1.35f))
                               : (helm ? new Vector3(0,0,2.32f) : new Vector3(.37f,0,-1.59f));
            yaw = walking ? 180 : helm ? 0 : 63;
            pitch = walking ? 6 : helm ? HelmPitch : 0;
            motor.enabled = false;
            transform.SetPositionAndRotation(feet, Quaternion.Euler(0,yaw,0));
            eyes.transform.localPosition = helm ? HelmEye : new Vector3(0,walking ? Height : 1.21f,walking?.11f:0);
            eyes.transform.localRotation = Quaternion.Euler(pitch,0,0);
            Seat = next;
            eyes.fieldOfView = ViewAngle;
            motor.enabled = walking;
            if (suit) suit.gameObject.SetActive(walking && !ChangingSeat);
            vertical = 0;
            until=0;
            Focus();
        }

        public void SetThrottle(float value)
        {
            if(!EngineOn || Seat!=Station.Helm || !float.IsFinite(value) || Route.Active) return;
            float next=Mathf.Clamp01(value);
            if(next!=Throttle) Holding=false;
            Throttle=next;
        }

        internal void SetFastOrbit(bool fast) => Warp=fast && InOrbit && !Route.Active ? 30 : 1;

        public void HelmAction(string action)
        {
            if (Seat!=Station.Helm || Lost || !Power.Live) return;
            if(Route.Active)
            {
                if(action=="Jump") { Route.Reverse(); SwitchSound(!Route.Returning); }
                return;
            }
            if(Route.Assisting && action is ("Jump" or "Hover" or "Warp" or "Engine" or "Entry" or "Orbit" or "Ocean"))
            {
                Route.CancelAssist(this);
                if(action is "Jump" or "Warp") return;
            }
            if (action=="Engine")
            {
                Holding=false;
                EngineOn=!EngineOn;
                Throttle=0;
                if (EngineOn)
                {
                    engines.Play();
                    foley.PlayOneShot(startup,.48f);
                }
                else foley.Stop();
                return;
            }
            if(action=="Gear")
            {
                if(!InOrbit && !Afloat && Local.Clearance<(GearDown?1.8f:.45f))
                {
                    Notify(GearDown?"GEAR LOADED":"LIFT TO DEPLOY GEAR");
                    return;
                }
                GearDown=!GearDown;
                return;
            }
            if(action=="Warp")
            {
                if(!InOrbit) { Notify("T NEEDS ORBIT"); return; }
                SetFastOrbit(Warp==1);
                Notify(Warp==1 ? "ORBIT    1×" : "30×   T TO RESUME",1.8f);
                return;
            }
            if(action=="Jump" && !InOrbit) { Notify("R   ORBIT FIRST"); return; }
            if (!EngineOn) { Notify("IGNITION REQUIRED"); return; }
            if (action=="Increase" || action=="Decrease")
            {
                SetThrottle(Throttle+(action=="Increase"?.01f:-.01f));
                return;
            }
            if(action=="Hover" && InOrbit) { Throttle=.20f; Warp=1; return; }
            if(action=="Hover" && Hovering)
            {
                Local.Lift(0);
                manualEntry=false;
                Holding=true;
                Throttle=.20f;
                return;
            }
            if(action=="Return" && Hovering && Throttle>=.2f) { Holding=false; Local.Approach(); return; }
            if (DoorOpen || !damage.CanSeal && !Hovering && !InOrbit) { Notify("SEAL REQUIRED"); return; }
            if (Throttle<.2f) { Notify("MINIMUM 20%"); return; }
            if(action=="Jump" && InOrbit)
            {
                Route.Observe(Path,Attitude);
                if(!Route.Clear) { Notify("BLOCKED   OPT+CLICK"); return; }
                if(!Route.Aligned) { Notify("ALIGN   OPT+CLICK"); return; }
                if(PowerPercent<Transfer.WarpReserve) { Notify("LOW WARP RESERVE"); return; }
                if(Route.Begin(Path,Rotation,Throttle))
                {
                    Warp=1;
                    GearDown=false;
                    StopTurn(Rotation);
                    SwitchSound(true);
                }
                return;
            }
            if(action=="Entry" && InOrbit)
            {
                Local.ManualEntry(Path);
                manualEntry=true;
                InOrbit=false;
                Warp=1;
                Holding=false;
                return;
            }
            Holding=false;
            manualEntry=false;
            if (InOrbit && action is ("Orbit" or "Ocean"))
            {
                Local.Descend(Altitude,action=="Ocean");
                InOrbit=false;
                Warp=1;
            }
            else if(!InOrbit && action is ("Hover" or "Orbit"))
            {
                Holding=false;
                Local.Lift(action=="Orbit"?1:0);
            }
        }

        public void StopTurn(Quaternion safe)
        {
            var euler=safe.eulerAngles;
            Bank=Mathf.DeltaAngle(0,euler.z);
            Attitude=new(Mathf.DeltaAngle(0,euler.y),Mathf.DeltaAngle(0,euler.x));
            turnRate=mouseAim=Vector2.zero;
            rollRate=0;
        }

        void Flight(Keyboard k, float dt)
        {
            bool pilot=Seat==Station.Helm;
            float lift=pilot?(k.spaceKey.isPressed?1:0)-(k.cKey.isPressed?1:0):0;
            if(!InOrbit && !Hovering && pilot && EngineOn && !DoorOpen && damage.CanSeal)
            {
                strain=Throttle>.55f ? strain+dt*(Throttle-.55f)*5 : 0;
                if((lift>0 && Throttle>=.2f) || strain>1) Local.Lift(0);
            }
            else strain=0;
            bool control=pilot && EngineOn && !Route.Active && (InOrbit || Hovering);
            var before=Rotation;
            float oldHeight=Altitude;
            var stick=control?new Vector2((k.rightArrowKey.isPressed?1:0)-(k.leftArrowKey.isPressed?1:0),
                (k.downArrowKey.isPressed?1:0)-(k.upArrowKey.isPressed?1:0)):Vector2.zero;
            float roll=control?(k.qKey.isPressed?1:0)-(k.eKey.isPressed?1:0):0;
            float axis=control?(k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0):0;
            float side=control?(k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0):0;
            if(axis!=0) Holding=false;
            if(InTransit && (stick.sqrMagnitude>0 || roll!=0 || axis!=0 || side!=0 || lift!=0)) Local.Lift(0);
            if(!control || InTransit || pointer.Free || Exterior || Route.Assisting) mouseAim=Vector2.zero;
            float response=Settings.steering;
            var demand=Vector2.ClampMagnitude(stick*25+mouseAim*3.2f,34)*response;
            float bankDemand=roll*39*response;
            if(InTransit)
            {
                float yawError=Mathf.DeltaAngle(Attitude.x,Local.GuideHeading);
                demand=new(Mathf.Clamp(yawError*1.6f,-32,32),Mathf.Clamp((Local.GuidePitch-Attitude.y)*1.3f,-14,14));
            }
            if(!InOrbit && (InTransit || !Hovering || Local.Clearance<3) && stick==Vector2.zero && roll==0)
            {
                var plane=Local.Clearance<3?Local.GroundNormal:Vector3.up;
                var rest=(Quaternion.FromToRotation(Vector3.up,plane)*Quaternion.Euler(0,Attitude.x,0)).eulerAngles;
                if(!InTransit) demand.y=Mathf.Clamp(Mathf.DeltaAngle(Attitude.y,rest.x)*3,-36,36);
                bankDemand=Mathf.Clamp(Mathf.DeltaAngle(Bank,rest.z)*3,-48,48);
            }
            Route.Guide(this,dt,!pilot || stick!=Vector2.zero || roll!=0 || axis!=0 || side!=0 || lift!=0,ref demand,ref bankDemand);
            Torque=Vector2.ClampMagnitude((demand-turnRate)/23,1);
            RollTorque=Mathf.Clamp((bankDemand-rollRate)/31,-1,1);
            float alpha=1-Mathf.Exp(-dt*4.8f);
            turnRate=Vector2.Lerp(turnRate,demand,alpha);
            rollRate=Mathf.Lerp(rollRate,bankDemand,alpha);
            if(mouseAim.sqrMagnitude>0) mouseAim=Vector2.MoveTowards(mouseAim,Vector2.zero,turnRate.magnitude*dt);
            var a=Attitude+turnRate*dt;
            Attitude=new(Mathf.DeltaAngle(0,a.x),Mathf.Clamp(a.y,-85,85));
            Bank=Mathf.DeltaAngle(0,Bank+rollRate*dt);
            Translation=Vector3.zero;
            // The lever sets persistent drive. W and S are momentary overrides.
            // An explicit hover holds station until the pilot moves the lever.
            float drive=EngineOn?Mathf.InverseLerp(.2f,1,Throttle):0;
            float forward=axis!=0?axis:Holding || Route.Assisting?0:drive;
            if(InOrbit)
            {
                if(Route.Active)
                {
                    var prior=Path;
                    Path=Route.Advance(Path,dt);
                    StopTurn(Route.Active || Path==prior?Route.Orientation:Quaternion.identity);
                    if(!Route.Active)
                    {
                        Throttle=.2f;
                        SwitchSound(false);
                    }
                }
                else if(lift<0 && EngineOn && Throttle>=.2f) HelmAction("Entry");
                else
                {
                    Translation=new(side,Mathf.Max(0,lift),forward);
                    var thrust=Rotation*Translation;
                    if(thrust.sqrMagnitude>.00001f && !Path.Thrust(thrust*(24*Throttle*dt*Warp)))
                    {
                        Throttle=.2f;
                        Warp=1;
                        Notify("BURN INHIBITED",1);
                    }
                    Path.Advance(dt*Warp);
                }
            }
            if(!InOrbit)
            {
                if(InTransit || !Hovering) manualEntry=false;
                if(manualEntry)
                {
                    if(lift>0 || Altitude<1250 || !EngineOn) manualEntry=false;
                    else lift=-1;
                }
                if(InTransit) forward=Mathf.InverseLerp(0,90,Local.Velocity.z);
                else if(axis==0 && Local.Lifting) forward=0;
                var input=new Vector3(side,lift,forward);
                if(Hovering && EngineOn) Translation=new(side,Mathf.Clamp01(.5f+.38f*lift)*(1-Mathf.InverseLerp(550,9800,Altitude)),forward);
                if(InTransit)
                {
                    if(Local.Guidance>0 && Local.Clearance>35) GearDown=false;
                    if(Local.Guidance<0 && Local.Clearance<85) GearDown=!Local.Offshore;
                }
                bool active=Hovering;
                bool limiting=Local.BurnInhibited;
                Local.Tick(this,input,dt,before);
                if(Local.BurnInhibited && !limiting) Notify("BURN INHIBITED");
                if(active && !Hovering)
                {
                    Holding=false;
                    Throttle=Mathf.Min(Throttle,.18f);
                }
                if(Hovering && !manualEntry && Local.Position.y>=ProximityFlight.OrbitHeight && Orbit.TryCapture(Local,out var captured))
                {
                    Path=captured;
                    Holding=false;
                    Throttle=EngineOn?.2f:0;
                    InOrbit=true;
                    Local.Insert();
                }
            }
            if(InOrbit) Route.Observe(Path,Attitude);
            else if(Altitude>2400) Route.Track(Latitude,SurfaceAngle,Altitude);
            if((oldHeight<Squall.AtmosphereTop)!=(Altitude<Squall.AtmosphereTop) && envelope)
                switches.PlayOneShot(envelope,Settings.ambience*.56f);
            Output=Mathf.MoveTowards(Output,EngineOn?.045f+.955f*Throttle:0,dt*1.2f);
            MixEngine(dt);
            if(Power.Live)
            {
                Power.Tick(dt*Warp,systems.LoadKW+(Route.Active?6400:0),EngineOn,Output,Translation.magnitude+Torque.magnitude+Mathf.Abs(roll));
                if(!Power.Live)
                {
                    EngineOn=false;
                    Throttle=0;
                    Warp=1;
                    systems.Apply();
                    foley.Stop();
                }
            }
        }

        void MixEngine(float dt)
        {
            // The crew still hear vibrations through the mounts in vacuum. An
            // external observer only hears the airborne part of the exhaust.
            float air=Mathf.Sqrt(Mathf.Clamp01(Squall.DensityAt(Altitude)));
            float transmission=Exterior ? air : Mathf.Lerp(.46f,1,air);
            float load=Output>0 ? .12f+.75f*Mathf.Sqrt(Output) : 0;
            float fade=1-Mathf.Exp(-12*dt);
            engines.volume=Mathf.Lerp(engines.volume,load*transmission*Settings.engine,fade);
            engines.pitch=.65f+Output*.78f;
            float cutoff=Mathf.Lerp(430+380*Output,Exterior?18500:12500,air);
            engineFilter.cutoffFrequency=Mathf.Lerp(engineFilter.cutoffFrequency,cutoff,fade);
            if(!EngineOn && Output==0 && engines.isPlaying) engines.Stop();
        }

        void UpdateView(float dt)
        {
            if(suitHelmet && suitHelmet.gameObject.activeSelf!=Exterior) suitHelmet.gameObject.SetActive(Exterior);
            bool visible=Exterior && Seat==Station.Helm;
            if(pilot && pilot.gameObject.activeSelf!=visible) pilot.gameObject.SetActive(visible);
            if(Exterior)
            {
                // Let the hull roll beneath the external observer. The camera
                // follows its long-term height without riding every crest.
                var level=Quaternion.Inverse(Local.SeaRotation);
                float heave=Afloat ? Local.Position.y-OceanWorld.Waterline(Latitude*OceanWorld.Radius,SurfaceAngle*OceanWorld.Radius) : 0;
                seaCameraOffset=Mathf.Lerp(seaCameraOffset,heave*.8f,1-Mathf.Exp(-6*dt));
                var center=level*(Vector3.up*(1-seaCameraOffset));
                var view=level*Quaternion.Euler(elevation,azimuth,0);
                Vector3 direction=view*Vector3.back;
                float distance=16;
                int count=Physics.RaycastNonAlloc(center,direction,viewHits,distance);
                for(int i=0;i<count;i++)
                {
                    var hit=viewHits[i];
                    if(hit.collider is MeshCollider) distance=Mathf.Min(distance,hit.distance-.18f);
                }
                distance=Mathf.Max(1.1f,distance);
                eyes.transform.SetPositionAndRotation(center+direction*distance,view);
            }
            else seaCameraOffset=0;
            if(!helmet) return;
            var change=Local.Velocity-previousVelocity;
            previousVelocity=Local.Velocity;
            springRate+=Vector2.ClampMagnitude(new Vector2(change.z,-change.x)*6,50);
            for(float left=dt;left>0;left-=1f/90)
            {
                float step=Mathf.Min(left,1f/90);
                springRate+=(-spring*205-springRate*5+new Vector2(95,51)*Output*Mathf.Sin(Time.time*16))*step;
                spring=Vector2.ClampMagnitude(spring+springRate*step,12);
            }
            var pivot=new Vector3(.349f,1.318f,3.397f);
            var turn=Quaternion.Euler(spring.x,0,spring.y);
            helmet.SetPositionAndRotation(pivot-turn*pivot,turn*helmet.parent.rotation*helmetBase);
        }

        void LifeSupport(float dt)
        {
            damage.AirCycle(dt,systems.IsOn("Ventilation"),DoorOpen,Altitude);
            bool supply = damage.Pressure>62 && systems.IsOn("Ventilation");
            Air = Mathf.Clamp(Air+dt*(Outside ? -.82f : supply ? 8 : damage.Pressure<32 ? -2.4f : -.54f),0,100);
            Recovery = Mathf.MoveTowards(Recovery,0,dt*.85f);
            if (!HasData) beacon.intensity = .45f + 1.65f*Mathf.Pow(Mathf.Max(0,Mathf.Sin(Time.time*4)),4);
            if (!Outside || Air>0 && transform.position.y > -6) return;
            if (!Logged)
            {
                HasData = false;
                beacon.enabled = true;
                sample.SetActive(true);
            }
            open = false;
            Recovery = 1;
            Air = 100;
            SetStation(Station.Walking);
            Notify("Emergency return    /    Suit reserves restored",5);
        }
    }
}
