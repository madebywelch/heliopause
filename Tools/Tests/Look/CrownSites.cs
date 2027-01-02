using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // A static survey for the picture only. Use Grow's cell, thinning and
        // size draws. No play history (damage, fallen trees or regrowth).
        internal void CrownSites(int i,int j,int species,Action<double,double,float,int,float,uint> add)
        {
            int side=species==0?TreeSide:ShrubSide;
            int rows=species==0?RowsForTrees(0):ShrubRows;
            bool groves=species==0 && rows!=TreeRows;
            var ore=new List<Lode>();
            Strata.Gather(0,(i+.5)*side,(j+.5)*side,side*.75f,ore);
            for(int k=0;k<rows*rows;k++)
            {
                uint id=RootOffset(0,species,i,j,k,rows,side/(float)rows,out uint state,out float u,out float v);
                double x=i*side+(double)u,z=j*side+(double)v;
                float density=1;
                if(groves && !InGrove(x,z,id,out density)) continue;
                // Survey the same terrain triangles even beyond the live stream.
                if(!RootBed(x,z,species,false,0,out float y,out var normal) ||
                    !Recruit(0,species,x,z,y,normal,state,ore,false,out var h,out int variant,out float poison,out _)) continue;
                float size=Stature(0,species,h,1,poison,false,ref state);
                int kind=1;
                if(species==0)
                {
                    var point=Point(x/Radius,z/Radius);
                    Draw(ref state);
                    int line=Line(0,variant,point,Draw(ref state));
                    if(groves && !WoodEdge(point,h,lines[line],id)) continue;
                    if(!VisibleRoot(x,z,false,0) || !RootZone(x,z,y,size,0)) continue;
                    size*=GroveScale(density);
                    // Two rough profiles share the tree population. Neighbours
                    // tend to agree, with individual exceptions at the edges.
                    float group=Noise(point*.025f)+.32f*(OceanWorld.Hash(id^0x93af51u)-.5f);
                    kind=group<.42f?2:group>.58f?3:0;
                }
                add(x,z,y-Burial(species)*size,kind,size,id);
            }
        }
    }
}
