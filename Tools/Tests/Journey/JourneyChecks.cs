// Copy to Assets/Heliopause/Runtime in a disposable project. In batch mode
// run -executeMethod Heliopause.JourneyChecks.CheckFiles -quit.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Unity.Mathematics;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public static class JourneyChecks
    {
        static void Require(bool ok,string scenario)
        {
            if(!ok) throw new InvalidOperationException(scenario);
            Debug.Log("PASS "+scenario);
        }

        static JourneyRecord Sample()
        {
            var job=new Shipment { Name="Storm recorder", Destination=1 };
            LegacyFreight.Reprice(job);
            job.Id="e54520cabfe546078e1aa18c6cd512be";
            job.Slot=2;
            job.Revision=3;
            job.Stage=FreightStage.Secured;
            job.LoadedOnce=true;
            job.Condition=.71f;
            job.PickupEast=30;
            job.PickupNorth=101;
            job.DropEast=55;
            job.DropNorth=-407500;
            var data=new JourneyRecord
            {
                Version=JourneyRecord.Schema, Seed=uint.MaxValue, Ship=ShipType.Dray.Id,
                Port=new Mooring { World=1, East=18.67891234, North=-406712.120145,
                    Deck=6.272f, Pose=Quaternion.Euler(0,73,0) },
                Credits=1200, Focus=2, Charge=2027.004113, Heat=.67f, Cooling=true,
                Integrity=81.5f, Pressure=98, Suit=570, Oxygen=92, LostGear=4,
                Weather=15670.25f, Epoch=167.1234, Target=2, ReactorOn=true,
                Strikes=new[] { new HullDamage.StrikeRecord
                    { Point=Vector3.forward, Normal=Vector3.back, Speed=13, Direct=true } },
                Cargo=new[] { job }
            };
            // As build 0027 wrote it: three unique tools, one bottle, no homes.
            data.Slots=new Inventory.Tool[Inventory.SlotCount];
            data.Slots[0]=Inventory.Tool.Cartridge;
            data.Slots[20]=Inventory.Tool.Monocular;
            data.Slots[2]=Inventory.Tool.Detector;
            data.Selected=20;
            data.Reserve=101.75;
            return data;
        }

        public static void ModeCheckFiles()
        {
            var dir=Directory.CreateDirectory(Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N")));
            try
            {
                foreach(bool poor in new[]{false,true})
                {
                    string root=dir.CreateSubdirectory(poor?"Journey":"Free").FullName;
                    string file=Path.Combine(root,"Journey.sav");
                    var old=Sample();
                    old.Version=JourneyRecord.FirstParked;
                    old.Poor=poor;
                    FileRecord(file,JsonUtility.ToJson(old));
                    var store=new JourneyStore(root);
                    var flight=store.Latest;
                    Require(flight!=null && flight.Creative==!poor && store.Write(flight),"open and save "+root);
                    var next=new JourneyStore(root).Latest;
                    Require(next.Creative==!poor && next.Credits==old.Credits && next.Cargo[0].Id==old.Cargo[0].Id &&
                        next.Slots[20]==old.Slots[20],"mode, credits, shipment and tool survive Continue");
                }
                Debug.Log("PASS journey storage checks completed");
            }
            finally { dir.Delete(true); }
        }

        // Air and heat are two switches. Prints the cabin of the Swift over an hour.
        public static void HeatCheckFiles()
        {
            var layout=ShipType.Swift.Air;
            var gains=new double[4];
            HullDamage.Opening[] torn={ new(new Vector3(0,1,2),Vector3.up,"Check",20,HullDamage.Pane.None,false) };
            float After(float outside,int seconds,bool fan,bool heater,bool hole=false,float door=0,float ambient=101.3f,float start=21)
            {
                var air=new ShipAir();
                air.FollowHeat(new ShipAir.Temperatures { Cabin=start,Engineering=start,Cargo=start,Wet=start });
                for(int i=0;i<seconds;i++)
                {
                    air.Step(1,ambient,fan,layout,hatch:door,engineering:door,holes:hole?torn:null);
                    air.Condition(1,layout,outside,ambient<2,heater,gains);
                }
                return air.Celsius(ShipAir.Room.Cabin);
            }
            foreach(var (name,outside,hole,door) in new[]{("Rime, hull whole",-39f,false,0f),("Rime, one hole",-39f,true,0f),("Rime, door open",-39f,false,1f),("Vesper, hull whole",12f,false,0f)})
                Debug.Log(FormattableString.Invariant($"HEAT {name}: {After(outside,300,true,false,hole,door):F1} C after 5 min, {After(outside,900,true,false,hole,door):F1} after 15, {After(outside,3600,true,false,hole,door):F1} after 60"));
            float cold=After(-39,900,true,false);
            Require(cold is >-6 and <4 && After(-39,60,true,false)>18,"with the heater off on Rime the cabin freezes in about a quarter of an hour, not at once");
            Require(cold==After(-39,900,false,false),"the fan makes no heat");
            Require(After(-39,900,true,false,true)<cold-10 && After(-39,900,true,false,door:1)<cold-10,"a hole or an open door makes it colder sooner");
            Require(After(12,3600,true,false) is >12 and <16,"on Vesper an hour without heating is only cool");
            foreach(bool fan in new[]{false,true})
                Require(Mathf.Abs(After(-39,600,fan,true,start:-3)-21)<.1f && Mathf.Abs(After(60,1200,fan,true,start:50)-21)<.1f,$"the heater alone brings comfort from cold and heat, fan {fan}");
            Require(After(-39,900,true,true,true) is >0 and <20,"a hole works against the heater");
            Require(After(-39,900,true,true,door:1)<-35,"nobody heats the open country");
            int heater=1<<CabinSystems.SwitchIndex("Heater");
            Require(CabinSystems.SavedSwitches(0,false)==heater && CabinSystems.SavedSwitches(0,true)==0,"an old save starts with the heater on, a new one keeps the switch");
            Require(!JsonUtility.FromJson<VesselRecord>("{\"Switches\":0}").HeaterChosen && !JsonUtility.FromJson<CabinRecord>("{\"Switches\":0}").HeaterChosen,"old saves are known by the missing field");
            Debug.Log("PASS ship heat checked");
        }

        public static void CheckFiles()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Run in batch mode");
            JourneyRunner.Listen();
            var dir=Directory.CreateDirectory(Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N")));
            try
            {
                HeatCheckFiles();
                OldSaveChecks.Files(dir.FullName);
                Gravity(dir.CreateSubdirectory("Gravity").FullName);
                Attributes(dir.CreateSubdirectory("Attributes").FullName);
                SounderTransfer(dir.CreateSubdirectory("Loaded").FullName);
                ParkedShips(dir.CreateSubdirectory("Parked").FullName);
                Grips(dir.CreateSubdirectory("Grips").FullName);
                Exercise(dir.FullName);
            }
            finally { dir.Delete(true); }
        }

        internal static void FileRecord(string file,string json)
        {
            byte[] payload=Encoding.UTF8.GetBytes(json);
            using(var sha=SHA256.Create())
            using(var writer=new BinaryWriter(File.Create(file)))
            {
                writer.Write(payload);
                writer.Write(sha.ComputeHash(payload));
            }
        }

        static void Gravity(string root)
        {
            JourneyRecord OldFlight(int height,FlightRecord.Rest rest)
            {
                var data=Sample();
                data.Now=new FlightRecord {
                    Present=true, State=(int)rest,
                    Course=new VesselCourse { Present=true, Position=new double3(0,OceanWorld.RadiusOf(0)+height,0), Pose=Quaternion.identity }
                };
                FileRecord(Path.Combine(root,"Journey.sav"),JsonUtility.ToJson(data).Replace("\"GravityRevision\":0,",""));
                var saved=new JourneyStore(root).Latest;
                Require(saved.Now.Present && saved.GravityFor(0)==0,"old flight retains catalogue gravity with the switch off");
                return saved;
            }

            var ground=OldFlight(6,FlightRecord.Rest.Landed);
            Require(ground.GravityFor(1)==1,"old landed flight adopts local gravity");
            ground.Cargo[0].Stage=FreightStage.Hoisted;
            Require(ground.GravityFor(1)==0,"suspended load delays the change");
            Require(OldFlight(50000,FlightRecord.Rest.Flying).GravityFor(1)==1,"old high flight adopts local gravity at the fade boundary");
            var low=OldFlight(49999,FlightRecord.Rest.Flying);
            Require(low.GravityFor(1)==0,"old low flight keeps its pull");
            low.Now.State=(int)FlightRecord.Rest.Landed;
            low.Now.Course.Position.y=OceanWorld.RadiusOf(0)+6;
            low.GravityRevision=low.GravityFor(1);
            Require(low.GravityRevision==1 && new JourneyStore(root).Write(low) && new JourneyStore(root).Latest.GravityRevision==1,
                "next landing saves the new pull");
        }

        static void ExperienceReceipts()
        {
            var receipt=new ExperienceReceipt();
            var start=new PilotProgress { Format=1 };
            var smelt=start;
            smelt.Award(Experience.Smelt,(int)Substance.Steel);
            receipt.Add(start,smelt,Experience.Smelt,0,false);
            Require(receipt.Line=="+6 XP   Smelting","single smelt");
            var first=receipt;
            var twice=smelt;
            twice.Award(Experience.Smelt,(int)Substance.Steel);
            receipt.Add(smelt,twice,Experience.Smelt,.2f,true);
            Require(receipt.Line=="+9 XP   Smelting","repeated smelt keeps its cause");

            var steel=smelt;
            steel.Earn(PilotProgress.Steel);
            receipt=first;
            receipt.Add(smelt,steel,Experience.Quest,.39f,true);
            Require(receipt.Line=="+46 XP   Smelting + quest" &&
                receipt.LevelLine=="Level 1    +1 point in Attributes","first steel combines both awards");
            receipt=first;
            receipt.Add(smelt,steel,Experience.Quest,.4f,true);
            Require(receipt.Line=="+40 XP   First steel","quest stands alone at the merge cutoff");

            var next=steel;
            next.Earn(1<<(int)Quest.Vacuum);
            receipt.Add(steel,next,Experience.Quest,1,true);
            var mined=next;
            mined.Award(Experience.Ore,(int)Matter.Iron);
            receipt.Add(next,mined,Experience.Ore,1.5f,true);
            Require(receipt.Line=="+6 XP   Mining" &&
                receipt.LevelLine=="Level 2    +2 points in Attributes","level gain survives separate XP lines");

            var pilot=new PilotProgress { Format=1, XP=150 };
            var jump=pilot;
            jump.Earn(1<<(int)Quest.Vacuum);
            receipt.Add(pilot,jump,Experience.Quest,1,false);
            Require(receipt.Line=="+190 XP   Dressed for vacuum" &&
                receipt.LevelLine=="Level 3    +2 points in Attributes","all crossed thresholds count");
        }

        static void Attributes(string root)
        {
            ExperienceReceipts();
            const PilotAttribute strength=PilotAttribute.Strength, running=PilotAttribute.Running;
            var data=Sample();
            var guest=new PilotProgress();
            var host=data.Attributes;
            Require(host.Free==0 && host.Value(strength)==60 && host.Value(running)==6 &&
                !host.Spend(strength,0),"old pilot starts at base");
            Require(!host.Award((Experience)255,1) && !host.Award(Experience.Ore,(int)Matter.Soil) &&
                !host.Earn(1<<30) && host.XP==0,"unknown source, dirt and unknown quest pay nothing");
            Require(host.Award(Experience.Ore,(int)Matter.Iron) && host.XP==6 &&
                host.Award(Experience.Ore,(int)Matter.Iron) && host.XP==9 &&
                host.Award(Experience.Ore,(int)Matter.Iron) && host.XP==10 &&
                !host.Award(Experience.Ore,(int)Matter.Iron),"ore falls to zero");
            Require(host.Earn(PilotProgress.Steel) && !host.Earn(PilotProgress.Steel) && host.Free==1 &&
                host.Earn(PilotProgress.Iron) && host.XP==90,"quest credit once, overflow kept");
            guest.Earn(PilotProgress.Iron|PilotProgress.Steel);
            Require(host.Value(strength,true)==75 && guest.Value(running,true)==6.3f &&
                host.Spend(strength,0) && guest.Spend(running,0) && !guest.Spend(strength,0) &&
                !guest.Spend((PilotAttribute)255,1),"two independent choices reject stale and unknown requests");
            data.Attributes=host;
            data.PersonalQuests=PilotProgress.Iron;
            data.WorkshopQuests=PilotProgress.Steel;
            data.HasQuestHistory=true;
            data.Version=JourneyRecord.CrewShares;
            data.Stay=new StayRecord { Present=true, Aboard=-1, PilotHashes=new[]{"first"}, GuestAttributes=new[]{guest} };
            Require(new JourneyStore(root).Write(data),"save crew points");
            var saved=new JourneyStore(root).Latest;
            host=saved.Attributes;
            guest=saved.Stay.GuestAttributes[0];
            Require(!host.Earn(saved.PersonalQuests|saved.WorkshopQuests) && host.Free==0 && guest.Free==0 &&
                !host.Award(Experience.Ore,(int)Matter.Iron) && host.XP==90 && guest.XP==80 &&
                host.Value(strength)==75 && guest.Value(strength)==60 && guest.Value(running)==6.3f &&
                host.Value(running)==6,"reload retains receipts, spent points and limits per pilot");
            var old=new PilotProgress { Paid=PilotProgress.Iron|PilotProgress.Steel, Strength=2 };
            Require(old.Valid,"pre-XP record accepted");
            old.Upgrade(old.Paid);
            Require(old.Valid && old.Strength==4 && old.Value(strength,true)==120 &&
                old.Value(strength)==120 && old.Free==0 && !old.Spend(strength,4),"legacy maximum survives");
            var load=new Burden(240);
            Require(load.Pace==.5f && Mathf.RoundToInt(100*load.PaceAt(90))==59 &&
                Mathf.RoundToInt(100*load.PaceAt(120))==69 && new Burden(90).PaceAt(90)==1 &&
                new Burden(120).PaceAt(120)==1,"Strength moves the ground allowance only");
        }

        static void ParkedShips(string root)
        {
            var store=new JourneyStore(root);
            var data=Sample();
            Require(store.Write(data),"flight before parking");
            var dray=new ShipRecord { Ship=ShipType.Dray.Id, Port=data.Port, Charge=data.Charge, Tanks=WaterState.Full,
                Vessel=new VesselRecord { Present=true, Ramp=true }, Strikes=Array.Empty<HullDamage.StrikeRecord>(), Cargo=data.Cargo };
            var kestrel=new ShipRecord { Ship=ShipType.Kestrel.Id, Port=data.Port, Tanks=WaterState.Full,
                Integrity=42, Strikes=data.Strikes, Cargo=Array.Empty<Shipment>() };
            kestrel.Port.East+=40;
            data.Cargo=Array.Empty<Shipment>();
            data.Parked=new ShipRecord[JourneyRecord.ParkedLimit+1];
            Array.Fill(data.Parked,dray);
            Require(!store.Write(data) && new JourneyStore(root).Latest.Cargo.Length==1,"too many parked ships leave the flight intact");
            data.Parked=new[] { dray,kestrel };
            Require(store.Write(data),"two ships left at home");
            var saved=new JourneyStore(root).Latest;
            Require(saved.Version==JourneyRecord.ParkedShips && saved.Parked.Length==2 &&
                JsonUtility.ToJson(saved.Parked[0])==JsonUtility.ToJson(dray) &&
                JsonUtility.ToJson(saved.Parked[1])==JsonUtility.ToJson(kestrel),"parked freight and damage survive restart");
            dray.Stores=new ItemStack[ItemStore.Ship];
            dray.Stores[0]=new ItemStack { Item=Tool.Grip, Count=1, Mode=GripMode.Scan, Level=true };
            Require(store.Write(data) && new JourneyStore(root).Latest is { Version:JourneyRecord.Grips } parked &&
                parked.Parked[0].Stores[0].Equals(dray.Stores[0]),"a parked multi-tool alone preserves its mode and Level");
            dray.Stores=null;
            var swift=Sample();
            swift.Ship=ShipType.Swift.Id;
            swift.Poor=true;
            swift.Tanks=new WaterState { Fresh=80, Grey=80 };
            swift.Cargo=new[]{ Shipment.EmptyBox() };
            swift.Cargo[0].Rest=ShipType.Swift.Floor;
            dray.Port.East+=22;
            dray.Cargo=new[]{ Shipment.EmptyBox() };
            dray.Cargo[0].Rest=ShipType.Dray.Floor;
            dray.Tanks=new WaterState { Fresh=80, Grey=70, Black=10 };
            dray.Charge=swift.Charge/2;
            dray.Integrity=73;
            dray.Strikes=Sample().Strikes;
            dray.Strikes[0].Speed=17;
            dray.Cells=new[]{new FuelCell { Id=1, Place=CellPlace.Bay, Charge=1.25 }};
            var crew=Sample();
            crew.Version=JourneyRecord.CrewCharge;
            crew.Stay=new StayRecord { Present=true, Aboard=-1 };
            crew.Cells=dray.Cells;
            string crewRoot=Directory.CreateDirectory(Path.Combine(root,"Crew")).FullName;
            string file=Path.Combine(crewRoot,"Journey.sav");
            FileRecord(file,JsonUtility.ToJson(crew));
            Require(new JourneyStore(crewRoot).Latest is { Version:JourneyRecord.CrewCharge, Cells:{ Length:1 } },
                "crew charge without parked ships stays on version 21");
            crew.Parked=new[]{ kestrel };
            FileRecord(file,JsonUtility.ToJson(crew));
            var host=new JourneyStore(crewRoot);
            Require(host.Latest is { Version:JourneyRecord.ParkedShips, Parked:{ Length:1 } } &&
                host.Write(host.Latest) && File.Exists(file+".before"+JourneyRecord.ParkedShips) &&
                new JourneyStore(crewRoot).Latest.Cells[0].Charge==1.25,"crew charge and parked ship survive upgrade together");
            crew.Stay.PilotHashes=new[]{ "guest" };
            crew.Stay.GuestCells=new[]{ new GuestReading { Id=9, Charge=1.5 } };
            Require(host.Write(crew) && new JourneyStore(crewRoot).Latest.Version==JourneyRecord.GuestCharge,
                "guest charge with parked ships stays on version 23");
            crew.Stores=new ItemStack[ItemStore.Ship];
            crew.Stores[0]=new ItemStack { Item=Tool.Grip, Count=1, Mode=GripMode.Scan, Level=true };
            Require(host.Write(crew) && new JourneyStore(crewRoot).Latest is { Version:JourneyRecord.Grips } mixed &&
                mixed.Stores[0].Equals(crew.Stores[0]) && mixed.Stay.GuestCells[0].Charge==1.5 && mixed.Parked.Length==1,
                "a multi-tool preserves guest charge and parked ships on upgrade");
            swift.Now=new FlightRecord {
                Present=true, Gear=true, Hatch=true, State=(int)FlightRecord.Rest.Landed,
                Course=new VesselCourse { Present=true, World=1, Position=new double3(0,OceanWorld.RadiusOf(1)+6,0), Pose=swift.Port.Pose }
            };
            swift.Parked=new[]{ dray };
            swift.Version=JourneyRecord.FirstParked;
            FileRecord(Path.Combine(root,"Journey.sav"),JsonUtility.ToJson(swift));
            var flight=new JourneyStore(root).Latest;
            Require(flight.Parked.Length==1,"open an earlier parked flight");
            for(int i=0;i<4;i++)
            {
                var next=flight.Board(0);
                Require(store.Write(next),"save after boarding");
                flight=new JourneyStore(root).Latest;
                ShipRecord expected=i%2==0?dray:swift;
                Require(flight.Ship==expected.Ship && flight.Port.East==expected.Port.East &&
                    Math.Abs(flight.Now.Mark.East-expected.Port.East)<.001 && Math.Abs(flight.Now.Mark.North-expected.Port.North)<.001 &&
                    flight.Now.Pilot.Feet==flight.Hull.Side.Landing &&
                    flight.Cargo[0].Id==expected.Cargo[0].Id && flight.Strikes[0].Speed==expected.Strikes[0].Speed &&
                    flight.Charge==expected.Charge && flight.Integrity==expected.Integrity &&
                    flight.Tanks.Fresh==80 && flight.Tanks.Grey==expected.Tanks.Grey &&
                    (flight.Hull==ShipType.Swift ? flight.Now.Hatch : flight.Cells[0].Charge==1.25),
                    "Continue in the same hull with its own cargo, dent, cells and tanks");
            }
            saved.Parked[0].Ship=int.MaxValue;
            Require(store.Write(saved) && new JourneyStore(root).Latest.Parked[0].Ship==int.MaxValue,"unknown parked hull kept");
            saved.Parked[1].Port.Pose=default;
            Require(!store.Write(saved),"bad parked attitude refused");
            FileRecord(Path.Combine(root,"Journey.sav"),JsonUtility.ToJson(saved));
            var recovered=new JourneyStore(root);
            Require(!recovered.Recovered && recovered.Latest is { Credits:1200, Parked:{ Length:0 } },
                "a damaged list leaves the current flight playable");
        }

        static void SounderTransfer(string root)
        {
            string file=Path.Combine(root,"Journey.sav");
            var input=Sample();
            input.Ship=JourneyRecord.SounderId;
            input.Sounder=true;
            var trike=VehicleHold.Freighter.Start(VehicleSpec.Trike);
            var drover=VehicleHold.Freighter.Start(VehicleSpec.Drover);
            input.Trike=new TrikeRecord { Present=true, Fuel=2, Parked=true, Position=trike.position, Rotation=trike.rotation };
            input.Drover=new TrikeRecord { Present=true, Parked=true, Position=drover.position, Rotation=drover.rotation };
            input.Now=new FlightRecord
            {
                Present=true, Hatch=true, Slide=1, Stern=true, Ramp=1,
                Course=new VesselCourse { Present=true, World=1, Position=new double3(0,OceanWorld.RadiusOf(1)+400,0), Pose=input.Port.Pose },
                Pilot=new PilotRecord { Present=true, Feet=new(0,.02f,-14), Heading=73, Hand=1 }
            };
            input.Cargo=new Shipment[CourierManifest.Limit];
            for(int i=0;i<input.Cargo.Length;i++)
            {
                var job=input.Cargo[i]=Sample().Cargo[0];
                job.Slot=i;
                job.Id=(i+1).ToString("x32");
                job.Rest=new(1,.2f,-11-i*.25f);
            }
            FileRecord(file+".bak",JsonUtility.ToJson(input));
            File.WriteAllText(file,"truncated");
            var store=new JourneyStore(root);
            var saved=store.Latest;
            Require(store.Recovered && saved is { Ship:3, Sounder:false } && saved.Focus==2 && saved.Credits==1200 &&
                saved.Now.Present && saved.Now.Course.Pose==input.Port.Pose && saved.Now.Course.Position.Equals(input.Now.Course.Position) &&
                saved.Now.Pilot.Feet==ShipType.Dray.Deck.Spawn && saved.Now.Pilot.Hand==1 && saved.Now.Pilot.Heading==73 &&
                saved.Now.Hatch && saved.Now.Stern && saved.Now.Ramp==1,"loaded backup keeps course, doors and pilot on a safe deck");
            Require(saved.Trike.Parked && saved.Trike.Position==VehicleHold.Hauler.Start(VehicleSpec.Trike).position &&
                saved.Trike.Rotation==VehicleHold.Hauler.Start(VehicleSpec.Trike).rotation &&
                saved.Drover.Parked && saved.Drover.Position==VehicleHold.Hauler.Start(VehicleSpec.Drover).position,
                "both parked vehicles move to the Dray berths");
            var cells=new CellLedger();
            Require(cells.Restore(saved.Cells) && Math.Abs(cells.Stored(CellPlace.Bay,0,0)-input.Trike.KWh)<.0001,
                "old tank becomes a quarter charge before the flag clears");
            for(int i=0;i<input.Cargo.Length;i++)
            {
                var job=saved.Cargo[i];
                Require(job.Id==input.Cargo[i].Id && VehicleHold.Hauler.Holds(job.Rest-Vector3.up*ShipCargo.Feet) &&
                    Array.TrueForAll(saved.Cargo,other=>job==other || Mathf.Abs(job.Rest.x-other.Rest.x)>FreightCase.Size.x ||
                        Mathf.Abs(job.Rest.z-other.Rest.z)>FreightCase.Size.z),"case "+i+" has its own floor space");
            }
            Require(store.Write(saved) && new JourneyStore(root).Latest is { Ship:3, Sounder:false } again &&
                again.Cargo[23].Rest==saved.Cargo[23].Rest && again.Cells[0].Charge==saved.Cells[0].Charge,
                "the next Continue keeps the Dray load and charge");
        }

        static void CheckTrike(JourneyRecord state)
        {
            var old=JsonUtility.ToJson(state).Replace("\"Trike\":"+JsonUtility.ToJson(state.Trike)+",","");
            var legacy=JsonUtility.FromJson<JourneyRecord>(old);
            Require(!old.Contains("\"Trike\":") && legacy.Valid() && !legacy.Trike.Parked &&
                legacy.Trike.KWh==CargoTrike.BatteryKWh,"earlier save starts charged in the default berth");
            state.Trike=new TrikeRecord { Present=true, Fuel=2 };
            Require(state.Valid() && state.Trike.KWh==CargoTrike.BatteryKWh*.25f,
                "a quarter tank in an earlier save becomes a quarter charge");
            state.Trike=new TrikeRecord { Present=true, Electric=true, Charge=float.NaN };
            Require(!state.Valid(),"non-finite trike charge rejected");
            state.Trike.Charge=CargoTrike.BatteryKWh+1;
            Require(!state.Valid(),"overcharged trike rejected");
            state.Trike.Charge=-1;
            Require(!state.Valid(),"negative trike charge rejected");
            state.Trike.Charge=0;
            var empty=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(state));
            Require(empty.Valid() && !empty.Trike.Parked && empty.Trike.KWh==0,
                "a flat trike on the surface stays flat when recalled to the ship");
            state.Trike.Parked=true;
            state.Trike.Position=VehicleHold.Hauler.Start(VehicleSpec.Trike).position+new Vector3(.18f,0,.1f);
            Require(!state.Valid(),"zero rotation rejected");
            state.Trike.Rotation=Quaternion.Euler(0,174,0);
            var outside=state.Trike;
            outside.Position.z=-40;
            Require(!outside.Valid(VehicleHold.Hauler) && !state.Trike.Valid(null),"outside berth and wrong ship rejected");
            state.Trike.Charge=CargoTrike.BatteryKWh*.375f;
            Require(state.Valid(),"partially charged trike parked away from default berth");
        }

        internal sealed class Flat : IHomeWorld
        {
            public bool Ground(int world,double east,double north,out float height) { height=5; return true; }
            public HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind) => HomeRefusal.None;
            public bool Reaches(int peer,HomeSite site,Vector3 local) => true;
            public bool ShipNear(int peer,int world,double east,double north) => true;
            public bool MayBuild(int peer,int owner) => true;
            public HomeRefusal Standing(HomeSite site,in HomeFitting spot) => HomeRefusal.None;
            public bool Celled(int slot) => false;
            public HomeRefusal AtPort(int peer,int ship,HomeSite site) => HomeRefusal.None;
            public bool Trodden(HomeSite site,in HomeFitting spot) => false;
            public bool Present(int peer,HomeSite site) => true;
        }

        static void Grips(string root)
        {
            var grip=ItemStack.Of(Tool.Grip);
            Require(grip.Valid && grip.Mode==GripMode.Dig && !ItemStack.Of(Tool.Grip,2).Valid,
                "a single multi-tool starts in Dig");
            grip.Level=true;
            foreach(var mode in new[]{GripMode.Dig,GripMode.Scan,GripMode.Look})
            {
                grip.Mode=mode;
                Require(grip.Valid && Mathf.Approximately(grip.Kg,Items.Of(Tool.Mover).Kg+
                    Items.Of(Tool.Detector).Kg+Items.Of(Tool.Monocular).Kg),"same mass in "+mode);
            }
            var world=new Flat();
            var ledger=new HomeLedger();
            ledger.Provision(0,HomeLedger.Issued);
            Require(ledger.Commit(new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Deck, Key=HomeShape.Origin,
                Anchor=new HomeAnchor { Level=5.4f } },world,out var site)==HomeRefusal.None &&
                ledger.Commit(new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Locker, Site=site.Id, Revision=site.Revision,
                    Spot=new HomeFitting { Mount=HomeMount.Floor } },world,out _)==HomeRefusal.None,"place a locker for the grip");
            var pack=new Inventory();
            Require(pack.Store.Used==4 && pack[7]==Tool.Builder && pack[0]==Tool.Cartridge && pack[4]==Tool.Kit && pack[5]==Tool.None &&
                pack[6]==Tool.Grip,"free flight puts the Builder beside the claw and leaves foam on the ship");
            pack.LoadBelt(true);
            Require(pack.Store.Used==4 && pack[0]==Tool.Grip && pack[1]==Tool.Builder && pack[2]==Tool.Kit && pack[3]==Tool.Cartridge,
                "a poor start puts the Builder next to the claw");
            Require(pack.Store.Owns(Tool.Mover) && pack.Store.Owns(Tool.Builder) && pack.Store.Holds(Tool.Builder)==1 &&
                !pack.Store.Owns(Tool.Foam),"fitted heads count as owned but stay on the grip");
            var legacy=new JourneyRecord { Poor=true };
            pack.Capture(legacy);
            legacy.BuilderIssued=false;
            legacy.Pack[0].Mode=GripMode.LegacyBuild;
            legacy.Pack[0].Level=true;
            for(int i=1;i<Inventory.BeltSize;i++) legacy.Pack[i]=ItemStack.Of(Tool.Lamp);
            pack.Restore(legacy);
            Require(pack[Inventory.BeltSize]==Tool.Builder && pack.Store.Holds(Tool.Lamp)==7 &&
                pack.At(0) is { Mode:GripMode.Dig, Level:true },"a full belt sends the old claw's Builder to the pack");
            pack.Store.Take(Tool.Builder);
            pack.Capture(legacy);
            pack.Restore(legacy);
            Require(!pack.Store.Owns(Tool.Builder),"putting the Builder away does not issue another");
            pack.LoadBelt();
            pack.Store.Slots[7]=default;
            pack.Store.Slots[1]=ItemStack.Of(Tool.Monocular);
            pack.Store.Slots[2]=ItemStack.Of(Tool.Detector);
            pack.Store.Slots[6]=ItemStack.Of(Tool.Mover);
            pack.Store.Slots[3]=ItemStack.Of(Tool.Builder);
            var data=Sample();
            data.Slots=null;
            data.Reserve=0;
            pack.Capture(data);
            var disk=new JourneyStore(root);
            site.Lockers[1].Slots[10]=ItemStack.Of(Tool.Mover);
            data.Homes=HomeRecord.Capture(ledger,0);
            Require(disk.Write(data),"save a locker before the first multi-tool");
            var bytes=File.ReadAllBytes(Path.Combine(root,"Journey.sav"));
            string json=Encoding.UTF8.GetString(bytes,0,bytes.Length-32);
            var old=new JourneyStore(root).Latest;
            Require(old.Pack[1].Item==Tool.Monocular && old.Pack[2].Item==Tool.Detector &&
                old.Pack[3].Item==Tool.Builder && old.Pack[6].Item==Tool.Mover,"four loose tools reopen in their original slots");
            Require(data.Version<JourneyRecord.Grips && !json.Contains("\"Mode\":") && !json.Contains("\"Level\":false") &&
                old.Homes.Sites[0].Lockers[0].Slots[10].Item==Tool.Mover,
                "old locker slots keep their original fields and places");

            var ship=new ItemStore(ItemStore.Ship);
            var closet=ItemStore.Closet();
            foreach(var store in new[]{pack.Store,ship,closet,site.Lockers[1]})
            {
                store.Slots[10]=ItemStack.Of(Tool.Mover);
                store.Slots[11]=ItemStack.Of(Tool.Builder);
                store.Slots[12]=grip;
            }
            pack.Store.Slots[7]=ItemStack.Of(Tool.Grip);
            pack.Capture(data);
            data.Stores=ship.Slots;
            data.Closet=closet.Slots;
            data.Homes=HomeRecord.Capture(ledger,0);
            Require(disk.Write(data),"save grips and loose tools");
            data.Homes.Sites[0].Lockers[0].Slots[12].Mode=(GripMode)99;
            Require(!disk.Write(data),"a damaged locker cannot replace a good flight");
            var saved=new JourneyStore(root).Latest;
            pack.Restore(saved);
            HomeRecord.Restore(saved.Homes,ledger,0,world);
            Require(saved.Version==JourneyRecord.Grips && pack.Store.Slots[7].Equals(ItemStack.Of(Tool.Grip)) &&
                pack[6]==Tool.Mover && pack[3]==Tool.Builder && ship.Load(saved.Stores) && closet.Load(saved.Closet),
                "the belt keeps the loose pair and its own multi-tool");
            foreach(var store in new[]{pack.Store,ship,closet,ledger.Sites[0].Lockers[1]})
                Require(store.Slots[10].Equals(ItemStack.Of(Tool.Mover)) && store.Slots[11].Equals(ItemStack.Of(Tool.Builder)) &&
                    store.Slots[12].Equals(grip),"loose tools, mode and Level return in place");
        }

        static void CheckHomes(JourneyStore store,string root,JourneyRecord former)
        {
            var world=new Flat();
            var ledger=new HomeLedger();
            HomeRecord.Restore(former.Homes,ledger,0,world);
            Require(ledger.Sites.Count==0 && ledger.Stock(0)==HomeLedger.Issued,"a 0027 journey gets 1,200 kg of stock once");
            var kit=new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor, Anchor=new HomeAnchor { World=1, East=30, North=-406700.25, Level=5.3f, Heading=35 } };
            Require(ledger.Commit(kit,world,out var site)==HomeRefusal.None,"pitch a shelter");
            site.Name="Low Harbour";
            var data=Sample();
            data.Slots=null;
            data.Reserve=0;
            var pack=new Inventory();
            pack.Draw(498.25);
            pack.Store.Slots[9]=ItemStack.Of(Inventory.Tool.Kit,CrateShelf.Stack);
            pack.Capture(data);
            data.Stores=new ItemStore(ItemStore.Ship).Slots;
            data.Homes=HomeRecord.Capture(ledger,0);
            Require(store.Write(data),"a journey with a home can be written");
            var saved=new JourneyStore(root).Latest;
            var again=new Inventory();
            again.Restore(saved);
            Require(again.Reserve==101.75 && again.Store.Slots[9].Count==CrateShelf.Stack && again[6]==Inventory.Tool.Grip,"stacks and a part-used bottle survive");
            var back=new HomeLedger();
            HomeRecord.Restore(saved.Homes,back,0,world);
            Require(back.Sites.Count==1 && back.Sites[0].Parts.Count==6 && back.Sites[0].Name=="Low Harbour" && back.Sites[0].Anchor.Equals(site.Anchor) &&
                back.Stock(0)==HomeLedger.Issued,"the home stands where it stood");
            // The first saves with homes had no power in them.
            var before=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(saved.Homes));
            before.Sites[0].Power=null;
            before.Sites[0].Epoch=before.Sites[0].Weather=0;
            HomeRecord.Restore(before,back,0,world);
            Require(back.Sites.Count==1 && back.Sites[0].Power.Reserves.Count==1 && back.Sites[0].Power.Stored==HomePower.Reserve && double.IsNaN(back.Sites[0].Epoch),
                "a home from before there was power has a full shelter door and a clock that has not started");
            HomeRefusal Fit(HomeKind kind,Vector3 at) => ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=kind,
                Spot=new HomeFitting { Kind=kind, Mount=HomeMount.Ground, X=(short)(at.x*20), Y=(short)(at.y*20), Z=(short)(at.z*20) } },world,out _);
            Require(Fit(HomeKind.Battery,new Vector3(5,-.3f,0))==HomeRefusal.None && Fit(HomeKind.PowerPost,new Vector3(8,-.3f,0))==HomeRefusal.None &&
                Fit(HomeKind.Dock,new Vector3(12,-.3f,0))==HomeRefusal.None && Fit(HomeKind.Turbine,new Vector3(16,-.3f,0))==HomeRefusal.None,"a battery, a post, a dock and a turbine");
            site.Power.Set(1,true,7.0625);
            site.Clock(1234.5,99000.25);
            site.Cable=new HomeCable { Carrier=-1, Ship=0, Lever=HomeLever.ToShip };
            data.Homes=HomeRecord.Capture(ledger,0);
            Require(store.Write(data),"power is written with the home");
            HomeRecord.Restore(new JourneyStore(root).Latest.Homes,back,0,world);
            var lit=back.Sites[0];
            Require(lit.Power.Of(1)==7.0625 && lit.Epoch==1234.5 && lit.Weather==99000.25 && lit.Cable.Ship==0 && lit.Cable.Lever==HomeLever.ToShip && lit.Power.Makers.Count==1 &&
                HomeShape.Socket(lit.Fittings[3].State)==0,"charge, clocks, cable and sockets come back exactly");
            saved.Homes.Sites[0].Panels="AAAA/w==";
            Require(saved.Valid() && store.Write(saved),"a damaged home is no reason to lose a journey");
            var after=new JourneyStore(root).Latest;
            HomeRecord.Restore(after.Homes,back,0,world);
            Require(back.Sites.Count==0 && after.Credits==1200 && after.Cargo.Length==1,"the home is left out and everything else is there");
            saved.Pack[9].Count=CrateShelf.Stack+1;
            Require(!store.Write(saved),"an impossible stack is not saved");
            Require(store.Write(Sample()),"put the older journey back");
        }

        // Leaves the Drover parked with one case strapped down, for the restart below.
        static void CheckDrover(JourneyRecord state)
        {
            string json=JsonUtility.ToJson(state), drover=JsonUtility.ToJson(state.Drover);
            // Wells also have a Bed. Only the shipment loses its vehicle receiver.
            string cargo=JsonUtility.ToJson(state.Cargo[0]);
            string former=cargo.Replace(",\"Bed\":0","");
            var old=json.Replace("\"Drover\":"+drover+",","").Replace("\"DroverAir\":0.0,","").Replace(cargo,former);
            Require(!old.Contains("Drover") && !former.Contains("\"Bed\"") && old.Contains(former),"a journey as build 0030 wrote it");
            var legacy=JsonUtility.FromJson<JourneyRecord>(old);
            Require(legacy.Valid() && !legacy.Drover.Present && legacy.Cargo[0].Bed==0,"still loads, without a Drover on record");
            var berth=VehicleHold.Hauler.Start(VehicleSpec.Drover);
            state.Drover=new TrikeRecord { Present=true, Parked=true, Position=berth.position, Rotation=berth.rotation };
            state.DroverAir=311.5f;
            Require(state.Valid() && !state.Drover.Valid(null,VehicleSpec.Drover),"the Drover parks only in a vehicle hold");
            state.Drover.Position.x=-1.9f;
            Require(state.Drover.Valid(VehicleHold.Hauler) && !state.Valid(),"not through the port wall, where the narrower trike would still fit");
            state.Drover.Position.x=berth.position.x;
            state.DroverAir=float.NaN;
            Require(!state.Valid(),"non-finite air rejected");
            state.DroverAir=311.5f;
            var job=state.Cargo[0];
            (job.Stage,job.Bed)=(FreightStage.Strapped,3);
            Require(state.Valid(),"a case strapped to its second receiver");
            job.Bed=4;
            Require(!state.Valid(),"but not to a vehicle the ship does not have");
            job.Bed=1;
            Require(!state.Valid(),"nor to the trike");
            job.Bed=3;
            var kept=state.Drover;
            state.Drover=default;
            Require(!state.Valid(),"nor to a Drover that is not on record");
            state.Drover=kept;
        }

        // Before schema 5 all worlds had one size, whichever of the four versions
        // a flight was written in. The ship, its orders and the named places move
        // to dry ground at the same latitude and longitude. Nothing earned is lost.
        static void CheckResize(string root,string file)
        {
            const double Former=1_700_000;
            JourneyRecord Moved(JourneyRecord old)
            {
                FileRecord(file,JsonUtility.ToJson(old));
                return new JourneyStore(root).Latest;
            }
            for(int version=1;version<JourneyRecord.Sized;version++)
            for(int n=0;n<=OceanWorld.PlanetCount;n++)
            {
                // The last one stood on a shore of Vesper that is open sea now.
                int world=n%OceanWorld.PlanetCount, abroad=(world+1)%OceanWorld.PlanetCount;
                bool drowned=n==OceanWorld.PlanetCount;
                var old=Sample();
                old.Version=version;
                // Half of a former day after a new game began.
                old.Epoch=1_418_775*.5;
                double lat=drowned?.656:.31-.21*world, lon=drowned?-1.035:2.9-1.7*world;
                old.Port.World=world;
                old.Port.East=lat*Former;
                old.Port.North=lon*Former;
                var job=new Shipment { Origin=world, Destination=(world+1)%OceanWorld.WorldCount, Kind=FreightKind.Dispatch,
                    Name=new[]{"Tide survey","Storm recorder","Seed archive","Ice core","Seismometers"}[(world+1)%OceanWorld.WorldCount] };
                LegacyFreight.Reprice(job);
                job.Id=old.Cargo[0].Id;
                job.Slot=2;
                job.PickupEast=old.Port.East+12;
                job.PickupNorth=old.Port.North-5;
                job.DropEast=2_600_000;
                job.DropNorth=-5_300_000;
                job.Fee+=40;
                old.Cargo=new[] { job };
                old.Cells=new[] { new FuelCell { Id=1, Place=CellPlace.Ground, Ship=-1, World=world, East=old.Port.East, North=old.Port.North } };
                old.Trodden=new[] { "crushed" };
                old.SurfacePins=new()
                {
                    new() { World=world, Latitude=lat, Longitude=lon, Name="Ship", Kind=(int)PlaceKind.Ship },
                    new() { World=world, Latitude=lat+90/Former, Longitude=lon-160/Former, Name="Home", Kind=(int)PlaceKind.Home, Followed=true },
                    new() { World=abroad, Latitude=.41, Longitude=-2.2, Name="Far", Kind=(int)PlaceKind.View }
                };
                var moved=Moved(old);
                string from=$"version {version}, {OceanWorld.Name(world)}{(drowned?", drowned":"")}: ";
                double r=OceanWorld.RadiusOf(world);
                Require(moved!=null && moved.Version==JourneyRecord.Schema && moved.Credits==old.Credits &&
                    Math.Abs(moved.Port.East/r-lat)*r<61000 && Math.Abs(moved.Port.North/r-lon)*r<(drowned?200000:61000),
                    from+"a flight parked at the old size resumes near the same latitude and longitude");
                double3 Star(int body,double epoch) => math.normalize(SolarSystem.Centre(epoch)-BinarySystem.Centre(body,epoch));
                Require(math.dot(Star(world,moved.Epoch),Star(0,0))<-.95,from+"its star stands where it stood when the flight was left");
                Require(OceanWorld.TryLand(world,moved.Port.East,moved.Port.North,out float deck,out var up) && up.y>.96f &&
                    Mathf.Abs(deck-moved.Port.Deck)<.001f && moved.Cells[0].Place==CellPlace.Lost && !(moved.Trodden?.Length>0),
                    from+"its ship stands on level ground, and what lay on the old one is gone");
                var order=moved.Cargo[0];
                Require(order.PickupEast==moved.Port.East+FreightRoute.Apron && order.PickupNorth==moved.Port.North && order.PickupApron &&
                    OceanWorld.TryLand(order.Destination,order.DropEast,order.DropNorth,out _,out _) &&
                    order.Cost==job.Cost && order.Fee==job.Fee-40,from+"its order waits beside it and is due on dry land at today's rate");
                var pins=moved.SurfacePins;
                Require(pins.Count==3 && pins[0].Name=="Ship" && pins[1].Name=="Home" && pins[1].Followed && pins[2].Name=="Far" && pins[2].Kind==(int)PlaceKind.View &&
                    Math.Abs(pins[0].Latitude*r-moved.Port.East)<.01 && Math.Abs(pins[0].Longitude*r-moved.Port.North)<.01,
                    from+"named places keep their names, and the one at the ship is still at the ship");
                double size=OceanWorld.RadiusOf(abroad);
                bool Dry(int body,SurfacePinRecord pin) => OceanWorld.IntactHeight(body,pin.Latitude*OceanWorld.RadiusOf(body),pin.Longitude*OceanWorld.RadiusOf(body),0)>=0;
                Require(Dry(world,pins[1]) && Dry(abroad,pins[2]) && Math.Abs(pins[1].Latitude*r-moved.Port.East-90)<61000 &&
                    Math.Abs(pins[2].Latitude-.41)*size<61000 && Math.Abs(pins[2].Longitude+2.2)*size<200000,from+"every place lies on dry ground near where it was");
            }
            // The coast around the first landing has not changed. A flight left
            // there goes on at the same spot, with home as far away as it was.
            var close=Sample();
            close.Version=2;
            close.Port.World=0;
            close.Port.East=-4083;
            close.Port.North=35720;
            close.SurfacePins=new() { new() { World=0, Latitude=(-4083+90)/Former, Longitude=(35720-80)/Former, Name="Home" } };
            var kept=Moved(close);
            Require(kept!=null && Math.Abs(kept.Port.East+4083)<3000 && Math.Abs(kept.Port.North-35720)<3000 &&
                Math.Abs(kept.SurfacePins[0].Latitude*OceanWorld.RadiusOf(0)-kept.Port.East-90)<.01 &&
                Math.Abs(kept.SurfacePins[0].Longitude*OceanWorld.RadiusOf(0)-kept.Port.North+80)<.01,"a flight near the first landing stays on its shore beside its home");
            var again=Sample();
            Require(Moved(again) is { } same && same.Port.East==again.Port.East && same.Epoch==again.Epoch,"a flight in the current version is left alone");
            var broken=Sample();
            broken.Version=1;
            broken.Port.East=1e300;
            FileRecord(file,JsonUtility.ToJson(broken));
            var store=new JourneyStore(root);
            Require(store.Recovered || store.Latest==null,"an older flight from nowhere is refused");
        }

        // The ground of the worlds as they are now, for homes that a save brings.
        sealed class Earth : IHomeWorld
        {
            public bool Ground(int world,double east,double north,out float height)
            {
                height=0;
                if(!OceanWorld.TryLand(world,east,north,out float deck,out _)) return false;
                height=deck+LandingGear.Feet[0].y;
                return true;
            }
            public HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind) => HomeRefusal.None;
            public bool Reaches(int peer,HomeSite site,Vector3 local) => true;
            public bool ShipNear(int peer,int world,double east,double north) => true;
            public bool MayBuild(int peer,int owner) => true;
            public HomeRefusal Standing(HomeSite site,in HomeFitting spot) => HomeRefusal.None;
            public bool Celled(int slot) => false;
            public HomeRefusal AtPort(int peer,int ship,HomeSite site) => HomeRefusal.None;
            public bool Trodden(HomeSite site,in HomeFitting spot) => false;
            public bool Present(int peer,HomeSite site) => true;
        }

        // Homes, and what was left outside, from before the worlds had sizes.
        static void CheckYard(string root,string file)
        {
            const double Former=1_700_000, Round=2*Math.PI*Former;
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            foreach(bool near in new[]{true,false})
            {
                var flat=new Flat();
                var ledger=new HomeLedger();
                ledger.Provision(0,20000);
                double east=near?-38448:-.21*Former, north=near?-61088:1.3*Former;
                HomeSite Raise(double e,double n,float heading)
                {
                    int x=HomeShape.X(HomeShape.Origin), z=HomeShape.Z(HomeShape.Origin), s=HomeShape.Storey(HomeShape.Origin);
                    var edit=new HomeEdit { Action=HomeAction.Place, Key=HomeShape.Origin, Kind=HomeKind.Deck, Anchor=new HomeAnchor { World=world, East=e, North=n, Level=5.4f, Heading=heading } };
                    Require(ledger.Commit(edit,flat,out var site)==HomeRefusal.None,"a first deck");
                    for(int i=1;i<8;i++)
                    {
                        edit=new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Key=HomeShape.Key(x+i%4,z+i/4,s,HomeShape.Floor), Kind=HomeKind.Deck };
                        Require(ledger.Commit(edit,flat,out _)==HomeRefusal.None,"another deck");
                    }
                    edit=new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=HomeKind.Battery,
                        Spot=new HomeFitting { Kind=HomeKind.Battery, Mount=HomeMount.Ground, X=-100, Y=-8, Z=0 } };
                    Require(ledger.Commit(edit,flat,out _)==HomeRefusal.None,"a battery in the yard");
                    site.Clock(699900,15670);
                    return site;
                }
                var beside=Raise(east+28,north-8,110);
                var far=Raise(east+70000,north+119000,100);
                var neighbour=Raise(east+70000-6.5,north+119000+26,20);
                var old=Sample();
                old.Version=4; // What a case on the ground was written as.
                old.Epoch=700000;
                old.Port=new Mooring { World=world, East=east, North=north, Deck=7.9f, Pose=Quaternion.Euler(150,40,0), Buried=true };
                old.Homes=HomeRecord.Capture(ledger,0);
                for(int i=0;i<old.Homes.Sites.Length;i++) old.Homes.Sites[i].Radius=Former;
                old.Ground="AAAA";
                old.Life="AAAA";
                var job=old.Cargo[0];
                job.Stage=FreightStage.Ground;
                job.Spot=new Perch { World=world, East=far.Anchor.East-9, North=far.Anchor.North, Radius=Former, Level=5, Pose=Quaternion.identity };
                old.Trike=new TrikeRecord { Present=true, Afield=true, World=world, East=east-30, North=north+12, Radius=Former, Position=new Vector3(0,6,0), Rotation=Quaternion.identity };
                old.SurfacePins=new() { new() { World=world, Latitude=(far.Anchor.East+40)/Former, Longitude=(far.Anchor.North-30)/Former, Name="Garden" } };
                FileRecord(file,JsonUtility.ToJson(old));
                var watch=System.Diagnostics.Stopwatch.StartNew();
                var store=new JourneyStore(root);
                long ms=watch.ElapsedMilliseconds;
                var moved=store.Latest;
                string from=$"{OceanWorld.Name(world)} {(near?"near the landing":"far out")}: ";
                double r=OceanWorld.RadiusOf(world), turn=2*Math.PI*r;
                double Apart(double e,double n,double a,double b) => Math.Sqrt((e-a)*(e-a)+Math.Pow(Math.IEEERemainder(n-b,turn),2));
                Require(moved is { Version:JourneyRecord.Schema } && !moved.Port.Buried && string.IsNullOrEmpty(moved.Ground) && string.IsNullOrEmpty(moved.Life) &&
                    (moved.Port.Pose*Vector3.up).y>.96f && OceanWorld.TryLand(world,moved.Port.East,moved.Port.North,out float deck,out _) && Mathf.Abs(deck-moved.Port.Deck)<.001f,
                    from+$"a buried ship stands on its gear on level ground, after {ms} ms");
                var earth=new Earth();
                var back=new HomeLedger();
                HomeRecord.Restore(moved.Homes,back,0,earth);
                Require(back.Sites.Count==3 && back.Unread.Count==0,from+"all three homes are read");
                foreach(var site in back.Sites)
                {
                    int held=0;
                    foreach(var key in site.Parts.Keys) if(HomeLedger.Grounded(site,key,earth)) held++;
                    var battery=site.Fittings[1];
                    site.Plan(battery.Position,out double e,out double n);
                    float level=site.Anchor.Level;
                    Require(held==8 && site.Bearing.Count==8 && earth.Ground(world,e,n,out float soil) && Mathf.Abs(soil-level-battery.Position.y)<.06f && !back.Reseat(site,earth) && site.Anchor.Level==level,
                        from+$"home {site.Id} stands on all its legs, level {level:F2}, with its battery on the ground");
                }
                var (one,two,three)=(back.Find(beside.Id).Anchor,back.Find(far.Id).Anchor,back.Find(neighbour.Id).Anchor);
                double ship=Apart(one.East,one.North,moved.Port.East,moved.Port.North);
                Require(ship is >25 and <700,from+$"the home by the ship is {ship:F0} m from it");
                Require(Math.Abs(Apart(two.East,two.North,three.East,three.North)-Math.Sqrt(6.5*6.5+26*26))<.02 && three.Heading==20,from+"two homes side by side moved as one");
                double scale=near?1:r/Former, strayed=Apart(two.East,two.North,far.Anchor.East*scale,far.Anchor.North*scale);
                bool drowned=OceanWorld.IntactHeight(world,far.Anchor.East*scale,Math.IEEERemainder(far.Anchor.North*scale,turn),0)<0;
                Require(strayed<(drowned?200000:700),from+$"the far home is {strayed:F0} m from where it stood{(drowned?", which is under water":"")}");
                var spot=moved.Cargo[0].Spot;
                Require(spot.Valid && !spot.Sunk && spot.Radius==r && earth.Ground(world,spot.East,spot.North,out float under) && Mathf.Abs(spot.Level-under-LeftCases.Stoop)<.01f &&
                    Apart(spot.East,spot.North,two.East,two.North)<60,from+"the case beside it lies on the ground beside it still");
                var trike=moved.Trike;
                Require(trike.Afield && earth.Ground(world,trike.East,trike.North,out under) && Mathf.Abs(trike.Position.y-under)<.01f &&
                    Apart(trike.East,trike.North,moved.Port.East,moved.Port.North) is >24 and <120,from+"the trike waits by the ship");
                var pin=moved.SurfacePins[0];
                Require(Apart(pin.Latitude*r,pin.Longitude*r,two.East,two.North) is >49.9 and <50.1,from+"and the garden is where the home is");
                double behind=moved.Epoch-moved.Homes.Sites[0].Epoch;
                Require(Math.Abs(behind-100)<.01 && moved.Homes.Sites[0].Weather==15670,from+"no days have passed in the homes");
                Require(store.Write(moved) && new JourneyStore(root).Latest is { } twice && Apart(twice.Port.East,twice.Port.North,moved.Port.East,moved.Port.North)<.001 &&
                    Array.TrueForAll(new[]{0,1,2},i=>twice.Homes.Sites[i] is var a && moved.Homes.Sites[i] is var b && a.Fittings==b.Fittings && a.Panels==b.Panels &&
                        Apart(a.Anchor.East,a.Anchor.North,b.Anchor.East,b.Anchor.North)<.001 && a.Anchor.Level==b.Anchor.Level),from+"the moved flight is written once and stays");
            }
        }

        static FuelCell Fitted(CellLedger ledger,int bay) => ledger.At(CellPlace.Bay,0,bay);

        static void CheckCells(JourneyRecord state)
        {
            // Both older formats held one charge for the whole trike.
            foreach(var (trike,share,from) in new[]{
                (new TrikeRecord { Present=true, Fuel=2 },1.2,"a quarter tank in litres"),
                (new TrikeRecord { Present=true, Electric=true, Charge=6 },3.0,"a fixed battery"),
                (new TrikeRecord { Present=true, Electric=true },0.0,"a flat battery"),
                (default,FuelCell.Capacity,"no trike record")})
            {
                state.Trike=trike;
                state.Cells=null;
                var old=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(state));
                Require(old.Valid() && !(old.Cells?.Length>0),"save with "+from+" and no cells still loads");
                var ledger=new CellLedger();
                ledger.Migrate(0,old.Trike.KWh);
                Require(ledger.All.Count==4 && Math.Abs(Fitted(ledger,0).Charge-share)<1e-6 && Fitted(ledger,0).Charge==Fitted(ledger,1).Charge &&
                    ledger.Stored(CellPlace.Dock,0)==2*FuelCell.Capacity,from+" is split over the two fitted cells beside two full spares");
            }

            var kept=new CellLedger();
            kept.Issue(0);
            var carried=kept.At(CellPlace.Dock,0,1);
            kept.At(CellPlace.Bay,0,1).Charge=.75;
            var away=kept.At(CellPlace.Dock,0,0);
            Require(kept.Take(away.Id,away.Revision,0) && kept.SetDown(away.Id,away.Revision,0,new FuelCell { Place=CellPlace.Ground,
                World=1, East=18.678912345, North=-406712.120145, Position=new Vector3(0,6.25f,0), Rotation=Quaternion.Euler(3,73,0) }) &&
                kept.Take(carried.Id,carried.Revision,0),"scatter the cells");
            state.Cells=kept.Snapshot();
            Require(state.Valid(),"cells in a bay, in the hand and on the ground can be saved");
            var back=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(state));
            var restored=new CellLedger();
            Require(back.Valid() && restored.Restore(back.Cells) && restored.All.Count==4 && restored.Held(0)?.Id==carried.Id &&
                Fitted(restored,1).Charge==.75 && restored.Find(away.Id) is { Place:CellPlace.Ground, World:1, East:18.678912345, North:-406712.120145 } &&
                restored.At(CellPlace.Dock,0,0)==null,"every serial returns to its place with its own charge");
            state.Cells[0].Charge=double.NaN;
            Require(!state.Valid(),"non-finite cell charge rejected");
            state.Cells[0].Charge=FuelCell.Capacity+1;
            Require(!state.Valid(),"overcharged cell rejected");
            state.Cells[0].Charge=1;
            state.Cells[1].Id=state.Cells[0].Id;
            Require(!state.Valid(),"duplicate cell rejected");
            state.Cells=kept.Snapshot();
            state.Cells[0].Ship=3;
            Require(!state.Valid(),"a solo journey has no other ship to hold a cell");
            state.Cells=kept.Snapshot();
            state.Ship=ShipType.Kestrel.Id;
            Require(!CellRecord.Valid(state.Cells,false),"a Kestrel carries no fuel cells");
            int slot=3<<4|5;
            var left=kept.Held(0);
            Require(kept.Fit(left.Id,left.Revision,0,CellPlace.Home,-1,slot) && kept.At(CellPlace.Home,-1,slot)==left,"a cell goes into a socket at home");
            left.Charge=3.3125;
            state.Cells=new[]{left.Copy()};
            var parked=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(state));
            Require(CellRecord.Valid(parked.Cells,false) && parked.Cells[0].Charge==3.3125 && parked.Cells[0].Slot==slot,"a Kestrel flies on while a Dray cell stays at home");
            kept.Orphan(n=>false);
            Require(kept.Missing(0)?.Charge==3.3125,"a cell whose home is gone waits with the freight");
            state.Cells=kept.Snapshot();
            state.Ship=ShipType.Dray.Id;
            Require(state.Valid(),"saved cells accepted");
        }

        static void Exercise(string root)
        {
            string file=Path.Combine(root,"Journey.sav");
            var store=new JourneyStore(root);
            Require(store.Latest==null && store.Problem==null,"fresh installation has no campaign");
            File.WriteAllText(file+".tmp","partial write");
            Require(new JourneyStore(root).Latest==null,"incomplete temporary file ignored");
            var data=Sample();
            Require(store.Write(data),"first save");
            var saved=new JourneyStore(root).Latest;
            Require(saved!=null && saved.Seed==data.Seed && saved.Port.North==data.Port.North &&
                saved.Port.World==1 && saved.Epoch==data.Epoch && saved.Weather==data.Weather &&
                Quaternion.Angle(saved.Port.Pose,data.Port.Pose)<.01f,"seed, planet, heading, exact position and clocks survive");
            Require(saved.Ship==3 && !saved.Sounder && saved.Credits==1200 && saved.Focus==2 && saved.Cargo.Length==1 &&
                saved.Cargo[0].Slot==2 && saved.Cargo[0].Stage==FreightStage.Secured &&
                saved.Cargo[0].Id==data.Cargo[0].Id && saved.Cargo[0].Condition==.71f &&
                saved.Cargo[0].LoadedOnce,"sparse rack, held value and pickup history survive");
            Require(saved.Integrity==81.5f && saved.LostGear==4 && saved.Strikes[0].Speed==13 &&
                saved.Charge==data.Charge && saved.Cooling && saved.Heat==.67f,"ship wear and power survive");
            Require(!saved.Drift.Known,"a save without driven snow says so");
            data.Drift=new DriftRecord { Known=true,Load=new DriftLoad { Sides=new Vector4(.5f,0,.25f,0) },Way=Vector3.left,Turned=Vector3.back };
            var snowy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(data));
            Require(snowy.Valid() && snowy.Drift.Equals(data.Drift),"driven snow, its bare sides and both winds survive");
            snowy.Drift.Load.Sides.x=float.NaN;
            Require(snowy.Valid() && !snowy.Drift.Known,"unreadable snow never costs the journey");
            data.Drift=default;
            var pack=new Inventory();
            pack.Restore(saved);
            Require(pack[0]==Inventory.Tool.Cartridge && pack.Reserve==101.75,"partial cartridge survives");
            Require(pack[20]==Inventory.Tool.Monocular && pack.Selected==20 && pack[2]==Inventory.Tool.Detector,
                "tool placement and selection survive");
            Require(pack[3]==Inventory.Tool.Builder && pack[4]==Inventory.Tool.Kit && pack[6]==Inventory.Tool.Mover &&
                pack.Store.Holds(Inventory.Tool.Foam)==0 && pack.Store.Used==Items.Count-2,
                "a 0027 pack gains the builder, kit and soil hose on their own keys and no duplicate foam");
            var crowded=Sample();
            (crowded.Slots[2],crowded.Slots[4])=(Inventory.Tool.None,Inventory.Tool.Detector);
            pack.Restore(crowded);
            Require(pack[4]==Inventory.Tool.Detector && pack[3]==Inventory.Tool.Builder && pack[1]==Inventory.Tool.Kit,"a taken key keeps its tool and the kit takes the next free one");
            CheckHomes(store,root,data);
            var bad=Sample();
            bad.Slots[19]=Inventory.Tool.Monocular;
            Require(!store.Write(bad) && new JourneyStore(root).Latest.Credits==1200,
                "duplicate kit rejected without replacing valid save");
            bad=Sample();
            bad.Cargo[0].Condition=float.NaN;
            Require(!store.Write(bad),"non-finite freight rejected");
            var systems=Sample();
            var atmosphere=new ShipAir();
            atmosphere.Step(2,0,true,ShipType.Dray.Air,ramp:1);
            systems.Air=atmosphere.Capture();
            systems.Tanks=WaterState.Full;
            systems.Tanks.Draw(60,false,true,true);
            systems.Tanks.TryFlush();
            systems.Air.CargoOxygen=100;
            Require(!store.Write(systems),"oxygen cannot survive without pressure");
            systems.Air=atmosphere.Capture();
            systems.Tanks.Black=-1;
            Require(!store.Write(systems),"negative waste volume rejected");
            systems.Tanks.Black=WaterState.FlushLitres;
            systems.TrikeAir=TrikeTether.Capacity+1;
            Require(!store.Write(systems),"overfilled trike supply rejected");
            systems.TrikeAir=117.25f;
            CheckCells(systems);
            CheckTrike(systems);
            CheckDrover(systems);
            Require(store.Write(systems),"save distinct compartment and tank states");
            var restored=new JourneyStore(root).Latest;
            Require(restored.Trike.Parked && restored.Trike.Position==systems.Trike.Position &&
                restored.Trike.Rotation==systems.Trike.Rotation &&
                restored.Trike.KWh==systems.Trike.Charge,"trike keeps its charge in the Dray berth");
            Require(restored.Drover.Parked && restored.Drover.Position==VehicleHold.Hauler.Start(VehicleSpec.Drover).position && restored.DroverAir==311.5f &&
                restored.Cargo[0].Stage==FreightStage.Strapped && restored.Cargo[0].Bed==3,"the Drover's berth, its air and the case on its bed survive restart");
            Require(restored.Cells.Length==4 && Array.Exists(restored.Cells,c=>c.Place==CellPlace.Ground && c.World==1),
                "fuel cells survive restart");
            Require(restored.Air.CargoPressure==0 && restored.Air.CabinPressure>101 &&
                restored.Tanks.Grey==6 && restored.Tanks.Black==WaterState.FlushLitres &&
                restored.Tanks.Fresh==152.75 && restored.TrikeAir==117.25f,
                "sealed cabin, empty hold and all four tanks survive a save");
            var delivered=Sample();
            delivered.Credits+=500;
            delivered.Cargo=Array.Empty<Shipment>();
            delivered.Focus=0;
            Require(store.Write(delivered),"delivery and receipt commit together");
            var paid=new JourneyStore(root).Latest;
            Require(paid.Credits==1700 && paid.Cargo.Length==0,"settled cargo cannot be paid twice");

            var bytes=File.ReadAllBytes(file);
            bytes[bytes.Length/2]^=1;
            File.WriteAllBytes(file,bytes);
            store=new JourneyStore(root);
            Require(store.Recovered && store.Latest.Credits==1200 && store.Latest.Cargo.Length==1,
                "corruption recovers matching pre-payment balance and cargo together");
            Require(store.Write(delivered),"recovered file replaced");
            File.Delete(file);
            Require(new JourneyStore(root).Latest?.Credits==1200,"bad primary never rotated over backup");
            File.WriteAllText(file+".bak","truncated");
            var corrupt=new JourneyStore(root);
            Require(corrupt.Latest==null && corrupt.Problem!=null,"both copies unusable report safe failure");

            Require(corrupt.Write(delivered) && corrupt.Write(data),"manual replacement after unreadable files");
            CheckResize(root,file);
            CheckYard(root,file);
            data.Version=JourneyRecord.Schema+1;
            FileRecord(file,JsonUtility.ToJson(data));
            Require(new JourneyStore(root).Latest==null,"newer schema protected even with a valid earlier backup");
            data.Version=0;
            FileRecord(file,JsonUtility.ToJson(data));
            Require(new JourneyStore(root).Recovered,"a record without a version is damaged");
            var legacy=Sample();
            legacy.Version=1;
            FileRecord(file,JsonUtility.ToJson(legacy));
            Require(new JourneyStore(root).Latest?.Version==JourneyRecord.Schema,"a version 1 flight loads and is saved as the current one");
            var item=legacy.Cargo[0];
            item.Kind=(FreightKind)2;
            item.Name="Unlicensed isotopes";
            item.Fee*=3;
            string old=JsonUtility.ToJson(legacy).Replace("\"LoadedOnce\":true","\"Inspected\":true,\"LoadedOnce\":true");
            FileRecord(file,old);
            var recovered=new JourneyStore(root);
            var ledger=new CourierManifest();
            Require(!recovered.Recovered && recovered.Latest!=null && ledger.RestoreSaved(recovered.Latest) &&
                ledger.Count==0 && ledger.Credits==1200+item.Value,"original isotope shipment settles once");
            Require(recovered.Write(recovered.Latest) && new JourneyStore(root).Latest.Cargo.Length==0,
                "resaved cargo drops obsolete state");
            Require(!new JourneyStore(file).Write(delivered),"unwritable path remains non-fatal");
            Debug.Log("PASS journey storage checks completed");
        }
    }
}
