using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // How a head is carried at this moment. It follows from the published pose and
    // the clock that a crew shares, so every machine turns the same heads. The
    // body is drawn from these numbers and the animal sees by them.
    internal struct FaunaGaze
    {
        public float Sway;     // An idle look round, -1 left to 1 right
        public float Raise;    // Up from the grass to chew and look, 0 to 1
        public float Nibble;   // At its own flank, -1 left to 1 right
        public float Shut;     // Lids of one that dozes or sleeps
        public float Turn;     // Degrees of the nose to the right of the body
        public float Bow;      // 0 carried, 1 with the lips at the ground
        public Vector2 Facing; // Where the nose points, east and north
    }

    // What all heads share in one tick.
    internal readonly struct FaunaBeat
    {
        public readonly double Clock;
        public readonly float Wave,Step,Turn,Bow;
        public FaunaBeat(double clock,float dt)
        {
            (Clock,Step,Turn,Bow)=(clock,dt,Exp(-3.6f*dt),Exp(-6*dt));
            Wave=(float)(clock%(200*Math.PI)); // The idle look fits this span a whole number of times
        }
    }

    internal static class FaunaSight
    {
        static float Rise(float a,float b,float x) => SmoothStep(0,1,(x-a)/(b-a));
        static float Swell(float t,float attack,float hold,float release) => Rise(0,attack,t)*(1-Rise(attack+hold,attack+hold+release,t));

        // Seconds into a habit that comes once in each period, at another moment
        // every time. Negative or past its length while it is not under way.
        static float Habit(uint id,uint salt,double clock,float period,float length,out uint turn)
        {
            double beat=clock/period+Herd.Vigilance(id^salt),count=Math.Floor(beat);
            turn=unchecked((uint)(long)count*747796405u^id^salt);
            return (float)(beat-count)*period-Herd.Vigilance(turn)*(period-length);
        }

        internal static void Advance(ref FaunaContact a,float heading,bool asleep,in FaunaBeat beat)
        {
            ref var g=ref a.Gaze;
            float t=beat.Wave,dt=beat.Step;
            g.Sway=Sin(t*.31f+(a.Id&255))*Rise(-.2f,.6f,Sin(t*.17f+(a.Id&31)));
            // One that is startled drops the habit. It takes it up again only from the start.
            float up=a.Graze>.5f?Habit(a.Id,0x3d1u,beat.Clock,14,4.1f,out _):-1;
            g.Raise=up>0 && (g.Raise>0 || up<.5f)?Max(.001f,Swell(up,.7f,2.6f,.8f)):MoveTowards(g.Raise,0,3*dt);
            uint turn=0;
            float itch=a.Graze<.05f && a.Speed<.02f && a.Rest<.05f?Habit(a.Id,0x7a5u,beat.Clock,63,4.6f,out turn):-1;
            g.Nibble=itch>0 && (g.Nibble!=0 || itch<.5f)?(turn%2==0?-1:1)*Max(.001f,Swell(itch,.9f,2.5f,1)):MoveTowards(g.Nibble,0,2*dt);

            var build=FaunaModels.Build(a.Species);
            bool still=a.Speed<.01f && Abs(a.TurnRate)<.005f;
            float walk=still?0:Rise(.015f,.37f,FaunaModels.Pace(in a)),run=still?0:FaunaModels.Run(in a);
            float watch=a.Predator?0:Rise(0,1,Max(a.Alarm,a.Vigilance)),stalk=a.Predator?Rise(0,1,a.Vigilance):0;
            float feed=Rise(0,1,a.Graze)*(1-watch)*(1-a.Rest),calm=(1-walk)*(1-watch)*(1-stalk);
            g.Shut=MoveTowards(g.Shut,(asleep?1:.62f)*Rise(.75f,1,a.Rest)*(1-watch)*(1-stalk),.8f*dt);
            // Only these acts move the head in a way of their own.
            bool plain=a.Act is FaunaAct.Free or FaunaAct.Graze or FaunaAct.Walk or FaunaAct.Lie;
            var act=plain?default:FaunaGestures.Of(in a);
            float down=act.Reach?Clamp01(1.15f-1.5f*act.LipHeight):0,graze=feed*(1-g.Raise);
            float look=Look(build,in a,walk,watch,stalk,feed,run,Clamp(a.TurnRate*.55f,-1,1),1);
            g.Turn=Lerp(Yaw(build,in a,look,calm,graze,act.Reach?1:0,act.NeckYaw),g.Turn,beat.Turn);
            g.Bow=Lerp(Max(graze,down),g.Bow,beat.Bow);
            float nose=heading+g.Turn*Deg2Rad;
            g.Facing=new Vector2(Sin(nose),Cos(nose));
        }

        // Heads lead a turn. A watcher faces what alarmed it. At ease they look
        // about, and a hunter does so on the way as well.
        internal static float Look(FaunaBuild build,in FaunaContact a,float walk,float watch,float stalk,float feed,float run,float steer,float alive) =>
            (Max(watch,stalk)*build.Swivel*Clamp(a.Attention*1.5f,-1,1)+22*steer*(1-watch)*alive)*(1-.45f*run)+
            (1-feed)*(1-stalk)*(1-.6f*a.Rest)*alive*(a.Predator?34*(1-run):17*(1-walk)*(1-watch))*a.Gaze.Sway;

        internal static float Yaw(FaunaBuild build,in FaunaContact a,float look,float calm,float graze,float lips,float gesture) =>
            Lerp(look,Sign(a.Gaze.Nibble)*build.Nibble,Abs(a.Gaze.Nibble)*calm*(1-a.Rest))+Clamp(gesture,-build.Nibble,build.Nibble)+
            graze*(1-lips)*(16*a.Gaze.Sway-20*Clamp(a.Attention,-1,1));

        // The bearing of something as the watch swings to it: the sine of the angle
        // ahead, and all the way to that side for whatever is behind.
        internal static float Aside(Vector2 direction,Vector2 aim)
        {
            float side=direction.y*aim.x-direction.x*aim.y;
            return Vector2.Dot(direction,aim)<0?(side<0?-1:1):side;
        }

        internal const float Muzzle=.94f; // Cosine of the part that its own face and the grass take away

        // How well this animal makes out something over there, as a share of its
        // reach. Nought is not at all. Stir is how much the thing moves, from 0 to 1.
        internal static float See(in FaunaContact a,Vector2 to,float stir)
        {
            var eyes=FaunaTemper.Of(a.Species);
            float c=Vector2.Dot(a.Gaze.Facing,to)/Max(.01f,to.magnitude);
            if(c<=eyes.Rim || a.Gaze.Bow>.5f && c>Muzzle && !a.Predator) return 0;
            return Lerp(1,.62f*stir,(eyes.Core-c)/(eyes.Core-eyes.Rim))*Clear(in a);
        }

        // What a lowered head and heavy lids leave of the reach.
        internal static float Clear(in FaunaContact a) => (1-(a.Predator?.2f:.4f)*a.Gaze.Bow)*(1-.75f*a.Gaze.Shut);

        // The height of the eyes above the stance.
        internal static float Eye(in FaunaContact a)
        {
            var build=FaunaModels.Build(a.Species);
            return a.Scale*(Lerp(build.Head.y,build.Crop+.2f,a.Gaze.Bow)-.5f*(build.KneelBy+build.SitBy)*a.Rest-(a.Predator?FaunaBuild.Creep*a.Vigilance:0));
        }
    }
}
