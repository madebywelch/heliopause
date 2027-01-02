using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The mind of the Ferndiver. A pair holds a patch of wood for life and walks
    // its border past the same twigs in the same order. Met by a stranger, each of
    // them stands dead still and trusts to its coat, and then is gone.
    public sealed partial class FaunaField
    {
        internal const float Freeze=25, Dive=12, Border=110, Refuge=40;
        const float ShyRound=2*930; // The border is walked once in two rounds

        struct Shy
        {
            public uint id;
            public float still,hold,bark,gone,look,closing,turned;
            public float best,stuck;     // The nearest it has come to the end of a dive, and for how long it has come no nearer
            public Vector2 tried;        // A way that proved to be shut
            public bool diving;
            public int heading;
            public float score;
            public Vector2 away;
            public double due,wantEast,wantNorth; // Where it means to be, asked for four times a second
            public FaunaAct want;
            public double startEast,startNorth,east,north; // Takeoff and refuge
            public Vector2 threat;
            public double seenEast,seenNorth;
            public bool tracking;
        }
        readonly Shy[] shies=new Shy[12];

        ref Shy Shyness(uint id)
        {
            int free=0;
            for(int i=0;i<shies.Length;i++)
            {
                if(shies[i].id==id) return ref shies[i];
                if(shies[i].id==0 || Time.time-shies[i].gone>30 && shies[free].id!=0) free=i;
            }
            shies[free]=new Shy{id=id,gone=Time.time};
            return ref shies[free];
        }

        // How well a place hides an animal half a metre tall, from the map of the
        // woods. Where that map is silent, from the ferns that would grow there.
        internal static float Cover(double east,double north)
        {
            if(LifeLand.Sample(east,north,out var g)) return Clamp01(Max(g.Canopy,.8f*g.Fringe));
            var h=Habitat.Sample(east,north,OceanWorld.IntactHeight(east,north),Vector3.up);
            return h.Suitable(1)?h.Abundance(1):.25f*h.Region.Woodland;
        }
        const float Hidden=.42f;

        // Where one of a pair should be now, and what it does there. A function of the
        // family, the seat and the clock. Seats are he, she and the calf.
        internal static void ShyPlan(uint herd,int seat,double homeEast,double homeNorth,double now,float years,out double east,out double north,out FaunaAct act)
        {
            float border=LifeAtlas.PatrolRadius(homeEast,homeNorth,Border);
            float Unit(uint k) => Herd.Vigilance(unchecked(herd*747796405u+k*2654435761u));
            (double,double) Spot(uint k,float least,float most)
            {
                // The best hidden of a few places in this direction, inside the border.
                float angle=Tau*Unit(k),best=-1;
                double e=homeEast,n=homeNorth;
                for(int i=0;i<4;i++)
                {
                    float r=Lerp(least,most,Herd.Vigilance(herd+k*31u+(uint)i*977u))*border,a=angle+.35f*(i-1.5f);
                    double x=homeEast+r*Sin(a),z=homeNorth+r*Cos(a);
                    float c=Cover(x,z);
                    if(c<=best) continue;
                    best=c; e=x; n=z;
                }
                return (e,n);
            }
            double clock=now+ShyRound*Unit(3);
            long tour=(long)Math.Floor(clock/ShyRound);
            float at=(float)(clock-tour*ShyRound);
            var (denE,denN)=Spot(7,.05f,.35f);
            if(seat>=2 && years<.2f)
            {
                // Hidden and flat for its first weeks. It rises to be nursed when both parents have come and looked for a minute.
                bool nursed=Nursing(at);
                (east,north,act)=(denE,denN,nursed?FaunaAct.Nurse:FaunaAct.Lie);
                return;
            }
            if(Parents(at))
            {
                float side=Tau*Unit(20+(uint)seat);
                (east,north,act)=(denE+4*Sin(side),denN+4*Cos(side),Nursing(at)?FaunaAct.Guard:FaunaAct.Watch);
                return;
            }
            int posts=12+(int)(9*Unit(5));
            const float walk=620,pause=6;
            // He goes first. She follows and touches what he touched.
            float mine=at-(seat==0?0:seat==1?9:16);
            if(mine is >0 and <walk)
            {
                float each=walk/posts;
                int k=(int)(mine/each);
                float s=mine-k*each;
                var (e0,n0)=Post(k);
                var (e1,n1)=Post((k+1)%posts);
                float t=Clamp01((s-pause)/(each-pause));
                (east,north,act)=(e0+(e1-e0)*t,n0+(n1-n0)*t,s<pause?FaunaAct.Mark:FaunaAct.Walk);
                return;
            }
            // Between tours they browse from thicket to thicket, a little apart, and rest at noon of the round.
            long patch=(long)Math.Floor(clock/155);
            (east,north)=Spot((uint)(patch%7)+40,.10f,.72f);
            float apart=Tau*Unit((uint)(patch&1023)+(uint)seat*17+90);
            east+=3.4*Sin(apart)*(seat==0?0:1); north+=3.4*Cos(apart)*(seat==0?0:1);
            act=(patch&3)==2?FaunaAct.Lie:FaunaAct.Graze;

            (double,double) Post(int k)
            {
                float a=Tau*(k+.5f*Unit(200+(uint)k))/posts,best=-1;
                float dx=Sin(a),dz=Cos(a);
                float reach=border<Border?LifeAtlas.PatrolRadius(homeEast,homeNorth,Border,dx,dz):Border;
                double e=0,n=0;
                for(int i=0;i<3;i++)
                {
                    float r=reach*(.96f-.13f*i);
                    double x=homeEast+r*dx,z=homeNorth+r*dz;
                    float c=Cover(x,z)-.08f*i;
                    if(c<=best) continue;
                    best=c; e=x; n=z;
                }
                return (e,n);
            }
        }
        // A visit to the calf in each round: a minute of looking, then a minute of milk.
        static bool Parents(float at) => at%930 is >700 and <850;
        static bool Nursing(float at) => at%930 is >765 and <835;

        internal static bool DiveNow(bool shipward,float near,float dive,float freeze,float closing,float hunter) =>
            shipward || near<dive || near<freeze && (closing>4.2f || hunter<freeze*.8f);

        partial void DecideShy(int index,float dt,ref bool decided)
        {
            decided=true;
            ref var a=ref animals[index];
            ref var p=ref a.pose;
            ref var state=ref a.member;
            ref var shy=ref Shyness(p.Id);
            shy.gone=Time.time;
            p.Focus=default;
            a.food=false; a.plant=default;
            state.Feeding=state.Regrouping=state.Sentinel=false;
            state.Goal=state.Facing=default;
            state.Pace=0;
            float size=Max(.1f,p.Scale);

            // The nearest stranger: a person, a ship under power, or a hunter.
            float near=Nearest(p.East,p.North,a.ground,false,out var where),hunter=Nearest(p.East,p.North,a.ground,true,out var stalker);
            // One that it has neither seen, heard nor smelt is not there. Once met, it
            // does not lose sight of him.
            if(!shy.diving && shy.hold<=0)
            {
                if(!Knows(in a,where,false)) near=float.PositiveInfinity;
                if(!Knows(in a,stalker,true)) hunter=float.PositiveInfinity;
            }
            if(hunter<near) (near,where)=(hunter,stalker);
            shy.threat=new Vector2(where.x,where.z);
            // Measure the stranger on the ground. Closing the gap on its own
            // first step used to make a motionless watcher startling again.
            double eSeen=p.East+where.x,nSeen=p.North+where.z;
            float speed=0,closing=0;
            if(shy.tracking && near<80 && dt>0)
            {
                var drift=new Vector2((float)(eSeen-shy.seenEast),(float)(nSeen-shy.seenNorth))/dt;
                speed=Min(20,drift.magnitude);
                closing=Clamp(-Vector2.Dot(drift,shy.threat.normalized),0,20);
            }
            shy.closing=Lerp(closing,shy.closing,Exp(-5*dt));
            shy.look=Lerp(speed,shy.look,Exp(-5*dt));
            bool seen=near<80;
            shy.tracking=seen;
            if(seen) (shy.seenEast,shy.seenNorth)=(eSeen,nSeen);
            // Bolder in the dusk and at night, when it is hard to see.
            float dusk=game.Sun.Direction.y<.22f?.8f:1;
            float freeze=Freeze*dusk,dive=Dive*dusk;
            int part=p.Maturity<1?2:p.Male?0:1;
            bool calf=p.AgeYears<.2f && part==2;
            if(calf) dive=2.6f; // It lies where it was put until it is nearly stepped on

            if(shy.heading>0)
            {
                SeekCover(ref a,ref shy,calf);
                Pose(ref a,ref p,1,shy.threat,dt);
                return;
            }
            if(shy.diving)
            {
                Flee(ref a,ref shy,near,dt,size,calf);
                Pose(ref a,ref p,1,shy.threat,dt);
                return;
            }
            // The field has already folded any shove into the ship alert.
            bool alarmed=DiveNow(a.shipward,near,dive,freeze,shy.closing,hunter);
            if(alarmed) { shy.tried=default; Plunge(ref a,ref shy,calf); Pose(ref a,ref p,1,shy.threat,dt); return; }
            // Outside the freeze distance it can still see us. Keep a little
            // margin on departure so a step at the edge cannot restart its patrol.
            float notice=calf?freeze:freeze+9;
            if(near<notice) shy.hold=3.5f;
            else shy.hold=Max(0,shy.hold-dt);
            bool wary=shy.hold>0 && near<notice+3;
            if(wary)
            {
                shy.still=shy.look<.35f?shy.still+dt:0;
                if(calf || shy.still<45 || near<freeze+3)
                {
                    bool frozen=near<freeze && shy.still<45;
                    p.Act=calf?FaunaAct.Lie:frozen?FaunaAct.Freeze:FaunaAct.Watch;
                    p.Focus=shy.threat;
                    if(!calf)
                    {
                        state.Facing=shy.threat.normalized;
                        // After a long pause put the foot down and back away.
                        // Short steps let Herd.Drive keep the nose on the walker.
                        if(shy.still>=45)
                        {
                            var step=-state.Facing*(.8f*size);
                            if(Passage(in p,step,Relative(p.East,p.North,a.ground).sqrMagnitude))
                            {
                                // A slow retreat cannot cover the usual 1.5 m in
                                // 2.4 s. Count one full step away as progress
                                // before the trail planner turns it around.
                                var trail=a.trail;
                                var moved=new Vector2((float)(p.East-trail.originX),(float)(p.North-trail.originZ));
                                if(Vector2.Dot(moved,step)>=step.sqrMagnitude) trail.duration=0;
                                p.Act=FaunaAct.Walk;
                                state.Goal=step;
                                state.Pace=.78f;
                            }
                        }
                    }
                    Settle(ref a,ref p,calf,dt);
                    Pose(ref a,ref p,calf?0:.45f,shy.threat,dt);
                    return;
                }
            }
            else shy.still=0;

            // A sound without a pursuer is a reason to hide in place.
            for(int c=0;c<cueCount;c++)
            {
                ref readonly var cue=ref cues[c];
                if(cue.Kind!=FaunaCueKind.Tool) continue;
                var sound=To(in p,cue.East,cue.North);
                if(sound.sqrMagnitude>.81f*cue.Loud*cue.Loud) continue;
                p.Act=calf?FaunaAct.Lie:FaunaAct.Freeze;
                p.Focus=sound;
                Settle(ref a,ref p,calf,dt);
                Pose(ref a,ref p,1,sound,dt);
                return;
            }

            double clock=LifeClock.Now;
            if(shy.want==FaunaAct.Free || !(clock-shy.due is >=0 and <.25))
            {
                shy.due=clock;
                ShyPlan(p.Herd,part,a.homeX,a.homeZ,clock,p.AgeYears,out shy.wantEast,out shy.wantNorth,out shy.want);
                // Between its rounds of the border it feeds and rests where the script has it.
                if(!calf && shy.want is FaunaAct.Graze or FaunaAct.Lie && LifeScript.Where(p.Herd,clock,out var plan) &&
                    LifeScript.Slot(in plan,p.Seat,clock,out double se,out double sn,out _,out var sa))
                    (shy.wantEast,shy.wantNorth,shy.want)=(se,LifeLand.Nearest(sn,eyeZ),sa);
            }
            var (e,n,act)=(shy.wantEast,shy.wantNorth,shy.want);
            var goal=new Vector2((float)(e-p.East),(float)(n-p.North));
            float far=goal.magnitude;
            bool rests=!wary && act==FaunaAct.Lie && far<2.5f;
            p.Act=act;
            // Start looking at the post. Keep following a claimed plant beyond
            // it, bounded by the arrival radius plus FindFood's 5.6 m search.
            bool browse=act==FaunaAct.Graze && (far<=1.6f || a.forage.HasTarget && far<=7.2f);
            if(!wary && !browse && far>(act is FaunaAct.Mark or FaunaAct.Walk?.35f:1.6f) && !rests)
            {
                state.Goal=Sheltered(in p,goal,far);
                state.Pace=Min(1.7f,.45f+.35f*far)/Max(.5f,p.PaceFactor==0?1:p.PaceFactor);
                if(act is not FaunaAct.Mark) p.Act=FaunaAct.Walk;
            }
            Settle(ref a,ref p,rests,dt);
            if(browse)
            {
                // Take turns looking up. Both adults use the same clock, even
                // if one arrived late. An empty patch gives no bite.
                int watch=(int)((Math.Floor(clock/9)+p.Herd)%3);
                if(part<2 && watch==part)
                {
                    p.Act=FaunaAct.Watch;
                    // Renew the lease without counting watch time as a stalled approach.
                    if(a.forage.HasTarget)
                        a.food=a.forage.TryGoal(flora,this,index,0,out a.plant,a.ground,a.slope);
                }
                else if(state.Rest>0 || !(a.food=a.forage.TryGoal(flora,this,index,dt,out a.plant,a.ground,a.slope)))
                    p.Act=FaunaAct.Stand;
                else
                {
                    float error=a.plant.magnitude-Forage.Reach(p.Species)*size;
                    state.Facing=a.plant.normalized;
                    if(Abs(error)>.10f)
                    {
                        state.Goal=state.Facing*error;
                        state.Pace=Min(.8f,.27f+1.55f*Abs(error));
                        p.Act=FaunaAct.Walk;
                    }
                    else state.Feeding=Vector2.Dot(state.Facing,p.Direction)>.993f;
                }
            }
            if(wary)
            {
                // Take a bite only within reach, with the stranger beside the
                // muzzle, outside its blind spot even when the head goes down.
                float side=Vector2.Dot(state.Facing.normalized,shy.threat.normalized);
                p.Focus=shy.threat;
                if(a.food && state.Goal==Vector2.zero && state.Facing!=Vector2.zero && side>-.4f && side<.7f)
                {
                    Pose(ref a,ref p,0,shy.threat,dt);
                    return;
                }
                state.Goal=default;
                state.Pace=0;
                state.Feeding=false;
                state.Facing=shy.threat.normalized;
                p.Act=act==FaunaAct.Guard && far<=1.6f?FaunaAct.Guard:FaunaAct.Watch;
                Pose(ref a,ref p,.45f,shy.threat,dt);
                return;
            }
            Pose(ref a,ref p,p.Act==FaunaAct.Watch?.5f:0,default,dt);
        }

        bool Knows(in Animal a,Vector3 where,bool hunter)
        {
            var to=new Vector2(where.x,where.z);
            float d=to.magnitude;
            if(FaunaSight.See(in a.pose,to,1)>0 || d<1.4f) return true;
            var air=Air;
            if(air.sqrMagnitude>.25f && -Vector2.Dot(to,air)>.75f*d*air.magnitude) return true;
            if(hunter) return d<5;
            for(int c=0;c<cueCount;c++)
                if(cues[c].Kind is FaunaCueKind.Person or FaunaCueKind.Trike && (To(in a.pose,cues[c].East,cues[c].North)-to).sqrMagnitude<4)
                    return d<cues[c].Loud*FaunaTemper.Of(a.pose.Species).Ear;
            return true; // A ship makes itself heard
        }

        // Down when all four feet are planted, up at once.
        void Settle(ref Animal a,ref FaunaContact p,bool down,float dt)
        {
            ref var m=ref a.member;
            Herd.Settle(ref m,down && p.Speed<.001f && Abs(m.Turn)<.02f && a.slope.y>.96f,!down,dt);
            p.Rest=m.Rest;
            if(m.Rest>0) { m.Goal=m.Facing=default; m.Pace=0; }
        }

        void Pose(ref Animal a,ref FaunaContact p,float alarm,Vector2 threat,float dt)
        {
            bool running=a.member.Running;
            // A herd that runs is led down one lane. This one runs alone and keeps its own line, so the pose does not claim to run.
            p.Running=false;
            p.Watching=alarm>0 && !running;
            p.Alarm=MoveTowards(p.Alarm,running?1:.2f*alarm,dt*(running?6:.8f));
            p.Vigilance=MoveTowards(p.Vigilance,alarm>0?1:0,dt*(alarm>0?5:1.1f));
            // The common step turns the head to look away from an alert.
            p.Alert=alarm>0?-threat.normalized:default;
            p.Hunger=a.member.Appetite;
            p.Role=FaunaPopulation.Role(in p);
        }

        // Walk round open ground, not across it.
        Vector2 Sheltered(in FaunaContact p,Vector2 goal,float far)
        {
            if(far<9) return goal;
            var way=goal/far;
            float best=float.NegativeInfinity;
            var chosen=way;
            for(int i=0;i<5;i++)
            {
                float angle=(i%2==0?1:-1)*((i+1)/2)*.42f;
                var d=way*Cos(angle)+Across(way)*Sin(angle);
                float score=1.7f*Vector2.Dot(d,way)+Cover(p.East+8*d.x,p.North+8*d.y);
                if(score>best) (best,chosen)=(score,d);
            }
            return chosen*8;
        }

        // Pick the place to vanish to: thirty to fifty metres off, away from the
        // stranger, in cover, with something solid between them.
        void Plunge(ref Animal a,ref Shy shy,bool calf)
        {
            ref var p=ref a.pose;
            // A blocked stride changes the route, not the point the dive started from.
            if(shy.tried==Vector2.zero)
            {
                (shy.startEast,shy.startNorth)=(p.East,p.North);
                shy.turned=0;
            }
            shy.away=a.shipward?p.Alert:-shy.threat.normalized;
            if(shy.away==Vector2.zero) shy.away=p.Direction;
            shy.heading=0;
            shy.score=float.NegativeInfinity;
            shy.bark=calf?float.PositiveInfinity:0;
            a.member.Running=false;
            a.trail.Clear();
            SeekCover(ref a,ref shy,calf);
        }

        // Hold the escape bearing while checking at most three headings per tick.
        void SeekCover(ref Animal a,ref Shy shy,bool calf)
        {
            ref var p=ref a.pose;
            var offset=new Vector2((float)(p.East-shy.startEast),(float)(p.North-shy.startNorth));
            var away=shy.away;
            float clearance=Relative(p.East,p.North,a.ground).sqrMagnitude;
            int end=Min(13,shy.heading+3);
            for(int i=shy.heading;i<end;i++)
            {
                float angle=(i%2==0?1:-1)*((i+1)/2)*.36f;
                var d=away*Cos(angle)+Across(away)*Sin(angle);
                // The first strides decide it. A trunk at its shoulder shuts a way that looks clear from afar.
                float shut=0;
                foreach(float s in Strides) if(!Passage(in p,d*s,clearance)) shut+=1.6f;
                for(int j=0;j<3;j++)
                {
                    float reach=calf?14+4*j:33+7*j;
                    // Intersect this heading with the refuge circle around takeoff.
                    if(offset!=Vector2.zero)
                    {
                        float along=Vector2.Dot(offset,d);
                        float square=reach*reach-offset.sqrMagnitude+along*along;
                        if(square<0) continue;
                        reach=Sqrt(square)-along;
                        if(reach<=1.1f) continue;
                    }
                    double e=p.East+d.x*reach,n=p.North+d.y*reach;
                    if(!Holds(p.Species,e,n,out float y,out _) || Blocked(e,n,y,p.Scale)) continue;
                    // Never far from cover, and rather inside the border than out of it.
                    float cover=Cover(e,n),half=Cover(p.East+.5*d.x*reach,p.North+.5*d.y*reach),home=Sqrt(DistanceSq(e-a.homeX,n-a.homeZ));
                    float score=2.2f*Min(cover,.7f)+.7f*Min(half,.7f)+.8f*Vector2.Dot(d,away)-.012f*Max(0,home-Border*.8f)-(cover<Hidden?1.2f:0)+.3f*Vector2.Dot(d,p.Direction)-2*Max(0,Vector2.Dot(d,shy.tried)-.5f)-shut;
                    if(score<=shy.score) continue;
                    (shy.score,shy.east,shy.north)=(score,e,n);
                }
            }
            shy.heading=end<13?end:0;
            if(shy.heading>0) return;
            if(shy.score>float.NegativeInfinity) Behind(ref shy,in p);
            else
            {
                float reach=calf?14:30;
                (shy.east,shy.north)=(shy.startEast+away.x*reach,shy.startNorth+away.y*reach);
            }
            shy.diving=true;
            shy.hold=shy.still=0;
            shy.stuck=0;
            shy.best=float.PositiveInfinity;
            a.trail.Clear();
        }

        static readonly float[] Strides={.4f,1.1f,2.2f,3.6f};
        readonly Collider[] stems=new Collider[24];

        // If a trunk stands near the end of the run, end it behind that trunk.
        void Behind(ref Shy shy,in FaunaContact p)
        {
            if(!OceanWorld.TryFloor(shy.east,shy.north,out float y)) return;
            var centre=Relative(shy.east,shy.north,y);
            int n=Physics.OverlapSphereNonAlloc(inverse*centre,7,stems,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            var from=Relative(p.East,p.North,OceanWorld.TryFloor(p.East,p.North,out float foot)?foot:y);
            from+=new Vector3(shy.threat.x,0,shy.threat.y);
            float near=float.PositiveInfinity;
            var chosen=Vector3.zero;
            for(int i=0;i<n;i++)
            {
                if(!stems[i].TryGetComponent<FloraTrunk>(out var tree)) continue;
                var root=Quaternion.Inverse(inverse)*tree.transform.position;
                float far=(root-centre).sqrMagnitude;
                if(far>=near) continue;
                near=far;
                var line=root-from; line.y=0;
                chosen=root+line.normalized*1.9f;
            }
            if(near==float.PositiveInfinity) return;
            double e=chosen.x+east,z=chosen.z+north;
            if(DistanceSq(e-shy.startEast,z-shy.startNorth)<=50*50 && Support(e,z,out float floor,out _) && !Blocked(e,z,floor,p.Scale)) (shy.east,shy.north)=(e,z);
        }

        void Flee(ref Animal a,ref Shy shy,float near,float dt,float size,bool calf)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            var goal=new Vector2((float)(shy.east-p.East),(float)(shy.north-p.North));
            float far=goal.magnitude;
            Herd.Settle(ref m,false,true,dt);
            p.Rest=m.Rest;
            shy.turned+=dt;
            if(m.Rest>0 && shy.turned<14) return;
            if(shy.hold==0 && far>1.1f && shy.turned<14)
            {
                if(far<shy.best-.5f) { shy.best=far; shy.stuck=0; }
                else if((shy.stuck+=dt)>1.3f)
                {
                    // The way is shut. Try another at once.
                    shy.tried=goal/far;
                    Plunge(ref a,ref shy,calf);
                    return;
                }
                // Low and hard, never two bounds in the same direction.
                m.Running=true;
                int k=(int)(shy.turned/.55f)+(int)(p.Id&1);
                float swing=far>7?((k&1)==0?.50f:-.50f)*Clamp01((shy.turned-.2f)*3):0;
                var way=goal/far;
                m.Goal=(way*Cos(swing)+Across(way)*Sin(swing))*Min(far,9);
                m.Pace=Min(8.2f,2.2f+Sqrt(2*7*far)*.8f)/size;
                p.Act=FaunaAct.Free;
                // The haunches throw it from a standstill.
                if(dt>0 && !a.trail.planning && !a.trail.braking && a.trail.retry<=0 && a.trail.count==0 && Vector2.Dot(p.Direction,way)>.6f && p.Speed<7.4f && far>8)
                {
                    p.Speed+=4.6f*dt;
                    m.velocity=(m.velocity.sqrMagnitude>.01f?m.velocity.normalized:p.Direction)*p.Speed;
                }
                else if(p.Speed<2) a.heading+=Clamp(Vector2.SignedAngle(way,p.Direction)*Deg2Rad,-4.5f*dt,4.5f*dt);
                return;
            }
            // Behind cover it turns, looks back, and says one word about it.
            m.Running=false;
            m.Facing=shy.threat;
            // Keep the bark visible across crew reports, even when the pair has settled.
            if(p.Act!=FaunaAct.Call || p.ActAge>=FaunaVoices.BarkWindow) p.Act=FaunaAct.Watch;
            shy.hold+=dt;
            if(shy.bark==0 && shy.hold>1.3f+1.2f*Herd.Vigilance(p.Id))
            {
                shy.bark=1; p.Act=FaunaAct.Call; p.ActAge=0;
            }
            if(near<9 && shy.hold>.8f && shy.turned<14) { shy.tried=default; Plunge(ref a,ref shy,calf); shy.bark=1; return; }
            // After the look back, keep watching a stranger still in sight.
            if(shy.hold<16+20*Herd.Vigilance(p.Id^0x51u)) return;
            shy.diving=false; shy.hold=shy.still=0;
        }

        // How far the plants beside it are bent.
        internal float Brushed(double e,double n) => flora?flora.BrushAt(e,n).magnitude:0;
    }
}
