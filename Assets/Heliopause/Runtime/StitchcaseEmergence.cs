using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // A stem of Pipereed that a Stitchcase has tied its case to. Root is the middle of the
    // clump on the bed, turn stands it upright and about, rise is how much higher the bed lies
    // under this stem. Everything comes out in the frame that root is given in.
    internal readonly struct StitchcaseStem
    {
        readonly Pipereed.Stalk stalk;
        readonly Vector3 root;
        readonly Quaternion turn;
        readonly float scale;
        internal readonly Vector3 Up,Foot;
        internal float Length => stalk.Length*scale;

        internal StitchcaseStem(int form,int stem,Vector3 root,Quaternion turn,float scale,float rise)
        {
            stalk=Pipereed.Stalks(form)[stem];
            Up=turn*Vector3.up;
            this.root=root+Up*rise;
            (this.turn,this.scale)=(turn,scale);
            Foot=this.root+turn*(stalk.Foot*scale);
        }

        // The outer stems of a clump leave the most room.
        internal static int Pick(uint id) => 4+(int)(id%3);

        internal Vector4 Reed => new(Foot.x,Foot.y,Foot.z,stalk.Phase);
        internal float Radius(float along) => stalk.Radius(along/scale)*scale;

        // Metres along the stem from the bed: a point of its skin, the way up and the way out.
        // Around turns that side away from the one that faces out of the clump, in degrees.
        internal void At(float along,float around,out Vector3 skin,out Vector3 way,out Vector3 face)
        {
            stalk.At(along/scale,out var p,out way);
            way=turn*way;
            face=Quaternion.AngleAxis(around,way)*Vector3.ProjectOnPlane(Foot-root,way).normalized;
            skin=root+turn*(p*scale)+face*Radius(along);
        }
    }

    // One Stitchcase leaves the water, told by the seconds since it stirred at dusk. Nothing is
    // remembered, so a guest who arrives late sees the same moment. Before zero the case hangs
    // closed, afterwards it stays, torn and empty.
    // A caddisfly pupa too ties its case down, cuts its way out and lives as an adult on what
    // the larva stored (Wiggins 2004, Caddisflies: The Underwater Architects). That it climbs
    // and fills its wings in air on a stem is our own, after stoneflies and dragonflies.
    internal readonly struct StitchcaseEmergence
    {
        internal const float Pace=.010f;        // Metres a second up the stem
        internal const float Stirs=8,Tears=12,Leaves=16,Settles=4,Fills=50,Dries=110,Warms=3,Flies=12;
        const float Tip=.035f;                  // The point of the case hangs this high over the bed
        const float Air=.11f;                   // It climbs this far out of the water
        const float Start=1.2f;                 // Seconds to reach its pace, and to stop
        const float Within=.014f,Clear=.022f;   // From the mouth of the case to its middle, before and after
        static readonly float Shell=FaunaBuild.All[FaunaKinds.Stitchcase].Size;
        static float Case => Tip+1.906f*Shell;
        static float Mouth => Case-.056f*Shell;

        readonly StitchcaseStem stem;
        readonly float around,climb;
        readonly uint id;
        // Seconds since dusk at which it is out of the case, sits, has full wings, warms up, lets go and is gone.
        internal const float ClearTime=Stirs+Tears+Leaves;
        internal readonly float Out,Sits,Filled,Warm,Off,Gone;
        // Metres along the stem to where it sits.
        internal float Perch => Mouth+Clear+climb;

        // Water is the depth over the bed at this stem in metres.
        internal StitchcaseEmergence(in StitchcaseStem stem,float water,float around,uint id)
        {
            (this.stem,this.around,this.id)=(stem,around,id);
            float most=.8f*stem.Length-Mouth-Clear,wanted=Max(.05f,water+Air-Mouth-Clear);
            // Whole steps, so that it stops with every foot on the stem.
            climb=Max(1,Floor(Min(most,wanted)/StitchcaseAdultMotion.Pull))*StitchcaseAdultMotion.Pull;
            Out=ClearTime;
            Sits=Out+climb/Pace+Start;
            Filled=Sits+Settles+Fills;
            Warm=Filled+Dries;
            Off=Warm+Warms;
            Gone=Off+Flies;
        }

        // The case is always there. False when there is no adult to draw.
        internal bool Pose(float t,out FaunaContact shell,out FaunaContact adult)
        {
            stem.At(Case,around,out var at,out var way,out var face);
            float stirs=Step(0,2,t)*(1-Step(Stirs+Tears,Stirs+Tears+3,t));
            // It pushes, rests and pushes again.
            float torn=(Step(0,.22f,Push(t))+Step(.30f,.56f,Push(t))+Step(.68f,1,Push(t)))/3;
            float shakes=stirs*Sin(17*t)*Max(0,Sin(2.3f*t));
            shell=Body(FaunaKinds.Stitchcase,at,Quaternion.AngleAxis(.9f*shakes,face)*way,face);
            shell.Grip=stem.Radius(Case);
            shell.Reed=stem.Reed;
            shell.Empty=true;
            shell.Split=Clamp01(torn+.02f*shakes*torn);
            adult=default;
            if(t<Stirs || t>=Gone) return false;

            float leaving=Clamp01((t-Stirs-Tears)/Leaves);
            // Four heaves bring it out, a step each.
            float heave=(leaving*4-.8f*Sin(2*PI*4*leaving)/(2*PI))/4;
            const float exit=Within+Clear;
            float moved=heave*exit+Ride(t-Out,climb),before=Ahead(t-.05f)+Ride(t-.05f-Out,climb);
            float along=Mouth-Within+moved;
            stem.At(along,around,out at,out way,out face);
            // It rides on the floor of the case and steps down onto the stem at its mouth.
            float inside=1-Step(.12f,.95f,heave);
            adult=Body(FaunaKinds.StitchcaseAdult,at+face*(.0035f*inside),way,face);
            adult.Rest=inside;
            adult.Phase=2*PI*moved/StitchcaseAdultMotion.Pull;
            adult.Speed=Max(0,moved-before)/.05f;
            adult.Grip=stem.Radius(along);
            adult.Reed=stem.Reed;
            adult.Maturity=Clamp01((t-Sits-Settles)/Fills);
            float warm=Step(Warm,Warm+1.2f,t);
            adult.Air=new Vector4(.55f*warm,.16f*warm,0,0);
            if(t>Off) Fly(t-Off,ref adult);
            return true;
        }

        static float Push(float t) => (t-Stirs)/Tears;
        static float Ahead(float t)
        {
            float leaving=Clamp01((t-Stirs-Tears)/Leaves);
            return (leaving*4-.8f*Sin(2*PI*4*leaving)/(2*PI))/4*(Within+Clear);
        }

        // It drops off the stem backwards, turns to the side and rises out of the reed.
        void Fly(float t,ref FaunaContact a)
        {
            float hand=(id&1)==0?1:-1;
            var up=stem.Up;
            var outward=Vector3.ProjectOnPlane(a.Normal,up).normalized;
            var aside=Vector3.Cross(up,outward)*hand;
            Vector3 from=a.Position,way=a.Forward,face=a.Normal;
            Vector3 Path(float s)
            {
                float run=1.15f*s*s/(s+.9f);
                return outward*(.06f*(1-Exp(-5*s))+.55f*run)+aside*(.75f*run+.05f*Sin(2.1f*s))+up*(.42f*run+.035f*Sin(3.3f*s)*Min(1,s));
            }
            a.Position=from+Path(t);
            var course=(Path(t+.04f)-Path(Max(0,t-.04f))).normalized;
            float turned=Step(0,.9f,t);
            var flat=Vector3.ProjectOnPlane(course,up).normalized;
            var level=Quaternion.LookRotation((flat+up*.45f).normalized,up);
            var facing=Quaternion.Slerp(Quaternion.LookRotation(way,face),level,turned);
            a.Forward=facing*Vector3.forward;
            a.Normal=a.Up=facing*Vector3.up;
            a.Leap=Step(0,.35f,t);
            a.Air=new Vector4(Lerp(.55f,1,Step(0,.12f,t)),Lerp(.16f,1,Step(0,.12f,t)),0,0);
            a.Speed=0;
        }

        FaunaContact Body(int species,Vector3 at,Vector3 way,Vector3 face)
        {
            float size=FaunaBuild.All[species].Size;
            return new FaunaContact {Species=species,Id=id,Scale=size,FullScale=size,Position=at,Forward=way,Normal=face,Up=face,
                Travel=Vector2.up,Direction=Vector2.up,Maturity=1,Vitality=1};
        }

        // Metres after t seconds of a way that begins and ends gently.
        static float Ride(float t,float whole)
        {
            float last=whole/Pace+Start;
            if(t<=0) return 0;
            if(t>=last) return whole;
            if(t<Start) return Pace*t*t/(2*Start);
            if(t>last-Start) return whole-Pace*(last-t)*(last-t)/(2*Start);
            return Pace*(t-.5f*Start);
        }

        static float Step(float from,float to,float t) => SmoothStep(0,1,(t-from)/(to-from));
    }
}
