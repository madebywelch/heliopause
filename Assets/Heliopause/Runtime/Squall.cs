using UnityEngine;

namespace Heliopause
{
    public sealed class Squall
    {
        public Vector3 Wind { get; private set; }
        public Vector3 Drift { get; private set; }
        public Vector3 Offset { get; private set; }
        public Vector3 Velocity { get; private set; }
        public float Bank { get; private set; }
        public float Compression { get; private set; }

        float elapsed, previousFlight, timeSinceContact = 10;
        Vector3 displacement;

        public void Tick(float dt, float flight)
        {
            if (flight==0 && previousFlight>0) timeSinceContact=0;
            previousFlight=flight;
            while (dt > 0)
            {
                float step = Mathf.Min(dt,1f/90);
                elapsed+=step;
                timeSinceContact+=step;
                float gust = Mathf.PerlinNoise(elapsed*.28f,4.3f);
                float veer = Mathf.PerlinNoise(1.38f,elapsed*.19f);
                Wind = new Vector3(-4-11*gust,0,Mathf.Lerp(-8,11,veer)) *
                       (1 - Mathf.SmoothStep(0,1,Mathf.InverseLerp(.38f,.71f,flight)));
                Drift+=Wind*step;

                // Lateral drag on the exposed hull, opposed by the autopilot's station keeping.
                var relative=Wind-Velocity;
                float lift=Mathf.SmoothStep(0,1,flight/.12f);
                var acceleration=relative*(.029f*relative.magnitude*lift) - displacement*1.95f - Velocity*1.45f;
                Velocity+=acceleration*step;
                displacement+=Velocity*step;
                Offset=displacement*lift;
                Bank=Mathf.Clamp((Velocity.x+.5f*Offset.x)*2.3f,-5,5)*lift;
                dt-=step;
            }
            Compression=.072f*Mathf.Exp(-3.1f*timeSinceContact)*Mathf.Sin(11*timeSinceContact);
        }
    }
}
