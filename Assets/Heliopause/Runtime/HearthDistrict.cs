using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // A rock tile can arrive before the animals. Reserve their room from
    // the same seed in either order, before any worker starts setting rock.
    [AutoStaticsCleanup]
    internal sealed partial class HearthRange
    {
        static readonly Dictionary<(int,int),HearthRange> district=new();
        static uint current;
        internal static HearthRange FamilyAt(int x,int z)
        {
            uint seed=OceanWorld.Seed(Lumen);
            if(seed!=current || district.Count>128)
            {
                district.Clear();
                current=seed;
            }
            if(!district.TryGetValue((x,z),out var site))
            {
                Find(x,z,out site);
                district[(x,z)]=site;
            }
            return site;
        }

        // Centres lie at least 100 m inside their cell. The longest path,
        // including the mound radius and the width of a rock, reaches 72 m.
        internal static void Protect(double x,double z,HearthRange[] reserved) => Protect(OceanWorld.World,x,z,reserved);

        internal static void Protect(int world,double x,double z,HearthRange[] reserved)
        {
            Array.Clear(reserved,0,reserved.Length);
            if(world!=Lumen) return;
            int n=0;
            for(int i=(int)Math.Floor(x/Step);i<=(int)Math.Floor((x+IslandStream.Side)/Step);i++)
            for(int j=(int)Math.Floor(z/Step);j<=(int)Math.Floor((z+IslandStream.Side)/Step);j++)
            {
                var s=FamilyAt(i,j);
                if(s==null || s.East<x-72 || s.East>x+IslandStream.Side+72 ||
                    s.North<z-72 || s.North>z+IslandStream.Side+72) continue;
                if(s.relics==null) s.SurveyRelics();
                reserved[n++]=s;
            }
        }

        // This runs off the main thread. Point reads only fixed trail
        // bearings, never the lazily sampled ground or the district cache.
        internal bool Occupied(double east,double north,float radius)
        {
            float x=(float)(east-East),z=(float)(north-North);
            float d=Mathf.Sqrt(x*x+z*z);
            if(d<Radius+radius+.6f) return true;
            if(d>Radius+radius+61) return false;
            for(int i=0;i<relics.Length;i++)
            {
                var a=relics[i];
                if(a==Vector3.zero) continue;
                float reach=(i==4?2:7)+radius;
                if((x-a.x)*(x-a.x)+(z-a.z)*(z-a.z)<reach*reach) return true;
            }
            for(int i=0;i<Ways;i++)
            {
                var p=Point(i,Mathf.Min(lengths[i],d-Radius));
                float dx=x-p.x,dz=z-p.z;
                if(dx*dx+dz*dz<(radius+.5f)*(radius+.5f)) return true;
            }
            return false;
        }
    }
}
