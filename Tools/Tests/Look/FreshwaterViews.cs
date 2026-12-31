using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public static partial class LookViews
    {
        sealed class ReachMesh
        {
            readonly List<Vector3> points=new();
            readonly List<Vector4> data=new();
            readonly List<int> faces=new();

            internal void Grid(int columns,int rows,Func<float,float,(Vector3,Vector4)> sample)
            {
                for(int j=0;j<=rows;j++)
                for(int i=0;i<=columns;i++)
                {
                    var (p,d)=sample((float)i/columns,(float)j/rows);
                    int k=points.Count;
                    points.Add(p);
                    data.Add(d);
                    if(i==0 || j==0) continue;
                    int prev=k-columns-1;
                    faces.Add(prev-1); faces.Add(k-1); faces.Add(prev);
                    faces.Add(prev); faces.Add(k-1); faces.Add(k);
                }
            }

            internal void Publish(Transform parent,string label,int queue)
            {
                var go=new GameObject(label);
                go.transform.SetParent(parent,false);
                var mesh=new Mesh { name=label };
                mesh.SetVertices(points);
                mesh.SetUVs(0,data);
                mesh.SetTriangles(faces,0);
                mesh.bounds=new Bounds(mesh.bounds.center,mesh.bounds.size+Vector3.one*9);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var mat=new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Heliopause/Editor/Freshwater.shader"));
                mat.renderQueue=queue;
                mat.SetFloat("_Write",queue<3000?1:0);
                go.AddComponent<MeshRenderer>().sharedMaterial=mat;
                if(queue<3000) go.AddComponent<MeshCollider>().sharedMesh=mesh;
                Debug.Log($"LOOK freshwater {label} {points.Count} vertices {faces.Count/3} triangles");
            }
        }

        static void Reach(Transform root)
        {
            var rock=new ReachMesh();
            var water=new ReachMesh();
            var fall=new ReachMesh();
            var spray=new ReachMesh();
            var rng=new System.Random(731);
            float Unit()=>(float)rng.NextDouble();

            // Extend the stream over the first terrain triangle. The fractured
            // face retreats behind this edge, leaving the jet clear as it falls.
            float Lip(float x)=>Freshwater.Lip(x);
            const float halfSpill=2.5f;
            rock.Grid(48,1,(u,v)=>{
                float x=10*u-5;
                return (new Vector3(x,6.46f,Lerp(Lip(x),.5f,v)),new Vector4(2,1,0,0));
            });
            rock.Grid(48,16,(u,v)=>{
                float x=10*u-5;
                float y=Lerp(-2,6.46f,v);
                float z=Lip(x)-3.3f*(1-v)+.18f*Sin(5*x+2*v)*(1-v);
                return (new Vector3(x,y,z),new Vector4(2,1,0,0));
            });

            // Broad fracture planes with short bevels above and below.
            void Block(float x,float y,float z,float w,float h,float r,float throat=0)
            {
                float phase=Unit()*6;
                float lean=(Unit()-.5f)*.35f;
                rock.Grid(10,5,(u,v)=>{
                    float a=u*2*PI+phase;
                    float radius=(v==0 || v==1 ? 0 : v<.3f || v>.7f ? .84f : 1)
                        *(.94f+.13f*Sin(3*a+phase)+.075f*Cos(5*a+v));
                    float dx=Cos(a)*radius,dz=Sin(a)*radius;
                    float px=x+w*(dx+lean*(v-.5f));
                    if(throat>0) px=Sign(x)*Max(Abs(px),throat+.12f*dz);
                    float top=v==0 ? 0 : v==1 ? 1 : Lerp(.055f,.945f,(v-.2f)/.6f);
                    var p=new Vector3(px,y+h*(top-.5f+.08f*dx+.035f*dz),z+r*dz);
                    float wet=Clamp01(.47f+Freshwater.Level(p.z)-p.y);
                    if(z<1) wet=Max(wet,Clamp01(1.7f-Abs(p.x)*.21f));
                    return (p,new Vector4(2,wet,0,0));
                });
            }
            for(int side=-1;side<=1;side+=2)
            {
                for(int i=0;i<6;i++)
                {
                    float x=side*(4.35f+i*2.55f);
                    float baseY=-2.4f;
                    for(int layer=0;layer<4;layer++)
                    {
                        float h=2.25f+1.65f*Unit();
                        if(layer==3) h=Max(h,7.6f-baseY);
                        float z=-3.6f+layer*.94f-Unit();
                        Block(x+side*Unit(),baseY+h*.5f,z,2.6f+Unit(),h,1.85f+Unit(),
                            halfSpill+.38f*(3-layer)-.22f);
                        baseY+=h-.47f;
                    }
                }
                for(int i=0;i<38;i++)
                {
                    float z=-4-Unit()*20;
                    float x=side*(4+Unit()*10);
                    float w=.26f+1.9f*Unit();
                    Block(x,Freshwater.Bed(x,z),z,w,w*1.9f,w*.81f);
                }
                for(int i=0;i<26;i++)
                {
                    float z=2+Unit()*26,x=Freshwater.Centre(z)+side*(1.25f+Unit()*3);
                    float w=.25f+Unit()*.83f;
                    Block(x,Freshwater.Bed(x,z)+.16f,z,w,w*2.1f,w*.84f);
                }
            }
            rock.Publish(root,"Sill",2999);

            // The floor uses four-metre triangles. Read that same surface for
            // extinction, so a shallow bank shows through right to the shore.
            void Sheet(bool upper)
            {
                water.Grid(upper?128:100,upper?54:108,(u,v)=>{
                    float z=upper?34*v:34*(v-1);
                    float x=upper?Freshwater.Centre(z)+(u-.5f)*10:(u-.5f)*34;
                    if(upper) z+=Lip(x)*Clamp01(1-z/4);
                    float y=upper ? Freshwater.Level(Max(0,z)) : Freshwater.Level(Min(-.001f,z));
                    var o=Freshwater.Origin;
                    if(!OceanWorld.TryFloor(o.x+x,o.z+z,out float ground))
                        ground=(float)o.y+Freshwater.Bed(x,z);
                    if(upper && z<0) ground=Max(ground,(float)o.y+6.46f);
                    return (new Vector3(x,y,z),new Vector4(0,(float)o.y+y-ground,0,0));
                });
            }
            Sheet(false);
            Sheet(true);
            water.Publish(root,"Stream and pool",3000);
            fall.Grid(64,32,(u,v)=>{
                float across=2*u-1;
                float start=across*halfSpill;
                float x=start+v*(.48f*across+.035f*Sin(53*u));
                float z=Lip(start)-Freshwater.ThrowDistance*v+v*.10f*Sin(33*u);
                return (new Vector3(x,7-7.4f*v*v,z),new Vector4(1,0,across,v));
            });
            fall.Publish(root,"Free jet",3001);
            for(int i=0;i<640;i++)
            {
                var p=new Vector3(5*Unit()-2.5f,.04f,-6.2f-Unit());
                float phase=Unit();
                spray.Grid(1,1,(u,v)=>(p,new Vector4(i<48?4:3,phase,2*u-1,2*v-1)));
            }
            spray.Publish(root,"Mist and spray",3002);
        }

        [LookView("freshwater")]
        static IEnumerator FreshwaterView(Vector3 spot,Vector3 light) => FreshwaterSquare(false);

        [LookView("freshwater-cost")]
        static IEnumerator FreshwaterCost(Vector3 spot,Vector3 light) => FreshwaterSquare(true);

        // Add the four draws in order, then reverse the order of the trials.
        // This holds the land, lighting and camera still through each comparison.
        static IEnumerator ReachCost(Transform root)
        {
            var draws=root.GetComponentsInChildren<MeshRenderer>();
            var timing=new FrameTiming[1];
            var times=new List<double>[draws.Length+1];
            for(int i=0;i<times.Length;i++) times[i]=new List<double>();
            yield return Frames(90);
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            for(int round=0;round<8;round++)
            for(int i=0;i<times.Length;i++)
            {
                int count=round%2==0?i:draws.Length-i;
                for(int k=0;k<draws.Length;k++) draws[k].enabled=k<count;
                for(int frame=0;frame<32;frame++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(frame>=10 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                        times[count].Add(timing[0].gpuFrameTime);
                }
            }
            double previous=0;
            for(int i=0;i<times.Length;i++)
            {
                var samples=times[i];
                if(samples.Count==0) throw new InvalidOperationException("No GPU time received");
                samples.Sort();
                double ms=samples[samples.Count/2];
                string label=i==0?"Bare":draws[i-1].name;
                Debug.Log($"LOOK freshwater Low {Screen.width}x{Screen.height} {label} GPU median {ms:F3} ms added {ms-previous:F3} ms n={samples.Count}");
                previous=ms;
            }
        }

        [LookView("freshwater-sound")]
        static IEnumerator FreshwaterSound(Vector3 spot,Vector3 light) => FreshwaterSquare(false,true);

        // Only the preview owns these sources. Destroying the reach stops all three.
        static AudioSource ReachVoice(Transform root,string label,string take,Vector3 point,float near,float gain)
        {
            var clip=AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Heliopause/Audio/Freshwater/{take}.ogg");
            if(!clip) throw new InvalidOperationException($"Missing {take}");
            var voice=new GameObject(label).AddComponent<AudioSource>();
            voice.transform.SetParent(root,false);
            voice.transform.localPosition=point;
            voice.clip=clip;
            voice.loop=true;
            voice.spatialBlend=1;
            voice.dopplerLevel=0;
            voice.rolloffMode=AudioRolloffMode.Logarithmic;
            voice.minDistance=near;
            voice.volume=gain;
            return voice;
        }

        [LookView("fall-air")]
        static IEnumerator FallAir(Vector3 spot,Vector3 light) => FreshwaterSquare(false,fallAir:true);

        static IEnumerator FallAirCost()
        {
            // In the warm afternoon only the jet supplies mist. Hold every
            // draw, including the moving spray, while switching that channel.
            var air=Shader.GetGlobalVector("_DampAir");
            var dry=air;
            dry.y=0;
            Debug.Log($"LOOK fall air wood {air.x} water {air.y} morning {game.weather.Damp.Mist}");
            if(air.x<=0 || air.y!=1 || game.weather.Damp.Mist!=0)
                throw new InvalidOperationException("Expected afternoon waterfall mist alone");
            var timing=new FrameTiming[1];
            bool measure=Environment.GetEnvironmentVariable("HELIOPAUSE_SHARED")=="0";
            var samples=new[]{new List<double>(),new List<double>()};
            for(int round=0;round<(measure?8:1);round++)
            for(int i=0;i<2;i++)
            {
                int on=(i+round)%2;
                Shader.SetGlobalVector("_DampAir",on==1?air:dry);
                if(!measure)
                {
                    yield return Frames(12);
                    Save(on==1?"fall-air":"fall-air-before");
                    continue;
                }
                for(int frame=-10;frame<22;frame++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(frame>=0 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                        samples[on].Add(timing[0].gpuFrameTime);
                }
            }
            Shader.SetGlobalVector("_DampAir",air);
            if(!measure) yield break;
            foreach(var list in samples) list.Sort();
            double Median(int i)=>samples[i][samples[i].Count/2];
            Debug.Log($"LOOK fall air Low {Screen.width}x{Screen.height} GPU median {Median(1):F3} ms without {Median(0):F3} ms n={samples[1].Count}");
        }

        static IEnumerator FreshwaterSquare(bool timing,bool soundOnly=false,bool fallAir=false)
        {
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.Revision++;
            game.Settings=low;
            PictureOptions.Forced=true;
            yield return Frames(4);
            PictureOptions.Forced=false;
            Helmet(false);
            game.enabled=false;
            typeof(Expedition).GetMethod("MoveSite",Instance).Invoke(game,new object[]{7u});
            var site=LandingSite.Current;
            double east=Math.Round(site.East/4)*4,north=Math.Round(site.North/4)*4+60;
            float level=Max(6,OceanWorld.Height(east,north));
            Freshwater.Origin=new Unity.Mathematics.double3(east,level,north);
            var root=new GameObject("Test reach");
            int capture=Time.captureFramerate;
            float volume=AudioListener.volume;
            bool recording=false;
            try
            {
                // MoveSite may reuse already published tiles from the starting bay.
                game.weather.RebuildTerrain(ReliefMap.Revision);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                var plants=game.weather.GetComponent<FloraField>();
                for(int k=0;k<150;k++)
                {
                    game.weather.Simulate(game,1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                plants.Refresh(true);
                root.transform.SetPositionAndRotation(Place(east,north,level),Quaternion.Inverse(game.Rotation));
                if(OceanWorld.TryFloor(east,north-12,out float floor))
                    Debug.Log($"LOOK freshwater published pool bed {floor-level:F2}");
                Reach(root.transform);
                Vector3 P(float x,float y,float z)=>root.transform.TransformPoint(x,y,z);
                var up=root.transform.up;
                Debug.Log($"LOOK freshwater Low {east},{level},{north} pool bed {OceanWorld.Height(east,north-12)-level:F2}");
                var eye=P(-5,1.65f,-21);
                var aim=P(0,3,-3);
                if(fallAir)
                {
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye,up));
                    game.eyes.fieldOfView=51;
                    yield return Frames(90);
                    while(ShaderUtil.anythingCompiling) yield return Frames(1);
                    yield return FallAirCost();
                    yield break;
                }
                if(timing)
                {
                    var from=eye;
                    game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(aim-from,up));
                    game.eyes.fieldOfView=51;
                    yield return ReachCost(root.transform);
                    foreach(var draw in root.GetComponentsInChildren<MeshRenderer>()) draw.enabled=true;
                }
                else if(!soundOnly)
                {
                    yield return Still("freshwater-rapids",P(-4,11.55f,16),P(1,7.6f,5),up,54);
                    yield return Still("freshwater-lip",P(6,10.1f,5),P(-1,5,-4),up,58);
                    yield return Still("freshwater-pool",eye,aim,up,51);
                }
                Time.captureFramerate=24;
                game.eyes.fieldOfView=51;
                using var film=new MediaEncoder(Path.Combine(Folder,"freshwater.mp4"),
                    new VideoTrackAttributes { width=1280,height=720,frameRate=new MediaRational(24),includeAlpha=false },
                    new AudioTrackAttributes { sampleRate=new MediaRational(AudioSettings.outputSampleRate),channelCount=2 });
                recording=AudioRenderer.Start();
                if(!recording) throw new InvalidOperationException("Missing audio renderer");
                AudioListener.volume=game.Settings.volume;
                var plunge=ReachVoice(root.transform,"Pool impact","Plunge",new Vector3(0,0,-5.2f),8,.9f);
                var lip=ReachVoice(root.transform,"Crest","Rapids",new Vector3(0,7,0),3,.48f);
                var brook=ReachVoice(root.transform,"Rapids","Rapids",Vector3.zero,5,.88f);
                // A quieter wash over the lip, offset from the burble between stones.
                lip.time=lip.clip.length*.47f;
                lip.pitch=.87f;
                plunge.Play();
                lip.Play();
                brook.Play();
                var image=new Texture2D(1280,720,TextureFormat.RGBA32,false);
                for(int k=0;k<(soundOnly?192:96);k++)
                {
                    var from=Vector3.Lerp(eye,P(-4,1.65f,-16),SmoothStep(0,1,k/95f));
                    if(k>=96)
                    {
                        from=P(-4,11.55f,Lerp(16,12,SmoothStep(0,1,(k-96)/95f)));
                        aim=P(1,7.6f,5);
                    }
                    game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(aim-from,up));
                    // One moving source follows the reach alongside the listener.
                    float z=Clamp(root.transform.InverseTransformPoint(from).z,6,24);
                    brook.transform.localPosition=new Vector3(Freshwater.Centre(z),Freshwater.Level(z),z);
                    yield return Frames(1);
                    int n=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var samples=new NativeArray<float>(2*n,Allocator.Temp);
                    if(n==0 || !AudioRenderer.Render(samples) || !film.AddSamples(samples))
                        throw new InvalidOperationException("Missing freshwater sound");
                    var prior=RenderTexture.active;
                    var copy=RenderTexture.GetTemporary(1280,720,0,RenderTextureFormat.ARGB32);
                    if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(GameViewTarget(),copy,new Vector2(1,-1),Vector2.up);
                    else Graphics.Blit(GameViewTarget(),copy);
                    RenderTexture.active=copy;
                    image.ReadPixels(new Rect(0,0,1280,720),0,0);
                    RenderTexture.active=prior;
                    RenderTexture.ReleaseTemporary(copy);
                    if(!film.AddFrame(image)) throw new InvalidOperationException("Missing waterfall frame");
                }
                UnityEngine.Object.Destroy(image);
            }
            finally
            {
                if(recording) AudioRenderer.Stop();
                AudioListener.volume=volume;
                Freshwater.Origin=default;
                game.weather.RebuildTerrain(ReliefMap.Revision);
                Time.captureFramerate=capture;
                UnityEngine.Object.Destroy(root);
                game.enabled=true;
            }
        }
    }
}
