using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // Worlds through the glass, pointed at, chosen and warped to from the
    // pilot's seat. HELIOPAUSE_LOOK_VIEWS=visor runs it for HELIOPAUSE_SHIP.
    public static partial class LookViews
    {
        static Mouse hand;

        static Vector3 WayTo(int world)
        {
            var path=game.Path;
            var apart=BinarySystem.Separation(path.World,world,path.Epoch);
            var up=path.PlanetFrame(Vector3.up)*(float)(OceanWorld.Radius+path.Altitude);
            return path.Local(new Vector3((float)apart.x,(float)apart.y,(float)apart.z)-up).normalized;
        }

        static Vector2 Pixel(Vector3 local) =>
            game.eyes.WorldToScreenPoint(game.eyes.transform.position+Quaternion.Inverse(game.Rotation)*local*100);

        static IEnumerator PointAt(Func<Vector2> target)
        {
            // A fast pointer travels up to 4.25 times as far as the mouse.
            for(int i=0;i<90;i++)
            {
                var rest=target()-game.pointer.Cursor;
                if(rest.magnitude<=1.5f) break;
                InputSystem.QueueStateEvent(hand,new MouseState{delta=rest*.2f});
                InputSystem.Update();
                yield return Frames(1);
            }
            InputSystem.QueueStateEvent(hand,new MouseState());
            InputSystem.Update();
            yield return Frames(1);
        }

        static IEnumerator Click(MouseButton button=MouseButton.Left)
        {
            InputSystem.QueueStateEvent(hand,new MouseState().WithButton(button));
            InputSystem.Update();
            yield return Frames(1);
            InputSystem.QueueStateEvent(hand,new MouseState());
            InputSystem.Update();
            yield return Frames(1);
        }

        // Turn the nose so that a world stands this far off it, in degrees.
        static void Off(int world,float right,float up) =>
            game.StopTurn(Quaternion.LookRotation(WayTo(world))*Quaternion.Euler(up,-right,0));

        static IEnumerable<(int,int)> Pairs()
        {
            for(int a=1;a<OceanWorld.WorldCount;a++)
                for(int b=a+1;b<OceanWorld.WorldCount;b++) yield return (a,b);
        }

        static void Seen(string label,bool passed)
        {
            Expect(passed,"visor "+label);
            if(passed) Debug.Log("LOOK visor "+label);
        }

        static HomeSite PassCabin(Orbit release,byte id)
        {
            var site=new HomeSite { Id=id, Name=id==1?"North Ridge":"Beacon Hill", Anchor=new HomeAnchor {
                World=0, East=release.Latitude*OceanWorld.Radius, North=release.Angle*OceanWorld.Radius } };
            ushort cell=HomeShape.Origin;
            site.Parts.Add(cell,new HomePart(cell,HomeKind.Deck));
            ushort roof=(ushort)(cell+(1<<10));
            site.Parts.Add(roof,new HomePart(roof,HomeKind.Roof));
            for(int side=0;side<4;side++)
            {
                ushort edge=HomeShape.Edge(cell,side,HomeShape.Ground);
                site.Parts.Add(edge,new HomePart(edge,HomeKind.Wall));
            }
            game.Home.Ledger.Adopt(site,game.Home);
            return site;
        }

        static Satellite HomePass(Orbit release,Vector3 sun,byte id=1)
        {
            double now=release.Epoch;
            var site=PassCabin(release,id);
            site.Power.Batteries.Add(new HomePower.Store { Id=1, Charge=6.4 });
            HomeNights.Hall(site).Celsius=8;
            site.Nights.Finished=new HomeNight { Recorded=true, HasHall=true, LowKWh=.3, LowCelsius=2, HeatingOff=true };
            site.Clock(now,game.weather.Airflow.Seconds);
            var start=release.Preview();
            start.Arrive(now-1);
            var relay=new Satellite(id,site.Id,start,sun,true);
            relay.Advance(now,1,game.Home);
            var saved=JsonUtility.FromJson<SatelliteRecord>(JsonUtility.ToJson(relay.Capture()));
            Seen("charged pass saved",saved.Packet.Received && saved.Packet.Epoch==now &&
                saved.Packet.Night.LowKWh==.3 && saved.Packet.Celsius==8);
            var test=saved;
            test.Epoch=now-1;
            test.Packet.Epoch=now-60;
            test.Charge=0;
            test.Open=false;
            var silent=new Satellite(test);
            silent.Advance(test.Epoch+1,1,game.Home);
            Seen("silent keeps pass",silent.Packet.Epoch==now-60);
            test.Charge=Heliopause.Satellite.Capacity;
            test.Position=-test.Position;
            var missed=new Satellite(test);
            missed.Advance(test.Epoch+1,1,game.Home);
            Seen("missed keeps pass",missed.Packet.Epoch==now-60);
            return new Satellite(saved);
        }

        static IEnumerator ReportViews(SatelliteRecord pass,double lon,Vector3 sun)
        {
            var empty=pass;
            empty.Packet=default;
            empty.Position=-empty.Position;
            empty.Velocity=-empty.Velocity;
            game.RestoreSatellites(new[]{empty});
            yield return Hold("visor-report-wait");
            Seen("no pass on far side",!game.Satellites[0].Packet.Received);

            var old=pass;
            old.Open=false;
            old.Charge=0;
            old.SilentSeconds=7*60;
            old.Packet.Epoch-=18*60;
            game.RestoreSatellites(new[]{old});
            yield return Hold("visor-report-silent");

            var partial=pass;
            partial.Packet.Night.Partial=true;
            partial.Packet.Night.ShipFed=true;
            game.RestoreSatellites(new[]{partial});
            yield return Hold("visor-report-partial");

            old.Id=2;
            old.Packet.Stored=1.2;
            game.RestoreSatellites(new[]{partial,old});
            yield return Hold("visor-report-pair");

            var other=HomePass(new Orbit(lon-.65,.18,0),sun,2).Capture();
            other.Packet.Stored=4.7;
            game.RestoreSatellites(new[]{pass,other});
            yield return Hold("visor-report-homes");
            var ledger=game.Home.Ledger;
            ledger.Drop(ledger.Find(2));
            yield return Hold("visor-report-removed");

            old.Id=1;
            old.Packet.Epoch=pass.Epoch-(123*86400+5*3600+42*60);
            old.SilentSeconds=123*86400+4*3600;
            game.RestoreSatellites(new[]{old});
            yield return Hold("visor-report-warp");
            Seen("old packet retained",game.Satellites[0].Packet.Epoch==old.Packet.Epoch);
        }

        static IEnumerator Visor()
        {
            deadline+=1800;
            hand=InputSystem.AddDevice<Mouse>();
            game.GetComponent<Instruments>().enabled=true;
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Frames(30);
            yield return Tap(Key.I);
            yield return Frames(100);
            // The list of sounds stands where a world may be.
            typeof(Instruments).GetProperty("ShowFps").SetValue(game.GetComponent<Instruments>(),false);
            bool reports=Only.Contains("visor-report-");
            if(reports || Wanted("visor-relay") || Wanted("visor-system") || Wanted("visor-track"))
            {
                if(reports) BinarySystem.Reset(124*86400);
                var sun=SolarSystem.AtWorld(0,BinarySystem.Time).PlanetDirection;
                double lon=Math.Atan2(sun.z,sun.y)+.65;
                Fly(new Orbit(lon,.18,0));
                game.StopTurn(Quaternion.Euler(5,0,0));
                var release=game.Path.Preview();
                release.Separate(new Vector3(460,110,2200));
                var relay=reports || Wanted("visor-track")?HomePass(release,sun):new Satellite(1,0,release,sun,true);
                game.Satellites.Add(relay);
                Expect(relay.Transmitting,"satellite clear of atmosphere");
                yield return Hold("visor-relay");
                Fly(new Orbit(lon-1.6,.18,0));
                yield return Tap(Key.M);
                Expect(game.Map.Open,"satellite system chart");
                yield return Hold("visor-system");
                Call(game.Map,"Select",game,0);
                ((StarPlot)Get(game.Map,"plot")).Focus(0,.85,lon-1.05);
                yield return Hold("visor-track");
                if(reports) yield return ReportViews(relay.Capture(),lon,sun);
                yield break;
            }
            var ptr=game.pointer;
            var glass=typeof(HelmPointer).GetField("glass",Instance);
            bool InPane(Rect card)
            {
                var pane=glass.GetValue(ptr);
                return card.width>0 && (bool)pane.GetType().GetMethod("Fits").Invoke(pane,new object[]{card.center,card.size*.5f});
            }

            // Every world from every other one, with nobody opening the map.
            for(int home=0;home<OceanWorld.WorldCount;home++)
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                if(home==world) continue;
                var apart=math.normalize(BinarySystem.Separation(home,world,BinarySystem.Time));
                Fly(new Orbit(Math.Atan2(apart.z,apart.y)+.6,Math.Asin(apart.x),home));
                yield return Frames(2);
                string pair=$"{OceanWorld.Name(world)} from {OceanWorld.Name(home)}";
                int side=(home+world)%3;
                Off(world,side==0?5:side==1?-28:38,2);
                Press(Key.LeftAlt);
                yield return Frames(2);
                yield return PointAt(()=>Pixel(WayTo(world)));
                Seen($"names {pair}, pointed {ptr.Pointed}, card {ptr.PointedTag}",ptr.Pointed==world && InPane(ptr.PointedTag));
                if(home==0) yield return Helm($"10-{pair.Replace(' ','-').ToLowerInvariant()}");
                yield return Click();
                Seen("chooses "+pair,!game.Map.Open && game.Route.DestinationSet && game.Route.TargetWorld==world && ptr.Selected && InPane(ptr.DestinationTag));
                if(home==0) yield return Helm($"11-chosen-{pair.Replace(' ','-').ToLowerInvariant()}");
                game.Map.DropCourse(game);
                Press();
                yield return Frames(2);
            }

            var toward=math.normalize(BinarySystem.Separation(0,1,BinarySystem.Time));
            var lane=new Orbit(Math.Atan2(toward.z,toward.y)+.5,Math.Asin(toward.x),0);
            Fly(lane);
            yield return Frames(2);
            Off(1,6,2);
            yield return Frames(20);
            Seen("shows nothing unasked",ptr.PointedTag.width==0 && ptr.DestinationTag.width==0);
            yield return Helm("01-orbit-nothing-held");
            yield return Tap(Key.J);
            yield return Helm("02-orbit-pressed-j");
            game.StopTurn(Quaternion.LookRotation(WayTo(1))*Quaternion.Inverse(Quaternion.LookRotation(game.eyes.transform.forward)));
            yield return Frames(4);
            Seen("the dot marks a world",!ptr.Free && ptr.Pointed==1 && ptr.PointedTag.width==0);
            yield return Helm("03-dot-on-ochre");
            yield return Click();
            Seen("the dot chooses it",ptr.Selected && game.Route.TargetWorld==1);
            yield return Helm("04-dot-clicked");
            yield return Click(MouseButton.Right);
            game.Map.DropCourse(game);

            // A course to one world while the pointer visits another. Take the two
            // that stand closest to each other, one on each side of the bow.
            int near=1,other=2;
            foreach(var (a,b) in Pairs())
                if(Vector3.Angle(WayTo(a),WayTo(b))<Vector3.Angle(WayTo(near),WayTo(other))) (near,other)=(a,b);
            var between=math.normalize(BinarySystem.Separation(0,near,BinarySystem.Time)/math.length(BinarySystem.Separation(0,near,BinarySystem.Time))+
                BinarySystem.Separation(0,other,BinarySystem.Time)/math.length(BinarySystem.Separation(0,other,BinarySystem.Time)));
            Fly(new Orbit(Math.Atan2(between.z,between.y)+.3,Math.Asin(between.x),0));
            yield return Frames(2);
            game.Map.SetCourse(game,near);
            var level=Vector3.Cross(WayTo(near),WayTo(other)).normalized;
            game.StopTurn(Quaternion.LookRotation(WayTo(near)*1.6f+WayTo(other),level)*Quaternion.Euler(3,0,0));
            Press(Key.LeftAlt);
            yield return Frames(3);
            yield return Helm("05-course-set-option-held");
            yield return PointAt(()=>Pixel(WayTo(other)));
            Seen($"{OceanWorld.Name(other)} answers beside the course to {OceanWorld.Name(near)}, {ptr.PointedTag}",ptr.Pointed==other && InPane(ptr.PointedTag) && ptr.DiscRadius>0);
            yield return Helm("06-course-set-pointing-at-another");
            game.Map.DropCourse(game);
            Fly(lane);
            yield return Frames(2);

            // Near the edge of a pane, and half behind an upright.
            foreach(var (name,right,up) in new[]{("left-edge",-9f,3f),("right-upright",16f,1f),("left-upright",-13f,1f),("low",4f,Fleet.Active==ShipType.Surveyor?-2f:-5f),("high",4f,8f),("far-left",-36f,4f),("upper-right",35f,12f)})
            {
                Off(1,right,up);
                yield return Frames(2);
                yield return PointAt(()=>Pixel(WayTo(1)));
                Seen($"{name}: card in one pane",ptr.Pointed==1 && InPane(ptr.PointedTag));
                yield return Helm("07-"+name);
            }

            // Far beyond the star every world is a speck.
            var far=new Orbit(.4,.2,0);
            typeof(Orbit).GetField("position",Instance).SetValue(far,new double3(1.1e9,.5e9,-.4e9));
            Fly(far);
            yield return Frames(2);
            Off(1,3,3);
            yield return Frames(2);
            Seen("finds specks",ptr.Seen>1);
            yield return Helm("08-far-out-option-held");
            yield return PointAt(()=>Pixel(WayTo(1)));
            Seen("a speck answers",ptr.Pointed>=0 && InPane(ptr.PointedTag));
            yield return Helm("09-far-out-pointing");
            Press();
            yield return Frames(2);
            yield return Helm("09-far-out-released");

            // Refusals, in the words of the card.
            Fly(new Orbit(Math.Atan2(toward.z,toward.y)+.5,Math.Asin(toward.x),0));
            Off(1,6,2);
            Press(Key.LeftAlt);
            yield return Frames(2);
            // Surveyor runs on its battery alone.
            var core=game.Power.Reactor;
            if(core!=null) Set(core,"Enabled",false);
            double energy=(double)typeof(PowerSupply).GetField("energy",Instance).GetValue(game.Power);
            Set(game.Power,"energy",energy*.04);
            yield return PointAt(()=>Pixel(WayTo(1)));
            yield return Click();
            Seen("low battery is said, "+ptr.Hint(game),game.Route.TargetWorld==1 && ptr.WarpButton.width==0 && ptr.Hint(game).Contains("battery"));
            yield return Helm("12-low-battery");
            Set(game.Power,"energy",energy);
            if(core!=null) Set(core,"Enabled",true);
            yield return Frames(3);

            // Two clicks to warp, then nothing but the course in the air.
            yield return PointAt(()=>ptr.WarpButton.center);
            Seen("the action is under the pointer",ptr.OverWarp);
            yield return Click();
            Seen("the ship turns to warp",game.Route.Assisting || game.Route.Active);
            Press();
            int wait=0;
            while(!game.Route.Active && wait++<900) yield return Frames(1);
            Seen("warp begins",game.Route.Active);
            while(game.Route.Active && game.Route.Progress<.4f) yield return Frames(1);
            Press(Key.LeftAlt);
            yield return Helm("14-in-warp-option-held");
            Press();
            yield return Tap(Key.J);
            yield return Frames(4);
            Press(Key.LeftAlt);
            yield return Frames(2);
            game.StopTurn(Quaternion.LookRotation(WayTo(0)));
            yield return Frames(2);
            yield return PointAt(()=>Pixel(WayTo(0)));
            Seen("from open space the planet left behind answers too",ptr.Pointed==0);
            yield return Helm("15-open-space-pointing-at-vesper");
            game.Map.DropCourse(game);

            // A planet shuts the way to a world behind it. The ship waits for it
            // in orbit, and says so to a pilot who points at another one.
            int behind=-1,elsewhere=-1;
            for(int h=0;h<OceanWorld.WorldCount && elsewhere<0;h++)
                for(float round=0;round<6.2f && elsewhere<0;round+=.2f)
                {
                    Fly(new Orbit(round,.25,(h+1)%OceanWorld.WorldCount));
                    behind=-1;
                    for(int world=0;world<OceanWorld.WorldCount;world++)
                        if(world!=game.Path.World && WayTo(world).y is >-.9f and <-.5f) behind=world;
                    for(int world=0;world<OceanWorld.WorldCount && behind>=0;world++)
                        if(world!=game.Path.World && WayTo(world).y>.1f) elsewhere=world;
                }
            Seen("a place with one world hidden and one in sight",elsewhere>=0);
            game.Map.SetCourse(game,behind);
            yield return Frames(3);
            Seen("a blocked way is said, "+ptr.Hint(game),!game.Route.Clear && ptr.DiscRadius==0);
            yield return Helm("13-way-blocked");
            yield return Tap(Key.J);
            Press(Key.LeftAlt);
            Off(elsewhere,4,2);
            yield return Frames(1);
            yield return PointAt(()=>Pixel(WayTo(elsewhere)));
            Seen("says why it cannot be chosen while guided",game.Route.Assisting && ptr.Pointed==elsewhere);
            yield return Click();
            Seen("a guided ship keeps its course",game.Route.Assisting && game.Route.TargetWorld==behind);
            yield return Helm("13-waiting-pointing-elsewhere");
            Press();
            game.Route.CancelAssist(game);
            game.Map.DropCourse(game);

            typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
            game.Route.LeaveOrbit();
            OceanWorld.World=0;
            game.Local.ManualEntry(lane.Latitude,lane.Angle,9000,Vector3.zero);
            Set("Holding",true);
            yield return Frames(3);
            game.StopTurn(Quaternion.LookRotation(new Orbit(lane.Angle,lane.Latitude,0).Local((Vector3)(float3)toward)));
            yield return Frames(3);
            Seen("in the air no world answers",!game.InOrbit && ptr.Seen==0 && ptr.Pointed<0);
            yield return Helm("16-in-the-air-option-held");
            game.Map.SetCourse(game,1);
            yield return Helm("17-in-the-air-with-a-course");
            Press();
            InputSystem.RemoveDevice(hand);
        }
    }
}
