using UnityEngine;

namespace Heliopause
{
    // Metres in the local tangent frame. Weather transforms the surroundings by
    // the inverse pose, so the cabin remains a stable walking reference.
    public sealed class ProximityFlight
    {
        public const float OrbitHeight=145000;
        static readonly float CircularSpeed=Orbit.CircularSpeed(OrbitHeight);
        Orbit coast;
        public bool BurnInhibited { get; private set; }
        public bool Active { get; private set; }
        public int Guidance { get; private set; }
        // Keep sub-frame travel at orbital distances. Only convert to floats
        // when crossing into Unity's camera-relative transform or physics APIs.
        double east,altitudeMetres,north;
        public double Latitude => east/OceanWorld.Radius;
        public double Longitude => north/OceanWorld.Radius;
        public Vector3 Position
        {
            get => new((float)east,(float)altitudeMetres,(float)north);
            private set => (east,altitudeMetres,north)=(value.x,value.y,value.z);
        }
        public Vector3 Velocity { get; private set; }
        public float Clearance { get; private set; }
        public float ContactSpeed { get; private set; }
        public float Impact { get; private set; }
        public bool Offshore { get; private set; }
        public float GuideHeading => 0;
        public float GuidePitch => Guidance>0?
            -57*Mathf.SmoothStep(0,1,Mathf.InverseLerp(15,210,Position.y))*(1-Mathf.SmoothStep(0,1,Position.y/OrbitHeight)):
            -17*Mathf.SmoothStep(0,1,Mathf.InverseLerp(90,4300,Position.y));
        public string Phase => Guidance<0 ? Clearance>30000?"ENTRY":Clearance>150?"BRAKING":waterTarget?"SPLASHDOWN":"FINAL" :
            Position.y<80?"LIFTOFF":Position.y<57000?"PITCHOVER":"INSERTION";
        readonly HullSweep hull=new();
        readonly SeaState sea=new();
        Vector2 heel,heelRate,incline;
        public Quaternion SeaRotation => heel.sqrMagnitude==0 ? Quaternion.identity : Quaternion.Euler(heel.x,0,heel.y);
        public float WaveHeight { get; private set; }
        float elevation;
        MeshCollider shelf;
        public Vector3 GroundNormal => Offshore?Vector3.up:groundNormal;
        bool lifting,waterTarget,settling;
        public bool Lifting => lifting;
        Vector3 destination;
        Vector3 groundNormal=Vector3.up;

        public void Lift(int guidance)
        {
            if(settling) return;
            lifting=!Active;
            Active=true;
            Guidance=guidance;
        }

        public void Approach()
        {
            if(settling) return;
            Guidance=-1;
            lifting=false;
            waterTarget=Offshore;
            destination=new(Position.x,0,Position.z);
        }

        public void Descend(float altitude,bool water)
        {
            coast=null;
            // Begin the terminal guidance leg up-range of the selected site.
            // This is a planned transfer, distinct from a manual deorbit.
            destination=water?Vector3.forward*1000:Vector3.zero;
            Position=destination+new Vector3(0,altitude,-Range(altitude));
            Velocity=Vector3.forward*CircularSpeed;
            Guidance=-1;
            waterTarget=Offshore=water;
            Clearance=altitude;
            Active=true;
            lifting=settling=false;
        }

        public void ManualEntry(Orbit path)
        {
            ManualEntry((float)path.Altitude,path.Angle,0);
            east=path.Latitude*OceanWorld.Radius;
            altitudeMetres=path.Altitude;
            Velocity=path.LocalVelocity;
        }

        public void ManualEntry(float altitude,double angle,float speed)
        {
            coast=null;
            altitudeMetres=altitude;
            east=0;
            north=angle*OceanWorld.Radius;
            Velocity=new(0,-6,speed);
            Guidance=0;
            Clearance=altitude;
            Active=true;
            lifting=settling=false;
        }

