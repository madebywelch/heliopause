using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("rime-menders")]
        static IEnumerator MenderWatch(Vector3 spot,Vector3 light)
        {
            deadline+=2400;
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=LifeLake.Home;
            Set("InOrbit",false);
            double globe=OceanWorld.Radius;
            var lake=LifeLake.Nearest(340269.62,1569937.36,1,out var wick);
            var party=new FaunaContact[8];
            const double peak=9114,air=57606;
            var tide=lake.Tide(peak);
            var tower=lake.Mouths.Where(m=>m.Tower && m.Set==wick.Set)
                .OrderByDescending(m=>LifeFrost.Watch(lake,m,peak,air,party))
                .ThenBy(m=>Math.Abs(m.Index-wick.Index)).First();
            var pose=Quaternion.LookRotation(new Vector3(-tower.Along.y,0,tower.Along.x));
            double e=tower.East+34*tower.Along.x,n=tower.North+34*tower.Along.y;
            game.Local.ManualEntry(e/globe,n/globe,OceanWorld.IntactHeight(e,n)-LandingGear.Feet[0].y,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            var root=Place(tower.East,tower.North,tower.Height);
            var point=OceanWorld.Point(e/globe,n/globe);
            double recall=lake.Recall();
            Debug.Log(FormattableString.Invariant($"LOOK Menders seed {OceanWorld.Seed(3)} tower {tower.East:F2},{tower.North:F2} Redwick {wick.East:F2},{wick.North:F2} recall {recall:F2} intake {tide.Turn:F2}"));
            IEnumerator See(string name,double epoch,int frames,bool close)
            {
                BinarySystem.Reset(epoch-frames/30d);
                game.weather.Airflow.Seek((float)(air-frames/30d),tower.Height,point);
                int count=LifeFrost.Watch(lake,tower,epoch,air,party);
                var target=root+pose*new Vector3(0,.32f,1.6f);
                var eye=root+pose*new Vector3(1.2f,1.35f,5);
                if(close && count>0)
                {
                    var a=party.Take(count).OrderByDescending(p=>p.CarryingFrost).ThenByDescending(p=>p.Feeding).First();
                    var local=pose*a.Position;
                    target=root+local+Vector3.up*(LifeLake.Floor(tower.East+local.x,tower.North+local.z)-tower.Height+.15f);
                    eye=target+pose*new Vector3(1.04f,.54f,1.27f);
                }
                else if(count>0) eye=root+pose*new Vector3(1.4f,1.6f,10);
                game.eyes.fieldOfView=close?37:52;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    game.Fauna.Tick(1f/30);
                    yield return Frames(1);
                }
                count=LifeFrost.Watch(lake,tower,BinarySystem.Time,game.weather.Airflow.SeaTime,party);
                Debug.Log(FormattableString.Invariant($"LOOK {name} epoch {BinarySystem.Time:F2} weather {game.weather.Airflow.Seconds:F2} wind {game.weather.LocalAir.SurfaceWind.magnitude:F2} flow {lake.Tide(BinarySystem.Time).Draught:F3} outside {count} scraping {party.Take(count).Count(a=>a.Feeding)} carrying {party.Take(count).Count(a=>a.CarryingFrost)}"));
                Save(name);
            }
            yield return See("mender-load",peak,180,true);
            yield return See("mender-home",recall+6,36,false);
            yield return See("mender-door",tide.Turn+30,36,false);
        }
    }
}
