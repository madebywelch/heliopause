using System;
using UnityEngine;

namespace Heliopause
{
    // A map of the bank around the observer, fixed to the ground: how dense it is
    // and where its floor lies. Sightlines read it along their way, so a bank stands
    // where it is damp however the ship moves. Match PanFog in AerialPerspective.hlsl.
    sealed class WeatherFog : IDisposable
    {
        const int Side=32, Step=96, Refresh=24;
        // A survey takes about half a millisecond, so few are made in one frame.
        const double Budget=.6;
        const float Deep=5;
        static readonly int Fog=Shader.PropertyToID("_PanFog"), Grid=Shader.PropertyToID("_PanGrid"),
            Slab=Shader.PropertyToID("_PanSlab"), Map=Shader.PropertyToID("_PanMap");
        static readonly Vector2Int[] Nearest=Order();

        struct Site
        {
            internal WorldClimate.OchreAir Air;
            internal int X,Z;
            internal float Target,Shown;
        }
        readonly Site[] sites=new Site[Side*Side];
        readonly System.Diagnostics.Stopwatch watch=new();
        Texture2D map;
        uint seed;
        // Extinction per metre between the eye and the ground a short way off, with
        // the bank shallower than the way through it. The mean of the billows below.
        internal float Haze { get; private set; }
        int next;