        public void Insert()
        {
            coast=null;
            Active=false;
            Guidance=0;
            Velocity=Vector3.zero;
            Offshore=false;
        }

        static float Range(float h) => h*.91f*Mathf.Sqrt(h/OrbitHeight);

        Vector3 Guided(float h,float power)
        {
            if(Guidance>0)
            {
                if(h>=OrbitHeight)
                {
                    // Insert at the actual altitude. If already beyond the
                    // flight envelope, return just inside it under thrust.
                    float excess=Mathf.Max(0,h-(Orbit.Ceiling-5000));
                    return new(0,-Mathf.Min(1160,Mathf.Sqrt(31*excess)),Orbit.CircularSpeed(h));
                }
                float climb=Mathf.Min(1160,8+Mathf.Sqrt(34*h));
                float remaining=OrbitHeight-h;
                climb=Mathf.Min(climb,Mathf.Min(1+remaining,8+Mathf.Sqrt(31*remaining)));
                float prograde=CircularSpeed*Mathf.SmoothStep(0,1,Mathf.Sqrt(Mathf.InverseLerp(90,122000,h)));
                return new(0,climb*Mathf.Lerp(.61f,1,power),prograde);
            }
            float down=Mathf.Min(1180,Mathf.Sqrt(31*h)+1.55f);
            down=Mathf.Min(down,1.55f+.235f*h);
            var track=destination-Position;
            track.y=0;
            // The derivative of the range curve gives the horizontal velocity
            // needed to flare out on the chosen pad. Correct cross-track drift.
            track.z-=Range(h);
            var along=Vector3.forward*(1.365f*Mathf.Sqrt(h/OrbitHeight)*down);
            var correction=Vector3.ClampMagnitude(track*(h>500?.077f:.92f),Mathf.Min(450,10+h*.3f));
            return along+correction+Vector3.down*down;
        }

