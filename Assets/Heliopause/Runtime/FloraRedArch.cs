using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        internal static Mesh RedArch(int lod)
        {
            var g=new FloraGeometry(FloraLineage.For(0,2,0),lod) { name=$"Red Arch LOD{lod}" };
            for(int i=0;i<3;i++) g.FruitCane(i);
            g.Clump();
            return g.Finish();
        }

        void FruitCane(int i)
        {
            float angle=i*Turn;
            var outwards=Ray(angle);
            var across=Ray(angle+PI*.5f);
            var cane=new Shoot(down*.08f,outwards*(.86f-.08f*i)+up*(.58f+.09f*i),
                up*(.49f+.06f*i)-outwards*.12f);
            int steps=Pick(9,6,4);
            Stem(cane,.035f,.011f,Pick(5,4,3),steps);
            for(int j=0;j<Pick(10,7,5);j++)
            {
                float t=.96f-j*Pick(7,10,15)*.01f;
                var dir=(outwards*.6f+across*(j%2==0?1:-1)).normalized;
                var leaf=new Shoot(cane.Join(t,steps),dir*(.25f+.04f*Sin(j))+up*(.08f-.11f*t),up*.075f);
                Blade(leaf,Cross(up,dir),Pick(84,103,134)*.001f,-.25f,.36f,
                    new Color32(42,68,21,255),new Color32(151,175,62,255),.025f,Pick(5,3,2),lod==0);
            }
            for(int j=0;j<2;j++)
            {
                var node=cane.Join(.63f+.26f*j,steps);
                int start=points.Count;
                Stem(new Shoot(node,down*.26f,zero),.012f,.006f,3,1);
                for(int k=0;k<Pick(8,5,2);k++)
                {
                    float depth=k/(Pick(8,5,2)-1f);
                    float r=Pick(56,65,88)*.001f*(1-.18f*depth);
                    var offset=Ray(k*Turn+angle)*(.052f*(1-depth))+down*(.01f+.20f*depth);
                    Bulb(node+offset,down*(2.1f*r),r,angle,new Color32(255,88,26,255),
                        new Color32(135,9,11,255),Pick(7,5,4),Pick(5,3,2),zero);
                }
                for(int k=start;k<points.Count;k++) joints[k]=new Vector4(node.x,node.y,node.z,2.125f);
            }
        }
    }
}
