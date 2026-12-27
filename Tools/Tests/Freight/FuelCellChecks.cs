using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        const float Gap=-14.9f; // Between the vehicles.

        // Pull a nearly flat cell, dock it, bring back a spare. Real keys and
        // real walking, in the sealed hold.
        static IEnumerator SwapCells()
        {
            var trike=game.Trike;
            var ledger=game.Cells.Ledger;
            var cues=new List<CellCue>();
            void Hear(CellCue cue,Vector3 at) => cues.Add(cue);
            game.Cells.Cued+=Hear;
            FuelCell Dock(int slot) => ledger.At(CellPlace.Dock,game.FreightPeer,slot);
            Vector3 Slot(int slot) => CellDock.Center+CellDock.Facing*(CellDock.Seat(slot)+Vector3.back*.055f);
            var seat=VehicleSpec.Trike.Cells[0];
            Vector3 bay=trike.Root.TransformPoint(seat.position+seat.rotation*Vector3.back*.055f);

            Require(trike.Fitted==2 && Dock(0)?.Percent==100 && Dock(1)?.Percent==100 && Dock(2)==null,
                "two cells fitted and two spares on charge");
            // Both bays have to be workable where the trike is parked at the start.
            int port=Standing(VehicleSpec.Trike.Cells[0]), wall=Standing(VehicleSpec.Trike.Cells[1]);
            Debug.Log($"PASS standing room at the berth: aisle bay {port} spots, wall bay {wall}");
            Require(port>100 && wall>50,"room to stand at both fuel cell bays in the default berth");
            // The one dock is drawn for whichever ship the pilot is aboard.
            foreach(var socket in game.Cells.Sockets)
            {
                int own=socket.Ship;
                socket.Ship=own+5;
                for(int i=0;i<40;i++) socket.Tick(Frame);
                socket.Ship=own;
                for(int i=0;i<40;i++) socket.Tick(Frame);
            }
            Require(cues.Count==0 && !game.Cells.Busy,"looking into another ship and back moves nothing and makes no sound");
            trike.RestoreCharge(2.4f);
            float mass=game.Mass.Kilograms;
            yield return Walk(.45f,bay.z);
            yield return Aim(bay);
            Require(game.Prompt.Contains("E   Release fuel cell 25%") && game.Prompt.Contains("F   Ride") &&
                game.Prompt.Contains("Far side 25%"),"the bay offers its cell, the saddle and word of the far side");
            var low=ledger.At(CellPlace.Bay,game.FreightPeer,0);
            yield return Tap(Key.E);
            Require(game.Cells.Held==low && trike.Fitted==1 && trike.ChargeKWh==1.2f && game.Mass.Kilograms==mass,
                "the cell leaves with its own charge and stays in the ship's mass");
            Require(game.Cells.Grasp(out var glove) && glove.Id==low.Id && glove.Drawing && game.Cells.Busy,"a glove works the lever");
            bool latched=false;
            for(int i=0;i<90 && !latched;i++)
            {
                yield return null;
                latched=System.Array.Exists(Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None),v=>v.clip && v.volume>0 &&
                    v.clip.name.StartsWith("CellRelease") && Vector3.Distance(v.transform.position,bay)<.6f);
            }
            Require(latched,"the latch is heard from the bay it is on");
            float paired=trike.Strength;
            var other=ledger.At(CellPlace.Bay,game.FreightPeer,1);
            double kept=other.Charge;
            other.Charge=0;
            Require(paired is >.5f and <.8f && trike.Strength==1 && trike.Guide.Contains("flat"),"one charged cell limits the motor and none leaves only pushing");
            other.Charge=kept;
            yield return new WaitForSeconds(1.1f);
            yield return new WaitForSeconds(.5f);
            Require(cues.Count>=2 && cues[0]==CellCue.Release && cues[1]==CellCue.Slide,"lever, then rails");
            Require(!game.Cells.Busy,"the hands are free again once the cell is in them");
            yield return Aim(game.eyes.transform.position+new Vector3(1,.5f,0));
            Require(game.Prompt.Contains("Dock on the port wall") && game.Prompt.Contains("Aim at the floor"),
                "a low cell is sent back to be exchanged");
            yield return Tap(Key.Digit2);
            Require(!game.Tools.Visible && game.Pack.Held==Inventory.Tool.None,"no tool while carrying a cell");
            yield return Aim(trike.Root.position+Vector3.up*.67f);
            yield return Tap(Key.F);
            Require(!trike.Riding,"set the cell down before riding");

            Require(!game.Cells.AimFloor(new Ray(new Vector3(.6f,1.6f,-16.4f),new Vector3(0,-1,-.6f).normalized)) &&
                game.Cells.Prompt.Contains("Too close to the ramp"),"the ramp sill refuses a cell and says why");
            yield return Aim(new Vector3(.2f,0,bay.z+.8f));
            Require(game.Prompt.Contains("E   Set down"),"clear deck accepts the cell");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.5f);
            low=ledger.Find(low.Id);
            Require(game.Cells.Held==null && low.Place==CellPlace.Deck && game.Mass.Kilograms==mass,"cell stands on the deck");
            yield return Aim(low.Position);
            Require(game.Prompt.Contains("Pick up fuel cell 25%"),"cell on the deck can be picked up again");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.5f);

            yield return Walk(.45f,Gap);
            yield return Walk(-1.5f,Gap);
            yield return Walk(-1.56f,CellDock.Center.z);
            yield return Aim(Slot(2));
            Require(game.Prompt.Contains("E   Dock fuel cell 25%"),"empty slot accepts the cell");
            cues.Clear();
            yield return Tap(Key.E);
            yield return new WaitForSeconds(1.3f);
            Require(Dock(2)==low && cues.Contains(CellCue.Latch) && cues.Contains(CellCue.ChargeStart),"it latches and starts charging");
            low.Charge=FuelCell.Capacity-.05;
            for(int i=0;i<60 && low.Charge<FuelCell.Capacity;i++) yield return null;
            yield return null;
            Require(low.Charge==FuelCell.Capacity && cues.Contains(CellCue.ChargeComplete),"the dock fills it and stops");

            yield return Aim(Slot(1));
            var spare=Dock(1);
            yield return Tap(Key.E);
            yield return new WaitForSeconds(1.6f);
            Require(game.Cells.Held==spare,"take a full spare");
            yield return Aim(game.eyes.transform.position+new Vector3(1,.5f,0));
            Require(game.Prompt.Contains("Trike "),"a full one is sent to the trike");
            yield return Walk(-1.5f,Gap);
            yield return Walk(.45f,Gap);
            yield return Walk(.45f,bay.z);
            yield return Aim(bay);
            Require(game.Prompt.Contains("E   Fit fuel cell 100%"),"the open bay asks for the spare");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(1.3f);
            Require(trike.Fitted==2 && trike.ChargeKWh==6 && game.Mass.Kilograms==mass && ledger.All.Count==6,"trike recharged by hand");
            game.Cells.Cued-=Hear;

            // The order is already waiting at a depot beside this landing.
            var left=Dock(0);
            left.Charge=2;
            var spot=new FuelCell { Place=CellPlace.Ground, World=(OceanWorld.World+2)%OceanWorld.WorldCount, East=4000, North=900 };
            Require(ledger.Take(left.Id,left.Revision,game.FreightPeer) && ledger.SetDown(left.Id,left.Revision,game.FreightPeer,spot),
                "leave a cell on another world");
            yield return new WaitForSeconds(.3f);
            left=ledger.Find(left.Id);
            Require(left.Place==CellPlace.Dock && left.Charge is >=2 and <2.1 && game.Message.Contains("Freight returned") &&
                game.Mass.Kilograms==mass,"the depot returns it to the dock with the charge it had");
            trike.RestoreCharge(CargoTrike.BatteryKWh);
        }

        // Clear places in the hold where a pilot of this size can stand and
        // have the cell in this bay answer the use key.
        static int Standing(Pose seat)
        {
            var root=game.Trike.Root;
            var face=root.TransformPoint(seat.position+seat.rotation*Vector3.back*.055f);
            var motor=game.GetComponent<CharacterController>();
            float eye=game.eyes.transform.position.y-game.transform.position.y;
            int n=0;
            for(float x=-2.1f;x<1.2f;x+=.1f)
            for(float z=-16.8f;z<-10.4f;z+=.1f)
            {
                var feet=new Vector3(x,.03f,z);
                float r=motor.radius+motor.skinWidth;
                bool solid=false;
                foreach(var hit in Physics.OverlapCapsule(feet+Vector3.up*(r+.05f),feet+Vector3.up*(motor.height-r),r,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) solid|=hit!=motor;
                if(solid) continue;
                var from=feet+Vector3.up*eye;
                if(game.Cells.Aim(new Ray(from,(face-from).normalized)) && game.Cells.Prompt.Contains("Release")) n++;
            }
            return n;
        }
    }
}
