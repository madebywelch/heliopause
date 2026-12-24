using UnityEngine;

namespace Heliopause
{
    // The cabin is the local reference frame. Obstacles travel in the opposite direction.
    public sealed class ProximityFlight
    {
        public bool Active { get; private set; }
        public bool Returning { get; private set; }
        public Vector3 Position { get; private set; }
        public Vector3 Velocity { get; private set; }
        readonly RaycastHit[] hits = new RaycastHit[24];
        readonly Vector4[] hull =
        {
            new(0,.7f,6.22f,.98f), new(0,1.54f,4.52f,1.16f),
            new(-.94f,.85f,5.61f,1.02f), new(.94f,.85f,5.61f,1.02f),
            new(0,1.12f,3.7f,1.89f), new(0,1.12f,1.53f,1.97f),
            new(0,1.12f,-.76f,1.97f), new(0,1.12f,-3.31f,2),
            new(0,1.12f,-5.47f,1.92f), new(0,1.12f,-6.7f,1.63f)
        };
        float nextImpact;
        Vector3 departure;
        float returnTime;

        public void Toggle()
        {
            if (Returning) return;
            if (!Active) { Active=true; return; }
            Returning=true;
            returnTime=0;
            departure=Position;
        }

        public void Tick(Vector3 thrust, Vector3 wind, HullDamage damage, float dt, float throttle)
        {
            if (!Active || dt<=0) return;
            if (Returning)
            {
                // Rise clear before the horizontal leg so the route home never cuts through a stack.
                returnTime+=dt;
                float t=returnTime;
                var peak = new Vector3(departure.x,14,departure.z);
                Vector3 next = t<2 ? Vector3.Lerp(departure,peak,Mathf.SmoothStep(0,1,t*.5f)) :
                    t<5 ? Vector3.Lerp(peak,Vector3.up*14,Mathf.SmoothStep(0,1,(t-2)/3)) :
                    Vector3.up*Mathf.SmoothStep(14,0,(t-5)/3);
                Velocity=(next-Position)/dt;
                Position=next;
                if (t>=8)
                {
                    Velocity=Position=Vector3.zero;
                    Active=Returning=false;
                }
                return;
            }

            if (throttle<.2f)
            {
                damage.Strike(new Vector3(0,-.32f,4.32f),Vector3.up,Mathf.Max(3,Mathf.Sqrt(19.62f*Position.y)));
                Toggle();
                return;
            }
            var v=Velocity;
            bool rising=Position.y<2.75f;
            var relative = wind-v;
            var drag=relative*relative.magnitude*.019f;
            var target = Vector3.ClampMagnitude(thrust,1)*(16*throttle);
            if (rising) target=new Vector3(0,3.8f,0);
            v+=(2.6f*(target-v)+drag)*Mathf.Min(dt,.15f);
            if (Position.y<=3 && v.y<0) v.y=0;
            if (Position.y>=12 && v.y>0) v.y=0;
            var movement=v*dt;
            if (movement.sqrMagnitude>.0000001f && !rising)
            {
                float nearest=movement.magnitude;
                var direction=movement.normalized;
                RaycastHit contact=default;
                foreach (Vector4 bubble in hull)
                {
                    int count=Physics.SphereCastNonAlloc((Vector3)bubble,bubble.w,direction,hits,nearest+.035f);
                    for (int i=0;i<count;i++)
                    {
                        var hit=hits[i];
                        if (!(hit.collider is MeshCollider) || hit.distance<.00001f || hit.distance>=nearest+.035f) continue;
                        nearest=Mathf.Max(0,hit.distance-.035f);
                        contact=hit;
                    }
                }
                if (contact.collider)
                {
                    float speed=-Vector3.Dot(v,contact.normal);
                    if (Time.time>nextImpact && speed>2)
                    {
                        damage.Strike(contact.point-direction*nearest,contact.normal,speed);
                        nextImpact=Time.time+.42f;
                    }
                    movement=nearest*direction;
                    v+=contact.normal*Mathf.Max(0,1.32f*speed);
                }
            }
            Vector3 p=Position+movement;
            p.x=Mathf.Clamp(p.x,-23,20);
            p.z=Mathf.Clamp(p.z,-19,27);
            p.y=Mathf.Clamp(p.y,0,12);
            Position=p;
            Velocity=v;
            if (damage.Integrity<60 || !damage.CanSeal) Toggle();
        }
    }
}
