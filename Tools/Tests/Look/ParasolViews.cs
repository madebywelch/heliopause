using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-parasols")]
        static IEnumerator VesperParasols(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            HideShip(true);
            var field=game.weather.GetComponent<FloraField>();
            bool Valley(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var normal)) return false;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                return bed.Suitable(0) && bed.Elevation<18 && bed.Moisture>.68f &&
                    bed.Up>.965f && bed.Zone.Celsius>1 && bed.Soil>.39f;
            }
            for(int attempt=0;attempt<6;attempt++)
            {
                yield return Settle(171+attempt,Valley,0,6,(x,z)=>{});
                double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
                for(int i=-2;i<=2;i++)
                for(int j=-2;j<=2;j++)
                {
                    var deme=LifeAtlas.DemeAt(east+i*32,north+j*32);
                    if(!LifeAtlas.Ready(deme)) LifeAtlas.Survey(deme);
                }
                for(int frame=0;frame<150;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(true);
                    yield return Frames(1);
                }
                var sun=SolarSystem.Observe(game).Direction;
                var brush=field.Portraits(1,Vector3.zero,60);
                var sites=field.ParasolSites().OrderByDescending(p=>p.score+Vector3.Dot(p.outward,sun)).ToList();
                Log($"Parasol clumps in reach: {sites.Count}");
                foreach(var p in sites)
                {
                    var way=Quaternion.AngleAxis(28,Vector3.up)*p.outward;
                    double x=p.e+way.x*1.85,z=p.n+way.z*1.85;
                    if(!Bare(x,z,out float y) || Mathf.Abs(y-p.y)>.46f) continue;
                    var middle=new Vector3((float)(p.e-east),0,(float)(p.n-north))+way*.95f;
                    if(brush.Any(b=>Vector3.ProjectOnPlane(b.at-middle,Vector3.up).sqrMagnitude<1.6f)) continue;
                    var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
                    var eye=Place(x,z,y+1.03f);
                    var target=Place(p.e,p.n,p.y+.43f);
                    Log($"Parasols at {p.e:F1},{p.n:F1}");
                    var restore=field.HideParasols();
                    yield return Still("roots-before",eye,target,up,49);
                    restore();
                    yield return Still("roots-parasols",eye,target,up,49);
                    HideShip(false);
                    game.enabled=true;
                    yield break;
                }
            }
            throw new InvalidOperationException("No clear view of a wild parasol colony.");
        }
    }
}
