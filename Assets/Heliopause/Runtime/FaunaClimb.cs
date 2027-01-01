using System;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Keep the same ledges within reach on Vesper. In lighter gravity
    // the same push can carry a climber farther.
    internal static class Bound
    {
        internal const float Gather=.35f, Absorb=.30f, Deepest=.4f;
        internal static float Up(float gravity) => Clamp(5.4f/gravity,3,6);
        internal static float Across(float gravity) => Clamp(12.6f/gravity,7,14);

        internal delegate bool Ground(double east,double north,out float height);
        internal delegate bool Rock(double east,double north,float radius);

        // Velocity at take-off for a landing at the offset to, east, up and north,
        // with the crest of the arc so far above the higher end.
        internal static bool Throw(float gravity,Vector3 to,float clear,out Vector3 velocity,out float span)
        {
            velocity=default; span=0;
            float across=new Vector2(to.x,to.z).magnitude, crest=Max(0,to.y)+clear, most=Up(gravity);
            if(!(gravity>.01f) || across>Across(gravity) || to.y>most || crest>most || to.y<-1.5f*most) return false;
            float rise=Sqrt(2*gravity*crest);
            span=(rise+Sqrt(Max(0,rise*rise-2*gravity*to.y)))/gravity;
            velocity=new Vector3(to.x/span,rise,to.z/span);
            return true;
        }

        // The lowest throw that clears the ground and the rock between two holds.
        internal static bool Find(float gravity,double east,double north,float from,double landEast,double landNorth,float land,
            Ground ground,Rock rock,out Vector3 velocity,out float span)
        {
            var to=new Vector3((float)(landEast-east),land-from,(float)(landNorth-north));
            float across=new Vector2(to.x,to.z).magnitude;
            // Give even a level leap enough air time to cross at its sprint
            // speed. Unequal holds only lengthen the flight for this clearance.
            float time=across/FaunaTemper.Of(FaunaKinds.Ledgehorn).Sprint;
            float lowest=Max(.16f+.055f*across,gravity*time*time/8);
            for(float clear=lowest;Throw(gravity,to,clear,out velocity,out span);clear=clear*1.7f+.1f)
            {
                bool open=true;
                // Feel along the arc every half metre, and just short of the lip.
                int n=Max(4,CeilToInt(across/.6f));
                for(int i=1;i<=n && open;i++)
                {
                    float u=i<n?i*.9f/n:.93f, t=u*span, y=from+(velocity.y-.5f*gravity*t)*t;
                    double x=east+velocity.x*t,z=north+velocity.z*t;
                    open=ground(x,z,out float floor) && y>=floor+.14f*Min(1,4*u*(1-u)) && (i==n || !rock(x,z,.42f));
                }
                if(open) return true;
            }
            return false;
        }
    }

    public sealed partial class FaunaField
    {
        // Metres that a band keeps between itself and true cliff, and how steep
        // ground must be before it feels safe.
        const float Haven=.766f; // Cosine of 40 degrees
        const float Slim=.6f; // It passes closer to rock than a grazer does
        const float LedgeUp=.574f; // Cosine of 55 degrees, the steepest it stands on

        // What one climber intends between two holds.
        struct Climb
        {
            public uint id;
            public double east,north; // The hold it is going to
            public float ground,due,pause,fright,still,look;
            public float heed; // Seconds since a companion called
            public Vector2 outward; // Away from the rock behind it
            public bool going,leap,safe;
            public byte flight; // To its cliff, up it, then to the brow
            public int next,balks,station;
        }
        readonly Climb[] climbs=new Climb[Capacity];

        // The holds that the head of a file used, so that the rest use the same.
        sealed class Line
        {
            public const int Length=16;
            public uint herd;
            public int count;
            public float used;
            public readonly double[] east=new double[Length],north=new double[Length];
            public readonly float[] ground=new float[Length],left=new float[Length];
            public readonly bool[] leap=new bool[Length];
        }
        readonly Line[] lines={new(),new(),new(),new()};
        readonly Bound.Ground floor=TryFloor;
        readonly Bound.Rock rock=OverlapsRock;
        float climbClock;
        int climbSearches;

        // Ground that a climber can stand on: steep, a little broken, and dry.
        internal static bool Ledge(double x,double z,out float y,out Vector3 slope)
        {
            slope=Vector3.up;
            const float span=.42f;
            if(!TryFloor(x,z,out y) || y+OpenOcean.Draft<Waterline(x,z)+.22f ||
                !TryFloor(x-span,z,out float left) || !TryFloor(x+span,z,out float right) ||
                !TryFloor(x,z-span,out float back) || !TryFloor(x,z+span,out float front)) return false;
            slope=new Vector3(left-right,2*span,back-front).normalized;
            return slope.y>LedgeUp && Abs(left+right-2*y)<.45f && Abs(front+back-2*y)<.45f;
        }

        Line Follow(uint herd)
        {
            Line oldest=lines[0];
            foreach(var line in lines)
            {
                if(line.herd==herd) { line.used=climbClock; return line; }
                if(line.used<oldest.used) oldest=line;
            }
            oldest.herd=herd;
            oldest.count=0;
            oldest.used=climbClock;
            return oldest;
        }

        static void Do(ref FaunaContact p,FaunaAct act,float dt)
        {
            if(p.Act!=act) (p.Act,p.ActAge)=(act,0);
            else p.ActAge+=dt;
        }

        // Take off for a place, if the place, the arc and the limits allow it.
        bool Spring(ref Animal a,double east,double north)
        {
            ref var p=ref a.pose;
            if(!Ledge(east,north,out float land,out _) || Blocked(east,north,land,Slim*p.Scale,float.MaxValue) || Occupied(east,north,p.Id,1.1f) ||
                !Bound.Find(Orbit.GravityAt(a.ground),p.East,p.North,a.ground,east,north,land,floor,rock,out var velocity,out float span) ||
                World==0 && !ClearRun(p.East,p.North,To(in p,east,north),Slim*p.Scale,a.ground)) return false;
            a.hop=new Hop {velocity=velocity,east=east,north=north,span=span,gather=Bound.Gather};
            return true;
        }

        // From the gather to the last give of the knees, the arc owns the body.
        partial void Leap(int index,float dt,ref bool aloft)
        {
            ref var a=ref animals[index];
            ref var hop=ref a.hop;
            if(hop.span<=0) return;
            ref var p=ref a.pose;
            aloft=true;
            p.TurnRate=0;
            a.trail.Clear();
            if(hop.gather>0)
            {
                p.Speed=0;
                hop.gather-=dt;
                p.Air.z=.15f*SmoothStep(0,1,1-hop.gather/Bound.Gather);
                if(hop.gather>0) return;
                // Look again. Someone may have landed there meanwhile, and the
                // ship may have come. Then it stands up as if it had thought better of it.
                double east=hop.east,north=hop.north;
                if(p.Alert!=Vector2.zero && Vector2.Dot(new((float)(east-p.East),(float)(north-p.North)),p.Alert)<0 || !Spring(ref a,east,north))
                {
                    hop=default;
                    p.Air=default;
                    aloft=false;
                    return;
                }
                hop.gather=0;
                hop.age=0;
            }
            float gravity=Orbit.GravityAt(a.ground);
            if(hop.age<hop.span)
            {
                float step=Min(dt,hop.span-hop.age);
                hop.age+=step;
                p.East+=hop.velocity.x*step;
                p.North+=hop.velocity.z*step;
                a.ground+=(hop.velocity.y-.5f*gravity*step)*step;
                hop.velocity.y-=gravity*step;
                float across=new Vector2(hop.velocity.x,hop.velocity.z).magnitude, left=hop.span-hop.age;
                p.Speed=across;
                p.Travel=Vector2.up;
                p.Leap=Min(1,Min(hop.age/.16f,.12f+left/.16f));
                p.Air.w=Atan2(hop.velocity.y,Max(.3f,across))*Rad2Deg;
                p.Air.z=MoveTowards(p.Air.z,0,dt*1.2f);
                if(Ledge(hop.east,hop.north,out float land,out var up)) a.slope=Vector3.Slerp(a.slope,up,Clamp01(step/Max(step,left)));
                if(left>1e-4f) return;
                // Down. What is left of the fall goes into the legs, fore feet first.
                (p.East,p.North,a.ground)=(hop.east,hop.north,land);
                hop.age=hop.span+dt*.01f;
                return;
            }
            float spent=(hop.age-hop.span)/Bound.Absorb;
            hop.age+=dt;
            p.Speed=0;
            p.Leap=MoveTowards(p.Leap,0,dt*9);
            p.Air.w=MoveTowards(p.Air.w,0,dt*260);
            float sink=Min(Bound.Deepest*.9f,.045f+.085f*Abs(hop.velocity.y));
            p.Air.z=sink*Sin(PI*Sqrt(Clamp01(spent)));
            if(spent<1) return;
            hop=default;
            p.Leap=0;
            p.Air=default;
        }

        // The next hold in the direction it wants, 1 to 7 m ahead. A flat place
        // on steep ground is worth more than a yard gained.
        bool NextHold(ref Animal a,ref Climb c,Vector2 want,float reach,float rise,float calm,uint salt)
        {
            if(climbSearches>=2) return false;
            climbSearches++;
            ref var p=ref a.pose;
            float best=0, far=want.magnitude, gravity=Orbit.GravityAt(a.ground);
            var ahead=far>.01f?want/far:p.Direction;
            float limit=Bound.Across(gravity);
            bool found=false;
            uint rng=unchecked(p.Id*747796405u+salt*2891336453u)|1;
            float edge=rise>0?1.3f:.5f;
            // Far ones first. What cannot beat the best so far is not looked at closely.
            for(int ring=4;ring>=0;ring--)
            {
                float distance=Min(reach,Min(limit,1.3f*Pow(1.52f,ring)+.5f*Sample(ref rng)));
                for(int k=-3;k<=3;k++)
                {
                    float angle=(k+.6f*(Sample(ref rng)-.5f))*.36f;
                    var way=ahead*Cos(angle)+Across(ahead)*Sin(angle);
                    var step=way*distance;
                    if(p.Alert!=Vector2.zero && Vector2.Dot(way,p.Alert)<-.25f) continue;
                    double x=p.East+step.x,z=p.North+step.y;
                    if(!TryFloor(x,z,out float y)) continue;
                    float gain=far>.01f?Min(far,Vector2.Dot(step,ahead))/reach:.3f, luck=.12f*Sample(ref rng)+.05f;
                    float known=(1-calm)*1.6f*gain+rise*(y-a.ground)/3+luck;
                    if(known+calm+edge<=best || !Ledge(x,z,out y,out var up)) continue;
                    // Flat, but with the drop beside it. Open flats get no praise.
                    float flat=InverseLerp(LedgeUp,.97f,up.y), brink=Brink(x,z,y);
                    float score=known+calm*flat*(.3f+.7f*brink)+edge*brink;
                    if(score<=best || Blocked(x,z,y,Slim*p.Scale,float.MaxValue) || Occupied(x,z,p.Id,1.35f)) continue;
                    bool walk=Walkable(p.East,p.North,a.ground,step,distance);
                    // It bounds where it must, and now and then because it can.
                    bool fly=!walk || distance>1.6f && Abs(y-a.ground)>.28f*distance && Sample(ref rng)<(rise>1?.9f:.62f);
                    if(fly && !Bound.Find(gravity,p.East,p.North,a.ground,x,z,y,floor,rock,out _,out _))
                    {
                        if(!walk) continue;
                        fly=false;
                    }
                    best=score;
                    found=true;
                    (c.east,c.north,c.ground,c.leap)=(x,z,y,fly);
                }
            }
            if(!found) return false;
            c.going=true;
            c.balks=0;
            c.due=climbClock+9;
            c.still=0;
            return true;
        }

        // How far the ground falls or rises within a few steps, from 0 to 1.
        static float Brink(double x,double z,float y)
        {
            float most=0;
            for(int i=0;i<4;i++)
            {
                var way=Bearing(i*Tau/4+.4f)*3.4f;
                if(TryFloor(x+way.x,z+way.y,out float near)) most=Max(most,Abs(near-y)/3.4f);
            }
            return InverseLerp(.35f,1.1f,most);
        }

        static bool Walkable(double x,double z,float y,Vector2 step,float distance)
        {
            int n=CeilToInt(distance/.6f);
            float gap=0;
            for(int i=1;i<n;i++)
            {
                double u=x+step.x*i/n,v=z+step.y*i/n;
                bool foot=Ledge(u,v,out float here,out _) && Abs(here-y)<1.45f*distance/n+.25f && !OverlapsRock(u,v,1.12f);
                gap=foot?0:gap+distance/n;
                if(gap>1.2f) return false;
                if(foot) y=here;
            }
            return gap==0;
        }

        // The way to steeper and higher ground, found by feeling around.
        Vector2 Uphill(double x,double z,float y,float reach)
        {
            Vector2 sum=default;
            for(int i=0;i<8;i++)
            {
                var way=Bearing(i*Tau/8);
                for(float d=reach*.4f;d<=reach;d+=reach*.6f)
                    if(TryFloor(x+way.x*d,z+way.y*d,out float there)) sum+=way*((there-y)/d);
            }
            return sum.normalized;
        }

        partial void DecideClimber(int index,float dt,ref bool decided)
        {
            decided=true;
            if(index==0 || climbs[0].id==0) climbSearches=0;
            ref var a=ref animals[index];
            ref var p=ref a.pose;
            ref var state=ref a.member;
            ref var c=ref climbs[index];
            if(c.id!=p.Id) c=new Climb {id=p.Id,station=-1,pause=2*Herd.Vigilance(p.Id^0x51u)};
            climbClock=(float)(LifeClock.Now%100000);
            state.Goal=state.Facing=Vector2.zero;
            state.Pace=0;
            state.Feeding=state.Running=state.Watching=state.Regrouping=false;
            a.food=false;
            p.Running=p.Regrouping=false;
            if(a.hop.span>0) { Attend(ref p,0,0,dt); return; }

            bool planned=LifeScript.Where(p.Herd,LifeClock.Now,out var plan);
            var home=new Vector2((float)(a.homeX-p.East),(float)(a.homeZ-p.North));
            if(!planned) Improvise(in a,ref plan);

            // Fear first. Anyone who sees it warns the rest.
            var alert=p.Alert;
            bool warned=false;
            for(int i=First(index);i>=0 && alert==Vector2.zero;i=Next(i))
            {
                float d=To(in p,animals[i].pose.East,animals[i].pose.North).magnitude;
                if(i==index || animals[i].pose.Alert==Vector2.zero || d>=Earshot) continue;
                // The call takes a while to get there, and it a moment to be believed.
                warned=true;
                if(c.heed>=d/Carry+.3f+.5f*(1-state.vigilance)) alert=animals[i].pose.Alert;
            }
            c.heed=warned || alert!=Vector2.zero?c.heed+dt:0;
            if(alert!=Vector2.zero && c.fright<=0) (c.look,c.flight,c.safe,c.going)=(0,0,false,false);
            if(alert!=Vector2.zero) c.fright=p.Alert!=Vector2.zero?7:Max(c.fright,5);
            else c.fright=Max(0,c.fright-dt*(c.safe?1:.22f)); // It does not calm down on the way
            if(c.fright>0) { Flee(ref a,ref c,home,alert,index,dt); return; }

            if(planned && plan.Station==LifeStation.Feed && !plan.Moving && a.slope.y>.92f)
            {
                // On an alpine lawn it is a grazer like any other.
                c.going=false;
                decided=false;
                return;
            }
            bool salt=plan.Station==LifeStation.Salt;
            // One stays above and watches while the others are down.
            bool lookout=p.Sentinel;
            if(!lookout || !salt)
            {
                var to=new Vector2((float)(plan.East-p.East),(float)(plan.North-p.North));
                float room=salt?5:3+1.7f*Sqrt(Max(1,p.FamilySize));
                if(plan.Moving || to.sqrMagnitude>(room+4)*(room+4) || c.going && c.station!=plan.Site)
                {
                    Travel(ref a,ref c,to,index,salt || plan.Speed>1.8f,dt);
                    return;
                }
                if(c.station!=plan.Site)
                {
                    // Its own place at the station, by the same roll for everyone.
                    c.station=plan.Site;
                    c.going=NextHold(ref a,ref c,to+Bearing(Herd.Vigilance(p.Id^plan.Site)*Tau)*room*.8f,7,0,.7f,plan.Site) && c.going;
                    c.next=Follow(p.Herd).count;
                }
            }
            if(c.going) { Go(ref a,ref c,1.05f,false,dt); return; }
            Linger(ref a,ref c,in plan,lookout,index,dt);
        }

        void Attend(ref FaunaContact p,float watch,float alarm,float dt)
        {
            p.Watching=watch>.5f;
            p.Alarm=MoveTowards(p.Alarm,alarm,dt*(alarm>p.Alarm?4:.7f));
            p.Vigilance=MoveTowards(p.Vigilance,watch,dt*(watch>p.Vigilance?4.2f:1.42f));
        }

        // Without a script it keeps to the ledges round its home, and changes
        // them by the clock.
        void Improvise(in Animal a,ref HerdPlan plan)
        {
            const double shift=170;
            double now=LifeClock.Now+shift*Herd.Vigilance(a.pose.Herd);
            uint turn=(uint)(now/shift);
            float roll=Herd.Vigilance(a.pose.Herd^turn*2654435761u);
            var way=Bearing(roll*Tau)*(8+16*Herd.Vigilance(turn^a.pose.Herd*31));
            plan.Herd=a.pose.Herd;
            plan.East=a.homeX+way.x;
            plan.North=a.homeZ+way.y;
            plan.Site=(ushort)(1+turn%60000);
            plan.Season=LifeClock.Season(a.pose.Herd,LifeClock.Now,out plan.Through);
            plan.Station=(turn%3) switch {0=>LifeStation.Lookout,1=>LifeStation.Bed,_=>LifeStation.Display};
            plan.ActAge=(float)(now%shift);
        }

        // Up, always, to ground that a runner cannot use. There it turns and looks down.
        void Flee(ref Animal a,ref Climb c,Vector2 home,Vector2 alert,int index,float dt)
        {
            ref var p=ref a.pose;
            ref var state=ref a.member;
            Attend(ref p,1,alert!=Vector2.zero?1:.4f,dt);
            Herd.Settle(ref state,false,true,dt);
            p.Rest=state.Rest;
            Do(ref p,FaunaAct.Watch,dt);
            if(p.Rest>.02f) return;
            // Once it feels safe it stays, unless the danger itself comes close.
            c.safe=p.Alert==Vector2.zero && (c.safe || !c.going && (a.slope.y<Haven || Steep(p.East,p.North,a.ground,3)>.84f));
            if(!c.safe)
            {
                if(c.going && climbClock<c.due) { Go(ref a,ref c,c.flight==3?2.4f:3.4f,true,dt); return; }
                if((c.look-=dt)<=0 && climbSearches<2)
                {
                    c.look=.15f;
                    var brow=Edge(p.East,p.North);
                    // A rising shelf can lead away from the drop long before it levels out.
                    if(c.flight==2 && brow.sqrMagnitude>4*4 &&
                        TryFloor(p.East+brow.x,p.North+brow.y,out float lip) && lip<a.ground) c.flight=3;
                    // From the open it makes for the cliff it came down from.
                    if(c.flight<2) (c.flight,home)=((byte)(brow!=Vector2.zero || home.sqrMagnitude<9?2:1),Cliffward(in p,home));
                    float from=a.ground;
                    // With the danger at its heels it goes wherever there is a hold away from it.
                    if(p.Alert!=Vector2.zero && a.menace>0 && To(in p,a.menaceEast,a.menaceNorth).sqrMagnitude<14*14 &&
                        NextHold(ref a,ref c,p.Alert*9,7,.25f,0,(uint)(climbClock*3))) { Go(ref a,ref c,3.6f,true,dt); return; }
                    var way=c.flight switch {1=>home,2=>Uphill(p.East,p.North,a.ground,9)*8+alert*2,_=>brow};
                    bool found=NextHold(ref a,ref c,way,c.flight==3?Clamp(brow.magnitude,1.4f,6):7,c.flight==2?1.3f:.05f,0,(uint)(climbClock*3));
                    // On top there is no more up. It turns back to the brow and looks over.
                    if(c.flight==2 && (!found || c.ground<from+.35f)) (c.flight,c.going)=(3,false);
                    else if(c.flight==3 && brow==Vector2.zero) { if(home.sqrMagnitude<16) c.safe=true; else c.flight=1; }
                    if(c.going) { Go(ref a,ref c,3.4f,true,dt); return; }
                }
            }
            c.going=false;
            c.station=-1;
            if(c.safe && (c.look-=dt)<=0) (c.look,c.outward)=(1,-Uphill(p.East,p.North,a.ground,5));
            var danger=alert!=Vector2.zero?-alert:c.outward;
            state.Facing=danger;
            state.Watching=true;
            p.Attention=MoveTowards(p.Attention,Vector2.Dot(Across(p.Direction),danger),dt*4);
        }

        // The nearest cliff that the atlas knows, or the place where it was first seen.
        static Vector2 Cliffward(in FaunaContact p,Vector2 home)
        {
            Span<LifeSite> cliffs=stackalloc LifeSite[24];
            uint deme=LifeAtlas.DemeAt(p.East,p.North);
            int n=LifeAtlas.Ready(deme)?LifeAtlas.Cliffs(deme,cliffs):0;
            float near=float.MaxValue;
            for(int i=0;i<n;i++)
            {
                var to=new Vector2((float)(cliffs[i].East-p.East),(float)(cliffs[i].North-p.North));
                if(to.sqrMagnitude<near) (near,home)=(to.sqrMagnitude,to);
            }
            return home;
        }

        // Towards the nearest ground over 40 degrees, as far as it can see on a crest.
        static Vector2 Edge(double x,double z)
        {
            for(float d=2;d<19;d+=2)
            for(int i=0;i<12;i++)
            {
                var way=Bearing(i*Tau/12+d)*d;
                if(!TryFloor(x+way.x,z+way.y,out float y)) continue;
                if(TryFloor(x+way.x+.6f,z+way.y,out float e) && TryFloor(x+way.x,z+way.y+.6f,out float n) &&
                    new Vector2(e-y,n-y).sqrMagnitude>.6f*.6f*.71f) return way;
            }
            return Vector2.zero;
        }

        // The steepest rise or fall to be found round a place, as a slope.
        static float Steep(double x,double z,float y,float reach)
        {
            float most=0;
            for(int i=0;i<6;i++)
            {
                var way=Bearing(i*Tau/6)*reach;
                if(TryFloor(x+way.x,z+way.y,out float there)) most=Max(most,Abs(there-y)/reach);
            }
            return most;
        }

        // In file, over the holds that the first one chose, a few seconds apart.
        void Travel(ref Animal a,ref Climb c,Vector2 to,int index,bool brisk,float dt)
        {
            ref var p=ref a.pose;
            ref var state=ref a.member;
            Attend(ref p,0,0,dt);
            Herd.Settle(ref state,false,false,dt);
            p.Rest=state.Rest;
            if(p.Rest>.02f) return;
            if(c.going) { Go(ref a,ref c,brisk?2.6f:1.25f,false,dt); return; }
            Do(ref p,FaunaAct.Stand,dt);
            c.pause-=dt;
            var line=Follow(p.Herd);
            bool leads=true;
            for(int i=0;i<Count && leads;i++)
            {
                ref var other=ref animals[i].pose;
                if(other.Herd==p.Herd && other.Rank<p.Rank && !other.Sentinel) leads=false;
            }
            if(leads)
            {
                if(c.pause>0 || !NextHold(ref a,ref c,to,7,.1f,.35f,(uint)line.count)) return;
                int slot=line.count++%Line.Length;
                (line.east[slot],line.north[slot],line.ground[slot],line.leap[slot],line.left[slot])=(c.east,c.north,c.ground,c.leap,climbClock);
                c.pause=.5f+1.1f*Herd.Vigilance(p.Id^(uint)line.count);
                return;
            }
            // Join the file at the hold nearest to it, never at one long forgotten.
            if(c.next<line.count-Line.Length+1 || c.next>line.count || c.station!=-2)
            {
                float near=float.MaxValue;
                c.next=line.count;
                for(int k=Max(0,line.count-Line.Length+1);k<line.count;k++)
                {
                    float d=DistanceSq(line.east[k%Line.Length]-p.East,line.north[k%Line.Length]-p.North);
                    if(d<near) (near,c.next)=(d,k);
                }
                c.station=-2;
            }
            if(c.next>=line.count) return;
            int at=c.next%Line.Length;
            float gap=2+2*Herd.Vigilance(p.Id^(uint)c.next);
            float since=climbClock-line.left[at];
            if(since<gap && since>=0 || Occupied(line.east[at],line.north[at],p.Id,1.2f)) return;
            var step=new Vector2((float)(line.east[at]-p.East),(float)(line.north[at]-p.North));
            float far=step.magnitude;
            bool walk=Walkable(p.East,p.North,a.ground,step,far);
            bool reach=far<=Bound.Across(Orbit.GravityAt(a.ground));
            if(!walk && !reach)
            {
                // Too far from the file. Find a way of its own towards it.
                NextHold(ref a,ref c,step,7,0,.2f,(uint)c.next);
                return;
            }
            (c.east,c.north,c.ground,c.leap)=(line.east[at],line.north[at],line.ground[at],reach && (line.leap[at] || !walk));
            c.going=true;
            c.balks=0;
            c.due=climbClock+9;
            line.left[at]=climbClock;
            c.next++;
        }

        // Walk or leap to the hold it chose.
        void Go(ref Animal a,ref Climb c,float pace,bool afraid,float dt)
        {
            ref var p=ref a.pose;
            ref var state=ref a.member;
            var to=new Vector2((float)(c.east-p.East),(float)(c.north-p.North));
            if(to.sqrMagnitude<.30f*.30f || climbClock>c.due || climbClock<c.due-20)
            {
                c.going=false;
                c.pause=Max(c.pause,.25f);
                return;
            }
            var way=to.normalized;
            if(!c.leap)
            {
                Do(ref p,FaunaAct.Walk,dt);
                state.Goal=to;
                state.Pace=pace*p.PaceFactor;
                c.still=p.Speed<.05f?c.still+dt:0;
                if(c.still<2.2f) return;
                // Something is in the way that it did not see from there. Over it, or elsewhere.
                c.still=0;
                c.leap=true;
                c.pause=0;
                return;
            }
            state.Facing=way;
            bool planted=p.Speed<.05f && Vector2.Dot(p.Direction,way)>.985f && Abs(p.TurnRate)<.25f;
            c.pause-=dt;
            if(!planted || c.pause>0 && !afraid) { Do(ref p,p.Act==FaunaAct.Call && p.ActAge<.7f?FaunaAct.Call:FaunaAct.Stand,dt); return; }
            // The smallest calls across, makes to go and thinks again, twice.
            if(p.Age==FaunaAge.Juvenile && !afraid && c.balks<2)
            {
                c.balks++;
                Do(ref p,FaunaAct.Call,dt);
                p.Air.z=.14f;
                c.pause=1.1f+.5f*Herd.Vigilance(p.Id^(uint)c.balks);
                c.due=climbClock+9;
                return;
            }
            if(Spring(ref a,c.east,c.north)) c.pause=.2f;
            else c.going=false;
        }

        // At a station: stand and look, lie on a ledge facing out, or settle who
        // is the stronger ram.
        void Linger(ref Animal a,ref Climb c,in HerdPlan plan,bool lookout,int index,float dt)
        {
            ref var p=ref a.pose;
            ref var state=ref a.member;
            p.Air.z=MoveTowards(p.Air.z,0,dt*.5f);
            if(plan.Season==LifeSeason.Rut && plan.Station!=LifeStation.Salt && p.Male && p.Age==FaunaAge.Adult && Contest(ref a,ref c,index,dt)) return;
            float roll=Herd.Vigilance(p.Id^plan.Site*977u);
            bool bed=plan.Station==LifeStation.Bed && !lookout && a.slope.y>.80f;
            // Salt makes it nervous: a few licks, then a long look.
            bool look=lookout || plan.Station==LifeStation.Lookout && roll<.4f || plan.Station==LifeStation.Salt && (climbClock+9*roll)%7<3.4f;
            if((c.look-=dt)<=0) (c.look,c.outward)=(2+2*roll,-Uphill(p.East,p.North,a.ground,3.5f));
            var out_=c.outward;
            // It lies down facing out. Standing on a steep place it turns along the
            // slope, level from head to tail, and looks out sideways.
            if(!bed && a.slope.y<.90f) out_=Across(out_)*(roll<.5f?1:-1);
            state.Facing=out_;
            bool faced=p.Speed<.001f && Abs(state.Turn)<.001f && Vector2.Dot(p.Direction,out_)>.95f;
            Herd.Settle(ref state,bed && faced && climbClock%2000>roll,false,dt);
            if(state.Rest>0) state.Facing=Vector2.zero;
            p.Rest=state.Rest;
            Attend(ref p,look?1:0,0,dt);
            Do(ref p,bed?FaunaAct.Lie:look?FaunaAct.Watch:plan.Station==LifeStation.Salt?FaunaAct.Lick:FaunaAct.Stand,dt);
            p.Attention=MoveTowards(p.Attention,!bed && a.slope.y<.90f?.8f*Vector2.Dot(Across(p.Direction),c.outward):.6f*Sin(climbClock*.23f+roll*9)*Rise01(Sin(climbClock*.11f+roll*5)),dt);
        }

        static float Rise01(float x) => SmoothStep(0,1,x*3);

        // Two rams on one ledge. The younger walks up to the elder, they face, rise
        // together and drop horn on horn. Both read the same clock, so the blow
        // lands for both.
        bool Contest(ref Animal a,ref Climb c,int index,float dt)
        {
            ref var p=ref a.pose;
            ref var state=ref a.member;
            int rival=-1;
            float near=40*40;
            for(int i=0;i<Count;i++)
            {
                ref var other=ref animals[i].pose;
                if(i==index || other.Herd!=p.Herd || !other.Male || other.Age!=FaunaAge.Adult || other.Sentinel) continue;
                float d=DistanceSq(other.East-p.East,other.North-p.North);
                if(d<near) (near,rival)=(d,i);
            }
            if(rival<0) return false;
            ref var foe=ref animals[rival];
            // Half a minute of blows, then a long truce.
            float t=(climbClock+90*Herd.Vigilance(p.Id^foe.pose.Id))%90;
            if(t>66) return false;
            Herd.Settle(ref state,false,false,dt);
            p.Rest=state.Rest;
            if(p.Rest>.02f) return true;
            Attend(ref p,0,.25f,dt);
            var to=new Vector2((float)(foe.pose.East-p.East),(float)(foe.pose.North-p.North));
            float gap=to.magnitude, reach=.5f*Locked(p.Scale+foe.pose.Scale);
            state.Facing=to;
            bool level=Abs(foe.ground-a.ground)<.55f;
            if(gap>reach+.9f || !level)
            {
                Do(ref p,FaunaAct.Display,dt);
                if((c.pause-=dt)>0) return true;
                if(p.Rank<foe.pose.Rank)
                {
                    // The elder picks the shelf, a level one, and waits on it.
                    c.pause=5;
                    if(a.slope.y<.84f && t<22) NextHold(ref a,ref c,default,6,0,1,(uint)(climbClock*2));
                    return true;
                }
                if(foe.hop.span>0) return true;
                c.pause=1.2f;
                if(gap>7) return NextHold(ref a,ref c,to,6,0,.2f,(uint)climbClock) || true;
                // A stand on the same shelf, at the length of two necks.
                float best=float.MaxValue;
                for(int k=0;k<12;k++)
                {
                    var side=Bearing(k*Tau/12)*reach;
                    double x=foe.pose.East+side.x,z=foe.pose.North+side.y;
                    if(!Ledge(x,z,out float y,out _) || Abs(y-foe.ground)>.4f || Blocked(x,z,y,Slim*p.Scale,float.MaxValue)) continue;
                    float d=DistanceSq(x-p.East,z-p.North);
                    if(d>=best) continue;
                    best=d;
                    (c.east,c.north,c.ground)=(x,z,y);
                }
                if(best==float.MaxValue) return true;
                var step=new Vector2((float)(c.east-p.East),(float)(c.north-p.North));
                (c.going,c.leap,c.due,c.still,c.balks)=(true,!Walkable(p.East,p.North,a.ground,step,step.magnitude),climbClock+9,0,2);
                return true;
            }
            float beat=climbClock%7.5f, wish=gap-(beat<1.4f?reach+.45f:reach);
            bool square=Abs(gap-reach)<.17f && Vector2.Dot(p.Direction,to/gap)>.97f;
            if(beat<4.6f || p.Act is not (FaunaAct.Rear or FaunaAct.Clash) && (!square || beat>5))
            {
                Do(ref p,beat<4.6f && beat>2.6f?FaunaAct.Display:FaunaAct.Stand,dt);
                // Back off after a blow, then close again.
                if(Abs(wish)>.07f) { state.Goal=to/gap*wish*.6f; state.Pace=.8f; }
                return true;
            }
            float strike=beat-4.6f, hang=FaunaBuild.Rise+.18f;
            p.Act=strike<hang?FaunaAct.Rear:FaunaAct.Clash;
            p.ActAge=strike<hang?strike:strike-hang;
            return true;
        }
        // Between the bodies of two rams at the moment the horns meet.
        static float Locked(float scales) => 1.52f*scales;
    }
}
