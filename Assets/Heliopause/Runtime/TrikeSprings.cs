using UnityEngine;

namespace Heliopause
{
    // A sprung chassis with heave, pitch and roll on three unsprung wheels.
    // The collision solver still places a rigid contact plane on the road.
    // Everything here is a deflection from that plane, driven only by how the
    // plane moves, so a remote trike derives the same ride from its pose.
    internal sealed class TrikeSprings
    {
        // Compression runs from full droop. Rest is where the model is drawn.
        internal const float FrontTravel=.140f, RearTravel=.085f, FrontRest=.020f, RearRest=.012f;
        // Two milliseconds resolves the 7 Hz wheel hop at any frame rate.
        const float Step=.002f, Jump=1.2f, Crush=.055f;
        // The solver meets a kerb all at once. A tyre rolls up it over part of
        // its radius, so the ground lifts a hub no faster than this whatever
        // slice of a frame the edge fell in. The rest is owed, up to a limit.
        const float Mount=1, Steepest=3.5f, Debt=.12f;
        // The deck motors and brakes hold far more than local weight could
        // grip. Torque links react most of it, the springs take the rest.
        const float Surge=1.2f, Sway=.30f;
        const float FrontHub=22, RearHub=34;

        internal struct Wheel
        {
            internal float x,z,hub,spring,bump,rebound,tyre,travel,rest;
            internal float lift,rate,squeeze,closing,rut,road,sink,owed,climb;
            internal bool struck;

            // Metres from full droop, metres per second (positive closing),
            // and newtons through the tyre. Strikes counts bump stop impacts,
            // so a listener compares it with the last value it heard.
            public float Compression => squeeze;
            public float Velocity => closing;
            public float Load {get;internal set;}
            public float Squash => Mathf.Max(0,rut-lift);
            public float Airborne => Mathf.Max(0,lift-rut);
            public int Strikes {get;internal set;}
            public float StrikeSpeed {get;internal set;}
            internal readonly float Offset => squeeze-rest;

            // Linear in ordinary use, half as stiff again near the end of the
            // travel, then a progressive rubber over the last quarter.
            internal readonly float Push(float s)
            {
                if(s<=0) return 0;
                float q=s/travel, over=Mathf.Max(0,s-.74f*travel);
                return spring*s*(1+.5f*q*q)+spring*over*over*(26/travel);
            }
        }

        readonly Wheel[] wheels=new Wheel[3];
        internal ref readonly Wheel Front => ref wheels[0];
        internal ref readonly Wheel Left => ref wheels[1];
        internal ref readonly Wheel Right => ref wheels[2];
        internal ref readonly Wheel this[int i] => ref wheels[i];
        // Body origin above the contact plane, nose-up and right-up radians.
        internal float Heave {get;private set;}
        internal float Pitch {get;private set;}
        internal float Roll {get;private set;}
        internal bool Moving {get;private set;}

        float mass,balance,height,pitchInertia,rollInertia;
        float heaveRate,pitchRate,rollRate;
        float pull,speed,trailing,sway,pending,quiet;
        Vector3 place,vertical,loose;
        Quaternion facing;
        bool live;

        internal TrikeSprings()
        {
            Set(0,0,TrikeModel.HalfBase,FrontHub,10600,900,1700,34000,FrontTravel,FrontRest);
            Set(1,-TrikeModel.HalfTrack,-TrikeModel.HalfBase,RearHub,12000,800,1500,46000,RearTravel,RearRest);
            Set(2,TrikeModel.HalfTrack,-TrikeModel.HalfBase,RearHub,12000,800,1500,46000,RearTravel,RearRest);
            Carry(ShipMass.VehicleKg(TrikeTether.Capacity,CellLedger.Bays),false,0);
        }

        void Set(int i,float x,float z,float hub,float spring,float bump,float rebound,float tyre,float travel,float rest) =>
            wheels[i]=new Wheel{x=x,z=z,hub=hub,spring=spring,bump=bump,rebound=rebound,tyre=tyre,travel=travel,rest=rest,squeeze=rest};

