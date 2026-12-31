#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Room=Heliopause.ShipAir.Room;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // A pilot who does everything wrong with the doors. First the mistakes that once had
    // no way out, then thousands of random ones in every place a ship can be.
    public static partial class JourneyPlayChecks
    {
        static void CheckDoorAbuse(Expedition game,(double east,double north) site,bool hasRamp)
        {
            int world=OceanWorld.World;
            var whole=Kept(game);
            game.damage.Service();
            if(hasRamp) Part(()=>CheckTwoValves(game));
            Part(()=>CheckLockedOut(game));
            Part(()=>CheckDeadHelm(game,hasRamp));
            Part(()=>CheckFullHands(game,site,hasRamp));
            Part(()=>CheckBeach(game));
            if(hasRamp) Part(()=>CheckRider(game));
            if(hasRamp) Part(()=>CheckValveIsNoDoor(game));
            if(hasRamp) Part(()=>CheckOnTheTreads(game,site));
            if(hasRamp) Part(()=>CheckLongFall(game,site));
            Part(()=>CheckMonkey(game,world,hasRamp));
            Part(()=>CheckLastBreath(game,whole));
            OceanWorld.World=world;
        }

        static void Settle(Expedition game,float seconds,Func<bool> until=null)
        {
            for(float t=0;t<seconds && until?.Invoke()!=true;t+=Tick)
            {
                Unfold(game,1);
                Call(game,"TickSpaceDoor",Tick);
                Call(game,"SimulateAir",Tick);
            }
        }

        // G at the helm for the stern, then E at the hatch while that is still venting.
        static void CheckTwoValves(Expedition game)
        {
            Orbiting(game);
            Doors(game,false,false);
            game.Atmosphere.Reset((float)ShipAir.Standard,100);
            Ashore(game,new Vector3(0,.05f,3));
            Set(game,"Seat",Expedition.Station.Helm);
            game.HelmAction("Ramp");
            Settle(game,1.5f);
            Ashore(game,AtHatch);
            Set(game,"Seat",Expedition.Station.Walking);
            Call(game,"ToggleHatch",false);
            Settle(game,16,()=>game.HatchRequested && game.RampRequested);
            Expect(game.HatchRequested && game.RampRequested,$"two doors asked for one after the other both open, hatch {game.HatchRequested}, stern {game.RampRequested}");
            Doors(game,false,false);
        }

        // Seal and lock while a valve is open, as when a passenger has just asked for the hatch.
        static void CheckLockedOut(Expedition game)
        {
            Orbiting(game);
            Doors(game,false,false);
            game.Atmosphere.Reset((float)ShipAir.Standard,100);
            Ashore(game,AtHatch);
            Call(game,"ToggleHatch",false);
            Settle(game,1);
            Set(game,"Seat",Expedition.Station.Helm);
            Expect(game.Venting && game.SealDoors(),"the captain locks the doors while the air is going out");
            Settle(game,14);
            Expect(!game.DoorOpen && game.DoorsLocked && !game.Venting && game.Atmosphere.Pressure(Room.Cabin)>95,
                $"then they stay shut and locked, open {game.DoorOpen}, locked {game.DoorsLocked}, {game.Atmosphere.Pressure(Room.Cabin):F0} kPa");
            Set(game,"Seat",Expedition.Station.Walking);
            Field(game,"doorsLocked",false);
            Doors(game,false,false);
        }

        // With the bus dead the hand controls work, so G must not be silent.
        static void CheckDeadHelm(Expedition game,bool hasRamp)
        {
            var power=game.Power;
            var flat=new PowerSupply(new Reactor());
            typeof(PowerSupply).GetField("energy",Hidden).SetValue(flat,0d);
            Orbiting(game);
            Doors(game,false,false);
            Ashore(game,AtHatch);
            Set(game,"Power",flat);
            try
            {
                Call(game,"ToggleHatch",false);
                Settle(game,12,()=>game.HatchRequested);
                Expect(!game.Power.Live && game.HatchRequested,"without power the hatch opens by hand");
                if(!hasRamp) return;
                game.Atmosphere.Reset((float)ShipAir.Standard,100);
                Set(game,"Seat",Expedition.Station.Helm);
                game.HelmAction("Ramp");
                Settle(game,12,()=>game.RampRequested);
                Expect(game.RampRequested,"without power G at the helm opens the stern");
            }
            finally
            {
                Set(game,"Seat",Expedition.Station.Walking);
                Set(game,"Power",power);
                Doors(game,false,false);
            }
        }

        // Out of a hovering ship with a case or a fuel cell in the hands.
        static void CheckFullHands(Expedition game,(double east,double north) site,bool hasRamp)
        {
            OceanWorld.TryGround(site.east,site.north,out float ground);
            var ledger=game.Cells.Ledger;
            foreach(bool cell in hasRamp?new[]{false,true}:new[]{false})
            {
                Fly(game,site.east,site.north,ground+6.5f,Vector3.zero);
                Set(game,"Holding",true);
                Doors(game,true,false);
                if(cell)
                {
                    game.Manifest.Restore(Array.Empty<Shipment>(),500);
                    ledger.Clear();
                    game.Cells.Join(true);
                    var spare=ledger.At(CellPlace.Dock,0,1);
                    ledger.Take(spare.Id,spare.Revision,0);
                }
                else game.Manifest.Restore(new[]{Case(0,FreightStage.Carried)},500);
                // Keep the hover fixed while the loaded pilot falls clear of the treads.
                Ashore(game,game.Hull.Side.Sill+game.Hull.Side.Out*7+Vector3.down*2);
                game.Fall.Begin(game.Hull.Side.Out);
                for(float t=0;t<5 && game.Fall.Loose;t+=Tick) game.Fall.Tick(Tick);
                Field(game,"pitch",0f);
                Call(game,"Focus");
                string held=cell?"fuel cell":"case";
                Expect(game.Fall.Afoot && game.Prompt.Contains("Call the ship"),$"on the ground with a {held} in hand there is a way back, {game.Fall.State} at {game.transform.position:F1}, \"{game.Prompt}\"");
                ReturnToShip(game);
                Expect(!game.Outside && (cell?game.Cells.Held!=null:game.Manifest.CarriedBy(0)!=null),$"and the {held} comes along");
                game.Manifest.Restore(Array.Empty<Shipment>(),500);
                Doors(game,false,false);
            }
        }

        // From a floating ship to the beach, and back into the water again.
        static void CheckBeach(Expedition game)
        {
            double x=0,z=0;
            bool found=false;
            for(int i=0;i<60000 && !found;i++)
            {
                (x,z)=((i%300-150)*40,(i/300-100)*40);
                // Sea to the west, then a slope that a pilot can walk up.
                found=!OceanWorld.TryGround(x-30,z,out _) && !OceanWorld.TryGround(x-60,z,out _) && !OceanWorld.TryGround(x-4,z,out _) &&
                    OceanWorld.TryGround(x+4,z,out float low) && OceanWorld.TryGround(x+12,z,out float high) && low>-.4f && high>low+.3f && high<low+3 &&
                    OceanWorld.TryGround(x+24,z,out float inland) && inland>1;
            }
            Expect(found,"a beach to land on");
            Fly(game,x-60,z,1,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            typeof(ProximityFlight).GetProperty("Active").SetValue(game.Local,false);
            typeof(ProximityFlight).GetProperty("Offshore").SetValue(game.Local,true);
            Doors(game,true,false);
            Ashore(game,game.steps.RampTip+Vector3.up*.05f);
            game.Fall.Begin(game.Hull.Side.Out);
            double off=8;
            while(off<40 && OceanWorld.Height(x-off,z)>-3) off++;
            typeof(Overboard).GetField("at",Hidden).SetValue(game.Fall,new Falling { East=x-off, North=z, Height=0 });
            void Head(float to)
            {
                var facing=game.Rotation*game.transform.forward;
                float turn=Vector3.SignedAngle(new Vector3(facing.x,0,facing.z),new Vector3(to,0,0),Vector3.up);
                game.Face(game.Heading+turn);
            }
            Live(game,5,until:()=>game.Feet.Swimming);
            Expect(game.Feet.Swimming && !game.Fall.Active,$"the sea catches them and the ordinary swim takes over, {game.Fall.State}, {game.Feet.Water:F1} m deep and {off:F0} m off the beach");
            for(float t=0;t<120 && !(game.Feet.Grounded && game.Feet.Water<.1f);t+=Tick) { Head(1); Live(game,Tick,Vector3.forward,rise:true); }
            for(float t=0;t<4;t+=Tick) { Head(1); Live(game,Tick,Vector3.forward); }
            Live(game,2,until:()=>game.Feet.Grounded && game.Feet.Water<.1f);
            Expect(game.Feet.Grounded && game.Feet.Water<.1f && game.Recovery==0,$"they swim ashore and walk up the beach, grounded {game.Feet.Grounded}, recovery {game.Recovery}, {game.Feet.Water:F1} m deep, {game.transform.position:F1}");
            for(float t=0;t<60 && game.Feet.Water<1.2f;t+=Tick) { Head(-1); Live(game,Tick,Vector3.forward); }
            Expect(game.Feet.Water>=1.2f,$"the way back to the ship is through the water, {game.Feet.Water:F1} m deep, {game.transform.position:F1}");
            game.weather.DebugPanel.Clear();
            ReturnToShip(game);
            Doors(game,false,false);
        }

        // On the trike in the hold as a warp takes hold.
        static void CheckRider(Expedition game)
        {
            Orbiting(game);
            Doors(game,false,true);
            foreach(var vehicle in game.Vehicles) vehicle.Return();
            game.Cells.Ledger.Clear();
            game.Cells.Join(true);
            Ashore(game,InHold);
            var eye=game.eyes.transform;
            eye.SetPositionAndRotation(game.Trike.Root.position+new Vector3(0,2,0),Quaternion.LookRotation(Vector3.down));
            Physics.SyncTransforms();
            game.Mount(game.Trike);
            Expect(game.Seat==Expedition.Station.Riding && game.Trike.Riding,"the pilot sits on the trike in the open hold");
            Live(game,1);
            Crossing(game,true);
            Settle(game,.5f);
            Crossing(game,false);
            Live(game,.5f);
            Expect(game.Trike.Gone && !game.Trike.Riding && game.Seat==Expedition.Station.Walking && !game.ChangingSeat &&
                game.transform.position.magnitude<30 && Row(game)=="LOST IN WARP / "+game.Trike.Spec.Name.ToUpperInvariant(),
                $"the trike goes, its rider does not, {game.Seat} at {game.transform.position:F1}, \"{Row(game)}\"");
            game.Trike.Return();
            game.Walk.Release();
            Doors(game,false,false);
        }

        // The hatch is open in warp and the stern still only bleeds. Nothing fits through a valve.
        static void CheckValveIsNoDoor(Expedition game)
        {
            var ledger=game.Cells.Ledger;
            Orbiting(game);
            Doors(game,true,false);
            game.Atmosphere.Reset((float)ShipAir.Standard,100);
            ledger.Clear();
            game.Cells.Join(true);
            var spare=ledger.At(CellPlace.Dock,0,1);
            ledger.Take(spare.Id,spare.Revision,0);
            ledger.SetDown(spare.Id,spare.Revision,0,new FuelCell { Place=CellPlace.Deck, Position=new Vector3(-1.2f,.12f,-4) });
            Ashore(game,new Vector3(1.6f,.05f,-7.2f));
            Crossing(game,true);
            Settle(game,.5f);
            game.ToggleCargoRamp();
            Settle(game,1);
            Expect(game.Vents(Room.Cargo) && ledger.Find(spare.Id).Place==CellPlace.Deck,$"while the stern only lets its air out nothing leaves the hold, {ledger.Find(spare.Id).Place}");
            Crossing(game,false);
            Settle(game,Tick);
            Doors(game,false,false);
        }

        // A cell that slid as far as the ramp and stopped there, level again.
        static void CheckOnTheTreads(Expedition game,(double east,double north) site)
        {
            var ledger=game.Cells.Ledger;
            foreach(string what in new[]{"open","closing","landed and shut"})
            {
                if(what=="landed and shut")
                {
                    Set(game,"InOrbit",false);
                    game.Local.Park(LandingSite.Current);
                    game.StopTurn(LandingSite.Current.Pose);
                }
                else Fly(game,site.east,site.north,420,Vector3.zero);
                Doors(game,false,what!="landed and shut");
                Ashore(game,new Vector3(0,.05f,3));
                ledger.Clear();
                game.Cells.Join(true);
                var spare=ledger.At(CellPlace.Dock,0,1);
                ledger.Take(spare.Id,spare.Revision,0);
                ledger.SetDown(spare.Id,spare.Revision,0,new FuelCell { Place=CellPlace.Deck, Position=new Vector3(.4f,.12f,-11) });
                if(what=="closing") { Set(game,"RampRequested",false); game.CargoRamp.Pose(.5f,0); }
                for(float t=0;t<20;t+=Tick) Call(game,"Slide",Tick);
                var end=ledger.Find(spare.Id);
                Expect(what=="open" ? end.Place is CellPlace.Ground or CellPlace.Lost : end.Place==CellPlace.Deck && end.Position.z is >-8.1f and <-6,
                    $"with the stern {what} a cell on the ramp does not stay behind the ship, {end.Place} {end.Position:F1}");
            }
            Doors(game,false,false);
        }

        // One frame has to carry the whole search for the place where a cell comes down.
        static void CheckLongFall(Expedition game,(double east,double north) site)
        {
            var water=Sea();
            foreach(var (where,east,north,height) in new[]{("land from 9 km",site.east,site.north,9000f),("sea from 9 km",water.east,water.north,9000f),("land from 600 m",site.east,site.north,600f)})
            {
                Fly(game,east,north,height,new Vector3(0,0,150));
                double best=double.PositiveInfinity;
                for(int i=0;i<5;i++)
                {
                    var watch=Stopwatch.StartNew();
                    Falling.From(game,Vector3.zero,Vector3.zero).Land(game,new FuelCell { Id=1 });
                    best=Math.Min(best,watch.Elapsed.TotalMilliseconds);
                }
                Expect(best<4,$"a cell that falls to the {where} costs {best:F2} ms once");
            }
            double build=double.PositiveInfinity;
            for(int i=0;i<3;i++)
            {
                var watch=Stopwatch.StartNew();
                game.Fling(game.Drover.Root,game.Drover.Root.position);
                build=Math.Min(build,watch.Elapsed.TotalMilliseconds);
            }
            Call(game,"TickCastoffs",1000f);
            Expect(build<8,$"the likeness of a lost Drover costs {build:F2} ms once");
        }

        static void Outward(Expedition game)
        {
            int from=OceanWorld.World, to=BinarySystem.Next(from);
            var radial=Unity.Mathematics.math.normalize(BinarySystem.Separation(from,to,BinarySystem.Time));
            Set(game,"InOrbit",true);
            Set(game,"Path",new Orbit(Math.Atan2(radial.z,radial.y)+.2,Math.Asin(radial.x),from));
            game.Route.Select(to);
        }

        static void AtTheHelm(Expedition game,Action act)
        {
            if(game.Seat!=Expedition.Station.Walking || game.Outside || game.ChangingSeat) return;
            Call(game,"SetStation",Expedition.Station.Helm);
            act();
            Call(game,"SetStation",Expedition.Station.Walking);
        }

        // The steps move in LateUpdate, which these checks do not have.
        static bool StepsFollow(Expedition game)
        {
            float reach=(game.steps.Laddered?game.HatchRequested:game.steps.Requested)?1:0;
            if(game.steps.Deployment==reach) return false;
            Unfold(game,reach);
            game.steps.Settle(game.steps.Deployment,false,game.steps.Incline,game.steps.Reach);
            Physics.SyncTransforms();
            return false;
        }

        static void CheckMonkey(Expedition game,int world,bool hasRamp)
        {
            var ledger=game.Cells.Ledger;
            var tally=new SortedDictionary<string,int>();
            void Count(string what) { tally.TryGetValue(what,out int n); tally[what]=n+1; }
            string[] places={"orbit","nowhere","above the air","hover","fast","afloat","parked","upside down"};
            for(int round=0;round<32;round++)
            {
                string place=places[round%places.Length], last="";
                var random=new System.Random(7100+round);
                float Any(float low,float high) => low+(high-low)*(float)random.NextDouble();
                game.Walk.Release();
                game.Fall.End();
                Crossing(game,false);
                OceanWorld.World=world;
                game.damage.Service();
                Set(game,"Seat",Expedition.Station.Walking);
                Set(game,"Cruising",false);
                Set(game,"Holding",false);
                Field(game,"doorsLocked",false);
                var home=LandingSite.Current;
                OceanWorld.TryGround(home.East,home.North,out float ground);
                if(place is "orbit" or "nowhere" or "above the air")
                {
                    Outward(game);
                    if(place=="nowhere") game.Path.Thrust(new Vector3(0,14000,0));
                    if(place=="above the air") game.Path.Thrust(new Vector3(0,-1200,0));
                    typeof(Expedition).GetProperty("EngineOn").SetValue(game,true);
                    Set(game,"EngineSpool",1f);
                }
                else if(place=="parked")
                {
                    Set(game,"InOrbit",false);
                    game.Local.Park(home);
                    game.StopTurn(home.Pose);
                    Set(game,"GearDown",true);
                }
                else if(place=="afloat")
                {
                    var water=Sea();
                    Fly(game,water.east,water.north,1,Vector3.zero);
                    typeof(ProximityFlight).GetProperty("Active").SetValue(game.Local,false);
                    typeof(ProximityFlight).GetProperty("Offshore").SetValue(game.Local,true);
                }
                else
                {
                    Fly(game,home.East,home.North,ground+(place=="hover"?9:1400),new Vector3(0,0,place=="fast"?180:0));
                    if(place=="upside down") game.StopTurn(Quaternion.Euler(0,0,180));
                    Set(game,place=="fast"?"Cruising":"Holding",true);
                    Field(game,"cruiseSpeed",180f);
                }
                Doors(game,false,false);
                game.Atmosphere.Reset((float)ShipAir.Standard,100);
                foreach(var vehicle in game.Vehicles) vehicle.Return();
                ledger.Clear();
                // Every third time the hands hold a fuel cell instead of a case.
                bool heavy=hasRamp && round%3==2;
                game.Manifest.Restore(heavy?new[]{Case(0,FreightStage.Secured)}:hasRamp?new[]{Case(0,FreightStage.Secured),Case(1,FreightStage.Carried)}:new[]{Case(0,FreightStage.Carried)},500);
                if(hasRamp)
                {
                    game.Cells.Join(true);
                    ledger.Equip(0,1);
                    var spare=ledger.At(CellPlace.Dock,0,1);
                    ledger.Take(spare.Id,spare.Revision,0);
                    if(!heavy) ledger.SetDown(spare.Id,spare.Revision,0,new FuelCell { Place=CellPlace.Deck, Position=new Vector3(-1.2f,.12f,-4) });
                }
                int cells=ledger.All.Count;
                Ashore(game,random.Next(2)==0 || !hasRamp?AtHatch:InHold);
                string wound=null;
                void Watch()
                {
                    var feet=game.transform.position;
                    if(game.Lost) wound??="lost";
                    if(!(feet.sqrMagnitude<14000f*14000f)) wound??=$"the pilot is at {feet}";
                    if(ledger.All.Count!=cells || !CellLedger.Valid(ledger.All)) wound??="the fuel cells do not add up";
                    if(hasRamp && game.Manifest[0]?.Stage!=FreightStage.Secured) wound??="the racked case is gone";
                    if(game.Seat==Expedition.Station.Walking && !game.ChangingSeat)
                    {
                        Call(game,"Focus");
                        if((game.Fall.Active || game.Walk.Left) && game.Prompt.Length==0) wound??="nobody offers a way back";
                    }
                    if(game.InOrbit && game.CargoRamp?.Aperture>.9f && game.Atmosphere.Pressure(Room.Cargo)>30 && !game.CargoRamp.Moving) wound??=$"air in an open hold, {game.Atmosphere.Pressure(Room.Cargo):F0} kPa";
                    if(wound!=null) wound+=$" after {last} at {feet:F1}, {game.Seat}, line {game.Walk.Line.On}, {game.Walk.State}, {game.Fall.State}, \"{Said(game)}\"";
                }
                for(int step=0;step<26 && wound==null;step++)
                {
                    var walk=Vector3.zero;
                    bool crouch=false;
                    float wait=Any(.05f,1.3f);
                    // A field that has just been asked for lets go of the seat first.
                    Field(game,"suitSeconds",600d);
                    int what=random.Next(16);
                    // Whoever has fallen off thinks of E sooner or later.
                    if((game.Fall.Active || game.Walk.Left) && random.Next(3)==0) what=8;
                    switch(what)
                    {
                        case 0: case 1: last="hatch"; if(!game.Outside) Call(game,"ToggleHatch",false); break;
                        case 2: case 3: last="stern"; if(hasRamp) game.ToggleCargoRamp(); break;
                        case 4: last="G"; AtTheHelm(game,()=>game.HelmAction("Ramp")); break;
                        case 5: last="seal"; AtTheHelm(game,()=>game.SealDoors()); break;
                        case 6: last="J";
                            if(game.InOrbit) AtTheHelm(game,()=>
                            {
                                game.Route.Observe(game.Path,game.Attitude);
                                if(!game.Route.Active && game.Route.Target.sqrMagnitude>.5f) game.StopTurn(Quaternion.LookRotation(game.Route.Target));
                                game.HelmAction("Jump");
                                if(game.Route.Active) Count("warps");
                            });
                            break;
                        case 7: last="Z"; game.SendOn(); break;
                        case 8: last="E"; Call(game,"Focus"); if(game.Fall.Active || game.Walk.Left) { ReturnToShip(game); Count("returns"); } break;
                        case 9: last="to the hatch"; if(!game.Outside && game.Seat==Expedition.Station.Walking) { Put(game,AtHatch); game.Feet.Reset(); } break;
                        case 10: last="to the hold"; if(hasRamp && !game.Outside && game.Seat==Expedition.Station.Walking) { Put(game,InHold); game.Feet.Reset(); } break;
                        case 14: case 15: last="over the edge";
                            if(game.Outside || game.Seat!=Expedition.Station.Walking || game.ChangingSeat) break;
                            bool aft=game.CargoRamp?.Open==true;
                            if(!aft && game.HatchAperture<1) break;
                            Put(game,aft?game.CargoRamp.Tip+Vector3.up*.05f:game.steps.RampTip+Vector3.up*.05f);
                            game.Feet.Reset();
                            game.Face(aft?180:90);
                            walk=Vector3.forward;
                            wait=2;
                            break;
                        case 11: last="a seat";
                            if(game.Seat!=Expedition.Station.Walking || game.Outside || game.ChangingSeat) break;
                            Call(game,"SetStation",Expedition.Station.Helm);
                            Live(game,wait,until:()=>StepsFollow(game));
                            Call(game,"SetStation",Expedition.Station.Walking);
                            break;
                        case 12: last="the Drover";
                            if(!hasRamp || !game.CargoRamp.Open || !game.Drover.Docked) break;
                            game.Drover.Root.position=new Vector3(0,game.Drover.Root.position.y,-9.2f);
                            Physics.SyncTransforms();
                            Count("vehicles on the ramp");
                            break;
                        default:
                            last="walk";
                            game.Face(random.Next(3) switch { 0=>90, 1=>180, _=>Any(-180,180) });
                            walk=Vector3.forward;
                            crouch=random.Next(4)==0;
                            wait*=2.5f;
                            break;
                    }
                    Live(game,wait,walk,crouch,()=>StepsFollow(game));
                    if(game.Fall.Active) Count("falls");
                    if(game.Walk.Floating) Count("floats");
                    if(game.Route.Active && game.DoorOpen) Count("open warps");
                    Watch();
                    if(step%9==8)
                    {
                        var saved=Kept(game);
                        if(!saved.Valid() || !JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(saved)).Valid()) wound??="a save that does not load after "+last;
                    }
                }
                // Whatever has happened, everybody comes home and the ship is whole again.
                if(wound==null)
                {
                    last="the way home";
                    if(game.Route.Active) AtTheHelm(game,()=>game.HelmAction("Jump"));
                    if(game.Fall.Active || game.Walk.Left) ReturnToShip(game);
                    for(float t=0;t<90 && game.Walk.Floating;t+=Tick) { game.Walk.Steer(Vector3.zero,true); game.Walk.Tick(Tick); Call(game,"TickSpaceDoor",Tick); StepsFollow(game); Physics.SyncTransforms(); }
                    if(game.Walk.Floating) wound=$"the line does not bring them in from {game.Walk.Position:F1}, {game.Walk.State}, {game.Walk.Line.On}";
                    if(game.Fall.Active) ReturnToShip(game);
                    if(game.Outside) Ashore(game,new Vector3(0,.05f,3));
                    else Put(game,new Vector3(0,.05f,3));
                    Live(game,.6f);
                    // One that stands on the ramp keeps it open until it is winched in.
                    Call(game,"Winch");
                    AtTheHelm(game,()=>{ if(!game.SealDoors()) wound??="the helm cannot shut the doors"; });
                    Live(game,75,until:()=>!game.DoorOpen && !game.OnSuit && game.Atmosphere.Pressure(Room.Cabin)>90 && (!hasRamp || game.Atmosphere.Pressure(Room.Cargo)>90));
                    if(wound==null && (game.DoorOpen || game.OnSuit) && !game.damage.CanPatch) wound="the ship does not fill with air again";
                    Watch();
                }
                Expect(wound==null,$"round {round}, {place}: {wound??"nothing breaks"}");
            }
            Debug.Log("Monkey: "+string.Join(", ",tally));
            Expect(tally.ContainsKey("falls") && tally.ContainsKey("floats") && tally.ContainsKey("open warps") && tally.ContainsKey("returns"),"it went everywhere it should");
            Crossing(game,false);
            game.Walk.Release();
            game.Fall.End();
        }

        // The last save before somebody suffocates in an open ship must not kill them again.
        static void CheckLastBreath(Expedition game,JourneyRecord whole)
        {
            Doors(game,false,false);
            var state=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(whole));
            state.Suit=3;
            state.Oxygen=0;
            game.Atmosphere.Reset(0,0);
            state.Air=game.Atmosphere.Capture();
            Expect(state.Valid(),"three seconds of air in an empty ship are a sound save");
            Ashore(game,new Vector3(0,.05f,3));
            game.RestoreJourney(state);
            Put(game,new Vector3(0,.05f,3));
            // The spare bottle is empty as well, or it would open and hide this.
            while(game.Pack.Draw(600)>0) {}
            bool died=false;
            for(float t=0;t<60 && !died && (t==0 || game.OnSuit);t+=Tick) { game.LifeSupport(Tick); died=game.Lost; }
            Expect(!died && !game.OnSuit,$"Continue leaves time for the cabin to fill, {game.SuitSeconds:F0} s left, {game.Atmosphere.Pressure(Room.Cabin):F0} kPa");
            Expect(game.Cells.Ledger.All.Count==(whole.Cells?.Length??0) || whole.Cells==null,"and brings back what was saved");
        }
    }
}
#endif
