using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Same shelter, terrain and parked Swift as shot 0213.
        [LookView("shelter-spray")]
        static IEnumerator ShelterSpray(Vector3 spot,Vector3 light)
        {
            var profile=Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(profile);
            File.Copy(Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SOURCE"),"Tools/Tests/Look/0213.sav"),
                Path.Combine(profile,"Journey.sav"));
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",profile);
            typeof(Journey).GetField("store",Static).SetValue(null,null);
            Set(game,"TestFlight",false);
            if(Journey.Seed!=987735 || !Journey.Resume(game)) throw new InvalidOperationException("Cannot resume 0213");
            Helmet(false);
            game.enabled=true;
            yield return Frames(180);
            var room=game.Home.Of(game.Home.Ledger.Sites[0]);
            var door=room.Doors[0];
            var root=room.Root;
            var middle=root.TransformPoint(room.Middle);
            var sill=root.TransformPoint(door.Pose.MultiplyPoint3x4(Vector3.zero));
            var up=root.up;
            var inward=Vector3.ProjectOnPlane(middle-sill,up).normalized;
            var entry=sill+up;
            var centre=entry+inward*1.5f;
            var dust=game.weather.exhaust.Regolith;
            var launch=typeof(RegolithSpray).GetMethod("Throw",Instance);
            void Cross(string name,Vector3 a,Vector3 b,bool pass=false)
            {
                dust.Clear();
                dust.Advance(game,0);
                launch.Invoke(dust,new object[]{game.Rotation*a,game.Rotation*(b-a)*20,-100f,.01f,.85f});
                dust.Advance(game,.05f);
                if(dust.Count!=(pass?1:0)) throw new InvalidOperationException("Grain crossing "+name);
                Log($"grain {name} passed={pass}");
            }
            Cross("outside wall",centre+inward*2,centre);
            Cross("inside wall",centre,centre+inward*2);
            Cross("roof",centre+up*3,centre);
            Cross("floor",centre-up*2,centre);
            Cross("Swift hull",new(-3,1,0),new(0,1,0));
            Cross("Swift roof",new(0,4,0),new(0,1,0));
            Cross("Swift floor",new(0,1,0),new(0,-1,0));
            Cross("closed door",entry-inward,entry+inward);
            var left=door.Leaves[0];
            var right=door.Leaves[1];
            left.center+=Vector3.right*.51f;
            right.center-=Vector3.right*.51f;
            try { Cross("open door",entry-inward,entry+inward,true); }
            finally { left.center-=Vector3.right*.51f; right.center+=Vector3.right*.51f; }
            dust.Clear();
            if(!room.Shell.Raycast(new Ray(centre,-up),out var floor,2)) throw new InvalidOperationException("Missing floor");
            Footprints.Stamp(game,floor.point,inward,true,up,false);
            var boots=game.Feet.boots;
            var bank=typeof(Footfalls).GetMethod("Surface",Instance).Invoke(boots,new object[]{floor});
            if(dust.Count!=0 || bank!=typeof(Footfalls).GetField("cabin",Instance).GetValue(boots))
                throw new InvalidOperationException("A floor step must sound like the deck and leave no spray");
            Log($"shelter step deck, {dust.Count} grains");

            // Compare warmed frames with the same 2,600 grains. Keep the
            // renderer and the cost of making the test spray outside Advance.
            var painter=game.gameObject.AddComponent<CablePainter>();
            game.enabled=false;
            var wash=game.weather.exhaust;
            const float dt=1f/60;
            var times=new double[21];
            var submits=new double[times.Length];
            var watch=new System.Diagnostics.Stopwatch();
            for(int batch=0;batch<times.Length;batch++)
            {
                dust.Clear();
                for(int k=0;k<100;k++)
                {
                    var along=Quaternion.Euler(0,k*137.5f,0)*Vector3.forward;
                    dust.Kick(along*(5+k%41)+Vector3.up*3,along*12+Vector3.up*4,26,.2f);
                }
                dust.Advance(game,dt);
                dust.Submit(game,wash.transform);
                if(batch==0) yield return Frames(45);
                watch.Restart();
                for(int k=0;k<12;k++) dust.Advance(game,dt);
                watch.Stop();
                times[batch]=watch.Elapsed.TotalMilliseconds/12;
                watch.Restart();
                for(int k=0;k<12;k++) dust.Submit(game,wash.transform);
                watch.Stop();
                submits[batch]=watch.Elapsed.TotalMilliseconds/12;
            }
            Array.Sort(times);
            Array.Sort(submits);
            Log($"spray Advance median {times[10]:F4} ms, Submit {submits[10]:F4} ms main thread, {dust.Count} grains");
            dust.Clear();

            // Drive the four lift outlets in place so the saved pilot and ship
            // stay put for both views. The outlet axes still follow the rig.
            for(int frame=0;frame<100;frame++)
            {
                dust.Advance(game,dt);
                for(int jet=4;jet<EngineWash.OutletCount;jet++)
                {
                    wash.GetOutlet(jet,out var mouth,out var way,out _);
                    dust.Blow(game,mouth,way,1,dt);
                }
                dust.Submit(game,wash.transform);
            }
            Log($"shot 0213 lift wash {dust.Count} grains");
            if(dust.Count==0) throw new InvalidOperationException("No soil reached by Swift lift jets");
            var eye=new Vector3(9.056567f,1.322504f,.984057f);
            var look=new Quaternion(.1065402f,-.8899661f,.2204001f,.3847512f);
            yield return Still("shelter-spray",eye,eye+look*Vector3.forward,up,64);
            var across=Vector3.Cross(up,centre).normalized;
            yield return Still("shelter-spray-outside",centre*.55f+across*10+up*.85f,centre*.52f,up,62);
            dust.Clear();
            UnityEngine.Object.Destroy(painter);
            game.enabled=true;

            var home=HomeViews.Cabin(game);
            yield return Frames(240);
            var house=game.Home.Of(home);
            var wall=house.Standing.Find(b=>home.Parts.TryGetValue(b.Key,out var part) && part.Kind==HomeKind.Wall);
            if(wall.Half==Vector3.zero) throw new InvalidOperationException("No home wall");
            var at=house.Root.TransformPoint(wall.Centre);
            var normal=house.Root.rotation*wall.Turn*Vector3.forward;
            Cross("home wall",at-normal,at+normal);
            Cross("home reverse",at+normal,at-normal);
        }
    }
}
