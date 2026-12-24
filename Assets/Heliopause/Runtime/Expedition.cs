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
        Vector2 turnRate;
        public AudioClip boot, gravel, startup;
        public AudioSource foley, engines;
        public ProximityFlight Local { get; } = new();
        public bool Hovering => Local.Active;
        public bool Afloat => Local.Offshore && !Local.Active && !InOrbit;
        public float Altitude => InOrbit ? (float)Path.Altitude : Mathf.Max(0,Local.Position.y);
        public float VerticalSpeed => Local.Velocity.y;
        public float PilotSpeed => InOrbit ? (float)Path.Speed : Local.Velocity.magnitude;
        public PowerSupply Power { get; } = new();
        public float PowerPercent => Power.Percent;
        public float PowerDraw => Power.Draw;
        public bool GearDown {get;private set;}=true;
        public float Bank {get;private set;}
        public Quaternion Rotation => Quaternion.Euler(Attitude.y,Attitude.x,Bank);
        public readonly HelmPointer pointer=new();
        public bool Exterior {get;private set;}
        float azimuth, elevation;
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
        // Keep the two outboard displays within the pilot's view on 4:3
        // through ultrawide screens without losing the lower switch rails.
        float ViewAngle => Seat switch
        {
            Station.Helm => Mathf.Clamp(Camera.HorizontalToVerticalFieldOfView(104,eyes.aspect),71.5f,88),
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
        Transform leftArm,rightArm,leftLeg,rightLeg;
        enum Use { None, Hatch, Desk, Chair, Probe, Rise }
        Use focus;

        void Start()
        {
            motor = GetComponent<CharacterController>();
            closed = hatch.position;
            helmet=avionics.transform.Find("BobbleHelmet");
            if(helmet) helmetBase=helmet.localRotation;
            yaw = transform.eulerAngles.y;
            pitch = 5;
            if (suit)
            {
                leftArm = Joint("LeftArm",-.224f,1.343f);
                rightArm = Joint("RightArm",.224f,1.343f);
                leftLeg = Joint("LeftLeg",-.114f,.875f);
                rightLeg = Joint("RightLeg",.114f,.875f);
            }
            SetPaused(false);
        }

        Transform Joint(string part, float x, float y)
        {
            foreach (var mesh in suit.GetComponentsInChildren<MeshRenderer>())
            {
                if (!mesh.name.StartsWith(part)) continue;
                var pivot = new GameObject(part + " pivot").transform;
                pivot.SetParent(suit,false);
                pivot.localPosition = new Vector3(x,y,0);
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
            Paused = value;
            Time.timeScale = value ? 0 : 1;
            Cursor.lockState = value ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = value;
        }

        void OnDisable()
        {
            Time.timeScale = 1;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.escapeKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame) SetPaused(!Paused);
            if (Paused) return;
            if (Lost)
            {
                if(engines.isPlaying) engines.Stop();
                if (k.enterKey.wasPressedThisFrame)
                    UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.buildIndex);
                return;
            }
            float dt = Time.deltaTime;
            if(!Outside && k.vKey.wasPressedThisFrame)
            {
                pointer.Release();
                Exterior=!Exterior;
                azimuth=-27; elevation=14;
                if(!Exterior)
                    eyes.transform.localPosition=Seat switch
                    {
                        Station.Helm=>new(0,1.32f,0),
                        Station.Window=>new(0,1.21f,0),
                        _=>new(0,Height,.11f)
                    };
            }
            if (Mouse.current is Mouse mouse && (Seat!=Station.Helm || Exterior || !k.leftAltKey.isPressed && !pointer.Free))
            {
                if (mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
                float normal = ViewAngle;
                eyes.fieldOfView=Mathf.Lerp(eyes.fieldOfView,mouse.rightButton.isPressed?28:normal,1-Mathf.Exp(-16*dt));
                var look = mouse.delta.ReadValue() * (.092f * eyes.fieldOfView/normal);
                if(Exterior)
                {
                    azimuth+=look.x;
                    elevation=Mathf.Clamp(elevation-look.y,-75,80);
                }
                else
                {
                    yaw += look.x;
                    pitch = Mathf.Clamp(pitch-look.y,-84,85);
                }
            }
            if (!Exterior && Afloat && Seat!=Station.Walking &&
                (k.wKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame))
                SetStation(Station.Walking);
            if (Seat == Station.Walking)
            {
                if (!Exterior) Walk(k,dt);
            }
            else
            {
                var home = Seat == Station.Window ? 69 : 0;
                yaw = home + Mathf.Clamp(Mathf.DeltaAngle(home,yaw),-102,102);
            }
            transform.rotation = Quaternion.Euler(0,yaw,0);
            eyes.transform.localRotation = Quaternion.Euler(pitch,0,0);
            Focus();
            bool click=Mouse.current!=null && Mouse.current.leftButton.wasPressedThisFrame;
            Target=null;
            if (Seat==Station.Helm)
            {
                if(!Exterior) Target=pointer.Use(this,Mouse.current,k);
            }
            else if (!Outside && !Exterior)
            {
                click |= Seat==Station.Walking && k.eKey.wasPressedThisFrame;
                Target=joinery.PointAt(eyes.transform.position,eyes.transform.forward,click);
                var localSwitch=Target==null ? systems.Target(eyes.transform.position,eyes.transform.forward) : null;
                if (localSwitch!=null)
                {
                    if (click) systems.Toggle(localSwitch);
                    Target=localSwitch+"    "+(systems.IsOn(localSwitch)?"ON":"OFF");
                }
            }
            if (Seat==Station.Helm)
            {
                if (k.iKey.wasPressedThisFrame) HelmAction("Engine");
                float rate=(k.leftShiftKey.isPressed?1:0)-(k.leftCtrlKey.isPressed?1:0);
                if(EngineOn && rate!=0) SetThrottle(Throttle+rate*dt*.36f);
                if(k.lKey.wasPressedThisFrame) HelmAction("Gear");
                if(k.fKey.wasPressedThisFrame && !Hovering) SetStation(Station.Walking);
                if (k.rKey.wasPressedThisFrame) HelmAction("Orbit");
                if (k.oKey.wasPressedThisFrame) HelmAction("Ocean");
                if (k.hKey.wasPressedThisFrame) HelmAction("Hover");
                if (k.tKey.wasPressedThisFrame) HelmAction("Warp");
            }
            if (!Exterior && focus==Use.Hatch && damage.Integrity<100 && k.fKey.wasPressedThisFrame)
            {
                damage.Service();
                Notify("HULL RESTORED");
            }
            if (!Exterior && k.eKey.wasPressedThisFrame && Seat!=Station.Helm && !InTransit && (Seat!=Station.Walking || Target==null)) Interact();
            if (!Exterior && k.fKey.wasPressedThisFrame && Seat == Station.Window && HasData && !Logged)
            {
                Logged = true;
                Notify("Survey 01 archived    /    A second pulse repeats beneath the storm.",6);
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
        }

        public static Vector3 HatchTravel(float t) => Vector3.back * (1.146f * Mathf.SmoothStep(0,1,t));

        void Walk(Keyboard k, float dt)
        {
            var motion = new Vector3((k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0),0,
                                     (k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0)).normalized;
            var speed = Outside ? (k.leftShiftKey.isPressed ? 4.6f : 2.65f) : 1.76f;
            vertical = motor.isGrounded ? -3.5f : Mathf.Max(vertical-14*dt,-14);
            motor.Move((transform.TransformDirection(motion)*speed + Vector3.up*vertical)*dt);
            var moving = Mathf.Clamp01(new Vector2(motor.velocity.x,motor.velocity.z).magnitude / 1.6f);
            stride += dt * 4.2f * Mathf.Min(speed,3) * moving;
            eyes.transform.localPosition = new Vector3(0, Height + .003f*Mathf.Sin(2*stride)*moving,.11f);
            if (moving>.22f && motor.isGrounded && Time.time>=footstep)
            {
                footstep = Time.time + (speed>3?.315f:.48f);
                foley.PlayOneShot(Outside ? gravel : boot,.63f);
            }
            float swing = Mathf.Sin(stride)*moving;
            if (leftArm && rightArm && leftLeg && rightLeg)
            {
                leftArm.localRotation = rightLeg.localRotation = Quaternion.Euler(swing*15,0,0);
                rightArm.localRotation = leftLeg.localRotation = Quaternion.Euler(-swing*15,0,0);
            }
        }

        void Focus()
        {
            var p = transform.position;
            focus = Use.None;
            Prompt = "";
            if (InTransit || Hovering || Exterior) return;
            if (Seat != Station.Walking)
            {
                focus = Use.Rise;
                Prompt = Seat == Station.Window && HasData && !Logged ? "F   Analyze recording     E   Stand" : "E   Stand";
            }
            else if (Mathf.Abs(p.z+3.32f)<1.04f && p.x > -.34f && p.x < 4.75f && (!InOrbit && !Afloat || damage.Integrity<100))
            {
                focus = Use.Hatch;
                Prompt = InOrbit || Afloat ? "" : DoorOpen ? "E   Close hatch" : "E   Open hatch";
                if (damage.Integrity<100) Prompt+=(Prompt.Length>0?"      ":"")+"F   Repair hull";
            }
            else if (!Outside && p.z > .56f)
            {
                focus = Use.Chair;
                Prompt = "E   Take the helm";
            }
            else if (!Outside && p.z > -2.27f)
            {
                focus = Use.Desk;
                Prompt = "E   Sit by the window";
            }
            else if (Outside && !HasData && Vector3.Distance(p,probe.position)<2.15f)
            {
                focus = Use.Probe;
                Prompt = "E   Retrieve weather recording";
            }
        }

        void Interact()
        {
            switch (focus)
            {
                case Use.Hatch: ToggleHatch(); break;
                case Use.Desk: SetStation(Station.Window); break;
                case Use.Chair: SetStation(Station.Helm); break;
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
            if (InTransit) return;
            pointer.Release();
            Exterior=false;
            bool helm = next == Station.Helm;
            bool walking = next == Station.Walking;
            var feet = walking ? (Seat == Station.Helm ? new Vector3(0,.035f,1.19f) : new Vector3(0,.035f,-1.35f))
                               : (helm ? new Vector3(0,0,2.32f) : new Vector3(.37f,0,-1.59f));
            yaw = walking ? 180 : helm ? 0 : 63;
            pitch = walking ? 6 : helm ? 14 : 0;
            motor.enabled = false;
            transform.SetPositionAndRotation(feet, Quaternion.Euler(0,yaw,0));
            eyes.transform.localPosition = new Vector3(0,walking ? Height : helm ? 1.32f : 1.21f,walking?.11f:0);
            eyes.transform.localRotation = Quaternion.Euler(pitch,0,0);
            Seat = next;
            eyes.fieldOfView = ViewAngle;
            motor.enabled = walking;
            if (suit) suit.gameObject.SetActive(walking);
            vertical = 0;
            until=0;
            Focus();
        }

        public void SetThrottle(float value)
        {
            if (EngineOn && Seat==Station.Helm && float.IsFinite(value)) Throttle=Mathf.Clamp01(value);
        }

        public void HelmAction(string action)
        {
            if (Seat!=Station.Helm || Lost || !Power.Live) return;
            if (action=="Engine")
            {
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
            if (action=="Warp" && InOrbit) { Warp=Warp==1?30:1; return; }
            if (!EngineOn) { Notify("IGNITION REQUIRED"); return; }
            if (action=="Increase" || action=="Decrease")
            {
                SetThrottle(Throttle+(action=="Increase"?.01f:-.01f));
                return;
            }
            if (action=="Hover" && Hovering) { Local.Lift(0); return; }
            if (DoorOpen || !damage.CanSeal && !Hovering && !InOrbit) { Notify("SEAL REQUIRED"); return; }
            if (Throttle<.2f) { Notify("MINIMUM 20%"); return; }
            if (InOrbit && action is ("Orbit" or "Ocean"))
            {
                Local.Descend(Altitude,action=="Ocean");
                InOrbit=false;
                Warp=1;
            }
            else if(!InOrbit && action is ("Hover" or "Orbit")) Local.Lift(action=="Orbit"?1:0);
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
            bool control=pilot && EngineOn && (InOrbit || Hovering);
            var stick=control ? new Vector2((k.rightArrowKey.isPressed?1:0)-(k.leftArrowKey.isPressed?1:0),
                    (k.downArrowKey.isPressed?1:0)-(k.upArrowKey.isPressed?1:0)) : Vector2.zero;
            float roll=control?(k.qKey.isPressed?1:0)-(k.eKey.isPressed?1:0):0;
            Torque=Vector2.ClampMagnitude(stick-turnRate/36,1);
            turnRate+=Torque*Mathf.Min(36,78*dt);
            var a=Attitude+turnRate*dt;
            if(!InOrbit && (Local.Guidance!=0 || !Hovering || Local.Clearance<3) && stick==Vector2.zero && roll==0)
            {
                a.y=Mathf.MoveTowards(a.y,0,38*dt);
                Bank=Mathf.MoveTowards(Bank,0,45*dt);
            }
            else Bank=Mathf.DeltaAngle(0,Bank+roll*dt*45);
            Attitude=new(Mathf.DeltaAngle(0,a.x),Mathf.Clamp(a.y,-85,85));
            Translation=Vector3.zero;
            float axis=control?(k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0):0;
            if(InOrbit)
            {
                if(lift<0 && EngineOn && Throttle>=.2f) HelmAction("Orbit");
                else
                {
                    if(axis!=0 && !Path.Burn(axis*dt*24*Throttle*Mathf.Cos(Attitude.x*Mathf.Deg2Rad),Attitude.y*Mathf.Deg2Rad))
                        Notify("BURN INHIBITED",1);
                    Path.Advance(dt*Warp);
                }
            }
            if(!InOrbit)
            {
                float side=control?(k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0):0;
                var input=new Vector3(side,lift,axis);
                if(Hovering && EngineOn) Translation=new(side,Mathf.Clamp01(.5f+.38f*lift),axis);
                bool active=Hovering;
                Local.Tick(this,input,dt);
                if(active && !Hovering) Throttle=Mathf.Min(Throttle,.18f);
                if(Hovering && Local.Velocity.y>0 && Local.Position.y>=ProximityFlight.OrbitHeight)
                {
                    Local.Insert();
                    InOrbit=true;
                    Path=new Orbit();
                }
            }
            Output=Mathf.MoveTowards(Output,EngineOn?.045f+.955f*Throttle:0,dt*1.2f);
            engines.volume=Output>0?.12f+.75f*Mathf.Sqrt(Output):0;
            engines.pitch=.65f+Output*.78f;
            if(!EngineOn && Output==0 && engines.isPlaying) engines.Stop();
            if(Power.Live)
            {
                Power.Tick(dt*Warp,systems.LoadKW,EngineOn,Output,Translation.magnitude+Torque.magnitude+Mathf.Abs(roll));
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

        void UpdateView(float dt)
        {
            bool visible=Exterior && Seat==Station.Helm;
            if(pilot && pilot.gameObject.activeSelf!=visible) pilot.gameObject.SetActive(visible);
            if(Exterior)
            {
                Vector3 center=Vector3.up;
                var view=Quaternion.Euler(elevation,azimuth,0);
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
            var pivot=new Vector3(.168f,1.220f,3.294f);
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
