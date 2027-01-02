using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("helm-survey")]
        static IEnumerator HelmSurvey(Vector3 spot,Vector3 light)
        {
            game.enabled=true;
            game.Settings.music=0;
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            groundEast=LandingSite.Current.East;
            groundNorth=LandingSite.Current.North;
            Time.captureDeltaTime=1f/30;
            var screen=game.avionics.transform.Find("MFD 1");
            var view=game.eyes;
            float normal=view.fieldOfView;
            var frame=new Texture2D(1280,720,TextureFormat.RGB24,false);
            foreach(string sky in new[]{"day","night"})
            {
                game.enabled=true;
                view.fieldOfView=normal;
                for(int i=0;i<2000;i++)
                {
                    var sun=SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,BinarySystem.Time);
                    if(sky=="day" ? sun.Direction.y>.35f && sun.Visibility>.99f : sun.Direction.y<-.4f) break;
                    BinarySystem.Reset(BinarySystem.Time+SolarSystem.Period/2000);
                }
                Drop(135,0,Quaternion.identity,true);
                Call(game,"RequestHatch",false);
                yield return Frames(90);
                game.enabled=false;
                var eye=view.transform.position;
                view.transform.LookAt(screen.position,view.transform.up);
                float close=2*Mathf.Rad2Deg*Mathf.Atan2(.24f*screen.lossyScale.x,Vector3.Distance(eye,screen.position));
                view.fieldOfView=close;
                yield return Frames(24);

                int redraws=0,held=0;
                double render=0,cached=0;
                SwiftSurvey.Sample=(redraw,ms)=>{
                    if(redraw) { redraws++; render+=ms; }
                    else { held++; cached+=ms; }
                };
                string size="glass";
                void Step(int i)
                {
                    if(i==30) game.damage.Contact(LandingGear.Feet[0],Vector3.up,8,2);
                    if(i==66) Call(game,"RequestHatch",true);
                    if(i==108)
                    {
                        var damage=game.damage;
                        if(damage.skin.Surface(new(-8,.6f,-2),Vector3.right,out var skin))
                            damage.Contact(skin,Vector3.right,40,0,true);
                    }
                    if(i==150)
                    {
                        Call(game,"RequestHatch",false);
                        game.damage.Service();
                    }
                    if(i>=66)
                    {
                        Set(game,"slide",Mathf.Clamp01(Mathf.Min(i-66,171-i)/21f));
                        Call(game,"MoveHatch");
                    }
                    if(i is 24 or 60 or 144 or 198)
                    {
                        string state=i==24?"calm":i==60?"leg":i==144?"three":"repaired";
                        Save($"helm-{sky}-{size}-{state}");
                        Debug.Log($"LOOK helm {sky} {state} legs {game.damage.LegsIntact} hatch {game.SideHatchOpen} holes {game.damage.LeakCount} sites {game.damage.SurveySites(operating:true).Count}");
                    }
                }
                if(sky=="day")
                {
                    using var film=System.IO.File.Create(System.IO.Path.Combine(Folder,"helm.mjpg"));
                    int i=0;
                    yield return Minute("helm",7,_=>{
                        Step(i++);
                        Grab(frame);
                        var jpg=frame.EncodeToJPG(94);
                        film.Write(jpg,0,jpg.Length);
                    });
                }
                else for(int i=0;i<210;i++) { Step(i); yield return Frames(1); }
                SwiftSurvey.Sample=null;
                size="seat";
                view.fieldOfView=normal;
                for(int i=0;i<210;i++) { Step(i); yield return Frames(1); }
                Debug.Log($"LOOK helm {sky} editor CPU including submission {redraws} redraws {render/Mathf.Max(1,redraws):F4} ms, {held} held {cached/Mathf.Max(1,held):F4} ms");
            }
            Object.Destroy(frame);
            view.fieldOfView=normal;
            Time.captureDeltaTime=0;
            game.enabled=true;
        }

        [LookView("broken-leg")]
        static IEnumerator BrokenLegView(Vector3 spot,Vector3 light) => HelmCloseup(true);

        [LookView("layered-helm")]
        static IEnumerator LayeredHelm(Vector3 spot,Vector3 light) => HelmCloseup(false);

        static IEnumerator HelmCloseup(bool broken)
        {
            game.enabled=true;
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            groundEast=LandingSite.Current.East;
            groundNorth=LandingSite.Current.North;
            Drop(135,0,Quaternion.identity,true);
            yield return Frames(120);
            if(broken)
            {
                Drop(18,2,Quaternion.identity,true);
                game.damage.Contact(LandingGear.Feet[0],Vector3.up,8,2);
            }
            else Drop(135,2,Quaternion.Euler(-3,0,-14),true);
            yield return Frames(8);
            var screen=game.avionics.transform.Find("MFD 1");
            var eye=game.eyes.transform.position;
            // Frame the left glass from the seated eye, including its bezel.
            float height=.48f*screen.lossyScale.x;
            float fov=2*Mathf.Rad2Deg*Mathf.Atan2(height*.5f,Vector3.Distance(eye,screen.position));
            yield return Still(broken?"broken-leg":"layered-helm",eye,screen.position,game.eyes.transform.up,fov);
        }

        [LookView("layered-nav")]
        static IEnumerator LayeredNav(Vector3 spot,Vector3 light)
        {
            game.enabled=true;
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            game.avionics.RestorePages(default);
            yield return Frames(120);
            var screen=game.avionics.transform.Find("MFD 0");
            var eye=game.eyes.transform.position;
            float height=.48f*screen.lossyScale.x;
            float fov=2*Mathf.Rad2Deg*Mathf.Atan2(height*.5f,Vector3.Distance(eye,screen.position));
            yield return Still("layered-nav",eye,screen.position,game.eyes.transform.up,fov);

            game.avionics.OpenOreScanner();
            game.avionics.Pulse();
            var sweep=game.avionics.Minerals;
            for(int i=0;i<180 && sweep.Running && sweep.Across<.4f;i++) yield return Frames(1);
            yield return Still("layered-scan",eye,screen.position,game.eyes.transform.up,fov);
        }

        [LookView("swift-vertical-speed")]
        static IEnumerator SwiftVerticalSpeed(Vector3 spot,Vector3 light)
        {
            game.enabled=true;
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            game.Settings.terrainAlerts=true;
            game.Settings.safeAutopilot=false;
            groundEast=LandingSite.Current.East;
            groundNorth=LandingSite.Current.North;
            Drop(135,0,Quaternion.identity,true);
            yield return Frames(120);
            Time.captureDeltaTime=1f/30;
            var screen=game.avionics.transform.Find("MFD 1");
            IEnumerator Frame(string name)
            {
                var eye=game.eyes.transform.position;
                float height=.42f*screen.lossyScale.x;
                float fov=2*Mathf.Rad2Deg*Mathf.Atan2(height*.5f,Vector3.Distance(eye,screen.position));
                yield return Still(name,eye,screen.position,game.eyes.transform.up,fov);
            }
            Drop(105,-12,Quaternion.identity,true);
            yield return Frames(8);
            yield return Frame("swift-climb");
            // Capture the brake estimate between terrain scans, before PULL UP takes the row.
            Drop(92,31,Quaternion.identity,true);
            Set(game.Warning,"scan",.15f);
            yield return Frames(3);
            yield return Frame("swift-brake");
        }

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
