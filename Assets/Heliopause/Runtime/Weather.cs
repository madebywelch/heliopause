using UnityEngine;

namespace Heliopause
{
    public sealed class Weather : MonoBehaviour
    {
        public Transform landscape;
        public Light daylight, readingLight;
        public Renderer readingBulb;
        public GameObject[] landingGear;
        public AudioSource rain, outside, fans, latch;
        public Light[] cabin;
        public ParticleSystem shower;
        public RainContact Contact {get;private set;}
        public Squall Airflow { get; } = new();
        public EngineWash exhaust;
        public OpenOcean sea;
        float time, shelter, nextFlash = 8;
        float[] intensities;
        Vector3 surface;
        IslandStream islands;
        Color fog, sun, ambient;

        void Awake()
        {
            surface = landscape.position;
            fog=RenderSettings.fogColor;
            sun=daylight.color;
            ambient=RenderSettings.ambientSkyColor;
            intensities = System.Array.ConvertAll(cabin, l => l.intensity);
            shelter = 1;
            var shelf = landscape.Find("Basalt shelf");
            islands = new IslandStream(shelf.Find("Tide pools").GetComponent<Renderer>().sharedMaterial);
            // The travelling water surface also covers the baked shore at runtime.
            shelf.Find("Undertow").GetComponent<Renderer>().enabled = false;
            shower.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = shower.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var speed = shower.velocityOverLifetime;
            speed.space = ParticleSystemSimulationSpace.World;
            shower.GetComponent<ParticleSystemRenderer>().minParticleSize = .00155f;
            Contact=shower.gameObject.AddComponent<RainContact>();
            Contact.Initialize(GetComponent<HullDamage>().skin.transform);
        }

        void Rain(Vector3 relativeWind, Quaternion inverse)
        {
            bool wet = Airflow.Rain > .005f;
            if (shower.gameObject.activeSelf != wet) shower.gameObject.SetActive(wet);
            if (!wet) return;
            // Aim the emitter upwind. Its footprint stays centred even in a hard bank.
            Vector3 velocity = inverse * Vector3.ClampMagnitude(relativeWind + Vector3.down * 15, 52);
            Vector3 direction = velocity.sqrMagnitude > .01f ? velocity.normalized : Vector3.down;
            shower.transform.SetPositionAndRotation(-direction * 10, Quaternion.FromToRotation(Vector3.down, direction));
            var speed = shower.velocityOverLifetime;
            speed.x = velocity.x;
            speed.y = velocity.y;
            speed.z = velocity.z;
            var emission = shower.emission;
            emission.rateOverTime = Mathf.Min(39300, 1650 * velocity.magnitude) * Airflow.Rain;
            Contact.SetFlow(inverse*Vector3.down,velocity);
        }

        public void Simulate(Expedition game, float dt)
        {
            if (dt <= 0) return;
            time += dt;
            double latitude = game.Latitude, angle = game.SurfaceAngle;
            double east = latitude * OceanWorld.Radius, north = angle * OceanWorld.Radius;
            float height = game.InOrbit ? game.Altitude : game.Local.Position.y;
            float altitude = Mathf.Max(0, height);
            float flight = Mathf.Clamp01(altitude / 2050);
            var origin = OceanWorld.Point(latitude, angle);
            Airflow.Tick(dt, flight, origin);
            float storm = Airflow.Storm;
            float space = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2400, 48500, altitude));
            float atmosphere = Mathf.Exp(-altitude / 12200) * (1-Mathf.InverseLerp(44000, 75000, altitude));
            var inverse = Quaternion.Inverse(game.Rotation);
            var relativeWind = Airflow.Wind - game.Local.Velocity;
            var wind = inverse * Vector3.ClampMagnitude(relativeWind, 36);
            Shader.SetGlobalVector("_Gust", new Vector4(wind.x, wind.y, wind.z, wind.magnitude));
            Shader.SetGlobalVector("_WindDrift", Airflow.Drift);
            Shader.SetGlobalFloat("_RainAmount", Airflow.Rain);
            Rain(relativeWind, inverse);

