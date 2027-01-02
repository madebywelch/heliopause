using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    sealed partial class IslandStream
    {
#if UNITY_EDITOR
        // Look flies the same coast before the new landscape becomes the default.
        internal static int PreviewBeach;
#endif
        static bool BeachLand(int stage)
        {
#if UNITY_EDITOR
            if (PreviewBeach >= stage) return true;
#endif
            return ReliefMap.Revision >= 3;
        }

        // A resistant spur has high ground behind it and water wrapping both
        // shoulders. Pick the strongest one on the tile, leaving bay floors open.
        internal static Vector2 Headland(System.Func<float,float,float> ground)
        {
            Vector2 best = default;
            float score = .025f;
            for (int z = 16; z <= Side - 16; z += 8)
            for (int x = 16; x <= Side - 16; x += 8)
            {
                float h = ground(x,z) + OpenOcean.Draft;
                if (h < -1 || h > 1.5f) continue;
                var down = new Vector2(ground(x-8,z)-ground(x+8,z), ground(x,z-8)-ground(x,z+8));
                if (down.sqrMagnitude < .16f) continue;
                down.Normalize();
                float Level(float along, float outwards) => ground(x + along*down.y + outwards*down.x,
                    z - along*down.x + outwards*down.y) + OpenOcean.Draft;
                float sea = -Level(0,14), bank = Level(0,-14);
                if (sea < .35f || bank < .45f) continue;
                float wrap = h - .5f*(Level(-14,0)+Level(14,0));
                if (wrap <= 0) continue;
                float rank = (wrap + .12f*Mathf.Min(bank,sea))/(1+Mathf.Abs(h));
                if (rank > score) (score,best) = (rank,new Vector2(x,z));
            }
            return best;
        }

        // A pocket beach has a gently falling bed and shallow shoulders on
        // both sides. Prefer a recess over a projecting point of the coast.
        static Vector2 Pocket(System.Func<float,float,float> ground, out Vector2 sea)
        {
            Vector2 best = default;
            sea = default;
            float score = float.NegativeInfinity;
            for (int z = 20; z <= Side - 20; z += 4)
            for (int x = 20; x <= Side - 20; x += 4)
            {
                float h = ground(x,z) + OpenOcean.Draft;
                if (Mathf.Abs(h) > .28f) continue;
                var down = new Vector2(ground(x-8,z)-ground(x+8,z), ground(x,z-8)-ground(x,z+8));
                float fall = down.magnitude;
                if (fall < .55f || fall > 2.4f) continue;
                down /= fall;
                float Level(float along, float outward) => ground(x + along*down.y + outward*down.x,
                    z - along*down.x + outward*down.y) + OpenOcean.Draft;
                if (Level(0,-8) < .28f || Level(0,12) > -.4f) continue;
                float left = Level(-8,0), right = Level(8,0);
                if (Mathf.Min(left,right) < -.22f || Mathf.Max(left,right) > .52f) continue;
                float rank = Mathf.Min(left,right) - 2*Mathf.Abs(h) - .2f*Mathf.Abs(fall-1.2f);
                if (rank > score) (score,best,sea) = (rank,new Vector2(x,z),down);
            }
            return best;
        }

#if UNITY_EDITOR
        internal static Vector2 SurveyHeadland(int x, int z, bool pocket = false)
        {
            var heights = new float[Padded*Padded];
            OceanWorld.Survey(0,heights,Padded,x*Side-Spacing,z*Side-Spacing);
            float Bed(float a, float b)
            {
                float u = a/Spacing+1, v = b/Spacing+1;
                return Triangle(heights,(int)v*Padded+(int)u,Padded,u-(int)u,v-(int)v);
            }
            return pocket ? Pocket(Bed,out _) : Headland(Bed);
        }
#endif

        sealed partial class Groundwork
        {
            Vector2 ShoreRocks()
            {
                if (!BeachLand(3) || !Highland(Planet) || lowest > -.48f || highest < .32f) return default;
                if (ReliefMap.Revision < 4)
                {
                    SeaStack();
                    return default;
                }
                var at = Pocket(Ground,out var sea);
                if (at == default || Taken(at.x,at.y,17)) return default;
                var along = new Vector2(sea.y,-sea.x);
                var rng = new System.Random(unchecked((int)SiteSeed(Planet,x0,z0) ^ 73117));
                float Unit() => (float)rng.NextDouble();
                float gap = 3.4f + 1.6f*Unit();
                for (int side = -1; side <= 1; side += 2)
                {
                    float yaw = Mathf.Atan2(along.y,along.x) + .32f*(Unit()-.5f);
                    float offset = 2*Unit()-1;
                    // Successive beds step down and reach farther into the surf.
                    for (int i = 0; i < 4; i++)
                    {
                        float width = 3.2f + Unit();
                        var p = at + along*(side*(gap + width + Unit() - .38f*i))
                            + sea*(offset + 2.55f*i - 4);
                        float bed = Ground(p.x,p.y);
                        float top = Mathf.Max(bed+.22f, .68f-.16f*i-OpenOcean.Draft) + .14f*Unit();
                        float reach = width*1.65f;
                        Seat(p.x,p.y,0);
                        footprint.Add(new Vector3(p.x,reach,p.y));
                        fractures.Rock(rng,new Vector3(p.x,bed-.18f,p.y),width,1.8f+.55f*Unit(),
                            top-bed+.18f,yaw,12,.55f,true);
                    }
                }
                return at;
            }

            void SeaStack()
            {
                var at = Headland(Ground);
                if (at == default) return;
                var rng = new System.Random(unchecked((int)SiteSeed(Planet,x0,z0) ^ 73117));
                float Unit() => (float)rng.NextDouble();
                float radius = 3.8f + 2.8f*Unit(), reach = radius*1.95f;
                if (Taken(at.x,at.y,reach)) return;
                Seat(at.x,at.y,0);
                footprint.Add(new Vector3(at.x,reach,at.y));
                var root = new Vector3(at.x,Ground(at.x,at.y)-.65f,at.y);
                fractures.Stack(rng,root,radius,radius*(1.6f+.86f*Unit()),6.28f*Unit(),.42f);
            }
        }

        // Storm wrack follows the contour. Use the nearby stone batch, including
        // its shadow, fade and removal on disturbed ground. Keep its seed separate.
        void Wrack(Cell cell, int i, int j, uint seed, double east, double north)
        {
            int n = (j+1)*Padded+i+1;
            var bed = cell.heights;
            float Unit() => Hash(unchecked(++seed));
            float u = Unit(), v = Unit();
            float rise = Triangle(bed,n,Padded,u,v)+OpenOcean.Draft;
            if (rise < .14f || rise > .95f) return;
            float dx = bed[n+1]-bed[n], dz = bed[n+Padded]-bed[n];
            if (dx*dx+dz*dz > .64f) return;
            float yaw = Mathf.Atan2(-dx,dz)+.55f*(Unit()-.5f);
            float x = (i+u)*Spacing, z = (j+v)*Spacing;
            void Piece(float along, float across, Vector3 size, float angle, float tone)
            {
                float px = x+along*Mathf.Cos(yaw)-across*Mathf.Sin(yaw);
                float pz = z+along*Mathf.Sin(yaw)+across*Mathf.Cos(yaw);
                if (px<0 || pz<0 || px>=Side || pz>=Side || Buried(east+px,north+pz,size.x)) return;
                int a = (int)(px/Spacing), b = (int)(pz/Spacing);
                float y = Triangle(bed,(b+1)*Padded+a+1,Padded,px/Spacing-a,pz/Spacing-b);
                if (cell.cuts != null) y += ImpactPatch.Delta(cell.cuts,px,pz);
                cell.gravel.Add(DuneRocks.Kind.Stone,new Vector3(px,y+size.y*.38f,pz),size,
                    angle,.42f*(Unit()-.5f),(int)(1000*Unit()),tone,11,false);
            }
            if (rise > .36f && Unit() < .46f)
            {
                float length = .36f+.65f*Unit(), r = .045f+.052f*Unit();
                Piece(0,0,new Vector3(length,r,r),yaw,-2);
                Piece(.42f*length,.13f,new Vector3(.36f*length,r*.55f,r*.48f),yaw+.56f,-2);
            }
            int shells = 2+(int)(5*Unit());
            for (int k=0;k<shells;k++)
            {
                float r = .046f+.073f*Unit();
                Piece(1.9f*(Unit()-.5f),.55f*(Unit()-.5f),new Vector3(r,.41f*r,.88f*r),6.28f*Unit(),-1);
            }
        }
    }
}
