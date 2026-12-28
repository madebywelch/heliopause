using UnityEngine;

namespace Heliopause
{
    // Looking around from the chair while the mouse or the stick steers. The
    // held button turns the head and leaves the ship alone, the wheel leans
    // closer, and the head comes back when the button is let go of.
    public sealed partial class Expedition
    {
        const float HintTime=9, WheelLean=6;
        float hintUntil, homing;
        bool looked, cruiseHeard;

        internal bool Peeking => Seat==Station.Helm && !Exterior && Zooming;
        // From the whole view to the closest one.
        internal float PeekZoom { get; private set; }
        internal bool LookHint => Time.time<hintUntil;

        // Until the pilot has done it once.
        void OfferLook() { if(!looked) hintUntil=Time.time+HintTime; }

        void Peek(Hands k)
        {
            if(!Peeking) { PeekZoom=0; return; }
            homing=0;
            PeekZoom=Mathf.Clamp01(PeekZoom+Mathf.Clamp(k.Wheel,-3,3)/WheelLean);
            // A glance is enough to know the button.
            if(looked || new Vector2(Mathf.DeltaAngle(0,yaw),pitch-HelmPitch).sqrMagnitude<100) return;
            looked=true;
            hintUntil=0;
        }

        // The head starts back slowly.
        float Homing(float dt) => homing=Mathf.MoveTowards(homing,8,14*dt);
    }
}
