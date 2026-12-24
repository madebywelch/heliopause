using UnityEngine;

namespace Heliopause
{
    // Metres in the local tangent frame. Weather transforms the surroundings by
    // the inverse pose, so the cabin remains a stable walking reference.
    public sealed class ProximityFlight
    {
        public const float OrbitHeight=145000;
        const float ContactBand=420;
        Orbit coast;
        public bool Active { get; private set; }
        // Keep sub-frame travel at orbital distances. Only convert to floats
        // when crossing into Unity's camera-relative transform or physics APIs.
        double east,altitudeMetres,north;
        public double Latitude => east/OceanWorld.Radius;
        public double Longitude => north/OceanWorld.Radius;
        public Vector3 Position => new((float)east,(float)altitudeMetres,(float)north);
        public Vector3 Velocity { get; private set; }
        public float CourseChange { get; private set; }
        public float Clearance { get; private set; }
        public float ContactSpeed { get; private set; }
        public float Impact { get; private set; }
        public bool Offshore { get; private set; }
        readonly HullSweep hull=new();
        readonly SeaState sea=new();
        Vector2 heel,heelRate,incline;
        public Quaternion SeaRotation => heel.sqrMagnitude==0 ? Quaternion.identity : Quaternion.Euler(heel.x,0,heel.y);
        public float WaveHeight { get; private set; }
        float elevation;
        MeshCollider shelf;
        public Vector3 GroundNormal => Offshore?Vector3.up:groundNormal;
        public Vector3 HoldNormal { get; private set; }=Vector3.up;
        public Vector3 HoldJets { get; private set; }
        bool lifting,settling;
        public bool Lifting => lifting;
        Vector3 groundNormal=Vector3.up;

        public void Lift()
        {
            if(settling) return;
            lifting=!Active;
            if(lifting) HoldNormal=GroundNormal;
            Active=true;
        }

        public void ManualEntry(Orbit path)
        {
            ManualEntry(path.Latitude,path.Angle,path.Altitude,path.LocalVelocity);
            coast=path;
        }

        public void ManualEntry(float altitude,double angle,float speed) =>
            ManualEntry(0,angle,altitude,new Vector3(0,-6,speed));

        public void ManualEntry(double latitude,double longitude,double altitude,Vector3 velocity)
        {
            coast=null;
            ResetTrim();
            altitudeMetres=altitude;
            east=latitude*OceanWorld.Radius;
            north=longitude*OceanWorld.Radius;
            Velocity=velocity;
            Clearance=(float)altitude;
            Offshore=false;
            WaveHeight=0;
            heel=heelRate=incline=Vector2.zero;
            Active=true;
            lifting=settling=false;
        }

        // Transfer ownership of the propagated orbit. Reconstructing it at
        // the previous frame time would lose the last step at the boundary.
        public Orbit Exit()
        {
            var path=coast ?? new Orbit(this);
            coast=null;
            ResetTrim();
            Active=lifting=settling=Offshore=false;
            Velocity=Vector3.zero;
            return path;
        }

        void Surface(Expedition game,Quaternion prior)
        {
            if(Position.y>ContactBand) { elevation=0; return; }
            var p=OceanWorld.Point(Latitude,Longitude);
            bool home=OceanWorld.World==0 && p.sqrMagnitude<OceanWorld.ShelfRadius*OceanWorld.ShelfRadius;
            groundNormal=Vector3.up;
            if(home && game.weather.landscape.gameObject.activeInHierarchy)
            {
                if(!shelf) shelf=game.weather.landscape.Find("Basalt shelf/Tide pools").GetComponent<MeshCollider>();
                var up=Quaternion.Inverse(prior)*Vector3.up;
                if(shelf.Raycast(new Ray(up*12,-up),out var hit,ContactBand+20))
                {
                    float ground=Position.y+12-hit.distance;
                    if(ground>=OceanWorld.Waterline(east,north)-OpenOcean.Draft)
                    {
                        elevation=ground+1.096f;
                        groundNormal=prior*hit.normal;
                        Offshore=false;
                        return;
                    }
                }
            }
            Offshore=!OceanWorld.TryLand(east,north,out elevation,out groundNormal);
            if(Offshore) elevation=OceanWorld.Waterline(east,north);
        }

