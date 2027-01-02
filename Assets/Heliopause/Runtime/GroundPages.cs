using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Unity.Mathematics;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public static partial class GroundLedger
    {
        // Only the persistent headless server uses scratch files. A row number
        // stays a world-local stroke id even after a crash rewrites its bank.
        // Elsewhere the recent entries are a list and GroundPast has the rest.
        internal sealed class History<T> : IReadOnlyList<T> where T:unmanaged
        {
            readonly List<T> memory;
            readonly Past past;
            readonly Func<int,T> recall;
            readonly Action<int,T> rewrite;
            internal List<T> Recent => memory;
            int Old => past?.Count??0;
            readonly FileStream rows;
            readonly T[] page;
            long first=-1, count;
            bool dirty;
            int Width => MemoryMarshal.AsBytes(page.AsSpan()).Length;
            internal History(GroundJournal journal,Past past=null,Func<int,T> recall=null,Action<int,T> rewrite=null)
            {
                (this.past,this.recall,this.rewrite)=(past,recall,rewrite);
                if(journal==null) memory=new();
                else { rows=journal.Scratch(); page=new T[256]; }
            }
            internal long Length => memory!=null?(long)Old+memory.Count:count;
            public int Count => checked((int)Length);
            internal int Capacity => memory!=null?Old+memory.Capacity:page.Length;
            internal int Resident => memory?.Count??(first<0?0:(int)Math.Min(page.Length,count-first));

            void Flush()
            {
                if(!dirty) return;
                rows.Position=first/page.Length*Width;
                rows.Write(MemoryMarshal.AsBytes(page.AsSpan(0,Resident)));
                dirty=false;
            }

            void Load(long id)
            {
                if(first>=0 && id>=first && id<first+page.Length) return;
                Flush();
                first=id/page.Length*page.Length;
                rows.Position=first/page.Length*Width;
                var bytes=MemoryMarshal.AsBytes(page.AsSpan(0,Resident));
                while(bytes.Length>0)
                {
                    int n=rows.Read(bytes);
                    if(n==0) throw new EndOfStreamException();
                    bytes=bytes.Slice(n);
                }
            }

            // One stroke may touch many squares. Only spatial links need
            // addresses beyond the int stroke numbers used by the jobs.
            internal T Read(long i)
            {
                if(memory!=null)
                {
                    int at=checked((int)i), old=Old;
                    return at>=old || at<0?memory[at-old]:recall(at);
                }
                if((ulong)i>=(ulong)count) throw new ArgumentOutOfRangeException();
                Load(i);
                return page[i-first];
            }
            public T this[int i]
            {
                get => Read(i);
                set
                {
                    if(memory!=null)
                    {
                        if(i>=Old) memory[i-Old]=value;
                        else rewrite(i,value);
                        return;
                    }
                    if((uint)i>=count) throw new ArgumentOutOfRangeException();
                    Load(i);
                    page[i-first]=value;
                    dirty=true;
                }
            }
            internal void Add(T value)
            {
                if(memory!=null) { GroundPast.Add(memory,value); return; }
                Load(count);
                page[count++-first]=value;
                dirty=true;
            }
            internal void RemoveAt(int i)
            {
                if(memory!=null) memory.RemoveAt(i-Old);
                else throw new InvalidOperationException("No local hand on the ground server");
            }
            public IEnumerator<T> GetEnumerator()
            {
                for(long i=0;i<Length;i++) yield return Read(i);
            }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            internal void Save(BinaryWriter w)
            {
                Flush();
                w.Write(count);
                w.Write(Width);
                rows.Position=0;
                rows.CopyTo(w.BaseStream);
            }
            internal void Restore(BinaryReader r)
            {
                count=r.ReadInt64();
                if(count<0 || r.ReadInt32()!=Width) throw new InvalidDataException();
                long left=checked(count*(Width/page.Length));
                byte[] buffer=new byte[65536];
                while(left>0)
                {
                    int n=r.Read(buffer,0,(int)Math.Min(left,buffer.Length));
                    if(n==0) throw new EndOfStreamException();
                    rows.Write(buffer,0,n);
                    left-=n;
                }
            }
        }

        // Fixed hash directory. Chains live on disk, including the coordinates
        // to distinguish collisions. A region covers 32 metres on either axis.
        internal sealed class Regions
        {
            struct Link { internal int x,z,kind,id; internal long previous; }
            readonly long[] heads=new long[65536];
            readonly History<Link> links;
            internal Regions(GroundJournal journal) => links=new(journal);
            internal int Resident => links.Resident;
            static int Bucket(int kind,int x,int z) => unchecked((x*73856093 ^ z*19349663 ^ kind*83492791)&65535);
            internal void Add(int kind,int x,int z,int id)
            {
                int b=Bucket(kind,x,z);
                links.Add(new Link { kind=kind,x=x,z=z,id=id,previous=heads[b] });
                heads[b]=links.Length;
            }
            internal IEnumerable<int> Read(int kind,int x,int z)
            {
                long next=heads[Bucket(kind,x,z)];
                while(next!=0)
                {
                    var link=links.Read(next-1);
                    if(link.kind==kind && link.x==x && link.z==z) yield return link.id;
                    next=link.previous;
                }
            }
            internal IEnumerable<(int,int)> Keys(int kind)
            {
                foreach(var link in links) if(link.kind==kind) yield return (link.x,link.z);
            }
            internal void Index(int id,GroundOp op)
            {
                // Loosen asks for heaps on every dig. Avoid scanning all the
                // earlier cuts in this region to find the few pours.
                if(op.kind==GroundKind.Fill)
                    for(int i=Cell(op.x+op.low.x,Chunk);i<=Cell(op.x+op.high.x,Chunk);i++)
                    for(int j=Cell(op.z+op.low.z,Chunk);j<=Cell(op.z+op.high.z,Chunk);j++)
                        Add(5,i,j,id);
                op.Reach(out var low,out var high);
                for(int x=Cell(op.x+low.x-GroundField.Near,32);x<=Cell(op.x+high.x+GroundField.Near,32);x++)
                for(int z=Cell(op.z+low.z-GroundField.Near,32);z<=Cell(op.z+high.z+GroundField.Near,32);z++)
                    Add(0,x,z,id);
            }
            internal SortedSet<int> Around(int x,int z,int width)
            {
                var ids=new SortedSet<int>();
                for(int i=Cell(x,32);i<=Cell(x+width-1,32);i++)
                for(int j=Cell(z,32);j<=Cell(z+width-1,32);j++)
                    foreach(int id in Read(0,i,j)) ids.Add(id);
                return ids;
            }
            internal void Save(BinaryWriter w)
            {
                foreach(long head in heads) w.Write(head);
                links.Save(w);
            }
            internal void Restore(BinaryReader r)
            {
                for(int i=0;i<heads.Length;i++) heads[i]=r.ReadInt64();
                links.Restore(r);
            }
        }

        internal sealed class Squares : IEnumerable<(int x,int z)>
        {
            readonly HashSet<(int,int)> local;
            readonly Regions regions;
            readonly int kind;
            internal long Total { get; set; }
            internal int Count => (int)Math.Min(int.MaxValue,Total);
            internal Squares(Regions regions,int kind)
            {
                this.regions=regions;
                this.kind=kind;
                if(regions==null) local=new();
            }
            internal bool Contains((int x,int z) key)
            {
                if(local!=null) return local.Contains(key);
                using var it=regions.Read(kind,key.x,key.z).GetEnumerator();
                return it.MoveNext();
            }
            internal bool Add((int x,int z) key)
            {
                if(local!=null)
                {
                    if(!local.Add(key)) return false;
                }
                else
                {
                    if(Contains(key)) return false;
                    regions.Add(kind,key.x,key.z,0);
                }
                Total++;
                return true;
            }
            internal bool SetEquals(IEnumerable<(int,int)> other) => new HashSet<(int,int)>(this).SetEquals(other);
            public IEnumerator<(int x,int z)> GetEnumerator() => (local as IEnumerable<(int,int)>??regions.Keys(kind)).GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        // Materialise only the field being copied into a job. The server has
        // no mesh pump or thinning jobs. Its exact block lists are always in
        // original order, including strokes a later hull may expose again.
        static void ReadBlocks(World w,int x,int z,int wide)
        {
            const int size=GroundField.Block;
            foreach(int id in w.regions.Around(x*size,z*size,wide*size))
            foreach(var key in Blocks(w.ops[id]))
                if(key.x>=x && key.z>=z && key.x<x+wide && key.z<z+wide) Enter(w,id,key);
        }

        static bool Heaps(World world,int x,int z,out List<int> ids)
        {
            if(world.regions==null) return world.heaps.TryGetValue((x,z),out ids);
            ids=new();
            var pours=new List<int>(world.regions.Read(5,x,z));
            for(int i=pours.Count-1;i>=0;i--)
            {
                int id=pours[i];
                Remember(world,id,world.ops[id],ids);
            }
            return ids.Count>0;
        }

        internal static void SavePages(BinaryWriter w,int planet)
        {
            var world=For(planet);
            w.Write(world!=null);
            if(world==null) return;
            w.Write(world.changes);
            world.log.Save(w);
            world.ops.Save(w);
            world.born.Save(w);
            world.regions.Save(w);
            w.Write(world.collected.Total);
            w.Write(world.pickedTiles.Total);
            w.Write(world.index.Total);
            w.Write(world.open.Total);
            w.Write(world.tubes.Count);
            foreach(var cave in world.tubes)
            {
                w.Write(cave.tube.x);
                w.Write(cave.tube.z);
            }
        }

        internal static void RestorePages(BinaryReader r,int planet)
        {
            if(!r.ReadBoolean()) return;
            var world=Make(planet);
            world.changes=r.ReadInt32();
            world.log.Restore(r);
            world.ops.Restore(r);
            world.born.Restore(r);
            world.regions.Restore(r);
            world.collected.Total=r.ReadInt64();
            world.pickedTiles.Total=r.ReadInt64();
            world.index.Total=r.ReadInt64();
            world.open.Total=r.ReadInt64();
            int tubes=r.ReadInt32();
            for(int i=0;i<tubes;i++)
                world.tubes.Add(LavaTubes.Of(planet,r.ReadDouble(),r.ReadDouble()) ?? throw new InvalidDataException("Missing checkpoint tube"));
            if(world.log.Count!=world.ops.Count || world.ops.Count!=world.born.Count)
                throw new InvalidDataException("Incomplete ground history");
        }

        internal static void TrimPages()
        {
            foreach(var world in worlds.Values)
            {
                if(world.regions==null) continue;
                world.news.Clear();
                // A working field can contain every stroke in a busy pit.
                // Keep it only while a job is actually reading it.
                foreach(var plot in world.plots.Values) Retired.Add(plot);
                world.plots.Clear();
            }
            Release();
        }
    }

    // A press remembers the floor before the hull arrived. Recomputing that
    // depth against the final pit would charge it for its own excavation.
    public static partial class ImpactField
    {
        internal static void SaveSlots(BinaryWriter w,int planet,int count)
        {
            if(count!=Strokes(planet)) throw new InvalidDataException("Ground slot count changed");
            var surface=ForWorld(planet);
            for(int i=0;i<count;i++)
            {
                w.Write(surface.sunk.TryGetValue(i,out float depth));
                w.Write(depth);
            }
        }

        // Rebuild the tile lists in insertion order. A replacement can first
        // reach a tile after a higher slot, which affects float addition.
        internal static void RestoreHull(in GroundRecord record)
        {
            var surface=ForWorld(record.World);
            if(surface==null) planets.Add((record.World,Seed(record.World)),surface=new Surface());
            surface.Put(record.Slot,record.Stroke);
            Version++;
            Still();
        }

        internal static void RestoreSlots(BinaryReader r,int planet,int count)
        {
            if(count!=Strokes(planet)) throw new InvalidDataException("Missing checkpoint hull");
            var surface=ForWorld(planet);
            for(int i=0;i<count;i++)
            {
                bool pressed=r.ReadBoolean();
                float depth=r.ReadSingle();
                if(pressed) surface.sunk.Add(i,depth);
            }
        }
    }
}
