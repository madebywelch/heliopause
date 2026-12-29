#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // Snow while the game runs and somebody plays it with real keys. Each series
    // has neighbouring frames, for the motion, and later ones, for what changes.
    public static partial class SnowChecks
    {
        const System.Reflection.BindingFlags Hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic;

        static void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(keys));
            InputSystem.Update();
        }

        static IEnumerator Tap(Key key)
        {
            Press(key);
            yield return frames(1);
            Press();
            yield return frames(1);
        }

        static void Face(float yaw,float pitch)
        {
            typeof(Expedition).GetField("yaw",Hidden).SetValue(game,yaw);
            typeof(Expedition).GetField("pitch",Hidden).SetValue(game,pitch);
        }

        static void Stand(Vector3 feet,float yaw,float pitch)
        {
            var body=game.GetComponent<CharacterController>();
            body.enabled=false;
            game.transform.position=feet;
            Face(yaw,pitch);
            game.Feet.Reset();
            Physics.SyncTransforms();
            body.enabled=true;
        }

        static void Sit() => typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(game,new object[]{Expedition.Station.Helm});

        static void Tell(string label)
        {
            var air=game.weather.Airflow;
            Log($"{label} fall {Snow.Air.Fall:F2} at {Snow.Air.Celsius:F1} C lying {Snow.Lying:F2} hull {Snow.Hull:F2} suit {Snow.Suit:F2} wind {air.SurfaceWind.magnitude:F1} sees {air.Visibility:F0} m veil {Snow.Veil:F4} speed {game.Local.Velocity.magnitude:F0} height {game.Local.Position.y:F0} outside {game.Outside} exterior {game.Exterior}");
        }

        // Three frames in a row, then one every half second.
        static IEnumerator Reel(string label,float warm=1,int later=2,Action each=null)
        {
            int shot=0, start=Mathf.RoundToInt(60*warm);
            for(int i=0;i<=start+2+30*later;i++)
            {
                each?.Invoke();
                yield return frames(1);
                int k=i-start;
                if(k is 0 or 1 or 2 || k>2 && (k-2)%30==0) save($"{label}-{shot++}");
            }
            Tell(label);
        }

        static void Fair()
        {
            game.weather.DebugPanel.Clear();
            var best=(fall:0f,at:0f);
            for(int i=0;i<900 && best.fall<.12f;i++)
            {
                float t=20000+i*61;
                var air=SnowReading.At(3,East,North,OceanWorld.Height(East,North),4,t);
                var front=game.weather.Airflow.FrontOn(3,game.Latitude,game.SurfaceAngle,t-game.weather.Airflow.Seconds);
                if(front.Rain<.02f && front.Coverage<.55f && air.Fall>best.fall) best=(air.Fall,t);
            }
            game.weather.Airflow.Seek(best.at,game.Local.Position.y,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
        }

        static IEnumerator Live()
        {
            Time.captureDeltaTime=1f/60;
            game.GetComponent<CharacterController>().enabled=true;
            game.enabled=true;
            yield return frames(5);
        }

        // Back to the start for each leg, on the heading that stays coldest.
        static void Return(LandingSite site)
        {
            var best=(cold:99f,turn:0f);
            for(int k=0;k<24;k++)
            {
                float a=k*15*Mathf.Deg2Rad, worst=-99;
                for(int i=0;i<=8;i++) worst=Mathf.Max(worst,Celsius(site.East+Mathf.Sin(a)*450*i,site.North+Mathf.Cos(a)*450*i));
                if(worst<best.cold) best=(worst,k*15);
            }
            game.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+30,Vector3.zero);
            game.StopTurn(Quaternion.Euler(0,best.turn,0));
        }

        // Flies level at a steady speed. The game's own flight does the rest.
        static Action Course(float speed,float height)
        {
            double at=0;
            return ()=>
            {
                var ahead=game.Rotation*Vector3.forward;
                ahead=new Vector3(ahead.x,0,ahead.z).normalized;
                double ground=0;
                for(int i=0;i<8;i++) ground=Math.Max(ground,OceanWorld.Height(East+ahead.x*i*speed*.4,North+ahead.z*i*speed*.4));
                double aim=ground+height;
                at=at==0 ? aim : at+Math.Clamp(aim-at,-.4*speed/60,.4*speed/60);
                game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,at,ahead*speed);
            };
        }

        static IEnumerator Films()
        {
            if(!only.Contains("snow-live")) yield break;
            var cold=RimeSite(2);
            yield return Park(cold);
            yield return Sun(Wanted("snow-live-low") ? 4.5f : Wanted("snow-live-night") ? -24 : 32);
            yield return Live();
            var light=game.Rotation*-RenderSettings.sun.transform.forward;
            float toward=Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg, lit=light.x>0 ? 1 : -1;

            if(Wanted("snow-live-foot"))
                foreach(var (name,kind,minutes) in new[]{("flurry",WeatherPreset.Live,0),("snow",WeatherPreset.Rain,14),("blizzard",WeatherPreset.Squall,14)})
                {
                    if(minutes==0) Fair(); else Front(kind,minutes);
                    var spot=On(lit*17,13,.05f);
                    float home=Mathf.Atan2(-spot.x,-spot.z)*Mathf.Rad2Deg;
                    Stand(spot,home,2);
                    yield return Reel($"foot-{name}-stand",3);
                    Face(home+160,-58);
                    yield return Reel($"foot-{name}-up",1,0);
                    Face(home+150,6);
                    yield return Reel($"foot-{name}-walk",1.5f,1,()=>Press(Key.W));
                    Press();
                }

            if(Wanted("snow-live-trike") && Fleet.Active==ShipType.Dray)
                foreach(var (name,kind) in new[]{("snow",WeatherPreset.Rain),("blizzard",WeatherPreset.Squall)})
                {
                    Front(kind,14);
                    yield return Mount(On(lit*16,2),name=="snow" ? 25 : 10);
                    yield return Reel($"trike-{name}-off",.5f,0);
                    yield return Reel($"trike-{name}-ride",3.5f,1,()=>Press(Key.W));
                    Press(Key.Space);
                    yield return frames(90);
                    Press();
                    var root=game.Trike.Root;
                    // Look back along the tracks from beside the saddle.
                    game.enabled=false;
                    game.eyes.transform.position=root.TransformPoint(-1.9f,1.7f,2.1f);
                    game.eyes.transform.LookAt(root.TransformPoint(.2f,.1f,-2.8f),Level*Vector3.up);
                    yield return Run(30);
                    save($"trike-{name}-tracks");
                    Tell("trike tracks");
                    game.enabled=true;
                    yield return frames(2);
                    game.Trike.ReleaseRider();
                    yield return frames(3);
                }

            if(Wanted("snow-live-helm") || Wanted("snow-live-low") || Wanted("snow-live-night"))
            {
                bool dark=!Wanted("snow-live-helm");
                string hour=Wanted("snow-live-low") ? "low" : Wanted("snow-live-night") ? "night" : "day";
                if(dark)
                {
                    if(hour=="low") Fair(); else { Front(WeatherPreset.Rain,14); if(!game.systems.IsOn("Landing")) game.systems.Toggle("Landing"); }
                    yield return frames(120);
                    float r=toward*Mathf.Deg2Rad;
                    Stand(hour=="low" ? On(-19*Mathf.Sin(r),-19*Mathf.Cos(r),.05f) : On(9,25,.05f),hour=="low" ? toward+16 : 200,2);
                    yield return Reel($"{hour}-stand",3);
                    Face(hour=="low" ? toward : 150,8);
                    yield return Reel($"{hour}-walk",1.5f,1,()=>Press(Key.W));
                    Press();
                    if(hour=="low") { Front(WeatherPreset.Rain,14); yield return Reel("low-snow",2,1); }
                }
                Front(WeatherPreset.Rain,14);
                Stand(new Vector3(0,.05f,3),0,4);
                yield return frames(3);
                Sit();
                if(!game.EngineOn) game.HelmAction("Engine");
                yield return frames(60*6);
                yield return Reel($"{hour}-helm-parked",.5f,0);
                foreach(var (name,kind) in dark ? new[]{("snow",WeatherPreset.Rain)} : new[]{("snow",WeatherPreset.Rain),("blizzard",WeatherPreset.Squall)})
                    foreach(float speed in new[]{10f,100,600})
                    {
                        Return(cold);
                        Front(kind,14);
                        var course=Course(speed,speed<50 ? 14 : speed<300 ? 60 : 160);
                        yield return Reel($"{hour}-helm-{name}-{speed:F0}",2.5f,1,course);
                        if(dark && speed>10) continue;
                        Return(cold);
                        yield return Tap(Key.V);
                        yield return Reel($"{hour}-out-{name}-{speed:F0}",1,1,course);
                        yield return Tap(Key.V);
                    }
            }

            if(Wanted("snow-live-ramp") && Fleet.Active==ShipType.Dray)
            {
                game.CargoRamp.Pose(1,game.CargoRamp.SlopeDegrees);
                game.ToggleCargoRamp();
                foreach(var (name,kind) in new[]{("snow",WeatherPreset.Rain),("blizzard",WeatherPreset.Squall)})
                {
                    Front(kind,14);
                    yield return frames(60);
                    var wind=Level*game.weather.Airflow.SurfaceWind;
                    Log($"wind in the ship {wind:F1}");
                    Stand(new Vector3(0,.05f,-2.4f),180,2);
                    yield return Reel($"ramp-{name}-hold",3);
                    Stand(new Vector3(0,.05f,-4.4f),180,-6);
                    yield return Reel($"ramp-{name}-mouth",1.5f);
                    Stand(On(4.5f,-22,.05f),-9,0);
                    yield return Reel($"ramp-{name}-outside",1.5f,1);
                }
            }

            if(Wanted("snow-live-hull"))
            {
                // A ship that has just come down, and how it turns white.
                Front(WeatherPreset.Rain,1);
                game.enabled=false;
                yield return Run(60);
                var hull=typeof(Snowfall).GetField("hull",Hidden);
                var drives=typeof(Snowfall).GetField("drives",Hidden);
                hull.SetValue(Snow,default(SnowLoad));
                drives.SetValue(Snow,default(SnowLoad));
                game.transform.position=On(lit*14,13);
                float gone=0;
                foreach(float minutes in new[]{0f,.5f,1,2,4,8})
                {
                    Gather(minutes-gone);
                    gone=minutes;
                    game.eyes.transform.position=new Vector3(lit*13,6.4f,12);
                    game.eyes.transform.LookAt(new Vector3(0,1.6f,-2),Level*Vector3.up);
                    game.eyes.fieldOfView=56;
                    yield return Run(20);
                    save($"hull-{minutes*60:F0}s");
                    Tell($"hull {minutes*60:F0} s");
                }
                game.eyes.transform.position=new Vector3(lit*9,5.4f,-22);
                game.eyes.transform.LookAt(new Vector3(lit*2.5f,2,-10),Level*Vector3.up);
                yield return Run(20);
                save("hull-drives-cold");
                typeof(Expedition).GetProperty("EngineSpool").SetValue(game,1f);
                for(int i=0;i<=4;i++)
                {
                    if(i>0) for(int s=0;s<5;s++) Snow.Sense(game,game.weather.Airflow,game.weather.Airflow,Vector3.zero,game.Local.Position.y,1);
                    yield return Run(10);
                    if(i is 1 or 4) save($"hull-drives-{5*i}s");
                }
                Tell("drives after 20 s of idling "+((SnowLoad)drives.GetValue(Snow)).Depth.ToString("F2"));
                game.enabled=true;
            }
        }

        static IEnumerator Mount(Vector3 at,float yaw)
        {
            var trike=game.Trike;
            game.enabled=false;
            var turn=Quaternion.FromToRotation(Vector3.up,Level*Vector3.up)*Quaternion.Euler(0,yaw,0);
            trike.Root.SetPositionAndRotation(at,turn);
            Stand(at+turn*new Vector3(1.4f,.05f,0),yaw-90,20);
            game.eyes.transform.position=at+turn*new Vector3(1.4f,1.3f,0);
            game.eyes.transform.LookAt(at+turn*new Vector3(0,.6f,0));
            Physics.SyncTransforms();
            typeof(Expedition).GetMethod("MountTrike",Hidden).Invoke(game,null);
            game.enabled=true;
            Require(trike.Riding,"the rider mounts in the snow");
            yield return frames(3);
            yield return Tap(Key.I);
        }
    }
}
#endif
