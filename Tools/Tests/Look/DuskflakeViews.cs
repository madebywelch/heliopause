using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("duskflake")]
        static IEnumerator Duskflake(Vector3 spot,Vector3 light) => DuskflakeTown(true);

        [LookView("duskflake-cost")]
        static IEnumerator DuskflakeCost(Vector3 spot,Vector3 light) => DuskflakeTown(false);

        static IEnumerator DuskflakeTown(bool pictures)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            World=Ochre;
            var towns=new List<LifeTown>();
            while(!LifeTown.Around(-1170155,2025325,80,towns)) yield return Frames(1);
            var town=towns[0];
            double x=town.East,z=town.North,lat=x/Radius,lon=z/Radius;
            if(!Bare(x,z,out float y)) throw new InvalidOperationException("No chimney ground");
            var day=WorldClimate.DayAt(World,lat,lon,y,0);
            double dawn=day.Sunrise;
            // Refine the forecast near sunset. The angular rate at epoch zero
            // can put a shot several minutes before the actual crossing.
            double afternoon=dawn+day.Length*.47;
            var local=WorldClimate.DayAt(World,lat,lon,y,afternoon);
            double dusk=afternoon+local.Sunset+600;
            var initial=WorldClimate.DayAt(World,lat,lon,y,dawn+day.Length*.5+420);
            Debug.Log($"LOOK initial sunset forecast sunlit {initial.Sunlit} until sunset {initial.Sunset:F2} s");
            BinarySystem.Reset(dusk);
            game.Local.ManualEntry((x+62)/Radius,lon,y+2,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var air=game.weather.Airflow;
            var point=Point(lat,lon);
            // Pick a real lull in the town forecast and replay it in each view.
            float calm=0,best=float.PositiveInfinity;
            for(int i=0;i<4096;i++)
            {
                float seconds=i*37;
                float peak=0;
                for(int j=0;j<=4;j++)
                    peak=Mathf.Max(peak,new Squall.FrontReading(World,point,seconds+j,y).SurfaceWind.magnitude);
                if(peak<best) (calm,best)=(seconds,peak);
                if(best<3.3f) break;
            }
            var lamp=UnityEngine.Object.Instantiate(Part<Light>(game.Tools,"beam"),game.eyes.transform);
            lamp.transform.localPosition=new Vector3(.10f,-.04f,.04f);
            lamp.transform.localRotation=Quaternion.identity;
            lamp.enabled=true;
            lamp.intensity=60;
            var field=game.weather.GetComponent<FloraField>();
            field.enabled=false;
            var turn=Quaternion.Inverse(game.Rotation);
            var sun=SolarSystem.Surface(World,lat,lon,y,dusk).Direction;
            var side=Quaternion.AngleAxis(135,Vector3.up)*Vector3.ProjectOnPlane(sun,Vector3.up).normalized;
            var record=new System.Text.StringBuilder();
            record.AppendLine($"seed {Seed(World)} town {town.Seed} {x:F2} {z:F2} bed {town.Area:F1} scraps {town.Scraps:F2} g brood {LifeTown.Brood(town.Scraps)}");
            foreach(var (label,time) in new[]{("column",dusk),("lamp",dusk),("frost",dawn),("noon",dawn+day.Length*.25)})
            {
                BinarySystem.Reset(time);
                Set("Sun",SolarSystem.Observe(game));
                bool far=label=="column";
                lamp.gameObject.SetActive(label=="lamp" || label=="frost");
                float back=far?200:5;
                float high=1.65f;
                // Sight over the intervening dunes from a low flight.
                for(float d=back;d>0;d-=2)
                    if(Bare(x+side.x*d,z+side.z*d,out float ground))
                        high=Mathf.Max(high,(ground-y)*back/d+.5f);
                var target=Place(x,z,y+(far?3:1.75f));
                var eye=Place(x+side.x*back,z+side.z*back,y+high);
                game.eyes.fieldOfView=far?9:43;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,turn*Vector3.up));
                bool measure=Environment.GetEnvironmentVariable("HELIOPAUSE_SHARED")=="0";
                var clock=new System.Diagnostics.Stopwatch();
                int shown=0;
                air.Seek(calm,y,point);
                for(int i=0;i<180 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(true);
                    game.Fauna.Cellars(1f/60);
                    if(measure && i>=80 && i<180) clock.Start();
                    shown=game.Fauna.Colonies.Duskflakes();
                    clock.Stop();
                    yield return Frames(1);
                }
                var wind=air.Front(lat,lon).SurfaceWind;
                string cost=measure?$" CPU ms/frame {clock.Elapsed.TotalMilliseconds/100:F4}":"";
                record.AppendLine($"{label} epoch {time:F2} weather {air.Seconds:F2} wind {wind.magnitude:F2} m/s ground {town.Sand(time):F2} C drawn {shown}{cost}");
                var sky=WorldClimate.DayAt(World,lat,lon,y,time);
                Debug.Log($"LOOK {label} sunlit {sky.Sunlit} hours {(sky.Length-sky.Sunrise)/3600:F3} drawn {shown}{cost}");
                if((shown>0)!=(time==dusk)) throw new InvalidOperationException($"Unexpected Duskflake count at {label}");
                if(pictures) Save("duskflake-"+label);
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(Folder,pictures?"duskflake.txt":"duskflake-cost.txt"),record.ToString());
            UnityEngine.Object.Destroy(lamp.gameObject);
            field.enabled=true;
            game.enabled=true;
        }

        // The same town an hour and a half after sunset: a bed in the lamp, one flower
        // close by, its seed head and the next evening in the same bed.
        [LookView("duskflake-flowers")]
        static IEnumerator DuskflakeFlowers(Vector3 spot,Vector3 light) => DuskflakeBed(false);

        [LookView("duskflake-lamp")]
        static IEnumerator DuskflakeLamp(Vector3 spot,Vector3 light) => DuskflakeBed(true);

        static IEnumerator DuskflakeBed(bool film)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            World=Ochre;
            var towns=new List<LifeTown>();
            while(!LifeTown.Around(-1170155,2025325,80,towns)) yield return Frames(1);
            var town=towns[0];
            double x=town.East,z=town.North,lat=x/Radius,lon=z/Radius;
            if(!Bare(x,z,out float y)) throw new InvalidOperationException("No chimney ground");
            var plan=new DuskflakeSwarm(town);
            var day=WorldClimate.DayAt(World,lat,lon,y,0);
            if(!plan.Evening(day.Sunset+3*3600)) throw new InvalidOperationException("No evening");
            while(!plan.Scan(1000)) { }
            double time=plan.Dusk+2400;
            var vent=Vector3.up*.39f;
            // The flower with the most guests that stands 4 to 14 m from the chimney.
            int best=0,guests=-1;
            double until=time+3600;
            for(double t=time;t<until;t+=60)
                for(int i=0;i<plan.Flowers.Count;i++)
                {
                    float away=new Vector2(plan.Flowers[i].Heart.x,plan.Flowers[i].Heart.z).magnitude;
                    if(away is <4 or >14) continue;
                    int n=0;
                    var h=plan.Flowers[i].Heart;
                    var axis=new Vector2(h.x,h.z).normalized;
                    var beam=new[]{new CellarerCrowd.Beam(x+h.x+axis.x*2.6,z+h.z+axis.y*2.6,-axis,30,.77f,town.Height+h.y+1.48f)};
                    for(int k=0;k<plan.Count;k++)
                    {
                        var f=plan.At(k,t,vent,default);
                        if(f.Place!=DuskflakeSwarm.Place.Flower) continue;
                        if(film)
                        {
                            var lit=plan.At(k,t+5,vent,default,beam);
                            if(lit.Place==DuskflakeSwarm.Place.Flying && (lit.At-h).sqrMagnitude<4) n++;
                        }
                        else if((f.At-h).sqrMagnitude<.0016f) n++;
                    }
                    if(n>guests) (guests,best,time)=(n,i,t);
                }
            var flower=plan.Flowers[best];
            BinarySystem.Reset(time);
            game.Local.ManualEntry((x+62)/Radius,lon,y+2,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var air=game.weather.Airflow;
            var point=Point(lat,lon);
            float calm=0,least=float.PositiveInfinity;
            for(int i=0;i<4096 && least>=2;i++)
            {
                float peak=0;
                for(int j=0;j<=4;j++) peak=Mathf.Max(peak,new Squall.FrontReading(World,point,i*37+j,y).SurfaceWind.magnitude);
                if(peak<least) (calm,least)=(i*37,peak);
            }
            var lamp=UnityEngine.Object.Instantiate(Part<Light>(game.Tools,"beam"),game.eyes.transform);
            lamp.transform.localPosition=new Vector3(.10f,-.04f,.04f);
            lamp.transform.localRotation=Quaternion.identity;
            lamp.enabled=true;
            lamp.gameObject.SetActive(true);
            var field=game.weather.GetComponent<FloraField>();
            field.enabled=false;
            var turn=Quaternion.Inverse(game.Rotation);
            var heart=flower.Heart;
            var outward=new Vector3(heart.x,0,heart.z).normalized;
            var record=new System.Text.StringBuilder();
            record.AppendLine($"town {town.Seed} {x:F2} {z:F2} flowers {plan.Flowers.Count} flakes {plan.Count} of a brood {LifeTown.Brood(town.Scraps)} evening {plan.Dusk:F0} to {plan.Home:F0}");
            double morning=plan.Dusk+SolarSystem.DayOf(Ochre)*.66;
            var tomorrow=WorldClimate.DayAt(World,lat,lon,y,morning);
            double late=morning+tomorrow.Sunset-7200;
            double next=late+WorldClimate.DayAt(World,lat,lon,y,late).Sunset+3600;
            foreach(var (label,at,back,high,fov,power) in new[]{
                ("bed",time,2.6f,1.55f,50f,25f),("flower",time,.42f,.20f,38f,2.5f),
                ("frost",plan.Home+300,2.6f,1.55f,50f,25f),("seed",morning,.35f,.18f,36f,0f),
                ("next",next,2.6f,1.55f,50f,25f)})
            {
                BinarySystem.Reset(at);
                Set("Sun",SolarSystem.Observe(game));
                lamp.intensity=power;
                if(film) lamp.enabled=false;
                var middle=Place(x,z,town.Height);
                var aim=label is "flower" or "seed"?heart:heart-outward*1.6f+Vector3.up*.25f;
                var eye=middle+turn*(heart+(label is "flower" or "seed"?Quaternion.AngleAxis(35,Vector3.up)*outward:outward)*back+Vector3.up*(high-.066f));
                game.eyes.fieldOfView=fov;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(middle+turn*aim-eye,turn*Vector3.up));
                int shown=0;
                air.Seek(calm,y,point);
                for(int i=0;i<180 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(true);
                    game.Fauna.Cellars(1f/60);
                    shown=game.Fauna.Colonies.Duskflakes();
                    yield return Frames(1);
                }
                record.AppendLine($"{label} epoch {at:F2} ground {town.Sand(at):F2} C wind {air.Front(lat,lon).SurfaceWind.magnitude:F2} m/s guests {guests} drawn {shown}");
                Debug.Log($"LOOK {label} drawn {shown}");
                if((shown>0)!=(label is "bed" or "flower" or "next") || !game.Fauna.Colonies.TrySwarm(town,out var swarm))
                    throw new InvalidOperationException($"Unexpected Duskflakes at {label}");
                var sky=WorldClimate.DayAt(World,lat,lon,y,at);
                record.AppendLine($"day {town.PaneDay(sky)} evening {swarm.EveningNumber} flowers {swarm.Flowers.Count} visited {swarm.Visited.Count}");
                if(label=="seed" && (!swarm.Visited.Contains(flower.Site) || town.PaneDay(sky)!=plan.EveningNumber+1))
                    throw new InvalidOperationException("Morning without yesterday's visit");
                if(label=="next" && (swarm.EveningNumber!=plan.EveningNumber+1 ||
                    !town.PaneRain(swarm.EveningNumber,sky,air.SeaTime) &&
                    swarm.Flowers.Exists(f=>PanewortPlant.Blooms(f.Site,plan.EveningNumber,false))))
                    throw new InvalidOperationException("Repeat flower on the next evening");
                if(film)
                {
                    var colonies=game.Fauna.Colonies;
                    var beams=Part<CellarerCrowd.Beam[]>(colonies,"beams");
                    var pos=heart+outward*back+Vector3.up*(high-.066f);
                    var beam=new CellarerCrowd.Beam(x+pos.x,z+pos.z,new Vector2(-outward.x,-outward.z),30,.77f,town.Height+pos.y);
                    var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
                    using var frames=System.IO.File.Create(System.IO.Path.Combine(Folder,"duskflake-lamp.txt"));
                    float music=game.Settings.music;
                    game.Settings.music=0;
                    yield return Minute("duskflake",11,t=>
                    {
                        Grab(image);
                        var jpg=image.EncodeToJPG(92);
                        frames.Write(jpg,0,jpg.Length);
                        BinarySystem.Reset(time+t);
                        lamp.enabled=t>=1 && t<7;
                        game.weather.Simulate(game,1f/30);
                        field.Refresh(true);
                        game.Fauna.Cellars(1f/30);
                        beams[0]=beam;
                        Set(colonies,"lamps",lamp.enabled?1:0);
                        colonies.Duskflakes();
                    });
                    game.Settings.music=music;
                    UnityEngine.Object.Destroy(image);
                    break;
                }
                Save("duskflake-flowers-"+label);
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(Folder,"duskflake-flowers.txt"),record.ToString());
            UnityEngine.Object.Destroy(lamp.gameObject);
            field.enabled=true;
            game.enabled=true;
        }
    }
}
