using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Angles and route readouts share the moving binary ephemeris used by
    // free flight. Convert to kilometres only at the instrument boundary.
    public sealed partial class Transfer
    {
        public const float WarpReserve=6;
        const float RadiusKm=(float)OceanWorld.Radius/1000;
        const float CaptureKm=RadiusKm+ProximityFlight.OrbitHeight/1000;
        Orbit forecast;
        double predictedAt,clearAt;
        float travel,clock,duration;
        Quaternion launch,capture;
        Orbit arrival;
        internal CourierManifest Freight;

        int selected=-1;
        int TargetFor(int world) => selected<0 || selected==world ? BinarySystem.Next(world) : selected;
        public int TargetWorld => TargetFor(OceanWorld.World);
        public string Origin => OceanWorld.Name(OceanWorld.World);
        public string Destination => OceanWorld.Name(TargetWorld);

        public bool Select(int world)
        {
            if((uint)world>=OceanWorld.WorldCount || world==OceanWorld.World || Active || Assisting || Waiting)
                return false;
            selected=world;
            forecast=null;
            Clear=Eclipsed=Aligned=CanWait=WaitRequired=false;
            WaitSeconds=float.PositiveInfinity;
            TargetRadius=DistanceKm=0;
            Target=default;
            return true;
        }
        public bool Active {get; private set;}
        public bool Assisting {get; private set;}
        public bool Waiting {get; private set;}
        public bool WaitRequired {get; private set;}
        public bool CanWait {get; private set;}
        public float WaitSeconds {get; private set;}
        public bool Returning {get; private set;}
        public Vector2 Error {get; private set;}
        public bool Clear {get; private set;}
        public bool Eclipsed {get; private set;}
        public bool Aligned {get; private set;}
        public float Progress => Active?Mathf.SmoothStep(0,1,clock/duration):0;
        public float SecondsLeft => !Active?0:Returning?clock:duration-clock;
        public float SpeedKm => !Active?0:6*(travel/duration)*(clock/duration)*(1-clock/duration);
        public float DistanceKm {get; private set;}
        public Vector3 Target {get; private set;}
        public Vector3 Course {get; private set;}
        public float TargetRadius {get; private set;}
        public Vector3 Departure {get; private set;}
        public float HomeRadius {get; private set;}
        public double3 BarycentricPosition {get; private set;}
        public Quaternion Orientation => Quaternion.Slerp(launch,capture,
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(.69f,1,clock/duration)));

        static float RadiusAt(float distance) => Mathf.Asin(Mathf.Clamp01(RadiusKm/distance))*Mathf.Rad2Deg;

        public void Track(double latitude,double longitude,float altitude)
        {
            var separation=BinarySystem.Separation(OceanWorld.World,TargetWorld,BinarySystem.Time)*.001;
            var d=new Vector3((float)separation.x,(float)separation.y,(float)separation.z);
            CanWait=WaitRequired=Aligned=Eclipsed=false;
            WaitSeconds=float.PositiveInfinity;
            float a=(float)latitude,b=(float)longitude;
            float yz=d.y*Mathf.Cos(b)+d.z*Mathf.Sin(b);
            var local=new Vector3(d.x*Mathf.Cos(a)-yz*Mathf.Sin(a),
                d.x*Mathf.Sin(a)+yz*Mathf.Cos(a)-RadiusKm-altitude*.001f,
                -d.y*Mathf.Sin(b)+d.z*Mathf.Cos(b));
            Target=local.normalized;
            TargetRadius=RadiusAt(local.magnitude);
            DistanceKm=local.magnitude-CaptureKm;
            Clear=Unobstructed(OceanWorld.World,altitude,Target.y,local.magnitude);
        }

        internal static Vector2 SteeringError(Vector3 target,Vector2 attitude)
        {
            float yaw=Mathf.Atan2(target.x,target.z)*Mathf.Rad2Deg;
            float elevation=Mathf.Asin(Mathf.Clamp(target.y,-1,1))*Mathf.Rad2Deg;
            return new(Mathf.DeltaAngle(attitude.x,yaw),attitude.y+elevation);
        }

        public void Observe(Orbit path,Vector2 attitude)
        {
            if(Active) return;
            int destination=TargetFor(path.World);
            var start=path.Local(BinarySystem.Separation(path.World,destination,path.Epoch)-path.RelativePosition)*.001f;
            Target=start.normalized;
            TargetRadius=RadiusAt(start.magnitude);
            HomeRadius=0;
            DistanceKm=travel=start.magnitude-CaptureKm;
            Error=SteeringError(Target,attitude);
            var forward=Quaternion.Euler(attitude.y,attitude.x,0)*Vector3.forward;
            Aligned=Vector3.Dot(forward,Target)>=Mathf.Cos(6*Mathf.Deg2Rad);
            float altitude=(float)path.Altitude;
            bool visible=Unobstructed(path.World,altitude,Target.y,start.magnitude) &&
                LaneClear(path.World,destination,path.BarycentricPosition,path.Epoch);
            Eclipsed=visible && !Daylight(path.World,destination,path.Epoch,out _);
            Clear=visible && !Eclipsed;
            // A full yaw and pitch reversal at 36 degrees/s plus settling
            // takes up to nine seconds. Forecast the closing edge so the
            // pilot can choose a wait before the lane disappears mid-turn.
            const float turn=9;
            var step=(path.LocalVelocity+.5f*turn*path.LocalGravity)*(turn*.001f);
            var future=Vector3.up*(RadiusKm+altitude*.001f)+step;
            var target=path.Local(BinarySystem.Separation(path.World,destination,path.Epoch+turn))*.001f;
            var sightline=target-future;
            float sine=Vector3.Dot(future.normalized,sightline.normalized);
            WaitRequired=!Clear || !Aligned && (!Unobstructed(path.World,(future.magnitude-RadiusKm)*1000,sine,sightline.magnitude)
                || !LaneClear(path.World,destination,BinarySystem.Centre(path.World,path.Epoch+turn)+
                    path.RelativePosition+(path.BarycentricVelocity-BinarySystem.Velocity(path.World,path.Epoch))*turn,path.Epoch+turn));
            if(!WaitRequired) forecast=null;
            WaitSeconds=WaitRequired?Forecast(path):0;
            CanWait=WaitRequired && float.IsFinite(WaitSeconds);
        }

        // Predict the far limb on a disposable trajectory. Coarse steps only
        // inform the countdown. Flight checks the actual line of sight each tick.
        float Forecast(Orbit path)
        {
            if(!path.OrbitSafe) { forecast=null; return float.PositiveInfinity; }
            if(path!=forecast || path.Epoch-predictedAt>=30 || path.Epoch>=clearAt)
            {
                forecast=path;
                predictedAt=path.Epoch;
                clearAt=double.PositiveInfinity;
                var sample=path.Preview();
                // Rime's 145 km orbit takes about 8,735 seconds. Forecast
                // beyond one full circuit on every world.
                for(int t=10;t<=9600;t+=10)
                {
                    sample.Propagate(10,5);
                    if(sample.World!=path.World || !sample.OrbitSafe) break;
                    int destination=TargetFor(sample.World);
                    var ray=BinarySystem.Separation(sample.World,destination,sample.Epoch)-sample.RelativePosition;
                    float sine=(float)math.dot(math.normalize(sample.RelativePosition),math.normalize(ray));
                    if(!Unobstructed(sample.World,(float)sample.Altitude,sine,(float)math.length(ray)*.001f)) continue;
                    if(!LaneClear(sample.World,destination,sample.BarycentricPosition,sample.Epoch) ||
                        !Daylight(sample.World,destination,sample.Epoch,out _)) continue;
                    clearAt=sample.Epoch;
                    break;
                }
            }
            return (float)(clearAt-path.Epoch);
        }

        // The approach curves only inside 7,000 km of its destination,
        // well inside the nearest neighbour's orbit. Test the remaining
        // line segment against both intervening planets and the star.
        static bool LaneClear(int origin,int target,double3 start,double epoch)
        {
            var ray=BinarySystem.Centre(target,epoch)-start;
            double distance2=math.lengthsq(ray);
            if(distance2<=0) return false;
            bool Intersects(double3 body,double radius)
            {
                double3 offset=body-start;
                double along=math.saturate(math.dot(offset,ray)/distance2);
                return math.lengthsq(offset-ray*along)<radius*radius;
            }
            // Cover relative motion during a crossing or a last-second reversal.
            const double margin=250000;
            for(int body=0;body<OceanWorld.WorldCount;body++)
                if(body!=origin && body!=target &&
                    Intersects(BinarySystem.Centre(body,epoch),OceanWorld.Radius+Squall.TopFor(body)+margin))
                    return false;
            return !Intersects(SolarSystem.Centre(epoch),SolarSystem.Radius+margin);
        }

        static bool Unobstructed(int world,float altitude,float sine,float range)
        {
            // On an escape track the home planet can lie behind the target.
            // Test only the finite segment ending at the capture point.
            float atmosphere=RadiusKm+Squall.TopFor(world)*.001f;
            float radius=RadiusKm+altitude*.001f;
            if(radius<atmosphere || range<=CaptureKm) return false;
            // The fastest companion sweeps .0034 radians during a full
            // crossing and reversal. Leave angular clearance at the limb
            // so a moving target cannot pull a tangent lane into the air.
            float edge=sine-.004f;
            return edge>=0 || -radius*sine>=range-CaptureKm ||
                radius*radius*(1-edge*edge)>atmosphere*atmosphere;
        }

        public bool RequestAssist(Expedition game)
        {
            if(Active || Assisting || game.Seat!=Expedition.Station.Helm || !CanAssist(game)) return false;
            forecast=null;
            Observe(game.Path,game.Attitude);
            if(Clear && Aligned || WaitRequired && !CanWait) return false;
            Waiting=WaitRequired;
            game.SetFastOrbit(Waiting);
            Assisting=true;
            return true;
        }

        static bool CanAssist(Expedition game) =>
            game.InOrbit && !game.DoorOpen && game.DriveReady && game.Throttle>=.2f &&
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
            if(pilotOverride || !CanAssist(game) || (Waiting ? WaitRequired && !CanWait : !Clear))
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

        // Select a real sunlit point on the destination, never a different
        // lighting epoch. Bias towards the incoming limb to keep the turn short.
        bool Daylight(int origin,int world,double epoch,out double3 radial)
        {
            if (FreightRoute.Insertion(FreightRoute.ForWorld(Freight, world), world, out radial)) return true;
            var sun=math.normalize(SolarSystem.Centre(epoch)-BinarySystem.Centre(world,epoch));
            var home=math.normalize(BinarySystem.Separation(world,origin,epoch));
            double alignment=math.dot(home,sun);
            var lateral=PlaneNormal(sun,home);
            var side=math.cross(lateral,sun);
            // A subsolar approach would otherwise need a very tight turn
            // just before capture. Offset that lane sideways for a broad arc.
            if(lateral.x*sun.x>0) lateral=-lateral;
            var bearing=math.normalize(math.lerp(side,lateral,math.smoothstep(.06,.5,alignment)));
            radial=.8*sun+.6*bearing;
            if(math.abs(radial.x)>.94) radial=.8*sun+.6*lateral;
            var neighbour=math.normalize(BinarySystem.Transit(world,epoch));
            if(math.dot(neighbour,sun)<.98) return true;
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
                var position=BinarySystem.Centre(world,t)+(OceanWorld.Radius+height)*up;
                return SolarSystem.At(position,t).Visibility>.99f;
            }
            return Lit(radial,epoch) && Lit(radial,epoch+70) &&
                Lit(radial,epoch+70,ProximityFlight.OrbitHeight) &&
                Lit(downrange,epoch+180) && Lit(downrange,epoch+250);
        }

        public bool Begin(Orbit path,Quaternion orientation,float throttle)
        {
            int destination=TargetFor(path.World);
            if(Active || !Clear || !Aligned || !float.IsFinite(throttle) || throttle<.2f ||
                !Daylight(path.World,destination,path.Epoch,out var radial)) return false;
            FreightRoute.FocusCourse(Freight, destination);
            launch=orientation;
            arrival=new Orbit(math.atan2(radial.z,radial.y),math.asin(math.clamp(radial.x,-1,1)),destination);
            capture=Quaternion.LookRotation(path.Local(arrival.PlanetFrame(Vector3.forward)),path.Local(radial));
            clock=0;
            Returning=false;
            Position(path,0);
            // On a long crossing extend the warp field in cruise, keeping
            // its burn inside the same battery reserve as a local crossing.
            duration=Mathf.Min(travel,31000)/Mathf.Lerp(420,1120,Mathf.Clamp01(throttle));
            Active=true;
            return true;
        }

        public void Reverse()
        {
            if(Active) Returning=!Returning;
        }

        void Position(Orbit path,float progress)
        {
            var companion=BinarySystem.Separation(path.World,arrival.World,path.Epoch);
            var offset=path.RelativePosition-companion;
            double range=math.length(offset);
            var inbound=offset/range;
            var goal=math.normalize(arrival.RelativePosition);
            double cosine=math.clamp(math.dot(inbound,goal),-1,1);
            double angle=math.acos(cosine);
            var across=math.cross(PlaneNormal(inbound,goal),inbound);

            // Stay on the original sightline until a circular turn tangent
            // to both the approach and the capture sphere. The turn centre
            // is (R+rho) from the planet, so rho=(R+rho)*sin(join).
            // Any remaining angle follows the 145 km shell, never a chord.
            const double radius=CaptureKm*1000;
            double join=math.min(angle,math.min(math.PI/3,2*math.atan(range/radius)-math.PI/2));
            double sine=math.sin(join);
            double rho=radius*sine/(1-sine);
            double entry=(radius+rho)*math.cos(join);
            double lead=range-entry;
            double turn=rho*(math.PI/2-join);
            double length=lead+turn+radius*(angle-join);
            double along=progress*length;
            var course=-inbound;
            if(along<=lead)
                offset-=inbound*along;
            else if(along<lead+turn)
            {
                double a=(along-lead)/rho;
                offset=(entry-rho*math.sin(a))*inbound+rho*(1-math.cos(a))*across;
                course=-math.cos(a)*inbound+math.sin(a)*across;
            }
            else
            {
                double a=join+(along-lead-turn)/radius;
                offset=radius*(math.cos(a)*inbound+math.sin(a)*across);
                course=-math.sin(a)*inbound+math.cos(a)*across;
            }

            var ship=companion+offset;
            BarycentricPosition=BinarySystem.Centre(path.World,path.Epoch)+ship;
            var home=path.Local(-ship)*.001f;
            var target=path.Local(-offset)*.001f;
            Departure=home.normalized;
            HomeRadius=RadiusAt(home.magnitude);
            Target=target.normalized;
            Course=path.Local(course).normalized;
            TargetRadius=RadiusAt(target.magnitude);
            travel=(float)(length*.001);
            DistanceKm=travel*(Returning?progress:1-progress);
        }

        public Orbit Advance(Orbit path,float dt)
        {
            if(!Active || dt<=0 || !float.IsFinite(dt)) return path;
            path.Arrive(path.Epoch+dt);
            clock=Mathf.Clamp(clock+(Returning?-dt:dt),0,duration);
            Position(path,Progress);
            if(Returning?clock>0:clock<duration) return path;
            Active=false;
            HomeRadius=0;
            if(!Returning)
            {
                arrival.Arrive(path.Epoch);
                selected=path.World;
                forecast=null;
                OceanWorld.World=arrival.World;
                path=arrival;
            }
            Returning=false;
            return path;
        }
    }
}
