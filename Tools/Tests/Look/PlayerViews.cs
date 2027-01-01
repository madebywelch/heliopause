using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine.InputSystem.LowLevel;
using Tool=Heliopause.Inventory.Tool;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // A view of LookViews that also runs in a built player, for machines without
    // the editor. Both take the camera and the waiting times from here, so a view
    // has one definition. perf.py view starts it with HELIOPAUSE_LOOK (an output
    // folder), HELIOPAUSE_LOOK_VIEWS and HELIOPAUSE_LOOK_SIZE, as render.sh does.
    sealed class PlayerViews : MonoBehaviour
    {
        internal const int Opening=30, Clearing=60, Settling=45+3+60;
        // The sky keeps the clouds of the weather before for several seconds, and
        // what was drawn before differs between the title and the editor.
        internal const int Turning=CloudAtlas.Turnover;

        // lit is the side of the ship in the sun, 1 or -1.
        internal static bool Find(string name,float lit,out (Vector3 eye,Vector3 target,float fov) view)
        {
            view=name switch
            {
                "quarter" => (new(lit*17,5.5f,21),new(0,.8f,0),44),
                _ => default
            };
            return view.fov>0;
        }

        internal static float Lit => RenderSettings.sun.transform.forward.x<0 ? 1 : -1;

        // What has to agree before two pictures can be compared.
        internal static string State(Expedition game) => FormattableString.Invariant(
            $"ship {game.Hull.Name} at {game.Latitude*OceanWorld.Radius:F2},{game.SurfaceAngle*OceanWorld.Radius:F2} relief {ReliefMap.Revision} time {BinarySystem.Time:F2} sun {RenderSettings.sun.transform.forward:F4} eye {game.eyes.transform.position:F3} size {game.eyes.pixelWidth}x{game.eyes.pixelHeight} scale {UniversalRenderPipeline.asset.renderScale:F2} edges {game.eyes.GetUniversalAdditionalCameraData().antialiasing} ev {game.eyes.GetComponent<CameraResponse>()?.ExposureEV:F2} air {game.weather.Airflow.Seconds:F2} drift {game.weather.Airflow.Drift:F2} front {game.weather.DebugPanel.Capture().Start:F2} heading {game.weather.DebugPanel.Capture().Direction:F3} seat {game.Seat} outside {game.Outside} ground {game.weather.GroundObserver:F2} picture {game.Settings.preset} clouds {Shader.GetGlobalFloat("_CloudPace"):F0} plants {FloraField.Shape:F2},{FloraField.Distance:F2} shadows {UniversalRenderPipeline.asset.shadowDistance:F0},{UniversalRenderPipeline.asset.mainLightShadowmapResolution} lod {QualitySettings.lodBias:F2} level {QualitySettings.GetQualityLevel()} on {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType}");

        static string Setting(string name,string fallback) =>
            Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK"+name) is {Length:>0} value ? value : fallback;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if(Application.isEditor || Setting("","").Length==0) return;
            DontDestroyOnLoad(new GameObject("Player views").AddComponent<PlayerViews>().gameObject);
        }

        bool failed;

        void Awake()
        {
            Application.runInBackground=true;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            Application.logMessageReceived+=(message,trace,type)=>{
                if(type is LogType.Exception or LogType.Error or LogType.Assert) failed=true;
            };
            StartCoroutine(Take());
        }

        IEnumerator Take()
        {
            yield return Guard(Run());
            Debug.Log(failed ? "LOOK FAIL" : "LOOK PASS");
            Application.Quit(failed ? 1 : 0);
        }

        // Unity abandons a coroutine that throws. Quit instead of waiting for the timeout.
        IEnumerator Guard(IEnumerator run)
        {
            while(true)
            {
                object next;
                try
                {
                    if(!run.MoveNext()) break;
                    next=run.Current;
                }
                catch(Exception e)
                {
                    Debug.LogException(e);
                    failed=true;
                    Application.Quit(1);
                    yield break;
                }
                yield return next is IEnumerator inner ? Guard(inner) : next;
            }
        }

        static IEnumerator Frames(int count) { for(int i=0;i<count;i++) yield return null; }

        // A button in the head of the printer page, x in the units of the page.
        static Vector2 HeadButton(Expedition game,float x)
        {
            float scale=game.Pack.PageScale;
            return new Vector2(Screen.width*.5f+(x-game.Pack.PageWidth*.5f)*scale,Screen.height*.5f+(Inventory.Height*.5f-36)*scale);
        }

        internal static IEnumerator FixedPrinter(Expedition game,Func<int,IEnumerator> Frames,
            Action<float,float> Lit,Action<Vector3,float,float> Stand,Action<string> Save,Action<int,int> Resize)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Feet.ShowHelmet(false);
            Lit(48,121);
            Stand(new Vector3(-.31f,.05f,.72f),270,14);
            yield return Frames(90);
            var pack=game.Pack;
            pack.Reset();
            pack.LoadBelt(true);
            for(int i=0;i<9;i++) pack.Store.Add(Stuff.Lump(Matter.Iron,.75f),8);
            pack.Store.Add(ItemStack.Of(Tool.Steel,2),16);
            pack.Store.Add(Tool.Glass,17);
            pack.Fit(Outfit.Field);
            game.Stores.Clear();
            game.Stores.Add(Tool.Wire);
            game.Goods.Restore(new JourneyRecord { Learned=new[]{(int)Tool.Steel,(int)Tool.Glass,(int)Tool.Carbon,(int)Tool.Wire} });
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(10,10) });
            InputSystem.Update();
            pack.Unlock(game,game.Goods);
            yield return Frames(12);
            Save("fixed-printer");
            void Check(bool ok,string what)
            {
                if(!ok) throw new InvalidOperationException("Printer storage "+what);
            }
            const int first=Inventory.SlotCount;
            game.Stores.Add(ItemStack.Of(Tool.Steel,8));
            game.Stores.Add(ItemStack.Of(Tool.Carbon,5));
            // Through the buttons with a controller, IMGUI gets no mouse events here.
            var pad=InputSystem.AddDevice<Gamepad>();
            IEnumerator PushAt(float x)
            {
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.DpadDown));
                InputSystem.Update();
                yield return Frames(3);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(3);
                game.Hands.Put(HeadButton(game,x));
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.South));
                InputSystem.Update();
                yield return Frames(3);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(3);
            }
            yield return PushAt(1060);
            yield return Frames(20);
            Check(pack.Open && pack.Printer==game.Goods && pack.Beside==game.Stores,"stays open on the ship stores");
            int steel=Array.FindIndex(game.Stores.Slots,s=>s.Item==Tool.Steel);
            var at=pack.ScreenSlot(first+steel).center*pack.PageScale;
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(at.x,Screen.height-at.y), delta=Vector2.one*9 });
            InputSystem.Update();
            yield return Frames(8);
            Check(pack.Hover==first+steel,"mouse");
            Save("printer-storage");
            int had=pack.Store.Holds(Tool.Steel);
            pack.TransferAcross(first+steel,Inventory.Transfer.Half);
            Check(game.Stores.Holds(Tool.Steel)==4 && pack.Store.Holds(Tool.Steel)==had+4,"half");
            yield return PushAt(726);
            Check(pack.Recipes && pack.Racks==null,"back to the recipes");
            pack.Close(game);

            var site=new HomeSite();
            var tray=site.Lockers[1]=new ItemStore(ItemStore.Locker);
            tray.Add(ItemStack.Of(Tool.Steel,3));
            pack.Unlock(game,game.Goods,site,1);
            pack.SwitchPrinter(game);
            Check(pack.Beside==tray,"home tray");
            int own=Array.FindIndex(pack.Store.Slots,s=>s.Item==Tool.Steel);
            pack.TransferAcross(own,Inventory.Transfer.One);
            Check(tray.Holds(Tool.Steel)==4,"one into the tray");
            Benches.Of(site,1).State=new MakerState { Kind=MakerState.HomePrinter, Recipe=(byte)Print.Row(Tool.ColdSuit), Running=true };
            Check(!pack.Transfers(own).stack && !pack.SendAcross(own),"nothing in while it prints");
            had=pack.Store.Holds(Tool.Steel);
            pack.TransferAcross(first,Inventory.Transfer.Stack);
            Check(tray.Empty && pack.Store.Holds(Tool.Steel)==had+4,"out while it prints");
            pack.Close(game);
            Debug.Log("LOOK printer storage: ship half, home one, running job passed");
            pack.Unlock(game,game.Goods);
            yield return Frames(6);
            Resize(2560,1080);
            yield return Frames(15);
            InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.DpadDown));
            InputSystem.Update();
            yield return Frames(3);
            InputSystem.QueueStateEvent(pad,new GamepadState());
            InputSystem.Update();
            game.Hands.Put(new Vector2(Screen.width*.5f+418*1.35f, Screen.height*.5f-318*1.35f));
            yield return Frames(10);
            Save("fixed-printer-pad");
            pack.Close(game);
            InputSystem.RemoveDevice(pad);
            Resize(1920,1080);
        }

        internal static IEnumerator AirPage(Expedition game,string label,Func<int,IEnumerator> Frames,
            Func<string,IEnumerator> live,Func<string,Vector3,Vector3,Vector3,float,IEnumerator> Still)
        {
            bool onFlight=game.avionics.AirOnFlight;
            if(!onFlight) typeof(Avionics).GetField("habitatAir",Instance).SetValue(game.avionics,true);
            else if(!game.pointer.AirFocused) game.pointer.Inspect(game,true);
            yield return Frames(90);
            // Without a hand on the mouse the page can close by itself.
            game.enabled=false;
            if(onFlight && !game.pointer.AirFocused) game.pointer.Inspect(game,true);
            yield return Frames(20);
            // On a two-screen helm Inspect already placed the player's eye.
            if(onFlight) yield return live(label);
            else
            {
                var panels=(System.Array)typeof(Avionics).GetField("screens",Instance).GetValue(game.avionics);
                var face=((Panel)panels.GetValue(2)).Mount;
                float distance=.46f*face.lossyScale.x;
                yield return Still(label,face.position-face.forward*distance,face.position,face.up,40);
            }
            var air=game.Atmosphere;
            Debug.Log($"LOOK {label} helm {air.Pressure(ShipAir.Room.Cabin):0.0} lock {air.Pressure(ShipAir.Room.Engineering):0.0} hiss {game.damage.LeakGain:0.000} leaks {game.damage.LeakCount}");
            game.enabled=true;
        }

        const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;

        internal static bool Series(string name) => name is "home-quests" or "home-cases" or
            "home-thermometer-off" or "fixed-printer" or "room-air";

        // A save can be followed immediately by another input or a closed page.
        // Advance these scripts after drawing so Save reads the completed frame.
        static IEnumerator AfterDraw(IEnumerator script)
        {
            var stack=new System.Collections.Generic.Stack<IEnumerator>();
            stack.Push(script);
            var end=new WaitForEndOfFrame();
            yield return end;
            while(stack.Count>0)
            {
                var step=stack.Peek();
                if(!step.MoveNext()) stack.Pop();
                else if(step.Current is IEnumerator child) stack.Push(child);
                else if(step.Current==null) yield return end;
                else throw new InvalidOperationException("Unexpected view wait "+step.Current);
            }
        }

        static IEnumerator Pictures(Expedition game,string name,int width,int height,Keyboard keys)
        {
            void Resize(int w,int h)
            {
                (width,height)=(w,h);
                Screen.SetResolution(w,h,false);
            }
            void Save(string label)
            {
                Debug.Log($"LOOK {label} {State(game)}");
                var image=ScreenCapture.CaptureScreenshotAsTexture();
                if(image.width!=width || image.height!=height)
                    throw new InvalidOperationException($"Asked for {width}x{height}, the window gave {image.width}x{image.height}");
                File.WriteAllBytes(Path.Combine(Setting("",""),label+".png"),image.EncodeToPNG());
                Destroy(image);
            }
            void Press(params Key[] down)
            {
                InputSystem.QueueStateEvent(keys,new KeyboardState(down));
                InputSystem.Update();
            }
            void Face(float yaw,float pitch)
            {
                typeof(Expedition).GetField("yaw",Instance).SetValue(game,yaw);
                typeof(Expedition).GetField("pitch",Instance).SetValue(game,pitch);
            }
            void Stand(Vector3 feet,float yaw,float pitch)
            {
                var motor=game.GetComponent<CharacterController>();
                motor.enabled=false;
                game.transform.position=feet;
                motor.enabled=true;
                Physics.SyncTransforms();
                Face(yaw,pitch);
            }
            void Place(Vector3 feet,float yaw)
            {
                var hits=Physics.RaycastAll(feet+Vector3.up*30,Vector3.down,80,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
                foreach(var hit in hits) if(hit.collider is MeshCollider) { Stand(hit.point+Vector3.up*.05f,yaw,0); return; }
                throw new InvalidOperationException("No ground at "+feet);
            }
            IEnumerator CameraShot(string label,Vector3 eye,Vector3 target,Vector3 up,float fov,int count)
            {
                var camera=game.eyes;
                var home=(camera.transform.localPosition,camera.transform.localRotation,camera.fieldOfView);
                game.enabled=false;
                camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
                camera.fieldOfView=fov;
                camera.GetComponent<CameraResponse>().Snap();
                yield return Frames(count);
                Save(label);
                (camera.transform.localPosition,camera.transform.localRotation,camera.fieldOfView)=home;
            }
            IEnumerator Photograph(string label,Vector3 eye,Vector3 target,float fov)
            {
                game.Feet.ShowHelmet(true);
                Time.timeScale=1;
                yield return CameraShot(label,eye,target,Vector3.up,fov,Settling);
                game.enabled=true;
                game.Feet.ShowHelmet(game.Exterior);
            }
            if(name.StartsWith("home-"))
            {
                yield return HomeViews.Player(game,name,Frames,Press,Face,Place,Resize,Save,Photograph);
                yield break;
            }
            // LookViews reaches the added views after the walk outside Swift.
            var light=-RenderSettings.sun.transform.forward;
            Place(new Vector3(Lit*15,0,-4),Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg+140);
            Press();
            yield return Frames(20);
            Press(Key.W);
            yield return Frames(70);
            Press();
            yield return Frames(20);
            void Set(string property,object value) => typeof(Expedition).GetProperty(property).SetValue(game,value);
            void OrbitLight(float height,float side)
            {
                var sun=SolarSystem.AtWorld(0,BinarySystem.Time).PlanetDirection;
                var a=Vector3.Cross(sun,Vector3.right).normalized;
                var b=Vector3.Cross(sun,a).normalized;
                float h=height*Mathf.Deg2Rad, s=side*Mathf.Deg2Rad;
                var up=(sun*Mathf.Sin(h)+(a*Mathf.Cos(s)+b*Mathf.Sin(s))*Mathf.Cos(h)).normalized;
                double latitude=Math.Asin(up.x), longitude=Math.Atan2(up.z,up.y);
                game.Local.ManualEntry(latitude,longitude,145000,Vector3.zero);
                Set("Path",game.Local.Exit());
                Set("InOrbit",true);
                game.StopTurn(Quaternion.identity);
                Set("Path",new Orbit(longitude,latitude,0));
            }
            if(name=="fixed-printer")
            {
                yield return FixedPrinter(game,Frames,OrbitLight,Stand,Save,Resize);
                yield break;
            }
            void Sit(Expedition.Station seat) => typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{seat});
            IEnumerator Live(string label) { Press(); Save(label); yield break; }
            IEnumerator Still(string label,Vector3 eye,Vector3 target,Vector3 up,float fov) =>
                CameraShot(label,eye,target,up,fov,27);
            game.enabled=true;
            Press();
            if(game.EngineOn) game.HelmAction("Engine");
            game.damage.Service();
            game.Walked=~0;
            Set("InOrbit",false);
            game.Local.Park(LandingSite.Current);
            game.StopTurn(LandingSite.Current.Pose);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Sit(Expedition.Station.Walking);
            yield return Frames(150);
            var director=typeof(VesselAudio).GetField("director",Instance);
            (director.GetValue(game.sounds) as MusicDirector)?.Stop();
            director.SetValue(game.sounds,null);
            Sit(Expedition.Station.Helm);
            string ship=game.ObservedHull.Name.ToLowerInvariant();
            yield return AirPage(game,$"room-air-{ship}-whole",Frames,Live,Still);
            game.damage.RackHatch();
            yield return AirPage(game,$"room-air-{ship}-leak",Frames,Live,Still);
        }

        IEnumerator Run()
        {
            string name=Setting("_VIEWS","");
            if(!Series(name) && !Find(name,1,out _)) throw new ArgumentException($"No player view is called '{name}'");
            var size=Setting("_SIZE","1920x1080").Split('x');
            int width=int.Parse(size[0]), height=int.Parse(size[1]);
            Expedition game;
            // The title grows the site and builds the shaders, which the editor does as it draws.
            for(float t=0;!(game=FindAnyObjectByType<Expedition>()) || !game.AtTitle || !game.MayRehearse;t+=Time.unscaledDeltaTime)
            {
                if(t>600) throw new TimeoutException("The title never finished the site");
                yield return null;
            }
            // Preferences of an earlier run on this machine must not choose the picture.
            // The editor draws the project's own, which is High, and never a smaller image.
            game.Settings=new FlightSettings();
            game.Settings.Choose("High");
            game.Settings.size=1;
            // From here on as LookViews.Run: the same weather, clock and number of frames.
            // The hour of the storm is chosen by the sun, so the clock goes first.
            BinarySystem.Reset();
            game.StageWeather(true);
            game.BeginSession();
            Keyboard keys=null;
            if(Series(name))
            {
                Hands.Awake=()=>true; // As in the batch editor, even if another window has focus.
                InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
                keys=InputSystem.AddDevice<Keyboard>();
                keys.MakeCurrent();
                InputSystem.AddDevice<Mouse>().MakeCurrent();
                InputSystem.Update();
                QualitySettings.vSyncCount=0;
                Application.targetFrameRate=-1;
            }
            UnityEngine.Random.InitState(271828);
            Time.captureDeltaTime=1f/30;
            yield return Frames(Opening);
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Clear)) throw new InvalidOperationException("Clear weather unavailable");
            game.GetComponent<Instruments>().enabled=false;
            yield return Frames(Clearing);

            if(Series(name))
            {
                yield return Frames(Turning);
                game.eyes.GetComponent<CameraResponse>().Snap();
                yield return AfterDraw(Pictures(game,name,width,height,keys));
                yield break;
            }
            Find(name,Lit,out var view);
            yield return Frames(Turning);
            // The exposure adapts in real seconds, which a faster machine has fewer of.
            game.eyes.GetComponent<CameraResponse>().Snap();
            game.enabled=false;
            game.eyes.transform.SetPositionAndRotation(view.eye,Quaternion.LookRotation(view.target-view.eye));
            game.eyes.fieldOfView=view.fov;
            yield return Frames(Settling);
            yield return new WaitForEndOfFrame();
            Debug.Log($"LOOK {name} {State(game)}");
            var image=ScreenCapture.CaptureScreenshotAsTexture();
            if(image.width!=width || image.height!=height)
                throw new InvalidOperationException($"Asked for {width}x{height}, the window gave {image.width}x{image.height}");
            File.WriteAllBytes(Path.Combine(Setting("",""),name+".png"),image.EncodeToPNG());
            Destroy(image);
        }
    }
}
