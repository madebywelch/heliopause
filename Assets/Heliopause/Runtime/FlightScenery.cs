using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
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

        static readonly int DomainA = Shader.PropertyToID("_TerrainDomainA");
        static readonly int DomainB = Shader.PropertyToID("_TerrainDomainB");
        static readonly int GeologyA = Shader.PropertyToID("_GeologyA");
        static readonly int GeologyB = Shader.PropertyToID("_GeologyB");
        static readonly int Sea = Shader.PropertyToID("_SeaMinerals");
        static readonly int Rock = Shader.PropertyToID("_RockMinerals");
        static readonly int FarSea = Shader.PropertyToID("_FarSeaMinerals");
        static readonly int FarRock = Shader.PropertyToID("_FarRockMinerals");
        static readonly int ShelfMap = Shader.PropertyToID("_ShelfRelief");
        static readonly int ShelfWidth = Shader.PropertyToID("_ShelfWidth");
        static Texture2D shelf;
        static uint shelfSeed;
        static readonly int WorldId = Shader.PropertyToID("_WorldVariant");
        static readonly int Destination = Shader.PropertyToID("_PlanetTarget");
        static readonly int Primary = Shader.PropertyToID("_PlanetDeparture");

        static readonly int SunObserver = Shader.PropertyToID("_SunObserver");
        static readonly int SunA = Shader.PropertyToID("_SunA");
        static readonly int SunB = Shader.PropertyToID("_SunB");
        static readonly int TransitA = Shader.PropertyToID("_TransitA");
        static readonly int TransitB = Shader.PropertyToID("_TransitB");
        static readonly int LocalSun = Shader.PropertyToID("_LocalSun");
        static readonly int GroundLight = Shader.PropertyToID("_GroundLight");

        // The two centres and the eye differ enough for the solar disc to
        // shift relative to a planet's limb during flight. Keep all three.
        public static void Illuminate(SolarLight observer, float coverage, Color ground)
        {
            static Vector4 Vector(Vector3 axis, float w) => new(axis.x,axis.y,axis.z,w);
            double epoch = BinarySystem.Time;
            var a = SolarSystem.AtWorld(0,epoch);
            var b = SolarSystem.AtWorld(1,epoch);
            var delta = BinarySystem.Separation(0,epoch) / OceanWorld.Radius;
            var companion = new Vector3((float)delta.x,(float)delta.y,(float)delta.z);
            Shader.SetGlobalVector(SunA,Vector(a.PlanetDirection,a.Irradiance));
            Shader.SetGlobalVector(SunB,Vector(b.PlanetDirection,b.Irradiance));
            Shader.SetGlobalVector(TransitA,Vector(companion,Mathf.Sin(a.AngularRadius)));
            Shader.SetGlobalVector(TransitB,Vector(-companion,Mathf.Sin(b.AngularRadius)));
            Shader.SetGlobalVector(SunObserver,Vector(observer.PlanetDirection,Mathf.Sin(observer.AngularRadius)));
            Shader.SetGlobalVector(LocalSun,new Vector4(observer.Direction.y,observer.Irradiance,observer.Visibility,coverage));
            Shader.SetGlobalVector(GroundLight,ground);
        }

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

        // Preserve the survey island after its physical mesh leaves range.
        // Keep sufficient resolution for the shore break at the mesh handover.
        static void BindShelf()
        {
            uint seed = OceanWorld.Seed(0);
            if (shelf && shelfSeed == seed) return;
            const int size = 192;
            const float width = 2 * OceanWorld.ShelfRadius;
            if (!shelf)
                shelf = new Texture2D(size, size, GraphicsFormat.R32_SFloat, TextureCreationFlags.MipChain)
                {
                    name = "Survey coast heights", hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
                };
            var heights = shelf.GetPixelData<float>(0);
            for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float x = ((i + .5f) / size - .5f) * width;
                float z = ((j + .5f) / size - .5f) * width;
                heights[j * size + i] = ShoreBuilder.SurfaceHeight(x, z) - OceanWorld.Waterline(x, z) + OpenOcean.Draft;
            }
            shelf.Apply(true);
            Shader.SetGlobalTexture(ShelfMap, shelf);
            Shader.SetGlobalFloat(ShelfWidth, width);
            shelfSeed = seed;
        }

        // Build the tangent frame in double precision. Camera-relative vertices
        // and wave phases stay small even on the opposite side of the planet.
        public static void Apply(double latitude, double longitude, float height, Quaternion attitude)
        {
            CloudVolume.Bind();
            int world = OceanWorld.World;
            if (world == 0) BindShelf();
            Shader.SetGlobalFloat(WorldId, world);
            Shader.SetGlobalVector(DomainA, OceanWorld.Domain(0));
            Shader.SetGlobalVector(DomainB, OceanWorld.Domain(1));
            Shader.SetGlobalVector(GeologyA, OceanWorld.Geology(0));
            Shader.SetGlobalVector(GeologyB, OceanWorld.Geology(1));
            Shader.SetGlobalVector(Sea, OceanWorld.SeaMinerals(world));
            Shader.SetGlobalVector(Rock, OceanWorld.RockMinerals(world));
            Shader.SetGlobalVector(FarSea, OceanWorld.SeaMinerals(1 - world));
            Shader.SetGlobalVector(FarRock, OceanWorld.RockMinerals(1 - world));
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
            if (shelf)
            {
                Shader.SetGlobalTexture(ShelfMap, null);
                Shader.SetGlobalFloat(ShelfWidth, 0);
                if (Application.isPlaying) UnityEngine.Object.Destroy(shelf);
                else UnityEngine.Object.DestroyImmediate(shelf);
                shelf = null;
            }
            Shader.SetGlobalVector(SunObserver, Vector4.zero);
            Shader.SetGlobalVector(SunA, Vector4.zero);
            Shader.SetGlobalVector(SunB, Vector4.zero);
            Shader.SetGlobalVector(TransitA, Vector4.zero);
            Shader.SetGlobalVector(TransitB, Vector4.zero);
            Shader.SetGlobalVector(LocalSun, Vector4.zero);
            Shader.SetGlobalVector(GroundLight, Vector4.one);
            Shader.SetGlobalVector(Position, Vector4.zero);
            Shader.SetGlobalVector(Rotation, new Vector4(0, 0, 0, 1));
            Shader.SetGlobalVector(Sphere, Vector4.zero);
            Shader.SetGlobalVector(Destination, Vector4.zero);
            Shader.SetGlobalVector(Primary, Vector4.zero);
            Shader.SetGlobalFloat(WorldId, 0);
            Shader.SetGlobalVector(Sea, Vector4.one);
            Shader.SetGlobalVector(Rock, Vector4.one);
        }
    }
}
