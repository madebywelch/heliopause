#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Heliopause.FaunaKinds;
using Debug=UnityEngine.Debug;
using Random=System.Random;

namespace Heliopause
{
    // The living world as a visitor who loves nature would go through it, with the
    // real atlas, the real script and minds that act for themselves. Nothing here
    // stands in for anything.
    public static partial class RunChecks
    {
        static readonly (string name,Func<LifeGround,bool> fits)[] Lands=
        {
            ("shore",g=>g.Water is >-.4f and <1.5f && g.Slope<14),
            ("wood",g=>g.Canopy>.55f && g.Water>1),
            ("wood edge",g=>g.Canopy is >.15f and <.45f && g.Water>1),
            ("wet meadow",g=>g.Moisture>.6f && g.Canopy<.15f && g.Slope<12 && g.Water>1 && g.Frost<.3f),
            ("open plain",g=>g.Moisture is >.35f and <.6f && g.Canopy<.15f && g.Slope<12 && g.Water>1 && g.Frost<.3f),
            ("dry ground",g=>g.Moisture<=.35f && g.Canopy<.15f && g.Slope<14 && g.Water>1 && g.Frost<.3f),
            ("frozen ground",g=>g.Frost>.6f && g.Slope<15 && g.Water>1),
            ("rocky slope",g=>g.Slope is >20 and <38 && g.Bedrock>.4f && g.Water>2),
            ("crag",g=>g.Slope>40 && g.Water>4)
        };

        // Stand in every habitat of every world at some hour, and list whom you meet.
        [EcologyCheck]
        static void Everywhere(Expedition game)
        {
            int original=OceanWorld.World,wrong=0,bodies=0;
            var strange=new SortedDictionary<string,int>();
            try
            {
                for(int world=0;world<OceanWorld.PlanetCount;world++)
                {
                    OceanWorld.World=world;
                    LifeAtlas.Forget();
                    double round=LifeLand.Radius(world);
                    foreach(var (name,fits) in Lands)
                    {
                        var random=new Random(world*31+name.Length);
                        var met=new int[Count];
                        int stood=0,nobody=0,looked=0;
                        for(;looked<60000 && stood<30;looked++)
                        {
                            double e=(random.NextDouble()-.5)*.9*Math.PI*round,n=(random.NextDouble()-.5)*2*Math.PI*round;
                            if(!LifeLand.Sample(e,n,out var g) || !fits(g)) continue;
                            stood++;
                            uint deme=LifeAtlas.DemeAt(e,n);
                            LifeAtlas.Survey(deme);
                            double now=random.NextDouble()*20*LifeClock.YearSeconds;
                            var here=new bool[Count];
                            foreach(var h in LifeAtlas.Herds(deme))
                            for(int s=0;s<h.seats;s++)
                            {
                                if(!FaunaPopulation.Occupant(h.key,h.species,s,LifeClock.Year(h.key,now)).Lives) continue;
                                LifeScript.Stand(h,s,now,out double x,out double z,out _,out _);
                                if(Math.Sqrt((x-e)*(x-e)+(z-n)*(z-n))>300) continue;
                                here[h.species]=true;
                                bodies++;
                                if(Breach(h.species,x,z,null) is not {} fault) continue;
                                wrong++;
                                strange[Names[h.species]+" "+fault]=strange.TryGetValue(Names[h.species]+" "+fault,out int k)?k+1:1;
                            }
                            Span<LifeSite> sites=stackalloc LifeSite[8];
                            for(int i=0,c=LifeAtlas.Colonies(deme,sites);i<c;i++) here[Stonepip]|=Math.Sqrt((sites[i].East-e)*(sites[i].East-e)+(sites[i].North-n)*(sites[i].North-n))<300;
                            for(int i=0,c=LifeAtlas.Cliffs(deme,sites);i<c;i++) here[Galekite]|=KiteField.Raises(in sites[i]);
                            bool any=false;
                            for(int s=0;s<Count;s++) if(here[s]) { met[s]++; any|=s!=Galekite; }
                            if(!any) nobody++;
                        }
                        if(stood<5) continue;
                        string list=string.Join(", ",Enumerable.Range(0,Count).Where(s=>met[s]>0).OrderByDescending(s=>met[s]).Select(s=>$"{Names[s]} {100*met[s]/stood}%"));
                        Debug.Log($"MEET {OceanWorld.Name(world)} {name}: {(list==""?"nobody":list)}, nobody within 300 m at {100*nobody/stood}% of {stood} places ({looked} looked at)");
                    }
                }
            }
            finally { OceanWorld.World=original; LifeAtlas.Forget(); }
            foreach(var pair in strange) Debug.Log($"MEET out of place: {pair.Key}, {pair.Value} times");
            Check(bodies>500 && wrong==0,$"{bodies} animals met in every habitat of four worlds, {wrong} where they do not belong");
        }

