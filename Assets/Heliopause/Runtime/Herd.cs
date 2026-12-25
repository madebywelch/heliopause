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
            public float Pace, Alarm, Appetite, Side, Reverse, Turn, Rest;
            public bool Feeding, Running, Sentinel, Watching, Regrouping;
            internal float vigilance, pace, bearing, alertDelay, escape, recovery;
            internal float best, stalled, alternate, returnDelay, lane;
            internal bool desert, hungry, returning, waiting;
            internal Vector2 rest, velocity;
            internal float restPhase;

            internal bool RemembersCourse => returnDelay>HomeDelay-CourseMemory;
            public bool WantsFood => hungry && Rest==0 && !Sentinel && !Regrouping && !Running && !waiting && alertDelay<=0;
            // A patrolling lookout should not set off another stampede
            // by stepping back across the edge of a recently cleared zone.
            public float AlertRadius => (Sentinel ? 17.6f : desert ? 10 : 11.2f)+4.3f*vigilance+
                (Running ? 0 : -3*Clamp01(returnDelay/8));
        }

        struct Neighbours
        {
            public Vector2 center, anchor, closest, separate, course;
            public float range, lane;
            public int kin;
            public bool sentinel, lead;
            public bool family => kin>0;
        }

        readonly Neighbours[] frame = new Neighbours[FaunaField.Capacity];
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
            uint id=unchecked(group+0x9e3779b9u*(uint)slot);
            if(id==0) id=1;
            return new Member {
                desert=OceanWorld.Biome(species)==1, vigilance=Vigilance(id), Sentinel=slot==1,
                pace=.87f+.23f*Vigilance(id^0xb313a263u),
                bearing=2*PI*Vigilance(id^0x2316ecabu),
                Appetite=.73f+.27f*Vigilance(id^0x6b79c134u), hungry=true
            };
        }

        // Snapshot before anyone steps. Only first-hand sightings can warn
        // others, so fleeing relatives cannot keep echoing a departed threat.
        public void Prepare(FaunaField field,float dt)
        {
            clock+=dt;
            for(int i=0;i<field.Count;i++)
            {
                var p=field[i];
                ref readonly var current=ref field.Mind(i);
                bool desert=current.desert;
                ref var near=ref frame[i];
                near=default;
                int kin=0, first=p.Rank, order=0;
                var away=p.Alert;
                var previous=current.Course;
                int leader=current.RemembersCourse ? p.Rank : int.MaxValue;
                float personal=desert?5.25f:4.45f;
                float nearest=desert?22:17;
                for(int j=0;j<field.Count;j++)
                {
                    if(j==i) continue;
                    var other=field[j];
                    var delta=new Vector2((float)(other.East-p.East),(float)(other.North-p.North));
                    float distance2=delta.sqrMagnitude;
                    if(distance2<personal*personal)
                    {
                        float distance=Sqrt(distance2);
                        near.separate-=delta*(Clamp01((personal-distance)/(personal-3.15f))/Max(.01f,distance));
                    }
                    if(other.Herd!=p.Herd || other.Species!=p.Species || distance2>52*52) continue;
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
                    if(other.Rank<p.Rank) order++;
                    if(other.Rank<first)
                    {
                        first=other.Rank;
                        near.anchor=delta;
                    }
                    if(distance2<nearest*nearest && other.Alert.sqrMagnitude>.01f)
                        near.range=nearest=Sqrt(distance2);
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
                if(!current.RemembersCourse && current.alertDelay<=0 &&
                    (near.range>0 || p.Alert.sqrMagnitude>.01f))
                    near.lane=Lane(field,in p,new Vector2(near.course.y,-near.course.x),kin);
                near.kin=kin;
                near.center/=kin;
                near.lead=first==p.Rank;
                // Rotate the watch among present family members in rank order.
                // Missing slots, streaming and swap-removal cannot strand a watch.
                float shift=(desert?12:17)+7*Vigilance(p.Herd);
                near.sentinel=order==(1+FloorToInt(clock/shift))%(kin+1);
            }
        }

        static Vector2 Turn(Vector2 direction,float angle)
        {
            float c=Cos(angle),s=Sin(angle);
            return new Vector2(c*direction.x+s*direction.y,c*direction.y-s*direction.x);
        }

        // Sort by lateral position once, when the alarm starts. An animal
        // should never have to cross its neighbour to reach a fixed rank.
        static float Lane(FaunaField field,in FaunaContact p,Vector2 side,int kin)
        {
            float lane=-kin*.5f;
            for(int j=0;j<field.Count;j++)
            {
                var other=field[j];
                if(other.Herd!=p.Herd || other.Species!=p.Species || other.Rank==p.Rank) continue;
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
            bool adjust=moving && !pivot && !state.Running && distance<1.8f*scale;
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
            float limit=state.Running ? Lerp(2.8f,1.36f,speed/4.6f) : Lerp(1.75f,1.21f,speed/1.6f);
            float angular=state.Running ? 10 : 5.4f;
            float demand=Sign(angle)*Min(limit,Min(5*Abs(angle),Sqrt(1.6f*angular*Abs(angle))));
            turn=MoveTowards(turn,demand,dt*angular);
            heading+=turn*dt;
            state.Turn=turn/(state.Running?2.8f:1.75f);

            forward=new Vector2(Sin(heading),Cos(heading));
            var side=new Vector2(forward.y,-forward.x);
            var desired=Vector2.zero;
            float acceleration=state.Running?7.2f:2.8f;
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

        internal static float Settle(ref Member state,bool lieDown,bool alarm,float dt)
        {
            if(state.Rest==0 || state.Rest==1) state.restPhase=state.Rest;
            float seconds=lieDown ? 2.4f : alarm ? .65f : 1.5f;
            state.restPhase=MoveTowards(state.restPhase,lieDown?1:0,dt/seconds);
            return state.Rest=SmoothStep(0,1,state.restPhase);
        }

        public void Steer(ref Member m,FaunaField field,int index,float dt,Vector2 home,
            Vector2 flee,bool forage,Vector2 plant,bool settle=true)
        {
            var p=field[index];
            Decide(ref m,in p,in frame[index],dt,home,flee,forage,plant);
            bool alarm=m.Running || m.alertDelay>0;
            bool rest=settle && !m.hungry && !m.Watching && !m.Regrouping && !alarm &&
                m.Pace==0 && p.Graze<.05f;
            // Brake and plant all feet before lowering the body.
            if(rest) m.Facing=Vector2.zero;
            bool still=p.Speed<.001f && Abs(m.Turn)<.001f;
            if(Settle(ref m,rest && still,alarm,dt)>0)
            {
                m.Feeding=false;
                m.Goal=m.Facing=Vector2.zero;
                m.Pace=0;
            }
        }

        void Decide(ref Member m,in FaunaContact p,in Neighbours near,float dt,Vector2 home,
            Vector2 flee,bool forage,Vector2 plant)
        {
            m.Goal=m.Facing=Vector2.zero;
            m.Pace=m.Alarm=0;
            m.Sentinel=near.sentinel;
            bool gathering=m.Regrouping;
            m.Running=m.Watching=m.Regrouping=false;
            m.Appetite=Clamp01(m.Appetite+dt*(p.Feeding ? -.143f : .049f)*m.pace);
            if(m.Appetite<=.12f && m.hungry)
            {
                m.hungry=false;
                m.rest=p.Direction;
            }
            if(m.Appetite>=.63f) m.hungry=true;
            m.Feeding=false;

            bool direct=flee.sqrMagnitude>.01f;
            bool warned=near.range>0;
            // At the edge of earshot, wait for a straggler instead of
            // repeatedly fleeing out of range and returning to the threat.
            float standOff=m.desert ? 17 : 13;
            m.waiting=!direct && warned &&
                (m.waiting ? near.range>standOff-5 : m.escape>0 && near.range>=standOff);
            if(m.waiting)
            {
                m.escape=0;
                m.Watching=true;
                m.Course=near.course;
                m.Facing=p.Speed>.5f ? p.Direction : near.center.normalized;
                m.Alarm=.63f;
                return;
            }
            if(direct || warned)
            {
                m.Course=near.course;
                if(!m.RemembersCourse && m.alertDelay<=0) m.lane=near.lane;
                if(!direct && m.escape<=0 && m.alertDelay<=0)
                    m.alertDelay=.075f+.006f*near.range+.091f*(1-m.vigilance);
            }
            // Retain a brief call even if the original witness disappears.
            if(m.alertDelay>0 && !direct)
            {
                m.alertDelay-=dt;
                if(m.alertDelay>0)
                {
                    m.Watching=true;
                    m.Facing=m.Course;
                    m.Alarm=.48f;
                    return;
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
            if(m.escape>0)
            {
                m.Running=true;
                m.Alarm=1;
                m.Course=near.course;
                var side=new Vector2(m.Course.y,-m.Course.x);
                m.returnDelay=HomeDelay;
                m.Formation=m.lane*side*(m.desert?4.65f:4.1f);
                if(near.kin==2) m.Formation+=m.Course*(m.lane==0 ? 1.6f : -.8f);
                var error=near.center*(near.kin/(near.kin+1f))+m.Formation;
                float lateral=Clamp(Vector2.Dot(side,error+2*near.separate),-3,3);
                m.Goal=10*m.Course+lateral*side;
                // Close along-track gaps by adjusting stride, never by
                // turning around. Ease off together as the alarm subsides.
                float speed=(m.desert?5.05f:4.45f)+Clamp(Vector2.Dot(error,m.Course)*.24f,-1.35f,.62f);
                if(warned && !direct) speed*=Clamp01((standOff+1-near.range)/4);
                m.Pace=speed*SmoothStep(0,1,m.escape/.65f)/p.Scale;
                return;
            }

            m.returnDelay=Max(0,m.returnDelay-dt);
            m.recovery=Max(0,m.recovery-dt);
            float spacing=m.desert?7:5.5f;
            float walk=(m.desert?1.62f:1.34f)*m.pace;
            var anchor=near.lead ? near.center : Vector2.Lerp(near.anchor,near.center,.24f);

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
            float limit=gathering ? spacing+.65f : m.recovery>0 ? spacing+1.35f : spacing*1.87f;
            m.returning=m.returnDelay<=0 && m.alternate<=0 && (near.lead || !near.family) &&
                home.sqrMagnitude>(m.returning ? 10*10 : 18*18);
            if(m.returning || gap>limit)
            {
                m.Regrouping=near.family;
                var target=m.returning ? home : anchor;
                float distance=m.returning ? home.magnitude : gap;
                m.Goal=target.normalized*(distance-spacing)+1.8f*near.separate;
                m.Pace=walk*(m.recovery>0 ? 1.72f : 1.15f);
                return;
            }

            float rhythm=clock*(.48f+.35f*m.vigilance)+m.bearing;
            if(m.Sentinel)
            {
                m.Watching=true;
                var outward=-near.center.normalized;
                if(outward.sqrMagnitude<.1f) outward=Turn(Vector2.up,m.bearing);
                m.Facing=Turn(outward,.78f*Sin(rhythm));
                m.Alarm=.18f+.16f*m.vigilance;
                // The desert lookout patrols the perimeter. In cover the
                // reedhart stands still and only steps to maintain a sightline.
                float excess=near.center.magnitude-spacing;
                var offset=near.separate*1.7f;
                if(Abs(excess)>1.4f) offset-=outward*excess;
                if(m.desert && Sin(rhythm*.43f)>.47f)
                    offset+=Turn(outward,PI*.5f)*2;
                if(offset.sqrMagnitude>.26f)
                {
                    m.Goal=offset;
                    m.Pace=walk*.65f;
                }
                return;
            }
            if(near.separate.sqrMagnitude>.48f)
            {
                m.Goal=near.separate*1.8f;
                m.Pace=walk*.72f;
                return;
            }
            if(m.hungry && forage)
            {
                float reach=Forage.Reach(p.Species)*p.Scale;
                float error=plant.magnitude-reach;
                m.Facing=plant.normalized;
                if(Abs(error)<.17f)
                {
                    m.Feeding=Vector2.Dot(m.Facing,p.Direction)>.993f && p.Speed<.27f;
                    return;
                }
                m.Goal=m.Facing*error;
                m.Pace=Min(walk,.27f+1.55f*Abs(error));
                return;
            }
            if(!m.hungry)
            {
                m.Facing=Turn(m.rest,.44f*Sin(rhythm));
                return;
            }

            // Search on foot. A failed forage lookup never starts grazing.
            var search=Turn(Vector2.up,m.bearing+.74f*Sin(rhythm*.37f));
            var company=Vector2.ClampMagnitude(anchor*(m.desert?.084f:.14f),1.2f);
            m.Goal=3*(search+company+near.separate).normalized;
            m.Pace=walk;
        }
    }
}
