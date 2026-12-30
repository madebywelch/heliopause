using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("panewort-rain")]
        static IEnumerator BedRain(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            World=Ochre;
            var sites=new List<LifeTown>();
            while(!LifeTown.Around(-1170155,2025325,80,sites)) yield return Frames(1);
            var town=sites[0];
            double x=town.East,z=town.North,lat=x/Radius,lon=z/Radius;
            float y=town.Height;
            WorldClimate.Day Read(double t) => WorldClimate.DayAt(World,lat,lon,y,t);
            var days=new WorldClimate.Day[3];
            double noon=Read(0).Sunrise+Read(0).Length*1.25;
            for(int i=0;i<days.Length;i++)
            {
                double sunset=noon+Read(noon).Sunset;
                var sky=Read(sunset);
                sunset+=sky.Sunset-(sky.Sunlit?0:sky.Length);
                days[i]=Read(sunset+2400);
                noon=sunset+sky.Length*.75;
            }
            // Keep one offset between the weather and solar clocks for all three shots.
            double lead=0;
            while(town.Rained(days[0],lead) || !town.Rained(days[1],lead) || town.Rained(days[2],lead))
            {
                lead+=SolarSystem.DayOf(Ochre);
                if(lead>5e8) throw new InvalidOperationException("No isolated rain at the bed");
            }
            game.Local.ManualEntry((x+44)/Radius,lon,y+2,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var field=game.weather.GetComponent<FloraField>();
            field.enabled=false;
            var lamp=UnityEngine.Object.Instantiate(Part<Light>(game.Tools,"beam"),game.eyes.transform);
            lamp.transform.localPosition=new Vector3(.10f,-.04f,.04f);
            lamp.transform.localRotation=Quaternion.identity;
            lamp.enabled=true;
            lamp.gameObject.SetActive(true);
            lamp.intensity=25;
            var turn=Quaternion.Inverse(game.Rotation);
            var target=Place(x,z,y);
            var eye=target+turn*new Vector3(0,1.55f,-2.4f);
            game.eyes.fieldOfView=49;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,turn*Vector3.up));
            for(int i=0;i<days.Length;i++)
            {
                var day=days[i];
                BinarySystem.Reset(day.Epoch);
                Set("Sun",SolarSystem.Observe(game));
                game.weather.Airflow.Seek((float)(day.Epoch+lead),y,Point(lat,lon));
                for(int k=0;k<240 || UnityEditor.ShaderUtil.anythingCompiling;k++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(true);
                    yield return Frames(1);
                }
                var late=Read(day.Epoch+1800);
                var morning=Read(day.Epoch+day.Sunrise+3600);
                if(town.Rained(late,lead)!=(i==1) || PanewortPlant.Opening((morning.Length-morning.Sunrise)/3600)>0)
                    throw new InvalidOperationException("Late arrival or morning bloom mismatch");
                var guest=new DuskflakeSwarm(town,field.tread);
                guest.Evening(late.Epoch,late.Epoch+lead);
                while(!guest.Scan(1000)) { }
                field.CheckFlowers(guest,day,i==1);
                Save(i==0?"panewort-1-dry":i==1?"panewort-2-rain":"panewort-3-dry");
            }
            UnityEngine.Object.Destroy(lamp.gameObject);
            field.enabled=true;
            game.enabled=true;
        }

        [LookView("panewort-bed")]
        static IEnumerator BedNear(Vector3 spot,Vector3 light) => BedSite(0,"",false);

        [LookView("panewort-bed-south")]
        static IEnumerator BedSouth(Vector3 spot,Vector3 light) => BedSite(1,"-south",false);

        [LookView("panewort-bed-cost")]
        static IEnumerator BedCost(Vector3 spot,Vector3 light) => BedSite(0,"",true);

        [LookView("panewort-lamp")]
        static IEnumerator BedLamp(Vector3 spot,Vector3 light) => BedSite(0,"",false,true);

        [LookView("panewort-room")]
        static IEnumerator BedRoom(Vector3 spot,Vector3 light) => BedSite(0,"",false,room:true);

        [LookView("panewort-shaft")]
        static IEnumerator BedShaft(Vector3 spot,Vector3 light) => BedSite(0,"",false,false,true);

        static IEnumerator BedSite(int skip,string suffix,bool measure,bool night=false,bool dig=false,bool room=false)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            World=Ochre;
            var sites=new List<LifeTown>();
            foreach(var (e,n) in new[]{(-1170155d,2025325.2),(-633423.7,1236344.6),(536359.2,-3086461.1)})
            {
                while(!LifeTown.Around(e,n,100,sites)) yield return Frames(1);
                Debug.Log($"LOOK town {e} {n} found {sites.Count} judge {LifeTown.Judge(e,n,out _)} seed {Seed(World)} world {World}");
                if(sites.Count==1 && skip--==0) break;
                sites.Clear();
            }
            if(sites.Count!=1) throw new InvalidOperationException("No recorded towns in this world");
            double x=sites[0].East,z=sites[0].North;
            if(!TryLand(x,z,out float deck,out _)) throw new InvalidOperationException("Missing town ground");
            float ground=deck+LandingGear.Feet[0].y;
            var day=WorldClimate.DayAt(World,x/Radius,z/Radius,ground,0);
            game.Local.ManualEntry((x+44)/Radius,z/Radius,ground+2,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var field=game.weather.GetComponent<FloraField>();
            field.enabled=false;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var target=Place(x,z,ground);
            game.eyes.fieldOfView=49;
            var times=room?new[]{("noon",day.Length/14400)}:night?new[]{("night",29d)}:dig?new[]{("morning",4d)}:new[]{("dawn",-.4),("morning",2.4),("noon",12.5)};
            foreach(var (label,hours) in times)
            {
                if(measure && label!="noon") continue;
                BinarySystem.Reset(day.Sunrise+hours*3600);
                Set("Sun",SolarSystem.Observe(game));
                var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,up).normalized;
                void Aim(float back,float above)
                {
                    var eye=target-sun*back+up*above;
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
                }
                IEnumerator Run(int frames)
                {
                    for(int k=0;k<frames || UnityEditor.ShaderUtil.anythingCompiling;k++)
                    {
                        game.weather.Simulate(game,1f/60);
                        field.Refresh(true);
                        yield return Frames(1);
                    }
                }
                if(night) Aim(1.8f,1.55f);
                else Aim(30,4);
                yield return Run(120);
                // The clock jumped, so the first maps may hold the snow of another hour.
                var snow=game.weather.Snow;
                for(int k=0;!snow.SettleMaps();k++)
                {
                    if(k>=1800) throw new TimeoutException("Snow maps still pending");
                    yield return Frames(1);
                }
                yield return Run(120);
                var hour=WorldClimate.DayAt(World,x/Radius,z/Radius,ground,BinarySystem.Time);
                Debug.Log($"LOOK bed{suffix} {label} snow {snow.On(x,z,ground,Vector3.up).depth:F3}, ground {hour.Now:F1} C, day {hour.Low:F1} to {hour.High:F1}, plant {PanewortPlant.State(hour.Now)}");
                field.CheckBed();
                if(night)
                {
                    var eye=game.eyes.transform;
                    var lamp=UnityEngine.Object.Instantiate(Part<Light>(game.Tools,"beam"),eye);
                    lamp.gameObject.SetActive(true);
                    lamp.enabled=true;
                    foreach(bool side in new[]{false,true})
                    {
                        var source=side?target+eye.right*1.8f+up*1.55f:eye.position+eye.right*.16f-eye.up*.12f;
                        lamp.transform.SetPositionAndRotation(source,Quaternion.LookRotation(target-source,up));
                        lamp.intensity=3.2f*(target-source).sqrMagnitude;
                        yield return Run(90);
                        Save(side?"panewort-side":"panewort-lamp");
                    }
                    UnityEngine.Object.Destroy(lamp.gameObject);
                    break;
                }
                if(measure)
                {
                    Debug.Log($"LOOK bed noon 30m triangles {field.BedTriangles()}");
                    yield return MeasurePanewort(field.SubmitBed);
                    Aim(1.25f,1.55f);
                    yield return Run(120);
                    Debug.Log($"LOOK bed noon 2m triangles {field.BedTriangles()}");
                    yield return MeasurePanewort(field.SubmitBed);
                    break;
                }
                if(room)
                {
                    var saved=GroundLog.Capture();
                    try
                    {
                        var (e,n,y)=field.ShaftSite();
                        var eye=Place(e,n-2.7,y-1.8f);
                        game.eyes.fieldOfView=69;
                        game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(Place(e,n+.3,y-2.15f)-eye,up));
                        field.RoomLight("bare");
                        // Old saves retain a roof in loose sand. New strokes slump to the surface.
                        field.RoomCut(e,y-1.86f,n-3,1.27f,5);
                        yield return Run(320);
                        field.RoomLight("cups");
                        Save("panewort-room-cups");
                        field.OpenCups();
                        yield return Run(320);
                        field.RoomLight("open");
                        Save("panewort-room-open");
                        BinarySystem.Reset(day.Sunrise+.75*day.Length);
                        Set("Sun",SolarSystem.Observe(game));
                        yield return Run(60);
                        field.RoomLight("night");
                    }
                    finally { GroundLog.Restore(saved); }
                    break;
                }
                if(dig)
                {
                    var saved=GroundLog.Capture();
                    try
                    {
                        // Beside the plant on the side of the sun, so the sand runs from it into the light.
                        var (e,n,y)=field.ShaftSite();
                        var way=game.Rotation*sun;
                        void Bore(float aside,float down,float radius)
                        {
                            var at=new Unity.Mathematics.double3(e+way.x*aside,y-down,n+way.z*aside);
                            if(!GroundLedger.Submit(new GroundChange(GroundKind.Dig,GroundForm.Round,at,default,radius,0,(uint)game.EcologyTime)))
                                throw new InvalidOperationException("Dig rejected");
                        }
                        void Look(float back,float above,float low)
                        {
                            var foot=Place(e,n,y)-up*low;
                            var eye=foot+Quaternion.AngleAxis(24,up)*sun*back+up*above;
                            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(foot-eye,up));
                        }
                        Bore(.75f,.60f,.40f);
                        Look(1.5f,.75f,.25f);
                        yield return Run(260);
                        field.CheckShafts(false);
                        Save("panewort-shaft-side");
                        Look(3.6f,2.0f,.25f);
                        yield return Run(40);
                        Save("panewort-shaft-pit");
                        Bore(.10f,.25f,.14f);
                        yield return Run(260);
                        BinarySystem.Reset(BinarySystem.Time+3600);
                        Set("Sun",SolarSystem.Observe(game));
                        Look(1.5f,.75f,.25f);
                        yield return Run(120);
                        field.CheckShafts(true);
                        Save("panewort-shaft-cut");
                    }
                    finally { GroundLog.Restore(saved); }
                    break;
                }
                foreach(var (name,back,above) in new[]{("30m",29.6f,10.9f),("2m",1.25f,1.55f)})
                {
                    Aim(back,above);
                    yield return Run(30);
                    Debug.Log($"LOOK bed{suffix} {label} {name} triangles {field.BedTriangles()}");
                    Save($"panewort{suffix}-{label}-{name}");
                }
            }
            field.enabled=true;
            game.enabled=true;
        }

        [LookView("panewort")]
        static IEnumerator Panewort(Vector3 spot,Vector3 light) => PanewortSite(false);

        [LookView("panewort-cost")]
        static IEnumerator PanewortCost(Vector3 spot,Vector3 light) => PanewortSite(true);

        static IEnumerator PanewortSite(bool measure)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            World=Ochre;
            // In the first town, as beds stand in the sand sea only. Its own plants stay away.
            var field=game.weather.GetComponent<FloraField>();
            field.enabled=false;
            const double x=-1170155,z=2025325.2;
            if(!TryLand(x,z,out float deck,out _)) throw new InvalidOperationException("Missing sand");
            float ground=deck+LandingGear.Feet[0].y;
            var day=WorldClimate.DayAt(World,x/Radius,z/Radius,ground,0);
            BinarySystem.Reset(day.Sunrise);
            game.Local.ManualEntry((x+24)/Radius,z/Radius,ground+2,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var turn=Quaternion.Inverse(game.Rotation);
            var lamp=UnityEngine.Object.Instantiate(Part<Light>(game.Tools,"beam"),game.eyes.transform);
            lamp.transform.localPosition=new Vector3(.10f,-.04f,.04f);
            lamp.transform.localRotation=Quaternion.identity;
            var material=PanewortPlant.Paint(game.weather.Rock,out var quartz);
            var draw=new RenderParams(material) {layer=Sightlines.Landscape,receiveShadows=true,
                shadowCastingMode=ShadowCastingMode.Off,lightProbeUsage=LightProbeUsage.Off};
            var cast=draw;
            cast.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
            var hem=PanewortPlant.Edge(material);
            var fade=draw;
            fade.material=hem;
            var batches=new List<(Mesh skirt,Mesh pane,Mesh shade,List<Matrix4x4> poses)>();
            var flower=FloraGeometry.PaneStalk(false);
            var flowers=new List<Matrix4x4>();
            const int forms=PanewortPlant.Largest+1;
            for(int i=0;i<forms*2;i++)
                batches.Add((FloraGeometry.Panewort(i%forms,false,i>=forms),
                    FloraGeometry.Panewort(i%forms,true,i>=forms),FloraGeometry.PanewortShade(i%forms),new List<Matrix4x4>()));
            // Four per square metre, one flowering individual per fifty.
            for(int i=0;i<1000;i++)
            {
                int col=i%40-20,row=i/40-(measure?12:2);
                bool centre=col==0 && row==0;
                uint seed=SiteSeed(World,col,row);
                double e=x+col*.5+(centre?0:.26*(Hash(seed)-.5));
                double n=z+row*.5+(centre?0:.26*(Hash(seed+1)-.5));
                if(!TryLand(e,n,out float bed,out var up)) throw new InvalidOperationException("Missing pan");
                var pos=Place(e,n,bed+LandingGear.Feet[0].y);
                var rotation=turn*Quaternion.FromToRotation(Vector3.up,up)*Quaternion.AngleAxis(360*Hash(seed+2),Vector3.up);
                int form=i%50==0?PanewortPlant.Largest:Mathf.Min(9,(int)(10*Hash(seed+3)));
                bool far=(e-x)*(e-x)+(n-z)*(n-z)>36;
                var pose=Matrix4x4.TRS(pos,rotation,Vector3.one);
                batches[form+(far?forms:0)].poses.Add(pose);
                if(form==PanewortPlant.Largest) flowers.Add(pose);
            }
            long triangles=flower.GetIndexCount(0)/3*flowers.Count,shades=triangles;
            int close=0;
            foreach(var (skirt,pane,shade,poses) in batches)
            {
                triangles+=(skirt.GetIndexCount(0)+skirt.GetIndexCount(1)+pane.GetIndexCount(0))/3*poses.Count;
                shades+=shade.GetIndexCount(0)/3*poses.Count;
                if(pane.GetIndexCount(0)>300) close+=poses.Count;
            }
            Debug.Log($"LOOK Panewort 1000 plants, {close} detailed, {triangles} triangles, {shades} more in each shadow map, cellar {day.Mean:F2}");
            void Draw()
            {
                Graphics.RenderMeshInstanced(draw,flower,0,flowers);
                Graphics.RenderMeshInstanced(cast,flower,0,flowers);
                foreach(var (skirt,pane,shade,poses) in batches)
                {
                    if(poses.Count==0) continue;
                    Graphics.RenderMeshInstanced(draw,skirt,0,poses);
                    Graphics.RenderMeshInstanced(draw,pane,0,poses);
                    Graphics.RenderMeshInstanced(fade,skirt,1,poses);
                    Graphics.RenderMeshInstanced(cast,shade,0,poses);
                }
            }
            foreach(var (label,hour) in new[]{("frost",.8),("morning",5d),("noon",12.5),("evening",24.5)})
            {
                if(measure && label!="noon") continue;
                double time=day.Sunrise+3600*hour;
                BinarySystem.Reset(time);
                Set("Sun",SolarSystem.Observe(game));
                float temp=WorldClimate.Celsius(World,x/Radius,z/Radius,ground,ground,time);
                var state=PanewortPlant.State(temp);
                float opening=PanewortPlant.Opening(hour);
                foreach(var paint in new[]{material,hem})
                {
                    paint.SetVector("_PupilFrost",new Vector4(state.x,state.y,0,0));
                    paint.SetFloat("_Opening",opening);
                }
                Debug.Log($"LOOK Panewort {label} {temp:F2} C pupil {state.x} frost {state.y} flower {opening}");
                lamp.gameObject.SetActive(label=="frost" || label=="evening");
                foreach(bool low in new[]{false,true})
                {
                    using var probe=low?new SeenGround():null;
                    lamp.intensity=low?.55f:8;
                    var eye=measure?Place(x,z-.1,ground+14):Place(x,z-(low?.32:1.25),ground+(low?.5f:1.65f));
                    var target=Place(x,z+(low?.025:1.15),ground);
                    game.eyes.fieldOfView=measure?60:low?35:53;
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,turn*Vector3.up));
                    for(int k=0;k<120 || UnityEditor.ShaderUtil.anythingCompiling;k++)
                    {
                        game.weather.Simulate(game,1f/60);
                        Draw();
                        yield return Frames(1);
                    }
                    if(measure)
                    {
                        yield return MeasurePanewort(Draw);
                        break;
                    }
                    if(low)
                    {
                        // Form 10 stands 15 mm above bare ground. In deep
                        // powder only the ground should remain in camera depth.
                        float top=0;
                        foreach(var p in probe.Read())
                        {
                            var (e,n)=Under(p);
                            if(Math.Abs(e-x)>.02 || Math.Abs(n-z)>.02) continue;
                            if(TryFloor(e,n,out float floor)) top=Mathf.Max(top,HeightOf(p)-floor);
                        }
                        float powder=SnowField.Powder*game.weather.Snow.On(x,z,ground,Vector3.up).depth;
                        Debug.Log($"LOOK Panewort {label} dome {top*1000:F2} mm, powder {powder*1000:F2} mm");
                        if(top>.017f || (powder<.006f && top<.011f-powder))
                            throw new InvalidOperationException("Unexpected Panewort height in camera depth");
                        if(powder>=.015f && top>.002f)
                            throw new InvalidOperationException("Panewort visible above deep snow");
                    }
                    Save("panewort-"+label+(low?"-low":"-standing"));
                }
            }
            foreach(var (skirt,pane,shade,_) in batches)
            {
                UnityEngine.Object.Destroy(skirt);
                UnityEngine.Object.Destroy(pane);
                UnityEngine.Object.Destroy(shade);
            }
            UnityEngine.Object.Destroy(flower);
            UnityEngine.Object.Destroy(material);
            UnityEngine.Object.Destroy(hem);
            UnityEngine.Object.Destroy(quartz);
            UnityEngine.Object.Destroy(lamp.gameObject);
            field.enabled=true;
            game.enabled=true;
        }

        static IEnumerator MeasurePanewort(Action draw)
        {
            var cpu=new List<double>();
            var gpu=new[]{new List<double>(),new List<double>()};
            var timing=new FrameTiming[1];
            for(int i=0;i<480;i++)
            {
                game.weather.Simulate(game,1f/60);
                int arm=i/60%2;
                if(arm==0)
                {
                    double start=Worked;
                    draw();
                    cpu.Add(Worked-start);
                }
                FrameTimingManager.CaptureFrameTimings();
                yield return Frames(1);
                if(i%60>=12 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                    gpu[arm].Add(timing[0].gpuFrameTime);
            }
            double Median(List<double> samples)
            {
                samples.Sort();
                return samples.Count==0?double.NaN:samples[samples.Count/2];
            }
            Debug.Log($"LOOK Panewort median submission {Median(cpu):F3} ms, GPU with {Median(gpu[0]):F3} without {Median(gpu[1]):F3} ms");
        }
    }
}