        static Vector2Int[] Order()
        {
            var order=new Vector2Int[Side*Side];
            for(int i=0;i<order.Length;i++) order[i]=new(i%Side-Side/2+1,i/Side-Side/2+1);
            Array.Sort(order,(a,b)=>a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            return order;
        }

        static float Density(in Site site,double seconds) => site.Air.At(BinarySystem.Time,seconds).FogDensity;

        // Radiation fog (Met Office, "How fog forms"). Cold air pools in
        // the low valleys overnight. Reconstruct that night even on joining
        // a crew mid-morning. The weather clock starts at a selected front,
        // so only differences in time come from the astronomical clock.
        internal static float Valley(double latitude,double longitude,double epoch,double seconds)
        {
            if(epoch<3600) return 0; // Keep the first landing clear even at the terminator.
            var day=WorldClimate.DayAt(0,latitude,longitude,0,epoch);
            double age=day.Length-day.Sunrise;
            if(age>day.Length*.5) age-=day.Length;
            float hour=(float)(age/day.Length);
            if(hour<=-.045f || hour>=.13f || day.High-day.Low<.5f) return 0;
            double dawn=seconds-age;
            // About one dawn in three has enough moisture, before wind and cloud.
            int cycle=(int)Math.Floor(dawn/SolarSystem.Period);
            if(OceanWorld.SiteSeed(0,cycle,-37)%3!=0) return 0;
            float cool=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.07f,.34f,
                (day.Now-day.Low)/(day.High-day.Low)));
            float formed=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.045f,0,hour));
            float lift=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.035f,.13f,hour));
            var point=OceanWorld.PointOn(0,latitude,longitude);
            float cloud=0,wind=0;
            // Sample the last hours of night, not the gust at the observer.
            for(int i=0;i<4;i++)
            {
                var air=Squall.Sample(point,(float)(dawn-i*3600),out float cover);
                cloud+=cover*.25f;
                wind+=air.Wind.magnitude*.25f;
            }
            float clear=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.4f,cloud));
            float calm=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(6,10,wind));
            return formed*lift*cool*clear*calm*Mathf.InverseLerp(3600,7200,(float)epoch);
        }

        // East and north are map metres of the scenery's origin, height its datum.
        internal void Upload(Expedition game,double east,double north,float height,float altitude,bool roofed,float dt)
        {
            Haze=0;
            if(OceanWorld.World==0 && !roofed && altitude<5000)
            {
                float strength=Valley(game.Latitude,game.SurfaceAngle,BinarySystem.Time,game.weather.Airflow.SeaTime);
                strength*=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(3000,5000,altitude));
                float top=35+85*strength;
                float density=.009f*strength;
                Haze=density*Mathf.Clamp01((top-altitude)/35);
                Shader.SetGlobalVector(Fog,new Vector4(0,0,density,top-height));
                return;
            }
            if(OceanWorld.World!=OceanWorld.Ochre || altitude>=300 || roofed || SolarSystem.Observe(game).Direction.y>.05f)
            {
                Shader.SetGlobalVector(Fog,Vector4.zero);
                return;
            }
            uint current=OceanWorld.Seed(OceanWorld.World);
            if(current!=seed) { Array.Clear(sites,0,sites.Length); seed=current; }
            int x=(int)Math.Floor(east/Step), z=(int)Math.Floor(north/Step);
            double seconds=game.weather.Airflow.Seconds;
            watch.Restart();
            foreach(var offset in Nearest)
            {
                int sx=x+offset.x, sz=z+offset.y;
                ref var site=ref sites[(sx&Side-1)+Side*(sz&Side-1)];
                if(site.Air!=null && site.X==sx && site.Z==sz) continue;
                site=new Site { Air=new(sx*(double)Step,sz*(double)Step),X=sx,Z=sz };
                site.Target=Density(site,seconds);
                if(watch.Elapsed.TotalMilliseconds>Budget) break;
            }
            for(int i=0;i<Refresh;i++)
            {
                ref var site=ref sites[next=(next+1)%sites.Length];
                if(site.Air!=null) site.Target=Density(site,seconds);
            }
            if(!map) map=new Texture2D(Side,Side,TextureFormat.RGHalf,false,true)
                { name="Pan fog",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear,hideFlags=HideFlags.HideAndDontSave };
            var texels=map.GetRawTextureData<Unity.Mathematics.half2>();
            float ease=1-Mathf.Exp(-dt), low=float.MaxValue, high=float.MinValue;
            for(int i=0;i<sites.Length;i++)
            {
                ref var site=ref sites[i];
                // A cell that fell behind says nothing until it is surveyed anew.
                bool about=site.Air!=null && Math.Abs(site.X-x)<=Side/2 && Math.Abs(site.Z-z)<=Side/2;
                site.Shown=about ? Mathf.Lerp(site.Shown,site.Target,ease) : 0;
                if(site.Shown<.001f) { texels[i]=default; continue; }
                float floor=site.Air.Floor-height;
                low=Mathf.Min(low,floor);
                high=Mathf.Max(high,floor+Deep);
                // Floors weighted by density keep dry neighbours out of the blend.
                texels[i]=new(new Unity.Mathematics.float2(site.Shown,site.Shown*floor));
            }
            ref var here=ref sites[(x&Side-1)+Side*(z&Side-1)];
            if(here.Air!=null && here.X==x && here.Z==z)
                Haze=.064f*here.Shown*Mathf.Clamp01((300-altitude)/120)*Mathf.Min(1,.5f*Deep/Mathf.Max(.1f,altitude-here.Air.Floor));
            if(high<low) { Shader.SetGlobalVector(Fog,Vector4.zero); return; }
            map.Apply(false);
            const double turn=Side*(double)Step;
            static float Wrap(double v) => (float)(v-Math.Floor(v));
            double scale=Math.Max(.05,Math.Cos(east/OceanWorld.Radius));
            Shader.SetGlobalTexture(Map,map);
            Shader.SetGlobalVector(Grid,new Vector4(Wrap((east/Step+.5)/Side),Wrap((north/Step+.5)/Side),(float)(1/turn),(float)(1/(turn*scale))));
            // The planet curves away by less than a metre within the map.
            Shader.SetGlobalVector(Slab,new Vector4(low-1,high,height));
            Shader.SetGlobalVector(Fog,new Vector4(Mathf.Clamp01((300-altitude)/120),
                game.Outside && game.Tools?.Current==Inventory.Tool.Lamp && game.Pack.LampOn ? 1 : 0));
        }

        public void Dispose()
        {
            if(map) UnityEngine.Object.Destroy(map);
            map=null;
        }
    }
}