            if (time > nextFlash + .7f) nextFlash += 13.5f + 5 * Mathf.Sin(time);
            float age = time - nextFlash;
            float flash = age < 0 ? 0 : Mathf.Exp(-age*8) + .55f*Mathf.Exp(-Mathf.Abs(age-.22f)*22);
            flash *= storm * (1 - Mathf.InverseLerp(1200, 3400, altitude));
            float bottom = Airflow.CloudBase, top = bottom + 580 + storm * 900;
            float mist = Mathf.SmoothStep(0,1,Mathf.InverseLerp(bottom-210,bottom+190,altitude)) *
                         Mathf.SmoothStep(0,1,Mathf.InverseLerp(top+120,top-270,altitude));
            Shader.SetGlobalFloat("_SheetFlash", flash);
            Shader.SetGlobalFloat("_Flight", space);
            Shader.SetGlobalFloat("_Mist", mist * (.08f + .18f * storm));
            Shader.SetGlobalVector("_CloudLayer", new Vector4(bottom, top, storm, mist));
            exhaust.Maneuver(game.Translation, game.Torque.x, game.Torque.y, game.RollTorque);
            exhaust.Simulate(game.Output, atmosphere, wind);

            var rotation = game.Rotation;
            bool nearby = altitude < 640;
            if (sea.gameObject.activeSelf != nearby) sea.gameObject.SetActive(nearby);
            if (nearby)
            {
                sea.Simulate(east, north, height, rotation, game.WaterSite, Airflow, dt);
                inverse = sea.transform.rotation;
                rotation = Quaternion.Inverse(inverse);
            }
            float apparentHeight = height + (nearby ? sea.Heave : 0);
            FlightScenery.Apply(latitude, angle, apparentHeight, rotation);
            FlightScenery.Target(game.Route.Target,altitude>2400?game.Route.TargetRadius:0);
            FlightScenery.Departure(game.Route.Departure,game.Route.Active?game.Route.HomeRadius:0);
            var up = inverse * Vector3.up;
            float seaDistance = apparentHeight + OpenOcean.Draft - OceanWorld.Waterline(east, north);
            Shader.SetGlobalVector("_WaterPlane", new Vector4(up.x, up.y, up.z, seaDistance));
            islands.Update(east, north, apparentHeight, inverse);

            bool home = OceanWorld.World==0 && nearby && origin.sqrMagnitude < 640*640;
            if (landscape.gameObject.activeSelf != home) landscape.gameObject.SetActive(home);
            if (home)
            {
                float shock = game.Local.Impact;
                float rebound = shock * .052f * Mathf.Sin((1-shock)*9);
                var local = new Vector3(origin.x, apparentHeight - rebound, origin.z);
                landscape.SetPositionAndRotation(inverse * (surface - local), inverse);
            }
            foreach (var gear in landingGear)
                gear.SetActive(!game.Hovering && !game.WaterSite && !game.InOrbit && game.GearDown && game.Local.Clearance < 1.4f);
            bool ochre=OceanWorld.World==1;
            RenderSettings.fogColor=ochre?new Color32(125,105,82,255):fog;
            RenderSettings.ambientSkyColor=ochre?new Color32(143,120,95,255):ambient;
            daylight.color=ochre?new Color32(255,211,154,255):sun;
            RenderSettings.fog = nearby;
            RenderSettings.fogDensity = Mathf.Lerp(.007f,.017f,storm)/(1+altitude/24);
            daylight.intensity = 1.1f + flash * 3 + .45f * space;
            daylight.transform.rotation = inverse * Quaternion.Euler(33, -113 + (float)angle * Mathf.Rad2Deg, 0);
            for (int i=0; i<cabin.Length; ++i) cabin[i].intensity = intensities[i] * (1-.5f*space);

            bool sheltered = !game.Outside && !game.DoorOpen && game.damage.CanSeal;
            shelter = Mathf.MoveTowards(shelter, sheltered ? 1 : 0, dt * 1.45f);
            rain.volume = Mathf.Min(.82f, .32f+wind.magnitude*.035f) * shelter * Airflow.Rain;
            outside.volume = Mathf.Min(.96f, .48f+wind.magnitude*.033f) * (1-shelter) * atmosphere;
            fans.volume = (game.systems.IsOn("Ventilation")?1:0) * shelter * (.12f+.48f*space+.25f*Mathf.Sin(flight*Mathf.PI));
        }

        void OnDestroy() => islands?.Dispose();

        void OnDisable()
        {
            Shader.SetGlobalFloat("_Flight",0);
            FlightScenery.Reset();
            Shader.SetGlobalVector("_Gust",Vector4.zero);
            Shader.SetGlobalVector("_WindDrift",Vector4.zero);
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
