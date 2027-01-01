using System;
using System.Collections.Generic;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // Address with floor(metres / RaySide) on each axis. One stone per
        // square keeps the 20 m feeding discs disjoint, even across zero.
        internal const int RaySide=5*GrassSide;

        // Potential on intact meadow. Live flights still need clear routes,
        // open flowers and a successful Sip. Run once per cell on the main thread.
        internal static (double east,double north,int roots,int size) FoldrayMeadow(int x,int z)
        {
            double e=(x+.5)*RaySide,n=(z+.5)*RaySide;
            if(World!=0 || !MeadowPair.Arrived || !NutGround(e,n,out float h,out var normal)) return default;
            var home=Habitat.Sample(0,e,n,h,normal);
            if(home.BiomeName!="Meadow" || home.Zone.Celsius<=3) return default;

            // Follow Grow's site order and seed stream. Estimate soil and
            // slope once per 8 m patch, keeping individual sedge pockets.
            bool meadow=Highland(0);
            var patch=new Knotbloom.Patch();
            var pairs=new int[WickFlight.Slots];
            var veins=new List<Lode>();
            int roots=0,wick=0;
            for(int i=x*5;i<x*5+5;i++)
            for(int j=z*5;j<z*5+5;j++)
            {
                double a=(i+.5)*GrassSide,b=(j+.5)*GrassSide;
                if(!NutGround(a,b,out float y,out var up) || y<=0) continue;
                var bed=Habitat.Sample(0,a,b,y,up);
                if(!bed.Suitable(3) || bed.BiomeName!="Meadow" || bed.Zone.Celsius<=3 ||
                    bed.Soil<=.4f || bed.Abundance(0)>=.30f) continue;
                float density=bed.Abundance(3);
                Strata.Near(0,a,b,GrassSide*.75f,veins);
                patch.Flowers.Clear();
                for(int k=0;k<GrassRows*GrassRows;k++)
                {
                    uint site=RootOffset(0,3,i,j,k,GrassRows,GrassSide/(float)GrassRows,out uint state,out float u,out float v);
                    if(!Knotbloom.Family(site)) continue;
                    uint selection=state^0x9e3779b9u;
                    if(Draw(ref selection)>density) continue;
                    double east=i*(double)GrassSide+u,north=j*(double)GrassSide+v;
                    if(veins.Count>0 && Strata.Outcrop(east,north,y,veins,clearRim:true)>.12f+.8f*Hash01(state)) continue;
                    float scale=1;
                    if(GrassPocket(0,Point(east/Radius,north/Radius),bed,site,state,meadow,true,ref scale,out bool bloom) && bloom)
                        patch.Flowers.Add(new Knotbloom.Flower {east=east,north=north,height=y});
                }
                // Pair before clipping so a tube across the rim keeps its share.
                int count=WickFlight.Pairs(patch,pairs),pair=0;
                for(int k=0;k<patch.Flowers.Count;k++)
                {
                    if(pair<count && k>pairs[pair]+1) pair++;
                    var flower=patch.Flowers[k];
                    double dx=flower.east-e,dz=flower.north-n,d2=dx*dx+dz*dz;
                    if(d2<.25 || d2+(y-h)*(y-h)>400) continue;
                    roots++;
                    if(pair<count && k>=pairs[pair]) wick++;
                }
            }
            // Forty spare roots feed six. Even a small family needs a pair,
            // dry ground above the storm beach and shelter in standing turf.
            int size=Math.Min(6,Spare(roots,wick)*6/40);
            if(size<2 || h<3 || normal.y<.98f || home.Wind>.45f || home.Grass<.4f ||
                OverlapsRock(0,e,n,.2f)) return (e,n,roots,0);
            return (e,n,roots,size);
        }
    }
}
