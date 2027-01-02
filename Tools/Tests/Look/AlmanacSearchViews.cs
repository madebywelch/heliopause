using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.HID;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("almanac-search")]
        static IEnumerator AlmanacSearch(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Place(new Vector3(light.x>0?15:-15,0,-4),Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg+140);
            Resize(1920,1080);
            yield return Frames(60);
            yield return Tap(Key.F1);
            var book=game.Book;
            void Require(bool ok,string message)
            {
                if(!ok) throw new InvalidOperationException("Almanac search "+message);
            }
            if(book.Page!=null) yield return Tap(Key.Escape);
            Require(game.Reading && book.Page==null,"open");
            book.Filter("zzqxvpl");
            Require(book.Count==0,"unexpected result");
            book.Filter("Furnace");
            yield return Tap(Key.Enter);
            Require(book.Page?.name=="Furnace","exact name");
            yield return Tap(Key.Escape);
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            Require(book.Page!=null,"second result");
            yield return Tap(Key.Escape);
            Require(Part<int>(book,"row")==1 && Part<string>(book,"query")=="Furnace","second row lost");

            var pad=(Gamepad)InputSystem.AddDevice(new InputDeviceDescription
            {
                interfaceName="HID", product="DualSense Wireless Controller", manufacturer="Sony Interactive Entertainment",
                capabilities=new HID.HIDDeviceDescriptor { vendorId=0x54C, productId=0xCE6, usage=5,
                    usagePage=HID.UsagePage.GenericDesktop, inputReportSize=64, outputReportSize=48 }.ToJson()
            });
            IEnumerator Button(UnityEngine.InputSystem.Controls.ButtonControl button)
            {
                for(float down=1;down>=0;down--)
                {
                    using(StateEvent.From(pad,out var ev))
                    {
                        button.WriteValueIntoEvent(down,ev);
                        InputSystem.QueueEvent(ev);
                    }
                    InputSystem.Update();
                    yield return Frames(2);
                }
            }
            foreach(var (phrase,heading) in new[]{("still holding the plug","A furnace at home"),
                ("save one steel bar","A light to carry")})
            {
                book.Filter(phrase);
                Require(book.Count==1,phrase);
                foreach(bool cross in new[]{false,true})
                {
                    int width=cross?2560:1920;
                    Resize(width,1080);
                    yield return Frames(10);
                    yield return cross?Button(pad.buttonSouth):Tap(Key.Enter);
                    yield return Frames(8);
                    Require(book.Page?.id=="getting-started",phrase+" page");
                    int section=Array.FindIndex(book.Page.sections,s=>s.heading==heading);
                    Require(section>=0 && Part<int>(book,"row")==section+1,heading+" selection");
                    float anchor=Part<float[]>(book,"anchors")[section];
                    Require(anchor>0 && Mathf.Abs(Part<float>(book,"scroll")-anchor)<1,heading+" scroll");
                    if(phrase.StartsWith("still")) Save("almanac-socket-"+width);
                    yield return cross?Button(pad.buttonEast):Tap(Key.Escape);
                    Require(book.Page==null && game.Reading && Part<string>(book,"query")==phrase &&
                        book.Count==1 && Part<int>(book,"row")==0,heading+" Back");
                    yield return Frames(6);
                    if(phrase.StartsWith("still")) Save("almanac-result-"+width);
                    Debug.Log($"LOOK Almanac {phrase} via {(cross?"Cross":"Enter")} reached {heading} and returned");
                }
            }
            InputSystem.RemoveDevice(pad);
            yield return Tap(Key.F1);
        }
    }
}
