using UnityEngine;

namespace Heliopause
{
    public abstract partial class Vehicle
    {
        ChaseView chase;
        WheelDust dust;

        // The view from outside while driving. See ChaseView.
        internal void PlaceBehind(Transform eyes,float fov,float aspect,float near,float dt)
        {
            bool fresh=chase==null || mountedFrame==Time.frameCount;
            chase??=new ChaseView(this);
            Weight(out var up);
            var head=Loose ? Root.TransformPoint(Spec.Shape.Center)+up : Root.TransformPoint(0,Spec.Shape.Head,0);
            chase.Follow(game,eyes,head,up,fresh,fov,aspect,near,dt);
            if(fresh) Seat(); // The helmet is on in the very first picture.
        }

        internal Transform Helmet => rider?.Head ?? Frame.Body;
        void Seat()
        {
            rider?.Wear(game.Suits,game.Outfit);
            rider?.Show(Frame.Fork,1,Beheld,Beheld?TrikeRider.Lean(Spec,speed,steer):0);
        }

        // The next change to this view starts right behind the seat again.
        internal void LeaveView() => chase=null;
        internal void LookAround(Vector2 look) => chase?.Look(look);
        // Close enough to touch the helmet nobody wants to look at it from within.
        internal bool Beheld => game.Behind && chase?.Distance>.75f;

        // What the dash says about the way, for the small display of this view.
        internal string Way
        {
            get
            {
                if(lifePage) return Scope.Count==1?"1 contact":$"{Scope.Count} contacts";
                var target=Shown switch { Goal.Job=>delivery.Value, Goal.Place=>place.Value, _=>ReturnPoint };
                float away=Vector3.ProjectOnPlane(target-Root.position,GravityUp).magnitude;
                string name=Shown==Goal.Job?"Job":Shown==Goal.Ramp?"Ramp":game.Map.ShortName(OceanWorld.World,10);
                return away>=1000?$"{name}   {away*.001f:0.0} km":$"{name}   {away:0} m";
            }
        }
    }

    // A camera on a soft arm behind a vehicle. It keeps the horizon level,
    // swings after the turns and never passes through anything solid.
    internal sealed class ChaseView
    {
        const float Snug=1.75f; // Behind the shoulder, where there is no room for more.
        static readonly RaycastHit[] hits=new RaycastHit[32];
        readonly Vehicle ride;
        Vector3 up, ahead, last;
        float turning, slope, sink, climb, lead, narrow, narrowing, reach, reaching, wet, wetting;
        float swing, tilt, swinging, tilting, still, tide;
        bool dived;
        internal float Distance { get; private set; }

        internal ChaseView(Vehicle ride) => this.ride=ride;

        internal void Look(Vector2 look)
        {
            if(look.sqrMagnitude<1e-5f) return;
            swing=Mathf.Repeat(swing+look.x+180,360)-180;
            tilt=Mathf.Clamp(tilt-look.y,-50,62);
            still=swinging=tilting=0;
        }

