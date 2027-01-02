using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        internal static bool OrganwoodGully(Habitat bed,double east,double north)
        {
            // Leave wet hollows to Veil Tidewillow. Follow the same flow and
            // incision as ReliefShelf.WetGully on older Vesper terrain too.
            if (bed.Variety==2 || bed.Wind>.35f || bed.Clearance<1.2f) return false;
            OceanWorld.AboveValley(0,east,north,bed.Ground,out float flow,out float cut);
            return Max(flow,-cut)>=.25f;
        }

        // Coppiced ash habit. Side arms turn up at the same height, then
        // carry unequal lengths of bare wood below the five leaf columns.
        // Spread them in depth too so the row stays broken seen end on.
        static readonly (float across, float depth, float tip)[][] OrganLeaders =
        {
            new[] { (-4.35f,.64f,11.35f), (-2.1f,-1.14f,14.05f), (.32f,.55f,15f),
                    (2.04f,-.92f,13.55f), (4.04f,1.28f,12.46f) },
            new[] { (-3.62f,-1.31f,12.88f), (-1.55f,1.08f,13.45f), (.35f,-.76f,14.82f),
                    (2.65f,1.42f,14.32f), (4.74f,-.23f,11.62f) }
        };

        // Cut through a ring of the standing trunk. Both pieces keep
        // its exact outline even where the grain twists over a root.
        void OrganStool(WillowPart part, Vector3 fork)
        {
            bool furrows = lod==0 && !collision;
            int sides = furrows ? 48 : Pick(18,7,4), cut = Pick(5,2,1), steps = cut+Pick(9,3,1);
            int start = points.Count;
            int first = part==WillowPart.Log ? cut : 0;
            int last = part==WillowPart.Stump ? cut : steps;
            stout = Max(stout,.64f);
            for (int j=first; j<=last; j++)
            {
                float y = j<=cut ? Mathf.Lerp(-.55f,1.05f,(float)j/cut)
                    : Mathf.Lerp(1.05f,fork.y,(float)(j-cut)/(steps-cut));
                float t = Clamp01(y/fork.y);
                var centre = up*y+right*(fork.x*t)+forward*(.14f*Sin(PI*t));
                float fade = SmoothStep(1,0,InverseLerp(.68f,.98f,t));
                int row = points.Count;
                for (int i=0; i<sides; i++)
                {
                    float a = -2*PI*i/sides;
                    // Each furrow has a recessed floor between two high lips.
                    // Let the grain wander without crossing the next groove.
                    if (furrows)
                        a += .11f*t+.044f*Sin(3*a+6*t)+.022f*Sin(7*a-9*t);
                    float rib = Sin(5*a+3*t);
                    float r = .55f-.18f*t+.14f*Exp(-Max(0,y))+.028f*rib;
                    float tone = .83f+.16f*t+.1f*rib;
                    if (furrows)
                    {
                        bool groove = i%3==0;
                        float depth = .048f+.021f*Sample(340+i/3);
                        r += fade*(groove ? -depth : .012f);
                        tone *= Mathf.Lerp(1,groove ? .18f : 1.08f,fade);
                    }
                    else if (!collision) tone *= 1-.22f*fade;
                    var radial = Ray(a)*r;
                    Vertex(centre+radial,bark*tone,a,t,margin:radial,blade:WillowBark);
                    if (j==first) continue;
                    int p = row+i, q = row+(i+1)%sides;
                    Tri(p-sides,q-sides,p);
                    Tri(p,q-sides,q);
                }
            }
            int top = points.Count-sides;
            // The fluted outline is concave. Fan from the axis on both cut faces.
            if (furrows)
            {
                int bottomCentre = points.Count;
                Vertex(points[start]-(Vector3)tissue[start],bark,0,uv[start].y,blade:WillowBark);
                Vertex(points[top]-(Vector3)tissue[top],bark,0,uv[top].y,blade:WillowBark);
                for (int i=0; i<sides; i++)
                {
                    int next = (i+1)%sides;
                    Tri(bottomCentre,start+next,start+i);
                    Tri(bottomCentre+1,top+i,top+next);
                }
            }
            else for (int i=1; i<sides-1; i++)
            {
                Tri(start,start+i+1,start+i);
                Tri(top,top+i,top+i+1);
            }

            if (part==WillowPart.Log || lod!=0 || collision) return;
            for (int i=0; i<6; i++)
            {
                var outwards = Ray(RootAngle(i));
                var foot = outwards*(.92f+.52f*RootStrength(i))-up*.55f;
                var root = up*(.60f+.20f*Sample(218+i))+outwards*.39f;
                Stem(new Shoot(root,foot-root,-outwards*.19f),.24f,.06f,7,5);
            }
        }

        void Organwood(WillowPart part)
        {
            var fork = up*5.16f + right*(lineage.Population==0 ? .24f : -.32f);
            OrganStool(part,fork);
            if (part==WillowPart.Stump || collision) return;

            var leaders = OrganLeaders[lineage.Population];
            for (int i=0; i<leaders.Length; i++)
            {
                var (x,z,top) = leaders[i];
                var offset = new Vector3(x,0,z);
                var hinge = new Bough(.08f+.84f*Sample(135+i));
                var basePoint = fork-up*(.13f+.13f*Abs(x));
                var elbow = offset+up*(7.77f+.28f*Sample(215+i));
                var arm = new Shoot(basePoint,elbow-basePoint,up*.54f-offset*.19f);
                Stem(arm,.245f,.132f,Pick(10,5,3),Pick(9,4,2),branch:hinge);

                var leader = new Shoot(elbow,up*(top-elbow.y-.63f)+Ray(i*Turn)*.14f,offset*.025f);
                var joint = hinge.Fork(1);
                int steps = Pick(8,3,1);
                Stem(leader,.144f,.025f,Pick(8,4,3),steps,branch:joint);
                OrganCrown(leader,steps,joint,i);
            }
        }

        void OrganCrown(Shoot leader, int steps, Bough joint, int index)
        {
            // Keep the same spiral of buds as distance merges a spray into
            // one broader blade. Lower sprays droop, the tip reaches up.
            for (int j=0; j<24; j++)
            {
                if (lod==2 && j%2==0) continue;
                int bud = 6000+index*240+j*10;
                float h = (j+.45f*Sample(bud))/24;
                float t = 1-(1-h)*Min(.97f,2.85f/leader.Length);
                var root = leader.Join(t,steps);
                var wind = joint.At(t);
                float angle = Whorl(j)+index*Turn;
                var ray = Ray(angle);
                float width = .38f+.62f*Sin(PI*h);
                var twig = new Shoot(root,ray*(width*(.52f+.19f*Sample(bud+1)))+up*(h*.55f-.28f),up*.09f);
                if (lod==0) Stem(twig,.032f,.009f,3,2,joint:wind);
                int leaves = Pick(6,3,1);
                for (int k=0; k<leaves; k++)
                {
                    float seed = Sample(bud+2+k);
                    float a = angle+(k==0 ? 0 : (k%2==0 ? 1 : -1)*(.54f+.81f*seed));
                    var start = lod==0 ? twig.Join(1-.14f*k,2) : root;
                    var tip = twig.At(1)+Ray(a)*(.28f+.34f*seed)*width+up*(1.32f*h-.88f+.38f*seed);
                    var leaf = new Shoot(start,tip-start,ray*.12f+up*.11f);
                    var tint = Color.Lerp(shade,light,.48f+.38f*h+.14f*seed);
                    Blade(leaf,Ray(a+PI*.5f),Pick(16,32,66)*.01f,-.3f,seed-.5f,
                        shade,tint,.11f,Pick(3,2,2),lod==0,wind,bud:bud+k);
                }
            }
        }
    }
}
