using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace Heliopause
{
    // A checkpoint names the first segment AFTER its portrait. Queue can skip
    // portraits, so replay every successive segment. Order indices belong only
    // to the live process (Capture can thin hull strokes).
    internal sealed class CrewGroundTrail
    {
        readonly JourneyStore store;
        readonly CrewGroundBook book;
        readonly uint seed;
        readonly int terrain;
        readonly string prefix;
        readonly List<GroundRecord> restored=new();
        internal readonly List<ItemStack> Ore=new();
        int segment,through,committed;
        bool dirty;
        internal bool Broken { get; private set; }

        internal CrewGroundTrail(JourneyStore store,CrewGroundBook book,uint seed,int terrain,JourneyRecord saved)
        {
            this.store=store;
            this.book=book;
            this.seed=seed;
            this.terrain=terrain;
            Directory.CreateDirectory(Path.GetDirectoryName(store.GroundPath));
            prefix=$"{store.GroundPath}-{seed:x8}-{terrain}-{GroundChange.Version}-";
            committed=segment=Math.Max(1,saved?.Stay.GroundSegment??0);
            if(saved!=null)
            {
                if(saved.Stay.WaitingOre!=null) Ore.AddRange(saved.Stay.WaitingOre);
                Replay(saved);
            }
            book.Trail=this;
        }

        string PathFor(int number) => prefix+number;

        void Replay(JourneyRecord saved)
        {
            if(!File.Exists(PathFor(segment))) return;
            var marks=new int[OceanWorld.WorldCount];
            var prior=new List<GroundRecord>();
            if(!GroundLog.Parse(saved.Ground,prior)) throw new InvalidDataException("Invalid saved ground");
            foreach(var record in prior)
                if(record.Crash) marks[record.World]=Math.Max(marks[record.World],record.Slot+1);
            using var sha=SHA256.Create();
            while(File.Exists(PathFor(segment)))
            {
                using var file=File.Open(PathFor(segment),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
                while(file.Position<file.Length)
                {
                    long start=file.Position;
                    using var r=GroundJournal.Frame(file,sha,256+GroundLog.Limit*GroundRecord.Most);
                    if(r==null)
                    {
                        file.SetLength(start);
                        break;
                    }
                    if(r.ReadUInt32()!=seed || r.ReadInt32()!=terrain || r.ReadInt32()!=segment)
                        throw new InvalidDataException("Wrong ground segment");
                    int count=r.ReadInt32();
                    if(count<0 || count>GroundLog.Limit-prior.Count-restored.Count)
                        throw new InvalidDataException("Invalid ground count");
                    for(int i=0;i<count;i++)
                    {
                        if(!GroundRecord.Read(r,marks,out var record)) throw new InvalidDataException("Invalid crew stroke");
                        restored.Add(record);
                    }
                    book.Read(r);
                    if(r.ReadBoolean())
                    {
                        int lumps=r.ReadByte();
                        var matter=(Matter)r.ReadByte();
                        float grade=r.ReadSingle();
                        saved.Stay.Seam=r.ReadSingle();
                        if(r.BaseStream.Position<r.BaseStream.Length && !CrewGear.State.ReadCuts(r,out saved.Cuts))
                            throw new InvalidDataException("Invalid partial ore");
                        for(int i=0;i<lumps;i++) Ore.Add(Stuff.Lump(matter,grade));
                    }
                    if(r.BaseStream.Position!=r.BaseStream.Length) throw new InvalidDataException("Extra ground data");
                }
                segment++;
            }
            saved.Epoch=Math.Max(saved.Epoch,book.Epoch);
            saved.Stay.PilotHashes=book.Hashes.ToArray();
        }

        internal void Resume()
        {
            foreach(var record in restored) GroundLog.Take(record,true);
            restored.Clear();
            through=GroundLog.Order.Count;
        }

        internal void Credit(GroundJudge.Yield got,int lumps,Crafting goods) =>
            Commit(null,w=>
            {
                w.Write((byte)lumps);
                w.Write((byte)got.best);
                w.Write(got.grade);
                w.Write(goods.Seam);
                CrewGear.State.WriteCuts(w,goods.Cuts);
            });

        internal void Commit(Action<BinaryWriter> entry=null,Action<BinaryWriter> credit=null)
        {
            int end=GroundLog.Order.Count;
            if(Broken || end==through && entry==null && credit==null) return;
            try
            {
                using var bytes=new MemoryStream();
                using var w=new BinaryWriter(bytes);
                w.Write(seed);
                w.Write(terrain);
                w.Write(segment);
                w.Write(end-through);
                for(int i=through;i<end;i++) GroundLog.Order[i].Write(w);
                book.Write(w,entry);
                w.Write(credit!=null);
                credit?.Invoke(w);
                using var sha=SHA256.Create();
                using var file=File.Open(PathFor(segment),FileMode.Append,FileAccess.Write,FileShare.None);
                // Deliver the whole frame to the OS before sending a receipt.
                // Only the dedicated server waits for stable storage per group.
                GroundJournal.Append(file,sha,bytes);
                through=end;
                dirty=true;
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException)
            {
                Broken=true;
            }
        }

        internal int Checkpoint()
        {
            Commit();
            if(dirty) segment++;
            dirty=false;
            return segment;
        }

        internal void Trim()
        {
            var saved=store.Committed;
            if(saved==null || saved.Seed!=seed || saved.Terrain!=terrain || saved.Stay.GroundSegment<=committed) return;
            // The last observed commit is no newer than the backup. A skipped
            // observation merely keeps an extra segment through the next save.
            int keep=committed;
            committed=saved.Stay.GroundSegment;
            try
            {
                for(int i=keep-1;i>0 && File.Exists(PathFor(i));i--) File.Delete(PathFor(i));
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) { } // Safe to leave older history.
        }
    }
}
