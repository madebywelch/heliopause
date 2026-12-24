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

        double loadStart,lastLoaded=double.NegativeInfinity;

        void OnDisable() => lastLoaded=double.NegativeInfinity;

        public void Strike(Vector3 normal,float closing)
        {
            if(!shape || !shape.enabled || !float.IsFinite(closing) || closing<=0) return;
            // A gentle side brush is harmless, but a slender crown cannot
            // support the ship indefinitely. The forest parent follows local up.
            bool bearing=Vector3.Dot(normal,transform.parent.up)>.55f;
            if(closing<=6)
            {
                if(!bearing) return;
                double now=Time.timeAsDouble;
                if(now-lastLoaded>.10+Time.deltaTime) loadStart=now;
                lastLoaded=now;
                if(now-loadStart<.45) return;
            }
            field.Fell(this,bearing ? -transform.position : normal);
        }
    }
}
