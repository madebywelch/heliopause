using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using static Heliopause.PocketbillFood;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Seek the real flock at three visits. Keep the same daylight for
        // the close-ups, even when seeking into Hard for the last shot.
        [LookView("pocketbill-wild")]
        static IEnumerator PocketbillWild(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            Helmet(false);
            HideShip(true);
            game.enabled=false;
            const int x=-545,z=105;
            double east=x*32+16,north=z*32+16;
            game.StopTurn(Quaternion.identity);
            game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,OceanWorld.Height(east,north)+6,Vector3.zero);
            var plants=game.weather.GetComponent<FloraField>();
            int year=(int)LifeClock.Year(0,0)+1;
            double noon=LifeClock.At(0,year+.69);
            for(int i=0;i<100;i++)
            {
                BinarySystem.Reset(noon+i*SolarSystem.DayOf(0)/100);
                if(SolarSystem.Observe(game).Direction.y>.55f) break;
            }
            double daylight=LifeClock.Now;
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            game.eyes.transform.position=Place(east,north,OceanWorld.Height(east,north)+1);
            using var field=new FaunaField(game);
            for(int i=0;i<200;i++)
            {
                game.weather.Simulate(game,1f/60);
                LifeAtlas.Tick(east,north,5);
                plants.Refresh(false);
                yield return Frames(1);
            }
            plants.Refresh(true);
            var crop=Crop(plants,x,z,year);
            if(crop==null || Birds(crop)==0 || crop.buried.Count==0)
                throw new InvalidOperationException($"No funded flock and stores at {x},{z} on Vesper {ReliefMap.Revision}");
            Debug.Log($"LOOK wild flock {Birds(crop)} birds, {crop.buried.Count} stores, sun {SolarSystem.Observe(game).Direction}");
            FaunaContact AtTime(double time,Vector3 target)
            {
                BinarySystem.Reset(time);
                field.Tick(0);
                BinarySystem.Reset(daylight);
                return field.PocketbillEyes.OrderBy(a=>(a.Position-target).sqrMagnitude).FirstOrDefault();
            }
            // Choose a cache with open ground at both ends and an undelayed recovery.
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"pocketbill-wild.txt"));
            foreach(var cache in crop.buried.Where(c=>double.IsFinite(c.recovered)))
            {
                FloraField.NutPoint(cache.final,out double e,out double n);
                FloraField.NutPoint(cache.trip.source,out double sx,out double sz);
                if(!OceanWorld.TryFloor(e,n,out float y) || !OceanWorld.TryFloor(sx,sz,out float sy)) continue;
                var hole=Place(e,n,y);
                var root=Place(sx,sz,sy);
                game.eyes.transform.position=hole+Vector3.up;
                double bury=cache.trip.when+PocketbillFood.Crossing(Distance(cache.trip.source,cache.final));
                var dig=AtTime(bury+.2,hole);
                var winter=AtTime(cache.recovered-.2,hole);
                if(dig.Act!=FaunaAct.Dig || !dig.Nut || winter.Id!=dig.Id || !winter.Nut ||
                    winter.Act!=FaunaAct.Dig || (dig.Position-hole).magnitude>.05f) continue;
                var meal=crop.eaten.First(t=>t.source==cache.trip.source);
                game.eyes.transform.position=root+Vector3.up;
                var stone=AtTime(meal.when+.55,root);
                var split=AtTime(meal.when+Split+.01,root);
                if(!stone.Nut || split.Nut || split.Act!=FaunaAct.Tamp ||
                    FeedingStone.Husks(crop,meal.source,meal.when+Split)!=1) continue;
                var hunt=new LifeEvent{Kind=LifeEventKind.Hunt,East=e,North=n,Start=bury,Length=5};
                if(!PocketbillFood.Shelter(hunt,bury,e,n) || PocketbillFood.Shelter(hunt,bury+5,e,n) || PocketbillFood.Shelter(hunt,bury,e+41,n))
                    throw new InvalidOperationException("Pocketbill hunt shelter");
                Debug.Log($"LOOK {meal.source} split {meal.when+Split:R}, cache {cache.final} dig {bury:R}, Hard {cache.recovered:R}");
                game.eyes.fieldOfView=26;
                foreach(int angle in new[]{1,-1})
                foreach(var (start,frames,focus,bird) in new[]{
                    (meal.when-.5,60,stone.Position,stone),(bury-1,165,hole,dig),(cache.recovered-1.75,75,hole,winter)})
                {
                    var side=Vector3.Cross(Vector3.up,bird.Forward).normalized;
                    if(Vector3.Dot(side,SolarSystem.Observe(game).Direction)<0) side=-side;
                    var offset=(angle*side+.4f*bird.Forward).normalized*.60f+Vector3.up*(angle==1?.28f:.46f);
                    for(int i=-24;i<frames;i++)
                    {
                        double time=start+Math.Max(i,0)/30d;
                        var a=AtTime(time,focus);
                        var target=focus+Vector3.up*.056f+Vector3.ClampMagnitude(a.Position-focus,.68f)*.84f;
                        var eye=target+offset;
                        game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                        game.weather.Simulate(game,1f/30);
                        yield return Frames(1);
                        if(i<0) continue;
                        Grab(image);
                        var frame=image.EncodeToJPG(93);
                        film.Write(frame,0,frame.Length);
                    }
                }
                game.eyes.transform.position=root+Vector3.up;
                var leaving=AtTime(meal.when+.32,root);
                field.ApproachBill(leaving);
                var alarm=AtTime(meal.when+.35,root);
                // Keep each step below the .25 s seek threshold or playback
                // resets the alarm as if we had just arrived.
                AtTime(meal.when+.5,root);
                var escape=AtTime(meal.when+.65,root);
                Debug.Log($"LOOK alert {alarm.Alarm}, escape {escape.Speed}, carrying {escape.Nut}");
                if(alarm.Alarm!=1 || escape.Speed<=0 || escape.Nut)
                    throw new InvalidOperationException("Pocketbill must abandon the nut and flee");
                UnityEngine.Object.Destroy(image);
                game.enabled=true;
                yield break;
            }
            throw new InvalidOperationException("No open Pocketbill store");
        }
    }
}
