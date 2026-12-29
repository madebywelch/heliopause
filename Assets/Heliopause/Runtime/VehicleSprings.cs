using UnityEngine;

namespace Heliopause
{
    // A sprung chassis with heave, pitch and roll on three or four unsprung
    // wheels. The collision solver still places a rigid contact plane on the
    // road. Everything here is a deflection from that plane, driven only by how
    // the plane moves and how far the ground under a wheel lies from it, so an
    // observer derives the same ride from the pose and their own ground.
    // Compression runs from full droop. Rest is where the model is drawn.
    internal class VehicleSprings
    {
        // Two milliseconds resolves the 7 Hz wheel hop at any frame rate.
        const float Step=.002f, Jump=1.2f, Crush=.055f;
        // The solver meets a kerb all at once. A tyre rolls up it over part of
        // its radius, so the ground lifts a hub no faster than this whatever
        // slice of a frame the edge fell in. The rest is owed, up to a limit.
        const float Mount=1, Steepest=3.5f, Debt=.12f;

        internal struct Wheel
        {
            internal float x,z,hub,spring,bump,rebound,tyre,travel,rest;
            internal float bed;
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

        readonly VehicleSpec spec;
        internal readonly Wheel[] wheels;
        internal ref readonly Wheel this[int i] => ref wheels[i];
        // Body origin above the contact plane, nose-up and right-up radians.
        internal float Heave {get;set;}
        internal float Pitch {get;set;}
        internal float Roll {get;set;}
        internal bool Moving {get;set;}
        // The frame has left the ground or is about to, and only its weight brings it back.
        internal bool Free {get;set;}
        bool coasting;
        float falling;

        internal float mass,balance,height,pitchInertia,rollInertia;
        internal float heaveRate,pitchRate,rollRate;
        float pull,speed,trailing,sway,skate,pending,quiet;
        Vector4 burden,loose;
        Vector3 place,vertical;
        Quaternion facing;
        bool live;

        // Pulls on the body as the springs last felt them, forward and right.
        internal float Along {get;private set;}
        internal float Lateral {get;private set;}

        internal VehicleSprings(VehicleSpec spec)
        {
            this.spec=spec;
            wheels=new Wheel[spec.Wheels.Length];
            for(int i=0;i<wheels.Length;i++)
            {
                var w=spec.Wheels[i];
                wheels[i]=new Wheel{x=w.X,z=w.Z,hub=w.Hub,spring=w.Spring,bump=w.Bump,rebound=w.Rebound,tyre=w.Tyre,travel=w.Travel,rest=w.Rest,squeeze=w.Rest};
            }
            Burden(spec.Kilograms(TrikeTether.Capacity,CellLedger.Bays),false,default);
        }

        // The rider in the seat and up to four cases on the bed. A change of
        // load is not eased in. The springs settle under it.
        internal void Burden(float vehicleKg,bool rider,Vector4 cases)
        {
            var body=spec.Body;
            var seat=spec.Rider;
            float bare=Mathf.Max(80,vehicleKg-spec.Hubs), pilot=rider?spec.RiderKg:0;
            float total=bare+pilot;
            for(int i=0;i<4;i++)
            {
                cases[i]=i<spec.Cargo.Length && float.IsFinite(cases[i])?Mathf.Clamp(cases[i],0,spec.Cargo[i].Most):0;
                total+=cases[i];
            }
            if(!float.IsFinite(total) || total==mass && cases==burden) return;
            mass=total;
            burden=cases;
            double ahead=(double)bare*body.Z+(double)pilot*seat.Z, up=(double)bare*body.Y+(double)pilot*seat.Y;
            double nose=(double)bare*body.Pitch+(double)pilot*seat.Pitch, lean=(double)bare*body.Roll+(double)pilot*seat.Roll;
            for(int i=0;i<spec.Cargo.Length;i++)
            {
                var at=spec.Cargo[i];
                ahead+=(double)cases[i]*at.Z;
                up+=(double)cases[i]*at.Y;
                nose+=(double)cases[i]*at.Pitch;
                lean+=(double)cases[i]*at.Roll;
            }
            balance=(float)(ahead/mass);
            height=(float)(up/mass);
            float Arm(float kg,float z,float y) => kg*((z-balance)*(z-balance)+(y-height)*(y-height));
            nose+=Arm(bare,body.Z,body.Y);
            nose+=Arm(pilot,seat.Z,seat.Y);
            lean+=(double)bare*Square(body.Y-height);
            lean+=(double)pilot*Square(seat.Y-height);
            for(int i=0;i<spec.Cargo.Length;i++)
            {
                nose+=Arm(cases[i],spec.Cargo[i].Z,spec.Cargo[i].Y);
                lean+=(double)cases[i]*Square(spec.Cargo[i].Y-height);
            }
            pitchInertia=(float)nose;
            rollInertia=(float)lean;
            Moving=true;
        }

