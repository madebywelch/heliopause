using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Heliopause
{
    // Every plant around the site gets its three meshes and its trunk before the
    // screen lifts, also those that stand behind the player. Workers grow them
    // and this thread only hands them to the GPU. Later patches can bring a new
    // kind, and wait unseen until its meshes are here.
    public sealed partial class FloraField
    {
        readonly Task<FloraGeometry>[] seedlings=new Task<FloraGeometry>[(LineCount+LinesPerSpecies)*3];
        int waiting;
        bool waitingForHunts;

        bool Nursed => game.AtTitle || game.Boarding;
        // Meshes and patches, together, since the one brings the other.
        internal (int ready,int all) Raised { get; private set; }
        internal bool Growing => !forest || GrownPatches>0 || waiting>0 || waitingForHunts || waitingForLitter;

        void Raise(double until)
        {
            waiting=0;
            int ready=0;
            for(int line=0;line<Models;line++)
            {
                if(!approaching[line]) continue;
                for(int lod=0;lod<3;lod++)
                {
                    var batch=batches[line*3+lod];
                    if(!batch.mesh)
                    {
                        if(line<LineCount) batch.mesh=Pick(line*3+lod,lines[line],lod,false,until);
                        else if(Time.realtimeSinceStartupAsDouble<until) batch.mesh=Build(line,lod);
                        if(batch.mesh) batch.mesh.UploadMeshData(false);
                    }
                    if(batch.mesh) ready++; else waiting++;
                }
                if(line>=stems.Length) continue;
                if(!stems[line]) stems[line]=Pick((LineCount+line)*3,lines[line],0,true,until);
                if(stems[line]) ready++; else waiting++;
            }
            int planted=0, bare=0;
            foreach(var layer in layers) { planted+=layer.settled; bare+=layer.bare; }
            Raised=(ready+planted,ready+waiting+planted+bare);
        }

        bool Equipped(Patch patch)
        {
            foreach(ref readonly var plant in patch.plants[..patch.count])
                for(int lod=0;lod<3;lod++)
                    if(!batches[plant.Model*3+lod].mesh) return false;
            return true;
        }

        Mesh Pick(int slot,FloraLineage lineage,int lod,bool trunk,double until)
        {
            var task=seedlings[slot];
            if(task==null)
            {
                seedlings[slot]=Task.Run(()=>trunk ? FloraGeometry.GrowTrunk(lineage) : FloraGeometry.Grow(lineage,lod));
                return null;
            }
            if(!task.IsCompleted || Time.realtimeSinceStartupAsDouble>=until) return null;
            seedlings[slot]=null;
            return task.Result.Finish();
        }
    }
}
