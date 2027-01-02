using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // The sky past the edges of the ship in fast flight, at each size that
    // RenderScale draws. Every picture is held against the same moment standing
    // still at full size, with nothing left of the frames before.
    // holes-ahead-88 flies the view "ahead" at 88 percent, holes-ahead at each
    // size, and holes runs them all.
    public static partial class LookViews
    {
        // Shot 0002 of the owner, build 0037: clouds missing in the shape of the
        // ship, 47 frames a second.
        // Metres from the first landing, since that is how its coast is laid out.
        const double ShotEast=2679.93, ShotNorth=40040.55, ShotEpoch=64.58161663264036;
        const float ShotHeight=620.0482177734375f, ShotWeather=66657.578125f;
        static readonly Quaternion ShotAttitude=new(-.18363218009471893f,.03215043991804123f,.009325172752141953f,.9824249148368835f);

        struct Pass
        {
            public string name;
            public float speed, climb, height; // metres a second along the bow and up, metres
            public float spin, head;           // degrees a second of the ship and of the pilot's head
            public float yaw;                  // where the head points at the end
            public float from, to;             // degrees of view when a lens zooms, or nought
            public bool outside, cloud;        // the chase camera, a place inside a deck of cloud
        }

        static readonly Pass[] Passes=
        {
            new() { name="ahead", speed=585, climb=198, height=ShotHeight },
            new() { name="hover", height=ShotHeight },
            new() { name="slow", speed=100, height=ShotHeight },
            new() { name="cruise", speed=300, height=ShotHeight },
            new() { name="fast", speed=2000, height=ShotHeight },
            new() { name="side", speed=585, height=ShotHeight, yaw=62 },
            new() { name="spin", speed=300, height=ShotHeight, spin=75 },
            new() { name="glance", speed=585, height=ShotHeight, head=220, yaw=-35 },
            new() { name="zoom-in", height=ShotHeight, from=64, to=28 },
            new() { name="zoom-out", height=ShotHeight, from=28, to=64 },
            new() { name="climb", speed=420, climb=420, height=350, cloud=true },
            new() { name="dive", speed=420, climb=-420, height=350, cloud=true },
            new() { name="outside", speed=585, climb=198, height=ShotHeight, outside=true },
            new() { name="orbit", height=ShotHeight, head=90, outside=true }
        };

        static Color32[] Picture(string label)
        {
            Save(label);
            var image=new Texture2D(2,2,TextureFormat.RGB24,false);
            image.LoadImage(File.ReadAllBytes(Path.Combine(Folder,label+".png")));
            var pixels=image.GetPixels32();
            UnityEngine.Object.Destroy(image);
            return pixels;
        }

        // Missing or displaced clouds fill whole blocks. Grain and soft edges do not.
        static float Astray(Color32[] a,Color32[] b,out float worst,out float lit)
        {
            const int block=32;
            int width=game.eyes.pixelWidth, height=game.eyes.pixelHeight, off=0, bright=0, count=0;
            worst=0;
            for(int y=0;y+block<=height;y+=block)
            for(int x=0;x+block<=width;x+=block,count++)
            {
                float sum=0, blue=0;
                for(int v=0;v<block;v++)
                for(int u=0;u<block;u++)
                {
                    int i=(y+v)*width+x+u;
                    sum+=a[i].r-b[i].r+a[i].g-b[i].g+a[i].b-b[i].b;
                    blue+=b[i].b;
                }
                float error=Mathf.Abs(sum)/(3*block*block);
                worst=Mathf.Max(worst,error);
                if(error>12) off++;
                if(blue>110*block*block) bright++;
            }
            lit=(float)bright/count;
            return (float)off/count;
        }

        // Draw the last second at each size, the end of it again without a past,
        // and compare. pose takes the seconds left.
        static IEnumerator Compare(string name,Action<float> pose)
        {
            var pipeline=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var march=typeof(Weather).GetField("clouds",Instance).GetValue(game.weather);
            var drawn=march.GetType().GetField("rendered",Instance);
            foreach(int percent in new[]{100,88,70})
            {
                string label=$"holes-{name}-{percent}";
                if(Only!="holes" && !Wanted("holes-"+name) && !Wanted(label)) continue;
                RenderScale.Apply(pipeline,percent/100f);
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                for(int i=-60;i<=0;i++) { pose(i/60f); yield return Frames(1); }
                var live=Picture(label);
                RenderScale.Apply(pipeline,1);
                drawn.SetValue(march,-10);
                yield return Frames(50);
                float share=Astray(live,Picture(label+"-truth"),out float worst,out float lit);
                Debug.Log(FormattableString.Invariant($"LOOK {label} {100*share:F2}% of the picture strays from the still one, {worst:F0} steps at worst, {100*lit:F0}% is bright"));
                if(lit<.03f) Debug.LogError($"LOOK {label} shows no sky");
                if(share>.02f) Debug.LogError($"LOOK {label} the sky past the ship is not the sky that is there");
            }
        }

        static void Clock(float t,float altitude,double epoch=ShotEpoch,float weather=ShotWeather)
        {
            BinarySystem.Reset(epoch+t);
            game.weather.Airflow.Seek(weather+t,altitude,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            game.weather.Simulate(game,1e-4f);
        }

        static IEnumerator Holes()
        {
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            // On the ground the sky shows through the stern gate and over the bars.
            if(Only!="helm-valley" && game.CargoRamp!=null)
            {
                game.ToggleCargoRamp();
                for(int i=0;i<900 && game.CargoRamp.Progress<1;i++) yield return Frames(1);
                game.enabled=false;
                for(int i=0;i<400;i++) { Clock(0,0); yield return Frames(1); }
                var eye=game.Hull.Aft.Landing+Vector3.up*1.57f;
                yield return Compare("ramp",t=>{ Clock(t,0); game.eyes.transform.SetPositionAndRotation(eye,Quaternion.Euler(-4,180+25*Mathf.Sin(9*t),0)); });
                var root=game.Trike.Root;
                var stowed=(root.position,root.rotation);
                root.SetPositionAndRotation(Ground(new Vector3(17,0,-6))+Vector3.up*.02f,Quaternion.Euler(0,20,0));
                game.eyes.fieldOfView=62;
                yield return Compare("trike",t=>{ Clock(t,0); game.eyes.transform.SetPositionAndRotation(root.TransformPoint(0,1.636f,.07f),root.rotation*Quaternion.Euler(12,220*t,0)); });
                root.SetPositionAndRotation(stowed.position,stowed.rotation);
                game.enabled=true;
                game.ToggleCargoRamp();
                for(int i=0;i<900 && game.CargoRamp.Progress>0;i++) yield return Frames(1);
            }
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            game.HelmAction("Engine");
            yield return Frames(120);
            var (seat,look,lens)=(game.eyes.transform.position,game.eyes.transform.rotation,game.eyes.fieldOfView);
            game.enabled=false;
            if(Only=="helm-valley")
            {
                const double latitude=.12259502973062683, angle=-.878787364927462, epoch=243236.64543956364;
                const float bearing=-3.72131062f;
                float height=Height(latitude,angle)+178;
                var pipeline=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                RenderScale.Apply(pipeline,.88f);
                void ValleyPose(float t)
                {
                    float altitude=height+45*t;
                    var p=Along(latitude,angle,bearing,t*110);
                    game.Local.ManualEntry(p.latitude,p.angle,altitude,Vector3.zero);
                    game.StopTurn(Quaternion.Euler(-8,bearing*Mathf.Rad2Deg,0));
                    Clock(t,altitude,epoch,SkyClock);
                    game.eyes.transform.SetPositionAndRotation(seat,look);
                    game.eyes.fieldOfView=lens;
                }
                // Keep the recorded storm warmup and approach.
                for(int i=0;i<270;i++) { ValleyPose(-.6f); yield return Frames(1); }
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                for(int i=-36;i<=0;i++) { ValleyPose(i/60f); yield return Frames(1); }
                // Clock barely advances the arrival fade. Hold the final pose until
                // all six rings show this hour, then draw both scales from it.
                int waited=0;
                while(!game.weather.Snow.SettleMaps(waited))
                {
                    if(++waited>1800) throw new TimeoutException("Valley snow maps still pending");
                    yield return Frames(1);
                }
                Debug.Log($"LOOK helm-valley altitude={height:R} epoch={BinarySystem.Time:R} weather={game.weather.Airflow.Seconds:R} snow settled after {waited} frames");
                yield return Frames(48);
                Save("helm-valley-88");
                RenderScale.Apply(pipeline,1);
                yield return Frames(48);
                Save("helm-valley-100");
                yield break;
            }
            float course=ShotAttitude.eulerAngles.y*Mathf.Deg2Rad;
            var inside=Scout("in-cloud",.25f,.5f,75,(a,b,c)=>Forecast(a,b,9000,f=>f.Storm is >.18f and <.50f) && game.weather.Airflow.Front(a,b).Coverage>.9f);
            float deck=game.weather.Airflow.Front(inside.Latitude,inside.Angle).CloudBase;
            bool? before=null;
            foreach(var pass in Passes)
            {
                if(Only!="holes" && !Array.Exists(Only.Split(','),v=>v.StartsWith("holes-"+pass.name,StringComparison.Ordinal))) continue;
                if(pass.outside && !game.Exterior)
                {
                    // The body of the pilot comes into view with it, so this goes last.
                    game.enabled=true;
                    Press(Key.V);
                    yield return Frames(1);
                    Press();
                    yield return Frames(20);
                    (seat,look)=(game.eyes.transform.position,game.eyes.transform.rotation);
                    game.enabled=false;
                }
                void Pose(float t)
                {
                    var at=pass.cloud ? Along(inside.Latitude,inside.Angle,course,pass.speed*t) : Along(ShotEast/OceanWorld.Radius,ShotNorth/OceanWorld.Radius,course,pass.speed*t);
                    float height=(pass.cloud ? deck : 0)+pass.height;
                    game.Local.ManualEntry(at.latitude,at.angle,height+pass.climb*t,Vector3.zero);
                    game.StopTurn(Quaternion.Euler(0,pass.spin*t,0)*ShotAttitude);
                    if(pass.cloud) Clock(t,height,inside.Epoch,SkyClock); else Clock(t,height);
                    var turn=Quaternion.Euler(0,pass.yaw+pass.head*t,0);
                    game.eyes.transform.SetPositionAndRotation(pass.outside ? turn*seat : seat,turn*look);
                    game.eyes.fieldOfView=pass.to>0 ? Mathf.Lerp(pass.from,pass.to,1+t) : lens;
                }
                // The storms of a new place are looked up over many frames.
                for(int i=before==pass.cloud ? 60 : 400;i>0;i--) { Pose(-1); yield return Frames(1); }
                before=pass.cloud;
                yield return Compare(pass.name,Pose);
            }
        }
    }
}
