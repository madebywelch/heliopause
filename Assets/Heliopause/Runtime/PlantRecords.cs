using System;
using System.Collections.Generic;
using Change=Heliopause.CrewPlants.Change;
using Site=System.ValueTuple<int,int,int>;

namespace Heliopause
{
    // Every write goes through the indexer, Remove or Clear, so the lookups
    // below cannot drift from the records. They replace walks over all plants,
    // which hundreds of pilots paid for on every lift and every update.
    internal abstract class PlantRecords
    {
        readonly Dictionary<Site,Change> records=new();
        // The rules give a pilot one plant and one runner at most.
        readonly Dictionary<int,Site> hands=new();

        internal int Count => records.Count;
        internal Dictionary<Site,Change>.ValueCollection Values => records.Values;
        internal bool ContainsKey(Site donor) => records.ContainsKey(donor);
        internal bool TryGetValue(Site donor,out Change plant) => records.TryGetValue(donor,out plant);

        internal Change this[Site donor]
        {
            get => records[donor];
            set
            {
                if(records.TryGetValue(donor,out var old))
                {
                    // Meters and bites write often and move nothing.
                    if(old.carrier==value.carrier && SamePlace(old,value)) { records[donor]=value; return; }
                    Drop(donor,old,value);
                }
                records[donor]=value;
                if(value.carrier>=0) hands[value.carrier]=donor;
                Enter(donor,value);
            }
        }

        internal void Add(Site donor,Change plant)
        {
            if(records.ContainsKey(donor)) throw new ArgumentException("Plant already recorded");
            this[donor]=plant;
        }

        internal bool Remove(Site donor)
        {
            if(!records.Remove(donor,out var old)) return false;
            Drop(donor,old);
            return true;
        }

        internal virtual void Clear()
        {
            records.Clear();
            hands.Clear();
        }

        internal bool Carrying(int peer) => hands.ContainsKey(peer);
        internal bool Carried(int peer,out Change plant) => Find(hands,peer,out plant);

        protected bool Find<K>(Dictionary<K,Site> index,K key,out Change plant)
        {
            plant=default;
            return index.TryGetValue(key,out var donor) && records.TryGetValue(donor,out plant);
        }

        void Drop(Site donor,in Change old,in Change next=default)
        {
            if(old.carrier>=0) Release(hands,old.carrier,donor);
            Leave(donor,old,next);
        }

        // A newer owner of the same key keeps it.
        protected static bool Release<K>(Dictionary<K,Site> index,K key,Site donor) =>
            index.TryGetValue(key,out var owner) && owner==donor && index.Remove(key);

        protected static void Join<K>(Dictionary<K,HashSet<Site>> groups,K key,Site donor)
        {
            if(!groups.TryGetValue(key,out var group)) groups[key]=group=new();
            group.Add(donor);
        }

        protected static void Part<K>(Dictionary<K,HashSet<Site>> groups,K key,Site donor)
        {
            if(groups.TryGetValue(key,out var group) && group.Remove(donor) && group.Count==0) groups.Remove(key);
        }

        protected abstract bool SamePlace(in Change a,in Change b);
        protected abstract void Enter(Site donor,in Change plant);
        protected abstract void Leave(Site donor,in Change plant,in Change next);
    }

    internal sealed class SedgeRecords : PlantRecords
    {
        readonly Dictionary<Site,Site> beds=new();
        readonly Dictionary<int,Site> cases=new();
        // Lifted plants by each pilot who carries, keeps or houses them.
        readonly Dictionary<int,HashSet<Site>> wards=new();
        // North wraps on the ground. Filter by metre of east only, then
        // let OverlapsCase apply the world's wrap and the exact clearances.
        readonly Dictionary<(int deck,int east),HashSet<Site>> parked=new();
        readonly HashSet<Site> metered=new();

        static (int deck,int east) Strip(KeeperCase.Spot spot) =>
            (spot.deck,(int)Math.Floor(spot.point.East));

        internal bool Overlaps(KeeperCase.Spot spot)
        {
            var (deck,east)=Strip(spot);
            for(int i=-1;i<=1;i++)
                if(parked.TryGetValue((deck,east+i),out var donors))
                    foreach(var donor in donors)
                        if(FloraField.OverlapsCase(spot,this[donor].spot)) return true;
            return false;
        }

