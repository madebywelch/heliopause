using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using static Heliopause.OceanWorld;
using static Unity.Mathematics.math;

namespace Heliopause
{
    // A sheet of mineral in the rock. Mirrors Strata.hlsl, which draws it.
    struct Lode
    {
        public double x, z;
        public float y, half, reach, seed;
        public float3 normal;
        public Matter ore;

        // Metres from the middle of the sheet, which swells, pinches out and
        // wanders. Positive thickness means there is something there.
        public float Across(float3 p,out float thickness)
        {
            float3 along=normalize(cross(normal,float3(.31f,.12f,.94f))), down=cross(normal,along);
            float u=dot(p,along), v=dot(p,down);
            float bend=1.1f*sin(u*.071f+seed*6)+.55f*sin(v*.113f+u*.049f+seed*17)+.16f*sin(u*.53f-v*.37f+seed*29);
            float swell=.62f+.38f*sin(u*.19f+seed*11)*sin(v*.157f+seed*23)+.16f*sin(u*.83f+v*.61f);
            thickness=half*swell*(1-smoothstep(.72f,1,sqrt(u*u+v*v)/reach));
            return dot(p,normal)-bend;
        }

        // How rich the vein is here. Shoots run down the dip, and the deep
        // part of any vein is better than what weather has leached.
        public float Grade(float3 p,float depth)
        {
            float3 along=normalize(cross(normal,float3(.31f,.12f,.94f)));
            float shoot=.5f+.5f*sin(dot(p,along)*.31f+seed*31+.8f*sin(p.y*.09f));
            return saturate(.16f+.44f*shoot+.40f*saturate(depth/45));
        }

        // The answer that pays a miner. Only the owner of the ground asks it.
        internal static Matter At(double x,float y,double z,float surface,float head,bool spoil,float placer,
            NativeArray<Lode> lodes,out float grade)
        {
            grade=0;
            if(spoil) return Matter.Spoil;
            if(y>head)
            {
                grade=y<head+.35f?.06f*placer:0;
                return grade>0?Matter.Gold:Matter.Soil;
            }
            for(int i=0;i<lodes.Length;i++)
            {
                var lode=lodes[i];
                var p=float3((float)(x-lode.x),y-lode.y,(float)(z-lode.z));
                if(abs(p.x)>lode.reach || abs(p.z)>lode.reach) continue;
                float across=lode.Across(p,out float thickness);
                if(abs(across)>=thickness) continue;
                grade=lode.Grade(p,surface-y);
                return lode.ore;
            }
            return Matter.Rock;
        }
    }

    // What lies under every square metre of every world. A pure function of
    // seed and place, so nothing is stored until somebody has taken it out.
    [AutoStaticsCleanup]
    static partial class Strata
    {
        const int VeinCell=128, SeamCell=768;
        [NoAutoStaticsCleanup] static readonly Dictionary<(int world,uint seed,int x,int z,bool seam),Lode?> found=new();

        static float Draw(ref uint state)
        {
            state^=state<<13;
            state^=state>>17;
            state^=state<<5;
            return (state>>8)*(1f/16777216);
        }

        // Depth of the loose layer at one lattice corner. Hollows collect it
        // and steep or scoured ground has lost it. A dune is sand all the way.
        internal static float Soil(int world,double east,double north,float height,Vector3 normal)
        {
            const float dune=12;
            float capacity=Substrate(world,east,north,height,normal).x;
            float patch=Noise(Point(east/Radius,north/Radius)*.037f+(Vector3)Domain(world)*.0013f);
            return lerp(.12f+(.25f+1.15f*capacity*capacity)*(.45f+1.1f*patch),dune,SandAt(world,east,north).loose);
        }

