using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Angles and route readouts share the moving worlds of the ephemeris with
    // free flight. Convert to kilometres only at the instrument boundary.
    public sealed partial class Transfer
    {
        public const float WarpReserve=6;
        // Mean field speed in km/s between worlds.
        const float LaneKm=900;
        static float RadiusKm(int world)=>(float)OceanWorld.RadiusOf(world)/1000;
        static float CaptureKm(int world)=>RadiusKm(world)+ProximityFlight.OrbitHeightOf(world)/1000;
        Orbit forecast;
        int forecastRate;
        double predictedAt,clearAt;
        float travel,clock,duration,initialRoll,progress,speedKm;
        Orbit arrival;
        internal StarMap Places;

        // Only the star map sets a destination. Arriving
        // ends it. Without one every reading is about the world below.
        int selected=-1,assistTarget;
        bool Bound(int world) => Active ? !OrbitalHop : selected>=0 && (selected!=world || InTransitSpace);
        int TargetFor(int world) => Active ? arrival.World : Bound(world) ? selected : world;
        public bool DestinationSet => Bound(OceanWorld.World) || OrbitalHop && !Active;
        public int TargetWorld => TargetFor(OceanWorld.World);
        public string Origin => OceanWorld.Name(OceanWorld.World);
        public string Destination => OceanWorld.Name(TargetWorld);

        public bool InTransitSpace {get; private set;}
        // Only an explicit course arms a local jump. Following a marker survives arrival.
        (int world,double latitude,double longitude) hopSite;
        public bool OrbitalHop {get; private set;}
        double3 primaryRadial;
        internal void SetFrame(Orbit path)
        {
            InTransitSpace=path!=null && path.Altitude>OceanWorld.Shape(path.World).Deep;
            if(InTransitSpace) primaryRadial=math.normalize(path.RelativePosition);
            else if(selected==path?.World) selected=-1;
        }

        public void LeaveOrbit()
        {
            InTransitSpace=OrbitalHop=false;
            forecast=null;
        }

        public bool CanSelect(int world) => (uint)world<OceanWorld.WorldCount &&
            (world!=OceanWorld.World || InTransitSpace) && !Active && !Assisting && !Waiting;

        public bool Select(int world)
        {
            if(!CanSelect(world)) return false;
            selected=world;
            Forget();
            return true;
        }

        public void ClearDestination()
        {
            if(Active || Assisting) return;
            selected=-1;
            Forget();
        }

        void Forget()
        {
            forecast=null;
            OrbitalHop=Clear=Eclipsed=Aligned=CanWait=WaitRequired=false;
            WaitSeconds=float.PositiveInfinity;
            TargetRadius=DistanceKm=0;
            Target=default;
        }
        public bool Active {get; private set;}
        public bool Assisting {get; private set;}
        public bool Waiting {get; private set;}
        public bool WaitRequired {get; private set;}
        public bool CanWait {get; private set;}
        public float WaitSeconds {get; private set;}
        public Vector2 Error {get; private set;}
        public bool Clear {get; private set;}
        public bool Eclipsed {get; private set;}
        // The body that hides the destination. One world can stand before
        // another for more than an hour, and a wait in orbit does not help.
        const int Nothing=-1;
        public int Obstacle {get; private set;}=Nothing;
        public bool Detour => WaitRequired && !CanWait && (uint)Obstacle<OceanWorld.WorldCount && Obstacle!=OceanWorld.World;
        public bool Aligned {get; private set;}
        public float Progress => Active?progress:0;
        public float SecondsLeft => Active?duration-clock:0;
        public float SpeedKm => Active?speedKm:0;
        public float DistanceKm {get; private set;}
        public Vector3 Target {get; private set;}
        public Vector3 Course {get; private set;}
        public float TargetRadius {get; private set;}
        public Vector3 Departure {get; private set;}
        public float HomeRadius {get; private set;}
        public double3 BarycentricPosition {get; private set;}
        public Quaternion Orientation {get; private set;}=Quaternion.identity;

        static float RadiusAt(int world,float distance) => Mathf.Asin(Mathf.Clamp01(RadiusKm(world)/distance))*Mathf.Rad2Deg;

        public void Track(double latitude,double longitude,float altitude)
        {
            LeaveOrbit();
            if(!DestinationSet) { Forget(); return; }
            var separation=BinarySystem.Separation(OceanWorld.World,TargetWorld,BinarySystem.Time)*.001;
            var d=new Vector3((float)separation.x,(float)separation.y,(float)separation.z);
            CanWait=WaitRequired=Aligned=Eclipsed=false;
            WaitSeconds=float.PositiveInfinity;
            float a=(float)latitude,b=(float)longitude;
            float yz=d.y*Mathf.Cos(b)+d.z*Mathf.Sin(b);
            var local=new Vector3(d.x*Mathf.Cos(a)-yz*Mathf.Sin(a),
                d.x*Mathf.Sin(a)+yz*Mathf.Cos(a)-RadiusKm(OceanWorld.World)-altitude*.001f,
                -d.y*Mathf.Sin(b)+d.z*Mathf.Cos(b));
            Target=local.normalized;
            TargetRadius=RadiusAt(TargetWorld,local.magnitude);
            DistanceKm=Mathf.Max(0,local.magnitude-CaptureKm(TargetWorld));
            Clear=Unobstructed(OceanWorld.World,TargetWorld,altitude,Target.y,local.magnitude);
        }

        internal static Vector2 SteeringError(Vector3 target,Vector2 attitude)
        {
            float yaw=Mathf.Atan2(target.x,target.z)*Mathf.Rad2Deg;
            float elevation=Mathf.Asin(Mathf.Clamp(target.y,-1,1))*Mathf.Rad2Deg;
            return new(Mathf.DeltaAngle(attitude.x,yaw),attitude.y+elevation);
        }

        public void Observe(Orbit path,Vector2 attitude,int warp=1)
        {
            if(Active) return;
            SetFrame(path);
            int destination=TargetFor(path.World);
            if(OrbitalHop && !InTransitSpace && HopCourse(path,out var tangent,out double arc))
            {
                Target=path.Local(tangent);
                DistanceKm=(float)(arc*CaptureKm(path.World));
                Error=SteeringError(Target,attitude);
                Clear=true;
                Aligned=Vector3.Dot(Quaternion.Euler(attitude.y,attitude.x,0)*Vector3.forward,Target)>=Mathf.Cos(6*Mathf.Deg2Rad);
                return;
            }
            OrbitalHop=false;
            if(!Bound(path.World))
            {
                Forget();
                WaitSeconds=HomeRadius=0;
                Error=SteeringError(Target,attitude);
                return;
            }
            var start=path.Local(BinarySystem.Separation(path.World,destination,path.Epoch)-path.RelativePosition)*.001f;
            Target=start.normalized;
            TargetRadius=RadiusAt(destination,start.magnitude);
            HomeRadius=0;
            DistanceKm=travel=start.magnitude-CaptureKm(destination);
            Error=SteeringError(Target,attitude);
            var forward=Quaternion.Euler(attitude.y,attitude.x,0)*Vector3.forward;
            Aligned=Vector3.Dot(forward,Target)>=Mathf.Cos(6*Mathf.Deg2Rad);
            float altitude=(float)path.Altitude;
            Obstacle=Unobstructed(path.World,destination,altitude,Target.y,start.magnitude) ?
                Blocking(path.World,destination,path.BarycentricPosition,path.Epoch) : path.World;
            bool visible=Obstacle==Nothing;
            Eclipsed=visible && !Daylight(path.World,destination,path.Epoch,out _);
            Clear=visible && !Eclipsed;
            // A full yaw and pitch reversal at 36 degrees/s plus settling
            // takes up to nine seconds. Forecast the closing edge so the
            // pilot can choose a wait before the lane disappears mid-turn.
            const float turn=9;
            var step=(path.LocalVelocity+.5f*turn*path.LocalGravity)*(turn*.001f);
            float home=RadiusKm(path.World);
            var future=Vector3.up*(home+altitude*.001f)+step;
            var target=path.Local(BinarySystem.Separation(path.World,destination,path.Epoch+turn))*.001f;
            var sightline=target-future;
            float sine=Vector3.Dot(future.normalized,sightline.normalized);
            WaitRequired=!Clear || !Aligned && (!Unobstructed(path.World,destination,(future.magnitude-home)*1000,sine,sightline.magnitude)
                || Blocking(path.World,destination,BinarySystem.Centre(path.World,path.Epoch+turn)+
                    path.RelativePosition+(path.BarycentricVelocity-BinarySystem.Velocity(path.World,path.Epoch))*turn,path.Epoch+turn)!=Nothing);
            if(!WaitRequired) forecast=null;
            WaitSeconds=WaitRequired?Forecast(path,warp):0;
            CanWait=WaitRequired && float.IsFinite(WaitSeconds);
        }

        // Predict the far limb on a disposable trajectory. Coarse steps only
        // inform the countdown. Flight checks the actual line of sight each tick.
        float Forecast(Orbit path,int rate)
        {
            if(!path.OrbitSafe) { forecast=null; return float.PositiveInfinity; }
            if(path!=forecast || forecastRate!=rate || (path.Epoch-predictedAt)*rate>=30 || path.Epoch>=clearAt)
            {
                forecast=path;
                forecastRate=rate;
                predictedAt=path.Epoch;
                clearAt=double.PositiveInfinity;
                var sample=path.Preview();
                // Rime's low orbit takes about 8,870 seconds. Forecast
                // beyond one full circuit on every world.
                for(int t=10;t<=9600;t+=10)
                {
                    // A fast coast covers ten seconds of trajectory while the
                    // destination advances only a third of a second.
                    sample.Propagate(10,5,rate==1?null:path.Epoch+t/(double)rate);
                    if(sample.World!=path.World || !sample.OrbitSafe) break;
                    int destination=TargetFor(sample.World);
                    var ray=BinarySystem.Separation(sample.World,destination,sample.Epoch)-sample.RelativePosition;
                    float sine=(float)math.dot(math.normalize(sample.RelativePosition),math.normalize(ray));
                    if(!Unobstructed(sample.World,destination,(float)sample.Altitude,sine,(float)math.length(ray)*.001f)) continue;
                    if(Blocking(sample.World,destination,sample.BarycentricPosition,sample.Epoch)!=Nothing ||
                        !Daylight(sample.World,destination,sample.Epoch,out _)) continue;
                    clearAt=sample.Epoch;
                    break;
                }
            }
            return (float)((clearAt-path.Epoch)*rate);
        }

        // The approach curves only inside 3.8 capture radii of its destination,
        // 8,000 km at Vesper and 10,200 at Lumen, and the companions of both
        // stay farther out. Test the remaining line segment against the other
        // worlds. The lane goes round the star and round most worlds by itself, see Bow.
        // Too close to either end of it there is no room for that.
        static int Blocking(int origin,int target,double3 start,double epoch)
        {
            var ray=BinarySystem.Centre(target,epoch)-start;
            double range=math.length(ray);
            if(range<=0) return target;
            var along=ray/range;
            double lead=range-3.8*CaptureKm(target)*1000;
            for(int body=0;body<OceanWorld.WorldCount;body++)
            {
                if(body==origin || body==target) continue;
                var offset=BinarySystem.Centre(body,epoch)-start;
                double foot=math.dot(offset,along),berth=Berth(body);
                if(math.lengthsq(offset-along*math.clamp(foot,0,range))<berth*berth && .95*math.min(foot,lead-foot)<=berth) return body;
            }
            return Nothing;
        }

        // Planets on different rings stand behind the star every few days, and a moon
        // can stand before its planet. The lane then leaves its straight line over the
        // poles of that body and joins it again. Bow is how far it stands off after so
        // many metres of a straight stretch, and how fast that grows with every metre.
        // It asks where the body is now, so it needs no room for the way of a world.
        static double Berth(int body) => body==Ephemeris.Star ? 22_000_000 : OceanWorld.RadiusOf(body)+Squall.TopFor(body)+250000;
        readonly double[] side=new double[Ephemeris.Bodies]; // North or south, chosen at departure so that it cannot flip
        double3 Bow(int body,double3 start,double3 along,double at,double lead,double3 centre,out double3 slope)
        {
            slope=default;
            double berth=Berth(body),foot=math.dot(centre-start,along);
            if(.95*math.min(foot,lead-foot)<=berth) return default;
            var miss=start+along*foot-centre;
            double wide=math.lengthsq(miss);
            if(wide>=berth*berth) return default;
            var away=math.normalize(BinarySystem.Pole-along*math.dot(BinarySystem.Pole,along))*(side[body]<0?-1:1);
            double over=math.dot(miss,away),height=math.sqrt(over*over+berth*berth-wide)-over;
            double reach=math.min(8*berth,.95*(at<foot?foot:lead-foot));
            double s=(at-foot)/reach,w=1-s*s;
            if(w<=0) return default;
            slope=away*(-6*height*s*w*w/reach);
            return away*(height*w*w*w);
        }
        void TakeSides(Orbit path)
        {
            var start=path.BarycentricPosition;
            var along=math.normalize(BinarySystem.Centre(arrival.World,path.Epoch)-start);
            for(int body=0;body<side.Length;body++)
            {
                var offset=BinarySystem.Centre(body,path.Epoch)-start;
                side[body]=math.dot(along*math.dot(offset,along)-offset,BinarySystem.Pole);
            }
        }

        static bool Unobstructed(int world,int target,float altitude,float sine,float range)
        {
            float capture=CaptureKm(target);
            // On an escape track the home planet can lie behind the target.
            // Test only the finite segment ending at the capture point.
            float atmosphere=RadiusKm(world)+Squall.TopFor(world)*.001f;
            float radius=RadiusKm(world)+altitude*.001f;
            if(radius<atmosphere || range<=capture) return false;
            // Cinder sweeps .002 radians of Vesper's sky during a full
            // crossing. Leave angular clearance at the limb
            // so a moving target cannot pull a tangent lane into the air.
            float edge=sine-.004f;
            return edge>=0 || -radius*sine>=range-capture ||
                radius*radius*(1-edge*edge)>atmosphere*atmosphere;
        }

        public bool RequestAssist(Expedition game)
        {
            if(Active || Assisting || game.Seat!=Expedition.Station.Helm || !CanAssist(game)) return false;
            forecast=null;
            Observe(game.Path,game.Attitude,30);
            if(Clear && Aligned || WaitRequired && !CanWait) return false;
            Waiting=WaitRequired;
            game.SetFastOrbit(Waiting);
            assistTarget=TargetWorld;
            Assisting=true;
            return true;
        }

        static bool CanAssist(Expedition game) =>
            game.InOrbit && game.DriveReady &&
            game.PowerPercent>=WarpReserve && game.systems.IsOn("Instruments");

        public void CancelAssist(Expedition game)
        {
            Assisting=Waiting=false;
            game.SetFastOrbit(false);
        }

        // Fly through the same rate controller and interlocks as manual flight.
        // Waiting is explicitly selected. Never accelerate time on an ordinary turn.
        public void Guide(Expedition game,float dt,bool pilotOverride,ref Vector2 demand,ref float bankDemand)
        {
            if(!Assisting || dt<=0) return;
            // Falling into local orbit ends the selected destination during
            // alignment.
            if(pilotOverride || TargetWorld!=assistTarget || !CanAssist(game) ||
                (Waiting ? WaitRequired && !CanWait : !Clear))
            {
                CancelAssist(game);
                return;
            }
            demand=Vector2.zero;
            bankDemand=0;
            if(Waiting)
            {
                if(WaitRequired) return;
                Waiting=false;
                game.SetFastOrbit(false);
            }
            // Yaw is undefined at the zenith. Finish against the actual angle
            // between the nose and the moving target, even directly overhead.
            if(Aligned && Vector3.Dot(game.Rotation*Vector3.forward,Target)>Mathf.Cos(Mathf.Deg2Rad))
            {
                Assisting=false;
                game.HelmAction("Jump");
                return;
            }
            var correction=new Vector2(Error.x,-Error.y);
            demand=Vector2.ClampMagnitude(correction*Mathf.Min(2.65f,1/dt),36);
            bankDemand=Mathf.Clamp(-game.Bank*2,-42,42);
        }

        // Parallel and antipodal rays have no unique plane. Choose a stable
        // perpendicular before normalizing so a tiny residual cannot set it.
        static double3 PlaneNormal(double3 axis,double3 direction)
        {
            var n=math.cross(axis,direction);
            if(math.lengthsq(n)<1e-16)
                n=math.cross(axis,math.abs(axis.x)<.9?new double3(1,0,0):new double3(0,1,0));
            return math.normalize(n);
        }

        // An aligned hop takes at least four seconds and leaves the capture
        // lead still to fly. At parking height the measured ground speeds
        // at 3900 / 1200 m/s cover about 15 / 4 km in those four seconds.
        internal static double DirectRange(int world) =>
            FreightRoute.LeadOn(world)+(OceanWorld.Parent(world)<0 ? 15000 : 4000);

        static double SiteAngle(Orbit path,double3 site) =>
            math.acos(math.clamp(math.dot(math.normalize(path.RelativePosition),site),-1,1));

        internal bool CanHop(Orbit path,Landmark place) =>
            !Active && !Assisting && !Waiting && !InTransitSpace && path.Altitude>=Squall.TopFor(path.World) &&
            SiteAngle(path,Orbit.Radial(place.Latitude,place.Longitude))*OceanWorld.RadiusOf(path.World)>DirectRange(path.World);

        internal bool SelectHop(Orbit path)
        {
            if(Places?.Guidance(path.World) is not Landmark place || !CanHop(path,place)) return false;
            ClearDestination();
            hopSite=(path.World,place.Latitude,place.Longitude);
            OrbitalHop=true;
            return true;
        }

        // Recompute during alignment as the departure moves. Changing the mark
        // or coasting into direct range cancels the jump.
        bool HopCourse(Orbit path,out double3 tangent,out double arc)
        {
            tangent=default;
            arc=0;
            if(path.Altitude<Squall.TopFor(path.World) || Places?.Guidance(path.World) is not Landmark place ||
                hopSite!=(path.World,place.Latitude,place.Longitude)) return false;
            var site=Orbit.Radial(place.Latitude,place.Longitude);
            double angle=SiteAngle(path,site), radius=OceanWorld.RadiusOf(path.World);
            if(angle*radius<=DirectRange(path.World)) return false;
            var up=math.normalize(path.RelativePosition);
            tangent=math.cross(PlaneNormal(up,site),up);
            arc=angle-FreightRoute.LeadOn(path.World)/radius;
            return true;
        }

        internal static bool ValidHop(in CrewFrame frame)
        {
            if(frame.Altitude<Squall.TopFor(frame.World)-.001) return false;
            var start=Orbit.Radial(frame.Latitude,frame.Longitude);
            var end=Orbit.Radial(frame.ArrivalLatitude,frame.ArrivalLongitude);
            double span=math.dot(start,end);
            double ground=OceanWorld.RadiusOf(frame.World),lead=FreightRoute.LeadOn(frame.World);
            return span<=math.cos((DirectRange(frame.World)-lead)/ground)+1e-9 &&
                   span>=-math.cos(lead/ground)-1e-9;
        }

        // Select a real sunlit point on the destination, never a different
        // lighting epoch. Bias towards the incoming limb to keep the turn short.
        bool Daylight(int origin,int world,double epoch,out double3 radial) =>
            Daylight(origin,world,epoch,out radial,out _);

        bool Daylight(int origin,int world,double epoch,out double3 radial,out double3 tangent)
        {
            radial=tangent=default;
            if(Places?.Insertion(world,out radial,out tangent)==true) return true;
            var sun=math.normalize(SolarSystem.Centre(epoch)-BinarySystem.Centre(world,epoch));
            // Arrive in the plane of the belt and on the morning side.
            // Its planet's shadow covers a whole satellite, so waiting for a
            // lit corner of it would gain nothing.
            if(OceanWorld.Parent(world)>=0)
            {
                var noon=math.normalize(sun-BinarySystem.Pole*math.dot(sun,BinarySystem.Pole));
                radial=noon*math.cos(.42)-math.cross(BinarySystem.Pole,noon)*math.sin(.42);
                return true;
            }
            // Over a world whose noon kills, come down on the morning side.
            var gentle=WorldClimate.Reception(world,epoch);
            if(math.dot(gentle,sun)<.99) { radial=gentle; return true; }
            var home=world==origin?primaryRadial:math.normalize(BinarySystem.Separation(world,origin,epoch));
            double alignment=math.dot(home,sun);
            var lateral=PlaneNormal(sun,home);
            var side=math.cross(lateral,sun);
            // A subsolar approach would otherwise need a very tight turn
            // just before capture. Offset that lane sideways for a broad arc.
            if(lateral.x*sun.x>0) lateral=-lateral;
            var bearing=math.normalize(math.lerp(side,lateral,math.smoothstep(.06,.5,alignment)));
            radial=.8*sun+.6*bearing;
            if(math.abs(radial.x)>.94) radial=.8*sun+.6*lateral;
            // No shadow reaches this globe before the ship has settled in.
            var neighbour=math.normalize(BinarySystem.Transit(world,epoch,out int blocker,out double miss));
            if(miss>.05) return true;
            lateral=PlaneNormal(sun,neighbour);
            side=math.cross(lateral,sun);

            // Approach around the eclipse shadow. Check sea level at entry
            // and downrange, including the slowest supported warp transit.
            radial=math.normalize(sun-1.28*side);
            if(math.abs(radial.x)>.96)
                radial=math.normalize(radial+(lateral.x*radial.x>0?-.32:.32)*lateral);
            var prograde=math.normalize(new double3(0,-radial.z,radial.y));
            var downrange=math.normalize(radial+.17*prograde);
            bool Lit(double3 up,double t,double height=0)
            {
                var position=BinarySystem.Centre(world,t)+(OceanWorld.RadiusOf(world)+height)*up;
                return SolarSystem.At(position,t).Visibility>.99f;
            }
            // The shadow of a wider world can cover all of this one for hours.
            // No other point would be lit, so arrive in the dark.
            return OceanWorld.RadiusOf(blocker)>OceanWorld.RadiusOf(world) ||
                Lit(radial,epoch) && Lit(radial,epoch+70) &&
                Lit(radial,epoch+70,ProximityFlight.OrbitHeightOf(world)) &&
                Lit(downrange,epoch+180) && Lit(downrange,epoch+250);
        }

        static Orbit Insertion(double3 radial,int world,double3 tangent)
        {
            var orbit=new Orbit(math.atan2(radial.z,radial.y),math.asin(math.clamp(radial.x,-1,1)),world);
            if(math.lengthsq(tangent)>0) orbit.CaptureCourse(tangent);
            // Unmarked planets enter northbound, moons join the stream of rubble.
            else if(OceanWorld.Parent(world)>=0)
                orbit.CaptureCourse(math.cross(BinarySystem.Pole,radial));
            return orbit;
        }

        public bool Begin(Orbit path,Quaternion orientation)
        {
            int destination=TargetFor(path.World);
            if(Active || !Clear || !Aligned) return false;
            if(OrbitalHop)
            {
                if(!HopCourse(path,out var tangent,out double arc)) return false;
                var up=math.normalize(path.RelativePosition);
                math.sincos(arc,out double s,out double c);
                arrival=Insertion(up*c+tangent*s,destination,tangent*c-up*s);
            }
            else
            {
                if(!Bound(path.World) || !Daylight(path.World,destination,path.Epoch,out var radial,out var tangent)) return false;
                arrival=Insertion(radial,destination,tangent);
            }
            clock=initialRoll=0;
            Position(path);
            var aligned=Quaternion.FromToRotation(orientation*Vector3.forward,Course)*orientation;
            initialRoll=Vector3.SignedAngle(Orientation*Vector3.up,aligned*Vector3.up,Course);
            Orientation=aligned;
            // A far world is farther away, but not by a coffee break. The longest
            // burn stays inside the battery reserve.
            duration=travel<31000 ? travel/LaneKm : Mathf.Lerp(30,58,Mathf.InverseLerp(80000,530000,travel));
            TakeSides(path);
            // A local recapture may start only a few kilometres above the
            // shell. Limit launch acceleration to fit that first turn.
            if(OrbitalHop) duration=Mathf.Max(4,travel/500);
            else if(destination==path.World)
                duration=Mathf.Max(duration,.7f*Mathf.Sqrt(travel*1000/(float)(path.Altitude-ProximityFlight.OrbitHeightOf(destination))));
            // The crossing to a satellite is short. Keep it long enough to see.
            else duration=Mathf.Max(duration,15);
            Active=true;
            return true;
        }

        public Orbit Drop(Orbit path)
        {
            if(!Active) return path;
            var released=path.Release(BarycentricPosition,Course,arrival.World,OrbitalHop);
            Orientation=released.FrameChange*Orientation;
            Course=Orientation*Vector3.forward;
            Active=OrbitalHop=false;
            HomeRadius=0;
            forecast=null;
            SetFrame(released);
            OceanWorld.World=released.World;
            Clear=Aligned=WaitRequired=CanWait=Eclipsed=false;
            return released;
        }

        // Measure both endpoint velocities as fractions of the lane per trip.
        // A smooth transition between them covers their mean. The field adds
        // the remaining distance, with a third each for spool, cruise and fade.
        (double fraction,double rate) Timing(Orbit path,double startMetres,double endMetres)
        {
            if(clock==0) return (0,path.Speed/startMetres);
            double t=(double)clock/duration;
            double end=arrival.Speed*duration/endMetres;
            // Limit extreme overspeed on short legs to keep progress monotone.
            double start=math.min(path.Speed*duration/startMetres,2-end);
            double field=1-.5*(start+end);

            // Integrate the quintic ramp so the instrument and the actual
            // displacement match. The field speed peaks at 1.5 times its mean.
            const double ramp=1.0/3;
            double edge=math.min(t,1-t),x=edge/ramp;
            double speed=x>=1 ? 1 : x*x*x*(10-15*x+6*x*x);
            double distance=x>=1 ? edge-ramp*.5 : ramp*x*x*x*x*(2.5-3*x+x*x);
            distance/=1-ramp;
            double fraction=t*(start+(end-start)*t*t*(1-.5*t))+field*(t<.5 ? distance : 1-distance);
            double rate=start+(end-start)*t*t*(3-2*t)+field*speed/(1-ramp);
            return (math.saturate(fraction),rate/duration);
        }

        void OrbitalPosition(Orbit path)
        {
            var start=math.normalize(path.RelativePosition);
            var end=math.normalize(arrival.RelativePosition);
            double angle=math.acos(math.clamp(math.dot(start,end),-1,1));
            var tangent=math.cross(PlaneNormal(start,end),start);
            double origin=math.length(path.RelativePosition);
            double arc=angle*CaptureKm(path.World)*1000;
            var (progress,rate)=Timing(path,angle*origin,arc);
            math.sincos(angle*progress,out double s,out double c);
            var radial=start*c+tangent*s;
            var along=tangent*c-start*s;
            // Join the orbital shell smoothly. Differentiate the radius as
            // well as the bearing so the flight deck follows the actual climb.
            double entry=math.min(1,450000.0/1700000/angle);
            double t=math.min(1,progress/entry);
            double delta=ProximityFlight.OrbitHeightOf(path.World)-path.Altitude;
            double radius=origin+delta*math.smoothstep(0,1,t);
            double slope=delta*6*t*(1-t)/(entry*angle*radius);
            var course=math.normalize(along+slope*radial);
            var up=math.normalize(radial-slope*along);
            RenderCourse(path,progress,radius*radial,radius*radial,course,up,
                math.length(new double2(arc,delta)),rate*angle*radius*math.sqrt(1+slope*slope));
        }

        void Position(Orbit path)
        {
            if(OrbitalHop) { OrbitalPosition(path); return; }
            var companion=BinarySystem.Separation(path.World,arrival.World,path.Epoch);
            var offset=path.RelativePosition-companion;
            double range=math.length(offset);
            var inbound=offset/range;
            var goal=math.normalize(arrival.RelativePosition);
            // The plane through the incoming and final radials, parallel to
            // the final course, cuts out a circle tangent to the capture orbit.
            // Its far side is east of a northbound one. Measure arc length on
            // the unit sphere.
            var east=math.cross(goal,arrival.Heading);
            // Directly above the insertion point the tangent circle
            // collapses. Fly a broad approach around that point instead,
            // blending out the initial offset before the prograde exit.
            // Use the launch bearing so this choice cannot flip in flight.
            var launch=path.RelativePosition-BinarySystem.Separation(path.World,arrival.World,path.Epoch-clock);
            bool overhead=math.lengthsq(math.normalize(launch)-goal)<.09;
            var gap=inbound-goal;
            var pole=overhead ? math.normalize(goal+.32*east)
                : math.normalize(east*(.5*math.lengthsq(gap))+goal*math.dot(gap,east));
            var center=pole*math.dot(pole,goal);
            var arm=(overhead?goal:inbound)-center;
            double ring=math.length(arm);
            var across=math.cross(pole,arm);
            double sweep=overhead?0:math.atan2(math.dot(across,goal-center),math.dot(arm,goal-center));
            if(sweep<=0) sweep+=2*System.Math.PI;
            double angle=sweep*ring;

            // Stay on the original sightline until a circular turn tangent
            // to both the approach and the capture sphere. The turn centre
            // is (R+rho) from the planet, so rho=(R+rho)*sin(join).
            // Any remaining angle follows the 145 km shell, never a chord.
            double radius=CaptureKm(arrival.World)*1000;
            double join=math.min(angle,math.min(System.Math.PI/3,2*math.atan(range/radius)-System.Math.PI/2));
            double sine=math.sin(join);
            double rho=radius*sine/(1-sine);
            double entry=(radius+rho)*math.cos(join);
            double lead=range-entry;
            double turn=rho*(System.Math.PI/2-join);
            double length=lead+turn+radius*(angle-join);
            var (progress,rate)=Timing(path,length,length);
            double along=progress*length;
            double heading=0,radialSpeed=-1,sideSpeed=0;
            double3 bow=default,lean=default;
            if(along<=lead)
            {
                for(int body=0;body<Ephemeris.Bodies;body++)
                {
                    if(body==path.World || body==arrival.World) continue;
                    bow+=Bow(body,offset,-inbound,along,lead,BinarySystem.Separation(arrival.World,body,path.Epoch),out var slope);
                    lean+=slope;
                }
                range-=along;
            }
            else if(along<lead+turn)
            {
                double a=(along-lead)/rho;
                double x=entry-rho*math.sin(a),y=rho*(1-math.cos(a));
                heading=math.atan2(y,x);
                range=math.sqrt(x*x+y*y);
                radialSpeed=-math.cos(a+heading);
                sideSpeed=math.sin(a+heading);
            }
            else
            {
                heading=join+(along-lead-turn)/radius;
                range=radius;
                radialSpeed=0;
                sideSpeed=1;
            }

            // Rotate the tangent and radial at the same rate as the actual
            // displacement. Roll out gradually into a level forward capture.
            math.sincos(heading/ring,out double s,out double c);
            var radial=center+arm*c+across*s;
            var tangent=(across*c-arm*s)/ring;
            if(overhead)
            {
                double t=heading/angle;
                var point=radial+gap*(1-math.smoothstep(0,1,t));
                radial=math.normalize(point);
                // Differentiate the blended point on the unit sphere so
                // the nose follows the track through the entry turn.
                tangent-=gap*(6*t*(1-t)/angle);
                tangent-=radial*math.dot(radial,tangent);
                sideSpeed*=math.length(tangent)/math.length(point);
                tangent=math.normalize(tangent);
            }
            offset=range*radial+bow;
            var course=math.normalize(radial*radialSpeed+tangent*sideSpeed+lean);
            var up=radial*sideSpeed-tangent*radialSpeed;
            up=math.normalize(up-course*math.dot(up,course));
            RenderCourse(path,progress,companion+offset,offset,course,up,length,rate*length*math.sqrt(1+math.lengthsq(lean)));
        }

        void RenderCourse(Orbit path,double fraction,double3 ship,double3 offset,double3 course,double3 up,double length,double speed)
        {
            progress=(float)fraction;
            speedKm=(float)(speed*.001);
            BarycentricPosition=BinarySystem.Centre(path.World,path.Epoch)+ship;
            var home=path.Local(-ship)*.001f;
            var target=path.Local(-offset)*.001f;
            Departure=home.normalized;
            HomeRadius=RadiusAt(path.World,home.magnitude);
            Target=target.normalized;
            Course=path.Local(course).normalized;
            float roll=initialRoll*(1-Mathf.SmoothStep(0,1,progress));
            Orientation=Quaternion.AngleAxis(roll,Course)*Quaternion.LookRotation(Course,path.Local(up));
            TargetRadius=RadiusAt(arrival.World,target.magnitude);
            travel=(float)(length*.001);
            DistanceKm=(float)(length*.001*(1-fraction));
        }

        public Orbit Advance(Orbit path,float dt,double? epoch=null)
        {
            if(!Active || dt<=0 || !float.IsFinite(dt)) return path;
            if(epoch.HasValue && (!double.IsFinite(epoch.Value) || epoch.Value<path.Epoch)) return path;
            path.Arrive(epoch??path.Epoch+dt);
            clock=Mathf.Min(clock+dt,duration);
            Position(path);
            if(clock<duration) return path;
            Active=false;
            HomeRadius=0;
            arrival.Arrive(path.Epoch);
            forecast=null;
            OceanWorld.World=arrival.World;
            SetFrame(arrival);
            Course=arrival.LocalVelocity.normalized;
            Orientation=Quaternion.LookRotation(Course);
            OrbitalHop=false;
            return arrival;
        }
    }
}
