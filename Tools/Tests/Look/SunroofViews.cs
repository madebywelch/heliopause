using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-sunroof")]
        static IEnumerator VesperSunroof(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            HideShip(true);
            bool Plain(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var normal)) return false;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                return normal.y>.98f && bed.Suitable(0) && bed.Wooded is >.22f and <.70f &&
                    bed.Zone.Celsius>3 && bed.Grass>.3f && bed.Soil>.45f && bed.Moisture<.86f;
            }
            var field=game.weather.GetComponent<FloraField>();
            for(int attempt=0;attempt<6;attempt++)
            {
                yield return Settle(171+attempt,Plain,0,6,(x,z)=>{});
                for(int frame=0;frame<90;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(false);
                    yield return Frames(1);
                }
                field.Refresh(true);
                var wood=field.Portraits(0,Vector3.zero,270);
                Log($"Vesper terrain {ReliefMap.Revision}, mature trees {wood.Count}, Sunroofs {wood.Count(t=>t.name=="Sunroof")}");
                var tree=wood.Where(t=>t.name=="Sunroof")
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
                float distance=Mathf.Clamp(1.95f*tree.tall,12,28);
                var way=Enumerable.Range(-4,9).Select(k=>Quaternion.AngleAxis(21*k,Vector3.up)*sun)
                    .OrderByDescending(d=>wood.Where(w=>w.at!=tree.at)
                        .Select(w=>Vector3.Distance(w.at,tree.at+d*distance*.68f)).DefaultIfEmpty(30).Min()
                        +3*Vector3.Dot(d,sun)).First();
                double x=e+distance*way.x,z=n+distance*way.z;
                if(!Bare(x,z,out float floor)) continue;
                Log($"Sunroof at {e:F1},{n:F1}, height {tree.tall:F1} m, view {way}");
                yield return Still("sunroof-plain",Place(x,z,floor+1.7f),root+up*(tree.tall*.49f),up,48);
                yield return Still("sunroof-300m",root+inv*(way*288+Vector3.up*84),root+up*4,up,38);
                HideShip(false);
                game.enabled=true;
                yield break;
            }
            throw new InvalidOperationException("No mature Sunroof on the surveyed plains.");
        }
    }
}
