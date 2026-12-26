using UnityEngine;

namespace Heliopause
{
    // CharacterController assumes Y-up. On a capsized vessel the scenery is
    // still ship-relative, so sweep the same walking capsule along gravity.
    internal sealed class GravityMotor
    {
        const float Skin=.007f, Walkable=.70f, StairLimit=.45f;
        readonly Expedition game;
        readonly CharacterController capsule;
        readonly Transform body;
        Vector3 Up => body.up;
        float Radius => capsule.radius;
        float Height => capsule.height;

        public GravityMotor(CharacterController capsule,Expedition game)
        {
            this.capsule=capsule;
            this.game=game;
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

        // The boarding flight has physical treads but a smooth contact plane.
        // A failed leg can bank it past the normal slope limit. Only count
        // the top faces of the deployed steps, never a rail or an uphill wall.
        internal bool WalkableFace(in RaycastHit hit)
        {
            float slope=Vector3.Dot(hit.normal,Up);
            return slope>=Walkable || slope>=StairLimit &&
                (game.steps.IsTread(hit) || game.ObservedRamp?.IsTread(hit)==true);
        }

        // Turning the standing capsule from deck-up to gravity-up at the
        // hatch can bury its lower sphere in the sill. Sweeps starting
        // inside a collider miss it, so seat the sphere from above once.
        public void Settle(float height)
        {
            var start=body.position+Up*height;
            if(Sweep(start,-Up,height,out var hit) && WalkableFace(hit))
                body.position=start-Up*Mathf.Max(0,hit.distance-Skin);
        }

        // Ascend no farther than the normal step height. Both the head arc and
        // the descent have to be clear. This covers the 23 cm hatch lintel.
        bool Step(ref Vector3 feet,Vector3 delta,float height)
        {
            if(height<=0) return false;
            // A low overhead limits the lift, not the entire stride. Sweep
            // the full capsule at that clearance before accepting the step.
            if(Sweep(feet,Up,height,out var ceiling))
            {
                height=ceiling.distance-Skin;
                if(height<=Skin) return false;
            }
            var high=feet+Up*height;
            if(Sweep(high,delta.normalized,delta.magnitude,out _)) return false;
            high+=delta;
            if(!Sweep(high,-Up,height+.025f,out var support)) return false;
            feet=high-Up*Mathf.Max(0,support.distance-Skin);
            return true;
        }

        bool Supported(Vector3 feet,in RaycastHit hit,float stepHeight)
        {
            if(WalkableFace(hit)) return true;
            // Across the convex sill the capsule still touches the upper edge
            // while its centre is over the next tread. A sphere tangent to a
            // slope stands radius / cos(angle) above the centreline contact.
            float clearance=Radius*(1/StairLimit-1)+Skin;
            if(stepHeight<=0 || Vector3.Dot(hit.normal,Up)<=0 || !Physics.Raycast(feet+Up*Skin,-Up,out var tread,
                Mathf.Max(stepHeight,clearance)+Skin,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !WalkableFace(tread)) return false;
            float gap=Radius*(1/Vector3.Dot(tread.normal,Up)-1)+Skin;
            return tread.distance<=Mathf.Max(stepHeight,gap)+Skin;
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
                bool slope=stepHeight>0 && WalkableFace(wall);
                if(!slope && Step(ref feet,step,stepHeight)) break;
                float free=Mathf.Max(0,wall.distance-Skin);
                feet+=direction*free;
                if(slope)
                {
                    // Lift along gravity without deflecting the walker sideways
                    // across a banked ramp. Keep speed along the walking surface.
                    var tangent=direction-Up*(Vector3.Dot(direction,wall.normal)/Vector3.Dot(Up,wall.normal));
                    step=tangent.normalized*(length-free);
                }
                else
                {
                    flags|=CollisionFlags.Sides;
                    step=Vector3.ProjectOnPlane(direction*(length-free),wall.normal);
                }
            }
            bool falling=rise<=0;
            var vertical=falling ? -Up : Up;
            float dy=Mathf.Abs(rise);
            // A centre ray can miss the tread beneath the rounded capsule on
            // a steep descent. Snap only grounded steps to reachable support.
            if(Sweep(feet,vertical,falling ? Mathf.Max(stepHeight,dy) : dy,out var hit))
            {
                float contact=Mathf.Max(0,hit.distance-Skin);
                if(!falling) flags|=CollisionFlags.Above;
                else if(Supported(feet+vertical*contact,hit,stepHeight)) flags|=CollisionFlags.Below;
                dy=(flags&CollisionFlags.Below)!=0 ? contact : Mathf.Min(contact,dy);
            }
            body.position=feet+vertical*dy;
            return flags;
        }
    }
}
