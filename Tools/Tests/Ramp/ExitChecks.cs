#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Rail=Heliopause.Lifeline.Rail;
using Phase=Heliopause.Spacewalk.Phase;

namespace Heliopause
{
    // HELIOPAUSE_FREIGHT_TEST=exits Tools/Tests/Freight/freight-tests.sh
    // EXIT_SAVE may point to a disposable profile with Swift at the open hatch.
    public static class ExitChecks
    {
        const string Key="Heliopause.ExitChecks";
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        const float Dt=1f/60;

        public static void Start()
        {
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register() => EditorApplication.playModeStateChanged+=state=>
        {
            if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false)) return;
            var game=UnityEngine.Object.FindAnyObjectByType<Expedition>();
            game.StartCoroutine(Run(game));
        };

        static IEnumerator Run(Expedition g)
        {
            yield return new WaitForSeconds(1);
            g.enabled=false;
            try
            {
                var root=Environment.GetEnvironmentVariable("EXIT_SAVE");
                if(g.Hull==ShipType.Swift && root!=null)
                {
                    var save=new JourneyStore(root).Latest;
                    if(save?.Hull!=g.Hull || !save.Now.Hatch) throw new Exception("Expected Swift with the hatch open");
                    g.RestoreJourney(save,save.Now);
                    var restored=g.CaptureFlight();
                    if(!restored.Hatch || restored.Slide!=save.Now.Slide) throw new Exception("Restoring the line changed the hatch");
                    Debug.Log($"WALK saved {g.Walk.State} {g.transform.position} air in {g.UntilAir} ready {g.DriveReady}");
                }
                else
                {
                    typeof(Expedition).GetMethod("SetStation",Any).Invoke(g,new object[]{Expedition.Station.Walking});
                    g.Local.Exit();
                    void Set(string name,object value)=>typeof(Expedition).GetProperty(name,Any).SetValue(g,value);
                    Set("InOrbit",true);
                    var orbit=new Orbit(.4,.2,0);
                    orbit.Thrust(new Vector3(0,-3000,0));
                    Set("Path",orbit);
                    Set("EngineOn",true);
                    g.Wear(Outfit.Field);
                    g.Atmosphere.Reset(0,0);
                    g.Alight(g.Hull.Side.Landing,90*g.Hull.Entry.Out,0);
                }
                var pack=g.Pack.Store;
                while(pack.Free(Inventory.Tool.Cartridge)>=0) pack.Add(Inventory.Tool.Cartridge);
                InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                var keys=InputSystem.AddDevice<Keyboard>();
                keys.MakeCurrent();
                Cross(g,Rail.Hatch,keys);
                if(g.CargoRamp!=null)
                {
                    g.Walk.Release();
                    g.Alight(g.Hull.Aft.Landing,180,0);
                    Cross(g,Rail.Stern,keys);
                }
                Debug.Log("PASS completed");
                EditorApplication.Exit(0);
            }
            catch(Exception e) { Debug.LogError("FAIL "+e); EditorApplication.Exit(1); }
        }

        static void Cross(Expedition g,Rail rail,Keyboard keys)
        {
            var exit=g.Hull.Way(rail);
            var walk=g.Walk;
            var hands=g.Hands;
            typeof(Hands).GetProperty("Context",Any).SetValue(hands,Ctx.Space);
            void Reel(bool held)
            {
                InputState.Change(keys,held ? new KeyboardState(UnityEngine.InputSystem.Key.F) : new KeyboardState());
                if(hands.Held(Act.Reel)!=held) throw new Exception($"Reel input mismatch in {hands.Context}, F={keys.fKey.isPressed}");
            }
            var mind=typeof(Expedition).GetMethod("Mind",Any);
            bool hatch=rail==Rail.Hatch;
            void Field(string name,object value)=>typeof(Expedition).GetField(name,Any).SetValue(g,value);
            Field("open",hatch);
            Field("slide",hatch?1f:0f);
            Field("spaceSteps",hatch);
            typeof(Expedition).GetMethod("MoveHatch",Any).Invoke(g,null);
            if(g.steps.Laddered)
            {
                // In orbit the ladder retracts first, then the grips follow.
                var tick=typeof(BoardingSteps).GetMethod("TickLadder",Any);
                tick.Invoke(g.steps,new object[]{2f});
                tick.Invoke(g.steps,new object[]{2f});
            }
            else g.steps.Settle(hatch?1:0,false,g.steps.Incline,g.steps.Reach);
            typeof(Expedition).GetProperty("RampRequested",Any).SetValue(g,!hatch);
            g.CargoRamp?.Pose(hatch?0:1,0);
            Physics.SyncTransforms();
            for(int pass=0;pass<10;pass++)
            {
                // Keep the descent at the same instant. Each crossing has to
                // hand over to flight afresh, before the line checks reentry.
                Field("minding",false);
                if(g.UntilAir>=Expedition.Fetched || !g.DriveReady || walk.Floating)
                    throw new Exception($"Expected powered descent on foot, got {walk.State} with {g.UntilAir}s to air");
                bool left=false;
                for(int i=0;i<1800;i++)
                {
                    // A pitched suit rotates its boots back around the waist.
                    var before=walk.Floating ? walk.Position : g.transform.position+Vector3.up;
                    var state=walk.State;
                    if(!walk.Floating)
                    {
                        g.transform.rotation=g.Feet.Facing(g.Heading);
                        g.Feet.Walk(Vector3.forward,false,false,false,Dt,true);
                        walk.Depart(false);
                    }
                    else walk.Steer(hands,false);
                    mind.Invoke(g,null);
                    walk.Tick(Dt);
                    Physics.SyncTransforms();
                    var after=walk.Floating ? walk.Position : g.transform.position+Vector3.up;
                    if(pass==0 && state!=walk.State)
                        Debug.Log($"WALK {rail} {i} {before} -> {after} {walk.State} outside {g.Outside} air {g.UntilAir} returning {walk.Returning}");
                    if(walk.Returning || g.Recovery>0 || !left && (walk.State==Phase.Boarding || Vector3.Dot(after-before,exit.Out)<-.01f))
                        throw new Exception($"{rail} pushed back {pass} at {before} -> {after} {walk.State} {walk.Velocity} air {g.UntilAir}");
                    if(!left && walk.Hauling) throw new Exception($"{rail} reeled without input on trip {pass+1}");
                    if(!left && walk.State==Phase.Adrift && walk.Holds(rail) && Vector3.Dot(walk.Position-exit.Doorway,exit.Out)>1)
                    {
                        left=true;
                        Reel(true);
                    }
                    // Release on deck, where the player no longer steers the suit.
                    if(left && !walk.Floating && !g.Outside)
                    {
                        Reel(false);
                        break;
                    }
                    if(i==1799) throw new Exception($"{rail} stuck {pass} at {before} {walk.State}");
                }
            }
            Debug.Log($"PASS {g.Hull.Name} {rail} ten round trips");
        }
    }
}
#endif
