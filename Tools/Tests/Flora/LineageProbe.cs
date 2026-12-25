#if UNITY_EDITOR
using System.IO;
using System.Globalization;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Heliopause
{
    // Each capture runs once in its own batch editor and exits after readback.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class LineageProbe
    {
        static readonly string dest = Environment.GetEnvironmentVariable("FLORA_GALLERY");
        static readonly Mesh[,,,,] garden = new Mesh[2,4,3,2,3];
        static readonly List<GameObject> objects = new();
        static Camera camera;
        static Material material;
        static int errors;
        static void Check(bool condition,string message)
        {
            if (condition) return;
            errors++;
            Debug.LogError("FAIL "+message);
        }
        [Serializable]
        public sealed class Record
        {
            public string world, species, name, trait, habitat;
            public int index, siblings, triangles, siblingTriangles;
            public uint parentSeed, varietySeed, seed, siblingSeed;
            public float height, siblingHeight, width, siblingWidth;
        }
        static readonly List<Record> records = new();
        static void Grow()
        {
            for(int w=0;w<2;w++) for(int s=0;s<4;s++)
            {
                OceanWorld.World=w;
                uint initialParent=0;
                var id=new HashSet<uint>();
                var names=new HashSet<string>();
                for(int v=0;v<3;v++)
                {
                    var a=FloraLineage.For(w,s,v,0);
                    var b=FloraLineage.For(w,s,v,1);
                    if(v==0)initialParent=a.ParentSeed;
                    string label=$"{a.SpeciesName} {a.Name}";
                    Check(a.ParentSeed==initialParent && a.ParentSeed==b.ParentSeed && a.VarietySeed==b.VarietySeed && a.Seed!=b.Seed, label+" parentage");
                    Check(id.Add(a.Seed) && id.Add(b.Seed) && names.Add(a.Name),label+" duplicate id");
                    Check(!string.IsNullOrWhiteSpace(a.Name) && !string.IsNullOrWhiteSpace(a.Traits) && !string.IsNullOrWhiteSpace(a.Habitat),label+" empty label");
                    foreach(var lineage in new[]{a,b})
                    {
                        var other=FloraLineage.FromSeed(w,OceanWorld.Seed(w),s,v,lineage.Population);
                        Check(lineage.Seed==other.Seed && other.Name==lineage.Name,label+" repeat");
                        var alternate=FloraLineage.FromSeed(w,OceanWorld.Seed(w)+17,s,v,lineage.Population);
                        Check(lineage.Seed!=alternate.Seed,label+" seed invariance");
                        int last=int.MaxValue;
                        for(int l=0;l<3;l++)
                        {
                            var m=FloraGeometry.Build(lineage,l);
                            var repeat=FloraGeometry.Build(other,l);
                            var points=m.vertices;
                            var faces=m.triangles;
                            Check(points.SequenceEqual(repeat.vertices) && faces.SequenceEqual(repeat.triangles) && m.colors32.SequenceEqual(repeat.colors32),label+" changed at identical seed");
                            Object.DestroyImmediate(repeat);
                            Check(points.Length>0 && points.All(p=>float.IsFinite(p.sqrMagnitude)) && faces.Length>0 && faces.Length<last,label+" invalid mesh or resolution at "+l);
                            last=faces.Length;
                            var joints=new List<Vector4>();
                            m.GetUVs(1,joints);
                            Check(joints.Count==m.vertexCount && joints.All(j=>float.IsFinite(j.sqrMagnitude)),label+" non-finite wind data");
                            garden[w,s,v,lineage.Population,l]=m;
                        }
                    }
                    if(s==0)
                    {
                        Mesh t0=FloraGeometry.Trunk(a), t1=FloraGeometry.Trunk(b);
                        Check(t0.vertices.SequenceEqual(t1.vertices) && t0.triangles.SequenceEqual(t1.triangles), label+" sibling collider mismatch");
                        Object.DestroyImmediate(t0);
                        Object.DestroyImmediate(t1);
                    }
                    Mesh main=garden[w,s,v,0,0], sibling=garden[w,s,v,1,0];
                    Check(!main.vertices.SequenceEqual(sibling.vertices),label+" identical sibling");
                    // Render bounds include gust clearance. Measure rest geometry directly.
                    Vector3 Span(Mesh m)
                    {
                        var vertices=m.vertices;
                        var box=new Bounds(vertices[0],Vector3.zero);
                        foreach(var point in vertices) box.Encapsulate(point);
                        return box.size;
                    }
                    var size=Span(main);
                    var otherSize=Span(sibling);
                    var report=new Record {
                        world=w==0?"Vesper":"Ochre",species=a.SpeciesName.Replace(" ",""),index=v,name=a.Name,trait=a.Traits,habitat=a.Habitat,
                        parentSeed=a.ParentSeed,varietySeed=a.VarietySeed,seed=a.Seed,siblingSeed=b.Seed,siblings=2,
                        triangles=main.triangles.Length/3,siblingTriangles=sibling.triangles.Length/3,
                        height=size.y,siblingHeight=otherSize.y,width=size.x,siblingWidth=otherSize.x
                    };
                    records.Add(report);
                    Debug.Log($"GROWN {label} family {report.parentSeed} variety {report.varietySeed} seed {report.seed} sibling {report.siblingSeed} near {report.triangles} tris");
                }
            }
            File.WriteAllText(dest+"lineages.json","[\n"+string.Join(",\n",records.Select(r=>JsonUtility.ToJson(r)))+"\n]");
            Debug.Log($"METRICS mesh reproduction on 144 builds, 24 sibling pairs and six trunks. Failures {errors}");
        }
        static GameObject Place(int w,int s,int v,int l,float x,float z,float r=0,float scale=1,int sibling=0)
        {
            var go=new GameObject("Specimen");
            objects.Add(go);
            go.transform.position=new Vector3(x,Height(x,z)-.009f,z);
            go.transform.localScale=Vector3.one*scale;
            go.transform.rotation=Quaternion.Euler(0,r,0);
            go.AddComponent<MeshFilter>().sharedMesh=garden[w,s,v,sibling,l];
            go.AddComponent<MeshRenderer>().sharedMaterial=material;
            return go;
        }
        static void Clear()
        {
            foreach(var obj in objects) Object.DestroyImmediate(obj);
            objects.Clear();
        }
        public static void Inspect()
        {
            try
            {
                if(!Application.isBatchMode || string.IsNullOrEmpty(dest))throw new InvalidOperationException("Set FLORA_GALLERY in a separate batch project.");
                CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
                Directory.CreateDirectory(dest);
                ShaderUtil.allowAsyncCompilation=false;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
                CloudVolume.Bind();
                Grow();
                Setup();
                Direction();
                bool treesOnly=Environment.GetEnvironmentVariable("FLORA_TREES_ONLY")=="1";
                for(int w=0;w<2;w++)
                    for(int s=0;s<(treesOnly?1:4);s++)
                        Study(w,s,treesOnly);
                if(!treesOnly) RecordWind();
                RenderTexture.ReleaseTemporary(buffer);
                foreach(var shader in new[]{"Heliopause/Flora","Hidden/FloraBefore","Hidden/ProbeNow","Hidden/ProbeBefore"})
                    Check(!ShaderUtil.ShaderHasError(Shader.Find(shader)),"shader error "+shader);
                Debug.Log($"LINEAGE COMPLETE issues={errors}");
                EditorApplication.Exit(errors==0?0:1);
            }
            catch(Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(2);
            }
        }
        static void Setup()
        {
            Shader shader=Shader.Find("Heliopause/Flora");
            Debug.Log("BOTANY "+SystemInfo.graphicsDeviceName+" "+QualitySettings.renderPipeline+" "+shader+" supported="+shader.isSupported);
            material=new Material(shader){enableInstancing=true};
            var light=new GameObject("sun").AddComponent<Light>();
            light.type=LightType.Directional;
            light.transform.rotation=Quaternion.Euler(35,-128,0);
            light.intensity=1.45f;
            light.shadows=LightShadows.Soft;
            light.shadowBias=.18f;
            light.shadowNormalBias=.08f;
            RenderSettings.sun=light;
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.45f,.54f,.65f);
            RenderSettings.fog=true;
            RenderSettings.fogMode=FogMode.ExponentialSquared;
            RenderSettings.fogColor=new Color(.58f,.65f,.72f);
            RenderSettings.fogDensity=.012f;
            camera=new GameObject("camera").AddComponent<Camera>();
            camera.nearClipPlane=.03f;
            camera.farClipPlane=450;
            camera.targetTexture=new RenderTexture(1440,1440,24);
            camera.allowMSAA=true;
            camera.enabled=false;
            camera.clearFlags=CameraClearFlags.Skybox;
            RenderSettings.skybox = new Material(Shader.Find("Skybox/Procedural"));
            var data=camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing=true;
            data.requiresDepthTexture=true;
            data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var volume=new GameObject("Camera exposure").AddComponent<Volume>();
            volume.isGlobal=true;
            volume.priority=10;
            var profile=ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile=profile;
            var tone=profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom=profile.Add<Bloom>(true);
            bloom.threshold.Override(.71f);
            bloom.intensity.Override(.43f);
            bloom.scatter.Override(.68f);
            bloom.highQualityFiltering.Override(true);
            var vignette=profile.Add<Vignette>(true);
            vignette.intensity.Override(.29f);
            vignette.smoothness.Override(.56f);
            var adjust=profile.Add<ColorAdjustments>(true);
            adjust.postExposure.Override(.26f);
            adjust.contrast.Override(5);
            adjust.saturation.Override(-8);
            focus=profile.Add<DepthOfField>(true);
            focus.mode.Override(DepthOfFieldMode.Gaussian);
            focus.highQualitySampling.Override(true);
            LoadBeds();
            Shader.SetGlobalVector("_FloraWind",new Vector4(7,0,2,7.3f));
            Shader.SetGlobalVector("_FloraUp",Vector3.up);
            Shader.SetGlobalVector("_FloraEast",Vector3.right);
            Shader.SetGlobalVector("_FloraNorth",Vector3.forward);
            var calm=new Vector4[EngineWash.OutletCount];
            Shader.SetGlobalVectorArray(EngineWash.JetMouth,calm);
            Shader.SetGlobalVectorArray(EngineWash.JetDirection,calm);

            Shader.SetGlobalVector("_GroundLight",Vector4.one);
            camera.aspect=1;
        }
        static DepthOfField focus;
        static Material bed;
        static Texture2D rock,disp;
        static void LoadBeds()
        {
            string shore=Application.dataPath+"/Heliopause/Shore/";
            rock=new Texture2D(2,2,TextureFormat.RGB24,true,false);
            rock.LoadImage(System.IO.File.ReadAllBytes(shore+"seaside_rock_diff_2k.jpg"));
            disp=new Texture2D(2,2,TextureFormat.RGB24,true,true);
            disp.LoadImage(System.IO.File.ReadAllBytes(shore+"rocks_ground_01_disp_1k.jpg"));
            bed=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            bed.SetTexture("_BaseMap",rock);
            bed.SetFloat("_Smoothness",.37f);
        }
        static float Height(float x,float z)
        {
            var d=Mathf.Sqrt(x*x+z*z);
            var t=Mathf.Clamp01(d*.9f);
            var wave=.09f*Mathf.Sin(x*.77f-z*.36f)+.18f*Mathf.Sin(x*2.23f+z*.78f)*Mathf.Sin(z*.73f);
            return (disp.GetPixelBilinear(x*.57f,z*.57f).r-.5f)*.073f+
                (Mathf.PerlinNoise(x*.63f+2.15f,z*.92f)-.5f)*.2f*t+wave*t
                +Mathf.SmoothStep(0,1,Mathf.InverseLerp(2,10,z))*(Mathf.PerlinNoise(.2f*x,.18f*z)*1.3f);
        }
        static void Terrain(int w,int s)
        {
            bed.color=w==0?new Color(.51f,.56f,.56f):new Color(.94f,.76f,.54f);
            int n=208; float size=s==0?45:s==1?13:7;
            var pts=new Vector3[(n+1)*(n+1)];
            var uv=new Vector2[pts.Length];var tri=new int[n*n*6];
            for(int j=0;j<=n;j++)
            for(int i=0;i<=n;i++)
            {
                float xx=i/(float)n*2-1;
                float zz=j/(float)n*2-1;
                float x=xx*(.9f+size*xx*xx),z=zz*(.9f+size*zz*zz);
                int k=j*(n+1)+i;
                pts[k]=new Vector3(x,Height(x,z),z);
                uv[k]=new Vector2(x,z)*.37f;
                if(i==0||j==0) continue;
                int r=((j-1)*n+i-1)*6;
                tri[r]=k-n-2;tri[r+1]=k-1;tri[r+2]=k;
                tri[r+3]=k-n-2;tri[r+4]=k;tri[r+5]=k-n-1;
            }
            var m=new Mesh{vertices=pts,triangles=tri,uv=uv};
            m.RecalculateNormals();
            var go=new GameObject("Outcrop");
            objects.Add(go);
            go.AddComponent<MeshFilter>().sharedMesh=m;
            go.AddComponent<MeshRenderer>().sharedMaterial=bed;
        }

        static void SetAtmosphere(float seconds,float density,float rain)
        {
            Shader.SetGlobalVector("_AirMass",new Vector4(Squall.Aerosol(0),Squall.Aerosol(1),seconds,density));
            Shader.SetGlobalFloat("_RainAmount",rain);
        }

        static void Study(int w,int s,bool treesOnly)
        {
            OceanWorld.World=w;
            Shader.SetGlobalFloat("_WorldVariant",w);
            Clear();
            bool dry=w==1;
            float h= s==0?9.55f:s==1?1.85f:s==2?.60f:.47f;
            RenderSettings.sun.transform.rotation=Quaternion.Euler(s==0?22:34,dry?151:-141,0);
            RenderSettings.sun.intensity=dry?1.81f:2.3f;
            RenderSettings.sun.color=dry?new Color(1,.84f,.68f):new Color(1,.94f,.84f);
            RenderSettings.sun.shadowBias=.037f;
            RenderSettings.sun.shadowNormalBias=.046f;
            RenderSettings.fogColor=dry?new Color(.76f,.56f,.43f):new Color(.47f,.56f,.59f);
            RenderSettings.fogDensity=s==0?.031f:s==1?.084f:.195f;
            RenderSettings.skybox.SetFloat("_AtmosphereThickness",dry?1.12f:.84f);
            RenderSettings.skybox.SetColor("_SkyTint",dry?new Color(.6f,.47f,.32f):new Color(.32f,.48f,.52f));
            RenderSettings.skybox.SetFloat("_Exposure",.91f);
            // Still portraits use the settled canopy moisture at this rainfall.
            float rain=dry?0:.53f;
            SetAtmosphere(0,Squall.DensityAt(0),rain);
            Shader.SetGlobalVector("_FloraDrift",new Vector4(0,0,Mathf.Sqrt(rain),rain));
            Shader.SetGlobalVector("_TrunkWind",new Vector4(2.4f,0,.29f,2.5f));
            Shader.SetGlobalVector("_BoughWind",new Vector4(2.4f,0,.29f,2.5f));
            Shader.SetGlobalVector("_FloraWind",new Vector4(2.4f,0,.29f,2.5f));
            Terrain(w,s);
            var rng=new System.Random(389+s);
            float Rand()=>(float)rng.NextDouble();
            var rotation=new[]{-23f,35f,21f,24f,27f,7f,8f,54f}[s+w*4];

            var hero=Place(w,s,0,0,0,0,rotation);
            var mesh=hero.GetComponent<MeshFilter>();
            hero.transform.position=Vector3.up*(Height(0,0)-.006f);
            void Background(int species,int num,float half,float z0,float z1,float spacing,float scale,float minDist=0)
            {
                for(int i=0;i<num;i++)
                {
                    float x=half*(2*Rand()-1),z=Mathf.Lerp(z0,z1,Rand());
                    if(Mathf.Sqrt(x*x+z*z)<spacing || z<0 && Mathf.Abs(x)<minDist)continue;
                    Place(w,species,rng.Next(3),z>8?2:z>2.9f?1:0,x,z,360*Rand(),(.42f+.83f*Rand())*scale,rng.Next(2));
                    objects.Last().transform.position=new Vector3(x,Height(x,z)-.016f,z);
                }
            }
            if(s==0)
            {
                Background(0,25,32,17,43,19,.73f);
                Background(1,190,17,-15,19,1,1,3);
                Background(2,390,14,-15,12,.5f,1.3f,2);
                Background(3,1000,13,-15,15,.4f,1.2f);
            }
            else
            {
                Background(0,13,11,4,6,4.5f,.77f);
                Background(1,29,7,2.6f,8,2.9f,.62f);
                Background(2,85,4,.88f,4,1.4f,.73f);
                Background(3,275,5,-.5f,5,s==1?.74f:.59f,.72f,s==1?.77f:.57f);
                Background(3,66,.88f,-.62f,1f,s==1?.51f:.41f,.30f,.39f);
            }
            var fill=new GameObject("Bounce");
            objects.Add(fill);
            var lamp=fill.AddComponent<Light>();
            lamp.type=LightType.Point;
            lamp.color=dry?new Color(.76f,.89f,1):new Color(.84f,.95f,1);
            lamp.range=h*3.4f;
            lamp.intensity=h*h*1.19f;
            lamp.transform.position=new Vector3(.71f*h,.84f*h,-.68f*h);

            if(treesOnly)
            {
                TreeFilm(w,mesh);
                Clear();
                return;
            }

            float elev=new[]{-.075f,.27f,.30f,.29f,-.035f,.25f,.47f,.14f}[w*4+s];
            var rot=Quaternion.LookRotation(new Vector3(0,-elev,1));
            var local=Quaternion.Inverse(rot)*hero.transform.rotation;
            var bounds=new Bounds(Vector3.zero,Vector3.zero);
            for(int v=0;v<3;v++)for(int p=0;p<2;p++)
                foreach(var pt in garden[w,s,v,p,0].vertices)bounds.Encapsulate(local*pt);
            float fov=31f;
            float extent=Mathf.Max(bounds.extents.x,bounds.extents.y);
            float d=extent*1.22f/Mathf.Tan(.5f*fov*Mathf.Deg2Rad)+.46f*bounds.extents.z;
            var target=hero.transform.position+rot*bounds.center;
            var position=target-rot*Vector3.forward*d;
            focus.gaussianStart.Override(d*1.22f);
            focus.gaussianEnd.Override(d*1.7f);
            focus.gaussianMaxRadius.Override(1.47f);
            camera.fieldOfView=fov;
            camera.transform.SetPositionAndRotation(position,rot);
            camera.Render();
            for(int v=0;v<3;v++)for(int p=0;p<2;p++)
            {
                mesh.sharedMesh=garden[w,s,v,p,0];
                var record=records[w*12+s*3+v];
                var name=record.world+"-"+record.species+"-"+v+(p==0?"":"-sibling");
                camera.Render();
                var old=RenderTexture.active;
                RenderTexture.active=camera.targetTexture;
                var image=new Texture2D(1440,1440,TextureFormat.RGB24,false,false);
                image.ReadPixels(new Rect(0,0,image.width,image.height),0,0,false);
                File.WriteAllBytes(dest+name+".png",image.EncodeToPNG());
                Object.DestroyImmediate(image);
                RenderTexture.active=old;
                Debug.Log($"RENDER {name} distance={d:F2}m");
            }
            Clear();
        }
    }
}
#endif
