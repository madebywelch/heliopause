using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Gloves on the skin of a ship. A hand stays where it was put while the body
    // goes past it, then lifts and reaches ahead. In the metres of that ship's deck.
    internal sealed class HullHands
    {
        struct Palm { internal Vector3 At, From, Out; internal bool Moving; }
        readonly Palm[] palms=new Palm[2];
        internal float Weight { get; private set; }

        // Way is where the climb is heading, or zero for someone who only holds on.
        internal void Tick(HullShape hull,RainContact plating,Vector3 waist,Quaternion wear,Vector3 way,
            float cadence,bool holding,float dt)
        {
            bool fresh=Weight==0;
            Weight=MoveTowards(Weight,holding?1:0,dt/.35f);
            if(!holding) return;
            for(int i=0;i<2;i++)
            {
                ref var palm=ref palms[i];
                float side=i==0?-1:1, phase=Repeat(cadence+(i==0?.5f:0),1);
                var shoulder=waist+wear*new Vector3(side*.224f,.343f,0);
                var goal=Rest(hull,plating,shoulder+wear*new Vector3(side*.05f,.12f,0)+way*.32f,out var outward);
                if(fresh) { palm=new Palm { At=goal, Out=outward }; continue; }
                bool lift=way!=Vector3.zero && phase>.62f;
                if(lift && !palm.Moving) palm.From=palm.At;
                palm.Moving=lift;
                if(lift)
                {
                    float t=(phase-.62f)/.38f;
                    palm.At=Vector3.Lerp(palm.From,goal,SmoothStep(0,1,t))+outward*(.06f*Sin(PI*t));
                }
                // Out of reach after a turn. Slide back to where the arm can hold.
                else if((palm.At-shoulder).sqrMagnitude>.62f*.62f) palm.At=Vector3.MoveTowards(palm.At,goal,1.6f*dt);
                palm.Out=Vector3.Slerp(palm.Out,outward,1-Exp(-9*dt));
            }
        }

        // The measured sections are flat and the plating is not, so the palm goes
        // on the plating wherever that is known.
        static Vector3 Rest(HullShape hull,RainContact plating,Vector3 from,out Vector3 outward)
        {
            float gap=hull.Nearest(from,out outward);
            var at=from-outward*gap;
            return plating && plating.Plate(at+outward*.35f,at-outward*.45f,out var hit) ? hit.point : at;
        }

        // Fingers lie along the hull, the way the body points.
        internal void Lay(SuitRig rig,Vector3 deck,Quaternion turn,Quaternion wear)
        {
            if(Weight==0) { rig.Bare(); return; }
            float hold=SmoothStep(0,1,Weight);
            for(int i=0;i<2;i++)
                rig.Press(i==0,deck+turn*palms[i].At,turn*palms[i].Out,turn*wear*Vector3.up,hold);
        }
    }
}
