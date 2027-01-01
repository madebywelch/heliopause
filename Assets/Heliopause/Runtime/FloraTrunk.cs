using UnityEngine;

namespace Heliopause
{
    // Only nearby woody stems enter PhysX. Leaves and flowers bend under the
    // hull and its exhaust without producing a second, invisible collision.
    [RequireComponent(typeof(MeshCollider))]
    public sealed class FloraTrunk : MonoBehaviour
    {
        internal MeshCollider shape;
        // Pooled with the log, but a sibling so the fall cannot move the roots.
        internal FloraTrunk stump;
        internal FloraField field;
        internal int x,z,line;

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
        float lastGust,windLoad;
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
            windLoad=0;
        }

        // Torque increases with the square of horizontal speed. A brief
        // gust flexes the stem, sustained overload tears the root free.
        internal void Gust(Vector3 wind,float strength,float seconds,float dt)
        {
            wind.y=0;
            float scale=transform.localScale.y;
            float limit=Mathf.Lerp(36,56,Mathf.InverseLerp(.58f,1.45f,scale));
            if(seconds<lastGust || seconds-lastGust>dt+.25f) windLoad=0;
            lastGust=seconds;
            float load=wind.sqrMagnitude/(limit*limit);
            windLoad=Mathf.Max(0,windLoad+dt*(strength>.35f?load-1:-1));
            if(strength<.12f || load<.1f) return;
            var direction=wind.normalized;
            if(windLoad>=1.45f && !field.OnlyHullFellsTrees)
            {
                field.Fell(this,direction,Mathf.Clamp(wind.magnitude*.10f,6.1f,14),
                    .78f*scale*shape.sharedMesh.bounds.size.y);
                return;
            }
            double now=Time.timeAsDouble;
            initialBend=Lean(now);
            bend=Vector3.Cross(Vector3.up,direction)*Mathf.Min(12,3*load);
            lastBrush=now;
        }

        // A sapling goes over in front of a vehicle that can bring enough force
        // to bear. Anything stouter holds, and the bumper meets the collider.
        internal bool GiveWay(Vector3 motion,float kilograms,out float work)
        {
            work=0;
            float pace=motion.magnitude;
            if(!shape || !shape.enabled || !field || field.OnlyHullFellsTrees || !transform.parent || !(pace>.2f)) return false;
            float hold=field.Hold(this);
            if(hold>FloraBody.Push(kilograms,Orbit.GravityAt(field.game.Altitude),pace)) return false;
            var way=transform.parent.InverseTransformDirection(motion);
            way.y=0;
            field.Fell(this,way.normalized,pace,.45f);
            work=670*hold;
            return !shape.enabled;
        }

        public bool Strike(Vector3 normal,float closing) =>
            Strike(normal,closing,transform.position+transform.up*(3*transform.localScale.y),-normal*closing);

        internal bool Strike(Vector3 normal,float closing,Vector3 point,Vector3 motion)
        {
            if(!shape || !shape.enabled || !field || !float.IsFinite(closing) || closing<=0) return false;
            var parent=transform.parent;
            if(!parent) return false;
            bool bearing=Vector3.Dot(normal,parent.up)>.55f;
            if(closing<=6)
            {
                double now=Time.timeAsDouble;
                if(now-lastLoaded>.10+Time.deltaTime) loadStart=now;
                lastLoaded=now;
                if(!bearing)
                {
                    initialBend=Lean(now);
                    var brush=parent.InverseTransformDirection(-normal);
                    bend=Vector3.Cross(Vector3.up,brush)*(1.4f*closing);
                    lastBrush=now;
                    // Nor does a stem hold a ship that leans on it with all her weight.
                    // One did, and she hung beside it and never came down.
                    if(now-loadStart<.9) return false;
                }
                // A slender crown cannot support sustained landing loads.
                else if(now-loadStart<.45) return false;
            }
            var push=parent.InverseTransformDirection(bearing ? transform.position : -normal);
            var slide=parent.InverseTransformDirection(motion);
            push.y=slide.y=0;
            var direction=push.normalized+Vector3.ClampMagnitude(slide/Mathf.Max(1,closing),1)*.35f;
            // The convex bow parts loose timber towards the struck cheek.
            // Carry that transverse impulse into the entire stem and crown.
            if(!bearing && motion.z>closing*.65f && point.z>4 && Mathf.Abs(point.x)<2.5f)
            {
                var side=parent.InverseTransformDirection(Vector3.right);
                side.y=0;
                float sign=Mathf.Sign(transform.position.x);
                direction+=side*(sign*Mathf.Max(0,1.1f-sign*Vector3.Dot(side,direction)));
            }
            if(direction.sqrMagnitude<.001f) direction=Vector3.forward;
            float lever=Vector3.Dot(point-transform.position,transform.up);
            field.Fell(this,direction.normalized,closing,lever);
            if(!shape.enabled) field.ShedClump(this);
            // A settled log is already in the field's fallen set. It still
            // blocks the hull and must not be counted as a second fracture.
            return !shape.enabled;
        }
    }

    // A released trunk rotates as a rod under gravity while the torn root
    // slides to a stop. Store motion in the planet frame so the same specimen
    // survives a floating-origin change, a pooled collider or an unloaded cell.
    sealed class TreeFall
    {
        internal readonly Vector3 axis,displacement;
        public float Scale;
        public Vector3 Displacement => displacement;
        internal readonly Quaternion initial;
        internal readonly float limit,gravity,slideTime,spin;
        internal double FellAt;
        internal bool CrackPending;
        double start;
        float elapsed,angle,speed;

        public TreeFall(Vector3 axis,Quaternion initial,float limit,Vector3 displacement,
            float slideTime,float spin,float acceleration)
        {
            this.axis=axis;
            this.initial=initial;
            this.limit=limit;
            this.displacement=displacement;
            this.slideTime=slideTime;
            speed=this.spin=spin;
            gravity=acceleration;
        }

        internal void Start(double age=0) => start=Time.timeAsDouble-System.Math.Max(0,age);

        public bool Pose(ref Vector3 root,ref Quaternion turn)
        {
            float age=(float)(Time.timeAsDouble-start);
            // Bound catch-up on a return trip. The clock is shared by all
            // camera passes, so drawing the same frame cannot advance the fall.
            if(age>=4.5f) { angle=limit; speed=0; }
            while(elapsed<age && speed!=0)
            {
                float dt=Mathf.Min(1f/90,age-elapsed);
                speed+=gravity*Mathf.Sin(angle)*dt;
                angle+=speed*dt;
                elapsed+=dt;
                if(angle>=limit)
                {
                    angle=limit;
                    // A yielding crown absorbs almost all of the impact.
                    // Limit rebound by gravity so it cannot spring upright.
                    float rebound=Mathf.Min(.11f*speed,.22f*gravity*Mathf.Sin(limit));
                    speed=rebound>.045f && speed>.65f ? -rebound : 0;
                }
            }
            float t=Mathf.Clamp01(age/slideTime);
            root+=displacement*(t*(2-t));
            turn=Quaternion.AngleAxis(angle*Mathf.Rad2Deg,axis)*initial;
            return speed!=0 || t<1;
        }
    }
}
