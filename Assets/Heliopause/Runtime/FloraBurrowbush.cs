using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // Common broom habit, hp-q0hfme. The ribs share a woody foot and carry
        // one arch of leaves, hp-oikmeq. Its fringe hangs clear of the ground.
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
                float reach = (!rim ? .62f : low ? 2.13f : 2.02f)+.26f*(Sample(40+i)-.5f);
                var tip = BurrowArch(ray,reach,lean,60+i);
                var rib = new Shoot(foot,tip-foot,up*(rim ? .18f : .07f));
                // Split every rib at the shared felling height. The rim
                // bends down beyond this point, the inner stems keep rising.
                float t = rim ? .62f : .39f;
                var cut = Vector3.Lerp(foot,tip,t);
                cut.y = 1.05f;
                var hinge = new Bough(Sample(80+i));
                // At distance the lower rib ends in an open ring at the cut. Both
                // sprays taper out of it, so the shoulder stays joined and the
                // rim keeps its bend above the hollow.
                bool distant = lod==2 && !collision, whole = part==WillowPart.Whole;
                int ring = points.Count;
                if (distant && whole)
                {
                    BurrowRod(rim ? new Shoot(foot,cut-foot,zero) : rib,.051f,rim ? .034f : .018f);
                    ring += 3;
                    if (rim) BurrowTaper(ring,tip,hinge.At(1));
                }
                else
                {
                    int sides = collision ? 4 : Pick(7,4,3);
                    int steps = collision ? 1 : Pick(4,2,1);
                    if (part!=WillowPart.Log)
                        SunroofWood(new Shoot(foot,cut-foot,zero),.051f,.034f,sides,steps);
                    if (part==WillowPart.Stump) continue;
                    var upper = new Shoot(cut,tip-cut,up*(rim ? .096f : .03f));
                    if (distant) BurrowRod(upper,.034f,.013f,hinge,true);
                    else SunroofWood(upper,.034f,.013f,sides,steps,hinge);
                }
                if (collision) continue;
                BurrowSpray(tip,a,i,lean,hinge.At(1));
                if (!rim) continue;

                // Shoulders fill between the ribs, by turns further in and
                // further out on the same arch.
                var between = Ray(a+.29f);
                var shoulder = BurrowArch(between,(low ? 1.79f : 1.34f)+.19f*(Sample(100+i)-.5f),lean,120+i);
                if (lod<2)
                    SunroofWood(new Shoot(cut,shoulder-cut,up*.075f),.026f,.011f,
                        Pick(5,3,3),Pick(3,1,1),hinge);
                else BurrowTaper(ring,shoulder,hinge.At(1));
                BurrowSpray(shoulder,a+.29f,15+i,lean,hinge.At(1));
                if (lod==2) continue;

                // A lighter spray takes the place its shoulder left open.
                // Wider far leaves cover for it beyond the middle distance.
                var fill = BurrowArch(between,low ? 1.12f : 1.97f,lean,140+i);
                SunroofWood(new Shoot(shoulder,fill-shoulder,up*.05f),.011f,.006f,3,1,joint:hinge.At(1));
                BurrowSpray(fill,a+.29f,25+i,lean,hinge.At(1),true);
            }
        }

        const float BurrowSpan = 2.3f;

        // Every spray sits on this one curve. Its hem comes down at both ends
        // of the bush and stays high across the middle, where one looks through.
        Vector3 BurrowArch(Vector3 ray,float reach,float lean,int bud)
        {
            float hem = 1.42f-.84f*ray.x*ray.x, s = Min(1,reach/BurrowSpan);
            return ray*reach + right*lean
                + up*(hem+(2.42f-hem)*Sqrt(1-s*s)+.1f*(Sample(bud)-.5f));
        }

        // Three sides without the end face that leaves or a taper hide. Only a
        // log shows its foot, where it was cut.
        void BurrowRod(Shoot path,float radius,float tip,Bough hinge=default,bool foot=false)
        {
            SunroofWood(path,radius,tip,3,1,hinge);
            int hidden = foot ? 3 : 6;
            faces.RemoveRange(faces.Count-hidden,hidden);
        }

        // The two upper faces of a thin cone from a three sided ring. Its point
        // lies among the leaves, so the wood still has width where they begin.
        void BurrowTaper(int ring,Vector3 bud,Vector3 joint)
        {
            bud += .06f*(bud-points[ring]);
            int point = points.Count;
            Vertex(bud,bark,0,1,joint:joint,blade:WillowBark);
            Tri(ring,ring+1,point);
            Tri(ring+2,ring,point);
        }

        // Leaves lie flat on the crown and hang ever steeper towards the hem,
        // where the twigs also spread sideways to close the fringe.
        void BurrowSpray(Vector3 tip,float angle,int id,float lean,Vector3 joint,bool sparse=false)
        {
            int twigs = Pick(6,1,1), leaves = sparse ? Pick(6,10,4) : Pick(7,15,4);
            var radial = tip-right*lean;
            radial.y = 0;
            float hang = Min(1,radial.sqrMagnitude/(BurrowSpan*BurrowSpan));
            var outward = radial.normalized;
            var along = Cross(up,outward);
            for (int j=0;j<twigs;j++)
            {
                int seed = 200+id*120+j*16;
                var bud = tip;
                if (j>0)
                {
                    var spread = Ray(angle+j*2*PI/5)*.36f;
                    spread += along*(.45f*hang*Dot(spread,along));
                    var spur = new Shoot(tip,spread + up*(.20f*Sample(seed)-.1f
                        - hang*(.9f*Dot(spread,outward)+.1f)),up*.045f);
                    SunroofWood(spur,.013f,.005f,3,2,joint:joint);
                    bud = spur.At(1);
                }
                for (int k=0;k<leaves;k++)
                {
                    int key = seed+k;
                    float a = angle+j*Turn+k*2*PI/leaves+.42f*(Sample(4000+key)-.5f);
                    float lift = Sample(8000+key);
                    float length = (lod==0 ? .37f : .66f)*(.78f+.38f*Sample(12000+key));
                    float rise = (lift-.52f)*(lod==0 ? .40f : .60f)-hang*(lod==0 ? .34f : .52f);
                    // Seen from the side four level leaves leave strips of sky.
                    // Far shoulders fold every other leaf down over their twig.
                    if (lod==2 && id>=15) rise += k%2==0 ? -.34f : .12f;
                    var leaf = new Shoot(bud,Ray(a)*(length*(1-.35f*hang))+outward*(.12f*hang)+up*rise,
                        up*(.091f+.052f*lift));
                    Blade(leaf,Ray(a+PI*.5f),Pick(105,234,520)*.001f,-.22f,.86f*lift-.4f,
                        shade,light*(.86f+.27f*lift),.043f,Pick(3,2,2),lod==0,joint,
                        pairs:Pick(8,7,3),bud:key);
                }
            }
        }
    }
}
