using UnityEngine;

namespace Heliopause
{
    // Looking around from the chair while the mouse or the stick steers. The
    // held button turns the head and leaves the ship alone, the wheel leans
    // closer, and the head comes back when the button is let go of.
    public sealed partial class Expedition
    {
        const float WheelLean=6;
        float homing;
        bool looked, cruiseHeard;

        internal bool Peeking => Seat==Station.Helm && !Exterior && Zooming;
        // From the whole view to the closest one.
        internal float PeekZoom { get; private set; }

        // Until the pilot has done it once.
        void OfferLook()
        {
            if(looked) return;
            bool pad=Hands.OnPad;
            string look=pad?$"Hold {Hands.Sign(Btn.R3)} to look around   /   {Hands.Sign(Btn.Square)} for screens":
                "Hold right click to look around   /   Hold Option for screens";
            string scan=!Creative || InOrbit?"":pad?$"{Hands.Sign(Btn.Down)} for Scan pulse and Scanner mode   /   ":
                "Tab to scan   /   N to switch between Ore and Wildlife   /   ";
            string hint=Creative?scan+look:pad?$"Hold {Hands.Sign(Btn.R3)} to look   {Hands.Sign(Btn.Square)} Screens":
                "Hold right click to look around";
            Suggest(hint,
                ()=>Seat==Station.Helm && !looked && !pointer.MapFocused && Hands.OnPad==pad);
        }

        void Peek(Hands k)
        {
            if(!Peeking) { PeekZoom=0; return; }
            homing=0;
            PeekZoom=Mathf.Clamp01(PeekZoom+Mathf.Clamp(k.Wheel,-3,3)/WheelLean);
            // A glance is enough to know the button.
            if(looked || new Vector2(Mathf.DeltaAngle(0,yaw),pitch-HelmPitch).sqrMagnitude<100) return;
            looked=true;
        }

        // The head starts back slowly.
        float Homing(float dt) => homing=Mathf.MoveTowards(homing,8,14*dt);
    }
}
