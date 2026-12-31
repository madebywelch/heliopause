using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Where the Cellarers of Ochre dug a town, and the Panewort bed they planted
    // over it. There is no bed without a town, so both ask here. Everything
    // follows from the seed: no digging, crater, weather clock or visitor moves it.
    [AutoStaticsCleanup]
    internal sealed partial class LifeTown
    {
        const int Home=Ochre;
        internal enum Refusal : byte { None,Water,Cold,Hot,Rock,Noon,Steep,Crest,Dry }

        internal readonly struct Mouth
        {
            internal readonly double East,North;
            internal readonly float Height;
            internal Mouth(double east,double north,float height) => (East,North,Height)=(east,ImpactField.Wrap(Home,north),height);
        }

        // Towns start in mild cellars with room for the garden to warm up.
        const float Coldest=22,Hottest=28,Noon=78;
        const int Nights=6,Frosts=3;
        // Three towns share a square kilometre of good ground.
        const double Block=512;
        const float Edge=64; // keeps the beds of two blocks apart
        const float Smallest=1500,Largest=3000; // square metres that feed forty animals

        // A full bed leaves 200 g dry matter after the fungus, a third of
        // the daily 600 g/km² budget. Only sand bearing plants contributes.
        internal float Scraps => Alive ? 200*Area/Largest : 0;
        internal static int Brood(float grams) =>
            Mathf.FloorToInt(Mathf.Min(Mathf.Max(0,grams)*20/3,(float)(4000*Block*Block/1e6)));

        internal readonly uint Seed;
        internal readonly double East,North;
        internal readonly float Height;
        internal readonly float Radius;            // of the bed, metres
        internal float Area { get; private set; }  // of the bed that is sand, square metres
        internal readonly bool Alive;
        internal Mouth[] Mouths { get; private set; }

        LifeTown(double east,double north,float height,uint seed)
        {
            (East,North,Height,Seed)=(east,ImpactField.Wrap(Home,north),height,seed);
            Radius=Mathf.Sqrt(Mathf.Lerp(Smallest,Largest,Draw(1))/Mathf.PI);
            Alive=Draw(2)>=.25f;
        }
        float Draw(uint index) => Hash(unchecked(Seed+0x9e3779b9u*index));

        // The ground before anybody dug in it.
        internal static float Floor(double east,double north,out Vector3 up)
        {
            float x=IntactHeight(Home,east-Spacing,north,0)-IntactHeight(Home,east+Spacing,north,0);
            float z=IntactHeight(Home,east,north-Spacing,0)-IntactHeight(Home,east,north+Spacing,0);
            up=new Vector3(x,2*Spacing,z).normalized;
            return IntactHeight(Home,east,north,0);
        }

        // The sand sea as Habitat names it, six metres deep and more. See Strata.Soil.
        // The rooms lie at two metres and the spoil comes from four.
        static bool Loose(double east,double north) => GroundMatter.Runs(Home,east,north);

        // Whether a Panewort can root at a place, for a town that has a bed there.
        internal bool Grows(double east,double north)
        {
            double x=east-East,z=ImpactField.Wrap(Home,north-North);
            return x*x+z*z<=Radius*Radius && Loose(east,north) && Floor(east,north,out var up)>.5f && up.y>=.9f;
        }

        // The bed is a square of 64 m in cells of half a metre, each for one plant at
        // most. The odd stride scatters the work and visits every cell once. Metres
        // from the middle. Whether the ground there grows anything is not asked.
        internal const int Roots=128*128;
        internal static int Cell(int cursor) => cursor*7919 & Roots-1;
        internal bool Root(int cursor,out double dx,out double dz,out uint site)
        {
            int cell=Cell(cursor),i=cell%128-64,j=cell/128-64;
            site=unchecked(Seed+0x9e3779b9u*(uint)cell);
            dx=i*.5+.09+.32*Hash(site+1);
            dz=j*.5+.09+.32*Hash(site+2);
            double radial=(dx*dx+dz*dz)/(Radius*Radius);
            if(radial>1) return false;
            // One guaranteed candidate per square metre, up to three more.
            return ((i|j)&1)==0 || Hash(site)<(1-radial)*(Alive?1:.5);
        }

        // Why no town can have its heart here. The cheap questions come first.
        internal static Refusal Judge(double east,double north,out float height)
        {
            height=Floor(east,north,out var up);
            if(height<1) return Refusal.Water;
            double lat=east/RadiusOf(Home),lon=north/RadiusOf(Home);
            float mean=WorldClimate.Zone(Home,lat,lon,height).Celsius;
            if(mean<Coldest) return Refusal.Cold;
            if(mean>Hottest) return Refusal.Hot;
            if(!Loose(east,north)) return Refusal.Rock;
            var day=WorldClimate.DayAt(Home,lat,lon,height,0);
            if(day.High>=Noon) return Refusal.Noon;
            if(up.y<.97f) return Refusal.Steep;
            // The wind strips a brink, which falls away on two opposite sides.
            for(int i=0;i<4;i++)
            {
                double a=i*Math.PI/4,x=30*Math.Cos(a),z=30*Math.Sin(a);
                if(height-Math.Max(IntactHeight(Home,east+x,north+z,0),IntactHeight(Home,east-x,north-z,0))>1.5f) return Refusal.Crest;
            }
            return Damp(east,north,day)?Refusal.None:Refusal.Dry;
        }

        // Frost on the panes or fog over them in half of the nights. Six fixed
        // nights on the clock of the sun, so a late visitor finds the same town.
        internal static bool Damp(double east,double north,in WorldClimate.Day day) => Wet(east,north,day,out _)>=Frosts;
        internal static int Wet(double east,double north,in WorldClimate.Day day,out float damp)
        {
            var air=new WorldClimate.OchreAir(east,north,intact:true);
            // Below this no night of Ochre brings the air to its dew point.
            damp=air.Damp(Vector3.zero);
            if(damp<.5f) return 0;
            int wet=0;
            for(int d=0;d<Nights;d++)
            for(int k=1;k<=6;k++)
            {
                double t=day.Sunrise+(d+1-k/14.0)*day.Length;
                var dew=air.At(t,t);
                if(!dew.GroundFog && !Frost(dew)) continue;
                wet++;
                break;
            }
            return wet;
        }

        // Hoar grows from less damp than dew does. Saturation over water and over
        // ice after Magnus, with the numbers of the WMO guide, 2008, annex 4.B.
        static bool Frost(in WorldClimate.Dew d) => d.Ground<0 &&
            d.Damp*Mathf.Exp(17.62f*d.Air/(243.12f+d.Air))>Mathf.Exp(22.46f*d.Ground/(272.62f+d.Ground));

        // Eight to ten mouths, none on rock or on a slope that would run into it.
        bool Dig(float heading=0)
        {
            const int probes=32;
            int sand=0;
            for(int i=0;i<probes;i++)
            {
                double r=Radius*Math.Sqrt((i+.5)/probes),a=i*2.39996323;
                if(Grows(East+r*Math.Cos(a),North+r*Math.Sin(a))) sand++;
            }
            Area=Mathf.PI*Radius*Radius*sand/probes;
            if(Area<Smallest) return false;
            int count=8+(int)(2.999f*Draw(3));
            var ring=new Mouth[count];
            for(int i=0;i<count;i++)
            {
                double a=heading+2*Math.PI*(i+Draw(4)+.5*(Draw(10+(uint)i)-.5))/count,r=24+4*Draw(20+(uint)i);
                double e=East+r*Math.Cos(a),n=North+r*Math.Sin(a);
                float y=Floor(e,n,out var up);
                if(y<1 || up.y<.94f || !Loose(e,n)) return false;
                ring[i]=new Mouth(e,n,y);
            }
            Mouths=ring;
            return true;
        }

        // Shared by the animal and Panewort surveys, separate from permanent plots.
        internal static readonly List<LifeTown> Placed=new();
        internal float Heading;
        internal float Report;
        internal static LifeTown Settle(double east,double north,uint key,float heading)
        {
            var town=new LifeTown(east,north,Floor(east,north,out _),key){Heading=heading};
            return town.Alive && town.Dig(heading)?town:null;
        }

        static double Turn => 2*Math.PI*RadiusOf(Home);
        internal static int Rows => (int)Math.Round(Turn/Block);

        // The first place of a block that holds a town, or none. In dry dunes that
        // takes 50 ms, so a flight looks at a few places at a time.
        sealed class Plot
        {
            readonly double midEast,midNorth,tall;
            readonly uint seed;
            uint tried;
            internal LifeTown Town { get; private set; }
            internal bool Done { get; private set; }

            internal Plot(int column,int row)
            {
                tall=Turn/Rows;
                midEast=(column+.5)*Block;
                midNorth=ImpactField.Wrap(Home,(row+.5)*tall);
                seed=SiteSeed(Home,column,row)^0x43656c6cu;
                double globe=RadiusOf(Home);
                Done=Math.Abs(midEast)>.5*Math.PI*globe-Block;
                if(Done) return;
                // Most of Ochre ends here. Within a block the mean moves by less than this.
                float mean=WorldClimate.Zone(Home,midEast/globe,midNorth/globe,Mathf.Max(0,IntactHeight(Home,midEast,midNorth,0))).Celsius;
                Done=mean is <Coldest-4 or >Hottest+4;
            }

            internal void Try()
            {
                uint own=unchecked(seed+0x6a09e667u*++tried);
                Done=tried==24;
                double e=midEast+(Block-2*Edge)*(Hash(own)-.5),n=midNorth+(tall-2*Edge)*(Hash(own+1)-.5);
                if(Judge(e,n,out float height)!=Refusal.None) return;
                var town=new LifeTown(e,n,height,own);
                if(!town.Dig()) return;
                Town=town;
                Done=true;
            }
        }

        static readonly Dictionary<(int,int),Plot> known=new();
        static uint current;
        static Plot Of(int column,int row)
        {
            row=(row%Rows+Rows)%Rows;
            uint seed=OceanWorld.Seed(Home);
            if(seed!=current || known.Count>1024)
            {
                known.Clear();
                current=seed;
            }
            if(!known.TryGetValue((column,row),out var block)) known[(column,row)]=block=new Plot(column,row);
            return block;
        }

        internal static LifeTown At(int column,int row)
        {
            var block=Of(column,row);
            while(!block.Done) block.Try();
            return block.Town;
        }

        // The town returns when the home at its heart is gone.
        bool Taken => Homes.Occupied(Home,East,North,.25f);

        // Every town whose heart is this near. Ask on Ochre only. A call stops
        // looking at new ground after a millisecond, give or take one place, and says
        // whether all of it is known. Ask again until it is.
        internal static bool Around(double east,double north,float range,List<LifeTown> found,bool includeTaken=false)
        {
            found.Clear();
            if(World!=Home) return true;
            void Include(LifeTown town)
            {
                double x=town.East-east,z=ImpactField.Wrap(Home,town.North-north);
                if(x*x+z*z<(double)range*range && (includeTaken || !town.Taken)) found.Add(town);
            }
            foreach(var placed in Placed) Include(placed);
            bool all=true;
            long end=Stopwatch.GetTimestamp()+Stopwatch.Frequency/1000;
            double tall=Turn/Rows;
            int first=(int)Math.Floor((north-range)/tall),last=Math.Min((int)Math.Floor((north+range)/tall),first+Rows-1);
            for(int i=(int)Math.Floor((east-range)/Block);i<=(int)Math.Floor((east+range)/Block);i++)
            for(int j=first;j<=last;j++)
            {
                var block=Of(i,j);
                while(!block.Done && Stopwatch.GetTimestamp()<end) block.Try();
                all&=block.Done;
                if(block.Town is {} town) Include(town);
            }
            return all;
        }
    }
}
