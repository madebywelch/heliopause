using System;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;

namespace Heliopause
{
    [AutoStaticsCleanup]
    public static partial class FlightScenery
    {
        static readonly int Position = Shader.PropertyToID("_FlightPosition");
        static readonly int Rotation = Shader.PropertyToID("_FlightRotation");
        static readonly int Sphere = Shader.PropertyToID("_SphereOrigin");
        static readonly int East = Shader.PropertyToID("_SphereEast");
        static readonly int North = Shader.PropertyToID("_SphereNorth");

        const int Count = OceanWorld.WorldCount;
        static readonly int WorldId = Shader.PropertyToID("_WorldVariant");
        static readonly int Sea = Shader.PropertyToID("_SeaMinerals");
        static readonly int Rock = Shader.PropertyToID("_RockMinerals");
        static readonly int SunObserver = Shader.PropertyToID("_SunObserver");
        static readonly int LocalSun = Shader.PropertyToID("_LocalSun");
        static readonly int RimeLight = Shader.PropertyToID("_RimeLight");
        static readonly int GroundLight = Shader.PropertyToID("_GroundLight");
        static readonly int Primary = Shader.PropertyToID("_PlanetDeparture");
        static readonly int Discs = Shader.PropertyToID("_WorldDiscs");
        static readonly int Order = Shader.PropertyToID("_DiscOrder");
        static readonly GlobalKeyword Airless = GlobalKeyword.Create("_AIRLESS");
        static readonly int Below = Shader.PropertyToID("_AirlessBelow");
        static readonly Vector4[] sun = new Vector4[Count], transit = new Vector4[Count];
        static readonly Vector4[] domain = new Vector4[Count], geology = new Vector4[Count];
        static readonly Vector4[] sea = new Vector4[Count], rock = new Vector4[Count];
        static readonly Vector4[] discs = new Vector4[Count], bedrock = new Vector4[4];
        // RotateBand of TerrainNoise.hlsl
        static readonly double3x3 Turn = new(.36,.48,-.80, -.80,.60,0, .48,.64,.60);
        static readonly int Shape = Shader.PropertyToID("_WorldShape"), Rise = Shader.PropertyToID("_GroundRise");
        static readonly int PlanetLight = Shader.PropertyToID("_PlanetLight"), PlanetTint = Shader.PropertyToID("_PlanetTint");
        static readonly Vector4[] shape = new Vector4[Count], climate = new Vector4[Count], night = new Vector4[Count];
        static readonly float[] order = new float[Count], living = new float[Count];
        internal static Vector4[] Transits => transit;
        internal static int Nearest => (int)order[Count-1];

        // Surveys, the chart and the title draw worlds before a flight does.
        static void Bodies()
        {
            for(int i=0;i<Count;i++)
            {
                shape[i]=new((float)OceanWorld.RadiusOf(i),OceanWorld.HasAir(i)?1:0,OceanWorld.HasSea(i)?1:0,
                    shape[i].w>0?shape[i].w:1);
                climate[i]=WorldClimate.Poles(i);
                night[i]=PlantLine.Shade(i);
                living[i]=OceanWorld.HasLife(i)?1:0;
            }
            Shader.SetGlobalVectorArray("_WorldClimate",climate);
            Shader.SetGlobalFloatArray("_WorldLiving",living);
            Shader.SetGlobalVectorArray("_WorldNight",night);
            Shader.SetGlobalVectorArray(Shape,shape);
            Shader.SetGlobalFloat(Rise,OceanWorld.Rise);
            Shader.SetGlobalInteger("_AirlessSeed",unchecked((int)OceanWorld.Seed(OceanWorld.PlanetCount)));
        }

        // Light a planet throws on its satellite, over that of the star, for a
        // cloudy globe seen at this angle from full. Ten times the physical
        // 1.6%, about what an adapted eye makes of it.
        internal static float Reflected(int world,double epoch,out Vector3 direction)
        {
            var toward=BinarySystem.Separation(world,OceanWorld.Parent(world),epoch);
            double range=math.length(toward),size=OceanWorld.RadiusOf(OceanWorld.Parent(world))/range;
            var axis=toward/range;
            direction=new((float)axis.x,(float)axis.y,(float)axis.z);
            var sun=math.normalize(SolarSystem.Centre(epoch)-BinarySystem.Centre(world,epoch));
            double phase=Math.Acos(math.clamp(-math.dot(axis,sun),-1,1));
            return (float)(2*size*size*(Math.Sin(phase)+(Math.PI-phase)*Math.Cos(phase))/Math.PI);
        }

