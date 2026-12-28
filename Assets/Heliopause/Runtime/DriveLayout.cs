using UnityEngine;

namespace Heliopause
{
    // Fixed exits in ship metres. The longitudinal moment arms are measured
    // about the flight reference so lift and lateral translation can be mixed
    // without a pitch or yaw command.
    public static class DriveLayout
    {
        public const float Inner=1.86f, Outer=3f, Height=1.135f, Exit=-8.285f;
        public const float AftRcs=3.395f;
        internal const float ForeArm=3.045f, AftArm=5.83f, RollArm=2.46f;
        internal const float SideFore=3.5325f, SideAft=5.1825f, ChineFore=1.43f;
        internal const float Chine=.078f, Lift=.28f, Trim=.064f, Dorsal=.094f, Reverse=.108f, Brake=.060f;

        internal enum Circuit { LateralFore, LateralAft, RollUp, RollDown, Trim, Dorsal, Reverse, Brake }

        internal readonly struct Loads
        {
            public readonly float forward, foreLift, aftLift, roll;
            readonly float sideFore,sideAft,reverse,chineDown,dorsal,noseUp;

            readonly bool kestrel;
            readonly float attitude;

            public Loads(Vector3 translation,float yaw,float pitch,float torque,float rollCommand,bool kestrel=false,
                float liftArms=5.2f/7.1f,float sideArms=8.76f/9.1f)
            {
                this.kestrel=kestrel;
                attitude=pitch;
                forward=Mathf.Clamp01(translation.z);
                reverse=Mathf.Clamp01(-translation.z);
                // Rate error supplies the initial and braking impulses. The
                // stick also commands a sustained differential across the chines.
                roll=Mathf.Clamp(torque+.68f*rollCommand,-1,1);

                // Reserve roll authority and divide the remaining pressure
                // across the pitch and heave commands. For equal chamber
                // pressure the force scales with the total outlet area.
                float down=Mathf.Clamp01(-translation.y);
                float noseDown=Mathf.Clamp01(pitch);
                float share=Mathf.Min(1,(1-Mathf.Abs(roll))/Mathf.Max(.001f,down+noseDown));
                chineDown=(down+noseDown)*share;
                noseUp=Mathf.Clamp01(-pitch);
                const float trimRatio=2*Trim*Trim/(Dorsal*Dorsal);
                float support=down*share*(Chine*Chine/(Dorsal*Dorsal))*(ChineFore/AftArm);
                noseUp=Mathf.Min(noseUp,(1-support)/trimRatio);
                dorsal=noseUp*trimRatio+support;
                // The bank on the shorter arm pushes harder and is full first.
                foreLift=Mathf.Clamp01(translation.y)/(kestrel ? Mathf.Max(1,liftArms) : 1);
                aftLift=kestrel ? foreLift*liftArms :
                    foreLift*(ForeArm/AftArm)+noseDown*share*(Chine*Chine/(Lift*Lift));
                if(kestrel) chineDown=down;

                // Preserve the fore/aft ratio even as one bank reaches full
                // pressure. Opposing lateral banks yaw about the same origin.
                float bow=translation.x+yaw;
                float stern=translation.x*(kestrel ? sideArms : SideFore/SideAft)-yaw;
                float limit=Mathf.Max(1,Mathf.Max(Mathf.Abs(bow),Mathf.Abs(stern)));
                sideFore=bow/limit;
                sideAft=stern/limit;
            }

            // Positive pitch drives the bow down and tail up. The wing
            // couples share their lateral arm and fire opposite for roll.
            public float Demand(Circuit circuit,float side) => Mathf.Clamp01(kestrel ? circuit switch
            {
                Circuit.LateralFore => -side*sideFore,
                Circuit.LateralAft => -side*sideAft,
                Circuit.RollUp => side*roll-attitude-chineDown,
                Circuit.RollDown => -side*roll+attitude+chineDown,
                Circuit.Trim => side*roll+attitude-chineDown,
                Circuit.Dorsal => -side*roll-attitude+chineDown,
                Circuit.Reverse or Circuit.Brake => reverse,
                _ => 0
            } : circuit switch
            {
                Circuit.LateralFore => -side*sideFore,
                Circuit.LateralAft => -side*sideAft,
                Circuit.RollUp => side*roll-chineDown,
                Circuit.RollDown => -side*roll+chineDown,
                Circuit.Trim => noseUp,
                Circuit.Dorsal => dorsal,
                // Balance the pitch moments of the shoulder and angled bow ports.
                Circuit.Reverse => reverse*(3*Brake*Brake*.412f*(Height-.703f))/(Reverse*Reverse*(1.32f-Height)),
                Circuit.Brake => reverse,
                _ => 0
            });
        }
    }
}
