using System;
using Unity.Mathematics;

namespace Heliopause
{
    internal sealed partial class LifeLake
    {
        // One clock for both shores. Positive speed is rising water at the set end.
        internal readonly struct Breath
        {
            internal readonly bool SetOut,Dying;
            internal readonly float Draught;
            internal readonly double Start,Peak,Turn;

            internal Breath(double speed,double best,double start,double peak,double turn,double epoch)
            {
                (Start,Peak,Turn)=(start,peak,turn);
                SetOut=speed>0;
                Draught=best>0?(float)Math.Min(1,Math.Abs(speed)/best):0;
                Dying=epoch>peak && Draught<.28f;
            }

            internal bool Out(bool set) => set==SetOut;
        }

        Breath breath;
        double recall=double.NaN;

        // A visitor arriving halfway through the retreat sees the same procession.
        internal double Recall()
        {
            if(!double.IsNaN(recall)) return recall;
            double lo=breath.Peak,hi=breath.Turn;
            while(hi-lo>.01)
            {
                double mid=(lo+hi)*.5;
                if(Math.Abs(Speed(mid))<.28*bestSpeed) hi=mid;
                else lo=mid;
            }
            return recall=hi;
        }
        double sampled=double.NaN,bestSpeed;
        double3 up,towardSet;

        double Level(double epoch)
        {
            var offset=BinarySystem.Separation(Home,2,epoch);
            double d=math.length(offset),ratio=OceanWorld.RadiusOf(Home)/d;
            var u=offset/d;
            return 3*BinarySystem.Mu(2)/BinarySystem.Mu(Home)*ratio*ratio*ratio*
                math.dot(u,up)*math.dot(u,towardSet)*(.5*Width);
        }

        double Speed(double epoch)
        {
            double a=Math.Max(0,epoch-10),b=Math.Min(Ephemeris.End,epoch+10);
            return (Level(b)-Level(a))/(b-a);
        }

        // The ephemeris has finite ends. The first and last breaths can be partial.
        double Boundary(double epoch,int direction,bool rising)
        {
            double inside=epoch;
            while(true)
            {
                double outside=Math.Clamp(inside+direction*600,0,Ephemeris.End);
                if(outside==inside) return inside;
                if((Speed(outside)>0)!=rising)
                {
                    while(Math.Abs(outside-inside)>.01)
                    {
                        double mid=.5*(inside+outside);
                        if((Speed(mid)>0)==rising) inside=mid;
                        else outside=mid;
                    }
                    return .5*(inside+outside);
                }
                inside=outside;
            }
        }

        internal Breath Tide(double epoch)
        {
            if(epoch==sampled) return breath;
            if(double.IsNaN(sampled))
            {
                double radius=OceanWorld.RadiusOf(Home);
                up=Orbit.Radial(East/radius,North/radius);
                // Same tangent as Setting(), before projection onto the ground chart.
                towardSet=math.normalize(math.cross(up,BinarySystem.Pole));
            }
            sampled=epoch;
            if(epoch<0 || epoch>=Ephemeris.End) return breath=default;
            double speed=Speed(epoch);
            double start=breath.Start,turn=breath.Turn,peak=breath.Peak;
            if(epoch<start || epoch>=turn || (speed>0)!=breath.SetOut)
            {
                recall=double.NaN;
                start=Boundary(epoch,-1,speed>0);
                turn=Boundary(epoch,1,speed>0);
                // Between adjacent slack waters the speed has one crest.
                double lo=start,hi=turn;
                while(hi-lo>1)
                {
                    double third=(hi-lo)/3;
                    if(Math.Abs(Speed(lo+third))<Math.Abs(Speed(hi-third))) lo+=third;
                    else hi-=third;
                }
                peak=.5*(lo+hi);
                bestSpeed=Math.Abs(Speed(peak));
            }
            return breath=new Breath(speed,bestSpeed,start,peak,turn,epoch);
        }
    }
}
