using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        static IEnumerator RightClick(Vector2 point)
        {
            var state=new MouseState { position=point };
            InputSystem.QueueStateEvent(mouse,state.WithButton(MouseButton.Right));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState {position=point});
            InputSystem.Update();
            yield return null;
        }

        // Each letter as the keyboard sends it, a key press with its character.
        static IEnumerator Write(string text)
        {
            foreach(char c in text)
            {
                char low=char.ToLowerInvariant(c);
                var key=low is >='a' and <='z'?Key.A+(low-'a'):c==' '?Key.Space:Key.None;
                if(key!=Key.None) InputSystem.QueueStateEvent(keys,new KeyboardState(key));
                InputSystem.QueueTextEvent(keys,c);
                InputSystem.Update();
                yield return null;
                Input();
                yield return null;
            }
        }

        static void PlaceNames()
        {
            Require(Landmark.Clean("  My   home\t")=="My home" && Landmark.Clean("a\u202eb\u200bc\u0007")=="abc" &&
                Landmark.Clean("<color=red>x</color>")=="colorredx/color" && Landmark.Clean("\ud83c\udfe0 Home")=="Home" &&
                Landmark.Clean("...")=="" && Landmark.Clean("\u3164\u115f")=="" && Landmark.Clean(null)=="" && Landmark.Clean("\ud800")=="",
                "place names lose controls, markup, emoji and invisible letters");
            Require(Landmark.Clean("e\u0301")=="\u00e9" && Landmark.Clean("x"+new string('\u0336',30))=="x\u0336\u0336" &&
                Landmark.Clean("Дом у реки")=="Дом у реки" && Landmark.Clean("家")=="家" &&
                Landmark.Clean(new string('a',99)).Length==Landmark.NameLimit,"other alphabets stay, stacked marks and long names are cut");
            var random=new System.Random(20260101);
            for(int i=0;i<4000;i++)
            {
                var raw=new char[random.Next(60)];
                for(int j=0;j<raw.Length;j++) raw[j]=(char)random.Next(random.Next(4)==0?0x10000:0x250);
                string clean=Landmark.Clean(new string(raw));
                if(clean.Length>0 && !Landmark.ValidName(clean)) throw new InvalidOperationException("Cleaning is not stable for "+clean);
            }
            Require(true,"4000 random names clean to a form that stays clean");
        }

        // StarPlot.Tick flies between levels in unscaled time, even in batch capture.
        static IEnumerator SettleChart(float seconds=1)
        {
            for(float elapsed=0;elapsed<seconds;elapsed+=Time.unscaledDeltaTime) yield return null;
        }

        static IEnumerator SurfacePins(int destination)
        {
            var map=game.Map;
            int target=game.Route.TargetWorld;
            bool course=game.Route.DestinationSet;
            var freight=game.Manifest.Count;
            PlaceNames();
            Vector3 beside=Quaternion.Euler(0,3.1f,0)*Vector3.forward*82300;
            Vector3 nearAim=Quaternion.Euler(-2.9f,0,0)*Vector3.forward*82300;
            Require(Instruments.SmallHome(true,true,beside),"a quest mark leaves only the small house on foot");
            Require(Instruments.SmallHome(true,false,nearAim) && !Instruments.SmallHome(true,false,beside),
                "the Home caption returns beyond three degrees without a quest mark");
            Require(!Instruments.SmallHome(false,false,nearAim),"aiming at Home keeps the helm caption");
            var shapes=new HashSet<string>();
            void CheckSign(PlaceKind kind,string name)
            {
                int column=DepositSigns.Column(kind,name);
                Require(column>=Landmark.Kinds && column<DepositSigns.Count,name+" has a deposit sign");
                var lines=DepositSigns.Strokes(column);
                Require(lines.Length>0 && lines.All(line=>line.Length>1) &&
                    shapes.Add(string.Join("/",lines.Select(line=>string.Join(",",line)))),name+" has distinct strokes");
            }
            foreach(var ore in Ore.Table)
            {
                CheckSign(PlaceKind.Ore,ore.Name);
                Require(DepositSigns.Column(PlaceKind.Ore,ore.Name)==DepositSigns.Column(PlaceKind.Ore,Crafting.Plain(ore.Matter)),
                    ore.Name+" has the same sign on survey pins and scans");
            }
            CheckSign(PlaceKind.Water,Pool.Name(Pool.Oil));
            CheckSign(PlaceKind.Water,Pool.Name(Pool.Brine));
            IEnumerator DoubleClickWorld()
            {
                for(int i=0;i<2;i++)
                {
                    var label=map.WorldLabel(destination);
                    yield return Click(label.width>0?label.center:map.WorldPixel(destination));
                }
                yield return SettleChart();
            }
            IEnumerator Focus()
            {
                yield return Tap(Key.M);
                yield return DoubleClickWorld();
                if(StarPlot.Group(destination)>=0)
                {
                    Require(map.FocusedWorld<0 && map.Zoom>1,"double-click shows the planet and moon");
                    yield return DoubleClickWorld();
                }
                Require(map.FocusedWorld==destination,"double-click opens planet view");
            }
            Require(!map.SetSurfacePin(-1,0,0) && !map.SetSurfacePin(destination,double.NaN,0) &&
                !map.SetSurfacePin(destination,0,Math.PI+.001) && !map.SetSurfacePin(destination,1.6,0),
                "reject invalid surface coordinates");
            int other=OceanWorld.World;
            for(int i=0;i<StarMap.SurfacePinLimit;i++) map.SetSurfacePin(other,0,.1*i);
            Require(!map.SetSurfacePin(other,0,-1.5) && map.SurfacePinCount(other)==StarMap.SurfacePinLimit &&
                map.SetSurfacePin(other,0,0) && map.SurfacePinCount(other)==StarMap.SurfacePinLimit &&
                map.TrySurfacePin(other,out _,out var back) && back==0,
                "a full planet refuses another place but can follow one it has");
            map.ClearSurfacePins();
            Require(map.SetSurfacePin(other,.12,-.9),"independent home pin");
            yield return Focus();
            var center=map.WorldPixel(destination);
            float unit=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            yield return RightClick(center+Vector2.right*310*unit);
            Require(!map.TrySurfacePin(destination,out _,out _) && !map.Naming,"a miss on empty space leaves the globe unchanged");
            var offset=center+new Vector2(-90,31)*unit;
            yield return RightClick(offset);
            Require(map.TrySurfacePin(destination,out var lat,out var lon) && map.Naming && map.Draft=="Place 1",
                "a right-click leaves a place and asks for its name");
            // Together these letters walk, close the map, jump, mark and undo.
            yield return Write("My home kzjs");
            Require(map.Open && map.Naming && map.Draft=="My home kzjs" && map.SurfacePinCount(destination)==1 &&
                game.Seat==Expedition.Station.Helm && !game.Route.Assisting && !game.EngineOn && !game.Paused,
                "typing a name triggers no game key");
            for(int i=0;i<5;i++) yield return Tap(Key.Backspace);
            yield return Click(map.KindPixels(PlaceKind.Home).center);
            yield return Tap(Key.Enter);
            Require(map.Open && !map.Naming && map.Place(destination,0) is {Name:"My home",Kind:PlaceKind.Home,Shared:false},
                "Enter keeps the name and the sign");
            yield return RightClick(center);
            Require(map.Naming && map.SurfacePinCount(destination)==2,"right-click elsewhere adds a second place");
            yield return Tap(Key.Escape);
            Require(map.Open && !map.Naming && map.SurfacePinCount(destination)==1 && map.FocusedWorld==destination &&
                map.FollowedName(destination)=="My home","Escape discards the new place and still guides to the old one");
            yield return RightClick(center);
            yield return Click(offset);
            Require(!map.Naming && map.SurfacePinCount(destination)==2 && map.Place(destination,1).Name=="Place 1" &&
                map.TrySurfacePin(destination,out var activeLat,out var activeLon) && activeLat==lat && activeLon==lon,
                "a click on another place keeps the suggested name and follows that place");
            yield return Tap(Key.M);
            Require(!map.Open && map.TrySurfacePin(destination,out activeLat,out activeLon) && activeLat==lat && activeLon==lon,
                "closing the map retains the followed place");
            yield return Focus();
            yield return RightClick(map.WorldPixel(destination));
            Require(map.Naming && map.Draft=="My home","right-click a place to edit it");
            yield return Click(map.DiscardButton.center);
            Require(map.SurfacePinCount(destination)==1 && !map.TrySurfacePin(destination,out _,out _) &&
                map.TrySurfacePin(other,out lat,out lon) && lat==.12 && lon==-.9,"delete removes one place and touches no other world");
            yield return Tap(Key.Z);
            Require(map.SurfacePinCount(destination)==2 && map.Place(destination,0).Name=="My home" &&
                map.FollowedName(destination)=="My home","undo brings it back where it was and guides there again");
            yield return RightClick(map.WorldPixel(destination));
            yield return Click(map.TravelButton.center);
            Require(game.Route.DestinationSet && game.Route.TargetWorld==destination && map.FollowedName(destination)=="My home" &&
                map.Insertion(destination,out _),"a place can be the destination of a crossing");
            map.ClearSurfacePins();
            if(!course) game.Route.ClearDestination();
            yield return Tap(Key.Escape);
            Require(map.Open && map.FocusedWorld==destination,"Escape dismisses the place inspector on the globe");
            yield return Tap(Key.Escape);
            yield return SettleChart();
            if(StarPlot.Group(destination)>=0)
            {
                yield return Tap(Key.Escape);
                yield return SettleChart();
            }
            Require(map.Open && map.FocusedWorld<0 && Mathf.Approximately(map.Zoom,1),"back to the system");
            yield return RightClick(map.WorldPixel(destination));
            Require(map.FocusedWorld==destination && !map.Naming && map.SurfacePinCount(destination)==0,
                "right-click a planet in the system view to come close enough to name a spot");
            yield return Tap(Key.M);
            yield return null;
            Require(!map.Open && game.Route.TargetWorld==target && !game.Route.Active && !game.Route.Assisting &&
                game.Manifest.Count==freight,"places leave warp and freight untouched");
        }

        // At the helm in orbit the same keys mark the ground passing below.
        static IEnumerator MapInOrbit()
        {
            var map=game.Map;
            int world=OceanWorld.World;
            Require(game.InOrbit && map.SurfacePinCount(world)==0,"in orbit with nothing marked");
            yield return Tap(Key.M);
            yield return Tap(Key.S);
            Require(!map.Naming,"a ship in orbit has no spot to mark");
            game.Standing(out _,out var lat,out var lon);
            yield return Tap(Key.K);
            Require(map.Naming && map.FocusedWorld==world && Avionics.SiteVector(world,lat,lon,map.Place(world,0).Latitude,map.Place(world,0).Longitude).magnitude<3000,
                "K marks the ground below the orbit");
            yield return Write("Below us");
            yield return Tap(Key.Enter);
            yield return Tap(Key.Escape);
            yield return SettleChart();
            Require(map.Open && map.FocusedWorld<0,"Escape leaves the globe");
            if(StarPlot.Group(world)>=0)
            {
                yield return Tap(Key.Escape);
                yield return SettleChart();
                Require(map.Open && map.FocusedWorld<0 && Mathf.Approximately(map.Zoom,1),"Escape leaves the planet and moon for the system");
            }
            yield return Tap(Key.Escape);
            Require(!map.Open && game.InOrbit && !game.Route.Assisting && map.Place(world,0).Name=="Below us","and then to the windscreen");
            map.ClearSurfacePins();
        }

        // Outside, beside the ship, with nothing but the suit.
        static IEnumerator MapOnFoot()
        {
            var map=game.Map;
            var ledger=game.Freight;
            int world=OceanWorld.World,orders=ledger.Count,credits=ledger.Credits;
            var feet=game.transform.position;
            Require(game.Outside && game.Seat==Expedition.Station.Walking && !map.Open,"outside on foot");
            float air=game.SuitSeconds;
            yield return Tap(Key.M);
            Require(map.Open && map.FocusedWorld==world && !game.Paused && Time.timeScale==1,"M opens the map on foot over a live world");
            yield return Click(map.FreightButton.center);
            yield return Click(map.ServicesButton.center);
            yield return Click(map.JumpButton.center);
            Require(!map.FreightOpen && ledger.Count==orders && ledger.Credits==credits && !game.Route.Assisting && !game.Route.Active,
                "ship services and warp stay at the helm");
            if(!map.Open) yield return Tap(Key.M);
            yield return Tap(Key.K);
            Require(map.Naming && map.SurfacePinCount(world)==1,"K marks this spot and asks for a name");
            yield return Write("wasd me");
            yield return Tap(Key.Enter);
            yield return new WaitForSeconds(.5f);
            var course=Expedition.Course(game,game.Latitude,game.SurfaceAngle,map.Place(world,0).Latitude,map.Place(world,0).Longitude);
            var level=game.Rotation*game.transform.position;
            Require(map.Place(world,0).Name=="wasd me" && (course-new Vector2(level.x,level.z)).magnitude<.05f &&
                (game.transform.position-feet).magnitude<.1f && game.SuitSeconds<air,
                $"the mark is under the boots, {course.magnitude:F1} m from the ship, and the suit kept breathing");
            yield return Tap(Key.S);
            Require(map.Naming && map.Draft=="Ship" && map.SurfacePinCount(world)==2,"S marks the ship from out here");
            yield return Tap(Key.Escape);
            yield return Tap(Key.M);
            yield return Tap(Key.K);
            Require(!map.Open && map.SurfacePinCount(world)==1 && game.Message.Contains("wasd me"),
                "K on a known spot says its name and adds nothing");
            map.ClearSurfacePins();

            yield return Tap(Key.M);
            yield return Tap(Key.S);
            yield return Write("Old name");
            yield return Tap(Key.Enter);
            map.Delete(game,world,0);
            yield return Tap(Key.S);
            yield return Write("New name");
            yield return Tap(Key.Enter);
            yield return Tap(Key.Z);
            Require(map.SurfacePinCount(world)==1 && map.Place(world,0).Name=="Old name","undo on a spot marked again returns the old name to it");
            yield return Tap(Key.Z);
            Require(map.SurfacePinCount(world)==1 && map.Place(world,0).Name=="New name","and the newer name is not lost");
            map.ClearSurfacePins();

            // On foot the chart opens at ground level. Take the planet path and dismiss its card.
            yield return Click(map.WorldPathButton.center);
            yield return SettleChart(3);
            yield return Tap(Key.Escape);
            Require(map.Open && map.FocusedWorld==world && Mathf.Approximately(map.Zoom,1),"planet path returns to the whole globe");

            // A pixel of the whole globe is kilometres of ground.
            float unit=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            for(int pass=0;pass<2;pass++)
            {
                foreach(var miss in new[]{new Vector2(2,1),new Vector2(-6,4),new Vector2(9,-8)})
                {
                    yield return RightClick(map.HerePixel(game)+miss*unit);
                    Require(map.Naming && map.SurfacePinCount(world)==1 && game.Standing(out _,out var a,out var b) &&
                        Expedition.Course(game,a,b,map.Place(world,0).Latitude,map.Place(world,0).Longitude).magnitude<.05f,
                        $"a right-click {miss.magnitude:F0} px off your marker at {map.Zoom:F0}x names the ground under you");
                    yield return Tap(Key.Escape);
                }
                yield return RightClick(map.HerePixel(game)+Vector2.right*60*unit);
                Require(map.Naming && map.TrySurfacePin(world,out var far,out var off) &&
                    Expedition.Course(game,game.Latitude,game.SurfaceAngle,far,off).magnitude>1000,"a click well away means the place it points at");
                yield return Tap(Key.Escape);
                if(pass!=0) break;
                // Twelve notches give about 59x, where 60 pixels still span over a kilometre.
                for(int i=0;i<12;i++)
                {
                    InputSystem.QueueStateEvent(mouse,new MouseState {position=map.HerePixel(game),scroll=new Vector2(0,120)});
                    InputSystem.Update();
                    yield return null;
                }
                InputSystem.Update(); // Clear the last wheel delta during manual input.
                yield return SettleChart(2);
            }
            Require(map.Zoom>39 && map.Open && map.SurfacePinCount(world)==0,"checked on the whole globe and close up");

            game.Standing(out _,out var here,out var there);
            map.AddPlace(world,here+2000/OceanWorld.Radius,there,"Camp",PlaceKind.Camp);
            yield return RightClick(map.HerePixel(game));
            Require(map.Naming && map.Draft=="Place 1","a place beside your marker does not take a click meant for you");
            yield return Tap(Key.Escape);
            map.ClearSurfacePins();

            // A key held a little long repeats its letter.
            Input(default,Key.K);
            yield return null;
            InputSystem.QueueTextEvent(keys,'k');
            InputSystem.Update();
            Require(map.Naming && map.Draft=="Place 1","the key that opened the card does not type into it");
            Input();
            InputSystem.QueueTextEvent(keys,'k');
            InputSystem.Update();
            Require(map.Draft=="k","the next letter does");
            yield return Tap(Key.Escape);
            yield return Tap(Key.Escape);
            Require(!map.Open && !game.Paused && map.SurfacePinCount(world)==0,"on foot one Escape leaves the map");
        }
    }
}
