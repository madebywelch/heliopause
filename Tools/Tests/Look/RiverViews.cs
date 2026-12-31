using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-river")]
        static IEnumerator VesperRiver(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            game.SelectTerrain(4);
            // Find a wet triangle inland, with a bank on one side and a
            // stretch of open channel turning away from the camera.
            var dice=new System.Random(77553);
            double e=0,n=0;
            float level=0;
            Vector2 ahead=default;
            for(int k=0;k<60000 && ahead==default;k++)
            {
                e=dice.Next(-30000,30000)*4+1.25;
                n=dice.Next(-30000,30000)*4+2.5;
                level=OceanWorld.Waterline(e,n);
                if(level is <8 or >65 || OceanWorld.ChartHeight(e,n)>level-1.7f) continue;
                bool Wet(double x,double z) => OceanWorld.Waterline(x,z)>OceanWorld.ChartHeight(x,z)+.6f;
                for(int i=0;i<16;i++)
                {
                    float a=i*Mathf.PI/8;
                    var d=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                    if(Wet(e+d.x*45,n+d.y*45) && Wet(e+d.x*88,n+d.y*88) &&
                        !Wet(e-d.y*32,n+d.x*32) && Wet(e+d.y*24,n-d.x*24))
                    {
                        ahead=d;
                        break;
                    }
                }
            }
            if(ahead==default) throw new InvalidOperationException("No inland channel found");
            var chart=new TerrainChart();
            float remote=-chart.Elevation(e,n,4);
            game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,level+46,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<180;i++)
            {
                game.weather.Simulate(game,1f/60);
                yield return Frames(1);
            }
            bool streamed=OceanWorld.TryFloor(e,n,out float floor);
            var sea=new SeaState();
            var air=game.weather.Airflow;
            sea.Sample(e,n,air,air.SeaTime);
            sea.Surface(Vector3.zero,out float hull);
            var feet=Place(e,n,floor);
            float suit=game.Waters.Depth(feet);
            var depth=typeof(FaunaField).GetMethod("Depth",BindingFlags.Static|BindingFlags.NonPublic);
            float animal=(float)depth.Invoke(null,new object[]{e,n,floor});
            Debug.Log($"LOOK river {e},{n} level {level} streamed {streamed} remote {remote} chart {-chart.Elevation(e,n,4)} hull {hull} suit/CrewSuit {suit} animal {animal} fetch {OceanWorld.Coast(e,n).y}");
            var eye=Place(e-ahead.x*24-ahead.y*12,n-ahead.y*24+ahead.x*12,level+22);
            var target=Place(e+ahead.x*42,n+ahead.y*42,level);
            yield return Still("vesper-river",eye,target,Vector3.up,57);
            game.enabled=true;
        }
    }
}
