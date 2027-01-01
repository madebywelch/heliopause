using System.Collections;
using UnityEngine;

namespace Heliopause
{
    // The page with the air of the rooms, for each ship with HELIOPAUSE_SHIP.
    public static partial class LookViews
    {
        static IEnumerator AirPage(string label) => PlayerViews.AirPage(game,label,Frames,Still,Still);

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
