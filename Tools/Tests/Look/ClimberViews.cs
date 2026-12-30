using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // The climber on its cliffs and the burrowers in their town. Each view moves
    // the ship to real ground of the right kind, in daylight, and drives a field
    // of its own there.
    public static partial class LookViews
    {
        static bool Bare(double east,double north,out float ground)
        {
            ground=0;
            if(!OceanWorld.TryLand(east,north,out float deck,out _)) return false;
            ground=deck+LandingGear.Feet[0].y;
            return true;
        }

        static float Grade(double x,double z)
        {
            const double span=1.2;
            return Bare(x-span,z,out float a) && Bare(x+span,z,out float b) && Bare(x,z-span,out float c) && Bare(x,z+span,out float d)
                ? Mathf.Atan(Mathf.Sqrt((a-b)*(a-b)+(c-d)*(c-d))/(2*(float)span))*Mathf.Rad2Deg : 0;
        }

        // Look for ground that suits, then for one where the sun stands well up.
        static IEnumerator Settle(int seed,Func<double,double,bool> suits,double aside,float above,Action<double,double> found)
        {
            game.enabled=false;
            var random=new System.Random(seed);
            for(int trial=0;trial<600000;trial++)
            {
                double x=(random.NextDouble()-.5)*1.3*OceanWorld.Radius,z=(random.NextDouble()-.5)*2*Math.PI*OceanWorld.Radius;
                if(!Bare(x,z,out float ground) || ground<4 || !suits(x,z)) continue;
                game.Local.ManualEntry((x+aside)/OceanWorld.Radius,z/OceanWorld.Radius,ground+above,Vector3.zero);
                var sun=SolarSystem.Observe(game).Direction;
                if(sun.y is <.42f or >.86f) continue;
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                for(int i=0;i<150;i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
                Debug.Log(FormattableString.Invariant($"LOOK stands at {x:F0},{z:F0} height {ground:F1} sun {sun}"));
                found(x,z);
                yield break;
            }
            throw new InvalidOperationException("No such ground on this world.");
        }

        static bool Craggy(double x,double z)
        {
            if(Grade(x,z)<41) return false;
            int steep=0,shelf=0;
            for(int i=-5;i<=5;i++)
            for(int j=-5;j<=5;j++)
            {
                if(!Bare(x+i*5,z+j*5,out float y) || y<3) return false;
                float slope=Grade(x+i*5,z+j*5);
                if(slope>40) steep++; else if(slope<24) shelf++;
            }
            return steep>22 && shelf>14;
        }

        static readonly MethodInfo introduce=typeof(FaunaField).GetMethod("Introduce",Instance);
        static readonly FieldInfo bodies=typeof(FaunaField).GetField("animals",Instance);

        static void Join(FaunaField field,int seat,int size,double x,double z,double homeX,double homeZ,float heading,uint herd,bool kid=false,uint id=0)
        {
            if(!FaunaField.Ledge(x,z,out float y,out var up)) return;
            float life=14,age=kid?.5f:life*(.34f+.4f*seat/size);
            var p=new FaunaContact {Species=FaunaKinds.Ledgehorn,Herd=herd,Seat=(byte)seat,Rank=seat,Id=id!=0?id:herd*131u+(uint)seat+1,
                Male=seat%3!=2,LifespanYears=life,FullScale=seat%3!=2?1.06f:.94f,FamilySize=size,Sentinel=seat==2,Born=game.EcologyTime-FaunaPopulation.YearSeconds*age};
            FaunaPopulation.Grow(ref p,game.EcologyTime);
            introduce.Invoke(field,new object[]{p,x,z,y,up,heading});
            var all=(Array)bodies.GetValue(field);
            object animal=all.GetValue(field.Count-1);
            animal.GetType().GetField("homeX").SetValue(animal,homeX);
            animal.GetType().GetField("homeZ").SetValue(animal,homeZ);
            all.SetValue(animal,field.Count-1);
        }

        static void Fright(FaunaField field,Vector2 away)
        {
            var all=(Array)bodies.GetValue(field);
            for(int i=0;i<field.Count;i++)
            {
                object animal=all.GetValue(i);
                animal.GetType().GetField("shove").SetValue(animal,away);
                all.SetValue(animal,i);
            }
        }

        // Send the families away that belong to the place.
        static void Alone(FaunaField field)
        {
            field.Closed=true;
            for(int i=field.Count-1;i>=0;i--) if(field[i].Species!=FaunaKinds.Ledgehorn) remove.Invoke(field,new object[]{i});
        }

        static object Hop(FaunaField field,int i)
        {
            object animal=((Array)bodies.GetValue(field)).GetValue(i);
            return animal.GetType().GetField("hop").GetValue(animal);
        }
        static float Read(object of,string name) => Convert.ToSingle(of.GetType().GetField(name).GetValue(of));

        // Draw the field while the camera waits for the light to settle.
        static IEnumerator Portrait(FaunaField field,string label,Vector3 eye,Vector3 target,float fov)
        {
            IEnumerator Keep() { while(true) { field.Tick(0); yield return null; } }
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            game.eyes.fieldOfView=fov;
            var keep=game.StartCoroutine(Keep());
            yield return Settle(label);
            game.StopCoroutine(keep);
        }

        static void Step(FaunaField field,float dt,bool draw)
        {
            BinarySystem.Advance(dt);
            field.Tick(dt,draw);
        }

        // Empty its ground of the families that belong there.
        static FaunaField Empty()
        {
            var field=new FaunaField(game);
            field.Tick(0,false);
            field.Closed=true;
            return field;
        }

        static (double x,double z) Shelf(double x,double z,float low,float high,int seed,float reach=30)
        {
            var random=new System.Random(seed);
            for(int i=0;i<20000;i++)
            {
                double e=x+(random.NextDouble()-.5)*2*reach,n=z+(random.NextDouble()-.5)*2*reach;
                if(FaunaField.Ledge(e,n,out _,out var up) && !OceanWorld.OverlapsRock(e,n,1.3f) && Mathf.Acos(up.y)*Mathf.Rad2Deg is var g && g>low && g<high) return (e,n);
            }
            return (x,z);
        }

        [LookView("ledgehorn")]
        static IEnumerator Ledgehorn(Vector3 spot,Vector3 light)
        {
            double x=0,z=0;
            yield return Settle(4,Craggy,55,30,(e,n)=>(x,z)=(e,n));
            var field=Empty();
            var (sx,sz)=Shelf(x,z,24,34,3);
            Join(field,1,1,sx,sz,sx,sz,1.2f,21,id:7);
            light=SolarSystem.Observe(game).Direction;
            for(int i=0;i<900 && (i<60 || field[0].Speed>0 || field[0].Act==FaunaAct.Walk || field[0].Rest>0);i++) Step(field,.05f,false);
            for(int i=0;i<30;i++) Step(field,1f/60,true);
            var p=field[0];
            Debug.Log(FormattableString.Invariant($"LOOK ledgehorn act {p.Act} slope {Mathf.Acos(p.Normal.y)*Mathf.Rad2Deg:F0} scale {p.Scale:F2} soles {p.Soles}"));
            var up=Vector3.up;
            var side=Vector3.Cross(up,p.Forward).normalized;
            // From below, so that it stands against the sky.
            FaunaField.Ledge(p.East,p.North,out _,out var face);
            if(Vector3.Dot(game.Rotation*side,face)<0) side=-side;
            var flat=Vector3.ProjectOnPlane(p.Forward,up).normalized;
            var middle=p.Position+up*.55f;
            var skull=p.Position+p.Forward*.74f*p.Scale+p.Normal*.95f*p.Scale;
            yield return Portrait(field,"ledgehorn-side",middle+side*3.0f+flat*.9f-up*.75f,middle+up*.18f,40);
            yield return Portrait(field,"ledgehorn-far",middle+side*17+flat*5-up*6f,middle+up*1.5f,30);
            yield return Portrait(field,"ledgehorn-face",skull+side*.62f+flat*.62f-up*.02f,skull+up*.05f,40);
            var hoof=p.Position+p.Forward*.31f*p.Scale+side*.09f+up*.05f;
            yield return Portrait(field,"ledgehorn-hoof",hoof+side*.42f+flat*.34f+up*.17f,hoof+up*.015f,34);
            field.Dispose();
        }

        [LookView("ledgehorn-leap")]
        static IEnumerator LedgehornLeap(Vector3 spot,Vector3 light)
        {
            double x=0,z=0;
            yield return Settle(4,Craggy,55,30,(e,n)=>(x,z)=(e,n));
            var field=Empty();
            for(int k=0;k<5;k++)
            {
                var (sx,sz)=Shelf(x,z,4,36,3+k);
                Join(field,k<2?k:k+1,6,sx,sz,x,z,k,22);
            }
            light=SolarSystem.Observe(game).Direction;
            int who=-1;
            for(int i=0;i<24000 && who<0;i++)
            {
                // A fright now and then sends them up the rock.
                if(i%900<6) Fright(field,new Vector2(Mathf.Sin(i/900),Mathf.Cos(i/900)));
                Alone(field);
                Step(field,.05f,false);
                for(int k=0;k<field.Count;k++)
                {
                    var hop=Hop(field,k);
                    if(Read(hop,"span")<=0 || Read(hop,"gather")<.25f) continue;
                    var v=(Vector3)hop.GetType().GetField("velocity").GetValue(hop);
                    if(new Vector2(v.x,v.z).magnitude*Read(hop,"span") is >2f and <5.2f && v.y>1f) who=k;
                }
                if(i%400==0) yield return null;
            }
            if(who<0) throw new InvalidOperationException("Nobody leapt.");
            {
                var hop=Hop(field,who);
                var v=(Vector3)hop.GetType().GetField("velocity").GetValue(hop);
                float span=Read(hop,"span"),total=.35f+span+.35f;
                uint id=field[who].Id;
                var flat=new Vector3(v.x,0,v.z);
                var side=Vector3.Cross(Vector3.up,flat).normalized;
                if(Vector3.Dot(side,light)<0) side=-side;
                var from=field[who].Position;
                var land=from+flat*span+Vector3.up*(v.y*span-.5f*Orbit.GravityAt(0)*span*span);
                var middle=.5f*(from+land)+Vector3.up*(.6f+.2f*v.y);
                float back=Mathf.Max(4.6f,(land-from).magnitude*.95f+2.4f);
                game.eyes.transform.SetPositionAndRotation(middle+side*back+Vector3.up*.7f,Quaternion.LookRotation(-side*back-Vector3.up*.7f));
                game.eyes.fieldOfView=44;
                Debug.Log(FormattableString.Invariant($"LOOK leap {flat.magnitude*span:F1} m across in {span:F2} s, rises {v.y:F1} m/s, gravity {Orbit.GravityAt(0):F2}"));
                int saved=0;
                for(float t=0;saved<10;t+=1f/60)
                {
                    Alone(field);
                    Step(field,1f/60,true);
                    yield return Frames(1);
                    if(t>=total*saved/9.3f) Save("ledgehorn-leap-"+saved++);
                }
            }
            field.Dispose();
        }

        [LookView("ledgehorn-file")]
        static IEnumerator LedgehornFile(Vector3 spot,Vector3 light)
        {
            double x=0,z=0;
            yield return Settle(4,Craggy,55,30,(e,n)=>(x,z)=(e,n));
            var field=Empty();
            for(int k=0;k<9;k++)
            {
                var (sx,sz)=Shelf(x,z,4,34,30+k,13);
                Join(field,k,9,sx,sz,x,z,k,23,k>6);
            }
            light=SolarSystem.Observe(game).Direction;
            Vector3 Middle()
            {
                var sum=Vector3.zero;
                for(int i=0;i<field.Count;i++) sum+=field[i].Position/field.Count;
                return sum;
            }
            for(int shot=0;shot<3;shot++)
            {
                for(int i=0;i<900;i++) { Alone(field); Step(field,.05f,false); if(i%300==0) yield return null; }
                Alone(field);
                var middle=Middle();
                var way=new Vector3(light.x,0,light.z).normalized;
                Vector3 eye=default;
                // Stand forty metres off on the sunny side, where nothing hides them.
                int most=-1;
                for(int k=0;k<24;k++)
                {
                    var from=Quaternion.Euler(0,(k%2==0?1:-1)*(k+1)/2*15,0)*way;
                    var stand=middle+from*(k<12?40:32);
                    var g=game.Rotation*stand;
                    if(!OceanWorld.TryFloor(game.Latitude*OceanWorld.Radius+g.x,game.SurfaceAngle*OceanWorld.Radius+g.z,out float floor)) continue;
                    stand.y=floor-game.Local.Position.y+1.7f;
                    int seen=0;
                    for(int i=0;i<field.Count;i++)
                    {
                        bool clear=true;
                        for(float u=.05f;u<.96f && clear;u+=.05f)
                        {
                            var at=game.Rotation*Vector3.Lerp(stand,field[i].Position+Vector3.up*.6f,u);
                            clear=OceanWorld.TryFloor(game.Latitude*OceanWorld.Radius+at.x,game.SurfaceAngle*OceanWorld.Radius+at.z,out float y) && at.y+game.Local.Position.y>y;
                        }
                        if(clear) seen++;
                    }
                    if(seen>most) (most,eye)=(seen,stand);
                }
                Debug.Log($"LOOK file sees {most} of {field.Count}");
                for(int i=0;i<20;i++) { Alone(field); Step(field,.05f,true); }
                yield return Portrait(field,"ledgehorn-file-"+shot,eye,middle+Vector3.up*.5f,shot==2?14:20);
            }
            field.Dispose();
        }

        // Two rams, drawn side on with the acts and the clock that the field gives them.
        [LookView("ledgehorn-clash")]
        static IEnumerator LedgehornClash(Vector3 spot,Vector3 light)
        {
            double flatX=0,flatZ=0;
            yield return Settle(9,Shorn,16,2.4f,(e,n)=>(flatX,flatZ)=(e,n));
            Bare(flatX,flatZ,out float flatY);
            light=SolarSystem.Observe(game).Direction;
            var models=new FaunaModels();
            var flank=new Vector3(light.x,0,light.z).normalized;
            var along=Quaternion.Euler(0,90,0)*flank;
            var middle=Place(flatX,flatZ,flatY);
            float hang=.72f+.18f,clock=20;
            game.eyes.transform.SetPositionAndRotation(middle+flank*4.6f+Vector3.up*1.1f,Quaternion.LookRotation(-flank*4.6f-Vector3.up*.25f));
            game.eyes.fieldOfView=42;
            int saved=0;
            for(float t=-1.6f;saved<10;t+=1f/60)
            {
                clock+=1f/60;
                for(int i=0;i<2;i++)
                {
                    var facing=i==0?along:-along;
                    var p=new FaunaContact {Species=FaunaKinds.Ledgehorn,Id=(uint)(7+i*5),Scale=1.06f,Normal=Vector3.up,Up=Vector3.up,Forward=facing,Travel=Vector2.up,
                        Position=middle-facing*(.76f*1.06f),Male=true,Act=t<0?FaunaAct.Stand:t<hang?FaunaAct.Rear:FaunaAct.Clash,ActAge=t<0?1.6f+t:t<hang?t:t-hang};
                    models.Draw(in p,true,clock);
                }
                models.Flush();
                yield return Frames(1);
                if(t>=saved*1.75f/9) Save("ledgehorn-clash-"+saved++);
            }
            models.Dispose();
            game.enabled=true;
        }

        static bool Lawn(double x,double z)
        {
            for(int i=-2;i<=2;i++)
            for(int j=-2;j<=2;j++)
                if(!Bare(x+i*20,z+j*20,out float y) || y<4 || Grade(x+i*20,z+j*20)>13) return false;
            return true;
        }

        // Ground with little on it to hide an animal that stands a hand high.
        static bool Shorn(double x,double z)
        {
            if(!Lawn(x,z)) return false;
            Bare(x,z,out float y);
            var h=Habitat.Sample(x,z,y,Vector3.up);
            return h.Soil>.45f && h.Grass<.35f && h.Rock<.5f;
        }

        // A town of its own, watched from a stool. Whoever sits still is forgotten.
        static IEnumerator Town(int seed,Action<FaunaField,Vector3> ready)
        {
            double x=0,z=0;
            yield return Settle(seed,Shorn,50,2.4f,(e,n)=>(x,z)=(e,n));
            Bare(x,z,out float y);
            var field=Empty();
            field.Colonies.Settle(new LifeSite {East=x,North=z,Height=y});
            for(int i=0;i<90;i++) { Quiet(field); Step(field,1f/30,true); yield return Frames(1); }
            field.Colonies.Settle(new LifeSite {East=x,North=z,Height=y});
            for(int i=0;i<900;i++) { Quiet(field); Step(field,1f/30,i>800); if(i%60==0 || i>800) yield return Frames(1); }
            if(field.Colonies.Count==0) throw new InvalidOperationException("No town");
            var t=field.Colonies[0];
            Debug.Log($"LOOK town of {t.pips} pips, {t.burrows} burrows, {t.holes} holes, {t.season}");
            ready(field,Place(t.east,t.north,y));
        }

        static Vector3 Place(double e,double n,float y) =>
            Quaternion.Inverse(game.Rotation)*new Vector3((float)(e-game.Latitude*OceanWorld.Radius),y-game.Local.Position.y,(float)(n-game.SurfaceAngle*OceanWorld.Radius));

        static readonly MethodInfo remove=typeof(FaunaField).GetMethod("Remove",Instance);
        static void Quiet(FaunaField field) { while(field.Count>0) remove.Invoke(field,new object[]{field.Count-1}); }

        static Vector3 At(ColonyField.Town t,in ColonyField.Pip p) => Place(t.east+p.at.x,t.north+p.at.y,p.y);

        // Follow the one that does what we want until the picture is taken.
        static IEnumerator Catch(FaunaField field,string label,Func<ColonyField.Pip,bool> wanted,float far,float high,float fov,float aside)
        {
            var t=field.Colonies[0];
            var light=SolarSystem.Observe(game).Direction;
            int who=-1,held=0;
            for(int i=0;i<9000;i++)
            {
                Quiet(field);
                Step(field,1f/30,true);
                if(who<0) for(int k=0;k<t.pips && who<0;k++) if(wanted(t.pip[k])) (who,held)=(k,0);
                if(who>=0 && !wanted(t.pip[who])) who=-1;
                if(who<0) { if(i%30==0) yield return Frames(1); continue; }
                var at=At(t,in t.pip[who]);
                var way=new Vector3(Mathf.Sin(t.pip[who].heading),0,Mathf.Cos(t.pip[who].heading));
                var side=Vector3.Cross(Vector3.up,way);
                if(Vector3.Dot(side,light)<0) side=-side;
                var eye=at+(way*(1-aside)+side*aside).normalized*far+Vector3.up*high;
                eye.y=Mathf.Max(eye.y,Ground(eye).y+.10f);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(at+Vector3.up*(t.pip[who].rise>.5f?.15f:.07f)-eye));
                game.eyes.fieldOfView=fov;
                yield return Frames(1);
                if(++held>(label.EndsWith("running")?9:40)) { Save(label); yield break; }
            }
            Debug.Log("LOOK nobody did "+label);
        }

        [LookView("sedge-run")]
        static IEnumerator SedgeRun(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            OceanWorld.World=0;
            var plants=game.weather.GetComponent<FloraField>();
            bool Marsh(double e,double n)
            {
                if(!Bare(e,n,out float y) || y>8) return false;
                var h=Habitat.Sample(e,n,y,Vector3.up);
                return h.Region.Marsh>.6f && h.Zone.Celsius is >11 and <24 &&
                    h.Moisture>.6f && h.Suitable(1) && h.Suitable(3) && Grade(e,n)<5;
            }
            for(int trial=0;trial<12;trial++)
            {
                double x=0,z=0;
                yield return Settle(73+trial,Marsh,6,2,(e,n)=>(x,z)=(e+6,n));
                for(int i=-2;i<=2;i++)
                for(int j=-2;j<=2;j++)
                {
                    if(!plants.Bank((int)Math.Floor(x/8)+i,(int)Math.Floor(z/8)+j,out var nest) ||
                        !nest.Outing(LifeClock.Now,out _,out _)) continue;
                    double start=nest.Departure(LifeClock.Now)+nest.interval;
                    int seat=(int)((long)Math.Round(start/nest.interval)&1);
                    if(!nest.Pose(start+14,seat,out var a)) continue;
                    var at=Place(a.East,a.North,a.Position.y);
                    var forward=Quaternion.Inverse(game.Rotation)*a.Forward;
                    var target=at+Vector3.up*.05f+forward*.029f;
                    var eye=target+Quaternion.Euler(0,64,0)*forward*.43f+Vector3.up*.29f;
                    var day=WorldClimate.DayAt(0,nest.east/OceanWorld.Radius,nest.north/OceanWorld.Radius,a.Position.y,start);
                    Debug.Log(FormattableString.Invariant($"LOOK sedge seed {OceanWorld.Seed(0)} bank {nest.east:F4},{nest.north:F4} departure {start:F3} morning {(day.Length-day.Sunrise)/3600:F4} h brood {nest.brood} interval {nest.interval}"));
                    var field=Empty();
                    game.eyes.fieldOfView=21;
                    BinarySystem.Reset(start+13);
                    for(int frame=0;frame<60;frame++)
                    {
                        game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                        game.weather.Simulate(game,1f/60);
                        Step(field,1f/60,true);
                        yield return Frames(1);
                    }
                    Save("sedge-run");
                    field.Dispose();
                    game.enabled=true;
                    yield break;
                }
            }
            throw new InvalidOperationException("No occupied marsh bank in daylight");
        }

        [LookView("thatchcurl-ring")]
        static IEnumerator ThatchcurlRing(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            OceanWorld.World=2;
            Set("InOrbit",false);
            BinarySystem.Reset(0);
            if(!HearthRange.Find(1268,13854,out var site) || !site.Relic(0,out var ring))
                throw new InvalidOperationException("Missing peat ring");
            double e=site.East+ring.x,n=site.North+ring.z;
            game.Local.ManualEntry((e+22)/OceanWorld.Radius,(n-30)/OceanWorld.Radius,
                OceanWorld.IntactHeight(e+22,n-30)+2,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var plants=game.weather.GetComponent<FloraField>();
            var root=Place(site.East,site.North,site.Height);
            double start=32-32*OceanWorld.Hash(FloraLineage.Branch(site.Seed,0));
            if(!HearthRange.Find(1268,13854,out var guest) || !guest.Relic(0,out var other))
                throw new InvalidOperationException("Missing guest ring");
            foreach(int t in new[]{1,9,23,30})
            {
                double now=start+t;
                BinarySystem.Reset(now);
                var a=site.Thatchcurl(0,ring,0,now);
                var b=guest.Thatchcurl(0,other,0,now);
                if(a.Position!=b.Position || a.Id!=b.Id || a.Forward!=b.Forward || a.Graze!=b.Graze ||
                    a.Rest!=b.Rest || a.Phase!=b.Phase || site.Thatchcurls(0,0)!=guest.Thatchcurls(0,0))
                    throw new InvalidOperationException("Guest disagrees");
                Debug.Log($"LOOK Thatchcurl {now:F3} hour {site.Hour(now):F2} E {a.East:F3} N {a.North:F3} rest {a.Rest} speed {a.Speed} scrape {a.Graze}");
                var target=root+a.Position+a.Normal*.026f-a.Forward*.019f;
                var eye=target+Quaternion.AngleAxis(57,a.Normal)*a.Forward*.39f+a.Normal*.125f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,a.Normal));
                game.eyes.fieldOfView=20;
                for(int i=0;i<(t==1?135:30) || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    game.Fauna.Tick(1f/30);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                Save("thatchcurl-ring-"+t);
            }
            game.enabled=true;
        }

        // The recorded bank: heat cuts a trip short, the plug for somebody who
        // comes hours later, and the first trip once the sand has cooled.
        [LookView("sand-plug")]
        static IEnumerator SandPlug(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            OceanWorld.World=0;
            const double e=451669.7218,n=2760166.5798;
            game.enabled=false;
            if(!Bare(e,n,out float ground)) throw new InvalidOperationException("Recorded sand plug is underwater");
            game.Local.ManualEntry((e+6)/OceanWorld.Radius,n/OceanWorld.Radius,ground+2,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<150;i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
            var plants=game.weather.GetComponent<FloraField>();
            WorldClimate.Day day=default;
            // The day a nest expects is exact near now and hours off by the next
            // one. So go to an edge, ask again, and come closer each time.
            ThimbleNest At(double t)
            {
                BinarySystem.Reset(t);
                day=WorldClimate.DayAt(0,e/OceanWorld.Radius,n/OceanWorld.Radius,ground,t);
                for(int i=-1;i<=1;i++)
                for(int j=-1;j<=1;j++)
                    if(plants.Bank((int)Math.Floor(e/FloraField.GrassSide)+i,(int)Math.Floor(n/FloraField.GrassSide)+j,out var nest)) return nest;
                throw new InvalidOperationException("Nobody nests at the recorded bank");
            }
            var home=At(LifeClock.Now);
            double noon=day.Epoch+day.Sunrise+day.Length*.3;
            for(int k=0;k<6;k++)
            {
                At(noon);
                noon+=day.Sunrise-day.Length*(day.Sunrise>day.Length*.5?1:0)+day.Length*.3;
            }
            home=At(noon);
            if(home.Outing(noon,out _,out double shut)) throw new InvalidOperationException("No hot noon");
            for(int k=0;k<6;k++) { home=At(shut); home.Outing(shut-60,out _,out shut); }
            var leaving=home;
            Debug.Log(FormattableString.Invariant($"LOOK plug shut {shut:F1}, sand {day.At(shut-day.Epoch)+14*day.Sun(shut-day.Epoch):F1} air {day.At(shut-day.Epoch):F1} peak {day.High:F1}, interval {home.interval} brood {home.brood}"));
            home=At(noon);
            double cool=noon;
            while(!home.Outing(cool,out _,out _)) cool+=30;
            home.Outing(cool,out cool,out _);
            for(int k=0;k<6;k++) { home=At(cool); home.Outing(cool+3600,out cool,out _); }
            var returning=home;
            Debug.Log(FormattableString.Invariant($"LOOK plug open {cool:F1}, sand {day.At(cool-day.Epoch)+14*day.Sun(cool-day.Epoch):F1}, {(cool-shut)/3600:F1} h below"));
            // Every step of both animals over both edges, a tenth of a second
            // apart, for 24 nests that differ in the second they set out.
            foreach(var (name,from,known) in new[]{("retreat",shut-70,leaving),("return",cool-5,returning)})
            {
                float most=0;
                int cut=0,fetched=0,shown=0;
                for(uint key=0;key<24;key++)
                {
                    var nest=known;
                    if(key>0) nest.key=key;
                    for(int seat=0;seat<2;seat++)
                    {
                        bool had=nest.Pose(from,seat,out var last),carried=false,left=false,back=false;
                        for(double t=from+.1;t<from+170;t+=.1)
                        {
                            bool has=nest.Pose(t,seat,out var a);
                            if(has && had)
                                most=Mathf.Max(most,new Vector3((float)(a.East-last.East),a.Position.y-last.Position.y,(float)(a.North-last.North)).magnitude);
                            carried|=has && a.Act==FaunaAct.Carry;
                            left|=has && a.Speed>0 && a.BladeAhead>0 && a.BladeTurn!=0;
                            back=has;
                            (had,last)=(has,a);
                        }
                        if(left) cut++;
                        if(carried) fetched++;
                        if(back) shown++;
                    }
                }
                Debug.Log(FormattableString.Invariant($"LOOK plug {name}: largest step {most*1000:F1} mm, {cut} trips cut short, {fetched} of 48 carried a blade, {shown} of 48 in sight at the end"));
            }
            double diving=0;
            for(double t=shut+3;t<shut+40 && diving==0;t+=.1)
                for(int seat=0;seat<2;seat++)
                    if(leaving.Pose(t,seat,out var a) && a.Forward.y<-.6f && leaving.Pose(t+4,seat,out _)) diving=t;
            Bare(home.east,home.north,out float mouth);
            var target=Place(home.east,home.north,mouth)+Vector3.up*.03f;
            var way=Quaternion.Inverse(game.Rotation)*new Vector3(home.path.x,0,home.path.y).normalized;
            game.eyes.fieldOfView=30;
            foreach(var (name,at) in new[]{("before",shut-1),("retreat",diving),("plug",noon),("again",cool+30)})
            {
                var eye=target+Quaternion.Euler(0,name=="plug"?40:62,0)*way*(name=="plug"?.62f:.50f)+Vector3.up*.40f;
                // A new field each time: whoever arrives now sees the same.
                var field=Empty();
                BinarySystem.Reset(at-.5);
                for(int frame=0;frame<30;frame++)
                {
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                    game.weather.Simulate(game,1f/60);
                    Step(field,1f/60,true);
                    yield return Frames(1);
                }
                Save("sand-plug-"+name);
                field.Dispose();
            }
            game.enabled=true;
        }

        [LookView("thatchcurl")]
        static IEnumerator Thatchcurl(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            OceanWorld.World=2;
            BinarySystem.Reset(0);
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            double x=0,z=0;
            yield return Settle(49,(e,n)=>Grade(e,n)<1,12,2,(e,n)=>(x,z)=(e,n));
            Bare(x,z,out float y);
            var at=Place(x,z,y);
            var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,Vector3.up).normalized;
            var front=Quaternion.Euler(0,53,0)*sun;
            var a=new FaunaContact {Species=FaunaKinds.Thatchcurl,Id=1,Scale=1,Position=at,Forward=front,
                Travel=Vector2.up,Normal=Vector3.up,Up=Vector3.up,Maturity=1,Vitality=1};
            var models=new FaunaModels();
            game.eyes.fieldOfView=21;
            var target=at+Vector3.up*.025f-front*.016f;
            var eye=target+sun*.35f+Vector3.up*.098f;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            models.Look(game.eyes);
            for(int i=-55;i<=2;i++)
            {
                a.Speed=i<=0?.036f:0;
                a.Phase=1.2f;
                a.ActAge=.14f;
                a.Graze=i==1?1:0;
                a.Rest=i==2?1:0;
                models.Draw(in a,true,20+i/30f);
                models.Flush();
                yield return Frames(1);
                if(i<0) continue;
                string name=i==0?"thatchcurl-walk":i==1?"thatchcurl-scrape":"thatchcurl-hide";
                Save(name);
                // The same moment with the eye at the height of the animal.
                var low=target+(sun+.45f*front).normalized*.33f+Vector3.up*.012f;
                game.eyes.transform.SetPositionAndRotation(low,Quaternion.LookRotation(target-low));
                models.Draw(in a,true,20+i/30f);
                models.Flush();
                yield return Frames(1);
                Save(name+"-low");
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            }
            models.Dispose();
            game.enabled=true;
        }

        [LookView("thimbleback")]
        static IEnumerator Thimbleback(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            double x=0,z=0;
            yield return Settle(9,(e,n)=>Grade(e,n)<2 && Shorn(e,n),12,2,(e,n)=>(x,z)=(e,n));
            Bare(x,z,out float y);
            var at=Place(x,z,y);
            var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,Vector3.up).normalized;
            var front=Quaternion.Euler(0,36,0)*sun;
            var a=new FaunaContact {Species=FaunaKinds.Thimbleback,Id=1,Scale=FaunaModels.Build(FaunaKinds.Thimbleback).Size,Forward=front,
                Travel=Vector2.up,Normal=Vector3.up,Up=Vector3.up,Maturity=1,Vitality=1,
                Act=FaunaAct.Carry,ActAge=1,Speed=.10f};
            var models=new FaunaModels();
            game.eyes.fieldOfView=18;
            for(int i=-36;i<=6;i++)
            {
                a.Phase=i*Mathf.PI/12;
                a.Position=at+front*(i*a.Stride/24);
                var target=a.Position+Vector3.up*.048f+front*.025f;
                var eye=target+Quaternion.Euler(0,-26,0)*sun*.55f+Vector3.up*.10f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                models.Look(game.eyes);
                models.Draw(in a,true,20+i/60f);
                models.Flush();
                yield return Frames(1);
            }
            Save("thimbleback");
            models.Dispose();
            game.enabled=true;
        }

        [LookView("cellarer")]
        static IEnumerator Cellarer(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            OceanWorld.World=OceanWorld.Ochre;
            const double east=1317647.298,north=-2734484.929;
            BinarySystem.Reset(138557.46+4.5*3600);
            if(!OceanWorld.TryLand(east,north,out float deck,out var normal))
                throw new InvalidOperationException("Missing Ochre pan rim");
            float ground=deck+LandingGear.Feet[0].y;
            game.Local.ManualEntry((east+12)/OceanWorld.Radius,north/OceanWorld.Radius,ground+2,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<120;i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
            var at=Place(east,north,ground);
            normal=Quaternion.Inverse(game.Rotation)*normal;
            var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,normal).normalized;
            var front=Quaternion.AngleAxis(54,normal)*sun;
            var a=new FaunaContact {Species=FaunaKinds.Cellarer,Id=1,Scale=1,Position=at,Forward=front,
                Normal=normal,Up=normal,Maturity=1,Vitality=1};
            var models=new FaunaModels();
            foreach(var act in new[]{FaunaAct.Guard,FaunaAct.Walk,FaunaAct.Lick,FaunaAct.Call,FaunaAct.Lie})
            {
                a.Act=act;
                a.ActAge=act==FaunaAct.Lie?.09f:.18f;
                a.Phase=1.3f;
                var target=at+normal*.053f;
                var eye=target+sun*.64f+normal*.19f;
                game.eyes.fieldOfView=23;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,normal));
                models.Look(game.eyes);
                for(int i=0;i<24;i++)
                {
                    models.Draw(in a,true,a.ActAge);
                    models.Flush();
                    yield return Frames(1);
                }
                Save("cellarer-"+act);
            }
            models.Dispose();
            game.enabled=true;
        }

        [LookView("dewneck")]
        static IEnumerator Dewneck(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            OceanWorld.World=OceanWorld.Ochre;
            const double east=1317647.298,north=-2734484.929;
            BinarySystem.Reset(138557.46+4.5*3600);
            if(!OceanWorld.TryLand(east,north,out float deck,out var normal))
                throw new InvalidOperationException("Missing Ochre pan rim");
            float ground=deck+LandingGear.Feet[0].y;
            game.Local.ManualEntry((east+12)/OceanWorld.Radius,north/OceanWorld.Radius,ground+2,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<120;i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
            var at=Place(east,north,ground);
            normal=Quaternion.Inverse(game.Rotation)*normal;
            var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,normal).normalized;
            var front=Quaternion.AngleAxis(64,normal)*sun;
            var a=new FaunaContact {Species=FaunaKinds.Dewneck,Id=1,Scale=1,Position=at,Forward=front,
                Normal=normal,Up=normal,Maturity=1,Vitality=1};
            var models=new FaunaModels();
            foreach(var pose in new[]{"rise","listen","lick","sink"})
            {
                a.ActAge=31;
                a.Phase=pose switch {
                    "rise"=>DewneckMotion.Rise(13,30),"listen"=>DewneckMotion.Rise(30,30),
                    "lick"=>DewneckMotion.Lick(260),_=>DewneckMotion.Sink(.9f,.62f,1)
                };
                a.Graze=pose=="lick"?1:0;
                a.Alarm=pose=="sink"?1:0;
                var target=at+normal*(a.Graze>0?.12f:pose=="listen"?.31f:a.Phase*.5f)+front*(a.Graze>0?.74f:.04f);
                var eye=target+sun*1.4f+normal*(a.Graze>0?.84f:.52f);
                game.eyes.fieldOfView=a.Graze>0?42:pose=="listen"?33:24;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,normal));
                models.Look(game.eyes);
                for(int i=0;i<24;i++)
                {
                    models.Draw(in a,true,a.ActAge);
                    models.Flush();
                    yield return Frames(1);
                }
                Save("dewneck-"+pose);
            }
            models.Dispose();
            game.enabled=true;
        }

        [LookView("longhand")]
        static IEnumerator Longhand(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            OceanWorld.World=PackIce.Rime;
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            double x=0,z=0;
            yield return Settle(12,(e,n)=>Grade(e,n)<.3f,12,2,(e,n)=>(x,z)=(e,n));
            Bare(x,z,out float y);
            var centre=Place(x,z,y);
            var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,Vector3.up).normalized;
            var front=Quaternion.Euler(0,68,0)*sun;
            var a=new FaunaContact {Species=FaunaKinds.Longhand,Id=1,Scale=1,Position=centre-front*1.2f,
                Forward=front,Normal=Vector3.up,Up=Vector3.up,Maturity=1,Vitality=1};
            var models=new FaunaModels();
            game.eyes.fieldOfView=39;
            var eye=centre+sun*1.65f+Vector3.up*1.65f;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(centre-eye));
            models.Look(game.eyes);
            float full=LonghandMotion.Slide(34);
            for(int i=-45;i<=3;i++)
            {
                a.ActAge=i<=0?18:34+i*.45f;
                a.Phase=i<=0?LonghandMotion.Slide(a.ActAge):i==3?LonghandMotion.Snap(full,.16f):full;
                a.Graze=i==2?1:0;
                models.Draw(in a,true,a.ActAge);
                models.Flush();
                yield return Frames(1);
                if(i>=0) Save(i switch {0=>"longhand-slide",1=>"longhand-feel",2=>"longhand-curl",_=>"longhand-snap"});
            }
            models.Dispose();
            game.enabled=true;
        }

        [LookView("mender")]
        static IEnumerator Mender(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            OceanWorld.World=PackIce.Rime;
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            double x=0,z=0;
            yield return Settle(12,(e,n)=>Grade(e,n)<1,12,2,(e,n)=>(x,z)=(e,n));
            Bare(x,z,out float y);
            var at=Place(x,z,y);
            var sun=SolarSystem.Observe(game).Direction;
            var front=Quaternion.Euler(0,35,0)*Vector3.ProjectOnPlane(sun,Vector3.up).normalized;
            var a=new FaunaContact {Species=FaunaKinds.Mender,Id=1,Scale=1,Position=at,Forward=front,
                Travel=Vector2.up,Normal=Vector3.up,Up=Vector3.up,Maturity=1,Vitality=1};
            var models=new FaunaModels();
            game.eyes.fieldOfView=30;
            // The camera stays put: 6 and 12 share one tripod, 12 and 18 the other.
            var target=at+Vector3.up*.125f+front*.14f;
            var eye=target+Vector3.ProjectOnPlane(sun,Vector3.up).normalized*1.30f+Vector3.up*.39f;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            for(int i=-40;i<=18;i++)
            {
                if(i>=0)
                {
                    a.Speed=.32f;
                    a.Phase=i*Mathf.PI/12;
                    a.Position=at+front*(i*.16f/24);
                }
                models.Look(game.eyes);
                models.Draw(in a,true,20+i/48f);
                models.Flush();
                yield return Frames(1);
                if(i==-1) Save("mender-stand");
                if(i is 6 or 12 or 18) Save("mender-walk-"+i);
            }
            models.Dispose();
            game.enabled=true;
        }

        [LookView("stonepip")]
        static IEnumerator Stonepip(Vector3 spot,Vector3 light)
        {
            FaunaField field=null;
            yield return Town(6,(f,_)=>field=f);
            yield return Catch(field,"stonepip-upright",p=>p.rise>.99f && p.sink==0 && p.litter==0,1.05f,.20f,26,.55f);
            yield return Catch(field,"stonepip-foraging",p=>p.rise<.01f && p.sink==0 && !p.moves && p.does==ColonyField.Work.Forage && p.litter==0,.95f,.24f,26,.75f);
            yield return Catch(field,"stonepip-running",p=>p.moves && p.litter==0,1.5f,.24f,26,.95f);
            yield return Catch(field,"stonepip-face",p=>p.rise>.99f && p.sink==0 && p.litter==0,.44f,.24f,24,.45f);
            yield return Catch(field,"stonepip-hole",p=>p.sink is >.38f and <.42f,1.2f,.40f,30,.4f);
            field.Dispose();
        }

        // Six in a row at the hole, in the season for it.
        [LookView("stonepip-pups")]
        static IEnumerator StonepipPups(Vector3 spot,Vector3 light)
        {
            while(LifeClock.Season(0x7f,LifeClock.Now,out float through) is not (LifeSeason.Birth or LifeSeason.Plenty) || through>.6f) BinarySystem.Advance(30);
            FaunaField field=null;
            yield return Town(6,(f,_)=>field=f);
            var t=field.Colonies[0];
            light=SolarSystem.Observe(game).Direction;
            for(int i=0;i<9000;i++)
            {
                Quiet(field);
                Step(field,1f/30,true);
                // Look at their hole from beside the row, and wait for them.
                Vector3 sum=default,first=default,last=default;
                int up=0;
                for(int k=0;k<t.pips;k++)
                {
                    if(t.pip[k].litter==0 || t.pip[k].burrow!=0) continue;
                    var at=At(t,in t.pip[k]);
                    sum+=at/6;
                    if(t.pip[k].litter==1) first=at;
                    if(t.pip[k].litter==6) last=at;
                    if(t.pip[k].sink==0 && !t.pip[k].moves && t.pip[k].does!=ColonyField.Work.Under && (t.pip[k].at-t.pip[k].to).sqrMagnitude<.0001f) up++;
                }
                if(up==6 || i==0)
                {
                    var side=Vector3.Cross(Vector3.up,up==6?last-first:Vector3.right).normalized;
                    if(Vector3.Dot(side,light)<0) side=-side;
                    var middle=sum+Vector3.up*.05f;
                    game.eyes.transform.SetPositionAndRotation(middle+side*1.35f+Vector3.up*.45f,Quaternion.LookRotation(-side*1.35f-Vector3.up*.45f));
                    game.eyes.fieldOfView=34;
                }
                if(i<200 || i%20==0 || up==6) yield return Frames(1);
                if(up<6 || i<240) continue;
                for(int k=0;k<12;k++) { Quiet(field); Step(field,1f/60,true); yield return Frames(1); }
                Save("stonepip-pups");
                field.Dispose();
                yield break;
            }
            throw new InvalidOperationException("No litter came out.");
        }

        [LookView("stonepip-town")]
        static IEnumerator StonepipTown(Vector3 spot,Vector3 light)
        {
            FaunaField field=null;
            yield return Town(6,(f,_)=>field=f);
            var t=field.Colonies[0];
            light=SolarSystem.Observe(game).Direction;
            // The quiet town, then a walker who comes up to its edge.
            var stand=new Vector2(light.x,light.z).normalized;
            Vector2 first=default;
            float reach=0;
            for(int h=0;h<t.holes;h++) if(Vector2.Dot(t.hole[h],stand)>reach) (reach,first)=(Vector2.Dot(t.hole[h],stand),t.hole[h]);
            Vector3 Spot(Vector2 p,float up) { TryFloorAt(t.east+p.x,t.north+p.y,out float y); return Place(t.east+p.x,t.north+p.y,y+up); }
            var from=first+stand*15.5f;
            var eye=Spot(from,1.62f);
            var middle=Spot(first-stand*2,.15f);
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(middle-eye));
            game.eyes.fieldOfView=17;
            for(int i=0;i<60;i++) { Quiet(field); Step(field,1f/30,true); yield return Frames(1); }
            Save("stonepip-town-quiet");
            // What the town costs the processor, from its thoughts to its draw calls.
            var models=(FaunaModels)typeof(FaunaField).GetField("models",Instance).GetValue(field);
            double e=game.Latitude*OceanWorld.Radius,n=game.SurfaceAngle*OceanWorld.Radius;
            System.Diagnostics.Stopwatch mind=new(),body=new(),flush=new();
            int drawn=0;
            for(int i=0;i<240;i++)
            {
                BinarySystem.Advance(1/60.0);
                models.Look(game.eyes);
                void Tick(float dt,bool draw) => field.Colonies.Tick(models,dt,draw,e,n,game.Local.Position.y,e,n,Quaternion.Inverse(game.Rotation),0,false,default);
                if(i>=40) mind.Start();
                Tick(1f/60,false);
                mind.Stop();
                if(i>=40) body.Start();
                Tick(0,true);
                body.Stop();
                if(i>=40) flush.Start();
                models.Flush();
                flush.Stop();
                if(i>=40) drawn+=field.Colonies.Drawn;
                yield return Frames(1);
            }
            Debug.Log(FormattableString.Invariant($"LOOK town cost, ms a frame: thoughts {mind.Elapsed.TotalMilliseconds/200:F3}, poses {body.Elapsed.TotalMilliseconds/200:F3}, submission {flush.Elapsed.TotalMilliseconds/200:F3}, {drawn/200f:F0} of {t.pips} pips drawn"));
            for(int shot=0;shot<3;shot++)
            {
                for(int i=0;i<(shot==0?36:120);i++)
                {
                    Quiet(field);
                    field.Hear(new FaunaCue {Kind=FaunaCueKind.Trike,East=t.east+from.x,North=t.north+from.y});
                    Step(field,1f/30,true);
                    yield return Frames(1);
                }
                Save("stonepip-town-alarm-"+shot);
            }
            field.Dispose();
        }
        static bool TryFloorAt(double e,double n,out float y) => OceanWorld.TryFloor(e,n,out y) || Bare(e,n,out y);

        // The last two levels side by side, as small as they will be seen.
        [LookView("far-level")]
        static IEnumerator FarLevel(Vector3 spot,Vector3 light)
        {
            double flatX=0,flatZ=0;
            yield return Settle(9,Shorn,-60,24,(e,n)=>(flatX,flatZ)=(e,n));
            Bare(flatX,flatZ,out float flatY);
            light=SolarSystem.Observe(game).Direction;
            var models=new FaunaModels();
            var flank=new Vector3(light.x,0,light.z).normalized;
            var along=Quaternion.Euler(0,90,0)*flank;
            var middle=Place(flatX,flatZ,flatY);
            var rigs=(FaunaRig[])typeof(FaunaModels).GetField("rigs",Instance).GetValue(models);
            int[] kinds={0,1,2,3,4,5};
            foreach(int kind in kinds) models.RestBounds(kind);
            for(int level=3;level<5;level++)
            for(int shot=0;shot<2;shot++)
            {
                // 200 m through a 60 degree lens is 12 m through a narrow one at the same size.
                float back=shot==0?13:200;
                IEnumerator Stand()
                {
                    while(true)
                    {
                        for(int i=0;i<kinds.Length;i++)
                        {
                            var at=middle+along*((i-2.5f)*2.5f);
                            var p=new FaunaContact {Species=kinds[i],Id=7,Scale=1,Speed=1.1f,Phase=1.1f,Normal=Vector3.up,Up=Vector3.up,Forward=along,Travel=Vector2.up,Position=at,Male=true};
                            rigs[kinds[i]].Draw(in p,Matrix4x4.TRS(at,Quaternion.LookRotation(along),Vector3.one),Mathf.Min(level,Levels(rigs[kinds[i]])-1),2);
                        }
                        models.Flush();
                        yield return null;
                    }
                }
                var stand=game.StartCoroutine(Stand());
                var eye=middle+flank*back+Vector3.up*(shot==0?1.6f:14);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(middle+Vector3.up*.7f-eye));
                game.eyes.fieldOfView=shot==0?64:8;
                yield return Settle($"far-level-{(level==3?"1700":"300")}-{(shot==0?"near":"200m")}");
                game.StopCoroutine(stand);
            }
            models.Dispose();
            game.enabled=true;
        }
        static int Levels(FaunaRig rig) => ((Array)typeof(FaunaRig).GetField("levels",Instance).GetValue(rig)).Length;
    }
}