        // Sit down beside the place a real herd is about to use, on every world, and
        // write down twenty minutes. The herds follow their own year.
        [EcologyCheck]
        static IEnumerator Waterhole(Expedition game)
        {
            string wanted=Environment.GetEnvironmentVariable("HELIOPAUSE_SIT")??"";
            int original=OceanWorld.World;
            string kept=LifeLedger.Save();
            game.enabled=false;
            game.GetComponent<CharacterController>().enabled=false;
            var stops=new[]{LifeStation.Water,LifeStation.Bask,LifeStation.Feed,LifeStation.Feed};
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            for(int site=0;site<3;site++)
            {
                if(wanted!="" && !wanted.Contains(OceanWorld.Name(world)[0])) continue;
                OceanWorld.World=world;
                LifeAtlas.Forget();
                LifeLedger.Clear();
                if(!Bench(world,stops[world],300+world*10+site,out var home,out double start,out double e,out double n)) throw new InvalidOperationException($"Nowhere to sit on {OceanWorld.Name(world)}");
                BinarySystem.Reset(start);
                var at=home.summer.sites[HerdHome.Bed];
                LifeScript.Where(home,start+170,out var goal);
                // The ship waits on the far side of the seat.
                var out_=new Vector2((float)(e-goal.East),(float)(n-goal.North)).normalized;
                foreach(var step in Fly(game,e+out_.x*110,n+out_.y*110)) yield return step;
                void Settle()
                {
                    if(!OceanWorld.TryFloor(e,n,out float y)) y=OceanWorld.IntactHeight(e,n);
                    game.transform.position=Quaternion.Inverse(game.Rotation)*new Vector3((float)(e-game.Latitude*OceanWorld.Radius),y-game.Local.Position.y,(float)(n-game.SurfaceAngle*OceanWorld.Radius));
                    game.eyes.transform.position=game.transform.position+Vector3.up*1.1f;
                }
                Settle();
                using var field=new FaunaField(game);
                var diary=new Diary();
                var kinds=new HashSet<int>();
                float nearest=999,sky=0;
                int most=0;
                for(int i=0;i<1200/Step;i++)
                {
                    BinarySystem.Advance(Step);
                    if(i%200==0) { game.weather.Simulate(game,1f/60); Settle(); }
                    field.Tick(Step,false);
                    diary.Watch(field,i*Step);
                    most=Math.Max(most,field.Count);
                    for(int k=0;k<field.Count;k++)
                    {
                        kinds.Add(field[k].Species);
                        nearest=Mathf.Min(nearest,(float)Math.Sqrt((field[k].East-e)*(field[k].East-e)+(field[k].North-n)*(field[k].North-n)));
                    }
                    if(i%1200==0 && Environment.GetEnvironmentVariable("HELIOPAUSE_TRACE")=="1") Debug.Log($"LIFE {i*Step:F0} s "+field.Moods());
                    if(i%400==0) { sky=Mathf.Max(sky,field.Kites.Count); yield return null; }
                }
                var season=LifeClock.Season(home.key,start,out _);
                Debug.Log($"SIT {OceanWorld.Name(world)} at {stops[world]} of the {Names[home.species]}s, {season}, sun {field.SunHeight:F0} degrees, up to {most} animals of {string.Join(" and ",kinds.Select(k=>Names[k]))}, nearest {nearest:F0} m, {field.Colonies.Count} towns, {sky:F0} kites in this sky");
                foreach(var (when,what) in diary.Lines) Debug.Log(FormattableString.Invariant($"SIT   {(int)when/60:00}:{(int)when%60:00}  {what}"));
                Debug.Log("LIFE   "+field.Pools());
                Check(diary.Kinds.Count>=3 && diary.Farthest<130,$"twenty minutes beside a real herd on {OceanWorld.Name(world)} show {diary.Kinds.Count} kinds of event in {diary.Lines.Count} lines, calves within {diary.Farthest:F0} m, the nearest animal at {nearest:F0} m");
            }
            OceanWorld.World=original;
            LifeAtlas.Forget();
            LifeLedger.Load(kept);
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            game.transform.position=new Vector3(0,.05f,-1);
            game.eyes.transform.position=new Vector3(0,1.67f,-1);
            game.enabled=true;
            game.GetComponent<CharacterController>().enabled=true;
        }

