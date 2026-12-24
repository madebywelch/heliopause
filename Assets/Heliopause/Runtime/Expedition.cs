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
        public AudioClip boot, gravel, burn, startup;
        public AudioSource foley, engines;
        public ProximityFlight Local { get; } = new();
        public bool Hovering => Local.Active;
        public bool Afloat => ocean && flight==0;
        public float Altitude => Hovering ? Local.Position.y : InOrbit ? (float)Path.Altitude : flight*flight*480;
        public float PilotSpeed => Hovering ? Local.Velocity.magnitude : InOrbit ? (float)Path.Speed : weather.Airflow.Velocity.magnitude;
        public bool EngineOn { get; private set; }
        public float Throttle { get; private set; }
        public float Output { get; private set; }
        public bool WaterSite => ocean;
        public string Target { get; private set; }
        public bool Lost => damage.Integrity<=0;
        bool ocean;
        float footstep, strain;
        string localSwitch;

        public Weather weather;
        public Transform hatch, suit, probe;
        public Collider seal;
        public Light beacon;
        public GameObject sample;
        public enum Station { Walking, Window, Helm }
        public Station Seat { get; private set; }
        public float Air { get; private set; } = 100;
        public bool Paused { get; private set; }
        public bool Outside => transform.position.x > 1.78f || Mathf.Abs(transform.position.x)>1.9f ||
                               transform.position.z < -4.6f || transform.position.z > 4 || transform.position.y < -.3f;
        public bool InOrbit => flight == 1;
        public bool InTransit => flight > 0 && flight < 1 || Local.Returning;
        public bool DoorOpen => open || slide > 0;
        public bool HasData { get; private set; }
        public bool Logged { get; private set; }
        public string Prompt { get; private set; }
        public string Message => Time.time < until ? notice : "";
        public Orbit Path { get; private set; } = new();
        public int Warp { get; private set; } = 1;
        public float Progress => flight;
        public bool Departing => ascending;
        public bool Quiet => Seat == Station.Window && Time.time > until;
        public float Recovery { get; private set; }
        const float Height = 1.62f;
        CharacterController motor;
        Vector3 closed;
        float yaw, pitch, vertical, slide, flight, stride, until;
        bool open, ascending, boarding;
        float hatchTimer;
        string notice;
        Transform leftArm,rightArm,leftLeg,rightLeg;
        enum Use { None, Hatch, Desk, Chair, Probe, Rise }
        Use focus;

        void Start()
        {
            motor = GetComponent<CharacterController>();
            closed = hatch.position;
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
            Notify("W A S D   Move       Mouse   Look       Tab   Controls",7);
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
                if (k.enterKey.wasPressedThisFrame)
                    UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.buildIndex);
                return;
            }
            float dt = Time.deltaTime;
            if (Mouse.current is Mouse mouse)
            {
                if (mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
                var look = mouse.delta.ReadValue() * .092f;
                yaw += look.x;
                pitch = Mathf.Clamp(pitch-look.y,-84,85);
            }
            if (Seat == Station.Walking) Walk(k,dt);
            else
            {
                var home = Seat == Station.Window ? 69 : 0;
                yaw = home + Mathf.Clamp(Mathf.DeltaAngle(home,yaw),-102,102);
            }
            transform.rotation = Quaternion.Euler(0,yaw,0);
            float vibration = Outside ? 0 : Output*(.11f + (Hovering?.2f:0)) + 2.5f*damage.Shock;
            eyes.transform.localRotation = Quaternion.Euler(pitch+Mathf.Sin(Time.time*51)*vibration,0,Mathf.Sin(Time.time*73)*vibration);
            Focus();
            bool click=Mouse.current!=null && Mouse.current.leftButton.wasPressedThisFrame;
            Target=null;
            if (Seat==Station.Helm) Target=avionics.PointAt(eyes.transform.position,eyes.transform.forward,click);
            else if (!Outside)
            {
                localSwitch=systems.Target(eyes.transform.position,eyes.transform.forward);
                if (localSwitch!=null)
                {
                    if (click) systems.Toggle(localSwitch);
                    Target=localSwitch+"    "+(systems.IsOn(localSwitch)?"ON":"OFF");
                }
            }
            if (Seat==Station.Helm)
            {
                if (k.iKey.wasPressedThisFrame) HelmAction("Engine");
                if (k.equalsKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame) HelmAction("Increase");
                if (k.minusKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame) HelmAction("Decrease");
                if (k.rKey.wasPressedThisFrame) HelmAction("Orbit");
                if (k.oKey.wasPressedThisFrame) HelmAction("Ocean");
                if (k.hKey.wasPressedThisFrame) HelmAction("Hover");
                if (k.tKey.wasPressedThisFrame) HelmAction("Warp");
            }
            if (focus==Use.Hatch && damage.Integrity<100 && k.fKey.wasPressedThisFrame)
            {
                damage.Service();
                Notify("Pressure test passed. Hull restored.");
            }
            if (k.eKey.wasPressedThisFrame && !InTransit) Interact();
            if (k.fKey.wasPressedThisFrame && Seat == Station.Window && HasData && !Logged)
            {
                Logged = true;
                Notify("Survey 01 archived    /    A second pulse repeats beneath the storm.",6);
            }
            if (open)
            {
                hatchTimer += dt;
                float x = transform.position.x;
                bool crossed = boarding ? x < 1.1f : x > 3.21f;
                if (crossed || (hatchTimer>7 && (x<1.1f || x>3.21f))) ToggleHatch();
            }
            slide = Mathf.MoveTowards(slide,open ? 1 : 0,dt*.85f);
            hatch.position = closed + HatchTravel(slide);
            seal.enabled = slide < .98f;
            Flight(k,dt);
            LifeSupport(dt);
            weather.Simulate(this,dt);
        }

        public static Vector3 HatchTravel(float t)
        {
            // The inboard latch has to clear the surround before the carriage runs aft.
            float lift = Mathf.SmoothStep(0,.59f,Mathf.InverseLerp(0,.37f,t));
            float aft = Mathf.SmoothStep(0,1.29f,Mathf.InverseLerp(.37f,1,t));
            return new Vector3(lift,0,-aft);
        }

        void Walk(Keyboard k, float dt)
        {
            var motion = new Vector3((k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0),0,
                                     (k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0)).normalized;
            var speed = Outside ? (k.leftShiftKey.isPressed ? 4.6f : 2.65f) : 1.76f;
            vertical = motor.isGrounded ? -3.5f : Mathf.Max(vertical-14*dt,-14);
            motor.Move((transform.TransformDirection(motion)*speed + Vector3.up*vertical)*dt);
            var moving = Mathf.Clamp01(new Vector2(motor.velocity.x,motor.velocity.z).magnitude / 1.6f);
            stride += dt * 4.2f * Mathf.Min(speed,3) * moving;
            eyes.transform.localPosition = new Vector3(0, Height + .014f*Mathf.Sin(2*stride)*moving,.11f);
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
            if (InTransit || Hovering) return;
            if (Seat != Station.Walking)
            {
                focus = Use.Rise;
                Prompt = Seat == Station.Window && HasData && !Logged ? "F   Analyze recording     E   Stand" : "E   Stand";
            }
            else if (Mathf.Abs(p.z+3.32f)<1.04f && p.x > -.34f && p.x < 4.75f && !InOrbit && !Afloat)
            {
                focus = Use.Hatch;
                Prompt = DoorOpen ? "E   Close hatch" : "E   Open hatch";
                if (damage.Integrity<100) Prompt+="      F   Repair hull";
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
            if (flight > 0 || ascending || ocean || Hovering) return;
            if (transform.position.x>1.24f && transform.position.x<3.02f)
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
            bool helm = next == Station.Helm;
            bool walking = next == Station.Walking;
            var feet = walking ? (Seat == Station.Helm ? new Vector3(0,.035f,1.19f) : new Vector3(0,.035f,-1.35f))
                               : (helm ? new Vector3(0,0,2.32f) : new Vector3(.37f,0,-1.59f));
            yaw = walking ? 180 : helm ? 0 : 63;
            pitch = walking ? 6 : helm ? 8 : 0;
            motor.enabled = false;
            transform.SetPositionAndRotation(feet, Quaternion.Euler(0,yaw,0));
            eyes.transform.localPosition = new Vector3(0,walking ? Height : helm ? 1.32f : 1.21f,walking?.11f:0);
            eyes.transform.localRotation = Quaternion.Euler(pitch,0,0);
            eyes.fieldOfView = walking ? 64 : helm ? 62 : 66;
            motor.enabled = walking;
            if (suit) suit.gameObject.SetActive(walking);
            vertical = 0;
            Seat = next;
            Notify(next == Station.Window ? "E   Stand       Click a fixture to operate it" : "",2);
            Focus();
        }

        public void HelmAction(string action)
        {
            if (Seat!=Station.Helm || Lost) return;
            if (action=="Engine")
            {
                EngineOn=!EngineOn;
                Throttle=0;
                if (EngineOn) foley.PlayOneShot(startup,.85f);
                Notify(EngineOn?"Ignition    /    Throttle at idle":"Engine cutoff",1.5f);
                return;
            }
            if (action=="Warp" && InOrbit) { Warp=Warp==1?30:1; return; }
            if (!EngineOn) { Notify("I   Start engines"); return; }
            if (action=="Increase" || action=="Decrease")
            {
                Throttle=Mathf.Clamp(Mathf.Round(Throttle*10)+(action=="Increase"?1:-1),0,10)/10;
                if (!InOrbit && !Hovering && !InTransit && Throttle>=.5f)
                    Notify("Ground limit 50%    /    Excess thrust will lift the ship",2);
                return;
            }
            if (InTransit) return;
            if (action=="Hover" && Hovering) { Local.Toggle(); return; }
            if (Hovering) { Notify("H   Return to the landing site first"); return; }
            if (DoorOpen || !damage.CanSeal) { Notify("Secure the hatch and repair seal faults before flight."); return; }
            if (Throttle<.3f) { Notify("Increase throttle to at least 30% for departure."); return; }
            if (action=="Hover")
            {
                if (InOrbit || ocean) { Notify("Low flight is available at the basalt shelf."); return; }
                Local.Toggle();
                return;
            }
            if (action!="Ocean" && action!="Orbit") return;
            if (InOrbit) ocean = action=="Ocean";
            else if (action=="Ocean" && !ocean) { Notify("R   Enter orbit before selecting the ocean landing site."); return; }
            ascending=!InOrbit;
            Warp=1;
            if (ascending) Path=new Orbit();
            foley.PlayOneShot(burn,.76f);
            Notify(ascending?"Ascent sequence engaged":ocean?"Descending to open water":"Descending to the basalt shelf");
        }

        void Flight(Keyboard k, float dt)
        {
            Output=Mathf.MoveTowards(Output,EngineOn?.045f+.955f*Throttle:0,dt*1.1f);
            engines.volume=Output*.55f;
            engines.pitch=.72f+Output*.76f;
            if (!Hovering && !Afloat && !InTransit && flight==0 && !ascending && !DoorOpen && Throttle>.50f)
            {
                strain+=dt*(Throttle-.5f)*6;
                if (strain>1 && damage.CanSeal && Seat==Station.Helm)
                {
                    Local.Toggle();
                    Notify("Uncommanded liftoff    /    H   Return to pad");
                }
            }
            else strain=0;
            if (Hovering)
            {
                Vector3 input=new((k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0),
                    (k.spaceKey.isPressed?1:0)-(k.leftCtrlKey.isPressed?1:0),
                    (k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0));
                Local.Tick(input,weather.Airflow.Wind,damage,dt,Throttle);
                if (!Hovering) Throttle=Mathf.Min(Throttle,.3f);
                return;
            }
            if (flight>0 && flight<1 && !EngineOn) ascending=false;
            float last=flight;
            flight=Mathf.MoveTowards(flight,ascending?1:0,dt*(.082f+Output*.064f));
            if (flight==0 && last>0)
            {
                if (!EngineOn) damage.Strike(new(0,-.34f,4.4f),Vector3.up,9);
                Throttle=Mathf.Min(Throttle,.3f);
            }
            if (!InOrbit) return;
            if (Seat==Station.Helm && EngineOn)
            {
                float burnAxis=(k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0);
                if (burnAxis!=0 && !Path.Burn(burnAxis*dt*24*Throttle)) Notify("Burn inhibited    /    Outside safe orbit",1);
            }
            Path.Advance(dt*Warp);
        }

        void LifeSupport(float dt)
        {
            bool supply = damage.CanSeal && systems.IsOn("Ventilation");
            Air = Mathf.Clamp(Air+dt*(Outside ? -.82f : supply ? 8 : -.54f),0,100);
            Recovery = Mathf.MoveTowards(Recovery,0,dt*.85f);
            if (!HasData) beacon.intensity = .45f + 1.65f*Mathf.Pow(Mathf.Max(0,Mathf.Sin(Time.time*4)),4);
            if (Air>0 && transform.position.y > -6) return;
            if (!Logged)
            {
                HasData = false;
                beacon.enabled = true;
                sample.SetActive(true);
            }
            if (!damage.CanSeal || !systems.IsOn("Ventilation"))
            {
                damage.Strike(new Vector3(0,.74f,6.8f),Vector3.back,12);
                Notify("Life support failure");
                if (Hovering || InTransit) { Air=15; return; }
            }
            open = false;
            Recovery = 1;
            Air = 100;
            SetStation(Station.Walking);
            Notify("Emergency return    /    Suit reserves restored",5);
        }
    }
}
