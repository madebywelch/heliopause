using UnityEngine;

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
        bool swiftRise;
        Vector2 riseTurn;
        public float RollTorque {get; private set;}
        public float RollCommand {get; private set;}
        public FlightSettings Settings {get;set;}=new();
        public AudioSource switches;
        public AudioClip splash;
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
        internal GroundTool Cutter {get;private set;}
        internal FoamYard Foam {get;private set;}
        public StormExposure Exposure {get;}=new();
        internal Visor Visor {get;}=new();
        internal Elements Elements {get;}=new();
        Waters waters;
        internal Waters Waters => waters??=new Waters(this);
        public Footing Feet {get; private set;}
        public FaunaField Fauna {get; private set;}
        public BoardingSteps steps;
        public double SurfaceAngle => InOrbit?Path.Angle:Local.Longitude;
        public bool ChangingSeat => chairView!=null || standing>0 || Passing || Bunk?.Moving==true;
        public void SwitchSound(bool engaged)
        {
            if(sounds) sounds.Panel(engaged,Seat!=Station.Helm);
        }
        public void Refused()
        {
            if(sounds) sounds.Refused();
        }
        // The worlds this pilot has set a foot on, one bit for each.
        internal int Walked;
        public AudioClip boot, gravel;
        public AudioSource foley, engines;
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
        // Among orbiting rocks the ground is no reference. Speed and
        // the flight display then count from the rocks.
        public Vector3 PilotVelocity => InOrbit ? Path.LocalVelocity-(Debris.Traffic??Vector3.zero) : Local.Velocity;
        public float VerticalSpeed => PilotVelocity.y;
        public float PilotSpeed => PilotVelocity.magnitude;
        public PowerSupply Power { get; private set; } = new();
        public float PowerPercent => Power.Percent;
        public float PowerDraw => Power.Draw;
        public bool GearDown {get;private set;}=true;
        bool gearApproachWarned;
        internal bool GearApproach => !GearDown && !GearBlocked && !InOrbit && Hovering && !WaterSite &&
            !Local.Lifting && !Local.HullRest && !Local.Tumbling && Local.Clearance<40 && VerticalSpeed<0;

        void GearWarnings()
        {
            // Braking to a hover or crossing a ridge is still the same approach.
            if(InOrbit || !Hovering || Local.Clearance>60) gearApproachWarned=false;
            if(!gearApproachWarned && GearApproach)
            {
                gearApproachWarned=true;
                sounds.GearWarning();
            }
        }

        // Only a ship without a single whole leg has nothing to move.
        public bool GearBlocked => damage.LegsIntact==0;
        // The legs run out under the lying ship, or fold and let her down.
        internal bool Jacking { get; private set; }
        void Jack()
        {
            if(!Jacking) return;
            var legs=damage.skin.GetComponent<LandingGear>();
            if(!legs || !legs.Moving && !(GearDown && Local.LegsBear(this)) || InOrbit || Afloat || Local.Clearance>4) Jacking=false;
        }
        public float Bank {get;private set;}
        public Quaternion Rotation => Quaternion.Euler(Attitude.y,Attitude.x,Bank)*Local.SeaRotation;
        public readonly HelmPointer pointer=new();
        public bool Exterior {get;private set;}
        float azimuth, elevation, seaCameraOffset;
        Quaternion observerFrame=Quaternion.identity;
        bool followImpact;
        float engineHeard, idled, appeared=-1000;
        // The drive's own level, before it gives way to a warning.
        internal float engineTone;
        float steadySeconds, steadyBurn;
        bool surging;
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
        public bool Lost => damage.Debris || crushed;
        internal bool ShowingRestart => Lost && !Paused && !AtTitle && (!damage.Debris || Time.time-damage.LossTime>=4);
        bool crushed;
        internal void CrashKilled() => crushed=true;

        public Weather weather;
        public Transform hatch, suit, pilot;
        public Collider seal;
        public enum Station { Walking, Window, Helm, Berth, Riding }
        public Station Seat { get; private set; }
        static Vector3 HelmEye => Kestrel.Active?KestrelHelm.Eye:new(0,1.36f,.055f);
        static float HelmPitch => Kestrel.Active?KestrelHelm.Pitch:.6f;
        internal bool ReadingPanel => Board?.Naming==true || AimedPanel!=null && Inventory.OnFoot(this) &&
            !Build.Active && !Hands.ToolRing && !Pack.Scanner.Aiming && !Exterior;
        float ViewAngle => Seat switch
        {
            Station.Helm => Settings.viewSeat>0 ? Settings.viewSeat : Mathf.Clamp(Camera.HorizontalToVerticalFieldOfView(72,eyes.aspect),52,87),
            // Sitting by the window and riding have always seen a little more.
            Station.Window => Settings.viewFoot+2,
            Station.Riding => Settings.behind ? Settings.viewFoot-8 : Settings.viewFoot+12,
            _ => Settings.viewFoot
        };
        // The suit's own little pump, at work in good open air, takes five times as long.
        const double RefillTime=60, OpenRefill=300, CabinEndurance=600;
        double SuitCapacity => Outfits.Of(outfit).Tank;
        const float MinimumAir=OutsideAir.Least;
        double suitSeconds=Items.Bottle, cabinOxygen=100;
        bool scant; // He has been told how little air is left.
        public float Air => SuitCapacity==0?100:(float)(100*suitSeconds/SuitCapacity);
        public float SuitSeconds => (float)suitSeconds;
        // The last breath is left to the suit, which reaches for a spare cartridge then.
        internal void SpendAir(double seconds) => suitSeconds=System.Math.Max(System.Math.Min(suitSeconds,.01),suitSeconds-seconds);
        public float CabinOxygen => (float)cabinOxygen;
        public bool OnSuit { get; private set; }
        internal bool RefillingSuit { get; private set; }
        internal bool DrinkingAir { get; private set; }
        public bool Paused { get; private set; }
        bool Reporting => GetComponent<Snapshots>() is { Reviewing:true } or { Framing:true };
        // An open pack or locker takes the controls. The world goes on.
        internal bool Halted => Paused && !Pack.Open;
        // The deck is judged by where the boots are. Adrift they can point anywhere,
        // also through the roof, and nobody out there is ever inside.
        public bool Outside => Walk?.State==Spacewalk.Phase.Adrift || Fall?.Active==true || OutsideHull;
        internal bool OutsideHull => Model ?
            ObservedHull.Walls.Outside(transform.position) : Engineering.Outside(transform.position);
        public bool InOrbit {get;private set;}
        public SternGate CargoRamp {get;private set;}
        public SternGate ObservedRamp => Crew?.Visiting==true ? Crew.VisitingRamp : CargoRamp;
        public bool RampRequested {get;private set;}
        public bool RampUnsealed => ObservedRamp is { Safe:false } || (RampRequested && Crew?.Visiting!=true);
        public bool SideHatchOpen => open || slide>0;
        internal bool HatchRequested => open;
        public bool DoorsLocked => Crew?.Visiting==true ? Crew.VisitingLocked : doorsLocked;
        public bool HatchBlocked => InHatch(transform.position) || Walk?.Bars(Lifeline.Rail.Hatch)==true || Crew?.HatchBlocked==true;
        public bool RampBlocked => ObservedRamp is SternGate gate &&
            (gate.Blocked(transform.position) || Walk?.Bars(Lifeline.Rail.Stern)==true || Crew?.RampBlocked==true || VehicleOnRamp);
        public bool DoorOpen => SideHatchOpen || RampUnsealed;
        public float HatchAperture => Mathf.SmoothStep(0,1,slide);
        public string Prompt { get; private set; } = "";
        internal bool LineAirLow => Walk.AirLeft<Spacewalk.Caution(Outfit);
        internal bool AirWarning => OnSuit && (Walk.Floating || Walk.State==Spacewalk.Phase.Clipped
            ? !Walk.Left && LineAirLow
            : scant && Pack.Reserve<=0);

        public Orbit Path { get; private set; } = new();
        public int Warp { get; private set; } = 1;
        public float Progress => Mathf.Clamp01(Altitude/ProximityFlight.OrbitHeight);
        public float Recovery { get; private set; }
        const float Height = 1.62f;
        CharacterController motor;
        Vector3 closed;
        float yaw, pitch, slide;
        bool open;
        bool doorsLocked;
        PilotSeat pilotSeat;
        internal Transform DeskPilot => Model ? null : pilotSeat?.body;
        SuitSkin deskSkin;
        SuitFinish suitFinish;
        SuitSkin suitSkin, pilotSkin;
        Vector3 windowSeat;
        float WindowYaw => Model ? KestrelLounge.Yaw(windowSeat) : 90;
        enum Use { None, Return, Earth, ClimbOut, ClimbIn, Freight, Stern, Hatch, Desk, Chair, Berth, Rise, Isolator, BayDoor, CargoDoor, ReactorPower, ReactorBoost, Cell, Vehicle, Home, Crane, Printer, Foam, Closet, Roof, Sedge, Dung, Tripod, Parked, Tray, Keeper, Sleep, Shells, Pile, Shelf, Glass }
        Use focus;
        RaycastHit engineeringHit;

        void Start()
        {
            OceanWorld.World=0;
            GroundLog.Reset();
            Strata.BaySchist=false;
            TestFlight=nextDeparture==Departure.Test;
            if(TestFlight) LifeLedger.Clear();
            BinarySystem.Reset();
            // Prepare the landing that the session will use. An explicit seed
            // reproduces a flight without changing the planet.
            var key=System.Environment.GetEnvironmentVariable("HELIOPAUSE_SITE_SEED");
            bool named=uint.TryParse(key,out uint seed);
            if(!named) seed=Application.isBatchMode?1u:FreshSeed();
            bool preview=nextSite.HasValue;
            // Without a saved flight a new journey is what most will choose, so its place is made ready.
            if(!named && !Application.isBatchMode && !Journey.Available && Fleet.Active==ShipType.Swift && !LandingSite.Varied) seed=LandingSite.First;
            seed=nextSite??seed;
            nextSite=null;
            siteSeed=seed;
            bool saved=nextDeparture==Departure.Resume || !Application.isBatchMode && !named && !preview && Journey.SavedShip==Hull;
            SelectTerrain(saved ? Journey.Terrain : TerrainFor(nextDeparture));
            Strata.StandingSchist=ReliefMap.Revision is 2 or 3;
            if(!saved || !StandAtPort())
            {
                var site=LandingSite.Find(seed);
                Drill.Open(site);
                Local.Park(site);
                StopTurn(site.Pose);
                Debug.Log(System.FormattableString.Invariant($"Vesper landing seed {seed} at {site.East:F2}, {site.North:F2} m"));
                Sun=SolarSystem.Observe(this);
            }
            Settings=FlightSettings.Read();
            Manifest.ReadBalance(false);
            engineFilter=engines.GetComponent<AudioLowPassFilter>();
            // A ship with a recording of her own plays it instead of the shared turbine.
            var ownEngine=Resources.Load<AudioClip>($"Ship/Engine{Hull.Name}");
            if(ownEngine) engines.clip=ownEngine;
            Settings.ApplyVolume();
            PictureOptions.Install(this);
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
            Fall=new Overboard(this,motor);
            PilotBody.Install(this);
            if(suit) pilotSeat=PilotSeat.Install(this);
            if(DeskPilot) deskSkin=new SuitSkin(DeskPilot);
            if(suit) suitSkin=new SuitSkin(suit);
            if(pilot) pilotSkin=new SuitSkin(pilot);
            if(Model)
            {
                Power=new(new Reactor());
                if(Model.Rig is ShipRig rig)
                {
                    joinery.BindRig(rig,Model);
                    if(Hull.Ramped) CargoRamp=new DrayRamp(rig);
                    Joints=new(rig,Hull);
                    Skylight=RoofWindow.Of(this,rig);
                    HullLevels.Install(this,Model);
                }
                else Interior=new KestrelInterior(this,Model);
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
            if(suit) StartCloset();
            Lookout=new Lookout(this);
            Tools=new HeldTools(this);
            Pack.GroundDrop=TryDrop;
            Cutter=new GroundTool(this);
            Cutter.Said+=text=>Notify(text);
            Foam=new FoamYard(this);
            if(Application.isEditor && Application.isBatchMode && !preview)
            {
                weather.Airflow.StartAt(true,Latitude,SurfaceAngle);
                SetPaused(false);
            }
            else ShowDeparture();
            if(StartCheckRequested()) StartCoroutine(CheckSwiftJourney());
        }

        public ShipType PreviewShip => Fleet.Active;
        public bool AtTitle { get; private set; }
        public bool TitleSettings { get; set; }
        Vector3 cabinEye;
        Quaternion cabinLook;
        float cabinFov;

        // The same hull and ground can belong to a different flight.
        internal void ClearScan()
        {
            if(weather) weather.Minerals.Clear();
            Fauna?.Detector.Reset();
            if(avionics) avionics.ResetScan();
        }

        public void OpenTitle()
        {
            if(AtTitle) return;
            ClearScan();
            cabinEye=eyes.transform.localPosition;
            cabinLook=eyes.transform.localRotation;
            cabinFov=eyes.fieldOfView;
            Pack.Hide();
            AtTitle=true;
            weather.DebugPanel.Clear();
            SetPaused(true);
            if(suit) suit.gameObject.SetActive(false);
            if(pilot) pilot.gameObject.SetActive(false);
            MeetWeather();
            OpenPicture();
        }

        // A flight begins in the weather that its landing site has at that hour. Only
        // the checks choose: a site they name comes with its calm hour, or its storm.
        static bool? staged;
        const int Day=86400;
        void MeetWeather()
        {
            weather.StormSound.Stop();
            weather.shower.Clear();
            bool? storm=staged ?? (System.Environment.GetEnvironmentVariable("HELIOPAUSE_SITE_SEED")!=null || Application.isBatchMode || siteSeed==LandingSite.First ? false : null);
            if(storm is bool chosen) weather.Airflow.StartAt(chosen,Latitude,SurfaceAngle);
            else weather.Airflow.Seek(OceanWorld.SiteSeed(OceanWorld.World,unchecked((int)siteSeed),97)%Day,0,OceanWorld.Point(Latitude,SurfaceAngle));
        }

        public void StageWeather(bool storm)
        {
            staged=storm;
            if(AtTitle) MeetWeather();
        }

        internal Outfit StartingOutfit => Hull==ShipType.Swift ? Outfit.Clothes : Outfit.Field;

        public void BeginSession()
        {
            if(!AtTitle) return;
            // Time spent reading the controls does not count.
            MeetWeather();
            if(!Boarding) spent=true;
            AtTitle=TitleSettings=Poor=false;
            appeared=Time.time;
            if(Boarding) eyes.enabled=true; else ClosePicture();
            Wear(StartingOutfit);
            breathing=default;
            suitSeconds=SuitCapacity;
            FurnishCloset();
            Pack.Reset();
            Route.LeaveOrbit();
            eyes.transform.SetLocalPositionAndRotation(cabinEye,cabinLook);
            eyes.fieldOfView=ViewAngle;
            if(suit) suit.gameObject.SetActive(true);
            SetPaused(false);
        }

        const string ChooseWorld="OPTION + CLICK A WORLD   /   M MAP";
        // The request is out of date as soon as the pilot has answered it.
        internal void CourseChosen() { if(notice==ChooseWorld) remaining=0; }

        // Waits for a quiet moment. A warning keeps the line.
        internal bool OfferWorlds()
        {
            if(Message.Length>0) return false;
            Suggest(ChooseWorld,()=>Seat==Station.Helm && !Route.DestinationSet && !pointer.AirFocused);
            return true;
        }

        // The hand asked and the ship says no.
        void Deny(string text, float duration=3)
        {
            Notify(text,duration);
            Refused();
        }

        double warmAfter;

        public void SetPaused(bool value)
        {
            pointer.Release();
            if(AtTitle && !value) { TitleSettings=false; return; }
            if(Halted && !value)
            {
                // Never save a trial preset when leaving Pause.
                GetComponent<PictureOptions>()?.Judge?.Cancel();
                if(!Application.isBatchMode) Settings.Save();
            }
            if(!value) Pack.Hide();
            AudioListener.pause=value && !Pack.Open;
            mouseAim=Vector2.zero;
            Paused = value;
            if(Halted) warmAfter=Time.unscaledTimeAsDouble+1;
            if(value) { weather.DebugPanel.Close(this); Map.Close(); }
            Time.timeScale = value && !Pack.Open && Crew?.Active!=true ? 0 : 1;
            SetPointer(value);
        }

        void Halt()
        {
            Pack.Close(this);
            SetPaused(true);
        }

        Texture2D windowPointer;
        internal static readonly Vector2 PointerCenter=new(16,16);

        internal static Texture2D MakeWindowPointer()
        {
            var ring=new Texture2D(32,32,TextureFormat.RGBA32,false) { name="Window pointer" };
            // A dark rim on both sides keeps the open circle visible across bright controls.
            for(int y=0;y<32;y++)
            for(int x=0;x<32;x++)
            {
                float radius=(new Vector2(x+.5f,y+.5f)-PointerCenter).magnitude;
                float edge=Mathf.Abs(radius-12.25f);
                var ink=Color.Lerp(new Color32(8,20,35,255),new Color32(238,246,248,255),1.25f-edge);
                ink.a=Mathf.Clamp01(2.75f-edge);
                ring.SetPixel(x,y,ink);
            }
            ring.Apply();
            return ring;
        }

        void SetPointer(bool free)
        {
            if(Application.isBatchMode) return;
            free=free || !Application.isFocused || !isActiveAndEnabled || Paused || AtTitle || Lost || Boarding;
            var mode=free ? CursorLockMode.None : CursorLockMode.Locked;
            if(Cursor.lockState!=mode) Cursor.lockState=mode;
            if(isActiveAndEnabled && free && !hands.OnPad && !windowPointer)
            {
                windowPointer=MakeWindowPointer();
                Cursor.SetCursor(windowPointer,PointerCenter,CursorMode.Auto);
            }
            // A controller brings its own pointer.
            free&=!hands.OnPad;
            if(Cursor.visible!=free) Cursor.visible=free;
        }

        void OnApplicationFocus(bool focused)
        {
            // No frame may follow in which the motors could be stopped.
            if(!focused) { hands.LostFocus(); hands.Still(); }
            if(Application.isBatchMode) return;
            if(FlightSettings.Desktop)
                PictureOptions.Pace(Settings,focused);
            if(focused) return;
            SetPointer(true);
            if(!Application.isEditor && Crew!=null && !Crew.MenuOpen && !Halted && !Boarding && !(Crew.Active && Chat.Open))
                Halt();
        }

        void ReturnToWindow()
        {
            SetPointer(true);
            Settings.fullscreen=false;
            PictureOptions.Frame(Settings);
            if(Boarding) return;
            Pack.Hide();
            SetPaused(true);
            if(Crew.MenuOpen) Crew.CloseMenu();
            if(AtTitle) GetComponent<Instruments>()?.OpenTitleSettings();
        }

        void LateUpdate()
        {
            Crew?.Present(Time.unscaledDeltaTime);
            if(!AtTitle && !Boarding && Home!=null) AnnounceQuests();
            if(!AtTitle) AdvanceSatellites();
            DrawSatellites();
            if(!AtTitle) Cells?.Draw(Time.deltaTime);
            Home?.Draw();
            DrawPiles();
            Board?.Draw();
            Build?.Draw();
            Lookout?.Prepare();
            Tools?.Tick(Time.deltaTime);
            Cutter?.Listen(Time.deltaTime);
            SeeCrane(Time.deltaTime);
            Feet?.FitCollar();
            if(!AtTitle) Walk?.Draw(Time.deltaTime);
            breathCloud?.Draw(Time.deltaTime);
            Debris.Draw(this);
            hands.Feel(this,Time.unscaledDeltaTime);
        }

        void OnDestroy()
        {
            EndRobotRehearsal();
            retiredRobot?.Dispose();
            if(Model) KestrelHelm.Unmount();
            foreach(var relay in Satellites) relay.Hide();
            cases?.Dispose();
            LoadPiles(null);
            ForgetCrane();
            Cargo.Dispose();
            garage?.Dispose();
            CargoRamp?.Dispose();
            Map.Dispose();
            Marine?.Dispose();
            Crew?.Leave();
            Hulls?.Dispose();
            Tools?.Dispose();
            Board?.Dispose();
            Home?.Dispose();
            Walk?.Dispose();
            mist?.Dispose();
            foreach(var item in castoffs) item.Dispose();
            Cells?.Dispose();
            Cutter?.Dispose();
            goods?.Flight.Dispose();
            Foam?.Dispose();
            breathCloud?.Dispose();
            Visor.Dispose();
            waters?.Dispose();
            pilotSeat?.Dispose();
            Suits?.Dispose();
            suitFinish?.Dispose();
            Fauna?.Dispose();
            Bay?.Dispose();
            Debris.Dispose();
        }

        void OnDisable()
        {
            QuestsOpen=false;
            Book?.Close();
            if(weather) weather.DebugPanel.Close(this);
            hands.Still();
            SetPointer(true);
            if(windowPointer)
            {
                Cursor.SetCursor(null,Vector2.zero,CursorMode.Auto);
                Destroy(windowPointer);
                windowPointer=null;
            }
            Pack.Hide();
            AudioListener.pause=false;
            Time.timeScale = 1;
        }

        // Quitting removes ship, trike and plants in any order. Save before that.
        void OnApplicationQuit()
        {
            hands.Still();
            goods?.Settle();
            Journey.Save(this);
            Crew?.FarewellAndSave();
        }

        internal Almanac Book;
        internal bool Reading => Book?.Open==true;
        bool pointerBeforeBook;

        internal void OpenBook()
        {
            pointerBeforeBook=Cursor.lockState==CursorLockMode.None;
            if(Pack.Open)
            {
                if(GetComponent<Instruments>().FocusedEntry(Book) is { } entry) Book.Follow(entry);
            }
            else if(Map.Open && !Writing)
            {
                var guide=Map.FreightOpen?"Ship services and freight":Map.FocusedWorld>=0?"Places":"Solar system";
                if(Book.Named(guide) is { } page) Book.Follow(page);
            }
            else if(!AtTitle && !Paused && !Lost && !Writing && !Exterior && Lookout!=null)
                Book.Follow(UnderSight());
            Book.Input(hands,Pack.Held,Journey.FirstHour(this));
            SetPointer(true);
        }

        HomeKind promptMachine;
        string promptAnimal;
        internal bool AimingAtPair => focus==Use.Sleep && OceanWorld.World==0;
        internal Almanac.Entry PromptPage => focus==Use.Printer ? Book.Machine(HomeKind.Printer) :
            promptMachine!=HomeKind.None ? Book.Machine(promptMachine) : Book.Named(promptAnimal);

        Almanac.Entry UnderSight()
        {
            if(Build.Active)
            {
                var kind=Build.Choosing?Build.Wheel.Choice:Build.Kind;
                if(kind!=HomeKind.None && Book.Machine(kind) is { } part) return part;
            }
            var scan=Pack.Scanner;
            if(scan.Name!=null) return Book.Scan(scan);
            if(PromptPage is Almanac.Entry page) return page;
            var ray=new Ray(eyes.transform.position,eyes.transform.forward);
            var sight=Lookout.Look(ray,HandheldScanner.Range);
            if(Outside && Home!=null)
            {
                HomeField.View view=null;
                ushort fitting=0;
                if(Physics.Raycast(ray,out var hit,sight.Distance+.01f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                {
                    Home.Struck(hit,out view,out var key,out fitting);
                    if(fitting==0 && view!=null && view.Site.Parts.TryGetValue(key,out var part) && HomeShape.Fabric(part.Kind))
                        return Book.Machine(part.Kind);
                }
                Build.Small(ray,sight.Distance,ref view,ref fitting);
                if(view!=null && fitting!=0 && view.Site.Fittings.TryGetValue(fitting,out var machine))
                    return Book.Machine(machine.Kind);
            }
            return sight.Obstacle==Lookout.Obstacle.Ship ? Book.Named(ObservedHull.Name) : null;
        }

        void Update()
        {
            var k=Hands;
            if(k.Changed) { k.Changed=false; SetPointer(Cursor.lockState==CursorLockMode.None); }
            // A solo flight waits for a controller that went away.
            if(k.Vanished && !AtTitle && !Lost && !Halted && Crew?.Active!=true) Halt();
            if(!k.Any) k=null;
            if(hands.ActionWheel || hands.ActionCancelled)
            {
                CrewInput(null);
                StandStill();
                Simulate(null,Time.deltaTime);
                return;
            }
            if(hands.ToolInput)
            {
                CrewInput(null);
                if(Build.Active) Build.Drop();
                closer=default;
                Pack.View(this,ViewAngle,false);
                eyes.fieldOfView=Mathf.Lerp(eyes.fieldOfView,ViewAngle,1-Mathf.Exp(-16*Time.deltaTime));
                DrawChoice(hands.Selection);
                StandStill();
                Simulate(null,Time.deltaTime);
                return;
            }
            if(k?.Down(Act.Window)==true)
            {
                CrewInput(null);
                ReturnToWindow();
                return;
            }
            if(AdvanceWay()) return;
            // The flight is ready before its first picture. Keep it running
            // without pilot input until the loading view uncovers the cabin.
            if(hands.Context==Ctx.Entry)
            {
                CrewInput(null);
                if(!Paused || Crew.Active) Simulate(null,Time.deltaTime);
                return;
            }
            // A cold graphics state can block the next input. Only use a quiet
            // pause, never a report, the book or an automatic quality trial.
            if(Halted && !AtTitle && !Crew.Active)
            {
                double now=Time.unscaledTimeAsDouble;
                if(Reading || PictureOptions.Racing || Heliopause.Hands.Stirring || Heliopause.Hands.Scroll!=0 ||
                    hands.Down(Act.PrevPage) || hands.Down(Act.NextPage) || Reporting)
                    warmAfter=now+1;
                else if(now>=warmAfter) Pipelines.Build(0);
            }
            if(Lost) SetPointer(true);
            if(Reading || Book!=null && k?.Down(Act.Almanac)==true && !Writing && !GetComponent<Instruments>().Capturing)
            {
                CrewInput(null);
                if(!Reading) OpenBook();
                else
                {
                    Book.Input(hands);
                    SetPointer(Reading || Map.Open || pointerBeforeBook);
                }
                if(AtTitle) PrepareSite(Time.unscaledDeltaTime);
                else if(!Lost && (!Halted || Crew.Active))
                {
                    StandStill();
                    Simulate(null,Time.deltaTime);
                }
                else { Marine.Tick(0); Fauna.Tick(0); }
                return;
            }
            if(QuestsOpen && (AtTitle || Lost || Halted)) CloseQuests();
            if(QuestsOpen || k?.Down(Act.Quests)==true && !AtTitle && !Lost && !Writing && !Pack.Open &&
                !Map.Open && !Crew.MenuOpen && !weather.DebugPanel.Open && !weather.DebugPanel.Aiming &&
                !Build.Choosing && GetComponent<Instruments>().CanOpenQuests)
            {
                CrewInput(null);
                if(!QuestsOpen) OpenQuests();
                else if(k!=null && (k.Down(Act.Quests) || GetComponent<Instruments>().QuestInput(k.Step()))) CloseQuests();
                StandStill();
                Simulate(null,Time.deltaTime);
                return;
            }
            // The open settings use keys and buttons first.
            if(GetComponent<Instruments>()?.MenuInput(k)==true)
            {
                CrewInput(null);
                if(AtTitle)
                {
                    if(!Reporting) PrepareSite(Time.unscaledDeltaTime);
                }
                else if(Crew.Active && !Lost) Simulate(null,Time.deltaTime);
                else { Marine.Tick(0); Fauna.Tick(0); }
                return;
            }
            // While somebody writes, both hands are off the controls.
            bool chatting=Chat.Tick(k);
            if(chatting) k=null;
            if(k?.Down(Act.Crew)==true || Lost) Map.Close();
            // The name of a home takes the whole keyboard, or its letters would
            // work the ship. The session with the others goes on.
            bool naming=!AtTitle && Board.Typing;
            Survey(!weather.DebugPanel.Open && !weather.DebugPanel.Aiming && !naming && !Map.Naming && k?.Held(Act.Survey)==true && !k.Down(Act.Map) && !k.Down(Act.Menu) &&
                !k.Down(Act.Crew) && !k.Down(Act.Pack) && !k.Down(Act.Mount));
            bool weatherInput=weather.DebugPanel.Input(this,naming?null:k);
            if(Boarding || nextSite.HasValue) return;
            if(weatherInput)
            {
                CrewInput(null);
                if(weather.DebugPanel.Aiming)
                {
                    var look=k.Glance(Settings,Time.deltaTime);
                    yaw+=look.x;
                    pitch=Mathf.Clamp(pitch-look.y,-84,85);
                    Feet.Face(ref yaw,ref pitch);
                    eyes.transform.localRotation=Feet.Gaze(pitch);
                }
                StandStill();
                Simulate(null,Time.deltaTime);
                return;
            }
            if(CrewInput(naming?null:k))
            {
                if(AtTitle) PrepareSite(Time.unscaledDeltaTime);
                else if(!Lost) Simulate(null,Time.deltaTime);
                return;
            }
            if(AtTitle)
            {
                PrepareSite(Time.unscaledDeltaTime);
                if(k!=null) GetComponent<Instruments>()?.TitleInput(k);
                return;
            }
            if (k == null)
            {
                if(chatting) StandStill();
                if((chatting || Crew.Active || Bunk.Waking && !Paused) && !Lost) Simulate(null,Time.deltaTime);
                return;
            }
            if(Bunk.Waking && !Paused && !Lost && !Writing && !k.Down(Act.Menu))
            {
                bool stride=k.MoveKeys!=0 || k.Walk.sqrMagnitude>.25f;
                if(stride || k.Down(Act.Stir) || k.Down(Act.Use) || k.Down(Act.Mount) || k.Down(Act.Jump) || k.Down(Act.Crouch))
                {
                    Bunk.FinishWake(ref yaw,ref pitch);
                    Seat=Station.Walking;
                    if(stride) Feet.Walk(k,Time.deltaTime,true);
                }
                // Consume Use here so it cannot also work the thing in front of us.
                Simulate(null,Time.deltaTime);
                return;
            }
            if(Board.Handle(k))
            {
                Simulate(null,Time.deltaTime);
                return;
            }
            if(Map.Handle(this,k))
            {
                StandStill();
                if(!Lost) Simulate(null,Time.deltaTime);
                return;
            }
            if(!Paused && !Lost && Seat==Station.Helm && k.Down(Act.ScanMode))
                avionics.SwitchScan();
            else if(!Paused && !Lost && Seat==Station.Helm && k.Down(Act.Pulse))
                avionics.Pulse();
            else if(Pack.Handle(this,k))
            {
                StandStill();
                if(!Lost) Simulate(null,Time.deltaTime);
                return;
            }
            if(k.Down(Act.Menu) && (Lost || !pointer.CloseMap())) SetPaused(!Paused);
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
                Journey.NoteLoss(this);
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
                if (k.Down(Act.Restart))
                    ReturnFromLoss();
                return;
            }
            float dt = Time.deltaTime;
            if(Seat==Station.Riding) { Simulate(k,dt); return; }
            if(!Crew.Visiting && !Outside && !ChangingSeat && (Seat is Station.Walking or Station.Helm) && !steps.Laddered && k.Down(Act.Steps))
            {
                bool accepted=steps.Toggle();
                if(!accepted) Notify(steps.HatchHint,1.5f);
            }
            if(!Outside && Seat!=Station.Berth && !ChangingSeat && !Craning && !damage.Surveying && k.Down(Act.View))
            {
                pointer.Release();
                Exterior=!Exterior;
                azimuth=-27; elevation=Model?24:14;
                if(!Exterior)
                    eyes.transform.localPosition=Seat switch
                    {
                        Station.Helm or Station.Window=>HelmEye,
                        _=>new(0,Height,.11f)
                    };
            }
            if (k.Pointing && (Seat!=Station.Helm || Exterior || !k.Held(Act.Pointer) && !pointer.Free))
            {
                if (k.Down(Act.Click)) SetPointer(false);
                float normal = ViewAngle;
                float view=avionics && avionics.ReadingGlass?normal*.68f:ReadingPanel?normal*.78f:normal;
                eyes.fieldOfView=Mathf.Lerp(eyes.fieldOfView,Pack.View(this,view,Zooming),1-Mathf.Exp(-16*dt));
                // The wheel of parts takes the mouse and the stick while it is open.
                float reach=Build.Wheel.Open || k.ActionReleased && k.ActionWasOpen?0:eyes.fieldOfView/normal;
                pointer.Look=Settings.look;
                var look=(Hands.Swing*Settings.look + k.Gaze(Settings,dt))*reach;
                float rise=k.Glance(Settings,dt).y*reach;
                if(chairView!=null)
                {
                    chairLook.x=Mathf.Clamp(chairLook.x+look.x,-102,102);
                    chairLook.y=Mathf.Clamp(chairLook.y-rise,-78,75);
                }
                else if(Exterior)
                {
                    azimuth+=look.x;
                    elevation=Mathf.Clamp(elevation-rise,-75,80);
                }
                else if(!damage.Surveying && Steerable && (Settings.steer || k.OnPad) && !k.Held(Act.Inspect))
                {
                    if(look.sqrMagnitude>.16f)
                    {
                        if(Route.Assisting) Route.CancelAssist(this);
                        Leveling=false;
                    }
                    mouseAim=Vector2.ClampMagnitude(mouseAim+new Vector2(look.x,look.y*(Settings.inverted?1:-1)),36);
                    float back=1-Mathf.Exp(-Homing(dt)*dt);
                    yaw=Mathf.LerpAngle(yaw,0,back);
                    pitch=Mathf.Lerp(pitch,HelmPitch,back);
                }
                // The mouse has nothing to turn while he looks through the lens of the crane.
                else if(CraneDriving) {}
                else if(Walk.Floating) Walk.Look(new Vector2(look.x,rise));
                else if(Fall.Loose) Fall.Look(new Vector2(look.x,rise));
                else if(!ChangingSeat || standing>0 && swiftRise)
                {
                    if(standing>0 && (look.x!=0 || rise!=0))
                    {
                        // Take over at the angle currently on screen.
                        yaw=eyes.transform.eulerAngles.y;
                        pitch=Mathf.DeltaAngle(0,eyes.transform.eulerAngles.x);
                        riseTurn=Vector2.zero;
                    }
                    yaw += look.x;
                    pitch = Mathf.Clamp(pitch-(Seat==Station.Helm?look.y:rise),-84,85);
                }
            }
            // A stick that pushes the pointer against the edge turns the head.
            else if(pointer.Pan!=Vector2.zero)
            {
                yaw+=pointer.Pan.x*dt;
                pitch=Mathf.Clamp(pitch-pointer.Pan.y*dt,-60,60);
            }
            if(DriveCrane(k,dt,true)) { Simulate(k,dt); return; }
            if(chairView!=null)
            {
                if(k.Down(Act.Use) || k.Down(Act.Mount)) LeaveHomeChair();
                Simulate(null,dt);
                return;
            }
            if (!Exterior && Afloat && Seat==Station.Window &&
                k.Down(Act.Stir))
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
            if(Walk.Floating) Walk.Steer(k,(!Foam.Ready || Walk.Gripping));
            else if(!Fall.Loose)
            {
                if(Seat==Station.Walking) { if(!Passing) Feet.Face(ref yaw,ref pitch); }
                else if(Seat!=Station.Berth) transform.rotation=Quaternion.Euler(0,yaw,0);
                if(Seat==Station.Walking && !ChangingSeat)
                {
                    if(checkStride is Vector3 stride) Feet.Walk(stride,false,false,false,dt,true);
                    else Feet.Walk(k,dt,!Exterior);
                    if(!Exterior) StepOut(k);
                }
                if(Seat!=Station.Berth)
                {
                    eyes.transform.localRotation=HeadTilt*Feet.Gaze(pitch);
                    FeelLeak(dt);
                }
                Walk.Depart(Seat==Station.Walking && !ChangingSeat && k.Down(Act.Jump));
                Fall.Depart();
            }
            if(Walk.Floating && k.Down(Act.Lash)) Manifest.Unlatch(this);
            if(k.Down(Act.SendOff)) SendOn();
            TurnCase(k);
            boxAimed=lashAimed=null;
            strapAimed=null;
            Focus();
            CatchLatePress(k);
            if(focus==Use.Return && !CallingShip && k.Down(Act.Use)) Alight(boardingDeck,yaw,pitch);
            else Call(CallingShip && k.Held(Act.Use) && (called>0 || k.Down(Act.Use)),dt);
            if(Prompt.Length==0 && !Feet.OnBack && Home.Carried!=null && Outside && !Exterior && Seat==Station.Walking) Prompt=Home.CarryPrompt();
            PlantCaseInput(k);
            if(Prompt.Length==0 && Seat==Station.Walking && !Exterior && !ChangingSeat && Pack.Held==Inventory.Tool.None &&
                weather.TryGetComponent<FloraField>(out var field) && field.PairInHand)
                Prompt=field.Sleepers.Cargo;
            bool lifting=Uproot(k.Held(Act.Use) || k.Held(Act.Click),dt);
            if(focus==Use.None && Seat==Station.Walking && !Outside && !Exterior && !ChangingSeat &&
                joinery.AimWet(new Ray(eyes.transform.position,eyes.transform.forward)))
                doorAimed=ShipAir.Control.WetRoom;
            // A tool stroke never operates a door. Feed Use through the usual tap/hold path.
            bool door=doorAimed.HasValue || homeDoor || focus is Use.Hatch or Use.Earth or Use.ClimbIn or Use.ClimbOut
                or Use.Stern or Use.Roof or Use.BayDoor or Use.CargoDoor || focus==Use.Home && promptMachine==HomeKind.Greenhouse;
            // With the builder or a kit in hand a click places. E still uses.
            Build.Handle(k,dt,!Exterior && !ChangingSeat);
            bool click=(!door && !Build.Active && !Cutter.Ready && (!Foam.Ready || focus==Use.Foam && Foam.Filler.AtHolder) && Pack.Held!=Inventory.Tool.Canister && k.Down(Act.Click) ||
                Seat==Station.Walking && k.Down(focus==Use.Vehicle?Act.Mount:Act.Use));
            click=!lifting && PlantUse(k,click);
            Target=null;
            // The glass answers the finger, whatever the ship makes of it.
            if(click && focus!=Use.Glass && Seat==Station.Walking && !Exterior && !ChangingSeat && !Build.Active) TouchPlate.Press(new Ray(eyes.transform.position,eyes.transform.forward),hand:Tools.Touch);
            if (Seat==Station.Helm)
            {
                if(!Exterior) Target=pointer.Use(this,k);
            }
            else if(focus==Use.Glass)
            {
                var label=avionics.TouchGlass(new Ray(eyes.transform.position,eyes.transform.forward),glassIndex,click,k.Wheel);
                if(label!=null) Prompt=label=="Sit to change speed"?label:"E   "+label;
                click=false;
            }
            else if(Crew.Visiting && Seat==Station.Walking && !Outside && !Exterior && !ChangingSeat && focus==Use.None)
                Target=Crew.CabinControl(click);
            else if (focus is not (Use.Pile or Use.Shelf or Use.Freight or Use.Stern or Use.BayDoor or Use.CargoDoor or Use.Cell or Use.Vehicle or Use.ClimbOut or Use.Crane or Use.Printer or Use.Foam or Use.Closet or Use.Roof) && !Crew.Visiting && Seat!=Station.Berth && !Outside && !Exterior && !ChangingSeat)
            {
                if(focus==Use.None && Hull==ShipType.Turnstone)
                    Target=avionics.RigPoint(eyes.transform.position,eyes.transform.forward,click);
                Target??=joinery.PointAt(eyes.transform.position,eyes.transform.forward,click);
                var localSwitch=Target==null ? systems.Target(eyes.transform.position,eyes.transform.forward,click ? Tools.Touch : null) : null;
                if (localSwitch!=null)
                {
                    if (click)
                    {
                        var circuit=localSwitch;
                        Tools.Touch.Then(()=>systems.Toggle(circuit));
                    }
                    Target=systems.Describe(localSwitch);
                }
                Target??=systems.Panel?.PointAt(new Ray(eyes.transform.position,eyes.transform.forward),click,false);
            }
            if(doorAimed==ShipAir.Control.WetRoom && Target!=null && (Target.StartsWith("Open ") || Target.StartsWith("Close ")))
                Target="E   "+Target+(ManualDoors ? " by hand" : "");
            if (Seat==Station.Helm)
            {
                if (k.Down(Act.Engine)) HelmAction("Engine");
                if (k.Down(Act.Cruise)) HelmAction("Cruise");
                Peek(k);
                if(cruiseHeard!=Cruising) sounds.Cruise(cruiseHeard=Cruising);
                if(!Peeking) ScrollLimiter(k);
                if(k.Down(Act.Gear)) HelmAction("Gear");
                if(k.Down(Act.Ramp)) HelmAction("Ramp");
                if (k.Down(Act.Leave) && !StillUp()) SetStation(Station.Walking);
                if (k.Down(Act.Level)) HelmAction("Level");
                if (k.Down(Act.Hover)) HelmAction("Hover");
                if (k.Down(Act.Time)) HelmAction("Warp");
                if (k.Down(Act.Warp)) HelmAction("Jump");
            }
            OfferCrane();
            if(!Exterior && !ChangingSeat && Seat==Station.Walking && !Build.Active &&
                focus==Use.None && Target==null && damage.PlateTarget(new Ray(eyes.transform.position,eyes.transform.forward)) is HullDamage.Mouth tear)
            {
                Target=Pack.Store.Holds(Inventory.Tool.HullPlate)>0 ? "F   Fit hull plate" : "Hull tear    /    Carry a hull plate or seal with foam";
                if(k.Down(Act.Mount) && damage.FitPlate(tear))
                {
                    Journey.Save(this);
                    Notify("Hull plate fitted");
                }
            }
            else if(click && focus!=Use.Pile && CanSwitchLamp && k.Down(Act.Use)) Pack.SwitchLamp(this);
            else if(!Exterior && !ChangingSeat && (Seat==Station.Walking && Target==null && click ||
                Seat==Station.Window && (k.Down(Act.Use) || k.Down(Act.Mount)))) Interact();
            else if(!Exterior && !ChangingSeat && Seat==Station.Walking && Lashing && k.Down(Act.Lash)) Lash();
            else if(focus is Use.Cell or Use.Freight && boxAimed==null && k.Down(Act.Mount)) { if(!SlingAll()) UseVehicle(); }
            else if(focus==Use.Closet && k.Down(Act.Mount)) OpenShelf();
            else if(focus==Use.Tray && trayAction==KeeperTray.Action.Fill && k.Down(Act.Mount))
            {
                trayAction=KeeperTray.Action.Recover;
                HandleTray();
            }
            else if(focus==Use.Home && !Build.Active)
            {
                if(k.Down(Act.Mount)) OtherHomeAction();
                else TendSand(k);
            }
            AnswerMissedUse(k.Down(Act.Use));
            if(!lateUse || blockedWalk>=2) OfferGroundPickup(k,dt);
            Simulate(k,dt,focus==Use.Sleep && (k.Held(Act.Use) || k.Held(Act.Click)) &&
                (Fauna.SleepProgress>0 || k.Down(Act.Use) || k.Down(Act.Click)));
        }

        // Reading the map or writing stands still. Gravity and a moving ramp do not.
        void StandStill()
        {
            if(Lost || Seat!=Station.Walking || ChangingSeat || Walk.Floating || Fall.Loose) return;
            Feet.Walk(Vector3.zero,false,false,Feet.Crouched,Time.deltaTime,false);
            Walk.Depart(false);
            Fall.Depart();
        }

        void Simulate(Hands k,float dt,bool sleep=false)
        {
            if(Seat==Station.Window && Crew.SeatBusy(windowSeat)) SetStation(Station.Walking);
            // Only machinery runs ahead behind the loading view. The world does not.
            float calm=Calm(dt);
            Fall.Read();
            if(!Crew.Visiting)
            {
                // Reversing direction during the closing stroke must leave an exit.
                if(!open && slide>0 && HatchBlocked) RequestHatch(true);
                if(open && doorsLocked && !ManualDoors && !HatchBlocked) RequestHatch(false);
                CloseBehind(dt);
                TickSpaceDoor(calm);
                if(Power.Live) handHatch=false;
                slide=DoorTravel(slide,open ? 1 : 0,dt,1/.85f,handHatch);
                MoveHatch();
                CargoRamp?.Tick(this,dt,RampRequested);
                TickTrike(k,calm);
                if(Seat==Station.Walking && !ChangingSeat && !Walk.Floating && !Fall.Active) Feet.Ride(CargoRamp);
                Flight(k,calm);
            }
            else Blow(calm);
            if(k==null) Walk.Rest();
            Walk.Tick(calm);
            damage.DriftGear(calm);
            TickCastoffs(calm);
            LifeSupport(calm);
            if(Seat==Station.Berth && Bunk.Tick(dt,ref yaw,ref pitch)) Seat=Station.Walking;
            weather.Simulate(this,calm);
            Fall.Tick(calm);
            Elements.Tick(this,calm);
            Swoon(calm);
            Exposure.Tick(this,calm);
            Waters.Tick(calm);
            Visor.Tick(this,dt);
            suitSkin?.Show(Visor.Lungs,Visor.Wetness,Outside && !InOrbit,Visor.Worn,Visor.Soaked.Height,weather.Snow?.Suit ?? 0);
            pilotSkin?.Show(Visor.Lungs,Visor.Wetness,false,Visor.Worn);
            if(Seat==Station.Window || chairView!=null) deskSkin?.Show(Visor.Lungs,Visor.Wetness,false,Visor.Worn);
            Warning.Tick(calm);
            GearCall(calm);
            var yoke=Rolled(turnRate,-Bank);
            if(Model) KestrelHelm.Drive(Output,-rollRate/39f,-yoke.y/25f,yoke.x/25f);
            Joints?.Tick(this,dt);
            if(!Crew.Visiting) Skylight?.Tick(dt);
            UpdateView(dt);
            TiltHead(dt);
            if(!Outfits.Suited(outfit) && !Breathless)
            {
                var wearer=Seat==Station.Walking?suitSkin:Seat==Station.Window?deskSkin:pilotSkin;
                wearer?.Exhale(this,Visor.Lungs,Seat==Station.Walking?Feet.Momentum:Vector3.zero,Outside,dt);
            }
            closets.Follow(this,dt);
            closets.Tick();
            Shiver();
            Bay.Tick(dt);
            if(standing>0)
            {
                standing=Mathf.Max(0,standing-dt);
                float t=Mathf.SmoothStep(0,1,1-standing/.42f);
                var end=transform.TransformPoint(new Vector3(0,Height,.11f));
                var eye=Vector3.Lerp(seatedEye,end,t)+transform.up*(.39f*Mathf.Sin(Mathf.PI*t));
                var gaze=swiftRise
                    ? Quaternion.Euler(0,0,headTilt*(1-t))*Quaternion.Euler(pitch-riseTurn.y*(1-t),yaw-riseTurn.x*(1-t),0)
                    : Quaternion.Slerp(seatedLook,transform.rotation*Quaternion.Euler(pitch,0,0),t);
                eyes.transform.SetPositionAndRotation(eye,gaze);
                if(!ChangingSeat && suit) suit.gameObject.SetActive(true);
            }
            if(Passing) Pass(calm);
            Marine.Tick(calm);
            Fauna.Tick(calm);
            Fauna.HoldPair(sleep,calm);
            var garden=weather.GetComponent<FloraField>();
            if(garden)
            {
                if(k!=null) ExposePlant(garden,dt);
                garden.TickCases(calm);
            }
            Home.Tick(calm);
            Map.RememberHome(this);
            weather.Crash.FlyStones(calm);
            WorkSatellite(k,calm);
            TickFreight(calm);
            Pack.Tick(this,dt);
            Goods.Tick(calm);
            Groan();
            Ponder(dt);
            Cutter.Tick(k,calm);
            if(Prompt.Length==0 && Cutter.TreePrompt!=null) Prompt=Cutter.TreePrompt;
            Foam.Tick(k,calm);
        }

        public static Vector3 HatchTravel(float t) => Vector3.back * (1.146f * Mathf.SmoothStep(0,1,t));

        public bool InHatch(Vector3 feet) => Model
            ? ObservedHull.Entry.Blocked(feet) || steps.OnPorch(feet) || steps.OnLadder(feet)
            : Mathf.Abs(feet.x-1.83f)<.55f && Mathf.Abs(feet.z+3.32f)<.85f;

        void Focus()
        {
            Aim();
            if(ManualDoors && focus is (Use.Hatch or Use.BayDoor or Use.CargoDoor) &&
                (Prompt.StartsWith("E   Open ") || Prompt.StartsWith("E   Close ")))
            {
                int warning=Prompt.IndexOf("     ",System.StringComparison.Ordinal);
                Prompt=Prompt.Insert(warning<0 ? Prompt.Length : warning," by hand");
            }
            if(Feet.EdgeInReach && Seat==Station.Walking && !ChangingSeat && !Exterior) Prompt="Space   Climb"+(Prompt.Length>0 ? "      "+Prompt : "");
            if(Feet.RungsAhead && Seat==Station.Walking && !ChangingSeat && !Exterior) Prompt="W   Climb"+(Prompt.Length>0 ? "      "+Prompt : "");
            // Crossing into a home cancels even a pickup already fading out.
            if(HomeRoom!=null) { called=0; return; }
            if(!ChangingSeat && !Exterior && (called>0 && Outside || Walk.Left || Fall.Loose || (Fall.Afoot || Astray) && focus==Use.None)) OfferReturn();
        }

        // Show the existing call after pushing against an obstacle. A walker
        // stuck in a wider pit can also start it at rest without hitting a wall.
        float blockedWalk;
        void OfferGroundPickup(Hands k,float dt)
        {
            if(!Inventory.OnFoot(this) || InOrbit || Hovering || !Outside || HomeRoom!=null ||
                Walk.Floating || Feet.OnBack || Feet.Climbing || Feet.Swimming || !Feet.Grounded || Feet.Pace>.1f)
            {
                blockedWalk=0;
                return;
            }
            blockedWalk=!WaterSite && k.Walk.sqrMagnitude>.25f ? blockedWalk+dt : 0;
            bool start=k.Down(Act.Use) && k.Held(Act.Use);
            if(WaterSite)
            {
                // On a dry bank only a fresh press offers pickup, even when blocked.
                if(!start || !ClearOfFloatingShip) return;
            }
            else if(blockedWalk<2 && (!start || transform.position.magnitude>Hull.Reach+HandReach && !InPit())) return;
            if(focus!=Use.None || Prompt.Length!=0 || Target!=null || !BareHands || Build.Active ||
                CraneInHand || Pack.Open || ActionChoices || k.ActionPending || k.ActionReleased) return;
            // Only start here, after every aimed action has had first refusal.
            // Focus keeps the call until release or pickup on subsequent frames.
            OfferReturn();
            if(start) Call(true,dt);
        }

        // In the water beside a ship that floats, and clear of her.
        const float Clear=20;
        bool ClearOfFloatingShip => Afloat && transform.position.sqrMagnitude>Clear*Clear;
        bool Astray => ClearOfFloatingShip && Outside && Seat==Station.Walking && Feet.Water>.05f;

        // Nobody whom the ship has left behind is stuck there.
        Vector3 boardingDeck;
        internal float BoardingReach => ReachFor(Use.Return);
        internal bool AtFoamSocket => focus==Use.Foam && !Foam.Filler.AtHolder;
        internal bool CallingShip { get; private set; }

        static readonly string PickupPrompt=$"Hold E for {CallHold}s   Call the ship";

        void OfferReturn()
        {
            focus=Use.Return;
            doorAimed=null;
            // Full hands have a line of their own, and it must not hide this one.
            CallingShip=called>0 || !Fall.AtDoor(out boardingDeck);
            string action=!CallingShip ? "E   Climb aboard" : ShipComing ? "The ship is coming for you" : BareHands ? PickupPrompt : "Hold E   Call the ship to pick you up";
            if(BareHands && called>0 && !ShipComing) action+=$"   {Mathf.FloorToInt(100*(float)called/CallHold)}%";
            if(Home.Carried!=null) action=CallingShip?"Hold E   Call ship · Drops cable":action+"    Boarding drops the plug";
            Prompt=CallingShip?action:action+(Prompt.Length>0 ? "     "+Prompt : "");
        }

        // A few centimetres of head movement should not drop a target at the limit.
        // Looking away still clears it on the very next ray.
        internal const float HandReach=2f, ReleaseSlack=.08f;
        Use previousAim;
        float ReachFor(Use target) => HandReach+(previousAim==target ? ReleaseSlack : 0);

        bool MeetsHatch(Ray ray,float arm,bool contact,RaycastHit surface,bool outside)
        {
            // Swift's leaf slides outside. From inside, the first 12 cm of either
            // jamb stays reachable even when the leaf is hidden behind the wall.
            if(open && ObservedHull==ShipType.Swift)
            {
                if(!contact || surface.distance>arm) return false;
                if(surface.collider==seal || steps.IsSwitch(surface.collider)) return true;
                var frame=steps.HatchBounds;
                var offset=surface.point-frame.center;
                return surface.collider.name=="Side" && Mathf.Abs(offset.x)<.4f &&
                    Mathf.Abs(offset.y)<=frame.extents.y && Mathf.Abs(offset.z)<=frame.extents.z+.12f;
            }

            bool aperture=open && Mathf.Abs(ray.direction.x)>.35f &&
                (Model?steps.HatchBounds:new Bounds(new(1.83f,1,-3.32f),new(.24f,2.1f,1.12f))).IntersectRay(ray,out float d)
                && d>0 && d<=arm && (!contact || surface.distance>d);
            bool recall=Model && steps.ReachShutter(ray,contact?Mathf.Min(surface.distance,arm):arm,outside);
            return recall || aperture || contact && surface.distance<=arm && (surface.collider==seal || steps.IsSwitch(surface.collider));
        }

        int glassIndex;
        void Aim()
        {
            // Keep a step past the slings or the boarding prompt from turning
            // the light off. Never board from a stale position.
            if(focus==Use.ClimbIn || focus==Use.Return && !CallingShip ||
                focus==Use.Freight && slinging==Slinging.Drop)
                lampReadyAt=Time.time+.6f;
            previousAim=CallingShip ? Use.None : focus;
            CallingShip=false;
            focus = Use.None;
            promptMachine=HomeKind.None;
            promptAnimal=null;
            Prompt = "";
            climbs=false;
            second=third=Alternative.None;
            actionTarget=null;
            actionSlot=0;
            doorAimed=null;
            homeDoor=false;
            plantTask=PlantTask.None;
            Stowing=false;
            slinging=Slinging.None;
            reeled=null;
            if(chairView!=null) { Target=Prompt="E   Stand"; return; }
            if (ChangingSeat || Exterior || Walk.Floating || Fall.Loose || Feet.OnBack && Seat==Station.Walking) return;
            // The helm handles Leave directly. An invisible Stand prompt
            // would reserve the HUD row and suppress flight hints.
            if(Seat==Station.Helm) return;
            if (Seat != Station.Walking)
            {
                focus = Use.Rise;
                Prompt="E   Stand";
            }
            else
            {
                var ray=new Ray(eyes.transform.position,eyes.transform.forward);
                if(Outside && !TestFlight && Crew.AtParkedDoor(ray,ReachFor(Use.Parked)) is ShipRecord ship)
                {
                    focus=Use.Parked;
                    Prompt="E   Board "+ShipType.Find(ship.Ship).Name;
                    return;
                }
                if(AimPile(ray) || AimShelf(ray)) return;
                if(AimRoof(ray)) return;
                if(AimWreck(ray)) return;
                // Full hands have prompts of their own, and in the sea they must not hide the way out.
                if(Feet.Water>.05f && AimLadder(ray)) return;
                if(AimCrane(ray)) return;
                if(Foam.Filler.Aim(ray)) { focus=Use.Foam; Prompt=Foam.Filler.Prompt; return; }
                if(AimKeeperCase(ray)) return;
                if(AimCell(ray)) return;
                if(AimBed(ray) || AimVehicle(ray) || AimReel(ray)) return;
                if(AimPrinter(ray)) return;
                if(AimFreight(ray)) return;
                if(AimCloset(ray)) return;
                if(AimHome(ray)) return;
                if(AimLadder(ray)) return;
                float arm=ReachFor(Use.Hatch);
                bool contact=Physics.Raycast(ray,out var surface,HandReach+ReleaseSlack,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(!Outside && BareHands && !Build.Active && avionics && (glassIndex=avionics.GlassAt(ray))>=0)
                {
                    focus=Use.Glass;
                    return;
                }
                if(contact && TouchPlate.Passed(ray,surface.collider)) return;
                bool hit=contact && surface.distance<=HandReach;
                if(MeetsHatch(ray,arm,contact,surface,Outside))
                {
                    focus=Use.Hatch;
                    Prompt=Crew.VisitingHatchLocked?"Locked at helm":
                        open?"E   Close side door":Aloft?SpacePrompt(ObservedHull.Air.Entry):!steps.CanOpen?steps.HatchHint:
                        DoorsLocked?"E   Open side door and unlock":
                        steps.Fallback?"E   Open side door     Check drop":"E   Open side door";
                    if(!Crew.VisitingHatchLocked) doorAimed=ShipAir.Control.Hatch;
                }
                else if(ObservedRamp is SternGate ramp && ramp.Aim(ray))
                {
                    focus=Use.Stern;
                    bool raising=Crew.Visiting?ramp.Open:RampRequested;
                    bool blocked=raising?RampBlocked:ramp.BlocksLowering(transform.position) || Crew.RampSweepBlocked;
                    Prompt=DoorsLocked && Crew.Visiting?"Locked at helm":
                        blocked ? "Stand clear of the stern ramp" :
                        ramp.Moving ? "E   Reverse stern ramp" :
                        ramp.Open ? "E   Raise and seal stern ramp" :
                        Aloft?SpacePrompt(ShipAir.Room.Cargo):
                        DoorsLocked?"E   Lower stern ramp and unlock":"E   Lower stern ramp";
                    if(!(DoorsLocked && Crew.Visiting)) doorAimed=ShipAir.Control.Ramp;
                    Prompt+=WinchPrompt;
                }
                else if(hit && Bay.CargoDoor?.CanUse(surface)==true)
                {
                    focus=Use.CargoDoor;
                    Prompt=Bay.CargoDoor.Prompt;
                    doorAimed=ShipAir.Control.Cargo;
                }
                else if(hit && Bay.Door.CanUse(surface))
                {
                    focus=Use.BayDoor;
                    Prompt=Bay.Door.Prompt;
                    doorAimed=ShipAir.Control.Engineering;
                }
                else if(Freight?.CarriedBy(FreightPeer) is Shipment held)
                {
                    Prompt=CarryingPrompt(held);
                    AimGround(ray,held);
                }
                else if(Cells.Held!=null)
                {
                    if(Cells.AimFloor(ray)) focus=Use.Cell;
                    Prompt=hit && surface.collider.name is "Helm" or "Settee" or "Chart desk" or "Folding seat" or "Berth" or "Berth pillow" ?
                        "Set down the fuel cell first" : Cells.Prompt;
                }
                else if(Cutter.AimDrill(ray) is string drill)
                {
                    focus=Use.Tripod;
                    Prompt=drill;
                }
                else if(hit && AimTray(surface))
                {
                    focus=trayAction==KeeperTray.Action.Sleep ? Use.Sleep : Use.Tray;
                    promptAnimal="Cellarer";
                }
                else if(Outside && OceanWorld.World==0 && !Pack.Open && Pack.Held==Inventory.Tool.None && !Build.Active &&
                    Home?.Carried==null && !CraneInHand && Fauna.AimPair(ray,out var sleepHint,out var animal))
                {
                    // A pellet pile at the nest takes precedence over moving the pair.
                    if(hit && AimDung(surface,pelletsOnly:true)) focus=Use.Dung;
                    else
                    {
                        focus=Use.Sleep;
                        promptAnimal=animal;
                        Prompt=sleepHint;
                        if(Prompt?.StartsWith("Hold E   ")==true) Prompt+=$"   {FaunaField.PairSeconds}s";
                    }
                }
                else if(hit && AimShells(surface)) focus=Use.Shells;
                else if(hit && AimDung(surface)) focus=Use.Dung;
                else if(hit && AimSedge(surface)) focus=Use.Sedge;
                else if(Model && contact && surface.distance<=ReachFor(Use.Desk) && surface.collider.name=="Settee" && !Outside && !steps.Overturned &&
                    KestrelLounge.Aim(ray,out var cushion))
                {
                    if(Crew.SeatBusy(cushion)) { Prompt="Cushion occupied"; return; }
                    windowSeat=cushion;
                    focus=Use.Desk;
                    Prompt=Hull==ShipType.Heron ? "E   Sit at the crane" : Hull.Air.Airy && cushion==KestrelLounge.Aft ? "E   Sit at the drill window" : Hull.Plan!=null ? cushion!=KestrelLounge.Aft || float.IsFinite(KestrelLounge.Sill.x) ? "E   Sit down" : "E   Sit at the table" : "E   Sit on the settee";
                }
                else if(Crew.Visiting) return;
                else if(!Outside && (contact && surface.distance<=ReachFor(Use.Chair) && surface.collider.name=="Helm" ||
                    Model && Model.Works is SwiftModel swift && AirRoom==ShipAir.Room.Cabin &&
                    swift.AimChair(ray,contact ? Mathf.Min(surface.distance,ReachFor(Use.Chair)) : ReachFor(Use.Chair))))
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
                    engineeringHit=surface;
                    focus=boost?Use.ReactorBoost:Use.ReactorPower;
                    Prompt=Bay.ReactorPrompt(boost);
                }
                else if(hit && Bay.CanUse(surface))
                {
                    engineeringHit=surface;
                    focus=Use.Isolator;
                    Prompt=Bay.Prompt;
                }
                else if(contact && surface.distance<=ReachFor(Use.Berth) && !steps.Overturned && Bunk.CanUse(surface))
                {
                    focus=Use.Berth;
                    Prompt=Hull==ShipType.Heron ? "E   Climb up to the bunk" : "E   Lie down";
                }
                else if(steps.Laddered && steps.Overturned && !Outside && AtEntry(ray,ReachFor(Use.ClimbOut)))
                {
                    // The steps to the door lead over a man's height of ceiling now.
                    focus=Use.ClimbOut;
                    Prompt="E   Climb out";
                }
            }
        }

        // A door or control under the aim gets first use of the button.
        float lampReadyAt;
        internal bool CanSwitchLamp => Time.time>=lampReadyAt && focus==Use.None && Target==null && !ActionChoices &&
            Tools?.Current==Inventory.Tool.Lamp && Pack.Held==Inventory.Tool.Lamp && Pack.CanDraw(this);

        void Interact()
        {
            if(Dressing) return;
            switch (focus)
            {
                case Use.Pile: TakePile(); break;
                case Use.Shelf: Pack.PutDownHeld(this); break;
                case Use.Parked: BoardParked(); break;
                case Use.Closet: UseCloset(); break;
                case Use.Earth: OpenOntoEarth(); break;
                case Use.ClimbOut: ClimbOut(); break;
                case Use.ClimbIn: ClimbIn(); break;
                case Use.Roof: UseRoof(); break;
                case Use.Freight: HandleFreight(); break;
                case Use.Cell: HandleCell(); break;
                case Use.Tripod: Cutter.UseDrill(); break;
                case Use.Tray: HandleTray(); break;
                case Use.Shells: SiftShells(); break;
                case Use.Dung: HandleDung(); break;
                case Use.Keeper: weather.GetComponent<FloraField>().MoveSedge(caseMove); break;
                case Use.Sedge: HandleSedge(); break;
                case Use.Crane: TakeCrane(); break;
                case Use.Home: HandleHome(); break;
                case Use.Printer: Goods.Use(); break;
                case Use.Foam: Foam.Filler.UseHolder(); break;
                case Use.Hatch:
                    TouchHatch();
                    if(Crew.Visiting) { if(open || Dare(ObservedHull.Air.Entry)) Crew.Act(CrewAction.Hatch,Crew.Me.Aboard); }
                    else Tools.Touch.Then(()=>ToggleHatch());
                    break;
                case Use.ReactorPower:
                case Use.ReactorBoost:
                case Use.Isolator:
                    if(!Tools.Touch.Reaching) Tools.Touch.Begin(engineeringHit);
                    if(focus==Use.Isolator) Tools.Touch.Then(Bay.Toggle);
                    else
                    {
                        bool boost=focus==Use.ReactorBoost;
                        Tools.Touch.Then(()=>Bay.ToggleReactor(boost));
                    }
                    break;
                case Use.Stern:
                    if(Crew.Visiting) { if(ObservedRamp is { Open:true } || Dare(ShipAir.Room.Cargo)) Crew.RequestRamp(); }
                    else Tools.Touch.Then(()=> { if(RampRequested || !Heed()) ToggleCargoRamp(); });
                    break;
                case Use.Vehicle: UseVehicle(); break;
                case Use.CargoDoor:
                    if(Crew.Visiting) Crew.RequestCargoDoor();
                    else Tools.Touch.Then(()=>Bay.CargoDoor?.Toggle());
                    break;
                case Use.BayDoor:
                    if(Crew.Visiting) Crew.RequestEngineeringDoor();
                    else Tools.Touch.Then(Bay.Door.Toggle);
                    break;
                case Use.Desk: SetStation(Station.Window); break;
                case Use.Chair:
                    // E takes the helm on foot and rolls right in flight. Flight
                    // runs later this same frame, before the input context changes.
                    waitForRollRelease=hands.Held(Act.Use) && hands.Held(Act.RollRight);
                    SetStation(Station.Helm);
                    break;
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
            if(Crew.Visiting || Seat!=Station.Helm || Lost || ManualDoors ||
                SideHatchOpen && HatchBlocked || RampUnsealed && RampBlocked) return false;
            if(Bay.Door.Open) Bay.Door.Toggle();
            if(Bay.CargoDoor?.Open==true) Bay.CargoDoor.Toggle();
            RequestHatch(false);
            RampRequested=false;
            venting=0;
            doorsLocked=true;
            return true;
        }

        public void UnlockDoors()
        {
            if(!Crew.Visiting && Seat==Station.Helm) doorsLocked=false;
        }

        public bool ToggleCargoRamp(bool guest=false)
        {
            if(CargoRamp==null || Crew.Visiting) return false;
            if(RampRequested ? RampBlocked : CargoRamp.BlocksLowering(transform.position) || Crew.RampSweepBlocked)
            {
                Deny(Walk.Bars(Lifeline.Rail.Stern) ? "Line on stern rail. Step inside" : "Clear the stern ramp");
                return false;
            }
            if(!RampRequested && !CargoRamp.CanDeploy(this))
            {
                Deny("Stern ramp blocked");
                return false;
            }
            if(!RampRequested && Aloft && CargoRamp.Safe && Presses(ShipAir.Room.Cargo)) return OpenToSpace(ShipAir.Room.Cargo,guest);
            if(!RampRequested && !guest && !Dare(ShipAir.Room.Cargo)) return true;
            if(!RampRequested)
            {
                doorsLocked=false;
                if(FreightLanded && !CargoRamp.Footed) Notify("Lowering ramp   Check the step");
            }
            RampRequested=!RampRequested;
            return true;
        }

        // Whoever looks at the door itself and not at its plate lays the hand on the door.
        void TouchHatch()
        {
            if(!Tools.Touch.Reaching && Physics.Raycast(eyes.transform.position,eyes.transform.forward,out var hit,ReachFor(Use.Hatch),Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                hit.collider==seal) Tools.Touch.Begin(null,hit.point,hit.normal);
        }

        internal bool HatchAnswerInPrompt => focus==Use.Hatch && Answer==steps.HatchHint &&
            Prompt.StartsWith(Answer,System.StringComparison.Ordinal);

        void ToggleHatch(bool guest=false)
        {
            if(!open && !guest && Heed()) return;
            if(!open && Aloft) { OpenToSpace(null,guest); return; }
            if(!open && !steps.CanOpen)
            {
                steps.Deploy();
                Notify(steps.HatchHint,1.5f);
                return;
            }
            if (open && HatchBlocked)
            {
                Deny(Walk.Bars(Lifeline.Rail.Hatch) ? "Line on door rail. Step inside" : "Step clear of the side door.");
                return;
            }
            if(!open) doorsLocked=false;
            RequestHatch(!open);
            if(!guest && open && handHatch && slide==0) sounds.Suit.PullHatch();
        }

        void RequestHatch(bool value)
        {
            if(open==value) return;
            open=value;
            handHatch=ManualDoors;
            if(!handHatch) sounds.Hatch(open);
        }

        void RiseFromSwiftHelm(ref Vector3 feet)
        {
            var inner=Model.Rig.Plan.Door(Hull.Air.Leaf(ShipAir.Control.Engineering));
            // From between the chairs a diagonal hits the starboard jamb.
            // Finish the rise in the opening only when the leaf is clear.
            var sill=new Vector3(inner.center.x,feet.y,inner.center.z-.27f);
            // Sweep from the clear aisle. A sight line from the seated eye
            // would cross the chair back before the pilot has risen over it.
            var stride=sill-feet;
            float radius=motor.radius+motor.skinWidth;
            if(Bay.Door.Open && Bay.Door.Aperture==1 && feet==KestrelWalk.HelmExit &&
                !Physics.CapsuleCast(feet+Vector3.up*(radius+.02f),feet+Vector3.up*(motor.height-radius),
                    radius,stride.normalized,stride.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            {
                feet=sill;
                var ahead=steps.HatchBounds.center-feet;
                yaw=Mathf.Atan2(ahead.x,ahead.z)*Mathf.Rad2Deg;
            }
            else if(!Bay.Door.Open)
            {
                foreach(var panel in inner.panels)
                    if(panel.normal.z>0)
                    {
                        var aim=Quaternion.LookRotation(panel.position-feet-Vector3.up*Height).eulerAngles;
                        yaw=aim.y;
                        pitch=Mathf.DeltaAngle(0,aim.x);
                        break;
                    }
            }
            var from=seatedLook.eulerAngles;
            float startPitch=Mathf.DeltaAngle(0,from.x);
            riseTurn=new(Mathf.DeltaAngle(from.y,yaw),pitch-startPitch);
            if(Mathf.Abs(riseTurn.x)<4 && Mathf.Abs(riseTurn.y)<12)
            {
                yaw=from.y;
                pitch=startPitch;
                riseTurn=Vector2.zero;
            }
        }

        // When the pilot last steered down, until they climb or have been told the height.
        float sankAt=float.NegativeInfinity;
        // C held since before the touch still means landing. Only a new press dives.
        bool landingPress;

        void NoteDescent(Hands k)
        {
            landingPress=k.Climb<0 && (landingPress || !Afloat);
            if(k.Climb>0) sankAt=float.NegativeInfinity;
            // A key still held after the answer must not ask for a third press.
            else if(k.Down(Act.Sink) || k.Climb<0 && sankAt>0) sankAt=Time.time;
        }

        // A pilot who has just come down takes a low hover for the ground. Say
        // the height once. The next press gets up, as it does anywhere else.
        bool StillUp()
        {
            if(Hull!=ShipType.Swift || InOrbit || !Hovering || Waterborne || Cruising ||
                Local.Clearance is <1 or >30 || Time.time-sankAt>10) return false;
            sankAt=float.NegativeInfinity;
            Notify($"Still {Local.Clearance:0} m up.   {LeaveKey} again to leave the helm");
            return true;
        }

        void SetStation(Station next)
        {
            Vector3 helmExit=default;
            bool lounge=Seat==Station.Window && Model && KestrelLounge.Contains(windowSeat);
            if(next==Station.Walking && (Seat==Station.Helm || Model && Seat==Station.Window) &&
                !(lounge ? KestrelLounge.Exit(this,out helmExit) :
                    Feet.TryExit(!Hands.Leftward,out helmExit)))
                helmExit=Feet.Somewhere(lounge ? motor.transform.position : steps.Overturned || !Model ? eyes.transform.position-Feet.LocalUp*.9f : KestrelWalk.HelmExit);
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
                               : (helm ? new Vector3(0,0,2.32f) : PilotSeat.Desk);
            yaw = walking ? (lounge ? steps.Overturned ? 90 : -90 : 180) : helm ? 0 : WindowYaw;
            if(walking) windowSeat=KestrelLounge.Aft;
            pitch = walking ? 6 : helm || Model && Hull==ShipType.Heron ? HelmPitch : 0;
            swiftRise=standing>0 && Seat==Station.Helm && Hull==ShipType.Swift && !steps.Overturned;
            if(swiftRise) RiseFromSwiftHelm(ref feet);
            motor.enabled = false;
            transform.SetPositionAndRotation(feet, walking ? Feet.Facing(yaw) : Quaternion.Euler(0,yaw,0));
            eyes.transform.localPosition = walking ? new Vector3(0,Height,.11f) : HelmEye;
            eyes.transform.localRotation = Quaternion.Euler(pitch,0,0);
            if(Seat==Station.Helm && walking)
                Debug.Log($"Helm exit at {Time.time:F2}s, F pressed {Hands.Down(Act.Leave)}, speed {PilotSpeed:F1} m/s, legs {damage.LegsIntact}, tumbling {Local.Tumbling}");
            if(next!=Seat) sounds.Chair(!walking);
            bool slowing=Seat==Station.Helm && walking && Powered && (InOrbit ? !Path.OrbitSafe : Hovering) &&
                !Cruising && !Holding && !Route.Active && !Route.Assisting && PilotSpeed>SlowestCruise;
            ClearMessages();
            if(helm && Seat!=next) { OfferLook(); cruiseHeard=Cruising; }
            Seat = next;
            eyes.fieldOfView = ViewAngle;
            motor.enabled = walking && !Feet.GravityWalk;
            if (suit) suit.gameObject.SetActive(walking && !ChangingSeat);
            if(slowing) Suggest("PRESS Z AT THE HELM TO KEEP GOING",()=>!Cruising && PilotSpeed>SlowestCruise);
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
            bool standingGear=action=="Gear" && Seat==Station.Walking && Hull==ShipType.Swift &&
                !Outside && !Exterior && !ChangingSeat && !Crew.Visiting;
            if (Seat!=Station.Helm && !standingGear || Lost) return;
            if(SafeBraking && action is ("Cruise" or "Hover" or "Level" or "Jump" or "Warp")) return;
            if(Route.Active && action!="Ramp")
            {
                if(action=="Jump")
                {
                    Path=Route.Drop(Path);
                    EndTransfer();
                    Route.Observe(Path,Attitude,Warp);
                }
                return;
            }
            // The stern has a pump of its own, as its hand control has always shown.
            if(!Power.Live && action!="Ramp") return;
            if(action=="Ramp")
            {
                if(CargoRamp==null || Crew.Visiting) return;
                bool was=RampRequested;
                // In orbit the first press only lets the air out, and says so itself.
                if(ToggleCargoRamp() && was!=RampRequested)
                {
                    SwitchSound(RampRequested);
                }
                return;
            }
            if((action=="Gear" || action=="Engine" && !EngineOn) && Model && Model.Works is HeronModel { Parked:false })
            {
                RejectFlight("STOW LIFTING FRAME");
                return;
            }
            if(CrewOutside && action is ("Engine" or "Hover" or "Warp" or "Level" or "Jump" or "Cruise"))
            {
                Refused();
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
                if(Bay.Isolated)
                {
                    Refused();
                    return;
                }
                Leveling=Holding=false;
                Warp=1;
                // A restart during rundown retains the rotation already in the drive.
                EngineOn=true;
                hands.Ignition();
                sounds.Ignition(true);
                if(!engines.isPlaying) engines.Play();
                return;
            }
            if(action=="Gear")
            {
                if(DrillLocked) { RejectFlight("RECOVER DRILL"); return; }
                if(GearBlocked)
                {
                    RejectFlight("NO LANDING LEGS LEFT");
                    return;
                }
                GearDown=!GearDown;
                Jacking=!InOrbit && !Afloat && Local.Clearance<1.8f && !Local.Offshore;
                return;
            }
            if(action=="Warp")
            {
                if(Warp==1)
                {
                    if(!InOrbit || !Path.OrbitSafe) { RejectFlight("TIME   /   STABLE ORBIT REQUIRED"); return; }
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
            if(action=="Hover" && Afloat && Local.Diving)
            {
                Local.ToggleDepthHold();
                return;
            }
            if (!EngineOn) { Refused(); return; }
            if(action=="Cruise")
            {
                if(!InOrbit && (!Hovering || Local.Sprung || Waterborne)) { RejectFlight("LIFT OFF FIRST"); return; }
                Cruising=!Cruising;
                Holding=false;
                if(Cruising)
                {
                    var k=Hands;
                    SetCruise(PilotSpeed<HoverSpeed ? Vector3.forward : Quaternion.Inverse(Rotation)*PilotVelocity,
                        PilotSpeed,Boosting || k.Held(Act.Boost));
                    initialPush=new Vector3(k.Side,k.Climb,k.Go).normalized;
                }
                Warp=1;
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
                if(InOrbit || Hovering)
                {
                    Holding=!Holding;
                    brakeUntilNeutral=Holding;
                }
                else
                {
                    Lift(true,toHold:true);
                    Holding=Local.Active;
                }
                return;
            }
            if(action!="Jump") return;
            if(!InOrbit) { RejectFlight(OceanWorld.HasAir(OceanWorld.World)?"CLIMB ABOVE ATMOSPHERE":"CLIMB CLEAR OF THE GROUND"); return; }
            if(PowerPercent<Transfer.WarpReserve) { RejectFlight("LOW WARP RESERVE"); return; }
            if(!systems.IsOn("Instruments")) { Deny("ENABLE INSTRUMENTS"); return; }
            Route.Observe(Path,Attitude,Warp);
            if(Route.WaitRequired && !Route.CanWait)
            {
                RejectFlight(Route.Eclipsed?"DESTINATION IN ECLIPSE":"ROUTE BLOCKED");
                return;
            }
            Holding=Leveling=Cruising=false;
            Warp=1;
            if(Route.Aligned && Route.Clear)
            {
                if(Route.Begin(Path,Rotation))
                {
                    StopTurn(Rotation);
                    sounds.Warp(true);
                }
            }
            else if(!Route.RequestAssist(this)) RejectFlight("ROUTE BLOCKED");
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

        const string LiftCountKey="Heliopause.Pilot.LiftOffs";
        internal bool LearningLaunch => PlayerPrefs.GetInt(LiftCountKey)<3;

        // Pressed anew, or held on from before.
        void Lift(bool pressed,bool toHold=false)
        {
            if(Local.Active || Local.Settling || Crew.RampBlocked && !Insists(pressed)) return;
            if(DrillLocked)
            {
                if(pressed) RejectFlight("RECOVER DRILL",sound:false);
                return;
            }
            if(TooHeavyToLift)
            {
                // A hole in the hull holds the cue row, so the answer to the key says it.
                if(pressed) RejectFlight("TOO HEAVY TO LIFT",sound:false);
                return;
            }
            CastOff();
            ThrustCut=false;
            Local.Lift(toHold);
            if(Seat==Station.Helm && LearningLaunch && !Application.isBatchMode)
                PlayerPrefs.SetInt(LiftCountKey,PlayerPrefs.GetInt(LiftCountKey)+1);
            sounds.Lift();
        }

        bool brakeUntilNeutral,waitForRollRelease;
        internal bool SafeBraking { get; private set; }
        internal bool SoftSink { get; private set; }
        // With the legs up she waits above land until they are down. On water she floats without them.
        // Without a single whole leg there is nothing to wait for.
        internal bool SinkWaits => !LegsReady && !WaterSite;
        bool LegsReady => GearDown || GearBlocked;
        bool CanSoftSink => Fleet.Active==ShipType.Swift && !InOrbit && Hovering &&
            !Local.Lifting && !Local.Tumbling;
        bool LandingApproach => !WaterSite && CanSoftSink;
        internal bool LandingHoldAvailable => LandingApproach && LegsReady;
        Vector3 interrupted;

        void ProtectFlight(float dt)
        {
            // Only the pilot simulates this hull. An isolated or switched-off
            // drive stays off, just as it does for the manual brake.
            // Cruise flies with an empty chair. Keep the stop engaged after
            // it cancels cruise, until the ship has settled into a hover.
            bool guarded=Seat==Station.Helm || Cruising || SafeBraking;
            if(!Settings.safeAutopilot || !Powered || InOrbit || !Hovering || Waterborne ||
                Local.Lifting || Local.Sprung || Local.HullRest || Local.Tumbling ||
                Route.Active || Route.Assisting || Lost || !guarded)
            {
                SafeBraking=SoftSink=false;
                interrupted=Vector3.zero;
                return;
            }
            if(SafeBraking)
            {
                if(Local.Velocity.sqrMagnitude<.16f)
                {
                    SafeBraking=false;
                    brakeUntilNeutral=false;
                }
                return;
            }
            if(!Warning.MustBrake(dt)) return;
            SafeBraking=true;
            // Cancelling cruise is part of this one manoeuvre, with one cue.
            cruiseHeard=false;
            if(!Warning.Calling) SwitchSound(true);
        }

        void Flight(Hands k, float dt)
        {
            EngineSpool=DriveResponse.Step(EngineSpool,EngineOn,dt);
            bool pilot=k!=null && Seat==Station.Helm;
            float lift=pilot?k.Climb:0;
            if((lift>0 || Local.Embedded && pilot && k.Go>0) && !InOrbit && !Hovering && DriveReady) Lift(k.Down(Act.Rise));
            if(pilot && k.Down(Act.Rise)) ThrustCut=false;
            if(pilot) NoteDescent(k);
            Guard();
            Mind();
            bool water=Waterborne;
            bool control=pilot && DriveReady && !Route.Active && !CrewOutside && (InOrbit || Hovering || water);
            var command=control?new Vector3(k.Side,lift,k.Go):Vector3.zero;
            bool wasSinking=SoftSink;
            bool wasBraking=SafeBraking;
            ProtectFlight(dt);
            // The same held key must not fly straight back into the obstacle.
            // Releasing it or changing direction hands back thrust immediately.
            if(SafeBraking && !wasBraking) interrupted=command.normalized;
            if(Vector3.Dot(command.normalized,interrupted)<.98f || Cruising)
                interrupted=Vector3.zero;
            SoftSink=false;
            if(SafeBraking)
            {
                control=false;
                Holding=true;
                Cruising=false;
            }
            var before=Rotation;
            float oldHeight=Altitude;
            var stick=control?k.Steer(Settings):Vector2.zero;
            if(waitForRollRelease && (Seat!=Station.Helm || !hands.Held(Act.RollRight))) waitForRollRelease=false;
            float roll=control?k.Roll:0;
            if(control && waitForRollRelease) roll=k.Held(Act.RollLeft)?1:0;
            RollCommand=roll;
            float axis=control?command.z:0;
            float side=control?command.x:0;
            if(control && interrupted!=Vector3.zero && !SafeBraking)
            {
                // Only continued pressure on descent asks for touchdown.
                SoftSink=lift<0 && axis==0 && side==0 && (WaterSite || LegsReady);
                if(!SoftSink) axis=side=lift=0;
            }
            if(!control || water) lift=0;
            // A held climb key at warp confirmation must not immediately cancel the turn.
            if(pilot && Route.Assisting && !k.Down(Act.Rise) && !k.Down(Act.Sink)) lift=0;
            // X overrides every other hand on the controls and leaves a hover.
            bool braking=control && (k.Held(Act.Brake) || k.Down(Act.Brake));
            // A held trigger or C must not cancel a newly requested hold.
            brakeUntilNeutral&=Holding && (axis!=0 || side!=0 || lift!=0);
            if(braking || brakeUntilNeutral)
            {
                axis=side=lift=0;
                SoftSink=false;
                Holding=true;
                ThrustCut=false;
            }
            // C alone from rest starts a controlled approach. Keep it through
            // gear deployment, but never turn an incoming dive into a landing command.
            if(control && !water && !braking && !Cruising && axis==0 && side==0 && CanSoftSink)
            {
                bool approach=Local.Clearance<=.6f*ProximityFlight.ContactBand && !k.Held(Act.Boost);
                if(lift<0 && (wasSinking || PilotSpeed<=HullDamage.GearLimit && (approach || !SinkWaits && Holding)))
                    SoftSink=true;
                if(wasSinking && lift==0 && !SinkWaits && !Local.Sprung) Holding=true;
            }
            bool translating=axis!=0 || side!=0 || lift!=0;
            bool steering=stick!=Vector2.zero || roll!=0;
            if(translating) Holding=false;
            if(braking || Route.Assisting || !Powered || !InOrbit && !Hovering || water) Cruising=false;
            if(translating || steering || braking) Warp=1;
            if(SafeBraking) Leveling=true;
            else if(steering || !control || Route.Assisting) Leveling=false;
            if(!control || pointer.Free || Exterior || damage.Surveying || Route.Assisting || Leveling) mouseAim=Vector2.zero;
            float response=Settings.steering;
            // Heavy hulls neither gather a turn as fast nor turn as fast.
            float agility=response*Hull.Agility;
            // The nose goes where the pilot sees the mouse or key push it, however
            // far a tumble has rolled the ship.
            var demand=Rolled(Vector2.ClampMagnitude(stick*25+mouseAim*3.2f,34)*agility,Bank);
            float bankDemand=roll*39*agility;
            // Water resists a turning hull. It answers late and swings slowly.
            if(water)
            {
                demand.x*=.36f;
                mouseAim.y=0;
            }
            bool resting=!InOrbit && (!Hovering || Local.Settling);
            if(Local.Tumbling)
            {
                Holding=false;
                if(!Local.BrokeLoose) Leveling=false;
            }
            if(!Local.Tumbling && ((resting && !Local.HullRest && !Local.Bedded && !Local.Sprung) || Leveling))
            {
                var normal=resting ? Local.GroundNormal : Vector3.up;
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
            bool assisted=resting || Route.Assisting || Leveling;
            float responseScale=assisted ? 1 : mass.TurnScale;
            float alpha=1-Mathf.Exp(-dt*4.8f*responseScale);
            float yawAlpha=!assisted && mass.FreightYawScale is float scale ? 1-Mathf.Exp(-dt*4.8f*scale) : alpha;
            turnRate=new(Mathf.Lerp(turnRate.x,demand.x,water?.35f*yawAlpha:yawAlpha),Mathf.Lerp(turnRate.y,demand.y,alpha));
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
            var input=new Vector3(side,lift,axis);
            bool boostKey=control && interrupted==Vector3.zero && k.Held(Act.Boost);
            bool cruise=Cruising && !Holding && (InOrbit || !Local.Lifting && !Local.Sprung);
            if(cruise) input=CruiseInput(input,boostKey);
            FlightInput=input;
            Boost((boostKey || cruise && cruiseBoost) && !Route.Assisting && !Planted(input) &&
                (input!=Vector3.zero || Holding && (PilotSpeed>1 || Local.Embedded)),
                !SafeBraking && pilot && k.Down(Act.Boost));
            if(!Boosting) cruiseBoost=false;
            ExplainBoost(boostKey && !Route.Assisting && !Holding && input==Vector3.zero,dt);
            float speed=PilotSpeed, along=CourseSpeed;
            AtLimit=InOrbit && input.z>0 && along>=SpeedCap && along>.98f*speed;
            limitHeld=!InOrbit && Hovering && axis>0 && Limiter<1 && !Boosting && along>.97f*SpeedCap ? limitHeld+dt : 0;
            float load=Demand(input,dt);
            if(InOrbit && (input.sqrMagnitude>0 || !Path.OrbitSafe)) Warp=1;
            float elapsed=dt*Warp;
            // Waiting at 30x carries only the ship along its path. The worlds
            // keep the one clock that everybody shares.
            if(Crew?.Active!=true) BinarySystem.Advance(dt);
            double epoch=BinarySystem.Time;
            Debris.Before(this);
            if(Route.Active)
            {
                // A warp left half way waits for its pilot to see it again.
                Path=Route.Advance(Path,Boarding ? .00001f : dt,epoch);
                if(Route.Active) StopTurn(Route.Orientation);
                else EndTransfer();
            }
            else if(InOrbit)
            {
                Translation=AtLimit ? new(side,lift,0) : input;
                var coasting=Walk.Left || Walk.Floating && (cruise || Holding || input!=Vector3.zero) ? Path.Preview() : null;
                var start=Path.RelativePosition;
                double since=Path.Epoch;
                bool stationed=Debris.Station(this,input,SpeedCap,elapsed,mass,epoch,out float course);
                if(!stationed) course=ProximityFlight.Fly(Path,Rotation,input,SpeedCap,Holding,elapsed,epoch:epoch,spool:EngineSpool,
                    accelerationScale:mass.AccelerationScale*BoostGain,dragScale:mass.DragScale,boost:Boosting,lift:mass.Lift,steady:Steady);
                if(coasting!=null)
                {
                    coasting.Propagate(elapsed,.5,epoch);
                    Walk.Leave(Path.LocalVelocity-coasting.LocalVelocity);
                }
                if(Path.World==OceanWorld.World)
                {
                    FollowCourse(course);
                    if(Crew is not { Active:true, IsHost:false })
                    {
                        foreach(var satellite in Satellites)
                        {
                            if(!satellite.Sweep(Path,start,since,Rotation,mass.Kilograms,out var point,out var recoil)) continue;
                            damage.Scrape(point,recoil,recoil.magnitude);
                            Crew?.Get<CrewSatellites>()?.Changed(satellite);
                        }
                    }
                }
                if(Path.World!=OceanWorld.World)
                {
                    StopTurn(Path.FrameChange*Rotation);
                    OceanWorld.World=Path.World;
                    Route.CancelAssist(this);
                }
                if(Path.Altitude<Squall.AtmosphereTop)
                {
                    Local.ManualEntry(Path);
                    InOrbit=false;
                    Route.LeaveOrbit();
                    Route.CancelAssist(this);
                }
            }
            else
            {
                if(Hovering && DriveReady)
                {
                    float liftJets=input.y!=0 ? .88f*input.y : .5f*(1-Mathf.InverseLerp(550,9800,Altitude));
                    float free=Local.DriveShare;
                    Translation=new(input.x*free,liftJets,input.z*free);
                }
                bool active=Hovering;
                Jack();
                // Ballast works with the drive off. Keep it out of thrust and cruise.
                if(Afloat && pilot && k.Climb<0 && !landingPress && !k.Held(Act.Brake))
                    input.y=-1;
                // The goods of a new flight come aboard while the screen is dark, and the
                // struts give 3 mm. Long steps finish that before anybody looks: in view
                // it takes 1.4 s and 2 ms of every frame.
                bool sinking=TitleView.Covers && !active && Local.Sprung && !Local.Seated;
                Local.Tick(this,input,sinking ? Mathf.Max(dt,.2f) : dt,before,mass);
                if(Hovering) FollowCourse(Local.CourseChange);
                if(Local.TakeRelease()) sounds.Freed();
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
                // Cruise would pull the shoes loose. Leveling against a slope keeps
                // asking for a turn, so the struts never get a steady helm to settle.
                else if(Local.Sprung && Hovering && !Local.Lifting && lift<=0) Leveling=Cruising=false;
                // This is only a change of reference frame. Even a vertical ballistic
                // climb can reach open space and a visible warp destination.
                if(Hovering && Local.Position.y>=Squall.AtmosphereTop)
                {
                    Path=Local.Exit();
                    InOrbit=true;
                }
            }
            Debris.After(this);
            Belt();
            Sun=SolarSystem.Observe(this);
            // The warp field bends the light of the star around the hull with it.
            if(!Route.Active) damage.SolarExposure(Sun,elapsed);
            if(damage.Debris && EngineOn) IsolateDrive();
            var relative=InOrbit?Vector3.zero:Quaternion.Inverse(Rotation)*(Local.Velocity-weather.Airflow.Wind);
            damage.AirLoad(InOrbit?0:Squall.DensityAt(Altitude),relative,dt,mass.AccelerationScale*BoostGain);
            Strain(dt);
            GearWarnings();
            if(InOrbit) Route.Observe(Path,Attitude,Warp);
            else if(Altitude>2400) Route.Track(Latitude,SurfaceAngle,Altitude);
            float spooled=DriveResponse.Pressure(EngineSpool);
            Output=Mathf.MoveTowards(Output,EngineOn?(.045f+.955f*load)*spooled:0,dt*1.2f);
            MixEngine(dt);
            // The reactor can bring a dead bus back online. Restore cabin
            // circuits on recovery, leaving propulsion for the pilot to restart.
            bool live=Power.Live;
            Home.Exchange(dt);
            float services=DoorServices(elapsed)+systems.LoadKW+Fauna.Detector.LoadKW+(Skylight?.LoadKW??0)+(Route.Active && !Boarding?6400:0)+BoostKW*surge;
            if(Hull==ShipType.Turnstone) services+=Drill.Power(this,dt);
            Power.Tick(elapsed,services,EngineOn,DriveReady?Output:0,
                Translation.magnitude+Torque.magnitude+Mathf.Abs(roll));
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

        bool amongRocks, onRock;
        void Belt()
        {
            bool among=Debris.Traffic.HasValue;
            if(among && !amongRocks) Notify("BELT   /   H   MATCHES THE ROCKS",5);
            if(Debris.Anchored && !onRock) Notify("ON THE ROCK   /   SPACE   LIFT",5);
            else if(Debris.Refusal!=null) Notify(Debris.Refusal,3);
            Debris.Refusal=null;
            amongRocks=among;
            onRock=Debris.Anchored;
        }

        // The one living tone of a ship. It says only what she does: nothing while she is
        // off, little on the ground, more under thrust. It thins out with the air, and in
        // space it is there only while she burns.
        void MixEngine(float dt)
        {
            float transmission=sounds.DriveTransmission(out float cutoff);
            float spool=DriveResponse.Pressure(EngineSpool), burn=Mathf.InverseLerp(InOrbit ? .26f : .06f,1,Output);
            float air=InOrbit ? 0 : Mathf.Clamp01(Squall.DensityAt(Altitude)/.25f);
            // In orbit a quarter of the drive only keeps her warm. Idling at rest is news for a minute.
            bool resting=!InOrbit && !Hovering && burn<=0;
            // Cold time on the pad must not spend the next ignition's idle fade.
            idled=resting && EngineSpool>0 ? idled+dt : 0;
            float rest=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(45,60,idled));
            bool cabinFlight=!Exterior && !Outside && !resting && EngineOn;
            // Compare with the start of the hold so a slow throttle sweep counts too.
            if(!cabinFlight || Mathf.Abs(burn-steadyBurn)>=.12f || (surge>0 && !surging))
            {
                if(cabinFlight) engineHeard=0;
                steadySeconds=0;
            }
            else steadySeconds+=dt;
            // Let Output finish its ramp before fixing the reference level.
            if(steadySeconds<1) steadyBurn=burn;
            surging=surge>0;
            float tone, pitchScale=1;
            if(Exterior || Outside) tone=transmission*(resting ? .18f*rest : .18f*air+.68f*Mathf.Sqrt(burn)+.12f*surge);
            else
            {
                tone=resting ? .029f*rest : .075f*air+.068f*burn;
                // The first few seconds take a third off the cabin tone.
                tone=Mathf.Lerp(tone,EngineFeedback.Settle(ref engineHeard,tone,dt,Aboard),.5f)*(1+.58f*surge);
                tone*=Mathf.Lerp(.35f,1,Mathf.Sqrt(Mathf.Clamp01(damage.Pressure/101.3f)))*(.85f+.4f*transmission);
                cutoff=Mathf.Lerp(900,3200,Mathf.Max(.4f*air,burn));
                if(Hearing.InsideSwift(this))
                {
                    // The mounts conduct even in vacuum. Only air through an
                    // opening restores the brighter sound of the blades.
                    float open=sounds.DriveOpening;
                    float mounts=.52f;
                    if(resting) mounts*=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1,3,idled));
                    tone*=Mathf.Lerp(mounts,1,open);
                    cutoff=Mathf.Lerp(320+220*burn,cutoff,open);
                    pitchScale=Mathf.Lerp(.8125f,1,open);
                }
            }
            tone*=spool*Settings.engine*sounds.Tone*(Route.Active?0:1);
            // Lose another 12 dB by a minute. Never cross MusicDirector's still
            // threshold through this fade or raise a quiet or muted drive.
            if(steadySeconds>45 && tone>.0035f)
                tone=Mathf.SmoothStep(tone,Mathf.Max(.0035f,tone*.25f),Mathf.InverseLerp(45,60,steadySeconds));
            engineTone=EngineSpool==0 || (tone<engineTone && engineTone<.0008f) ? 0 :
                Mathf.Lerp(engineTone,tone,1-Mathf.Exp(-dt/(tone<engineTone ? .5f : .22f)));
            // After the easing, or a call would be over before the drive had stepped back.
            engines.volume=engineTone*sounds.Yield;
            float voice=pitchScale*Fleet.Active.Tone*(1+.19f*surge);
            engines.pitch=Mathf.Lerp(engines.pitch,voice*(.55f+.25f*spool+.35f*burn),1-Mathf.Exp(-dt/.75f));
            engineFilter.cutoffFrequency=Mathf.Lerp(engineFilter.cutoffFrequency,cutoff,1-Mathf.Exp(-12*dt));
            if(EngineSpool==0 && !EngineOn && engines.isPlaying) engines.Stop();
        }

        // The keys belong to the ship. Seen from ahead, its left is on the right.
        internal bool FacingBow => Exterior && Mathf.Cos(azimuth*Mathf.Deg2Rad)<0;
        internal bool UpsideDown => !InOrbit && Hovering && (Rotation*Vector3.up).y<-.17f;
        // Further over than anybody banks by choice, as after a lift off from her side.
        // A steep climb or dive leaves the wings level and is no tipping.
        internal bool TippedOver => UpsideDown || !InOrbit && Hovering &&
            (Rotation*Vector3.up).y<.5f && Mathf.Abs((Rotation*Vector3.right).y)>.7f;

        // Keep the walking motor at the approach point. Standing and Continue
        // both leave the player on clear ground, even beside a close table.
        HomeField.View chairView;
        HomeFitting chair;
        Vector2 chairLook;
        Vector3 approachEye;

        void SitAtHome(HomeField.View view,HomeFitting fitting)
        {
            if(Crew?.ChairBusy(view.Site,fitting)==true) return;
            chairView=view;
            chair=fitting;
            chairLook=new Vector2(0,16);
            approachEye=eyes.transform.localPosition;
            if(suit) suit.gameObject.SetActive(false);
            sounds.Chair(true);
            Focus();
        }

        void LeaveHomeChair()
        {
            chairView=null;
            Target=null;
            eyes.transform.localPosition=approachEye;
            eyes.transform.localRotation=Feet.Gaze(pitch);
            if(suit) suit.gameObject.SetActive(Seat==Station.Walking);
            sounds.Chair(false);
            Focus();
        }

        void ViewHomeChair()
        {
            var root=chairView.Root;
            if(!root || !chairView.Awake || Seat!=Station.Walking || !Outside || Fall.Loose ||
                !chairView.Site.Fittings.TryGetValue(chair.Id,out var current) || current.Kind!=HomeKind.Chair ||
                Crew?.ChairBusy(chairView.Site,chair,Crew.LocalPeer)==true ||
                current.Position!=chair.Position || current.Yaw!=chair.Yaw ||
                (root.TransformPoint(chair.Position)-transform.position).sqrMagnitude>9)
            {
                LeaveHomeChair();
                return;
            }
            var floor=root.TransformPoint(chair.Position);
            var facing=root.rotation*chair.Rotation;
            pilotSeat?.AtHome(floor,facing);
            eyes.transform.SetPositionAndRotation(floor+facing*new Vector3(0,1.26f,.055f),
                facing*Quaternion.Euler(chairLook.y,chairLook.x,0));
        }

        void UpdateView(float dt)
        {
            Feet.ShowHelmet(Exterior);
            bool visible=Model && pilotSeat!=null ? Seat is Station.Helm or Station.Window : Exterior && Seat==Station.Helm;
            if(chairView!=null) ViewHomeChair();
            visible|=Model && chairView!=null;
            if(pilot && pilot.gameObject.activeSelf!=visible) pilot.gameObject.SetActive(visible);
            bool atDesk=Seat==Station.Window || chairView!=null;
            if(DeskPilot && DeskPilot.gameObject.activeSelf!=atDesk)
                DeskPilot.gameObject.SetActive(atDesk);
            if(Seat==Station.Window) pilotSeat?.Sit(Model?windowSeat:PilotSeat.Desk,Exterior);
            else if(Model && visible && chairView==null) pilotSeat?.Sit(KestrelHelm.Seat,Exterior);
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
                // The survey shader draws through soil. Keep the orbit on the
                // hull instead of raising its target to the crater rim.
                bool scan=damage.Surveying;
                var center=level*(Vector3.up*(1-seaCameraOffset+(scan?0:Local.SurfaceRise)));
                // Look across a deployed string, clear of the ground and the bore axis.
                bool bore=damage.SurveyTip(out var tip);
                var view=level*Quaternion.Euler(elevation,azimuth,0);
                Vector3 direction=view*Vector3.back;
                float distance=Model ? ObservedHull.Size.z<15 ? 15 : Mathf.Max(30,1.1f*ObservedHull.Size.z) : 16;
                if(!scan && Seat==Station.Helm && ObservedHull==ShipType.Swift)
                {
                    // Frame Swift broadside at 45% of the width. Allow for the near
                    // side of the hull and keep the stern clear on wide displays.
                    float widthPerMetre=2*eyes.aspect*Mathf.Tan(ViewAngle*Mathf.Deg2Rad*.5f);
                    distance=Mathf.Max(8,ObservedHull.Size.z/(.45f*widthPerMetre)+.7f);
                }
                if(bore)
                {
                    var p=Quaternion.Inverse(view)*(tip-center);
                    float span=Mathf.Max(Mathf.Abs(p.y),Mathf.Abs(p.x)/eyes.aspect);
                    distance=Mathf.Max(distance,span/(.88f*Mathf.Tan(ViewAngle*Mathf.Deg2Rad*.5f))-p.z);
                }
                if(!scan && !InOrbit && OverGround<OceanWorld.LocalRange)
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
                        if(HullSweep.Firm(hit.collider)) distance=Mathf.Min(distance,hit.distance);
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

        float? fallStartHeight;

        public void LifeSupport(float dt)
        {
            if(!(dt>0) || !float.IsFinite(dt) || Halted && Crew?.Active!=true || Lost) return;
            bool outside=Outside;
            // The captain owns the cabin atmosphere. Every player still
            // breathes from and recharges their own bottle during a visit.
            bool visiting=Crew?.Visiting==true;
            if(!visiting) SimulateAir(dt);
            RefreshAir();
            TickBody(dt);
            bool pumping=Pumping;
            sounds.CabinCycle(Atmosphere.Pumping(AirRoom),Atmosphere.Oxygen(AirRoom)>=MinimumAir);
            bool open=OpenAir;
            bool filling=SuitCapacity>0 && !OnSuit && (open || pumping && CabinOxygen>=80);
            RefillingSuit=filling && suitSeconds<SuitCapacity;
            // The compressor of a home slows with the rest of its air.
            double pace=open?RefillTime/OpenRefill:HomeRoom!=null?Home.Here.Power.Share:1;
            DrinkingAir=RefillingSuit || filling && Pack.Room>0;
            // Water squeezes the suit, and the regulator pays for it in gas.
            // Nobody breathes behind the loading view.
            double demand=OnSuit && !Boarding?dt*SuitRate+Feet.TakeVented():0;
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
                if(suitSeconds<=0) Faint("Your air ran out.");
                // On a line the display of the line says it.
                float left=Walk.AirLeft;
                if(left>Spacewalk.Caution(outfit)) scant=false;
                else if(!scant && left<Spacewalk.Recall(outfit) && !Walk.Floating && Pack.Reserve<=0)
                {
                    scant=true;
                }
            }
            else if(RefillingSuit)
                suitSeconds=System.Math.Min(SuitCapacity,suitSeconds+pace*dt*SuitCapacity/RefillTime);
            else if(filling && Pack.Room>0) Pack.Fill(pace*dt*SuitCapacity/RefillTime);

            Recovery = Mathf.MoveTowards(Recovery,0,dt*.85f);
            if(!outside || Lost) { fallStartHeight=null; return; }
            // In orbit and in thin air a line holds whoever leaves the deck. See Spacewalk.
            if(InOrbit || Walk.Floating) { fallStartHeight=null; return; }
            // The deck can be many metres above a dry valley, and its
            // up axis tilts with the landed ship. A suit may walk the
            // sea bed. Only the abyss, or a fall through it, is too far.
            // Flight has moved the ship, but Fall.Tick has yet to place the feet in its new frame.
            var ship=Underfoot;
            var offset=ship.turn*transform.position;
            var altitude=ship.height+offset.y;
            double east=ship.latitude*OceanWorld.Radius+offset.x;
            double north=ship.angle*OceanWorld.Radius+offset.z;
            bool drowning=altitude<=OceanWorld.Waterline(east,north)-OpenOcean.Draft-Wading.DeepestSuit &&
                !OceanWorld.DryAt(east,altitude,north);
            if(!drowning)
            {
                // A buried sill can carry the boots before they reach the cut. During
                // the climb through it the motor is off and down changes direction.
                bool falling=!Passing && (Fall?.Loose==true ? Fall.Speed.y<0 :
                    !Feet.Grounded && !Feet.Climbing && !Feet.OnRungs && Feet.VerticalSpeed<0);
                // Count the drop from where support was lost. The first step off
                // a buried sill can already be many metres below the terrain.
                if(!falling) { fallStartHeight=null; return; }
                fallStartHeight??=altitude;
                if(!BelowFloor(east,altitude,north,fallStartHeight.Value-altitude)) return;
                // The hull and the bank at its door also have physical floors that
                // the terrain column cannot see. Probe in the occupied ship's frame.
                var up=Quaternion.Inverse(ship.turn)*Vector3.up;
                float radius=motor.radius*.8f;
                if(Physics.SphereCast(transform.position+up*(radius+.1f),radius,-up,out var hit,3.1f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && Vector3.Dot(hit.normal,up)>.5f) return;
            }
            fallStartHeight=null;
            Mounted?.ReleaseRider();
            Rescue();
        }

        internal static bool BelowFloor(double east,float altitude,double north,float drop)
        {
            if(drop<3) return false;
            float bed=OceanWorld.TryFloor(east,north,out float found) ? found : OceanWorld.ChartHeight(east,north);
            if(altitude>bed-3) return false;
            // At the lip of a low bore the higher sample may be inside its roof.
            if(GroundLedger.Gap(east,altitude,north) is >0) return false;
            return altitude<=GroundLedger.Floor(east,altitude+.5f,north,bed)-3;
        }
    }
}
