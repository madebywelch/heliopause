using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    [DefaultExecutionOrder(-500)]
    [RequireComponent(typeof(CharacterController))]
    public sealed partial class Expedition : MonoBehaviour
    {
        public Camera eyes;
        public HullDamage damage;
        public CabinSystems systems;
        public Avionics avionics;
        public Joinery joinery;
        public Vector3 FlightInput { get; private set; }
        public TerrainWarning Warning { get; private set; }
        public Vector3 Translation { get; private set; }
        public Vector2 Attitude { get; private set; }
        public Vector2 Torque { get; private set; }
        Vector2 turnRate,mouseAim;
        float rollRate, standing;
        Vector3 seatedEye;
        Quaternion seatedLook;
        public float RollTorque {get; private set;}
        public float RollCommand {get; private set;}
        public FlightSettings Settings {get;set;}=new();
        public AudioSource switches;
        public AudioClip envelope, splash;
        public VesselAudio sounds;
        public Berth Bunk {get;private set;}
        public DebrisField Debris {get;}=new();
        public Engineering Bay {get; private set;}
        public SolarLight Sun {get;private set;}
        public double Latitude => InOrbit?Path.Latitude:Local.Latitude;
        public Transfer Route {get; private set;}=new();
        public bool Holding {get;private set;}
        public bool Leveling {get; private set;}
        public HeldTools Tools {get;private set;}
        public StormExposure Exposure {get;}=new();
        public Footing Feet {get; private set;}
        public FaunaField Fauna {get; private set;}
        public BoardingSteps steps;
        public double SurfaceAngle => InOrbit?Path.Angle:Local.Longitude;
        public bool ChangingSeat => standing>0 || Bunk?.Moving==true;
        public void SwitchSound(bool engaged)
        {
            if(sounds) sounds.Panel(engaged,Seat!=Station.Helm);
        }
        public AudioClip boot, gravel;
        public AudioSource foley, engines, starter;
        public float EngineSpool {get; private set;}
        public bool DriveReady => EngineOn && EngineSpool>=1;
        public bool Starting => EngineOn && !DriveReady;
        public float StartRemaining => DriveResponse.StartSeconds*(1-EngineSpool);
        AudioLowPassFilter engineFilter;
        public ProximityFlight Local { get; private set; } = new();
        public bool Hovering => Local.Active;
        public bool Afloat => Local.Offshore && !Local.Active && !InOrbit;
        public float Altitude => InOrbit ? (float)Path.Altitude : Mathf.Max(0,Local.Position.y);
        public float VerticalSpeed => InOrbit ? Path.LocalVelocity.y : Local.Velocity.y;
        public float PilotSpeed => InOrbit ? (float)Path.Speed : Local.Velocity.magnitude;
        public PowerSupply Power { get; private set; } = new();
        public float PowerPercent => Power.Percent;
        public float PowerDraw => Power.Draw;
        public bool GearDown {get;private set;}=true;
        // Use a lower limit for a new deployment so a small speed change
        // near the automatic stow point cannot immediately reverse the motors.
        public const float GearStowSpeed=90, GearDeploySpeed=70;
        public bool GearTooFast => PilotSpeed>GearDeploySpeed;
        public bool GearBlocked => !InOrbit && !Afloat && Local.Clearance<(GearDown?1.8f:.45f);
        public float Bank {get;private set;}
        public Quaternion Rotation => Quaternion.Euler(Attitude.y,Attitude.x,Bank)*Local.SeaRotation;
        public readonly HelmPointer pointer=new();
        public bool Exterior {get;private set;}
        float azimuth, elevation, seaCameraOffset;
        Quaternion observerFrame=Quaternion.identity;
        bool followImpact;
        RaycastHit[] viewHits=new RaycastHit[24];
        Transform helmet;
        Quaternion helmetBase;
        Vector2 spring, springRate;
        Vector3 previousVelocity;
        public bool EngineOn { get; private set; }
        public float Throttle { get; private set; }
        public float Output { get; private set; }
        public bool WaterSite => Local.Offshore;
        public string Target { get; private set; }
        // Structural failure cuts propulsion. Only an opening vents the cabin.
        // The crew can still watch the wreck settle and attempt a repair.
        public bool Lost => damage.Debris || OnSuit && suitSeconds<=0;
        float strain;

        public Weather weather;
        public Transform hatch, suit, pilot;
        public Collider seal;
        public enum Station { Walking, Window, Helm, Berth }
        public Station Seat { get; private set; }
        static Vector3 HelmEye => Kestrel.Active?KestrelHelm.Eye:new(0,1.36f,.055f);
        static float HelmPitch => Kestrel.Active?KestrelHelm.Pitch:.6f;
        float ViewAngle => Seat switch
        {
            Station.Helm => Mathf.Clamp(Camera.HorizontalToVerticalFieldOfView(72,eyes.aspect),52,87),
            Station.Window => 66,
            _ => 64
        };
        const double SuitCapacity=600, RefillTime=60, CabinEndurance=600;
        const float MinimumAir=75;
        double suitSeconds=SuitCapacity, cabinOxygen=100;
        public float Air => (float)(100*suitSeconds/SuitCapacity);
        public float SuitSeconds => (float)suitSeconds;
        public float CabinOxygen => (float)cabinOxygen;
        public bool OnSuit { get; private set; }
        internal bool RefillingSuit { get; private set; }
        public bool Paused { get; private set; }
        public bool Outside => Engineering.Outside(transform.position);
        public bool InOrbit {get;private set;}
        public bool DoorOpen => open || slide > 0;
        public float HatchAperture => Mathf.SmoothStep(0,1,slide);
        public string Prompt { get; private set; }
        public string Message => Time.time < until ? notice : "";
        public Orbit Path { get; private set; } = new();
        public int Warp { get; private set; } = 1;
        public float Progress => Mathf.Clamp01(Altitude/ProximityFlight.OrbitHeight);
        public float Recovery { get; private set; }
        const float Height = 1.62f;
        CharacterController motor;
        Vector3 closed;
        float yaw, pitch, slide, until;
        bool open, boarding;
        float hatchTimer;
        string notice;
        Transform suitHelmet;
        PilotSeat pilotSeat;
        Vector3 windowSeat=KestrelLounge.Aft;
        float WindowYaw => Model ? -90 : 69;
        enum Use { None, Freight, Hatch, Desk, Chair, Berth, Rise, Isolator, BayDoor, ReactorPower, ReactorBoost }
        Use focus;

        void Start()
        {
            OceanWorld.World=0;
            ImpactField.Reset();
            BinarySystem.Reset();
            // Use the same landing for the title camera and the new session.
            // An explicit seed reproduces a flight without changing the planet.
            var key=System.Environment.GetEnvironmentVariable("HELIOPAUSE_SITE_SEED");
            if(!uint.TryParse(key,out uint seed))
                seed=Application.isBatchMode?1u:unchecked((uint)System.Guid.NewGuid().GetHashCode());
            bool preview=nextSite.HasValue;
            seed=nextSite??seed;
            nextSite=null;
            siteSeed=seed;
            var site=LandingSite.Find(seed);
            Local.Park(site);
            StopTurn(site.Pose);
            Debug.Log(System.FormattableString.Invariant($"Vesper landing seed {seed} at {site.East:F2}, {site.North:F2} m"));
            Sun=SolarSystem.Observe(this);
            Settings=FlightSettings.Read();
            Manifest.ReadBalance(false);
            engineFilter=engines.GetComponent<AudioLowPassFilter>();
            Settings.ApplyVolume();
            motor = GetComponent<CharacterController>();
            closed = hatch.position;
            helmet=Model?null:avionics.transform.Find("BobbleHelmet");
            if(helmet) helmetBase=helmet.localRotation;
            yaw = transform.eulerAngles.y;
            pitch = 5;
            Crew=new CrewSession(this);
            Feet=new Footing(this,motor);
            if(Model && suit) pilotSeat=PilotSeat.Install(this);
            if(Model)
            {
                Power=new(new Reactor());
                Interior=new KestrelInterior(this,Model);
            }
            VesselLights=new VesselLighting(this);
            Bunk=new Berth(this,motor);
            Bay=new Engineering(this);
            Warning=new TerrainWarning(this);
            Fauna=new FaunaField(this);
            Marine=new MarineField(this);
            CameraResponse.Install(this);
            if(!Model) ShipDetail.Install(this);
            Tools=new HeldTools(this);
            suitHelmet=suit ? suit.Find("SuitHelmet") : null;
            if(Application.isEditor && Application.isBatchMode && !preview)
            {
                weather.Airflow.StartAt(true,Latitude,SurfaceAngle);
                SetPaused(false);
            }
            else ShowDeparture();
        }

        public bool StormDeparture { get; private set; }
        public bool AtTitle { get; private set; }
        public bool TitleSettings { get; set; }
        Vector3 cabinEye;
        Quaternion cabinLook;
        float cabinFov;
        bool reducingLast, belowLift;
        float liftStopUntil;
        public bool AtLiftStop => Hovering && EngineOn && Throttle==.2f && Time.unscaledTime<liftStopUntil;

        public void OpenTitle()
        {
            if(AtTitle) return;
            cabinEye=eyes.transform.localPosition;
            cabinLook=eyes.transform.localRotation;
            cabinFov=eyes.fieldOfView;
            Pack.Hide();
            AtTitle=true;
            weather.DebugPanel.Clear();
            SetPaused(true);
            if(suit) suit.gameObject.SetActive(false);
            if(pilot) pilot.gameObject.SetActive(false);
            var rain=weather.shower.main;
            rain.useUnscaledTime=true;
            SelectDeparture(false);
            Preview(0);
        }

        public void SelectDeparture(bool storm)
        {
            if(!AtTitle) return;
            StormDeparture=storm;
            weather.StormSound.Stop();
            weather.shower.Clear();
            weather.Airflow.StartAt(storm,Latitude,SurfaceAngle);
        }

        // Keep the landing site live behind the menu without advancing
        // flight, consuming power or trapping the pointer in the Game view.
        void Preview(float dt)
        {
            // Keep the approach side visible, with the
            // ship clear of the title even when the wind shifts.
            var eye=Model ? new Vector3(15.1f,7.65f,27.6f) : Quaternion.Euler(0,202,0)*new Vector3(0,3.85f,-18.9f);
            var rotation=Quaternion.LookRotation(new Vector3(0,Model?2.6f:4.25f,0)-eye);
            float fov=Mathf.Clamp(Camera.HorizontalToVerticalFieldOfView(78,eyes.aspect),48,93);
            float shift=Mathf.Atan((Sounder.Active?.30f:.35f)*eyes.aspect*Mathf.Tan(.5f*fov*Mathf.Deg2Rad))*Mathf.Rad2Deg;
            eyes.fieldOfView=fov;
            eyes.transform.SetPositionAndRotation(eye,rotation*Quaternion.Euler(0,-shift,0));
            weather.Simulate(this,Mathf.Min(dt,.05f));
        }

        public void BeginSession()
        {
            if(!AtTitle) return;
            // Time spent reading the controls cannot consume a break in the storm.
            SelectDeparture(StormDeparture);
            AtTitle=TitleSettings=false;
            Pack.Reset();
            eyes.transform.SetLocalPositionAndRotation(cabinEye,cabinLook);
            eyes.fieldOfView=cabinFov;
            var rain=weather.shower.main;
            rain.useUnscaledTime=false;
            if(suit) suit.gameObject.SetActive(true);
            SetPaused(false);
        }

        void Notify(string text, float duration=3)
        {
            until = Time.time + duration;
            notice = text;
        }

        public void SetPaused(bool value)
        {
            pointer.Release();
            if(value) { weather.DebugPanel.Close(this); Map.Close(); }
            if(AtTitle && !value) { TitleSettings=false; return; }
            if(Paused && !value && !Pack.Open && !Application.isBatchMode) Settings.Save();
            if(!value) Pack.Hide();
            AudioListener.pause=value;
            mouseAim=Vector2.zero;
            Paused = value;
            Time.timeScale = value && Crew?.Active!=true ? 0 : 1;
            Cursor.lockState = value ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = value;
        }

        void LateUpdate()
        {
            Crew?.Present(Time.unscaledDeltaTime);
            Tools?.Tick(Time.deltaTime);
            Debris.Draw(this);
        }

        void OnDestroy()
        {
            if(Model) KestrelHelm.Unmount();
            Inspection.Dispose();
            Depot.Dispose();
            Rack.Dispose();
            Guidance.Dispose();
            Map.Dispose();
            Marine?.Dispose();
            Crew?.Dispose();
            Tools?.Dispose();
            pilotSeat?.Dispose();
            Fauna?.Dispose();
            Bay?.Dispose();
            Debris.Dispose();
        }

        void OnDisable()
        {
            Journey.Save(this);
            Pack.Hide();
            AudioListener.pause=false;
            Time.timeScale = 1;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void Update()
        {
            var k = Keyboard.current;
            if(k?.f2Key.wasPressedThisFrame==true || Lost) Map.Close();
            Survey(k?.oKey.isPressed==true && k.mKey.wasPressedThisFrame==false &&
                !k.escapeKey.wasPressedThisFrame && !k.f2Key.wasPressedThisFrame &&
                !k.tabKey.wasPressedThisFrame && !k.fKey.wasPressedThisFrame);
            bool weatherInput=weather.DebugPanel.Input(this,k);
            if(CrewInput(k))
            {
                if(AtTitle) Preview(Time.unscaledDeltaTime);
                else if(!Lost) Simulate(null,Time.deltaTime);
                return;
            }
            if(AtTitle)
            {
                Preview(Time.unscaledDeltaTime);
                if(k!=null) GetComponent<Instruments>()?.TitleInput(k);
                return;
            }
            if (k == null)
            {
                if(Crew.Active && !Lost) Simulate(null,Time.deltaTime);
                return;
            }
            if(Map.Handle(this,k))
            {
                if(!Lost) Simulate(null,Time.deltaTime);
                return;
            }
            if(!Paused && !Lost && Seat==Station.Helm && k.tabKey.wasPressedThisFrame)
                avionics.Pulse();
            else if(Pack.Handle(this,k))
            {
                if(Crew.Active) Simulate(null,Time.deltaTime);
                else { Marine.Tick(0); Fauna.Tick(0); }
                return;
            }
            if(!weatherInput && !Lost && k.escapeKey.wasPressedThisFrame && !pointer.CloseMap()) SetPaused(!Paused);
            if (Paused)
            {
                if(Crew.Active && !Lost) { Simulate(null,Time.deltaTime); return; }
                // Instance submissions last one frame, even when time is frozen.
                Marine.Tick(0);
                Fauna.Tick(0);
                return;
            }
            if (Lost)
            {
                if(engines.isPlaying) engines.Stop();
                if(starter.isPlaying) starter.Stop();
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
            if(!Crew.Visiting && !Outside && !ChangingSeat && (Seat is Station.Walking or Station.Helm) && k.bKey.wasPressedThisFrame)
            {
                bool accepted=steps.Toggle();
                Notify(accepted ? steps.Requested?"Deploying ramp":"Retracting ramp" : steps.HatchHint,1.5f);
            }
            if(!Outside && Seat!=Station.Berth && !ChangingSeat && !damage.Surveying && k.vKey.wasPressedThisFrame)
            {
                pointer.Release();
                Exterior=!Exterior;
                azimuth=-27; elevation=Model?24:14;
                if(!Exterior)
                    eyes.transform.localPosition=Seat switch
                    {
                        Station.Helm=>HelmEye,
                        Station.Window=>Model?HelmEye:new(0,1.21f,0),
                        _=>new(0,Height,.11f)
                    };
            }
            if (!weatherInput && Mouse.current is Mouse mouse && (Seat!=Station.Helm || Exterior || !k.leftAltKey.isPressed && !k.rightAltKey.isPressed && !pointer.Free))
            {
                if (mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
                float normal = ViewAngle;
                eyes.fieldOfView=Mathf.Lerp(eyes.fieldOfView,Pack.View(this,normal,mouse.rightButton.isPressed),1-Mathf.Exp(-16*dt));
                var look = mouse.delta.ReadValue() * (Settings.look * eyes.fieldOfView/normal);
                if(Exterior)
                {
                    azimuth+=look.x;
                    elevation=Mathf.Clamp(elevation-look.y,-75,80);
                }
                else if(Seat==Station.Helm && Settings.steer && (Hovering || InOrbit)
                    && EngineOn && !mouse.rightButton.isPressed && !Route.Active)
                {
                    if(look.sqrMagnitude>.16f)
                    {
                        if(Route.Assisting) Route.CancelAssist(this);
                        Leveling=false;
                    }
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
            if(Seat==Station.Berth && Bunk.WantsUp(k))
            {
                Bunk.Stand();
                if(Bunk.Moving) sounds.Bunk(false);
                else Notify("Clear the aisle to stand");
            }
            if (Seat is Station.Helm or Station.Window)
            {
                var home = Seat==Station.Window ? WindowYaw : 0;
                yaw = home + Mathf.Clamp(Mathf.DeltaAngle(home,yaw),-102,102);
            }
            if(Seat!=Station.Berth) transform.rotation=Seat==Station.Walking ? Feet.Facing(yaw) : Quaternion.Euler(0,yaw,0);
            if(Seat==Station.Walking && !ChangingSeat) Feet.Walk(k,dt,!Exterior);
            if(Seat!=Station.Berth) eyes.transform.localRotation=Quaternion.Euler(pitch,0,0);
            Focus();
            bool click=!weatherInput && Mouse.current!=null && Mouse.current.leftButton.wasPressedThisFrame ||
                Seat==Station.Walking && k.eKey.wasPressedThisFrame;
            Target=null;
            if (Seat==Station.Helm)
            {
                if(!weatherInput && !Exterior) Target=pointer.Use(this,Mouse.current,k);
            }
            else if (focus!=Use.Freight && !Crew.Visiting && Seat!=Station.Berth && !Outside && !Exterior && !ChangingSeat)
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
                bool reducing=Settings.ctrlDescends?k.zKey.isPressed:k.leftCtrlKey.isPressed;
                bool raising=k.leftShiftKey.isPressed;
                if(!reducing || raising) belowLift=false;
                if(EngineOn && reducing!=raising)
                {
                    // Crossing the last powered-lift setting requires a fresh press.
                    if(reducing && !reducingLast && AtLiftStop) belowLift=true;
                    float target=Throttle+(raising?1:-1)*dt*.36f;
                    if(reducing && Hovering && !belowLift && Throttle>=.2f && target<=.2f)
                    {
                        target=.2f;
                        liftStopUntil=Time.unscaledTime+1.5f;
                    }
                    else liftStopUntil=0;
                    SetThrottle(target);
                }
                reducingLast=reducing;
                if(k.lKey.wasPressedThisFrame) HelmAction("Gear");
                if (k.fKey.wasPressedThisFrame) SetStation(Station.Walking);
                if (k.rKey.wasPressedThisFrame) HelmAction("Level");
                if (k.hKey.wasPressedThisFrame) HelmAction("Hover");
                if (k.tKey.wasPressedThisFrame) HelmAction("Warp");
                if (k.jKey.wasPressedThisFrame)
                {
                    bool reversing=Route.Active;
                    HelmAction("Jump");
                    if(reversing) SwitchSound(!Route.Returning);
                }
            }
            if (!Crew.Visiting && !Exterior && Target==null && focus==Use.Hatch && NeedsService && k.fKey.wasPressedThisFrame)
            {
                damage.Patch();
                Journey.Save(this);
                Notify("Emergency patch fitted. Full service on the freight board.");
            }
            if(!Exterior && !ChangingSeat && (Seat==Station.Walking && Target==null && click ||
                Seat==Station.Window && (k.eKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame))) Interact();
            Simulate(k,dt);
        }

        void Simulate(Keyboard k,float dt)
        {
            if(Seat==Station.Window && Crew.SeatBusy(windowSeat)) SetStation(Station.Walking);
            if(!Crew.Visiting)
            {
                // Reversing direction during the closing stroke must leave an exit.
                if(!open && slide>0 && InThreshold) ToggleHatch();
                if (open)
                {
                    hatchTimer += dt;
                    float x = transform.position.x;
                    bool crossed = boarding ? x < (Model?2.1f:1.1f) : x > (Model?3.3f:2.65f);
                    if (!InThreshold && (crossed || hatchTimer>7)) ToggleHatch();
                }
                slide = Mathf.MoveTowards(slide,open ? 1 : 0,dt*.85f);
                MoveHatch();
                Flight(k,dt);
            }
            LifeSupport(dt);
            if(Seat==Station.Berth && Bunk.Tick(dt,ref yaw,ref pitch)) Seat=Station.Walking;
            weather.Simulate(this,dt);
            Exposure.Tick(this,dt);
            Warning.Tick(dt);
            if(Model) KestrelHelm.Drive(Throttle,-rollRate/39f,-turnRate.y/25f,turnRate.x/25f);
            UpdateView(dt);
            Bay.Tick(dt);
            if(standing>0)
            {
                standing=Mathf.Max(0,standing-dt);
                float t=Mathf.SmoothStep(0,1,1-standing/.42f);
                var end=transform.TransformPoint(new Vector3(0,Height,.11f));
                var eye=Vector3.Lerp(seatedEye,end,t)+transform.up*(.39f*Mathf.Sin(Mathf.PI*t));
                eyes.transform.SetPositionAndRotation(eye,Quaternion.Slerp(seatedLook,transform.rotation*Quaternion.Euler(pitch,0,0),t));
                if(!ChangingSeat && suit) suit.gameObject.SetActive(true);
            }
            Marine.Tick(dt);
            Fauna.Tick(dt);
            TickFreight(dt);
            Pack.Tick(this,dt);
        }

        public static Vector3 HatchTravel(float t) => Vector3.back * (1.146f * Mathf.SmoothStep(0,1,t));

        bool NeedsService => damage.Integrity<=0 || !damage.CanSeal;
        bool InThreshold => Model
            ? Mathf.Abs(transform.position.x-KestrelWalk.Seal)<.55f && Mathf.Abs(transform.position.z-KestrelWalk.Entrance)<1.15f
            : Mathf.Abs(transform.position.x-1.83f)<.55f && Mathf.Abs(transform.position.z+3.32f)<.85f;

        void Focus()
        {
            focus = Use.None;
            Prompt = "";
            if (ChangingSeat || Exterior) return;
            if (Seat != Station.Walking)
            {
                focus = Use.Rise;
                Prompt="E   Stand";
            }
            else
            {
                var ray=new Ray(eyes.transform.position,eyes.transform.forward);
                if(AimFreight(ray)) return;
                float reach=Model ? Outside && !steps.CanOpen ? 4.25f : 3.1f : 2.45f;
                bool contact=Physics.Raycast(ray,out var surface,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                bool hit=contact && surface.distance<=2.45f;
                // Once retracted the door is inside its pocket. Keep the aperture
                // addressable, but never let the use ray pass through a partition.
                bool aperture=open && Mathf.Abs(ray.direction.x)>.35f &&
                    (Model?steps.HatchBounds:new Bounds(new(1.83f,1,-3.32f),new(.24f,2.1f,1.12f))).IntersectRay(ray,out float d)
                    && d>0 && d<2.45f && (!hit || surface.distance>d);
                bool grounded=!InOrbit && !WaterSite && !Hovering;
                bool recall=Model && steps.ReachShutter(ray,contact?surface.distance:reach);
                if((recall || aperture || hit && surface.collider==seal) && (grounded || NeedsService))
                {
                    focus=Use.Hatch;
                    if(grounded) Prompt=open?"E   Close hatch":!steps.CanOpen?steps.HatchHint:
                        steps.Fallback?"E   Open hatch     Check drop":"E   Open hatch";
                    if(NeedsService && !Crew.Visiting) Prompt+=(Prompt.Length>0?"      ":"")+"F   Patch hull";
                }
                else if(Freight?.CarriedBy(FreightPeer) is Shipment held)
                {
                    Prompt=CarryingPrompt(held);
                }
                else if(Model && contact && surface.collider.name=="Settee" && !Outside && !steps.Overturned &&
                    KestrelLounge.Aim(ray,out var cushion))
                {
                    if(Crew.SeatBusy(cushion)) { Prompt="Cushion occupied"; return; }
                    windowSeat=cushion;
                    focus=Use.Desk;
                    Prompt="E   Sit on the settee";
                }
                else if(Crew.Visiting) return;
                else if(hit && !Outside && surface.collider.name=="Helm")
                {
                    focus=Use.Chair;
                    Prompt="E   Take the helm";
                }
                else if(!Model && hit && !Outside && !steps.Overturned && (surface.collider.name is "Chart desk" or "Folding seat"))
                {
                    focus=Use.Desk;
                    Prompt="E   Sit by the window";
                }
                else if(hit && Bay.CanUseReactor(surface,out bool boost))
                {
                    focus=boost?Use.ReactorBoost:Use.ReactorPower;
                    Prompt=Bay.ReactorPrompt(boost);
                }
                else if(hit && Bay.CanUse(surface))
                {
                    focus=Use.Isolator;
                    Prompt=Bay.Prompt;
                }
                else if(hit && Bay.Door.CanUse(surface))
                {
                    focus=Use.BayDoor;
                    Prompt=Bay.Door.Prompt;
                }
                else if(hit && !steps.Overturned && Bunk.CanUse(surface))
                {
                    focus=Use.Berth;
                    Prompt="E   Lie down";
                }
            }
        }

        void Interact()
        {
            switch (focus)
            {
                case Use.Freight: HandleFreight(); break;
                case Use.Hatch:
                    if(Crew.Visiting) Crew.Act(CrewAction.Hatch,Crew.Me.Aboard);
                    else ToggleHatch();
                    break;
                case Use.ReactorPower: Bay.ToggleReactor(false); break;
                case Use.ReactorBoost: Bay.ToggleReactor(true); break;
                case Use.Isolator: Bay.Toggle(); break;
                case Use.BayDoor: Bay.Door.Toggle(); break;
                case Use.Desk: SetStation(Station.Window); break;
                case Use.Chair: SetStation(Station.Helm); break;
                case Use.Rise: SetStation(Station.Walking); break;
                case Use.Berth:
                    if(Bunk.LieDown())
                    {
                        Seat=Station.Berth;
                        sounds.Bunk(true);
                    }
                    else Notify("Clear the aisle beside the berth");
                    break;
            }
        }

        void ToggleHatch()
        {
            if (InOrbit || WaterSite || Hovering) return;
            if(!open && !steps.CanOpen)
            {
                steps.Deploy();
                Notify(steps.HatchHint,1.5f);
                return;
            }
            if (open && InThreshold)
            {
                Notify("Step clear of the hatch.");
                return;
            }
            boarding = Outside;
            hatchTimer = 0;
            open = !open;
            sounds.Hatch(open);
        }

        void SetStation(Station next)
        {
            Vector3 helmExit=default;
            bool lounge=Seat==Station.Window && Model && KestrelLounge.Contains(windowSeat);
            if(next==Station.Walking && (Seat==Station.Helm || Model && Seat==Station.Window) &&
                !(lounge && !steps.Overturned ? KestrelLounge.Exit(this,motor,out helmExit) :
                    Feet.TryExit(Keyboard.current?.aKey.isPressed!=true,out helmExit)))
            {
                Notify(lounge?"Clear the aisle by the table":"Clear a path beside the helm");
                return;
            }
            standing=0;
            if(next==Station.Walking && (Seat==Station.Helm || Model && Seat==Station.Window) && !Exterior)
            {
                seatedEye=eyes.transform.position;
                seatedLook=eyes.transform.rotation;
                standing=.42f;
            }
            Feet?.Reset();
            mouseAim=Vector2.zero;
            pointer.Release();
            Exterior=false;
            bool helm = next == Station.Helm;
            bool walking = next == Station.Walking;
            var feet = Model ? (walking ? helmExit : helm ? KestrelHelm.Seat : windowSeat)
                               : walking ? (Seat == Station.Helm ? helmExit : new Vector3(0,.035f,-1.82f))
                               : (helm ? new Vector3(0,0,2.32f) : new Vector3(.37f,0,-2.06f));
            yaw = walking ? (lounge?-90:180) : helm ? 0 : Model ? WindowYaw : 63;
            if(walking) windowSeat=KestrelLounge.Aft;
            pitch = walking ? 6 : helm ? HelmPitch : 0;
            motor.enabled = false;
            transform.SetPositionAndRotation(feet, walking ? Feet.Facing(yaw) : Quaternion.Euler(0,yaw,0));
            eyes.transform.localPosition = helm || Model && !walking ? HelmEye : new Vector3(0,walking ? Height : 1.21f,walking?.11f:0);
            eyes.transform.localRotation = Quaternion.Euler(pitch,0,0);
            if(next!=Seat) sounds.Chair(!walking);
            Seat = next;
            eyes.fieldOfView = ViewAngle;
            motor.enabled = walking && !Feet.GravityWalk;
            if (suit) suit.gameObject.SetActive(walking && !ChangingSeat);
            until=0;
            Focus();
        }

        public void SetThrottle(float value)
        {
            if(!EngineOn || Seat!=Station.Helm || !float.IsFinite(value) || Route.Active) return;
            float next=Mathf.Clamp01(value);
            if(next!=Throttle)
            {
                if(next!=.2f) liftStopUntil=0;
                Holding=false;
                Warp=1;
                if(Route.Assisting) Route.CancelAssist(this);
            }
            Throttle=next;
        }

        internal void SetFastOrbit(bool fast) => Warp=fast && InOrbit && Path.OrbitSafe && !Route.Active ? 30 : 1;

        public void IsolateDrive()
        {
            if(Route.Active) return;
            if(Route.Assisting) Route.CancelAssist(this);
            Leveling=Holding=false;
            Warp=1;
            if(EngineOn) sounds.Ignition(false);
            EngineOn=false;
            Throttle=0;
        }

        public void HelmAction(string action)
        {
            if (Seat!=Station.Helm || Lost || !Power.Live) return;
            if(Route.Active)
            {
                if(action=="Jump") Route.Reverse();
                return;
            }
            if(Route.Assisting && action is ("Jump" or "Hover" or "Warp" or "Engine" or "Level"))
            {
                Route.CancelAssist(this);
                if(action is "Jump" or "Warp") return;
            }
            if (action=="Engine")
            {
                if(EngineOn)
                {
                    IsolateDrive();
                    return;
                }
                if(damage.Integrity<=0)
                {
                    Notify("Drive locked    /    Repair hull at hatch");
                    return;
                }
                if(Bay.Isolated)
                {
                    Notify("Reset the drive isolator in engineering");
                    return;
                }
                Leveling=Holding=false;
                Warp=1;
                EngineSpool=0;
                EngineOn=true;
                sounds.Ignition(true);
                Throttle=0;
                if(!engines.isPlaying) engines.Play();
                if(!sounds.ignition && !starter.isPlaying && EngineSpool<.5f) starter.Play();
                return;
            }
            if(action=="Gear")
            {
                if(GearBlocked)
                {
                    Notify(GearDown?"GEAR LOADED":"LIFT TO DEPLOY GEAR");
                    return;
                }
                if(!GearDown && GearTooFast)
                {
                    Notify($"SLOW TO {GearDeploySpeed:0} M/S TO DEPLOY");
                    return;
                }
                GearDown=!GearDown;
                return;
            }
            if(action=="Warp")
            {
                if(Warp==1)
                {
                    if(!InOrbit || !Path.OrbitSafe) { Notify("TIME   STABLE ORBIT REQUIRED"); return; }
                    if(Holding || Throttle>.2f) { Notify("TIME   COAST FIRST"); return; }
                }
                SetFastOrbit(Warp==1);
                Notify(Warp==1 ? "TIME   1×" : "30×   T TO RESUME",1.8f);
                return;
            }
            if (!EngineOn) { Notify("IGNITION REQUIRED"); return; }
            if (action=="Increase" || action=="Decrease")
            {
                SetThrottle(Throttle+(action=="Increase"?.01f:-.01f));
                return;
            }
            if(!DriveReady) { Notify($"IGNITION   {StartRemaining:0.0} S"); return; }
            if(action=="Level")
            {
                if(Hovering || InOrbit)
                {
                    mouseAim=Vector2.zero;
                    Leveling=!Leveling;
                }
                return;
            }
            if(action=="Hover" && (InOrbit || Hovering))
            {
                Holding=!Holding;
                Warp=1;
                Throttle=.20f;
                return;
            }
            if (DoorOpen || !damage.CanSeal && !Hovering && !InOrbit) { Notify("SEAL REQUIRED"); return; }
            if (Throttle<.2f) { Notify("MINIMUM 20%"); return; }
            if(action=="Hover")
            {
                Lift();
                Holding=Local.Active;
                Throttle=.2f;
                return;
            }
            if(action!="Jump") return;
            if(!InOrbit) { Notify("CLIMB ABOVE ATMOSPHERE"); return; }
            if(PowerPercent<Transfer.WarpReserve) { Notify("LOW WARP RESERVE"); return; }
            if(!systems.IsOn("Instruments")) { Notify("ENABLE INSTRUMENTS"); return; }
            Route.Observe(Path,Attitude);
            if(Route.WaitRequired && !Route.CanWait)
            {
                Notify(Route.Eclipsed?"DESTINATION IN ECLIPSE":"ROUTE BLOCKED");
                return;
            }
            if(Route.WaitRequired && Throttle>.2f) { Notify("SET 20% TO WAIT"); return; }
            Holding=Leveling=false;
            Warp=1;
            if(Route.Aligned && Route.Clear)
            {
                if(Route.Begin(Path,Rotation,Throttle))
                {
                    GearDown=false;
                    StopTurn(Rotation);
                    sounds.Warp(true);
                }
            }
            else if(!Route.RequestAssist(this)) Notify("ROUTE BLOCKED");
        }

        public void StopTurn(Quaternion safe)
        {
            Orient(safe);
            turnRate=mouseAim=Vector2.zero;
            RollCommand=rollRate=0;
        }

        void Orient(Quaternion pose)
        {
            var euler=pose.eulerAngles;
            Bank=Mathf.DeltaAngle(0,euler.z);
            Attitude=new(Mathf.DeltaAngle(0,euler.y),Mathf.DeltaAngle(0,euler.x));
        }

        void FollowCourse(float change)
        {
            if(!Route.Assisting && change!=0)
                Attitude=new(Mathf.DeltaAngle(0,Attitude.x+change),Attitude.y);
        }

        void Lift()
        {
            if(Manifest.Unsecured)
            {
                strain=0;
                Throttle=.2f;
                Notify("SECURE OR RETURN CARGO",1.5f);
                return;
            }
            Local.Lift();
            if(Local.Lifting) sounds.Lift();
        }

        void Flight(Keyboard k, float dt)
        {
            EngineSpool=DriveResponse.Step(EngineSpool,EngineOn,dt);
            bool pilot=k!=null && Seat==Station.Helm;
            bool descend=pilot && (k.cKey.isPressed || Settings.ctrlDescends && k.leftCtrlKey.isPressed);
            float lift=pilot?(k.spaceKey.isPressed?1:0)-(descend?1:0):0;
            if(!InOrbit && !Hovering && pilot && DriveReady && !DoorOpen && damage.CanSeal)
            {
                strain=Throttle>.55f ? strain+dt*(Throttle-.55f)*5 : 0;
                if((lift>0 && Throttle>=.2f) || strain>1) Lift();
            }
            else strain=0;
            bool control=pilot && DriveReady && !Route.Active && (InOrbit || Hovering);
            var before=Rotation;
            float oldHeight=Altitude;
            var stick=control?new Vector2((k.rightArrowKey.isPressed?1:0)-(k.leftArrowKey.isPressed?1:0),
                (k.downArrowKey.isPressed?1:0)-(k.upArrowKey.isPressed?1:0)):Vector2.zero;
            float roll=control?(k.qKey.isPressed?1:0)-(k.eKey.isPressed?1:0):0;
            RollCommand=roll;
            float axis=control?(k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0):0;
            float side=control?(k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0):0;
            if(!control) lift=0;
            // A held climb key at warp confirmation must not immediately cancel the turn.
            if(pilot && Route.Assisting && !k.spaceKey.wasPressedThisFrame && !k.cKey.wasPressedThisFrame &&
                !(Settings.ctrlDescends && k.leftCtrlKey.wasPressedThisFrame)) lift=0;
            bool translating=axis!=0 || side!=0 || lift!=0;
            bool steering=stick!=Vector2.zero || roll!=0;
            if(translating) Holding=false;
            if(translating || steering) Warp=1;
            if(steering || !control || Route.Assisting) Leveling=false;
            if(!control || pointer.Free || Exterior || Route.Assisting || Leveling) mouseAim=Vector2.zero;
            float response=Settings.steering;
            var demand=Vector2.ClampMagnitude(stick*25+mouseAim*3.2f,34)*response;
            float bankDemand=roll*39*response;
            bool resting=!InOrbit && !Hovering;
            bool trim=Holding && !InOrbit && !steering && mouseAim.sqrMagnitude<.001f;
            if(Local.Tumbling) Leveling=Holding=false;
            if(!Local.Tumbling && ((resting && !Local.HullRest) || Leveling || trim))
            {
                var normal=resting ? Local.GroundNormal : Leveling ? Vector3.up : Local.HoldNormal;
                var rest=(Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.Euler(0,Attitude.x,0)).eulerAngles;
                float pitchError=Mathf.DeltaAngle(Attitude.y,rest.x);
                float bankError=Mathf.DeltaAngle(Bank,rest.z);
                demand.y=Mathf.Clamp(pitchError*3,-36,36);
                bankDemand=Mathf.Clamp(bankError*3,-48,48);
                if(Leveling && Mathf.Abs(pitchError)+Mathf.Abs(bankError)<.2f &&
                    Mathf.Abs(turnRate.y)+Mathf.Abs(rollRate)<.5f) Leveling=false;
            }
            // A map or crew menu consumes the keyboard while the pilot stays
            // seated. Leaving the helm and deliberate steering still interrupt.
            Route.Guide(this,dt,Seat!=Station.Helm || steering || translating,ref demand,ref bankDemand);
            Torque=Vector2.ClampMagnitude((demand-turnRate)/23,1);
            RollTorque=Mathf.Clamp((bankDemand-rollRate)/31,-1,1);
            float alpha=1-Mathf.Exp(-dt*4.8f);
            turnRate=Vector2.Lerp(turnRate,demand,alpha);
            rollRate=Mathf.Lerp(rollRate,bankDemand,alpha);
            if(mouseAim.sqrMagnitude>0) mouseAim=Vector2.MoveTowards(mouseAim,Vector2.zero,turnRate.magnitude*dt);
            var a=Attitude+turnRate*dt;
            Attitude=new(Mathf.DeltaAngle(0,a.x),Mathf.Clamp(a.y,-90,90));
            Bank=Mathf.DeltaAngle(0,Bank+rollRate*dt);
            if(!InOrbit && Local.Rotating)
            {
                // Do not feed impact angular momentum through the stick response.
                // Preserve pilot input and let contact friction arrest the spin.
                var hull=Quaternion.Euler(Attitude.y,Attitude.x,Bank);
                Orient(Local.ContactTurn(dt)*hull);
            }
            Translation=Vector3.zero;
            float power=DriveReady ? Throttle : 0;
            float drive=Mathf.InverseLerp(.2f,1,power);
            float forward=axis!=0 ? axis : Holding || Route.Assisting || lift!=0 || Local.Lifting ? 0 : drive;
            var input=new Vector3(side,lift,forward);
            FlightInput=input;
            if(InOrbit && (input.sqrMagnitude>0 || !Path.OrbitSafe)) Warp=1;
            float elapsed=dt*Warp;
            Debris.Before(this);
            if(Route.Active)
            {
                var prior=Path;
                Path=Route.Advance(Path,dt);
                StopTurn(Route.Active || Path==prior?Route.Orientation:Quaternion.identity);
                if(!Route.Active)
                {
                    Throttle=.2f;
                    sounds.Warp(false);
                }
            }
            else if(InOrbit)
            {
                Translation=input;
                float course=ProximityFlight.Fly(Path,Rotation,input,power,Holding,elapsed);
                if(Path.World==OceanWorld.World) FollowCourse(course);
                if(Path.World!=OceanWorld.World)
                {
                    StopTurn(Path.FrameChange*Rotation);
                    OceanWorld.World=Path.World;
                    Route.CancelAssist(this);
                }
                if(Path.Altitude<Squall.AtmosphereTop)
                {
                    Local.ManualEntry(Path);
                    sounds.AtmosphereEntry();
                    InOrbit=false;
                    Route.CancelAssist(this);
                }
            }
            else
            {
                if(Hovering && DriveReady)
                {
                    float liftJets=lift!=0 ? .88f*lift : .5f*(1-Mathf.InverseLerp(550,9800,Altitude));
                    Translation=new(side,liftJets,forward);
                }
                bool active=Hovering;
                Local.Tick(this,input,dt,before);
                if(Hovering) FollowCourse(Local.CourseChange);
                if(Hovering && Holding) Translation+=Local.HoldJets;
                // Idle on a hard landing before the flight controller can
                // drive the skidding ship back to its cruising speed.
                if(active && (!Hovering || Local.HardLanding))
                {
                    Holding=Leveling=false;
                    Throttle=Mathf.Min(Throttle,.18f);
                }
                // This is only a change of reference frame. Even a vertical ballistic
                // climb can reach open space and a visible warp destination.
                if(Hovering && Local.Position.y>=Squall.AtmosphereTop)
                {
                    Path=Local.Exit();
                    InOrbit=true;
                }
            }
            BinarySystem.Advance(elapsed);
            Debris.After(this);
            Sun=SolarSystem.Observe(this);
            damage.SolarExposure(Sun,elapsed);
            if(damage.Integrity<=0 && EngineOn) IsolateDrive();
            var relative=InOrbit?Vector3.zero:Quaternion.Inverse(Rotation)*(Local.Velocity-weather.Airflow.Wind);
            damage.AirLoad(InOrbit?0:Squall.DensityAt(Altitude),relative,dt);
            // The struts still carry air loads until physically folded. Leave
            // them extended while supporting a crash, even on a fast slide.
            if(GearDown && damage.Integrity>0 && damage.LegsIntact>0 &&
               (InOrbit || Hovering && !Local.Tumbling && !Local.HullRest && Local.Clearance>5) &&
               (PilotSpeed>=GearStowSpeed || damage.GearLoad>=Avionics.GearCaution))
            {
                GearDown=false;
                Notify("Landing gear retracting",2);
                SwitchSound(false);
            }
            if(InOrbit) Route.Observe(Path,Attitude);
            else if(Altitude>2400) Route.Track(Latitude,SurfaceAngle,Altitude);
            if((oldHeight<Squall.AtmosphereTop)!=(Altitude<Squall.AtmosphereTop) && envelope)
                switches.PlayOneShot(envelope,Settings.ambience*.56f);
            float spooled=Mathf.SmoothStep(0,1,EngineSpool);
            Output=Mathf.MoveTowards(Output,EngineOn?(.045f+.955f*power)*spooled:0,dt*1.2f);
            MixEngine(dt);
            // The reactor can bring a dead bus back online. Restore cabin
            // circuits on recovery, leaving propulsion for the pilot to restart.
            bool live=Power.Live;
            float services=systems.LoadKW+Fauna.Detector.LoadKW+(Route.Active?6400:0);
            Power.Tick(elapsed,services,EngineOn,DriveReady?Output:0,Translation.magnitude+Torque.magnitude+Mathf.Abs(roll));
            if(live!=Power.Live)
            {
                if(!Power.Live)
                {
                    EngineOn=false;
                    sounds.Ignition(false);
                    Throttle=0;
                    Warp=1;
                    Holding=Leveling=false;
                    Route.CancelAssist(this);
                }
                systems.Apply();
            }
        }

        void MixEngine(float dt)
        {
            // The crew still hear vibrations through the mounts in vacuum. An
            // external observer only hears the airborne part of the exhaust.
            float air=Mathf.Sqrt(Mathf.Clamp01(Squall.DensityAt(Altitude)));
            float transmission=Exterior ? air : Mathf.Lerp(.46f,1,air);
            float spool=Mathf.SmoothStep(0,1,EngineSpool);
            float level=spool*transmission*Settings.engine*(Route.Active?.14f:1);
            float fade=1-Mathf.Exp(-12*dt);
            engines.volume=Mathf.Lerp(engines.volume,(.18f+.68f*Mathf.Sqrt(Output))*level,fade);
            engines.pitch=.41f+.24f*spool+Output*.78f;
            starter.volume=.48f*level;
            starter.pitch=.76f+.24f*spool;
            float cutoff=Mathf.Lerp(430+380*Output,Exterior?18500:12500,air);
            engineFilter.cutoffFrequency=Mathf.Lerp(engineFilter.cutoffFrequency,cutoff,fade);
            if(EngineSpool==0 && !EngineOn)
            {
                if(engines.isPlaying) engines.Stop();
                if(starter.isPlaying) starter.Stop();
            }
        }

        void UpdateView(float dt)
        {
            if(suitHelmet && suitHelmet.gameObject.activeSelf!=Exterior) suitHelmet.gameObject.SetActive(Exterior);
            bool visible=pilotSeat!=null ? Seat is Station.Helm or Station.Window : Exterior && Seat==Station.Helm;
            if(pilot && pilot.gameObject.activeSelf!=visible) pilot.gameObject.SetActive(visible);
            if(visible) pilotSeat?.Sit(Seat==Station.Window?windowSeat:KestrelHelm.Seat,Exterior);
            if(Exterior)
            {
                // Let the hull roll beneath the external observer. The camera
                // follows its long-term height without riding every crest.
                // After splashdown the airframe can retain bank as well as wave heel.
                var level=Afloat ? Quaternion.Inverse(Rotation)*Quaternion.Euler(0,Attitude.x,0)
                                 : Quaternion.Inverse(Local.SeaRotation);
                // Hold a world horizon while a ground strike rolls the ship.
                // Rejoin the chase view gradually as the pilot regains control.
                if(Local.Tumbling || Local.HullRest)
                {
                    if(!followImpact)
                    {
                        var nose=Vector3.ProjectOnPlane(Rotation*Vector3.forward,Vector3.up);
                        observerFrame=nose.sqrMagnitude>.001f ? Quaternion.LookRotation(nose) : Quaternion.Euler(0,Attitude.x,0);
                        followImpact=true;
                    }
                    level=Quaternion.Inverse(Rotation)*observerFrame;
                }
                else if(followImpact)
                {
                    var target=Rotation*level;
                    observerFrame=Quaternion.RotateTowards(observerFrame,target,dt*95);
                    followImpact=Quaternion.Angle(observerFrame,target)>.1f;
                    level=Quaternion.Inverse(Rotation)*observerFrame;
                }
                float heave=Afloat ? Local.Position.y-OceanWorld.Waterline(Latitude*OceanWorld.Radius,SurfaceAngle*OceanWorld.Radius) : 0;
                seaCameraOffset=Mathf.Lerp(seaCameraOffset,heave*.8f,1-Mathf.Exp(-6*dt));
                var center=level*(Vector3.up*(1-seaCameraOffset));
                var view=level*Quaternion.Euler(elevation,azimuth,0);
                Vector3 direction=view*Vector3.back;
                float distance=Model?30:16;
                if(!InOrbit && Altitude<OceanWorld.LocalRange)
                {
                    // The terrain moves around the ship each tick. Test the whole
                    // near plane against the newly published pose before rendering.
                    Physics.SyncTransforms();
                    float half=eyes.nearClipPlane*Mathf.Tan(eyes.fieldOfView*Mathf.Deg2Rad*.5f);
                    float radius=Mathf.Max(.18f,half*Mathf.Sqrt(1+eyes.aspect*eyes.aspect)+eyes.nearClipPlane);
                    int count;
                    while((count=Physics.SphereCastNonAlloc(center,radius,direction,viewHits,distance,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==viewHits.Length)
                        System.Array.Resize(ref viewHits,viewHits.Length*2);
                    for(int i=0;i<count;i++)
                    {
                        var hit=viewHits[i];
                        if(hit.collider is MeshCollider) distance=Mathf.Min(distance,hit.distance);
                    }
                }
                eyes.transform.SetPositionAndRotation(center+direction*distance,view);
            }
            else seaCameraOffset=0;
            if(!helmet) return;
            var velocity=InOrbit?Path.LocalVelocity:Local.Velocity;
            var change=velocity-previousVelocity;
            previousVelocity=velocity;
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

        internal bool Pumping => systems.IsOn("Ventilation") && damage.Integrity>0 && damage.CanSeal && !DoorOpen;

        public void LifeSupport(float dt)
        {
            if(!(dt>0) || !float.IsFinite(dt) || Paused && Crew?.Active!=true || Lost) return;
            bool outside=Outside;
            // The captain owns the cabin atmosphere. Every player still
            // breathes from and recharges their own bottle during a visit.
            bool visiting=Crew?.Visiting==true;
            bool pumping=visiting?ObserverShip.Pumping:Pumping;
            if(!visiting)
            {
                damage.AirCycle(dt,systems.IsOn("Ventilation"),DoorOpen,Altitude,weather.Airflow.PressureSeverity);
                // Percent of a full cabin's oxygen supply. Pressure limits the
                // supply. Even after pressures equalize, outside gas mixing
                // through a hole displaces the remaining filtered air.
                if(DoorOpen) cabinOxygen-=70*dt;
                else if(!damage.CanSeal) cabinOxygen-=damage.LeakRate*dt*(100/101.3);
                else if(pumping) cabinOxygen+=8*dt;
                else if(!outside && !OnSuit) cabinOxygen-=(100-MinimumAir)*dt/CabinEndurance;
                cabinOxygen=System.Math.Clamp(cabinOxygen,0,100d*damage.Pressure/101.3f);
            }

            // A breach vents the cabin, never the bottle. Crew time stays
            // real-time even when orbital motion is accelerated.
            OnSuit=outside || DoorOpen || CabinOxygen<MinimumAir;
            sounds.CabinCycle(pumping,CabinOxygen>=MinimumAir);
            RefillingSuit=!OnSuit && pumping && CabinOxygen>=80 && suitSeconds<SuitCapacity;
            if(OnSuit) suitSeconds=System.Math.Max(0,suitSeconds-dt*(1+Exposure.SuitDrain));
            else if(RefillingSuit)
                suitSeconds=System.Math.Min(SuitCapacity,suitSeconds+dt*SuitCapacity/RefillTime);

            Recovery = Mathf.MoveTowards(Recovery,0,dt*.85f);
            if(!outside || InOrbit || Lost) return;
            // Recovery is for deep immersion. The deck can be many metres
            // above a dry valley, and its up axis tilts with the landed ship.
            var offset=Rotation*transform.position;
            var altitude=Local.Position.y+offset.y;
            double east=Latitude*OceanWorld.Radius+offset.x;
            double north=SurfaceAngle*OceanWorld.Radius+offset.z;
            if(altitude>OceanWorld.Waterline(east,north)-OpenOcean.Draft-6 ||
               OceanWorld.TryGround(east,north,out _)) return;
            if(!visiting) open = false;
            Recovery = 1;
            SetStation(Station.Walking);
            Notify("Emergency return to cabin");
        }
    }
}
