using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.HID;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("shot-review")]
        static IEnumerator ShotReview(Vector3 spot,Vector3 light)
        {
            void Require(bool ok,string message)
            {
                if(!ok) throw new InvalidOperationException(message);
                Debug.Log("LOOK review "+message);
            }
            var ui=game.GetComponent<Instruments>();
            ui.enabled=true;
            // A view a player would have, without the numbers of the test flight.
            game.Settings.numbers=0;
            var shots=game.GetComponent<Snapshots>();
            var type=typeof(Snapshots);
            yield return Frames(5);
            // Use the actual Game view as the saved frame. Batch capture has no desktop.
            Save("source");
            string file=Path.Combine(Folder,"source.png");
            var bytes=File.ReadAllBytes(file);
            File.Delete(file);
            file=Path.Combine(Application.temporaryCachePath,Guid.NewGuid()+".png");
            File.WriteAllBytes(file,bytes);
            var record=type.GetMethod("Describe",Instance).Invoke(shots,null);
            void Set(string field,object value)=>record.GetType().GetField(field).SetValue(record,value);
            // A real path of this machine, so none has to stand in the source.
            string home=Path.Combine(Application.persistentDataPath,"canary.sav");
            foreach(string field in new[]{"Player","Time","Screen","Graphics","Message","Ship","Seat","World"})
                Set(field,home+" 192.0.2.1");
            Set("FramesPerSecond",float.NaN);
            Set("RenderScale",float.PositiveInfinity);
            int calls=0;
            void Sink(byte[] body)
            {
                calls++;
                int end=Array.IndexOf(body,(byte)'\n');
                string text=System.Text.Encoding.UTF8.GetString(body,0,end);
                // The graphics field keeps the name of the file, never its folder.
                string rest=text.Replace("\"Graphics\":\"[folder]/canary.sav [address]\"","");
                int leak=rest.IndexOf("canary",StringComparison.Ordinal);
                Require(rest!=text && leak<0 && !rest.Contains(Application.persistentDataPath) && !rest.Contains("192.0.2.1"),
                    leak<0 ? "nothing private leaves the record" : "found "+rest.Substring(leak,Math.Min(40,rest.Length-leak)));
                Require(text.Contains("\"Note\":\"\"") && !text.Contains("\"Ship\"") && !text.Contains("\"World\":\"/") && text.Contains("\"Id\":\""+shots.Report.Id),
                    "unknown names are left out");
                Require(body.AsSpan(end+1).SequenceEqual(shots.Image.Span) && shots.Image.Length<=4194304 && body[end+1]==255 && body[end+2]==216 &&
                    shots.Preview.width<=1920 && shots.Preview.height<=1080,"one bounded preview JPEG and blank note");
            }
            void Saved()
            {
                void Put(string key,object value)=>type.GetField(key,Instance).SetValue(shots,value);
                Put("file",file);
                Put("number",12);
                Put("held",record);
                Put("lines",GameLog.Latest());
                Put("asked",Time.unscaledTime);
                type.GetMethod("Saved",Instance).Invoke(shots,new object[]{bytes});
            }
            Saved();
            yield return Frames(3);
            Require(ui.NoticeAvailable && !game.Paused && !shots.TrySynthetic(Sink),"ignored notice leaves play alone");
            InputSystem.QueueStateEvent(Mouse.current,new MouseState().WithButton(MouseButton.Middle));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(Mouse.current,new MouseState());
            InputSystem.Update();
            yield return Frames(2);
            Require(game.Paused && shots.Reviewing && shots.Number==12 && !shots.Busy,"middle click opens without recapture");
            foreach(var bad in new[]{"a@b.org","127.0.0.1","fe80::1",home,"C:\\canary","access_token=x","\ud800",new string('é',1025)})
            {
                shots.Note=bad;
                Require(!shots.TrySynthetic(Sink),"unsafe note blocked");
            }
            Require(Snapshots.Problem(new string('é',1024))=="","2048 UTF-8 bytes accepted");
            shots.Note="";
            game.Chat.enabled=true;
            Require(!shots.TrySynthetic(Sink),"chat blocks sink");
            game.Chat.enabled=false;
            Require(shots.TrySynthetic(Sink) && calls==1,"explicit synthetic review only");
            Press(Key.Escape);
            yield return null;
            Press();
            yield return Frames(2);
            Require(!shots.Reviewing && !shots.TrySynthetic(Sink) && calls==1,"cancel discards review");
            game.SetPaused(false);
            yield return Frames(4);
            record=type.GetMethod("Describe",Instance).Invoke(shots,null);
            Saved();
            var pad=(DualSenseGamepadHID)InputSystem.AddDevice(new InputDeviceDescription
            {
                interfaceName="HID", product="DualSense Wireless Controller", manufacturer="Sony Interactive Entertainment",
                capabilities=new HID.HIDDeviceDescriptor { vendorId=0x54C, productId=0xCE6, usage=5, usagePage=HID.UsagePage.GenericDesktop, inputReportSize=64, outputReportSize=48 }.ToJson()
            });
            void Create(float value)
            {
                using(StateEvent.From(pad,out var ev))
                {
                    pad.selectButton.WriteValueIntoEvent(value,ev);
                    InputSystem.QueueEvent(ev);
                }
                InputSystem.Update();
            }
            Create(0);
            yield return Frames(2);
            Create(1);
            yield return null;
            Create(0);
            yield return Frames(4);
            File.Delete(file);
            Require(game.Hands.OnPad && game.Paused && shots.Reviewing && shots.Number==12 && !shots.Busy && calls==1,
                "DualSense Create opens without recapture or sink");
            Save("shot-review");
            void Shoulder(float value)
            {
                using(StateEvent.From(pad,out var ev))
                {
                    pad.rightShoulder.WriteValueIntoEvent(value,ev);
                    InputSystem.QueueEvent(ev);
                }
                InputSystem.Update();
            }
            Shoulder(1);
            yield return null;
            Shoulder(0);
            yield return Frames(3);
            Require(shots.Reviewing && calls==1,"R1 reads everything and sends nothing");
            Save("shot-everything");
        }
    }
}