        static float Square(float a) => a*a;
        static float Limit(float a,float most) => a/(1+Mathf.Abs(a)/most);

        internal void Forget() => live=coasting=Free=false;

        // What is left of a sideways pull once the flywheel has done its part.
        static float Beyond(float a,float most) => a>most?a-most:a< -most?a+most:0;

        // Both wheels of one side well clear and still rising, or the weight
        // out beyond the wheels it stands on. Bank is the ground's own lean.
        // The small angles here stop being true soon after.
        internal bool Tipping(float bank)
        {
            float lean=bank+Roll;
            return Mathf.Abs(Roll)>.34f && Roll*rollRate>0 || lean*rollRate>=0 && Mathf.Abs(lean)>Mathf.Atan(.5f*spec.Track/height);
        }

        // A vehicle that is rolling over hangs its wheels at full droop.
        // Keep is the share of its sag that the frame still has, for one that a crane takes the weight of.
        internal void Hang(float keep=0)
        {
            live=coasting=Free=false;
            Moving=true;
            (Heave,Pitch,Roll)=(Heave*keep,Pitch*keep,Roll*keep);
            heaveRate=pitchRate=rollRate=0;
            for(int i=0;i<wheels.Length;i++)
            {
                ref var w=ref wheels[i];
                w.lift=Mathf.MoveTowards(w.squeeze,0,.004f)-w.rest;
                w.squeeze=w.rest+w.lift;
                w.rut=w.lift-1;
                w.rate=w.closing=w.owed=w.Load=0;
            }
        }

        // Back on its wheels in a new plane, with the attitude it came down in.
        internal void Land(float heave,float pitch,float roll,float sink)
        {
            Heave=heave;
            Pitch=pitch;
            Roll=roll;
            heaveRate=sink;
            pitchRate=rollRate=0;
            Moving=true;
            for(int i=0;i<wheels.Length;i++)
            {
                ref var w=ref wheels[i];
                w.squeeze=Mathf.Clamp(w.rest+w.lift-heave-pitch*w.z-roll*w.x,0,w.travel);
            }
        }

        // Every wheel has left the ground. What the frame and the wheels do together is
        // handed over: the climb at the origin in m/s, and the turns nose up and right up in
        // rad/s. The rest dies out in the springs. The contact plane becomes one that the
        // tyres reach at full droop.
        internal (float climb,float nose,float lean) Leave()
        {
            float all=mass, sum=mass*(heaveRate+pitchRate*balance), low=mass*(Heave-wheels[0].rest);
            foreach(var w in wheels)
            {
                all+=w.hub;
                sum+=w.hub*w.rate;
                low+=w.hub*w.lift;
            }
            float climb=sum/all, shift=low/all, turned=pitchInertia*pitchRate, about=pitchInertia, rolled=rollInertia*rollRate, across=rollInertia;
            foreach(var w in wheels)
            {
                float arm=w.z-balance;
                turned+=w.hub*arm*(w.rate-climb);
                about+=w.hub*arm*arm;
                rolled+=w.hub*w.x*(w.rate-climb);
                across+=w.hub*w.x*w.x;
            }
            float nose=turned/about, lean=rolled/across;
            climb-=nose*balance;
            for(int i=0;i<wheels.Length;i++)
            {
                ref var w=ref wheels[i];
                w.lift-=shift+Pitch*w.z+Roll*w.x;
                w.rate-=climb+nose*w.z+lean*w.x;
            }
            Heave-=shift;
            heaveRate-=climb;
            pitchRate-=nose;
            rollRate-=lean;
            Pitch=Roll=0;
            return (climb,nose,lean);
        }

