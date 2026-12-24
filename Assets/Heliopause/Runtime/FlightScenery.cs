using UnityEngine;

namespace Heliopause
{
    public static class FlightScenery
    {
        static readonly int Position = Shader.PropertyToID("_FlightPosition");
        static readonly int Rotation = Shader.PropertyToID("_FlightRotation");

        // Local tangent frame in metres. The camera stays inside the ship.
        public static void Apply(Vector3 position, Quaternion attitude, bool offshore)
        {
            Shader.SetGlobalVector(Position, new Vector4(position.x, position.y, position.z, offshore ? 1 : 0));
            Shader.SetGlobalVector(Rotation, new Vector4(attitude.x, attitude.y, attitude.z, attitude.w));
        }

        public static void Reset() => Apply(Vector3.zero, Quaternion.identity, false);
    }
}
