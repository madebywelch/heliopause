using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Heliopause
{
    // The belts and great rocks that a ship's scan has found. Until then nothing
    // names them. What was found stays found in this journey and for the crew.
    internal sealed class RockFinds
    {
        // Metres from the ship to the middle of a belt or rock, for a scan and for
        // the mark alike. Cinder's belt lies at 60 km. Ships arrive at 45 and must
        // climb, so the reach has to stay under 15 km. Great rocks are 14 km apart
        // on their orbit, at worst 20 with their scatter. Over 10 km a scan inside
        // the belt always finds one.
        internal const double Reach=12000;
        // Saves and the crew's line keep these numbers: a belt by its place in
        // DebrisField.Belts, then its great rocks. Only add belts at the end.
        const int Span=1000;
        readonly SortedSet<int> found=new();

        internal static int Belt(int belt) => belt*Span;
        internal static int Great(int belt,int slot) => belt*Span+1+slot;
        internal static bool Valid(int id) => id>=0 && id/Span<DebrisField.Belts.Length &&
            id%Span<=DebrisField.Belts[id/Span].Giants;
        internal static DebrisField.Belt Of(int id) => DebrisField.Belts[id/Span];
        internal static int Most
        {
            get
            {
                int n=0;
                foreach(var belt in DebrisField.Belts) n+=1+belt.Giants;
                return n;
            }
        }

        internal int[] Save()
        {
            var ids=new int[found.Count];
            found.CopyTo(ids);
            return ids;
        }

        // Older journeys have none.
        internal void Load(int[] ids)
        {
            found.Clear();
            if(ids!=null) foreach(int id in ids) Add(id);
        }

        internal bool Add(int id) => Valid(id) && found.Add(id);

        // The nearest part of the belt's middle orbit.
        static double3 Stream(DebrisField.Belt belt,double3 ship)
        {
            var level=math.normalizesafe(ship-belt.Pole*math.dot(ship,belt.Pole),belt.Apex);
            return level*DebrisField.Radius(belt);
        }

        // Everything in reach of one scan, known before or not.
        internal static void Scan(int world,double3 ship,double epoch,List<int> hits)
        {
            hits.Clear();
            for(int i=0;i<DebrisField.Belts.Length;i++)
            {
                var belt=DebrisField.Belts[i];
                if(belt.World!=world) continue;
                if(math.distance(Stream(belt,ship),ship)<=Reach) hits.Add(Belt(i));
                if(belt.Giants==0) continue;
                int near=DebrisField.Closest(belt,ship,epoch);
                for(int k=near-1;k<=near+1;k++)
                {
                    int slot=(k+belt.Giants)%belt.Giants;
                    if(math.distance(DebrisField.Track(belt,slot,epoch).position,ship)<=Reach) hits.Add(Great(i,slot));
                }
            }
        }

        // What to mark now, from the middle of the world: the belt from outside,
        // from inside the nearest great rock. Nothing unfound or out of reach.
        internal (bool great,double3 at)? Mark(int world,double3 ship,double epoch)
        {
            for(int i=0;i<DebrisField.Belts.Length;i++)
            {
                var belt=DebrisField.Belts[i];
                if(belt.World!=world) continue;
                if(!DebrisField.Among(belt,ship))
                {
                    var stream=Stream(belt,ship);
                    if(found.Contains(Belt(i)) && math.distance(stream,ship)<=Reach) return (false,stream);
                    continue;
                }
                if(belt.Giants==0) continue;
                double best=Reach;
                double3? at=null;
                int near=DebrisField.Closest(belt,ship,epoch);
                for(int k=near-1;k<=near+1;k++)
                {
                    int slot=(k+belt.Giants)%belt.Giants;
                    if(!found.Contains(Great(i,slot))) continue;
                    var rock=DebrisField.Track(belt,slot,epoch).position;
                    double range=math.distance(rock,ship);
                    if(range<=best) (best,at)=(range,rock);
                }
                if(at is { } there) return (true,there);
            }
            return null;
        }
    }

    public sealed partial class Expedition
    {
        internal readonly RockFinds Rocks=new();
        readonly List<int> rockHits=new();

        // One scan from orbit. False when nothing lies within its reach.
        internal bool ScanRocks()
        {
            if(!InOrbit || Path==null) return false;
            RockFinds.Scan(Path.World,Path.RelativePosition,Path.Epoch,rockHits);
            var news=rockHits.FindAll(Rocks.Add);
            if(news.Count>0) Crew?.Get<CrewRocks>()?.Found(news);
            return rockHits.Count>0;
        }
    }
}
