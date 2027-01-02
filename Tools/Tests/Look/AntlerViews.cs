using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-antlers")]
        static IEnumerator VesperAntlers(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            HideShip(true);
            bool Hillside(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var normal)) return false;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                return bed.Suitable(0) && bed.Up is >.94f and <.99f && bed.Wooded>.25f && bed.Zone.Celsius>0;
            }
            var field=game.weather.GetComponent<FloraField>();
            for(int attempt=0;attempt<5;attempt++)
            {
                yield return Settle(231+attempt,Hillside,0,6,(x,z)=>{});
                for(int frame=0;frame<90;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(true);
                    yield return Frames(1);
                }
                var plants=field.WildAntlers().Where(p=>Place(p.e,p.n,p.y).sqrMagnitude<30*30).ToArray();
                var trees=field.Portraits(0,Vector3.zero,45);
                var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,Vector3.up).normalized;
                var inv=Quaternion.Inverse(game.Rotation);
                foreach(var p in plants.OrderByDescending(p=>p.scale+plants.Count(q=>
                    (q.e-p.e)*(q.e-p.e)+(q.n-p.n)*(q.n-p.n)<1.6)))
                {
                    var root=Place(p.e,p.n,p.y);
                    for(int k=0;k<7;k++)
                    {
                        var way=Quaternion.AngleAxis(25*((k+1)/2)*(k%2==0?1:-1),Vector3.up)*sun;
                        double x=p.e+2*way.x,z=p.n+2*way.z;
                        if(!Bare(x,z,out float floor) || floor>p.y+.2f || floor<p.y-.65f) continue;
                        var mid=game.Rotation*root+way;
                        if(trees.Any(t=>Vector3.ProjectOnPlane(t.at-mid,Vector3.up).sqrMagnitude<1.6f)) continue;
                        Log($"Little antlers at {p.e:F1},{p.n:F1}, {plants.Length} within 30 m");
                        var up=inv*Vector3.up;
                        yield return Still("little-antlers",Place(x,z,floor+1.25f),root+up*.36f,42);
                        HideShip(false);
                        game.enabled=true;
                        yield break;
                    }
                }
            }
            throw new InvalidOperationException("No clear view of wild Little Antlers on the surveyed slopes.");
        }
    }
}