        // Suited rider over the saddle, case on the receiver. A change of load
        // is not eased in. The springs settle under it.
        internal void Carry(float vehicleKg,bool rider,float caseKg)
        {
            float bare=Mathf.Max(80,vehicleKg-FrontHub-2*RearHub), pilot=rider?128:0;
            caseKg=float.IsFinite(caseKg)?Mathf.Clamp(caseKg,0,120):0;
            float total=bare+pilot+caseKg;
            if(!float.IsFinite(total) || total==mass) return;
            mass=total;
            balance=(bare*.03f-pilot*.10f-caseKg*.765f)/mass;
            height=(bare*.50f+pilot*.98f+caseKg*.88f)/mass;
            float Arm(float kg,float z,float y) => kg*((z-balance)*(z-balance)+(y-height)*(y-height));
            pitchInertia=bare*.36f+pilot*.09f+caseKg*.02f+Arm(bare,.03f,.50f)+Arm(pilot,-.10f,.98f)+Arm(caseKg,-.765f,.88f);
            rollInertia=bare*.075f+pilot*.09f+caseKg*.03f+bare*Square(.50f-height)+pilot*Square(.98f-height)+caseKg*Square(.88f-height);
            Moving=true;
        }

        static float Square(float a) => a*a;
        static float Limit(float a,float most) => a/(1+Mathf.Abs(a)/most);

        internal void Forget() => live=false;

        // Loose ground is not as smooth as its collision triangles. Tyres sink
        // into it by up to 28 mm, never float above it. Points are fixed to the
        // landed hull, so every observer sees the same wheel find the same rut.
        internal static float Rut(float x,float z)
        {
            float a=Mathf.PerlinNoise(x*.61f+71.3f,z*.61f+13.7f), b=Mathf.PerlinNoise(x*1.57f+9.1f,z*1.57f+47.9f);
            return -.028f*Mathf.SmoothStep(0,1,(.64f*a+.36f*b-.2f)/.6f);
        }

        // Advance to a new contact plane. Positions are in the ship's frame, up
        // opposes gravity there. Call with the solver's own short steps, or
        // once per frame for an interpolated pose. Soil is the share of loose
        // ground under the front, left and right wheels.
        internal void Follow(Vector3 position,Quaternion rotation,Vector3 up,float gravity,Vector3 soil,float dt)
        {
            if(!(dt>0 && gravity is >=0 and <=40 && up.sqrMagnitude is >.98f and <1.02f && position.sqrMagnitude<1e10f &&
                Quaternion.Dot(rotation,rotation) is >.98f and <1.02f && soil.sqrMagnitude<3.01f)) return;
            if(!live || dt>.5f || (position-place).sqrMagnitude>Jump*Jump)
            {
                Rest(position,rotation,up,gravity,soil);
                return;
            }
            // A frame can end in a vanishing sliver of a step.
            pending+=dt;
            if(pending<.0004f) return;
            dt=pending;
            pending=0;
            bool still=position==place && rotation==facing && soil==loose;
            // A parked trike wakes when the ship under it leans a tenth of a degree.
            if(!Moving && still && Mathf.Abs(pull-gravity)<.001f && (up-vertical).sqrMagnitude<3e-6f) return;
            vertical=up;
            loose=soil;
            pull=Mathf.Lerp(gravity,pull,Mathf.Exp(-4*dt));
            if(Mathf.Abs(pull-gravity)<.0005f) pull=gravity;

            Vector3 ahead=rotation*Vector3.forward, side=rotation*Vector3.right, over=rotation*Vector3.up;
            Vector3 was=facing*Vector3.forward;
            float climb=Vector3.Dot(ahead,up), bank=Vector3.Dot(side,up);
            // Speed over the ground alone. A kerb lifts the plane without
            // moving the trike along it.
            float now=Vector3.Dot(position-place,ahead-up*climb)/(Mathf.Max(.1f,1-climb*climb)*dt);
            float turn=Mathf.Clamp(Vector3.Dot(Vector3.Cross(was,ahead),over)/dt,-6,6)*now;
            // Tyre forces along the road also carry the body up or down it.
            // Without this a stop on a steady grade would read as a bump.
            float carry=(now-speed)*climb+turn*bank*dt;
            speed=now;
            heaveRate+=carry;
            int n=Mathf.Max(1,Mathf.CeilToInt(dt/Step));
            float h=dt/n, weight=pull*Mathf.Max(0,Vector3.Dot(over,up));
            for(int i=0;i<3;i++)
            {
                ref var w=ref wheels[i];
                w.rate+=carry;
                var contact=new Vector3(w.x,0,w.z);
                var hub=position+rotation*contact;
                w.road=Vector3.Dot(hub-place-facing*contact,up)/n;
                w.sink=(soil[i]*Rut(hub.x,hub.z)-w.rut-w.owed)/n;
            }
            place=position;
            facing=rotation;
            float reach=Mathf.Min(Steepest,Mount+Mathf.Abs(now))*h;
            for(int i=0;i<n;i++) Advance(h,weight,climb*pull,bank*pull,turn,reach);

            float energy=Mathf.Abs(heaveRate)+Mathf.Abs(pitchRate)+Mathf.Abs(rollRate);
            for(int i=0;i<3;i++) energy+=Mathf.Abs(wheels[i].rate)+Mathf.Abs(wheels[i].owed);
            if(!float.IsFinite(energy+Heave+Pitch+Roll))
            {
                Rest(position,rotation,up,gravity,soil);
                return;
            }
            // A slow lean starts from rest, so stay awake for half a second.
            quiet=!still || energy>.0006f || Mathf.Abs(trailing)>.002f || pull!=gravity?0:quiet+dt;
            Moving=quiet<.5f;
        }

