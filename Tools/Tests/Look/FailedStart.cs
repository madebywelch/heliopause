using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        internal void FailStart(bool owned,string reason)
        {
            var attempt=new WayIn(Departure.Settle,ShipType.Swift,1,false);
            attempt.Fail(reason);
            if(owned)
            {
                way=attempt;
                attempt.Owner=this;
            }
            else
            {
                // As during a scene change, the old pilot no longer reads input.
                // A pending site makes the batch editor honour ShowDeparture.
                Order(Departure.Settle,ShipType.Swift,1);
                WayIn.Carried=attempt;
                enabled=false;
            }
            view.Present(attempt);
            view.ResetReturnBox();
        }
    }

    public sealed partial class TitleView
    {
        internal void ResetReturnBox() => backButton=default;
        internal Rect ReturnBox => backButton;
        internal bool ReturnPad => way!=null && (way.Owner ? way.Owner.Hands : fallback)?.OnPad==true;
        internal void ClickReturn() => Escape(backButton.x,backButton.y,1);
    }

    // The batch Game view has no desktop mouse. Give the button its own
    // press and release passes, with the same control ID in each.
    [DefaultExecutionOrder(-10000)]
    public sealed class FailedStart : MonoBehaviour
    {
        [StructLayout(LayoutKind.Explicit,Size=64)]
        struct Report : IInputStateTypeInfo
        {
            public FourCC format => new('H','I','D');
            [FieldOffset(0)] public byte Id;
            [FieldOffset(1)] public byte LX;
            [FieldOffset(2)] public byte LY;
            [FieldOffset(3)] public byte RX;
            [FieldOffset(4)] public byte RY;
            [FieldOffset(8)] public byte Face;
        }

        internal Gamepad Pad;
        int click;
        internal void Send(string action)
        {
            if(action=="mouse") click=2;
            if(action=="move") InputSystem.QueueStateEvent(Mouse.current,new MouseState { delta=new Vector2(100,100) });
            InputSystem.QueueStateEvent(Keyboard.current,action=="esc"?new KeyboardState(Key.Escape):new KeyboardState());
            InputSystem.QueueStateEvent(Pad,new Report { Id=1,LX=128,LY=128,RX=128,RY=128,
                Face=(byte)(action=="circle"?72:action=="pad"?4:8) });
        }

        void Update() => InputSystem.Update();

        void OnGUI()
        {
            if(click==0 || Event.current.type!=EventType.Repaint) return;
            var frame=Event.current;
            var title=TitleView.Current;
            var matrix=GUI.matrix;
            try
            {
                GUI.matrix=Matrix4x4.identity;
                Event.current=new Event { type=click--==2?EventType.MouseDown:EventType.MouseUp,
                    button=0,clickCount=1,mousePosition=title.ReturnBox.center };
                title.ClickReturn();
            }
            finally { Event.current=frame; GUI.matrix=matrix; }
        }
    }
}
