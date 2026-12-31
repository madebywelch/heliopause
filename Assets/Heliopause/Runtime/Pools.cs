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
        public bool Seep, Deep;
        internal readonly int World => Kind==Brine ? OchreStorms.World : 0;
        internal readonly Place Place => new(World,East,North,0);
        internal readonly (int,int,int) Key => (Kind,East,North);
        internal readonly bool Valid => Kind is Brine or Oil && (!Seep || Kind==Oil) && (!Deep || Kind==Oil && !Seep) && Place.Valid(World,East,North);
        readonly uint Seed => OceanWorld.SiteSeed(World,East,North);
        internal readonly float Depth => Kind==Brine ? 15 : Seep ? 18 : Deep ? 90 : Seed%5==0 ? 300 : 12+Seed%14;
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
        // A saved bore or drawdown is evidence even where today's survey
        // predicts nothing. Keep its address until the expedition changes.
        readonly Dictionary<(int,int,int),Pool> known=new();
        // Reset gives a joining pilot the first seep's address, but only
        // the bed report carries what a canister has already taken.
        internal IEnumerable<Pool> Known
        {
            get
            {
                if(seep.Seep) yield return seep;
                foreach(var bed in known.Values) yield return bed;
            }
        }

        internal void Remember(Pool bed)
        {
            if(bed.Key==seep.Key || !known.TryAdd(bed.Key,bed)) return;
            surveyed=(-1,0,0,0);
            window=(-1,0,0);
        }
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
            set { known.Clear(); seep=value; surveyed=(-1,0,0,0); window=(-1,0,0); }
        }

        // The seep proves this field within 750 m. Survey once on departure
        // and keep the address even if a later flight loads different terrain.
        internal Pool Prospect()
        {
            if(!seep.Seep) return default;
            const int step=OceanWorld.Spacing;
            for(int i=0;i<512;i++)
            {
                uint seed=OceanWorld.SiteSeed(0,seep.East^0x719a,seep.North+i);
                int dx=((int)(seed&255)-128)*step, dz=((int)((seed>>8)&255)-128)*step;
                if(dx*dx+dz*dz<120*120) continue;
                int x=seep.East+dx, z=seep.North+dz;
                float height=GroundLedger.Top(0,x,z,OceanWorld.IntactHeight(0,x,z,0)+ImpactField.Sample(0,x,z));
                if(height<3 || height>80 || !LandingSite.Survey(0,x,z,height,out _,out _)) continue;
                var bed=new Pool { Kind=Pool.Oil, East=x, North=z, Deep=true };
                if(bed.Valid && (!Near(bed.Place,out _,out var offset) || offset.sqrMagnitude>80*80)) return bed;
            }
            return default;
        }

        void Search(int world,int x,int z)
        {
            if(window==(world,x,z)) return;
            window=(world,x,z);
            Begin(world,beds);
            Collect(world,x,z,4,beds);
        }

        void Begin(int world,List<Pool> found)
        {
            found.Clear();
            if(seep.Kind!=0 && world==seep.World) found.Add(seep);
            foreach(var bed in known.Values)
                if(bed.World==world) found.Add(bed);
        }

        // USGS OFR 2013-1006 and Bulletin 2007. Salt-bearing basins stand
        // in for closed drainage. In oil basins, favour traps on fold flanks.
        static float Chance(int world,in Cause land)
        {
            if(world==OchreStorms.World) return land.Basin*land.Salt;
            float flank=4*land.Fold*(1-land.Fold);
            return land.Basin*(.55f+.45f*flank);
        }

        static (int east,int north) ProspectAt(int world,int i,int j,bool corner)
        {
            uint seed=OceanWorld.SiteSeed(world,i^(corner?0x48a3:0x2570),j);
            return corner ? (i*Spacing+384+(int)(seed&255),j*Spacing+384+(int)((seed>>8)&255))
                : (i*Spacing+(int)(seed&511)-256,j*Spacing+(int)((seed>>9)&511)-256);
        }

        // Oil leaks where a low sedimentary basin meets broken rock. Keep
        // the vent on dry, walkable ground even at the edge of a marsh.
        static Pool Leak(int east,int north)
        {
            float height=OceanWorld.IntactHeight(0,east,north,4);
            if(height is <3 or >80) return default;
            var land=OceanWorld.Causes(0,east,north);
            float trap=Math.Max(Chance(0,land),(.45f+.35f*land.Fold)*(1-land.Volcanic)*Math.Clamp((50-height)/30,0,1));
            if((OceanWorld.SiteSeed(0,east,north)>>8)>=trap*16777216f) return default;
            float h=OceanWorld.IntactHeight(0,east+4,north+4,0);
            if(h<2 || Math.Abs(h-height)>2 ||
                Math.Abs(OceanWorld.IntactHeight(0,east+8,north+4,0)-h)>1 ||
                Math.Abs(OceanWorld.IntactHeight(0,east+4,north+8,0)-h)>1) return default;
            return new Pool { Kind=Pool.Oil, East=east, North=north, Seep=true };
        }

        // Both lattices keep their prospects well inside their own cell.
        // One shader vent suffices near the feet. Never scan a whole field
        // for each plant, footstep or canister stroke.
        [ThreadStatic] static (ulong key,int x,int z,Pool bed) last;
        internal static Pool Vent(double east,double north)
        {
            for(int k=0;k<2;k++)
            {
                int i=(int)Math.Round(east/Spacing-.5*k), j=(int)Math.Round(north/Spacing-.5*k);
                var (x,z)=ProspectAt(0,i,j,k!=0);
                if(Math.Abs(east-x)>100 || Math.Abs(north-z)>100) continue;
                ulong key=OceanWorld.GroundKey(0);
                if(last.key!=key || last.x!=x || last.z!=z) last=(key,x,z,Leak(x,z));
                return last.bed;
            }
            return default;
        }

        internal static Pool NearestVent(double east,double north,float radius)
        {
            int x=(int)Math.Round(east/Spacing), z=(int)Math.Round(north/Spacing);
            Pool best=default;
            double limit=radius*radius;
            for(int i=x-2;i<=x+2;i++)
            for(int j=z-2;j<=z+2;j++)
            for(int k=0;k<2;k++)
            {
                var (e,n)=ProspectAt(0,i,j,k!=0);
                double d=(e-east)*(e-east)+(n-north)*(n-north);
                if(d>limit || Leak(e,n) is not { Seep:true } bed) continue;
                best=bed;
                limit=d;
            }
            return best;
        }

        void Collect(int world,int x,int z,int span,List<Pool> found)
        {
            for(int i=x-span;i<=x+span;i++)
                for(int j=z-span;j<=z+span;j++)
                {
                    TryBed(ProspectAt(world,i,j,false));
                    TryBed(ProspectAt(world,i,j,true));
                }

            void TryBed((int east,int north) at)
            {
                var (east,north)=at;
                var bed=new Pool { Kind=world==0 ? Pool.Oil : Pool.Brine, East=east, North=north };
                if(!bed.Valid || known.ContainsKey(bed.Key)) return;
                if(Strata.Regional(world) && Leak(east,north) is { Seep:true } vent)
                {
                    found.Add(vent);
                    return;
                }
                bool proven=false;
                if(world==0 && seep.Kind!=0)
                {
                    double dx=east-seep.East, dz=north-seep.North;
                    if(Math.Abs(dx)<80 && Math.Abs(dz)<80) return;
                    // The first seep proves a small local field even where
                    // the regional basin model misses the landing valley.
                    proven=dx*dx+dz*dz<=750*750;
                }
                float height=OceanWorld.IntactHeight(world,east,north,4);
                if(height<3 || height>(world==0?80:24)) return;
                if(!proven)
                {
                    float chance=Chance(world,OceanWorld.Causes(world,east,north));
                    if((OceanWorld.SiteSeed(world,east,north)>>8)>=chance*16777216f) return;
                }
                found.Add(bed);
            }
        }

        // A pulse does not move the WELL window. Include the outermost
        // prospects even when the ship is halfway to the next cell.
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
                Begin(world,survey);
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

        // Change the bed reading alone. Only Fill, Move and Return transfer liquid.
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

        internal int Fill(in Pool bed,int wanted,ref ItemStack can)
        {
            if(Survey!=Replay.Local || !bed.Seep || !bed.Valid || can.Item!=Inventory.Tool.Canister || !can.Valid) return 0;
            int used=Used(bed);
            int grams=Math.Min(wanted,Math.Min(bed.Stock-used,ItemStack.OilCapacity-(int)can.Charge));
            if(grams<=0) return 0;
            can.Charge+=grams;
            SetUsed(bed,used+grams);
            Availability?.Invoke(bed,used+grams);
            return grams;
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
