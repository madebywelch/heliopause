using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        static IEnumerator SurfacePins(int destination)
        {
            var map=game.Map;
            int target=game.Route.TargetWorld;
            bool course=map.WaypointSet;
            var freight=game.Manifest.Focus;
            IEnumerator RightClick(Vector2 point)
            {
                var state=new MouseState { position=point };
                InputSystem.QueueStateEvent(mouse,state.WithButton(MouseButton.Right));
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(mouse,new MouseState {position=point});
                InputSystem.Update();
                yield return null;
            }
            IEnumerator Focus()
            {
                yield return Tap(Key.M);
                for(int i=0;i<2;i++)
                {
                    var label=map.WorldLabel(destination);
                    yield return Click(label.width>0?label.center:map.WorldPixel(destination));
                }
                Require(map.FocusedWorld==destination,"double-click opens planet view");
            }
            Require(!map.SetSurfacePin(-1,0,0) && !map.SetSurfacePin(destination,double.NaN,0) &&
                !map.SetSurfacePin(destination,0,Math.PI+.001) && !map.SetSurfacePin(destination,1.6,0),
                "reject invalid surface coordinates");
            int other=OceanWorld.World;
            for(int i=0;i<StarMap.SurfacePinLimit;i++) map.SetSurfacePin(other,0,.1*i);
            Require(!map.SetSurfacePin(other,0,1.5) && map.SurfacePinCount(other)==StarMap.SurfacePinLimit &&
                map.SetSurfacePin(other,0,0) && map.SurfacePinCount(other)==StarMap.SurfacePinLimit &&
                map.TrySurfacePin(other,0,out _,out var first) && first==.1 &&
                map.TrySurfacePin(other,out _,out var last) && last==0,
                "a full planet refuses a ninth pin but can promote an existing coordinate");
            map.ClearSurfacePins();
            Require(map.SetSurfacePin(other,.12,-.9),"independent home pin");
            yield return Focus();
            var center=map.WorldPixel(destination);
            float unit=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            yield return RightClick(center+Vector2.right*310*unit);
            Require(!map.TrySurfacePin(destination,out _,out _),"a miss on empty space leaves the globe unchanged");
            var offset=center+new Vector2(83,31)*unit;
            yield return RightClick(offset);
            Require(map.TrySurfacePin(destination,out var lat,out var lon),"place surface pin");
            yield return RightClick(center);
            Require(map.TrySurfacePin(destination,out var moved,out var east) &&
                map.SurfacePinCount(destination)==2 && Math.Abs(lat-moved)+Math.Abs(lon-east)>.01,
                "right-click elsewhere adds a second tracked pin");
            yield return Click(offset);
            Require(map.TrySurfacePin(destination,out var activeLat,out var activeLon) &&
                activeLat==lat && activeLon==lon && map.SurfacePinCount(destination)==2,
                "clicking an earlier pin makes it active without duplicating it");
            yield return Tap(Key.M);
            Require(map.TrySurfacePin(destination,out activeLat,out activeLon) && activeLat==lat && activeLon==lon,
                "closing the map retains the tracked point");
            yield return Focus();
            yield return RightClick(map.WorldPixel(destination));
            Require(map.TrySurfacePin(destination,out activeLat,out activeLon) &&
                activeLat==moved && activeLon==east && map.SurfacePinCount(destination)==1,
                "removing the active pin restores the previously tracked one");
            yield return Click(map.ClearPinButton.center);
            Require(!map.TrySurfacePin(destination,out _,out _) && map.TrySurfacePin(other,out lat,out lon) &&
                lat==.12 && lon==-.9,"inspector clears only the selected world's pin");
            map.ClearSurfacePin(other);
            yield return Tap(Key.M);
            Require(!map.Open && map.WaypointSet==course && game.Route.TargetWorld==target &&
                !game.Route.Active && !game.Route.Assisting && game.Manifest.Focus==freight,
                "surface pins leave course, warp and freight untouched");
        }
    }
}
