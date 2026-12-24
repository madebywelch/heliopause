using UnityEngine;

public sealed class OpenOcean : MonoBehaviour
{
    // The material and the contact solver share wave numbers (x,z), frequency and amplitude.
    static readonly Vector4[] Trains =
    {
        new(.17f, .06f, 1.33f, .62f),
        new(.285f, -.13f, 1.75f, .37f),
        new(.54f, .26f, 2.42f, .25f),
        new(1.52f, -.59f, 4.0f, .134f),
        new(3.45f, 1.31f, 6.02f, .076f)
    };

    public const float Draft = .13f;
    const float HalfBeam = 1.7f;
    const float HalfLength = 5.4f;
    Vector3 motion, velocity;
    public ParticleSystem spray;
    readonly System.Random dice = new(4503);
    float carry;

    // Rotation of the deck in the outside world, in degrees about X and Z.
    public Vector2 Tilt => new(motion.x, motion.z);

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
        transform.SetLocalPositionAndRotation(Vector3.down * Draft, Quaternion.identity);
        if (spray) spray.Play();
    }

    // Match Breakers.shader in the sea's unrotated coordinate system.
    static float Surface(float x, float z, float time, Vector3 drift, float chop)
    {
        float height = 0;
        for (int i = 0; i < Trains.Length; i++)
        {
            var k = Trains[i];
            float current = i < 3 ? .029f : .075f;
            float phase = k.x * (x - current * drift.x) + k.y * (z - current * drift.z) + k.z * time;
            float s = Mathf.Sin(phase);
            height += k.w * (s + .18f * (s * s - .5f)) * (i < 3 ? 1 : chop);
        }
        return height;
    }

    public void Simulate(float height, Vector3 windDrift, Vector3 wind, float dt)
    {
        float time = Time.time;
        float chop = Mathf.Lerp(.70f, 1.37f, wind.magnitude / 15);
        float At(float x, float z) => Surface(x, z, time, windDrift, chop);
        float bow = At(0, HalfLength), stern = At(0, -HalfLength);
        float port = At(-HalfBeam, 0), starboard = At(HalfBeam, 0);
        float rise = (bow + stern + port + starboard + At(0, 0) * 2) / 6;
        float pitch = Mathf.Atan((stern - bow) / (2 * HalfLength)) * Mathf.Rad2Deg;
        float roll = Mathf.Atan((starboard - port) / (2 * HalfBeam)) * Mathf.Rad2Deg;
        float contact = Mathf.SmoothStep(1, 0, height / 1.5f);
        var target = new Vector3(Mathf.Clamp(pitch * .45f, -2.4f, 2.4f), rise,
            Mathf.Clamp(roll * .27f, -3.4f, 3.4f)) * contact;

        // A damped spring gives the heavy hull inertia as buoyancy takes over from thrust.
        // Bound the integration step to keep the response stable across frame stalls.
        for (float left = Mathf.Min(dt, .25f); left > 0; left -= 1f / 90)
        {
            float step = Mathf.Min(left, 1f / 90);
            velocity += ((target - motion) * 24 - velocity * 8.8f) * step;
            motion += velocity * step;
        }

        var inverse = Quaternion.Inverse(Quaternion.Euler(motion.x, 0, motion.z));
        transform.SetLocalPositionAndRotation(inverse * (Vector3.down * (Draft + height + motion.y)), inverse);
        if (spray && height < 1.5f)
            Spray(time, dt, windDrift, wind, chop);
    }

    void Spray(float time, float dt, Vector3 drift, Vector3 wind, float chop)
    {
        // Sample wave crests next to the gunwales, then let the wind take the droplets.
        float Sample() => (float)dice.NextDouble();
        var exhaust = Shader.GetGlobalVector("_Exhaust");
        float thrust = exhaust.x * exhaust.y;
        carry += Mathf.Min(.1f, dt) * (54 + 22 * wind.magnitude + 195 * thrust);
        for (; carry >= 1; carry--)
        {
            float side = Sample() < .5f ? -1 : 1;
            bool wake = Sample() < thrust * .49f;
            float x = side * (wake ? .45f + 2.12f * Sample() : 2.5f + Sample() * .84f);
            float z = wake ? exhaust.w - 1.2f - Sample() * 6 : (Sample() * 2 - 1) * HalfLength;
            float y = Surface(x, z, time, drift, chop);
            var p = transform.TransformPoint(x, y, z);
            if (p.y < (wake ? -1.2f : -.22f)) continue;
            var drop = new ParticleSystem.EmitParams
            {
                position = p,
                velocity = wind * .14f + new Vector3(side * 1.23f, .83f + Sample() * 1.92f, Sample() - .5f)
                         + (wake ? new Vector3(side * 2, 1.6f, -10) * thrust : Vector3.zero),
                startSize = Sample() < .77f ? .017f + Sample() * .044f : .12f + Sample() * .32f,
                startLifetime = .26f + Sample() * .39f,
                startColor = new Color(1, 1, 1, .15f + Sample() * .37f)
            };
            spray.Emit(drop, 1);
        }
    }
}
