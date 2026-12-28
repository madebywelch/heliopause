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
