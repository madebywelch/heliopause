using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    // All sizes are metres. The three resolutions grow from the same spiral
    // and centreline so reducing detail does not relocate a branch or trunk.
    public sealed partial class FloraGeometry
    {
        const float Turn = 2.3999632f; // golden angle
        const float Wood = -.5f;
        readonly FloraLineage lineage;
        readonly bool ochre;
        readonly int species, variant, lod;
        readonly float range;
        readonly Color bark, shade, light, pollen;
        readonly List<Vector3> points = new();
        readonly List<Color32> colors = new();
        readonly List<Vector4> uv = new(), joints = new(), tissue = new(), crown = new();
        readonly List<int> faces = new();
        int blades;
        string name;
        readonly bool collision;
        float stout, pulp; // Thickest stem and fruit, for FloraBody

        public static float Range(int species) => species switch
        {
            0 => 320, 1 => 120, 2 => 60, 3 => 34,
            _ => throw new System.ArgumentOutOfRangeException(nameof(species))
        };

        public static Mesh Build(int world, int species, int variant, int lod) =>
            Build(FloraLineage.For(world,species,variant),lod);

        public static Mesh Build(FloraLineage lineage, int lod) =>
            Grow(lineage,lod).Finish();

        // Measured on the plant that is drawn, so a new species needs no entry
        // in a table to know what it takes to break it.
        internal static FloraBody Body(FloraLineage lineage)
        {
            var plant = Grow(lineage,1);
            float height = .01f;
            if (lineage.World==2 && lineage.Species==2)
            {
                // The curled lip presents the tallest profile to a tyre.
                for (int i=0; i<plant.points.Count; i++)
                    height = Max(height,plant.points[i].y+plant.tissue[i].y);
            }
            else foreach (var p in plant.points) height = Max(height,p.y);
            // The shader folds by the same softness.
            return new FloraBody(height,plant.stout,plant.pulp,Clamp01(lineage.Species-.74f),lineage.Stiffness);
        }

        // The long part touches no engine object, so a worker can do it.
        internal static FloraGeometry Grow(FloraLineage lineage, int lod)
        {
            var plant = new FloraGeometry(lineage,lod);
            int species = lineage.Species;
            if (species == 0 && lineage.World == 2)
            {
                plant.WickwoodStems();
                plant.WickwoodFronds();
            }
            else if (species == 0) plant.Tree();
            else if (lineage.World == 2)
            {
                if (species == 1) plant.StoveDome();
                if (species == 2) plant.RaintripeLobes();
                if (species == 3) plant.Duskmantle();
            }
            else if (lineage.World == 3)
            {
                if (species == 1) plant.Rimebrush();
                if (species == 2) plant.FrostRosette();
                if (species == 3) plant.QuillMoss();
            }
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
            plant.name = $"Flora {lineage.World}/{species}/{lineage.Variant} LOD{lod}";
            if (species == 0 && lineage.World==2) plant.WickwoodShade();
            else if (species == 0) plant.Canopy(plant.Willow ? plant.Pick(100,145,190)*.01f : 1);
            else if (lineage.World!=2 || species<2) plant.Clump();
            return plant;
        }

        // One shared set of hanging fans on a stem for the last few pixels of a tidewillow.
        // Blade stores the midrib so Thin closes each fan as its coverage dies away.
        internal static Mesh DistantWillow(FloraLineage line)
        {
            var tree = new FloraGeometry(line,2) { name = "Distant willow" };
            // Stouter than a real trunk, which is thinner than a pixel out here.
            var stem = new Shoot(down*.5f,up*7.7f,zero);
            tree.Stem(stem,.38f,.26f,3,2);
            for (int i = 0; i < 8; i++)
            {
                float a = i*Turn, t = i/7f;
                // Open the shoulders beneath the tips of the hanging fans.
                var start = up*(6.2f+1.2f*t)+Ray(a)*(.75f-.47f*t);
                var fan = new Shoot(start,Ray(a)*(1.7f-.65f*t)-up*(3.65f-.97f*t),Ray(a)*.65f+up*.43f);
                // A shedding crown keeps this fan longest.
                if (i == 0)
                {
                    var fork = stem.At(.74f);
                    tree.Stem(new Shoot(fork,start-fork,zero),.24f,.2f,3,1);
                }
                int first = tree.crown.Count;
                tree.Blade(fan,Ray(a+PI*.5f),1.1f,-.1f,.25f,tree.light,tree.shade,.12f,2,false);
                // Pair adjacent fans so either narrowing order keeps equal total width.
                float rank = (i/2+.5f)/8;
                for (int j = first; j < tree.crown.Count; j++)
                    tree.crown[j] = new Vector4(0,0,0,(i&1)==0 ? rank : 1-rank);
            }
            tree.Canopy();
            var mesh = tree.Finish();
            // Allow for the site's diagonal lean in addition to the wind.
            var bounds = mesh.bounds;
            bounds.Expand(1.2f);
            mesh.bounds = bounds;
            return mesh;
        }

        public static Mesh Trunk(int world, int variant) => Trunk(FloraLineage.For(world,0,variant));

        public static Mesh Trunk(FloraLineage lineage) => GrowTrunk(lineage).Finish();

        internal static FloraGeometry GrowTrunk(FloraLineage lineage)
        {
            var stem = new FloraGeometry(lineage,0,collision:true);
            if (lineage.World==2) stem.WickwoodStems();
            else if (lineage.TreeKind!=0) stem.Tree();
            else stem.Core(8, 10);
            stem.name = $"Trunk {lineage.World}/{lineage.Variant}";
            return stem;
        }

        FloraGeometry(FloraLineage lineage, int lod, bool collision = false, bool litter = false)
        {
            if (!(lineage.Stiffness > 0)) throw new System.ArgumentException("Uninitialized plant",nameof(lineage));
            this.lineage = lineage;
            this.collision = collision;
            ochre = OceanWorld.Biome(lineage.World) == 1;
            species = lineage.Species;
            variant = lineage.Variant;
            this.lod = lod;
            range = Range(species);
            // A cold approach builds several populations together. Reserve the
            // measured peak vertex count per resolution before emitting rings.
            int stems=species==0 && lineage.World==2 ? WickCount(variant) : 0;
            int capacity = stems>0 ? 2+stems*(collision ? 42 : Pick(4551,423,250)) : collision ? 88 : species switch
            {
                0 => Pick(16384,2560,768),
                1 => lineage.World==2?Pick(64016,336,80):Pick(2832,336,80),
                2 => Pick(1248,148,48),
                _ => Pick(480,168,64)
            };
            // Dry litter uses the tree's lineage. A handful has at most 157
            // vertices and the broken limb has the most indices (618).
            if (litter) capacity = 160;
            points.Capacity = capacity;
            faces.Capacity = litter ? 640 : stems>0 ? 3*stems*(collision ? 84 : Pick(4214,482,240)) :
                capacity*(collision ? 6 : lod==2 || lod==1 && (species==0 || species==3) ? 3 : 5);
            colors.Capacity = uv.Capacity = joints.Capacity = tissue.Capacity = crown.Capacity = capacity;
            bark = Willow ? new Color32(153,133,107,0) :
                ochre ? new Color32(98,68,56,0) : new Color32(79,74,66,0);
            pollen = ochre ? new Color32(164,136,84,255) : new Color32(196,92,44,255);
            if (lineage.World == 2)
            {
                bark = new Color32(90,75,60,0);
                shade = new Color32(17,49,46,255);
                pollen = new Color32(204,98,56,255);
                light = variant switch {
                    0 => new Color32(85,130,89,255),
                    1 => new Color32(117,128,64,255),
                    _ => new Color32(62,108,80,255)
                };
            }
            else if (lineage.World == 3)
            {
                bark = new Color32(68,54,67,0);
                shade = new Color32(26,36,54,255);
                pollen = new Color32(176,92,66,255);
                light = variant switch {
                    0 => new Color32(84,116,119,255),
                    1 => new Color32(110,97,125,255),
                    _ => new Color32(121,143,156,255)
                };
            }
            else if (ochre)
            {
                shade = new Color32(52,22,32,255);
                light = variant switch
                {
                    0 => new Color32(132,68,42,255),
                    1 => new Color32(122,54,58,255),
                    _ => new Color32(150,106,58,255)
                };
            }
            else
            {
                shade = new Color32(30,46,27,255);
                light = variant switch
                {
                    0 => new Color32(84,118,66,255),
                    1 => new Color32(104,126,71,255),
                    _ => new Color32(70,104,72,255)
                };
            }
            // Open meadow is yellower than the canopy that shades it.
            if (species == 3) light = Color.Lerp(light,ochre ? new Color32(146,104,46,255) :
                lineage.World == 3 ? new Color32(104,112,82,255) : new Color32(102,122,54,255),.6f);
            light = Pigment(light);
            shade = Pigment(shade);
        }

        Color Pigment(Color pigment)
        {
            Color.RGBToHSV(pigment,out float h,out float s,out float v);
            return Color.HSVToRGB(Repeat(h+lineage.Hue,1),s,v);
        }

        static Vector3 Ray(float angle) => new(Cos(angle),0,Sin(angle));
        bool Willow => species == 0 && lineage.World == 0;
        int Pick(int near, int mid, int far) => lod == 0 ? near : lod == 1 ? mid : far;

        // Keep the same node identities at all distances. Siblings share their
        // branching pattern while local growth can shift individual buds.
        static float Sample(uint seed, int bud)
        {
            uint h = unchecked(seed + (uint)bud * 0x9e3779b9u);
            h = unchecked((h ^ (h >> 16)) * 0x7feb352du);
            return (h ^ (h >> 15)) * (1f / 4294967296f);
        }

        float Sample(int bud) => .61f*Sample(lineage.VarietySeed,bud)
            + .12f*Sample(lineage.ParentSeed,bud) + .27f*Sample(lineage.Seed,bud);

        float Whorl(int node) => node*(Turn+.125f*(lineage.Curl-1)) + .57f*(Sample(node+1301)-.5f);

        internal Mesh Finish()
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(points);
            mesh.SetTriangles(faces, 0);
            if (!collision)
            {
                mesh.SetColors(colors);
                mesh.SetUVs(0, uv);
                mesh.SetUVs(1, joints);
                mesh.SetUVs(2, tissue);
                mesh.SetUVs(3, crown);
                mesh.RecalculateNormals();
                // Include the largest deflection under wind and jet wash.
                var bounds = mesh.bounds;
                bounds.Expand(species == 0 ? 1.8f : species == 1 ? .80f : .52f);
                mesh.bounds = bounds;
            }
            return mesh;
        }

        // Low plants darken towards the soil and towards their own middle.
        void Clump()
        {
            float height = 0, girth = 0;
            foreach (var p in points)
            {
                height = Max(height,p.y);
                girth = Max(girth,p.x*p.x+p.z*p.z);
            }
            girth = Sqrt(girth);
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                var radial = new Vector3(p.x,0,p.z)/girth;
                float shelter = .88f*Exp(-(species==3?4.2f:2.6f)*Max(0,p.y)/height)*(1-.4f*radial.magnitude);
                Shelter(i,shelter,up+radial*(species==3?.45f:.9f));
            }
        }

        // A short clump has no overhead crown. Its overlapping skirts
        // darken down and in towards a shared foot. Sample the same skirt
        // at each resolution, independent of the number of tiny leaflets.
        void WickwoodShade()
        {
            float density=.53f+.055f*variant;
            for(int i=0;i<points.Count;i++)
            {
                var p=points[i];
                float below=Clamp01((3.04f-p.y)*.51f);
                float within=Clamp01(1-.59f*(p.x*p.x+p.z*p.z));
                var leaf=crown[i];
                leaf.x=density*below*within;
                crown[i]=leaf;
            }
        }

        // Trace skylight through the leaf area of a crown. Each resolution is
        // measured from its own blades. A coarse crown has less leaf area, and
        // its weight makes up for that, or the tree turns paler with distance.
        void Canopy(float weight = 1)
        {
            const int N = 10, Rays = 7, Reach = 8;
            var box = new Bounds();
            var centre = zero;
            float total = 0;
            for (int i = 0; i < faces.Count; i += 3)
            {
                Vector3 a = points[faces[i]], b = points[faces[i+1]], c = points[faces[i+2]], m = (a+b+c)/3;
                // The epiphytes on the roots are not part of the crown.
                if (colors[faces[i]].a == 0 || m.y < 2) continue;
                float area = Cross(b-a,c-a).magnitude;
                if (total == 0) box = new Bounds(m,zero);
                box.Encapsulate(m);
                centre += m*area;
                total += area;
            }
            centre /= total;
            box.Expand(.3f);
            Vector3 cell = box.size/N;
            var density = new float[N*N*N];
            int Cell(Vector3 p)
            {
                var q = p-box.min;
                int x = FloorToInt(q.x/cell.x), y = FloorToInt(q.y/cell.y), z = FloorToInt(q.z/cell.z);
                return (uint)x < N && (uint)y < N && (uint)z < N ? x+N*(y+N*z) : -1;
            }
            for (int i = 0; i < faces.Count; i += 3)
            {
                if (colors[faces[i]].a == 0) continue;
                Vector3 a = points[faces[i]], b = points[faces[i+1]], c = points[faces[i+2]];
                int at = Cell((a+b+c)/3);
                if (at >= 0) density[at] += weight*.5f*Cross(b-a,c-a).magnitude/(cell.x*cell.y*cell.z);
            }
            var open = new float[density.Length];
            for (int k = 0; k < Rays; k++)
            {
                // March in cells, one layer of the grid at a time or finer.
                var ray = (k == 0 ? up : up*.62f+Ray(k*(2*PI/(Rays-1)))*.78f)*cell.y;
                float dx = ray.x/cell.x, dy = ray.y/cell.y, dz = ray.z/cell.z;
                for (int i = 0; i < open.Length; i++)
                {
                    float x = i%N+.5f, y = i/N%N+.5f, z = i/(N*N)+.5f, thickness = 0;
                    for (int j = 0; j < Reach; j++)
                    {
                        x += dx; y += dy; z += dz;
                        if (x < 0 || x >= N || y >= N || z < 0 || z >= N) break;
                        thickness += density[(int)x+N*((int)y+N*(int)z)];
                    }
                    open[i] += Exp(-.72f*cell.y*thickness)/Rays;
                }
            }
            var radius = box.extents;
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                var q = p-box.min;
                float x = Clamp(q.x/cell.x-.5f,0,N-1.001f), y = Clamp(q.y/cell.y-.5f,0,N-1.001f), z = Clamp(q.z/cell.z-.5f,0,N-1.001f);
                int at = (int)x+N*((int)y+N*(int)z);
                float u = x-(int)x, v = y-(int)y, w = z-(int)z;
                float Row(int j) => Lerp(open[j],open[j+1],u);
                float light = Lerp(Lerp(Row(at),Row(at+N),v),Lerp(Row(at+N*N),Row(at+N*N+N),v),w);
                // Bare trunk below the crown opens to the horizon again.
                light = Lerp(light,1,.75f*Clamp01((box.min.y-p.y)/2));
                var outward = p-centre;
                Shelter(i,1-light,new Vector3(outward.x/(radius.x*radius.x),outward.y/(radius.y*radius.y),outward.z/(radius.z*radius.z)));
            }
        }

        void Shelter(int i, float amount, Vector3 outward)
        {
            outward.y = Max(.05f,outward.y);
            outward = outward.normalized;
            crown[i] = new Vector4(amount,outward.x,outward.z,crown[i].w);
        }

        // The whole part of blade counts leaflet pairs. One is a plain blade of
        // grass and zero a serrated leaf. The fraction names the blade itself.
        // Wood is negative, and fruit zero.
        void Vertex(Vector3 p, Color color, float u, float v, float bend = 0, Vector3 joint = default,
            Vector3 margin = default, float lever = 0, float blade = 0)
        {
            points.Add(p);
            colors.Add(color);
            uv.Add(new Vector4(u, v, bend, range));
            joints.Add(new Vector4(joint.x,joint.y,joint.z,species));
            tissue.Add(new Vector4(margin.x,margin.y,margin.z,lever));
            crown.Add(new Vector4(0,0,0,blade));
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
            public float Length => delta.magnitude;
            public Vector3 At(float t) => root + delta * t + bow * (4*t*(1-t));
            public Vector3 Axis(float t) => (delta + bow * (4-8*t)).normalized;

            // Attach to the actual polygonal stem, including at coarse LODs.
            public Vector3 Join(float t, int steps)
            {
                float j = Floor(t * steps);
                return Vector3.Lerp(At(j/steps), At((j+1)/steps), t*steps-j);
            }
        }

        // A shared skeleton keeps the two populations on the same collider.
        Shoot Axis => lineage.World switch
        {
            2 => new Shoot(down*.5f,up*(6.78f+.35f*variant)+right*(.88f-.46f*variant),Ray(variant)*.69f),
            3 => new Shoot(down*.5f,up*(8.18f-.36f*variant),Ray(variant)*.27f),
            _ => new Shoot(down*.5f,up*(ochre?7.69f:7.97f+variant*.21f)
                 +right*(variant*.81f-.87f),Ray(variant+.4f)*(ochre?.68f:.56f))
        };

        // Some willows stay slender, others carry a stout bole. The foot and
        // the tip keep their width, so the roots and the leader still fit.
        float Girth => (2*variant+lineage.Population) switch
        {
            0 => .20f, 1 => -.12f, 2 => .10f, 3 => .24f, 4 => -.08f, _ => .15f
        };

        void Core(int sides, int steps) => Stem(Axis, .235f, .048f, sides, steps, true);

        // Sweep a closed taper with shared rings. The same profile, including
        // root flare, drives the solid collider and visible bark.
        void Stem(Shoot path, float radius, float end, int sides, int steps, bool main = false, Bough branch = default,
            Vector3? joint = null)
        {
            int start = points.Count;
            stout = Max(stout,radius);
            Vector3 u = Abs(path.Axis(0).y) > .8f ? right : up;
            for (int j = 0; j <= steps; j++)
            {
                float t = (float)j / steps;
                Vector3 axis = path.Axis(t), v = Cross(axis,u).normalized;
                u = Cross(v,axis);
                float r = Mathf.Lerp(radius,end,t*t*.64f+t*.36f);
                if (main) r *= 1 + .62f * Pow(1-t,18) + (ochre ? .14f * Sin(2*PI*t) : lineage.World==0 ? Girth * Sin(PI*t) : 0);
                int row = points.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * (2*PI/sides);
                    float rib = Sin(5*a + 4*t);
                    Vector3 radial = u * Cos(a) + v * Sin(a);
                    Color tint = bark * (.77f + .24f*t + .09f*rib);
                    radial *= r * (1 + .052f*rib);
                    Vertex(path.At(t) + radial, tint, a,t,0,joint ?? branch.At(t),radial,blade:Wood);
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
            Color baseColor, Color tip, float bend, int steps, bool ridge, Vector3 joint = default,
            bool veins = false, Vector3 attachment = default, int pairs = 0, int? bud = null, float amber = 0)
        {
            float blade = pairs+.06f+.88f*Repeat(.618034f*(bud ?? blades++),1);
            width *= lineage.Width;
            bend /= lineage.Stiffness;
            twist *= lineage.Curl;
            roll *= lineage.Curl;
            int columns = veins ? 5 : ridge ? 3 : 2;
            // Cupped shields carry their widest cross-section towards the tip,
            // while creeping runners spread a broad, nearly heart-shaped base.
            float peak = species == 3 ? .81f : ochre ? (species == 1 ? 1.56f : 1.33f)
                : species == 2 ? .69f : .85f+.12f*twist;
            if (lineage.World == 3 && species == 0) peak=.62f;
            float taper = species == 3 ? .39f : species == 1 && ochre ? .42f : .63f;
            // The midrib stays put as the blade unfurls. Water beads and
            // their blade tip use the same lever arm in every render pass.
            float lever = Min(.92f,(path.At(1)-path.At(0)).magnitude);
            for (int j = 0; j <= steps; j++)
            {
                float t = (float)j / steps;
                int row = points.Count;
                Color tone = Color.Lerp(baseColor,tip,.28f * t + .72f * Sqrt(t));
                if (amber > 0)
                    tone = Color.Lerp(tone,new Color32(194,138,44,255),amber*InverseLerp(.46f,1,t));
                tone.a = 1;
                Vector3 center = path.At(t);
                if (j == steps)
                {
                    Vertex(center,tone,0,1,bend,joint,attachment,lever,blade);
                    for (int i = row-columns; i < row-1; i++) Tri(i,i+1,row);
                    // Sparse near tips carry a drop. Coincident corners follow
                    // the blade and stay collapsed in depth and shadow passes.
                    if (lod == 0 && width > .028f && Sample(lineage.Seed,row) < .12f)
                    {
                        int first = points.Count;
                        for (int c = 0; c < 4; c++)
                            Vertex(center,tone,(c&1)*2-1,(c&2)-4,bend,joint,attachment,lever,blade);
                        Tri(first,first+1,first+2);
                        Tri(first+2,first+1,first+3);
                    }
                    break;
                }
                Vector3 axis = path.Axis(t), normal = Cross(side,axis).normalized;
                Vector3 span = Cross(axis,normal);
                float phi = twist*t;
                side = span;
                span = side * Cos(phi) + normal * Sin(phi);
                normal = Cross(span,axis);
                float profile = Sin(PI*Pow(t,peak));
                float w = steps == 1 ? width : width*(.043f+.957f*Pow(Max(0,profile),taper));
                float arch = 4*t*(1-t);
                for (int i = 0; i < columns; i++)
                {
                    float x = i * 2f/(columns-1) - 1;
                    float edge = Sin(19*t+8*twist+2*x);
                    float fold = roll*x*x + .058f*edge*x*x;
                    Vector3 spine = center;
                    Color pigment = tone;
                    if (veins)
                    {
                        // Sweep paired ridges from each side of the midrib. Their
                        // tips converge with the rolled edge and share its skin.
                        float rib = (j%2==0 ? 1 : 0)*arch*(1-x*x);
                        spine = path.At(t+.089f*Abs(x)*arch);
                        fold += .064f*rib + (x==0 ? .074f*arch : 0);
                        float highlight = .092f*rib + (x==0 ? .125f*arch : 0);
                        pigment = Color.Lerp(tone,pollen,highlight);
                    }
                    Vector3 p = spine + (span*x*(1+.046f*edge) + normal*fold) * w;
                    Vertex(p,pigment,x,t,bend*t*t,joint,attachment+(p-spine),lever*t*t,blade);
                    if (i == 0 || j == 0) continue;
                    int q = row+i;
                    Tri(q-columns-1,q-columns,q-1);
                    Tri(q-1,q-columns,q);
                }
            }
        }

        void Tree(WillowPart part = WillowPart.Whole)
        {
            if (Willow) lineage.Tree.Grow(this,part);
            else TidewillowTree(part);
        }

        void TidewillowTree(WillowPart part)
        {
            int steps = Pick(21,8,3);
            bool willow = !ochre && lineage.World != 3 && (lod < 2 || part != WillowPart.Whole);
            if (willow)
            {
                WillowBole(Pick(20,7,7),Max(8,steps),part);
                if (part != WillowPart.Log) WillowRoots();
            }
            else Core(Pick(20,7,4),steps);
            if (lod == 0 && part != WillowPart.Log)
            {
                for (int i = 0; i < 6; i++)
                {
                    float a = i*Turn;
                    float t = .16f + .095f*Sample(i+24);
                    var buttress = new Shoot(Axis.Join(t,steps),Ray(a)*(.48f+.35f*Sample(i))
                        -up*(t*8.65f),-Ray(a)*.14f);
                    if (!willow) Stem(buttress,.146f,.052f,7,6);
                    // Small epiphytes occupy the sheltered flutes above the roots.
                    if (i == variant || i == variant+2)
                    {
                        var root = willow ? Crest(i,i==variant ? .22f : .12f)
                            : buttress.Join(i==variant ? .54f : .27f,6) + Ray(a)*.091f;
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
            if (part == WillowPart.Stump) return;
            if (lineage.World==3) CairnPine(steps);
            else if (ochre) CrownSpire(steps);
            else Tidewillow(steps);
        }

        // The far bough keeps its attachment at the tip, even at grazing angles.
        void Limb(Shoot path, Bough branch, float radius, int sections)
        {
            if (lod != 2)
            {
                int sides = lod == 0 ? species switch { 0 => 8, 1 => 7, 2 => 5, _ => 6 } : 3;
                Stem(path,radius,radius*.18f,sides,sections,false,branch);
                return;
            }
            var side = Cross(path.Axis(0),Abs(path.Axis(0).y)>.7f ? right : up).normalized;
            float taper = 1;
            // A level ribbon vanishes edge-on from the ground and its leaves hang
            // in the sky. Stand it up, tilted enough to show from above as well.
            if (Willow)
            {
                side = (Cross(side,path.Axis(0)).normalized+.5f*side).normalized;
                taper = .75f;
            }
            for (int i = 0; i < sections; i++)
            {
                float t = (float)i/sections;
                var edge = side*(radius*(1-taper*t));
                int j = points.Count;
                Vertex(path.At(t)-edge,bark,0,t,0,branch.At(t),-edge,blade:Wood);
                Vertex(path.At(t)+edge,bark,1,t,0,branch.At(t),edge,blade:Wood);
                if (i > 0) Tri(j,j-1,j+1);
                Tri(j,j+1,j+2);
            }
            Vertex(path.At(1),bark,.5f,1,0,branch.At(1),blade:Wood);
        }

        // Narrow skirts shed frost. The outermost needles tilt down and
        // leave the horizontal wood exposed near the trunk.
        void CairnPine(int trunkSteps)
        {
            int arms=variant==1?18:22, sections=Pick(7,3,1);
            for(int i=0;i<arms;i++)
            {
                float q=i/(arms-1f), a=Whorl(i), k=Sample(i+13);
                float t=.26f+.735f*q;
                float reach=(2.16f-1.76f*q)*lineage.Spread*(.74f+.55f*k);
                var arm=new Shoot(Axis.Join(t,trunkSteps),Ray(a)*reach+up*(.62f*q+.5f*k-.53f),
                    Ray(a)*.13f+down*(.11f+.16f*k));
                var hinge=new Bough(k);
                Limb(arm,hinge,.089f-.061f*q,sections);
                int sprays=Pick(18,6,3);
                for(int j=0;j<sprays;j++)
                {
                    float f=j/(sprays-1f), u=.14f+.86f*f;
                    float age=Sample(1024+43*i+j);
                    float b=a+(j%2==0?-1:1)*(1.67f-.86f*f-.49f*age);
                    float length=(1.09f-.38f*q)*(.68f+.61f*age)*lineage.Length;
                    var needle=new Shoot(arm.Join(u,sections),(Ray(b)*(.97f-.37f*f)
                        +up*(q*.69f-.79f+.28f*(k-age)))*length,up*(.053f+.115f*k));
                    Blade(needle,Ray(b+PI*.5f),.001f*Pick(116,205,309),.57f,.76f*(k-age),shade,
                        Color.Lerp(shade,light,.62f+.38f*age),.041f,Pick(6,2,1),lod==0,hinge.At(u),pairs:Pick(24,13,7));
                }
            }
        }

        // Where each limb leaves the trunk, to which side, and how far it reaches,
        // from the lowest up, one row per variety and population. Even steps in an
        // even whorl made every willow the same stack of arches. Neighbours often
        // share a row, so its sides differ and the yaw of a tree changes its outline.
        // FloraField.CrownLight counts on a reach below 1.25.
        static readonly (float height, float side, float reach)[][] WillowLimbs =
        {
            // Low arms on one side, high ones on the other, a small cap.
            new[] { (.53f,5.2f,1.2f),(.57f,1.5f,.55f),(.61f,4.4f,.85f),(.72f,2.4f,1.2f),(.77f,3.2f,.65f),
                (.87f,.3f,1.05f),(.92f,4.6f,.5f),(.995f,1.9f,.38f) },
            // A lopsided umbrella over a nearly bare trunk.
            new[] { (.5f,2.6f,.5f),(.66f,.4f,.42f),(.78f,4.6f,.7f),(.82f,3.3f,1.2f),(.85f,2.2f,.95f),
                (.88f,5.4f,1.05f),(.92f,3.9f,.8f),(.96f,1f,.6f),(.995f,0,.45f) },
            // Three separate flags.
            new[] { (.44f,.9f,1.2f),(.47f,4f,.8f),(.64f,5.6f,.55f),(.67f,5f,1.15f),(.7f,1.6f,.7f),
                (.85f,.6f,.9f),(.88f,3.4f,.5f),(.94f,5.2f,.6f),(.995f,2.2f,.35f) },
            // A narrow column with two long arms in its upper half.
            new[] { (.5f,1.9f,.55f),(.55f,4.4f,.7f),(.59f,3f,.5f),(.62f,.5f,.6f),(.74f,5.3f,1.2f),
                (.8f,2.2f,.45f),(.83f,1.2f,1.1f),(.91f,4f,.4f),(.95f,0,.5f),(.995f,2.8f,.35f) },
            // A skirt on one side, the middle crown on the other.
            new[] { (.36f,2.6f,1.2f),(.41f,3.5f,.8f),(.47f,1.7f,.95f),(.6f,5.6f,1.1f),(.65f,.2f,.65f),
                (.7f,4.8f,.9f),(.78f,2.4f,.5f),(.88f,3.3f,.95f),(.93f,.9f,.45f),(.995f,5.4f,.4f) },
            // A heavy head on a trunk with few low limbs.
            new[] { (.34f,3.6f,.6f),(.48f,.6f,1.2f),(.52f,4.4f,.5f),(.7f,2.2f,.65f),(.74f,3f,1.1f),
                (.77f,1.5f,.85f),(.8f,3.8f,1.2f),(.84f,5.2f,.7f),(.88f,2.5f,1f),(.93f,.3f,.55f),(.995f,4.6f,.45f) }
        };

        // How a bough carries its leaves: where its three clusters and its drapes sit
        // and how close they gather, how far the fronds of either side turn from the
        // bough, and their spread, drop and arch. One even fan at every tip made each
        // bough the same umbrella. All detail levels read the same row.
        readonly struct Habit
        {
            public readonly Vector3 clusters;
            public readonly float drapes, gather, near, far, spread, drop, arch;
            public Habit(Vector3 clusters, float drapes, float gather, float near, float far,
                float spread, float drop, float arch)
            {
                this.clusters = clusters;
                this.drapes = drapes;
                this.gather = gather;
                this.near = near;
                this.far = far;
                this.spread = spread;
                this.drop = drop;
                this.arch = arch;
            }
        }

        const int Flag = 1;
        static readonly Habit[] WillowHabits =
        {
            // An open fan to both sides.
            new(new(.37f,.64f,.92f),.855f,1,1,-1,1,1,1),
            // A flag: everything trails to one side, the other lies bare.
            new(new(.44f,.70f,.93f),.68f,1.1f,1.05f,.25f,1.05f,1.1f,.75f),
            // A row of strands hanging from the whole length of the bough.
            new(new(.30f,.56f,.86f),.60f,1.5f,.8f,-.8f,.5f,1.4f,.35f),
            // Tight tufts with bare wood between them.
            new(new(.27f,.66f,.97f),.95f,.35f,1.25f,-.7f,.72f,.75f,1.15f)
        };

        // Exposed ridges carry a flag of growth to leeward. Sheltered trees
        // spread sideways beneath the rising leader, opening windows between forks.
        void Tidewillow(int trunkSteps)
        {
            var limbs = WillowLimbs[2*variant+lineage.Population];
            int count = limbs.Length, sections = Pick(8,3,2);
            for (int i = 0; i < count; i++)
            {
                float q = i/(count-1f), k = Sample(i+51);
                float a = limbs[i].side + .5f*(k-.5f);
                var direction = (Ray(a) + right*(variant == 1 ? 1.84f : .32f)).normalized;
                float heading = Atan2(direction.z,direction.x);
                float t = limbs[i].height;
                float reach = (variant == 1 ? 2.28f : 2.85f)*lineage.Spread*limbs[i].reach*(.90f+.14f*k);
                // The youngest boughs fork close to the leader. Keep the broad
                // shoulders below them, but taper the last third of the crown.
                float taper = InverseLerp(.68f,1,t);
                reach *= 1-.32f*taper;
                float lift = (.81f*k+.78f*q-.36f)*lineage.Stiffness;
                var branch = new Shoot(Axis.Join(t,trunkSteps),direction*reach+up*lift,
                    up*(.25f+.18f*k)+Ray(a-1.2f)*.26f);
                var hinge = new Bough(Sample(91+i));
                float radius = Min(.099f,.035f+(1-t)*.235f);
                // The low boughs of LowerForks come first, so count on from them.
                var leafy = Leafy(i+2);
                // A lopsided leader, so that yaw turns the top of the tree as well.
                // Lower boughs predate the leader. Use their place on the
                // trunk as age so the same buds turn gold at every detail.
                float age = InverseLerp(.70f,.38f,t);
                Curtain(branch,hinge,heading,i,1,sections,radius,leafy,age,i == count-1 ? Flag : (i+variant)%4);
                if (i%3 == 2 || i == count-1) continue;
                float attach = .35f+.24f*k-.19f*taper, b = heading + (i%2==0 ? 1.22f : -1.37f)*lineage.Curl;
                var fork = new Shoot(branch.Join(attach,sections),Ray(b)*(.66f*reach)+up*(.37f-.97f*k),
                    up*.24f-direction*.12f);
                Curtain(fork,hinge.Fork(attach),b,i+count,.78f,sections,radius*.43f,leafy,age,(i+variant+2)%4);
            }
            LowerForks(trunkSteps,sections);
        }

        // What grows between the roots and the crown tells neighbours apart:
        // a second leader, a bough sweeping out low, or the stubs of dead ones.
        // All of it leans to one side, so the yaw of a tree changes its outline.
        void LowerForks(int trunkSteps, int sections)
        {
            switch (2*variant+lineage.Population)
            {
                case 0:
                    Low(0,.23f,.4f,1.35f,2.7f,.80f);
                    Low(1,.45f,2.7f,1.9f,.35f,.72f);
                    Stub(2,.33f,4.3f,.74f);
                    break;
                case 1:
                    Low(0,.34f,3.6f,2.35f,.45f,.84f);
                    Stub(1,.24f,1.1f,.56f);
                    Stub(2,.42f,5.5f,.88f);
                    Stub(3,.49f,1.9f,.67f);
                    break;
                case 2: // The wind strips the exposed side.
                    Low(0,.28f,.35f,2.2f,.5f,.70f);
                    Stub(1,.32f,2.8f,.62f);
                    Stub(2,.41f,3.7f,.80f);
                    break;
                case 3:
                    Low(0,.20f,-.7f,1.15f,2.5f,.72f);
                    Stub(1,.36f,2.4f,.72f);
                    break;
                case 4:
                    Low(0,.24f,5.1f,1.7f,1.2f,.66f);
                    Stub(1,.29f,2.2f,.58f);
                    break;
                default:
                    Low(0,.27f,1.6f,1.3f,2.3f,.76f);
                    Stub(1,.20f,3.9f,.48f);
                    Stub(2,.31f,5.4f,.83f);
                    break;
            }

            void Low(int i, float t, float a, float reach, float rise, float size)
            {
                float k = Sample(i+607);
                a += .5f*(k-.5f);
                // A leader leaves outwards and then turns up, a bough arches over.
                var bow = Ray(a)*(.16f*rise)+up*(.42f-.19f*rise);
                var bough = new Shoot(Axis.Join(t,trunkSteps),Ray(a)*(reach*lineage.Spread)+up*rise,bow);
                Curtain(bough,new Bough(Sample(i+631)),a,i+26,size,sections,.072f+.016f*rise,Leafy(i),1,i == 0 ? 3 : Flag,low:true);
            }

            void Stub(int i, float t, float a, float reach)
            {
                float k = Sample(i+653), turn = i%2==0 ? 1 : -1;
                a += .6f*(k-.5f);
                reach *= .88f+.4f*Sample(i+677);
                var along = Ray(a)*reach;
                var across = Ray(a+PI*.5f)*(turn*reach);
                var root = Axis.Join(t,trunkSteps);
                var tip = root+along+up*((.45f*k-.08f)*reach);
                var hinge = new Bough(k);
                float radius = .036f+.016f*k;
                if (lod == 2)
                {
                    Limb(new Shoot(root,tip-root,zero),hinge,radius,1);
                    return;
                }
                // It sags towards the twig and turns away from it at the elbow,
                // which stands clear of the bark on the stoutest trunk.
                var elbow = root+along*Elbow+across*.16f-up*(.10f*reach);
                var wrist = Vector3.Lerp(elbow,tip,.5f)-across*.07f+up*(.06f*reach);
                Snag(root,elbow,wrist,tip,radius,hinge,2*PI*Sample(i+691));
                // Narrower than a pixel before the coarse shape takes over.
                float b = a+(turn > 0 ? .9f : -.8f);
                var twig = new Shoot(elbow,Ray(b)*(.42f*reach)+up*(.16f*k-.09f),across*.05f-up*(.06f*reach));
                Limb(twig,hinge.Fork(Elbow),.017f,Pick(3,1,1));
            }
        }

        const float Elbow = .58f;

        // A dead limb, crooked at the elbow and snapped off at a slant. Both
        // resolutions put a ring on the elbow, so the outline and the joint of
        // the twig stay in place. It takes no more triangles than a Limb.
        void Snag(Vector3 root, Vector3 elbow, Vector3 wrist, Vector3 tip, float radius, Bough branch, float slant)
        {
            int sides = Pick(8,3,3), steps = Pick(5,2,2);
            (Vector3 at, float t) Ring(int j) => lod == 0
                ? j switch { 0 => (root,0), 1 => (Vector3.Lerp(root,elbow,.55f),.55f*Elbow), 2 => (elbow,Elbow),
                    3 => (wrist,.79f), 4 => (Vector3.Lerp(wrist,tip,.5f),.9f), _ => (tip,1) }
                : j switch { 0 => (root,0), 1 => (elbow,Elbow), _ => (tip,1) };
            Vector3 u = up;
            for (int j = 0; j <= steps; j++)
            {
                var (at,t) = Ring(j);
                var axis = zero;
                if (j > 0) axis += (at-Ring(j-1).at).normalized;
                if (j < steps) axis += (Ring(j+1).at-at).normalized;
                axis = axis.normalized;
                Vector3 v = Cross(axis,u).normalized;
                u = Cross(v,axis);
                float r = radius*(1-.56f*t)*(t == Elbow ? 1.18f : 1);
                int row = points.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = i*(2*PI/sides), rib = Sin(5*a+4*t);
                    var wall = (u*Cos(a)+v*Sin(a))*(r*(1+.052f*rib));
                    // One side tore out in long splinters, the other broke short.
                    if (j == steps) wall += axis*(r*(1.5f*Cos(a-slant)+(lod == 0 && i%2 == 0 ? 1.1f : 0)));
                    Vertex(at+wall,bark*(.77f+.24f*t+.09f*rib),a,t,0,branch.At(t),wall,blade:Wood);
                    if (j == 0) continue;
                    int p = row+i, q = row+(i+1)%sides;
                    Tri(p-sides,q-sides,p);
                    Tri(p,q-sides,q);
                }
            }
            // The break keeps its own corners, so its pale wood has a hard edge.
            int rim = points.Count-sides;
            for (int i = 0; i < sides; i++)
                Vertex(points[rim+i],bark*1.5f,i*(2*PI/sides),1,0,branch.At(1),points[rim+i]-tip,blade:Wood);
            for (int i = 1; i < sides-1; i++) Tri(rim+sides,rim+sides+i,rim+sides+i+1);
        }

        // Shaded limbs die back one by one. Every other lower bough has lost most
        // leaves of its tip, of its elbow or of both, the ones between hang full.
        // The cuts fall between the clusters of buds that all detail levels share,
        // counted before a habit moves them, so an opening stays where it is when
        // the resolution changes.
        (float from, float to) Leafy(int bough)
        {
            int order = bough+variant+lineage.Population;
            if (bough > 6 || order%2 != 0) return (0,1);
            return (order/2%3) switch { 0 => (0,.75f), 1 => (.8f,1), _ => (.5f,.75f) };
        }

        void Curtain(Shoot path, Bough branch, float a, int id, float size, int sections, float radius,
            (float from, float to) leafy, float age, int habit, bool low = false)
        {
            var form = WillowHabits[habit];
            float hand = (id&1) == 0 ? 1 : -1;
            Limb(path,branch,radius,sections);
            // Even where shade thins the curtain, short woody shoots remain.
            // Alternate sides and follow the parent's wind weights, including
            // on secondary forks where both wind channels are already in use.
            if (lod != 2 && (low || leafy != (0f,1f)))
            {
                float length = (path.At(.5f)-path.At(0)).magnitude + (path.At(1)-path.At(.5f)).magnitude;
                int count = CeilToInt(length/.36f);
                for (int j = 0; j < count; j++)
                {
                    float k = Sample(7101+id*16+j);
                    float t = (j+.53f+.23f*k)/count;
                    float b = a+hand*(j%2 == 0 ? 1 : -1)*(.64f+.66f*k);
                    var twig = new Shoot(path.Join(t,sections),
                        (Ray(b)*(.19f+.21f*k)+up*(.13f-.31f*t))*size,up*(.04f+.04f*k));
                    float r = radius*(.24f-.13f*t);
                    Stem(twig,r,.12f*r,3,Pick(2,1,1),joint:branch.At(t));
                }
            }
            // Keep the same buds and fade order across detail levels. At distance
            // the middle and the end pair become one wide fan each.
            for (int i = 0; i < 20; i++)
            {
                int pair = i/2;
                if (lod == 1 && pair is 0 or 3 or 7) continue;
                if (lod == 2 && pair is not (1 or 4) && i != 12+(id&1) && i != 18+(id&1)) continue;
                float s = i/19f, k = Sample(id*27+i), m = Sample(4001+id*27+i), n = Sample(5003+id*27+i);
                float t = .32f+.35f*s+(pair>=3 ? .15f : 0)+(pair>=6 ? .16f : 0)+.02f*k;
                // Keep a small pair at the growing tip beyond a shaded gap.
                bool tip = leafy.to < 1 && pair == 9;
                if (!tip && (t < leafy.from || t > leafy.to)) continue;
                int cluster = pair < 3 ? 0 : pair < 6 ? 1 : 2;
                t = Min(1,form.clusters[cluster] + (t-(.375f+.28f*cluster))*form.gather);
                // Carry the inner fans back along full boughs to overlap the
                // trunk. Leave shaded gaps, tip buds and hanging drapes alone.
                if (!low && leafy == (0f,1f) && cluster < 2) t *= .25f+.75f*t;
                float scale = tip ? .58f*size : size;
                float b = a+hand*(i%2==0 ? form.near : form.far)*(1.64f-1.16f*s+.57f*k);
                float drop = (.15f + .92f*k + (variant == 2 ? .63f : 0))*form.drop;
                // Neighbours arch and curl apart and space their leaflets differently,
                // around the same middle, so the crown stays as full.
                var frond = new Shoot(path.Join(t,sections),
                    (Ray(b)*((.58f+.82f*k)*form.spread) + right*.19f - up*(drop/lineage.Stiffness))*(scale*lineage.Length),
                    (up*((.28f+.27f*s)*(.35f+1.3f*m)*form.arch) + Ray(b+.53f)*.19f + Ray(b+PI*.5f)*(.84f*n-.42f))*scale);
                Blade(frond,Ray(b+PI*.5f),Pick(158,196,430)*.001f*scale,-.27f,1.74f*k-.91f,
                    shade,light*(.80f+.30f*k),.17f*scale,Pick(9,3,2),lod==0,branch.At(t),
                    pairs:Pick(11+(int)(13*n),5+(int)(7*n),5),bud:id*25+i,
                    amber:tip ? 0 : age*InverseLerp(.22f,.89f,k-.26f*s));
            }
            // The drapes hang in two loose groups around the pair that all detail
            // levels share. Each curls, winds and divides its own way, so the leaflets
            // of neighbours seldom line up and light falls through between them.
            int parting = Sample(2003+id) < .5f ? 2 : 3;
            for (int i = 0; i < 5; i += lod == 0 ? 1 : 3)
            {
                float k = Sample(519+id*7+i), m = Sample(2503+id*7+i), n = Sample(3001+id*7+i);
                float t = .77f+.042f*i;
                if (t < leafy.from || t > leafy.to) continue;
                float seat = Mathf.Lerp(i,i < parting ? 0 : 3,.55f*m);
                t = form.drapes + .042f*(seat-2)*form.gather;
                float b = a + hand*(seat*.5f - 1.13f);
                float length = (.91f+.86f*k)*(variant==2 ? 1.38f : 1)*lineage.Length;
                var root = path.Join(t,sections);
                var drape = new Shoot(root,down*Min(length*size,root.y-.2f) + Ray(b)*((.33f+.36f*m)*size),
                    (Ray(b+.56f)*.19f + Ray(b+PI*.5f)*(.40f*n-.20f))*(size*lineage.Curl));
                float wind = (i%2==0 ? 1 : -1)*(1.13f+1.40f*n);
                Blade(drape,Ray(b+PI*.5f),Pick(58,105,340)*.001f*size,0,wind,shade,light,
                    size*.19f,Pick(9,2,1),false,branch.At(t),pairs:Pick(16+(int)(8*m),1,1),bud:id*25+20+i,
                    amber:age*InverseLerp(.14f,.78f,k));
            }
        }

        // The inner arms overtop the outer ones. Slender, bare elbows turn
        // up into a vertical spike surrounded by overlapping reservoir scales.
        void CrownSpire(int trunkSteps)
        {
            int arms = 7+variant + lineage.Population, sections = Pick(10,3,1);
            for (int i = 0; i < arms; i++)
            {
                float q = i/(arms-1f), k = Sample(i+31);
                float a = Whorl(i) + .72f*k;
                float reach = (1-q*q*q) * lineage.Spread * (variant == 1 ? 1.04f : 1.96f) * (.88f+.28f*k);
                float rise = .57f + (1-q)*(1.78f+1.24f*k)*lineage.Length;
                float t = .29f+.705f*q;
                var arm = new Shoot(Axis.Join(t,trunkSteps),
                    Ray(a)*reach+up*rise,(Ray(a)*.24f*reach-up*(.19f*rise)));
                var hinge = new Bough(Sample(77+i));
                float radius = Min(.119f,.035f+(1-t)*.23f);
                Spire(arm,hinge,a,i,1,sections,radius);
                if (i%3 != 0 || i == arms-1) continue;
                float b = a+1.42f*lineage.Curl;
                var fork = new Shoot(arm.Join(.51f,sections),Ray(b)*(.75f*lineage.Spread) + up*((.88f+.48f*k)*lineage.Length),
                    Ray(b)*.18f-up*.23f);
                Spire(fork,hinge.Fork(.51f),b,i+arms,.69f,sections,radius*.46f);
            }
        }

        void Spire(Shoot path, Bough branch, float a, int id, float size, int sections, float radius)
        {
            Limb(path,branch,radius,sections);
            int scales = Pick(24,11,id%2==0 ? 5 : 4);
            for (int i = 0; i < scales; i++)
            {
                float q = i/(scales-1f), t = .52f+.48f*q, k = Sample(id*23+i+89);
                float b = a+Whorl(i);
                float reach = (1-.72f*q)*(.58f+.33f*k);
                if (lod == 2)
                {
                    t = .82f+.18f*q;
                    reach = .58f-.24f*q;
                }
                var scale = new Shoot(path.Join(t,sections),(Ray(b)*reach + up*(.48f+.71f*q))*(size*lineage.Length),
                    Ray(b)*(.17f*size*lineage.Curl));
                var tint = Color.Lerp(light,pollen,.31f*q+.23f*k);
                Blade(scale,Ray(b+PI*.5f),Pick(98,158,270)*.001f*size,.61f,.45f*k-.2f,
                    shade,tint,size*.057f,Pick(7,3,2),lod==0,branch.At(t),lod==0 && i%6==1);
            }
            if (lod == 0)
                Bulb(path.At(1),up*(size*1.36f*lineage.Length),.105f*size,a,light,pollen,10,8,branch.At(1));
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
            pulp = Max(pulp,radius*lineage.Width);
            Vertex(basePoint,bottom,0,0,0,joint);
            for (int j = 1; j < steps; j++)
            {
                float t = (float)j/steps;
                float symmetry = species==3 ? .8f : !ochre ? 1.19f : .98f;
                float r = radius*lineage.Width*Pow(Sin(Pow(t,symmetry)*PI),species==3 ? .84f : .57f);
                int row = points.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = 2*PI*i/sides+.38f*t*lineage.Curl;
                    float rib = i%2==0 ? 1 : (species==2 && ochre ? .84f : .93f);
                    var radial = tangent*Cos(a)+side*Sin(a);
                    Color tone = Color.Lerp(bottom,top,t);
                    float sheen = rib*rib;
                    var wall=radial*(r*rib);
                    Vertex(basePoint+delta*t+wall,new Color(tone.r*sheen,tone.g*sheen,tone.b*sheen),
                        .32f+.17f*Cos(a),t,0,joint,wall);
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

        void Rimebrush()
        {
            int shoots=variant==1?5:7, steps=Pick(8,3,1);
            for(int i=0;i<shoots;i++)
            {
                float a=Whorl(i), k=Sample(i+19);
                float rise=(variant==1?.48f:.94f)*lineage.Length*(.73f+.42f*k);
                var arm=new Shoot(down*.082f,Ray(a)*(.54f*lineage.Spread)+up*rise,Ray(a)*.146f);
                var hinge=new Bough(k);
                Limb(arm,hinge,.037f,steps);
                int count=Pick(12,4,2);
                for(int j=0;j<count;j++)
                {
                    float f=j/(count-1f), u=.17f+.83f*f, r=a+(j%2==0?1:-1)*1.42f;
                    var quill=new Shoot(arm.Join(u,steps),Ray(r)*(.31f-.18f*f)+up*(.264f*lineage.Length),
                        Ray(r)*.065f);
                    Blade(quill,Ray(r+PI*.5f),.001f*Pick(42,99,156),.36f,.3f*k,shade,light,.05f,
                        Pick(6,2,1),lod==0,hinge.At(u));
                }
                if(lod==0) Bulb(arm.At(1),up*.153f,.043f,a,light,variant==2?Color.white:pollen,8,5,hinge.At(1));
            }
        }

        void FrostRosette()
        {
            int leaves=Pick(20,10,6);
            for(int i=0;i<leaves;i++)
            {
                float f=i/(leaves-1f), a=Whorl(i);
                float openness=variant==1?.73f:variant==2?1.25f:1;
                var axis=new Shoot(down*.036f,Ray(a)*((.32f-.23f*f)*lineage.Spread*openness)
                    +up*((.113f/openness+.218f*f)*lineage.Length),down*(.045f*lineage.Curl));
                Blade(axis,Ray(a+PI*.5f),.001f*Pick(81,123,141),.82f,.073f,shade,light,.023f,
                    Pick(8,3,1),lod==0,default,lod==0);
            }
            Bulb(down*.042f,up*(.401f*lineage.Length),.086f,0,shade,pollen,Pick(14,7,4),Pick(10,4,2),zero);
        }

        // Five tillers share each root site, so neighbouring plants close into
        // a sward. The lower resolutions keep the first blades of the list.
        void Turf(int near, int mid, int far, float height, float width, float roll, Color straw)
        {
            int count = Pick(near,mid,far);
            for (int i = 0; i < count; i++)
            {
                int tiller = i%5;
                float a = Whorl(i), k = Sample(i+23), h = Sample(i+211), dry = Sample(i+409);
                // Last season's blades lie across the soil beneath the living ones.
                bool litter = i >= near*4/5;
                var root = Ray(a)*(.07f*k)-up*.05f;
                if (tiller > 0) root += Ray(tiller*(PI*.5f)+.9f*Sample(tiller+61))*((.12f+.13f*Sample(tiller+83))*lineage.Spread);
                float rise = height*lineage.Length*(litter ? .24f : .38f+.62f*h*h+.16f*k);
                float fan = litter ? .24f : .05f+.16f*k;
                var path = new Shoot(root,Ray(a)*(fan*lineage.Spread)+up*(rise+.05f)+right*(.05f*h),
                    up*((litter ? .015f : (.10f+.20f*k)*rise)*lineage.Curl)-Ray(a)*(.035f*h));
                var tip = Color.Lerp(light,straw,litter ? 1 : .42f*dry*dry);
                Blade(path,Ray(a+PI*.5f),width*Pick(100,205,420)*.01f*(.74f+.42f*h),roll,1.84f*k-.61f,
                    litter ? Color.Lerp(shade,straw,.55f) : shade,tip,litter ? .02f : .125f*rise/height,
                    litter ? 2 : Pick(h>.35f ? 4 : 3,i<mid/2 ? 3 : 2,i<far/2 ? 2 : 1),false,pairs:1);
            }
        }


        void QuillMoss() => Turf(54,24,11,variant==0?.24f:.30f,.0050f,.52f,new Color32(112,104,96,255));

        // Added to the count of pairs, so Flora.shader cuts the leaflet of a near fern.
        const int FernPairs = 32;

        void Rainfern()
        {
            int fronds = 4+variant+lineage.Population, steps = Pick(10,5,1);
            for (int i = 0; i < fronds; i++)
            {
                float a = Whorl(i), k = Sample(271+i);
                float spread = (.61f+.29f*k)*lineage.Spread;
                float rise = (.61f+.58f*k)*lineage.Length;
                float arch = (.47f+.09f*k)*lineage.Stiffness;
                var spine = new Shoot(down*.093f,Ray(a)*spread+up*rise,
                    up*arch-Ray(a)*(.14f*lineage.Curl));
                var hinge = new Bough(Sample(283+i));
                if (lod == 2)
                {
                    // At distance, keep the arched outline of the whole frond. It reaches as
                    // far as the leaflets do, and its foot is as dark as the stems there.
                    var frond = new Shoot(down*.087f,Ray(a)*(spread+.22f)+up*(rise-.04f),
                        up*arch-Ray(a)*(.14f*lineage.Curl));
                    Blade(frond,Ray(a+PI*.5f),.35f,-.2f,.37f,shade*.55f,light,.14f,3,false,pairs:6);
                    continue;
                }
                Limb(spine,hinge,.031f,steps);
                // Six broad ones cover as much as the many they stand for.
                int leaflets = Pick(24,6,0);
                for (int j = 0; j < leaflets; j++)
                {
                    float s = j/(leaflets-1f);
                    int bud = 601+i*24+(lod == 0 ? j : (int)(4.6f*j));
                    float size = Sample(bud), lean = Sample(bud+400), age = Sample(bud+800);
                    bool tip = j == leaflets-1;
                    float hand = j%2==0 ? 1 : -1, t = Min(1,.20f+.80f*s+(lod == 0 && !tip ? .022f*(lean-.5f) : 0));
                    // Longest a third of the way out, short at the foot and at the tip.
                    float outline = Pow(Sin(PI*Pow(.04f+.92f*s,.62f)),.65f);
                    float length = Pick(360,420,0)*.001f*outline*(.80f+.40f*size)*lineage.Length+.03f;
                    // They lie in the plane of the frond and turn towards its tip. The last one ends it.
                    float turn = .16f+.80f*s+.55f*(lean-.5f);
                    Vector3 along = spine.Axis(t), way = tip ? along : Ray(a+hand*PI*.5f)*Cos(turn)+along*Sin(turn);
                    var leaf = new Shoot(spine.Join(t,steps),(way-up*((.22f+.55f*age)/lineage.Stiffness))*length,
                        up*((.10f+.16f*age)*lineage.Curl*length)+along*((.22f*lean-.06f)*length));
                    Blade(leaf,tip ? Ray(a+PI*.5f) : along*-hand,length*(lod == 0 ? .16f+.05f*lean : .46f),-.25f,1.1f*size-.45f,
                        shade*(.8f+.5f*age),light*(.66f+.28f*s+.34f*age),.2f*length,Pick(j is >1 and <15 ? 5 : 3,2,1),lod==0,
                        hinge.At(t),pairs:lod == 0 ? FernPairs+8+(int)(17*length) : 7);
                }
            }
        }

        void ShieldCoral()
        {
            int arms = 3+variant+lineage.Population, steps = Pick(6,2,1);
            for (int i = 0; i < arms; i++)
            {
                float a = Whorl(i);
                float k = Sample(i+7);
                var arm = new Shoot(down*.1f,Ray(a)*((.25f+.33f*k)*lineage.Spread)+up*((.64f+.52f*k)*lineage.Length),
                    Ray(a)*(.105f*lineage.Curl)-up*.17f);
                var hinge = new Bough(Sample(i+4));
                Limb(arm,hinge,.066f,steps);
                int count = Pick(6,4,2);
                for (int j = 0; j < count; j++)
                {
                    float q = j/(count-1f), t = .38f+.62f*q;
                    float b = a + (j%2==0 ? 1 : -1)*1.21f;
                    var scale = new Shoot(arm.Join(t,steps),Ray(b)*((.26f-.14f*q)*lineage.Spread)+up*((.23f+.19f*q)*lineage.Length),
                        Ray(b)*(.037f*lineage.Curl));
                    Blade(scale,Ray(b+PI*.5f),Pick(146,177,221)*.001f,.42f,.12f,shade,
                        Color.Lerp(light,pollen,q*.46f),.021f,Pick(7,2,2),lod==0,hinge.At(t),lod==0);
                }
            }
        }

        void LanternMat()
        {
            int runners = 5+lineage.Population;
            for (int i = 0; i < runners; i++)
            {
                float a = Whorl(i), k = Sample(i+123);
                var runner = new Shoot(down*.07f,Ray(a)*((.19f+.15f*k)*lineage.Spread)+up*.091f,up*.076f);
                var hinge = new Bough(Sample(i+13));
                if (lod == 2)
                {
                    var mat = new Shoot(down*.012f,Ray(a)*((.24f+.13f*k)*lineage.Spread)+up*.084f,up*.061f);
                    Blade(mat,Ray(a+PI*.5f),.15f,-.16f,.3f,shade,light,.037f,2,false);
                    continue;
                }
                int steps = lod==0 ? 4 : 3;
                if (lod == 0) Limb(runner,hinge,.011f,steps);
                else Blade(runner,Ray(a+PI*.5f),.076f,0,0,shade,light,.03f,steps,false);
                int leaves = lod==0 ? 4 : 2;
                for (int j = 0; j < leaves; j++)
                {
                    float t = (j+1f)/(leaves+1);
                    float b = a + (j%2==0 ? 1 : -1);
                    var leaf = new Shoot(runner.Join(t,steps),Ray(b)*(.142f*lineage.Length)+up*.041f,up*(.046f*lineage.Curl));
                    Blade(leaf,Ray(b+PI*.5f),Pick(56,88,115)*.001f,-.15f,.53f*k,
                        shade,light,.039f,Pick(6,2,2),lod==0,hinge.At(t),lod==0 && j%2==0);
                }
            }
            // Twin sends up opposite pairs. Brook adds a tall central lantern.
            // Keep the same tips even when the curved stalk becomes a ribbon.
            int spikes = variant switch { 1 => 1, 2 => 7, _ => 6 };
            var shoulder = Color.Lerp(light,pollen,.45f);
            var tip = Color.Lerp(bark,pollen,.7f);
            for (int i = 0; i < spikes; i++)
            {
                float a = Whorl(variant) + (i/2)*(PI/3) + (i%2)*PI;
                float spread = variant==1 ? .83f : i==6 ? 0 : .46f+.27f*(i/2);
                var reach = Ray(a)*((.035f+.37f*spread)*lineage.Spread);
                float rise = (.51f-.16f*spread+.018f*Sample(815+i))*lineage.Length;
                // Pull the foot upright, then bend down under the hanging bulb.
                var stem = new Shoot(down*.058f,reach+up*rise,
                    up*(rise*.42f*lineage.Curl)-reach*.24f);
                var hinge = new Bough(Sample(815+i));
                Limb(stem,hinge,.006f,Pick(7,4,3));
                var cap = stem.At(1);
                var drop = down*(.074f*lineage.Length);
                if (lod == 0) Bulb(cap,drop,.027f,a,shoulder,tip,6,5,hinge.At(1));
                else Blade(new Shoot(cap,drop,zero),Ray(a),.030f,0,0,shoulder,tip,0,2,false,hinge.At(1));
            }
        }

        void AmberCushion()
        {
            int count = lod == 0 ? 3+variant+lineage.Population : 3;
            for (int i = 0; i < count; i++)
            {
                float a = Whorl(i), k = Sample(i+53);
                float height = i==0 ? .42f : .18f+.14f*k;
                var root = down*.062f + Ray(a)*(i==0 ? 0 : .184f*lineage.Spread);
                var axis = up*(height*lineage.Length) + Ray(a)*((.032f+.058f*k)*lineage.Spread);
                int sides = Pick(i==0 ? 24 : 12,5,4);
                int steps = Pick(i==0 ? 11 : 7,3,2);
                int first = points.Count;
                // Preserve projected girth when distant lobes collapse to four sides.
                float radius = (i==0 ? .167f : .093f)*(lod==2 ? 1.22f : 1);
                Bulb(root,axis,radius,a,shade,
                    Color.Lerp(light,pollen,.58f*k),sides,steps,zero);
                if (lod != 0) continue;
                for (int row = 2; row < steps; row += i==0 ? 2 : 3)
                for (int j = 0; j < sides; j += 2)
                {
                    // Bracts issue from the actual crest of each raised rib.
                    var basePoint = points[first+1+(row-1)*sides+j];
                    var attachment = basePoint-root-axis*(row/(float)steps);
                    var radial = attachment.normalized;
                    var spine = new Shoot(basePoint,radial*.023f+up*.044f,up*.01f);
                    Blade(spine,Cross(up,radial).normalized,.009f,0,.17f,light,pollen,.005f,2,false,attachment:attachment);
                }
            }
        }

        void RibbonSedge() => Turf(58,26,12,.33f,.0052f,0,new Color32(126,113,66,255));

        void SpearReed()
        {
            int count = Pick(3,3,2);
            for (int i = 0; i < count; i++)
            {
                float a = Whorl(i), k = Sample(i+42);
                var stem = new Shoot(Ray(a)*.057f-up*.055f,up*((.24f+.15f*k)*lineage.Length)+Ray(a)*(.06f*lineage.Spread),zero);
                var hinge = new Bough(Sample(i+86));
                Limb(stem,hinge,.007f,1);
                var seed = new Shoot(stem.At(1),up*(.093f*lineage.Length)+Ray(a)*(.014f*lineage.Spread),zero);
                if (lod == 0)
                    Bulb(seed.At(0),seed.At(1)-seed.At(0),.016f,a,light,pollen,5,4,hinge.At(1));
                else
                    Blade(seed,Ray(a+PI*.5f),.018f,0,.49f,light,pollen,.013f,2,false,hinge.At(1));
                var sheath = new Shoot(stem.At(0),Ray(a)*(.137f*lineage.Spread)+up*(.23f*lineage.Length),Ray(a)*(.026f*lineage.Curl));
                Blade(sheath,Ray(a+PI*.5f),.017f,0,.21f,shade,light,.05f,Pick(3,1,2),false,pairs:1);
            }
            Turf(46,20,9,.27f,.0050f,0,new Color32(152,118,66,255));
        }
    }
}
