using UnityEngine;

namespace Heliopause
{
    public abstract partial class Vehicle
    {
        readonly Contact contact;
        float Mass => Kilograms+(Riding?Spec.RiderKg:0)+FreightKg;

        // Four wheels on uneven ground, and what each one can hold. Three
        // points make a plane and four rarely do, so the frame follows the
        // wheels that carry it and the fourth hangs. A kind without a Tread
        // sheet never comes here.
        sealed class Contact
        {
            readonly VehicleSpec spec;
            readonly int count;
            readonly float[] ground,fall,caps;
            readonly float[] level,drop;
            Vector4 next;
            bool fresh=true;

            // The ground under each wheel, measured off the plane of the frame.
            internal Vector4 Bed { get; private set; }
            internal bool Seated { get; private set; }=true;

            internal Contact(VehicleSpec spec)
            {
                this.spec=spec;
                count=spec.Wheels.Length;
                (ground,fall,caps,level,drop)=(new float[count],new float[count],new float[count],new float[count],new float[count]);
            }

            internal void Reset()
            {
                fresh=Seated=true;
                Bed=default;
                System.Array.Clear(fall,0,count);
                System.Array.Clear(caps,0,count);
            }

            // The frame may drop no faster than gravity and the pull of the
            // hubs allow, so a narrow ditch passes under a quick wheel.
            internal bool Seat(Vehicle v,Vector3 p,Quaternion yaw,Vector3 up,float step,out Vector3 seat,out Quaternion rotation,float look)
            {
                seat=default;
                rotation=default;
                var tread=spec.Tread;
                float weight=v.Weight(out _), cling=weight+(v.Frame.Springs.Free?0:tread.Cling);
                Vector3 origin=v.Root.position, over=v.Root.up;
                float lean=Mathf.Max(LeastSupport,Vector3.Dot(over,up));
                int missing=0;
                float Low(int i,float pull) => Mathf.Max(ground[i],drop[i]-(fall[i]+pull*step)*step);
                for(int i=0;i<count;i++)
                {
                    var q=p+yaw*new Vector3(spec.Wheels[i].X,0,spec.Wheels[i].Z);
                    if(v.Support(q,up,look,out var at,out bool steep,true,tread.Drop))
                    {
                        ground[i]=Vector3.Dot(at-q,up);
                        if(steep) missing++;
                    }
                    else
                    {
                        // A wheel can hang over a hole. Against a rock face it
                        // must keep its last support until the vehicle can move.
                        if(steep) return false;
                        ground[i]=-look-tread.Drop;
                        missing++;
                    }
                    // The old plane carried on to the new place.
                    drop[i]=Vector3.Dot(over,origin-q)/lean;
                    level[i]=fresh?ground[i]:Low(i,cling);
                }
                if(missing>1) return false;
                float warp=(level[0]-level[1]-level[2]+level[3])*.25f;
                if(Mathf.Abs(warp)>tread.Flex)
                {
                    // It stands on the high diagonal and rocks to whichever
                    // side the weight is on, no faster than the weight can turn it.
                    int low=warp>0?1:0, far=3-low;
                    float x=spec.Track*.5f, z=spec.HalfBase, span=Mathf.Sqrt(x*x+z*z), reach=2*x*z/span;
                    var springs=v.Frame.Springs;
                    float across=-springs.height*springs.Lateral/Mathf.Max(.1f,weight), along=springs.balance-springs.height*springs.Along/Mathf.Max(.1f,weight);
                    float arm=((warp>0?across:-across)*z+along*x)/span;
                    float inertia=(springs.rollInertia*z*z+springs.pitchInertia*x*x)/(span*span)+springs.mass*arm*arm;
                    if(arm<0) (low,far)=(far,low);
                    if(!fresh) level[low]=Low(low,Mathf.Min(cling,springs.mass*weight*Mathf.Abs(arm)*reach/inertia));
                    warp=(level[0]-level[1]-level[2]+level[3])*.25f;
                    level[far]+=4*Mathf.Max(0,Mathf.Abs(warp)-tread.Flex);
                }
                Vector3 At(float a,float b,Vector3 to) => p+yaw*to+up*((a+b)*.5f);
                var fore=Vector3.forward*spec.HalfBase;
                var wing=Vector3.right*(spec.Track*.5f);
                var left=At(level[0],level[2],-wing);
                var right=At(level[1],level[3],wing);
                if(!v.Plane(At(level[0],level[1],fore),At(level[2],level[3],-fore),right-left,up,out seat,out rotation)) return false;
                var normal=rotation*Vector3.up;
                for(int i=0;i<count;i++)
                {
                    var q=p+yaw*new Vector3(spec.Wheels[i].X,0,spec.Wheels[i].Z)+up*ground[i];
                    next[i]=Vector3.Dot(normal,q-seat);
                    // Read the speed of the fall back off the plane that came out.
                    level[i]=Vector3.Dot(normal,seat-q)/Vector3.Dot(normal,up)+ground[i];
                }
                return true;
            }

