using UnityEngine;
using static Heliopause.TrikeModel;

namespace Heliopause
{
    public sealed partial class CargoRamp
    {
        // The ray has already hit a real tread. The tyre can still be
        // resting on the trailing edge of the preceding, higher slide.
        // Solve that circle contact along the same axis as the wheel ray.
        internal override float TyreRise(Vector3 hit,Vector3 up,float radius)
        {
            var inverse=Quaternion.Inverse(Tilt);
            var p=inverse*(hit-Hinge);
            int i=Mathf.RoundToInt(-p.z/Step);
            if(i<1 || i>4) return 0;
            return EdgeRise(p.y-PanelEnd-(i-1)*SlideSpacing,inverse*up,radius);
        }

        internal static float EdgeRise(float past,Vector3 axis,float radius=Radius)
        {
            float h=radius-Step;
            float inside=radius*radius-h*h-past*past;
            if(inside<=0 || axis.z<.5f) return 0;
            float b=past*axis.y+h*axis.z;
            float a=axis.y*axis.y+axis.z*axis.z;
            return Mathf.Min(Step/axis.z,inside/(b+Mathf.Sqrt(b*b+a*inside)));
        }
    }

    public abstract partial class Vehicle
    {
        readonly RaycastHit[] hits=new RaycastHit[16];
        readonly Collider[] solids=new Collider[24];
        Collider island,deck,footing; // The last is what the latest wheel found.
        Vector3 GravityUp => Quaternion.Inverse(game.Rotation)*Vector3.up;
        Vector3[] crewFeet=new Vector3[4];
        int people;
        internal bool CrewBlocked { get; private set; }
        RiderSeat seat;
        Surge surge;

        // The saddle takes the edge off what the chassis springs let through.
        // Only heave and tilt are damped. Steering and the rider's head follow
        // input immediately, including when looking at a dash switch.
        internal struct RiderSeat
        {
            Vector3 previous,tiltRate;
            float height,heaveRate;
            // The frame that the view hangs in changes as the wheels leave or meet the
            // ground. The eye gets there a little later.
            Vector3 bridge;
            internal void Bridge(Vector3 from,Vector3 to) { if(Up!=Vector3.zero) bridge+=from-to; }
            internal Vector3 Up {get;private set;}
            internal float Heave => height-previous.y;

            internal void Sample(Vector3 p,Vector3 up,float dt)
            {
                if(Up==Vector3.zero || !(dt>0) || dt>.25f)
                {
                    Up=up;
                    previous=p;
                    height=p.y;
                    tiltRate=bridge=Vector3.zero;
                    heaveRate=0;
                    return;
                }
                // Transport along the previous support plane. A long steady
                // slope must not leave the eye trailing above the saddle.
                var delta=p-previous;
                height-=(delta.x*Up.x+delta.z*Up.z)/Mathf.Max(.6f,Up.y);
                height=Mathf.SmoothDamp(height,p.y,ref heaveRate,.11f,8,dt);
                height=Mathf.Clamp(height,p.y-.045f,p.y+.045f);
                var smooth=Vector3.SmoothDamp(Up,up,ref tiltRate,.12f,8,dt);
                bridge*=Mathf.Exp(-dt/.18f);
                Up=(up+Vector3.ClampMagnitude(smooth-up,.055f)+bridge).normalized;
                previous=p;
            }
        }

        internal void PlaceEyes(Transform eyes,float yaw,float pitch,float dt)
        {
            Transform root=Root,body=Frame.Body;
            if(mountedFrame==Time.frameCount) seat=default;
            // The back and neck level out half of the chassis dive and roll.
            seat.Sample(body.position,Vector3.Slerp(root.up,body.up,.5f*game.Settings.ride*.01f),dt);
            var basis=Quaternion.Inverse(root.rotation);
            var tilt=basis*Quaternion.FromToRotation(root.up,seat.Up)*root.rotation;
            eyes.SetLocalPositionAndRotation(body.localPosition+tilt*Spec.Seat.Eye+basis*Vector3.up*(seat.Heave*game.Settings.ride*.01f),
                tilt*Quaternion.Euler(pitch,yaw,0));
        }

