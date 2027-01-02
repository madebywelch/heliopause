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
        enum Part { Plant, Trunk, LogCollider, StumpCollider, Log, Stump }
        static int Trunks => LineCount*3;
        static int LogColliders => Trunks+LineCount;
        static int StumpColliders => LogColliders+LineCount;
        static int Cuts => StumpColliders+LineCount;
        const int CutPieces=2+2*3; // Two colliders and three detail levels for each part.
        readonly Task<FloraGeometry>[] seedlings=new Task<FloraGeometry>[Cuts+2*TreeSlots];
        readonly bool[] cutsReady=new bool[LineCount];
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
                        if(line<LineCount) batch.mesh=Pick(line*3+lod,lines[line],lod,Part.Plant,until);
                        else if(Time.realtimeSinceStartupAsDouble<until) batch.mesh=Build(line,lod);
                        if(batch.mesh) batch.mesh.UploadMeshData(false);
                    }
                    if(batch.mesh) ready++; else waiting++;
                }
                if(!TreeLine(line)) continue;
                if(!stems[line]) stems[line]=Pick(Trunks+line,lines[line],0,Part.Trunk,until);
                if(stems[line]) ready++; else waiting++;
                if(world==0)
                {
                    int pieces=cutsReady[line] ? CutPieces : RaiseCuts(line,until);
                    cutsReady[line]=pieces==CutPieces;
                    ready+=pieces;
                    waiting+=CutPieces-pieces;
                }
            }
            int planted=0, bare=0;
            foreach(var layer in layers) { planted+=layer.settled; bare+=layer.bare; }
            Raised=(ready+planted,ready+waiting+planted+bare);
        }

        // Prepare both faces at every detail level before the first fall.
        // A saved or replicated fall can need them as soon as the patch opens.
        int RaiseCuts(int line,double until)
        {
            if(!willowLogs[line])
                willowLogs[line]=Pick(LogColliders+line,lines[line],0,Part.LogCollider,until);
            if(!willowStumps[line])
                willowStumps[line]=Pick(StumpColliders+line,lines[line],0,Part.StumpCollider,until);
            int ready=(willowLogs[line] ? 1 : 0)+(willowStumps[line] ? 1 : 0);
            for(int offset=0;offset<=TreeSlots;offset+=TreeSlots)
            for(int lod=0;lod<3;lod++)
            {
                int slot=offset+line*3+lod;
                var batch=CutBatch(slot);
                if(!batch.mesh)
                {
                    batch.mesh=Pick(Cuts+slot,lines[line],lod,offset==0 ? Part.Log : Part.Stump,until);
                    if(batch.mesh) batch.mesh.UploadMeshData(false);
                }
                if(batch.mesh) ready++;
            }
            return ready;
        }

        bool Equipped(Patch patch)
        {
            foreach(ref readonly var plant in patch.plants[..patch.count])
            {
                if(world==0 && TreeLine(plant.Model) && !cutsReady[plant.Model]) return false;
                for(int lod=0;lod<3;lod++)
                    if(!batches[plant.Model*3+lod].mesh) return false;
            }
            return true;
        }

        Mesh Pick(int slot,FloraLineage lineage,int lod,Part part,double until)
        {
            var task=seedlings[slot];
            if(task==null)
            {
                seedlings[slot]=Task.Run(()=>part switch
                {
                    Part.Trunk => FloraGeometry.GrowTrunk(lineage),
                    Part.LogCollider => FloraGeometry.WillowLogCollider(lineage),
                    Part.StumpCollider => FloraGeometry.WillowStump(lineage),
                    Part.Log or Part.Stump => FloraGeometry.CutWillow(lineage,lod,part==Part.Stump),
                    _ => FloraGeometry.Grow(lineage,lod)
                });
                return null;
            }
            if(!task.IsCompleted || Time.realtimeSinceStartupAsDouble>=until) return null;
            seedlings[slot]=null;
            return task.Result.Finish();
        }
    }
}
