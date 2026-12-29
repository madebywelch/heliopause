using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The look of each act: where neck, face, tail and forehand would like to
    // be, a given time into it. FaunaMotion eases towards these and never blends
    // positions, so no limb changes length on the way from one to the next.
    // Everything follows from the published pose, so all players see the same.
    internal static class FaunaGestures
    {
        const float Tau=2*PI;
        internal const float FanLip=.2f; // A grazer's lips never want to be this high for anything but a fan

        // A swell from 0 to 1 and back over the span from a to b.
        static float Bell(float a,float b,float t) => t<=a || t>=b?0:Sin(PI*(t-a)/(b-a));
        static float Rise(float a,float b,float t) => SmoothStep(0,1,(t-a)/(b-a));

        // The bearing of what it attends to, in degrees off its own line.
        static float Aside(in FaunaContact a) => a.Focus==Vector2.zero?0:
            Atan2(a.Direction.y*a.Focus.x-a.Direction.x*a.Focus.y,Vector2.Dot(a.Direction,a.Focus))*Rad2Deg;

        // How deep a drinker is in its draught: down, a dozen swallows, up to
        // breathe and look round, down again.
        internal static float Sip(in FaunaContact a,out float draught)
        {
            float period=12+(a.Id%7);
            draught=Repeat(a.ActAge,period);
            return Rise(0,1.1f,draught)*(1-Rise(period-3.6f,period-3,draught));
        }

        internal static FaunaGesture Of(in FaunaContact a)
        {
            var g=new FaunaGesture();
            if(a.Dead || a.Running) return g;
            // Lips hold the edge of a tall leaf instead of searching the roots.
            if(a.Act==FaunaAct.Graze && a.Lip>=FanLip)
                return new FaunaGesture {Reach=true,LipHeight=a.Lip,Jaw=2.5f+2.5f*Sin(a.ActAge*Tau*1.4f)};
            if(FaunaModels.Build(a.Species).Acts?.Invoke(a.Act,a.ActAge) is {} own) return own;
            float t=a.ActAge,odd=(a.Id&63)*.1f,side=(a.Id&2)==0?-1:1;
            float aside=Clamp(Aside(in a),-150,150);
            switch(a.Act)
            {
                case FaunaAct.Drink:
                {
                    float down=Sip(in a,out float draught);
                    g.Reach=down>.02f;
                    g.LipHeight=Lerp(.62f,a.Lip,down);
                    // The upper lip works the water. Then the head hangs and drips.
                    g.Jaw=2.4f*down*Max(0,Sin(draught*Tau*.95f));
                    g.Face=9*(1-down);
                    g.NeckYaw=(1-down)*26*Sin(t*.9f+odd);
                    g.Neck=-5*(1-down);
                    break;
                }
                case FaunaAct.Wade:
                {
                    // The nose goes under and sweeps. Up again to swallow.
                    float cycle=Repeat(t+odd*3,15),down=Rise(0,1.2f,cycle)*(1-Rise(11,12.2f,cycle));
                    g.Reach=down>.02f;
                    g.LipHeight=Lerp(.6f,a.Lip,down);
                    g.NeckYaw=down*15*Sin(t*.8f+odd);
                    g.Jaw=3*Max(0,Sin(t*Tau*.8f));
                    g.Face=-4*down;
                    break;
                }
                case FaunaAct.Lick:
                    g.Reach=true;
                    g.LipHeight=.05f+.03f*Sin(t*4.2f);
                    g.NeckYaw=10*Sin(t*.7f+odd);
                    g.Jaw=5+4*Sin(t*Tau*.9f);
                    break;
                case FaunaAct.Nurse:
                    if(a.Maturity<1)
                    {
                        // Down on its wrists, head under and up, a hard bump
                        // now and then to bring the milk, the tail going.
                        float beat=Repeat(t+odd,4.2f),bump=Bell(0,.34f,beat)+.7f*Bell(.42f,.72f,beat);
                        g.Kneel=.62f*Rise(0,1.1f,t);
                        g.Reach=true;
                        g.LipHeight=a.Lip+.10f*bump/Max(.3f,a.Scale);
                        g.Lean=.5f*bump;
                        g.Face=-16;
                        g.Jaw=4+3*Sin(t*Tau*1.6f);
                        g.Tail=16+13*Sin(t*Tau*2.3f)*Rise(.2f,.8f,Sin(t*.9f+odd));
                    }
                    else
                    {
                        // She looks round at it, breathes it in, looks away.
                        float turn=Rise(-.15f,.35f,Sin(t*.42f+.6f));
                        g.NeckYaw=turn*Clamp(aside==0?side*96:Sign(aside)*104,-104,104);
                        g.Neck=9*turn;
                        g.Face=15*turn;
                        g.Lean=.12f;
                    }
                    break;
                case FaunaAct.Nuzzle:
                    g.Neck=7+4*Sin(t*1.3f+odd);
                    g.NeckYaw=aside+13*Sin(t*1.9f+side)+9*side;
                    g.Face=4+8*Sin(t*1.4f+odd);
                    g.Lean=.22f+.1f*Sin(t*1.9f);
                    g.Jaw=2;
                    break;
                case FaunaAct.Play:
                    g.Neck=-10;
                    g.Tail=22;
                    g.Face=-4+7*Sin(t*3.1f);
                    g.Crest=.3f;
                    break;
                case FaunaAct.Display:
                    // As tall and as deep as it can be, seen from the side.
                    g.Neck=-13+3*Sin(t*.6f+odd);
                    g.Face=13;
                    g.NeckYaw=-.18f*aside+7*Sin(t*.5f+odd);
                    g.Crest=1;
                    g.Swell=1;
                    g.Tail=13;
                    break;
                case FaunaAct.Parallel:
                    g.Neck=-9;
                    g.Face=15;
                    g.NeckYaw=-.16f*aside; // Eyes on the rival, head held away
                    g.Crest=.9f;
                    g.Swell=.7f;
                    g.Tail=8;
                    break;
                case FaunaAct.Shove:
                {
                    // Forehead to forehead. The weight comes in heaves.
                    float heave=.5f+.5f*Sin(t*2.3f+odd);
                    g.Neck=30;
                    g.Face=40;
                    g.NeckYaw=6*Sin(t*3.7f+odd);
                    g.Lean=.75f+.55f*heave;
                    g.Crest=.8f;
                    g.Tail=6+8*heave;
                    break;
                }
                case FaunaAct.Clash:
                    // The clock starts again at each blow.
                    if(t<1.7f)
                    {
                        float knock=Bell(-.05f,.62f,t);
                        g.Rear=.42f*knock;
                        g.Neck=24-34*knock;
                        g.Face=32-30*knock;
                        g.NeckYaw=13*Sin(t*19)*Bell(.35f,1.5f,t);
                        g.Lean=-.8f*knock;
                    }
                    else (g.Neck,g.Face,g.Lean)=(27,36,.5f);
                    g.Crest=1;
                    g.Tail=9;
                    break;
                case FaunaAct.Mark:
                {
                    // Horns and cheeks into the turf, side to side.
                    float at=Rise(0,.9f,t);
                    g.Reach=true;
                    g.LipHeight=Lerp(.5f,.16f,at)+.07f*Sin(t*2.9f);
                    g.NeckYaw=at*25*Sin(t*2.2f+odd);
                    g.Face=12+10*Sin(t*2.2f+odd+1);
                    g.Lean=.2f;
                    g.Crest=.35f;
                    break;
                }
                case FaunaAct.Call:
                {
                    float cry=Rise(.15f,.5f,t)*(1-Rise(1.7f,2.3f,t));
                    g.Neck=-15*cry;
                    g.Face=-17*cry;
                    g.Jaw=15*cry*(.8f+.2f*Sin(t*22));
                    g.Swell=.5f*cry;
                    break;
                }
                case FaunaAct.Limp:
                    // The head goes up as the bad foot comes down.
                    g.Neck=8-12*Cos(a.Phase);
                    g.Lean=.35f*Cos(a.Phase+.5f);
                    g.Face=6;
                    g.NeckYaw=.35f*Clamp(aside,-120,120);
                    g.Tail=-4;
                    break;
                case FaunaAct.Stand:
                {
                    // Down to it once or twice. Mostly it only stands.
                    float sniff=Rise(.35f,.8f,Sin(t*.33f+odd));
                    g.Neck=19+15*sniff;
                    g.Face=10+6*sniff;
                    g.Tail=-5;
                    break;
                }
                case FaunaAct.Ring:
                    g.Neck=17+4*Sin(t*.8f+odd);
                    g.Face=24+5*Sin(t*.7f);
                    g.NeckYaw=.4f*Clamp(aside,-60,60)+6*Sin(t*1.1f+odd);
                    g.Crest=1;
                    g.Lean=.25f;
                    break;
                case FaunaAct.Freeze:
                    g.Neck=30*Rise(.6f,1,a.Rest);
                    g.Face=9;
                    break;
                case FaunaAct.Bask:
                    // The sail does the work. Now and then it shifts its weight.
                    g.Neck=-3+2*Sin(t*.13f+odd);
                    g.Face=-7;
                    g.Crest=.55f;
                    g.Jaw=2.5f*Rise(.5f,.9f,Sin(t*.21f+odd));
                    break;
                case FaunaAct.Court:
                    if(a.Male) (g.Neck,g.Face,g.Crest,g.Swell)=(16+4*Sin(t*1.1f),-15,.6f,.4f);
                    else (g.NeckYaw,g.Tail)=(.3f*Clamp(aside,-110,110)*Rise(0,.6f,Sin(t*.5f)),4);
                    break;
                case FaunaAct.Guard:
                    (g.Neck,g.Face,g.Crest)=(-7,7,.35f);
                    break;
                case FaunaAct.Ambush:
                    // Chin on the ground, eyes over the grass.
                    g.Neck=13;
                    g.Face=-5;
                    break;
                case FaunaAct.Drag:
                    g.Reach=true;
                    g.LipHeight=.20f+.04f*Sin(t*3.1f);
                    g.Jaw=5;
                    g.Lean=-.9f-.5f*Sin(t*3.1f);
                    break;
                case FaunaAct.Watch:
                    g.NeckYaw=.12f*Clamp(aside,-60,60);
                    break;
            }
            return g;
        }
    }
}
