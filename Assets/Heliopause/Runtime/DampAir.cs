using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Where the air near the ground of Vesper is damp: under crowns, and over still
    // shallow water and marsh. A small map fixed to the ground, read along each
    // sightline by LightShafts.shader. How much hangs there follows the hour: most
    // when the ground is coldest, at sunrise. By day it leaves the water, and only
    // damp ground under closed crowns keeps some. A flight begins in the afternoon.
    sealed class DampAir : IDisposable
    {
        const int Side=32, Step=16;
        const double Budget=.3; // milliseconds a frame
        static readonly int Air=Shader.PropertyToID("_DampAir"), Grid=Shader.PropertyToID("_DampGrid"),
            Lie=Shader.PropertyToID("_DampLie"), Map=Shader.PropertyToID("_DampMap");
        static readonly Vector2Int[] Nearest=Order();

        struct Site
        {
            internal bool Known,Marsh,River;
            internal int X,Z;
            internal float Wood,Pool,Still,Floor,Shown,Spray;
        }
        readonly Site[] sites=new Site[Side*Side];
        readonly System.Diagnostics.Stopwatch watch=new();
        Texture2D map;
        ulong ground;
        float cool=-1, wait;

        // Extinction per metre at the floor, under crowns and over still water.
        internal float Wood { get; private set; }
        internal float Mist { get; private set; }

        static Vector2Int[] Order()
        {
            var order=new Vector2Int[Side*Side];
            for(int i=0;i<order.Length;i++) order[i]=new(i%Side-Side/2+1,i/Side-Side/2+1);
            Array.Sort(order,(a,b)=>a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            return order;
        }

#if UNITY_EDITOR
        double3 reach;

        // The stream is narrower than a texel. Sample the water sheet against
        // its bed every four metres so a bend cannot slip between cell centres.
        static bool FreshAir(double east,double north,ref Site site)
        {
            var o=Freshwater.Origin;
            if(o.y==0 || Math.Abs(east-o.x)>17+Step/2 || Math.Abs(north-o.z)>34+Step/2) return false;
            int wet=0;
            float sum=0;
            for(int j=2-Step/2;j<Step/2;j+=4)
            for(int i=2-Step/2;i<Step/2;i+=4)
            {
                if(!Freshwater.Water(east+i,north+j,out float surface)) continue;
                float x=(float)(east+i-o.x), z=(float)(north+j-o.z);
                if(Freshwater.Bed(x,z)>=Freshwater.Level(z)) continue;
                wet++;
                sum+=surface-OpenOcean.Draft;
            }
            // The jet lands five metres downstream. Keep its source at pool
            // height even when this cell also straddles the top of the sill.
            float dx=(float)(east-o.x), dz=(float)(north-o.z)-Freshwater.Lip(0)+Freshwater.ThrowDistance;
            site.Spray=Mathf.Clamp01(1-(dx*dx+dz*dz)/(Step*Step));
            if(wet==0 && site.Spray==0) return false;
            site.Floor=site.Spray>0 ? (float)o.y : sum/wet;
            site.Still=Mathf.Clamp01(wet/8f);
            return true;
        }
#endif

        // Look for a wet landing where the sheet runs out into gentler water.
        // The atlas carries standing heights past the bank, so positive levels
        // alone cannot tell us whether the sheet or its landing is wet.
        static bool RiverSpray(double east,double north,ref Site site)
        {
            const int d=OceanWorld.Spacing;
            if(!OceanWorld.RiverArea(OceanWorld.World,east-Step,north-Step,2*Step)) return false;
            for(int j=d-Step;j<Step;j+=d)
            for(int i=d-Step;i<Step;i+=d)
            {
                float weight=1-(i*i+j*j)/(float)(Step*Step);
                if(weight<=site.Spray) continue;
                double x=east+i,z=north+j;
                float pool=OceanWorld.Waterline(x,z);
                if(pool<=0) continue;
                float grade=Mathf.Max(
                    Mathf.Max(Impact(x,z,pool,d,0),Impact(x,z,pool,-d,0)),
                    Mathf.Max(Impact(x,z,pool,0,d),Impact(x,z,pool,0,-d)));
                float spray=weight*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.57f,grade));
                if(spray<=site.Spray || !Wet(x,z,pool)) continue;
                site.Spray=spray;
                site.Floor=pool-OpenOcean.Draft;
            }
            return site.Spray>0;
        }

        static bool Wet(double x,double z,float level) =>
            level-OpenOcean.Draft>OceanWorld.IntactHeight(x,z);

        // Centred difference across the last steep contact vertex. Require
        // another wet step beyond the foot so a bank or lip cannot stop a run.
        static float Impact(double x,double z,float pool,int dx,int dz)
        {
            const int d=OceanWorld.Spacing;
            float face=OceanWorld.Waterline(x+dx,z+dz);
            if(face<=pool) return 0;
            float high=OceanWorld.Waterline(x+2*dx,z+2*dz);
            float grade=(high-pool)/(2*d);
            if(high<face || grade<=.12f) return 0;
            float tail=OceanWorld.Waterline(x-dx,z-dz);
            if(tail<=0 || tail>pool || pool-tail>.12f*d) return 0;
            return Wet(x+2*dx,z+2*dz,high) && Wet(x+dx,z+dz,face) && Wet(x-dx,z-dz,tail) ? grade : 0;
        }

        static Site Survey(int x,int z)
        {
            double east=x*(double)Step, north=z*(double)Step;
            var site=new Site { Known=true,X=x,Z=z };
#if UNITY_EDITOR
            if(FreshAir(east,north,ref site)) return site;
#endif
            if(RiverSpray(east,north,ref site)) return site;
            const float level=-OpenOcean.Draft;
            if(!OceanWorld.TryLand(east,north,out float deck,out var up))
            {
                // TryLand rejected submerged ground. Inland the cold air
                // starts at the local water surface, even on a high reach.
                float river=OceanWorld.Waterline(east,north);
                if(river>0)
                {
                    site.Floor=river-OpenOcean.Draft;
                    site.River=true;
                    site.Still=1;
                    return site;
                }
                float bed=OceanWorld.IntactHeight(east,north);
                site.Floor=Mathf.Max(level,bed);
                // Deep water is open water, where the wind keeps the air mixed.
                site.Still=bed<level ? .7f*(1-Mathf.InverseLerp(3,10,level-bed)) : 0;
                return site;
            }
            float height=deck+LandingGear.Feet[0].y;
            var h=Habitat.Sample(east,north,height,up);
            site.Floor=Mathf.Max(level,height);
            site.Wood=h.StandingCanopy*Mathf.InverseLerp(.35f,.6f,h.Moisture);
            site.Pool=ReliefMap.Revision<4 || site.Wood==0 ? 1 : Pooling(h,Hollow(east,north,height));
            site.Still=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.3f,.8f,h.Wetland));
            site.Marsh=site.Still>0;
            return site;
        }

        // How far the ground lies below its surroundings, in metres. The valley floor of the
        // bake is no measure here: most woods stand a hundred metres above it.
        static float Hollow(double east,double north,float height)
        {
            const int reach=64;
            return .25f*(OceanWorld.IntactHeight(east-reach,north)+OceanWorld.IntactHeight(east+reach,north)+
                OceanWorld.IntactHeight(east,north-reach)+OceanWorld.IntactHeight(east,north+reach))-height;
        }

        // By day a wood keeps its damp air in sheltered wet hollows, and the same stand
        // stays airy on its high gaps. One is even air.
        static float Pooling(in Habitat h,float hollow)
        {
            float low=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-1.5f,1.5f,hollow));
            float wet=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.6f,.8f,h.Moisture));
            return Mathf.Lerp(1,Mathf.Lerp(.25f,2.4f,low*wet),h.Region.Woodland);
        }

        // Share of the daily fall in temperature that is still in the ground. The
        // warmest hour comes after noon, so morning is damp and late day is not.
        static float Chill(Expedition game,float height)
        {
            var day=WorldClimate.DayAt(OceanWorld.World,game.Latitude,game.SurfaceAngle,height,BinarySystem.Time);
            return day.High-day.Low<.5f ? 0 : Mathf.SmoothStep(0,1,Mathf.InverseLerp(.30f,.85f,(day.High-day.Now)/(day.High-day.Low)));
        }

        // East and north are map metres of the scenery's origin, height its datum.
        internal void Upload(Expedition game,Squall air,float sunlight,double east,double north,float height,float altitude,bool roofed,float dt)
        {
            Wood=Mist=0;
            // Woods grow far above the sea. Fade with height over their own ground.
            if(OceanWorld.World==0 && ReliefMap.Revision>=4) altitude-=Mathf.Max(0,OceanWorld.IntactHeight(east,north));
            if(OceanWorld.World!=0 || altitude>=300 || !game.Settings.haze)
            {
                Shader.SetGlobalVector(Air,Vector4.zero);
                return;
            }
            if((wait-=dt)<=0 || cool<0) { wait=2; cool=Chill(game,Mathf.Max(0,height)); }
            ulong key=OceanWorld.GroundKey(0);
#if UNITY_EDITOR
            if(!reach.Equals(Freshwater.Origin))
            {
                reach=Freshwater.Origin;
                Array.Clear(sites,0,sites.Length);
            }
#endif
            if(key!=ground) { Array.Clear(sites,0,sites.Length); ground=key; }
            int x=(int)Math.Floor(east/Step), z=(int)Math.Floor(north/Step);
            watch.Restart();
            foreach(var offset in Nearest)
            {
                int sx=x+offset.x, sz=z+offset.y;
                ref var site=ref sites[(sx&Side-1)+Side*(sz&Side-1)];
                if(site.Known && site.X==sx && site.Z==sz) continue;
                site=Survey(sx,sz);
                if(watch.Elapsed.TotalMilliseconds>Budget) break;
            }
            if(!map) map=new Texture2D(Side,Side,TextureFormat.RGBAHalf,false,true)
                { name="Damp air",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear,hideFlags=HideFlags.HideAndDontSave };
            var texels=map.GetRawTextureData<half4>();
            // Without sun there is nothing to see it by, so it comes with the light.
            float seen=Mathf.InverseLerp(.05f,.30f,sunlight)*Mathf.Clamp01((300-altitude)/120);
            float calm=1-Mathf.InverseLerp(11,20,air.SurfaceWind.magnitude);
            float damp=Mathf.Max(cool,Mathf.Clamp01(2*air.Rain));
            Wood=seen*Mathf.Lerp(.0035f,.0065f,damp);
            Mist=seen*calm*.035f*cool;
            // Spray persists in wind and warm air. Mix both sources per metre
            // here so they share the shader's mist channel and wisps.
            float spray=seen*.035f;
            float ease=1-Mathf.Exp(-dt);
            float frozen=.8f*(1-SnowReading.Rise(-3,1,game.weather.Snow.Air.Celsius));
            var eye=game.Rotation*game.eyes.transform.position;
            double scale=Math.Max(.05,Math.Cos(east/OceanWorld.Radius));
            for(int i=0;i<sites.Length;i++)
            {
                ref var site=ref sites[i];
                bool about=site.Known && Math.Abs(site.X-x)<=Side/2 && Math.Abs(site.Z-z)<=Side/2;
                site.Shown=about ? Mathf.Lerp(site.Shown,1,ease) : 0;
                float still=Mathf.Max(site.Still*Mist,site.Spray*spray);
                // Frozen marsh gives off less moisture nearby. Keep the distant
                // bank of mist and leave spray and open water at full strength.
                if(site.Marsh && still>0 && frozen>0 && about)
                {
                    float dx=(float)(site.X*Step-east)-eye.x;
                    float dz=(float)((site.Z*Step-north)*scale)-eye.z;
                    still*=1-frozen*(1-SnowReading.Rise(24,72,Mathf.Sqrt(dx*dx+dz*dz)));
                }
                // A negative water channel marks river wisps. Filtering
                // across a spray or marsh boundary tapers both to zero.
                if(site.River) still=-still;
                texels[i]=new(new float4(site.Wood*site.Shown,still*site.Shown,site.Floor-height,site.Wood*Mathf.Lerp(site.Pool,1,damp)*site.Shown));
            }
            map.Apply(false);
            const double turn=Side*(double)Step;
            static float Wrap(double v) => (float)(v-Math.Floor(v));
            Shader.SetGlobalTexture(Map,map);
            Shader.SetGlobalVector(Grid,new Vector4(Wrap((east/Step+.5)/Side),Wrap((north/Step+.5)/Side),(float)(1/turn),(float)(1/(turn*scale))));
            Shader.SetGlobalVector(Lie,new Vector4(height,(float)(BinarySystem.Time%36000),0,0));
            // The air of a cabin or a room is its own.
            Shader.SetGlobalVector(Air,new Vector4(Wood,1,(game.Outside || game.Exterior) && !roofed ? 0 : 6,0));
        }

        public void Dispose()
        {
            if(map) UnityEngine.Object.Destroy(map);
            map=null;
        }
    }
}
