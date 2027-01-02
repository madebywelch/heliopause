using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    // The flared foot, the roots and the furrowed bark of a near Tidewillow.
    // The standing collider follows the same crests. The log starts at the cut.
    public sealed partial class FloraGeometry
    {
        // Flora.shader samples the same bark volume on the bole and its roots.
        const float WillowBark = -.25f;
        // A tree is set this deep, so here the soil meets the trunk. See TreeBurial.
        const float Soil = .17f;
        const int Roots = 5;

        float RootAngle(int i) => i*Turn+.5f*(Sample(i+811)-.5f);
        float RootStrength(int i) => .72f+.5f*Sample(i+823);

        // How far the foot swells beyond the plain stem, at a height over the soil.
        // Each root climbs the trunk as a ridge that fades into the bole.
        float Flare(float height, float angle)
        {
            float h = Max(-.05f,height), ridge = 0;
            for (int i = 0; i < Roots; i++)
                ridge = Max(ridge,RootStrength(i)*Exp(16*(Cos(angle-RootAngle(i))-1)));
            return .07f*Exp(-h/.5f) + ridge*(.30f*Exp(-h/.34f)+.075f*Exp(-h/1.1f));
        }

        const float CutT = 12f/63;
        internal enum WillowPart { Whole, Stump, Log }

        internal static FloraGeometry CutWillow(FloraLineage line, int lod, bool stump)
        {
            var tree = new FloraGeometry(line,lod) { name = stump ? "Willow stump" : "Willow log" };
            tree.Tree(stump ? WillowPart.Stump : WillowPart.Log);
            if (!stump) tree.Canopy(tree.Pick(100,145,190)*.01f);
            return tree;
        }

        // The listener takes bounds from the same rings without making a Unity mesh.
        internal static FloraGeometry WillowStump(FloraLineage line)
        {
            var tree = new FloraGeometry(line,0,collision:true) { name = "Willow stump collider" };
            if (line.TreeKind!=0) { tree.Tree(WillowPart.Stump); return tree; }
            tree.WillowBole(20,21,WillowPart.Stump);
            tree.WillowRoots();
            return tree;
        }

        internal static FloraGeometry WillowLogCollider(FloraLineage line)
        {
            var tree = new FloraGeometry(line,0,collision:true) { name = "Willow log collider" };
            if (line.TreeKind!=0) tree.Tree(WillowPart.Log);
            else tree.WillowBole(20,21,WillowPart.Log);
            return tree;
        }

        // The stem of Core with the same centreline and rings, more of them at the
        // foot. The limbs above keep their joints.
        void WillowBole(int sides, int steps, WillowPart part)
        {
            const float radius = .235f, end = .048f;
            int low = Pick(5,2,2), cuts = Pick(3,2,2);
            // Just below the lowest fork at .20. Even the log advances the
            // moving frame from the base so both faces have identical rims.
            int cut = lod == 0 ? 12 : 3;
            int first = part == WillowPart.Log ? cut : 0;
            int final = part == WillowPart.Stump ? cut : low*cuts+steps-low;
            int foot = lod == 0 ? 2*sides : sides;
            stout = Max(stout,radius);
            var path = Axis;
            int start = points.Count, last = 0, before = 0;
            Vector3 u = right;
            for (int j = 0; j <= final; j++)
            {
                float t = j <= low*cuts ? (float)j/(cuts*steps) : (float)(j-low*cuts+low)/steps;
                if (j == cut && part != WillowPart.Whole) t = CutT;
                int around = j <= low*cuts ? foot : sides;
                Vector3 axis = path.Axis(t), v = Cross(axis,u).normalized, at = path.At(t);
                u = Cross(v,axis);
                if (j < first) continue;
                float r = Mathf.Lerp(radius,end,t*t*.64f+t*.36f)*(1+.3f*Pow(1-t,18)+Girth*Sin(PI*t));
                int row = points.Count;
                for (int i = 0; i < around; i++)
                {
                    float a = i*(2*PI/around), rib = Sin(5*a+4*t);
                    Vector3 radial = u*Cos(a)+v*Sin(a);
                    float flare = Flare(at.y-Soil,Atan2(radial.z,radial.x));
                    // The hollows between the ridges hold the damp.
                    Color tint = bark*(.77f+.24f*t+.09f*rib+.5f*(flare-.1f)*Clamp01(1-at.y));
                    radial *= r*(1+.052f*rib)+flare;
                    Vertex(at+radial,tint,a,t,0,default,radial,blade:WillowBark);
                }
                if (j > first)
                {
                    int ratio = before/around;
                    for (int i = 0; i < around; i++)
                    {
                        int p = row+i, q = row+(i+1)%around;
                        int a = last+i*ratio, b = last+(i*ratio+1)%before, c = last+(i+1)*ratio%before;
                        Tri(a,b,p);
                        Tri(p,b,q);
                        if (ratio == 2) Tri(q,b,c);
                    }
                }
                last = row;
                before = around;
            }
            if (part == WillowPart.Log) CutFace(start,foot,true);
            else for (int i = 1; i < foot-1; i++) Tri(start,start+i+1,start+i);
            if (part == WillowPart.Stump) CutFace(last,before,false);
            else for (int i = 1; i < sides-1; i++) Tri(last,last+i,last+i+1);

            if (!collision && Willow && lineage.TreeKind == 0 && lod < 2)
                WillowShoots(part);
        }

        // Four buds on one face of the bole. Keep the gaps and the two buds
        // on either side of the saw cut when the tree falls.
        void WillowShoots(WillowPart part)
        {
            var fresh = Color.Lerp(light,new Color32(157,191,72,255),.46f);
            for (int tier = 0; tier < 4; tier++)
            {
                float t = .139f + .041f*tier;
                if (part == WillowPart.Stump && t > CutT || part == WillowPart.Log && t < CutT) continue;
                float a = (tier%2 == 0 ? -.24f : .24f) + .25f*(Sample(8200+tier)-.5f);
                var outward = Ray(a);
                var bud = Axis.At(t) + outward*.17f;
                float size = tier switch { 0 => .72f, 1 => .87f, 2 => 1, _ => .68f };
                int half = lod == 0 ? 3 : 1;
                for (int i = -half; i <= half; i++)
                {
                    int id = 8210 + tier*8 + i;
                    float k = Sample(id), b = a + i*(1.34f/half);
                    float length = size*(.39f+.11f*k);
                    var leaf = new Shoot(bud, outward*.14f + Ray(b)*length - up*(length*(.13f+.19f*k)),
                        outward*.05f + up*(length*(.19f+.09f*k)));
                    Blade(leaf,Ray(b+PI*.5f),size*(lod == 0 ? .102f : .19f),-.34f,.5f*k-.25f,
                        shade,fresh*(.88f+.24f*k),.045f,lod == 0 ? 5 : 2,lod == 0,bud:id);
                }
            }
        }

        // A separate rim keeps the pale wood flat and the bark normals radial.
        void CutFace(int row, int sides, bool underside)
        {
            int hub = points.Count;
            Color wood = new Color32(171,131,86,0);
            Vertex(Axis.At(CutT),wood,0,0,blade:Wood);
            for (int i = 0; i < sides; i++)
            {
                // Thin in Flora.shader narrows the bark during a detail fade.
                Vertex(points[row+i],wood*.82f,0,0,margin:tissue[row+i],blade:Wood);
                int a = hub+1+i, b = hub+1+(i+1)%sides;
                if (underside) Tri(hub,b,a);
                else Tri(hub,a,b);
            }
        }

        // Where a root is, from the trunk (0) to its end (1): the line of its crest.
        Vector3 Crest(int i, float s)
        {
            float k = Sample(i+839), a = RootAngle(i), strength = RootStrength(i);
            var foot = Axis.At((Soil+.5f)/Axis.Length);
            float reach = .16f+s*(.95f+.55f*k);
            float drift = .17f*s*Sin(3.1f*s+6*k);
            float height = strength*(.52f*Pow(Max(0,1-s),2.4f)+.17f*(1-s))-.11f*s;
            return new Vector3(foot.x,Soil+height,foot.z)+Ray(a)*reach+Ray(a+PI*.5f)*drift;
        }

        // Roots run over the soil and dive at the end. They are keels, much deeper
        // than they look, so none of them hangs in the air where the ground falls.
        internal static Mesh RootedWillow(FloraLineage line)
        {
            var stem = GrowTrunk(line);
            if (line.TreeKind==0) stem.WillowRoots();
            return stem.Finish();
        }

        void WillowRoots()
        {
            int sections = Pick(9,2,1);
            for (int i = 0; i < Roots; i++)
            {
                int root = i;
                Keel(s => Crest(root,s),.17f*RootStrength(i),sections,i);
                if (lod != 0 || i%2 != 0) continue;
                // Every other root forks on its way.
                const float Fork = .27f;
                var at = Crest(i,Fork);
                float k = Sample(i+853), a = RootAngle(i)+(k < .5f ? -.62f : .62f);
                Keel(s => at+Ray(a)*((.62f+.3f*k)*s)-up*(.045f+(at.y-Soil+.05f)*s*(1.5f-.5f*s)),.09f,6,i+Roots);
            }
        }

        void Keel(System.Func<float,Vector3> crest, float width, int sections, int seed)
        {
            int sides = collision ? 7 : Pick(9,3,3), start = points.Count;
            for (int j = 0; j <= sections; j++)
            {
                float s = (float)j/sections;
                var at = crest(s);
                var run = crest(s+.02f)-crest(s-.02f);
                run.y = 0;
                // Seen along the root, this points to its left.
                var side = Cross(run.normalized,up);
                float w = width*(1-.78f*s)*(lod == 0 ? 1+.16f*(Sample(seed*16+j+877)-.5f) : 1);
                float deep = .42f-.22f*s;
                int row = points.Count;
                for (int i = 0; i < sides; i++)
                {
                    if (collision)
                    {
                        // Follow the crest exactly, with sloping shoulders a
                        // boot can cross. Close the underside over a dug bank.
                        float across = i switch { 0 => 0, 1 or 6 => .64f, _ => 1.25f };
                        float drop = i switch { 0 => 0, 1 or 6 => .22f*w, 2 or 5 => .74f*w, _ => w+.94f*deep };
                        points.Add(at+side*((i <= 3 ? 1 : -1)*across*w)-up*drop);
                    }
                    else
                    {
                        // The first corner sits on the crest, so the coarse level keeps it.
                        float a = i*(2*PI/sides), x = Sin(a), y = Cos(a);
                        var wall = side*(x*w*(y < 0 ? 1.25f : 1))+up*(y > 0 ? (y-1)*w : -w+y*deep);
                        Vertex(at+wall,bark*(.84f+.12f*y),a,s,0,default,wall,blade:WillowBark);
                    }
                    if (j == 0) continue;
                    int p = row+i, q = row+(i+1)%sides;
                    Tri(p-sides,q-sides,p);
                    Tri(p,q-sides,q);
                }
            }
            if (collision)
                for (int i = 1; i < sides-1; i++) Tri(start,start+i+1,start+i);
            int tip = points.Count-sides;
            for (int i = 1; i < sides-1; i++) Tri(tip,tip+i,tip+i+1);
        }
    }
}
