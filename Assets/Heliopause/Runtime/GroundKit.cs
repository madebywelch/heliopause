using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Where the parts of the portable pump, its tank and the portable drill sit and join.
    // Metres, Y up, the ground at zero. Nothing here needs a scene.
    static class GroundKit
    {
        internal enum Part { Pump, Caps, Coil, Strainer, Roll, Crown, Leg, HandledLeg, ChuteLeg, Foot, Drum, Chute, Head, Spindle, Table, Rod, Bit, Rack }

        internal readonly struct Join
        {
            // Out of the fitting, the way a hose leaves it.
            internal readonly Vector3 At, Out;
            internal Join(Vector3 at,Vector3 way) { At=at; Out=way.normalized; }
            internal Join From(Vector3 at,Quaternion q) => new(at+q*At,q*Out);
        }

        // Every grip is the one of a freight case, 36 by 34 mm. The first vector is the middle of
        // the palm, the second the way the bar runs.
        internal static readonly Join PumpGrip=new(new(0,.345f,0),Vector3.right);
        internal static readonly Join CoilGrip=new(new(0,.586f,0),Vector3.right);
        internal static readonly Join RollGrip=new(new(0,.232f,0),Vector3.right);
        internal static readonly Join RackGrip=new(new(0,.235f,0),Vector3.right);

        // The pump draws in at its end and pushes out at its front.
        internal static readonly Join Suction=new(new(.232f,.14f,0),Vector3.right), Outlet=new(new(.11f,.206f,.17f),Vector3.forward);
        internal const float HoseRadius=.024f, FeedRadius=.028f, LeadRadius=.006f;

        // The tank is 1.68 by 2.84 m and holds a cubic metre. Fill runs from 0 to 1.
        internal static Join TankPort(float fill) => new(new(Lerp(-.952f,-.918f,fill),Lerp(.036f,.17f,fill),0),Vector3.left);

        // The drill. Legs stand at 0, 120 and 240 degrees, the chute hangs on the first.
        internal const float Hinge=1.48f, HingeOut=.15f, Lean=20.4f, LegOpen=1.579f, LegShut=.93f;
        internal const float HeadHigh=1.225f, HeadLow=.225f, ChuckEnd=.115f, RodLength=1, TableTop=.11f;
        const float LegGrab=.60f;

        internal static Quaternion LegTurn(int leg,float open) => Quaternion.Euler(0,120*leg,0)*Quaternion.Euler(-Lean*open,0,0);
        internal static Vector3 LegTop(int leg) => Quaternion.Euler(0,120*leg,0)*new Vector3(0,Hinge,HingeOut);
        // Reach is how much longer or shorter a leg stands on uneven ground.
        internal static Vector3 LegFoot(int leg,float open,float reach=0) => LegTop(leg)+LegTurn(leg,open)*new Vector3(0,-Lerp(LegShut,LegOpen+reach,open),0);
        internal static float HeadHeight(float open,float feed) => Lerp(HeadLow,Lerp(HeadHigh,HeadLow,feed),open);
        internal static Vector3 DrumPin(float open) => LegTop(0)+LegTurn(0,open)*new Vector3(0,-.74f,.2f);
        internal static Vector3 ChutePin(float open) => DrumPin(open)+new Vector3(0,-.205f,.045f);
        internal static Quaternion ChuteTurn(float open) => Quaternion.Euler(-128*(1-open),0,0);
        // Where the ore leaves the chute, and where the middle of an ore box stands to catch it.
        internal static Vector3 ChuteLip => ChutePin(1)+new Vector3(0,-.205f,.225f);
        internal static Vector3 BoxSpot => new(0,.18f,ChuteLip.z+.085f);
        // Folded, one person carries it by the third leg. On the second the hose is in the way of
        // the hand, that grip is for setting it up.
        internal static Join DrillGrip(int leg=2) => new(LegTop(leg)+LegTurn(leg,0)*new Vector3(0,-LegGrab,.075f),Vector3.up);
        // Turns the folded drill so that this grip lies on top and runs like the one of a case.
        internal static readonly Quaternion DrillCarried=Quaternion.Euler(0,0,-90)*Quaternion.Euler(0,30,0);
        internal static Join HeadOutlet(float open,float feed) => new(new Vector3(.055f,HeadHeight(open,feed)+.205f,.055f),new(1,.12f,.8f));
        internal static Join DrumInlet(float open) => new(DrumPin(open)+new Vector3(.118f,-.045f,-.03f),new(1,.35f,-.25f));
        internal static readonly Vector3 OilLip=new(0,Hinge+.082f,.067f);
        internal static readonly Join Socket=new(new(-.06f,Hinge+.062f,-.118f),Vector3.back);
        internal static readonly Join LeadTop=new(new(.06f,Hinge-.012f,-.098f),Vector3.down);
        internal static Join LeadHead(float open,float feed) => new(new Vector3(0,HeadHeight(open,feed)+.10f,-.125f),new(0,-1,-.5f));
        internal const float FeedLength=1.15f, LeadLength=1.5f;

        // Equal links with the end directions locked to the fittings. Start from the same
        // loop every pose so a jump in feed (or loading a save) cannot flip it inside out.
        internal static void Hang(List<Vector3> path,float open,float feed,bool motor)
        {
            const int links=48;
            Join a=motor?LeadTop:HeadOutlet(open,feed), b=motor?LeadHead(open,feed):DrumInlet(open);
            float step=(motor?LeadLength:FeedLength)/links, lift=open*(1-feed);
            path.Clear();
            path.Add(a.Out);
            for(int i=1;i<links-1;i++)
            {
                float t=i/(float)(links-1), u=1-t;
                if(motor)
                {
                    // Roll the spare lead behind the head, away from the drum.
                    float wave=Sin(2*PI*t), angle=2.68f*t*t-(.95f+.65f*lift)*wave;
                    path.Add(new Vector3(-.8f*wave*t,-Cos(angle),Sin(angle)).normalized);
                }
                else
                {
                    // Lift the loop as the legs close, leaving the carrying grip clear.
                    float rise=(1-open)*(.5f-t)*5-.3f*(lift-.5f);
                    path.Add((a.Out*(u*u*u)-b.Out*(t*t*t)+new Vector3(0,rise,1)*(4*t*u)).normalized);
                }
            }
            path.Add(-b.Out);

            // For equal links the change of unit direction is step / bend radius.
            // Spread sharp bends first. The 12 mm lead needs a smaller return than
            // the ore hose at full travel. The folded hose also has less room to turn.
            float bend=step/(motor?.10f:.19f);
            Vector3 target=(b.At-a.At)*(1/step);
            for(int pass=0;pass<130;pass++)
            {
                Vector3 error=target-path[0]-path[links-1], previous=path[0];
                for(int i=1;i<links-1;i++)
                {
                    Vector3 direction=path[i];
                    if(pass<95)
                    {
                        Vector3 left=previous-direction, right=path[i+1]-direction;
                        float l=left.sqrMagnitude, r=right.sqrMagnitude;
                        float weight=.18f/Max(bend*bend,Max(l,r));
                        path[i]=(direction+(left*l+right*r)*weight).normalized;
                    }
                    previous=direction;
                    error-=path[i];
                }
                // Finish by closing the gap alone. Renormalising preserves every link.
                if(pass>=95 && error.sqrMagnitude<1e-9f) break;
                Vector3 correction=error*(1.5f/(links-2));
                if(correction.sqrMagnitude>.09f) correction=correction.normalized*.3f;
                for(int i=1;i<links-1;i++) path[i]=(path[i]+correction).normalized;
            }
            Vector3 point=a.At;
            for(int i=0;i<links;i++)
            {
                Vector3 direction=path[i];
                path[i]=point;
                point+=direction*step;
            }
            path.Add(b.At);
        }
    }
}
