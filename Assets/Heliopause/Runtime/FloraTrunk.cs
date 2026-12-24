using UnityEngine;

namespace Heliopause
{
    // Only nearby woody stems enter PhysX. Leaves and flowers bend under the
    // hull and its exhaust without producing a second, invisible collision.
    [RequireComponent(typeof(MeshCollider))]
    public sealed class FloraTrunk : MonoBehaviour
    {
        internal MeshCollider shape;
        internal FloraField field;
        internal int x,z;
        internal float DropRate { get; private set; }=.88f;

        // Effective moving mass as a fraction of the loaded ship. A stem
        // scales in three dimensions, even when brushed near the crown.
        internal float MassRatio
        {
            get
            {
                float size=transform.localScale.y;
                return Mathf.Clamp(.055f*size*size*size,.01f,.15f);
            }
        }

        double loadStart,lastLoaded,lastBrush;
        Vector3 initialBend,bend;

        // Bending is expressed in the forest frame. Sampling it twice for a
        // camera refresh cannot advance the motion or displace the roots.
        Vector3 Lean(double now)
        {
            float age=(float)(now-lastBrush);
            if(age>1.4f) return Vector3.zero;
            return Vector3.Lerp(initialBend,bend,1-Mathf.Exp(-14*age))*
                Mathf.Exp(-5*Mathf.Max(0,age-.12f));
        }

        internal Quaternion Flex
        {
            get
            {
                var tilt=Lean(Time.timeAsDouble);
                float angle=tilt.magnitude;
                return angle<.001f ? Quaternion.identity : Quaternion.AngleAxis(angle,tilt/angle);
            }
        }

        void OnEnable()
        {
            lastLoaded=lastBrush=double.NegativeInfinity;
            DropRate=.88f;
        }

        public bool Strike(Vector3 normal,float closing)
        {
            if(!shape || !shape.enabled || !field || !float.IsFinite(closing) || closing<=0) return false;
            var parent=transform.parent;
            if(!parent) return false;
            bool bearing=Vector3.Dot(normal,parent.up)>.55f;
            if(closing<=6)
            {
                double now=Time.timeAsDouble;
                if(!bearing)
                {
                    initialBend=Lean(now);
                    var push=parent.InverseTransformDirection(-normal);
                    bend=Vector3.Cross(Vector3.up,push)*(1.4f*closing);
                    lastBrush=now;
                    return false;
                }
                // A slender crown cannot support sustained landing loads.
                if(now-lastLoaded>.10+Time.deltaTime) loadStart=now;
                lastLoaded=now;
                if(now-loadStart<.45) return false;
            }
            DropRate=Mathf.Clamp(.34f*closing,.88f,9);
            field.Fell(this,bearing ? -transform.position : normal);
            // A settled log is already in the field's fallen set. It still
            // blocks the hull and must not be counted as a second fracture.
            return !shape.enabled;
        }
    }
}
