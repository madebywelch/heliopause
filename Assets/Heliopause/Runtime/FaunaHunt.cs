using System;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public enum HuntPhase { Patrolling, Stalking, Pursuing, Pouncing, Feeding, Retreating, Resting, Waiting, Dragging }

    // One female holds a range. She walks its crossings, lies up near one with
    // the wind in her face, and goes for the one that lags. Whether she gets it
    // is a matter of metres, breath and who looked up in time. Nothing is rolled.
    public sealed partial class FaunaField
    {
        const float Roam=380;       // Radius of a range
        const float Patience=600;   // Seconds she will lie in wait
        const float Burst=11;       // Metres from which she goes for one that looks away
        const float Ken=48;         // And at which she picks one out

        struct Hunter
        {
            public bool ready,posted,dragged,walker;
            public float age,cooldown,look,cover,blind,bearing,scan,fear,empty;
            public double x,z,postEast,postNorth;
            public Vector2 lead,escape,tow,watch; // The last is the way she looks from her post
            public float frozen;                  // Seconds she has held still under their eyes
        }

        public int PredationCount { get; private set; }
        internal int AttemptCount { get; private set; }
        int glances; // Sight lines left between hunters and prey this tick

        // Room between two bodies. A pair that means to meet comes close, and
        // nobody is ever held where it already stands.
        bool Spaced(in FaunaContact p,double x,double z,bool planning)
        {
            for(int i=0;i<Count;i++)
            {
                ref readonly var other=ref animals[i].pose;
                if(other.Id==p.Id) continue;
                float d=DistanceSq(x-other.East,z-other.North);
                if(d>=3.2f*3.2f) continue;
                if(d>DistanceSq(p.East-other.East,p.North-other.North)) continue;
                if(p.Predator!=other.Predator)
                {
                    // A pursuit waypoint leads a moving quarry. Check its body
                    // at the actual footfall, not at the predicted intercept.
                    if(planning && p.Predator && p.Quarry==other.Id) continue;
                    float gap=.68f*(p.Scale+other.Scale);
                    if((p.Quarry==other.Id || other.Quarry==p.Id) && d>=gap*gap) continue;
                }
                else if(other.Herd==p.Herd || p.Partner==other.Id)
                {
                    float room=Room(in p,in other);
                    if(d>=room*room) continue;
                }
                return false;
            }
            return true;
        }

        static float Room(in FaunaContact p,in FaunaContact other)
        {
            if(p.Species==FaunaKinds.Ledgehorn) return 1.2f; // A shelf has no room to spare
            float size=.5f*(p.Scale+other.Scale);
            if(p.Partner==other.Id || other.Partner==p.Id) return size*(p.Maturity<1 || other.Maturity<1?.35f:1.5f);
            if(p.Species==FaunaKinds.Lowmane && (p.Act==FaunaAct.Ring || other.Act==FaunaAct.Ring)) return size*1.75f;
            if(p.Act==FaunaAct.Ring || other.Act==FaunaAct.Ring) return size*(p.Maturity<1 || other.Maturity<1?.8f:1.5f);
            // The one that leads must be able to get out from among the others.
            if(p.Act==FaunaAct.Walk && p.Rank==0) return size*1.15f;
            if(p.Maturity<1 || other.Maturity<1) return size*1.6f;
            return p.Act==FaunaAct.Drink || p.Act==FaunaAct.Walk?2.3f*size:2.6f*size;
        }

        static Vector2 Offset(in FaunaContact from,in FaunaContact to) =>
            new((float)(to.East-from.East),(float)(to.North-from.North));

        // Use terrain and rock footprints beyond the collider radius.
        // The local ray catches trunks and hull plating.
        bool Sight(in Animal a,in Animal b,float distance) => Sight(in a,in b.pose,b.ground,distance);

        bool Sight(in Animal a,in FaunaContact prey,float floor,float distance)
        {
            bool small=prey.Species is FaunaKinds.Thimbleback or FaunaKinds.Pocketbill;
            float y=a.ground+.82f*a.pose.Scale, end=floor+(small?FaunaSight.Eye(in prey):.77f*prey.Scale);
            int n=small?CeilToInt(distance/.12f):Min(24,CeilToInt(distance/1.6f));
            for(int i=1;i<n;i++)
            {
                float t=i/(float)n;
                double x=a.pose.East+(prey.East-a.pose.East)*t;
                double z=a.pose.North+(prey.North-a.pose.North)*t;
                if(!TryFloor(x,z,out float ground) || ground>Lerp(y,end,t)-(small?.01f:.08f) || OverlapsRock(x,z,small?.06f:.34f))
                    return false;
            }
            return !Physics.Linecast(inverse*Relative(a.pose.East,a.pose.North,y),
                inverse*Relative(prey.East,prey.North,end),Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
        }

        // The same from the prey's side, where a companion can stand in the way.
        bool InSight(in Animal hunter,in Animal prey,float distance) =>
            !Crowded(in prey,hunter.pose.East,hunter.pose.North,prey.ground+FaunaSight.Eye(in prey.pose),hunter.ground+.8f*hunter.pose.Scale) &&
            Sight(in hunter,in prey,distance);

        // How far off prey that looks straight at her makes her out.
        static float Shown(in FaunaContact p,float cover,bool lookout)
        {
            float far=p.Running?46:p.Hunt is HuntPhase.Stalking or HuntPhase.Waiting?(lookout?26:19)*(1-.52f*cover)*Lerp(.7f,1,p.Speed/.9f):22;
            return p.Rest>.5f?.4f*far:far;
        }

        // What prey reads in a hunter. A walk in the open is watched from far
        // off and grazed through. A crouch, or a run, is another matter. Whoever
        // looks another way learns of her by ear, by nose or from the others.
        void PerceiveHunters(float dt)
        {
            var scent=Vector2.ClampMagnitude(Air*.18f,1);
            glances=5;
            for(int i=0;i<Count;i++)
            {
                ref var a=ref animals[i];
                ref var p=ref a.pose;
                if(!p.Predator || p.Maturity<1) continue;
                ref var h=ref a.hunt;
                if(!h.ready)
                {
                    h.ready=true;
                    h.bearing=Tau*Herd.Vigilance(p.Id);
                    if(p.Stamina<=0)
                    {
                        p.Stamina=1;
                        p.Hunger=.32f+.55f*Herd.Vigilance(p.Id^0x657c5u);
                    }
                }
                if((h.look-=dt)<=0)
                {
                    h.look=.35f;
                    h.cover=Habitat.Sample(p.East,p.North,a.ground,a.slope).Grass;
                }
                bool hidden=p.Hunt is HuntPhase.Stalking or HuntPhase.Waiting;
                for(int j=0;j<Count;j++)
                {
                    if((i+j+senseTurn&3)!=0) continue;
                    ref var b=ref animals[j];
                    ref var prey=ref b.pose;
                    if(prey.Predator || b.shipward) continue;
                    var delta=Offset(in p,in prey);
                    if(delta.sqrMagnitude>75*75) continue;
                    float d=delta.magnitude;
                    var away=delta/Max(.01f,d);
                    float smell=Max(0,Vector2.Dot(away,scent));
                    float hearing=p.Running?14:p.Speed<.1f?1.5f:hidden?2.6f:4;
                    float eye=FaunaSight.See(in prey,-delta,Clamp01(.5f*p.Speed));
                    // It keeps its eyes on her once it has seen her, and looks back as it runs.
                    if(b.mind.hunted>0 && (eye>.1f || prey.Running)) eye=Max(eye,.85f);
                    float vision=eye*Shown(in p,h.cover,prey.Sentinel);
                    if(Night) vision*=.8f;
                    if(b.mind.suspicion>=Stare) vision*=1.3f;
                    bool near=d<hearing+smell*(hidden?9:5);
                    if(!near && d<vision && glances-->0) near=InSight(in a,in b,d);
                    if(near)
                    {
                        b.mind.fright=.35f;
                        b.mind.hunted=4;
                        (b.mind.fromEast,b.mind.fromNorth)=(p.East,p.North);
                    }
                    // She has been seen, and she knows it. They watch her go by.
                    else if(!hidden && !p.Running && p.Rest<.5f && d<70 && eye>0 && b.mind.suspicion<.5f && b.mind.used<1 && glances-->0 && InSight(in a,in b,d))
                    {
                        b.mind.suspicion=.55f;
                        b.mind.used=Min(1,b.mind.used+.34f); // After a few looks they graze on
                        (b.mind.fromEast,b.mind.fromNorth)=(p.East,p.North);
                        prey.Notice=-delta;
                    }
                }
            }
            for(int j=0;j<Count;j++)
            {
                ref var b=ref animals[j];
                b.mind.hunted=Max(0,b.mind.hunted-dt);
                if(b.mind.fright<=0 || b.shipward) continue;
                b.mind.fright-=dt;
                b.pose.Alert=-To(in b.pose,b.mind.fromEast,b.mind.fromNorth).normalized;
                b.menace=2;
                (b.menaceEast,b.menaceNorth)=(b.mind.fromEast,b.mind.fromNorth);
            }
        }

        int Live(uint id)
        {
            if(id==0) return -1;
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

        // The young, the old and the lame, from 0 to 1.
        static float Weakness(in Animal a) =>
            Clamp01(1-a.pose.Vitality*Lerp(.65f,1,a.pose.Maturity)+(a.mind.lame>0?.4f:0));

        // Does she know that it is there? By eye, by ear, or because the wind says so.
        bool Finds(in FaunaContact p,in FaunaContact prey,Vector2 to,float d)
        {
            if(d<(prey.Running?30:9) || FaunaSight.See(in p,to,Clamp01(.4f+prey.Speed))>0) return true;
            var air=Air;
            return d<45 && air.sqrMagnitude>.25f && -Vector2.Dot(to,air)>.6f*d*air.magnitude;
        }

        int SelectPrey(in Animal a,float reach)
        {
            float best=float.PositiveInfinity;
            int chosen=-1;
            for(int i=0;i<Count;i++)
            {
                ref readonly var b=ref animals[i];
                ref readonly var prey=ref b.pose;
                if(prey.Predator || b.mind.act is FaunaAct.Freeze or FaunaAct.Ring) continue;
                var delta=Offset(in a.pose,in prey);
                if(delta.sqrMagnitude>reach*reach || DistanceSq(a.homeX-prey.East,a.homeZ-prey.North)>Roam*Roam || !Exposed(i,out float guard)) continue;
                float d=delta.magnitude;
                float score=d+guard*4-11*Weakness(in b)+(prey.Running?10:0);
                if(score>=best || !Finds(in a.pose,in prey,delta,d) || !Sight(in a,in b,d)) continue;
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
            a.hunt.scan=a.hunt.blind=a.hunt.empty=0;
            a.hunt.posted=false;
            Phase(ref a,HuntPhase.Retreating);
        }

        static bool WildStalker(in Animal a) =>
            a.pose.Predator && a.pose.Maturity>=1 && !a.placed && a.pose.Trust<=0;

        // Let the head lead, then yield ground in short steps. Notice points to
        // the last perceived position while suspicion drains after loss of sight.
        void WatchWalker(ref Animal a)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            m.Watching=true;
            m.Running=false;
            m.Goal=default;
            m.Pace=0;
            p.Focus=p.Notice;
            m.Facing=p.Focus.normalized;
            float room=FaunaTemper.Of(p.Species).Leave;
            if(p.Focus.sqrMagnitude<room*room && p.Act==FaunaAct.Watch && a.shownAge>1.2f &&
                Aligned(in p,m.Facing,.9f)) BackAway(ref a,p.Scale);
        }

        void Hunt(int index,float dt)
        {
            ref var a=ref animals[index];
            ref var p=ref a.pose;
            ref var h=ref a.hunt;
            ref var m=ref a.member;
            m.Goal=m.Facing=p.Focus=default;
            m.Pace=0;
            m.Feeding=m.Watching=m.Running=m.Dash=false;
            h.age+=dt;
            h.cooldown=Max(0,h.cooldown-dt);
            h.fear=Max(0,h.fear-dt);
            // One kill keeps her for ten minutes.
            p.Hunger=Clamp01(p.Hunger+dt*.00095f);
            p.Stamina=Clamp01(p.Stamina+dt*(p.Running?-.135f:p.Rest>.55f?.10f:.03f));
            var home=To(in p,a.homeX,a.homeZ);
            if(p.Alert!=Vector2.zero && a.menace<2)
            {
                h.escape=p.Alert;
                h.fear=2.6f;
                BreakOff(ref a,40);
            }
            bool watching=false;
            bool wary=h.walker && p.Notice!=Vector2.zero && WildStalker(in a);
            if(p.Maturity<1 && h.fear<=0 && Cub(index,ref a,dt)) {}
            else if(h.fear>0)
            {
                m.Goal=h.escape*10;
                m.Pace=Max(3.2f,6.7f*p.Stamina);
                m.Running=true;
            }
            else if(p.Hunt==HuntPhase.Feeding) Feed(ref a,dt);
            else if(p.Hunt==HuntPhase.Dragging) Drag(ref a);
            else if(wary && p.Quarry==0)
            {
                // Rise from cover. Keep the post so she can return to it.
                if(p.Hunt is HuntPhase.Resting or HuntPhase.Waiting) Phase(ref a,HuntPhase.Patrolling);
                watching=true;
            }
            else
            {
                if(p.Quarry!=0 && (home.sqrMagnitude>(Roam+80)*(Roam+80) || p.Stamina<.10f)) BreakOff(ref a,45);
                if(p.Quarry==0 && p.Hunger>=.55f && p.Stamina>.7f && h.cooldown<=0) Seek(ref a,dt);
                else if(p.Quarry==0) h.posted=false;
                if(p.Quarry!=0)
                {
                    Pursue(ref a,dt);
                    // Keep checking the quarry and its escape clock, but do
                    // not chase it through the visitor. Finish a committed leap.
                    float room=.6f*FaunaTemper.Of(p.Species).Look;
                    watching=wary && (p.Hunt is HuntPhase.Stalking or HuntPhase.Pursuing) &&
                        p.Notice.sqrMagnitude<room*room && Vector2.Dot(m.Goal,p.Notice)>=0;
                }
                else if(h.posted) Wait(ref a,dt);
                else Wander(ref a,home);
            }

            if(watching) WatchWalker(ref a);
            bool low=p.Hunt is HuntPhase.Resting or HuntPhase.Waiting && h.fear<=0 && m.Pace==0;
            if(Herd.Settle(ref m,low && p.Speed<.01f && Abs(m.Turn)<.01f,m.Running,dt)>0)
            {
                m.Goal=m.Facing=default;
                m.Pace=0;
            }
            m.Pace*=p.PaceFactor/p.Scale;
            a.shown=watching?FaunaAct.Watch:p.Hunt switch {
                HuntPhase.Stalking=>FaunaAct.Stalk, HuntPhase.Waiting=>FaunaAct.Ambush, HuntPhase.Dragging=>FaunaAct.Drag,
                HuntPhase.Resting=>FaunaAct.Lie, HuntPhase.Patrolling or HuntPhase.Retreating=>FaunaAct.Walk, _=>FaunaAct.Free };
            if(p.Act!=a.shown) a.shownAge=0;
            (p.Act,p.ActAge)=(a.shown,a.shownAge);
            p.Rest=m.Rest;
            p.Running=m.Running;
            p.Watching=m.Watching;
            p.Sentinel=p.Regrouping=false;
        }

        // An old kill first, then a chance on the way, then a place to lie up.
        void Seek(ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            ref var h=ref a.hunt;
            if((h.scan-=dt)>0) return;
            h.scan=h.posted?.35f:.9f;
            for(int i=0;i<CarcassCount;i++)
                if(remains[i].hunter==p.Id && remains[i].meat>.08f && Offset(in p,in remains[i].pose).sqrMagnitude<200*200)
                {
                    p.Quarry=remains[i].pose.Id;
                    Phase(ref a,HuntPhase.Feeding);
                    return;
                }
            if(h.posted)
            {
                if(p.Hunt!=HuntPhase.Waiting) return;
                // Only at one that is close enough for how strong it is.
                int target=SelectPrey(in a,17);
                if(target<0) { SeekForager(ref a); return; }
                ref readonly var b=ref animals[target];
                if(Offset(in p,in b.pose).magnitude>10+6*Weakness(in b)+3*h.age/Patience) return; // And less so as the hours go by
                p.Quarry=b.pose.Id;
                h.blind=0;
                AttemptCount++;
                Phase(ref a,HuntPhase.Pursuing);
                return;
            }
            int near=SelectPrey(in a,Ken);
            if(near>=0)
            {
                p.Quarry=animals[near].pose.Id;
                h.blind=0;
                AttemptCount++;
                Phase(ref a,HuntPhase.Stalking);
                return;
            }
            if(!SeekForager(ref a)) Post(ref a);
        }

        // A mouthful on her route, never a reason to leave her range.
        bool SeekForager(ref Animal a)
        {
            float best=Burst;
            uint id=0;
            foreach(ref readonly var prey in Foragers)
            {
                if(!prey.Exposed || DistanceSq(a.homeX-prey.East,a.homeZ-prey.North)>Roam*Roam) continue;
                var delta=Offset(in a.pose,in prey);
                float d=delta.magnitude;
                if(d>=best || !Finds(in a.pose,in prey,delta,d) || !Sight(in a,in prey,prey.Position.y,d)) continue;
                best=d;
                id=prey.Id;
            }
            if(id==0) return false;
            a.pose.Quarry=id;
            a.hunt.blind=0;
            AttemptCount++;
            Phase(ref a,a.hunt.posted?HuntPhase.Pursuing:HuntPhase.Stalking);
            return true;
        }

        // Nonnegative slots belong to the herd. A bank slot is stored complemented.
        bool Quarry(uint id,out int index,out FaunaContact prey,out float ground)
        {
            index=Live(id);
            if(index>=0)
            {
                prey=animals[index].pose;
                ground=animals[index].ground;
                return Exposed(index,out _);
            }
            for(int i=0;i<2*banks;i++)
            {
                ref readonly var p=ref pairPoses[i];
                if(!p.Exposed || p.Id!=id) continue;
                index=~i;
                prey=p;
                ground=p.Position.y;
                return true;
            }
            prey=default;
            ground=0;
            return false;
        }

        // Where will they come? To the water, or to the end of their walk. She
        // lies below the wind from there, in what cover there is.
        void Post(ref Animal a)
        {
            ref var p=ref a.pose;
            ref var h=ref a.hunt;
            float best=230*230;
            double x=0,z=0;
            bool found=false;
            for(int b=0;b<bandCount;b++)
            {
                var band=bands[b];
                ref readonly var lead=ref animals[band.lead].pose;
                if(lead.Predator || band.count<2) continue;
                bool pool=band.survey==200 && band.scripted && band.plan.Station==LifeStation.Water;
                double e=pool?band.poolEast:band.march?band.plan.NextEast:band.x,n=pool?band.poolNorth:band.march?band.plan.NextNorth:band.z;
                float d=To(in p,e,n).sqrMagnitude;
                if(d>=best || DistanceSq(a.homeX-e,a.homeZ-n)>Roam*Roam) continue;
                (best,x,z,found)=(d,e,n,true);
            }
            if(!found) return;
            var air=Air;
            float down=air.sqrMagnitude>.25f?Atan2(air.x,air.y):Atan2((float)(p.East-x),(float)(p.North-z));
            float most=float.NegativeInfinity;
            var foot=FaunaTemper.Of(p.Species).Foot;
            for(int k=0;k<14;k++)
            {
                float turn=(k%2==0?1:-1)*((k+1)/2)*.24f,far=10.5f+4.5f*Herd.Vigilance(p.Id^(uint)(k*977+(int)LifeClock.Now));
                var at=Bearing(down+turn)*far;
                if(!Support(x+at.x,z+at.y,in foot,out float y,out var up) || Blocked(x+at.x,z+at.y,y,p.Scale)) continue;
                var ground=Habitat.Sample(x+at.x,z+at.y,y,up);
                float score=ground.Grass+.6f*ground.Rock-.35f*Abs(turn);
                if(score<=most) continue;
                most=score;
                (h.postEast,h.postNorth,h.watch,h.posted)=(x+at.x,z+at.y,-at.normalized,true);
            }
        }

        void Wait(ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            ref var h=ref a.hunt;
            ref var m=ref a.member;
            var to=To(in p,h.postEast,h.postNorth);
            if(p.Hunt!=HuntPhase.Waiting)
            {
                Phase(ref a,HuntPhase.Patrolling);
                if(to.magnitude<.7f)
                {
                    // Down with her face to where they will come from.
                    m.Facing=h.watch;
                    if(h.age>12 || Aligned(in p,h.watch,.95f)) Phase(ref a,HuntPhase.Waiting);
                    return;
                }
                m.Goal=to;
                m.Pace=to.magnitude<40?1.05f:1.6f;
                if(h.age>300) BreakOff(ref a,30);
                return;
            }
            bool any=false;
            for(int i=0;i<Count && !any;i++) any=!animals[i].pose.Predator && Offset(in p,in animals[i].pose).sqrMagnitude<150*150;
            h.empty=any?0:h.empty+dt;
            if(h.age>Patience || h.empty>60) BreakOff(ref a,25);
        }

        void Wander(ref Animal a,Vector2 home)
        {
            ref var p=ref a.pose;
            ref var h=ref a.hunt;
            ref var m=ref a.member;
            if(p.Hunt==HuntPhase.Retreating && h.age<14)
            {
                // Walk it off, away from the ones that have seen her.
                m.Goal=home.sqrMagnitude>20*20?home:Bearing(h.bearing)*8;
                m.Pace=1.5f;
                return;
            }
            // Fed or spent, she lies up at the den. Most of her life is this.
            if(p.Hunger<.55f || p.Stamina<.7f || p.Hunt==HuntPhase.Resting && h.age<25)
            {
                if(home.sqrMagnitude>12*12 && p.Hunt!=HuntPhase.Resting)
                {
                    Phase(ref a,HuntPhase.Patrolling);
                    m.Goal=home;
                    m.Pace=1.3f;
                    return;
                }
                if(a.slope.y>.96f) { Phase(ref a,HuntPhase.Resting); return; }
            }
            Phase(ref a,HuntPhase.Patrolling);
            Span<LifeSite> sites=stackalloc LifeSite[12];
            // Her own crossings, and the waters where the others must drink.
            int count=LifeAtlas.Sites(p.Herd,sites);
            // A placed hunter has no surveyed den. Search near her release point.
            uint deme=a.placed?LifeAtlas.DemeAt(a.homeX,a.homeZ):LifeAtlas.DemeOf(p.Herd);
            count+=LifeAtlas.Waters(deme,sites[count..]);
            int leg=(int)(h.bearing*3);
            var to=home+Bearing(h.bearing)*44;
            for(int k=0;k<count;k++)
            {
                ref readonly var site=ref sites[(leg+k)%count];
                if(site.Kind is not (LifeStation.Crossing or LifeStation.Water) ||
                    DistanceSq(site.East-a.homeX,LifeLand.Nearest(site.North,eyeZ)-a.homeZ)>900*900) continue;
                to=To(in p,site.East,LifeLand.Nearest(site.North,eyeZ));
                break;
            }
            // Birds that circle mean something is dead.
            for(int c=0;c<cueCount;c++)
                if(cues[c].Kind is FaunaCueKind.Kite or FaunaCueKind.Carcass && To(in p,cues[c].East,cues[c].North).sqrMagnitude<300*300)
                    to=To(in p,cues[c].East,cues[c].North);
            if(to.sqrMagnitude<5*5 || h.age>240)
            {
                h.bearing+=1.16f;
                h.age=0;
            }
            m.Goal=to;
            m.Pace=1.18f;
            m.Watching=true;
        }

        void Pursue(ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            ref var h=ref a.hunt;
            ref var m=ref a.member;
            if(!Quarry(p.Quarry,out int target,out var prey,out float ground)) { BreakOff(ref a,20); return; }
            var delta=Offset(in p,in prey);
            float distance=delta.magnitude;
            if(distance>65 || h.age>(p.Hunt==HuntPhase.Stalking?90:42) || p.Hunt==HuntPhase.Pouncing && h.age>.58f || target>=0 && animals[target].mind.act==FaunaAct.Ring && animals[target].mind.age>1.5f)
            {
                BreakOff(ref a,50);
                return;
            }
            // Once behind a ridge only the last sighting is available.
            if(Sight(in a,in prey,ground,distance))
            {
                h.x=prey.East;
                h.z=prey.North;
                h.blind=0;
                h.lead=(Across(prey.Direction)*prey.Travel.x+prey.Direction*prey.Travel.y)*prey.Speed;
            }
            else
            {
                h.blind+=dt;
                if(h.blind>2.1f) { BreakOff(ref a,30); return; }
                delta=To(in p,h.x,h.z);
                distance=delta.magnitude;
            }
            m.Facing=delta.normalized;
            m.Watching=true;
            p.Focus=delta;
            if(p.Hunt==HuntPhase.Stalking)
            {
                // Round into the part that it does not see, where the wind takes her
                // scent away from it, and only then straight in.
                bool open=FaunaSight.See(in prey,-delta,1)>0;
                m.Goal=delta;
                if(open && distance>12 && h.age<60)
                {
                    var here=-delta/Max(.01f,distance);
                    var lee=(.9f*Vector2.ClampMagnitude(Air*.4f,1)-prey.Gaze.Facing).normalized;
                    float turn=Atan2(here.y*lee.x-here.x*lee.y,Vector2.Dot(here,lee));
                    m.Goal+=Turned(here,Clamp(turn,-.55f,.55f))*Clamp(distance-3,15,24);
                }
                // She freezes under a raised head, for as long as she has the patience.
                bool caught=Watched(in p,h.cover);
                h.frozen=caught?h.frozen+dt:Max(0,h.frozen-2*dt);
                m.Pace=caught && h.frozen<9?0:(1.42f+.4f*p.Boldness)*(caught?.6f:1);
                if(h.age>=.42f && h.blind==0 && (distance<(open?11.5f:Burst) || prey.Running && distance<17))
                    Phase(ref a,HuntPhase.Pursuing);
                else if(prey.Running && h.age>.6f) { BreakOff(ref a,35); return; }
                else return;
            }
            if(p.Hunt==HuntPhase.Pursuing && h.blind==0 && distance<3.25f &&
                Vector2.Dot(p.Direction,m.Facing)>.86f && Abs(a.ground-ground)<.75f)
            {
                Phase(ref a,HuntPhase.Pouncing);
                p.Stamina=Max(0,p.Stamina-.055f);
            }
            m.Running=true;
            m.Pace=7.6f+.6f*p.Boldness;
            m.Goal=delta+h.lead*Min(.72f,distance*.09f);
            if(p.Hunt==HuntPhase.Pouncing) m.Goal=p.Direction*3.1f;
        }

        // Would one of them see her if she took another step? Only heads that are up count.
        bool Watched(in FaunaContact p,float cover)
        {
            for(int j=0;j<Count;j++)
            {
                ref readonly var prey=ref animals[j].pose;
                if(prey.Predator || prey.Gaze.Bow>.5f) continue;
                var to=Offset(in prey,in p);
                float far=1.35f*FaunaSight.See(in prey,to,1)*Shown(in p,cover,prey.Sentinel);
                if(to.sqrMagnitude<far*far) return true;
            }
            return false;
        }

        int Body(uint id)
        {
            for(int i=0;i<CarcassCount;i++) if(remains[i].pose.Id==id) return i;
            return -1;
        }

        void Feed(ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            if(p.Quarry==0 && p.FeedingOn=="THIMBLEBACK")
            {
                m.Feeding=true;
                if(a.hunt.age>1.5f) BreakOff(ref a,20);
                return;
            }
            int index=Body(p.Quarry);
            if(index<0)
            {
                if(game.Crew?.Get<CrewMortality>()?.Pending(p.Quarry)!=true) BreakOff(ref a,20);
                return;
            }
            ref var body=ref remains[index];
            if(body.meat<=0 || p.Hunger<=.09f || a.hunt.age>50) { BreakOff(ref a,20); a.hunt.age=20; return; }
            var delta=Offset(in p,in body.pose);
            float error=delta.magnitude-1.23f*p.Scale;
            m.Facing=delta.normalized;
            p.Focus=delta;
            if(Abs(error)>.14f)
            {
                m.Pace=Min(1.6f,.24f+1.5f*Abs(error));
                m.Goal=m.Facing*error;
                return;
            }
            if(!a.hunt.dragged && a.hunt.age>1.5f && p.Maturity>=1)
            {
                // Out of the open before the smell brings company.
                a.hunt.dragged=true;
                float best=Habitat.Sample(p.East,p.North,a.ground,a.slope).Grass+.12f;
                a.hunt.tow=default;
                for(int k=0;k<8;k++)
                {
                    var way=Bearing(k*Tau/8)*13;
                    if(!Support(p.East+way.x,p.North+way.y,in FaunaTemper.Of(p.Species).Foot,out float y,out var up)) continue;
                    float cover=Habitat.Sample(p.East+way.x,p.North+way.y,y,up).Grass;
                    if(cover<=best) continue;
                    best=cover;
                    a.hunt.tow=way;
                }
                if(a.hunt.tow!=default)
                {
                    (a.hunt.x,a.hunt.z)=(p.East+a.hunt.tow.x,p.North+a.hunt.tow.y);
                    Phase(ref a,HuntPhase.Dragging);
                    return;
                }
            }
            if(Vector2.Dot(p.Direction,m.Facing)<=.95f || p.Speed>=.1f) return;
            m.Feeding=true;
            p.FeedingOn=body.pose.Name;
            if(p.Graze<=.80f) return;
            float meal=Min(dt*.05f,body.meat);
            body.meat-=meal;
            p.Hunger=Max(0,p.Hunger-meal);
        }

        // Backwards, a pull at a time, with the body in her jaws.
        void Drag(ref Animal a)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            int index=Body(p.Quarry);
            var to=To(in p,a.hunt.x,a.hunt.z);
            if(index<0 || to.magnitude<1 || a.hunt.age>45) { Phase(ref a,HuntPhase.Feeding); a.hunt.dragged=true; return; }
            m.Facing=Offset(in p,in remains[index].pose).normalized;
            p.Focus=m.Facing*(1.23f*p.Scale);
            m.Goal=to.normalized*1.2f;
            m.Pace=.62f+.3f*Sin(a.hunt.age*3.1f);
        }

        // With her at its heels it throws itself to one side. She is the faster
        // and the heavier, and swings wide.
        void Jink(int index,ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            ref var mind=ref a.mind;
            if(a.menace<2 || p.Speed<3) return;
            var from=To(in p,a.menaceEast,a.menaceNorth);
            if(from.sqrMagnitude>5.2f*5.2f) return;
            if((mind.timer-=dt)<=0)
            {
                mind.timer=.7f+.8f*Chance(ref mind);
                mind.side=Vector2.Dot(Across(p.Direction),from)>0?-1:1;
            }
            a.member.Goal=Turned(-from.normalized,.95f*mind.side)*9;
        }

        // Whoever watches, the body follows the jaws that hold it.
        void Tow()
        {
            for(int i=0;i<Count;i++)
            {
                ref readonly var a=ref animals[i];
                if(a.pose.Act!=FaunaAct.Drag) continue;
                for(int k=0;k<CarcassCount;k++)
                {
                    ref var body=ref remains[k];
                    if(body.hunter!=a.pose.Id) continue;
                    var gap=Offset(in body.pose,in a.pose);
                    float pull=gap.magnitude-1.23f*a.pose.Scale;
                    if(pull<=0 || pull>4) continue;
                    var step=gap.normalized*pull;
                    double x=body.pose.East+step.x,z=body.pose.North+step.y;
                    if(!TryFloor(x,z,out float y)) continue;
                    (body.pose.East,body.pose.North,body.ground)=(x,z,y);
                    body.normal=Vector3.Slerp(body.normal,a.slope,.1f);
                }
            }
        }

        // Too young to hunt. It goes where she goes, and lies flat when she does.
        bool Cub(int index,ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            int mother=-1;
            for(int j=First(index);j>=0;j=Next(j)) if(j!=index && animals[j].pose.Maturity>=1) mother=j;
            if(mother<0) return false;
            ref readonly var b=ref animals[mother];
            var to=Offset(in p,in b.pose);
            p.Quarry=0;
            if(b.pose.Hunt is HuntPhase.Waiting or HuntPhase.Stalking or HuntPhase.Pursuing or HuntPhase.Pouncing or HuntPhase.Resting && to.magnitude<16)
            {
                Phase(ref a,HuntPhase.Resting);
                return true;
            }
            Phase(ref a,HuntPhase.Patrolling);
            float gap=3.4f+p.Id%3;
            if(to.magnitude<=gap) { m.Facing=to.normalized; return true; }
            m.Goal=to.normalized*(to.magnitude-gap);
            m.Pace=Min(3.4f,.5f+.8f*(to.magnitude-gap));
            return true;
        }

        static void Stance(ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            p.Feeding=a.member.Feeding && p.Rest==0;
            if(!p.Feeding) p.FeedingOn=null;
            p.Plant=p.Feeding?a.member.Facing*(1.23f*p.Scale):default;
            p.Graze=MoveTowards(p.Graze,p.Feeding?1:0,dt*1.65f);
            p.Alarm=MoveTowards(p.Alarm,p.Running?1:0,dt*4);
            bool intent=p.Act==FaunaAct.Watch || p.Hunt is HuntPhase.Stalking or HuntPhase.Waiting;
            p.Vigilance=MoveTowards(p.Vigilance,intent?1:0,dt*2.5f);
            p.Pounce=p.Hunt==HuntPhase.Pouncing?Sin(PI*Clamp01(a.hunt.age/.58f)):MoveTowards(p.Pounce,0,dt*3);
            var aim=p.Alert!=Vector2.zero?-p.Alert:p.Notice!=Vector2.zero?p.Notice.normalized:a.member.Facing;
            // From her post she looks to both sides.
            p.Attention=MoveTowards(p.Attention,aim==Vector2.zero && p.Hunt==HuntPhase.Waiting?.6f*p.Gaze.Sway:FaunaSight.Aside(p.Direction,aim),dt*4);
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
                if(!Quarry(p.Quarry,out int target,out var prey,out float ground)) continue;
                var delta=Offset(in p,in prey);
                if(delta.sqrMagnitude>3.2f*3.2f || Abs(a.ground-ground)>.53f) continue;
                // Project the extended jaws onto the animal's torso capsule.
                var jaws=p.Direction*((1.52f+.20f*p.Pounce)*p.Scale)-delta;
                float along=Clamp(Vector2.Dot(jaws,prey.Direction),-.58f*prey.Scale,.52f*prey.Scale);
                float bite=.20f*p.Scale+.29f*prey.Scale;
                if((jaws-prey.Direction*along).sqrMagnitude>bite*bite || !Sight(in a,in prey,ground,delta.magnitude)) continue;
                Phase(ref a,HuntPhase.Feeding);
                a.hunt.dragged=false;
                p.Running=a.member.Running=false;
                // Plant the forefeet at contact. Limit the follow-through
                // to the space remaining before the mouth reaches the body.
                float gap=Max(0,delta.magnitude-1.23f*p.Scale);
                p.Speed=Min(p.Speed,Sqrt(2*2.8f*gap));
                if(target<0)
                {
                    // Swallowed on the spot. No herd ledger or full carcass.
                    taken[prey.Herd]=prey.Seat;
                    pairPoses[~target]=default;
                    PredationCount++;
                    p.Hunger=Max(0,p.Hunger-.015f);
                    p.FeedingOn=prey.Name;
                    p.Quarry=0;
                    continue;
                }
                Collapse(target,p.Direction,new Contact {speed=1.1f,time=1},dt,p.Id);
            }
        }
    }
}
