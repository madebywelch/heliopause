using UnityEngine;

namespace Heliopause
{
    // Past the point where its wheels can hold it a vehicle is a loose body.
    // It falls, slides and rolls over whatever it meets until it lies still,
    // on its wheels or not. The driver stays strapped in.
    public abstract partial class Vehicle
    {
        // The rollover is under way, or has ended somewhere other than on the
        // wheels. Root is then the frame itself and not a plane on the ground.
        bool loose;
        internal bool Loose
        {
            get => loose;
            private set
            {
                loose=value;
                if(!value && caged) Bulk(false);
            }
        }
        internal bool Resting => Loose && still>.5f;
        Vector3 velocity,spin;
        float still,upright,heaving,helped,dug;
        bool adrift; // Rolled over where no dry ground is near.
        Vector3 lay; // Which way the ground under the wheels faces.
        Vector3[] corners;
        // A point of the frame and the plane that stops it. Round is how far the
        // frame reaches beyond the point. Only a wheel on the ground may roll.
        struct Touch
        {
            internal Vector3 Local,At,Normal;
            internal float Round;
            internal bool Wheel,Person;
        }
        readonly System.Collections.Generic.List<Touch> beds=new();
        // A wheel stands on ground this close to it. At rest the contact breathes
        // by a few millimetres either side of zero.
        const float Slice=.004f, Skin=.05f, Bearing=.02f;

        // Hull corners, the four masts and the hubs, in that order.
        void Shape()
        {
            if(corners!=null) return;
            var hull=Spec.Shape;
            float x=.5f*hull.Size.x-.18f, z=.5f*hull.Size.z-Skin, low=hull.Center.y-.5f*hull.Size.y+.12f, high=hull.Center.y+.5f*hull.Size.y-Skin;
            corners=new Vector3[12+Spec.Wheels.Length];
            int n=0;
            foreach(float sx in new[]{-x,x}) foreach(float sz in new[]{-z,z}) foreach(float y in new[]{low,high}) corners[n++]=new(sx,y,sz);
            foreach(var mast in hull.Masts) corners[n++]=mast;
            foreach(var w in Spec.Wheels) corners[n++]=new(w.X,w.Radius,w.Z);
        }

        // Take over from the springs with the attitude and motion they had.
        void Overturn()
        {
            Shape();
            var springs=Frame.Springs;
            var body=Frame.Body;
            Frame.Pose();
            spin=Root.forward*springs.rollRate-Root.right*springs.pitchRate;
            var at=body.TransformPoint(0,springs.height,springs.balance);
            velocity=Root.forward*speed+skid+Root.up*springs.heaveRate+Vector3.Cross(spin,at-body.position);
            Root.SetPositionAndRotation(body.position,body.rotation);
            Loose=true;
            still=upright=heaving=helped=dug=0;
            Throttle=0;
            adrift=false;
        }

        // By hand, from outside. One heave always ends with it on its wheels. If
        // the lift does not turn it over, it is walked to where it can stand.
        internal bool Heave()
        {
            if(!Resting || Riding) return false;
            heaving=3.2f;
            helped=4.8f;
            still=dug=0;
            return true;
        }

