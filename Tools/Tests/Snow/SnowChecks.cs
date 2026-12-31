#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // Snow in the air and what it leaves behind. Copied beside the runtime by
    // Look/render.sh. HELIOPAUSE_LOOK_VIEWS=snow-checks proves the rules, every
    // other snow- view takes pictures, and snow-all takes all of them.
    public static partial class SnowChecks
    {
        static Expedition game;
        static string only;
        static Func<int,IEnumerator> frames;
        static Action<string> save;

        static HashSet<string> requested;
        static bool matched;

        static bool Wanted(string label)
        {
            bool wanted=requested.Contains(label) ||
                requested.Contains("snow-all") &&
                label is not ("snow-checks" or "snow-coat" or "snow-road" or "snow-road-fast" or "snow-survey" or
                    "snow-belt" or "snow-front" or "snow-peak" or "snow-orbit" or "snow-cost" or "snow-edge") &&
                !label.StartsWith("snow-live") && !label.StartsWith("snow-visor") && !label.StartsWith("snow-sides");
            matched|=wanted;
            return wanted;
        }
        static double East => game.Latitude*OceanWorld.Radius;
        static double North => game.SurfaceAngle*OceanWorld.Radius;
        static Quaternion Level => Quaternion.Inverse(game.Rotation);
        static Snowfall Snow => game.weather.Snow;

        static void Require(bool condition,string label)
        {
            // Go on, so that one run shows everything that is wrong.
            if(condition) Debug.Log("LOOK snow PASS "+label);
            else Debug.LogError("LOOK snow FAIL "+label);
        }

        static void Log(FormattableString text) => Debug.Log("LOOK snow "+FormattableString.Invariant(text));

        public static IEnumerator Run(Expedition owner,string views,Func<int,IEnumerator> wait,Action<string> keep)
        {
            (game,only,frames,save)=(owner,views,wait,keep);
            requested=new HashSet<string>(views.Split(','));
            matched=false;
            game.GetComponent<CharacterController>().enabled=false;
            game.enabled=false;
            if(only=="snow-visor-gauge") { yield return Gauge(); yield break; }
            if(only=="snow-bank") { yield return Bank(); yield break; }
            if(only=="snow-race") { yield return FrontChange(); yield break; }
            if(Wanted("snow-checks")) yield return Checks();
            yield return Road();
            yield return Survey();
            yield return Films2();
            yield return Cost();
            if(Wanted("snow-coat")) yield return Coat();
            yield return Visors();
            yield return Hulls();
            yield return Films();
            yield return Pictures();
            if(!matched) Debug.LogError($"LOOK FAILED no snow view answers to '{views}' aboard {Fleet.Active}");
        }

        static IEnumerator FrontChange()
        {
            var panel=game.weather.DebugPanel;
            Front(WeatherPreset.Clear,1);
            OceanWorld.World=1;
            game.Local.ManualEntry(-58702/OceanWorld.Radius,20074.9/OceanWorld.Radius,216,Vector3.zero);
            yield return Run(3);
            Require(panel.Selected==WeatherPreset.Live,"crossing from Vesper to Ochre clears the local test front");

            var clear=new CrewWeather { World=0, Start=10, Preset=WeatherPreset.Clear, Direction=Vector2.up };
            var whiteout=new CrewWeather { World=3, Start=20, Preset=WeatherPreset.Squall, Direction=Vector2.right };
            var point=OceanWorld.PointOn(0,0,0);
            var normal=Squall.Falls(0,point,30);
            int version=WeatherDebug.Version;
            panel.Follow(clear);
            panel.Follow(clear);
            var forced=Squall.Falls(0,point,30);
            var held=WeatherDebug.On(0,9);
            Require(held!=null && WeatherDebug.On(0,8)==null && WeatherDebug.On(3,30)==null &&
                WeatherDebug.Version==version+1 && panel.Capture().Same(clear),"host front honours world, time and repeat delivery");
            // Pause between the two reads a snow cell makes and switch the host.
            float storm=0,cover=1,gust=0;
            var wind=Vector3.zero;
            float blend=held.Blend(point,ref storm);
            panel.Follow(whiteout);
            held.Apply(blend,ref cover,ref gust,ref wind);
            Require(WeatherDebug.On(0,30)==null && WeatherDebug.On(3,30)?.Selected==WeatherPreset.Squall,"only the new world receives the next front");
            panel.Clear();
            panel.Clear();
            Require(held.Selected==WeatherPreset.Clear && storm<.04f && cover<.09f && gust==0 &&
                WeatherDebug.Version==version+3,"in-flight sample keeps its pressure and cloud bank through replacement and clear");

            // A panel that is closing cannot clear a later owner's front.
            // Keep the clock fixed so this also checks storm cache invalidation.
            var retiring=new WeatherDebug();
            retiring.Follow(clear);
            var natural=OchreStorms.Tornado(0,30);
            var funnel=new CrewWeather { World=1, Start=30, Preset=WeatherPreset.Tornado, Direction=Vector2.right };
            panel.Follow(funnel);
            retiring.Clear();
            var first=OchreStorms.Tornado(0,30);
            funnel.East+=1000;
            panel.Follow(funnel);
            var moved=OchreStorms.Tornado(0,30);
            panel.Clear();
            var restored=OchreStorms.Tornado(0,30);
            Require(Math.Abs(moved.East-first.East-1000)<.001 && restored.East==natural.East,
                "only the current owner moves and releases the Ochre funnel");

            // Compare whole samples, including the interval between Blend and Apply.
            // A Vesper worker can only see the natural sky or the clear Vesper front.
            using(var ready=new System.Threading.ManualResetEventSlim())
            {
                var reads=System.Threading.Tasks.Task.Run(()=>
                {
                    ready.Set();
                    int mixed=0;
                    for(int i=0;i<8192;i++)
                    {
                        var fall=Squall.Falls(0,point,30);
                        if(!fall.Equals(normal) && !fall.Equals(forced)) mixed++;
                    }
                    return mixed;
                });
                if(!ready.Wait(5000)) throw new TimeoutException("Snow sampler did not start");
                for(int i=0;i<2048;i++)
                {
                    panel.Follow(clear);
                    panel.Follow(whiteout);
                    panel.Clear();
                }
                if(!reads.Wait(5000)) throw new TimeoutException("Snow sampler did not finish");
                Require(!normal.Equals(forced) && reads.Result==0,$"8192 concurrent samples, {reads.Result} mixed skies");
            }

            yield return Park(RimeSite());
            Front(WeatherPreset.Squall,12);
            yield return Run(40);
            for(int i=0;i<240 && !Snow.Ready;i++) yield return Run(1);
            Require(Snow.Ready && Snow.Air.Fall>.3f,$"Rime snow loaded after transfer, fall {Snow.Air.Fall:F2}");
            Require(panel.Set(game,WeatherPreset.Live) && panel.Capture().Preset==WeatherPreset.Live,"live weather restored");
        }

        // ---- standing somewhere ----

        static float Celsius(double east,double north) =>
            SnowReading.Temperature(OceanWorld.World,east,north,Mathf.Max(0,OceanWorld.Height(east,north)),0);

        // Seconds until the star stands this many degrees over a place, NaN if it never does.
        static double Hour(int world,double latitude,double longitude,float height,float degrees)
        {
            double best=double.NaN;
            float off=2;
            for(double t=0;t<SolarSystem.DayOf(world);t+=SolarSystem.DayOf(world)/3000)
            {
                var star=SolarSystem.Surface(world,latitude,longitude,height,BinarySystem.Time+t);
                float error=Mathf.Abs(Mathf.Asin(star.Direction.y)*Mathf.Rad2Deg-degrees);
                if((degrees<0 || star.Visibility>.99f) && error<off) (off,best)=(error,t);
            }
            return best;
        }

        // Rime averages about -48 C at sea level. Vesper frost sites are far milder.
        static LandingSite RimeSite(uint from=1,float? sun=null) => Site(3,-64,-8,from,sun);

        // Dry and fairly level ground whose air lies between two temperatures when the
        // star stands at sun degrees, or now without one. A session's own clearings lie
        // where herds live, and that is never in the cold.
        static LandingSite Site(int world,float low,float high,uint from=1,float? sun=null)
        {
            OceanWorld.World=world;
            var random=new System.Random((int)from);
            double reach=OceanWorld.RadiusOf(world);
            int Axis(double span) => (int)Math.Round((2*random.NextDouble()-1)*span*reach/OceanWorld.Spacing)*OceanWorld.Spacing;
            for(int tries=0;tries<400000;tries++)
            {
                int x=Axis(1.35), z=Axis(3);
                if(LandingSite.NearEdge(x) || LandingSite.NearEdge(z)) continue;
                float y=OceanWorld.Height(x,z);
                if(y is <4 or >600) continue;
                float mean=WorldClimate.Zone(world,x/reach,z/reach,y).Celsius;
                if(mean<low-25 || mean>high+25 || !LandingSite.Survey(world,x,z,y,out var site,out _)) continue;
                bool open=true;
                for(int k=0;k<16 && open;k++)
                {
                    float a=k*Mathf.PI/4, far=k<8 ? 24 : 60, h=OceanWorld.Height(x+far*Mathf.Sin(a),z+far*Mathf.Cos(a));
                    open=h>2 && Mathf.Abs(h-y)<.09f*far;
                }
                if(!open) continue;
                double wait=sun is { } degrees ? Hour(world,site.Latitude,site.Longitude,y,degrees) : 0;
                if(double.IsNaN(wait)) continue;
                float c=SnowReading.Temperature(world,x,z,y,0,BinarySystem.Time+wait);
                if(c<low || c>high) continue;
                // The ship keeps rock and stems out from under her here as at any clearing.
                typeof(LandingSite).GetMethod("Reserve",Shared).Invoke(null,new object[]{null});
                typeof(LandingSite).GetProperty("Current").GetSetMethod(true).Invoke(null,new object[]{site});
                Log($"site {x},{z} on {OceanWorld.Name(world)} at {c:F1} C, mean {mean:F1} C, deck {site.Deck:F1} m, try {tries}");
                return site;
            }
            throw new InvalidOperationException($"No level ground between {low} and {high} C");
        }
        const System.Reflection.BindingFlags Shared=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic;

        static IEnumerator Park(LandingSite site)
        {
            game.weather.DebugPanel.Clear();
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            game.enabled=true;
            yield return frames(30);
            game.enabled=false;
            yield return Run(30);
        }

        static IEnumerator Sun(float degrees)
        {
            double best=Hour(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,degrees);
            if(double.IsNaN(best)) throw new InvalidOperationException($"The star never stands at {degrees} degrees here");
            BinarySystem.Reset(BinarySystem.Time+best);
            yield return Run(20);
        }

        static IEnumerator Run(int count,float dt=1f/60)
        {
            for(int i=0;i<count;i++) { game.weather.Simulate(game,dt); yield return frames(1); }
        }

        // A front that has stood here for some minutes already.
        static void Front(WeatherPreset kind,float minutes)
        {
            var air=game.weather.Airflow;
            air.Seek(Mathf.Max(air.Seconds,60*minutes+10),game.Local.Position.y,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            game.weather.DebugPanel.Follow(new CrewWeather { World=OceanWorld.World, Preset=kind, Start=air.Seconds-60*minutes,
                East=East, North=North, Direction=Vector2.up });
        }

        // The ship gathers what falls in some minutes, a second at a time.
        static void Gather(float minutes)
        {
            for(int i=0;i<60*minutes;i++) Snow.Sense(game,game.weather.Airflow,game.weather.Airflow,Vector3.zero,game.Local.Position.y,1);
        }

        static Vector3 On(float x,float z,float up=0)
        {
            var top=Level*Vector3.up;
            var hits=Physics.RaycastAll(Level*new Vector3(x,60,z),-top,140,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float nearest=float.PositiveInfinity;
            var at=Vector3.zero;
            foreach(var hit in hits) if(GroundBed.Terrain(hit.collider) && hit.distance<nearest) (nearest,at)=(hit.distance,hit.point);
            if(!float.IsFinite(nearest)) throw new InvalidOperationException($"No ground at {x},{z}");
            return at+top*up;
        }

        static IEnumerator Shot(string label,Vector3 eye,Vector3 target,float fov,int settle=100)
        {
            if(!Wanted(label)) yield break;
            // Outdoors the air belongs to someone who stands there.
            bool indoors=label is "snow-cabin" or "snow-salon" or "snow-hold" or "snow-night-helm";
            if(label!="snow-suit")
            {
                game.suit.gameObject.SetActive(false);
                game.transform.position=indoors ? new Vector3(0,.05f,3) : eye-Level*Vector3.up*1.65f;
            }
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Level*Vector3.up));
            game.eyes.fieldOfView=fov;
            yield return Run(settle);
            while(UnityEditor.ShaderUtil.anythingCompiling) yield return Run(1);
            yield return Run(8);
            save(label);
            var air=game.weather.Airflow;
            Log($"{label} fall {Snow.Air.Fall:F2} at {Snow.Air.Celsius:F1} C frozen {Snow.Air.Frozen:F2} rain {air.Rain:F2} cover {air.Coverage:F2} lying {Snow.Lying:F2} hull {Snow.Hull:F2} wind {air.SurfaceWind.magnitude:F1} sees {air.Visibility:F0} m, veil {Snow.Veil:F4}, sun {SolarSystem.Observe(game).Direction.y:F2}");
        }

        // ---- what the owner saw ----

        // His ship at the place, the hour and the angle of his fourth and fifth
        // pictures, with and without each thing that could make it pale.
        static IEnumerator Coat()
        {
            foreach(var (name,latitude,longitude,epoch,altitude,eye,attitude,look,clock) in new[]{
                ("4",.6045972325336366,1.5646359624007833,419.4151,46.84676,new Vector3(-9.281571f,-.4121557f,30.554047f),
                    new Quaternion(.02189075f,-.1069126f,-.00526765f,.9940135f),new Quaternion(.01652236f,-.98883587f,-.01984593f,-.14675407f),67012.414f),
                ("5",.6045052005859775,1.564805560582675,451.1830867,80.5442,new Vector3(-6.541263f,-.62455916f,-31.282145f),
                    new Quaternion(-.02569254f,-.1071030f,-.0073959f,.9938883f),new Quaternion(-.02525717f,.10285202f,.00261245f,.9943725f),67044.18f)})
            {
                OceanWorld.World=3;
                game.weather.DebugPanel.Clear();
                BinarySystem.Reset(epoch);
                game.Local.ManualEntry(latitude,longitude,altitude,Vector3.zero);
                game.StopTurn(attitude);
                game.weather.Airflow.Seek(clock,(float)altitude,OceanWorld.Point(latitude,longitude));
                game.enabled=true;
                yield return frames(3);
                game.enabled=false;
                game.Local.ManualEntry(latitude,longitude,altitude,Vector3.zero);
                game.StopTurn(attitude);
                BinarySystem.Reset(epoch);
                game.weather.Airflow.Seek(clock,(float)altitude,OceanWorld.Point(latitude,longitude));
                double east=latitude*OceanWorld.Radius,north=longitude*OceanWorld.Radius;
                float ground=Mathf.Max(0,OceanWorld.Height(east,north));
                var place=Habitat.Sample(east,north,ground,Vector3.up);
                int cloudy=0;
                float mean=0;
                for(int i=0;i<400;i++)
                {
                    float c=game.weather.Airflow.Front((east+500*(i%20-9.5))/OceanWorld.Radius,(north+500*(i/20-9.5))/OceanWorld.Radius).Coverage;
                    mean+=c/400;
                    if(c>.1f) cloudy++;
                }
                var over=SnowReading.At(3,east,north,ground,(float)altitude,game.weather.Airflow.Seconds);
                Log($"coat {name} cloud over {cloudy/4f:F0} % of the sky within 5 km, {mean:F2} on average, flurry {over.Flurry:F3}, wind {game.weather.Airflow.SurfaceWind:F1}, base {game.weather.Airflow.CloudBase:F0}");
                var ice=new IceLoad();
                float dew=Mathf.InverseLerp(.27f,.72f,place.Moisture)*(1-Mathf.InverseLerp(0,600,(float)altitude-ground));
                for(int i=0;i<120;i++) ice.Advance(1,place.Zone.Frost,dew*.8f,game.weather.Airflow.Density,0,.2f);
                Log($"coat {name} ground {ground:F1} m, {Celsius(east,north):F1} C, frost zone {place.Zone.Frost:F2}, moisture {place.Moisture:F2}, dew {dew:F2}, two minutes of hoarfrost cover {ice.Hull:F2} of the hull");
                foreach(var (way,load) in new[]{("bare",new IceLoad()),("frost",ice),("scorched",new IceLoad())})
                {
                    if(way=="scorched") Scorch();
                    game.damage.Ice=load;
                    game.eyes.transform.SetPositionAndRotation(eye,look);
                    game.eyes.fieldOfView=52;
                    for(int i=0;i<90;i++) { game.weather.Simulate(game,1f/600); HullFrost.Show(load,default,default,0); yield return frames(1); }
                    save($"snow-coat-{name}-{way}");
                    Log($"coat {name} {way} fall {Snow.Air.Fall:F2} lying {Snow.Lying:F2} hull {Snow.Hull:F2}");
                }
            }
        }

        // The film that entry heat bakes on, as after a steep dive nose first.
        static void Scorch()
        {
            var heat=UnityEngine.Object.FindAnyObjectByType<EntryHeat>();
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            var type=typeof(EntryHeat);
            if(!(Mesh)type.GetField("envelope",hidden).GetValue(heat)) type.GetMethod("Initialize",hidden).Invoke(heat,null);
            type.GetField("positive",hidden).SetValue(heat,new Vector3(.05f,.05f,.62f));
            type.GetField("negative",hidden).SetValue(heat,new Vector3(.05f,.42f,0));
            type.GetField("sweep",hidden).SetValue(heat,.6f);
        }

        // ---- the rules ----

        static IEnumerator Checks()
        {
            OceanWorld.World=3;
            var random=new System.Random(4);
            // Two players arrive at different times, one on a slow machine.
            float widest=0, apart=0, whole=0, sum=0;
            for(int i=0;i<12;i++)
            {
                double x=(random.NextDouble()-.5)*2e6, z=(random.NextDouble()-.5)*4e6, t=20000+random.NextDouble()*50000;
                double r=OceanWorld.RadiusOf(3), until=Math.Floor(t/120)*120;
                var sky=new SnowField.Sky{World=3,Path=WorldClimate.Way(3,until),Peak=WorldClimate.Peak(3),Old=.5f};
                SnowField.Cell Cell(double a,double b) => new(sky,b/r,a/r);
                // One has watched it for two hours, one has just come.
                var early=Cell(x,z).Since(until-7200,120);
                for(double s=until-7200;s<until-1;s+=120) early=Cell(x,z).Pass(early,s+60,120);
                var late=Cell(x,z).Since(until,120);
                var beside=Cell(x+40,z-30).Since(until,120);
                widest=Mathf.Max(widest,Mathf.Abs(early.Depth.y-late.Depth.y));
                apart=Mathf.Max(apart,Mathf.Abs(late.Depth.y-beside.Depth.y));
                whole=Mathf.Max(whole,late.Depth.y);
                sum+=late.Depth.y/12;
                var one=SnowReading.At(3,x,z,5,6,(float)t);
                var two=SnowReading.At(3,x,z,5,6,(float)t);
                if(one.Fall!=two.Fall || one.Celsius!=two.Celsius) throw new InvalidOperationException("One place has two skies");
            }
            Require(whole>.05f && widest<.1f && apart<.1f,FormattableString.Invariant($"two players find the same snow within {widest:F3}, and {apart:F3} between places 50 m apart, in covers of {sum:F2} on average and {whole:F2} at most"));

            SnowLoad slow=default,fast=default;
            for(int i=0;i<30*240;i++) slow.Advance(1f/30,.6f,9,-6,0);
            for(int i=0;i<144*240;i++) fast.Advance(1f/144,.6f,9,-6,0);
            Require(Mathf.Abs(slow.Depth-fast.Depth)<.004f && slow.Depth is >.15f and <.5f,FormattableString.Invariant($"four minutes leave {slow.Depth:F3} at 30 and {fast.Depth:F3} at 144 frames a second"));
            float before=fast.Depth;
            for(int i=0;i<20*60;i++) fast.Advance(1f/60,0,60,-6,0);
            for(int i=0;i<20*60;i++) slow.Advance(1f/60,0,0,18,.1f);
            Require(fast.Depth<.02f && slow.Depth<.35f*before,FormattableString.Invariant($"flight at 60 m/s blows it off ({fast.Depth:F3}) and a warm hold melts it ({slow.Depth:F3})"));
            var hot=new SnowLoad{Depth=1};
            for(int i=0;i<10*60;i++) hot.Advance(1f/60,1,0,-6,.6f);
            Require(hot.Depth<.15f,"running drives stay bare in a blizzard");

            // Warm places never see a flake, cold ones never a drop.
            int warm=0,cold=0,mixed=0,snowing=0;
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                OceanWorld.World=world;
                for(int i=0;i<500;i++)
                {
                    double x=(random.NextDouble()-.5)*3e6, z=(random.NextDouble()-.5)*9e6;
                    float ground=Mathf.Max(0,OceanWorld.Height(x,z)), t=(float)(random.NextDouble()*80000);
                    var air=SnowReading.At(world,x,z,ground,ground+2,t);
                    if(air.Celsius>3) { warm++; if(air.Fall>0 || air.Frozen>0) throw new InvalidOperationException($"Snow at {air.Celsius} C"); }
                    else if(air.Celsius<0) { cold++; if(air.Frozen<1) throw new InvalidOperationException($"Rain at {air.Celsius} C"); if(air.Fall>.01f) snowing++; }
                    else mixed++;
                    if(!(air.Fall is >=0 and <=1)) throw new InvalidOperationException("Fall out of range");
                }
            }
            Require(warm>300 && cold>300 && snowing>60,$"no snow in {warm} warm places, no rain in {cold} cold ones, {snowing} of those with snow in the air, {mixed} between");

            yield return Park(RimeSite());
            Front(WeatherPreset.Squall,12);
            yield return Run(40);
            Gather(4);
            yield return Run(60);
            Require(Snow.Air.Fall>.3f && game.weather.Airflow.Rain==0 && Snow.Lying>.4f && Snow.Hull>.1f,
                FormattableString.Invariant($"a squall at {Snow.Air.Celsius:F1} C snows {Snow.Air.Fall:F2}, {Snow.Lying:F2} on the ground, {Snow.Hull:F2} on the hull"));
            yield return Rooms();
            yield return Quiet();
        }

        // Every place in every room, against pictures taken for winds all round.
        static IEnumerator Rooms()
        {
            var contact=game.weather.Contact;
            var rooms=(List<Bounds>)typeof(RainContact).GetField("rooms",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(contact);
            var brush=contact.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            var down=Level*Vector3.down;
            contact.Sync();
            using var picture=new RainShelter(brush,"_SnowCheck","_SnowToCheck");
            int places=0,open=0;
            for(int turn=-1;turn<16;turn++)
            {
                var way=turn<0 ? down : (Level*new Vector3(Mathf.Sin(turn*Mathf.PI/8),0,Mathf.Cos(turn*Mathf.PI/8))*.835f+down*.55f).normalized;
                picture.Draw(way,contact.Catchment);
                Count(rooms,"_SnowCheck","_SnowToCheck",ref places,ref open);
            }
            Require(places>20000 && open==0,$"no flake reaches any of {places} places in {rooms.Count} sealed rooms from 17 directions");
            if(Fleet.Active!=ShipType.Dray) yield break;

            // Lower the ramp and let the wind blow in over it.
            var ramp=game.ObservedRamp;
            ramp.Pose(1,ramp.SlopeDegrees);
            yield return Run(5);
            contact.Sync();
            var hold=contact.Hold;
            var room=new Bounds(hold.center,hold.size);
            var inner=room;
            room.min+=Vector3.forward*(3.6f*ramp.Aperture);
            picture.Trim=(hold,room);
            picture.Draw((Level*Vector3.forward*.835f+down*.55f).normalized,contact.Catchment);
            places=open=0;
            var mouth=new Bounds(inner.min+new Vector3(inner.size.x*.5f,inner.size.y*.5f,1.2f),new Vector3(3,2,2));
            Count(new List<Bounds>{mouth},"_SnowCheck","_SnowToCheck",ref places,ref open);
            int inside=0,deep=0;
            Count(rooms.FindAll(r=>r.center!=hold.center),"_SnowCheck","_SnowToCheck",ref inside,ref deep);
            Require(ramp.Aperture>.9f && open>0 && deep==0,$"with the ramp down {open} of {places} places at the mouth of the hold are open, {deep} of {inside} in the cabin");
            ramp.Pose(0,ramp.SlopeDegrees);
        }

        // The same test that Snowfall.shader makes for each flake.
        static void Count(List<Bounds> rooms,string name,string frame,ref int places,ref int open)
        {
            var picture=(RenderTexture)Shader.GetGlobalTexture(name);
            var view=Shader.GetGlobalMatrix(frame);
            var read=AsyncGPUReadback.Request(picture,0,TextureFormat.RFloat);
            read.WaitForCompletion();
            var texels=read.GetData<float>();
            foreach(var room in rooms)
            {
                var span=room.extents-Vector3.one*.06f;
                for(float x=-span.x;x<=span.x;x+=.17f)
                for(float y=-span.y;y<=span.y;y+=.23f)
                for(float z=-span.z;z<=span.z;z+=.17f)
                {
                    var q=view.MultiplyPoint3x4(room.center+new Vector3(x,y,z));
                    places++;
                    if(Mathf.Abs(q.x-.5f)>=.5f || Mathf.Abs(q.y-.5f)>=.5f) { open++; continue; }
                    int left=Mathf.FloorToInt(q.x*picture.width-.5f);
                    int top=Mathf.FloorToInt(q.y*picture.height-.5f);
                    float Depth(int u,int v) => texels[Mathf.Clamp(v,0,picture.height-1)*picture.width+Mathf.Clamp(u,0,picture.width-1)];
                    if(q.z<Depth(left,top) && q.z<Depth(left+1,top) && q.z<Depth(left,top+1) && q.z<Depth(left+1,top+1)) open++;
                }
            }
        }

        // Script time and garbage of a blizzard against the same frame in clear air.
        static IEnumerator Quiet()
        {
            var air=game.weather.Airflow;
            var inverse=Level;
            void Frame()
            {
                Snow.Sense(game,air,air,Vector3.zero,game.Local.Position.y,1f/60);
                Snow.Render(game,air,game.weather.Contact,inverse,Vector3.zero,game.Local.Position.y+2,1f/60);
            }
            for(int i=0;i<60;i++) { Frame(); yield return frames(1); }
            long bytes=0,ticks=0,most=0;
            const int n=600;
            for(int i=0;i<n;i++)
            {
                long held=GC.GetAllocatedBytesForCurrentThread(), start=Stopwatch.GetTimestamp();
                Frame();
                long spent=Stopwatch.GetTimestamp()-start;
                bytes+=GC.GetAllocatedBytesForCurrentThread()-held;
                ticks+=spent;
                most=Math.Max(most,spent);
                yield return frames(1);
            }
            double ms=1000.0/Stopwatch.Frequency;
            Log($"a blizzard takes {ticks*ms/n:F3} ms of script a frame, {most*ms:F3} at worst, {bytes} bytes in {n} frames");
            Require(bytes==0,"a blizzard allocates nothing");
            Require(ticks*ms/n<.5,"a blizzard stays within half a millisecond of script");
        }

        // ---- pictures ----

        static IEnumerator Pictures()
        {
            bool any=false;
            foreach(string label in only.Split(',')) any|=label is "snow-all" or not ("snow-checks" or "snow-coat" or "snow-road" or "snow-road-fast" or "snow-survey" or "snow-belt" or "snow-front" or "snow-peak" or "snow-orbit" or "snow-cost" or "snow-edge") && !label.StartsWith("snow-live") && !label.StartsWith("snow-visor") && !label.StartsWith("snow-sides");
            if(!any) yield break;
            var cold=RimeSite(2,26);
            yield return Park(cold);
            yield return Sun(26);
            var light=game.Rotation*-RenderSettings.sun.transform.forward;
            var sunward=new Vector2(light.x,light.z).normalized;
            float lit=light.x>0 ? 1 : -1;

            // Light snow out of broken cloud, the owner's sky.
            game.weather.DebugPanel.Clear();
            var best=(fall:0f,at:0f);
            for(int i=0;i<900 && best.fall<.15f;i++)
            {
                float t=20000+i*61;
                var air=SnowReading.At(3,East,North,OceanWorld.Height(East,North),4,t);
                var front=game.weather.Airflow.FrontOn(3,game.Latitude,game.SurfaceAngle,t-game.weather.Airflow.Seconds);
                if(front.Rain<.02f && front.Coverage<.55f && air.Fall>best.fall) best=(air.Fall,t);
            }
            game.weather.Airflow.Seek(best.at,game.Local.Position.y,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            yield return Run(60);
            Gather(3);
            // The clouds are relit piece by piece after a jump of the clock.
            yield return Shot("snow-fair",On(lit*15,16,1.7f),new Vector3(0,1.2f,0),56,400);
            yield return Shot("snow-fair-ground",On(lit*22,4,1.7f),On(lit*34,16,.2f),60);

            Front(WeatherPreset.Rain,14);
            yield return Run(90);
            Gather(5);
            yield return Shot("snow-steady",On(lit*14,13,1.7f),new Vector3(0,1.4f,0),56);
            yield return Shot("snow-steady-near",On(lit*7.5f,7,1.9f),new Vector3(lit*2.5f,2.1f,0),52);
            yield return Shot("snow-roof",new Vector3(lit*7,7.5f,11),new Vector3(0,2.6f,-1),52);
            yield return Shot("snow-cabin",new Vector3(0,1.62f,6.2f),new Vector3(.6f,1.35f,14),70);
            yield return Shot("snow-salon",new Vector3(0,1.62f,6.2f),new Vector3(.35f,1.05f,-1),62);
            if(Wanted("snow-suit") || Wanted("snow-prints"))
            {
                var stand=On(lit*13,6);
                game.transform.position=stand+Level*Vector3.up*.05f;
                Physics.SyncTransforms();
                var side=new Vector2(sunward.y,-sunward.x);
                for(int i=0;i<16;i++)
                    Footprints.Stamp(game,On(lit*13+sunward.x*(.72f*i-9)+side.x*(i%2==0?-.11f:.11f),6+sunward.y*(.72f*i-9)+side.y*(i%2==0?-.11f:.11f)),
                        Level*new Vector3(sunward.x,0,sunward.y),i%2==0,Level*Vector3.up,true);
                yield return Run(30);
                Gather(2);
                game.suit.gameObject.SetActive(true);
                game.enabled=true;
                yield return frames(4);
                game.enabled=false;
                typeof(Footing).GetMethod("ShowHelmet",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public).Invoke(game.Feet,new object[]{true});
                var chest=game.transform.position+Vector3.up*1.25f;
                var ahead=game.transform.forward;
                Log($"suit carries {Snow.Suit:F2}");
                yield return Shot("snow-suit",chest+ahead*1.7f+game.transform.right*.8f+Vector3.up*.45f,chest+Vector3.up*.1f,44);
                yield return Shot("snow-prints",On(lit*13-sunward.x*3,6-sunward.y*3,1.6f),On(lit*13-sunward.x*7,6-sunward.y*7),52);
            }
            if(Fleet.Active==ShipType.Dray && (Wanted("snow-trike") || Wanted("snow-ramp") || Wanted("snow-hold")))
            {
                var ramp=game.ObservedRamp;
                ramp.Pose(1,ramp.SlopeDegrees);
                yield return Shot("snow-ramp",On(3.6f,-21,1.8f),new Vector3(0,1.1f,-8),52);
                yield return Shot("snow-hold",new Vector3(.4f,1.6f,-1.6f),new Vector3(0,1.0f,-10),66);
                var root=game.Trike.Root;
                root.SetPositionAndRotation(On(lit*12,-6),Quaternion.Euler(0,40,0));
                var coat=new SnowCoat(root,true);
                for(int i=0;i<300;i++) coat.Tick(game,false,0,1);
                yield return Shot("snow-trike",root.position+Level*new Vector3(lit*2.4f,1.5f,2.6f),root.position+Vector3.up*.6f,46);
                ramp.Pose(0,ramp.SlopeDegrees);
            }

            Front(WeatherPreset.Squall,14);
            yield return Run(90);
            yield return Shot("snow-blizzard",On(lit*14,13,1.7f),new Vector3(0,1.4f,0),56);
            yield return Shot("snow-drift",On(lit*20,10,1.2f),On(lit*38,26,.2f),58);

            Front(WeatherPreset.Rain,14);
            yield return Sun(4.5f);
            light=game.Rotation*-RenderSettings.sun.transform.forward;
            sunward=new Vector2(light.x,light.z).normalized;
            // The cloud above keeps most of a low sun out, so take the lighter sky.
            game.weather.DebugPanel.Clear();
            game.weather.Airflow.Seek(best.at,game.Local.Position.y,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            yield return Run(60);
            var from=-sunward*19;
            yield return Shot("snow-lowsun",On(from.x+sunward.y*6,from.y-sunward.x*6,1.7f),new Vector3(0,2.2f,0),56,400);

            yield return Sun(-24);
            Front(WeatherPreset.Rain,14);
            if(!game.systems.IsOn("Landing")) game.systems.Toggle("Landing");
            yield return Run(60);
            yield return Shot("snow-night",On(5,23,1.7f),new Vector3(0,.8f,6),58);
            yield return Shot("snow-night-helm",new Vector3(0,1.55f,9.2f),new Vector3(0,.6f,24),62);

            if(Wanted("snow-sleet"))
            {
                yield return Park(Site(0,.9f,1.9f));
                yield return Sun(30);
                Front(WeatherPreset.Rain,14);
                yield return Run(90);
                yield return Shot("snow-sleet",On(14,13,1.7f),new Vector3(0,1.4f,0),56);
            }
            if(Wanted("snow-heath"))
            {
                yield return Park(Site(0,-6,-1));
                yield return Sun(30);
                Front(WeatherPreset.Rain,16);
                yield return Run(120);
                yield return Shot("snow-heath",On(16,14,1.7f),new Vector3(0,1.2f,0),58);
                yield return Shot("snow-heath-land",On(18,10,1.7f),On(40,34,1),60);
                yield return Shot("snow-heath-high",new Vector3(30,34,30),new Vector3(-60,0,-60),58);
            }
        }
    }
}
#endif
