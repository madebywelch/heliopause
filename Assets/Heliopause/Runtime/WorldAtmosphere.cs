using UnityEngine;

namespace Heliopause
{
    // Exterior survey in the same altitude datum as Squall. Ground readings
    // describe the column at sea level, even when observed from orbit.
    public readonly struct WorldAtmosphere
    {
        public readonly float PressureKPa, GroundPressureKPa, DensityKgM3;
        public readonly float Gravity, GroundGravity, OxygenPercent;
        public float OxygenKPa => PressureKPa * OxygenPercent * .01f;
        public float GroundOxygenKPa => GroundPressureKPa * OxygenPercent * .01f;
        public bool Vacuum => PressureKPa <= 0;

        // Calibrate the scaled atmosphere to Vesper's existing hatch pressure.
        // The front lowers pressure by at most 4% at full storm intensity.
        public static float Pressure(int world, float altitude, float storm)
        {
            if (!float.IsFinite(altitude)) return 0;
            float severity = float.IsFinite(storm) ? Mathf.Clamp01(storm) : 0;
            return 94 * Squall.DensityFor(world, altitude) * (1 - .04f * severity);
        }

        public static WorldAtmosphere Sample(int world, float altitude, float storm) =>
            new(world, altitude, storm);

        WorldAtmosphere(int world, float altitude, float storm)
        {
            float height = float.IsFinite(altitude) ? Mathf.Max(0, altitude) : float.PositiveInfinity;
            PressureKPa = Pressure(world, height, storm);
            GroundPressureKPa = Pressure(world, 0, storm);
            DensityKgM3 = 1.225f * Squall.DensityFor(world, height);
            double ground = OceanWorld.RadiusOf(world), radius = ground + height;
            double mu = BinarySystem.Mu(world);
            Gravity = (float)(mu / (radius * radius));
            GroundGravity = (float)(mu / (ground * ground));

            // A well-mixed gas has a stable volume fraction. Only partial
            // pressure follows altitude and the passage of a weather front.
            float mix = OceanWorld.SiteSeed(world, 2, -3) * (1f / 4294967296f);
            OxygenPercent = Mathf.Lerp(.5f, 24, mix);
        }
    }
}