        void Tumble(float dt)
        {
            var springs=Frame.Springs;
            springs.Hang();
            speed=0;
            skid=Vector3.zero;
            if(!(dt>0)) return;
            float gravity=Weight(out var vertical), mass=Mass;
            bool aboard=Caged;
            if(aboard && Resting && Slipped(vertical)) still=0;
            if(Resting && helped<=0) return;
            Shape();
            Physics.SyncTransforms();
            if(aboard) { ObserveCrew(); bedded=vertical; }
            var centre=new Vector3(0,springs.height,springs.balance);
            var inertia=new Vector3(springs.pitchInertia,.8f*springs.pitchInertia+.3f*springs.rollInertia,springs.rollInertia+.02f*mass);
            dt=Mathf.Min(dt,.1f);
            int slices=Mathf.CeilToInt(dt/Slice);
            float h=dt/slices;
            // Whatever drags through the ground digs in. Without that a long steep
            // hill would keep it rolling like a barrel to the very foot. After
            // ten seconds of it the ground wins quickly.
            dug=Mathf.Min(16,dug+dt);
            float rough=.62f+.025f*dug, bog=Mathf.Max(0,dug-10), mire=.5f+1.2f*bog*bog;
            float hardest=0;
            for(int k=0;k<slices;k++)
            {
                if(aboard) FeelHold();
                else if(k%2==0) Feel(vertical);
                var rotation=Root.rotation;
                var com=Root.position+rotation*centre;
                Vector3 Turn(Vector3 torque)
                {
                    var t=Quaternion.Inverse(rotation)*torque;
                    return rotation*new Vector3(t.x/inertia.x,t.y/inertia.y,t.z/inertia.z);
                }
                velocity-=vertical*(gravity*h);
                // Upright for the ground it is on. A hillside is no reason to call it rolled over.
                float stands=Vector3.Dot(rotation*Vector3.up,lay);
                if(heaving>0)
                {
                    heaving-=h;
                    // Lift the low side until the weight does the rest.
                    float way=Vector3.Dot(rotation*Vector3.right,vertical)>=0?-1:1;
                    var axis=rotation*Vector3.forward;
                    if(stands<.70f && Vector3.Dot(spin,axis)*way<.9f) spin+=Turn(axis*(way*mass*gravity*1.25f*h));
                    if(stands>.95f) heaving=0;
                }
                int touching=0,wheels=0;
                bool leaning=false;
                for(int pass=0;pass<5;pass++)
                    for(int i=0;i<beds.Count;i++)
                    {
                        var bed=beds[i];
                        bool wheel=bed.Wheel;
                        float round=bed.Round;
                        var arm=rotation*bed.Local+Root.position-com;
                        var n=bed.Normal;
                        float deep=round-Vector3.Dot(com+arm-bed.At,n);
                        if(pass==0 && wheel && deep>-Bearing) wheels++;
                        if(deep<0) continue;
                        if(pass==0) touching++;
                        leaning|=bed.Person;
                        arm-=n*(round-Mathf.Min(deep,.02f));
                        var slide=velocity+Vector3.Cross(spin,arm);
                        float closing=-Vector3.Dot(slide,n);
                        hardest=Mathf.Max(hardest,closing);
                        // Push out of the ground gently. A little of a hard knock comes back.
                        float want=closing+Mathf.Min(1.2f,.12f*Mathf.Max(0,deep-.004f)/h)+(pass==0 && closing>.8f?.18f*closing:0);
                        if(want<=0) continue;
                        float Give(Vector3 d) => 1/mass+Vector3.Dot(Vector3.Cross(Turn(Vector3.Cross(arm,d)),arm),d);
                        float push=want/Give(n);
                        velocity+=n*(push/mass);
                        spin+=Turn(Vector3.Cross(arm,n*push));
                        slide=velocity+Vector3.Cross(spin,arm);
                        slide-=n*Vector3.Dot(slide,n);
                        // A wheel rolls along its own heading and drags across it.
                        if(wheel && stands>.5f) slide-=rotation*Vector3.forward*(.9f*Vector3.Dot(slide,rotation*Vector3.forward));
                        float fast=slide.magnitude;
                        if(fast<.0001f) continue;
                        var along=slide/fast;
                        float rub=Mathf.Min(fast/Give(along),(rough*push)+(pass==0?rough*mass*gravity*h/Mathf.Max(1,touching):0));
                        velocity-=along*(rub/mass);
                        spin-=Turn(Vector3.Cross(arm,along*rub));
                    }
                spin=Vector3.ClampMagnitude(spin,9);
                if(touching>0) spin*=Mathf.Exp(-mire*h);
                com+=velocity*h;
                float rate=spin.magnitude;
                if(rate>1e-5f) rotation=(Quaternion.AngleAxis(rate*h*Mathf.Rad2Deg,spin/rate)*rotation).normalized;
                Root.SetPositionAndRotation(com-rotation*centre,rotation);
                // On a few hard points it may rock for ever without going anywhere,
                // and on a steep bank creep. Nobody waits for that in the seat.
                bool calm=touching>1 && velocity.sqrMagnitude<.0036f && spin.sqrMagnitude<.0049f,
                    idle=touching>0 && velocity.sqrMagnitude<.09f && spin.sqrMagnitude<.16f;
                // Nor does it come to rest on somebody, who will walk away.
                still=leaning?0:calm?still+h:idle?still+.15f*h:0;
                // Rolling away down a hill on its wheels is driving, not falling.
                upright=wheels>=3 && stands>.8f && spin.sqrMagnitude<.5f && Mathf.Abs(Vector3.Dot(velocity,lay))<.5f?upright+h:0;
                bool settled=still>.5f && heaving<=0;
                if((upright>.10f || settled && stands>.8f) && Recover(vertical)) return;
                // On its wheels, but too close to a wall to drive off.
                if(aboard && settled && stands>.95f && StandAboard()) return;
                if(helped<=0) continue;
                helped-=h;
                if(!settled && helped>0) continue;
                helped=0;
                if(Stand(vertical)) return;
            }
            Impact=Mathf.Max(Impact,hardest);
            // The sea throws back what rolls into it. Too far out it lies on the
            // bed until somebody heaves it over.
            if(!aboard && !Aloft && !adrift && Above(Root.TransformPoint(0,.5f,0))<0) adrift=!Stand(vertical);
        }

