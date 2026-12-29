using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // Twenty minutes from one seat beside a herd of the real atlas, which follows
    // its real year. Nobody moves the camera but the eye, which turns to what there
    // is to see. One frame a minute, and a few of them in full size.
    public static partial class LookViews
    {
        // The same launch seed, weather and ship-relative cameras, once with
        // each version of the ground. Request legacy:vesper-relief for the original.
        [LookView("vesper-survey")]
        static IEnumerator VesperSurvey(Vector3 spot,Vector3 light) => VesperRelief(spot,light);

        [LookView("vesper-relief")]
        static IEnumerator VesperRelief(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            var plants=game.weather.GetComponent<FloraField>();
            if(Wanted("vesper-survey"))
                typeof(Expedition).GetMethod("MoveSite",Instance).Invoke(game,new object[]{LandingSite.First});
            var site=LandingSite.Current;
            Debug.Log($"LOOK Vesper start {site.East},{site.North} deck={site.Deck} height={OceanWorld.Height(site.East,site.North)}");
            if(site.World!=0 || !site.Valid || site.Normal.y<.94f)
                throw new InvalidOperationException("No safe Vesper landing for the preview.");
            var inverse=Quaternion.Inverse(game.Rotation);
            var up=inverse*Vector3.up;
            var home=Place(site.East,site.North,site.Deck);
            for(int i=0;i<100;i++)
            {
                game.weather.Simulate(game,1f/60);
                plants.Refresh(false);
                yield return Frames(1);
            }
            plants.Refresh(true);
            Debug.Log($"LOOK Vesper plants {plants.Count(0)}, {plants.Count(1)}, {plants.Count(2)}, {plants.Count(3)}, {plants.Count(4)}");
            if(Wanted("vesper-survey"))
            {
                yield return Still("vesper-iron",KestrelHelm.Seat+KestrelHelm.Eye,home+inverse*new Vector3(0,1,34),up,58);
                yield return Still("vesper-reef",home+inverse*new Vector3(9,2,18),home+inverse*new Vector3(0,.4f,30),up,55);
            }
            yield return Still("vesper-coast",home+inverse*new Vector3(-18,9,-24),home+inverse*new Vector3(6,3,12),up,54);
            yield return Still("vesper-ridge",home+inverse*new Vector3(-2,3,12),home+inverse*new Vector3(-2,5,56),up,52);
            yield return Still("vesper-wood",home+inverse*new Vector3(20,5,-27),home+inverse*new Vector3(-2,2,6),up,55);
            yield return Still("vesper-bow",home+inverse*new Vector3(21,4,19),home+inverse*new Vector3(-5,1,-2),up,55);
            yield return Photograph("vesper-basin",home+inverse*new Vector3(24,93,-98),home+inverse*new Vector3(-33,23,100),59);
            game.enabled=false;
            yield return Still("vesper-valley",home+inverse*new Vector3(4,370,-440),home+inverse*new Vector3(0,0,125),up,60);
            game.enabled=true;
            // Ground views leave the pilot outside. Board before moving the hull.
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            if(!game.SealDoors()) throw new InvalidOperationException("Preview hull could not seal.");
            yield return Frames(120);
            var radial=OceanWorld.Point(site.Latitude,site.Longitude)/(float)OceanWorld.Radius+Vector3.up;
            Station(0,radial,1450);
            for(int i=0; i<360 && !game.steps.Stowed; i++) yield return Frames(1);
            yield return Chase();
            yield return Hull("vesper-flight");
            Set("Exterior",false);
        }


        delegate bool RootGround(double x,double z,int species,out float height,out Vector3 normal);

        [LookView("vesper-glade")]
        static IEnumerator VesperGlade(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            var site=LandingSite.Find(1);
            var plants=game.weather.GetComponent<FloraField>();
            var ground=Internal<RootGround>(typeof(FloraField),"Ground");
            Habitat Sample(double x,double z) => ground(x,z,0,out float y,out var normal)
                ? Habitat.Sample(x,z,y,normal) : default;

            // A gap in a stand, not a patch of high noise on the open heath.
            double east=0,north=0;
            float best=0;
            for(int i=-120;i<=120;i+=4)
            for(int j=-120;j<=120;j+=4)
            {
                if(i*i+j*j<25*25) continue;
                double x=site.East+i,z=site.North+j;
                var bed=Sample(x,z);
                if(bed.Glade<=.9f || !bed.Suitable(0)) continue;
                float score=0;
                int wooded=0;
                for(int k=0;k<8;k++)
                {
                    float angle=k*Mathf.PI/4;
                    var rim=Sample(x+24*Mathf.Cos(angle),z+24*Mathf.Sin(angle));
                    if(!rim.Suitable(0) || rim.Glade>.5f) continue;
                    wooded++;
                    score+=rim.Abundance(0);
                }
                if(wooded<4 || score<=best) continue;
                (east,north,best)=(x,z,score);
            }
            if(best==0) throw new InvalidOperationException("No wooded glade near Vesper site 1.");
            var eye=Place(east,north,Sample(east,north).Ground+1.7f);
            game.eyes.transform.position=eye;
            for(int frame=0;frame<90;frame++)
            {
                game.weather.Simulate(game,1f/60);
                plants.Refresh(false);
                yield return Frames(1);
            }
            plants.Refresh(true);
            var floor=Sample(east,north);
            if(floor.Glade<=.9f) throw new InvalidOperationException("Glade lost after terrain settled.");
            eye=Place(east,north,floor.Ground+1.7f);
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var roots=UnityEngine.Object.FindObjectsByType<FloraTrunk>()
                .Where(t=>t.field==plants && t.shape.enabled)
                .Select(t=>t.transform.position).Where(p=>Vector3.Distance(p,eye)<35).ToArray();
            if(roots.Length==0) throw new InvalidOperationException("No standing trees around the glade.");
            var root=roots.OrderBy(p=>Mathf.Abs(Vector3.Distance(p,eye)-14)).First();
            var forward=Vector3.ProjectOnPlane(root-eye,up).normalized;
            Log($"Vesper glade {east:F3},{north:F3} gap={floor.Glade:F3} eye=1.7m trees within 35m={roots.Length} root={root:F3}");
            yield return Still("vesper-glade",eye,eye+forward+.24f*Vector3.Cross(up,forward)+.07f*up,up,64);
            game.enabled=true;
        }

        // One steady wind across a Vesper wood, then the same wind from the other side. The
        // same tufts at the same edge have to calm down behind the crowns and stir in front.
        [LookView("vesper-lee")]
        static IEnumerator VesperLee(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            var plants=game.weather.GetComponent<FloraField>();
            object Read(string name) => typeof(FloraField).GetField(name,Instance).GetValue(plants);
            var wind=new Vector3(9,0,5);
            // The border of the closest dense stand: crowded upwind, open downwind.
            static float Trees(double x,double z)
            {
                float h=OceanWorld.Height(x,z);
                var normal=new Vector3(OceanWorld.Height(x-4,z)-OceanWorld.Height(x+4,z),8,OceanWorld.Height(x,z-4)-OceanWorld.Height(x,z+4)).normalized;
                var life=Habitat.Sample(x,z,h,normal);
                return h>3 && normal.y>.92f && life.Suitable(0) ? life.Abundance(0) : 0;
            }
            typeof(Expedition).GetMethod("MoveSite",Instance).Invoke(game,new object[]{LandingSite.First});
            double east=0, north=0;
            float dense=float.NegativeInfinity;
            for(int j=-50;j<=50;j++) for(int i=-50;i<=50;i++)
            {
                double x=LandingSite.Current.East+i*40, z=LandingSite.Current.North+j*40;
                float full=0;
                for(int k=1;k<=4;k++) full+=Trees(x-.874*18*k,z-.486*18*k)-.5f*Trees(x+.874*18*k,z+.486*18*k);
                if(full>dense) (dense,east,north)=(full,x,z);
            }
            Debug.Log(FormattableString.Invariant($"LOOK LEE wood at {east:F0},{north:F0} score {dense:F2} of 4"));
            game.enabled=false;
            void Stand()
            {
                game.StopTurn(Quaternion.identity);
                game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,OceanWorld.Height(east,north)+12,Vector3.zero);
            }
            void Blow(Vector3 flow)
            {
                var air=game.weather.LocalAir;
                var elapsed=typeof(Squall).GetField("elapsed",Instance);
                elapsed.SetValue(air,Convert.ChangeType(Convert.ToDouble(elapsed.GetValue(air))+1/60d,elapsed.FieldType));
                object now=air.Conditions;
                typeof(Squall.FrontReading).GetField("SurfaceWind").SetValue(now,flow);
                typeof(Squall).GetProperty("Conditions").SetValue(air,now);
                typeof(Squall).GetProperty("Drift").SetValue(air,air.Drift+flow/60);
            }
            float[] Map() => ((Unity.Collections.NativeArray<float>)Read("lee")).ToArray();
            IEnumerator Steady(Vector3 flow,int frames)
            {
                for(int i=0;i<frames;i++) { Blow(flow); yield return Frames(1); }
                ((Unity.Jobs.JobHandle)Read("leeJob")).Complete();
            }
            Stand();
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<200;i++) { Stand(); game.weather.Simulate(game,1f/60); yield return Frames(1); }
            yield return Steady(wind,360);
            var a=Map();
            yield return Steady(-wind,20);
            var early=Map();
            yield return Steady(-wind,340);
            var b=Map();
            int span=(int)Read("span"), best=-1;
            const float cell=64/7f;
            int At(double x) => (int)(((long)Math.Floor(x/cell)%span+span)%span);
            int i0=At(east), j0=At(north), bestX=0, bestZ=0;
            float seam=0, inner=0;
            int seams=0, inners=0;
            for(int dz=-20;dz<=20;dz++) for(int dx=-20;dx<=20;dx++)
            {
                int x=((i0+dx)%span+span)%span, z=((j0+dz)%span+span)%span, n=x+z*span;
                float step=Mathf.Abs(a[(x+1)%span+z*span]-a[n]);
                if((x+1)%7==0) { seam+=step; seams++; } else { inner+=step; inners++; }
                float height=OceanWorld.Height(east+dx*cell,north+dz*cell);
                if(height<3 || ((byte[])Read("bulk"))[n]>0 || best>=0 && a[n]-b[n]<=a[best]-b[best]) continue;
                (best,bestX,bestZ)=(n,dx,dz);
            }
            Debug.Log(FormattableString.Invariant($"LOOK LEE mean {a.Average():F3} and {b.Average():F3} reversed, most {a.Max():F2}, step between sites {inner/inners:F3}, across patch seams {seam/seams:F3}, a third of a second after the turn at the edge {a[best]:F2} -> {early[best]:F2} -> {b[best]:F2}"));
            string line="LOOK LEE along the wind";
            for(int k=-6;k<=8;k++)
            {
                int x=((i0+bestX+Mathf.RoundToInt(.874f*k))%span+span)%span, z=((j0+bestZ+Mathf.RoundToInt(.486f*k))%span+span)%span;
                line+=FormattableString.Invariant($" {k*cell:F0}m:{a[x+z*span]:F2}/{b[x+z*span]:F2}/{((byte[])Read("bulk"))[x+z*span]/255f:F1}");
            }
            Debug.Log(line+" (wind/reversed/crown)");
            // Middle of the texel, a few metres above the ground.
            east=(Math.Floor(east/cell)+bestX+.5)*cell;
            north=(Math.Floor(north/cell)+bestZ+.5)*cell;
            Stand();
            yield return Steady(-wind,300);
            HideShip(true);
            float ground=OceanWorld.Height(east,north)-game.Local.Position.y;
            var eyes=game.eyes.transform;
            bool off=false;
            void Begin(UnityEngine.Rendering.ScriptableRenderContext context,Camera camera)
            {
                Shader.SetGlobalVector("_CloudSpan",Vector4.zero);
                if(off) Shader.SetGlobalVector("_FloraLeeMap",Vector4.zero);
            }
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering+=Begin;
            game.eyes.fieldOfView=50;
            foreach(bool bare in new[]{true,false})
                foreach(int sign in new[]{1,-1})
                {
                    off=bare;
                    eyes.SetPositionAndRotation(new Vector3(-1.6f,ground+1.7f,-1.6f),Quaternion.LookRotation(new Vector3(1.6f,-1.6f,1.6f)));
                    yield return Steady(sign*wind,300);
                    double sum=0;
                    byte[] last=null;
                    for(int k=0;k<20;k++)
                    {
                        yield return Steady(sign*wind,6);
                        var now=Grab(out _,out _);
                        if(last!=null) for(int n=0;n<now.Length;n+=7) sum+=Math.Abs(now[n]-last[n]);
                        last=now;
                    }
                    Debug.Log(FormattableString.Invariant($"LOOK LEE {(bare?"without":"with")} shelter, tufts {(sign>0?"behind":"in front of")} the wood move {sum/(19*(last.Length/7)):F3} steps of 255 in a tenth of a second"));
                }
            Save("vesper-lee-tufts");
            eyes.SetPositionAndRotation(new Vector3(0,ground+1.8f,0),Quaternion.LookRotation(new Vector3(-.87f,.02f,-.49f)));
            game.eyes.fieldOfView=60;
            yield return Steady(wind,300);
            Save("vesper-lee-wood");
            var timing=new FrameTiming[1];
            var chip=new[]{new List<double>(),new List<double>()};
            for(int i=0;i<480;i++)
            {
                off=i/60%2==1;
                Blow(wind);
                FrameTimingManager.CaptureFrameTimings();
                yield return Frames(1);
                if(i%60>12 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) chip[off?1:0].Add(timing[0].gpuFrameTime);
            }
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering-=Begin;
            var march=typeof(FloraField).GetMethod("Lee",Instance);
            var finish=typeof(FloraField).GetMethod("FinishLee",Instance);
            var main=new List<double>();
            var whole=new List<double>();
            for(int i=0;i<200;i++)
            {
                Blow(wind);
                double from=Worked;
                var clock=System.Diagnostics.Stopwatch.StartNew();
                march.Invoke(plants,new object[]{east,north});
                double sent=Worked-from;
                ((Unity.Jobs.JobHandle)Read("leeJob")).Complete();
                whole.Add(clock.Elapsed.TotalMilliseconds);
                from=Worked;
                finish.Invoke(plants,null);
                main.Add(sent+Worked-from);
            }
            double Middle(List<double> list) { list.Sort(); return list.Count==0?0:list[list.Count/2]; }
            Debug.Log(FormattableString.Invariant($"LOOK LEE cost: main thread {Middle(main):F3} ms, map ready after {Middle(whole):F3} ms, graphics {Middle(chip[0]):F2} ms with and {Middle(chip[1]):F2} without"));
            HideShip(false);
            game.enabled=true;
        }

        [LookView("rime-redwick")]
        static IEnumerator RedwickStudy(Vector3 spot,Vector3 light)
        {
            deadline+=2400;
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=LifeLake.Home;
            Set("InOrbit",false);
            double globe=OceanWorld.Radius;
            // Launch seed 1. A natural lull at peak out, with separate weather and orbit clocks.
            var lake=LifeLake.Nearest(340269.62,1569937.36,1,out var mouth);
            if(lake==null || mouth.Tower) throw new InvalidOperationException("Redwick mouth moved");
            const float seconds=57600;
            BinarySystem.Reset(9107.86);
            var side=new Vector2(-mouth.Along.y,mouth.Along.x);
            double e=mouth.East+34*side.x,n=mouth.North+34*side.y;
            game.Local.ManualEntry(e/globe,n/globe,OceanWorld.IntactHeight(e,n)-LandingGear.Feet[0].y,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.Airflow.Seek(seconds,mouth.Height,OceanWorld.Point(e/globe,n/globe));
            var from=side*1.18f+mouth.Along*.38f;
            var eye=Place(mouth.East+from.x,mouth.North+from.y,mouth.Height+1.25f);
            var target=Place(mouth.East,mouth.North,mouth.Height-.04f);
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            game.eyes.fieldOfView=51;
            IEnumerator Settle(int frames)
            {
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    game.Fauna.Tick(1f/30);
                    yield return Frames(1);
                }
                var day=WorldClimate.DayAt(3,mouth.East/globe,mouth.North/globe,mouth.Height,BinarySystem.Time);
                var tide=lake.Tide(BinarySystem.Time);
                Debug.Log(FormattableString.Invariant($"LOOK Redwick seed {OceanWorld.Seed(3)} at {mouth.East:F2},{mouth.North:F2} epoch {BinarySystem.Time:F2} air {game.weather.LocalAir.Seconds:F2} wind {game.weather.LocalAir.SurfaceWind.magnitude:F2} C {day.Now:F2} sun {game.Sun.Direction.y:F2} visible {game.Sun.Visibility} out {tide.Out(mouth.Set)} flow {tide.Draught:F3}"));
            }
            yield return Settle(180);
            Save("redwick-awake");
            Tremor.Feel(mouth.East+from.x,mouth.North+from.y,Tremor.Step);
            yield return Settle(18);
            Save("redwick-shut");
        }

        [LookView("rime-menders")]
        static IEnumerator MenderWatch(Vector3 spot,Vector3 light)
        {
            deadline+=2400;
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=LifeLake.Home;
            Set("InOrbit",false);
            double globe=OceanWorld.Radius;
            var lake=LifeLake.Nearest(340269.62,1569937.36,1,out var wick);
            var party=new FaunaContact[8];
            const double peak=9114,air=57606;
            var tide=lake.Tide(peak);
            var tower=lake.Mouths.Where(m=>m.Tower && m.Set==wick.Set)
                .OrderByDescending(m=>LifeFrost.Watch(lake,m,peak,air,party))
                .ThenBy(m=>Math.Abs(m.Index-wick.Index)).First();
            var pose=Quaternion.LookRotation(new Vector3(-tower.Along.y,0,tower.Along.x));
            double e=tower.East+34*tower.Along.x,n=tower.North+34*tower.Along.y;
            game.Local.ManualEntry(e/globe,n/globe,OceanWorld.IntactHeight(e,n)-LandingGear.Feet[0].y,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            var root=Place(tower.East,tower.North,tower.Height);
            var point=OceanWorld.Point(e/globe,n/globe);
            double recall=lake.Recall();
            Debug.Log(FormattableString.Invariant($"LOOK Menders seed {OceanWorld.Seed(3)} tower {tower.East:F2},{tower.North:F2} Redwick {wick.East:F2},{wick.North:F2} recall {recall:F2} intake {tide.Turn:F2}"));
            IEnumerator See(string name,double epoch,int frames,bool close)
            {
                BinarySystem.Reset(epoch-frames/30d);
                game.weather.Airflow.Seek((float)(air-frames/30d),tower.Height,point);
                int count=LifeFrost.Watch(lake,tower,epoch,air,party);
                var target=root+pose*new Vector3(0,.32f,1.6f);
                var eye=root+pose*new Vector3(1.2f,1.35f,5);
                if(close && count>0)
                {
                    var a=party.Take(count).OrderByDescending(p=>p.CarryingFrost).ThenByDescending(p=>p.Feeding).First();
                    var local=pose*a.Position;
                    target=root+local+Vector3.up*(LifeLake.Floor(tower.East+local.x,tower.North+local.z)-tower.Height+.15f);
                    eye=target+pose*new Vector3(1.04f,.54f,1.27f);
                }
                else if(count>0) eye=root+pose*new Vector3(1.4f,1.6f,10);
                game.eyes.fieldOfView=close?37:52;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    game.Fauna.Tick(1f/30);
                    yield return Frames(1);
                }
                count=LifeFrost.Watch(lake,tower,BinarySystem.Time,game.weather.Airflow.SeaTime,party);
                Debug.Log(FormattableString.Invariant($"LOOK {name} epoch {BinarySystem.Time:F2} weather {game.weather.Airflow.Seconds:F2} wind {game.weather.LocalAir.SurfaceWind.magnitude:F2} flow {lake.Tide(BinarySystem.Time).Draught:F3} outside {count} scraping {party.Take(count).Count(a=>a.Feeding)} carrying {party.Take(count).Count(a=>a.CarryingFrost)}"));
                Save(name);
            }
            yield return See("mender-load",peak,180,true);
            yield return See("mender-home",recall+6,36,false);
            yield return See("mender-door",tide.Turn+30,36,false);
        }

        // The living lakes of Rime from above: a count over the whole belt, the same
        // answers across the seam of longitude, and one end of a lake by day and by night.
        [LookView("rime-tide")]
        static IEnumerator RimeTide(Vector3 spot,Vector3 light) => RimeLake(spot,light);

        [LookView("rime-night")]
        static IEnumerator RimeNight(Vector3 spot,Vector3 light) => RimeLake(spot,light);

        [LookView("rime-bell")]
        static IEnumerator RimeBellStudy(Vector3 spot,Vector3 light) => RimeLake(spot,light);

        [LookView("rime-pit")]
        static IEnumerator RimePitStudy(Vector3 spot,Vector3 light) => RimeLake(spot,light);

        [LookView("rime-lake")]
        static IEnumerator RimeLake(Vector3 spot,Vector3 light)
        {
            deadline+=2400;
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=LifeLake.Home;
            Set("InOrbit",false);
            double globe=OceanWorld.Radius;
            int rows=LifeLake.Rows,blocks=0,chains=0,count=0,warm=0,inside=0,land=0;
            double slowest=0;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            LifeLake shown=null;
            double closest=double.PositiveInfinity;
            var way=new List<float>();
            // Every eleventh block, and all of them where most ships come down.
            for(int i=-230;i<230;i++)
            for(int j=(i+230)%11;j<rows;j+=11)
            {
                double e=(i+.5)*5656,n=ImpactField.Wrap(LifeLake.Home,(j+.5)*2*Math.PI*globe/rows);
                if(Mathf.Abs(WorldClimate.Slant(3,OceanWorld.PointOn(3,e/globe,n/globe)))<.34202f)
                {
                    inside++;
                    if(LifeLake.WarmRock(e,n))
                    {
                        warm++;
                        float y=OceanWorld.IntactHeight(e,n);
                        if(y>5 && WorldClimate.Zone(3,e/globe,n/globe,y).Celsius is >=-52 and <=-35) land++;
                    }
                }
                double start=clock.Elapsed.TotalMilliseconds;
                var chain=LifeLake.ChainAt(i,j);
                slowest=Math.Max(slowest,clock.Elapsed.TotalMilliseconds-start);
                blocks++;
                if(chain.Length==0) continue;
                chains++;
                count+=chain.Length;
                foreach(var lake in chain)
                {
                    way.Add(lake.Width);
                    if(lake.Width<300 || lake.Width>1000 || lake.Mouths.Length is <16 or >20 || lake.Water-lake.Bed<12) throw new InvalidOperationException($"Lake out of measure at {lake.East},{lake.North}");
                    for(int k=1;k<lake.Mouths.Length;k++)
                    {
                        var a=lake.Mouths[k-1]; var b=lake.Mouths[k];
                        if(a.Set!=b.Set) continue;
                        double d=Math.Sqrt((a.East-b.East)*(a.East-b.East)+Math.Pow(ImpactField.Wrap(3,a.North-b.North),2));
                        if(d is <19 or >121) throw new InvalidOperationException($"Mouths {d} m apart at {a.East},{a.North}");
                    }
                    // Near the middle of the chart, where most ships come down.
                    double far=lake.East*lake.East+lake.North*lake.North;
                    if(lake.Width is >350 and <600 && far<closest) (closest,shown)=(far,lake);
                }
            }
            Debug.Log($"LOOK rime-lake census {blocks} blocks, {warm} of {inside} in the belt warm, {chains} chains, {count} lakes, {warm*32f/Mathf.Max(1,count):F1} km2 of warm rock each, {land*32f/Mathf.Max(1,count):F1} of warm land, widths {way.Min():F0} to {way.Max():F0} mean {way.Average():F0}, {clock.ElapsedMilliseconds} ms, slowest block {slowest:F1}");
            // One place asked for from either side of the seam.
            int across=0;
            var one=new List<LifeLake>(); var two=new List<LifeLake>();
            double turn=2*Math.PI*globe;
            for(double e=-52*globe*Math.PI/180;e<-10*globe*Math.PI/180;e+=4000)
            {
                LifeLake.Around(e,.5*turn-900,4000,one);
                LifeLake.Around(e,-.5*turn-900,4000,two);
                if(one.Count!=two.Count) throw new InvalidOperationException($"{one.Count} against {two.Count} lakes at the seam, east {e}");
                foreach(var lake in one) if(!two.Contains(lake)) throw new InvalidOperationException($"Another lake across the seam at {lake.East},{lake.North}");
                across+=one.Count;
            }
            Debug.Log($"LOOK rime-lake seam: {across} lakes found from both sides");
            if(shown==null) throw new InvalidOperationException("No lake");
            // A second visit starts with nothing remembered.
            ((System.Collections.IDictionary)typeof(LifeLake).GetField("known",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetValue(null)).Clear();
            var again=LifeLake.Nearest(shown.Mouths[0].East,shown.Mouths[0].North+turn,50,out _);
            if(again==null || again==shown || !again.Mouths.SequenceEqual(shown.Mouths)) throw new InvalidOperationException("A second visit finds other mouths");

            // Which way Lumen goes, from the ephemeris.
            LifeLake.Mouth open=default,tower=default;
            foreach(var m in shown.Mouths) if(m.Set) { if(m.Tower) tower=m; else open=m; }
            {
                var up=Orbit.Radial(shown.East/globe,shown.North/globe);
                Unity.Mathematics.double3 Sky(double t) => Unity.Mathematics.math.normalize(BinarySystem.Separation(3,2,t));
                double a=shown.East/globe,b=shown.North/globe;
                var eastward=new Unity.Mathematics.double3(Math.Cos(a),-Math.Sin(a)*Math.Cos(b),-Math.Sin(a)*Math.Sin(b));
                var northward=new Unity.Mathematics.double3(0,-Math.Sin(b),Math.Cos(b));
                double best=-1,when=0;
                for(double t=0;t<130000;t+=300) if(Unity.Mathematics.math.dot(Sky(t),up)>best) (best,when)=(Unity.Mathematics.math.dot(Sky(t),up),t);
                var move=Sky(when+300)-Sky(when);
                var level=new Vector2((float)Unity.Mathematics.math.dot(move,eastward),(float)Unity.Mathematics.math.dot(move,northward)).normalized;
                Debug.Log($"LOOK rime-lake Lumen climbs to {Math.Asin(best)*180/Math.PI:F0} degrees and goes {level}, the set end lies {shown.Way}, {Vector2.Angle(level,shown.Way):F1} degrees apart");
                if(Vector2.Angle(level,shown.Way)>25) throw new InvalidOperationException("The ends do not lie along Lumen's path");
            }
            Debug.Log(FormattableString.Invariant($"LOOK rime-lake seed {OceanWorld.Seed(3)}, centre {shown.East:F2}, {shown.North:F2}, width {shown.Width:F1}, way {shown.Way.x:F4}, {shown.Way.y:F4}, ice {shown.Ice:F1}, water {shown.Water:F1}, bed {shown.Bed:F1}"));
            foreach(var m in shown.Mouths) Debug.Log(FormattableString.Invariant($"LOOK rime-lake {(m.Set?"set":"rise")} {m.Index} {(m.Tower?"tower":"open")} {m.East:F2}, {m.North:F2} at {m.Height:F2}"));

            void Land(LifeLake.Mouth m,float up)
            {
                // Beside the crack, out on the shore.
                double e=m.East+(shown.Way.x*34+m.Along.x*14),n=m.North+(shown.Way.y*34+m.Along.y*14);
                game.Local.ManualEntry(e/globe,n/globe,OceanWorld.IntactHeight(e,n)-LandingGear.Feet[0].y+up,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            }
            IEnumerator Picture(string name,LifeLake.Mouth m,Vector2 from,float high,float aim,float fov,int settle=60,float lift=.1f,bool still=false)
            {
                Vector3 At(Vector2 p,float y) => Place(m.East+p.x,m.North+p.y,LifeLake.Floor(m.East+p.x,m.North+p.y)+y);
                var eye=At(from,high);
                var target=At(from.normalized*-aim,lift);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                game.eyes.fieldOfView=fov;
                for(int i=0;i<settle || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    if(still)
                    {
                        object air=game.weather.LocalAir.Conditions;
                        typeof(Squall.FrontReading).GetField("SurfaceWind").SetValue(air,Vector3.right*.5f);
                        typeof(Squall).GetProperty("Conditions").SetValue(game.weather.LocalAir,air);
                    }
                    game.Fauna.Tick(1f/30);
                    yield return Frames(1);
                }
                Save(name);
                Debug.Log($"LOOK {name} {WorldClimate.Celsius(3,m.East/globe,m.North/globe,m.Height,m.Height,BinarySystem.Time):F1} C, sun {game.Sun.Direction.y:F2}");
            }
            var day=WorldClimate.DayAt(3,open.East/globe,open.North/globe,open.Height,0);
            double noon=0,morning=double.NaN;
            for(double t=0;t<day.Length;t+=day.Length/400)
            {
                if(day.At(t)>day.At(noon)) noon=t;
                if(day.Sun(t)>.35f && !(day.At(t)>=day.At(morning))) morning=t;
            }
            var inward=-shown.Way;
            if(Wanted("rime-tide"))
            {
                // Follow successive turns until both peaks are in daylight.
                var outgoing=shown.Tide(0);
                for(int i=0;i<64;i++)
                {
                    outgoing=shown.Tide(outgoing.Turn+1);
                    if(outgoing.SetOut && day.Sun(outgoing.Peak)>.65 && day.Sun(outgoing.Turn)>.6) break;
                }
                var weak=shown.Tide(outgoing.Turn-900);
                var incoming=shown.Tide(outgoing.Turn+1);
                var strong=shown.Tide(incoming.Peak);
                var back=shown.Tide(outgoing.Peak);
                var fresh=again.Tide(outgoing.Peak);
                if(!back.Out(true) || back.Out(false) || back.Dying || back.Draught<.99f ||
                   !weak.Dying || !weak.SetOut || strong.SetOut || strong.Draught<.99f ||
                   fresh.SetOut!=back.SetOut || Math.Abs(fresh.Draught-back.Draught)>.001)
                    throw new InvalidOperationException("Rime tide failed to thin, swap or repeat");
                Debug.Log($"LOOK rime-tide set out {outgoing.Peak:F0}, dying {outgoing.Turn-900:F0} at {weak.Draught:F3}, turn {outgoing.Turn:F0}, set in {incoming.Peak:F0}, return {fresh.Draught:F3}");
                BinarySystem.Reset(outgoing.Peak);
                Land(open,0);
                // Any wind clears the mist, so hold the air still.
                yield return Picture("rime-mist",open,inward*5+open.Along*2,1.6f,0,52,100,.7f,true);
                Land(tower,0);
                var shore=new Vector2(-tower.Along.y,tower.Along.x)*21+tower.Along*17;
                yield return Picture("rime-flag",tower,shore,1.7f,0,56,100,10);
                BinarySystem.Reset(outgoing.Turn-900);
                yield return Picture("rime-thinning",tower,shore,1.7f,0,56,60,10);
                BinarySystem.Reset(incoming.Peak);
                yield return Picture("rime-in",tower,shore,1.7f,0,56,60,10);
                Land(open,0);
                yield return Picture("rime-drift",open,inward*3+open.Along*1.6f,1.6f,0,52,60,.1f);
                game.enabled=true;
                yield break;
            }
            if(Wanted("rime-night"))
            {
                // The same shore breathing out after sunset.
                var dark=shown.Tide(0);
                for(int i=0;i<200;i++)
                {
                    dark=shown.Tide(dark.Turn+1);
                    if(dark.SetOut && day.Sun(dark.Peak) is <-.08f and >-.3f) break;
                }
                BinarySystem.Reset(dark.Peak);
                Land(tower,0);
                // From the neighbouring mouth down into the hollow that holds the fog.
                var low=shown.Mouths.Where(m => m.Set).OrderBy(m => m.Height).First();
                var ledge=shown.Mouths.Where(m => m.Set && m.Index!=low.Index).OrderBy(m => Math.Abs(m.Index-low.Index)).First();
                var above=new Vector2((float)(ledge.East-low.East),(float)ImpactField.Wrap(3,ledge.North-low.North));
                yield return Picture("rime-night",low,above,1.7f,0,60,100,2);
                yield return Picture("rime-night-shore",low,inward*25,1.7f,0,60,30,2);
                Debug.Log($"LOOK rime-tide night set out {dark.Peak:F0}, sun {day.Sun(dark.Peak):F2}");
                game.enabled=true;
                yield break;
            }
            BinarySystem.Reset(noon);
            Land(open,0);
            if(Wanted("rime-bell") || Wanted("hemling"))
            {
                var side=new Vector2(-open.Along.y,open.Along.x);
                float low=open.Height-LifeLake.Hall;
                float ebb=float.PositiveInfinity,flood=float.NegativeInfinity;
                double when=0;
                for(double t=0;t<130000;t+=300)
                {
                    float level=shown.PoolLevel(open,t);
                    ebb=Mathf.Min(ebb,level);
                    flood=Mathf.Max(flood,level);
                    if(Mathf.Abs(level-low-1.65f)<Mathf.Abs(shown.PoolLevel(open,when)-low-1.65f)) when=t;
                }
                BinarySystem.Reset(when);
                Vector3 At(Vector2 p,float up) => Place(open.East+p.x,open.North+p.y,low+up);
                Call(game,"SetStation",Expedition.Station.Walking);
                game.GetComponent<CharacterController>().enabled=false;
                var from=-side*1.4f+open.Along*1.8f;
                game.transform.position=At(from,RimePit.Landing+.02f);
                var eye=At(from,RimePit.Landing+1.55f);
                var target=At(side*3-open.Along*.6f,2.55f);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Quaternion.Inverse(game.Rotation)*Vector3.up));
                game.eyes.fieldOfView=68;
                for(int i=0;i<270 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    Call(game.Cutter,"Lamp",false);
                    game.Fauna.Tick(1f/30);
                    yield return Frames(1);
                }
                Physics.SyncTransforms();
                var down=Quaternion.Inverse(game.Rotation)*Vector3.down;
                float floor=Felt(eye,down,3,out var contact)?contact.distance:float.PositiveInfinity;
                float depth=game.Waters.Depth(At(side*3.6f,0));
                float expected=shown.PoolLevel(open,BinarySystem.Time)-low;
                Debug.Log(FormattableString.Invariant($"LOOK rime-bell {open.East:F3},{open.North:F3} shelf {low+RimePit.Landing:F2} eye above rock {floor:F2} ebb {ebb:F2} flood {flood:F2} epoch {BinarySystem.Time:F0} depth {depth:F2} expected {expected:F2}"));
                if(Mathf.Abs(floor-1.55f)>.15f || Mathf.Abs(depth-expected)>.05f || flood-ebb<.5f || game.weather.daylight.intensity>.01f)
                    throw new InvalidOperationException("Bell water or darkness disagrees with the room");
                if(Wanted("rime-bell")) Save("rime-bell");
                if(Wanted("hemling"))
                    yield return HemlingWall(At(side*4,expected+.14f),(At(side,0)-At(Vector2.zero,0)).normalized,down);
                game.enabled=true;
                yield break;
            }
            if(Wanted("rime-pit"))
            {
                var side=new Vector2(-open.Along.y,open.Along.x);
                yield return Picture("rime-pit",open,side*.76f,1.6f,.2f,67,270);
                Physics.SyncTransforms();
                var down=Quaternion.Inverse(game.Rotation)*Vector3.down;
                var start=Place(open.East,open.North,open.Height+1);
                float depth=float.PositiveInfinity;
                foreach(var hit in Physics.SphereCastAll(start,.35f,down,9,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(hit.collider.name is "Ocean island" or "Fractured basalt") depth=Mathf.Min(depth,hit.distance-.65f);
                double x=open.East+side.x*.9,z=open.North+side.y*.9;
                float rim=Felt(Place(x,z,LifeLake.Floor(x,z)+1),down,2,out var contact)?contact.distance-1:float.PositiveInfinity;
                float cap=GroundLedger.Top(tower.East,tower.North,tower.Height);
                Debug.Log(FormattableString.Invariant($"LOOK rime-pit open {open.East:F3},{open.North:F3} sphere depth {depth:F3} rim error {rim:F3} tower {tower.East:F3},{tower.North:F3} drop {tower.Height-cap:F3}"));
                if(Mathf.Abs(depth-(LifeLake.Hall-RimePit.Landing))>.2f || Mathf.Abs(rim)>.15f || cap!=tower.Height)
                    throw new InvalidOperationException("Rime mouth contact disagrees with its collar");
                game.enabled=true;
                yield break;
            }
            yield return Picture("rime-mouth-day",open,inward*2.6f+open.Along*1.4f,1.5f,0,48,150);
            yield return Picture("rime-crack",open,open.Along*-9+inward*2.5f,1.8f,22,55);
            var door=new Vector2(-tower.Along.y,tower.Along.x);
            Land(tower,0);
            yield return Picture("rime-breathstack",tower,door*13+tower.Along*10,1.7f,0,56,100,6);
            Physics.SyncTransforms();
            var foot=Place(tower.East,tower.North,tower.Height);
            var forward=new Vector3(door.x,0,door.y);
            bool Wall(float y) => Physics.RaycastAll(foot+forward*3+Vector3.up*y,-forward,3)
                .Any(hit=>hit.collider.name=="Breathstack");
            if(!Wall(1.1f) || Wall(.3f)) throw new InvalidOperationException("Breathstack wall or doorway missing");
            Debug.Log($"LOOK rime-lake wall solid above the open doorway at set {tower.Index}");
            BinarySystem.Reset(morning);
            yield return Picture("rime-mouth-cold",open,inward*2.6f+open.Along*1.4f,1.5f,0,48,90);
            BinarySystem.Reset(noon);
            Land(open,60);
            yield return Picture("rime-end-above",open,inward*70+open.Along*-60,42,30,60,150);

            // The best view of 60 lakes with the curve of the world reckoned in,
            // on foot and 7 km from the towers.
            const double farEast=204859.98, farNorth=-387754.36;
            var ridge=new Vector2(1215.5f,-7015f);
            var near=new List<LifeLake>();
            LifeLake.Around(farEast,farNorth,2000,near);
            var middle=near.SelectMany(l=>l.Mouths).OrderBy(m=>Math.Abs(m.East-farEast)+Math.Abs(m.North-farNorth)).First();
            if(!middle.Tower || Math.Abs(middle.East-farEast)>1) throw new InvalidOperationException("The Breathstack seen from 7 km has moved");
            double east=middle.East+ridge.x,north=middle.North+ridge.y;
            var sky=WorldClimate.DayAt(3,east/globe,north/globe,LifeLake.Floor(east,north),0);
            double bright=0;
            for(int i=1;i<100;i++) if(sky.Sun(i*sky.Length/100)>sky.Sun(bright)) bright=i*sky.Length/100;
            BinarySystem.Reset(bright);
            east+=ridge.x*.005; north+=ridge.y*.005; // Park 35 m behind the observer.
            game.Local.ManualEntry(east/globe,north/globe,LifeLake.Floor(east,north)-LandingGear.Feet[0].y,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            float footView=game.Settings.viewFoot;
            float scope=2*Mathf.Rad2Deg*Mathf.Atan(Mathf.Tan(footView*Mathf.Deg2Rad*.5f)/Inventory.Magnification);
            // Aim down by most of what the ground falls away over 7 km.
            yield return Picture("rime-line-7km",middle,ridge,1.62f,0,footView,150,-14);
            yield return Picture("rime-line-7km-scope",middle,ridge,1.62f,0,scope,60,-14);
            game.enabled=true;
        }

        [LookView("lumen-hearth")]
        static IEnumerator HearthStudy(Vector3 spot,Vector3 light) => HearthStudy(false);

        // A keeper with a load before, during and after Rime covers the sun.
        [LookView("lumen-eclipse")]
        static IEnumerator EclipseStudy(Vector3 spot,Vector3 light) => HearthStudy(false,false,true);

        [LookView("lumen-scan")]
        static IEnumerator KeeperScan(Vector3 spot,Vector3 light) => HearthStudy(true);

        [LookView("lumen-glints")]
        static IEnumerator GlintStudy(Vector3 spot,Vector3 light)
        {
            yield return HearthStudy(false,true);
            yield return LumenBank(false,true,true);
            yield return LumenBank(true,false,true);
        }

        static IEnumerator HearthStudy(bool scanner,bool glints=false,bool eclipse=false)
        {
            deadline+=2400;
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=2;
            Set("InOrbit",false);
            BinarySystem.Reset(eclipse?99533:0);
            if(!HearthRange.Find(eclipse?-883:1322,eclipse?9842:13980,out var site)) throw new InvalidOperationException("No colony on the bank");
            double e=0,n=0;
            var plants=game.weather.GetComponent<FloraField>();
            Vector3 Move(HearthRange next)
            {
                site=next;
                e=site.East;
                n=site.North;
                double shipE=e+22,shipN=n-30;
                float deck=OceanWorld.IntactHeight(shipE,shipN);
                deck=LandingSite.Survey(2,(int)shipE,(int)shipN,deck,out var land,out _)?
                    land.Deck:deck-LandingGear.Feet[0].y;
                game.Local.ManualEntry(shipE/OceanWorld.Radius,shipN/OceanWorld.Radius,deck,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                return Place(e,n,site.Height);
            }
            var first=site;
            var root=Move(site);
            IEnumerator Picture(string name,Vector3 eye,Vector3 aim,float fov,int settle=36)
            {
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
                game.eyes.fieldOfView=fov;
                for(int i=0;i<settle || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    game.Fauna.Tick(1f/30);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                Save(name);
                var h=game.Fauna.Hearths;
                Debug.Log($"LOOK {name} at {e},{n} epoch {BinarySystem.Time:F1} hour {site.Hour(BinarySystem.Time):F2} sun {game.Sun.Direction.y:F2}, sites {h?.Active}, workers {h?.Count}, snow {game.weather.Snow?.Lying}");
            }

            yield return Picture(eclipse?"lumen-eclipse-before":"lumen-hearth",root+new Vector3(7,2.35f,-10),root+Vector3.up,51,145);
            var family=game.Fauna.Hearths;
            if(family==null || family.Count==0) throw new InvalidOperationException("No workers on the trails");
            if(eclipse)
            {
                BinarySystem.Reset(99600);
                yield return Picture("lumen-eclipse",root+new Vector3(7,2.35f,-10),root+Vector3.up,51);
                int held=-1;
                for(int i=0;i<family.Count;i++)
                {
                    Debug.Log($"LOOK shadow {family[i].Id} {family[i].Pose} offset {family[i].Position-root}");
                    if(family[i].Pose==KeeperPose.Hold) held=i;
                    else if(family[i].Pose!=KeeperPose.Sit) throw new InvalidOperationException($"{family[i].Pose} in totality");
                }
                if(held<0) throw new InvalidOperationException("Nobody holds a load in totality");
                var keeper=family[held];
                var beside=Vector3.Cross(Vector3.up,keeper.Forward).normalized;
                var close=keeper.Position+beside*.6f+keeper.Forward*.6f+Vector3.up*.18f;
                yield return Picture("lumen-eclipse-hold",close,keeper.Position,36,20);
                BinarySystem.Reset(101630);
                yield return Picture("lumen-eclipse-after",close,keeper.Position,36,20);
                bool back=false;
                for(int i=0;i<family.Count;i++) back|=family[i].Id==keeper.Id && family[i].Pose==KeeperPose.Carry;
                if(!back) throw new InvalidOperationException("The held load was not carried on");
                BinarySystem.Reset();
                game.enabled=true;
                yield break;
            }
            if(glints)
            {
                var lip=root+new HearthShell(site).Vent(0);
                yield return Picture("lumen-rim",lip+new Vector3(.12f,.29f,-.44f),lip+new Vector3(0,.08f,-.24f),39);
                family.Springs.CheckGlints(false,BinarySystem.Time);
                var day=WorldClimate.DayAt(2,e/OceanWorld.Radius,n/OceanWorld.Radius,site.Height,0);
                BinarySystem.Reset((222-site.Hour(0))*day.Length/308);
                yield return Picture("lumen-cap",lip+new Vector3(.05f,.21f,-.09f),lip+new Vector3(.06f,-.08f,.15f),25,82);
                family.Springs.CheckGlints(true,BinarySystem.Time);
                BinarySystem.Reset();
                game.enabled=true;
                yield break;
            }
            if(scanner)
            {
                yield return ScanHearth(family,root+new HearthShell(site).Vent(0));
                game.enabled=true;
                yield break;
            }
            if(OceanWorld.OverlapsRock(e,n,site.Radius+.38f)) throw new InvalidOperationException("Basalt through the hearth");
            int tread=0;
            for(int trail=0;trail<8;trail++)
                for(float d=0;d<site.Length(trail);d+=.5f)
                {
                    var p=site.Trail(trail,d);
                    if(OceanWorld.OverlapsRock(e+p.x,n+p.z,.18f)) throw new InvalidOperationException($"Buried trail {trail} at {d}");
                    if(family.Worn(e+p.x,n+p.z)) tread++;
                }
            if(tread<480) throw new InvalidOperationException($"Insufficient worn paths {tread}");
            Debug.Log($"LOOK mound and 8 routes clear of basalt, {tread} worn trail samples");
            yield return Picture("lumen-paths",root+new Vector3(6,32,-20),root+Vector3.up,68);
            for(int i=0;i<family.Count;i++) Debug.Log($"LOOK member {i} {family[i].Id} {family[i].Pose} offset {family[i].Position-root}");
            int chosen=0;
            for(int i=0;i<family.Count;i++) if(family[i].Pose==KeeperPose.Rake) { chosen=i; break; }
            var worker=family[chosen];
            var right=Vector3.Cross(Vector3.up,worker.Forward).normalized;
            if(Vector3.Dot(right,game.Sun.Direction)<0) right=-right;
            yield return Picture("lumen-keeper",worker.Position+right*.85f+worker.Forward*.45f+Vector3.up*.18f,
                worker.Position,36,20);
            Physics.SyncTransforms();
            worker=family[chosen];
            var vent=root+new HearthShell(site).Vent(0);
            if(!family.Read(new Ray(vent+Vector3.up*2,Vector3.down),3,out int k,out _,out string detail) ||
                k>=0 || detail!="Warm air vent" || family.Warmth(vent)<.9f || family.Warmth(root+Vector3.right*7)>0)
                throw new InvalidOperationException($"Incorrect vent reading {detail} {family.Warmth(vent)}");
            if(game.Fauna.Count>0 || !family.Read(new Ray(worker.Position+Vector3.up*.5f,Vector3.down),.7f,
                out k,out _,out detail) || k!=chosen || detail!=worker.Activity)
                throw new InvalidOperationException($"Incorrect worker reading {k} {detail}");
            var detector=new LifeDetector { Enabled=true };
            detector.Sweep(game,game.Fauna,LifeDetector.SweepSeconds,0,worker.Position+Vector3.up*1.5f,true);
            int found=0;
            for(int i=0;i<detector.Count;i++)
            {
                var track=detector[i];
                if(track.Id==worker.Id && track.Name=="Hearthkeeper" && track.Activity==worker.Activity) found++;
            }
            if(found!=1) throw new InvalidOperationException($"Expected one Hearthkeeper fix, found {found}");
            detector.Reset();
            detector.Sweep(game,game.Fauna,LifeDetector.SweepSeconds,0,Vector3.zero,false);
            if(detector.Count<1) throw new InvalidOperationException("No visible cockpit contacts");
            for(int i=0;i<detector.Count;i++)
            {
                bool present=false;
                for(int j=0;j<family.Count;j++) if(detector[i].Id==family[j].Id) present=true;
                if(!present) throw new InvalidOperationException("Nonexistent cockpit contact");
            }
            Debug.Log($"LOOK vent warmth, containment, Keeper scan and identity pass for {worker.Id}, cockpit {detector.Count}");
            for(int i=0;i<family.Count;i++)
            {
                var rake=family[i];
                if(rake.Pose!=KeeperPose.Rake) continue;
                right=Vector3.Cross(Vector3.up,rake.Forward).normalized;
                if(Vector3.Dot(right,game.Sun.Direction)<0) right=-right;
                var touch=rake.Position+rake.Forward*.17f-Vector3.up*.079f;
                yield return Picture("lumen-paws",touch+right*.32f+rake.Forward*.66f+Vector3.up*.23f,
                    touch+Vector3.up*.024f,36,5);
                break;
            }
            bool returned=false;
            for(int i=0;i<family.Count;i++) if(family[i].Pose==KeeperPose.Carry)
            {
                var carrier=family[i];
                right=Vector3.Cross(Vector3.up,carrier.Forward).normalized;
                if(Vector3.Dot(right,game.Sun.Direction)<0) right=-right;
                yield return Picture("lumen-carry",carrier.Position+right*.77f+carrier.Forward*.82f+Vector3.up*.15f,
                    carrier.Position,36,5);
                returned=true;
                break;
            }
            if(!returned) throw new InvalidOperationException("No visible moss return");
            // Find a sunward worker on this same bank. Use its actual work
            // clock so the region, arms and combs all see the same light.
            uint facing=0;
            double epoch=0;
            float alignment=-2;
            for(int t=60;t<=1800 && alignment<.59f;t+=30)
            {
                BinarySystem.Reset(t);
                game.Fauna.Tick(1f/30,false);
                for(int j=0;j<family.Count;j++)
                {
                    var rake=family[j];
                    float sun=Vector3.Dot(rake.Forward,game.Sun.Direction);
                    if(rake.Pose!=KeeperPose.Rake || sun<=alignment) continue;
                    alignment=sun;
                    facing=rake.Id;
                    epoch=t;
                }
            }
            BinarySystem.Reset(epoch);
            game.Fauna.Tick(1f/30,false);
            bool combs=false;
            for(int j=0;j<family.Count;j++)
            {
                var raker=family[j];
                if(raker.Id!=facing || raker.Pose!=KeeperPose.Rake) continue;
                right=Vector3.Cross(Vector3.up,raker.Forward).normalized;
                if(Vector3.Dot(right,game.Sun.Direction)<0) right=-right;
                var hands=raker.Position+raker.Forward*.13f-Vector3.up*.06f;
                yield return Picture("lumen-combs",hands+right*.49f+raker.Forward*.65f+Vector3.up*.16f,
                    hands+Vector3.up*.043f,36,4);
                combs=true;
                break;
            }
            if(!combs) throw new InvalidOperationException("No raking contact for comb study");
            double dusk=(222-site.Hour(0))*WorldClimate.DayAt(2,e/OceanWorld.Radius,n/OceanWorld.Radius,site.Height,0).Length/308;
            for(int i=0;i<1000;i++,dusk+=30)
            {
                float hour=site.Hour(dusk);
                if(hour>173 && hour<294 && site.Breath(0,dusk)>.8f) break;
            }
            BinarySystem.Reset(dusk);
            yield return Picture("lumen-watch",root+new Vector3(4,3.6f,-4),root+Vector3.up*2.05f,49,80);
            for(int i=0;i<family.Count;i++)
                if(family[i].Pose!=KeeperPose.Watch) throw new InvalidOperationException("Worker behind a closed door");
            if(family.Count==0) throw new InvalidOperationException("No keeper on watch");
            var watcher=family[0];
            right=Vector3.Cross(Vector3.up,watcher.Forward).normalized;
            yield return Picture("lumen-lamp",watcher.Position+watcher.Forward*.78f+right*.47f+Vector3.up*.43f,
                watcher.Position,45);
            BinarySystem.Reset();
            if(!HearthRange.Find(-1550,10512,out var other) || other.Seed==first.Seed)
                throw new InvalidOperationException("Missing second Lumen family");
            root=Move(other);
            yield return Picture("lumen-second",root+new Vector3(-9,4,-6),root+Vector3.up,58,140);
            if(other.Relic(4,out var bud))
            {
                yield return Picture("lumen-bud",root+bud+new Vector3(-4,2.04f,-2),root+bud+Vector3.up*.35f,52,45);
                Physics.SyncTransforms();
                var probe=new Ray(root+bud+Vector3.up*2,Vector3.down);
                if(!family.Read(probe,3,out _,out _,out detail) ||
                   detail!="Young heap, not yet warm" || family.Warmth(root+bud)>0)
                    throw new InvalidOperationException("No cold unheated bud reading");
                var saved=GroundLog.Capture();
                try
                {
                    var fill=new GroundChange(GroundKind.Fill,e+bud.x,other.Height+bud.y+.18f,n+bud.z,
                        default,.4f,(uint)game.EcologyTime,added:Matter.Spoil);
                    if(!GroundLedger.Submit(fill) || !GroundLedger.Opened(2,fill.X,fill.Z,2) || other.Relic(4,out _))
                        throw new InvalidOperationException("Fill did not cover the young heap");
                    yield return Picture("lumen-covered",root+bud+new Vector3(-4,2.04f,-2),root+bud+Vector3.up*.35f,52,45);
                    using var arrival=new HearthField(game);
                    arrival.Tick(1f/30,false);
                    Physics.SyncTransforms();
                    var mouth=root+new HearthShell(other).Vent(0);
                    foreach(var observer in new[]{arrival,family})
                    {
                        if(observer.Read(probe,3,out k,out _,out detail) && k<0)
                            throw new InvalidOperationException($"Covered heap still reads {detail}");
                        if(observer.Warmth(mouth)<.9f)
                            throw new InvalidOperationException("Covering the bud cooled the parent hearth");
                    }
                    Debug.Log("LOOK loaded and newly arrived observers agree on covered bud and warm parent");
                }
                finally { GroundLog.Restore(saved); }
            }
            else throw new InvalidOperationException("Expected a cold bud nearby");
            root=Move(first);
            var throat=root+new HearthShell(first).Vent(0);
            yield return Picture("lumen-return",throat+new Vector3(.85f,.93f,-.72f),throat,52,140);
            if(!family.Read(new Ray(throat+Vector3.up*2,Vector3.down),3,out _,out _,out detail) || detail!="Warm air vent")
                throw new InvalidOperationException("Changed vent on returning to the family");
            game.enabled=true;
        }

        // A surveyed rock on the standard Lumen seed. Keep camera, terrain
        // and sun fixed for the wet comparison. Measure the actual scanner
        // surface, so a cosmetic fold without a matching hit cannot pass.
        [LookView("lumen-raintripe")]
        static IEnumerator LumenRaintripe(Vector3 spot,Vector3 light)
        {
            const double x=-496813.44411,z=5609994.45555;
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            Set("InOrbit",false);
            game.StopTurn(Quaternion.identity);
            OceanWorld.World=2;
            BinarySystem.Reset();
            if(!OceanWorld.TryLand(x,z,out float deck,out var up))
                throw new InvalidOperationException("Missing Lumen rock face.");
            float ground=deck+LandingGear.Feet[0].y;
            var rock=Habitat.Sample(x,z,ground,up);
            if(!rock.Suitable(2) || rock.Bedrock<=.53f || rock.Zone.Celsius<=-3)
                throw new InvalidOperationException($"Raintripe survey requires exposed warm rock. Check terrain seed {OceanWorld.Seed(2)}.");
            double radius=OceanWorld.Radius;
            game.Local.ManualEntry((x+26)/radius,z/radius,ground+6,Vector3.zero);
            var field=game.weather.GetComponent<FloraField>();
            var sun=SolarSystem.Observe(game);
            var tangent=Vector3.ProjectOnPlane(sun.Direction,up).normalized;
            var across=Vector3.Cross(up,tangent);
            var site=Place(x,z,ground);
            var eye=site+.31f*up+.43f*tangent+.24f*across;
            var aim=site+.012f*up;
            IEnumerator Pose(string label,float clock,float start,double epoch,bool open)
            {
                BinarySystem.Reset(epoch);
                game.weather.DebugPanel.Follow(new CrewWeather {
                    World=2,Preset=WeatherPreset.Clear,Start=start,East=x,North=z,Direction=Vector2.up
                });
                game.weather.Airflow.Seek(clock,game.Local.Position.y,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye,up));
                game.eyes.fieldOfView=42;
                for(int i=0;i<200;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    field.Refresh(false);
                    yield return Frames(1);
                }
                yield return Still(label,eye,aim,up,42);
                field.Refresh(true);
                int hits=0;
                float highest=0;
                for(int i=0;i<192;i++)
                {
                    float a=i*Mathf.PI/12;
                    var p=site+(Mathf.Sin(a)*tangent+Mathf.Cos(a)*across)*(.05f+i/24*.017f);
                    if(!field.Identify(new Ray(p+.26f*up,-up),.34f,out var name,out _,out float d,out var food,out _)) continue;
                    if(name!="Raintripe" || food.Role!=FloraRole.GrazerFood || food.Forage<=0)
                        throw new InvalidOperationException($"Wrong scanner reading for {label}.");
                    highest=Mathf.Max(highest,.26f-d);
                    hits++;
                }
                Debug.Log($"LOOK {label} {hits} hits, rim height {1000*highest:F2} mm");
                if(hits==0 || (open ? highest>.018f : highest<.032f || highest>.060f))
                    throw new InvalidOperationException($"Raintripe did not respond to {label}.");
            }
            yield return Pose("raintripe-dry",50000,0,0,false);
            // This cell received rain at 195840. Give the bank two minutes of clear sky.
            yield return Pose("raintripe-wet",196320,196200,0,true);
            var day=WorldClimate.DayAt(2,x/radius,z/radius,ground,0);
            yield return Pose("raintripe-frost",100000,0,day.Sunrise-.014*day.Length,false);
            game.weather.DebugPanel.Clear();

            // This shower once produced a jump from one weather interval
            // to the next. A new visitor must find the same opening.
            const double seam=214680, offset=196200, size=FloraField.BedSide;
            double e=size*(Math.Floor(x/size)+.5),n=size*(Math.Floor(z/size)+.5);
            var film=new Raintripe.Film();
            float before=film.Sample(e,n,seam-.005,seam-.005-offset,false);
            float after=film.Sample(e,n,seam+.005,seam+.005-offset,false);
            float arrival=new Raintripe.Film().Sample(e,n,seam+.005,seam+.005-offset,false);
            if(Math.Abs(before-after)>.001f || arrival!=after || Raintripe.Open(1,-.1f)!=0)
                throw new InvalidOperationException("Raintripe changed on a clock boundary or opened while frozen.");
            float year=FloraField.Regrow(2,.28f,.8f,Raintripe.Year,2);
            if(year is <.29f or >.33f || FloraField.Regrow(2,.28f,.8f,200,0)!=1)
                throw new InvalidOperationException("Wrong recovery rate for grazed rock or ground cover.");
            game.enabled=true;
        }

        // Moss under the snow of landing place 1, deep and then thinner.
        [LookView("lumen-snowbed")]
        static IEnumerator LumenSnowbed(Vector3 spot,Vector3 light)
        {
            OceanWorld.World=2;
            Helmet(false);
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            float Depth(float x,float z)
            {
                double e=game.Latitude*OceanWorld.Radius+x,n=game.SurfaceAngle*OceanWorld.Radius+z;
                return OceanWorld.TryFloor(e,n,out float y) ? game.weather.Snow.On(e,n,y,Vector3.up).depth : -1;
            }
            IEnumerator Shot(string label)
            {
                Debug.Log(FormattableString.Invariant($"LOOK {label} clock {BinarySystem.Time:F0} snow {Depth(14,16):F2} {Depth(18,20):F2} {Depth(8,14):F2} C {game.weather.Snow.Air.Celsius:F1}"));
                yield return Still(label,new(20,2.2f,23),new(0,1.3f,0),Vector3.up,45);
                yield return Still(label+"-near",new(18,.9f,21),new(12,0,14),Vector3.up,50);
            }
            const double pictured=953179;
            BinarySystem.Reset(pictured);
            yield return Frames(300);
            yield return Shot("lumen-snowbed-deep");
            var watch=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<5000;i++) Depth(i%70,i/70);
            Debug.Log(FormattableString.Invariant($"LOOK lumen-snowbed 5000 depths in {watch.Elapsed.TotalMilliseconds:F1} ms"));
            double day=SolarSystem.DayOf(2);
            bool thin=false;
            for(int i=1;i<48 && !thin;i++)
            {
                BinarySystem.Reset(pictured+i*day/16);
                yield return Frames(60);
                float depth=Depth(14,16);
                Debug.Log(FormattableString.Invariant($"LOOK lumen-snowbed clock {BinarySystem.Time:F0} snow {depth:F2} sun {game.Sun.Visibility:F2}"));
                thin=depth is >.12f and <.45f && game.Sun.Visibility>.5f;
            }
            if(!thin) yield break;
            yield return Frames(300);
            yield return Shot("lumen-snowbed-thin");
        }

        // A naturally seeded bank. Shoot across the mat at ankle height in daylight.
        [LookView("lumen-moss")]
        static IEnumerator LumenMoss(Vector3 spot,Vector3 light) => LumenBank(false);
        [LookView("lumen-frost")]
        static IEnumerator LumenFrost(Vector3 spot,Vector3 light) => LumenBank(true);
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

        // A wild Riftstalker on her own round comes past foraging Thimblebacks. Nobody is
        // placed. First somebody stands fifteen metres off for a quarter of an hour, and
        // marsh-hunt.txt gets a line for every twentieth of a second of each hunt: who looks
        // up, who calls, who runs and how far she still is. Then he crouches beside the pair
        // that she went for and the same hour is filmed. MarshPair in MarshChecks.cs finds
        // such places, HELIOPAUSE_BANK=herd,east,north,start tries another one.
        [LookView("marsh-hunt")]
        static IEnumerator MarshHunt(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            var place=(Environment.GetEnvironmentVariable("HELIOPAUSE_BANK") is {Length:>0} asked?asked:"719617728,518733.5,2811592.8,540").Split(',')
                .Select(x=>double.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            const float step=.05f;
            OceanWorld.World=0;
            Helmet(false);
            LifeAtlas.Forget();
            LifeAtlas.Survey(LifeAtlas.DemeOf((uint)place[0]));
            var home=LifeAtlas.Home((uint)place[0]);
            var den=home.summer.sites[HerdHome.Bed];
            var away=new Vector2((float)(place[1]-den.East),(float)(place[2]-den.North)).normalized;
            var plants=game.weather.GetComponent<FloraField>();
            var lines=new List<string>();
            FaunaField field=null;
            double east=0,north=0;
            float tall=1.65f;
            Vector3 On(double e,double n,float up) => Place(e,n,(OceanWorld.TryFloor(e,n,out float y)?y:OceanWorld.IntactHeight(e,n))+up);
            void Sit() => game.transform.position=On(east,north,0);
            IEnumerator Arrive(double e,double n,double toEast,double toNorth,double time,bool low)
            {
                field?.Dispose();
                var w=new Watch{home=home,time=time,east=e,north=n,toEast=toEast,toNorth=toNorth,
                    ground=OceanWorld.IntactHeight(e,n),aim=OceanWorld.IntactHeight(toEast,toNorth)};
                yield return Attend(w,1);
                (east,north,tall)=(e,n,low?1.05f:1.65f);
                Call(game,"SetStation",Expedition.Station.Walking);
                typeof(Footing).GetField("stance",Instance).SetValue(game.Feet,low?1f:0f);
                BinarySystem.Reset(time);
                field=new FaunaField(game);
            }
            bool Hunter(out FaunaContact she)
            {
                she=default;
                for(int i=0;i<field.Count;i++) if(field[i].Predator && field[i].Maturity>=1) she=field[i];
                return she.Id!=0;
            }
            bool Forager(uint id,out FaunaContact found)
            {
                found=default;
                foreach(ref readonly var p in field.Foragers) if(p.Id==id) found=p;
                return id!=0 && found.Id!=0;
            }
            float Gap(in FaunaContact a,in FaunaContact b) => new Vector2((float)(a.East-b.East),(float)(a.North-b.North)).magnitude;
            float Nearest(in FaunaContact she,out FaunaContact prey)
            {
                prey=default;
                float best=float.MaxValue;
                foreach(ref readonly var p in field.Foragers)
                {
                    if(p.Id==0 || !p.Exposed) continue;
                    float d=Gap(in p,in she);
                    if(d<best) (best,prey)=(d,p);
                }
                return best;
            }
            void Note(in FaunaContact she,uint nest,string label)
            {
                string line=FormattableString.Invariant($"{label} {BinarySystem.Time:F2} {she.Hunt} {she.Speed:F1} m/s hunger {she.Hunger:F2} caught {field.PredationCount}");
                foreach(ref readonly var p in field.Foragers)
                    if(p.Id!=0 && p.Herd==nest) line+=FormattableString.Invariant($" | {(p.Id==she.Quarry?"quarry":"mate")} {Gap(in p,in she):F1} m {p.Act} look {p.Vigilance:F2}{(p.Alarm>0?" CALLS":"")}{(p.Running?" RUNS":"")}{(p.Exposed?"":" at home")}");
                lines.Add(line);
            }
            // Where every hunt of a quarter of an hour begins.
            yield return Arrive(place[1]+away.x*15,place[2]+away.y*15,place[1],place[2],place[3],false);
            // The camera is set by hand, so his own suit would stand before it.
            var suit=game.GetComponentsInChildren<Renderer>().Where(r=>r.enabled).ToArray();
            foreach(var part in suit) part.enabled=false;
            var hunts=new List<(double time,FaunaContact prey,double fromEast,double fromNorth)>();
            uint nest=0;
            int tail=0;
            for(int i=0;i<900/step;i++)
            {
                BinarySystem.Advance(step);
                if(i%200==0) { Sit(); game.weather.Simulate(game,step); }
                field.Tick(step,false);
                if(i%400==0) yield return Frames(1);
                if(!Hunter(out var she)) continue;
                if(tail==0 && Forager(she.Quarry,out var prey))
                {
                    hunts.Add((BinarySystem.Time,prey,she.East,she.North));
                    lines.Add(FormattableString.Invariant($"hunt {hunts.Count} of nest {prey.Herd} at {prey.East:F2},{prey.North:F2} from {she.East:F2},{she.North:F2}"));
                    nest=prey.Herd;
                    tail=20;
                }
                if(tail==0) continue;
                Note(in she,nest,"scout");
                if(she.Quarry==0 || she.Hunt==HuntPhase.Feeding) tail--;
            }
            lines.Add($"{field.AttemptCount} attempts, {field.PredationCount} caught");
            Debug.Log($"LOOK marsh-hunt scouted {hunts.Count} hunts for foragers, {field.PredationCount} caught");
            void Write() => System.IO.File.WriteAllLines(System.IO.Path.Combine(Folder,"marsh-hunt.txt"),lines);
            Write();
            if(hunts.Count==0) throw new InvalidOperationException("No hunt in fifteen minutes.");
            foreach(var (time,first,fromEast,fromNorth) in hunts.Take(1))
            foreach(float far in new[]{4f,8f,12f})
            {
                // Beside her way in, where the fewest plants stand before the pair.
                var way=new Vector2((float)(fromEast-first.East),(float)(fromNorth-first.North)).normalized;
                double e=0,n=0;
                float best=float.MinValue;
                for(int k=0;k<24;k++)
                {
                    float a=k*Mathf.PI/12;
                    var d=new Vector2(Mathf.Sin(a),Mathf.Cos(a));
                    double x=first.East+d.x*far,z=first.North+d.y*far;
                    float along=Vector2.Dot(d,way);
                    if(along>.35f || along<-.8f || !OceanWorld.TryFloor(x,z,out _) || OceanWorld.OverlapsRock(x,z,.6f)) continue;
                    var from=On(x,z,1.05f);
                    var to=On(first.East,first.North,.12f)-from;
                    float score=-Mathf.Abs(along);
                    if(plants.Identify(new Ray(from,to.normalized),to.magnitude-.3f,out _,out _,out _)) score-=2;
                    if(score>best) (best,e,n)=(score,x,z);
                }
                if(best==float.MinValue) continue;
                yield return Arrive(e,n,first.East,first.North,place[3],true);
                var eye=game.eyes.transform;
                var bank=On(first.East,first.North,.1f);
                void Look(float fov)
                {
                    Sit();
                    var from=On(east,north,tall);
                    var target=fov<50?bank:Vector3.Lerp(bank,On(fromEast,fromNorth,.6f),.25f);
                    eye.SetPositionAndRotation(from,Quaternion.LookRotation(target-from));
                    game.eyes.fieldOfView=fov;
                }
                bool rolling=false,hunted=false;
                float nearest=float.MaxValue;
                Sheet wide=null,near=null;
                int shots=0,after=0;
                string before="",label=FormattableString.Invariant($"marsh-hunt-{hunts.FindIndex(h=>h.time==time)+1}-{far:F0}m");
                float close=2*Mathf.Atan(.75f/far)*Mathf.Rad2Deg;
                for(int i=0;i<(time-place[3]+30)/step && shots<60 && after<12;i++)
                {
                    BinarySystem.Advance(step);
                    if(!rolling)
                    {
                        if(i%200==0) { Sit(); game.weather.Simulate(game,step); }
                        field.Tick(step,false);
                        if(i%400==0) yield return Frames(1);
                        if(!Hunter(out var comes) || comes.Hunger<.55f) continue;
                        float gap=Nearest(in comes,out _);
                        nearest=Mathf.Min(nearest,gap);
                        if(gap>12 || BinarySystem.Time<time-12) continue;
                        rolling=true;
                        (wide,near)=(new(60,6),new(60,6));
                        for(int k=0;k<40;k++)
                        {
                            Look(60);
                            BinarySystem.Advance(1/4000d);
                            game.weather.Simulate(game,1f/4000);
                            field.Tick(1f/4000);
                            yield return Frames(1);
                        }
                        while(UnityEditor.ShaderUtil.anythingCompiling) yield return Frames(1);
                        continue;
                    }
                    game.weather.Simulate(game,step);
                    Look(60);
                    field.Tick(step);
                    if(!Hunter(out var she)) break;
                    if(!hunted && Forager(she.Quarry,out var prey))
                    {
                        hunted=true;
                        nest=prey.Herd;
                        bank=On(prey.East,prey.North,.1f);
                    }
                    if(!hunted) { if(Nearest(in she,out var next)<99) nest=next.Herd; else if(i%10==0) lines.Add("nobody is out"); }
                    Note(in she,nest,label);
                    if(hunted && (she.Quarry==0 || she.Hunt==HuntPhase.Feeding)) after++;
                    yield return Frames(1);
                    if(!hunted && i%10!=0) continue;
                    wide.Add();
                    string line=lines[^1],state=she.Hunt+(line.Contains("CALLS")?" call":"")+(line.Contains("RUNS")?" run":"");
                    if(hunted && state!=before) Save($"{label}-{shots:00}");
                    before=state;
                    // The same moment from the same place, looking closer.
                    Look(close);
                    field.Tick(0);
                    yield return Frames(1);
                    near.Add();
                    shots++;
                }
                Debug.Log(FormattableString.Invariant($"LOOK {label} from {east:F2},{north:F2} {(rolling?"she came":"she stayed away")}, at {nearest:F1} m from one, {(hunted?"hunted":"did not hunt")}, {field.PredationCount} caught, outside {game.Outside}, crouched {game.Feet.Crouched}, best {best:F2}"));
                Write();
                if(!hunted) continue;
                wide.Write(label+"-sheet");
                near.Write(label+"-sheet-close");
                break;
            }
            field.Dispose();
            foreach(var part in suit) if(part) part.enabled=true;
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

        [LookView("lumen-thawfold")]
        static IEnumerator LumenThawfold(Vector3 spot,Vector3 light)
        {
            OceanWorld.World=2;
            BinarySystem.Reset();
            Helmet(false);
            Set("InOrbit",false);
            game.StopTurn(Quaternion.identity);
            double east=0,north=0,r=OceanWorld.Radius;
            bool alongNorth=false;
            bool Bank(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var up)) return false;
                float y=deck+LandingGear.Feet[0].y;
                var bed=Habitat.Sample(x,z,y,up);
                if(bed.Grass<.72f || bed.Moisture<.61f || bed.Zone.Celsius is < -2 or >2) return false;
                var cycle=WorldClimate.DayAt(2,x/r,z/r,y,0);
                if(cycle.Now<2.4f || cycle.Low>-.6f || !FloraField.Channel(x,z,y,out alongNorth)) return false;
                for(int i=-2;i<=2;i++)
                {
                    double e=x+(alongNorth?0:i),n=z+(alongNorth?i:0);
                    if(!Bare(e,n,out float h) || !FloraField.Channel(e,n,h,out _) ||
                       Habitat.Sample(e,n,h,up).Moisture<.61f) return false;
                }
                return true;
            }
            game.weather.Airflow.Seek(0,game.Local.Position.y,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            yield return Settle(36,Bank,16,2.6f,(x,z)=>(east,north)=(x,z));
            if(!OceanWorld.TryFloor(east,north,out float floor)) throw new InvalidOperationException("Missing channel");
            var day=WorldClimate.DayAt(2,east/r,north/r,floor,0);
            var root=Place(east,north,floor);
            // The ship is east of the channel. Look away from it and
            // centre the trough between the two four-metre bank samples.
            var axis=alongNorth?Vector3.forward:Vector3.left;
            var across=alongNorth?Vector3.right:Vector3.forward;
            float lowest=floor;
            var trough=root;
            for(int i=-12;i<=12;i++)
            {
                var offset=across*(i*.25f);
                if(OceanWorld.TryFloor(east+offset.x,north+offset.z,out float h) && h<lowest)
                {
                    lowest=h;
                    trough=root+offset+Vector3.up*(h-floor);
                }
            }
            var eye=trough-axis*2.6f+Vector3.up*1.45f+across*.85f;
            var plants=game.weather.GetComponent<FloraField>();
            IEnumerator Shot(string label,double epoch)
            {
                BinarySystem.Reset(epoch);
                Set("Sun",SolarSystem.Observe(game));
                var snow=game.weather.Snow;
                int waited=0;
                while(!snow.SettleMaps())
                {
                    if(++waited>=1800) throw new TimeoutException($"Snow maps still pending for {label} at {epoch}");
                    yield return Frames(1);
                }
                plants.RegrowAtOnce();
                for(int i=0;i<45;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                Debug.Log(FormattableString.Invariant($"LOOK {label} {east:F3},{north:F3} epoch {epoch:F1} air {WorldClimate.Celsius(2,east/r,north/r,floor,floor,epoch):F2} snow {snow.On(east,north,floor,Vector3.up).depth:F6} waited {waited}"));
                yield return Still(label,eye,trough+axis*.42f+Vector3.up*.14f,Vector3.up,48);
            }
            yield return Shot("thawfold-day",0);
            // The orbit changes during this long day. Day.Until predicts
            // with a fixed sun path, so check the actual air before shooting.
            double freeze=day.Until(-.5f,false);
            while(freeze<day.Length && WorldClimate.Celsius(2,east/r,north/r,floor,floor,freeze)>-.3f)
                freeze+=day.Length/256;
            if(freeze>=day.Length) throw new InvalidOperationException("Channel stayed above freezing");
            double dusk=plants.FanDusk(game.Rotation*trough,axis,day.Until(2,false),freeze);
            yield return Shot("thawfold-dusk",dusk);
            yield return Shot("thawfold-freeze",freeze);
            BinarySystem.Reset();
            game.enabled=true;
        }

        [LookView("lumen-swale")]
        static IEnumerator LumenSwale(Vector3 spot,Vector3 light) => LumenBank(false,true);
        static IEnumerator LumenBank(bool frozen,bool wet=false,bool glints=false)
        {
            string label=frozen?"lumen-frost":wet?"lumen-swale":"lumen-moss";
            OceanWorld.World=2;
            if(!OceanWorld.HasLife(2) || !OceanWorld.HasKeepers(2) || !OceanWorld.HasHerds(2) || OceanWorld.HasSeaLife(2))
                throw new InvalidOperationException("Lumen should carry its own fauna.");
            Helmet(false);
            Set("InOrbit",false);
            game.StopTurn(Quaternion.identity);
            double east=0,north=0;
            bool Bank(double x,double z)
            {
                if(!Bare(x,z,out float height) || Grade(x,z)>8) return false;
                var bed=Habitat.Sample(x,z,height,Vector3.up);
                if(bed.Grass<.45f || bed.Moisture<.45f) return false;
                if(wet && (bed.Grass<.72f || bed.Moisture<.61f)) return false;
                float local=WorldClimate.Celsius(2,x/OceanWorld.Radius,z/OceanWorld.Radius,height,height,BinarySystem.Time);
                var sun=SolarSystem.Surface(2,x/OceanWorld.Radius,z/OceanWorld.Radius,height,BinarySystem.Time);
                if(sun.Visibility<.92f) return false;
                return frozen ? local< -1.8f : local>1.5f;
            }
            yield return Settle(wet?36:2017,Bank,16,2.6f,(x,z)=>(east,north)=(x,z));
            Set("Sun",SolarSystem.Observe(game));
            var plants=game.weather.GetComponent<FloraField>();
            game.Fauna.Tick(1f/30,false);
            game.Marine?.Tick(1f/30,false);
            for(int i=0;i<game.Fauna.Count;i++) if(game.Fauna[i].Species!=FaunaKinds.Lowmane)
                throw new InvalidOperationException("A Vesper herd crossed to Lumen.");
            if(game.Fauna.Colonies.Count!=0 || game.Marine?.Count>0)
                throw new InvalidOperationException("Fauna survived the change to Lumen.");
            if(!OceanWorld.TryFloor(east,north,out float y))
                throw new InvalidOperationException("No ground beneath the Lumen bank.");
            var ground=Place(east,north,y);
            var bed=Habitat.Sample(east,north,y,Vector3.up);
            float now=WorldClimate.Celsius(2,east/OceanWorld.Radius,north/OceanWorld.Radius,y,y,BinarySystem.Time);
            Debug.Log(FormattableString.Invariant($"LOOK {label} mean {bed.Zone.Celsius:F2} C now {now:F2} C turf {bed.Grass:F2} moisture {bed.Moisture:F2}"));
            var eye=ground+new Vector3(0,.38f,-.92f);
            var aim=ground+Vector3.up*.07f;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
            for(int i=0;i<30;i++)
            {
                game.weather.Simulate(game,1f/60);
                plants.Refresh(false);
                yield return Frames(1);
            }
            if(glints)
            {
                game.Fauna.Tick(1f/60);
                var springs=game.Fauna.Hearths.Springs;
                if(frozen)
                {
                    if(plants.Count(3)==0 || springs.FirstMoss!=null)
                        throw new InvalidOperationException("Expected frozen moss without Glints.");
                    Save("lumen-glint-frost");
                    game.enabled=true;
                    yield break;
                }
                var patch=springs.FirstMoss??throw new InvalidOperationException("No Glints on thawed wet moss.");
                var macro=patch+new Vector3(.022f,.34f,-.054f);
                game.eyes.transform.SetPositionAndRotation(macro,Quaternion.LookRotation(patch+Vector3.up*.11f-macro));
                game.eyes.fieldOfView=30;
                for(int i=0;i<24;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    game.Fauna.Tick(1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                Save("lumen-glint-moss");
                BinarySystem.Reset(WorldClimate.DayAt(2,east/OceanWorld.Radius,north/OceanWorld.Radius,y,0).Length*.5);
                Set("Sun",SolarSystem.Observe(game));
                game.Fauna.Tick(1f/60);
                if(springs.FirstMoss!=null) throw new InvalidOperationException("Glints still on the moss at night.");
                BinarySystem.Reset();
                game.enabled=true;
                yield break;
            }
            yield return Still(label,eye,aim,Vector3.up,53);
            var lens=game.eyes.GetComponent<CameraResponse>();
            Debug.Log(FormattableString.Invariant($"LOOK {label} sun {game.Sun.Brightness:F2} visible {game.Sun.Visibility:F2} intensity {game.weather.daylight.intensity:F2} exposure {lens?.ExposureEV:F2} luminance {lens?.MeteredLuminance:F3}"));
            yield return Still(label+"-bank",ground+new Vector3(0,.29f,-1),ground+new Vector3(0,.1f,1),Vector3.up,59);
            yield return Still(label+"-close",ground+new Vector3(0,.21f,-.45f),aim,Vector3.up,46);
            var side=Vector3.Cross(Vector3.up,game.Sun.Direction).normalized;
            if(side.x>0) side=-side;
            yield return Still(label+"-land",ground+Vector3.up*.75f,ground+side*4,Vector3.up,60);
            yield return Still(label+"-ridge",ground+Vector3.up*.65f,ground+Vector3.forward*5,Vector3.up,53);
            plants.Refresh(true);
            Debug.Log($"LOOK {label} drawn {plants.Count(0)}, {plants.Count(1)}, {plants.Count(2)}, {plants.Count(3)}, {plants.Count(4)}");
            if(plants.Count(4)!=0 || plants.Count(3)==0)
                throw new InvalidOperationException("A Lumen fen needs moss and native flora.");
            game.enabled=true;
        }

        [LookView("nature-sit")] static IEnumerator NatureVesper(Vector3 spot,Vector3 light) => Seated(0,LifeStation.Water,"nature-sit-vesper");
        [LookView("nature-sit-ochre")] static IEnumerator NatureOchre(Vector3 spot,Vector3 light) => Seated(1,LifeStation.Bask,"nature-sit-ochre");
        [LookView("nature-sit-lumen")] static IEnumerator NatureLumen(Vector3 spot,Vector3 light) => Seated(2,LifeStation.Feed,"nature-sit-lumen");
        [LookView("nature-sit-rime")] static IEnumerator NatureRime(Vector3 spot,Vector3 light) => Seated(3,LifeStation.Feed,"nature-sit-rime");

        static IEnumerator Seated(int world,LifeStation station,string label)
        {
            deadline+=1800;
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=world;
            LifeAtlas.Forget();
            if(!RunChecks.Bench(world,station,300+world*10,out var home,out double start,out double e,out double n)) throw new InvalidOperationException("Nowhere to sit");
            BinarySystem.Reset(start);
            LifeScript.Where(home,start+170,out var goal);
            var back=new Vector2((float)(e-goal.East),(float)(n-goal.North)).normalized;
            double shipE=e+back.x*110,shipN=n+back.y*110;
            game.Local.ManualEntry(shipE/OceanWorld.Radius,shipN/OceanWorld.Radius,Mathf.Max(1,OceanWorld.IntactHeight(shipE,shipN))+3,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            LifeAtlas.Tick(e,n,1e9f);
            Vector3 At(double x,double z,float up)
            {
                if(!OceanWorld.TryFloor(x,z,out float y)) y=OceanWorld.IntactHeight(x,z);
                return Quaternion.Inverse(game.Rotation)*new Vector3((float)(x-game.Latitude*OceanWorld.Radius),y+up-game.Local.Position.y,(float)(z-game.SurfaceAngle*OceanWorld.Radius));
            }
            var plants=game.weather.GetComponent<FloraField>();
            for(int i=0;i<150;i++)
            {
                game.transform.position=At(e,n,0);
                game.eyes.transform.SetPositionAndRotation(At(e,n,1.5f),Quaternion.LookRotation(At(goal.East,goal.North,1)-At(e,n,1.5f)));
                game.weather.Simulate(game,1f/30);
                plants?.Refresh(false);
                yield return Frames(1);
            }
            Physics.SyncTransforms();
            var field=game.Fauna;
            var sheet=new Sheet(20,5);
            var gaze=(At(goal.East,goal.North,1)-At(e,n,1.5f)).normalized;
            game.eyes.fieldOfView=46;
            for(int minute=0;minute<20;minute++)
            {
                for(int i=0;i<1160;i++)
                {
                    BinarySystem.Advance(.05);
                    field.Tick(.05f,false);
                    if(i%400==0) { game.weather.Simulate(game,1f/30); game.transform.position=At(e,n,0); yield return Frames(1); }
                }
                var eye=At(e,n,1.5f);
                var pull=Vector3.zero;
                for(int i=0;i<field.Count;i++) { var to=field[i].Position-eye; pull+=to.normalized/(6+to.magnitude); }
                if(pull!=Vector3.zero) gaze=pull.normalized;
                gaze.y=Mathf.Clamp(gaze.y,-.12f,.05f);
                for(int i=0;i<60;i++)
                {
                    BinarySystem.Advance(1/30d);
                    game.transform.position=At(e,n,0);
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(gaze));
                    game.weather.Simulate(game,1f/30);
                    field.Tick(1f/30);
                    yield return Frames(1);
                }
                sheet.Add();
                if(minute%3==1) Save($"{label}-{minute+1:00}");
                var acts=new Dictionary<FaunaAct,int>();
                float near=999;
                for(int i=0;i<field.Count;i++)
                {
                    acts[field[i].Act]=acts.TryGetValue(field[i].Act,out int k)?k+1:1;
                    near=Mathf.Min(near,(field[i].Position-eye).magnitude);
                }
                Debug.Log($"LOOK {label} minute {minute+1}: {field.Count} acting, {field.Distant} distant, {field.Kites.Shown} kites, nearest {near:F0} m, {string.Join(", ",acts.OrderByDescending(a=>a.Value))}");
            }
            sheet.Write(label);
            game.enabled=true;
        }

        // The same bill by its parts, at one landing of each world.
        [LookView("life-bill")]
        static IEnumerator Parts(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                OceanWorld.World=world;
                game.Local.Park(LandingSite.Find(1));
                game.StopTurn(LandingSite.Current.Pose);
                yield return Frames(150);
                game.enabled=false;
                Debug.Log($"LOOK bill on {OceanWorld.Name(world)}, {game.Fauna.Count} acting: "+game.Fauna.Bill(900,1/60f));
                game.enabled=true;
            }
        }

        [LookView("life-cost")] static IEnumerator Bill(Vector3 spot,Vector3 light) => LifeCost();

        // What all the animals take of a frame beside the first landing of each
        // world, thought, posing and submission together. The log holds the numbers.
        [LookView("nature-cost")]
        static IEnumerator NatureCost(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                OceanWorld.World=world;
                game.Local.Park(LandingSite.Find(1));
                game.StopTurn(LandingSite.Current.Pose);
                game.enabled=false;
                for(int i=0;i<240;i++) { BinarySystem.Advance(1/60d); game.weather.Simulate(game,1f/60); game.Fauna.Tick(1f/60); yield return Frames(1); }
                var spent=new List<double>();
                var watch=new System.Diagnostics.Stopwatch();
                int drawn=0,most=0;
                long bytes=0;
                for(int i=0;i<900;i++)
                {
                    // Turn slowly on the spot, so that every side has its share.
                    game.eyes.transform.SetPositionAndRotation(new Vector3(0,2.4f,-14),Quaternion.Euler(0,i*.4f,0));
                    BinarySystem.Advance(1/60d);
                    game.weather.Simulate(game,1f/60);
                    long before=GC.GetAllocatedBytesForCurrentThread();
                    watch.Restart();
                    game.Fauna.Tick(1f/60);
                    spent.Add(watch.Elapsed.TotalMilliseconds);
                    bytes+=GC.GetAllocatedBytesForCurrentThread()-before;
                    drawn+=game.Fauna.Rendered;
                    most=Mathf.Max(most,game.Fauna.Count);
                    yield return Frames(1);
                }
                spent.Sort();
                Debug.Log(FormattableString.Invariant($"LOOK cost on {OceanWorld.Name(world)}: up to {most} acting, {drawn/900f:F1} drawn, median {spent[450]:F3} ms, 95% under {spent[855]:F3}, worst {spent[899]:F3}, {bytes/900} bytes a frame"));
                game.enabled=true;
            }
        }

        static IEnumerator ScanHearth(HearthField family,Vector3 vent)
        {
            var eye=game.eyes.transform;
            var identify=typeof(HandheldScanner).GetMethod("Identify",Instance);
            var scan=game.Pack.Scanner;
            game.Pack.Use(game,2);
            game.eyes.fieldOfView=Inventory.Zoomed;
            var failures=new List<string>();
            IEnumerator Read(string label,Vector3 from,Vector3 at,string name,string heading)
            {
                // Keep the sleeve attached and make the cabin check follow the observer.
                var view=Quaternion.LookRotation(at-from);
                game.transform.SetPositionAndRotation(from-Vector3.up*1.5f,Quaternion.Euler(0,view.eulerAngles.y,0));
                eye.SetPositionAndRotation(from,view);
                Physics.SyncTransforms();
                identify.Invoke(scan,new object[]{game,new Ray(from,at-from),true});
                for(int i=0;i<20;i++)
                {
                    game.Fauna.Tick(0);
                    game.Tools.Tick(1f/30);
                    yield return Frames(1);
                }
                Save("lumen-scan-"+label);
                var glass=game.Tools.Screen;
                if(!glass.gameObject.activeInHierarchy || game.Tools.Reading!=name || scan.Name!=name)
                    throw new InvalidOperationException($"{label} got {game.Tools.Current} {scan.Name} {scan.Notice} {scan.Reason}");
                // Read glyphs on the actual glass, independently of the receiver's data.
                var uv=glass.GetComponent<MeshFilter>().sharedMesh.uv;
                var font=game.avionics.Typeface;
                string title="";
                for(int i=0;i<uv.Length && title.Length<heading.Length;i+=4)
                {
                    if(uv[i].x<0) continue;
                    char letter="ABCDEFGHIJKLMNOPQRSTUVWXYZ".FirstOrDefault(c=>font.GetCharacterInfo(c,out var g,64) && g.uvTopLeft==uv[i]);
                    if(letter==0) break;
                    title+=letter;
                }
                Debug.Log($"LOOK {label} on glass {title} {scan.Name} {scan.Detail}");
                if(title!=heading) failures.Add($"{label} displayed {title}, wanted {heading}");
            }
            int chosen=0;
            for(int i=0;i<family.Count;i++) if(family[i].Pose==KeeperPose.Rake) { chosen=i; break; }
            var worker=family[chosen];
            var right=Vector3.Cross(Vector3.up,worker.Forward).normalized;
            if(Vector3.Dot(right,game.Sun.Direction)<0) right=-right;
            var from=worker.Position+right*1.6f+worker.Forward*.6f+Vector3.up*1.4f;
            yield return Read("worker",from,worker.Position,"Hearthkeeper","FAUNA");
            yield return Read("vent",vent+new Vector3(1.65f,1.55f,-1.4f),vent,"Keeper hearth","HABITAT");
            yield return Read("fern",new Vector3(.15f,1.52f,5.88f),new Vector3(2.11f,1.43f,5.88f),"Atrium fern","FLORA");
            yield return Read("clear",vent+Vector3.up*2,vent+Vector3.up*5+Vector3.right,null,"FIELDID");
            if(failures.Count!=0) throw new InvalidOperationException(string.Join(", ",failures));
            game.Pack.Use(game,2);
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
