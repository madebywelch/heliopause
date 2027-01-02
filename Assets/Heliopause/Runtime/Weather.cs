using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    public sealed class Weather : MonoBehaviour
    {
        public Transform landscape;
        public Light daylight, readingLight;
        public Renderer readingBulb;
        public AudioSource rain, outside, fans, latch;
        public Light[] cabin;
        public ParticleSystem shower;
        public RainContact Contact {get;private set;}
        public Squall Airflow { get; } = new();
        public WeatherDebug DebugPanel { get; } = new();
        readonly WeatherFog fogBank=new();
        internal readonly DampAir Damp=new();
        readonly Squall walkingAir = new();
        readonly StormFront fronts=new();
        const float Shower=19, Span=40;
        Vector3 rained;
        float drain;
        bool onFoot;
        internal bool InTube { get; private set; }
        internal bool UnderTubeRoof { get; private set; }
        internal Snowfall Snow { get; private set; }
        public Squall LocalAir => onFoot ? walkingAir : Airflow;
        public EngineWash exhaust;
        internal readonly CrashPlume Crash=new();
        public OpenOcean sea;
        public StormAudio StormSound { get; private set; }
        public Soundscape Surroundings { get; private set; }
        Expedition listener;
        float[] intensities;
        readonly Vector4[] weatherDomains=new Vector4[OceanWorld.WorldCount];
        readonly Vector4[] banks=new Vector4[OceanWorld.WorldCount];
        readonly Vector4[] gyres=new Vector4[OceanWorld.WorldCount];
        IslandStream islands;
        internal IslandStream Islands => islands;
        internal Material Rock { get; private set; } // of the ground, with its scanned grain
        internal bool TerrainReady => isActiveAndEnabled && islands!=null && !quitting;
        internal readonly OreSweep Minerals=new();
        Texture2D pressureShell;
        KestrelModel vessel;
        public Vector2 GroundObserver { get; private set; }
        Color fog, sun, ambient, equator, ground;
        float reflection;
        VesselLighting lighting;
        SkyRadiance radiance;
        LightShafts shafts;
        CloudMarch clouds;
        GroundKeep keep;
        bool lit;

        internal void BindLighting(VesselLighting owner) => lighting=owner;

        internal void BindCabin(Light[] fixtures)
        {
            cabin=fixtures;
            intensities=System.Array.ConvertAll(cabin,l=>l.intensity);
        }

        // On Metal Unity's DXC emits a fixed [[color(0)]] for Horizon. When
        // URP merges the skybox with deferred lighting the camera color can
        // be attachment 2 instead. Start a fresh native pass for the skybox.
        sealed class MetalSky : ScriptableRenderPass
        {
            public MetalSky() => renderPassEvent=RenderPassEvent.BeforeRenderingSkybox;

            public void Begin(ScriptableRenderContext context,Camera camera)
            {
                if(camera.clearFlags!=CameraClearFlags.Skybox) return;
                var renderer=camera.TryGetComponent<UniversalAdditionalCameraData>(out var data)
                    ? data.scriptableRenderer : UniversalRenderPipeline.asset.GetRenderer(-1);
                renderer.EnqueuePass(this);
            }

            sealed class Data {}
            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frames)
            {
                // An unsafe pass ends the native pass without issuing any draws.
                using var builder=graph.AddUnsafePass<Data>("Separate Metal sky",out _);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data data,UnsafeGraphContext context) => {});
            }
        }
        MetalSky metalSky;

        void Awake()
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Metal)
            {
                metalSky=new MetalSky();
                RenderPipelineManager.beginCameraRendering+=metalSky.Begin;
            }
            Shader.SetGlobalFloat("_KestrelWeather",0);
            landscape.gameObject.SetActive(false);
            fog=RenderSettings.fogColor;
            sun=daylight.color;
            ambient=RenderSettings.ambientSkyColor;
            equator=RenderSettings.ambientEquatorColor;
            ground=RenderSettings.ambientGroundColor;
            reflection=RenderSettings.reflectionIntensity;
            BindCabin(cabin);
            StormSound = new StormAudio(outside,rain,fans);
            (outside,rain) = (StormSound.Wind,StormSound.Rain);
            shower.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = shower.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var speed = shower.velocityOverLifetime;
            speed.space = ParticleSystemSimulationSpace.World;
            var shape = shower.shape;
            shape.scale = new Vector3(Span,1,Span);
            shower.GetComponent<ParticleSystemRenderer>().minParticleSize = .00155f;
        }

        // A host may be flying over a different Vesper from the title.
        // Drain tile workers before changing the sampler they consult.
        internal void SelectTerrain(int revision)
        {
            if (islands != null && revision == ReliefMap.Revision) return;
            RebuildTerrain(revision);
        }

        internal void RebuildTerrain(int revision)
        {
            Minerals.Clear();
            islands?.Dispose();
            Snow?.Dispose();
            Snow=null;
            ReliefMap.Use(revision);
            var shelf = landscape.Find("Basalt shelf");
            Rock = shelf.Find("Tide pools").GetComponent<Renderer>().sharedMaterial;
            islands = new IslandStream(Rock);
        }

        // Fit the rain and the sky to this ship, one heavy piece for each call.
        // True when they are ready.
        internal bool Fit(Expedition game)
        {
            if(game.Model && !pressureShell) UseVessel(game,game.Model);
            else if(!Contact) Drench(game);
            else return true;
            return false;
        }

        void Drench(Expedition game)
        {
            Contact=shower.gameObject.AddComponent<RainContact>();
            Contact.Initialize(game,vessel);
        }

        void Rain(Expedition game, Vector3 relativeWind, Quaternion inverse, float amount, bool roofed, float dt)
        {
            if(game.Model && !pressureShell) UseVessel(game,game.Model);
            if(!game.Model && sea.Decks.Own==null) BoardOldRig(game);
            if(!Contact) Drench(game);
            // The shaft admits drops even when the eye is dry. Only exposed
            // rain and melting flakes feed the beads on the glass.
            float shaft = InTube && roofed && amount>.005f ? amount : 0;
            if (roofed) amount=0;
            float melt = UnderTubeRoof ? 0 : Snow.Melt;
            bool wet = amount + melt > .005f;
            // Cut emission at the edge, but let the glass and plating drain.
            drain = wet && OceanWorld.World==0 ? 3 : Mathf.Max(0,drain-dt);
            bool active = wet || shaft>0 || drain>0;
            if (shower.gameObject.activeSelf != active) shower.gameObject.SetActive(active);
            if (!active) return;
            if (!wet) amount=melt=0;
            // Aim the emitter upwind.
            if (InTube) relativeWind=Vector3.zero;
            var incoming=relativeWind+Vector3.down*Squall.RainSpeed;
            // The same overhead rain drives both the visible streaks and suit exposure.
            if(LocalAir.Hazard.Acid>0) incoming.y=Mathf.Min(-2,incoming.y);
            Vector3 velocity=inverse*Vector3.ClampMagnitude(incoming,52);
            Vector3 direction = velocity.sqrMagnitude > .01f ? velocity.normalized : Vector3.down;
            // Drops are drawn up to 19 m from the eye. Start them there and send
            // them where a rider will be by the time they arrive.
            float rate=velocity.magnitude;
            var eye=game.eyes.transform.position;
            var pace=(eye-rained)/dt;
            rained=eye;
            var lead=pace.sqrMagnitude<30*30 ? pace*Mathf.Min(1.5f,Shower/rate) : Vector3.zero;
            var particles=shower.main;
            particles.startLifetime=(Shower+9)/Mathf.Max(14,rate);
            shower.transform.SetPositionAndRotation(eye + lead - direction * Shower, Quaternion.FromToRotation(Vector3.down, direction));
            var speed = shower.velocityOverLifetime;
            speed.x = velocity.x;
            speed.y = velocity.y;
            speed.z = velocity.z;
            var emission = shower.emission;
            // Drops per square metre and second, over a square around the eye.
            float flux = Mathf.Min(12.53f, .526f * rate);
            emission.rateOverTime = flux * (amount+shaft) * Span * Span;
            Contact.Flakes = wet ? melt/(amount+melt) : 0;
            Contact.SetFlow(inverse*Vector3.down,velocity,wet ? Airflow.Rain : 0,flux*(amount+melt),inverse*relativeWind,wet ? 1 : Mathf.Min(1,drain));
        }

        // What the way in counts and hurries along.
        internal (int ready,int all) Ground => islands.Laid;
        internal void LayGround(double until) => islands.Lay(until);
        internal (int ready,int all,int failed,int refused,int loading,bool disabled) Voices =>
            Surroundings?.Loaded ?? (0,1,0,0,0,false);
        // Frames of cloud on this view, and a reflection of the sky as it is now.
        internal (int ready,int all) Sky
        {
            get
            {
                const int frames=32;
                bool mirrored=lit && (radiance==null || radiance.Fresh) && lighting?.Near!=false;
                int gathered=!lit ? 0 : clouds==null ? frames : Mathf.Min(frames,clouds.Gathered);
                return (gathered+(mirrored ? 1 : 0),frames+1);
            }
        }

        // Every room and the sky have the images that the surfaces in them reflect.
        internal bool Mirrored => lit && (radiance==null || radiance.Fresh) && lighting?.Lit!=false;

        double sandEast, sandNorth, sandAlong, sandAcross;

        // Turn streamers about the observer. Rotating the whole accumulated
        // drift would sweep the sheet sideways whenever the wind veers.
        void SandTransport(double east, double north, Vector3 wind, float dt)
        {
            double x=east-sandEast, z=north-sandNorth;
            sandEast=east;
            sandNorth=north;
            var flow=new Vector2(wind.x,wind.z);
            float speed=flow.magnitude;
            var heading=flow.normalized;
            // 6510 metres repeats both thread pitches (31 and 3.1) and the 210 m gust.
            sandAlong=(sandAlong+x*heading.x+z*heading.y-.55*speed*dt)%6510;
            sandAcross=(sandAcross-x*heading.y+z*heading.x)%6510;
            Shader.SetGlobalVector("_SandTransport",new Vector4(flow.x,flow.y,(float)sandAlong,(float)sandAcross));
        }

        public void Simulate(Expedition game, float dt)
        {
            if (dt <= 0) return;
            double latitude = game.Latitude, angle = game.SurfaceAngle;
            double east = latitude * OceanWorld.Radius, north = angle * OceanWorld.Radius;
            float height = game.InOrbit ? game.Altitude : game.Local.Position.y;
            float altitude = Mathf.Max(0, height);
            var origin = OceanWorld.Point(latitude, angle);
            DebugPanel.Refresh(game,origin);
            if(game.Crew is { Active:true } crew) Airflow.Follow(crew.WeatherTime,altitude,origin);
            else Airflow.Tick(dt * game.Warp, altitude, origin);
            var rotation = game.Rotation;
            var inverse = Quaternion.Inverse(rotation);
            onFoot = game.Outside;
            var centre = onFoot ? game.eyes.transform.position : Vector3.zero;
            var observer = rotation * centre;
            float eyeAltitude = Mathf.Max(0, height + observer.y);
            var air = LocalAir;
            var column = onFoot ? air.Observe(Airflow, origin, angle, eyeAltitude, observer) : origin;
            Snow ??= new Snowfall();
            Snow.Sense(game,Airflow,air,onFoot ? observer : Vector3.zero,altitude,dt*game.Warp);
            float storm = air.Storm;
            bool airless = !OceanWorld.HasAir(OceanWorld.World);
            float space = airless ? 1 : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2400, Squall.AtmosphereTop * .65f, altitude));
            float atmosphere = Airflow.Density;
            float dust = Squall.Aerosol(OceanWorld.World);
            Vector4 aerosols=default;
            for(int i=0;i<OceanWorld.WorldCount;i++)
            {
                weatherDomains[i]=Airflow.Domain(i);
                banks[i]=Airflow.BankShift(i);
                gyres[i]=Squall.Gyre(i,Airflow.Seconds);
                if(i<4) aerosols[i]=Squall.Aerosol(i);
            }
            Shader.SetGlobalVectorArray("_Weather",weatherDomains);
            Shader.SetGlobalVectorArray("_Bank",banks);
            Shader.SetGlobalVector("_VesperBanks",new Vector4(Squall.VesperLift,Squall.VesperDrying,Squall.ShowerStart,Squall.ShowerFull));
            Shader.SetGlobalVectorArray("_Gyre",gyres);
            Synoptic.Upload(Airflow.Seconds);
            OchreStorms.Upload(Airflow.Seconds);
            Shader.SetGlobalVector("_Aerosols",aerosols);
            Shader.SetGlobalVector("_AirMass",new Vector4(air.Wind.x,air.Wind.z,Airflow.Seconds,atmosphere));
            if(OceanWorld.World==OceanWorld.Ochre)
                SandTransport(east+observer.x,north+observer.z,air.SurfaceWind,dt*game.Warp);
            // Whoever falls has a wind of their own.
            var relativeWind = air.Wind - (game.Fall?.Loose==true ? game.Fall.Speed : game.Local.Velocity);
            var wind = inverse * Vector3.ClampMagnitude(relativeWind, 36);
            Shader.SetGlobalVector("_Gust", new Vector4(wind.x, wind.y, wind.z, wind.magnitude));
            // Keep the offshore current bands and shoreline ripples coherent
            // for a new arrival, without integrating a pilot's flight path.
            Shader.SetGlobalVector("_WindDrift", game.Crew?.Active==true ?
                Squall.Flow(OceanWorld.World)*(float)game.EcologyTime : Airflow.Drift);
            Shader.SetGlobalFloat("_RainAmount", air.Rain);
            Shader.SetGlobalFloat("_OchreAcid",air.Hazard.Acid);
            bool roofed = game.Below || onFoot && GroundLedger.Cover(east + observer.x, height + observer.y, north + observer.z) > 0;
            fogBank.Upload(game,east,north,height,eyeAltitude,roofed,dt);

            float flash = air.Flash*game.Settings.Flash;
            float bottom = air.CloudBase, top = air.CloudTop;
            float mist = air.Coverage * Mathf.SmoothStep(0,1,Mathf.InverseLerp(bottom-210,bottom+190,eyeAltitude)) *
                         Mathf.SmoothStep(0,1,Mathf.InverseLerp(top+120,top-270,eyeAltitude));
            mist = Mathf.Max(mist,air.Conditions.Heap);
            Shader.SetGlobalFloat("_SheetFlash", flash);
            Shader.SetGlobalFloat("_Flight", space);
            Shader.SetGlobalFloat("_Mist", mist * (.08f + .18f * storm));
            Shader.SetGlobalVector("_CloudLayer", new Vector4(bottom, top, storm, mist));
            var hullWind = onFoot ? inverse * Vector3.ClampMagnitude(Airflow.Wind - game.Local.Velocity, 36) : wind;
            exhaust.Simulate(game,atmosphere,hullWind,dt);
            Crash.Tick(game,dt);

            FlightScenery.Apply(game,latitude, angle, height, rotation);
            // All visible grids follow a walking observer. Leave the deck as
            // the physical origin for landing gear, spray and engine wash.
            GroundObserver = new Vector2(observer.x, observer.z);
            Shader.SetGlobalVector("_GroundObserver", observer);
            Shader.SetGlobalVector("_OilSeep",game.Drill.Seep(OceanWorld.World,east,north,observer));
            islands.Update(east, north, height, inverse, game.Local.Velocity, observer, air.Wind, air.Rain, game.Fall?.Active==true ? eyeAltitude : float.PositiveInfinity);
            InTube=onFoot && islands.InTube;
            UnderTubeRoof=InTube && roofed;
            Shader.SetGlobalFloat("_HallFall",InTube ? 1 : 0);
            Rain(game,relativeWind,inverse,air.Rain,roofed,dt);
            Crash.Press(game);
            bool nearby = (game.Fall?.Active==true ? Mathf.Min(altitude, eyeAltitude) : altitude) < OceanWorld.LocalRange && OceanWorld.HasSea(OceanWorld.World);
            // A high valley can have contact tiles far above the sea grid's
            // ceiling. Keep their renderer alive while those tiles are wet.
            nearby |= OceanWorld.RiverTree(OceanWorld.World) && islands.River != null;
            if (sea.gameObject.activeSelf != nearby) sea.gameObject.SetActive(nearby);
            if (nearby)
            {
                sea.SetRiver(islands.River);
                sea.Simulate(east, north, height, rotation, game.Local.Velocity, exhaust, Airflow, dt, observer);
            }
            else if (altitude < 6500) sea.Sample(east, north, Airflow);
            var up = inverse * Vector3.up;
            // Use the hull's sampled waterplane, so the glass and rain do not
            // submerge at mean sea level as the ship drops into a trough.
            // A wreck or a hole inland can lie below the datum of a distant sea.
            bool dry = game.Local.Embedded || roofed || height + observer.y < 20 && OceanWorld.DryPit(east + observer.x, north + observer.z);
            // A deep excavation can take the camera more than 100 m below the ship.
            float waterline = OceanWorld.Waterline(east, north);
            float datum = height + OpenOcean.Draft - waterline;
            // Lower the contact plane in dry excavations without moving the
            // spherical sea behind the waves or changing the eye height for haze.
            float surfaceDistance = !dry && game.WaterSite && height < 9 ? height + OpenOcean.Draft - game.Local.WaveHeight : datum;
            float contact = dry ? 100 + OpenOcean.Draft - Mathf.Min(0, observer.y) : surfaceDistance;
            Shader.SetGlobalVector("_WaterPlane", new Vector4(up.x, up.y, up.z, contact));
            // Highland clips distant ground behind the spherical sea. Raising
            // that sphere to the local river hides the whole valley downstream.
            Shader.SetGlobalFloat("_SeaDistance", waterline > 0 ? height + OpenOcean.Draft : surfaceDistance);
            Shader.SetGlobalVector("_SnowPlane", new Vector4(up.x, up.y, up.z, datum));

            LightSky(game,air,column,inverse,eyeAltitude,space,dust);
            Damp.Upload(game,air,daylight.intensity,east,north,height,eyeAltitude,roofed,dt);
            fronts.Render(game,Airflow);
            for (int i=0; i<cabin.Length; ++i) cabin[i].intensity = intensities[i] * (1-.5f*space) * (game.VesselLights?.Share(i)??1);

            Snow.Render(game,air,Contact,inverse,onFoot ? observer : Vector3.zero,eyeAltitude,dt);
            lighting?.Update(game,dt);
            if(!lit)
            {
                lit=true;
                radiance=SkyRadiance.Create();
                shafts=LightShafts.Create(game);
                clouds=CloudMarch.Create(game);
                keep=GroundKeep.Create(game);
            }
            clouds?.Simulate(air);
            keep?.Stand(east,north,height,rotation);
            // Its first image waits for its shaders, like those of the rooms.
            if(!game.AtTitle || Pipelines.Ready) radiance?.Update(rotation,daylight,altitude,air,dt);

            listener = game;
            Surroundings ??= new Soundscape(game);
            Surroundings.Tick(dt);
            StormSound.Hush = Snow.Hush;
            StormSound.Cutoff = Surroundings.Cutoff(0);
            StormSound.Home = game.Passage;
            (StormSound.Lee,StormSound.Sky,StormSound.Drift) = (Surroundings.Lee,Surroundings.Sky,Surroundings.Drift);
            (StormSound.Helmet,StormSound.Others) = (Surroundings.Here.Helmet,game.sounds ? game.sounds.Others : 1);
            StormSound.Yield = game.sounds ? game.sounds.Yield : 1;
            // The view from outside follows the ship and has no wind of its own.
            StormSound.Motion = game.Exterior ? 0 : (relativeWind-air.Wind).magnitude;
            if(game.Route.Active || game.Lost) StormSound.Stop();
            else StormSound.Tick(air,relativeWind*Surroundings.Lee,rotation*game.eyes.transform.right,
                StormAudio.Aperture(game),game.Settings.weather,dt);
        }

        // A lost expedition stops calling Simulate on subsequent frames.
        void LateUpdate()
        {
            if (!listener || !listener.Lost) return;
            StormSound.Stop();
            Surroundings?.Stop();
        }

        // How far a pilot makes out the ground, in metres: what the sun, the moon and the
        // sky leave on it, through the rain, snow, cloud or fog in between.
        internal float Sight(Expedition game)
        {
            float extinction=LocalAir.Conditions.extinction+(Snow?.Veil ?? 0);
            float sight=Mathf.Min(3000,1.98f/Mathf.Max(1e-6f,extinction));
            if(fogBank.Haze>0) sight=Mathf.Min(sight,3.9f/fogBank.Haze);
            // As TerrainLight in MarineSky.hlsl, without the flashes of lightning.
            Color fill=Shader.GetGlobalVector("_GroundLight"), beam=daylight.color.linear;
            float lamp=Mathf.Max(0,daylight.intensity-LocalAir.Flash*game.Settings.Flash*3);
            float down=Mathf.Max(0,-(game.Rotation*daylight.transform.forward).y);
            float light=.59f*Luminance(fill)+.47f*lamp*down*Luminance(beam);
            // Read off pictures from the helm: at .10, a full moon or late dusk, the land is
            // black beyond the nearest trees. At .28, just after sunset, it is all there.
            float seen=Mathf.InverseLerp(.08f,.28f,light);
            return Mathf.Max(10,sight*seen*seen);
        }
        static float Luminance(Color c) => .2126f*c.r+.7152f*c.g+.0722f*c.b;

        void LightSky(Expedition game, Squall air, Vector3 origin, Quaternion inverse, float altitude, float space, float dust)
        {
            if(!OceanWorld.HasAir(OceanWorld.World))
            {
                SatelliteLight.Airless(game,daylight,inverse,radiance?.Ready==true);
                return;
            }
            var star = SolarSystem.Observe(game);
            float elevation = star.Direction.y;
            float bottom = air.CloudBase, top = air.CloudTop;
            float overhead = 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(bottom,top,altitude));
            // A low sun illuminates the hull through a different cloud column
            // from the zenith. Project to the same layer as Horizon.shader.
            float beamCoverage = 0;
            if (overhead>0 && star.Visibility>0)
            {
                Vector3 column = Squall.LightColumn(OceanWorld.World,origin,star,altitude,bottom,top);
                beamCoverage = air.CoverageAt(column)*overhead;
                beamCoverage = 1-(1-beamCoverage)*(1-air.HeapShade(origin,star,altitude));
            }
            // Falling snow scatters the sun until nothing casts a sharp shadow, and
            // the white ground sends the light back up.
            float white = SnowReading.Rise(.12f,.6f,Snow.Air.Fall);
            beamCoverage = Mathf.Lerp(beamCoverage,1,white);
            float sunset = Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.18f,.13f,elevation));
            float clearBeam = Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.03f,.36f,elevation));
            float warmth = (1-clearBeam)*(1-space);
            float twilight = sunset * warmth;
            // Reflected light belongs to the surface below the ship. Direct
            // sunlight can still reach the ship above the night-side horizon.
            float eclipse = Mathf.Lerp(1,star.Visibility,clearBeam);
            float skylight = sunset * Mathf.Lerp(.24f,1,eclipse);
            // The distant haze spans the whole front. A dry break in Vesper's
            // high banks can light the ground without lighting all that air.
            float beam=clearBeam*star.Visibility*(1-space)*(1-.86f*beamCoverage);
            float regional=beam*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.76f,air.Storm)));
            float fair=regional;
            if(OceanWorld.World==0)
            {
                // Preserve Squall's clear and rainy departure ranges.
                float front=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.42f,.76f,air.Storm));
                float rain=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.34f,air.Conditions.Rain));
                float local=beam*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.76f,beamCoverage)));
                fair=Mathf.Lerp(regional,Mathf.Max(regional,local),front*(1-rain));
            }
            Color shade = Color.Lerp(new Color(.046f,.070f,.126f),Color.white,skylight);
            shade = Color.Lerp(shade,new Color(.92f,.49f,.32f),twilight*.82f);
            // The sky is as bright as the star makes it. Match SkyPower.
            float power = Mathf.Lerp(1,Mathf.Pow(Mathf.Min(star.Brightness,4),.75f),sunset);
            shade *= power*(1-.19f*air.Coverage*overhead)*(1+.45f*white);
            // Open sky on the plateau reflects warm light into the shade.
            shade *= Color.Lerp(Color.white,new Color(1.42f,1.34f,1.14f),fair);
            float acid=air.Hazard.Acid;
            shade*=Color.Lerp(Color.white,new Color(1.07f,.98f,.78f),acid);
            shade+=new Color(.050f,.062f,.080f)*(SatelliteLight.Moon(game,out _)*(1-skylight)*(1-.6f*beamCoverage));
            // The ledge screens direct light and the sky probe together.
            // Local lights, including the work lamp, keep their full output.
            float skyShare=1;
            if(onFoot && OceanWorld.World==LifeLake.Home)
            {
                var eye=game.Rotation*game.eyes.transform.position;
                float y=game.Local.Position.y+eye.y;
                if(LifeLake.InBell(game.Latitude*OceanWorld.Radius+eye.x,y,game.SurfaceAngle*OceanWorld.Radius+eye.z,out var field))
                    skyShare=Mathf.InverseLerp(RimePit.Roof,LifeLake.Hall,y-field.pit.low);
            }
            FlightScenery.Illuminate(star,beamCoverage,shade*skyShare);
            Color daylightFog = Color.Lerp(fog,new Color32(125,105,82,255),dust);
            daylightFog=Color.Lerp(daylightFog,new Color32(133,119,83,255),acid);
            Color haze = Color.Lerp(new Color32(19,27,45,255),daylightFog,skylight);
            var horizonTint = OceanWorld.World==0 ? new Color32(235,137,167,255) : new Color32(232,172,104,255);
            haze = Color.Lerp(haze,horizonTint,twilight*.71f);
            haze=Color.Lerp(haze,Color.Lerp(new Color(.87f,.88f,.89f),new Color(1,.81f,.62f),dust),regional*.85f);
            haze=Color.Lerp(haze,new Color(.60f,.635f,.675f)*Mathf.Lerp(.16f,1,skylight),.9f*white);
            float glow = Mathf.Pow(power,1/2.2f); // These colours are not linear yet.
            glow *= skyShare;
            haze *= glow;
            // Under Vesper's rain deck the droplets see the overcast sky,
            // not the fair-weather horizon. Use MarineSky's linear rain colour
            // with the same sun, cloud shade and moonlight as the sky above.
            if(OceanWorld.World==0 && air.Rain>0)
            {
                float wet=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.42f,air.Rain));
                Color overcast=new Color(.015f,.029f,.056f)*shade*skyShare;
                haze=Color.Lerp(haze,overcast.gamma,wet);
            }
            RenderSettings.fogColor = haze;
            Color ambientDay = Color.Lerp(ambient,new Color32(143,120,95,255),dust);
            Color sky = Color.Lerp(new Color32(39,50,73,255),ambientDay,skylight);
            sky=Color.Lerp(sky,new Color(.72f,.80f,.93f),fair*.85f);
            Color drift = Color.Lerp(new Color(.62f,.66f,.72f),new Color(.66f,.55f,.52f),twilight);
            VesselLighting.Ambient(inverse*Vector3.up,
                glow*Color.Lerp(Color.Lerp(sky,new Color32(141,87,74,255),twilight*.63f),drift*1.06f,white*skylight),
                glow*Color.Lerp(new Color32(23,29,44,255),Color.Lerp(Color.Lerp(equator,new Color(.59f,.62f,.69f),fair),drift,white),skylight),
                glow*Color.Lerp(new Color32(11,13,20,255),Color.Lerp(Color.Lerp(ground,new Color(.37f,.31f,.24f),fair),drift*.82f,white),skylight),space,
                PlanetShine(star.Direction.y,star.Brightness,dust)*space,altitude);
            // The live cube already darkens with the sky it shows.
            RenderSettings.reflectionIntensity = skyShare*(radiance?.Ready==true ? 1 : reflection*Mathf.Lerp(.16f,1,skylight));
            Color clearSun = Color.Lerp(Color.Lerp(sun,new Color32(255,211,154,255),dust),
                new Color32(255,248,225,255),space);
            clearSun=Color.Lerp(clearSun,new Color(1,.878f,.72f),fair*.9f);
            // A far star is pale. Its light on the snow of Rime has no gold in it.
            clearSun=Color.Lerp(clearSun,new Color(.90f,.955f,1),Mathf.Clamp01(1.5f*(1-star.Brightness))*(1-dust*.5f));
            daylight.color = Color.Lerp(clearSun,new Color32(255,134,68,255),warmth);
            float sunlight = star.Brightness*star.Visibility*(1-.68f*beamCoverage)*(1-.6f*white);
            float strength = Mathf.Lerp(.73f,1.66f,Mathf.Lerp(clearBeam,1,space));
            daylight.intensity = Mathf.Min(10,strength*sunlight*(1+1.19f*fair)) + air.Flash*game.Settings.Flash*3;
            if (OceanWorld.Highland(OceanWorld.World))
                HillShade.Apply(daylight,game.Latitude*OceanWorld.Radius+GroundObserver.x,
                    game.SurfaceAngle*OceanWorld.Radius+GroundObserver.y,altitude,star.Direction,Time.deltaTime);
            // Express the incoming light in ship space, including bank and pitch.
            var upAxis = Mathf.Abs(elevation)>.998f ? Vector3.forward : Vector3.up;
            daylight.transform.rotation = inverse*Quaternion.LookRotation(-star.Direction,upAxis);
            SatelliteLight.Moonlight(game,star,daylight,inverse,air.Coverage*overhead);
            daylight.intensity*=skyShare;
            // Exterior shaders account for the extra rain optical depth.
            // Cap ordinary material fog so it cannot fill the pressure cabin.
            float extinction = air.Conditions.extinction+Snow.Veil;
            // The chase camera can sit beyond the pilot's entire visual
            // range. Preserve contact with the terrain directly under the
            // ship, while keeping the pilot's measured sightline unchanged.
            if(game.Exterior)
            {
                float standOff=game.eyes.transform.position.magnitude;
                float depth=.89f*standOff*extinction;
                extinction/=Mathf.Sqrt(1+depth*depth);
            }
            // Thin it to nothing instead of switching it off. The switch gave
            // every material a second set of shaders, all built in the frame
            // that climbed past 12 km.
            RenderSettings.fog = true;
            // Outdoors a blizzard may hide the ship as well as the land.
            float cabin = .014f+(onFoot || game.Exterior ? .75f*Snow.Veil : 0);
            RenderSettings.fogDensity = altitude < 12000 ? Mathf.Min(cabin, extinction) : 0;
            var scatter = haze.linear;
            Shader.SetGlobalVector("_MarineFog", new Vector4(scatter.r, scatter.g, scatter.b, extinction));
            // Curtains of snow fall slower than rain, so the wind lays them over.
            Shader.SetGlobalVector("_FrontRain", new Vector4(Mathf.Clamp01(air.Rain+.7f*Snow.Air.Fall), air.Severity,
                RenderSettings.fogDensity, Mathf.Max(2,Mathf.Lerp(Squall.RainSpeed,5,air.Frozen)-air.Wind.y)));
        }

        // Sunlight that the land and the clouds below throw back into orbit, as linear
        // radiance. Averaged over what is in sight from there, so it fades towards the
        // night side and does not end where the sun sets under the ship.
        static Color PlanetShine(float elevation,float brightness,float dust)
        {
            const float sight=.34f;
            float lit=elevation>sight ? elevation : elevation<-sight ? 0 : (elevation+sight)*(elevation+sight)/(4*sight);
            return Color.Lerp(new Color(.24f,.30f,.41f),new Color(.40f,.29f,.20f),dust)*(1.66f*brightness*lit);
        }

        // Boarding another airframe keeps the player's walking rig but
        // changes the shell used by rain, leaves, spray and the ocean.
        internal void UseVessel(Expedition game,KestrelModel model)
        {
            if(!model || model==vessel && pressureShell) return;
            if(Contact)
            {
                Contact.enabled=false;
                Destroy(Contact);
                Contact=null;
                Snow?.Board();
                shower.Clear();
            }
            if(pressureShell) Destroy(pressureShell);
            vessel=model;
            pressureShell=WeatherShell.Build(model);
            sea.Decks.Board(model.Type.Name,() => HullVolume.Of(model));
            BindShell();
        }

        // The old rig's hull and cabin stand in the scene, not in a ship file.
        void BoardOldRig(Expedition game) => sea.Decks.Board("Surveyor",
            () => HullVolume.Of("Surveyor",game.damage.skin.transform,game.avionics.transform));

        void BindShell()
        {
            Shader.SetGlobalTexture("_PressureShell",pressureShell);
            Shader.SetGlobalVector("_PressureScale",new Vector4(WeatherShell.Scale/pressureShell.width,
                WeatherShell.Scale/pressureShell.height,0,0));
            Shader.SetGlobalFloat("_KestrelWeather",vessel.Type.ShellKind);
        }

        internal void Part(Collider body,bool open) => islands?.Part(body,open);

