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
        readonly int species, variant, lod;
        readonly float range;
        readonly Color bark, shade, light, pollen;
        readonly List<Vector3> points = new();
        readonly List<Color32> colors = new();
        readonly List<Vector4> uv = new(), joints = new();
        readonly List<int> faces = new();

        public static float Range(int species) => species switch
        {
            0 => 320, 1 => 120, 2 => 60, 3 => 34,
            _ => throw new System.ArgumentOutOfRangeException(nameof(species))
        };

        public static Mesh Build(int world, int species, int variant, int lod)
        {
            var plant = new FloraGeometry(world, species, variant, lod);
            if (species == 0) plant.Tree();
            else if (plant.ochre)
            {
                if (species == 1) plant.ShieldCoral();
                if (species == 2) plant.AmberCushion();
                if (species == 3) plant.SpearReed();
            }
            else
            {
                if (species == 1) plant.Rainfern();
                if (species == 2) plant.LanternMat();
                if (species == 3) plant.RibbonSedge();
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
            this.species = species;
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
            uint h = unchecked((uint)(131 + 271 * variant + 109 * i + species*619 + (ochre ? 359 : 0)) * 0x9e3779b9u);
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
                mesh.SetUVs(1, joints);
                mesh.RecalculateNormals();
                // Include the largest deflection under wind and jet wash.
                var bounds = mesh.bounds;
                bounds.Expand(species == 0 ? 1.8f : species == 1 ? .80f : .52f);
                mesh.bounds = bounds;
            }
            return mesh;
        }

        void Vertex(Vector3 p, Color color, float u, float v, float bend = 0, Vector3 joint = default)
        {
            points.Add(p);
            colors.Add(color);
            uv.Add(new Vector4(u, v, bend, range));
            joints.Add(new Vector4(joint.x,joint.y,joint.z,species));
        }

        void Tri(int a, int b, int c)
        {
            faces.Add(a);
            faces.Add(b);
            faces.Add(c);
        }

        // The two squared weights and the shared phase are read by Flora.shader.
        // A fork inherits its parent's deflection at the attachment point.
        readonly struct Bough
        {
            readonly float phase, parent;
            readonly bool mobile;
            public Bough(float phase, float parent = -1)
            {
                mobile = true;
                this.phase = phase;
                this.parent = parent;
            }
            public Bough Fork(float t) => new(phase,t*t);
            public Vector3 At(float t) => !mobile ? zero : parent < 0 ? new(t*t,0,phase) : new(parent,t*t,phase);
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
        void Stem(Shoot path, float radius, float end, int sides, int steps, bool main = false, Bough branch = default)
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
                    Vertex(path.At(t) + radial * (r * (1 + .052f*rib)), tint, a,t,0,branch.At(t));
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
            Color baseColor, Color tip, float bend, int steps, bool ridge, Vector3 joint = default)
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
                    Vertex(center,tone,0,1,bend,joint);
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
                    Vertex(p,tone,x,t,bend*t*t,joint);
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
            if (ochre) CrownSpire(steps);
            else Tidewillow(steps);
        }

        // The far bough keeps its attachment at the tip, even at grazing angles.
        void Limb(Shoot path, Bough branch, float radius, int sections)
        {
            if (lod != 2)
            {
                Stem(path,radius,radius*.18f,lod == 0 ? 5 : 3,sections,false,branch);
                return;
            }
            var a = path.At(0);
            var side = Cross(path.Axis(0),Abs(path.Axis(0).y)>.7f ? right : up).normalized;
            int j = points.Count;
            Vertex(a-side*radius,bark,0,0,0,branch.At(0));
            Vertex(a+side*radius,bark,1,0,0,branch.At(0));
            Vertex(path.At(1),bark,.5f,1,0,branch.At(1));
            Tri(j,j+1,j+2);
        }

        // Salt wind prunes one side of the crown. Paired secondary branches
        // support curtains of split fronds below each horizontal tier.
        void Tidewillow(int trunkSteps)
        {
            int count = 8 + variant, sections = Pick(6,3,1);
            for (int i = 0; i < count; i++)
            {
                float q = i/(count-1f), k = Sample(i+51);
                float a = i*Turn + .77f*k;
                var direction = (Ray(a) + right*(variant == 1 ? 1.84f : .78f)).normalized;
                float baseHeight = variant == 0 ? .58f : variant == 1 ? .49f : .36f;
                float t = Mathf.Lerp(baseHeight,.995f,Pow(q,.79f));
                float reach = (variant == 1 ? 1.87f : 2.02f) * (.77f+.26f*k) * (1-.45f*q*q*q);
                var branch = new Shoot(Axis.Join(t,trunkSteps), direction*reach + up*(.18f+.66f*k),
                    up*(.27f+.15f*k)+Ray(a-1.2f)*.16f);
                var hinge = new Bough(Sample(91+i));
                float radius = Min(.099f,.035f+(1-t)*.235f);
                Curtain(branch,hinge,a,i,1,sections,radius);
                if (i%3 == 2 || i == count-1) continue;
                float attach = .44f+.24f*k, b = a + (i%2==0 ? 1.22f : -1.37f);
                var fork = new Shoot(branch.Join(attach,sections),Ray(b)*(.88f+.34f*k)+up*(.39f-k),
                    up*.24f-Ray(a)*.073f);
                Curtain(fork,hinge.Fork(attach),b,i+count,.78f,sections,radius*.43f);
            }
        }

        void Curtain(Shoot path, Bough branch, float a, int id, float size, int sections, float radius)
        {
            Limb(path,branch,radius,sections);
            int leaves = Pick(13,6,2);
            for (int i = 0; i < leaves; i++)
            {
                float s = i/(leaves-1f), t = Mathf.Lerp(.24f,1,s);
                float k = Sample(id*27+i);
                if (lod == 2) t = .59f+.4f*s;
                float b = a+(i%2==0 ? 1 : -1)*(1.61f-.67f*s+.42f*k);
                float drop = .27f + .53f*k + (variant == 2 ? .63f : 0);
                var frond = new Shoot(path.Join(t,sections),
                    (Ray(b)*(.74f+.51f*k) + right*.19f - up*drop)*size,
                    (up*(.35f+.21f*s) + Ray(b+.53f)*.19f)*size);
                Blade(frond,Ray(b+PI*.5f),Pick(147,291,580)*.001f*size,-.21f,1.74f*k-.91f,
                    shade,light*(.74f+.44f*k),.17f*size,Pick(7,3,2),lod==0 && i%3!=0,branch.At(t));
            }
            int trails = Pick(5,2,1);
            for (int i = 0; i < trails; i++)
            {
                float k = Sample(519+id*7+i);
                float t = .77f+.21f*i/trails;
                float b = a + i*2.5f/trails - 1.13f;
                float length = (.91f+.86f*k)*(variant==2 ? 1.38f : 1);
                var drape = new Shoot(path.Join(t,sections),
                    (down*length + Ray(b)*.51f)*size,Ray(b+.56f)*(.19f*size));
                Blade(drape,Ray(b+PI*.5f),Pick(46,99,168)*.001f*size,0,1.83f,shade,light,
                    size*.19f,Pick(7,2,1),false,branch.At(t));
            }
        }

        // The inner arms overtop the outer ones. Slender, bare elbows turn
        // up into a vertical spike surrounded by overlapping reservoir scales.
        void CrownSpire(int trunkSteps)
        {
            int arms = 7+variant, sections = Pick(8,3,1);
            for (int i = 0; i < arms; i++)
            {
                float q = i/(arms-1f), k = Sample(i+31);
                float a = Turn*i + .72f*k;
                float reach = (1-q*q*q) * (variant == 1 ? 1.04f : 1.96f) * (.88f+.28f*k);
                float rise = .57f + (1-q)*(1.78f+1.24f*k);
                float t = .29f+.705f*q;
                var arm = new Shoot(Axis.Join(t,trunkSteps),
                    Ray(a)*reach+up*rise,(Ray(a)*.24f*reach-up*(.19f*rise)));
                var hinge = new Bough(Sample(77+i));
                float radius = Min(.119f,.035f+(1-t)*.23f);
                Spire(arm,hinge,a,i,1,sections,radius);
                if (i%3 != 0 || i == arms-1) continue;
                float b = a+1.42f;
                var fork = new Shoot(arm.Join(.51f,sections),Ray(b)*.75f + up*(.88f+.48f*k),
                    Ray(b)*.18f-up*.23f);
                Spire(fork,hinge.Fork(.51f),b,i+arms,.69f,sections,radius*.46f);
            }
        }

        void Spire(Shoot path, Bough branch, float a, int id, float size, int sections, float radius)
        {
            Limb(path,branch,radius,sections);
            int scales = Pick(13,7,id%2==0 ? 3 : 2);
            for (int i = 0; i < scales; i++)
            {
                float q = i/(scales-1f), t = .67f+.33f*q, k = Sample(id*23+i+89);
                float b = a+Turn*i;
                float reach = (1-.72f*q)*(.58f+.33f*k);
                if (lod == 2)
                {
                    t = .82f+.18f*q;
                    reach = .65f-.23f*q;
                }
                var scale = new Shoot(path.Join(t,sections),(Ray(b)*reach + up*(.48f+.71f*q))*size,
                    Ray(b)*(.17f*size));
                var tint = Color.Lerp(light,pollen,.31f*q+.23f*k);
                Blade(scale,Ray(b+PI*.5f),Pick(185,259,422)*.001f*size,.61f,.45f*k-.2f,
                    shade,tint,size*.057f,Pick(7,3,2),lod==0,branch.At(t));
            }
            if (lod == 0)
                Bulb(path.At(1),up*size*1.36f,.105f*size,a,light,pollen,7,5,branch.At(1));
        }

        // Ribs are modelled into the surface, including the silhouette, so
        // they retain their form as the sun moves or a pod swings in the wind.
        void Bulb(Vector3 basePoint, Vector3 delta, float radius, float angle,
            Color bottom, Color top, int sides, int steps, Vector3 joint)
        {
            var axis = delta.normalized;
            var tangent = Cross(axis,Ray(angle)).normalized;
            var side = Cross(axis,tangent);
            int start = points.Count;
            Vertex(basePoint,bottom,0,0,0,joint);
            for (int j = 1; j < steps; j++)
            {
                float t = (float)j/steps;
                float r = radius*Pow(Sin(t*PI),.53f);
                int row = points.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = 2*PI*i/sides+.29f*t;
                    float rib = i%2==0 ? 1 : .84f;
                    var radial = tangent*Cos(a)+side*Sin(a);
                    Color tone = Color.Lerp(bottom,top,t);
                    float sheen = rib*rib;
                    Vertex(basePoint+delta*t+radial*(r*rib),new Color(tone.r*sheen,tone.g*sheen,tone.b*sheen),
                        .33f,t,0,joint);
                    int p = row+i, q = row+(i+1)%sides;
                    if (j == 1) Tri(start,q,p);
                    else
                    {
                        Tri(p-sides,q-sides,p);
                        Tri(p,q-sides,q);
                    }
                }
            }
            int tip = points.Count;
            Vertex(basePoint+delta,top,0,1,0,joint);
            for (int i = 0; i < sides; i++) Tri(tip,tip-sides+i,tip-sides+(i+1)%sides);
        }

        void Rainfern()
        {
            int fronds = 4+variant, steps = Pick(8,2,1);
            for (int i = 0; i < fronds; i++)
            {
                float a = i*Turn, k = Sample(271+i);
                var spine = new Shoot(down*.093f,Ray(a)*(.56f+.27f*k)+up*(.61f+.58f*k),
                    up*(.47f+.09f*k)-Ray(a)*.14f);
                var hinge = new Bough(Sample(283+i));
                if (lod == 2)
                {
                    // At distance, keep the arched outline of the whole frond.
                    var frond = new Shoot(down*.087f,Ray(a)*(.73f+.21f*k)+up*(.43f+.58f*k),
                        up*(.46f+.07f*k)-Ray(a)*.14f);
                    Blade(frond,Ray(a+PI*.5f),.22f,-.2f,.37f,shade,light,.14f,3,false);
                    continue;
                }
                Limb(spine,hinge,.031f,steps);
                int leaflets = lod == 0 ? 12 : 4;
                for (int j = 0; j < leaflets; j++)
                {
                    float s = j/(leaflets-1f), t = .29f+.71f*s;
                    float b = a+(j%2==0 ? 1 : -1)*(1.63f-.69f*s);
                    var leaf = new Shoot(spine.Join(t,steps),
                        Ray(b)*(.28f-.11f*s)+down*(.18f+.16f*k),up*.092f);
                    Blade(leaf,Ray(b+PI*.5f),Pick(44,94,191)*.001f,-.25f,.54f*k,
                        shade,light*(.78f+.31f*s),.076f,Pick(4,2,1),false,hinge.At(t));
                }
            }
        }

        void ShieldCoral()
        {
            int arms = 3+variant, steps = Pick(4,2,1);
            for (int i = 0; i < arms; i++)
            {
                float a = i*Turn;
                float k = Sample(i+7);
                var arm = new Shoot(down*.1f,Ray(a)*(.25f+.33f*k)+up*(.64f+.52f*k),
                    Ray(a)*.105f-up*.17f);
                var hinge = new Bough(Sample(i+4));
                Limb(arm,hinge,.066f,steps);
                int count = Pick(6,4,2);
                for (int j = 0; j < count; j++)
                {
                    float q = j/(count-1f), t = .38f+.62f*q;
                    float b = a + (j%2==0 ? 1 : -1)*1.21f;
                    var scale = new Shoot(arm.Join(t,steps),Ray(b)*(.26f-.14f*q)+up*(.23f+.19f*q),
                        Ray(b)*.037f);
                    Blade(scale,Ray(b+PI*.5f),Pick(146,177,221)*.001f,.42f,.12f,shade,
                        Color.Lerp(light,pollen,q*.46f),.021f,Pick(7,2,2),lod==0,hinge.At(t));
                }
            }
        }

        void LanternMat()
        {
            const int runners = 5;
            for (int i = 0; i < runners; i++)
            {
                float a = i*Turn, k = Sample(i+123);
                var runner = new Shoot(down*.07f,Ray(a)*(.19f+.15f*k)+up*.091f,up*.076f);
                var hinge = new Bough(Sample(i+13));
                if (lod == 2)
                {
                    var mat = new Shoot(down*.012f,Ray(a)*(.24f+.13f*k)+up*.084f,up*.061f);
                    Blade(mat,Ray(a+PI*.5f),.15f,-.16f,.3f,shade,light,.037f,2,false);
                    continue;
                }
                const int steps = 3;
                if (lod == 0) Limb(runner,hinge,.011f,steps);
                else Blade(runner,Ray(a+PI*.5f),.022f,0,0,shade,shade,.03f,steps,false);
                int leaves = lod==0 ? 4 : 2;
                for (int j = 0; j < leaves; j++)
                {
                    float t = (j+1f)/(leaves+1);
                    float b = a + (j%2==0 ? 1 : -1);
                    var leaf = new Shoot(runner.Join(t,steps),Ray(b)*.142f+up*.041f,up*.046f);
                    Blade(leaf,Ray(b+PI*.5f),Pick(56,88,115)*.001f,-.15f,.53f*k,
                        shade,light,.039f,Pick(5,2,2),false,hinge.At(t));
                }
            }
            int spikes = variant==1 ? 1 : 2;
            for (int i = 0; i < spikes; i++)
            {
                float a = Turn*(i+variant);
                var stem = new Shoot(down*.058f,Ray(a)*.189f + up*(.37f-.086f*i),up*.121f-Ray(a)*.035f);
                var hinge = new Bough(Sample(815+i));
                Limb(stem,hinge,.006f,Pick(6,1,1));
                var cap = stem.At(1);
                if (lod == 0) Bulb(cap,down*.091f,.037f,a,light,pollen,9,6,hinge.At(1));
                else Blade(new Shoot(cap,down*.107f,zero),Ray(a),.064f,0,0,light,pollen,0,2,false,hinge.At(1));
            }
        }

        void AmberCushion()
        {
            int count = lod == 0 ? 3+variant : 3;
            for (int i = 0; i < count; i++)
            {
                float a = Turn*i, k = Sample(i+53);
                float height = i==0 ? .42f : .18f+.14f*k;
                var root = down*.062f + Ray(a)*(i==0 ? 0 : .184f);
                var axis = up*height + Ray(a)*(.032f+.058f*k);
                int sides = Pick(i==0 ? 18 : 8,5,4);
                int steps = Pick(i==0 ? 8 : 5,3,2);
                int first = points.Count;
                Bulb(root,axis,i==0 ? .167f : .093f,a,shade,
                    Color.Lerp(light,pollen,.58f*k),sides,steps,zero);
                if (lod != 0) continue;
                for (int row = 2; row < steps; row += 2)
                for (int j = 0; j < sides; j += 2)
                {
                    // Bracts issue from the actual crest of each raised rib.
                    var basePoint = points[first+1+(row-1)*sides+j];
                    var radial = (basePoint-root-axis*(row/(float)steps)).normalized;
                    var spine = new Shoot(basePoint,radial*.023f+up*.044f,up*.01f);
                    Blade(spine,Cross(up,radial).normalized,.009f,0,.17f,light,pollen,.005f,2,false);
                }
            }
        }

        void RibbonSedge()
        {
            int count = Pick(10,7,5);
            for (int i = 0; i < count; i++)
            {
                float k = Sample(i+23), a = i*Turn;
                var root = Ray(a)*(.083f*k) - up*.045f;
                var path = new Shoot(root,Ray(a)*(.08f+.098f*k)+right*.11f+up*(.25f+.12f*k),
                    up*(.063f+.047f*k)-right*.063f);
                Blade(path,Ray(a+PI*.5f),Pick(17,25,39)*.001f,0,1.84f*k-.61f,
                    shade,Color.Lerp(light,pollen,.27f*k),.145f,Pick(6,3,i==0 ? 1 : 2),false);
            }
        }

        void SpearReed()
        {
            int count = Pick(3,3,2);
            for (int i = 0; i < count; i++)
            {
                float a = i*Turn, k = Sample(i+42);
                var stem = new Shoot(Ray(a)*.057f-up*.055f,up*(.24f+.15f*k)+Ray(a)*.06f,zero);
                var hinge = new Bough(Sample(i+86));
                Limb(stem,hinge,.007f,1);
                var seed = new Shoot(stem.At(1),up*.093f+Ray(a)*.014f,zero);
                if (lod == 0)
                    Bulb(seed.At(0),seed.At(1)-seed.At(0),.016f,a,light,pollen,4,3,hinge.At(1));
                else
                    Blade(seed,Ray(a+PI*.5f),.018f,0,.49f,light,pollen,.013f,2,false,hinge.At(1));
                var sheath = new Shoot(stem.At(0),Ray(a)*.137f+up*.23f,Ray(a)*.026f);
                Blade(sheath,Ray(a+PI*.5f),.017f,0,.21f,shade,light,.05f,Pick(3,1,2),false);
            }
        }
    }
}
