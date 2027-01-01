using System;
using System.Collections;
using System.IO;
using UnityEngine;
using Unity.Collections;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Run separately at 1280x720. Motion JPEG at 25 fps, with stereo signed
        // 16-bit PCM for the walk at the rate printed in the log.
        [LookView("vesper-walk")]
        static IEnumerator VesperWalk(Vector3 spot,Vector3 light) => FilmVesper(true);

        [LookView("vesper-route")]
        static IEnumerator VesperRoute(Vector3 spot,Vector3 light) => FilmVesper(false);

        static IEnumerator FilmVesper(bool walk)
        {
            deadline+=2400;
            const string flag="HELIOPAUSE_VARIED_LANDINGS";
            string previous=Environment.GetEnvironmentVariable(flag);
            float dt=Time.captureDeltaTime;
            try
            {
                var low=FlightSettings.Parse(game.Settings.Write());
                low.Choose("Low");
                low.size=1;
                low.Revision++;
                game.Settings=low;
                PictureOptions.Forced=true;
                yield return Frames(3);
                PictureOptions.Forced=false;
                if(FloraField.Distance!=.75f) throw new InvalidOperationException("Low was not taken");
                Environment.SetEnvironmentVariable(flag,"1");
                game.enabled=true;
                game.Pack.Stow();
                game.SelectTerrain(4);
                CragRule.Trial=(0,0,1e7f);
                Call(game,"MoveSite",1u);
                game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                yield return Frames(150);
                var at=LandingSite.Current;
                Debug.Log($"LOOK route {at.East},{at.North} deck {at.Deck}");
                Time.captureDeltaTime=1f/25;
                if(walk) yield return ToWater(at);
                else yield return NorthLine(at);
            }
            finally
            {
                Time.captureDeltaTime=dt;
                CragRule.Trial=null;
                Environment.SetEnvironmentVariable(flag,previous);
                game.enabled=true;
                HideShip(false);
            }
        }

        static IEnumerator ToWater(LandingSite at)
        {
            game.Settings.music=0;
            SitMinute(Expedition.Station.Walking);
            Stand(game.Hull.Side.Landing,90,9);
            Ajar(true,false);
            yield return Frames(90);
            for(int r=4;r<=8000;r+=4)
            for(int i=0;i<360;i++)
            {
                double x=at.East+r*Math.Sin(i*Math.PI/180),z=at.North+r*Math.Cos(i*Math.PI/180);
                float h=OceanWorld.IntactHeight(x,z),w=OceanWorld.Waterline(x,z);
                if(w-h<.35f) continue;
                Debug.Log($"LOOK water {r} m bearing {i} at {x},{z} bed {h} level {w}");
                yield return FollowBank(at,Place(x,z,w),r);
                yield break;
            }
            throw new InvalidOperationException("No water within 8 km");
        }

        static float ClearHeading(Vector3 feet,float heading,float yaw)
        {
            float best=float.MaxValue,choice=heading;
            for(int i=-10;i<=10;i++)
            {
                float angle=heading+i*12;
                var dir=Quaternion.Euler(0,angle,0)*Vector3.forward;
                float score=Mathf.Abs(i)*12+.7f*Mathf.Abs(Mathf.DeltaAngle(yaw,angle));
                if(Physics.SphereCast(feet+Vector3.up*1.05f,.48f,dir,out var hit,5,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    score+=45*(5-hit.distance);
                if(score<best) (best,choice)=(score,angle);
            }
            return choice;
        }

        static IEnumerator FollowBank(LandingSite at,Vector3 target,int radius)
        {
            using var film=File.Create(Path.Combine(Folder,"walk.txt"));
            using var pcm=new BinaryWriter(File.Create(Path.Combine(Folder,"sound.txt")));
            Debug.Log($"LOOK audio {AudioSettings.outputSampleRate}");
            float master=AudioListener.volume;
            bool recording=AudioRenderer.Start();
            AudioListener.volume=game.Settings.volume;
            try
            {
                float yaw=90,heading=90,pitch=9;
                int wet=0;
                bool clearOfSteps=false;
                Vector3 last=game.transform.position;
                for(int f=0;f<25*(40+radius/2);f++)
                {
                    Vector3 feet=game.transform.position;
                    var p=game.Rotation*feet;
                    double e=at.East+p.x,n=at.North+p.z;
                    float depth=OceanWorld.Waterline(e,n)-OceanWorld.IntactHeight(e,n);
                    var delta=target-feet;
                    delta.y=0;
                    if(f%125==0) Debug.Log($"LOOK walk {f/25}s {feet:F2} outside {game.Outside} left {delta.magnitude:F1} depth {depth:F2}");
                    if(game.Outside && depth>.04f) wet++;
                    else wet=0;
                    if(wet>0)
                    {
                        Press();
                        pitch=Mathf.MoveTowards(pitch,23,.6f);
                        if(wet>=75)
                        {
                            Debug.Log($"LOOK bank frame {f} at {e},{n} depth {depth} feet {feet}");
                            yield break;
                        }
                    }
                    else if(f>=15)
                    {
                        clearOfSteps |= game.Outside && feet.x>9;
                        if(clearOfSteps)
                        {
                            if(f%5==0) heading=ClearHeading(feet,Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,yaw);
                            yaw=Mathf.MoveTowardsAngle(yaw,heading,3.5f);
                        }
                        if(f%25==0 && f>75 && Vector3.Distance(last,feet)<.65f) Press(Key.W,Key.Space);
                        else if(Mathf.Abs(Mathf.DeltaAngle(yaw,heading))>55) Press();
                        else Press(Key.W);
                        if(f%25==0) last=feet;
                    }
                    Face(yaw,pitch);
                    yield return Frames(1);
                    film.Write(Jpeg());
                    if(recording)
                    {
                        int count=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var samples=new NativeArray<float>(2*count,Allocator.Temp);
                        if(count>0 && AudioRenderer.Render(samples))
                            foreach(float v in samples) pcm.Write((short)Mathf.Clamp(v*32767,-32768,32767));
                    }
                }
                throw new InvalidOperationException("Walk stopped before water");
            }
            finally
            {
                Press();
                AudioListener.volume=master;
                if(recording) AudioRenderer.Stop();
            }
        }

        static IEnumerator NorthLine(LandingSite at)
        {
            double east=at.East,north=at.North;
            Helmet(false);
            game.enabled=false;
            HideShip(true);
            Call(game,"SetStation",Expedition.Station.Helm);
            game.StopTurn(Quaternion.identity);
            game.eyes.transform.SetPositionAndRotation(Vector3.forward*12,Quaternion.Euler(14,0,0));
            game.eyes.fieldOfView=54;
            using var film=File.Create(Path.Combine(Folder,"north.txt"));
            // Warm the stream on approach. Average across 80 m so the
            // camera follows hills without bouncing over each small rock.
            for(int f=-150;f<=5000;f++)
            {
                double n=north+4*f;
                float y=0;
                for(int j=-10;j<=10;j++)
                    y+=Math.Max(0,OceanWorld.IntactHeight(east,n+4*j))/21;
                y+=100;
                game.Local.ManualEntry(east/OceanWorld.Radius,n/OceanWorld.Radius,y,Vector3.forward*100);
                if(f==-150)
                {
                    Set(game,"Sun",SolarSystem.Observe(game));
                    game.weather.Airflow.Seek(SkyClock,y,OceanWorld.Point(east/OceanWorld.Radius,n/OceanWorld.Radius));
                    game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                }
                game.weather.Simulate(game,1f/25);
                yield return Frames(1);
                if(f>=0) film.Write(Jpeg());
                if(f%250==0) Debug.Log($"LOOK north {4*f} m at {east},{n} height {y}");
            }
        }
    }
}
