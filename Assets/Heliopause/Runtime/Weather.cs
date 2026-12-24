using UnityEngine;

namespace Heliopause
{
    public sealed class Weather : MonoBehaviour
    {
        public Transform landscape;
        public Light daylight, readingLight;
        public Renderer readingBulb;
        public GameObject[] landingGear, looseObjects;
        public AudioSource rain, outside, fans, latch;
        public Light[] cabin;
        public ParticleSystem shower;
        public Squall Airflow { get; } = new();
        public EngineWash exhaust;
        public OpenOcean sea;
        float time, shelter, nextFlash = 8;
        float[] intensities;
        Vector3 surface;

        void Awake()
        {
            surface = landscape.position;
            intensities = System.Array.ConvertAll(cabin, l => l.intensity);
            shelter = 1;
            shower.Play();
        }

        public void Simulate(Expedition game, float dt)
        {
            float altitude=game.Altitude;
            float flight=Mathf.Clamp01(altitude/2050);
            var inverse=Quaternion.Inverse(game.Rotation);
            bool sheltered = !game.Outside && !game.DoorOpen && game.damage.CanSeal;
            double angle = game.Path.Angle;
            if (dt <= 0) return;
            time += dt;
            Airflow.Tick(dt,flight);
            var relativeWind=Airflow.Wind-game.Local.Velocity;
            var wind=inverse*Vector3.ClampMagnitude(relativeWind,36);
            var fall=inverse*Vector3.down*15;
            Shader.SetGlobalVector("_Gust",new Vector4(wind.x,wind.y,wind.z,wind.magnitude));
            Shader.SetGlobalVector("_WindDrift",Airflow.Drift);
            var velocity = shower.velocityOverLifetime;
            velocity.x = wind.x*.79f+fall.x;
            velocity.y = fall.y+wind.y;
            velocity.z = wind.z*.79f+fall.z;
            var emission = shower.emission;
            emission.rateOverTime = 18000+wind.magnitude*1640;
            if (time > nextFlash + .7f) nextFlash += 13.5f + 5f * Mathf.Sin(time);
            float age = time - nextFlash;
            float flash = age < 0 ? 0 : Mathf.Exp(-age*8) + .55f*Mathf.Exp(-Mathf.Abs(age-.22f)*22);
            float space = Mathf.SmoothStep(0,1, Mathf.InverseLerp(2400,45000,altitude));
            flash *= 1-Mathf.InverseLerp(700,1400,altitude);
            Shader.SetGlobalFloat("_SheetFlash",flash);
            Shader.SetGlobalFloat("_Flight",space);
            Shader.SetGlobalFloat("_Bearing",(float)angle / (2*Mathf.PI));
            float cloud = Mathf.SmoothStep(0,1, Mathf.InverseLerp(600,950,altitude))
                       * Mathf.SmoothStep(0,1, Mathf.InverseLerp(2200,1400,altitude));
            Shader.SetGlobalFloat("_Mist",cloud);
            bool offshore = game.WaterSite && altitude<500;
            sea.gameObject.SetActive(offshore);
            if(offshore)
            {
                sea.Simulate(altitude,Airflow.Drift,wind,dt);
                sea.transform.SetPositionAndRotation(inverse*sea.transform.position,inverse*sea.transform.rotation);
            }
            Shader.SetGlobalVector("_OceanTilt",offshore ? new Vector4(sea.Tilt.x,sea.Tilt.y,1,0):Vector4.zero);
            exhaust.Simulate(game.Output,1-space,wind);
            exhaust.Maneuver(game.Translation,game.Torque.x,game.Torque.y);
            FlightScenery.Apply(game.InOrbit ? Vector3.up*altitude : game.Local.Position,game.Rotation,game.WaterSite);
            shower.gameObject.SetActive(altitude<1400);
            landscape.gameObject.SetActive(!game.WaterSite && altitude<500);
            float shock=game.Local.Impact;
            float rebound=shock*.052f*Mathf.Sin((1-shock)*9);
            landscape.SetPositionAndRotation(inverse*(surface-game.Local.Position+Vector3.up*rebound),inverse);
            foreach (var gear in landingGear) gear.SetActive(!game.WaterSite && !game.InOrbit && game.GearDown && altitude<1.4f);
            foreach (var item in looseObjects) item.SetActive(!game.InOrbit && !game.Hovering);
            RenderSettings.fog = altitude<500;
            RenderSettings.fogDensity = .018f;
            daylight.intensity = 1.1f + flash*3 + .45f*space;
            daylight.transform.rotation = Quaternion.Euler(33, -113+(float)angle*57.3f,0);
            for (int i=0; i<cabin.Length; ++i) cabin[i].intensity = intensities[i] * (1-.5f*space);
            shelter = Mathf.MoveTowards(shelter,sheltered?1:0,dt*1.45f);
            rain.volume = Mathf.Min(.82f,.32f+wind.magnitude*.035f)*shelter*(1-Mathf.InverseLerp(700,1400,altitude));
            outside.volume = Mathf.Min(.96f,.48f+wind.magnitude*.033f)*(1-shelter)*(1-space);
            fans.volume = (game.systems.IsOn("Ventilation")?1:0) * shelter * (.12f+.48f*space+.25f*Mathf.Sin(flight*Mathf.PI));
        }

        void OnDisable()
        {
            Shader.SetGlobalFloat("_Flight",0);
            FlightScenery.Reset();
            Shader.SetGlobalVector("_OceanTilt",Vector4.zero);
            Shader.SetGlobalVector("_Gust",Vector4.zero);
            Shader.SetGlobalVector("_WindDrift",Vector4.zero);
            Shader.SetGlobalFloat("_Mist",0);
            Shader.SetGlobalFloat("_Bearing",0);
            Shader.SetGlobalFloat("_SheetFlash",0);
        }
    }
}
