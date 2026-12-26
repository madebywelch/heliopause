using UnityEngine;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        static void FootingWind()
        {
            var stride=Vector3.forward*2.65f;
            var gust=Vector3.back;
            var standing=Footing.SuitWind(gust,Vector3.up,true,0);
            var crouched=Footing.SuitWind(gust,Vector3.up,true,1);
            var moving=Footing.AgainstWind(stride,standing);
            Require(moving.z>2.3f && moving.z<stride.z &&
                Footing.AgainstWind(stride,crouched).z>moving.z &&
                Footing.AgainstWind(stride,-standing)==stride &&
                Footing.AgainstWind(stride,Vector3.right)==stride,
                "bracing reduces headwind effort without sideways steps or a tailwind boost");
            Require(Footing.SuitWind(gust,Vector3.up,false,0)==Vector3.zero,
                "hull immediately excludes residual wind from an exterior weather sample");

            float displacement=0,lateral=0;
            foreach(var up in new[]{Vector3.up,new Vector3(.4f,.8f,-.15f).normalized,Vector3.down})
            {
                var ahead=Vector3.ProjectOnPlane(stride,up);
                for(int angle=0;angle<360;angle++)
                {
                    float a=angle*Mathf.Deg2Rad;
                    var load=Footing.SuitWind(new Vector3(Mathf.Sin(a),0,Mathf.Cos(a)),up,true,0);
                    displacement+=Footing.AgainstWind(Vector3.zero,load).magnitude/60;
                    var step=Footing.AgainstWind(ahead,load);
                    lateral=Mathf.Max(lateral,Vector3.Cross(step,ahead.normalized).magnitude);
                }
            }
            Require(displacement==0 && lateral<.00001f,
                $"rotating gusts on level, tilted and inverted ground, idle drift {displacement:F4} m");
        }
    }
}
