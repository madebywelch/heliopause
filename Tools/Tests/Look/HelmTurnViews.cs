using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        // One turn left and one right at Swift's helm with the horizon in sight.
        // ffmpeg -f mjpeg -framerate 30 -i turn.txt -i minute-helm-turn.wav turn.mp4
        [LookView("helm-turn")]
        static IEnumerator HelmTurn(Vector3 spot,Vector3 light)
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            game.HelmAction("Engine");
            game.Settings.music=0;
            game.Settings.terrainAlerts=false;
            game.Settings.steer=false;
            // It would take the controls between the turns.
            game.Settings.safeAutopilot=false;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            Set(hud,"ShowFps",false);
            Time.captureDeltaTime=1f/30;
            yield return Frames(150);
            var site=LandingSite.Current;
            game.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+900,Vector3.forward*45);
            game.StopTurn(Quaternion.identity);
            yield return Frames(90);
            float Tilt() => Mathf.Asin(game.eyes.transform.right.y)*Mathf.Rad2Deg;
            float left=0,right=0,straight=0,after=0,rest=0;
            var image=new Texture2D(1920,1080,TextureFormat.RGB24,false);
            int n=0;
            using(var film=File.Create(Path.Combine(Folder,"turn.txt")))
                yield return Minute("helm-turn",11,t=>
                {
                    float tilt=Tilt();
                    if(t<1) straight=Mathf.Max(straight,Mathf.Abs(tilt));
                    else if(t<6) { left=Mathf.Max(left,tilt); after=Mathf.Min(after,tilt); }
                    else { right=Mathf.Min(right,tilt); rest=Mathf.Max(rest,tilt); }
                    // Roll in, pull round, roll out. Then the same to the other side.
                    bool turn=t>1 && t<4 || t>6 && t<9, port=t<5;
                    var keys=new List<Key>{Key.W};
                    if(turn) keys.Add(port?Key.LeftArrow:Key.RightArrow);
                    float bank=turn?port?28:-28:0;
                    if(Mathf.Abs(bank-game.Bank)>6) keys.Add(bank>game.Bank?Key.Q:Key.E);
                    // Hold the horizon in the window.
                    if(Mathf.Abs(game.Attitude.y)>2) keys.Add(game.Attitude.y>0?Key.UpArrow:Key.DownArrow);
                    Press(keys.ToArray());
                    if(n%15==0) Debug.Log($"LOOK turn {t:F1}s tilt {tilt:F2} bank {game.Bank:F1} nose {game.Attitude.y:F1} heading {game.Attitude.x:F1} eye {game.eyes.transform.localPosition:F3}");
                    if(n==0) Save("turn-straight");
                    if(n==105) Save("turn-left");
                    if(n==255) Save("turn-right");
                    n++;
                    Grab(image);
                    var frame=image.EncodeToJPG(85);
                    film.Write(frame,0,frame.Length);
                });
            Press();
            UnityEngine.Object.Destroy(image);
            float end=Mathf.Abs(Tilt());
            Debug.Log($"LOOK turn left {left:F2} right {right:F2} straight {straight:F2} swing after left {after:F2} after right {rest:F2} end {end:F2}");
            Expect(left is >8 and <12.1f && right is <-8 and >-12.1f,"the head tips into both turns");
            Expect(straight<.05f && end<.05f,"the head is level in straight flight");
            Expect(after>-.05f && rest<.05f,"no swing to the other side");

            // The same turn with Head movement at zero.
            game.Settings.bob=0;
            float still=0;
            for(int i=0;i<60;i++) { Press(Key.W,Key.Q,Key.LeftArrow); yield return Frames(1); still=Mathf.Max(still,Mathf.Abs(Tilt())); }
            Press();
            Expect(still<.01f,"Head movement at zero keeps it still");
        }
    }
}
