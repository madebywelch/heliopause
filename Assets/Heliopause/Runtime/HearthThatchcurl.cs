using UnityEngine;

namespace Heliopause
{
    internal sealed partial class HearthRange
    {
        // Only the old peat rings. The family at the origin and the unfinished
        // heap in slot four never enter the survey, even when both are cold.
        internal int Thatchcurls(int slot,double epoch)
        {
            if((uint)slot>=4 || !Relic(slot,out var ring)) return 0;
            double east=East+ring.x,north=North+ring.z;
            float ground=Height+ring.y;
            double globe=OceanWorld.RadiusOf(Lumen);
            var day=WorldClimate.DayAt(Lumen,east/globe,north/globe,ground,epoch);
            // Use the full equatorial night drop as a lower bound at every
            // latitude. No insulation or fermentation credit for dead thatch.
            float low=day.Mean-PlantLine.Night(Lumen);
            float mean=WorldClimate.Zone(Lumen,east/globe,north/globe,ground).Celsius;
            if(mean<6 || mean>10 || low<=0) return 0;

            var bank=Habitat.Sample(east,north,ground,Vector3.up);
            if(bank.Clearance<=0 || .84f*bank.Moisture<.47f) return 0;

            // Sample the belt of regrowth in HearthRelics. Each sector has
            // its own succession of shoots, even while the tile is unloaded.
            float litter=0;
            for(int i=0;i<8;i++)
            {
                float angle=i*Mathf.PI/4;
                float x=ring.x+5.5f*Mathf.Cos(angle),z=ring.z+5.5f*Mathf.Sin(angle);
                var up=new Vector3(Ground(x-1,z)-Ground(x+1,z),2,Ground(x,z-1)-Ground(x,z+1)).normalized;
                var bed=Habitat.Sample(East+x,North+z,Height+Ground(x,z),up);
                // FloraLife's driest case, with neither rain nor canopy retention.
                float water=.84f*bed.Moisture;
                if(!bed.Suitable(3) || bed.Clearance<=0 || water<.47f) continue;
                uint patch=FloraLineage.Branch(Seed,slot*8+i);
                var line=FloraLineage.For(Lumen,3,bed.Variety);
                var shoot=FloraEcology.At(line,patch,day.Height/Mathf.PI,water,bed.Soil,epoch);
                litter+=bed.Grass*shoot.Litter;
            }
            // Reserve roughly two mature sectors of leaf fall per animal.
            return Mathf.Min(3,Mathf.FloorToInt(litter/.35f));
        }
    }
}
