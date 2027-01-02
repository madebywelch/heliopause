using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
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
