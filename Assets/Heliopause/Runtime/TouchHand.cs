using System;
using UnityEngine;
using static UnityEngine.Mathf;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // A free hand goes to a control, the right one if it can. It lays its
    // fingertips on the glass and lets go. The control waits for the touch, which is
    // a sixth of a second, and no longer: whatever breaks the reach off answers too.
    internal sealed class TouchHand
    {
        const float Out=.17f, Rest=.08f, Back=.32f;
        internal const float Whole=Out+Rest+Back;
        // How far the wrist gets from the shoulder. He leans into it, which only the
        // arm shows, because the eye must not move. Further off the hand stops short.
        const float Arm=.98f;
        internal const float Step=.4f;
        readonly Expedition game;
        readonly HeldTools tools;
        readonly CellHands hands;
        readonly Mesh glove=ToolGrip.MakeGlove(Glove.Shape.Flat);
        // The same glove as points, in the frame of the grip.
        readonly Vector3[] skin=Glove.Points(Glove.Shape.Flat,Glove.Grip(Glove.Shape.Handle).position);
        CellHands.Hand arm;
        // What is touched, in the frame of the plate, or of the world without one.
        Transform plate;
        Vector3 spot, face;
        Action answer;
        bool landed=true, falling;
        float time, drop;
        int began=-1;

        internal bool Active => arm!=null;
        // Sent out in this very frame.
        internal bool Reaching => !landed && began==Time.frameCount;
        // Which hand is out: 1 right, -1 left, 0 none.
        internal float Side => arm?.Side??0;

        internal TouchHand(Expedition game,HeldTools tools,CellHands hands)
        {
            this.game=game;
            this.tools=tools;
            this.hands=hands;
        }

        // At least one hand has nothing to do.
        bool Free
        {
            get
            {
                var kit=game.Pack;
                return Inventory.OnFoot(game) && !kit.Open && !kit.Scoped && !game.Feet.Climbing && !game.CraneInHand &&
                    game.Walk is null or { State:Spacewalk.Phase.Aboard } && !game.Cells.Grasp(out _) &&
                    game.Freight?.CarriedBy(game.FreightPeer)==null && kit.Held is not (Tool.Builder or Tool.Kit or Tool.Fitting or Tool.Mover);
            }
        }

        internal void Begin(RaycastHit hit)
        {
            var on=hit.collider.transform;
            Begin(on,on.InverseTransformPoint(hit.point),on.InverseTransformDirection(hit.normal));
        }

        // False when no hand can go. Whatever is touched then answers by itself.
        internal bool Begin(Transform on,Vector3 at,Vector3 outward)
        {
            Land();
            if(!Free) return false;
            var eye=game.eyes.transform;
            var world=on ? on.TransformPoint(at) : at;
            bool full=tools.Visible || game.Pack.Held!=Tool.None || game.Cells.Held!=null || game.Home?.Carried!=null;
            var next=full || eye.InverseTransformPoint(world).x<-.05f ? hands.Left() : hands.Right;
            if(!next.Grip.Wrist) return false;
            if(next!=arm)
            {
                End();
                tools.StopWipe();
                arm=next;
                arm.Lent=true;
                arm.Grip.Wear(glove);
            }
            (plate,spot,face)=(on,at,outward);
            (time,drop,falling,landed,began)=(0,1,false,false,Time.frameCount);
            game.Crew?.Get<CrewTouch>()?.Begin(world,on ? on.TransformDirection(outward) : outward,arm.Side<0);
            return true;
        }

        // How far the hand has come after so many seconds, from 0 to 1.
        internal static float Raised(float time)
        {
            float left=1-Clamp01(time/Out);
            return (1-left*left)*(1-SmoothStep(0,1,(time-Out-Rest)/Back));
        }

        // What the touch sets going. At once if no hand went out in this frame.
        internal void Then(Action what)
        {
            if(landed || began!=Time.frameCount) what();
            else answer+=what;
        }

        void Land()
        {
            if(landed) return;
            landed=true;
            TouchPlate.Land();
            var what=answer;
            answer=null;
            what?.Invoke();
        }

        internal void End()
        {
            Land();
            if(arm==null) return;
            arm.Grip.Pose(0,0,1);
            arm.Grip.Wear(null);
            arm.Lent=false;
            arm=null;
        }

        internal void Tick(float dt)
        {
            if(arm==null) return;
            if(!Free) { End(); return; }
            var eye=game.eyes.transform;
            var body=game.transform;
            var at=plate ? plate.TransformPoint(spot) : spot;
            var into=-(plate ? plate.TransformDirection(face) : face).normalized;
            // Nobody reaches behind himself. Who walks on takes his hand along.
            if(eye.InverseTransformPoint(at).z<.05f || Vector3.Dot(at-eye.position,into)<.12f) falling=true;
            time+=Min(dt,.05f);
            if(time>=Out || falling) Land();
            // The answer may have put him somewhere else.
            if(arm==null) return;
            if(falling) drop=Max(0,drop-dt/.14f);
            if(drop==0 || time>=Whole) { End(); return; }
            float raised=Raised(time)*SmoothStep(0,1,drop);

            // Fingers ahead and up, the pads towards the glass.
            float side=arm.Side;
            var up=Vector3.ProjectOnPlane(body.up,into);
            up=up.sqrMagnitude>.01f ? up.normalized : Vector3.ProjectOnPlane(body.forward,into).normalized;
            var fingers=(.78f*into+.60f*up-.16f*side*Vector3.Cross(up,into)).normalized;
            var palm=Vector3.ProjectOnPlane(into,fingers).normalized;
            var turn=Quaternion.LookRotation(fingers,Vector3.Cross(fingers,-side*palm));
            var goal=at-into*.001f-turn*Foremost(Quaternion.Inverse(turn)*into,side);
            var wrist=turn*new Vector3(side*ToolGrip.Cuff.x,ToolGrip.Cuff.y,ToolGrip.Cuff.z);
            var shoulder=arm.Grip.Elbow.parent.position;
            // The eye stays level while the knees and leading boot close the gap.
            var low=Clamp(Vector3.Dot(shoulder-goal-wrist,body.up),0,.405f);
            shoulder-=body.up*low;
            goal=shoulder+Vector3.ClampMagnitude(goal+wrist-shoulder,Arm+Step)-wrist;

            var rest=arm.Hanging(body);
            var place=Vector3.Lerp(rest.position,goal,raised);
            turn=Quaternion.Slerp(rest.rotation,turn,raised);
            // On the way the hand turns, and no finger may turn into the wall.
            if(!falling)
            {
                float deep=Vector3.Dot(place+turn*Foremost(Quaternion.Inverse(turn)*into,side)-at,into)+.001f;
                if(deep>0) place-=into*deep;
            }
            arm.Bring(body,place,turn,1,0,1,true);
        }

        // The point of the glove that is furthest along a direction in its own frame.
        Vector3 Foremost(Vector3 way,float side)
        {
            way.x*=side;
            float most=float.NegativeInfinity;
            int found=0;
            for(int i=0;i<skin.Length;i++)
            {
                float d=Vector3.Dot(skin[i],way);
                if(d>most) (most,found)=(d,i);
            }
            var p=skin[found];
            return new Vector3(side*p.x,p.y,p.z);
        }

        internal void Dispose()
        {
            // The ship is going away. Its door has nothing left to answer.
            (landed,answer)=(true,null);
            End();
            UnityEngine.Object.Destroy(glove);
        }
    }
}
