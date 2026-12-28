#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    // The flight of the owner out of the snow and back, on his way, at his hours, with
    // his eyes. snow-road takes a picture each second, from outside and from the seat.
    // It runs on older sources too, for the pictures of before.
    public static partial class SnowChecks
    {
        static readonly (double latitude,double longitude,double epoch,float clock,float altitude)[] Way=
        {
            (-0.016529997187459327,-0.030158691343747115,148.373,67084.375f,30),
            (-0.015079183005865037,-0.02967127313225768,259.0135,67195.0156f,63.61f),
            (-0.01504753263650548,-0.029671606998754093,263.1294,67199.1328f,66.186f),
            (-0.015032409437921756,-0.029671755191839486,265.3015,67201.3047f,66.932f)
        };

        static IEnumerator Road()
        {
            if(!Wanted("snow-road")) yield break;
            OceanWorld.World=0;
            game.weather.DebugPanel.Clear();
            var course=new Quaternion(-.02969382f,.71035153f,.00365869f,.70321095f);
            var look=new Quaternion(.25901726f,.27341545f,-.07671199f,.92318439f);
            var eye=new Vector3(-17.3226f,20.375f,-26.6796f);
            float pace=float.Parse(Environment.GetEnvironmentVariable("HELIOPAUSE_SITE_SEED") is "1" && only.Contains("snow-road-fast") ? "6" : "1");
            double first=Way[0].epoch, last=Way[3].epoch, span=last-first;
            int shot=0;
            // There as he flew it, then back over the same ground while the clock runs on.
            for(double s=0;s<=2*span+.01;s+=pace)
            {
                double at=first+(s<=span ? s : 2*span-s);
                int k=at<Way[1].epoch ? 0 : at<Way[2].epoch ? 1 : 2;
                var (a,b)=(Way[k],Way[k+1]);
                double t=Math.Clamp((at-a.epoch)/(b.epoch-a.epoch),0,1), slow=k==0 ? t*t*(3-2*t) : t;
                double lat=a.latitude+(b.latitude-a.latitude)*slow, lon=a.longitude+(b.longitude-a.longitude)*slow;
                float ground=Mathf.Max(0,OceanWorld.Height(lat*OceanWorld.Radius,lon*OceanWorld.Radius));
                float altitude=Mathf.Max(ground+26,Mathf.Lerp(a.altitude,b.altitude,(float)t));
                void Put()
                {
                    game.Local.ManualEntry(lat,lon,altitude,Vector3.zero);
                    game.StopTurn(course);
                    game.transform.position=new Vector3(0,.05f,3);
                }
                BinarySystem.Reset(first+s);
                Put();
                game.weather.Airflow.Seek((float)(Way[0].clock+s),altitude,OceanWorld.Point(lat,lon));
                if(s==0)
                {
                    game.enabled=true;
                    yield return frames(3);
                    game.enabled=false;
                    Put();
                }
                game.suit.gameObject.SetActive(false);
                foreach(var (name,from,turn,fov) in new[]{("out",eye,look,52f),("seat",new Vector3(0,2.64f,14.22f),Quaternion.LookRotation(new Vector3(0,-.44f,1.78f)),74f)})
                {
                    game.eyes.transform.SetPositionAndRotation(from,turn);
                    game.eyes.fieldOfView=fov;
                    yield return Run(s==0 ? 500 : 6,s==0 ? 1f/600 : 1f/12);
                    while(UnityEditor.ShaderUtil.anythingCompiling) yield return Run(1,1f/600);
                    save($"road-{name}-{shot:000}");
                }
                Log($"road {shot:000} at {lat:F5} {lon:F5} {SnowReading.Temperature(0,East,North,ground,ground):F1} C ground {ground:F0} m fall {Snow.Air.Fall:F2} rain {game.weather.Airflow.Rain:F2} lying {Snow.Lying:F2}");
                shot++;
            }
        }
    }
}
#endif