        // A herd that comes to such a place in three minutes, by daylight, and firm
        // ground some thirty metres from it.
        internal static bool Bench(int world,LifeStation station,int seed,out HerdHome home,out double start,out double e,out double n)
        {
            var random=new Random(seed);
            // A random square on the equator almost never contains
            // a cold-rim herd. Start at the surveyed lichen bank instead.
            bool lumen=world==2;
            for(int tries=0;tries<(lumen?1:900);tries++)
            {
                uint deme=lumen?LifeAtlas.DemeOf(RimFamily):LifeAtlas.DemeAt((random.NextDouble()-.5)*160000,(random.NextDouble()-.5)*160000);
                LifeAtlas.Survey(deme);
                foreach(var h in LifeAtlas.Herds(deme))
                {
                    if(h.species!=(lumen?Lowmane:world)) continue;
                    double from=lumen?0:random.NextDouble()*LifeClock.YearSeconds;
                    for(double t=from;t<from+3*LifeClock.YearSeconds;t+=lumen?15:30)
                    {
                        if(!LifeScript.Where(h,t+170,out var plan) || plan.Station!=station || plan.Moving || plan.ActAge>20 || plan.ActLeft<120) continue;
                        if(SolarSystem.Surface(world,plan.East/LifeLand.Radius(world),plan.North/LifeLand.Radius(world),5,t+600).Direction.y<.3f) continue;
                        for(int i=0;i<16;i++)
                        {
                            double a=i*Math.PI/8,x=plan.East+38*Math.Sin(a),z=plan.North+38*Math.Cos(a);
                            if(!LifeLand.Sample(x,z,out var g) || g.Water<.8f || g.Slope>14 || g.Canopy>.3f) continue;
                            (home,start,e,n)=(h,t,x,z);
                            return true;
                        }
                    }
                }
            }
            (home,start,e,n)=(null,0,0,0);
            return false;
        }

