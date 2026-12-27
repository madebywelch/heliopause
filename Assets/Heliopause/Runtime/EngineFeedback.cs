using System;

namespace Heliopause
{
    // Gains before distance and settings. The shared turbine recording stays
    // on Expedition.engines, these surround it with the rest of the machine.
    public readonly struct DriveMix
    {
        public readonly float Idle, Intake, Combustion, Lift, Structure;

        public DriveMix(float idle, float intake, float combustion, float lift, float structure)
        {
            Idle = idle;
            Intake = intake;
            Combustion = combustion;
            Lift = lift;
            Structure = structure;
        }
    }

    public static class EngineFeedback
    {
        private static float Unit(float x) => Math.Max(0f, Math.Min(1f, x));

        private static float Smooth(float x)
        {
            float t = Unit(x);
            return t * t * (3f - 2f * t);
        }

        public static float Smoke(bool cooling, float heat) =>
            !cooling || float.IsNaN(heat) ? 0f : Smooth(heat);

        public static float TrikeRev(float speed,float throttle)
        {
            if(!float.IsFinite(speed) || !float.IsFinite(throttle)) return 0;
            return .78f*Unit(Math.Abs(speed)/11f)+.22f*Unit(Math.Abs(throttle));
        }

        // The exhaust couples through the atmosphere. A much quieter bass
        // component reaches the crew through the hull, even in a vented room.
        // In the open it falls as one over the distance beyond a few metres. The
        // chase camera flies with the ship and keeps a wider reach.
        public static float Drive(float metres, float density, float pressure, float path,
            bool outside, out float cutoffHz, bool chase = false)
        {
            cutoffHz = 450f;
            if (!float.IsFinite(metres) || metres < 0 || !float.IsFinite(density) ||
                !float.IsFinite(pressure) || !float.IsFinite(path)) return 0f;

            float air = (float)Math.Sqrt(Unit(density));
            float range = metres / (outside ? chase ? 22f : 8f : 10f);
            float falloff = 1f / (float)Math.Sqrt(1f + range * range);
            if (outside)
            {
                cutoffHz += 18050f * air;
                return falloff * air;
            }

            float cabin = (float)Math.Sqrt(Unit(pressure));
            path = Unit(path);
            float exhaust = air * cabin * path;
            float mounts = (0.08f + 0.14f * cabin) * (0.5f + 0.5f * path);
            cutoffHz += 12050f * exhaust * path;
            return falloff * (mounts + 0.78f * exhaust);
        }

        // Rotor whine dominates at idle and is buried by the roar under load.
        // Intake and exhaust need air on both sides of the shell. The frame
        // needs only the listener's boots, so it is all that a vacuum leaves.
        public static DriveMix Layers(float spool, float main, float lift, float density,
            float pressure, float path, bool outside)
        {
            if (!float.IsFinite(spool) || !float.IsFinite(main) || !float.IsFinite(lift) ||
                !float.IsFinite(density) || !float.IsFinite(pressure) || !float.IsFinite(path)) return default;
            spool = Unit(spool);
            float air = (float)Math.Sqrt(Unit(density));
            float thrust = (float)Math.Sqrt(Unit(main)), hover = (float)Math.Sqrt(Unit(lift));
            float whine = spool * (1f - 0.55f * Unit(main));
            float draw = spool * (0.22f + 0.78f * Math.Max(thrust, 0.8f * hover));
            if (outside) return new DriveMix(0.6f * air * whine, air * draw, air * thrust, air * hover, 0f);

            float cabin = (float)Math.Sqrt(Unit(pressure));
            float shell = 0.25f * air * cabin;
            float frame = spool * (0.14f + 0.64f * thrust + 0.56f * hover);
            return new DriveMix(cabin * Unit(path) * whine, shell * draw, shell * thrust, shell * hover,
                Unit(frame));
        }

        // An ear stops noticing a steady hum. A loudspeaker keeps playing it for
        // hours. Give a new sound its full level, then let it sink into the
        // background until something changes. heard follows the slow average.
        // Whoever has only just appeared aboard, some seconds ago, has lived with
        // the hum for a while: it fades in at its settled level.
        public static float Settle(ref float heard, float gain, float dt, float aboard = 1000f)
        {
            if (!float.IsFinite(gain) || !(gain > 0f)) { heard = 0f; return 0f; }
            if (aboard < 2f)
            {
                heard = gain;
                float t = Unit(aboard / 2f);
                return .4f * gain * t * t * (3f - 2f * t);
            }
            if (dt > 0f && float.IsFinite(dt)) heard += (gain - heard) * (1f - (float)Math.Exp(-dt / 7f));
            float news = Unit((gain - heard) / (0.35f * gain));
            return gain * (0.40f + 0.60f * news);
        }

        // Tyre noise grows a little faster than speed and stops with the wheel.
        public static float TyreRoll(float speed) =>
            float.IsFinite(speed) ? (float)Math.Pow(Unit(Math.Abs(speed) / 9f), 1.25) : 0f;

        public static float Fizzle(float smoke, float metres, bool inside, float air)
        {
            if (!inside || float.IsNaN(smoke) || float.IsNaN(metres) || float.IsNaN(air))
                return 0f;
            return 0.38f * Unit(smoke) * Unit(air) * (1f - Smooth((metres - 1.25f) / 3.75f));
        }

        public static float Compressor(float atmospheres) =>
            float.IsNaN(atmospheres) ? 0f : 0.045f + 0.108f * (float)Math.Sqrt(Unit(atmospheres));

        public static float Rain(float rain, float exposure) =>
            float.IsNaN(rain) || float.IsNaN(exposure) ? 0f :
            0.18f * (float)Math.Sqrt(Unit(rain)) * (1f - Smooth(exposure));
    }
}
