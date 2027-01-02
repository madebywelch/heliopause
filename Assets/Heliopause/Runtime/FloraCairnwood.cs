using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // Scots pine on rocky knolls, study 07. Two high heads behind three
        // lower ones, with the short arm reaching out towards the viewer.
        void Cairnwood(WillowPart part)
        {
            var fork = up*2.35f - right*.32f;
            SunroofBole(part,fork);
            if (part != WillowPart.Log && (lod == 0 || collision)) WillowRoots();
            if (part == WillowPart.Stump) return;

            for (int i = 0; i < 5; i++)
            {
                var head = i switch
                {
                    0 => new Vector3(-3.81f,4.91f,.35f),
                    1 => new Vector3(-1.49f,6.96f,-1.65f),
                    2 => new Vector3(1.66f,6.36f,-1.44f),
                    3 => new Vector3(3.94f,4.21f,.46f),
                    _ => new Vector3(.46f,4.38f,2.87f)
                };
                if (lineage.Population != 0)
                    head = new Vector3(-head.x*.94f,head.y+.17f*head.x,head.z*1.13f);
                head += Ray(i*Turn)*(.36f*(Sample(310+i)-.5f)) + up*(.44f*(Sample(320+i)-.5f));
                var outward = ProjectOnPlane(head-fork,up).normalized;
                var elbow = (fork+head)*.5f - up*.31f
                    + Cross(up,outward)*(.68f*(Sample(330+i)-.5f));
                var hinge = new Bough(Sample(340+i));
                var joint = hinge.At(1);
                SunroofWood(new Shoot(fork,elbow-fork,-outward*.12f),.21f,.137f,
                    Pick(9,5,3),Pick(4,2,1),hinge);
                SunroofWood(new Shoot(elbow,head-elbow,outward*.17f),.15f,.044f,
                    Pick(7,4,3),Pick(4,2,1),joint:joint);
                if (!collision) CairnwoodHead(head,i,joint);
            }
        }

        void CairnwoodHead(Vector3 centre,int id,Vector3 joint)
        {
            // Spread the buds over a sphere. The same upper and lower limits
            // hold when a single wide spray replaces a twig and its leaves.
            int buds = Pick(30,24,11);
            float radius = 1.26f+.17f*Sample(350+id);
            for (int j = 0; j < buds; j++)
            {
                int seed = 40*id+j;
                float y = (2f*j+1)/buds-1;
                float a = j*Turn+id;
                var axis = Ray(a)*Sqrt(1-y*y)+up*(.86f*y);
                var side = Ray(a+PI*.5f);
                var tip = axis*(radius*(.91f+.16f*Sample(400+seed)));
                var twig = new Shoot(centre,tip*.53f,up*.08f);
                if (lod == 0) SunroofWood(twig,.035f,.012f,3,1,joint:joint);
                var bud = lod == 0 ? twig.At(1) : centre;
                for (int k = 0; k < (lod == 0 ? 5 : 1); k++)
                {
                    int key = seed*5+k;
                    float angle = k*Turn+seed;
                    var spread = side*Cos(angle)+Cross(axis,side)*Sin(angle);
                    var end = centre+tip;
                    if (k > 0) end += spread*.42f-axis*.13f;
                    var leaf = new Shoot(bud,end-bud,up*.145f+spread*.09f);
                    float tone = .86f+.19f*y+.19f*Sample(700+key);
                    Blade(leaf,spread,Pick(23,61,88)*.01f,.33f,Sample(1800+key)-.5f,
                        shade,light*tone,.085f,Pick(3,2,2),lod==0,joint,
                        pairs:Pick(4,6,5),bud:key);
                }
            }
        }
    }
}
