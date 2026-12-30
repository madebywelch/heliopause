using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal void SowMeadow(bool enabled)
        {
            MeadowPair.Arrived=enabled;
            foreach(var patch in layers[3].patches) patch.refill=true;
            Refresh(false);
        }

        internal List<Knotbloom.Flower> Blooms(double epoch)
        {
            var all=new List<Knotbloom.Flower>();
            var patch=new Knotbloom.Patch();
            foreach(var bed in layers[3].patches)
            {
                if(bed.count==0) continue;
                Flowers(bed.x,bed.z,epoch,patch);
                all.AddRange(patch.Flowers);
            }
            return all;
        }

        // Open ground among the flowers, away from everything taller than the sedge.
        internal (double east,double north) Clearing(double east,double north,List<Knotbloom.Flower> blooms)
        {
            var tall=new List<(double e,double n,float room)>();
            for(int species=0;species<layers.Length;species++)
            {
                if(species==3) continue;
                foreach(var patch in layers[species].patches)
                    for(int i=0;i<patch.count;i++)
                    {
                        double e=patch.x*(double)layers[species].side+patch.plants[i].root.x,n=patch.z*(double)layers[species].side+patch.plants[i].root.z;
                        if(Math.Abs(e-east)<20 && Math.Abs(n-north)<20) tall.Add((e,n,species==0?5:species<3?1.6f:.9f));
                    }
            }
            float best=float.MinValue;
            var found=(east,north);
            for(int i=-60;i<=60;i++)
            for(int j=-60;j<=60;j++)
            {
                double e=east+.2*i,n=north+.2*j;
                if(OceanWorld.OverlapsRock(e,n,.6f)) continue;
                float score=0;
                foreach(var p in tall) score-=2*Mathf.Max(0,p.room-(float)Math.Sqrt((p.e-e)*(p.e-e)+(p.n-n)*(p.n-n)));
                foreach(var f in blooms)
                {
                    double far=Math.Sqrt((f.east-e)*(f.east-e)+(f.north-n)*(f.north-n));
                    score+=far<.3?-.3f:far<.9?.25f:0;
                }
                if(score>best) (best,found)=(score,(e,n));
            }
            Debug.Log($"LOOK foldray clearing {best:F2} at {found}, {tall.Count} tall plants, {blooms.Count} flowers");
            return found;
        }

        internal void MeadowFrame() => Refresh(true,game.eyes);

        internal Knotbloom.Flower CheckMeadow(RunChecks.Planting t)
        {
            static void Check(bool ok,string reason)
            {
                if(!ok) throw new InvalidOperationException("Knotbloom "+reason);
            }
            bool Site(uint site,int planet=0,string biome="Meadow",float mean=4,float soil=.5f,float trees=.1f,float pocket=.48f)
                => Knotbloom.Site(planet,biome,mean,soil,trees,pocket,site);
            uint chosen=0;
            int count=0;
            for(uint i=1;i<=10000;i++) if(Site(i)) { chosen=i; count++; }
            Check(count>1900 && count<2100,"frequency "+count);
            Check(!Site(chosen,planet:2) && !Site(chosen,biome:"Heath") && !Site(chosen,mean:3) &&
                !Site(chosen,soil:.4f) && !Site(chosen,trees:.30f) && !Site(chosen,pocket:.61f),"habitat");
            Check(Knotbloom.Opening(-.15f,12)==0 && Knotbloom.Opening(0,4)==0 && Knotbloom.Opening(0,10)==1,"hours");
            int planted=ShootAt(t.Plug.Bed,out var bed);
            Check(planted>=0 && bed.plants[planted].transplanted && !bed.plants[planted].bloom,"old bed");
            var host=new Knotbloom.Patch();
            var guest=new Knotbloom.Patch();
            double now=BinarySystem.Time;
            int x=0,z=0,total=0;
            float best=float.MinValue;
            Knotbloom.Flower centre=default;
            foreach(var patch in layers[3].patches)
            {
                if(patch.count==0) continue;
                Flowers(patch.x,patch.z,now,host);
                total+=host.Flowers.Count;
                if(host.Opening<.5f || host.Flowers.Count<2) continue;
                foreach(var f in host.Flowers)
                {
                    double dx=f.east-t.east,dz=f.north-t.north;
                    if(dx*dx+dz*dz>225) continue;
                    int neighbours=0;
                    foreach(var g in host.Flowers)
                        if(Math.Abs(g.east-f.east)<1 && Math.Abs(g.north-f.north)<1) neighbours++;
                    float score=neighbours+f.scale;
                    if(score<=best) continue;
                    (centre,x,z,best)=(f,patch.x,patch.z,score);
                }
            }
            Debug.Log($"LOOK meadow {total} flowers, {count}/10000 eligible sites, best {best}, patch {x},{z}");
            Check(centre.family!=0,"no open patch");
            Check(!WildTuft((x,z,centre.site),out _),"flower counted as wild sedge");
            Flowers(x,z,now,host);
            SowMeadow(false);
            Flowers(x,z,now,guest);
            Check(!Site(chosen) && guest.Flowers.Count==0,"switch");
            SowMeadow(true);
            Flowers(x,z,now,guest);
            Check(host.Key==guest.Key && host.Round==guest.Round && host.Flowers.Count==guest.Flowers.Count &&
                host.Opening==guest.Opening && host.NectarMg==guest.NectarMg && host.PollenMg==guest.PollenMg,"rebuild");
            uint a=0,b=0;
            for(int i=0;i<host.Flowers.Count;i++)
            {
                Check(host.Flowers[i].Equals(guest.Flowers[i]) && !host.Flowers[i].seed,"unvisited");
                Check(host.Visit(i,now,ref a) && guest.Visit(i,now,ref b) && a==b &&
                    host.Flowers[i].seed==(i>0) && host.Flowers[i].Equals(guest.Flowers[i]),"pollen");
            }
            Check(!host.Visit(0,now,ref a) && host.NectarMg==0 && host.PollenMg==0,"empty store");
            var day=FlowerDay(x,z,now);
            double night=now+day.Sunset+day.Length*.25;
            Flowers(x,z,night,guest);
            Check(guest.Opening==0 && !guest.Visit(0,night,ref b),"night");
            Debug.Log("LOOK meadow checks passed");
            return centre;
        }
    }
}
