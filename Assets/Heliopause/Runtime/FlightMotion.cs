using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The body language of an animal that hangs in the air on two long fingers and
    // walks on its wrists. It reads what KiteField publishes: Air is the spread of
    // the wing, the strength of its beat, bank (right wing down) and pitch (nose
    // up). Leap is 1 in the air and 0 on the ground, and Clearance is the room
    // under the feet. Soles.x is the height of the food. Turns are blended, never positions, so no bone can stretch.
    internal sealed class FlightMotion : IFaunaPose
    {
        struct Wing
        {
            public int arm,fore,wrist;
            public int[] first,second; // Leading finger and batten
            public float side;
            public float trim,twist,want,wantTwist,due; // Small corrections, one wing at a time
        }

        struct Leg { public int thigh,shin,foot; public float side; }

        // A triangle of loose skin and the three points that hold it.
        struct Sail
        {
            public int bone,a,b,c;
            public Vector3 pa,pb,pc;        // The corners in the sculpt
            public Vector3 u,v;             // Rows that read a place in shares of its two edges
            public Vector3 back;            // The way to the free edge, one at a hand's breadth
            public Vector3 x,y,z,origin;    // Columns from the sculpt to the present pose
            public float fill,rate,flutter,share;
        }

        const float Down=.58f; // Share of a beat that presses down
        const float Pad=.021f, Sole=.012f; // From the wrist to the ground, and under the foot

        readonly FaunaRig.Bone[] bones;
        readonly Quaternion[] turn,locals;
        readonly Vector4[] kept; // The rows of the last pose
        readonly Vector3[] place;
        readonly float[] size;
        readonly Dictionary<string,int> index=new();
        readonly Wing[] wings=new Wing[2];
        readonly Leg[] legs=new Leg[2];
        readonly Sail[] sails=new Sail[10];
        readonly int[] sailOf;
        readonly Vector3[] chord; // Across each finger, in the plane of the wing
        readonly float[] gather=new float[2];
        readonly int root,chest,belly,head,jaw,tongue,muzzle;
        readonly int[] neck,tail,uppers,lowers,eyes;
        readonly Vector3 bill; // From the muzzle bone to the hook
        readonly float reachTip,seed;
        uint random;

        float now=float.NegativeInfinity,lastPitch;
        bool settle,stale;
        float aloft,spread,beat,bank,pitch,walk,feed,mantle,perch,gear,watch,sun,sway,look,nod,gape,crest,shade,lift,steer;
        Vector2 gaze,gazing;
        float blinkAt=-9,blinkDue,gazeDue,preenAt=-99,preenDue,shakeAt=-99;

        public float Seconds => now;
        public float Lungs => 0; // The breath of a small body under a coat does not show
        public float Crest => crest;
        public float Young { get; private set; }
        public float Old { get; private set; }
        public float Flush => 0;
        public float Dead => 0;

        internal FlightMotion(FaunaRig.Bone[] bones,FaunaBuild build,uint id)
        {
            this.bones=bones;
            turn=new Quaternion[bones.Length];
            locals=new Quaternion[bones.Length];
            kept=new Vector4[bones.Length*3];
            place=new Vector3[bones.Length];
            size=new float[bones.Length];
            random=id*747796405u|1;
            sailOf=new int[bones.Length];
            chord=new Vector3[bones.Length];
            for(int i=0;i<bones.Length;i++) (index[bones[i].Name],size[i],sailOf[i])=(i,1,-1);
            int At(string name) => index[name];
            int[] Chain(string name,int n,string side="") { var c=new int[n]; for(int i=0;i<n;i++) c[i]=At(name+i+side); return c; }
            int[] Pair(string name) => new[]{At(name+"L"),At(name+"R")};
            root=At("root"); chest=At("chest"); belly=At("belly"); head=At("head"); jaw=At("jaw"); tongue=At("tongue"); muzzle=At("muzzle");
            neck=Chain("neck",4); tail=Chain("tail",3);
            uppers=Pair("upper"); lowers=Pair("lower"); eyes=Pair("eye");
            for(int i=0;i<2;i++)
            {
                string side=i==0?"L":"R";
                float s=i==0?-1:1;
                wings[i]=new Wing{arm=At("arm"+side),fore=At("fore"+side),wrist=At("wrist"+side),side=s,
                    first=Chain("fingerA",3,side),second=Chain("fingerB",3,side)};
                legs[i]=new Leg{thigh=At("thigh"+side),shin=At("shin"+side),foot=At("foot"+side),side=s};
                var w=wings[i];
                // Shoulder, elbow and hip. Elbow, hip and batten. Elbow, knuckle and batten. Knuckle and both fingers. Shoulder, elbow and wrist.
                var corners=new[]{(w.arm,w.fore,belly),(w.fore,belly,w.second[2]),(w.fore,w.first[0],w.second[2]),(w.first[0],w.first[2],w.second[2]),(w.arm,w.fore,w.wrist)};
                var edge=new[]{new Vector2(0,-1),new Vector2(0,-1),new Vector2(0,-.5f),new Vector2(.5f,-1),new Vector2(0,1)};
                foreach(var line in new[]{w.first,w.second})
                for(int k=0;k<3;k++)
                {
                    var along=k<2?P(line[k+1])-P(line[k]):Mirror(Tip(line==w.first),s);
                    chord[line[k]]=new Vector3(-along.z,0,along.x).normalized;
                }
                for(int k=0;k<5;k++)
                {
                    var (a,b,c)=corners[k];
                    ref var q=ref sails[5*i+k];
                    q=new Sail{bone=At("membrane"+k+side),a=a,b=b,c=c,pa=Corner(a,s),pb=Corner(b,s),pc=Corner(c,s),
                        back=new Vector3(edge[k].x*s,0,edge[k].y).normalized/.3f,flutter=k==4?.25f:k==2?.6f:1,share=k==2?1.2f:k==4?.35f:1};
                    Vector3 one=q.pb-q.pa,two=q.pc-q.pa,n=Vector3.Cross(one,two);
                    // Rows of the inverse of (one, two, n).
                    q.u=Vector3.Cross(two,n)/n.sqrMagnitude;
                    q.v=Vector3.Cross(n,one)/n.sqrMagnitude;
                }
            }
            bill=build.Lip;
            reachTip=(P(wings[1].first[2])-P(wings[1].arm)).magnitude+Tip(true).magnitude;
            for(int i=0;i<sails.Length;i++) sailOf[sails[i].bone]=i;
            seed=(id*2654435761u>>16)/65535f*50;
            blinkDue=2*Roll(); gazeDue=Roll(); preenDue=6+20*Roll();
            wings[0].due=3*Roll(); wings[1].due=3*Roll();
        }

        Vector3 Corner(int bone,float side) => bone==belly?new Vector3(.026f*side,.305f,-.215f):P(bone);

        // From the last joint of a finger to its end, on the right.
        internal static Vector3 Tip(bool first) => first?new Vector3(.350f,0,-.185f):new Vector3(.150f,0,-.220f);

        Vector3 P(int bone) => bones[bone].Pivot;

        float Roll()
        {
            random^=random<<13; random^=random>>17; random^=random<<5;
            return (random>>8)*(1f/16777216);
        }

        static float Rise(float a,float b,float x) => SmoothStep(0,1,(x-a)/(b-a));
        static float Swell(float t,float attack,float hold,float release) => Rise(0,attack,t)*(1-Rise(attack+hold,attack+hold+release,t));
        static Quaternion Pitch(float degrees) => Quaternion.AngleAxis(degrees,Vector3.right);
        static Quaternion Yaw(float degrees) => Quaternion.AngleAxis(degrees,Vector3.up);
        static Quaternion Bank(float degrees) => Quaternion.AngleAxis(degrees,Vector3.forward);
        void Ease(ref float x,float target,float rate,float dt) => x=settle?target:Lerp(target,x,Exp(-rate*dt));

        void Set(int bone,Quaternion local,Vector3 offset=default)
        {
            int parent=bones[bone].Parent;
            locals[bone]=local;
            turn[bone]=(turn[parent]*local).normalized;
            place[bone]=place[parent]+turn[parent]*(size[parent]*(P(bone)-P(parent)+offset));
            size[bone]=size[parent];
        }

        // The turn that lays a bone along a direction with the back of the wing facing out.
        static Quaternion Lay(Vector3 rest,Vector3 way,Vector3 back) =>
            Quaternion.LookRotation(way,back)*Quaternion.Inverse(Quaternion.LookRotation(rest,Vector3.up));

        public void Advance(in FaunaContact a,float seconds)
        {
            // A bird far off is shown again in the pose it has.
            if(seconds==now) return;
            stale=true;
            float dt=seconds-now;
            settle=!(dt>=0 && dt<.3f);
            if(settle)
            {
                dt=1f/60;
                float skip=float.IsInfinity(now)?seconds:seconds-now;
                blinkDue+=skip; gazeDue+=skip; preenDue+=skip;
                wings[0].due+=skip; wings[1].due+=skip;
                blinkAt=preenAt=shakeAt=seconds-99;
            }
            now=seconds;
            Feel(in a,dt);
            Trunk(in a);
            for(int i=0;i<2;i++) Fly(ref wings[i],i,in a,dt);
            for(int i=0;i<2;i++) Stand(in legs[i],i,in a);
            Neck(in a,dt);
            Tail(in a,dt);
        }

        void Feel(in FaunaContact a,float dt)
        {
            Young=a.LifespanYears>0?1-Clamp01(a.Maturity):0;
            Old=a.LifespanYears>0?SmoothStep(0,1,InverseLerp(.65f,.88f,a.AgeYears/a.LifespanYears)):0;
            Ease(ref aloft,a.Leap,9,dt);
            // Opening is quick. Folding away three metres of finger takes care.
            Ease(ref spread,a.Air.x,a.Air.x>spread?7:4.2f,dt);
            Ease(ref beat,a.Air.y,7,dt);
            Ease(ref bank,a.Air.z,5,dt);
            Ease(ref pitch,a.Air.w,6,dt);
            Ease(ref walk,Rise(.04f,.35f,a.Speed)*(1-a.Leap),8,dt);
            Ease(ref feed,a.Graze*(1-a.Leap),5,dt);
            Ease(ref mantle,a.Act==FaunaAct.Guard && a.Leap<.5f?1:0,4,dt);
            Ease(ref perch,a.Act==FaunaAct.Perch?1:0,2.5f,dt);
            Ease(ref sun,a.Act==FaunaAct.Bask?1:0,2,dt);
            Ease(ref gear,Rise(.22f,.62f,a.Air.w)*a.Leap,5,dt);
            Ease(ref watch,Max(a.Vigilance,a.Alarm),7,dt);
            Ease(ref steer,Clamp(a.TurnRate*1.2f,-1,1),4,dt);
            Ease(ref crest,Max(.8f*mantle,Max(watch,.15f)),6,dt);
            float still=(1-walk)*(1-aloft)*(1-watch)*(1-feed);
            if(now>=blinkDue) (blinkAt,blinkDue)=(now,now+2.2f+4*Roll());
            if(now>=gazeDue) (gazing,gazeDue)=(new Vector2(2*Roll()-1,2*Roll()-1),now+.7f+2.4f*Roll());
            gaze=settle?gazing:Vector2.Lerp(gazing,gaze,Exp(-(aloft>.5f?3:11)*dt));
            if(still>.9f && mantle<.1f && now>=preenDue) (preenAt,preenDue,shakeAt)=(now,now+24+40*Roll(),now+4.6f);
            if(still<.4f) preenDue=Max(preenDue,now+4);
        }

        // Where the wing is in its beat: 1 raised, -1 pressed down, and how hard it presses.
        static float Stroke(float phase,out float press)
        {
            float u=Repeat(phase,1);
            if(u<Down) { press=Sin(PI*u/Down); return Cos(PI*u/Down); }
            u=(u-Down)/(1-Down);
            press=-.55f*Sin(PI*u);
            return -Cos(PI*u);
        }

        void Trunk(in FaunaContact a)
        {
            float phase=a.Phase/(2*PI);
            Stroke(phase+.03f,out float press);
            // On the ground the hips stay low and the chest is propped up by the arms.
            float bow=feed*(1-perch), tall=Lerp(33,57,perch)*(1-.88f*bow)-6*mantle*(1-bow)+7*sun+5*watch*(1-bow);
            float hips=Lerp(.232f,.205f,perch)+.016f*watch-.018f*Young;
            float step=Sin(2*a.Phase)*walk;
            var stand=Bank(3.2f*Sin(a.Phase)*walk)*Yaw(3*Cos(a.Phase)*walk)*Pitch(-tall+1.5f*step);
            var hip=.5f*(P(legs[0].thigh)+P(legs[1].thigh));
            var ground=new Vector3(0,hips+.006f*step,-.100f+.07f*bow)-stand*(hip-P(root));
            var fly=Bank(-Rad2Deg*bank)*Pitch(-Rad2Deg*pitch-2.2f*beat*press);
            // The body rises as the wing presses down and sinks as it is lifted.
            var air=P(root)+new Vector3(.006f*Sin(now*.9f+seed),beat*(.030f*Cos(2*PI*(phase-.80f)))+.012f*Sin(now*1.3f+seed)*(1-beat),0);
            float up=Rise(0,1,aloft);
            turn[root]=Quaternion.Slerp(stand,fly,up);
            place[root]=Vector3.Lerp(ground,air,up);
            size[root]=1;
            Set(chest,Pitch(-4*up+3*bow)*Yaw(3*steer*walk));
            Set(belly,Pitch(4*beat*Max(0,press)-3*gear));
        }

        void Fly(ref Wing w,int i,in FaunaContact a,float dt)
        {
            float k=w.side, phase=a.Phase/(2*PI), up=Rise(0,1,aloft);
            if(now>=w.due)
            {
                // Rough air reaches one wing before the other.
                w.want=Roll()<.55f?0:4.6f*(2*Roll()-1);
                w.wantTwist=Roll()<.4f?0:5.5f*(2*Roll()-1);
                w.due=now+.35f+1.9f*Roll();
            }
            Ease(ref w.trim,w.want,3.2f,dt);
            Ease(ref w.twist,w.wantTwist+k*18*Clamp(steer*.5f,-.4f,.4f),4,dt);
            float glide=1-beat, tuck=Min(1,1.7f*(1-spread));
            float brake=gear*spread;

            // Each joint follows the one before it, so a beat runs out to the tip.
            float s0=Stroke(phase,out float p0),s1=Stroke(phase-.045f,out float p1);
            Stroke(phase-.10f,out float p2); Stroke(phase-.15f,out float p3);
            float raise=(5+w.trim)*glide+beat*(11+35*s0)+9*brake+3*Sin(now*.7f+seed+k)*glide+4*tuck;
            float close=beat*(1-p1)*.5f*(1-Down)*(1-s1*s1)*.9f;
            float back=34*tuck*up+16*close-9*brake, elbow=-76*tuck*up-38*close, hand=66*tuck*up+30*close+6*brake;

            for(int pass=0;pass<5;pass++)
            {
                var arm=Bank(k*raise)*Yaw(k*back)*Pitch(-3+5*beat*p0-13*brake+.4f*w.twist);
                var fore=Bank(k*(-3*glide+beat*(-7*s1+5*p1)))*Yaw(k*elbow)*Pitch(3*beat*p1);
                var wrist=Bank(k*(1.5f*glide+4*beat*p1))*Yaw(k*hand*.42f)*Pitch(.6f*w.twist+7*beat*p2);
                Set(w.arm,arm); Set(w.fore,fore); Set(w.wrist,wrist);
                // The tips bend with the load that they carry, and stand up in a glide.
                for(int j=0;j<3;j++)
                {
                    float load=j==0?p1:j==1?p2:p3, flex=(3+1.4f*j)*glide+beat*load*(6+3.5f*j)+.35f*w.trim*j*glide;
                    float curl=hand*(j==0?.58f:0)+(j==0?0:9*tuck*up);
                    Set(w.first[j],Bank(k*flex)*Yaw(k*curl)*Pitch(beat*3*load));
                    Set(w.second[j],Bank(k*(.8f*flex-1))*Yaw(k*(curl*.80f-3*tuck*up*j))*Pitch(beat*4*load+2*brake));
                }
                if(aloft<.001f || a.Clearance>2.2f) break;
                // Near the ground a wing cannot press all the way down.
                float low=-a.Clearance*up+.04f;
                float gap=Min((place[w.first[2]]+turn[w.first[2]]*Mirror(Tip(true),k)).y,(place[w.second[2]]+turn[w.second[2]]*Mirror(Tip(false),k)).y)-low;
                if(gap>=0) break;
                raise+=Min(30,Rad2Deg*(.01f-gap)/reachTip*1.3f);
            }
            // A hop opens the wing by a hand. Only a real spread takes it off the ground.
            float folded=Lerp(1-spread*(1-mantle),1-Rise(0,.55f,spread),up);
            gather[i]=folded*(1-.8f*mantle);
            if(folded>.001f) Fold(in w,i,in a,Rise(0,1,folded));
            Sails(ref w,i,in a,p2,dt);
        }

        static Vector3 Mirror(Vector3 v,float side) => new(v.x*side,v.y,v.z);

        // On the ground the arm folds at the elbow and again at the wrist. The hand
        // stands on its pad and the fingers lie back along the flank.
        void Fold(in Wing w,int i,in FaunaContact a,float t)
        {
            float k=w.side;
            float u=Repeat(a.Phase/(2*PI)+(i==0?.25f:.75f),1);
            Step(u,out float along,out float raised);
            float open=mantle*(1-walk);
            var step=new Vector3(.165f+.05f*sun,Pad+raised*.055f*walk,.205f-.05f*perch+.06f*feed*(1-perch)+along*Stride*walk);
            // Mantling, the hands leave the ground and the wings make a tent over the food.
            var tent=new Vector3(.47f,.31f+.02f*Sin(now*2.1f+seed),.20f);
            var goal=Vector3.Lerp(step,tent,Rise(0,1,open));
            goal.x*=k;
            // Hands wait for the fingers to come in before they reach for the ground.
            float reach=Rise(.25f,1,t);
            var shoulder=place[w.arm];
            Vector3 upper=P(w.fore)-P(w.arm),lower=P(w.wrist)-P(w.fore);
            var to=goal-shoulder;
            float near=upper.magnitude,far=lower.magnitude,d=Clamp(to.magnitude,Abs(near-far)*1.05f,(near+far)*.995f);
            var line=to.normalized;
            var pole=Vector3.ProjectOnPlane(new Vector3(k*.75f,.42f+.3f*open,-1+.6f*open),line).normalized;
            float s=(near*near+d*d-far*far)/(2*d);
            var bend=line*s+pole*Sqrt(Max(0,near*near-s*s));
            var arm=Lay(upper,bend,new Vector3(k*.25f,1,.15f));
            var fore=Lay(lower,line*d-bend,new Vector3(k*.8f,.5f,.4f));
            Blend(w.arm,arm,reach);
            Blend(w.fore,fore,reach);
            // Flat on the ground, or carried in line with the arm.
            var flat=Yaw(-k*12)*Pitch(raised*26*walk);
            Blend(w.wrist,Quaternion.Slerp(flat,fore*Pitch(8),open),reach);
            float early=Rise(0,.75f,t), breathe=1.4f*Sin(now*.8f+seed)+2.5f*Sin(a.Phase*2+k)*walk;
            for(int j=0;j<3;j++)
            {
                // Steep behind the elbow, then arching over the rump.
                float slope=Deg2Rad*((j==0?57:j==1?27:2)-18*perch*(j==0?-.6f:.4f)+breathe);
                float inward=-(j==0?-.02f:j==1?.20f:.26f);
                var laid=new Vector3(k*inward,Sin(slope),-Cos(slope));
                float droop=Deg2Rad*(j==0?14:j==1?-12:-34);
                var held=new Vector3(k*(j==0?.92f:j==1?.86f:.62f),Sin(droop),j==0?-.12f:-.34f-.12f*j);
                Blend(w.first[j],Lay(j<2?P(w.first[j+1])-P(w.first[j]):Mirror(Tip(true),k),
                    Vector3.Slerp(laid,held.normalized,open),Vector3.Slerp(new Vector3(k,.25f,.1f),new Vector3(k*.2f,1,.25f),open)),early);
                slope+=Deg2Rad*(j==0?9:j==1?12:18);
                laid=new Vector3(k*(inward-.05f),Sin(slope),-Cos(slope));
                held=new Vector3(k*(j==0?.55f:.40f),Sin(droop-.10f),j==0?-.62f:-.75f);
                Blend(w.second[j],Lay(j<2?P(w.second[j+1])-P(w.second[j]):Mirror(Tip(false),k),
                    Vector3.Slerp(laid,held.normalized,open),Vector3.Slerp(new Vector3(k,.25f,.1f),new Vector3(k*.2f,1,.25f),open)),early);
            }
        }

        // Ease a bone from the turn it has towards one given in the space of the body.
        void Blend(int bone,Quaternion facing,float t) =>
            Set(bone,Quaternion.Slerp(locals[bone],Quaternion.Inverse(turn[bones[bone].Parent])*facing,t));

        // Loose skin is stretched between the points that hold it. It fills as the wing
        // presses down, hangs slack as it is raised, and gathers when the wing closes.
        void Sails(ref Wing w,int i,in FaunaContact a,float press,float dt)
        {
            float air=Rise(1,7,a.Speed)*spread*Rise(0,1,aloft);
            for(int m=0;m<5;m++)
            {
                ref var q=ref sails[5*i+m];
                Vector3 pa=Held(q.a,q.pa),pb=Held(q.b,q.pb),pc=Held(q.c,q.pc),one=pb-pa,two=pc-pa;
                // The back of the skin. In a closed fold it has no plane, so lean on the bone beside it.
                var n=Vector3.Cross(one,two);
                var rest=Vector3.Cross(q.pb-q.pa,q.pc-q.pa);
                n*=Sign(rest.y)/rest.magnitude;
                n=(n+turn[m<3?w.second[0]:m==3?w.first[1]:w.arm]*Vector3.up*.12f).normalized;
                float target=q.share*(spread*(.034f*air*(1+.4f*gear)+.052f*beat*press)-.012f*(1-spread)*(1-aloft));
                // A spring, so that the skin snaps over at the ends of a beat.
                if(settle) (q.fill,q.rate)=(target,0);
                else for(int k=Max(1,CeilToInt(dt*90)),j=0;j<k;j++)
                {
                    float h=dt/k;
                    q.rate+=h*(17*17*(target-q.fill)-2*.42f*17*q.rate);
                    q.fill+=h*q.rate;
                }
                // The free edge shivers all the time in moving air, most when it is unloaded.
                float shiver=q.flutter*air*(.0045f+.016f*Max(0,-press)*beat+.0016f*Abs(w.trim))*Sin(now*(41+7*m)+seed+3*m+i*1.7f)*(.55f+.45f*Sin(now*(3.1f+m)+seed*2+i));
                float sag=q.fill*-.75f+shiver;
                // Columns of one*u + two*v + n*up + n*sag*back.
                Vector3 up=Vector3.Cross(q.u,q.v).normalized;
                if(up.y<0) up=-up;
                q.x=one*q.u.x+two*q.v.x+n*(up.x+sag*q.back.x);
                q.y=one*q.u.y+two*q.v.y+n*up.y;
                q.z=one*q.u.z+two*q.v.z+n*(up.z+sag*q.back.z);
                // The fill is measured at the middle of the triangle, the shiver from there back.
                var middle=(q.pa+q.pb+q.pc)/3;
                var plain=pa+one*Vector3.Dot(q.u,middle-q.pa)+two*Vector3.Dot(q.v,middle-q.pa)+n*q.fill;
                q.origin=plain-(q.x*middle.x+q.y*middle.y+q.z*middle.z);
                turn[q.bone]=turn[chest]; place[q.bone]=plain;
            }
        }

        Vector3 Held(int bone,Vector3 rest) => place[bone]+turn[bone]*(rest-P(bone));

        // Walking, each limb is down for two thirds of a stride. Along runs from
        // half a stance ahead to half a stance behind.
        const float Duty=.64f;
        static void Step(float u,out float along,out float raised)
        {
            if(u<Duty) { along=.5f*Duty-u; raised=0; return; }
            float s=(u-Duty)/(1-Duty);
            along=Lerp(-.5f*Duty,.5f*Duty,SmoothStep(0,1,s));
            raised=Sin(PI*s);
        }
        internal const float Stride=.46f;

        void Stand(in Leg leg,int i,in FaunaContact a)
        {
            float k=leg.side, up=Rise(0,1,aloft);
            Step(Repeat(a.Phase/(2*PI)+(i==0?0:.5f),1),out float along,out float raised);
            var frame=turn[belly];
            var hip=place[belly]+frame*(P(leg.thigh)-P(belly));
            Vector3 thigh=P(leg.shin)-P(leg.thigh),shin=P(leg.foot)-P(leg.shin),foot=new Vector3(k*.076f,.018f,-.082f)-P(leg.foot);
            // The heel lifts late in the step and the toes trail.
            float roll=(along<-.12f && raised==0?Rise(.12f,.32f,-along)*30:30*raised)*walk;
            var sole=Yaw(k*7)*Pitch(roll);
            var goal=new Vector3(k*(.078f+.03f*mantle),Sole+.006f+raised*.050f*walk,-.055f+.03f*feed+along*Stride*walk);
            var ankle=goal-sole*foot;
            var to=ankle-hip;
            float near=thigh.magnitude,far=shin.magnitude,d=Clamp(to.magnitude,Abs(near-far)*1.05f+.01f,(near+far)*.997f);
            var line=to.normalized;
            var pole=Vector3.ProjectOnPlane(new Vector3(k*.22f,.25f,1),line).normalized;
            float s=(near*near+d*d-far*far)/(2*d);
            var bend=line*s+pole*Sqrt(Max(0,near*near-s*s));
            var one=Quaternion.FromToRotation(frame*thigh,bend)*frame;
            var two=Quaternion.FromToRotation(one*shin,line*d-bend)*one;
            // In the air the legs trail under the tail with the toes closed. To land they reach ahead.
            float sag=3*Sin(now*1.1f+seed+k);
            var trail=frame*Bank(k*3)*Pitch(Lerp(77+sag,-24,gear));
            var tuck=trail*Pitch(Lerp(-16,-34,gear));
            var toes=tuck*Pitch(Lerp(58,8,gear));
            // Hanging free for a moment, between the ground and the air.
            Put(leg.thigh,hip,Quaternion.Slerp(one,trail,up));
            Put(leg.shin,hip+turn[leg.thigh]*thigh,Quaternion.Slerp(two,tuck,up));
            Put(leg.foot,place[leg.shin]+turn[leg.shin]*shin,Quaternion.Slerp(sole,toes,up));
        }

        void Put(int bone,Vector3 at,Quaternion facing) => (place[bone],turn[bone],size[bone])=(at,facing.normalized,1);

        static readonly float[] Bowing={.42f,.30f,.20f,.08f}, Standing={-34,-2,24,26}, Tucked={-62,-12,46,34}, Hunched={-74,-24,40,46}, Reaching={-6,4,8,8};

        void Neck(in FaunaContact a,float dt)
        {
            float phase=a.Phase/(2*PI), up=Rise(0,1,aloft);
            Stroke(phase+.05f,out float press);
            // In the air it watches the ground. On the ground it watches everything else.
            float t=now-preenAt, preen=t<4.4f?Swell(t,.8f,2.7f,.9f):0;
            float search=Lerp(24,20,up)*gaze.x*(1-feed)*(1-.6f*watch);
            float aim=a.Focus.sqrMagnitude>.01f?Clamp(Vector2.SignedAngle(a.Focus,a.Direction),-80,80)*Max(watch,.35f*up):0;
            Ease(ref look,(search+aim)*(1-preen)+26*steer*up+120*preen*(seed>25?1:-1),7,dt);
            // Dig, brace and pull, then lift the head to swallow.
            float bite=Repeat(now/3.1f+seed,1), course=Repeat(now/12.4f+seed,1);
            float gulp=feed*Swell(course*12.4f,.5f,.9f,.6f);
            float pull=feed*(1-gulp)*Swell(bite,.18f,.10f,.10f), dig=feed*(1-gulp)*Swell(Repeat(bite+.55f,1),.10f,.22f,.10f);
            float eat=feed*(1-gulp);
            Ease(ref nod,walk*7*Sin(2*a.Phase+.6f),16,dt);
            float reach=0;
            var stare=Yaw(look)*Pitch(Lerp(8+6*gaze.y,24+10*gaze.y,up)*(1-watch*.8f)+34*preen-10*gulp-7*pull);
            if(eat>.001f)
            {
                float height=a.Soles.x>0?a.Soles.x:.10f, low=-70,high=120;
                for(int k=0;k<11;k++)
                {
                    float mid=.5f*(low+high);
                    if(Bill(mid,stare).y>height-.03f*dig+.05f*pull) low=mid; else high=mid;
                }
                reach=low;
            }
            var over=turn[chest];
            for(int j=0;j<4;j++)
            {
                float stand=Lerp(Standing[j]-(j==0?9*watch:0),Hunched[j],Max(perch*(1-watch),.45f*mantle*(1-feed)));
                float bent=Lerp(stand,Tucked[j]+(j<2?5:-4)*beat*press,up*(1-gear));
                bent=Lerp(bent,Reaching[j]+8,gear);
                bent=Lerp(bent,reach*Bowing[j]*2.2f+(j==0?-7:j==3?9:0)*pull,eat)+nod*(j==0?-.5f:.4f);
                float side=look*(j==0?.10f:.18f)*(1-.5f*up)+preen*(seed>25?14:-14);
                Set(neck[j],Yaw(side)*Pitch(bent));
                if(j==0) size[neck[0]]=1-.05f*Young;
            }
            // Whatever the body does beneath it, the face stays level.
            float shake=now-shakeAt is >0 and <1.4f?9*Swell(now-shakeAt,.15f,.5f,.7f)*Sin((now-shakeAt)*34):0;
            shake+=pull*7*Sin(now*21);
            var eaten=Yaw(look*.4f+14*Sin(now*.7f+seed)*eat)*Pitch(58-20*pull);
            var level=Quaternion.Slerp(stare,eaten,eat)*Bank(shake+Rad2Deg*-bank*.12f*up);
            var held=Quaternion.RotateTowards(Quaternion.identity,Quaternion.Inverse(turn[neck[3]])*level,96);
            Set(head,held);
            size[head]=1+.16f*Young;
            Ease(ref gape,eat*(9*dig+3*pull)+gulp*7*Max(0,Sin(now*9))+16*Max(0,watch*mantle-.4f)+(a.Act==FaunaAct.Call?13*Swell(a.ActAge,.15f,.9f,.5f):0)+3*sun,20,dt);
            Set(jaw,Pitch(gape+bones[jaw].Neutral));
            Set(tongue,Pitch(-.4f*gape),new Vector3(0,0,.004f*dig));
            Set(muzzle,Quaternion.identity);
            float shut=Swell(now-blinkAt,.06f,.03f,.12f);
            Ease(ref shade,.55f*Rise(.6f,1,perch)*(1-watch)+.10f*up,3,dt);
            float lid=Clamp(Max(shut,shade)-.08f*watch,-.1f,1);
            for(int i=0;i<2;i++)
            {
                Set(eyes[i],Yaw(8*gaze.x)*Pitch(-4*gaze.y+5*up));
                Set(uppers[i],Quaternion.AngleAxis(48*lid,bones[uppers[i]].Axis));
                Set(lowers[i],Quaternion.AngleAxis(16*Max(0,lid),bones[lowers[i]].Axis));
            }
        }

        // Where the hook would be with the neck bowed by so many degrees.
        Vector3 Bill(float degrees,Quaternion stare)
        {
            var q=turn[chest];
            var p=place[chest]+q*(P(neck[0])-P(chest));
            for(int i=0;i<4;i++)
            {
                q*=Pitch(degrees*Bowing[i]*2.2f);
                p+=q*(P(i<3?neck[i+1]:head)-P(neck[i]));
            }
            return p+Pitch(58)*(P(muzzle)+bill-P(head));
        }

        // A flat paddle that twists against the turn and drops to brake.
        void Tail(in FaunaContact a,float dt)
        {
            float up=Rise(0,1,aloft);
            Ease(ref sway,Clamp(steer*24+6*Sin(now*.9f+seed)*up,-30,30),5,dt);
            float droop=Lerp(20+16*perch,2+24*gear+3*Sin(now*1.7f+seed),up);
            for(int j=0;j<3;j++)
                Set(tail[j],Yaw(-sway*.24f)*Bank(-sway*.5f*up)*Pitch(droop*(j==0?.6f:.3f)-(1-up)*(j==0?12:0)));
        }

        // Three rows for each bone, from the sculpt to the present pose.
        public void Write(Span<Vector4> into)
        {
            if(stale) Compose(kept);
            stale=false;
            kept.AsSpan().CopyTo(into);
        }

        void Compose(Vector4[] rows)
        {
            for(int i=0;i<bones.Length;i++)
            {
                if(sailOf[i]>=0)
                {
                    ref readonly var q=ref sails[sailOf[i]];
                    for(int r=0;r<3;r++) rows[i*3+r]=new Vector4(q.x[r],q.y[r],q.z[r],q.origin[r]);
                    continue;
                }
                var m=Matrix4x4.TRS(place[i],turn[i],Vector3.one*size[i]);
                var t=m.MultiplyPoint3x4(-P(i));
                var e=chord[i];
                if(e==default) { for(int r=0;r<3;r++) rows[i*3+r]=new Vector4(m[r,0],m[r,1],m[r,2],t[r]); continue; }
                // The skin beside a finger draws in towards it as the wing closes.
                float slim=-.80f*gather[P(i).x<0?0:1];
                for(int r=0;r<3;r++)
                {
                    float c=slim*(m[r,0]*e.x+m[r,2]*e.z);
                    rows[i*3+r]=new Vector4(m[r,0]+c*e.x,m[r,1],m[r,2]+c*e.z,t[r]-c*Vector3.Dot(e,P(i)));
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
