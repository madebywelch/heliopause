using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        IEnumerator TransitPart()
        {
            yield return FormParty();
            yield return JoinFreighter("boarding");
            if(IsHost)
            {
                Take(Expedition.Station.Helm);
                if(!game.EngineOn) yield return Tap(Key.I);
                yield return Wait("drive available for warp",()=>game.DriveReady);
                Outbound();
            }
            yield return Wait("both aboard in orbit",()=>game.InOrbit && game.Route.DestinationSet);
            yield return Sync("in-orbit");
            yield return Transit();
            yield return HostLoss();
        }

        IEnumerator Transit()
        {
            yield return OpenWarp();
            if(!Helper)
            {
                Verify(game.SealDoors(),"captain starts sealing ship for warp");
                yield return Wait("ready for warp",()=>game.DoorsLocked && !game.DoorOpen && game.seal.enabled);
                yield return Sync("plotted");
                yield return Jump();
            }
            else
            {
                yield return Wait("passenger reads the range to the world the captain clicked",()=>game.InOrbit && !game.Route.Active &&
                    game.Route.DestinationSet && game.Route.TargetWorld==BinarySystem.Next(game.Path.World) &&
                    game.Route.DistanceKm>1000 && game.Route.Target.sqrMagnitude>.9f);
                yield return Sync("plotted");
            }
            yield return Wait("both pilots see outbound warp",()=>game.Route.Active && game.Route.Progress>.04f);
            Verify(game.DoorsLocked && !game.DoorOpen && game.Route.DestinationSet && game.Route.TargetWorld!=game.Path.World,
                "both pilots see a sealed cabin during interplanetary warp");
            yield return Exchange("warp deck",ChatText.Ship,true);
            yield return Exchange("warp near",ChatText.Nearby,true);
            Verify(game.Route.Active && double.IsInfinity(Chat.Apart(host,guest)),"both were still in the warp, where nobody has a place");
            yield return Sync("transit");
            if(!Helper) yield return Tap(Key.J);
            yield return Wait("J drops both pilots into free flight",()=>!game.Route.Active && game.InOrbit &&
                game.Route.InTransitSpace && Find(Owner).Frame.Orbit && !Find(Owner).Frame.InTransfer,5);
            var release=Find(Owner).Frame;
            Verify(game.Path.World==release.World && Math.Abs(game.Path.Altitude-release.Altitude)<500 &&
                game.Path.Speed<2500 && game.Route.CanSelect(game.Path.World) && game.DoorsLocked,
                $"same primary at release, altitude {game.Path.Altitude:F1} m, speed {game.Path.Speed:F1} m/s");
            yield return Sync("free");
            if(!Helper)
            {
                Verify(game.Route.Select(game.Path.World),"pilot selects own primary from deep space");
                yield return Jump();
            }
            yield return Wait("passenger follows the new same-primary warp",()=>game.Route.Active &&
                game.Route.TargetWorld==game.Path.World && game.Route.Progress>.001f);
            yield return Sync("homebound");
        }

        // Place only the departure orbit. The jumps and dropouts themselves run
        // through normal controls, route and crew updates.
        void Outbound()
        {
            int world=OceanWorld.World, destination=BinarySystem.Next(world);
            var radial=Unity.Mathematics.math.normalize(BinarySystem.Separation(world,destination,BinarySystem.Time));
            var orbit=new Orbit(Math.Atan2(radial.z,radial.y)+.2,Math.Asin(radial.x),world);
            typeof(Expedition).GetProperty(nameof(game.Path)).SetValue(game,orbit);
            typeof(Expedition).GetProperty(nameof(game.InOrbit)).SetValue(game,true);
            Verify(game.Route.Select(destination),"outbound destination selected");
        }

        // A warp with the stern open. What is loose in the hold goes for both of
        // them, and the passenger who stands there ends at the sill on a line.
        IEnumerator OpenWarp()
        {
            if(!Hauls(Find(Owner).Hull)) yield break;
            float sill=ShipType.Dray.Aft.Landing.z;
            int loose=-1;
            var ledger=game.Cells.Ledger;
            var kept=game.Manifest.Snapshot();
            int credits=game.Manifest.Credits;
            if(IsHost)
            {
                var spare=ledger.At(CellPlace.Dock,Owner,1) ?? ledger.At(CellPlace.Dock,Owner,0);
                Verify(ledger.Take(spare.Id,spare.Revision,Owner) && ledger.SetDown(spare.Id,spare.Revision,Owner,
                    new FuelCell { Place=CellPlace.Deck,Ship=Owner,Position=new Vector3(1.2f,.12f,-1.5f) }),"a spare cell stands loose in the hold");
            }
            FuelCell Loose() { foreach(var cell in ledger.All) if(cell.Place==CellPlace.Deck && cell.Ship==Owner) return cell; return null; }
            yield return Wait("both see the loose cell",()=>Loose()!=null);
            loose=Loose().Id;
            if(!Helper)
            {
                var carried=Box(1,FreightStage.Carried);
                carried.Carrier=Handler;
                Verify(game.Manifest.Restore(new[]{Box(0,FreightStage.Secured),carried},credits),"one case racked and one in the passenger's hands");
            }
            yield return Wait("both see the case in hand",()=>game.Freight.Count==2 && game.Freight[1]?.Carrier==Handler);
            string caseName=game.Freight[1].Contents.ToUpperInvariant();
            if(Helper) Place(new Vector3(.9f,.06f,-5.4f));
            else { yield return Tap(Key.G); Verify(game.Venting || game.RampRequested,"G lets the hold's air out, "+game.Message); }
            yield return Wait("the stern is open",()=>game.ObservedRamp?.Open==true,40);
            yield return Sync("stern-open");
            Verify(!Helper || game.transform.position.z>-6.5f,$"the passenger still stands in the hold at {game.transform.position:F1}");
            if(!Helper)
            {
                game.Route.Observe(game.Path,game.Attitude);
                game.StopTurn(Quaternion.LookRotation(game.Route.Target));
                yield return null;
                yield return Tap(Key.J);
                Verify(game.Route.Active && game.RampRequested,$"warp begins with the stern open, {game.Message}");
            }
            yield return Wait("warp seen aboard",()=>game.Route.Active);
            yield return Wait("the loose cell is lost for both",()=>ledger.Find(loose)?.Place==CellPlace.Lost);
            yield return Wait("the case in hand is lost for both and the racked one is not",()=>game.Freight.Count==1 && game.Freight[0]?.Stage==FreightStage.Secured);
            if(Helper) yield return Wait("the ship panel names the lost case",()=>game.HoldCaution=="LOST IN WARP / "+caseName,5);
            yield return Wait("the passenger is held at the sill",()=>Find(Handler).Frame.Rail==(int)Lifeline.Rail.Stern && Find(Handler).Frame.Feet.z<sill-.1f,8);
            for(float t=0;t<4;t+=Time.deltaTime) yield return null;
            var body=Find(Handler).Frame;
            Verify(body.Feet.z<sill+1.1f && body.Feet.z>sill-2.4f && !body.Floating && game.Recovery==0,$"and stays there, feet {body.Feet:F1}, {game.Message}");
            Verify(ledger.Count(CellPlace.Bay,Owner)==2,"fitted cells stay in the trike");
            yield return Sync("swept");
            if(!Helper)
            {
                yield return Tap(Key.J);
                yield return Wait("captain leaves warp",()=>!game.Route.Active && game.InOrbit);
            }
            if(Helper) Place(Forward(game.ObservedHull));
            yield return Wait("the passenger is forward",()=>Mathf.Abs(Find(Handler).Frame.Feet.z-Forward(game.ObservedHull).z)<1.2f && Find(Handler).Frame.Rail==0);
            if(!Helper)
            {
                Verify(game.SealDoors(),"captain shuts the stern");
                yield return Wait("shut",()=>!game.DoorOpen,20);
                game.UnlockDoors();
                game.Manifest.Restore(kept,credits);
                Outbound();
            }
            yield return Wait("both are on course again",()=>!game.DoorOpen && !game.Route.Active && game.Route.DestinationSet);
            yield return Sync("restowed");
        }

        IEnumerator Jump()
        {
            game.Route.Observe(game.Path,game.Attitude);
            game.StopTurn(Quaternion.LookRotation(game.Route.Target));
            yield return null;
            yield return Tap(Key.J);
            Verify(game.Route.Active,game.Route.Active?"J began warp with the cabin sealed":"Warp failed, "+game.Message);
        }

        IEnumerator HostLoss()
        {
            yield return Wait("passenger aboard before host loss",()=>Find(Handler).Aboard==Owner);
            yield return LostOutside();
            // The supervisor terminates only this test's host after both markers exist.
            yield return Sync("drop");
            if(IsHost) { yield return Wait("host termination",()=>false); yield break; }
            yield return Title(hostLost:true);
            Verify(AudioListener.volume==0,"silent after reload");
            game.BeginSession();
            yield return null;
            Verify(!game.AtTitle && !game.Paused && !crew.Active && !crew.Visiting,
                "passenger can start a solo session after sudden host loss");
        }
        // The passenger is on a line when a machine goes away.
        IEnumerator LostOutside()
        {
            bool aft=Hauls(Find(Owner).Hull);
            if(!Helper)
            {
                yield return Tap(Key.J);
                yield return Wait("captain leaves warp",()=>!game.Route.Active && game.InOrbit);
                typeof(Expedition).GetProperty(nameof(game.Path)).SetValue(game,new Orbit(.2,.1,OceanWorld.World));
                yield return null;
                game.UnlockDoors();
                yield return Wait("the route is over",()=>!game.Route.Active,60);
                game.OpenToSpace(aft?ShipAir.Room.Cargo:game.Hull.Air.Entry);
            }
            yield return Wait("ship open for the last trip",()=>(aft?game.ObservedRamp?.Open==true:game.HatchAperture>.99f) && !game.Route.Active,40);
            if(Helper) yield return StepOut(aft?new Vector3(.3f,.2f,-2.2f):Off(game.ObservedHull,2,.2f,.4f),aft?Lifeline.Rail.Stern:Lifeline.Rail.Hatch);
            yield return Wait("passenger is adrift",()=>Find(Handler).Frame.Floating && Find(Handler).Frame.Line>6 &&
                Find(Handler).Frame.Rail==(int)(aft?Lifeline.Rail.Stern:Lifeline.Rail.Hatch) && Lines()==1);
            yield return Sync("overboard");
            // In one of the pairs the guest goes first, in the others the host.
            if(!Matched) yield break;
            if(!IsHost)
            {
                crew.Disconnect();
                yield return Title();
                Verify(!game.Walk.Floating && Lines()==0,"leaving the session from the end of a line ends in a fresh ship");
            }
            else
            {
                yield return Wait("the passenger is gone",()=>crew.Pilots.Length==1);
                yield return Wait("nobody is waited for",()=>!game.CrewOutside && Lines()==0,20);
                // Doors stay as they were left, so the captain shuts this one.
                Verify(game.DoorOpen && game.SealDoors(),"captain shuts the ship after them");
                yield return Wait("the ship is shut",()=>!game.DoorOpen,20);
                if(!game.EngineOn) { yield return Tap(Key.I); yield return Wait("drive runs",()=>game.DriveReady); }
                yield return Tap(Key.Z);
                Verify(game.Cruising,"cruise can be set again, "+game.Message);
                yield return Tap(Key.Z);
                KeyState(Key.W);
                yield return null;
                yield return null;
                Verify(game.FlightInput.z>0 && !game.Cruising,$"the drives answer again, input {game.FlightInput}, {game.Message}");
                KeyState();
            }
            yield return Sync("vanished");
            if(!IsHost) yield return Connect();
            yield return Wait("both connected once more",()=>crew.Pilots?.Length==2,60);
        }
    }
}
