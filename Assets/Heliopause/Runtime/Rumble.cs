using UnityEngine;

namespace Heliopause
{
    // Collect one frame's events before starting either motor.
    internal sealed class Rumble
    {
        // Charge one slot per quarter second, rounding up even on slow frames.
        // Each slot stays spent until ten seconds after the motors stop.
        readonly double[] available=new double[4];
        int slot;
        double clock,started,restUntil,knockUntil;
        float pending,landingPeak,peak;
        bool fromBoots;

        internal void Ignite() => pending=Mathf.Max(pending,.08f);
        internal void Crash() => pending=.55f;

        internal void Blow(float speed,bool scrape=false,bool landing=false)
        {
            if(scrape || !float.IsFinite(speed) || speed<=2) return;
            float strength=Mathf.Lerp(.10f,.25f,Mathf.InverseLerp(2,12,speed));
            if(landing) landingPeak=Mathf.Max(landingPeak,strength);
            else pending=Mathf.Max(pending,strength);
        }

        internal Vector2 Tick(float dt,bool bootsOnly=false)
        {
            clock+=dt;
            // Outside on foot, keep the landing tail but ignore the parked ship.
            if(bootsOnly && peak>0 && !fromBoots) Clear();
            float next=bootsOnly ? landingPeak : Mathf.Max(pending,landingPeak);
            bool boots=next>0 && next==landingPeak;
            pending=landingPeak=0;
            // Repeated contacts keep the same knock alive in the filter only.
            if(next>=.10f && next<=.25f)
            {
                if(clock<knockUntil) next=0;
                knockUntil=clock+1;
            }
            if(peak==0 && next>0 && clock>=restUntil && clock>=available[slot])
            {
                peak=next;
                fromBoots=boots;
                started=clock;
            }
            if(peak==0) return Vector2.zero;
            float duration=peak>.25f ? .20f : peak*.5f+.04f;
            float age=(float)(clock-started);
            float left=peak*(1-Mathf.SmoothStep(0,1,age/duration));
            if(left<1f/128)
            {
                Clear();
                return Vector2.zero;
            }
            return new(left,.5f*left*left/peak);
        }

        // Pausing cancels a beat without refunding its rest or its slot.
        internal void Clear(float dt=0)
        {
            clock+=dt;
            pending=landingPeak=0;
            if(peak==0) return;
            peak=0;
            restUntil=clock+1;
            double elapsed=clock-started;
            for(int i=0;i<available.Length;i++)
            {
                available[slot]=clock+10;
                slot=(slot+1)%available.Length;
                elapsed-=.25;
                if(elapsed<=0) break;
            }
        }
    }
}
