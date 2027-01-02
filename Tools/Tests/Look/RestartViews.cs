using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("restart")]
        static IEnumerator RestartScreen(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Use Swift for the restart view.");
            yield return Berth(0);
            Journey.Start(game,1);
            Call(game,"SetStation",Expedition.Station.Helm);
            var hud=game.GetComponent<Instruments>();
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            hud.enabled=true;
            yield return Frames(90);
            Call(game,"CrashKilled");
            var pad=InputSystem.AddDevice<Gamepad>();
            foreach(var (width,height) in new[]{(1920,1080),(2560,1080),(1280,720)})
            {
                Resize(width,height);
                yield return Frames(15);
                InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(10,10),delta=new Vector2(100,100) });
                InputSystem.Update();
                yield return Frames(5);
                Save($"restart-{width}-mouse");
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.DpadDown));
                InputSystem.Update();
                yield return Frames(3);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(3);
                Save($"restart-{width}-pad");
            }
            InputSystem.RemoveDevice(pad);
        }
    }
}