        void Surface(Expedition game,Quaternion prior)
        {
            if(Position.y>180) { elevation=0; return; }
            var p=OceanWorld.Point(Latitude,Longitude);
            bool home=OceanWorld.World==0 && p.sqrMagnitude<OceanWorld.ShelfRadius*OceanWorld.ShelfRadius;
            groundNormal=Vector3.up;
            if(home && game.weather.landscape.gameObject.activeInHierarchy)
            {
                if(!shelf) shelf=game.weather.landscape.Find("Basalt shelf/Tide pools").GetComponent<MeshCollider>();
                var up=Quaternion.Inverse(prior)*Vector3.up;
                if(shelf.Raycast(new Ray(up*12,-up),out var hit,210))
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

        static Vector3 Assist(Vector3 target,Vector3 velocity,float accel)
        {
            // Lift jets and forward drive have independent acceleration limits.
            var correction=(target-velocity)*3.1f;
            float vertical=Mathf.Clamp(correction.y,-accel,accel);
            correction.y=0;
            return Vector3.up*vertical+Vector3.ClampMagnitude(correction,accel);
        }

        // Keep a double-precision planet-frame trajectory while coasting. The
        // local tangent basis itself rotates as the ship flies around the world.
        void FreeFlight(float dt,Vector3 thrust,Vector3 airControl,float density,Vector3 wind)
        {
            coast??=new Orbit(this);
            var v=Velocity;
            // Fade speed control with air density. In vacuum neutral thrust has
            // no effect on momentum. H, entry braking and R are explicit guidance.
            float blend=Mathf.SmoothStep(0,1,density/.1f);
            var force=Vector3.Lerp(thrust,airControl,blend);
            BurnInhibited=!coast.Impulse(force*dt,Drag(wind-v,density)*dt);
            coast.Advance(dt);
            east=coast.Latitude*OceanWorld.Radius;
            north=coast.Angle*OceanWorld.Radius;
            altitudeMetres=coast.Altitude;
            Clearance=(float)altitudeMetres;
            Velocity=coast.LocalVelocity;
        }

        public void Tick(Expedition game,Vector3 input,float dt,Quaternion prior)
        {
            BurnInhibited=false;
            Impact=Mathf.MoveTowards(Impact,0,dt*2);
            if(dt<=0) return;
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
                    var pos=Position;
                    float rest=elevation+HullSweep.GroundOffset(Quaternion.Inverse(game.Rotation)*groundNormal,game.GearDown && game.damage.LegsIntact>=3);
                    pos.y=Mathf.Lerp(pos.y,rest,1-Mathf.Exp(-5*dt));
                    altitudeMetres=pos.y;
                }
                return;
            }
            if(altitudeMetres<=180) Physics.SyncTransforms();
            Surface(game,prior);
            if(!Offshore && game.GearDown && Position.y-elevation<8)
                HullSweep.FitLandingPlane(game,prior,shelf,ref elevation,ref groundNormal);
            float height=Position.y;
            float power=game.EngineOn?game.Throttle:0;
            bool support=power>=.2f;
            if(input.y!=0 || !support) Guidance=0;
            // A low trough alone must not terminate liftoff before the next crest.
            if(!support || input.y<0 || Clearance>=2.5f && (!Offshore || height-elevation>=2.5f))
                lifting=false;
            float lever=lifting && input.y==0 ? 1:input.y;
            float h=Mathf.Max(0,height-elevation);
            var v=Velocity;
            var drive=game.Rotation*new Vector3(input.x,0,input.z);
            Vector3 target=drive*(power*Mathf.Min(1450,19+h*.065f));
            target.y+=lever>0?power*Mathf.Min(1200,9+.42f*h) :
                lever<0?-Mathf.Min(1180,2.25f+power*14+.27f*h):0;
            if(game.ManualEntry)
            {
                // Bleed orbital speed while retaining pilot steering. Reserve
                // enough braking distance to level out for a local approach.
                float down=Mathf.Sqrt(34*Mathf.Max(0,h-1200));
                target.y=Mathf.Max(-down,target.y);
            }
            if(Guidance!=0) target=Guided(h,power);
            float accel=Guidance!=0?Mathf.Lerp(19,34,power):Mathf.Min(34,10+h*.22f)*(.7f+power);
            float air=Squall.DensityAt(height);
            var wind=game.weather.Airflow.Wind;
            bool free=!support || (air<.1f && Guidance==0 && !game.ManualEntry && !game.Holding);
            if(free && height>180+(v.magnitude+100)*dt)
            {
                var thrust=Vector3.ClampMagnitude(drive+Vector3.up*lever,1)*(24*power);
                var control=support?Assist(target,v,accel)+Vector3.up*Orbit.GravityAt(height):Vector3.zero;
                FreeFlight(dt,thrust,control,air,wind);
                return;
            }
            coast=null;
            for(float left=dt;left>0;left-=1f/90)
            {
                float step=Mathf.Min(left,1f/90);
                if(Guidance!=0) v+=Vector3.ClampMagnitude((target-v)*3.1f,accel)*step;
                else if(support) v+=Assist(target,v,accel)*step;
                else v.y-=Orbit.GravityAt(height)*step*(1-power*3);
                v+=Drag(wind-v,air)*step;
            }
            var move=(v+Velocity)*(.5f*dt);
            if(height<180 || height+move.y<180)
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
            float floor=elevation+(Offshore?0:HullSweep.GroundOffset(normal,game.GearDown && game.damage.LegsIntact>=3));
            float rate=Mathf.Max(0,-v.y);
            float skid=new Vector2(v.x,v.z).magnitude;
            ContactSpeed=Mathf.Sqrt(rate*rate+skid*skid*.36f)+(bank>20?Mathf.Min(11,bank*.14f):0);
            if(altitudeMetres<=floor && v.y<=0 && !(Offshore && lifting))
            {
                game.damage.Touchdown(Offshore?rate:ContactSpeed,normal,game.GearDown,Offshore);
                Impact=Mathf.Clamp01(rate/9);
                altitudeMetres=floor;
                Guidance=0;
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
