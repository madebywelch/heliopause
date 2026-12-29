#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using static Heliopause.FaunaKinds;
using Debug=UnityEngine.Debug;
using Random=System.Random;

namespace Heliopause
{
    // Does a wild Riftstalker ever pass an occupied Thimbleback bank by day?
    // HELIOPAUSE_MARSH=minutes turns the search on, HELIOPAUSE_SHARD picks
    // other squares. HELIOPAUSE_BANK=herd,east,north,start sits at one known place. The atlas, the script and the plants are the real ones.
    public static partial class RunChecks
    {
        const float Strike=11,Range=380; // FaunaHunt.Burst and FaunaHunt.Roam

        sealed class Crossing
        {
            public HerdHome home;
            public double east,north; // Bank ground nearest to the line
            public float off,den;     // Metres from the line and from the den
            public bool script;       // On a walk of the script, not only of a live patrol
            public int ground;        // Points of bank ground along her lines
        }

        // The ground that FloraField.Bank asks for, before any plant is grown.
        static bool Banked(double e,double n)
        {
            float y=OceanWorld.IntactHeight(e,n);
            if(y is <1.2f or >12) return false;
            var h=Habitat.Sample(e,n,y,Vector3.up);
            return h.Region.Marsh>=.38f && h.Clearance>=1 && h.Zone.Celsius is >=7 and <=29 && h.Suitable(1) && h.Suitable(3);
        }

        static double Gap(double e,double n,(double e,double n) a,(double e,double n) b)
        {
            double x=b.e-a.e,z=b.n-a.n,t=Math.Clamp(((e-a.e)*x+(n-a.n)*z)/Math.Max(1e-6,x*x+z*z),0,1);
            return Math.Sqrt((a.e+t*x-e)*(a.e+t*x-e)+(a.n+t*z-n)*(a.n+t*z-n));
        }

