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

        // At Swift's helm the head tips into a turn from the neck, twelve degrees in
        // a hard one. The path of the ship knows nothing of it. Right is negative.
        const float MostTilt=12, TiltTime=.42f, NeckLength=.24f;
        float headTilt, headTiltRate;

        // The tip is across the ship, wherever the pilot looks.
        Quaternion HeadTilt => Seat!=Station.Helm || Exterior || headTilt==0 ? Quaternion.identity :
            Quaternion.Inverse(transform.rotation)*Quaternion.Euler(0,0,headTilt)*transform.rotation;

        // How hard the ship turns to the pilot's left, from -1 to 1.
        float TurnFelt()
        {
            var turn=Rolled(turnRate,-Bank);
            // Banked, a pull on the nose turns her to the low side.
            float felt=-(turn.x+turn.y*Mathf.Sin(Bank*Mathf.Deg2Rad))/25;
            // Rolling into a bank counts. Rolling out does not, or the head would swing across.
            // It grows over the first ten degrees, so rolling out a little too far is no new turn.
            if(rollRate*Bank>0 && Mathf.Abs(Bank)<90) felt+=rollRate/39*Mathf.Clamp01(Mathf.Abs(Bank)/10);
            // Small corrections of the aim leave the head still.
            return Mathf.Sign(felt)*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,1,Mathf.Abs(felt)));
        }

        void TiltHead(float dt)
        {
            bool inside=Hull==ShipType.Swift && Seat==Station.Helm && !Exterior;
            if(!inside && standing<=0) { headTilt=headTiltRate=0; return; }
            // A screen that fills the view has the camera. Go on from here afterwards.
            if(dt<=0 || inside && pointer.MapFocused) return;
            bool turning=inside && (InOrbit || Hovering) && !Waterborne && !Local.Tumbling && !pointer.Free && !damage.Surveying;
            float target=turning ? MostTilt*Settings.bob*.01f*TurnFelt() : 0;
            if(target==0 && headTilt==0) return;
            // Critically damped, so it comes to rest without a swing.
            headTilt=Mathf.SmoothDamp(headTilt,target,ref headTiltRate,TiltTime,Mathf.Infinity,dt);
            if(target==0 && Mathf.Abs(headTilt)<.02f) headTilt=headTiltRate=0;
            if(!inside) return;
            var tilt=HeadTilt;
            eyes.transform.SetLocalPositionAndRotation(HelmEye+(tilt*Vector3.up-Vector3.up)*NeckLength,tilt*Feet.Gaze(pitch));
        }

        // The head starts back slowly.
        float Homing(float dt) => homing=Mathf.MoveTowards(homing,8,14*dt);
    }
}
