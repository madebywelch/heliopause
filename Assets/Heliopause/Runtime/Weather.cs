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
            float flight = game.Progress;
            bool sheltered = !game.Outside && !game.DoorOpen && game.damage.CanSeal;
            double angle = game.Path.Angle;
            if (dt <= 0) return;
            time += dt;
            Airflow.Tick(dt,flight);
            var wind = Airflow.Wind;
            Shader.SetGlobalVector("_Gust",new Vector4(wind.x,wind.y,wind.z,wind.magnitude));
            Shader.SetGlobalVector("_WindDrift",Airflow.Drift);
            var velocity = shower.velocityOverLifetime;
            velocity.x = wind.x*.79f;
            velocity.z = wind.z*.79f;
            var emission = shower.emission;
            emission.rateOverTime = 18000+wind.magnitude*1640;
            if (time > nextFlash + .7f) nextFlash += 13.5f + 5f * Mathf.Sin(time);
            float age = time - nextFlash;
            float flash = age < 0 ? 0 : Mathf.Exp(-age*8) + .55f*Mathf.Exp(-Mathf.Abs(age-.22f)*22);
            float space = Mathf.SmoothStep(0,1, Mathf.InverseLerp(.48f,.76f,flight));
            flash *= 1 - space;
            Shader.SetGlobalFloat("_SheetFlash",flash);
            Shader.SetGlobalFloat("_Flight",space);
            Shader.SetGlobalFloat("_Bearing",(float)angle / (2*Mathf.PI));
            float cloud = Mathf.SmoothStep(0,1, Mathf.InverseLerp(.25f,.52f,flight))
                       * Mathf.SmoothStep(0,1, Mathf.InverseLerp(.93f,.75f,flight));
            Shader.SetGlobalFloat("_Mist",cloud);
            bool offshore = game.WaterSite && flight<.55f;
            sea.gameObject.SetActive(offshore);
            if (offshore) sea.Simulate(game.Altitude,Airflow.Drift,wind,dt);
            Shader.SetGlobalVector("_OceanTilt",offshore ? new Vector4(sea.Tilt.x,sea.Tilt.y,1,0):Vector4.zero);
            exhaust.Simulate(game.Output,1-space,wind);
            exhaust.Maneuver(game.Translation,game.Torque.x,game.Torque.y);
            Shader.SetGlobalVector("_Attitude",new Vector4(game.Attitude.x,game.Attitude.y,0,0)*Mathf.Deg2Rad);
            shower.gameObject.SetActive(flight<.54f);
            landscape.gameObject.SetActive(!game.WaterSite && flight < .55f);
            landscape.position = surface - game.Local.Position - Airflow.Offset + Vector3.up * (Airflow.Compression - flight*flight*480f);
            landscape.rotation = Quaternion.Euler(0,0,-Airflow.Bank*Mathf.SmoothStep(0,1,flight/.15f));
            foreach (var gear in landingGear) gear.SetActive(!game.WaterSite && flight < .18f && game.Local.Position.y<1.4f);
            foreach (var item in looseObjects) item.SetActive(flight == 0 && !game.Hovering);
            RenderSettings.fog = flight < .60f;
            RenderSettings.fogDensity = .018f + .045f*cloud;
            daylight.intensity = 1.1f + flash*3 + .45f*space;
            daylight.transform.rotation = Quaternion.Euler(33, -113+(float)angle*57.3f,0);
            for (int i=0; i<cabin.Length; ++i) cabin[i].intensity = intensities[i] * (1-.5f*space);
            shelter = Mathf.MoveTowards(shelter,sheltered?1:0,dt*1.45f);
            rain.volume = (.32f+wind.magnitude*.035f)*shelter*(1-space);
            outside.volume = (.48f+wind.magnitude*.033f)*(1-shelter);
            fans.volume = (game.systems.IsOn("Ventilation")?1:0) * shelter * (.12f+.48f*space+.25f*Mathf.Sin(flight*Mathf.PI));
        }

        void OnDisable()
        {
            Shader.SetGlobalFloat("_Flight",0);
            Shader.SetGlobalVector("_Attitude",Vector4.zero);
            Shader.SetGlobalVector("_OceanTilt",Vector4.zero);
            Shader.SetGlobalVector("_Gust",Vector4.zero);
            Shader.SetGlobalVector("_WindDrift",Vector4.zero);
            Shader.SetGlobalFloat("_Mist",0);
            Shader.SetGlobalFloat("_Bearing",0);
            Shader.SetGlobalFloat("_SheetFlash",0);
        }
    }
}
