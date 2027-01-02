using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Security.Cryptography;

namespace Heliopause
{
    // On a persistent server only the unfinished page and one page being sent
    // to a late guest stay here. Everywhere else GroundPast packs old pages.
    internal sealed partial class GroundOrder : IReadOnlyList<GroundRecord>
    {
        internal readonly List<GroundRecord> Tail=new();
        internal GroundJournal File;
        int Cold => File?.Cold??Past;
        public int Count => Cold+Tail.Count;
        public GroundRecord this[int i] => i>=Cold ? Tail[i-Cold] : File!=null ? File.Read(i) : Recall(i);
        internal void Add(GroundRecord record) => GroundPast.Add(Tail,record);
        internal void Clear()
        {
            File?.Dispose();
            File=null;
            Tail.Clear();
            Forget();
        }

        public IEnumerator<GroundRecord> GetEnumerator()
        {
            for(int i=0;i<Count;i++) yield return this[i];
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        // Journey and ice checks exercise the in-memory list directly.
        internal void RemoveRange(int start,int count) => Tail.RemoveRange(start-Cold,count);
        internal GroundRecord Find(Predicate<GroundRecord> match)
        {
            foreach(var record in this) if(match(record)) return record;
            return default;
        }
        internal bool Exists(Predicate<GroundRecord> match)
        {
            foreach(var record in this) if(match(record)) return true;
            return false;
        }
        internal bool TrueForAll(Predicate<GroundRecord> match) => !Exists(r=>!match(r));
    }

    // One writer. Each flush commits a group, including both halves of a
    // transfer. Checkpoints index the original order, never a thinned field.
    // Restart validates every group, even those covered by a state checkpoint.
    internal sealed class GroundJournal : IDisposable
    {
        const int Format=1, Page=1024, Digest=32;
        const int CheckpointBytes=sizeof(long)+sizeof(int)*(1+OceanWorld.WorldCount);
        readonly FileStream stream;
        readonly List<FileStream> scratch=new();
        string State => stream.Name+".state";
        internal int Restored { get; private set; }
        int nextState=Page;

        internal FileStream Scratch()
        {
            var file=new FileStream(stream.Name+"."+Path.GetRandomFileName(),FileMode.CreateNew,
                FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose);
            scratch.Add(file);
            return file;
        }
        readonly SHA256 sha=SHA256.Create();
        readonly List<(int first,long offset,int[] marks)> pages=new();
        readonly List<GroundRecord> cache=new();
        readonly int[] marks=new int[OceanWorld.WorldCount];
        int cached=-1, committed;
        long pageStart;
        int[] pageMarks;
        internal int Cold { get; private set; }
        internal int Resident => cache.Count+GroundLog.Order.Tail.Count;
#if UNITY_EDITOR
        internal int PageReads { get; private set; }
#endif
        internal readonly CrewGroundBook Crew=new();
        internal readonly uint Seed;
        internal readonly int Terrain;

        internal GroundJournal(string path,uint seed,int terrain)
        {
            bool create=!File.Exists(path);
            stream=new FileStream(path,create?FileMode.CreateNew:FileMode.Open,FileAccess.ReadWrite,FileShare.None);
            try
            {
                if(create)
                {
                    using var bytes=new MemoryStream();
                    using var w=new BinaryWriter(bytes);
                    w.Write(Format);
                    w.Write(GroundChange.Version);
                    w.Write(seed);
                    w.Write(terrain);
                    Append(bytes);
                    stream.Position=0;
                }
                using var r=Frame(16);
                if(r==null || r.BaseStream.Length!=16 || r.ReadInt32()!=Format || r.ReadInt32()!=GroundChange.Version)
                    throw new InvalidDataException("Unknown or incomplete crew ground header");
                Seed=r.ReadUInt32();
                Terrain=r.ReadInt32();
                if(Terrain<0 || Terrain>ReliefMap.Current) throw new InvalidDataException("Unknown crew terrain");
            }
            catch { Dispose(); throw; }
        }

        void Append(MemoryStream bytes)
        {
            Append(stream,sha,bytes);
            stream.Flush(true);
        }

        internal static void Append(Stream stream,SHA256 sha,MemoryStream bytes)
        {
            int n=checked((int)bytes.Length);
            using var w=new BinaryWriter(stream,System.Text.Encoding.UTF8,true);
            w.Write(n);
            w.Write(~n);
            w.Write(bytes.GetBuffer(),0,n);
            w.Write(sha.ComputeHash(bytes.GetBuffer(),0,n));
            w.Flush();
        }

        BinaryReader Frame(int max) => Frame(stream,sha,max);

        internal static BinaryReader Frame(Stream stream,SHA256 sha,int max)
        {
            if(stream.Length-stream.Position<8) return null;
            using var r=new BinaryReader(stream,System.Text.Encoding.UTF8,true);
            int n=r.ReadInt32();
            if(n<1 || n>max || r.ReadInt32()!=~n) throw new InvalidDataException("Bad ground frame size");
            if(stream.Length-stream.Position<(long)n+Digest) return null;
            byte[] bytes=r.ReadBytes(n);
            foreach(byte b in sha.ComputeHash(bytes))
                if(r.ReadByte()!=b) throw new InvalidDataException("Damaged crew ground");
            return new BinaryReader(new MemoryStream(bytes));
        }

