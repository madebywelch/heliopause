using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Hand over hand along the line. A closed glove belongs to one point of the
    // rope and the body goes past it, however fast that is. Gloves only travel
    // open. In the metres of the deck the line hangs from, like HullHands.
    internal sealed class LineHands
    {
        internal enum Act { Reach, Wait, Close, Pull, Open }
        internal struct Fist
        {
            internal Act Act;
            internal Vector3 At, Along;
            // 0 open, 1 locked round the rope.
            internal float Shut;
            // Rope between the hook and this glove.
            internal float Length;
            // In the wearer's frame, where the present move began.
            internal Vector3 From, Clear;
            // Where this arm hangs from. It moves with the trunk.
            internal Vector3 Shoulder;
            internal float Time, Bend, Free;
            // Rope kept clear for the other glove.
            internal float Spare;
            // The arm as it was drawn last, for the loose rope to stay out of.
            internal Vector3 Root, Elbow, Wrist;
        }

        // From shoulder to fist with the elbow still a little bent, and as tight as a
        // pressure sleeve folds.
        const float Span=.575f, Fold=.27f;
        // Where the rope is picked up runs through here, and every pull ends at the hip.
        static readonly Vector3 Chest=new(0,.462f,.16f), Finish=new(.205f,-.352f,.03f);
        // Where the rope runs before a hand has it.
        static readonly Vector3 Idle=new(.03f,.02f,.30f);
        static readonly Vector3 Shoulder=new(.224f,.343f,-.008f);
        // A glove without rope stays this far from the eyes, or it fills the picture.
        static readonly Vector3 Eyes=new(0,.62f,.11f);
        const float Near=.32f;
        const float Closing=.11f, Opening=.12f, Loose=.45f, Room=.17f;

        readonly Fist[] fists=new Fist[2];
        int next;
        bool first;
        float pause;
        Vector3 front, waist;

        internal float Weight { get; private set; }
        // How much of the wearer the rope carries at this moment.
        internal float Load { get; private set; }
        // The shoulder that reaches goes ahead, in degrees about the spine, and
        // the trunk dips to the side that pulls.
        internal float Twist { get; private set; }
        internal float Heel { get; private set; }
        // Counts closed gloves, for whoever wants to hear them.
        internal int Holds { get; private set; }
        internal ref readonly Fist this[bool left] => ref fists[left?1:0];
        // Where the taut part of the rope ends.
        internal Vector3 Front => front;

        internal void Rest()
        {
            Weight=Load=Twist=Heel=0;
        }

        // hook is the last thing the rope bends round on its way here, and before
        // the rope that lies beyond it.
        internal void Tick(Vector3 hook,float before,Vector3 waist,Quaternion wear,float speed,bool holding,float dt)
        {
            bool fresh=Weight==0;
            Weight=MoveTowards(Weight,holding?1:0,dt/(holding?.42f:.5f));
            if(Weight==0) { Load=Twist=Heel=0; return; }
            if(!(dt>0)) return;
            this.waist=waist;
            Vector3 Out(Vector3 p) => waist+wear*p;
            var back=Quaternion.Inverse(wear);
            var end=back*(hook-waist);
            var way=(end-Chest).normalized;
            var turn=Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(Vector3.forward,way),65);
            if(fresh)
            {
                next=0;
                first=true;
                pause=0;
                front=Out(Idle);
                for(int i=0;i<2;i++) fists[i]=new Fist { Shoulder=new(i==0?Shoulder.x:-Shoulder.x,Shoulder.y,Shoulder.z), From=new Vector3(i==0?.25f:-.25f,.02f,.27f), Spare=i==0?0:Room, Length=before+Vector3.Distance(hook,waist) };
            }
            // A corner more or less changes what is left, not where the glove sits on the rope.
            float stiff=1-Exp(-14*dt);
            pause=Max(0,pause-dt);
            for(int i=0;i<2;i++)
            {
                ref var fist=ref fists[i];
                ref readonly var other=ref fists[1-i];
                float side=i==0?1:-1;
                bool turnUp=i==next;
                fist.Time+=dt;
                bool busy=other.Act is Act.Close or Act.Pull;
                // While the other glove takes the rope down to the hip this one stays
                // open above it. Let go, the rope comes up and into the fingers.
                fist.Free=MoveTowards(fist.Free,!turnUp || busy || other.Act==Act.Open && other.Shut>.5f?0:1,dt/.22f);
                // The room closes as the other glove leaves, never from one frame to the next.
                float room=turnUp?0:other.Act is Act.Reach or Act.Wait?Room:Room*(1-Clamp01(other.Bend*2.6f));
                fist.Spare=Lerp(fist.Spare,room,1-Exp(-11*dt));
                var high=Grasp(Chest+Vector3.right*(side*.025f),way,fist.Shoulder,fist.Spare);
                float free=SmoothStep(0,1,fist.Free);
                var goal=Seen(high+(fist.Clear*.055f+turn*new Vector3(side*.03f,-.05f,0))*(1-free));
                switch(fist.Act)
                {
                    case Act.Reach:
                    {
                        float span=Lerp(.66f,.50f,InverseLerp(.4f,1.3f,speed)), t=Clamp01(fist.Time/span);
                        float along=t*t*(3-2*t);
                        // Off the rope backwards, past the other glove and round it again from outside.
                        float wide=.105f*SmoothStep(0,1,t/.22f)*SmoothStep(0,1,(1-t)/.30f);
                        var p=Vector3.Lerp(fist.From,goal,along)+fist.Clear*wide+turn*new Vector3(side*.05f,-.03f,0)*Sin(PI*t);
                        fist.At=Out(Seen(p));
                        fist.Shut=0;
                        if(t>=1) Begin(ref fist,Act.Wait);
                        break;
                    }
                    case Act.Wait:
                        fist.At=Vector3.Lerp(fist.At+(Out(goal)-fist.At)*stiff,Out(goal),Clamp01(fist.Time/.1f));
                        // A loose ring of fingers, with the rope running through.
                        fist.Shut=Loose*free;
                        bool late=busy && other.Bend>.86f && speed<.9f;
                        if(holding && turnUp && pause<=0 && (fist.Free>=1 || late))
                        {
                            Begin(ref fist,Act.Close);
                            first=false;
                            fist.From=back*(fist.At-waist);
                            fist.Length=before+Vector3.Distance(hook,fist.At);
                            fist.Bend=0;
                        }
                        break;
                    case Act.Close:
                    case Act.Pull:
                    case Act.Open:
                    {
                        // Fingers that are only half closed let some rope through.
                        fist.Shut=fist.Act==Act.Close ? Lerp(Loose,1,SmoothStep(0,1,fist.Time/Closing)) : fist.Act==Act.Open ? 1-SmoothStep(0,1,fist.Time/Opening) : 1;
                        var finish=Chest+turn*Vector3.Scale(Finish,new Vector3(side,1,1));
                        if(fist.Act!=Act.Pull)
                        {
                            float still=before+Vector3.Distance(hook,Out(Path(fist.From,finish,turn,fist.Bend)));
                            fist.Length=Lerp(still,fist.Length,InverseLerp(Loose,1,fist.Shut));
                        }
                        float left=fist.Length-before;
                        // How far through the pull the body has come.
                        float low1=0,high1=1.35f;
                        for(int k=0;k<14;k++)
                        {
                            float mid=(low1+high1)*.5f;
                            if((Path(fist.From,finish,turn,mid)-end).magnitude<left) low1=mid; else high1=mid;
                        }
                        fist.Bend=low1;
                        var to=Out(Path(fist.From,finish,turn,low1));
                        fist.At=hook+(to-hook).normalized*left;
                        float arm=(back*(fist.At-waist)-fist.Shoulder).magnitude;
                        if(fist.Act==Act.Close && fist.Time>=Closing) { Begin(ref fist,Act.Pull); fist.Shut=1; Holds++; }
                        else if(fist.Act==Act.Open)
                        {
                            if(fist.Time<Opening) break;
                            Begin(ref fist,Act.Reach);
                            fist.From=back*(fist.At-waist);
                            fist.Shut=0;
                        }
                        else if(!holding || fist.Bend>=1 || left<.05f || arm>Span+.05f || arm<Fold)
                        {
                            if(turnUp)
                            {
                                next=1-i;
                                // Fast, there is time to glide between two pulls.
                                pause=.26f*InverseLerp(.7f,1.3f,speed);
                            }
                            Begin(ref fist,Act.Open);
                        }
                        break;
                    }
                }
                fist.Along=(hook-fist.At).normalized;
            }
            Lead(hook,Out(Idle),speed,dt);
            Load=MoveTowards(Load,fists[0].Act==Act.Pull || fists[1].Act==Act.Pull?1:0,dt/.12f);
            float ahead=(back*(fists[0].At-fists[1].At)).z;
            float ease=1-Exp(-6*dt);
            Twist=Lerp(Twist,Clamp(ahead/.42f,-1,1)*-10*Weight,ease);
            float dip=(fists[0].Act==Act.Pull?1:0)-(fists[1].Act==Act.Pull?1:0);
            Heel=Lerp(Heel,dip*-2.2f*Weight,ease*.7f);
        }

        // Level towards the chest at first, where the wearer sees it, then down to the hip.
        static Vector3 Path(Vector3 from,Vector3 to,Quaternion turn,float t)
        {
            var d=Quaternion.Inverse(turn)*(to-from);
            float late=Pow(t,1.9f);
            return from+turn*new Vector3(d.x*late,d.y*late,d.z*t);
        }

        static void Begin(ref Fist fist,Act act) { fist.Act=act; fist.Time=0; }

        // Pushed out of the space before the visor, ahead and down.
        static Vector3 Seen(Vector3 p)
        {
            var off=p-Eyes;
            float far=off.magnitude;
            return far<Near ? p+(off/Max(far,.01f)+new Vector3(0,-.5f,.3f)).normalized*(Near-far) : p;
        }

        // As far along the rope as this arm comes. Spare leaves room for the other glove.
        static Vector3 Grasp(Vector3 start,Vector3 way,Vector3 shoulder,float spare)
        {
            var from=start-shoulder;
            float b=Vector3.Dot(from,way), c=from.sqrMagnitude-Span*Span;
            return start+way*(Sqrt(Max(0,b*b-c))-b-spare);
        }

        // The taut part ends in the glove that holds. Between two pulls it swings
        // over to the open one and runs on through its fingers.
        void Lead(Vector3 hook,Vector3 loose,float speed,float dt)
        {
            int best=-1;
            bool firm=false;
            for(int i=0;i<2;i++)
            {
                bool shut=fists[i].Act is Act.Close or Act.Pull || fists[i].Act==Act.Open && fists[i].Shut>.5f;
                bool on=shut || fists[i].Act==Act.Wait && fists[i].Free>0;
                if(!on || firm && !shut) continue;
                if(best<0 || shut && !firm || (fists[i].At-hook).sqrMagnitude<(fists[best].At-hook).sqrMagnitude) best=i;
                firm|=shut;
            }
            // The first hand picks it up on its way to the front.
            if(best<0) front=first && fists[next].Time>.2f ? Vector3.Lerp(front,fists[next].At,1-Exp(-14*dt)) : Vector3.MoveTowards(front,loose,(2+speed)*dt);
            else if(fists[best].Act==Act.Wait) front=Vector3.Lerp(front,fists[best].At,SmoothStep(0,1,fists[best].Free)*(1-Exp(-22*dt))+Max(0,fists[best].Free*10-9));
            else front=Vector3.MoveTowards(front,fists[best].At,(2+speed)*dt+(front-fists[best].At).magnitude*(1-Exp(-30*dt)));
        }

        // Both arms of the wearer, after the trunk has its pose. The answer tells the
        // next move which way is straight back over each glove, off the rope.
        internal void Lay(SuitRig rig,Vector3 deck,Quaternion turn,Quaternion wear)
        {
            float hold=SmoothStep(0,1,Weight);
            for(int i=0;i<2;i++)
            {
                ref var fist=ref fists[i];
                var back=rig.Haul(i==1,deck+turn*fist.At,turn*fist.Along,fist.Shut,hold,out var shoulder,out var elbow,out var wrist);
                var mine=Quaternion.Inverse(turn*wear);
                // An arm that folds the other way turns its hand over. The way off the rope follows.
                fist.Clear=fist.Clear.sqrMagnitude==0?mine*back:Vector3.Lerp(fist.Clear,mine*back,.2f);
                fist.Shoulder=Vector3.Lerp(fist.Shoulder,mine*(shoulder-deck-turn*waist),.25f);
                var home=Quaternion.Inverse(turn);
                fist.Root=home*(shoulder-deck);
                fist.Elbow=home*(elbow-deck);
                fist.Wrist=home*(wrist-deck);
            }
        }

        internal readonly struct Arm
        {
            internal readonly Vector3 Elbow, Wrist;
            internal readonly Quaternion Palm;
            internal Arm(Vector3 elbow,Vector3 wrist,Quaternion palm) { Elbow=elbow; Wrist=wrist; Palm=palm; }
        }

        // The rope crosses the palm at a fixed slant. What is left to choose is the
        // turn of the hand about the rope: the wrist lies in one plane with rope and
        // forearm, as it does on anybody who pulls. grip is the rope in the palm,
        // from the joint of the wrist, and lower the forearm up to that joint.
        internal static Arm Solve(Vector3 shoulder,Quaternion wear,float side,Vector3 fist,Vector3 along,Vector3 grip,float slant,float upper,float lower)
        {
            grip.x*=side;
            float s=Sin(slant*Deg2Rad), c=Cos(slant*Deg2Rad);
            var pole=wear*new Vector3(side*.86f,-.42f,-.28f);
            var across=Vector3.ProjectOnPlane(fist-shoulder-wear*new Vector3(side*.16f,-.2f,0),along).normalized;
            Vector3 elbow=default,wrist=default;
            var palm=Quaternion.identity;
            for(int i=0;i<5;i++)
            {
                var z=along*s+across*c;
                palm=Quaternion.LookRotation(z,(along-z*s)/c);
                wrist=fist-palm*grip;
                var to=wrist-shoulder;
                float far=Clamp(to.magnitude,.12f,upper+lower-.002f);
                var axis=to.normalized;
                wrist=shoulder+axis*far;
                float a=(upper*upper-lower*lower+far*far)/(2*far);
                elbow=shoulder+axis*a+Vector3.ProjectOnPlane(pole,axis).normalized*Sqrt(Max(0,upper*upper-a*a));
                var next=Vector3.ProjectOnPlane(wrist-elbow,along);
                if(next.sqrMagnitude>1e-5f) across=Vector3.Slerp(across,next.normalized,.7f).normalized;
            }
            return new Arm(elbow,wrist,palm);
        }
    }
}
