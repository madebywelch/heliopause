using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // The connected foot of a Wickwood clump survives a trike or gale.
        internal bool OnlyHullFellsTrees => world==2;

        // One bit per stem. Like the fallen trunks, these outlive the ring
        // of loaded trees. A frost never takes away wood or shrinks a root.
        Dictionary<(uint seed,int x,int z),byte> stripped => history.stripped;

        (uint,int,int) WickSite(Patch patch,int site) =>
            (seed,patch.x*TreeRows+site%TreeRows,patch.z*TreeRows+site/TreeRows);

        byte Plumes(Patch patch,int site) =>
            stripped.TryGetValue(WickSite(patch,site),out byte mask) ? mask : (byte)0;

        // The suit goes past the nearest hanging frond. Keep bare stems
        // in this test: a second tread here cannot reach through to the next.
        static int BrushStem(in FloraLineage line,Vector3 sole,Quaternion rotation,float scale,float open,out Vector3 at)
        {
            at=default;
            // The folded sleeve stays narrow until the tip clears the
            // stem. The open arch hangs below its attachment.
            float reach=scale*Mathf.Lerp(.13f,.16f+.37f*line.Length,open*(.8f+.2f*open));
            float limit=(.32f+reach)*(.32f+reach);
            float best=float.PositiveInfinity;
            int stem=-1;
            for(int i=0;i<FloraGeometry.WickCount(line.Variant);i++)
            for(int row=0;row<4;row++)
            {
                var axis=FloraGeometry.WickAxis(in line,i,.34f+.14f*row);
                axis.y-=.15f*open;
                var p=rotation*axis*scale;
                var to=sole-p;
                to.y+=Mathf.Clamp(-to.y,.25f,1.65f);
                if(to.sqrMagnitude>=limit) continue;
                // Where sprays overlap, prefer the outward-facing midrib.
                // Keep the reach test around the entire stem.
                axis.y=0;
                float d=(to-rotation*axis.normalized*(.20f*scale*open)).sqrMagnitude;
                if(d>=best) continue;
                best=d;
                stem=i;
                at=p+Vector3.ClampMagnitude(to,reach);
            }
            return stem;
        }

        // The pilot making contact sees the exact frozen stem. Other pilots
        // receive its mask, even if their local weather has moved on.
        void BrushPlumes(Vector3 sole,Vector3 heading)
        {
            double x=game.Latitude*Radius+sole.x,z=game.SurfaceAngle*Radius+sole.z;
            float y=game.Local.Position.y+sole.y;
            const float pad=2;
            var layer=layers[0];
            for(int j=(int)Math.Floor((z-pad)/TreeSide);j<=(int)Math.Floor((z+pad)/TreeSide);j++)
            for(int i=(int)Math.Floor((x-pad)/TreeSide);i<=(int)Math.Floor((x+pad)/TreeSide);i++)
            {
                var patch=layer.At(i,j);
                if(patch.x!=i || patch.z!=j) continue;
                var foot=new Vector3((float)(x-i*(double)TreeSide),y,(float)(z-j*(double)TreeSide));
                for(int n=0;n<patch.count;n++)
                {
                    ref var plant=ref patch.plants[n];
                    if(!plant.frozen || plant.scale<=0) continue;
                    var local=foot-plant.root;
                    if(local.x*local.x+local.z*local.z>pad*pad || Fallen(patch,layer,plant.site)) continue;
                    int stem=BrushStem(in lines[plant.line],local,plant.rotation,plant.scale,plant.thaw,out var at);
                    if(stem>=0) Shed(ref plant,patch,1<<stem,at,FloraTread.Way(heading.x,heading.z));
                }
            }
        }

        internal void ShedClump(FloraTrunk trunk)
        {
            if(world!=2) return;
            int x=(int)Math.Floor(trunk.x/(double)TreeRows),z=(int)Math.Floor(trunk.z/(double)TreeRows);
            var patch=layers[0].At(x,z);
            if(patch.x!=x || patch.z!=z) return;
            for(int i=0;i<patch.count;i++)
            {
                ref var plant=ref patch.plants[i];
                if(Solid(in plant)!=trunk) continue;
                if(plant.frozen) ShedClump(ref plant,patch);
                return;
            }
        }

        void ShedClump(ref Specimen plant,Patch patch)
        {
            ref readonly var line=ref lines[plant.line];
            int mask=(1<<FloraGeometry.WickCount(line.Variant))-1;
            if(plant.plumes==mask) return;
            var branch=plant.rotation*FloraGeometry.WickAxis(in line,0,.54f)*plant.scale;
            Shed(ref plant,patch,mask,branch,FloraTread.Way(branch.x,branch.z));
        }

        void Shed(ref Specimen plant,Patch patch,int mask,Vector3 at,byte way)
        {
            if((mask&~plant.plumes)==0) return;
            plant.plumes|=(byte)mask;
            var (terrain,xSite,zSite)=WickSite(patch,plant.site);
            if(game.Crew?.Get<CrewPlants>() is { } crew) crew.Strip(terrain,xSite,zSite,(byte)mask);
            else
            {
                var cut=new CrewPlants.Change {kind=1,planet=2,seed=terrain,x=xSite,z=zSite,mask=(byte)mask};
                ApplyStrip(ref cut);
            }
            BreakAt(in plant,patch,mask,at,way);
        }

        // A nearby crew member can hear a fresh break. Never ring a second
        // time for the pilot who made it, or for a save or a late arrival.
        void FollowPlumes(ref Specimen plant,Patch patch,double when)
        {
            byte prior=plant.plumes;
            plant.plumes=Plumes(patch,plant.site);
            int lost=plant.plumes&~prior;
            if(lost==0 || when<=0 || game.EcologyTime-when>1) return;
            ref readonly var line=ref lines[plant.line];
            for(int stem=0;stem<FloraGeometry.WickCount(line.Variant);stem++)
            {
                if((lost&(1<<stem))==0) continue;
                var at=plant.rotation*FloraGeometry.WickAxis(in line,stem,.54f)*plant.scale;
                BreakAt(in plant,patch,lost,at,FloraTread.Way(at.x,at.z));
                break;
            }
        }

        void BreakAt(in Specimen plant,Patch patch,int mask,Vector3 at,byte way)
        {
            Broken++;
            double x=patch.x*(double)TreeSide+plant.root.x+at.x,z=patch.z*(double)TreeSide+plant.root.z+at.z;
            float level=plant.root.y+at.y;
            var point=Quaternion.Inverse(game.Rotation)*new Vector3((float)(x-game.Latitude*Radius),
                level-game.Local.Position.y,(float)(z-game.SurfaceAngle*Radius));
            if((point-game.eyes.transform.position).sqrMagnitude>=24*24) return;
            uint id=plant.lineageSite^(uint)mask;
            shreds.Burst(plant.line,batches[plant.line*3+2].mesh,x,z,plant.ground,Vector3.zero,.72f,way,id,
                Mathf.Max(.1f,level-plant.ground));
            shreds.Ring(game,point,id);
        }
    }
}