        bool Group(int first,int[] slots,List<GroundRecord> records,int pageFirst,long offset,bool restoring=false)
        {
            // One update never needs more room than an entire old journal.
            // Keep its maximum group readable, including the crew trailer.
            int remaining=Math.Min(GroundLog.ServerLimit,GroundLog.Limit-first);
            // A frame can also commit all pocket transfers in one server tick.
            long bound=16L+CrewGroundBook.HomeLimit+CheckpointBytes+(long)remaining*GroundRecord.Most;
            using var r=Frame((int)Math.Min(int.MaxValue,bound));
            if(r==null) return false;
            if(r.ReadUInt32()!=Seed || r.ReadInt32()!=Terrain || r.ReadInt32()!=first)
                throw new InvalidDataException("Crew ground order mismatch");
            int count=r.ReadInt32();
            if(count<0 || count>remaining) throw new InvalidDataException("Bad ground group count");
            for(int i=0;i<count;i++)
            {
                if(!GroundRecord.Read(r,slots,out var record))
                    throw new InvalidDataException("Invalid crew ground stroke");
                records.Add(record);
            }
            // A sealed page carries its starting address and the hull slot
            // counts needed to decode the next page independently.
            if(first+count-pageFirst>=Page)
            {
                if(r.ReadInt32()!=pageFirst || r.ReadInt64()!=offset)
                    throw new InvalidDataException("Ground checkpoint out of order");
                foreach(int n in slots)
                    if(r.ReadInt32()!=n) throw new InvalidDataException("Ground checkpoint slot mismatch");
            }
            // Original groups ended here. Cold page reads never apply accounts.
            if(count==0 || r.BaseStream.Position<r.BaseStream.Length)
            {
                if(restoring) Crew.Read(r);
                else r.BaseStream.Position=r.BaseStream.Length;
            }
            if(r.BaseStream.Position!=r.BaseStream.Length) throw new InvalidDataException("Extra ground bytes");
            return true;
        }

        internal void Restore()
        {
            using var state=OpenState(out int skip,out long end);
            pageStart=stream.Position;
            pageMarks=(int[])marks.Clone();
            while(stream.Position<stream.Length)
            {
                long start=stream.Position;
                cache.Clear();
                if(!Group(committed,marks,cache,Cold,pageStart,true))
                {
                    stream.SetLength(start);
                    stream.Position=start;
                    stream.Flush(true);
                    break;
                }
                foreach(var record in cache)
                {
                    if(committed>=skip) GroundLog.Take(record,true);
                    else
                    {
                        GroundLog.Order.Add(record);
                        if(record.Ice) PackIce.Apply(record.Stroke);
                        else if(record.Crash) ImpactField.RestoreHull(record);
                    }
                }
                Checkpoint();
                if(skip>0 && Restored==0 && committed>=skip)
                {
                    if(committed!=skip || Cold!=skip || stream.Position!=end)
                        throw new InvalidDataException("Ground state boundary mismatch");
                    for(int i=0;i<marks.Length;i++)
                    {
                        if(state.ReadInt32()!=marks[i]) throw new InvalidDataException("Ground state slot mismatch");
                        ImpactField.RestoreSlots(state,i,marks[i]);
                        GroundLedger.RestorePages(state,i);
                    }
                    if(state.BaseStream.Position!=state.BaseStream.Length) throw new InvalidDataException("Extra state bytes");
                    Restored=skip;
                    NextState();
                }
                GroundLedger.TrimPages();
            }
            cache.Clear();
            if(Restored!=skip) throw new InvalidDataException("Missing ground state boundary");
            UnityEngine.Debug.Log($"Crew ground restored checkpoint={Restored} tail={committed-Restored}");
        }

        // The server can continue simulating while the OS persists a pile batch.
        // Only this flush runs on the worker. Join before touching the stream again.
        Task flushing;
        void FinishFlush()
        {
            flushing?.GetAwaiter().GetResult();
            flushing=null;
        }
        internal static Task FlushLater(FileStream file) => Task.Run(()=>file.Flush(true));

        internal Task Commit(Action<BinaryWriter> entry=null,bool background=false)
        {
            GroundLedger.TrimPages();
            var order=GroundLog.Order;
            if(committed==order.Count && entry==null && BinarySystem.Time-Crew.Epoch<10) return null;
            FinishFlush();
            if(order.Count-committed>GroundLog.ServerLimit || order.Count>GroundLog.Limit)
                throw new InvalidDataException("Ground commit exceeds journal bounds");
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write(Seed);
            w.Write(Terrain);
            w.Write(committed);
            w.Write(order.Count-committed);
            for(int i=committed;i<order.Count;i++)
            {
                var record=order[i];
                record.Write(w);
                if(record.Crash && record.Slot==marks[record.World]) marks[record.World]++;
            }
            if(order.Count-Cold>=Page)
            {
                w.Write(Cold);
                w.Write(pageStart);
                foreach(int n in marks) w.Write(n);
            }
            Crew.Write(w,entry);
            Append(stream,sha,bytes);
            Checkpoint();
            bool checkpoint=committed==Cold && Cold>=nextState;
            if(background && !checkpoint) return flushing=FlushLater(stream);
            stream.Flush(true);
            if(checkpoint) SaveState();
            return null;
        }

