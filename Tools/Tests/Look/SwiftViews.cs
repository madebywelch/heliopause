using System;
using System.Collections;
using Unity.Collections;
using UnityEditor.Media;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("door-seal")]
        static IEnumerator DoorSeal(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            var door=game.steps.HatchBounds;
            IEnumerator AtDoor()
            {
                SitMinute(Expedition.Station.Walking);
                Stand(new Vector3(door.min.x-1.15f,.05f,door.center.z),90,0);
                game.Feet.Reset();
                yield return Frames(55);
                Look(door.center);
                yield return Frames(12);
            }
            IEnumerator PanelView(string label)
            {
                SitMinute(Expedition.Station.Helm);
                yield return AirPage(label+"-panel");
            }
            var damage=game.damage;
            foreach(string state in new[]{"whole","bent","torn"})
            {
                damage.Service();
                if(state=="bent") damage.RackHatch();
                if(state=="torn")
                {
                    damage.Contact(new Vector3(2,.55f,0),Vector3.left,40,0);
                }
                yield return PanelView(state+"-before");
                yield return AtDoor();
                Debug.Log($"LOOK {state}: {game.Prompt} / {game.Message}");
                Save(state+"-before-door");
            }
        }

        [LookView("door-touch")]
        static IEnumerator DoorTouch(Vector3 spot,Vector3 light)
        {
            Stand(new Vector3(.25f,.05f,.1f),0,0);
            game.Feet.Reset();
            Helmet(false);
            yield return Frames(50);
            var rig=game.Model.Rig;
            var panel=rig.Plan.Door("Door helm").panels[0];
            var glass=rig.Root.TransformPoint(panel.position+panel.normal*TouchPlate.Proud);
            var eye=glass+new Vector3(-.12f,.19f,-.36f);
            var target=glass+Vector3.right*.055f;
            game.enabled=false;
            Time.timeScale=0;
            TouchPlate.Press(new Ray(eye,glass-eye));
            TouchPlate.Tick(.08f);
            yield return Still("door-touch",eye,target,Vector3.up,38);
            Time.timeScale=1;
            game.enabled=true;
        }

        // The switch of the helm door from the porch: shut, open, and shut before a helm without air.
        [LookView("door-switch")]
        static IEnumerator DoorSwitch(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            var door=game.Bay.Door;
            var glass=new Vector3(.58f,1.2f,1.1f);
            Stand(new Vector3(.25f,.05f,.1f),0,0);
            game.Feet.Reset();
            yield return Frames(50);
            foreach(string state in new[]{"shut","open","no-air"})
            {
                if(door.Open!=(state=="open")) door.Toggle();
                for(int i=0;i<300 && door.Aperture!=(state=="open"?1:0);i++) yield return Frames(1);
                if(door.Aperture!=(state=="open"?1:0)) throw new InvalidOperationException("Helm door stuck before "+state);
                if(state=="no-air")
                {
                    var air=game.Atmosphere.Capture();
                    (air.CabinPressure,air.CabinOxygen)=(0,0);
                    if(!game.Atmosphere.Restore(air)) throw new InvalidOperationException("Helm air not emptied");
                }
                Look(glass);
                yield return Frames(state=="no-air"?4:30);
                Debug.Log($"LOOK door-switch {state}: helm {game.Atmosphere.Pressure(ShipAir.Room.Cabin):F1} kPa, prompt {game.Prompt}");
                Save("door-switch-"+state);
            }
        }

        // HELIOPAUSE_SHIP=Swift HELIOPAUSE_LOOK_VIEWS=swift-dive bash Tools/Tests/Look/render.sh . "$OUT"
        static IEnumerator SwiftDive()
        {
            var f=game.Local;
            float Depth() => f.WaveHeight-f.Position.y;
            float AboveBed()
            {
                var p=f.Position;
                if(!OceanWorld.TryFloor(p.x,p.z,out float bed)) bed=OceanWorld.ChartHeight(p.x,p.z);
                return p.y-bed;
            }
            void Check(bool ok,string rule)
            {
                string line=$"Swift {rule}, position {f.Position:F2}, depth {Depth():F2}, vertical {f.Velocity.y:F2}";
                if(!ok) throw new InvalidOperationException(line);
                Debug.Log("LOOK "+line);
            }
            Check(game.Hull==ShipType.Swift && OceanWorld.World==0,"on Vesper");
            // Pick a shelf wide enough for the drift during the dive.
            double east=55680,north=49850;
            bool Shelf()
            {
                for(int x=-12;x<=12;x+=6)
                    for(int z=-12;z<=12;z+=6)
                        if(OceanWorld.ChartHeight(east+x,north+z) is < -13 or > -7) return false;
                return true;
            }
            for(int i=0;i<10000 && !Shelf();i++)
            {
                east=53180+50*(i%100);
                north=47350+50*(i/100);
            }
            Check(Shelf(),"found a shelf");
            Helmet(false);
            Call(game,"SetStation",Expedition.Station.Helm);
            f.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,.3f,Vector3.down*.3f);
            game.StopTurn(Quaternion.identity);
            game.weather.Simulate(game,1f/60);
            if(!game.Exterior) yield return Tap(Key.V);
            yield return Frames(180);
            Check(game.Afloat && Mathf.Abs(Depth())<.8f,"floats without C");
            yield return Still("swift-dive-1-afloat",new(8,3,8),Vector3.up*.6f,Vector3.up,48);
            Press(Key.C);
            yield return Frames(60);
            Check(Depth() is >1 and <4 && f.Velocity.y is < -1 and > -2,"sinks slowly");
            yield return Still("swift-dive-2-down",new(7,-.6f,7),Vector3.up*.7f,Vector3.up,52);

            float held=f.Position.y;
            Press(Key.C,Key.H);
            yield return Frames(1);
            Press();
            float error=Mathf.Abs(f.Position.y-held),clearance=AboveBed();
            float current=OceanCurrent.Sample(OceanWorld.World,f.Latitude,f.Longitude,game.weather.Airflow.SeaTime).magnitude;
            for(int i=0;i<120;i++)
            {
                yield return Frames(1);
                error=Mathf.Max(error,Mathf.Abs(f.Position.y-held));
                clearance=Mathf.Min(clearance,AboveBed());
            }
            Check(current>0 && clearance>3 && error<=.5f,
                $"holds {held:F2} m in {current:F2} m/s current, minimum clearance {clearance:F2} m, peak error {error:F3} m");
            yield return Tap(Key.H);
            yield return Frames(28);
            Check(f.Position.y>held+.5f,"rises after second H");

            Press(Key.C);
            yield return Frames(30);
            Check(f.Velocity.y<-.05f,"resumes descent");
            for(int i=0;i<420 && f.Velocity.y<-.05f;i++) yield return Frames(1);
            yield return Frames(20);
            Check(Depth()>4 && AboveBed() is >=0 and <3 && Mathf.Abs(f.Velocity.y)<.2f,"stops at the bed");
            Check(game.CabinOxygen>90 && !game.OnSuit,"closed cabin stays dry");
            yield return Still("swift-dive-3-bottom",new(-8,3,7),Vector3.up*.4f,Vector3.up,50);
            Check(game.Exterior && Shader.GetGlobalVector("_DiveOptics").w>0 && Shader.GetGlobalFloat("_DiveFloor")>0,
                "submerged exterior draws the surface and bed");
            var saved=game.CaptureFlight();
            f.Moor(game,saved.Depth,saved.List,saved.Rolling);
            Check(saved.Valid && Mathf.Abs(Depth()-saved.Depth)<.01f && f.Diving,"restores depth");
            Call(game,"RequestHatch",true);
            yield return Frames(60);
            var room=ShipAir.Room.Engineering;
            Check(game.Atmosphere.Exposed(room) && game.Atmosphere.Oxygen(room)<75,"open hatch admits water");
            Call(game,"RequestHatch",false);
            yield return Frames(45);
            game.damage.RackHatch();
            yield return Frames(10);
            Check(game.damage.LeakCount>0 && game.Atmosphere.Leaking(game.Hull.Air.At(game.damage.Leaks[0].Point)),
                "broken seal keeps leaking");
            Press();
            yield return Frames(30);
            Check(f.Velocity.y is >1 and <2,"rises on release");
            for(int i=0;i<480 && Depth()>.3f;i++) yield return Frames(1);
            yield return Frames(90);
            Check(game.Afloat && Mathf.Abs(Depth())<.8f,"rides waves again");
            yield return Still("swift-dive-4-up",new(-7,2,-9),Vector3.up*.65f,Vector3.up,48);
        }

        // HELIOPAUSE_SHIP=Swift HELIOPAUSE_LOOK_VIEWS=swift-air
        static IEnumerator SwiftAir()
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Swift required");
            Rub(Vector2.zero,false);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Frames(60);
            var camera=game.eyes;
            var face=game.avionics.transform.Find("MFD 1");
            var eye=camera.transform.localPosition;
            var look=camera.transform.localRotation;
            float fov=camera.fieldOfView, limit=game.Limiter;

            IEnumerator Select()
            {
                var screen=game.avionics.LifeSupport?game.avionics.MapMount:face;
                Vector2 tab=camera.WorldToScreenPoint(screen.TransformPoint(-.174f,.123f,0));
                for(int i=0;i<90;i++)
                {
                    Press(Key.LeftAlt);
                    var delta=tab-game.pointer.Cursor;
                    if(i>8 && delta.magnitude<2) break;
                    Rub(i<3?Vector2.zero:delta*.13f,false);
                    yield return Frames(1);
                }
                Expect(game.pointer.Free && game.pointer.Hot,"Swift sees the page tab under Option");
                Rub(Vector2.zero,false,0,true);
                yield return Frames(1);
                Rub(Vector2.zero,false);
                Press();
                yield return Frames(8);
            }

            yield return Select();
            Expect(game.avionics.LifeSupport && game.pointer.Free,"the pilot can let go of Option");
            // The air table must not pass clicks to the chart beneath it.
            var origin=camera.transform.position;
            var ray=game.avionics.MapMount.TransformPoint(-.121f,.081f,0)-origin;
            Expect(game.avionics.PointAt(origin,ray.normalized,true,true)==null && game.Limiter==limit,
                "Swift air table shields the chart");
            Rub(Vector2.zero,false,game.Settings.wheelInverted?2:-2);
            yield return Frames(1);
            Rub(Vector2.zero,false);
            Expect(game.Limiter==limit,"scrolling over the air table leaves the speed limit alone");
            game.systems.Toggle("Basin tap");
            yield return Frames(45);
            var water=game.systems.Water;
            Expect(water.Valid && water.Grey>0 && water.Black==0,"Swift sink draws from fresh into grey");
            Save("swift-air-sink");
            game.systems.Toggle("Basin tap");
            Expect(game.systems.IsOn("Heater"),"a new journey starts with the heater on");
            game.systems.Toggle("Heater");
            // Ten minutes on Rime.
            game.Atmosphere.FollowHeat(new ShipAir.Temperatures { Cabin=4.8f,Engineering=4.1f,Cargo=3.3f,Wet=-4.6f });
            yield return Frames(45);
            game.systems.Toggle("Heater");
            yield return Select();
            Expect(!game.avionics.LifeSupport && !game.pointer.MapFocused && camera.transform.localPosition==eye &&
                Quaternion.Angle(camera.transform.localRotation,look)<.1f && Mathf.Abs(camera.fieldOfView-fov)<.1f,
                "Flight returns to the same seated view");
            yield return Select();
            yield return Tap(Key.Escape);
            Expect(!game.Paused && !game.pointer.MapFocused && game.Seat==Expedition.Station.Helm &&
                game.Limiter==limit && !game.EngineOn && game.avionics.LifeSupport,"Esc leaves AIR on the chart");
            Call(game,"SetStation",Expedition.Station.Walking);
            yield return Frames(30);
            Call(game,"SetStation",Expedition.Station.Helm);
            yield return Frames(30);
            var saved=JsonUtility.FromJson<FlightRecord>(JsonUtility.ToJson(game.CaptureFlight()));
            Expect(saved.Pages.Air && game.avionics.LifeSupport,"AIR survives leaving the helm and saving");
            yield return Select();
            Expect(!game.avionics.LifeSupport,"one touch returns from AIR at the helm");
            game.avionics.RestorePages(saved.Pages);
            game.HelmAction("Engine");
            yield return Frames(150);
            var site=LandingSite.Current;
            game.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+120,game.Rotation*Vector3.forward*20);
            game.StopTurn(site.Pose);
            yield return Frames(40);
            Expect(game.Hovering && game.avionics.LifeSupport && !game.pointer.MapFocused,"AIR stays up in flight");
            Save("swift-air-flight");
        }

        // HELIOPAUSE_SHIP=Swift HELIOPAUSE_LOOK_VIEWS=swift-roof-drop
        static IEnumerator SwiftRoofDrop()
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Swift required");
            var window=game.Skylight;
            var feet=game.Feet;
            var body=game.transform;
            var eye=game.eyes.transform;
            var motor=game.GetComponent<CharacterController>();
            var middle=window.Middle;
            void Check(bool ok,string message)
            {
                if(!ok) throw new InvalidOperationException($"{message} at {body.position:F3}, eyes {eye.position:F3}, prompt {game.Prompt}");
                Debug.Log($"LOOK Swift roof {message} at {body.position:F3}");
            }
            void PlaceAt(Vector3 at,float yaw=0,float pitch=0)
            {
                Board(at,yaw,pitch);
                feet.Reset();
            }
            game.enabled=true;
            window.Settle(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            PlaceAt(window.Below);
            yield return Frames(24);
            Look(middle);
            yield return Frames(8);
            Check(game.Prompt.Contains("Open roof window"),"aim at the centre from beside the bunk");
            Save("swift-roof-pane");
            yield return Tap(Key.E);
            yield return Frames(110);
            Check(window.Aperture==1,"opened from below");
            Look(middle);
            yield return Frames(5);
            var block=new GameObject("Blocked exit").AddComponent<BoxCollider>();
            block.transform.position=window.Above+Vector3.up;
            Physics.SyncTransforms();
            yield return Tap(Key.E);
            Check(!feet.AtWindow && game.Message=="No room on the roof","blocked exit leaves boots on the floor");
            block.enabled=false;
            UnityEngine.Object.Destroy(block.gameObject);
            int slot=game.Pack.GripIndex;
            if(slot<0) game.Pack.Store.Slots[slot=6]=ItemStack.Of(Inventory.Tool.Grip);
            if(!game.Pack.Holding(slot)) yield return Tap(Key.Digit1+slot);
            yield return Frames(30);
            Check(game.Pack.Holding(slot) && game.Tools.Current==Inventory.Tool.Grip,"multi-tool in hand");
            Look(middle);
            yield return Frames(10);
            Squeeze(MouseButton.Left);
            InputSystem.Update();
            yield return Frames(5);
            Squeeze(null);
            InputSystem.Update();
            yield return Frames(5);
            Check(window.Open && !feet.AtWindow,"tool click through the centre leaves the window open");
            game.Pack.Stow();
            window.Settle(false);
            PlaceAt(middle+.18f*Vector3.up,0,84);
            yield return Frames(24);
            Check(game.Outside && feet.Grounded && game.Prompt.Contains("Open roof window"),"closed pane supports the pilot");
            yield return Tap(Key.E);
            yield return Frames(90);
            Check(window.Aperture==1 && !game.Outside && feet.Grounded && body.position.y<1,"opening underfoot drops the pilot onto the bunk");
            Save("swift-roof-bunk");
            yield return Tap(Key.E);
            Check(feet.AtWindow,"the bunk is within reach of the frame");
            Press(Key.S);
            yield return Frames(55);
            Press();
            yield return Frames(12);
            Check(!feet.AtWindow && feet.Grounded && body.position.y<.1f,"step down from bunk");
            IEnumerator Climb(bool up,Gamepad pad=null)
            {
                void Send(GamepadState state)
                {
                    InputSystem.QueueStateEvent(pad,state);
                    InputSystem.Update();
                }
                void Move(int way)
                {
                    if(pad!=null) Send(new GamepadState { leftStick=Vector2.up*way });
                    else if(way==0) Press();
                    else Press(way>0 ? Key.W : Key.S);
                }
                Look(middle);
                yield return Frames(3);
                Look(middle);
                yield return Frames(3);
                Check(game.Prompt.Contains(up ? "Climb out" : "Climb in"),$"climb offered, gaze {eye.forward:F3}");
                if(pad==null) yield return Tap(Key.E);
                else
                {
                    Send(new GamepadState().WithButton(GamepadButton.West));
                    yield return Frames(2);
                    Send(default);
                    yield return Frames(3);
                }
                Check(feet.AtWindow,"take hold");
                int way=up ? 1 : -1;
                float high=0,shift=0,spin=0;
                var paused=Vector3.zero;
                for(int i=0;i<150 && feet.AtWindow;i++)
                {
                    var from=body.position;
                    var start=eye.position;
                    var turn=eye.rotation;
                    if(i==35) { paused=from; Move(0); }
                    else if(i==42) Move(-way);
                    else if(i==0 || i==48) Move(way);
                    if(i==42) Check((from-paused).magnitude<.001f,"pause on the frame");
                    if(i==48) Check((from-paused).magnitude>.15f,"reverse on the frame");
                    yield return Frames(1);
                    high=Mathf.Max(high,Vector3.Distance(from,body.position));
                    shift=Mathf.Max(shift,Vector3.Distance(start,eye.position));
                    spin=Mathf.Max(spin,Quaternion.Angle(turn,eye.rotation));
                    if(!motor.enabled || !eye.IsChildOf(body) || game.ChangingSeat || Physics.CheckCapsule(
                        body.position+body.up*(motor.radius+.01f),body.position+body.up*(motor.height-motor.radius+.01f),
                        motor.radius-motor.skinWidth-.001f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        throw new InvalidOperationException($"Window clearance at {body.position:F3}");
                    if(i==35)
                    {
                        Check(game.Prompt==(up ? "W   Climb up" : "S   Climb down"),"direction from the entry side");
                        if(pad!=null) Check(game.Hands.Prompt(game.Prompt)[0]==Heliopause.Hands.Sign(Btn.LS),"left stick shown");
                        Save((up ? "swift-roof-up" : "swift-roof-down")+(pad==null ? "" : "-pad"));
                    }
                }
                Move(0);
                var last=eye.rotation;
                yield return Frames(16);
                Check(Quaternion.Angle(last,eye.rotation)<4,"no forced turn at the edge");
                Check(high<.09f && shift<.16f && spin<5,$"continuous climb feet={high:F3} eyes={shift:F3} angle={spin:F2}");
                Check(!feet.AtWindow && feet.Grounded && game.Outside==up,up ? "standing on roof" : "standing in cabin");
            }
            yield return Climb(true);
            yield return Climb(false);
            var controller=InputSystem.AddDevice<Gamepad>();
            try
            {
                yield return Climb(true,controller);
                yield return Climb(false,controller);
                // Return to keyboard before unplugging, or the game pauses.
                yield return Tap(Key.LeftShift);
            }
            finally { InputSystem.RemoveDevice(controller); }
            Check(!window.Occupied(body.position,motor.height,motor.radius),"floor clear of moving pane");
            PlaceAt(window.Above,-90,56);
            yield return Frames(15);
            Check(feet.Grounded && game.Outside,"rim stays solid");
            var record=Journey.Portrait(game);
            record.Port=new Mooring { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius, North=game.SurfaceAngle*OceanWorld.Radius, Deck=game.Local.Position.y, Pose=game.Rotation };
            var copy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(record));
            Check(copy.Valid() && copy.Now.Present,"synthetic flight record");
            window.Settle(false);
            game.RestoreJourney(copy,copy.Now);
            yield return Frames(12);
            Check(window.Aperture==1 && game.Outside && feet.Grounded,"open roof after Continue");
            Face(-90,56);
            Press(Key.W);
            yield return Frames(17);
            Press();
            yield return Frames(50);
            Check(feet.Grounded && !game.Outside && body.position.y<1,"walk through the open pane");
            Check(window.Occupied(body.position,motor.height,motor.radius),"pilot blocks pane on bunk");
            yield return Tap(Key.E);
            Press(Key.W);
            yield return Frames(16);
            Press();
            Check(feet.AtWindow && body.position.y>1.2f,"held above bunk");
            yield return Tap(Key.E);
            yield return Frames(36);
            Check(!feet.AtWindow && feet.Grounded && body.position.y<1,"release drops back on bunk");
        }

        // The sky in the top of her windshield from outside, at several strengths from the same spot, none of it from the seat.
        [LookView("windshield-sky")]
        static IEnumerator WindshieldSky(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Swift required");
            var ship=game.Model.transform;
            var panes=new System.Collections.Generic.HashSet<Material>();
            foreach(var part in ship.GetComponentsInChildren<MeshRenderer>(true))
                if(part.sharedMaterial && part.sharedMaterial.shader.name=="Heliopause/Pressure glass") panes.Add(part.sharedMaterial);
            if(panes.Count==0) throw new InvalidOperationException("No pane found");
            float shipped=0;
            foreach(var pane in panes) shipped=Mathf.Max(shipped,pane.GetFloat("_Crown"));
            Debug.Log($"LOOK windshield {panes.Count} panes, shipped at {shipped}");
            // Ships of friends draw the same glass with a variant of their own.
            foreach(var pane in panes)
            {
                var crowd=new Material(pane);
                crowd.EnableKeyword("_HULL_CROWD");
                UnityEditor.ShaderUtil.CompilePass(crowd,0,true);
                Expect(!UnityEditor.ShaderUtil.ShaderHasError(crowd.shader),"the glass compiles for friends' ships");
                UnityEngine.Object.Destroy(crowd);
                break;
            }
            void Set(float crown) { foreach(var pane in panes) pane.SetFloat("_Crown",crown); }
            Vector3 At(float x,float y,float z) => ship.TransformPoint(new(x,y-1,z));
            foreach(var (side,x,z) in new[]{("bow-port",-3.9f,6.2f),("bow",0,7.5f)})
                foreach(float crown in new[]{0,.35f,.5f,.7f})
                {
                    Set(crown);
                    yield return Photograph($"windshield-{side}-{100*crown:0}",At(x,1.72f,z),At(0,1.35f,.35f*z),68,true);
                }
            Set(shipped);
            yield return Photograph("windshield-leg",At(-3.9f,1.72f,-6.6f),At(0,1.35f,-2.31f),68,true);
            SitMinute(Expedition.Station.Helm);
            yield return Frames(60);
            var eye=game.eyes.transform.position;
            foreach(float crown in new[]{0,shipped})
            {
                Set(crown);
                yield return Photograph($"windshield-seat-{100*crown:0}",eye,eye+ship.TransformDirection(new(0,.35f,1)),75);
            }
            Set(shipped);
        }

        // The Swift that landed on the site, from the cameras of her drawing. Eyes and targets are metres in the
        // drawing's frame, with Y counted from level ground. "swift" takes them all.
        static IEnumerator Van()
        {
            if(Only=="swift-dive") { yield return SwiftDive(); yield break; }
            if(Only=="swift-roof-drop") { yield return SwiftRoofDrop(); yield break; }
            if(Only=="swift-air")
            {
                yield return SwiftAir();
                yield break;
            }
            if(Only=="swift-visor")
            {
                var mirror=game.GetComponent<HelmetMirror>();
                if(game.Hull!=ShipType.Swift || !mirror || !mirror.Ready)
                    throw new InvalidOperationException("Swift with helmet reflections required");
                var door=game.Bay.CargoDoor;
                Face(180,5);
                foreach(bool open in new[]{false,true,false})
                {
                    if(door.Open!=open) door.Toggle();
                    yield return Frames(35);
                    int before=mirror.Drawn;
                    yield return Frames(80);
                    int faces=mirror.Drawn-before;
                    Debug.Log($"LOOK Swift cabin door {door.Aperture}, {faces} helmet faces");
                    Expect(door.Aperture==(open?1:0) && (open ? faces>0 : faces==0),
                        "the spare visor draws only while visible at the edge of the cabin doorway");
                }
                yield break;
            }
            bool all=Only=="swift";
            bool Asked(string label) => all || Wanted(label);
            var rig=game.Model.Rig.Works;
            var ship=game.Model.transform;
            string state="parked";
            Vector3 At(float x,float y,float z) => ship.TransformPoint(new(x,y-1,z));
            IEnumerator Look(string label,Vector3 eye,Vector3 target,float fov,Action pose=null)
            {
                if(!Asked(label)) yield break;
                yield return Frames(4);
                game.enabled=false;
                if(state!="") rig.Set(state);
                pose?.Invoke();
                rig.Pose();
                yield return Photograph(label,eye,target,fov,true);
                long corners=0;
                int batches=0;
                foreach(var part in ship.GetComponentsInChildren<MeshRenderer>())
                    if(part.enabled && !part.forceRenderingOff && part.TryGetComponent<MeshFilter>(out var shape) && shape.sharedMesh)
                    {
                        for(int i=0;i<shape.sharedMesh.subMeshCount;i++) corners+=shape.sharedMesh.GetIndexCount(i);
                        batches+=shape.sharedMesh.subMeshCount;
                    }
                Debug.Log($"LOOK cost {label}: {corners/3} triangles in {batches} batches");
                game.enabled=true;
            }
            void Open() => rig["door"]=1;
            if(Only=="swift-ramp-rain")
            {
                if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Swift required");
                const string flag="HELIOPAUSE_VARIED_LANDINGS";
                string previous=Environment.GetEnvironmentVariable(flag);
                uint seed=unchecked((uint)Guid.NewGuid().GetHashCode());
                try
                {
                    Environment.SetEnvironmentVariable(flag,"1");
                    game.SelectTerrain(LandingSite.PreviewTerrain);
                    Call(game,"MoveSite",seed);
                }
                finally { Environment.SetEnvironmentVariable(flag,previous); }
                game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                if(!game.weather.DebugPanel.Set(game,WeatherPreset.Rain))
                    throw new InvalidOperationException("Rain unavailable");
                game.steps.Deploy();
                yield return Frames(240);
                if(!game.HatchRequested) Call(game,"ToggleHatch",false);
                yield return Frames(90);
                Debug.Log($"LOOK ramp seed {seed} at {LandingSite.Current.East},{LandingSite.Current.North} rain {game.weather.LocalAir.Rain} sun {game.weather.daylight.intensity} hatch {game.HatchAperture}");
                // Keep one shower and the open threshold in frame on both sides.
                game.enabled=false;
                rig.Set("parked");
                Open();
                rig.Pose();
                yield return Photograph("swift-ramp-rain-out",At(.92f,2.56f,-.38f),At(4.8f,1.24f,-.55f),68,true);
                yield return Photograph("swift-ramp-rain-in",At(4.35f,1.72f,1.15f),At(1.54f,1.76f,-.42f),62,true);
                yield break;
            }
            Place(new Vector3(-10.5f,0,3),200);
            yield return Frames(90);
            foreach(var skin in ship.GetComponentsInChildren<Renderer>())
                if(skin.enabled && skin.sharedMaterial && skin.sharedMaterial.shader.name.Contains("Error")) { Debug.Log("LOOK swift bad shader on "+skin.name); failed=true; }
            if(Only=="swift-worklights")
            {
                if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Swift required");
                var chosen=FlightSettings.Parse(game.Settings.Write());
                chosen.Choose("Low");
                chosen.Revision++;
                game.Settings=chosen;
                PictureOptions.Forced=true;
                BinarySystem.Reset(BinarySystem.Time+SolarSystem.Period*.35);
                yield return Frames(90);
                var response=game.eyes.GetComponent<CameraResponse>();
                // Stop taking readings, drain the last readback and hold the film exposure.
                Set(response,"nextSample",double.MaxValue);
                response.Release();
                yield return Frames(8);
                Set(response,"target",Part<float>(response,"baseline")+.35f);
                foreach(string mode in new[]{"dim","full"})
                {
                    string circuit=mode=="dim" ? "Night" : "Cabin";
                    for(int i=0;i<3 && !game.systems.IsOn(circuit);i++) game.systems.Toggle(TouchBoard.Room);
                    if(!game.systems.IsOn(circuit)) throw new InvalidOperationException("No "+mode+" light");
                    yield return Frames(100);
                    game.enabled=false;
                    rig.Set("parked");
                    rig.Pose();
                    yield return Photograph("swift-door-"+mode,At(.38f,2.55f,-.33f),At(1.26f,2.23f,.94f),63,true);
                    yield return Photograph("swift-printer-"+mode,At(.34f,2.55f,-.42f),At(-1.25f,2.05f,.52f),61,true);
                    yield return Photograph("swift-bed-"+mode,At(.14f,2.56f,-3.35f),At(-1.1f,2.04f,-2.12f),72,true);
                    yield return Photograph("swift-helm-"+mode,At(-.28f,2.6f,1.32f),At(-.74f,1.92f,2.88f),68,true);
                    Debug.Log($"LOOK Swift {mode} sun {game.weather.daylight.intensity} EV {response.ExposureEV}");
                }
                yield break;
            }
            if(Only=="swift-approach")
            {
                if(game.Model.Works is not SwiftModel swift) throw new InvalidOperationException("Swift required");
                game.enabled=false;
                rig.Set("parked");
                rig.Pose();
                Helmet(true);
                game.GetComponent<Instruments>().enabled=false;
                game.eyes.fieldOfView=66;
                Time.captureDeltaTime=1f/30;
                // Walk in from the starboard bow and turn to face the side door.
                // Slow down near the hull so each change can be checked frame by frame.
                void Approach(float distance)
                {
                    float bend=Mathf.SmoothStep(0,1,(distance-2)/12);
                    var direction=Quaternion.AngleAxis(48*bend,ship.up)*ship.right;
                    var eye=At(1.75f,1.72f,0)+direction*distance;
                    var aim=At(1.75f*(1-bend),1.72f-.28f*bend,0);
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye,ship.up));
                }
                Approach(60);
                yield return Frames(45);
                using var film=new MediaEncoder(System.IO.Path.Combine(Folder,"swift-approach.mp4"),
                    new VideoTrackAttributes { width=1920,height=1080,frameRate=new MediaRational(30),includeAlpha=false },
                    new AudioTrackAttributes { sampleRate=new MediaRational(AudioSettings.outputSampleRate),channelCount=2 });
                var image=new Texture2D(1920,1080,TextureFormat.RGBA32,false);
                var copy=RenderTexture.GetTemporary(1920,1080,0,RenderTextureFormat.ARGB32);
                float volume=AudioListener.volume;
                if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio renderer");
                AudioListener.volume=game.Settings.volume;
                try
                {
                    for(int frame=0;frame<=390;frame++)
                    {
                        float t=Mathf.Clamp01((frame-6)/372f);
                        float distance=2+58*(1-t)*(1-.72f*t);
                        Approach(distance);
                        yield return Frames(1);
                        int samples=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var buffer=new NativeArray<float>(2*samples,Allocator.Temp);
                        if(!AudioRenderer.Render(buffer) || !film.AddSamples(buffer)) throw new InvalidOperationException("Missing soundtrack");
                        var prior=RenderTexture.active;
                        if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(GameViewTarget(),copy,new Vector2(1,-1),Vector2.up);
                        else Graphics.Blit(GameViewTarget(),copy);
                        RenderTexture.active=copy;
                        image.ReadPixels(new Rect(0,0,1920,1080),0,0);
                        RenderTexture.active=prior;
                        if(!film.AddFrame(image)) throw new InvalidOperationException("Missing video frame");
                        int mask=0;
                        foreach(var part in swift.All)
                            if(part.Skin && part.Skin.enabled && !part.Skin.forceRenderingOff) mask|=1<<part.Level;
                        Debug.Log($"LOOK approach {frame} door {distance:F2} m whole {swift.Detail.Whole} levels {mask}");
                    }
                }
                finally
                {
                    AudioRenderer.Stop();
                    AudioListener.volume=volume;
                    RenderTexture.ReleaseTemporary(copy);
                    UnityEngine.Object.Destroy(image);
                }
                yield break;
            }
            // By day, from all sides.
            yield return Look("swift-day",At(10.1f,1.75f,11.3f),At(.3f,1.7f,-.05f),25,Open);
            yield return Look("swift-windows",At(-5.8f,1.75f,5.1f),At(-1.72f,2.35f,.7f),29);
            yield return Look("swift-day-port",At(-6.2f,1.75f,6.2f),At(-.3f,1.7f,-.05f),44);
            yield return Look("swift-day-stern",At(9.3f,2.35f,-11.6f),At(.15f,1.72f,-.25f),25,Open);
            yield return Look("swift-bell",At(0,1.72f,-6.75f),At(0,2.02f,-4.65f),52);
            yield return Look("swift-close",At(4.6f,1.72f,3.9f),At(1.75f,1.5f,1.35f),37,Open);
            yield return Look("swift-leg",At(4.4f,1.0f,5.6f),At(1.4f,.5f,3.5f),36);
            yield return Look("swift-belly",At(4.2f,.35f,3.4f),At(-.2f,.7f,-.4f),60);
            yield return Look("swift-top",At(6.5f,7.5f,7.5f),At(0,1.8f,0),36);
            // Once round her, three metres from the skin, door open. "swift-round" by day, "swift-round-dusk" with lamps.
            // "swift-round-10m" steps back to ten metres with a longer lens.
            IEnumerator Round(string label,float back=0,float lens=68)
            {
                if(!Asked(label)) yield break;
                var stands=new (string side,float x,float z)[]
                {
                    ("bow",0,7.5f),("bow-starboard",3.9f,6.2f),("starboard",5.2f,0),("stern-starboard",3.9f,-6.6f),
                    ("stern",0,-8),("stern-port",-3.9f,-6.6f),("port",-5.2f,0),("bow-port",-3.9f,6.2f)
                };
                foreach(var (side,x,z) in stands)
                {
                    yield return Frames(4);
                    game.enabled=false;
                    rig.Set(state);
                    Open();
                    rig.Pose();
                    var eye=new Vector2(x,z)+new Vector2(x,z).normalized*back;
                    yield return Photograph($"{label}-{side}",At(eye.x,1.72f,eye.y),At(0,1.35f,.35f*z),lens,true);
                }
            }
            yield return Round("swift-round");
            yield return Round("swift-round-10m",7,38);
            // Shape review
            foreach(float away in new[]{30f,80})
            {
                float lens=Mathf.Clamp(600/away,8,20);
                yield return Look($"swift-shape-side-{away:0}",At(away,1.75f,0),At(0,1.7f,0),lens);
                yield return Look($"swift-shape-aft-{away:0}",At(.62f*away,1.75f,-.78f*away),At(0,1.7f,0),lens);
                yield return Look($"swift-shape-fore-{away:0}",At(-.62f*away,1.75f,.78f*away),At(0,1.7f,0),lens);
            }
            yield return Look("swift-shape-walk",At(20,1.75f,-22),At(0,1.7f,0),60);
            yield return Look("swift-shape-side-near",At(9,1.75f,0),At(0,1.7f,0),60);
            yield return Look("swift-shape-under",At(5.5f,.5f,-6),At(0,.8f,0),55);
            yield return Look("swift-bay",At(4.6f,5.2f,-7.6f),At(0,2.25f,-3.9f),38);
            state="flight";
            yield return Look("swift-flight",At(7.6f,.35f,9.8f),At(.1f,1.55f,.05f),40);
            yield return Look("swift-flight-belly",At(3.4f,.15f,2.2f),At(.1f,.7f,1.6f),70);
            yield return Look("swift-bay-burn",At(6.2f,2.8f,-7.2f),At(0,2,-4.65f),40,()=>
            {
                // Swift hands thrust from the pods to the bell at speed. Pose only the exhaust.
                var velocity=game.Local.Velocity;
                var translation=game.Translation;
                var output=game.Output;
                var spool=game.EngineSpool;
                var running=game.EngineOn;
                Set(game.Local,"Velocity",game.Rotation*Vector3.forward*260);
                Set(game,"Translation",Vector3.forward);
                Set(game,"EngineOn",true);
                Set(game,"EngineSpool",1f);
                Set(game,"Output",1f);
                for(int i=0;i<30;i++) game.weather.exhaust.Simulate(game,1,Vector3.zero,.05f);
                Set(game.Local,"Velocity",velocity);
                Set(game,"Translation",translation);
                Set(game,"EngineOn",running);
                Set(game,"EngineSpool",spool);
                Set(game,"Output",output);
            });
            state="parked";
            // Inside.
            yield return Look("swift-porch",At(1.5f,2.56f,-.36f),At(-1.15f,1.88f,.34f),70,Open);
            yield return Look("swift-porch-back",At(-.75f,2.56f,.85f),At(1.5f,1.8f,-.6f),72,Open);
            yield return Look("swift-helm",At(.1f,2.74f,1.24f),At(-.34f,1.55f,3.3f),71.7f);
            yield return Look("swift-pilot",At(-.74f,2.32f,2.16f),At(-.60f,1.77f,3.16f),75);
            yield return Look("swift-suits",At(-.17f,2.29f,-3.22f),At(-1.12f,2.12f,-1.52f),63);
            yield return Look("swift-cabin",At(.1f,2.56f,-1.3f),At(-1.0f,1.7f,-3.3f),72);
            yield return Look("swift-pillow",At(-1.17f,2.10f,-2.08f),At(-.78f,2.34f,-3.78f),66);
            yield return Look("swift-cabin-fore",At(.2f,2.56f,-3.6f),At(-.7f,1.8f,-1.4f),72);
            yield return Look("swift-bunk-door",At(-.1f,2.56f,-2.95f),At(-.35f,2.05f,-1.2f),66);
            yield return Look("swift-bunk-door-porch",At(.35f,2.5f,.75f),At(-.1f,2.0f,-1.2f),60);
            yield return Look("swift-drill-bay",At(-.62f,2.6f,-3.02f),At(1.05f,1.42f,-3.26f),68);
            yield return Look("swift-washroom",At(.6f,2.56f,-1.24f),At(1.22f,1.72f,-2.1f),73.7f);
            yield return Look("swift-drawers",At(.35f,2.3f,.9f),At(-1.3f,1.5f,-.1f),60,()=>{ rig["drawer 2 3"]=1; rig["drawer 1 2"]=.6f; rig["drawer 3 1"]=.8f; });
            yield return Look("swift-bunk-light",At(.11f,2.32f,-3.63f),At(-.65f,1.51f,-3.20f),39,()=>rig["bunk drawer 1"]=1);
            yield return Look("swift-bunk-step",At(.25f,2.5f,-3.6f),At(-1.0f,1.5f,-2.1f),66,()=>{ rig["bunk step"]=1; rig["bunk drawer 1"]=1; });
            yield return Look("swift-roof-window",At(.2f,2.4f,-3.4f),At(-.7f,3.3f,-2.5f),70,()=>rig["roof window"]=1);
            // Where one level hands over to the next, and from far away.
            foreach(float away in new[]{8f,15,30,80,200}) yield return Look($"swift-{away:0}m",At(.67f*away,1.75f+.02f*away,.74f*away),At(0,1.7f,0),Mathf.Clamp(1000/away,4,42),Open);
            foreach(float away in new[]{30f,80,150}) yield return Look($"swift-plain-{away:0}m",At(.67f*away,1.75f+.02f*away,.74f*away),At(0,1.7f,0),60,Open);
            if(Asked("swift-low-sun") || Asked("swift-from-behind") || Asked("swift-low-port") || Asked("swift-round-dusk"))
            {
                BinarySystem.Reset(DuskEpoch());
                yield return Frames(90);
                yield return Look("swift-low-sun",At(10.1f,1.75f,11.3f),At(.3f,1.7f,-.05f),24.3f,Open);
                yield return Look("swift-from-behind",At(9.3f,2.35f,-11.6f),At(.15f,1.72f,-.25f),24.3f,Open);
                yield return Look("swift-low-port",At(-10.1f,1.75f,10.3f),At(-.3f,1.7f,-.05f),25);
                yield return Round("swift-round-dusk");
            }
            if(Asked("swift-night") || Asked("swift-night-helm") || Asked("swift-night-pilot") || Asked("swift-night-cabin") || Asked("swift-reading") || Asked("swift-night-door"))
            {
                BinarySystem.Reset(BinarySystem.Time+SolarSystem.Period*.35);
                yield return Frames(90);
                yield return Look("swift-night",At(8.6f,1.7f,9.6f),At(.1f,1.6f,.3f),32,Open);
                yield return Look("swift-night-helm",At(.1f,2.74f,1.24f),At(-.34f,1.55f,3.3f),71.7f);
                yield return Look("swift-night-pilot",At(-.74f,2.32f,2.16f),At(-.60f,1.77f,3.16f),75);
                yield return Look("swift-night-cabin",At(.1f,2.56f,-1.3f),At(-1.0f,1.7f,-3.3f),72);
                if(Asked("swift-night-door"))
                {
                    // The pane beside the bunk by night, then with every lamp off.
                    uint switches=game.systems.SwitchState;
                    yield return Look("swift-night-door",At(-.1f,2.56f,-2.95f),At(-.35f,2.05f,-1.2f),66);
                    game.systems.FollowSwitches(1u<<CabinSystems.SwitchIndex("Dark"),true);
                    yield return Frames(30);
                    yield return Look("swift-night-door-dark",At(-.1f,2.56f,-2.95f),At(-.35f,2.05f,-1.2f),66);
                    game.systems.FollowSwitches(switches,true);
                }
                if(Asked("swift-reading"))
                {
                    uint switches=game.systems.SwitchState;
                    game.systems.FollowSwitches(1u<<CabinSystems.SwitchIndex("Reading") | 1u<<CabinSystems.SwitchIndex("Dark"),true);
                    yield return Frames(30);
                    yield return Look("swift-reading",At(-.62f,2.41f,-3.08f),At(-1.16f,2.14f,-1.98f),53);
                    game.systems.FollowSwitches(switches,true);
                }
            }
            if(Asked("swift-rain") || Asked("swift-rain-near") || Asked("swift-rain-paint"))
            {
                BinarySystem.Reset(0);
                game.weather.DebugPanel.Set(game,WeatherPreset.Rain);
                yield return Frames(300);
                yield return Look("swift-rain",At(8.6f,1.7f,9.6f),At(.1f,1.6f,.3f),32);
                yield return Look("swift-rain-paint",At(2.62f,1.82f,.56f),At(1.72f,2.22f,1.02f),51);
                yield return Look("swift-rain-near",At(4.6f,1.72f,3.9f),At(1.75f,1.5f,1.35f),40);
            }
            if(Asked("swift-ice"))
            {
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                BinarySystem.Reset(0);
                yield return Frames(120);
                var ice=game.damage.GetType().GetField("Ice",Instance);
                object Load(ushort packed) => Activator.CreateInstance(ice.FieldType,Instance,null,new object[]{packed},null);
                ice.SetValue(game.damage,Load(ushort.MaxValue));
                yield return Look("swift-ice",At(7.6f,1.75f,8.6f),At(.3f,1.7f,-.05f),30);
                ice.SetValue(game.damage,Load(0));
            }
            if(Asked("swift-dent"))
            {
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                BinarySystem.Reset(0);
                yield return Frames(120);
                game.damage.Contact(new Vector3(-1.85f,1.0f,.5f),Vector3.right,9,0);
                game.damage.Contact(new Vector3(-1.8f,.6f,-1.8f),Vector3.right,22,0);
                yield return Frames(60);
                yield return Look("swift-dent",At(-6.5f,1.9f,1.5f),At(-1.6f,1.8f,-.5f),50);
            }
        }
    }
}
