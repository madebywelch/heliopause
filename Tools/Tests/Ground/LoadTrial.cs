#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Weight on foot, the ore box and the load of the ship, played with real keys.
    // HELIOPAUSE_LOOK_VIEWS=power-loads plays all of it, power-loads-box from the
    // printer to the furnace alone and power-loads-ship only the climbs.
    public static partial class HomeViews
    {
        static void Load(FormattableString text) => Debug.Log("LOOK load "+FormattableString.Invariant(text));

        static void Burden(int lumps)
        {
            var pack=game.Pack.Store;
            for(int i=Inventory.BeltSize;i<pack.Slots.Length;i++) pack.Slots[i]=default;
            pack.Revision++;
            for(int i=0;i<lumps;i++) if(!pack.Add(Stuff.Lump(Matter.Iron,.6f),Inventory.BeltSize)) break;
        }

        // A sprint of three seconds and a jump, on the ground beside the ship.
        static IEnumerator Legwork(string what)
        {
            place(new Vector3(18,0,4),0);
            game.Pack.Stow();
            yield return frames(30);
            var way=game.transform.position+new Vector3(0,1.5f,40);
            yield return Aim(way);
            press(new[]{Key.W,Key.LeftShift});
            yield return frames(1);
            press(new[]{Key.W,Key.LeftShift});
            yield return frames(60);
            var from=game.transform.position;
            float sum=0;
            for(int i=0;i<60;i++) { yield return frames(1); sum+=game.Feet.Pace/60; }
            float far=(game.transform.position-from).magnitude/2, eye=game.eyes.transform.localPosition.y, breath=game.Visor.Lungs.Effort;
            press(Array.Empty<Key>());
            yield return frames(25);
            float low=game.transform.position.y, high=low;
            press(new[]{Key.Space});
            yield return frames(1);
            press(new[]{Key.Space});
            for(int i=0;i<75;i++) { yield return frames(1); high=Mathf.Max(high,game.transform.position.y); }
            press(Array.Empty<Key>());
            yield return frames(5);
            Load($"{what}: {game.Load.Kg:F0} kg, rule {100*game.Load.Pace:F0}%, runs {far:F2} m/s, feet {sum:F2}, eye {eye:F2} m, breath {breath:F2}, jumps {high-low:F2} m, says '{game.Message}'");
        }

        static IEnumerator Legs()
        {
            foreach(int lumps in new[]{0,20,64,140,300,480})
            {
                Burden(lumps);
                yield return Legwork($"{lumps} lumps");
                if(lumps is not (64 or 140)) continue;
                yield return Tap(Key.Tab);
                yield return frames(6);
                yield return hold($"loads-pack-{lumps}");
                yield return Tap(Key.Tab);
            }
            Burden(0);
            // A two-lump stone, one in flight and one still waiting for the next beat.
            var flight=game.Goods.Flight;
            var lump=Stuff.Lump(Matter.Iron,.6f);
            int before=game.Pack.Store.Holds(lump.Item);
            Require(Box==null && flight.Offer(lump,true) && flight.Offer(lump,true),"caught two lumps without a box");
            flight.Tick(.1f);
            Require(flight.Busy && game.Pack.Store.Holds(lump.Item)==before,"autosave before landing");
            string saved=JsonUtility.ToJson(Journey.Portrait(game));
            flight.Tick(2);
            Require(!flight.Busy && game.Pack.Store.Holds(lump.Item)==before+2,"no late credit after autosave");
            for(int i=0;i<2;i++)
            {
                var back=JsonUtility.FromJson<JourneyRecord>(saved);
                game.Pack.Restore(back);
                game.Goods.Restore(back);
                flight.Tick(2);
                Require(!flight.Busy && game.Pack.Store.Holds(lump.Item)==before+2,"Continue keeps both lumps exactly once");
            }
            Burden(0);
        }

        static Vector3 rock, along;
        static IEnumerator Reach(Matter ore)
        {
            Require(OreSurvey.Find(OceanWorld.World,ore.ToString(),false,out var site),$"{ore} on this world");
            game.Local.ManualEntry(site.shipX/OceanWorld.Radius,site.shipZ/OceanWorld.Radius,site.deck+3,Vector3.zero);
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
            game.StopTurn(Quaternion.identity);
            yield return frames(20);
            if(!game.GearDown) yield return Tap(Key.L);
            for(int i=0;i<500 && game.Hovering;i++) { if(i==40) press(new[]{Key.C}); yield return frames(1); }
            press(Array.Empty<Key>());
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return frames(60);
            rock=Quaternion.Inverse(game.Rotation)*new Vector3((float)(site.x-game.Latitude*OceanWorld.Radius),(float)(OceanWorld.IntactHeight(site.x,site.z)-game.Local.Position.y),(float)(site.z-game.SurfaceAngle*OceanWorld.Radius));
            along=Quaternion.Inverse(game.Rotation)*site.strike;
        }

        // Where somebody with eyes in his head would dig: the best ore in reach of the tool.
        static Vector3 Best(Matter ore)
        {
            var eye=game.eyes.transform.position;
            var (best,top)=(rock,0f);
            for(int i=0;i<400;i++)
            {
                float turn=i*2.39996f, down=Mathf.Lerp(5,75,(i+.5f)/400);
                var way=Quaternion.Euler(down,turn*Mathf.Rad2Deg,0)*Vector3.forward;
                if(!Physics.Raycast(eye,way,out var hit,4.6f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || !GroundBed.Terrain(hit.collider)) continue;
                var p=game.Rotation*hit.point;
                if(Strata.Identify(OceanWorld.World,game.Latitude*OceanWorld.Radius+p.x,game.SurfaceAngle*OceanWorld.Radius+p.z,game.Local.Position.y+p.y,out float grade)!=ore || grade<=top) continue;
                (best,top)=(hit.point,grade);
            }
            return best;
        }

        // Digs at the face for so many seconds and says what came of it.
        static IEnumerator Dig(string what,float seconds,Func<int> count,string picture=null)
        {
            game.Pack.Stow();
            int mover=Array.FindIndex(game.Pack.Store.Slots,t=>t.Item==Tool.Mover);
            yield return Tap(Key.Digit1+mover);
            Require(game.Pack.Held==Tool.Mover,"the earth mover is in hand");
            place(rock+Vector3.Cross(Vector3.up,along).normalized*2.6f,0);
            yield return frames(25);
            yield return Aim(rock+Vector3.up*.2f);
            int before=count(), n=(int)(30*seconds);
            yield return Push();
            for(int i=0;i<n;i++)
            {
                yield return frames(1);
                if(i%60==29) yield return Aim(Best(Matter.Iron));
                if(picture!=null && i==n/2) Snap(picture);
            }
            yield return Drop();
            yield return frames(45);
            int got=count()-before;
            Load($"{what}: {got} lumps, {got*Stuff.LumpKg:F0} kg in {seconds:F0} s and the pauses of the hand, {got*Stuff.LumpKg*60/seconds:F0} kg a minute, says '{game.Message}'");
        }

        static Shipment Box
        {
            get
            {
                for(int i=0;i<game.Manifest.Capacity;i++) if(game.Manifest[i] is { Own:true } job) return job;
                return null;
            }
        }

        static IEnumerator Boxes()
        {
            Page(true);
            yield return Reach(Matter.Iron);
            // From the printer into the hands.
            for(int i=0;i<4;i++) game.Pack.Store.Add(Stuff.Item(Substance.Steel),Inventory.BeltSize);
            game.Pack.Store.Add(Stuff.Item(Substance.Carbon),Inventory.BeltSize);
            Require(MakerPlaces.Of(game.Hull,out var pose),"the ship has a printer");
            var front=pose.position+pose.forward*1.15f;
            Stand(new Vector3(front.x,.06f,front.z));
            yield return frames(20);
            var middle=pose.position+pose.up*.33f+pose.forward*.2f;
            yield return Aim(middle);
            yield return Tap(Key.E);
            yield return frames(8);
            yield return hold("loads-page");
            yield return Tap(Key.Tab);
            Require(game.Goods.Begin(Heliopause.Print.Row(Tool.Box)-1),"the printer starts a box");
            for(int i=0;i<1400 && !game.Goods.State.Finished;i++) yield return frames(1);
            yield return Aim(middle);
            yield return frames(5);
            yield return hold("loads-printed");
            yield return Tap(Key.E);
            Require(Box is { Stage:FreightStage.Carried },"the box is in the hands, "+game.Message);
            yield return frames(30);
            yield return hold("loads-hands");
            // Set down in front of the face.
            place(rock+Vector3.Cross(Vector3.up,along).normalized*3.4f+along*1.6f,0);
            yield return frames(25);
            yield return Aim(game.transform.position+along*1.2f+Vector3.up*.05f);
            yield return frames(4);
            Load($"with the empty box: prompt '{game.Prompt}'");
            yield return Tap(Key.E);
            yield return frames(5);
            Require(Box is { Stage:FreightStage.Ground },"the box stands on the ground, "+game.Prompt);
            yield return Dig("into the box",24,()=>Box.Filled,"loads-flying");
            Require(Box.Filled>4,"lumps lie in the box");
            // The pack goes in with F.
            for(int i=0;i<12;i++) game.Pack.Store.Add(Stuff.Lump(Matter.Iron,.5f),Inventory.BeltSize);
            Require(Box.Spot.Locate(game,out var at),"the box is here");
            place(at.position+new Vector3(1.1f,0,-.9f),0);
            yield return frames(25);
            game.Pack.Stow();
            yield return Aim(at.position);
            yield return frames(5);
            Load($"at the box: prompt '{game.Prompt}'");
            yield return hold("loads-box-half");
            int was=Box.Filled;
            yield return Tap(Key.F);
            Require(Box.Filled==was+12+0 || Box.Filled>was,"F puts the ore of the pack in");
            var top=Box;
            while(top.Take(Stuff.Lump(Matter.Iron,.6f))>0) {}
            yield return frames(5);
            Load($"full: {top.Filled} lumps, {top.Kilograms:F0} kg, prompt '{game.Prompt}'");
            yield return hold("loads-box-full");
            yield return Tap(Key.E);
            Require(Box.Stage==FreightStage.Carried,"the full box is picked up");
            yield return frames(6);
            Load($"in the hands: {game.Load.Kg:F0} kg, says '{game.Message}'");
            yield return frames(20);
            yield return hold("loads-box-carried");
            yield return Legwork("with a full box in hand");
            // Into the ship, on the floor like a case.
            Stand(new Vector3(game.Hull.Floor.x,.06f,game.Hull.Floor.z+1.4f));
            yield return frames(20);
            yield return Aim(new Vector3(game.Hull.Floor.x,.05f,game.Hull.Floor.z));
            yield return frames(4);
            Load($"aboard: prompt '{game.Prompt}'");
            yield return Tap(Key.E);
            yield return frames(20);
            yield return hold("loads-box-aboard");
            Load($"stands aboard: {Box.Stage}, ship loaded with {game.Mass.LoadKg:F0} of {game.Mass.RatedKg:F0} kg");
            yield return Tap(Key.E);
            yield return frames(5);
            Require(Box.Stage==FreightStage.Carried,"and is picked up again, "+game.Prompt);
            yield return Oven();
            // Through a save and back.
            var again=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(Journey.Portrait(game)));
            Require(again.Cargo.Any(j=>j.Own) && new CourierManifest().Restore(again.Cargo,again.Credits),"a save keeps the box");
            Load($"saved: {again.Cargo.First(j=>j.Own).Filled} lumps");
        }

        static IEnumerator Oven()
        {
            place(new Vector3(18,0,4),0);
            yield return frames(20);
            var site=Powered(90);
            Fill(site,9);
            yield return Settle(60);
            Fit(site,HomeKind.Furnace,new Vector3(-.6f,0,1.6f),0,HomeMount.Floor);
            yield return Settle(30);
            var oven=site.Fittings.Values.First(f=>f.Kind==HomeKind.Furnace);
            var beside=World(site,oven.Position+oven.Rotation*new Vector3(.95f,.02f,.5f));
            Stand(World(site,oven.Position+oven.Rotation*new Vector3(.45f,.05f,1.75f)));
            yield return frames(20);
            yield return Aim(beside);
            yield return frames(4);
            Load($"beside the furnace: prompt '{game.Prompt}'");
            yield return Tap(Key.E);
            yield return frames(5);
            Require(Box.Stage==FreightStage.Ground,"the box stands on the floor of the home, "+game.Prompt);
            yield return Aim(World(site,oven.Position+Vector3.up*.9f));
            yield return frames(5);
            Load($"at the furnace: prompt '{game.Prompt}'");
            yield return hold("loads-tip");
            int was=Box.Filled;
            yield return Tap(Key.F);
            yield return frames(12);
            Snap("loads-tipping");
            var store=site.Lockers[oven.Id];
            Load($"tipped: {was} to {Box.Filled} in the box, furnace {Holds(store)}, says '{game.Message}'");
            Require(Box.Filled==0 && store.Holds(Stuff.Item(Matter.Iron))>50,"one press empties the box into the furnace");
            yield return frames(60);
        }

        // On the Drover, off it again, and in the hands of whoever rides the trike. Needs the Dray.
        static IEnumerator Wheels()
        {
            Page(true);
            var drover=game.Drover;
            bool placed=false;
            for(int i=0;i<80 && !placed;i++) placed=drover.Park(new Vector3(12+.4f*i,0,-14-.2f*i),35);
            Require(placed,"the Drover stands outside");
            Require(game.Manifest.Box(0),"a box in the hands");
            while(Box.Filled<50) Box.Take(Stuff.Lump(Matter.Copper,.6f));
            place(drover.Root.TransformPoint(1.9f,0,-1.1f),0);
            yield return frames(30);
            yield return Aim(drover.Frame.Mounts[0].position);
            yield return frames(5);
            Load($"at the Drover: prompt '{game.Prompt}'");
            yield return Tap(Key.E);
            yield return frames(10);
            Require(Box.Stage==FreightStage.Strapped,"E straps the box to the Drover");
            Load($"strapped: {Box.Stage} bed {Box.Bed}, vehicle carries {drover.Kilograms:F0} kg with it");
            yield return hold("loads-drover");
            yield return Aim(game.Mount(Box.Bed).position);
            yield return frames(5);
            Load($"at the strapped box: prompt '{game.Prompt}'");
            yield return Tap(Key.E);
            yield return frames(10);
            Require(Box.Stage==FreightStage.Carried,"and E takes it off, "+game.Prompt);
            for(int i=0,ok=0;i<80 && ok==0;i++) if(game.Trike.Park(new Vector3(20+.4f*i,0,-10-.2f*i),35)) ok=1;
            place(game.Trike.Root.TransformPoint(1.6f,0,0),0);
            yield return frames(30);
            yield return Aim(game.Trike.Root.TransformPoint(0,.6f,0));
            yield return frames(5);
            Load($"at the trike: prompt '{game.Prompt}'");
            yield return Tap(Key.F);
            yield return frames(40);
            Load($"riding {game.Trike.Riding}, box {Box.Stage}, load of the bed {game.Trike.Loaded}");
            yield return hold("loads-trike");
        }

        // Holds Space for eight seconds with so much aboard, then comes down again.
        static IEnumerator Climb(string what,int kg)
        {
            // The ledger holds the stock, and more than 1,200 of it weighs nothing. The rest is ore.
            Burden(0);
            game.Stores.Clear();
            for(int i=0;i<CourierLimit;i++) if(game.Manifest[i] is { } old) typeof(CourierManifest).GetMethod("Remove",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game.Manifest,new object[]{old.Slot});
            float now=game.Mass.LoadKg;
            int lumps=Mathf.Max(0,Mathf.RoundToInt((kg-now)/Stuff.LumpKg));
            while(lumps>0 && game.Stores.Add(Stuff.Lump(Matter.Iron,.6f))) lumps--;
            for(int n=0;lumps>0;n++)
            {
                Require(game.Manifest.Box(0),"one more box");
                var box=game.Manifest.CarriedBy(0);
                while(lumps>0 && box.Take(Stuff.Lump(Matter.Iron,.6f))>0) lumps--;
                (box.Stage,box.Carrier)=(FreightStage.Secured,-1);
                (box.Rest,box.Turn)=(game.Hull.Floor+new Vector3(0,.4f*(n/6),.5f*(n%6)),Quaternion.identity);
            }
            yield return frames(150);
            float sat=game.Local.Position.y;
            var mass=game.Mass;
            float lift=mass.LiftAt(game.Altitude);
            if(game.Hull==ShipType.Swift)
            {
                Require((game.SwiftUnloadHint!=null)==(kg>=2000),"Swift asks to unload only at twice the starting rating");
                float Drop(float spool) => Avionics.VerticalBrakeDistance(Vector3.down*12,game.Altitude,
                    Quaternion.identity,mass.AccelerationScale,mass.Lift,mass.DragScale,spool);
                if(kg==900)
                    Require(Drop(0)>Drop(1) && Drop(1)>ProximityFlight.BrakeDistance(12,mass.AccelerationScale),
                        "landing advice allows for ignition and limited vertical lift");
                if(kg>=2000) Require(float.IsPositiveInfinity(Drop(1)),"helm reports insufficient lift");
            }
            Load($"{what}: {mass.LoadKg:F0} of {mass.RatedKg:F0} kg, strain {mass.Strain:F2}, lift {lift:F2} against {Orbit.GravityAt(game.Altitude):F2}, deck at {sat:F3} m, says '{game.Message}'");
            typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return frames(60);
            if(!game.EngineOn) yield return Tap(Key.I);
            for(int i=0;i<400 && !game.DriveReady;i++) yield return frames(1);
            if(what.Contains("picture")) yield return hold("loads-helm-"+kg);
            double lat=game.Latitude, lon=game.SurfaceAngle;
            press(new[]{Key.Space});
            yield return frames(1);
            press(new[]{Key.Space});
            var heights=new float[8];
            for(int s=0;s<8;s++) { yield return frames(30); heights[s]=game.Local.Position.y-sat; }
            press(Array.Empty<Key>());
            Load($"{what}: metres up after each second {string.Join(" ",heights.Select(h=>h.ToString("F1",System.Globalization.CultureInfo.InvariantCulture)))}, says '{game.Message}'");
            if(mass.Strain>=1 && Orbit.GravityAt(game.Altitude)>lift) Require(heights.Max()<.5f,"a load beyond the lift stays down");
            if(mass.Strain==0 && lift>Orbit.GravityAt(game.Altitude)+.5f) Require(heights.Max()>1,"a light load can fly");
            // Back over the same ground, or a light ship would take minutes to come down.
            if(game.Hovering && game.Local.Position.y>sat+6) game.Local.ManualEntry(lat,lon,sat+4,Vector3.zero);
            for(int i=0;i<900 && game.Hovering;i++) { if(i==20) press(new[]{Key.C}); yield return frames(1); }
            press(Array.Empty<Key>());
            Load($"{what}: down again {!game.Hovering}, hull {game.damage.Integrity:F0}, legs {game.damage.LegsIntact}");
            typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Walking});
            yield return frames(60);
        }
        const int CourierLimit=24;

        static IEnumerator Ships()
        {
            Page(true);
            if(game.Hull==ShipType.Swift)
            {
                typeof(Expedition).GetProperty("Poor",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,true);
                Ledger.Provision(0,180);
                Require(game.Mass.RatedKg==1000,"the Swift on a new journey takes a tonne");
                foreach(int kg in new[]{900,1500,2100}) yield return Climb($"new journey {kg} {(kg==900 ? "picture" : "")}",kg);
                yield break;
            }
            float rated=game.Mass.RatedKg;
            if(float.IsInfinity(rated)) { Load($"the {game.Hull.Name} has no limit"); yield break; }
            foreach(float share in new[]{.5f,1,1.3f,1.6f,1.9f,2.05f}) if(share*rated<7500 || share==.5f) yield return Climb($"{game.Hull.Name} {share:F2} {(share is 1 or 1.6f ? "picture" : "")}",(int)(share*rated));
        }

        static void LoadRules()
        {
            Require(new Heliopause.Burden(60).Pace==1 && new Heliopause.Burden(240).Pace==.5f &&
                new Heliopause.Burden(1600).Pace>0,"weight slows a full pack without stopping it");
            var rated=new ShipMass(ShipType.Kestrel,default,0,0,storeKg:3000);
            var heavy=new ShipMass(ShipType.Kestrel,default,0,0,storeKg:6000);
            Require(rated.Strain==0 && heavy.Strain==1 && heavy.Lift<rated.Lift && heavy.StrutLoad>rated.StrutLoad,
                "overload takes lift and compresses the gear");
            var home=new CrewPilot { Peer=0, Aboard=0, Name="Home", Ship=game.Hull.Id, Heard=true };
            var visitor=new CrewPilot { Peer=1, Aboard=0, Name="Rowan", Ship=game.Hull.Id, Heard=true };
            var crew=new CrewSession(game);
            typeof(CrewSession).GetProperty("IsHost").SetValue(crew,true);
            typeof(CrewSession).GetProperty("Me").SetValue(crew,home);
            typeof(CrewSession).GetProperty("Pilots").SetValue(crew,new[]{home,visitor});
            using var machines=new CrewMakers(crew,game);
            Verdict Request(byte number,int wish,int tray=0,float pack=24,float stores=70)
            {
                using var stream=new MemoryStream();
                using var w=new BinaryWriter(stream);
                new MakerState {Kind=MakerState.Printer}.Write(w);
                w.Write(pack); w.Write(stores);
                stream.Position=0;
                var verdict=machines.Receive(1,new BinaryReader(stream));
                if(verdict==Verdict.Applied) machines.Serve(1,number,wish,tray,0);
                return verdict;
            }
            Require(Request(1,0,pack:float.NaN)==Verdict.Malformed && Request(1,0,stores:-1)==Verdict.Malformed &&
                machines.GuestKg(0)==0,"a bad mass cannot change the host load");
            int box=Heliopause.Print.Row(Tool.Box);
            Require(Request(1,box)==Verdict.Applied && game.Goods.Own.Recipe==0,"guests cannot print a captain's box");
            Require(machines.GuestKg(0)==24 && machines.GuestKg(1)==70,"visiting packs follow their pilots and stores stay at home");
            visitor.Frame.Outside=true;
            Require(machines.GuestKg(0)==0,"a visitor on the ground adds no load");
            visitor.Frame.Outside=false;
            game.Goods.Restore(new JourneyRecord {Printing=(int)Tool.Lamp,Printed=1});
            Require(Request(2,CrewMakers.Fetch,box)==Verdict.Applied && game.Goods.Own.Finished,"a late fetch cannot take a different tool");
            game.Goods.Restore(new JourneyRecord {Printing=(int)Tool.Box,Printed=1});
            Require(Request(3,CrewMakers.Fetch,box)==Verdict.Applied && game.Goods.Own.Recipe==box,"the captain alone takes the ore box");
            int lamp=Heliopause.Print.Row(Tool.Lamp);
            game.Goods.Restore(new JourneyRecord {Printing=(int)Tool.Lamp,Printed=1});
            Require(Request(4,CrewMakers.Fetch,lamp)==Verdict.Applied && game.Goods.Own.Recipe==0,"visitor takes one lamp");
            var captain=new JourneyRecord();
            machines.Save(captain);
            Require(captain.Stay.PrinterReceipts[0].Granted,"captain remembers the pickup");
            machines.Left(1);
            machines.Restore(captain.Stay);
            game.Goods.Restore(new JourneyRecord {Printing=(int)Tool.Lamp,Printed=1});
            Require(Request(4,CrewMakers.Fetch,lamp)==Verdict.Applied && game.Goods.Own.Finished,"rejoining leaves the next lamp alone");
            machines.Serve(1,5,0,0,0);
            game.Goods.Restore(new JourneyRecord());
            Require(Request(5,lamp)==Verdict.Applied && game.Goods.Own.Recipe==0,"a refused check cannot become a paid start");
            machines.Save(captain);
            Require(!captain.Stay.PrinterReceipts[0].Granted,"refusal survives saving");
            game.Goods.Restore(new JourneyRecord {Printing=(int)Tool.Box,Printed=1});
            machines.Left(1);
            Require(machines.GuestKg(0)==0 && machines.GuestKg(1)==0,"leaving removes the last report");
            Require(game.Goods.Take() && !game.Goods.Take(),"take the finished box only once");
            var state=new JourneyRecord();
            game.Goods.Capture(state);
            Require(state.Printing==0 && state.Learned.Contains((int)Tool.Box) && game.Manifest.CarriedBy(game.FreightPeer) is {Own:true},
                "the pilot has the box and the saved printer is empty");
            SeamRules();
        }

        // Cuts that are less than a lump wait for more of their own ore, also across Continue.
        static void SeamRules()
        {
            var goods=game.Goods;
            int Has(Matter ore) => game.Pack.Store.Holds(Heliopause.Stuff.Item(ore));
            void Bite(Matter ore,float grade,float share) => goods.Found(new GroundJudge.Yield { best=ore, grade=grade, ore=share*goods.Face });
            goods.Restore(new JourneyRecord { Learned=new[]{0} });
            int iron=Has(Matter.Iron), graphite=Has(Matter.Graphite);
            Bite(Matter.Iron,.3f,.6f);
            Bite(Matter.Graphite,.5f,.5f);
            Require(!goods.Flight.Busy,"part of an iron lump and part of a graphite lump give neither");
            var saved=new JourneyRecord();
            goods.Capture(saved);
            goods.Restore(JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(saved)));
            Bite(Matter.Iron,.6f,.5f);
            goods.Settle();
            Require(Has(Matter.Iron)==iron+1 && Has(Matter.Graphite)==graphite,"Continue keeps the first iron cut");
            goods.Capture(saved);
            var rest=saved.Cuts[(int)Matter.Iron];
            Require(Math.Abs(rest.volume/goods.Face-.1)<1e-4 && Math.Abs(rest.assay/rest.volume-.48/1.1)<1e-4 &&
                Math.Abs(saved.Cuts[(int)Matter.Graphite].volume/goods.Face-.5)<1e-4,"each ore keeps its own rest and grade");
            saved.Cuts[(int)Matter.Iron].volume=double.NaN;
            goods.Restore(saved);
            Bite(Matter.Iron,.6f,.5f);
            Require(!goods.Flight.Busy,"a damaged rest counts as nothing");
            goods.Restore(new JourneyRecord { Learned=new[]{0} });
            Bite(Matter.Iron,.6f,.5f);
            Require(!goods.Flight.Busy,"an old save starts without a rest");
            goods.Restore(new JourneyRecord { Learned=new[]{0} });
        }

        static IEnumerator Loads()
        {
            Page(true);
            BinarySystem.Reset(0);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            if(only=="power-loads-rules") { LoadRules(); yield break; }
            if(only=="power-loads-printer") { yield return PrinterPickup(); yield break; }
            if(only is "power-loads" or "power-loads-legs")
            {
                yield return Legs();
                yield return Reach(Matter.Iron);
                yield return Dig("into the pack",24,()=>game.Pack.Store.Holds(Stuff.Item(Matter.Iron)));
                Burden(0);
            }
            if(only is "power-loads" or "power-loads-box") yield return Boxes();
            if(only=="power-loads-wheels") yield return Wheels();
            if(only is "power-loads" or "power-loads-ship") yield return Ships();
        }
    }
}
#endif