        // Visitors report feet in our deck frame. A person walking from
        // another ship reports feet in that ship's tangent frame instead.
        // Resolve once per tick, outside the wheel substeps.
        void ObserveCrew()
        {
            people=0;
            var crew=game.Crew;
            if(!crew.Active || crew.Visiting) return;
            foreach(var pilot in crew.Pilots)
            {
                if(pilot.Peer==crew.LocalPeer || pilot.Frame.Lost) continue;
                var feet=pilot.Frame.Feet;
                if(pilot.Aboard!=crew.LocalPeer)
                {
                    if(!pilot.Frame.Outside) continue;
                    var vessel=crew.Pilot(pilot.Aboard);
                    if(vessel==null || !vessel.Frame.Landed ||
                       !CrewCoordinates.Relative(crew.Me.Frame,vessel.Frame,out var offset,out var rotation)) continue;
                    feet=offset+rotation*feet;
                }
                if((feet-Root.position).sqrMagnitude>=81) continue;
                if(people==crewFeet.Length) System.Array.Resize(ref crewFeet,2*people);
                crewFeet[people++]=feet;
            }
        }

        // Allow backing away if a delayed pose places a suit against the
        // chassis. Blocking all motion there would trap both players.
        internal static float SuitGap(VehicleSpec spec,Vector3 local)
        {
            if(local.y>spec.Shape.Over || local.y<spec.Shape.Under) return float.PositiveInfinity;
            return Mathf.Max(Mathf.Abs(local.x)-spec.Shape.SuitX,Mathf.Abs(local.z)-spec.Shape.SuitZ);
        }

        bool CrewInLane(Vector3 position,Quaternion rotation)
        {
            for(int i=0;i<people;i++)
            {
                var feet=crewFeet[i];
                float gap=SuitGap(Spec,Quaternion.Inverse(rotation)*(feet-position));
                if(gap<0 && gap<=SuitGap(Spec,Root.InverseTransformPoint(feet))) return true;
            }
            return false;
        }

        bool ClearExit(Vector3 feet)
        {
            for(int i=0;i<people;i++)
            {
                var d=crewFeet[i]-feet;
                if(Mathf.Abs(d.y)<1.8f && d.x*d.x+d.z*d.z<.7f*.7f) return false;
            }
            return true;
        }

        // Wheel queries over the hold and moving treads use the ship frame,
        // even when the landed ship is tilted relative to planetary gravity.
        bool OnDeck(Vector3 p,float approach=0) => Left==null && Ramp!=null && Mathf.Abs(p.x)<Hold.Track && p.z<=Hold.Fore &&
            p.z>Ramp.Tip.z-1.2f-approach && p.y>=Mathf.Min(0,Ramp.Tip.y)-.54f;

        // How much loose ground is under each wheel. The deck and ramp are one
        // plane from the hinge to the tip, which an observer also knows, so
        // both sides agree. Past an edge, ruts deepen over a wheel's length.
        internal static Vector4 Soil(VehicleHold hold,VehicleSpec spec,Vector3 position,Quaternion rotation,Vector3 tip)
        {
            float Loose(float x,float z)
            {
                var p=position+rotation*new Vector3(x,0,z);
                float plate=hold.Plate(p.z,tip);
                float past=Mathf.Max(Mathf.Abs(p.x)-hold.Track,tip.z-p.z), under=plate-p.y-.15f;
                return Mathf.Clamp01(Mathf.Max(past/.3f,under/.1f));
            }
            var soil=default(Vector4);
            for(int i=0;i<spec.Wheels.Length;i++) soil[i]=Loose(spec.Wheels[i].X,spec.Wheels[i].Z);
            return soil;
        }

        // Free rolling can slow to zero then reverse on an incline. Bearing
        // and tyre losses can hold a shallow slope but cannot reverse the
        // direction by themselves.
        internal static float Roll(float velocity,float downhill,float load,bool metal,float dt,
            bool motorBrake=false,bool brake=false,float service=11,bool slides=false)
        {
            float v=Mathf.Abs(velocity), grip=slides?1:Grip(load);
            float resistance=.055f+load*(metal?.022f:.065f)+v*(.055f+.012f*v);
            // Closing the throttle on a live motor gives immediate drag
            // in either gear. Ease off near rest so only the service brake
            // can hold the vehicle against the pull of a sustained grade.
            if(brake) resistance+=service*grip;
            else if(motorBrake) resistance+=Mathf.Min(6.5f,4.65f+.28f*v)*v/(v+.19f)*grip;
            return Mathf.MoveTowards(velocity+downhill*dt,0,resistance*dt);
        }

