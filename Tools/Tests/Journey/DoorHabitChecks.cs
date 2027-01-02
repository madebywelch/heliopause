using System;
using UnityEngine;
using Room=Heliopause.ShipAir.Room;
using Control=Heliopause.ShipAir.Control;

namespace Heliopause
{
    // Every door of the ship in HELIOPAUSE_SHIP stays as it was left, and closes
    // behind somebody only where it is set to. run.py starts it once for each hull.
    public static partial class JourneyPlayChecks
    {
        public static void DoorHabits()
        {
            Launch(4);
        }

        static bool Has(Expedition game,Control door) =>
            door==Control.Ramp ? game.CargoRamp!=null || game.Skylight!=null :
            door==Control.Cargo ? game.Bay.CargoDoor!=null : true;

        static void Swing(Expedition game,Control door,bool open)
        {
            switch(door)
            {
                case Control.Hatch: Field(game,"open",open); Field(game,"slide",open?1f:0f); Call(game,"MoveHatch"); break;
                case Control.Ramp:
                    if(game.CargoRamp==null) { game.Skylight.Settle(open); break; }
                    Set(game,"RampRequested",open);
                    game.CargoRamp.Pose(open?1:0,0);
                    break;
                case Control.Engineering: game.Bay.Door.Follow(open,open?1:0,true); break;
                case Control.Cargo: game.Bay.CargoDoor.Follow(open,open?1:0,true); break;
                default: game.joinery.FollowWet(open,open?1:0,true); break;
            }
            Physics.SyncTransforms();
        }

        static bool Asked(Expedition game,Control door) => door switch
        {
            Control.Hatch=>game.HatchRequested,
            Control.Ramp=>game.CargoRamp!=null ? game.RampRequested : game.Skylight.Open,
            Control.Engineering=>game.Bay.Door.Open,
            Control.Cargo=>game.Bay.CargoDoor.Open,
            _=>game.joinery.WetOpen
        };

        static Vector3 Doorstep(Expedition game,Control door)
        {
            // The Surveyor has no record of her entry.
            if(door==Control.Hatch && !game.Model) return new(1.83f,.05f,-3.32f);
            if(door==Control.Hatch) return new(game.Hull.Entry.Out*game.Hull.Entry.Seal,game.Hull==ShipType.Heron?2.5f:.05f,game.Hull.Entry.Z);
            if(door==Control.Ramp) return game.CargoRamp!=null ? Vector3.Lerp(game.Hull.Aft.Sill,game.CargoRamp.Tip,.4f)+.05f*Vector3.up : game.Skylight.Middle+1.2f*Vector3.down;
            foreach(var d in game.Hull.Air.Doors) if(d.Control==door) return d.Sill+.05f*Vector3.up;
            throw new InvalidOperationException("no "+door);
        }

        // Only what may move a door, for as long as it takes.
        static void Idle(Expedition game,float seconds)
        {
            const float step=.05f;
            for(float t=0;t<seconds;t+=step)
            {
                Call(game,"TickSpaceDoor",step);
                Call(game,"CloseBehind",step);
            }
        }

