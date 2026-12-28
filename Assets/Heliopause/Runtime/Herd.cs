using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // All steering vectors are tangent-plane metres relative to the animal.
    // FaunaField owns terrain, obstacle clearance and acceleration.
    public sealed class Herd
    {
        const float HomeDelay=15, CourseMemory=2;

        public struct Member
        {
            public Vector2 Goal, Facing, Course, Formation;
            public uint Guardian;
            public float Pace, Alarm, Appetite, Side, Reverse, Turn, Rest;
            public bool Feeding, Running, Sentinel, Watching, Regrouping;
            internal bool Dash; // Quick on its feet without being afraid
            internal float vigilance, pace, bearing, alertDelay, beat, hail, escape, recovery;
            internal float best, stalled, alternate, returnDelay, lane;
            internal bool desert, hungry, returning, waiting;
            internal Vector2 velocity, pasture;
            internal float restPhase, exploring, pause;

            internal bool RemembersCourse => returnDelay>HomeDelay-CourseMemory;
            internal bool Quick => Running || Dash;
        }

        internal struct Neighbours
        {
            public Vector2 center, anchor, closest, separate, course, guardian, dependent;
            public Vector2 notice; // What the nearest companion stares at, seen from here
            public Vector2 caller; // The nearest that has seen the danger itself
            public uint guardianId;
            public float range, lane, stare;
            public int kin;
            public bool sentinel, lead, browsing;
            public bool family => kin>0;
        }

        readonly Neighbours[] frame = new Neighbours[FaunaField.Capacity];
        internal ref readonly Neighbours Near(int index) => ref frame[index];
        float clock;
        public void Reset() => clock=0;

        public static float Vigilance(uint id)
        {
            unchecked
            {
                id=(id^(id>>16))*0x7feb352du;
                id=(id^(id>>15))*0x846ca68bu;
                return (id>>8)*(1f/16777216);
            }
        }

        public static Member Family(uint group,int species,int slot)
        {
            uint id=FaunaPopulation.Identity(group,slot,0);
            return new Member {
                desert=FaunaPopulation.BodyPlan(species)==1, vigilance=Vigilance(id), Sentinel=slot==1,
                pace=.87f+.23f*Vigilance(id^0xb313a263u),
                bearing=2*PI*Vigilance(id^0x2316ecabu),
                Appetite=.35f+.6f*Vigilance(id^0x6b79c134u), hungry=true, pause=1.25f
            };
        }

        // Snapshot before anyone steps. Only first-hand sightings can warn
        // others, so fleeing relatives cannot keep echoing a departed threat.
        public void Prepare(FaunaField field,float dt)
        {
            clock+=dt;
            System.Array.Clear(frame,0,field.Count);
            for(int i=0;i<field.Count;i++)
            {
                ref readonly var p=ref field.Pose(i);
                if(p.Predator) continue;
                ref readonly var current=ref field.Mind(i);
                bool desert=current.desert;
                ref var near=ref frame[i];
                bool young=p.Age is FaunaAge.Juvenile or FaunaAge.Adolescent;
                int kin=0, first=p.Rank, order=0, seniors=0, adults=p.Age==FaunaAge.Adult?1:0;
                int elders=p.Age==FaunaAge.Elder?1:0, guardian=-1;
                float best=float.PositiveInfinity;
                var away=p.Alert;
                var previous=current.Course;
                int leader=current.RemembersCourse ? p.Rank : int.MaxValue;
                float nearest=FaunaField.Earshot;
                // One herd at a time, so a full field costs little more than one.
                for(int j=field.First(i);j>=0;j=field.Next(j))
                {
                    if(j==i) continue;
                    ref readonly var other=ref field.Pose(j);
                    var delta=new Vector2((float)(other.East-p.East),(float)(other.North-p.North));
                    float distance2=delta.sqrMagnitude;
                    float personal=young || other.Age==FaunaAge.Juvenile?4.05f:desert?5.25f:4.45f;
                    if(distance2<personal*personal)
                    {
                        float distance=Sqrt(distance2);
                        near.separate-=delta*(Clamp01((personal-distance)/(personal-3.15f))/Max(.01f,distance));
                    }
                    // A mother and her calf know each other from farther off.
                    if(distance2>52*52 && (distance2>130*130 || other.Id!=p.Mother && other.Mother!=p.Id)) continue;
                    ref readonly var mind=ref field.Mind(j);
                    if(mind.RemembersCourse && other.Rank<leader)
                    {
                        previous=mind.Course;
                        leader=other.Rank;
                    }
                    away+=other.Alert;
                    if(kin==0 || distance2<near.closest.sqrMagnitude) near.closest=delta;
                    kin++;
                    near.center+=delta;
                    near.browsing|=other.Feeding;
                    if(other.Age==FaunaAge.Adult)
                    {
                        adults++;
                        if(other.Rank<p.Rank) order++;
                    }
                    if(other.Age==FaunaAge.Elder)
                    {
                        elders++;
                        if(other.Rank<p.Rank) seniors++;
                    }
                    // Keep a familiar adult through a turn or a brief detour.
                    // Rebind if separated, lost or another adult is much closer.
                    if(young && other.Age is FaunaAge.Adult or FaunaAge.Elder)
                    {
                        float cost=distance2*(current.Guardian==other.Id?.34f:1);
                        if(other.Age==FaunaAge.Elder) cost+=30;
                        if(other.Id==p.Mother) cost=0; // Nobody else will do
                        if(cost<best || cost==best && other.Id<near.guardianId)
                        {
                            guardian=j;
                            best=cost;
                            near.guardianId=other.Id;
                            near.guardian=delta;
                        }
                    }
                    if(other.Rank<first)
                    {
                        first=other.Rank;
                        near.anchor=delta;
                    }
                    if(distance2<nearest*nearest && other.Alert.sqrMagnitude>.01f)
                        (near.range,near.caller)=(nearest=Sqrt(distance2),delta);
                    // Only what it noticed itself, or one stare would go round for ever.
                    if(distance2<30*30 && other.Notice!=Vector2.zero && (near.stare==0 || distance2<near.stare*near.stare))
                    {
                        near.stare=Max(.1f,Sqrt(distance2));
                        near.notice=delta+other.Notice;
                    }
                }
                // The family steers as one. Use the prior frame's active leader
                // even when streaming changes the order of the contact array.
                if(leader!=int.MaxValue)
                {
                    near.course=previous;
                    if(away.sqrMagnitude>.04f && Vector2.Dot(previous,away.normalized)<.97f)
                    {
                        float angle=Atan2(previous.y*away.x-previous.x*away.y,Vector2.Dot(previous,away));
                        near.course=Turn(previous,Clamp(angle,-dt*.62f,dt*.62f)).normalized;
                    }
                }
                else if(away.sqrMagnitude>.04f) near.course=away.normalized;
                else if(current.alertDelay>0) near.course=previous;
                else if(near.range>0 || p.Alert.sqrMagnitude>.01f)
                    near.course=Turn(Vector2.up,2*PI*Vigilance(p.Herd));
                if(kin==0) continue;
                if(guardian>=0 && p.Age==FaunaAge.Juvenile &&
                    frame[guardian].dependent.sqrMagnitude<near.guardian.sqrMagnitude)
                    frame[guardian].dependent=-near.guardian;
                if(!current.RemembersCourse && current.alertDelay<=0 &&
                    (near.range>0 || p.Alert.sqrMagnitude>.01f))
                    near.lane=Lane(field,i,in p,new Vector2(near.course.y,-near.course.x),kin);
                near.kin=kin;
                near.center/=kin;
                near.lead=first==p.Rank;
                // Adults trade watches. An elder fills in only if there are
                // no adults left. A lone guardian must also get time to eat.
                float shift=(desert?12:17)+7*Vigilance(p.Herd);
                int eligible=adults>0?adults:elders;
                if(eligible>0 && p.Age==(adults>0?FaunaAge.Adult:FaunaAge.Elder))
                    near.sentinel=eligible==1 ? clock%shift<.4f*shift :
                        (adults>0?order:seniors)==(1+FloorToInt(clock/shift))%eligible;
            }
        }

        static Vector2 Turn(Vector2 direction,float angle)
        {
            float c=Cos(angle),s=Sin(angle);
            return new Vector2(c*direction.x+s*direction.y,c*direction.y-s*direction.x);
        }

        // Sort by lateral position once, when the alarm starts. An animal
        // should never have to cross its neighbour to reach a fixed rank.
        static float Lane(FaunaField field,int index,in FaunaContact p,Vector2 side,int kin)
        {
            float lane=-kin*.5f;
            for(int j=field.First(index);j>=0;j=field.Next(j))
            {
                ref readonly var other=ref field.Pose(j);
                if(other.Rank==p.Rank) continue;
                var delta=new Vector2((float)(other.East-p.East),(float)(other.North-p.North));
                if(delta.sqrMagnitude>52*52) continue;
                float offset=Vector2.Dot(delta,side);
                if(offset<0 || offset==0 && other.Rank<p.Rank) lane++;
            }
            return lane;
        }

        // Angular velocity and ground velocity remain continuous across
        // steering decisions. A blocked step clears speed in FaunaField.
        internal static Vector2 Drive(ref Member state,Vector2 route,ref float heading,
            ref float turn,ref float speed,float scale,bool pivot,float dt)
        {
            if(state.Rest>0)
            {
                speed=turn=state.Side=state.Reverse=state.Turn=0;
                return state.velocity=Vector2.zero;
            }

            var forward=new Vector2(Sin(heading),Cos(heading));
            float distance=route.magnitude;
            bool moving=distance>.03f && state.Pace>0;
            bool adjust=moving && !pivot && !state.Quick && distance<1.8f*scale;
            // Keep looking at food while backing up to reach it. Short
            // spacing corrections can also be stepped out sideways.
            var aim=moving ? route : state.Facing;
            if(adjust)
            {
                if(state.Facing.sqrMagnitude>.01f) aim=state.Facing;
                else if(Vector2.Dot(forward,route)<.67f*distance) aim=forward;
            }

            float angle=aim.sqrMagnitude<.0001f ? 0 :
                Atan2(forward.y*aim.x-forward.x*aim.y,Vector2.Dot(forward,aim));
            float limit=state.Quick ? Lerp(2.8f,1.36f,speed/4.6f) : Lerp(1.75f,1.21f,speed/1.6f);
            float angular=state.Quick ? 10 : 5.4f;
            float demand=Sign(angle)*Min(limit,Min(5*Abs(angle),Sqrt(1.6f*angular*Abs(angle))));
            turn=MoveTowards(turn,demand,dt*angular);
            heading+=turn*dt;
            state.Turn=turn/(state.Quick?2.8f:1.75f);

            forward=new Vector2(Sin(heading),Cos(heading));
            var side=new Vector2(forward.y,-forward.x);
            var desired=Vector2.zero;
            float acceleration=state.Quick?7.2f:2.8f;
            if(moving && !pivot)
            {
                var direction=route/distance;
                float pace=Min(state.Pace*scale,Sqrt(2*acceleration*distance));
                float along=Vector2.Dot(direction,forward);
                if(adjust)
                {
                    float cap=along<0 ? .82f : Lerp(.98f,1.6f,along);
                    desired=direction*Min(pace,cap*scale);
                }
                else
                {
                    // Begin the turn before pushing off into a sprint.
                    // Keep the line of travel inside the animal's turn radius.
                    float lateral=Vector2.Dot(side,direction);
                    float stride=Clamp01((along-.22f)/.78f);
                    desired=(forward*along+side*Clamp(lateral,-.24f,.24f))*stride*pace;
                }
            }
            state.velocity=Vector2.ClampMagnitude(state.velocity,speed);
            state.velocity=Vector2.MoveTowards(state.velocity,desired,dt*acceleration);
            speed=state.velocity.magnitude;
            var travel=speed>.001f ? state.velocity/speed : Vector2.zero;
            state.Side=Vector2.Dot(side,travel);
            state.Reverse=Max(0,-Vector2.Dot(forward,travel));
            return state.velocity;
        }

        // Four feet planted before the body goes down.
        internal static float Settle(ref Member state,bool lieDown,bool alarm,float dt)
        {
            if(state.Rest==0 || state.Rest==1) state.restPhase=state.Rest;
            float seconds=lieDown ? 2.4f : alarm ? .65f : 1.5f;
            state.restPhase=MoveTowards(state.restPhase,lieDown?1:0,dt/seconds);
            return state.Rest=SmoothStep(0,1,state.restPhase);
        }

        // Flight. True while the alarm owns the animal: it runs with the others,
        // stands to look back, or has just been warned and is about to go.
        internal bool Alarmed(ref Member m,in FaunaContact p,int index,float dt,Vector2 flee,float sprint)
        {
            ref readonly var near=ref frame[index];
            bool calf=p.Age==FaunaAge.Juvenile && near.guardianId!=0;
            bool direct=flee.sqrMagnitude>.01f;
            bool warned=near.range>0;
            // At the edge of earshot, wait for a straggler instead of
            // repeatedly fleeing out of range and returning to the threat.
            float standOff=Max(m.desert ? 17 : 13,m.hail+6);
            m.waiting=!direct && warned &&
                (m.waiting ? near.range>standOff-5 : m.escape>0 && near.range>=standOff);
            if(m.waiting)
            {
                m.escape=0;
                m.Watching=true;
                m.Course=near.course;
                m.Facing=p.Speed>.5f ? p.Direction : near.center.normalized;
                m.Alarm=.63f;
                // Not while her calf still runs for its life.
                if(near.dependent.sqrMagnitude>18*18)
                {
                    m.Goal=near.dependent;
                    m.Pace=.85f*sprint/p.Scale;
                    m.Dash=true;
                }
                return true;
            }
            if(direct || warned)
            {
                m.exploring=0;
                m.pause=1.25f;
                m.Course=near.course;
                if(!m.RemembersCourse && m.alertDelay<=0) m.lane=near.lane;
                if(!direct && m.escape<=0 && m.alertDelay<=0)
                {
                    m.hail=near.range;
                    m.beat=.3f+.5f*(1-m.vigilance);
                    m.alertDelay=near.range/FaunaField.Carry+m.beat;
                }
            }
            // The call reaches it, it looks up, and a moment later it runs. If the
            // witness has calmed down by then, it was nothing.
            if(m.alertDelay>0 && !direct)
            {
                m.alertDelay-=dt;
                if(!warned || m.alertDelay>m.beat)
                {
                    if(!warned) m.alertDelay=0;
                    return false;
                }
                if(m.alertDelay>0)
                {
                    m.Watching=true;
                    m.Alarm=.48f;
                    return true;
                }
                warned=true;
            }
            if(direct || warned)
            {
                m.alertDelay=m.alternate=0;
                m.returning=false;
                m.escape=1.85f+.35f*Vigilance(p.Herd);
                m.recovery=6+4*m.vigilance;
            }
            else m.escape=Max(0,m.escape-dt);
            if(m.escape<=0)
            {
                m.returnDelay=Max(0,m.returnDelay-dt);
                m.recovery=Max(0,m.recovery-dt);
                return false;
            }
            m.Running=true;
            m.Alarm=1;
            m.Course=near.course;
            var side=new Vector2(m.Course.y,-m.Course.x);
            m.returnDelay=HomeDelay;
            m.Formation=m.lane*side*(m.desert?4.65f:4.1f);
            if(near.kin==2) m.Formation+=m.Course*(m.lane==0 ? 1.6f : -.8f);
            var error=near.center*(near.kin/(near.kin+1f))+m.Formation;
            // Calves match their guardian's stride. Guardians slow down
            // for lagging calves without doubling back into a pursuit.
            if(calf) error+=near.guardian*.68f;
            else if(near.dependent.sqrMagnitude>25)
                error+=m.Course*Min(0,Vector2.Dot(near.dependent,m.Course)*.8f);
            float lateral=Clamp(Vector2.Dot(side,error+2*near.separate),-3,3);
            m.Goal=10*m.Course+lateral*side;
            // Someone who walks in among them splits the herd. Nobody runs past him
            // to be with the others.
            if(direct && Vector2.Dot(m.Course,flee)<.4f) m.Goal=10*(m.Course+1.4f*flee).normalized;
            // Mother and calf run to each other before they run with the rest.
            var kin=near.guardianId!=0 && p.Age==FaunaAge.Juvenile ? near.guardian : direct ? Vector2.zero : near.dependent;
            if(kin.sqrMagnitude>16*16 && Vector2.Dot(kin.normalized,flee)>-.5f) m.Goal=kin.normalized*10+m.Course*2;
            // Close along-track gaps by adjusting stride, never by
            // turning around. Ease off together as the alarm subsides.
            // The one that a hunter is after has no strength to spare for order.
            float speed=direct ? sprint : sprint*.8f+Clamp(Vector2.Dot(error,m.Course)*.24f,-1.35f,.62f);
            if(warned && !direct) speed*=Clamp01((standOff+1-near.range)/4);
            m.Pace=speed*SmoothStep(0,1,m.escape/.65f)/p.Scale;
            return true;
        }

        // Keep within reach of the others, and of home. True while it closes up.
        internal bool Gather(ref Member m,in FaunaContact p,int index,float dt,Vector2 home,float walk,float spacing,bool gathering)
        {
            ref readonly var near=ref frame[index];
            bool calf=p.Age==FaunaAge.Juvenile && near.guardianId!=0;
            if(calf) spacing=4.5f;
            var anchor=near.guardianId!=0 ? near.guardian :
                near.lead ? near.center : Vector2.Lerp(near.anchor,near.center,.24f);

            // A rock can separate a family already within calling distance.
            // Measure real progress towards the rendezvous, including detours.
            // If it stalls, relax the formation and use the nearest relative
            // for a few seconds. Navigation still checks every step.
            m.alternate=Max(0,m.alternate-dt);
            if(m.alternate<=0)
            {
                float remaining=(m.returning ? home : anchor).magnitude;
                if(!(gathering || m.returning) || remaining<m.best-.16f)
                {
                    m.best=remaining;
                    m.stalled=0;
                }
                else if((m.stalled+=dt)>=2)
                {
                    m.alternate=4+2*m.vigilance;
                    m.best=float.PositiveInfinity;
                    m.stalled=m.recovery=0;
                }
            }
            if(m.alternate>0)
            {
                gathering=m.returning=false;
                if(near.family) anchor=near.closest;
            }
            float gap=anchor.magnitude;
            float limit=gathering ? spacing+.65f : calf ? 6.2f : m.recovery>0 ? spacing+1.35f : spacing*1.87f;
            m.returning=near.guardianId==0 && m.returnDelay<=0 && m.alternate<=0 && (near.lead || !near.family) &&
                home.sqrMagnitude>(m.returning ? 10*10 : 18*18);
            if(!m.returning && gap<=limit) return false;
            m.Regrouping=near.family;
            var target=m.returning ? home : anchor;
            float distance=m.returning ? home.magnitude : gap;
            m.Goal=target.normalized*(distance-spacing)+1.8f*near.separate;
            m.Pace=walk*(m.recovery>0 ? 1.72f : 1.15f);
            // Lost, it hurries.
            if(calf) m.Pace*=(gap>14?2.1f:1)/p.Scale;
            return true;
        }

        // Step out of a companion's way.
        internal bool Part(ref Member m,int index,float walk)
        {
            var away=frame[index].separate;
            if(away.sqrMagnitude<=.48f) return false;
            m.Goal=away*1.8f;
            m.Pace=walk*.72f;
            return true;
        }

        // Hold a sightline. A tangential patrol around a moving family
        // centroid used to push the whole group in circles.
        internal void Lookout(ref Member m,in FaunaContact p,int index)
        {
            ref readonly var near=ref frame[index];
            float rhythm=clock*(.48f+.35f*m.vigilance)+m.bearing;
            m.Watching=true;
            var outward=near.center.sqrMagnitude>2 ? -near.center.normalized : p.Direction;
            m.Facing=near.center.sqrMagnitude>2 ? Turn(outward,.38f*Sin(rhythm)) : outward;
            m.Alarm=.18f+.16f*m.vigilance;
        }

        // Step up to a plant and lower the head to it. Only a lead animal
        // chooses a new stand. False when there is nothing here to eat.
        internal bool Feed(ref Member m,FaunaField field,int index,in FaunaContact p,Vector2 home,bool forage,
            Vector2 plant,float walk,float dt)
        {
            ref readonly var near=ref frame[index];
            if(forage)
            {
                float reach=Forage.Reach(p.Species)*p.Scale;
                float error=plant.magnitude-reach;
                bool calf=p.Age==FaunaAge.Juvenile && near.guardianId!=0;
                if(calf && (plant.normalized*error-near.guardian).sqrMagnitude>6.6f*6.6f) return false;
                m.exploring=0;
                m.pause=1.25f;
                m.Facing=plant.normalized;
                if(Abs(error)<.17f)
                {
                    m.Feeding=Vector2.Dot(m.Facing,p.Direction)>.993f && p.Speed<.27f;
                    return true;
                }
                m.Goal=m.Facing*error;
                m.Pace=Min(walk,.27f+1.55f*Abs(error));
                return true;
            }
            if(near.guardianId!=0 || near.family && (!near.lead || near.browsing) || m.recovery>0) return false;
            return Browse(ref m,field,index,home,walk,dt);
        }

        // Hold the destination in pasture coordinates so a detour cannot turn
        // it into a moving target.
        static bool Browse(ref Member m,FaunaField field,int index,Vector2 home,float walk,float dt)
        {
            if(m.pause>0)
            {
                m.pause-=dt;
                return false;
            }
            if(m.exploring<=0)
            {
                if(!field.TryPasture(index,out var target))
                {
                    m.pause=9+4*m.vigilance;
                    return false;
                }
                m.pasture=Vector2.ClampMagnitude(target-home,15);
                m.exploring=12;
            }
            var goal=home+m.pasture;
            m.exploring-=dt;
            if(goal.sqrMagnitude<.8f || m.exploring<=0)
            {
                m.exploring=0;
                m.pause=3+2*m.vigilance;
                return false;
            }
            m.Goal=goal;
            m.Pace=.86f*walk;
            return true;
        }
    }
}
