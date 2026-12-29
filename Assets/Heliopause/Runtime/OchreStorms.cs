using System;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Heliopause
{
    // Planetary centres use arc metres. Wind uses the same local east/up/north
    // basis as flight. The GPU receives the unit normals for spherical sampling.
    [AutoStaticsCleanup]
    public static partial class OchreStorms
    {
        public const int World = 1;
        public const int HurricaneCount = 6, TornadoCount = HurricaneCount * 3;
        static double R => OceanWorld.RadiusOf(World);
        const double Tau = 2 * Math.PI;

        public readonly struct Vortex
        {
            public readonly double East, North;
            public readonly float Radius, Strength, Spin, Phase, Speed, EyeRadius;
            internal readonly Vector3 centre, east, north;

            internal Vortex(double x, double z, float radius, float strength, float spin,
                float phase, float speed, float eye = 0)
            {
                East = x;
                North = Math.IEEERemainder(z, R * Tau);
                Radius = radius;
                Strength = strength;
                Spin = spin;
                Phase = phase;
                Speed = speed * strength;
                EyeRadius = eye * radius;
                centre = OceanWorld.PointOn(World, East / R, North / R) / (float)R + Vector3.up;
                north = new Vector3(0, (float)-Math.Sin(North / R), (float)Math.Cos(North / R));
                east = Vector3.Cross(centre, north);
            }
        }

        public readonly struct Reading
        {
            // Wind is the storm contribution, excluding background circulation.
            // PressureDrop is normalized to the atmospheric model's maximum.
            public readonly float Hurricane, Tornado, Eye, PressureDrop, Acid;
            readonly Vector3 circulation, funnel;
            internal readonly float band, reach;
            public Vector3 Wind => Vector3.ClampMagnitude(circulation + funnel, 148);

            internal Reading(float hurricane, float tornado, float eye, float pressure, float acid,
                Vector3 circulation, Vector3 funnel, float band, float reach)
            {
                Hurricane = hurricane;
                Tornado = tornado;
                Eye = eye;
                PressureDrop = pressure;
                Acid = acid;
                this.circulation = circulation;
                this.funnel = funnel;
                this.band = band;
                this.reach = reach;
            }

            internal float Severity(float storm) => Mathf.Max(PressureDrop, storm * (1 - .42f * reach));

            internal Reading AtHeight(float height, float bottom, float top, float rain, float storm)
            {
                float high = 1 - Fade(.74f * top, top + 500, height);
                float low = 1 - Fade(.65f * bottom, bottom + 200, height);
                return new Reading(Hurricane * high, Tornado * low, Eye * high, PressureDrop * high,
                    rain * (.26f + .31f * storm + .43f * band), circulation * high, funnel * low, band, reach * high);
            }
        }

        [NoAutoStaticsCleanup] static readonly Vortex[] systems = new Vortex[HurricaneCount];
        [NoAutoStaticsCleanup] static readonly Vortex[] vortices = new Vortex[TornadoCount];
        [NoAutoStaticsCleanup] static readonly Vector4[] centres = new Vector4[HurricaneCount];
        [NoAutoStaticsCleanup] static readonly Vector4[] winds = new Vector4[HurricaneCount];
        static bool prepared, preparedNatural;
        static float instant = float.NaN;
        static uint seed;

        static float Hash(int i, int channel) =>
            OceanWorld.SiteSeed(World, i, 100 + channel) * (1f / 4294967296f);

        static float Fade(float a, float b, float value)
        {
            float t = Mathf.Clamp01((value - a) / (b - a));
            return t * t * (3 - 2 * t);
        }

        // Forecast, remote discs and local effects all query the same instant.
        // Reuse the centres for the thousands of samples in a chart refresh.
        internal static void Invalidate() => prepared=false;

        static void Prepare(float seconds, bool natural = false)
        {
            uint current = OceanWorld.Seed(World);
            if (prepared && instant == seconds && seed == current && preparedNatural == natural) return;
            prepared = true;
            preparedNatural = natural;
            instant = seconds;
            seed = current;
            double time = seconds;
            var test=natural ? null : WeatherDebug.On(World,seconds);
            for (int i = 0; i < HurricaneCount; i++)
            {
                double track = time * (.000093 + .00004 * Hash(i, 0)) + Tau * Hash(i, 1);
                double latitude = (i == 0 ? 0 : (Hash(i, 2) - .5) * 1.48) + .038 * Math.Sin(track);
                double longitude = Tau * i / HurricaneCount - .0000057 * time
                    + .057 * Math.Cos(track * .79 + Hash(i, 3));
                float radius = 157000 + 79000 * Hash(i, 4);
                float eye = .081f + .036f * Hash(i, 5);
                test?.Place(i,seconds,ref latitude,ref longitude,radius,eye);
                float spin = i == 0 || Hash(i, 2) > .5f ? 1 : -1;
                float phase = (float)((time * (.00048 + .00036 * Hash(i, 6)) + Tau * Hash(i, 7)) % Tau);
                float strength = .90f + .095f * (float)Math.Sin(track * 1.72 + Hash(i, 8));
                var storm = new Vortex(latitude * R, longitude * R, radius, strength,
                    spin, phase, 56 + 10 * Hash(i, 9), eye);
                systems[i] = storm;
                centres[i] = new Vector4(storm.centre.x, storm.centre.y, storm.centre.z, radius);
                winds[i] = new Vector4(spin, phase, strength, eye);
                for (int j = 3 * i; j < 3 * i + 3; j++)
                    vortices[j] = j==0 && test?.Selected==WeatherPreset.Tornado ? test.Funnel(seconds) : Satellite(storm, j, time);
            }
        }

        // A rotating convective cell spawns a funnel, draws down, then loses
        // contact with the ground. The parent band continues through the gap.
        static Vortex Satellite(Vortex storm, int index, double seconds)
        {
            double distance = storm.EyeRadius * (1.04 + .29 * Hash(index, 11));
            double angle = Tau * Hash(index, 12) + storm.Spin * (19 + 18 * Hash(index, 13)) * seconds / distance;
            double east = storm.East + distance * Math.Cos(angle);
            double north = storm.North + distance * Math.Sin(angle) / Math.Cos(storm.East / R);
            float radius = 55 + 63 * Hash(index, 14);
            float peak = 74 + 34 * Hash(index, 15);
            double duration = 510 + 280 * Hash(index, 16);
            double cycle = seconds / duration + Hash(index, 26);
            float age = (float)(cycle - Math.Floor(cycle));
            const float formed = .16f, waning = .69f, gone = .96f;
            float strength = Fade(0, formed, age) * (1 - Fade(waning, gone, age));
            // Integrate the two smoothsteps so debris turns at the same
            // angular speed as the wind throughout formation and decay.
            static float Integral(float age, float width)
            {
                float u = Mathf.Clamp01(age / width);
                return Mathf.Max(0, age - width) + width * u * u * u * (1 - .5f * u);
            }
            double turning = duration * (Integral(age, formed) - Integral(age - waning, gone - waning));
            float phase = (float)((storm.Spin * peak * turning / radius + Tau * Hash(index, 18)) % Tau);
            return new Vortex(east, north, radius, strength, storm.Spin, phase, peak);
        }

        public static Vortex Hurricane(int index, float seconds)
        {
            Prepare(seconds);
            return systems[index];
        }

        public static Vortex Tornado(int index, float seconds)
        {
            Prepare(seconds);
            return vortices[index];
        }

        public static void Upload(float seconds)
        {
            Prepare(seconds);
            Shader.SetGlobalVectorArray("_Cyclone", centres);
            Shader.SetGlobalVectorArray("_CycloneWind", winds);
        }

        public static Reading At(double east, double north, float seconds) =>
            OceanWorld.World == World ? Squall.SurfaceHazard(OceanWorld.Point(east / R, north / R), seconds) : default;

        internal static Reading Field(Vector3 up, Vector3 north, float seconds, bool natural = false)
        {
            Prepare(seconds, natural);
            for (int i = 0; i < HurricaneCount; i++)
            {
                ref readonly var storm = ref systems[i];
                Vector3 delta = up - storm.centre;
                float range = storm.Radius / (float)R;
                if (delta.sqrMagnitude >= range * range) continue;
                float r = delta.magnitude / range;
                float angle = Mathf.Atan2(Vector3.Dot(delta, storm.north), Vector3.Dot(delta, storm.east));
                float t = r * storm.Radius / storm.EyeRadius;
                // Match the orbital and low-level cloud masks in CloudBanks.
                float eye = 1 - Fade(.52f, .98f, t);
                float wall = Fade(.58f, 1, t) * (1 - Fade(1.20f, 2.25f, t));
                float reach = 1 - Fade(.57f, 1, r);
                float u = storm.Spin * angle - storm.Phase + 4.25f * Mathf.Log(1 + 6 * r);
                float arm = Fade(-.32f, .88f, Mathf.Sin(3*u + .56f*Mathf.Sin(angle + storm.Phase))
                    + .25f*Mathf.Sin(5*u - storm.Phase));
                float band = Mathf.Clamp01(storm.Strength * (reach * (1-eye) * (.24f + .74f*arm) + .82f*wall));
                Vector3 east = Vector3.Cross(up, north);
                Vector3 outward = new Vector3(Vector3.Dot(delta, east), 0, Vector3.Dot(delta, north)).normalized;
                float radial = reach * Fade(.49f, 1, t) / Mathf.Sqrt(Mathf.Max(1, t));
                Vector3 tangent = new(-outward.z, 0, outward.x);
                var wind = (tangent * storm.Spin - .21f * outward) * (storm.Speed * radial);
                float low = reach * storm.Strength / (1 + .24f*t*t);
                Vector3 funnel = default;
                float strongest = 0;
                for (int j = 3 * i; j < 3 * i + 3; j++)
                {
                    ref readonly var v = ref vortices[j];
                    if (v.Strength <= 0) continue;
                    var p = up - v.centre;
                    float limit = 5 * v.Radius / (float)R;
                    if (p.sqrMagnitude >= limit * limit) continue;
                    // Resolve in the same arc-metre grid as the contact mesh
                    // and funnel renderer. Normalize after conversion to metres
                    // so the velocity doesn't jump inside the central column.
                    float scale = Mathf.Sqrt(1 - v.centre.x * v.centre.x);
                    var d = new Vector3(Vector3.Dot(p,east),0,Vector3.Dot(p,north) / scale) * (float)R;
                    float x = d.magnitude / v.Radius;
                    if (x >= 5) continue;
                    float tail = 1 - Fade(1, 5, x);
                    float swirl = x < 1 ? x : 1 / x;
                    var away = d.normalized;
                    var spin = new Vector3(-away.z, 0, away.x) * v.Spin;
                    float lift = 1 - Fade(.08f, 1.64f, x);
                    funnel += ((spin - .23f * away) * (swirl * tail) + Vector3.up * (.44f * lift)) * v.Speed;
                    strongest = Mathf.Max(strongest, tail * v.Strength);
                }
                return new Reading(storm.Strength * radial, strongest, eye, Mathf.Clamp01(low + .31f * strongest),
                    0, wind, funnel, band, reach);
            }
            return default;
        }
    }
}