        internal void CollectMetered(List<Change> found)
        {
            foreach(var donor in metered) found.Add(this[donor]);
        }

        // No case number below this one is free.
        int free=1;

        internal bool InBed(Site bed,out Change plant) => Find(beds,bed,out plant);
        internal bool InCase(int id,out Change plant) => Find(cases,id,out plant);

        // Removal leaves holes. A case in a glove or on a deck must keep its ID.
        internal int FreeCase()
        {
            while(cases.ContainsKey(free)) free++;
            return free<=FloraField.MaxSedges?free:0;
        }

        internal void CollectWards(int peer,List<Change> found)
        {
            if(!wards.TryGetValue(peer,out var donors)) return;
            foreach(var donor in donors) found.Add(this[donor]);
        }

        internal override void Clear()
        {
            base.Clear();
            beds.Clear();
            cases.Clear();
            wards.Clear();
            parked.Clear();
            metered.Clear();
            free=1;
        }

        protected override bool SamePlace(in Change a,in Change b) =>
            a.Bed==b.Bed && a.caseId==b.caseId && a.keeper==b.keeper && a.spot.deck==b.spot.deck &&
            a.loose==b.loose && (a.carrier!=Change.Parked || Strip(a.spot)==Strip(b.spot));

        protected override void Enter(Site donor,in Change plant)
        {
            beds[plant.Bed]=donor;
            if(plant.caseId>0) cases[plant.caseId]=donor;
            if(!plant.OffGround) return;
            if(plant.carrier==Change.Parked)
            {
                Join(parked,Strip(plant.spot),donor);
                if(plant.spot.deck>=0) metered.Add(donor);
            }
            else if(!plant.loose) metered.Add(donor);
            Join(wards,plant.keeper,donor);
            if(plant.carrier>=0) Join(wards,plant.carrier,donor);
            else Join(wards,plant.spot.deck,donor);
        }

        protected override void Leave(Site donor,in Change plant,in Change next)
        {
            Release(beds,plant.Bed,donor);
            // Moving a plant keeps its case. Rewinding for every move would
            // make the next lift search through occupied IDs again.
            if(plant.caseId!=next.caseId && plant.caseId>0 && Release(cases,plant.caseId,donor))
                free=Math.Min(free,plant.caseId);
            if(!plant.OffGround) return;
            if(plant.carrier==Change.Parked) Part(parked,Strip(plant.spot),donor);
            metered.Remove(donor);
            Part(wards,plant.keeper,donor);
            Part(wards,plant.carrier>=0?plant.carrier:plant.spot.deck,donor);
        }
    }

    internal sealed class ReedRecords : PlantRecords
    {
        // Planted runners along the margins by square metre. The few at the
        // mouth stay out, their origin belongs to the active terrain.
        readonly Dictionary<(int,int),HashSet<Site>> planted=new();

        // Every planted runner that can stand within a metre of this point.
        internal void CollectRunners(double east,double north,List<Change> found)
        {
            for(int slot=0;slot<FloraField.ReedSlots;slot++)
                if(TryGetValue((0,0,slot),out var bed) && bed.carrier==-2) found.Add(bed);
            var (x,z)=((int)Math.Floor(east),(int)Math.Floor(north));
            for(int i=-1;i<=1;i++)
            for(int j=-1;j<=1;j++)
                if(planted.TryGetValue((x+i,z+j),out var donors))
                    foreach(var donor in donors) found.Add(this[donor]);
        }

        static (int,int) Cell(in Change bed) =>
            ((int)Math.Floor(bed.ReedOriginX+bed.bedX*.1),(int)Math.Floor(bed.ReedOriginZ+bed.bedZ*.1));

        internal override void Clear()
        {
            base.Clear();
            planted.Clear();
        }

        protected override bool SamePlace(in Change a,in Change b) => a.bedX==b.bedX && a.bedZ==b.bedZ;

        protected override void Enter(Site donor,in Change bed)
        {
            if(bed.Margin && bed.carrier==-2) Join(planted,Cell(bed),donor);
        }

        protected override void Leave(Site donor,in Change bed,in Change next)
        {
            if(bed.Margin && bed.carrier==-2) Part(planted,Cell(bed),donor);
        }
    }
}
