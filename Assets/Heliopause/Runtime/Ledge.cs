using UnityEngine;

namespace Heliopause
{
    // An edge in front of a jumping pilot: the rim of his own pit, a rock, the
    // floor of his house. Edges aboard a capsized ship are found by
    // GravityMotor.Reach, since there the way up can lead round a cabinet.
    internal readonly struct Ledge
    {
        internal readonly Vector3 Lip, Stand, Out, Ahead, Up;
        internal readonly Collider Shape;
        Ledge(in RaycastHit top,Vector3 stand,Vector3 ahead,Vector3 up) => (Lip,Stand,Out,Ahead,Up,Shape)=(top.point,stand,top.normal,ahead,up,top.collider);

        const QueryTriggerInteraction Solid=QueryTriggerInteraction.Ignore;
        const int Layers=Physics.DefaultRaycastLayers;

        // Least and most are how far the edge may lie over the feet. Radius and
        // height are those of the body that has to fit onto it, crouched.
        internal static bool Find(Vector3 feet,Vector3 up,Vector3 way,float least,float most,float radius,float height,out Ledge ledge)
        {
            ledge=default;
            way=Vector3.ProjectOnPlane(way,up).normalized;
            if(way==Vector3.zero) return false;
            // No edge without a wall below it.
            if(!Physics.SphereCast(feet+up*(least+.05f),.1f,way,out var wall,radius+.42f,Layers,Solid) || Vector3.Dot(wall.normal,up)>.7f) return false;
            var square=-Vector3.ProjectOnPlane(wall.normal,up);
            if(square.sqrMagnitude>.04f && Vector3.Dot(square.normalized,way)>.5f) way=Vector3.Slerp(way,square.normalized,.6f);
            for(float ahead=wall.distance+.1f;ahead<wall.distance+.75f;ahead+=.09f)
            {
                if(!Physics.Raycast(feet+way*ahead+up*(most+.25f),-up,out var top,most+.25f-least,Layers,Solid) || Vector3.Dot(top.normal,up)<.74f) continue;
                float rise=Vector3.Dot(top.point-feet,up);
                if(rise>most || rise<least || Moves(top.collider)) continue;
                // The boots go a little behind the edge, where that is still ground.
                var lip=top.point+up*.012f;
                var stand=lip;
                if(Physics.Raycast(top.point+way*.24f+up*.35f,-up,out var behind,.6f,Layers,Solid) && Vector3.Dot(behind.normal,up)>.74f) stand=behind.point+up*.012f;
                float thin=radius-.05f;
                // Hoist hands the landing straight to the motor. Beside a wall
                // the full capsule must fit or its first sweep can miss that wall.
                bool home=top.collider.name=="Home shell";
                float fit=home?radius+GravityMotor.Skin:thin;
                bool Blocked(Vector3 p) => Physics.CheckCapsule(p+up*(fit+.2f),p+up*(height-fit),fit,Layers,Solid);
                if(Blocked(stand))
                {
                    // A post may still have room on its near edge.
                    if(!home || stand==lip || Blocked(lip)) continue;
                    stand=lip;
                }
                // Straight up in front of it, and over.
                if(Physics.SphereCast(feet+up*(height-thin),thin-.04f,up,out _,Mathf.Max(0,Vector3.Dot(stand-feet,up)),Layers,Solid)) continue;
                var over=feet+up*(Vector3.Dot(stand-feet,up)+height*.6f);
                if(Physics.Raycast(over,way,ahead+.2f,Layers,Solid)) continue;
                ledge=new Ledge(top,stand,way,up);
                return true;
            }
            return false;
        }

        internal static bool Moves(Collider shape) => shape.attachedRigidbody is Rigidbody loose && !loose.isKinematic;
    }
}
