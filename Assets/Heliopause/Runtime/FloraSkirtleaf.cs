using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // hp-bxix00 A2. Five canes share a stool. The lower skirts reach
        // beyond the rising canes, with a small separate crown on the leader.
        void Skirtleaf(WillowPart part)
        {
            float lean = lineage.Population == 0 ? .23f : -.32f;
            for (int i = 0; i < 6; i++)
            {
                bool leader = i == 5;
                float angle = i*2*PI/5 + .28f*(Sample(71+i)-.5f);
                var outwards = Ray(angle);
                float reach = leader ? 0 : .98f + lean*outwards.x + .29f*(Sample(87+i)-.5f);
                var foot = up*Soil + outwards*(leader ? 0 : .115f);
                var basePoint = foot+down*.4f;
                var cut = up*1.05f + outwards*(reach*.46f);
                var head = outwards*reach + up*(leader ? 3.14f : 2.28f+.37f*(Sample(93+i)-.5f));
                if (leader) head += right*lean;
                int sides = Pick(9,5,3);
                if (part != WillowPart.Log)
                {
                    if (!leader && (lod == 0 || collision))
                        SkirtWood(foot,foot+outwards*.64f+down*.31f,up*.09f,.082f,.024f,5,3);
                    SkirtWood(basePoint,cut,default,.092f,.07f,sides,Pick(4,2,1));
                }
                if (part == WillowPart.Stump) continue;
                int steps = Pick(6,3,1);
                // Match the axis on both sides of the cut, including the log collider.
                var lower = cut-basePoint;
                var bow = (lower*((head.y-cut.y)/lower.y)-(head-cut))*.25f;
                Shoot cane = SkirtWood(cut,head,bow,
                    .07f,.023f,sides,steps);
                if (collision) continue;

                for (int tier = 0; tier < 3; tier++)
                {
                    float t = tier*.5f;
                    var start = cane.Join(t,steps);
                    int id = 3*i+tier;
                    // Alternate the forks to close the spaces between neighbours.
                    float a = leader ? angle+tier*Turn : angle+(tier == 1 ? -.38f : .25f);
                    var tip = start + Ray(a)*(leader ? .24f : .66f-.09f*tier)
                        + up*(.08f+.15f*(Sample(122+id)-.5f));
                    var hinge = new Bough(Sample(171+id));
                    if (lod < 2)
                        SkirtWood(start,tip,up*.085f,.033f,.009f,Pick(5,3,3),Pick(3,1,1),hinge);
                    else Limb(new Shoot(start,tip-start,default),hinge,.033f,1);
                    SkirtSpray(tip,a,id,hinge.At(1));
                }
            }
        }

        Shoot SkirtWood(Vector3 from, Vector3 to, Vector3 bow, float radius, float end,
            int sides, int steps, Bough branch = default, Vector3? joint = null)
        {
            int first = crown.Count;
            var path = new Shoot(from,to-from,bow);
            Stem(path,radius,end,sides,steps,branch:branch,joint:joint);
            for (int n = first; n < crown.Count; n++)
                crown[n] = new Vector4(0,0,0,WillowBark);
            return path;
        }

        void SkirtSpray(Vector3 centre, float angle, int id, Vector3 joint)
        {
            // Preserve each spray as a few broad blades at distance. Up close
            // resolve the same span into four fans on short woody petioles.
            int fans = Pick(4,1,1), leaves = Pick(7,9,5);
            for (int j = 0; j < fans; j++)
            {
                float a = angle+j*Turn;
                var bud = centre;
                if (j > 0)
                {
                    bud += Ray(a)*.34f + up*(.24f*Sample(251+4*id+j)-.12f);
                    SkirtWood(centre,bud,up*.04f,.014f,.006f,3,2,joint:joint);
                }
                for (int k = 0; k < leaves; k++)
                {
                    int key = 40*id+10*j+k;
                    float yaw = a+2*PI*k/leaves+.38f*(Sample(400+key)-.5f);
                    float lift = Sample(1400+key);
                    float length = (lod == 0 ? .62f : .91f)*(.82f+.33f*Sample(2400+key));
                    var leaf = new Shoot(bud,Ray(yaw)*length+up*(.41f*lift-.27f),
                        up*(.12f+.09f*lift));
                    Blade(leaf,Ray(yaw+PI*.5f),Pick(23,36,53)*.01f,-.29f,.54f*lift-.28f,
                        shade,light*(.79f+.37f*lift),.095f,Pick(3,3,2),lod==0,joint,
                        veins:lod==0,pairs:Pick(8,6,4),bud:key);
                }
            }
        }
    }
}
