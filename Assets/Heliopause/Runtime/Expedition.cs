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
        internal Visor Visor {get;}=new();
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
        public bool DriveReady => EngineOn && Power.Live;
        public bool Starting => EngineOn && EngineSpool<1;
        AudioLowPassFilter engineFilter;
        public ProximityFlight Local { get; private set; } = new();
        public bool Hovering => Local.Active;
        public bool Afloat => Local.Offshore && !Local.Active && !InOrbit;
        // In the water, still bobbing after a splash included.
        public bool Waterborne => Local.Waterborne && !InOrbit;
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
        float engineHeard, appeared=-1000;
        internal float Aboard => Time.time-appeared;
        RaycastHit[] viewHits=new RaycastHit[24];
        Transform helmet;
        Quaternion helmetBase;
        Vector2 spring, springRate;
        Vector3 previousVelocity;
        public bool EngineOn { get; private set; }
        public float Output { get; private set; }
        public bool WaterSite => Local.Offshore;
        public string Target { get; private set; }
        // Structural failure cuts propulsion. Only an opening vents the cabin.
        // The crew can still watch the wreck settle and attempt a repair.
        public bool Lost => damage.Debris || crushed || OnSuit && suitSeconds<=0;
        bool crushed;
        internal void CrashKilled() => crushed=true;

        public Weather weather;
        public Transform hatch, suit, pilot;
        public Collider seal;
        public enum Station { Walking, Window, Helm, Berth, Riding }
        public Station Seat { get; private set; }
        static Vector3 HelmEye => Kestrel.Active?KestrelHelm.Eye:new(0,1.36f,.055f);
        static float HelmPitch => Kestrel.Active?KestrelHelm.Pitch:.6f;
        float ViewAngle => Seat switch
        {
            Station.Helm => Mathf.Clamp(Camera.HorizontalToVerticalFieldOfView(72,eyes.aspect),52,87),
            Station.Window => 66,
            Station.Riding => 76,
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
        internal bool DrinkingAir { get; private set; }
        public bool Paused { get; private set; }
        // The deck is judged by where the boots are. Adrift they can point anywhere,
        // also through the roof, and nobody out there is ever inside.
        public bool Outside => Walk?.State==Spacewalk.Phase.Adrift || (Model ?
            KestrelWalk.Outside(transform.position,ObservedRamp!=null) : Engineering.Outside(transform.position));
        public bool InOrbit {get;private set;}
        public CargoRamp CargoRamp {get;private set;}
        public CargoRamp ObservedRamp => Crew?.Visiting==true ? Crew.VisitingRamp : CargoRamp;
        public bool RampRequested {get;private set;}
        public bool RampUnsealed => ObservedRamp is { Safe:false } || (RampRequested && Crew?.Visiting!=true);
        public bool SideHatchOpen => open || slide>0;
        internal bool HatchRequested => open;
        public bool DoorsLocked => Crew?.Visiting==true ? Crew.VisitingLocked : doorsLocked;
        public bool HatchBlocked => InHatch(transform.position) || Walk?.Bars(Lifeline.Rail.Hatch)==true || Crew?.HatchBlocked==true;
        public bool RampBlocked => ObservedRamp is CargoRamp gate &&
            (gate.Blocked(transform.position) || Walk?.Bars(Lifeline.Rail.Stern)==true || Crew?.RampBlocked==true || VehicleOnRamp);
        public bool DoorOpen => SideHatchOpen || RampUnsealed;
        public float HatchAperture => Mathf.SmoothStep(0,1,slide);
        public string Prompt { get; private set; } = "";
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
        bool doorsLocked;
        string notice;
        PilotSeat pilotSeat;
        SuitFinish suitFinish;
        SuitSkin suitSkin, pilotSkin;
        Vector3 windowSeat=KestrelLounge.Aft;
        float WindowYaw => Model ? -90 : 69;
        enum Use { None, Dig, ClimbOut, ClimbIn, Freight, Stern, Hatch, Desk, Chair, Berth, Rise, Isolator, BayDoor, CargoDoor, ReactorPower, ReactorBoost, Cell, Vehicle, Home }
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
            var site=nextReveal && LandingSite.Current.Valid ? LandingSite.Current : LandingSite.Find(seed);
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
            suitFinish=new SuitFinish(suit);
            Feet=new Footing(this,motor);
            Walk=new Spacewalk(this,motor);
            if(Model && suit) pilotSeat=PilotSeat.Install(this);
            if(suit) suitSkin=new SuitSkin(suit);
            if(pilot) pilotSkin=new SuitSkin(pilot);
            if(Model)
            {
                Power=new(new Reactor());
                Interior=new KestrelInterior(this,Model);
                if(Model.IsSounder) CargoRamp=new CargoRamp(weather.transform);
            }
            VesselLights=new VesselLighting(this);
            Bunk=new Berth(this,motor);
            Bay=new Engineering(this);
            Warning=new TerrainWarning(this);
            Fauna=new FaunaField(this);
            Marine=new MarineField(this);
            CameraResponse.Install(this);
            HelmetMirror.Install(this);
            if(!Model) ShipDetail.Install(this);
            Cells=new FuelCells(this);
            StartHome();
            Lookout=new Lookout(this);
            Tools=new HeldTools(this);
            if(Application.isEditor && Application.isBatchMode && !preview)
            {
                weather.Airflow.StartAt(true,Latitude,SurfaceAngle);
                SetPaused(false);
            }
            else ShowDeparture();
        }

        TitlePreview titlePreview;
        public ShipType PreviewShip => titlePreview?.Selected??Fleet.Active;
        internal bool CanChooseShip => titlePreview!=null;
        public bool StormDeparture { get; private set; }
        public bool AtTitle { get; private set; }
        public bool TitleSettings { get; set; }
        Vector3 cabinEye;
        Quaternion cabinLook;
        float cabinFov;

        public void OpenTitle()
        {
            if(AtTitle) return;
            cabinEye=eyes.transform.localPosition;
            cabinLook=eyes.transform.localRotation;
            cabinFov=eyes.fieldOfView;
            Pack.Hide();
            AtTitle=true;
            if(Model && !Launching)
            {
                titlePreview=TitlePreview.Prepare(this);
                if(titlePreview==null) JourneyError="Alternate ship unavailable";
            }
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
            // Use one composition for both hulls so switching never pans the world.
            var eye=Model ? new Vector3(15.1f,7.65f,27.6f) : Quaternion.Euler(0,202,0)*new Vector3(0,3.85f,-18.9f);
            var rotation=Quaternion.LookRotation(new Vector3(0,Model?2.6f:4.25f,0)-eye);
            float fov=Mathf.Clamp(Camera.HorizontalToVerticalFieldOfView(78,eyes.aspect),48,93);
            float shift=Mathf.Atan((Model ? .25f : .35f)*eyes.aspect*Mathf.Tan(.5f*fov*Mathf.Deg2Rad))*Mathf.Rad2Deg;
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
            appeared=Time.time;
            titlePreview?.Dispose();
            titlePreview=null;
            Pack.Reset();
            Route.LeaveOrbit();
            eyes.transform.SetLocalPositionAndRotation(cabinEye,cabinLook);
            eyes.fieldOfView=cabinFov;
            var rain=weather.shower.main;
            rain.useUnscaledTime=false;
            if(suit) suit.gameObject.SetActive(true);
            SetPaused(false);
        }

        const string ChooseWorld="CHOOSE A WORLD ON THE MAP   /   M";
        // The request is out of date as soon as the pilot has answered it.
        internal void CourseChosen() { if(notice==ChooseWorld) until=0; }

        void Notify(string text, float duration=3)
        {
            until = Time.time + duration;
            notice = text;
        }

        public void SetPaused(bool value)
        {
            pointer.Release();
            if(AtTitle && !value) { TitleSettings=false; return; }
            if(Paused && !value && !Pack.Open && !Application.isBatchMode) Settings.Save();
            if(!value) Pack.Hide();
            AudioListener.pause=value;
            mouseAim=Vector2.zero;
            Paused = value;
            if(value) { weather.DebugPanel.Close(this); Map.Close(); }
            Time.timeScale = value && Crew?.Active!=true ? 0 : 1;
            SetPointer(value);
        }

        void SetPointer(bool free)
        {
            if(Application.isBatchMode) return;
            free=free || !Application.isFocused || !isActiveAndEnabled || Paused || AtTitle || Lost;
            var mode=free ? CursorLockMode.None : CursorLockMode.Locked;
            if(Cursor.lockState!=mode) Cursor.lockState=mode;
            if(Cursor.visible!=free) Cursor.visible=free;
        }

        void OnApplicationFocus(bool focused)
        {
            if(Application.isBatchMode) return;
            if(Application.platform==RuntimePlatform.OSXPlayer)
                Application.targetFrameRate=focused ? 60 : 15;
            if(focused) return;
            SetPointer(true);
            if(!Application.isEditor && Crew!=null && !Crew.MenuOpen && !Paused)
                SetPaused(true);
        }

        void ReturnToWindow()
        {
            SetPointer(true);
            FlightSettings.Windowed();
            Pack.Hide();
            SetPaused(true);
            if(Crew.MenuOpen) Crew.CloseMenu();
            if(AtTitle) GetComponent<Instruments>()?.OpenTitleSettings();
        }

        void LateUpdate()
        {
            Crew?.Present(Time.unscaledDeltaTime);
            if(!AtTitle) Cells?.Draw(Time.deltaTime);
            Home?.Draw();
            Board?.Draw();
            Build?.Draw();
            Lookout?.Prepare();
            Tools?.Tick(Time.deltaTime);
            if(!AtTitle) Walk?.Draw(Time.deltaTime);
            Debris.Draw(this);
        }

        void OnDestroy()
        {
            titlePreview?.Dispose();
            if(Model) KestrelHelm.Unmount();
            Depot.Dispose();
            Rack.Dispose();
            garage?.Dispose();
            CargoRamp?.Dispose();
            Guidance.Dispose();
            Map.Dispose();
            Marine?.Dispose();
            Crew?.Dispose();
            Tools?.Dispose();
            Board?.Dispose();
            Home?.Dispose();
            Walk?.Dispose();
            mist?.Dispose();
            Cells?.Dispose();
            Visor.Dispose();
            pilotSeat?.Dispose();
            suitFinish?.Dispose();
            Fauna?.Dispose();
            Bay?.Dispose();
            Debris.Dispose();
        }

        void OnDisable()
        {
            EndWorldEntry();
            SetPointer(true);
            Pack.Hide();
            AudioListener.pause=false;
            Time.timeScale = 1;
        }

        // Quitting removes ship, trike and plants in any order. Save before that.
        void OnApplicationQuit() => Journey.Save(this);

        void Update()
        {
            var k = Keyboard.current;
            if(k!=null && k.shiftKey.isPressed && k.escapeKey.wasPressedThisFrame)
            {
                ReturnToWindow();
                return;
            }
            if(AdvanceWorldEntry()) return;
            if(Lost) SetPointer(true);
            if(k?.f2Key.wasPressedThisFrame==true || Lost) Map.Close();
            // The name of a home takes the whole keyboard, or its letters would
            // work the ship. The session with the others goes on.
            bool naming=!AtTitle && Board.Typing;
            Survey(!naming && !Map.Naming && k?.oKey.isPressed==true && k.mKey.wasPressedThisFrame==false &&
                !k.escapeKey.wasPressedThisFrame && !k.f2Key.wasPressedThisFrame &&
                !k.tabKey.wasPressedThisFrame && !k.fKey.wasPressedThisFrame);
            bool weatherInput=weather.DebugPanel.Input(this,naming?null:k);
            if(CrewInput(naming?null:k))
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
            if(Board.Handle(k))
            {
                Simulate(null,Time.deltaTime);
                return;
            }
            if(Map.Handle(this,k))
            {
                // Reading the map stands still. Gravity and a moving ramp do not.
                if(!Lost && Seat==Station.Walking && !ChangingSeat && !Walk.Floating)
                {
                    Feet.Walk(Vector3.zero,false,false,Feet.Crouched,Time.deltaTime,false);
                    Walk.Depart(false);
                }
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
            if(!weatherInput && k.escapeKey.wasPressedThisFrame && (Lost || !pointer.CloseMap())) SetPaused(!Paused);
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
            if(Seat==Station.Riding) { Simulate(k,dt); return; }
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
                if (mouse.leftButton.wasPressedThisFrame) SetPointer(false);
                float normal = ViewAngle;
                eyes.fieldOfView=Mathf.Lerp(eyes.fieldOfView,Pack.View(this,normal,mouse.rightButton.isPressed),1-Mathf.Exp(-16*dt));
                var look = mouse.delta.ReadValue() * (Settings.look * eyes.fieldOfView/normal);
                if(Exterior)
                {
                    azimuth+=look.x;
                    elevation=Mathf.Clamp(elevation-look.y,-75,80);
                }
                else if(Seat==Station.Helm && Settings.steer && (Hovering || InOrbit || Waterborne)
                    && EngineOn && !mouse.rightButton.isPressed && !Route.Active && !CrewOutside)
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
                else if(Walk.Floating) Walk.Look(look);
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
            // Adrift the suit has no floor to stand on and picks its own up.
            if(Walk.Floating) Walk.Steer(k,weatherInput?null:Mouse.current);
            else
            {
                if(Seat!=Station.Berth) transform.rotation=Seat==Station.Walking ? Feet.Facing(yaw) : Quaternion.Euler(0,yaw,0);
                if(Seat==Station.Walking && !ChangingSeat) Feet.Walk(k,dt,!Exterior);
                if(Seat!=Station.Berth) eyes.transform.localRotation=Quaternion.Euler(pitch,0,0);
                Walk.Depart(Seat==Station.Walking && !ChangingSeat && k.spaceKey.wasPressedThisFrame);
            }
            Focus();
            if(Prompt.Length==0 && Home.Carried!=null && Outside && !Exterior && Seat==Station.Walking) Prompt=Home.CarryPrompt();
            // With the builder or a kit in hand a click places. E still uses.
            Build.Handle(k,Mouse.current,dt,!weatherInput && !Exterior && !ChangingSeat);
            bool click=!weatherInput && (!Build.Active && Mouse.current?.leftButton.wasPressedThisFrame==true ||
                Seat==Station.Walking && (focus==Use.Vehicle?k.fKey.wasPressedThisFrame:k.eKey.wasPressedThisFrame));
            Target=null;
            if (Seat==Station.Helm)
            {
                if(!weatherInput && !Exterior) Target=pointer.Use(this,Mouse.current,k);
            }
            else if(Crew.Visiting && Seat==Station.Walking && !Outside && !Exterior && !ChangingSeat && focus==Use.None)
                Target=Crew.CabinControl(click);
            else if (focus is not (Use.Freight or Use.Stern or Use.BayDoor or Use.CargoDoor or Use.Cell or Use.Vehicle) && !Crew.Visiting && Seat!=Station.Berth && !Outside && !Exterior && !ChangingSeat)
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
                if (k.zKey.wasPressedThisFrame) HelmAction("Cruise");
                if(!weatherInput && Mouse.current is Mouse wheel) ScrollLimiter(wheel);
                if(k.lKey.wasPressedThisFrame) HelmAction("Gear");
                if(k.gKey.wasPressedThisFrame) HelmAction("Ramp");
                if (k.fKey.wasPressedThisFrame) SetStation(Station.Walking);
                if (k.rKey.wasPressedThisFrame) HelmAction("Level");
                if (k.hKey.wasPressedThisFrame) HelmAction("Hover");
                if (k.tKey.wasPressedThisFrame) HelmAction("Warp");
                if (k.jKey.wasPressedThisFrame) HelmAction("Jump");
            }
            if (!Crew.Visiting && !Exterior && Target==null && focus is (Use.Hatch or Use.Dig or Use.ClimbOut) && NeedsService && k.fKey.wasPressedThisFrame)
            {
                damage.Patch();
                Journey.Save(this);
                Notify("Field repair complete. Full service on the freight board.");
            }
            if(!Exterior && !ChangingSeat && (Seat==Station.Walking && Target==null && click ||
                Seat==Station.Window && (k.eKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame))) Interact();
            else if(focus is Use.Cell or Use.Freight && k.fKey.wasPressedThisFrame) UseVehicle();
            else if(focus==Use.Home && !Build.Active && k.fKey.wasPressedThisFrame) NameHome();
            Simulate(k,dt);
        }

        void Simulate(Keyboard k,float dt)
        {
            if(Seat==Station.Window && Crew.SeatBusy(windowSeat)) SetStation(Station.Walking);
            if(!Crew.Visiting)
            {
                // Reversing direction during the closing stroke must leave an exit.
                if(!open && slide>0 && HatchBlocked) RequestHatch(true);
                if (open)
                {
                    float x = transform.position.x;
                    bool crossed = boarding ? x < (Model?2.1f:1.1f) : x > (Model?3.3f:2.65f);
                    if ((doorsLocked || crossed) && !HatchBlocked) RequestHatch(false);
                }
                TickSpaceDoor(dt);
                slide = Mathf.MoveTowards(slide,open ? 1 : 0,dt*.85f);
                MoveHatch();
                CargoRamp?.Tick(this,dt,RampRequested);
                TickTrike(k,dt);
                if(Seat==Station.Walking && !ChangingSeat && !Walk.Floating) Feet.Ride(CargoRamp);
                Flight(k,dt);
            }
            else Blow(dt);
            if(k==null) Walk.Rest();
            Walk.Tick(dt);
            damage.DriftGear(dt);
            LifeSupport(dt);
            if(Seat==Station.Berth && Bunk.Tick(dt,ref yaw,ref pitch)) Seat=Station.Walking;
            weather.Simulate(this,dt);
            Exposure.Tick(this,dt);
            Visor.Tick(this,dt);
            suitSkin?.Show(Visor.Lungs,Visor.Wetness,Outside && !InOrbit);
            pilotSkin?.Show(Visor.Lungs,Visor.Wetness,false);
            Warning.Tick(dt);
            var yoke=Rolled(turnRate,-Bank);
            if(Model) KestrelHelm.Drive(Output,-rollRate/39f,-yoke.y/25f,yoke.x/25f);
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
            Home.Tick(dt);
            TickFreight(dt);
            Pack.Tick(this,dt);
        }

        public static Vector3 HatchTravel(float t) => Vector3.back * (1.146f * Mathf.SmoothStep(0,1,t));

        bool NeedsService => damage.CanPatch;
        public bool InHatch(Vector3 feet) => Model
            ? Mathf.Abs(feet.x-KestrelWalk.Seal)<.55f && Mathf.Abs(feet.z-KestrelWalk.Entrance)<1.15f
            : Mathf.Abs(feet.x-1.83f)<.55f && Mathf.Abs(feet.z+3.32f)<.85f;

        void Focus()
        {
            focus = Use.None;
            Prompt = "";
            if (ChangingSeat || Exterior || Walk.Floating) return;
            if (Seat != Station.Walking)
            {
                focus = Use.Rise;
                Prompt="E   Stand";
            }
            else
            {
                var ray=new Ray(eyes.transform.position,eyes.transform.forward);
                if(AimWreck(ray)) return;
                if(AimCell(ray)) return;
                if(AimBed(ray) || AimVehicle(ray)) return;
                if(AimFreight(ray)) return;
                if(AimHome(ray)) return;
                float reach=Model ? Outside && !steps.CanOpen ? 4.25f : 3.1f : 2.45f;
                bool contact=Physics.Raycast(ray,out var surface,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                bool hit=contact && surface.distance<=2.45f;
                // Once retracted the door is inside its pocket. Keep the aperture
                // addressable, but never let the use ray pass through a partition.
                bool aperture=open && Mathf.Abs(ray.direction.x)>.35f &&
                    (Model?steps.HatchBounds:new Bounds(new(1.83f,1,-3.32f),new(.24f,2.1f,1.12f))).IntersectRay(ray,out float d)
                    && d>0 && d<2.45f && (!hit || surface.distance>d);
                bool grounded=!InOrbit && !WaterSite && !Hovering, space=InOrbit && Model;
                bool recall=Model && steps.ReachShutter(ray,contact?surface.distance:reach);
                if((recall || aperture || hit && surface.collider==seal) && (grounded || open || space || NeedsService))
                {
                    focus=Use.Hatch;
                    if(grounded || open || space) Prompt=DoorsLocked && Crew.Visiting?"Locked at helm":
                        open?"E   Close hatch":space?SpacePrompt(ShipAir.Room.Cabin):!steps.CanOpen?steps.HatchHint:
                        DoorsLocked?"E   Open hatch and unlock":
                        steps.Fallback?"E   Open hatch     Check drop":"E   Open hatch";
                    if(NeedsService && !Crew.Visiting) Prompt+=(Prompt.Length>0?"      ":"")+"F   "+damage.PatchAction;
                }
                else if(ObservedRamp is CargoRamp ramp && ramp.Aim(ray))
                {
                    focus=Use.Stern;
                    bool raising=Crew.Visiting?ramp.Open:RampRequested;
                    bool blocked=raising?RampBlocked:ramp.BlocksLowering(transform.position) || Crew.RampSweepBlocked;
                    Prompt=DoorsLocked && Crew.Visiting?"Locked at helm":
                        blocked ? "Stand clear of the stern ramp" :
                        ramp.Moving ? "E   Reverse stern ramp" :
                        ramp.Open ? "E   Raise and seal stern ramp" :
                        !FreightLanded && !CargoRamp.Airborne(this) ? "Land on dry ground to open the stern" :
                        InOrbit?SpacePrompt(ShipAir.Room.Cargo):
                        DoorsLocked?"E   Lower stern ramp and unlock":"E   Lower stern ramp";
                    if(Winched is Vehicle stray) Prompt+="     R   Winch "+stray.Spec.Callsign+" home";
                }
                else if(hit && Bay.CargoDoor?.CanUse(surface)==true)
                {
                    focus=Use.CargoDoor;
                    Prompt=Bay.CargoDoor.Prompt;
                }
                else if(hit && Bay.Door.CanUse(surface))
                {
                    focus=Use.BayDoor;
                    Prompt=Bay.Door.Prompt;
                }
                else if(Freight?.CarriedBy(FreightPeer) is Shipment held)
                {
                    Prompt=CarryingPrompt(held);
                }
                else if(Cells.Held!=null)
                {
                    if(Cells.AimFloor(ray)) focus=Use.Cell;
                    Prompt=hit && surface.collider.name is "Helm" or "Settee" or "Chart desk" or "Folding seat" or "Berth" or "Berth pillow" ?
                        "Set down the fuel cell first" : Cells.Prompt;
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
                case Use.Dig: DigOut(); break;
                case Use.ClimbOut: ClimbOut(); break;
                case Use.ClimbIn: ClimbIn(); break;
                case Use.Freight: HandleFreight(); break;
                case Use.Cell: HandleCell(); break;
                case Use.Home: HandleHome(); break;
                case Use.Hatch:
                    if(Crew.Visiting) Crew.Act(CrewAction.Hatch,Crew.Me.Aboard);
                    else ToggleHatch();
                    break;
                case Use.ReactorPower: Bay.ToggleReactor(false); break;
                case Use.ReactorBoost: Bay.ToggleReactor(true); break;
                case Use.Isolator: Bay.Toggle(); break;
                case Use.Stern:
                    if(Crew.Visiting) Crew.RequestRamp();
                    else ToggleCargoRamp();
                    break;
                case Use.Vehicle: UseVehicle(); break;
                case Use.CargoDoor:
                    if(Crew.Visiting) Crew.RequestCargoDoor();
                    else Bay.CargoDoor?.Toggle();
                    break;
                case Use.BayDoor:
                    if(Crew.Visiting) Crew.RequestEngineeringDoor();
                    else Bay.Door.Toggle();
                    break;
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

        public bool SealDoors()
        {
            if(Crew.Visiting || Seat!=Station.Helm || Lost ||
                SideHatchOpen && HatchBlocked || RampUnsealed && RampBlocked) return false;
            if(Bay.Door.Open) Bay.Door.Toggle();
            if(Bay.CargoDoor?.Open==true) Bay.CargoDoor.Toggle();
            RequestHatch(false);
            RampRequested=false;
            doorsLocked=true;
            return true;
        }

        public void UnlockDoors()
        {
            if(!Crew.Visiting && Seat==Station.Helm) doorsLocked=false;
        }

        public bool ToggleCargoRamp()
        {
            if(CargoRamp==null || Crew.Visiting) return false;
            if(RampRequested ? RampBlocked : CargoRamp.BlocksLowering(transform.position) || Crew.RampSweepBlocked)
            {
                Notify(Walk.Bars(Lifeline.Rail.Stern) ? "Step inside. The line is on the stern rail." : "Clear the stern ramp");
                return false;
            }
            if(!RampRequested && !CargoRamp.CanDeploy(this))
            {
                Notify(FreightLanded ? "Something solid is blocking the stern ramp" :
                    CargoRamp.Airborne(this) ? "Clear the stern deployment path" : "Land on dry ground first");
                return false;
            }
            if(!RampRequested && InOrbit && CargoRamp.Safe) return OpenToSpace(ShipAir.Room.Cargo);
            if(!RampRequested)
            {
                doorsLocked=false;
                if(FreightLanded && !CargoRamp.Footed) Notify("Lowering ramp   Check the step");
            }
            RampRequested=!RampRequested;
            return true;
        }

        void ToggleHatch()
        {
            if(!open && InOrbit && Model) { OpenToSpace(); return; }
            if (!open && (InOrbit || WaterSite || Hovering)) return;
            if(!open && !steps.CanOpen)
            {
                steps.Deploy();
                Notify(steps.HatchHint,1.5f);
                return;
            }
            if (open && HatchBlocked)
            {
                Notify(Walk.Bars(Lifeline.Rail.Hatch) ? "Step inside. The line is on the hatch rail." : "Step clear of the hatch.");
                return;
            }
            if(!open) doorsLocked=false;
            RequestHatch(!open);
        }

        void RequestHatch(bool value)
        {
            if(open==value) return;
            if(value) boarding=Outside;
            open=value;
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
            if(Seat==Station.Helm && walking)
                Debug.Log($"Helm exit at {Time.time:F2}s, F pressed {Keyboard.current?.fKey.wasPressedThisFrame==true}, speed {PilotSpeed:F1} m/s, legs {damage.LegsIntact}, tumbling {Local.Tumbling}");
            if(next!=Seat) sounds.Chair(!walking);
            bool slowing=Seat==Station.Helm && walking && Powered && (InOrbit ? !Path.OrbitSafe : Hovering) &&
                !Cruising && !Holding && !Route.Active && !Route.Assisting && PilotSpeed>SlowestCruise;
            Seat = next;
            eyes.fieldOfView = ViewAngle;
            motor.enabled = walking && !Feet.GravityWalk;
            if (suit) suit.gameObject.SetActive(walking && !ChangingSeat);
            until=0;
            if(slowing) Notify("THE SHIP IS NOT CRUISING. PRESS Z AT THE HELM TO KEEP GOING",5);
            Focus();
        }

        internal void SetFastOrbit(bool fast) => Warp=fast && InOrbit && Path.OrbitSafe && !Route.Active && !CrewOutside ? 30 : 1;

        public void IsolateDrive()
        {
            if(Route.Active) return;
            if(Route.Assisting) Route.CancelAssist(this);
            Leveling=Holding=Cruising=ThrustCut=false;
            Warp=1;
            if(EngineOn) sounds.Ignition(false);
            EngineOn=false;
        }

        public void HelmAction(string action)
        {
            if (Seat!=Station.Helm || Lost) return;
            if(Route.Active)
            {
                if(action=="Jump")
                {
                    Path=Route.Drop(Path);
                    EndTransfer();
                    Route.Observe(Path,Attitude,Crew?.Active==true?Warp:1);
                }
                return;
            }
            if(!Power.Live) return;
            if(action=="Ramp")
            {
                if(CargoRamp==null || Crew.Visiting) return;
                bool was=RampRequested;
                // In orbit the first press only lets the air out, and says so itself.
                if(ToggleCargoRamp() && was!=RampRequested)
                {
                    if(!RampRequested || CargoRamp.Footed) Notify(RampRequested?"Opening the stern ramp":"Closing the stern ramp",2);
                    SwitchSound(RampRequested);
                }
                return;
            }
            if(CrewOutside && action is ("Engine" or "Hover" or "Warp" or "Level" or "Jump" or "Cruise"))
            {
                Notify(DrivesLocked);
                return;
            }
            if(action=="Jump" && Map.LocalGuidance(this) && !Route.OrbitalHop)
            {
                Notify("LOCAL DEPOT  /  M TO CHANGE COURSE");
                return;
            }
            if(action=="Jump" && !Route.DestinationSet && !Route.OrbitalHop)
            {
                Notify(ChooseWorld);
                return;
            }
            if(Route.Assisting && action is ("Jump" or "Hover" or "Warp" or "Engine" or "Level" or "Cruise"))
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
                // A restart during rundown retains the rotation already in the drive.
                EngineOn=true;
                sounds.Ignition(true);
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
                    Holding=Cruising=false;
                }
                SetFastOrbit(Warp==1);
                Notify(Warp==1 ? "TIME   1×" : "30×   T TO RESUME",1.8f);
                return;
            }
            if (action=="Increase" || action=="Decrease")
            {
                SetLimiter(Limiter+(action=="Increase"?1:-1)/WheelSteps);
                return;
            }
            if (!EngineOn) { Notify("IGNITION REQUIRED"); return; }
            if(action=="Cruise")
            {
                if(!InOrbit && (!Hovering || Local.Sprung || Waterborne)) { Notify("LIFT OFF FIRST"); return; }
                Cruising=!Cruising;
                Holding=urged=false;
                cruiseSpeed=CourseSpeed;
                Warp=1;
                if(Cruising) Notify($"CRUISE {CruiseText}. YOU CAN LEAVE THE HELM",4);
                return;
            }
            if(action=="Level")
            {
                if(Hovering || InOrbit)
                {
                    mouseAim=Vector2.zero;
                    Leveling=!Leveling;
                }
                return;
            }
            if(action=="Hover")
            {
                ThrustCut=Cruising=false;
                Warp=1;
                if(InOrbit || Hovering) Holding=!Holding;
                else
                {
                    Lift();
                    Holding=Local.Active;
                }
                return;
            }
            if(action=="Jump" && DoorOpen) { Notify("SEAL REQUIRED FOR WARP"); return; }
            if(action!="Jump") return;
            if(!InOrbit) { Notify("CLIMB ABOVE ATMOSPHERE"); return; }
            if(PowerPercent<Transfer.WarpReserve) { Notify("LOW WARP RESERVE"); return; }
            if(!systems.IsOn("Instruments")) { Notify("ENABLE INSTRUMENTS"); return; }
            Route.Observe(Path,Attitude,Crew?.Active==true?Warp:1);
            if(Route.WaitRequired && !Route.CanWait)
            {
                Notify(Route.Eclipsed?"DESTINATION IN ECLIPSE":"ROUTE BLOCKED");
                return;
            }
            Holding=Leveling=Cruising=false;
            Warp=1;
            if(Route.Aligned && Route.Clear)
            {
                if(Route.Begin(Path,Rotation))
                {
                    GearDown=false;
                    StopTurn(Rotation);
                    sounds.Warp(true);
                }
            }
            else if(!Route.RequestAssist(this)) Notify("ROUTE BLOCKED");
        }

        void EndTransfer()
        {
            Warp=1;
            StopTurn(Route.Orientation);
            sounds.Warp(false);
        }

        public void StopTurn(Quaternion safe)
        {
            Orient(safe);
            turnRate=mouseAim=Vector2.zero;
            RollCommand=rollRate=0;
        }

        // Turns between the picture the pilot sees and the horizon's axes, for
        // (nose right, nose down). Rolled over, right in the cabin is left on the chart.
        static Vector2 Rolled(Vector2 turn,float bank)
        {
            float c=Mathf.Cos(bank*Mathf.Deg2Rad), s=Mathf.Sin(bank*Mathf.Deg2Rad);
            return new(c*turn.x+s*turn.y,c*turn.y-s*turn.x);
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
            if(Manifest.Unsecured || Crew.RampBlocked || VehicleLeft!=null)
            {
                Notify(Manifest.Unsecured?"SECURE OR RETURN CARGO":VehicleLeft is Vehicle stray?$"{stray.Spec.Callsign.ToUpperInvariant()} OUTSIDE   WINCH IT IN AT THE RAMP SWITCH":"CREW AT STERN",1.5f);
                return;
            }
            ThrustCut=false;
            Local.Lift();
            if(!Local.Lifting) return;
            sounds.Lift();
            if(Cells.LeftOutside() is >0 and int left) Notify(left==1?"Fuel cell left outside":$"{left} fuel cells left outside",4);
        }

        void Flight(Keyboard k, float dt)
        {
            EngineSpool=DriveResponse.Step(EngineSpool,EngineOn,dt);
            bool pilot=k!=null && Seat==Station.Helm;
            bool descend=pilot && (k.cKey.isPressed || k.leftCtrlKey.isPressed);
            float lift=pilot?(k.spaceKey.isPressed?1:0)-(descend?1:0):0;
            if(lift>0 && !InOrbit && !Hovering && DriveReady) Lift();
            if(pilot && k.spaceKey.wasPressedThisFrame) ThrustCut=false;
            Guard(pilot?k:null);
            bool water=Waterborne;
            bool control=pilot && DriveReady && !Route.Active && !CrewOutside && (InOrbit || Hovering || water);
            var before=Rotation;
            float oldHeight=Altitude;
            var stick=control?new Vector2((k.rightArrowKey.isPressed?1:0)-(k.leftArrowKey.isPressed?1:0),
                (k.downArrowKey.isPressed?1:0)-(k.upArrowKey.isPressed?1:0)):Vector2.zero;
            float roll=control?(k.qKey.isPressed?1:0)-(k.eKey.isPressed?1:0):0;
            RollCommand=roll;
            float axis=control?(k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0):0;
            float side=control?(k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0):0;
            if(!control || water) lift=0;
            // A held climb key at warp confirmation must not immediately cancel the turn.
            if(pilot && Route.Assisting && !k.spaceKey.wasPressedThisFrame && !k.cKey.wasPressedThisFrame &&
                !k.leftCtrlKey.wasPressedThisFrame) lift=0;
            // X overrides every other hand on the controls and leaves a hover.
            bool braking=control && k.xKey.isPressed;
            if(braking)
            {
                axis=side=lift=0;
                Holding=true;
                ThrustCut=false;
            }
            bool translating=axis!=0 || side!=0 || lift!=0;
            bool steering=stick!=Vector2.zero || roll!=0;
            if(translating) Holding=false;
            if(axis<0 || braking || Route.Assisting || !Powered || !InOrbit && !Hovering || water) Cruising=false;
            if(translating || steering || braking) Warp=1;
            if(steering || !control || Route.Assisting) Leveling=false;
            if(!control || pointer.Free || Exterior || Route.Assisting || Leveling) mouseAim=Vector2.zero;
            float response=Settings.steering;
            // The nose goes where the pilot sees the mouse or key push it, however
            // far a tumble has rolled the ship.
            var demand=Rolled(Vector2.ClampMagnitude(stick*25+mouseAim*3.2f,34)*response,Bank);
            float bankDemand=roll*39*response;
            // Water resists a turning hull. It answers late and swings slowly.
            if(water)
            {
                demand.x*=.36f;
                mouseAim.y=0;
            }
            bool resting=!InOrbit && (!Hovering || Local.Settling);
            bool trim=Holding && !InOrbit && !steering && mouseAim.sqrMagnitude<.001f;
            if(Local.Tumbling) Leveling=Holding=false;
            if(!Local.Tumbling && ((resting && !Local.HullRest && !Local.Sprung) || Leveling || trim))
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
            Route.Guide(this,dt,Seat!=Station.Helm || steering || translating || braking,ref demand,ref bankDemand);
            Torque=Vector2.ClampMagnitude(Rolled(demand-turnRate,-Bank)/23,1);
            RollTorque=Mathf.Clamp((bankDemand-rollRate)/31,-1,1);
            var mass=Mass;
            float responseScale=resting || Route.Assisting || Leveling || trim ? 1 : mass.TurnScale;
            float alpha=1-Mathf.Exp(-dt*4.8f*responseScale);
            turnRate=new(Mathf.Lerp(turnRate.x,demand.x,water?.35f*alpha:alpha),Mathf.Lerp(turnRate.y,demand.y,alpha));
            rollRate=Mathf.Lerp(rollRate,bankDemand,alpha);
            if(mouseAim.sqrMagnitude>0) mouseAim=Vector2.MoveTowards(mouseAim,Vector2.zero,turnRate.magnitude*dt);
            var a=Attitude+turnRate*dt;
            Attitude=new(Mathf.DeltaAngle(0,a.x),Mathf.Clamp(a.y,-90,90));
            Bank=Mathf.DeltaAngle(0,Bank+rollRate*dt);
            // The ground holds the hull. It can be pulled out but not turned.
            if(Local.Embedded) StopTurn(before);
            if(!InOrbit && Local.Rotating)
            {
                // Do not feed impact angular momentum through the stick response.
                // Preserve pilot input and let contact friction arrest the spin.
                var hull=Quaternion.Euler(Attitude.y,Attitude.x,Bank);
                Orient(Local.ContactTurn(dt)*hull);
            }
            Translation=Vector3.zero;
            // Cruise holds W down, even after the pilot leaves the chair.
            var input=new Vector3(side,lift,axis!=0 ? axis : Cruising && !Holding && !Local.Lifting && !Local.Sprung ? 1 : 0);
            FlightInput=input;
            Boost(control && k.leftShiftKey.isPressed && !Route.Assisting && !Planted(input) &&
                (input!=Vector3.zero || Holding && PilotSpeed>1),
                pilot && k.leftShiftKey.wasPressedThisFrame);
            if(Cruising) SetPace(axis>0 || Boosting);
            ExplainBoost(control && k.leftShiftKey.isPressed && !Route.Assisting && !Holding && input==Vector3.zero,dt);
            float speed=PilotSpeed, along=CourseSpeed;
            AtLimit=InOrbit && input.z>0 && along>=SpeedCap && along>.98f*speed;
            limitHeld=!InOrbit && Hovering && axis>0 && Limiter<1 && !Boosting && along>.97f*SpeedCap ? limitHeld+dt : 0;
            float load=Demand(input,dt);
            if(InOrbit && (input.sqrMagnitude>0 || !Path.OrbitSafe)) Warp=1;
            float elapsed=dt*Warp;
            double? epoch=Crew?.Active==true?BinarySystem.Time:null;
            Debris.Before(this);
            if(Route.Active)
            {
                Path=Route.Advance(Path,dt,epoch);
                if(Route.Active) StopTurn(Route.Orientation);
                else EndTransfer();
            }
            else if(InOrbit)
            {
                Translation=AtLimit ? new(side,lift,0) : input;
                float course=ProximityFlight.Fly(Path,Rotation,input,SpeedCap,Holding,elapsed,epoch:epoch,spool:EngineSpool,
                    accelerationScale:mass.AccelerationScale*BoostGain,dragScale:mass.DragScale,boost:Boosting);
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
                    Route.LeaveOrbit();
                    Route.CancelAssist(this);
                }
            }
            else
            {
                if(Hovering && DriveReady)
                {
                    float liftJets=lift!=0 ? .88f*lift : .5f*(1-Mathf.InverseLerp(550,9800,Altitude));
                    float free=Local.DriveShare;
                    Translation=new(side*free,liftJets,input.z*free);
                }
                bool active=Hovering;
                Local.Tick(this,input,dt,before,mass);
                if(Hovering) FollowCourse(Local.CourseChange);
                if(Local.TakeRelease())
                {
                    Leveling=true;
                    Notify("CLEAR OF THE GROUND",2);
                }
                if(Waterborne) Translation=Local.WaterJets;
                else if(Hovering && Holding) Translation+=Local.HoldJets;
                // Idle on a hard landing before the flight controller can
                // drive the skidding ship back to its cruising speed.
                if(active && !Hovering && !Local.Offshore && damage.LegsIntact<4)
                    Debug.Log($"Damaged landing at {Time.time:F2}s on {OceanWorld.Name(OceanWorld.World)}, deck {Local.Position:F2}, attitude {Rotation.eulerAngles:F1}, legs {damage.LegsIntact}, station {Seat}");
                if(active && (!Hovering || Local.HardLanding))
                {
                    Holding&=Waterborne;
                    Leveling=Cruising=false;
                    ThrustCut=Local.HardLanding;
                }
                // Shoes on the ground end cruise, or it would tear them loose again.
                else if(Local.Sprung && Hovering && !Local.Lifting && lift<=0) Cruising=false;
                // This is only a change of reference frame. Even a vertical ballistic
                // climb can reach open space and a visible warp destination.
                if(Hovering && Local.Position.y>=Squall.AtmosphereTop)
                {
                    Path=Local.Exit();
                    InOrbit=true;
                }
            }
            if(!epoch.HasValue) BinarySystem.Advance(elapsed);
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
            if(InOrbit) Route.Observe(Path,Attitude,Crew?.Active==true?Warp:1);
            else if(Altitude>2400) Route.Track(Latitude,SurfaceAngle,Altitude);
            if((oldHeight<Squall.AtmosphereTop)!=(Altitude<Squall.AtmosphereTop) && envelope)
                switches.Strike(envelope,Settings.ambience*.56f);
            float spooled=DriveResponse.Pressure(EngineSpool);
            Output=Mathf.MoveTowards(Output,EngineOn?(.045f+.955f*load)*spooled:0,dt*1.2f);
            MixEngine(dt);
            // The reactor can bring a dead bus back online. Restore cabin
            // circuits on recovery, leaving propulsion for the pilot to restart.
            bool live=Power.Live;
            Home.Exchange(dt);
            float services=systems.LoadKW+Fauna.Detector.LoadKW+(Route.Active?6400:0)+BoostKW*surge;
            Power.Tick(elapsed,services,EngineOn,DriveReady?Output:0,Translation.magnitude+Torque.magnitude+Mathf.Abs(roll));
            if(live!=Power.Live)
            {
                if(!Power.Live)
                {
                    EngineOn=false;
                    sounds.Ignition(false);
                    Warp=1;
                    Holding=Leveling=Cruising=false;
                    Route.CancelAssist(this);
                }
                systems.Apply();
            }
        }

        void MixEngine(float dt)
        {
            float transmission=sounds.DriveTransmission(out float cutoff);
            float spool=DriveResponse.Pressure(EngineSpool);
            float level=spool*transmission*Settings.engine*(Route.Active?.14f:1);
            float fade=1-Mathf.Exp(-12*dt);
            float roar=(.18f+.68f*Mathf.Sqrt(Output)+.12f*surge)*level;
            if(!Exterior && !Outside) roar=EngineFeedback.Settle(ref engineHeard,roar,dt,Aboard);
            engines.volume=Mathf.Lerp(engines.volume,roar,fade);
            engines.pitch=.41f+.24f*spool+Output*.78f+.14f*surge;
            starter.volume=.48f*level;
            starter.pitch=.76f+.24f*spool;
            engineFilter.cutoffFrequency=Mathf.Lerp(engineFilter.cutoffFrequency,cutoff,fade);
            if(EngineSpool==0 && !EngineOn)
            {
                if(engines.isPlaying) engines.Stop();
                if(starter.isPlaying) starter.Stop();
            }
        }

        // Fit the projection before terrain avoidance. Use the unzoomed lens
        // so the inspection control can still magnify a detail on the hull.
        float FreightView(Vector3 target,Quaternion view,CargoRamp ramp)
        {
            float distance=32;
            var inverse=Quaternion.Inverse(view);
            float vertical=.9f*Mathf.Tan(ViewAngle*Mathf.Deg2Rad*.5f);
            float horizontal=vertical*eyes.aspect;
            void Corner(float width,float y,float z)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    var p=inverse*(new Vector3(side*width,y,z)-target);
                    float needed=Mathf.Max(Mathf.Abs(p.y)/vertical,Mathf.Abs(p.x)/horizontal);
                    distance=Mathf.Max(distance,needed-p.z);
                }
            }
            Corner(2.65f,-.47f,-17.6f);
            Corner(2.65f,3.44f,-17.6f);
            Corner(7.25f,-.42f,-12.7f);
            Corner(7.25f,4.85f,-12.7f);
            Corner(1.4f,-1,15.6f);
            Corner(1.4f,3,15.6f);
            if(!ramp.Safe) Corner(2,ramp.Tip.y,ramp.Tip.z);
            return distance;
        }

        // The keys belong to the ship. Seen from ahead, its left is on the right.
        internal bool FacingBow => Exterior && Mathf.Cos(azimuth*Mathf.Deg2Rad)<0;
        internal bool UpsideDown => !InOrbit && Hovering && (Rotation*Vector3.up).y<-.17f;

        void UpdateView(float dt)
        {
            Feet.ShowHelmet(Exterior);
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
                var center=level*(Vector3.up*(1-seaCameraOffset+Local.SurfaceRise));
                var view=level*Quaternion.Euler(elevation,azimuth,0);
                Vector3 direction=view*Vector3.back;
                float distance=ObservedRamp is CargoRamp ramp ? FreightView(center,view,ramp) : Model?30:16;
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

        public void LifeSupport(float dt)
        {
            if(!(dt>0) || !float.IsFinite(dt) || Paused && Crew?.Active!=true || Lost) return;
            bool outside=Outside;
            // The captain owns the cabin atmosphere. Every player still
            // breathes from and recharges their own bottle during a visit.
            bool visiting=Crew?.Visiting==true;
            if(!visiting) SimulateAir(dt);
            RefreshAir();
            bool pumping=Pumping;
            sounds.CabinCycle(Atmosphere.Pumping(AirRoom),Atmosphere.Oxygen(AirRoom)>=MinimumAir);
            bool filling=!OnSuit && pumping && CabinOxygen>=80;
            RefillingSuit=filling && suitSeconds<SuitCapacity;
            // The compressor of a home slows with the rest of its air.
            double pace=HomeRoom!=null?Home.Here.Power.Share:1;
            DrinkingAir=RefillingSuit || filling && Pack.Room>0;
            double demand=OnSuit?dt*(1+Exposure.SuitDrain):0;
            demand=Tethered(dt,demand);
            if(OnSuit)
            {
                suitSeconds=System.Math.Max(0,suitSeconds-demand);
                // The spare opens by itself at the last breath.
                if(suitSeconds<=0 && Pack.Draw(SuitCapacity) is >0 and double spare)
                {
                    suitSeconds=spare;
                    Notify("Spare air open",3);
                    SwitchSound(true);
                }
            }
            else if(RefillingSuit)
                suitSeconds=System.Math.Min(SuitCapacity,suitSeconds+pace*dt*SuitCapacity/RefillTime);
            else if(filling && Pack.Room>0) Pack.Fill(pace*dt*SuitCapacity/RefillTime);

            Recovery = Mathf.MoveTowards(Recovery,0,dt*.85f);
            if(!outside || Lost) return;
            // In orbit a line holds whoever leaves the deck. See Spacewalk.
            if(InOrbit) return;
            // The deck can be many metres above a dry valley, and its
            // up axis tilts with the landed ship.
            var offset=Rotation*transform.position;
            var altitude=Local.Position.y+offset.y;
            double east=Latitude*OceanWorld.Radius+offset.x;
            double north=SurfaceAngle*OceanWorld.Radius+offset.z;
            if(altitude>OceanWorld.Waterline(east,north)-OpenOcean.Draft-6 ||
               OceanWorld.TryGround(east,north,out _)) return;
            if(!visiting) open=false;
            Mounted?.ReleaseRider();
            Rescue();
        }
    }
}
