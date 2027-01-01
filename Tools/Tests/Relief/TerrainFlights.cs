#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Exercise the actual title, scene replacement and save paths with a copy
    // of the Sounder fixture. The preceding ship must not carry its land along.
    public static class TerrainFlights
    {
        const string Key="Heliopause.TerrainFlights";
        static string Root=>Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
        static Expedition previous;
        static LandingSite exploration;
        static float[] ground;

        // Recover may reuse the saved deck. Sample the land independently.
        static float[] Heights(LandingSite site)
        {
            var heights=new float[9];
            for(int i=0;i<heights.Length;i++)
                heights[i]=OceanWorld.IntactHeight(site.World,site.East+32*(i%3-1),site.North+32*(i/3-1),0);
            return heights;
        }

        public static void Run()
        {
            if(!Application.isBatchMode || !Path.IsPathRooted(Root) || !File.Exists(Path.Combine(Root,"disposable")) ||
                Fleet.Starter!=ShipType.Swift) throw new InvalidOperationException("Use the isolated terrain test runner.");
            SessionState.SetInt(Key,1);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Ready();
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Ready()
        {
            if(SessionState.GetInt(Key,0)!=0) EditorApplication.update+=Check;
        }

        static void Expect(bool ok,string label)
        {
            if(!ok) throw new InvalidOperationException(label);
            Debug.Log("PASS "+label);
        }

        static void Check()
        {
            if(!EditorApplication.isPlaying) return;
            var game=Object.FindAnyObjectByType<Expedition>();
            if(!game || game.Crew==null || ReferenceEquals(previous,game)) return;
            int step=SessionState.GetInt(Key,0);
            SessionState.SetInt(Key,step+1);
            previous=game;
            try
            {
                if(step==1)
                {
                    Expect(Journey.SavedShip==ShipType.Dray && Journey.Terrain==0 && OceanWorld.Highland(0),
                        "Inspecting an older save keeps the exploration title on its own ground");
                    game.OpenTitle();
                    game.ContinueJourney();
                    return;
                }
                Expect(!game.AtTitle && string.IsNullOrEmpty(game.JourneyError),$"Entered flight {step} on {game.Hull.Name}");
                Journey.Save(game);
                var record=new JourneyStore(Root).Latest;
                Expect(record!=null && record.Terrain==ReliefMap.Revision && record.Version==record.SchemaForOrders(),
                    $"Flight {step} expected terrain {ReliefMap.Revision}, read {record?.Terrain} with schema {record?.Version}");
                if(step==2)
                {
                    Expect(game.Hull==ShipType.Dray && !OceanWorld.Highland(0),"The old flight resumed in Dray on the old terrain");
                    game.OpenTitle();
                    game.NewJourney();
                    return;
                }
                if(step==3)
                {
                    Expect(record.Terrain==2,$"New journeys should start on Vesper revision 2, got {record.Terrain}");
                    // Make a revision 2 fixture even after the shipping default moves on.
                    ReliefMap.NewFlight=2;
                    game.OpenTitle();
                    game.NewJourney();
                    return;
                }
                if(step==4 || step==6)
                {
                    int terrain=step==4 ? 2 : 3;
                    Expect(record.Terrain==terrain,$"Swift saved revision {terrain}");
                    exploration=LandingSite.Current;
                    Expect(game.Hull==ShipType.Swift && OceanWorld.Highland(0) && exploration.Valid,"Opening exploration replaced the old terrain");
                    ground=Heights(exploration);
                    ReliefMap.NewFlight=4;
                    game.OpenTitle();
                    game.ContinueJourney();
                    return;
                }
                if(step==5 || step==7)
                {
                    int terrain=step==5 ? 2 : 3;
                    Expect(record.Terrain==terrain,$"Continue kept revision {terrain} with new flights set to 4");
                    var site=LandingSite.Current;
                    Expect(exploration.Valid && site.Valid && Math.Abs(site.East-exploration.East)<.001 &&
                        Math.Abs(site.North-exploration.North)<.001 && Mathf.Abs(site.Deck-exploration.Deck)<.001,
                        $"Revision {terrain} kept its clearing and height at {site.East},{site.North} deck {site.Deck:R}");
                    Expect(Heights(exploration).AsSpan().SequenceEqual(ground),$"Revision {terrain} kept all nine ground heights");
                    if(step==5)
                    {
                        // Recreate the short-lived default from builds 0460 and 0461.
                        ReliefMap.NewFlight=3;
                        game.OpenTitle();
                        game.NewJourney();
                        return;
                    }
                    ReliefMap.NewFlight=1;
                    game.OpenTitle();
                    game.SettleOut();
                    return;
                }
                Expect(record.Terrain==1 && game.Poor && OceanWorld.Highland(0),$"Guided Swift on revision 1 at step {step}");
                int saved=record.SurfacePins?.Count(pin=>pin.World==0 && pin.Kind==(int)PlaceKind.Ore)??0;
                int pins=game.Map.SurfacePinCount(0);
                Expect(saved==3,$"Step {step} saved {saved} ore pins");
                Expect(pins==3,$"Step {step} has {pins} map pins");
                int finds=LandingSite.Current.Finds.Length;
                int showings=LandingSite.Showings(LandingSite.Host).Count();
                Expect(finds==3 && showings==3,$"Step {step} recognized {finds} local finds and {showings} host showings");
                if(step==8)
                {
                    game.OpenTitle();
                    game.ContinueJourney();
                    return;
                }
                EditorApplication.update-=Check;
                SessionState.EraseInt(Key);
                Debug.Log("PASS completed");
                EditorApplication.Exit(0);
            }
            catch(Exception e)
            {
                Debug.LogError("FAIL "+e);
                EditorApplication.Exit(1);
            }
        }
    }
}
#endif