        // Walk with a herd through a third of its year: down to the water, on the
        // seasonal path, through the births. It must keep to its year, stay where it
        // belongs and lose nobody without a reason. HELIOPAUSE_YEAR=1 follows a whole
        // year, two hours of ours.
        [EcologyCheck]
        static IEnumerator Wanderer(Expedition game)
        {
            int original=OceanWorld.World;
            string kept=LifeLedger.Save(),wanted=Environment.GetEnvironmentVariable("HELIOPAUSE_SIT")??"";
            double share=double.TryParse(Environment.GetEnvironmentVariable("HELIOPAUSE_YEAR"),out double asked) && asked>0?asked:.35;
            game.enabled=false;
            for(int species=0;species<=Frostback;species++)
            {
                if(wanted!="" && !wanted.Contains(OceanWorld.Name(species)[0])) continue;
                OceanWorld.World=species;
                LifeAtlas.Forget();
                LifeLedger.Clear();
                HerdHome home=null;
                foreach(var step in Visit(game,species,LifeStation.Feed,110,h=>home=h)) yield return step;
                using var field=new FaunaField(game);
                var gaps=new List<float>();
                var acts=new SortedDictionary<FaunaAct,int>();
                var where=new SortedDictionary<string,SortedDictionary<FaunaAct,int>>();
                var faults=new SortedDictionary<string,int>();
                var lost=new List<string>();
                var alive=new Dictionary<int,uint>();
                double began=LifeClock.Now;
                int births=0,least=99,held=0,longest=0;
                var line=new Vector2(1,0);
                double heldFrom=0;
                (double e,double n) last=default;
                for(int i=0;i<share*LifeClock.YearSeconds/Step;i++)
                {
                    if(i%100==0)
                    {
                        // Keep to the side of the herd, on ground that carries a ship.
                        LifeScript.Where(home,LifeClock.Now,out var plan);
                        for(int k=0;k<16;k++)
                        {
                            var way=(Vector2)(Quaternion.Euler(0,0,(k%2==0?1:-1)*(k+1)/2*22.5f)*line);
                            double x=plan.East+way.x*110,z=plan.North+way.y*110;
                            if(OceanWorld.IntactHeight(x,z)<1) continue;
                            line=way;
                            game.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,OceanWorld.IntactHeight(x,z)+2,Vector3.zero);
                            break;
                        }
                        game.weather.Simulate(game,1f/60);
                        Physics.SyncTransforms();
                    }
                    BinarySystem.Advance(Step);
                    field.Tick(Step,false);
                    if(i%2000==0) yield return null;
                    if(i%600==0 && Environment.GetEnvironmentVariable("HELIOPAUSE_TRACE")=="1") Debug.Log($"LIFE {i*Step:F0} s sun {field.SunHeight:F0} "+field.Course(home.key));
                    if(i%100!=0 || i<200) continue;
                    double e=0,n=0;
                    int count=0;
                    var now=new Dictionary<int,uint>();
                    for(int k=0;k<field.Count;k++)
                    {
                        var p=field[k];
                        if(p.Herd!=home.key) continue;
                        now[p.Seat]=p.Id;
                        LifeScript.Stand(home,p.Seat,LifeClock.Now,out double x,out double z,out _,out _);
                        e+=p.East-x; n+=p.North-LifeLand.Nearest(z,p.North);
                        count++;
                        acts[p.Act]=acts.TryGetValue(p.Act,out int c)?c+1:1;
                        LifeScript.Where(home,LifeClock.Now,out var at);
                        string spot=at.Moving?"on the move":at.Station.ToString();
                        if(!where.TryGetValue(spot,out var table)) where[spot]=table=new();
                        table[p.Act]=table.TryGetValue(p.Act,out c)?c+1:1;
                        if(Breach(species,p.East,p.North,null) is {} fault) faults[fault]=faults.TryGetValue(fault,out c)?c+1:1;
                    }
                    if(count==0) continue;
                    foreach(var (seat,id) in now) if(alive.Count>0 && (!alive.TryGetValue(seat,out uint before) || before!=id)) births++;
                    foreach(var (seat,id) in alive) if(!now.TryGetValue(seat,out uint after) || after!=id) lost.Add($"{(LifeClock.Now-began)/60:F0} min seat {seat}{(LifeLedger.Of(home.key)?.Any(r=>r.seat==seat)==true?" by a hunter":"")}");
                    alive=now;
                    least=Math.Min(least,count);
                    float gap=(float)Math.Sqrt(e*e+n*n)/count;
                    gaps.Add(gap);
                    // Standing still, far from where it should be, is a herd that found no way.
                    if(gap>90 && Math.Abs(e/count-last.e)+Math.Abs(n/count-last.n)<200) { if(held++==0) heldFrom=LifeClock.Now; longest=Math.Max(longest,held*5); } else held=0;
                    last=(e/count,n/count);
                }
                gaps.Sort();
                int total=acts.Values.Sum();
                Debug.Log($"LIFE {share:F2} of a year with {Names[species]}s: {string.Join(", ",acts.OrderByDescending(a=>a.Value).Select(a=>$"{a.Key} {100f*a.Value/total:F1}%"))}");
                foreach(var (spot,table) in where)
                {
                    int sum=table.Values.Sum();
                    Debug.Log($"LIFE   {spot}, {100f*sum/total:F0}% of the year: {string.Join(", ",table.OrderByDescending(a=>a.Value).Take(6).Select(a=>$"{a.Key} {100f*a.Value/sum:F0}%"))}");
                }
                if(lost.Count>0) Debug.Log("LIFE gone: "+string.Join(", ",lost)+$", {field.PredationCount} taken by the hunter in {field.AttemptCount} attempts");
                foreach(var pair in faults) Debug.Log($"LIFE found {pair.Key} {pair.Value} times of {total}");
                int misplaced=faults.Values.Sum();
                Check(gaps.Count>400 && gaps[gaps.Count/2]<60 && gaps[gaps.Count*19/20]<200 && longest<400 && misplaced<total/50,
                    $"{share:F2} of a year beside {Names[species]}s: median {gaps[gaps.Count/2]:F0} m from their script, 95% within {gaps[gaps.Count*19/20]:F0} m, held up for at most {longest} s, {births} came and {lost.Count} went, never fewer than {least}, {100f*misplaced/total:F1}% of the time out of place");
            }
            OceanWorld.World=original;
            LifeAtlas.Forget();
            LifeLedger.Load(kept);
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            game.enabled=true;
        }

