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
            FreightRouteChecks.Validate();
            Debug.Log("PASS surveyed approaches");
            ProductChecks.Validate();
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
                // Unity 6000.7 may race its own search index during editor startup.
                if(message.Contains("ArgumentOutOfRangeException") && stack.Contains("UnityEditor.Search.SearchDatabase") &&
                   stack.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup") && !stack.Contains("Heliopause.")) return;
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
                $"prompt '{game.Prompt}', target '{game.Target}', message '{game.Message}', dispatch '{game.Freight?.Message}', " +
                $"world {OceanWorld.World}, location {game.Local.Position:F2}, velocity {game.Local.Velocity:F2}, " +
                $"orbit {game.InOrbit}, target {game.Route.TargetWorld}, warp {game.Route.Progress:P0}, " +
                $"guiding {game.Route.Assisting}, waypoint {game.Map.WaypointSet}, " +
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
        // The way through the hold, past both vehicles and the starboard pallets.
        const float Lane=.6f;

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
            Require(game.Prompt.Contains("Open hatch"),"pressure hatch is in reach");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(1.25f);
            Require(game.HatchAperture==1 && !game.seal.enabled,"pressure door opens");
        }

        static IEnumerator DownRamp()
        {
            yield return Walk(0,KestrelWalk.Entrance);
            yield return Walk(1.35f,KestrelWalk.Entrance);
            yield return Hatch();
            yield return Walk(game.steps.RampTip.x+1,KestrelWalk.Entrance);
            Require(game.Outside && game.Feet.Grounded,"descend the ramp to solid ground");
        }

        static IEnumerator UpRamp()
        {
            yield return Walk(game.steps.RampTip.x+.5f,KestrelWalk.Entrance);
            if(game.Freight.CarriedBy(game.FreightPeer)?.Slot==0)
            {
                yield return Aim(game.steps.HatchBounds.center);
                Capture("ramp");
            }
            yield return Walk(3.92f,KestrelWalk.Entrance);
            yield return Hatch();
            yield return Walk(1.3f,KestrelWalk.Entrance);
            Require(!game.Outside && game.Feet.Grounded,"board via the ramp");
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

        static IEnumerator TakeHelm()
        {
            yield return Walk(0,7.3f);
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

        // More building stock from the test menu, with real clicks.
        static IEnumerator Supplies()
        {
            var ledger=game.Home.Ledger;
            var menu=game.weather.DebugPanel;
            int racks=ledger.Stock(game.FreightPeer);
            float kg=game.Mass.Kilograms;
            yield return Tap(Key.F4);
            Require(menu.Open,"F4 opens the test menu");
            float unit=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            var button=WeatherDebug.Supply(Screen.width/unit,menu.Count).center*unit;
            button.y=Screen.height-button.y;
            for(int i=0;i<2;i++) yield return Click(button);
            Require(menu.Open && ledger.Stock(game.FreightPeer)==racks+2*WeatherDebug.SupplyKg,"each click adds ten tons of building stock");
            Require(game.Mass.Kilograms-kg<=HomeLedger.Issued-racks+.5f,"stock beyond full racks weighs nothing");
            for(int i=0;i<12;i++) WeatherDebug.Deliver(game);
            Require(ledger.Stock(game.FreightPeer)==WeatherDebug.MostKg,"the supply ends at 100 t");
            ledger.Provision(game.FreightPeer,racks);
            foreach(var style in new[]{WalkStyle.Old,WalkStyle.Heavy,WalkStyle.New})
            {
                button=WeatherDebug.Gait(Screen.width/unit,menu.Count,(int)style).center*unit;
                button.y=Screen.height-button.y;
                yield return Click(button);
                Require(menu.Open && game.Feet.Style==style,"a click changes the walk to "+style);
            }
            yield return Tap(Key.F4);
            Require(!menu.Open && !game.Paused,"F4 closes it again");
        }

        static IEnumerator Order(int destination)
        {
            var ledger=game.Freight;
            int wallet=ledger.Credits;
            Require(ledger.Count==0 && !ledger.Loaded,"no existing orders");
            Require(!ledger.Accept(game,OceanWorld.World,FreightKind.Dispatch),"reject same-world dispatch");
            // Kestrel books from orbit. Sounder books at the landing site,
            // with the pickup cabinet placed beside its loading ramp.
            if(Fleet.Active!=ShipType.Sounder)
            {
                yield return Lift();
                yield return ReachOrbit(destination);
                Require(!game.FreightLanded && !game.GearDown,"reserve cargo from orbit before landing");
            }
            yield return Tap(Key.M);
            var map=game.Map;
            var label=map.WorldLabel(destination);
            yield return Click(label.width>0?label.center:map.WorldPixel(destination));
            Require(map.Open && map.SelectedWorld==destination,"select destination on live chart");
            if(Fleet.Active==ShipType.Sounder) yield return Click(map.DispatchButton.center);
            else
            {
                yield return Click(map.FreightButton.center);
                var quote=map.OfferButton(FreightKind.Premium).center;
                yield return Click(quote);
                Require(ledger.Count==0 && ledger.Credits==wallet,"preview premium case without a debit");
                yield return Click(quote);
                wallet-=900;
                Require(ledger[0] is {Kind:FreightKind.Premium,Units:100,Profit:6800} && ledger.Credits==wallet,
                    "Vesper premium case, 100 capsules and one 900 credit debit");
            }
            Require(Resources.Load<Texture2D>("FreightGoods") is {width:1728,height:576},
                "freight catalogue textures imported at atlas resolution");
            Require(map.FreightOpen && map.WaypointSet && map.SelectedWorld==OceanWorld.World && ledger.Count==1 &&
                ledger.SecuredCount==0 && ledger.Message?.Contains(ledger[0].Name)==true &&
                ledger[0].Stage==FreightStage.Pickup && ledger[0].Destination==destination,
                "order tracks pickup on the current planet before loading cargo");
            if(Fleet.Active==ShipType.Sounder)
            {
                yield return Click(map.OfferButton(FreightKind.Trade).center);
                yield return Click(map.OfferButton(FreightKind.Premium).center);
                Require(ledger.Count==1 && ledger.Credits==wallet,
                    "changing products cannot confirm a previous quote");
            }
            // A mixed load on Sounder, one premium case on Kestrel. A ledger
            // slot identifies an order, not a physical position in the hold.
            var extra=game.Hull.Stern ? new[]{FreightKind.Medicinal,FreightKind.Trade} : Array.Empty<FreightKind>();
            foreach(var kind in extra)
            {
                int i=ledger.Count;
                var offer=CourierManifest.Offer(OceanWorld.World,destination,kind);
                if(offer.Cost>0)
                {
                    yield return Click(map.OfferButton(kind).center);
                    Require(ledger.Count==i && ledger.Credits==wallet,"preview medicine without charging for it");
                }
                yield return Click(map.OfferButton(kind).center);
                wallet-=offer.Cost;
                Require(ledger[i]?.Stage==FreightStage.Pickup && ledger[i].Id!=ledger[i-1].Id &&
                    ledger[i].Destination==destination && ledger[i].Kind==kind && ledger.Credits==wallet,
                    $"reserve {kind} in bay {i+1} at quoted cost {offer.Cost}");
            }
            if(ledger.Count>1)
            {
                yield return Click(map.TrackButton(0).center);
                Require(ledger.Focus.Name=="Storm recorder" && ledger.ActiveSlot==0 && ledger.SecuredCount==0 &&
                    ledger.Credits==wallet && map.LocalGuidance(game),"track the named order without cancelling or buying");
            }
            yield return Tap(Key.Escape);
            Require(!map.Open && map.WaypointSet && map.LocalGuidance(game),
                "closing the chart leaves local pickup guidance active");
            Require(ledger.Count==1+extra.Length && ledger.Credits==wallet,"all selected orders at their quoted cost");
            Require(!ledger.Act(game,0,FreightAction.Secure,game.FreightPeer) &&
                !ledger.Act(game,0,FreightAction.Deliver,game.FreightPeer) && ledger.Credits==wallet,
                "uncollected cases cannot lock or pay");
            if(Fleet.Active!=ShipType.Sounder)
            {
                var pickup=ledger.Focus;
                Require(pickup.PickupApron && FreightRoute.Approach(game,out var offset,out float pitch,out var name) &&
                    name=="PICKUP LZ" && pitch>0 && offset.magnitude<300000 &&
                    Vector2.Distance(offset,FreightRoute.Offset(game,pickup.PickupLZEast,pickup.PickupNorth))<.1f,
                    "orbital booking targets an accessible landing apron on Vesper");
                Require(!ledger.Act(game,0,FreightAction.PickUp,game.FreightPeer),
                    "reservation from orbit cannot collect the physical case remotely");
                Capture("pickup-orbit");
                yield return MapInOrbit();
                yield return Tap(Key.J);
                Require(!game.Route.Active && !game.Route.Assisting && map.LocalGuidance(game),
                    "J cannot skip the local pickup");
                yield return Land(pickup.PickupLZEast,pickup.PickupNorth);
                yield return Tap(Key.I);
            }
            yield return ServiceWater();
            CheckTerminalPin("PICKUP");
            Capture("pickup-navigation");
            yield return Tap(Key.V);
            // Rotate to clear the terminal from behind the hull in both views.
            Input(new Vector2(Fleet.Active==ShipType.Sounder?-68:77,-17));
            yield return null;
            Input();
            yield return null;
            Capture("pickup-site");
            yield return Tap(Key.V);
            yield return LeaveHelm();
        }

        static IEnumerator ServiceWater()
        {
            var cabin=game.systems;
            int credits=game.Freight.Credits;
            var water=cabin.Water;
            cabin.Toggle("Basin tap");
            cabin.Toggle("Shower");
            cabin.Toggle("Flush");
            Require(cabin.Plumbing==0 && cabin.Water.Black==water.Black,
                "retired fittings do not draw from the freighter tanks");
            cabin.Toggle("Tap");
            yield return new WaitForSeconds(.4f);
            Require(cabin.Water.Valid && cabin.IsOn("Tap") && cabin.Water.Black==water.Black &&
                cabin.Water.Fresh<water.Fresh && cabin.Water.Grey>water.Grey,
                "the galley outlet draws fresh water into the grey tank");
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
                !cabin.IsOn("Tap") && cabin.Water.Grey==0 && cabin.Water.Black==0 && game.Freight.Credits==credits,
                "depot closes the outlets and services all three tanks without altering trade balance");
            Select(-.023f,.123f);
        }

        static void CheckTerminalPin(string expected)
        {
            Require(game.FreightLanded && game.Freight.Focus!=null,"landed with a selected shipment");
            var terminal=game.Depot.Terminal(game.Freight.Focus.Slot);
            Require(terminal && terminal.gameObject.activeInHierarchy,"physical "+expected+" station present");
            // Resolve the physical cabinet into east and north independently
            // of the geodesic calculation used to place its guidance marker.
            var actual=game.Rotation*terminal.position;
            var point=new Vector2(actual.x,actual.z);
            Require(FreightRoute.Approach(game,out var pin,out _,out string label) && label==expected &&
                pin.magnitude<50 && Vector2.Distance(point,pin)<.1f,
                $"{expected} marker {pin:F2} matches the station {point:F2} in metres east and north");
            CheckPin(expected,terminal.TransformPoint(0,1.65f,0));
        }

        static void CheckPin(string action,Vector3 target)
        {
            Require(game.GetComponent<Instruments>().FreightPin(out var point,out var label) &&
                label.StartsWith(action,StringComparison.Ordinal) && Vector3.Distance(point,target)<.1f,
                $"HUD {action} pin at {point:F2} targets physical fixture {target:F2}");
        }

        // A logical lock is insufficient if the case is invisible or left behind.
        static bool CaseAt(Vector3 point,float radius)
        {
            foreach(var mesh in Object.FindObjectsByType<MeshFilter>())
                if(mesh.sharedMesh && mesh.sharedMesh.name=="Transit case" &&
                   Vector3.Distance(mesh.transform.position,point)<radius &&
                   mesh.TryGetComponent<MeshRenderer>(out var skin) && skin.enabled) return true;
            return false;
        }

        static IEnumerator AtTerminal(int slot,bool collecting)
        {
            var ledger=game.Freight;
            var site=game.Depot.Terminal(slot);
            Require(site && site.gameObject.activeInHierarchy,"station present for bay "+(slot+1));
            Require(site.TryGetComponent<MeshCollider>(out var proxy) && proxy.sharedMesh &&
                proxy.sharedMesh.isReadable && !site.GetComponent<MeshFilter>(),
                "readable collision mesh isolated from the GPU-only housing");
            if(Fleet.Active==ShipType.Sounder && !collecting)
                yield return Walk(9,game.CargoRamp.Tip.z-1);
            var approach=site.TransformPoint(0,0,-1.85f);
            yield return Walk(approach.x,approach.z);
            if(slot==0)
            {
                yield return Aim(site.TransformPoint(0,1.04f,-.4f));
                Capture(collecting?"pickup":"recipient");
            }
            Require(game.Depot.CanReach(game.transform.position,slot) &&
                !game.Depot.CanReach(site.TransformPoint(0,0,1.5f),slot),"front reach accepted, rear reach refused");
            if(collecting && slot==0)
            {
                // A remote player's proposed pickup must not reach through a wall.
                var blocker=new GameObject("Freight line-of-sight test");
                try
                {
                    blocker.transform.SetPositionAndRotation(site.TransformPoint(0,1,-.9f),site.rotation);
                    blocker.AddComponent<BoxCollider>().size=new(1.8f,2,.1f);
                    Physics.SyncTransforms();
                    Require(!game.Depot.CanReach(game.transform.position,slot),"solid wall blocks guest pickup");
                }
                finally { Object.DestroyImmediate(blocker); }
            }
            float x=game.Depot.Across(slot);
            var door=site.TransformPoint(x,1.055f,-.4f);
            CheckPin((collecting?"PICKUP":"DELIVERY")+"    "+ledger[slot].Name,site.TransformPoint(x,1.4f,-.44f));
            // The shutter opens while walking to the station.
            yield return Aim(door);
            var ray=new Ray(game.eyes.transform.position,game.eyes.transform.forward);
            Require(game.Depot.Aim(game,ray,out int hit,out var action,out var prompt) && hit==slot &&
                action==(collecting?FreightAction.PickUp:FreightAction.Deliver),
                $"terminal aim bay {slot+1}, {prompt}");
            int wallet=ledger.Credits;
            var job=ledger[slot];
            int amount=job.Value;
            var center=site.TransformPoint(x,1.026f,-.121f);
            if(collecting) Require(CaseAt(center,.2f),"physical case waiting behind shutter");
            yield return Tap(Key.E);
            if(collecting)
            {
                Require(ledger.CarriedBy(game.FreightPeer)?.Id==job.Id && game.Tools.Carrying && !CaseAt(center,.2f),
                    "case leaves the terminal in the pilot's hand");
                CheckPin("SHIP",game.ObservedHull.Floor);
                if(slot==0 && ledger.Count>1)
                {
                    var next=Array.Find(ledger.Snapshot(),order=>order?.Stage==FreightStage.Pickup);
                    Require(next!=null && !ledger.Act(game,next.Slot,FreightAction.PickUp,game.FreightPeer),"cannot carry two cases");
                }
                Require(!ledger.Act(game,slot,FreightAction.Deliver,game.FreightPeer) && ledger.Credits==wallet,
                    "sender cannot pay a destination receipt");
            }
            else
            {
                Require(ledger[slot]==null && ledger.CarriedBy(game.FreightPeer)==null &&
                    !game.Tools.Carrying && amount>0 && ledger.Credits==wallet+amount,$"handoff credits {amount} to balance {ledger.Credits}");
                Require(CaseAt(center,.2f),"recipient holds the parcel while shutter closes");
                if(slot==0) Capture("handoff");
                yield return new WaitForSeconds(.5f);
                Require(!CaseAt(center,.2f),"receiver stows the case behind the shutter");
                yield return Tap(Key.E);
                Require(!ledger.Act(game,slot,FreightAction.Deliver,game.FreightPeer) &&
                    ledger.Credits==wallet+amount,"repeated interaction cannot pay twice");
                if(slot==0) yield return BuyStock();
            }
        }

        // Building stock comes from the same board as field service.
        static int spent;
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
            spent+=CourierManifest.StockPrice;
            land.Provision(game.FreightPeer,951);
            yield return Click(button);
            yield return Click(button);
            Require(land.Stock(game.FreightPeer)==951 && ledger.Credits==wallet-CourierManifest.StockPrice && ledger.CanRestock(game)=="Racks are full","full racks take no more");
            land.Provision(game.FreightPeer,before);
            yield return Tap(Key.M);
            station.Invoke(game,new object[]{Expedition.Station.Walking});
            while(game.ChangingSeat) yield return null;
            motor.enabled=false;
            game.transform.SetPositionAndRotation(feet,facing);
            motor.enabled=true;
            Physics.SyncTransforms();
            yield return null;
            Require(!game.Map.Open && game.Outside,"back to the terminal");
        }

        // Aim beside the walking lane. After flight the case itself is the target.
        static Vector3 FloorSpot(int placed) => game.Hull.Stern ?
            game.Hull.Floor+new Vector3(1.5f,0,(placed-1)*.7f) : game.Hull.Floor;

        static IEnumerator OnDeck(int slot,bool placing)
        {
            var ledger=game.Freight;
            var job=ledger[slot];
            var target=placing?FloorSpot(ledger.SecuredCount):job.Rest;
            if(game.Hull.Stern) yield return Walk(Lane,target.z);
            else yield return Walk(1.737f,-3.8f);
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
                    if(game.Hull.Stern)
                    {
                        Capture("loaded-cradle");
                        yield return Walk(Lane,-18.3f);
                        yield return Aim(new Vector3(0,.70f,-12.5f));
                    }
                    else yield return Aim(new Vector3(1.737f,1.03f,-5.1f));
                    Capture("locked");
                }
            }
            else Require(ledger.CarriedBy(game.FreightPeer)?.Slot==slot && game.Tools.Carrying && !CaseAt(target,.1f),
                "pick up case from the deck "+(slot+1));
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
                route.CanSelect(ledger.Focus.Origin) && route.CanSelect(destination) && route.TargetWorld==destination &&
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
                "warp re-engages towards the original delivery planet");
        }

        static IEnumerator ReachOrbit(int destination)
        {
            // Skip cruise to a visible orbit. The real frame change, J command,
            // alignment, warp, world switch and touchdown all run in Expedition.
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
            // Before the first case is loaded the screen stays with the world below.
            bool loaded=game.Freight.SecuredCount>0;
            Require(game.InOrbit && game.Route.DestinationSet==loaded &&
                (loaded ? game.Route.Clear && game.Route.TargetWorld==destination : game.Route.TargetWorld==OceanWorld.World),
                "departure orbit");
        }

        static IEnumerator Fly(int destination)
        {
            yield return CheckLaunchInterlock();
            yield return FlightViews();
            yield return ReachOrbit(destination);
            yield return Tap(Key.J);
            Time.captureDeltaTime=.1f;
            for(int step=0;step<120 && !game.Route.Active;step++) yield return null;
            Require(game.Route.Active && !game.GearDown,"jump engaged with gear stowed");
            Require(!game.Freight.Act(game,0,FreightAction.Release,game.FreightPeer) &&
                game.Freight[0].Stage==FreightStage.Secured,"cannot release a case in warp");
            yield return DropAndResume(destination);
            for(int step=0;step<650 && game.Route.Active;step++) yield return null;
            Time.captureDeltaTime=Frame;
            Require(!game.Route.Active && game.InOrbit && OceanWorld.World==destination,"arrive in destination orbit");
            Require(!game.Route.DestinationSet && game.Map.LocalGuidance(game),"arrival leaves only the depot below to fly to");

            var job=game.Freight.Focus;
            Require(FreightRoute.Approach(game,out var offset,out float pitch,out var label) &&
                label=="CARGO LZ" && pitch>0 && offset.magnitude is >160000 and <190000,
                $"insertion ahead of landing zone {offset.magnitude:F0} m at {pitch:F1} degrees");
            yield return Land(job.DropEast-FreightRoute.Apron,job.DropNorth);
            CheckTerminalPin("DELIVERY");
            Require(game.DoorsLocked && !game.DoorOpen,"doors stay sealed and locked through warp and touchdown");
            var eye=game.eyes.transform.position;
            var seal=game.avionics.transform.Find("MFD 2").TransformPoint(.156f,-.125f,0);
            game.avionics.PointAt(eye,(seal-eye).normalized,true,false);
            Require(!game.DoorsLocked && !game.DoorOpen,"Habitat unlocks landed doors without opening them");
            game.avionics.PointAt(eye,(seal-eye).normalized,true,false);
            Require(game.DoorsLocked && !game.DoorOpen,"Habitat locks the ship again");
            yield return Tap(Key.I);
            yield return LeaveHelm();
            game.UnlockDoors();
            Require(game.DoorsLocked,"leaving the helm prevents remote unlocking");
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
            while(game.Boarding && Time.realtimeSinceStartupAsDouble<entryDeadline) yield return null;
            Require(!game.Boarding && !game.AtTitle,"finished preparing the landing site"+(game.Boarding?", waits for "+game.Waiting:""));
            yield return new WaitForSeconds(.5f);
            if(SolidOnly)
            {
                yield return Solid();
                Complete();
                yield break;
            }
            Require(!game.Paused && !game.AtTitle && AudioListener.volume==0 && game.Model,"silent new session");
            // Suit, bottle and hose are only used where nobody can breathe.
            FoulAir.Set(game,true);
            bool sounder=Environment.GetEnvironmentVariable("HELIOPAUSE_SHIP")=="Sounder";
            Require((game.Model.Type==ShipType.Sounder)==sounder && Fleet.Active==game.Model.Type,"requested hull loaded");
            Require(sounder ? game.Trike is { Docked:true } && game.Drover is { Docked:true } : game.Trike==null && game.Drover==null,
                "only the freighter provides a cargo trike and a Drover");
            Require(sounder ? game.CargoRamp is { Safe:true } : game.CargoRamp==null,
                "only Sounder starts with a sealed stern ramp");
            Require(sounder ? game.Bay.CargoDoor is { Open:false, Aperture:0 } : game.Bay.CargoDoor==null,
                "only Sounder starts with a sealed cargo gate");
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_FREIGHT_TEST")=="left")
            {
                yield return LeftBehind();
                Complete();
                yield break;
            }
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_FREIGHT_TEST")=="doors")
            {
                yield return OpenDoorFlight(sounder);
                Complete();
                yield break;
            }
            const int destination=1;
            var ledger=game.Freight;
            Require(!ledger.Loaded && game.Guidance.Terminals.Count==0 && game.Depot.Attending(game) && game.systems.CanServiceWater,
                "the starting berth offers depot service without a freight order");
            FootingWind();
            CheckDryRooms();
            WadingSuit();
            WadingTrike();
            WadingMarks();
            ShipMassChecks.Run(game);
            yield return Supplies();
            CheckGlass();
            yield return RaiseScanner();
            yield return TakeHelm();
            if(sounder) yield return HelmRamp();
            yield return SurfacePins(destination);
            yield return Order(destination);
            if(sounder)
            {
                yield return EnterHold(true);
                TrikePhysics();
                yield return MakeWay(true);
                yield return SealedDrive();
                yield return MakeWay(false);
                yield return ServiceTrike();
                yield return SwapCells();
                yield return CycleRamp(true);
                yield return CheckRampClearance();
            }
            // Delivery removes orders, leaving holes in the original manifest.
            var cargo=Array.FindAll(ledger.Snapshot(),job=>job!=null);
            foreach(var saved in cargo)
            {
                int slot=saved.Slot;
                if(sounder) yield return DescendStern(slot==0);
                else yield return DownRamp();
                if(slot==0) yield return MapOnFoot();
                yield return AtTerminal(slot,true);
                if(sounder) yield return ClimbStern(slot==0);
                else yield return UpRamp();
                if(sounder && slot==0)
                {
                    yield return MakeWay(true);
                    yield return TrikeRun();
                    yield return MakeWay(false);
                }
                yield return OnDeck(slot,true);
                if(ledger.SecuredCount<cargo.Length)
                    Require(game.Map.LocalGuidance(game) && ledger.Focus?.Stage==FreightStage.Pickup,
                        "guide to the next local pickup while cases remain");
            }
            Require(game.Map.WaypointSet && !game.Map.LocalGuidance(game) && game.Route.TargetWorld==destination,
                "securing the last case switches guidance from pickup to delivery");
            if(!sounder)
            {
                for(int i=0;i<50 && game.SideHatchOpen;i++) yield return null;
                yield return Walk(1.35f,KestrelWalk.Entrance);
                yield return Hatch();
            }
            else
            {
                yield return Walk(0,-10.55f);
                yield return CargoGate(false,true);
            }
            yield return Walk(0,KestrelWalk.Entrance);
            Require(!game.SealDoors() && game.DoorOpen && !game.DoorsLocked,"remote seal requires a seated pilot");
            yield return TakeHelm();
            Capture("helm");
            int expected=ledger.Credits;
            spent=0;
            yield return Fly(destination);
            Require(ledger.Credits==expected && ledger.Count==cargo.Length,
                "arrival alone pays nothing");
            if(sounder)
            {
                yield return EnterHold(false);
                yield return CycleRamp(true);
            }
            else yield return Walk(0,KestrelWalk.Entrance);
            foreach(var saved in cargo)
            {
                int slot=saved.Slot;
                Require(ledger[slot]?.Id==saved.Id,"same case after the crossing");
                expected+=ledger[slot].Value;
                yield return OnDeck(slot,false);
                if(sounder) yield return DescendStern(false);
                else yield return DownRamp();
                if(slot==0) Require(!game.DoorsLocked,"captain unlocks the landed ship by using the local control");
                yield return AtTerminal(slot,false);
                if(ledger.Count==0)
                {
                    yield return Aim(new Vector3(0,.7f,sounder?-3.5f:1.5f));
                    Capture("arrival");
                }
                if(sounder)
                {
                    yield return Walk(9,game.CargoRamp.Tip.z-1);
                    yield return ClimbStern(false);
                }
            }
            expected-=spent;
            Require(!ledger.Loaded && ledger.Count==0 && ledger.Credits==expected &&
                !FreightRoute.Approach(game,out _,out _,out _),"empty hold, no stale guidance, expected balance "+expected);
            Require(Journey.Available && Journey.Credits==expected && Journey.SavedShip==game.Hull,
                "journey records the resulting balance and hull");
            if(sounder) yield return CycleRamp(false);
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