        // A bright crescent hides the faint red light bent through Lumen's air.
        // Fade it in over the last third of a radius to enter the full shadow.
        internal static float UmbralLight(int blocker,Vector4 body,float radius,Vector3 axis)
        {
            if(blocker!=OceanWorld.Host(PackIce.Rime)) return 0;
            Vector3 offset=body;
            if(Vector3.Dot(offset,axis)<=0) return 0;
            float margin=radius-Vector3.Cross(offset,axis).magnitude-offset.magnitude*body.w;
            return Mathf.SmoothStep(0,1,Mathf.InverseLerp(2f/3,1,margin));
        }

        public static void Illuminate(SolarLight observer, float coverage, Color ground)
        {
            static Vector4 Vector(Vector3 axis,float w) => new(axis.x,axis.y,axis.z,w);
            double epoch=BinarySystem.Time;
            for(int i=0;i<Count;i++)
            {
                var light=SolarSystem.AtWorld(i,epoch);
                sun[i]=Vector(light.PlanetDirection,light.Brightness);
                var delta=BinarySystem.Transit(i,epoch,out int blocker,out _)/OceanWorld.RadiusOf(i);
                shape[i].w=(float)(OceanWorld.RadiusOf(blocker)/OceanWorld.RadiusOf(i));
                transit[i]=new Vector4((float)delta.x,(float)delta.y,(float)delta.z,Mathf.Sin(light.AngularRadius));
                if(i==PackIce.Rime)
                    Shader.SetGlobalFloat(RimeLight,UmbralLight(blocker,transit[i],shape[i].w,light.PlanetDirection));
            }
            Bodies();
            float shine=Reflected(OceanWorld.PlanetCount,epoch,out var planet);
            Shader.SetGlobalVector(PlanetLight,Vector(planet,shine));
            Shader.SetGlobalVector(PlanetTint,new Vector4(.62f,.80f,1,0));
            Shader.SetGlobalVectorArray("_Sun",sun);
            Shader.SetGlobalVectorArray("_Transit",transit);
            Shader.SetGlobalVector(SunObserver,Vector(observer.PlanetDirection,Mathf.Sin(observer.AngularRadius)));
            Shader.SetGlobalVector(LocalSun,new Vector4(observer.Direction.y,observer.Brightness,observer.Visibility,coverage));
            Shader.SetGlobalVector(GroundLight,ground);
        }

        public static void Departure(Vector3 direction,float radiusDegrees)
        {
            direction.Normalize();
            Shader.SetGlobalVector(Primary,new Vector4(direction.x,direction.y,direction.z,
                Mathf.Sin(Mathf.Clamp(radiusDegrees,0,89.97f)*Mathf.Deg2Rad)));
        }

        // Project every physical centre in the same tangent frame as the
        // helm. A selected destination must never change the sky's contents.
        static void Project(Expedition game,double3 east,double3 up,double3 north)
        {
            double t=BinarySystem.Time;
            int world=OceanWorld.World;
            var origin=game.Route.Active ? game.Route.BarycentricPosition :
                game.InOrbit ? game.Path.BarycentricPosition :
                BinarySystem.Centre(world,t)+up*(OceanWorld.Radius+game.Local.Position.y);
            // Sizes differ, so sort by distance.
            Span<double> depth=stackalloc double[Count];
            for(int i=0;i<Count;i++)
            {
                var delta=BinarySystem.Centre(i,t)-origin;
                double d=math.max(1,math.length(delta));
                var axis=delta/d;
                discs[i]=new Vector4((float)math.dot(axis,east),(float)math.dot(axis,up),
                    (float)math.dot(axis,north),(float)math.min(1,OceanWorld.RadiusOf(i)/d));
                int j=i;
                while(j>0 && depth[j-1]<d)
                {
                    order[j]=order[j-1];
                    depth[j]=depth[j-1];
                    --j;
                }
                order[j]=i;
                depth[j]=d;
            }
            // Outside a transfer the detailed surface is the active reference
            // world, even when crossing its gravitational boundary manually.
            const int last=Count-1;
            int nearest=(int)order[last];
            if(!game.Route.Active && nearest!=world)
            {
                int slot=0;
                while((int)order[slot]!=world) slot++;
                for(;slot<last;slot++) order[slot]=order[slot+1];
                order[last]=world;
            }
            Shader.SetGlobalVectorArray(Discs,discs);
            Shader.SetGlobalFloatArray(Order,order);
            bool bare=!OceanWorld.HasAir((int)order[last]);
            Shader.SetKeyword(Airless,bare);
            Shader.SetGlobalFloat(Below,bare ? 1 : 0);
            Shader.SetGlobalVector(Primary,game.Route.Active?discs[nearest]:Vector4.zero);
        }

