using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // The navigation screen from the pilot's seat, parked, hovering, in orbit,
    // lined up, in warp and just arrived. HELIOPAUSE_LOOK_VIEWS=nav runs it.
    public static partial class LookViews
    {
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

        static void Say(string label,bool passed) => Expect(passed,"nav "+label);

        static IEnumerator Navigation()
        {
            deadline+=1500;
            game.GetComponent<Instruments>().enabled=true;
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Frames(30);
            var route=game.Route;
            Say("starts without a destination",!route.DestinationSet);
            yield return Helm("01-parked");
            yield return Tap(Key.I);
            yield return Frames(100);
            game.SetThrottle(.3f);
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
            game.SetThrottle(.2f);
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
            if(game.Manifest.Accept(game,1,FreightKind.Dispatch))
            {
                yield return Helm("09-orbit-freight-pickup");
                game.Manifest.Cancel(game,0);
            }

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
            game.SetThrottle(1);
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
            game.SetThrottle(1);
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

            // Every other world, with a loaded freight run on the last one.
            for(int world=2;world<OceanWorld.WorldCount;world++)
            {
                Fly(new Orbit(.6,.2,world));
                yield return Frames(4);
                Say("names the world it circles",game.Route.Origin==OceanWorld.Name(world) && !route.DestinationSet);
                yield return Helm($"22-orbit-{OceanWorld.Name(world).ToLowerInvariant()}");
            }
            if(game.Manifest.Accept(game,1,FreightKind.Dispatch))
            {
                var job=game.Manifest.Focus;
                job.Stage=FreightStage.Secured;
                job.LoadedOnce=true;
                game.Map.SetCourse(game,job.Destination);
                yield return Frames(4);
                Say("a loaded run sets the course",route.TargetWorld==job.Destination && route.DestinationSet);
                yield return Helm("23-orbit-loaded-freight-run");
                game.Map.DropCourse(game);
                Fly(new Orbit(1.25,.25,job.Destination));
                yield return Helm("24-orbit-over-delivery");
                game.Manifest.Cancel(game,0);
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
