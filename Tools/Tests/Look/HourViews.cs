using System;
using System.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // The other worlds as they stand over the ground of each one, by day, at
    // dusk, at night and in eclipse, and the flight from Vesper to each. The
    // log gives the place and size of every body in the picture.
    public static partial class LookViews
    {
        static double3 Radial(double latitude,double angle) =>
            new(Math.Sin(latitude),Math.Cos(latitude)*Math.Cos(angle),Math.Cos(latitude)*Math.Sin(angle));

        // East, up and north at a place, and the angular radius.
        static (Vector3 toward,float radius) Overhead(int body,double latitude,double angle,double epoch)
        {
            var up=Radial(latitude,angle);
            var north=new double3(0,-Math.Sin(angle),Math.Cos(angle));
            var from=BinarySystem.Centre(OceanWorld.World,epoch)+up*OceanWorld.Radius;
            var d=(body==OceanWorld.WorldCount?SolarSystem.Centre(epoch):BinarySystem.Centre(body,epoch))-from;
            double range=math.length(d);
            d/=range;
            double size=body==OceanWorld.WorldCount?SolarSystem.Radius:OceanWorld.RadiusOf(body);
            return (new((float)math.dot(d,math.cross(up,north)),(float)math.dot(d,up),(float)math.dot(d,north)),
                (float)(Math.Asin(size/range)*180/Math.PI));
        }

        static IEnumerator PanNight()
        {
            OceanWorld.World=OceanWorld.Ochre;
            game.enabled=false;
            Set("InOrbit",false);
            const double east=-309814.394,north=2206190.446;
            double lat=east/OceanWorld.Radius,lon=north/OceanWorld.Radius;
            float ground=OceanWorld.Height(east,north);
            var site=new WorldClimate.OchreAir(east,north);
            var day=WorldClimate.DayAt(OceanWorld.World,lat,lon,ground,0);
            double rise=day.Sunrise+day.Length,midnight=rise-day.Length*.25;
            float calm=0,dry=0,best=0;
            for(int i=1;i<=500;i++)
            {
                float t=i*600;
                var dew=site.At(midnight,t);
                float score=Mathf.Min(dew.FogDensity,site.At(rise-3900,t).FogDensity);
                if(score>best) { calm=t; best=score; }
                if(!dew.GroundFog && dry==0) dry=t;
            }
            var sun=SolarSystem.Surface(OceanWorld.World,lat,lon,ground,rise).Direction;
            var forward=Vector3.ProjectOnPlane(sun,Vector3.up).normalized;
            var beam=Part<Light>(game.Tools,"beam");
            var lamp=UnityEngine.Object.Instantiate(beam,game.eyes.transform);
            lamp.transform.localPosition=new Vector3(.26f,-.24f,.4f);
            lamp.transform.localRotation=Quaternion.identity;
            lamp.intensity=160;
            foreach(var (hour,epoch,clock) in new[]{("midnight",midnight,calm),("before",rise-3900,calm),
                ("sunrise",rise+2600,calm),("dry",midnight,dry)})
            foreach(bool foot in new[]{true,false})
            {
                string label="pan-"+hour+(foot?"-foot":"-flight");
                BinarySystem.Reset(epoch);
                float h=ground+(foot?4:26);
                var from=Along(lat,lon,Mathf.Atan2(-forward.x,-forward.z),32);
                game.Local.ManualEntry(from.latitude,from.angle,h,Vector3.zero);
                game.weather.Airflow.Seek(clock,h,OceanWorld.Point(lat,lon));
                var level=Quaternion.Inverse(game.Rotation);
                var eye=level*(forward*32+Vector3.up*(ground+(foot?1.7f:26)-h));
                // Keep the stationary suit behind the lens while the camera
                // samples weather at the same point at both heights.
                game.transform.position=eye-level*(forward*8+Vector3.up*1.7f);
                game.eyes.transform.SetPositionAndRotation(eye,level*Quaternion.LookRotation(forward-Vector3.up*(foot?.12f:.38f)));
                game.eyes.fieldOfView=62;
                lamp.gameObject.SetActive(foot);
                typeof(HeldTools).GetProperty("Current").SetValue(game.Tools,foot?Inventory.Tool.Lamp:Inventory.Tool.None);
                for(int i=0;i<90;i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
                Debug.Log($"LOOK {label} ground {ground} epoch {epoch} weather {clock} fog {Shader.GetGlobalVector("_PanFog"):F4}");
                yield return Settle(label);
                if(hour!="midnight") continue;
                var fog=new WeatherFog();
                var watch=System.Diagnostics.Stopwatch.StartNew();
                fog.Upload(game,east,north,h,h,false);
                double cold=watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                for(int i=0;i<300;i++) fog.Upload(game,east,north,h,h,false);
                double warm=watch.Elapsed.TotalMilliseconds/300;
                Shader.SetGlobalVector("_PanFog",Vector4.zero);
                yield return Frames(12);
                var timing=new FrameTiming[1];
                double gpu=0;
                int count=0;
                for(int i=0;i<60;i++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                    { gpu+=timing[0].gpuFrameTime; count++; }
                }
                Debug.Log($"LOOK {label} clear gpu {gpu/Math.Max(1,count):F3} fog CPU cold {cold:F3} warm {warm:F4} ms");
            }
        }

        static IEnumerator Hours()
        {
            deadline+=1800;
            if(Only=="hour-pan") { yield return PanNight(); yield break; }
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                string name=OceanWorld.Name(world).ToLowerInvariant();
                if(!Array.Exists(new[]{"day","dusk","night","eclipse"},s=>Wanted($"hour-{name}-{s}") || Wanted("hours"))) continue;
                OceanWorld.World=world;
                // The largest thing in this sky, and level ground under it.
                int main=world switch { 0=>4, 1=>0, 2=>3, 3=>2, _=>0 };
                var place=default(Lookout);
                var random=new System.Random(world);
                game.weather.Airflow.Seek(SkyClock,0,OceanWorld.Point(0,0));
                // On Vesper near the first landing and in the path of its eclipse.
                double range=world==0?.16:1;
                var ring=math.normalize(math.cross(BinarySystem.Centre(world,0)-SolarSystem.Centre(0),BinarySystem.Velocity(world,0)));
                for(int i=0;i<400000;i++)
                {
                    place=new Lookout { Latitude=(random.NextDouble()-.5)*1.1*range, Angle=(random.NextDouble()-.5)*2*Math.PI*range };
                    // Under the ring, where the others pass high overhead.
                    if(world>0 && Math.Abs(math.dot(Radial(place.Latitude,place.Angle),ring))>.4) continue;
                    // The camera stands 45 m from here, on whatever side.
                    float h=Height(place.Latitude,place.Angle);
                    bool level=h>4;
                    for(int n=0;n<8 && level;n++) level=Sees(place.Latitude,place.Angle,n*Mathf.PI/4,y=>Mathf.Abs(y-h)<3,45);
                    if(!level) continue;
                    bool shaded=world!=0;
                    for(double t=3000;t<5400 && !shaded;t+=120) shaded=SolarSystem.Surface(0,place.Latitude,place.Angle,0,t).Visibility<.01f;
                    if(!shaded) continue;
                    if(OceanWorld.HasAir(world) && !Forecast(place.Latitude,place.Angle,20000,f=>f.Storm<.34f && f.Coverage<.3f && f.Hazard.Hurricane==0)) continue;
                    break;
                }
                foreach(var (label,low,high) in new[]{("day",.35f,.8f),("dusk",-.03f,.05f),("night",-1f,-.3f),("eclipse",.12f,1f)})
                {
                    if(!Wanted($"hour-{name}-{label}") && !Wanted("hours")) continue;
                    // Look for the hour with most to see at once.
                    double best=-1, score=0;
                    for(double t=0;t<SolarSystem.Period*3;t+=label=="eclipse"?120:900)
                    {
                        var light=SolarSystem.Surface(world,place.Latitude,place.Angle,0,t);
                        if(light.Direction.y<low || light.Direction.y>high || label!="night" && (label=="eclipse")!=(light.Visibility<.02f) && light.Direction.y>.02f) continue;
                        double value=0;
                        for(int body=0;body<OceanWorld.WorldCount;body++)
                        {
                            if(body==world) continue;
                            var (toward,radius)=Overhead(body,place.Latitude,place.Angle,t);
                            if(toward.y is <.12f or >.8f) continue;
                            // How much of its lit half faces us.
                            float phase=.5f-.5f*Vector3.Dot(toward,light.Direction);
                            value+=(body==main?4:1)*(1-Mathf.Abs(toward.y-.42f))*(label=="eclipse"?1:Mathf.Clamp(phase,.05f,.8f));
                        }
                        if(value<=score) continue;
                        (score,best)=(value,t);
                        if(label=="eclipse") break;
                    }
                    string title=$"hour-{name}-{label}";
                    if(best<0) { Debug.Log($"LOOK {title} never happens here"); continue; }
                    place.Epoch=best;
                    var look=label=="eclipse"?Overhead(OceanWorld.WorldCount,place.Latitude,place.Angle,best).toward:
                        Overhead(main,place.Latitude,place.Angle,best).toward;
                    if(look.y<.05f) for(int body=0;body<OceanWorld.WorldCount;body++)
                        if(body!=world && Overhead(body,place.Latitude,place.Angle,best).toward.y>look.y) look=Overhead(body,place.Latitude,place.Angle,best).toward;
                    place.Bearing=Mathf.Atan2(look.x,look.z);
                    float pitch=Mathf.Max(8,Mathf.Asin(look.y)*Mathf.Rad2Deg-14);
                    sizing=title;
                    yield return Sky(title,place,Height(place.Latitude,place.Angle)+3,6,pitch,62);
                    sizing=null;
                    var frame=Quaternion.Inverse(game.Rotation);
                    for(int body=0;body<=OceanWorld.WorldCount;body++)
                    {
                        if(body==world) continue;
                        var (toward,radius)=Overhead(body,place.Latitude,place.Angle,best);
                        var at=game.eyes.WorldToViewportPoint(game.eyes.transform.position+frame*toward*100);
                        Debug.Log(FormattableString.Invariant($"LOOK {title} {best/3600:F1} h {(body==OceanWorld.WorldCount?"star":OceanWorld.Name(body))} elevation {Mathf.Asin(toward.y)*Mathf.Rad2Deg:F1} across {2*radius:F2} at {(at.z>0?at.x:-9):F3} {at.y:F3}"));
                    }
                }
            }
            game.enabled=true;
            BinarySystem.Reset();
        }

        // Leave Vesper from the point of its orbit that faces the destination
        // and take a picture early, in cruise, on the approach and on arrival.
        static IEnumerator Trips()
        {
            deadline+=1800;
            for(int world=1;world<OceanWorld.WorldCount;world++)
            {
                string name=OceanWorld.Name(world).ToLowerInvariant();
                if(!Wanted("trip-"+name) && !Wanted("trips")) continue;
                game.enabled=true;
                BinarySystem.Reset();
                var d=math.normalize(BinarySystem.Separation(0,world,0));
                Station(0,new Vector3((float)d.x,(float)d.y,(float)d.z),ProximityFlight.OrbitHeight);
                Set("Path",new Orbit(math.atan2(d.z,d.y),math.asin(d.x),0));
                typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
                game.Route.Select(world);
                game.Route.Observe(game.Path,game.Attitude);
                game.StopTurn(Quaternion.LookRotation(game.Route.Target,Vector3.forward));
                game.Route.Observe(game.Path,game.Attitude);
                if(!game.Route.Begin(game.Path,game.Rotation)) { Debug.LogError("LOOK FAILED no departure to "+name); continue; }
                float seconds=game.Route.SecondsLeft, far=game.Route.DistanceKm;
                foreach(var (stage,part) in new[]{("a",.06f),("b",.5f),("c",.93f),("d",2f)})
                {
                    for(int i=0;i<4000 && game.Route.Active && 1-game.Route.SecondsLeft/seconds<part;i++) yield return Frames(1);
                    if(stage=="d") yield return Frames(30);
                    game.enabled=false;
                    game.eyes.transform.SetPositionAndRotation(new Vector3(8,6,-30),Quaternion.LookRotation(new Vector3(-6,-2.5f,40)));
                    game.eyes.fieldOfView=58;
                    yield return Frames(20);
                    Debug.Log(FormattableString.Invariant($"LOOK trip-{name}-{stage} {game.Route.SecondsLeft:F1} of {seconds:F1} s left, {game.Route.DistanceKm:F0} of {far:F0} km, {game.Route.SpeedKm:F0} km/s, at {OceanWorld.Name(OceanWorld.World)} {game.Path.Altitude*.001:F1} km, {game.Path.Speed:F0} m/s"));
                    Save($"trip-{name}-{stage}");
                    yield return Frames(3);
                    game.enabled=true;
                }
                Expect(!game.Route.Active && OceanWorld.World==world && game.Path.OrbitSafe,"arrival at "+name);
            }
        }
    }
}
