using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using Key=UnityEngine.InputSystem.Key;
using Mode=Heliopause.HeldTools.ClawMode;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The basic and the upgraded nose: in the hand at rest and cutting, with two friends
        // five metres away and from their front, and the upgrade at Swift's printer.
        [LookView("claw-noses")]
        static IEnumerator ClawNoses(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Pack.Reset();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            var (flat,yaw)=ClawLight();
            var store=game.Pack.Store;
            foreach(var fit in new[]{ClawFit.Basic,ClawFit.Upgraded})
            {
                string name=fit.ToString().ToLowerInvariant();
                hud.enabled=true;
                Place(spot-flat*Vector3.forward*5+flat*Vector3.right*(fit==ClawFit.Basic?0:4),yaw);
                yield return Frames(60);
                yield return TakeMultiTool();
                store.Slots[6].Charge=(int)fit;
                store.Revision++;
                for(int i=0;i<400 && !game.Tools.Portrait(store.Slots[6]);i++) yield return Frames(1);
                Expect(game.Tools.Portrait(store.Slots[6]),"belt picture "+fit);
                Face(yaw,24);
                yield return Frames(50);
                Save($"nose-{name}-rest");
                Squeeze(MouseButton.Left);
                // Stop while the hole is still within reach.
                for(int i=0,cut=0;i<60 && cut<14;i++)
                {
                    Face(yaw,30);
                    Press();
                    yield return Frames(1);
                    if(game.Cutter.Doing==GroundTool.Work.Take) cut++;
                }
                Expect(game.Cutter.Doing==GroundTool.Work.Take,"cutting "+fit);
                Save($"nose-{name}-cut");
                Squeeze(null);
                Press();
                yield return Frames(10);
            }

            hud.enabled=false;
            var feet=Ground(spot+flat*new Vector3(-6,0,0));
            var turn=flat*Quaternion.Euler(0,125,0);
            using(var basic=new CrewSuit(game,1))
            using(var fitted=new CrewSuit(game,2))
            {
                var left=Ground(feet-flat*Vector3.right*.9f);
                var right=Ground(feet+flat*Vector3.right*.9f);
                for(int i=0;i<40;i++)
                {
                    basic.Show(left,turn,15,Vector3.zero,false,false,1/30f);
                    basic.Hold(Tool.Grip,false,GripMode.Dig,ClawFit.Basic);
                    fitted.Show(right,turn,15,Vector3.zero,false,false,1/30f);
                    fitted.Hold(Tool.Grip,false,GripMode.Dig,ClawFit.Upgraded);
                    yield return Frames(1);
                }
                var middle=feet+Vector3.up*1.1f;
                var eye=Ground(feet-flat*Vector3.forward*5.2f)+Vector3.up*1.65f;
                Debug.Log($"LOOK nose friends {Vector3.Distance(eye,basic.Claw.Root.position):F2} and {Vector3.Distance(eye,fitted.Claw.Root.position):F2} m away");
                // Our own tool would stand in front of them. The next tick brings it back.
                game.Tools.InHand.Root.parent.gameObject.SetActive(false);
                yield return Still("nose-friends",eye,middle,Vector3.up,game.eyes.fieldOfView);
                // From the front: the lens while the beam runs, and half a second after it.
                foreach(var (name,mate,at) in new[]{("basic",basic,left),("upgraded",fitted,right)})
                {
                    void Hold() => mate.Hold(Tool.Grip,false,GripMode.Dig,name=="basic"?ClawFit.Basic:ClawFit.Upgraded);
                    var lens=mate.Claw.Beam();
                    Hold();
                    var close=lens+mate.Claw.Root.rotation*new Vector3(-.16f,.10f,.42f);
                    yield return Still($"nose-{name}-front-lit",close,lens,Vector3.up,32);
                    mate.Claw.Rest(Mode.Dig);
                    for(int i=0;i<15;i++)
                    {
                        mate.Show(at,turn,15,Vector3.zero,false,false,1/30f);
                        Hold();
                        yield return Frames(1);
                    }
                    yield return Still($"nose-{name}-front-cooling",close,lens,Vector3.up,32);
                }
            }

            hud.enabled=true;
            store.Slots[6].Charge=(int)ClawFit.Basic;
            store.Revision++;
            game.BeginQuests(null);
            store.Add(Tool.Lamp);
            var goods=game.Goods;
            int row=Print.Row(Tool.Grip)-1;
            Expect(MakerPlaces.Of(game.Hull,out var pose),"the ship has a printer");
            var front=pose.position+pose.forward*1.05f;
            Physics.Raycast(front,Vector3.down,out var deck,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            Board(new Vector3(front.x,deck.point.y+.05f,front.z),0,0);
            yield return Frames(40);
            var tray=pose.position+pose.rotation*new Vector3(.09f,.42f,.3f);
            Look(tray);
            yield return Frames(20);
            Expect(goods.Begin(row),"the upgrade begins");
            yield return Tap(Key.E);
            yield return Frames(3);
            Expect(game.Pack.Open,"the printer opens");
            for(int i=0;i<400 && !game.Tools.Portrait(Print.Table[row].Thing);i++) yield return Frames(1);
            yield return Until("half the upgrade",()=>goods.State.Done>.5f,900);
            Save("nose-printer-window");
            game.Pack.Close(game);
            yield return Until("the upgrade",()=>goods.State.Finished,1200);
            Look(tray);
            yield return Frames(90);
            Save("nose-printer-tray");
            Expect(goods.Take() && store.Slots[6].Fit==ClawFit.Upgraded,"the upgrade fits");
        }
    }
}
