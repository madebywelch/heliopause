using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.Universal;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // The title picture at fixed moments, every ship, the way in and
    // a run of single frames. HELIOPAUSE_LOOK_VIEWS=title takes the main set, and
    // title-NAME picks from it. Seconds go in a name such as title-at-150.
    // title-other captures the other title plates without changing the flight.
    // title-tour follows a player through the menu and back after a flight, and
    // title-wait-600 leaves it alone for that many seconds.
    public static partial class LookViews
    {
        static IEnumerator Title()
        {
            deadline+=1800;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=false;
            game.enabled=true;
            Time.timeScale=1;
            game.OpenTitle();
            for(int i=0;i<200;i++) yield return Frames(1);
            var view=TitleView.Current;
            if(!view || !view.Drawing) throw new InvalidOperationException("The title drew nothing.");
            foreach(var name in Only.Split(','))
            {
                // The tour leaves another picture behind than it found.
                view=TitleView.Current;
                bool menu=name.EndsWith("-menu"), all=name=="title";
                string part=name.Replace("title-","").Replace("-menu","");
                hud.enabled=menu;
                if(all)
                    foreach(int at in new[]{0,40,80,120}) yield return Moment(view,"title-"+Stamp(at),at);
                else if(part.StartsWith("at-"))
                    foreach(var at in part[3..].Split('-')) yield return Moment(view,"title-"+Stamp(int.Parse(at))+(menu?"-menu":""),int.Parse(at));
                else if(name is "title-fault" or "title-fault-check")
                {
                    // The title survives the scene reloads that retire this coroutine.
                    hud.enabled=true;
                    yield return view.StartCoroutine(Guard(StartFaults(view,name=="title-fault")));
                }
                else if(name=="title-cursor")
                {
                    hud.enabled=true;
                    hud.OpenTitleSettings();
                    hud.OpenPage(SettingsTable.Sound);
                    var ring=Expedition.MakeWindowPointer();
                    hud.captureEnginePointer=point=>
                    {
                        float scale=GUI.matrix.m00;
                        GUI.DrawTexture(new Rect(point-Expedition.PointerCenter/scale,
                            new Vector2(ring.width,ring.height)/scale),ring);
                    };
                    foreach(int width in new[]{1920,2560})
                    {
                        Resize(width,1080);
                        yield return Settle($"title-cursor-{width}");
                    }
                    hud.captureEnginePointer=null;
                    UnityEngine.Object.Destroy(ring);
                    game.TitleSettings=false;
                }
                else if(part=="other")
                {
                    var home=view.Ship;
                    try
                    {
                        for(int i=0;i<WeatherDebug.ShipCount;i++)
                        {
                            var ship=WeatherDebug.Choice(i);
                            if(ship==home) continue;
                            view.Choose(ship);
                            double end=EditorApplication.timeSinceStartup+20;
                            while(view.Ship!=ship && EditorApplication.timeSinceStartup<end) yield return Frames(1);
                            if(view.Ship!=ship) throw new InvalidOperationException($"The title did not load {ship}.");
                            yield return Moment(view,"title-"+ship.Name+(menu?"-menu":""),0);
                        }
                    }
                    finally { view.Choose(home); }
                    yield return Wait(1);
                }
                else if(part=="crew")
                {
                    hud.enabled=true;
                    game.OpenCrew();
                    yield return Settle("title-crew");
                    game.Crew.CloseMenu();
                }
                else if(part=="crew-setup")
                {
                    hud.enabled=true;
                    game.OpenCrew();
                    var session=game.Crew;
                    session.Name="Rowan";
                    session.Address="192.168.1.24";
                    yield return Settle("title-crew-setup");
                    typeof(Instruments).GetField("joinFlight",Instance).SetValue(hud,true);
                    session.Name="Sage";
                    yield return Settle("title-crew-join");
                    session.Address="192.168.124";
                    session.Join();
                    yield return Settle("title-crew-number");
                    session.Address="127.0.0.1";
                    session.Join();
                    // Hold the loopback result until the waiting screen has drawn.
                    var link=typeof(CrewSession).GetField("link",Instance);
                    var dialing=link.GetValue(session);
                    using(var idle=new CrewTransport())
                    {
                        link.SetValue(session,idle);
                        try { yield return Settle("title-crew-waiting"); }
                        finally { link.SetValue(session,dialing); }
                    }
                    while(session.Connecting) yield return Frames(1);
                    yield return Settle("title-crew-absent");
                    session.Address="192.168.1.24";
                    var gone=new CrewEvent(CrewEventKind.Disconnected,0);
                    typeof(CrewSession).GetMethod("Process",Instance).Invoke(session,new object[]{gone});
                    yield return Settle("title-crew-gone");
                    // Replay refusals without installing another build or filling every berth.
                    foreach(var refusal in new[]{CrewRefusal.Build,CrewRefusal.Full})
                    {
                        var packet=CrewWire.Writer(64).Write();
                        packet.Bits((byte)CrewHost.Kind.Refusal,8);
                        int reason=(int)refusal;
                        packet.Int(ref reason,0,255);
                        string build=refusal==CrewRefusal.Build?"0496":Instruments.BuildNumber;
                        packet.Text(ref build,16);
                        typeof(CrewSession).GetMethod("Refused",Instance).Invoke(session,new object[]{packet.Written.ToArray()});
                        yield return Settle(refusal==CrewRefusal.Build?"title-crew-build":"title-crew-full");
                    }
                    typeof(Instruments).GetField("joinFlight",Instance).SetValue(hud,false);
                    game.Crew.CloseMenu();
                }
                else if(part=="scale") yield return TitleScale(view);
                else if(part=="replace")
                {
                    hud.enabled=true;
                    typeof(Instruments).GetField("journey",Instance).SetValue(hud,true);
                    typeof(Instruments).GetField("confirmNew",Instance).SetValue(hud,true);
                    var pad=InputSystem.AddDevice<Gamepad>();
                    yield return TitleList(view,pad,"replace");
                    InputSystem.RemoveDevice(pad);
                    typeof(Instruments).GetField("confirmNew",Instance).SetValue(hud,false);
                }
                else if(part=="list")
                {
                    hud.enabled=true;
                    var pad=InputSystem.AddDevice<Gamepad>();
                    yield return TitleList(view,pad,"fresh");
                    Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",Path.Combine(Folder,"profile"));
                    game.RequestNew();
                    while(game.AtTitle || TitleView.Current) yield return Frames(1);
                    yield return Frames(20);
                    if(!Journey.Available) throw new InvalidOperationException("No saved flight for Continue.");
                    game.OpenTitle();
                    yield return Wait(3);
                    yield return TitleList(TitleView.Current,pad,"saved");
                    InputSystem.RemoveDevice(pad);
                }
                else if(part=="tour") yield return Tour(view,hud);
                else if(part=="still")
                {
                    // What the menu shows on a machine that cannot draw the picture.
                    var lens=view.GetComponent<Camera>();
                    lens.enabled=false;
                    yield return Settle("title-still"+(menu?"-menu":""));
                    lens.enabled=true;
                }
                else if(part.StartsWith("wait-")) yield return Leave(view,hud,float.Parse(part[5..]));
                else if(part=="cost")
                {
                    var lens=view.GetComponent<Camera>();
                    yield return Cost("the picture behind the menu",()=>lens.enabled=true,()=>lens.enabled=false);
                    lens.enabled=true;
                }
                else if(part=="older")
                {
                    hud.enabled=true;
                    yield return TitleNews(view,hud);
                }
                else if(part.StartsWith("clip"))
                {
                    // clip-START-SECONDS-SPEED, fifteen pictures for a second.
                    var n=Array.ConvertAll(part.Split('-')[1..],float.Parse);
                    int count=(int)(n[1]*15/n[2]);
                    for(int i=0;i<count;i++)
                    {
                        view.Clock=n[0]+i*n[2]/15;
                        yield return Frames(1);
                        Save($"clip{n[2]:0}-{i:0000}");
                    }
                }
                else if(part=="start")
                {
                    hud.enabled=true;
                    view.Clock=0;
                    yield return Frames(20);
                    game.RequestNew();
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    for(int i=0;TitleView.Current && clock.Elapsed.TotalSeconds<90;i++)
                    {
                        yield return Frames(1);
                        if(i%6==0) Save($"title-start-{i:000}");
                    }
                    yield return Frames(20);
                    Save("title-start-aboard");
                    if(!game) game=UnityEngine.Object.FindAnyObjectByType<Expedition>();
                    Debug.Log($"LOOK start handed over after {clock.Elapsed.TotalSeconds:F2} s, title {game.AtTitle} eyes {game.eyes.enabled} ship {game.Hull}");
                    if(game.AtTitle || !game.eyes.enabled) throw new InvalidOperationException("The session did not start.");
                }
            }
        }

        static IEnumerator StartFaults(TitleView title,bool pictures)
        {
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT")!=Path.Combine(Folder,"profile"))
                throw new InvalidOperationException("Use the isolated title profile.");
            var driver=title.gameObject.AddComponent<FailedStart>();
            driver.Pad=HomeViews.DualSense();
            const string brief="The ship could not be loaded.";
            const string full="The game could not finish preparing the landing site because the files for the ground and plants were unavailable. "+
                "Check that the drive where you installed the game is connected and has space available, then open the launcher to check the installation.";
            int loads=0;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded+=(_,_)=>loads++;
            IEnumerator WaitForAction()
            {
                // The fade uses unscaled time. Wait for a fresh button and a
                // fully opaque repaint before reading the picture or clicking.
                double end=EditorApplication.timeSinceStartup+15;
                while(!title.Listed || title.Shown<.5f || title.ReturnBox.height==0)
                {
                    if(EditorApplication.timeSinceStartup>end)
                        throw new InvalidOperationException($"No return action: loading={title.Loading} listed={title.Listed} shown={title.Shown} box={title.ReturnBox}");
                    yield return Frames(1);
                }
                yield return Frames(2);
            }
            foreach(bool owned in new[]{true,false})
            foreach(string action in new[]{"mouse","esc","circle"})
            {
                bool pad=action=="circle", detailed=owned!=pad;
                int width=owned?1920:2560;
                Resize(width,1080);
                int before=loads;
                game.FailStart(owned,detailed?full:brief);
                yield return Frames(3);
                driver.Send(pad?"pad":"move");
                yield return Frames(2);
                driver.Send("");
                yield return WaitForAction();
                var box=title.ReturnBox;
                if(!title.Listed || title.ReturnPad!=pad || box.height!=46 || box.yMax>800 ||
                    detailed && box.y<800*.335f-62+52+110)
                    throw new InvalidOperationException($"Bad return action {owned} {action} pad={title.ReturnPad} {box}");
                if(pictures && action!="esc") Save($"title-fault-{width}-{(pad?"circle":"mouse")}");
                driver.Send(action);
                yield return Frames(3);
                driver.Send("");
                yield return Frames(30);
                if(!game) game=UnityEngine.Object.FindAnyObjectByType<Expedition>();
                if(!game || !game.AtTitle || game.TitleSettings || game.Boarding || title.Loading ||
                    WayIn.Carried!=null || loads!=before+(owned?0:1))
                    throw new InvalidOperationException($"Did not return once from {owned} {action}, loads {loads-before}");
                Debug.Log($"LOOK returned once, owner {owned}, {action}");
            }
            game.FailStart(true,brief);
            yield return WaitForAction();
            title.Cut();
            foreach(string action in new[]{"mouse","esc","circle"})
            {
                driver.Send(action);
                yield return Frames(3);
                driver.Send("");
                yield return Frames(2);
                if(!title.Cutting || !game.Boarding) throw new InvalidOperationException("Returned through black with "+action);
            }
            Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
            EditorApplication.Exit(failed?1:0);
        }

        static IEnumerator TitleNews(TitleView picture,Instruments hud)
        {
            var news=game.GetComponent<WhatsNew>();
            var pad=InputSystem.AddDevice<Gamepad>();
            var desk=ScriptableObject.CreateInstance<ReviewDesk>();
            var menu=typeof(Instruments).GetMethod("Menu",Instance);
            var source=typeof(WhatsNew).GetField("builds",Instance);
            var original=source.GetValue(news);
            var builds=WhatsNew.Read(WhatsNew.Source);
            void CheckPage(bool ok,string message)
            {
                if(!ok) throw new InvalidOperationException("What is new: "+message);
            }

            IEnumerator Turn(string device,bool forward)
            {
                if(device=="keys") yield return Tap(forward?Key.PageDown:Key.PageUp);
                else if(device=="pad")
                {
                    var button=forward?GamepadButton.RightShoulder:GamepadButton.LeftShoulder;
                    InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(button));
                    InputSystem.Update();
                    yield return Frames(2);
                    InputSystem.QueueStateEvent(pad,new GamepadState());
                    InputSystem.Update();
                }
                else
                {
                    var target=game.Hands.TitleTarget(forward?"Next":"Previous");
                    CheckPage(target.width>0,"missing mouse target");
                    Vector2 at=target.center;
                    at.y=Screen.height-at.y;
                    at*=800f/Screen.height;
                    foreach(var type in new[]{EventType.MouseDown,EventType.MouseUp})
                        desk.SendEvent(new Event{type=type,button=0,clickCount=1,mousePosition=at});
                }
                yield return Frames(3);
            }

            try
            {
                // Use real release notes, with a long first build and two short ones.
                CheckPage(builds.Count>=3,"need three builds");
                for(int i=1;i<3;i++) builds[i].lines.RemoveRange(1,builds[i].lines.Count-1);
                if(builds[0].lines.Count<15)
                    foreach(var entry in WhatsNew.Read(WhatsNew.Source).GetRange(1,2)) builds[0].lines.AddRange(entry.lines);
                source.SetValue(news,builds);
                Resize(1920,1080);
                yield return Frames(12);
                yield return Tap(Key.Y);
                yield return Frames(4);
                CheckPage(news.Latest && news.HasNext && news.CurrentPage.end<builds[0].lines.Count,"first build did not wrap");
                yield return Moment(picture,"title-latest",40);

                // In batch mode the game view drops mouse events. Send the same
                // clicks to the title menu in an editor window at its logical size.
                desk.position=new Rect(0,0,640,800);
                desk.Draw=()=>
                {
                    if(Event.current.type is EventType.MouseDown or EventType.MouseUp) menu.Invoke(hud,new object[]{91f,800f});
                };
                desk.ShowUtility();
                yield return Frames(3);
                foreach(string device in new[]{"mouse","keys","pad"})
                {
                    var history=new System.Collections.Generic.Stack<(int build,int first,int end)>();
                    while(news.CurrentPage.build==0)
                    {
                        var before=news.CurrentPage;
                        history.Push(before);
                        yield return Turn(device,true);
                        var after=news.CurrentPage;
                        CheckPage(after.build==0 ? after.first==before.end && after.end>after.first :
                            before.end==builds[0].lines.Count && after.build==1 && after.first==0,device+" skipped a change");
                    }
                    if(device!="keys") yield return Moment(picture,"title-older-"+device,40);
                    while(history.Count>0)
                    {
                        yield return Turn(device,false);
                        CheckPage(news.CurrentPage==history.Pop(),device+" did not restore the same changes");
                        if(history.Count==1 && device!="keys")
                        {
                            Resize(2560,1080);
                            yield return Moment(picture,"title-previous-wide-"+device,40);
                        }
                    }
                    Resize(1920,1080);
                    yield return Frames(12);
                }
                yield return Turn("keys",true);
                var anchor=news.CurrentPage;
                Resize(1280,1080);
                yield return Frames(12);
                var resized=news.CurrentPage;
                CheckPage(resized.build==anchor.build && resized.first<=anchor.first && resized.end>anchor.first,"resize lost the current change");
                Resize(1920,1080);
                yield return Frames(12);
                CheckPage(news.CurrentPage==anchor,"resizing back changed the page");
                yield return Tap(Key.Escape);
                yield return Frames(3);
                CheckPage(!game.Hands.TitleAsks,"Back did not leave the reader");

                source.SetValue(news,WhatsNew.Read(Instruments.BuildNumber+"\n- One change"));
                yield return Tap(Key.Y);
                yield return Frames(4);
                CheckPage(news.Latest && !news.HasNext && game.Hands.TitleTarget("Next").width==0 &&
                    game.Hands.TitleTarget("Previous").width==0,"a single page offered a page turn");
                yield return Tap(Key.Escape);
            }
            finally
            {
                source.SetValue(news,original);
                desk.Close();
                InputSystem.RemoveDevice(pad);
            }
        }

        static IEnumerator TitleList(TitleView picture,Gamepad pad,string profile)
        {
            foreach(int width in new[]{1920,2560})
            {
                Resize(width,1080);
                yield return Frames(12);
                InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(10,10),delta=new Vector2(100,100) });
                InputSystem.Update();
                yield return Moment(picture,$"title-{profile}-{width}-mouse",40);
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.DpadDown));
                InputSystem.Update();
                yield return Frames(2);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Moment(picture,$"title-{profile}-{width}-pad",40);
            }
        }

        // Keep the same composition as the player changes picture size.
        static IEnumerator TitleScale(TitleView view)
        {
            Resize(1280,800);
            while(view.Shown<1.3f) yield return Frames(1);
            var pipeline=UniversalRenderPipeline.asset;
            var settings=new FlightSettings();
            Color32[] reference=null;
            float worst=0;
            try
            {
                foreach(var (name,size,filter) in new[]{("full",1f,0),("half",.5f,0),("soft",.5f,1),("large",1.5f,0),("automatic",0f,0)})
                {
                    (settings.size,settings.enlarge)=(size,filter);
                    RenderScale.Choose(pipeline,settings);
                    for(int i=0;i<10;i++) { view.Clock=10; yield return Frames(1); }
                    string label="title-scale-"+name;
                    Save(label);
                    var image=new Texture2D(2,2);
                    image.LoadImage(File.ReadAllBytes(Path.Combine(Folder,label+".png")));
                    var pixels=image.GetPixels32();
                    UnityEngine.Object.Destroy(image);
                    reference??=pixels;
                    long delta=0;
                    for(int i=0;i<pixels.Length;i++)
                    {
                        var a=reference[i];
                        var b=pixels[i];
                        delta+=Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b);
                    }
                    float error=(float)delta/(3*pixels.Length);
                    Debug.Log($"LOOK {label} {view.Ship.Name} scale={pipeline.renderScale} mean channel difference={error:F2}");
                    worst=Mathf.Max(worst,error);
                }
            }
            finally { RenderScale.Choose(pipeline,game.Settings); }
            // A reduced image softens the sand. A crop also moves the sky and hull.
            if(worst>12) throw new InvalidOperationException($"Title changed framing with picture size ({worst:F2}).");
        }

        // Small and very wide windows, both other screens, a
        // menu nobody touches, and the menu after a flight. Continue needs a fresh
        // scene, which ends this run. perf.py goes that way with CONTINUE=1.
        static IEnumerator Tour(TitleView view,Instruments hud)
        {
            hud.enabled=true;
            deadline+=1800;
            foreach(var size in new[]{(1024,640),(1024,768),(1280,800),(2560,1080),(3840,1080),(1920,1080)})
            {
                Resize(size.Item1,size.Item2);
                view.Clock=0;
                yield return Settle($"title-size-{size.Item1}x{size.Item2}");
            }
            game.TitleSettings=true;
            yield return Settle("title-settings");
            game.TitleSettings=false;
            var titleShip=game.PreviewShip;
            game.OpenCrew();
            yield return Settle("title-crew");
            game.Crew.CloseMenu();
            if(game.PreviewShip!=titleShip || view.Ship!=titleShip)
                throw new InvalidOperationException("The title changed ships after opening the crew menu.");
            var idle=typeof(TitleView).GetField("idle",Instance);
            idle.SetValue(view,44f);
            yield return Wait(5);
            Save("title-rest");
            idle.SetValue(view,0f);
            yield return Wait(.5);
            Save("title-woken");
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",Path.Combine(Folder,"profile"));
            game.RequestNew();
            var clock=System.Diagnostics.Stopwatch.StartNew();
            while((game.AtTitle || TitleView.Current) && clock.Elapsed.TotalSeconds<240) yield return Frames(1);
            if(game.AtTitle || TitleView.Current || !game.eyes.enabled || game.JourneyError!=null)
                throw new InvalidOperationException("The flight did not begin. "+game.JourneyError);
            Debug.Log($"LOOK aboard after {clock.Elapsed.TotalSeconds:F1} s");
            yield return Frames(20);
            Save("title-first-flight");
            game.OpenTitle();
            yield return Wait(3);
            Save("title-return");
            typeof(Instruments).GetField("confirmNew",Instance).SetValue(hud,true);
            yield return Frames(4);
            Save("title-replace");
            typeof(Instruments).GetField("confirmNew",Instance).SetValue(hud,false);
        }

        // Real seconds, with what the title holds in memory each minute.
        static IEnumerator Leave(TitleView view,Instruments hud,float seconds)
        {
            hud.enabled=true;
            deadline+=seconds;
            view.Clock=0;
            for(int minute=0;minute*60<=seconds;minute++)
            {
                GC.Collect();
                Debug.Log(FormattableString.Invariant($"LOOK waited {minute} min, managed {GC.GetTotalMemory(true)/1048576f:F1} MB, all {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()/1048576f:F0} MB, clock {view.Clock:F0} s, stands {typeof(Expedition).GetProperty("SiteStands",Instance).GetValue(game)}"));
                Save($"title-waited-{minute:00}m");
                if((minute+1)*60<=seconds) yield return Wait(60);
            }
        }

        // Give the Game view a size of its own and choose it.
        static void Resize(int width,int height)
        {
            var kind=Type.GetType("UnityEditor.GameViewSizeType,UnityEditor");
            var sizes=Type.GetType("UnityEditor.GameViewSizes,UnityEditor");
            var instance=typeof(ScriptableSingleton<>).MakeGenericType(sizes).GetProperty("instance",Static).GetValue(null);
            var group=sizes.GetProperty("currentGroup",Instance).GetValue(instance);
            var size=Activator.CreateInstance(Type.GetType("UnityEditor.GameViewSize,UnityEditor"),Enum.Parse(kind,"FixedResolution"),width,height,"Tour");
            group.GetType().GetMethod("AddCustomSize",Instance).Invoke(group,new[]{size});
            view.GetType().GetProperty("selectedSizeIndex",Instance).SetValue(view,(int)group.GetType().GetMethod("GetTotalCount",Instance).Invoke(group,null)-1);
        }

        // The title keeps real time, also while a test draws faster than that.
        static IEnumerator Wait(double seconds)
        {
            for(double end=EditorApplication.timeSinceStartup+seconds;EditorApplication.timeSinceStartup<end;) yield return Frames(1);
        }

        static string Stamp(int seconds) => $"{seconds/60}m{seconds%60:00}s";

        static IEnumerator Moment(TitleView view,string label,float at)
        {
            view.Clock=at-.5f;
            yield return Frames(14);
            view.Clock=at;
            yield return Settle(label);
        }
    }
}
