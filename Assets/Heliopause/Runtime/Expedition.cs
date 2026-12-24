using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class Expedition : MonoBehaviour
    {
        public Camera eyes;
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
        public bool InTransit => flight > 0 && flight < 1;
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
            eyes.transform.localRotation = Quaternion.Euler(pitch,0,0);
            Focus();
            if (k.eKey.wasPressedThisFrame && !InTransit) Interact();
            if (k.lKey.wasPressedThisFrame && !Outside) weather.ToggleLamp();
            if (k.rKey.wasPressedThisFrame && Seat == Station.Helm && !InTransit) Transfer();
            if (k.fKey.wasPressedThisFrame && Seat == Station.Window && HasData && !Logged)
            {
                Logged = true;
                Notify("Survey 01 archived    /    A second pulse repeats beneath the storm.",6);
            }
            if (open)
            {
                hatchTimer += dt;
                float x = transform.position.x;
                bool crossed = boarding ? x < 1.1f : x > 2.8f;
                if (crossed || (hatchTimer>7 && Mathf.Abs(x-1.84f)>.52f)) ToggleHatch();
            }
            slide = Mathf.MoveTowards(slide,open ? 1 : 0,dt*1.15f);
            hatch.position = closed - Vector3.forward * (1.29f * Mathf.SmoothStep(0,1,slide));
            seal.enabled = slide < .96f;
            Flight(k,dt);
            LifeSupport(dt);
            weather.Simulate(flight,!Outside && !DoorOpen,Path.Angle,dt);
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
            if (InTransit) return;
            if (Seat != Station.Walking)
            {
                focus = Use.Rise;
                Prompt = Seat == Station.Window && HasData && !Logged ? "F   Analyze recording     E   Stand" : "E   Stand";
            }
            else if (Mathf.Abs(p.z+3.32f)<1.04f && p.x > -.34f && p.x < 4.75f && !InOrbit)
            {
                focus = Use.Hatch;
                Prompt = DoorOpen ? "E   Seal hatch" : "E   Open hatch";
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
            if (flight > 0 || ascending) return;
            if (open && Mathf.Abs(transform.position.x-1.84f)<.48f)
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
            pitch = walking ? 6 : helm ? 4 : 0;
            motor.enabled = false;
            transform.SetPositionAndRotation(feet, Quaternion.Euler(0,yaw,0));
            eyes.transform.localPosition = new Vector3(0,walking ? Height : helm ? 1.32f : 1.21f,walking?.11f:0);
            eyes.transform.localRotation = Quaternion.Euler(pitch,0,0);
            eyes.fieldOfView = walking ? 64 : helm ? 62 : 66;
            motor.enabled = walking;
            if (suit) suit.gameObject.SetActive(walking);
            vertical = 0;
            Seat = next;
            Notify(next == Station.Window ? "E   Stand       L   Reading light" : "",2);
            Focus();
        }

        void Transfer()
        {
            if (DoorOpen) { Notify("Seal the hatch before departure."); return; }
            ascending = !InOrbit;
            Warp = 1;
            if (ascending) Path = new Orbit();
            Notify(ascending ? "Ascent sequence engaged" : "Returning to the basalt shelf");
        }

        void Flight(Keyboard k, float dt)
        {
            flight = Mathf.MoveTowards(flight,ascending?1:0,dt/10);
            if (!InOrbit) return;
            if (Seat == Station.Helm)
            {
                if (k.tKey.wasPressedThisFrame) Warp = Warp == 1 ? 30 : 1;
                float burn = (k.wKey.isPressed ? 1:0) - (k.sKey.isPressed ? 1:0);
                if (burn != 0 && !Path.Burn(burn*dt*14)) Notify("Burn inhibited    /    Outside safe orbit",1);
            }
            Path.Advance(dt*Warp);
        }

        void LifeSupport(float dt)
        {
            Air = Mathf.Clamp(Air+dt*(Outside ? -.82f : 8),0,100);
            Recovery = Mathf.MoveTowards(Recovery,0,dt*.85f);
            if (!HasData) beacon.intensity = .45f + 1.65f*Mathf.Pow(Mathf.Max(0,Mathf.Sin(Time.time*4)),4);
            if (Air>0 && transform.position.y > -6) return;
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
