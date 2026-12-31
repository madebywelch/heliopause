using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Open doors with the keys a pilot has, on either ship: in the hover, stepping
    // out, in orbit, into a warp and during it. HELIOPAUSE_FREIGHT_TEST=doors
    public static partial class FreightChecks
    {
        static object Read(object from,string name) => from.GetType().GetProperty(name,Inner)?.GetValue(from) ?? from.GetType().GetField(name,Inner)?.GetValue(from);
        static string Falling => Read(Read(game,"Fall"),"State").ToString();
        static string Tied => Read(Read(Read(game,"Walk"),"Line"),"On").ToString();

        static IEnumerator Until(Func<bool> done,float seconds,string what,params Key[] held)
        {
            for(float t=0;t<seconds && !done();t+=Time.deltaTime) { Input(default,held); yield return null; }
            Input();
            yield return null;
            Require(done(),what+(done()?"":$", {game.Message}, \"{game.Prompt}\", feet {game.transform.position:F1}"));
        }

        static IEnumerator OpenDoorFlight(bool dray)
        {
            string door=dray?"stern":"hatch";
            bool Open() => dray ? game.CargoRamp.Open : game.HatchAperture>.99f;
            yield return OpenLanding(dray);
            yield return Until(()=>game.Hovering && game.Local.Clearance>7,20,"a low hover",Key.Space);
            yield return Tap(Key.H);
            yield return new WaitForSeconds(3);
            var from=game.Local.Position;

            // In the hover, by hand or from the helm. The hold only loses a little pressure.
            if(dray)
            {
                yield return Tap(Key.G);
                yield return Until(Open,25,"G opens the stern in the hover");
                yield return LeaveHelm();
                yield return EnterHold();
                yield return Walk(.45f,-7);
            }
            else
            {
                yield return LeaveHelm();
                yield return Walk(.2f,-4.1f);
                yield return Walk(1.45f,-4.1f);
                yield return Aim(game.steps.HatchBounds.center);
                Require(game.Prompt.Contains("Open the side door"),"the hatch offers itself in flight, "+game.Prompt);
                yield return OpenDoor(()=>game.HatchRequested);
                yield return Until(Open,25,"E opens the hatch in the hover, steps first");
            }
            Require((game.Local.Position-from).magnitude<8 && game.Holding,$"the ship holds its place meanwhile, {(game.Local.Position-from).magnitude:F1} m");
            Capture("doors-hover");

            // Off the end of the treads.
            yield return Turned(dray?Vector3.back:Vector3.right);
            yield return Until(()=>Falling!="Aboard",14,"walking on leads off the edge",Key.W);
            yield return Until(()=>Falling=="Afoot",8,"and ends on two feet on the ground below");
            Capture("doors-afoot");
            var stood=game.Rotation*game.transform.position+game.Local.Position;
            yield return Until(()=>(game.Rotation*game.transform.position+game.Local.Position-stood).magnitude>2.5f,6,"where they can walk",Key.W);
            yield return Turned(dray?Vector3.back:Vector3.right);
            if(game.Prompt.Contains("Call the ship"))
            {
                yield return Until(()=>!game.Outside,4,"hold E for pickup",Key.E);
                yield return Until(()=>game.Recovery==0,4,"back on the deck");
            }
            else
            {
                Require(game.Prompt.Contains("Climb aboard"),"with a way back, "+game.Prompt);
                yield return Tap(Key.E);
            }
            Require(!game.Outside && Falling=="Aboard" && !game.Lost,"E takes it");

            if(!dray)
            {
                yield return new WaitForSeconds(4);
                Require(Open(),"the hatch stays open for whoever comes back");
                yield return Walk(0,2.5f);
            }

            // Space, with the same doors still open.
            if(dray) Stand(game.Hull.Deck.HelmExit);
            yield return TakeHelm();
            Require(game.DoorOpen,$"the {door} is still open");
            yield return ReachOrbit(1);
            Require(game.InOrbit && game.DoorOpen,"and stays open into orbit");
            Require(game.Route.Select(1),"another world");
            yield return null;
            float air=game.Atmosphere.Pressure(dray?ShipAir.Room.Cargo:ShipAir.Room.Cabin);
            yield return Tap(Key.J);
            Require((game.Route.Assisting || game.Route.Active) && game.Message==(dray?"STERN OPEN":"DOOR OPEN"),$"J says it once and goes to work, {game.Message}, {air:F0} kPa behind it");
            yield return Until(()=>game.Route.Active,12,"the warp starts with the "+door+" open");
            Require(game.Seat==Expedition.Station.Helm && !game.Lost,"whoever sits stays in the chair");
            Require(game.Atmosphere.Pressure(ShipAir.Room.Engineering)>90 && game.Atmosphere.Exposed(dray?ShipAir.Room.Cargo:ShipAir.Room.Cabin),"inner doors keep the rest");
            yield return new WaitForSeconds(2);
            Require(game.Route.Active && Open(),"still under way with the "+door+" open");

            // And one that is opened under way.
            if(dray)
            {
                yield return Tap(Key.G);
                yield return LeaveHelm();
                yield return ToLock();
                yield return Walk(-1.3f,6.5f);
                yield return Until(()=>game.CargoRamp.Safe,14,"G has shut the stern in warp");
                yield return Aim(Panel("Crew door",1));
                Require(game.Prompt.Contains("Everything loose goes out"),"in warp the hatch says what it costs, "+game.Prompt);
                yield return Tap(Key.E);
                yield return Until(()=>game.HatchAperture>.99f && game.Route.Active,25,"and opens");
                yield return Until(()=>Tied=="Hatch",8,"the field drags the pilot to the sill and the line holds");
                yield return new WaitForSeconds(3);
                Require(!game.Outside && game.Recovery==0,$"they stay on it, {game.transform.position:F1}");
                Capture("doors-warp-hatch");
            }
            else
            {
                yield return LeaveHelm();
                yield return Walk(0,2.5f);
            }
            yield return TakeHelm();
            if(game.Route.Active) yield return Tap(Key.J);
            yield return Until(()=>!game.Route.Active && game.InOrbit,30,"out of warp");
            Require(game.SealDoors(),"the helm shuts everything");
            yield return Until(()=>!game.DoorOpen,20,"shut");
            yield return Until(()=>!game.OnSuit && game.CabinOxygen>80,90,"and the ship fills with air again");
        }

        static float Above(Vector3 deck)
        {
            var off=game.Rotation*deck;
            return OceanWorld.TryGround(game.Latitude*OceanWorld.Radius+off.x,game.SurfaceAngle*OceanWorld.Radius+off.z,out float floor) ?
                game.Local.Position.y+off.y-floor : float.PositiveInfinity;
        }

        // Up with a door open and down again where the ground lies differently. The way
        // out has to reach it there as well.
        static IEnumerator OpenLanding(bool dray)
        {
            if(!dray)
            {
                yield return Walk(0,KestrelWalk.Entrance);
                yield return Walk(1.35f,KestrelWalk.Entrance);
                yield return Hatch();
                yield return Walk(0,KestrelWalk.Entrance);
                yield return Until(()=>game.steps.Deployment==1,8,"the ladder is down before takeoff");
            }
            var foot=dray?game.CargoRamp.Tip:game.steps.RampTip;
            float before=Above(foot);
            yield return TakeHelm();
            yield return Tap(Key.I);
            yield return Until(()=>game.DriveReady && !game.Starting,30,"engines run");
            yield return Until(()=>game.Hovering && game.Local.Clearance>5,20,"off the ground",Key.Space);
            // Level, as the ramp is in flight, or on the steps of the last landing.
            if(dray)
            {
                yield return Tap(Key.G);
                yield return Until(()=>game.CargoRamp.Open,25,"the stern opens in the air");
            }
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            float feet=LandingGear.Feet[0].y;
            bool found=false;
            for(int i=0;i<90000 && !found;i++)
            {
                double x=Math.Floor(east)+(i%300-150)*8, z=Math.Floor(north)+(i/300-150)*8;
                if(!OceanWorld.TryLand(x,z,out float deck,out var up) || up.y<.985f || deck<4) continue;
                var pose=Quaternion.FromToRotation(Vector3.up,up);
                // How far a point of the deck would be from the ground there.
                float Off(Vector3 p)
                {
                    var off=pose*p;
                    return OceanWorld.TryGround(x+off.x,z+off.z,out float floor) ? deck+off.y-floor : float.PositiveInfinity;
                }
                bool firm=true;
                foreach(var pad in LandingGear.Feet) firm&=Mathf.Abs(Off(new Vector3(pad.x,feet,pad.z)))<.12f;
                if(!firm) continue;
                if(dray)
                {
                    // Check the ground across the stern toe too. It reaches well beyond the gear.
                    var toe=game.CargoRamp.Tip;
                    for(int side=-1;side<=1;side++)
                        firm&=Mathf.Abs(Off(new Vector3(side*game.CargoRamp.Foot.y,feet,toe.z)))<.06f;
                    if(!firm) continue;
                }
                // The original ladder tip must miss the new ground by more than the contact tolerance.
                else if(Mathf.Abs(Off(foot)-before) is <=.12f or >1) continue;
                (east,north,found)=(x,z,true);
            }
            Require(found,"other ground to land on");
            // The approach begins above the air, with the gear up.
            typeof(Expedition).GetProperty("GearDown").SetValue(game,false);
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,true);
            yield return Land(east,north);
            Require(game.DoorOpen,"she lands with the door open");
            yield return new WaitForSeconds(12);
            if(dray)
            {
                float gap=Above(game.CargoRamp.Tip);
                Require(Mathf.Abs(gap)<.12f,$"the ramp reaches the new ground, {gap:F2} m above it");
            }
            else
            {
                // The lowest rung hangs clear. A boot must reach the ground from it.
                var rungs=game.steps.Rungs();
                Require(game.steps.LadderReady && game.steps.Deployment==1 && rungs.Grounded,
                    $"the ladder reaches the landing surface, tip {game.steps.RampTip.y-rungs.Ground:F2} m above it");
            }
            Capture("doors-landed-open");
            Require(game.SealDoors(),"the helm shuts it");
            yield return Until(()=>!game.DoorOpen && !game.OnSuit,60,"shut, and air again");
            game.UnlockDoors();
        }

        static IEnumerator Turned(Vector3 way)
        {
            for(int i=0;i<3;i++) { Input(Turn(way)); yield return null; }
            Input();
        }
    }
}
