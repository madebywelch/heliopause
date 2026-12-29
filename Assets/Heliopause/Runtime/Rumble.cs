using UnityEngine;

namespace Heliopause
{
    // How hard the two motors of a controller run, from the ship and the earth tool.
    // It knows no device, so the checks can follow it over time.
    internal sealed class Rumble
    {
        // Contacts come in bursts, one for each physics step and strut. As with
        // their sound only a clearly harder one takes over.
        const float Apart=.36f, Harder=.1f;
        const float Hum=.16f, Soil=.05f, Rock=.14f;
        float hard, age=float.PositiveInfinity, lasts, heard, felt;
        bool scraping;

        // Metres per second against the hull. Twelve is as hard as it gets, as in ProximityFlight.
        internal static float Strength(float speed) => float.IsFinite(speed) ? Mathf.Sqrt(Mathf.Clamp01(speed/12)) : 0;

        internal void Blow(float speed,bool scrape=false)
        {
            if(!(speed>=.15f) || !float.IsFinite(speed)) return;
            float now=Mathf.Max(.18f,Strength(speed));
            if(age<Apart && now<=hard+Harder) return;
            (hard,age,scraping)=(now,0,scrape);
            lasts=scrape ? .18f : Mathf.Lerp(.09f,.28f,now);
        }

        // x is the heavy motor on the left, y the light one on the right.
        internal Vector2 Tick(float load,float dt,float? hardness=null)
        {
            float left=age<lasts ? 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.04f,lasts,age)) : 0;
            // The light motor gives the knock its edge and is gone first.
            float edge=left*left;
            age+=dt;
            // The hand forgets a steady hum sooner than the ear, so nothing of it stays.
            float settled=EngineFeedback.Settle(ref heard,load,dt);
            float hum=load>0 ? Hum*Mathf.Sqrt(Mathf.Clamp01((settled-.4f*load)/.6f)) : 0;
            // Zero hardness is soil. Only letting go resets the hand between strokes.
            float tool=hardness is float h ? Mathf.Lerp(Soil,Rock,h) : 0;
            float buzz=(EngineFeedback.Settle(ref felt,tool,dt)-.4f*tool)/.6f;
            var blow=scraping ? new Vector2(.12f,.5f)*(hard*left) : new Vector2(hard*left,.7f*hard*hard*edge);
            return new(Mathf.Max(hum,blow.x),left>0 ? blow.y : buzz);
        }

        // Forgets the blow, not the work in hand.
        internal void Hush() { hard=lasts=0; age=float.PositiveInfinity; }

        internal void Clear() { Hush(); heard=felt=0; }
    }
}
