using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        static IEnumerator EnterEngineering()
        {
            yield return Walk(0,KestrelWalk.Entrance);
            var door=game.Bay.Door;
            if(!door.Open)
            {
                yield return Aim(new Vector3(.25f,1.2f,-5.57f));
                Require(game.Prompt.Contains("Open engineering"),"engineering leaves in reach");
                yield return Tap(Key.E);
                yield return new WaitForSeconds(.9f);
            }
            Require(door.Open && door.Aperture==1,"engineering passage clear");
            yield return Walk(0,-7.3f);
            Require(!game.Outside && game.Feet.Grounded,"enter engineering on foot");
        }

        static IEnumerator EnterHold(bool inspect)
        {
            yield return EnterEngineering();
            var door=game.Bay.CargoDoor;
            Require(door is { Open:false, Aperture:0 },"cargo gate seated before gaining access");
            yield return Walk(0,-8.32f);
            yield return Aim(new Vector3(.22f,1.26f,CargoDoor.Plane));
            Require(game.Prompt.Contains("Open cargo bulkhead"),"closed cargo leaf blocks the passage");
            if(inspect) Capture("cargo-gate");
            yield return CargoGate(true,true);
            yield return Walk(0,-10.4f);
            Require(!game.Outside && game.Feet.Grounded,"cross engineering sill onto freight deck");
            if(!inspect) yield break;
            yield return Aim(CargoDoor.AftPad);
            Require(game.Prompt.Contains("Close cargo bulkhead"),"aft control accessible");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.22f);
            Require(!door.Open && door.Aperture is >0 and <1,"gate closing");
            var probe=new GameObject("Cargo threshold obstruction");
            try
            {
                probe.transform.position=new(0,1,CargoDoor.Plane);
                probe.AddComponent<BoxCollider>().size=Vector3.one*.18f;
                Physics.SyncTransforms();
                yield return new WaitForSeconds(.55f);
                Require(door.Open && door.Aperture==1,"obstruction reverses closing cargo leaves");
                yield return Tap(Key.E);
                Require(door.Open,"cannot close over a solid in the threshold");
            }
            finally { Object.DestroyImmediate(probe); }
            yield return CargoGate(false,false);
            yield return Aim(new Vector3(0,1,-17.55f));
            Capture("cargo-bay");
            yield return Walk(.67f,-11.12f);
            yield return Aim(new Vector3(1.696f,1.381f,-10.954f));
            Require(game.Prompt.Contains("reactor"),"reactor accessible from cargo aisle");
            Capture("reactor");
            yield return Walk(Lane,-11.12f);
        }

        static IEnumerator CargoGate(bool forward,bool open)
        {
            yield return Aim(forward?CargoDoor.ForwardPad:CargoDoor.AftPad);
            Require(game.Prompt.Contains(open?"Open cargo bulkhead":"Close cargo bulkhead"),
                "cargo gate rocker in reach");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(1);
            Require(game.Bay.CargoDoor.Open==open && game.Bay.CargoDoor.Aperture==(open?1:0),
                open?"cargo gate clear":"cargo gate sealed");
        }

        static IEnumerator WalkWhileLowering(CargoRamp ramp)
        {
            // Deliberately walk into the guard before the pressure leaf
            // levels. Holding forward must neither stall it nor pass through.
            bool waited=false;
            for(int i=0;i<100 && game.transform.position.z> -19.55f;i++)
            {
                Input(Turn(new Vector3(0,-.35f,-1)),Key.W);
                yield return null;
                if(ramp.Walkable) continue;
                if(game.transform.position.z< -17.03f) waited=true;
                if(game.Outside) Require(false,"crossed the upright pressure leaf");
            }
            Input();
            yield return null;
            Require(waited && ramp.Walkable && ramp.Moving && !ramp.Interlock.enabled &&
                game.transform.position.z<= -19.55f && game.Outside && game.Feet.Grounded,
                "walk from the threshold onto a moving stern slide");
            var start=game.transform.position;
            Require(!game.ToggleCargoRamp() && game.RampRequested,"no reversal through a moving rider");
            for(int i=0;i<60 && ramp.Moving;i++) yield return null;
            Require(ramp.Open && game.Feet.Grounded && game.transform.position.y<start.y-.15f &&
                game.Recovery==0,"idle rider follows the lowering deck to the ground");
            yield return Walk(1,-16.65f);
        }

        static IEnumerator CycleRamp(bool open,bool exterior=false)
        {
            var ramp=(CargoRamp)game.CargoRamp;
            Require(ramp.Safe==open && !ramp.Moving && game.Outside==exterior,
                "ramp ready from "+(exterior?"ground":"bay"));
            if(exterior)
            {
                yield return Walk(2.9f,-19);
                yield return Aim(CargoRamp.OutsideButton);
            }
            else
            {
                yield return Walk(Lane,-16.65f);
                yield return Walk(1,-16.65f);
                yield return Aim(CargoRamp.InsideButton);
            }
            Require(game.Prompt.Contains(open?"Lower stern ramp":"Raise and seal stern ramp"),
                "freight ramp control in reach");
            if(open && exterior)
            {
                var obstruction=new GameObject("Stern gate obstruction test");
                try
                {
                    obstruction.transform.position=ramp.Root.TransformPoint(CargoRamp.Hinge+new Vector3(0,1,-1));
                    obstruction.AddComponent<CapsuleCollider>();
                    Physics.SyncTransforms();
                    yield return Tap(Key.E);
                    Require(!game.RampRequested && ramp.Safe && game.Message.Contains("solid"),
                        "solid obstruction behind the ship prevents deployment");
                }
                finally { Object.DestroyImmediate(obstruction); }
            }
            if(open && !exterior) yield return OpenDoor(()=>game.RampRequested);
            else yield return Tap(Key.E);
            yield return new WaitForSeconds(.75f);
            Require(game.RampRequested==open && ramp.Moving && ramp.Progress is >0 and <1 &&
                ramp.Interlock.enabled==!ramp.Walkable && game.DoorOpen,"only an upright pressure leaf blocks transit");
            if(open && !exterior) yield return WalkWhileLowering(ramp);
            if(open && exterior)
            {
                float progress=ramp.Progress;
                yield return Tap(Key.E);
                yield return new WaitForSeconds(.2f);
                Require(!game.RampRequested && ramp.Moving && ramp.Progress<progress && game.DoorOpen,
                    "exterior control reverses a moving ramp without sealing prematurely");
                yield return Tap(Key.E);
            }
            for(int i=0;i<160 && ramp.Moving;i++) yield return null;
            Require(!ramp.Moving && !ramp.Interlock.enabled && ramp.Safe==!open && game.DoorOpen==open &&
                ramp.Aperture==(open?1:0) && game.HatchAperture==0 && game.seal.enabled,
                "stern "+(open?"open":"sealed")+" with side hatch closed");
            if(open)
            {
                yield return new WaitForSeconds(1.6f);
                Require(game.OnSuit && game.Atmosphere.Exposed(ShipAir.Room.Cargo) &&
                    game.Atmosphere.Oxygen(ShipAir.Room.Cargo)<1 && Mathf.Abs(game.damage.PressureDelta)<1,
                    "open stern exposes the loading deck and uses suit oxygen");
                if(game.Bay.CargoDoor.Aperture==0)
                    Require(!game.Atmosphere.Exposed(ShipAir.Room.Cabin) &&
                        !game.Atmosphere.Exposed(ShipAir.Room.Engineering) &&
                        game.Atmosphere.Pressure(ShipAir.Room.Cabin)>100 &&
                        game.Atmosphere.Pressure(ShipAir.Room.Engineering)>100,
                        "closed cargo gate preserves air in engineering and accommodation");
            }
            else if(!exterior)
            {
                for(int i=0;i<400 && (game.OnSuit || game.CabinOxygen<80);i++) yield return null;
                Require(!game.OnSuit && game.CabinOxygen>=80,"sealed bay restores breathable cabin air");
            }
        }

        static IEnumerator DescendStern(bool inspect)
        {
            var ramp=(CargoRamp)game.CargoRamp;
            yield return Walk(Lane,-16.6f);
            var toe=ramp.Tip;
            if(inspect)
            {
                yield return Aim(toe+Vector3.up*.55f);
                Capture("ramp-down");
                CheckSternWeather();
            }
            yield return Walk(Lane,-20.2f);
            Require(game.Feet.Grounded && game.Outside && game.Recovery==0,"boots supported on stern ramp");
            yield return Walk(0,toe.z-1);
            Require(game.Feet.Grounded && game.Outside && game.Recovery==0,"leave stern on dry ground");
            if(inspect)
            {
                yield return Aim(new Vector3(0,1,-17.6f));
                Capture("ramp-exterior");
                yield return Walk(2.9f,toe.z-1);
                yield return CycleRamp(false,true);
                yield return Aim(new Vector3(.75f,.55f,-17.6f));
                Capture("stern-closed");
                yield return CycleRamp(true,true);
                yield return Walk(2.9f,ramp.Tip.z-1);
            }
        }

        static IEnumerator ClimbStern(bool photograph)
        {
            var toe=game.CargoRamp.Tip;
            yield return Walk(0,toe.z-1);
            if(photograph)
            {
                yield return Aim(new Vector3(0,1,-17.6f));
                Capture("ramp");
            }
            yield return Walk(Lane,-20.2f);
            Require(game.Feet.Grounded && game.Outside && game.Recovery==0,"walk up the deployed ramp");
            yield return Walk(Lane,-16.6f);
            Require(game.Feet.Grounded && !game.Outside && game.Recovery==0,"walk aboard through the stern");
        }

        static IEnumerator Lift()
        {
            yield return Tap(Key.I);
            Input(default,Key.Space);
            yield return new WaitForSeconds(DriveResponse.StartSeconds+1.5f);
            Input();
            Require(game.DriveReady && game.Hovering && game.Local.Clearance>1,"powered liftoff");
        }

        static IEnumerator CheckLaunchInterlock()
        {
            bool stern=Fleet.Active==ShipType.Sounder;
            bool Open() => game.DoorOpen && !game.DoorsLocked && (stern ?
                game.CargoRamp.Open && !game.SideHatchOpen : game.HatchAperture==1 && !game.RampUnsealed);
            string door=stern?"stern ramp":"side hatch";
            Require(Open() && game.FreightLanded && game.OnSuit,
                $"leaving the {door} open switches the pilot to suit oxygen");
            if(OceanWorld.World is 0 or 2)
            {
                FoulAir.Set(game,false);
                // The pickup apron can be high enough that even clear air needs a suit.
                yield return null;
                yield return null;
                var gas=WorldAtmosphere.Sample(OceanWorld.World,game.Altitude,game.weather.Airflow.PressureSeverity);
                if(!OutsideAir.Breathable(100*gas.OxygenKPa/OutsideAir.SeaLevel,gas.PressureKPa,false))
                {
                    Require(Open() && game.OnSuit && game.Atmosphere.Exposed(game.AirRoom) && !game.HullAir.Good,
                        $"thin air at {game.Altitude:F0} m keeps the pilot on suit oxygen");
                }
                else
                {
                    // Through the hold and engineering to the helm it takes a while.
                    for(int i=0;i<400 && (game.OnSuit || game.CabinOxygen<78);i++) yield return null;
                    float bottle=game.SuitSeconds;
                    Require(Open() && !game.OnSuit && game.Atmosphere.Exposed(game.AirRoom) && game.CabinOxygen is >=75 and <97,
                        $"in clean air the open {door} leaves {game.CabinOxygen:F0} percent to breathe");
                    yield return new WaitForSeconds(2);
                    Require(game.SuitSeconds>bottle || game.SuitSeconds>=600,"and the suit fills instead of emptying");
                }
                FoulAir.Set(game,true);
                yield return new WaitForSeconds(1);
                Require(game.OnSuit,"foul air puts the pilot back on the suit");
            }
            yield return Lift();
            if(stern)
            {
                Require(!game.RampRequested && !game.CargoRamp.Open && !game.DoorsLocked,"an open stern ramp closes by itself during the climb");
                for(int i=0;i<160 && !game.CargoRamp.Safe;i++) yield return null;
                Require(game.CargoRamp.Safe && game.ToggleCargoRamp(),"and opens again in flight on request");
                for(int i=0;i<160 && !game.CargoRamp.Open;i++) yield return null;
                for(int i=0;i<400 && !(game.OnSuit && game.CabinOxygen<75);i++) yield return null;
            }
            Require(Open(),$"in the air with open {door}");
            yield return Tap(Key.H);
            Require(game.Holding && Open() && game.OnSuit && game.Atmosphere.Exposed(ShipAir.Room.Cabin) &&
                game.CabinOxygen<75,"open path from the helm to the exterior is venting cabin air");
            yield return Tap(Key.V);
            Capture("open-launch");
            yield return Tap(Key.V);
            yield return Tap(Key.J);
            Require(!game.Route.Active && !game.Route.Assisting && game.Message=="CLIMB ABOVE ATMOSPHERE",
                "in the air it is the air that keeps a warp back, not the open "+door);
            Require(game.SealDoors() && game.DoorsLocked,"helm accepts a lock and seal command");
            yield return new WaitForSeconds(.35f);
            Require(game.DoorOpen && game.OnSuit && game.Atmosphere.Exposed(ShipAir.Room.Cabin) &&
                (stern ? game.CargoRamp.Moving : game.HatchAperture is >0 and <1),
                "seal command leaves crew on suit air while doors move");
            for(int i=0;i<160 && game.DoorOpen;i++) yield return null;
            Require(game.DoorsLocked && !game.DoorOpen && game.seal.enabled && game.HatchAperture==0 &&
                (!stern || game.CargoRamp.Safe && !game.RampRequested && game.Bay.CargoDoor.Aperture==0),
                "all openings closed and locked in flight");
            if(stern)
            {
                game.UnlockDoors();
                Require(game.ToggleCargoRamp() && game.RampRequested,"redeploy the stern while airborne");
                for(int i=0;i<160 && !game.CargoRamp.Open;i++) yield return null;
                Require(game.CargoRamp.Open && game.CargoRamp.SlopeDegrees==0 && game.Hovering,
                    "airborne slides stay level without a ground contact");
                Require(game.SealDoors(),"captain can close a clear airborne ramp");
                for(int i=0;i<160 && !game.CargoRamp.Safe;i++) yield return null;
                Require(game.CargoRamp.Safe && game.DoorsLocked,"seal completed while hovering");
            }
            for(int i=0;i<400 && (game.OnSuit || game.CabinOxygen<80);i++) yield return null;
            Require(!game.OnSuit && game.CabinOxygen>=80 && game.DoorsLocked && game.Hovering,
                "air returns after the physical seal engages");
            yield return Tap(Key.H);
        }

        static IEnumerator CheckRampClearance()
        {
            // The switch is physically reachable from the threshold. Attempt
            // closure with the player's actual collision capsule in the sweep.
            yield return Walk(1,-17.35f);
            yield return Aim(CargoRamp.InsideButton);
            var eye=game.eyes.transform;
            var ramp=(CargoRamp)game.CargoRamp;
            Require(ramp.Blocked(game.transform.position) && ramp.Aim(new Ray(eye.position,eye.forward)) &&
                game.Prompt.Contains("Stand clear"),
                "player occupies ramp sweep within reach of control");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.5f);
            Require(ramp.Open && game.RampRequested && game.DoorOpen,"occupied ramp does not close on the pilot");
            yield return Walk(1,-16.6f);
        }
    }
}
