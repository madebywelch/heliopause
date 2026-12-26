using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckGear()
        {
            var gear=new CrewGear.State
            {
                Slots=3ul<<62|1ul<<4|2ul,Selected=31,Equipped=Tool.Monocular,Held=Tool.Monocular,
                Scoped=true,OnSuit=true,Suit=461.875,Reserve=8.125
            };
            static bool Read(byte[] packet,out CrewGear.State value)
            {
                using var reader=new BinaryReader(new MemoryStream(packet));
                return CrewGear.State.Read(reader,out value);
            }

            using var buffer=new MemoryStream();
            using var writer=new BinaryWriter(buffer);
            gear.Write(writer);
            var bytes=buffer.ToArray();
            if(!Read(bytes,out var restored) || !gear.Same(restored) || restored[31]!=Tool.Detector ||
                restored[2]!=Tool.Cartridge || restored[0]!=Tool.Monocular)
                throw new InvalidOperationException("Gear lost slots, tool pose or suit reserves on the wire");
            bytes[11]|=0x80;
            if(Read(bytes,out _) || Read(new byte[27],out _) || Read(new byte[29],out _))
                throw new InvalidOperationException("Gear accepted unknown flags or invalid size");
            var invalid=gear;
            invalid.Slots|=1ul<<8;
            if(invalid.Valid) throw new InvalidOperationException("Duplicate cartridge accepted");
            invalid=gear;
            invalid.Suit=double.NaN;
            if(invalid.Valid) throw new InvalidOperationException("NaN suit tank accepted");
            invalid=gear;
            invalid.Reserve=181;
            if(invalid.Valid) throw new InvalidOperationException("Overfull cartridge accepted");
            invalid=gear;
            invalid.Equipped=invalid.Held=Tool.Detector;
            invalid.Scoped=false;
            if(invalid.Valid) throw new InvalidOperationException("Stored detector raised from the pack");
        }

        IEnumerator CheckHeldTools()
        {
            var gear=crew.Get<CrewGear>();
            string model="Crew "+guest+"/Tool grip/Detector";
            if(!IsHost) yield return Tap(Key.Digit3);
            yield return Wait("guest detector visible on both decks",()=>
                gear.For(guest).Held==Tool.Detector && gear.For(guest).Selected==2 &&
                (IsHost?GameObject.Find(model)!=null:game.Tools.Current==Tool.Detector));
            Verify(gear.For(host).Valid && gear.For(host).Held==Tool.None && gear.For(host).Selected==0 &&
                gear.For(guest).Valid && gear.For(guest)[2]==Tool.Detector,
                "guest hotbar and reserve stay separate from the captain");
            yield return Sync("guest-tool");
            if(!IsHost) yield return Tap(Key.Digit3);
            yield return Wait("guest holsters the detector",()=>gear.For(guest).Held==Tool.None &&
                (IsHost?GameObject.Find(model)==null:!game.Tools.Visible));
            yield return Sync("guest-holster");
        }
    }
}
