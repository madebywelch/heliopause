using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Aboard a capsized ship the deck hangs overhead, and every sill, bunk and
    // cabinet is a wall. Space takes hold of the edge the pilot looks at and pulls
    // up onto it, along a way that a crouched body fits through from end to end.
    public sealed partial class Footing
    {
        // Metres a second along the way, and how long Space is held for the next edge.
        const float Pull=1.55f, Patience=.4f;
        GravityMotor.Hold edge=new(new()), seen=new(new());
        // The part of the way under way, -1 for none.
        int leg=-1;
        float looked, held, grip;
        Vector3 pulled, clear;
        internal bool EdgeInReach { get; private set; }

        bool PullsUp(Vector3 travel,bool pressed,bool holding,bool supported,bool control,float dt)
        {
            // Whoever is put somewhere else has let go.
            if(leg>=0 && (body.position-pulled).sqrMagnitude>.01f) LetGoOfEdge();
            if(!OverSill && !BoardSwift(travel,supported,dt) && !InDoorway(travel,dt) && !SkyDoor(travel) &&
                (!game.steps.Overturned || motor.enabled || game.Outside && !AtLintel()))
            {
                LetGoOfEdge();
                EdgeInReach=UnderDoor();
                if(!EdgeInReach || !(pressed || holding)) return false;
                EdgeInReach=false;
                sill=sky=true;
                leg=0;
                game.sounds.Scrape(.4f);
            }
            if(leg<0) Seek(travel,pressed,holding,supported,dt);
            if(leg<0) { if(!motor.enabled) StayOut(); return false; }
            motor.enabled=false;
            Climbing=true;
            Grounded=sliding=driven=false;
            momentum=Vector3.zero;
            VerticalSpeed=Pace=0;
            airTime+=dt;
            Resize(Mathf.MoveTowards(stance,1,dt/.14f));
            gait=Mathf.MoveTowards(gait,0,dt/.2f);
            airborne=Mathf.Lerp(airborne,1,1-Mathf.Exp(-15*dt));
            knees.Tick(0,dt);
            Follow(dt);
            if(suit) rig.Pose(phase,direction,stride,Mathf.SmoothStep(0,1,gait),0,stance,airborne,false,knees.Step-1.5f*knees.Bend,breath:game.Visor.Lungs.Swell);
            Grasp(dt);
            if(control) game.eyes.transform.localPosition=new(0,1.62f-(StandingHeight-motor.height)+knees.Step-1.5f*knees.Bend*game.Settings.Motion,.11f+stance*.065f);
            pulled=clear=body.position;
            if(leg<edge.Way.Count) return true;
            LetGoOfEdge();
            Climbing=false;
            return true;
        }

        // A bank can block the lower tread while leaving a knee-high lip.
        // Keep walking into that lip to take it just like an edge on shore.
        const float SillDelay=.12f;
        float againstSill,lastPush;
        // The sill check is shorter than a tap. Show only the climb it commits to.
        float climbLength,climbed;
        internal float BoardingProgress => boarding && climbLength>0 ? Mathf.Clamp01(climbed/climbLength) : 0;
        bool BoardSwift(Vector3 travel,bool supported,float dt)
        {
            var p=body.position;
            var door=game.ObservedHull.Entry;
            float gap=p.x*door.Out-door.Seal;
            if(!supported || motor.enabled || !game.Outside || !game.steps.BareSill(p) ||
                gap is <0 or >.45f || p.y>=-stepOffset || p.y < -Reachable ||
                travel.x*door.Out>0 || Pace>.4f)
            {
                againstSill=0;
                return false;
            }
            if(travel.x*door.Out>-.5f)
            {
                if(!Hands.CanResume(againstSill,lastPush,SillDelay/4)) againstSill=0;
                return false;
            }
            lastPush=Time.time;
            againstSill+=dt;
            if(againstSill<SillDelay) return false;
            againstSill=0;
            // SwiftPlan's sill ends 6 cm inside the seal. Land a full boot
            // behind it, still on the line the player walked.
            var inward=Vector3.left*door.Out;
            var lip=new Vector3((door.Seal-.06f)*door.Out,0,p.z);
            var stand=lip+inward*motor.radius+Vector3.up*.04f;
            float bent=StandingHeight-CrouchDrop;
            if(!gravityMotor.Free(stand,bent) || !gravityMotor.Route(p,stand,inward,bent,edge.Way)) return false;
            edge.Lip=lip;
            edge.Out=Vector3.up;
            edge.Ahead=inward;
            leg=0;
            climbed=climbLength=0;
            var from=p;
            foreach(var point in edge.Way)
            {
                climbLength+=Vector3.Distance(from,point);
                from=point;
            }
            sill=boarding=true;
            sky=false;
            game.sounds.Scrape(.4f);
            return true;
        }

        // Earth stands in the open side door of a wreck. Whoever walks against it climbs
        // onto it, crouched under the lintel, with the deck's own down until he is there.
        bool sill, boarding;
        float pushed;
        internal bool OverSill => sill && leg>=0;
        bool InDoorway(Vector3 travel,float dt)
        {
            var door=game.ObservedHull.Entry;
            sky=false;
            sill=motor.enabled && !game.Outside && game.Local.Embedded && !game.Crew.Visiting && game.steps.WalkedThrough &&
                !game.steps.Overturned && game.HatchAperture>.9f && body.position.x*door.Out>door.Seal-.75f && Mathf.Abs(body.position.z-door.Z)<.6f;
            if(sill && travel.x*door.Out>.3f) leaving=Time.time;
            pushed=sill && travel.x*door.Out>.3f && Pace<.4f ? pushed+dt : 0;
            return sill;
        }

        // A bank in the doorway leaves less than a man's height under the lintel. Whoever
        // walks at the gap bends down for it, and stays down until he is through.
        float bowed;
        bool StoopsThrough(Vector3 travel,float dt)
        {
            bowed=Mathf.Max(0,bowed-dt);
            var door=game.ObservedHull.Entry;
            float x=body.position.x*door.Out-door.Seal;
            if(!game.Local.Embedded || game.Crew.Visiting || !game.steps.WalkedThrough || game.steps.Overturned || game.HatchAperture<.9f ||
                x is <-.8f or >1 || Mathf.Abs(body.position.z-door.Z)>.65f) { bowed=0; return false; }
            if(travel.sqrMagnitude<.01f) return bowed>0;
            var from=body.position+body.up*.1f;
            var to=from+travel.normalized*.45f;
            float bent=StandingHeight-CrouchDrop;
            if((!gravityMotor.Free(from,StandingHeight) || !gravityMotor.Free(from,to,StandingHeight)) &&
                gravityMotor.Free(from,bent) && gravityMotor.Free(from,to,bent)) bowed=.4f;
            return bowed>0;
        }

        // The side door of a wreck looks at the sky. Out of it down is back into the cabin,
        // so whoever walks on goes hand over hand: to the middle of the opening, up out of it
        // and over the nearest side. Down stays gravity's until he stands on the hull.
        // Only on the way out: whoever comes back over the hull drops in.
        bool sky;
        float leaving=float.NegativeInfinity;
        bool SkyDoor(Vector3 travel)
        {
            var door=game.ObservedHull.Entry;
            var p=body.position;
            var outward=Vector3.right*door.Out;
            float x=p.x*door.Out-door.Seal;
            if(!game.Outside || Time.time-leaving>.25f || !game.Local.Embedded || game.Crew.Visiting || !game.steps.WalkedThrough || game.HatchAperture<.9f || travel.sqrMagnitude<.01f ||
                Vector3.Dot(outward,body.up)<.6f || x is <-.1f or >.5f || Mathf.Abs(p.z-door.Z)>.7f || p.y is <-.2f or >2.2f) return false;
            var middle=new Vector3(p.x,1.05f,door.Z);
            var ahead=Vector3.ProjectOnPlane(travel,body.up).normalized;
            foreach(float turn in new[]{0,60,-60,120,-120,180f})
            {
                var way=Quaternion.AngleAxis(turn,body.up)*ahead;
                if(!gravityMotor.Rim(middle,way,StandingHeight-CrouchDrop,edge.Way,out edge.Lip,out edge.Out)) continue;
                edge.Ahead=way;
                leg=0;
                sky=sill=true;
                game.sounds.Scrape(.4f);
                return true;
            }
            return false;
        }

        // On her roof the lintel is an edge like any other inside.
        bool AtLintel()
        {
            if(!game.steps.WalkedThrough || game.Crew.Visiting || game.HatchAperture<.9f) return false;
            var door=game.ObservedHull.Entry;
            var p=body.position;
            return Mathf.Abs(p.x*door.Out-door.Seal)<1.5f && Mathf.Abs(p.z-door.Z)<.9f &&
                Mathf.Abs(p.y-2)<HullReach;
        }

        // Space under the open door. Keep gravity down until the heels clear
        // the seal, then let the usual change to deck gravity take over.
        bool UnderDoor()
        {
            if(!game.Outside || !game.Local.Embedded || game.steps.Overturned || game.Crew.Visiting || !game.steps.WalkedThrough ||
                game.HatchAperture<.9f || motor.enabled) return false;
            var door=game.ObservedHull.Entry;
            var p=body.position;
            float depth=p.x*door.Out-door.Seal;
            if(depth<0 || depth>HullReach || Mathf.Abs(p.z-door.Z)>.9f || p.y is <-.2f or >2.3f) return false;
            var outward=Vector3.right*door.Out;
            if(Vector3.Dot(outward,body.up)>-.6f || Vector3.Dot(game.eyes.transform.forward,body.up)<.45f) return false;
            var middle=new Vector3(door.Seal*door.Out,1.05f,door.Z);
            var below=middle+outward*depth;
            var inside=middle-outward*.65f-Vector3.up*.55f;
            float bent=StandingHeight-CrouchDrop;
            if(!gravityMotor.Free(below,bent) || !gravityMotor.Free(p,below,bent) ||
                !gravityMotor.Free(below,middle,bent) || !gravityMotor.Free(middle,inside,bent) || !gravityMotor.Free(inside,bent)) return false;
            edge.Way.Clear();
            edge.Way.Add(below);
            edge.Way.Add(middle);
            edge.Way.Add(inside);
            edge.Lip=middle-Vector3.up*.9f;
            edge.Out=-outward;
            edge.Ahead=Vector3.down;
            return true;
        }

        // Between a slope and a wall that leans over it a sweep can start inside the
        // wall and miss it. The body goes back to where it last had room.
        void StayOut()
        {
            if(gravityMotor.Free(body.position,motor.height)) clear=body.position;
            else if((body.position-clear).sqrMagnitude<.09f && gravityMotor.Free(clear,motor.height)) body.position=clear;
        }

        void LetGoOfEdge()
        {
            if(grip>0) rig?.Bare();
            leg=-1;
            boarding=false;
            pushed=0;
            grip=held=looked=0;
            EdgeInReach=false;
        }

        bool Look(Vector3 way,ref GravityMotor.Hold found) => gravityMotor.Reach(game.eyes.transform.position,game.eyes.transform.forward,
            way,HullReach,StandingHeight-CrouchDrop,ref found);

        void Seek(Vector3 travel,bool pressed,bool holding,bool supported,float dt)
        {
            held=holding && supported ? held+dt : 0;
            if(!supported) { EdgeInReach=false; looked=0; return; }
            bool wanted=pressed || held>Patience || sill && pushed>.12f;
            looked-=dt;
            if(!wanted && looked>0) return;
            looked=.2f;
            EdgeInReach=Look(body.forward,ref seen) || wanted && travel.sqrMagnitude>0 && Look(travel,ref seen);
            if(!wanted || !EdgeInReach) return;
            (edge,seen)=(seen,edge);
            leg=0;
            held=0;
            EdgeInReach=false;
            game.sounds.Scrape(.4f);
        }

        // The way was clear a moment ago. Whatever has moved into it since, a door
        // for one, stops the pilot, who lets go.
        void Follow(float dt)
        {
            // Knees first, or the head would reach the sill before them.
            float left=Pull*dt*Mathf.SmoothStep(.15f,1,stance);
            while(left>0 && leg<edge.Way.Count)
            {
                var to=Vector3.MoveTowards(body.position,edge.Way[leg],left);
                bool leavingSkyDoor=sky && leg==0 && Vector3.Dot(body.up,game.ObservedHull.Side.Out)>0;
                if(!leavingSkyDoor && (!gravityMotor.Free(body.position,to,motor.height) || !gravityMotor.Free(to,motor.height)))
                {
                    // Still ducking under something, or stopped for good.
                    if(stance>=1) leg=edge.Way.Count;
                    return;
                }
                float distance=(to-body.position).magnitude;
                if(boarding) climbed+=distance;
                left-=distance;
                body.position=to;
                if((to-edge.Way[leg]).sqrMagnitude>1e-8f) return;
                leg++;
            }
        }

        // Both gloves flat on the edge for as long as it is in front of the chest.
        void Grasp(float dt)
        {
            bool on=Vector3.Dot(edge.Lip-body.position,body.up)>.25f;
            if(rig==null || !on && grip==0) return;
            grip=Mathf.MoveTowards(grip,on?1:0,dt/.18f);
            var side=Vector3.Cross(edge.Out,edge.Ahead).normalized;
            for(int i=0;i<2;i++)
                rig.Press(i==0,edge.Lip+edge.Ahead*.07f+side*(i==0?-.21f:.21f),edge.Out,edge.Ahead,Mathf.SmoothStep(0,1,grip));
        }
    }

    internal sealed partial class GravityMotor
    {
        // An edge inside a ship that lies on her roof, and the way of the crouched
        // body up to it: every leg of it is clear.
        internal struct Hold
        {
            internal readonly List<Vector3> Way;
            internal Vector3 Lip,Out,Ahead;
            internal Hold(List<Vector3> way) { Way=way; Lip=Out=Ahead=default; }
        }

        const float Slack=.015f, StepUp=.25f, Bump=.08f, Lift=.05f;
        readonly RaycastHit[] tops=new RaycastHit[12];
        readonly List<Vector3> tried=new();
        readonly List<(float score,Vector3 feet,RaycastHit top)> edges=new();

        internal bool Free(Vector3 feet,float height) => !Physics.CheckCapsule(feet+Up*Radius,feet+Up*(height-Radius),Radius-Slack,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);

        internal bool Free(Vector3 from,Vector3 to,float height)
        {
            var way=to-from;
            float length=way.magnitude;
            return length<1e-4f || !Physics.CapsuleCast(from+Up*Radius,from+Up*(height-Radius),Radius-Slack,way/length,length,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        // A sill, a bunk, a cabinet: whatever top the pilot looks at and can stand
        // on, higher than a step. What the boots can walk up to is no edge.
        internal bool Reach(Vector3 eye,Vector3 look,Vector3 way,float reach,float height,ref Hold hold)
        {
            way=Vector3.ProjectOnPlane(way,Up).normalized;
            if(way==Vector3.zero) return false;
            var feet=body.position;
            var side=Vector3.Cross(Up,way);
            Vector3 floor=Up,under=feet;
            if(Physics.Raycast(feet+Up*.12f,-Up,out var ground,.7f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                (floor,under)=(ground.normal,ground.point);
            edges.Clear();
            for(int s=-7;s<=7;s++)
            for(float ahead=.15f;ahead<1.7f;ahead+=.12f)
            {
                var over=feet+way*ahead+side*(s*.15f);
                int count=Physics.RaycastNonAlloc(over+Up*(reach+.05f),-Up,tops,reach-.1f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<count;i++)
                {
                    var top=tops[i];
                    if(top.distance<=0 || !WalkableFace(top) || Vector3.Dot(top.point-under,floor)<Bump) continue;
                    var stand=top.point+Up*(Radius*(1/Vector3.Dot(top.normal,Up)-1)+2*Skin);
                    if(Vector3.Dot(stand-feet,Up)>reach) continue;
                    edges.Add((Vector3.Angle(top.point-eye,look)+4*Mathf.Abs(s)+14*ahead,stand,top));
                }
            }
            edges.Sort((a,b)=>a.score.CompareTo(b.score));
            tried.Clear();
            foreach(var (_,stand,top) in edges)
            {
                if(!Free(stand,height)) continue;
                // Boots manage a low one by themselves, unless it slopes too much.
                if(Vector3.Dot(top.point-under,floor)<StepUp && Free(feet+Up*.2f,stand+Up*.2f,height)) continue;
                // Behind a wall there may be plenty of room, and no way to it.
                var there=stand+Up*.4f;
                if(Physics.Linecast(eye,there,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                    Physics.Linecast(feet+Up*Vector3.Dot(there-feet,Up),there,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                // Next to one that no way leads to is no better place.
                if(tried.Exists(p=>(p-stand).sqrMagnitude<.1f*.1f)) continue;
                if(tried.Count>=10) break;
                tried.Add(stand);
                // Square to the wall below the edge, or straight ahead without one.
                var into=way;
                var low=stand-Up*(.12f+Radius);
                if(Physics.Raycast(low-way*.9f,way,out var wall,1.2f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                {
                    var flat=-Vector3.ProjectOnPlane(wall.normal,Up).normalized;
                    if(Vector3.Dot(flat,way)>.6f) into=flat;
                }
                if(!Route(feet,stand,into,height,hold.Way)) continue;
                hold.Ahead=into;
                hold.Out=top.normal;
                hold.Lip=top.point;
                // The hands take hold where the pilot meets it first, on the sill of a
                // door if the floor behind it is the goal.
                float reached=Vector3.Dot(stand-feet,into)-.15f;
                for(float back=.04f;back<reached;back+=.04f)
                {
                    if(!Physics.Raycast(top.point-into*back+Up*.7f,-Up,out var rim,.76f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                        !WalkableFace(rim)) continue;
                    hold.Lip=rim.point;
                    hold.Out=rim.normal;
                }
                return true;
            }
            return false;
        }

        // Out of an opening in the hull onto the plates beside it.
        internal bool Rim(Vector3 from,Vector3 ahead,float height,List<Vector3> way,out Vector3 lip,out Vector3 face)
        {
            lip=face=default;
            for(float far=.9f;far<2;far+=.1f)
            {
                if(!Physics.Raycast(from+ahead*far+Up*1.6f,-Up,out var top,1.7f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    !Hull(top.collider) || !WalkableFace(top)) continue;
                var stand=top.point+Up*(Radius*(1/Vector3.Dot(top.normal,Up)-1)+2*Skin);
                var over=stand+Up*.12f;
                var high=from+Up*Mathf.Max(.12f,Vector3.Dot(over-from,Up));
                if(!Free(stand,height) || !Free(from,high,height) || !Free(high,over,height)) continue;
                (lip,face)=(top.point,top.normal);
                way.Clear();
                way.Add(from);
                way.Add(high);
                way.Add(over);
                way.Add(stand);
                return true;
            }
            return false;
        }

        // Straight up and over, or first a step to where nothing hangs above. A sill
        // in front of a lower floor behind it takes a higher swing.
        internal bool Route(Vector3 feet,Vector3 stand,Vector3 into,float height,List<Vector3> way)
        {
            // Under a wall that leans over there is not even room to lift the boots.
            var from=feet+Up*Lift;
            if(!Free(from,height)) from=feet;
            if(!Free(from,height)) return false;
            for(float swing=Lift;swing<.8f;swing+=.22f)
            {
                var above=stand+Up*swing;
                float rise=Vector3.Dot(above-feet,Up);
                if(rise<Lift) continue;
                if(!Free(above,height) || !Free(above,stand+Up*.01f,height)) return false;
                bool Over(Vector3 high)
                {
                    if(!Free(high,height) || !Free(high,above,height)) return false;
                    way.Add(high);
                    way.Add(above);
                    way.Add(stand);
                    return true;
                }
                way.Clear();
                way.Add(from);
                var straight=feet+Up*rise;
                if(Free(from,straight,height) && Over(straight)) return true;
                for(float back=.35f;back<1.5f;back+=.15f)
                {
                    var high=above-into*back;
                    if(!Free(high,height) || !Free(high,above,height)) continue;
                    // Between walls that lean, along them.
                    way.Clear();
                    way.Add(from);
                    if((high-from).magnitude<2.2f && Free(from,high,height)) return Over(high);
                    if(!Physics.CapsuleCast(high+Up*Radius,high+Up*(height-Radius),Radius-Slack,-Up,out var floor,rise+1.2f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                    var low=high-Up*Mathf.Max(0,floor.distance-Lift);
                    if((low-from).magnitude>1.3f || !Free(from,low,height)) continue;
                    way.Clear();
                    way.Add(from);
                    way.Add(low);
                    return Over(high);
                }
            }
            return false;
        }
    }
}
