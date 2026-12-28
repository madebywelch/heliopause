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

        // A naturally seeded bank. Shoot across the mat at ankle height in daylight.
        [LookView("lumen-moss")]
        static IEnumerator LumenMoss(Vector3 spot,Vector3 light) => LumenBank(false);
        [LookView("lumen-frost")]
        static IEnumerator LumenFrost(Vector3 spot,Vector3 light) => LumenBank(true);
        [LookView("lumen-swale")]
        static IEnumerator LumenSwale(Vector3 spot,Vector3 light) => LumenBank(false,true);
        static IEnumerator LumenBank(bool frozen,bool wet=false)
        {
            string label=frozen?"lumen-frost":wet?"lumen-swale":"lumen-moss";
            OceanWorld.World=2;
            if(!OceanWorld.HasLife(2) || OceanWorld.HasFauna(2))
                throw new InvalidOperationException("Lumen should carry moss alone.");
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
            if(game.Fauna.Count!=0 || game.Fauna.Rendered!=0 || game.Fauna.Colonies.Count!=0 || game.Marine?.Count>0)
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
            if(plants.Count(0)+plants.Count(1)+plants.Count(2)+plants.Count(4)!=0 || plants.Count(3)==0)
                throw new InvalidOperationException("Lumen should draw only the moss layer.");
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
    }
}
