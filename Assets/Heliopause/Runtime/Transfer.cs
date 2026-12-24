using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Angles and route readouts share the moving binary ephemeris used by
    // free flight. Convert to kilometres only at the instrument boundary.
    public sealed class Transfer
    {
        public const float WarpReserve=6;
        const float RadiusKm=(float)OceanWorld.Radius/1000;
        const float CaptureKm=RadiusKm+ProximityFlight.OrbitHeight/1000;
        Orbit forecast;
        double predictedAt,clearAt;
        float travel,clock,duration;
        Quaternion launch,capture;
        Orbit arrival;

        public string Origin => OceanWorld.World==0?"VESPER":"OCHRE";
        public string Destination => OceanWorld.World==0?"OCHRE":"VESPER";
        public bool Active {get; private set;}
        public bool Assisting {get; private set;}
        public bool Waiting {get; private set;}
        public bool WaitRequired {get; private set;}
        public bool CanWait {get; private set;}
        public float WaitSeconds {get; private set;}
        public bool Returning {get; private set;}
        public Vector2 Error {get; private set;}
        public bool Clear {get; private set;}
        public bool Aligned {get; private set;}
        public float Progress => Active?Mathf.SmoothStep(0,1,clock/duration):0;
        public float SecondsLeft => !Active?0:Returning?clock:duration-clock;
        public float SpeedKm => !Active?0:6*(travel/duration)*(clock/duration)*(1-clock/duration);
        public float DistanceKm {get; private set;}
        public Vector3 Target {get; private set;}
        public float TargetRadius {get; private set;}
        public Vector3 Departure {get; private set;}
        public float HomeRadius {get; private set;}
        public double3 BarycentricPosition {get; private set;}
        public Quaternion Orientation => Quaternion.Slerp(launch,capture,
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(.69f,1,clock/duration)));

        static float RadiusAt(float distance) => Mathf.Asin(Mathf.Clamp01(RadiusKm/distance))*Mathf.Rad2Deg;

        public void Track(double latitude,double longitude,float altitude)
        {
            var separation=BinarySystem.Separation(OceanWorld.World,BinarySystem.Time)*.001;
            var d=new Vector3((float)separation.x,(float)separation.y,(float)separation.z);
            CanWait=WaitRequired=Aligned=false;
            WaitSeconds=float.PositiveInfinity;
            float a=(float)latitude,b=(float)longitude;
            float yz=d.y*Mathf.Cos(b)+d.z*Mathf.Sin(b);
            var local=new Vector3(d.x*Mathf.Cos(a)-yz*Mathf.Sin(a),
                d.x*Mathf.Sin(a)+yz*Mathf.Cos(a)-RadiusKm-altitude*.001f,
                -d.y*Mathf.Sin(b)+d.z*Mathf.Cos(b));
            Target=local.normalized;
            TargetRadius=RadiusAt(local.magnitude);
            DistanceKm=local.magnitude-CaptureKm;
            Clear=Unobstructed(altitude,Target.y,local.magnitude);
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
            var start=path.Local(BinarySystem.Separation(path.World,path.Epoch)-path.RelativePosition)*.001f;
            Target=start.normalized;
            TargetRadius=RadiusAt(start.magnitude);
            HomeRadius=0;
            DistanceKm=travel=start.magnitude-CaptureKm;
            Error=SteeringError(Target,attitude);
            var forward=Quaternion.Euler(attitude.y,attitude.x,0)*Vector3.forward;
            Aligned=Vector3.Dot(forward,Target)>=Mathf.Cos(6*Mathf.Deg2Rad);
            float altitude=(float)path.Altitude;
            Clear=Unobstructed(altitude,Target.y,start.magnitude);
            // A full yaw and pitch reversal at 36 degrees/s plus settling
            // takes up to nine seconds. Forecast the closing edge so the
            // pilot can choose a wait before the lane disappears mid-turn.
            const float turn=9;
            var step=(path.LocalVelocity+.5f*turn*path.LocalGravity)*(turn*.001f);
            var future=Vector3.up*(RadiusKm+altitude*.001f)+step;
            var target=path.Local(BinarySystem.Separation(path.World,path.Epoch+turn))*.001f;
            var sightline=target-future;
            float sine=Vector3.Dot(future.normalized,sightline.normalized);
            WaitRequired=!Clear || !Aligned && !Unobstructed((future.magnitude-RadiusKm)*1000,sine,sightline.magnitude);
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
                for(int t=10;t<=7200;t+=10)
                {
                    sample.Propagate(10,5);
                    if(sample.World!=path.World || !sample.OrbitSafe) break;
                    var ray=BinarySystem.Separation(sample.World,sample.Epoch)-sample.RelativePosition;
                    float sine=(float)math.dot(math.normalize(sample.RelativePosition),math.normalize(ray));
                    if(!Unobstructed((float)sample.Altitude,sine,(float)math.length(ray)*.001f)) continue;
                    clearAt=sample.Epoch;
                    break;
                }
            }
            return (float)(clearAt-path.Epoch);
        }

        static bool Unobstructed(float altitude,float sine,float range)
        {
            // On an escape track the home planet can lie behind the target.
            // Test only the finite segment ending at the capture point.
            float atmosphere=RadiusKm+Squall.AtmosphereTop*.001f;
            float radius=RadiusKm+altitude*.001f;
            if(radius<atmosphere) return false;
            return sine>=0 || -radius*sine>=range-CaptureKm ||
                radius*radius*(1-sine*sine)>atmosphere*atmosphere;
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
            game.InOrbit && !game.DoorOpen && game.EngineOn && game.Throttle>=.2f &&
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

        public bool Begin(Orbit path,Quaternion orientation,float throttle)
        {
            if(Active || !Clear || !Aligned || !float.IsFinite(throttle) || throttle<.2f) return false;
            launch=orientation;
            // Capture on the near side. The endpoints remain fixed in their
            // own planet frames while both centres orbit the barycentre.
            var radial=math.normalize(path.RelativePosition-BinarySystem.Separation(path.World,path.Epoch));
            arrival=new Orbit(System.Math.Atan2(radial.z,radial.y),System.Math.Asin(math.clamp(radial.x,-1,1)),1-path.World);
            capture=Quaternion.LookRotation(path.Local(arrival.PlanetFrame(Vector3.forward)),path.Local(radial));
            clock=0;
            duration=travel/Mathf.Lerp(420,1120,Mathf.Clamp01(throttle));
            Returning=false;
            Active=true;
            Position(path);
            return true;
        }

        public void Reverse()
        {
            if(Active) Returning=!Returning;
        }

        void Position(Orbit path)
        {
            var companion=BinarySystem.Separation(path.World,path.Epoch);
            var lane=companion+arrival.RelativePosition-path.RelativePosition;
            var ship=path.RelativePosition+lane*Progress;
            BarycentricPosition=BinarySystem.Centre(path.World,path.Epoch)+ship;
            var home=path.Local(-ship)*.001f;
            var target=path.Local(companion-ship)*.001f;
            Departure=home.normalized;
            HomeRadius=RadiusAt(home.magnitude);
            Target=target.normalized;
            TargetRadius=RadiusAt(target.magnitude);
            travel=(float)(math.length(lane)*.001);
            DistanceKm=travel*(Returning?Progress:1-Progress);
        }

        public Orbit Advance(Orbit path,float dt)
        {
            if(!Active || dt<=0 || !float.IsFinite(dt)) return path;
            path.Arrive(path.Epoch+dt);
            clock=Mathf.Clamp(clock+(Returning?-dt:dt),0,duration);
            Position(path);
            if(Returning?clock>0:clock<duration) return path;
            Active=false;
            HomeRadius=0;
            if(!Returning)
            {
                arrival.Arrive(path.Epoch);
                OceanWorld.World=arrival.World;
                path=arrival;
            }
            Returning=false;
            return path;
        }
    }
}
