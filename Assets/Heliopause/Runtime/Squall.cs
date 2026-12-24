using UnityEngine;

namespace Heliopause
{
    public sealed class Squall
    {
        public Vector3 Wind { get; private set; }
        public Vector3 Drift { get; private set; }
        float elapsed;

        public void Tick(float dt, float flight)
        {
            while (dt > 0)
            {
                float step = Mathf.Min(dt,1f/90);
                elapsed+=step;
                float gust = Mathf.PerlinNoise(elapsed*.28f,4.3f);
                float veer = Mathf.PerlinNoise(1.38f,elapsed*.19f);
                Wind = new Vector3(-4-11*gust,0,Mathf.Lerp(-8,11,veer)) *
                       (1 - Mathf.SmoothStep(0,1,Mathf.InverseLerp(.38f,.71f,flight)));
                Drift+=Wind*step;
                dt-=step;
            }
        }
    }
}
