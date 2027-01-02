using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-windhook")]
        static IEnumerator VesperWindhook(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            HideShip(true);
            bool Ridge(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var normal)) return false;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                return bed.Suitable(0) && bed.Wind>=.30f && bed.Elevation>=12 &&
                    bed.Wooded is >.15f and <.80f && bed.Zone.Celsius>0 && bed.Moisture<.93f;
            }
            var field=game.weather.GetComponent<FloraField>();
            for(int attempt=0;attempt<6;attempt++)
            {
                yield return Settle(231+attempt,Ridge,0,6,(x,z)=>{});
                for(int frame=0;frame<90;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(false);
                    yield return Frames(1);
                }
                field.Refresh(true);
                var wood=field.Portraits(0,Vector3.zero,270);
                Log($"Vesper terrain {ReliefMap.Revision}, mature trees {wood.Count}, Windhooks {wood.Count(t=>t.name=="Windhook")}");
                var tree=wood.Where(t=>t.name=="Windhook")
                    .OrderByDescending(t=>t.tall-wood.Count(w=>(w.at-t.at).sqrMagnitude<13*13))
                    .FirstOrDefault();
                if(tree.tall<=0) continue;
                double e=game.Latitude*OceanWorld.Radius+tree.at.x;
                double n=game.SurfaceAngle*OceanWorld.Radius+tree.at.z;
                float y=game.Local.Position.y+tree.at.y;
                // Centre the ground cache here as well as the camera.
                game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,y+6,Vector3.zero);
                for(int frame=0;frame<150;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    yield return Frames(1);
                }
                var inv=Quaternion.Inverse(game.Rotation);
                var up=inv*Vector3.up;
                var root=Place(e,n,y);
                var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,Vector3.up).normalized;
                var wind=Squall.Flow(0).normalized;
                var across=Vector3.Cross(wind,Vector3.up);
                float distance=Mathf.Clamp(1.66f*tree.tall,7,19);
                var way=Enumerable.Range(-2,5).SelectMany(k=>new[]{across,-across}
                        .Select(d=>Quaternion.AngleAxis(11*k,Vector3.up)*d))
                    .OrderByDescending(d=>wood.Where(w=>w.at!=tree.at)
                        .Select(w=>Vector3.Distance(w.at,tree.at+d*distance*.68f)).DefaultIfEmpty(30).Min()
                        +3*Vector3.Dot(d,sun)).First();
                var centre=root+inv*wind*(tree.tall*.46f);
                double x=e+distance*way.x+wind.x*tree.tall*.46f;
                double z=n+distance*way.z+wind.z*tree.tall*.46f;
                if(!Bare(x,z,out float floor)) continue;
                Log($"Windhook at {e:F1},{n:F1}, height {tree.tall:F1} m, view {way}, trade {wind}");
                yield return Still("windhook-ridge",Place(x,z,floor+1.7f),centre+up*(tree.tall*.48f),up,46);
                yield return Still("windhook-stand",centre+inv*(way*47+Vector3.up*10),centre+up*2,up,35);
                HideShip(false);
                game.enabled=true;
                yield break;
            }
            throw new InvalidOperationException("No mature Windhook on the surveyed ridges.");
        }
    }
}
