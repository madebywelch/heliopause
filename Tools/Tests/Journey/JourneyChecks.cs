#if UNITY_EDITOR
// Copy to Assets/Heliopause/Runtime in a disposable project. In batch mode
// run -executeMethod Heliopause.JourneyChecks.CheckFiles -quit.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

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
            var job=CourierManifest.Offer(0,1,FreightKind.Dispatch);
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
                Version=JourneyRecord.Schema, Seed=uint.MaxValue, Ship=ShipType.Sounder.Id, Sounder=true,
                Port=new Mooring { World=1, East=18.67891234, North=-406712.120145,
                    Deck=6.272f, Pose=Quaternion.Euler(0,73,0) },
                Credits=1200, Focus=2, Charge=2027.004113, Heat=.67f, Cooling=true,
                Integrity=81.5f, Pressure=98, Suit=570, Oxygen=92, LostGear=4,
                Weather=15670.25f, Epoch=167.1234, Target=2, ReactorOn=true,
                Strikes=new[] { new HullDamage.StrikeRecord
                    { Point=Vector3.forward, Normal=Vector3.back, Speed=13, Direct=true } },
                Cargo=new[] { job }
            };
            new Inventory().Capture(data);
            (data.Slots[1],data.Slots[20])=(data.Slots[20],data.Slots[1]);
            data.Selected=20;
            data.Reserve=101.75;
            return data;
        }

        public static void CheckFiles()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Run in batch mode");
            var dir=Directory.CreateDirectory(Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N")));
            try { OldSaveChecks.Files(dir.FullName); Exercise(dir.FullName); }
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

        static void CheckTrike(JourneyRecord state)
        {
            var old=JsonUtility.ToJson(state).Replace("\"Trike\":"+JsonUtility.ToJson(state.Trike)+",","");
            var legacy=JsonUtility.FromJson<JourneyRecord>(old);
            Require(!old.Contains("\"Trike\":") && legacy.Valid() && !legacy.Trike.Parked &&
                legacy.Trike.KWh==CargoTrike.BatteryKWh,"earlier Sounder save starts charged in the default berth");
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
            state.Trike.Position=new Vector3(TrikeModel.ParkX+.18f,TrikeModel.Deck,TrikeModel.Berth+.1f);
            Require(!state.Valid(),"zero rotation rejected");
            state.Trike.Rotation=Quaternion.Euler(0,174,0);
            var outside=state.Trike;
            outside.Position.z=-40;
            Require(!outside.Valid(true) && !state.Trike.Valid(false),"outside berth and wrong ship rejected");
            state.Trike.Charge=CargoTrike.BatteryKWh*.375f;
            Require(state.Valid(),"partially charged trike parked away from default berth");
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
            state.Sounder=false;
            Require(!CellRecord.Valid(state.Cells,false),"a Kestrel carries no fuel cells");
            state.Sounder=true;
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
            Require(saved.Sounder && saved.Credits==1200 && saved.Focus==2 && saved.Cargo.Length==1 &&
                saved.Cargo[0].Slot==2 && saved.Cargo[0].Stage==FreightStage.Secured &&
                saved.Cargo[0].Id==data.Cargo[0].Id && saved.Cargo[0].Condition==.71f &&
                saved.Cargo[0].LoadedOnce,"sparse rack, held value and pickup history survive");
            Require(saved.Integrity==81.5f && saved.LostGear==4 && saved.Strikes[0].Speed==13 &&
                saved.Charge==data.Charge && saved.Cooling && saved.Heat==.67f,"ship wear and power survive");
            var pack=new Inventory();
            pack.Restore(saved);
            Require(pack[1]==Inventory.Tool.None && pack[20]==Inventory.Tool.Monocular && pack.Selected==20 &&
                pack.Reserve==101.75,"tool placement and partial cartridge survive");
            var bad=Sample();
            bad.Slots[19]=Inventory.Tool.Monocular;
            Require(!store.Write(bad) && new JourneyStore(root).Latest.Credits==1200,
                "duplicate kit rejected without replacing valid save");
            bad=Sample();
            bad.Cargo[0].Condition=float.NaN;
            Require(!store.Write(bad),"non-finite freight rejected");
            var systems=Sample();
            var atmosphere=new ShipAir();
            atmosphere.Step(2,0,true,true,true,ramp:1);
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
            Require(store.Write(systems),"save distinct compartment and tank states");
            var restored=new JourneyStore(root).Latest;
            Require(restored.Trike.Parked && restored.Trike.Position==systems.Trike.Position &&
                Mathf.Abs(Quaternion.Dot(restored.Trike.Rotation,systems.Trike.Rotation))>.999999f &&
                restored.Trike.KWh==systems.Trike.Charge,"trike parking position, heading and charge survive restart");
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
            Require(old.Contains("\"Inspected\":true") && !recovered.Recovered && recovered.Latest!=null &&
                ledger.Restore(recovered.Latest.Cargo,recovered.Latest.Credits,3,2) &&
                ledger.Focus.Name=="Isotope samples" && ledger.Focus.Value==item.Value &&
                ledger.Focus.LoadedOnce && ledger.Focus.Revision==item.Revision && ledger.Credits==1200,
                "original isotope shipment restores its identity, condition and payout");
            legacy.Cargo=new[]{ledger.Focus};
            Require(recovered.Write(legacy) && new JourneyStore(root).Latest.Cargo[0].Name=="Isotope samples" &&
                !JsonUtility.ToJson(legacy).Contains("Inspected"),"resaved cargo drops obsolete state");
            Require(!new JourneyStore(file).Write(delivered),"unwritable path remains non-fatal");
            Debug.Log("PASS journey storage checks completed");
        }
    }
}
#endif
