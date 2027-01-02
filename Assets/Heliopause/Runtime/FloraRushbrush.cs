using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // Basket willow stool, hp-ce9qnm A2. The outside rods bow out later
        // and stop lower, leaving daylight under a single arched brush.
        void Rushbrush(WillowPart part)
        {
            const float cut = 1.05f;
            if (collision)
            {
                // The bound foot is solid. Leave the spaces between tips open.
                float bottom = part == WillowPart.Log ? cut : -.26f;
                float top = part == WillowPart.Stump ? cut : 2.56f;
                Stem(new Shoot(up*bottom,up*(top-bottom),zero),.16f,
                    part == WillowPart.Stump ? .16f : .07f,8,2);
                return;
            }

            for (int i = 0; i < 19; i++)
            {
                // Retain the leader and alternate outside rods at distance.
                if (lod == 2 && (i < 12 ? i%2 != 0 : i != 18)) continue;
                float ring = i < 12 ? 1 : i < 18 ? .54f : 0;
                float a = i*PI/6*(i < 12 ? 1 : 2) + (i < 12 ? 0 : .26f)
                    + .19f*(Sample(110+i)-.5f);
                var ray = Ray(a);
                float lean = lineage.Population == 0 ? .17f : -.23f;
                float reach = ring*(1.22f+.24f*(Sample(150+i)-.5f)+lean*ray.x);
                float height = 3.52f-.56f*ring*ring+.27f*(Sample(190+i)-.5f)+.1f*ray.z;
                var foot = ray*(.09f*ring)-up*.26f;
                var rim = ray*(.19f*ring)+up*cut;
                var tip = ray*reach+right*lean+up*height;
                float radius = Pick(35,42,72)*.001f;
                if (part != WillowPart.Log)
                    Stem(new Shoot(foot,rim-foot,zero),radius*1.16f,radius,Pick(7,4,3),1);
                if (part == WillowPart.Stump) continue;

                var rod = new Shoot(rim,tip-rim,-ray*(.22f*reach));
                var hinge = new Bough(Sample(230+i));
                int steps = Pick(7,4,2);
                Stem(rod,radius,radius*.29f,Pick(7,4,3),steps,branch:hinge);
                RushbrushTuft(rod,steps,hinge,a,i);
            }
        }

        void RushbrushTuft(Shoot rod,int steps,Bough hinge,float angle,int id)
        {
            int count = Pick(48,15,6);
            for (int j = 0; j < count; j++)
            {
                int key = id*50+j;
                float level = j/(count-1f);
                float t = .69f+.31f*level;
                float a = angle+j*Turn+.38f*Sample(310+key);
                // Short upright blades at the bud, longer ones peeling out
                // below it, with shaded undersides around the bare stems.
                float spread = (.41f-.26f*level)*(.78f+.42f*Sample(1410+key));
                float lift = .28f+.29f*level+.14f*(Sample(2510+key)-.5f);
                var leaf = new Shoot(rod.Join(t,steps),Ray(a)*spread+up*lift,
                    Ray(a)*.065f-up*.043f);
                Blade(leaf,Ray(a+PI*.5f),Pick(74,160,340)*.001f,.29f,
                    .82f*(Sample(3610+key)-.5f),shade,light*(.72f+.38f*level),
                    .15f,Pick(3,2,2),lod==0,hinge.At(t),bud:key);
            }
        }
    }
}
