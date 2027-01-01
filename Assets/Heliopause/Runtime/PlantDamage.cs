using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;
using Change=Heliopause.CrewPlants.Change;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        internal readonly FloraHistory Flora=new();
    }

    // Solo play, host replay and saves share the same oldest-first records.
    internal sealed class FloraHistory
    {
        internal readonly FloraTread tread=new();
        internal readonly Queue<Change> Timber=new();
        internal readonly Dictionary<(int,uint,int,int),Change> confirmed=new();
        internal readonly Queue<(uint seed,int x,int z)> shedRoots=new();
        internal readonly Dictionary<(uint seed,int x,int z),byte> stripped=new();
        internal readonly ReedRecords reedBeds=new();
        internal readonly SedgeRecords sedges=new();
        internal readonly Dictionary<(int,int,int),Change> takes=new();

        internal bool Remember(in Change cut,out Change expired)
        {
            expired=default;
            if(!confirmed.TryAdd(cut.Key,cut)) return false;
            if(Timber.Count==FloraField.MaxLogs)
            {
                expired=Timber.Dequeue();
                confirmed.Remove(expired.Key);
            }
            Timber.Enqueue(cut);
            return true;
        }

        // Repeated brushes extend the mask without extending its lifetime.
        internal bool Strip(ref Change c,out Change expired)
        {
            expired=default;
            var key=(c.seed,c.x,c.z);
            stripped.TryGetValue(key,out byte previous);
            c.mask|=previous;
            if(c.mask==previous) return false;
            if(previous==0)
            {
                if(shedRoots.Count==FloraField.MaxLogs) expired=RemovePlume();
                shedRoots.Enqueue(key);
            }
            stripped[key]=c.mask;
            return true;
        }

        internal Change RemovePlume()
        {
            var key=shedRoots.Dequeue();
            stripped.Remove(key);
            return Plume(key);
        }

        internal Change Plume((uint seed,int x,int z) key) => new()
        {
            kind=1,planet=2,seed=key.seed,x=key.x,z=key.z,mask=stripped.GetValueOrDefault(key)
        };

        internal List<Change> Snapshot()
        {
            var snapshot=new List<Change>(Timber);
            foreach(var key in shedRoots) snapshot.Add(Plume(key));
            return snapshot;
        }
    }

    public sealed partial class FloraField
    {
        internal const int MaxLogs=1024;
        FloraHistory history => game.Flora;
        internal Queue<Change> Timber => history.Timber;
        Queue<(uint seed,int x,int z)> shedRoots => history.shedRoots;

        internal bool ApplyStrip(ref Change c)
        {
            if(!history.Strip(ref c,out var expired)) return false;
            ShowStrip(c,expired);
            return true;
        }

        internal void ShowStrip(in Change c,in Change expired)
        {
            if(expired.kind==1) RefreshTree(expired);
            RefreshTree(c);
        }

        // Version one wrote zero in the existing time slot for every log.
        internal const byte PlantFormat=9;
        // Format four extends each 60 byte plug with identity, revision and location.
        // Format five appends the player takes, one 24 byte address and year each.
        // Format six appends each visited crown with its landing, next dawn and balance.
        // Format seven adds reserve, keeper and last supply to each case.
        // Format eight appends a byte count and 39 bytes per Pipereed slot.
        // Format nine stores the donor patch and a ushort count.
        const int MaxBytes=13+MaxLogs*(82+23)+MaxSedges*128+MaxTakes*24+MaxDrinks*33+MaxReeds*47;

        internal string CaptureDamage()
        {
            PruneDrinks(BinarySystem.Time);
            if(Timber.Count+shedRoots.Count+sedges.Count+takes.Count+drinks.Count+reedBeds.Count==0) return null;
            using var stream=new MemoryStream(13+Timber.Count*82+shedRoots.Count*23+sedges.Count*128+takes.Count*24+drinks.Count*33+reedBeds.Count*47);
            using var writer=new BinaryWriter(stream);
            byte format=reedBeds.Count>0?PlantFormat:sedges.Count>0?(byte)7:drinks.Count>0?(byte)6:takes.Count>0?(byte)5:(byte)2;
            writer.Write(format);
            writer.Write((ushort)Timber.Count);
            writer.Write((ushort)shedRoots.Count);
            if(format>=3) writer.Write((ushort)sedges.Count);
            if(format>=5) writer.Write((ushort)takes.Count);
            if(format>=6) writer.Write((ushort)drinks.Count);
            if(format>=8) writer.Write((ushort)reedBeds.Count);
            foreach(var tree in Timber)
            {
                var rest=tree;
                if(rest.planet!=0) rest.time=0;
                rest.Write(writer);
            }
            foreach(var key in shedRoots) history.Plume(key).Write(writer);
            foreach(var plug in sedges.Values)
            {
                // A guest number can belong to someone else next flight.
                var saved=plug;
                if(saved.carrier>0 || saved.carrier==Change.Parked && saved.spot.deck>0) saved.RecoverPlant();
                if(saved.keeper>0) saved.keeper=-1;
                saved.suppliedW=0;
                saved.Write(writer);
            }
            foreach(var take in takes.Values) take.Write(writer);
            foreach(var drink in drinks.Values) drink.Write(writer);
            foreach(var reed in reedBeds.Values)
            {
                var saved=reed;
                if(saved.carrier>0) saved.carrier=-1;
                saved.Write(writer);
            }
            return Convert.ToBase64String(stream.GetBuffer(),0,(int)stream.Length);
        }

        internal void ClearHistory()
        {
            nutStands.Clear();
            takes.Clear();
            drinks.Clear();
            nextExpiry=double.PositiveInfinity;
            reedBeds.Clear();
            ClearSedge();
            while(Timber.TryDequeue(out var tree)) Forget(tree);
            history.confirmed.Clear();
            while(shedRoots.Count>0) RefreshTree(history.RemovePlume());
        }

        internal void RestoreDamage(string data)
        {
            ClearHistory();
            // Remaining roots are guest predictions. Switching to a new flight
            // releases them too, while a socket repair keeps them in play.
            if(fallen.Count>0)
                foreach(var (planet,terrain,x,z) in new List<(int,uint,int,int)>(fallen.Keys))
                    Forget(new Change {planet=planet,seed=terrain,x=x,z=z});
            if(string.IsNullOrEmpty(data)) return;
            if(!LoadDamage(data))
                Debug.LogWarning("Plant history could not be read. Restoring wild growth.");
        }

        // Fully validate before touching a single root. A damaged optional
        // section should not abandon the rest of a pilot's flight.
        bool LoadDamage(string data)
        {
            if(data.Length>4*((MaxBytes+2)/3)) return false;
            var bytes=new byte[data.Length/4*3];
            if(!Convert.TryFromBase64String(data,bytes,out int length) || length<5) return false;
            using var stream=new MemoryStream(bytes,0,length,false);
            using var reader=new BinaryReader(stream);
            byte format=reader.ReadByte();
            if(format is <1 or >PlantFormat || format>=3 && length<7 || format>=5 && length<9 || format>=6 && length<11 || format>=8 && length<(format>=9?13:12)) return false;
            int trees=reader.ReadUInt16(),roots=reader.ReadUInt16();
            int plugs=format>=3?reader.ReadUInt16():0;
            int picked=format>=5?reader.ReadUInt16():0;
            int blooms=format>=6?reader.ReadUInt16():0;
            int reedsCount=format>=9?reader.ReadUInt16():format>=8?reader.ReadByte():0;
            if(reedsCount>(format>=9?MaxReeds:ReedSlots) || trees>MaxLogs || roots>MaxLogs || plugs>MaxSedges || picked>MaxTakes || blooms>MaxDrinks ||
                length!=stream.Position+trees*82+roots*23+plugs*(format>=7?128:format>=4?112:60)+picked*24+blooms*33+reedsCount*(format>=9?47:39)) return false;
            var seen=new HashSet<(int,uint,int,int)>();
            var donors=new HashSet<(int,int,int)>();
            var beds=new HashSet<(int,int,int)>();
            var cases=new HashSet<int>();
            var crowns=new HashSet<(uint,int,int,int)>();
            bool carrying=false;
            var slots=new HashSet<(int,int,int)>();
            var entries=new Change[trees+roots+plugs+picked+blooms+reedsCount];
            for(int i=0;i<entries.Length;i++)
            {
                if(i==trees) seen.Clear();
                // Reject the wrong variant before reading its variable tail.
                if(bytes[stream.Position]!=(i<trees?0:i<trees+roots?1:i<trees+roots+plugs?Change.Sedge:i<trees+roots+plugs+picked?Change.Nuts:i<entries.Length-reedsCount?Change.Bloom:Change.Reed)) return false;
                var entry=Change.Read(reader,format);
                if(entry.removed || !entry.Valid()) return false;
                if(entry.kind==Change.Bloom)
                {
                    if(!crowns.Add(entry.Crown)) return false;
                }
                else if(entry.kind==Change.Nuts)
                {
                    if(i==trees+roots+plugs) donors.Clear();
                    if(!donors.Add(entry.Donor)) return false;
                }
                else if(entry.kind==Change.Reed)
                {
                    if(format<9 && entry.Margin || !slots.Add(entry.Donor) || entry.carrier>0 || entry.carrier==0 && carrying) return false;
                    carrying|=entry.carrier==0;
                }
                else if(entry.kind==Change.Sedge)
                {
                    if(format<4) entry.caseId=i-trees-roots+1;
                    if(entry.loose && entry.carrier!=0 || entry.caseId<=0 || entry.caseId>MaxSedges || !cases.Add(entry.caseId) ||
                        entry.carrier==Change.Parked && entry.spot.deck>0) return false;
                    if(!donors.Add(entry.Donor) || !beds.Add(entry.Bed) || entry.carrier>0 ||
                        entry.carrier==0 && carrying) return false;
                    carrying|=entry.carrier==0;
                }
                else if(entry.time!=0 && (format==1 || entry.planet!=0) || !seen.Add(entry.Key)) return false;
                entries[i]=entry;
            }
            foreach(var item in entries)
            {
                if(item.seed!=Seed(item.planet)) continue;
                var c=item;
                if(c.kind==0) ApplyFall(c,0,settled:true);
                else if(c.kind==Change.Bloom) RecordDrink(c);
                else if(c.kind==Change.Reed) reedBeds[c.Donor]=c;
                else if(c.kind==Change.Sedge) PutSedge(c);
                else if(c.kind==Change.Nuts) RememberTake(c);
                else ApplyStrip(ref c);
            }
            return true;
        }
    }
}
