using System;
using UnityEngine;
using static Heliopause.FaunaKinds;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        static readonly int[] choices={Reedhart,Frostback,Riftstalker,Ledgehorn,Ferndiver,Lowmane};
        internal static ReadOnlySpan<int> AnimalChoices => choices;
        internal static string AnimalName(int species) => FaunaModels.Build(species).Name;

        internal static Vector3 AnimalSize(int species)
        {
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
            if(Count>=Capacity) return "Too many animals nearby";
            if(frameSeconds>1f/30) return "Below 30 frames per second. Wait or remove an animal";
            double x=point.East,z=LifeLand.Nearest(point.North,eyeZ);
            if(Away(x,z)>ActShy || !TryFloor(x,z,out float y)) return "Choose nearby ground";
            if(y+OpenOcean.Draft<Waterline(x,z)) return "Choose dry ground";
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
            return key;
        }

        internal string RemoveAnimal(uint key)
        {
            if(GuestPlacing) return "Only the host can remove animals";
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
}
