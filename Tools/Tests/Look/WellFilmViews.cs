using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        // HELIOPAUSE_SHIP=Turnstone HELIOPAUSE_LOOK_SIZE=1280x720 HELIOPAUSE_LOOK_VIEWS=well-film
        [LookView("well-film")]
        static IEnumerator WellFilm(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Turnstone) throw new InvalidOperationException("Select Turnstone");
            const int fps=24;
            Time.captureDeltaTime=1f/fps;
            BinarySystem.Reset(BinarySystem.Time+DuskEpoch());
            Call(game,"SetStation",Expedition.Station.Helm);
            Set(game,"Exterior",true);
            yield return Frames(48);
            groundEast=game.Latitude*OceanWorld.Radius;
            groundNorth=game.SurfaceAngle*OceanWorld.Radius;
            light=-RenderSettings.sun.transform.forward;
            var yaw=Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg-53;
            int frame=0;
            IEnumerator Film(int count,Vector3 eye,Vector3 aim,float lens,bool record=true)
            {
                for(int i=0;i<count;i++)
                {
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
                    game.eyes.fieldOfView=lens;
                    yield return Frames(1);
                    if(!record) continue;
                    if(frame%6==0) Debug.Log($"LOOK well-film {frame} clearance {game.Local.Clearance:F2} clock {game.Well.Clock:F2} depth {game.Well.Depth:F2}");
                    Save($"well-{frame++:D4}");
                }
            }
            var side=new Vector3(22,1.4f,11);
            var centre=new Vector3(0,3.65f,.6f);
            yield return Film(16,side,centre,34,false);
            Drop(4,1.5f,Quaternion.Euler(0,yaw,0),true);
            Press(Key.C);
            yield return Film(3*fps,side,centre,34);
            Press();
            yield return Frames(72);
            if(!game.WellAction(WellOrder.Start)) throw new InvalidOperationException($"Drill refused, landed {game.FreightLanded}, legs {game.damage.LegsIntact}");
            // Advance only between shots. Let the camera meter settle before each cut.
            void Advance(float to)
            {
                for(int i=0;i<60 && game.Well.Clock<to;i++) game.Drill.Power(game,.5f);
                if(game.Well.Clock<to) throw new InvalidOperationException($"Rig stopped at {game.Well.Clock}");
            }
            Advance(8.5f);
            var wide=new Vector3(24,1.3f,7);
            var mast=new Vector3(0,5.45f,.8f);
            yield return Film(24,wide,mast,40,false);
            yield return Film(8*fps,wide,mast,40);
            Advance(39);
            var close=new Vector3(6.1f,-.18f,3.4f);
            var bit=new Vector3(.85f,-.55f,2.35f);
            yield return Film(24,close,bit,40,false);
            yield return Film(6*fps,close,bit,40);
            if(game.Well.Depth<=0 || game.Model.Rig.Works["tower"]!=1) throw new InvalidOperationException("No drilling");
        }
    }
}
