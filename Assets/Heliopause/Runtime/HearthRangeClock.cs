using System;
using UnityEngine;

namespace Heliopause
{
    internal sealed partial class HearthRange
    {
        // The ephemeris supplies actual sunrise and sunset. Scale the turning
        // world to the keepers' 308-hour day, with a small error per family.
        internal float Hour(double epoch)
        {
            double globe=OceanWorld.RadiusOf(Lumen);
            var day=WorldClimate.DayAt(Lumen,East/globe,North/globe,Height,epoch);
            double hour=308*(1-day.Sunrise/day.Length)+6*Draw(50)-3;
            return Mathf.Repeat((float)hour,308);
        }

        // The eight doors never open or close together. Give the family
        // a few minutes to roll a plug, and keep its trail clear until done.
        const float Rolling=.06f;
        int Order(int trail) => ((int)(Seed&7)+3*trail)%Ways;
        float Opened(int trail) => 2+1.58f*Order(trail)+Rolling;
        float Closing(int trail) => 148+.82f*((Order(trail)+3)%Ways);
        internal float Plug(int trail,float hour)
        {
            float clear=Mathf.Min(hour-Opened(trail),Closing(trail)-hour);
            return Mathf.SmoothStep(0,1,-clear/Rolling);
        }

        // Air is released for two to three minutes. Jitter each quarter hour
        // independently by up to 145 seconds without overlapping the next.
        internal float Breath(int vent,double epoch)
        {
            double clock=epoch+900*Draw(51);
            double cycle=Math.Floor(clock/900);
            int k=unchecked(53+(int)cycle*19);
            float t=(float)(clock-cycle*900)-185-260*Draw(k)-30*Draw(k+1+vent);
            float duration=120+60*Draw(k+4+vent);
            float opening=Mathf.SmoothStep(0,1,Mathf.Min(t,duration-t)/12);
            return Mathf.Lerp(.06f,1,opening);
        }

        // A family reacts together on ten-second beats. Rebuild the same
        // shift for a late observer from the sky at the bank, not the pilot.
        // A forty-minute eclipse costs at most another 160 minutes at a
        // quarter faster. Six hours of sky comfortably span both.
        const float Recovery=.25f, LoadedSpeed=.25f;
        double sample=double.NaN,delay,lastClear;
        bool shadow;
        internal float CarryLimit => LoadedSpeed*(!shadow && delay>0?1+Recovery:1);

        double WorkTime(double now)
        {
            const double step=10, history=6*3600;
            double tick=Math.Floor(now/step)*step;
            if(tick!=sample)
            {
                if(double.IsNaN(sample) || tick<sample || tick-lastClear>history)
                {
                    delay=0;
                    shadow=false;
                    sample=lastClear=Math.Max(0,tick-history)-step;
                }
                double r=OceanWorld.RadiusOf(Lumen);
                while(sample<tick)
                {
                    sample+=step;
                    delay=shadow?delay+step:Math.Max(0,delay-step*Recovery);
                    if(delay==0) lastClear=sample;
                    var sun=SolarSystem.Surface(Lumen,East/r,North/r,Height,sample);
                    shadow=sun.Direction.y>sun.AngularRadius && sun.Visibility==0;
                }
            }
            return shadow?sample-delay:now-Math.Max(0,delay-(now-sample)*Recovery);
        }

        // A trail receives two shifts per hour. Start in trail order, then rotate
        // one member backwards at each turn. Where shifts overlap, the later
        // trails still use the previous row, so nobody can appear twice.
        internal bool Keeper(int trail,double epoch,float hour,float celsius,
            out float metres,out KeeperPose pose,out float amount,out int member)
        {
            const float inside=-1.1f;
            metres=inside;
            pose=KeeperPose.Rest;
            amount=0;
            member=-1;
            float until=Closing(trail)-hour;
            float since=hour-Opened(trail);
            if(since<=0 || until<=0) return false;

            double clock=WorkTime(epoch)+1800*Draw(61)-225*trail-140*Draw(62+trail);
            double shift=Math.Floor(clock/1800);
            float t=(float)(clock-1800*shift);
            int k=unchecked(97+(int)shift*101+trail*8);
            t-=85*Draw(k+5);
            if(t<0) return false;
            float speed=.62f+.075f*Draw(k);
            float far=lengths[trail]*(.54f+.42f*Draw(k+1));
            float outTime=(far-inside)/speed,homeTime=(far-inside)/LoadedSpeed;
            float beat=.88f+.24f*Draw(k+2);
            float bout=beat*14+4+7*Draw(k+3);
            int bouts=Mathf.FloorToInt((1030+285*Draw(k+4)-outTime-homeTime)/bout);
            float home=outTime+bout*bouts;
            if(t>=home+homeTime) return false;
            member=(trail-(int)(shift%14)+14)%14;
            if(t<outTime)
            {
                metres=inside+t*speed;
                pose=KeeperPose.Hop;
                amount=Mathf.Repeat(t/.57f,1);
            }
            else if(t>=home)
            {
                metres=far-LoadedSpeed*(t-home);
                pose=KeeperPose.Carry;
                amount=Mathf.Repeat((t-home)*LoadedSpeed/.31f,1);
            }
            else
            {
                // Three comb strokes, a half-second step, then again. Work a
                // short patch back and forth and sit between patches.
                float phase=Mathf.Repeat(t-outTime,bout)/beat;
                metres=far;
                if(phase<14)
                {
                    int row=(int)(phase/3.5f);
                    float stroke=phase-row*3.5f;
                    float step=row+Mathf.Clamp01((stroke-3)*2);
                    metres+=.32f*Mathf.Min(step,4-step);
                    pose=stroke<3?KeeperPose.Rake:KeeperPose.Hop;
                    amount=stroke<3?Mathf.Repeat(stroke,1):step-row;
                }
                else pose=KeeperPose.Sit;
            }

            // At first light they sit by the mouth. In heat they remain in
            // its shade. Shorten the journey gradually as conditions change.
            float reach=Mathf.Min(Mathf.SmoothStep(0,1,(hour-14)*4),Mathf.SmoothStep(0,1,10-celsius));
            float shade=.65f+reach*far;
            float leaving=inside+since*3600*speed;
            float returning=inside+until*3600*LoadedSpeed;
            if(metres>returning)
            {
                metres=returning;
                pose=returning<.65f?KeeperPose.Plug:KeeperPose.Carry;
                amount=pose==KeeperPose.Plug?Mathf.Repeat(t/2.3f,1):Mathf.Repeat(-metres/.31f,1);
            }
            if(metres>shade || reach==0 && pose==KeeperPose.Carry)
            {
                metres=Mathf.Min(metres,shade);
                pose=KeeperPose.Sit;
                amount=0;
            }
            if(metres>leaving)
            {
                metres=leaving;
                pose=KeeperPose.Hop;
                amount=Mathf.Repeat(since*3600/.57f,1);
            }
            // The real hour still controls doors, heat and the vent watch.
            if(shadow && pose!=KeeperPose.Plug)
            {
                pose=pose==KeeperPose.Carry?KeeperPose.Hold:KeeperPose.Sit;
                amount=0;
            }
            return true;
        }
    }
}
