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
        // A slow change need not be sent at every frame. A controller on the air may
        // stop by itself, so a hum that goes on is sent again.
        const float Between=.03f, Again=2;
        readonly Rumble rumble=new();
        Gamepad shaken;
        float since;
        int size;               // Of its reports, in bytes.
        byte turn;
        bool told;
        // What the controller was last told, heavy motor and light motor.
        internal Vector2 Motors { get; private set; }

        internal void Bump(float speed,bool scrape=false) => rumble.Blow(speed,scrape);

        // Runs after the world has moved. Whoever plays with the mouse feels nothing, and outside only the saddle and the earth tool are felt.
        internal void Feel(Expedition game,float dt)
        {
            // The tool keeps its last work when the world stops for a lost pilot.
            float? hardness=!game.Lost && game.Cutter is { Ready: true, Doing: not GroundTool.Work.None } tool ? tool.Hard : null;
            bool afoot=game.Outside && game.Seat!=Expedition.Station.Riding;
            bool live=OnPad && pad!=null && pad.added && game.Settings.rumble && Awake() && !game.Paused && (!afoot || hardness!=null) &&
                (Context & (Ctx.Entry|Ctx.Title|Ctx.Menu))==0;
            if(!live) { Still(); return; }
            if(shaken!=pad)
            {
                Stop();
                shaken=pad;
                size=pad is DualSenseGamepadHID ? HID.HIDDeviceDescriptor.FromJson(pad.description.capabilities).outputReportSize : 0;
            }
            // What hits the parked ship does not reach a pilot who digs beside it.
            if(afoot) rumble.Hush();
            var want=rumble.Tick(Load(game),dt,hardness);
            want=new(Mathf.Round(Mathf.Clamp01(want.x)*64)/64,Mathf.Round(Mathf.Clamp01(want.y)*64)/64);
            since+=dt;
            bool stopping=want==Vector2.zero || (want.y==0 && Motors.y>0);
            if(want==Motors ? want!=Vector2.zero && since>=Again : since>=Between || stopping || want.x>Motors.x+.1f || want.y>Motors.y+.1f)
                Drive(want);
        }

        // The seat carries the drive to the pilot, wherever the camera is. Elsewhere aboard it is felt near the machine.
        static float Load(Expedition game)
        {
            if(game.Lost || game.Outside || game.Route.Active || game.Power.Reactor is not {} core) return 0;
            float load=DriveVibration.Strength(game.PilotSpeed,core.Heat,game.EngineSpool);
            return game.Seat==Expedition.Station.Helm ? load : load*DriveVibration.Attenuation(game.sounds.ToMachinery,true);
        }

        internal void Still() { rumble.Clear(); Stop(); }

        void Stop()
        {
            if(Motors==Vector2.zero) return;
            if(shaken?.added==true) Drive(Vector2.zero);
            Motors=Vector2.zero;
        }

        void Drive(Vector2 motors)
        {
            Motors=motors;
            since=0;
            if(shaken is not DualSenseGamepadHID) { shaken.SetMotorSpeeds(motors.x,motors.y); return; }
            var report=DualSenseReport.Of(size,turn++,motors);
            if(shaken.ExecuteCommand(ref report)>=0 || told) return;
            told=true;
            Debug.LogWarning($"The controller did not take a vibration report, {size} bytes long.");
        }
    }

    // Unity's own report works on a cable only and turns the light bar black each
    // time. This one also works on the air, which asks for a checksum, and leaves
    // the light alone. Layout from hid-playstation.c in Linux.
    [StructLayout(LayoutKind.Explicit,Size=InputDeviceCommand.BaseCommandSize+Longest)]
    internal struct DualSenseReport : IInputDeviceCommandInfo
    {
        const int Base=InputDeviceCommand.BaseCommandSize, Cable=48, Air=78, Longest=547;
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
        internal static DualSenseReport Of(int size,byte turn,Vector2 motors)
        {
            byte heavy=(byte)Mathf.RoundToInt(255*motors.x), light=(byte)Mathf.RoundToInt(255*motors.y);
            var type=new FourCC('H','I','D','O');
            if(size<Air) return new() { command=new(type,Base+Mathf.Max(Cable,size)), Id=2, B1=Motors, B3=light, B4=heavy };
            // Windows wants the full length, the Mac only what is in use.
            var r=new DualSenseReport { command=new(type,Base+(FlightSettings.Windows ? Mathf.Min(size,Longest) : Air)),
                Id=0x31, B1=(byte)(turn<<4), B2=0x10, B3=Motors, B5=light, B6=heavy };
            uint sum=~0u;
            foreach(byte b in stackalloc byte[]{ 0xA2,r.Id,r.B1,r.B2,r.B3,r.B4,r.B5,r.B6 }) sum=Add(sum,b);
            for(int i=7;i<Air-4;i++) sum=Add(sum,0);
            r.Check=~sum;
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
