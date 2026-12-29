using System;
using System.Collections.Generic;

namespace Heliopause
{
    public readonly partial struct LandingSite
    {
        // The herds stay where they belong, so the ship comes to them. Of the best
        // clearings, take the one with the most life in sight and walking distance. If none has
        // any, look for a clearing beside the herds that were found on the way.
        const int Listed=12,Steps=72;
        const float Horizon=1200,Sight=400,Close=60,Walk=250,Enough=.8f;
        static readonly (LandingSite site,float score)[] list=new (LandingSite,float)[Listed];

        // From beside the ship, can the herd be seen over the ground and past the woods?
        static bool Open(in LandingSite site,double east,double north)
        {
            const int Looks=12;
            double z=LifeLand.Nearest(north,site.North)-site.North;
            float from=OceanWorld.IntactHeight(site.East,site.North)+2,to=OceanWorld.IntactHeight(east,north)+1.3f;
            for(int i=1;i<Looks;i++)
            {
                float t=i/(float)Looks;
                LifeLand.Sample(site.East+(east-site.East)*t,site.North+z*t,out var g);
                if(g.Height>from+(to-from)*t || g.Canopy>.25f) return false;
            }
            return true;
        }

        static readonly List<(double east,double north)> found=new();
        static int Lattice(double metres) => (int)Math.Round(metres/OceanWorld.Spacing)*OceanWorld.Spacing;

        static void Shortlist(in LandingSite site,float score)
        {
            int last=Listed-1;
            if(score<=list[last].score && list[last].site.Valid) return;
            while(last>0 && (!list[last-1].site.Valid || list[last-1].score<score)) list[last]=list[--last];
            list[last]=(site,score);
        }

        // Every crew member works this out alone, so ask for the herds of the first
        // day, whatever the hour.
        static LandingSite NearLife(LandingSite chosen,uint session)
        {
            if(OceanWorld.World!=0) { Array.Clear(list,0,Listed); return chosen; }
            chosen=Beside(chosen,session);
            // The herds that are really there should stand about when the door opens.
            LifeAtlas.Survey(LifeAtlas.DemeAt(chosen.East,chosen.North));
            return chosen;
        }

        // Who stands in the open and can be watched from the ship. A Ferndiver pair hides in
        // the wood and a Riftstalker is no company.
        static bool Shown(int species) => species is not (FaunaKinds.Riftstalker or FaunaKinds.Ferndiver) && LifeNiche.Embodied(species);

        // How good the company is in the square of a clearing, one for a whole herd close by
        // and in the open. Every herd of the square is noted in found.
        static float Company(in LandingSite site)
        {
            uint deme=LifeAtlas.DemeAt(site.East,site.North);
            LifeAtlas.Survey(deme);
            float value=0,others=0;
            foreach(var h in LifeAtlas.Herds(deme))
            {
                if(!Shown(h.species) || !LifeScript.Where(h,0,out var plan)) continue;
                double x=plan.East-site.East,z=LifeLand.Nearest(plan.North,site.North)-site.North;
                float far=(float)Math.Sqrt(x*x+z*z);
                found.Add((plan.East,plan.North));
                if(far>Horizon) continue;
                float fit=far<Close?.3f:far<=Walk?1:far<=Sight?1-.6f*(far-Walk)/(Sight-Walk):.25f*(Horizon-far)/(Horizon-Sight);
                if(far<=Sight && !Open(in site,plan.East,plan.North)) fit*=.4f;
                fit*=Math.Min(1,h.seats/12f);
                others+=.1f*fit;
                value=Math.Max(value,fit);
            }
            return value+others;
        }

        // A clearing round a herd from which it can be seen. Each session begins its
        // search on another side. On a coast the ship wants its view as well.
        static bool Meadow((double east,double north) herd,bool coast,uint session,out LandingSite chosen)
        {
            chosen=default;
            uint first=OceanWorld.SiteSeed(OceanWorld.World,unchecked((int)session),53)%Steps;
            for(int i=0;i<Steps;i++)
            {
                int k=(int)((first+i*29)%Steps);
                double a=k*2.399963,r=Close+30+(Walk-Close-50)*k/Steps;
                int x=Lattice(herd.east+r*Math.Sin(a)),z=Lattice(herd.north+r*Math.Cos(a));
                if(!Appraise(x,z,out var site,out _) || !Open(in site,herd.east,herd.north)) continue;
                if(coast)
                {
                    Outlook(x,z,OceanWorld.Height(x,z),out bool good);
                    if(!good) continue;
                }
                chosen=site;
                return true;
            }
            return false;
        }

        static LandingSite Beside(LandingSite chosen,uint session)
        {
            float best=0;
            found.Clear();
            for(int i=0;i<Listed && list[i].site.Valid;i++)
            {
                var site=list[i].site;
                float value=Company(in site);
                // The first clearing with a whole herd close by is good enough, and
                // after a few of them one with a herd in walking distance.
                if(value>best+.02f) (best,chosen)=(value,site);
                if(best>=(i<4?.95f:Enough)) break;
            }
            Array.Clear(list,0,Listed);
            for(int i=0;i<found.Count && best<Enough;i++)
                if(Meadow(found[i],false,session,out var site)) (best,chosen)=(1,site);
            return chosen;
        }
    }
}
