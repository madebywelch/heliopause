using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // hp-aihbtl A2. Local +X is downwind. The bole turns into the wind's
        // path above the cut, then splits into two sloping shelves of foliage.
        void Windhook(WillowPart part)
        {
            float side = lineage.Population == 0 ? 1 : -1;
            var fork = new Vector3(1.18f,3.57f,.14f*side);
            SunroofBole(part,fork,bow:left*.29f,girth:.57f);
            if (part != WillowPart.Log && (lod == 0 || collision)) WillowRoots();
            if (part == WillowPart.Stump) return;

            var shoulder = new Vector3(1.87f,5.17f,-.31f*side);
            SunroofWood(new Shoot(fork,shoulder-fork,left*.24f),.184f,.109f,Pick(9,5,3),Pick(5,3,2));
            if (collision) return;

            // A long central arm and two unequal flanks on each shelf.
            // Leave the shorter flank on opposite sides of the two tiers.
            int steps = Pick(7,3,2);
            for (int i = 0; i < 6; i++)
            {
                bool high = i >= 3;
                float flank = (i%3-1)*side*(high ? -1 : 1);
                var start = high ? shoulder : fork;
                float reach = (high ? 4.94f : 5.42f) - .87f*Abs(flank)
                    + .48f*flank + .52f*(Sample(130+i)-.5f);
                var end = new Vector3(reach,(high ? 4.69f : 3.17f)+.31f*Sample(150+i),
                    start.z+flank*(high ? 1.06f : 1.39f)+.24f*side);
                var path = new Shoot(start,end-start,down*.25f+forward*(flank*.21f));
                var hinge = new Bough(Sample(170+i));
                SunroofWood(path,high ? .086f : .112f,.027f,Pick(7,4,3),steps,hinge);
                WindhookSpray(end,3*i,hinge.At(1));
                for (int j = 1; j <= 2; j++)
                {
                    float t = j == 1 ? .15f : .55f;
                    var root = path.Join(t,steps);
                    var tip = root+up*(j == 1 ? .68f : .51f)
                        +forward*(.36f*flank+.32f*(Sample(210+3*i+j)-.5f))
                        +right*(j == 1 ? -.35f : .22f);
                    var joint = hinge.At(t);
                    SunroofWood(new Shoot(root,tip-root,up*.12f),.047f,.013f,Pick(4,3,3),Pick(2,1,1),joint:joint);
                    WindhookSpray(tip,3*i+j,joint);
                }
            }
        }

        void WindhookSpray(Vector3 root,int id,Vector3 joint)
        {
            int sprays = Pick(5,1,1), leaves = Pick(8,9,4);
            for (int j = 0; j < sprays; j++)
            {
                int seed = 100*id+10*j;
                var bud = root;
                if (j > 0)
                {
                    var twig = new Shoot(root,Ray(j*PI*.5f+.32f)*.62f+right*.21f
                        +up*(.29f*Sample(500+seed)-.08f),up*.11f);
                    SunroofWood(twig,.021f,.006f,3,2,joint:joint);
                    bud = twig.At(1);
                }
                for (int k = 0; k < leaves; k++)
                {
                    int key = seed+k;
                    float a = k*(2*PI/leaves)+.55f*(Sample(2400+key)-.5f);
                    float lift = Sample(4400+key);
                    var spread = (Ray(a)+right*.38f)*(lod == 0 ? .83f : 1.49f);
                    var leaf = new Shoot(bud,spread+up*(.69f*lift-.34f-.21f*spread.x),
                        up*(.14f+.14f*lift));
                    Blade(leaf,Cross(spread,up).normalized,Pick(32,69,105)*.01f,-.22f,lift-.46f,
                        shade,light*(.76f+.42f*lift),.082f,Pick(3,2,2),lod==0,joint,
                        pairs:Pick(8,6,4),bud:key);
                }
            }
        }
    }
}
