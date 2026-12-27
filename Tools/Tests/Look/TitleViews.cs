using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // The title picture at fixed moments, both ships, the storm, the way in and
    // a run of single frames. HELIOPAUSE_LOOK_VIEWS=title takes the main set, and
    // title-NAME picks from it. Seconds go in a name such as title-at-150.
    // title-tour goes through the menu as an impatient player would, and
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
                    foreach(int at in new[]{0,60,150,270,420,570}) yield return Moment(view,"title-"+Stamp(at),at);
                else if(part.StartsWith("at-"))
                    foreach(var at in part[3..].Split('-')) yield return Moment(view,"title-"+Stamp(int.Parse(at))+(menu?"-menu":""),int.Parse(at));
                else if(part=="other")
                {
                    var ship=game.PreviewShip==ShipType.Kestrel?ShipType.Sounder:ShipType.Kestrel;
                    game.ChooseShip(ship);
                    // Past the closer look that follows a choice.
                    yield return Wait(13);
                    yield return Moment(view,"title-"+ship.Name+(menu?"-menu":""),0);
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
                else if(part=="close")
                {
                    var ship=game.PreviewShip==ShipType.Kestrel?ShipType.Sounder:ShipType.Kestrel;
                    game.ChooseShip(ship);
                    yield return Wait(3);
                    Save("title-close-"+ship.Name);
                    yield return Wait(10);
                }
                else if(part=="storm")
                {
                    game.SelectDeparture(true);
                    view.Clock=0;
                    // The first flash answers the click. Catch it at its height.
                    var bolts=(Vector4[])typeof(TitleView).GetField("bolts",Instance).GetValue(view);
                    for(int i=0;i<2000 && bolts[0].w<.17f;i++) yield return Frames(1);
                    Save("title-storm");
                    game.SelectDeparture(false);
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
                    // Another ship loads another scene, which would end this run.
                    // The title checks cover that way.
                    game.ChooseShip(game.Hull);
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

        // Small and very wide windows, both other screens, hurried choices, a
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
            game.OpenCrew();
            yield return Settle("title-crew");
            game.Crew.CloseMenu();
            var home=game.PreviewShip;
            var other=home==ShipType.Kestrel?ShipType.Sounder:ShipType.Kestrel;
            foreach(int pause in new[]{1,2,5,9})
                for(int i=0;i<30;i++)
                {
                    game.ChooseShip(game.PreviewShip==home?other:home);
                    yield return Frames(pause);
                    if(view.Ship!=game.PreviewShip) throw new InvalidOperationException("The picture and the menu name different ships.");
                    if(i==9) Save($"title-hurry-{pause}");
                }
            game.ChooseShip(home);
            yield return Wait(3);
            Save("title-closer");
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
            Debug.Log(FormattableString.Invariant($"LOOK {label} star {view.StarHeight:F2}"));
        }
    }
}
