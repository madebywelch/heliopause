using UnityEngine;
using static UnityEngine.Mathf;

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

        // One circuit between rests. Sample the sky at the middle of the
        // outing so a closing strip never moves across the peat in its sleep.
        internal FaunaContact Thatchcurl(int slot,Vector3 ring,int member,double now)
        {
            uint id=FloraLineage.Branch(Seed,slot*3+member);
            double clock=now+32*OceanWorld.Hash(id);
            float t=(float)(clock-32*System.Math.Floor(clock/32));
            double r=OceanWorld.RadiusOf(Lumen);
            var sun=SolarSystem.Surface(Lumen,(East+ring.x)/r,(North+ring.z)/r,Height+ring.y,now-t+16);
            bool outFeeding=sun.Direction.y is >.21f and <.84f && sun.Visibility>.95f;
            var (x,z)=member switch { 0=>(4,0),1=>(-3,3),_=>(-2,-4) };
            var bed=HearthRelics.Bed(this,slot,ring,x,z,out var normal);
            var right=Vector3.Cross(normal,Vector3.forward).normalized;
            var forward=Vector3.Cross(right,normal);
            const float radius=.10f, lap=18, speed=2*PI*radius/lap;
            float travel=outFeeding?Clamp(t-2,0,lap):0;
            float angle=2*PI*(travel/lap+Draw(400+slot*3+member));
            var p=bed+radius*(Sin(angle)*right+Cos(angle)*forward);
            var a=new FaunaContact {
                Species=FaunaKinds.Thatchcurl,Id=id,Scale=1,Maturity=1,Vitality=1,
                Position=p,Normal=normal,Up=Vector3.up,East=East+p.x,North=North+p.z,
                Forward=Cos(angle)*right-Sin(angle)*forward,Travel=Vector2.up,
                Rest=outFeeding?1-Clamp01(Min(t,29-t)/2):1,
                Graze=outFeeding?SmoothStep(0,1,Min(t-20,27-t)):0,ActAge=Max(0,t-20),
                Speed=outFeeding && t>=2 && t<20?speed:0
            };
            a.Phase=2*PI*travel*FaunaModels.Pace(a)/a.Stride;
            return a;
        }
    }

    internal sealed partial class HearthField
    {
        internal void DrawThatchcurls(FaunaModels models,double now)
        {
            var eye=game.eyes.transform.position;
            for(int i=0;i<Active;i++)
            {
                var h=homes[i];
                if(h.distance>80) continue;
                var site=h.site;
                for(int slot=0;slot<4;slot++)
                {
                    if(!site.Relic(slot,out var ring) || (h.root+h.inverse*ring-eye).sqrMagnitude>20*20) continue;
                    double sample=System.Math.Floor(now/60)*60;
                    if(h.census[slot].time!=sample)
                        h.census[slot]=(sample,site.Thatchcurls(slot,sample));
                    for(int j=0;j<h.census[slot].count;j++)
                    {
                        var a=site.Thatchcurl(slot,ring,j,now);
                        a.Position=h.root+h.inverse*a.Position;
                        a.Normal=h.inverse*a.Normal;
                        a.Forward=h.inverse*a.Forward;
                        a.Up=h.inverse*a.Up;
                        // Append after the keepers so hearth interaction still reads only them.
                        contacts[Count+curlCount++]=new Contact {
                            Id=a.Id,HomeSeed=site.Seed,Name=a.Name,East=a.East,North=a.North,Forward=a.Forward,Speed=a.Speed,
                            Position=a.Position+a.Normal*FaunaModels.Build(a.Species).Chest.y,
                            ThatchcurlActivity=a.Rest>=.5f?"UNDER THATCH":a.Graze>.5f?"SCRAPING":
                                a.Speed>0?"WALKING":"AT EASE"
                        };
                        models.Draw(in a,true);
                    }
                }
            }
        }
    }
}