        internal void Follow(Expedition game,Transform eyes,Vector3 head,Vector3 vertical,bool fresh,float fov,float aspect,float near,float dt)
        {
            var root=ride.Root;
            var spec=ride.Spec;
            float ease(float rate) => 1-Mathf.Exp(-rate*dt);
            up=up==Vector3.zero || fresh ? vertical : Vector3.Slerp(up,vertical,ease(4)).normalized;
            var nose=Vector3.ProjectOnPlane(root.forward,up);
            if(ahead==Vector3.zero || fresh)
            {
                ahead=nose.normalized;
                last=root.position;
                slope=Pitch(root);
                reach=Snug;
                turning=sink=climb=lead=narrow=narrowing=reaching=wet=wetting=swing=tilt=0;
            }
            ahead=Vector3.ProjectOnPlane(ahead,up).normalized;
            // One that rolls over shows its nose in every direction. The view waits.
            float off=ride.Loose || nose.sqrMagnitude<.05f ? 0 : Vector3.SignedAngle(ahead,nose,up);
            ahead=Quaternion.AngleAxis(Mathf.SmoothDampAngle(0,off,ref turning,.20f,400,dt),up)*ahead;
            slope=Mathf.Lerp(slope,ride.Loose || ride.InAir?0:Pitch(root),ease(ride.InAir?1.2f:3.2f));
            // Bumps stay with the wheels. A steady climb must not leave the view behind.
            float rise=Vector3.Dot(root.position-last,up);
            if(Mathf.Abs(rise)<1.5f && dt>0)
            {
                climb=Mathf.Lerp(climb,rise/dt,ease(5));
                sink=Mathf.Clamp((sink-rise+climb*dt)*Mathf.Exp(-6*dt),-.35f,.35f);
            }
            last=root.position;

            // Whoever looks about keeps the view until they drive on without it.
            float pace=Mathf.Abs(ride.Speed);
            still+=dt;
            if(still>1.4f && pace>1)
            {
                swing=Mathf.SmoothDampAngle(swing,0,ref swinging,.45f,240,dt);
                tilt=Mathf.SmoothDamp(tilt,0,ref tilting,.45f,120,dt);
            }

            Physics.SyncTransforms();
            float half=near*Mathf.Tan(fov*Mathf.Deg2Rad*.5f), radius=Mathf.Max(.17f,half*Mathf.Sqrt(1+aspect*aspect)+.03f);
            // Under a roof the arm grows short before the roof would push it.
            float room=Mathf.Min(6,Clear(head,up,6,.1f,true));
            narrow=Mathf.SmoothDamp(narrow,1-Mathf.InverseLerp(1.1f,3.4f,room),ref narrowing,.35f,4,dt);
            float close=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(Snug,Snug+1.7f,Distance));
            var level=Quaternion.LookRotation(ahead,up)*Quaternion.Euler(0,swing,0);
            float drop=Mathf.Clamp(Mathf.Lerp(13,8,close)-slope*.75f+tilt,-55,78);
            var view=level*Quaternion.Euler(drop,0,0);
            // Looking up turns the lens and leaves it above the road.
            var back=level*Quaternion.Euler(Mathf.Max(drop,-4),0,0)*Vector3.back;

            // At the shoulders, and to the right of it when the arm is short.
            var pivot=head+up*sink;
            var lift=up*Mathf.Lerp(-.12f,.12f,close)+level*Vector3.right*(.46f*close);
            pivot=Slide(head,pivot+lift,radius);

            float want=Mathf.Lerp(spec.Trail*game.Settings.trail*(1+.10f*Mathf.Clamp01(pace/spec.Drive.Top)),Mathf.Min(Snug,spec.Trail*game.Settings.trail),narrow);
            float goal=Mathf.Min(want,Clear(pivot,back,want,radius+.14f,false));
            // Where the arm swings to in a moment.
            float soon=Mathf.Clamp(turning*.22f,-24,24);
            if(Mathf.Abs(soon)>2) goal=Mathf.Min(goal,Clear(pivot,Quaternion.AngleAxis(soon,up)*back,want,radius,false));
            reach=Mathf.SmoothDamp(reach,goal,ref reaching,goal<reach?.11f:.55f,30,dt);

            // Dry as long as the driver's head is, and under water with it. The
            // waves that run over the head do not count, or the lens would dip with each.
            var seat=pivot+back*reach;
            float over=game.Waters.Under(seat), covered=Mathf.Clamp(game.Waters.Under(head),-3,3);
            tide=fresh ? covered : Mathf.Lerp(tide,covered,ease(.8f));
            dived=fresh ? tide>0 : dived ? tide>-.15f : tide>.35f;
            float shift=!dived ? Mathf.Max(0,over+.30f) : over>-50 ? Mathf.Min(0,over-.35f) : 0;
            wet=Mathf.SmoothDamp(wet,shift,ref wetting,.18f,8,dt);
            if(!dived) wet=Mathf.Max(wet,Mathf.Max(0,over+.12f));
            else if(over>-50 && wet<0) wet=Mathf.Min(wet,Mathf.Min(0,over-.12f));
            seat+=up*wet;

            var arm=seat-pivot;
            float length=arm.magnitude, open=length>.01f?Clear(pivot,arm/length,length,radius,true):length;
            if(open<length)
            {
                seat=pivot+arm*(open/length);
                if(open<reach) (reach,reaching)=(open,Mathf.Min(0,reaching));
            }
            Distance=Mathf.Min(open,length);
            // A little into the turn, towards where the wheels will be.
            lead=Mathf.Lerp(lead,Mathf.Clamp(off*.35f,-9,9)*(1-Mathf.Clamp01(Mathf.Abs(swing)/40)),ease(4));
            eyes.SetPositionAndRotation(seat,Quaternion.AngleAxis(lead,up)*view);
        }

