using UnityEngine;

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
        readonly Squall walkingAir = new();
        bool onFoot;
        public Squall LocalAir => onFoot ? walkingAir : Airflow;
        public EngineWash exhaust;
        public OpenOcean sea;
        public StormAudio StormSound { get; private set; }
        Expedition listener;
        float[] intensities;
        Vector3 surface;
        IslandStream islands;
        public Vector2 GroundObserver { get; private set; }
        Color fog, sun, ambient, equator, ground;
        float reflection;
        VesselLighting lighting;

        void Awake()
        {
            surface = landscape.position;
            fog=RenderSettings.fogColor;
            sun=daylight.color;
            ambient=RenderSettings.ambientSkyColor;
            equator=RenderSettings.ambientEquatorColor;
            ground=RenderSettings.ambientGroundColor;
            reflection=RenderSettings.reflectionIntensity;
            intensities = System.Array.ConvertAll(cabin, l => l.intensity);
            StormSound = new StormAudio(outside,rain);
            var shelf = landscape.Find("Basalt shelf");
            islands = new IslandStream(shelf.Find("Tide pools").GetComponent<Renderer>().sharedMaterial, shelf, surface);
            shower.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = shower.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var speed = shower.velocityOverLifetime;
            speed.space = ParticleSystemSimulationSpace.World;
            shower.GetComponent<ParticleSystemRenderer>().minParticleSize = .00155f;
        }

        void Rain(Expedition game, Vector3 relativeWind, Quaternion inverse, Vector3 centre, float amount)
        {
            if(!Contact)
            {
                Contact=shower.gameObject.AddComponent<RainContact>();
                Contact.Initialize(game);
            }
            bool wet = amount > .005f;
            if (shower.gameObject.activeSelf != wet) shower.gameObject.SetActive(wet);
            if (!wet) return;
            // Aim the emitter upwind. Its footprint stays centred even in a hard bank.
            Vector3 velocity = inverse * Vector3.ClampMagnitude(relativeWind + Vector3.down * 15, 52);
            Vector3 direction = velocity.sqrMagnitude > .01f ? velocity.normalized : Vector3.down;
            shower.transform.SetPositionAndRotation(centre - direction * 10, Quaternion.FromToRotation(Vector3.down, direction));
            var speed = shower.velocityOverLifetime;
            speed.x = velocity.x;
            speed.y = velocity.y;
            speed.z = velocity.z;
            var emission = shower.emission;
            emission.rateOverTime = Mathf.Min(39300, 1650 * velocity.magnitude) * amount;
            Contact.SetFlow(inverse*Vector3.down,velocity,Airflow.Rain);
        }

        public void Simulate(Expedition game, float dt)
        {
            if (dt <= 0) return;
            double latitude = game.Latitude, angle = game.SurfaceAngle;
            double east = latitude * OceanWorld.Radius, north = angle * OceanWorld.Radius;
            float height = game.InOrbit ? game.Altitude : game.Local.Position.y;
            float altitude = Mathf.Max(0, height);
            float flight = Mathf.Clamp01(altitude / 2050);
            var origin = OceanWorld.Point(latitude, angle);
            Airflow.Tick(dt * game.Warp, altitude, origin);
            var rotation = game.Rotation;
            var inverse = Quaternion.Inverse(rotation);
            onFoot = game.Outside;
            var centre = onFoot ? game.eyes.transform.position : Vector3.zero;
            var observer = rotation * centre;
            float eyeAltitude = Mathf.Max(0, height + observer.y);
            var air = LocalAir;
            var column = onFoot ? air.Observe(Airflow, origin, angle, eyeAltitude, observer) : origin;
            float storm = air.Storm;
            float space = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2400, Squall.AtmosphereTop * .65f, altitude));
            float atmosphere = Airflow.Density;
            float dust = Squall.Aerosol(OceanWorld.World);
            Shader.SetGlobalVector("_WeatherA", Airflow.Domain(0));
            Shader.SetGlobalVector("_WeatherB", Airflow.Domain(1));
            Shader.SetGlobalVector("_BankA", Airflow.BankShift(0));
            Shader.SetGlobalVector("_BankB", Airflow.BankShift(1));
            Shader.SetGlobalVector("_GyreA", Squall.Gyre(0, Airflow.Seconds));
            Shader.SetGlobalVector("_GyreB", Squall.Gyre(1, Airflow.Seconds));
            Shader.SetGlobalVector("_AirMass", new Vector4(Squall.Aerosol(0), Squall.Aerosol(1), Airflow.Seconds, atmosphere));
            var relativeWind = air.Wind - game.Local.Velocity;
            var wind = inverse * Vector3.ClampMagnitude(relativeWind, 36);
            Shader.SetGlobalVector("_Gust", new Vector4(wind.x, wind.y, wind.z, wind.magnitude));
            Shader.SetGlobalVector("_WindDrift", Airflow.Drift);
            Shader.SetGlobalFloat("_RainAmount", air.Rain);
            Rain(game, relativeWind, inverse, centre, air.Rain);

            float flash = air.Flash;
            float bottom = air.CloudBase, top = air.CloudTop;
            float mist = air.Coverage * Mathf.SmoothStep(0,1,Mathf.InverseLerp(bottom-210,bottom+190,eyeAltitude)) *
                         Mathf.SmoothStep(0,1,Mathf.InverseLerp(top+120,top-270,eyeAltitude));
            Shader.SetGlobalFloat("_SheetFlash", flash);
            Shader.SetGlobalFloat("_Flight", space);
            Shader.SetGlobalFloat("_Mist", mist * (.08f + .18f * storm));
            Shader.SetGlobalVector("_CloudLayer", new Vector4(bottom, top, storm, mist));
            var hullWind = onFoot ? inverse * Vector3.ClampMagnitude(Airflow.Wind - game.Local.Velocity, 36) : wind;
            exhaust.Simulate(game,atmosphere,hullWind,dt);

            FlightScenery.Apply(latitude, angle, height, rotation);
            // All visible grids follow a walking observer. Leave the deck as
            // the physical origin for landing gear, spray and engine wash.
            GroundObserver = new Vector2(observer.x, observer.z);
            Shader.SetGlobalVector("_GroundObserver", observer);
            islands.Update(east, north, height, inverse, game.Local.Velocity, observer);
            bool nearby = altitude < OceanWorld.LocalRange;
            if (sea.gameObject.activeSelf != nearby) sea.gameObject.SetActive(nearby);
            if (nearby)
                sea.Simulate(east, north, height, rotation, game.Local.Velocity, exhaust, Airflow, dt, observer);
            else if (altitude < 6500) sea.Sample(east, north, Airflow);
            FlightScenery.Target(game.Route.Target,altitude>2400?game.Route.TargetRadius:0);
            FlightScenery.Departure(game.Route.Departure,game.Route.Active?game.Route.HomeRadius:0);
            var up = inverse * Vector3.up;
            // Use the hull's sampled waterplane, so the glass and rain do not
            // submerge at mean sea level as the ship drops into a trough.
            float surfaceLevel = game.WaterSite && height < 9 ? game.Local.WaveHeight : OceanWorld.Waterline(east, north);
            float seaDistance = height + OpenOcean.Draft - surfaceLevel;
            Shader.SetGlobalVector("_WaterPlane", new Vector4(up.x, up.y, up.z, seaDistance));

            const float shelfRange = OceanWorld.LocalRange + OceanWorld.ShelfRadius;
            var walking = origin + new Vector3(observer.x,0,observer.z);
            bool home = OceanWorld.World==0 && nearby &&
                Mathf.Min(origin.sqrMagnitude, walking.sqrMagnitude) < shelfRange*shelfRange;
            if (landscape.gameObject.activeSelf != home) landscape.gameObject.SetActive(home);
            if (home)
            {
                float shock = game.Local.Impact;
                float rebound = shock * .052f * Mathf.Sin((1-shock)*9);
                var local = new Vector3(origin.x, height - rebound, origin.z);
                landscape.SetPositionAndRotation(inverse * (surface - local), inverse);
            }
            LightSky(game,air,column,inverse,eyeAltitude,space,dust);
            for (int i=0; i<cabin.Length; ++i) cabin[i].intensity = intensities[i] * (1-.5f*space);

            lighting ??= new VesselLighting(game);
            lighting.Update(game,dt);

            listener = game;
            if(game.Route.Active || game.Lost) StormSound.Stop();
            else StormSound.Tick(air,relativeWind,rotation*game.eyes.transform.right,
                StormAudio.Aperture(game),game.Settings.ambience,dt);
            fans.volume = (game.systems.IsOn("Ventilation")?1:0) * (1-StormSound.Exposure)
                * (.12f+.48f*space+.25f*Mathf.Sin(flight*Mathf.PI));
        }

        // A lost expedition stops calling Simulate on subsequent frames.
        void LateUpdate()
        {
            if (!listener || !listener.Lost) return;
            StormSound.Stop();
            fans.volume = 0;
        }

        void LightSky(Expedition game, Squall air, Vector3 origin, Quaternion inverse, float altitude, float space, float dust)
        {
            var star = SolarSystem.Observe(game);
            float elevation = star.Direction.y;
            float bottom = air.CloudBase, top = air.CloudTop;
            float overhead = 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(bottom,top,altitude));
            // A low sun illuminates the hull through a different cloud column
            // from the zenith. Project to the same layer as Horizon.shader.
            float beamCoverage = 0;
            if (overhead>0 && star.Visibility>0)
            {
                Vector3 normal = origin/(float)OceanWorld.Radius+Vector3.up;
                float path = Mathf.Max(0,Mathf.Lerp(bottom,top,.26f)-altitude)/Mathf.Max(.14f,elevation);
                Vector3 column = origin+(star.PlanetDirection-elevation*normal)*path;
                beamCoverage = air.CoverageAt(column)*overhead;
            }
            float sunset = Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.18f,.13f,elevation));
            float clearBeam = Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.03f,.36f,elevation));
            float warmth = (1-clearBeam)*(1-space);
            float twilight = sunset * warmth;
            // Reflected light belongs to the surface below the ship. Direct
            // sunlight can still reach the ship above the night-side horizon.
            float eclipse = Mathf.Lerp(1,star.Visibility,clearBeam);
            float skylight = sunset * Mathf.Lerp(.24f,1,eclipse);
            float fair=clearBeam*star.Visibility*(1-space)*(1-.86f*beamCoverage)*
                (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.76f,air.Storm)));
            Color shade = Color.Lerp(new Color(.046f,.070f,.126f),Color.white,skylight);
            shade = Color.Lerp(shade,new Color(.92f,.49f,.32f),twilight*.82f);
            shade *= 1-.19f*air.Coverage*overhead;
            // Open sky on the plateau reflects warm light into the shade.
            shade *= Color.Lerp(Color.white,new Color(1.42f,1.34f,1.14f),fair);
            FlightScenery.Illuminate(star,beamCoverage,shade);
            Color daylightFog = Color.Lerp(fog,new Color32(125,105,82,255),dust);
            Color haze = Color.Lerp(new Color32(19,27,45,255),daylightFog,skylight);
            haze = Color.Lerp(haze,new Color32(195,102,66,255),twilight*.71f);
            haze=Color.Lerp(haze,Color.Lerp(new Color(.87f,.88f,.89f),new Color(1,.81f,.62f),dust),fair*.85f);
            RenderSettings.fogColor = haze;
            Color ambientDay = Color.Lerp(ambient,new Color32(143,120,95,255),dust);
            Color sky = Color.Lerp(new Color32(39,50,73,255),ambientDay,skylight);
            sky=Color.Lerp(sky,new Color(.72f,.80f,.93f),fair*.85f);
            VesselLighting.Ambient(inverse*Vector3.up,
                Color.Lerp(sky,new Color32(141,87,74,255),twilight*.63f),
                Color.Lerp(new Color32(23,29,44,255),Color.Lerp(equator,new Color(.59f,.62f,.69f),fair),skylight),
                Color.Lerp(new Color32(11,13,20,255),Color.Lerp(ground,new Color(.37f,.31f,.24f),fair),skylight),space);
            RenderSettings.reflectionIntensity = reflection*Mathf.Lerp(.16f,1,skylight);
            Color clearSun = Color.Lerp(Color.Lerp(sun,new Color32(255,211,154,255),dust),
                new Color32(255,248,225,255),space);
            clearSun=Color.Lerp(clearSun,new Color(1,.878f,.72f),fair*.9f);
            daylight.color = Color.Lerp(clearSun,new Color32(255,134,68,255),warmth);
            float sunlight = star.Irradiance*star.Visibility*(1-.68f*beamCoverage);
            float strength = Mathf.Lerp(.73f,1.66f,Mathf.Lerp(clearBeam,1,space));
            daylight.intensity = Mathf.Min(10,strength*sunlight*(1+1.19f*fair)) + air.Flash*3;
            // Express the incoming light in ship space, including bank and pitch.
            var upAxis = Mathf.Abs(elevation)>.998f ? Vector3.forward : Vector3.up;
            daylight.transform.rotation = inverse*Quaternion.LookRotation(-star.Direction,upAxis);
            // Salt spray is confined to the boundary layer. The remaining
            // aerosol thins gradually, independent of terrain streaming ranges.
            float spray = .0035f + .004f * dust + .006f * air.Storm + .008f * air.Rain;
            float aerosol = .000023f * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(3500, 12000, altitude)));
            RenderSettings.fog = altitude < 12000;
            RenderSettings.fogDensity = air.Density *
                (aerosol + spray / (1 + altitude / 26 + altitude * altitude / 2600));
            var scatter = haze.linear;
            Shader.SetGlobalVector("_MarineFog", new Vector4(scatter.r, scatter.g, scatter.b, RenderSettings.fogDensity));
        }

        void OnDestroy() => islands?.Dispose();

        void OnDisable()
        {
            StormSound?.Stop();
            lighting?.Dispose();
            lighting=null;
            onFoot=false;
            Shader.SetGlobalFloat("_Flight",0);
            FlightScenery.Reset();
            GroundObserver = Vector2.zero;
            Shader.SetGlobalVector("_GroundObserver",Vector4.zero);
            Shader.SetGlobalVector("_Gust",Vector4.zero);
            Shader.SetGlobalVector("_WindDrift",Vector4.zero);
            Shader.SetGlobalVector("_WeatherA",Vector4.zero);
            Shader.SetGlobalVector("_WeatherB",Vector4.zero);
            Shader.SetGlobalVector("_BankA",Vector4.zero);
            Shader.SetGlobalVector("_BankB",Vector4.zero);
            Shader.SetGlobalVector("_GyreA",Vector4.zero);
            Shader.SetGlobalVector("_GyreB",Vector4.zero);
            Shader.SetGlobalVector("_AirMass",Vector4.zero);
            Shader.SetGlobalVector("_MarineFog",Vector4.zero);
            Shader.SetGlobalVector("_CloudLayer",Vector4.zero);
            Shader.SetGlobalVector("_WaterPlane",Vector4.zero);
            Shader.SetGlobalVector("_WaveScale",Vector4.zero);
            Shader.SetGlobalVector("_WaveOffset",Vector4.zero);
            Shader.SetGlobalFloat("_RainAmount",0);
            Shader.SetGlobalFloat("_Mist",0);
            Shader.SetGlobalFloat("_SheetFlash",0);
        }
    }
}
