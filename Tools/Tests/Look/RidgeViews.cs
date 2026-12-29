using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("ridge-flight")]
        static IEnumerator RidgeFlight(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            game.enabled=false;
            Set("InOrbit",false);
            Set("Exterior",false);
            BinarySystem.Reset(0);
            // North from the shoulder above the first landing, under a passing front.
            const double x=-11000,z=-47000;
            const int clock=11645;
            double lat=x/OceanWorld.Radius,lon=z/OceanWorld.Radius;
            float ground=OceanWorld.IntactHeight(x,z);
            var air=game.weather.Airflow;
            var point=OceanWorld.Point(lat,lon);
            foreach(int agl in new[]{800,2000})
            {
                float h=ground+agl;
                game.Local.ManualEntry(lat,lon,h,Vector3.zero);
                game.StopTurn(Quaternion.Euler(agl==800?4:10,0,0));
                air.Seek(clock,h,point);
                var eye=KestrelHelm.Seat+KestrelHelm.Eye;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.identity);
                for(int i=0;i<120;i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
                Debug.Log($"LOOK ridge {x},{z} ground {ground} agl {agl} hour {air.Seconds} storm {air.Storm} cover {air.Coverage} beamCover {Shader.GetGlobalVector("_LocalSun").w} rain {air.Rain} visibility {air.Visibility}");
                yield return Still("ridge-after-"+agl,eye,eye+Vector3.forward,Vector3.up,66);
            }
            FarOwner();
            yield return FarRest(90);
            yield return Settle("ridge-orbit");
            game.enabled=true;
        }
    }
}
