#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public static partial class HomeViews
    {
        // home-minute-15. Start with an empty HELIOPAUSE_SAVE_ROOT, Swift and seed 987735.
        // Go and Spy know the way and the ore grade. This measures an informed route.
        static bool onStopwatch;

        static double wallStart;
        static int startMinute;

        static IEnumerator QuarterHour()
        {
            bool resume=only is "home-hour-robert" or "home-hour-oil";
            bool quest=only=="home-quest";
            startMinute=resume?15:0;
            if(quest) resume=Journey.Available;
            bool record=quest || resume;
            Require(Fleet.Active==Fleet.Starter && (resume?Journey.Available:!Journey.HasFlight),
                resume?"Continue Swift":"fresh Swift journey");
            Page(true);
            game.OpenTitle();
            yield return frames(60);
            // Keyboard focus comes from the painted menu, after the fade in.
            for(int i=0;i<600 && game.Picture && game.Picture.MenuAlpha<1;i++) yield return frames(1);
            yield return frames(2);
            Time.captureDeltaTime=0;
            onStopwatch=true;
            began=Time.time;
            var ear=game.gameObject.AddComponent<Ear>();
            if(only=="home-helm-proof")
            {
                yield return StartAtTitle();
                yield return frames(120);
                yield return FlySwift();
                yield break;
            }
            using var film=record?System.IO.File.Create(System.IO.Path.Combine(folder,"route.mjpeg.txt")):null;
            bool trip=quest && Environment.GetEnvironmentVariable("HELIOPAUSE_QUEST_LEG")=="way-back";
            var image=record?new Texture2D(trip?1024:640,trip?640:400,TextureFormat.RGB24,false):null;
            double nextShot=1;
            int filmedSlow=0;
            bool filmed=false, dark=false;
            float leastAir=600;
            wallStart=Time.realtimeSinceStartupAsDouble;
            // Stop even in the middle of a long walk. No fixed game delta or clock skips.
            var steps=new Stack<IEnumerator>();
            if(quest) game.QuestCompleted+=Complete;
            steps.Push(quest?QuestRun():resume?RobertRoute():SampleRoute());
            int minute=1,total=0,slow=0;
            int limit=quest && int.TryParse(Environment.GetEnvironmentVariable("HELIOPAUSE_QUEST_SECONDS"),out int seconds)
                && seconds>0 ? Math.Min(seconds,1200) : 1200;
            double previous=wallStart,peak=0;
            while(steps.Count>0)
            {
                var step=steps.Peek();
                if(!step.MoveNext()) { steps.Pop(); continue; }
                if(step.Current is IEnumerator child) { steps.Push(child); continue; }
                // Manual Input System updates leave a delta active until the next event.
                if(quest && motion is Vector2 move)
                {
                    Pointer(false,move);
                    motion=null;
                    yield return step.Current;
                    Pointer(false);
                }
                else yield return step.Current;
                double now=Time.realtimeSinceStartupAsDouble,dt=now-previous;
                previous=now;
                if(!game.AtTitle && !game.Boarding && game.Sun.Distance>0)
                {
                    leastAir=Mathf.Min(leastAir,game.SuitSeconds);
                    bool unlit=game.Sun.Direction.y<=0 || game.Sun.Visibility<=0;
                    if(dark!=unlit)
                    {
                        dark=unlit;
                        Note($"direct sun absent {dark}, sun y {game.Sun.Direction.y:F3}, visibility {game.Sun.Visibility:F3}");
                    }
                }
                total++;
                if(dt>.050) { slow++; if(filmed) filmedSlow++; }
                filmed=record && now-wallStart>=nextShot;
                if(filmed)
                {
                    var prior=RenderTexture.active;
                    var copy=RenderTexture.GetTemporary(image.width,image.height,0,RenderTextureFormat.ARGB32);
                    if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(screen(),copy,new Vector2(1,-1),Vector2.up);
                    else Graphics.Blit(screen(),copy);
                    RenderTexture.active=copy;
                    image.ReadPixels(new Rect(0,0,image.width,image.height),0,0,false);
                    RenderTexture.active=prior;
                    RenderTexture.ReleaseTemporary(copy);
                    var jpg=image.EncodeToJPG(65);
                    film.Write(jpg,0,jpg.Length);
                    nextShot=trip?now-wallStart+.25:(int)(now-wallStart)+1;
                }
                peak=Math.Max(peak,dt);
                if(now-wallStart>=minute*60)
                {
                    Note($"wall minute {startMinute+minute}, {total} frames, {slow} over 50 ms, worst {peak*1000:F1} ms, {game.transform.position:F1}, {game.Load.Kg:F0} kg, suit {game.SuitSeconds:F0} s, minimum {leastAir:F1}, sun {game.Sun.Direction.y:F3}, visibility {game.Sun.Visibility:F3}, hull {game.damage.Integrity:F1}, {game.Seat}, altitude {game.Altitude:F0}, {filmedSlow} slow after film, {film?.Position} bytes");
                    total=slow=filmedSlow=0;
                    peak=0;
                    leastAir=600;
                    if(minute++==(quest?20:resume?45:15)) break;
                }
                if(quest && now-wallStart>=limit) break;
            }
            press(Array.Empty<Key>());
            Pointer(false);
            if(quest) game.QuestCompleted-=Complete;
            if(record) UnityEngine.Object.Destroy(image);
            State(quest?"checkpoint":resume?"minute 60":"minute 15");
            if(quest || !resume)
            {
                Journey.Save(game);
                Require(Journey.Available,"saved "+Journey.Summary);
            }
            Times();
            Snap(quest?"checkpoint":resume?"minute-60":"minute-15");
            UnityEngine.Object.Destroy(ear);
            onStopwatch=false;
        }

        static IEnumerator StartAtTitle()
        {
            yield return Tap(Key.Enter);
            if(game.AtTitle && !game.Boarding)
            {
                // Batch mode can miss the layout pass that consumes Enter.
                // Click the first row of the same menu in the printer test window.
                Note($"still at title after Enter, clicking {(Journey.Available?"Continue":"New journey")}");
                yield return Choose(new Vector2(241,800*.335f+22-(Journey.Available?78:0)),title:true);
            }
            Require(game.Boarding || !game.AtTitle,"title accepted input");
            while(game.Boarding && game.Way?.Fault==null) yield return frames(1);
            Require(!game.Boarding && !game.AtTitle,"arrived in Swift "+game.Way?.Fault+" "+game.JourneyError);
        }

        static IEnumerator SampleRoute()
        {
            yield return StartAtTitle();
            Require(game.Poor && !game.AtTitle && Ledger.Stock(0)==180 && game.Stores.Slots.All(s=>s.Empty),
                "new journey with starter stock and empty ship");
            State("awake");

            var here=LandingSite.Current;
            yield return frames(120);
            Snap("awake");
            yield return LeaveShip1();
            Require(game.Outside,"walked out of the hatch");
            Snap("yard");
            yield return Tap(Key.M);
            yield return frames(90);
            Snap("ore-map");
            yield return Tap(Key.M);
            yield return frames(15);
            IEnumerator Sample(Matter ore,int want)
            {
                var pin=here.Finds.First(f=>f.name==ore.ToString());
                Vector3 Target()=>Ground(here.East+pin.east,here.North+pin.north);
                yield return Go(ore.ToString(),Target,3);
                if(Flat(Target(),game.transform.position)<30) yield return Dig(ore,want);
                State("after "+ore);
            }
            yield return Sample(Matter.Quartz,5);
            yield return Go("home with quartz",()=>Yard1,2);
            if(Flat(game.transform.position,Yard1)<5)
            {
                yield return In();
                if(game.Pack.Held==Tool.Grip) yield return Tap(Key.Digit1+game.Pack.GripIndex);
                Require(MakerPlaces.Of(game.Hull,out var pose),"Swift printer");
                yield return Go("printer",()=>pose.position+pose.forward*1.1f,.45f,false,15,true);
                yield return Aim(pose.position+pose.up*.33f+pose.forward*.2f);
                yield return frames(6);
                yield return Tap(Key.E);
                yield return frames(60);
                Note($"after quartz, printer open {game.Pack.Printer!=null}, prompt '{game.Prompt}'");
                Snap("after-quartz");
                if(game.Pack.Printer!=null) yield return Tap(Key.Tab);
                yield return LeaveShip1();
            }
            var near=new List<Lode>();
            Strata.Near(0,here.East,here.North,300,near);
            var iron=Reef(near,here,Matter.Iron,out float far,out _);
            if(float.IsFinite(far))
            {
                yield return Go("iron",()=>iron,2.6f);
                yield return Dig(Matter.Iron,14);
            }
            yield return Sample(Matter.Graphite,9);
            yield return Go("home with graphite",()=>Yard1,2);
            yield return Sample(Matter.Copper,5);
            yield return Go("home with copper",()=>Yard1,2);
            Note($"route finished, waiting for checkpoint");
            while(true) yield return frames(1);
        }
    }
}
#endif