        // Direction in the observer's tangent frame and the sine of the angular
        // radius, exactly as the sky draws this world.
        internal static Vector4 Disc(int world) => discs[world];

        public static void Apply(Expedition game,double latitude,double longitude,float height,Quaternion attitude)
        {
            CloudVolume.Bind();
            Bodies();
            int world=OceanWorld.World;
            Shader.SetGlobalFloat(WorldId,world);
            Shader.SetGlobalFloat("_SeaIce",WorldClimate.SeaIce(world,latitude,longitude));
            for(int i=0;i<Count;i++)
            {
                domain[i]=OceanWorld.Domain(i);
                geology[i]=OceanWorld.Geology(i);
                sea[i]=OceanWorld.SeaMinerals(i);
                rock[i]=OceanWorld.RockMinerals(i);
            }
            Shader.SetGlobalVectorArray("_TerrainDomain",domain);
            Shader.SetGlobalVectorArray("_Geology",geology);
            Shader.SetGlobalVectorArray("_SeaMineral",sea);
            Shader.SetGlobalVectorArray("_RockMineral",rock);
            Shader.SetGlobalVector(Sea,sea[world]);
            Shader.SetGlobalVector(Rock,rock[world]);
            var origin=OceanWorld.Point(latitude,longitude);
            double c=Math.Cos(longitude),s=Math.Sin(longitude);
            double a=Math.Cos(latitude),b=Math.Sin(latitude);
            Project(game,new double3(a,-b*c,-b*s),new double3(b,a*c,a*s),new double3(0,-s,c));
            Shader.SetGlobalVector(Sphere,new Vector4(origin.x,origin.y,origin.z,(float)OceanWorld.Radius));
            var spot=domain[world].w*OceanWorld.Radius*new double3(b,a*c-1,a*s)+new double3(domain[world].x,domain[world].y,domain[world].z);
            var once=math.mul(Turn,spot);
            var twice=math.mul(Turn,once);
            static Vector4 Phase(double3 p) { p-=math.floor(p); return new((float)p.x,(float)p.y,(float)p.z); }
            bedrock[0]=Phase(once/547);
            bedrock[1]=Phase(twice/152);
            bedrock[2]=Phase(spot.zxy/69);
            bedrock[3]=Phase(twice.zxy/25);
            Shader.SetGlobalVectorArray("_BedrockPhase",bedrock);
            Shader.SetGlobalVector(East,new Vector4((float)a,(float)(-b*c),(float)(-b*s),0));
            Shader.SetGlobalVector(North,new Vector4(0,(float)-s,(float)c,0));
            Shader.SetGlobalVector(Position,new Vector4(origin.x,height,origin.z,1));
            Shader.SetGlobalVector(Rotation,new Vector4(attitude.x,attitude.y,attitude.z,attitude.w));
        }

        public static void Reset()
        {
            CloudVolume.Release();
            Bodies();
            Shader.SetKeyword(Airless,false);
            Shader.SetGlobalFloat(Below,0);
            Shader.SetGlobalVector(SunObserver,Vector4.zero);
            Array.Clear(discs,0,Count);
            Shader.SetGlobalVectorArray(Discs,discs);
            Shader.SetGlobalVector(LocalSun, Vector4.zero);
            Shader.SetGlobalVector(GroundLight, Vector4.one);
            Shader.SetGlobalVector(Position, Vector4.zero);
            Shader.SetGlobalVector(Rotation, new Vector4(0, 0, 0, 1));
            Shader.SetGlobalVector(Sphere, Vector4.zero);
            Shader.SetGlobalVector(Primary, Vector4.zero);
            Shader.SetGlobalFloat(WorldId, 0);
            Shader.SetGlobalVector(Sea, Vector4.one);
            Shader.SetGlobalVector(Rock, Vector4.one);
        }
    }
}
