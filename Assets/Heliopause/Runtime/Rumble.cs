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
        const float Soil=.05f, Rock=.14f;
        float hard, age=float.PositiveInfinity, lasts, tool, remaining;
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
        internal Vector2 Tick(float dt,float? hardness=null)
        {
            float left=age<lasts ? 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.04f,lasts,age)) : 0;
            // The light motor gives the knock its edge and is gone first.
            float edge=left*left;
            age+=dt;
            // One tap per stroke, with a second if the nozzle reaches rock.
            if(hardness is not float h) tool=remaining=0;
            else if(tool==0 || (tool==Soil && h>=.5f))
            {
                tool=h>=.5f ? Rock : Soil;
                remaining=.18f;
            }
            float buzz=tool*Mathf.Clamp01(remaining/.08f);
            remaining=Mathf.Max(0,remaining-dt);
            var blow=scraping ? new Vector2(.12f,.5f)*(hard*left) : new Vector2(hard*left,.7f*hard*hard*edge);
            return left>0 ? blow : new Vector2(0,buzz);
        }

        // Forgets the blow, not the work in hand.
        internal void Hush() { hard=lasts=0; age=float.PositiveInfinity; }

        internal void Clear() { Hush(); tool=remaining=0; }
    }
}
