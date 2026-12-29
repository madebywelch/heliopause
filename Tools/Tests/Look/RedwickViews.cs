using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("rime-redwick")]
        static IEnumerator RedwickStudy(Vector3 spot,Vector3 light)
        {
            deadline+=2400;
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=LifeLake.Home;
            Set("InOrbit",false);
            double globe=OceanWorld.Radius;
            // Launch seed 1. A natural lull at peak out, with separate weather and orbit clocks.
            var lake=LifeLake.Nearest(340269.62,1569937.36,1,out var mouth);
            if(lake==null || mouth.Tower) throw new InvalidOperationException("Redwick mouth moved");
            const float seconds=57600;
            BinarySystem.Reset(9107.86);
            var side=new Vector2(-mouth.Along.y,mouth.Along.x);
            double e=mouth.East+34*side.x,n=mouth.North+34*side.y;
            game.Local.ManualEntry(e/globe,n/globe,OceanWorld.IntactHeight(e,n)-LandingGear.Feet[0].y,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.Airflow.Seek(seconds,mouth.Height,OceanWorld.Point(e/globe,n/globe));
            var from=side*1.18f+mouth.Along*.38f;
            var eye=Place(mouth.East+from.x,mouth.North+from.y,mouth.Height+1.25f);
            var target=Place(mouth.East,mouth.North,mouth.Height-.04f);
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            game.eyes.fieldOfView=51;
            IEnumerator Settle(int frames)
            {
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    game.Fauna.Tick(1f/30);
                    yield return Frames(1);
                }
                var day=WorldClimate.DayAt(3,mouth.East/globe,mouth.North/globe,mouth.Height,BinarySystem.Time);
                var tide=lake.Tide(BinarySystem.Time);
                Debug.Log(FormattableString.Invariant($"LOOK Redwick seed {OceanWorld.Seed(3)} at {mouth.East:F2},{mouth.North:F2} epoch {BinarySystem.Time:F2} air {game.weather.LocalAir.Seconds:F2} wind {game.weather.LocalAir.SurfaceWind.magnitude:F2} C {day.Now:F2} sun {game.Sun.Direction.y:F2} visible {game.Sun.Visibility} out {tide.Out(mouth.Set)} flow {tide.Draught:F3}"));
            }
            yield return Settle(180);
            Save("redwick-awake");
            Tremor.Feel(mouth.East+from.x,mouth.North+from.y,Tremor.Step);
            yield return Settle(18);
            Save("redwick-shut");
        }
    }
}
