using UnityEngine;

namespace Heliopause
{
    // How a sound in the open air reaches the listener's ears.
    public static class Hearing
    {
        // The shell and the visor pass the outside world slightly dulled. The
        // suit's own fabric, the rain on it and its boots are never filtered.
        const float Shell=7800, Open=19000;

        // Pressure waves in thin air carry less power for the same motion.
        public static float Level(float density) => Mathf.Sqrt(Mathf.Clamp01(density));

        // Distance takes the top off a sound first, and sooner in thin air.
        public static float Cutoff(float metres,float density,float helmet)
        {
            float air=Open*Level(density)/(1+Mathf.Max(0,metres)/65);
            float shell=Mathf.Lerp(4*Open,Shell,helmet);
            return Mathf.Max(200,air*shell/Mathf.Sqrt(air*air+shell*shell));
        }

        // Through a hatch or a ramp the opening passes the highs last.
        public static float Aperture(float cutoff,float exposure) => Mathf.Lerp(900,cutoff,exposure*exposure);

        // Snow and settled frost. Every level surface on Rime carries a crust.
        internal static float Snow(in Habitat ground) => Mathf.Max(ground.Zone.Frost,
            OceanWorld.World==3 ? .72f*Mathf.InverseLerp(.62f,.93f,ground.Up)*(1-.55f*ground.Grass) : 0);
    }
}
