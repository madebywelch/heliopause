#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using static Heliopause.FaunaKinds;
using Debug=UnityEngine.Debug;
using Random=System.Random;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        // Where a distant animal was last drawn. False while it acts or hides.
        internal bool Drawn(uint herd,int seat,out double e,out double n)
        {
            (e,n)=(0,0);
            var b=Find(herd);
            if(b==null || b.acts || b.hidden || !b.alive[seat] || !b.firm[seat]) return false;
            (e,n)=(b.east[seat],b.north[seat]);
            return true;
        }
        // Count the distant herds even when the camera faces away from them.
        internal int LandingAnimals()
        {
            int total=Count;
            foreach(var t in troupes)
                if(!t.acts && t.known && !t.hidden && t.distance<=View) total+=t.living;
            return total;
        }
        internal string Bands()
        {
            var text="";
            foreach(var t in troupes) text+=$"{t.home.species}:{t.living} at {t.distance:F0} m{(t.acts?" acting":t.hidden?" hidden":"")}, ";
            return text;
        }
        internal int Staged(uint herd) { int n=0; for(int i=0;i<Count;i++) if(animals[i].pose.Herd==herd) n++; return n; }
        internal void Slay(uint id) => Collapse(Live(id),Vector2.right,new Contact{speed=6,time=1,normal=Vector3.right},.05f);
        // The surface under a distant hoof, with the eye at a place of the test's choosing.
        internal float Tread(double e,double n) { Tread(e,n,out float y,out _); return y; }
    }

    public readonly partial struct LandingSite
    {
        internal static void Restore(in LandingSite site) => Current=site;
    }

    // Who lives where, and whether a visitor who comes back finds them again.
    public static partial class RunChecks
    {
        static readonly string[] Names={"Reedhart","Sailback","Tidecrown","Frostback","Riftstalker","Ledgehorn","Stonepip","Ferndiver","Galekite","Lowmane"};

        // Seed a survey anywhere between the polar circles.
        static uint Somewhere(Random random) =>
            LifeAtlas.DemeAt((random.NextDouble()-.5)*.9*Math.PI*LifeLand.Radius(OceanWorld.World),(random.NextDouble()-.5)*2*Math.PI*LifeLand.Radius(OceanWorld.World));

        static bool Near(double e,double n,float reach,int probes,Func<double,double,bool> found)
        {
            for(int i=0;i<probes;i++)
            {
                double a=i*2.399963,r=reach*Math.Sqrt((i+.5)/probes);
                if(found(e+r*Math.Sin(a),n+r*Math.Cos(a))) return true;
            }
            return false;
        }

        // A few square metres where the climate would allow one more shrub are not a
        // wood. Ask for one that reaches at least five metres to some side.
        static bool Wood(double e,double n)
        {
            bool Thick(double x,double z) { LifeLand.Sample(x,z,out var g); return g.Canopy>.20f; }
            return Thick(e,n) && (Thick(e+5,n) || Thick(e-5,n) || Thick(e,n+5) || Thick(e,n-5));
        }

        // Mean cover within eight metres.
        static float Under(double e,double n)
        {
            float sum=0;
            for(int i=0;i<8;i++) { LifeLand.Sample(e+8*Math.Sin(i*Math.PI/4),n+8*Math.Cos(i*Math.PI/4),out var g); sum+=g.Canopy/8; }
            return sum;
        }

        // The rules in words, written a second time and apart from the table that
        // the game uses. A site is held to all of them, a body only to those that a
        // few steps cannot excuse.
        static string Breach(int species,double e,double n,LifeStation? site)
        {
            LifeLand.Sample(e,n,out var g);
            int world=OceanWorld.World;
            bool place=site.HasValue;
            switch(species)
            {
                case Reedhart:
                    if(world!=0) return "off Vesper";
                    if(g.Temperature is <.36f or >.77f) return "wrong climate";
                    // A body may pass under the outermost trees, but not go in among them.
                    if(g.Canopy>.5f && (place || Under(e,n)>.5f)) return "in a wood";
                    if(g.Water<(place?0:-.7f)) return "in the sea"; // Drinkers wet their feet
                    if(g.Slope>(place?20:45)) return "on a steep";
                    if(place && (g.Moisture<.44f || g.Life>45 || g.Bedrock>.35f)) return "on dry, high or stony ground";
                    break;
                case Sailback:
                    if(world!=1) return "off Ochre";
                    if(g.Temperature<.48f || g.Frost>.03f) return "in the cold";
                    if(Near(e,n,60,40,Wood)) return "within 60 m of a wood";
                    if(g.Slope>(place?15:45)) return "on a steep";
                    if(place && g.Moisture>.62f) return "on wet ground";
                    if(g.Water<0) return "in the sea";
                    break;
                case Lowmane:
                    if(world!=2 || g.Mean is < -7.1f or >.1f || g.Water<0) return "off the cold rim";
                    if(site==LifeStation.Feed && Math.Max(g.Cushion,g.Lichen)<=0) return "no forage";
                    break;
                case Tidecrown:
                    if(world!=2) return "off Lumen";
                    if(g.Water is <-1.1f or >12) return "away from the flats";
                    if(g.Slope>(place?10:45)) return "on a steep";
                    if(g.Canopy>.45f) return "in a wood";
                    if(place && site==LifeStation.Feed && g.Water>.05f) return "feeding on dry land";
                    break;
                case Frostback:
                    if(world==1 || g.Frost<(world==3?.55f:.65f)) return "in the warmth";
                    if(g.Canopy>.35f) return "in a wood";
                    if(g.Slope>(place?15:45) || g.Water<(place?0:-.7f)) return "on a steep or in the sea";
                    break;
                case Ledgehorn:
                    if(world is not (0 or 3)) return "off its worlds";
                    if(g.Water<0) return "in the sea";
                    if(site==LifeStation.Salt) break;
                    if(place && g.Slope<25) return "on a meadow";
                    if(place && !Near(e,n,62,160,(x,z)=>LifeLand.Slope(x,z)>39)) return "far from a crag";
                    if(g.Canopy>.35f) return "in a wood";
                    break;
                case Ferndiver:
                    if(world is not (0 or 2)) return "off its worlds";
                    if(!Near(e,n,40,24,(x,z)=>{ LifeLand.Sample(x,z,out var w); return w.Canopy>.5f; })) return "far from cover";
                    if(g.Slope>(place?25:32) || g.Water<0) return "on a steep or in the sea";
                    break;
                case Stonepip:
                    if(g.Soil<.45f || g.Slope is <3 or >25 || g.Canopy>.3f || g.Water<2) return "in ground that holds no burrow";
                    break;
                case Galekite:
                    if(world==2 || g.Slope<45) return "off its cliff";
                    break;
                case Riftstalker:
                    if(g.Water<0 || g.Slope>45) return "on a steep or in the sea";
                    if(site==LifeStation.Den && (g.Bedrock<.45f || g.Slope<15)) return "in a den without rock";
                    break;
            }
            return null;
        }

        // Every site, and every animal at random hours of random years.
        [EcologyCheck]
        static void Placement(Expedition game)
        {
            const int Wanted=100000;
            int original=OceanWorld.World;
            LifeNiche.Unseen=true;
            var sites=new LifeSite[24];
            try
            {
                for(int world=0;world<OceanWorld.PlanetCount;world++)
                {
                    OceanWorld.World=world;
                    var random=new Random(9100+world);
                    var share=new int[Count];
                    var herds=new int[Count];
                    int tested=0,demes=0,lived=0,travel=0,large=0;
                    float fertile=0;
                    void Hold(int species,double e,double n,LifeStation? site)
                    {
                        tested++;
                        string wrong=Breach(species,e,n,site);
                        if(wrong!=null) throw new InvalidOperationException($"{Names[species]} {wrong} on {OceanWorld.Name(world)} at {e:F0}, {n:F0}, {(site?.ToString()??"body")}");
                    }
                    for(;tested<Wanted;demes++)
                    {
                        uint deme=Somewhere(random);
                        LifeAtlas.Survey(deme);
                        fertile+=LifeAtlas.Fertile(deme);
                        var here=LifeAtlas.Herds(deme);
                        if(here.Count>0) lived++;
                        foreach(var h in here)
                        {
                            herds[h.species]++;
                            if(h.species<=Frostback) { large++; if(h.Travels) travel++; }
                            int n=LifeAtlas.Sites(h.key,sites);
                            for(int i=0;i<n;i++) Hold(h.species,sites[i].East,sites[i].North,sites[i].Kind);
                            for(int k=0;k<(h.species==Ferndiver?8:60);k++)
                            {
                                int seat=random.Next(h.seats);
                                double now=random.NextDouble()*2e6;
                                if(!FaunaPopulation.Occupant(h.key,h.species,seat,LifeClock.Year(h.key,now)).Lives) continue;
                                LifeScript.Stand(h,seat,now,out double e,out double m,out _,out _);
                                share[h.species]++;
                                Hold(h.species,e,m,null);
                            }
                        }
                        int c=LifeAtlas.Colonies(deme,sites);
                        for(int i=0;i<c;i++) { Hold(Stonepip,sites[i].East,sites[i].North,LifeStation.Refuge); herds[Stonepip]++; }
                        c=LifeAtlas.Cliffs(deme,sites);
                        for(int i=0;i<c;i++) { Hold(Galekite,sites[i].East,sites[i].North,LifeStation.Refuge); herds[Galekite]++; }
                    }
                    var text="";
                    for(int s=0;s<Count;s++) if(herds[s]>0) text+=$" {Names[s]} {herds[s]/(float)demes:F2},";
                    Check(true,$"{OceanWorld.Name(world)}: {tested} sites and animals, none out of place. Herds to a square of 4 km2:{text} squares without life {100-100f*lived/demes:F0}%, {100f*travel/Math.Max(1,large):F0}% of large herds travel. {100*fertile/demes:F0}% of the ground suits a large grazer, the rest stays empty");
                }
            }
            finally { OceanWorld.World=original; LifeNiche.Unseen=false; LifeAtlas.Forget(); }
        }

        static ulong Print(uint deme,double now)
        {
            ulong mark=1469598103934665603;
            void Mix(double x) => mark=unchecked((mark^(ulong)BitConverter.DoubleToInt64Bits(x))*1099511628211);
            foreach(var h in LifeAtlas.Herds(deme))
            {
                Mix(h.key); Mix(h.species); Mix(h.length);
                for(int s=0;s<h.seats;s+=3) { LifeScript.Stand(h,s,now,out double e,out double n,out float a,out var act); Mix(e); Mix(n); Mix(a); Mix((int)act); }
            }
            return mark;
        }

        [EcologyCheck]
        static void Repeatable(Expedition game)
        {
            int original=OceanWorld.World;
            double clock=BinarySystem.Time;
            try
            {
                int same=0,herds=0;
                for(int world=0;world<OceanWorld.PlanetCount;world++)
                {
                    OceanWorld.World=world;
                    var random=new Random(31+world);
                    var demes=new uint[14];
                    for(int i=0;i<demes.Length;i++) demes[i]=Somewhere(random);
                    // Two neighbours either side of the date line, reached from both turns.
                    double half=Math.PI*LifeLand.Radius(world);
                    demes[0]=LifeAtlas.DemeAt(5000,half-10);
                    demes[1]=LifeAtlas.DemeAt(5000,-half+10);
                    if(LifeAtlas.DemeAt(5000,half-10)!=LifeAtlas.DemeAt(5000,-half-10) || LifeAtlas.DemeAt(5000,-half+10)!=LifeAtlas.DemeAt(5000,half+10) || demes[0]==demes[1])
                        throw new InvalidOperationException("The date line cuts a square");
                    LifeAtlas.Forget();
                    var first=new ulong[demes.Length];
                    for(int i=0;i<demes.Length;i++) { LifeAtlas.Survey(demes[i]); first[i]=Print(demes[i],123456); herds+=LifeAtlas.Herds(demes[i]).Count; }
                    LifeAtlas.Forget();
                    for(int i=demes.Length-1;i>=0;i--)
                    {
                        // Ask for other times in between, and spread the survey over slices.
                        var (e,n)=LifeAtlas.Heart(demes[i]);
                        for(int k=0;k<4000000 && !LifeAtlas.Ready(demes[i]);k++) LifeAtlas.Tick(e,n,0);
                        Print(demes[i],777);
                        if(Print(demes[i],123456)!=first[i]) throw new InvalidOperationException($"Square {demes[i]:x} on {OceanWorld.Name(world)} depends on the order of questions");
                        same++;
                    }
                }
                Check(herds>30,$"{same} squares with {herds} herds give the same answer in any order, in slices, and across the date line");
                OceanWorld.World=0;
                var shared=new BinarySystem.CrewClock();
                shared.Start(5000,10);
                for(double t=10;t<=70;t+=.05) { shared.Observe(5000+t-10,t); BinarySystem.Follow(shared,t); }
                uint herd=LifeAtlas.DemeAt(100,100)|1;
                var life=LifeClock.Season(herd,LifeClock.Now,out float through);
                BinarySystem.Reset(5060);
                Check(LifeClock.Season(herd,LifeClock.Now,out float solo)==life && Mathf.Abs(solo-through)<1e-3f,"a crew and a lone pilot read the same season from the same clock");
            }
            finally { OceanWorld.World=original; BinarySystem.Reset(clock); LifeAtlas.Forget(); }
        }

        [EcologyCheck]
        static void Generations(Expedition game)
        {
            int original=OceanWorld.World;
            OceanWorld.World=0;
            try
            {
                Span<FaunaPopulation.Life> lives=stackalloc FaunaPopulation.Life[FaunaPopulation.MaxFamily];
                Span<int> last=stackalloc int[FaunaPopulation.MaxFamily];
                for(int species=0;species<Count;species++)
                {
                    if(species is Stonepip or Galekite or Lowmane) continue; // Vesper's short birth season
                    int seats=FaunaPopulation.Seats(species),low=seats,births=0,early=0,herds=species==Riftstalker?1:2,first=species switch {Riftstalker=>64,Ferndiver=>16,Ledgehorn=>9,_=>1};
                    double sum=0;
                    int count=0,hunted=0,dead=0;
                    for(uint deme=0;deme<60;deme++)
                    for(int h=0;h<herds;h++)
                    {
                        uint herd=(deme*61+7)<<19|(2048+deme)<<7|(uint)(first+h);
                        last.Fill(-1);
                        for(int step=0;step<40*32;step++)
                        {
                            double year=70+step/32d;
                            int living=FaunaPopulation.Living(herd,species,LifeClock.At(herd,year),lives);
                            low=Math.Min(low,living);
                            sum+=living;
                            count++;
                            for(int s=0;s<seats;s++)
                            {
                                if(!lives[s].Lives || lives[s].Year==last[s]) continue;
                                last[s]=lives[s].Year;
                                if(step==0) continue;
                                births++;
                                dead++;
                                if(lives[s].Cause==LifeCause.Hunter) hunted++;
                                if(LifeClock.SeasonOf(lives[s].Birth,out float through)!=LifeSeason.Birth) throw new InvalidOperationException($"{Names[species]} born in {LifeClock.SeasonOf(lives[s].Birth,out _)}");
                                if((lives[s].Birth-Math.Floor(lives[s].Birth)-1/6d)*LifeClock.YearSeconds is >=630 and <=1230) early++;
                                if(year-lives[s].Birth>1/32d+1e-9) throw new InvalidOperationException($"{Names[species]} seat {s} appears at the age of {year-lives[s].Birth:F2} years");
                                if(!FaunaPopulation.Mother(herd,species,s,lives[s].Year,out _,out int cow,out int born) ||
                                    (lives[s].Year-born)/FaunaPopulation.Of(species).Life is <.2f or >.8f) throw new InvalidOperationException($"{Names[species]} seat {s} born without a grown mother in {lives[s].Year}");
                            }
                        }
                    }
                    Check(low>=.45f*seats && early>.78f*births,$"{Names[species]} herds hold {low} to {seats} of {seats} seats over 40 years, mean {sum/count:F1}. {births} births, every one beside a mother, {100f*early/births:F0}% within ten minutes. {100f*hunted/dead:F0}% end by a hunter");
                }
                var p=new FaunaContact{Herd=7u<<19|2051u<<7|1};
                double Cost(double now)
                {
                    var watch=Stopwatch.StartNew();
                    int n=0;
                    for(int i=0;i<4000;i++) { p.Seat=(byte)(i%14); if(FaunaPopulation.Profile(ref p,now+i)) n++; }
                    return watch.Elapsed.TotalMilliseconds/4;
                }
                Cost(0);
                double soon=Math.Min(Cost(0),Cost(9)),late=Math.Min(Cost(1e6*LifeClock.YearSeconds),Cost(1e6*LifeClock.YearSeconds+9));
                Check(late<1.6*soon,$"a profile costs {soon:F1} us in the first year and {late:F1} us after a million");
            }
            finally { OceanWorld.World=original; }
        }

        [EcologyCheck]
        static void Walks(Expedition game)
        {
            int original=OceanWorld.World;
            LifeNiche.Unseen=true;
            try
            {
                int herds=0,paths=0,open=0,thirsty=0,cold=0,icy=0;
                float fastest=0;
                double farthest=0;
                string who="";
                for(int world=0;world<OceanWorld.PlanetCount;world++)
                {
                    OceanWorld.World=world;
                    var random=new Random(77+world);
                    for(int d=0;d<16;d++)
                    {
                        uint deme=Somewhere(random);
                        LifeAtlas.Survey(deme);
                        var heart=LifeAtlas.Heart(deme);
                        foreach(var h in LifeAtlas.Herds(deme))
                        {
                            if(h.species==Ferndiver && random.Next(4)>0) continue;
                            herds++;
                            bool drinks=h.summer.sites[HerdHome.Water].Kind==LifeStation.Water || h.winter.sites[HerdHome.Water].Kind==LifeStation.Water;
                            if(h.species==Reedhart) { thirsty++; if(drinks) open++; }
                            if(h.species==Frostback) { cold++; if(drinks) icy++; }
                            if(h.Travels)
                            {
                                paths++;
                                if(h.route.Length>12) throw new InvalidOperationException("A path with too many turns");
                                for(int i=1;i<h.route.Length;i++)
                                {
                                    var (a,b)=(h.route[i-1],h.route[i]);
                                    int steps=(int)(Math.Sqrt((b.east-a.east)*(b.east-a.east)+(b.north-a.north)*(b.north-a.north))/9)+1;
                                    for(int k=0;k<=steps;k++)
                                    {
                                        LifeLand.Sample(a.east+(b.east-a.east)*k/steps,a.north+(b.north-a.north)*k/steps,out var g);
                                        if(g.Water<(h.species==Tidecrown?-.95f:0) || g.Slope>(h.species==Ledgehorn?60:26)) throw new InvalidOperationException($"The path of {Names[h.species]} {h.key:x} crosses {(g.Water<0?"water":$"{g.Slope:F0} degrees")}");
                                    }
                                }
                            }
                            double start=random.NextDouble()*1e6,e=0,n=0;
                            const double dt=.5;
                            int seat=random.Next(h.seats);
                            int life=-1;
                            for(double t=start;t<start+LifeClock.YearSeconds;t+=dt)
                            {
                                var now=FaunaPopulation.Occupant(h.key,h.species,seat,LifeClock.Year(h.key,t));
                                if(!now.Lives) { life=-1; continue; }
                                LifeScript.Stand(h,seat,t,out double x,out double z,out _,out _);
                                if(life==now.Year)
                                {
                                    float v=(float)(Math.Sqrt((x-e)*(x-e)+(z-n)*(z-n))/dt)/LifeScript.Walk(h.species);
                                    if(v>fastest) (fastest,who)=(v,$"{Names[h.species]} seat {seat}");
                                }
                                (e,n,life)=(x,z,now.Year);
                                farthest=Math.Max(farthest,Math.Sqrt((x-heart.east)*(x-heart.east)+(z-heart.north)*(z-heart.north)));
                            }
                        }
                    }
                }
                Check(fastest<=1 && farthest<1600,$"{herds} herds through a year: the quickest step is {100*fastest:F0}% of a walk ({who}), the farthest {farthest:F0} m from the heart of its square. {paths} seasonal paths stay off steeps and out of the sea. {open} of {thirsty} Reedhart herds and {icy} of {cold} Frostback herds have open water");
            }
            finally { OceanWorld.World=original; LifeNiche.Unseen=false; LifeAtlas.Forget(); }
        }

        // Many first landings, and what stands around them.
        [EcologyCheck]
        static void Landings(Expedition game)
        {
            int original=OceanWorld.World;
            var site=LandingSite.Current;
            try
            {
                for(int world=0;world<OceanWorld.PlanetCount;world++)
                {
                    OceanWorld.World=world;
                    int close=0,walk=0,open=0,alone=0;
                    const int Trips=10;
                    var watch=Stopwatch.StartNew();
                    double worst=0;
                    for(uint trip=0;trip<Trips;trip++)
                    {
                        watch.Restart();
                        LandingSite at;
                        try { at=LandingSite.Find(500+trip*7919); }
                        catch(InvalidOperationException) { continue; }
                        worst=Math.Max(worst,watch.Elapsed.TotalMilliseconds);
                        float nearest=9999;
                        for(int i=0;i<9;i++)
                        {
                            uint deme=LifeAtlas.DemeAt(at.East+(i%3-1)*LifeAtlas.Breadth,at.North+(i/3-1)*LifeAtlas.Breadth);
                            LifeAtlas.Survey(deme);
                            foreach(var h in LifeAtlas.Herds(deme))
                                if(h.species!=Riftstalker && LifeScript.Where(h,0,out var plan)) nearest=Mathf.Min(nearest,(float)Math.Sqrt((plan.East-at.East)*(plan.East-at.East)+Math.Pow(LifeLand.Nearest(plan.North,at.North)-at.North,2)));
                        }
                        if(nearest<1200) close++;
                        if(nearest is >=60 and <=400) walk++;
                        // Stand at random places around and look for anything large within 150 m.
                        var random=new Random((int)trip);
                        for(int k=0;k<60;k++)
                        {
                            double e=at.East+(random.NextDouble()-.5)*3000,n=at.North+(random.NextDouble()-.5)*3000;
                            LifeLand.Sample(e,n,out var g);
                            if(g.Water<1 || g.Canopy>.3f) continue;
                            open++;
                            bool seen=false;
                            for(int i=0;i<9 && !seen;i++) foreach(var h in LifeAtlas.Herds(LifeAtlas.DemeAt(at.East+(i%3-1)*LifeAtlas.Breadth,at.North+(i/3-1)*LifeAtlas.Breadth)))
                                if(LifeScript.Where(h,k*131,out var plan) && Math.Abs(plan.East-e)<150 && Math.Abs(LifeLand.Nearest(plan.North,n)-n)<150) { seen=true; break; }
                            if(!seen) alone++;
                        }
                    }
                    Check(close>=.9f*Trips && alone>=.7f*open,$"{OceanWorld.Name(world)}: a herd within 1.2 km of {close} of {Trips} landings, {walk} of them 60 to 400 m away. {100f*alone/Math.Max(1,open):F0}% of open ground shows no large animal within 150 m. Choosing took at most {worst:F0} ms");
                }
            }
            finally { OceanWorld.World=original; if(site.Valid) LandingSite.Restore(in site); LifeAtlas.Forget(); }
        }

        [EcologyCheck]
        static void Memory(Expedition game)
        {
            string kept=LifeLedger.Save();
            int original=OceanWorld.World;
            double clock=BinarySystem.Time;
            try
            {
                OceanWorld.World=0;
                LifeLedger.Clear();
                uint herd=9u<<19|2050u<<7|1;
                const int species=Reedhart;
                BinarySystem.Reset(20000);
                double now=LifeClock.Now;
                int before=0,seat=-1;
                Span<FaunaPopulation.Life> lives=stackalloc FaunaPopulation.Life[FaunaPopulation.MaxFamily];
                before=FaunaPopulation.Living(herd,species,now,lives);
                for(int s=0;s<FaunaPopulation.Seats(species) && seat<0;s++) if(lives[s].Lives && lives[s].End-LifeClock.Year(herd,now)>4) seat=s;
                int born=lives[seat].Year;
                LifeLedger.Add(LifeLedger.Compose(herd,species,seat,born,now,LifeCause.People));
                Check(LifeLedger.Dead(herd,seat,(ushort)born) && FaunaPopulation.Living(herd,species,now,lives)==before-1,"a killed animal leaves its seat empty");
                string saved=LifeLedger.Save();
                LifeLedger.Clear();
                Check(!LifeLedger.Dead(herd,seat,(ushort)born) && LifeLedger.Load(saved) && LifeLedger.Dead(herd,seat,(ushort)born) && LifeLedger.Save()==saved,
                    $"a death survives a saved journey in {Convert.FromBase64String(saved).Length} bytes");
                double year=LifeClock.Year(herd,now);
                bool empty=true;
                for(double y=year;y<year+1;y+=.01) empty&=!FaunaPopulation.Occupant(herd,species,seat,y).Lives;
                double calf=year;
                while(calf<year+3 && !FaunaPopulation.Occupant(herd,species,seat,calf).Lives) calf+=.002;
                var child=FaunaPopulation.Occupant(herd,species,seat,calf);
                Check(empty && child.Lives && calf-year is >=1 and <2.1 && calf-child.Birth<.01 && child.Year!=born && FaunaPopulation.Mother(herd,species,seat,child.Year,out _,out _,out _),
                    $"the seat stays empty for {calf-year:F1} years, then holds a newborn with a mother");

                // Half a herd shot in one day comes back two calves a year.
                LifeLedger.Clear();
                FaunaPopulation.Living(herd,species,now,lives);
                int shot=0;
                for(int s=0;s<9;s++) if(lives[s].Lives) { LifeLedger.Add(LifeLedger.Compose(herd,species,s,lives[s].Year,now+s,LifeCause.People)); shot++; }
                var years=new Dictionary<int,int>();
                foreach(var r in LifeLedger.All) { years.TryGetValue(r.next,out int n); years[r.next]=n+1; }
                int most=0;
                foreach(int n in years.Values) most=Math.Max(most,n);
                Check(shot>=6 && most==2,$"{shot} killed on one day return over {years.Count} years, at most {most} a year");

                // An end put off holds until its day, and the next life waits for it.
                LifeLedger.Clear();
                double end=lives[seat].End;
                LifeLedger.Add(LifeLedger.Compose(herd,species,seat,born,LifeClock.At(herd,end+1),LifeCause.Age));
                Check(FaunaPopulation.Occupant(herd,species,seat,end+.5) is {Lives:true} old && old.Year==born && FaunaPopulation.Occupant(herd,species,seat,end+2.4) is {Lives:true} heir && heir.Year>born && !LifeLedger.Dead(herd,seat,(ushort)born),
                    "an animal kept from its natural end lives on to the day that was granted, and its seat turns after it");

                // A real herd leaves the pasture where one of it was shot.
                LifeLedger.Clear();
                var random=new Random(8);
                HerdHome hunted=null;
                while(hunted==null) { uint deme=LifeAtlas.DemeAt((random.NextDouble()-.5)*1e5,(random.NextDouble()-.5)*1e5); LifeAtlas.Survey(deme); foreach(var h in LifeAtlas.Herds(deme)) if(h.species==species && !h.Travels && h.summer.Has(HerdHome.FeedB)) hunted=h; }
                int Visits(double from,ushort site) { int n=0; for(double t=from;t<from+LifeClock.YearSeconds;t+=20) if(LifeScript.Where(hunted,t,out var p) && !p.Moving && p.Site==site) n++; return n; }
                double shotAt=now;
                HerdPlan there;
                while(!LifeScript.Where(hunted,shotAt,out there) || there.Moving || there.Station!=LifeStation.Feed) shotAt+=5;
                int often=Visits(shotAt+LifeClock.RoundSeconds,there.Site);
                LifeLedger.Add(LifeLedger.Compose(hunted.key,species,2,60,shotAt,LifeCause.People));
                Check(often>0 && Visits(shotAt+LifeClock.RoundSeconds,there.Site)==0 && Visits(shotAt+2.2*LifeClock.YearSeconds,there.Site)>0,$"a herd that lost one to people leaves that pasture for two years, after {often*20} s there the year before");

                // Damaged memory is refused whole, and never throws.
                LifeLedger.Clear();
                for(int s=0;s<5;s++) LifeLedger.Add(LifeLedger.Compose(herd,species,s,60,now+s,LifeCause.Hunter));
                LifeLedger.Judge(herd,.5f);
                var good=Convert.FromBase64String(LifeLedger.Save());
                int refused=0,tried=0;
                for(int cut=0;cut<good.Length;cut++) { tried++; if(!LifeLedger.Load(Convert.ToBase64String(good,0,cut)) || cut==0) refused++; if(cut>0 && LifeLedger.Count!=0) throw new InvalidOperationException("A cut ledger was half believed"); }
                for(int i=0;i<3000;i++)
                {
                    var bad=(byte[])good.Clone();
                    for(int k=0;k<3;k++) bad[random.Next(bad.Length)]=(byte)random.Next(256);
                    LifeLedger.Load(Convert.ToBase64String(bad));
                }
                Check(refused==tried && !LifeLedger.Load("not base64!") && !LifeLedger.Load(new string('A',500000)) && LifeLedger.Load(null) && LifeLedger.Load(Convert.ToBase64String(good)) && LifeLedger.Trust(herd)>.4f,
                    $"{refused} cut ledgers refused, 3000 damaged ones read without a fault, an old journey without one accepted");
                for(int i=0;i<LifeLedger.Cap+50;i++) LifeLedger.Add(LifeLedger.Compose(herd+(uint)(i/8)*128,species,i%8,60,now+i,LifeCause.People));
                Check(LifeLedger.Count==LifeLedger.Cap,$"the ledger stops at {LifeLedger.Count} records and forgets the oldest");
                double later=now+60*LifeClock.YearSeconds;
                BinarySystem.Reset(later);
                for(int i=0;i<LifeLedger.Cap+10;i++) LifeLedger.Expire();
                Check(LifeLedger.Count==0,"records that the calendar has overtaken are dropped");
            }
            finally { OceanWorld.World=original; BinarySystem.Reset(clock); LifeLedger.Load(kept); }
        }

        // Set the ship down near a herd, in walking distance of one of its sites.
        static IEnumerable Visit(Expedition game,int species,LifeStation station,float away,Action<HerdHome> found=null,Func<FaunaContact,bool> member=null)
        {
            var random=new Random(12);
            HerdHome home=null;
            double when=0,e=0,n=0;
            for(int tries=0;tries<600 && home==null;tries++)
            {
                uint deme=LifeAtlas.DemeAt((random.NextDouble()-.5)*120000,(random.NextDouble()-.5)*120000);
                LifeAtlas.Survey(deme);
                foreach(var h in LifeAtlas.Herds(deme))
                {
                    if(h.species!=species || member!=null && !Any(h)) continue;
                    for(double t=0;t<LifeClock.YearSeconds && home==null;t+=20)
                        if(LifeScript.Where(h,BinarySystem.Time+t,out var plan) && plan.Station==station && !plan.Moving && plan.ActAge>25 && plan.ActLeft>60)
                        {
                            for(int i=0;i<24;i++)
                            {
                                double a=i*Math.PI/12,x=plan.East+away*Math.Sin(a),z=plan.North+away*Math.Cos(a);
                                if(!OceanWorld.TryLand(x,z,out _,out var up) || up.y<.985f || OceanWorld.IntactHeight(x,z)<1.5f) continue;
                                (home,when,e,n)=(h,BinarySystem.Time+t,x,z);
                                break;
                            }
                        }
                    if(home!=null) break;
                }
            }
            bool Any(HerdHome h)
            {
                for(int s=0;s<h.seats;s++) { var p=new FaunaContact{Herd=h.key,Species=species,Seat=(byte)s}; if(FaunaPopulation.Profile(ref p,BinarySystem.Time) && member(p)) return true; }
                return false;
            }
            if(home==null) throw new InvalidOperationException($"No {Names[species]} to visit");
            BinarySystem.Reset(when);
            foreach(var step in Fly(game,e,n)) yield return step;
            found?.Invoke(home);
        }

        static IEnumerable Fly(Expedition game,double e,double n,float up=1.4f)
        {
            OceanWorld.TryLand(e,n,out float deck,out _);
            game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,deck+up,Vector3.zero);
            var plants=game.weather.GetComponent<FloraField>();
            for(int i=0;i<55;i++) { game.weather.Simulate(game,1f/60); plants.Refresh(false); }
            Physics.SyncTransforms();
            yield return null;
            LifeAtlas.Tick(e,n,1e9f);
            for(int i=0;i<4;i++) Advance(game.Fauna);
        }

        // Walk up to a herd, stay, leave and come back. It must be the same herd,
        // and nobody may see it change.
        [EcologyCheck]
        static IEnumerator Handover(Expedition game)
        {
            string kept=LifeLedger.Save();
            LifeLedger.Clear();
            game.enabled=false;
            HerdHome home=null;
            foreach(var step in Visit(game,Reedhart,LifeStation.Feed,90,h=>home=h)) yield return step;
            var field=game.Fauna;
            Check(field.Staged(home.key)>=6,$"a landing takes up {field.Staged(home.key)} of {home.seats} Reedharts in mid-act");
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            LifeScript.Where(home,LifeClock.Now,out var plan);
            var line=new Vector2((float)(east-plan.East),(float)(north-plan.North)).normalized;
            void Stand(float away)
            {
                LifeScript.Where(home,LifeClock.Now,out var p);
                double x=p.East+line.x*away,z=p.North+line.y*away;
                game.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,OceanWorld.IntactHeight(x,z)+2,Vector3.zero);
                game.weather.Simulate(game,1f/60);
                Physics.SyncTransforms();
            }
            // Withdraw until it goes back to the script, then approach again.
            float leave=0,meet=0,worst=0,back=0;
            var drawn=new Dictionary<int,(double e,double n)>();
            var acted=new Dictionary<int,(double e,double n)>();
            for(float away=90;away<460;away+=2)
            {
                Stand(away);
                acted.Clear();
                for(int i=0;i<field.Count;i++) if(field[i].Herd==home.key) acted[field[i].Seat]=(field[i].East,field[i].North);
                Advance(field);
                if(leave==0 && field.Staged(home.key)==0)
                {
                    leave=away;
                    foreach(var (seat,p) in acted) if(field.Drawn(home.key,seat,out double e,out double n)) back=Mathf.Max(back,(float)Math.Sqrt((e-p.e)*(e-p.e)+(n-p.n)*(n-p.n)));
                }
                if((int)away%40==0) yield return null;
            }
            Check(leave>0,$"the herd returns to the script at {leave:F0} m, {back:F2} m from its last steps");
            for(int i=0;i<200;i++) Advance(field);
            int seen=0;
            for(float away=460;away>240 && meet==0;away-=1)
            {
                Stand(away);
                drawn.Clear();
                for(int s=0;s<home.seats;s++) if(field.Drawn(home.key,s,out double e,out double n)) drawn[s]=(e,n);
                if(away>340) seen=Math.Max(seen,drawn.Count);
                Advance(field);
                if(field.Staged(home.key)>0) meet=away;
                if((int)away%40==0) yield return null;
            }
            for(int i=0;i<field.Count;i++)
            {
                var p=field[i];
                if(p.Herd!=home.key) continue;
                if(!drawn.TryGetValue(p.Seat,out var at)) throw new InvalidOperationException($"Seat {p.Seat} was created at {meet:F0} m without being drawn before");
                worst=Mathf.Max(worst,(float)Math.Sqrt((p.East-at.e)*(p.East-at.e)+(p.North-at.n)*(p.North-at.n)));
            }
            Check(meet is >=300 and <=325 && field.Staged(home.key)==drawn.Count && worst<.3f && back<.3f,$"{drawn.Count} animals drawn from afar start to act at {meet:F0} m, all at once, {worst:F2} m from where they stood");

            // Kill one, leave, save, load, and come back.
            Stand(90);
            for(int i=0;i<20;i++) Advance(field);
            uint victim=0;
            int victimSeat=0,generation=0;
            for(int i=0;i<field.Count;i++) if(field[i].Herd==home.key && field[i].Maturity>=1) (victim,victimSeat,generation)=(field[i].Id,field[i].Seat,field[i].Generation);
            field.Slay(victim);
            Check(Find(field,victim)<0 && field.CarcassCount>0 && LifeLedger.Dead(home.key,victimSeat,generation),"a struck animal lies where it fell and is written down");
            Stand(3000);
            Advance(field);
            string saved=LifeLedger.Save();
            LifeLedger.Load(saved);
            BinarySystem.Advance(400);
            foreach(var step in Fly(game,plan.East+line.x*90,plan.North+line.y*90)) yield return step;
            for(int i=0;i<40;i++) Advance(field);
            Check(Find(field,victim)<0 && field.Staged(home.key)>=5,$"after a save and a load the herd of {field.Staged(home.key)} is back without the one that was killed");
            BinarySystem.Advance(2.2*LifeClock.YearSeconds);
            var heir=FaunaPopulation.Occupant(home.key,home.species,victimSeat,LifeClock.Year(home.key,LifeClock.Now));
            Check(heir.Lives && heir.Generation!=(ushort)generation,$"two years on its place belongs to an animal {LifeClock.Year(home.key,LifeClock.Now)-heir.Birth:F1} years old");
            game.enabled=true;
            LifeLedger.Load(kept);
        }

        // A birth, an end put off and a body found, each on its own day. Then a low
        // pass over a herd that stands far away.
        [EcologyCheck]
        static IEnumerator Turnover(Expedition game)
        {
            string kept=LifeLedger.Save();
            LifeLedger.Clear();
            game.enabled=false;
            HerdHome home=null;
            foreach(var step in Visit(game,Reedhart,LifeStation.Feed,90,h=>home=h)) yield return step;
            var field=game.Fauna;
            double year=LifeClock.Year(home.key,LifeClock.Now);
            int calf=-1,old=-1;
            double born=double.MaxValue,ends=double.MaxValue;
            for(int s=0;s<home.seats;s++)
            {
                double next=FaunaPopulation.Arrival(home.key,home.species,s,year);
                if(next<born && FaunaPopulation.Mother(home.key,home.species,s,(int)Math.Floor(next),out uint family,out _,out _) && family==home.key) (born,calf)=(next,s);
                var life=FaunaPopulation.Occupant(home.key,home.species,s,year);
                if(life.Lives && s<9 && life.End<ends && life.Cause!=LifeCause.None) (ends,old)=(life.End,s);
            }
            IEnumerable Be(double when,double away)
            {
                BinarySystem.Reset(when);
                LifeScript.Where(home,when,out var p);
                for(int i=0;;i++)
                {
                    if(i==24) throw new InvalidOperationException("No ground to watch from");
                    double a=i*Math.PI/12,x=p.East+away*Math.Sin(a),z=p.North+away*Math.Cos(a);
                    if(!OceanWorld.TryLand(x,z,out _,out var up) || up.y<.97f || OceanWorld.IntactHeight(x,z)<1) continue;
                    foreach(var step in Fly(game,x,z)) yield return step;
                    yield break;
                }
            }
            int At(int seat) { for(int i=0;i<field.Count;i++) if(field[i].Herd==home.key && field[i].Seat==seat) return i; return -1; }

            foreach(var step in Be(LifeClock.At(home.key,born)-6,110)) yield return step;
            ushort generation=(ushort)Math.Floor(born);
            bool early=At(calf)>=0 && field[At(calf)].Generation==generation;
            for(int i=0;i<20*12;i++) Advance(field);
            Check(!early && At(calf)>=0 && field[At(calf)].AgeYears<.01f,$"a calf stands up in seat {calf} on its hour");
            var young=field[At(calf)];
            int cow=Find(field,young.Mother);
            Check(cow>=0 && Math.Sqrt((field[cow].East-young.East)*(field[cow].East-young.East)+(field[cow].North-young.North)*(field[cow].North-young.North))<9 && young.Scale<.62f,"it is small, and beside its mother");

            foreach(var step in Be(LifeClock.At(home.key,ends)-6,110)) yield return step;
            uint name=At(old)>=0?field[At(old)].Id:0;
            for(int i=0;i<20*12;i++) Advance(field);
            Check(name!=0 && At(old)>=0 && field[At(old)].Id==name && field[At(old)].Vitality<=.2f && LifeLedger.Count==1,"an old animal whose day comes before someone's eyes lives on, weak, and the ledger holds the grace");
            LifeLedger.Clear();

            foreach(var step in Be(LifeClock.At(home.key,ends)+240,130)) yield return step;
            for(int i=0;i<40;i++) Advance(field);
            int body=-1;
            for(int i=0;i<field.CarcassCount;i++) if(field.Carcass(i).Id==name) body=i;
            Check(At(old)<0 && body>=0,"nobody watched, so it died, and four minutes later its body lies there");

            // Fly past, well outside the reach of the acting herd.
            foreach(var step in Be(LifeClock.At(home.key,Math.Floor(year)+1.52),450)) yield return step;
            for(int i=0;i<60;i++) Advance(field);
            double Strayed()
            {
                double worst=0;
                for(int s=0;s<home.seats-3;s++)
                {
                    if(!field.Drawn(home.key,s,out double e,out double n)) continue;
                    LifeScript.Stand(home,s,LifeClock.Now,out double x,out double z,out _,out _);
                    worst=Math.Max(worst,Math.Sqrt((e-x)*(e-x)+Math.Pow(n-LifeLand.Nearest(z,n),2)));
                }
                return worst;
            }
            double calm=Strayed(),lat=game.Latitude,lon=game.SurfaceAngle;
            float level=game.Local.Position.y;
            for(int i=0;i<80;i++) { game.Local.ManualEntry(lat,lon,level+60,new Vector3(45,0,0)); Advance(field); }
            double fled=Strayed();
            game.Local.ManualEntry(lat,lon,level,Vector3.zero);
            for(int i=0;i<20*150;i++) Advance(field);
            double returned=Strayed();
            Check(calm<3 && fled>8 && returned<3,$"a low pass scatters a distant herd by {fled:F0} m, and two minutes later it is back within {returned:F1} m of its place");
            game.enabled=true;
            LifeLedger.Load(kept);
        }

        // Stay with acting animals for a full round. They think for themselves, and
        // still have to be near the place that the script has for them. They stop to
        // eat and to look about on the way, so allow a minute's walk.
        [EcologyCheck]
        static IEnumerator Following(Expedition game)
        {
            game.enabled=false;
            foreach(int species in new[]{Reedhart,Sailback,Tidecrown,Frostback})
            {
                int original=OceanWorld.World;
                OceanWorld.World=species;
                HerdHome home=null;
                foreach(var step in Visit(game,species,LifeStation.Feed,110,h=>home=h)) yield return step;
                var field=game.Fauna;
                var gaps=new List<float>();
                int least=home.seats,start=field.Staged(home.key);
                for(int i=0;i<930*20;i++)
                {
                    Advance(field);
                    if(i%4000==0) yield return null;
                    if(i%20!=0) continue;
                    double e=0,n=0;
                    int count=0;
                    for(int k=0;k<field.Count;k++)
                    {
                        if(field[k].Herd!=home.key) continue;
                        LifeScript.Stand(home,field[k].Seat,LifeClock.Now,out double x,out double z,out _,out _);
                        e+=field[k].East-x;
                        n+=field[k].North-LifeLand.Nearest(z,field[k].North);
                        count++;
                    }
                    least=Math.Min(least,count);
                    if(count>0) gaps.Add((float)Math.Sqrt(e*e+n*n)/count);
                }
                gaps.Sort();
                Check(gaps.Count>100 && gaps[gaps.Count/2]<70,$"through a round {start} {Names[species]}s stay a median of {gaps[gaps.Count/2]:F0} m from their script, 95% within {gaps[gaps.Count*19/20]:F0} m, never fewer than {least} on stage");
                OceanWorld.World=original;
            }
            game.enabled=true;
        }

        // Follow the script through one real day beside a herd: what a patient
        // visitor would write down in twenty minutes.
        [EcologyCheck]
        static void Pages(Expedition game)
        {
            int original=OceanWorld.World;
            try
            {
                for(int world=0;world<OceanWorld.PlanetCount;world++)
                {
                    OceanWorld.World=world;
                    var random=new Random(5);
                    HerdHome home=null;
                    for(int i=0;i<400 && home==null;i++)
                    {
                        uint deme=LifeAtlas.DemeAt((random.NextDouble()-.5)*120000,(random.NextDouble()-.5)*120000);
                        LifeAtlas.Survey(deme);
                        foreach(var h in LifeAtlas.Herds(deme)) if(h.species<=Frostback && h.Travels) { home=h; break; }
                    }
                    if(home==null) throw new InvalidOperationException("Nobody to sit with");
                    var list=new List<string>();
                    var last=default(HerdPlan);
                    double told=-1;
                    double from=LifeClock.At(home.key,70+1/6d-.03);
                    for(double t=from;t<from+1200;t+=2)
                    {
                        LifeScript.Where(home,t,out var p);
                        string when=$"{(t-from)/60:00.0}";
                        if(p.Season!=last.Season || t==from) list.Add($"{when} {p.Season}");
                        if(p.Act!=last.Act || p.Station!=last.Station) list.Add($"{when} {p.Act} at {p.Station}");
                        if(LifeScript.Event(home.key,t,out var e) && e.Start<=t && e.Start!=told) { told=e.Start; list.Add($"{when} {e.Kind}, seats {e.SeatA} and {e.SeatB}{(e.Kind==LifeEventKind.Hunt?e.Success?", a kill":", a miss":"")}"); }
                        last=p;
                    }
                    Check(list.Count>6,$"twenty minutes with {Names[home.species]} on {OceanWorld.Name(world)}: {string.Join(" | ",list)}");
                }
            }
            finally { OceanWorld.World=original; LifeAtlas.Forget(); }
        }

        // What a frame costs beside a herd, with far ones in sight.
        [EcologyCheck]
        static IEnumerator SurveyCost(Expedition game)
        {
            game.enabled=false;
            HerdHome home=null;
            foreach(var step in Visit(game,Reedhart,LifeStation.Feed,90,h=>home=h)) yield return step;
            var field=game.Fauna;
            for(int i=0;i<60;i++) Advance(field);
            var h0=home;
            const int Turns=2000;
            var watch=Stopwatch.StartNew();
            for(int i=0;i<Turns;i++) for(int s=0;s<h0.seats;s++) LifeScript.Stand(h0,s,LifeClock.Now+i*.016,out _,out _,out _,out _);
            double slot=watch.Elapsed.TotalMilliseconds*1000/(Turns*h0.seats);
            // The worst single slice of a survey decides whether a frame stutters.
            LifeAtlas.Forget();
            double worst=0,sum=0;
            int slices=0;
            var spikes=new List<double>();
            while(!LifeAtlas.Settled(home.summer.sites[HerdHome.Bed].East,home.summer.sites[HerdHome.Bed].North))
            {
                watch.Restart();
                LifeAtlas.Tick(home.summer.sites[HerdHome.Bed].East,home.summer.sites[HerdHome.Bed].North,.25f);
                double ms=watch.Elapsed.TotalMilliseconds;
                spikes.Add(ms);
                sum+=ms;
                slices++;
            }
            spikes.Sort();
            worst=spikes[(int)(spikes.Count*.999)];
            Check(worst<1.5,$"one place in the script costs {slot:F2} us. Nine squares take {sum:F0} ms in {slices} slices, median {spikes[spikes.Count/2]:F2} ms, 99.9% under {worst:F2} ms");
            long memory=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<600;i++) for(int s=0;s<h0.seats;s++) LifeScript.Stand(h0,s,LifeClock.Now+i*.016,out _,out _,out _,out _);
            Check(GC.GetAllocatedBytesForCurrentThread()-memory<4096,"following the script allocates nothing");
            game.enabled=true;
        }
    }
}
#endif
