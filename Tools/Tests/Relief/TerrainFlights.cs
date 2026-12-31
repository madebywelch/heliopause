#if UNITY_EDITOR
using System;
using System.IO;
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
                Expect(record!=null && record.Terrain==ReliefMap.Revision && record.Version==JourneyRecord.Schema,
                    $"Flight {step} saved its terrain revision {ReliefMap.Revision}");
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
                    // Recreate a journey started on the short-lived default in builds 0460 and 0461.
                    ReliefMap.NewFlight=3;
                    game.OpenTitle();
                    game.NewJourney();
                    return;
                }
                if(step==4)
                {
                    Expect(record.Terrain==3,"The 0460 flight saved revision 3");
                    ReliefMap.NewFlight=2;
                    exploration=LandingSite.Current;
                    Expect(game.Hull==ShipType.Swift && OceanWorld.Highland(0) && exploration.Valid,"Opening exploration replaced the old terrain");
                    game.OpenTitle();
                    game.ContinueJourney();
                    return;
                }
                if(step==5)
                {
                    Expect(record.Terrain==3,"Continue kept revision 3 after the new flight default changed");
                    var site=LandingSite.Current;
                    Expect(exploration.Valid && site.Valid && Math.Abs(site.East-exploration.East)<.1 &&
                        Math.Abs(site.North-exploration.North)<.1 && Mathf.Abs(site.Deck-exploration.Deck)<.15,
                        "The repeated exploration kept its clearing and height");
                    ReliefMap.NewFlight=1;
                    game.OpenTitle();
                    game.SettleOut();
                    return;
                }
                Expect(record.Terrain==1 && game.Poor && OceanWorld.Highland(0) && LandingSite.Current.Finds.Length==3 && game.Map.SurfacePinCount(0)==3,
                    "Guided Swift returned to its surveyed ground with all three named ore sites");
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
