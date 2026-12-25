#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Vector3;
using Object=UnityEngine.Object;
namespace Heliopause
{
    public static partial class LineageProbe
    {
        static Texture2D readback;
        static RenderTexture buffer;
        static Material current, before;
        static Color[] Trace(Material shader)
        {
            var save=RenderTexture.active;
            Graphics.Blit(Texture2D.blackTexture,buffer,shader);
            RenderTexture.active=buffer;
            readback.ReadPixels(new Rect(0,0,6,1),0,0,false);
            RenderTexture.active=save;
            return readback.GetPixels();
        }
        static void Direction()
        {
            buffer=RenderTexture.GetTemporary(6,1,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
            readback=new Texture2D(6,1,TextureFormat.RGBAFloat,false,true);
            current=new Material(Shader.Find("Hidden/ProbeNow"));
            before=new Material(Shader.Find("Hidden/ProbeBefore"));
            Shader.SetGlobalVector("_FloraDrift",Vector4.zero);
            foreach(var flow in new[]{zero,right*18,left*18,forward*18,back*18,new Vector3(-5,0,6)})
            {
                foreach(var key in new[]{"_FloraWind","_BoughWind","_TrunkWind"})Shader.SetGlobalVector(key,flow);
                var sample=Trace(current);
                Check(((Vector4)sample[0]).sqrMagnitude<1e-10f,"root lifted in "+flow);
                for(int i=1;i<sample.Length;i++)
                {
                    var displacement=new Vector3(sample[i].r,0,sample[i].b);
                    Check(flow==zero ? displacement.sqrMagnitude<1e-10f :
                        Dot(flow.normalized,displacement.normalized)>.999f, "wind direction at "+i+" flow "+flow+" response "+displacement);
                }
                Debug.Log($"DIRECTION flow {flow} trunk {sample[1]} leaflet {sample[4]} blade {sample[5]}");
            }
            var response=new FloraWind();
            var air=new Squall();
            void Set(float dt,float speed)
            {
                air.Tick(dt,0,zero);
                typeof(Squall).GetProperty("SurfaceWind").SetValue(air,right*speed);
                response.Apply(air,Quaternion.identity);
            }
            Set(0,18);
            Set(.12f,-18);
            var trunk=Shader.GetGlobalVector("_TrunkWind");
            var fork=Shader.GetGlobalVector("_BoughWind");
            var leaf=Shader.GetGlobalVector("_FloraWind");
            var moisture=Shader.GetGlobalVector("_FloraDrift");
            Check(moisture.z>=0 && moisture.z<=1 && moisture.w==air.Rain,"canopy wetness outside rain range");
            Check(trunk.x>fork.x && fork.x>leaf.x && leaf.x> -18 && leaf.x<10,"reversal inertia");
            response.Apply(air,Quaternion.identity);
            Check(trunk.Equals(Shader.GetGlobalVector("_TrunkWind")),"advanced on pause");
            Check(moisture.Equals(Shader.GetGlobalVector("_FloraDrift")),"canopy advanced on pause");
            var turn=Quaternion.Euler(25,137,56);
            response.Apply(air,turn);
            Check((turn*(Vector3)trunk-(Vector3)Shader.GetGlobalVector("_TrunkWind")).sqrMagnitude<1e-8,"ship frame consistency");
            for(int i=0;i<90;i++)Set(1/30f,-18);
            Check(Shader.GetGlobalVector("_TrunkWind").x< -17.9f,"wind did not settle");
            Set(2.1f,0);
            Check(Shader.GetGlobalVector("_TrunkWind")==Vector4.zero,"time jump retained drift");
            Set(.016f,19);
            OceanWorld.World=1-OceanWorld.World;
            Set(.016f,-2);
            Check(Shader.GetGlobalVector("_TrunkWind").x==-2,"other world retained wind");
            Check(Shader.GetGlobalVector("_FloraDrift").z==air.Rain,"other world retained moisture");
            Debug.Log($"REVERSAL after 120ms trunk={trunk.x:F3} fork={fork.x:F3} blade={leaf.x:F3}");
        }
        // Use the flight rain material and emitter settings from Shipyard and Weather.
        // This study has no hull, so the emitter follows the centre of the canopy.
        static ParticleSystem RainEmitter()
        {
            var node=new GameObject("Canopy rain");
            objects.Add(node);
            var rain=node.AddComponent<ParticleSystem>();
            rain.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            rain.useAutoRandomSeed=false;
            rain.randomSeed=1473215315;
            var main=rain.main;
            main.playOnAwake=false;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.startSize=new ParticleSystem.MinMaxCurve(.012f,.025f);
            main.startLifetime=.94f;
            main.startSpeed=0;
            main.maxParticles=38000;
            var shape=rain.shape;
            shape.shapeType=ParticleSystemShapeType.Box;
            shape.scale=new(56,1,56);
            var speed=rain.velocityOverLifetime;
            speed.enabled=true;
            speed.space=ParticleSystemSimulationSpace.World;
            var streaks=rain.GetComponent<ParticleSystemRenderer>();
            streaks.renderMode=ParticleSystemRenderMode.Stretch;
            streaks.minParticleSize=.00155f;
            streaks.lengthScale=1;
            streaks.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Heliopause/Materials/Rain.mat");
            Shader.SetGlobalVector("_WaterPlane",new Vector4(0,1,0,1));
            return rain;
        }

        static void RainStep(ParticleSystem rain, Squall air, Vector3 centre, bool warm)
        {
            var velocity=Vector3.ClampMagnitude(air.SurfaceWind+down*15,52);
            var direction=velocity.normalized;
            rain.transform.SetPositionAndRotation(centre-direction*10,Quaternion.FromToRotation(down,direction));
            var speed=rain.velocityOverLifetime;
            speed.x=velocity.x;
            speed.y=velocity.y;
            speed.z=velocity.z;
            var emission=rain.emission;
            emission.rateOverTime=Mathf.Min(39300,1650*velocity.magnitude)*air.Rain;
            rain.GetComponent<ParticleSystemRenderer>().velocityScale=Mathf.Min(.024f,.61f/velocity.magnitude);
            rain.Simulate(warm?1:1/30f,false,warm,false);
        }

        static void TreeFilm(int world, MeshFilter subject)
        {
            bool dry=world==1;
            int variant=dry?0:2;
            subject.sharedMesh=garden[world,0,variant,0,0];
            var lineage=FloraLineage.For(world,0,variant);
            var air=new Squall();
            var motion=new FloraWind();
            int start=dry?59:0;
            for(int i=0;i<4*start;i++)air.Tick(.25f,0,zero);

            // Keep the top and the lower crown in frame during the whole gust.
            var top=subject.sharedMesh.vertices.Max(p=>p.y);
            var centre=new Vector3(dry?.18f:-.15f,.717f*top,0);
            camera.aspect=16/9f;
            camera.fieldOfView=36;
            camera.transform.position=centre+new Vector3(.15f,dry?-.60f:.10f,dry?-5.18f:-5.62f);
            camera.transform.LookAt(centre);
            focus.gaussianStart.Override(7.35f);
            focus.gaussianEnd.Override(13.8f);
            focus.gaussianMaxRadius.Override(1.31f);
            RenderSettings.fogDensity=dry?.038f:.056f;
            RenderSettings.sun.intensity=dry?1.94f:1.34f;
            const int width=1280,height=720;
            var old=camera.targetTexture;
            var target=new RenderTexture(width,height,24){antiAliasing=2};
            camera.targetTexture=target;
            var pixels=new Texture2D(width,height,TextureFormat.RGB24,false,false);
            var raw=new byte[width*height*3];
            var rain=dry?null:RainEmitter();
            string path=dest+(dry?"breeze":"squall");
            using var samples=new StreamWriter(path+".tsv");
            samples.WriteLine("time\twindX\twindZ\train\ttraceX\ttraceY\ttraceZ\ttrunkX\ttrunkZ");
            using var rgb=File.Create(path+".rgb");
            Vector3 previous=zero;
            float travel=0, min=float.PositiveInfinity,max=0;
            for(int frame=0;frame<150;frame++)
            {
                air.Tick(frame==0?0:1/30f,0,zero);
                min=Mathf.Min(min,air.SurfaceWind.magnitude);
                max=Mathf.Max(max,air.SurfaceWind.magnitude);
                motion.Apply(air,Quaternion.identity);
                SetAtmosphere(air.Seconds,air.Density,air.Rain);
                if(rain)RainStep(rain,air,centre,frame==0);
                var trace=Trace(current);
                var leaf=new Vector3(trace[4].r,trace[4].g,trace[4].b);
                if(frame>0)travel+=Vector3.Distance(leaf,previous);
                previous=leaf;
                samples.WriteLine($"{frame/30f:F6}\t{air.SurfaceWind.x:F6}\t{air.SurfaceWind.z:F6}\t{air.Rain:F6}\t{leaf.x:F7}\t{leaf.y:F7}\t{leaf.z:F7}\t{trace[1].r:F7}\t{trace[1].b:F7}");
                if(frame==0)camera.Render();
                SaveFrame(pixels,raw,rgb,frame==0?path:null);
            }
            Check(travel>0 && (dry?air.Rain==0:air.Rain>.01f),"unexpected tree weather for "+lineage.Name);
            Debug.Log($"TREE {lineage.Name} seed={lineage.Seed} range={min:F3}..{max:F3} m/s rain={air.Rain:F3} trace={travel:F5}m");
            camera.targetTexture=old;
            target.Release();
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(pixels);
            camera.aspect=1;
        }

        static void SaveFrame(Texture2D pixels,byte[] raw,Stream rgb,string poster)
        {
            camera.Render();
            var previous=RenderTexture.active;
            RenderTexture.active=camera.targetTexture;
            pixels.ReadPixels(new Rect(0,0,pixels.width,pixels.height),0,0,false);
            RenderTexture.active=previous;
            pixels.GetRawTextureData<byte>().CopyTo(raw);
            rgb.Write(raw,0,raw.Length);
            if(poster!=null)File.WriteAllBytes(poster+".png",pixels.EncodeToPNG());
        }

        static void RecordWind()
        {
            const int width=1280,height=720, frames=150, fps=30;
            OceanWorld.World=0;
            var motion=new FloraWind();
            var prior=new FloraWindBefore();
            var original=Shader.Find("Hidden/FloraBefore");
            var updated=Shader.Find("Heliopause/Flora");
            var travel=new float[2];
            var last=new Vector3[2];
            Shader.SetGlobalFloat("_WorldVariant",0);
            float start=1060;
            camera.aspect=(float)width/height;
            camera.fieldOfView=37;
            camera.transform.position=new Vector3(.52f,.38f,-2.17f);
            camera.transform.LookAt(new Vector3(.67f,.28f,-1.05f));
            focus.gaussianStart.Override(1.78f);
            focus.gaussianEnd.Override(3.85f);
            var sun=RenderSettings.sun;
            sun.intensity=2.21f;
            sun.color=new Color(1,.945f,.835f);
            sun.transform.rotation=Quaternion.Euler(42,-137,0);
            RenderSettings.skybox.SetFloat("_AtmosphereThickness",.84f);
            RenderSettings.skybox.SetColor("_SkyTint",new Color(.32f,.48f,.52f));
            RenderSettings.fogDensity=.143f;
            RenderSettings.fogColor=new Color(.52f,.61f,.63f);
            Terrain(0,3);
            var rng=new System.Random(12391);
            float Rand()=>(float)rng.NextDouble();
            for (int j=0;j<30;j++)for(int i=-11;i<=11;i++)
            {
                float x=(i+Rand()-.5f)*.199f,z=-1.77f+(j+Rand())*.163f;
                Place(0,3,(i+12+2*j)%3,j<12?0:1,x,z,360*Rand(),.72f+.59f*Rand(),(i+j+12)%2);
            }
            for (int i=0;i<12;i++)
            {
                Place(0,2,i%3,0,-1.5f+Rand()*3,-.16f+Rand()*2.3f,360*Rand(),.62f+.51f*Rand());
                Place(0,1,i%3,0,-3.5f+Rand()*7,1.6f+Rand()*3.4f,360*Rand(),.62f+.51f*Rand());
                Place(0,0,i%3,1,-9f+Rand()*18,4.5f+Rand()*6.2f,360*Rand(),.54f+.23f*Rand());
            }
            var lamp=new GameObject("Fill").AddComponent<Light>();
            lamp.type=LightType.Point;
            lamp.color=new Color(.78f,.94f,1);
            lamp.range=3;
            lamp.intensity=.76f;
            lamp.transform.position=new Vector3(1.11f,1.03f,-1.48f);
            var videoTarget=new RenderTexture(width,height,24);
            videoTarget.antiAliasing=2;
            camera.targetTexture=videoTarget;
            var rgba=new Texture2D(width,height,TextureFormat.RGB24,false,false);
            var raw=new byte[width*height*3];
            using var serial=File.Create(dest+"wind.tsv");
            using var samples=new StreamWriter(serial);
            samples.WriteLine("time\tversion\twindX\twindZ\train\ttraceX\ttraceZ\ttraceY\tinclination");
            for(int mode=0;mode<2;mode++)
            {
                var air=new Squall();
                for(int i=0;i<4*start;i++)air.Tick(.25f,0,zero);
                material.shader=mode==0?original:updated;
                material.enableInstancing=true;
                string path=dest+(mode==0?"grass-before":"grass");
                using var rgb=File.Create(path+".rgb");
                for(int frame=0;frame<frames;frame++)
                {
                    air.Tick(frame==0?0:1f/fps,0,zero);
                    if(mode==0)prior.Apply(air,Quaternion.identity);else motion.Apply(air,Quaternion.identity);
                    SetAtmosphere(air.Seconds,air.Density,air.Rain);
                    var tip=Trace(mode==0?before:current)[5];
                    var location=new Vector3(tip.r,tip.g,tip.b);
                    if(frame>0)travel[mode]+=Vector3.Distance(last[mode],location);
                    last[mode]=location;
                    samples.WriteLine($"{frame/(float)fps:F6}\t{mode}\t{air.SurfaceWind.x:F6}\t{air.SurfaceWind.z:F6}\t{air.Rain:F6}\t{tip.r:F7}\t{tip.b:F7}\t{tip.g:F7}\t{tip.a:F7}");
                    SaveFrame(rgba,raw,rgb,frame==0?path:null);
                    if(frame%30==0) Debug.Log($"MOTION variant {mode} frame {frame} wind={air.SurfaceWind} rain={air.Rain:F3}");
                }
            }
            Check(travel[1]>0 && travel[1]<travel[0],"grass failed motion reduction");
            Debug.Log($"WIND before={travel[0]:F6}m now={travel[1]:F6}m of path in 5s. Ratio {travel[1]/travel[0]:P1}");
            videoTarget.Release();
            Clear();
        }
    }
}
#endif
