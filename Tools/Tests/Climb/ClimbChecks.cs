#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // A pilot on top of a hull that lies at any angle, as after a crash. Nobody
    // may hang in the air there or sink through the plates.
    // Run HELIOPAUSE_FREIGHT_TEST=climb Tools/Tests/Freight/freight-tests.sh.
    public static class ClimbChecks
    {
        const string Running="Heliopause.ClimbTests";

        public static void Start()
        {
            SessionState.SetBool(Running,true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            ShaderUtil.allowAsyncCompilation=false;
            QualitySettings.realtimeReflectionProbes=false;
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register() => EditorApplication.playModeStateChanged+=state=>
        {
            if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running,false)) return;
            var game=Object.FindAnyObjectByType<Expedition>();
            game.StartCoroutine(Guard(All(game)));
        };

        static IEnumerator Guard(IEnumerator run)
        {
            while(true)
            {
                object next;
                try
                {
                    if(!run.MoveNext()) yield break;
                    next=run.Current;
                }
                catch(Exception error)
                {
                    Debug.Log("FAIL "+error);
                    EditorApplication.Exit(1);
                    yield break;
                }
                yield return next is IEnumerator inner ? Guard(inner) : next;
            }
        }

        static IEnumerator All(Expedition game)
        {
            bool failed=false;
            yield return null;
            Time.captureDeltaTime=.05f;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            var keys=InputSystem.AddDevice<Keyboard>();
            game.OpenTitle();
            yield return null;
            InputSystem.QueueStateEvent(keys,new KeyboardState(Key.Enter));
            yield return null;
            InputSystem.QueueStateEvent(keys,new KeyboardState());
            for(double limit=Time.realtimeSinceStartupAsDouble+60;(game.Boarding || game.AtTitle) && Time.realtimeSinceStartupAsDouble<limit;) yield return null;
            yield return new WaitForSeconds(.5f);
            yield return Run(game,(ok,what)=>
            {
                Debug.Log((ok?"PASS ":"FAIL ")+what);
                failed|=!ok;
            });
            if(!failed) Debug.Log("PASS completed");
            EditorApplication.Exit(failed?1:0);
        }

        // Build 0054, shots 0033 and 0034: a wreck 42 degrees off level.
        static readonly Quaternion Owner=new(.3561153709888458f,-.18369325995445251f,.05102215334773064f,.9147869944572449f);

        static readonly (string name,Quaternion lie)[] Lies=
        {
            ("the owner's wreck",Owner), ("nose down",Quaternion.Euler(35,20,0)), ("on its side",Quaternion.Euler(8,0,62)),
            ("on a corner",Quaternion.Euler(45,0,35.3f)), ("nearly level",Quaternion.Euler(3,0,-4))
        };

        static IEnumerator Run(Expedition e,System.Action<bool,string> check)
        {
            var motor=e.GetComponent<CharacterController>();
            var ship=e.Model.transform.parent.Find(KestrelWalk.StructureName);
            // The hauler's cab hangs in its model, on springs.
            bool Own(Transform part) => part.IsChildOf(ship) || part.IsChildOf(e.Model.transform);
            // A pilot who is put 25 cm into the roof stands on it again a step later.
            {
                var site=LandingSite.Current;
                e.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+16,Vector3.zero);
                e.StopTurn(Quaternion.Euler(3,0,-4));
                typeof(ProximityFlight).GetProperty("HullRest").SetValue(e.Local,true);
                typeof(ProximityFlight).GetProperty("Active").SetValue(e.Local,false);
                e.weather.Simulate(e,1f/60);
                Physics.SyncTransforms();
                yield return null;
                typeof(Expedition).GetProperty("Seat").SetValue(e,Expedition.Station.Walking);
                var above=Quaternion.Inverse(e.Rotation)*Vector3.up;
                var middle=new Vector3(0,2,1);
                Physics.SphereCast(middle+above*14,motor.radius,-above,out var roof,24,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                var top=middle+above*(14-roof.distance-motor.radius);
                e.Feet.Reset();
                motor.enabled=false;
                e.transform.position=top-above*.25f;
                e.transform.rotation=e.Feet.Facing(0);
                e.Feet.Walk(Vector3.zero,false,false,false,1f/60,false);
                float left=Vector3.Dot(e.transform.position-top,above);
                check(left>-.03f && left<.1f,$"a pilot 25 cm inside the roof is back on it at {left:F2} m");
            }
            int pulls=0;
            foreach(var (name,lie) in Lies)
            {
                var site=LandingSite.Current;
                e.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+16,Vector3.zero);
                e.StopTurn(lie);
                typeof(ProximityFlight).GetProperty("HullRest").SetValue(e.Local,true);
                typeof(ProximityFlight).GetProperty("Active").SetValue(e.Local,false);
                e.weather.Simulate(e,1f/60);
                Physics.SyncTransforms();
                yield return null;
                var up=Quaternion.Inverse(e.Rotation)*Vector3.up;
                int dropped=0,standing=0,sunk=0,hanging=0,walked=0,stuck=0,climbs=0,climbed=0;
                string worst="";
                var tops=new System.Collections.Generic.List<Vector3>();
                bool OnShip(Vector3 feet,out RaycastHit hit) => Physics.SphereCast(feet+up*1.2f,.1f,-up,out hit,2.2f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && Own(hit.collider.transform);
                bool Inside(Vector3 feet)
                {
                    foreach(var c in Physics.OverlapCapsule(feet+up*motor.radius,feet+up*(motor.height-motor.radius),motor.radius-.06f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        if(c is BoxCollider && Own(c.transform)) return true;
                    return false;
                }
                void Place(Vector3 feet)
                {
                    e.Feet.Reset();
                    motor.enabled=false;
                    e.transform.position=feet;
                    e.transform.rotation=e.Feet.Facing(0);
                }
                void Step(Vector3 way,bool jump)
                {
                    var local=e.transform.InverseTransformDirection(way);
                    local.y=0;
                    e.Feet.Walk(local.normalized,false,jump,false,1f/60,false);
                }
                typeof(Expedition).GetProperty("Seat").SetValue(e,Expedition.Station.Walking);
                for(float z=-16;z<=13;z+=1.45f)
                for(float x=-5;x<=5;x+=1.25f)
                {
                    // Straight down gravity onto whatever is on top there.
                    var middle=new Vector3(x,2,z);
                    if(!Physics.SphereCast(middle+up*14,motor.radius+.05f,-up,out var roof,24,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                        !Own(roof.collider.transform) || roof.collider is not BoxCollider) continue;
                    Place(middle+up*(14-roof.distance+.5f));
                    dropped++;
                    if(!e.Outside) { sunk++; worst+=$" counts as aboard at {e.transform.position:F1}"; continue; }
                    int hung=0;
                    var last=e.transform.position;
                    for(int i=0;i<240;i++)
                    {
                        last=e.transform.position;
                        Step(Vector3.zero,false);
                        // Neither standing nor moving is what the owner met.
                        if(!e.Feet.Grounded && (e.transform.position-last).magnitude<.002f) hung++; else hung=0;
                        if(hung>20) break;
                        if(e.Feet.Grounded && i>40) break;
                    }
                    var feet=e.transform.position;
                    if(Inside(feet)) { sunk++; worst+=$" sunk at {feet:F1}"; continue; }
                    if(hung>20) { hanging++; worst+=$" hangs at {feet:F1}"; continue; }
                    if(e.Feet.Grounded && OnShip(feet,out _)) standing++; else continue;
                    if(standing%3==0) tops.Add(feet);
                    // From there the pilot walks off in four directions and stays outside.
                    for(int turn=0;turn<4;turn++)
                    {
                        Place(feet+up*.02f);
                        for(int i=0;i<20;i++) Step(Vector3.zero,false);
                        var way=Quaternion.AngleAxis(turn*90,up)*(e.transform.forward);
                        var from=e.transform.position;
                        int still=0;
                        bool lost=false;
                        int within=0;
                        for(int i=0;i<120;i++)
                        {
                            last=e.transform.position;
                            Step(way,false);
                            if(!e.Feet.Grounded && (e.transform.position-last).magnitude<.002f) still++; else still=0;
                            // Brushing past a corner is put right within a few steps.
                            within=Inside(e.transform.position)?within+1:0;
                            if(within>8) lost=true;
                            if(lost || still>20) break;
                        }
                        if(lost) { sunk++; worst+=$" sank from {from:F1} at {e.transform.position:F1}"; }
                        else if(still>20) { stuck++; worst+=$" hung from {from:F1} at {e.transform.position:F1}"; }
                        else walked++;
                    }
                    if(standing%4==0) yield return null;
                }
                // Up from below: a platform stands beside the hull, 1.6 m under a top
                // edge, and the pilot on it pulls up towards the edge.
                var platform=new GameObject("Platform").AddComponent<BoxCollider>();
                platform.size=new(.9f,.1f,.9f);
                foreach(var top in tops)
                for(int turn=0;turn<8;turn++)
                {
                    var way=Quaternion.AngleAxis(turn*45,up)*GravityMotor.Level(up)*Vector3.forward;
                    var stand=top-way*.75f-up*1.6f;
                    platform.enabled=false;
                    // Clear of the hull, with the edge itself in between.
                    if(Physics.CheckCapsule(stand+up*(motor.radius+.05f),stand+up*(motor.height+1.8f),motor.radius+.05f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                    platform.enabled=true;
                    platform.transform.SetPositionAndRotation(stand-up*.05f,GravityMotor.Level(up));
                    Physics.SyncTransforms();
                    Place(stand+up*.02f);
                    for(int i=0;i<6;i++) Step(Vector3.zero,false);
                    if(!e.Outside || !e.Feet.Grounded) continue;
                    climbs++;
                    Step(way,true);
                    bool started=e.Feet.Climbing;
                    for(int i=0;i<150 && !e.Feet.Grounded;i++) Step(way,false);
                    float rise=Vector3.Dot(e.transform.position-stand,up);
                    if(started && e.Feet.Grounded && rise>.3f && !Inside(e.transform.position)) climbed++;
                    // No room for the body there. The pilot stays below.
                    else if(!started) climbs--;
                    else worst+=$" climb to {top:F1} from {turn*45} ends {rise:F1} m up";
                }
                Object.DestroyImmediate(platform.gameObject);
                string told=$"climbing on {name}, {Vector3.Angle(up,Vector3.up):F0} degrees: {standing} of {dropped} places hold, {hanging} hang, {walked} walks, "+
                    $"{stuck} hang, {sunk} sink, {climbed} of {climbs} pulls up";
                Debug.Log("CLIMB "+told+worst);
                check(dropped>20 && standing>dropped/3 && hanging+stuck+sunk==0 && climbed==climbs,told+(worst.Length>500?worst.Substring(0,500):worst));
                pulls+=climbed;
                yield return null;
            }
            check(pulls>=15,$"{pulls} edges climbed from below");
        }
    }
}
#endif
