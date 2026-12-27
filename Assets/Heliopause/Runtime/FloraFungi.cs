using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Fruiting bodies share a narrow seam in the rock. Every resolution follows
    // the same stems and keeps the same caps, including the smallest buttons.
    public static class FloraFungi
    {
        public const float Range = 36f;

        public static Mesh Build(int world, int variant, int lod)
        {
            if ((uint)world >= OceanWorld.WorldCount) throw new System.ArgumentOutOfRangeException(nameof(world));
            if ((uint)variant > 2) throw new System.ArgumentOutOfRangeException(nameof(variant));
            if ((uint)lod > 2) throw new System.ArgumentOutOfRangeException(nameof(lod));

            bool ochre = OceanWorld.Biome(world) == 1;
            bool flute=world==2, ice=world==3;
            float strain=(OceanWorld.Seed(world)>>8)*(1f/16777216f);
            int sides = lod == 0 ? 48 : lod == 1 ? 12 : 6;
            int capacity = (variant+1)*(2+sides*(lod == 0 ? 19 : lod == 1 ? 9 : 5));
            var vertices = new List<Vector3>(capacity);
            var colors = new List<Color32>(capacity);
            var surface = new List<Vector4>(capacity);
            var joints = new List<Vector4>(capacity);
            var tissue = new List<Vector4>(capacity);
            var faces = new List<int>(capacity*6);
            Color root = new Color32(95,66,53,170);
            Color stem = ochre ? new Color32(229,174,114,185) : new Color32(191,200,171,185);
            Color gill = ochre ? new Color32(251,222,174,185) : new Color32(232,231,203,185);
            Color rim = ochre ? new Color32(254,172,69,202) : new Color32(149,215,180,202);
            Color crown = ochre ? new Color32(182,65,31,201) : new Color32(44,114,119,201);
            Color heart = ochre ? new Color32(111,38,47,208) : new Color32(38,52,77,208);

            if(flute)
            {
                stem=new Color32(102,171,173,185);
                gill=new Color32(136,222,196,185);
                rim=new Color32(245,198,128,202);
                crown=new Color32(45,140,181,201);
                heart=new Color32(17,61,104,208);
            }
            if(ice)
            {
                stem=new Color32(132,100,138,185);
                gill=new Color32(181,145,189,185);
                rim=new Color32(96,117,180,202);
                crown=new Color32(168,191,228,201);
                heart=new Color32(217,231,237,208);
            }

            void Triangle(int a, int b, int c)
            {
                faces.Add(a);
                faces.Add(b);
                faces.Add(c);
            }

            for (int bud = 0; bud <= variant; bud++)
            {
                float phase = .34f*variant + .71f*bud + .83f*world + strain*2*PI;
                float size = bud == 0 ? 1 : bud == 1 ? .64f : .47f;
                float height = (.128f + .012f*variant)*size;
                float radius = (.064f - .004f*variant)*size;
                height *= (ice?.64f:flute?1.24f:1)*(.95f+.1f*strain);
                radius *= (ice?.79f:flute?.89f:1)*(1.07f-.14f*strain);
                float capHeight = radius*(ice?1.33f:flute?.81f:ochre?.77f:.45f)*(1+.24f*bud);
                Vector3 spread = bud == 0 ? new Vector3(-.013f,0,.012f)
                    : bud == 1 ? new Vector3(.078f,0,.018f) : new Vector3(-.067f,0,-.032f);
                Vector3 basePoint = bud == 0 ? Vector3.zero : spread*.39f;
                float seed = Repeat(phase*.63f+.19f,1);
                int bottom = vertices.Count;

                // A single closed surface follows the stipe into the gills and
                // back across the rolled margin. No intersecting hat or stalk.
                void Point(Vector3 p, Color tint, float rise, float cap, float ridges, Vector4 margin=default)
                {
                    vertices.Add(p);
                    colors.Add(tint);
                    // Stay inside the leaf shader's serration band. The
                    // damp folded tissue takes a little rain and wind load.
                    surface.Add(new Vector4(.22f+.42f*cap,.14f+.23f*rise+.11f*cap+ridges,
                        .00065f*cap*cap,Range));
                    joints.Add(new Vector4(.014f*rise*rise,0,seed,4));
                    tissue.Add(margin);
                }

                void Ring(float rise, float width, float lift, Color pigment, float gills = 0)
                {
                    int first = vertices.Count;
                    Vector3 center = Vector3.Lerp(basePoint,spread,rise*rise)
                        + new Vector3(.009f*Cos(phase),0,-.016f*Sin(phase))*size*Sin(PI*rise)
                        + Vector3.up*Lerp(-.027f,height,rise);
                    float cap = rise == 1 ? width : 0;
                    for (int j = 0; j < sides; j++)
                    {
                        float a = 2*PI*j/sides;
                        float lobe = Sin(3*a+phase)+.49f*Cos(5*a-2*phase)+.24f*Sin(9*a+phase);
                        float furrows = Sin(7*a+phase+width)+.42f*Cos(12*a-phase);
                        float groove = lod == 0 && (j&1) != 0 ? gills : 0;
                        float r = radius*width*(1+.059f*lobe+.025f*furrows+.062f*Cos(2*a+phase));
                        float tilt = .112f*Sin(a+phase)+.046f*lobe+.034f*furrows*cap;
                        // Raise the outside of the whole wall, including its underside.
                        // The central lumen retains uninterrupted gills at every resolution.
                        float flare=flute?cap*cap*(.85f+.16f*Sin(4*a+phase)):0;
                        if(ice && cap>0) r*=.90f+.10f*Cos(6*a+phase);
                        float y = capHeight*(lift+flare) + radius*(cap*tilt-.055f*groove);
                        Vector3 p = center + new Vector3(r*Cos(a),y,r*Sin(a));
                        Color tint = Color.Lerp(pigment,root,.34f*groove);
                        // Fine radial colour breaks continue into the rolled lip.
                        float fleck = Sin(19*a+phase+13*width)*Sin(11*a-9*width);
                        float mottling = 1+.062f*lobe+.038f*furrows;
                        if (lod == 0) mottling += .15f*cap*fleck;
                        tint.r *= mottling;
                        tint.g *= mottling;
                        tint.b *= mottling;
                        // Keep the upper cap and the gills together as its
                        // rim lifts. Never expand the supporting stipe.
                        Point(p,tint,rise,cap,.006f*furrows*cap,
                            new Vector4((p.x-center.x)*cap,0,(p.z-center.z)*cap,r*cap));

                        int next = (j+1)%sides;
                        if (first == bottom+1) Triangle(bottom,first+j,first+next);
                        else
                        {
                            int prev = first-sides;
                            Triangle(prev+j,first+j,prev+next);
                            Triangle(prev+next,first+j,first+next);
                        }
                    }
                }

                Point(basePoint-Vector3.up*.027f,root,0,0,0);
                Ring(0,.245f,0,root);
                if (lod == 0) Ring(.22f,.218f,0,Color.Lerp(root,stem,.65f));
                if (lod < 2) Ring(.53f,.139f,0,stem);
                if (lod == 0)
                {
                    Ring(.694f,.123f,0,stem);
                    Ring(.83f,.119f,0,stem);
                    Ring(.94f,.131f,0,stem);
                }
                Ring(1,.168f,0,stem);
                if (lod == 0) Ring(1,.221f,.048f,gill,.33f);
                if (lod < 2) Ring(1,.48f,.113f,gill,.82f);
                if (lod == 0) Ring(1,.73f,.087f,gill,1);
                Ring(1,.937f,.034f,gill,.31f);
                if (lod == 0) Ring(1,.983f,.073f,rim);
                Ring(1,1,.162f,rim);
                // Vesper's scalloped cup collects water. Ochre has a dry,
                // peaked centre above an amber, downward curling bell.
                if (lod == 0) Ring(1,.969f,.257f,Color.Lerp(rim,crown,.38f));
                if (lod < 2) Ring(1,.868f,ochre ? .392f : .434f,crown);
                if (lod == 0) Ring(1,.701f,ochre ? .549f : .524f,Color.Lerp(crown,rim,.18f));
                Ring(1,.51f,ochre ? .756f : .49f,crown);
                if (lod == 0) Ring(1,.331f,ochre ? .944f : .409f,Color.Lerp(crown,heart,.34f));
                if (lod < 2) Ring(1,.172f,ochre ? 1.036f : .318f,heart);
                int top = vertices.Count;
                Point(spread+Vector3.up*(height+capHeight*(ochre ? 1.08f : .284f)),heart,1,0,0);
                for (int j = 0; j < sides; j++)
                    Triangle(top,top-sides+(j+1)%sides,top-sides+j);
            }

            var mesh = new Mesh { name = $"Fungi {world}/{variant} LOD{lod}" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0,surface);
            mesh.SetUVs(1,joints);
            mesh.SetUVs(2,tissue);
            // The caps stand clear of any crown and keep their own normals.
            mesh.SetUVs(3,new Vector4[vertices.Count]);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateNormals();
            var bounds = mesh.bounds;
            bounds.Expand(.52f);
            mesh.bounds = bounds;
            return mesh;
        }
    }
}
