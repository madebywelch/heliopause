using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;
using Change=Heliopause.CrewPlants.Change;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // The same oldest-first order drives solo saves and host replay.
        // Repeated brushes on a root only extend its mask, never its lifetime.
        internal const int MaxLogs=1024;
        internal readonly Queue<Change> Timber=new();
        readonly Queue<(uint seed,int x,int z)> shedRoots=new();

        internal bool ApplyStrip(ref Change c)
        {
            var key=(c.seed,c.x,c.z);
            if(!stripped.TryGetValue(key,out byte previous))
            {
                if(shedRoots.Count==MaxLogs) RegrowPlumes(shedRoots.Dequeue());
                shedRoots.Enqueue(key);
            }
            c.mask|=previous;
            if(c.mask==previous) return false;
            stripped[key]=c.mask;
            RefreshTree(c);
            return true;
        }

        void RegrowPlumes((uint seed,int x,int z) key)
        {
            stripped.Remove(key);
            RefreshTree(Plume(key));
        }

        Change Plume((uint seed,int x,int z) key) => new()
        {
            kind=1,planet=2,seed=key.seed,x=key.x,z=key.z,mask=stripped.GetValueOrDefault(key)
        };

        internal void CollectPlumes(List<Change> snapshot)
        {
            foreach(var key in shedRoots) snapshot.Add(Plume(key));
        }

        // Version one wrote zero in the existing time slot for every log.
        const byte Format=2;
        // Two 16-bit counts, then 82 bytes per tree and 23 per Lumen root.
        const int MaxBytes=5+MaxLogs*(82+23);

        internal string CaptureDamage()
        {
            if(Timber.Count+shedRoots.Count==0) return null;
            using var stream=new MemoryStream(5+Timber.Count*82+shedRoots.Count*23);
            using var writer=new BinaryWriter(stream);
            writer.Write(Format);
            writer.Write((ushort)Timber.Count);
            writer.Write((ushort)shedRoots.Count);
            foreach(var tree in Timber)
            {
                var rest=tree;
                if(rest.planet!=0) rest.time=0;
                rest.Write(writer);
            }
            foreach(var key in shedRoots) Plume(key).Write(writer);
            return Convert.ToBase64String(stream.GetBuffer(),0,(int)stream.Length);
        }

        internal void ClearHistory()
        {
            while(Timber.TryDequeue(out var tree)) Forget(tree);
            while(shedRoots.TryDequeue(out var key)) RegrowPlumes(key);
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
                Debug.LogWarning("The fallen trees in this save could not be read. The forest stands again.");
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
            if(format is not (1 or Format)) return false;
            int trees=reader.ReadUInt16(),roots=reader.ReadUInt16();
            if(trees>MaxLogs || roots>MaxLogs || length!=5+trees*82+roots*23) return false;
            var seen=new HashSet<(int,uint,int,int)>();
            var entries=new Change[trees+roots];
            for(int i=0;i<entries.Length;i++)
            {
                if(i==trees) seen.Clear();
                // Reject the wrong variant before reading its variable tail.
                if(bytes[stream.Position]!=(i<trees?0:1)) return false;
                var entry=Change.Read(reader);
                bool dated=format==Format && entry.kind==0 && entry.planet==0;
                if(!entry.Valid() || !dated && entry.time!=0 || !seen.Add(entry.Key)) return false;
                entries[i]=entry;
            }
            foreach(var item in entries)
            {
                if(item.seed!=Seed(item.planet)) continue;
                var c=item;
                if(c.kind==0) ApplyFall(c,0,settled:true);
                else ApplyStrip(ref c);
            }
            return true;
        }
    }
}