        float Pitch(Transform root) => Mathf.Asin(Mathf.Clamp(Vector3.Dot(root.forward,up),-1,1))*Mathf.Rad2Deg;

        // As far towards a point as there is room.
        Vector3 Slide(Vector3 from,Vector3 to,float radius)
        {
            var way=to-from;
            float length=way.magnitude;
            return length<.001f ? from : from+way*(Clear(from,way/length,length,radius,true)/length);
        }

        // Metres until a ball meets something solid. A trunk beside the way counts
        // only when the lens itself would touch it, or every tree would tug at the view.
        float Clear(Vector3 from,Vector3 way,float most,float radius,bool trunks)
        {
            // The ground can already touch the ball after a fall. A smaller one may still find its way.
            for(int tries=0;tries<3;tries++,radius*=.55f)
            {
                int count=Physics.SphereCastNonAlloc(from,radius,way,hits,most,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                float nearest=most;
                bool caught=false;
                for(int i=0;i<count;i++)
                {
                    var hit=hits[i];
                    if(hit.distance>=nearest && hit.distance>0 || hit.transform.IsChildOf(ride.Root) || hit.collider is CharacterController ||
                        !trunks && hit.collider.TryGetComponent<FloraTrunk>(out _)) continue;
                    if(hit.distance<=0) { caught=true; break; }
                    nearest=hit.distance;
                }
                if(!caught) return nearest;
            }
            return 0;
        }
    }

    public sealed partial class Expedition
    {
        // Driving seen from outside. The ship has Exterior, which counts as leaving
        // the cabin. Here the player stays in the saddle and only the eye moves.
        internal bool Behind => Seat==Station.Riding && Settings.behind;

        const float ShortTrail=.45f, LongTrail=2;
        static readonly float[] trails={.6f,1,1.6f};

        // True while the view stands outside.
        bool LookFromBehind(Vehicle ride,Hands k,float dt)
        {
            if(k!=null && ride.CanDrive && k.Down(Act.View))
            {
                Settings.behind=!Settings.behind;
                pointer.Release();
                ride.LeaveView();
                yaw=0;
                pitch=20;
                eyes.fieldOfView=ViewAngle;
                if(!Application.isBatchMode) Settings.Save();
            }
            if(!Behind) return false;
            if(k==null) return true;
            Settings.trail=Mathf.Clamp(Settings.trail*Mathf.Exp(-.12f*Mathf.Clamp(k.Wheel,-3,3)),ShortTrail,LongTrail);
            if(k.Down(Act.Distance))
            {
                int next=System.Array.FindIndex(trails,t=>t>Settings.trail+.05f);
                Settings.trail=trails[Mathf.Max(0,next)];
            }
            if(k.Pointing) ride.LookAround(k.Glance(Settings,dt)*(eyes.fieldOfView/ViewAngle));
            return true;
        }
    }

    public sealed partial class Instruments
    {
        // Seen from outside the dash is too small to read.
        void RideDisplay(float w,float h)
        {
            if(game.Mounted is not Vehicle ride) return;
            const float width=216;
            float x=w-width-40,y=h-91;
            var cells=ride.Gauges;
            float charge=cells.Level, air=ride.Air/TrikeTether.Capacity;
            GUI.DrawTexture(new Rect(x-14,y,width+28,68),Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,panel,0,8);
            Text(x,y+2,$"{Mathf.Abs(ride.Speed)*3.6f:0}",22,frost,60);
            Text(x+48,y+7,"km/h",13,muted,60);
            string state=!cells.Fitted?"No fuel cell":!cells.Charged?"Flat":!ride.Powered?"Motor off":ride.Headlamp?"Lamp on":"";
            Text(x+100,y+1,ride.Way,13,water,width-100);
            Text(x+100,y+17,state,13,ride.Powered?muted:amber,width-100);
            void Gauge(float at,string name,float level)
            {
                var tint=level<.2f?amber:water;
                Text(at,y+39,name,12,muted,60);
                Fill(at+44,y+50,54,4,new Color(.19f,.28f,.32f));
                Fill(at+44,y+50,54*Mathf.Clamp01(level),4,tint);
            }
            Gauge(x,"Charge",charge);
            Gauge(x+116,"Air",air);
        }
    }
}
