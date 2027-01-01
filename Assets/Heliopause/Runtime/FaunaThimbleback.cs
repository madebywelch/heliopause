using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // One catchment per loaded sedge patch. Root positions already include
    // thinning, exposed rock, landing clearances and disturbed ground.
    public sealed partial class FloraField
    {
        internal bool Bank(int i,int j,out ThimbleNest nest,uint chosen=0)
        {
            nest=default;
            var sedge=layers[3].At(i,j);
            if(sedge.x!=i || sedge.z!=j || sedge.count==0) return false;
            double x=i*GrassSide,z=j*GrassSide;
            var ferns=Stand(1,x+GrassSide/2,z+GrassSide/2);
            if(ferns==null) return false;
            for(int k=0;k<ferns.count;k++)
            {
                ref var fern=ref ferns.plants[k];
                if(fern.buried || fern.ground is <1.2f or >12 || fern.water<.52f ||
                    (chosen==0 ? LifeHash.Unit(fern.lineageSite,17)>.18f : fern.lineageSite!=chosen)) continue;
                double e=ferns.x*ShrubSide+fern.root.x,n=ferns.z*ShrubSide+fern.root.z;
                if(e<x || e>=x+GrassSide || n<z || n>=z+GrassSide) continue;
                var habitat=Habitat.Sample(e,n,fern.ground,Vector3.up);
                if(habitat.Region.Marsh<.38f || habitat.Clearance<1 || habitat.Zone.Celsius is <7 or >29) continue;

                // A wet tuft sheds about ten usable tips per long day
                // (typical litter .055 x 180). Leave the rest to decomposers.
                int tips=FloorToInt(GrassRows*GrassRows*sedge.litter*180*fern.water);
                float rain=Moisture(e,n)*fern.adultScale;
                if(!ThimbleNest.Provision(e,n,fern.ground,tips,rain,out nest)) continue;
                nest.key=fern.lineageSite;
                nest.cell=new Vector2Int(i,j);
                float best=float.MaxValue;
                for(int s=0;s<sedge.count;s++)
                {
                    ref var blade=ref sedge.plants[s];
                    if(blade.buried || blade.ground<1 || Abs(blade.ground-fern.ground)>.14f) continue;
                    var delta=new Vector2((float)(x-e)+blade.root.x,(float)(z-n)+blade.root.z);
                    float score=Abs(delta.sqrMagnitude-1.96f);
                    if(score>=best || score>.85f) continue;
                    best=score;
                    nest.path=delta;
                }
                if(best==float.MaxValue) continue;
                var way=nest.path.normalized;
                nest.east=e+.24f*way.x;
                nest.north=n+.24f*way.y;
                nest.path-=way*.44f;
                if(nest.ClearPath()) return true;
            }
            return false;
        }
    }

    internal struct ThimbleNest
    {
        // The throat of the mound is as wide as the rump that closes it.
        internal const float Mouth=.52f;
        const float Walk=10,Pivot=1.6f,Dive=2.8f;
        internal const float SettledAge=Walk+Pivot+3;
        internal double east,north;
        internal uint key;
        internal Vector2Int cell;
        internal Vector2 path;
        internal bool brood;
        internal int interval;
        // The listener can replay the schedule without streaming the fern and sedge.
        internal float ground,rain;
        internal int tips;
        double dawn,length;
        // Seconds after dawn. Out from first to hot and again from cool to last.
        // Without a hot noon the second outing is empty.
        double first,hot,cool,last;

        // One blade per trip. Six per adult per hour, six more for the
        // brood. Count both daylight meals and the whole night in advance.
        internal static bool Provision(double x,double z,float y,int tips,float rain,out ThimbleNest nest)
        {
            nest=default;
            var d=WorldClimate.DayAt(0,x/Radius,z/Radius,y,LifeClock.Now);
            float cold=WorldClimate.Felt(d.Low,d.Mean,1,1,false);
            float warm=WorldClimate.Felt(d.High,d.Mean,1,1);
            if(cold<5 || warm>32 || rain<.28f) return false;
            (nest.ground,nest.rain,nest.tips)=(y,rain,tips);
            nest.dawn=d.Epoch+d.Sunrise;
            nest.length=d.Length;
            const int parts=96;
            double step=d.Length*.5/parts;
            int turns=0;
            for(int i=1;i<=parts;i++)
            {
                bool was=i>1 && Safe(d,(i-1)*step),safe=i<parts && Safe(d,i*step);
                if(was==safe) continue;
                double low=(i-1)*step,high=i*step;
                for(int k=0;k<16;k++) { double c=.5*(low+high); if(Safe(d,c)==was) low=c; else high=c; }
                if(turns==0) nest.first=high;
                else if(turns==1) nest.hot=nest.cool=nest.last=high;
                else if(turns==2) nest.cool=high;
                else nest.last=high;
                turns++;
            }
            if(turns!=2 && turns!=4) return false;

            int hours=Max(55,CeilToInt((float)(d.Length/7200)));
            // Hot noons and nights are spent below, so the trips follow quickly
            // enough to fetch the whole ration in half of the daylight. A fern
            // needs half again as much leaf catchment to water hatchlings.
            const int pair=72,family=48;
            // Both schedules need the same time (24 x 72 = 36 x 48).
            double open=nest.hot-nest.first+nest.last-nest.cool;
            if(open<24*hours*pair || tips<open/pair) return false;
            nest.brood=rain>=.42f && tips>=open/family;
            nest.interval=nest.brood?family:pair;
            return true;
        }

        // Three centimetres above it the air is the sand's. In full sun its dry
        // skin lies some 14 degrees over the climate of the open ground.
        static bool Safe(in WorldClimate.Day day,double afterDawn)
        {
            double t=day.Sunrise+afterDawn;
            float air=day.At(t),sun=day.Sun(t);
            return sun>0 && air is >=5 and <=32 && air+14*sun<38;
        }

        internal bool ClearPath()
        {
            for(int i=0;i<=6;i++)
            {
                double x=east+path.x*i/6,z=north+path.y*i/6;
                if(!TryFloor(x,z,out float y) || y+OpenOcean.Draft<Waterline(x,z)+.6f ||
                    OverlapsRock(x,z,.10f) || FaunaField.LooseStone(x,z,.10f)) return false;
            }
            return true;
        }

        internal double Departure(double now)
        {
            double offset=LifeHash.Unit(key,18)*interval;
            return Math.Floor((now-offset)/interval)*interval+offset;
        }

        // The last outing that has begun, and whether it still lasts.
        internal bool Outing(double now,out double open,out double shut)
        {
            double day=dawn+length*Math.Floor((now-dawn)/length);
            if(now<day+first) day-=length;
            bool second=cool<last && now>=day+cool;
            open=day+(second?cool:first);
            shut=day+(second?last:hot);
            return now<shut;
        }

        // The cache starts empty at first light. Count only full trips that
        // have put a tip down, including the morning before a hot break.
        internal int Reserve(double now,(double trip,int count) missed)
        {
            double day=dawn+length*Math.Floor((now-dawn)/length);
            int brought=Delivered(day+first,day+hot,now);
            if(cool<last) brought+=Delivered(day+cool,day+last,now);
            if(missed.trip>=day+first && missed.trip<=now) brought-=missed.count;
            int eaten=(int)Math.Floor((now-day-first)*(brood?18:12)/3600);
            return Max(0,brought-Max(0,eaten));
        }

        internal bool Interrupted(double trip,double seen,out double morning)
        {
            morning=dawn+length*Math.Floor((trip-dawn)/length)+first;
            return seen<trip+2*Walk+Pivot+.4 && Outing(trip,out double open,out double shut) &&
                trip>=open+8 && trip<=shut-Walk;
        }

        int Delivered(double open,double shut,double now)
        {
            double end=Departure(Math.Min(now-2*Walk-Pivot-.4,shut-Walk));
            return Max(0,1+(int)Math.Floor((end-open-8)/interval));
        }

        // Whose turn it is on the trip that began at this second.
        int Runner(double start) => (int)((long)Math.Round(start/interval)&1);

        // Motion in the open is visible just beyond the Riftstalker's 11 m burst.
        internal const float Reach=12,CallRange=7,CallDelay=.24f;
        internal const float SurveyRange=Reach+2; // Include the far end of the feeding trail.
        internal struct Alarm
        {
            public double seen;
            public uint caller;
            public Vector2 danger;
            public bool called;
            public double held; // Start of the latest trip they sat out
            internal readonly bool Covers(double trip) => Math.Max(seen,held)>=trip;
        }

        // The one who was out last comes home last, and is the plug.
        internal bool Pose(double now,int seat,out FaunaContact a,Alarm alarm=default,bool analytical=false)
        {
            a=default;
            bool outside=Outing(now,out double open,out double shut);
            // A warned pair finishes its own trip, also when the next one is due.
            double start=Departure(Math.Min(alarm.caller!=0?Math.Min(alarm.seen,now):now,shut));
            bool runner=Runner(start)==seat,abroad=start>=open+8;
            if(!runner) start-=interval;
            float reach=Clamp((float)(shut-start),0,Walk);
            // Seconds into the way down, or what is left of the way up.
            float under;
            bool plug=runner;
            if(outside)
            {
                Outing(open-1,out _,out double before);
                plug=Runner(Departure(before))==seat;
                under=(plug?Dive:Dive+3.4f)-(float)(now-open);
            }
            else
            {
                double down=plug?Math.Max(shut+3.6,abroad?start+2*reach+Pivot+1:0):shut+.4;
                under=(float)(now-down);
            }
            if(!plug && under>=Dive+.7f) return false;

            uint id=LifeHash.Of(key,(uint)seat);
            bool first=alarm.caller==id;
            double reaction=alarm.seen+(first?0:CallDelay+.07f);
            float age=(float)(now-reaction);
            // Once in flight they stay below, whatever dusk or dawn would have them do.
            bool warned=alarm.caller!=0 && age>=0 && under-age<=0;
            if(warned) under=0;
            float t=(float)((warned?reaction:now)-start)-Max(0,under);
            // Nobody leaves until both have come up.
            if(!abroad) t=Max(t,2*Walk+Pivot+4);

            var way=path.normalized;
            var side=new Vector2(way.y,-way.x);
            float back=t-reach-Pivot;
            float along=Clamp01(Min(t,reach-back)/Walk);
            float sign=seat==0?1:-1;
            var home=side*(sign*.10f);
            var hole=-sign*side;
            var trail=path-home;
            way=trail.normalized;
            side=new Vector2(way.y,-way.x);
            float yaw=sign*PI*SmoothStep(0,1,(t-reach-.45f)/(Pivot-.45f));
            yaw+=sign*PI*SmoothStep(0,1,(back-reach-1)/1.5f);
            // The lookout raises its head, calls, then both turn into their
            // own lane. The one already at the lip can back into cover too.
            const float sprint=.56f;
            float run=0,look=0;
            if(warned)
            {
                float turnHome=SmoothStep(0,1,(age-(first?.45f:.12f))/.20f);
                look=SmoothStep(0,1,age/.15f)*(1-turnHome);
                yaw=LerpAngle(yaw*Rad2Deg,180,turnHome)*Deg2Rad;
                run=Max(0,age-(first?.65f:.32f));
                along-=run*sprint/trail.magnitude;
                if(along*trail.magnitude<-.12f) return false;
            }
            float turned=yaw;
            float dip=SmoothStep(0,1,(under-1.1f)/(Dive-1.1f));
            if(under>0)
            {
                float toHole=Atan2(Vector2.Dot(hole,side),Vector2.Dot(hole,way));
                yaw+=Deg2Rad*DeltaAngle(yaw*Rad2Deg,toHole*Rad2Deg)*SmoothStep(0,1,under/1.1f);
            }
            // Nose down, the back swings to the middle of the hole.
            var at=home+trail*along+hole*(.07f*dip);
            var forward=way*Cos(yaw)+side*Sin(yaw);
            double x=east+at.x,z=north+at.y;
            const float span=.06f;
            bool Floor(double e,double n,out float h) => analytical?TryGround(e,n,out h):TryFloor(e,n,out h);
            if(!Floor(x,z,out float y) || !Floor(x+span,z,out float right) || !Floor(x,z+span,out float front)) return false;
            var normal=new Vector3(y-right,span,y-front).normalized;
            y+=Lerp(Mouth*ColonyField.Heap(at.magnitude/Mouth),-.046f,dip);
            if(!plug) y-=.14f*SmoothStep(0,1,(under-Dive+.2f)/.9f);
            var ahead=new Vector3(forward.x,0,forward.y);
            float pitch=dip*80*Deg2Rad;
            bool picked=reach>=Walk;
            bool walking=t<reach || back>=0 && back<reach;
            float speed=trail.magnitude/Walk;
            a=new FaunaContact {
                Species=FaunaKinds.Thimbleback,Id=id,Herd=key,Seat=(byte)seat,
                FamilySize=brood?4:2,Dependents=(byte)(brood?2:0),Maturity=1,Vitality=1,
                Scale=FaunaModels.Build(FaunaKinds.Thimbleback).Size,East=x,North=z,
                Position=Vector3.up*y,Normal=normal*Cos(pitch)+ahead*Sin(pitch),
                Forward=ahead*Cos(pitch)-Vector3.up*Sin(pitch),Travel=Vector2.up,Speed=walking?speed:0,
                Act=picked && t>=Walk && back<Walk+.4f?FaunaAct.Carry:walking?FaunaAct.Walk:FaunaAct.Watch,
                ActAge=t-Walk,Rest=Max(dip,SmoothStep(0,1,(back-reach-2.5f)/.6f)*Clamp01(2*interval-t)*.32f),
                Graze=picked?Max(Clamp01(1-Abs(t-Walk)/.4f),Clamp01(1-Abs(back-Walk-.4f)/.4f)):0
            };
            // A blade that the heat made it leave stays where it lies.
            if(t<reach || !picked && t<2*reach+Pivot)
            {
                a.BladeAhead=(1-along)*trail.magnitude;
                a.BladeTurn=-turned;
            }
            if(t<2*reach+Pivot)
            {
                var moving=a;
                moving.Speed=speed;
                a.Phase=(Min(t,reach)+Clamp(back,0,reach))*FaunaModels.Pace(moving)*2*PI/a.Stride;
            }
            // A back sealing the mouth has no view of the bank.
            if(under>0) return true;
            a.Direction=forward;
            a.Exposed=along*trail.magnitude>.12f;
            if(!walking && along==0 && a.ActAge>SettledAge)
            {
                // Look out over the opposite flanks in turn. Leave a quiet
                // interval between glances for a crouched approach.
                float phase=(float)(((warned?reaction:now)+LifeHash.Unit(key,19)*8)%8)-2-4*seat;
                a.Gaze.Turn=sign*65*SmoothStep(0,1,1-Abs(phase));
            }
            if(warned)
            {
                a.Rest=a.Graze=a.BladeAhead=0;
                a.Vigilance=look;
                a.Running=run>0;
                a.Speed=a.Running?sprint:0;
                a.Alarm=first && age>=CallDelay && age<.55f?1:0;
                a.Act=a.Running?FaunaAct.Walk:a.Alarm>0?FaunaAct.Call:FaunaAct.Watch;
                a.ActAge=age;
                a.Phase+=run*FaunaModels.Pace(a)*2*PI/a.Stride;
                float toward=first?Clamp(Vector2.SignedAngle(alarm.danger,forward),-65,65):0;
                a.Gaze.Turn=Lerp(a.Gaze.Turn,toward*look,age/.15f);
            }
            a.Gaze.Bow=a.Graze;
            float angle=a.Gaze.Turn*Deg2Rad;
            a.Gaze.Facing=forward*Cos(angle)+new Vector2(forward.y,-forward.x)*Sin(angle);
            return true;
        }
    }

    public sealed partial class FaunaField
    {
        const int BankCapacity=25;
        readonly ThimbleNest[] nests=new ThimbleNest[BankCapacity];
        int banks;
        double surveyAt;
        Mesh entrance;
        Material earth;

        readonly Dictionary<uint,ThimbleNest.Alarm> warnings=new();
        readonly Dictionary<uint,byte> taken=new();
        // Like kills, departures cancelled by an alarm last for the local survey.
        readonly Dictionary<uint,(double trip,int count)> missedTips=new();
        readonly FaunaContact[] pairPoses=new FaunaContact[2*BankCapacity];
        internal ReadOnlySpan<FaunaContact> Foragers => pairPoses.AsSpan(0,2*banks);

        internal Vector3 BankPosition(in FaunaContact p) => inverse*Relative(p.East,p.North,p.Position.y);

        // Survey before decisions, even with the nest behind the camera.
        void Gather(double x,double z,bool poseOnly)
        {
            UpdateShore();
            if(World!=0 || !flora || !flora.Foraging) { banks=0; return; }
            double now=LifeClock.Now;
            if(now>=surveyAt || now<surveyAt-3)
            {
                surveyAt=now+3;
                banks=0;
                int i=(int)Math.Floor(x/FloraField.GrassSide),j=(int)Math.Floor(z/FloraField.GrassSide);
                for(int u=i-2;u<=i+2;u++)
                for(int v=j-2;v<=j+2;v++)
                {
                    uint chosen=ShoreFern(u,v);
                    if(flora.Bank(u,v,out nests[banks],chosen) ||
                        chosen!=0 && flora.Bank(u,v,out nests[banks])) banks++;
                }
            }
            for(int k=0;k<banks;k++)
            {
                ref var nest=ref nests[k];
                ref var left=ref pairPoses[2*k];
                ref var right=ref pairPoses[2*k+1];
                if(flora.EmptyBank(seed,nest.key) || !ClearRun(nest.east,nest.north,nest.path,.27f,nest.ground))
                {
                    left=right=default;
                    continue;
                }
                double trip=nest.Departure(now);
                if(warnings.TryGetValue(nest.key,out var alarm) && (!alarm.Covers(trip) || alarm.seen>now+CrewWildlife.Fresh))
                {
                    // Each new trip asks once more whether it is safe to come up.
                    if(alarm.seen<=now && Prowled(in nest))
                    {
                        alarm.held=trip;
                        warnings[nest.key]=alarm;
                    }
                    else
                    {
                        warnings.Remove(nest.key);
                        alarm=default;
                    }
                }
                if(alarm.caller!=0 && nest.Interrupted(trip,alarm.seen,out double morning) &&
                    (!missedTips.TryGetValue(nest.key,out var missed) || missed.trip!=trip))
                    missedTips[nest.key]=(trip,missed.trip>=morning && missed.trip<trip?missed.count+1:1);
                PosePair(k,now,alarm);
                if(poseOnly) continue;
                if(alarm.caller==0)
                {
                    if(SpotsKeeper(in left) || SpotsKeeper(in right)) continue;
                    for(int i=0;i<Count;i++)
                    {
                        ref readonly var hunter=ref animals[i];
                        if(!hunter.pose.Predator || DistanceSq(hunter.pose.East-nest.east,hunter.pose.North-nest.north)>ThimbleNest.SurveyRange*ThimbleNest.SurveyRange) continue;
                        if(Spots(in left,in hunter) || Spots(in right,in hunter)) break;
                    }
                }
                else if(!alarm.called && now-alarm.seen>=ThimbleNest.CallDelay)
                {
                    ref readonly var caller=ref (left.Id==alarm.caller?ref left:ref right);
                    if(caller.Id!=alarm.caller) { warnings.Remove(nest.key); continue; }
                    alarm.called=true;
                    warnings[nest.key]=alarm;
                    CryOut(in caller,caller.Position.y,ThimbleNest.CallRange,FaunaSight.Eye(in caller));
                }
            }
        }

        // Could she still go for one at the far end of its trail? A hunter that
        // eats or lies down to rest keeps nobody below.
        bool Prowled(in ThimbleNest nest)
        {
            const float near=ThimbleNest.SurveyRange;
            for(int i=0;i<Count;i++)
            {
                ref readonly var p=ref animals[i].pose;
                if(p.Predator && p.Hunt is not (HuntPhase.Feeding or HuntPhase.Dragging or HuntPhase.Resting) &&
                    DistanceSq(p.East-nest.east,p.North-nest.north)<near*near) return true;
            }
            return false;
        }

        void PosePair(int k,double now,ThimbleNest.Alarm alarm)
        {
            ref readonly var nest=ref nests[k];
            bool lost=taken.TryGetValue(nest.key,out byte caught);
            for(int seat=0;seat<2;seat++)
            {
                ref var p=ref pairPoses[2*k+seat];
                if(lost && caught==seat || !nest.Pose(now,seat,out p,alarm)) p=default;
                if(lost) p.Exposed=false; // Preserve the last adult.
            }
        }

        bool SpotsKeeper(in FaunaContact p)
        {
            if(p.Gaze.Facing==Vector2.zero) return false;
            for(int c=0;c<cueCount;c++)
            {
                ref readonly var cue=ref cues[c];
                if(cue.Kind!=FaunaCueKind.Person) continue;
                var to=To(in p,cue.East,cue.North);
                if(to.sqrMagnitude>=ThimbleNest.Reach*ThimbleNest.Reach) continue;
                ref readonly var step=ref bearers[c];
                float distance=to.magnitude;
                float above=cue.Height-(step.low?1:1.5f)-p.Position.y;
                float ear=step.low?1:3;
                bool moving=step.stir>.02f;
                bool heard=moving && to.sqrMagnitude+above*above<ear*ear;
                if(!heard)
                {
                    // The cradle is moving even after the boots stop.
                    bool reaching=distance<=1.5f && (cue.Id==1?holding==p.Herd:
                        cue.Id>=3 && game.Crew?.Get<CrewSleep>()?.Reaching(observers[cue.Id-3].peer,p.Herd)==true);
                    float eye=FaunaSight.See(in p,to,reaching?1:step.stir);
                    moving|=reaching;
                    // Within cradle reach even peripheral movement gives away a boot.
                    if(eye<=0 || distance>=ThimbleNest.Reach*step.reach*eye && !(moving && distance<=1.5f)) continue;
                    var watcher=new Animal{pose=p,ground=p.Position.y};
                    if(!InView(in watcher,in cue,distance)) continue;
                }
                warnings[p.Herd]=new ThimbleNest.Alarm{seen=LifeClock.Now,caller=p.Id,danger=to};
                return true;
            }
            return false;
        }

        bool Spots(in FaunaContact p,in Animal hunter)
        {
            if(p.Gaze.Facing==Vector2.zero) return false;
            var to=Offset(in p,in hunter.pose);
            float d=to.magnitude;
            float motion=Clamp01(hunter.pose.Speed);
            if(d>=Lerp(7,ThimbleNest.Reach,motion)*FaunaSight.See(in p,to,motion) ||
                !Sight(in hunter,in p,p.Position.y,d)) return false;
            warnings[p.Herd]=new ThimbleNest.Alarm{seen=LifeClock.Now,caller=p.Id,danger=to};
            return true;
        }

        void DrawBanks()
        {
            DrawKeptPair();
            for(int k=0;k<banks;k++)
            {
                ref readonly var nest=ref nests[k];
                if(!TryFloor(nest.east,nest.north,out float y)) continue;
                var p=inverse*Relative(nest.east,nest.north,y);
                if((p-game.eyes.transform.position).sqrMagnitude>16*16 ||
                    !GeometryUtility.TestPlanesAABB(planes,new Bounds(p,Vector3.one*3))) continue;
                if(!entrance)
                {
                    entrance=ColonyField.Mound();
                    earth=new Material(Resources.Load<Shader>("Burrow")) {hideFlags=HideFlags.HideAndDontSave};
                    earth.SetVector("_Soil",FloraField.Loam);
                }
                Graphics.RenderMesh(new RenderParams(earth){layer=FloraField.Scenery},entrance,0,
                    Matrix4x4.TRS(p,inverse,Vector3.one*ThimbleNest.Mouth));
                for(int seat=0;seat<2;seat++)
                {
                    var a=pairPoses[2*k+seat];
                    if(a.Id==0) continue;
                    a.Position=BankPosition(in a);
                    a.Normal=inverse*a.Normal;
                    a.Up=inverse*Vector3.up;
                    a.Forward=inverse*a.Forward;
                    models.Draw(in a,true);
                }
            }
        }
    }
}