        // Integrate displacement over the waterplane. A crest under the bow
        // creates pitch and one under the beam creates roll, at the same phase
        // and bearing as the mesh. Short ripples cancel across the hull.
        void Waterplane(Expedition game)
        {
            sea.Sample(east,north,game.weather.Airflow,Time.timeAsDouble);
            var bearing=Quaternion.Euler(0,game.Attitude.x,0);
            var f=bearing*new Vector3(0,0,4.9f);
            var r=bearing*new Vector3(1.85f,0,0);
            float fl=sea.Surface(f-r), fr=sea.Surface(f+r);
            float al=sea.Surface(-f-r), ar=sea.Surface(-f+r);
            float bow=sea.Surface(f), stern=sea.Surface(-f);
            float port=sea.Surface(-r), starboard=sea.Surface(r);
            WaveHeight=(fl+fr+al+ar+2*(bow+stern+port+starboard)+4*sea.Surface(Vector3.zero))/16;
            float pitch=Mathf.Atan((al+ar-fl-fr+2*(stern-bow))/(4*9.8f));
            float roll=Mathf.Atan((fr+ar-fl-al+2*(starboard-port))/(4*3.7f));
            incline=new Vector2(pitch,roll)*Mathf.Rad2Deg;
        }

        // Keep the angular momentum at liftoff and let the stabilizers
        // level the craft gradually. Roll responds faster than pitch.
        void RightingMoment(Vector2 target,float step)
        {
            heelRate.x+=((target.x-heel.x)*9-3.9f*heelRate.x)*step;
            heelRate.y+=((target.y-heel.y)*13-4.2f*heelRate.y)*step;
            heel+=heelRate*step;
        }

        void Float(Expedition game,float dt)
        {
            float previous=WaveHeight;
            var previousIncline=incline;
            Waterplane(game);
            float rise=Mathf.Clamp((WaveHeight-previous)/dt,-3,3);
            var v=Velocity;
            float height=Position.y;
            // Water damping acts relative to the moving column.
            for(float left=dt;left>0;left-=1f/120)
            {
                float t=Mathf.Min(left,1f/120);
                float phase=(dt-left+t)/dt;
                float immersion=Mathf.Lerp(previous,WaveHeight,phase)-height;
                float slip=v.y-.68f*rise;
                v.y+=(immersion*9.6f-3.45f*slip-.065f*slip*Mathf.Abs(slip))*t;
                v.x*=Mathf.Exp(-2.7f*t);
                v.z*=Mathf.Exp(-2.7f*t);
                east+=v.x*t;
                north+=v.z*t;
                height+=v.y*t;
                RightingMoment(Vector2.Lerp(previousIncline,incline,phase),t);
            }
            // The landing is over when the impact has dissipated. The sea
            // continues to move the craft, even after the pilot stands up.
            if(Mathf.Abs(height-WaveHeight)<.36f && Mathf.Abs(v.y-rise)<.95f &&
               v.x*v.x+v.z*v.z<.05f)
                settling=Active=false;
            altitudeMetres=height;
            Velocity=v;
        }

        static Vector3 Drag(Vector3 relative,float density) =>
            relative*(Mathf.Min(.09f,relative.magnitude*.009f)*density);

        void ResetTrim()
        {
            HoldNormal=Vector3.up;
            HoldJets=Vector3.zero;
        }

        // Keep the feet parallel to a sloped pad until they lift clear.
        // The jets supply the remainder based on the hull's current orientation.
        void Trim(Quaternion rotation,Vector3 correction,float gravity)
        {
            const float liftShare=.22f, maxSlope=.21256f; // tan(12°)
            const float jetAcceleration=5; // m/s² at full trim demand
            float blend=Mathf.InverseLerp(.8f,2.5f,Clearance);
            var lean=Vector3.ClampMagnitude(correction*(liftShare/gravity),maxSlope);
            HoldNormal=Vector3.Lerp(lifting?GroundNormal:Vector3.up,Vector3.up+lean,blend).normalized;
            var lift=Vector3.up*gravity;
            var residual=Quaternion.Inverse(rotation)*(lift+correction)-lift;
            HoldJets=Vector3.ClampMagnitude(residual/jetAcceleration,1);
        }

