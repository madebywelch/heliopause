using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The five states of a Dray in the building, from one place in low sun, and one
        // from inside her ribs.
        // HELIOPAUSE_SHIP=Swift HELIOPAUSE_LOOK_VIEWS=slip-dray bash Tools/Tests/Look/render.sh . "$OUT"
        [LookView("slip-dray")]
        static IEnumerator OnTheSlip(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Swift || game.Crew.Active) throw new InvalidOperationException("Use a solo Swift");
            Helmet(false);
            BinarySystem.Reset(0);
            Place place=default;
            for(uint seed=1;seed<=60;seed++)
            {
                game.Local.Park(LandingSite.Find(seed));
                if(Site(ShipType.Dray.Gear,out place)) break;
            }
            if(place.Level==0) throw new InvalidOperationException("No flat second berth");
            game.StopTurn(LandingSite.Current.Pose);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return Frames(150);
            BinarySystem.Reset(BinarySystem.Time+DuskEpoch());
            yield return Frames(30);
            game.enabled=false;
            if(!CrewCoordinates.Relative(game.Berth,place,out var at,out var turn)) throw new InvalidOperationException("Wrong planet");
            var stand=new GameObject("Slip").transform;
            stand.SetPositionAndRotation(at,turn);
            var slip=DraySlip.Raise(stand,game.eyes.transform);
            var home=game.transform.position;
            var sun=stand.InverseTransformDirection(-RenderSettings.sun.transform.forward);
            float side=sun.x<0 ? -1 : 1;
            Debug.Log($"LOOK slip sun={sun} side={side}");
            void Look(Vector3 eye,Vector3 target,float fov)
            {
                game.eyes.transform.SetPositionAndRotation(stand.TransformPoint(eye),Quaternion.LookRotation(stand.TransformDirection(target-eye)));
                game.eyes.fieldOfView=fov;
            }
            void Cost(string label) => Debug.Log($"LOOK slip {label} state={slip.State} level={slip.Standing.First().Transform.parent.name} own triangles={slip.Standing.Sum(p=>(long)p.Mesh.GetIndexCount(0)/3)} own draws={slip.Standing.Count()} frame triangles={UnityEditor.UnityStats.triangles} frame draws={UnityEditor.UnityStats.drawCalls}");
            var eye=new Vector3(side*19,2.4f,27);
            // The pilot stays behind the camera, or his suit fills the picture.
            game.transform.position=stand.TransformPoint(eye*1.25f);
            for(int state=1;state<=DraySlip.States;state++)
            {
                slip.State=state;
                Look(eye,new(0,1.9f,2.5f),38);
                yield return Settle("slip-dray-"+state);
                Cost("near");
                foreach(float far in new[]{60f,200f,450f})
                {
                    Look(eye.normalized*far,Vector3.up*2,46);
                    yield return Frames(20);
                    Cost($"{far} m");
                }
            }
            slip.State=2;
            game.transform.position=stand.TransformPoint(new Vector3(.5f,1.6f,-16));
            Look(new(.5f,1.62f,-7),new(-.3f,1.75f,5),70);
            yield return Settle("slip-dray-inside");
            Cost("inside");
            UnityEngine.Object.Destroy(stand.gameObject);
            game.transform.position=home;
            game.enabled=true;
        }
    }
}
