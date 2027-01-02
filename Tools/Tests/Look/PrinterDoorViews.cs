using System;
using System.Collections;
using System.IO;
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
        [LookView("door-in-orbit")]
        static IEnumerator SwiftDoorAir(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            SitMinute(Expedition.Station.Walking);
            InSpace(145000,.8f);
            game.StopTurn(Quaternion.Euler(0,0,-23));
            var door=game.steps.HatchBounds;
            Stand(new Vector3(door.min.x-1.15f,.05f,door.center.z),90,0);
            game.Feet.Reset();
            yield return Frames(55);
            Look(door.center+Vector3.up*.24f);
            yield return Frames(15);
            Debug.Log("LOOK Swift door "+game.Prompt);
            if(!game.DoorChoices || !game.Aloft) throw new InvalidOperationException("No door in flight at aim");
            yield return Still("door-in-orbit");
        }

        static IEnumerator AimAtSwiftDoor()
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            var door=game.steps.HatchBounds;
            Stand(new Vector3(door.min.x-1.15f,.05f,door.center.z),90,0);
            game.Feet.Reset();
            yield return Frames(50);
            Look(door.center+Vector3.up*.32f);
            yield return Frames(12);
            Debug.Log("LOOK door wheel "+game.Prompt);
            if(!game.DoorChoices) throw new InvalidOperationException("No door at aim");
        }

        [LookView("door-hint")]
        static IEnumerator DoorHint(Vector3 spot,Vector3 light)
        {
            yield return AimAtSwiftDoor();
            yield return Tap(Key.E);
            for(int i=0;i<150 && game.HatchAperture<1;i++) yield return Frames(1);
            var panels=game.Model.Rig.Plan.Door(game.Hull.Air.Leaf(ShipAir.Control.Hatch)).panels;
            Look(Array.Find(panels,p=>p.normal.x<0).position);
            yield return Frames(15);
            if(!game.CloseHatchOffered || !game.ActionChoices || !game.DoorChoices)
                throw new InvalidOperationException("Expected Swift's close action and door wheel: "+game.Prompt);
            yield return Still("door-hint");
        }

        [LookView("door-wheel")]
        static IEnumerator DoorWheel(Vector3 spot,Vector3 light)
        {
            yield return AimAtSwiftDoor();
            Press(Key.E);
            yield return Frames(2);
            Save("door-tap");
            yield return Frames(22);
            Press(Key.E,Key.DownArrow);
            yield return Frames(6);
            if(!game.Hands.ActionWheel || game.Hands.ActionChoice!=1) throw new InvalidOperationException("No wheel");
            Save("door-wheel");
            Press();
            yield return Frames(3);
            if(!game.ClosesBehind(ShipAir.Control.Hatch) || game.HatchRequested) throw new InvalidOperationException("Hold also opened the door or missed auto-close");
        }

        [LookView("hand-reach")]
        static IEnumerator SwiftReach(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            Stand(new Vector3(.7f,.05f,0),90,0);
            yield return Frames(50);
            var door=game.steps.HatchBounds;
            DualSenseGamepadHID pad=null;
            foreach(string controls in new[]{"keys","pad"})
            {
                if(controls=="pad")
                {
                    pad=(DualSenseGamepadHID)InputSystem.AddDevice(new InputDeviceDescription
                    {
                        interfaceName="HID", product="DualSense Wireless Controller", manufacturer="Sony Interactive Entertainment",
                        capabilities=new HID.HIDDeviceDescriptor { vendorId=0x54C, productId=0xCE6, usage=5, usagePage=HID.UsagePage.GenericDesktop, inputReportSize=64, outputReportSize=48 }.ToJson()
                    });
                    foreach(float value in new[]{.9f,0f})
                    {
                        using(StateEvent.From(pad,out var ev)) { pad.rightStick.x.WriteValueIntoEvent(value,ev); InputSystem.QueueEvent(ev); }
                        InputSystem.Update();
                        yield return Frames(2);
                    }
                }
                foreach(bool outside in new[]{false,true})
                foreach(int metres in new[]{1,2,3,5})
                {
                    // Look diagonally from the helm end for the longest cabin sightline.
                    var at=outside ? new Vector3(door.max.x+metres,.1f,0) :
                        metres==5 ? new Vector3(-.85f,.05f,3.45f) : new Vector3(door.min.x-metres,.05f,0);
                    Stand(at,outside?-90:90,0);
                    game.Feet.Reset();
                    yield return Frames(36);
                    var eye=game.eyes.transform.position;
                    Look(new Vector3(door.center.x,Mathf.Clamp(eye.y,.45f,1.65f),0));
                    yield return Frames(12);
                    string label=$"{controls}-{(outside?"outside":"inside")}-{metres}";
                    Debug.Log($"LOOK {label} eye {game.eyes.transform.position:F2} bounds {door} pad {game.Hands.OnPad} outside {game.Outside} prompt {game.Prompt}");
                    if(game.Hands.OnPad!=(controls=="pad")) throw new InvalidOperationException("Input changed during "+label);
                    Save(label);
                }
            }
            InputSystem.RemoveDevice(pad);
        }

        [LookView("printer-tip")]
        static IEnumerator PrinterTip(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var pose=game.Hull.Printer.Value;
            Board(new Vector3(-.68f,.05f,.63f),270,30);
            var target=pose.position+pose.rotation*new Vector3(.09f,.26f,.26f);
            Look(target);
            yield return Frames(60);
            game.Pack.Reset();
            foreach(var part in new[]{Tool.Steel,Tool.Glass,Tool.Wire})
                game.Pack.Store.Add(ItemStack.Of(part,1),Inventory.BeltSize);
            float step=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/30;
            Expect(game.Goods.Begin(Print.Row(Tool.Lamp)-1),"start the hand lamp");
            yield return Frames(60);
            var tip=game.Goods.Machine.GetComponentsInChildren<Light>();
            void Lamps()
            {
                foreach(var lamp in tip)
                    Debug.Log($"LOOK {lamp.name} enabled={lamp.enabled} range={lamp.range} shadows={lamp.shadows} done={game.Goods.State.Done}");
            }
            Lamps();
            using(var film=File.Create(Path.Combine(Folder,"tip.mjpeg")))
                yield return Minute("tip",6,t=>film.Write(Jpeg()));
            yield return Frames(60);
            Lamps();
            Time.captureDeltaTime=step;
        }

        // The ship's printer as a player uses it: E opens it, the screen counts down, Square takes the lamp.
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
            var middle=glass.position+glass.rotation*new Vector3(.09f,.55f,.407f);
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
