using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // Atlas cedar habit. Six staggered whorls carry shallow fans above
        // the arched wood. Leave the trunk visible between successive fans.
        void Stairpine(WillowPart part)
        {
            var fork = up*3.28f + right*.15f;
            SunroofBole(part,fork);
            if (part != WillowPart.Log && (collision || lod == 0)) WillowRoots();
            if (part == WillowPart.Stump) return;

            var leader = new Shoot(fork,up*13.12f-right*.32f,forward*.27f);
            int steps = Pick(13,6,3);
            SunroofWood(leader,.41f,.045f,Pick(12,6,4),steps);
            if (collision) return;

            float lean = lineage.Population == 0 ? .14f : -.18f;
            for (int tier = 0; tier < 6; tier++)
            {
                float h = tier/5f;
                float radius = 6.45f - 4.18f*h*h - .46f*h;
                float level = tier*2.32f + (tier == 0 ? 0 : .36f*(Sample(110+tier)-.5f));
                int arms = 7-tier/2;
                for (int j = 0; j < arms; j++)
                {
                    int id = tier*7+j;
                    float a = tier*Turn + j*(2*PI/arms) + .24f*(Sample(140+id)-.5f);
                    var dir = Ray(a);
                    float reach = radius*(.91f+.18f*Sample(200+id)+lean*dir.x);
                    var root = leader.Join((level+.32f*Sample(260+id))/13.12f,steps);
                    var arm = new Shoot(root,dir*(reach*(lod == 2 ? .60f : .69f))+up*(1.36f+.32f*Sample(320+id)),
                        down*(.36f-.21f*h));
                    var hinge = new Bough(Sample(380+id));
                    int segments = Pick(5,2,1);
                    SunroofWood(arm,.13f-.067f*h,.021f,Pick(6,3,3),segments,hinge);

                    // A pair of side shoots fills the shelf inward from its rim.
                    // At distance a shorter arm seats one wider fan over the middle
                    // of all three, so its tips and the sky between shelves stay put.
                    int fans = Pick(3,3,1);
                    for (int fan = 0; fan < fans; fan++)
                    {
                        float t = fan == 0 ? 1 : .62f+.09f*fan;
                        float side = fan == 0 ? 0 : fan == 1 ? -1 : 1;
                        var bud = arm.Join(t,segments);
                        var joint = hinge.At(t);
                        if (fan != 0)
                        {
                            var twig = new Shoot(bud,Ray(a+side*1.43f)*(.19f*reach)+up*.49f,down*.09f);
                            SunroofWood(twig,.047f,.012f,3,Pick(2,1,1),joint:joint);
                            bud = twig.At(1);
                        }
                        int count = Pick(9,4,4);
                        for (int k = 0; k < count; k++)
                        {
                            int key = 27*id+9*fan+k;
                            float angle = a+side*.82f+k*(2*PI/count)+.22f*Sample(500+key);
                            float lift = Sample(1800+key);
                            float length = reach*(lod == 2 ? .47f : .36f)*(.89f+.24f*Sample(3100+key));
                            var spray = new Shoot(bud,Ray(angle)*length+up*(.96f*lift-.37f),
                                up*(.21f+.17f*lift));
                            float width = reach*Pick(9,16,30)*.01f;
                            Blade(spray,Ray(angle+PI*.5f),width,lod == 2 ? -.20f : -.32f,.54f*(lift-.5f),
                                shade,light*(.75f+.19f*h+.24f*lift),.09f,Pick(3,2,2),
                                lod==0,joint,pairs:Pick(11,7,8),bud:key);
                        }
                    }
                }
            }
        }
    }
}
