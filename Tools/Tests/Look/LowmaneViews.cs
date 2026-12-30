using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("lowmane-dung")]
        static IEnumerator LowmaneDroppings(Vector3 spot,Vector3 light)
        {
            OceanWorld.World=2;
            Helmet(false);
            game.Pack.Stow();
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            BinarySystem.Reset(953179);
            yield return Frames(240);
            game.enabled=false;
            var plants=game.weather.GetComponent<FloraField>();
            double e=game.Latitude*OceanWorld.Radius+14,n=game.SurfaceAngle*OceanWorld.Radius+16;
            float best=-1,y=0;
            for(int i=0;i<250;i++)
            {
                double x=game.Latitude*OceanWorld.Radius+14+.4*(i%16),z=game.SurfaceAngle*OceanWorld.Radius+16+.4*(i/16);
                if(!OceanWorld.TryFloor(x,z,out float h) || OceanWorld.OverlapsRock(x,z,1) || Grade(x,z)>10) continue;
                float depth=game.weather.Snow.On(x,z,h,Vector3.up).depth;
                if(depth>best) (e,n,y,best)=(x,z,h,depth);
            }
            var heap=new LowmaneDung{frozen=true};
            heap.Eat(180,0);
            heap.Drop(new Place(2,e,n,0));
            var pat=heap.Pat(845);
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var target=Place(e,n,y)+up*.035f;
            var eye=target+up*.43f+Quaternion.Inverse(game.Rotation)*new Vector3(.38f,0,.44f);
            for(int i=0;i<65 || UnityEditor.ShaderUtil.anythingCompiling;i++)
            {
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
                game.eyes.fieldOfView=34;
                game.weather.Simulate(game,1f/60);
                plants.Refresh(false);
                game.Fauna.Tick(0);
                game.Fauna.DrawPat(pat,n,1);
                yield return Frames(1);
            }
            Save("lowmane-dung");
            string report=$"Staged {pat.units*5} g on snow {best}\n";
            const uint key=RunChecks.RimFamily;
            LifeAtlas.Forget();
            LifeAtlas.Survey(LifeAtlas.DemeOf(key));
            var home=LifeAtlas.Home(key);
            var bed=home.summer.At(HerdHome.Bed);
            double start=0;
            for(;start<2*SolarSystem.DayOf(2);start+=600)
            {
                var sky=WorldClimate.DayAt(2,bed.East/OceanWorld.Radius,bed.North/OceanWorld.Radius,bed.Height,start);
                if(sky.Sunlit && sky.Sunset is > 36*3600 and < 37*3600) break;
            }
            double lead=1800*LifeHash.Unit(key,910);
            start=1800*Math.Floor((start+lead)/1800)+900-lead;
            var sample=new CrewWildlife.Sample{pose=new FaunaContact{Species=FaunaKinds.Lowmane,Herd=key},dung=heap,
                slope=Vector3.up,guardian=255,partner=255,quarry=255};
            if(!FaunaPopulation.Profile(ref sample.pose,start)) throw new InvalidOperationException("Missing seat");
            sample.dung.seeds=3;
            sample.dung.swallowed=6;
            sample.dung.fade=.42f;
            var frame=new CrewWildlife.Frame{Herds=new[]{key},Count=1};
            using(var memory=new System.IO.MemoryStream())
            {
                using var writer=new System.IO.BinaryWriter(memory);
                CrewWildlife.Head(writer,2,OceanWorld.Seed(2),start,true,in frame,1);
                sample.Write(writer,2,in frame);
                memory.Position=0;
                using var reader=new System.IO.BinaryReader(memory);
                var incoming=new CrewWildlife.Sample[1];
                if(CrewWildlife.Decode(reader,incoming,out _,out _,out _,out _,out _)!=Verdict.Applied ||
                    !incoming[0].dung.Equals(sample.dung)) throw new InvalidOperationException("Guest lost heap");
                report+="Crew round trip passed\n";
            }
            game.StopTurn(Quaternion.identity);
            var guts=new LowmaneDung[home.seats];
            int rounds=0,pits=0,ripe=0;
            var meals=new int[4];
            double chewing=0;
            int previous=-1;
            for(int i=0;i<48;i++)
            {
                double t=start+1800*i;
                BinarySystem.Reset(t);
                if(!LifeScript.Where(home,t,out var plan) || plan.Act!=FaunaAct.Graze) continue;
                rounds++;
                var w=new Watch{home=home,time=t,toEast=plan.East,toNorth=LifeLand.Nearest(plan.North,0)};
                (w.east,w.north)=(w.toEast+7,w.toNorth+7);
                (w.ground,w.aim)=(OceanWorld.IntactHeight(w.east,w.north),OceanWorld.IntactHeight(w.toEast,w.toNorth));
                if(plan.Site!=previous)
                {
                    game.Local.ManualEntry((w.east+37)/OceanWorld.Radius,w.north/OceanWorld.Radius,w.ground+4,Vector3.zero);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                }
                Set("Sun",SolarSystem.Observe(game));
                for(int f=0;f<(plan.Site!=previous?45:2);f++)
                {
                    Aim(w,60);
                    game.weather.Simulate(game,1f/30);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                previous=plan.Site;
                plants.AdvanceForage(.1f);
                var day=new Stovecushion.Day(plan.East,plan.North,w.aim,0,t,0);
                if(day.Colour>.9f) ripe++;
                // Let each seat take every reachable root, without charging for walking.
                for(byte j=0;j<home.seats;j++)
                {
                    var p=new FaunaContact{Species=FaunaKinds.Lowmane,Herd=key,Seat=j,Scale=1};
                    if(!FaunaPopulation.Profile(ref p,t)) continue;
                    LifeScript.Stand(home,j,t,out p.East,out p.North,out float a,out _);
                    p.Direction=new Vector2(Mathf.Sin(a),Mathf.Cos(a));
                    if(!OceanWorld.TryFloor(p.East,p.North,out float floor)) continue;
                    while(plants.FindFood(in p,floor,Vector3.up,double.PositiveInfinity,0,out var root) && plants.Claim(in root,p.Id))
                    {
                        float ate=plants.Crop(in root,p.Id,5,out int seeds);
                        if(ate<=0) break;
                        guts[j].Eat(ate,seeds);
                        chewing+=ate;
                        meals[root.kind]++;
                        pits+=seeds;
                    }
                }
            }
            report+=$"Herd {key} seats {home.seats} start {start} 48 half hours grazed {rounds} ripe {ripe} meals {string.Join(",",meals)} seconds {chewing} dry intake {guts.Sum(g=>g.grams)} pits {pits}\n";
            System.IO.File.WriteAllText(System.IO.Path.Combine(Folder,"lowmane-day.txt"),report);
            game.enabled=true;
        }

        [LookView("lowmane-thawfold")]
        static IEnumerator LowmaneThawfold(Vector3 spot,Vector3 light)
        {
            // The recorded lumen-thawfold channel. Stage one adult beside a
            // live root and let the same field as the herd choose its meal.
            const double east=940662.975,north=2913357.632;
            OceanWorld.World=2;
            BinarySystem.Reset();
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            if(!Bare(east,north,out float ground)) throw new InvalidOperationException("No channel");
            game.Local.ManualEntry((east+16)/OceanWorld.Radius,north/OceanWorld.Radius,ground+2.6f,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Set("Sun",SolarSystem.Observe(game));
            var plants=game.weather.GetComponent<FloraField>();
            var bank=Place(east,north,ground);
            game.eyes.transform.SetPositionAndRotation(bank+new Vector3(0,1,-3),Quaternion.LookRotation(new Vector3(0,-1,3)));
            for(int i=0;i<150;i++)
            {
                game.weather.Simulate(game,1f/60);
                plants.Refresh(false);
                yield return Frames(1);
            }
            plants.AdvanceForage(.05f);
            var p=new FaunaContact{Species=FaunaKinds.Lowmane,Id=7,Scale=1,East=east-1.3,North=north,
                Direction=Vector2.right,Up=Vector3.up,Normal=Vector3.up,Travel=Vector2.up};
            if(!plants.FindFood(in p,ground,Vector3.up,double.PositiveInfinity,0,out var tip,true) ||
                tip.name!="Thawfold" || !plants.Claim(in tip,p.Id) || !plants.Standing(in tip))
                throw new InvalidOperationException($"No open fan, found {tip.name}");
            p.East=tip.east-Forage.Reach(p.Species);
            p.North=tip.north;
            if(!Bare(p.East,p.North,out float feet)) throw new InvalidOperationException("No footing");
            p.Position=Place(p.East,p.North,feet);
            p.Forward=Vector3.right;
            p.Plant=tip.Offset(in p);
            p.Act=FaunaAct.Graze;
            p.Feeding=true;
            p.FeedingOn=tip.name;
            p.Graze=1;
            var root=Place(tip.east,tip.north,tip.ground);
            var models=new FaunaModels();
            IEnumerator Feed()
            {
                while(true)
                {
                    models.Draw(p,true,1.7f);
                    models.Flush();
                    yield return null;
                }
            }
            var feeding=game.StartCoroutine(Feed());
            yield return Still("lowmane-fan",root+new Vector3(.9f,2.1f,-2.4f),root+new Vector3(-.65f,.55f,0),Vector3.up,46);
            game.StopCoroutine(feeding);
            models.Dispose();
            plants.Crop(in tip,p.Id,4);
            for(uint id=10;id<20;id++)
                if(plants.Claim(in tip,id)) throw new InvalidOperationException("Herd reclaimed clipped fan");
            float Remaining()
            {
                if(!plants.SamplePlant(tip.east,tip.north,.005f,out var live,out float left) ||
                    live.Role!=FloraRole.PeatFormer) throw new InvalidOperationException("Runner lost");
                return left;
            }
            if(Remaining()!=FloraField.FanBase) throw new InvalidOperationException("Wrong bite depth");
            var bites=new List<CrewPlants.Change>();
            plants.CollectBrowse(bites,true);
            var bite=bites.Single(b=>b.kind==3 && b.x==tip.x && b.z==tip.z && b.site==tip.site);
            if(!bite.Valid()) throw new InvalidOperationException("Invalid bite for guest");
            var eye=root+new Vector3(.35f,1.85f,-.85f);
            var aim=root+Vector3.up*.45f;
            yield return Still("thawfold-clipped",eye,aim,Vector3.up,41);
            double day=SolarSystem.DayOf(2);
            BinarySystem.Reset(day*.1);
            plants.AdvanceForage(.05f);
            float middle=Remaining();
            if(middle<=FloraField.FanBase || middle>=1) throw new InvalidOperationException("No partial regrowth");
            BinarySystem.Reset(day);
            plants.AdvanceForage(.05f);
            if(Remaining()!=1) throw new InvalidOperationException("No new fan");
            // Replay the bite into a field with no local record of it.
            if(!plants.ApplyBrowse(in bite,day*.1) || Remaining()!=middle)
                throw new InvalidOperationException("Guest regrowth differs");
            plants.AdvanceForage(.05f);
            Debug.Log(FormattableString.Invariant($"LOOK Thawfold {tip.east:F3},{tip.north:F3} left {bite.clipped} then {middle} then {Remaining()}"));
            yield return Still("thawfold-renewed",eye,aim,Vector3.up,41);
            BinarySystem.Reset();
            game.enabled=true;
        }

        // A wild family on its own round beside a channel. Nobody is placed and no
        // plant is cropped by hand: wait until one of them lowers its head to an
        // open fan, then look on from the side. ThawfoldFamily in LowmaneChecks.cs
        // finds such places, HELIOPAUSE_CHANNEL=family,time tries another one.
        [LookView("lowmane-channel")]
        static IEnumerator LowmaneChannel(Vector3 spot,Vector3 light)
        {
            var place=(Environment.GetEnvironmentVariable("HELIOPAUSE_CHANNEL") is {Length:>0} asked?asked:"1322541024,208920").Split(',');
            uint key=uint.Parse(place[0]);
            double start=double.Parse(place[1],System.Globalization.CultureInfo.InvariantCulture);
            OceanWorld.World=2;
            Helmet(false);
            LifeAtlas.Forget();
            LifeAtlas.Survey(LifeAtlas.DemeOf(key));
            var h=LifeAtlas.Home(key);
            if(h==null || !LifeScript.Where(h,start,out var plan) || plan.Act!=FaunaAct.Graze) throw new InvalidOperationException("No family grazes there.");
            var w=new Watch{home=h,time=start,toEast=plan.East,toNorth=LifeLand.Nearest(plan.North,0)};
            var sky=SolarSystem.Surface(2,w.toEast/OceanWorld.Radius,w.toNorth/OceanWorld.Radius,20,start).Direction;
            var sunward=new Vector2(sky.x,sky.z).normalized;
            (w.east,w.north)=(w.toEast+sunward.x*13,w.toNorth+sunward.y*13);
            (w.ground,w.aim)=(OceanWorld.IntactHeight(w.east,w.north),OceanWorld.IntactHeight(w.toEast,w.toNorth));
            yield return Attend(w,2);
            var field=game.Fauna;
            var plants=game.weather.GetComponent<FloraField>();
            var eye=game.eyes.transform;
            void Tick(float dt,bool draw)
            {
                BinarySystem.Advance(dt);
                if(draw)
                {
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,dt);
                    plants.Refresh(false);
                }
                field.Tick(dt,draw);
            }
            int Of(uint id)
            {
                for(int i=0;i<field.Count;i++) if(field[i].Id==id) return i;
                return -1;
            }
            // A fan is only as tall as what is left of it.
            float Left(double e,double n) => plants.SamplePlant(e,n,.005f,out _,out float left)?left:-1;
            // Let exposure and shadows settle while hardly any time passes.
            IEnumerator Rest(int frames)
            {
                for(int i=0;i<frames;i++) { Tick(1f/2000,true); yield return Frames(1); }
                while(UnityEditor.ShaderUtil.anythingCompiling) yield return Frames(1);
            }
            int meals=0,hidden=0;
            for(int i=0;i<6000;i++)
            {
                bool draw=i%10==0;
                if(draw) Aim(Upon(w),60);
                Tick(.05f,draw);
                if(draw) yield return Frames(1);
                int who=-1;
                for(int j=0;j<field.Count && who<0;j++)
                    if(field[j].Herd==key && field[j].Maturity>=1 && field[j].Feeding && field[j].FeedingOn=="Thawfold" && field[j].Graze is >.05f and <.4f) who=j;
                if(who<0) continue;
                var p=field[who];
                double east=p.East+p.Plant.x,north=p.North+p.Plant.y;
                if(Left(east,north)<1 || !OceanWorld.TryFloor(east,north,out float soil) || !plants.FanRim(east,north,out float rim)) continue;
                meals++;
                var root=Place(east,north,soil);
                // From the side, a little ahead of the animal, with the light behind.
                var ahead=new Vector2(p.Direction.x,p.Direction.y).normalized;
                var spots=new List<(float score,Vector3 eye)>();
                for(int a=0;a<24;a++)
                foreach(float far in new[]{2.7f,3.3f})
                foreach(float high in new[]{1.35f,1.7f})
                {
                    var way=new Vector2(Mathf.Sin(a*Mathf.PI/12),Mathf.Cos(a*Mathf.PI/12));
                    float along=Vector2.Dot(way,ahead);
                    if(along is < -.35f or >.75f || !OceanWorld.TryFloor(east+way.x*far,north+way.y*far,out float y) ||
                        y>soil+.8f || OceanWorld.OverlapsRock(east+way.x*far,north+way.y*far,.6f)) continue;
                    var from=Place(east+way.x*far,north+way.y*far,y+high);
                    bool crowded=false;
                    for(int j=0;j<field.Count && !crowded;j++)
                    {
                        if(j==who) continue;
                        var other=field[j].Position+Vector3.up*.8f;
                        var line=root-from;
                        crowded=(from+Mathf.Clamp01(Vector3.Dot(other-from,line)/line.sqrMagnitude)*line-other).magnitude<1.5f;
                    }
                    if(!crowded) spots.Add((.5f*Vector2.Dot(way,sunward)-Mathf.Abs(along-.2f)-.1f*far,from));
                }
                var aim=Vector3.Lerp(root,p.Position,.42f)+Vector3.up*.5f;
                bool clear=false;
                foreach(var (_,from) in spots.OrderByDescending(s=>s.score).Take(16))
                {
                    eye.SetPositionAndRotation(from,Quaternion.LookRotation(aim-from));
                    game.eyes.fieldOfView=46;
                    yield return Rest(4);
                    // No other plant may stand before the edge of the fan, the
                    // head on its way down, or the lower half of the picture.
                    clear=true;
                    var right=eye.right*.3f;
                    var edge=root+Vector3.up*(rim-soil);
                    foreach(var target in new[]{edge,edge+right,edge-right,edge+Vector3.up*.3f,root+Vector3.up*.3f,
                        Vector3.Lerp(root,p.Position,.45f)+Vector3.up*.6f,
                        game.eyes.ViewportToWorldPoint(new(.3f,.12f,1.8f)),game.eyes.ViewportToWorldPoint(new(.5f,.12f,1.8f)),game.eyes.ViewportToWorldPoint(new(.7f,.12f,1.8f))})
                    {
                        var way=target-from;
                        clear&=!plants.Identify(new Ray(from,way.normalized),way.magnitude-.22f,out _,out _,out _);
                    }
                    if(clear) break;
                }
                if(!clear) { hidden++; continue; }
                yield return Rest(30);
                who=Of(p.Id);
                if(who<0 || !field[who].Feeding || Left(east,north)<1) continue;
                void Shot(string label)
                {
                    int k=Of(p.Id);
                    var q=field[k];
                    plants.FanRim(east,north,out float edge);
                    float gap=(new Vector2((float)(east-q.East),(float)(north-q.North)).magnitude-Forage.Reach(q.Species)*q.Scale);
                    Debug.Log(FormattableString.Invariant($"LOOK {label} family {key} animal {q.Id} {q.Act} at {BinarySystem.Time:F2}, fan {east:F3},{north:F3} left {Left(east,north):F3}, {100*(edge-soil):F0} cm tall, head {q.Graze:F2} down, lips at {100*q.Lip*q.Scale:F0} cm, {100*gap:F0} cm short of the stalk, feeding on {q.FeedingOn}"));
                    Save(label);
                }
                Shot("lowmane-channel-lowers");
                bool bitten=false;
                for(int k=0;k<120 && Left(east,north)>FloraField.FanBase;k++)
                {
                    Tick(1f/60,true);
                    yield return Frames(1);
                    if(bitten || Left(east,north)>.85f) continue;
                    bitten=true;
                    yield return Rest(6);
                    Shot("lowmane-channel-bites");
                }
                if(!bitten || Left(east,north)!=FloraField.FanBase) { Debug.Log($"LOOK meal broken off at {Left(east,north):F2}"); continue; }
                // Wait until the head is out of the way of the fan.
                for(int k=0;k<360 && Of(p.Id) is >=0 and var on && field[on].Graze>.15f;k++) { Tick(1f/60,true); yield return Frames(1); }
                yield return Rest(20);
                if(Of(p.Id)<0) throw new InvalidOperationException("The animal is gone.");
                Shot("lowmane-channel-clipped");
                Debug.Log($"LOOK lowmane-channel took meal {meals}, {hidden} before it had no clear view");
                game.enabled=true;
                yield break;
            }
            throw new InvalidOperationException($"No clear meal in five minutes: {meals} begun, {hidden} without a clear view, {field.Count} animals, {plants.CompletedMeals} meals of any plant.");
        }

        [LookView("lumen-lowmane")]
        static IEnumerator LumenLowmane(Vector3 spot,Vector3 light)
        {
            RunChecks.LowmaneRig();
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=2;
            Set("InOrbit",false);
            BinarySystem.Reset();
            RunChecks.LowmaneCalendar();
            const uint key=RunChecks.RimFamily;
            LifeAtlas.Forget();
            LifeAtlas.Survey(LifeAtlas.DemeOf(key));
            var h=LifeAtlas.Home(key);
            if(h==null) throw new InvalidOperationException("Missing natural herd.");
            var bed=h.summer.At(HerdHome.Bed);
            var plants=game.weather.GetComponent<FloraField>();
            var field=game.Fauna;
            double lat=bed.East/OceanWorld.Radius,lon=bed.North/OceanWorld.Radius;
            double start=0;
            HerdPlan plan=default;
            for(double t=0;t<SolarSystem.DayOf(2);t+=180)
            {
                LifeScript.Where(h,t,out plan);
                if(plan.Act==FaunaAct.Graze && plan.ActLeft>350 && plan.ActAge>100 &&
                    plan.Site==HerdHome.FeedA && SolarSystem.Surface(2,lat,lon,bed.Height,t).Direction.y>.42f)
                {
                    start=t;
                    break;
                }
            }
            if(start==0) throw new InvalidOperationException("No daylight feeding interval.");
            BinarySystem.Reset(start);
            double shipE=plan.East+22,shipN=plan.North-27;
            float deck=OceanWorld.IntactHeight(shipE,shipN);
            deck=LandingSite.Survey(2,(int)shipE,(int)shipN,deck,out var land,out _)?
                land.Deck:deck-LandingGear.Feet[0].y;
            game.Local.ManualEntry(shipE/OceanWorld.Radius,shipN/OceanWorld.Radius,deck,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Clear)) throw new InvalidOperationException("Clear declined");
            LifeAtlas.Tick(plan.East,plan.North,1e9f);
            Vector3 At(double x,double z,float up) => Place(x,z,(OceanWorld.TryFloor(x,z,out float y)?y:OceanWorld.IntactHeight(x,z))+up);
            var eye=game.eyes.transform;
            void Look(float height)
            {
                var from=At(plan.East+12,plan.North+17,height);
                eye.SetPositionAndRotation(from,Quaternion.LookRotation(At(plan.East,plan.North,1)-from));
                game.eyes.fieldOfView=54;
            }
            Vector3 Centre()
            {
                var sum=Vector3.zero;
                for(int j=0;j<field.Count;j++) sum+=field[j].Position;
                return sum/Math.Max(1,field.Count);
            }
            void Watch()
            {
                var root=Centre();
                var from=root+new Vector3(-1,12,-3);
                eye.SetPositionAndRotation(from,Quaternion.LookRotation(root-from));
                game.eyes.fieldOfView=61;
            }
            void CheckRing()
            {
                if(field.Count!=10) throw new InvalidOperationException("Missing a family member.");
                var centre=Centre();
                int young=0;
                for(int i=0;i<field.Count;i++)
                {
                    var q=field[i];
                    var rel=q.Position-centre;
                    rel.y=0;
                    bool calf=q.Age==FaunaAge.Juvenile || q.Age==FaunaAge.Adolescent;
                    if(calf) young++;
                    if(q.Act!=FaunaAct.Ring || (calf ? rel.magnitude>2 : rel.magnitude<3) ||
                        Vector3.Dot(q.Forward,rel.normalized)<.85f)
                        throw new InvalidOperationException($"Exposed seat {q.Seat}, {q.Age}, {q.Act} at {rel.magnitude:F1} m.");
                    for(int j=0;j<i;j++)
                        if((q.Position-field[j].Position).sqrMagnitude<1.8f*1.8f)
                            throw new InvalidOperationException("Crowded ring.");
                }
                if(young!=2) throw new InvalidOperationException("Missing young.");
            }
            int bites=0;
            void Tick(bool draw)
            {
                BinarySystem.Advance(.05);
                if(draw)
                {
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,.05f);
                    plants.Refresh(false);
                }
                field.Tick(.05f,draw);
                for(int j=0;j<field.Count;j++)
                {
                    var q=field[j];
                    if(q.Species!=FaunaKinds.Lowmane) throw new InvalidOperationException("Non native grazer");
                    if(q.Feeding && q.Graze>.8f && plants.HasForage(in q)) bites++;
                }
            }
            for(int i=0;i<160 || UnityEditor.ShaderUtil.anythingCompiling;i++)
            {
                Look(2.25f);
                Tick(true);
                yield return Frames(1);
            }
            Save("lowmane-clear");
            for(int i=0;i<1100;i++)
            {
                bool draw=i%50==0;
                Tick(draw);
                if(draw) yield return Frames(1);
            }
            if(field.Count==0) throw new InvalidOperationException("Herd did not materialize");
            Physics.SyncTransforms();
            var detector=new LifeDetector();
            detector.Sweep(game,field,LifeDetector.SweepSeconds,0,eye.position,true);
            if(bites==0 || plants.CompletedMeals==0) throw new InvalidOperationException("No successful grazing.");
            if(detector.Count!=10 || Enumerable.Range(0,10).Any(i=>detector[i].Name!="LOWMANE"))
                throw new InvalidOperationException($"Detector picked up {detector.Count} animals.");
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Squall)) throw new InvalidOperationException("Storm declined");
            for(int i=0;i<560;i++)
            {
                bool draw=i<30 || i%10==0 || i>544;
                if(draw) Watch();
                Tick(draw);
                if(draw) yield return Frames(1);
            }
            CheckRing();
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Clear)) throw new InvalidOperationException("Clear declined");
            for(int i=0;i<580;i++)
            {
                bool draw=i<50 || i%15==0 || i>564;
                if(i==164) Save("lowmane-ring");
                if(draw) Watch();
                Tick(draw);
                if(draw) yield return Frames(1);
            }
            for(int i=0;i<field.Count;i++)
                if(field[i].Act==FaunaAct.Ring) throw new InvalidOperationException("Ring held after fair weather.");
            Debug.Log($"LOOK Lowmane ten scanner fixes, {plants.CompletedMeals} meals, closed and released a storm ring.");
            game.enabled=true;
        }
    }
}
