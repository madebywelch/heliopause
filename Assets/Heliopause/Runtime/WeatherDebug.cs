using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Heliopause
{
    public enum WeatherPreset { Live, Clear, Rain, Gusts, Squall, Downburst, Hurricane, Tornado }

    // A test front occupies one patch of the current planet. The surface,
    // forecast and remote globe all sample it on the normal weather clock.
    [AutoStaticsCleanup]
    public sealed partial class WeatherDebug
    {
        public WeatherPreset Selected { get; private set; }
        // Main thread owns the panel. Snow workers hold the same immutable
        // front from Blend through Apply even if the planet changes meanwhile.
        static volatile Front active;
        Front placed;
        // Main-thread caches invalidate only after publication.
        internal static int Version { get; private set; }
        Vector3 site;
        Vector4 profile;

        internal static Front On(int planet,float seconds)
        {
            var front=active;
            return front!=null && front.Data.World==planet && seconds>=front.Data.Start-1 ? front : null;
        }

        internal static int CountFor(int planet) => planet==OchreStorms.World ? 8 : OceanWorld.HasAir(planet) ? 6 : 1;
        internal int Count => CountFor(OceanWorld.World);
        public bool Supports(WeatherPreset value) => (uint)value<Count;
        static bool FollowsHost(Expedition game) => game.Crew is { Active:true, IsHost:false };
        internal bool Available(Expedition game) => !game.AtTitle && !game.Lost && (!game.InOrbit || game.TestFlight) &&
            !game.Route.Active && game.Crew?.Visiting!=true && !FollowsHost(game);

        bool CanSetWeather(Expedition game) => !game.InOrbit && Available(game);

        public bool Set(Expedition game,WeatherPreset value)
        {
            if(FollowsHost(game) || !Supports(value) || value!=WeatherPreset.Live && !CanSetWeather(game)) return false;
            if(value==WeatherPreset.Live) { Clear(); return true; }
            var observer=game.Outside ? game.Rotation*game.eyes.transform.position : Vector3.zero;
            var look=game.Rotation*game.eyes.transform.forward;
            var heading=new Vector2(look.x,look.z).normalized;
            Follow(new CrewWeather {
                World=OceanWorld.World, Preset=value, Start=game.weather.Airflow.Seconds,
                East=game.Latitude*OceanWorld.Radius+observer.x,
                North=game.SurfaceAngle*OceanWorld.Radius+observer.z,
                Direction=heading.sqrMagnitude<.5f ? Vector2.up : heading
            });
            return true;
        }

        internal CrewWeather Capture() => Selected==WeatherPreset.Live ? default : placed.Data;

        internal void Follow(in CrewWeather front)
        {
            if(front.Preset==WeatherPreset.Live) { Clear(); return; }
            if(placed!=null && placed==active && Selected==front.Preset && placed.Data.Same(front)) return;
            double r=OceanWorld.RadiusOf(front.World);
            site=OceanWorld.PointOn(front.World,front.East/r,front.North/r);
            // Pressure, lower/upper bank cover, minimum gust. Keep the
            // underlying wind direction, turbulence and altitude falloff.
            profile=front.Preset switch
            {
                WeatherPreset.Clear => new(.03f,0,.08f,0),
                WeatherPreset.Rain => new(.56f,.90f,1,0),
                WeatherPreset.Gusts => new(.33f,.15f,.54f,.45f),
                WeatherPreset.Squall => new(.77f,.95f,1,.58f),
                WeatherPreset.Downburst => new(.97f,.98f,1,.84f),
                // A shaded parent bank above the funnel, with enough
                // separation from the rain shaft to see it approaching.
                WeatherPreset.Tornado => new(.68f,.70f,.73f,0),
                _ => default
            };
            placed=new Front(front,site,profile);
            Selected=front.Preset;
            active=placed;
            Version++;
            OchreStorms.Invalidate();
        }

        internal void Clear()
        {
            if(placed==null || active!=placed) return;
            Selected=WeatherPreset.Live;
            placed=null;
            active=null;
            Version++;
            OchreStorms.Invalidate();
            Shader.SetGlobalVector("_TestSite",Vector4.zero);
        }

        internal void Refresh(Expedition game,Vector3 origin)
        {
            if(Selected==WeatherPreset.Live) return;
            // A guest may be looking at the host's planet from another one.
            int world=placed.Data.World;
            if(!FollowsHost(game) && (!CanSetWeather(game) || world!=OceanWorld.World || (site-origin).sqrMagnitude>16000*16000))
            {
                Clear();
                return;
            }
            Shader.SetGlobalVector("_TestSite",Selected==WeatherPreset.Hurricane ? default : new Vector4(site.x,site.y,site.z,world+1));
            Shader.SetGlobalVector("_TestFront",profile);
        }

        internal sealed class Front
        {
            internal readonly CrewWeather Data;
            readonly Vector3 site;
            readonly Vector4 profile;

            internal Front(in CrewWeather data,Vector3 site,Vector4 profile)
            {
                Data=data;
                this.site=site;
                this.profile=profile;
            }

            internal WeatherPreset Selected => Data.Preset;
            bool Cyclone => Selected is WeatherPreset.Hurricane or WeatherPreset.Tornado;

            internal float Blend(Vector3 position,ref float storm)
            {
                if(Selected==WeatherPreset.Hurricane) return 0;
                float t=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(5000,16000,(position-site).magnitude));
                storm=Mathf.Lerp(storm,profile.x,t);
                return t;
            }

            // Room for the low heaps. A clear front keeps them out as well.
            internal float Open(Vector3 position)
            {
                float storm=0;
                return 1-Blend(position,ref storm)*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.2f,.5f,profile.z)));
            }

            internal void Apply(float t,ref float cover,ref float gust,ref Vector3 wind)
            {
                if(t<=0) return;
                cover=Mathf.Lerp(cover,Mathf.Clamp(cover,profile.y,profile.z),t);
                gust=Mathf.Lerp(gust,Mathf.Max(gust,profile.w),t);
                if(Selected==WeatherPreset.Gusts)
                    wind=Vector3.Lerp(wind,wind.normalized*(20+17*gust),t);
            }

            // Use the existing vortex and satellite model so the WX chart,
            // rain, exposure, GPU spiral, debris and flight loads agree.
            internal void Place(int i,float time,ref double latitude,ref double longitude,float radius,float eye)
            {
                int world=Data.World;
                double east=Data.East;
                double r=OceanWorld.RadiusOf(world);
                double sign=east<0 ? 1 : -1;
                if(Cyclone && i==0)
                {
                    double offset=Selected==WeatherPreset.Hurricane ? radius*eye*1.08 : radius*.73;
                    latitude=(east+sign*offset)/r;
                    longitude=(Data.North+6*(time-Data.Start))/r;
                }
                else if((OceanWorld.PointOn(world,latitude,longitude)-site).sqrMagnitude<(radius+18000)*(radius+18000))
                {
                    // Keep a naturally passing eye from suppressing test rain.
                    latitude=(east+sign*(radius+19000))/r;
                }
            }

            internal OchreStorms.Vortex Funnel(float time)
            {
                // Starts ahead of the camera, sweeps past the ship and circles
                // back. Repeating the same crossing makes contact tests comparable.
                float age=time-Data.Start;
                float phase=age*.038f;
                var direction=Data.Direction;
                var travel=direction*(520*Mathf.Cos(phase)-330*Mathf.Sin(phase));
                var across=new Vector2(-direction.y,direction.x)*(90+190*(1-Mathf.Cos(phase)));
                var p=travel+across;
                return new OchreStorms.Vortex(Data.East+p.x,Data.North+p.y,90,1,1,age,90);
            }
        }

    }
}
