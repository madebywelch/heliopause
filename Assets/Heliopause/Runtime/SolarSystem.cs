using System;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // Direction is in the observer's tangent frame. PlanetDirection is in
    // the common inertial basis used by the planet and sky shaders.
    public readonly struct SolarLight
    {
        public readonly Vector3 Direction, PlanetDirection;
        public readonly double Distance;
        public readonly float Irradiance, Visibility, AngularRadius;
        public float Flux => SolarSystem.ReferenceFlux*Irradiance*Visibility;
        public bool Fatal => Distance<=SolarSystem.Radius && Irradiance>0;

        internal SolarLight(double3 direction,double distance,float visibility,double latitude,double longitude)
        {
            Distance=distance;
            PlanetDirection=new((float)direction.x,(float)direction.y,(float)direction.z);
            double c=Math.Cos(longitude),s=Math.Sin(longitude);
            double projection=direction.y*c+direction.z*s;
            Direction=new((float)(direction.x*Math.Cos(latitude)-projection*Math.Sin(latitude)),
                (float)(direction.x*Math.Sin(latitude)+projection*Math.Cos(latitude)),
                (float)(direction.z*c-direction.y*s));
            Visibility=visibility;
            double range=Math.Max(distance,SolarSystem.Radius);
            double scale=SolarSystem.Distance/range;
            Irradiance=(float)(scale*scale);
            AngularRadius=(float)Math.Asin(SolarSystem.Radius/range);
        }
    }

    // At the scale of the stellar orbit the two pairs act as point masses.
    // Their centres and the star form a rotating equilateral triangle. The
    // coordinates are relative to the Vesper/Ochre centre throughout.
    [AutoStaticsCleanup]
    public static partial class SolarSystem
    {
        public const double Distance=200_000_000, Radius=1_934_000;
        public const double Mu=1.4e14;
        public const float ReferenceFlux=1361;
        const double Elevation=33*Math.PI/180, Azimuth=65*Math.PI/180;
        static readonly double3 Start=new(Math.Cos(Elevation)*Math.Sin(Azimuth),
            Math.Sin(Elevation),Math.Cos(Elevation)*Math.Cos(Azimuth));
        static readonly double3 Tangent=math.normalize(math.cross(new double3(1,0,0),Start));
        static readonly double Rate=Math.Sqrt((Mu+BinarySystem.Mu(0)+BinarySystem.Mu(1)+
            BinarySystem.Mu(2)+BinarySystem.Mu(3))/(Distance*Distance*Distance));
        static readonly double3 Spin=math.cross(Start,Tangent)*Rate;
        public static double Period => 2*Math.PI/Rate;

        static double3 OrbitPoint(double epoch,double phase)
        {
            double angle=Rate*(epoch%Period)+phase;
            return Distance*(Start*Math.Cos(angle)+Tangent*Math.Sin(angle));
        }

        public static double3 Centre(double epoch) => OrbitPoint(epoch,0);
        internal static double3 Secondary(double epoch) => OrbitPoint(epoch,Math.PI/3);
        internal static double3 SecondaryVelocity(double epoch) => math.cross(Spin,Secondary(epoch));

        internal static double3 Tide(double3 position,double epoch,double3 centre)
        {
            var star=Centre(epoch)-centre;
            var offset=star-position;
            // The binary origin is accelerating too. Inside the photosphere
            // bound the force so a final damage tick cannot create NaNs.
            double r=Math.Max(Radius,math.length(offset));
            return offset*(Mu/(r*r*r))-star*(Mu/(Distance*Distance*Distance));
        }

        public static SolarLight Observe(Expedition game)
        {
            double epoch=BinarySystem.Time;
            if(!game.InOrbit) return Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,epoch);
            var observer=game.Route.Active?game.Route.BarycentricPosition:game.Path.BarycentricPosition;
            return At(observer,epoch,game.Latitude,game.SurfaceAngle);
        }

        public static SolarLight Surface(int world,double latitude,double longitude,double altitude,double epoch)
        {
            double c=Math.Cos(latitude);
            var up=new double3(Math.Sin(latitude),c*Math.Cos(longitude),c*Math.Sin(longitude));
            var origin=BinarySystem.Centre(world,epoch)+(OceanWorld.Radius+altitude)*up;
            return At(origin,epoch,latitude,longitude);
        }

        public static SolarLight AtWorld(int world,double epoch) => At(BinarySystem.Centre(world,epoch),epoch);

        public static SolarLight At(double3 position,double epoch,double latitude=0,double longitude=0)
        {
            var offset=Centre(epoch)-position;
            double distance=math.length(offset);
            var ray=distance>0?offset/distance:Start;
            double disc=Math.Asin(Radius/Math.Max(Radius,distance));
            double visible=1;
            for(int world=0;world<OceanWorld.WorldCount && visible>0;world++)
            {
                var body=BinarySystem.Centre(world,epoch)-position;
                double range=math.length(body);
                if(range==0 || range>=distance) continue;
                double limb=Math.Asin(Math.Min(1,OceanWorld.Radius/range));
                double separation=Math.Acos(math.clamp(math.dot(body,ray)/range,-1,1));
                visible*=Uncovered(disc,limb,separation);
            }
            return new SolarLight(ray,distance,(float)visible,latitude,longitude);
        }

        // Angular circle overlap gives a continuous penumbra across both
        // the local horizon and an eclipse by the companion world.
        static double Uncovered(double sun,double body,double d)
        {
            if(d>=sun+body) return 1;
            if(body>=sun+d) return 0;
            if(sun>=body+d) return 1-body*body/(sun*sun);
            double x=(d*d+sun*sun-body*body)/(2*d);
            double h=Math.Sqrt(Math.Max(0,sun*sun-x*x));
            double area=sun*sun*Math.Atan2(h,x)+body*body*Math.Atan2(h,d-x)-d*h;
            return math.clamp(1-area/(Math.PI*sun*sun),0,1);
        }
    }
}
