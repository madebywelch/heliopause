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
            CustomsChecks.Validate();
            Debug.Log("PASS customs outcomes");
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
                $"gear {game.damage.LegsIntact}, lost {game.Lost}, hover {game.Hovering}, water {game.WaterSite}, " +
                $"stairs {game.steps.HatchHint}");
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
        static IEnumerator Walk(float x,float z)
        {
            Vector3 Course()=>new(x-game.transform.position.x,0,z-game.transform.position.z);
            int budget=(int)(Course().magnitude/Frame)+40;
            while(Course().magnitude>.09f && --budget>0)
            {
                Input(Turn(Course()+Vector3.down*Course().magnitude*.18f),Key.W);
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

        static IEnumerator Order(int destination)
        {
            var ledger=game.Freight;
            int wallet=ledger.Credits;
            Require(ledger.Count==0 && ledger.Capacity==(Sounder.Active?3:1),"empty hold matches hull");
            Require(!ledger.Accept(game,OceanWorld.World,FreightKind.Dispatch),"reject same-world dispatch");
            yield return Tap(Key.M);
            var map=game.Map;
            var label=map.WorldLabel(destination);
            yield return Click(label.width>0?label.center:map.WorldPixel(destination));
            Require(map.Open && map.SelectedWorld==destination,"select destination on live chart");
            yield return Click(map.DispatchButton.center);
            Require(map.FreightOpen && map.WaypointSet && ledger.Count==1 &&
                ledger[0].Stage==FreightStage.Pickup && ledger[0].Destination==destination,
                "click dispatch, reserve pickup without loading cargo");
            if(ledger.Capacity>1)
            {
                yield return Click(map.OfferButton(FreightKind.Trade).center);
                yield return Click(map.OfferButton(FreightKind.Contraband).center);
                Require(ledger.Count==1 && ledger.Credits==wallet,
                    "one click cannot confirm a paid or restricted order");
            }
            for(int i=1;i<ledger.Capacity;i++)
            {
                yield return Click(map.OfferButton(FreightKind.Dispatch).center);
                Require(ledger[i]?.Stage==FreightStage.Pickup && ledger[i].Id!=ledger[i-1].Id &&
                    ledger[i].Destination==destination,"reserve independent dispatch in bay "+(i+1));
            }
            yield return Tap(Key.Escape);
            Require(!ledger.Accept(game,destination,FreightKind.Dispatch) && ledger.Count==ledger.Capacity &&
                ledger.Credits==wallet,"full hold rejects an extra order without a charge");
            Require(!ledger.Act(game,0,FreightAction.Secure,game.FreightPeer) &&
                !ledger.Act(game,0,FreightAction.Deliver,game.FreightPeer) && ledger.Credits==wallet,
                "uncollected cases cannot lock or pay");
            yield return LeaveHelm();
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
            float x=ledger.Capacity==1 ? 0 : (slot-1)*.59f;
            var door=site.TransformPoint(x,1.055f,-.4f);
            yield return Aim(door);
            yield return new WaitForSeconds(.45f);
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
                if(slot==0 && ledger.Capacity>1)
                    Require(!ledger.Act(game,1,FreightAction.PickUp,game.FreightPeer),"cannot carry two cases");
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
            }
        }

        static IEnumerator AtRack(int slot,bool securing)
        {
            var ledger=game.Freight;
            var target=FreightRack.Center(slot);
            yield return Walk(1.737f,-3.8f);
            if(securing && slot==0 && ledger.Capacity>1)
            {
                yield return Aim(FreightRack.Center(1));
                yield return Tap(Key.E);
                Require(ledger.CarriedBy(game.FreightPeer)?.Slot==slot &&
                    ledger[1].Stage==FreightStage.Pickup,"wrong cradle keeps the case in hand");
            }
            yield return Aim(target);
            var ray=new Ray(game.eyes.transform.position,game.eyes.transform.forward);
            Require(game.Rack.Aim(game,ray,out int hit,out var action,out var prompt) && hit==slot &&
                action==(securing?FreightAction.Secure:FreightAction.Release),
                $"cradle aim bay {slot+1}, {prompt}");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.35f);
            if(securing)
            {
                Require(ledger[slot].Stage==FreightStage.Secured && ledger.CarriedBy(game.FreightPeer)==null &&
                    !game.Tools.Carrying && CaseAt(target,.1f),"locked case visible in cradle "+(slot+1));
                if(slot==ledger.Capacity-1)
                {
                    yield return Aim(new Vector3(1.737f,1.03f,-5.1f));
                    Capture("locked");
                }
            }
            else Require(ledger.CarriedBy(game.FreightPeer)?.Slot==slot && game.Tools.Carrying && !CaseAt(target,.1f),
                "release physical cargo from cradle "+(slot+1));
        }

        static IEnumerator Fly(int destination)
        {
            yield return Tap(Key.I);
            game.SetThrottle(.2f);
            Input(default,Key.Space);
            yield return new WaitForSeconds(DriveResponse.StartSeconds+1.5f);
            Input();
            Require(game.Hovering && game.DriveReady && game.Local.Clearance>1,"take off with the hatch sealed");

            // Skip cruise to a visible orbit. The real frame change, J command,
            // alignment, warp, world switch and touchdown all run in Expedition.
            const int height=(int)ProximityFlight.OrbitHeight;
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
            Require(game.InOrbit && game.Route.Clear && game.Route.TargetWorld==destination,"departure orbit");
            yield return Tap(Key.J);
            Time.captureDeltaTime=.1f;
            for(int step=0;step<120 && !game.Route.Active;step++) yield return null;
            Require(game.Route.Active && !game.GearDown,"jump engaged with gear stowed");
            Require(!game.Freight.Act(game,0,FreightAction.Release,game.FreightPeer) &&
                game.Freight[0].Stage==FreightStage.Secured,"cannot release a case in warp");
            for(int step=0;step<650 && game.Route.Active;step++) yield return null;
            Time.captureDeltaTime=Frame;
            Require(!game.Route.Active && game.InOrbit && OceanWorld.World==destination,"arrive in destination orbit");

            // Stage a short final approach to the actual destination, then wait
            // for the terrain and gear before applying downward thrust.
            var job=game.Freight.Focus;
            Require(FreightRoute.Approach(game,out var offset,out float pitch,out var label) &&
                label=="CARGO LZ" && pitch>0 && offset.magnitude is >160000 and <190000,
                $"insertion ahead of landing zone {offset.magnitude:F0} m at {pitch:F1} degrees");
            double east=job.DropEast-FreightRoute.Apron,north=job.DropNorth;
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
            yield return Tap(Key.I);
            yield return LeaveHelm();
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
            yield return Tap(Key.Enter);
            yield return new WaitForSeconds(.5f);
            Require(!game.Paused && !game.AtTitle && AudioListener.volume==0 && game.Model,"silent new session");
            bool sounder=Environment.GetEnvironmentVariable("HELIOPAUSE_SHIP")=="Sounder";
            Require(game.Model.IsSounder==sounder && Sounder.Active==sounder,"requested hull loaded");
            const int destination=1;
            var ledger=game.Freight;
            yield return TakeHelm();
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_FREIGHT_TEST")=="customs")
            {
                CustomsChecks.Approach(game,keys);
                Complete();
                yield break;
            }
            yield return Order(destination);
            Require(FreightRoute.Approach(game,out var from,out _,out string collect) && from.magnitude<50 &&
                collect=="PICKUP","guidance targets the dispatch terminal");
            for(int slot=0;slot<ledger.Capacity;slot++)
            {
                yield return DownRamp();
                yield return AtTerminal(slot,true);
                yield return UpRamp();
                yield return AtRack(slot,true);
            }
            yield return Walk(0,KestrelWalk.Entrance);
            yield return TakeHelm();
            Capture("helm");
            int expected=ledger.Credits;
            yield return Fly(destination);
            Require(ledger.Credits==expected && ledger.Count==ledger.Capacity,
                "arrival alone pays nothing");
            Require(FreightRoute.Approach(game,out var to,out _,out string unload) && to.magnitude<40 &&
                unload=="DEPOT","on-ground guidance targets receiver");
            yield return Walk(0,KestrelWalk.Entrance);
            for(int slot=0;slot<ledger.Capacity;slot++)
            {
                expected+=ledger[slot].Value;
                yield return AtRack(slot,false);
                yield return DownRamp();
                yield return AtTerminal(slot,false);
                if(slot+1<ledger.Capacity) yield return UpRamp();
            }
            Require(!ledger.Loaded && ledger.Count==0 && ledger.Credits==expected &&
                !FreightRoute.Approach(game,out _,out _,out _),"empty hold, no stale guidance, expected balance "+expected);
            Require(Journey.Available && Journey.Credits==expected && Journey.SavedSounder==sounder,
                "journey records the resulting balance and hull");
            yield return Aim(new Vector3(0,.7f,1.5f));
            Capture("arrival");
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
