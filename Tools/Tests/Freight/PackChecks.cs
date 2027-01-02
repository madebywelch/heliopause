using System.Collections;
using Tool=Heliopause.Inventory.Tool;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        static IEnumerator CheckCameraResponse()
        {
            var camera=game.eyes;
            var lens=camera.GetComponent<CameraResponse>();
            Require(lens && lens.isActiveAndEnabled,"camera response is attached to the active player view");
            const GraphicsFormat format=GraphicsFormat.R32G32B32A32_SFloat;
            bool metering=SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null && SystemInfo.supportsAsyncGPUReadback &&
                SystemInfo.IsFormatSupported(format,GraphicsFormatUsage.Render) &&
                SystemInfo.IsFormatSupported(format,GraphicsFormatUsage.ReadPixels);
            if(metering)
            {
                // Meter two uniform fields before grading. Await actual readback
                // across frames without synchronously stalling the GPU.
                var saved=(camera.targetTexture,camera.clearFlags,camera.backgroundColor,camera.cullingMask,RenderTexture.active);
                var target=RenderTexture.GetTemporary(160,90,24,RenderTextureFormat.ARGB32);
                try
                {
                    camera.targetTexture=target;
                    camera.cullingMask=0;
                    camera.clearFlags=CameraClearFlags.SolidColor;
                    foreach(bool dark in new[]{true,false})
                    {
                        camera.backgroundColor=dark ? Color.black : Color.white;
                        bool Adapted() => dark ? lens.MeteredLuminance is >=.0039f and <.01f && lens.ExposureEV>.14f :
                            lens.MeteredLuminance is >.5f and <=4.01f && lens.ExposureEV<.12f;
                        for(int i=0;i<16 && (i==0 || !Adapted());i++)
                            yield return new WaitForSecondsRealtime(.18f);
                        Require(Adapted() && lens.ExposureEV is >=-.451f and <=.611f,
                            $"meter on {camera.backgroundColor} reads {lens.MeteredLuminance:F4}, exposure {lens.ExposureEV:F3} EV");
                    }
                }
                finally
                {
                    camera.targetTexture=saved.targetTexture;
                    camera.clearFlags=saved.clearFlags;
                    camera.backgroundColor=saved.backgroundColor;
                    camera.cullingMask=saved.cullingMask;
                    RenderTexture.active=saved.active;
                    RenderTexture.ReleaseTemporary(target);
                }
            }
            else Require(lens.MeteredLuminance==0 && Mathf.Approximately(lens.ExposureEV,.13f),
                "unsupported meter keeps the base film exposure");

            bool lights=game.systems.IsOn("Cabin");
            try
            {
                game.systems.Toggle("Cabin");
                yield return new WaitForSecondsRealtime(.4f);
                Require(game.systems.IsOn("Cabin")!=lights && lens.ExposureEV is >=-.451f and <=.611f &&
                    (!metering || lens.MeteredLuminance is >=.0039f and <=4.01f),
                    "switching cabin lights leaves the camera within its exposure limits");
            }
            finally { if(game.systems.IsOn("Cabin")!=lights) game.systems.Toggle("Cabin"); }
            var blur=game.Settings.blur;
            try
            {
                game.Settings.blur=35;
                float peak=0;
                for(int i=0;i<4;i++)
                {
                    Input(Vector2.right*(i%2==0?18:-18));
                    yield return null;
                    peak=Mathf.Max(peak,lens.BlurIntensity);
                }
                Input();
                Require(peak is >0 and <=.141f,$"fast head turn engages bounded motion blur at {peak:F3}");
                yield return Tap(Key.Escape);
                yield return Tap(Key.Tab);
                Require(game.Paused && !game.Pack.Open,"Tab cannot replace the Escape menu with inventory");
                float held=lens.ExposureEV;
                yield return new WaitForSecondsRealtime(.25f);
                Require(game.Paused && lens.BlurIntensity==0 && lens.ExposureEV==held,
                    "pause clears motion blur and holds exposure");
                yield return Tap(Key.Escape);
                Require(!game.Paused && lens.BlurIntensity==0,"resuming does not smear the view");
            }
            finally
            {
                if(game.Paused) game.SetPaused(false);
                game.Settings.blur=blur;
            }
        }

        static IEnumerator CheckSlots()
        {
            var bag=game.Pack;
            Require(bag.Store.Used==4 && bag[0]==Tool.Cartridge && bag[4]==Tool.Kit && bag[5]==Tool.None &&
                bag[6]==Tool.Grip && bag.Mode==GripMode.Dig && bag[7]==Tool.Builder,
                "free flight starts with air, crate, multi-tool on 7 and Builder on 8");
            yield return Tap(Key.Digit7);
            yield return new WaitForSeconds(.25f);
            Require(bag.Held==Tool.Grip && game.Tools.Current==Tool.Grip,"7 draws the multi-tool");
            yield return Tap(Key.Digit7);

            // The pre-0279 belt checks also assume a full field suit. Swift starts in clothes.
            if(game.Hull==ShipType.Swift)
            {
                yield return Tap(Key.Tab);
                yield return Tap(Key.Digit1);
                Require(bag.Open && bag.Reserve==600 && game.Outfit==Outfit.Clothes && game.SuitSeconds==0,
                    "using the bottle in everyday clothes leaves the spare oxygen untouched");
                yield return Tap(Key.Escape);
                game.Wear(Outfit.Field);
                game.FillSuit(Outfits.Of(Outfit.Field).Tank);
                Require(game.Air==100 && bag.Reserve==600,"field suit starts full with a separate spare bottle");
            }
            var old=new JourneyRecord();
            bag.Capture(old);
            old.Pack[1]=ItemStack.Of(Tool.Monocular);
            old.Pack[2]=ItemStack.Of(Tool.Detector);
            old.Pack[3]=old.Pack[7];
            old.Pack[7]=default;
            old.Pack[5]=ItemStack.Of(Tool.Foam);
            old.Pack[6]=ItemStack.Of(Tool.Mover);
            bag.Restore(old);
            bool Initial()
            {
                for(int i=7;i<Inventory.SlotCount;i++) if(bag[i]!=Inventory.Tool.None) return false;
                return bag[0]==Inventory.Tool.Cartridge && bag[1]==Inventory.Tool.Monocular &&
                    bag[2]==Inventory.Tool.Detector && bag[3]==Inventory.Tool.Builder && bag[4]==Inventory.Tool.Kit &&
                    bag[5]==Inventory.Tool.Foam && bag[6]==Inventory.Tool.Mover;
            }
            Rect Slot(int i) => Inventory.SlotRect(i,1280,800);
            bool grid=Inventory.BeltSize==8 && Inventory.SlotCount==32;
            for(int i=0;i<Inventory.SlotCount;i++)
            {
                var r=Slot(i);
                grid&=r.width>0 && r.height>0 && r.x>=0 && r.xMax<=1280 && r.y>=0 && r.yMax<=800;
                grid&=r.y==Slot(i-i%8).y && r.x==Slot(i%8).x;
                for(int j=0;j<i;j++) grid&=!r.Overlaps(Slot(j));
            }
            Require(grid && Slot(8).y<Slot(16).y && Slot(16).y<Slot(24).y && Slot(24).yMax<Slot(0).y,
                "three storage rows of eight fit above the hotbar without overlapping");
            // Drive the same screen-space drag path as a real pointer. The
            // inventory scales its virtual layout and uses an upper-left origin.
            IEnumerator Move(int slot,bool held)
            {
                var point=bag.ScreenSlot(slot).center*bag.PageScale;
                point.y=Screen.height-point.y;
                var state=new MouseState{position=point};
                InputSystem.QueueStateEvent(mouse,held?state.WithButton(MouseButton.Left):state);
                InputSystem.Update();
                yield return null;
            }
            IEnumerator Drag(int source,int destination)
            {
                yield return Move(source,true);
                Require(bag.Dragging==source,$"drag begins on slot {source+1}");
                yield return Move(destination,true);
                yield return Move(destination,false);
                Require(bag.Dragging==-1 && bag.Open && game.Paused,"release ends the drag without resuming play");
            }
            yield return Tap(Key.Tab);
            Require(bag.Open && Initial() && bag.Held==Inventory.Tool.None,
                "an old flight keeps its four loose tools on their original keys");
            yield return Move(2,true);
            Require(bag.Dragging==2,"the pointer picks up the scanner before cancellation");
            InputSystem.QueueStateEvent(keys,new KeyboardState(Key.Escape));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(keys,new KeyboardState());
            yield return Move(5,false);
            Require(Initial() && bag.Dragging==-1 && bag.Open && game.Paused,"Escape cancels a drag without moving the tool");
            yield return Drag(2,1);
            Require(bag[1]==Inventory.Tool.Detector && bag[2]==Inventory.Tool.Monocular,"occupied slots swap tools");
            yield return Drag(1,7);
            Require(bag[1]==Inventory.Tool.None && bag[7]==Inventory.Tool.Detector,"unused hotbar slot accepts the scanner");
            yield return Tap(Key.Tab);
            yield return Tap(Key.Digit2);
            Require(!bag.Open && !game.Paused && bag.Held==Inventory.Tool.None,"empty hotbar key does nothing");
            yield return Tap(Key.Digit8);
            yield return new WaitForSeconds(.25f);
            Require(bag.ScannerEquipped && !bag.Open && !game.Paused && game.Tools.Visible &&
                game.Tools.Current==Inventory.Tool.Detector && game.Tools.Screen,"8 raises the scanner assigned to the final hotbar slot");
            yield return Tap(Key.Tab);
            Require(!game.Tools.Visible && !bag.Scanner.Operating,"the open pack suspends the held scanner");
            // The field suit opens twenty storage pockets. The last four are closed.
            yield return Drag(7,27);
            Require(!bag.ScannerEquipped && bag[7]==Inventory.Tool.None && bag[27]==Inventory.Tool.Detector,
                "moving the held scanner into storage stows it");
            yield return Tap(Key.Numpad8);
            Require(bag.Open && bag.Held==Inventory.Tool.None,"a stored item is unbound");
            yield return Drag(27,16);
            yield return Drag(16,8);
            yield return Drag(8,6);
            yield return Tap(Key.Numpad7);
            Require(!bag.Open && bag.ScannerEquipped,"keypad 7 raises the newly assigned detector");
            yield return Tap(Key.Digit7);
            yield return Tap(Key.Tab);
            yield return Drag(6,8);
            yield return Drag(8,1);
            yield return Drag(1,2);
            Require(Initial(),"returning tools from storage restores the original hotbar");
            float normal=game.eyes.fieldOfView;
            Require(bag.Open && game.Paused && Time.timeScale==1 && bag.Reserve==600,
                "Tab opens the carried supplies while simulation continues");
            yield return Tap(Key.Digit1);
            Require(bag.Open && bag.Reserve==600 && game.Outfit==Outfit.Field && game.SuitSeconds==600,
                "a full field suit cannot waste stored oxygen");
            yield return Tap(Key.Escape);
            Require(!bag.Open && !game.Paused,"Escape closes inventory directly to play");
            yield return Tap(Key.Tab);
            yield return Tap(Key.Numpad2);
            yield return new WaitForSeconds(.25f);
            Require(!bag.Open && !game.Paused && bag.Equipped && !bag.Scoped && game.Tools.Current==Inventory.Tool.Monocular,
                "keypad 2 raises the monocular in the right hand");
            InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Right));
            InputSystem.Update();
            yield return new WaitForSeconds(.55f);
            float zoom=Mathf.Tan(normal*Mathf.Deg2Rad*.5f)/Mathf.Tan(game.eyes.fieldOfView*Mathf.Deg2Rad*.5f);
            Require(bag.Scoped && !game.Tools.Visible && Mathf.Abs(zoom-6)<.1f,$"held secondary mouse gives {zoom:F2}x magnification");
            InputSystem.QueueStateEvent(mouse,new MouseState());
            InputSystem.Update();
            yield return new WaitForSeconds(.55f);
            Require(!bag.Scoped && game.Tools.Current==Inventory.Tool.Monocular && Mathf.Abs(game.eyes.fieldOfView-normal)<.1f,"releasing the monocular restores normal vision");
            yield return Tap(Key.Tab);
            yield return Tap(Key.Digit2);
            Require(bag.Held==Inventory.Tool.None && !game.Tools.Visible && !game.Paused && !bag.Open,"return monocular to inventory");
        }
    }
}
