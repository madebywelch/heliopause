using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("door-hold")]
        static IEnumerator DoorHold(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            var hatch=game.steps.HatchBounds;
            Stand(new Vector3(hatch.min.x-1.15f,.05f,hatch.center.z),90,0);
            game.Feet.Reset();
            yield return Frames(50);
            var pad=InputSystem.AddDevice<Gamepad>();
            foreach(bool shelter in new[]{false,true})
            {
                var aim=hatch.center+Vector3.up*.32f;
                Func<float> aperture=()=>game.HatchAperture;
                if(shelter)
                {
                    var site=HomeViews.Cabin(game);
                    yield return Frames(90);
                    Stand(HomeViews.Spot(site,new Vector3(3,.05f,0)),180,0);
                    game.Feet.Reset();
                    yield return Frames(60);
                    aim=HomeViews.Spot(site,new Vector3(3,1.2f,-1.5f));
                    aperture=()=>game.Home.Of(site).Doors[0].Aperture;
                }
                Look(aim);
                yield return Frames(10);
                foreach(bool controller in new[]{false,true})
                {
                    yield return Frames(3);
                    void Use(bool down)
                    {
                        if(!controller) { if(down) Press(Key.E); else Press(); return; }
                        InputSystem.QueueStateEvent(pad,down?new GamepadState().WithButton(GamepadButton.West):new GamepadState());
                        InputSystem.Update();
                    }
                    foreach(int n in new[]{2,9,30,60})
                    {
                        string trial=$"{(shelter?"home":"Swift")} {(controller?"Square":"E")} {n}/30 s";
                        if(!game.DoorChoices || aperture()!=0) throw new Exception(trial+" start "+game.Prompt);
                        Use(true);
                        yield return Frames(n);
                        bool wheel=game.Hands.ActionWheel;
                        Use(false);
                        yield return Frames(3);
                        for(int i=0;i<100 && aperture()<1;i++) yield return Frames(1);
                        if(aperture()!=1 || game.DoorAutomatic || controller!=game.Hands.OnPad || n>=30 && !wheel)
                            throw new Exception(trial+" failed "+game.Prompt+" "+aperture()+" wheel "+wheel);
                        Debug.Log("LOOK PASS "+trial+" wheel "+wheel);
                        Use(true); yield return Frames(2); Use(false); yield return Frames(3);
                        for(int i=0;i<100 && aperture()>0;i++) yield return Frames(1);
                        yield return Frames(5);
                    }
                }
                Press(Key.E,Key.DownArrow);
                yield return Frames(24);
                if(!game.Hands.ActionWheel || game.Hands.ActionChoice!=1) throw new Exception("Auto-close missing");
                Press();
                yield return Frames(5);
                if(!game.DoorAutomatic || aperture()!=0) throw new Exception("Auto-close failed");
                Debug.Log("LOOK PASS auto-close alone shelter="+shelter);
            }
            InputSystem.RemoveDevice(pad);
        }
    }
}
