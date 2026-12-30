using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using Mode=Heliopause.HeldTools.ClawMode;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The one multi-tool, the claw. HELIOPAUSE_LOOK_VIEWS=claw-hand for all four modes in the
    // hand with their belt pictures, claw-show for the four side by side, on the ground, half
    // way open and in the hand of another pilot.
    public static partial class LookViews
    {
        static (Quaternion flat,float yaw) ClawLight()
        {
            // The sun over the left shoulder.
            var sun=SolarSystem.Observe(game).Direction;
            float yaw=Mathf.Atan2(-sun.x,-sun.z)*Mathf.Rad2Deg+40;
            return (Quaternion.Euler(0,yaw,0),yaw);
        }

        [LookView("claw-turn")]
        static IEnumerator ClawTurn(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Pack.Reset();
            Helmet(false);
            var (flat,yaw)=ClawLight();
            Place(spot-flat*Vector3.forward*5,yaw);
            yield return Frames(60);
            var stage=game.gameObject.AddComponent<ClawStage>();
            stage.Tools=game.Tools;
            stage.Film=true;
            yield return Grip(Tool.Mover);
            Face(yaw,28);
            yield return Frames(40);
            float step=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/30;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using(var film=System.IO.File.Create(System.IO.Path.Combine(Folder,"claw-film.txt")))
                yield return Minute("claw",6,t=>
                {
                    // Reverse on the way back from Look, then hold Dig through opening.
                    stage.Mode=t switch { <.6f=>Mode.Dig, <1.7f=>Mode.Scan, <2.8f=>Mode.Build,
                        <3.8f=>Mode.Look, <3.94f=>Mode.Scan, <4.5f=>Mode.Look, _=>Mode.Dig };
                    Face(yaw,28);
                    Squeeze(t>=4.5f?MouseButton.Left:null);
                    Press();
                    if(t>=4.5f && !game.Tools.MouthOpen)
                        Expect(game.Cutter.Doing==GroundTool.Work.None,"no earth through closed blades");
                    if(t>5.5f) Expect(game.Tools.MouthOpen,"Dig opens after reversal");
                    Grab(image);
                    var frame=image.EncodeToJPG(92);
                    film.Write(frame,0,frame.Length);
                });
            Squeeze(null);
            Press();
            Time.captureDeltaTime=step;
            UnityEngine.Object.Destroy(image);
            UnityEngine.Object.Destroy(stage);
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
            var tools=game.Tools;
            for(int i=0;i<400 && !tools.PrintClaw();i++) yield return Frames(1);
            if(!tools.PrintClaw()) throw new InvalidOperationException("no belt pictures of the multi-tool");
            var table=(Array)typeof(Items).GetField("table",Static).GetValue(null);
            foreach(Mode mode in Enum.GetValues(typeof(Mode))) table.SetValue(new Items.Info("Multi-tool   "+mode,"","",1,5),(int)HeldTools.Stand(mode));
            var stage=game.gameObject.AddComponent<ClawStage>();
            stage.Tools=tools;
            Place(spot-flat*Vector3.forward*5,yaw);
            yield return Frames(60);
            // Digging last, before that there is no hole.
            foreach(var mode in new[]{Mode.Build,Mode.Scan,Mode.Look,Mode.Dig})
            {
                var now=HeldTools.Stand(mode);
                var store=game.Pack.Store;
                store.Clear();
                store.Slots[0]=ItemStack.Of(Tool.Cartridge); store.Slots[4]=ItemStack.Of(Tool.Kit); store.Slots[5]=ItemStack.Of(Tool.Foam); store.Slots[6]=ItemStack.Of(now);
                for(int i=Inventory.BeltSize;i<Inventory.BeltSize+8;i++) if(store.Takes(i,Tool.Steel)) store.Slots[i]=ItemStack.Of(Tool.Steel,Items.Of(Tool.Steel).Limit);
                store.Revision++;
                stage.Mode=mode;
                yield return Frames(10);
                yield return Grip(now);
                float down=mode switch { Mode.Dig=>30, Mode.Build=>20, _=>8 };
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
            UnityEngine.Object.Destroy(stage);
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
                t.GetComponent<MeshRenderer>().sharedMaterial=tools.RealClaw(Mode.Build).finish[0];
            }
            Plate(new Vector3(0,-.009f,.17f),new Vector3(1.5f,.018f,.33f));
            Plate(new Vector3(0,.291f,.47f),new Vector3(1.5f,.018f,.27f));
            HeldTools.ClawRig Stand(Transform parent,Mode mode,Vector3 at,Quaternion turn)
            {
                var rig=tools.Display(parent,mode,gone);
                rig.Root.SetLocalPositionAndRotation(at,turn);
                rigs.Add(rig);
                return rig;
            }
            void Hoseless(HeldTools.ClawRig rig) => rig.Root.Find("Hose").gameObject.SetActive(false);
            for(int i=0;i<8;i++)
                Hoseless(Stand(bench,(Mode)(i%4),new Vector3(-.54f+.36f*(i%4),i<4?.106f:.406f,i<4?.16f:.46f),Quaternion.Euler(0,i<4?-128:-14,0)));
            static long Count(IEnumerable<MeshFilter> parts) => parts.Sum(f=>{ long n=0; for(int s=0;s<f.sharedMesh.subMeshCount;s++) n+=f.sharedMesh.GetIndexCount(s)/3; return n; });
            for(int i=0;i<4;i++)
            {
                var seen=rigs[i].Root.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled && r.GetComponent<MeshFilter>() && r.transform.name!="Screen").ToArray();
                Debug.Log($"LOOK claw {(Mode)i} {Count(seen.Select(r=>r.GetComponent<MeshFilter>()))} triangles without hose, {seen.Length} parts, {seen.Sum(r=>r.sharedMaterials.Length)} draws");
            }
            Debug.Log($"LOOK claw hose {Count(new[]{rigs[0].Root.Find("Hose").GetComponent<MeshFilter>()})} triangles, soil hose {game.Tools.Real(Tool.Mover).mesh.triangles.Length/3}");
            if(rigs.Select(r=>r.Root.Find("Body").GetComponent<MeshFilter>().sharedMesh).Distinct().Count()!=1) throw new InvalidOperationException("the body is not the same in all modes");
            var look=top+flat*new Vector3(0,.255f,.25f);
            yield return Still("claw-four",look+flat*new Vector3(0,.75f,-3.6f),look,Vector3.up,14.2f);
            UnityEngine.Object.Destroy(bench.gameObject);

            // On the ground, as one mesh.
            var (mesh,finish)=tools.RealClaw(Mode.Build);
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
            var hold=typeof(CrewSuit).GetMethod("Hold",Instance);
            HeldTools.ClawRig theirs=null;
            Transform crew=null;
            foreach(var (name,mode,pitch) in new[]{("dig",Mode.Dig,30f),("scan",Mode.Scan,0f)})
            {
                for(int i=0;i<40;i++)
                {
                    mate.Show(feet,turn,pitch,Vector3.zero,false,false,1/30f);
                    hold.Invoke(mate,new object[]{Tool.Builder,false});
                    // The game puts the open hand away when it hears what a pilot holds.
                    ((MeshRenderer)typeof(CrewSuit).GetField("palm",Instance).GetValue(mate)).enabled=false;
                    crew=GameObject.Find("Crew 1").transform;
                    if(theirs==null)
                    {
                        var grip=crew.Find("Tool grip");
                        foreach(Transform t in grip) t.localScale=Vector3.zero;
                        theirs=Stand(grip,mode,Vector3.zero,Quaternion.identity);
                    }
                    theirs.Rest(mode);
                    theirs.Plumb(crew);
                    yield return Frames(1);
                }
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