        // Nothing under the wheels, and everything falls together. The dampers bring them to full droop.
        internal void Coast(float dt)
        {
            Moving=Free=true;
            live=false;
            trailing=speed;
            sway=skate=quiet=pending=0;
            float ease=1-Mathf.Exp(-8*dt), up=(Heave-wheels[0].rest)*ease, nose=Pitch*ease, lean=Roll*ease;
            Heave-=up;
            Pitch-=nose;
            Roll-=lean;
            for(int i=0;i<wheels.Length;i++)
            {
                ref var w=ref wheels[i];
                w.lift-=up+nose*w.z+lean*w.x;
                w.rut=w.lift-1;
                w.road=w.sink=w.owed=w.Load=0;
            }
            int n=Mathf.Max(1,Mathf.CeilToInt(Mathf.Min(dt,.1f)/Step));
            for(int i=0;i<n;i++) Advance(Mathf.Min(dt,.1f)/n,0,0,0,0,0,0);
        }

        // The same for somebody who only sees it fly. How fast it falls is told by its place.
        internal void Coast(Vector3 position,Vector3 up,float dt)
        {
            if(!(dt>0)) return;
            if(!coasting) heaveRate=pitchRate=rollRate=falling=0;
            else if((position-place).sqrMagnitude<4) falling=Mathf.Lerp(Vector3.Dot(position-place,up)/dt,falling,Mathf.Exp(-dt/.05f));
            if(!coasting) for(int i=0;i<wheels.Length;i++) wheels[i].rate=0;
            coasting=true;
            place=position;
            Coast(dt);
        }

        // Down on a new contact plane, with the attitude and the speeds of the frame.
        internal void Touch(Vector3 position,Quaternion rotation,Vector3 up,float gravity,Vector4 soil,Vector4 bed,
            float heave,float pitch,float roll,float sink,float nose,float lean,float now)
        {
            place=position;
            facing=rotation;
            vertical=up;
            loose=soil;
            pull=gravity;
            speed=trailing=now;
            sway=skate=pending=quiet=0;
            live=Moving=true;
            coasting=false;
            (Heave,Pitch,Roll)=(heave,pitch,roll);
            (heaveRate,pitchRate,rollRate)=(sink,nose,lean);
            for(int i=0;i<wheels.Length;i++)
            {
                ref var w=ref wheels[i];
                var hub=position+rotation*new Vector3(w.x,0,w.z);
                w.bed=bed[i];
                w.rut=soil[i]*Rut(hub.x,hub.z)+w.bed;
                w.squeeze=Mathf.Clamp(w.squeeze,0,w.travel);
                w.lift=heave+pitch*w.z+roll*w.x-w.rest+w.squeeze;
                w.rate=sink+nose*w.z+lean*w.x;
                w.closing=w.owed=w.Load=0;
                w.struck=false;
            }
        }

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
        // ground under each wheel, bed the ground's height off the plane there.
        internal void Track(Vector3 position,Quaternion rotation,Vector3 up,float gravity,Vector4 soil,Vector4 bed,float dt)
        {
            if(!(dt>0 && gravity is >=0 and <=40 && up.sqrMagnitude is >.98f and <1.02f && position.sqrMagnitude<1e10f &&
                Quaternion.Dot(rotation,rotation) is >.98f and <1.02f && soil.sqrMagnitude<4.01f && bed.sqrMagnitude<100)) return;
            if(coasting)
            {
                Touch(position,rotation,up,gravity,soil,bed,Heave,Pitch,Roll,falling,0,0,0);
                return;
            }
            bool level=true;
            for(int i=0;i<wheels.Length;i++)
            {
                level&=Mathf.Abs(wheels[i].bed-bed[i])<.0002f;
                wheels[i].bed=bed[i];
            }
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
            bool still=position==place && rotation==facing && soil==loose && level;
            // A parked vehicle wakes when the ship under it leans a tenth of a degree.
            if(!Moving && still && Mathf.Abs(pull-gravity)<.001f && (up-vertical).sqrMagnitude<3e-6f) return;
            vertical=up;
            loose=soil;
            pull=Mathf.Lerp(gravity,pull,Mathf.Exp(-4*dt));
            if(Mathf.Abs(pull-gravity)<.0005f) pull=gravity;

            Vector3 ahead=rotation*Vector3.forward, side=rotation*Vector3.right, over=rotation*Vector3.up;
            Vector3 was=facing*Vector3.forward;
            float climb=Vector3.Dot(ahead,up), bank=Vector3.Dot(side,up);
            // Speed over the ground alone. A kerb lifts the plane without
            // moving the vehicle along it.
            float now=Vector3.Dot(position-place,ahead-up*climb)/(Mathf.Max(.1f,1-climb*climb)*dt);
            float turn=Mathf.Clamp(Vector3.Dot(Vector3.Cross(was,ahead),over)/dt,-6,6)*now;
            // Tyre forces along the road also carry the body up or down it.
            // Without this a stop on a steady grade would read as a bump.
            float carry=(now-speed)*climb+turn*bank*dt;
            // Wheels that can slide also stop sliding, against a bank or a wall.
            float drift=spec.Slides?Vector3.Dot(position-place,side-up*bank)/(Mathf.Max(.1f,1-bank*bank)*dt):0;
            speed=now;
            heaveRate+=carry;
            int n=Mathf.Max(1,Mathf.CeilToInt(dt/Step));
            float h=dt/n, weight=pull*Mathf.Max(0,Vector3.Dot(over,up));
            for(int i=0;i<wheels.Length;i++)
            {
                ref var w=ref wheels[i];
                w.rate+=carry;
                var contact=new Vector3(w.x,0,w.z);
                var hub=position+rotation*contact;
                w.road=Vector3.Dot(hub-place-facing*contact,up)/n;
                w.sink=(soil[i]*Rut(hub.x,hub.z)+w.bed-w.rut-w.owed)/n;
            }
            place=position;
            facing=rotation;
            float reach=Mathf.Min(Steepest,Mount+Mathf.Abs(now))*h;
            for(int i=0;i<n;i++) Advance(h,weight,climb*pull,bank*pull,turn,drift,reach);

            float energy=Mathf.Abs(heaveRate)+Mathf.Abs(pitchRate)+Mathf.Abs(rollRate);
            for(int i=0;i<wheels.Length;i++) energy+=Mathf.Abs(wheels[i].rate)+Mathf.Abs(wheels[i].owed);
            if(!float.IsFinite(energy+Heave+Pitch+Roll))
            {
                Rest(position,rotation,up,gravity,soil);
                return;
            }
            // A slow lean starts from rest, so stay awake for half a second.
            quiet=!still || energy>.0006f || Mathf.Abs(trailing)>.002f || pull!=gravity?0:quiet+dt;
            Moving=quiet<.5f;
        }

