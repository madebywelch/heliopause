using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("flora-ore")]
        static IEnumerator FloraOre(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Time.captureDeltaTime=1f/30;
            deadline+=1200;
            var start=LandingSite.Current;
            var veins=new List<Lode>();
            var blocks=new List<ShoreBuilder.Geometry.Block>();
            var wanted=new List<Matter>{Matter.Iron,Matter.Copper,Matter.Quartz,Matter.Graphite,Matter.Quartz,Matter.Iron};
            var seen=new HashSet<double>();
            var random=new System.Random(193);
            double r=OceanWorld.Radius;
            Log($"flora ore terrain {ReliefMap.Revision} from {start.East},{start.North}");
            for(int k=0;k<60 && wanted.Count>0;k++)
            {
                PulseVeins.Search(0,start.East+k*300*(random.NextDouble()-.5),start.North+k*300*(random.NextDouble()-.5),4500,veins);
                foreach(var body in veins)
                {
                    if(!wanted.Contains(body.ore) || !seen.Add(body.x) || !PulseVeins.Outcrop(0,body,out double x,out double z)) continue;
                    float h=OceanWorld.Height(x,z);
                    if(h<3 || h>55) continue;
                    int side=IslandStream.Side,i=(int)Math.Floor(x/side),j=(int)Math.Floor(z/side);
                    blocks.Clear();
                    ReefChecks.Stream(game).Sample(i,j,blocks);
                    float best=25;
                    double bx=x,bz=z;
                    foreach(var block in blocks)
                    {
                        if(block.ore!=(int)body.ore || block.size.y<.38f) continue;
                        double e=i*side+block.centre.x,n=j*side+block.centre.z;
                        float d=(float)Math.Sqrt((e-x)*(e-x)+(n-z)*(n-z));
                        if(d>=best) continue;
                        best=d; bx=e; bz=n;
                    }
                    if(best==25 && body.rise>0) continue;
                    x=bx; z=bz;
                    var way=new Vector2(body.normal.x,body.normal.z).normalized;
                    if(way==Vector2.zero) way=Vector2.right;
                    if(OceanWorld.Height(x+15*way.x,z+15*way.y)<OceanWorld.Height(x-15*way.x,z-15*way.y)) way=-way;
                    wanted.Remove(body.ore);
                    string name=$"flora-ore-{6-wanted.Count}-{body.ore}";
                    Log($"{name} at {x:R},{z:R} direction {way} block distance {best}");
                    BinarySystem.Reset(Hour(new Strand{East=x,North=z,Out=way},.45f,.73f,.7f));
                    double sx=x+38*way.y,sz=z-38*way.x;
                    game.Local.ManualEntry(sx/r,sz/r,OceanWorld.Height(sx,sz)+4,Vector3.zero);
                    game.StopTurn(Quaternion.identity);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    float Floor(double e,double n) => OceanWorld.TryFloor(e,n,out float y)?y:OceanWorld.Height(e,n);
                    IEnumerator Run(int frames)
                    {
                        for(int a=0;a<frames || UnityEditor.ShaderUtil.anythingCompiling;a++)
                        {
                            game.weather.Simulate(game,1f/30);
                            yield return Frames(1);
                        }
                    }
                    game.transform.position=Place(x,z,OceanWorld.Height(x,z)+1);
                    yield return Run(150);
                    foreach(int range in new[]{5,15})
                    {
                        double e=x+range*way.x,n=z+range*way.y;
                        var eye=Place(e,n,Floor(e,n)+1.65f);
                        var target=Place(x,z,Floor(x,z)+.28f);
                        game.transform.position=eye-Plumb*1.6f;
                        game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Plumb));
                        game.eyes.fieldOfView=57;
                        yield return Run(65);
                        Save(name+"-"+range);
                    }
                }
            }
            if(wanted.Count>0) throw new InvalidOperationException("Missing "+string.Join(",",wanted));
        }
    }
}
