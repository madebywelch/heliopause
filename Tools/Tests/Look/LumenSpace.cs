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

    internal sealed partial class HearthField
    {
        internal Glints Springs => glints??throw new InvalidOperationException("Missing Lumen Glints.");
    }

    internal sealed partial class Glints
    {
        internal void CheckGlints(bool dark,double now)
        {
            int individuals=0,below=0,high=0,away=0;
            float flight=Mathf.Sqrt(8/Orbit.GravityAt(0));
            var calm=new Alarm{when=double.NegativeInfinity};
            for(int i=0;i<count;i++)
            {
                var site=sites[i];
                if(!site.vent)
                {
                    if(dark) throw new InvalidOperationException("Glints out on the tundra after dark.");
                    continue;
                }
                // The vent wall begins just beyond 21.6 cm. A Glint whose
                // feet are behind that wall disappears when it settles.
                if(dark)
                    for(uint sample=1;sample<=2048;sample++)
                    {
                        var (point,normal)=site.Perch(sample,true);
                        if(!(point.x*point.x+point.z*point.z<.216f*.216f && point.y<0 && point.y>-.5f && normal.y>.5f))
                            throw new InvalidOperationException($"Nightlamp perch {sample} leaves vent {site.key} at {point}.");
                    }
                site.boot=new Vector3(.34f,.06f,0);
                site.near=site.boot.sqrMagnitude;
                var alarm=Startle(site,now);
                if(alarm.when!=now) throw new InvalidOperationException("No reaction to a foot at the lip.");
                for(int j=0;j<Group;j++)
                {
                    uint id=Individual(site,j,now,out _);
                    var drift=Quaternion.AngleAxis(j*31,Vector3.up)*Vector3.right*.038f;
                    var start=Leap(site,calm,id,now,flight,drift).pos;
                    var last=start;
                    individuals++;
                    if(start.y<0) below++;
                    for(int frame=1;frame<=360;frame++)
                    {
                        double at=now+frame/60d;
                        var p=Leap(site,alarm,id,at,flight,drift).pos;
                        if(!(p.sqrMagnitude<=.25f) || (p-last).magnitude>.04f)
                            throw new InvalidOperationException($"Glint {id} at {frame} moved from {last} to {p}.");
                        if(frame==30 && p.y>start.y+.10f) high++;
                        if(frame==82 && (p-site.boot).sqrMagnitude>(start-site.boot).sqrMagnitude) away++;
                        last=p;
                    }
                    if(!last.Equals(Leap(site,calm,id,now+6,flight,drift).pos))
                        throw new InvalidOperationException("Late observers see the wrong Glint.");
                }
            }
            Debug.Log($"LOOK Glints {individuals} on vents, {below} below the rim, {high} airborne, {away} landed farther away");
            if(individuals<50 || high<individuals/2 || away<individuals/2 || dark!=(below>individuals/2))
                throw new InvalidOperationException("Glints failed to gather or scatter.");
        }

        internal Vector3? FirstMoss
        {
            get
            {
                for(int i=0;i<count;i++) if(!sites[i].vent) return sites[i].root;
                return null;
            }
        }
    }
}
