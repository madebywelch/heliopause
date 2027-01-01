using System;
using UnityEngine;

namespace Heliopause
{
    // One standing tree, as heard. The crown is in deck space.
    public struct Stand
    {
        public uint Site;
        public Vector3 Crown;
        public float Height, Range;
        public double East, North;
    }

    public sealed partial class FloraField
    {
        bool Rooted => forest && forest.gameObject.activeSelf && !game.InOrbit && world==OceanWorld.World;

        // Offsets are in the surface frame, measured from the listener.
        Vector3 From(Patch patch,Layer layer,double x,double y,double z) =>
            new((float)(patch.x*(double)layer.side-x),(float)-y,(float)(patch.z*(double)layer.side-z));

        static bool Beyond(Vector3 offset,float side,float reach) =>
            offset.x>reach || offset.z>reach || offset.x+side<-reach || offset.z+side<-reach;

        // The closest crowns that still stand, nearest first. Felled trees and
        // cleared ground are already missing from the field that is drawn.
        public int Listen(Vector3 ear,float reach,Stand[] nearest)
        {
            if(!Rooted) return 0;
            var turn=game.Rotation;
            var inverse=Quaternion.Inverse(turn);
            var eye=turn*ear;
            double x=game.Latitude*OceanWorld.Radius+eye.x, z=game.SurfaceAngle*OceanWorld.Radius+eye.z;
            double y=game.Local.Position.y+eye.y;
            var layer=layers[0];
            int count=0;
            foreach(var patch in layer.patches)
            {
                if(patch.count==0) continue;
                var offset=From(patch,layer,x,y,z);
                if(Beyond(offset,layer.side,reach)) continue;
                var plants=patch.plants;
                for(int i=0;i<patch.count;i++)
                {
                    ref var plant=ref plants[i];
                    var stem=stems[plant.line];
                    float height=(stem?stem.bounds.size.y:9)*plant.scale;
                    var crown=offset+plant.root+Vector3.up*(.68f*height);
                    float range=crown.magnitude;
                    if(range>=reach || count==nearest.Length && range>=nearest[count-1].Range) continue;
                    int column=patch.x*layer.rows+plant.site%layer.rows, row=patch.z*layer.rows+plant.site/layer.rows;
                    if(fallen.Count!=0 && fallen.ContainsKey((world,seed,column,row))) continue;
                    int at=count<nearest.Length?count++:count-1;
                    for(;at>0 && range<nearest[at-1].Range;at--) nearest[at]=nearest[at-1];
                    nearest[at]=new Stand {
                        Site=plant.lineageSite, Crown=ear+inverse*crown, Height=height, Range=range,
                        East=x+crown.x, North=z+crown.z
                    };
                }
            }
            return count;
        }

        // A boot can brush a tuft about one planting interval from its centre.
        // Count roots at the sole's height, including across a patch boundary.
        internal bool GrassAtBoot(Vector3 contact)
        {
            if(!Rooted) return false;
            const float reach=GrassSide/(float)GrassRows;
            var point=game.Rotation*contact;
            double x=game.Latitude*OceanWorld.Radius+point.x, z=game.SurfaceAngle*OceanWorld.Radius+point.z;
            double y=game.Local.Position.y+point.y;
            var layer=layers[3];
            foreach(var patch in layer.patches)
            {
                if(patch.count==0) continue;
                var offset=From(patch,layer,x,y,z);
                if(Beyond(offset,layer.side,reach)) continue;
                foreach(ref readonly var plant in patch.plants[..patch.count])
                {
                    if((offset+plant.root).sqrMagnitude>reach*reach) continue;
                    if(!plant.buried && !plant.harm.Dead && plant.scale*plant.remaining>0) return true;
                }
            }
            return false;
        }

        // Whether the sole is on the leaves of a living runner. Its drawn span
        // says how far they reach, so the open ground between mats stays bare.
        internal bool MatAtBoot(Vector3 contact)
        {
            if(!Rooted || matSpans.Length==0) return false;
            const float most=2;
            var point=game.Rotation*contact;
            double x=game.Latitude*OceanWorld.Radius+point.x, z=game.SurfaceAngle*OceanWorld.Radius+point.z;
            double y=game.Local.Position.y+point.y;
            var layer=layers[2];
            foreach(var patch in layer.patches)
            {
                if(patch.count==0) continue;
                var offset=From(patch,layer,x,y,z);
                if(Beyond(offset,layer.side,most)) continue;
                foreach(ref readonly var plant in patch.plants[..patch.count])
                {
                    if(plant.buried || plant.harm.Dead) continue;
                    float reach=.5f*matSpans[plant.line-2*LinesPerSpecies].x*plant.scale*plant.remaining;
                    if((offset+plant.root).sqrMagnitude<reach*reach) return true;
                }
            }
            return false;
        }

        // Living blades and fronds within a few paces, against a full sward.
        // Grazed and felled plants count for what is left of them.
        internal float Sward(Vector3 ear)
        {
            if(!Rooted) return 0;
            const float reach=3.2f;
            var eye=game.Rotation*ear;
            double x=game.Latitude*OceanWorld.Radius+eye.x, z=game.SurfaceAngle*OceanWorld.Radius+eye.z;
            double y=game.Local.Position.y+eye.y;
            float total=0;
            for(int species=1;species<=3;species+=2)
            {
                var layer=layers[species];
                float weight=species==1?7:1;
                foreach(var patch in layer.patches)
                {
                    if(patch.count==0) continue;
                    var offset=From(patch,layer,x,y,z);
                    if(Beyond(offset,layer.side,reach)) continue;
                    var plants=patch.plants;
                    for(int i=0;i<patch.count;i++)
                    {
                        ref var plant=ref plants[i];
                        var p=offset+plant.root;
                        float square=p.x*p.x+p.z*p.z;
                        if(square<reach*reach && Mathf.Abs(p.y)<5)
                            total+=weight*plant.remaining*plant.scale*(1-square/(reach*reach));
                    }
                }
            }
            return Mathf.Clamp01(total/85);
        }
    }

    // The banks of pressure that Flora.shader bends the plants with. The first
    // slice of CloudVolume's cell texture supplies them, so repeat its random
    // sequence here. A crown is then heard as the same gust is seen to reach it.
    sealed class GustBanks
    {
        const int Cells=48, Span=2048;
        readonly float[] pressure=new float[Cells*Cells];

        internal GustBanks()
        {
            var random=new System.Random(26743);
            for(int i=0;i<3*8*8*8;i++) random.NextDouble();
            for(int i=0;i<pressure.Length;i++)
            {
                pressure[i]=(float)random.NextDouble()-.5f;
                random.NextDouble();
            }
        }

        // From -0.5 in a lull to 0.5 as the front of a bank passes.
        internal float At(double east,double north,Vector3 drift)
        {
            double u=(east-drift.x)*Cells/Span, v=(north-drift.z)*Cells/Span;
            double x=Math.Floor(u), y=Math.Floor(v);
            float s=Mathf.SmoothStep(0,1,(float)(u-x)), t=Mathf.SmoothStep(0,1,(float)(v-y));
            static int Wrap(double cell) => (int)(cell-Cells*Math.Floor(cell/Cells));
            int i=Wrap(x), j=Wrap(y), k=(i+1)%Cells, l=(j+1)%Cells;
            return Mathf.Lerp(Mathf.Lerp(pressure[j*Cells+i],pressure[j*Cells+k],s),
                Mathf.Lerp(pressure[l*Cells+i],pressure[l*Cells+k],s),t);
        }
    }
}
