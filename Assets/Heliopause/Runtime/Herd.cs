using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // All steering vectors are tangent-plane metres relative to the animal.
    // FaunaField owns terrain, obstacle clearance and acceleration.
    public sealed class Herd
    {
        public struct Member
        {
            public Vector2 Goal, Facing;
            public float Pace, Alarm, Appetite;
            public bool Feeding, Running, Sentinel, Watching, Regrouping;
            internal float vigilance, pace, bearing, alertDelay, escape, recovery;
            internal float best, stalled, alternate;
            internal bool desert, hungry, returning;
            internal Vector2 away, rest;

            public bool WantsFood => hungry && !Sentinel && !Regrouping && !Running && alertDelay<=0;
            public float AlertRadius => (Sentinel ? 17.6f : desert ? 10 : 11.2f)+4.3f*vigilance;
        }

        struct Neighbours
        {
            public Vector2 center, anchor, closest, separate, warning;
            public float range;
            public bool family, sentinel, lead;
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
                desert=species==1, vigilance=Vigilance(id), Sentinel=slot==1,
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
                bool desert=p.Species==1;
                ref var near=ref frame[i];
                near=default;
                int kin=0, first=p.Rank, order=0;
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
                    {
                        near.warning=other.Alert;
                        nearest=Sqrt(distance2);
                    }
                }
                if(kin==0) continue;
                near.family=true;
                near.center/=kin;
                near.lead=first==p.Rank;
                near.range=nearest;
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

        public void Steer(ref Member m,FaunaField field,int index,float dt,Vector2 home,
            Vector2 flee,bool forage,Vector2 plant)
        {
            var p=field[index];
            ref var near=ref frame[index];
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
            bool warned=near.warning.sqrMagnitude>.01f;
            if(direct || warned)
            {
                m.away=(direct ? flee : near.warning).normalized;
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
                    m.Facing=-m.away;
                    m.Alarm=.48f;
                    return;
                }
                warned=true;
            }
            if(direct || warned)
            {
                m.alertDelay=m.alternate=0;
                m.returning=false;
                m.escape=1.6f+.9f*m.vigilance;
                m.recovery=6+4*m.vigilance;
            }
            else m.escape=Max(0,m.escape-dt);
            if(m.escape>0)
            {
                m.Running=true;
                m.Alarm=1;
                // Reedharts bunch into a common flight path. Sailbacks split
                // laterally on open ground and seek their family after the dash.
                float fan=m.desert ? .46f*Sin(m.bearing) : .08f*Sin(m.bearing);
                var course=Turn(m.away,fan);
                if(!m.desert) course+=Vector2.ClampMagnitude(near.center*.028f,.24f);
                m.Goal=10*(course+Vector2.ClampMagnitude(near.separate,.56f)).normalized;
                m.Pace=Min(5.4f,(m.desert?5.45f:4.95f)*m.pace);
                return;
            }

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
            m.returning=m.alternate<=0 && (near.lead || !near.family) &&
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
