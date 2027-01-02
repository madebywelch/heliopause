using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // Common broom habit, hp-q0hfme. The ribs share a woody foot, with
        // the lowest sprays hanging from their tips, clear of the ground.
        void Burrowbush(WillowPart part)
        {
            if (part != WillowPart.Log && lod == 0)
            {
                SunroofWood(new Shoot(down*.45f,up*.71f,zero),.068f,.16f,9,3);
                for (int i=0;i<5;i++)
                {
                    var root = Ray(i*Turn);
                    SunroofWood(new Shoot(up*.21f,root*.56f+down*.31f,up*.038f),.073f,.015f,5,3);
                }
            }

            float lean = lineage.Population == 0 ? .31f : -.39f;
            for (int i=0;i<15;i++)
            {
                bool rim = i<10, low = i%2==1;
                float a = (rim ? i*PI/5 : (i-10)*2*PI/5+.23f)+.19f*(Sample(20+i)-.5f);
                var ray = Ray(a);
                var foot = ray*.065f + up*.115f;
                // Neighbouring ribs end at different heights. Level rings of
                // sprays would leave an empty band around the whole bush.
                float reach = (!rim ? .62f : low ? 2.13f : 2.02f)+.26f*(Sample(40+i)-.5f);
                var tip = ray*reach + right*lean + up*((!rim ? 2.33f : low ? 1.12f : 1.46f)
                    + .20f*(Sample(60+i)-.5f) - .36f*lean*ray.x);
                var rib = new Shoot(foot,tip-foot,up*(rim ? .18f : .07f));
                // Split every rib at the shared felling height. The rim
                // bends down beyond this point, the inner stems keep rising.
                float t = rim ? .62f : .39f;
                var cut = Vector3.Lerp(foot,tip,t);
                cut.y = 1.05f;
                var hinge = new Bough(Sample(80+i));
                if (lod==2 && part==WillowPart.Whole && !collision)
                    SunroofWood(rib,.051f,.018f,3,1);
                else
                {
                    int sides = collision ? 4 : Pick(7,4,3);
                    int steps = collision ? 1 : Pick(4,2,1);
                    if (part!=WillowPart.Log)
                        SunroofWood(new Shoot(foot,cut-foot,zero),.051f,.034f,sides,steps);
                    if (part==WillowPart.Stump) continue;
                    SunroofWood(new Shoot(cut,tip-cut,up*(rim ? .096f : .03f)),
                        .034f,.013f,sides,steps,hinge);
                }
                if (collision) continue;
                BurrowSpray(tip,a,i,rim,hinge.At(1));
                if (!rim) continue;

                // Shoulders fill between the ribs, high beside a raised tip
                // and low beside a drooping one.
                var between = Ray(a+.29f);
                var shoulder = between*((low ? 1.79f : 1.34f)+.19f*(Sample(100+i)-.5f))
                    + right*lean + up*((low ? 1.66f : 2.03f)+.23f*(Sample(120+i)-.5f)-.31f*lean*ray.x);
                if (lod<2)
                    SunroofWood(new Shoot(cut,shoulder-cut,up*.075f),.026f,.011f,
                        Pick(5,3,3),Pick(3,1,1),hinge);
                BurrowSpray(shoulder,a+.29f,15+i,false,hinge.At(1));
                if (lod==2) continue;

                // A lighter spray takes the height its shoulder left open.
                // Wider far leaves cover for it beyond the middle distance.
                var fill = between*(low ? 1.12f : 1.93f) + right*lean
                    + up*((low ? 2.04f : 1.40f)+.20f*(Sample(140+i)-.5f)-.31f*lean*ray.x);
                SunroofWood(new Shoot(shoulder,fill-shoulder,up*.05f),.011f,.006f,3,1,joint:hinge.At(1));
                BurrowSpray(fill,a+.29f,25+i,false,hinge.At(1),true);
            }
        }

        void BurrowSpray(Vector3 tip,float angle,int id,bool rim,Vector3 joint,bool sparse=false)
        {
            int twigs = Pick(6,1,1), leaves = sparse ? Pick(6,10,4) : Pick(7,15,4);
            for (int j=0;j<twigs;j++)
            {
                int seed = 200+id*120+j*16;
                var bud = tip;
                if (j>0)
                {
                    var spur = new Shoot(tip,Ray(angle+j*2*PI/5)*.34f
                        + up*(.38f*Sample(seed)-(rim ? .32f : .21f)),up*.045f);
                    SunroofWood(spur,.013f,.005f,3,2,joint:joint);
                    bud = spur.At(1);
                }
                for (int k=0;k<leaves;k++)
                {
                    int key = seed+k;
                    float a = angle+j*Turn+k*2*PI/leaves+.42f*(Sample(4000+key)-.5f);
                    float lift = Sample(8000+key);
                    float length = (lod==0 ? .41f : .76f)*(.78f+.38f*Sample(12000+key));
                    float rise = (lift-.52f)*(lod==0 ? .55f : .86f)-(rim ? .16f : 0);
                    var leaf = new Shoot(bud,Ray(a)*length+up*rise,up*(.091f+.052f*lift));
                    Blade(leaf,Ray(a+PI*.5f),Pick(105,234,520)*.001f,-.22f,.86f*lift-.4f,
                        shade,light*(.86f+.27f*lift),.043f,Pick(3,2,2),lod==0,joint,
                        pairs:Pick(6,5,3),bud:key);
                }
            }
        }
    }
}
