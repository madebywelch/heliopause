using System;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // What an animal wants, and what it does about it. A herd's plan says where
    // it is and what most of it does. Hunger, thirst, tiredness, company and the
    // season decide who does something else, and when.
    public sealed partial class FaunaField
    {
        struct Will
        {
            public FaunaAct act;
            public float age,think,spent; // In the act, to the next thought, and at the place of the act
            public bool done;
            public float thirst,weary,milk,cold,company; // Needs, from 0 to 1
            public float itch,voice,lame;                // Seconds to the next mark and call, and of a bad leg
            public float used;        // To someone who keeps still
            public float suspicion,fright; // Fright is the seconds that a hunter just seen stays in mind
            public uint cue;
            public bool seen;         // Nothing stands between it and the cue
            public float known,hunted; // Seconds it goes on keeping an eye on a person, and on a hunter
            public double fromEast,fromNorth;
            public Vector2 flee;
            public float heed;
            public uint partner,wish; // Who it deals with, and who it would like to
            public bool host;         // Began the meeting, and runs it
            public int stage,rounds;
            public float timer,span,side;
            public double x,z;        // The spot chosen for this act
            public bool placed,called;
            public int spot;
            public double slotEast,slotNorth;
            public bool slotted;
            public FaunaAct slotAct;
            public float yield;       // Seconds it goes on making way
            public Vector2 giveWay;
            public uint rng;
        }

        enum Pool : byte { None, Halt, First, Open }

        struct Spot { public double x,z; public Vector2 to; public bool sound; public uint owner; }

        // A herd as it is here and now. It outlives none of its animals.
        sealed class Band
        {
            public uint id;
            public int first,count,lead,adults;
            public HerdPlan plan;
            public bool scripted,directed,march;
            public float planned,visited,calm,judged;
            public double x,z;     // Where the herd belongs at the moment
            public Pool pool;
            public float timer,release,opened; // The last: seconds since the way down was free
            public uint next;      // The one that is on its way down
            public double siteEast,siteNorth,poolEast,poolNorth;
            public Vector2 shore;  // From the land to the water
            public int survey;     // Steps of the search done, -1 without water
            public float shoreline;
            public int bearing,barren; // Of the shore found, and of those that had no room, a bit for each
            public readonly Spot[] spots=new Spot[10];
            public bool river;
            public readonly Spot[] banks=new Spot[2]; // Last waterline on either side of the approach
            public float ring,ringing,spent; // Seconds it will hold, has held, and before the same trick again
            public double ringEast,ringNorth,menaceEast,menaceNorth;
            public uint lost;
            public double lostEast,lostNorth;
            public float grief;
            public float marchEast,marchNorth; // Travel of a feeding line
        }

        // A frame can replace every single-animal band before Muster retires
        // the old ones.
        readonly Band[] bands=Array.ConvertAll(new Band[2*Capacity],_=>new Band());
        readonly int[] links=new int[Capacity];
        int bandCount;
        internal int First(int index) => bands[animals[index].band].first;
        internal int Next(int index) => links[index];
        internal ref readonly FaunaContact Pose(int index) => ref animals[index].pose;

        partial void Direct(uint herd,double now,ref HerdPlan plan,ref bool found); // Checks can stand in for the script

        bool Plan(uint herd,double now,out HerdPlan plan,out bool directed)
        {
            plan=default;
            directed=false;
            Direct(herd,now,ref plan,ref directed);
            return directed || LifeScript.Where(herd,now,out plan);
        }

        static float Chance(ref Will mind) => Sample(ref mind.rng);
        static Vector2 To(in FaunaContact p,double x,double z) => new((float)(x-p.East),(float)(z-p.North));

        void Muster(float dt)
        {
            for(int b=0;b<bandCount;b++) (bands[b].count,bands[b].first,bands[b].lead,bands[b].adults)=(0,-1,-1,0);
            for(int i=Count-1;i>=0;i--)
            {
                ref var a=ref animals[i];
                if(a.band>=bandCount || bands[a.band].id!=a.pose.Herd)
                {
                    a.band=0;
                    while(a.band<bandCount && bands[a.band].id!=a.pose.Herd) a.band++;
                    if(a.band==bandCount) Found(bands[bandCount++],in a);
                }
                var band=bands[a.band];
                links[i]=band.first;
                band.first=i;
                band.count++;
                if(a.pose.Age is FaunaAge.Adult or FaunaAge.Elder) band.adults++;
                if(band.lead<0 || Leads(in a.pose,in animals[band.lead].pose)) band.lead=i;
            }
            for(int b=bandCount-1;b>=0;b--)
            {
                if(bands[b].count>0) { Govern(bands[b],dt); continue; }
                // Close the gap. An index that no longer fits is looked up again.
                (bands[b],bands[bandCount-1])=(bands[bandCount-1],bands[b]);
                bandCount--;
                for(int i=0;i<Count;i++) if(animals[i].band==bandCount) animals[i].band=b;
            }
        }

        static bool Leads(in FaunaContact a,in FaunaContact b)
        {
            bool x=a.Age is FaunaAge.Adult or FaunaAge.Elder,y=b.Age is FaunaAge.Adult or FaunaAge.Elder;
            return x!=y?x:a.Rank<b.Rank;
        }

        static void Found(Band band,in Animal a)
        {
            band.id=a.pose.Herd;
            (band.first,band.count,band.lead,band.adults)=(-1,0,-1,0);
            band.scripted=band.march=false;
            band.planned=band.visited=band.calm=band.judged=band.ring=band.grief=band.timer=band.spent=0;
            (band.x,band.z)=(a.homeX,a.homeZ);
            band.pool=Pool.None;
            band.survey=0;
            band.siteEast=double.NaN;
            band.lost=0;
            band.marchEast=band.marchNorth=0;
        }

        // What holds for the whole herd: the plan, the visit to the water, how
        // people have behaved here.
        void Govern(Band band,float dt)
        {
            double now=LifeClock.Now+Slip(band.id);
            ref var lead=ref animals[band.lead];
            if((band.planned-=dt)<=0)
            {
                band.planned=.5f;
                band.scripted=Plan(band.id,now,out var plan,out band.directed);
                if(band.scripted)
                {
                    band.plan=plan;
                    (band.plan.North,band.plan.NextNorth)=(LifeLand.Nearest(plan.North,eyeZ),LifeLand.Nearest(plan.NextNorth,eyeZ));
                }
                else { band.plan=new HerdPlan{Herd=band.id,Season=LifeClock.Season(band.id,now,out float through)}; band.plan.Through=through; }
                float trust=LifeLedger.Trust(band.id);
                for(int i=band.first;i>=0;i=links[i])
                {
                    ref var a=ref animals[i];
                    a.pose.Trust=trust;
                    ref var mind=ref a.mind;
                    mind.slotted=band.scripted && !band.directed &&
                        LifeScript.Slot(in band.plan,a.pose.Seat,now,out mind.slotEast,out mind.slotNorth,out _,out mind.slotAct);
                    if(mind.slotted) mind.slotNorth=LifeLand.Nearest(mind.slotNorth,eyeZ);
                }
                if(!lead.pose.Predator) Tempt(band);
            }
            if(band.scripted) (band.x,band.z)=(band.plan.East,band.plan.North);
            // A pair of the wood has one patch for life, wherever in it the two are.
            if(lead.pose.Species==FaunaKinds.Ferndiver && LifeAtlas.Home(band.id) is {} patch)
                (band.x,band.z)=(patch.summer.sites[HerdHome.Bed].East,LifeLand.Nearest(patch.summer.sites[HerdHome.Bed].North,eyeZ));
            Visit(band,ref lead,dt);
            // A herd that was held up walks on until it has caught up with the script.
            band.march=band.scripted && band.pool==Pool.None && !lead.pose.Predator && lead.mind.act!=FaunaAct.Limp && (band.plan.Moving ||
                To(in lead.pose,band.plan.East,band.plan.North).sqrMagnitude>(lead.pose.Species==FaunaKinds.Lowmane?
                    band.march?9*9:18*18:band.march?16*16:34*34));
            if(band.pool is Pool.Halt or Pool.First) (band.x,band.z)=(band.siteEast,band.siteNorth);
            for(int i=band.first;i>=0;i=links[i]) (animals[i].homeX,animals[i].homeZ)=(band.x,band.z);

            // Three quiet minutes near a person who does nothing are remembered.
            band.judged=Max(0,band.judged-dt);
            band.spent-=dt;
            if((band.visited-=dt)>0)
            {
                if(lead.member.Running) band.calm=0;
                else if((band.calm+=dt)>=180) { band.calm=0; LifeLedger.Judge(band.id,.4f); }
            }
            else band.calm=0;
            if(band.grief>0 && (band.grief-=dt)<=0) band.lost=0;
            Close(band,dt);
        }

        // A shot, a strike or a low pass. A herd is asked once, not once a head.
        void Offend(int index)
        {
            var band=bands[animals[index].band];
            if(band.id!=animals[index].pose.Herd || band.judged>0) return;
            band.judged=60;
            LifeLedger.Judge(band.id,-2);
        }

        // The file stops short of the water. The old one goes down alone, and
        // when she has drunk the others follow in the order of their age.
        void Visit(Band band,ref Animal lead,float dt)
        {
            bool water=band.scripted && band.plan.Station==LifeStation.Water && !lead.pose.Predator;
            // A wader feeds in its water without any of that ceremony.
            bool wades=band.scripted && !band.plan.Moving && band.plan.Station==LifeStation.Feed && lead.pose.Species==FaunaKinds.Tidecrown;
            if(!water && band.pool!=Pool.None) Leave(band);
            if(!water && !wades) { band.siteEast=double.NaN; return; }
            double e=band.plan.Moving?band.plan.NextEast:band.plan.East,n=band.plan.Moving?band.plan.NextNorth:band.plan.North;
            if(!(Abs((float)(e-band.siteEast))+Abs((float)(n-band.siteNorth))<8) && band.pool==Pool.None)
            {
                (band.siteEast,band.siteNorth)=(e,n);
                band.survey=band.barren=0;
            }
            if(band.survey>=0 && band.survey<200) Survey(band,in lead);
            if(wades) return;
            if(band.survey<0)
            {
                // No way down that can be stood on, or ground still to come in.
                if((band.release-=dt)<=0) (band.release,band.survey)=(12,0);
                return;
            }
            float away=Sqrt(DistanceSq(band.poolEast-lead.pose.East,band.poolNorth-lead.pose.North));
            switch(band.pool)
            {
                case Pool.None when band.survey==200:
                    // Already there when the player came, or walking in.
                    if(!band.plan.Moving && away<45) { band.pool=Pool.Open; (band.release,band.opened)=(2,60); }
                    else if(away<62)
                    {
                        band.pool=Pool.Halt;
                        band.opened=0;
                        band.timer=18+28*Herd.Vigilance(band.id^(uint)(LifeClock.Now/60));
                        (band.siteEast,band.siteNorth)=(lead.pose.East,lead.pose.North);
                    }
                    break;
                case Pool.Halt:
                    // Nobody goes down while something is not right.
                    if(lead.mind.suspicion<Stare && lead.member.escape<=0) band.timer-=dt;
                    if(band.timer>0) break;
                    band.pool=Pool.First;
                    band.timer=90;
                    lead.mind.called=true;
                    lead.mind.thirst=Max(.7f,lead.mind.thirst);
                    lead.mind.think=0;
                    break;
                case Pool.First:
                    if((band.timer-=dt)>0 && !(lead.mind.act==FaunaAct.Drink && lead.mind.spent>7)) break;
                    band.pool=Pool.Open;
                    (band.release,band.opened)=(1,0);
                    break;
                case Pool.Open:
                    band.opened+=dt;
                    (band.x,band.z)=(band.poolEast-band.shore.x*15,band.poolNorth-band.shore.y*15);
                    if((band.release-=dt)>0) break;
                    // Not before the last one called has its nose in the water.
                    int gone=band.release>-6?Live(band.next):-1;
                    if(gone>=0 && animals[gone].mind.act==FaunaAct.Drink && animals[gone].mind.stage==0) break;
                    int next=-1;
                    for(int i=band.first;i>=0;i=links[i])
                    {
                        ref readonly var a=ref animals[i];
                        if(a.mind.called || a.pose.Age==FaunaAge.Juvenile && a.member.Guardian!=0) continue;
                        if(next<0 || a.pose.Rank<animals[next].pose.Rank) next=i;
                    }
                    if(next<0) break;
                    band.release=1.5f+2.5f*Herd.Vigilance(animals[next].pose.Id);
                    band.next=animals[next].pose.Id;
                    animals[next].mind.called=true;
                    animals[next].mind.thirst=Max(.5f,animals[next].mind.thirst);
                    animals[next].mind.think=0;
                    // The young go down beside their mothers.
                    for(int i=band.first;i>=0;i=links[i])
                        if(animals[i].member.Guardian==animals[next].pose.Id)
                            (animals[i].mind.called,animals[i].mind.thirst)=(true,Max(.4f,animals[i].mind.thirst));
                    break;
            }
        }

        // While they wait their turn at the water, the day waits, but not for ever.
        bool Drinking(uint herd)
        {
            for(int b=0;b<bandCount;b++)
                if(bands[b].id==herd && bands[b].pool!=Pool.None) return bands[b].opened<100;
            return false;
        }

        void Leave(Band band)
        {
            band.pool=Pool.None;
            for(int i=band.first;i>=0;i=links[i]) animals[i].mind.called=false;
            for(int k=0;k<band.spots.Length;k++) band.spots[k].owner=0;
        }

        static float Depth(double x,double z,float ground) => Waterline(x,z)-ground-OpenOcean.Draft;

        // Find the nearest shore of a watering place, then standing room along
        // it, a few steps in each tick.
        void Survey(Band band,in Animal lead)
        {
            const int rays=16,places=20;
            int step=band.survey++;
            if(step==0) (band.shoreline,band.poolEast)=(float.PositiveInfinity,double.NaN);
            if(step<rays)
            {
                if((band.barren>>step&1)!=0) return;
                var ray=Bearing(step*Tau/rays);
                bool wet=false;
                if(TryFloor(band.siteEast,band.siteNorth,out float here)) wet=Depth(band.siteEast,band.siteNorth,here)>0;
                for(float d=1.5f;d<Min(band.shoreline,48);d+=1.5f)
                {
                    double x=band.siteEast+ray.x*d,z=band.siteNorth+ray.y*d;
                    if(!TryFloor(x,z,out float y)) break;
                    if(Depth(x,z,y)>0==wet) continue;
                    band.shoreline=d;
                    band.bearing=step;
                    band.shore=wet?-ray:ray;
                    (band.poolEast,band.poolNorth)=(x,z);
                }
                return;
            }
            if(double.IsNaN(band.poolEast)) { band.survey=-1; band.barren=0; return; }
            step-=rays;
            if(step==0)
            {
                // Water lies downhill. Average over a few metres of the bank.
                var down=Vector2.zero;
                for(int k=0;k<8;k++)
                {
                    var ray=Bearing(k*Tau/8);
                    if(TryFloor(band.poolEast+ray.x*4,band.poolNorth+ray.y*4,out float y)) down-=ray*y;
                }
                if(down.sqrMagnitude>.01f) band.shore=down.normalized;
                band.river=RiverTree(World) && Waterline(band.poolEast,band.poolNorth)>0;
                band.banks[0]=band.banks[1]=new Spot{x=band.poolEast,z=band.poolNorth,to=band.shore};
            }
            // Try another ten places only when the whole stretch is closed.
            if(step>0 && step%places==0 && Array.Exists(band.spots,s=>s.sound)) { band.survey=200; return; }
            if(step<(band.river?5:1)*places)
            {
                int k=step/2%band.spots.Length;
                if((step&1)==0) band.spots[k]=Stance(band,step/2,in lead);
                return;
            }
            // A bank too steep to stand on: look along another bearing.
            band.barren|=1<<band.bearing; band.survey=0;
        }

        // Follow each bend instead of extending the first tangent into dry land.
        // Correct the next point toward zero depth on the same triangles as the feet.
        static bool FollowBank(ref Spot bank,int k)
        {
            bool Rise(double x,double z,out float h)
            {
                h=0;
                if(!TryFloor(x,z,out float y)) return false;
                h=-Depth(x,z,y);
                return true;
            }
            var side=Across(bank.to)*(k==0?0:k%2==0?2.9f:-2.9f);
            double x=bank.x+side.x,z=bank.z+side.y;
            for(int i=0;i<3;i++)
            {
                if(!Rise(x,z,out float h) || !Rise(x-2,z,out float l) || !Rise(x+2,z,out float r) ||
                    !Rise(x,z-2,out float b) || !Rise(x,z+2,out float f)) return false;
                var fall=new Vector2(l-r,b-f)*.25f;
                float grade=fall.magnitude;
                if(grade<.025f) break;
                bank.to=fall/grade;
                float step=Clamp(h/grade,-2,2);
                x+=bank.to.x*step;
                z+=bank.to.y*step;
            }
            (bank.x,bank.z)=(x,z);
            return true;
        }

        // Same vertical limits as Lips. A calf cannot borrow its mother's reach.
        static bool RiverDrink(in FaunaContact p,double x,double z,float ground,Vector2 facing)
        {
            var nose=facing*(Forage.Reach(p.Species)*p.Scale);
            double e=x+nose.x,n=z+nose.y;
            if(!TryFloor(e,n,out float bed) || Depth(e,n,bed)<=.05f) return false;
            float lip=Depth(e,n,ground)-.015f;
            return lip>=-.45f*p.Scale && lip<=.7f*p.Scale &&
                !OverlapsRock(x,z,Max(1.1f,1.55f*p.Scale)) && !OverlapsRock(e,n,.2f);
        }

        // A clear patch at the water's edge may be cut off by the lip behind
        // it. Look for five metres of walking room back to dry ground.
        bool BankApproach(in Spot spot,in FaunaContact p)
        {
            var foot=FaunaTemper.Of(p.Species).Foot.Wet(.34f);
            float room=Max(1.1f,1.55f*Slim*p.Scale);
            for(int i=0;i<5;i++)
            {
                float angle=(i==0?0:i<3?Tau/8:3*Tau/16)*(i%2==0?1:-1);
                var way=Across(spot.to)*Sin(angle)-spot.to*Cos(angle);
                for(int step=1;step<=10;step++)
                {
                    double x=spot.x+way.x*(step*.5f),z=spot.z+way.y*(step*.5f);
                    if(!Support(x,z,in foot,out float y,out _) || OverlapsRock(x,z,room)) break;
                    if(step==10 && Depth(x,z,y)<0) return true;
                }
            }
            return false;
        }

        // From the bank towards the water, to where the surface comes up to the
        // height at which this species likes to feed. A short neck wades in.
        Spot Stance(Band band,int k,in Animal lead)
        {
            var along=Across(band.shore);
            float offset=(k%2==0?1:-1)*((k+1)/2)*2.9f;
            float deep=FaunaModels.Build(lead.pose.Species).Crop*lead.pose.Scale+.03f;
            var foot=FaunaTemper.Of(lead.pose.Species).Foot.Wet(deep+.05f);
            double x=band.poolEast+along.x*offset-band.shore.x*7,z=band.poolNorth+along.y*offset-band.shore.y*7;
            var spot=new Spot{to=band.shore};
            if(band.river)
            {
                ref var bank=ref band.banks[k%2];
                if(!FollowBank(ref bank,k)) return default;
                spot.to=bank.to;
                x=bank.x-spot.to.x*7;
                z=bank.z-spot.to.y*7;
            }
            int further=0;
            for(int i=0;i<52 && further<9;i++)
            {
                x+=spot.to.x*.35;
                z+=spot.to.y*.35;
                if(band.river && DistanceSq(x-band.siteEast,z-band.siteNorth)>70*70) continue;
                if(!Support(x,z,in foot,out float y,out _)) { if(spot.sound) break; continue; }
                // The muzzle hangs a body's length ahead. It must find water there.
                float reach=Forage.Reach(lead.pose.Species)*lead.pose.Scale;
                double ex=x+band.shore.x*reach,ez=z+band.shore.y*reach;
                if(band.river?RiverDrink(in lead.pose,x,z,y,spot.to):
                    TryFloor(ex,ez,out float bed) && Depth(ex,ez,bed)>.05f && !OverlapsRock(x,z,1.2f))
                {
                    (spot.x,spot.z,spot.sound)=(x,z,true);
                    further++;
                    if(Depth(x,z,y)>=deep) break;
                }
            }
            if(band.river && spot.sound && !BankApproach(in spot,in lead.pose)) return default;
            return spot;
        }

        // The best room at the water. An older animal takes it from a younger one
        // that has had its share.
        bool Claim(Band band,ref Animal a)
        {
            for(int k=0;k<band.spots.Length;k++)
            {
                ref var spot=ref band.spots[k];
                if(!spot.sound || k<a.mind.rounds) continue;
                if(band.river && (!TryFloor(spot.x,spot.z,out float y) || !RiverDrink(in a.pose,spot.x,spot.z,y,spot.to))) continue;
                if(spot.owner!=0 && spot.owner!=a.pose.Id)
                {
                    int holder=Live(spot.owner);
                    if(holder>=0 && animals[holder].mind.act==FaunaAct.Drink && animals[holder].mind.spot==k)
                    {
                        ref var other=ref animals[holder];
                        if(other.pose.Rank<a.pose.Rank || other.mind.spent<9) continue;
                        other.mind.done=true;
                    }
                }
                spot.owner=a.pose.Id;
                a.mind.spot=k;
                (a.mind.x,a.mind.z)=(spot.x,spot.z);
                return a.mind.placed=true;
            }
            return false;
        }

        void Need(ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            ref var mind=ref a.mind;
            ref var m=ref a.member;
            if(mind.rng==0) Wake(ref a);
            bool lying=m.Rest>.5f;
            mind.age+=dt;
            mind.thirst=Clamp01(mind.thirst+dt*(m.Running?.004f:.0016f));
            mind.weary=Clamp01(mind.weary+dt*(lying?-.009f:(m.Running?.006f:Night?.0045f:.0021f)*(p.Age==FaunaAge.Elder?1.8f:1)));
            mind.milk=p.Age==FaunaAge.Juvenile?Clamp01(mind.milk+dt/(mind.act==FaunaAct.Freeze?620:170)):0;
            mind.company=Clamp01(mind.company+dt/420);
            mind.itch-=dt;
            mind.used=Max(0,mind.used-dt/150);
            mind.voice-=dt;
            mind.lame=Max(0,mind.lame-dt);
            // Scales take their warmth from the sun, and lose it to the air.
            if(p.Species==FaunaKinds.Sailback)
                mind.cold=Clamp01(mind.cold+dt*(SunHeight<3?.02f:mind.act==FaunaAct.Bask?-.0043f:SunHeight<25?.0014f:-.002f));
            // Approach and head lowering consume no biomass. Count only the
            // same planted bite that drains the live forage patch.
            float meal=p.Age==FaunaAge.Elder?.034f:.028f;
            bool eating=(p.Feeding || a.crop || mind.act==FaunaAct.Wade) && p.Graze>=.8f;
            m.Appetite=Clamp01(m.Appetite+dt*(eating?-meal:p.Species==FaunaKinds.Sailback?.0016f:.0042f)*m.pace); // Cold blood eats little
            if(m.Appetite<=.12f) m.hungry=false;
            else if(m.Appetite>=.45f) m.hungry=true;
        }

        bool Torpid(in FaunaContact p) => p.Species==FaunaKinds.Sailback && SunHeight<3;

        void Wake(ref Animal a)
        {
            ref var mind=ref a.mind;
            uint id=a.pose.Id;
            mind.rng=id*747796405u|1;
            float Roll(uint salt) => Herd.Vigilance(id^salt);
            mind.thirst=.2f+.5f*Roll(0x31u);
            mind.weary=.75f*Roll(0x57u);
            mind.milk=Roll(0x91u);
            mind.company=Roll(0xb3u);
            mind.cold=SunHeight<25?.4f+.5f*Roll(0xc7u):0;
            mind.itch=60+900*Roll(0xd9u);
            mind.voice=30+500*Roll(0xf1u);
            mind.think=.25f*Roll(0x11u);
            mind.slotAct=FaunaAct.Free;
        }

        LifeStation Station(Band band) => band.march?LifeStation.None:band.plan.Station;

        bool Allowed(FaunaAct act,in Animal a,Band band) =>
            FaunaRules.Known(act) && FaunaRules.Rule(act).Fits(in a.pose,band.plan.Season,Station(band));

        void Begin(ref Animal a,FaunaAct act)
        {
            ref var mind=ref a.mind;
            if(mind.act==FaunaAct.Drink)
            {
                var band=bands[a.band];
                if((uint)mind.spot<band.spots.Length && band.spots[mind.spot].owner==a.pose.Id) band.spots[mind.spot].owner=0;
            }
            mind.act=act;
            mind.age=mind.spent=mind.timer=mind.span=0;
            mind.placed=mind.done=mind.host=false;
            mind.stage=mind.rounds=0;
            mind.partner=0;
            mind.side=Chance(ref mind)<.5f?-1:1;
            // One that is asked in the middle of a bite has made up its mind already.
            a.food=a.member.Feeding=false;
            a.forage.Reject();
        }

        // Look for something better four times a second. The present act goes on
        // unless another is clearly worth more, so nobody dithers.
        void Think(int index,ref Animal a,Band band,float dt)
        {
            ref var mind=ref a.mind;
            if((mind.think-=dt)>0 && !mind.done && mind.age<=FaunaRules.Rule(mind.act).Most) return;
            mind.think=.25f;
            bool over=mind.done || mind.act==FaunaAct.Freeze && band.march && band.plan.Moving || !Allowed(mind.act,in a,band) || mind.age>FaunaRules.Rule(mind.act).Most;
            float bar=0;
            if(!over)
            {
                ref readonly var rule=ref FaunaRules.Rule(mind.act);
                if(mind.age<rule.Least || rule.Hold==2) return;
                bar=Want(mind.act,index,ref a,band)*1.15f;
            }
            var best=mind.act;
            float most=over?0:bar;
            uint partner=0;
            foreach(ref readonly var rule in FaunaRules.Acts)
            {
                if(rule.Act==mind.act || !rule.Fits(in a.pose,band.plan.Season,Station(band))) continue;
                mind.wish=0;
                float want=Want(rule.Act,index,ref a,band);
                if(want<=most) continue;
                (best,most,partner)=(rule.Act,want,mind.wish);
            }
            if(best==mind.act && !over) return;
            if(best==mind.act) best=FaunaAct.Free;
            if(FaunaRules.Rule(best).Paired) Meet(ref a,partner,best);
            else Begin(ref a,best);
        }

        // At the windward stand, or where it fed when the heat came. Each
        // follows on its own beat, as the script has it.
        bool Cooling(in FaunaContact p,in Will mind,Band band) => p.Species==FaunaKinds.Lowmane && !band.march &&
            (band.plan.Station==LifeStation.Lookout || band.plan.Act==FaunaAct.Stand &&
                !(mind.slotted && mind.slotAct is FaunaAct.Graze or FaunaAct.Watch));

        // The nearer flank turned to the wind, where it carries off most heat.
        Vector2 Broadside(Vector2 facing)
        {
            var wind=game.weather.LocalAir.SurfaceWind;
            var side=new Vector2(wind.z,-wind.x).normalized;
            return side==Vector2.zero?facing:Vector2.Dot(facing,side)>0?side:-side;
        }

        // What an act is worth to this animal now. Nought means it cannot be done.
        float Want(FaunaAct act,int index,ref Animal a,Band band)
        {
            ref readonly var p=ref a.pose;
            ref var mind=ref a.mind;
            ref readonly var m=ref a.member;
            ref readonly var near=ref herd.Near(index);
            var station=Station(band);
            bool grown=p.Age is FaunaAge.Adult or FaunaAge.Elder;
            float habit=band.scripted && !band.march && (mind.slotted?mind.slotAct:band.plan.Act)==act?.22f:0;
            bool waiting=band.pool is Pool.Halt or Pool.First;
            if(p.Species==FaunaKinds.Lowmane && !band.march)
            {
                if(Cooling(in p,in mind,band)) return act==FaunaAct.Stand?1.6f:act==FaunaAct.Watch?.9f:0;
                if(station==LifeStation.Bed && act==FaunaAct.Lie && !near.sentinel && Bedded(in a)) return 1.35f;
                if(station==LifeStation.Feed && act==FaunaAct.Graze && m.hungry) return 1.08f+habit;
            }
            switch(act)
            {
                case FaunaAct.Free: return .16f+habit;
                case FaunaAct.Walk: return band.march?1.25f:0;
                case FaunaAct.Graze:
                    if(a.forage.Drawn && !band.march) return 1.2f;
                    if(band.march || station==LifeStation.Salt || p.Species==FaunaKinds.Tidecrown && Shallows(band)) return 0;
                    return (m.hungry?.38f+.42f*m.Appetite:.05f)*(waiting?.55f:1)*(mind.cold>.6f?.4f:1)+habit;
                case FaunaAct.Drink:
                    if(!mind.called || mind.thirst<(mind.act==act?.04f:.35f)) return 0;
                    return .78f+mind.thirst;
                case FaunaAct.Wade:
                    return Shallows(band) && !band.march?.45f+.45f*m.Appetite+habit:0;
                case FaunaAct.Lick: return .75f-.5f*(mind.act==act?mind.age/90:0)+habit;
                case FaunaAct.Lie:
                    // A cold lizard goes nowhere, unless the season calls.
                    if(Torpid(in p)) return band.march && band.plan.Moving?0:1.6f;
                    if(!Bedded(in a) || band.march || waiting || near.dependent.sqrMagnitude>64 || near.sentinel) return 0;
                    return 1.05f*mind.weary+(station==LifeStation.Bed?.2f:0)+(Night?.12f:0)-(m.hungry?.14f:0)+habit;
                case FaunaAct.Watch:
                    if(band.march) return 0;
                    if(waiting && index==band.lead) return .95f;
                    return near.sentinel?.72f:habit*2;
                case FaunaAct.Bask: return SunHeight<3 || band.march?0:Max(1.3f*mind.cold,4.4f*habit);
                case FaunaAct.Nurse:
                    if(p.Age!=FaunaAge.Juvenile || mind.milk<.55f || band.march || m.Guardian==0) return 0;
                    mind.wish=m.Guardian;
                    return Willing(mind.wish,act,60,in p)?.7f+.6f*mind.milk:0;
                case FaunaAct.Nuzzle:
                    if(band.march || waiting || mind.company<.8f) return 0;
                    mind.wish=Companion(index,in a,false,9);
                    return mind.wish!=0?.55f+.3f*mind.company:0;
                case FaunaAct.Play:
                    return band.march || waiting || mind.weary>.7f || near.guardianId==0?0:.35f+.35f*Chance(ref mind)*mind.company+(1-mind.milk)*.12f;
                case FaunaAct.Display:
                    return band.march || p.Species==FaunaKinds.Frostback?0:(station==LifeStation.Display?.95f:.25f+.35f*mind.company)+habit;
                case FaunaAct.Parallel: case FaunaAct.Clash:
                    if(band.march || mind.company<(station==LifeStation.Display?.25f:.55f) || p.Species==FaunaKinds.Frostback!=(act==FaunaAct.Clash)) return 0;
                    mind.wish=Companion(index,in a,true,act==FaunaAct.Clash?30:36);
                    return mind.wish!=0?1.1f+.4f*mind.company:0;
                case FaunaAct.Shove:
                    // Out of season a push settles who stands where. Not in the rut:
                    // there it grows out of a walk side by side.
                    if(band.march || band.plan.Season==LifeSeason.Rut || mind.company<.9f || !p.Male && !grown) return 0;
                    mind.wish=Companion(index,in a,p.Male,8);
                    return mind.wish!=0 && Chance(ref mind)<.03f?.9f:0;
                case FaunaAct.Court:
                    if(!p.Male || band.march || mind.company<.4f) return 0;
                    mind.wish=Mate(index,in a,26);
                    return mind.wish!=0?.75f+.35f*mind.company:0;
                case FaunaAct.Guard:
                    if(band.march) return 0;
                    mind.wish=Mate(index,in a,16);
                    return mind.wish!=0?.5f+.3f*(1-mind.company):0;
                case FaunaAct.Mark: return mind.itch<0 && !band.march && !waiting?.92f:0;
                case FaunaAct.Call: return mind.voice<0 && !waiting?.9f:0;
                case FaunaAct.Stand:
                    return band.lost!=0 && band.grief>0 && !band.march && To(in p,band.lostEast,band.lostNorth).sqrMagnitude<42*42 &&
                        Mourner(index,band)?1.35f:0;
                case FaunaAct.Freeze:
                    return p.Species==FaunaKinds.Reedhart && p.Maturity<.35f && !band.march && band.pool==Pool.None && mind.milk<.7f?1.2f:0;
                case FaunaAct.Limp: return Lure(index,in a,band)?1.5f:0;
                default: return 0;
            }
        }

        // Dry and level enough to lie down on.
        static bool Bedded(in Animal a) => a.slope.y>.97f && a.pose.Dry>.12f;

        // The mother or the leader, and the two that stand nearest.
        bool Mourner(int index,Band band)
        {
            ref readonly var p=ref animals[index].pose;
            for(int j=0;j<Count;j++)
                if(animals[j].pose.Predator && To(in animals[j].pose,band.lostEast,band.lostNorth).sqrMagnitude<40*40) return false;
            if(index==band.lead) return true;
            float mine=To(in p,band.lostEast,band.lostNorth).sqrMagnitude;
            int nearer=0;
            for(int j=band.first;j>=0;j=links[j])
                if(j!=index && To(in animals[j].pose,band.lostEast,band.lostNorth).sqrMagnitude<mine) nearer++;
            return nearer<3;
        }

        // Walk to a point. True once it stands there.
        static bool Arrive(ref Animal a,double x,double z,float pace,float near)
        {
            var to=To(in a.pose,x,z);
            float d=to.magnitude;
            if(d<=near) return true;
            a.member.Goal=to;
            a.member.Pace=Min(pace,.25f+1.3f*d);
            return false;
        }

        static bool Aligned(in FaunaContact p,Vector2 facing,float cosine=.97f) => Vector2.Dot(p.Direction,facing)>cosine;

        void Perform(int index,ref Animal a,Band band,Vector2 home,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            ref readonly var near=ref herd.Near(index);
            var temper=FaunaTemper.Of(p.Species);
            float walk=temper.Walk*m.pace;
            bool gathering=a.gathered;
            a.gathered=false;
            // A mother waits for her calf before the next step.
            bool tethered=near.dependent.sqrMagnitude>(band.march?13*13:7.5f*7.5f) && Fawn(in p)<0;
            p.Focus=Vector2.zero;
            switch(mind.act)
            {
                case FaunaAct.Walk:
                    if(tethered) { m.Facing=near.dependent.normalized; m.Watching=true; break; }
                    March(index,ref a,band,walk,dt);
                    break;
                case FaunaAct.Drink: Drink(ref a,band,walk,dt); break;
                case FaunaAct.Wade: Wade(index,ref a,band,walk,dt); break;
                case FaunaAct.Lick:
                    if(!mind.placed)
                    {
                        var at=Bearing(Tau*Chance(ref mind))*(2.4f+2*Chance(ref mind));
                        (mind.x,mind.z,mind.placed)=(band.x+at.x,band.z+at.y,true);
                    }
                    if(!Arrive(ref a,mind.x,mind.z,walk*.8f,.5f)) { a.shown=FaunaAct.Walk; mind.done=mind.age>40 && p.Speed<.05f; break; }
                    m.Facing=To(in p,band.x,band.z).normalized;
                    p.Focus=p.Direction*Forage.Reach(p.Species)*p.Scale;
                    mind.spent+=dt;
                    break;
                case FaunaAct.Watch: herd.Lookout(ref m,in p,index); herd.Part(ref m,index,walk*.65f); break;
                case FaunaAct.Bask:
                    // Broadside to the sun, on the flank that is nearer to hand.
                    var flank=Across(Sunward);
                    if(mind.stage==0) (mind.stage,mind.side)=(1,Vector2.Dot(flank,p.Direction)<0?-1:1);
                    m.Facing=flank*mind.side;
                    if(Aligned(in p,m.Facing,.9f)) mind.spent+=dt;
                    if(mind.cold<.04f && band.plan.Act!=FaunaAct.Bask) mind.done=true;
                    break;
                case FaunaAct.Lie: case FaunaAct.Freeze:
                    if(mind.act==FaunaAct.Lie && m.Rest==0 && mind.age<12 && herd.Part(ref m,index,walk)) break;
                    a.down=true;
                    if(mind.act==FaunaAct.Lie && mind.weary<=0 &&
                        !(p.Species==FaunaKinds.Lowmane && Station(band)==LifeStation.Bed)) mind.done=true;
                    break;
                case FaunaAct.Play: Play(index,ref a,dt); break;
                case FaunaAct.Mark:
                    if(mind.age>5+6*mind.side*mind.side) mind.done=true;
                    mind.itch=500+700*Chance(ref mind);
                    break;
                case FaunaAct.Call:
                    if(near.kin>0) p.Focus=near.closest;
                    if(mind.stage==0)
                    {
                        // A mother answers her calf, a little later.
                        mind.stage=1;
                        int mother=p.Maturity<1?Live(m.Guardian):-1;
                        if(mother>=0) animals[mother].mind.voice=Min(animals[mother].mind.voice,4.5f);
                    }
                    mind.voice=(p.Maturity<1?160:320)+420*Chance(ref mind);
                    if(mind.age>2.6f) mind.done=true;
                    break;
                case FaunaAct.Stand:
                    if(Cooling(in p,in mind,band))
                    {
                        // On the pasture it stops where it stands, within the leash of a grazer.
                        float leash=Station(band)==LifeStation.Lookout?1.1f:9.5f;
                        if(mind.slotted && !Arrive(ref a,mind.slotEast,mind.slotNorth,walk,leash)) a.shown=FaunaAct.Walk;
                        else m.Facing=Broadside(p.Direction);
                        break;
                    }
                    var body=To(in p,band.lostEast,band.lostNorth);
                    m.Facing=body.normalized;
                    p.Focus=body;
                    if(band.grief<=0 || mind.spent>band.grief && mind.spent>25) { mind.done=true; break; }
                    if(body.magnitude>3.6f+.8f*(p.Id%3)) { m.Goal=body; m.Pace=walk*.6f; }
                    else mind.spent+=dt;
                    break;
                case FaunaAct.Limp: Limp(ref a,band); break;
                case FaunaAct.Display: Display(index,ref a,band,walk,dt); break;
                case FaunaAct.Guard:
                    int mate=Live(mind.wish!=0?mind.wish:Mate(index,in a,20));
                    if(mate<0) { mind.done=true; break; }
                    p.Focus=Offset(in p,in animals[mate].pose);
                    if(p.Focus.magnitude>5.5f) { m.Goal=p.Focus; m.Pace=walk; }
                    else m.Facing=Turned(p.Focus.normalized,1.2f*mind.side);
                    break;
                case FaunaAct.Nurse: case FaunaAct.Nuzzle: case FaunaAct.Parallel: case FaunaAct.Clash: case FaunaAct.Shove: case FaunaAct.Court:
                    Together(index,ref a,band,walk,dt);
                    break;
                case FaunaAct.Graze when a.forage.Drawn:
                    a.food=a.forage.TryGoal(flora,this,index,dt,out a.plant,a.ground,a.slope);
                    if(!a.food) break;
                    if(a.plant.sqrMagnitude>3*3) a.shown=FaunaAct.Walk;
                    herd.Feed(ref m,this,index,in p,home,true,a.plant,walk,dt);
                    break;
                default: // Free and Graze keep the herd together
                    int calf=Fawn(in p);
                    if(calf>=0 && !mind.slotted)
                    {
                        // She feeds well away from it and never looks that way.
                        ref readonly var fawn=ref animals[calf].pose;
                        var apart=Bearing(Tau*Herd.Vigilance(fawn.Id))*38;
                        var way=To(in p,fawn.East+apart.x,fawn.North+apart.y);
                        if(way.sqrMagnitude>(gathering?16:120)) { a.gathered=true; m.Goal=way; m.Pace=walk; break; }
                    }
                    else if(mind.slotted && near.guardianId==0 && !band.march && band.pool==Pool.None)
                    {
                        var slot=To(in p,mind.slotEast,mind.slotNorth);
                        if(slot.sqrMagnitude>(gathering?9:90)) { a.gathered=true; m.Goal=slot; m.Pace=walk; break; }
                    }
                    // In the dark they draw together.
                    else if(herd.Gather(ref m,in p,index,dt,home,walk,temper.Space*(Night?.72f:1),gathering)) { a.gathered=true; break; }
                    if(mind.yield>0) { mind.yield-=dt; m.Goal=mind.giveWay*8; m.Pace=walk*(mind.yield>4?2.1f:1.1f); break; }
                    if(tethered)
                    {
                        // She waits for it, and goes to meet it when it is really lost.
                        m.Watching=true;
                        m.Facing=near.dependent.normalized;
                        if(near.dependent.sqrMagnitude>18*18) { m.Goal=near.dependent; m.Pace=walk*(near.dependent.sqrMagnitude>28*28?3.2f:1.4f); }
                        break;
                    }
                    if(herd.Part(ref m,index,walk)) break;
                    if(mind.act==FaunaAct.Free) break;
                    a.food=m.hungry && a.forage.TryGoal(flora,this,index,dt,out a.plant,a.ground,a.slope);
                    if(herd.Feed(ref m,this,index,in p,home,a.food,a.plant,walk,dt) || a.food) break;
                    if(!m.hungry) { mind.done=true; break; }
                    // On the cold rim there is no grass to stand in for
                    // a missing patch of lichen. Seek another living plant.
                    if(p.Species==FaunaKinds.Lowmane)
                    {
                        if((mind.timer-=dt)<=0)
                        {
                            mind.timer=2+3*Chance(ref mind);
                            mind.placed=TryPasture(index,out var food);
                            if(mind.placed) (mind.x,mind.z)=(p.East+food.x,p.North+food.y);
                        }
                        if(mind.placed && !Arrive(ref a,mind.x,mind.z,walk,2)) a.shown=FaunaAct.Walk;
                        break;
                    }
                    // Beyond the plants that stand in full it crops the turf.
                    // Within them it looks about for a while before it settles for less.
                    if(flora && flora.Resident(p.East,p.North) && (mind.spent+=dt)<5) break;
                    if((mind.timer-=dt)<=0)
                    {
                        mind.timer=mind.stage==0?6+7*Chance(ref mind):2+1.5f*Chance(ref mind);
                        mind.stage^=1;
                        if(mind.stage==0)
                        {
                            var on=Turned(p.Direction,(Chance(ref mind)-.5f)*1.6f)*4+near.center*.05f+home*.03f;
                            (mind.x,mind.z)=(p.East+on.x,p.North+on.y);
                            mind.placed=true;
                        }
                    }
                    if(mind.stage==1) a.crop=true;
                    else if(mind.placed) Arrive(ref a,mind.x,mind.z,walk*.6f,.4f);
                    break;
            }
        }

        static Vector2 Turned(Vector2 v,float angle)
        {
            float c=Cos(angle),s=Sin(angle);
            return new Vector2(c*v.x+s*v.y,c*v.y-s*v.x);
        }

        // In line behind the old one. Each waits until the one ahead has gone a
        // little way, so a herd leaves as a string and not as a crowd.
        void March(int index,ref Animal a,Band band,float walk,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            var temper=FaunaTemper.Of(p.Species);
            if(index==band.lead)
            {
                var next=band.plan.Moving?To(in p,band.plan.NextEast,band.plan.NextNorth):To(in p,band.plan.East,band.plan.North);
                var slot=mind.slotted?To(in p,mind.slotEast,mind.slotNorth):To(in p,band.plan.East,band.plan.North);
                // Keep to the script by the length of the stride. Behind it she
                // steps out, ahead of it she takes her time.
                float ahead=Vector2.Dot(slot,next.normalized);
                m.Goal=slot.magnitude>14 && ahead>0?slot:next;
                m.Pace=walk*Clamp(1+.05f*ahead,.7f,1.3f);
                p.Focus=next;
                if(next.magnitude<4) { m.Pace=0; return; }
                // Held up by a slough or a wall of rock, she looks for a way
                // round and keeps to it for a while.
                mind.spent=p.Speed<.12f?mind.spent+dt:0;
                if(mind.spent>3) { mind.spent=0; Skirt(ref a,m.Goal); }
                if(!mind.placed) return;
                var round=To(in p,mind.x,mind.z);
                if((mind.timer-=dt)<0 || round.magnitude<2.5f) { mind.placed=false; return; }
                m.Goal=round;
                m.Pace=walk;
                return;
            }
            int before=-1;
            bool calf=p.Age==FaunaAge.Juvenile && m.Guardian!=0;
            for(int j=band.first;j>=0;j=links[j])
            {
                ref readonly var other=ref animals[j].pose;
                if(calf) { if(other.Id==m.Guardian) { before=j; break; } continue; }
                if(j==index || other.Age==FaunaAge.Juvenile || j!=band.lead && other.Rank>=p.Rank) continue;
                if(before<0 || before==band.lead || j!=band.lead && other.Rank>animals[before].pose.Rank) before=j;
            }
            if(before<0) return;
            ref readonly var front=ref animals[before].pose;
            var to=Offset(in p,in front);
            // Calves walk at the flank, the others a length behind.
            float gap=calf?1.1f:temper.File+1.4f*Herd.Vigilance(p.Id^0x4fu);
            var target=to-front.Direction*gap+(calf?Across(front.Direction)*(2.1f*(p.Id%2==0?1:-1)):Vector2.zero);
            float d=target.magnitude,off=to.magnitude;
            bool started=mind.stage==1;
            if(!started && off<gap+(calf?1:2.2f)) { m.Facing=to.normalized; return; }
            mind.stage=front.Speed>.1f || off>gap+1.5f?1:0;
            if(off<gap*.8f && !calf) return;
            m.Goal=target;
            m.Pace=(front.Speed/p.Scale+.5f*Clamp(Vector2.Dot(target,to)/Max(.1f,off),-1,3))/Max(.7f,p.PaceFactor);
            m.Pace=Clamp(m.Pace,.2f,walk*(calf?2.2f:1.6f));
            if(d<.4f) m.Pace=0;
        }

        // The bearing on which there is ground to walk on for the longest way that
        // still leads somewhere near where she wants to be.
        void Skirt(ref Animal a,Vector2 goal)
        {
            ref var p=ref a.pose;
            ref var mind=ref a.mind;
            var foot=FaunaTemper.Of(p.Species).Foot;
            var last=mind.placed?To(in p,mind.x,mind.z).normalized:Vector2.zero;
            float best=float.NegativeInfinity;
            for(int k=0;k<16;k++)
            {
                var way=Bearing(k*Tau/16);
                float reach=0;
                while(reach<34 && Support(p.East+way.x*(reach+2),p.North+way.y*(reach+2),in foot,out _,out _) &&
                    !OverlapsRock(p.East+way.x*(reach+2),p.North+way.y*(reach+2),1.4f)) reach+=2;
                // Turning back on the way she came round would go on for ever.
                float score=reach*(.55f+.45f*Vector2.Dot(way,goal.normalized))-(Vector2.Dot(way,last)<-.6f?14:0);
                if(reach<4 || score<=best) continue;
                best=score;
                (mind.x,mind.z)=(p.East+way.x*reach*.85f,p.North+way.y*reach*.85f);
                (mind.placed,mind.timer)=(true,26);
            }
            a.trail.Clear();
        }

        void Drink(ref Animal a,Band band,float walk,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            a.shown=FaunaAct.Free;
            if(band.survey!=200 || band.pool==Pool.None || !mind.placed && !Claim(band,ref a))
            {
                // No room. Stand back and wait for some.
                if(mind.age>6 || band.pool==Pool.None) { mind.done=true; mind.think=2; }
                return;
            }
            a.wet=true;
            var facing=band.spots[mind.spot].to;
            if(mind.stage==0)
            {
                a.shown=p.Speed>.05f?FaunaAct.Walk:FaunaAct.Free;
                if(mind.age>70) { mind.done=true; return; }
                if(!Arrive(ref a,mind.x,mind.z,walk*.85f,.30f)) return;
                m.Facing=facing;
                if(!Aligned(in p,facing) || p.Speed>.05f) return;
                mind.stage=1;
                mind.age=0; // The gesture begins as the head goes down
            }
            if(band.river && !RiverDrink(in p,p.East,p.North,a.ground,p.Direction))
            {
                // Arrival allows 30 cm of error. Try the next opening if the
                // muzzle missed, or a rock came in while the head was down.
                band.spots[mind.spot].owner=0;
                mind.rounds=mind.spot+1;
                mind.spent=0;
                mind.placed=false;
                mind.stage=0;
                return;
            }
            a.shown=FaunaAct.Drink;
            m.Facing=facing;
            mind.spent+=dt;
            p.Focus=p.Direction*Forage.Reach(p.Species)*p.Scale;
            if(mind.spent>1.5f) mind.thirst=Max(0,mind.thirst-dt*.030f);
            if(mind.thirst<=.04f) mind.done=true;
        }

        // Is there water of a wading depth where they are?
        static bool Shallows(Band band) => band.survey==200 && (band.pool==Pool.Open || band.plan.Station==LifeStation.Feed);

        // Abreast from the bank to the deep, along the shore and into the wind.
        void Wade(int index,ref Animal a,Band band,float walk,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            a.wet=true;
            var along=Across(band.shore);
            if(index==band.lead || band.marchEast==0 && band.marchNorth==0)
            {
                var wind=game.weather.Airflow.SurfaceWind;
                var travel=new Vector2(band.marchEast,band.marchNorth);
                if(travel==Vector2.zero) travel=along*(wind.x*along.x+wind.z*along.y>0?-1:1);
                // Turn back before the line strays from its water.
                float from=(float)((p.East-band.poolEast)*along.x+(p.North-band.poolNorth)*along.y);
                if(Abs(from)>34) travel=along*-Sign(from);
                (band.marchEast,band.marchNorth)=(travel.x,travel.y);
            }
            var line=new Vector2(band.marchEast,band.marchNorth);
            int lane=0;
            for(int j=band.first;j>=0;j=links[j])
            {
                if(animals[j].mind.act==FaunaAct.Wade && animals[j].pose.Rank<p.Rank) lane++;
            }
            if((mind.timer-=dt)<=0 || !mind.placed)
            {
                mind.timer=1;
                // The front of the line is where the old one stands. Out from the
                // bank, each takes the first free depth that suits it.
                ref readonly var lead=ref animals[band.lead].pose;
                double fx=index==band.lead?p.East+line.x*2.2:lead.East,fz=index==band.lead?p.North+line.y*2.2:lead.North;
                double back=(fx-band.poolEast)*line.x+(fz-band.poolNorth)*line.y-(lane/5)*4.5-(lane%5)*.7;
                float best=float.PositiveInfinity;
                var foot=FaunaTemper.Of(p.Species).Foot;
                for(int k=0;k<24;k++)
                {
                    float outward=-14+k*1.3f; // No shore is straight for long
                    double x=band.poolEast+line.x*back+band.shore.x*outward,z=band.poolNorth+line.y*back+band.shore.y*outward;
                    if(!Support(x,z,in foot,out float y,out _)) continue;
                    float depth=Depth(x,z,y),want=.22f+.11f*(lane%5);
                    if(depth<.13f || depth>.73f || Occupied(x,z,p.Id,2.7f)) continue;
                    float cost=Abs(depth-want)+.02f*To(in p,x,z).magnitude;
                    if(cost>=best) continue;
                    best=cost;
                    (mind.x,mind.z,mind.placed)=(x,z,true);
                }
                if(float.IsPositiveInfinity(best) && (mind.stage++>6)) { mind.done=true; return; }
            }
            var to=To(in p,mind.x,mind.z);
            if(to.magnitude>.6f) { m.Goal=to; m.Pace=Min(walk*.55f,.2f+.6f*to.magnitude); }
            else m.Facing=line;
            // It feeds while it steps, and lifts its head to swallow.
            bool under=TryFloor(p.East,p.North,out float bed) && Depth(p.East,p.North,bed)>.12f;
            a.crop=under && p.Speed<.8f;
            if(!under) a.shown=FaunaAct.Walk;
            p.Focus=p.Direction*Forage.Reach(p.Species)*p.Scale;
            if(under) mind.spent+=dt;
        }

        // The young run rings round their mothers and hop for no reason.
        void Play(int index,ref Animal a,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            ref readonly var near=ref herd.Near(index);
            var centre=near.guardian;
            float angle=Atan2(-centre.x,-centre.y)+mind.side*1.1f;
            m.Goal=centre+Bearing(angle)*(5.2f+1.2f*Sin(mind.age*1.7f));
            m.Pace=(2.1f+.9f*Sin(mind.age*.9f+p.Id%7))/p.Scale;
            m.Dash=true;
            if((mind.timer-=dt)<=0 && p.Speed>1.2f)
            {
                mind.timer=.9f+1.3f*Chance(ref mind);
                mind.span=.44f;
                if(Chance(ref mind)<.2f) mind.side=-mind.side;
            }
            mind.span-=dt;
            mind.company=Max(0,mind.company-dt*.03f);
            if(mind.age>8+14*Herd.Vigilance(p.Id^(uint)mind.rounds)) mind.done=true;
        }

        // The calf that this mother has left lying in the grass, or -1.
        int Fawn(in FaunaContact mother)
        {
            if(mother.Species!=FaunaKinds.Reedhart || mother.Male) return -1;
            for(int j=0;j<Count;j++)
                if(animals[j].mind.act==FaunaAct.Freeze && animals[j].member.Guardian==mother.Id) return j;
            return -1;
        }

        // A mother draws a walker away from a calf in the grass: lame until he
        // is far enough from it, then suddenly not.
        bool Lure(int index,in Animal a,Band band)
        {
            if(band.spent>0 || a.mind.suspicion<Uneasy || Fawn(in a.pose)<0) return false;
            var from=To(in a.pose,a.mind.fromEast,a.mind.fromNorth);
            return from.sqrMagnitude<37*37;
        }

        void Limp(ref Animal a,Band band)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            var from=To(in p,a.mind.fromEast,a.mind.fromNorth);
            var calf=Vector2.zero;
            int fawn=Fawn(in p);
            if(fawn>=0) calf=Offset(in p,in animals[fawn].pose);
            m.Goal=(-from.normalized-.7f*calf.normalized).normalized*8;
            // Always a little out of his reach.
            m.Pace=Lerp(1.9f,.5f,InverseLerp(9,18,from.magnitude))/p.Scale;
            p.Focus=from;
            // Once the calf is up and running there is nothing left to hide.
            if(from.magnitude>32 || calf.magnitude>62 || a.mind.age>55 || fawn<0 && a.mind.age>1) (a.mind.done,band.spent)=(true,40);
        }
    }
}
