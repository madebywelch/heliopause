using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // hp-msunei A2. The outside arms turn over first, leaving a window
        // under the crown. The shorter inner tier rises almost vertically.
        void Bowfall(WillowPart part)
        {
            var fork = up*3.28f + right*.16f;
            SunroofBole(part,fork,.345f);
            if (part != WillowPart.Log && (lod == 0 || collision)) WillowRoots();
            if (part == WillowPart.Stump || collision) return;

            float lean = lineage.Population == 0 ? .72f : -.58f;
            for (int i = 0; i < 14; i++)
            {
                bool outer = i < 8;
                float a = (outer ? i*PI/4 : (i-8)*2*PI/5+.36f) + .32f*(Sample(110+i)-.5f);
                var ray = Ray(a);
                float reach = (outer ? 3.74f : 1.94f) + .55f*(Sample(130+i)-.5f) + lean*ray.x;
                float height = (outer ? 6.02f : 7.56f) + .88f*(Sample(150+i)-.5f) - .48f*lean*ray.x;
                var head = i == 13 ? up*8.52f + right*lean : ray*reach + up*height;
                var arm = new Shoot(fork,head-fork,up*(outer ? .66f : .34f)-ray*.38f);
                var hinge = new Bough(Sample(170+i));
                int steps = Pick(8,4,2);
                SunroofWood(arm,outer ? .136f : .105f,.025f,Pick(7,4,3),steps,hinge);
                BowfallSpray(head,a,3*i,outer,hinge.At(1));
                if (lod == 2) continue;

                for (int j = 1; j <= 2; j++)
                {
                    float t = .54f+.09f*j;
                    var origin = arm.Join(t,steps);
                    var tip = head + Ray(a+PI*.5f)*(j == 1 ? -.81f : .75f)
                        - ray*(j == 1 ? .8f : .28f) + up*(Sample(210+3*i+j)-.62f);
                    var twig = hinge.Fork(t);
                    SunroofWood(new Shoot(origin,tip-origin,up*.27f),.052f,.014f,
                        Pick(4,3,3),Pick(4,1,1),twig);
                    BowfallSpray(tip,a,3*i+j,outer,twig.At(1));
                }
            }
        }

        void BowfallSpray(Vector3 head,float angle,int id,bool outer,Vector3 joint)
        {
            // Up close each curtain splits into four tassels. Wider blades
            // cover their combined spread as the smaller twigs disappear.
            int tassels = Pick(4,1,1), leaves = Pick(6,6,5);
            float drop = (outer ? 3.29f : 2.73f) + .95f*(Sample(300+id)-.5f);
            for (int j = 0; j < tassels; j++)
            {
                var bud = head;
                if (j != 0)
                {
                    var twig = new Shoot(head,Ray(angle+j*2*PI/3)*.51f+up*.07f,up*.21f);
                    SunroofWood(twig,.021f,.006f,3,2,joint:joint);
                    bud = twig.At(1);
                }
                for (int k = 0; k < leaves; k++)
                {
                    int key = 32*id+8*j+k;
                    float a = angle+j*Turn+k*2*PI/leaves+.42f*(Sample(400+key)-.5f);
                    float length = drop*(.76f+.33f*Sample(2000+key));
                    var spread = Ray(a)*(Pick(47,87,135)*.01f);
                    var fall = down*length+spread+Ray(angle)*.55f;
                    var leaf = new Shoot(bud,fall,up*.88f+spread*.45f);
                    Blade(leaf,Ray(a+PI*.5f),Pick(28,54,108)*.01f,-.21f,.9f*(Sample(4000+key)-.5f),
                        light*(.88f+.23f*Sample(6000+key)),shade,.24f,Pick(3,3,2),lod==0,joint,
                        pairs:Pick(12,8,5),bud:key);
                }
            }
        }
    }
}