        [EcologyCheck]
        static IEnumerator MarshPair(Expedition game)
        {
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_BANK") is {Length:>0} bank)
            {
                var v=bank.Split(',').Select(x=>double.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                OceanWorld.World=0;
                LifeAtlas.Forget();
                LifeAtlas.Survey(LifeAtlas.DemeOf((uint)v[0]));
                var c=new Crossing{home=LifeAtlas.Home((uint)v[0]),east=v[1],north=v[2]};
                game.enabled=false;
                game.GetComponent<CharacterController>().enabled=false;
                foreach(var step in Live(game,c,v[3],_=>{})) yield return step;
                yield break;
            }
            if(!double.TryParse(Environment.GetEnvironmentVariable("HELIOPAUSE_MARSH"),out double minutes)) yield break;
            int.TryParse(Environment.GetEnvironmentVariable("HELIOPAUSE_SHARD"),out int shard);
            OceanWorld.World=0;
            LifeAtlas.Forget();
            var random=new Random(5200+shard);
            var watch=Stopwatch.StartNew();
            var found=new List<Crossing>();
            var nearest=new List<float>();
            int squares=0,marsh=0,grazed=0,hunted=0,inRange=0,onLine=0;
            while(watch.Elapsed.TotalMinutes<minutes)
            {
                uint deme=Somewhere(random);
                squares++;
                var (we,sn)=LifeAtlas.Corner(deme);
                bool wet=false;
                for(int k=0;k<256 && !wet;k++) wet=Banked(we+(k%16+.5)*LifeAtlas.Breadth/16,sn+(k/16+.5)*LifeAtlas.Breadth/16);
                if(!wet) continue;
                marsh++;
                LifeAtlas.Survey(deme);
                var herds=LifeAtlas.Herds(deme);
                if(herds.Any(h=>h.species<=Frostback)) grazed++;
                var home=herds.FirstOrDefault(h=>h.species==Riftstalker);
                if(home==null) continue;
                hunted++;
                (double e,double n) At(int role) => (home.summer.sites[role].East,home.summer.sites[role].North);
                var den=At(HerdHome.Bed);
                var haunt=At(HerdHome.Haunt);
                var lines=new List<((double e,double n) a,(double e,double n) b,bool script)>{(den,haunt,true)};
                if(home.summer.Has(HerdHome.Lookout))
                {
                    lines.Add((den,At(HerdHome.Lookout),true));
                    if(home.summer.Joined(HerdHome.Lookout,HerdHome.Haunt)) lines.Add((At(HerdHome.Lookout),haunt,true));
                }
                var waters=new LifeSite[4];
                int count=LifeAtlas.Waters(deme,waters);
                for(int w=0;w<count;w++)
                {
                    var to=(waters[w].East,waters[w].North);
                    if(waters[w].Kind!=LifeStation.Water || Gap(to.East,to.North,den,den)>900) continue;
                    lines.Add((den,to,false));
                    lines.Add((haunt,to,false));
                }
                Crossing best=null;
                float close=float.MaxValue;
                int points=0;
                // Her range goes with her along the script, so take it from every line of it.
                for(double x=-Range-160;x<=Range+160;x+=8)
                for(double z=-Range-160;z<=Range+160;z+=8)
                {
                    double e=den.e+x,n=den.n+z;
                    if(DenLine(home,e,n)>Range || !Banked(e,n)) continue;
                    foreach(var (a,b,script) in lines)
                    {
                        float off=(float)Gap(e,n,a,b);
                        close=Math.Min(close,off);
                        if(off>=Strike) continue;
                        points++;
                        if(best!=null && (best.script && !script || best.script==script && best.off<=off)) continue;
                        best=new Crossing{home=home,east=e,north=n,off=off,den=(float)Math.Sqrt(x*x+z*z),script=script};
                    }
                }
                if(close<float.MaxValue) { inRange++; nearest.Add(close); }
                if(best!=null) { onLine++; best.ground=points; found.Add(best); }
                if(hunted%20==0) yield return null;
            }
            nearest.Sort();
            Debug.Log(FormattableString.Invariant($"MARSH seed {OceanWorld.Seed(0)} shard {shard}: {squares} squares, {marsh} with bank ground, {grazed} of those with large grazers, {hunted} with a Riftstalker, {inRange} with bank ground within {Range} m of her script, {onLine} with it within {Strike} m of her lines ({found.Count(c=>c.script)} on the script). Median gap {(nearest.Count>0?nearest[nearest.Count/2]:-1):F0} m"));

            // Grow the plants at the best places at an hour when she passes in daylight.
            game.enabled=false;
            game.GetComponent<CharacterController>().enabled=false;
            var plants=game.weather.GetComponent<FloraField>();
            int visited=0,occupied=0,near=0,met=0,lives=0;
            foreach(var c in found.OrderByDescending(c=>c.script).ThenByDescending(c=>c.ground).Take(16))
            {
                visited++;
                float y=OceanWorld.IntactHeight(c.east,c.north);
                var day=WorldClimate.DayAt(0,c.east/OceanWorld.Radius,c.north/OceanWorld.Radius,y,0);
                bool Lit(double t) => day.Sun(t-day.Epoch)>0 && day.At(t-day.Epoch) is >=5 and <=32;
                bool Passes(double t,double e,double n,float reach,out int seat)
                {
                    foreach(int s in new[]{0,3})
                    {
                        if(!FaunaPopulation.Occupant(c.home.key,Riftstalker,s,LifeClock.Year(c.home.key,t)).Lives) continue;
                        LifeScript.Stand(c.home,seat=s,t,out double x,out double z,out _,out _);
                        if(Gap(x,z,(e,n),(e,n))<reach) return true;
                    }
                    seat=-1;
                    return false;
                }
                var hours=new List<double>();
                if(c.script)
                    for(double t=60;t<2*day.Length && hours.Count<4;t+=4)
                        if((hours.Count==0 || t>hours[^1]+4*LifeClock.RoundSeconds) && Lit(t) && Passes(t,c.east,c.north,Strike+6,out _)) hours.Add(t);
                // For a live patrol she must be near enough to act, with a while of day left.
                if(hours.Count==0)
                    for(double t=60;t<2*day.Length && hours.Count<2;t+=30)
                        if((hours.Count==0 || t>hours[^1]+20*LifeClock.RoundSeconds) && Lit(t) && Lit(t+3600) && Passes(t,c.east,c.north,290,out _)) hours.Add(t);
                Debug.Log(FormattableString.Invariant($"MARSH candidate {visited}: bank ground {c.east:F1},{c.north:F1} herd {c.home.key}, {c.off:F1} m off her {(c.script?"script":"patrol")} line, {c.den:F0} m from the den, {c.ground} points, hours {string.Join(" ",hours.Select(t=>t.ToString("F0")))}"));
                bool lived=false,close=false;
                foreach(double hour in hours)
                {
                    BinarySystem.Reset(hour);
                    foreach(var step in Fly(game,c.east,c.north)) yield return step;
                    int ci=(int)Math.Floor(c.east/FloraField.GrassSide),cj=(int)Math.Floor(c.north/FloraField.GrassSide);
                    for(int i=ci-4;i<=ci+4;i++)
                    for(int j=cj-4;j<=cj+4;j++)
                    {
                        if(!plants.Bank(i,j,out var nest) || !nest.Outing(hour,out _,out _)) continue;
                        lived=true;
                        double least=double.MaxValue,when=0;
                        int who=-1,prey=-1;
                        for(double t=hour-90;t<hour+90;t+=.5)
                        for(int k=0;k<2;k++)
                        {
                            if(!nest.Pose(t,k,out var a) || Gap(a.East,a.North,(nest.east,nest.north),(nest.east,nest.north))<.25) continue;
                            foreach(int s in new[]{0,3})
                            {
                                if(!FaunaPopulation.Occupant(c.home.key,Riftstalker,s,LifeClock.Year(c.home.key,t)).Lives) continue;
                                LifeScript.Stand(c.home,s,t,out double x,out double z,out _,out _);
                                double d=Gap(a.East,a.North,(x,z),(x,z));
                                if(d<least) (least,when,who,prey)=(d,t,s,k);
                            }
                        }
                        close|=DenLine(c.home,nest.east,nest.north)<Strike;
                        if(least<Strike) met++;
                        Debug.Log(FormattableString.Invariant($"MARSH nest {nest.key} at {nest.east:F4},{nest.north:F4} hour {hour:F1} brood {nest.brood}, {DenLine(c.home,nest.east,nest.north):F1} m off her script line. {(least<Strike?"MEETING":"no meeting")}: seat {who} is {least:F1} m from forager {prey} at {when:F1}"));
                    }
                }
                if(lived)
                {
                    occupied++;
                    if(lives++<5) foreach(var step in Live(game,c,hours[0],g=>met+=g?1:0)) yield return step;
                }
                if(close) near++;
            }
            Debug.Log($"MARSH visited {visited} places, {occupied} with an occupied nest by day, {near} with one within {Strike} m of a script line, {met} meetings");
            Check(true,"marsh survey finished");
        }

        // Sit fifteen metres from the bank and let her live there for a quarter of an hour.
        static IEnumerable Live(Expedition game,Crossing c,double start,Action<bool> done)
        {
            BinarySystem.Reset(start);
            var den=c.home.summer.sites[HerdHome.Bed];
            var away=new Vector2((float)(c.east-den.East),(float)(c.north-den.North)).normalized;
            double e=c.east+away.x*15,n=c.north+away.y*15;
            foreach(var step in Fly(game,e,n)) yield return step;
            void Sit()
            {
                if(!OceanWorld.TryFloor(e,n,out float y)) y=OceanWorld.IntactHeight(e,n);
                game.transform.position=Quaternion.Inverse(game.Rotation)*new Vector3((float)(e-game.Latitude*OceanWorld.Radius),y-game.Local.Position.y,(float)(n-game.SurfaceAngle*OceanWorld.Radius));
                game.eyes.transform.position=game.transform.position+Vector3.up*1.1f;
            }
            Sit();
            var plants=game.weather.GetComponent<FloraField>();
            using var field=new FaunaField(game);
            var nests=new List<ThimbleNest>();
            double least=double.MaxValue,when=0,close=double.MaxValue;
            string state="";
            int ci=(int)Math.Floor(c.east/FloraField.GrassSide),cj=(int)Math.Floor(c.north/FloraField.GrassSide),acting=0,tried=0,caught=0,ticks=(int)(900/Step);
            for(int i=0;i<ticks;i++)
            {
                BinarySystem.Advance(Step);
                double now=LifeClock.Now;
                if(i%200==0) { game.weather.Simulate(game,1f/60); Sit(); }
                if(i%(int)(3/Step)==0)
                {
                    nests.Clear();
                    for(int a=ci-3;a<=ci+3;a++) for(int b=cj-3;b<=cj+3;b++) if(plants.Bank(a,b,out var nest)) nests.Add(nest);
                }
                field.Tick(Step,false);
                bool here=false;
                for(int k=0;k<field.Count;k++)
                {
                    var p=field[k];
                    if(!p.Predator || p.Maturity<1) continue;
                    here=true;
                    close=Math.Min(close,Gap(p.East,p.North,(c.east,c.north),(c.east,c.north)));
                    foreach(var nest in nests) for(int seat=0;seat<2;seat++)
                    {
                        if(!nest.Pose(now,seat,out var a) || Gap(a.East,a.North,(nest.east,nest.north),(nest.east,nest.north))<.25) continue;
                        double d=Gap(p.East,p.North,(a.East,a.North),(a.East,a.North));
                        if(d<least) (least,when,state)=(d,now,FormattableString.Invariant($"{p.Hunt} hunger {p.Hunger:F2} hunter {p.Id} at {p.East:F1},{p.North:F1}, nest {nest.key} at {nest.east:F4},{nest.north:F4} forager {seat}"));
                    }
                }
                if(here) acting++;
                if(field.AttemptCount!=tried || field.PredationCount!=caught)
                {
                    (tried,caught)=(field.AttemptCount,field.PredationCount);
                    for(int k=0;k<field.Count;k++) if(field[k].Predator && field[k].Maturity>=1)
                        Debug.Log(FormattableString.Invariant($"MARSH hunt at {now:F2}: attempts {tried}, catches {caught}, {field[k].Hunt} hunter {field[k].Id} quarry {field[k].Quarry} at {field[k].East:F1},{field[k].North:F1}, forager {string.Join(" ",nests.SelectMany(q=>new[]{0,1}.Where(j=>LifeHash.Of(q.key,(uint)j)==field[k].Quarry).Select(j=>q.key+"/"+j)))}"));
                }
                if(i%400==0) yield return null;
            }
            done(least<Strike);
            Debug.Log(FormattableString.Invariant($"MARSH live herd {c.home.key} from {start:F1}, player at {e:F1},{n:F1}: hunter acts {100*acting/ticks}% of 900 s, comes to {(close<1e9?close:-1):F1} m of the bank. {(least<Strike?"LIVE MEETING":"no live meeting")} {(least<1e9?least:-1):F1} m at {when:F1} {state}. Attempts {field.AttemptCount}, catches {field.PredationCount}"));
        }

        static float DenLine(HerdHome h,double e,double n)
        {
            (double,double) At(int role) => (h.summer.sites[role].East,h.summer.sites[role].North);
            double best=Gap(e,n,At(HerdHome.Bed),At(HerdHome.Haunt));
            if(h.summer.Has(HerdHome.Lookout))
            {
                best=Math.Min(best,Gap(e,n,At(HerdHome.Bed),At(HerdHome.Lookout)));
                if(h.summer.Joined(HerdHome.Lookout,HerdHome.Haunt)) best=Math.Min(best,Gap(e,n,At(HerdHome.Lookout),At(HerdHome.Haunt)));
            }
            return (float)best;
        }
    }
}
#endif
