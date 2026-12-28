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

        internal Pool First
        {
            get => seep;
            set { seep=value; window=(-1,0,0); }
        }

        void Search(int world,int x,int z)
        {
            if(window==(world,x,z)) return;
            window=(world,x,z);
            beds.Clear();
            if(seep.Kind!=0 && world==seep.World) beds.Add(seep);
            for(int i=x-4;i<=x+4;i++)
                for(int j=z-4;j<=z+4;j++)
                {
                    uint seed=OceanWorld.SiteSeed(world,i^0x2570,j);
                    int east=i*Spacing+(int)(seed&511)-256;
                    int north=j*Spacing+(int)((seed>>9)&511)-256;
                    if(!Place.Valid(world,east,north)) continue;
                    if(world==0 && seep.Kind!=0 && Math.Abs(east-seep.East)<80 && Math.Abs(north-seep.North)<80) continue;
                    float height=OceanWorld.IntactHeight(world,east,north,4);
                    if(height<3 || height>(world==0?80:24)) continue;
                    beds.Add(new Pool { Kind=world==0 ? Pool.Oil : Pool.Brine, East=east, North=north });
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

        internal bool Restore(Drawdown[] saved)
        {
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
            if(used==amount) log.Remove(bed.Key);
            else log[bed.Key]=new Drawdown { Bed=bed, Grams=used-amount };
            ship.Grams-=amount;
            if(ship.Grams==0) ship.Kind=0;
            return amount;
        }

        internal int Move(in Pool bed,int wanted,ref WellState ship)
        {
            int used=Used(bed);
            int amount=Math.Min(wanted,Math.Min(bed.Stock-used,ship.Room(bed.Kind)));
            if(amount<=0 || !bed.Valid) return 0;
            log[bed.Key]=new Drawdown { Bed=bed, Grams=used+amount };
            ship.Kind=bed.Kind;
            ship.Grams+=amount;
            return amount;
        }
    }
}
