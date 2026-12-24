using UnityEngine;

namespace Heliopause
{
    // The worlds have fixed centres in a shared frame. Kilometres here keep
    // the transfer geometry separate from metre-scale surface physics.
    public sealed class Transfer
    {
        public const float WarpReserve=6;
        const float RadiusKm=(float)OceanWorld.Radius/1000;
        const float CaptureKm=RadiusKm+ProximityFlight.OrbitHeight/1000;
        static readonly Vector3 Separation=new(6750,7950,22600);
        Vector3 start, course;
        float travel,clock,duration;
        Quaternion launch,capture;
        Orbit arrival;

        public string Origin => OceanWorld.World==0?"VESPER":"OCHRE";
        public string Destination => OceanWorld.World==0?"OCHRE":"VESPER";
        public bool Active {get; private set;}
        public bool Assisting {get; private set;}
        public bool Waiting {get; private set;}
        public bool WaitRequired {get; private set;}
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
        public Quaternion Orientation => Quaternion.Slerp(launch,capture,
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(.69f,1,clock/duration)));

        static float RadiusAt(float distance) => Mathf.Asin(Mathf.Clamp01(RadiusKm/distance))*Mathf.Rad2Deg;

        public void Track(double latitude,double longitude,float altitude)
        {
            Vector3 d=OceanWorld.World==0?Separation:-Separation;
            float a=(float)latitude,b=(float)longitude;
            float yz=d.y*Mathf.Cos(b)+d.z*Mathf.Sin(b);
            var local=new Vector3(d.x*Mathf.Cos(a)-yz*Mathf.Sin(a),
                d.x*Mathf.Sin(a)+yz*Mathf.Cos(a)-RadiusKm-altitude*.001f,
                -d.y*Mathf.Sin(b)+d.z*Mathf.Cos(b));
            Target=local.normalized;
            TargetRadius=RadiusAt(local.magnitude);
            DistanceKm=local.magnitude-CaptureKm;
            Clear=Unobstructed(altitude,Target.y);
        }

        public void Observe(Orbit path,Vector2 attitude)
        {
            if(Active) return;
            start=path.Local(OceanWorld.World==0?Separation:-Separation)
                   -Vector3.up*(RadiusKm+(float)path.Altitude*.001f);
            Target=start.normalized;
            TargetRadius=RadiusAt(start.magnitude);
            HomeRadius=0;
            DistanceKm=travel=start.magnitude-CaptureKm;
            float yaw=Mathf.Atan2(Target.x,Target.z)*Mathf.Rad2Deg;
            float elevation=Mathf.Asin(Mathf.Clamp(Target.y,-1,1))*Mathf.Rad2Deg;
            Error=new(Mathf.DeltaAngle(attitude.x,yaw),attitude.y+elevation);
            var forward=Quaternion.Euler(attitude.y,attitude.x,0)*Vector3.forward;
            Aligned=Vector3.Dot(forward,Target)>=Mathf.Cos(6*Mathf.Deg2Rad);
            float altitude=(float)path.Altitude;
            Clear=Unobstructed(altitude,Target.y);
            // A full yaw and pitch reversal at 36 degrees/s plus settling
            // takes up to nine seconds. Forecast the closing edge so the
            // pilot can choose a wait before the lane disappears mid-turn.
            const float turn=9;
            var step=(path.LocalVelocity-Vector3.up*(.5f*turn*Orbit.GravityAt(altitude)))*(turn*.001f);
            var future=Vector3.up*(RadiusKm+altitude*.001f)+step;
            float sine=Vector3.Dot(future.normalized,(start-step).normalized);
            WaitRequired=!Clear || !Aligned && !Unobstructed((future.magnitude-RadiusKm)*1000,sine);
        }

        static bool Unobstructed(float altitude,float sine)
        {
            // The ray's closest approach must be outside the atmosphere.
            float atmosphere=RadiusKm+Squall.AtmosphereTop*.001f;
            float radius=RadiusKm+altitude*.001f;
            if(radius<atmosphere) return false;
            return sine>=0 || radius*radius*(1-sine*sine)>atmosphere*atmosphere;
        }

        public bool RequestAssist(Expedition game)
        {
            if(Active || Assisting || game.Seat!=Expedition.Station.Helm || !CanAssist(game)) return false;
            Observe(game.Path,game.Attitude);
            if(Clear && Aligned)
            {
                game.HelmAction("Jump");
                return Active;
            }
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
            if(pilotOverride || !CanAssist(game) || !Waiting && !Clear)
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
            // Within the manual lock cone, finish pointing at the centre. The
            // controller has an 85 degree pitch stop near the orbital zenith.
            float pitch=Mathf.Clamp(game.Attitude.y-Error.y,-85,85)-game.Attitude.y;
            var correction=new Vector2(Error.x,pitch);
            if(Aligned && (correction.sqrMagnitude<1 || Target.y>Mathf.Sin(85*Mathf.Deg2Rad)))
            {
                Assisting=false;
                game.HelmAction("Jump");
                return;
            }
            demand=Vector2.ClampMagnitude(correction*Mathf.Min(2.65f,1/dt),36);
            bankDemand=Mathf.Clamp(-game.Bank*2,-42,42);
        }

        public bool Begin(Orbit path,Quaternion orientation,float throttle)
        {
            if(Active || !Clear || !Aligned || !float.IsFinite(throttle) || throttle<.2f) return false;
            course=Target;
            launch=orientation;
            // Insert at the point on the far world facing the departure site.
            Vector3 radial=path.PlanetFrame(-course);
            arrival=new Orbit(System.Math.Atan2(radial.z,radial.y),System.Math.Asin(Mathf.Clamp(radial.x,-1,1)));
            capture=Quaternion.LookRotation(path.Local(arrival.PlanetFrame(Vector3.forward)),-course);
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
            float along=travel*Progress;
            var home=-Vector3.up*(RadiusKm+(float)path.Altitude*.001f)-course*along;
            Departure=home.normalized;
            HomeRadius=RadiusAt(home.magnitude);
            TargetRadius=RadiusAt(start.magnitude-along);
            DistanceKm=Returning?along:travel-along;
        }

        public Orbit Advance(Orbit path,float dt)
        {
            if(!Active || dt<=0 || !float.IsFinite(dt)) return path;
            clock=Mathf.Clamp(clock+(Returning?-dt:dt),0,duration);
            Position(path);
            if(Returning?clock>0:clock<duration) return path;
            Active=false;
            HomeRadius=0;
            if(!Returning)
            {
                OceanWorld.World=1-OceanWorld.World;
                path=arrival;
            }
            Returning=false;
            return path;
        }
    }
}
