using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // The low skirts hang below their forks. Successive whorls turn
        // upwards and close around the leader at the tip of the spire.
        void Needlekeep(WillowPart part)
        {
            var fork = up*4.92f + right*.17f;
            SunroofBole(part,fork);
            if (part != WillowPart.Log && (collision || lod == 0)) WillowRoots();
            if (part == WillowPart.Stump) return;

            var leader = new Shoot(fork,up*17.25f-right*.28f,forward*.22f);
            int steps = Pick(12,6,3);
            SunroofWood(leader,.414f,.044f,Pick(12,6,4),steps);
            if (collision) return;

            float lee = lineage.Population == 0 ? .12f : -.18f;
            for (int tier = 0; tier < 12; tier++)
            {
                float h = tier/12f;
                float skirt = Pow(1-h, .67f);
                for (int limb = 0; limb < 5; limb++)
                {
                    int id = 5*tier+limb;
                    float a = tier*Turn+limb*(2*PI/5)+.27f*(Sample(120+id)-.5f);
                    var dir = Ray(a);
                    float reach = skirt*(3.91f+.56f*(Sample(200+id)-.5f))*(1+lee*dir.x);
                    var start = leader.Join(h+.026f*Sample(300+id),steps);
                    var arm = new Shoot(start,dir*(reach*.68f)+up*(1.56f*h-.68f),
                        down*(.31f*skirt));
                    var hinge = new Bough(Sample(400+id));
                    int sections = Pick(4,2,1);
                    if (lod < 2)
                        SunroofWood(arm,.03f+.085f*skirt,.014f,Pick(5,3,3),sections,hinge);

                    // Inner sprays bridge neighbouring tiers. Retain their
                    // anchor points as the sprays merge into broad fans.
                    int fans = Pick(3,2,2);
                    for (int fan = 0; fan < fans; fan++)
                    {
                        float t = fan == 0 ? .14f : fan == 1 ? 1 : .72f;
                        var bud = arm.Join(t,sections);
                        int count = Pick(7,4,2);
                        for (int k = 0; k < count; k++)
                        {
                            int key = id*24+fan*8+k;
                            float f = k/(count-1f);
                            float angle = a+(f-.5f)*Pick(198,168,93)*.01f;
                            float lift = Sample(600+key);
                            float rise = fan == 0 ? 1.72f+.68f*lift :
                                -.95f+1.76f*h+1.83f*lift;
                            if (k == 0 && fan == 1) rise = 1.92f*h-.89f;
                            var spray = new Shoot(bud,Ray(angle)*(reach*(fan == 0 ? .62f : .35f))
                                +up*rise,up*.31f+dir*(.26f*skirt));
                            float width = Pick(46,85,135)*.01f*(.29f+.71f*skirt);
                            // Thin closes the lowest bud phases last on the far mesh.
                            // Keep one inner spray per limb up the whole leader while
                            // the skirt thins, including the narrow final whorl.
                            int phase = fan == 0 && k == 0 ? 0 : key;
                            Blade(spray,Ray(angle+PI*.5f),width,-.34f,.54f*(lift-.5f),
                                shade,light*(.66f+.24f*h+.22f*lift),.09f,Pick(3,2,2),
                                lod == 0,hinge.At(t),pairs:Pick(14,9,6),bud:phase);
                        }
                    }
                }
            }
        }
    }
}
