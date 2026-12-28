using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // The clump and the hard cushion have independent seed grids.
        // Check every planted pair, including the next patch when a root
        // sits on an edge. Count the full adult footprint before growth.
        internal void CheckLumenRoots()
        {
            var trees=layers[0];
            var stools=layers[1];
            int hearthBlocks=0,pairs=0,crossings=0;
            double closest=double.PositiveInfinity;
            foreach(var stand in trees.patches)
            {
                if(stand.count==0) continue;
                double x=stand.x*(double)trees.side,z=stand.z*(double)trees.side;
                HearthRange.Protect(x,z,hearths);
                foreach(ref readonly var tree in stand.plants[..stand.count])
                {
                    double east=x+tree.root.x,north=z+tree.root.z;
                    foreach(var hearth in hearths)
                        if(hearth!=null && hearth.Occupied(east,north,.9f)) hearthBlocks++;
                    for(int i=(int)Math.Floor((east-3)/stools.side);i<=(int)Math.Floor((east+3)/stools.side);i++)
                    for(int j=(int)Math.Floor((north-3)/stools.side);j<=(int)Math.Floor((north+3)/stools.side);j++)
                    {
                        var bed=stools.At(i,j);
                        if(bed.x!=i || bed.z!=j) continue;
                        foreach(ref readonly var dome in bed.plants[..bed.count])
                        {
                            double dx=east-i*(double)stools.side-dome.root.x;
                            double dz=north-j*(double)stools.side-dome.root.z;
                            double gap=Math.Sqrt(dx*dx+dz*dz)-.9-dome.adultScale;
                            closest=Math.Min(closest,gap);
                            pairs++;
                            if(gap<0) crossings++;
                        }
                    }
                }
            }
            string separation=pairs==0 ? "no neighbours" : $"nearest gap {closest:F3} m";
            Debug.Log($"LOOK Lumen roots {Population(0)} Wickwood stands {Population(1)} cushions {pairs} neighbouring pairs {crossings} overlaps {hearthBlocks} hearth conflicts {separation}");
            if(crossings!=0 || hearthBlocks!=0)
                throw new InvalidOperationException("Lumen roots occupy another growing site.");
        }
    }
}
