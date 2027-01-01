using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Metres of water over the bed, less than nought on dry land.
        static float Wet(double e,double n)=>OceanWorld.Waterline(e,n)-OpenOcean.Draft-OceanWorld.IntactHeight(e,n);

        // The nearest gentle bank a herd can walk to from here, as an offset two
        // metres short of the water.
        static bool Bank(double x,double z,out Vector2 edge)
        {
            edge=default;
            float best=116;
            for(int j=0;j<48;j++)
            {
                var ray=new Vector2(Mathf.Sin(j*Mathf.PI/24),Mathf.Cos(j*Mathf.PI/24));
                float At(float d)=>Wet(x+ray.x*d,z+ray.y*d);
                float r=6;
                while(r<best && At(r)<=0) r+=2;
                if(r<40 || r>=best) continue;
                if(At(r+6) is <.2f or >2 || At(r+10)<.2f || At(r-7) is >-.2f or <-1.8f || At(r-15) is >-.3f or <-3.5f) continue;
                best=r;
                edge=ray*(r-2);
            }
            return best<116;
        }

        // Swift where a session would land her, if there is a shore in reach. Else the
        // survey's own footing inland of a bank where the drinking views stand.
        static IEnumerator Ashore(Action<HomeSite,Vector2> found)
        {
            game.enabled=true;
            BinarySystem.Reset(0);
            double until=Time.realtimeSinceStartupAsDouble+150;
            var random=new System.Random(400);
            // Session 37 is the first with a shore in reach on the land of build 0521.
            for(uint seed=37;seed<100;seed++)
            {
                LandingSite site=default;
                Vector2 edge=default;
                bool survey=seed>=60 || Time.realtimeSinceStartupAsDouble>until;
                if(!survey)
                {
                    site=LandingSite.Find(seed);
                    if(!Bank(site.East,site.North,out edge)) site=default;
                }
                else if(RunChecks.Shore(random,out double e,out double n,out var inland))
                    for(int k=0;k<400 && !site.Valid;k++)
                    {
                        float d=48+k/20*3,a=(k%20-10)*4;
                        int x=(int)Math.Round((e+inland.x*d+inland.y*a)/4)*4,z=(int)Math.Round((n+inland.y*d-inland.x*a)/4)*4;
                        if(!LandingSite.Fits(x,z,out site) || !Bank(x,z,out edge)) site=default;
                    }
                yield return Frames(1);
                if(!site.Valid) continue;
                game.Local.Park(site);
                game.StopTurn(site.Pose);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                yield return Frames(150);
                HomeSite home=null;
                try { home=HomeViews.Cabin(game); }
                catch(InvalidOperationException e) { Debug.Log($"LOOK seed {seed} has a shore and no room for a cabin: {e.Message}"); }
                if(home==null) continue;
                Debug.Log($"LOOK shore seed {seed} {(survey?"surveyed":"session")} {site.East},{site.North}, water at {edge} from Swift");
                found(home,edge);
                yield break;
            }
            throw new InvalidOperationException("No Swift landing with a shore and room for a cabin");
        }

        [LookView("herd-pass")]
        static IEnumerator HerdPass(Vector3 spot,Vector3 light)
        {
            deadline+=1500;
            Helmet(false);
            game.Pack.Stow();
            if(game.Hull!=ShipType.Swift) throw new Exception("Expected Swift");
            HomeSite site=null;
            Vector2 water=default;
            yield return Ashore((home,edge)=>(site,water)=(home,edge));
            yield return Frames(120);
            double x=game.Latitude*OceanWorld.Radius,z=game.SurfaceAngle*OceanWorld.Radius;
            Vector2 Offset(double e,double n)=>new((float)(e-x),(float)(n-z));
            var house=Offset(site.Anchor.East+4.5,site.Anchor.North+1.5);
            var way=house.normalized;
            var world=game.Rotation*game.transform.position;
            var watcher=new Vector2(world.x,world.z);
            Vector2 Turned(Vector2 v,int k)
            {
                float a=(k%2==0?1:-1)*((k+1)/2)*.25f;
                return new Vector2(v.x*Mathf.Cos(a)+v.y*Mathf.Sin(a),v.y*Mathf.Cos(a)-v.x*Mathf.Sin(a));
            }
            bool Dry(Vector2 from,Vector2 to)
            {
                for(int k=0;k<=12;k++)
                {
                    var at=Vector2.Lerp(from,to,k/12f);
                    if(Wet(x+at.x,z+at.y)>-.35f) return false;
                }
                return true;
            }
            // The cut lies beside the herd's way. A Ferndiver must be able to walk
            // across it clear of the walls and without diving from the watcher.
            Vector2 pit=default,side=default,face=default;
            for(int k=0;k<100 && pit==default;k++)
            {
                var at=Turned(way,k%25)*(20+4*(k/25));
                face=(at-watcher).normalized;
                side=new Vector2(-face.y,face.x);
                if((at-watcher).magnitude<18 || !Dry(at+side*12,at-side*14)) continue;
                float wall=float.PositiveInfinity;
                for(int j=-14;j<=12;j++) wall=Mathf.Min(wall,(at+side*j-house).magnitude);
                if(wall>=8.5f) pit=at;
            }
            if(pit==default) throw new InvalidOperationException("No room for a cut");
            float Height(Vector2 at)=>OceanWorld.IntactHeight(x+at.x,z+at.y);
            float land=Height(pit);
            GroundLedger.Submit(new GroundChange(GroundKind.Dig,x+pit.x,land-.45f,z+pit.y,default,1.5f));
            yield return Frames(100);
            Physics.SyncTransforms();
            game.enabled=false;
            using var s=new Scene{East=x,North=z,Inland=way,Field=new FaunaField(game)};
            var field=s.Field;
            using var log=new StreamWriter(Path.Combine(Folder,"pass.txt"));
            const float dt=.05f;
            Vector2 start=house+way*20,feed=-way*23;
            for(int k=0;k<13;k++) if(Dry(house,house+Turned(way,k)*20)) { start=house+Turned(way,k)*20; break; }
            for(int k=0;k<13;k++) if(Dry(default,Turned(-way,k)*23)) { feed=Turned(-way,k)*23; break; }
            log.WriteLine($"Swift {x} {z} house {house} pit {pit} depth {land-OceanWorld.Height(x+pit.x,z+pit.y)} start {start} feed {feed} water {water} watcher {watcher} outside {game.Outside}");
            RunChecks.Leg Leg(Vector2 at,float until,bool wet=false)=>new(wet?LifeStation.Water:LifeStation.Feed,x+at.x,z+at.y,until,wet?FaunaAct.Drink:FaunaAct.Graze);
            Direct(s,LifeSeason.Plenty,Leg(start,3),Leg(feed,135),Leg(water,9999,true));
            // The route is the herd's alone. A plan moves the home of whoever gets it, and a pair stays on its patch.
            var route=FaunaField.Director;
            FaunaField.Director=(herd,now)=>herd==904?route(herd,now):null;
            RunChecks.Family(field,904,FaunaKinds.Reedhart,x+start.x,z+start.y,7,2);
            // Find a pair whose own first browse is across the cut.
            var den=pit+side*10;
            uint pair=905;
            float best=float.PositiveInfinity;
            Vector2 browse=default;
            for(uint id=905;id<30000;id++)
            {
                FaunaField.ShyPlan(id,0,x+den.x,z+den.y,LifeClock.Now,5,out var e,out var n,out var act);
                if(act!=FaunaAct.Graze || LifeAtlas.Home(id)!=null) continue;
                var to=Offset(e,n);
                float error=(to-(pit-side*12)).magnitude;
                if(error>=best || Vector2.Dot(to-pit,side)>-4 || !Dry(den,to)) continue;
                // It waits 45 s before it goes, so the same meal must still be on.
                FaunaField.ShyPlan(id,0,x+den.x,z+den.y,LifeClock.Now+100,5,out var e2,out var n2,out act);
                if(act!=FaunaAct.Graze || (Offset(e2,n2)-to).magnitude>.1f) continue;
                // No closer to the still watcher than a Ferndiver bears.
                float closest=float.PositiveInfinity;
                for(int k=0;k<=20;k++) closest=Mathf.Min(closest,(Vector2.Lerp(den,to,k/20f)-watcher).magnitude);
                if(closest<14) continue;
                (best,pair,browse)=(error,id,to);
            }
            if(float.IsInfinity(best)) throw new InvalidOperationException("No pair browses beyond the cut");
            var keep=new uint[]{904,pair};
            for(int i=0;i<2;i++)
            {
                var from=den+face*i*1.6f;
                if(field.Put(pair,FaunaKinds.Ferndiver,i,x+from.x,z+from.y,0,i==0,.4f,-1)==0)
                    throw new InvalidOperationException("No footing for a Ferndiver");
            }
            var last=field[field.Count-1];
            FaunaField.ShyPlan(pair,0,last.East,last.North,LifeClock.Now,last.AgeYears,out var oldE,out var oldN,out _);
            log.WriteLine($"Last seat at {Offset(last.East,last.North)} as bed would give male {Offset(oldE,oldN)}");
            field.PairBed(pair,x+den.x,z+den.y);
            log.WriteLine($"pair {pair} den {den} browse {browse} miss {best}");
            const int seconds=480;
            bool Fern(int t)=>t is 0 or 30 || t is >=40 and <=130 && t%5==0 || t is 145 or 160 or 180;
            bool Hart(int t)=>t is >0 and <=120 && t%15==0 || t>=135 && t%15==0;
            int ferns=0,harts=0;
            for(int t=0;t<seconds;t+=5) { if(Fern(t)) ferns++; if(Hart(t)) harts++; }
            var hart=new Sheet(harts,4);
            var fern=new Sheet(ferns,4);
            var tally=new SortedDictionary<(uint herd,int seat),(Vector2 at,float stay,float worst,float fed,float drunk,float froze,float browsed,float beyond,float meal,float longestMeal)>();
            bool rim=false,bank=false;
            Vector3 Up()=>Quaternion.Inverse(game.Rotation)*Vector3.up;
            // Around a place, from the first quarter with a clear line to it.
            IEnumerator Photo(Vector2 at,float range,Vector2 from,Sheet sheet,string label=null)
            {
                var aim=s.At(x+at.x,z+at.y,range*.05f);
                var across=new Vector2(-from.y,from.x);
                Vector3 eye=default;
                for(int j=0;j<12;j++)
                {
                    float angle=j==0?0:j*2.4f;
                    var v=at+range*(from*Mathf.Cos(angle)+across*Mathf.Sin(angle));
                    eye=s.At(x+v.x,z+v.y,range>8?3.2f:1.55f);
                    if(!Physics.Linecast(eye,aim,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) break;
                }
                game.eyes.fieldOfView=44;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye,Up()));
                for(int k=0;k<5;k++)
                {
                    game.weather.Simulate(game,dt);
                    field.Tick(0);
                    yield return Frames(1);
                }
                sheet?.Add();
                if(label!=null) Save(label);
            }
            Vector2 Seat(int index) => Offset(field[index].East,field[index].North);
            // The cut stays in the frame while the pair is near it.
            IEnumerator Pair(Sheet sheet,string label=null)
            {
                int who=s.Who(p=>p.Herd==pair);
                if(who<0) yield break;
                var at=Seat(who);
                float gap=(at-pit).magnitude;
                if(gap<16) yield return Photo(Vector2.Lerp(at,pit,.5f),5.5f+.75f*gap,face,sheet,label);
                else yield return Photo(at,5,face,sheet,label);
            }
            IEnumerator Drove(Sheet sheet,string label=null)
            {
                int who=s.Who(p=>p.Herd==904 && p.Act==FaunaAct.Drink);
                if(who<0) who=s.Who(p=>p.Herd==904);
                if(who<0) yield break;
                yield return Photo(Seat(who),label==null?12:9,side,sheet,label);
            }
            for(int i=0;i<seconds*20;i++)
            {
                BinarySystem.Advance(dt);
                field.Only(keep);
                field.Tick(dt,i%100==0);
                var hit=Trespass(field,dt);
                if(hit.home+hit.ship>0) log.WriteLine($"HIT {i} {hit.what}");
                for(int j=0;j<field.Count;j++)
                {
                    var p=field[j];
                    float cut=0;
                    if(GroundLedger.Open(p.East,p.North))
                    {
                        float y=GroundLedger.Land(0,p.East,p.North);
                        cut=y-GroundLedger.Top(p.East,p.North,y);
                    }
                    var m=field.Mind(j);
                    var at=Offset(p.East,p.North);
                    var key=(p.Herd,p.Seat);
                    if(!tally.TryGetValue(key,out var sum)) (sum.at,sum.browsed,sum.beyond)=(at,-1,-1);
                    // Time spent wanting to walk without getting a metre further.
                    if((at-sum.at).magnitude>1) (sum.at,sum.stay)=(at,0);
                    else if(m.Pace>.05f && m.Goal.magnitude>.15f) sum.worst=Mathf.Max(sum.worst,sum.stay+=dt);
                    if(p.Feeding) sum.fed+=dt;
                    if(p.Act==FaunaAct.Drink) sum.drunk+=dt;
                    if(p.Act==FaunaAct.Freeze) sum.froze+=dt;
                    if(p.Herd==pair && sum.beyond<0 && Vector2.Dot(at-pit,side)<-2) sum.beyond=i*dt;
                    // Count only feeding time within one grazing visit. A step between bites
                    // keeps the visit going, but the step itself earns no feeding time.
                    if(p.Herd!=pair || p.Act!=FaunaAct.Graze || Vector2.Dot(at-pit,side)>=-2 || (at-browse).magnitude>=6)
                        sum.meal=0;
                    else if(p.Feeding)
                    {
                        if(sum.browsed<0) sum.browsed=i*dt;
                        sum.meal+=dt;
                        sum.longestMeal=Mathf.Max(sum.longestMeal,sum.meal);
                    }
                    tally[key]=sum;
                    log.WriteLine(FormattableString.Invariant($"{i} {p.Herd} {p.Seat} {p.East-x:F3} {p.North-z:F3} {p.Act} {p.Feeding} {m.Pace:F2} {m.Goal.magnitude:F2} {cut:F3}"));
                }
                if(!rim && s.Who(p=>p.Herd==pair && Mathf.Abs(Vector2.Dot(Offset(p.East,p.North)-pit,side))<3)>=0)
                {
                    rim=true;
                    yield return Pair(null,"pass-pit");
                }
                if(!bank && i%20==0 && field.CountOf(FaunaAct.Drink)>=3)
                {
                    bank=true;
                    yield return Drove(null,"pass-drink");
                }
                if(i%100!=0) continue;
                int t=i/20;
                if(Fern(t)) yield return Pair(fern);
                if(Hart(t)) yield return Drove(hart);
                log.WriteLine($"TIME {t} {field.Trace(904)} {field.Pools()}");
                log.Flush();
                yield return Frames(1);
            }
            fern.Write("pass-fern");
            hart.Write("pass-hart");
            foreach(var (key,sum) in tally)
            {
                string line=FormattableString.Invariant($"SUMMARY herd {key.herd} seat {key.seat}: longest without a metre gained {sum.worst:F1} s, fed {sum.fed:F0} s, drank {sum.drunk:F0} s, froze {sum.froze:F0} s, past the cut at {sum.beyond:F0} s, browsed there at {sum.browsed:F1} s, most feeding in one grazing visit there {sum.longestMeal:F1} s");
                log.WriteLine(line);
                Debug.Log("LOOK "+line);
            }
            game.enabled=true;
        }
    }
}
