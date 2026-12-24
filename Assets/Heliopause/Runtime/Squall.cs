using UnityEngine;

namespace Heliopause
{
    public sealed class Squall
    {
        public Vector3 Wind { get; private set; }
        public Vector3 Drift { get; private set; }
        public float Rain { get; private set; }
        public float Storm { get; private set; }
        public float CloudBase { get; private set; }
        float elapsed;

        public void Tick(float dt, float flight) => Tick(dt, flight, Vector3.zero);

        // Density fronts travel more slowly than individual gusts. Position
        // comes from the planetary sphere, so returning to a region retraces it.
        public void Tick(float dt, float flight, Vector3 location)
        {
            elapsed += dt;
            float x = location.x + location.y * .73f;
            float z = location.z - location.y * .38f;
            float front = Mathf.PerlinNoise((x + elapsed * 6) * .00069f + 4.62f, z * .00069f + 8.33f);
            float band = Mathf.PerlinNoise(x * .003f + elapsed * .042f, z * .003f + 15.19f);
            float home = 1 - Mathf.SmoothStep(0, 1, location.magnitude / 390);
            Storm = Mathf.Clamp01((front - .22f) * 1.62f + .46f * band + .45f * home);
            CloudBase = Mathf.Lerp(1260, 610, Storm) + (band - .5f) * 205;
            float height = 2050 * flight;
            float lower = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(CloudBase, CloudBase + 560, height));
            float gust = Mathf.PerlinNoise(elapsed * .28f + x * .0042f, 4.3f + z * .0042f);
            float veer = Mathf.PerlinNoise(1.38f + z * .0031f, elapsed * .19f + x * .0031f);
            Wind = new Vector3(-4-11*gust,0,Mathf.Lerp(-8,11,veer)) *
                   ((.48f + .62f * Storm) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.58f, .99f, flight))));
            Drift += Wind * dt;
            Rain = Mathf.Clamp01(.05f + Storm * (.4f + .75f * band + .33f * gust)) * lower;
        }
    }
}
