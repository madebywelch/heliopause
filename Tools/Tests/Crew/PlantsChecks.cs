using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckPlantPackets()
        {
            var cuts=new CrewPlants.Change[2];
            var wood=new CrewPlants.Change {planet=2,seed=OceanWorld.Seed(2),x=-78,z=56,time=5,
                log=new TreeFall(Vector3.right,Quaternion.identity,1.21f,new Vector3(0,-.2f,3),.7f,2,1){Scale=1.18f}};
            bool Read(CrewPlants.Change grass,bool trailing=false)
            {
                using var stream=new MemoryStream();
                using var writer=new BinaryWriter(stream);
                writer.Write((byte)2);
                wood.Write(writer);
                grass.Write(writer);
                if(trailing) writer.Write((byte)0);
                stream.Position=0;
                using var reader=new BinaryReader(stream);
                return CrewPlants.Decode(reader,cuts)==2;
            }
            var plant=new CrewPlants.Change {planet=0,seed=OceanWorld.Seed(0),kind=3,site=483,x=-2,z=43,
                time=5,clipped=.28f,renewal=1.43f};
            if(!Read(plant) || cuts[0].Key!=wood.Key || cuts[0].log.Scale!=1.18f ||
                cuts[0].log.displacement!=wood.log.displacement || cuts[0].log.limit!=1.21f ||
                cuts[1].site!=483 || cuts[1].clipped!=.28f || Read(plant,true))
                throw new InvalidOperationException("Tree motion and grazing packet round trip");
            var frame=new CrewFrame{World=2,Latitude=wood.x*(64d/7)/OceanWorld.Radius,
                Longitude=wood.z*(64d/7)/OceanWorld.Radius,Rotation=Quaternion.identity};
            if(!wood.Near(frame,frame) || plant.Near(frame,frame) ||
                FloraField.Regrow(3,.28f,.8f,30) is not (>.28f and <1) || FloraField.Regrow(2,.28f,.8f,200)!=1)
                throw new InvalidOperationException("Plant world boundary or deterministic regrowth");
            plant.site=484;
            if(Read(plant)) throw new InvalidOperationException("Invalid lattice address");
            plant.site=1;
            plant.time=double.NaN;
            if(Read(plant)) throw new InvalidOperationException("Non-finite bite time");
            plant.time=1;
            wood.log.Scale=float.PositiveInfinity;
            if(Read(plant)) throw new InvalidOperationException("Non-finite log size");
        }

        IEnumerator CheckPlants()
        {
            var flora=game.weather.GetComponent<FloraField>();
            yield return Sync("plants-ready");
            if(IsHost) Verify(flora.ClipForCrewTest(),"host crops one loaded living root");
            else
            {
                var tree=Array.Find(FindObjectsByType<FloraTrunk>(),t=>t.field==flora && t.shape.enabled);
                Verify(tree ? tree.Strike(Vector3.back,20) : flora.CutDistantTreeForCrewTest(),
                    "guest fells a root in the streamed forest");
            }
            yield return Wait("shared guest timber and cropped host forage",()=>
                flora.Felled>0 && flora.HasClippedRootForCrewTest());
            yield return Sync("plants-applied");
        }

        IEnumerator ReplayedPlants()
        {
            var flora=game.weather.GetComponent<FloraField>();
            yield return Wait("guest tree cut survived reconnection",()=>flora.Felled>0);
        }
    }

    public sealed partial class FloraField
    {
        // A rocky dock may have no colliders in the 52 m physics ring.
        // Exercise the same wire path using a loaded distant root instead.
        internal bool CutDistantTreeForCrewTest()
        {
            foreach(var patch in layers[0].patches)
            {
                if(patch.count==0) continue;
                ref var tree=ref patch.plants[0];
                int x=patch.x*TreeRows+tree.site%TreeRows,z=patch.z*TreeRows+tree.site/TreeRows;
                if(fallen.ContainsKey((world,seed,x,z))) continue;
                var log=new TreeFall(Vector3.right,tree.rotation,1.5f,Vector3.zero,.3f,1,1){Scale=tree.scale};
                game.Crew.Get<CrewPlants>().Fell(world,seed,x,z,log);
                return true;
            }
            return false;
        }

        internal bool ClipForCrewTest()
        {
            var layer=layers[3];
            foreach(var patch in layer.patches)
            for(int i=0;i<patch.count;i++)
            {
                ref var plant=ref patch.plants[i];
                var root=new Forage.Root {kind=3,x=patch.x,z=patch.z,index=i,site=plant.site,
                    east=patch.x*(double)layer.side+plant.root.x,north=patch.z*(double)layer.side+plant.root.z};
                if(!Claim(in root,uint.MaxValue)) continue;
                Crop(in root,uint.MaxValue,5);
                return plant.remaining==Stubble;
            }
            return false;
        }

        internal bool HasClippedRootForCrewTest()
        {
            for(int i=0;i<occupied;i++)
                if(plots[i].Here(world,seed) && plots[i].clipped==Stubble && plots[i].remaining<1)
                    return true;
            return false;
        }
    }
}
