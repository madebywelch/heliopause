#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    // Doors into the live field for the checks of the Galekite and the Ferndiver.
    public sealed partial class FaunaField
    {
        internal void Bury() => CarcassCount=0;

        // A body on the ground, as a hunt leaves it.
        internal FaunaContact Fell(double x,double z,uint id)
        {
            OceanWorld.TryFloor(x,z,out float y);
            var p=new FaunaContact{Id=id,Herd=id,Species=0,Scale=1,East=x,North=z,Dead=true,DeathTime=.1f,Direction=Vector2.up,Travel=Vector2.up,
                Clearance=float.PositiveInfinity,Scuffs=new Vector2[6]};
            remains[CarcassCount++]=new Remains{pose=p,ground=y,normal=Vector3.up};
            return p;
        }

        // The sky alone, with one person this many metres from the first table, or nobody.
        internal void Drift(float dt,float person=0)
        {
            bool outside=walking;
            walking=person>0;
            if(person>0) pilot=Relative(remains[0].pose.East,remains[0].pose.North,remains[0].ground)+Vector3.forward*person;
            TickKites(dt,false);
            walking=outside;
        }

        // One Ferndiver and one walker who comes straight at it. Nothing else moves.
        internal struct Met { public float freeze,dive,run,open,trunk; public bool frozen,dived; }
        internal bool Meet(double x,double z,uint id,float bearing,float pace,out Met met)
        {
            met=new Met{freeze=-1,dive=-1};
            while(Count>0) Remove(Count-1);
            if(!Support(x,z,out var y,out var up)) return false;
            var p=new FaunaContact{Id=id,Herd=id,Rank=0,Species=FaunaKinds.Ferndiver,Scale=.5f,FullScale=.5f,AgeYears=5,LifespanYears=12,Maturity=1,PaceFactor=1,Vitality=1};
            if(Blocked(x,z,y,p.Scale)) return false;
            Introduce(p,x,z,y,up,bearing+1.5f);
            shies[0]=default; for(int i=0;i<shies.Length;i++) shies[i]=default;
            const float dt=1/30f;
            float far=44;
            var way=Bearing(bearing);
            double wx=x-way.x*far,wz=z-way.y*far;
            float rest=0;
            bool outside=walking;
            for(int k=0;k<30*110;k++)
            {
                ref var a=ref animals[0];
                walking=true;
                // The walker comes straight at it, and stands still once it has gone.
                if(!met.dived)
                {
                    var to=new Vector2((float)(a.pose.East-wx),(float)(a.pose.North-wz)).normalized*(pace*dt);
                    wx+=to.x; wz+=to.y;
                }
                else rest+=dt;
                OceanWorld.TryFloor(wx,wz,out float ground);
                pilot=Relative(wx,wz,ground);
                avoid=0; visitors=0; searches=2;
                a.shove=default;
                Listen(dt);
                Decide(0,dt);
                bool running=a.member.Running;
                float near=Vector3.Distance(pilot,Relative(a.pose.East,a.pose.North,a.ground));
                if(!met.frozen && a.pose.Act==FaunaAct.Freeze) { met.frozen=true; met.freeze=near; }
                if(!met.dived && running) { met.dived=true; met.dive=near; }
                a.path=default;
                Move(0,dt);
                a.pose.Position=inverse*Relative(a.pose.East,a.pose.North,a.ground);
                FaunaSight.Advance(ref a.pose,a.heading,false,new FaunaBeat(LifeClock.Now,dt));
                if(!met.dived) (x,z)=(a.pose.East,a.pose.North);
                met.run=Mathf.Max(met.run,Mathf.Sqrt(DistanceSq(a.pose.East-x,a.pose.North-z)));
                if(k%6==0) met.open=Mathf.Max(met.open,ToCover(a.pose.East,a.pose.North));
                int n=Physics.OverlapSphereNonAlloc(a.pose.Position+inverse*Vector3.up*.35f,.09f,stems,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<n;i++) if(stems[i].TryGetComponent<FloraTrunk>(out _)) met.trunk++;
                if(met.dived && !running && a.pose.Speed<.05f && rest>9) break;
            }
            walking=outside;
            Remove(0);
            return true;
        }

        internal static float ToCover(double x,double z)
        {
            if(Cover(x,z)>=Hidden) return 0;
            for(int r=5;r<=60;r+=5) for(int i=0;i<12;i++) if(Cover(x+r*Mathf.Sin(i*Tau/12),z+r*Mathf.Cos(i*Tau/12))>=Hidden) return r;
            return 99;
        }
    }

    public static partial class RunChecks
    {
        // Every measure of a run is worth reading, so a miss is held until the end.
        static string misses="";
        static void Sure(bool valid,string what)
        {
            Debug.Log((valid?"PASS ":"PASS missed: ")+what);
            if(!valid) misses+=(misses==""?"":", ")+what;
        }

        static LifeSite Crag(System.Random random,int places=4000)
        {
            // The steepest of many places well above the water.
            var best=new LifeSite{Kind=LifeStation.Lookout,Species=FaunaKinds.Galekite,Score=1};
            float steep=0;
            for(int i=0;i<places;i++)
            {
                double e=(random.NextDouble()-.5)*900000,n=(random.NextDouble()-.5)*900000;
                float y=OceanWorld.IntactHeight(e,n);
                if(y<14) continue;
                float x=OceanWorld.IntactHeight(e+6,n)-OceanWorld.IntactHeight(e-6,n),z=OceanWorld.IntactHeight(e,n+6)-OceanWorld.IntactHeight(e,n-6);
                float s=Mathf.Sqrt(x*x+z*z)/12;
                if(s<=steep) continue;
                steep=s;
                (best.East,best.North,best.Height,best.Heading)=(e,n,y,Mathf.Atan2(-x,-z));
            }
            return best;
        }

        [EcologyCheck]
        static void KiteSky(Expedition game)
        {
            int original=OceanWorld.World;
            double was=BinarySystem.Time;
            try
            {
                foreach(int world in new[]{0,3})
                {
                    OceanWorld.World=world;
                    var random=new System.Random(40+world);
                    double from=was+300;
                    BinarySystem.Reset(from);
                    // At night and under a storm they sit. Find a cliff in fair daylight.
                    LifeSite site;
                    KiteField one,two;
                    bool fair;
                    int looked=0;
                    do
                    {
                        site=Crag(random); one=new(game); one.Found(in site);
                        fair=true;
                        for(int k=0;k<=5;k++) { one.Probe(0,from+k*130,out _,out _); fair&=!one.Roosts(0); }
                    } while(!fair && ++looked<40);
                    two=new(game); two.Found(in site);
                    int n=one.Count,samples=0,home=0;
                    var points=new Vector3[n,40];
                    // The same sky for the same clock, forwards, or in any other order.
                    for(int k=0;k<40;k++) for(int i=0;i<n;i++) points[i,k]=one.Probe(i,from+k*15.5,out _,out _);
                    float apart=0;
                    for(int j=0;j<40*n;j++)
                    {
                        int pick=(int)((j*7919L+13)%(40*n)),i=pick%n,k=pick/n;
                        apart=Mathf.Max(apart,Vector3.Distance(points[i,k],two.Probe(i,from+k*15.5,out _,out _)));
                    }
                    Sure(n is >=6 and <=40 && apart<.02f,$"{n} kites over {OceanWorld.Name(world)} hold one sky for one clock in any order, {apart*1000:F1} mm apart");
                    // Bank, speed and turn must agree with the weight of this world.
                    float worst=0,slow=99,fast=0,low=999,jump=0,steepest=0;
                    string leap="";
                    float g=Orbit.GravityAt(200);
                    for(int i=0;i<n;i++)
                    {
                        Vector3 last=default;
                        for(int k=0;k<6000;k++)
                        {
                            double t=from+k*.1;
                            var p=one.Probe(i,t,out var v,out float turn);
                            if(k>0 && (p-last).magnitude>jump) { jump=(p-last).magnitude; leap=$"kite {i} at {t-from:F1} s, {one.Leg(i,t)}, by {p-last}, at {v}"; }
                            last=p;
                            if(one.Roosts(i)) { home++; continue; }
                            var o=one.Origin(i);
                            low=Mathf.Min(low,p.y-Mathf.Max(0,OceanWorld.IntactHeight(o.East+p.x,o.North+p.z)));
                            if(k%10!=0) continue;
                            var a=one.Probe(i,t-.2,out _,out float before); var b=one.Probe(i,t+.2,out _,out float after);
                            Vector3 u=p-a,w=b-p; u.y=w.y=0;
                            float speed=(u.magnitude+w.magnitude)/.4f,rate=Vector3.SignedAngle(u,w,Vector3.up)*Mathf.Deg2Rad/.2f;
                            (slow,fast)=(Mathf.Min(slow,speed),Mathf.Max(fast,speed));
                            float need=speed*rate/g,has=Mathf.Tan(KiteField.Lean(new Vector2(v.x,v.z).magnitude,turn,g));
                            steepest=Mathf.Max(steepest,Mathf.Abs(Mathf.Atan(need))*Mathf.Rad2Deg);
                            // Between one leg and the next the mean of two turns proves nothing.
                            if(Mathf.Abs(need)>.2f && Mathf.Abs(need)<2.0f && Mathf.Abs(before-after)<.05f*Mathf.Abs(turn)) worst=Mathf.Max(worst,Mathf.Abs(has/need-1));
                            samples++;
                        }
                    }
                    Sure(worst<.07f && samples>0,$"over {OceanWorld.Name(world)} at {g:F2} m/s2 bank and speed agree within {worst*100:F1}%, {slow:F1} to {fast:F1} m/s, up to {steepest:F0} degrees, {home} roosting samples");
                    Sure(low>0,$"in ten minutes no kite comes nearer than {low:F0} m to the ground of {OceanWorld.Name(world)}");
                    Sure(jump<2.6f,$"no kite moves more than {jump:F2} m in a tenth of a second, {leap}");
                }
            }
            finally { OceanWorld.World=original; BinarySystem.Reset(was); }
        }

        // Home before dark, and out again: no jump, and never through the rock.
        [EcologyCheck]
        static void KiteDusk(Expedition game)
        {
            double from=BinarySystem.Time;
            var random=new System.Random(77);
            float jump=0,low=99;
            int turned=0,samples=0;
            for(int tries=0;tries<120 && turned<3;tries++)
            {
                var site=Crag(random,400);
                var kites=new KiteField(game);
                kites.Found(in site);
                bool night=false,day=false;
                for(int k=0;k<16;k++) { kites.Probe(0,from+k*260,out _,out _); if(kites.Roosts(0)) night=true; else day=true; }
                if(!night || !day) continue;
                turned++;
                for(int i=0;i<kites.Count;i++)
                {
                    Vector3 last=default;
                    for(int k=0;k<20800;k++)
                    {
                        var p=kites.Probe(i,from+k*.2,out _,out _);
                        if(k>0) jump=Mathf.Max(jump,(p-last).magnitude);
                        last=p;
                        if(k%10!=0) continue;
                        low=Mathf.Min(low,p.y-Mathf.Max(0,OceanWorld.IntactHeight(site.East+p.x,site.North+p.z)));
                        samples++;
                    }
                }
            }
            Sure(turned>0 && jump<7.5f && low>-.5f,$"{turned} colonies go home and out again without a step over {jump:F2} m in a fifth of a second, lowest {low:F1} m from the rock in {samples} samples");
        }

        [EcologyCheck]
        static IEnumerator KiteTable(Expedition game)
        {
            var field=game.Fauna;
            field.Tick(0,false);
            double e=game.Latitude*OceanWorld.Radius,n=game.SurfaceAngle*OceanWorld.Radius;
            double x=e+34,z=n+90;
            for(int i=0;i<40 && !(OceanWorld.TryFloor(x,z,out float y) && y>1.2f);i++) (x,z)=(e+30+40*Math.Sin(i),n+30+60*Math.Cos(i*1.7));
            var kites=field.Kites;
            game.enabled=false; // The clock below leaps, and animals that grow old would leave bodies of their own
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return null;
            // Two cliffs of the test, a little inland of the body.
            for(int i=0;i<2;i++) kites.Found(new LifeSite{East=x+700-1500*i,North=z+400,Score=1,Species=FaunaKinds.Galekite,Heading=1+i});
            for(int i=0;i<200 && !kites.Settled;i++) { BinarySystem.Advance(.05); field.Tick(.05f,false); }
            Sure(kites.Count>=12 && kites.Settled,$"{kites.Count} kites live round two cliffs");
            // They only look for food in fair daylight.
            int waited=0,sitting=1;
            for(;waited<60 && sitting>0;waited++)
            {
                BinarySystem.Advance(1800);
                sitting=0;
                for(int k=3;k>=0;k--) for(int i=0;i<kites.Count;i++) { kites.Probe(i,LifeClock.Now+k*300,out _,out _); if(kites.Roosts(i)) sitting++; }
            }
            Sure(sitting==0,$"fair weather over the cliffs after {waited*.5f:F1} hours");
            field.Bury();
            field.Fell(x,z,0xc0ffeeu);
            double died=LifeClock.Now;
            float first=-1,down=-1;
            int byTen=0,most=0;
            long bytes=0;
            for(int k=0;k<20*60*14;k++)
            {
                BinarySystem.Advance(.05);
                long before=GC.GetAllocatedBytesForCurrentThread();
                field.Drift(.05f);
                if(k>200) bytes+=GC.GetAllocatedBytesForCurrentThread()-before;
                double t=LifeClock.Now-died;
                kites.Census(out int above,out int ground,out int eating);
                if(first<0 && above+ground>0) first=(float)t;
                if(down<0 && ground>0) down=(float)t;
                if(t<=600) byTen=above+ground;
                most=Mathf.Max(most,eating);
                if(k%4000==0) yield return null;
            }
            Sure(first is >=110 and <=250,$"the first kite stands over a body after {first:F0} s, the first is on the ground after {down:F0} s");
            Sure(byTen is >=6 and <=12,$"{byTen} kites are at the table after ten minutes, at most {most} eat at once,{kites.Laid()}");
            Sure(most<=3 && bytes<20000,$"the sky allocates {bytes} bytes in {20*60*14-200} ticks");
            // A person walks up. They look, and all go up well before he could touch them.
            kites.Census(out _,out int sat,out _);
            float rose=-1;
            for(int k=0;k<20*30;k++)
            {
                BinarySystem.Advance(.05);
                field.Drift(.05f,Mathf.Max(.5f,60-2.0f*k*.05f));
                kites.Census(out _,out int left,out _);
                if(left==0 && rose<0) { rose=60-2.0f*k*.05f; break; }
            }
            Sure(sat==0 || rose is >8 and <26,$"{sat} kites on the ground are all in the air when a person is {rose:F0} m away");
            game.enabled=true;
        }

        // Every act and every change between them, over flat ground at height zero.
        [EcologyCheck]
        static void KitePoses()
        {
            const float dt=1f/60;
            var build=FaunaBuild.All[FaunaKinds.Galekite];
            using var rig=new FaunaRig(build);
            rig.MeshAt(0);
            var bones=rig.Skeleton;
            Vector3 Pivot(string name) => Array.Find(bones,b=>b.Name==name).Pivot;
            var mind=new FlightMotion(bones,build,7);
            string[] watched={"head","jaw","tail2","fingerA2L","fingerA2R","fingerB2R","fingerA0L","wristR","footL","chest"};
            var last=new Vector3[watched.Length];
            float jolt=0,deep=0,close=9,slip=0;
            string part="",under="",inside="";
            var p=new FaunaContact{Species=FaunaKinds.Galekite,Id=7,Scale=1,Normal=Vector3.up,Up=Vector3.up,Forward=Vector3.forward,Direction=Vector2.up,Travel=Vector2.up,Maturity=1,LifespanYears=20,AgeYears=8};
            Vector3 tipA=FlightMotion.Tip(true),tipB=FlightMotion.Tip(false);
            float height=30,held=0; Vector3? sole=null;
            for(int k=0;k<60*62;k++)
            {
                float t=k*dt,rate=.4f;
                p.TurnRate=0; p.Graze=0; p.Vigilance=0; p.Speed=0;
                if(t<21)
                {
                    // Soar, bank both ways, beat, fall with the wings drawn in, and come down.
                    p.Leap=1; p.Act=FaunaAct.Soar; p.Speed=9;
                    p.Air=new Vector4(t is >12 and <15?.58f:1,t is >6 and <11?1:0,t is >2 and <4?.7f:t is >4 and <6?-.7f:0,t is >12 and <14?-.5f:.04f);
                    rate=t is >6 and <11?Mathf.PI*2.2f:.4f; height=30;
                }
                else if(t<27.4f)
                {
                    var l=KiteField.Touchdown(KitePath.Final-(t-21));
                    p.Air=l.air; p.Leap=l.down?0:1; p.Speed=l.speed; height=l.rise; rate=l.rate;
                }
                else if(t<55)
                {
                    height=0; p.Leap=0; p.Air=default;
                    p.Act=t<29?FaunaAct.Stand:t<34?FaunaAct.Guard:t<38?FaunaAct.Graze:t<41?FaunaAct.Walk:t<45?FaunaAct.Perch:t<47?FaunaAct.Stand:t<50?FaunaAct.Guard:FaunaAct.Stand;
                    p.Graze=t is >30 and <38?1:0; p.Soles.x=.16f;
                    p.Vigilance=t is >45 and <46.5f?1:0; p.Focus=new Vector2(4,-3);
                    if(t is >38 and <41) { p.Speed=.5f; rate=2*Mathf.PI*.5f/FlightMotion.Stride; }
                    float hop=(t-51)/.46f;
                    if(hop is >0 and <1) { height=1.2f*hop*(1-hop); p.Leap=hop is >.08f and <.88f?1:0; p.Air=new Vector4(.22f*Mathf.Sin(Mathf.PI*hop),.4f,0,.4f); rate=10; }
                }
                else
                {
                    var l=KiteField.Liftoff(t-55);
                    p.Air=l.air; p.Leap=l.down?0:1; p.Speed=l.speed; height=l.rise; rate=l.rate; p.Act=FaunaAct.Soar;
                }
                p.Clearance=height;
                p.Phase=Mathf.Repeat(p.Phase+rate*dt,2*Mathf.PI);
                mind.Advance(in p,t);
                for(int i=0;i<watched.Length;i++)
                {
                    var at=mind.Posed(watched[i],Pivot(watched[i]));
                    if(!float.IsFinite(at.sqrMagnitude)) throw new InvalidOperationException($"{watched[i]} lost at {t:F2} s");
                    if(k>0 && Vector3.Distance(at,last[i])>jolt) (jolt,part)=(Vector3.Distance(at,last[i]),$"{watched[i]} at {t:F2} s");
                    last[i]=at;
                }
                var chest=mind.Posed("chest",Pivot("chest")); var rump=mind.Posed("belly",new Vector3(0,.300f,-.17f));
                foreach(float side in new[]{-1f,1f})
                {
                    string s=side<0?"L":"R";
                    foreach(var (bone,rest) in new[]{("fingerA2"+s,tipA),("fingerB2"+s,tipB),("fingerA2"+s,Vector3.zero),("fingerB2"+s,Vector3.zero),("fingerA1"+s,Vector3.zero)})
                    {
                        var tip=mind.Posed(bone,Pivot(bone)+new Vector3(rest.x*side,rest.y,rest.z));
                        if(tip.y+height<deep) (deep,under)=(tip.y+height,$"{bone} at {t:F2} s");
                        float along=Mathf.Clamp01(Vector3.Dot(tip-rump,chest-rump)/(chest-rump).sqrMagnitude),gap=Vector3.Distance(tip,Vector3.Lerp(rump,chest,along));
                        if(gap<close) (close,inside)=(gap,$"{bone} at {t:F2} s");
                    }
                }
                // Walking, a hand that is down stays where it is.
                if(t is >39 and <41)
                {
                    float u=Mathf.Repeat(p.Phase/(2*Mathf.PI)+.75f,1);
                    var hand=mind.Posed("wristR",Pivot("wristR"))+Vector3.forward*(.5f*(t-39));
                    if(u is >.06f and <.58f) { if(sole is {} was) slip=Mathf.Max(slip,Mathf.Abs(hand.z-was.z)); sole??=hand; } else sole=null;
                    held+=dt;
                }
            }
            Sure(jolt<.30f,$"the Galekite moves at most {jolt*100:F1} cm in a frame, {part}");
            Sure(deep>-.01f,$"its wing tips stay above the ground, lowest {deep*100:F1} cm {under}");
            Sure(close>.085f,$"its fingers pass the body no nearer than {close*100:F1} cm, {inside}");
            Sure(held>1 && slip<.03f,$"a hand on the ground slides {slip*1000:F0} mm in a step");
        }

        [EcologyCheck]
        static void ShyPoses()
        {
            const float dt=1f/60;
            var build=FaunaBuild.All[FaunaKinds.Ferndiver];
            using var rig=new FaunaRig(build);
            rig.MeshAt(0);
            var bones=rig.Skeleton;
            Vector3 Pivot(string name) => Array.Find(bones,b=>b.Name==name).Pivot;
            var p=new FaunaContact{Species=FaunaKinds.Ferndiver,Id=7,Scale=build.Size,Normal=Vector3.up,Up=Vector3.up,Forward=Vector3.forward,Travel=Vector2.up,Maturity=1,LifespanYears=12,AgeYears=5};
            var mind=new ShyMotion(bones,build,7);
            string[] watched={"head","muzzle","earL","tail4","pelvis","frontHoofL","frontHoofR","rearHoofR","frontCannonL"};
            var last=new Vector3[watched.Length];
            float jolt=0,raised=0; string part="";
            for(int k=0;k<60*30;k++)
            {
                float t=k*dt;
                bool runs=t is >9 and <13;
                p.Act=t is >5 and <9 or >22 and <25?FaunaAct.Freeze:FaunaAct.Free;
                p.Graze=Mathf.MoveTowards(p.Graze,t is >1 and <4?1:0,dt*1.4f);
                p.Vigilance=Mathf.MoveTowards(p.Vigilance,t is >5 and <15?1:0,dt*5);
                p.Alarm=Mathf.MoveTowards(p.Alarm,runs?1:0,dt*(runs?6:.8f));
                p.Speed=Mathf.MoveTowards(p.Speed,runs?7.4f:t is >4.2f and <5?.6f:0,dt*(runs?11:9));
                p.Rest=Mathf.SmoothStep(0,1,t<20?(t-16)/2.4f:1-(t-20)/1.5f);
                if(t>27) (p.Dead,p.DeathTime,p.Impact,p.Clearance)=(true,t-27,new Vector2(3,1),float.PositiveInfinity);
                p.AdvanceStride(p.Dead?0:dt);
                mind.Advance(in p,t);
                for(int i=0;i<watched.Length;i++)
                {
                    var at=mind.Body.Posed(watched[i],Pivot(watched[i]))*p.Scale;
                    if(!float.IsFinite(at.sqrMagnitude)) throw new InvalidOperationException($"{watched[i]} lost at {t:F2} s");
                    if(k>0 && Vector3.Distance(at,last[i])>jolt) (jolt,part)=(Vector3.Distance(at,last[i]),$"{watched[i]} at {t:F2} s");
                    last[i]=at;
                }
                if(t is >7 and <8.9f) raised=Mathf.Max(raised,Mathf.Max(last[5].y,last[6].y));
            }
            Sure(jolt<.30f,$"the Ferndiver moves at most {jolt*100:F1} cm in a frame, {part}");
            Sure(raised is >.06f and <.22f,$"frozen, it holds one forefoot {raised*100:F0} cm off the ground");
        }

        [EcologyCheck]
        static IEnumerator ShyMeetings(Expedition game)
        {
            var field=game.Fauna;
            var random=new System.Random(11);
            double e=game.Latitude*OceanWorld.Radius,n=game.SurfaceAngle*OceanWorld.Radius;
            // The landing site of this check is a bare shore. Go to the nearest wood on level ground.
            double woodE=e,woodN=n;
            float most=0,least=999,top=0;
            for(int i=0;i<6000;i++)
            {
                double x=e+(random.NextDouble()-.5)*16000,z=n+(random.NextDouble()-.5)*16000;
                float y=OceanWorld.IntactHeight(x,z),score=0;
                if(y is <2.5f or >45) continue;
                for(int k=0;k<12;k++)
                {
                    double u=x+(12+3*k)*Math.Sin(k*2.4),v=z+(12+3*k)*Math.Cos(k*2.4);
                    float h=OceanWorld.IntactHeight(u,v);
                    score+=Mathf.Min(FaunaField.Cover(u,v),.8f)-.12f*Mathf.Abs(h-y)-(h<1.5f?1:0);
                }
                if(score>top) (top,woodE,woodN)=(score,x,z);
            }
            game.enabled=false;
            game.Local.ManualEntry(woodE/OceanWorld.Radius,woodN/OceanWorld.Radius,OceanWorld.IntactHeight(woodE,woodN)+6,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            var plants=game.weather.GetComponent<FloraField>();
            for(int i=0;i<240;i++) { game.weather.Simulate(game,1/30f); plants.Refresh(false); yield return null; }
            Physics.SyncTransforms();
            field.Tick(0,false);
            e=game.Latitude*OceanWorld.Radius; n=game.SurfaceAngle*OceanWorld.Radius;
            Debug.Log($"PASS note: wood of worth {top:F1}, {Math.Sqrt((e-woodE)*(e-woodE)+(n-woodN)*(n-woodN)):F0} m off the mark, {UnityEngine.Object.FindObjectsByType<FloraTrunk>().Length} trunks");
            int met=0,frozen=0,dived=0,tried=0,early=0,trunks=0,bare=0;
            float green=0;
            for(int i=0;i<900;i++) green=Mathf.Max(green,FaunaField.Cover(e+60*Math.Sin(i*2.4)*Math.Sqrt(i/900.0),n+60*Math.Cos(i*2.4)*Math.Sqrt(i/900.0)));
            float fl=99,fh=0,dl=99,dh=0,open=0;
            var runs=new System.Collections.Generic.List<float>();
            for(;met<500 && tried<20000;tried++)
            {
                float a=(float)random.NextDouble()*6.283f,r=22+(float)random.NextDouble()*34;
                double x=e+r*Math.Sin(a),z=n+r*Math.Cos(a);
                if(FaunaField.ToCover(x,z)>30) { bare++; continue; }
                float pace=met%5==4?5.2f:1.0f+.8f*(float)random.NextDouble();
                if(!field.Meet(x,z,(uint)(1000+tried*7),(float)random.NextDouble()*6.283f,pace,out var m)) continue;
                met++;
                trunks+=(int)m.trunk; open=Mathf.Max(open,m.open);
                if(m.dived) { dived++; runs.Add(m.run); }
                if(met%5==0) { if(m.dive>14) early++; }
                else
                {
                    if(m.frozen) { frozen++; (fl,fh)=(Mathf.Min(fl,m.freeze),Mathf.Max(fh,m.freeze)); }
                    if(m.dived) (dl,dh)=(Mathf.Min(dl,m.dive),Mathf.Max(dh,m.dive));
                }
                if(met%10==0) yield return null;
            }
            runs.Sort();
            if(runs.Count==0) runs.Add(0);
            (least,most)=(runs[runs.Count/10],runs[runs.Count*9/10]);
            float dusk=game.Sun.Direction.y<.22f?.8f:1;
            game.enabled=true;
            Sure(met==500,$"{met} meetings with a Ferndiver on real ground, {tried-met} places passed over, {bare} too bare, best cover {green:F2}");
            Sure(frozen>=396 && fl>=.8f*dusk*FaunaField.Freeze && fh<=1.2f*dusk*FaunaField.Freeze,$"{frozen} of 400 freeze between {fl:F1} and {fh:F1} m");
            Sure(dived>=495 && dl>=.8f*dusk*FaunaField.Dive && dh<=1.2f*dusk*FaunaField.Dive,$"{dived} dive, walkers at {dl:F1} to {dh:F1} m, {early} of 100 runners sooner");
            Sure(least>24 && most<82, // In a close wood the way round the trunks is longer, and now no trunk lets it through
                $"four dives in five reach between {least:F0} and {most:F0} m, median {runs[runs.Count/2]:F0} m");
            Sure(open<=FaunaField.Refuge,$"never more than {open:F0} m from cover");
            Sure(trunks==0,$"{trunks} frames inside a trunk");
        }

        [EcologyCheck]
        static void WingsVerdict() => Check(misses=="",misses==""?"the Galekite and the Ferndiver keep every promise":"missed: "+misses);
    }
}
#endif
