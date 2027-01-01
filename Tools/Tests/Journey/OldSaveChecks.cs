// The files in Saves were written by the build before ships had numbers, when
// a new session started in each ship. Never regenerate them.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public static class OldSaveChecks
    {
        const string Key="Heliopause.OldSaveChecks.Step";
        static readonly string Root=Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
        // The ship the file belongs to. The run itself starts in the other one.
        static ShipType Expected => ShipType.Named(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVED_SHIP"));

        static void Require(bool ok,string scenario)
        {
            if(!ok) throw new InvalidOperationException(scenario);
            Debug.Log("PASS "+scenario);
        }

        static string Json(string file)
        {
            var bytes=File.ReadAllBytes(file);
            return Encoding.UTF8.GetString(bytes,0,bytes.Length-32);
        }

        // Fuel cells have a Ship field of their own. Read the hull by name and
        // check that the legacy flag was written, since a missing bool defaults to false.
        static bool Numbered(string json,int ship) =>
            JsonUtility.FromJson<JourneyRecord>(json).Ship==ship && json.Contains("\"Sounder\":false");

        internal static void Files(string root)
        {
            // The ships there were before saves carried a number.
            foreach(var (fixture,ship) in new[]{("Kestrel",ShipType.Kestrel),("Sounder",ShipType.Dray)})
            {
                string folder=Path.Combine(root,fixture),file=Path.Combine(folder,"Journey.sav");
                Directory.CreateDirectory(folder);
                File.Copy(Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_OLD_SAVES"),fixture+".sav"),file);
                string before=Json(file);
                var store=new JourneyStore(folder);
                var old=store.Latest;
                Require(Regex.IsMatch(before,"\"Seed\":[0-9]+,\"Sounder\":") && old!=null && store.Problem==null && !store.Recovered &&
                    old.Hull==ship && !old.Sounder && Json(file)==before,$"old {fixture} opens as {ship} without rewriting the file");
                Require(old.Cells?.Length==(ship.Trike?4:0) && old.Trike.Present==ship.Trike,
                    $"old {ship} save keeps its trike and cells");
                if(ship==ShipType.Dray)
                {
                    string numbered=before.Replace("\"Sounder\":true","\"Ship\":2,\"Sounder\":true");
                    JourneyChecks.FileRecord(file,numbered);
                    Require(new JourneyStore(folder).Latest is { Ship:3, Sounder:false } && Json(file)==numbered,
                        "numbered Sounder opens in Dray without changing the primary");
                    File.Copy(file,file+".bak");
                    JourneyChecks.FileRecord(file,numbered.Replace("\"Sounder\":true","\"Sounder\":false"));
                    var recovered=new JourneyStore(folder);
                    Require(recovered.Recovered && recovered.Latest is { Ship:3, Sounder:false },
                        "a mismatched number recovers the numbered Sounder backup in Dray");
                    foreach(string future in new[]{ numbered.Replace("\"Version\":1,", $"\"Version\":{JourneyRecord.LatestSchema+1},"),
                        numbered.Replace("\"Version\":1,", $"\"Version\":1,\"Terrain\":{ReliefMap.Current+1},") })
                    {
                        JourneyChecks.FileRecord(file,future);
                        Require(new JourneyStore(folder) is { Latest:null, NewerVersion:true } && Json(file)==future,
                            "future Sounder data stays protected even with a readable backup");
                    }
                    File.Delete(file+".bak");
                    JourneyChecks.FileRecord(file,before);
                }
                else old.Ship=ship.Id;
                Require(store.Write(old),$"{ship} saved with its number");
                string after=Json(file);
                Require(after.Contains($"\"Version\":{JourneyRecord.Schema},") &&
                    Numbered(after,ship.Id),
                    $"the numbered {ship} save carries the current version and the flag that older builds read");
                Require(new JourneyStore(folder).Latest?.Hull==ship,$"numbered {ship} save opens again");

                // One good backup, then a primary this build has to judge.
                Require(store.Write(old),$"{ship} backup written");
                int later=1;
                while(later==2 || ShipType.Find(later)!=null) later++;
                foreach(var (number,version,why) in new[]{(99,1,"unknown"),(later,2,"later"),(-1,1,"negative")})
                {
                    var invalid=JsonUtility.FromJson<JourneyRecord>(after);
                    invalid.Ship=number;
                    invalid.Version=version;
                    JourneyChecks.FileRecord(file,JsonUtility.ToJson(invalid));
                    var bytes=File.ReadAllBytes(file);
                    var strange=new JourneyStore(folder);
                    Require(strange.Latest==null && strange.Problem=="Update to resume this flight." &&
                        File.ReadAllBytes(file).AsSpan().SequenceEqual(bytes),
                        $"a save from a ship with {why} number is refused and the {ship} backup does not replace it");
                }
                JourneyChecks.FileRecord(file,after.Replace("\"Sounder\":false","\"Sounder\":true"));
                var mixed=new JourneyStore(folder);
                Require(mixed.Recovered && mixed.Latest.Hull==ship,$"a number and flag that disagree fall back to the {ship} backup");

                JourneyChecks.FileRecord(file,after.Replace($"\"Version\":{JourneyRecord.Schema},",
                    $"\"Version\":{JourneyRecord.LatestSchema+1},"));
                var newer=File.ReadAllBytes(file);
                var backup=File.ReadAllBytes(file+".bak");
                var rollback=new JourneyStore(folder);
                Require(rollback.Latest==null && rollback.Problem=="Update to resume this flight." && rollback.Write(old),
                    $"a new {ship} journey can start after rolling back");
                string archive=Directory.GetFiles(folder,"Journey.sav.newer-*").Single(path=>!path.EndsWith(".bak"));
                Require(rollback.Write(old) && new JourneyStore(folder).Latest?.Hull==ship &&
                    File.ReadAllBytes(archive).SequenceEqual(newer) && File.ReadAllBytes(archive+".bak").SequenceEqual(backup),
                    $"the newer {ship} flight and its backup survive the next checkpoint byte for byte");
            }
            // Builds before the worlds had sizes of their own read up to version 4,
            // and would put the ship on other ground.
            Require(JourneyRecord.Schema>4,"every ship is written in a version older builds refuse");
        }

        public static void Resume()
        {
            if(!Application.isBatchMode || !Path.IsPathRooted(Root) || Expected==null || Fleet.Active==Expected)
                throw new InvalidOperationException("Use a disposable old save and start in the other ship in batch mode.");
#if UNITY_EDITOR
            SessionState.SetInt(Key,1);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            EditorApplication.update+=Check;
            EditorApplication.EnterPlaymode();
#else
            JourneyRunner.Tick=Check;
#endif
        }

#if UNITY_EDITOR
        [InitializeOnLoadMethod]
        static void Ready()
        {
            if(SessionState.GetInt(Key,0)!=0) EditorApplication.update+=Check;
        }

#endif
        static Expedition first;
        static void Check()
        {
            if(!Application.isPlaying) return;
            var game=Object.FindAnyObjectByType<Expedition>();
            if(!game || game.Crew==null || ReferenceEquals(game,first)) return;
            try
            {
                var ship=Expected;
                if(first is null) // The reload destroys it, so compare the reference.
                {
                    first=game;
                    Require(Journey.Available && Journey.SavedShip==ship && Journey.Summary.StartsWith($"Creative · {ship.Name} ·") &&
                        game.Hull!=ship,$"{game.Hull} is ready and the menu offers the old {ship} flight");
                    game.OpenTitle();
                    game.ContinueJourney();
                    return;
                }
#if UNITY_EDITOR
                EditorApplication.update-=Check;
                SessionState.EraseInt(Key);
#endif
                Require(!game.AtTitle && string.IsNullOrEmpty(game.JourneyError) && Fleet.Active==ship && game.Hull==ship &&
                    game.Model.Type==ship && Fleet.Active==ship,$"continue flies the {ship}");
                Require(game.Manifest.Capacity==CourierManifest.Limit && game.Manifest.Count==0 && game.Manifest.Credits==1200 &&
                    game.Stores.Slots.Length==ItemStore.Ship && Array.TrueForAll(game.Stores.Slots,slot=>slot.Empty),
                    $"{ship} opens with its credits, empty manifest and empty locker");
                Require(game.Pack[0]==Inventory.Tool.Cartridge && game.Pack.Reserve==180 && game.Pack[1]==Inventory.Tool.Monocular &&
                    game.Pack[2]==Inventory.Tool.Detector && game.Pack.Selected==0,$"{ship} retains the old belt and bottle");
                Require((game.CargoRamp!=null)==ship.Trike && (game.Trike!=null)==ship.Trike && (game.Drover!=null)==ship.Trike &&
                    game.Cells.Ledger.All.Count==(ship.Trike?6:0) && game.Mass.DryKg==ship.DryKg,
                    $"{ship} ramp, vehicles, cells and weight");
                Journey.Save(game);
                string json=Json(Path.Combine(Root,"Journey.sav"));
                Require(Numbered(json,ship.Id) &&
                    json.Contains($"\"Version\":{JourneyRecord.Schema},"),$"the next save numbers the {ship}");
                var written=new JourneyStore(Root);
                Require(!written.Recovered && written.Latest is { } saved && saved.Hull==ship &&
                    saved.Credits==game.Manifest.Credits && saved.Cargo.Length==game.Manifest.Count &&
                    saved.Pack.SequenceEqual(game.Pack.Store.Slots) && saved.Stores.SequenceEqual(game.Stores.Slots),
                    $"the numbered {ship} keeps the manifest, pack and locker on disk");
                Debug.Log("PASS old journey resumed");
                JourneyRunner.Exit(0);
            }
            catch(Exception error)
            {
                Debug.Log("FAIL "+error);
                JourneyRunner.Exit(1);
            }
        }
    }
}