        // Tyres pass on what their load holds to the ground. The motor and the
        // brake are the weaker part down to a little under Vesper's gravity.
        // Only for the trike. What slides has a limit for each wheel.
        static float Grip(float load) => Mathf.Min(1,load/1.6f);

        // The ship provides its own deck gravity in flight. On the
        // ground a ramp or a tilted floor shares the planet's gravity.
        float Weight(out Vector3 vertical)
        {
            vertical=Aloft?Vector3.up:GravityUp;
            return Aloft?9.81f:Orbit.GravityAt(Left?.Level??game.Altitude);
        }

        Vector3 Toe => Ramp?.Tip ?? Hold.Hinge;

        void Carry() => Frame.Springs.Burden(Kilograms,Riding,bed.Load);

        // Keep the springs live while nobody is aboard, so the vehicle rocks as
        // the rider steps off, the bottle fills or the ship takes up its own gravity.
        internal void Settle(float dt)
        {
            var (place,facing)=(Root.position,Root.rotation);
            MakeWay();
            Follow(dt);
            Carry();
            if(Loose) Tumble(dt);
            else if(InAir) Fly(0,0,true,dt); // Its driver was taken out of the seat.
            else Suspend(Weight(out var vertical)*Buoyed,vertical,dt);
            Frame.Pose();
            dust?.Tick(0,dt);
            if(Left!=null && (Root.position!=place || Root.rotation!=facing)) Left=Perch.Capture(game,Root.position,Root.rotation);
        }

        // Seconds left to look again after the ground here has moved, because its
        // tiles are published over the next frames.
        float unsettled;
        void Moved(int world,double east,double north,float radius) { if(world==OceanWorld.World) unsettled=3; }

        // A wreck beside a vehicle pushes the ground up over its wheels, and the
        // hole that it leaves drops away under them. The vehicle goes along, and
        // rolls off a heap that is too steep to stand on.
        void Follow(float dt)
        {
            if(unsettled<=0) return;
            unsettled-=dt;
            // One that lies where it fell may fall on.
            if(Loose) { still=0; return; }
            if(InAir) return;
            if(Aloft || OnDeck(Root.position)) return;
            // One that still stands stays, or it would climb out of a tunnel.
            contact.Reset();
            if(SeatWheels(Root.position,Root.rotation,dt,out var here,out _) && (here-Root.position).sqrMagnitude<.01f) { contact.Commit(); return; }
            for(float away=0;away<=7;away+=.5f)
                for(int i=0;i<(away==0?1:8);i++)
                {
                    var side=Vector3.ProjectOnPlane(Quaternion.AngleAxis(45*i,Root.up)*Root.right,GravityUp)*away;
                    contact.Reset();
                    ceiling=Overhead(Root.position+side,away==0?12:2.5f);
                    bool found=SeatWheels(Root.position+side,Root.rotation,dt,out var seat,out var rotation,12);
                    ceiling=float.PositiveInfinity;
                    if(!found) continue;
                    Root.SetPositionAndRotation(Vector3.MoveTowards(Root.position,seat,6*dt),Quaternion.RotateTowards(Root.rotation,rotation,120*dt));
                    contact.Commit();
                    return;
                }
        }

        // How far over the wheels the ground can start. Soil that has come over
        // them counts, but where there is air the wheels are under a roof.
        float ceiling=float.PositiveInfinity;
        float Overhead(Vector3 wheels,float most)
        {
            var p=game.Rotation*wheels;
            double east=game.Latitude*OceanWorld.Radius+p.x, north=game.SurfaceAngle*OceanWorld.Radius+p.z, height=game.Local.Position.y+p.y;
            for(float up=.3f;up<most;up+=.3f)
            {
                if(GroundLedger.Gap(east,height+up,north) is not float air) return 12;
                if(air>0) return up+.1f;
            }
            return most;
        }

