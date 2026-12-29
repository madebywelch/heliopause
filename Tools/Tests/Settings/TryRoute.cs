using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // Tries every setting where a player meets it: in the ship, outside, in
    // rain, in flight, in orbit and behind the title. The numbers come from
    // the picture, the mix and the ship itself, never from the setting.
    sealed partial class SettingsRoute
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        Mouse mouse;
        int alarms;

        IEnumerator Try()
        {
            Application.logMessageReceived+=(message,stack,type)=>{ if(type is LogType.Exception or LogType.Error or LogType.Assert) { alarms++; Debug.Log("ROUTE alarm "+message.Split('\n')[0]); } };
            mouse=InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            if(Wants("scenes")) yield return Scenes();
            if(Wants("camera")) yield return Views();
            if(Wants("controls")) yield return Controls();
            if(Wants("sound")) yield return Sounds();
            if(Wants("hud")) yield return Hud();
            if(Wants("keys")) yield return Moved();
            if(Wants("odd")) yield return Odd();
            if(Wants("shapes")) yield return Shapes();
            if(Wants("costs")) yield return EachCost();
            Check(alarms==0,$"{alarms} errors in the log during all of it");
        }

        // Unheard, but the mix can still be measured.
        const float Whisper=1e-4f;
        static FlightSettings Fresh() => new(){volume=Whisper,fullscreen=false};

        void Press(params Key[] down) => InputSystem.QueueStateEvent(keys,new KeyboardState(down));
        void Point(Vector2 delta,bool right=false,float wheel=0) =>
            InputSystem.QueueStateEvent(mouse,new MouseState{delta=delta,scroll=new(0,wheel)}.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right,right));

        IEnumerator Tap(Key key)
        {
            Press(key);
            yield return null;
            yield return null;
            Press();
            yield return null;
            yield return null;
        }

        T Look<T>(string field) => (T)typeof(Expedition).GetField(field,Hidden).GetValue(game);

        void Face(float yaw,float pitch)
        {
            typeof(Expedition).GetField("yaw",Hidden).SetValue(game,yaw);
            typeof(Expedition).GetField("pitch",Hidden).SetValue(game,pitch);
        }

        void Stand(Vector3 feet,float yaw)
        {
            var body=game.GetComponent<CharacterController>();
            body.enabled=false;
            game.transform.position=feet;
            body.enabled=true;
            Face(yaw,4);
            game.Feet.Reset();
            Physics.SyncTransforms();
        }

        void Sit(Expedition.Station station) => typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(game,new object[]{station});

        static Vector3 Ground(Vector3 p)
        {
            float best=float.PositiveInfinity;
            var point=p;
            foreach(var hit in Physics.RaycastAll(p+Vector3.up*30,Vector3.down,80,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(hit.collider is MeshCollider && hit.distance<best) { best=hit.distance; point=hit.point; }
            return point;
        }

        IEnumerator Go(string place)
        {
            if(game.Paused) game.SetPaused(false);
            Press();
            Point(default);
            var orbit=typeof(Expedition).GetProperty("InOrbit");
            if(game.InOrbit || game.Hovering && place is not ("flight" or "clouds"))
            {
                if(place!="orbit") orbit.SetValue(game,false);
                game.Local.Park(LandingSite.Current);
                game.StopTurn(LandingSite.Current.Pose);
                yield return For(.5f);
            }
            float side=RenderSettings.sun.transform.forward.x<0 ? 1 : -1;
            switch(place)
            {
                case "ship":
                    Sit(Expedition.Station.Walking);
                    Stand(new Vector3(0,.05f,3),0);
                    break;
                case "outside": case "rain": case "storm":
                    game.weather.DebugPanel.Set(game,place=="rain"?WeatherPreset.Rain:place=="storm"?WeatherPreset.Squall:WeatherPreset.Clear);
                    Sit(Expedition.Station.Walking);
                    Stand(Ground(new Vector3(side*15,0,-4))+Vector3.up*.05f,side*150);
                    yield return For(5);
                    break;
                case "flight": case "clouds":
                    game.weather.DebugPanel.Set(game,place=="clouds"?WeatherPreset.Rain:WeatherPreset.Clear);
                    Sit(Expedition.Station.Helm);
                    if(!game.EngineOn) { game.HelmAction("Engine"); yield return For(DriveResponse.StartSeconds+.5f); }
                    game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,place=="clouds"?1500:400,Vector3.zero);
                    game.StopTurn(Quaternion.Euler(-4,0,0));
                    yield return For(3);
                    break;
                case "orbit":
                    Sit(Expedition.Station.Helm);
                    if(!game.EngineOn) { game.HelmAction("Engine"); yield return For(DriveResponse.StartSeconds+.5f); }
                    const float height=400000;
                    game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,height,Vector3.forward*(float)Math.Sqrt(BinarySystem.Mu(OceanWorld.World)/(OceanWorld.Radius+height)));
                    typeof(Expedition).GetProperty("Path").SetValue(game,game.Local.Exit());
                    orbit.SetValue(game,true);
                    game.StopTurn(Quaternion.Euler(35,0,0));
                    yield return For(3);
                    break;
            }
        }

        // ---- the picture

        static readonly (string id,Action<FlightSettings> set)[] Changes={
            ("low",s=>s.Choose("Low")),("medium",s=>s.Choose("Medium")),("ultra",s=>s.Choose("Ultra")),
            ("brightness-up",s=>s.brightness=30),("brightness-down",s=>s.brightness=-30),
            ("size-50",s=>s.size=.5f),("size-70",s=>s.size=.7f),("size-150",s=>s.size=1.5f),("size-50-soft",s=>{ s.size=.5f; s.enlarge=1; }),
            ("size-50-sharp",s=>{ s.size=.5f; s.sharpness=100; }),("size-50-dull",s=>{ s.size=.5f; s.sharpness=0; }),
            ("edges-off",s=>s.edges=0),("edges-calm",s=>s.edges=2),("shadows-low",s=>s.shadows=0),("shadows-medium",s=>s.shadows=1),("shadows-very",s=>s.shadows=3),
            ("corners-off",s=>s.corners=0),("corners-low",s=>s.corners=1),("reflections-off",s=>s.reflections=false),("clouds-low",s=>s.clouds=0),("clouds-medium",s=>s.clouds=1),
            ("haze-off",s=>s.haze=false),("plants-low",s=>s.plants=0),("plants-medium",s=>s.plants=1),("glow-0",s=>s.glow=0),("glow-200",s=>s.glow=200),
            ("rim-off",s=>s.vignette=false),("grain-100",s=>s.grain=100),("visor-off",s=>s.visor=0),("visor-light",s=>s.visor=1),
            ("sight-red",s=>s.sight=1),("sight-blue",s=>s.sight=2),("view-50",s=>{ s.viewFoot=50; s.viewSeat=45; }),("view-85",s=>{ s.viewFoot=85; s.viewSeat=80; })
        };

        IEnumerator Scenes()
        {
            var best=new Dictionary<string,(float ratio,string place)>();
            string only=Environment.GetEnvironmentVariable("HELIOPAUSE_SETTINGS_PLACE")??"";
            foreach(string place in new[]{"ship","outside","rain","flight","clouds","orbit"})
            {
                if(only.Length>0 && !only.Contains(place)) continue;
                game.Settings=Fresh();
                yield return Go(place);
                hud.enabled=false;
                Time.timeScale=0;
                yield return For(1.5f);
                foreach(var (id,set) in Changes)
                {
                    // Before, changed and before again, so that whatever moves
                    // by itself is known and does not count.
                    Texture2D before=null, changed=null, after=null;
                    yield return Grab(t=>before=t);
                    game.Settings=Fresh();
                    set(game.Settings);
                    Widen();
                    yield return Watch(place,id);
                    yield return For(1.1f);
                    yield return Grab(t=>changed=t);
                    game.Settings=Fresh();
                    Widen();
                    yield return Watch(place,id+" back");
                    yield return For(1.1f);
                    yield return Grab(t=>after=t);
                    var (noise,_)=Compare(before,after);
                    var (mean,part)=Compare(before,changed);
                    float ratio=mean/Mathf.Max(noise,.02f);
                    if(!best.TryGetValue(id,out var known) || ratio>known.ratio) best[id]=(ratio,place);
                    Debug.Log(FormattableString.Invariant($"ROUTE {place} {id}: changes {mean:F2} of 255 in {part:F1} % of the picture, by itself {noise:F2}"));
                    File.WriteAllBytes(Path.Combine(Folder,$"{place}-{id}.jpg"),changed.EncodeToJPG(88));
                    if(id=="low") File.WriteAllBytes(Path.Combine(Folder,$"{place}-high.jpg"),before.EncodeToJPG(88));
                    Destroy(before); Destroy(changed); Destroy(after);
                }
                hud.enabled=true;
                Time.timeScale=1;
            }
            foreach(var (id,(ratio,place)) in best) Check(ratio>2,FormattableString.Invariant($"{id} is seen best in {place}, {ratio:F1} times what moves by itself"));
        }

        void Widen() => game.eyes.fieldOfView=(float)typeof(Expedition).GetProperty("ViewAngle",Hidden).GetValue(game);

        IEnumerator Grab(Action<Texture2D> take)
        {
            yield return new WaitForEndOfFrame();
            take(ScreenCapture.CaptureScreenshotAsTexture());
        }

        static (float mean,float part) Compare(Texture2D one,Texture2D two)
        {
            var a=one.GetPixelData<Color32>(0);
            var b=two.GetPixelData<Color32>(0);
            if(a.Length!=b.Length) return (255,100);
            long sum=0, moved=0;
            for(int i=0;i<a.Length;i++)
            {
                int d=Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);
                sum+=d;
                if(d>12) moved++;
            }
            return (sum/(3f*a.Length),100f*moved/a.Length);
        }

        // The pictures right after a change. One that is unlike both the old
        // and the new is a flash, and a long one is a stall.
        RenderTexture whole, tiny;
        Texture2D cells;
        IEnumerator Watch(string place,string id)
        {
            if(!tiny || whole.width!=Screen.width || whole.height!=Screen.height)
            {
                if(whole) { whole.Release(); tiny.Release(); }
                whole=new RenderTexture(Screen.width,Screen.height,0,RenderTextureFormat.ARGB32){useMipMap=true};
                tiny=new RenderTexture(32,16,0,RenderTextureFormat.ARGB32);
                cells=new Texture2D(32,16,TextureFormat.RGB24,false);
            }
            const int count=14;
            var seen=new byte[count][];
            float slow=0;
            for(int n=0;n<count;n++)
            {
                yield return new WaitForEndOfFrame();
                if(n>0) slow=Mathf.Max(slow,Time.unscaledDeltaTime);
                ScreenCapture.CaptureScreenshotIntoRenderTexture(whole);
                Graphics.Blit(whole,tiny);
                var prior=RenderTexture.active;
                RenderTexture.active=tiny;
                cells.ReadPixels(new Rect(0,0,32,16),0,0,false);
                RenderTexture.active=prior;
                seen[n]=cells.GetRawTextureData();
            }
            float worst=0;
            int when=0;
            for(int n=1;n<count-1;n++)
            {
                float off=0;
                for(int i=0;i<seen[n].Length;i++)
                {
                    int lo=Math.Min(seen[0][i],seen[count-1][i]), hi=Math.Max(seen[0][i],seen[count-1][i]);
                    off+=Math.Max(0,Math.Max(lo-seen[n][i],seen[n][i]-hi));
                }
                off/=seen[n].Length;
                if(off>worst) (worst,when)=(off,n);
            }
            if(worst>6) Debug.Log(FormattableString.Invariant($"ROUTE FLASH {place} {id}: picture {when} is {worst:F1} of 255 away from both"));
            if(slow>.15f) Debug.Log(FormattableString.Invariant($"ROUTE STALL {place} {id}: {slow*1000:F0} ms"));
        }

        // ---- the camera

        IEnumerator Views()
        {
            yield return Go("outside");
            foreach(var (value,id) in new[]{(50f,"viewFoot"),(85f,"viewFoot")})
            {
                game.Settings=Fresh();
                game.Settings.viewFoot=value;
                yield return For(1.5f);
                Check(Mathf.Abs(game.eyes.fieldOfView-value)<.2f,$"{id} {value} gives {game.eyes.fieldOfView:F1} on foot");
            }
            float Reach(List<float> values) { float lo=float.MaxValue, hi=float.MinValue; foreach(float v in values) { lo=Mathf.Min(lo,v); hi=Mathf.Max(hi,v); } return hi-lo; }
            var sway=new float[2];
            var from=game.transform.position;
            for(int i=0;i<2;i++)
            {
                game.Settings=Fresh();
                game.Settings.bob=i*100;
                Stand(from,i*180);
                yield return For(.6f);
                Press(Key.W);
                var across=new List<float>();
                for(float end=Time.time+4,start=Time.time+1;Time.time<end;)
                {
                    if(Time.time>start) across.Add(game.eyes.transform.localPosition.x);
                    yield return null;
                }
                Press();
                sway[i]=Reach(across)*1000;
            }
            Check(sway[0]<.01f && sway[1]>4,FormattableString.Invariant($"head movement 0 sways {sway[0]:F2} mm and 100 sways {sway[1]:F2} mm while walking"));
            // How much detail is left across the picture in the middle of a turn.
            var peak=new float[2];
            var detail=new float[3];
            // The third turn has a blur far stronger than the setting allows,
            // so that a blur nobody can see is known from one that is not drawn.
            Volume strong=null;
            for(int i=0;i<3;i++)
            {
                game.Settings=Fresh();
                game.Settings.blur=Mathf.Min(i,1)*100;
                if(i==2)
                {
                    strong=new GameObject("Strong blur").AddComponent<Volume>();
                    strong.isGlobal=true;
                    strong.priority=1000;
                    if(GameObject.Find("Exposure") is {} film) strong.gameObject.layer=film.layer;
                    var most=strong.profile.Add<MotionBlur>();
                    most.intensity.Override(1);
                    most.clamp.Override(.2f);
                }
                hud.enabled=false;
                Face(0,4);
                yield return For(1);
                // Step by angle, so that both turns look at the same three places.
                for(int step=1;step<=60;step++)
                {
                    Face(step*6,4);
                    yield return new WaitForEndOfFrame();
                    if(i<2) peak[i]=Mathf.Max(peak[i],VolumeManager.instance.stack.GetComponent<MotionBlur>().intensity.value);
                    if(step is not (20 or 35 or 50)) continue;
                    var shot=ScreenCapture.CaptureScreenshotAsTexture();
                    var p=shot.GetPixelData<Color32>(0);
                    double sum=0;
                    for(int n=0;n<p.Length-1;n++) sum+=Math.Abs(p[n].g-p[n+1].g);
                    detail[i]+=(float)(sum/p.Length);
                    Debug.Log(FormattableString.Invariant($"ROUTE turn {i} step {step}: blur {VolumeManager.instance.stack.GetComponent<MotionBlur>().intensity.value:F2}, {Time.unscaledDeltaTime*1000:F0} ms, heading {game.eyes.transform.eulerAngles.y:F0}"));
                    if(step==35) File.WriteAllBytes(Path.Combine(Folder,$"turn-blur-{i*100}.png"),shot.EncodeToPNG());
                    Destroy(shot);
                }
                hud.enabled=true;
            }
            Destroy(strong.gameObject);
            Check(peak[0]==0 && peak[1]>.2f && detail[1]<detail[0]*.9f,FormattableString.Invariant(
                $"motion blur 0 stays {peak[0]:F2} and 100 reaches {peak[1]:F2} in a quick turn, with {detail[0]:F1} and {detail[1]:F1} of detail left"));
            yield return Lightning();
            yield return Ride();
            yield return Go("flight");
            foreach(int level in new[]{0,1,5})
            {
                game.Settings=Fresh();
                game.Settings.viewSeat=FlightSettings.SeatViews[level];
                yield return For(1.5f);
                Check(level==0 || Mathf.Abs(game.eyes.fieldOfView-game.Settings.viewSeat)<.3f,$"view at the helm {(level==0?"Automatic":game.Settings.viewSeat.ToString())} gives {game.eyes.fieldOfView:F1}");
                yield return Shot("helm-view-"+level);
            }
            game.Settings=Fresh();
        }

        IEnumerator Lightning()
        {
            yield return Go("storm");
            // The brightest flash the storm throws in a while. The sun lamp
            // carries it, and the air says how strong it really is.
            foreach(int level in new[]{1,0})
            {
                game.Settings=Fresh();
                game.Settings.flashes=level;
                float bright=0, calm=float.MaxValue, real=0;
                for(float end=Time.time+45;Time.time<end;)
                {
                    float flash=game.weather.LocalAir.Flash, lamp=game.weather.daylight.intensity;
                    if(flash>real) (real,bright)=(flash,lamp);
                    if(flash<.01f) calm=Mathf.Min(calm,lamp);
                    yield return null;
                }
                Debug.Log(FormattableString.Invariant($"ROUTE lightning {(level==1?"Full":"Soft")}: a flash of {real:F2} lifts the light by {bright-calm:F2}, {(bright-calm)/Mathf.Max(real,.01f):F2} for each"));
                if(real>.1f) Check(Mathf.Abs((bright-calm)/real-(level==1?3:.75f))<.6f,$"lightning {(level==1?"Full":"Soft")} is as strong as it should be");
                else Debug.Log("ROUTE NOT PROVEN: no flash in 45 seconds");
            }
            game.Settings=Fresh();
        }

        IEnumerator Mount()
        {
            var trike=game.Trike;
            yield return Go("outside");
            float best=0, course=0;
            var from=Vector3.zero;
            foreach(float side in new[]{17f,-17})
            for(int turn=0;turn<360;turn+=10)
            {
                var start=Ground(new Vector3(side,0,-6));
                var ahead=Quaternion.Euler(0,turn,0)*Vector3.forward;
                float run=1, last=start.y;
                for(;run<90;run++)
                {
                    var p=Ground(start+ahead*run);
                    if(p.y+game.Local.Position.y<1 || Mathf.Abs(p.y-last)>.4f || Mathf.Abs(p.x)<9 && Mathf.Abs(p.z)<28 ||
                        Physics.CheckSphere(p+Vector3.up*1.6f,.9f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) break;
                    last=p.y;
                }
                if(run>best) (best,course,from)=(run,turn,start);
            }
            var root=trike.Root;
            root.SetPositionAndRotation(from+Vector3.up*.02f,Quaternion.Euler(0,course,0));
            trike.Model.Springs.Forget();
            Stand(from-root.right*1.2f+Vector3.up*.05f,course+90);
            game.eyes.transform.rotation=Quaternion.LookRotation(root.position+Vector3.up*.6f-game.eyes.transform.position);
            Physics.SyncTransforms();
            game.Mount(trike);
            Check(trike.Riding,"the trike lets its driver on");
            yield return For(.7f);
        }

        IEnumerator Ride()
        {
            if(game.Trike is not {Available:true} trike) { Debug.Log("ROUTE no trike aboard, try HELIOPAUSE_SHIP=Sounder"); yield break; }
            yield return Mount();
            var (from,course)=(trike.Root.position,trike.Root.eulerAngles.y);
            var root=trike.Root;
            var tilt=new float[2];
            var heave=new float[2];
            for(int i=0;i<2;i++)
            {
                game.Settings=Fresh();
                game.Settings.ride=i*100;
                root.SetPositionAndRotation(from,Quaternion.Euler(0,course,0));
                trike.Model.Springs.Forget();
                yield return For(.7f);
                if(!trike.Powered) yield return Tap(Key.I);
                Press(Key.W);
                for(float end=Time.time+5,start=Time.time+.5f;Time.time<end;)
                {
                    yield return null;
                    if(Time.time<start) continue;
                    // How far the eye leans away from the frame of the trike.
                    tilt[i]=Mathf.Max(tilt[i],Vector3.Angle(game.eyes.transform.up,root.up));
                    var local=root.InverseTransformPoint(game.eyes.transform.position)-trike.Model.Body.localPosition;
                    heave[i]=Mathf.Max(heave[i],Mathf.Abs(local.y-1.636f));
                }
                Press(Key.Space);
                yield return For(1.5f);
                Press();
            }
            Debug.Log(FormattableString.Invariant($"ROUTE trike movement 0 leans {tilt[0]:F2} degrees and heaves {heave[0]*1000:F1} mm, 100 leans {tilt[1]:F2} and heaves {heave[1]*1000:F1}"));
            Check(heave[0]<heave[1]*.5f,"trike movement at zero is calmer than at full");
            yield return For(1);
            // Looking around on the trike, and its closer look by one click.
            game.Settings=Fresh();
            game.Settings.zoomToggle=true;
            Point(default,true); yield return null; yield return null; Point(default);
            yield return For(1);
            Check(game.eyes.fieldOfView<35,$"one click looks closer on the trike, {game.eyes.fieldOfView:F0} degrees");
            Point(default,true); yield return null; yield return null; Point(default);
            yield return For(1);
            Check(game.eyes.fieldOfView>60,$"and another click ends it, {game.eyes.fieldOfView:F0} degrees");
            game.Settings=Fresh();
            yield return Tap(Key.F);
            yield return For(1);
            Sit(Expedition.Station.Walking);
        }

        // ---- the controls, by a mouse and a keyboard that exist only here

        IEnumerator Controls()
        {
            yield return Go("outside");
            var turned=new float[2];
            foreach(var (i,speed) in new[]{(0,.05f),(1,.65f)})
            {
                game.Settings=Fresh();
                game.Settings.look=speed;
                Face(0,0);
                for(int n=0;n<10;n++) { Point(new(6,0)); yield return null; }
                Point(default);
                yield return null;
                yield return null;
                turned[i]=Look<float>("yaw");
            }
            Check(turned[0]>1 && turned[1]>turned[0]*8,FormattableString.Invariant($"the same push of the mouse turns {turned[0]:F1} degrees at the slowest look speed and {turned[1]:F1} at the fastest"));
            foreach(bool flip in new[]{false,true})
            {
                game.Settings=Fresh();
                game.Settings.lookInverted=flip;
                Face(0,0);
                for(int n=0;n<8;n++) { Point(new(0,8)); yield return null; }
                Point(default);
                yield return null;
                yield return null;
                float up=-Look<float>("pitch");
                Check(flip?up<-2:up>2,FormattableString.Invariant($"mouse forward on foot looks {(up>0?"up":"down")} by {Mathf.Abs(up):F0} degrees with the flip {(flip?"on":"off")}"));
            }
            var from=game.transform.position;
            var way=new float[4];
            for(int i=0;i<4;i++)
            {
                // Walk, hold to run, press once to run, and press once after a stop.
                game.Settings=Fresh();
                game.Settings.runToggle=i>=2;
                Stand(from,90);
                yield return For(.8f);
                if(i==1) Press(Key.W,Key.LeftShift);
                else if(i==2) { Press(Key.W); yield return For(.2f); Press(Key.W,Key.LeftShift); yield return For(.1f); Press(Key.W); }
                else if(i==3) { Press(Key.W); yield return For(.1f); Press(Key.W,Key.LeftShift); yield return For(.1f); Press(Key.W); yield return For(.3f); Press(); yield return For(.5f); Press(Key.W); }
                else Press(Key.W);
                yield return For(.6f);
                var start=game.transform.position;
                float began=Time.time;
                yield return For(1.5f);
                way[i]=Vector3.ProjectOnPlane(game.transform.position-start,Vector3.up).magnitude/(Time.time-began);
                Press();
                yield return For(.3f);
            }
            Check(way[1]>way[0]*1.3f && Mathf.Abs(way[2]-way[1])<way[1]*.15f && Mathf.Abs(way[3]-way[0])<way[0]*.15f,
                FormattableString.Invariant($"walking {way[0]:F1}, held run {way[1]:F1}, run by one press {way[2]:F1}, and after a stop {way[3]:F1} m/s"));
            foreach(bool once in new[]{false,true})
            {
                game.Settings=Fresh();
                game.Settings.crouchToggle=once;
                Press(Key.LeftCtrl);
                yield return For(.8f);
                bool down=game.Feet.Crouched;
                Press();
                yield return For(.8f);
                bool after=game.Feet.Crouched;
                if(once) { Press(Key.LeftCtrl); yield return For(.1f); Press(); yield return For(.8f); }
                Check(down && after==once && !game.Feet.Crouched,$"crouch {(once?"by one press stays down and a second press gets up":"lasts while it is held")}");
            }
            foreach(bool once in new[]{false,true})
            {
                game.Settings=Fresh();
                game.Settings.zoomToggle=once;
                Point(default,true);
                yield return For(.6f);
                float near=game.eyes.fieldOfView;
                Point(default);
                yield return For(.8f);
                float after=game.eyes.fieldOfView;
                if(once) { Point(default,true); yield return null; yield return null; Point(default); yield return For(.8f); }
                Check(near<55 && (once?after<55:after>60) && game.eyes.fieldOfView>60,$"closer look {(once?"by one click stays and a second click ends it":"lasts while it is held")}, {near:F0} and {after:F0} degrees");
            }

            yield return Go("flight");
            foreach(bool flip in new[]{false,true})
            {
                game.Settings=Fresh();
                game.Settings.inverted=flip;
                game.StopTurn(Quaternion.identity);
                for(int n=0;n<25;n++) { Point(new(0,6)); yield return null; }
                float nose=-game.Attitude.y;
                Point(default);
                Check(flip?nose<-1:nose>1,FormattableString.Invariant($"mouse forward in flight turns the nose {(nose>0?"up":"down")} by {Mathf.Abs(nose):F0} degrees with the flip {(flip?"on":"off")}"));
                game.StopTurn(Quaternion.identity);
                yield return For(1);
            }
            foreach(bool steer in new[]{true,false})
            {
                game.Settings=Fresh();
                game.Settings.steer=steer;
                game.StopTurn(Quaternion.identity);
                Face(0,.6f);
                for(int n=0;n<25;n++) { Point(new(6,0)); yield return null; }
                float ship=Mathf.Abs(game.Attitude.x), head=Mathf.Abs(Mathf.DeltaAngle(0,Look<float>("yaw")));
                Point(default);
                Check(steer?ship>1 && head<2:ship<.5f && head>5,FormattableString.Invariant($"mouse at the helm with steering {(steer?"on":"off")} turns the ship {ship:F1} and the head {head:F1} degrees"));
                game.StopTurn(Quaternion.identity);
                Face(0,.6f);
                yield return For(1);
            }
            var answer=new float[2];
            foreach(var (i,strength) in new[]{(0,.35f),(1,1.8f)})
            {
                game.Settings=Fresh();
                game.Settings.steering=strength;
                game.StopTurn(Quaternion.identity);
                Press(Key.RightArrow);
                yield return For(1);
                answer[i]=Mathf.Abs(game.Attitude.x);
                Press();
                game.StopTurn(Quaternion.identity);
                yield return For(1);
            }
            Check(answer[1]>answer[0]*2,FormattableString.Invariant($"one second on the arrow turns {answer[0]:F1} degrees at the weakest steering and {answer[1]:F1} at the strongest"));
            foreach(bool flip in new[]{false,true})
            {
                game.Settings=Fresh();
                game.Settings.wheelInverted=flip;
                game.SetLimiter(.5f);
                Point(default,false,1);
                yield return null;
                yield return null;
                Point(default);
                yield return null;
                Check(flip?game.Limiter<.5f:game.Limiter>.5f,$"the wheel forward moves the speed limit from 0.50 to {game.Limiter:F2} with the flip {(flip?"on":"off")}");
            }
            game.SetLimiter(1);
            game.Settings=Fresh();
        }

        // ---- the sound

        bool mixing;
        List<float> levels;

        // The mix has to be fetched every frame, or no clip moves on.
        void LateUpdate()
        {
            if(!mixing) return;
            int n=AudioRenderer.GetSampleCountForCaptureFrame();
            if(n==0) return;
            using var wave=new Unity.Collections.NativeArray<float>(n*(AudioSettings.speakerMode==AudioSpeakerMode.Mono?1:2),Unity.Collections.Allocator.Temp);
            if(!AudioRenderer.Render(wave)) return;
            double sum=0;
            foreach(float v in wave) sum+=v*v;
            levels?.Add((float)Math.Sqrt(sum/wave.Length));
        }

        // The loudest and the usual level of the finished mix.
        IEnumerator Listen(float seconds,Action<float,float> told)
        {
            levels=new();
            yield return For(seconds);
            var heard=levels;
            levels=null;
            heard.Sort();
            if(heard.Count==0) heard.Add(-1);
            told(heard[^1],heard[heard.Count/2]);
        }

        IEnumerator Sounds()
        {
            // The mix goes to this check instead of the speakers.
            mixing=AudioRenderer.Start();
            Check(mixing,"the mix can be measured");
            loud=1;
            Debug.Log($"ROUTE speakers {AudioSettings.speakerMode}, {AudioSettings.outputSampleRate} Hz, driver {AudioSettings.GetConfiguration().dspBufferSize}");
            var fields=new[]{"music","engine","weather","nature","cabin","breath","steps","warnings"};
            FlightSettings Only(string name,float value)
            {
                var s=Fresh();
                foreach(string f in fields) typeof(FlightSettings).GetField(f).SetValue(s,f==name?value:0f);
                return s;
            }
            foreach(var (name,place) in new[]{("cabin","ship"),("weather","storm"),("nature","outside"),("steps","outside"),("breath","outside"),("engine","flight"),("music","orbit"),("warnings","flight")})
            {
                game.Settings=Only("",0);
                yield return Go(place);
                if(name is "steps" or "breath")
                {
                    Stand(Ground(new Vector3(RenderSettings.sun.transform.forward.x<0?15:-15,0,-4))+Vector3.up*.05f,90);
                    Press(Key.W,Key.LeftShift);
                }
                yield return For(name=="breath"?4:2);
                var heard=new (float peak,float usual)[3];
                foreach(var (i,value) in new[]{(0,0f),(1,1f),(2,.25f)})
                {
                    game.Settings=Only(name,value);
                    if(name=="warnings")
                    {
                        // Without its drives the ship cannot save itself.
                        if(game.EngineOn) game.HelmAction("Engine");
                        game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,420,Vector3.zero);
                        yield return For(4);
                        game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,420,new Vector3(0,-75,30));
                    }
                    else yield return For(name=="music"?0:2);
                    if(name=="music" && i==1)
                        for(float end=Time.realtimeSinceStartup+100,level=0;Time.realtimeSinceStartup<end && level<.002f;)
                            yield return Listen(1,(p,u)=>level=p);
                    yield return Listen(name is "warnings" or "steps"?3.5f:4,(p,u)=>heard[i]=(p,u));
                    if(name=="warnings") { game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,420,Vector3.zero); }
                }
                Press();
                Check(heard[0].peak<.0015f && heard[1].peak>.002f && heard[2].peak<heard[1].peak*.75f,FormattableString.Invariant(
                    $"{name} at 0, 25 and 100 % in {place}: loudest {heard[0].peak:F4}, {heard[2].peak:F4}, {heard[1].peak:F4}, usual {heard[0].usual:F4}, {heard[2].usual:F4}, {heard[1].usual:F4}"));
            }
            game.Settings=Fresh();
            yield return Go("ship");
            // A test window stays muted even when the player changes the master volume.
            game.SetPaused(true);
            hud.OpenPage(SettingsTable.Sound);
            foreach(float all in new[]{Whisper,Whisper*2}) { game.Settings.volume=all; yield return null; yield return null; game.Settings.ApplyVolume(); Check(AudioListener.volume==0 && game.Settings.volume==all,"test output stays muted without losing the master setting"); }
            game.Settings=Fresh();
            loud=0;
            mixing=false;
            AudioRenderer.Stop();
            game.SetPaused(false);
        }

        // ---- what is on the screen

        IEnumerator Hud()
        {
            IEnumerator Set(string name,Action<FlightSettings> set)
            {
                game.Settings=Fresh();
                set(game.Settings);
                yield return For(.4f);
                yield return Shot("hud-"+name);
            }
            yield return Go("ship");
            yield return For(5);
            foreach(var (name,set) in new (string,Action<FlightSettings>)[]{("foot",s=>{}),("foot-dot-0",s=>s.dot=0),("foot-dot-1",s=>s.dot=1),("foot-off",s=>s.hud=false),
                ("foot-numbers-0",s=>s.numbers=0),("foot-numbers-1",s=>s.numbers=1),("foot-large",s=>s.text=1),("foot-largest",s=>s.text=2)}) yield return Set(name,set);
            // Something for the markers to point to.
            yield return Go("outside");
            yield return Tap(Key.K);
            yield return Go("flight");
            // Nine hundred metres away, so that the mark lies ahead.
            game.Local.ManualEntry(game.Latitude,game.SurfaceAngle-900/OceanWorld.Radius,300,Vector3.zero);
            yield return For(5);
            foreach(var (name,set) in new (string,Action<FlightSettings>)[]{("helm",s=>{}),("helm-speed",s=>s.speedStrip=true),("helm-dot-0",s=>s.dot=0),("helm-markers-0",s=>s.markers=false),
                ("helm-celsius",s=>s.celsius=true),("helm-off",s=>s.hud=false),("helm-largest",s=>{ s.text=2; s.speedStrip=true; }),("helm-sight-1",s=>s.sight=1)}) yield return Set(name,set);
            // The hint to somebody who only boosts.
            foreach(bool hints in new[]{true,false})
            {
                game.Settings=Fresh();
                game.Settings.hints=hints;
                yield return For(4);
                Press(Key.LeftShift);
                yield return For(1.2f);
                string said=game.Message;
                Press();
                Check(said.Contains("SHIFT ONLY")==hints,$"hints {(hints?"on":"off")} say \"{said}\"");
                yield return For(3);
            }
            // Without its drives the ship cannot save itself.
            game.HelmAction("Engine");
            foreach(var (name,volume) in new[]{("captions",.85f),("captions-muted",0f)})
            {
                game.Settings=Fresh();
                game.Settings.captions=true;
                game.Settings.warnings=volume;
                game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,420,Vector3.zero);
                yield return For(4);
                game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,420,new Vector3(0,-75,30));
                for(float end=Time.time+3;Time.time<end && game.Warning.Text.Length==0;) yield return null;
                Check(game.Warning.Text.Length>0,$"the ship warns of the ground, {game.Warning.Text}");
                ScreenCapture.CaptureScreenshot(Path.Combine(Folder,"hud-"+name+".png"));
                yield return For(.5f);
                game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,420,Vector3.zero);
            }
            yield return Go("outside");
            yield return Set("outside-off",s=>s.hud=false);
            yield return Set("outside-largest",s=>s.text=2);
            game.Settings=Fresh();
        }

        // ---- the keys: all moved at once, then each one tried by what it does

        static readonly Key[] spare={Key.F5,Key.F6,Key.F7,Key.F8,Key.F9,Key.F10,Key.F11,Key.F12,Key.Insert,Key.Home,Key.End,Key.PageUp,Key.PageDown,Key.Delete,
                Key.Comma,Key.Period,Key.Slash,Key.Semicolon,Key.Quote,Key.LeftBracket,Key.RightBracket,Key.Backslash,Key.Minus,Key.Equals,Key.Backquote,Key.Backspace,
                Key.NumpadPlus,Key.NumpadMinus,Key.NumpadDivide,Key.NumpadMultiply,Key.NumpadPeriod,Key.NumpadEquals,Key.Numpad9,Key.Numpad0,Key.RightShift,Key.RightCtrl,Key.RightAlt};

        void MoveAll()
        {
            var used=new Dictionary<KeyMap.Place,int>();
            for(int i=0;i<KeyMap.Deeds.Length;i++)
            {
                var place=KeyMap.Deeds[i].Place;
                int n=used.TryGetValue(place,out int k)?k:0;
                used[place]=n+1;
                if(KeyMap.Assign(game.Settings,i,place==KeyMap.Place.Everywhere?spare[^(n+1)]:spare[n]) is {} why) Check(false,KeyMap.Deeds[i].Id+" "+why);
            }
            // The real way: written, read back and in force again.
            game.Settings=FlightSettings.Parse(game.Settings.Write());
            game.Settings.volume=Whisper;
        }

        IEnumerator Reach(Expedition.Station seat,KeyMap.Place place)
        {
            int good=0, all=0;
            // With the game standing still, or every key would do its work.
            game.enabled=hud.enabled=game.GetComponent<Snapshots>().enabled=false;
            IEnumerator Down(Key key) { if(key==Key.None) Press(); else Press(key); yield return null; yield return null; }
            for(int i=0;i<KeyMap.Deeds.Length;i++)
            {
                var deed=KeyMap.Deeds[i];
                if(deed.Place!=place && deed.Place!=KeyMap.Place.Everywhere) continue;
                all++;
                yield return Down(KeyMap.Bound(i));
                int down=0;
                foreach(var key in keys.allKeys) if(key!=null && key.isPressed) down++;
                bool right=keys[deed.Normal].isPressed && down==1;
                yield return Down(deed.Normal);
                right&=!keys[deed.Normal].isPressed;
                yield return Down(Key.None);
                if(right) good++; else Check(false,$"{deed.Id} moved to {KeyMap.Bound(i)}");
            }
            game.enabled=hud.enabled=game.GetComponent<Snapshots>().enabled=true;
            yield return For(.3f);
            Check(good==all && game.Seat==seat,$"{good} of {all} moved keys {place} reach the game under their new name only");
        }

        IEnumerator Moved()
        {
            game.Settings=Fresh();
            if(game.Trike is {Available:true})
            {
                yield return Mount();
                MoveAll();
                yield return Reach(Expedition.Station.Riding,KeyMap.Place.Trike);
                yield return Shot("moved-trike");
                game.Settings=Fresh();
                yield return Tap(Key.F);
                yield return For(1);
            }
            yield return Go("ship");
            Check(KeyMap.Assign(game.Settings,0,Key.Escape) is {Length:>0} no && no.Contains("cannot"),"the key that opens the menu cannot be lost: "+KeyMap.Assign(game.Settings,0,Key.Escape));
            MoveAll();
            Key New(string id) => KeyMap.Bound(Array.FindIndex(KeyMap.Deeds,d=>d.Id==id));
            foreach(var (seat,place) in new[]{(Expedition.Station.Walking,KeyMap.Place.Foot),(Expedition.Station.Helm,KeyMap.Place.Helm)})
            {
                Sit(seat);
                yield return For(1);
                yield return Reach(seat,place);
            }

            IEnumerator Does(string id,string what,Func<bool> did,float wait=.4f)
            {
                bool already=did();
                Press(New(id));
                yield return For(wait);
                Press();
                Check(!already && did(),$"{KeyMap.Name(New(id))} now {what}");
                yield return For(.3f);
            }
            yield return Go("ship");
            Stand(new Vector3(0,.05f,3),0);
            var at=game.transform.position;
            yield return Does("foot.ahead","walks forward",()=>game.transform.position.z>at.z+.3f,.7f);
            float back=game.transform.position.z;
            yield return Does("foot.back","walks back",()=>game.transform.position.z<back-.3f,.7f);
            yield return Does("foot.pack","opens the inventory",()=>game.Pack.Open);
            yield return Shot("moved-inventory");
            yield return Does("foot.pack","closes it",()=>!game.Pack.Open);
            Press(New("foot.crouch"));
            yield return For(.8f);
            Check(game.Feet.Crouched,"the new key crouches");
            Press();
            yield return For(.8f);
            yield return Does("all.outside","looks from outside",()=>game.Exterior);
            yield return Does("all.outside","and comes back",()=>!game.Exterior);
            yield return Does("all.map","opens the star map",()=>game.Map.Open);
            yield return Shot("moved-map");
            yield return Does("all.map","closes it",()=>!game.Map.Open);
            Sit(Expedition.Station.Helm);
            yield return For(1);
            if(game.EngineOn) game.HelmAction("Engine");
            yield return Does("ship.engine","starts the engine",()=>game.EngineOn);
            yield return For(DriveResponse.StartSeconds+.5f);
            game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,400,Vector3.zero);
            yield return For(1);
            float high=game.Altitude;
            yield return Does("ship.rise","rises",()=>game.Altitude>high+1,1.5f);
            yield return Does("ship.gear","raises the gear",()=>!game.GearDown);
            if(game.Holding) game.HelmAction("Hover");
            yield return Does("ship.hover","holds the position",()=>game.Holding);
            yield return Does("ship.cruise","cruises",()=>game.Cruising);
            yield return Shot("moved-helm-all");
            // The menu opens with Esc whatever was moved, and its own keys stay.
            yield return Tap(Key.Escape);
            Check(game.Paused,"Esc opens the menu with every key moved");
            hud.OpenPage(SettingsTable.Keys);
            yield return Tap(Key.Tab);
            Check(hud.SettingsPage==SettingsTable.Pages[Array.IndexOf(SettingsTable.Pages,SettingsTable.Keys)+1],"and Tab turns its pages");
            hud.OpenPage(SettingsTable.Keys);
            yield return Shot("moved-all-list");
            for(int i=0;i<KeyMap.Deeds.Length+4;i++) yield return Tap(Key.DownArrow);
            yield return Shot("moved-all-list-end");
            yield return Tap(Key.Escape);
            Check(!game.Paused,"and Esc closes it");
            yield return Does("ship.stand","leaves the helm",()=>game.Seat==Expedition.Station.Walking);
            game.Settings=Fresh();
            yield return For(.5f);
            Check(!KeyMap.Changed,"the old keys are back");
        }

        // ---- combinations nobody thought of

        IEnumerator Odd()
        {
            var random=new System.Random(20261227);
            int bad=0, tried=0;
            foreach(string place in new[]{"ship","outside","storm","clouds","orbit"})
            {
                game.Settings=Fresh();
                yield return Go(place);
                for(int n=0;n<12;n++)
                {
                    var s=new FlightSettings();
                    foreach(var option in SettingsTable.All)
                        if(option.Page is not (SettingsTable.Sound) && option.Id is not ("window" or "windowSize" or "preset" or "vsync" or "frames"))
                            option.Change(s,option.Levels!=null?random.Next(option.Levels.Length):Mathf.Lerp(option.Min,option.Max,(float)random.NextDouble()));
                    string wrote=s.Write();
                    s=FlightSettings.Parse(wrote);
                    if(s.Write()!=wrote) { Check(false,"a mix of settings came back changed: "+wrote); bad++; }
                    s.volume=Whisper;
                    game.Settings=s;
                    tried++;
                    yield return For(.8f);
                    if(n%4==3) { game.SetPaused(true); hud.OpenPage(SettingsTable.Pages[random.Next(SettingsTable.Pages.Length)]); yield return For(.5f); }
                    Texture2D shot=null;
                    yield return Grab(t=>shot=t);
                    var pixels=shot.GetPixelData<Color32>(0);
                    long sum=0, pink=0;
                    for(int i=0;i<pixels.Length;i++) { sum+=pixels[i].r+pixels[i].g+pixels[i].b; if(pixels[i].r>240 && pixels[i].g<30 && pixels[i].b>240) pink++; }
                    float mean=sum/(3f*pixels.Length);
                    bool odd=mean<4 || mean>235 || pink>40;
                    if(odd) { bad++; Debug.Log($"ROUTE ODD {place} {n}: brightness {mean:F0}, {pink} pink points, {wrote}"); }
                    if(odd || n%4==3) File.WriteAllBytes(Path.Combine(Folder,$"odd-{place}-{n}.jpg"),shot.EncodeToJPG(85));
                    Destroy(shot);
                    if(game.Paused) game.SetPaused(false);
                }
            }
            game.Settings=Fresh();
            Check(bad==0,$"{tried} random mixes of all settings draw a picture and come back from the file");
        }

        // ---- windows of every shape, as after a screen was unplugged

        IEnumerator Shapes()
        {
            yield return Go("ship");
            foreach(var (w,h) in new[]{(640,480),(900,900),(1900,500),(700,930),(1280,720)})
            {
                Screen.SetResolution(w,h,FullScreenMode.Windowed);
                yield return For(1.5f);
                Debug.Log($"ROUTE window {Screen.width} x {Screen.height}, asked {w} x {h}");
                foreach(int text in new[]{0,2})
                {
                    game.Settings=Fresh();
                    game.Settings.text=text;
                    game.SetPaused(true);
                    hud.OpenPage(SettingsTable.Display);
                    hud.Do(Instruments.MenuStep.Down);
                    hud.Do(Instruments.MenuStep.Less);
                    yield return Shot($"shape-{w}x{h}-{text}");
                    hud.Do(Instruments.MenuStep.Back);
                    hud.OpenPage(SettingsTable.Graphics);
                    for(int i=0;i<40;i++) hud.Do(Instruments.MenuStep.Down);
                    yield return Shot($"shape-{w}x{h}-{text}-end");
                    game.SetPaused(false);
                    if(text==2) yield return Shot($"shape-{w}x{h}-play");
                }
            }
            // The steps of the size line, on a screen too small for some of them.
            game.Settings=Fresh();
            game.SetPaused(true);
            var size=SettingsTable.Find("windowSize");
            foreach(int way in new[]{1,-1})
            {
                var met=new HashSet<string>();
                for(int i=0;i<5;i++)
                {
                    hud.Change(size,s=>size.Turn(s,way));
                    yield return For(1.5f);
                    met.Add(size.Text(game.Settings));
                    Debug.Log($"ROUTE size line, step {way}: {size.Text(game.Settings)}, level {size.Get(game.Settings)}");
                }
                Check(met.Count>=2,$"the size line moves both ways, {string.Join(", ",met)}");
            }
            game.SetPaused(false);
            Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
            yield return For(2);
        }

        // ---- what each picture setting costs, least against most

        IEnumerator EachCost()
        {
            var latest=new FrameTiming[1];
            foreach(string place in new[]{"ship","rain","flight","orbit"})
            {
                game.Settings=Fresh();
                yield return Go(place);
                Time.timeScale=0;
                var picture=new RenderTexture(2974,1466,32,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                game.eyes.targetTexture=picture;
                foreach(var option in SettingsTable.All)
                {
                    if(option.Page is not (SettingsTable.Graphics or SettingsTable.Comfort) && option.Id is not ("brightness" or "visor") || option.Id is "floor" or "calm" or "text" or "flashes" or "captions" or "motionBlur") continue;
                    if(place=="orbit" && option.Id!="clouds") continue;
                    var times=new[]{new List<double>(),new List<double>()};
                    // Other programs share the chip and only ever add time. Swap often and
                    // believe the quickest pictures of each side.
                    for(int pass=0;pass<40;pass++)
                        for(int i=0;i<2;i++)
                        {
                            var s=Fresh();
                            s.size=option.Id is "enlarge" or "sharpness"?.7f:1;
                            // The two sizes a player would swap between.
                            option.Set(s,option.Id=="size"?i==0?3:6:option.Levels!=null?i*(option.Levels.Length-1):i==0?option.Min:option.Max);
                            s.Revision++;
                            game.Settings=s;
                            yield return For(.08f);
                            for(int n=0;n<8;n++)
                            {
                                FrameTimingManager.CaptureFrameTimings();
                                yield return null;
                                if(pass>0 && FrameTimingManager.GetLatestTimings(1,latest)>0 && latest[0].gpuFrameTime>0) times[i].Add(latest[0].gpuFrameTime);
                            }
                        }
                    foreach(var t in times) t.Sort();
                    double a=times[0][Math.Min(4,times[0].Count-1)], b=times[1][Math.Min(4,times[1].Count-1)];
                    Debug.Log(FormattableString.Invariant($"ROUTE cost {place} {option.Id}: least {a:0.00} ms, most {b:0.00} ms, {100*(b-a)/b:0} % of the picture, says {option.Cost}"));
                }
                game.eyes.targetTexture=null;
                Destroy(picture);
                Time.timeScale=1;
            }
            game.Settings=Fresh();
        }

        // Every value unlike its default, through a real restart.
        void Every(bool first)
        {
            string marker=Path.Combine(Folder,"every.txt");
            const string Prefs="Heliopause.preferences";
            if(first)
            {
                var s=new FlightSettings();
                foreach(var option in SettingsTable.All)
                {
                    if(option.Unsaved || option.Id is "preset" or "calm" or "window") continue;
                    if(option.Levels!=null) option.Change(s,((int)option.Get(s)+1)%option.Levels.Length);
                    else option.Change(s,option.Get(s)==option.Min?option.Max:option.Min);
                }
                s.volume=Whisper;
                KeyMap.Assign(s,Array.FindIndex(KeyMap.Deeds,d=>d.Id=="foot.use"),Key.G);
                s.Save();
                File.WriteAllText(marker,s.Write());
                Debug.Log("PASS every setting written unlike its default");
                return;
            }
            string kept=File.ReadAllText(marker), now=PlayerPrefs.GetString(Prefs,"");
            var back=FlightSettings.Parse(now);
            Check(now==kept && back.Write()==kept,"every setting survives closing the game");
            int same=0;
            foreach(var option in SettingsTable.All)
                if(!option.Unsaved && option.Id is not ("preset" or "calm" or "window") && Mathf.Approximately(option.Get(back),option.Get(new FlightSettings()))) { same++; Debug.Log("ROUTE still at its default: "+option.Id); }
            Check(same==0,"and none of them went back to its default");
            var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            Check(Application.targetFrameRate==90 && AudioSettings.speakerMode==AudioSpeakerMode.Mono && asset.shadowCascadeCount==4 && asset.mainLightShadowmapResolution==8192 && Mathf.Abs(asset.renderScale-.5f)<.01f,
                $"and they are in force: {Application.targetFrameRate} pictures, {AudioSettings.speakerMode}, shadows {asset.mainLightShadowmapResolution}, size {asset.renderScale}, screens {QualitySettings.vSyncCount}");
        }
    }
}
