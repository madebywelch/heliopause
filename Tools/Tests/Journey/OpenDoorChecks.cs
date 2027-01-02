using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Rail=Heliopause.Lifeline.Rail;
using Room=Heliopause.ShipAir.Room;
using Phase=Heliopause.Spacewalk.Phase;

namespace Heliopause
{
    // A door never says no. What happens next, on both ships: in warp, in the
    // air at speed, over water, with cargo loose behind it and with nobody aboard.
    public static partial class JourneyPlayChecks
    {
        // Hear all of it before giving up.
        static readonly List<string> wrong=new();
        static void Expect(bool ok,string scenario)
        {
            if(ok) Debug.Log("PASS "+scenario);
            else { wrong.Add(scenario); Debug.Log("FAILED "+scenario); }
        }
        static void Part(Action check)
        {
            try { check(); }
            catch(Exception error) { wrong.Add(error.ToString()); }
        }

        static object Call(Expedition game,string name,params object[] with) => typeof(Expedition).GetMethod(name,Hidden).Invoke(game,with);
        static T Private<T>(Expedition game,string name) => (T)typeof(Expedition).GetField(name,Hidden).GetValue(game);
        static string Said(Expedition game) => Private<string>(game,"notice") ?? "";

        // The caution row of the ship's own panels.
        static string Row(Expedition game) => game.HoldCaution ?? "";

        static void ReturnToShip(Expedition game)
        {
            if(game.Fall.AtDoor(out var step)) game.Alight(step,game.Heading,game.Gaze);
            else Call(game,"Call",true,2f);
        }

        static void Doors(Expedition game,bool hatch,bool stern)
        {
            Field(game,"open",hatch);
            Field(game,"slide",hatch?1f:0f);
            Field(game,"spaceSteps",hatch);
            Field(game,"venting",0);
            Unfold(game,hatch?1:0);
            if(!game.steps.Laddered) typeof(BoardingSteps).GetMethod("LateUpdate",Hidden).Invoke(game.steps,null);
            game.steps.Settle(game.steps.Deployment,false,game.steps.Incline,game.steps.Reach);
            Call(game,"MoveHatch");
            if(game.CargoRamp!=null)
            {
                Set(game,"RampRequested",stern);
                game.CargoRamp.Pose(stern?1:0,0);
            }
            Physics.SyncTransforms();
        }

        // Half an hour of flight passes here in one update of the editor. What the sea and
        // the water on deck draw in every step would pile up until the chip has no room.
        static int steps;
        static RenderTexture drain;
        static void Drain()
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if(!drain) (drain=new RenderTexture(1,1,0)).Create();
            GL.Flush();
            UnityEngine.Rendering.AsyncGPUReadback.Request(drain).WaitForCompletion();
        }

        // What Expedition does with a pilot on foot and no keys, in the same order.
        static int lived;
        static void Live(Expedition game,float seconds,Vector3 walk=default,bool crouch=false,Func<bool> until=null,bool rise=false,bool fast=false)
        {
            for(float t=0;t<seconds && until?.Invoke()!=true;t+=Tick)
            {
                if(game.Walk.Floating) game.Walk.Rest();
                else if(game.Seat==Expedition.Station.Walking && !game.Fall.Loose)
                {
                    game.transform.rotation=game.Feet.Facing(game.Heading);
                    game.Feet.Walk(walk,fast,false,crouch,Tick,true,rise);
                    game.Walk.Depart(false);
                    game.Fall.Depart();
                }
                Call(game,"Simulate",null,Tick,false);
                Physics.SyncTransforms();
                if(++steps%30==0) Drain();
            }
        }