        // The drive offers fine control near the surface. Above the lower
        // atmosphere the speed curve follows v² = v0² + 2aΔh, leaving thrust
        // in reserve to brake or turn. Even at zero clearance a full command
        // is fast enough to break the gear. Only the pilot can stop the dive.
        const float Cruise=4900, NearSpeed=19, Slope=.24f, Transition=900;
        public const float TraverseSpeed=20000;
        internal const float DeepAltitude=500000;
        static float SpeedLimit(float height)
        {
            // Keep the orbital handling envelope close to the planets. Farther
            // out, reserve part of the available acceleration for course changes.
            const float deepCruise=220000;
            if(height>DeepAltitude)
                return Mathf.Min(deepCruise,Mathf.Sqrt(Cruise*Cruise+1.5f*MaxAcceleration*(height-DeepAltitude)));
            float low=NearSpeed+Slope*height;
            return low<=Transition ? low :
                Mathf.Min(Cruise,Mathf.Sqrt(Transition*(2*low-Transition)));
        }

        const float Response=3.1f, Maneuver=17, Gain=.79f, MaxAcceleration=430;

        // The curvature load depends on actual tangential speed, including
        // while braking, and vanishes in a vertical climb or dive.
        public static float TurnLoad(Vector3 velocity,float height) =>
            Mathf.Clamp01((velocity.x*velocity.x+velocity.z*velocity.z)/
                (((float)OceanWorld.Radius+height)*MaxAcceleration));

