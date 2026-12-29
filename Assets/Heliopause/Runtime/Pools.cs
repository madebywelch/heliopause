using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A lens has one address, independent of the ship's origin and of where in
    // the lens a crew drilled. The first seep belongs to the expedition's
    // original clearing. A later port never moves it.
    [Serializable]
    internal struct Pool
    {
        internal const int Brine=1, Oil=2;
        public int Kind, East, North;
        public bool Seep;
        internal readonly int World => Kind==Brine ? OchreStorms.World : 0;
        internal readonly Place Place => new(World,East,North,0);
        internal readonly (int,int,int) Key => (Kind,East,North);
        internal readonly bool Valid => Kind is Brine or Oil && (!Seep || Kind==Oil) && Place.Valid(World,East,North);
        readonly uint Seed => OceanWorld.SiteSeed(World,East,North);
        internal readonly float Depth => Kind==Brine ? 15 : Seep ? 18 : Seed%5==0 ? 300 : 12+Seed%14;
        internal readonly float Radius => Seep ? 6 : 10+(Seed%23);
        // The porous bed holds about 115 tonnes under a 10 m radius.
        // Only seven tenths can be recovered. All transfers are whole grams.
        internal readonly int Stock => Seep ? 80500000 : (int)(805000*Radius*Radius);
        internal readonly int Rate => Kind==Brine ? 50000 : 29050;
        internal static int Density(int kind) => kind==Oil ? 830 : 1200;
        internal static string Name(int kind) => kind==Oil ? "LIGHT OIL" : kind==Brine ? "LITHIUM BRINE" : "EMPTY";
    }

    internal sealed class Pools
    {
        const int Spacing=1024, Range=3000;
        Pool seep;
        // Surveying the terrain is the expensive part. Reuse one window until
        // the ship crosses a whole cell. No terrain edits move a buried bed.
        readonly List<Pool> beds=new();
        (int world,int x,int z) window=(-1,0,0);

        readonly List<Pool> survey=new();
        readonly List<float> distances=new();
        (int world,ulong ground,int x,int z) surveyed=(-1,0,0,0);

        internal Pool First
        {
            get => seep;
            set { seep=value; surveyed=(-1,0,0,0); window=(-1,0,0); }
        }

        void Search(int world,int x,int z)
        {
            if(window==(world,x,z)) return;
            window=(world,x,z);
            beds.Clear();
            if(seep.Kind!=0 && world==seep.World) beds.Add(seep);
            Collect(world,x,z,4,beds);
        }

        void Collect(int world,int x,int z,int span,List<Pool> found)
        {
            for(int i=x-span;i<=x+span;i++)
                for(int j=z-span;j<=z+span;j++)
                {
                    uint seed=OceanWorld.SiteSeed(world,i^0x2570,j);
                    int east=i*Spacing+(int)(seed&511)-256;
                    int north=j*Spacing+(int)((seed>>9)&511)-256;
                    if(!Place.Valid(world,east,north)) continue;
                    if(world==0 && seep.Kind!=0 && Math.Abs(east-seep.East)<80 && Math.Abs(north-seep.North)<80) continue;
                    float height=OceanWorld.IntactHeight(world,east,north,4);
                    if(height<3 || height>(world==0?80:24)) continue;
                    found.Add(new Pool { Kind=world==0 ? Pool.Oil : Pool.Brine, East=east, North=north });
                }
        }

        // A pulse does not move the WELL window. At the edge of the origin
        // cell a bed five cells away can be only 4352 m from the ship.
        internal void Scan(in Place origin,float radius,PoolStore store,List<Pool> results)
        {
            results.Clear();
            int world=origin.World;
            if(world is not (0 or OchreStorms.World) || !(radius>0 && radius<=4500) || store==null) return;
            int x=(int)Math.Round(origin.East/Spacing), z=(int)Math.Round(origin.North/Spacing);
            var key=(world,OceanWorld.GroundKey(world),x,z);
            if(surveyed!=key)
            {
                const int span=5;
                survey.Clear();
                if(seep.Kind!=0 && world==seep.World) survey.Add(seep);
                Collect(world,x,z,span,survey);
                // The grid ends at the longitude seam, but distance wraps.
                double edge=Math.PI*OceanWorld.RadiusOf(world);
                if(Math.Abs(z*Spacing)+span*Spacing>=edge)
                    Collect(world,x,-Math.Sign(z)*(int)Math.Round(edge/Spacing),span,survey);
                surveyed=key;
            }

            var surface=new Place(world,origin.East,origin.North,0);
            distances.Clear();
            foreach(var bed in survey)
            {
                if(!CrewCoordinates.Translate(surface,bed.Place,out var delta,out _) || delta.y< -10) continue;
                delta.y=0;
                float d=delta.sqrMagnitude;
                if(d>radius*radius || store.Used(bed)>=bed.Stock) continue;
                int i=distances.Count;
                while(i>0 && distances[i-1]>d) i--;
                distances.Insert(i,d);
                results.Insert(i,bed);
            }
        }

        // At the bore axis, in the horizontal plane. Ship altitude does not
        // change the deposit selected, or the distance to steer.
        internal bool Near(in Place bore,out Pool bed,out Vector3 offset)
        {
            bed=default;
            offset=default;
            if(bore.World is not (0 or OchreStorms.World)) return false;
            var origin=new Place(bore.World,bore.East,bore.North,0);
            Search(origin.World,(int)Math.Round(origin.East/Spacing),(int)Math.Round(origin.North/Spacing));
            float best=Range*Range;
            foreach(var possible in beds)
            {
                if(!CrewCoordinates.Translate(origin,possible.Place,out var delta,out _) || delta.y< -10) continue;
                delta.y=0;
                if(delta.sqrMagnitude>=best) continue;
                best=delta.sqrMagnitude;
                offset=delta;
                bed=possible;
            }
            return bed.Kind!=0;
        }
    }

    [Serializable]
    internal struct Drawdown
    {
        public Pool Bed;
        public int Grams;
    }

    // Only the host or a solo pilot settles a draw. Even when two pumps
    // run dry on the same step they cannot both get the last gram.
    internal sealed class PoolStore
    {
        readonly Dictionary<(int,int,int),Drawdown> log=new();
        internal int Used(in Pool bed) => log.TryGetValue(bed.Key,out var row) ? row.Grams : 0;

        internal event Action<Pool,int> Availability;
        internal enum Replay { Local, Waiting, Receiving, Complete }
        internal Replay Survey;
        internal bool SurveyReady => Survey is Replay.Local or Replay.Complete;
        internal uint SurveyRevision {get;private set;}

        // Change the bed reading alone. Only Move and Return transfer liquid.
        internal void SetUsed(in Pool bed,int used)
        {
            if(used==0) log.Remove(bed.Key);
            else log[bed.Key]=new Drawdown { Bed=bed, Grams=used };
        }

        internal bool Restore(Drawdown[] saved)
        {
            // A whole replay can arrive between two ticks of a pulse.
            SurveyRevision++;
            if(Survey!=Replay.Local) Survey=Replay.Waiting;
            log.Clear();
            if(saved==null) return true;
            foreach(var row in saved)
                if(!row.Bed.Valid || row.Grams<=0 || row.Grams>row.Bed.Stock || !log.TryAdd(row.Bed.Key,row))
                {
                    log.Clear();
                    return false;
                }
            return true;
        }

        internal Drawdown[] Capture()
        {
            var rows=new Drawdown[log.Count];
            log.Values.CopyTo(rows,0);
            return rows;
        }

        internal int Return(in Pool bed,int wanted,ref WellState ship)
        {
            int used=Used(bed);
            int amount=Math.Min(wanted,Math.Min(used,ship.Grams));
            if(amount<=0 || bed.Kind!=ship.Kind) return 0;
            SetUsed(bed,used-amount);
            ship.Grams-=amount;
            if(ship.Grams==0) ship.Kind=0;
            if(used==bed.Stock) Availability?.Invoke(bed,used-amount);
            return amount;
        }

        internal int Move(in Pool bed,int wanted,ref WellState ship)
        {
            int used=Used(bed);
            int amount=Math.Min(wanted,Math.Min(bed.Stock-used,ship.Room(bed.Kind)));
            if(amount<=0 || !bed.Valid) return 0;
            SetUsed(bed,used+amount);
            ship.Kind=bed.Kind;
            ship.Grams+=amount;
            if(used+amount==bed.Stock) Availability?.Invoke(bed,bed.Stock);
            return amount;
        }
    }
}