        // Walk up to the homes of those who own one: a pair in its wood, a band on
        // its crag, a town, and the den.
        [EcologyCheck]
        static IEnumerator Trespass(Expedition game)
        {
            int original=OceanWorld.World;
            string kept=LifeLedger.Save();
            LifeLedger.Clear();
            game.enabled=false;
            game.GetComponent<CharacterController>().enabled=false;
            foreach(var (world,species) in new[]{(0,Ferndiver),(2,Ferndiver),(0,Ledgehorn),(3,Ledgehorn),(0,Riftstalker),(1,Riftstalker)})
            {
                OceanWorld.World=world;
                LifeAtlas.Forget();
                var random=new Random(70+world*9+species);
                HerdHome home=null;
                HerdPlan plan=default;
                double e=0,n=0;
                for(int tries=0;tries<900 && home==null;tries++)
                {
                    uint deme=LifeAtlas.DemeAt((random.NextDouble()-.5)*300000,(random.NextDouble()-.5)*300000);
                    LifeAtlas.Survey(deme);
                    foreach(var h in LifeAtlas.Herds(deme))
                    {
                        if(h.species!=species || !LifeScript.Where(h,LifeClock.Now+60,out plan)) continue;
                        for(int i=0;i<16 && home==null;i++)
                        {
                            double a=i*Math.PI/8,x=plan.East+115*Math.Sin(a),z=plan.North+115*Math.Cos(a);
                            if(LifeLand.Sample(x,z,out var g) && g.Water>1 && g.Slope<22) (home,e,n)=(h,x,z);
                        }
                        if(home!=null) break;
                    }
                }
                if(home==null) throw new InvalidOperationException($"No {Names[species]} on {OceanWorld.Name(world)}");
                foreach(var step in Fly(game,e+(e-plan.East)*.35,n+(n-plan.North)*.35)) yield return step;
                using var field=new FaunaField(game);
                var seen=new List<string>();
                var acts=new HashSet<FaunaAct>();
                float near=999,first=0,left=0,climb=0,start=0;
                int cast=0;
                string closest="";
                for(int i=0;i<240/Step;i++)
                {
                    float t=i*Step;
                    // A minute of stillness, then in at a stroll, straight at the nearest one.
                    int who=-1;
                    float best=9999;
                    for(int k=0;k<field.Count;k++)
                    {
                        if(field[k].Herd!=home.key) continue;
                        float d=(float)Math.Sqrt((field[k].East-e)*(field[k].East-e)+(field[k].North-n)*(field[k].North-n));
                        if(d<best) (best,who)=(d,k);
                    }
                    if(who>=0 && t>60 && best>2)
                    {
                        e+=(field[who].East-e)/best*1.3*Step;
                        n+=(field[who].North-n)/best*1.3*Step;
                    }
                    if(!OceanWorld.TryFloor(e,n,out float y)) y=OceanWorld.IntactHeight(e,n);
                    game.transform.position=Quaternion.Inverse(game.Rotation)*new Vector3((float)(e-game.Latitude*OceanWorld.Radius),y-game.Local.Position.y,(float)(n-game.SurfaceAngle*OceanWorld.Radius));
                    game.eyes.transform.position=game.transform.position+Vector3.up*1.6f;
                    BinarySystem.Advance(Step);
                    field.Tick(Step,false);
                    cast=0;
                    for(int k=0;k<field.Count;k++)
                    {
                        var p=field[k];
                        if(p.Herd!=home.key) continue;
                        cast++;
                        acts.Add(p.Act);
                        if(first==0 && t>60 && (p.Notice!=Vector2.zero || p.Watching || p.Act==FaunaAct.Freeze)) first=best;
                        bool gone=p.Speed>2.4f || p.Leap>0;
                        if(left==0 && t>60 && gone) { left=best; start=field.GroundOf(k); }
                        if(left>0) climb=Mathf.Max(climb,field.GroundOf(k)-start);
                    }
                    if(best<near)
                    {
                        near=best;
                        if(who>=0 && near<6) closest=FormattableString.Invariant($"{field[who].Act}, {field[who].Age}, {field[who].Speed:F1} m/s, alert {field[who].Alert.magnitude:F0}")+field.Walled(who);
                    }
                    if(i%2000==0) { game.weather.Simulate(game,1f/60); yield return null; }
                }
                if(closest!="") Debug.Log($"LIFE the nearest {Names[species]} on {OceanWorld.Name(world)}, at {near:F1} m after {240} s: {closest}");
                Check(cast>0 && first>0 && left>0,$"on {OceanWorld.Name(world)} {cast} of a {Names[species]} home notice a walker at {first:F0} m and leave at {left:F0} m. He gets no nearer than {near:F1} m{(species==Ledgehorn?$", and they end {climb:F0} m higher":"")}: {string.Join(", ",acts.OrderBy(a=>a))}");
            }
            OceanWorld.World=original;
            LifeAtlas.Forget();
            LifeLedger.Load(kept);
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            game.transform.position=new Vector3(0,.05f,-1);
            game.eyes.transform.position=new Vector3(0,1.67f,-1);
            game.enabled=true;
            game.GetComponent<CharacterController>().enabled=true;
        }
    }
}
#endif