#if UNITY_EDITOR
        void ChangingTerrain(int world)
        {
            if(Minerals.Origin.World==world) Minerals.Clear();
        }
#endif

        void OnEnable()
        {
#if UNITY_EDITOR
            ReliefMap.BeforeChange+=ChangingTerrain;
#endif
            if(pressureShell) BindShell();
        }

        // The last save still needs the live revision during OnApplicationQuit.
        // Release the survey after the tile workers have stopped reading it.
        bool quitting;
        void OnApplicationQuit()
        {
            quitting=true;
            Minerals.Clear();
        }

        void OnDestroy()
        {
            if(pressureShell) Destroy(pressureShell);
            if(metalSky!=null) RenderPipelineManager.beginCameraRendering-=metalSky.Begin;
            lighting?.Dispose();
            radiance?.Dispose();
            shafts?.Dispose();
            clouds?.Dispose();
            keep?.Dispose();
            fronts.Dispose();
            Crash.Dispose();
            Minerals.Clear();
            islands?.Dispose();
            Snow?.Dispose();
            if (quitting) ReliefMap.Release();
            fogBank.Dispose();
            Damp.Dispose();
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            ReliefMap.BeforeChange-=ChangingTerrain;
#endif
            Minerals.Clear();
            DebugPanel.Clear();
            fronts.Hide();
            Shader.SetGlobalFloat("_KestrelWeather",0);
            Shader.SetGlobalTexture("_PressureShell",null);
            Shader.SetGlobalVector("_FrontRain",Vector4.zero);
            Shader.SetGlobalFloat("_OchreAcid",0);
            StormSound?.Stop();
            Surroundings?.Stop();
            Snow?.Hide();
            onFoot=false;
            Shader.SetGlobalFloat("_Flight",0);
            FlightScenery.Reset();
            GroundObserver = Vector2.zero;
            Shader.SetGlobalVector("_GroundObserver",Vector4.zero);
            Shader.SetGlobalVector("_Gust",Vector4.zero);
            Shader.SetGlobalVector("_WindDrift",Vector4.zero);
            Shader.SetGlobalVector("_AirMass",Vector4.zero);
            Shader.SetGlobalVector("_SandTransport",Vector4.zero);
            Shader.SetGlobalVector("_PanFog",Vector4.zero);
            Shader.SetGlobalVector("_MarineFog",Vector4.zero);
            Shader.SetGlobalVector("_CloudLayer",Vector4.zero);
            Shader.SetGlobalVector("_WaterPlane",Vector4.zero);
            Shader.SetGlobalFloat("_SeaDistance",0);
            Shader.SetGlobalVector("_WaveOffset",Vector4.zero);
            Shader.SetGlobalFloat("_RainAmount",0);
            Shader.SetGlobalFloat("_HallFall",0);
            Shader.SetGlobalFloat("_Mist",0);
            Shader.SetGlobalFloat("_SheetFlash",0);
        }
    }
}
