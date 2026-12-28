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
    public static partial class SounderChecks
    {
        static partial void CheckWaterline(KestrelModel ship);
        static partial void CheckPressure(KestrelModel ship);
        static partial void CheckType(KestrelModel ship);
        static partial void CheckEngines(KestrelModel ship);
        static partial void Record(string label,KestrelModel ship,Transform rig,string folder);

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
            int stations=0;
            KestrelModel donor=null;
            Fleet.Select(null);
            var support=new LandingSupport();
            foreach(var type in new[]{ShipType.Kestrel,ShipType.Sounder})
            {
                bool heavy=type==ShipType.Sounder;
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
                if(!heavy)
                {
                    donor=model;
                    stations=KestrelHull.Stations.Length;
                }
                var plating=model.Parts.Where(p=>p.Name.Contains("Sounder / ")).ToArray();
                if(heavy) CheckBay(model,donor);
                else Require(plating.Length==0,"survey cutter has no freighter parts");
                type.Walls.Build(rig);
                Record(label,model,rig,captures);
                var structure=rig.Find(KestrelWalk.StructureName);
                var group=structure.Find(WalkHull.Cladding);
                var plates=structure.Find(WalkHull.Plating);
                Require(plates && plates.GetComponent<BoxCollider>(),label+" hull plating");
                Require((group!=null)==heavy,label+" walking surfaces");
                if(heavy)
                {
                    Require(plating.Length>0 && KestrelHull.Stations.Length>stations,"freight contact patches");
                    Require(KestrelHull.Hull.Any(b=>b.max.z>15.4f),"prow swept volume");
                    float Depth(Vector3 up)=>HullSweep.GroundOffset(up,false)-LandingGear.Feet[0].y;
                    Require(KestrelHull.Hull.Any(b=>b.Contains(new(2.48f,1.32f,-15.5f))) &&
                        !KestrelHull.Hull.Any(b=>b.Contains(new(3.1f,1,-15))),"bay wall and drive gap");
                    Require(Depth(Vector3.forward)>17.86f && Depth(Vector3.down)>4.80f &&
                        Depth(Vector3.left)>7.18f && Depth(Vector3.right)>7.18f,"roll and stern bearings");
                    Require(Mathf.Abs(HullSweep.GroundOffset(Vector3.up,true))<.001f &&
                        KestrelHull.Underside.Any(b=>b.min.z<=-17.57f),"feet and stern ridge support");
                    Require(type.Walls.Loads(new(2.62f,1.12f,-15.9f),Vector3.left) &&
                        !type.Walls.Loads(new(4.15f,1.12f,-12),Vector3.left),"pressurized wall, dry engine");
                    Require(KestrelLiner.SternSeal(new(1.925f,1,-17.944f),Vector3.forward,20,out var lip) &&
                        (type.Walls.Inside(lip,true)-lip).normalized==Vector3.forward &&
                        !KestrelLiner.SternSeal(new(0,1,-17.87f),Vector3.forward,33,out _) &&
                        !KestrelLiner.SternSeal(new(1.925f,1,-17.87f),Vector3.forward,14,out _),
                        "only a direct, hard jamb impact tears the gate seal");
                    Require(lenses.Count(p=>p.Bounds.center.z>14)==2,"forward beams on new stem");
                    var bounds=group.GetComponents<BoxCollider>().Select(c=>c.bounds).ToArray();
                    bool Obstructed(float x,float y,float z)=>bounds.Any(b=>b.Contains(new Vector3(x,y,z)));
                    Require(Obstructed(0,.12f,15.15f),"foredeck collision");
                    Require(!Obstructed(3.3f,.25f,-4.1f),"starboard door clearance");
                    Require(!Obstructed(.91f,1.35f,8.92f),"helm clearance");
                    Require(!Obstructed(0,1.48f,-7.28f),"reactor clearance");
                    var guest=new GameObject("Guest").transform;
                    ShipType.Kestrel.Walls.Build(guest);
                    var visitor=guest.Find(KestrelWalk.StructureName);
                    Require(visitor.Find(WalkHull.Plating) && !visitor.Find(WalkHull.Cladding) &&
                        Fleet.Active==type,"guest isolation");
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
                        var socket=KestrelDrives.Socket(circuit,side,type);
                        Require(Physics.Raycast(socket.mouth,-socket.normal,out var hit,.25f,1<<2)
                            && Vector3.Distance(hit.point,socket.point)<.008f,$"{circuit} seat {side} {hit.point:F4}");
                    }
                }
                drives.Finish();
                KestrelHelm.Mount(model);
                Boarding(captures,label,rig,model);
                rig.gameObject.SetActive(false);
            }
            Fleet.Select(null);
            Require(KestrelHull.Stations.Length==stations,"restore Kestrel after Sounder");
            Debug.Log("PASS ship geometry, controls, lamps, switch, visitor and deck clearance");
        }

        static void CheckBay(KestrelModel ship,KestrelModel donor)
        {
            CheckDriveBanks(ship,donor);
            var shared=donor.Parts.Count(p=>!ship.Replaces(p));
            Require(ship.Parts.Count(p=>!ship.Replaces(p))==shared,"shared rig");
            var shutters=ship.Parts.Where(p=>p.Parent.StartsWith("Wind shutter ")).ToArray();
            Require(shutters.Select(p=>p.Parent).Distinct().Count()==4,"paired telescoping shutters");
            foreach(var finish in new[]{"K / opaline titanium","K / ablation shield","K / deep ocean enamel"})
            {
                var panels=shutters.Where(p=>p.Material==finish).ToArray();
                var paint=ship.Finish(finish);
                Require(panels.Select(p=>p.Parent).Distinct().Count()==4 &&
                    panels.All(p=>p.Renderer.sharedMaterial==paint) &&
                    paint.color!=donor.Finish(finish).color,"shutter paint "+finish);
            }
            var travel=new Bounds();
            travel.SetMinMax(new(4.539f,-1.133f,-5.678f),new(4.602f,2.060f,-2.522f));
            foreach(var part in ship.Parts.Where(p=>p.Name.Contains("Sounder / ")))
                Clear(part,travel,"Shutter sweep");
            var clearance=new Bounds();
            clearance.SetMinMax(new(-2.179f,.021f,-17.61f),new(2.179f,2.649f,-9.301f));
            var access=new Bounds();
            access.SetMinMax(new(-.53f,.064f,-17.61f),new(.53f,1.94f,-9.14f));
            foreach(var part in ship.Parts)
            {
                Clear(part,access,"Engineering passage");
                // These assemblies moved onto the inside of the new hold.
                if(part.Path=="Kestrel/Engineering" || part.Name=="Kestrel moving Isolator" ||
                    part.Name=="Kestrel joinery" || part.Name=="Reactor   /   shield and bus") continue;
                Clear(part,clearance,"Bay");
            }
            static void Clear(KestrelModel.Part part,Bounds space,string label)
            {
                if(!space.Intersects(part.Bounds)) return;
                var vertices=part.Mesh.vertices;
                var triangles=part.Mesh.triangles;
                for(int i=0;i<triangles.Length;i+=3)
                {
                    var region=new Bounds(vertices[triangles[i]],Vector3.zero);
                    region.Encapsulate(vertices[triangles[i+1]]);
                    region.Encapsulate(vertices[triangles[i+2]]);
                    if(space.Intersects(region))
                        throw new InvalidOperationException($"{label} blocked by {part.Path}/{part.Name} at {region}");
                }
            }
            var preview=new GameObject("Layer check");
            preview.SetActive(false);
            var layer=KestrelModel.LoadPreview(preview.transform,ShipType.Sounder);
            var hull=KestrelModel.LoadPreview(preview.transform,ShipType.Kestrel);
            Require(layer.Parts.Count+shared==ship.Parts.Count,"preview part parity");
            Require(donor.Parts.Where(ship.Replaces).All(layer.Replaces),"omissions retained on preview");
            Require(hull.Parts.Count(layer.Replaces)==donor.Parts.Count(layer.Replaces),"reverse preview parity");
            Debug.Log("PASS clear stern aperture, freighter bay and preview substitutions");
        }

        static void CheckDriveBanks(KestrelModel ship,KestrelModel donor)
        {
            bool Axial(KestrelModel.Part p)=>p.Name.EndsWith("induction compressor",StringComparison.Ordinal);
            Require(donor.Parts.Where(Axial).Select(p=>p.Name).Distinct().Count()==2 &&
                !ship.Parts.Any(Axial),"unmodified Kestrel pair and no severed axial units in Sounder");
            var bank=ship.Parts.Where(p=>p.Name=="Sounder / Engineering drive bank")
                .SelectMany(p=>p.Mesh.vertices).ToArray();
            Require(bank.Length>0 && bank.All(p=>Mathf.Abs(p.x)>=.82f && Mathf.Abs(p.x)<=2.04f &&
                p.z> -9.28f && p.z< -6.02f && p.y>=-.001f && p.y<1.94f),"drive bank outside aisle and clear of both bulkheads");
            foreach(int s in new[]{-1,1})
                foreach(float z in new[]{-6.846f,-8.446f})
                {
                    bool At(float x,float y,float radius)=>bank.Any(p=>Mathf.Abs(p.x-s*x)<.024f &&
                        Mathf.Abs(p.y-y)<.025f && Mathf.Abs(p.z-z)<radius);
                    Require(At(2.008f,1.60f,.58f) && At(1.923f,1.577f,.05f),"liner and socket "+z);
                    Require(At(1.146f,.51f,.05f) && At(1.73f,.51f,.05f),"paired deck saddles "+z);
                    Require(At(1.35f,1.52f,.23f) && At(1.817f,1.856f,.23f),"coolant lines seated at both ends "+z);
                }
            Debug.Log("PASS Sounder four wall sockets, deck saddles, coolant feeds and center aisle");
        }

        static void Boarding(string directory,string name,Transform rig,KestrelModel model)
        {
            BoxCollider Panel()
            {
                var panel=new GameObject("Boarding probe").AddComponent<BoxCollider>();
                panel.transform.SetParent(rig,false);
                return panel;
            }
            var deck=Panel();
            var shoe=Panel();
            var guards=new[]{Panel(),Panel()};
            var entry=BoardingSteps.BuildKestrelEntry(rig,rig,model,part=>part.Transform,deck,shoe,guards);
            var shutter=BoardingSteps.BuildShutter(rig,model,part=>part.Transform);
            Vector3 Stairs(float deployment,bool blocked=false) => BoardingSteps.PoseKestrel(
                rig,entry.upper,entry.lower,entry.rails,deck,shoe,guards,-33,deployment,false,blocked,shutter);
            void Pressure(float aperture)
            {
                BoardingSteps.Slide(entry.aft,entry.fore,entry.seal,aperture);
                Physics.SyncTransforms();
                // Standing capsule from the lobby through the pressure door to the stairhead.
                bool blocked=Physics.CapsuleCast(new(1.35f,.35f,KestrelWalk.Entrance),
                    new(1.35f,1.5f,KestrelWalk.Entrance),.29f,Vector3.right,out var hit,2.35f);
                if(aperture<1) Require(blocked && hit.collider==entry.seal,name+" seal blocks transit");
                else Require(!blocked,$"{name} open passage blocked by {hit.collider?.name}");
            }
            for(int i=0;i<=20;i++)
            {
                float t=i/20f;
                Stairs(t);
                bool ready=i==20;
                Require(deck.enabled==ready && shoe.enabled==ready && guards.All(g=>g.enabled==ready),
                    $"{name} premature or missing walk surface at {t:P0}");
                if(t<.18f) continue;
                foreach(var blade in shutter)
                    foreach(var renderer in blade.GetComponentsInChildren<MeshRenderer>())
                        Require(renderer.bounds.max.z<KestrelWalk.Entrance-.98f ||
                            renderer.bounds.min.z>KestrelWalk.Entrance+.98f,
                            $"{name} {renderer.name} intrudes into stairwell at {t:P0}");
            }
            Stairs(1,true);
            Require(!deck.enabled && !shoe.enabled && guards.All(g=>!g.enabled),name+" obstructed stair");
            var tip=Stairs(1);
            Require(Mathf.Abs(tip.y+2.25f)<.03f && tip.x>7,name+" foot at landing level");
            Pressure(0);
            Pressure(.75f);
            Pressure(1);
            Pressure(0);
            Debug.Log($"PASS {name} shutter travel, ramp floor and guards, pressure seal and standing clearance");
            CargoDoor.Rig gate=null;
            if(model.Type.Stern)
            {
                gate=new CargoDoor.Rig(rig);
                foreach(float stroke in new[]{0f,.5f,1f})
                {
                    gate.Pose(stroke);
                    Physics.SyncTransforms();
                    foreach(int side in new[]{1,-1})
                    {
                        float z=CargoDoor.Plane+1.2f*side;
                        var eye=new Vector3(0,1.60f,z);
                        var pad=side==1?CargoDoor.ForwardPad:CargoDoor.AftPad;
                        Require(Physics.Raycast(eye,pad-eye,out var button,1.85f) &&
                            button.transform==gate.Root && gate.Target(button.collider),
                            $"cargo rocker occluded on side {side} at {stroke:P0}");
                        bool blocked=Physics.CapsuleCast(new(.22f,.37f,z),new(.22f,1.49f,z),
                            .29f,Vector3.back*side,out var hit,2.4f);
                        Require(stroke==1?!blocked:blocked && hit.transform.parent==gate.Root,
                            $"cargo gate {stroke:P0} transit from {side} hit {hit.collider?.name}");
                    }
                }
                Debug.Log("PASS Sounder cargo gate standing clearance and rocker reach on both sides");
            }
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
            if(name=="Sounder")
            {
                // Inspect the bare portal, then fit the same hold and gate used in flight.
                Capture("bay",new(.03f,1.32f,-19.26f),new(0,1.31f,-9),87);
                _=new CargoInterior(rig,false);
                _=new CargoRamp(rig,false);
                gate.Pose(0);
                Capture("cargo-seal",new(0,1.42f,-11.63f),new(0,1.08f,CargoDoor.Plane),65);
            }
            Capture("side",new(43,6,8),new(0,1.2f,-1.49f),25.4f);
            Capture("front",new(28,8,33),new(0,.66f,4.36f),20.5f);
            Capture("stern",new(29,12,-39),new(0,1.42f,-4.21f),23.3f);
            Capture("nose",new(1.3f,3.2f,29),new(0,1.22f,5),26);
            Capture("helm",new(.91f,1.35f,8.92f),new(.91f,.91f,15),61);
            // The shoe protrudes 2.5 m past the shutter. Keep it in frame
            // and use exactly the same lens after the ramp folds.
            void Starboard(string view) => Capture(view,new(11.1f,1.4f,-4.1f),new(4,-.3f,-4.1f),66);
            Starboard("ramp");
            Capture("pressure",new(.66f,1.39f,-4.10f),new(2.68f,1.016f,-4.1f),63);
            Pressure(1);
            Capture("open",new(.66f,1.39f,-4.10f),new(2.68f,1.016f,-4.1f),63);
            Pressure(0);
            Stairs(0);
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
            if(gate!=null)
            {
                Capture("cargo-forward",new(0,1.47f,-7.91f),new(0,1.08f,CargoDoor.Plane),68);
                gate.Pose(1);
                Capture("cargo-passage",new(0,1.47f,-7.91f),new(0,1.08f,CargoDoor.Plane),68);
            }
            Capture("manifold",new(-.63f,1.39f,-7.39f),new(1.36f,1.02f,-7.73f),61);
        }
    }
}
#endif
