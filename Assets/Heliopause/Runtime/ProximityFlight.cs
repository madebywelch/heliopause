using UnityEngine;

namespace Heliopause
{
    // Metres in the local tangent frame. Weather transforms the surroundings by
    // the inverse pose, so the cabin remains a stable walking reference.
    public sealed class ProximityFlight
    {
        public const float OrbitHeight=145000;
        const float CircularSpeed=1678.8f;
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
            var v=path.LocalVelocity;
            Velocity=new(v.x,Mathf.Min(-6,v.y),v.z);
        }

        public void ManualEntry(float altitude,double angle,float speed)
        {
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
                float climb=Mathf.Min(1160,8+Mathf.Sqrt(34*h));
                climb=Mathf.Min(climb,8+Mathf.Sqrt(31*Mathf.Max(0,OrbitHeight-h)));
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
            bool home=OceanWorld.World==0 && p.x>=-80 && p.x<=22 && Mathf.Abs(p.z)<82;
            groundNormal=Vector3.up;
            if(home && game.weather.landscape.gameObject.activeInHierarchy)
            {
                if(!shelf) shelf=game.weather.landscape.Find("Basalt shelf/Tide pools").GetComponent<MeshCollider>();
                var up=Quaternion.Inverse(prior)*Vector3.up;
                if(shelf.Raycast(new Ray(up*12,-up),out var hit,210))
                {
                    elevation=Position.y+13.096f-hit.distance;
                    groundNormal=prior*hit.normal;
                    Offshore=false;
                    return;
                }
            }
            Offshore=!OceanWorld.TryLand(east,north,out elevation,out groundNormal);
            if(Offshore) elevation=OceanWorld.Waterline(east,north);
        }

        void Float(float dt)
        {
            var p=Position;
            var v=Velocity;
            for(float left=dt;left>0;left-=1f/120)
            {
                float t=Mathf.Min(left,1f/120);
                float immersion=elevation-p.y;
                float buoyancy=immersion*9.6f;
                v.y+=(buoyancy-3.45f*v.y-.065f*v.y*Mathf.Abs(v.y))*t;
                v.x*=Mathf.Exp(-2.7f*t);
                v.z*=Mathf.Exp(-2.7f*t);
                east+=v.x*t;
                north+=v.z*t;
                p.y+=v.y*t;
            }
            if(Mathf.Abs(p.y-elevation)<.023f && v.sqrMagnitude<.015f)
            {
                settling=Active=false;
                p.y=elevation;
                v=Vector3.zero;
            }
            altitudeMetres=p.y;
            Velocity=v;
        }

        public void Tick(Expedition game,Vector3 input,float dt,Quaternion prior)
        {
            Impact=Mathf.MoveTowards(Impact,0,dt*2);
            if(dt<=0) return;
            if(!Active)
            {
                if(!Offshore && !game.InOrbit)
                {
                    var pos=Position;
                    float rest=elevation+HullSweep.GroundOffset(Quaternion.Inverse(game.Rotation)*groundNormal,game.GearDown && game.damage.LegsIntact>=3);
                    pos.y=Mathf.Lerp(pos.y,rest,1-Mathf.Exp(-5*dt));
                    altitudeMetres=pos.y;
                }
                return;
            }
            if(settling) { Float(dt); return; }
            if(altitudeMetres<=180) Physics.SyncTransforms();
            Surface(game,prior);
            if(!Offshore && game.GearDown && Position.y-elevation<8)
                HullSweep.FitLandingPlane(game,prior,shelf,ref elevation,ref groundNormal);
            float height=Position.y;
            float power=game.EngineOn?game.Throttle:0;
            bool support=power>=.2f;
            if(input.y!=0 || !support) Guidance=0;
            if(!support || Clearance>=2.5f || input.y<0) lifting=false;
            float lever=lifting && input.y==0 ? 1:input.y;
            float h=Mathf.Max(0,height-elevation);
            var v=Velocity;
            Vector3 target=game.Rotation*new Vector3(input.x,0,input.z)*(power*Mathf.Min(1450,19+h*.065f));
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
            float air=Mathf.Clamp01(1-height/5500);
            for(float left=dt;left>0;left-=1f/90)
            {
                float step=Mathf.Min(left,1f/90);
                if(support)
                {
                    var correction=(target-v)*3.1f;
                    if(Guidance!=0) v+=Vector3.ClampMagnitude(correction,accel)*step;
                    else
                    {
                        // Lift jets must still arrest a climb when main thrust
                        // is also accelerating the craft downrange.
                        float vertical=Mathf.Clamp(correction.y,-accel,accel);
                        correction.y=0;
                        v+=(Vector3.up*vertical+Vector3.ClampMagnitude(correction,accel))*step;
                    }
                }
                else v.y-=9.81f*step*(1-power*3);
                var relative=game.weather.Airflow.Wind-v;
                float drag=Mathf.Min(.09f,relative.magnitude*.009f)*air;
                v+=relative*(drag*step);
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
            float floor=elevation+(Offshore?0:HullSweep.GroundOffset(normal,game.GearDown && game.damage.LegsIntact>=3));
            float rate=Mathf.Max(0,-v.y);
            float skid=new Vector2(v.x,v.z).magnitude;
            ContactSpeed=Mathf.Sqrt(rate*rate+skid*skid*.36f)+(bank>20?Mathf.Min(11,bank*.14f):0);
            if(altitudeMetres<=floor && v.y<=0)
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
