using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The body language of one animal. Everything here follows from the pose the
    // field publishes, so guests and the host see the same steps without another
    // byte on the wire. Joint turns are kept in body space: a bone at rest has no
    // rotation, and its matrix moves skin straight from the sculpt to the pose.
    internal sealed class FaunaMotion : IFaunaPose
    {
        // At fixed wing area, air density and sweep, lift grows with the
        // square of stroke rate. Whole cycles keep WickFlight continuous
        // when its clock wraps every second.
        internal static float Wingbeats(float atLowPull) =>
            Ceil(atLowPull*Sqrt(Orbit.GravityAt(0)/1.8f));

        struct Spring
        {
            public float x,v;
            // Short steps keep a stiff ear stable through a slow frame.
            public void Step(float target,float rate,float damping,float dt)
            {
                int n=Max(1,CeilToInt(dt*90));
                float h=dt/n;
                for(int i=0;i<n;i++)
                {
                    v+=h*(rate*rate*(target-x)-2*damping*rate*v);
                    x+=h*v;
                }
            }
            public void Rest(float target) => (x,v)=(target,0);
        }

        // Something an animal does now and then: when it began and when it is next due.
        struct Habit
        {
            public float start,due;
            public int side;
            public float Age(float now) => now-start;
        }

        struct Leg
        {
            public int blade,upper,fore,cannon,pastern,hoof,girdle,row;
            public bool hind;
            public float side;
            public Vector3 toe,pole;
            public float thigh,span,chord;
        }

        const float HoofTip=.050f, Undulate=2*PI*5.4f;
        static readonly float[] NeckPitch={.34f,.28f,.22f,.16f}, NeckYaw={.13f,.16f,.18f,.18f};
        // Reaching for the ground, the neck hinges at the withers and stays long.
        static readonly float[] NeckReach={.60f,.33f,.12f,-.05f};

        readonly FaunaRig.Bone[] bones;
        readonly FaunaBuild build;
        readonly bool hunter,climber;
        readonly float span; // Between the girdles, for the pitch of the body
        readonly Quaternion[] turn;
        readonly Vector3[] place;
        readonly float[] size;
        readonly Dictionary<string,int> index=new();
        readonly Leg[] legs;
        readonly int root,middle,belly,head,jaw,tongue,muzzle;
        readonly int[] neck,tail,ears,tips,uppers,lowers,eyes;
        readonly int[] sails; // Spines of a sail, front last. Empty on most animals
        readonly int[] ahead,behind; // Spine joints either side of the middle
        uint random;

        float walk,trot,bound,run,watch,feed,bank,steer,level,lean,crouch,excess,sway,look,upraised,stalk,leap;
        float lastY,lastVy,lastSpeed,surge,heave,lift,tilt;
        Spring neckPitch,neckYaw,gut,crest,headPitch,mast;
        float groundPitch,groundBank;
        float soar,dip; // Pitch of a leap in degrees, and how far the chest sinks round it
        readonly Spring[] earLift=new Spring[2],earTurn=new Spring[2];
        readonly Vector2[] whip=new Vector2[5];
        Habit blink,flick,shift,shake,glance;
        float weight,upright,jawOpen,reach,squint,drowse;
        FaunaGesture act;    // Eased, in the units of the targets
        float lips,gulp;     // How far the lips are held to a height, and a swallow on its way up
        Vector2 gaze;
        float now=float.NegativeInfinity;
        bool settle;

        public float Seconds => now;
        public float Lungs { get; private set; }
        public float Crest => crest.x;
        public float Young { get; private set; }
        public float Old { get; private set; }
        public float Flush { get; private set; }
        public float Dead { get; private set; }

        internal FaunaMotion(FaunaRig.Bone[] bones,FaunaBuild build,uint id)
        {
            this.bones=bones;
            this.build=build;
            hunter=build==FaunaBuild.All[FaunaPopulation.Riftstalker];
            climber=build.Grip>0;
            turn=new Quaternion[bones.Length];
            place=new Vector3[bones.Length];
            size=new float[bones.Length];
            random=id*747796405u|1;
            for(int i=0;i<bones.Length;i++) index[bones[i].Name]=i;
            int At(string name) => index[name];
            int[] Chain(string name,int n) { var c=new int[n]; for(int i=0;i<n;i++) c[i]=At(name+i); return c; }
            int[] Pair(string name) => new[]{At(name+"L"),At(name+"R")};
            root=At("root"); middle=At("spine3"); belly=At("belly");
            head=At("head"); jaw=At("jaw"); tongue=At("tongue"); muzzle=At("muzzle");
            neck=Chain("neck",4); tail=Chain("tail",5);
            ears=Pair("ear"); tips=Pair("tip"); uppers=Pair("upper"); lowers=Pair("lower"); eyes=Pair("eye");
            ahead=new[]{At("spine4"),At("spine5")};
            behind=new[]{At("spine2"),At("spine1"),At("spine0"),At("pelvis")};
            sails=index.ContainsKey("sail0")?Chain("sail",4):Array.Empty<int>();
            string[] rows=build.Rows==3?new[]{"front","middle","rear"}:new[]{"front","rear"};
            legs=new Leg[2*build.Rows];
            for(int i=0;i<legs.Length;i++)
            {
                string name=rows[i/2],side=(i&1)==0?"L":"R";
                ref var leg=ref legs[i];
                leg.row=i/2;
                leg.side=(i&1)==0?-1:1;
                leg.hind=leg.row==build.Rows-1;
                leg.blade=leg.hind?-1:At(name+"Blade"+side);
                leg.upper=At(name+"Upper"+side); leg.fore=At(name+"Fore"+side); leg.cannon=At(name+"Cannon"+side);
                leg.pastern=At(name+"Pastern"+side); leg.hoof=At(name+"Hoof"+side);
                leg.girdle=bones[leg.blade>=0?leg.blade:leg.upper].Parent;
                leg.toe=Vector3.Scale(build.Feet[leg.row],new Vector3(leg.side,1,1));
                // The way the elbow or stifle points off the line of the leg.
                leg.pole=Vector3.ProjectOnPlane(P(leg.fore)-P(leg.upper),P(leg.pastern)-P(leg.upper)).normalized;
                leg.thigh=(P(leg.fore)-P(leg.upper)).magnitude;
                leg.chord=(P(leg.pastern)-P(leg.upper)).magnitude;
                leg.span=leg.thigh+(P(leg.pastern)-P(leg.fore)).magnitude;
            }
            span=(P(legs[0].upper).z-P(legs[^1].upper).z)*.906f;
            blink.due=flick.due=0;
            shift.due=3*Roll(); shake.due=9+25*Roll(); glance.due=2*Roll();
        }

        Vector3 P(int bone) => bones[bone].Pivot;

        float Roll()
        {
            random^=random<<13; random^=random>>17; random^=random<<5;
            return (random>>8)*(1f/16777216);
        }

        static float Rise(float a,float b,float x) => SmoothStep(0,1,(x-a)/(b-a));
        // One smooth swell from 0 to 1 and back.
        static float Swell(float t,float attack,float hold,float release) =>
            Rise(0,attack,t)*(1-Rise(attack+hold,attack+hold+release,t));
        static Quaternion Pitch(float degrees) => Quaternion.AngleAxis(degrees,Vector3.right);
        static Quaternion Yaw(float degrees) => Quaternion.AngleAxis(degrees,Vector3.up);
        static Quaternion Bank(float degrees) => Quaternion.AngleAxis(degrees,Vector3.forward);

        void Ease(ref float x,float target,float rate,float dt) =>
            x=settle?target:Lerp(target,x,Exp(-rate*dt));

        void Follow(ref Spring s,float target,float rate,float damping,float dt)
        {
            if(settle) s.Rest(target);
            else s.Step(target,rate,damping,dt);
        }

        bool Due(ref Habit habit,float wait,float spread)
        {
            if(now<habit.due) return false;
            habit.start=now;
            habit.side=Roll()<.5f?0:1;
            habit.due=now+wait+spread*Roll();
            return true;
        }

        void Set(int bone,Quaternion local,Vector3 offset=default)
        {
            int parent=bones[bone].Parent;
            turn[bone]=turn[parent]*local;
            place[bone]=place[parent]+turn[parent]*(size[parent]*(P(bone)-P(parent)+offset));
            size[bone]=size[parent];
        }

        void Hinge(int bone,float degrees,Vector3 offset=default) =>
            Set(bone,Quaternion.AngleAxis(degrees+bones[bone].Neutral,bones[bone].Axis),offset);

        public void Advance(in FaunaContact a,float seconds) => Advance(in a,seconds,a.Soles);

        // A deliberately raised hoof changes its target, not the slope under the animal.
        internal void Advance(in FaunaContact a,float seconds,Vector4 ground)
        {
            float dt=seconds-now;
            settle=!(dt>=0 && dt<.3f);
            if(settle)
            {
                // Out of sight for a while. Take up the present pose at once and
                // let habits that would have run meanwhile lapse.
                dt=1f/60;
                float skip=float.IsInfinity(now)?seconds:seconds-now;
                blink.due+=skip; flick.due+=skip; shift.due+=skip;
                shake.due+=skip; glance.due+=skip;
                blink.start=flick.start=shift.start=shake.start=glance.start=seconds-99;
            }
            now=seconds;
            Feel(in a,dt);
            var fall=a.Dead?FaunaModels.Collapse(in a):default;
            Trunk(in a,fall,dt,ground);
            excess=0;
            for(int i=0;i<legs.Length;i++) Limb(ref legs[i],i,in a,fall);
            Ease(ref crouch,Min(.09f,excess*1.15f),excess>crouch?26:5,dt);
            Neck(in a,fall,dt);
            Tail(in a,fall,dt);
            if(fall.z>0) Topple(fall);
        }

        // Turn the published state into eased intentions, and decide on habits.
        void Feel(in FaunaContact a,float dt)
        {
            float living=a.Dead?0:1, v=a.Speed/Max(.01f,a.Scale), pace=FaunaModels.Pace(in a);
            walk=Rise(.015f,.37f,pace);
            FaunaModels.Gait(in a,out trot,out bound);
            Ease(ref run,FaunaModels.Run(in a),8,dt);
            // Vigilance lifts the head of a grazer and lowers that of a hunter.
            Ease(ref watch,hunter?0:Rise(0,1,Max(a.Alarm,a.Vigilance)*living),9,dt);
            Ease(ref stalk,hunter?Rise(0,1,a.Vigilance)*living:0,5,dt);
            Ease(ref leap,(hunter?a.Pounce:climber?a.Leap:.4f*a.Leap)*living,30,dt);
            Ease(ref soar,a.Air.w,12,dt);
            Ease(ref dip,climber?a.Air.z*living:0,30,dt);
            Ease(ref feed,Rise(0,1,a.Graze)*(1-watch)*(1-a.Rest)*living,7,dt);
            Ease(ref steer,Clamp(a.TurnRate*.55f,-1,1),6,dt);
            Ease(ref bank,Clamp(v*a.TurnRate*.13f,-.24f,.24f),5,dt);
            Young=a.LifespanYears>0?1-Clamp01(a.Maturity):0;
            Old=a.LifespanYears>0?SmoothStep(0,1,InverseLerp(.65f,.88f,a.AgeYears/a.LifespanYears)):0;
            Flush=a.Breath.y;
            Dead=a.Dead?1:0;

            // The ribs fill faster than they empty.
            float t=Repeat(a.Breath.x/(2*PI)+(a.Id&255)/256f,1);
            float lungs=2*(t<.4f?SmoothStep(0,1,t/.4f):1-SmoothStep(0,1,(t-.4f)/.6f))-1;
            Lungs=lungs*(1+1.5f*a.Breath.y)*living;

            // Momentum that the loose parts feel, from motion over the ground.
            float gain=settle?0:(v-lastSpeed)/Max(dt,.001f);
            lastSpeed=v;
            Ease(ref surge,Clamp(gain,-9,9),12,dt);

            Act(in a,living,dt);
            float calm=(1-walk)*(1-watch)*(1-stalk)*(1-lips)*living;
            Due(ref blink,run>.3f?1.6f:2.4f,3.6f);
            Due(ref flick,watch>.5f?.7f:1.6f,watch>.5f?1.6f:4.5f);
            Due(ref glance,1.1f,2.8f);
            if(glance.start==now) gaze=new Vector2(2*Roll()-1,2*Roll()-1);
            if(calm>.9f && Due(ref shift,5,9)) weight=weight!=0 && Roll()<.35f?0:shift.side*2-1;
            if(calm<.5f) weight=0;
            Ease(ref upright,weight*calm*(1-Rise(.05f,.3f,a.Rest)),2.6f,dt);
            float wet=Shader.GetGlobalFloat(RainAmount);
            if(a.Gaze.Nibble!=0) shake.due=Max(shake.due,now+4);
            if(living>0 && run<.1f && a.Rest<.05f && feed<.3f) Due(ref shake,wet>.25f?7:40,wet>.25f?9:70);
            Follow(ref crest,Max(.55f*Max(watch,stalk),a.Alarm*living,act.Crest)-.35f*a.Rest,9,.6f,dt);
        }

        // Each part follows at its own weight: a jaw at once, a trunk late.
        void Act(in FaunaContact a,float living,float dt)
        {
            var to=FaunaGestures.Of(in a);
            // Rams come down on each other faster than they rise.
            float brisk=climber && (a.Act is FaunaAct.Rear or FaunaAct.Clash)?1.7f:1;
            Ease(ref act.Neck,to.Neck*living,5.5f*brisk,dt);
            Ease(ref act.NeckYaw,to.NeckYaw*living,4.2f,dt);
            Ease(ref act.Face,to.Face*living,6*brisk,dt);
            Ease(ref act.Jaw,to.Jaw*living,16,dt);
            Ease(ref act.Rear,to.Rear*living,to.Rear<act.Rear?9*brisk:9,dt);
            Ease(ref act.Kneel,to.Kneel*living,4,dt);
            Ease(ref act.Lean,to.Lean*living,7,dt);
            Ease(ref act.Tail,to.Tail*living,8,dt);
            Ease(ref act.Crest,to.Crest*living,3.5f,dt);
            Ease(ref act.Swell,to.Swell*living,3,dt);
            Ease(ref lips,to.Reach?living:0,3.6f,dt);
            // Hold the last height while the head comes away from it.
            if(to.Reach) { if(lips<.03f) act.LipHeight=to.LipHeight; else Ease(ref act.LipHeight,to.LipHeight,7,dt); }
            gulp=a.Act==FaunaAct.Drink && FaunaGestures.Sip(in a,out float draught)>.9f && draught>1.9f?Repeat(draught*.95f,1):-1;
        }
        static readonly int RainAmount=Shader.PropertyToID("_RainAmount");

        // How far through its stride a girdle is. Zero is the middle of stance.
        float Beat(in FaunaContact a,int row) => a.Phase+2*PI*(FaunaModels.Lag(in a,row*2)-.25f);

        void Trunk(in FaunaContact a,Vector4 fall,float dt,Vector4 ground)
        {
            float limp=fall.w, moving=walk*(1-fall.y), strut=moving*(1-trot);
            int last=build.Rows-1;
            float f=Beat(in a,0), r=Beat(in a,last);
            // Vault over stiff legs at a walk, sink onto springs at a trot. In a
            // bound both feet of a pair land together and the girdle dives once.
            float Height(float beat) => moving*build.Vault*Lerp(Lerp(.008f,-.017f,trot)*Cos(2*beat),-.052f*Cos(beat),bound);
            float front=Height(f),rear=Height(r),centre=last==2?Height(Beat(in a,1)):.5f*(front+rear);

            // Fore knees first, then the haunches. Rising replays it backwards,
            // so the rump comes up while the animal still kneels.
            // A hunter sits before it lowers its chest.
            float kneel=Rise(build.Kneel.x,build.Kneel.y,a.Rest),sit=Rise(build.Sit.x,build.Sit.y,a.Rest);
            // A climber rears about its hips and leans by degrees. The others only
            // lift the forehand and throw their weight.
            float reared=climber?act.Rear:0, raised=act.Rear-reared, tipped=climber?act.Lean:0, weighed=act.Lean-tipped;
            front-=build.KneelBy*Max(kneel,.55f*act.Kneel)+FaunaBuild.Creep*stalk*(1-leap)-.30f*raised+.045f*Max(0,weighed);
            rear-=build.SitBy*sit+FaunaBuild.Haunch*stalk*(1-leap)+.10f*raised+.04f*Max(0,-weighed);
            // Slack legs give way before the body tips over.
            float give=.16f*Rise(0,.6f,fall.y);
            front-=give*1.2f; rear-=give;
            front-=dip; rear-=.72f*dip;
            float flight=climber?leap:0, pounce=leap-flight;

            float highs=0,fore=0,aft=0,port=0;
            int feet=legs.Length;
            for(int i=0;i<feet;i++)
            {
                float sole=(i<4?ground[i]:a.RearSoles[i-4])*(1-flight);
                highs+=sole/feet;
                if(i<2) fore+=.5f*sole;
                if(i>=feet-2) aft+=.5f*sole;
                port+=((i&1)==0?-2:2)*sole/feet;
            }
            Ease(ref lift,highs*.9f,9,dt);
            Ease(ref tilt,(fore-aft)*build.Poise,7,dt);
            // The ground under it, as the four corners feel it.
            Ease(ref groundPitch,build.Grip*Atan2(aft-fore,Abs(build.Feet[0].z-build.Feet[^1].z)+.0001f)*Rad2Deg*(1-flight),9,dt);
            Ease(ref groundBank,build.Grip*Atan2(port,2*Abs(build.Feet[0].x)+.0001f)*Rad2Deg*(1-flight),9,dt);
            // Stand upright on a slope. The published pose lies along it.
            var up=a.Up.sqrMagnitude>.5f?Quaternion.Inverse(Quaternion.LookRotation(
                Vector3.ProjectOnPlane(a.Forward,a.Normal),a.Normal))*a.Up:Vector3.up;
            float stands=1-Max(a.Rest,fall.y);
            Ease(ref level,Atan2(up.x,up.y)*.85f*stands-port*.8f*stands,6,dt);
            Ease(ref lean,Atan2(up.z,up.y)*.4f*stands,6,dt);

            float graze=feed*(1-upraised);
            front-=build.Stoop*Max(graze,lips*Clamp01(1-2*act.LipHeight));
            float y=(front+centre*.4f+rear)/2+lift-crouch-.020f*moving-.012f*run-.010f*Old+.285f*pounce;
            if(settle) lastY=y;
            float vy=(y-lastY)/Max(dt,.001f);
            if(settle) lastVy=0;
            Ease(ref heave,settle?0:Clamp((vy-lastVy)/Max(dt,.001f),-14,14),24,dt);
            lastY=y; lastVy=vy;

            // The chest and rump swing over whichever foot is carrying them.
            float chest=-.013f*build.Swagger*Cos(f)*strut, rump=-.016f*build.Swagger*Cos(r)*strut;
            Ease(ref sway,.026f*upright,4,dt);
            float pitch=Atan2(rear-front,span)*Rad2Deg+Rad2Deg*(-tilt+lean)-1.6f*surge*.35f*(1-a.Rest)-13*pounce*(1-pounce*.55f)-.62f*soar*flight+tipped;
            float roll=-Rad2Deg*(bank+level);
            Tremble(out float shiver,out _);
            size[root]=1;
            turn[root]=Yaw(Rad2Deg*(chest-rump)*.4f)*Bank(roll)*Pitch(pitch);
            place[root]=P(root)+new Vector3(.5f*(chest+rump)+sway-.02f*bank,y,.065f*graze+.004f*surge+.078f*pounce+.085f*weighed);
            if(reared>.001f)
            {
                // Up on the hind legs, about the hips.
                var hips=place[root]+turn[root]*(P(legs[^1].upper)-P(root));
                hips.x=place[root].x;
                var tilted=Pitch(-58*reared);
                place[root]=hips+tilted*(place[root]-hips)-new Vector3(0,.05f*reared,0);
                turn[root]=tilted*turn[root];
            }

            // Rounded as the hind feet swing in, hollow as they drive away.
            float gather=build.Rear*(bound*moving*Cos(r+.55f*PI)-.9f*pounce-.9f*flight*Clamp(soar/22,-.8f,1)), ripple=.8f*strut*Sin(2*r);
            // Sprawled limbs row the body along, so the whole back snakes.
            float snake=build.Sprawls?5.5f*moving:1.2f*build.Swagger*strut, tip=build.Swagger*strut;
            float bend=steer*(1-.3f*bound);
            float sag=1.4f*Old+.5f*Lungs*.15f;
            Set(middle,Quaternion.identity);
            for(int i=0;i<ahead.Length;i++)
                Set(ahead[i],Yaw(3.4f*bend+snake*Sin(f))*Bank(shiver*(1+.4f*i)+1.1f*tip*Cos(f))*
                    Pitch(3.8f*gather+ripple+4.5f*graze-sag-2.0f*kneel*(1-sit)));
            for(int i=0;i<behind.Length;i++)
            {
                bool pelvis=i==behind.Length-1;
                float hips=pelvis?-2.6f*tip*Cos(r)-3.6f*upright+((a.Id&1)==0?9:-9)*a.Rest:0;
                Set(behind[i],Yaw(-2.7f*bend-.85f*snake*Sin(r))*Bank(-shiver*(.8f+.25f*i)+hips)*
                    Pitch(-(pelvis?5.4f:3.9f)*gather-ripple+sag*.7f-(pelvis?5:1.5f)*sit));
            }
            // The gut lags the frame that carries it, and settles on the ground.
            Follow(ref gut,-.0011f*heave+.0012f*surge,17,.32f,dt);
            Set(belly,Quaternion.identity,new Vector3(-.03f*steer*run,gut.x-.0045f*Lungs+.030f*a.Rest,-.6f*gut.x));
            if(sails.Length>0) Sail(in a,fall,shiver,dt);
        }

        // Tall spines lag the back that carries them. They fan wide to take the
        // sun at rest, lean into a turn and fold back for a dash.
        void Sail(in FaunaContact a,Vector4 fall,float shiver,float dt)
        {
            float basking=(1-walk)*(1-watch)*(1-fall.y);
            float breeze=Sin(now*1.7f+(a.Id&63))*.9f+Sin(now*2.9f)*.5f;
            Follow(ref mast,-26*(bank+level*.4f)-1.6f*shiver+7*basking*Sin(now*.19f+(a.Id&31))+breeze,8,.35f,dt);
            float fold=Lerp(0,-26,Max(run,.8f*fall.y))-5*a.Rest+3*watch+9*act.Crest;
            for(int i=0;i<sails.Length;i++)
            {
                float back=1-i/(sails.Length-1f), spread=(2*back-1)*-(4*basking+7*act.Crest);
                Set(sails[i],Bank(mast.x*(.8f+.3f*Sin(now*1.1f+i)))*Pitch(fold*(1.15f-.45f*back)+spread));
            }
        }

        // A shake runs from the ears to the tail and dies away.
        void Tremble(out float body,out float skull)
        {
            float t=shake.Age(now);
            float envelope=t<1.7f?Swell(t,.18f,.55f,.9f):0;
            body=3.4f*envelope*Sin(Undulate*Max(0,t-.10f));
            skull=17*(t<1.5f?Swell(t,.12f,.45f,.8f):0)*Sin(Undulate*t);
        }

        float Roller(float u,float duty,float run,out float swing)
        {
            // Flat landing with the toe a little up, heel off late in stance,
            // then the toe trails and the hoof levels for the next step.
            float off=Lerp(34,50,run), trail=Lerp(56,82,run);
            swing=u<duty?0:(u-duty)/(1-duty);
            if(u<duty)
            {
                float s=u/duty;
                return build.Touchdown*(1-Rise(0,.13f,s))+off*Rise(.70f,1,s)*Rise(.62f,1,s);
            }
            return swing<.3f?Lerp(off,trail,Rise(-.12f,.3f,swing)):Lerp(trail,build.Touchdown,Rise(.3f,1,swing));
        }

        static Quaternion Arc(Vector3 from,Vector3 to) => Quaternion.FromToRotation(from,to);
        static float Slant(Vector3 v) => Atan2(-v.z,-v.y)*Rad2Deg; // Positive when the far end trails

        void Limb(ref Leg leg,int i,in FaunaContact a,Vector4 fall)
        {
            float u=FaunaModels.Cycle(in a,i,out float duty);
            float roll=Roller(u,duty,run,out float swing)*walk;
            float load=swing>0?0:Sin(PI*u/duty);
            load=Lerp(1,load,walk);
            Vector4 goal=FaunaModels.Aim(in a,i);
            goal.y+=(i<4?a.Soles[i]:a.RearSoles[i-4])*(1-(climber?leap:0));
            // Reared, the fore feet leave the ground with the chest.
            if(leg.row==0 && act.Rear>.01f && !climber) goal=new Vector4(goal.x,goal.y+.34f*act.Rear,goal.z+.10f*act.Rear,goal.w);
            // The unweighted hind foot rests on its toe.
            if(leg.hind) roll+=38*Max(0,upright*leg.side);
            float tuck=build.Sprawls?0:leg.hind?Rise(build.Sit.x+.02f,build.Sit.y,a.Rest):
                leg.row==0?Rise(build.Kneel.x+.02f,build.Kneel.y-.02f,a.Rest):Rise(.14f,.78f,a.Rest);
            // In the air the fore paws open ahead and the hind trail.
            roll=Lerp(roll,leg.hind?84:-46,!climber?leap:leap*Rise(leg.hind?-14:14,leg.hind?14:-14,soar));
            float slack=Rise(0,.9f,fall.y);

            var aim=Yaw(goal.w*Rad2Deg);
            // A loaded sole lies flat on the rock.
            var lie=Bank(groundBank)*Pitch(groundPitch);
            var hoof=aim*lie*Pitch(roll*build.Toe);
            Vector3 toe=(Vector3)goal+aim*new Vector3(0,0,HoofTip);
            Vector3 coronet=toe+hoof*(P(leg.hoof)-leg.toe-new Vector3(0,0,HoofTip));
            // The fetlock sinks as it takes weight and springs back at push-off.
            float sink=(9+7*run)*(load-.35f)*walk;
            var pastern=aim*Quaternion.Slerp(Quaternion.identity,lie,.6f)*Pitch(roll*build.Ankle-sink);
            Vector3 fetlock=coronet-pastern*(P(leg.hoof)-P(leg.pastern));
            if(climber && !leg.hind && act.Rear>.01f)
            {
                // The fore feet leave the ground and fold against the chest.
                var held=turn[leg.girdle];
                pastern=Quaternion.Slerp(pastern,held*Pitch(74),act.Rear);
                hoof=Quaternion.Slerp(hoof,held*Pitch(88),act.Rear);
                fetlock=Vector3.Lerp(fetlock,place[leg.girdle]+held*(P(leg.pastern)-P(leg.girdle)+new Vector3(0,.42f*leg.chord,.18f*leg.chord)),act.Rear);
            }

            var frame=turn[leg.girdle];
            if(leg.blade>=0)
            {
                // The blade is slung in muscle. It swings and slides on the ribs.
                Vector3 joint=place[leg.girdle]+frame*(P(leg.upper)-P(leg.girdle));
                float trail=Slant(Quaternion.Inverse(frame)*(fetlock-joint))-Slant(P(leg.pastern)-P(leg.upper));
                trail=Clamp(trail,-34,34)*(1-tuck)*(1-slack);
                Set(leg.blade,Pitch(.40f*trail+9*tuck+13*feed*(1-upraised)*(leg.row==0?1:0)),
                    new Vector3(0,.013f*build.Sling*(load-.5f)*walk-.0002f*Abs(trail)+.052f*stalk*(1-leap),-.00055f*trail+.05f*leap));
            }
            else Set(leg.upper,Quaternion.identity);
            int holder=leg.blade>=0?leg.blade:leg.girdle;
            Vector3 hip=place[holder]+turn[holder]*(P(leg.upper)-P(holder));

            // Fold the lower limb first, then close the triangle with the thigh.
            bool hind=leg.hind;
            Vector3 shin=P(leg.cannon)-P(leg.fore),shank=P(leg.pastern)-P(leg.cannon);
            Vector3 to=fetlock-hip;
            float distance=to.magnitude, flex=swing>0?Sin(PI*Pow(swing,.82f)):0;
            flex*=flex*walk;
            // Tendons tie the hock to the stifle, so both open and close together.
            float fold=hind
                ? Clamp(-build.Hock*(1-distance/leg.chord)-flex*Lerp(build.Shank.x,build.Shank.y,run),-100,14)
                : flex*Lerp(build.Wrist.x,build.Wrist.y,run)+Clamp(build.Buckle*(.907f-distance/leg.chord),0,120);
            Vector3 lower=shin+Pitch(fold)*shank;
            float near=leg.thigh,far=lower.magnitude;
            float most=(near+far)*.9985f;
            if((walk==0 || swing<=0) && tuck<=0 && slack<=0 && leap<.01f && a.Rest<.05f)
            {
                // At rest every leg bears weight, regardless of the last stride phase.
                // Measure from the uncrouched hip or we give back the reach we
                // gained last frame and leave the downhill hoof hanging.
                float required=walk==0?(to-Vector3.up*crouch).magnitude:distance;
                excess=Max(excess,required-most);
            }
            distance=Clamp(distance,Abs(near-far)*1.02f,most);
            Vector3 direction=to.normalized;
            var pole=Vector3.ProjectOnPlane(frame*leg.pole,direction).normalized;
            float along=(near*near+distance*distance-far*far)/(2*distance);
            Vector3 thigh=direction*along+pole*Sqrt(Max(0,near*near-along*along));
            var twist=Quaternion.Slerp(frame,aim,.6f);
            var upper=Arc(frame*(P(leg.fore)-P(leg.upper)),thigh)*frame;
            var fore=Arc(twist*lower,direction*distance-thigh)*twist;
            var cannon=fore*Pitch(fold);

            if(tuck>0 || slack>0)
            {
                // Resting joints are given outright. Blend turns, not positions,
                // so no bone changes length on the way down.
                var rest=slack>0?build.Slack[leg.row]:build.Tucked[leg.row];
                float t=Max(tuck,slack);
                // The upper limbs of a fallen body hang down across the lower. A
                // sprawling limb on the ground side is pushed in against the belly.
                var body=frame*Bank(slack>0?fall.x*(leg.side*fall.x<0?21:build.Sprawls?-38:3):leg.side*(hind?build.TuckOut:leg.row==1?5:-2)*tuck);
                upper=Quaternion.Slerp(upper,body*Pitch(rest.upper),t);
                fore=Quaternion.Slerp(fore,body*Pitch(rest.fore),t);
                cannon=Quaternion.Slerp(cannon,body*Pitch(rest.cannon),t);
                pastern=Quaternion.Slerp(pastern,body*Pitch(rest.pastern),t);
                hoof=Quaternion.Slerp(hoof,body*Pitch(rest.hoof),t);
            }
            Put(leg.upper,hip,upper);
            Put(leg.fore,place[leg.upper]+upper*(P(leg.fore)-P(leg.upper)),fore);
            Put(leg.cannon,place[leg.fore]+fore*shin,cannon);
            Put(leg.pastern,place[leg.cannon]+cannon*shank,pastern);
            Put(leg.hoof,place[leg.pastern]+pastern*(P(leg.hoof)-P(leg.pastern)),hoof);
        }

        void Put(int bone,Vector3 at,Quaternion facing) => (place[bone],turn[bone],size[bone])=(at,facing,1);

        float Share(int joint,float graze) => Lerp(NeckPitch[joint],NeckReach[joint],graze);

        // Where the lips would be with the neck bowed by so many degrees.
        Vector3 Bow(float degrees,float yaw,float skull)
        {
            int withers=bones[neck[0]].Parent;
            var q=turn[withers];
            var p=place[withers]+q*(P(neck[0])-P(withers));
            for(int i=0;i<neck.Length;i++)
            {
                q*=Yaw(yaw*NeckYaw[i])*Pitch(degrees*NeckReach[i]);
                p+=q*(P(i+1<neck.Length?neck[i+1]:head)-P(neck[i]));
            }
            var facing=Yaw(yaw)*Pitch(skull);
            return p+facing*(P(muzzle)+build.Lip-P(head));
        }

        void Neck(in FaunaContact a,Vector4 fall,float dt)
        {
            float alive=1-fall.y, calm=(1-walk)*(1-watch)*(1-stalk)*alive;
            float f=Beat(in a,0);
            // Look up from the grass now and then, chewing.
            Ease(ref upraised,feed>.5f?a.Gaze.Raise:0,14,dt);
            float graze=feed*(1-upraised);
            float bite=now*1.35f+(a.Id&63);
            float pluck=Repeat(bite,1), row=Repeat(bite/9,1);
            float cropping=graze*Rise(.85f,1,graze)*(1-Rise(.72f,.76f,row)*(1-Rise(.96f,1,row)));

            Ease(ref look,FaunaSight.Look(build,in a,walk,watch,stalk,feed,run,steer,alive),4.5f,dt);
            float gnaw=Abs(a.Gaze.Nibble)*calm*(1-a.Rest),flank=Sign(a.Gaze.Nibble);

            // Carry of the neck, in degrees below the sculpted pose.
            float carry=Lerp(build.Carry.x,build.Carry.y,walk)+4*Old-3*Young+a.Rest*2;
            carry=Lerp(carry,build.Carry.z,run);
            carry=Lerp(carry,build.Carry.w,watch*(1-.6f*run));
            // The head hangs below the shoulders and slides forward, fixed on its prey.
            carry=Lerp(carry,19,stalk*(1-run));
            carry=Lerp(carry,-6,leap);
            carry+=calm*(1-feed)*3*Sin(now*.23f+(a.Id&127));
            // At a walk the head dips as each fore foot takes the weight. In a
            // bound the neck drives down to pull the hindquarters through.
            float nodding=build.Nod*(1-.75f*stalk)*(walk*(1-trot)*2.6f*Cos(2*f-.5f)+bound*walk*7.5f*Cos(f-.35f)+trot*(1-bound)*walk*1.2f*Cos(2*f));
            float face=Lerp(Lerp(build.Face.x,build.Face.y,walk),build.Face.z,run);
            face=Lerp(face,build.Face.w,watch*(1-.5f*run));
            face=Lerp(face,-1,stalk);
            face=Lerp(face,-15,leap);
            float hush=Rise(.75f,1,a.Rest)*(1-watch);
            face+=6*hush;
            carry+=8*hush;

            carry+=act.Neck*(1-lips);
            face+=act.Face*(1-graze);
            Follow(ref neckYaw,FaunaSight.Yaw(build,in a,look,calm,graze,lips,act.NeckYaw),11,.75f,dt);
            if(graze>.001f || feed>.001f || lips>.001f)
            {
                // Search for the bow of the neck that brings the lips to the roots.
                float skull=build.Skull+4*Sin(now*.9f)+7*cropping*Rise(.35f,.62f,pluck)*(1-Rise(.7f,1,pluck));
                float height=build.Crop+(hunter?.12f:.045f)*cropping*Rise(.42f,.66f,pluck)*(1-Rise(.72f,1,pluck));
                // A drinker or a calf reaches for a height of its own.
                height=Lerp(height,act.LipHeight,lips);
                skull=Lerp(skull,build.Skull*.55f+act.Face,lips);
                float low=lips>0?-45:0,high=Lerp(130,96,lips);
                for(int i=0;i<12;i++)
                {
                    float mid=.5f*(low+high);
                    if(Bow(mid,neckYaw.x,skull).y>height) low=mid; else high=mid;
                }
                float bow=Max(graze,lips);
                carry=Lerp(carry,low,bow);
                face=Lerp(face,skull,bow);
            }
            carry=Lerp(carry,34,gnaw); face=Lerp(face,24,gnaw);
            carry=Lerp(carry,15,fall.w); face=Lerp(face,14,fall.w);

            // Weight on a long lever: it lags every start, stop and landing.
            float stiff=Max(graze,lips)>.5f?13:10;
            Follow(ref neckPitch,carry+nodding-.55f*surge-.16f*heave*(1-.6f*graze),stiff,.72f,dt);
            Follow(ref headPitch,face+.25f*surge,15,.8f,dt);
            Tremble(out _,out float skullShake);
            // Meat does not come away like grass. It is worked loose.
            if(hunter) skullShake+=cropping*11*Swell(pluck,.30f,.22f,.2f)*Sin(now*24);
            float yaw=neckYaw.x*alive+fall.x*31*fall.w;
            for(int i=0;i<neck.Length;i++)
            {
                float share=Share(i,Max(graze,lips));
                Set(neck[i],Yaw(yaw*NeckYaw[i])*Bank(skullShake*(.10f+.14f*i)-gnaw*flank*6)*Pitch(neckPitch.x*share));
                // Deep in the neck for a rival to see. A swallow runs up it.
                float bolus=gulp<0?0:Swell(gulp*5-i,.5f,.1f,.6f);
                size[neck[i]]=(1-.06f*Young)*(1+.10f*act.Swell+.075f*bolus);
            }
            // Hold the face steady in space whatever the body does beneath it.
            var over=turn[neck[3]];
            var steady=Quaternion.Slerp(Quaternion.identity,turn[root],.25f*(1-gnaw))*
                Yaw(yaw+gnaw*flank*22)*Pitch(headPitch.x)*Bank(-yaw*.06f);
            var held=Quaternion.Inverse(over)*steady;
            // The skull can only turn so far on the last vertebra.
            held=Quaternion.RotateTowards(Quaternion.identity,held,86);
            Set(head,held*Bank(skullShake*.55f));
            size[head]=1+.17f*Young;
            Face(in a,fall,cropping,pluck,calm,gnaw,skullShake,hush,dt);
        }

        void Face(in FaunaContact a,Vector4 fall,float cropping,float pluck,float calm,float gnaw,float quiver,float hush,float dt)
        {
            float alive=1-fall.y;
            // Bite, tear and swallow at the roots. Grind sideways with the head up.
            float cud=Max(upraised*feed,.8f*Rise(.6f,1,a.Rest)*(1-watch)*Rise(-.1f,.2f,Sin(now*.21f+(a.Id&63))));
            float grind=now*2*PI*1.25f;
            float open=act.Jaw+cropping*Swell(pluck,.16f,.06f,.14f)*13+cud*(3.2f-3.2f*Cos(grind))+gnaw*(3-3*Cos(now*41))
                +a.Breath.y*(2.6f+1.2f*Lungs)+10*fall.w+(hunter?25*leap+5*run*(1-leap):0);
            Ease(ref jawOpen,open*build.Gape,34,dt);
            float sideways=cud*Sin(grind-.6f);
            Set(jaw,Yaw(2.6f*sideways)*Pitch(jawOpen+bones[jaw].Neutral),new Vector3(.0035f*sideways,0,0));
            Ease(ref reach,cropping*Swell(pluck,.12f,.05f,.16f)+.35f*cud*Max(0,Sin(grind*.5f)),24,dt);
            Set(tongue,Pitch(-14*reach),new Vector3(.006f*sideways,-.004f*reach,.046f*reach));
            // Nostrils flare with effort and with scent. The lip feels for stems.
            float sniff=calm*Rise(.55f,.9f,Sin(now*.27f+(a.Id&127)*.1f))*Sin(now*2*PI*3.1f);
            float flare=.0022f*Max(0,Lungs)*(.5f+a.Breath.y)+.0016f*sniff+.0012f*watch;
            Set(muzzle,Pitch(-5*reach*cropping+2.2f*sniff+1.5f*cud*Sin(grind)),new Vector3(.0015f*sideways,-.004f*reach,.003f*reach));
            size[muzzle]=1+flare*22-.13f*Young;

            float t=blink.Age(now);
            float shut=t<.34f?Swell(t,.07f,.03f,.15f):0;
            Ease(ref drowse,Lerp(a.Gaze.Shut,.5f,fall.w),3,dt);
            Ease(ref squint,-.10f*watch*alive+.22f*Abs(quiver)/17,20,dt);
            float lid=Clamp(Max(shut*alive,drowse)+squint,-.12f,1);
            // Lids travel with the eyeball as it turns.
            var glide=watch>.4f?new Vector2(.15f*gaze.x,.1f*gaze.y):gaze;
            for(int i=0;i<2;i++)
            {
                float side=i==0?-1:1;
                Set(eyes[i],Yaw(11*glide.x*alive+9*watch*Clamp(a.Attention,-1,1))*Bank(side*5*glide.y*alive));
                Hinge(uppers[i],50*lid-3*glide.y*alive);
                Hinge(lowers[i],15*Max(0,lid)+2*glide.y*alive);

                // Each ear aims on its own. Both lock forward on a sound, and
                // lie back in flight.
                float twitch=flick.side==i && flick.Age(now)<.55f?Sin(flick.Age(now)*2*PI*4.2f)*(1-flick.Age(now)/.55f):0;
                float roam=Sin(now*(.43f+.13f*i)+i*2.1f+(a.Id&63))*(1-watch);
                float aim=-34*Max(watch,stalk)*(1-run)+20*roam*alive+38*run+24*twitch-12*feed;
                float back=Lerp(6-16*Max(watch,stalk),38,Max(run,Max(leap,.85f*a.Alarm*run)))+7*roam+9*twitch+20*fall.w+8*a.Rest*hush;
                Follow(ref earTurn[i],aim,17,.42f,dt);
                Follow(ref earLift[i],back-1.1f*heave-1.8f*surge+quiver*side*1.2f,15,.30f,dt);
                float drop=side*(4*hush+3*Old+12*fall.w);
                Set(ears[i],Pitch(-earLift[i].x)*Bank(-drop)*Quaternion.AngleAxis(earTurn[i].x,bones[ears[i]].Axis));
                size[ears[i]]=size[head]*(1+.10f*Young);
                // Thin tips trail the root.
                Set(tips[i],Pitch(-Clamp(earLift[i].v*.045f,-26,26))*Bank(side*Clamp(quiver*.8f,-14,14))*
                    Quaternion.AngleAxis(Clamp(-earTurn[i].v*.03f,-20,20),bones[tips[i]].Axis));
            }
        }

        void Tail(in FaunaContact a,Vector4 fall,float dt)
        {
            float alive=1-fall.y,r=Beat(in a,build.Rows-1);
            float raised=Max(run*.9f,a.Alarm*(1-lips))*alive;
            float swat=Rise(.2f,.95f,Sin(now*.53f+(a.Id&63)))*(1-raised)*(1-stalk)*alive*build.Swish;
            Tremble(out float shiver,out _);
            // Up as a flag in flight, and thrown against the turn as a counterweight.
            var aim=new Vector2(Lerp(build.Flag.x,build.Flag.y,raised)+1.5f*Sin(now*.8f)-3*bound*walk*Cos(r)+7*a.Rest+2*fall.w+act.Tail,
                (9*swat+2)*Sin(now*3.4f+(a.Id&31))-15*steer*(.35f+run)+4*walk*(build.Trails?2.4f:1-trot)*(1-.7f*stalk)*Sin(r)+shiver*5+(build.Trails?-6:9)*fall.x*fall.w);
            for(int i=0;i<tail.Length;i++)
            {
                // Each vertebra chases the one before it, so a swing travels.
                float rate=i==0?16:13;
                if(settle) whip[i]=aim;
                else whip[i]=Vector2.Lerp(i==0?aim:whip[i-1],whip[i],Exp(-rate*dt));
                float taper=i==0?1.2f:1.15f-.13f*i;
                // The tip gives a hunter away.
                float twitch=i>2?13*stalk*Sin(now*7.3f)*Rise(.35f,.8f,Sin(now*1.3f+(a.Id&7))):0;
                Set(tail[i],(build.Trails?Yaw(whip[i].y*taper+twitch):Bank(whip[i].y*taper))*Pitch(whip[i].x*taper*(i==0?1.5f:1)));
                if(i==0) size[tail[0]]=1-.12f*Young;
            }
        }

        // Tip over the lower flank and let the ribs take the ground.
        void Topple(Vector4 fall)
        {
            var over=Quaternion.AngleAxis(-fall.x*fall.z*Rad2Deg,Vector3.forward);
            var shift=Sin(fall.z)*new Vector3(-fall.x*build.Flank.x,build.Flank.y,0);
            for(int i=0;i<bones.Length;i++)
            {
                place[i]=over*place[i]+shift;
                turn[i]=over*turn[i];
            }
        }

        // Three rows for each bone, from the sculpt to the present pose.
        public void Write(Span<Vector4> rows)
        {
            for(int i=0;i<bones.Length;i++)
            {
                var m=Matrix4x4.TRS(place[i],turn[i],Vector3.one*size[i]);
                var t=m.MultiplyPoint3x4(-P(i));
                for(int r=0;r<3;r++) rows[i*3+r]=new Vector4(m[r,0],m[r,1],m[r,2],t[r]);
            }
        }

        // Spread the hair across the rest pose around each joint. Keep the
        // root attached and the centre line and length of the tail unchanged.
        internal void WidenTail(Span<Vector4> rows,float spread)
        {
            for(int i=1;i<tail.Length;i++)
            {
                int bone=tail[i];
                float extra=spread*Min(i,2);
                for(int r=0;r<3;r++)
                {
                    ref var row=ref rows[3*bone+r];
                    float dx=row.x*extra;
                    row.x+=dx;
                    row.w-=dx*P(bone).x;
                }
            }
        }

        internal Vector3 Posed(string bone,Vector3 rest)
        {
            int i=index[bone];
            return place[i]+turn[i]*(size[i]*(rest-P(i)));
        }
    }
}
