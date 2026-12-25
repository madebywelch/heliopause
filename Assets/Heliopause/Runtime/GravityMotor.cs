using UnityEngine;

namespace Heliopause
{
    // CharacterController assumes Y-up. On a capsized vessel the scenery is
    // still ship-relative, so sweep the same walking capsule along gravity.
    internal sealed class GravityMotor
    {
        const float Skin=.007f, Walkable=.70f;
        readonly CharacterController capsule;
        readonly Transform body;
        Vector3 Up => body.up;
        float Radius => capsule.radius;
        float Height => capsule.height;

        public GravityMotor(CharacterController capsule)
        {
            this.capsule=capsule;
            body=capsule.transform;
        }

        public static Quaternion Level(Vector3 up)
        {
            var nose=Vector3.ProjectOnPlane(Vector3.forward,up);
            if(nose.sqrMagnitude<.0001f) nose=Vector3.Cross(Vector3.right,up);
            return Quaternion.LookRotation(nose,up);
        }

        public bool CeilingExit(Vector3 up,bool starboard,out Vector3 feet)
        {
            // Stand just aft of the chair in the clear part of the aisle.
            // A rolled hull can put the head closer to a console than the feet.
            for(int i=0;i<6;i++)
            {
                float x=i<2 ? 0 : (starboard==(i%2==0) ? .29f : -.29f);
                bool forward=i is 0 or 2 or 3;
                var ceiling=Kestrel.Active ? new Vector3(x,2.34f,forward ? KestrelWalk.HelmExit.z : 7.48f)
                                            : new Vector3(x,2.26f,forward ? 1.36f : .85f);
                var start=ceiling+up*.67f;
                if(!Physics.SphereCast(start,Radius,-up,out var hit,.72f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    hit.collider.name!="Cabin overhead" || Vector3.Dot(hit.normal,up)<Walkable) continue;
                feet=start-up*(hit.distance+Radius-2*Skin);
                if(!Physics.CheckCapsule(feet+up*Radius,feet+up*(Height-Radius),Radius,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return true;
            }
            feet=default;
            return false;
        }

        bool Sweep(Vector3 feet,Vector3 direction,float length,out RaycastHit hit) =>
            Physics.CapsuleCast(feet+Up*Radius,feet+Up*(Height-Radius),Radius,direction,out hit,
                length+Skin,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);

        // Ascend no farther than the normal step height. Both the head arc and
        // the descent have to be clear. This covers the 23 cm hatch lintel.
        bool Step(ref Vector3 feet,Vector3 delta,float height)
        {
            if(height<=0 || Sweep(feet,Up,height,out _)) return false;
            var high=feet+Up*height;
            if(Sweep(high,delta.normalized,delta.magnitude,out _)) return false;
            high+=delta;
            if(!Sweep(high,-Up,height+.025f,out var support)) return false;
            feet=high-Up*Mathf.Max(0,support.distance-Skin);
            return true;
        }

        public CollisionFlags Move(Vector3 step,float rise,float stepHeight)
        {
            var feet=body.position;
            var flags=CollisionFlags.None;
            for(int i=0;i<3 && step.sqrMagnitude>1e-10f;i++)
            {
                float length=step.magnitude;
                var direction=step/length;
                if(!Sweep(feet,direction,length,out var wall))
                {
                    feet+=step;
                    break;
                }
                if(Vector3.Dot(wall.normal,Up)<Walkable && Step(ref feet,step,stepHeight)) break;
                flags|=CollisionFlags.Sides;
                float free=Mathf.Max(0,wall.distance-Skin);
                feet+=direction*free;
                step=Vector3.ProjectOnPlane(direction*(length-free),wall.normal);
            }
            bool falling=rise<=0;
            var vertical=falling ? -Up : Up;
            float dy=Mathf.Abs(rise);
            if(Sweep(feet,vertical,dy,out var hit))
            {
                dy=Mathf.Max(0,hit.distance-Skin);
                if(!falling) flags|=CollisionFlags.Above;
                else if(Vector3.Dot(hit.normal,Up)>=Walkable) flags|=CollisionFlags.Below;
            }
            body.position=feet+vertical*dy;
            return flags;
        }
    }
}
