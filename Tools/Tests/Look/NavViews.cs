using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // The navigation screen from the pilot's seat, parked, hovering, in orbit,
    // lined up, in warp and just arrived. HELIOPAUSE_LOOK_VIEWS=nav runs it.
    public static partial class LookViews
    {
        // Use the player's camera, walk input and real button events. Aim each
        // shot in glass coordinates so a change of screen mount travels with it.
        [LookView("walk-glass")]
        static IEnumerator WalkGlass(Vector3 spot,Vector3 light)
        {
            Resize(1280,720);
            game.enabled=true;
            game.Settings.music=0;
            yield return Home();
            Set("Exterior",false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            Set(hud,"ShowFps",false);
            Time.captureDeltaTime=1f/30;
            var pad=InputSystem.AddDevice<Gamepad>();
            foreach(bool controller in new[]{false,true})
            {
                string label=controller?"glass-pad":"glass-mouse";
                game.avionics.RestorePages(default);
                game.Map.DropCourse(game);
                if(game.systems.IsOn("Landing")) game.systems.Toggle("Landing");
                Stand(new Vector3(-.06f,.05f,1.59f),0,23);
                game.Feet.Reset();
                yield return Frames(45);
                var glass=game.avionics.MapMount;
                if(!glass) throw new InvalidOperationException("No powered navigation glass");
                using var film=System.IO.File.Create(System.IO.Path.Combine(Folder,label+".mjpeg.txt"));
                yield return Minute(label,7,t=>
                {
                    int f=Mathf.RoundToInt(t*30);
                    film.Write(Jpeg());
                    int move=f<18 && game.transform.position.z<2.08f?1:f>=177 && game.transform.position.z>1.54f?-1:0;
                    bool press=f is 54 or 86 or 116 or 149;
                    Vector2 aim=new(-163,-129);
                    aim=Vector2.Lerp(aim,new(-8,-129),Mathf.SmoothStep(0,1,(f-62)/15f));
                    aim=Vector2.Lerp(aim,new(-95,48),Mathf.SmoothStep(0,1,(f-94)/15f));
                    aim=Vector2.Lerp(aim,new(0,-115),Mathf.SmoothStep(0,1,(f-123)/16f));
                    var at=glass.TransformPoint((Vector3)aim*.001f);
                    var angles=Quaternion.LookRotation(at-game.eyes.transform.position).eulerAngles;
                    float lean=Mathf.SmoothStep(0,1,(f-10)/25f)*Mathf.SmoothStep(0,1,(190-f)/20f);
                    Face(Mathf.LerpAngle(0,angles.y,lean),Mathf.LerpAngle(23,angles.x,lean));
                    if(controller)
                    {
                        var state=new GamepadState { leftStick=Vector2.up*move };
                        InputSystem.QueueStateEvent(pad,press?state.WithButton(GamepadButton.West):state);
                        InputSystem.Update();
                    }
                    else
                    {
                        if(move!=0) Press(move>0?Key.W:Key.S);
                        else Press();
                        Rub(Vector2.zero,false,left:press);
                    }
                    if(press || f==170 || f==205)
                        Debug.Log($"LOOK {label} {f} {game.Prompt} seat={game.Seat} lights={game.systems.IsOn("Landing")} course={game.Route.DestinationSet} glass={game.avionics.ReadingGlass}");
                    if(f==76 || f==143) Save(label+"-"+f);
                });
            }
            InputSystem.RemoveDevice(pad);
        }

        // HELIOPAUSE_SHIP=Swift. Look down enough to include both lower rows.
        [LookView("helm-glass")]
        static IEnumerator HelmGlass(Vector3 spot,Vector3 light)
        {
            Resize(1280,720);
            game.enabled=true;
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            Set(game.GetComponent<Instruments>(),"ShowFps",false);
            yield return Frames(90);
            for(int i=0;i<12;i++) { Rub(new Vector2(0,-5),true); yield return Frames(1); }
            Rub(Vector2.zero,true);
            yield return Frames(30);
            double noon=BinarySystem.Time;
            yield return Helm("glass-day");
            BinarySystem.Reset(noon+SolarSystem.Period*.5);
            yield return Frames(90);
            yield return Helm("glass-night");
            BinarySystem.Reset(noon);
            Fly(new Orbit(game.SurfaceAngle-.04,game.Latitude-.02,0));
            game.StopTurn(Quaternion.Euler(8,20,0));
            yield return Frames(60);
            yield return Helm("glass-orbit");
            Rub(Vector2.zero,false);
        }

        [LookView("chosen-spot")]
        static IEnumerator ChosenSpot(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.enabled=true;
            Rub(Vector2.zero,false);
            Call(game,"SetStation",Expedition.Station.Helm);
            Set("Exterior",false);
            var sun=Sunlight(0);
            double noon=Math.Atan2(sun.z,sun.y);
            Fly(new Orbit(noon,0,0));
            yield return Frames(60);
            game.Map.Show(game);
            var plot=(StarPlot)Get(game.Map,"plot");
            plot.Focus(0,.08,noon+1.25);
            yield return Frames(30);
            var pixel=game.Map.WorldPixel(0)+new Vector2(166,-54);
            var mouse=new MouseState { position=pixel };
            foreach(var state in new[]{mouse,mouse.WithButton(MouseButton.Left),new MouseState { position=pixel }})
            {
                InputSystem.QueueStateEvent(Mouse.current,state);
                InputSystem.Update();
                yield return Frames(3);
            }
            yield return Frames(20);
            if(!(bool)Get(game.Map,"SpotVisible")) throw new InvalidOperationException("No spot selected");
            Save("chosen-spot");
            Resize(2560,1080);
            yield return Frames(12);
            var pad=InputSystem.AddDevice<Gamepad>();
            InputSystem.QueueStateEvent(pad,new GamepadState { leftStick=Vector2.right });
            InputSystem.Update();
            yield return Frames(3);
            InputSystem.QueueStateEvent(pad,new GamepadState());
            InputSystem.Update();
            game.Hands.Put(game.Map.WaypointButton.center);
            yield return Frames(8);
            Save("chosen-spot-pad");
            game.Map.Close();
            InputSystem.RemoveDevice(pad);
            Resize(1920,1080);
        }

        // Hold the moment while the picture settles, then fly on.
        static IEnumerator Helm(string label)
        {
            yield return Frames(8);
            // Unity paints flat stand-ins while a variant compiles.
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            Time.captureDeltaTime=0;
            Time.timeScale=0;
            yield return Frames(20);
            Save("nav-"+label);
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            Debug.Log($"LOOK nav {label}: {game.Route.Origin}, destination {(game.Route.DestinationSet?game.Route.Destination:"none")}, message {game.Message}");
        }

        static void Fly(Orbit path)
        {
            OceanWorld.World=path.World;
            game.Local.ManualEntry(path.Latitude,path.Angle,path.Altitude,path.LocalVelocity);
            Set("Holding",false);
            Set("Path",path);
            Set("InOrbit",true);
        }

        [LookView("alongside-vesper")]
        static IEnumerator AlongsideVesper(Vector3 spot,Vector3 light)
        {
            Resize(1920,1080);
            game.enabled=true;
            SitMinute(Expedition.Station.Helm);
            Set(game.GetComponent<Instruments>(),"ShowFps",false);
            Fly(new Orbit(game.SurfaceAngle-.04,game.Latitude-.02,0));
            game.StopTurn(Quaternion.identity);
            Set("Exterior",true);
            typeof(Expedition).GetField("elevation",Instance).SetValue(game,24f);
            typeof(Expedition).GetField("azimuth",Instance).SetValue(game,-90f);
            yield return Frames(120);
            Save("alongside-vesper");
        }

        [LookView("swift-vesper-bank")]
        static IEnumerator SwiftVesperBank(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Swift || OceanWorld.World!=0)
                throw new InvalidOperationException("Use Swift on Vesper");
            Resize(3340,1408);
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.Revision++;
            game.Settings=low;
            PictureOptions.Forced=true;
            yield return Frames(3);
            PictureOptions.Forced=false;
            game.enabled=true;
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            Set(hud,"ShowFps",false);
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            Fly(new Orbit(game.SurfaceAngle-.04,game.Latitude-.02,0));
            // The limb is 21 degrees below level at parking altitude.
            game.StopTurn(Quaternion.Euler(31,20,-16));
            yield return Frames(260);
            yield return Helm("swift-vesper-bank");
        }

        static void Say(string label,bool passed) => Expect(passed,"nav "+label);

        static void Rub(Vector2 travel,bool right,float wheel=0,bool left=false)
        {
            if(Mouse.current==null) InputSystem.AddDevice<Mouse>();
            var state=new MouseState { delta=travel, scroll=new Vector2(0,wheel) };
            if(right) state=state.WithButton(MouseButton.Right);
            if(left) state=state.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(Mouse.current,state);
            InputSystem.Update();
        }

        // What the pilot sees with the head at rest and while the right button looks
        // around. HELIOPAUSE_LOOK_VIEWS=navseat with HELIOPAUSE_SHIP for each hull.
        static IEnumerator FromTheSeat()
        {
            Rub(Vector2.zero,false);
            if(game.Hull.Plan!=null) yield return Photograph("nav-seat-0-cab",new(0,3.0f,13.0f),new(0,2.35f,16),78,true);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Frames(20);
            yield return Helm("seat-1-parked-hint");
            yield return Frames(300);
            yield return Helm("seat-1-parked");
            double noon=BinarySystem.Time;
            BinarySystem.Reset(noon+SolarSystem.Period*.5);
            yield return Frames(90);
            yield return Helm("seat-1-parked-night");
            BinarySystem.Reset(noon);
            yield return Frames(90);
            game.Map.SetCourse(game,1);
            yield return Tap(Key.I);
            yield return Frames(200);
            var refused=(AudioSource)typeof(VesselAudio).GetField("cruise",Instance).GetValue(game.GetComponent<VesselAudio>());
            yield return Tap(Key.Z);
            Say($"no click for cruise on the ground, {game.Message}",!game.Cruising && !refused.isPlaying && !refused.clip);
            for(int i=0;i<240;i++) { Press(Key.Space); yield return Frames(1); }
            for(int i=0;i<120;i++) { Press(Key.W); yield return Frames(1); }
            Press();
            yield return Helm("seat-2-low");
            var nose=game.Attitude;
            float Pitch() => Mathf.DeltaAngle(0,game.eyes.transform.localEulerAngles.x);
            float home=Pitch(), wide=game.eyes.fieldOfView;
            for(int i=0;i<30;i++) { Rub(new Vector2(-4,-5),true); yield return Frames(1); }
            for(int i=0;i<30;i++) { Rub(Vector2.zero,true); yield return Frames(1); }
            float down=Pitch();
            Say($"looks down with the button held, {home:0.0} to {down:0.0}",down>home+20);
            Say($"keeps the width of the view, {wide:0.0} and {game.eyes.fieldOfView:0.0}",Mathf.Abs(wide-game.eyes.fieldOfView)<1);
            Say($"leaves the ship alone, {nose} and {game.Attitude}",(nose-game.Attitude).magnitude<3);
            yield return Helm("seat-3-looking-down");
            for(int i=0;i<4;i++) { Rub(Vector2.zero,true,1); yield return Frames(1); }
            for(int i=0;i<20;i++) { Rub(Vector2.zero,true); yield return Frames(1); }
            Say("the wheel leans closer",game.eyes.fieldOfView<wide-8);
            yield return Helm("seat-3-wheel");
            Rub(Vector2.zero,false);
            for(int i=0;i<60;i++) { yield return Frames(1); if(i is 2 or 8 or 20 or 59) Debug.Log($"LOOK nav back after {i}: {Pitch():0.0}"); }
            Say("comes back",Mathf.Abs(Pitch()-home)<1);

            for(int i=0;i<30;i++) { Rub(new Vector2(-6,0),true); yield return Frames(1); }
            Rub(Vector2.zero,true);
            yield return Helm("seat-3-looking-left");
            Rub(Vector2.zero,false);
            yield return Frames(60);

            // The pointer reaches the pages at their new place.
            var mfd=game.avionics.transform.Find("MFD 0");
            var ray=new Ray(game.eyes.transform.position,mfd.position-game.eyes.transform.position);
            Say("the pointer finds the navigation page",game.avionics.MapHit(ray.origin,ray.direction,out _));
            Say("and it is in the view",new Rect(0,0,1,1).Contains(game.eyes.WorldToViewportPoint(mfd.position)));
            foreach(string page in new[]{"WeatherChart","LifeMap"})
            {
                typeof(Avionics).GetProperty(page).SetValue(game.avionics,true);
                yield return Helm("seat-4-"+page.ToLowerInvariant());
                typeof(Avionics).GetProperty(page).SetValue(game.avionics,false);
            }
            for(int i=0;i<90;i++)
            {
                Press(Key.LeftAlt);
                Vector2 tab=game.eyes.WorldToScreenPoint(mfd.TransformPoint(-.035f,.123f,0));
                Rub((tab-game.pointer.Cursor)*(i<4 ? 0 : .15f),false);
                yield return Frames(1);
            }
            Say($"Option brings the pointer to the world page, {game.Target}",game.Target=="World survey");
            Rub(Vector2.zero,false,0,true);
            yield return Frames(1);
            Rub(Vector2.zero,false);
            yield return Frames(10);
            Say("and a click opens it",game.avionics.WorldSurvey);
            yield return Helm("seat-4-pointer");
            typeof(Avionics).GetProperty("WorldSurvey").SetValue(game.avionics,false);
            Press();
            yield return Frames(5);

            // One click for cruise, a lower one when it ends.
            var click=(AudioSource)typeof(VesselAudio).GetField("cruise",Instance).GetValue(game.GetComponent<VesselAudio>());
            yield return Tap(Key.Z);
            Say($"cruise clicks, {game.Cruising} at {click.pitch:0.00}",game.Cruising && click.isPlaying && click.pitch>1);
            yield return Frames(60);
            Say("once",!click.isPlaying);
            yield return Tap(Key.Z);
            Say($"its end clicks lower, {game.Cruising} at {click.pitch:0.00}",!game.Cruising && click.isPlaying && click.pitch<1);
            yield return Frames(30);

            // The same look with a controller: the right stick, pressed.
            var pad=InputSystem.AddDevice<Gamepad>();
            void Thumb(Vector2 tilt,bool pressed)
            {
                var state=new GamepadState { rightStick=tilt };
                if(pressed) state=state.WithButton(GamepadButton.RightStick);
                InputSystem.QueueStateEvent(pad,state);
                InputSystem.Update();
            }
            nose=game.Attitude;
            for(int i=0;i<25;i++) { Thumb(new Vector2(0,i<3?0:-.8f),true); yield return Frames(1); }
            Say($"the pressed stick looks down, {Pitch():0.0}",Pitch()>home+15 && !game.Exterior && (nose-game.Attitude).magnitude<3);
            for(int i=0;i<50;i++) { Thumb(new Vector2(0,-.8f),false); yield return Frames(1); }
            Say($"and does not steer until it is let go of, {Pitch():0.0}, {nose} and {game.Attitude}",Mathf.Abs(Pitch()-home)<1.5f && (nose-game.Attitude).magnitude<3);
            Thumb(Vector2.zero,false);
            yield return Frames(3);
            typeof(Expedition).GetField("looked",Instance).SetValue(game,false);
            typeof(Expedition).GetMethod("OfferLook",Instance).Invoke(game,null);
            yield return Helm("seat-4-pad-hint");
            Thumb(Vector2.zero,true); yield return Frames(3); Thumb(Vector2.zero,false); yield return Frames(3);
            Say("a tap still goes outside",game.Exterior);
            Thumb(Vector2.zero,true); yield return Frames(3); Thumb(Vector2.zero,false); yield return Frames(3);
            Say("and back",!game.Exterior);
            InputSystem.RemoveDevice(pad);
            yield return Frames(5);
            // A controller that goes away pauses the game.
            game.SetPaused(false);
            yield return Frames(5);
            double lat=game.Latitude,lon=game.SurfaceAngle;
            Fly(new Orbit(lon-.04,lat-.02,0));
            game.StopTurn(Quaternion.Euler(8,20,0));
            yield return Frames(40);
            yield return Helm("seat-5-orbit");
            Fly(new Orbit(lon+Math.PI*.9,-.2,0));
            yield return Frames(20);
            yield return Helm("seat-6-orbit-night");
            Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
            EditorApplication.Exit(failed?1:0);
        }

        static IEnumerator Navigation()
        {
            deadline+=1500;
            game.GetComponent<Instruments>().enabled=true;
            if(Only=="navseat") { yield return FromTheSeat(); yield break; }
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Frames(30);
            var route=game.Route;
            Say("starts without a destination",!route.DestinationSet);
            yield return Helm("01-parked");
            yield return Tap(Key.I);
            yield return Frames(100);
            Press(Key.Space);
            yield return Frames(80);
            Press();
            yield return Tap(Key.H);
            yield return Frames(70);
            yield return Helm("02-hovering");
            game.Map.SetCourse(game,1);
            yield return Helm("03-hovering-course-to-ochre");
            game.Map.DropCourse(game);

            double lat=game.Latitude,lon=game.SurfaceAngle;
            game.Map.SetSurfacePin(0,lat+.12,lon+.33);
            game.Map.SetSurfacePin(0,lat-.03,lon+.09);
            Fly(new Orbit(lon-.04,lat-.02,0));
            game.StopTurn(Quaternion.Euler(8,20,0));
            yield return Frames(40);
            Say("orbit needs no destination",!route.DestinationSet && game.InOrbit);
            yield return Helm("04-orbit");
            yield return Tap(Key.J);
            Say("J asks for one",game.Message.Contains("MAP") && !route.Assisting && !route.Active);
            yield return Helm("05-orbit-pressed-j");
            var wide=new Orbit(lon+2.4,.3,0);
            wide.Burn(170,.1);
            wide.Advance(1700);
            Fly(wide);
            yield return Helm("06-orbit-high-and-low");
            var fall=new Orbit(lon-.3,lat+.05,0);
            fall.Burn(-260);
            fall.Advance(240);
            Fly(fall);
            yield return Helm("07-coming-down");
            Fly(new Orbit(lon+Math.PI*.9,-.2,0));
            yield return Helm("08-orbit-night");
            // Find a side of Vesper that sees Ochre.
            var lane=new Transfer();
            lane.Select(1);
            int i=0;
            for(;i<24;i++)
            {
                lane.Observe(new Orbit(i*Math.PI/12),Vector2.zero);
                if(lane.Clear && !lane.WaitRequired) break;
            }
            if(i==24) throw new InvalidOperationException("No open lane");
            Fly(new Orbit(i*Math.PI/12));
            game.Map.SetCourse(game,1);
            yield return Frames(3);
            game.StopTurn(Quaternion.LookRotation(route.Target)*Quaternion.Euler(-9,-38,0));
            yield return Helm("10-orbit-course-to-ochre");
            game.StopTurn(Quaternion.LookRotation(route.Target));
            yield return Frames(3);
            Say("lines up",route.Aligned && route.Clear);
            yield return Helm("11-aligned");
            yield return Tap(Key.J);
            Say("warps",route.Active);
            while(route.Active && route.Progress<.45f) yield return Frames(1);
            yield return Helm("12-warp");
            yield return Tap(Key.J);
            yield return Frames(10);
            Say("keeps the course after leaving warp early",!route.Active && route.DestinationSet && route.TargetWorld==1);
            yield return Helm("13-left-warp-early");
            game.Map.DropCourse(game);
            yield return Helm("14-deep-space-no-course");
            game.Map.SetCourse(game,1);
            yield return Frames(2);
            game.StopTurn(Quaternion.LookRotation(route.Target));
            yield return Frames(2);
            yield return Tap(Key.J);
            while(route.Active) yield return Frames(1);
            yield return Frames(20);
            game.Map.SetSurfacePin(1,game.Latitude+.02,game.SurfaceAngle+.11);
            yield return Frames(4);
            Say("arrives at Ochre with nothing chosen",OceanWorld.World==1 && !route.DestinationSet);
            yield return Helm("15-arrived");
            // The far side, where the way back to Vesper is blocked.
            Fly(new Orbit(1.25,.25,1));
            game.Map.SetCourse(game,0);
            yield return Helm("16-orbit-blocked");
            yield return Tap(Key.M);
            yield return Frames(20);
            yield return Helm("17-star-map-drop-waypoint");
            yield return Tap(Key.M);
            yield return Frames(20);

            // A falling ship with a destination still shows the fall.
            fall=new Orbit(1.25,.25,1);
            fall.Burn(-260);
            fall.Advance(240);
            Fly(fall);
            yield return Helm("18-coming-down-with-course");
            game.Map.DropCourse(game);

            // The other pages, and the screen up close.
            void Page(string page,bool on) => typeof(Avionics).GetProperty(page).SetValue(game.avionics,on);
            Fly(new Orbit(1.25,.25,1));
            foreach(string page in new[]{"WeatherChart","WorldSurvey","LifeMap"})
            {
                Page(page,true);
                yield return Helm("19-"+page.ToLowerInvariant());
                Page(page,false);
            }
            IEnumerator Close(string label)
            {
                var ray=new Ray(game.eyes.transform.position,game.avionics.transform.Find("MFD 0").position-game.eyes.transform.position);
                for(int tap=0;tap<2;tap++) typeof(HelmPointer).GetMethod("FocusTap",Instance).Invoke(game.pointer,new object[]{game,ray});
                yield return Helm(label);
                game.pointer.CloseMap();
            }
            yield return Close("20-close-orbit");
            game.Map.SetCourse(game,0);
            yield return Close("21-close-orbit-with-course");
            game.Map.DropCourse(game);

            // Every other world.
            for(int world=2;world<OceanWorld.WorldCount;world++)
            {
                Fly(new Orbit(.6,.2,world));
                yield return Frames(4);
                Say("names the world it circles",game.Route.Origin==OceanWorld.Name(world) && !route.DestinationSet);
                yield return Helm($"22-orbit-{OceanWorld.Name(world).ToLowerInvariant()}");
            }
            yield return Tap(Key.J);
            game.systems.Toggle("Instruments");
            yield return Helm("25-instruments-off");
            game.systems.Toggle("Instruments");
            // With the reactor running the pack comes straight back.
            Set(game.Power.Reactor,"Enabled",false);
            Set(game.Power,"energy",0d);
            yield return Helm("26-battery-flat");
        }
    }
}
