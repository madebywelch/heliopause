using System.Collections;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("descent-film")]
        static IEnumerator DescentFilm(Vector3 spot,Vector3 light)
        {
            game.enabled=true;
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            var hud=game.GetComponent<Instruments>();
            Set(hud,"ShowFps",false);
            hud.enabled=true;
            game.Settings.music=0;
            game.Settings.terrainAlerts=true;
            game.Settings.warnings=.85f;
            groundEast=LandingSite.Current.East;
            groundNorth=LandingSite.Current.North;
            Drop(101,0,Quaternion.identity,true);
            yield return Frames(160);
            int frame=0;
            yield return Minute("terrain-call",5.5f,t=>{
                if(frame==12) Drop(101,16,Quaternion.identity,false);
                File.WriteAllBytes(Path.Combine(Folder,$"call{frame++:000}.jpg"),Jpeg());
            });
        }
    }
}
