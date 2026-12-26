using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public enum HuntPhase { Patrolling, Stalking, Pursuing, Pouncing, Feeding, Retreating, Resting }

    public sealed partial class FaunaField
    {
        struct Hunter
        {
            public bool ready;
            public float age, cooldown, look, cover, blind, bearing, scan, fear;
            public double x,z;
            public Vector2 lead, escape;
        }

        // Retain cooldowns across terrain unloads without retaining the animals.
        readonly (int world,uint seed,uint hunter,uint herd,double until)[] truces=new (int,uint,uint,uint,double)[Capacity];
        int truce;
        double ecologyTime;
        public int PredationCount { get; private set; }

        bool Protected(uint hunter,uint family)
        {
            foreach(var pact in truces)
                if(pact.until>ecologyTime && pact.world==world && pact.seed==seed &&
                    (pact.hunter==hunter || pact.herd==family)) return true;
            return false;
        }

        // Only the active pair close to biting range. After a miss allow
        // them to separate even inside the original stand-off distance.
        bool Spaced(in FaunaContact p,double x,double z,bool planning)
        {
            for(int i=0;i<Count;i++)
            {
                ref readonly var other=ref animals[i].pose;
                if(other.Id==p.Id) continue;
                float d=DistanceSq(x-other.East,z-other.North);
                if(d>=3.2f*3.2f) continue;
                if(p.Predator!=other.Predator)
                {
                    // A pursuit waypoint leads a moving quarry. Check its body
                    // at the actual footfall, not at the predicted intercept.
                    if(planning && p.Predator && p.Quarry==other.Id) continue;
                    if(d>DistanceSq(p.East-other.East,p.North-other.North)) continue;
                    float gap=.68f*(p.Scale+other.Scale);
                    if((p.Quarry==other.Id || other.Quarry==p.Id) && d>=gap*gap) continue;
                }
                return false;
            }
            return true;
        }

        static Vector2 Offset(in FaunaContact from,in FaunaContact to) =>
            new((float)(to.East-from.East),(float)(to.North-from.North));

        // Use terrain and rock footprints beyond the collider radius.
        // The local ray catches trunks and hull plating.
        bool Sight(in Animal a,in Animal b,float distance)
        {
            float y=a.ground+.82f*a.pose.Scale, end=b.ground+.77f*b.pose.Scale;
            int n=CeilToInt(distance/1.6f);
            for(int i=1;i<n;i++)
            {
                float t=i/(float)n;
                double x=a.pose.East+(b.pose.East-a.pose.East)*t;
                double z=a.pose.North+(b.pose.North-a.pose.North)*t;
                if(!TryFloor(x,z,out float ground) || ground>Lerp(y,end,t)-.08f || OverlapsRock(x,z,.34f))
                    return false;
            }
            return !Physics.Linecast(inverse*Relative(a.pose.East,a.pose.North,y),
                inverse*Relative(b.pose.East,b.pose.North,end),Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
        }

        void PerceiveHunters(float dt)
        {
            ecologyTime+=dt;
            var wind=game.weather.Airflow.SurfaceWind;
            var scent=Vector2.ClampMagnitude(new Vector2(wind.x,wind.z)*.18f,1);
            for(int i=0;i<Count;i++)
            {
                ref var a=ref animals[i];
                ref var p=ref a.pose;
                if(!p.Predator) continue;
                ref var h=ref a.hunt;
                if(!h.ready)
                {
                    h.ready=true;
                    h.bearing=Tau*Herd.Vigilance(p.Id);
                    if(p.Stamina<=0)
                    {
                        p.Stamina=1;
                        p.Hunger=.62f+.27f*Herd.Vigilance(p.Id^0x657c5u);
                    }
                }
                if((h.look-=dt)<=0)
                {
                    h.look=.35f;
                    h.cover=Habitat.Sample(p.East,p.North,a.ground,a.slope).Grass;
                }
                for(int j=0;j<Count;j++)
                {
                    ref var b=ref animals[j];
                    ref var prey=ref b.pose;
                    if(prey.Predator || prey.Alert!=Vector2.zero) continue;
                    var delta=Offset(in p,in prey);
                    if(delta.sqrMagnitude>26*26) continue;
                    float d=delta.magnitude;
                    var away=delta.normalized;
                    float smell=Max(0,Vector2.Dot(away,scent));
                    float hearing=p.Running?10:p.Rest>.5f?2:4;
                    bool seen=d<hearing+smell*5;
                    if(!seen && p.Rest<.5f)
                    {
                        float facing=Clamp01(.55f-.65f*Vector2.Dot(away,prey.Direction));
                        float vision=(prey.Sentinel?20:14)*(.45f+.55f*facing);
                        vision*=1-.52f*p.Vigilance*h.cover;
                        if(prey.Feeding || prey.Rest>.6f) vision*=.62f;
                        seen=d<(p.Running?24:vision) && Sight(in a,in b,d);
                    }
                    if(seen) prey.Alert=away;
                }
            }
        }

        int Live(uint id)
        {
            for(int i=0;i<Count;i++) if(animals[i].pose.Id==id) return i;
            return -1;
        }

        // Do not remove the final member of a local family. A calf with
        // close adult escorts is a poorer target than an isolated elder.
        bool Exposed(int index,out float protection)
        {
            ref readonly var p=ref animals[index].pose;
            protection=0;
            bool kin=false;
            for(int i=0;i<Count;i++)
            {
                ref readonly var other=ref animals[i].pose;
                if(i==index || other.Predator || other.Herd!=p.Herd) continue;
                kin=true;
                float d=DistanceSq(other.East-p.East,other.North-p.North);
                if(d<9*9) protection+=(1-d/81)*other.Maturity;
            }
            return kin;
        }

        int SelectPrey(in Animal a)
        {
            float best=float.PositiveInfinity;
            int chosen=-1;
            for(int i=0;i<Count;i++)
            {
                ref readonly var b=ref animals[i];
                ref readonly var prey=ref b.pose;
                if(prey.Predator) continue;
                var delta=Offset(in a.pose,in prey);
                if(delta.sqrMagnitude>60*60 || DistanceSq(a.homeX-prey.East,a.homeZ-prey.North)>76*76 ||
                    !Exposed(i,out float guard) || Protected(a.pose.Id,prey.Herd)) continue;
                float d=delta.magnitude;
                float score=d+guard*6+prey.Vitality*5+prey.Maturity*3+(prey.Running?10:0);
                if(score>=best || !Sight(in a,in b,d)) continue;
                bool claimed=false;
                for(int j=0;j<Count;j++)
                {
                    ref readonly var other=ref animals[j].pose;
                    if(!other.Predator || other.Quarry==0) continue;
                    int victim=Live(other.Quarry);
                    if(victim>=0 && animals[victim].pose.Herd==prey.Herd) { claimed=true; break; }
                }
                if(claimed) continue;
                best=score;
                chosen=i;
            }
            return chosen;
        }

        static void Phase(ref Animal a,HuntPhase next)
        {
            if(a.pose.Hunt==next) return;
            a.pose.Hunt=next;
            a.hunt.age=0;
            a.trail.Clear();
        }

        static void BreakOff(ref Animal a,float delay)
        {
            a.pose.Quarry=0;
            a.hunt.cooldown=Max(a.hunt.cooldown,delay);
            a.hunt.scan=a.hunt.blind=0;
            Phase(ref a,HuntPhase.Retreating);
        }

        void Hunt(int index,float dt)
        {
            ref var a=ref animals[index];
            ref var p=ref a.pose;
            ref var h=ref a.hunt;
            ref var m=ref a.member;
            m.Goal=m.Facing=default;
            m.Pace=0;
            m.Feeding=m.Watching=m.Running=false;
            h.age+=dt;
            h.cooldown=Max(0,h.cooldown-dt);
            h.fear=Max(0,h.fear-dt);
            p.Hunger=Clamp01(p.Hunger+dt*(p.Running?.008f:.0038f));
            p.Stamina=Clamp01(p.Stamina+dt*(p.Running?-.095f:p.Rest>.55f?.10f:.025f));
            var home=new Vector2((float)(a.homeX-p.East),(float)(a.homeZ-p.North));
            if(p.Alert!=Vector2.zero)
            {
                h.escape=p.Alert;
                h.fear=2.6f;
                BreakOff(ref a,13);
            }
            if(h.fear>0)
            {
                m.Goal=h.escape*10;
                m.Pace=Max(3.2f,6.7f*p.Stamina);
                m.Running=true;
            }
            else if(p.Hunt==HuntPhase.Feeding) Feed(ref a,dt);
            else
            {
                if(p.Quarry!=0 && (home.sqrMagnitude>86*86 || p.Stamina<.13f))
                    BreakOff(ref a,18);
                if(p.Quarry==0 && p.Hunger>=.61f && p.Stamina>.68f && h.cooldown<=0 &&
                    home.sqrMagnitude<48*48 && (h.scan-=dt)<=0)
                {
                    h.scan=.86f;
                    int target=SelectPrey(in a);
                    if(target>=0)
                    {
                        p.Quarry=animals[target].pose.Id;
                        h.blind=0;
                        Phase(ref a,HuntPhase.Stalking);
                    }
                }
                if(p.Quarry!=0) Pursue(ref a,dt);
                else RangeHome(ref a,home);
            }

            bool settle=p.Hunt==HuntPhase.Resting && p.Speed<.01f && Abs(m.Turn)<.01f;
            if(Herd.Settle(ref m,settle,m.Running,dt)>0)
            {
                m.Goal=m.Facing=default;
                m.Pace=0;
            }
            m.Pace*=p.PaceFactor/p.Scale;
            p.Rest=m.Rest;
            p.Running=m.Running;
            p.Watching=m.Watching;
            p.Sentinel=p.Regrouping=false;
        }

        static void RangeHome(ref Animal a,Vector2 home)
        {
            ref var p=ref a.pose;
            ref var h=ref a.hunt;
            ref var m=ref a.member;
            if(home.sqrMagnitude>43*43 || p.Hunt==HuntPhase.Retreating && home.sqrMagnitude>17*17)
            {
                Phase(ref a,HuntPhase.Retreating);
                m.Goal=home;
                m.Pace=1.9f;
                return;
            }
            if(a.slope.y>.985f && (p.Hunger<.40f || p.Stamina<.6f ||
                p.Hunt==HuntPhase.Resting && (p.Stamina<.94f || h.age<12)))
            {
                Phase(ref a,HuntPhase.Resting);
                return;
            }
            Phase(ref a,HuntPhase.Patrolling);
            var leg=home+Bearing(h.bearing)*21;
            if(leg.sqrMagnitude<4 || h.age>18)
            {
                h.bearing+=1.16f;
                h.age=0;
            }
            m.Goal=leg;
            m.Pace=1.18f;
            m.Watching=true;
        }

        void Pursue(ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            ref var h=ref a.hunt;
            ref var m=ref a.member;
            int target=Live(p.Quarry);
            if(target<0 || !Exposed(target,out _)) { BreakOff(ref a,13); return; }
            ref readonly var b=ref animals[target];
            ref readonly var prey=ref b.pose;
            var delta=Offset(in p,in prey);
            float distance=delta.magnitude;
            if(distance>65 || h.age>42 || p.Hunt==HuntPhase.Pouncing && h.age>.58f)
            {
                BreakOff(ref a,17);
                return;
            }
            // Once behind a ridge only the last sighting is available.
            if(Sight(in a,in b,distance))
            {
                h.x=prey.East;
                h.z=prey.North;
                h.blind=0;
                h.lead=(Across(prey.Direction)*prey.Travel.x+prey.Direction*prey.Travel.y)*prey.Speed;
            }
            else
            {
                h.blind+=dt;
                if(h.blind>2.1f) { BreakOff(ref a,16); return; }
                delta=new Vector2((float)(h.x-p.East),(float)(h.z-p.North));
                distance=delta.magnitude;
            }
            m.Facing=delta.normalized;
            m.Watching=true;
            if(p.Hunt==HuntPhase.Stalking)
            {
                // Approach from downwind so scent travels away from the herd.
                var wind=game.weather.Airflow.SurfaceWind;
                var flank=Across(m.Facing);
                float side=Vector2.Dot(flank,new Vector2(wind.x,wind.z));
                m.Goal=delta+flank*Clamp(side,-1,1)*Min(6,Max(0,distance-14)*.3f);
                m.Pace=1.42f+.4f*p.Boldness;
                if(h.age>=.42f && h.blind==0 && (distance<13 || prey.Running && distance<24))
                    Phase(ref a,HuntPhase.Pursuing);
                else return;
            }
            if(p.Hunt==HuntPhase.Pursuing && h.blind==0 && distance<3.25f &&
                Vector2.Dot(p.Direction,m.Facing)>.86f && Abs(a.ground-b.ground)<.75f)
            {
                Phase(ref a,HuntPhase.Pouncing);
                p.Stamina=Max(0,p.Stamina-.055f);
            }
            m.Running=true;
            m.Pace=7.6f+.76f*p.Boldness;
            m.Goal=delta+h.lead*Min(.72f,distance*.09f);
            if(p.Hunt==HuntPhase.Pouncing) m.Goal=p.Direction*3.1f;
        }

        void Feed(ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            for(int i=0;i<CarcassCount;i++)
            {
                ref var body=ref remains[i];
                if(body.pose.Id!=p.Quarry) continue;
                if(body.meat<=0 || p.Hunger<=.09f || a.hunt.age>22) break;
                var delta=Offset(in p,in body.pose);
                float error=delta.magnitude-1.23f*p.Scale;
                m.Facing=delta.normalized;
                if(Abs(error)>.14f)
                {
                    m.Pace=Min(1.6f,.24f+1.5f*Abs(error));
                    m.Goal=m.Facing*error;
                }
                else if(Vector2.Dot(p.Direction,m.Facing)>.95f && p.Speed<.1f)
                {
                    m.Feeding=true;
                    p.FeedingOn=body.pose.Name;
                    if(p.Graze>.80f)
                    {
                        float meal=Min(dt*.084f,body.meat);
                        body.meat-=meal;
                        p.Hunger=Max(0,p.Hunger-meal);
                    }
                }
                return;
            }
            if(game.Crew?.Get<CrewMortality>()?.Awaiting((world,seed,p.Quarry))==true) return;
            BreakOff(ref a,120);
        }

        static void Stance(ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            p.Feeding=a.member.Feeding && p.Rest==0;
            if(!p.Feeding) p.FeedingOn=null;
            p.Plant=p.Feeding?a.member.Facing*(1.23f*p.Scale):default;
            p.Graze=MoveTowards(p.Graze,p.Feeding?1:0,dt*1.65f);
            p.Alarm=MoveTowards(p.Alarm,p.Running?1:0,dt*4);
            p.Vigilance=MoveTowards(p.Vigilance,p.Hunt==HuntPhase.Stalking?1:0,dt*2.5f);
            p.Pounce=p.Hunt==HuntPhase.Pouncing?Sin(PI*Clamp01(a.hunt.age/.58f)):MoveTowards(p.Pounce,0,dt*3);
            var aim=p.Alert!=Vector2.zero?-p.Alert:a.member.Facing;
            p.Attention=MoveTowards(p.Attention,Vector2.Dot(Across(p.Direction),aim),dt*4);
        }

        void ResolveHunts(float dt)
        {
            // Resolve after everyone has moved. Collapse can swap the last
            // animal into the victim slot, so never retain refs across it.
            for(int i=Count-1;i>=0;i--)
            {
                if(i>=Count) continue;
                ref var a=ref animals[i];
                ref var p=ref a.pose;
                if(!p.Predator || p.Hunt!=HuntPhase.Pouncing || p.Pounce<.72f) continue;
                int target=Live(p.Quarry);
                if(target<0 || !Exposed(target,out _)) continue;
                ref readonly var b=ref animals[target];
                ref readonly var prey=ref b.pose;
                var delta=Offset(in p,in prey);
                if(delta.sqrMagnitude>3.2f*3.2f || Abs(a.ground-b.ground)>.53f) continue;
                // Project the extended jaws onto the animal's torso capsule.
                var jaws=p.Direction*((1.52f+.20f*p.Pounce)*p.Scale)-delta;
                float along=Clamp(Vector2.Dot(jaws,prey.Direction),-.58f*prey.Scale,.52f*prey.Scale);
                float bite=.20f*p.Scale+.29f*prey.Scale;
                if((jaws-prey.Direction*along).sqrMagnitude>bite*bite || !Sight(in a,in b,delta.magnitude)) continue;
                Phase(ref a,HuntPhase.Feeding);
                p.Running=a.member.Running=false;
                // Plant the forefeet at contact. Limit the follow-through
                // to the space remaining before the mouth reaches the body.
                float gap=Max(0,delta.magnitude-1.23f*p.Scale);
                p.Speed=Min(p.Speed,Sqrt(2*2.8f*gap));
                truces[truce]=(world,seed,p.Id,prey.Herd,ecologyTime+120);
                truce=(truce+1)%truces.Length;
                Collapse(target,p.Direction,new Contact {speed=1.1f,time=1},dt,p.Id);
            }
        }
    }
}