        void Advance(float h,float weight,float uphill,float across,float turn,float reach)
        {
            float push=(speed-trailing)/.07f;
            trailing+=push*h;
            sway+=(turn-sway)*Mathf.Min(1,h/.09f);
            float along=uphill+Limit(push,Surge*pull), lateral=across+Limit(sway,Sway*pull);
            float lift=0,nose=mass*along*height,lean=mass*lateral*height;
            for(int i=0;i<3;i++)
            {
                ref var w=ref wheels[i];
                w.squeeze=w.rest+w.lift-Heave-Pitch*w.z-Roll*w.x;
                w.closing=w.rate-heaveRate-pitchRate*w.z-rollRate*w.x;
                // Shims open under a sharp blow so an edge is not hammered
                // straight through to the frame.
                float damp=w.closing>0?w.bump/(1+w.closing/.9f):w.rebound/(1-w.closing/2.2f);
                float force=w.Push(w.squeeze)+w.closing*damp;
                float wanted=w.road+w.sink+w.owed, rise=Mathf.Clamp(wanted,-reach,reach);
                w.owed=Mathf.Clamp(wanted-rise,-Debt,Debt);
                w.rut+=wanted-w.owed-w.road;
                w.climb=rise/h;
                float dent=w.rut-w.lift;
                float ground=dent>0?Mathf.Max(0,w.tyre*dent*(1+12*dent)-340*(w.rate-w.climb)):0;
                w.Load=ground;
                // Hub gyros and the rider's weight chase the ground after a
                // crest. True free fall at this gravity would last for seconds.
                float gap=Mathf.Min(0,dent), leaving=Mathf.Max(0,w.rate-w.climb)*Mathf.Min(1,-gap/.03f);
                float hold=(gap*45-leaving*5)*mass;
                w.rate+=((ground-force)/w.hub-weight+gap*140-leaving*9)*h;
                lift+=force+hold;
                nose+=(force+hold)*(w.z-balance);
                lean+=(force+hold)*w.x;
            }
            float spin=nose/pitchInertia*h;
            pitchRate+=spin;
            heaveRate+=(lift/mass-weight)*h-spin*balance;
            rollRate+=lean/rollInertia*h;
            float front=wheels[0].road, rear=(wheels[1].road+wheels[2].road)*.5f;
            Heave+=heaveRate*h-(front+rear)*.5f;
            Pitch+=pitchRate*h-(front-rear)/(2*TrikeModel.HalfBase);
            Roll+=rollRate*h-(wheels[2].road-wheels[1].road)/(2*TrikeModel.HalfTrack);
            for(int i=0;i<3;i++)
            {
                ref var w=ref wheels[i];
                w.lift+=w.rate*h-w.road;
                if(w.lift<w.rut-Crush)
                {
                    w.lift=w.rut-Crush;
                    w.rate=Mathf.Max(w.rate,w.climb);
                }
                w.squeeze=w.rest+w.lift-Heave-Pitch*w.z-Roll*w.x;
                w.closing=w.rate-heaveRate-pitchRate*w.z-rollRate*w.x;
                if(w.squeeze>.74f*w.travel)
                {
                    if(!w.struck && w.closing>.1f)
                    {
                        w.Strikes++;
                        w.StrikeSpeed=w.closing;
                    }
                    w.struck=true;
                }
                else if(w.squeeze<.66f*w.travel) w.struck=false;
                if(w.squeeze<0) Stop(ref w,w.squeeze,Mathf.Min(0,w.closing));
                else if(w.squeeze>w.travel) Stop(ref w,w.squeeze-w.travel,Mathf.Max(0,w.closing));
            }
        }

