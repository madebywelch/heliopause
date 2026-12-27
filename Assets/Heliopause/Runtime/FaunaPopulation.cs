using System;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public enum FaunaAge { Juvenile, Adolescent, Adult, Elder }
    public enum FaunaRole { Leader, Sentinel, Forager, Dependent, Hunter }

    // Families belong to a pasture. The ecology clock advances their ages
    // even when no player or terrain tile is resident there.
    public static class FaunaPopulation
    {
        public const int Riftstalker=4, MaxFamily=7;
        public const float YearSeconds=900;
        public static int BodyPlan(int species) => species==Riftstalker?1:OceanWorld.Biome(species);

        // Two adults and a variable brood. Counts peak at four and five.
        public static int FamilySize(uint group) =>
            2+(int)(3*Herd.Vigilance(group^0x9b0e5c41u))+(int)(4*Herd.Vigilance(group^0x06da9077u));

        // A productive stand supports up to two additional family members.
        internal static int FamilySize(uint group,float richness) =>
            Min(MaxFamily,FamilySize(group)+(int)(2.0*Clamp01(richness)+Herd.Vigilance(group^0x073ab51du)));

        internal static int Grazer(uint group,in Habitat site)
        {
            int species=site.Animal((group>>8)*(1f/16777216));
            // Wet lowlands can support Tidecrowns even at a meadow boundary.
            if(species==0 && Herd.Vigilance(group^0x80173f3bu)<site.Wetland*site.Richness) return 2;
            return species;
        }

        internal static uint Identity(uint group,int slot)
        {
            uint id=unchecked(group+0x9e3779b9u*(uint)slot);
            return id==0?1:id;
        }

        internal static FaunaRole Role(in FaunaContact p)
        {
            if(p.Predator) return FaunaRole.Hunter;
            if(p.Age is FaunaAge.Juvenile or FaunaAge.Adolescent) return FaunaRole.Dependent;
            return p.Sentinel?FaunaRole.Sentinel:p.Rank==0?FaunaRole.Leader:FaunaRole.Forager;
        }

        // Each place in a family has a seeded starting age and generation
        // length. New generations never reuse a killed animal's identity.
        public static bool Profile(ref FaunaContact p,double elapsedSeconds)
        {
            if((uint)p.Species>Riftstalker || (uint)p.Rank>=(p.Predator?1:MaxFamily) ||
                !(elapsedSeconds is >=0 and <=1e10)) return false;
            uint id=Identity(p.Herd,p.Rank);
            float roll=Herd.Vigilance(id^0x196e8cafu);
            float life=p.Species switch { 0=>15,1=>13,2=>18,3=>16,_=>12 };
            p.LifespanYears=life*(.86f+.28f*Herd.Vigilance(id^0x478ae235u));
            float maturity=p.LifespanYears*.18f;
            bool established=p.Predator || p.Rank<2;
            float initial=established?p.LifespanYears*(.23f+(p.Predator?.67f:.43f)*roll):
                p.Rank switch
                {
                    2=>maturity*(.04f+.32f*roll),
                    3=>maturity*(.42f+.54f*roll),
                    4=>p.LifespanYears*(.72f+.24f*roll),
                    _=>p.LifespanYears*(.04f+.89f*roll)
                };
            double age=initial+elapsedSeconds/YearSeconds;
            if(age>=p.LifespanYears)
            {
                // Leave a vacant interval before immigration or a new birth.
                // Founding pairs and solitary hunters arrive fully grown.
                float arrival=established?maturity*1.15f:0;
                double period=p.LifespanYears-arrival+.22;
                double since=age-p.LifespanYears;
                uint generation=1+(uint)(since/period);
                age=arrival+since%period-.22;
                if(age<arrival) return false;
                id=unchecked(id+generation*0x6b4ca987u);
                if(id==0) id=1;
            }
            p.Id=id;
            p.Born=elapsedSeconds-YearSeconds*age;
            float family=Herd.Vigilance(p.Herd^0xcb784d9bu);
            float frame=Herd.Vigilance(id^0x9c0983bdu);
            p.FullScale=p.Predator?1.02f+.15f*frame:.83f+.12f*family+.14f*frame;
            p.Boldness=.27f*Herd.Vigilance(p.Herd^0x8cc64327u)+.73f*Herd.Vigilance(id^0xa458f171u);
            p.FamilySize=p.Predator?1:FamilySize(p.Herd);
            p.Sentinel=!p.Predator && p.Rank==1;
            return Grow(ref p,elapsedSeconds);
        }

        internal static bool Grow(ref FaunaContact p,double now)
        {
            p.AgeYears=(float)Math.Max(0,(now-p.Born)/YearSeconds);
            float fraction=p.AgeYears/p.LifespanYears;
            float maturity=Clamp01(fraction/.18f);
            p.Age=fraction>=.76f?FaunaAge.Elder:maturity>=1?FaunaAge.Adult:
                maturity>=.40f?FaunaAge.Adolescent:FaunaAge.Juvenile;
            p.Maturity=maturity;
            float growth=1-(1-maturity)*(1-maturity);
            float decline=SmoothStep(0,1,InverseLerp(.76f,1,fraction));
            p.Scale=p.FullScale*(.50f+.5f*growth-.046f*decline);
            p.Vitality=.56f+.44f*growth-.46f*decline;
            p.PaceFactor=.84f+.15f*growth+.05f*p.Boldness-.15f*decline;
            p.Role=Role(in p);
            return fraction<1;
        }
    }

    public sealed partial class FaunaField
    {
        // Leave space for two solitary hunters on a dense grazing ground.
        const int MaxHunters=2;
        const int GrazerLimit=Capacity-MaxHunters;

        bool CanSpawn(in FaunaContact p)
        {
            if(WasKilled(p.Id)) return false;
            for(int i=0;i<Count;i++)
                if(animals[i].pose.Id==p.Id) return false;
            for(int i=0;i<departures;i++)
                if(departed[i].id==p.Id) return false;
            return true;
        }

        void Census(uint group)
        {
            int size=0;
            for(int i=0;i<Count;i++)
                if(animals[i].pose.Herd==group) size++;
            for(int i=0;i<Count;i++)
                if(animals[i].pose.Herd==group) animals[i].pose.FamilySize=size;
        }

        void Introduce(FaunaContact p,double x,double z,float y,Vector3 up,float heading)
        {
            var member=Herd.Family(p.Herd,p.Species,p.Rank);
            member.vigilance=.65f*member.vigilance+.35f*(1-p.Boldness);
            var feet=animals[Count].feet;
            Array.Clear(feet.anchors,0,feet.anchors.Length);
            Array.Clear(feet.offsets,0,feet.offsets.Length);
            var trail=animals[Count].trail;
            trail.Clear();
            trail.duration=trail.attempt=0;
            p.East=x;
            p.North=z;
            p.Phase=Herd.Vigilance(p.Id^0x44a72eabu)*Tau;
            p.Direction=Bearing(heading);
            p.Travel=Vector2.up;
            p.Scuffs=feet.offsets;
            animals[Count++]=new Animal {
                pose=p,homeX=x,homeZ=z,ground=y,slope=up,heading=heading,
                member=member,trail=trail,feet=feet
            };
            Census(p.Herd);
        }

        // Young shelter between the adults. Extra members stand on either
        // flank. Rotate the whole group as one to avoid a world-axis grid.
        static Vector2 FormationOffset(int slot,Vector2 forward)
        {
            Vector2 local=slot switch {
                0=>new(-5.4f,0), 1=>new(0,4.2f), 2=>new(.5f,-1.4f),
                3=>new(5.6f,1.8f), 4=>new(-3.7f,-5.2f), 5=>new(6,-4.5f),
                _=>new(-9.8f,4.3f)
            };
            return Across(forward)*local.x+forward*local.y;
        }

        // Compare three neighbouring stands against the seeded site. Use the
        // unbroken terrain for productivity so an impact cannot change a
        // family's species. Individual feet still need live support.
        const float PastureRadius=22;
        internal static Habitat Pasture(uint group,bool home,ref double x,ref double z)
        {
            static Habitat Site(double e,double n) => Habitat.Sample(e,n,IntactHeight(e,n),Vector3.up);
            var best=Site(x,z);
            if(home || Biome(World)!=0) return best;
            double cx=x,cz=z;
            float phase=Tau*Herd.Vigilance(group^0x79fa3581u);
            for(int i=0;i<3;i++)
            {
                var offset=Bearing(phase+i*(Tau/3))*PastureRadius;
                var candidate=Site(cx+offset.x,cz+offset.y);
                if(candidate.Richness<=Mathf.Max(.2f,best.Richness)) continue;
                best=candidate;
                x=cx+offset.x;
                z=cz+offset.y;
            }
            return best;
        }

        // Revisit one fixed patch each tick. No camera-relative spawn points.
        // Failed slots can retry when their terrain or forage streams in.
        void Populate(int i,int j)
        {
            if(Count>=Capacity) return;
            uint group=SiteSeed(world,i,j)^0xb3ed46afu;
            uint state=group|1;
            double cx=i*(double)Side+76*(Sample(ref state)-.5f);
            double cz=j*(double)Side+76*(Sample(ref state)-.5f);
            var site=LandingSite.Host;
            bool home=world==0 && site.Valid && i==(int)Math.Floor(site.East/Side+.5) &&
                j==(int)Math.Floor(site.North/Side+.5);
            if(home)
            {
                cx=site.East+1+3*Sample(ref state);
                cz=site.North+21+2*Sample(ref state);
            }
            const float searchRadius=Range+16+PastureRadius;
            if(DistanceSq(cx-eyeX,cz-eyeZ)>searchRadius*searchRadius) return;
            int family=0,hunters=0;
            for(int k=0;k<Count;k++)
            {
                ref var p=ref animals[k].pose;
                if(p.Herd==group) family++;
                if(p.Predator) hunters++;
            }
            var habitat=Pasture(group,home,ref cx,ref cz);
            if(DistanceSq(cx-eyeX,cz-eyeZ)>(Range+16)*(Range+16)) return;
            int size=FaunaPopulation.FamilySize(group,habitat.Richness);
            if(home) size=Mathf.Clamp(size,3,6);
            if(family<size && Count-hunters<GrazerLimit)
            {
                int species=FaunaPopulation.Grazer(group,in habitat);
                var forward=home?Vector2.up:Bearing(Sample(ref state)*Tau);
                for(int slot=0;slot<size && Count-hunters<GrazerLimit;slot++)
                {
                    var p=new FaunaContact{Herd=group,Rank=slot,Species=species};
                    if(!FaunaPopulation.Profile(ref p,game.EcologyTime) || !CanSpawn(in p)) continue;
                    var offset=FormationOffset(slot,forward);
                    uint rng=p.Id;
                    for(int trial=0;trial<9;trial++)
                    {
                        float spread=1+trial*3;
                        double x=cx+offset.x+spread*(Sample(ref rng)-.5f);
                        double z=cz+offset.y+spread*(Sample(ref rng)-.5f);
                        if(DistanceSq(x-eyeX,z-eyeZ)>Range*Range || Occupied(x,z,p.Id,4) ||
                            !Support(x,z,out float y,out var normal) || Blocked(x,z,y,p.Scale)) continue;
                        var food=Habitat.Sample(x,z,y,normal);
                        if(food.Wind>.68f || y>72 || (p.BodyPlan==0
                            ? food.Grass<.19f || food.Moisture<.44f
                            : food.Soil<.22f && food.Cracks<.46f)) continue;
                        Introduce(p,x,z,y,normal,(Sample(ref rng)-.5f)*Tau);
                        family++;
                        break;
                    }
                }
            }
            // A second hunter requires several families and its own territory.
            // None waits beside a fresh landing. One may still wander over from next door.
            if(!home && family>=3 && hunters<MaxHunters && (hunters==0 || Count-hunters>=16) &&
                Herd.Vigilance(group^0x2a9fec19u)<.42f)
                Territory(group,cx,cz);
        }

        void Territory(uint group,double cx,double cz)
        {
            var p=new FaunaContact { Herd=group^0x6d832cb5u, Species=FaunaPopulation.Riftstalker };
            if(!FaunaPopulation.Profile(ref p,game.EcologyTime) || !CanSpawn(in p)) return;
            for(int i=0;i<Count;i++)
            {
                ref var other=ref animals[i].pose;
                if(other.Predator && DistanceSq(cx-other.East,cz-other.North)<128*128) return;
            }
            // A hunter rests in cover on the edge of a populated pasture.
            // A golden-angle search also finds usable ground near shorelines.
            float angle=Tau*Herd.Vigilance(p.Id);
            uint rng=p.Id;
            float best=0,ground=0;
            double east=0,north=0;
            Vector3 up=default;
            for(int i=0;i<16;i++)
            {
                var offset=Bearing(angle+i*2.399963f)*(46+12*Sample(ref rng));
                double x=cx+offset.x,z=cz+offset.y;
                if(DistanceSq(x-eyeX,z-eyeZ)>Range*Range || Occupied(x,z,p.Id,24) ||
                    !Support(x,z,out float y,out var normal) || Blocked(x,z,y,p.Scale) ||
                    Relative(x,z,y).sqrMagnitude<32*32) continue;
                var cover=Habitat.Sample(x,z,y,normal);
                float score=.62f*cover.Grass+.25f*cover.Soil+.13f*(1-cover.Wind);
                if(score<=best) continue;
                best=score;
                east=x;
                north=z;
                ground=y;
                up=normal;
            }
            if(best>0)
                Introduce(p,east,north,ground,up,Mathf.Atan2((float)(cx-east),(float)(cz-north)));
        }
    }
}
