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
                Version=JourneyRecord.Schema, Seed=uint.MaxValue, Sounder=true,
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
            try { Exercise(dir.FullName); }
            finally { dir.Delete(true); }
        }

        static void FileRecord(string file,string json)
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
                legacy.Trike.Litres==CargoTrike.FuelCapacity,"earlier Sounder save starts with fuel in the default berth");
            state.Trike=new TrikeRecord { Present=true, Fuel=float.NaN };
            Require(!state.Valid(),"non-finite trike fuel rejected");
            state.Trike.Fuel=CargoTrike.FuelCapacity+1;
            Require(!state.Valid(),"overfilled trike tank rejected");
            state.Trike.Fuel=-1;
            Require(!state.Valid(),"negative trike fuel rejected");
            state.Trike.Fuel=0;
            var empty=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(state));
            Require(empty.Valid() && !empty.Trike.Parked && empty.Trike.Litres==0,
                "an empty trike on the surface stays empty when recalled to the ship");
            state.Trike.Parked=true;
            state.Trike.Position=new Vector3(TrikeModel.ParkX+.18f,TrikeModel.Deck,TrikeModel.Berth+.1f);
            Require(!state.Valid(),"zero rotation rejected");
            state.Trike.Rotation=Quaternion.Euler(0,174,0);
            var outside=state.Trike;
            outside.Position.z=-40;
            Require(!outside.Valid(true) && !state.Trike.Valid(false),"outside berth and wrong ship rejected");
            state.Trike.Fuel=CargoTrike.FuelCapacity*.375f;
            Require(state.Valid(),"partially fuelled trike parked away from default berth");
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
            CheckTrike(systems);
            Require(store.Write(systems),"save distinct compartment and tank states");
            var restored=new JourneyStore(root).Latest;
            Require(restored.Trike.Parked && restored.Trike.Position==systems.Trike.Position &&
                Mathf.Abs(Quaternion.Dot(restored.Trike.Rotation,systems.Trike.Rotation))>.999999f &&
                restored.Trike.Litres==systems.Trike.Fuel,"trike parking position, heading and fuel survive restart");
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
            var legacy=Sample();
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
