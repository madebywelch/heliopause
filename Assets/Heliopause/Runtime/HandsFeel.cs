using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.HID;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;

namespace Heliopause
{
    // What the controller gives back to the hands.
    public sealed partial class Hands
    {
        readonly Rumble rumble=new();
        Gamepad shaken;
        int size;               // Of its reports, in bytes.
        byte turn;
        bool told;
        PadLight bar;
        // What the controller was last told, heavy motor and light motor.
        internal Vector2 Motors { get; private set; }

        internal void Bump(float speed,bool scrape=false,bool landing=false) => rumble.Blow(speed,scrape,landing);

        // A single light motor tap per receipt. Even a burst of delayed
        // receipts cannot keep the motor running.
        bool chip;
        float chipWait;
        internal void Chip() => chip=true;

        internal void Ignition() => rumble.Ignite();
        internal void Crash() => rumble.Crash();

        internal void Feel(Expedition game,float dt)
        {
            var current=pad?.added==true ? pad : null;
            if(shaken!=current)
            {
                Stop();
                Calm();
                shaken=current;
                bar=PadLight.None;
                turn=0;
                size=shaken is DualSenseGamepadHID ? HID.HIDDeviceDescriptor.FromJson(shaken.description.capabilities).outputReportSize : 0;
            }
            bool focused=shaken!=null && Awake();
            bool playing=focused && !game.Paused;
            if(shaken is DualSenseGamepadHID && (focused || bar==PadLight.Red))
                Light(playing && !game.AtTitle && game.AirWarning ? PadLight.Red : PadLight.Blue);

            bool bootsOnly=game.Outside && game.Seat!=Expedition.Station.Riding;
            bool live=playing && OnPad && game.Settings.rumble && !game.Reading &&
                !Covering && (Context & Ctx.World)!=0 && (!bootsOnly || game.Seat==Expedition.Station.Walking);
            chipWait=Mathf.Max(0,chipWait-dt);
            bool tap=chip && chipWait==0;
            chip=false;
            if(!live) { rumble.Clear(dt); Stop(); return; }
            var want=rumble.Tick(dt,bootsOnly);
            if(bootsOnly) chipWait=0;
            else if(tap) chipWait=.4f;
            if(chipWait>.365f) want.y=Mathf.Max(want.y,.094f);
            want=new(Mathf.Round(want.x*64)/64,Mathf.Round(want.y*64)/64);
            if(want!=Motors) Drive(want);
        }

        internal void Still() { chip=false; chipWait=0; rumble.Clear(); Stop(); Calm(); }

        void Calm()
        {
            if(bar==PadLight.Red && shaken.added) Light(PadLight.Blue);
        }

        void Light(PadLight next)
        {
            if(bar==next) return;
            if(bar==PadLight.None && size>=DualSenseReport.Air)
                Send(DualSenseReport.Of(size,turn++,default,PadLight.Setup));
            Send(DualSenseReport.Of(size,turn++,default,next));
            bar=next;
        }

        void Stop()
        {
            if(Motors==Vector2.zero) return;
            if(shaken?.added==true) Drive(Vector2.zero);
            Motors=Vector2.zero;
        }

        void Drive(Vector2 motors)
        {
            Motors=motors;
            if(shaken is not DualSenseGamepadHID) { shaken.SetMotorSpeeds(motors.x,motors.y); return; }
            Send(DualSenseReport.Of(size,turn++,motors));
        }

        void Send(DualSenseReport report)
        {
            if(shaken.ExecuteCommand(ref report)>=0 || told) return;
            told=true;
            Debug.LogWarning($"The controller did not take an output report, {size} bytes long.");
        }
    }

    internal enum PadLight { None, Setup, Blue, Red }

    // Unity's motor report also blacks out the bar. Use separate enable bits
    // for each effect, as in Linux hid-playstation.c and SDL_hidapi_ps5.c.
    [StructLayout(LayoutKind.Explicit,Size=InputDeviceCommand.BaseCommandSize+Longest)]
    internal struct DualSenseReport : IInputDeviceCommandInfo
    {
        const int Base=InputDeviceCommand.BaseCommandSize, Cable=48, Longest=547;
        internal const int Air=78;
        const byte Motors=3; // Vibration as on a DualShock, in place of the fine haptics.
        public FourCC typeStatic => new('H','I','D','O');
        [FieldOffset(0)] InputDeviceCommand command;
        [FieldOffset(Base)] internal byte Id;
        [FieldOffset(Base+1)] internal byte B1;
        [FieldOffset(Base+2)] internal byte B2;
        [FieldOffset(Base+3)] internal byte B3;
        [FieldOffset(Base+4)] internal byte B4;
        [FieldOffset(Base+5)] internal byte B5;
        [FieldOffset(Base+6)] internal byte B6;
        [FieldOffset(Base+Air-4)] internal uint Check;

        internal readonly int Length => command.payloadSizeInBytes;

        // The device says how long its reports are, and only one on the air takes long ones.
        internal static DualSenseReport Of(int size,byte turn,Vector2 motors,PadLight bar=PadLight.None)
        {
            bool air=size>=Air;
            // Windows wants the full length, the Mac only what is in use.
            int length=air ? (FlightSettings.Windows ? Mathf.Min(size,Longest) : Air) : Mathf.Max(Cable,size);
            System.Span<DualSenseReport> buffer=stackalloc DualSenseReport[1];
            ref var r=ref buffer[0];
            r=new() { command=new(new FourCC('H','I','D','O'),Base+length), Id=(byte)(air?0x31:2) };
            if(air) { r.B1=(byte)(turn<<4); r.B2=0x10; }
            var bytes=MemoryMarshal.AsBytes(buffer).Slice(Base);
            var common=bytes.Slice(air?3:1);
            if(bar==PadLight.None)
            {
                common[0]=Motors;
                common[2]=(byte)Mathf.RoundToInt(255*motors.y);
                common[3]=(byte)Mathf.RoundToInt(255*motors.x);
            }
            else if(bar==PadLight.Setup)
            {
                // dualsense_reset_leds releases the Bluetooth startup animation.
                common[38]=2;
                common[41]=2;
            }
            else
            {
                common[1]=4;
                if(bar==PadLight.Red) common[44]=255;
                else { common[45]=16; common[46]=40; }
            }
            if(air)
            {
                uint sum=Add(~0u,0xA2);
                foreach(byte b in bytes.Slice(0,Air-4)) sum=Add(sum,b);
                r.Check=~sum;
            }
            return r;
        }

        // CRC-32, one byte further.
        internal static uint Add(uint sum,byte b)
        {
            sum^=b;
            for(int i=0;i<8;i++) sum=(sum>>1)^((sum&1)*0xEDB88320u);
            return sum;
        }
    }
}