        void Drive(float power,float turn,bool brake,float dt)
        {
            if(InAir) { Fly(power,turn,brake,dt); return; }
            var delta=Vector3.zero;
            bool carried=Ramp?.RiderMotion(Root.position,out delta)==true;
            // Water carries part of the weight and drags at everything below
            // it. The tyres have only what is left to push and steer with.
            float buoyed=Buoyed, drag=Wading.TrikeDrag(Depth,Mass,Spec), pull=Weight(out var vertical), gravity=pull*buoyed;
            var flow=Depth>0 ? game.Waters.Flow(Root.position+vertical*Mathf.Min(.4f,.5f*Depth),ref surge,dt) : Vector3.zero;
            float shove=Wading.Shove(Depth,pull,Spec);
            Carry();
            var pace=Spec.Drive;
            float deckSpeed=pace.Deck;
            // Give the Drover one wheelbase to shift down before the front tyres
            // meet the lip. Only the gearing changes while still on soil.
            bool facingRamp=Root.forward.z>0 && Ramp is { Walkable:true, SlopeDegrees:>0 };
            bool climbing=facingRamp && power>0 && Spec==VehicleSpec.Drover && Ramp is DrayRamp &&
                Root.position.z<Hold.Hinge.z+Spec.HalfBase && OnDeck(Root.position,Spec.Base);
            if(climbing || (facingRamp && power<0 && OnDeck(Root.position)))
            {
                // Either way across the hinge the peak gap is (v*tan(slope))² / (2g).
                // On entry keep the rise at the lip below 0.53 m/s as well, for
                // 100 mm under the bull bar at full slope (RoverDrive.cs, Climb).
                float rise=Mathf.Sqrt(2*gravity*Hop);
                if(climbing) rise=Mathf.Min(rise,.53f);
                deckSpeed=Mathf.Min(deckSpeed,rise/Mathf.Tan(Ramp.SlopeDegrees*Mathf.Deg2Rad));
            }
            float laden=Laden;
            // The parking brake is on by default. The pedal lets it go.
            bool park=pace.Hill && power==0 && Mathf.Abs(speed)<.3f;
            void Ride(float step) => Frame.Suspend(vertical,gravity,Toe,contact.Bed,step,Ramp);
            if(flora) Spend(flora.Toll());
            float Downhill()
            {
                float slip=Vector3.Dot(flow,Root.forward)-speed;
                return -gravity*Vector3.Dot(vertical,Root.forward)+drag*slip*Mathf.Abs(slip);
            }
            float Load() => gravity*Mathf.Clamp01(Vector3.Dot(vertical,Root.up));
            if(speed==0 && skid==Vector3.zero && power==0 && !carried && Ramp?.Moving!=true && contact.Seated &&
                (brake || park || Roll(0,Downhill(),Load(),OnDeck(Root.position),dt)==0) && contact.Holds(this,gravity,vertical))
            {
                steer=Mathf.MoveTowards(steer,turn*pace.Bar,pace.Parked*dt);
                blocked=false;
                Frame.Drive(steer,0);
                Ride(dt);
                return;
            }
            Physics.SyncTransforms();
            float travel=0;
            blocked=false;
            // Substeps keep glancing impacts and slide seams frame stable.
            for(float left=Mathf.Min(.2f,dt);left>0;)
            {
                float step=Mathf.Min(left,.1f/Mathf.Max(10,Mathf.Abs(speed)+skid.magnitude));
                // Measure wheel drop over even intervals. Splitting only the
                // last pair alternates 10 and 6.67 ms intervals at 30 Hz.
                if(Spec.Slides && left>step) step=left/Mathf.CeilToInt(left/step);
                left-=step;
                var p=Root.position;
                bool metal=OnDeck(p);
                float grade=Downhill(), was=speed;
                speed=Roll(speed,grade,Load(),metal,step,Powered && power==0,brake || park,pace.Brake,Spec.Slides);
                // Wheels that touch nothing neither slow it nor push.
                if(floating) speed=was;
                else if(!brake && power!=0)
                {
                    float limit=Pushed?shove:(metal || climbing)?deckSpeed:Mathf.Lerp(pace.Top,pace.TopLaden,laden)*Strength;
                    float target=power*(power<0 ? Mathf.Min(pace.Reverse,limit) : limit);
                    float rate=(power*speed<0 ? pace.Reversal : Mathf.Lerp(pace.Pull,pace.PullLaden,laden)*Strength)*(Pushed?1:buoyed);
                    // Low gearing leaves enough torque to reverse up a
                    // previously lowered ramp even after lifting off.
                    if(metal && power*grade<0) rate+=Mathf.Abs(grade)*.8f;
                    speed=Mathf.MoveTowards(speed,target,rate*(Spec.Slides?1:Grip(Load()))*step);
                }
                float aside=Vector3.Dot(flow,Root.right);
                skid+=Root.right*(drag*aside*Mathf.Abs(aside)*step);
                float distance=speed*step;
                steer=Mathf.MoveTowards(steer,turn*Mathf.Min(Mathf.Lerp(pace.Bar,pace.FastBar,Mathf.Abs(speed)/pace.Fast),
                    Mathf.Rad2Deg*Mathf.Atan(Spec.Base*(pace.Corner/(1+pace.CornerLoss*laden))/(speed*speed))),pace.Turning*step);
                float angle,pivot=Spec.HalfBase;
                float tail=Spec.Turn(Spec.Tail.a,steer,speed);
                if(tail==0)
                {
                    float bend=Mathf.Tan(steer*Mathf.Deg2Rad)/Spec.Base;
                    // On a light world the front washes out into a wider turn.
                    float hold=17*Grip(Load())/Mathf.Max(.01f,speed*speed);
                    angle=Mathf.Rad2Deg*distance*(Spec.Slides?bend:Mathf.Clamp(bend,-hold,hold));
                }
                else
                {
                    // The turn is about a point between the axles.
                    float fore=Mathf.Tan(steer*Mathf.Deg2Rad), aft=Mathf.Tan(tail*Mathf.Deg2Rad);
                    angle=Mathf.Rad2Deg*distance*(fore-aft)/Spec.Base;
                    pivot-=Spec.Base*aft/(aft-fore);
                }
                angle*=floating?0:Mathf.Lerp(.4f,1,buoyed);
                if(Spec.Slides) contact.Hold(this,was,grade,gravity,vertical,brake || park,step,ref angle,ref distance);
                else if(!floating) skid=Vector3.MoveTowards(skid,Vector3.zero,(brake?pace.Scrub:Mathf.Lerp(pace.Skid,pace.SkidLaden,laden))*buoyed*step);
                yawing=angle*Mathf.Deg2Rad/step;
                float level=Vector3.ProjectOnPlane(Root.forward,vertical).magnitude;
                var yaw=Root.rotation*Quaternion.Euler(0,angle,0);
                // Advance on the rear axle's arc, including any residual
                // sideways motion from a glancing blow.
                var facing=yaw*Vector3.forward;
                var next=p+(Root.forward+facing)*(.5f*distance)+(facing-Root.forward)*pivot+skid*step;
                if(carried)
                {
                    next+=delta;
                    carried=false;
                }
                var edgeBed=default(Vector4);
                bool clear=false, edge=!SeatWheels(next,yaw,step,out var position,out var rotation);
                if(edge)
                {
                    if(!Edge(next,yaw,vertical,out clear,out edgeBed))
                    {
                        blocked=true;
                        speed=Mathf.MoveTowards(speed,0,18*step);
                        skid=Vector3.MoveTowards(skid,Vector3.zero,18*step);
                        Ride(step);
                        continue;
                    }
                    position=next;
                    rotation=yaw;
                }
                var velocity=Root.forward*speed+skid;
                if(Obstacle(position,rotation,out var normal,velocity))
                {
                    blocked=true;
                    if(CrewBlocked)
                    {
                        speed=0;
                        skid=Vector3.zero;
                        Ride(step+left);
                        break;
                    }
                    normal=Vector3.ProjectOnPlane(normal,Root.up).normalized;
                    if(normal==Vector3.zero) normal=-velocity.normalized;
                    var after=Deflect(velocity,normal,Loaded,out float closing);
                    Impact=Mathf.Max(Impact,closing);
                    speed=Vector3.Dot(after,Root.forward);
                    skid=after-Root.forward*speed;
                    Ride(step);
                    continue;
                }
                Root.SetPositionAndRotation(position,rotation);
                if(edge)
                {
                    contact.Reset();
                    Frame.Springs.Free=true;
                    Frame.Suspend(vertical,gravity,Toe,edgeBed,step,Ramp);
                }
                else
                {
                    contact.Commit();
                    Ride(step);
                }
                travel+=distance;
                // Over an edge the plane under it tips and the frame does not. It goes on
                // as fast over the ground as before, and not as fast along the new slope.
                if(Frame.Springs.Free && (floating || landing<=0))
                    speed*=Mathf.Min(1,level/Mathf.Max(.1f,Vector3.ProjectOnPlane(Root.forward,vertical).magnitude));
                // Commit this step before casting for touchdown. Otherwise a rear
                // tyre can hit the very lip it is leaving and trigger a rollover.
                if(!clear && !Leaves(vertical,gravity,step)) continue;
                Frame.Drive(steer,travel,speed);
                TakeOff(vertical);
                Fly(power,turn,brake,left);
                return;
            }
            if(Spec.Slides && Frame.Springs.Tipping(Mathf.Asin(Mathf.Clamp(Vector3.Dot(Root.right,vertical),-1,1)))) Overturn();
            Frame.Drive(steer,travel,speed);
        }

