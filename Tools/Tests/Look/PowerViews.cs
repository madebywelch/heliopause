#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // The yard, the cables and the ship on the end of one, on real ground.
    // HELIOPAUSE_LOOK_VIEWS=power renders every picture. power-play carries the
    // plug with real keys, feeds the home, revives the ship and flies away.
    public static partial class HomeViews
    {
        // On whichever side the ship under test has it, and so many metres before it.
        static PowerPort.Socket Port => game.Hull.Port;
        static Vector3 Before(float metres) => new(Port.Seat.x+Mathf.Sign(Port.Seat.x)*metres,0,Port.Seat.z);

        static double Charge(HomeSite site) => site.Power.Batteries.Sum(b=>b.Charge);

        // The nearest place to a wish that the ledger takes, on the ground.
        static bool Stand(HomeSite site,HomeKind kind,Vector3 wish,float yaw,out ushort id,float range=9)
        {
            id=0;
            for(int i=0;i<260;i++)
            {
                float r=range*Mathf.Sqrt(i/260f), a=i*2.399963f;
                var p=wish+new Vector3(Mathf.Sin(a)*r,0,Mathf.Cos(a)*r);
                site.Plan(p,out double e,out double n);
                if(!game.Home.Ground(OceanWorld.World,e,n,out float y)) continue;
                var spot=new HomeFitting { Kind=kind, Mount=HomeMount.Ground };
                spot.Set(new Vector3(p.x,y-site.Anchor.Level,p.z),yaw);
                var had=site.Fittings.Keys.ToHashSet();
                var no=Ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=kind, Spot=spot },Free,out _);
                if(no!=HomeRefusal.None) continue;
                id=site.Fittings.Keys.First(k=>!had.Contains(k));
                return true;
            }
            Debug.Log($"LOOK power no place for {kind} near {wish}");
            return false;
        }

        static Vector3 At(HomeSite site,HomeKind kind,int which=0) => site.Fittings.Values.Where(f=>f.Kind==kind).ElementAt(which).Position;

        // Two by two cells with air, light, a panel, two batteries and a dock,
        // on the port's side of the ship and within reach of its cable.
        static HomeSite Powered(float heading,bool clear=true)
        {
            if(clear) Clear();
            HomeAnchor anchor=default;
            float best=float.PositiveInfinity;
            for(int turn=0;turn<6;turn++)
                try
                {
                    var found=Find(2,2,2.4f,0,Mathf.Repeat(heading+turn*15,360),15,34);
                    var draft=new HomeSite { Anchor=found };
                    game.Home.Locate(draft,out var at,out var facing);
                    float d=(at+facing*new Vector3(1.5f,0,1.5f)-new Vector3(19*Mathf.Sign(Port.Seat.x),0,1)).magnitude;
                    if(d<best) (best,anchor)=(d,found);
                }
                catch(InvalidOperationException) {}
            if(anchor.Level==0) throw new InvalidOperationException("No ground for a powered home");
            HomeSite site=null;
            Room(ref site,anchor,0,1,0,1,new Dictionary<ushort,HomeKind>{ [K(1,0,0,2)]=HomeKind.Door, [K(0,0,0,2)]=HomeKind.Window, [K(0,1,0,1)]=HomeKind.Window, [K(2,1,0,1)]=HomeKind.Window });
            Fit(site,HomeKind.Lamp,new Vector3(1.5f,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Lamp,new Vector3(4.45f,2.3f,.9f),270,HomeMount.Wall);
            Fit(site,HomeKind.AirUnit,new Vector3(3.6f,0,4.2f),180,HomeMount.Floor);
            Fit(site,HomeKind.Battery,new Vector3(-.2f,0,4.2f),180,HomeMount.Floor);
            Fit(site,HomeKind.Battery,new Vector3(.75f,0,4.2f),180,HomeMount.Floor);
            Fit(site,HomeKind.Dock,new Vector3(2.1f,0,4.23f),180,HomeMount.Floor);
            Fit(site,HomeKind.Panel,new Vector3(4.45f,1.65f,-.3f),270,HomeMount.Wall);
            Ledger.Commit(new HomeEdit { Action=HomeAction.Name, Site=site.Id, Name="First Light" },Free,out _);
            return site;
        }

        static Vector3 PostWay(HomeSite site)
        {
            // Between the house and the port.
            var port=game.Home.Into(site,Port.Contact);
            var middle=new Vector3(1.5f,0,1.5f);
            var way=new Vector3(port.x-middle.x,0,port.z-middle.z);
            return middle+way.normalized*Mathf.Min(6.5f,way.magnitude*.5f);
        }

        static IEnumerator Heater()
        {
            Clear();
            HomeSite site=null;
            var anchor=Find(2,1,2.4f,heading:25);
            Room(ref site,anchor,0,1,0,0,new Dictionary<ushort,HomeKind>
            {
                [K(0,0,0,2)]=HomeKind.Window, [K(1,0,0,2)]=HomeKind.Door
            });
            ushort door=K(1,0,0,1);
            Must(ref site,anchor,HomeKind.Door,door);
            Fit(site,HomeKind.Battery,new Vector3(3,0,1.2f),180,HomeMount.Floor);
            Fit(site,HomeKind.Lamp,new Vector3(0,2.75f,0),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Heater,new Vector3(-1.45f,1.6f,-.85f),90,HomeMount.Wall);
            var heater=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Heater);
            var room=site.Facing(heater);
            var next=site.Air.Rooms.Single(g=>g!=room);
            var spot=HomePower.Spot(site);
            var day=WorldClimate.DayAt(spot.World,spot.Latitude,spot.Longitude,spot.Height,BinarySystem.Time);
            double sunset=BinarySystem.Time+day.Sunset;
            site.Clock(sunset,0);
            room.Celsius=next.Celsius=10;
            site.Air.Condition(30,10,0,1);
            Require(Math.Abs(room.Celsius-26)<.01 && next.Celsius==10,"only the heater room warms to 26 C");
            Fill(site,HomePower.Battery);
            site.Power.Settle(site,sunset+day.Length/2,0);
            Debug.Log(FormattableString.Invariant($"LOOK heater Vesper night {day.Length/7200:F2} h, {HomePower.Battery-Charge(site):F3} kWh, estimate {room.Night(day):F3}, room {room.Celsius:F2} C, next {next.Celsius:F2} C"));
            var saved=HomeCode.Temperatures(site);
            var guest=new HomeSite { Anchor=site.Anchor };
            foreach(var part in site.Parts) guest.Parts.Add(part.Key,part.Value);
            Require(HomeCode.Fittings(guest,HomeCode.Fittings(site)),"the guest reads the wall fitting");
            HomeLedger.Settle(guest);
            HomeCode.Temperatures(guest,saved);
            Require(guest.Facing(heater).Target==26 && Math.Abs(guest.Facing(heater).Celsius-room.Celsius)<.01,"guest and host agree on target and temperature");
            Fill(site,0);
            var load=new HomePower.Load { Heating=site.Air.Heating(5,0) };
            site.Power.Step(5,0,0,load);
            site.Air.Condition(5,0,0,site.Power.HeaterShare);
            Require(site.Power.HeaterShare==0 && room.Celsius<26,"the unpowered room cools");
            Require(room.HeatFault(0,0)=="No power" && next.HeatFault(0,0)==null,"only the heated room warns on a cut");
            double until=site.Air.SecondsToLimit(room,0,0,0), elapsed=0;
            while(room.Celsius>room.Limit && elapsed<60)
            {
                site.Air.Condition(.02,0,0,0);
                elapsed+=.02;
            }
            Require(Math.Abs(until-elapsed)<.4,"the countdown matches cooling at 50 Hz");
            Debug.Log($"LOOK heater warning {until:F2} s predicted, {elapsed:F2} s to {room.Limit} C");
            Require(room.HeatFault(0,1)=="Room cold","a cold room warns even with power restored");
            HomeCode.Temperatures(site,saved);
            Require(room.Target==26 && Math.Abs(room.Celsius-26)<.01,"the room holds 26 C overnight and reads back");
            void Toggle()
            {
                Ledger.Commit(new HomeEdit { Site=site.Id, Revision=site.Revision, Action=HomeAction.SetState,
                    Key=door, State=(byte)(site.Parts[door].State^HomePart.Open) },Free,out _);
            }
            Toggle();
            next.Celsius=10;
            site.Air.Condition(1,10,0,1);
            Require(next.Celsius>10 && room.Celsius<26,"an open door shares warmth");
            Toggle();
            HomeCode.Temperatures(site,saved);
            // Open the guest's porch to the outside, then remove and replace the partition.
            void Open(ushort key)
            {
                var part=guest.Parts[key];
                part.State|=HomePart.Open;
                guest.Parts[key]=part;
                guest.ThermalPlan();
            }
            Open(K(1,0,0,2));
            Require(guest.Facing(heater).HeatFault(10,1)==null,"the closed inner door protects the room");
            Open(door);
            Require(guest.Facing(heater).HeatFault(10,1)=="Leak via door","the warning follows the open porch");
            foreach(var gas in guest.Air.Rooms) gas.Celsius=26;
            guest.Parts.Remove(door);
            HomeLedger.Settle(guest);
            Require(guest.Air.Rooms.Count==1 && guest.Facing(heater).HeatFault(10,1)=="Open to outside","merged room vents directly");
            guest.Parts[door]=site.Parts[door];
            HomeLedger.Settle(guest);
            Require(guest.Air.Rooms.Count==2 && guest.Facing(heater).HeatFault(10,1)==null &&
                guest.Air.Rooms.Single(g=>g!=guest.Facing(heater)).HeatFault(10,0)==null,"split restores a silent porch");
            guest.Facing(heater).Loss=.2;
            Require(guest.Facing(heater).HeatFault(10,1)=="Heater too small","holding load exceeds heater rating");
            site.Clock(sunset,0);
            double pressure=room.Pressure;
            site.Power.Settle(site,sunset+day.Length/2,0);
            Require(room.HeatFault(0,1)=="Room cold" && room.Pressure==pressure,"an unpowered night leaves a cold warning and sealed air");
            HomeCode.Temperatures(site,saved);
            site.Clock(BinarySystem.Time,0);
            Stand(World(site,new Vector3(.6f,.05f,.6f)));
            yield return Settle(90);
            yield return View("power-heater",site,new Vector3(-.68f,1.6f,-.36f),new Vector3(-1.45f,1.58f,-1.2f),44,false);
        }

        static IEnumerator Cooler()
        {
            Clear();
            HomeSite site=null;
            var anchor=Find(2,1,2.4f,heading:25);
            Room(ref site,anchor,0,1,0,0,new Dictionary<ushort,HomeKind>
            {
                [K(0,0,0,2)]=HomeKind.Window, [K(1,0,0,2)]=HomeKind.Door
            });
            Fit(site,HomeKind.Battery,new Vector3(3,0,1.2f),180,HomeMount.Floor);
            Fit(site,HomeKind.Lamp,new Vector3(0,2.75f,0),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Cooler,new Vector3(-1.45f,1.6f,-.85f),90,HomeMount.Wall);
            var cooler=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Cooler);
            var room=site.Facing(cooler);
            Require(room.Cells==2 && room.Cooling && room.Target==8 && !room.Blocked,"two cells face a working cooler");

            var copy=new HomeSite { Anchor=anchor };
            foreach(var part in site.Parts) copy.Parts.Add(part.Key,part.Value);
            Require(HomeCode.Fittings(copy,HomeCode.Fittings(site)),"guest reads the cooler");
            void Add(ushort key,HomeKind kind) => copy.Parts.Add(key,new HomePart(key,kind));
            Add(K(-1,0),HomeKind.Deck);
            Add(K(-1,0,1),HomeKind.Roof);
            Add(K(-1,0,0,1),HomeKind.Wall);
            Add(K(-1,0,0,2),HomeKind.Wall);
            Add(K(-1,1,0,2),HomeKind.Wall);
            HomeLedger.Settle(copy);
            var blocked=copy.Facing(cooler);
            blocked.Celsius=8;
            copy.Air.Condition(10,12,1,1);
            Require(blocked.Blocked && blocked.Target==8 && blocked.Celsius>8 && copy.Air.Heating(10,12)==0,"enclosed outlet stops cooling and leaves passive gain");
            copy.Parts.Remove(K(-1,0,1));
            HomeLedger.Settle(copy);
            Require(!copy.Facing(cooler).Blocked && copy.Air.Heating(10,12)>0,"opening the outlet restarts cooling");

            room.Celsius=8;
            Fill(site,0);
            site.Power.Step(5,0,0,new HomePower.Load { Heating=site.Air.Heating(5,12) });
            site.Air.Condition(5,12,0,site.Power.HeaterShare);
            Require(site.Power.HeaterShare==0 && room.Celsius>8,"power loss stops cooling");
            Fill(site,HomePower.Battery);
            void Hold(float outside,int target)
            {
                room.Celsius=outside;
                for(int i=0;i<30;i++) site.Air.Condition(10,outside,0,1);
                double before=Charge(site);
                site.Power.Step(600,0,0,new HomePower.Load { Heating=site.Air.Heating(600,outside) });
                site.Air.Condition(600,outside,0,site.Power.HeaterShare);
                double kw=(before-Charge(site))*6;
                Require(Math.Abs(room.Celsius-target)<.001 && Math.Abs(kw-.01*(outside-target))<.0001 &&
                    Math.Abs(room.Exhaust(kw)-3*kw)<.0001,"cooler holds target on battery and rejects the heat outside");
                Debug.Log(FormattableString.Invariant($"LOOK cooler outside {outside:F3} C, room {room.Celsius:F3} C, draw {kw:F4} kW, exhaust {room.Exhaust(kw):F4} kW"));
            }
            Hold(12,8);
            Require(Ledger.Commit(new HomeEdit { Site=site.Id, Revision=site.Revision, Action=HomeAction.SetState,
                Fitting=cooler.Id, State=5 },Free,out _)==HomeRefusal.None,"set the cooler to 5 C");
            var spot=HomePower.Spot(site);
            var day=WorldClimate.DayAt(spot.World,spot.Latitude,spot.Longitude,spot.Height,BinarySystem.Time);
            Hold(day.At(day.Sunrise+day.Length/4),5);
            site.Clock(BinarySystem.Time,0);
            Stand(World(site,new Vector3(.3f,.05f,.4f)));
            yield return Settle(90);
            yield return View("power-cooler",site,new Vector3(-.31f,1.54f,.03f),new Vector3(-1.02f,1.51f,-1.28f),51,false);
        }

        static IEnumerator FurnaceCable()
        {
            var site=Powered(0);
            Fit(site,HomeKind.Furnace,new Vector3(.15f,0,1.95f),180,HomeMount.Floor);
            Fit(site,HomeKind.PowerPost,new Vector3(2,0,2.35f),180,HomeMount.Floor);
            place(new Vector3(9,0,9),0);
            yield return Settle(90);
            // The detached camera freezes the pilot's distance culling.
            Stand(World(site,new Vector3(3.65f,.05f,.45f)));
            yield return Settle(30);
            var view=game.Home.Of(site);
            Require(view.Feed==HomeField.FurnaceFeed.Cold,"no furnace lead on an empty bank");
            Fill(site,9);
            site.Find(HomeKind.Furnace,out var oven);
            Require(view.Stoves[oven.Id].model.ShellVisible,"furnace in sight before detaching");
            site.Lockers[oven.Id].Put(Stuff.Item(Matter.Quartz),12,0);
            yield return Settle(120);
            Require(view.Feed==HomeField.FurnaceFeed.Floor,"the bank feeds through the deck");
            yield return shot("power-furnace-floor",World(site,new Vector3(1.48f,1.46f,.34f)),World(site,new Vector3(.36f,.60f,1.88f)),51);

            site.Cable=new HomeCable { Carrier=-1, Ship=0, Lever=HomeLever.FromShip, Count=1 };
            view.Stale=true;
            yield return Settle(60);
            Require(view.Feed==HomeField.FurnaceFeed.Post,"the ship feeds through the post");
            double start=Time.realtimeSinceStartupAsDouble;
            yield return frames(60);
            Debug.Log($"LOOK furnace cable shared editor frame {(Time.realtimeSinceStartupAsDouble-start)*1000/60:F2} ms over 60 frames");
            yield return shot("power-furnace-cable",World(site,new Vector3(1.45f,1.56f,-.36f)),World(site,new Vector3(1.02f,.61f,2.1f)),49);
        }

        // No home, tripod or carried plug to make the ship draw its socket.
        static IEnumerator PumpCable()
        {
            Clear();
            Require(game.Hull==ShipType.Swift,"Swift on the ground");
            var point=Before(6);
            var hit=Physics.RaycastAll(point+Vector3.up*10,Vector3.down,30)
                .First(h=>GroundBed.Terrain(h.collider));
            var site=Perch.Capture(game,hit.point,Quaternion.Euler(0,-135,0));
            site.Pose=Quaternion.LookRotation(Vector3.ProjectOnPlane(site.Pose*Vector3.forward,Vector3.up));
            var drill=game.Drill;
            drill.Portable=new GroundPump
            {
                Set=true,Site=site,Surface=true,Intake=new Vector3(1.7f,0,.65f),
                Bed=new Pool { Kind=Pool.Oil,Seep=true,East=(int)Math.Round(site.East),North=(int)Math.Round(site.North) }
            };
            Require(game.Cutter.Cable(out drill.Lead),"pump reaches the free ship socket");
            drill.Portable.Plugged=true;
            yield return frames(50);
            Require(drill.Portable.Plugged && !Ledger.Sites.Any(),"pump stayed connected away from home");
            site.Locate(game,out var pose);
            var box=pose.position+pose.rotation*GroundPumpView.Socket;
            yield return shot("power-pump",box+pose.rotation*new Vector3(-.57f,.26f,-.52f),box-Vector3.up*.05f,38);
            var port=Port.Contact;
            yield return shot("power-pump-swift",port+new Vector3(-.76f,.11f,.69f),Port.CableEnd-Vector3.up*.1f,39);
            var middle=(pose.position+port)*.5f;
            yield return shot("power-pump-ground",middle+new Vector3(-.5f,1.65f,4.2f),middle-Vector3.up*.35f,52);
        }

        static IEnumerator Power()
        {
            BinarySystem.Reset(0);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            place(new Vector3(18,0,4),0);
            yield return frames(20);
            if(only is "power-look-down" or "power-socket-aim") { yield return PlugIn(); yield break; }
            if(only=="power-pump") { yield return PumpCable(); yield break; }
            if(only!="power" && (Wanted("power-shelter-dusk") || only=="power-shelter-lamp" || only.StartsWith("power-floor-"))) { yield return ShelterCell(); yield break; }
            if(only=="power-shelter-clips")
            {
                yield return ShelterCable(-1);
                yield return ShelterCable(1);
                yield break;
            }
            if(only is "power-shelter-cable" or "power-shelter-stow") { yield return ShelterCable(); yield break; }
            // It ends in the air, so it runs alone.
            if(only=="power-furnace-cable") { yield return FurnaceCable(); yield break; }
            if(only=="power-cooler") { yield return Cooler(); yield break; }
            if(only=="power-heater") { yield return Heater(); yield break; }
            if(only is "power-play" or "power-sleeves") { yield return PlugIn(); yield break; }
            if(only.StartsWith("power-craft")) { yield return Craft(); yield break; }
            if(only.StartsWith("power-slings")) { yield return Slung(); yield break; }
            if(only.StartsWith("power-loads")) { yield return Loads(); yield break; }
            if(only.StartsWith("power-first")) { yield return First(); yield break; }
            if(only.StartsWith("power-journey")) { yield return Settler(); yield break; }
            place(new Vector3(18,0,4),0);
            clock(dusk());
            yield return frames(20);
            var low=game.Sun.Direction;
            float heading=Mathf.Repeat(Mathf.Round(Mathf.Atan2(low.x,low.z)*Mathf.Rad2Deg/5)*5+90,360);
            var site=Powered(heading);
            var post=PostWay(site);
            var port=game.Home.Into(site,Port.Contact);
            Stand(site,HomeKind.PowerPost,post,Mathf.Round(Mathf.Atan2(port.x-post.x,port.z-post.z)*Mathf.Rad2Deg/15)*15,out _,6);
            // Panels on the sunny side, the mast behind the house.
            Stand(site,HomeKind.Solar,new Vector3(-7.5f,0,-1.5f),0,out _);
            Stand(site,HomeKind.Solar,new Vector3(-8,0,3.5f),0,out _);
            Stand(site,HomeKind.Turbine,new Vector3(3,0,12),0,out var mast);
            Ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=HomeKind.Solar, Spot=Roof(new Vector3(0,3,3)) },Free,out _);
            Fill(site,7.4);
            // Two cells from the ship's dock.
            foreach(int socket in new[]{0,1})
                if(game.Cells.Ledger.At(CellPlace.Dock,0,socket) is FuelCell cell && game.Cells.Ledger.Take(cell.Id,cell.Revision,0))
                {
                    var held=game.Cells.Ledger.Held(0);
                    held.Charge=socket==0?4.8:1.9;
                    Require(game.Cells.Ledger.Fit(held.Id,held.Revision,0,CellPlace.Home,-1,site.Slot(socket)),"a cell fits the dock at home");
                }
            place(World(site,new Vector3(1.5f,0,-7)),0);
            for(int i=0;i<500;i++) site.Air.Step(.25,94,Array.Empty<HomeAir.Door>(),1);
            yield return Settle(150);
            var now=site.Power.Now;
            Debug.Log(FormattableString.Invariant($"LOOK power dusk sun {now.Sun:F2} wind {now.Wind:F2} air {now.Air:F2} lights {now.Lights:F2} store {site.Power.Stored:F1} wind speed {game.Home.Of(site).Sky.Speed:F1} cover {game.Home.Of(site).Sky.Cover:F2}"));
            if(Wanted("power-cost"))
            {
                double Spent(Action run)
                {
                    run();
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    for(int i=0;i<300;i++) run();
                    return watch.Elapsed.TotalMilliseconds/300;
                }
                Debug.Log(FormattableString.Invariant($"LOOK power-cost tick {Spent(()=>game.Home.Tick(1/60f)):F3} ms, draw {Spent(game.Home.Draw):F3} ms, board {Spent(game.Board.Draw):F3} ms, one look at the sky {Spent(()=>new HomeSky(HomePower.Spot(site),100,500)):F4} ms"));
            }
            var solar=At(site,HomeKind.Solar);
            var out1=(solar-new Vector3(1.5f,solar.y,1.5f)).normalized;
            var toSun=Quaternion.Euler(0,-site.Anchor.Heading,0)*new Vector3(low.x,0,low.z).normalized;
            // Eyes on the ground at a person's height.
            static Vector3 Flat(Vector3 p) => new(p.x,0,p.z);
            yield return View("power-solar-dusk",site,Flat(solar+toSun*3.4f+Quaternion.Euler(0,90,0)*toSun*2.6f),solar+Vector3.up*1.25f+new Vector3(1.0f,0,.6f),52);
            yield return View("power-solar-back",site,Flat(solar-toSun*2.6f+Quaternion.Euler(0,-70,0)*toSun*2),solar+Vector3.up*1.1f,48);
            var tower=site.Fittings.TryGetValue(mast,out var m)?m.Position:new Vector3(3,0,12);
            yield return View("power-turbine",site,Flat(tower+toSun*6+Quaternion.Euler(0,90,0)*toSun*3),tower+Vector3.up*2.7f,60);
            yield return View("power-yard-cables",site,Flat(Vector3.Lerp(solar,new Vector3(-1.5f,0,solar.z),.5f)+new Vector3(-.6f,0,-3.6f)),new Vector3((solar.x-1.5f)*.5f,solar.y+.1f,solar.z+.4f),66);
            yield return View("power-home-dusk",site,new Vector3(-13,0,-10),new Vector3(2,1.7f,3),50);
            yield return View("power-inside",site,new Vector3(3.4f,1.62f,-.7f),new Vector3(.9f,.95f,4.2f),60,false);
            yield return View("power-dock",site,new Vector3(2.1f,1.5f,2.1f),new Vector3(2.0f,.8f,4.2f),50,false);
            yield return View("power-board",site,new Vector3(3.83f,1.67f,-.16f),new Vector3(4.45f,1.65f,-.3f),42,false);
            game.Board.Next();
            yield return View("power-board-sources",site,new Vector3(3.83f,1.67f,-.16f),new Vector3(4.45f,1.65f,-.3f),42,false);
            game.Board.Next();
            yield return View("power-board-ship",site,new Vector3(3.83f,1.67f,-.16f),new Vector3(4.45f,1.65f,-.3f),42,false);
            game.Board.Next();

            if(Wanted("power-board-forecast"))
            {
                yield return frames(32);
                yield return View("power-board-forecast",site,new Vector3(3.83f,1.67f,-.16f),new Vector3(4.45f,1.65f,-.3f),42,false);
            }
            while(game.Board.Page!=0) game.Board.Next();

            if(Wanted("power-port") || Wanted("power-umbilical") || Wanted("power-console") || Wanted("power-port-open") || Wanted("power-post"))
            {
                var hull=Port.Seat+Port.Facing*new Vector3(-.55f,.35f,1.35f);
                if(Wanted("power-port")) yield return shot("power-port",hull,Port.Seat,40);
                if(Wanted("power-port-far")) yield return shot("power-port-far",new Vector3(10.5f,-.45f,2.2f),new Vector3(4,-.4f,-2.6f),44);
                site.Cable=new HomeCable { Carrier=-1, Ship=0, Lever=HomeLever.FromShip, Count=1 };
                place(new Vector3(9,0,9),0);
                game.Home.Of(site).Stale=true;
                yield return Settle(60);
                Debug.Log(FormattableString.Invariant($"LOOK power cabled {site.Cable.Plugged} ship {site.Power.Now.Ship:F1} kW, home {site.Power.Stored:F2} kWh, speed {game.PilotSpeed:F2}, port {game.Home.Into(site,Port.Contact):F1} post {At(site,HomeKind.PowerPost):F1}"));
                Require(site.Cable.Plugged,"the port reaches the post");
                yield return shot("power-port-open",hull+Port.Facing*new Vector3(-.3f,.1f,.35f),Port.Seat+Port.Facing*new Vector3(0,-.15f,.15f),44);
                var mid=World(site,At(site,HomeKind.PowerPost));
                var side=Vector3.Cross(Vector3.up,(Port.Seat-mid).normalized);
                var from=Vector3.Lerp(mid,Port.Seat,-.12f)+side*2.6f;
                if(Wanted("power-umbilical"))
                {
                    if(Physics.Raycast(from+Vector3.up*8,Vector3.down,out var floor,40)) from=floor.point+Vector3.up*1.75f;
                    yield return shot("power-umbilical",from,Vector3.Lerp(mid,Port.Seat,.62f)+Vector3.down*.1f,62);
                }
                var stand=At(site,HomeKind.PowerPost);
                site.Find(HomeKind.PowerPost,out var column);
                yield return View("power-post",site,stand+column.Rotation*new Vector3(.75f,1.45f,1.6f),stand+new Vector3(0,.68f,0),48,false);
                if(Wanted("power-console"))
                {
                    for(int i=0;i<30;i++) yield return frames(1);
                    var console=GameObject.Find("Reactor console").transform;
                    yield return shot("power-console",console.position-console.forward*.82f+Vector3.up*.05f,console.position,44);
                }
                Ledger.Release(site,CableEnd.None);
            }
            if(Wanted("power-night-battery") || Wanted("power-night") || Wanted("power-board-night"))
            {
                BinarySystem.Reset(Dark());
                Fill(site,4.4);
                yield return Settle(90);
                Fill(site,4.4);
                site.Fittings.Values.ToList().ForEach(f=>{ if(f.Kind==HomeKind.Lamp && f.Mount==HomeMount.Ceiling) { f.State=0; site.Fittings[f.Id]=f; } });
                game.Home.Of(site).Stale=true;
                yield return Settle(30);
                Debug.Log(FormattableString.Invariant($"LOOK power night \"{game.Board.Line}\" sun {site.Power.Now.Sun:F2} wind {site.Power.Now.Wind:F2} draining {site.Power.Now.Draining:F2}"));
                yield return View("power-night-battery",site,new Vector3(1.5f,1.35f,2.3f),new Vector3(.35f,.75f,4.2f),52,false);
                yield return View("power-night",site,new Vector3(-9,0,-8),new Vector3(2.5f,1.6f,2),50);
                yield return View("power-board-night",site,new Vector3(3.83f,1.67f,-.16f),new Vector3(4.45f,1.65f,-.3f),42,false);
            }
            if(Wanted("power-turbine-storm"))
            {
                BinarySystem.Reset(0);
                game.weather.DebugPanel.Set(game,WeatherPreset.Squall);
                yield return Settle(420);
                var sky=game.Home.Of(site).Sky;
                bool stopped=(site.Fittings[mast].State&HomeFitting.Stopped)!=0;
                Debug.Log(FormattableString.Invariant($"LOOK power storm wind {sky.Speed:F1} m/s stopped {stopped} made {site.Power.Now.Wind:F2} kW, sun {site.Power.Now.Sun:F2}"));
                yield return View("power-turbine-storm",site,Flat(tower+toSun*6+Quaternion.Euler(0,90,0)*toSun*3),tower+Vector3.up*2.7f,60);
                game.Board.Next();
                yield return View("power-board-storm",site,new Vector3(3.83f,1.67f,-.16f),new Vector3(4.45f,1.65f,-.3f),42,false);
                while(game.Board.Page!=0) game.Board.Next();
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            }
            if(Wanted("power-board-empty"))
            {
                BinarySystem.Reset(Dark());
                foreach(var f in site.Fittings.Values.Where(f=>f.Kind is HomeKind.Turbine or HomeKind.Solar).ToArray()) site.Fittings.Remove(f.Id);
                foreach(var c in game.Cells.Ledger.All) if(c.Place==CellPlace.Home) c.Charge=0;
                site.Power.Follow(site);
                yield return Settle(10);
                Fill(site,0);
                yield return Settle(80);
                Debug.Log($"LOOK power empty \"{game.Board.Line}\" share {site.Power.Share:F2} dark {site.Power.Dark}");
                Require(site.Power.Dark && site.Power.Share<.01f && game.Board.Line=="" && HomeBoard.PanelPrompt(site).StartsWith("No power"),
                    "the panel goes blank and the hand explains why");
                float held=(float)site.Air.Rooms[0].Oxygen;
                yield return frames(60);
                Require(site.Air.Rooms[0].Oxygen>=held-.01f,"its closed air holds");
                yield return View("power-board-empty",site,new Vector3(3.83f,1.67f,-.16f),new Vector3(4.45f,1.65f,-.3f),42,false);
                yield return View("power-inside-empty",site,new Vector3(3.4f,1.62f,-.7f),new Vector3(.9f,.95f,4.2f),60,false);
            }
            if(Wanted("power-ghost")) yield return PowerGhosts(site);
            if(Wanted("power-shelter-cell")) yield return ShelterCell();
            Clear();
            yield return frames(5);
        }

        // The ship cable from the shelter's socket past its door, where the first
        // journey of hp-59ae2 has it: the door looks to Swift's right, so the line crosses the steps.
        static IEnumerator ShelterCable(int shipSide=0)
        {
            Clear();
            HomeAnchor anchor=default;
            float best=float.PositiveInfinity;
            bool stow=only=="power-shelter-stow";
            var wish=new Vector3(2.6f,0,stow?38:9.9f);
            float heading=0;
            for(int h=0;h<360;h+=5)
            {
                game.Home.Locate(new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World, Heading=h } },out _,out var turn);
                var facing=shipSide==0 ? Vector3.right : Quaternion.Euler(0,shipSide*55,0)*(Port.Contact-wish).normalized;
                float face=Vector3.Dot(turn*Vector3.back,facing);
                if(face>best || best==float.PositiveInfinity) (best,heading)=(face,h);
            }
            best=float.PositiveInfinity;
            for(float x=0;x<=6;x+=.5f) for(float z=stow?35:8;z<=(stow?44:15);z+=.5f)
            {
                var p=new Vector3(x,0,z);
                float away=(p-wish).magnitude;
                if(away>=best) continue;
                var flat=game.Rotation*p;
                var draft=new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius+flat.x,
                    North=game.SurfaceAngle*OceanWorld.Radius+flat.z, Heading=heading } };
                if(!HomeLedger.Relief(draft,HomeShape.Origin,game.Home,out float low,out float high) || high-low>1.2f) continue;
                draft.Anchor.Level=high+.18f;
                if(game.Home.Blocked(draft,HomeShape.Origin,HomeKind.FieldFloor)!=HomeRefusal.None) continue;
                (best,anchor)=(away,draft.Anchor);
            }
            Require(anchor.Level!=0,"ground for a shelter beside Swift");
            Require(Ledger.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor, Anchor=anchor, Amount=2|3<<2 },Free,out var tent)==HomeRefusal.None,"a shelter beside Swift");
            if(shipSide!=0)
            {
                var door=tent.Parts.Values.First(p=>p.Kind==HomeKind.FieldDoor);
                Require(Ledger.Commit(new HomeEdit { Action=HomeAction.SetState, Site=tent.Id, Revision=tent.Revision,
                    Key=door.Key, State=HomePart.Open },Free,out _)==HomeRefusal.None,"open shelter door");
            }
            if(stow)
            {
                StartQuestViews();
                game.QuestPin=Quest.Room;
                int world=OceanWorld.World;
                game.Map.Follow(game,world,game.Map.AddPlace(world,game.Latitude,game.SurfaceAngle,"Swift",PlaceKind.Ship));
                place(World(tent,new Vector3(-1.2f,0,-5)),0);
                yield return Settle(120);
                tent.Cable=new HomeCable { Carrier=0, Ship=-1 };
                yield return Aim(World(tent,new Vector3(0,1.1f,-1.5f)));
                yield return frames(20);
                keepsake(only);
                yield break;
            }
            tent.Cable=new HomeCable { Carrier=-1, Ship=0, Lever=HomeLever.FromShip, Count=1 };
            game.Home.Of(tent).Stale=true;
            place(World(tent,new Vector3(-1.5f,0,-5)),0);
            yield return Settle(120);
            Require(tent.Cable.Plugged,"Swift feeds the shelter");
            if(shipSide!=0)
            {
                var end=game.Home.Into(tent,Port.CableEnd);
                var label=end.x<0?"swift-left":"swift-right";
                Debug.Log($"LOOK {label} local ship socket {end}, cable {game.Home.Of(tent).Cord?.Bounds}");
                yield return shot(label,World(tent,new Vector3(1.32f,1.46f,-4.1f)),World(tent,new Vector3(.16f,.84f,-1.52f)),49);
                yield break;
            }
            yield return shot("power-shelter-cable",World(tent,new Vector3(-1.46f,1.67f,-4.7f)),World(tent,new Vector3(.35f,.55f,-1.5f)),60);
            yield return shot("power-shelter-cable-plug",World(tent,new Vector3(2.2f,1.5f,-3.1f)),World(tent,new Vector3(.3f,.35f,-1.7f)),55);
            yield return shot("power-shelter-cable-ship",World(tent,new Vector3(1.5f,1.9f,-6.5f)),Vector3.Lerp(World(tent,new Vector3(0,.4f,-1.5f)),Port.Seat,.45f),66);
        }

        // The one socket of a shelter, beside its door.
        static IEnumerator ShelterCell()
        {
            Clear();
            game.Cells.Ledger.Orphan(_=>false);
            bool atDusk=only!="power" && Wanted("power-shelter-dusk");
            BinarySystem.Reset(only=="power-shelter-lamp"?Dark():atDusk?dusk():0);
            var anchor=Find(1,1,1.2f,0,25);
            Require(Ledger.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor, Anchor=anchor, Amount=2|3<<2 },Free,out var tent)==HomeRefusal.None,"a shelter");
            place(World(tent,new Vector3(0,0,-5.5f)),25);
            yield return Settle(300);
            int slot=tent.Slot(HomeShape.Socket(tent.Parts[K(0,0,0,2)].State));
            var eye=new Vector3(-1,1.6f,1.1f);
            var floor=new Vector3(.28f,.18f,-1.1f);
            if(only.StartsWith("power-floor-") && Wanted("power-floor-day"))
            {
                HomeEdit Door(byte state) => new() { Action=HomeAction.SetState, Site=tent.Id, Revision=tent.Revision,
                    Key=K(0,0,0,2), State=state };
                Require(Ledger.Commit(Door(HomePart.Open),Free,out _)==HomeRefusal.None,"open for daylight");
                yield return Hurry(2);
                yield return View("power-floor-day",tent,eye,floor,62,false);
                Require(Ledger.Commit(Door(0),Free,out _)==HomeRefusal.None,"close for lamplight");
                if(!Wanted("power-floor-lamp")) yield break;
            }
            yield return View("power-shelter-empty",tent,new Vector3(.2f,1.5f,.9f),new Vector3(.8f,.9f,-1.3f),56,false);
            game.Cells.Ledger.Issue(0);
            var cell=game.Cells.Ledger.All.First(c=>c.Place is CellPlace.Dock or CellPlace.Bay);
            Require(game.Cells.Ledger.Take(cell.Id,cell.Revision,0) && game.Cells.Ledger.Held(0) is FuelCell held && game.Cells.Ledger.Fit(held.Id,held.Revision,0,CellPlace.Home,-1,slot),"its door takes a cell");
            yield return Settle(90);
            Require(tent.Power.Cells.Count==1 && tent.Power.Capacity>=FuelCell.Capacity,"and runs on it");
            if(atDusk)
            {
                Require(!tent.Power.Dark,"the shelter lamps are on");
                yield return View("power-shelter-dusk",tent,new Vector3(-2.4f,0,-6),new Vector3(0,1.32f,-1),47);
                if(!Wanted("power-floor-lamp")) yield break;
            }
            if(only!="power" && Wanted("power-floor-lamp"))
            {
                BinarySystem.Reset(Dark());
                yield return Settle(90);
                Require(!tent.Power.Dark,"the shelter lamps are on");
                yield return View("power-floor-lamp",tent,eye,floor,62,false);
                yield break;
            }
            if(only=="power-shelter-lamp")
            {
                Require(!tent.Power.Dark,"the shelter lamps are on");
                yield return View(only,tent,new Vector3(-1,1.62f,1.1f),new Vector3(.7f,1.2f,-1.3f),70,false);
                yield break;
            }
            yield return View("power-shelter-cell",tent,new Vector3(.2f,1.5f,.9f),new Vector3(.8f,.9f,-1.3f),56,false);
            Stand(World(tent,new Vector3(.75f,.05f,.2f)));
            yield return Settle(10);
            Require(game.Home.Seat(slot,out _,out var seat),"the socket is found");
            yield return Aim(World(tent,seat.position));
            Require(game.Prompt.StartsWith("E   Release fuel cell"),"E takes it out again, "+game.Prompt);
            yield return Tap(Key.E);
            yield return frames(60);
            Require(game.Cells.Held!=null && tent.Power.Cells.Count==0,"and into the hand");
            yield return Aim(World(tent,seat.position));
            Require(game.Prompt.StartsWith("E   Dock fuel cell"),"and back, "+game.Prompt);
            yield return Tap(Key.E);
            yield return frames(60);
            Require(game.Cells.Held==null && tent.Power.Cells.Count==1,"in one movement");
        }

        static HomeFitting Roof(Vector3 at)
        {
            var spot=new HomeFitting { Kind=HomeKind.Solar, Mount=HomeMount.Floor };
            spot.Set(at,0);
            return spot;
        }

        static IEnumerator PowerGhosts(HomeSite site)
        {
            BinarySystem.Reset(0);
            Clear();
            yield return frames(3);
            var home=Powered(site.Anchor.Heading);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            place(World(home,new Vector3(-7,0,-3)),0);
            yield return Settle(60);
            yield return HoldCase(HomeKind.Solar);
            for(int i=0;i<40 && !game.Build.Ready;i++)
            {
                float a=i*2.4f, r=1+i*.09f;
                yield return Aim(World(home,new Vector3(-9.5f+Mathf.Sin(a)*r,-.8f,-.5f+Mathf.Cos(a)*r)));
                yield return frames(12);
            }
            Debug.Log($"LOOK power ghost {game.Build.Why} \"{game.Build.Note}\"");
            Require(game.Build.Ready && game.Build.Note.Contains("average, next 12 h"),"the card tells what the place gives");
            yield return hold("power-ghost");
            game.Pack.Stow();
            hud.enabled=false;
        }

        static IEnumerator DeckPlug(HomeSite site)
        {
            var post=new Vector3(0,0,3);
            Fit(site,HomeKind.PowerPost,post,0,HomeMount.Floor);
            Fit(site,HomeKind.Battery,new Vector3(0,0,0),0,HomeMount.Floor);
            yield return Settle(60);
            Stand(World(site,post+Vector3.forward*1.5f));
            game.Feet.Reset();
            yield return frames(15);
            yield return Aim(World(site,post+Vector3.up*.55f));
            Require(site.Find(HomeKind.PowerPost,out var column) && game.CanTakeCable(site,column),"deck post offers its cable: "+game.Prompt);
            yield return Tap(Key.E);
            Require(game.Home.Carried==site,"pilot holds the lead");
            yield return Aim(Port.Seat);
            bool matches=game.Prompt==Expedition.StepCloser("ship socket");
            Debug.Log($"LOOK plug approaching prompt={game.Prompt}");
            var port=game.Home.Into(site,Port.Contact);
            Stand(World(site,new Vector3(port.x-1.25f,0,port.z)));
            game.Feet.Reset();
            yield return frames(15);
            yield return Aim(Port.Seat);
            Require(game.CableReadyToConnect==site,"settled port: "+game.Prompt);
            var aim=typeof(Expedition).GetMethod("Aim",BindingFlags.Instance|BindingFlags.NonPublic);
            var active=typeof(ProximityFlight).GetProperty("Active");
            var velocity=typeof(ProximityFlight).GetProperty("Velocity");
            var original=game.Local.Velocity;
            void Reject(string label,HomeRefusal reason)
            {
                aim.Invoke(game,null);
                var refusal=game.Home.Ask(site,CableAsk.Connect);
                var feet=game.Home.Into(site,game.transform.position);
                var source=site.Fittings[column.Id].Position+Vector3.up*.505f+Vector3.forward*.09f;
                Debug.Log($"LOOK plug {label} hover={game.Hovering} speed={game.PilotSpeed:F3} cable={Vector3.Distance(port,source):F3} feet={Vector3.Distance(port,feet):F3} prompt={game.Prompt} host={HomeLedger.Explain(refusal)}");
                matches&=refusal==reason && game.Prompt==HomeLedger.Explain(refusal) && game.Home.Carried==site;
            }
            active.SetValue(game.Local,true);
            Reject("hover",HomeRefusal.Unsettled);
            active.SetValue(game.Local,false);
            velocity.SetValue(game.Local,Vector3.right*.4f);
            Reject("moving",HomeRefusal.Unsettled);
            velocity.SetValue(game.Local,original);
            var far=column;
            far.Set(port+Vector3.left*30.5f,0);
            site.Fittings[column.Id]=far;
            Reject("short",game.Hull==ShipType.Swift?HomeRefusal.SwiftTooFar:HomeRefusal.ShortCable);
            site.Fittings[column.Id]=column;
            // Keep the same sight line while the host sees the pilot farther away.
            var saved=game.transform.position;
            var eye=game.eyes.transform.position;
            game.transform.position+=Vector3.left*3;
            game.eyes.transform.position=eye;
            Reject("far",HomeRefusal.Reach);
            game.transform.position=saved;
            game.eyes.transform.position=eye;
            aim.Invoke(game,null);
            Require(game.CableReadyToConnect==site,"port is ready immediately: "+game.Prompt);
            yield return Tap(Key.E);
            Require(site.Cable.Plugged && site.Cable.Lever==HomeLever.FromShip,"E connects the lead");
            double before=site.Power.Stored;
            yield return frames(150);
            double gain=site.Power.Stored-before;
            Require(gain>0 && game.Home.ShipKW(0)>0,$"deck gained {gain:F4} kWh at {game.Home.ShipKW(0):F1} kW");
            yield return Aim(Port.Seat);
            Require(game.CanUnplugCable(site),"disconnect offered: "+game.Prompt);
            yield return Tap(Key.E);
            Require(game.Home.Carried==site && game.Home.ShipKW(0)==0,"E unplugs and stops power");
            Require(matches,"port prompts agree with host refusals");
        }

        // Out with the plug, in with the power, and away.
        static IEnumerator PlugIn()
        {
            var site=Powered(0);
            var post=PostWay(site);
            var port=game.Home.Into(site,Port.Contact);
            Require(Stand(site,HomeKind.PowerPost,post,Mathf.Round(Mathf.Atan2(port.x-post.x,port.z-post.z)*Mathf.Rad2Deg/15)*15,out var id,6),"the post finds ground");
            var column=site.Fittings[id];
            yield return Settle(60);
            Require(site.Power.Capacity==24 && site.Power.Stored<.01 && site.Power.Dark,"a new home stands dark");
            var front=World(site,column.Position+column.Rotation*new Vector3(0,0,1.35f));
            place(front,0);
            yield return Settle(20);
            yield return Aim(World(site,column.Position+new Vector3(0,.55f,0)));
            Require(game.CanTakeCable(site,column),"the post offers its cable, "+game.Prompt);
            yield return Tap(Key.E);
            Require(site.Cable.Carrier==0 && game.Home.Carried==site && game.Tools.Current==Inventory.Tool.None,"E takes the plug and the tools go away");
            if(only=="power-socket-aim")
            {
                var hud=game.GetComponent<Instruments>();
                hud.enabled=true;
                game.Settings.hud=game.Settings.markers=true;
                typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
                place(Before(1.65f),0);
                yield return Settle(30);
                yield return Aim(Port.Contact+Vector3.up*.45f+Vector3.forward*.4f);
                yield return hold("power-socket-aim");
                yield break;
            }
            if(only=="power-sleeves")
            {
                var toward=Port.Seat-game.transform.position;
                float yaw=Mathf.Atan2(toward.x,toward.z)*Mathf.Rad2Deg;
                face(yaw,80);
                yield return frames(55);
                for(int i=1;i<=12;i++) { face(yaw+i*4,80); yield return frames(1); }
                keepsake("sleeves-4-cable");
                yield break;
            }
            yield return Aim(World(site,column.Position+new Vector3(4,3,4)));
            yield return frames(6);
            Require(game.Prompt.Length<=40 && (game.Prompt.StartsWith("Ship socket ") || game.Prompt.StartsWith("Walk around Swift")),"the way to the port is shown, "+game.Prompt);
            if(only=="power-look-down")
            {
                // The held plug stays in sight, in front of the suit and off the dot.
                var toward=Port.Seat-game.transform.position;
                float yaw=Mathf.Atan2(toward.x,toward.z)*Mathf.Rad2Deg;
                foreach(int down in new[]{20,50,65,80})
                {
                    face(yaw,down);
                    yield return frames(40);
                    for(int i=1;i<=12;i++) { face(yaw+i*4,down); yield return frames(1); }
                    bool there=game.Home.End(site,out var tip,out _,out _);
                    Require(there && game.Home.Carried==site,"the plug stays in the hand");
                    var seen=game.eyes.WorldToViewportPoint(World(site,tip));
                    Debug.Log($"LOOK plug down={down} view={seen:F3}");
                    keepsake($"plug-{down}");
                    Require(seen.z>0 && seen.x is >0 and <1 && seen.y is >0 and <1,$"the plug is in view at {down} degrees, {seen:F3}");
                }
                yield break;
            }
            if(game.Hull==ShipType.Kestrel)
            {
                place(World(site,column.Position+new Vector3(-24,0,24)),0);
                yield return frames(4);
                Require(site.Cable.Lies && game.Home.Carried==null && game.Message=="Power cable lies on the ground",$"the overstretched cable drops, {game.Message}");
                place(front,0);
                yield return Settle(20);
                yield return Aim(World(site,column.Position+new Vector3(0,.55f,0)));
                yield return Tap(Key.E);
                Require(site.Cable.Free,"E winds the dropped cable back onto the reel");
                yield return Tap(Key.E);
                Require(game.Home.Carried==site,"and it can be taken again");
            }
            place(Before(5),0);
            yield return Settle(20);
            yield return Aim(Port.Seat+Vector3.up*.1f);
            yield return hold("power-hand");
            place(Before(1.35f),0);
            yield return Settle(20);
            yield return Aim(Port.Seat);
            Require(game.CableReadyToConnect==site,"the port takes it, "+game.Prompt);
            yield return Tap(Key.E);
            Require(site.Cable.Ship==0 && site.Cable.Lever==HomeLever.FromShip,"it connects and feeds the home at once");
            double pack=game.Power.Charge, before=site.Power.Stored;
            yield return frames(150);
            double gained=site.Power.Stored-before;
            Require(gained>.05 && game.Power.Draw>70,FormattableString.Invariant($"the batteries rise by {gained:F3} kWh in five seconds at {game.Home.ShipKW(0):F1} kW"));
            Require(!site.Power.Dark && site.Power.Share>.999f,"lamps and air are on");
            yield return hold("power-play");
            place(front,0);
            yield return Settle(20);
            yield return Aim(World(site,column.Position+new Vector3(0,.95f,0)));
            Require(game.Prompt.StartsWith("E   Switch off") && game.Prompt.EndsWith("The ship is charging your home"),"the lever says what it does and what happens now, "+game.Prompt);
            yield return Tap(Key.E);
            double still=site.Power.Batteries.Sum(b=>b.Charge);
            yield return frames(30);
            Require(site.Cable.Lever==HomeLever.Off && Charge(site)<=still,"off is off");
            // Worn on the way here, and mended from the stock of the house.
            // Creative repairs are free. Exercise the paid repair after building the yard.
            bool creative=Ledger.Creative;
            Ledger.Creative=false;
            game.damage.Corrode(12);
            site.Stock=300;
            int need=game.RepairKg;
            Stand(World(site,new Vector3(3,.05f,-.3f)));
            yield return Settle(20);
            var plate=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Panel);
            yield return Aim(World(site,plate.Position+plate.Rotation*new Vector3(.006f,.047f,.0315f)));
            yield return Tap(Key.E);
            yield return frames(12);
            yield return frames(4);
            Require(game.damage.Integrity<95 && need>0 && game.Mendable(site),"the third page offers to mend the ship");
            yield return hold("power-mend");
            yield return Aim(World(site,plate.Position+plate.Rotation*new Vector3(0,-.087f,.0315f)));
            yield return Tap(Key.E);
            yield return frames(15);
            Ledger.Creative=creative;
            Require(game.damage.Integrity==100 && site.Stock==300-need && !game.Board.Typing,$"for {need} kg of stock the hull is whole, {site.Stock} kg left");
            place(front,0);
            yield return Settle(20);
            // A ship without a spark, revived from the house.
            Fill(site,11);
            if(game.Power.Reactor.Enabled) game.Bay.ToggleReactor(false);
            yield return frames(5);
            for(int i=0;i<3 && game.Power.Live;i++) game.Power.Tick(36000,2000,false,0,0);
            yield return frames(5);
            Require(!game.Power.Live && !game.systems.IsOn("Instruments") || !game.Power.Live,"the ship is flat");
            yield return Aim(World(site,column.Position+new Vector3(0,.95f,0)));
            yield return Tap(Key.E);
            Require(site.Cable.Lever==HomeLever.ToShip,"one more pull feeds the ship");
            double stored=Charge(site), dead=game.Power.Charge;
            yield return frames(60);
            Require(game.Power.Live && game.Power.Charge>dead && Charge(site)<stored,FormattableString.Invariant($"the home brings it back to life, {game.Power.Charge:F2} kWh"));
            // And off, with the cable still in.
            game.Power.Take(600);
            typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return frames(30);
            Require(site.Cable.Plugged && game.Seat==Expedition.Station.Helm,"at the helm, still connected");
            yield return Tap(Key.I);
            press(new[]{Key.LeftShift});
            yield return frames(45);
            press(new[]{Key.Space});
            for(int i=0;i<300 && site.Cable.Plugged;i++) yield return frames(1);
            press(Array.Empty<Key>());
            Require(game.Hovering,$"the ship lifts, {game.Message}");
            Require(site.Cable.Lies && !site.Cable.Plugged && site.Cable.Carrier==-1,$"lift-off leaves the plug on the ground, {game.Message}");
            Require(game.damage.Integrity>99,"nothing is damaged");
            double left=site.Power.Held;
            yield return frames(60);
            Require(site.Power.Held<=left && game.Home.ShipKW(0)==0,"and nothing flows any more");
            Debug.Log("LOOK power-play done");
        }
    }
}
#endif
