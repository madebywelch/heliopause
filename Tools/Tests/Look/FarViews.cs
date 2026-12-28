using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // The planet from far away. Every frame is taken without a past, because a
    // warp has none either.
    public static partial class LookViews
    {
        static Vector4 farDisc; // a planet as a warp leaves it, or nought
        static int farWorld;

        static void FarBegin()
        {
            deadline+=1800;
            game.enabled=false;
            Time.captureDeltaTime=1f/60;
            Set("Exterior",true);
            game.GetComponent<Instruments>().enabled=false;
        }

        // Above a latitude where the evening sun stands so many degrees high. The
        // camera is tilted away from straight down, turned from the sun's bearing.
        static void FarStand(int world,float latitude,float sunHeight,double height,float tilt,float bearing,float fov,bool disc)
        {
            const double deg=Math.PI/180;
            OceanWorld.World=world;
            Vector3 sun=Sunlight(world);
            double s=Math.Sin(latitude*deg), c=Math.Cos(latitude*deg), wide=Math.Sqrt(sun.y*sun.y+sun.z*sun.z);
            double turn=Math.Acos(Math.Clamp((Math.Sin(sunHeight*deg)-s*sun.x)/(c*wide),-1,1));
            double angle=Math.Atan2(sun.z,sun.y)+turn;
            var up=new Vector3((float)s,(float)(c*Math.Cos(angle)),(float)(c*Math.Sin(angle)));
            // A warp leaves the ship's own position behind in its parking orbit.
            Station(world,up,disc ? Math.Min(height,300000) : height);
            Set("Sun",SolarSystem.Observe(game));
            var light=game.Sun.Direction;
            farDisc=disc ? new Vector4(0,-1,0,(float)(OceanWorld.Radius/(OceanWorld.Radius+height))) : default;
            farWorld=world;
            var ahead=Quaternion.Euler(0,bearing,0)*new Vector3(light.x,0,light.z).normalized;
            float t=tilt*Mathf.Deg2Rad;
            game.eyes.transform.SetPositionAndRotation(new Vector3(0,-40,0),
                Quaternion.LookRotation(Vector3.down*Mathf.Cos(t)+ahead*Mathf.Sin(t),Vector3.up*Mathf.Sin(t)+ahead*Mathf.Cos(t)));
            game.eyes.fieldOfView=fov;
        }

        // Hold the share of the shell, or let the game choose with -1.
        static IEnumerator FarRest(int frames,float dt=1f/60,bool past=false,float share=-1)
        {
            var march=typeof(Weather).GetField("clouds",Instance);
            var last=typeof(CloudMarch).GetField("rendered",Instance);
            var far=typeof(CloudMarch).GetField("far",Instance);
            for(int i=0;i<frames;i++)
            {
                game.weather.Simulate(game,dt);
                if(march.GetValue(game.weather) is CloudMarch clouds)
                {
                    if(!past) last.SetValue(clouds,-10);
                    if(share>=0) { far.SetValue(clouds,share); Shader.SetGlobalFloat("_FarShare",share); }
                }
                if(farDisc.w>0)
                {
                    Shader.SetGlobalVector("_PlanetDeparture",farDisc);
                    var order=Shader.GetGlobalVector("_DiscOrder");
                    if((int)order.w!=farWorld) throw new InvalidOperationException("Another world is nearer");
                    Shader.SetGlobalFloat("_FarShare",1);
                }
                yield return Frames(1);
            }
        }

        // The editor shows one flat colour until a shader is built, and flat pictures
        // pass every check of noise.
        static IEnumerator FarWarm()
        {
            foreach(double height in new[]{48000.0,181000})
            {
                FarStand(0,30,22,height,50,20,60,false);
                for(int i=0;i<4;i++) { yield return FarRest(20,1f/60,true); while(ShaderUtil.anythingCompiling) yield return Frames(1); }
            }
        }

        // The owner's shot 3: the place, clock and camera that the game wrote
        // beside it. The planet was read off the limb, for the file kept the
        // orbit that the warp began in.
        static void FarOwner()
        {
            const double latitude=0.10168870563764455, longitude=0.339637831491204;
            OceanWorld.World=farWorld=0;
            BinarySystem.Reset(223.81771717779338);
            game.weather.Airflow.Seek(66816.8203125f,181326,OceanWorld.Point(latitude,longitude));
            game.Local.ManualEntry(latitude,longitude,181326.46875,Vector3.zero);
            Set("Path",game.Local.Exit());
            Set("InOrbit",true);
            game.StopTurn(new Quaternion(-0.6068982481956482f,0.23917192220687866f,0.19879600405693054f,0.7314037680625916f));
            Set("Sun",SolarSystem.Observe(game));
            game.eyes.transform.SetPositionAndRotation(new Vector3(-9.159296035766602f,-1.3853955268859863f,30.56822967529297f),
                new Quaternion(-0.005409936886280775f,0.9887362718582153f,0.03690332919359207f,0.14494630694389343f));
            game.eyes.fieldOfView=52;
            var middle=(game.Rotation*game.eyes.ViewportPointToRay(new Vector3(1686.8f/2576,1-899.1f/1270,1)).direction).normalized;
            farDisc=new Vector4(middle.x,middle.y,middle.z,Mathf.Sin(37.101f*Mathf.Deg2Rad));
        }

        // The light of a whole frame ahead of bloom and exposure, which would see
        // a part of the picture otherwise than the whole.
        sealed class FarFrame : ScriptableRenderPass
        {
            public Color[] pixels;
            public FarFrame() => renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing;

            sealed class Data { public TextureHandle texture; public FarFrame owner; }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var size=frame.Get<UniversalCameraData>().cameraTargetDescriptor;
                var copy=graph.CreateTexture(new TextureDesc(size.width,size.height) { format=GraphicsFormat.R32G32B32A32_SFloat, name="Far frame" });
                graph.AddBlitPass(frame.Get<UniversalResourceData>().activeColorTexture,copy,Vector2.one,Vector2.zero,passName:"Far frame");
                using var builder=graph.AddUnsafePass<Data>("Read far frame",out var data);
                data.texture=copy;
                data.owner=this;
                builder.UseTexture(copy,AccessFlags.Read);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data data,UnsafeGraphContext context) =>
                {
                    var owner=data.owner;
                    context.cmd.RequestAsyncReadback((Texture)data.texture,0,done => {
                        if(done.hasError) throw new InvalidOperationException("Far frame readback failed");
                        owner.pixels=done.GetData<Color>().ToArray();
                    });
                });
            }
        }

        // The sky alone. A hull so close, with its lamps, is another matter.
        static IEnumerator FarRead(Action<Color[]> result,bool past=false,float share=-1)
        {
            int seen=game.eyes.cullingMask;
            game.eyes.cullingMask=0;
            var pass=new FarFrame();
            void Begin(ScriptableRenderContext context,Camera camera)
            {
                if(camera==game.eyes) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
            }
            RenderPipelineManager.beginCameraRendering+=Begin;
            yield return FarRest(1,0,past,share);
            RenderPipelineManager.beginCameraRendering-=Begin;
            game.eyes.cullingMask=seen;
            for(int i=0;i<60 && pass.pixels==null;i++) yield return Frames(1);
            result(pass.pixels ?? throw new InvalidOperationException("No far frame"));
        }

        // As a screen would show it, from nought to 255.
        static Vector3 FarShown(Color c) => 255*new Vector3(Mathf.Sqrt(c.r/(1+c.r)),Mathf.Sqrt(c.g/(1+c.g)),Mathf.Sqrt(c.b/(1+c.b)));

        static void FarPaint(string label,Color[] light,int w,int h)
        {
            var image=new Texture2D(w,h,TextureFormat.RGB24,false);
            var shown=new Color32[w*h];
            for(int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                var c=FarShown(light[y*w+x]);
                shown[y*w+x]=new Color32((byte)c.x,(byte)c.y,(byte)c.z,255);
            }
            image.SetPixels32(shown);
            File.WriteAllBytes(Path.Combine(Folder,label+".png"),image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
        }

        // One frame against the same frame sampled densely: every part of it drawn
        // alone at so many times the size, several times over, and averaged. What
        // is noise or lost in one frame is not in the other.
        static IEnumerator FarAgainst(string label,float limit)
        {
            const int parts=4, rounds=6;
            var eyes=game.eyes;
            int w=eyes.pixelWidth/parts*parts, h=eyes.pixelHeight/parts*parts, wide=eyes.pixelWidth;
            Color[] one=null;
            yield return FarRest(1,0);
            Save("far-"+label);
            yield return FarRead(p => one=p);
            var dense=new Color[w*h];
            float fov=eyes.fieldOfView, top=Mathf.Tan(.5f*fov*Mathf.Deg2Rad), side=top*eyes.aspect;
            for(int y=0;y<parts;y++) for(int x=0;x<parts;x++)
            {
                // Its pixels are parts of the whole frame's, to the edge of its last block.
                // The frame is read back from its lowest row upwards.
                float left=-side+2*side*x*(w/parts)/wide, low=-top+2*top*y*(h/parts)/eyes.pixelHeight;
                eyes.fieldOfView=2*Mathf.Atan(top/parts)*Mathf.Rad2Deg;
                eyes.projectionMatrix=Matrix4x4.Frustum(eyes.nearClipPlane*left,eyes.nearClipPlane*(left+2*side/parts),
                    eyes.nearClipPlane*low,eyes.nearClipPlane*(low+2*top/parts),eyes.nearClipPlane,eyes.farClipPlane);
                for(int round=0;round<rounds;round++)
                {
                    Color[] part=null;
                    yield return FarRead(p => part=p);
                    for(int v=0;v<h;v++) for(int u=0;u<w;u++)
                        dense[(y*(h/parts)+v/parts)*w+x*(w/parts)+u/parts]+=part[v*wide+u]/(parts*parts*rounds);
                }
            }
            eyes.ResetProjectionMatrix();
            eyes.fieldOfView=fov;
            double error=0, cover=0, tone=0, tones=0;
            int n=0;
            for(int v=0;v<h;v++) for(int u=0;u<w;u++)
            {
                var truth=dense[v*w+u];
                if(Luminance(truth)<.004f) continue;
                error+=(FarShown(one[v*wide+u])-FarShown(truth)).sqrMagnitude/3;
                cover+=Luminance(one[v*wide+u])/Luminance(truth);
                float shade=FarShown(truth).y;
                tone+=shade; tones+=shade*shade;
                n++;
            }
            error=Math.Sqrt(error/Math.Max(1,n));
            FarPaint("far-"+label+"-dense",dense,w,h);
            Debug.Log(FormattableString.Invariant($"LOOK far {label}: one frame strays {error:F1} of 255 from the dense one, limit {limit:F0}, light {cover/Math.Max(1,n):F3}"));
            Expect(n>w*h/20 && error<limit,label+" needs more than one frame to settle");
            Expect(tones/n-tone*tone/((double)n*n)>25,label+" shows no planet");
        }

        // A frame later nothing may flicker: the clouds have drifted by a few
        // metres and a pixel is hundreds wide.
        static IEnumerator FarSteady(string label)
        {
            Color[] one=null, next=null;
            yield return FarRead(p => one=p);
            yield return FarRest(1);
            yield return FarRead(p => next=p);
            double sum=0;
            for(int i=0;i<one.Length;i++) sum+=(FarShown(one[i])-FarShown(next[i])).sqrMagnitude/3;
            sum=Math.Sqrt(sum/one.Length);
            Debug.Log(FormattableString.Invariant($"LOOK far {label}: {sum:F2} of 255 from one frame to the next"));
            Expect(sum<1.5,label+" flickers");
        }

        // The clouds seen from space must be the ones met below. Draw one view with
        // the march alone, which gathers its frames, and with the shell alone, and
        // hold their brightness to one another block by block.
        static IEnumerator FarMatch(string label)
        {
            const int across=48, down=24;
            var eyes=game.eyes;
            var seen=new double[2,across*down];
            var sum=new double[2];
            for(int side=0;side<2;side++)
            {
                Color[] light=null;
                yield return FarRest(side==0 ? 70 : 2,1f/60,true,side);
                Save("far-"+label+(side==0 ? "-march" : "-shell"));
                yield return FarRead(p => light=p,true,side);
                int w=eyes.pixelWidth, h=light.Length/w;
                for(int v=0;v<h;v++) for(int u=0;u<w;u++)
                {
                    var c=FarShown(light[v*w+u]);
                    seen[side,v*down/h*across+u*across/w]+=(.3*c.x+.6*c.y+.1*c.z)*across*down/(w*(double)h);
                }
            }
            double error=0;
            int n=0;
            for(int i=0;i<across*down;i++)
            {
                if(Math.Max(seen[0,i],seen[1,i])<20) continue;
                error+=(seen[0,i]-seen[1,i])*(seen[0,i]-seen[1,i]);
                sum[0]+=seen[0,i]; sum[1]+=seen[1,i];
                n++;
            }
            error=Math.Sqrt(error/Math.Max(1,n));
            Debug.Log(FormattableString.Invariant($"LOOK far {label}: march {sum[0]/n:F1} and shell {sum[1]/n:F1} of 255, blocks differ by {error:F1}"));
            Expect(n>across*down/4 && error<32 && Math.Abs(sum[0]-sum[1])/n<16,label+" changes its clouds between the march and the shell");
        }

        // A real warp from Vesper with the camera looking back, as the owner flew it.
        static IEnumerator FarAway(int to)
        {
            var orbit=typeof(Expedition).GetField("azimuth",Instance);
            game.enabled=true;
            var lane=new Transfer();
            OceanWorld.World=0;
            lane.Select(to);
            int k=0;
            for(;k<24;k++) { lane.Observe(new Orbit(k*Math.PI/12),Vector2.zero); if(lane.Clear && !lane.WaitRequired) break; }
            Expect(k<24,"No lane to "+OceanWorld.Name(to));
            Set("Path",new Orbit(k*Math.PI/12));
            Set("InOrbit",true);
            game.Route.Select(to);
            yield return Frames(3);
            game.StopTurn(Quaternion.LookRotation(game.Route.Target));
            Set("Exterior",true);
            orbit.SetValue(game,150f);
            yield return Frames(40);
            Expect(game.Route.Begin(game.Path,game.Rotation),"The warp did not begin");
            string name=OceanWorld.Name(to).ToLowerInvariant();
            for(int i=0;i<=75;i++) { yield return Frames(1); if(i==0 || i%25==0) Save($"far-away-{name}-{i:00}"); }
            for(int i=0;i<9000 && game.Route.Active;i++) yield return Frames(1);
            Expect(!game.Route.Active,"The warp did not end");
            Save($"far-arrived-{name}");
        }

        static IEnumerator Away()
        {
            FarBegin();
            yield return FarWarm();
            game.GetComponent<Instruments>().enabled=true;
            for(int world=1;world<OceanWorld.WorldCount;world++) yield return FarAway(world);
        }

        // The clouds that are drawn and the storm that is forecast come from two
        // copies of one formula. Read the map back and hold it to the forecast.
        static IEnumerator FarForecast(string label,int world,Vector3 up)
        {
            Station(world,up,181000);
            farDisc=default;
            yield return FarRest(2);
            var map=(RenderTexture)Shader.GetGlobalTexture("_CloudMap");
            var read=AsyncGPUReadback.Request(map,0,0,map.width,0,map.height,0,1,TextureFormat.RGBAFloat);
            read.WaitForCompletion();
            var texels=read.GetData<Vector4>();
            Vector4 centre=Shader.GetGlobalVector("_CloudCentre"), span=Shader.GetGlobalVector("_CloudSpan");
            Vector3 east=Shader.GetGlobalVector("_CloudEast"), north=Shader.GetGlobalVector("_CloudNorth");
            double sum=0, most=0;
            float least=1, highest=0;
            int n=0;
            for(int y=5;y<map.height;y+=23) for(int x=5;x<map.width;x+=23)
            {
                float a=((x+.5f)/map.width*2-1)*span.x, b=((y+.5f)/map.height*2-1)*span.x;
                var normal=(((Vector3)centre+east*a+north*b)/(float)OceanWorld.Radius+Vector3.up).normalized;
                float storm=game.weather.Airflow.FrontOn(world,Math.Asin(normal.x),Math.Atan2(normal.z,normal.y)).Storm;
                double apart=Math.Abs(storm-texels[y*map.width+x].y);
                sum+=apart; most=Math.Max(most,apart); n++;
                least=Mathf.Min(least,storm); highest=Mathf.Max(highest,storm);
            }
            Debug.Log(FormattableString.Invariant($"LOOK far {label}: drawn and forecast storm differ by {sum/n:F4}, at most {most:F3}, storm {least:F2} to {highest:F2}"));
            Expect(sum/n<.02 && most<.12,label+" draws another weather than it forecasts");
        }

        static IEnumerator Far()
        {
            FarBegin();
            yield return FarWarm();
            FarOwner();
            yield return FarRest(4);
            yield return FarAgainst("owner",FarLimit);
            yield return FarSteady("owner");
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                string name=OceanWorld.Name(world).ToLowerInvariant();
                foreach(var (height,tilt,fov) in new[]{(181000.0,35f,60f),(1200000,15,60),(9000000,0,30)})
                {
                    FarStand(world,28,32,height,tilt,20,fov,height>1000000);
                    yield return FarRest(4);
                    yield return FarAgainst(FormattableString.Invariant($"{name}-{height*.001:F0}"),FarLimit);
                }
                yield return FarSteady(name);
            }
            for(int world=0;world<OceanWorld.WorldCount;world++)
                foreach(var (latitude,bearing) in new[]{(30f,20f),(-24,75)})
                {
                    FarStand(world,latitude,22,1.4*Squall.TopFor(world),50,bearing,60,false);
                    yield return FarMatch(FormattableString.Invariant($"{OceanWorld.Name(world).ToLowerInvariant()}{latitude:+0;-0}"));
                }
            var lows=Shader.GetGlobalVectorArray("_Low");
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                string name=OceanWorld.Name(world).ToLowerInvariant();
                var low=(Vector3)lows[world*lows.Length/OceanWorld.WorldCount+2*world];
                yield return FarForecast(name+"-low",world,(low+Vector3.right*.03f).normalized);
                yield return FarForecast(name+"-arm",world,(low+new Vector3(0,.10f,.09f)).normalized);
                yield return FarForecast(name+"-tropics",world,new Vector3(.1f,.6f,-.79f).normalized);
            }
        }
        const float FarLimit=15;

        // The least of many rounds, because the machine is shared.
        static double FarPrice(string shader)
        {
            var sky=new Material(RenderSettings.skybox);
            var (w,h)=(game.eyes.pixelWidth,game.eyes.pixelHeight);
            var target=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGBHalf);
            var cube=Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var place=Matrix4x4.TRS(game.eyes.transform.position,Quaternion.identity,Vector3.one*1000);
            double least=1e9;
            for(int round=0;round<60;round++)
            {
                using var commands=new CommandBuffer();
                commands.SetRenderTarget(target);
                commands.SetGlobalVector("_WorldSpaceCameraPos",game.eyes.transform.position);
                commands.SetGlobalVector("_ScreenParams",new Vector4(w,h,1+1f/w,1+1f/h));
                commands.SetViewProjectionMatrices(game.eyes.worldToCameraMatrix,game.eyes.projectionMatrix);
                for(int i=0;i<4;i++) commands.DrawMesh(cube,place,sky,0,0);
                var clock=System.Diagnostics.Stopwatch.StartNew();
                Graphics.ExecuteCommandBuffer(commands);
                AsyncGPUReadback.Request(target,0,0,1,0,1,0,1).WaitForCompletion();
                least=Math.Min(least,clock.Elapsed.TotalMilliseconds/4);
            }
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(sky);
            return least;
        }
    }
}
