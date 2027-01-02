using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // Both ends of a basalt row that stands alone and of one in company, from a low
    // pass along the face, on the new land of Vesper.
    public static partial class LookViews
    {
        [LookView("basalt-ends")]
        static IEnumerator BasaltEnds(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            HideShip(true);
            try
            {
                game.SelectTerrain(4);
                yield return CragLand(true);
                var walls=CragsOf(CragShapes.Kind.Wall);
                double Gap(Crag a,Crag b) => Math.Sqrt((a.east-b.east)*(a.east-b.east)+(a.north-b.north)*(a.north-b.north));
                float Bare(Crag c) => c.height+c.High-c.ground;
                int Near(Crag c) => walls.Count(o=>Gap(o,c)<22)-1;
                var alone=walls.Where(c=>Near(c)==0).OrderByDescending(Bare).First();
                var row=walls.OrderByDescending(c=>Math.Min(Near(c),3)*10+Bare(c)).First();
                foreach(var (name,wall) in new[]{("alone",alone),("row",row)})
                {
                    yield return CragStand(wall.east,wall.north);
                    var front=(Vector3)Unity.Mathematics.math.rotate(wall.turn,new Unity.Mathematics.float3(0,0,1));
                    front.y=0;
                    front.Normalize();
                    var along=new Vector3(front.z,0,-front.x);
                    Debug.Log($"LOOK basalt {name} at {wall.east:F1},{wall.north:F1} form {wall.form} size {wall.size:F2} bare {Bare(wall):F1} m, {Near(wall)} near");
                    foreach(var (end,side) in new[]{("right",-1f),("left",1f)})
                    {
                        // Seen from downhill, the right end lies against along.
                        var at=front*13+along*(side*11);
                        yield return CragPicture($"basalt-{name}-{end}",wall.east+at.x,wall.north+at.z,5,wall.east,wall.north,1);
                    }
                }
            }
            finally
            {
                CragRule.Trial=null;
                HideShip(false);
                game.enabled=true;
            }
        }
    }
}
