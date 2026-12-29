using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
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
    }
}
