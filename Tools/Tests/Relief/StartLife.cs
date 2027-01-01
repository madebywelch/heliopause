#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Scene-free replay. Use the field's ship projection and the herd's actual
    // warning, flight and regrouping decisions. Integrate on level open ground,
    // with each scripted position as its owner's destination after the alarm.
    public sealed partial class FaunaField
    {
        internal FaunaField() {}
        readonly Dictionary<uint,Animal> displaced=new();
        internal int launches,walkers;

        internal void Seat(uint key,int species,int seat,double x,double z)
        {
            uint id=FaunaPopulation.Identity(key,seat,0);
            if(!displaced.TryGetValue(id,out var a))
            {
                a.pose=new FaunaContact{Id=id,Herd=key,Species=species,Rank=seat,Scale=1,
                    Age=FaunaAge.Adult,East=x,North=z,Direction=Vector2.up};
                a.member=Herd.Family(key,species,seat);
            }
            (a.homeX,a.homeZ)=(x,z);
            if(Count>0) links[Count-1]=Count;
            links[Count]=-1;
            animals[Count++]=a;
        }

        internal void Replay(double shipX,double shipZ,float output,float climb,double x,double z,
            bool outside,bool dusk,float still,float seconds)
        {
            east=shipX; north=shipZ;
            velocity=Vector3.up*climb;
            avoid=ShipReach(output,velocity);
            const float dt=.2f;
            for(int step=0;step<Mathf.RoundToInt(seconds/dt);step++)
            {
                bool active=false;
                for(int i=0;i<Count;i++)
                {
                    ref var a=ref animals[i];
                    ref var p=ref a.pose;
                    var away=new Vector2((float)(p.East-x),(float)(p.North-z));
                    float d=outside?away.magnitude:float.PositiveInfinity;
                    p.Alert=Danger(in a);
                    a.shipward=p.Alert!=Vector2.zero;
                    if(p.Species==FaunaKinds.Ferndiver)
                    {
                        float light=dusk?.8f:1;
                        if(DiveNow(a.shipward,d,Dive*light,Freeze*light,2,float.PositiveInfinity) && a.stood<=0)
                        {
                            if(a.shipward) launches++; else walkers++;
                            a.way=a.shipward?p.Alert:away.normalized;
                            // Middle of the three cover distances. Wait behind cover.
                            a.stood=Refuge/8.2f+16+20*Herd.Vigilance(p.Id^0x51u);
                        }
                        a.down=d<Freeze*light && still<45;
                    }
                    else if(!a.shipward && d<(still>12?2.5f:FaunaTemper.Of(p.Species).Leave*(a.member.Running?1.35f:1)))
                        p.Alert=away.normalized;
                    active|=p.Alert!=Vector2.zero || a.down || a.stood>0 || displaced.ContainsKey(p.Id);
                }
                if(!active) break;
                herd.Prepare(this,dt);
                for(int i=0;i<Count;i++)
                {
                    ref var a=ref animals[i];
                    ref var p=ref a.pose;
                    ref var m=ref a.member;
                    var home=new Vector2((float)(a.homeX-p.East),(float)(a.homeZ-p.North));
                    var temper=FaunaTemper.Of(p.Species);
                    bool ran=m.Running;
                    m.Running=m.Feeding=false;
                    m.Goal=default;
                    m.Pace=0;
                    if(p.Species==FaunaKinds.Ferndiver)
                    {
                        if(a.stood>0)
                        {
                            if(a.stood>16+20*Herd.Vigilance(p.Id^0x51u)) { m.Goal=10*a.way; m.Pace=8.2f; }
                            a.stood=Mathf.Max(0,a.stood-dt);
                        }
                        else if(!a.down) { m.Goal=home; m.Pace=1.7f; }
                    }
                    else if(herd.Alarmed(ref m,in p,i,dt,p.Alert,temper.Sprint))
                    {
                        if(!ran && m.Running && p.Alert!=Vector2.zero)
                        {
                            if(a.shipward) launches++; else walkers++;
                        }
                    }
                    else if(!herd.Gather(ref m,in p,i,dt,home,temper.Walk,temper.Space,false) && m.returnDelay<=0)
                    {
                        if(home.magnitude>1) { m.Goal=home; m.Pace=temper.Walk; }
                        else herd.Feed(ref m,this,i,in p,home,true,p.Direction*Forage.Reach(p.Species),temper.Walk,dt);
                    }
                    var move=Vector2.ClampMagnitude(m.Goal,m.Pace*dt);
                    p.East+=move.x; p.North+=move.y;
                    p.Speed=move.magnitude/dt;
                    if(p.Speed>0) p.Direction=move.normalized;
                    p.Feeding=m.Feeding;
                    displaced[p.Id]=a;
                }
            }
            for(int i=0;i<Count;i++)
            {
                ref var a=ref animals[i];
                if((a.pose.Species==FaunaKinds.Ferndiver || a.pose.Feeding) && a.stood<=0 && !a.down && a.member.returnDelay<=0 && !a.member.Running &&
                    DistanceSq(a.pose.East-a.homeX,a.pose.North-a.homeZ)<1.01f) displaced.Remove(a.pose.Id);
            }
        }

        internal void BeginSample() => Count=0;

        internal void CheckReturn()
        {
            Seat(122,FaunaKinds.Ferndiver,0,13,0);
            Replay(0,0,.045f,0,0,0,false,false,0,4);
            if(this[0].East<30) throw new Exception("No dive away from idle Swift");
            BeginSample();
            launches=0;
            // Three adults beside an idling Swift, then quiet, with turf at home.
            for(int i=0;i<3;i++) Seat(123,FaunaKinds.Reedhart,i,13,(i-1)*5);
            Replay(0,0,.045f,0,0,0,false,false,0,4);
            if(launches==0 || this[1].East<=15) throw new Exception("No response to ignition");
            for(int t=1;t<=120;t++)
            {
                Replay(0,0,0,0,0,0,false,false,0,1);
                if(!this[1].Feeding) continue;
                Debug.Log($"RELIEF Fleeing Reedhart feeding within {t}s of shutdown");
                return;
            }
            throw new Exception("No return to grazing");
        }
    }

    // Who can be seen on the first walk of a new journey? Sample evenly across
    // the list, by day and at dusk, on the herds' own script. Times are those of
    // the blind play hp-dxycy: iron, the shelter beside the ship, a flight that
    // counts for nothing, then the graphite.
    public static class StartLife
    {
        const float Sight=150,Step=4,Length=1200,Stroll=2;
        static readonly Dictionary<(int,int),List<Crag>> tiles=new();

        static double Gap(double e,double n,double x,double z) => Math.Sqrt((e-x)*(e-x)+(n-z)*(n-z));

        static List<Crag> Rocks(int i,int j)
        {
            if(!tiles.TryGetValue((i,j),out var tile)) { CragRule.Lay(i,j,tile=new()); tiles[(i,j)]=tile; }
            return tile;
        }

        static readonly FloraHistory woods=new();
        static readonly Dictionary<(int,int),List<FloraField.StandingTrunk>> trunks=new();
        const double Plot=10;
        static (int,int) PlotAt(double e,double n) => ((int)Math.Floor(e/Plot),(int)Math.Floor(n/Plot));

        static void Plant(double e,double n)
        {
            var found=new List<FloraField.StandingTrunk>();
            FloraField.SolidTrunks(0,e,n,Sight+20,woods,(_,a,b,r)=>
            {
                foreach(var c in Rocks((int)Math.Floor(a/CragRule.Side),(int)Math.Floor(b/CragRule.Side)))
                    if(Gap(a,b,c.east,c.north)<r+c.Reach) return true;
                return false;
            },found);
            foreach(var t in found)
            {
                var plot=PlotAt(t.East,t.North);
                if(!trunks.TryGetValue(plot,out var list)) trunks[plot]=list=new();
                if(!LandingSite.Clear(t.East,t.North,t.Radius) && !list.Exists(o=>o.East==t.East && o.North==t.North)) list.Add(t);
            }
        }

        // Ground, rock, trunks with half a metre of leaves, and ferns where the
        // line runs low. Twelve metres of full fern hide whatever stands in them.
        static bool Seen(double e,double n,double x,double z,float tall)
        {
            double far=Gap(e,n,x,z);
            if(far<2) return true;
            float from=IntactHeight(e,n)+1.7f,to=IntactHeight(x,z)+tall,fern=0;
            double ux=(x-e)/far,uz=(z-n)/far;
            int steps=Math.Max(2,(int)(far/4));
            for(int i=1;i<steps;i++)
            {
                double t=i/(double)steps,a=e+(x-e)*t,b=n+(z-n)*t;
                float line=from+(to-from)*(float)t,ground=IntactHeight(a,b);
                if(ground>line) return false;
                if(line-ground<.7f)
                {
                    fern+=Habitat.Sample(a,b,ground,Vector3.up).Abundance(1)*(float)far/steps;
                    if(fern>12) return false;
                }
                foreach(var c in Rocks((int)Math.Floor(a/CragRule.Side),(int)Math.Floor(b/CragRule.Side)))
                    if(c.height+c.High>line && Gap(a,b,c.east,c.north)<c.Reach*.7f) return false;
                var (pi,pj)=PlotAt(a,b);
                for(int u=-1;u<=1;u++)
                for(int v=-1;v<=1;v++)
                {
                    if(!trunks.TryGetValue((pi+u,pj+v),out var list)) continue;
                    foreach(var w in list)
                    {
                        double along=(w.East-e)*ux+(w.North-n)*uz;
                        if(along>1 && along<far-1 && w.Top>line && Math.Abs((w.East-e)*uz-(w.North-n)*ux)<w.Radius+.5) return false;
                    }
                }
            }
            return true;
        }

        static (double e,double n) Ore(double east,double north,Matter kind)
        {
            var veins=new List<Lode>();
            PulseVeins.Search(0,east,north,ShipType.Swift.OreRange,veins);
            double best=double.MaxValue;
            var at=(east,north);
            foreach(var body in veins)
                if(body.ore==kind && PulseVeins.Outcrop(0,body,out var x,out var z) && Gap(x,z,east,north) is var d && d<best) (best,at)=(d,(x,z));
            return at;
        }

        // Where the player is, and false while he sits in the ship.
        static bool Eye(double e,double n,(double e,double n) iron,(double e,double n) graphite,float t,out double x,out double z)
        {
            (double,double) Go((double e,double n) a,(double e,double n) b,float since)
            {
                double far=Gap(a.e,a.n,b.e,b.n),k=far<.1?1:Math.Clamp(since*Stroll/far,0,1);
                return (a.e+(b.e-a.e)*k,a.n+(b.n-a.n)*k);
            }
            (double e,double n) ramp=(e+7.2,n-4.1),shelter=(e+20,n-8);
            float there=12+(float)Gap(ramp.e,ramp.n,iron.e,iron.n)/Stroll+60;
            double way=Gap(e,n,graphite.e,graphite.n);
            bool near=way<150;
            (x,z)=t<there?Go(ramp,iron,t-12):t<480?Go(iron,shelter,t-there):
                near?Go(shelter,graphite,t-480):
                Go((graphite.e+(e-graphite.e)*30/way,graphite.n+(n-graphite.n)*30/way),graphite,t-780);
            return near || t<420 || t>=780;
        }

        static double Dusk(double e,double n)
        {
            double r=LifeLand.Radius(0);
            float last=-1;
            for(double t=0;t<1e6;t+=60)
            {
                float y=SolarSystem.Surface(0,e/r,n/r,0,t).Direction.y;
                if(last>.06f && y<=.06f) return t;
                last=y;
            }
            return 0;
        }

        public static void Run()
        {
            try
            {
                World=0;
                Fleet.Select(ShipType.Swift);
                ReliefMap.Use(LandingSite.PreviewTerrain);
                LifeAtlas.Forget();
                using var csv=File.CreateText(Path.Combine(Environment.GetEnvironmentVariable("OUT")??".","start-life.csv"));
                csv.WriteLine("start,east,north,hour,sun,iron,graphite,seconds,kinds,nearest,nearestKind,herds1200,towns300,wooded,reedhartGround,reedhartGroundIfOpen,inLanding,frightSeconds,shipFlights,pilotFlights");
                int day=0,dusk=0,liveDay=0,liveDusk=0;
                new FaunaField().CheckReturn();
                var surveyed=new HashSet<uint>();
                var census=new SortedDictionary<int,(int herds,int heads)>();
                var list=LandingSite.Clearings;
                int counted=0;
                var watch=System.Diagnostics.Stopwatch.StartNew();
                int samples=Math.Min(24,list.Length);
                for(int sample=0;sample<samples;sample++)
                {
                    int index=sample*list.Length/samples;
                    counted++;
                    var (e,n)=((double)list[index].x,(double)list[index].z);
                    tiles.Clear();
                    LifeAtlas.Tick(e,n,float.PositiveInfinity);
                    var homes=new List<HerdHome>();
                    int towns=0,wood=0,fit=0,fitOpen=0;
                    Span<LifeSite> sites=stackalloc LifeSite[8];
                    for(int a=-1;a<=1;a++)
                    for(int b=-1;b<=1;b++)
                    {
                        uint deme=LifeAtlas.DemeAt(e+a*LifeAtlas.Breadth,n+b*LifeAtlas.Breadth);
                        homes.AddRange(LifeAtlas.Herds(deme));
                        if(surveyed.Add(deme)) foreach(var h in LifeAtlas.Herds(deme))
                        {
                            var (herds,heads)=census.GetValueOrDefault(h.species);
                            census[h.species]=(herds+1,heads+h.seats);
                        }
                        int count=LifeAtlas.Colonies(deme,sites);
                        for(int i=0;i<count;i++) if(Gap(sites[i].East,sites[i].North,e,n)<300) towns++;
                    }
                    for(int i=0;i<64;i++)
                    {
                        double a=i*2.399963,r=150*Math.Sqrt((i+.5)/64);
                        LifeLand.Sample(e+r*Math.Sin(a),n+r*Math.Cos(a),out var g);
                        if(g.Canopy>.25f) wood++;
                        if(LifeNiche.Allowed(FaunaKinds.Reedhart,0,in g)) fit++;
                        g.Canopy=0;
                        if(LifeNiche.Allowed(FaunaKinds.Reedhart,0,in g)) fitOpen++;
                    }
                    var iron=Ore(e,n,Matter.Iron);
                    var graphite=Ore(e,n,Matter.Graphite);
                    trunks.Clear();
                    Plant(e,n);
                    Plant(graphite.e,graphite.n);
                    for(int hour=0;hour<2;hour++)
                    {
                        double start=hour==0?0:Dusk(e,n),nearest=double.MaxValue;
                        string who="none";
                        var kinds=new SortedDictionary<string,float>();
                        float seconds=0,live=0,still=0;
                        var field=new FaunaField();
                        double lastX=e,lastZ=n;
                        bool flight=Gap(e,n,graphite.e,graphite.n)>=150;
                        Eye(e,n,iron,graphite,780,out double padX,out double padZ);
                        bool landing=false;
                        for(float t=0;t<Length;t+=Step)
                        {
                            bool outside=Eye(e,n,iron,graphite,t,out var x,out var z);
                            double now=start+t;
                            bool any=false,visible=false;
                            still=outside && Gap(x,z,lastX,lastZ)<.1?still+Step:0;
                            (lastX,lastZ)=(x,z);
                            // Swift starts parked. On the long route, idle for one
                            // sample, lift, then descend at the graphite stop.
                            float output=flight?t==420?.045f:t==424 || t==776?1:0:0;
                            float climb=t==424?12:t==776?-12:0;
                            bool landed=flight && t>=776;
                            foreach(var h in homes)
                            {
                                if(!LifeScript.Where(h,now,out var plan) || Gap(plan.East,plan.North,e,n)>2400) continue;
                                double middle=Gap(plan.East,plan.North,x,z);
                                string name=FaunaField.AnimalName(h.species);
                                if(outside && h.species!=FaunaKinds.Ferndiver && middle<nearest) (nearest,who)=(middle,name);
                                if(middle>Sight+120 && Gap(plan.East,plan.North,e,n)>160 && !(flight && t==776 && Gap(plan.East,plan.North,padX,padZ)<270)) continue;
                                bool shown=false;
                                bool reacts=h.species is FaunaKinds.Reedhart or FaunaKinds.Ferndiver;
                                field.BeginSample();
                                for(int seat=0;seat<h.seats;seat++)
                                {
                                    if(!FaunaPopulation.Occupant(h.key,h.species,seat,LifeClock.Year(h.key,now)).Lives) continue;
                                    LifeScript.Stand(h,seat,now,out double ae,out double an,out _,out _);
                                    // A pair of the wood walks its border. See DecideShy.
                                    if(h.species==FaunaKinds.Ferndiver)
                                    {
                                        ref readonly var bed=ref h.summer.sites[HerdHome.Bed];
                                        FaunaField.ShyPlan(h.key,seat,bed.East,bed.North,now,3,out double se,out double sn,out var does);
                                        if(does is not (FaunaAct.Graze or FaunaAct.Lie)) (ae,an)=(se,sn);
                                    }
                                    if(reacts) field.Seat(h.key,h.species,seat,ae,an);
                                    landing|=t<60 && Math.Abs(ae-e)<12 && Math.Abs(an-n-3)<26;
                                    if(!outside || shown || Gap(ae,an,x,z)>Sight) continue;
                                    shown=Seen(x,z,ae,an,Mathf.Max(.4f,FaunaField.AnimalSize(h.species).y*.7f));
                                }
                                if(!reacts) visible|=shown;
                                else
                                {
                                    field.Replay(landed?padX:e,landed?padZ:n,output,flight?climb:0,x,z,outside,hour==1,still,Step);
                                    for(int i=0;outside && !visible && i<field.Count;i++)
                                    {
                                        var p=field[i];
                                        if(Gap(p.East,p.North,x,z)<=Sight)
                                            visible=Seen(x,z,p.East,p.North,Mathf.Max(.4f,FaunaField.AnimalSize(h.species).y*.7f));
                                    }
                                }
                                if(!shown) continue;
                                any=true;
                                kinds[name]=kinds.GetValueOrDefault(name)+Step;
                            }
                            if(any) seconds+=Step;
                            if(visible) live+=Step;
                        }
                        if(live>=10) { if(hour==0) liveDay++; else liveDusk++; }
                        if(seconds>=10) { if(hour==0) day++; else dusk++; }
                        double radius=LifeLand.Radius(0);
                        float sun=Mathf.Asin(SolarSystem.Surface(0,e/radius,n/radius,0,start).Direction.y)*Mathf.Rad2Deg;
                        int close=homes.Count(h=>h.species!=FaunaKinds.Ferndiver && LifeScript.Where(h,start,out var p) && Gap(p.East,p.North,e,n)<1200);
                        string row=FormattableString.Invariant($"{index+1},{e},{n},{(hour==0?"day":"dusk")},{sun:F0},{Gap(iron.e,iron.n,e,n):F0},{Gap(graphite.e,graphite.n,e,n):F0},{seconds:F0},{string.Join(" ",kinds.Select(k=>$"{k.Key}:{k.Value:F0}"))},{nearest:F0},{who},{close},{towns},{wood/64f:F2},{fit/64f:F2},{fitOpen/64f:F2},{landing},{live:F0},{field.launches},{field.walkers}");
                        csv.WriteLine(row);
                        Debug.Log("RELIEF "+row);
                    }
                }
                Debug.Log($"RELIEF census of {surveyed.Count} squares: "+string.Join(", ",census.Select(c=>$"{FaunaField.AnimalName(c.Key)} {c.Value.herds} herds {c.Value.heads} seats")));
                Debug.Log($"RELIEF seen ten seconds or more, of {counted}: day {day}, dusk {dusk}, with fright day {liveDay}, dusk {liveDusk}, in {watch.Elapsed.TotalSeconds:F0} s");
                Debug.Log("PASS completed");
            }
            finally { GroundLedger.Release(); ReliefMap.Use(0); LifeAtlas.Forget(); }
        }
    }
}
#endif