        void Advance(float h,float weight,float uphill,float across,float turn,float drift,float reach)
        {
            var ride=spec.Springs;
            float push=(speed-trailing)/.07f, slew=(drift-skate)/.07f;
            trailing+=push*h;
            skate+=slew*h;
            sway+=(turn+slew-sway)*Mathf.Min(1,h/.09f);
            float along=uphill+Limit(push,ride.Surge*pull), lateral=across+Limit(sway,ride.Sway*pull)+Beyond(sway,ride.Steady/(mass*height));
            (Along,Lateral)=(along,lateral);
            // The hubs pull a light vehicle down over a crest. They do nothing
            // for one that is already standing on the wheels of one side.
            float share=float.PositiveInfinity;
            if(spec.Slides && !Free)
            {
                float borne=0;
                foreach(ref var w in System.MemoryExtensions.AsSpan(wheels)) borne+=w.Load;
                share=mass*spec.Tread.Cling/wheels.Length*Mathf.Clamp01(1-borne/(mass*Mathf.Max(.2f,weight)));
            }
            // The flywheel rides on the axles. The body leans against it out of
            // a corner, and the tyres are not asked to carry the difference.
            float heel=ride.Lean>0?ride.Lean*mass*height*Mathf.Clamp(sway,-9,9):0;
            float lift=0,nose=mass*along*height,lean=mass*lateral*height+heel;
            for(int i=0;i<wheels.Length;i++)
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
                // A bump is held down. In a real fall nothing chases the ground.
                float gap=Mathf.Min(0,dent), leaving=Mathf.Max(0,w.rate-w.climb)*Mathf.Min(1,-gap/.03f);
                float hold=Free?0:Mathf.Max(-share,(gap*ride.Chase-leaving*ride.Catch)*mass);
                float brace=heel==0?0:-heel/(wheels.Length*w.x);
                w.rate+=((ground-force+brace)/w.hub-weight+(Free?0:gap*ride.HubChase-leaving*ride.HubCatch))*h;
                lift+=force+hold;
                nose+=(force+hold)*(w.z-balance);
                lean+=(force+hold)*w.x;
            }
            if(ride.Still>0)
            {
                // A spinning wheel leans slowly. It eases rocking over a ditch
                // and takes the snap out of a stone under one side.
                nose-=Mathf.Clamp(ride.Still*pitchRate,-ride.Calm,ride.Calm);
                lean-=Mathf.Clamp(ride.Still*rollRate,-ride.Calm,ride.Calm);
            }
            float spin=nose/pitchInertia*h;
            pitchRate+=spin;
            heaveRate+=(lift/mass-weight)*h-spin*balance;
            rollRate+=lean/rollInertia*h;
            float Road((int a,int b) pair) => (wheels[pair.a].road+wheels[pair.b].road)*.5f;
            float front=Road(spec.Nose), rear=Road(spec.Tail);
            Heave+=heaveRate*h-(front+rear)*.5f;
            Pitch+=pitchRate*h-(front-rear)/spec.Base;
            Roll+=rollRate*h-(Road(spec.Starboard)-Road(spec.Port))/spec.Track;
            for(int i=0;i<wheels.Length;i++)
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
        void Rest(Vector3 position,Quaternion rotation,Vector3 up,float gravity,Vector4 soil)
        {
            place=position;
            facing=rotation;
            vertical=up;
            loose=soil;
            pull=gravity;
            speed=trailing=sway=skate=pending=quiet=heaveRate=pitchRate=rollRate=0;
            live=Moving=true;
            float weight=gravity*Mathf.Max(0,Vector3.Dot(rotation*Vector3.up,up));
            float climb=gravity*Vector3.Dot(rotation*Vector3.forward,up), bank=gravity*Vector3.Dot(rotation*Vector3.right,up);
            float length=spec.Base, width=spec.Track;
            float front=mass*Mathf.Max(0,(weight*(spec.HalfBase+balance)-climb*height)/length), rear=mass*weight-front;
            float roll=mass*bank*height/width;
            for(int i=0;i<wheels.Length;i++)
            {
                ref var w=ref wheels[i];
                // A pair shares its axle and leans the outer wheel. Two pairs
                // share the lean as well.
                bool ahead=w.z>0;
                float load=ahead?front:rear;
                if(w.x!=0)
                {
                    load*=.5f;
                    float tip=Mathf.Clamp(spec.Nose.a!=spec.Nose.b?roll*.5f:roll,-load,load);
                    load+=w.x<0?tip:-tip;
                }
                float low=0, high=w.travel;
                for(int k=0;k<20;k++)
                {
                    float mid=(low+high)*.5f;
                    if(w.Push(mid)<load) low=mid;
                    else high=mid;
                }
                var hub=position+rotation*new Vector3(w.x,0,w.z);
                w.rut=soil[i]*Rut(hub.x,hub.z)+w.bed;
                w.squeeze=low;
                w.Load=load+w.hub*weight;
                w.lift=w.rut-Mathf.Min(Crush,(Mathf.Sqrt(1+48*w.Load/w.tyre)-1)/24);
                w.rate=w.closing=w.owed=0;
                w.struck=low>.74f*w.travel;
            }
            float Height(int i) => wheels[i].rest+wheels[i].lift-wheels[i].squeeze;
            float Pair((int a,int b) pair) => pair.a==pair.b?Height(pair.a):.5f*(Height(pair.a)+Height(pair.b));
            float nose=Pair(spec.Nose), port=Height(spec.Tail.a), starboard=Height(spec.Tail.b);
            Heave=.5f*nose+.25f*(port+starboard);
            Pitch=(nose-.5f*(port+starboard))/length;
            Roll=(Pair(spec.Starboard)-Pair(spec.Port))/width;
        }
    }

    // The trike's three wheels by name, as its model and dash know them.
    internal sealed class TrikeSprings : VehicleSprings
    {
        internal const float FrontTravel=.140f, RearTravel=.085f, FrontRest=.020f, RearRest=.012f;
        internal ref readonly Wheel Front => ref wheels[0];
        internal ref readonly Wheel Left => ref wheels[1];
        internal ref readonly Wheel Right => ref wheels[2];

        internal TrikeSprings():base(VehicleSpec.Trike) {}

        internal void Carry(float vehicleKg,bool rider,float caseKg) => Burden(vehicleKg,rider,new Vector4(caseKg,0));
        // Three points make a plane, so no wheel ever hangs off it.
        internal void Follow(Vector3 position,Quaternion rotation,Vector3 up,float gravity,Vector3 soil,float dt) =>
            Track(position,rotation,up,gravity,soil,default,dt);
    }
}
