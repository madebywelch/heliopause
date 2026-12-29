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
            const double x=1317647.298,z=-2734484.929;
            if(!TryLand(x,z,out float deck,out _)) throw new InvalidOperationException("Missing rim A");
            float ground=deck+LandingGear.Feet[0].y;
            var day=WorldClimate.DayAt(World,x/Radius,z/Radius,ground,0);
            BinarySystem.Reset(day.Sunrise);
            game.Local.ManualEntry((x+24)/Radius,z/Radius,ground+2,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var turn=Quaternion.Inverse(game.Rotation);
            var lamp=UnityEngine.Object.Instantiate(Part<Light>(game.Tools,"beam"),game.eyes.transform);
            lamp.transform.localPosition=new Vector3(.10f,-.04f,.04f);
            lamp.transform.localRotation=Quaternion.identity;
            var material=new Material(Resources.Load<Shader>("FloraPanewort")) {enableInstancing=true};
            var quartz=PanewortPlant.Grains();
            material.SetTexture("_Quartz",quartz);
            var draw=new RenderParams(material) {layer=Sightlines.Landscape,receiveShadows=true,
                shadowCastingMode=ShadowCastingMode.Off,lightProbeUsage=LightProbeUsage.Off};
            var batches=new List<(Mesh skirt,Mesh pane,List<Matrix4x4> poses)>();
            const int forms=PanewortPlant.Flower+1;
            for(int i=0;i<forms*2;i++)
                batches.Add((FloraGeometry.Panewort(i%forms,false,i>=forms),
                    FloraGeometry.Panewort(i%forms,true,i>=forms),new List<Matrix4x4>()));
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
                int form=i%50==0?PanewortPlant.Flower:Mathf.Min(9,(int)(10*Hash(seed+3)));
                bool far=(e-x)*(e-x)+(n-z)*(n-z)>36;
                batches[form+(far?forms:0)].poses.Add(Matrix4x4.TRS(pos,rotation,Vector3.one));
            }
            long triangles=0;
            int close=0;
            foreach(var (skirt,pane,poses) in batches)
            {
                triangles+=(skirt.GetIndexCount(0)+pane.GetIndexCount(0))/3*poses.Count;
                if(pane.GetIndexCount(0)>300) close+=poses.Count;
            }
            Debug.Log($"LOOK Panewort 1000 plants, {close} detailed, {triangles} triangles, cellar {day.Mean:F2}");
            void Draw()
            {
                foreach(var (skirt,pane,poses) in batches)
                {
                    if(poses.Count==0) continue;
                    Graphics.RenderMeshInstanced(draw,skirt,0,poses);
                    Graphics.RenderMeshInstanced(draw,pane,0,poses);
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
                material.SetVector("_PupilFrost",new Vector4(state.x,state.y,0,0));
                material.SetFloat("_Opening",opening);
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
                        // The centre plant is form 10. The tip of its dome
                        // must stand 15 mm above the published triangle.
                        float top=0;
                        foreach(var p in probe.Read())
                        {
                            var (e,n)=Under(p);
                            if(Math.Abs(e-x)>.02 || Math.Abs(n-z)>.02) continue;
                            if(TryFloor(e,n,out float floor)) top=Mathf.Max(top,HeightOf(p)-floor);
                        }
                        Debug.Log($"LOOK Panewort {label} dome {top*1000:F2} mm");
                        if(top<.011f || top>.017f) throw new InvalidOperationException("Panewort missing from camera depth");
                    }
                    Save("panewort-"+label+(low?"-low":"-standing"));
                }
            }
            foreach(var (skirt,pane,_) in batches)
            {
                UnityEngine.Object.Destroy(skirt);
                UnityEngine.Object.Destroy(pane);
            }
            UnityEngine.Object.Destroy(material);
            UnityEngine.Object.Destroy(quartz);
            UnityEngine.Object.Destroy(lamp.gameObject);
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
