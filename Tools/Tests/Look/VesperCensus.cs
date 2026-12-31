using System;
using System.Collections.Generic;
using UnityEngine;

// Compiled only into the Look project. Count the actual fractured mesh before
// culling, including ore. A joint stack has many vertices but only one seat.
public static partial class ShoreBuilder
{
    internal sealed partial class Geometry
    {
        internal float SurveyPeak(int start,int end)
        {
            float top=float.NegativeInfinity;
            for(int i=start;i<end;i++) top=Math.Max(top,vertices[i].y);
            return top;
        }
    }
}

namespace Heliopause
{
    public readonly partial struct LandingSite
    {
        internal static int SurveyCount => places.Length;
    }

    sealed partial class IslandStream
    {
        sealed partial class Groundwork
        {
            internal void SurveySeats(Action<double,double,float> count)
            {
                for(int i=0;i<seats.Count;i++)
                {
                    var s=seats[i];
                    float y=Ground(s.x,s.z);
                    if(y<=0) continue;
                    int end=i+1<seats.Count?seats[i+1].rock:fractures.Count;
                    count(x0*(double)Side+s.x,z0*(double)Side+s.z,fractures.SurveyPeak(s.rock,end)-y);
                }
            }
        }

        internal static void Census(double east,double north,Action<double,double,float> rock,Action<double,double> tree)
        {
            const int radius=1000;
            var work=new Groundwork(null);
            var tiles=new Dictionary<(int,int),List<Vector3>>();
            static int Tile(double m) => (int)Math.Floor(m/Side);
            const double margin=radius+Overhang+5;
            for(int j=Tile(north-margin);j<=Tile(north+margin);j++)
            for(int i=Tile(east-margin);i<=Tile(east+margin);i++)
            {
                tiles[(i,j)]=new List<Vector3>(work.Generate(0,i,j));
                work.SurveySeats(rock);
            }
            var crags=new List<Crag>();
            if(CragRule.Grow(0))
            {
                static int Cell(double m) => (int)Math.Floor(m/CragRule.Side);
                for(int j=Cell(north-margin);j<=Cell(north+margin);j++)
                for(int i=Cell(east-margin);i<=Cell(east+margin);i++)
                    CragRule.Lay(i,j,crags);
                crags.RemoveAll(c=>LandingSite.Clear(c.east,c.north,c.Reach) ||
                    LavaTubes.Around(0,c.east,c.north,c.Reach+6).active);
                foreach(var c in crags)
                    rock(c.east,c.north,c.height+c.High-Math.Max(0,OceanWorld.IntactHeight(c.east,c.north)));
            }
            bool Blocked(int world,double e,double n,float r)
            {
                foreach(var c in crags)
                {
                    double dx=e-c.east,dz=n-c.north,limit=r+c.Reach;
                    if(dx*dx+dz*dz<limit*limit) return true;
                }
                double pad=r+Overhang;
                for(int j=Tile(n-pad);j<=Tile(n+pad);j++)
                for(int i=Tile(e-pad);i<=Tile(e+pad);i++)
                    if(Touches(tiles[(i,j)],e-i*(double)Side,n-j*(double)Side,r)) return true;
                return false;
            }
            var trunks=new List<FloraField.StandingTrunk>();
            FloraField.SolidTrunks(0,east,north,radius,new FloraHistory(),Blocked,trunks);
            foreach(var t in trunks) tree(t.East,t.North);
        }
    }
}
