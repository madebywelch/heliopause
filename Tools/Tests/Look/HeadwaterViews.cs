using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Survey from the listed clearings. Standing extends under the bank,
        // so require exposed water and point the camera along the open reach.
        static (int x,int z,float level,Vector2 ahead) Headwater()
        {
            var sites=LandingSite.Clearings;
            Vector2 ahead=default;
            int east=0,north=0;
            float level=0;
            for(int i=0;i<sites.Length;i++)
            {
                var (x,z)=sites[i];
                if(!LandingSite.Fits(x,z,out _)) Debug.Log($"LOOK tributary berth {i+1} fails");
                if(i>=8) continue;
                int nearest=int.MaxValue;
                for(int r=0;r<=187 && r*r<=nearest;r++)
                for(int j=-r;j<=r;j++)
                for(int k=-r;k<=r;k++)
                {
                    if(Math.Max(Math.Abs(j),Math.Abs(k))!=r) continue;
                    int d=j*j+k*k;
                    if(d>=nearest || d*4096>12000*12000) continue;
                    int e=x+j*64,n=z+k*64;
                    var t=ReliefMap.Sample(e,n,4);
                    if(t.standing<=1 || t.standing-OpenOcean.Draft<t.height+.25f) continue;
                    nearest=d;
                    if(ahead!=default) continue;
                    for(int b=0;b<32;b++)
                    {
                        var dir=new Vector2(Mathf.Cos(b*Mathf.PI/16),Mathf.Sin(b*Mathf.PI/16));
                        bool Wet(int m)
                        {
                            var p=OceanWorld.RiverTriangle(e+dir.x*m,n+dir.y*m);
                            return p.y>0 && p.y-OpenOcean.Draft>p.x+.15f;
                        }
                        if(!Wet(20) || !Wet(40) || !Wet(60) || !Wet(-16)) continue;
                        (east,north,level,ahead)=(e,n,t.standing,dir);
                        break;
                    }
                }
                Debug.Log($"LOOK tributary start {i+1} nearest {(nearest==int.MaxValue?-1:64*Math.Sqrt(nearest)):F0} m");
            }
            if(ahead==default) throw new InvalidOperationException("No open tributary");
            return (east,north,level,ahead);
        }

        [LookView("start-tributary")]
        static IEnumerator StartTributary(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            game.SelectTerrain(4);
            var (e,n,level,dir)=Headwater();
            game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,level+40,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<180;i++)
            {
                game.weather.Simulate(game,1f/60);
                yield return Frames(1);
            }
            var eye=Place(e-dir.x*16,n-dir.y*16,level+12);
            var target=Place(e+dir.x*37,n+dir.y*37,level);
            yield return Still("start-tributary",eye,target,Vector3.up,58);
            game.enabled=true;
        }
    }
}
