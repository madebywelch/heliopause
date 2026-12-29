#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // Copied into a disposable project, in the same assembly as the ship.
    public static partial class KestrelChecks
    {
        static partial void CheckWaterline(KestrelModel ship);
        static partial void CheckPressure(KestrelModel ship);
        static partial void CheckType(KestrelModel ship);
        static partial void CheckEngines(KestrelModel ship);
        static partial void Record(string label,KestrelModel ship,Transform rig,string folder);

        static void Require(bool condition,string label)
        {
            if(!condition) throw new InvalidOperationException("Kestrel check failed: "+label);
        }

        public static void Run()
        {
            if(!Application.isBatchMode || Application.isPlaying)
                throw new InvalidOperationException("Use an isolated Editor batch.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            AudioListener.pause=true;
            ShaderUtil.allowAsyncCompilation=false;
            var captures=Environment.GetEnvironmentVariable("HELIOPAUSE_CAPTURES");
            Fleet.Select(null);
            var support=new LandingSupport();
            var type=ShipType.Kestrel;
            Fleet.Select(type);
            Require(support.grade.Length>=LandingSupport.Stations.Length,"old support during selection");
            string label=type.Name;
            var rig=new GameObject(label).transform;
            var time=System.Diagnostics.Stopwatch.StartNew();
            var model=KestrelModel.Load(rig,type);
            Debug.Log($"LOAD {label} {time.ElapsedMilliseconds} ms, {model.Parts.Count} material passes, "+
                $"{model.Parts.Sum(x=>x.Mesh.vertexCount)} vertices, {KestrelHull.Stations.Length} stations");
            Require(model.Type==type,label+" selection");
            Require(model.Parts.Count(p=>p.Material=="K / silica laminate")==2,label+" panoramic glass");
            CheckWaterline(model);
            CheckPressure(model);
            CheckType(model);
            CheckEngines(model);
            var lenses=model.Parts.Where(p=>p.Name.StartsWith("Refractor")).ToArray();
            Require(lenses.Length==20 && lenses.Select(p=>p.Name).Distinct().Count()==20,label+" unique lights");
            var lights=lenses.Select(p=>p.Bounds.center).ToArray();
            foreach(var bed in model.Parts.Where(p=>p.Name=="Marker bed"))
                foreach(var vertex in bed.Mesh.vertices)
                {
                    // The longest curved keel lamp extends 425 mm from its optical centre.
                    if(!lights.Any(light=>(vertex-light).sqrMagnitude<.45f*.45f))
                        throw new InvalidOperationException($"{label} empty approach light socket at {vertex}");
                }
            type.Walls.Build(rig);
            Record(label,model,rig,captures);
            var structure=rig.Find(KestrelWalk.StructureName);
            var group=structure.Find("Freighter plating");
            var plates=structure.Find(WalkHull.Plating);
            Require(plates && plates.GetComponent<BoxCollider>(),label+" hull plating");
            Require(!group,label+" walking surfaces");
            Physics.SyncTransforms();
            var drives=new KestrelDrives(model,rig);
            foreach(DriveLayout.Circuit circuit in Enum.GetValues(typeof(DriveLayout.Circuit)))
            {
                var left=drives.Mount(circuit,-1);
                var right=drives.Mount(circuit,1);
                Require(Vector3.Distance(Vector3.Reflect(left.mouth,Vector3.right),right.mouth)<.001f,
                    label+" mirrored "+circuit);
            }
            drives.Finish();
            KestrelHelm.Mount(model);
            Boarding(captures,label,rig,model);
            rig.gameObject.SetActive(false);
            Fleet.Select(null);
            Debug.Log("PASS ship geometry, controls, lamps, switch and deck clearance");
        }

        static void Boarding(string directory,string name,Transform rig,KestrelModel model)
        {
            var entry=BoardingSteps.BuildKestrelEntry(rig,rig,model,part=>part.Transform);
            var shutter=BoardingSteps.BuildShutter(rig,model,part=>part.Transform);
            void Pressure(float aperture)
            {
                BoardingSteps.Slide(entry.aft,entry.fore,entry.seal,aperture);
                Physics.SyncTransforms();
                // Standing capsule from the lobby through the pressure door to the sill.
                bool blocked=Physics.CapsuleCast(new(1.35f,.35f,KestrelWalk.Entrance),
                    new(1.35f,1.5f,KestrelWalk.Entrance),.29f,Vector3.right,out var hit,2.35f);
                if(aperture<1) Require(blocked && hit.collider==entry.seal,name+" seal blocks transit");
                else Require(!blocked,$"{name} open passage blocked by {hit.collider?.name}");
            }
            for(int i=0;i<=20;i++)
            {
                float t=i/20f;
                BoardingSteps.OpenShutter(shutter,t);
                if(t<.18f) continue;
                foreach(var blade in shutter)
                    foreach(var renderer in blade.GetComponentsInChildren<MeshRenderer>())
                        Require(renderer.bounds.max.z<KestrelWalk.Entrance-.98f ||
                            renderer.bounds.min.z>KestrelWalk.Entrance+.98f,
                            $"{name} {renderer.name} intrudes into porch at {t:P0}");
            }
            Pressure(0);
            Pressure(.75f);
            Pressure(1);
            Pressure(0);
            Debug.Log($"PASS {name} shutter travel, pressure seal and standing clearance");
            if(string.IsNullOrEmpty(directory)) return;
            Directory.CreateDirectory(directory);
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.49f,.53f,.59f);
            var sun=new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(rig);
            sun.type=LightType.Directional;
            sun.transform.rotation=Quaternion.Euler(47,-135,0);
            sun.intensity=2.25f;
            sun.shadows=LightShadows.Soft;
            var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.SetParent(rig);
            floor.transform.position=new Vector3(0,-2.26f,0);
            floor.transform.localScale=Vector3.one*150;
            floor.GetComponent<Renderer>().sharedMaterial=
                new Material(Shader.Find("Universal Render Pipeline/Lit")){color=new Color(.43f,.47f,.49f)};
            var cam=new GameObject("Camera").AddComponent<Camera>();
            cam.transform.SetParent(rig);
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color(.47f,.60f,.78f);
            cam.GetUniversalAdditionalCameraData().antialiasing=AntialiasingMode.FastApproximateAntialiasing;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing=true;
            void Capture(string view,Vector3 position,Vector3 target,float fov)
            {
                cam.transform.position=position;
                cam.transform.LookAt(target);
                cam.fieldOfView=fov;
                var rt=RenderTexture.GetTemporary(1650,810,24,RenderTextureFormat.ARGB32);
                var previous=RenderTexture.active;
                var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGBA32,false);
                try
                {
                    cam.targetTexture=rt;
                    cam.Render();
                    RenderTexture.active=rt;
                    tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                    var pixels=tex.GetRawTextureData<Color32>();
                    int low=765,high=0,magenta=0;
                    for(int i=0;i<pixels.Length;i+=37)
                    {
                        var p=pixels[i];
                        int value=p.r+p.g+p.b;
                        low=Math.Min(low,value);
                        high=Math.Max(high,value);
                        if(p.r>235 && p.g<25 && p.b>235) magenta++;
                    }
                    Require(high-low>60 && magenta<100,$"{name} blank capture or shader failure in {view}");
                    File.WriteAllBytes(Path.Combine(directory,name+"-"+view+".png"),tex.EncodeToPNG());
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(tex);
                    cam.targetTexture=null;
                    RenderTexture.active=previous;
                    RenderTexture.ReleaseTemporary(rt);
                }
            }
            Capture("side",new(43,6,8),new(0,1.2f,-1.49f),25.4f);
            Capture("front",new(28,8,33),new(0,.66f,4.36f),20.5f);
            Capture("stern",new(29,12,-39),new(0,1.42f,-4.21f),23.3f);
            Capture("nose",new(1.3f,3.2f,29),new(0,1.22f,5),26);
            Capture("helm",new(.91f,1.35f,8.92f),new(.91f,.91f,15),61);
            // Keep the same lens for the deployed and stowed ladder.
            void Starboard(string view) => Capture(view,new(11.1f,1.4f,-4.1f),new(4,-.3f,-4.1f),66);
            var ladder=new BoardingLadder(model.transform,model.Type);
            ladder.Pose(1,1,ladder.Full);
            Starboard("ramp");
            Capture("pressure",new(.66f,1.39f,-4.10f),new(2.68f,1.016f,-4.1f),63);
            Pressure(1);
            Capture("open",new(.66f,1.39f,-4.10f),new(2.68f,1.016f,-4.1f),63);
            Pressure(0);
            ladder.Pose(0,0,ladder.Full);
            BoardingSteps.OpenShutter(shutter,0);
            Capture("flight",new(28,8,33),new(0,.66f,4.36f),20.5f);
            Starboard("shutter");
            Capture("quarter",new(7.45f,2.35f,-.5f),new(4.5f,.46f,-4.1f),56);
            Capture("under",new(10.84f,-1.87f,14.98f),new(0,.15f,10),35);
            // In the empty inspection scene there is no runtime fixture controller.
            foreach(float z in new[]{-6.7f,-8.46f})
            {
                var strip=new GameObject("Engineering inspection").AddComponent<Light>();
                strip.transform.SetParent(rig);
                strip.transform.localPosition=new(0,1.88f,z);
                strip.type=LightType.Point;
                strip.range=3.6f;
                strip.color=new Color(1,.84f,.71f);
                strip.intensity=1.75f;
            }
            Capture("engineering",new(.08f,1.56f,-5.89f),new(0,1.09f,-8.71f),64);
            Capture("manifold",new(-.63f,1.39f,-7.39f),new(1.36f,1.02f,-7.73f),61);
        }
    }
}
#endif
