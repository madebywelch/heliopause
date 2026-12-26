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
            job.LoadedOnce=job.Inspected=true;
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
                saved.Cargo[0].Inspected,"sparse rack, held value and inspection receipt survive");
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
            byte[] newer=Encoding.UTF8.GetBytes(JsonUtility.ToJson(data));
            using(var sha=SHA256.Create())
            using(var writer=new BinaryWriter(File.Create(file)))
            {
                writer.Write(newer);
                writer.Write(sha.ComputeHash(newer));
            }
            Require(new JourneyStore(root).Latest==null,"newer schema protected even with a valid earlier backup");
            Require(!new JourneyStore(file).Write(delivered),"unwritable path remains non-fatal");
            Debug.Log("PASS journey storage checks completed");
        }
    }
}
#endif
