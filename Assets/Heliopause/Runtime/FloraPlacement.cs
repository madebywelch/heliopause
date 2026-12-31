using System;
using UnityEngine;
using Change=Heliopause.CrewPlants.Change;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        const int Ribbon=0, Flower=1, YoungNut=2;
        internal static readonly int[] PlantChoices={Ribbon,Flower,YoungNut};
        internal static string PlantName(int species) => species switch {
            Ribbon=>"Ribbon Sedge", Flower=>"Knotbloom", YoungNut=>"Keepnut", _=>null
        };

        internal static Vector3 PlantSize(int species) => species switch {
            Ribbon=>new(.36f,.4f,.36f), Flower=>new(.4f,.55f,.4f),
            YoungNut=>new(.5f,Keepnut.Height(0),.5f), _=>Vector3.zero
        };

        // Removal leaves holes. A case in a glove or on a deck must keep its ID.
        static int FreePlantCase(FloraHistory history)
        {
            Span<bool> used=stackalloc bool[MaxSedges+1];
            used.Clear();
            foreach(var plug in history.sedges.Values) used[plug.caseId]=true;
            for(int i=1;i<=MaxSedges;i++) if(!used[i]) return i;
            return 0;
        }

        bool PlantGuest => game.Crew is {Active:true,IsHost:false};

        internal string PlantSite(int species,Place point,out string warning) =>
            PlantSite(species,point,out warning,out _);

        internal string PlantSite(int species,Place point,out string warning,out Place bed) =>
            PlantBed(species,point,out warning,out bed,out _);

        string PlantBed(int species,Place point,out string warning,out Place bed,out Change plug)
        {
            warning=null;
            bed=point;
            plug=default;
            if(PlantGuest) return "Only the host can place plants";
            if(point.World!=0 || world!=0) return "Grows only on Vesper";
            if(!Foraging || !forest || game.InOrbit) return "Move closer to the ground";
            if(PlantName(species)==null || species==Flower && !MeadowPair.Arrived ||
                species==YoungNut && !KeepnutPair.Arrived) return "Plant unavailable";
            if(sedges.Count>=MaxSedges) return "No more room for transplants";
            if(game.Drill.Barren(0,point.East,point.North)) return "Nothing grows on oil";

            bool shrub=species==YoungNut;
            var start=new Change {kind=Change.Sedge,seed=seed,bloom=species==Flower,
                site=Change.PlacedTag+(shrub?Change.ShrubTag:0),clipped=1,size=1};
            plug=AimPlug(point.East,point.North,true,start,shrub);
            if(plug.kind!=Change.Sedge) return "Look for open ground nearby";
            string reading=BedReading(plug.Bed,out plug.suitable);
            SedgePoint(plug.Bed,out double e,out double n);
            if(reading==null || !CachedFloor(e,n,out float y,out _)) return "Move closer to the ground";
            bed=new Place(0,e,n,y);
            if(!plug.suitable) warning=plug.Name+" "+reading;
            return null;
        }

        internal string PlacePlant(int species,Place point,float headingDegreesFromNorth,out uint key)
        {
            key=0;
            string reason=PlantBed(species,point,out _,out _,out var plug);
            if(reason!=null) return reason;
            if(!float.IsFinite(headingDegreesFromNorth)) return "Choose a facing";
            do key=(uint)Guid.NewGuid().GetHashCode(); while(key==0 || FindPlant(key,out _));
            plug.x=(int)key;
            plug.z=Mathf.RoundToInt(Mathf.Repeat(headingDegreesFromNorth,360))%360;
            plug.caseId=FreePlantCase(history);
            plug.line=(plug.Shrub?1:3)*LinesPerSpecies+(int)(key%LinesPerSpecies);
            plug.carrier=-2; // Soil pressed. Rooting or wilting starts now.
            plug.time=game.EcologyTime;
            plug.revision=1;
            if(plug.Shrub)
            {
                var initial=FloraEcology.At(in lines[plug.line],plug.Lineage,1,0,0);
                plug.bitten=(1.03-initial.Age)*initial.LifetimeSeconds;
            }
            PutSedge(plug,live:true);
            game.Crew?.Get<CrewPlants>()?.PublishPlant(plug);
            return null;
        }

        bool FindPlant(uint key,out Change plant)
        {
            foreach(var plug in sedges.Values)
                if(plug.Placed && (uint)plug.x==key) { plant=plug; return true; }
            plant=default;
            return false;
        }

        internal string RemovePlant(uint key)
        {
            if(PlantGuest) return "Only the host can remove plants";
            if(!FindPlant(key,out var plug)) return "Plant already gone";
            if(plug.OffGround) return "Set the plant down first";
            plug.removed=true;
            ErasePlant(plug);
            game.Crew?.Get<CrewPlants>()?.PublishPlant(plug);
            return null;
        }

        internal void ErasePlant(Change message)
        {
            if(!message.Placed || !sedges.TryGetValue(message.Donor,out var plug) ||
                plug.OffGround || plug.revision>message.revision) return;
            sedges.Remove(plug.Donor);
            Beds(plug.Bed).Remove(plug.Bed);
            DisturbSedge(plug.Bed);
        }

        internal uint PlacedPlantAt(Ray ray,float distanceToObstruction)
        {
            if(PlantGuest || world!=0 || !Foraging || !forest || game.InOrbit) return 0;
            var local=new Ray(game.Rotation*ray.origin,game.Rotation*ray.direction);
            uint key=0;
            foreach(var plug in sedges.Values)
            {
                if(!plug.Placed || plug.OffGround) continue;
                int index=ShootAt(plug.Bed,out var patch);
                if(index<0) continue;
                ref var plant=ref patch.plants[index];
                if(!plant.transplanted || plant.buried) continue;
                SedgePoint(plug.Bed,out double e,out double n);
                var root=new Vector3((float)(e-east),plant.ground-height,(float)(n-north));
                var size=PlantSize(plug.Shrub?YoungNut:plug.bloom?Flower:Ribbon);
                if(plug.Shrub) size*=Mathf.Max(1,plant.scale*Keepnut.Height(Keepnut.Grown)/size.y);
                var bounds=new Bounds(root+Vector3.up*(size.y*.5f),size);
                if(!bounds.IntersectRay(local,out float distance) || distance>distanceToObstruction) continue;
                distanceToObstruction=distance;
                key=(uint)plug.x;
            }
            return key;
        }
    }
}