        // Growth that breaks takes its work out of the momentum. Even a dense
        // stand only drags. It never stops a vehicle dead.
        void Spend(float joules)
        {
            if(joules<=0) return;
            float v=Mathf.Abs(speed);
            speed=Mathf.Sign(speed)*Mathf.Max(Mathf.Min(v,.7f*v+.2f),Mathf.Sqrt(Mathf.Max(0,v*v-2*joules/Mass)));
        }

        bool Fold(Collider c)
        {
            if(!Riding || !c.TryGetComponent<FloraTrunk>(out var stem) ||
                !stem.GiveWay(Root.forward*speed+skid,Mass,out float work)) return false;
            Impact=Mathf.Max(Impact,.5f);
            Spend(work);
            return true;
        }

        // Normal momentum compresses the bumper, tangential momentum
        // carries the tyres along the obstacle until friction wins.
        internal static Vector3 Deflect(Vector3 velocity,Vector3 normal,bool loaded,out float closing)
        {
            closing=Mathf.Max(0,-Vector3.Dot(velocity,normal));
            float recoil=Mathf.Min(.95f,Mathf.Max(0,closing-.25f)*(loaded?.11f:.16f));
            var tangent=Vector3.ProjectOnPlane(velocity,normal);
            float scrub=Mathf.Min(.3f,closing*(loaded?.04f:.055f));
            return tangent*(1-scrub)+normal*recoil;
        }