        static void SwiftPassage(Expedition game,Vector3 aisle)
        {
            const Control door=Control.Hatch;
            var sill=Doorstep(game,door);
            void Sample(float slide,Vector3 feet)
            {
                Field(game,"open",true);
                Field(game,"slide",slide);
                Call(game,"MoveHatch");
                Put(game,feet);
                Call(game,"CloseBehind",Tick);
            }
            void Cross()
            {
                Sample(.99f,sill);
                Sample(.995f,aisle);
            }
            void WaitOpen(string reason)
            {
                Swing(game,door,true);
                Idle(game,2);
                Expect(game.HatchRequested,"Swift stays open "+reason);
            }
            void CheckDelay(string who)
            {
                Idle(game,1.5f);
                Expect(game.HatchRequested,"Swift waits for a full clear interval after "+who);
                Idle(game,.2f);
                Expect(!game.HatchRequested,"Swift closes behind "+who);
            }

            Cross();
            WaitOpen("by default");
            game.SetHabit(door,true);
            Sample(.95f,sill);
            Sample(.99f,aisle);
            WaitOpen("when nobody passed the seal");
            Cross();
            Idle(game,2);
            Expect(game.HatchRequested,"Swift never closes during opening travel");
            Swing(game,door,true);
            CheckDelay("a quick crossing");

            Cross();
            Call(game,"RequestHatch",false);
            Call(game,"CloseBehind",Tick);
            WaitOpen("after reversing");
            Cross();
            var energy=typeof(PowerSupply).GetField("energy",Hidden);
            var stored=energy.GetValue(game.Power);
            energy.SetValue(game.Power,0d);
            Call(game,"CloseBehind",Tick);
            energy.SetValue(game.Power,stored);
            WaitOpen("after power returns");

            Cross();
            Swing(game,door,true);
            Idle(game,1);
            var crew=game.Crew;
            var pilots=crew.Pilots;
            var captain=new CrewPilot { Peer=0,Aboard=0 };
            var guest=new CrewPilot { Peer=1,Aboard=0 };
            guest.Frame.Deck=0;
            guest.Frame.Feet=new Vector3(2.55f,-.2f,game.Hull.Entry.Z);
            Require(!game.InHatch(guest.Frame.Feet) && game.steps.OnOuterStair(guest.Frame.Feet),
                "Swift guest stands on the steps beyond the seal");
            typeof(CrewSession).GetProperty("Pilots").SetValue(crew,new[]{captain,guest});
            typeof(CrewSession).GetProperty("Me").SetValue(crew,captain);
            try
            {
                Idle(game,3);
                Expect(game.HatchRequested,"Swift waits for the second person on the steps");
                guest.Frame.Feet=aisle;
                CheckDelay("the last person");
            }
            finally
            {
                typeof(CrewSession).GetProperty("Me").SetValue(crew,null);
                typeof(CrewSession).GetProperty("Pilots").SetValue(crew,pilots);
                game.SetHabit(door,false);
            }
        }

