using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using Mode=Heliopause.HeldTools.ClawMode;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The ceramic body large: cutting in the hand with either side plate, the joint open,
        // and its card in the pack, which a locker shows too.
        [LookView("claw-shell")]
        static IEnumerator ClawShell(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Resize(3456,1944);
            game.Pack.Reset();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            var (flat,yaw)=ClawLight();
            var store=game.Pack.Store;
            foreach(var fit in new[]{ClawFit.Basic,ClawFit.Upgraded})
            {
                string name=fit.ToString().ToLowerInvariant();
                Place(spot-flat*Vector3.forward*5+flat*Vector3.right*(fit==ClawFit.Basic?0:4),yaw);
                yield return Frames(60);
                yield return TakeMultiTool();
                store.Slots[6].Charge=(int)fit;
                store.Revision++;
                for(int i=0;i<400 && !game.Tools.Portrait(store.Slots[6]);i++) yield return Frames(1);
                Face(yaw,20);
                yield return Frames(50);
                Save($"shell-{name}-rest");
                Squeeze(MouseButton.Left);
                for(int i=0;i<30;i++) { Face(yaw,30); Press(); yield return Frames(1); }
                Save($"shell-{name}-cut");
                Squeeze(null);
                Press();
                yield return Frames(10);
                game.Pack.ToggleItems(game);
                yield return Frames(30);
                Save($"shell-{name}-card");
                game.Pack.Close(game);
                yield return Frames(10);
            }
            var parts=game.Tools.InHand.Root.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled && r.name!="Screen").ToArray();
            Debug.Log($"LOOK shell {parts.Length} parts, {parts.Sum(r=>r.sharedMaterials.Length)} draws in the hand");

            hud.enabled=false;
            var (mesh,finish)=game.Tools.OpenShell(false);
            var open=new GameObject("Open shell");
            open.AddComponent<MeshFilter>().sharedMesh=mesh;
            open.AddComponent<MeshRenderer>().sharedMaterials=finish;
            open.transform.SetPositionAndRotation(Ground(spot+flat*new Vector3(-4,0,0))+Vector3.up*1.2f,flat*Quaternion.Euler(0,215,0));
            var ring=open.transform.TransformPoint(new Vector3(0,.115f,.03f));
            game.Tools.InHand.Root.parent.gameObject.SetActive(false);
            yield return Still("shell-joint",ring+flat*new Vector3(.05f,.12f,-.42f),ring,Vector3.up,32);
            Object.Destroy(open);
            Object.Destroy(mesh);
        }
    }
}
