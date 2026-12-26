#if UNITY_EDITOR
using UnityEngine;

namespace Heliopause
{
    public static partial class JourneyPlayChecks
    {
        static void CheckImpactBearing(Expedition game)
        {
            // Both drive bells touch together in a vertical tail-first crash.
            // Their pressure centre lies in the gap between the engines.
            var support=new LandingSupport();
            var normal=Vector3.forward;
            float floor=support.Height(normal,0,out _);
            var center=support.Contact(normal,0,floor,out int section,out var bearing);
            Require(section==0 && Mathf.Abs(center.x)<.001f && Mathf.Abs(bearing.x)>3 &&
                Mathf.Abs(bearing.z-center.z)<.001f,"tied stern bearings straddle the load centre");

            var flight=new ProximityFlight();
            var velocity=Vector3.down*52;
            flight.Hit(game,bearing,Vector3.up,section,1,ref velocity,1f/60,
                contactPose:Quaternion.FromToRotation(normal,Vector3.up),loadCenter:center);
            var state=new JourneyRecord();
            game.damage.Capture(state);
            Require(state.Strikes.Length==1 && state.Strikes[0].Point==bearing &&
                Mathf.Abs(state.FrameAnchor.x)>1.5f && game.damage.FrameFailed,
                "failed frame and saved strike are on a struck engine");
            Require(Mathf.Abs(flight.AngularVelocity.z)<.001f && Mathf.Abs(velocity.x)<.001f,
                "symmetric stern impact retains balanced angular response");
            game.damage.Service();
        }
    }
}
#endif
