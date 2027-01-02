using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using Key=UnityEngine.InputSystem.Key;
using Mode=Heliopause.HeldTools.ClawMode;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The one multi-tool, the claw. HELIOPAUSE_LOOK_VIEWS=claw-hand for all three modes in the
    // hand with their belt pictures, claw-show for the three side by side, on the ground
    // and in the hand of another pilot.
    public static partial class LookViews
    {
        static (Quaternion flat,float yaw) ClawLight()
        {
            // The sun over the left shoulder.
            var sun=SolarSystem.Observe(game).Direction;
            float yaw=Mathf.Atan2(-sun.x,-sun.z)*Mathf.Rad2Deg+40;
            return (Quaternion.Euler(0,yaw,0),yaw);
        }

        static IEnumerator TakeMultiTool()
        {
            var store=game.Pack.Store;
            store.Clear();
            store.Slots[0]=ItemStack.Of(Tool.Cartridge);
            store.Slots[4]=ItemStack.Of(Tool.Kit);
            store.Slots[5]=ItemStack.Of(Tool.Foam);
            store.Slots[6]=ItemStack.Of(Tool.Grip);
            for(int i=Inventory.BeltSize;i<Inventory.BeltSize+8;i++)
                if(store.Takes(i,Tool.Steel)) store.Slots[i]=ItemStack.Of(Tool.Steel,Items.Of(Tool.Steel).Limit);
            store.Revision++;
            yield return Frames(10);
            yield return Grip(Tool.Grip);
        }

        static void SetMode(Mode mode)
        {
            var store=game.Pack.Store;
            if(store.Slots[6].Mode==(GripMode)mode) return;
            store.Slots[6].Mode=(GripMode)mode;
            store.Revision++;
        }

        [LookView("claw-shelter")]
        static IEnumerator ClawShelter(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            var pack=game.Pack;
            pack.Reset();
            pack.Store.Clear();
            var tools=new[]{Tool.Grip,Tool.Lamp,Tool.Kit};
            for(int i=0;i<tools.Length;i++) pack.Store.Slots[i]=ItemStack.Of(tools[i]);
            pack.Store.Revision++;
            var site=HomeViews.ToolShelter(game);
            game.Home.Locate(site,out var origin,out var axes);
            Stand(origin+axes*new Vector3(-.75f,.05f,-.4f),axes.eulerAngles.y,0);
            yield return Frames(90);
            var eye=game.eyes.transform;
            for(int i=0;i<=tools.Length;i++)
            {
                if(i==tools.Length)
                {
                    pack.Use(game,i-1);
                    site.Cable=new HomeCable { Carrier=game.FreightPeer, Ship=-1 };
                }
                else
                {
                    if(pack.Held!=tools[i]) pack.Use(game,i);
                    if(tools[i]==Tool.Lamp && !pack.LampOn) pack.SwitchLamp(game);
                }
                foreach(var (label,yaw,pitch) in new[]{("wall",90f,7f),("door",180f,8f),("furnace",0f,38f)})
                {
                    game.Home.Locate(site,out origin,out axes);
                    var forward=axes*Quaternion.Euler(0,yaw,0)*Vector3.forward;
                    var from=origin+axes*new Vector3(0,1.25f,-.45f);
                    var hit=Physics.RaycastAll(from,forward,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                        .Where(h=>h.collider!=game.GetComponent<CharacterController>()).OrderBy(h=>h.distance).First();
                    var feet=hit.point-forward*.30f-axes*Vector3.up*1.2f;
                    Stand(feet,axes.eulerAngles.y+yaw,pitch);
                    yield return Frames(32);
                    var item=i==tools.Length?"cable":tools[i].ToString().ToLowerInvariant();
                    var hand=eye.Find("Hand instruments");
                    float gap=Vector3.Dot(hit.point-eye.position,forward);
                    float depth=0;
                    void Measure(Bounds b,Matrix4x4 matrix)
                    {
                        for(int k=0;k<8;k++)
                        {
                            var v=b.center+Vector3.Scale(b.extents,new Vector3((k&1)==0?-1:1,(k&2)==0?-1:1,(k&4)==0?-1:1));
                            depth=Mathf.Max(depth,Vector3.Dot(matrix.MultiplyPoint3x4(v)-eye.position,forward));
                        }
                    }
                    if(i<tools.Length)
                    {
                        foreach(var mesh in hand.GetComponentsInChildren<MeshRenderer>())
                            if(mesh.enabled) Measure(mesh.localBounds,mesh.localToWorldMatrix);
                    }
                    else if(game.Home.End(site,out var tip,out var way,out var turn,out float scale))
                        Measure(HomeParts.Of(HomeParts.Part.Plug,0).bounds,Matrix4x4.TRS(origin+axes*(tip-way*(.1f*scale)),axes*turn,Vector3.one*scale));
                    Debug.Log($"LOOK shelter {label} {item} held={game.Tools.Current} gap={gap:F3} depth={depth:F3} clearance={gap-depth:F3}");
                    Save($"shelter-{label}-{item}");
                }
            }
        }

        [LookView("claw-screens")]
        static IEnumerator ClawScreens(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Resize(2560,1440);
            game.Pack.Reset();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            var prior=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/30;
            float yaw=0,pitch=0;
            yield return AimClawAtIron(spot,hud,(y,p)=>{ yaw=y; pitch=p; });
            var feet=game.transform.position;
            var face=game.Cutter.Mining.Point;
            yield return Screens("day");

            for(int t=0;t<400000;t+=120)
                if(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+t).Direction.y<-.28f)
                {
                    BinarySystem.Advance(t);
                    break;
                }
            yield return Frames(90);
            yield return Screens("night");

            // Open a shallow pit beside the same unbroken iron face.
            for(int t=0;t<400000;t+=120)
                if(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+t).Direction.y>.3f)
                {
                    BinarySystem.Advance(t);
                    break;
                }
            GroundWrecks.game=game;
            var (x,z)=Under(feet);
            GroundWrecks.Dig(x,HeightOf(feet),z,1.75f);
            for(int i=0;i<900;i++) { yield return null; if(i>30 && DugGround.Idle) break; }
            Stand(feet,yaw,pitch);
            yield return Frames(90);
            yield return Screens("pit");
            Time.captureDeltaTime=prior;

            IEnumerator Screens(string scene)
            {
                foreach(var mode in new[]{Mode.Scan,Mode.Look,Mode.Dig})
                {
                    SetMode(mode);
                    Look(face);
                    yield return Frames(45);
                    if(mode==Mode.Scan)
                    {
                        Squeeze(MouseButton.Right);
                        Press();
                        yield return Frames(45);
                    }
                    if(mode==Mode.Dig)
                    {
                        Squeeze(MouseButton.Left);
                        Press();
                        for(int i=0;i<24 && game.Cutter.Mining.Progress<.55f;i++) yield return Frames(1);
                    }
                    Debug.Log($"LOOK {scene} {mode} {game.Tools.Reading} grade {game.Pack.Scanner.Assay} ore {game.Cutter.Mining.Ore} progress {game.Cutter.Mining.Progress}");
                    Save("claw-"+scene+"-"+(mode==Mode.Dig?"iron":mode.ToString().ToLowerInvariant()));
                    Squeeze(null);
                    Press();
                    yield return Frames(15);
                }
                Face(yaw+(scene=="night"?115:-115),38);
                yield return Frames(35);
                Squeeze(MouseButton.Left);
                Press();
                yield return Frames(13);
                Debug.Log($"LOOK {scene} soil {game.Cutter.Doing} level {game.Cutter.Level}");
                Save("claw-"+scene+"-soil");
                Squeeze(null);
                Press();
                yield return Frames(15);
            }
        }

        [LookView("claw-run")]
        static IEnumerator ClawRun(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Pack.Reset();
            Helmet(false);
            game.GetComponent<Instruments>().enabled=false;
            var ship=game.Model.transform;
            var start=ship.TransformPoint(new Vector3(19,0,-9));
            float yaw=Quaternion.LookRotation(ship.position-start).eulerAngles.y;
            Place(start,yaw);
            yield return Frames(60);
            yield return TakeMultiTool();
            SetMode(Mode.Dig);
            Face(yaw,5);
            yield return Frames(45);
            float prior=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/60;
            Press(Key.W,Key.LeftShift);
            for(int i=0;i<100;i++)
            {
                yield return Frames(1);
                if(i>40 && game.Feet.Sprinting && Mathf.Sin(2*Mathf.PI*game.Feet.StridePhase)>.94f) break;
            }
            Debug.Log($"LOOK claw-run sprinting={game.Feet.Sprinting} pace={game.Feet.Pace:F1}");
            Save("claw-run");
            Press();
            Time.captureDeltaTime=prior;
        }

        [LookView("claw-hand")]
        static IEnumerator ClawHand(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Pack.Reset();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            var (flat,yaw)=ClawLight();
            Place(spot-flat*Vector3.forward*5,yaw);
            yield return Frames(60);
            // Digging last, before that there is no hole.
            foreach(var mode in new[]{Mode.Scan,Mode.Look,Mode.Dig})
            {
                if(game.Pack.Held!=Tool.Grip) yield return TakeMultiTool();
                SetMode(mode);
                for(int i=0;i<400 && !game.Tools.Portrait(game.Pack.Store.Slots[6]);i++) yield return Frames(1);
                Expect(game.Tools.Portrait(game.Pack.Store.Slots[6]),"multi-tool belt picture");
                float down=mode switch { Mode.Dig=>30, _=>8 };
                Face(yaw,down);
                yield return Frames(50);
                if(mode==Mode.Dig)
                {
                    Squeeze(MouseButton.Left);
                    for(int i=0;i<75;i++) { Face(yaw+i*.2f,down); Press(); yield return Frames(1); }
                }
                Save("claw-hand-"+mode.ToString().ToLowerInvariant());
                Squeeze(null);
                Press();
                yield return Frames(10);
            }
        }

        // Record real strokes once, then play the same stream back at the other glove.
        // ffmpeg -f mjpeg -framerate 24 -i claw-silent.txt -pix_fmt yuv420p claw.mp4
        [LookView("claw-film")]
        static IEnumerator ClawFilm(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Pack.Reset();
            Helmet(false);
            game.GetComponent<Instruments>().enabled=false;
            var (flat,yaw)=ClawLight();
            Place(spot-flat*Vector3.forward*5,yaw);
            yield return Frames(60);
            yield return TakeMultiTool();
            var skin=new List<Vector3>();
            IEnumerator Clearance(string name,HeldTools.ClawRig tool,Transform wrist,Transform spine,Action<float,bool> pose)
            {
                var pipe=tool.Root.Find("Hose").GetComponent<MeshFilter>();
                foreach(bool low in new[]{false,true})
                {
                    float fore=10,upper=10,chest=10;
                    foreach(float angle in new[]{-85f,-60,-30,0,30,45,55,60,65,70,75,80,85,89})
                    {
                        for(int i=0;i<28;i++) { pose(angle,low); yield return Frames(1); }
                        // The view can resume after Footing poses the walking arm but before
                        // LateUpdate fits the wrist to the tool. Measure the held pose.
                        if(tool==game.Tools.InHand) game.Tools.HoldClaw(1,0);
                        else tool.Plumb(spine);
                        pipe.sharedMesh.GetVertices(skin);
                        float Gap(Vector3 p,Transform a)
                        {
                            var line=a.parent.position-a.position;
                            var off=p-a.position;
                            return (off-line*Mathf.Clamp01(Vector3.Dot(off,line)/line.sqrMagnitude)).magnitude;
                        }
                        foreach(var v in skin)
                        {
                            var point=pipe.transform.TransformPoint(v);
                            fore=Mathf.Min(fore,Gap(point,wrist));
                            upper=Mathf.Min(upper,Gap(point,wrist.parent));
                            var q=spine.InverseTransformPoint(point);
                            if(q.y>0 && q.y<.55f) chest=Mathf.Min(chest,new Vector2(q.x,q.z).magnitude);
                        }
                    }
                    string gap=$"LOOK claw {name} crouched {low} hose to bones fore {fore*1000:F0} mm upper {upper*1000:F0} mm spine {chest*1000:F0} mm";
                    Debug.Log(gap);
                    // Tools/Blender/suit.py sleeve, including the seams and shoulder binding.
                    if(fore<.08f || upper<.1f || chest<.18f) throw new InvalidOperationException(gap);
                }
            }
            yield return Clearance("hand",game.Tools.InHand,game.Feet.RightWrist,game.Feet.Spine,(angle,low)=>
            {
                if(low) Press(Key.LeftCtrl); else Press();
                Face(yaw,angle);
            });
            Press();
            Face(yaw,32);
            yield return Frames(45);
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=System.IO.File.Create(System.IO.Path.Combine(Folder,"claw-silent.txt"));
            void Capture()
            {
                Grab(image);
                var frame=image.EncodeToJPG(92);
                film.Write(frame,0,frame.Length);
            }
            var frames=new List<(Mode mode,GroundStream.Source flow)>();
            float prior=Time.captureDeltaTime;
            const float dt=1f/24;
            Time.captureDeltaTime=dt;
            foreach(var mode in new[]{Mode.Scan,Mode.Look,Mode.Dig})
            {
                SetMode(mode);
                for(int i=0;i<(mode==Mode.Dig?92:24);i++)
                {
                    bool work=mode==Mode.Dig && i>=16;
                    Face(yaw+(work?Mathf.Min(16,(i-16)*.43f):0),32);
                    Squeeze(!work?null:i<50?MouseButton.Left:i>=58 && i<86?MouseButton.Right:null);
                    Press();
                    yield return Frames(1);
                    var cut=game.Cutter;
                    var record=cut.Told;
                    Capture();
                    frames.Add((mode,new GroundStream.Source { Doing=record.Doing,Brush=cut.Brush,Level=cut.Level,
                        Stuff=cut.Stuff,Load=record.Load,Outward=cut.Outward }));
                }
            }
            if(!frames.Any(f=>f.flow.Doing==GroundTool.Work.Take) || !frames.Any(f=>f.flow.Doing==GroundTool.Work.Give))
                throw new InvalidOperationException("The film needs both strokes");
            Debug.Log($"LOOK claw strokes {string.Join(", ",frames.GroupBy(f=>f.flow.Doing).Select(g=>g.Key+" "+g.Count()))}");
            game.enabled=false;
            var feet=Ground(spot);
            var turn=flat*Quaternion.Euler(0,150,0);
            using var mate=new CrewSuit(game,1);
            Mode remote=Mode.Dig;
            void Pose(float pitch,bool crouch)
            {
                mate.Show(feet,turn,pitch,Vector3.zero,false,crouch,dt);
                mate.Hold(Tool.Grip,false,(GripMode)remote);
            }
            Pose(0,false);
            var parts=(SuitRig)typeof(CrewSuit).GetField("rig",Instance).GetValue(mate);
            var rig=mate.Claw;
            using var stream=new GroundStream(game,game.Cutter.Stream);
            yield return Clearance("mate",rig,parts.Right.Wrist,parts.Spine,Pose);
            var eye=feet+turn*new Vector3(1.95f,1.46f,.18f);
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(feet+turn*new Vector3(0,1.05f,.28f)-eye));
            game.eyes.fieldOfView=43;
            for(int i=0;i<30;i++) { Pose(0,false); yield return Frames(1); }
            var watch=new System.Diagnostics.Stopwatch();
            for(int i=0;i<frames.Count;i++)
            {
                var (mode,flow)=frames[i];
                remote=mode;
                Pose(32*Mathf.Clamp01((i-90)/20f),false);
                watch.Start();
                rig.Flow(flow.Doing,flow.Level,dt,false,HeldTools.GlassLight(game));
                rig.Plumb(parts.Spine);
                watch.Stop();
                flow.Mouth=rig.Mouth.position;
                flow.Way=rig.Mouth.forward;
                flow.Contact=Ground(feet+turn*new Vector3(0,0,2.2f));
                stream.Tick(flow,null,false,dt);
                yield return Frames(1);
                Capture();
            }
            Debug.Log($"LOOK claw flow and hose {watch.Elapsed.TotalMilliseconds/frames.Count:F3} ms CPU per frame");
            UnityEngine.Object.Destroy(image);
            Time.captureDeltaTime=prior;
            game.enabled=true;
        }

        [LookView("claw-show")]
        static IEnumerator ClawShow(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Pack.Reset();
            Helmet(false);
            var (flat,yaw)=ClawLight();
            Place(spot-flat*Vector3.forward*5,yaw);
            yield return Frames(60);
            game.GetComponent<Instruments>().enabled=false;
            var tools=game.Tools;
            var gone=new List<Panel>();
            var rigs=new List<HeldTools.ClawRig>();

            // Noses in front, and the same four from behind above them.
            var top=Ground(spot+flat*new Vector3(-5,0,-3))+Vector3.up*.9f;
            var bench=new GameObject("bench").transform;
            bench.SetPositionAndRotation(top,flat);
            void Plate(Vector3 at,Vector3 size)
            {
                var t=GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                t.SetParent(bench,false);
                t.localPosition=at; t.localScale=size;
                t.GetComponent<MeshRenderer>().sharedMaterial=tools.Real(new ItemStack { Item=Tool.Grip, Count=1, Mode=GripMode.Dig }).finish[0];
            }
            Plate(new Vector3(0,-.009f,.17f),new Vector3(1.5f,.018f,.33f));
            Plate(new Vector3(0,.291f,.47f),new Vector3(1.5f,.018f,.27f));
            HeldTools.ClawRig Stand(Transform parent,Mode mode,Vector3 at,Quaternion turn)
            {
                var rig=tools.DisplayClaw(parent,mode,gone);
                rig.Root.SetLocalPositionAndRotation(at,turn);
                rigs.Add(rig);
                return rig;
            }
            void Hoseless(HeldTools.ClawRig rig) => rig.Root.Find("Hose").gameObject.SetActive(false);
            var heads=new[]{Mode.Dig,Mode.Scan,Mode.Look};
            for(int i=0;i<6;i++)
                Hoseless(Stand(bench,heads[i%3],new Vector3(-.36f+.36f*(i%3),i<3?.106f:.406f,i<3?.16f:.46f),Quaternion.Euler(0,i<3?-128:-14,0)));
            static long Count(IEnumerable<MeshFilter> parts) => parts.Sum(f=>{ long n=0; for(int s=0;s<f.sharedMesh.subMeshCount;s++) n+=f.sharedMesh.GetIndexCount(s)/3; return n; });
            for(int i=0;i<heads.Length;i++)
            {
                var seen=rigs[i].Root.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled && r.GetComponent<MeshFilter>() && r.transform.name!="Screen").ToArray();
                Debug.Log($"LOOK claw {heads[i]} {Count(seen.Select(r=>r.GetComponent<MeshFilter>()))} triangles without hose, {seen.Length} parts, {seen.Sum(r=>r.sharedMaterials.Length)} draws");
            }
            Debug.Log($"LOOK claw hose {Count(new[]{rigs[0].Root.Find("Hose").GetComponent<MeshFilter>()})} triangles, soil hose {game.Tools.Real(Tool.Mover).mesh.triangles.Length/3}");
            if(rigs.Select(r=>r.Root.Find("Body").GetComponent<MeshFilter>().sharedMesh).Distinct().Count()!=1) throw new InvalidOperationException("the body is not the same in all modes");
            var look=top+flat*new Vector3(0,.255f,.25f);
            yield return Still("claw-four",look+flat*new Vector3(0,.75f,-3.6f),look,Vector3.up,14.2f);
            UnityEngine.Object.Destroy(bench.gameObject);

            // On the ground, as one mesh.
            var (mesh,finish)=tools.Real(new ItemStack { Item=Tool.Grip, Count=1, Mode=GripMode.Dig });
            var thing=new GameObject("Multi-tool on the ground");
            thing.AddComponent<MeshFilter>().sharedMesh=mesh;
            thing.AddComponent<MeshRenderer>().sharedMaterials=finish;
            thing.transform.rotation=flat*Quaternion.Euler(0,60,-90);
            thing.transform.position=Ground(spot+flat*new Vector3(4.5f,0,0))+Vector3.up*(mesh.bounds.max.x+.004f);
            var middle=thing.transform.TransformPoint(mesh.bounds.center);
            yield return Still("claw-ground",middle+flat*new Vector3(-.12f,.62f,-.72f),middle,Vector3.up,36);
            UnityEngine.Object.Destroy(thing);

            // With another pilot, whose hose has to find the pack.
            var feet=Ground(spot);
            var turn=flat*Quaternion.Euler(0,150,0);
            using var mate=new CrewSuit(game,1);
            foreach(var (name,mode,pitch) in new[]{("dig",Mode.Dig,30f),("scan",Mode.Scan,0f)})
            {
                for(int i=0;i<40;i++)
                {
                    mate.Show(feet,turn,pitch,Vector3.zero,false,false,1/30f);
                    mate.Hold(Tool.Grip,false,(GripMode)mode);
                    yield return Frames(1);
                }
                var theirs=mate.Claw;
                Expect(theirs.Mode==mode,"crew multi-tool mode");
                // How far the skin of the hose stays off the bones of the arm.
                var parts=typeof(CrewSuit).GetField("rig",Instance).GetValue(mate) as SuitRig;
                var pipe=theirs.Root.Find("Hose");
                var (wrist,elbow,shoulder)=(parts.Right.Wrist.position,parts.Right.Wrist.parent.position,parts.Right.Wrist.parent.parent.position);
                static float Off(Vector3 p,Vector3 a,Vector3 b) => (p-a-(b-a)*Mathf.Clamp01(Vector3.Dot(p-a,b-a)/(b-a).sqrMagnitude)).magnitude;
                var skin=pipe.GetComponent<MeshFilter>().sharedMesh.vertices.Select(pipe.TransformPoint).ToArray();
                Debug.Log($"LOOK claw mate {name} hose to forearm bone {1000*skin.Min(p=>Off(p,wrist,elbow)):F0} mm, to upper arm bone {1000*skin.Min(p=>Off(p,elbow,shoulder)):F0} mm");
                yield return Still("claw-mate-"+name,feet+turn*new Vector3(-.75f,1.4f,1.55f),feet+turn*new Vector3(0,1.15f,.2f),Vector3.up,42);
                yield return Still("claw-mate-"+name+"-side",feet+turn*new Vector3(1.7f,1.35f,-.5f),feet+turn*new Vector3(0,1.15f,.1f),Vector3.up,42);
            }
            foreach(var p in gone) p.Dispose();
            foreach(var rig in rigs) rig.Dispose();
        }
    }
}