        static Vector3 Traverse(Vector3 target,float power,float height)
        {
            // The top of the lever progressively opens the horizontal drive
            // above the cloud deck. Vertical control keeps the descent curve.
            float level=Mathf.InverseLerp(.5f,.05234f,Mathf.Abs(target.normalized.y)); // 30° to 3°
            float thin=Mathf.InverseLerp(.06f,1,height/Squall.AtmosphereTop);
            float drive=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.9f,1,power))*Mathf.SmoothStep(0,1,thin);
            float boost=drive*Mathf.SmoothStep(0,1,level);
            var flat=new Vector3(target.x,0,target.z);
            return Vector3.Lerp(target,flat.normalized*TraverseSpeed,boost);
        }

        // Integrate v/a(v) over the same three ranges as the H controller.
        // The cockpit shows the still-air estimate. Drag normally shortens it.
        public static float BrakeDistance(float speed)
        {
            const float trim=Maneuver/(Response-Gain), limit=(MaxAcceleration-Maneuver)/Gain;
            if(!(speed>0)) return 0;
            if(speed<=trim) return speed/Response;
            float v=Mathf.Min(speed,limit);
            float distance=trim/Response+(v-trim)/Gain-
                Maneuver/(Gain*Gain)*Mathf.Log((Maneuver+Gain*v)/(Maneuver+Gain*trim));
            return distance+(speed-v)*(speed+v)/(2*MaxAcceleration);
        }

        public static float LevelBrakeDistance(float speed,float height)
        {
            float straight=BrakeDistance(speed);
            if(speed<=0 || height<=ContactBand || SpeedLimit(height)>TraverseSpeed) return straight;
            // During level braking the tangential share of thrust is
            // sqrt(a² - (v²/r - g)²). Integrating v dv over it gives an
            // arcsine correction to the straight-line estimate.
            float radius=(float)OceanWorld.Radius+height;
            float gravity=Orbit.GravityAt(height)/MaxAcceleration;
            float load=Mathf.Min(.8f,speed*speed/(radius*MaxAcceleration));
            return straight+.5f*radius*(Mathf.Asin(load-gravity)+Mathf.Asin(gravity)-load);
        }

        static Vector3 Thrust(Quaternion rotation,Vector3 input,float power,bool holding,
            Vector3 velocity,Vector3 gravity,float height,float air,float dt,Vector3 correction)
        {
            if(power<.2f) return Vector3.zero;
            // At neutral in vacuum the pilot gets an unforced trajectory.
            // Only an explicit brake command cancels momentum there.
            float assist=holding || input.sqrMagnitude>0 ? 1 : Mathf.SmoothStep(0,1,air/.1f);
            if(assist<=0) return Vector3.zero;

            float speed=SpeedLimit(height);
            var target=rotation*Vector3.ClampMagnitude(new Vector3(input.x,0,input.z),1)*(speed*power);
            if(input.z>0 && input.x==0 && input.y==0 && power>.9f && speed<TraverseSpeed)
                target=Traverse(target,power,height);
            if(input.y!=0)
            {
                // Gravity-relative vertical jets take priority over the lever.
                // Low power gives centimetre-scale corrections on final descent.
                float slow=Mathf.Min(speed*.2f,(input.y>0?1.85f:1.35f)+.085f*height);
                float lever=Mathf.InverseLerp(.2f,1,power);
                float rate=input.y*Mathf.Lerp(slow,speed,lever*lever);
                target.y=0;
                target=Vector3.ClampMagnitude(target,Mathf.Sqrt(Mathf.Max(0,speed*speed-rate*rate)));
                target.y=rate;
            }
            float acceleration=Mathf.Min(MaxAcceleration,Maneuver+Gain*velocity.magnitude);
            float horizontal=new Vector2(velocity.x,velocity.z).magnitude;
            float lateral=new Vector2(target.x,target.z).magnitude;
            if(height>ContactBand && speed<=TraverseSpeed &&
                (horizontal>Cruise || lateral>Cruise || target.y==0 && horizontal>Mathf.Abs(velocity.y)))
            {
                // Respond to a dive immediately, but spend at most a fifth of
                // current clearance per nominal braking time until slowed.
                if(target.y<0)
                {
                    float approach=-.2f*height*MaxAcceleration/TraverseSpeed;
                    target.y=Mathf.Lerp(target.y,Mathf.Max(target.y,approach),
                        Mathf.InverseLerp(0,Cruise,horizontal-lateral));
                }
                var demand=(target-velocity)*Mathf.Min(Response,1/dt)+correction-gravity;
                // Reserve the inward thrust needed to follow the sphere first.
                // Steering and braking share the rest of the acceleration budget.
                float radial=Mathf.Clamp(demand.y-MaxAcceleration*TurnLoad(velocity,height),
                    -.8f*acceleration,.8f*acceleration);
                demand.y=0;
                demand=Vector3.ClampMagnitude(demand,Mathf.Sqrt(acceleration*acceleration-radial*radial));
                demand.y=radial;
                return demand*assist;
            }
            // Counter the load at rest. Relative drag still damps a moving
            // hull and wind correction shares the available braking thrust.
            var force=Vector3.ClampMagnitude((target-velocity)*Mathf.Min(Response,1/dt)+correction,acceleration);
            return (force-gravity)*assist;
        }

        // One drive law on both sides of the atmosphere boundary. Inertial
        // propagation carries the full velocity vector between tangent frames.
        public static float Fly(Orbit path,Quaternion rotation,Vector3 input,float power,bool holding,
            float dt,Vector3 wind=default)
        {
            if(!(dt>0) || !float.IsFinite(dt)) return 0;
            // Centre the two impulses around the gravitational step. A single
            // kick would shift the landing point by half a frame of travel.
            void Kick(bool closing)
            {
                float height=Mathf.Max(0,(float)path.Altitude);
                float air=Squall.DensityAt(height);
                var v=path.LocalVelocity;
                var gravity=path.LocalGravity;
                // At the second sample the integrator has applied a full
                // step of gravity but only half of the support impulse.
                // Do not mistake the pending half for actual descent.
                if(closing && power>=.2f && (holding || input.sqrMagnitude>0))
                    v-=(gravity+Vector3.up*(MaxAcceleration*TurnLoad(v,height)))*(dt*.5f);
                var correction=holding ? -Drag(wind,air) : Vector3.zero;
                var thrust=Thrust(rotation,input,power,holding,v,gravity,height,air,dt,correction);
                path.Impulse(thrust*(dt*.5f),Drag(wind-v,air)*(dt*.5f));
            }
            int origin=path.World;
            var previous=path.RelativePosition;
            Kick(false);
            path.Advance(dt);
            float turn=path.World==origin ? path.CourseChange(previous) : 0;
            if(path.World!=origin) rotation=path.FrameChange*rotation;
            else if(turn!=0) rotation=Quaternion.AngleAxis(turn,Vector3.up)*rotation;
            Kick(true);
            return turn;
        }

        public void Tick(Expedition game,Vector3 input,float dt,Quaternion prior)
        {
            CourseChange=0;
            Impact=Mathf.MoveTowards(Impact,0,dt*2);
            if(dt<=0) return;
            ResetTrim();
            if(settling || !Active && Offshore)
            {
                Float(game,dt);
                return;
            }
            if(heel.sqrMagnitude+heelRate.sqrMagnitude>0)
            {
                for(float left=dt;left>0;left-=1f/120)
                    RightingMoment(Vector2.zero,Mathf.Min(left,1f/120));
                if(heel.sqrMagnitude+heelRate.sqrMagnitude<.000001f) heel=heelRate=Vector2.zero;
            }
            if(!Active)
            {
                if(!game.InOrbit)
                {
                    if(hull.SupportChanged(game))
                    {
                        Physics.SyncTransforms();
                        Surface(game,prior);
                        hull.FitLandingPlane(game,prior,shelf,elevation,ref groundNormal);
                    }
                    float rest=hull.Floor(game,elevation,groundNormal);
                    altitudeMetres=Mathf.Max(rest,Mathf.Lerp(Position.y,rest,1-Mathf.Exp(-5*dt)));
                }
                return;
            }
            float height=Position.y;
            float power=game.EngineOn?game.Throttle:0;
            var wind=game.weather.Airflow.Wind;
            float air=Squall.DensityAt(height);
            var correction=Vector3.zero;
            if(game.Holding && power>=.2f)
            {
                correction=-Drag(wind,air);
                Trim(game.Rotation,correction,Orbit.GravityAt(height));
            }
            if(height>ContactBand+(Velocity.magnitude+MaxAcceleration*dt)*dt)
            {
                coast??=new Orbit(this);
                CourseChange=Fly(coast,game.Rotation,input,power,game.Holding,dt,wind);
                east=coast.Latitude*OceanWorld.Radius;
                north=coast.Angle*OceanWorld.Radius;
                altitudeMetres=coast.Altitude;
                Clearance=(float)altitudeMetres;
                Velocity=coast.LocalVelocity;
                return;
            }

            coast=null;
            Physics.SyncTransforms();
            Surface(game,prior);
            if(!Offshore) hull.FitLandingPlane(game,prior,shelf,elevation,ref groundNormal);
            // A low trough alone must not terminate liftoff before the next crest.
            if(power<.2f || input.y<0 || Clearance>=2.5f && (!Offshore || height-elevation>=2.5f))
                lifting=false;
            if(lifting && input.y==0) input.y=1;
            float relief=elevation*(1-Mathf.InverseLerp(ContactBand*.6f,ContactBand,height));
            float h=Mathf.Max(0,height-relief);
            var gravity=Vector3.down*Orbit.GravityAt(height);
            var v=Velocity;
            for(float left=dt;left>0;left-=1f/90)
            {
                float step=Mathf.Min(left,1f/90);
                var thrust=Thrust(game.Rotation,input,power,game.Holding,v,gravity,h,air,step,correction);
                v+=(gravity+thrust+Drag(wind-v,air))*step;
            }
            var move=(v+Velocity)*(.5f*dt);
            if(height<ContactBand || height+move.y<ContactBand)
            {
                float force=hull.Resolve(game,prior,ref v,ref move,dt);
                Impact=Mathf.Max(force,Impact);
            }
            east+=move.x;
            north+=move.z;
            altitudeMetres+=move.y;
            var normal=Quaternion.Inverse(game.Rotation)*groundNormal;
            float bank=Vector3.Angle(normal,Vector3.up);
            if(Offshore && altitudeMetres<10)
            {
                Waterplane(game);
                elevation=WaveHeight;
            }
            float floor=Offshore?elevation:hull.Floor(game,elevation,groundNormal);
            float rate=Mathf.Max(0,-v.y);
            float skid=new Vector2(v.x,v.z).magnitude;
            ContactSpeed=Mathf.Sqrt(rate*rate+skid*skid*.36f)+(bank>20?Mathf.Min(11,bank*.14f):0);
            if(altitudeMetres<=floor && v.y<=0 && !(Offshore && lifting))
            {
                ResetTrim();
                game.damage.Touchdown(Offshore?rate:ContactSpeed,normal,game.GearDown,Offshore);
                Impact=Mathf.Clamp01(rate/9);
                altitudeMetres=floor;
                lifting=false;
                if(Offshore)
                {
                    if(game.splash) game.switches.PlayOneShot(game.splash,Mathf.Clamp(.11f+rate/26,.11f,.9f)*game.Settings.ambience);
                    v=Vector3.ClampMagnitude(v,32);
                    settling=true;
                }
                else
                {
                    v=Vector3.zero;
                    Active=false;
                }
            }
            Velocity=v;
            Clearance=Mathf.Max(0,(float)altitudeMetres-floor);
        }
    }
}