        // Either end of the stroke is metal on metal. Share the correction by
        // inertia, so the light hub gives way first and momentum is conserved.
        void Stop(ref Wheel w,float past,float speed)
        {
            float arm=w.z-balance;
            float give=1/(1/mass+arm*arm/pitchInertia+w.x*w.x/rollInertia+1/w.hub);
            float shift=past*give, kick=speed*give;
            w.lift-=shift/w.hub;
            w.rate-=kick/w.hub;
            Pitch+=shift*arm/pitchInertia;
            pitchRate+=kick*arm/pitchInertia;
            Heave+=shift/mass-shift*arm/pitchInertia*balance;
            heaveRate+=kick/mass-kick*arm/pitchInertia*balance;
            Roll+=shift*w.x/rollInertia;
            rollRate+=kick*w.x/rollInertia;
            w.squeeze-=past;
            w.closing-=speed;
        }

        // Balance the loads directly on first sight or after a jump in pose.
        void Rest(Vector3 position,Quaternion rotation,Vector3 up,float gravity,Vector3 soil)
        {
            place=position;
            facing=rotation;
            vertical=up;
            loose=soil;
            pull=gravity;
            speed=trailing=sway=pending=quiet=heaveRate=pitchRate=rollRate=0;
            live=Moving=true;
            float weight=gravity*Mathf.Max(0,Vector3.Dot(rotation*Vector3.up,up));
            float climb=gravity*Vector3.Dot(rotation*Vector3.forward,up), bank=gravity*Vector3.Dot(rotation*Vector3.right,up);
            const float length=2*TrikeModel.HalfBase, width=2*TrikeModel.HalfTrack;
            float front=mass*Mathf.Max(0,(weight*(TrikeModel.HalfBase+balance)-climb*height)/length);
            float rear=(mass*weight-front)*.5f, tip=Mathf.Clamp(mass*bank*height/width,-rear,rear);
            for(int i=0;i<3;i++)
            {
                ref var w=ref wheels[i];
                float load=i==0?front:i==1?rear+tip:rear-tip, low=0, high=w.travel;
                for(int k=0;k<20;k++)
                {
                    float mid=(low+high)*.5f;
                    if(w.Push(mid)<load) low=mid;
                    else high=mid;
                }
                var hub=position+rotation*new Vector3(w.x,0,w.z);
                w.rut=soil[i]*Rut(hub.x,hub.z);
                w.squeeze=low;
                w.Load=load+w.hub*weight;
                w.lift=w.rut-Mathf.Min(Crush,(Mathf.Sqrt(1+48*w.Load/w.tyre)-1)/24);
                w.rate=w.closing=w.owed=0;
                w.struck=low>.74f*w.travel;
            }
            float Height(in Wheel w) => w.rest+w.lift-w.squeeze;
            float nose=Height(wheels[0]), port=Height(wheels[1]), starboard=Height(wheels[2]);
            Heave=.5f*nose+.25f*(port+starboard);
            Pitch=(nose-.5f*(port+starboard))/length;
            Roll=(starboard-port)/width;
        }
    }
}
