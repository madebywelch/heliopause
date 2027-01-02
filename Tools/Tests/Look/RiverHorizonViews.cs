using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("river-horizon")]
        static IEnumerator RiverHorizon(Vector3 spot,Vector3 light)
        {
            deadline+=1800;
            Helmet(false);
            HideShip(true);
            game.enabled=false;
            game.SelectTerrain(ReliefMap.Crags);
            var dice=new System.Random();
            int views=0;
            try
            {
                for(int k=0;k<120000 && views<2;k++)
                {
                    int x=dice.Next(-30000,30001)*4,z=dice.Next(-30000,30001)*4;
                    var start=OceanWorld.RiverTriangle(x,z);
                    if(start.y<16 || start.x>start.y-1.5f) continue;
                    for(int i=0;i<24;i++)
                    {
                        float a=i*Mathf.PI/12;
                        var d=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                        // Follow the water through the end of the near mesh.
                        bool Wet(int m)
                        {
                            var t=OceanWorld.RiverTriangle(x+d.x*m,z+d.y*m);
                            return t.y>0 && t.y<=start.y+.1f && t.x<t.y-.5f;
                        }
                        if(!Wet(90) || !Wet(220) || !Wet(360) || !Wet(490)) continue;
                        BinarySystem.Reset();
                        yield return CragStand(x,z);
                        var eye=Place(x,z,start.y+95);
                        var aim=Place(x+d.x*440,z+d.y*440,start.y+25);
                        var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
                        float sea=Shader.GetGlobalFloat("_SeaDistance");
                        float local=Shader.GetGlobalVector("_WaterPlane").w;
                        Debug.Log($"LOOK river horizon {++views} at {x},{z} along {d} level {start.y} sea distance {sea} contact {local}");
                        // Reproduce the former horizon with the same water, sun and eye.
                        Shader.SetGlobalFloat("_SeaDistance",local);
                        try { yield return Still($"A{views}",eye,aim,up,58); }
                        finally { Shader.SetGlobalFloat("_SeaDistance",sea); }
                        yield return Still($"B{views}",eye,aim,up,58);
                        break;
                    }
                }
                if(views<2) throw new InvalidOperationException("Missing inland river views");
            }
            finally
            {
                HideShip(false);
                game.enabled=true;
            }
        }
    }
}
