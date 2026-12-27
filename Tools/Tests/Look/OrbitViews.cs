using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // Every world seen from the climb, orbit, a warp approach, the star map and
    // the title. Reads scene light ahead of bloom, which hides a broken planet
    // in a halo, and fails on black, blown out or non-finite pixels.
    public static partial class LookViews
    {
        static readonly double[] Heights={5000,15000,20000,25000,60000,300000,1500000,3500000};

        // The planet as the ship sees it: direction to its centre, sine of its
        // angular radius and the way to the sun, all in ship axes.
        struct Globe
        {
            public Vector3 centre, sun;
            public double sine;
        }

        struct Reading
        {
            public int bad, lit, black;
            public float day, night, mean, hot;
        }

        sealed class SceneLight : ScriptableRenderPass
        {
            public const int Width=320, Height=180;
            public Color[] pixels;

            public SceneLight() => renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing;

            sealed class Data { public TextureHandle texture; public SceneLight owner; }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var small=graph.CreateTexture(new TextureDesc(Width,Height)
                    { format=GraphicsFormat.R32G32B32A32_SFloat, name="Scene light samples" });
                graph.AddBlitPass(frame.Get<UniversalResourceData>().activeColorTexture,small,Vector2.one,Vector2.zero,
                    passName:"Scene light");
                using var builder=graph.AddUnsafePass<Data>("Read scene light",out var data);
                data.texture=small;
                data.owner=this;
                builder.UseTexture(small,AccessFlags.Read);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data data,UnsafeGraphContext context) =>
                {
                    var owner=data.owner;
                    context.cmd.RequestAsyncReadback((Texture)data.texture,0,done => {
                        if(done.hasError) throw new InvalidOperationException("Scene light readback failed");
                        owner.pixels=done.GetData<Color>().ToArray();
                    });
                });
            }
        }

        static float Luminance(Color c) => .2126f*c.r+.7152f*c.g+.0722f*c.b;

        static bool Finite(Color c) => float.IsFinite(c.r) && float.IsFinite(c.g) && float.IsFinite(c.b);

        static void Set(string property,object value) => typeof(Expedition).GetProperty(property).SetValue(game,value);

        static void Expect(bool passed,string label)
        {
            if(!passed) Debug.LogError("LOOK FAILED "+label);
        }

        static Vector3 Sunlight(int world) => SolarSystem.AtWorld(world,BinarySystem.Time).PlanetDirection;

        // Hand the ship to whichever flight model owns this height.
        static void Station(int world,Vector3 up,double height)
        {
            OceanWorld.World=world;
            double latitude=Math.Asin(up.x), longitude=Math.Atan2(up.z,up.y);
            bool orbit=height>=Squall.AtmosphereTop;
            game.Local.ManualEntry(latitude,longitude,height,Vector3.zero);
            if(orbit) Set("Path",game.Local.Exit());
            Set("InOrbit",orbit);
            if(!orbit) game.Route.LeaveOrbit();
            game.StopTurn(Quaternion.identity);
        }

        static Globe Below()
        {
            var turn=Quaternion.Inverse(game.Rotation);
            double height=game.InOrbit ? game.Path.Altitude : game.Local.Position.y;
            return new Globe { centre=turn*Vector3.down, sun=turn*SolarSystem.Observe(game).Direction,
                sine=OceanWorld.Radius/(OceanWorld.Radius+height) };
        }

        static IEnumerator Read(Globe globe,Action<Reading> result)
        {
            var pass=new SceneLight();
            void Begin(ScriptableRenderContext context,Camera camera)
            {
                if(camera==game.eyes) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
            }
            // Unity draws flat stand-ins while a variant compiles.
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            RenderPipelineManager.beginCameraRendering+=Begin;
            yield return Frames(1);
            RenderPipelineManager.beginCameraRendering-=Begin;
            for(int i=0;i<60 && pass.pixels==null;i++) yield return Frames(1);
            if(pass.pixels==null) throw new InvalidOperationException("No scene light arrived");
            var light=new Reading();
            int nights=0;
            double range=1/globe.sine;
            for(int i=0;i<pass.pixels.Length;i++)
            {
                var c=pass.pixels[i];
                if(!Finite(c)) { light.bad++; continue; }
                float y=Luminance(c);
                light.mean+=y;
                if(y>2) light.hot++;
                var ray=game.eyes.ViewportPointToRay(new Vector3((i%SceneLight.Width+.5f)/SceneLight.Width,
                    (i/SceneLight.Width+.5f)/SceneLight.Height)).direction;
                double cosine=Vector3.Dot(ray,globe.centre), inside=1-range*range*(1-cosine*cosine);
                // Leave the limb to the eye.
                if(cosine<=0 || inside<.04) continue;
                var normal=ray*(float)(range*cosine-Math.Sqrt(inside))-globe.centre*(float)range;
                float elevation=Vector3.Dot(normal,globe.sun);
                if(elevation>.3f) { light.lit++; light.day+=y; if(y<.012f) light.black++; }
                else if(elevation<-.3f) { nights++; light.night+=y; }
            }
            light.mean/=pass.pixels.Length;
            light.hot/=pass.pixels.Length;
            light.day/=Mathf.Max(1,light.lit);
            light.night/=Mathf.Max(1,nights);
            result(light);
        }

        // The cube every hull panel mirrors.
        static (int bad,float mean,float peak) SkyCube()
        {
            if(RenderSettings.customReflectionTexture is not RenderTexture cube) return default;
            var descriptor=cube.descriptor;
            descriptor.dimension=TextureDimension.Tex2D;
            descriptor.useMipMap=descriptor.autoGenerateMips=false;
            descriptor.volumeDepth=1;
            var face=RenderTexture.GetTemporary(descriptor);
            var image=new Texture2D(cube.width,cube.width,TextureFormat.RGBAFloat,false,true);
            var prior=RenderTexture.active;
            int bad=0,count=0;
            float mean=0,peak=0;
            for(int i=0;i<6;i++)
            {
                Graphics.CopyTexture(cube,i,0,face,0,0);
                RenderTexture.active=face;
                image.ReadPixels(new Rect(0,0,cube.width,cube.width),0,0);
                foreach(var c in image.GetPixels())
                {
                    if(!Finite(c)) { bad++; continue; }
                    mean+=Luminance(c);
                    peak=Mathf.Max(peak,Luminance(c));
                    count++;
                }
            }
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(face);
            UnityEngine.Object.Destroy(image);
            return (bad,mean/Mathf.Max(1,count),peak);
        }

        static string Report(string label,Reading l) => FormattableString.Invariant(
            $"LOOK {label} bad={l.bad} lit={l.lit} day={l.day:F3} black={l.black} night={l.night:F4} mean={l.mean:F3} hot={l.hot:F4} ev={game.eyes.GetComponent<CameraResponse>()?.ExposureEV:F2}");

        // Clear of the hull, over the sunward half of whatever is in view.
        static void Overlook(Globe globe)
        {
            var sunward=Vector3.ProjectOnPlane(globe.sun,globe.centre).normalized;
            float tilt=.7f*(float)Math.Asin(globe.sine);
            game.eyes.transform.SetPositionAndRotation(globe.centre*40,
                Quaternion.LookRotation(globe.centre*Mathf.Cos(tilt)+sunward*Mathf.Sin(tilt),-globe.centre+sunward*.01f));
            game.eyes.fieldOfView=60;
        }

        static IEnumerator Planet(string label,Globe globe,bool day,bool save)
        {
            game.enabled=false;
            float fov=game.eyes.fieldOfView;
            Overlook(globe);
            yield return Frames(6);
            var light=default(Reading);
            yield return Read(globe,l => light=l);
            if(save) Save(label);
            Debug.Log(Report(label,light));
            Expect(light.bad==0,label+" has non-finite pixels");
            if(day) Expect(light.lit>400 && light.day is >.04f and <3 && light.black<light.lit*.02f,label+" daylight");
            else Expect(light.night<.2f,label+" night side");
            game.eyes.fieldOfView=fov;
            game.enabled=true;
            last=light;
        }
        static Reading last;

        static IEnumerator Hull(string label)
        {
            var light=default(Reading);
            yield return Read(Below(),l => light=l);
            Save(label);
            var (bad,mean,peak)=SkyCube();
            Debug.Log(Report(label,light)+FormattableString.Invariant($" cube={mean:F3} peak={peak:F2} cubeBad={bad}"));
            Expect(light.bad==0 && bad==0,label+" has non-finite pixels");
            Expect(mean<1.5f,label+" reflects a blown out sky");
        }

        // From above and behind, with the planet filling the space below. The
        // sky cube needs these frames to follow the ship.
        static IEnumerator Chase()
        {
            Set("Exterior",true);
            typeof(Expedition).GetField("elevation",Instance).SetValue(game,62f);
            typeof(Expedition).GetField("azimuth",Instance).SetValue(game,-27f);
            yield return Frames(45);
        }

        static IEnumerator Altitudes(int world,bool day)
        {
            var sun=Sunlight(world);
            var up=Vector3.Slerp(sun,Vector3.Cross(sun,Vector3.right).normalized,.39f)*(day ? 1 : -1);
            string site=OceanWorld.Name(world).ToLowerInvariant()+(day ? "-day-" : "-night-");
            foreach(double height in Heights)
            {
                string label=site+height*.001;
                Station(world,up,height);
                yield return Chase();
                yield return Hull("chase-"+label);
                Set("Exterior",false);
                game.StopTurn(Quaternion.Euler(52,0,0));
                yield return Frames(30);
                yield return Hull("helm-"+label);
                game.StopTurn(Quaternion.identity);
                yield return Frames(2);
                yield return Planet("globe-"+label,Below(),day,true);
            }
        }

        // One ascent in small steps. Leaving the cloud deck brightens the ground at
        // once, but above it no step may change the planet abruptly.
        static IEnumerator Climb(int world)
        {
            var sun=Sunlight(world);
            var up=Vector3.Slerp(sun,Vector3.Cross(sun,Vector3.right).normalized,.39f);
            float before=0;
            for(double height=1500;height<400000;height*=1.12)
            {
                Station(world,up,height);
                yield return Frames(8);
                string label="climb-"+OceanWorld.Name(world).ToLowerInvariant()+"-"+(height*.001).ToString("F1");
                yield return Planet(label,Below(),true,false);
                if(before>0 && height>8000) Expect(Mathf.Abs(Mathf.Log(last.day/before))<.3f,FormattableString.Invariant($"{label} jumps from {before:F3} to {last.day:F3}"));
                before=last.day;
            }
        }

        // The real field, from Vesper's orbit to the destination's.
        static IEnumerator Warp(int world)
        {
            var lane=new Transfer();
            OceanWorld.World=0;
            lane.Select(world);
            int i=0;
            for(;i<24;i++)
            {
                lane.Observe(new Orbit(i*Math.PI/12),Vector2.zero);
                if(lane.Clear && !lane.WaitRequired) break;
            }
            if(i==24) throw new InvalidOperationException("No open lane");
            var path=new Orbit(i*Math.PI/12);
            Set("Path",path);
            Set("InOrbit",true);
            game.Route.Select(world);
            yield return Frames(3);
            game.StopTurn(Quaternion.LookRotation(game.Route.Target));
            yield return Frames(2);
            if(!game.Route.Begin(game.Path,game.Rotation,1)) throw new InvalidOperationException("Warp refused");
            string name=OceanWorld.Name(world).ToLowerInvariant();
            foreach(float km in new[]{12000f,9000,7000,5000,3000,1500,600,250})
            {
                while(game.Route.Active && game.Route.DistanceKm>km) yield return Frames(1);
                if(!game.Route.Active) break;
                string label="warp-"+name+"-"+km;
                Time.captureDeltaTime=0;
                Time.timeScale=0;
                yield return Frames(20);
                yield return Hull(label);
                Time.timeScale=1;
                Time.captureDeltaTime=1f/30;
                var turn=Quaternion.Inverse(game.Rotation);
                var globe=new Globe { centre=turn*game.Route.Target, sun=turn*game.Path.Local(Sunlight(world)),
                    sine=Math.Sin(game.Route.TargetRadius*Mathf.Deg2Rad) };
                yield return Planet(label+"-globe",globe,false,true);
            }
            while(game.Route.Active) yield return Frames(1);
            Debug.Log($"LOOK arrived {OceanWorld.Name(OceanWorld.World)} at {game.Altitude:F0} m");
            Expect(game.InOrbit && OceanWorld.World==world,"warp reaches its destination");
            yield return Chase();
            yield return Hull("arrival-"+name);
            Set("Exterior",false);
            yield return Frames(2);
            yield return Planet("arrival-"+name+"-globe",Below(),true,true);
        }

        static IEnumerator Orbital()
        {
            deadline+=1800;
            game.GetComponent<Instruments>().enabled=true;
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                if(Wanted("orbit")) foreach(bool day in new[]{true,false}) yield return Altitudes(world,day);
                if(Wanted("orbit") || Wanted("orbit-climb")) yield return Climb(world);
            }
            if(Wanted("orbit") || Wanted("orbit-warp")) yield return Warp(1);
            // A press stays fresh until the next input update.
            Press(Key.M);
            yield return Frames(1);
            Press();
            yield return Frames(30);
            Expect(game.Map.Open,"star map opens");
            yield return Hull("star-map");
            Press(Key.M);
            yield return Frames(1);
            Press();
            Station(0,Vector3.Slerp(Sunlight(0),Vector3.Cross(Sunlight(0),Vector3.right).normalized,.39f),300000);
            game.OpenTitle();
            yield return Frames(60);
            yield return Hull("title");
        }
    }
}
