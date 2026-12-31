using System.Collections;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("safe-flight")]
        static IEnumerator SafeFlight(Vector3 spot,Vector3 light)
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            game.HelmAction("Engine");
            game.Settings.music=0;
            game.Settings.terrainAlerts=false;
            game.Settings.steer=false;
            Helmet(false);
            Time.captureDeltaTime=1f/30;
            yield return Frames(150);
            var site=LandingSite.Current;
            game.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+130,Vector3.zero);
            game.StopTurn(Quaternion.Euler(32,0,0));
            Face(-10,23);
            yield return Frames(50);
            game.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+130,Vector3.down*70);
            var image=new Texture2D(1920,1080,TextureFormat.RGB24,false);
            bool saved=false;
            using(var film=File.Create(Path.Combine(Folder,"rescue.txt")))
                yield return Minute("rescue",6,t=>
                {
                    Face(-10,23);
                    Press();
                    if(game.SafeBraking && !saved && game.PilotSpeed<45)
                    {
                        Save("autopilot");
                        saved=true;
                    }
                    Grab(image);
                    var frame=image.EncodeToJPG(79);
                    film.Write(frame,0,frame.Length);
                });
            Object.Destroy(image);
            Debug.Log($"LOOK autopilot {saved}, speed {game.PilotSpeed:F2}, gap {game.Local.Clearance:F1}, hull {game.damage.Integrity:F1}");
        }
    }
}
