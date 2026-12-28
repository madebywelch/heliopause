using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The rope behind the hands. Nothing pulls on it, so it floats in
    // a wide turn, and only the reel on the belt takes it away.
    internal sealed class LineSlack
    {
        internal const int Nodes=20;
        internal readonly Vector3[] Now=new Vector3[Nodes];
        readonly Vector3[] was=new Vector3[Nodes], spare=new Vector3[Nodes], drift=new Vector3[Nodes];
        const float Clear=.30f, Turn=.13f, Sleeve=.088f;
        const int Passes=30;
        static readonly Vector3 Face=new(0,.66f,.11f);
        internal bool Live { get; private set; }

        // On the way from one knot to the next.
        internal Vector3 At(int i,float t)
        {
            Vector3 a=Now[Max(0,i-1)],b=Now[i],c=Now[i+1],d=Now[Min(Nodes-1,i+2)];
            float u=t*t,v=u*t;
            return .5f*(2*b+(c-a)*t+(2*a-5*b+4*c-d)*u+(3*b-a-3*c+d)*v);
        }

        internal void Rest() => Live=false;

        // The rope now starts at another glove. What lay between the two is slack from here on.
        internal void Start(Vector3 front)
        {
            if((front-Now[0]).sqrMagnitude<.03f*.03f) return;
            float total=Vector3.Distance(front,Now[0]);
            for(int i=1;i<Nodes;i++) total+=Vector3.Distance(Now[i],Now[i-1]);
            for(int i=0;i<Nodes;i++) drift[i]=Now[i]-was[i];
            // From behind the new start, or a glove further back that let go of rope ahead of it.
            var a=front;
            var speed=drift[0];
            int next=0;
            float passed=0;
            for(int i=0;i<Nodes;i++)
            {
                float at=total*i/(Nodes-1);
                float span=Vector3.Distance(a,Now[next]);
                while(at>passed+span && next<Nodes-1)
                {
                    passed+=span;
                    a=Now[next];
                    speed=drift[next++];
                    span=Vector3.Distance(a,Now[next]);
                }
                float t=span>1e-5f?Clamp01((at-passed)/span):0;
                spare[i]=Vector3.Lerp(a,Now[next],t);
                was[i]=spare[i]-Vector3.Lerp(speed,drift[next],t);
            }
            for(int i=0;i<Nodes;i++) Now[i]=spare[i];
        }

        // hands are the arms the rope has to pass, in the same metres.
        internal void Tick(Vector3 front,Vector3 reel,Vector3 along,Vector3 hips,Quaternion worn,float length,LineHands hands,float dt)
        {
            if(!Live)
            {
                Live=true;
                for(int i=0;i<Nodes;i++) Now[i]=was[i]=Vector3.Lerp(front,reel,(float)i/(Nodes-1));
            }
            if(!(dt>0)) { Now[0]=front; Now[Nodes-1]=reel; return; }
            int steps=Clamp(CeilToInt(dt*90),1,4);
            float h=Min(dt/steps,1f/60), keep=Exp(-2.4f*h), rest=Max(length,.02f)/(Nodes-1);
            // No turn is tighter than this, so nodes two and three apart keep their distance.
            float two=2*Turn*Sin(Min(PI*.5f,rest/Turn)), three=2*Turn*Sin(Min(PI*.5f,1.5f*rest/Turn));
            Vector3 frontWas=Now[0], reelWas=Now[Nodes-1];
            for(int s=1;s<=steps;s++)
            {
                for(int i=1;i<Nodes-1;i++)
                {
                    var p=Now[i];
                    Now[i]=p+Vector3.ClampMagnitude((p-was[i])*keep,.1f);
                    was[i]=p;
                }
                float t=(float)s/steps;
                Now[0]=was[0]=Vector3.Lerp(frontWas,front,t);
                Now[Nodes-1]=was[Nodes-1]=Vector3.Lerp(reelWas,reel,t);
                // It bows out ahead of the wearer and a little down, in one wide turn.
                var bow=worn*new Vector3(0,-1.1f,1.5f)*(h*h);
                for(int i=1;i<Nodes-1;i++) Now[i]+=bow;
                for(int pass=0;pass<Passes;pass++)
                {
                    for(int n=1;n<Nodes;n++)
                    {
                        int i=(pass&1)==1?Nodes-n:n;
                        // Rope does not stretch, and does not shorten much either.
                        Space(i-1,i,rest,.35f,1);
                    }
                    for(int i=2;i<Nodes;i++) Space(i-2,i,two,1,0);
                    for(int i=3;i<Nodes;i++) Space(i-3,i,three,1,0);
                    // The taut part ahead of the fist counts for the first turn.
                    Ahead(1,Now[0]-along*rest,two);
                    Ahead(2,Now[0]-along*rest,three);
                    if(pass%4==3) Part(front,hips,worn,hands);
                }
            }
        }

        // Hold two nodes at a distance. Pull closes a gap that is too wide, push opens one that is too narrow.
        void Space(int a,int b,float far,float push,float pull)
        {
            var d=Now[b]-Now[a];
            float now=d.magnitude, off=now-far;
            off*=off<0?push:pull;
            if(off==0 || now<1e-6f) return;
            d*=off/now;
            if(a==0) Now[b]-=d;
            else if(b==Nodes-1) Now[a]+=d;
            else { Now[b]-=d*.5f; Now[a]+=d*.5f; }
        }

        void Ahead(int i,Vector3 taut,float far)
        {
            var d=Now[i]-taut;
            float now=d.magnitude;
            if(now<far && now>1e-6f) Now[i]+=d*((far-now)/now);
        }

        // Out of the visor, the trunk, both sleeves and the glove that has let go.
        void Part(Vector3 front,Vector3 hips,Quaternion worn,LineHands hands)
        {
            var back=Quaternion.Inverse(worn);
            for(int i=1;i<Nodes-1;i++)
            {
                var start=Now[i];
                for(int k=0;k<2;k++)
                {
                    ref readonly var arm=ref hands[k==1];
                    // The cuff is wider than the wrist it starts from.
                    Off(ref Now[i],arm.Wrist,arm.Elbow,.036f,Sleeve,.10f);
                    Off(ref Now[i],arm.Elbow,arm.Root,Sleeve,Sleeve+.01f,.1f);
                    if((arm.At-front).sqrMagnitude>.03f*.03f) Off(ref Now[i],arm.At,arm.Wrist,.05f,.05f,1);
                }
                if(i<Nodes-2)
                {
                    var p=back*(Now[i]-hips);
                    var face=p-Face;
                    float wide=new Vector2(p.x/.225f,p.z/.215f).magnitude;
                    if(face.sqrMagnitude<Clear*Clear) Now[i]+=worn*face.normalized*(Clear-face.magnitude);
                    else if(wide is <1 and >1e-3f && p.y is >-.9f and <.52f) Now[i]=hips+worn*new Vector3(p.x/wide,p.y,p.z/wide);
                }
                // Laid aside, not thrown.
                was[i]+=(Now[i]-start)*.9f;
            }
        }

        // A point to the skin of a round limb. wide is reached this far from its thin end.
        static void Off(ref Vector3 p,Vector3 a,Vector3 b,float thin,float wide,float over)
        {
            var axis=b-a;
            float length=Max(1e-4f,axis.magnitude), t=Clamp(Vector3.Dot(p-a,axis)/length,0,length);
            var out_=p-a-axis*(t/length);
            float far=out_.magnitude, need=Lerp(thin,wide,t/over);
            if(far<need && far>1e-5f) p+=out_*(Min(need-far,.02f)/far);
        }
    }
}