        bool SeatWheels(Vector3 p,Quaternion yaw,float step,out Vector3 seat,out Quaternion rotation,float reach=.38f)
        {
            seat=default;
            rotation=default;
            var up=OnDeck(p)?Vector3.up:GravityUp;
            if(Spec.Slides) return contact.Seat(this,p,yaw,up,step,out seat,out rotation,reach);
            Vector3 offset=yaw*Vector3.forward*Spec.HalfBase, axle=yaw*Vector3.right*Spec.Wheels[Spec.Starboard.a].X;
            if(!Support(p+offset,up,reach,out var nose,true) ||
               !Support(p-offset-axle,up,reach,out var left,true) ||
               !Support(p-offset+axle,up,reach,out var right,true)) return false;
            var rear=(left+right)*.5f;
            return Plane(nose,rear,right-left,up,out seat,out rotation);
        }

        // A tyre part way down a steep hill can meet the next triangle almost
        // square on. Rejecting that face as air drops the hub through the road.
        // Follow a change of up to 20 degrees from the axle plane, within the
        // slope the suspension can project onto. Feet still need level ground.
        const float LeastSupport=.3f;
        bool Bears(Vector3 normal,Vector3 up,bool wheel)
        {
            float grade=Vector3.Dot(normal,up);
            return grade>=.66f || wheel && grade>=LeastSupport && Vector3.Dot(normal,Root.up)>=.94f;
        }

        bool Plane(Vector3 nose,Vector3 rear,Vector3 axle,Vector3 up,out Vector3 seat,out Quaternion rotation)
        {
            seat=(rear+nose)*.5f;
            var heading=nose-rear;
            var normal=Vector3.Cross(heading,axle).normalized;
            rotation=Quaternion.LookRotation(heading,normal);
            return Bears(normal,up,true);
        }

        // The planet, or plates that lie on it. Everything else that carries a wheel is a ship.
        bool Earth(Collider c) => c==island || RobotYard.Floors.Contains(c);

