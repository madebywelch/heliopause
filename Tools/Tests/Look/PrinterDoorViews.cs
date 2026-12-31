using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.HID;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The ship's printer as a player uses it: E opens it, the prompt counts down, Square takes the lamp.
        [LookView("printer-door")]
        static IEnumerator PrinterDoor(Vector3 spot,Vector3 light)
        {
            void Require(bool ok,string what)
            {
                if(!ok) throw new InvalidOperationException($"printer door: {what}, prompt '{game.Prompt}'");
                Debug.Log("LOOK printer door PASS "+what);
            }
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            Lit(48,121);
            Stand(new Vector3(-.31f,.05f,.72f),270,14);
            yield return Frames(90);
            var pack=game.Pack;
            pack.Reset();
            foreach(var part in new[]{Tool.Steel,Tool.Glass,Tool.Wire}) pack.Store.Add(ItemStack.Of(part,1),Inventory.BeltSize);
            var glass=game.Hull.Printer.Value;
            var middle=glass.position+glass.rotation*new Vector3(.09f,.46f,.41f);
            Look(middle);
            yield return Frames(15);
            Require(game.AtPrinter() && game.Prompt.Contains("E   Open the printer"),"the prompt offers Open");
            yield return Tap(Key.E);
            yield return Frames(3);
            Require(pack.Open && pack.Printer==game.Goods,"E opens the printer");
            Require(game.Goods.Begin(Print.Row(Tool.Lamp)-1),"a lamp begins");
            pack.Close(game);
            Look(middle);
            yield return Until("half a lamp",()=>game.Goods.State.Done>.5f,600);
            Save("printer-door-work");
            var pad=(DualSenseGamepadHID)InputSystem.AddDevice(new InputDeviceDescription
            {
                interfaceName="HID", product="DualSense Wireless Controller", manufacturer="Sony Interactive Entertainment",
                capabilities=new HID.HIDDeviceDescriptor { vendorId=0x54C, productId=0xCE6, usage=5, usagePage=HID.UsagePage.GenericDesktop, inputReportSize=64, outputReportSize=48 }.ToJson()
            });
            void Square(float value)
            {
                using(StateEvent.From(pad,out var ev)) { pad.buttonWest.WriteValueIntoEvent(value,ev); InputSystem.QueueEvent(ev); }
                InputSystem.Update();
            }
            yield return Until("the lamp",()=>game.Goods.State.Finished,900);
            yield return Frames(120);
            Square(1); yield return Frames(2); Square(0); yield return Frames(5);
            Require(game.Hands.OnPad && pack.Store.Holds(Tool.Lamp)==1 && game.Goods.State.Recipe==0,"Square takes the lamp");
            Look(middle);
            yield return Frames(200);
            Save("printer-door-pad");
            InputSystem.RemoveDevice(pad);
        }
    }
}