        // The journal stays authoritative. Flush the new image before replacing
        // the last one. Space checkpoints geometrically to bound total copying.
        void NextState() => nextState=(int)Math.Min(int.MaxValue,2L*Cold);

        byte[] Prefix(long end)
        {
            long position=stream.Position;
            try
            {
                stream.Position=0;
                using var hash=SHA256.Create();
                byte[] buffer=new byte[65536];
                while(stream.Position<end)
                {
                    int n=stream.Read(buffer,0,(int)Math.Min(buffer.Length,end-stream.Position));
                    if(n==0) throw new EndOfStreamException();
                    hash.TransformBlock(buffer,0,n,buffer,0);
                }
                hash.TransformFinalBlock(Array.Empty<byte>(),0,0);
                return hash.Hash;
            }
            finally { stream.Position=position; }
        }

        const int StateVersion=2; // 64-bit spatial links and scratch row counts
        void SaveState()
        {
            string temp=State+"."+Path.GetRandomFileName();
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            {
                using var w=new BinaryWriter(file,System.Text.Encoding.UTF8,true);
                file.Position=Digest;
                w.Write(StateVersion);
                w.Write(UnityEngine.Application.buildGUID);
                w.Write(BitConverter.IsLittleEndian);
                w.Write(Seed);
                w.Write(Terrain);
                w.Write(Cold);
                w.Write(stream.Position);
                w.Write(Prefix(stream.Position));
                for(int i=0;i<marks.Length;i++)
                {
                    w.Write(marks[i]);
                    ImpactField.SaveSlots(w,i,marks[i]);
                    GroundLedger.SavePages(w,i);
                }
                w.Flush();
                file.Position=Digest;
                byte[] digest=sha.ComputeHash(file);
                file.Position=0;
                w.Write(digest);
                w.Flush();
                file.Flush(true);
            }
            if(File.Exists(State)) File.Replace(temp,State,null);
            else File.Move(temp,State);
            NextState();
            UnityEngine.Debug.Log($"Crew ground checkpoint={Cold} resident order={Resident} {GroundLedger.ResidentHistory()}");
        }

        BinaryReader OpenState(out int skip,out long end)
        {
            skip=0;
            end=0;
            if(!File.Exists(State)) return null;
            var r=new BinaryReader(File.OpenRead(State));
            try
            {
                byte[] digest=r.ReadBytes(Digest);
                if(!digest.AsSpan().SequenceEqual(sha.ComputeHash(r.BaseStream))) return null;
                r.BaseStream.Position=Digest;
                if(r.ReadInt32()!=StateVersion || r.ReadString()!=UnityEngine.Application.buildGUID ||
                    r.ReadBoolean()!=BitConverter.IsLittleEndian || r.ReadUInt32()!=Seed || r.ReadInt32()!=Terrain) return null;
                int count=r.ReadInt32();
                end=r.ReadInt64();
                if(count<Page || count>GroundLog.Limit || end<stream.Position || end>stream.Length ||
                    !r.ReadBytes(Digest).AsSpan().SequenceEqual(Prefix(end))) return null;
                skip=count;
                return r;
            }
            finally { if(skip==0) r.Dispose(); }
        }

        void Checkpoint()
        {
            committed=GroundLog.Order.Count;
            if(committed-Cold<Page) return;
            pages.Add((Cold,pageStart,pageMarks));
            Cold=committed;
            GroundLog.Order.Tail.Clear();
            pageStart=stream.Position;
            pageMarks=(int[])marks.Clone();
        }

        internal GroundRecord Read(int index)
        {
            int lo=0,hi=pages.Count;
            while(lo+1<hi)
            {
                int mid=(lo+hi)/2;
                if(pages[mid].first<=index) lo=mid;
                else hi=mid;
            }
            var page=pages[lo];
            if(cached!=lo)
            {
                FinishFlush();
                long end=stream.Position;
                try
                {
                    cached=-1;
                    cache.Clear();
                    stream.Position=page.offset;
                    var slots=(int[])page.marks.Clone();
                    int stop=hi==pages.Count?Cold:pages[hi].first;
                    while(page.first+cache.Count<stop)
                        if(!Group(page.first+cache.Count,slots,cache,page.first,page.offset)) throw new EndOfStreamException();
                    cached=lo;
#if UNITY_EDITOR
                    PageReads++;
#endif
                }
                finally { stream.Position=end; }
            }
            return cache[index-page.first];
        }

        public void Dispose()
        {
            try { FinishFlush(); }
            finally
            {
                foreach(var file in scratch) file.Dispose();
                stream.Dispose();
                sha.Dispose();
            }
        }
    }
}