        // Hydrothermal veins stand steeply and follow the joints. Seams lie
        // almost flat, reach much farther and start deeper.
        static Lode? Find(int world,int i,int j,bool seam)
        {
            var key=(world,Seed(world),i,j,seam);
            if(found.TryGetValue(key,out var lode)) return lode;
            uint state=SiteSeed(world,i*(seam?31:7)+11,j*(seam?17:13)+5)^(seam?0x51ed270bu:0x9e3779b9u);
            if(state==0) state=1;
            for(int k=0;k<4;k++) Draw(ref state);
            lode=null;
            if(Draw(ref state)<(seam?.45f:.62f))
            {
                float cell=seam?SeamCell:VeinCell;
                double x=(i+.15+.7*Draw(ref state))*cell, z=(j+.15+.7*Draw(ref state))*cell;
                float strike=2*PI*Draw(ref state), dip=seam?.10f*Draw(ref state):radians(56+30*Draw(ref state));
                float surface=IntactHeight(world,x,z,0), pick=Draw(ref state);
                lode=new Lode
                {
                    x=x, z=z,
                    // One vein in three has been cut by the present surface.
                    y=surface-(seam?7+50*Draw(ref state):max(0,45*Draw(ref state)-15)),
                    half=seam?.35f+.8f*Draw(ref state):.10f+.34f*Draw(ref state),
                    reach=seam?180+260*Draw(ref state):26+42*Draw(ref state),
                    seed=Draw(ref state),
                    normal=normalize(float3(sin(dip)*cos(strike),cos(dip),sin(dip)*sin(strike))),
                    ore=seam?Matter.Iron:pick<.50f?Matter.Copper:pick<.80f?Matter.Quartz:Matter.Gold
                };
            }
            if(found.Count>4096) found.Clear();
            found.Add(key,lode);
            return lode;
        }

        internal static void Near(int world,double x,double z,float range,List<Lode> results)
        {
            results.Clear();
            foreach(bool seam in stackalloc[]{false,true})
            {
                int cell=seam?SeamCell:VeinCell, n=(int)Math.Ceiling((range+(seam?440:68))/cell);
                int i=(int)Math.Floor(x/cell), j=(int)Math.Floor(z/cell);
                for(int a=i-n;a<=i+n;a++)
                for(int b=j-n;b<=j+n;b++)
                {
                    if(Find(world,a,b,seam) is not Lode lode) continue;
                    double dx=lode.x-x, dz=lode.z-z, reach=range+lode.reach;
                    if(dx*dx+dz*dz<reach*reach) results.Add(lode);
                }
            }
            results.Sort((a,b)=>((a.x-x)*(a.x-x)+(a.z-z)*(a.z-z)).CompareTo((b.x-x)*(b.x-x)+(b.z-z)*(b.z-z)));
        }

        // Running water and surf leave heavy grains on the bedrock where they
        // slow down: along the shore, and on the floor of any valley, however
        // high it lies. The ground around tells, so this needs no river map.
        internal static float Placer(int world,double x,double z,float height)
        {
            float low=height, mean=0;
            const int around=12;
            for(int i=0;i<around;i++)
            {
                sincos(i*2*PI/around,out float s,out float k);
                float reach=(i&1)==0?130:380, h=IntactHeight(world,x+reach*k,z+reach*s,30);
                low=min(low,h);
                mean+=h/around;
            }
            float valley=smoothstep(4,14,mean-height)*(1-smoothstep(3,12,height-low));
            float carried=max(valley,1-smoothstep(5,16,height));
            if(carried<=0) return 0;
            float trap=Noise(Point(x/Radius,z/Radius)*.021f+(Vector3)Domain(world)*.0021f);
            return saturate((trap-.52f)*4)*carried;
        }

        // Poisoned, stony ground over a vein that reaches the surface. Plants
        // thin out along it, which is what a prospector looks for first.
        internal static float Outcrop(double x,double z,float height,List<Lode> lodes)
        {
            float mark=0;
            foreach(var lode in lodes)
            {
                var p=float3((float)(x-lode.x),height-.4f-lode.y,(float)(z-lode.z));
                if(abs(p.x)>lode.reach || abs(p.z)>lode.reach) continue;
                float across=lode.Across(p,out float thickness);
                if(thickness>.02f) mark=max(mark,1-smoothstep(thickness+.3f,thickness*3+1.5f,abs(across)));
            }
            return mark;
        }
    }
}
