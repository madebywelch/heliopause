using System;
using UnityEngine;
using Heliopause;

public sealed class OpenOcean : MonoBehaviour
{
    // The contact solver and the water shader share wave numbers (x,z), frequency and amplitude.
    static readonly Vector4[] Trains =
    {
        new(.17f, .06f, 1.33f, .62f),
        new(.285f, -.13f, 1.75f, .37f),
        new(.54f, .26f, 2.42f, .25f),
        new(1.52f, -.59f, 4.0f, .134f),
        new(3.45f, 1.31f, 6.02f, .076f)
    };

    public const float Draft = .13f;
    const float HalfBeam = 1.7f, HalfLength = 5.4f;
    Vector3 motion, velocity;
    public ParticleSystem spray;
    readonly System.Random dice = new(4503);
    readonly float[] phase = new float[Trains.Length];
    float carry, chop, swell;
    public Vector2 Tilt => new(motion.x, motion.z);
    public float Heave => motion.y;

#if UNITY_EDITOR
    public static void Configure(Material material)
    {
        material.SetFloat("_Afloat", 1);
        for (int i = 0; i < Trains.Length; i++)
            material.SetVector("_Train" + i, Trains[i]);
    }
#endif

    void OnEnable()
    {
        motion = velocity = Vector3.zero;
        carry = 0;
        if (spray) spray.Play();
    }

    float Surface(Vector3 point)
    {
        float height = 0;
        for (int i = 0; i < Trains.Length; i++)
        {
            var k = Trains[i];
            float s = Mathf.Sin(k.x * point.x + k.y * point.z + phase[i]);
            height += k.w * (s + .18f * (s * s - .5f)) * (i < 3 ? swell : chop);
        }
        return height;
    }

    public void Simulate(double east, double north, float height, Quaternion attitude, bool floating,
        Squall air, float dt)
    {
        // Advance phases in the planetary frame, never with camera translation.
        // Reduce them before uploading to retain millimetre-scale motion at large distances.
        double time = Time.timeAsDouble;
        for (int i = 0; i < phase.Length; i++)
        {
            var k = Trains[i];
            double drift = i < 3 ? .029 : .075;
            phase[i] = (float)Math.IEEERemainder(k.x * (east - air.Drift.x * drift)
                + k.y * (north - air.Drift.z * drift) + k.z * time, 2 * Math.PI);
        }
        float level = OceanWorld.Waterline(east, north);
        float clearance = height - level;
        float strength = Mathf.Clamp01(air.Wind.magnitude / 15);
        chop = Mathf.Lerp(.53f, 1.4f, strength);
        swell = .62f + .38f * air.Storm;
        Shader.SetGlobalVector("_WavePhase", new Vector4(phase[0], phase[1], phase[2], phase[3]));
        Shader.SetGlobalVector("_WaveScale", new Vector4(phase[4], swell, chop, level));
        Shader.SetGlobalVector("_WaveOffset", new Vector4((float)(east % 100), (float)(north % 100),
            (float)(east % 4000), (float)(north % 4000)));

        Vector3 forward = attitude * (Vector3.forward * HalfLength);
        Vector3 right = attitude * (Vector3.right * HalfBeam);
        float bow = Surface(forward), stern = Surface(-forward);
        float port = Surface(-right), starboard = Surface(right);
        float rise = (bow + stern + port + starboard + 2 * Surface(Vector3.zero)) / 6;
        float pitch = Mathf.Atan((stern - bow) / (2 * HalfLength)) * Mathf.Rad2Deg;
        float roll = Mathf.Atan((starboard - port) / (2 * HalfBeam)) * Mathf.Rad2Deg;
        float contact = floating ? Mathf.SmoothStep(1, 0, Mathf.Abs(clearance) / 1.7f) : 0;
        var target = new Vector3(Mathf.Clamp(pitch * .54f, -4.5f, 4.5f), rise,
            Mathf.Clamp(roll * .36f, -5.5f, 5.5f)) * contact;

        // Damped spring for the deadweight of the hull as buoyancy takes over.
        for (float left = Mathf.Min(dt, .25f); left > 0; left -= 1f / 90)
        {
            float step = Mathf.Min(left, 1f / 90);
            velocity += ((target - motion) * 24 - velocity * 8.8f) * step;
            motion += velocity * step;
        }
        var rotation = attitude * Quaternion.Euler(motion.x, 0, motion.z);
        var inverse = Quaternion.Inverse(rotation);
        transform.SetPositionAndRotation(inverse * (Vector3.down * (Draft + height + motion.y)), inverse);
        if (spray && floating && Mathf.Abs(clearance) < 1.9f)
            Spray(rotation, dt, inverse * air.Wind, level);
    }

    void Spray(Quaternion attitude, float dt, Vector3 wind, float level)
    {
        float Sample() => (float)dice.NextDouble();
        var exhaust = Shader.GetGlobalVector("_Exhaust");
        Vector3 axis = Shader.GetGlobalVector("_JetAxis");
        float thrust = exhaust.x * exhaust.y;
        carry += Mathf.Min(.1f, dt) * (54 + 22 * wind.magnitude + 195 * thrust);
        for (; carry >= 1; carry--)
        {
            float side = Sample() < .5f ? -1 : 1;
            bool wake = Sample() < thrust * .49f;
            float radius = Sample() < .5f ? DriveLayout.Inner : DriveLayout.Outer;
            float travel = 1.2f + Sample()*6;
            float angle = 2*Mathf.PI*Sample();
            var radial = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle)*-axis.y);
            float width = .36f+.18f*travel*-axis.z;
            float x = wake ? side*radius+radial.x*width : side*(2.5f+Sample()*.84f);
            float z = wake ? exhaust.w+axis.z*travel+radial.z*width : (Sample()*2-1)*HalfLength;
            var q = attitude * new Vector3(x, 0, z);
            q.y = Surface(q) + level;
            var p = transform.TransformPoint(q);
            if (p.y < (wake ? -1.2f : -.22f) || p.y > 1.2f) continue;
            var drop = new ParticleSystem.EmitParams
            {
                position = p,
                velocity = wind * .14f + new Vector3(side * 1.23f, .83f + Sample() * 1.92f, Sample() - .5f)
                         + (wake ? (radial*(2-6*axis.y)+new Vector3(0,1.6f,10*axis.z))*thrust : Vector3.zero),
                startSize = Sample() < .77f ? .017f + Sample() * .044f : .12f + Sample() * .32f,
                startLifetime = .26f + Sample() * .39f,
                startColor = new Color(1, 1, 1, .15f + Sample() * .37f)
            };
            spray.Emit(drop, 1);
        }
    }
}
