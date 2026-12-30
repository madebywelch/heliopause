#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Unity.Collections;
using static Heliopause.OceanWorld;
using Debug=UnityEngine.Debug;
using Refusal=Heliopause.LifeTown.Refusal;

namespace Heliopause
{
    internal sealed partial class LifeTown
    {
        // A fresh visitor has no cached plots or samples.
        internal static LifeTown Guest(double east,double north)
        {
            int row=(int)Math.Floor(north/(Turn/Rows));
            var plot=new Plot((int)Math.Floor(east/Block),(row%Rows+Rows)%Rows);
            while(!plot.Done) plot.Try();
            return plot.Town;
        }
    }

    // Where the towns of the Cellarer stand. TOWN_POINTS asks what share of the land
    // fits, TOWN_BLOCKS how many towns there are. TOWN_SEED splits both over machines.
    public static class CellarerChecks
    {
        static int Setting(string name,int other) =>
            int.TryParse(Environment.GetEnvironmentVariable(name),out int value) ? value : other;

        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
            Debug.Log("PASS "+message);
        }

        public static void Run()
        {
            int original=World;
            try
            {
                World=Ochre;
                // CELLARER_PART=places, lives or flakes runs one part, so machines can share them.
                string part=Environment.GetEnvironmentVariable("CELLARER_PART");
                if(part=="signs") { Signs(); Debug.Log("PASS completed"); return; }
                if(part=="garden") { Garden(LifeTown.Guest(-1170155,2025325)); Debug.Log("PASS completed"); return; }
                if(part is not ("places" or "lives"))
                    foreach(var (east,north) in new[]{(-1170155,2025325),(-633424,1236345)}) Flakes(LifeTown.Guest(east,north));
                if(part is not ("places" or "flakes"))
                    foreach(var (east,north) in new[]{(-1170155,2025325),(-633424,1236345)}) Lives(LifeTown.Guest(east,north));
                if(part is not ("lives" or "flakes")) Places();
                if(Setting("TOWN_POINTS",0) is >0 and var points) Points(Setting("TOWN_SEED",5),points);
                if(Setting("TOWN_BLOCKS",0) is >0 and var blocks) Blocks(Setting("TOWN_SEED",5),blocks);
                Debug.Log("PASS completed");
            }
            finally { World=original; GroundLedger.Release(); }
        }