        // One plane under every corner, the nearest solid along gravity.
        void Feel(Vector3 vertical)
        {
            lay=Vector3.zero;
            beds.Clear();
            for(int i=0;i<corners.Length;i++)
            {
                var p=Root.TransformPoint(corners[i]);
                const float over=.9f;
                int n=Physics.RaycastNonAlloc(p+vertical*over,-vertical,hits,over+4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                float nearest=float.PositiveInfinity;
                var normal=vertical;
                var at=Vector3.zero;
                for(int k=0;k<n;k++)
                {
                    var c=hits[k].collider;
                    if(hits[k].distance>=nearest || c==chassis || c.transform==game.transform) continue;
                    nearest=hits[k].distance;
                    (at,normal)=(hits[k].point,hits[k].normal);
                }
                bool wheel=i>=12;
                if(!float.IsInfinity(nearest)) beds.Add(new Touch { Local=corners[i], At=at, Normal=normal, Round=wheel?Spec.Wheels[i-12].Radius:Skin, Wheel=wheel });
                if(wheel) lay+=normal;
            }
            lay.Normalize();
        }

        // The nearest place that takes all four wheels, clear of rocks, trunks
        // and the ship. Its nose stays the way it lay. Where the whole hillside
        // is steep it is turned to look down the slope, which it can stand on.
        bool Stand(Vector3 vertical)
        {
            if(Caged) return StandAboard();
            var ahead=Vector3.ProjectOnPlane(Root.forward,vertical);
            if(ahead.sqrMagnitude<.01f) ahead=Vector3.ProjectOnPlane(Root.up,vertical);
            var down=Vector3.ProjectOnPlane(lay,vertical);
            return Near(ahead,.86f,lay) || Near(ahead,.86f,vertical) || down.sqrMagnitude>.01f && Near(down,.68f,lay);

            bool Near(Vector3 nose,float level,Vector3 over)
            {
                var from=Root.position;
                var yaw=Quaternion.FromToRotation(vertical,over)*Quaternion.LookRotation(nose,vertical);
                for(int ring=0;ring<=40;ring++)
                    for(int k=0,n=Mathf.Max(1,4*ring);k<n;k++)
                        if(Park(from+yaw*Quaternion.Euler(0,360f*k/n,0)*new Vector3(0,0,.5f*ring),yaw,vertical,12,level)) return true;
                return false;
            }
        }

        // Back on its wheels. Hand the motion over to the plane under them.
        bool Recover(Vector3 vertical)
        {
            Vector3 p=Root.position,over=Root.up,ahead=Root.forward;
            var flat=Vector3.ProjectOnPlane(ahead,vertical);
            var old=Root.rotation;
            contact.Reset();
            // A wheel looks for the ground a hand above and below this plane, so it has to lie on the hill.
            var level=Quaternion.FromToRotation(vertical,lay)*Quaternion.LookRotation(flat,vertical);
            if(!SeatWheels(p,level,Slice,out var seat,out var rotation) || Obstructed(seat,rotation,out _)) return false;
            // In the hold nothing carries its last speed on, and its wheels are wider than what it drives with.
            if(Caged && (velocity.sqrMagnitude>.25f || !Hold.Holds(Spec,seat,rotation) || Obstacle(seat,rotation,out _,Vector3.zero,parked:true))) return false;
            Loose=false;
            Root.SetPositionAndRotation(seat,rotation);
            contact.Commit();
            speed=Vector3.Dot(velocity,Root.forward);
            skid=Vector3.ProjectOnPlane(velocity-Root.forward*speed,Root.up);
            float gravity=Weight(out _);
            var springs=Frame.Springs;
            springs.Forget();
            Frame.Suspend(vertical,gravity,Toe,contact.Bed,Slice,Ramp);
            var tilt=Quaternion.Inverse(rotation)*old;
            Vector3 nose=tilt*Vector3.forward,wing=tilt*Vector3.right;
            springs.Land(Mathf.Clamp(Vector3.Dot(p-seat,Root.up),-.1f,.2f),nose.y,wing.y,Vector3.Dot(velocity,Root.up));
            return true;
        }

        // Where a driver can climb out of a frame that is not on its wheels.
        (Vector3,Vector3,Vector3) Lie(Vector3 up)
        {
            var ahead=Vector3.ProjectOnPlane(Root.forward,up);
            ahead=ahead.sqrMagnitude>.01f?ahead.normalized:Vector3.ProjectOnPlane(Root.up,up).normalized;
            var at=Root.TransformPoint(0,.5f,0);
            if(Physics.Raycast(at+up,-up,out var hit,4,1<<0,QueryTriggerInteraction.Ignore)) at=hit.point;
            return (at,ahead,Vector3.Cross(up,ahead));
        }
    }
}
