using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // What two animals do together, and what a whole herd does as one body.
    // Nothing here is staged. A season, a place and two tempers bring it about,
    // and size, age and condition settle it.
    public sealed partial class FaunaField
    {
        // Is this one free to be asked?
        bool Willing(uint id,FaunaAct act,float reach,in FaunaContact by)
        {
            int j=Live(id);
            if(j<0) return false;
            ref readonly var a=ref animals[j];
            return a.mind.partner==0 && a.mind.suspicion<Stare && !a.member.Running && a.mind.act!=FaunaAct.Drink &&
                FaunaRules.Rule(a.mind.act).Hold<2 && (a.member.Rest<.05f || act==FaunaAct.Nurse) &&
                a.mind.act is not (FaunaAct.Freeze or FaunaAct.Stand) && Offset(in by,in a.pose).sqrMagnitude<reach*reach;
        }

        // The nearest of its own kind that is free: a rival for a bull in the
        // rut, else one of the herd.
        uint Companion(int index,in Animal a,bool rival,float reach)
        {
            float best=reach*reach;
            uint chosen=0;
            for(int j=0;j<Count;j++)
            {
                ref readonly var other=ref animals[j].pose;
                if(j==index || other.Species!=a.pose.Species || (rival?!other.Male || other.Maturity<1:other.Herd!=a.pose.Herd)) continue;
                float d=Offset(in a.pose,in other).sqrMagnitude;
                if(d>=best || !Willing(other.Id,FaunaAct.Nuzzle,reach,in a.pose)) continue;
                (best,chosen)=(d,other.Id);
            }
            return chosen;
        }

        uint Mate(int index,in Animal a,float reach)
        {
            float best=reach*reach;
            uint chosen=0;
            for(int j=0;j<Count;j++)
            {
                ref readonly var other=ref animals[j].pose;
                if(j==index || other.Male || other.Species!=a.pose.Species || other.Maturity<1) continue;
                float d=Offset(in a.pose,in other).sqrMagnitude;
                if(d>=best || !Willing(other.Id,FaunaAct.Court,reach,in a.pose)) continue;
                (best,chosen)=(d,other.Id);
            }
            return chosen;
        }

        void Meet(ref Animal a,uint with,FaunaAct act)
        {
            Begin(ref a,act);
            int j=Live(with);
            if(j<0) { a.mind.done=true; return; }
            ref var b=ref animals[j];
            Begin(ref b,act);
            (a.mind.partner,a.mind.host,a.mind.span)=(with,true,Chance(ref a.mind));
            b.mind.partner=a.pose.Id;
        }

        static void Part(ref Animal a,ref Animal b)
        {
            (a.mind.done,b.mind.done)=(true,true);
            (a.mind.partner,b.mind.partner)=(0,0);
            (a.mind.company,b.mind.company)=(0,0);
            (a.mind.think,b.mind.think)=(0,0);
        }

        // The loser walks away. Nobody is hurt.
        static void Yield(ref Animal loser,in Animal winner)
        {
            loser.mind.yield=6;
            loser.mind.giveWay=-Offset(in loser.pose,in winner.pose).normalized;
        }

        internal static float Strength(in FaunaContact p) => p.Scale*(.35f+.65f*p.Vitality)*(.94f+.12f*p.Boldness);

        void Together(int index,ref Animal a,Band band,float walk,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            int j=Live(mind.partner);
            if(j<0 || animals[j].mind.partner!=p.Id) { mind.done=true; mind.partner=0; return; }
            ref var b=ref animals[j];
            if(b.member.Running || b.mind.suspicion>=Uneasy || mind.age>FaunaRules.Rule(mind.act).Most) { Part(ref a,ref b); return; }
            var to=Offset(in p,in b.pose);
            float d=to.magnitude,mean=.5f*(p.Scale+b.pose.Scale);
            p.Focus=to;
            switch(mind.act)
            {
                case FaunaAct.Nurse: Nurse(ref a,ref b,to,dt); break;
                case FaunaAct.Nuzzle:
                {
                    float gap=2.05f*mean;
                    m.Facing=to.normalized;
                    if(mind.host && mind.stage==0 && d>gap+.2f)
                    {
                        a.shown=FaunaAct.Walk;
                        m.Goal=to-to.normalized*gap;
                        m.Pace=Min(walk,.3f+d-gap);
                        if(mind.age>14) Part(ref a,ref b);
                        break;
                    }
                    if(!mind.host) { if(b.mind.stage==0) a.shown=FaunaAct.Free; break; }
                    if(mind.stage==0 && Aligned(in p,m.Facing,.9f)) (mind.stage,b.mind.stage,mind.age,b.mind.age)=(1,1,0,0);
                    else if(mind.stage==0) a.shown=FaunaAct.Free;
                    else if(mind.age>4+6*mind.span) Part(ref a,ref b);
                    break;
                }
                case FaunaAct.Parallel: Parallel(ref a,ref b,to,walk,dt); break;
                case FaunaAct.Shove: Shove(ref a,ref b,to,mean,dt); break;
                case FaunaAct.Clash: Clash(ref a,ref b,to,mean,walk,dt); break;
                case FaunaAct.Court:
                {
                    // She walks a little and stops. He keeps at her flank.
                    bool pause=Repeat(mind.age+3*mind.span,15)>9;
                    if(p.Male)
                    {
                        var at=to-b.pose.Direction*1.4f*mean+Across(b.pose.Direction)*(2.2f*mind.side*mean);
                        if(at.magnitude>.8f) { m.Goal=at; m.Pace=Min(walk*1.25f,.3f+at.magnitude); }
                        else m.Facing=b.pose.Direction;
                        if(mind.age>24+46*Max(mind.span,b.mind.span)) Part(ref a,ref b);
                    }
                    else
                    {
                        a.shown=pause?FaunaAct.Free:FaunaAct.Walk;
                        var home=To(in p,band.x,band.z);
                        var on=(p.Direction+home*.02f+Across(p.Direction)*.15f*Sin(mind.age*.2f)).normalized;
                        if(!pause && d<9) { m.Goal=on*6; m.Pace=walk*.62f; }
                    }
                    break;
                }
            }
        }

        // The calf comes in from the side, turns head to tail with its mother
        // and reaches in under her flank. She stands, and looks round at it.
        void Nurse(ref Animal a,ref Animal b,Vector2 to,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            if(!mind.host)
            {
                if(b.mind.stage<2) a.shown=m.Rest>0?FaunaAct.Lie:FaunaAct.Free;
                return;
            }
            var ahead=b.pose.Direction;
            float side=Vector2.Dot(Across(ahead),-to)<0?-1:1,s=b.pose.Scale;
            if(mind.stage==0) mind.side=side;
            var outward=Across(ahead)*mind.side;
            var inward=(-ahead*.62f-outward*.78f).normalized;
            float reach=1.02f*p.Scale;
            var udder=to-ahead*(.40f*s)+outward*(.13f*s);
            if(mind.stage<2)
            {
                a.shown=FaunaAct.Walk;
                if(b.member.Rest>0) { m.Facing=to.normalized; a.shown=FaunaAct.Free; if(mind.age>12) Part(ref a,ref b); return; }
                var at=mind.stage==0?to+outward*(1.7f*s):udder-inward*reach;
                if(at.magnitude>(mind.stage==0?.45f:.14f))
                {
                    m.Goal=at;
                    m.Pace=Min(1.5f,.22f+1.2f*at.magnitude)/p.Scale;
                    if(mind.stage==1) m.Facing=inward;
                    if(mind.age>18) Part(ref a,ref b);
                    return;
                }
                if(mind.stage==0) { mind.stage=1; return; }
                m.Facing=inward;
                if(!Aligned(in p,inward,.96f)) return;
                (mind.stage,b.mind.stage,mind.age,b.mind.age,mind.spent)=(2,2,0,0,0);
            }
            p.Focus=udder;
            m.Facing=inward;
            mind.spent+=dt;
            mind.milk=Max(0,mind.milk-dt*.028f);
            if(mind.milk<=0 && mind.spent>12) Part(ref a,ref b);
        }

        // Side by side and stiff in the legs, each to see how large the other
        // is. Sailbacks do it in a ring. One such walk in five comes to a push.
        void Parallel(ref Animal a,ref Animal b,Vector2 to,float walk,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            ref var host=ref mind.host?ref mind:ref b.mind;
            bool ring=p.Species==FaunaKinds.Sailback;
            if(mind.host && mind.stage==0)
            {
                // They meet half way, on ground that both can stand on.
                var middle=to*.5f;
                (mind.x,mind.z)=(p.East+middle.x,p.North+middle.y);
                mind.side=Atan2(to.y,-to.x); // The heading across the line between them
                mind.stage=1;
            }
            if(host.stage==0) return;
            var along=Bearing(host.side);
            float lane=(mind.host?-1:1)*(ring?2.5f:1.7f);
            var centre=To(in p,host.x,host.z);
            Vector2 at;
            if(ring) at=centre+Bearing(host.side+host.timer*.32f+(mind.host?0:PI))*2.6f;
            else
            {
                const float leg=15;
                float run=PingPong(host.timer*.95f,leg)-.5f*leg;
                at=centre+along*run+new Vector2(-along.y,along.x)*lane;
            }
            if(host.stage==1)
            {
                a.shown=FaunaAct.Walk;
                if(at.magnitude>1) { m.Goal=at; m.Pace=Min(walk*1.3f,.3f+at.magnitude); mind.placed=false; }
                else { m.Facing=ring?-centre.normalized:along; mind.placed=true; a.shown=FaunaAct.Display; }
                if(!mind.host) return;
                if(mind.placed && b.mind.placed) { mind.stage=2; mind.age=b.mind.age=0; }
                else if(mind.age>40) Part(ref a,ref b);
                return;
            }
            if(at.magnitude>.25f) { m.Goal=at; m.Pace=Min(walk*1.15f,.35f+at.magnitude); }
            if(!mind.host) return;
            // The pace is that of the slower one, so they stay abreast.
            float behind=Max(at.magnitude,To(in b.pose,mind.x,mind.z).magnitude>14?3:0);
            mind.timer+=dt*Clamp01(1.9f-behind);
            if(mind.age<(ring?60+30*mind.span:28+34*mind.span)) return;
            bool stronger=Strength(in p)>=Strength(in b.pose);
            // Well matched ones settle it by weight.
            float even=1-Abs(Strength(in p)/Strength(in b.pose)-1)*3;
            if(!ring && Chance(ref mind)<.34f*Clamp01(even)) { uint other=mind.partner; Meet(ref a,other,FaunaAct.Shove); return; }
            Part(ref a,ref b);
            if(stronger) Yield(ref b,in a); else Yield(ref a,in b);
        }

        void Shove(ref Animal a,ref Animal b,Vector2 to,float mean,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            float d=to.magnitude,gap=FaunaModels.Build(p.Species).Head.z*1.72f*mean;
            var axis=to/Max(.01f,d);
            m.Facing=axis;
            if(mind.stage==0)
            {
                a.shown=p.Speed>.05f?FaunaAct.Walk:FaunaAct.Free;
                if(d>gap+.12f && Aligned(in p,axis,.8f)) { m.Goal=axis*(.5f*(d-gap)); m.Pace=Min(1.1f,.25f+d-gap); }
                else if(d<gap-.25f) { m.Goal=-axis*(gap-d); m.Pace=.6f; }
                if(!mind.host) return;
                if(d<gap+.2f && Aligned(in p,axis) && Aligned(in b.pose,-axis))
                    (mind.stage,b.mind.stage,mind.age,b.mind.age)=(1,1,0,0);
                else if(mind.age>16) Part(ref a,ref b);
                return;
            }
            // The heavier leans in. The other gives ground a step at a time.
            float edge=Strength(in p)-Strength(in b.pose);
            float push=.16f*Sin(1.7f*(mind.host?mind.age:b.mind.age))*(mind.host?1:-1)+Clamp(edge*2.2f,-.34f,.34f);
            float slack=d-gap;
            m.Goal=axis*Clamp(push+.9f*slack,-.9f,.9f);
            m.Pace=(Abs(push)+.8f*Abs(slack))/p.Scale;
            if(!mind.host || mind.age<5+10*mind.span*Clamp01(1.2f-3*Abs(edge))) return;
            Part(ref a,ref b);
            if(edge>=0) Yield(ref b,in a); else Yield(ref a,in b);
        }

        // They back off, turn, and run at each other with their heads down.
        void Clash(ref Animal a,ref Animal b,Vector2 to,float mean,float walk,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            ref var host=ref mind.host?ref mind:ref b.mind;
            float d=to.magnitude,contact=2.5f*mean;
            var axis=to/Max(.01f,d);
            if(mind.host && !mind.placed)
            {
                (mind.x,mind.z)=(p.East+.5*to.x,p.North+.5*to.y);
                mind.side=Atan2(axis.x,axis.y);
                mind.placed=true;
                mind.rounds=0;
                mind.span=3+Round(9*mind.span*Clamp01(1.25f-4*Abs(Strength(in p)-Strength(in b.pose))));
            }
            if(!host.placed) return;
            float now=host.timer;
            if(mind.host) mind.timer+=dt;
            switch(host.stage)
            {
                case 0:
                    // To the marks, thirteen metres either side of the first meeting.
                    var at=To(in p,host.x,host.z)+Bearing(host.side)*(mind.host?-12.5f:12.5f);
                    a.shown=FaunaAct.Walk;
                    if(at.magnitude>1.2f) { m.Goal=at; m.Pace=Min(walk*1.5f,.4f+at.magnitude); }
                    else { m.Facing=axis; a.shown=FaunaAct.Mark; }
                    if(mind.host && (now>5 && To(in p,mind.x,mind.z).magnitude>10.5f && To(in b.pose,mind.x,mind.z).magnitude>10.5f || now>15))
                        (mind.stage,mind.timer)=(d>9?1:9,0);
                    break;
                case 1:
                    m.Facing=axis;
                    a.shown=FaunaAct.Mark;
                    if(mind.host && now>1.8f+1.6f*Herd.Vigilance(p.Id^(uint)mind.rounds) && Aligned(in p,axis) && Aligned(in b.pose,-axis))
                        (mind.stage,mind.timer,mind.age,b.mind.age)=(2,0,3,3);
                    else if(mind.host && now>7) mind.stage=9;
                    break;
                case 2:
                    m.Goal=axis*(d+6);
                    m.Dash=true;
                    m.Pace=6.1f/p.Scale;
                    if(!mind.host) break;
                    if(d<=contact)
                    {
                        // Horn on horn. The recoil starts the gesture afresh.
                        (mind.stage,mind.timer,mind.age,b.mind.age)=(3,0,0,0);
                        p.Speed=b.pose.Speed=0;
                        a.member.velocity=b.member.velocity=default;
                        mind.rounds++;
                    }
                    else if(now>6) mind.stage=9;
                    break;
                case 3:
                    m.Facing=axis;
                    if(!mind.host || now<1.9f) break;
                    bool over=mind.rounds>=mind.span;
                    mind.timer=0;
                    mind.stage=over?9:0;
                    break;
                default:
                    if(!mind.host) break;
                    Part(ref a,ref b);
                    if(Strength(in p)>=Strength(in b.pose)) Yield(ref b,in a); else Yield(ref a,in b);
                    break;
            }
        }

        // On the trampled stand, broadside to whoever is nearest, quills up.
        void Display(int index,ref Animal a,Band band,float walk,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            if(!mind.placed)
            {
                if(mind.slotted) (mind.x,mind.z)=(mind.slotEast,mind.slotNorth);
                else
                {
                    // Bulls keep twenty five metres apart, on a pattern of sixes.
                    int k=0;
                    for(int j=band.first;j>=0;j=links[j]) if(animals[j].pose.Male && animals[j].pose.Rank<p.Rank) k++;
                    var at=k==0?Vector2.zero:Bearing(k*Tau/6+Tau*Herd.Vigilance(band.id))*25;
                    (mind.x,mind.z)=(band.x+at.x,band.z+at.y);
                }
                mind.placed=true;
            }
            if(mind.stage==0)
            {
                a.shown=FaunaAct.Walk;
                if(!Arrive(ref a,mind.x,mind.z,walk,1.4f)) { if(mind.age>60) mind.done=true; return; }
                (mind.stage,mind.age)=(1,0);
            }
            mind.spent+=dt;
            // Trampling and showing off make a bull want an answer.
            mind.company=Clamp01(mind.company+dt/95);
            float best=60*60;
            for(int j=0;j<Count;j++)
            {
                ref readonly var other=ref animals[j].pose;
                if(j==index || other.Species!=p.Species || other.Maturity<1) continue;
                var to=Offset(in p,in other);
                if(to.sqrMagnitude>=best) continue;
                best=to.sqrMagnitude;
                p.Focus=to;
            }
            if((mind.timer-=dt)<=0) { mind.timer=9+9*Chance(ref mind); mind.side=-mind.side; }
            var facing=p.Focus!=Vector2.zero?p.Focus.normalized:p.Direction;
            m.Facing=Turned(facing,1.35f*mind.side);
        }

        // Frostbacks do not run from what they can face. With four grown ones
        // at hand they close up, horns out and calves within.
        void Close(Band band,float dt)
        {
            int species=animals[band.lead].pose.Species;
            bool lowmane=species==FaunaKinds.Lowmane;
            if(!lowmane && species!=FaunaKinds.Frostback) return;
            // Cold alone never closes the circle. A short lull does not
            // send the calves out into the storm either.
            bool shelter=lowmane && game.weather.LocalAir.Storm>=(band.ring>0?.61f:.72f);
            bool threat=shelter;
            for(int i=band.first;i>=0;i=links[i])
            {
                ref var a=ref animals[i];
                if(a.pose.Alert==Vector2.zero || a.shipward || a.menace==0 || lowmane && a.menace!=2) continue;
                threat=true;
                (band.menaceEast,band.menaceNorth)=(a.menaceEast,a.menaceNorth);
            }
            if(band.ring<=0)
            {
                if(band.spent>0 || !threat || band.adults<4) return;
                double x=0,z=0;
                int near=0;
                ref readonly var lead=ref animals[band.lead].pose;
                for(int i=band.first;i>=0;i=links[i])
                {
                    ref readonly var p=ref animals[i].pose;
                    if(p.Maturity<1 || Offset(in lead,in p).sqrMagnitude>30*30) continue;
                    x+=p.East; z+=p.North; near++;
                }
                if(near<4) return;
                (band.ringEast,band.ringNorth,band.ringing)=(x/near,z/near,0);
            }
            // One that sits and waits outlasts them. In the end they go.
            else if(!shelter && (band.ringing+=dt)>200) { (band.ring,band.spent)=(0,90); return; }
            else if(!threat) { band.ring-=dt; return; }
            if(shelter)
            {
                var wind=game.weather.LocalAir.SurfaceWind;
                var upwind=new Vector2(-wind.x,-wind.z).normalized;
                if(upwind==Vector2.zero) upwind=Vector2.up;
                band.menaceEast=band.ringEast+upwind.x*50;
                band.menaceNorth=band.ringNorth+upwind.y*50;
                band.ring=12;
                return;
            }
            // A person who will not be told gets a charge of nobody and a herd that leaves.
            if(DistanceSq(band.menaceEast-band.ringEast,band.menaceNorth-band.ringNorth)<8*8) { band.ring=0; return; }
            band.ring=90;
        }

        void Ring(int index,ref Animal a,Band band,float dt)
        {
            ref var p=ref a.pose;
            ref var m=ref a.member;
            ref var mind=ref a.mind;
            if(mind.act!=FaunaAct.Ring) Begin(ref a,FaunaAct.Ring);
            m.escape=m.alertDelay=0;
            bool grown=p.Maturity>=1;
            var front=new Vector2((float)(band.menaceEast-band.ringEast),(float)(band.menaceNorth-band.ringNorth)).normalized;
            float Angle(in FaunaContact q)
            {
                var at=new Vector2((float)(q.East-band.ringEast),(float)(q.North-band.ringNorth));
                return Repeat(Atan2(front.y*at.x-front.x*at.y,Vector2.Dot(front,at)),Tau);
            }
            // Everyone goes to the place in the circle that is nearest, in order.
            // The order is fixed once, or two would change places for ever.
            if(!mind.placed)
            {
                int before=0,size=0;
                float mine=Angle(in p),total=0;
                for(int j=band.first;j>=0;j=links[j])
                {
                    ref readonly var other=ref animals[j].pose;
                    if(other.Maturity>=1!=grown) continue;
                    size++;
                    float angle=Angle(in other);
                    total+=angle;
                    if(j!=index && (angle<mine || angle==mine && other.Rank<p.Rank)) before++;
                }
                // A Lowmane is 2.6 metres nose to tail. Leave a lane
                // between the two ranks, including for the older calves.
                float radius=p.Species==FaunaKinds.Lowmane?
                    grown?Max(4.25f,size*2.95f/Tau):size<2?0:1.44f:
                    grown?Max(2.3f,size*2.75f/Tau):size<2?0:Max(.75f,size*1.15f/Tau);
                float azimuth=Tau*before/size;
                if(p.Species==FaunaKinds.Lowmane)
                {
                    // Rotate the rank as a whole to minimize the sum of
                    // squared turns. Otherwise the last one through can be
                    // stranded between a calf and a closing shoulder.
                    azimuth+=(total-PI*(size-1))/size;
                    // Let each keep a little of its approach angle. The
                    // boldest shoulders stand farther out against the wind.
                    azimuth+=Clamp(mine-azimuth,-.10f,.10f);
                    if(grown) radius+=.54f*(p.Boldness-.5f);
                }
                var at=Turned(front,azimuth)*radius;
                (mind.x,mind.z)=(band.ringEast+at.x,band.ringNorth+at.y);
                mind.placed=true;
            }
            var to=To(in p,mind.x,mind.z);
            var outward=To(in p,band.ringEast,band.ringNorth)*-1;
            p.Focus=To(in p,band.menaceEast,band.menaceNorth);
            // Not all of them were warned beforehand, so some come from farther off and in haste.
            bool lowmane=p.Species==FaunaKinds.Lowmane;
            float tolerance=lowmane?.28f:.6f+(grown?.4f:.12f)*Max(0,mind.age-2);
            if(to.magnitude>tolerance && mind.age<(lowmane?20:9))
            {
                m.Goal=to;
                m.Pace=(lowmane?Min(3.8f,.4f+1.7f*to.magnitude):Min(6,1.3f+2.6f*to.magnitude))/p.Scale;
                m.Dash=to.magnitude>1.2f;
                a.shown=FaunaAct.Walk;
                m.Alarm=.5f;
                return;
            }
            mind.stage=1;
            m.Alarm=.32f;
            if(outward.sqrMagnitude<.5f) { m.Facing=p.Direction; return; }
            // Those in front turn full on, those behind keep their own watch.
            m.Facing=(outward.normalized+.5f*front*Max(0,Vector2.Dot(outward.normalized,front))).normalized;
        }
    }
}
