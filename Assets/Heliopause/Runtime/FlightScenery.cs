using System;
using UnityEngine;

namespace Heliopause
{
    public static class FlightScenery
    {
        static readonly int Position = Shader.PropertyToID("_FlightPosition");
        static readonly int Rotation = Shader.PropertyToID("_FlightRotation");
        static readonly int Sphere = Shader.PropertyToID("_SphereOrigin");
        static readonly int East = Shader.PropertyToID("_SphereEast");
        static readonly int North = Shader.PropertyToID("_SphereNorth");

        static readonly int WorldId = Shader.PropertyToID("_WorldVariant");
        static readonly int Destination = Shader.PropertyToID("_PlanetTarget");
        static readonly int Primary = Shader.PropertyToID("_PlanetDeparture");

        static Vector4 Disc(Vector3 direction, float radius)
        {
            if (radius <= 0 || !float.IsFinite(radius) || !float.IsFinite(direction.sqrMagnitude)
                || direction.sqrMagnitude < 1e-10f) return Vector4.zero;
            direction.Normalize();
            return new Vector4(direction.x, direction.y, direction.z,
                Mathf.Sin(Mathf.Min(89.97f, radius) * Mathf.Deg2Rad));
        }

        public static void Target(Vector3 tangentDirection, float angularRadiusDegrees) =>
            Shader.SetGlobalVector(Destination, Disc(tangentDirection, angularRadiusDegrees));

        public static void Departure(Vector3 tangentDirection, float angularRadiusDegrees) =>
            Shader.SetGlobalVector(Primary, Disc(tangentDirection, angularRadiusDegrees));

        // Build the tangent frame in double precision. Camera-relative vertices
        // and wave phases stay small even on the opposite side of the planet.
        public static void Apply(double latitude, double longitude, float height, Quaternion attitude)
        {
            CloudVolume.Bind();
            Shader.SetGlobalFloat(WorldId, OceanWorld.World);
            var origin = OceanWorld.Point(latitude, longitude);
            double c = Math.Cos(longitude), s = Math.Sin(longitude);
            double a = Math.Cos(latitude), b = Math.Sin(latitude);
            Shader.SetGlobalVector(Sphere, new Vector4(origin.x, origin.y, origin.z, (float)OceanWorld.Radius));
            Shader.SetGlobalVector(East, new Vector4((float)a, (float)(-b*c), (float)(-b*s), 0));
            Shader.SetGlobalVector(North, new Vector4(0, (float)-s, (float)c, 0));
            float coast = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(28, 210, origin.magnitude));
            Shader.SetGlobalVector(Position, new Vector4(origin.x, height, origin.z, coast));
            Shader.SetGlobalVector(Rotation, new Vector4(attitude.x, attitude.y, attitude.z, attitude.w));
        }

        public static void Reset()
        {
            CloudVolume.Release();
            Shader.SetGlobalVector(Position, Vector4.zero);
            Shader.SetGlobalVector(Rotation, new Vector4(0, 0, 0, 1));
            Shader.SetGlobalVector(Sphere, Vector4.zero);
            Shader.SetGlobalVector(Destination, Vector4.zero);
            Shader.SetGlobalVector(Primary, Vector4.zero);
            Shader.SetGlobalFloat(WorldId, 0);
        }
    }
}
