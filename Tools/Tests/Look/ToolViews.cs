using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The tools of the belt as a player meets them: at rest and at work in the hand,
    // close up from both sides, in the pack and lying on the ground.
    // HELIOPAUSE_LOOK_VIEWS=tool-builder, tool-hose, tool-monocular, tool-scanner or tool-foam.
    public static partial class LookViews
    {
        [LookView("oil-canister")]
        static IEnumerator OilCanister(Vector3 spot,Vector3 light) => OilTrip(false);

        [LookView("oil-pour")]
        static IEnumerator OilPour(Vector3 spot,Vector3 light) => OilTrip(true);

        static IEnumerator OilTrip(bool pour)
        {
            yield return Home();
            Helmet(false);
            game.Pack.Reset();
            var pack=game.Pack.Store;
            var ship=game.Stores;
            var drill=game.Drill;
            var bed=drill.Finder.First;
            int before=drill.Store.Used(bed);
            var vent=drill.Seep(OceanWorld.World,game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius);
            var at=Quaternion.Inverse(game.Rotation)*new Vector3(vent.x,0,vent.y);
            float yaw=Mathf.Atan2(-at.x,-at.z)*Mathf.Rad2Deg;
            Place(at+at.normalized*1.4f,yaw);
            yield return Frames(60);
            var can=Print.Table[Print.Row(Tool.Canister)-1].Thing;
            pack.Slots[0]=can;
            pack.Revision++;
            float empty=pack.Kg;
            yield return Grip(Tool.Canister);
            Face(yaw,54);
            yield return Frames(40);
            Squeeze(MouseButton.Left);
            bool half=false;
            for(int i=0;i<600 && pack.Slots[0].OilLevel<1;i++)
            {
                Press();
                yield return Frames(1);
                if(half || pack.Slots[0].OilLevel<.45f) continue;
                half=true;
                if(!pour) Save("oil-canister-filling");
                var saved=new JourneyRecord();
                game.Pack.Capture(saved);
                var copy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(saved));
                var wells=JsonUtility.FromJson<WellRecord>(JsonUtility.ToJson(drill.Capture()));
                var field=new PoolStore();
                if(!Inventory.ValidPack(copy) || !field.Restore(wells.Beds) ||
                    field.Used(bed)-before!=copy.Pack[0].Charge) throw new InvalidOperationException("Oil lost in snapshot");
            }
            Squeeze(null);
            Press();
            Face(yaw,12);
            yield return Frames(40);
            if(!pour) Save("oil-canister-full");
            int slot=ship.Room(Tool.Canister);
            if(!half || drill.Store.Used(bed)-before!=ItemStack.OilCapacity || Mathf.Abs(pack.Kg-empty-16.6f)>.001f ||
                !Items.Move(pack,0,pack.Revision,ship,slot,ship.Revision) ||
                !Items.Move(ship,slot,ship.Revision,pack,0,pack.Revision) || pack.Slots[0].Charge!=ItemStack.OilCapacity)
                throw new InvalidOperationException($"Oil trip failed, vent {vent}, oil {pack.Slots[0].Charge}, ship slot {slot}");
            Debug.Log($"LOOK canister {pack.Slots[0].Charge} g on return, {drill.Store.Used(bed)-before} g taken");
            if(!pour) yield break;

            pack.Slots[1]=ItemStack.Of(Tool.Tripod);
            pack.Revision++;
            yield return Grip(Tool.Canister);
            Face(yaw,3);
            yield return Frames(30);
            var eye=game.eyes.transform;
            var forward=Vector3.ProjectOnPlane(eye.forward,Vector3.up).normalized;
            var hole=Ground(game.transform.position+forward*1.15f);
            game.Cutter.Deploy(Perch.Capture(game,hole,Quaternion.LookRotation(-forward)));
            yield return Frames(45);
            var tripod=game.Cutter.Tripod;
            string prompt=game.Cutter.AimDrill(new Ray(eye.position,(tripod.Lip-eye.position).normalized));
            if(prompt==null || !prompt.Contains("83 g")) throw new InvalidOperationException("Pour aim failed "+prompt);
            game.Cutter.UseDrill();
            for(int i=0;i<120 && tripod.PourTime>.53f;i++) yield return Frames(1);
            if(tripod.PourTime<.25f) throw new InvalidOperationException("No pour");
            Save("oil-pour");
            var snapshot=new JourneyRecord();
            game.Pack.Capture(snapshot);
            var restored=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(snapshot));
            if(!Inventory.ValidPack(restored) || restored.Pack[1].Charge!=100 ||
                restored.Pack[0].Charge+83!=drill.Store.Used(bed)-before)
                throw new InvalidOperationException("Oil lost pouring into tripod");
            Debug.Log($"LOOK pour {restored.Pack[0].Charge} g left, {restored.Pack[1].Charge} mL in tripod");
        }

        [LookView("tool-builder")]
        static IEnumerator ToolBuilder(Vector3 spot,Vector3 light) => ToolSheet("tool-builder",Tool.Builder,spot);

        [LookView("tool-hose")]
        static IEnumerator ToolHose(Vector3 spot,Vector3 light) => ToolSheet("tool-hose",Tool.Mover,spot);

        [LookView("tool-monocular")]
        static IEnumerator ToolMonocular(Vector3 spot,Vector3 light) => ToolSheet("tool-monocular",Tool.Monocular,spot);

        [LookView("tool-scanner")]
        static IEnumerator ToolScanner(Vector3 spot,Vector3 light) => ToolSheet("tool-scanner",Tool.Detector,spot);

        [LookView("tool-foam")]
        static IEnumerator ToolFoam(Vector3 spot,Vector3 light) => ToolSheet("tool-foam",Tool.Foam,spot);

        static IEnumerator ToolSheet(string label,Tool tool,Vector3 spot)
        {
            yield return Home();
            game.Pack.Reset();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            // The sun over the left shoulder, so both runs stand in the same light.
            var sun=SolarSystem.Observe(game).Direction;
            float yaw=Mathf.Atan2(-sun.x,-sun.z)*Mathf.Rad2Deg+40;
            var flat=Quaternion.Euler(0,yaw,0);
            Place(spot-flat*Vector3.forward*5,yaw);
            yield return Frames(60);
            yield return Grip(tool);
            Face(yaw,8);
            yield return Frames(60);
            Save(label+"-rest");
            Face(yaw,30);
            yield return Frames(30);
            if(tool is Tool.Mover or Tool.Foam) Squeeze(MouseButton.Left);
            if(tool==Tool.Detector) Squeeze(MouseButton.Right);
            for(int i=0;i<75;i++) { Face(yaw+i*.2f,30); Press(); yield return Frames(1); }
            Save(label+"-work");
            Squeeze(null);
            Press();
            Face(yaw,0);
            yield return Frames(60);

            hud.enabled=false;
            // Off the camera, so that the lens can walk round hand and tool as they are.
            var mount=game.eyes.transform.Find("Hand instruments");
            var (at,turn)=(mount.localPosition,mount.localRotation);
            float size=mount.localScale.x;
            mount.SetParent(null,true);
            var other=game.eyes.transform.Find("Left hand");
            if(other) other.SetParent(mount,true);
            var middle=tool==Tool.Mover?new Vector3(-.03f,.09f,.09f):new Vector3(0,.09f,.07f);
            float away=tool==Tool.Mover?.62f:.44f;
            foreach(var (name,way) in new[]{("left",new Vector3(-1,.35f,-.25f)),("right",new Vector3(1,.35f,.1f)),("front",new Vector3(-.55f,.3f,1)),("back",new Vector3(-.45f,.55f,-1)),("under",new Vector3(.8f,-.55f,.55f))})
                yield return Still(label+"-"+name,mount.TransformPoint(middle+way.normalized*away),mount.TransformPoint(middle),Vector3.up,42);
            if(other) other.SetParent(game.eyes.transform,true);
            mount.gameObject.SetActive(false);
            mount.SetParent(game.eyes.transform,true);
            mount.SetLocalPositionAndRotation(at,turn);
            mount.localScale=Vector3.one*size;

            // The same mesh on the ground, as a maker's tray and a box show it.
            var (mesh,finish)=game.Tools.Real(tool);
            long triangles=0;
            for(int i=0;i<mesh.subMeshCount;i++) triangles+=mesh.GetIndexCount(i)/3;
            Debug.Log($"LOOK {label} triangles {triangles} vertices {mesh.vertexCount} finishes {finish.Length} bounds {mesh.bounds.min*1000:F0} {mesh.bounds.max*1000:F0}");
            var thing=new GameObject("Tool on the ground");
            thing.AddComponent<MeshFilter>().sharedMesh=mesh;
            thing.AddComponent<MeshRenderer>().sharedMaterials=finish;
            var ground=Ground(spot+flat*new Vector3(4.5f,0,0));
            thing.transform.rotation=flat*Quaternion.Euler(0,60,-90);
            thing.transform.position=ground+Vector3.up*(mesh.bounds.max.x+.004f);
            var seen=thing.transform.TransformPoint(mesh.bounds.center);
            yield return Still(label+"-ground",seen+flat*new Vector3(-.12f,.62f,-.72f),seen,Vector3.up,40);
            UnityEngine.Object.Destroy(thing);
            mount.gameObject.SetActive(true);
            hud.enabled=true;

            Press(Key.Tab); yield return Frames(3); Press();
            yield return Frames(50);
            Save(label+"-pack");
            Press(Key.Tab); yield return Frames(3); Press();
            yield return Frames(20);
        }
    }
}
