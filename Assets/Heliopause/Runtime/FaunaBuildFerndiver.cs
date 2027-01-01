using System;
using UnityEngine;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        // Low in front, high over the loins, and gone in one bound. The head hangs
        // under the line of the back until something moves.
        static partial void Ferndiver(ref FaunaBuild b) => b=new() {
            Name="Ferndiver",Size=.50f,Bulk=1.2f,Pose=(bones,build,id)=>new ShyMotion(bones,build,id),
            Feet=new Vector3[]{new(.096f,0,.440f),new(.110f,0,-.416f)},
            Stride=1.36f,Cadence=1.30f,Trot=new(1.5f,2.6f),Bound=new(2.8f,4.4f),Walking=Pacing,Trotting=Diagonal,Bounding=new[]{.56f,0},Pair=.90f,
            Track=.030f,Gap=.22f,Step=.135f,KneelBy=.545f,SitBy=.555f,Folded=new[]{.34f,-.22f},
            Tucked=new Fold[]{new(10,-58,86,108,112),new(-26,14,-76,-58,-54)},Slack=new Fold[]{new(6,-10,12,30,38),new(6,10,-8,16,24)},
            Flank=new(.84f,.180f),Height=.46f,Wrist=new(70,104),Shank=new(20,40),Vault=.95f,Swagger=.75f,Rear=1.45f,Sling=.8f,
            Carry=new(17,15,24,-26),Face=new(9,7,-4,-8),Nod=1.15f,Lip=new(0,-.042f,.009f),Stoop=.21f,Crop=.20f,Skull=26,Gape=.8f,Swivel=62,
            Flag=new(3,50),Swish=.8f,
            Chest=new(0,.88f,-.02f),Girth=new(.17f,.24f,.60f),Nape=new(0,.95f,.42f),Head=new(0,1.00f,.86f),Cranium=new(.055f,.065f,.15f),Bow=66
        };
    }

    // The Ferndiver moves like any hoofed animal but for one thing: it stops in
    // the middle of a step and holds the foot where it was. Standing, it is lost in
    // the grass at twenty metres, so it tells the stranger he is seen, as small deer
    // do: the white tail goes up at once, then a stamp and a flick every few seconds.
    internal sealed class ShyMotion : IFaunaPose
    {
        readonly FaunaMotion body;
        readonly Vector2[] scuffs=new Vector2[6];
        readonly int foot;
        const float Flash=1.1f;
        float held,stood;

        internal ShyMotion(FaunaRig.Bone[] bones,FaunaBuild build,uint id) => (body,foot)=(new FaunaMotion(bones,build,id),(int)(id>>7&1));

        public float Seconds => body.Seconds;
        public float Lungs => body.Lungs;
        public float Crest => body.Crest;
        public float Young => body.Young;
        public float Old => body.Old;
        public float Flush => body.Flush;
        public float Dead => body.Dead;
        internal FaunaMotion Body => body;

        public void Advance(in FaunaContact a,float seconds)
        {
            float dt=seconds-body.Seconds;
            float goal=a.Act==FaunaAct.Freeze && a.Speed<.05f && !a.Dead?1:0;
            held=dt is >=0 and <.3f?Mathf.Lerp(goal,held,Mathf.Exp(-(goal>held?9:14)*dt)):goal;
            stood=goal>0?stood+Mathf.Clamp(dt,0,.3f):0;
            if(held<.001f) { body.Advance(in a,seconds); return; }
            var p=a;
            for(int i=0;i<scuffs.Length;i++) scuffs[i]=a.Scuffs!=null && i<a.Scuffs.Length?a.Scuffs[i]:default;
            p.Scuffs=scuffs;
            float round=4.2f+1.6f*(a.Id%16/15f),beat=Mathf.Repeat(stood,round);
            // Down hard, a moment on the ground, and slowly up again. Not in the first
            // beat, when it has only just stopped.
            float raise=stood<round?held:held*Mathf.Max(1-Mathf.Clamp01(beat/.09f),Mathf.SmoothStep(0,1,(beat-.25f)/.5f));
            p.Soles[foot]+=.27f*raise;
            scuffs[foot].y-=.03f*raise;
            // Up and held: the tail trails its root, a quicker flick would never arrive.
            if(goal>0 && beat<Flash) p.Alarm=Mathf.Max(p.Alarm,Mathf.Clamp01(5*Mathf.Sin(Mathf.PI*beat/Flash)));
            body.Advance(in p,seconds,a.Soles);
        }

        public void Write(Span<Vector4> rows) => body.Write(rows);

        // Fan out the raised brush as the fine locks drop away with distance.
        internal void SpreadFlag(Span<Vector4> rows,float metres,float alarm)
        {
            float spread=Mathf.SmoothStep(0,1,Mathf.InverseLerp(20,45,metres))*Mathf.InverseLerp(.2f,1,alarm);
            if(spread>0) body.WidenTail(rows,spread);
        }
    }
}
