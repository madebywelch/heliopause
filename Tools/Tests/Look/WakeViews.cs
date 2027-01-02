using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("swift-wake")]
        static IEnumerator SwiftWake(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Wear(Outfit.Clothes);
            game.Equip(true);
            game.BeginQuests(null);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=game.Settings.markers=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            float step=Time.captureDeltaTime;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            IEnumerator StartWake(float seconds)
            {
                Press();
                Board(game.Hull.Deck.Spawn,110,0);
                yield return Frames(8);
                game.WakeInSwift(seconds);
                Expect(game.Bunk.Waking,"clear aisle from Swift's pillow");
                yield return Frames(1);
            }
            foreach(var (label,hz,seconds) in new[]{("calm",30,3.45f),("calm60",60,3.45f),("quick",30,2.6f)})
            {
                Time.captureDeltaTime=1f/hz;
                yield return StartWake(seconds);
                using var film=File.Create(Path.Combine(Folder,label+".mjpeg"));
                // Minute records 30 frames per nominal second.
                yield return Minute(label,(seconds+.5f)*hz/30,_=>
                {
                    Grab(image);
                    var frame=image.EncodeToJPG(90);
                    film.Write(frame,0,frame.Length);
                });
                Expect(game.Seat==Expedition.Station.Walking && !game.ChangingSeat,"standing after wake");
            }
            foreach(int frame in new[]{1,14,34,52,73,94})
            {
                yield return StartWake(3.45f);
                yield return Frames(frame);
                Press(frame%2==0 ? Key.W : Key.E);
                yield return Frames(2);
                Expect(game.Seat==Expedition.Station.Walking && !game.ChangingSeat &&
                    Vector3.Distance(game.transform.position,game.Hull.Deck.BerthApproach)<.25f,"wake cut "+frame);
                Press(Key.W);
                var before=game.transform.position;
                yield return Frames(6);
                Expect(Vector3.Distance(before,game.transform.position)>.04f,"stride after cut "+frame);
            }
            Press();
            Time.captureDeltaTime=step;
            UnityEngine.Object.Destroy(image);
        }
    }
}
