using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // Vesper plain, hp-bgylqy. One straight leader above five load-bearing
        // arms. The outer fans sit lower than the inner ones, even from below.
        void Sunroof(WillowPart part)
        {
            // Lift the whole umbrella above young pines as the tree grows.
            // Keep the crown depth and the shared stump cut unchanged.
            const float forkHeight = 12.55f;
            var fork = up*forkHeight + right*.21f;
            SunroofBole(part,fork);
            if (part != WillowPart.Log && (lod == 0 || collision)) WillowRoots();
            if (part == WillowPart.Stump) return;

            var top = fork + up*5.65f - right*.34f;
            SunroofWood(new Shoot(fork,top-fork,forward*.16f),.21f,.042f,Pick(8,4,3),Pick(6,2,1));
            if (collision) return;

            SunroofFan(top,0,0,default);
            int steps = Pick(9,4,2);
            for (int i = 0; i < 5; i++)
            {
                float angle = i*(2*PI/5) + .24f*(Sample(120+i)-.5f);
                var outward = Ray(angle);
                // Wind shortens the exposed shoulder. Keep the gap on the
                // same side when the player walks through a detail transition.
                float reach = 7.55f + .9f*(Sample(140+i)-.5f)
                    + (lineage.Population == 0 ? .85f : -1.15f)*outward.x;
                var end = outward*reach + up*(forkHeight+4.5f+.6f*(Sample(160+i)-.5f));
                var arm = new Shoot(fork,end-fork,up*1.13f-outward*1.53f);
                var hinge = new Bough(Sample(180+i));
                SunroofWood(arm,.207f,.038f,Pick(9,5,3),steps,hinge);
                SunroofFan(end,angle,1+5*i,hinge.At(1));

                // Two pairs of side forks tile the inner and outer rings.
                for (int j = 0; j < 4; j++)
                {
                    bool inner = j < 2;
                    float t = (inner ? .48f : .72f) + .05f*(j%2);
                    float a = angle + (j%2 == 0 ? -1 : 1)*(inner ? .32f : .418f);
                    int id = 2+5*i+j;
                    var root = arm.Join(t,steps);
                    var tip = Ray(a)*(reach*(inner ? .53f : .98f))
                        + up*(forkHeight+(inner ? 5.18f : 4.5f)+.73f*(Sample(220+id)-.5f));
                    var joint = hinge.At(t);
                    if (lod < 2)
                        SunroofWood(new Shoot(root,tip-root,up*.38f),inner ? .095f : .066f,
                            .021f,Pick(5,3,3),Pick(4,1,1),joint:joint);
                    SunroofFan(tip,a,id,joint);
                }
            }
        }

        // Cut through the same horizontal ring for both halves. The stem
        // below the cut is vertical, so their fluted rims meet exactly.
        void SunroofBole(WillowPart part, Vector3 fork, float cutRadius = .47f, Vector3 bow = default, float girth = 1)
        {
            int sides = collision ? 10 : Pick(24,8,4);
            int steps = Pick(8,3,bow == zero ? 1 : 2);
            stout = Max(stout,girth*(cutRadius+.03f));
            int first = points.Count;
            for (int j = part == WillowPart.Log ? 0 : -steps; j <= steps; j++)
            {
                float t = (float)j/steps;
                var centre = t < 0 ? up*(1.05f+1.55f*t) : Vector3.Lerp(up*1.05f,fork,t)+bow*(4*t*(1-t));
                int row = points.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = 2*PI*i/sides;
                    float rib = Cos(7*a+.8f*t);
                    float radius = girth*(cutRadius-.06f*t+.023f*rib)+Flare(centre.y-Soil,a);
                    var offset = Ray(a)*radius;
                    // Negative V marks water droplets in Flora.shader, even on wood.
                    Vertex(centre+offset,bark*(.87f+.1f*rib+.08f*t),a,.5f*(t+1),margin:offset,blade:WillowBark);
                    if (row == first) continue;
                    int p = row+i, q = row+(i+1)%sides;
                    Tri(p-sides,p,q-sides);
                    Tri(q-sides,p,q);
                }
                if (j == 0 && part == WillowPart.Stump) break;
            }
            int last = points.Count-sides;
            // Duplicate the sawn rim for a flat end grain normal. Keep the
            // same radial margin so it narrows with the bark during fades.
            if (part != WillowPart.Whole && !collision)
            {
                int rim = part == WillowPart.Stump ? last : first;
                if (part == WillowPart.Stump) last = points.Count;
                else first = points.Count;
                for (int i = 0; i < sides; i++)
                    Vertex(points[rim+i],new Color32(171,131,86,0),0,0,margin:tissue[rim+i],blade:Wood);
            }
            for (int i = 1; i < sides-1; i++)
            {
                Tri(first,first+i,first+i+1);
                Tri(last,last+i+1,last+i);
            }
        }

        void SunroofWood(Shoot path, float radius, float tip, int sides, int steps,
            Bough branch = default, Vector3? joint = null)
        {
            int start = crown.Count;
            Stem(path,radius,tip,sides,steps,branch:branch,joint:joint);
            for (int i = start; i < crown.Count; i++)
                crown[i] = new Vector4(0,0,0,WillowBark);
        }

        void SunroofFan(Vector3 centre, float angle, int id, Vector3 joint)
        {
            // Up close, six short twigs carry separate sprays around the bud.
            // Further away wider compound leaves span the same envelope.
            int sprays = Pick(7,1,1), leaves = Pick(6,10,4);
            for (int j = 0; j < sprays; j++)
            {
                int seed = id*113+j*13;
                var bud = centre;
                if (j > 0)
                {
                    var twig = new Shoot(centre,Ray(angle+j*PI/3)*1.26f
                        + up*(.68f*Sample(500+seed)-.43f),up*.22f);
                    SunroofWood(twig,.027f,.009f,3,2,joint:joint);
                    bud = twig.At(1);
                }
                for (int k = 0; k < leaves; k++)
                {
                    int key = seed+k;
                    float a = angle+j*Turn+k*(2*PI/leaves)+.37f*(Sample(900+key)-.5f);
                    float lift = Sample(4200+key);
                    float length = (lod == 0 ? 1.45f : 2.69f)*(.84f+.28f*Sample(8100+key));
                    var leaf = new Shoot(bud,Ray(a)*length+up*(1.24f*lift-.68f),
                        up*(.31f+.28f*lift)+Ray(a+PI*.5f)*.14f);
                    Blade(leaf,Ray(a+PI*.5f),Pick(49,96,175)*.01f,-.24f,.76f*lift-.36f,
                        shade,light*(.84f+.34f*lift),.12f,Pick(3,2,2),lod==0,joint,
                        pairs:Pick(9,6,4),bud:key);
                }
            }
        }
    }
}
