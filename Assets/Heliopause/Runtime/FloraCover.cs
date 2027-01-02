using System;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Low plants under a growing heap. The survey of the dug ground follows a
    // stroke while the hand still pours, one quarter metre cell after the other.
    // Each plant sinks into the soil as its own cell is covered. Only the
    // published record takes it away for good. Without one it comes up again.
    public sealed partial class FloraField
    {
        const float CoverTime=.45f, CoverLook=.1f;
        bool cutting,pouring,looking,muddy;
        float soilTime,lookTime,soilStep;

        void WatchSoil()
        {
            float now=Time.time;
            soilStep=Mathf.Max(0,now-soilTime)/CoverTime;
            soilTime=now;
            looking=now-lookTime>=CoverLook || now<lookTime;
            if(looking) lookTime=now;
            muddy=looking && WellSpoil.HasMud;
            cutting=pouring=false;
            if(!looking || GroundLedger.Current is not { live: { Count: >0 } live }) return;
            foreach(var change in live)
            {
                cutting|=change.Kind==GroundKind.Dig;
                pouring|=change.Kind==GroundKind.Fill;
            }
        }

        // Whether a live cut, fresh soil or pressed mud reaches this patch.
        bool UnderCover(Patch patch,Layer layer)
        {
            float half=layer.side*.5f;
            if(muddy && WellSpoil.Muddy(world,patch.x*(double)layer.side+half,patch.z*(double)layer.side+half,half)) return true;
            if(!cutting && !pouring) return false;
            var ground=GroundLedger.Current;
            for(int id=ground.log.Count;id<ground.ops.Count;id++)
            {
                var op=ground.ops[id];
                if(op.kind!=GroundKind.Fill && op.kind!=GroundKind.Dig) continue;
                op.Reach(out var low,out var high);
                float reach=half+math.max(math.cmax(math.abs(low.xz)),math.cmax(math.abs(high.xz)));
                if(Math.Abs(op.x-(patch.x*(double)layer.side+half))<reach &&
                    Math.Abs(Math.IEEERemainder(op.z-(patch.z*(double)layer.side+half),2*Math.PI*Radius))<reach) return true;
            }
            return false;
        }

        // Soil that came up over the root. A pit or a crater leaves nothing to
        // sink into, and what grew there has to go at once.
        static bool Covered(double x,double z,float ground)
        {
            return GroundLedger.Disturbed(x,z) && TryFloor(x,z,out float floor) && floor>ground-.02f;
        }

        void Seat(ref Specimen plant,int species)
        {
            plant.root.y=plant.ground-Burial(species)*plant.scale;
            // The ground is drawn without the thickness of its snow. Moss goes down
            // by as much instead, so its tips stand out as far as they really would.
            if(world==2 && species==3) plant.root.y-=plant.snow;
            if(plant.cover>0) plant.root.y-=1.1f*plant.cover*plant.scale*Body(plant.line).Height;
        }

        void Cover(Patch patch,Layer layer,int species)
        {
            patch.paintFlowers|=patch.flowers;
            int prior=patch.count;
            patch.covering=false;
            for(int i=prior-1;i>=0;i--)
            {
                ref var plant=ref patch.plants[i];
                if(looking && !plant.doomed)
                {
                    double x=patch.x*(double)layer.side+plant.root.x,z=patch.z*(double)layer.side+plant.root.z;
                    // A live cut can open before publication. Check the root
                    // itself since the survey cell may straddle the lip. Keep
                    // the plant until publication in case the stroke is refused.
                    bool moved=GroundLedger.Disturbed(x,z);
                    bool covered=plant.buried && !plant.unsupported;
                    plant.unsupported=moved && (cutting || plant.unsupported) && GroundLedger.Gap(x,plant.ground,z)>.02f;
                    plant.buried=plant.unsupported || muddy && WellSpoil.Muddy(world,x,z) ||
                        moved && (covered || pouring && TryFloor(x,z,out float floor) && floor>plant.ground-.02f);
                }
                if(plant.unsupported && !plant.doomed)
                {
                    patch.covering=true;
                    continue;
                }
                float cover=Mathf.MoveTowards(plant.cover,plant.buried?1:0,soilStep);
                if(cover!=plant.cover)
                {
                    plant.cover=cover;
                    Seat(ref plant,species);
                }
                patch.covering|=plant.buried || cover>0;
                if(!plant.doomed || cover<1) continue;
                Retire(ref plant);
                plant=patch.plants[--patch.count];
                patch.plants[patch.count]=default;
            }
            if(prior==patch.count) return;
            if(species is 2 or 3) RestoreBrowse(patch,species);
            Measure(patch);
        }
    }
}
