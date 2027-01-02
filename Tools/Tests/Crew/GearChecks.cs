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
            CheckReturningOre();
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
                restored[2]!=Tool.Cartridge || restored[0]!=Tool.Monocular || restored.Reserve!=8.125 || restored.Pack[3].Count!=3 || restored.Pack[3].Charge!=1.375 || bytes.Length>59)
                throw new InvalidOperationException("Gear lost slots, tool pose or suit reserves on the wire");
            var flight=gear;
            flight.Pending=new[]{Stuff.Lump(Matter.Iron,.75f)};
            flight.PendingReport=12;
            flight.Mined=7;
            var manifest=new CourierManifest();
            if(!manifest.Box(1)) throw new InvalidOperationException("Missing ore box");
            flight.CaptureBoxes(manifest);
            var empty=flight;
            manifest[0].Take(Stuff.Lump(Matter.Iron,.625f));
            flight.CaptureBoxes(manifest);
            if(!flight.News(empty,0)) throw new InvalidOperationException("Box landing did not publish Gear");
            buffer.SetLength(0);
            flight.Write(writer);
            if(!Read(buffer.ToArray(),out restored) || restored.PendingReport!=12 || restored.Pending?.Length!=1 ||
                restored.Boxes?.Length!=1 || restored.Boxes[0].id!=manifest[0].Id || restored.Boxes[0].lumps[0].Charge!=.625 ||
                restored.News(flight,0))
                throw new InvalidOperationException("Lost the pending ore report on resume");
            var checkpoint=new JourneyRecord();
            checkpoint.Stay.Guest=GuestSave.Checkpoint;
            foreach(uint award in new uint[]{0,7})
            {
                restored.Mined=award;
                checkpoint.Stay.PendingReport=11;
                if(CrewGear.Superseded(restored,checkpoint,award))
                    throw new InvalidOperationException("An old checkpoint swallowed a new cut");
                checkpoint.Stay.PendingReport=12;
                if(!CrewGear.Superseded(restored,checkpoint,award))
                    throw new InvalidOperationException("A saved box and a pending lump paid the same cut twice");
            }
            // hp-puitr. Saved in the air, landed in the box, nothing left pending.
            flight.Pending=null;
            flight.PendingReport=13;
            foreach(uint award in new uint[]{0,7})
            {
                flight.Mined=award;
                buffer.SetLength(0);
                flight.Write(writer);
                if(!Read(buffer.ToArray(),out restored) || restored.PendingReport!=13 || restored.Pending!=null ||
                    restored.Boxes?.Length!=1 || restored.Boxes[0].lumps[0].Charge!=.625)
                    throw new InvalidOperationException("A landing without pending ore lost its box or number");
                checkpoint.Stay.PendingReport=12;
                if(CrewGear.Superseded(restored,checkpoint,award))
                    throw new InvalidOperationException("A checkpoint in the air swallowed the landing");
                checkpoint.Stay.PendingReport=13;
                if(!CrewGear.Superseded(restored,checkpoint,award))
                    throw new InvalidOperationException("An old landing replaced a later saved box");
            }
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

        static void CheckReturningOre()
        {
            // Swift field suit, eight belt slots and twenty pockets. The
            // captain refunded steel into the pocket where we picked up iron.
            var kept=new CrewGear.State { Outfit=Outfit.Field, Pack=new ItemStack[ItemStore.Pack] };
            for(int i=0;i<28;i++) kept.Pack[i]=ItemStack.Of(Tool.Steel,Stuff.Bars);
            var saved=new JourneyRecord { Pack=(ItemStack[])kept.Pack.Clone(), Stores=new ItemStack[ItemStore.Ship] };
            saved.Pack[27]=Stuff.Lump(Matter.Iron,.75f);
            saved.Stay.Guest=GuestSave.Checkpoint;
            CrewGear.RestoreOre(kept,saved);
            if(!saved.Stores[0].Empty || kept.Pack[27].Item!=Tool.Steel)
                throw new InvalidOperationException("A checkpoint replayed spent iron");
            // hp-l8uba. The save holds an award that the host's copy of the pack
            // never heard of. The same award in both leaves the host's pack alone.
            var early=kept;
            early.Pack=(ItemStack[])kept.Pack.Clone();
            early.Mined=7;
            var later=saved.Copy();
            later.Stores=new ItemStack[ItemStore.Ship];
            CrewGear.RestoreOre(early,later,7);
            if(!later.Stores[0].Empty) throw new InvalidOperationException("An award was paid from both copies");
            CrewGear.RestoreOre(early,later,8);
            if(later.Stores[0].Item!=Stuff.Item(Matter.Iron) || later.Stores[0].Count!=1)
                throw new InvalidOperationException("A saved award was lost to an older pack");
            saved.Stay.Guest=GuestSave.Final;
            var full=saved.Copy();
            full.Stores=new ItemStack[ItemStore.Ship];
            Array.Fill(full.Stores,ItemStack.Of(Tool.Steel,Stuff.Bars));
            CrewGear.RestoreOre(kept,saved);
            var iron=Stuff.Item(Matter.Iron);
            if(kept.Pack[27].Count!=Stuff.Bars || !kept.Pack[28].Empty || saved.Stores[0].Item!=iron ||
                saved.Stores[0].Count!=1 || saved.Stores[0].Charge!=.75 || saved.Stay.WaitingOre!=null)
                throw new InvalidOperationException("A refund displaced iron from a full field suit");
            CrewGear.RestoreOre(kept,full);
            var ship=new ItemStore(ItemStore.Ship);
            if(!ship.Load(full.Stores) || full.Stay.WaitingOre?.Length!=1)
                throw new InvalidOperationException("Full ship stores lost the guest's iron");
            ship.Draw(0,Stuff.Bars);
            if(CrewGear.Stow(full.Stay.WaitingOre,ship)!=null || ship.Holds(iron)!=1 || ship.Slots[0].Charge!=.75)
                throw new InvalidOperationException("Deferred iron failed to reach ship stores");
        }

        // hp-yuk3s. The wearer sees a scaled tool. The other pilot must fit
        // the full-size blades beside the sleeve with only the received tuck.
        void CheckClawFold()
        {
            byte[,] expected={
                {13,11,9,6,4,2,0,0,0},
                {13,12,9,7,5,2,0,0,0},
                {13,12,10,8,5,3,1,0,0}
            };
            var writer=CrewWire.Writer(256);
            var reader=new CrewWire();
            var received=new CrewFrame();
            using var mate=new CrewSuit(game,host);
            var walking=Field<Transform>(mate,"walking");
            var wrist=Field<SuitRig>(mate,"rig").Right.Wrist;
            var elbow=wrist.parent;
            var feet=Vector3.up*100;
            var saved=Field<float>(game.Tools,"clearance");
            var wall=new GameObject("Claw check wall");
            var eye=new GameObject("Claw check eye").transform;
            try
            {
                // Keep the ray test away from the deck and the receiving suit.
                wall.transform.position=new Vector3(10,101,.05f);
                wall.AddComponent<BoxCollider>().size=new Vector3(3,3,.1f);
                Physics.SyncTransforms();
                for(int column=0;column<9;column++)
                for(int row=0;row<3;row++)
                {
                    float distance=(column+2)*.1f, stance=row*.5f;
                    eye.position=new Vector3(10,101.59f-.47f*stance,.11f+.065f*stance-distance);
                    // Raised, level, neutral breath at 64 degrees and 16:9.
                    game.Tools.Retract(eye,new(.225f,-.256f,.42f),Quaternion.Euler(-8,-27,0),
                        new(.1f,.1f,.14f),new(0,-.122f,-.09f),.92f,1);
                    var sent=NetChecks.Parked(guest);
                    sent.Crouched=row!=0;
                    sent.Hands=game.Feet.HandsForCrew(game.Tools.ClawTuck);
                    CrewFrame.Walk(CrewFrame.Part.Body,writer.Write(),ref sent);
                    CrewFrame.Walk(CrewFrame.Part.Body,reader.Read(writer.Written.ToArray()),ref received);
                    string sample=$"wall {distance:F1} m, stance {stance}, tuck {received.Hands.Tuck}";
                    if(!writer.Ok || !reader.Finished || received.Hands.Tuck!=expected[row,column] || received.Hands.Clasp!=0)
                        throw new InvalidOperationException($"Claw snapshot {sample}, expected {expected[row,column]}");

                    // Snap to standing, then take two half steps into the crouch.
                    if(row==0) mate.Hide();
                    var tie=new CrewSuit.Tie { Hands=received.Hands };
                    mate.Show(feet,received.Facing,received.Pitch,Vector3.zero,false,received.Crouched,
                        row==0?0:.095f,default,false,tie,false,1);
                    if(Mathf.Abs(Field<SuitGait>(mate,"gait").Stance-stance)>.001f)
                        throw new InvalidOperationException("Missed claw stance at "+sample);
                    var level=walking.localPosition;
                    level.y=game.Feet.SuitRest.y-.405f*stance;
                    for(int drop=0;drop<=190;drop+=95)
                    {
                        walking.localPosition=level-Vector3.up*(drop*.001f);
                        mate.Hold(Tool.Grip,false);
                        var tool=mate.Claw.Root;
                        // All six blades over 0 to 88 degrees opening, in grip metres.
                        var centre=tool.TransformPoint(0,.122f,.170f);
                        float a=tool.forward.z;
                        float front=centre.z-feet.z+.035f*Mathf.Abs(a)+.095f*Mathf.Sqrt(Mathf.Max(0,1-a*a));
                        float side=Mathf.Max(0,centre.x-feet.x-.30f), ahead=Mathf.Max(0,centre.z-feet.z-.48f);
                        float body=Mathf.Sqrt(side*side+ahead*ahead)-.105f;
                        float upper=ArmGap(centre,elbow.parent.position,elbow.position,.11f);
                        float lower=ArmGap(centre,elbow.position,wrist.position,.10f);
                        float fold=Mathf.Min(1,expected[row,column]/7f);
                        float angle=Quaternion.Angle(tool.rotation,Quaternion.Euler(55*fold,90*fold,0));
                        if(!(angle<1 && front<distance && body>0 && upper>0 && lower>0))
                            throw new InvalidOperationException($"Claw {sample}, drop {drop} mm, angle error {angle}, gaps in m: wall {distance-front}, body {body}, arm {upper}, sleeve {lower}");
                    }
                }
            }
            finally
            {
                typeof(HeldTools).GetField("clearance",Inside).SetValue(game.Tools,saved);
                Destroy(eye.gameObject);
                Destroy(wall);
            }
            Verify(true,"27 received claw poses clear the wall, suit and sleeve at three slope drops");

            static float ArmGap(Vector3 centre,Vector3 start,Vector3 end,float radius)
            {
                var arm=end-start;
                float t=Vector3.Dot(centre-start,arm)/arm.sqrMagnitude;
                return Vector3.Distance(centre,Vector3.Lerp(start,end,t))-radius-.105f;
            }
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
                CheckClawFold();
                store.Slots[6].Mode=GripMode.Scan;
                store.Slots[6].Level=true;
                store.Revision++;
            }
            yield return Wait("guest opens the same claw for Scan",()=>gear.For(guest).Mode==GripMode.Scan &&
                gear.For(guest).Pack[6].Level && (IsHost?GameObject.Find(claw+"/Beam light")?.GetComponent<Light>().enabled==true:game.Tools.InHand?.Mode==HeldTools.ClawMode.Scan));
            yield return Sync("guest-scan");
            if(!IsHost) yield return Tap(Key.Digit7);
            yield return Wait("guest puts the claw away",()=>gear.For(guest).Held==Tool.None && gear.For(guest)[6]==Tool.Grip &&
                (IsHost?GameObject.Find(claw)==null:!game.Tools.Visible));
            yield return Sync("guest-claw-stowed");
        }
    }
}
