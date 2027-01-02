using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("suit-temperatures")]
        static IEnumerator SuitTemperatures(Vector3 spot,Vector3 light)
        {
            Resize(1920,1080);
            yield return VesperGauge();
        }

        // The Dray carries the trike. Keep the player's camera and live visor.
        [LookView("suit-gauge")]
        static IEnumerator SuitGauge(Vector3 spot,Vector3 light)
        {
            yield return VesperGauge();
            Resize(1280,800);
            game.Settings.celsius=false;
            Set(game,"suitSeconds",270d);
            yield return Frames(24);
            Save("02-refilling");
            game.Settings.celsius=true;
            Resize(1920,1080);
            yield return SnowChecks.Run(game,"snow-visor-gauge",Frames,Save);

            Resize(2560,1080);
            game.Wear(Outfit.Field);
            Set(game,"suitSeconds",550d);
            InSpace(145000,.35f);
            var side=game.Hull.Side;
            Stand(side.Landing,0,0);
            Call(game,"RequestHatch",true);
            yield return Frames(140);
            Stand(side.Doorway,0,0);
            game.Walk.Begin(Vector3.zero);
            Set(Walk,"at",side.Doorway+side.Out*11+Vector3.up*3);
            yield return Turn(()=>side.Doorway,90);
            yield return Frames(10);
            Save("06-spacewalk");
        }

        static IEnumerator VesperGauge()
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            game.Settings.hud=true;
            game.Settings.celsius=true;
            game.Wear(Outfit.Field);
            yield return Home();
            Place(new Vector3(18,0,-25),-34);
            Set(game,"suitSeconds",600d);
            yield return Frames(100);
            Save("01-vesper");
        }
    }
}
