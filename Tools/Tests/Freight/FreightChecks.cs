using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Installed in a disposable Editor project by freight-tests.sh.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class FreightChecks
    {
        const string Running="Heliopause.FreightTests";
        const float Frame=.05f;
        static Expedition game;
        static Keyboard keys;
        static Mouse mouse;

        public static void Start()
        {
            if(!Application.isBatchMode || !Application.productName.StartsWith("HeliopauseFreightQA"))
                throw new InvalidOperationException("Use the isolated freight-tests.sh runner.");
            SessionState.SetBool(Running,true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            ShaderUtil.allowAsyncCompilation=false;
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
                QualitySettings.realtimeReflectionProbes=false;
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            Application.logMessageReceived+=(message,stack,type)=>
            {
                if(!SessionState.GetBool(Running,false) ||
                   type is not (LogType.Error or LogType.Exception or LogType.Assert)) return;
                SessionState.SetBool(Running,false);
                Debug.Log($"FAIL {message}\n{stack}");
                EditorApplication.Exit(1);
            };
            EditorApplication.playModeStateChanged+=state=>
            {
                if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running,false)) return;
                game=Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(Run());
            };
        }

        static void Require(bool condition,string check)
        {
            if(!condition) throw new InvalidOperationException(
                $"{check} at {game.transform.position:F3}, look {game.eyes.transform.forward:F2}, " +
                $"prompt '{game.Prompt}', target '{game.Target}', message '{game.Message}', cargo '{game.Freight?.Message}', " +
                $"world {OceanWorld.World}, location {game.Local.Position:F2}, velocity {game.Local.Velocity:F2}, " +
                $"orbit {game.InOrbit}, target {game.Route.TargetWorld}, warp {game.Route.Progress:P0}, " +
                $"guiding {game.Route.Assisting}, waypoint {game.Route.DestinationSet}, " +
                $"gear {game.damage.LegsIntact}, lost {game.Lost}, hover {game.Hovering}, water {game.WaterSite}, " +
                $"grounded {game.Feet.Grounded}, stairs {game.steps.HatchHint}, " +
                $"stern {game.CargoRamp?.Progress:F2}, requested {game.RampRequested}, hatch {game.HatchAperture:F2}, locked {game.DoorsLocked}, " +
                $"suit {game.OnSuit}, cabin O2 {game.CabinOxygen:F1}%, pressure delta {game.damage.PressureDelta:F1}");
            Debug.Log("PASS "+check);
        }

        static void Input(Vector2 look=default,params Key[] down)
        {
            InputSystem.QueueStateEvent(keys,new KeyboardState(down));
            InputSystem.QueueStateEvent(mouse,new MouseState{delta=look/game.Settings.look});
            InputSystem.Update();
        }

        static IEnumerator Tap(Key key)
        {
            Input(default,key);
            yield return null;
            Input();
            yield return null;
        }

        static Vector2 Turn(Vector3 direction)
        {
            var level=Quaternion.Inverse(game.Feet.Facing(0));
            var current=Quaternion.LookRotation(level*game.eyes.transform.forward).eulerAngles;
            var desired=Quaternion.LookRotation(level*direction).eulerAngles;
            return new(Mathf.DeltaAngle(current.y,desired.y),Mathf.DeltaAngle(desired.x,current.x));
        }

        static IEnumerator Aim(Vector3 point)
        {
            for(int i=0;i<3;i++)
            {
                Input(Turn(point-game.eyes.transform.position));
                yield return null;
            }
            Input();
            yield return null;
        }

        // Walk through the actual collision geometry. No player position writes.
        static float Slide()
        {
            bool laden=game.Cells.Held!=null || game.Freight.CarriedBy(game.FreightPeer)!=null;
            var legs=Legs.For(!game.Outside || game.InOrbit,Orbit.GravityAt(game.Altitude),laden?.75f:1,game.Feet.Style);
            var speed=Vector3.ProjectOnPlane(game.Feet.Momentum,game.transform.up);
            return legs.Drive(ref speed,Vector3.zero,2).magnitude;
        }

        static IEnumerator Walk(float x,float z)
        {
            Vector3 Course()=>new(x-game.transform.position.x,0,z-game.transform.position.z);
            int budget=(int)(Course().magnitude/Frame)+80;
            // Let go as far before the spot as the legs still run, to the nearest frame.
            while((Course().magnitude>.09f || game.Feet.Pace>.05f) && --budget>0)
            {
                var look=Turn(Course()+Vector3.down*Course().magnitude*.18f);
                if(Course().magnitude>Slide()+.5f*Frame*game.Feet.Pace) Input(look,Key.W);
                else Input(look);
                yield return null;
            }
            Input();
            yield return null;
            Require(Course().magnitude<.15f && !game.Lost,$"walk to ({x:F2}, {z:F2})");
        }

        static IEnumerator Hatch()
        {
            yield return Aim(game.steps.HatchBounds.center);
            Require(game.Prompt.Contains(game.HatchRequested?"Close side door":"Open side door"),"pressure hatch is in reach");
            if(!game.HatchRequested) yield return OpenDoor(()=>game.HatchRequested);
            for(int i=0;i<80 && game.HatchAperture<1;i++) yield return null;
            Require(game.HatchAperture==1 && !game.seal.enabled,"pressure door opens");
        }

        static IEnumerator OpenDoor(Func<bool> requested)
        {
            bool warned=game.Forewarned;
            yield return Tap(Key.E);
            if(warned) yield break;
            for(int i=0;i<20 && !requested() && !game.Forewarned;i++) yield return null;
            if(game.Forewarned && !requested()) yield return Tap(Key.E);
        }

        static IEnumerator DownLadder()
        {
            yield return Walk(0,KestrelWalk.Entrance);
            yield return Walk(1.35f,KestrelWalk.Entrance);
            yield return Hatch();
            for(int i=0;i<80 && game.steps.Deployment<1;i++) yield return null;
            Require(game.steps.Deployment==1,"the open hatch lowers the ladder");
            if(game.Freight.Count==0) CheckOpenHatch();
            yield return ClimbLadder(true);
        }

        static IEnumerator ClimbLadder(bool down)
        {
            yield return Aim(game.steps.HatchBounds.center);
            if(!down) Capture("ladder");
            for(int i=0;i<100 && !game.Feet.OnDoorLadder;i++)
            {
                Input(default,Key.W);
                yield return null;
            }
            Require(game.Feet.OnDoorLadder,down?"step onto the ladder":"take the ladder with the case");
            for(int i=0;i<600 && game.Feet.OnDoorLadder;i++)
            {
                Input(default,Key.W);
                yield return null;
            }
            Input();
            yield return new WaitForSeconds(.5f);
            Require(!game.Feet.OnDoorLadder && game.Feet.Grounded,"step off the ladder");
            if(!down) yield return Walk(1.3f,KestrelWalk.Entrance);
            Require(game.Outside==down,down?"descend to solid ground":"board with the case");
        }

        static void Capture(string label)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            const int width=1600,height=900;
            var camera=game.eyes;
            var previous=RenderTexture.active;
            var old=camera.targetTexture;
            var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var image=new Texture2D(width,height,TextureFormat.RGBA32,false);
            try
            {
                camera.targetTexture=target;
                // Batch capture runs before LateUpdate, which restores the
                // glove and sleeve pose after walking. Resolve it at zero dt.
                game.Tools.Tick(0);
                camera.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,width,height),0,0);
                image.Apply();
                var pixels=image.GetRawTextureData<Color32>();
                int low=765,high=0,magenta=0;
                for(int i=0;i<pixels.Length;i+=37)
                {
                    var pixel=pixels[i];
                    int intensity=pixel.r+pixel.g+pixel.b;
                    low=Math.Min(low,intensity);
                    high=Math.Max(high,intensity);
                    if(pixel.r>235 && pixel.g<25 && pixel.b>235) magenta++;
                }
                Require(high-low>60 && magenta<100,"nonblank capture without shader fallback "+label);
                var folder=Environment.GetEnvironmentVariable("HELIOPAUSE_CAPTURES");
                File.WriteAllBytes(Path.Combine(folder,label+".png"),image.EncodeToPNG());
                Debug.Log($"CAPTURE {label} from {camera.transform.position:F2}");
            }
            finally
            {
                camera.targetTexture=old;
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }

        static IEnumerator SwiftPassage(bool forward)
        {
            var exit=game.Hull.Deck.HelmExit;
            var door=game.Bay.Door;
            // Rising with the door open can already put the pilot in the porch.
            if((game.AirRoom==ShipAir.Room.Cabin)!=forward)
            {
                if(!door.Open) door.Toggle();
                yield return Until(()=>door.Aperture==1,5,"Swift helm doorway clears");
                if(forward) yield return Walk(0,0);
            }
            if(forward) yield return Walk(exit.x,exit.z);
            else yield return Walk(0,0);
        }

        static IEnumerator SwiftOutside()
        {
            yield return Walk(1.05f,0);
            if(!game.HatchRequested) yield return Hatch();
            var tip=game.steps.RampTip;
            yield return Walk(tip.x+1.5f,tip.z);
            yield return Until(()=>game.Outside && game.Feet.Grounded,3,"down Swift's steps onto solid ground");
        }

        static IEnumerator TakeHelm()
        {
            if(game.Hull==ShipType.Dray)
            {
                if(!game.Bay.Door.Open)
                {
                    yield return Walk(0,6);
                    yield return UsePanel(new(.06f,1.3f,7.72f),"Open engineering door");
                    yield return Until(()=>game.Bay.Door.Aperture==1,3,"the way to the helm is open");
                }
                yield return Walk(.05f,12.95f);
            }
            else if(game.Hull==ShipType.Swift) yield return SwiftPassage(true);
            else yield return Walk(0,7.75f);
            yield return Aim(KestrelHelm.Seat+Vector3.up*.7f);
            Require(game.Prompt.Contains("Take the helm"),"helm in reach");
            yield return Tap(Key.E);
            Require(game.Seat==Expedition.Station.Helm,"take helm");
        }

        static IEnumerator LeaveHelm()
        {
            yield return Tap(Key.F);
            yield return new WaitForSeconds(.55f);
            Require(game.Seat==Expedition.Station.Walking && !game.ChangingSeat,"leave helm");
        }

        static IEnumerator Click(Vector2 point)
        {
            // Globe selection commits on release over the same world.
            var state=new MouseState{position=point};
            InputSystem.QueueStateEvent(mouse,state.WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState{position=point});
            InputSystem.Update();
            yield return null;
        }

        // The ramp from the pilot's seat, there and back.
        static IEnumerator HelmRamp()
        {
            var ramp=game.CargoRamp;
            yield return Tap(Key.G);
            Require(game.RampRequested,"G at the helm opens the stern ramp");
            for(int i=0;i<900 && !ramp.Open;i++) yield return null;
            Require(ramp.Open && game.DoorOpen,"it goes all the way down");
            yield return Tap(Key.G);
            Require(!game.RampRequested,"and G again closes it");
            for(int i=0;i<900 && !ramp.Safe;i++) yield return null;
            Require(ramp.Safe && !game.DoorOpen,"sealed, the ship may lift off");
            for(int i=0;i<900 && (game.OnSuit || game.CabinOxygen<80);i++) yield return null;
        }

        // Batch Game View does not forward queued MouseState to IMGUI buttons.
        // Enter uses the same Creative action as clicking the selected row.
        static IEnumerator Supplies()
        {
            var ledger=game.Home.Ledger;
            var menu=game.weather.DebugPanel;
            int racks=ledger.Stock(game.FreightPeer);
            float kg=game.Mass.Kilograms;
            yield return Tap(Key.F4);
            Require(menu.Open,"F4 opens Creative");
            menu.Select(WeatherDebug.Kind.Weather);
            for(int i=1;i<=2;i++)
            {
                yield return Tap(Key.Enter);
                Require(menu.Open && ledger.Stock(game.FreightPeer)==racks+i*WeatherDebug.SupplyKg,
                    $"Creative adds ten tons of building stock on press {i}");
            }
            Require(game.Mass.Kilograms-kg<=HomeLedger.Issued-racks+.5f,"stock beyond full racks weighs nothing");
            for(int i=0;i<12;i++) WeatherDebug.Deliver(game);
            Require(ledger.Stock(game.FreightPeer)==WeatherDebug.MostKg,"the supply ends at 100 t");
            ledger.Provision(game.FreightPeer,racks);
            foreach(var style in new[]{WalkStyle.Old,WalkStyle.Heavy,WalkStyle.New})
            {
                int steps=1+(int)style-menu.Index;
                for(int i=0;i<Math.Abs(steps);i++) yield return Tap(steps>0?Key.DownArrow:Key.UpArrow);
                yield return Tap(Key.Enter);
                Require(menu.Open && game.Feet.Style==style,"Creative changes the walk to "+style);
            }
            yield return Tap(Key.F4);
            Require(!menu.Open && !game.Paused,"F4 closes it again");
        }

        static IEnumerator Plot(int destination)
        {
            var ledger=game.Freight;
            int wallet=ledger.Credits;
            Require(ledger.Count==0,"empty hold");
            yield return Tap(Key.M);
            var map=game.Map;
            var label=map.WorldLabel(destination);
            yield return Click(label.width>0?label.center:map.WorldPixel(destination));
            Require(map.Open && map.SelectedWorld==destination,"select destination on live chart");
            if(!game.Route.DestinationSet || game.Route.TargetWorld!=destination)
                yield return Click(map.WaypointButton.center);
            yield return Click(map.FreightButton.center);
            Require(map.FreightOpen && game.Route.DestinationSet && game.Route.TargetWorld==destination &&
                ledger.Count==0 && ledger.Credits==wallet,"ship services preserve the waypoint and empty hold");
            yield return Tap(Key.Escape);
            Require(map.Open && !map.FreightOpen,"Back returns to the chart");
            yield return Tap(Key.M);
            Require(!map.Open && game.Route.DestinationSet && game.Route.TargetWorld==destination,
                "cargo leaves the chosen waypoint alone");
            yield return ServiceWater();
            yield return LeaveHelm();
        }

        static IEnumerator ServiceWater()
        {
            var cabin=game.systems;
            int credits=game.Freight.Credits;
            var water=cabin.Water;
            bool basin=game.Hull.Plumbing==ShipType.Pipes.Basin;
            string outlet=basin?"Basin tap":"Tap";
            cabin.Toggle(basin?"Tap":"Basin tap");
            cabin.Toggle("Shower");
            cabin.Toggle("Flush");
            Require(cabin.Plumbing==0 && cabin.Water.Black==water.Black,
                "retired fittings do not draw from the freighter tanks");
            cabin.Toggle(outlet);
            yield return new WaitForSeconds(.4f);
            Require(cabin.Water.Valid && cabin.IsOn(outlet) && cabin.Water.Black==water.Black &&
                cabin.Water.Fresh<water.Fresh && cabin.Water.Grey>water.Grey,
                $"{outlet} draws fresh water into the grey tank");
            if(game.Hull==ShipType.Swift)
            {
                Require(cabin.ServiceWater() && cabin.Water.Valid && cabin.Water.Fresh==WaterState.FreshCapacity &&
                    !cabin.IsOn(outlet) && cabin.Water.Grey==0 && cabin.Water.Black==0 && game.Freight.Credits==credits,
                    "depot services Swift tanks without altering the balance");
                yield break;
            }
            var screen=game.avionics.transform.Find("MFD 2");
            var eye=game.eyes.transform.position;
            void Select(float x,float y) =>
                game.avionics.PointAt(eye,(screen.TransformPoint(x,y,0)-eye).normalized,true,false);
            Select(-.023f,.123f);
            yield return new WaitForSeconds(.25f);
            Require(game.avionics.LifeSupport,"air and water reachable from the freighter helm");
            Select(.124f,-.084f);
            yield return new WaitForSeconds(.25f);
            Require(cabin.Water.Valid && cabin.Water.Fresh==WaterState.FreshCapacity &&
                !cabin.IsOn(outlet) && cabin.Water.Grey==0 && cabin.Water.Black==0 && game.Freight.Credits==credits,
                "depot closes the outlets and services all three tanks without altering trade balance");
            Select(-.023f,.123f);
        }

        static bool CaseAt(Vector3 point,float radius)
        {
            foreach(var mesh in Object.FindObjectsByType<MeshFilter>())
                if(mesh.sharedMesh && mesh.sharedMesh.name=="Ore box" &&
                   Vector3.Distance(mesh.transform.position,point)<radius &&
                   mesh.TryGetComponent<MeshRenderer>(out var skin) && skin.enabled) return true;
            return false;
        }

        static IEnumerator BuyStock()
        {
            var ledger=game.Freight;
            var land=game.Home.Ledger;
            int before=land.Stock(game.FreightPeer), wallet=ledger.Credits;
            land.Provision(game.FreightPeer,700);
            // The board belongs to the helm. Sit down for a moment and come back.
            var station=typeof(Expedition).GetMethod("SetStation",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var motor=game.GetComponent<CharacterController>();
            var (feet,facing)=(game.transform.position,game.transform.rotation);
            station.Invoke(game,new object[]{Expedition.Station.Helm});
            yield return null;
            yield return null;
            yield return Tap(Key.M);
            if(!game.Map.FreightOpen) yield return Click(game.Map.FreightButton.center);
            var button=game.Map.StockButton.center;
            yield return Click(button);
            Require(game.Map.FreightOpen && land.Stock(game.FreightPeer)==700 && ledger.Credits==wallet,"the first click only asks");
            yield return Click(button);
            Require(land.Stock(game.FreightPeer)==1000 && ledger.Credits==wallet-CourierManifest.StockPrice,"the second buys ten crates for 360 credits");
            land.Provision(game.FreightPeer,951);
            yield return Click(button);
            yield return Click(button);
            Require(land.Stock(game.FreightPeer)==951 && ledger.Credits==wallet-CourierManifest.StockPrice && ledger.CanRestock(game)=="Block limit reached","block limit stops the purchase");
            land.Provision(game.FreightPeer,before);
            yield return Tap(Key.M);
            station.Invoke(game,new object[]{Expedition.Station.Walking});
            while(game.ChangingSeat) yield return null;
            motor.enabled=false;
            game.transform.SetPositionAndRotation(feet,facing);
            motor.enabled=true;
            Physics.SyncTransforms();
            yield return null;
            Require(!game.Map.Open && game.Outside,"back outside");
        }

        // Aim beside the walking lane. After flight the case itself is the target.
        static Vector3 FloorSpot(int placed) => game.Hull==ShipType.Dray ?
            new Vector3(1.23f,0,2.42f-placed*.8f) : game.Hull.Floor;

        static IEnumerator OnDeck(int slot,bool placing)
        {
            var ledger=game.Freight;
            var job=ledger[slot];
            var target=placing?FloorSpot(ledger.SecuredCount):job.Rest;
            if(game.Hull==ShipType.Dray) yield return Walk(.42f,target.z+.36f);
            else if(game.Hull==ShipType.Swift) yield return Walk(game.Hull.Deck.Beside.x,game.Hull.Deck.Beside.z);
            else yield return Walk(1.55f,-4.1f);
            yield return Aim(target);
            var ray=new Ray(game.eyes.transform.position,game.eyes.transform.forward);
            if(placing)
                Require(game.Cargo.Stand(ray,0,out _,out bool fits) && fits && game.Prompt.Contains("Set down"),
                    $"case {slot+1} has a clear floor, {game.Prompt}");
            else
                Require(game.Cargo.Aim(ray)==job && game.Prompt.Contains("Pick up") && CaseAt(target,.1f),"case on deck at its recorded position "+(slot+1));
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.35f);
            if(placing)
            {
                Require(job.Stage==FreightStage.Secured && ledger.CarriedBy(game.FreightPeer)==null &&
                    !game.Tools.Carrying && CaseAt(job.Rest,.1f),"case visible where placed "+(slot+1));
                if(ledger.SecuredCount==ledger.Count)
                {
                    if(game.Hull==ShipType.Dray)
                    {
                        Capture("loaded-cradle");
                        yield return Walk(.45f,-2);
                        yield return Aim(game.Freight[0].Rest);
                    }
                    else if(game.Hull==ShipType.Kestrel) yield return Aim(new Vector3(1.737f,1.03f,-5.1f));
                    Capture("locked");
                }
            }
            else
            {
                bool onDeck=CaseAt(target,.1f);
                Require(ledger.CarriedBy(game.FreightPeer)?.Slot==slot && game.Tools.Carrying && !onDeck,
                    $"pick up case from the deck {slot+1}, stage {job.Stage}, carrying {game.Tools.Carrying}, on deck {onDeck}");
            }
        }

        static IEnumerator DropAndResume(int destination)
        {
            var route=game.Route;
            for(int i=0;i<350 && route.Active && route.Progress<.4f;i++) yield return null;
            Require(route.Active && route.Progress is >=.4f and <.5f,"cruise away from both endpoints");
            var before=route.BarycentricPosition;
            var ledger=game.Freight;
            int cases=ledger.Count;
            int credits=ledger.Credits;
            yield return Tap(Key.J);
            // Two frames of free flight may elapse while the key is released.
            var drift=Unity.Mathematics.math.distance(before,game.Path.BarycentricPosition);
            var speed=Unity.Mathematics.math.length(game.Path.BarycentricVelocity);
            Require(game.InOrbit && route.InTransitSpace && !route.Active && !route.Assisting &&
                route.CanSelect(0) && route.CanSelect(destination) && route.TargetWorld==destination &&
                drift<speed*.25+100,$"J drops into free flight at the current position, drift {drift:F0} m");
            Require(ledger.Count==cases && ledger.SecuredCount==cases && ledger.Credits==credits,
                "warp dropout preserves every secured case and balance");
            Capture("warp-dropout");
            Input(default,route.Target.y>=0?Key.DownArrow:Key.UpArrow);
            yield return new WaitForSeconds(1.2f);
            Input();
            yield return null;
            Require(route.Clear && !route.Aligned,"steer away from the destination during free flight");
            yield return Tap(Key.J);
            Require(route.Assisting && !route.Active,"J starts a fresh alignment from the dropout point");
            for(int i=0;i<120 && !route.Active;i++) yield return null;
            Require(route.Active && route.Progress<.1f && route.TargetWorld==destination,
                "warp re-engages towards the chosen planet");
        }

        static IEnumerator ReachOrbit(int destination)
        {
            // Skip cruise to a visible orbit. The real frame change, J command,
            // alignment, warp, world switch and touchdown all run in Expedition.
            bool bound=game.Route.DestinationSet;
            int height=(int)ProximityFlight.OrbitHeight;
            var circular=(float)Math.Sqrt(BinarySystem.Mu(OceanWorld.World)/(OceanWorld.Radius+height));
            var lane=new Transfer();
            lane.Select(destination);
            int i=0;
            for(;i<12;i++)
            {
                lane.Observe(new Orbit(i*Math.PI/6),Vector2.zero);
                if(lane.Clear && !lane.WaitRequired) break;
            }
            Require(i<12,"visible departure lane");
            game.Local.ManualEntry(0,i*Math.PI/6,height,Vector3.forward*circular);
            game.StopTurn(Quaternion.identity);
            yield return null;
            yield return null;
            // A course chosen before the climb holds. Without one the screen stays with the world below.
            Require(game.InOrbit && game.Route.DestinationSet==bound &&
                (bound ? game.Route.Clear && game.Route.TargetWorld==destination : game.Route.TargetWorld==OceanWorld.World),
                "departure orbit");
        }

        static IEnumerator Fly(int destination)
        {
            bool swift=game.Hull==ShipType.Swift;
            if(swift)
            {
                Require(game.SealDoors(),"seal Swift from the helm");
                yield return Until(()=>game.DoorsLocked && !game.DoorOpen && !game.OnSuit,30,"Swift sealed and breathing cabin air");
                if(!game.EngineOn) yield return Tap(Key.I);
                game.SetLimiter(1);
                yield return Until(()=>game.Hovering && game.Local.Clearance>6,30,"lift off with the case",Key.Space);
            }
            else yield return CheckLaunchInterlock();
            yield return FlightViews();
            if(game.GearDown) yield return Tap(Key.L);
            yield return ReachOrbit(destination);
            yield return MapInOrbit();
            yield return Tap(Key.J);
            Time.captureDeltaTime=.1f;
            for(int step=0;step<120 && !game.Route.Active;step++) yield return null;
            Require(game.Route.Active && !game.GearDown,"jump engaged with gear stowed");
            yield return DropAndResume(destination);
            for(int step=0;step<650 && game.Route.Active;step++) yield return null;
            Time.captureDeltaTime=Frame;
            Require(!game.Route.Active && game.InOrbit && OceanWorld.World==destination,"arrive in destination orbit");
            Require(!game.Route.DestinationSet,$"arrival ends the course, deep {game.Route.InTransitSpace}, altitude {game.Path.Altitude}");

            double east=0,north=0;
            Require(FreightRoute.Nearest(destination,ref east,ref north),"dry landing on arrival");
            yield return Land(east,north);
            Require(game.DoorsLocked && !game.DoorOpen,"doors stay sealed and locked through warp and touchdown");
            if(swift)
            {
                game.UnlockDoors();
                Require(!game.DoorsLocked && !game.DoorOpen,"unlock Swift after touchdown");
                Require(game.SealDoors() && game.DoorsLocked,"lock Swift again");
            }
            else
            {
                var eye=game.eyes.transform.position;
                var seal=game.avionics.transform.Find("MFD 2").TransformPoint(.156f,-.125f,0);
                game.avionics.PointAt(eye,(seal-eye).normalized,true,false);
                Require(!game.DoorsLocked && !game.DoorOpen,"Habitat unlocks landed doors without opening them");
                game.avionics.PointAt(eye,(seal-eye).normalized,true,false);
                Require(game.DoorsLocked && !game.DoorOpen,"Habitat locks the ship again");
            }
            yield return Tap(Key.I);
            yield return LeaveHelm();
            game.UnlockDoors();
            Require(game.DoorsLocked,"leaving the helm prevents remote unlocking");
            if(swift) yield return SwiftPassage(false);
        }

        // Stage a short final approach to the actual pin, then wait
        // for the terrain and gear before applying downward thrust.
        static IEnumerator Land(double east,double north)
        {
            Require(OceanWorld.TryLand(east,north,out float deck,out var up),"surveyed dry approach");
            var approach=new ProximityFlight();
            approach.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,deck+7,Vector3.zero);
            typeof(Expedition).GetProperty("Path").SetValue(game,approach.Exit());
            game.StopTurn(Quaternion.FromToRotation(Vector3.up,up));
            yield return null;
            yield return null;
            Require(!game.InOrbit && game.Hovering && !game.GearDown,"descend into local flight");
            yield return Tap(Key.L);
            yield return new WaitForSeconds(2.5f);
            Require(game.GearDown && game.damage.LegsIntact==4,"deploy landing gear");
            Input(default,Key.C);
            for(int step=0;step<200 && game.Hovering;step++) yield return null;
            Input();
            for(int step=0;step<160 && !game.steps.CanOpen;step++) yield return null;
            Require(!game.Hovering && !game.WaterSite && !game.Lost && game.steps.CanOpen,"touch down on dry ground");
        }

        static IEnumerator GearFlight()
        {
            var gear=game.damage.skin.GetComponent<LandingGear>();
            void Reload(bool down)
            {
                var saved=JsonUtility.FromJson<FlightRecord>(JsonUtility.ToJson(game.CaptureFlight()));
                game.HelmAction("Gear");
                gear.Restore(!down);
                typeof(Expedition).GetMethod("Reopen",Inner).Invoke(game,new object[]{saved});
                Require(game.GearDown==down && gear.Extension==(down ? 1 : 0),"restore legs "+(down ? "down" : "up"));
            }
            Require(game.FreightLanded && game.GearDown && gear.Extension==1,"new flight stands on its legs");
            typeof(Expedition).GetMethod("SetStation",Inner).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Until(()=>!game.ChangingSeat,5,"at helm");
            if(!game.EngineOn) yield return Tap(Key.I);
            game.SetLimiter(1);
            yield return Until(()=>game.Local.Clearance>6,30,"lift clear of the ground",Key.Space);
            Require(game.GearDown && gear.Extension==1,"takeoff leaves legs down");
            game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Altitude+500,Vector3.up*110);
            yield return null;
            yield return null;
            Require(game.PilotSpeed>=100 && game.GearDown,"legs stay down above 100 m/s");
            yield return Tap(Key.L);
            yield return Until(()=>gear.Extension==0,3,"fold at speed");
            Reload(false);
            Require(game.PilotSpeed>70,"still above the old deployment limit");
            yield return Tap(Key.L);
            yield return Until(()=>gear.Extension==1,3,"deploy at speed");
            Reload(true);

            const int destination=1;
            Require(game.Route.Select(destination),"select destination");
            yield return ReachOrbit(destination);
            yield return Tap(Key.J);
            yield return Until(()=>game.Route.Active,40,"jump");
            Require(game.GearDown && gear.Extension==1,"jump leaves legs down");
            Time.captureDeltaTime=.1f;
            yield return Until(()=>!game.Route.Active,90,"arrive");
            Time.captureDeltaTime=Frame;
            yield return Tap(Key.L);
            yield return Until(()=>gear.Extension==0,3,"fold before entry");
            double east=0,north=0;
            Require(FreightRoute.Nearest(destination,ref east,ref north),"dry landing site");
            Require(OceanWorld.TryLand(east,north,out float deck,out var up),"survey the approach");
            var approach=new ProximityFlight();
            approach.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,deck+12,Vector3.down*2);
            typeof(Expedition).GetProperty("Path").SetValue(game,approach.Exit());
            game.StopTurn(Quaternion.FromToRotation(Vector3.up,up));
            yield return Until(()=>!game.InOrbit && game.Hovering,3,"enter local flight");
            Require(!game.GearDown && gear.Extension==0,"entry leaves legs up");
            yield return Until(()=>game.GearApproach,5,"warn on approach",Key.C);
            yield return Until(()=>!game.Hovering,30,"hull settles without legs",Key.C);
            Require(!game.GearDown && gear.Extension==0 && !game.WaterSite && !game.Lost,"belly landing");
        }

        static IEnumerator Run()
        {
            yield return null;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            keys=InputSystem.AddDevice<Keyboard>();
            mouse=InputSystem.AddDevice<Mouse>();
            Application.runInBackground=true;
            Time.captureDeltaTime=Frame;
            UnityEngine.Random.InitState(271828);
            Input();
            game.OpenTitle();
            game.RequestNew(); // Free flight supplies the complete tool belt.
            // The title is paused. Its unscaled survey can span hundreds of headless frames.
            // Shaders that have changed are compiled first, which takes minutes on a busy machine.
            double entryDeadline=Time.realtimeSinceStartupAsDouble+400;
            while((game.Boarding || TitleView.Covers) && Time.realtimeSinceStartupAsDouble<entryDeadline) yield return null;
            Require(!game.Boarding && !TitleView.Covers && !game.AtTitle,"finished preparing the landing site"+(game.Boarding?", waits for "+game.Waiting:""));
            yield return new WaitForSeconds(.5f);
            if(SolidOnly)
            {
                yield return Solid();
                Complete();
                yield break;
            }
            var requested=ShipType.Named(Environment.GetEnvironmentVariable("HELIOPAUSE_SHIP"));
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_FREIGHT_TEST")=="gear")
            {
                Require(game.Hull==requested,"loaded "+requested.Name);
                yield return GearFlight();
                Complete();
                yield break;
            }
            Require(!game.Paused && !game.AtTitle && AudioListener.volume==0 && game.Model,"silent new session");
            // Suit, bottle and hose are only used where nobody can breathe.
            FoulAir.Set(game,true);
            const int destination=1;
            bool dray=requested==ShipType.Dray;
            if(requested==ShipType.Swift)
            {
                Require(game.Model.Type==requested && Fleet.Active==requested,"Swift loaded");
                FootingWind();
                WadingSuit();
                WadingMarks();
                ShipMassChecks.Run(game);
                yield return Supplies();
                yield return CheckCameraResponse();
                yield return CheckSlots();
                yield return RaiseScanner();
                yield return TakeHelm();
                CheckSwiftGlass();
                yield return SurfacePins(destination);
                yield return Plot(destination);
                yield return SwiftPassage(false);
                yield return SwiftOutside();
                yield return CheckDetector();
                yield return MapOnFoot();
                yield return BuyStock();
                int wallet=game.Freight.Credits;
                Require(game.Freight.Box(game.FreightPeer),"take a printed box");
                yield return null;
                var box=game.Freight[0];
                string id=box.Id;
                yield return Walk(1.05f,0);
                Require(!game.Outside && game.Tools.Carrying,"carry the case up Swift's steps");
                yield return OnDeck(0,true);
                var rest=box.Rest;
                Require(game.Mass.CargoKg==box.Kilograms && game.Route.DestinationSet && game.Route.TargetWorld==destination,
                    "one case secured in Swift with the course unchanged");
                Require(!game.SealDoors() && game.DoorOpen && !game.DoorsLocked,"remote seal requires a seated pilot");
                yield return TakeHelm();
                yield return Fly(destination);
                Require(game.Freight.Count==1 && game.Freight[0].Id==id && game.Freight[0].Rest==rest &&
                    game.Freight.SecuredCount==1 && game.Mass.CargoKg==box.Kilograms && game.Freight.Credits==wallet,
                    "Swift lands with the same secured case and balance");
                yield return Walk(1.05f,0);
                yield return Hatch();
                yield return OnDeck(0,false);
                yield return SwiftOutside();
                Require(game.Freight.CarriedBy(game.FreightPeer)?.Id==id && game.Freight[0].Own && game.Tools.Carrying &&
                    game.Mass.CargoKg==0 && game.Freight.Credits==wallet,"unload the same ore box on Ochre");
                Complete();
                yield break;
            }
            Require((dray || requested==ShipType.Kestrel) && game.Model.Type==requested && Fleet.Active==requested,"requested hull loaded");
            Require(dray ? game.Trike is { Docked:true } && game.Drover is { Docked:true } : game.Trike==null && game.Drover==null,
                "only the Dray provides a cargo trike and a Drover");
            Require(dray ? game.CargoRamp is { Safe:true } && game.Bay.CargoDoor is { Open:false, Aperture:0 } :
                game.CargoRamp==null && game.Bay.CargoDoor==null,"only the Dray starts with a sealed ramp and bulkhead");
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_FREIGHT_TEST")=="left")
            {
                yield return LeftBehind();
                Complete();
                yield break;
            }
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_FREIGHT_TEST")=="doors")
            {
                yield return OpenDoorFlight(dray);
                Complete();
                yield break;
            }
            var ledger=game.Freight;
            Require(ledger.Count==0 && FreightDepot.Attending(game) && game.systems.CanServiceWater,
                "SITE services work with an empty hold");
            FootingWind();
            if(!dray) CheckDryRooms();
            WadingSuit();
            WadingTrike();
            WadingMarks();
            ShipMassChecks.Run(game);
            yield return Supplies();
            if(!dray)
            {
                yield return CheckCameraResponse();
                yield return CheckSlots();
                CheckGlass();
                yield return CheckDetector();
                yield return RaiseScanner();
            }
            yield return TakeHelm();
            if(dray) yield return HelmRamp();
            yield return SurfacePins(destination);
            yield return Plot(destination);
            if(dray)
            {
                yield return EnterHold(true);
                TrikePhysics();
                yield return MakeWay(true);
                yield return SealedDrive();
                yield return MakeWay(false);
                yield return ServiceTrike();
                yield return SwapCells();
                yield return LowerRamp();
                CheckSternWeather();
            }
            int boxes=dray?3:1;
            for(int slot=0;slot<boxes;slot++)
            {
                if(dray)
                {
                    yield return Walk(.45f,-7);
                    yield return Walk(.45f,game.CargoRamp.Tip.z-1.5f);
                    Require(game.Outside && game.Feet.Grounded,"walk off the ramp");
                }
                else yield return DownLadder();
                if(slot==0) yield return MapOnFoot();
                if(slot==0) yield return BuyStock();
                Require(ledger.Box(game.FreightPeer),"take a printed box");
                yield return null;
                if(dray)
                {
                    yield return Walk(.45f,-7);
                    Require(!game.Outside && game.Tools.Carrying,"carry the case up the ramp");
                }
                else yield return ClimbLadder(false);
                if(dray && slot==0)
                {
                    yield return MakeWay(true);
                    yield return TrikeRun();
                    yield return MakeWay(false);
                }
                yield return OnDeck(slot,true);
            }
            Require(game.Route.DestinationSet && game.Route.TargetWorld==destination,
                "loading cargo leaves the waypoint alone");
            if(!dray)
            {
                yield return Walk(1.35f,KestrelWalk.Entrance);
                yield return Hatch();
                yield return Walk(0,KestrelWalk.Entrance);
            }
            else
            {
                yield return Walk(.1f,3.6f);
                yield return CargoGate(true);
                yield return Walk(0,6);
            }
            Require(!game.SealDoors() && game.DoorOpen && !game.DoorsLocked,"remote seal requires a seated pilot");
            yield return TakeHelm();
            Capture("helm");
            int expected=ledger.Credits;
            yield return Fly(destination);
            Require(ledger.Credits==expected && ledger.Count==boxes,
                "the crossing keeps the cargo and balance");
            if(dray)
            {
                yield return EnterHold();
                yield return LowerRamp();
            }
            else yield return Walk(0,KestrelWalk.Entrance);
            yield return OnDeck(0,false);
            Require(ledger.CarriedBy(game.FreightPeer).Own && ledger.Credits==expected,"ore box in hand after landing");
            if(!dray)
            {
                yield return DownLadder();
                Require(ledger.CarriedBy(game.FreightPeer).Own,"carry the ore box outside on Ochre");
            }
            Complete();
        }

        static void Complete()
        {
            SessionState.SetBool(Running,false);
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }
    }
}
