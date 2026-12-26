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
    public static class SounderChecks
    {
        static void Require(bool condition,string label)
        {
            if(!condition) throw new InvalidOperationException("Sounder check failed: "+label);
        }

        public static void Run()
        {
            if(!Application.isBatchMode || Application.isPlaying)
                throw new InvalidOperationException("Use an isolated Editor batch.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            AudioListener.pause=true;
            ShaderUtil.allowAsyncCompilation=false;
            var captures=Environment.GetEnvironmentVariable("HELIOPAUSE_CAPTURES");
            int stations=0,baseParts=0;
            Sounder.Select(false);
            var support=new LandingSupport();
            foreach(bool heavy in new[]{false,true})
            {
                Sounder.Select(heavy);
                Require(support.grade.Length>=LandingSupport.Stations.Length,"old support during selection");
                string label=heavy?"Sounder":"Kestrel";
                var rig=new GameObject(label).transform;
                var time=System.Diagnostics.Stopwatch.StartNew();
                var model=KestrelModel.Load(rig);
                Debug.Log($"LOAD {label} {time.ElapsedMilliseconds} ms, {model.Parts.Count} material passes, "+
                    $"{model.Parts.Sum(x=>x.Mesh.vertexCount)} vertices, {KestrelHull.Stations.Length} stations");
                Require(model.IsSounder==heavy,label+" selection");
                Require(model.Parts.Count(p=>p.Material=="K / silica laminate")==2,label+" panoramic glass");
                var lenses=model.Parts.Where(p=>p.Name.StartsWith("Refractor")).ToArray();
                Require(lenses.Length==20 && lenses.Select(p=>p.Name).Distinct().Count()==20,label+" unique lights");
                if(!heavy)
                {
                    baseParts=model.Parts.Count;
                    stations=KestrelHull.Stations.Length;
                }
                var plating=model.Parts.Where(p=>p.Name.Contains("Sounder / ")).ToArray();
                Require(plating.Length==model.Parts.Count-baseParts,label+" shared rig");
                KestrelWalk.Build(rig);
                var group=rig.Find(KestrelWalk.StructureName+"/Sounder hull");
                Require((group!=null)==heavy,label+" walking surfaces");
                if(heavy)
                {
                    Require(plating.Length>0 && KestrelHull.Stations.Length>stations,"freight contact patches");
                    Require(KestrelHull.Hull.Any(b=>b.max.z>15.4f),"prow swept volume");
                    Require(lenses.Count(p=>p.Bounds.center.z>14)==2,"forward beams on new stem");
                    var bounds=group.GetComponents<BoxCollider>().Select(c=>c.bounds).ToArray();
                    bool Obstructed(float x,float y,float z)=>bounds.Any(b=>b.Contains(new Vector3(x,y,z)));
                    Require(Obstructed(0,.12f,15.15f),"foredeck collision");
                    Require(!Obstructed(3.3f,.25f,-4.1f),"starboard door clearance");
                    Require(!Obstructed(.91f,1.35f,8.92f),"helm clearance");
                    Require(!Obstructed(0,1.48f,-7.28f),"reactor clearance");
                    var guest=new GameObject("Guest").transform;
                    KestrelWalk.Build(guest,false);
                    Require(!guest.Find(KestrelWalk.StructureName+"/Sounder hull") && Sounder.Active,"guest isolation");
                    guest.gameObject.SetActive(false);
                    foreach(var part in plating.Where(WeatherShell.Pressure))
                    {
                        part.Renderer.gameObject.layer=2;
                        part.Renderer.gameObject.AddComponent<MeshCollider>().sharedMesh=part.Mesh;
                    }
                }
                Physics.SyncTransforms();
                var drives=new KestrelDrives(model,rig);
                foreach(DriveLayout.Circuit circuit in Enum.GetValues(typeof(DriveLayout.Circuit)))
                {
                    var left=drives.Mount(circuit,-1);
                    var right=drives.Mount(circuit,1);
                    Require(Vector3.Distance(Vector3.Reflect(left.mouth,Vector3.right),right.mouth)<.001f,
                        label+" mirrored "+circuit);
                    if(!heavy) continue;
                    foreach(int side in new[]{-1,1})
                    {
                        var socket=KestrelDrives.Socket(circuit,side,true);
                        Require(Physics.Raycast(socket.mouth,-socket.normal,out var hit,.25f,1<<2)
                            && Vector3.Distance(hit.point,socket.point)<.008f,$"{circuit} seat {side} {hit.point:F4}");
                    }
                }
                drives.Finish();
                KestrelHelm.Mount(model);
                if(!string.IsNullOrEmpty(captures)) Preview(captures,label,rig);
                rig.gameObject.SetActive(false);
            }
            Sounder.Select(false);
            Require(KestrelHull.Stations.Length==stations,"restore Kestrel after Sounder");
            Debug.Log("PASS ship geometry, controls, lamps, switch, visitor and deck clearance");
        }

        static void Preview(string directory,string name,Transform rig)
        {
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
                cam.targetTexture=rt;
                cam.Render();
                RenderTexture.active=rt;
                var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false,false);
                tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(directory,name+"-"+view+".png"),tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                cam.targetTexture=null;
                RenderTexture.active=null;
                RenderTexture.ReleaseTemporary(rt);
            }
            Capture("side",new(38,6,8),new(0,.64f,.72f),25.4f);
            Capture("front",new(28,8,33),new(0,.66f,4.36f),20.5f);
            Capture("stern",new(24,12,-33),new(0,.62f,-2.58f),21.2f);
            Capture("helm",new(.91f,1.35f,8.92f),new(.91f,.91f,15),61);
            Capture("ramp",new(9.8f,1.4f,-4.1f),new(4,.5f,-4.1f),61);
            Capture("under",new(10.84f,-1.87f,14.98f),new(0,.15f,10),35);
        }
    }
}
#endif
