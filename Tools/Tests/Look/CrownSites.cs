using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // Replay the loaded stand in a scratch ring. Change only one crown
        // upwind of an empty site across a patch boundary.
        internal void CompareLee(double east,double north)
        {
            var layer=layers[0];
            int rows=layer.rows;
            int left=Slot(((int)Math.Floor(east/layer.side)-layer.width/2)*rows);
            int bottom=Slot(((int)Math.Floor(north/layer.side)-layer.width/2)*rows);
            int source=-1,target=-1;
            for(int j=2;j<span-2;j++)
            for(int i=rows;i<span-rows;i+=rows)
            {
                int row=Slot(bottom+j)*span;
                int from=row+Slot(left+i-1), to=row+Slot(left+i);
                if(bulk[to]==0 && bulk[from]>0 && (source<0 || bulk[from]>bulk[source]))
                    (source,target)=(from,to);
            }
            if(source<0) { Debug.LogWarning("LOOK LEE no open seam"); return; }
            using var sites=new NativeArray<byte>(bulk,Allocator.Temp);
            using var window=new NativeArray<float>(bulk.Length,Allocator.Temp);
            using var wake=new NativeArray<float>(bulk.Length,Allocator.Temp);
            using var pixels=new NativeArray<byte>(bulk.Length,Allocator.Temp);
            var sample=new Shelter {
                standing=sites,window=window,lee=wake,texels=pixels,span=span,
                origin=new int2(left,bottom),cell=layer.side/(float)rows
            };
            float ReadWake(byte crown,float seconds=0,int direction=1)
            {
                sample.standing[source]=crown;
                sample.way=new float2(direction,0);
                sample.ease=seconds==0?1:1-Mathf.Exp(-seconds/1.2f);
                sample.Execute();
                return wake[target];
            }
            byte Size(string name) => CrownBulk(Array.Find(FloraGeometry.Trees,t=>t.Name==name),.65f);
            float gap=ReadWake(0), shrub=ReadWake(Size("Rushbrush")), broad=ReadWake(Size("Sunroof"));
            float before=ReadWake(bulk[source]), early=ReadWake(0,1f/3), after=ReadWake(0,17f/3);
            float reverse=ReadWake(bulk[source],0,-1), reverseGap=ReadWake(0,0,-1);
            Debug.Log(FormattableString.Invariant($"LOOK LEE seam {source} to {target}, scale .65 gap {gap:F4} Rushbrush {shrub:F4} Sunroof {broad:F4}, actual crown removed at 0, 1/3, 6 s {before:F4} -> {early:F4} -> {after:F4}, reversed with/without {reverse:F4}/{reverseGap:F4}"));
        }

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