        static void CheckDoorHabits(Expedition game)
        {
            string ship=game.Hull.Name;
            var aisle=game.Hull.Deck?.Spawn ?? new Vector3(0,.035f,-1.82f);
            var doors=Array.FindAll((Control[])Enum.GetValues(typeof(Control)),d=>Has(game,d));
            void All(bool open) { foreach(var d in doors) Swing(game,d,open); }
            string Closed() => string.Join(", ",Array.FindAll(doors,d=>!Asked(game,d)));
            Require(game.Closers==0,$"{ship}: no door closes by itself from the start");

            game.Walk.Release();
            if(game.Hull==ShipType.Swift)
            {
                CheckRoofWindow(game);
                SwiftPassage(game,aisle);
            }
            if(game.Hull==ShipType.Heron)
            {
                All(false);
                game.Bay.Door.Toggle();
                game.Bay.Door.Tick(5);
                Call(game,"RequestHatch",true);
                Expect(game.Bay.Door.Aperture==1 && game.HatchRequested,"Heron: hatch opens with inner door open on Vesper");

                int world=OceanWorld.World;
                OceanWorld.World=4; // Cinder
                try
                {
                    Swing(game,Control.Engineering,false);
                    Swing(game,Control.Hatch,true);
                    game.Atmosphere.Reset((float)ShipAir.Standard,100);
                    Call(game,"SimulateAir",3f);
                    Expect(game.Atmosphere.Pressure(Room.Engineering)<1 && game.Atmosphere.Pressure(Room.Cabin)>95,
                        "Heron: shut inner door keeps air in the cabin and bunk on Cinder");
                    Expect(game.Bay.Door.Prompt.Contains("The air goes out"),"Heron: inner door warns before venting");
                    game.Bay.Door.Toggle();
                    game.Bay.Door.Tick(5);
                    for(int i=0;i<20;i++) Call(game,"SimulateAir",3f);
                    Expect(game.Bay.Door.Aperture==1 && game.HatchAperture==1 && game.Atmosphere.Pressure(Room.Cabin)<1,
                        "Heron: inner door opens with hatch open and vents the cabin on Cinder");
                }
                finally
                {
                    OceanWorld.World=world;
                    game.Atmosphere.Reset((float)ShipAir.Standard,100);
                }
            }
            All(true);
            foreach(var d in doors)
            {
                Put(game,Doorstep(game,d));
                Idle(game,.5f);
                Put(game,aisle);
                Idle(game,3);
            }
            Idle(game,600);
            Expect(Closed()=="",$"{ship}: {doors.Length} doors stand open ten minutes after somebody went through each, shut: {Closed()}");

            Call(game,"CastOff");
            Expect(game.DoorCaution?.Contains("OPEN")==true,$"{ship}: the flight row says so at liftoff, '{game.DoorCaution}'");
            Set(game,"Local",new ProximityFlight());
            Fly(game,0,0,3000,new Vector3(0,30,20));
            Idle(game,60);
            Expect(Closed()=="",$"{ship}: still open on the way up, shut: {Closed()}");
            Orbiting(game);
            game.weather.Simulate(game,Tick);
            Idle(game,.1f);
            Expect(game.DoorCaution?.Contains("AIR GOES OUT")==true,$"{ship}: the flight row says in space what it costs, '{game.DoorCaution}'");
            Field(game,"notice","");
            Field(game,"suitSeconds",20d);
            Idle(game,600);
            Expect(Closed()=="" && Said(game)=="",$"{ship}: open in orbit, short of air and said once, shut: {Closed()}, '{Said(game)}'");

            game.SetHabit(Control.Engineering,true);
            game.SetHabit(Control.Hatch,true);
            var flight=JsonUtility.FromJson<FlightRecord>(JsonUtility.ToJson(game.CaptureFlight()));
            var frame=game.CaptureShip();
            bool roof=game.Skylight?.Open==true;
            All(false);
            game.SetHabit(Control.Engineering,false);
            game.SetHabit(Control.Hatch,false);
            Call(game,"Reopen",flight);
            Call(game,"Furnish",flight.Cabin);
            game.Skylight?.Settle(roof);
            int both=1<<(int)Control.Engineering|1<<(int)Control.Hatch;
            Expect(Closed()=="" && game.Closers==both,$"{ship}: Continue finds doors and settings as they were, {game.Closers}, shut: {Closed()}");
            Expect(JsonUtility.FromJson<FlightRecord>("{\"Present\":true,\"Hatch\":true,\"Boarding\":true}") is { Hatch:true, Closers:0 },"an older save has every door on Stay open");

            var write=CrewWire.Writer(256);
            CrewFrame.Walk(CrewFrame.Part.Doors,write.Write(),ref frame);
            var heard=new CrewFrame();
            var read=new CrewWire();
            CrewFrame.Walk(CrewFrame.Part.Doors,read.Read(write.Written.ToArray()),ref heard);
            Expect(write.Ok && read.Finished && heard.Closers==both && heard.HatchOpen && heard.BayOpen && heard.WetOpen &&
                heard.CargoDoorOpen==(game.Bay.CargoDoor!=null) && heard.RampRequested==(game.CargoRamp!=null || roof),$"{ship}: a guest sees the same doors and settings");

            if(game.Hull==ShipType.Heron)
            {
                Swing(game,Control.Engineering,false);
                game.Bay.Door.Follow(heard.BayOpen,heard.BayProgress,true);
                Expect(game.Bay.Door.Aperture==1 && game.HatchAperture==1,"Heron: guest sees both doors open");
                Swing(game,Control.Hatch,false);
                game.Atmosphere.Reset((float)ShipAir.Standard,100);
                Expect(game.OpenToSpace() && game.Bay.Door.Open,"Heron: valve leaves inner door open in orbit");
                game.Bay.Door.Tick(5);
                for(int i=0;i<30;i++) Call(game,"SimulateAir",3f);
                Expect(game.Atmosphere.Pressure(Room.Cabin)<1 && game.Atmosphere.Pressure(Room.Engineering)<1,
                    "Heron: valve vents the connected rooms in orbit");
            }

            Set(game,"InOrbit",false);
            game.SetHabit(Control.Engineering,false);
            game.SetHabit(Control.Hatch,false);
            foreach(var d in doors)
            {
                All(true);
                game.SetHabit(d,true);
                Put(game,aisle);
                Idle(game,30);
                Expect(Asked(game,d),$"{ship}: {d} waits for somebody to go through");
                Put(game,Doorstep(game,d));
                Idle(game,60);
                Expect(Asked(game,d),$"{ship}: {d} never closes on somebody");
                Put(game,aisle);
                Idle(game,1.4f);
                bool lingers=Asked(game,d);
                Idle(game,.4f);
                Expect(lingers && !Asked(game,d),$"{ship}: {d} closes behind them");
                Expect(Closed()==d.ToString(),$"{ship}: and no other does, shut: {Closed()}");
                game.SetHabit(d,false);
            }
            // WriteFlight and ReadFlight only exercise the other hulls.
            if(game.Hull==ShipType.Swift)
            {
                Set(game,"Seat",Expedition.Station.Walking);
                Part(()=>CheckSentOn(game));
            }
            Require(wrong.Count==0,"door habits, "+(wrong.Count==0?"every case":string.Join("\n",wrong)));
        }
    }
}
