using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Unity.Mathematics;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public static partial class ImpactField
    {
        internal static float Buried(int planet,int slot) => ForWorld(planet).sunk.GetValueOrDefault(slot);

        // The pit at the time of a press no longer exists. Take its depth
        // from the owner, and never strike the finished ground a second time.
        internal static void Install(int planet,List<GroundRecord> order,float[] depths)
        {
            if(depths.Length==0) return;
            var surface=new Surface();
            // A replacement can reach a tile for the first time after a
            // higher slot. Preserve the addition order of height samples.
            foreach(var record in order)
                if(record.World==planet && record.Crash) surface.Put(record.Slot,record.Stroke);
            for(int i=0;i<depths.Length;i++)
                if(depths[i]!=0) surface.sunk.Add(i,depths[i]);
            planets[(planet,Seed(planet))]=surface;
            Version++;
            Still();
            Changed?.Invoke(planet,0,0,float.PositiveInfinity);
        }
    }

    public static partial class GroundLedger
    {
        // Capture on the owner thread between records. Only compression sees
        // the copy afterwards. Stroke numbers are local to each world, exactly
        // as in Relay, including strokes no block currently needs.
        internal static MemoryStream Snapshot()
        {
            var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes,System.Text.Encoding.UTF8,true);
            w.Write(GroundLog.Order.Count);
            foreach(var record in GroundLog.Order) record.Write(w);
            void Key(int3 key) { w.Write(key.x); w.Write(key.y); w.Write(key.z); }
            void Squares(GroundLedger.Squares squares)
            {
                w.Write(squares.Count);
                foreach(var (x,z) in squares) { w.Write(x); w.Write(z); }
            }
            for(int p=0;p<WorldCount;p++)
            {
                for(int i=0;i<ImpactField.Strokes(p);i++) w.Write(ImpactField.Buried(p,i));
                var world=For(p);
                int count=world?.log.Count??0;
                w.Write(count);
                // Even a world with only hulls can have an open cave mouth.
                if(count==0 && ImpactField.Strokes(p)==0) continue;
                world??=new World();
                for(int i=0;i<count;i++)
                {
                    var op=world.ops[i];
                    w.Write(op.side);
                    if(op.side>0) { w.Write(op.loose); w.Write(op.top); }
                }
                Squares(world.index);
                Squares(world.open);
                w.Write(world.chunks.Count);
                foreach(var key in world.chunks) Key(key);
                w.Write(world.blocks.Count);
                foreach(var pair in world.blocks)
                {
                    Key(pair.Key);
                    var b=pair.Value;
                    int fresh=b.fresh.Count;
                    while(fresh>0 && b.fresh[fresh-1]>=count) fresh--; // A hand still working.
                    w.Write(b.kept.Length);
                    w.Write(fresh);
                    foreach(int id in b.kept) w.Write(id);
                    for(int j=0;j<fresh;j++) w.Write(b.fresh[j]);
                    w.Write(b.born!=null);
                    if(b.born!=null) foreach(int id in b.born) w.Write(id);
                }
            }
            return bytes;
        }

        internal const int MaxImage=128*1024*1024;
        internal static byte[] Compress(MemoryStream raw)
        {
            using(raw)
            using(var bytes=new MemoryStream())
            {
                using(var w=new BinaryWriter(bytes,System.Text.Encoding.UTF8,true)) w.Write((int)raw.Length);
                using(var zip=new DeflateStream(bytes,CompressionLevel.Fastest,true))
                    raw.WriteTo(zip);
                return bytes.ToArray();
            }
        }

        // Decode into private lists. A broken transfer cannot leave half a pit
        // in play or advance the number from which the live tail starts.
        internal static bool InstallSnapshot(MemoryStream bytes,int end)
        {
            try
            {
                bytes.Position=0;
                using var header=new BinaryReader(bytes);
                int size=header.ReadInt32();
                if(size<1 || size>MaxImage || end<1 || end>180*60*120 || end>size/GroundRecord.Least) return false;
                using var zip=new DeflateStream(bytes,CompressionMode.Decompress);
                var data=new byte[size];
                for(int at=0;at<size;)
                {
                    int n=zip.Read(data,at,size-at);
                    if(n==0) return false;
                    at+=n;
                }
                if(zip.ReadByte()!=-1) return false;
                using var r=new BinaryReader(new MemoryStream(data));
                if(r.ReadInt32()!=end) return false;
                var order=new List<GroundRecord>(end);
                var marks=new int[WorldCount];
                var depths=new float[WorldCount][];
                var next=new World[WorldCount];
                for(int i=0;i<end;i++)
                {
                    if(!GroundRecord.Read(r,marks,out var record)) return false;
                    order.Add(record);
                    int p=record.World;
                    if(!record.Crash && !record.Ice && !record.Change.Block) (next[p]??=new World()).log.Add(record.Change);
                }
                for(int p=0;p<WorldCount;p++)
                {
                    depths[p]=new float[marks[p]];
                    for(int i=0;i<marks[p];i++) if(!math.isfinite(depths[p][i]=r.ReadSingle())) return false;
                    if(marks[p]>0) next[p]??=new World();
                    var world=next[p];
                    if(r.ReadInt32()!=(world?.log.Count??0)) return false;
                    if(world!=null && !ReadWorld(r,p,world)) return false;
                }
                if(r.BaseStream.Position!=size || GroundLog.Order.Count!=0) return false;
                foreach(var record in order) GroundLog.Order.Add(record);
                for(int p=0;p<WorldCount;p++)
                {
                    if(next[p] is World world)
                    {
                        var held=Lift(p);
                        if(For(p) is World old)
                        {
                            foreach(var plot in old.plots.Values) Retired.Add(plot);
                            foreach(var key in old.crowded) Drop(old.blocks[key]);
                        }
                        worlds[(p,Seed(p))]=world;
                        ImpactField.Install(p,order,depths[p]);
                        Show(p,held);
                    }
                }
                foreach(var record in order)
                    if(record.Ice) PackIce.Apply(record.Stroke);
                    else if(!record.Crash && record.Change.Block) Apply(record.World,record.Change,true);
                Pack();
                return true;
            }
            catch(IOException) { return false; }
            catch(InvalidDataException) { return false; }
        }

        static bool ReadWorld(BinaryReader r,int planet,World world)
        {
            int count=world.log.Count;
            for(int i=0;i<count;i++)
            {
                var op=Shape(planet,world,world.log[i],i,snapshot:true);
                op.side=r.ReadSingle();
                if(!(op.side>=0 && op.side<=30)) return false;
                if(op.side>0)
                {
                    op.loose=r.ReadSingle();
                    op.top=r.ReadSingle();
                    if(!math.isfinite(op.loose) || !math.isfinite(op.top)) return false;
                }
                world.ops.Add(op);
                world.born.Add(float.NegativeInfinity);
                if(op.kind==GroundKind.Fill) Remember(world,i,op);
            }
            // Allow for strokes and adjacent cells extending beyond the seam.
            double limit=Math.PI*RadiusOf(planet)+1024;
            bool Inside(int x,int z,int width) => Math.Abs(x*(double)width)<=limit && Math.Abs(z*(double)width)<=limit;
            int3 Key() => new(r.ReadInt32(),r.ReadInt32(),r.ReadInt32());
            bool Squares(GroundLedger.Squares squares,int width)
            {
                int n=r.ReadInt32();
                for(int i=0;i<n;i++)
                {
                    int x=r.ReadInt32(), z=r.ReadInt32();
                    if(!Inside(x,z,width) || !squares.Add((x,z))) return false;
                }
                return n>=0;
            }
            if(!Squares(world.index,Chunk) || !Squares(world.open,Spacing)) return false;
            int chunks=r.ReadInt32();
            for(int i=0;i<chunks;i++)
            {
                var key=Key();
                if(!Inside(key.x,key.z,Chunk) || Math.Abs((long)key.y)>3000 || !world.chunks.Add(key)) return false;
                world.dirty.Add(key);
            }
            int blocks=r.ReadInt32();
            if(chunks<0 || blocks<0) return false;
            for(int i=0;i<blocks;i++)
            {
                var key=Key();
                if(!Inside(key.x,key.z,GroundField.Block) || Math.Abs((long)key.y)>6000 || world.blocks.ContainsKey(key)) return false;
                var b=Open(world,key);
                int kept=r.ReadInt32(), fresh=r.ReadInt32();
                if(kept<0 || fresh<0 || kept>count-fresh || kept+fresh>(r.BaseStream.Length-r.BaseStream.Position)/4) return false;
                b.kept=new int[kept];
                int last=-1;
                for(int j=0;j<kept+fresh;j++)
                {
                    int id=r.ReadInt32();
                    if(id<=last || id>=count) return false;
                    if(j<kept) b.kept[j]=id;
                    else b.fresh.Add(id);
                    last=id;
                }
                if(fresh>=Batch) world.crowded.Add(key);
                if(!r.ReadBoolean()) continue;
                b.born=new int[GroundField.Cells];
                for(int j=0;j<b.born.Length;j++)
                {
                    int born=r.ReadInt32();
                    if(born<0 || born>count+1) return false;
                    b.born[j]=born;
                }
            }
            world.shown=world.changes=count;
            foreach(var (x,z) in world.open)
            {
                var key=(Cell(x*(double)Spacing,Chunk),Cell(z*(double)Spacing,Chunk));
                if(world.stale.TryAdd(key,count)) world.survey.Add(key,new uint[64]);
            }
            world.news.Add((0,0,float.PositiveInfinity,false,false));
            return true;
        }
    }
}
