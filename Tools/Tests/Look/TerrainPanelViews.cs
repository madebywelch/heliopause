using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("descent-panels")]
        static IEnumerator DescentPanels(Vector3 spot,Vector3 light)
        {
            game.enabled=true;
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            var hud=game.GetComponent<Instruments>();
            Set(hud,"ShowFps",false);
            hud.enabled=true;
            game.Settings.terrainAlerts=true;
            groundEast=LandingSite.Current.East;
            groundNorth=LandingSite.Current.North;
            Drop(120,0,Quaternion.identity,true);
            yield return Frames(140);
            Drop(55,29,Quaternion.identity,false);
            yield return Frames(8);
            game.enabled=false;
            Debug.Log($"LOOK descent {game.Warning.Text} at {game.Warning.Seconds} seconds");
            Save("descent-window");
            var panel=game.avionics.transform.Find("MFD 1");
            float distance=.48f*panel.lossyScale.x;
            yield return Still("descent-flight",panel.position-panel.forward*distance,panel.position,panel.up,40);
            game.pointer.Inspect(game,false);
            yield return Frames(20);
            Save("descent-navigation");
            game.pointer.CloseMap();
            game.enabled=true;
        }
    }
}