            // The step was clear of obstacles and the frame has moved there.
            internal void Commit()
            {
                if(!spec.Slides) return;
                Bed=next;
                Seated=true;
                int hanging=0;
                for(int i=0;i<count;i++)
                {
                    bool aloft=!fresh && level[i]>ground[i]+.004f;
                    float rate=aloft?Mathf.Max(0,(drop[i]-level[i])/Mathf.Max(.0005f,stride)):0;
                    fall[i]=rate;
                    Seated&=rate<.01f;
                    if(next[i]<-.03f) hanging++;
                }
                Seated&=hanging<2;
                fresh=false;
            }

            float stride;

            // Cleats dug into the ground hold more than the weight alone. The
            // sum is still a limit, and a wheel in the air adds nothing to it.
            float Hold(VehicleSprings springs,float step)
            {
                float sum=0,ease=1-Mathf.Exp(-step/.1f);
                for(int i=0;i<count;i++)
                {
                    float load=springs[i].Load, cap=spec.Tread.Friction*load+spec.Tread.Bite*Mathf.InverseLerp(0,45,load);
                    caps[i]=fresh?cap:caps[i]+(cap-caps[i])*ease;
                    sum+=caps[i];
                }
                return sum;
            }

            internal bool Holds(Vehicle v,float gravity,Vector3 vertical)
            {
                if(!spec.Slides) return true;
                float square=Vector3.Dot(vertical,v.Root.up), slope=gravity*Mathf.Sqrt(Mathf.Max(0,1-square*square));
                return v.Mass*slope<=Hold(v.Frame.Springs,1);
            }

            // Limit what was asked of the tyres to what they can hold, drive
            // and brake first, and let the rest of a corner go wide.
            internal void Hold(Vehicle v,float was,float grade,float gravity,Vector3 vertical,bool braking,float step,ref float angle,ref float distance)
            {
                stride=step;
                var root=v.Root;
                float mass=v.Mass, hold=Hold(v.Frame.Springs,step);
                float ask=v.speed-was-grade*step, force=Mathf.Abs(ask)*mass/step, got=Mathf.Min(force,hold);
                if(!braking && ask*v.Throttle>0)
                {
                    // Each motor has its share. The differential hands on what
                    // a light wheel cannot use, short of all of it.
                    float open=0;
                    for(int i=0;i<count;i++) open+=Mathf.Min(force*spec.Wheels[i].Drive,caps[i]);
                    got=Mathf.Lerp(open,got,spec.Tread.Lock);
                }
                if(got<force) v.speed=was+grade*step+Mathf.Sign(ask)*got*step/mass;
                distance=v.speed*step;

                Vector3 ahead=root.forward,right=root.right;
                float side=Mathf.Sqrt(Mathf.Max(0,hold*hold-got*got))/mass, pull=-gravity*Vector3.Dot(vertical,right);
                float want=v.speed*angle*Mathf.Deg2Rad/step, need=want-pull;
                if(Mathf.Abs(need)<=side)
                {
                    v.skid=Vector3.MoveTowards(v.skid,Vector3.zero,(side-Mathf.Abs(need))*step);
                    return;
                }
                float have=Mathf.Sign(need)*side+pull;
                float turned=want*have>0?Mathf.Min(1,have/want):0;
                // A tyre that has let go ploughs on. Locked rear wheels swing round.
                angle*=Mathf.Lerp(turned,1,(braking?.6f:.2f)*Mathf.Clamp01(hold/mass));
                var velocity=ahead*v.speed+v.skid+right*(have*step);
                var heading=root.rotation*Quaternion.Euler(0,angle,0)*Vector3.forward;
                v.speed=Vector3.Dot(velocity,heading);
                v.skid=velocity-heading*v.speed;
                distance=v.speed*step;
            }
        }

        static readonly RaycastHit[] under=new RaycastHit[8];

        // An observer has the pose and the same ground, so the same wheels hang.
        internal static Vector4 Survey(VehicleModel model) => Survey(model,out _);

        internal static Vector4 Survey(VehicleModel model,out bool ground)
        {
            var spec=model.Spec;
            var bed=default(Vector4);
            ground=false;
            if(!spec.Slides) return bed;
            var root=model.Root;
            var up=root.up;
            const float over=.38f;
            for(int i=0;i<spec.Wheels.Length;i++)
            {
                var hub=root.TransformPoint(spec.Wheels[i].X,0,spec.Wheels[i].Z);
                float nearest=2*over+spec.Tread.Drop;
                int n=Physics.RaycastNonAlloc(hub+up*over,-up,under,nearest,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int k=0;k<n;k++)
                    if(under[k].distance<nearest && !under[k].transform.IsChildOf(root) && Vector3.Dot(under[k].normal,up)>.6f) (nearest,ground)=(under[k].distance,true);
                bed[i]=over-nearest;
            }
            return bed;
        }
    }
}