        static void Signs()
        {
            var cut=typeof(Drilling).GetMethod("Cuttings",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            void Compare(double x,double z)
            {
                var bore=new Place(Ochre,x,z,0);
                var grit=LifeTown.GritAt(x,z);
                bool pay=false,match=false;
                for(int i=0;i<=8;i++)
                {
                    float depth=2+i*.25f;
                    var ore=(Matter)cut.Invoke(null,new object[]{bore,depth});
                    pay|=ore>=Matter.Quartz;
                    match|=ore==grit.Ore && depth==grit.Depth;
                }
                Check(pay?match:grit.Ore==Matter.Air,$"Drill at {x:F2} {z:F2} grit {grit.Ore} depth {grit.Depth}");
            }
            foreach(var (east,north) in new[]{(-1170155,2025325),(-633424,1236345)})
            {
                var t=LifeTown.Guest(east,north);
                Compare(t.East,t.North);
                for(int i=0;i<4;i++) Compare(t.Mouths[i].East,t.Mouths[i].North);
                var day=WorldClimate.DayAt(Ochre,t.East/Radius,t.North/Radius,t.Height,0);
                var crowd=new CellarerCrowd(t);
                double warning=double.NegativeInfinity;
                int calls=0,crossings=0;
                for(int i=0;i<day.Length;i+=10)
                {
                    double now=day.Sunrise+i;
                    crowd.Step(now,10,default);
                    if(crowd.Call==CellarerAudio.Signal.Heat)
                    {
                        warning=now;
                        calls++;
                        crowd.Call=null;
                        var late=new CellarerCrowd(t);
                        late.Step(now+30,.05f,default);
                        Check(late.Call==CellarerAudio.Signal.Heat,$"Late arrival at {t.Sand(now+30):F2} C on {t.Seed}, epoch {now:R}");
                    }
                    if(t.Sand(now)>=60 && t.Sand(now-10)<60)
                    {
                        crossings++;
                        Check(now-warning>=3590 && now-warning<=3610,$"Heat lead {now-warning} s");
                    }
                }
                Check(calls==crossings,$"{t.Seed} over {day.Length/3600:F2} hours, {calls} warnings, {crossings} crossings");
            }
            Doors();
        }

        static void Garden(LifeTown town)
        {
            var day=WorldClimate.DayAt(Ochre,town.East/Radius,town.North/Radius,town.Height,0);
            uint start=(uint)(day.Sunrise+5*3600);
            var prior=GroundLog.Capture();
            try
            {
                Check(!ColonyField.Garden.Cooked(30,10) && ColonyField.Garden.Cooked(31,7),"Garden warmth stops at seven, death at 38 C");
                foreach(var (offset,depth,reach) in new[]{(5,.55f,.4f),(0,.55f,.4f),(0,1.75f,.75f)})
                {
                    GroundLedger.Reset();
                    GroundLog.Take(new GroundRecord(Ochre,new GroundChange(GroundKind.Dig,GroundForm.Round,
                        new Unity.Mathematics.double3(town.East+offset,town.Height-depth,town.North),default,reach,0,start)),true);
                    ColonyField.Garden Visit(double seconds)
                    {
                        var garden=new ColonyField.Garden { town=town };
                        garden.Tend(start+seconds);
                        return garden;
                    }
                    Visit(599);
                    Check(GroundLedger.Count==1,"No early repair");
                    GroundLog.Restore(GroundLog.Capture());
                    Visit(600);
                    bool shallow=offset==0 && depth<1;
                    Check(GroundLedger.Count==(shallow?2:1),$"Only a shallow breach gets sand at 600 s, offset {offset}, depth {depth}");
                    if(shallow) Check(GroundLedger.Gap(town.East,town.Height-.55f,town.North)<0,"Sand seals the shaft");
                    GroundLog.Restore(GroundLog.Capture());
                    Check(!Visit(3599).Lost(start+3599),"Crop survives the first 3599 seconds");
                    var late=Visit(3600);
                    Check(late.Lost(start+3600)==(depth>1) && !late.Displaced(start+3600),"Only the open crop dies, town waits for evening");
                    double evening=day.Sunrise+24*3600;
                    Check(Visit(evening-start).Displaced(evening)==(depth>1),"Only the ruined garden sends workers to the side shaft");
                    Check(GroundLedger.Count==(shallow?2:1),"No repeated fill on return");
                }
            }
            finally { GroundLog.Restore(prior); }
        }

        static void Places()
        {
            Refused(Refusal.Rock,-1683167,-324520,"Sandstone at a mild mean");
            Refused(Refusal.Hot,53328,1241878,"Mean of 32 C");
            Refused(Refusal.Cold,-1498167,1220826,"Mean of 20 C");
            Refused(Refusal.Dry,1413047,-3179357,"Open plain of dry sand");
            Refused(Refusal.Dry,1283845,4575914,"Second open plain");
            Refused(Refusal.Crest,-395643,215533,"Dune crest");
            Refused(Refusal.Noon,1041199,-344122,"Noon above 78 C");
            Refused(Refusal.Water,1183679,-1574699,"Sea");
            Doors();
            Place(-633424,1236345,true);
            Place(-1170155,2025325,true);
            WeatherAtB();
            Place(536359,-3086461,false);
        }

        static void Refused(Refusal why,double east,double north,string what)
        {
            var found=LifeTown.Judge(east,north,out _);
            Check(found==why,$"{what}: {found}");
        }

        static void Doors()
        {
            Check(new LifeTown.Door(4.99f,6).Plug==.30f && new LifeTown.Door(46,46).Plug==.30f,"Frost and sustained heat seal the shaft");
            Check(new LifeTown.Door(46,44).Depth==.02f && new LifeTown.Door(46,44).Plug==0,"Lid first in the glare");
            Check(new LifeTown.Door(5,4).Depth>.30f && new LifeTown.Door(45,46).Depth>.30f,"Open at both limits");
            Check(new LifeTown.Door(12,13).Depth>.30f && new LifeTown.Door(11.9f,13).Plug==.30f,"Shut for the night below 12 C, before the frost");
            using var empty=new NativeArray<Lode>(0,Allocator.Temp);
            Check(new LifeTown.Spoil(0,0,2,8,0,0,empty).Ore==Matter.Air,"No ore in barren sand");
            var sand=new LifeTown.Spoil(0,0,2,8,0,1,empty);
            Check(sand.Ore==Matter.Titanium && sand.Depth>=2 && sand.Depth<3 &&
                sand.Grade==Lode.SandGrade(1,2-sand.Depth),"Only heavy beach sand within reach");
            var blanket=new Lode {form=Form.Blanket,half=1.7f,reach=40,ore=Matter.Copper,rich=1,normal=new Unity.Mathematics.float3(0,1,0)};
            using var body=new NativeArray<Lode>(new[]{blanket},Allocator.Temp);
            var chips=new LifeTown.Spoil(0,0,12,8,0,0,body);
            Check(chips.Ore==Matter.Copper && chips.Depth>=2 && chips.Depth<3.4f &&
                chips.Grade==body[0].Grade(new Unity.Mathematics.float3(0,12-chips.Depth,0),chips.Depth),"Blanket crumbs match the ore and grade below");
        }

        static void WeatherAtB()
        {
            const double east=-1170155.01091766,north=2025325.18858482;
            var live=LifeTown.Guest(east,north);
            Check(live!=null && Math.Abs(live.East-east)<.001 && Math.Abs(live.North-north)<.001,
                $"Fresh Live survey finds B, seed {Seed(Ochre)}");
            var panel=new WeatherDebug();
            try
            {
                foreach(var preset in new[]{WeatherPreset.Clear,WeatherPreset.Hurricane,WeatherPreset.Tornado})
                {
                    panel.Follow(new CrewWeather { World=Ochre, East=east, North=north, Preset=preset, Direction=Vector2.up });
                    var guest=LifeTown.Guest(east,north);
                    Check(LifeTown.Judge(east,north,out _)==Refusal.None && guest!=null &&
                        guest.Seed==live.Seed && guest.East==live.East && guest.North==live.North &&
                        guest.Area==live.Area && guest.Alive==live.Alive && panel.Selected==preset,
                        $"Fresh guest under {preset} matches Live town and bed at B");
                }
            }
            finally { panel.Clear(); }
        }

        static void Place(double east,double north,bool alive)
        {
            var found=new List<LifeTown>();
            int calls=1;
            while(!LifeTown.Around(east,north,100,found)) calls++;
            Check(found.Count==1 && found[0].Alive==alive,$"One {(alive?"living":"dead")} town at {east} {north}, whole in {calls} calls");
            var t=found[0];
            var guest=LifeTown.Guest(t.East,t.North);
            Check(guest.Seed==t.Seed && guest.Alive==t.Alive && guest.Mouths.Length==t.Mouths.Length,"Guest rebuilds the same town");
            var day=WorldClimate.DayAt(Ochre,t.East/Radius,t.North/Radius,t.Height,0);
            for(int hour=0;hour<49;hour++)
            {
                double now=day.Sunrise+hour*3600;
                var m=t.Mouths[0];
                var door=t.At(m,now);
                float Ground(double at) => WorldClimate.DayAt(Ochre,m.East/Radius,m.North/Radius,m.Height,at).Now;
                float ground=Ground(now);
                var late=guest.At(guest.Mouths[0],now);
                if((door.Depth>.35f)!=(ground<=45 && ground>=(ground>=Ground(now-900)?5:12)) || late.Depth!=door.Depth || late.Plug!=door.Plug)
                    throw new InvalidOperationException($"Door disagrees at {hour} h, {ground} C");
            }
            var spoil=t.Crumbs();
            Check(spoil.Ore==guest.Crumbs().Ore,$"Same doors and spoil {spoil.Ore} at {spoil.Depth} m");
            double sum=t.East+t.North+t.Area;
            foreach(var m in t.Mouths)
            {
                double x=m.East-t.East,z=m.North-t.North,r=Math.Sqrt(x*x+z*z);
                if(r is <23.99 or >28.01) throw new InvalidOperationException("Mouth off the ring");
                sum+=m.East+m.North+m.Height;
            }
            Check(t.Mouths.Length is >=8 and <=10 && t.Area is >=1500 and <=3000 && t.Grows(t.East,t.North) && !t.Grows(t.East+32,t.North),"Ring and bed");
            // Compare this number between machines.
            Debug.Log($"RELIEF town {t.East:F1} {t.North:F1} sum {sum:R}, area {t.Area:F0}, radius {t.Radius:F1}, mouths {t.Mouths.Length}, {Day(t)}");
        }

        static int Out(CellarerCrowd crowd)
        {
            int n=0;
            foreach(var s in crowd.Seats) if(!s.Under) n++;
            return n;
        }

        static float Apart(CellarerCrowd a,CellarerCrowd b)
        {
            float most=0;
            for(int i=0;i<CellarerCrowd.Most;i++)
            {
                if(a.Seats[i].Under!=b.Seats[i].Under) return 99;
                if(!a.Seats[i].Under) most=Mathf.Max(most,(a.Seats[i].At-b.Seats[i].At).magnitude);
            }
            return most;
        }

        // One evening of every Duskflake of a town in steps of two seconds: what
        // their flying costs against what the flowers of the bed give.
        static void Flakes(LifeTown town)
        {
            var swarm=new DuskflakeSwarm(town);
            var day=WorldClimate.DayAt(Ochre,town.East/Radius,town.North/Radius,town.Height,0);
            double night=day.Sunset+6*3600;
            Check(swarm.Evening(night-3*3600),"Somebody may be out three hours after sunset");
            while(!swarm.Scan(1000)) { }
            int flowers=swarm.Flowers.Count,flakes=swarm.Count;
            Check(DuskflakeSwarm.Fed(0)==0 && flowers>0 && flakes>0 && flakes<=LifeTown.Brood(town.Scraps) &&
                flakes*DuskflakeSwarm.Ration<=flowers*DuskflakeSwarm.Sugar*DuskflakeSwarm.Share+.01f,
                $"{flakes} Duskflakes on the nectar of {flowers} flowers, scraps would raise {LifeTown.Brood(town.Scraps)}");

            double dusk=swarm.Dusk,home=swarm.Home,hours=(home-dusk)/3600;
            var guest=new DuskflakeSwarm(town);
            Check(guest.Evening(home-60) && Math.Abs(guest.Dusk-dusk)<1 && Math.Abs(guest.Home-home)<15,
                $"A guest who comes at the end has the same evening, {hours:F2} h, sand from {town.Sand(dusk):F1} to {town.Sand(home):F1} C");
            while(!guest.Scan(3)) { }
            Check(town.Sand(home)>=11.9f && !swarm.Evening(home+1) && !swarm.Evening(dusk+.45*day.Length),"Nobody out below 12 C, nor at night");

            const float dt=2;
            var vent=Vector3.up*.39f;
            float air=0,worst=0,fast=0;
            int most=0,column=0,early=0,visits=0,jumps=0;
            var touched=new HashSet<int>();
            var clock=Stopwatch.StartNew();
            double thought=0;
            for(int k=0;k<flakes;k++)
            {
                float flown=0;
                var last=default(DuskflakeSwarm.Flake);
                for(double t=dusk;t<home;t+=dt)
                {
                    var f=swarm.At(k,t,vent,default);
                    if(f.Place is DuskflakeSwarm.Place.Column or DuskflakeSwarm.Place.Flying) flown+=dt;
                    if(f.Place==DuskflakeSwarm.Place.Flower && last.Place!=DuskflakeSwarm.Place.Flower)
                    {
                        // Charge the full detour at every flower, even those no beam reaches.
                        flown+=DuskflakeSwarm.Diversion;
                        visits++;
                        int near=0;
                        for(int i=1;i<flowers;i++)
                            if((swarm.Flowers[i].Heart-f.At).sqrMagnitude<(swarm.Flowers[near].Heart-f.At).sqrMagnitude) near=i;
                        if((swarm.Flowers[near].Heart-f.At).magnitude>.03f) throw new InvalidOperationException("Drinks beside a flower");
                        touched.Add(near);
                    }
                    if(f.Place is DuskflakeSwarm.Place.Flying or DuskflakeSwarm.Place.Flower && last.Place is DuskflakeSwarm.Place.Flying or DuskflakeSwarm.Place.Flower)
                    {
                        float speed=(f.At-last.At).magnitude/dt;
                        fast=Mathf.Max(fast,speed);
                        if(speed>3) jumps++;
                    }
                    last=f;
                }
                if(swarm.At(k,home-.5,vent,default).Place!=DuskflakeSwarm.Place.Below) throw new InvalidOperationException("Out when the cold comes");
                air+=flown;
                worst=Mathf.Max(worst,flown);
            }
            thought=clock.Elapsed.TotalMilliseconds;
            float Need(float seconds) => (DuskflakeSwarm.FlightHeat*seconds/3600+DuskflakeSwarm.RestHeat*(float)day.Length/3600)/DuskflakeSwarm.SugarHeat;
            float asked=(DuskflakeSwarm.FlightHeat*air/3600+flakes*DuskflakeSwarm.RestHeat*(float)day.Length/3600)/DuskflakeSwarm.SugarHeat;
            float given=flowers*DuskflakeSwarm.Sugar*DuskflakeSwarm.Share;
            Check(asked<=given && Need(worst)<=DuskflakeSwarm.Ration,
                $"With every flower lit they burn at most {asked:F0} mg of the {given:F0} mg of sugar, {air/flakes/3600:F2} h in the air each, the busiest {worst/3600:F2} h or {Need(worst):F1} mg");
            Check(jumps==0,$"No leaps between flowers, fastest {fast:F2} m/s");
            Check(touched.Count>flowers*.95f,$"{touched.Count} of {flowers} flowers visited in {visits} visits");
            for(int k=0;k<flakes;k++)
            {
                if(swarm.At(k,dusk+500,vent,default).Place==DuskflakeSwarm.Place.Column) column++;
                if(swarm.At(k,dusk+7200,vent,default).Place==DuskflakeSwarm.Place.Flower) most++;
                var a=swarm.At(k,dusk+7200,vent,default);
                var b=guest.At(k,dusk+7200,vent,default);
                if((a.At-b.At).magnitude>.05f || a.Place!=b.Place) early++;
            }
            Check(column==flakes && most>flakes/4 && early==0,$"All {column} over the chimney after sunset, {most} at flowers two hours later, the guest sees the same");
            var left=new CellarerCrowd.Beam(town.East-8,town.North,Vector2.right,30,.77f,town.Height+1.5f);
            var right=new CellarerCrowd.Beam(town.East+8,town.North,Vector2.left,30,.77f,town.Height+1.5f);
            var hostLights=new[]{left,right};
            var guestLights=new[]{right,left};
            int gathered=0;
            for(double start=dusk+2500;start<dusk+7200;start+=60)
            {
                int near=0;
                for(int k=0;k<flakes;k++)
                {
                    var end=swarm.At(k,start+20,vent,default);
                    var rest=swarm.At(k,start,vent,default);
                    if(rest.Place!=DuskflakeSwarm.Place.Flower || end.Place!=rest.Place || end.At!=rest.At) continue;
                    guest.At(k,start,vent,default);
                    bool came=false;
                    for(int step=1;step<=20;step++)
                    {
                        var a=swarm.At(k,start+step,vent,default,step<=10?hostLights:null);
                        var b=guest.At(k,start+step,vent,default,step<=10?guestLights:null);
                        if((a.At-b.At).magnitude>.05f) throw new InvalidOperationException("Lamp order changed the swarm");
                        if(step==10) came=a.Place==DuskflakeSwarm.Place.Flying && (a.At-rest.At).magnitude>1 &&
                            Mathf.Abs(Mathf.Abs(a.At.x)-6.4f)<.6f && Mathf.Abs(a.At.z)<.6f;
                        if(step==20 && (a.Place!=rest.Place || a.At!=rest.At))
                            throw new InvalidOperationException("Did not return to its flower");
                    }
                    if(came) near++;
                }
                gathered=Mathf.Max(gathered,near);
            }
            Check(gathered>=2,$"Up to {gathered} leave flowers for two lamps and return when dark");
            Debug.Log($"RELIEF flakes {thought/(flakes*(home-dusk)/dt)*1000:F3} us each");
        }

        static void Retreat(LifeTown town,double morning)
        {
            const float dt=.05f;
            var townfolk=new CellarerCrowd(town);
            townfolk.Step(morning,dt,default);
            int id=Array.FindIndex(townfolk.Seats,s=>!s.Under && s.Pitch==0 && !s.Guard);
            var at=townfolk.Seats[id].At;
            int nearest=townfolk.Nearest(at);
            var gate=town.Mouths[nearest];
            townfolk.Walker(gate.East,gate.North,morning);
            townfolk.Step(morning+dt,dt,default);
            int other=townfolk.Seats[id].refuge;
            Check(other>=0 && other!=nearest,"A foot on the closest mouth diverts a runner");
            foreach(var m in town.Mouths) townfolk.Walker(m.East,m.North,morning);
            townfolk.Step(morning+2*dt,dt,default);
            Check(townfolk.Seats[id].Mode==CellarerCrowd.Mode.Stranded,"The last retreat closes during the run");

            double hot=morning;
            while(hot<morning+90000 && town.Sand(hot)<61) hot+=300;
            if(town.Sand(hot)<61) return;
            foreach(string outcome in new[]{"shade","escape","death"})
            {
                var side=new CellarerCrowd(town,true);
                side.Step(morning,dt,default);
                int who=Array.FindIndex(side.Seats,s=>!s.Under && !s.Guard && s.Pitch==0);
                ref var runner=ref side.Seats[who];
                var shade=runner.At+Vector2.up*.5f;
                if(outcome=="shade") side.Shaded=(_,p)=>(p-shade).sqrMagnitude<.01f;
                for(int k=0;k<=910;k++)
                {
                    if(outcome!="escape" || k<880) side.Walker(town.Mouths[0].East,town.Mouths[0].North,hot);
                    side.Step(hot+k,1,default);
                    if(k==870) Check(runner.Act==FaunaAct.Stand && !runner.Under,"Still standing before the limit");
                    if(k==900 && outcome=="death") Check(runner.Mode==CellarerCrowd.Mode.Dead,"Exposed for fifteen minutes");
                }
                Check(outcome switch {
                    "shade"=>runner.Mode==CellarerCrowd.Mode.Stranded && runner.At==shade,
                    "escape"=>runner.Under,
                    _=>runner.Mode==CellarerCrowd.Mode.Dead
                },"Blocked side shaft at noon, "+outcome);
            }
        }

        // The rules of a day, an alarm and a lamp, without a scene.
        static void Lives(LifeTown town)
        {
            Check(LifeTown.Brood(0)==0 && LifeTown.Brood(.149f)==0 && LifeTown.Brood(15)==100,
                "No Duskflakes without a full ration of scraps");
            int adults=LifeTown.Brood(town.Scraps);
            Check(adults>0 && adults*.15f<=town.Scraps+.0001f && LifeTown.Brood(600)<=4000*.512*.512,
                $"Duskflakes {adults} on {town.Scraps:F2} g, bounded by scraps and block area");
            const float dt=1f/20;
            double dawn=WorldClimate.DayAt(Ochre,town.East/Radius,town.North/Radius,town.Height,0).Sunrise+49.7*3600;
            string where=$"{town.East:F0}";

            // The whole day in steps of ten seconds.
            var day=new CellarerCrowd(town);
            int most=0,hours=0,licks=0,loads=0,early=0;
            float least=99,hot=-99,low=99,far=0;
            var up=new double[CellarerCrowd.Most];
            var trip=new int[CellarerCrowd.Most];
            double longest=0;
            var clock=Stopwatch.StartNew();
            for(int k=0;k<49.7*360;k++)
            {
                double now=dawn+k*10;
                day.Step(now,10,default);
                int n=Out(day);
                float ground=town.Sand(now);
                most=Math.Max(most,n);
                bool warming=town.Warming(now);
                if(n>0) { hot=Mathf.Max(hot,ground); if(warming) low=Mathf.Min(low,ground); else least=Mathf.Min(least,ground); }
                if(town.Awake(now) && town.Awake(now-2400) && town.Awake(now+2400)) { hours++; if(n<6) early++; }
                if(!town.Awake(now) && n>0) throw new InvalidOperationException($"{n} in the open at {ground} C");
                for(int i=0;i<up.Length;i++)
                {
                    ref readonly var s=ref day.Seats[i];
                    if(s.Under) { up[i]=0; continue; }
                    // Guards relieve each other between two of these steps.
                    if(up[i]==0 || trip[i]!=s.Trip) (up[i],trip[i])=(now,s.Trip);
                    longest=Math.Max(longest,now-up[i]);
                    far=Mathf.Max(far,(s.At-day.Mouths[day.Nearest(s.At)]).magnitude);
                    if(s.Act==FaunaAct.Lick) { if(warming) licks++; }
                    if(s.Carries) { if(warming) throw new InvalidOperationException("Skins in the morning"); loads++; }
                }
            }
            Debug.Log($"RELIEF day {where}: {clock.Elapsed.TotalMilliseconds/(49.7*360):F4} ms a step, {hours/360f:F1} h at work, morning from {low:F1} C, hottest {hot:F1}, evening to {least:F1}, most {most}, below six {early} of {hours}, longest {longest:F0} s, farthest {far:F1} m");
            Check(most is >=8 and <=12 && hours>0 && early<hours/20,"Eight to twelve in the open while the ground allows it");
            Check(hot<45 && low>=5 && least>=12,"In before 45 C and before 12 C, out after the thaw");
            Check(longest<=CellarerCrowd.Longest+20 && far<=25,"Trips of 20 minutes at most within 25 m of a mouth");
            Check(licks>0 && loads>0,"They lick in the morning and carry in the evening");
            for(double h=dawn;h<dawn+49.7*3600;h+=3600)
            {
                if(town.Sand(h)<=46) continue;
                var noon=new CellarerCrowd(town);
                noon.Step(h,dt,default);
                if(Out(noon)!=0 || noon.Lid(0)<1) throw new InvalidOperationException("Somebody out at noon");
            }

            // A walker comes up from outside. A guest sees it at another frame rate
            // and a fifth of a second late.
            double morning=dawn;
            while(!town.Awake(morning) || !town.Awake(morning-3600)) morning+=600;
            Retreat(town,morning);
            var host=new CellarerCrowd(town);
            var guest=new CellarerCrowd(town);
            var gate=town.Mouths[0];
            var away=host.Mouths[0].normalized;
            double t=morning,moved=morning;
            double Stand(float d,out double north) { north=gate.North+away.y*d; return gate.East+away.x*d; }
            void Both(float d,int steps)
            {
                for(int k=0;k<steps;k++)
                {
                    t+=dt;
                    if(d>=0) { double e=Stand(d,out double n); host.Walker(e,n,moved); if(t-moved>.2) guest.Walker(e,n,moved+.2); }
                    host.Step(t,dt,default);
                    guest.Step(t,dt/2,default);
                    guest.Step(t+dt/2,dt/2,default);
                }
            }
            Both(-1,20);
            int before=Out(host);
            for(float d=40;d>25.2f;d-=1.4f*dt*4) { moved=t; Both(d,4); }
            Check(before>=8 && !host.Alarmed && Out(host)>=6,$"{before} out, none runs from 25.2 m");
            var from=new Vector2[CellarerCrowd.Most];
            var ran=new bool[CellarerCrowd.Most];
            for(int i=0;i<from.Length;i++) (from[i],ran[i])=(host.Seats[i].At,!host.Seats[i].Under && host.Seats[i].Pitch==0 && host.Seats[i].Act!=FaunaAct.Lie);
            moved=t;
            Both(24.5f,1);
            Check(host.Alarmed && host.Call==CellarerAudio.Signal.Foot,"A walker at 24.5 m is knocked for");
            for(int i=0;i<from.Length;i++)
            {
                ref readonly var s=ref host.Seats[i];
                if(ran[i] && !s.Under && s.refuge!=host.Nearest(from[i])) throw new InvalidOperationException("Not to the nearest mouth");
            }
            double began=t;
            float differ=0;
            bool Shut(CellarerCrowd c) { for(int m=0;m<c.Mouths.Length;m++) if(c.Lid(m)<1) return false; return true; }
            while(Out(host)>0 && t<began+30)
            {
                Both(24.5f,1);
                for(int i=0;i<CellarerCrowd.Most;i++)
                    if(!host.Seats[i].Under && !guest.Seats[i].Under) differ=Mathf.Max(differ,(host.Seats[i].At-guest.Seats[i].At).magnitude);
            }
            double empty=t-began;
            while((!Shut(host) || !Shut(guest)) && t<began+40) Both(24.5f,1);
            Check(empty<9 && t-began<10 && differ<1.2f,$"All down in {empty:F1} s, every lid shut in {t-began:F1} s, the guest differs by {differ:F2} m on the run");
            Both(24.5f,(int)((moved+179-t)/dt));
            Check(Shut(host) && Out(host)==0,"Shut for 179 s of quiet");
            while(Shut(host) && t<moved+200) Both(24.5f,1);
            double first=t-moved;
            while(Out(host)==0 && t<moved+260) Both(24.5f,1);
            Check(first is >=179.9 and <181,$"First lid up after {first:F1} s, first nose after {t-moved:F1} s");
            Both(24.5f,(int)(400/dt));
            var late=new CellarerCrowd(town);
            late.Step(t,dt,default);
            float with=Apart(host,guest),anew=Apart(host,late);
            Check(Out(host)>=6 && with<.05f && anew<.05f,$"{Out(host)} at work again beside him, guest within {with:F3} m, a late one within {anew:F3} m");
            moved=t;
            Both(24.4f,1);
            Check(host.Alarmed,"One more step and they run again");

            // A ship empties the town too.
            var under=new CellarerCrowd(town);
            under.Step(t,dt,default);
            under.Ship(town.East+60,town.North,town.Height+40,t);
            under.Step(t+dt,dt,default);
            Check(under.Alarmed && under.Call==CellarerAudio.Signal.Ship,"A ship at 60 m is drummed for");

            // A lamp on one at work.
            var lit=new CellarerCrowd(town);
            lit.Step(t,dt,default);
            int who=-1;
            for(int i=0;i<CellarerCrowd.Most;i++)
                if(!lit.Seats[i].Under && !lit.Seats[i].Guard && lit.Seats[i].Pitch==0 && lit.Seats[i].End-t>400) who=i;
            Check(who>=0,"Somebody to shine at");
            var at=lit.Seats[who].At;
            var lamp=new[]{new CellarerCrowd.Beam(town.East+at.x+5,town.North+at.y,Vector2.left,30,.77f)};
            float shifted=0;
            for(int k=0;k<59/dt;k++) { t+=dt; lit.Step(t,dt,lamp); shifted=Mathf.Max(shifted,(lit.Seats[who].At-at).magnitude); }
            Check(shifted<.02f && Vector2.Dot(new Vector2(Mathf.Sin(lit.Seats[who].Heading),Mathf.Cos(lit.Seats[who].Heading)),Vector2.left)>.99f,
                "Still for a minute with its back to the lamp");
            for(int k=0;k<120/dt;k++) { t+=dt; lit.Step(t,dt,lamp); }
            Check(lit.Seats[who].Mode==CellarerCrowd.Mode.Timetable && !lit.Alarmed,"Then it works on in the light");
        }

        // Open ground every four hours from sunrise.
        static string Day(LifeTown t)
        {
            double lat=t.East/Radius,lon=t.North/Radius;
            var day=WorldClimate.DayAt(Ochre,lat,lon,t.Height,0);
            int wet=LifeTown.Wet(t.East,t.North,day,out float damp);
            string line="";
            for(int h=0;h<=48;h+=4) line+=$" {day.At(day.Sunrise+h*3600):F0}";
            return $"mean {WorldClimate.Zone(Ochre,lat,lon,t.Height).Celsius:F1} high {day.High:F1} damp {damp:F2} nights {wet} of 6, day{line}";
        }

        static (double,double) Any(System.Random random) =>
            (Math.Asin(2*random.NextDouble()-1)*Radius,(2*random.NextDouble()-1)*Math.PI*Radius);

        static void Points(int seed,int points)
        {
            var clock=Stopwatch.StartNew();
            var random=new System.Random(seed);
            var count=new int[9];
            // Sand of the right mean with frost or fog, by the heat of its noon.
            var noons=new SortedDictionary<int,int>();
            for(int i=0;i<points;i++)
            {
                var (x,z)=Any(random);
                var why=LifeTown.Judge(x,z,out float h);
                count[(int)why]++;
                if(why is not (Refusal.None or Refusal.Noon)) continue;
                var day=WorldClimate.DayAt(Ochre,x/Radius,z/Radius,h,0);
                if(!LifeTown.Damp(x,z,day)) continue;
                int noon=(int)(day.High/2)*2;
                noons.TryGetValue(noon,out int had);
                noons[noon]=had+1;
            }
            string line="";
            for(int i=0;i<9;i++) line+=$" {(Refusal)i} {count[i]}";
            Debug.Log($"RELIEF seed {seed}, {points} points in {clock.Elapsed.TotalSeconds:F0} s, land {points-count[1]}:{line}");
            line="";
            foreach(var (noon,n) in noons) line+=$" {noon}:{n}";
            Debug.Log("RELIEF wet sand by noon, steps of 2 C:"+line);
        }

        static void Blocks(int seed,int blocks)
        {
            var clock=Stopwatch.StartNew();
            var random=new System.Random(seed);
            int towns=0,living=0;
            for(int i=0;i<blocks;i++)
            {
                var (x,z)=Any(random);
                if(LifeTown.At((int)Math.Floor(x/512),(int)Math.Floor(z/(2*Math.PI*Radius/LifeTown.Rows))) is not {} t) continue;
                towns++;
                if(t.Alive) living++;
                Debug.Log($"RELIEF town {t.East:F1} {t.North:F1} alive {t.Alive}, {Day(t)}");
            }
            Debug.Log($"RELIEF seed {seed}, {towns} towns, {living} living, in {blocks} blocks of the whole world, {clock.Elapsed.TotalSeconds:F0} s");
        }
    }
}
#endif