        // Use the published triangles, never the terrain forecast. A
        // basalt outcrop, crate or tree cannot become an invisible road.
        bool Road(Collider c)
        {
            if(Earth(c) || c==deck) return true;
            if(c is MeshCollider && c.name=="Ocean island") { island=c; return true; }
            if(c is BoxCollider && c.name is "Cargo deck" or "Hold deck") { deck=c; return true; }
            return false;
        }

        // Metres above the still sea. Inland a pit stays dry, however far below it its floor lies.
        float Above(Vector3 p)
        {
            p=game.Rotation*p;
            float y=game.Local.Position.y+p.y;
            return y<0 && OceanWorld.DryPit(game.Latitude*OceanWorld.Radius+p.x,game.SurfaceAngle*OceanWorld.Radius+p.z) ? 0 : y;
        }

        bool Support(Vector3 p,Vector3 up,float reach,out Vector3 contact,bool wheel=false) =>
            Support(p,up,reach,out contact,out _,wheel,0);

        bool Support(Vector3 p,Vector3 up,float reach,out Vector3 contact,out bool steep,bool wheel,float deeper)
        {
            contact=default;
            steep=false;
            float over=Mathf.Min(reach,ceiling), nearest=over+reach+deeper;
            int count=Physics.RaycastNonAlloc(p+up*over,-up,hits,nearest,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            if(count==hits.Length) return false;
            bool found=false;
            for(int i=0;i<count;i++)
            {
                var hit=hits[i];
                if(hit.distance>=nearest) continue;
                bool sill=Ramp!=null && hit.transform==Ramp.Root && Mathf.Abs(hit.point.y-Hold.Deck)<.002f;
                bool tread=Ramp?.IsTread(hit)==true;
                if(!sill && !tread && !Road(hit.collider)) continue;
                // A nearby hillside below an airborne ship is never the
                // next tread. Stop at the unsupported edge of the ramp.
                bool earth=Earth(hit.collider);
                if(earth && Aloft) continue;
                bool face=!Bears(hit.normal,up,wheel && earth);
                // The four-wheel probe needs the height even on a ditch wall
                // or a rounded shoulder. A face above the hub still blocks it.
                if(face && (!earth || deeper<=0 || over-hit.distance>Spec.Radius))
                {
                    if(!found) steep=true;
                    continue;
                }
                steep=face;
                contact=hit.point;
                footing=hit.collider;
                if(wheel && tread) contact+=up*Ramp.TyreRise(hit.point,up,Spec.Radius);
                nearest=hit.distance;
                found=true;
            }
            return found;
        }

        internal bool SlideOnDeck(Vector3 travel,bool open)
        {
            if(!open && !Docked) return false;
            Physics.SyncTransforms();
            ObserveCrew();
            var at=Root.position;
            var facing=Root.rotation;
            // Keep the last clear pose even when a frame spans a whole obstacle.
            int steps=Mathf.Max(1,Mathf.CeilToInt(travel.magnitude/.05f));
            for(int i=1;i<=steps;i++)
            {
                var next=at+travel*((float)i/steps);
                if(!open && !Hold.Holds(Spec,next,facing) || !Free(next,facing)) return false;
                Root.position=next;
            }
            return true;
        }

        // Clear of the pilot, of a vehicle they sit in and of everything solid.
        bool Free(Vector3 at,Quaternion facing) =>
            !(game.Seat==Expedition.Station.Walking && SuitGap(Spec,Quaternion.Inverse(facing)*(game.transform.position-at))<0) &&
            !(game.Mounted is { } ride && ride!=this && Meets(at,facing,ride,out _,out _)) &&
            !Obstacle(at,facing,out _,Vector3.zero,parked:true);

        // The chassis of a vehicle with a driver is switched off, and Unity finds nothing there.
        bool Meets(Vector3 at,Quaternion turn,Vehicle ride,out Vector3 way,out float depth)
        {
            bool solid=ride.chassis.enabled;
            ride.chassis.enabled=true;
            bool meets=HullSweep.Inside(chassis,at,turn,ride.chassis,out way,out depth);
            ride.chassis.enabled=solid;
            return meets;
        }

        bool Obstructed(Vector3 feet,Quaternion attitude,out Vector3 normal) => Obstacle(feet,attitude,out normal,Vector3.zero);

        bool Obstacle(Vector3 feet,Quaternion attitude,out Vector3 normal,Vector3 velocity,bool parked=false)
        {
            normal=Vector3.zero;
            if(CrewInLane(feet,attitude))
            {
                CrewBlocked=true;
                return true;
            }
            var up=attitude*Vector3.up;
            var shape=Spec.Shape;
            var center=feet+up*shape.Lift;
            // A parked Drover is wider and lower than its driving clearance.
            var half=shape.Half;
            if(parked)
            {
                var low=Vector3.Min(Vector3.up*shape.Lift-half,shape.Center-shape.Size*.5f);
                var high=Vector3.Max(Vector3.up*shape.Lift+half,shape.Center+shape.Size*.5f);
                center=feet+attitude*((low+high)*.5f);
                half=(high-low)*.5f;
            }
            int count=Physics.OverlapBoxNonAlloc(center,half,
                solids,attitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(count==solids.Length) return true;
            // One that is put somewhere may stand below the hook that brought it.
            var crane=velocity==Vector3.zero ? game.Cargo.Crane : null;
            for(int i=0;i<count;i++)
            {
                var c=solids[i];
                if(crane?.Owns(c.transform)==true) continue;
                if(c==chassis || c.transform==game.transform || Road(c) || Ramp?.SupportsWheels(c)==true || Fold(c) || game.steps.Gives(c) || FoamClump.Shells.Contains(c.GetEntityId())) continue;
                // Match the query height to the chassis proxy, which sits
                // lower for walking players and is disabled while riding.
                if(!HullSweep.Inside(chassis,center-attitude*chassis.center,attitude,c,out normal,out _))
                    normal=(center-c.bounds.ClosestPoint(center)).normalized;
                if(velocity!=Vector3.zero) game.Home?.Bump(c,center,attitude,shape.Half,velocity);
                return true;
            }
            count=Physics.OverlapSphereNonAlloc(feet+up*shape.Head,shape.Helmet,solids,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++) if(solids[i]!=chassis && crane?.Owns(solids[i].transform)!=true) return true;
            return false;
        }

        bool TryExit(CharacterController motor,out Vector3 feet)
        {
            // The chassis is hidden from physics while riding. Stand clear of
            // its corners before it comes back, even on a sloping shoulder.
            bool solid=chassis.enabled;
            if(!Loose) chassis.enabled=true;
            try { return FindExit(motor,out feet); }
            finally { chassis.enabled=solid; }
        }

        bool FindExit(CharacterController motor,out Vector3 feet)
        {
            Physics.SyncTransforms();
            var shape=Spec.Shape;
            var up=OnDeck(Root.position)?Vector3.up:GravityUp;
            Vector3 at=Root.position,ahead=Root.forward,right=Root.right;
            // Climb out level and to either side, whichever way up it lies.
            if(Loose) (at,ahead,right)=Lie(up);
            float radius=motor.radius+motor.skinWidth+.015f;
            for(int i=0;i<8;i++)
            {
                float side=i%2==0 ? 1 : -1;
                var step=i<6 ? right*(side*(shape.SideExit+radius))+ahead*((i/2-1)*shape.ExitStep)
                    : ahead*(side*(shape.EndExit+radius));
                if(Support(at+step,up,.65f,out feet) && Fits(ref feet)) return true;
            }
            // A parked driver can still step round a corner. Only a wreck
            // warrants the longer scramble, up a bank or over the roof.
            int spokes=Loose?12:24;
            for(int i=0;i<48;i++)
            {
                var way=Quaternion.AngleAxis(i%spokes*(360/spokes),up)*ahead;
                if(Support(at+way*(shape.SideExit+radius+.55f*(1+i/spokes)),up,Loose?1.6f:.65f,out feet) && Fits(ref feet)) return true;
            }
            if(Loose && Physics.Raycast(at+up*4,-up,out var roof,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            {
                feet=roof.point;
                if(Fits(ref feet)) return true;
            }
            feet=default;
            return false;

            bool Fits(ref Vector3 spot)
            {
                if(!ClearExit(spot)) return false;
                // Step over low obstacles, never through a bulkhead.
                var step=spot-at;
                if(!Loose && Physics.SphereCast(at+up*shape.Head,radius,step,out _,step.magnitude,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
                spot+=up*.095f;
                return !Physics.CheckCapsule(spot+up*radius,spot+up*(motor.height-radius),radius,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            }
        }
    }
}
