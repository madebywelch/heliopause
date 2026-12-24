using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    // All sizes are metres. The three resolutions grow from the same spiral
    // and centreline so reducing detail does not relocate a branch or trunk.
    public sealed class FloraGeometry
    {
        const float Turn = 2.3999632f; // golden angle
        readonly bool ochre;
        readonly int variant, lod;
        readonly float range;
        readonly Color bark, shade, light, pollen;
        readonly List<Vector3> points = new();
        readonly List<Color32> colors = new();
        readonly List<Vector4> uv = new();
        readonly List<int> faces = new();

        public static float Range(int species) => species switch
        {
            0 => 320, 1 => 120, 2 => 60, 3 => 34,
            _ => throw new System.ArgumentOutOfRangeException(nameof(species))
        };

        public static Mesh Build(int world, int species, int variant, int lod)
        {
            var plant = new FloraGeometry(world, species, variant, lod);
            switch (species)
            {
                case 0: plant.Tree(); break;
                case 1: plant.Shrub(); break;
                case 2: plant.Rosette(); break;
                case 3: plant.Grass(); break;
            }
            return plant.Finish($"Flora {world}/{species}/{variant} LOD{lod}", false);
        }

        public static Mesh Trunk(int world, int variant)
        {
            var stem = new FloraGeometry(world, 0, variant, 0);
            stem.Core(8, 10);
            return stem.Finish($"Trunk {world}/{variant}", true);
        }

        FloraGeometry(int world, int species, int variant, int lod)
        {
            ochre = world == 1;
            this.variant = variant;
            this.lod = lod;
            range = Range(species);
            bark = ochre ? new Color32(131,77,60,0) : new Color32(79,76,70,0);
            pollen = ochre ? new Color32(255,208,110,255) : new Color32(251,131,65,255);
            if (ochre)
            {
                shade = new Color32(79,31,57,255);
                light = variant switch
                {
                    0 => new Color32(212,90,46,255),
                    1 => new Color32(190,72,88,255),
                    _ => new Color32(234,152,67,255)
                };
            }
            else
            {
                shade = new Color32(26,57,58,255);
                light = variant switch
                {
                    0 => new Color32(127,181,142,255),
                    1 => new Color32(138,174,119,255),
                    _ => new Color32(122,162,170,255)
                };
            }
        }

        static Vector3 Ray(float angle) => new(Cos(angle),0,Sin(angle));
        int Pick(int near, int mid, int far) => lod == 0 ? near : lod == 1 ? mid : far;

        // Address each bud independently, even when its neighbours are culled.
        float Sample(int i)
        {
            uint h = unchecked((uint)(131 + 271 * variant + 109 * i) * 0x9e3779b9u);
            h = unchecked((h ^ (h >> 16)) * 0x7feb352du);
            return (h ^ (h >> 15)) * (1f / 4294967296f);
        }

        Mesh Finish(string name, bool collision)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(points);
            mesh.SetTriangles(faces, 0);
            if (!collision)
            {
                mesh.SetColors(colors);
                mesh.SetUVs(0, uv);
                mesh.RecalculateNormals();
                // Include the largest deflection under wind and jet wash.
                var bounds = mesh.bounds;
                bounds.Expand(range > 200 ? 1.4f : .52f);
                mesh.bounds = bounds;
            }
            return mesh;
        }

        void Vertex(Vector3 p, Color color, float u, float v, float bend = 0)
        {
            points.Add(p);
            colors.Add(color);
            uv.Add(new Vector4(u, v, bend, range));
        }

        void Tri(int a, int b, int c)
        {
            faces.Add(a);
            faces.Add(b);
            faces.Add(c);
        }

        readonly struct Shoot
        {
            readonly Vector3 root, delta, bow;
            public Shoot(Vector3 root, Vector3 delta, Vector3 bow)
            {
                this.root = root;
                this.delta = delta;
                this.bow = bow;
            }
            public Vector3 At(float t) => root + delta * t + bow * (4*t*(1-t));
            public Vector3 Axis(float t) => (delta + bow * (4-8*t)).normalized;

            // Attach to the actual polygonal stem, including at coarse LODs.
            public Vector3 Join(float t, int steps)
            {
                float j = Floor(t * steps);
                return Vector3.Lerp(At(j/steps), At((j+1)/steps), t*steps-j);
            }
        }

        Shoot Axis => new(down * .5f, up * (ochre ? 7.69f : 7.97f + variant*.21f)
            + right * (variant * .81f - .87f), Ray(variant + .4f) * (ochre ? .68f : .56f));

        void Core(int sides, int steps) => Stem(Axis, .235f, .048f, sides, steps, true);

        // Sweep a closed taper with shared rings. The same profile, including
        // root flare, drives the solid collider and visible bark.
        void Stem(Shoot path, float radius, float end, int sides, int steps, bool main = false)
        {
            int start = points.Count;
            Vector3 u = Abs(path.Axis(0).y) > .8f ? right : up;
            for (int j = 0; j <= steps; j++)
            {
                float t = (float)j / steps;
                Vector3 axis = path.Axis(t), v = Cross(axis,u).normalized;
                u = Cross(v,axis);
                float r = Mathf.Lerp(radius,end,t*t*.64f+t*.36f);
                if (main) r *= 1 + .62f * Pow(1-t,18) + (ochre ? .14f * Sin(2*PI*t) : 0);
                int row = points.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * (2*PI/sides);
                    float rib = Sin(5*a + 4*t);
                    Vector3 radial = u * Cos(a) + v * Sin(a);
                    Color tint = bark * (.77f + .24f*t + .09f*rib);
                    Vertex(path.At(t) + radial * (r * (1 + .052f*rib)), tint, a,t);
                    if (j == 0) continue;
                    int p = row+i, q = row + (i+1)%sides;
                    Tri(p-sides,q-sides,p);
                    Tri(p,q-sides,q);
                }
            }
            int top = start + sides*steps;
            for (int i = 1; i < sides-1; i++)
            {
                Tri(start,start+i+1,start+i);
                Tri(top,top+i,top+i+1);
            }
        }

        // A twisting, keeled blade with an arched midrib. Positive roll curls
        // the margins into a cup, negative roll lets the lobes fall away.
        void Blade(Shoot path, Vector3 side, float width, float roll, float twist,
            Color baseColor, Color tip, float bend, int steps, bool ridge)
        {
            int columns = ridge ? 3 : 2;
            for (int j = 0; j <= steps; j++)
            {
                float t = (float)j / steps;
                int row = points.Count;
                Color tone = Color.Lerp(baseColor,tip,.28f * t + .72f * Sqrt(t));
                tone.a = 1;
                Vector3 center = path.At(t);
                if (j == steps)
                {
                    Vertex(center,tone,0,1,bend);
                    for (int i = row-columns; i < row-1; i++) Tri(i,i+1,row);
                    break;
                }
                Vector3 axis = path.Axis(t), normal = Cross(side,axis).normalized;
                Vector3 span = Cross(axis,normal);
                float phi = twist*t;
                side = span;
                span = side * Cos(phi) + normal * Sin(phi);
                normal = Cross(span,axis);
                float profile = Sin(PI*Pow(t,ochre ? 1.39f : .87f + .2f*twist));
                float w = width * (.048f + .952f * Pow(Max(0,profile),ochre ? .62f : .56f));
                if (steps == 1) w = width;
                for (int i = 0; i < columns; i++)
                {
                    float x = i * 2f/(columns-1) - 1;
                    float edge = Sin(31*t+13*twist+2*x);
                    Vector3 p = center + (span*x*(1+.077f*edge) + normal*((roll+.12f*edge)*x*x)) * w;
                    Vertex(p,tone,x,t,bend*t*t);
                    if (i == 0 || j == 0) continue;
                    int q = row+i;
                    Tri(q-columns-1,q-columns,q-1);
                    Tri(q-1,q-columns,q);
                }
            }
        }

        void Tree()
        {
            int steps = Pick(18,8,3);
            Core(Pick(16,7,4),steps);
            if (lod == 0)
            {
                for (int i = 0; i < 6; i++)
                {
                    float a = i*Turn;
                    float t = .16f + .095f*Sample(i+24);
                    var buttress = new Shoot(Axis.Join(t,steps), Ray(a) * (.48f+.35f*Sample(i))
                        - up*(t*8.65f), -Ray(a)*.14f);
                    Stem(buttress,.146f,.052f,6,5);
                    // Small epiphytes occupy the sheltered flutes above the roots.
                    if (i == variant || i == variant+2)
                    {
                        var root = buttress.Join(i==variant ? .54f : .27f,5) + Ray(a)*.091f;
                        for (int j = 0; j < 6; j++)
                        {
                            float k = Sample(i*18+j);
                            float b = a+j*.43f-1.4f;
                            var blade = new Shoot(root,Ray(b)*(.27f+.25f*k)+up*(.17f*k-.25f),
                                up*(.08f+.074f*k) + Ray(a)*.062f);
                            Blade(blade,Ray(b+PI*.5f),.061f,-.18f,.7f-k,shade,light,.06f,6,true);
                        }
                    }
                }
            }
            int count = ochre ? 9 : 10;
            for (int i = 0; i < count; i++)
            {
                float q = (float)i / (count-1), k = Sample(i+19);
                float bottom = ochre ? .39f : variant == 0 ? .43f : .31f;
                float t = Mathf.Lerp(bottom,1,q + .08f*(k-.5f)*Sin(PI*q));
                float a = Turn*i + .66f*k;
                float reach = (variant == 1 ? 1.66f : 2.02f) * (.83f+.27f*k) * (1-.74f*Pow(q,3));
                float rise = ochre ? 1.37f + 1.12f*Sin(q*PI) - .75f*q
                    : .49f + 1.2f*Sample(i+63) + (variant == 0 ? .39f : -.27f)*(1-q);
                float arch = ochre ? -.52f : variant == 2 ? .47f : .22f;
                var branch = new Shoot(Axis.Join(t,steps), Ray(a)*reach + up*rise,
                    Ray(a+PI*.5f)*(.61f*k-.3f) + up*arch);
                Spray(branch,a,i,1,true);
                if (i%3 == 2 || i == count-1) continue;
                float b = a + (k<.5f ? 1 : -1)*(.8f+.71f*Sample(i+55));
                var joint = branch.Join(.51f,Pick(6,3,1));
                var fork = new Shoot(joint, Ray(b)*(.64f+.48f*k) + up*(ochre ? 1.14f : .23f+.54f*k),
                    up*arch*.56f-Ray(a)*.17f);
                Spray(fork,b,i+count,.78f,true);
            }
        }

        void Shrub()
        {
            for (int i = 0; i < 5; i++)
            {
                float a = Turn*i;
                var stem = new Shoot(down*.11f,Ray(a)*(.15f+i*.083f) + up*(1.12f-.095f*i),
                    Ray(a-.64f)*(ochre ? -.1f : .1f));
                Spray(stem,a,i,.44f,false);
            }
        }

        // Ochre stores water in upright cupped rosettes. Vesper spreads
        // paired streamers along each bough, shedding rain at their tips.
        void Spray(Shoot branch, float angle, int index, float size, bool tree)
        {
            int count = tree ? Pick(13,6,2) : Pick(8,4,2);
            int sections = tree ? Pick(6,3,1) : Pick(5,2,1);
            if (lod == 2)
                Blade(branch,up,.099f*size,0,0,bark,shade,0,1,false);
            else
                Stem(branch,.105f*size,.018f*size,Pick(tree ? 6 : 5,3,3),sections);

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / (count-1);
                int bud = index*23 + i + 44;
                float k = Sample(bud);
                float along = ochre ? .61f+.39f*t : .21f+.79f*t;
                float a = angle + (ochre ? Turn*i : (i%2==0 ? 1 : -1)*(1.48f-t+.53f*k));
                float reach = ochre ? .54f+.67f*k : .75f+.55f*k;
                float rise = ochre ? .39f+.74f*Sample(bud+321) : -.97f + k*.75f + t*.72f;
                float bow = ochre ? -.105f : .31f+.19f*Sample(bud+130);
                if (lod == 2)
                {
                    along = .79f;
                    a = angle + (i-.5f)*1.7f;
                    rise = ochre ? 1.2f : (i==0 ? -.62f : .49f);
                    reach = 1.32f;
                }
                float w = Pick(165,315,620)*.001f * (ochre ? 1.32f : 1);
                var leaf = new Shoot(branch.Join(along,sections), (Ray(a)*reach+up*rise)*size,
                    (up*bow + Ray(a+PI*.5f) * (.44f*k-.24f))*size);
                var tip = Color.Lerp(light,pollen,ochre ? .29f*k : .075f*k) * (.73f+.43f*k);
                Blade(leaf,Ray(a+PI*.5f),w*size,ochre ? .38f : -.22f,2.23f*k-1.18f,
                    shade,tip,size*.16f,tree ? Pick(7,3,2) : Pick(6,3,2),lod==0 && i%3!=0);
            }
            if (lod==0 && index%3==1) Bloom(branch.At(1),angle,size);
            if (!tree || ochre) return;
            int trails = Pick(5,2,1);
            for (int n = 0; n < trails; n++)
            {
                int i = lod == 0 ? n : lod == 1 ? 1+2*n : 2;
                float t = .76f + i*.059f;
                float a = angle + .66f*i-1.32f;
                float length = (.79f+.8f*Sample(i+index*19))*(variant==2 ? 1.5f : 1);
                var drape = new Shoot(branch.Join(t,sections),
                    (down*length + Ray(a)*.51f)*size, Ray(a+.56f)*(.19f*size));
                Blade(drape,Ray(a+PI*.5f),Pick(42,96,153)*.001f*size,0,1.83f,shade,light,
                    size*.19f,Pick(7,2,1),false);
            }
        }

        void Bloom(Vector3 basePoint, float angle, float size)
        {
            for (int i = 0; i < 7; i++)
            {
                float a = angle + Turn*i + .53f*Sample(i);
                var petal = new Shoot(basePoint,
                    (Ray(a)*(.062f+.022f*i) + up*(.34f-.036f*i)) * size,
                    (Ray(a)*.024f+up*.042f)*size);
                Blade(petal,Ray(a+PI*.5f),.046f*size,.37f,.4f,
                    Color.Lerp(shade,pollen,.48f),pollen,.023f*size,4,true);
            }
        }

        void Rosette()
        {
            int count = Pick(16,11,8);
            for (int i = 0; i < count; i++)
            {
                float a = i*Turn, k = Sample(i), q = (float)i / count;
                var path = new Shoot(down*.038f,
                    up*(.45f-.33f*q + .052f*k) + Ray(a)*(.064f+.29f*q),
                    Ray(a-.4f) * (ochre ? -.035f : .022f) + up*(ochre ? .01f : .071f));
                Blade(path,Ray(a+PI*.5f),Pick(47,76,99)*.001f,ochre ? .48f : -.38f,
                    .93f*k-.51f,shade,Color.Lerp(light,pollen,k*k*.59f),.108f,
                    Pick(9,4,2),lod == 0 && i%4!=0);
            }
            if (lod == 2 || variant == 1) return;
            var stalk = new Shoot(down*.023f,up*(.45f+.072f*Sample(40)),Ray(variant*Turn)*.051f);
            if (lod == 0)
            {
                Stem(stalk,.009f,.004f,6,6);
                for (int i = 0; i < 5; i++)
                {
                    float a = i*Turn;
                    var sepal = new Shoot(stalk.Join(.94f,6),Ray(a)*.041f+up*.064f,up*.021f);
                    Blade(sepal,Ray(a+PI*.5f),.008f,.35f,.7f,shade,light,.018f,4,false);
                }
                Bloom(stalk.At(1),.1f,.32f);
            }
            else
            {
                var bud = new Shoot(stalk.At(1),up*.09f,zero);
                Blade(stalk,right,.015f,0,0,bark,shade,0,2,false);
                Blade(bud,right,.054f,0,.4f,shade,pollen,.02f,3,false);
                Blade(bud,forward,.054f,0,.4f,shade,pollen,.02f,3,false);
            }
        }

        void Grass()
        {
            int count = Pick(16,12,10);
            for (int i = 0; i < count; i++)
            {
                float a = i*Turn, k = Sample(i+29), q = Sample(i);
                float h = .19f+.19f*k, reach = .054f+q*.13f;
                Vector3 root = Ray(a)*(.087f*q) - up*.045f;
                var path = new Shoot(root,up*h+Ray(a)*reach,
                    Ray(a) * (ochre ? -.024f : -.04f) + up*(ochre ? .01f : .041f));
                int steps = Pick(4,2,i<2 ? 2 : 1);
                Blade(path,Ray(a+PI*.5f),Pick(13,22,29)*.001f,0,.91f*k-.34f,shade,
                    Color.Lerp(light,pollen,.16f+k*k*.56f),.17f,steps,false);
            }
        }
    }
}
