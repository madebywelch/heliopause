using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Rungs as somebody meets them who climbs, in ship axes: the ladder under a crew
    // door, at sea as on land, and the one up to a deck.
    internal sealed class Rungway
    {
        // How far the body keeps from the rungs, and how far its hips hang below the
        // upper boot, in steps.
        internal const float Off=.385f, Low=.8f, Clear=.07f;
        // How far a boot is drawn back to pass a rung with its toe.
        const float Draw=.13f;
        // Lowest first. The last is the edge that one steps over, and the first is the
        // ground where a boot reaches it.
        internal readonly List<Vector3> Treads=new();
        internal bool Grounded;
        // Height of the ground below. Minus infinity over none.
        internal float Ground;
        internal Vector3 Out, Edge, Stand;
        // Two upright rails beside the way over, half their distance and their reach.
        internal Vector3 RailFoot;
        internal float Rail, RailTop, RailLane, Toe;
        // Over the shoulder of a hull he leans in, and takes the rails sooner and lower.
        internal bool Crest;
        // How far the hips keep from this one, and how wide the knees part around it.
        internal float Far=Off, Splay=.55f;
        // A bar that hands may take and boots never stand on, where there is one.
        internal Vector3? Bar;

        internal int Last => Treads.Count-1;
        // The highest place from which one steps over.
        internal float Most => Max(0,Last-1);
        internal Vector3 Across => Vector3.Cross(Vector3.up,-Out);
        internal Quaternion Facing => Quaternion.LookRotation(-Out);

        internal Vector3 At(int i) => i>=0 ? Treads[Min(i,Last)] : Grounded ? Treads[0] : Treads[0]+i*BoardingLadder.Pitch*Vector3.up;
        internal Vector3 Tread(float u)
        {
            int i=FloorToInt(u);
            return Vector3.Lerp(At(i),At(i+1),u-i);
        }

        // Where the body is with so many steps behind it.
        internal Vector3 Root(float u)
        {
            int i=FloorToInt(u);
            float hang=Lerp(Step(i),Step(i+1),u-i);
            // On the ground he stands a little farther off, clear of the ladder on a slope too.
            return Tread(u)+Out*(Far-(Crest ? .15f*Lean(u) : 0)+(Grounded ? Clear*Clamp01(1-u) : 0))+Vector3.down*Min(Low*hang,.26f);
        }
        internal float Lean(float u) => Crest ? SmoothStep(0,1,(u-Most+3)/2) : .23f;
        float Step(int i) => At(i).y-At(i-1).y;

        internal float Find(float height)
        {
            float low=0, high=Most;
            for(int i=0;i<16;i++)
            {
                float middle=.5f*(low+high);
                if(Root(middle).y<height) low=middle;
                else high=middle;
            }
            return .5f*(low+high);
        }

        // Boots and gloves take turns: from one whole number to the next the lower boot
        // passes the upper one, with the glove of the other side.
        internal (Vector3 left,Vector3 right,float swing) Boots(float u)
        {
            int i=FloorToInt(u+1e-4f);
            float t=u-i;
            // The boot on an odd step is the right one.
            bool right=(i&1)==0;
            Vector3 moving=Crest ? Swing(i,SmoothStep(0,1,InverseLerp(.08f,.80f,t))) : Pass(i,InverseLerp(.04f,.88f,t)), still=Place(i);
            var side=Across*(Crest ? .105f : .098f);
            return right ? (still-side,moving+side,t) : (moving-side,still+side,t);
        }
        Vector3 Swing(int i,float go) => Vector3.Lerp(Place(i-1),Place(i+1),go)+(Out*.075f+Vector3.up*.05f)*Sin(PI*go);

        // The toe lies on through the ladder. It is drawn off its rung, goes up before
        // the one that the other boot stands on, and comes in again over its own.
        Vector3 Pass(int i,float t)
        {
            float Part(float from,float to) => SmoothStep(0,1,InverseLerp(from,to,t));
            float Away(Vector3 p) => Vector3.Dot(p-Edge,Out);
            Vector3 from=Place(i-1), to=Place(i+1);
            // The rails stand over the outermost section. The rungs of another one may hang
            // beside those that he steps on.
            float clear=Away(RailFoot)+Toe+Draw;
            float away=Lerp(Lerp(Away(from),clear,Part(0,.30f)),Away(to),Part(.66f,1));
            var at=to+Out*(away-Away(to));
            at.y=Lerp(from.y,to.y+.02f,Part(.10f,.80f))-.02f*Part(.80f,1);
            return at;
        }
        // A sole lies on the round of the rung.
        Vector3 Place(int i) => At(Max(i,0))+(i<=0 && Grounded ? Out*(Far+Clear) : Out*Toe+(i<Last ? .014f : 0)*Vector3.up);

        internal struct Hand { internal Vector3 At, Along; internal float Shut; }

        // A glove on the rung before the eyes, or on its rail.
        internal Vector3 RailAt(bool left) => RailFoot+(left ? -Rail : Rail)*Across+(left ? 0 : RailLane)*Out;
        Hand Hold(int i,bool left)
        {
            float side=left ? -1 : 1, want=At(i).y+(Crest ? 1.1f : 1.22f);
            if(Crest ? i>=Last-3 : want>Edge.y+.02f)
            {
                var up=RailAt(left);
                up.y=Clamp(want,RailFoot.y,RailTop);
                return new Hand { At=up, Along=Vector3.up, Shut=1 };
            }
            int best=Grounded ? 1 : 0;
            for(int k=best;k<Last;k++) if(Treads[k].y<=At(i).y+1.52f) best=k;
            var on=Treads[Min(best,Last)];
            if(Bar is { } bar && bar.y>on.y && bar.y<=At(i).y+1.52f) on=bar;
            return new Hand { At=on+Across*(side*.125f), Along=Across*-side, Shut=1 };
        }

        internal (Hand left,Hand right) Hands(float u)
        {
            int i=FloorToInt(u+1e-4f);
            float t=u-i, go=SmoothStep(0,1,InverseLerp(.22f,.92f,t));
            bool left=(i&1)==0;
            Hand from=Hold(i-1,left), to=Hold(i+1,left), still=Hold(i,!left);
            Hand moving=from;
            if((from.At-to.At).sqrMagnitude>1e-6f)
            {
                moving.At=Vector3.Lerp(from.At,to.At,go)+(Out*.09f+Vector3.up*.02f)*Sin(PI*go);
                moving.Along=Vector3.Slerp(from.Along,to.Along,go).normalized;
                moving.Shut=Max(1-go*5,go*5-4);
            }
            return left ? (moving,still) : (still,moving);
        }

        // The fixed rungs up to a deck. The lower ones hang on a body that lifts in the air.
        internal static Rungway Deck(ShipPlan.Ladder ladder,float raised,float ground,Rungway w)
        {
            float side=Sign(ladder.foot.x), z=ladder.foot.z;
            w.Out=Vector3.right*side;
            w.Treads.Clear();
            float lowest=float.PositiveInfinity;
            foreach(var (y,x) in deck)
            {
                float height=y<.2f ? y+raised : y;
                // Pulled up, the lower part stands behind the staples of the hull.
                if(w.Treads.Count>0 && height-w.Treads[^1].y<.12f || y<.2f && raised>0 && height>.25f) continue;
                if(height-ground<.13f) continue;
                w.Treads.Add(new(x*side,height,z));
                lowest=Min(lowest,height);
            }
            w.Edge=new(2.44f*side,ladder.top.y,z);
            w.Stand=new(1.93f*side,ladder.top.y+.02f,z);
            w.Treads.Add(w.Edge);
            w.Rail=.32f;
            // The outer legs of the two hoops beside it.
            w.RailFoot=new(2.366f*side,ladder.top.y-.06f,z);
            w.RailTop=ladder.top.y+.60f;
            w.Crest=true;
            w.RailLane=0;
            w.Toe=.07f;
            w.Ground=ground;
            w.Grounded=lowest-ground<.62f;
            if(w.Grounded) w.Treads.Insert(0,new(w.Treads[0].x,ground,z));
            return w;
        }
        // Whether somebody whose boots are here is on these rungs.
        internal bool Carries(Vector3 boots)
        {
            if(Last<1 || Abs(Vector3.Dot(boots-Edge,Across))>.1f || boots.y<Root(0).y+.03f || boots.y>Root(Most).y+.04f) return false;
            return Abs(Vector3.Dot(boots-Root(Find(boots.y)),Out))<.1f;
        }

        // The rungs under a friend's boots, in the axes of the ship they belong to.
        internal static Rungway Under(ShipType ship,BoardingLadder ladder,Vector3 boots,Rungway spare)
        {
            if(ship.Plan==null) return null;
            if(ladder is { Rails: 1 } && ladder.Holds(boots) && ladder.Refresh(ladder.Depth(4)) is { } way && way.Carries(boots)) return way;
            if(ShipPlan.Load(ship.Plan).ladders is not { } ladders) return null;
            foreach(var fixture in ladders)
                if((boots.x-fixture.foot.x)*(boots.x-fixture.foot.x)+(boots.z-fixture.foot.z)*(boots.z-fixture.foot.z)<1 &&
                    Deck(fixture,0,float.NegativeInfinity,spare).Carries(boots)) return spare;
            return null;
        }

        // Height and distance out of each rung on the Turnstone, as her model has them.
        static readonly (float y,float x)[] deck={ (-.87f,2.815f),(-.57f,2.815f),(-.27f,2.815f),(.03f,2.815f),
            (.33f,2.743f),(.63f,2.77f),(.93f,2.77f),(1.23f,2.77f),(1.53f,2.767f),(1.81f,2.738f) };
    }

    public sealed partial class Footing
    {
        Climber climber;
        Climber Rungs => climber??=new(this);
        internal bool OnRungs => climber?.On==true;
        // Rungs before him that W takes.
        internal bool RungsAhead => climber?.Near==true && !climber.Braced;
        internal bool OnDoorLadder => OnRungs && climber.Door;

        // One hand after the other, at the pace of whoever climbs. The body is held to
        // the ship, so it goes where she goes. The head stays free.
        sealed class Climber
        {
            enum Phase { None, Take, On, Over, Turn, Back }
            // Metres a second, and what it takes to step over the edge or to turn round.
            const float Pace=.62f, Quick=1.05f, Span=.85f, Turning=.8f, Taking=.36f;
            const float Fellow=1.95f;

            readonly Footing feet;
            readonly Expedition game;
            readonly Transform body;
            readonly Rungway deck=new();
            Phase phase;
            Rungway way;
            // Which one it is: 0 the door, then the ladders of the plan.
            int which;
            // The key that took him over the edge goes on down with him until it is let go.
            bool onward, pressed, leaving;
            Vector3 pace;
            float u, t, wait, told=float.NegativeInfinity, heading, turned;
            int count, step;
            // The eyes follow the body with a little give, so no rung is felt as a knock.
            Vector3 soft;
            Vector3 from, held, leftFrom, rightFrom, eye;
            Quaternion stood, swung;
            // After the ladder has changed under him the limbs find it again.
            float settle;
            Vector3 boot0, boot1;
            Rungway.Hand hand0, hand1;

            internal bool On => phase!=Phase.None;
            internal bool Door => which==0;
            internal bool Near { get; private set; }
            // Continuing down on W should not slide the boots along an angled hull.
            internal bool Braced => Door && Near && pressed && way.Grounded;
            internal Climber(Footing feet) => (this.feet,game,body)=(feet,feet.game,feet.body);

            Rungway Way(int i)
            {
                if(i==0) return game.steps.Laddered && game.steps.LadderReady ? game.steps.Rungs() : null;
                var plan=ShipPlan.Load(game.ObservedHull.Plan);
                if(plan.ladders==null || i>plan.ladders.Length || game.steps.Overturned) return null;
                var ladder=plan.ladders[i-1];
                // Whatever is below: the ground, or nothing.
                var over=ladder.foot+new Vector3((Rungway.Off+Rungway.Clear-.3f)*Sign(ladder.foot.x),1.6f,0);
                float ground=Physics.Raycast(over,Vector3.down,out var hit,5,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ? hit.point.y : float.NegativeInfinity;
                float raised=game.Model.Rig?.Works is { } works ? .86f*works["ladders"] : 0;
                return Rungway.Deck(ladder,raised,ground,deck);
            }

            // True for as long as the rungs move him.
            internal bool Tick(Vector3 input,bool fast,bool jump,bool control,float dt)
            {
                Near=false;
                wait=Max(0,wait-dt);
                pressed&=control && input.z>.25f;
                onward&=control && input.z>.25f;
                if(phase==Phase.None)
                {
                    if(!Begin(input,fast,jump,control)) return false;
                }
                else if((body.position-held).sqrMagnitude>.04f || game.Seat!=Expedition.Station.Walking) { Leave(false); return false; }
                var next=Way(which);
                if(next==null) { Leave(true); return false; }
                way=next;
                if(count!=way.Treads.Count)
                {
                    if(phase==Phase.On) { u=way.Find(body.position.y); step=FloorToInt(u); }
                    count=way.Treads.Count;
                    settle=1;
                }
                settle=Max(0,settle-dt/.22f);
                if(jump && phase is Phase.On or Phase.Take)
                {
                    // Off, a little away from the hull. The same press is no jump as well.
                    Leave(true);
                    feet.momentum=way.Out*.7f;
                    feet.left=1;
                    return true;
                }
                var was=body.position;
                Move(control ? input : Vector3.zero,fast,dt);
                if(phase==Phase.None) return false;
                feet.Grounded=false;
                feet.Climbing=true;
                feet.VerticalSpeed=feet.airTime=0;
                feet.momentum=Vector3.zero;
                feet.driven=feet.sliding=false;
                feet.atSea=false;
                feet.Pace=(body.position-was).magnitude/dt;
                feet.Water=game.Outside ? game.Waters.Depth(body.position) : 0;
                feet.Swimming=false;
                feet.unsteady=Max(0,feet.unsteady-dt/1.4f);
                held=body.position;
                soft=Vector3.Lerp(soft,body.position,1-Exp(-13*dt));
                float lean=Lean;
                eye=Vector3.Lerp(eye,new(0,1.62f-.05f*lean,.11f+.14f*lean),1-Exp(-9*dt));
                if(control) game.eyes.transform.localPosition=eye+Quaternion.Inverse(swung)*((soft-body.position)*Give);
                return true;
            }

            float Give => phase switch { Phase.Take or Phase.Turn=>SmoothStep(0,1,t), Phase.Over=>1-SmoothStep(0,1,InverseLerp(.4f,.95f,t)), _=>1 };

            // Upright again by the time he stands behind the edge.
            float Lean => way.Lean(u)*(phase switch { Phase.Turn=>0, Phase.Take=>SmoothStep(0,1,t), Phase.Over or Phase.Back=>1-SmoothStep(0,1,InverseLerp(.25f,.8f,t)), _=>1 });

            // The way round for the body while the head looks elsewhere.
            internal bool Sway()
            {
                if(phase==Phase.None) return false;
                feet.balance.SetPositionAndRotation(body.position,swung);
                return true;
            }

            bool Begin(Vector3 input,bool fast,bool jump,bool control)
            {
                bool crossing=leaving;
                leaving=control && fast && input.z>.25f;
                if(!control || game.ObservedHull.Plan==null || game.InOrbit || game.Fall?.Active==true || game.steps.Overturned || feet.haul>=0 || feet.beaching>0) return false;
                var go=body.TransformDirection(input);
                int ladders=ShipPlan.Load(game.ObservedHull.Plan).ladders?.Length ?? 0;
                for(int i=0;i<=ladders;i++)
                {
                    // Most of the time he is nowhere near.
                    var foot=i==0 ? new Vector3(game.ObservedHull.Entry.Seal*game.ObservedHull.Entry.Out,0,game.ObservedHull.Entry.Z) : ShipPlan.Load(game.ObservedHull.Plan).ladders[i-1].top;
                    var gap=body.position-foot;
                    if(gap.x*gap.x+gap.z*gap.z>3*3 || Way(i) is not { } found) continue;
                    var at=body.position;
                    float aside=Vector3.Dot(at-found.Edge,found.Across), away=Vector3.Dot(at-found.Edge,found.Out);
                    var look=game.eyes.transform.forward;
                    look.y=0;
                    bool above=at.y>found.Edge.y-.12f;
                    if(above)
                    {
                        // Out over the sill at a walk. Whoever runs or jumps goes his own way.
                        if(at.y>found.Edge.y+.5f || Abs(aside)>.42f || away<-.40f || away>.35f || wait>0 ||
                            Vector3.Dot(go,found.Out)<.5f || found.Edge.y-found.Ground<.62f) continue;
                        if(i==0)
                        {
                            // Wait for the edge. Leave the jump its windup and the
                            // runner his stride even if he lets go of Shift.
                            leaving=fast || jump || feet.wound>=0 || feet.asked>0 || crossing && Vector3.Dot(feet.momentum,found.Out)>0;
                            if(leaving || away<0) continue;
                        }
                        if(fast || !feet.Grounded) continue;
                        if(Full()) return false;
                        Take(i,found,Phase.Turn);
                        return true;
                    }
                    float out0=Vector3.Dot(at-found.Treads[0],found.Out);
                    if(Abs(aside)>.42f || out0<-.2f || out0>.85f || Vector3.Dot(look.normalized,-found.Out)<.5f) continue;
                    // A step that the boots take by themselves, and a rung that the hands do not reach.
                    if(found.Edge.y-at.y<.30f || found.Treads[found.Grounded ? Min(1,found.Last) : 0].y-at.y>2.0f || Crowded(found,at.y,out _,out _)) continue;
                    Near=true;
                    if(wait>0 || pressed || Vector3.Dot(go,-found.Out)<.4f) return false;
                    if(Full()) return false;
                    Take(i,found,Phase.Take);
                    u=found.Find(at.y);
                    step=FloorToInt(u);
                    return true;
                }
                return false;
            }

            // Both hands are needed. A tool goes on the belt by itself.
            bool Full()
            {
                if(game.Cells?.Held==null && game.Home?.Carried==null && game.Freight?.CarriedBy(game.FreightPeer)==null) return false;
                if(Time.time>told+8) game.Remind(game.ObservedRamp!=null ? "Hands full. The ramp takes it." : "Hands full.");
                told=Time.time;
                return true;
            }

            void Take(int i,Rungway found,Phase start)
            {
                (which,way,count,phase,t)=(i,found,found.Treads.Count,start,0);
                (onward,pressed,pace)=(start==Phase.Turn,false,feet.momentum);
                Near=false;
                from=held=soft=body.position;
                stood=swung=feet.balance.rotation;
                eye=game.eyes.transform.localPosition;
                feet.slip=Vector3.zero;
                feet.motor.enabled=false;
                feet.Land();
                feet.Resize(0);
                feet.Climbing=true;
                feet.soil.Forget();
                game.Pack.Busy=true;
                (leftFrom,rightFrom)=feet.suit ? (feet.rig.Left.Sole,feet.rig.Right.Sole) : (from,from);
                settle=0;
                turned=0;
                // The shorter way round, for body and head alike.
                heading=Vector3.SignedAngle(Vector3.ProjectOnPlane(body.forward,Vector3.up),-found.Out,Vector3.up);
            }

            // Somebody else on the same rungs, over him and under him.
            bool Crowded(Rungway on,float height,out float below,out float above)
            {
                (below,above)=(float.NegativeInfinity,float.PositiveInfinity);
                if(game.Crew?.Active!=true) return false;
                foreach(var pilot in game.Crew.Pilots)
                {
                    if(pilot==game.Crew.Me || pilot.Frame.Seated || pilot.Frame.Lost || pilot.Frame.Deck!=game.Crew.Me.Frame.Deck || pilot.Frame.Grounded) continue;
                    var gap=pilot.Frame.Feet-on.Edge;
                    if(Abs(Vector3.Dot(gap,on.Across))>.4f || Vector3.Dot(gap,on.Out) is <-.5f or >1) continue;
                    float y=pilot.Frame.Feet.y;
                    if(y>=height) above=Min(above,y-Fellow);
                    else below=Max(below,y+Fellow);
                }
                return above<height || below>height;
            }

            void Move(Vector3 input,bool fast,float dt)
            {
                // Up is towards the rungs, whichever way he looks.
                float want=Abs(input.z)>.25f ? onward ? -input.z : input.z : 0;
                switch(phase)
                {
                    case Phase.Take:
                    {
                        t=Min(1,t+dt/Taking);
                        float s=SmoothStep(0,1,t);
                        body.position=Come(way.Root(u),Taking);
                        swung=Quaternion.Slerp(stood,way.Facing,s);
                        var (l,r,_)=way.Boots(u);
                        var (a,b)=way.Hands(u);
                        Show(Vector3.Lerp(leftFrom,l,s),Vector3.Lerp(rightFrom,r,s),a,b,s,s);
                        if(t==1) phase=Phase.On;
                        break;
                    }
                    case Phase.On:
                    {
                        swung=way.Facing;
                        int i=FloorToInt(u);
                        float height=Max(.12f,way.At(i+1).y-way.At(i).y), rate=(fast ? Quick : Pace)/height;
                        Crowded(way,body.position.y,out float below,out float above);
                        if(want>0 && u>=way.Most) { phase=Phase.Over; t=0; from=body.position; goto case Phase.Over; }
                        if(want<0 && u<=0)
                        {
                            // On the ground, or off the last rung.
                            Leave(!way.Grounded);
                            // Only the same forward press that carried him down
                            // needs releasing. S followed by W can go straight back up.
                            bool landed=Door && way.Grounded;
                            wait=landed ? 0 : .35f;
                            pressed=!landed || onward;
                            return;
                        }
                        // Hands and boots come to rest on a rung.
                        float goal=want>0 ? way.Most : want<0 ? 0 : u-step>.5f ? step+1 : step;
                        float next=MoveTowards(u,goal,rate*(want==0 ? .8f : Abs(want))*dt);
                        float high=way.Root(next).y;
                        if(next>u ? high<above : high>below) u=next;
                        Step();
                        body.position=way.Root(u);
                        var (l,r,_)=way.Boots(u);
                        var (a,b)=way.Hands(u);
                        Show(l,r,a,b,1,1);
                        break;
                    }
                    case Phase.Turn:
                    {
                        t=Min(1,t+dt/Turning);
                        float s=SmoothStep(0,1,t);
                        // Turnstone starts below the sill. Keep the rolling sole above
                        // it and avoid sampling the floor beyond the edge.
                        var position=Come(way.Stand,Turning);
                        if(Door) position.y=Max(position.y,way.Edge.y+.02f);
                        body.position=position;
                        swung=Quaternion.AngleAxis(heading*s,Vector3.up)*Quaternion.Slerp(stood,Quaternion.AngleAxis(-heading,Vector3.up)*way.Facing,s);
                        game.Swivel(heading*(s-turned));
                        turned=s;
                        feet.phase=Repeat(.5f+2*t,2);
                        if(t==1 && Door)
                        {
                            phase=Phase.Back;
                            Cross(t);
                            break;
                        }
                        if(feet.suit) feet.rig.Pose(feet.phase,Vector3.back,.45f,Sin(PI*t),0,0,0,!Door,0,breath:game.Visor.Lungs.Swell);
                        if(t==1) phase=Phase.Back;
                        break;
                    }
                    case Phase.Back:
                        t=Max(0,t-dt/Span);
                        Cross(t);
                        if(t==0) { phase=Phase.On; u=way.Most; step=FloorToInt(u); }
                        break;
                    case Phase.Over:
                    {
                        float before=t;
                        // Whoever lets go of the key half way still gets there.
                        t=Min(1,t+dt/Span);
                        if(before<.4f && t>=.4f) feet.boots.Rung(true,.36f);
                        Cross(t);
                        if(t<1) break;
                        Leave(false);
                        feet.momentum=body.TransformDirection(input)*.8f;
                        wait=.5f;
                        return;
                    }
                }
            }

            // To a place with the way that the legs still have.
            Vector3 Come(Vector3 to,float over)
            {
                float s=t*t*(3-2*t), carry=t*(1-t)*(1-t);
                return Vector3.Lerp(from,to,s)+pace*(over*carry);
            }

            void Step()
            {
                int now=FloorToInt(u+.2f);
                if(now==step) return;
                step=now;
                feet.boots.Rung((now&1)==0,.31f);
            }

            // Between the uppermost rung and the floor behind the edge, both ways.
            void Cross(float s)
            {
                float top=way.Most;
                var low=way.Root(top);
                var way0=way.Stand-low;
                // Out of the climb without a halt.
                float k=InverseLerp(0,.74f,s), rise=k*k*(3-2*k)+k*(1-k)*(1-k)*Min(1,Pace*Span*.74f/Max(.1f,way0.y)), along=SmoothStep(0,1,InverseLerp(way.Crest ? .26f : .16f,1,s));
                body.position=low+Vector3.up*(way0.y*rise)+new Vector3(way0.x,0,way0.z)*along;
                swung=way.Facing;
                var (l,r,_)=way.Boots(top);
                // The lower boot goes first, onto the edge, and the other one over it.
                bool leftLow=(FloorToInt(top)&1)==1;
                Vector3 lead=leftLow ? l : r, trail=leftLow ? r : l, side=way.Across*.105f;
                Vector3 onto=way.Edge-way.Out*.05f+(leftLow ? -side : side);
                Vector3 endLead=way.Stand+(leftLow ? -side : side), endTrail=way.Stand+(leftLow ? side : -side);
                endLead.y=endTrail.y=way.Edge.y+.01f;
                if(Door) onto.y=endLead.y;
                static Vector3 Arc(Vector3 a,Vector3 b,float k,float lift) => Vector3.Lerp(a,b,SmoothStep(0,1,k))+Vector3.up*(lift*Sin(PI*Clamp01(k)));
                Vector3 first;
                if(s>=.66f) first=Arc(onto,endLead,InverseLerp(.74f,1,s),.05f);
                else if(Door)
                {
                    // Draw the toe back past the rungs and lift it clear of the bar before stepping in.
                    float back=SmoothStep(0,.19f,InverseLerp(.02f,.11f,s));
                    first=Vector3.Lerp(lead+way.Out*back,onto,SmoothStep(0,1,InverseLerp(.20f,.40f,s)));
                    first.y=SmoothStep(lead.y,onto.y,InverseLerp(.06f,.25f,s))+.10f*Sin(PI*InverseLerp(.02f,.40f,s));
                }
                else first=Arc(lead,onto,InverseLerp(.02f,.40f,s),.10f);
                Vector3 second;
                if(Door)
                {
                    // Pull the trailing toe out from under the bar before lifting it over the sill.
                    static float Part(float s,float from,float to) => SmoothStep(0,1,InverseLerp(from,to,s));
                    second=Vector3.Lerp(trail+way.Out*(.12f*Part(s,.40f,.50f)),endTrail,Part(s,.58f,.94f));
                    second.y=Lerp(trail.y,endTrail.y+.04f,Part(s,.46f,.66f))-.04f*Part(s,.64f,.94f);
                }
                else second=Arc(trail,endTrail,InverseLerp(.42f,.86f,s),.16f);
                var (a,b)=way.Hands(top);
                // Up the rails with the body, and off them at the end.
                if(way.RailTop>0)
                {
                    float up=SmoothStep(0,1,InverseLerp(.05f,.45f,s));
                    Slide(ref a,-1);
                    Slide(ref b,1);
                    void Slide(ref Rungway.Hand hand,float at)
                    {
                        var to=way.RailAt(at<0);
                        to.y=way.RailTop;
                        if(!way.Crest)
                        {
                            // Open on the rail, then lift clear of its end before lowering the arm.
                            hand.Shut=1-SmoothStep(0,1,InverseLerp(.40f,.46f,s));
                            float lift=SmoothStep(0,1,InverseLerp(.44f,.58f,s));
                            to+=(Vector3.up*.22f-way.Across*(at*.16f))*lift;
                        }
                        hand.At=Vector3.Lerp(hand.At,to,up);
                        hand.Along=Vector3.Slerp(hand.Along,Vector3.up,up);
                    }
                }
                Show(leftLow ? first : second,leftLow ? second : first,a,b,1,1-SmoothStep(0,1,InverseLerp(.58f,.84f,s)));
            }

            void Show(Vector3 left,Vector3 right,Rungway.Hand a,Rungway.Hand b,float bend,float grasp)
            {
                float s=SmoothStep(0,1,settle);
                if(settle>0 && settle<1)
                {
                    left=Vector3.Lerp(left,boot0,s);
                    right=Vector3.Lerp(right,boot1,s);
                    a.At=Vector3.Lerp(a.At,hand0.At,s);
                    b.At=Vector3.Lerp(b.At,hand1.At,s);
                }
                (boot0,boot1,hand0,hand1)=(left,right,a,b);
                feet.balance.SetPositionAndRotation(body.position,swung);
                if(feet.suit) feet.rig.Climb(Vector3.zero,Quaternion.identity,left,right,a,b,bend,grasp,Lean,way.Splay,game.Visor.Lungs.Swell);
            }

            internal void Leave(bool falling)
            {
                if(phase==Phase.None) return;
                var late=(soft-body.position)*Give;
                phase=Phase.None;
                game.Pack.Busy=false;
                wait=Max(wait,.3f);
                feet.rig?.Bare();
                feet.Climbing=false;
                feet.Grounded=!falling;
                feet.airTime=falling ? .1f : 0;
                feet.airborne=falling ? .6f : 0;
                feet.VerticalSpeed=0;
                feet.phase=.5f;
                feet.gait=feet.stride=0;
                // The head keeps its gaze, and the body comes round under it.
                feet.lean=Quaternion.Inverse(body.rotation)*swung;
                feet.roll=Quaternion.identity;
                feet.slip=late;
                feet.unsteady=1;
                feet.trod=body.position;
                feet.free=feet.GravityWalk;
                feet.placed=true;
                bool walks=!feet.GravityWalk && !feet.SoftGround();
                feet.motor.enabled=walks;
                feet.Sway();
                Physics.SyncTransforms();
            }
        }
    }

    internal sealed partial class SuitRig
    {
        // On rungs: both soles and both gloves are told where to be, in the ship's frame
        // that stands at deck and turn. The hips go as low as the longer leg asks.
        internal void Climb(Vector3 deck,Quaternion turn,Vector3 left,Vector3 right,in Rungway.Hand a,in Rungway.Hand b,float weight,float grasp,float lean,float splay,float breath)
        {
            // A bare pose first, so that nothing is left of the last stride.
            Pose(.5f,Vector3.forward,0,0,0,0,0,false,0,breath:breath);
            var toe=body.rotation;
            Left.Tread(body,deck+turn*left,toe);
            Right.Tread(body,deck+turn*right,toe);
            var hips=rest+new Vector3(0,0,-.03f*weight);
            hips.y-=Min(.34f,Max(Left.Drop(hips),Right.Drop(hips)));
            suit.localPosition=hips;
            torso.rotation=body.rotation*Quaternion.Euler(5*weight+22*lean-.4f*breath,0,0);
            if(helmet) helmet.SetPositionAndRotation(torso.TransformPoint(helmetBind),torso.rotation*helmetRotation);
            Left.Kneel(body,splay*weight);
            Right.Kneel(body,splay*weight);
            if(!(grasp>0)) { Bare(); return; }
            // What the fingers close on lies between them and the palm.
            Haul(true,deck+turn*a.At,turn*a.Along,a.Shut,grasp,out _,out _,out _);
            Haul(false,deck+turn*b.At,turn*b.Along,b.Shut,grasp,out _,out _,out _);
        }

        internal void Look(float pitch)
        {
            if(helmet && pitch!=0) helmet.RotateAround(helmet.position+torso.up*1.40f,torso.right,pitch*NeckGive);
        }
    }

    public sealed partial class Expedition
    {
        // Standing on the deck that a ladder leads to.
        internal bool OnTop(ShipPlan.Ladder ladder) => Outside && !Aloft && transform.position.y>ladder.top.y-.9f &&
            Mathf.Abs(transform.position.x)<Mathf.Abs(ladder.foot.x)+.5f;

        internal void Remind(string line) => Notify(line,4);
        // The head goes along when the body turns round to climb down.
        internal void Swivel(float degrees) => yaw=DeltaAngle(0,yaw+degrees);
    }
}
