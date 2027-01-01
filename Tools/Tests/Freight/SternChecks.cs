using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        static Vector3 Panel(string door,int side) => game.Model.Rig.Plan.Door(door).panels[side].position;

        static IEnumerator UsePanel(Vector3 target,string prompt)
        {
            yield return Aim(target);
            Require(game.Prompt.Contains(prompt),prompt+" in reach");
            yield return Tap(Key.E);
        }

        static IEnumerator ToLock()
        {
            yield return Walk(.065f,8.95f);
            if(!game.Bay.Door.Open)
            {
                yield return UsePanel(Panel("Cell door",1),"Open engineering door");
                yield return Until(()=>game.Bay.Door.Aperture==1,3,"the engineering door opens");
            }
            yield return Walk(.06f,6.6f);
        }

        static IEnumerator CargoGate(bool open)
        {
            yield return UsePanel(Panel("Hold door",0),open?"Open cargo bulkhead":"Close cargo bulkhead");
            yield return Until(()=>game.Bay.CargoDoor.Aperture==(open?1:0),3,"cargo bulkhead reaches its stop");
        }

        static IEnumerator EnterHold(bool inspect=false)
        {
            yield return ToLock();
            yield return Walk(0,5.6f);
            if(!game.Bay.CargoDoor.Open)
            {
                yield return UsePanel(new(0,1.2f,4.6f),"Open cargo bulkhead");
                yield return Until(()=>game.Bay.CargoDoor.Aperture==1,3,"the hold opens");
            }
            yield return Walk(.1f,3.6f);
            Require(game.AirRoom==ShipAir.Room.Cargo,"enter the hold on foot");
            if(inspect)
            {
                var door=game.Bay.CargoDoor;
                yield return UsePanel(Panel("Hold door",0),"Close cargo bulkhead");
                yield return Until(()=>!door.Open && door.Aperture is >0 and <1,2,"gate closing");
                var probe=new GameObject("Cargo threshold obstruction");
                try
                {
                    probe.transform.position=game.Model.Rig.Plan.Door("Hold door").center;
                    probe.AddComponent<BoxCollider>().size=Vector3.one*.18f;
                    Physics.SyncTransforms();
                    yield return Until(()=>door.Open && door.Aperture==1,2,"obstruction reverses closing cargo leaves");
                    yield return Tap(Key.E);
                    yield return new WaitForSeconds(.5f);
                    Require(door.Open,"cannot close over a solid in the threshold");
                }
                finally { Object.DestroyImmediate(probe); }
            }
            yield return CargoGate(false);
        }

        static IEnumerator LowerRamp()
        {
            yield return Walk(1.2f,-7.15f);
            yield return Aim(Panel("Ramp",2));
            Require(game.Prompt.Contains("Lower stern ramp"),"ramp switch in reach");
            yield return OpenDoor(()=>game.RampRequested);
            yield return Until(()=>game.CargoRamp.Open,20,"ramp down");
            yield return Walk(1,-8.3f);
            yield return Aim(Panel("Ramp",2));
            Require(game.RampBlocked && game.Prompt.Contains("Stand clear"),"pilot stands in the sweep");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.5f);
            Require(game.CargoRamp.Open && game.RampRequested,"occupied ramp stays open");
            yield return Walk(.45f,-6.6f);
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
            bool stern=Fleet.Active==ShipType.Dray;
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
                if(!OutsideAir.Ambient(OceanWorld.World,100*gas.OxygenKPa/OutsideAir.SeaLevel,gas.PressureKPa,false))
                {
                    Require(Open() && game.OnSuit && game.Atmosphere.Exposed(game.AirRoom) && !game.HullAir.Good,
                        $"thin air at {game.Altitude:F0} m keeps the pilot on suit oxygen");
                }
                else
                {
                    // Through the hold and engineering to the helm it takes a while.
                    for(int i=0;i<400 && (game.OnSuit || game.CabinOxygen<OutsideAir.Ample);i++) yield return null;
                    float bottle=game.SuitSeconds;
                    Require(Open() && !game.OnSuit && game.Atmosphere.Exposed(game.AirRoom) && game.CabinOxygen is >=OutsideAir.Least and <97,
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
                Require(game.RampRequested && game.CargoRamp.Open && !game.DoorsLocked,"an open stern ramp stays open during the climb");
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
            Require(!game.Route.Active && !game.Route.Assisting && game.FlightRefusal=="CLIMB ABOVE ATMOSPHERE",
                "in the air it is the air that keeps a warp back, not the open "+door);
            Require(game.SealDoors() && game.DoorsLocked,"helm accepts a lock and seal command");
            yield return new WaitForSeconds(.35f);
            Require(game.DoorOpen && game.OnSuit && game.Atmosphere.Exposed(ShipAir.Room.Cabin) &&
                (stern ? game.CargoRamp.Moving : game.HatchAperture is >0 and <1),
                "seal command leaves crew on suit air while doors move");
            for(int i=0;i<600 && game.DoorOpen;i++) yield return null;
            Require(game.DoorsLocked && !game.DoorOpen && game.seal.enabled && game.HatchAperture==0 &&
                (!stern || game.CargoRamp.Safe && !game.RampRequested && game.Bay.CargoDoor.Aperture==0),
                "all openings closed and locked in flight");
            if(stern)
            {
                game.UnlockDoors();
                Require(game.ToggleCargoRamp() && game.RampRequested,"redeploy the stern while airborne");
                for(int i=0;i<600 && !game.CargoRamp.Open;i++) yield return null;
                Require(game.CargoRamp.Open && Mathf.Abs(game.CargoRamp.SlopeDegrees-game.Model.Rig.Plan.ramp.slope)<1.2f && game.Hovering,
                    "airborne ramp holds its planned slope without a ground contact");
                Require(game.SealDoors(),"captain can close a clear airborne ramp");
                for(int i=0;i<600 && !game.CargoRamp.Safe;i++) yield return null;
                Require(game.CargoRamp.Safe && game.DoorsLocked,"seal completed while hovering");
            }
            for(int i=0;i<400 && (game.OnSuit || game.CabinOxygen<80);i++) yield return null;
            Require(!game.OnSuit && game.CabinOxygen>=80 && game.DoorsLocked && game.Hovering,
                "air returns after the physical seal engages");
            yield return Tap(Key.H);
        }
    }
}
