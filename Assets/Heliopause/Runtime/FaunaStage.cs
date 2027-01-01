using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Herds within sight. Far ones follow the script to the letter and wear shared
    // poses. Close ones act for themselves and keep the script as their home. A
    // herd changes from one to the other as a whole, in one frame, and each animal
    // carries on from where it was drawn.
    public sealed partial class FaunaField
    {
        public const int Capacity=48;
        const float Range=400;                 // An acting animal beyond this is let go
        const float ActAt=320,LetGo=380;         // A herd begins and stops to act
        const float ActShy=140,LetGoShy=185;   // The same for the small ones of the wood
        const float View=1200,Ceiling=900;     // Herds are drawn from below this height
        const float SurveyMs=.25f,ArriveMs=250; // For each frame, and once while a scene loads
        internal const float LandingSurveyMs=3;
        const int FarLimit=FaunaRig.Crowd,Troupes=40;
        // Slowest walk back to the script after a fright or a handover.
        const float Amends=.45f;

        sealed class Troupe
        {
            public HerdHome home;
            public HerdPlan plan;
            public bool acts,shown,known;
            public bool hidden; // Came to light close by. Stays out of sight until nobody looks
            public int living,epoch;
            public float distance,check,fright,barred;
            public float slip; // Seconds the herd runs ahead of the script. Negative when it is late
            public Vector2 flight;
            // By seat.
            public readonly FaunaContact[] figure=new FaunaContact[FaunaPopulation.MaxFamily];
            public readonly bool[] alive=new bool[FaunaPopulation.MaxFamily],firm=new bool[FaunaPopulation.MaxFamily];
            public readonly double[] east=new double[FaunaPopulation.MaxFamily],north=new double[FaunaPopulation.MaxFamily];
            public readonly double[] soilEast=new double[FaunaPopulation.MaxFamily],soilNorth=new double[FaunaPopulation.MaxFamily];
            public readonly Vector2[] shift=new Vector2[FaunaPopulation.MaxFamily],pace=new Vector2[FaunaPopulation.MaxFamily],grade=new Vector2[FaunaPopulation.MaxFamily],
                nudge=new Vector2[FaunaPopulation.MaxFamily]; // Out of the rock that the script cannot know about
            public readonly float[] soil=new float[FaunaPopulation.MaxFamily],heading=new float[FaunaPopulation.MaxFamily],phase=new float[FaunaPopulation.MaxFamily];
            public readonly FaunaAct[] act=new FaunaAct[FaunaPopulation.MaxFamily];
            public readonly int[] trod=new int[FaunaPopulation.MaxFamily]; // The beat of the last look at its ground
            public uint Key => home.key;
            public bool Shy => home.species==FaunaKinds.Ferndiver;
            public void Open(HerdHome h)
            {
                home=h;
                acts=shown=known=hidden=false;
                living=0;
                epoch=-1;
                check=fright=slip=barred=0;
                Array.Clear(alive,0,alive.Length);
                Array.Clear(firm,0,firm.Length);
                Array.Clear(shift,0,shift.Length);
                Array.Clear(nudge,0,nudge.Length);
            }
        }

        readonly List<Troupe> troupes=new(Troupes);
        readonly Stack<Troupe> idle=new(Troupes);
        int beat,survey;
        double staged=double.NaN;
        // Seat: put the herds down in mid-act. Settling: the country is still being
        // read, and herds may yet come to light close by.
        bool seat,settling,arriving=true;

        Troupe Find(uint herd)
        {
            foreach(var b in troupes) if(b.Key==herd) return b;
            return null;
        }

        void Unstage()
        {
            Distant=0;
            foreach(var b in troupes) if(idle.Count<Troupes) idle.Push(b);
            troupes.Clear();
            staged=double.NaN;
            seat=settling=true;
            survey=0;
        }

        float Away(double e,double n) => Sqrt(DistanceSq(e-eyeX,n-eyeZ));

        partial void Cast(ref bool closed); // A check can bring animals of its own

        // Everything that decides who is on stage. The herds that act belong to
        // whoever simulates them, so a guest never gets here.
        void Stage(float dt)
        {
            double now=LifeClock.Now;
            bool closed=false;
            Cast(ref closed);
            if(closed) return;
            // After a landing, a loaded journey or a jump of the clock, take the
            // herds up in the middle of whatever they are doing.
            if(!(Math.Abs(now-staged)<=5)) seat=true;
            staged=now;
            for(int i=Count-1;i>=0;i--)
            {
                ref var a=ref animals[i];
                if(!a.placed) { if(seat) Remove(i); continue; }
                if(Away(a.pose.East,a.pose.North)>Range || Fallen(in a.pose)) Remove(i);
                else
                {
                    FaunaPopulation.Grow(ref a.pose,now);
                    Exposure(i,dt);
                }
            }
            if(!HasHerds(World)) return;
            if(seat)
            {
                foreach(var b in troupes) { Array.Clear(b.shift,0,b.shift.Length); Array.Clear(b.firm,0,b.firm.Length); b.fright=b.slip=0; b.acts=b.known=b.hidden=false; }
                for(int i=0;i<9;i++) Scout(i);
                foreach(var b in troupes) if(b.distance<Range) Census(b,now);
            }
            foreach(var b in troupes) if(b.acts) Conduct(b,now,dt);
            // The nearest whole herds first.
            Troupe next=null;
            foreach(var b in troupes)
                if(Waits(b) && (next==null || b.distance<next.distance)) next=b;
            while(next!=null)
            {
                if(Count+next.living>Capacity && !Yield(next) || !Enter(next,now,seat) || !seat) break;
                var last=next;
                next=null;
                foreach(var b in troupes)
                    if(b!=last && Waits(b) && (next==null || b.distance<next.distance)) next=b;
            }
            if(troupes.Count>0) seat=false;
            if((beat&63)==0) LifeLedger.Expire();
        }

        static bool Waits(Troupe b) => !b.acts && b.known && !b.hidden && b.living>0 && b.distance<(b.Shy?ActShy:ActAt);

        // Make room by letting the farthest herd go back to the script, if it is
        // well beyond this one and far enough away for shared poses.
        bool Yield(Troupe to)
        {
            while(Count+to.living>Capacity)
            {
                Troupe far=null;
                foreach(var b in troupes) if(b.acts && b.distance>Max(to.distance+60,170) && (far==null || b.distance>far.distance)) far=b;
                if(far==null) return false;
                Dismiss(far);
            }
            return true;
        }

        // Look for herds in one of the nine squares round the eye.
        void Scout(int index)
        {
            double now=LifeClock.Now;
            uint deme=LifeAtlas.DemeAt(eyeX+(index%3-1)*LifeAtlas.Breadth,eyeZ+(index/3-1)*LifeAtlas.Breadth);
            var herds=LifeAtlas.Herds(deme);
            for(int i=0;i<herds.Count;i++)
            {
                var h=herds[i];
                if(!LifeNiche.Embodied(h.species) || !LifeScript.Where(h,now,out var plan)) continue;
                float far=Away(plan.East,LifeLand.Nearest(plan.North,eyeZ)),limit=h.species==FaunaKinds.Ferndiver?LetGoShy+60:View;
                if(far>limit || Find(h.key)!=null) continue;
                if(troupes.Count==Troupes)
                {
                    int last=-1;
                    for(int j=0;j<Troupes;j++) if(!troupes[j].acts && troupes[j].distance>far && (last<0 || troupes[j].distance>troupes[last].distance)) last=j;
                    if(last<0) continue;
                    Leave(last);
                }
                var b=idle.Count>0?idle.Pop():new Troupe();
                b.Open(h);
                b.plan=plan;
                b.distance=far;
                b.hidden=!seat && !settling && far<(b.Shy?130:300);
                troupes.Add(b);
            }
        }

        void Leave(int index)
        {
            idle.Push(troupes[index]);
            troupes.RemoveAt(index);
        }

        // Read who is alive. A change waits while someone could see it happen.
        void Census(Troupe b,double now)
        {
            Span<FaunaPopulation.Life> lives=stackalloc FaunaPopulation.Life[FaunaPopulation.MaxFamily];
            int size=FaunaPopulation.Living(b.Key,b.home.species,now,lives);
            b.living=0;
            for(int s=0;s<b.home.seats;s++)
            {
                bool was=b.alive[s];
                b.alive[s]=lives[s].Lives;
                if(!lives[s].Lives) continue;
                b.living++;
                ref var p=ref b.figure[s];
                if(!was || p.Generation!=lives[s].Generation) b.firm[s]=false;
                p=new FaunaContact{Herd=b.Key,Species=b.home.species,Seat=(byte)s};
                FaunaPopulation.Profile(ref p,now,lives,size);
            }
            b.epoch=LifeLedger.Epoch;
            b.known=true;
        }

        // Follow every band by the script, and draw nothing yet. Runs for guests too.
        void Rove(float dt,bool followed)
        {
            double now=LifeClock.Now;
            beat++;
            Scout(survey=(survey+1)%9);
            if(settling && survey==0 && LifeAtlas.Settled(eyeX,eyeZ)) settling=false;
            int footing=5;
            float low=height-(float)Waterline(east,north);
            bool roar=low<260 && (velocity.sqrMagnitude>14*14 || game.Output>.25f);
            for(int i=troupes.Count-1;i>=0;i--)
            {
                var b=troupes[i];
                if(followed)
                {
                    int cast=0;
                    for(int j=0;j<Count;j++) if(animals[j].pose.Herd==b.Key) cast++;
                    b.acts=cast>0;
                }
                if(b.acts) { if(!followed) continue; b.distance=float.MaxValue; for(int j=0;j<Count;j++) if(animals[j].pose.Herd==b.Key) b.distance=Min(b.distance,Away(animals[j].pose.East,animals[j].pose.North)); continue; }
                if(!LifeScript.Where(b.home,now,out b.plan)) { Leave(i); continue; }
                b.distance=Away(b.plan.East,LifeLand.Nearest(b.plan.North,eyeZ));
                if(b.distance>(b.Shy?LetGoShy+80:View+60)) { Leave(i); continue; }
                b.check-=dt;
                if(!b.known || b.check<=0 && (!b.shown || b.distance>800) || b.epoch!=LifeLedger.Epoch)
                {
                    Census(b,now);
                    b.check=9+4*LifeHash.Unit(b.Key,301);
                }
                // A low pass sends the herd running across the flight path.
                if(roar && b.distance<330+4*Min(90,velocity.magnitude))
                {
                    var away=new Vector2((float)(b.plan.East-east),(float)(LifeLand.Nearest(b.plan.North,north)-north)).normalized;
                    var track=new Vector2(velocity.x,velocity.z).normalized;
                    var side=Across(track);
                    if(Vector2.Dot(side,away)<0) side=-side;
                    if(b.fright<=0) b.flight=(away+side).normalized;
                    b.fright=5+3*LifeHash.Unit(b.Key,302);
                }
                b.fright-=dt;
                for(int s=0;s<b.home.seats;s++)
                {
                    if(!b.alive[s]) continue;
                    // Ask the script fifteen times a second and glide between answers.
                    bool fresh=!b.firm[s];
                    if(fresh || (beat+s&3)==0)
                    {
                        float ahead=4*dt;
                        LifeScript.Stand(b.home,s,fresh?now:now+ahead,out double e,out double n,out float heading,out var act);
                        heading=Aired(b,act,fresh?heading:b.heading[s],heading);
                        n=LifeLand.Nearest(n,eyeZ);
                        ref var shift=ref b.shift[s];
                        if(b.fright>0) shift=Vector2.ClampMagnitude(shift+b.flight*(4.6f*(.8f+.4f*b.figure[s].Boldness)*ahead),60);
                        else shift=Vector2.MoveTowards(shift,b.nudge[s],(b.nudge[s]==default?Amends:2.4f*Amends)*ahead);
                        e+=shift.x;
                        n+=shift.y;
                        if(fresh || DistanceSq(e-b.east[s],n-b.north[s])>36)
                        {
                            (b.east[s],b.north[s],b.heading[s],b.pace[s])=(e,n,heading,default);
                            b.phase[s]=Tau*LifeHash.Unit(b.figure[s].Id,303);
                        }
                        else
                        {
                            var to=new Vector2((float)(e-b.east[s]),(float)(n-b.north[s]));
                            b.pace[s]=ahead>0?to/ahead:default;
                            float speed=b.pace[s].magnitude;
                            if(speed>.3f) heading=Atan2(to.x,to.y);
                            b.heading[s]=MoveTowardsAngle(b.heading[s]*Rad2Deg,heading*Rad2Deg,150*ahead)*Deg2Rad;
                        }
                        b.act[s]=act;
                        if(b.distance<ActAt+70) Dodge(b,s);
                    }
                    b.east[s]+=b.pace[s].x*dt;
                    b.north[s]+=b.pace[s].y*dt;
                    float stride=b.pace[s].magnitude;
                    b.phase[s]=(b.phase[s]+dt*stride*Tau/(b.figure[s].Scale*FaunaModels.Build(b.home.species).Stride))%Tau;
                    // The drawn ground costs several samples, so take it a few at a time.
                    // It changes under a standing animal too, as the eye comes closer.
                    if((fresh || beat-b.trod[s]>150 || DistanceSq(b.east[s]-b.soilEast[s],b.north[s]-b.soilNorth[s])>9) && footing>0)
                    {
                        footing--;
                        b.trod[s]=beat;
                        Tread(b.east[s],b.north[s],out b.soil[s],out b.grade[s]);
                        (b.soilEast[s],b.soilNorth[s])=(b.east[s],b.north[s]);
                        b.firm[s]=true;
                    }
                }
            }
        }

        // About to act: find each place that a rock or a trunk has taken, and drift
        // off it while the herd is still far away. On the way they go round the trees.
        void Dodge(Troupe b,int s)
        {
            float scale=Girth(in b.figure[s]);
            if(b.pace[s].sqrMagnitude>.04f)
            {
                // From the line that the script draws, or it would swing back into the trunk.
                var way=b.pace[s].normalized;
                double x=b.east[s]-b.shift[s].x,z=b.north[s]-b.shift[s].y;
                b.nudge[s]=default;
                float clear=1.75f*scale+.5f;
                for(float ahead=1;ahead<4;ahead+=2.4f)
                {
                    if(!flora || !flora.Stem(x+way.x*ahead,z+way.y*ahead,1.75f*scale,out double stemX,out double stemZ)) continue;
                    float aside=Vector2.Dot(Across(way),new Vector2((float)(stemX-x),(float)(stemZ-z)));
                    b.nudge[s]=Across(way)*(aside-(aside<0?-clear:clear));
                    return;
                }
                return;
            }
            bool wood=flora && flora.Stem(b.east[s],b.north[s],1.2f*scale,out _,out _),known=TryFloor(b.east[s],b.north[s],out float y);
            if(!wood && !(known && Blocked(b.east[s],b.north[s],y,scale))) return;
            for(int i=1;i<=12;i++)
            {
                var step=Bearing(i*2.399963f)*(.9f*Sqrt(i)*1.4f);
                double e=b.east[s]+step.x,n=b.north[s]+step.y;
                // Too far out for the walked ground there are only the trees to think of.
                if(known?!Holds(b.home.species,e,n,out y,out _) || Blocked(e,n,y,scale):flora.Stem(e,n,1.2f*scale,out _,out _)) continue;
                b.nudge[s]=b.shift[s]+step;
                return;
            }
        }

        // The surface that is drawn at a place: the walked triangles close by, and
        // the coarser rings of RegionalTerrain beyond them. A hoof must meet what the
        // eye sees, or a herd on a far slope would float.
        void Tread(double e,double n,out float y,out Vector2 grade)
        {
            float x=(float)(e-eyeX),z=(float)(n-eyeZ);
            if(x*x+z*z<350*350 && TryFloor(e,n,out y))
            {
                grade=TryFloor(e+1.5,n,out float a) && TryFloor(e,n+1.5,out float b)?new Vector2(a-y,b-y)/1.5f:default;
                return;
            }
            // Each axis of the grid has its own spacing, and its rows collapse onto
            // the next ring before that begins.
            static int Row(float reach,out float fold)
            {
                int step=reach<96?4:reach<256?8:reach<640?16:reach<1408?32:64;
                float edge=Max(96,48*step-128);
                fold=SmoothStep(0,1,InverseLerp(edge-8*step,edge-2*step,reach));
                return step;
            }
            int a0=Row(Abs(x),out float u),b0=Row(Abs(z),out float v);
            y=Ring(e,n,a0,b0,out grade);
            if(u>0) { y=Lerp(y,Ring(e,n,2*a0,b0,out var coarse),u); grade=Vector2.Lerp(grade,coarse,u); }
            if(v>0) { y=Lerp(y,Ring(e,n,a0,2*b0,out var coarse),v); grade=Vector2.Lerp(grade,coarse,v); }
            y-=(x*x+z*z)/(float)(2*LifeLand.Radius(World));
        }

        float Ring(double e,double n,int across,int along,out Vector2 grade)
        {
            double x=Math.Floor(e/across)*across,z=Math.Floor(n/along)*along;
            float u=(float)((e-x)/across),v=(float)((n-z)/along);
            float narrow=(float)Math.Cos(eyeX/LifeLand.Radius(World));
            float At(double px,double pz)
            {
                float dx=(float)(px-eyeX),dz=(float)(pz-eyeZ);
                // The grid leaves arc metres for true ones as it recedes.
                float arc=Lerp(narrow,1,SmoothStep(0,1,InverseLerp(380,3200,Sqrt(dx*dx+dz*dz))))/narrow;
                return IntactHeight(px,eyeZ+dz*arc,Max(0,(Max(Abs(dx),Abs(dz))-320)/78));
            }
            float right=At(x+across,z),top=At(x,z+along);
            if(u+v<=1)
            {
                float origin=At(x,z);
                grade=new Vector2((right-origin)/across,(top-origin)/along);
                return origin+u*(right-origin)+v*(top-origin);
            }
            float end=At(x+across,z+along);
            grade=new Vector2((end-top)/across,(end-right)/along);
            return end+(u-1)*(end-top)+(v-1)*(end-right);
        }

        // A Lowmane that cools has its flank to the wind, seen from afar or on arrival.
        float Aired(Troupe b,FaunaAct act,float held,float heading)
        {
            if(b.home.species!=FaunaKinds.Lowmane || act!=FaunaAct.Stand) return heading;
            var to=Broadside(Bearing(held));
            return Atan2(to.x,to.y);
        }

        // The whole herd starts to act from where it was drawn. False while the
        // ground under it has not arrived.
        bool Enter(Troupe b,double now,bool landed)
        {
            for(int s=0;s<b.home.seats;s++)
            {
                if(!b.alive[s]) continue;
                if(landed)
                {
                    LifeScript.Stand(b.home,s,now,out b.east[s],out b.north[s],out b.heading[s],out b.act[s]);
                    b.heading[s]=Aired(b,b.act[s],b.heading[s],b.heading[s]);
                    b.north[s]=LifeLand.Nearest(b.north[s],eyeZ);
                    b.pace[s]=default;
                    b.phase[s]=Tau*LifeHash.Unit(b.figure[s].Id,303);
                }
                else if(!b.firm[s]) return false;
                if(!TryFloor(b.east[s],b.north[s],out _)) return false;
            }
            for(int s=0;s<b.home.seats && Count<Capacity;s++)
            {
                if(!b.alive[s] || Claimed(b.figure[s].Id) || Live(b.figure[s].Id)>=0) continue;
                var p=b.figure[s];
                FaunaPopulation.Grow(ref p,now);
                double e=b.east[s],n=b.north[s];
                if(landed) for(int i=0;i<16;i++)
                {
                    var step=Bearing(i*2.399963f)*(1.5f*Sqrt(i));
                    if(!Holds(p.Species,e+step.x,n+step.y,out float level,out _) || Blocked(e+step.x,n+step.y,level,Girth(in p)) || Occupied(e+step.x,n+step.y,p.Id,3)) continue;
                    e+=step.x;
                    n+=step.y;
                    break;
                }
                if(!landed && p.Species!=FaunaKinds.Ledgehorn)
                {
                    // Rove already put the animal here. Read the bed even in water,
                    // regardless of whether we would choose this spot for a step.
                    Support(e,n,FaunaTemper.Of(p.Species).Foot.Wet(float.PositiveInfinity),out float ground,out var up);
                    Introduce(p,e,n,ground,up,b.heading[s]);
                }
                else Place(p,e,n,b.heading[s]);
                ref var a=ref animals[Count-1];
                ref var q=ref a.pose;
                q.Speed=b.pace[s].magnitude;
                q.Dry=-Depth(e,n,a.ground)-.03f;
                q.Phase=b.phase[s];
                q.Act=b.act[s];
                a.member.velocity=b.pace[s];
                bool lies=q.Act is FaunaAct.Lie or FaunaAct.Bask;
                q.Rest=a.member.Rest=a.member.restPhase=lies?1:0;
                q.Graze=q.Act==FaunaAct.Graze?1:0;
                if(q.Act is FaunaAct.Lie or FaunaAct.Graze or FaunaAct.Watch or FaunaAct.Bask) a.mind.act=a.shown=q.Act;
                a.member.hungry=!lies;
                a.member.Appetite=lies?.2f:.7f+.3f*a.member.vigilance;
            }
            b.acts=true;
            b.slip=b.barred=0;
            b.check=1;
            Trace(b,now,landed);
            return true;
        }

        void Dismiss(Troupe b)
        {
            for(int i=Count-1;i>=0;i--) if(animals[i].pose.Herd==b.Key) Remove(i);
            b.acts=false;
        }

        // An animal leaves the stage. The script takes over from its last step.
        void Release(in Animal a)
        {
            var b=Find(a.pose.Herd);
            int s=a.pose.Seat;
            if(b==null || s>=b.home.seats) return;
            LifeScript.Stand(b.home,s,LifeClock.Now,out double e,out double n,out _,out b.act[s]);
            b.shift[s]=new Vector2((float)(a.pose.East-e),(float)(a.pose.North-LifeLand.Nearest(n,eyeZ)));
            (b.east[s],b.north[s])=(b.soilEast[s],b.soilNorth[s])=(a.pose.East,a.pose.North);
            b.nudge[s]=b.pace[s]=default;
            b.soil[s]=a.ground;
            b.grade[s]=new Vector2(-a.slope.x,-a.slope.z)/a.slope.y;
            b.heading[s]=a.heading;
            b.phase[s]=a.pose.Phase;
            b.figure[s]=a.pose;
            b.alive[s]=b.firm[s]=true;
        }

        // Seconds by which a herd is ahead of the script, or behind it.
        double Slip(uint herd) => Find(herd)?.slip??0;

        // See that an acting herd keeps up with the script, and keep its roster:
        // calves arrive, and nobody dies of age while watched.
        void Conduct(Troupe b,double now,float dt)
        {
            double script=now+b.slip;
            if(!LifeScript.Where(b.home,script,out b.plan)) { Dismiss(b); return; }
            int size=0;
            double east=0,north=0,homeEast=0,homeNorth=0;
            bool alarmed=false;
            for(int i=0;i<Count;i++)
            {
                ref var a=ref animals[i];
                if(a.pose.Herd!=b.Key) continue;
                LifeScript.Stand(b.home,a.pose.Seat,script,out double e,out double n,out _,out _);
                n=LifeLand.Nearest(n,eyeZ);
                FaunaPopulation.Grow(ref a.pose,now);
                if(a.spent) a.pose.Vitality=Min(a.pose.Vitality,.2f);
                size++;
                east+=a.pose.East; north+=a.pose.North; homeEast+=e; homeNorth+=n;
                alarmed|=a.pose.Running;
            }
            if(size==0) { b.acts=false; return; }
            (east,north,homeEast,homeNorth)=(east/size,north/size,homeEast/size,homeNorth/size);
            b.distance=Away(east,north);
            if(b.distance>(b.Shy?LetGoShy:LetGo)) { Dismiss(b); return; }

            // A herd held up is late for up to a minute, then hurries its meals. Its
            // lead only sets off once home is eighteen metres away, so allow for that.
            // Nor does it leave the water before all have been down.
            if(!b.plan.Moving && b.plan.ActLeft<20 && b.slip>-180 && Drinking(b.Key)) b.slip-=dt;
            else if(alarmed || DistanceSq(east-homeEast,north-homeNorth)>34*34) b.slip=Max(Min(-60,b.slip),b.slip-dt);
            else b.slip=MoveTowards(b.slip,0,(b.plan.Moving?.12f:.4f)*dt);
            // A hull stands on the site: after a minute go on to the next one.
            if(!b.plan.Moving && Barred(b.plan.East,LifeLand.Nearest(b.plan.North,eyeZ))) b.barred+=dt;
            else b.barred=0;
            if(b.barred>60) { b.slip+=Min(400,b.plan.ActLeft+1); b.barred=0; }

            if((b.check-=dt)>0 && b.epoch==LifeLedger.Epoch) return;
            b.check=1;
            Attend(b,now);
        }

        bool Barred(double e,double n)
        {
            const float berth=20;
            if(DistanceSq(e-east,n-north)<berth*berth) return true;
            var at=Relative(e,n,height);
            for(int i=0;i<visitors;i++) if(new Vector2(at.x-observers[i].hull.x,at.z-observers[i].hull.z).sqrMagnitude<berth*berth) return true;
            return false;
        }

        void Attend(Troupe b,double now)
        {
            Span<FaunaPopulation.Life> lives=stackalloc FaunaPopulation.Life[FaunaPopulation.MaxFamily];
            double year=LifeClock.Year(b.Key,now);
            int living=FaunaPopulation.Living(b.Key,b.home.species,now,lives);
            Span<bool> present=stackalloc bool[FaunaPopulation.MaxFamily];
            for(int i=0;i<Count;i++)
            {
                ref var a=ref animals[i];
                if(a.pose.Herd!=b.Key) continue;
                var life=lives[a.pose.Seat];
                present[a.pose.Seat]=true;
                if(life.Lives && life.Generation==a.pose.Generation)
                {
                    a.spent=life.Cause==LifeCause.Age && LifeLedger.Lent(b.Key,a.pose.Seat,life.Year);
                    a.pose.Rank=FaunaPopulation.Rank(b.home.species,a.pose.Seat,year,lives);
                    continue;
                }
                // Its time is up, and someone is here. Grant it until the next hard season.
                int recent=(int)Math.Floor(year),born=recent-(ushort)(recent-a.pose.Generation);
                double hard=Math.Floor(year)+LifeClock.Opening(LifeSeason.Hard)+.03+.1*LifeHash.Unit(a.pose.Id,304);
                if(hard<year+.05) hard+=1;
                a.spent=true;
                var grace=LifeLedger.Compose(b.Key,b.home.species,a.pose.Seat,born,LifeClock.At(b.Key,hard),LifeCause.Age);
                if(LifeLedger.Add(grace)) game.Crew?.Get<CrewMortality>()?.Share(grace);
            }
            b.epoch=LifeLedger.Epoch;
            for(int s=0;s<b.home.seats && Count<Capacity;s++)
            {
                if(present[s] || !lives[s].Lives || (year-lives[s].Birth)*LifeClock.Duration>120) continue;
                // A calf stands up beside its mother.
                var p=new FaunaContact{Herd=b.Key,Species=b.home.species,Seat=(byte)s};
                if(!FaunaPopulation.Profile(ref p,now,lives,living)) continue;
                int cow=Live(p.Mother);
                if(cow<0) for(int i=0;i<Count && cow<0;i++) if(animals[i].pose.Herd==b.Key && animals[i].pose.Maturity>=1) cow=i;
                if(cow<0) continue;
                var her=animals[cow];
                for(int i=0;i<10;i++)
                {
                    var step=Bearing(her.heading+1.7f+i*2.399963f)*(1.5f+.25f*i);
                    double e=her.pose.East+step.x,n=her.pose.North+step.y;
                    if(!Holds(p.Species,e,n,out float y,out _) || Blocked(e,n,y,Girth(in p)) || Occupied(e,n,p.Id,1.4f)) continue;
                    Place(p,e,n,her.heading);
                    break;
                }
            }
        }

        // Those that died in the last minutes lie where the script left them.
        void Trace(Troupe b,double now,bool landed)
        {
            double year=LifeClock.Year(b.Key,now);
            for(int s=0;s<b.home.seats && CarcassCount<remains.Length;s++)
            {
                var life=FaunaPopulation.Occupant(b.Key,b.home.species,s,year);
                double since=(year-life.End)*LifeClock.Duration,then=now-since;
                if(life.Lives || !(since is >0 and <1500) || life.End<=life.Birth || life.Cause is LifeCause.None or LifeCause.People ||
                    then<0 || LifeLedger.Dead(b.Key,s,life.Generation)) continue;
                LifeScript.Stand(b.home,s,then,out double e,out double n,out float heading,out _);
                n=LifeLand.Nearest(n,eyeZ);
                float far=Away(e,n);
                if(far>Range || !landed && far<200 || !Support(e,n,out float y,out var up)) continue;
                var p=new FaunaContact{Herd=b.Key,Species=b.home.species,Seat=(byte)s};
                if(!FaunaPopulation.Profile(ref p,Math.Max(LifeClock.At(b.Key,life.Birth)+1,then-1))) continue;
                bool lies=false;
                for(int i=0;i<CarcassCount;i++) lies|=remains[i].pose.Id==p.Id;
                if(lies) continue;
                (p.East,p.North,p.Direction,p.Travel)=(e,n,Bearing(heading),Vector2.up);
                p.Fell=then;
                (p.Dead,p.DeathTime,p.Clearance,p.Impact,p.Scuffs)=(true,10,float.PositiveInfinity,new Vector2(1.2f,0),Array.Empty<Vector2>());
                remains[CarcassCount++]=new Remains{pose=p,ground=y,normal=up};
            }
        }

        void Place(FaunaContact p,double e,double n,float heading)
        {
            if(!Holds(p.Species,e,n,out float y,out var up)) TryFloor(e,n,out y);
            Introduce(p,e,n,y,up,heading);
        }

        void Introduce(FaunaContact p,double x,double z,float y,Vector3 up,float heading)
        {
            var member=Herd.Family(p.Herd,p.Species,p.Rank);
            member.vigilance=.65f*member.vigilance+.35f*(1-p.Boldness);
            var feet=animals[Count].feet;
            Array.Clear(feet.anchors,0,feet.anchors.Length);
            Array.Clear(feet.offsets,0,feet.offsets.Length);
            var trail=animals[Count].trail;
            trail.Clear();
            trail.duration=trail.attempt=0;
            p.East=x;
            p.North=z;
            p.Phase=Herd.Vigilance(p.Id^0x44a72eabu)*Tau;
            p.Direction=p.Gaze.Facing=Bearing(heading);
            p.Travel=Vector2.up;
            p.Scuffs=feet.offsets;
            animals[Count++]=new Animal {
                // Crew handoffs reconstruct a placement from the same herd key.
                placed=FaunaKinds.Released(p.Herd,p.Species,p.Seat),
                pose=p,homeX=x,homeZ=z,ground=y,slope=up,heading=heading,
                member=member,trail=trail,feet=feet
            };
            Census(p.Herd);
        }

        void Census(uint group)
        {
            int size=0;
            for(int i=0;i<Count;i++)
                if(animals[i].pose.Herd==group) size++;
            for(int i=0;i<Count;i++)
                if(animals[i].pose.Herd==group) animals[i].pose.FamilySize=size;
        }

        static int Stance(FaunaAct act,uint id,float speed,float phase,double now)
        {
            if(speed>.22f) return (speed>2.1f?FaunaRig.Running:FaunaRig.Walking)+(int)(phase/Tau*8)%8;
            // Heads go up and down, each to its own beat.
            uint moment=(uint)(long)(now/(5+4*LifeHash.Unit(id,305)));
            return act switch
            {
                FaunaAct.Lie or FaunaAct.Bask => FaunaRig.Lying,
                FaunaAct.Graze or FaunaAct.Drink or FaunaAct.Wade or FaunaAct.Lick => FaunaRig.Grazing+(int)(LifeHash.Of(id,306,moment)&3),
                FaunaAct.Watch => FaunaRig.Standing,
                _ => FaunaRig.Standing+(int)(LifeHash.Of(id,307,moment)%3)
            };
        }

        static readonly Comparison<Troupe> Nearer=(a,b)=>a.distance.CompareTo(b.distance);
        public int Distant { get; private set; }

        partial void ShowFar(bool draw,Vector3 camera)
        {
            Distant=0;
            if(!draw) return;
            if((beat&63)==0) troupes.Sort(Nearer);
            double now=LifeClock.Now;
            foreach(var b in troupes)
            {
                b.shown=false;
                if(b.acts || !b.known) continue;
                var middle=inverse*Relative(b.plan.East,LifeLand.Nearest(b.plan.North,eyeZ),b.soil[0]);
                bool seen=GeometryUtility.TestPlanesAABB(planes,new Bounds(middle,Vector3.one*380));
                if(b.hidden && !GeometryUtility.TestPlanesAABB(planes,new Bounds(middle,Vector3.one*90))) b.hidden=false;
                if(!seen || b.hidden) continue;
                for(int s=0;s<b.home.seats && Distant<FarLimit;s++)
                {
                    if(!b.alive[s] || !b.firm[s] || Claimed(b.figure[s].Id)) continue;
                    float y=b.soil[s]+b.grade[s].x*(float)(b.east[s]-b.soilEast[s])+b.grade[s].y*(float)(b.north[s]-b.soilNorth[s]);
                    var at=inverse*Relative(b.east[s],b.north[s],y);
                    if(!GeometryUtility.TestPlanesAABB(planes,new Bounds(at,Vector3.one*4))) continue;
                    var up=new Vector3(-b.grade[s].x,1,-b.grade[s].y).normalized;
                    var ahead=Bearing(b.heading[s]);
                    var facing=inverse*Quaternion.LookRotation(Vector3.ProjectOnPlane(new Vector3(ahead.x,0,ahead.y),up),up);
                    ref var p=ref b.figure[s];
                    models.DrawFar(p.Species,p.Id,p.Scale,at,facing,Stance(b.act[s],p.Id,b.pace[s].magnitude,b.phase[s],now),1-p.Maturity,p.Age==FaunaAge.Elder?1:0);
                    b.shown=true;
                    Distant++;
                }
            }
            Rendered+=Distant;
        }

        // The world entry waits for the country round the landing, then takes up its
        // herds. Nothing advances: no hunger, no damage, no weather.
        internal void WarmLanding(ref int patches)
        {
            if(patches==0)
            {
                Tick(0,false);
                // The first step outside can bring a nest into range. Build its shared
                // meshes and load the calls while the landing is still covered.
                if(world==0 && MeadowPair.Arrived && SystemInfo.supportsInstancing) PrepareRayBank();
            }
            if(patches<25)
            {
                LifeAtlas.Tick(eyeX,eyeZ,LandingSurveyMs);
                patches=LifeAtlas.Settled(eyeX,eyeZ)?25:Min(24,patches+1);
                if(patches==25) { staged=double.NaN; Stage(0); }
            }
            else Rove(0,false);
            Tick(0);
        }
    }
}
