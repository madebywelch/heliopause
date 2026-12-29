using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Where the arm of a robot is asked to be, and the joints that take it
    // there. A pose is a place for the face of the tool about the turret, so
    // that going from one to another swings the arm round and never through
    // the machine. Lengths and hard points come from RobotKit.
    internal struct RobotPose
    {
        internal float Yaw;    // Degrees to starboard.
        internal float Out,Up; // Metres from the axis of the turret, and above its foot.
        internal float Tilt;   // Degrees of the tool above level.
        internal float Tool;   // 0 the magnet, 1 the torch. Between them the forearm rolls over.
        internal float Fold;   // 0 full reach, 1 both slides home.
        internal float Swivel; // Degrees of the magnet's cross about its own axis.

        internal RobotPose(float yaw,float outward,float up,float tilt=-90,float tool=0,float swivel=0,float fold=0) =>
            (Yaw,Out,Up,Tilt,Tool,Swivel,Fold)=(yaw,outward,up,tilt,tool,swivel,fold);

        internal static RobotPose Lerp(in RobotPose a,in RobotPose b,float t) => new(Mathf.Lerp(a.Yaw,b.Yaw,t),Mathf.Lerp(a.Out,b.Out,t),
            Mathf.Lerp(a.Up,b.Up,t),Mathf.Lerp(a.Tilt,b.Tilt,t),Mathf.Lerp(a.Tool,b.Tool,t),Mathf.Lerp(a.Swivel,b.Swivel,t),Mathf.Lerp(a.Fold,b.Fold,t));

        // Starts and stops without a jerk.
        internal static float Ease(float from,float to,float t)
        {
            t=Clamp01((t-from)/(to-from));
            return t*t*t*(t*(t*6-15)+10);
        }

        // Park over the rack with the pads just above its bed.
        // With a plate on the rack the magnet stays on it, so it cannot jump.
        internal static RobotPose Folded => new(180,-RobotKit.At.Rack.z+RobotKit.At.Turret.z,RobotKit.At.Rack.y+RobotModel.Thick-RobotKit.At.Turret.y,fold:1);

        const float Over=.46f, Clear=.98f; // How high and how far out a plate goes round.

        // Goal is where the plate lies, as a pose. Hand is how the whole job looks at this share of it.
        internal static RobotPose Take(in RobotPose goal,float u)
        {
            var home=Folded;
            float top=Max(goal.Up+.16f,Over);
            float down=Ease(0,.24f,u), lift=Ease(.33f,.47f,u), swing=Ease(.42f,.84f,u), set=Ease(.80f,.96f,u);
            var p=goal;
            p.Up=goal.Up+.24f*(1-down);
            if(u>.30f) p.Up=Mathf.Lerp(Mathf.Lerp(goal.Up,top,lift),home.Up,set);
            p.Out=Mathf.Lerp(Mathf.Lerp(goal.Out,Clear,Ease(.40f,.60f,u)),home.Out,Ease(.66f,.84f,u));
            p.Yaw=Mathf.Lerp(goal.Yaw,home.Yaw,swing);
            p.Tilt=Mathf.Lerp(goal.Tilt,-90,swing);
            p.Fold=set;
            p.Swivel=goal.Swivel*(1-Ease(.5f,.8f,u));
            return p;
        }

        internal static RobotPose Lay(in RobotPose goal,float u)
        {
            var home=Folded;
            float top=Max(goal.Up+.16f,Over);
            float lift=Ease(.03f,.17f,u), swing=Ease(.13f,.52f,u), set=Ease(.50f,.775f,u), leave=Ease(.82f,.94f,u);
            var p=goal;
            p.Up=Mathf.Lerp(Mathf.Lerp(home.Up,top,lift),goal.Up,set)+.22f*leave;
            p.Out=Mathf.Lerp(Mathf.Lerp(home.Out,Clear,Ease(.10f,.24f,u)),goal.Out,Ease(.36f,.60f,u))-.10f*Ease(.88f,1,u);
            p.Yaw=Mathf.Lerp(home.Yaw,goal.Yaw,swing);
            p.Tilt=Mathf.Lerp(-90,goal.Tilt,swing);
            p.Fold=1-lift;
            p.Swivel=goal.Swivel*Ease(.30f,.62f,u);
            return p;
        }

        // Joint angles in degrees. Elevations are above level.
        internal struct Joints { internal float UpperLength,ForeLength,Yaw,Upper,Fore,Head,Roll,Swivel; }

        internal readonly Joints Solve()
        {
            var j=new Joints{Yaw=Yaw,Roll=180*Tool,Swivel=Swivel};
            j.UpperLength=RobotKit.Long-Fold*RobotKit.UpperStroke;
            j.ForeLength=RobotKit.Short-Fold*RobotKit.ForeStroke;
            float reach=Mathf.Lerp(RobotKit.Face,RobotKit.Tip,Tool), tilt=Tilt;
            for(int pass=0;pass<3;pass++)
            {
                float a=tilt*Deg2Rad, r=Out-reach*Cos(a), h=Up-reach*Sin(a)-RobotKit.Shoulder;
                float p=j.UpperLength, q=j.ForeLength, d=Clamp(Sqrt(r*r+h*h),.24f,p+q-.004f);
                float lift=Acos((p*p+d*d-q*q)/(2*p*d)), bend=Acos((p*p+q*q-d*d)/(2*p*q));
                j.Upper=(Atan2(h,r)+lift)*Rad2Deg;
                j.Fore=j.Upper-180+bend*Rad2Deg;
                // The tool that is not in use must not swing into the forearm.
                float most=j.Fore+3;
                if(Tool<.5f || tilt<=most) break;
                tilt=Max(most,-115);
            }
            j.Head=(tilt-j.Fore)*Cos(PI*Tool)-RobotKit.Between*Tool;
            return j;
        }
    }
}
