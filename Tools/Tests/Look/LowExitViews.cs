using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        // F after a descent: twice in a low hover, once on the ground, in cruise,
        // higher up and when nobody came down. Draws the answer at 5 m.
        [LookView("low-exit")]
        static IEnumerator LowExit(Vector3 spot,Vector3 light)
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            game.HelmAction("Engine");
            var hud=game.GetComponent<Instruments>();
            Set(hud,"ShowFps",false);
            hud.enabled=true;
            game.Settings.hud=true;
            Time.captureDeltaTime=1f/30;
            yield return Frames(150);
            var site=LandingSite.Current;
            bool Seated() => game.Seat==Expedition.Station.Helm;
            string Now() => FormattableString.Invariant($"seat {game.Seat}, gap {game.Local.Clearance:F1} m, flying {game.Hovering}, says '{game.Answer}'");
            void Must(bool ok,string what)
            {
                Debug.Log($"LOOK {(ok?"PASS":"FAIL")} {what}, {Now()}");
                if(!ok) throw new InvalidOperationException(what+", "+Now());
            }
            IEnumerator Hover(float above)
            {
                Press();
                SitMinute(Expedition.Station.Helm);
                Set("Cruising",false);
                Set("Holding",true);
                game.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+above,Vector3.zero);
                game.StopTurn(site.Pose);
                // The descent before this one is over.
                Set(game,"sankAt",float.NegativeInfinity);
                yield return Frames(45);
                Must(Seated() && game.Hovering,"hovers");
            }
            IEnumerator Sink(Func<bool> there)
            {
                Press(Key.C);
                for(int i=0;i<1500 && !there();i++) yield return Frames(1);
                Must(there(),"came down");
            }

            foreach(float height in new[]{5f,20f})
            {
                yield return Hover(height+4);
                yield return Sink(()=>game.Local.Clearance<=height);
                Press();
                yield return Frames(2);
                yield return Tap(Key.F);
                Must(Seated() && game.Answer.StartsWith($"Still {game.Local.Clearance:0} m up.",StringComparison.Ordinal),$"first F at {height} m tells the height");
                yield return Frames(20);
                if(height==5) Save("low-exit");
                yield return Tap(Key.F);
                Must(!Seated() && game.Hovering,$"second F at {height} m gets up");
                yield return Frames(30);
            }

            yield return Hover(9);
            yield return Sink(()=>game.Local.Clearance<=6);
            Press(Key.C,Key.F); yield return Frames(1);
            Press(Key.C); yield return Frames(3);
            Must(Seated(),"first F with C held tells the height");
            Press(Key.C,Key.F); yield return Frames(1);
            Press(Key.C); yield return Frames(1);
            Must(!Seated(),"second F with C held gets up");

            yield return Hover(4);
            yield return Sink(()=>!game.Hovering);
            Press();
            yield return Frames(1);
            yield return Tap(Key.F);
            Must(!Seated(),"F on the ground gets up at once");

            yield return Hover(12);
            yield return Tap(Key.F);
            Must(!Seated(),"F without a descent gets up at once");

            yield return Hover(60);
            yield return Sink(()=>game.Local.Clearance<=50);
            Press();
            yield return Tap(Key.F);
            Must(!Seated(),"F at 50 m gets up at once");

            yield return Hover(24);
            yield return Sink(()=>game.Local.Clearance<=20);
            Press(Key.W); yield return Frames(20);
            yield return Tap(Key.Z);
            Press();
            Must(game.Cruising && game.Local.Clearance is >1 and <30,"cruises low");
            yield return Tap(Key.F);
            Must(!Seated(),"F in cruise gets up at once");
        }
    }
}
