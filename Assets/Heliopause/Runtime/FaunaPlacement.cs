using System;
using UnityEngine;
using static Heliopause.FaunaKinds;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        static readonly int[] choices={Reedhart,Frostback,Riftstalker,Ledgehorn,Ferndiver,Lowmane,Stonepip};
        internal static ReadOnlySpan<int> AnimalChoices => choices;
        internal static string AnimalName(int species) => species==Stonepip?"Stonepip colony":FaunaModels.Build(species).Name;

        internal static Vector3 AnimalSize(int species)
        {
            if(species==Stonepip) return new Vector3(114,.25f,114);
            var b=FaunaModels.Build(species);
            return b.Size*new Vector3(2*b.Girth.x,Mathf.Max(b.Chest.y+b.Girth.y,b.Head.y+b.Cranium.y),
                b.Head.z+b.Cranium.z-b.Chest.z+b.Girth.z);
        }

        const uint PlacedSlot=127;
        uint placementSerial;
        float frameSeconds;
        int measuredFrame=-1;

        // Sample real rendered frames once, even when the field steps several times.
        void MeasureFrame()
        {
            if(measuredFrame==Time.frameCount || Time.timeScale==0 || Time.captureDeltaTime>0) return;
            measuredFrame=Time.frameCount;
            float seconds=Mathf.Min(Time.unscaledDeltaTime,.1f);
            frameSeconds=Mathf.Lerp(frameSeconds,seconds,.05f);
        }

        bool GuestPlacing => game.Crew is {Active:true,IsHost:false};

        internal string AnimalSite(int species,Place point,out string warning)
        {
            warning=null;
            if(GuestPlacing) return "Only the host can place animals";
            if(Array.IndexOf(choices,species)<0) return "Animal unavailable";
            if(world!=World || point.World!=World || game.InOrbit || game.Route.Active || game.Lost)
                return "Choose nearby ground";
            if(!LifeNiche.Native(species,world)) return species==Lowmane?"Only on Lumen":"Only on Vesper";
            if(species!=Stonepip && Count>=Capacity) return "Too many animals nearby";
            if(frameSeconds>1f/30) return "Below 30 frames per second. Wait or remove an animal";
            double x=point.East,z=LifeLand.Nearest(point.North,eyeZ);
            if(Away(x,z)>ActShy || !TryFloor(x,z,out float y)) return "Choose nearby ground";
            if(y+OpenOcean.Draft<Waterline(x,z)) return "Choose dry ground";
            if(species==Stonepip)
            {
                warning="Back away 46 m from the burrows to see them emerge by day";
                if(Blocked(x,z,y,.25f)) return "Needs more room";
                return Colonies.TownSite(x,z);
            }
            if(!Holds(species,x,z,out _,out _)) return "Needs firm footing";
            float size=FaunaModels.Build(species).Size;
            if(Occupied(x,z,0,1.4f*size) || Blocked(x,z,y,size)) return "Needs more room";
            if(LifeLand.Sample(x,z,out var ground) && !LifeNiche.Allowed(species,world,in ground))
                warning="Outside its usual habitat";
            return null;
        }

        internal string PlaceAnimal(int species,Place point,float heading,out uint key)
        {
            key=0;
            string why=AnimalSite(species,point,out _);
            if(why!=null) return why;
            if(!float.IsFinite(heading)) return "Choose a direction";
            double now=LifeClock.Now;
            if(species==Stonepip)
            {
                uint town=(LifeHash.Of(++placementSerial,(uint)now)&~127u)|126u;
                var site=new LifeSite{East=point.East,North=LifeLand.Nearest(point.North,eyeZ),Heading=heading*Mathf.Deg2Rad};
                if(!Colonies.SettleTown(site,town,eyeX,eyeZ)) return "Needs more open ground for burrows";
                key=town;
                return null;
            }
            // Surveyed herds leave slot 127 free. Give each newcomer a
            // separate unscripted band and a real seat the crew can reconstruct.
            for(int attempt=0;attempt<32;attempt++)
            {
                uint group=LifeHash.Of(++placementSerial,(uint)now)|PlacedSlot;
                if(LifeLedger.Of(group)!=null || AlreadyPlaced(group)) continue;
                var p=new FaunaContact{Herd=group,Species=species};
                if(!FaunaPopulation.Profile(ref p,now) || p.Age!=FaunaAge.Adult || Live(p.Id)>=0) continue;
                p.Rank=0;
                p.Sentinel=false;
                p.Role=p.Predator?FaunaRole.Hunter:FaunaRole.Leader;
                Place(p,point.East,LifeLand.Nearest(point.North,eyeZ),heading*Mathf.Deg2Rad);
                key=group;
                return null;
            }
            return "No adult available";
        }

        bool AlreadyPlaced(uint key)
        {
            for(int i=0;i<Count;i++) if(animals[i].pose.Herd==key) return true;
            return false;
        }

        internal uint PlacedAnimalAt(Ray ray,float distanceToObstruction)
        {
            uint key=0;
            for(int i=0;i<Count;i++)
            {
                if(!animals[i].placed) continue;
                ref var p=ref animals[i].pose;
                var b=FaunaModels.Build(p.Species);
                if(p.Forward==Vector3.zero) continue;
                var local=Quaternion.Inverse(Quaternion.LookRotation(p.Forward,p.Normal));
                var aim=new Ray(local*(ray.origin-p.Position),local*ray.direction);
                var body=new Bounds(b.Chest*p.Scale,2*p.Scale*b.Girth);
                if(!body.IntersectRay(aim,out float d) || d>distanceToObstruction) continue;
                distanceToObstruction=d;
                key=p.Herd;
            }
            uint town=colonies?.AimedTown(ray,distanceToObstruction,east,north,height,inverse)??0;
            return town!=0?town:key;
        }

        // Only the host chooses the sites. The ordinary town clock supplies
        // the animals even for a guest who walks into range later.
        internal void FollowTowns(ReadOnlySpan<uint> keys,Span<LifeSite> sites)
        {
            if(world!=0) return;
            var towns=Colonies;
            for(int i=towns.Count-1;i>=0;i--)
            {
                var t=towns[i];
                if(!t.placed) continue;
                if(keys.IndexOf(t.key)<0) towns.RemoveTown(t.key);
                else t.report=Time.unscaledTime;
            }
            for(int i=0;i<keys.Length;i++)
            {
                sites[i].North=LifeLand.Nearest(sites[i].North,eyeZ);
                towns.SettleTown(sites[i],keys[i],eyeX,eyeZ,true);
            }
        }

        internal string RemoveAnimal(uint key)
        {
            if(GuestPlacing) return "Only the host can remove animals";
            if(colonies?.RemoveTown(key)==true) return null;
            for(int i=0;i<Count;i++)
                if(animals[i].placed && animals[i].pose.Herd==key)
                {
                    Detector.Forget(animals[i].pose.Id);
                    Remove(i);
                    return null;
                }
            return "Animal no longer here";
        }
    }

    internal sealed partial class ColonyField
    {
        internal string TownSite(double x,double z)
        {
            if(active>=Towns) return "Two Stonepip colonies already nearby";
            if(!Dry(x,z,out _,out _) || GroundLedger.Disturbed(x,z)) return "Needs undisturbed dry ground";
            for(int i=0;i<active;i++)
                if(Far(towns[i],x,z)<57) return "Too close to another Stonepip colony";
            return null;
        }

        Town spare;

        internal bool SettleTown(in LifeSite site,uint key,double x,double z,bool guest=false)
        {
            // The guest may have surveyed a different pair of wild towns.
            // Give the shared town priority once its ground is loaded.
            bool displaced=active>=Towns;
            if(displaced)
            {
                if(!guest) return false;
                int farthest=-1;
                for(int i=0;i<active;i++)
                {
                    if(towns[i].key==key) return false;
                    if(!towns[i].placed && (farthest<0 || Far(towns[i],x,z)>Far(towns[farthest],x,z))) farthest=i;
                }
                if(farthest<0 || !TryFloor(site.East,site.North,out _)) return false;
                (towns[farthest],towns[active-1])=(towns[active-1],towns[farthest]);
                active--;
                (spare,towns[active])=(towns[active],spare??new Town());
            }
            int before=active;
            Found(site,key,x,z,true);
            if(active==before)
            {
                if(displaced)
                {
                    (spare,towns[active])=(towns[active],spare);
                    active++;
                }
                return false;
            }
            towns[before].report=guest?Time.unscaledTime:float.PositiveInfinity;
            return true;
        }

        internal bool RemoveTown(uint key)
        {
            for(int i=0;i<active;i++)
                if(towns[i].placed && towns[i].key==key)
                {
                    (towns[i],towns[active-1])=(towns[active-1],towns[i]);
                    active--;
                    if(active==0) Silence();
                    return true;
                }
            return false;
        }

        internal uint AimedTown(Ray ray,float limit,double east,double north,float height,Quaternion inverse)
        {
            uint key=0;
            for(int i=0;i<active;i++)
            {
                var t=towns[i];
                if(!t.placed) continue;
                var origin=inverse*new Vector3((float)(t.east-east),-height,(float)(t.north-north));
                void Hit(Vector2 at,float y,float size)
                {
                    var center=origin+inverse*new Vector3(at.x,y,at.y);
                    if(!new Bounds(center,Vector3.one*size).IntersectRay(ray,out float d) || d>limit) return;
                    limit=d;
                    key=t.key;
                }
                for(int h=0;h<t.holes;h++) if(!t.lost[h]) Hit(t.hole[h],t.height[h],.6f);
                for(int j=0;j<t.pips;j++)
                {
                    ref var p=ref t.pip[j];
                    if(p.sink<1) Hit(p.at,p.y+.06f,.3f);
                }
            }
            return key;
        }
    }
}
