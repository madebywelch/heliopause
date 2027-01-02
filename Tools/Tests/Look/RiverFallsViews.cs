using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("river-staircase")]
        static IEnumerator RiverStaircase(Vector3 spot, Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            game.SelectTerrain(ReliefMap.Crags);
            // Draw from the generated sites on the daylight side. Prefer
            // light across the ledges and check the actual pool triangles.
            var random=new System.Random(35221);
            var sites=ReliefMap.Falls;
            int first=random.Next(sites.Length);
            RiverFalls choice=default;
            float best=float.NegativeInfinity;
            for(int i=0;i<sites.Length;i++)
            {
                var candidate=sites[(first+i)%sites.Length];
                if(candidate.centre.w==0) continue;
                var origin=candidate.Origin;
                if(Unity.Mathematics.math.length(origin)>1250000) continue;
                var dir=candidate.Heading;
                var pool=OceanWorld.RiverTriangle(origin.x-12*dir.x*candidate.centre.w,
                    origin.y-12*dir.y*candidate.centre.w);
                if(Mathf.Abs(pool.y-OpenOcean.Draft-candidate.upstream.w)>.12f || pool.x>pool.y-2) continue;
                float score=(float)random.NextDouble()-light.x*dir.x-light.z*dir.y-.001f*candidate.upstream.w;
                if(score<=best) continue;
                best=score;
                choice=candidate;
            }
            if(choice.centre.w==0) throw new InvalidOperationException("No generated plunge pool");
            var o=choice.Origin;
            var heading=choice.Heading;
            float level=choice.upstream.w, scale=choice.centre.w;
            game.Local.ManualEntry(o.x/OceanWorld.Radius,o.y/OceanWorld.Radius,level+45,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var plants=game.weather.GetComponent<FloraField>();
            for(int i=0;i<180;i++)
            {
                game.weather.Simulate(game,1f/60);
                plants.Refresh(false);
                yield return Frames(1);
            }
            plants.Refresh(true);
            Vector3 At(float x,float y,float z)=>Place(o.x+scale*(x*heading.y+z*heading.x),
                o.y+scale*(z*heading.y-x*heading.x),level+y*scale);
            Debug.Log($"LOOK river staircase {o} heading {heading} pool {level} drop {7*scale}");
            yield return Still("river-staircase",At(-5,1.65f/scale,-21),At(0,3,-3),Vector3.up,51);
        }
    }
}
