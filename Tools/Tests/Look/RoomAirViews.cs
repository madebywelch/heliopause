using System.Collections;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    // The page with the air of the rooms, for each ship with HELIOPAUSE_SHIP.
    public static partial class LookViews
    {
        static IEnumerator AirPage(string label)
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
            if(onFlight) yield return Still(label);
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

        [LookView("room-air")]
        static IEnumerator RoomAir(Vector3 spot,Vector3 light)
        {
            game.enabled=true;
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            string ship=game.ObservedHull.Name.ToLowerInvariant();
            yield return AirPage($"room-air-{ship}-whole");
            game.damage.RackHatch();
            yield return AirPage($"room-air-{ship}-leak");
        }
    }
}
