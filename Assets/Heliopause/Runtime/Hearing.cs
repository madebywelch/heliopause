using UnityEngine;

namespace Heliopause
{
    // How a sound in the open air reaches the listener's ears.
    public static class Hearing
    {
        // Metres per second. Density changes the level, not the travel time.
        internal const float SpeedOfSound=343;

        // The shell and the visor pass the outside world slightly dulled. The
        // suit's own fabric, the rain on it and its boots are never filtered.
        const float Shell=7800, Open=19000;

        // The body can be out of the suit before the outfit exchange finishes.
        internal static bool Suited(Expedition game) => Outfits.Suited(game.Outfit) && !PilotBody.Undressed;
        internal static float Helmet(Expedition game) =>
            game.Outside && !game.Exterior && Suited(game) ? game.Visor.Worn : 0;

        // Pressure waves in thin air carry less power for the same motion.
        public static float Level(float density) => Mathf.Sqrt(Mathf.Clamp01(density));

        // The grip carries a dull knock up the arm even when no air carries the blades.
        internal static float Glove(Expedition game,AudioLowPassFilter filter)
        {
            float air=Level(game.Outside || game.Exterior ? game.weather.LocalAir.Density : game.damage.Pressure/101.3f);
            filter.cutoffFrequency=Mathf.Lerp(1200,Open,air);
            return Mathf.Lerp(.16f,1,air);
        }

        // Distance takes the top off a sound first, and sooner in thin air.
        public static float Cutoff(float metres,float density,float helmet)
        {
            float air=Open*Level(density)/(1+Mathf.Max(0,metres)/65);
            float shell=Mathf.Lerp(4*Open,Shell,helmet);
            return Mathf.Max(200,air*shell/Mathf.Sqrt(air*air+shell*shell));
        }

        // What a home leaves of a sound from the open air, from what its panels
        // and its openings take in decibels. A panel stops the treble first.
        public readonly struct Passage
        {
            public readonly bool Indoors;
            public readonly float Gain, Cutoff;
            // A jet close by or a thunderclap shakes the panels themselves.
            public readonly float Rumble;
            public Passage(bool indoors,float walls,float air)
            {
                Indoors=indoors;
                Gain=Mathf.Pow(10,-.05f*(walls+air));
                Rumble=Mathf.Pow(10,-.05f*(.5f*walls+air));
                Cutoff=160+21840*Mathf.Exp(-(walls+.35f*air)/5.2f);
            }
            public static readonly Passage Open=new(false,0,0);
        }

        internal static bool InsideSwift(Expedition game) =>
            !game.Outside && !game.Exterior && game.ObservedHull==ShipType.Swift;

        // Keep a little of a nearby call. The door supplies the direct path.
        internal static float CallGain(Expedition game,float exposure) =>
            InsideSwift(game) ? Mathf.Lerp(.25f,1,Mathf.Clamp01(exposure*4)) : 1;

        internal static float HullCutoff(Expedition game,float cutoff,float exposure) =>
            InsideSwift(game) ? Mathf.Lerp(360,cutoff,Mathf.Clamp01(exposure*4)) : cutoff;

        // Through a hatch or a ramp the opening passes the highs last.
        public static float Aperture(float cutoff,float exposure) => Mathf.Lerp(900,cutoff,exposure*exposure);

        // Snow and settled frost. Every level surface on Rime carries a crust.
        internal static float Snow(in Habitat ground) => Mathf.Max(ground.Zone.Frost,
            OceanWorld.World==3 ? .72f*Mathf.InverseLerp(.62f,.93f,ground.Up)*(1-.55f*ground.Grass) : 0);
    }
}
