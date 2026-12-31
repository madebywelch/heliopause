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
            CrewGear.State Fresh()
            {
                var pack=new ItemStack[ItemStore.Pack];
                pack[0]=ItemStack.Of(Tool.Monocular);
                pack[2]=ItemStack.Of(Tool.Cartridge);
                pack[2].Charge=8.125;
                pack[3]=ItemStack.Of(Tool.Kit,3);
                pack[3].Charge=1.375;
                pack[31]=ItemStack.Of(Tool.Detector);
                return new CrewGear.State { Pack=pack,Selected=31,Equipped=Tool.Monocular,Held=Tool.Monocular,Scoped=true,Outfit=Outfit.Cold,OnSuit=true,Suit=461.875 };
            }
            var gear=Fresh();
            static bool Read(byte[] packet,out CrewGear.State value)
            {
                using var reader=new BinaryReader(new MemoryStream(packet));
                value=default;
                try { return CrewGear.State.Read(reader,out value); }
                catch(EndOfStreamException) { return false; }
            }

            using var buffer=new MemoryStream();
            using var writer=new BinaryWriter(buffer);
            if(!gear.Valid) throw new InvalidOperationException("Invalid gear before writing the packet");
            gear.Write(writer);
            var bytes=buffer.ToArray();
            if(!Read(bytes,out var restored) || !gear.Same(restored) || restored[31]!=Tool.Detector ||
                restored[2]!=Tool.Cartridge || restored[0]!=Tool.Monocular || restored.Reserve!=8.125 || restored.Pack[3].Count!=3 || restored.Pack[3].Charge!=1.375 || bytes.Length>48)
                throw new InvalidOperationException("Gear lost slots, tool pose or suit reserves on the wire");
            var dry=gear;
            dry.OnSuit=false;
            var wet=dry;
            wet.VisorNeeded=true;
            buffer.SetLength(0);
            wet.Write(writer);
            if(!Read(buffer.ToArray(),out restored) || !restored.VisorNeeded || restored.OnSuit || !dry.News(wet,0) || !wet.News(dry,0))
                throw new InvalidOperationException("Wet visor changes must travel even while breathing outside air");
            if(Read(bytes[..^1],out _) || Read(new byte[12],out _)) throw new InvalidOperationException("Gear accepted a torn packet");
            bytes[3]|=0x80;
            if(!Read(bytes,out restored) || !restored.FirstIron || !gear.News(restored,0))
                throw new InvalidOperationException("First iron must travel even if the pack looks unchanged");
            if(Read(new byte[27],out _) || Read(new byte[29],out _))
                throw new InvalidOperationException("Gear accepted invalid size");
            var invalid=gear;
            invalid.Pack[3].Count=CrateShelf.Stack+1;
            if(invalid.Valid) throw new InvalidOperationException("Overfull stack accepted");
            invalid=Fresh();
            invalid.Pack[9]=new ItemStack { Item=(Tool)byte.MaxValue, Count=1 };
            if(invalid.Valid) throw new InvalidOperationException("Unknown item accepted");
            invalid=gear=Fresh();
            invalid.Suit=double.NaN;
            if(invalid.Valid) throw new InvalidOperationException("NaN suit tank accepted");
            invalid=gear;
            invalid.Pack[2].Charge=601;
            if(invalid.Valid) throw new InvalidOperationException("Overfull cartridge accepted");
            invalid=Fresh();
            invalid.Equipped=invalid.Held=Tool.Detector;
            invalid.Scoped=false;
            if(invalid.Valid) throw new InvalidOperationException("Stored detector raised from the pack");
        }

        IEnumerator CheckHeldTools()
        {
            var gear=crew.Get<CrewGear>();
            string model="Crew "+guest+"/Tool grip/Detector";
            var current=new JourneyRecord();
            if(!IsHost)
            {
                game.Pack.Capture(current);
                var old=new JourneyRecord();
                game.Pack.Capture(old);
                old.Pack[1]=ItemStack.Of(Tool.Monocular);
                old.Pack[2]=ItemStack.Of(Tool.Detector);
                old.Pack[3]=ItemStack.Of(Tool.Builder);
                old.Pack[6]=ItemStack.Of(Tool.Mover);
                game.Pack.Restore(old);
                yield return Tap(Key.Digit3);
            }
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

            var store=game.Pack.Store;

            if(!IsHost)
            {
                game.Pack.Restore(current);
                Verify(game.Pack[6]==Tool.Grip,"the guest starts with a multi-tool on key 7");
                yield return Tap(Key.Digit7);
            }
            string claw="Crew "+guest+"/Tool grip/Multi-tool";
            yield return Wait("guest holds the claw with its hose",()=>gear.For(guest).Held==Tool.Grip &&
                (IsHost?GameObject.Find(claw+"/Hose")!=null:game.Tools.Current==Tool.Grip));
            yield return Sync("guest-claw");
            if(!IsHost)
            {
                store.Slots[6].Mode=GripMode.Scan;
                store.Slots[6].Level=true;
                store.Revision++;
            }
            yield return Wait("guest opens the same claw for Scan",()=>gear.For(guest).Mode==GripMode.Scan &&
                gear.For(guest).Pack[6].Level && (IsHost?GameObject.Find(claw+"/Eye/Halo")!=null:game.Tools.InHand?.Mode==HeldTools.ClawMode.Scan));
            yield return Sync("guest-scan");
            if(!IsHost) yield return Tap(Key.Digit7);
            yield return Wait("guest puts the claw away",()=>gear.For(guest).Held==Tool.None && gear.For(guest)[6]==Tool.Grip &&
                (IsHost?GameObject.Find(claw)==null:!game.Tools.Visible));
            yield return Sync("guest-claw-stowed");
        }
    }
}