        static void Fly(Expedition game,double east,double north,float height,Vector3 speed)
        {
            Set(game,"InOrbit",false);
            game.StopTurn(Quaternion.identity);
            game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,height,speed);
            Set(game,"Holding",false);
            Set(game,"GearDown",false);
            typeof(Expedition).GetProperty("EngineOn").SetValue(game,true);
            Set(game,"EngineSpool",1f);
            Physics.SyncTransforms();
            game.weather.Simulate(game,Tick);
            Physics.SyncTransforms();
        }

        static void Orbiting(Expedition game)
        {
            Set(game,"InOrbit",true);
            game.StopTurn(Quaternion.identity);
            Set(game,"Path",new Orbit(.4,.2,0));
        }

        // Only the state of a crossing. The flight itself is played in the freight run.
        static void Crossing(Expedition game,bool on)
        {
            typeof(Transfer).GetField("arrival",Hidden).SetValue(game.Route,on?new Orbit(.1,.1,1):null);
            typeof(Transfer).GetProperty("Active",Hidden).SetValue(game.Route,on);
        }

        static void Ashore(Expedition game,Vector3 feet)
        {
            game.Walk.Release();
            game.Fall.End();
            Set(game,"Recovery",0f);
            Field(game,"suitSeconds",600d);
            Put(game,feet);
            game.Face(0);
            game.Feet.Reset();
        }

        // The save this moment would leave. A ship that was never started has no port of
        // its own, so it borrows the one of the journey on the disk.
        static JourneyRecord Kept(Expedition game)
        {
            var saved=Journey.Portrait(game);
            if(!saved.Port.Valid && new JourneyStore(DirectoryPath).Latest is JourneyRecord last)
                (saved.Seed,saved.Port)=(last.Seed,last.Port);
            string root=Path.Combine(DirectoryPath,"Doors");
            var store=new JourneyStore(root);
            if(!store.Write(saved)) throw new InvalidOperationException("Door save failed: "+store.Problem);
            var opened=new JourneyStore(root);
            if(opened.Recovered || opened.Latest==null)
                throw new InvalidOperationException("Door save did not reopen: "+opened.Problem);
            return opened.Latest;
        }

        static Vector3 AtHatch => Fleet.Active.Side.Landing;
        static Vector3 InHold => Fleet.Active.Aft.Landing+Vector3.forward*1.5f;

        static void CheckRoofWindow(Expedition game)
        {
            var window=game.Skylight;
            var home=game.transform.position;
            var wall=new GameObject("Window obstruction").AddComponent<BoxCollider>();
            try
            {
                Put(game,window.Below);
                window.Settle(false);
                var eye=window.Below+Vector3.up*1.6f;
                var centre=window.Middle;
                bool Aim(Vector3 from,Vector3 to) => (bool)Call(game,"AimRoof",new Ray(from,to-from));
                wall.size=Vector3.one*.2f;
                wall.transform.position=Vector3.Lerp(eye,centre,.6f);
                Physics.SyncTransforms();
                Expect(!Aim(eye,centre),"cannot reach through a wall to open the pane");
                wall.enabled=false;
                Expect(!Aim(centre+Vector3.down*2.3f,centre),"closed glass beyond reach");
                foreach(float x in new[]{-.28f,0,.28f})
                    Expect(Aim(eye,centre+Vector3.right*x) && game.Prompt.Contains("Open roof window"),$"open from beside the bunk at {x} m");
                Call(game,"UseRoof");
                window.Tick(4);
                Physics.SyncTransforms();
                Expect(window.Aperture==1 && Aim(eye,centre+Vector3.forward*.49f) && game.Prompt.Contains("Close roof window"),"close at the rim");
                foreach(bool above in new[]{false,true})
                {
                    game.Feet.TakeWindow(above);
                    Aim(eye,centre);
                    string line=Instruments.AimText(game.Prompt,null,false,false);
                    string direction=above ? "Climb down" : "Climb up";
                    Expect(line==(above?"S":"W")+"   "+direction,"one climb direction on the frame: "+line);
                    Expect(!game.MoveRoof(false),"hands on the rim block closing");
                    Call(game,"UseRoof");
                    Expect(!game.Feet.AtWindow,"use again lets go");
                }
            }
            finally
            {
                wall.enabled=false;
                UnityEngine.Object.Destroy(wall.gameObject);
                if(game.Feet.AtWindow) game.Feet.DropWindow();
                window.Settle(false);
                Put(game,home);
            }
        }

        static void CheckOpenDoors(Expedition game)
        {
            var home=game.transform.position;
            var pose=game.Rotation;
            var site=(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius);
            double lat=game.Latitude, lon=game.SurfaceAngle;
            float deck=game.Local.Position.y;
            var parked=game.Local;
            var path=game.Path;
            var cases=game.Manifest.Snapshot();
            int credits=game.Manifest.Credits;
            var cells=game.Cells.Ledger.Snapshot();
            Set(game,"Local",new ProximityFlight());
            bool hasRamp=game.CargoRamp!=null;
            try
            {
                Part(()=>CheckNoRefusal(game,hasRamp));
                Part(()=>CheckWarpAt(game,Rail.Hatch));
                if(hasRamp) Part(()=>CheckWarpAt(game,Rail.Stern));
                if(hasRamp) Part(()=>CheckWarpHold(game));
                Part(()=>CheckSentOn(game));
                Part(()=>CheckWind(game,site,hasRamp));
                Part(()=>CheckStepOut(game,site));
                Part(()=>CheckSea(game,hasRamp));
                if(hasRamp) Part(()=>CheckTipped(game,site));
                Part(()=>CheckBent(game,site,hasRamp));
                CheckDoorAbuse(game,site,hasRamp);
            }
            finally
            {
                Crossing(game,false);
                Set(game,"InOrbit",false);
                Set(game,"Local",parked);
                game.StopTurn(pose);
                Set(game,"Path",path);
                typeof(Expedition).GetProperty("EngineOn").SetValue(game,false);
                Set(game,"EngineSpool",0f);
                foreach(var name in new[]{"Cruising","Holding","Leveling"}) Set(game,name,false);
                Set(game,"GearDown",true);
                Ashore(game,home);
                Doors(game,false,false);
                Set(game,"Seat",Expedition.Station.Walking);
                game.damage.Service();
                game.Atmosphere.Reset((float)ShipAir.Standard,100);
                game.Manifest.Restore(cases,credits);
                game.Cells.Ledger.Restore(cells);
                foreach(var vehicle in game.Vehicles) vehicle.Return();
                game.RefreshAir();
                game.weather.Simulate(game,Tick);
                // The suit forgets the storm it has been out in.
                for(int i=0;i<900;i++) game.Exposure.Tick(game,Tick);
                Physics.SyncTransforms();
            }
            Expect(!game.DoorOpen && Mathf.Approximately(game.Mass.DragScale,Shut(game)),"shut again, nothing of it is left");
            Require(wrong.Count==0,"open doors, "+(wrong.Count==0?"every case":string.Join("\n",wrong)));
        }

        static float Shut(Expedition game)
        {
            var mass=game.Mass;
            return ShipType.Kestrel.ParkedKg/mass.Kilograms*game.Hull.Drag;
        }

        // Every place and state in which 0055 or an earlier build still said no.
        static void CheckNoRefusal(Expedition game,bool hasRamp)
        {
            void Opens(string where)
            {
                foreach(var room in hasRamp?new[]{game.Hull.Air.Entry,Room.Cargo}:new[]{game.Hull.Air.Entry})
                {
                    Doors(game,false,false);
                    Ashore(game,room==game.Hull.Air.Entry?AtHatch:new Vector3(1.6f,.05f,-7.6f));
                    string offer=game.SpacePrompt(room);
                    void Press()
                    {
                        if(room==game.Hull.Air.Entry) Call(game,"ToggleHatch",false);
                        else game.ToggleCargoRamp();
                    }
                    Press();
                    if(game.Airspeed>=Expedition.Brisk)
                    {
                        Expect(!game.Venting && game.SpacePrompt(room).StartsWith("E   Open it anyway"),"fast air warns before opening");
                        Press();
                    }
                    float clock=0;
                    while(clock<16 && !(room==game.Hull.Air.Entry?game.HatchRequested:game.RampRequested))
                    {
                        Unfold(game,1);
                        Call(game,"TickSpaceDoor",Tick);
                        Call(game,"SimulateAir",Tick);
                        clock+=Tick;
                    }
                    bool opened=room==game.Hull.Air.Entry?game.HatchRequested:game.RampRequested;
                    Expect(opened && offer.StartsWith("E   Open the "),$"{where} the {(room==game.Hull.Air.Entry?"hatch":"stern")} opens in {clock:F1} s, \"{offer}\"");
                    game.Atmosphere.Reset((float)ShipAir.Standard,100);
                }
                Doors(game,false,false);
            }
            Orbiting(game);
            Opens("in orbit");
            var falling=new Orbit(.4,.2,0);
            falling.Thrust(new Vector3(0,-3000,0));
            Set(game,"Path",falling);
            Expect(game.UntilAir<Expedition.Fetched,"about to meet the air");
            Opens($"{game.UntilAir:F0} s above the air");
            Orbiting(game);
            Ashore(game,AtHatch);
            Field(game,"suitSeconds",90d);
            Expect(game.SpacePrompt(game.Hull.Air.Entry).Contains("suit air") && game.OpenToSpace() && game.Venting,"with 90 s in the suit it warns and opens, "+game.SpacePrompt(game.Hull.Air.Entry));
            Crossing(game,true);
            Opens("in warp");
            Crossing(game,false);
            Fly(game,game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,900,Vector3.zero);
            Opens("hovering at 900 m");
            Fly(game,game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,9000,new Vector3(0,0,150));
            Opens("at 9 km and 150 m/s");
            var water=Sea();
            Fly(game,water.east,water.north,.5f,Vector3.zero);
            typeof(ProximityFlight).GetProperty("Active").SetValue(game.Local,false);
            typeof(ProximityFlight).GetProperty("Offshore").SetValue(game.Local,true);
            Expect(game.Afloat && game.Aloft,"afloat");
            Opens("afloat");

            // Open doors stay open on the way down into the air. Only the last one in
            // from a line, or the end of somebody's air, still shuts them.
            Orbiting(game);
            Set(game,"Path",falling);
            Doors(game,true,hasRamp);
            Ashore(game,new Vector3(0,.05f,3));
            for(int i=0;i<120;i++) Call(game,"TickSpaceDoor",Tick);
            Expect(game.HatchRequested && (!hasRamp || game.RampRequested),"falling into the air, doors that are open stay open");
            Doors(game,false,false);
        }

        static (double east,double north) Sea()
        {
            for(int i=0;i<4000;i++)
            {
                double x=(i%64-32)*900,z=(i/64-32)*900;
                bool wet=true;
                for(int k=0;k<9 && wet;k++) wet=!OceanWorld.TryGround(x+(k%3-1)*60,z+(k/3-1)*60,out _);
                if(wet) return (x,z);
            }
            throw new InvalidOperationException("no open sea");
        }

        // Standing in the open room as the field takes hold, held by a rail, or with
        // the line off.
        static void CheckWarpAt(Expedition game,Rail rail)
        {
            bool stern=rail==Rail.Stern;
            var room=stern?Room.Cargo:game.Hull.Air.Entry;
            foreach(var how in new[]{"standing","braced","loose"})
            {
                Orbiting(game);
                Doors(game,!stern,stern);
                Ashore(game,stern?InHold:AtHatch-game.Hull.Side.Out*1.1f);
                game.Atmosphere.Reset((float)ShipAir.Standard,100);
                for(int i=0;i<400;i++) Call(game,"SimulateAir",Tick);
                var from=game.transform.position;
                var adjacent=room==Room.Engineering?Room.Cabin:Room.Engineering;
                float inner=game.Atmosphere.Pressure(adjacent);
                Crossing(game,true);
                bool rescued=false;
                float hardest=0;
                for(float t=0;t<5;t+=Tick)
                {
                    if(how=="loose" && game.Walk.State==Phase.Clipped)
                    {
                        // The one way to be without it: the hook is off and they are over the sill.
                        game.Walk.Release();
                        Put(game,stern?game.Hull.Aft.Sill+Vector3.back:game.Hull.Side.Sill+game.Hull.Side.Out*.15f);
                    }
                    game.Feet.Walk(Vector3.zero,false,false,how=="braced",Tick,true);
                    game.Walk.Depart(false);
                    Call(game,"TickSpaceDoor",Tick);
                    hardest=Mathf.Max(hardest,game.Feet.Draught.magnitude);
                    Call(game,"SimulateAir",Tick);
                    game.RefreshAir();
                    game.Walk.Tick(Tick);
                    Physics.SyncTransforms();
                    rescued|=game.Recovery>0;
                    if(rescued) break;
                }
                var at=game.transform.position;
                string told=$"from {from:F1} to {at:F1}, pull {hardest:F0} m/s2, line {game.Walk.Line.On}";
                if(how=="braced") Expect(!rescued && (at-from).magnitude<.6f && hardest>8,$"a warp with the {rail} open leaves whoever holds on, {told}");
                else if(how=="standing") Expect(!rescued && game.Walk.Holds(rail) && !game.Outside && Vector3.Dot(at-game.Hull.Way(rail).Landing,game.Hull.Way(rail).Out)>0,
                    $"a warp with the {rail} open drags them to the sill and the line holds, {told}");
                else Expect(rescued && !game.Outside && game.Seat==Expedition.Station.Walking,"without the line they are lost to the emergency return, "+told);
                Expect(game.Atmosphere.Pressure(room)<1 && Mathf.Abs(game.Atmosphere.Pressure(adjacent)-inner)<2,
                    $"the open room is airless at {game.Atmosphere.Pressure(room):F1} kPa and the closed one next to it keeps {game.Atmosphere.Pressure(adjacent):F0}");
                Crossing(game,false);
                game.Walk.Release();
                Call(game,"TickSpaceDoor",Tick);
            }
            Doors(game,false,false);
        }

        static Shipment Case(int slot,FreightStage stage)
        {
            var job=Shipment.EmptyBox();
            job.Id=Guid.NewGuid().ToString("N");
            job.Slot=slot;
            job.Stage=stage;
            job.LoadedOnce=true;
            if(stage==FreightStage.Carried) job.Carrier=0;
            if(stage==FreightStage.Strapped) job.Bed=VehicleBed.Receivers;
            return job;
        }

        // Racks, straps and docks hold. Hands and bare deck do not.
        static void CheckWarpHold(Expedition game)
        {
            var ledger=game.Cells.Ledger;
            foreach(bool adrift in new[]{false,true})
            {
                Orbiting(game);
                Doors(game,false,true);
                foreach(var vehicle in game.Vehicles) vehicle.Return();
                ledger.Clear();
                game.Cells.Join(true);
                ledger.Equip(0,1);
                var spare=ledger.At(CellPlace.Dock,0,1);
                Expect(ledger.Take(spare.Id,spare.Revision,0) && ledger.SetDown(spare.Id,spare.Revision,0,
                    new FuelCell { Place=CellPlace.Deck, Position=new Vector3(-1.2f,.12f,-4) }),"a spare cell stands on the deck of the hold");
                Expect(game.Manifest.Restore(new[]{Case(0,FreightStage.Secured),Case(1,FreightStage.Carried),Case(2,FreightStage.Strapped)},500),"one case racked, one in hand, one strapped to the Drover");
                string held=game.Manifest[1].Id;
                if(adrift) game.Drover.Root.position=new Vector3(0,game.Drover.Root.position.y,-10.5f);
                Ashore(game,InHold);
                for(int i=0;i<240;i++) Call(game,"SimulateAir",Tick);
                Crossing(game,true);
                for(int i=0;i<30;i++) { Call(game,"TickSpaceDoor",Tick); Call(game,"SimulateAir",Tick); }
                string said=Row(game);
                Expect(ledger.Find(spare.Id).Place==CellPlace.Lost && ledger.Count(CellPlace.Dock,0)==1 && ledger.Count(CellPlace.Bay,0)==2,
                    "the loose cell is gone, the docked and the fitted ones are not");
                Expect(game.Manifest[0]?.Stage==FreightStage.Secured && game.Manifest[1]==null && game.Manifest.Credits==500 && said==$"LOST IN WARP / FUEL CELL + {(adrift?3:1)} MORE",
                    "the case in hand is gone and the ship says so, \""+said+"\"");
                Expect(game.Trike.Docked && !game.Trike.Gone && game.Drover.Gone==adrift && (game.Manifest[2]==null)==adrift,
                    adrift?"the Drover that stood on the ramp is gone with the case on its bed":"both vehicles at their berths stay, with the case strapped to one");
                Expect(!adrift || game.Drover.Outside==null && game.Drover.Root.position.y< -1000 && !game.Drover.Available,"nothing waits for a vehicle that is gone");
                // Written down in the middle of it, read back, and found by a depot.
                var saved=Kept(game);
                var copy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(saved));
                Expect(copy.Valid() && copy.Drover.Gone==adrift && copy.Cargo.Length==(adrift?1:2),
                    "a save in warp with the stern open holds what is left");
                if(adrift)
                {
                    game.Garage.Restore(copy);
                    Expect(game.Drover.Gone && !game.Trike.Gone,"read back, it is still gone");
                    game.Drover.Return();
                    Expect(!game.Drover.Gone && game.Drover.Docked && game.Drover.Available,"returned to its berth it is whole again");
                }
                // The same crossing takes nothing twice.
                int left=game.Manifest.Count;
                for(int i=0;i<60;i++) Call(game,"TickSpaceDoor",Tick);
                Expect(game.Manifest.Count==left && held!=null,"and nothing more goes while the crossing lasts");
                Crossing(game,false);
                Call(game,"TickSpaceDoor",Tick);
            }
            Doors(game,false,false);
            game.Manifest.Restore(Array.Empty<Shipment>(),500);
        }

        // Alone outside, and in no mood to wait for themselves.
        static void CheckSentOn(Expedition game)
        {
            Orbiting(game);
            Doors(game,true,false);
            typeof(Expedition).GetProperty("EngineOn").SetValue(game,true);
            Set(game,"EngineSpool",1f);
            Set(game,"ThrustCut",false);
            Field(game,"sentOff",float.NegativeInfinity);
            Ashore(game,game.Hull.Side.Sill);
            game.Walk.Tick(Tick);
            game.Walk.Begin(game.Hull.Side.Out*2+new Vector3(0,.2f,.2f));
            for(int i=0;i<90;i++) game.Walk.Tick(Tick);
            Expect(game.CrewOutside && !game.SendOn() && !game.Cruising && game.CrewOutside && Said(game).Contains("Z again"),"alone outside the drives stay locked, "+Said(game));
            Expect(game.SendOn() && game.Cruising && !game.CrewOutside && game.Walk.Left && game.Walk.Line.On==Rail.None,"asked a second time the ship goes");
            float before=game.Walk.Position.magnitude;
            for(float t=0;t<6;t+=Tick) { Call(game,"Flight",null,Tick); game.Walk.Tick(Tick); }
            Call(game,"Focus");
            Expect(game.Walk.Floating && game.Walk.Position.magnitude>before+40 && game.Cruising && game.PickupOffered,
                $"after 6 s it is {game.Walk.Position.magnitude:F0} m away under cruise, and there is a way back, \"{game.Prompt}\"");
            Expect(game.Prompt.Contains("Hold E for 1s"),"the pickup says how long to hold");
            if(game.Hull==ShipType.Swift)
            {
                var square=Array.FindAll(Heliopause.Hands.Rows,r=>(r.On & Ctx.Space)!=0 && r.Btn==Btn.Square && r.When?.Invoke(game)!=false);
                Expect(square.Length==1 && square[0].Act==Act.Use && square[0].Hold==0,
                    "adrift after Swift leaves, Square calls immediately without firing the down jets");
            }
            Call(game,"Call",true,.75f);
            Call(game,"Focus");
            Expect(game.Prompt.Contains("75%"),"the call shows progress before it is sent");
            Call(game,"Call",false,2f);
            Call(game,"Focus");
            Expect(game.Outside && game.PickupOffered && !game.Prompt.Contains("%"),
                "letting go early cancels the call");
            for(int i=0;i<60;i++) Call(game,"Call",true,1f/60);
            Call(game,"Focus");
            Expect(game.Outside && game.PickupConfirmed && !game.Prompt.Contains("Hold E"),
                "one second confirms the call");
            Call(game,"Call",false,.7f);
            Expect(!game.Walk.Floating && !game.Outside && game.Recovery>0,"the pickup finishes in the cabin after release");
            Set(game,"Cruising",false);
            Doors(game,false,false);
        }

        // Where the wind takes whom, and what the ship pays for it.
        static void CheckWind(Expedition game,(double east,double north) site,bool hasRamp)
        {
            float wind=0;
            foreach(var (speed,crouch,falls) in new[]{(0f,false,false),(45f,false,false),(150f,false,true),(150f,true,false)})
            {
                Fly(game,site.east,site.north,700,new Vector3(0,0,speed));
                Set(game,"Cruising",speed>0);
                Field(game,"cruiseSpeed",Mathf.Max(Expedition.SlowestCruise,speed));
                game.SetLimiter(Expedition.LimiterAt(Mathf.Max(20,speed)));
                Doors(game,!hasRamp,hasRamp);
                var from=hasRamp?game.Hull.Aft.Sill+Vector3.forward*.5f:AtHatch+game.Hull.Side.Out*.7f;
                Ashore(game,from);
                game.Atmosphere.Reset(game.AmbientPressure,90);
                bool fell=false;
                Live(game,3,crouch:crouch,until:()=>{ wind=Mathf.Max(wind,game.Feet.Draught.magnitude); return fell|=game.Fall.Active || game.Recovery>0; });
                Expect(fell==falls,$"at {game.Local.Velocity.magnitude:F0} m/s, {(crouch?"crouched":"standing")} at the {(hasRamp?"stern":"hatch")}, {(falls?"the wind takes them out":"they stay")}, pull {wind:F0} m/s2, now {game.transform.position:F1}");
                if(!falls) continue;
                float drop=game.Fall.Height;
                Live(game,60,until:()=>!game.Fall.Active);
                Expect(game.Recovery>0 && !game.Outside && !game.Lost,$"they fall {drop:F0} m, and the emergency return brings them back to a ship that flies on at {game.PilotSpeed:F0} m/s");
            }
            // The drag of an open door is part of the hull while it is open.
            Doors(game,true,hasRamp);
            float open=game.Mass.DragScale;
            Doors(game,false,false);
            Expect(open>game.Mass.DragScale*(hasRamp?1.9f:1.2f),$"open doors drag, {open/game.Mass.DragScale:F2} times the shut hull");
            Set(game,"Cruising",false);
            game.SetLimiter(1);
        }

        // Off the edge a few metres up: on their feet, walking, and home again.
        static void CheckStepOut(Expedition game,(double east,double north) site)
        {
            // Level ground, so that the walk is about the walk.
            OceanWorld.TryGround(site.east,site.north,out float ground);
            Fly(game,site.east,site.north,ground+6.5f,Vector3.zero);
            Set(game,"Holding",true);
            Doors(game,true,false);
            Live(game,1.5f,until:()=>false);
            Ashore(game,game.steps.RampTip+Vector3.up*.05f);
            game.Face(90*game.Hull.Side.Out.x);
            Live(game,4,Vector3.forward,until:()=>game.Fall.Active);
            Expect(game.Fall.Active,$"walking off the last tread in flight leaves the ship, at {game.transform.position:F1}");
            Live(game,6,until:()=>game.Fall.Afoot || game.Recovery>0);
            Expect(game.Fall.Afoot && game.Outside,$"from there they land on their feet, {game.Fall.State}");
            var before=game.Rotation*game.transform.position+game.Local.Position;
            Live(game,3,Vector3.forward);
            var after=game.Rotation*game.transform.position+game.Local.Position;
            var step=after-before;
            step.y=0;
            Expect(game.Fall.Afoot && step.magnitude is >4 and <12 && game.Feet.Grounded,$"and walk {step.magnitude:F1} m over the ground under a ship that hovers at {game.Local.Position.y-ground:F1} m");
            // The ground does not turn or slide with the ship.
            before=game.Rotation*game.transform.position+game.Local.Position;
            var way=game.Rotation*game.transform.forward;
            game.StopTurn(Quaternion.Euler(0,35,0));
            Live(game,1);
            after=game.Rotation*game.transform.position+game.Local.Position;
            Expect(game.Fall.Afoot && (after-before).magnitude<.4f && Vector3.Angle(way,game.Rotation*game.transform.forward)<3,$"the ship turns over their head and they stand still, {game.Fall.State}, {(after-before).magnitude:F2} m, {Vector3.Angle(way,game.Rotation*game.transform.forward):F1} degrees");
            Call(game,"Focus");
            Expect(game.Prompt.Length>0,"there is always a way back, \""+game.Prompt+"\"");
            var saved=Kept(game);
            Expect(saved.Valid(),"a save with the pilot on the ground below their ship is sound");
            ReturnToShip(game);
            Expect(!game.Fall.Active && !game.Outside,"back aboard");
            // And one who is left there while the ship flies away.
            Ashore(game,game.steps.RampTip+game.Hull.Side.Out*.5f);
            game.Fall.Begin(game.Hull.Side.Out);
            Live(game,5,until:()=>game.Fall.Afoot);
            game.Local.ManualEntry(site.east/OceanWorld.Radius,site.north/OceanWorld.Radius,ground+400,new Vector3(0,0,240));
            Set(game,"Holding",false);
            Set(game,"Cruising",true);
            Live(game,20,until:()=>!game.Fall.Active);
            Expect(!game.Fall.Active && !game.Outside && game.Recovery>0,"a ship that flies out of sight takes its pilot back by itself");
            Set(game,"Cruising",false);
            Doors(game,false,false);
        }

        // Off the steps of a floating ship, a swim, and back up them.
        static void CheckSea(Expedition game,bool hasRamp)
        {
            var water=Sea();
            Fly(game,water.east,water.north,1,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            typeof(ProximityFlight).GetProperty("Active").SetValue(game.Local,false);
            typeof(ProximityFlight).GetProperty("Offshore").SetValue(game.Local,true);
            Live(game,3);
            Expect(game.Afloat,"the ship floats");
            Set(game,"Holding",true);
            Doors(game,true,hasRamp);
            foreach(var rail in hasRamp?new[]{Rail.Hatch,Rail.Stern}:new[]{Rail.Hatch})
            {
                bool stern=rail==Rail.Stern;
                Ashore(game,stern?game.CargoRamp.Tip+Vector3.up*.05f:game.steps.RampTip+Vector3.up*.05f);
                game.Face(stern?180:90*game.Hull.Side.Out.x);
                Live(game,12,Vector3.forward,until:()=>game.Feet.Swimming);
                Expect(game.Feet.Swimming && !game.Fall.Active && game.Outside,$"over the edge of the {rail} is the sea, and they swim, {game.Feet.Water:F1} m deep");
                var place=game.Rotation*game.transform.position;
                Live(game,8,Vector3.forward,rise:true);
                float swum=(game.Rotation*game.transform.position-place).magnitude;
                Expect(swum>3,$"they swim {swum:F1} m in 8 s");
                // Clear of the treads, where a wave could set them down again.
                Live(game,3,rise:true);
                float eye=0,highest=0;
                for(int i=0;i<60;i++)
                {
                    Live(game,.1f,rise:true);
                    float over=-game.Waters.Under(game.eyes.transform.position);
                    (eye,highest)=(eye+over/60,Mathf.Max(highest,over));
                }
                Expect(eye is >-.4f and <1.2f,$"eyes {eye:F2} m above the waves in the mean, {highest:F2} m over a trough");
                var step=stern?game.CargoRamp.Tip:game.steps.RampTip;
                bool ladder=!stern && game.steps.Laddered;
                // Aim through the hatch so passing the ladder foot never turns the swimmer away.
                var target=ladder?game.steps.Rungs().Stand:step;
                // A wave can set the swimmer on the sill above the rungs.
                bool AtHatch() => game.Feet.OnDoorLadder || game.Feet.Grounded && game.steps.OnSill(game.transform.position);
                for(float t=0;t<60 && !(ladder?AtHatch():game.Fall.AtDoor(out _));t+=Tick)
                {
                    var way=game.Rotation*(target-game.transform.position);
                    var facing=game.Rotation*game.transform.forward;
                    game.Face(game.Heading+Vector3.SignedAngle(new Vector3(facing.x,0,facing.z),new Vector3(way.x,0,way.z),Vector3.up));
                    Live(game,Tick,Vector3.forward,rise:true,fast:true);
                    if(!ladder) game.eyes.transform.LookAt(step,game.Feet.LocalUp);
                }
                if(ladder)
                {
                    Expect(AtHatch(),$"the swimmer grips the ladder or stands on the sill at {game.transform.position:F1}, foot {step:F1}, grip {game.Feet.OnDoorLadder}, grounded {game.Feet.Grounded}");
                    // The climb keeps the swimmer's gaze. Turn from the foot of the
                    // ladder to face straight through the hatch before walking on.
                    game.Face(-90*game.Hull.Entry.Out);
                    Live(game,12,Vector3.forward,until:()=>!game.Feet.OnRungs && !game.Outside);
                }
                else
                {
                    Call(game,"Focus");
                    Expect(game.ClimbOffered,$"back at the {rail}, \"{game.Prompt}\", feet {game.transform.position:F1}, step {step:F1}, hatch {game.HatchAperture:F2}, water {game.Feet.Water:F1}, ship {game.Local.Velocity:F1}");
                    ReturnToShip(game);
                }
                Expect(!game.Outside && !game.Fall.Active && game.Recovery==0,$"and up again without a rescue, {game.transform.position:F1}");
            }
            // Let go, she drifts, and the way back does not depend on catching her.
            Set(game,"Holding",false);
            Ashore(game,game.Hull.Side.Sill+game.Hull.Side.Out*24+Vector3.down*2);
            Live(game,2,rise:true);
            Call(game,"Focus");
            Expect(game.Outside && game.PickupOffered,$"a swimmer whom the ship has left has a way back, \"{game.Prompt}\", {game.transform.position:F1}");
            ReturnToShip(game);
            Expect(!game.Outside && game.Recovery>0,"and it brings them aboard");
            Set(game,"Recovery",0f);
            Doors(game,false,false);
            game.weather.DebugPanel.Clear();
        }

        // Nose up with the stern open.
        static void CheckTipped(Expedition game,(double east,double north) site)
        {
            var ledger=game.Cells.Ledger;
            ledger.Clear();
            game.Cells.Join(true);
            ledger.Equip(0,1);
            foreach(float nose in new[]{12f,35f})
            {
                var spare=ledger.At(CellPlace.Dock,0,1);
                if(spare!=null)
                {
                    ledger.Take(spare.Id,spare.Revision,0);
                    ledger.SetDown(spare.Id,spare.Revision,0,new FuelCell { Place=CellPlace.Deck, Position=new Vector3(-1.2f,.12f,-4) });
                }
                Fly(game,site.east,site.north,420,new Vector3(0,0,60));
                game.StopTurn(Quaternion.Euler(-nose,0,0));
                Doors(game,false,true);
                Ashore(game,new Vector3(0,.05f,3));
                FuelCell loose=null;
                foreach(var cell in ledger.All) if(cell.Place==CellPlace.Deck) loose=cell;
                int id=loose.Id;
                for(float t=0;t<8 && ledger.Find(id).Place==CellPlace.Deck;t+=Tick) Call(game,"Slide",Tick);
                var end=ledger.Find(id);
                if(nose<20) { Expect(end.Place==CellPlace.Deck && end.Position.z>-4.1f,$"{nose:F0} degrees nose up it stays where it stands"); continue; }
                bool wet=!OceanWorld.TryGround(end.East,end.North,out float floor);
                double away=Math.Sqrt(Math.Pow(end.East-site.east,2)+Math.Pow(end.North-site.north,2));
                Expect(end.Place==CellPlace.Lost || end.Place==CellPlace.Ground && !wet && Mathf.Abs(end.Position.y-floor)<.2f && away is >60 and <1500 && end.Valid,
                    $"{nose:F0} degrees nose up it slides out and lies {away:F0} m farther on, {end.Place}");
                Expect(ledger.Count(CellPlace.Dock,0)==1 && game.Trike.Docked && game.Drover.Docked,"what is docked stays, however she lies");
            }
            Doors(game,false,false);
        }

        // Past the speed at which a real one tears.
        static void CheckBent(Expedition game,(double east,double north) site,bool hasRamp)
        {
            game.damage.Service();
            foreach(var (speed,bends) in new[]{(150f,false),(290f,true)})
            {
                Fly(game,site.east,site.north,300,new Vector3(0,0,speed));
                Doors(game,!hasRamp,hasRamp);
                int leaks=game.damage.LeakCount;
                float frame=game.damage.Integrity;
                for(float t=0;t<4;t+=Tick) Call(game,"Strain",Tick);
                bool bent=game.damage.LeakCount>leaks;
                Expect(bent==bends && (!bends || game.damage.Integrity<frame && game.damage.LeakCount==leaks+1),
                    $"at {speed:F0} m/s an open {(hasRamp?"stern":"hatch")} {(bends?"bends once":"holds")}, {game.damage.Integrity:F0}% frame, {game.damage.StrongestLeak.Fault}, {Said(game)}");
            }
            Expect(game.damage.StrongestLeak.Hatch && Mathf.Abs(game.damage.LeakPoint.z-(hasRamp?game.Hull.Aft.Sill.z:AtHatch.z))<1.5f,"it leaks at that door until it is patched");
            SealLeaks(game.damage);
            Expect(game.damage.CanSeal,"and a patch makes it tight");
            Doors(game,false,false);
        }
    }
}
