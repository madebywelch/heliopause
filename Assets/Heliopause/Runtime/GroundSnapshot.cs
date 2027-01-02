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
        internal sealed class CatchUp
        {
            readonly Surface surface=new();

            internal void Apply(int planet,in GroundRecord record)
            {
                var key=(planet,Seed(planet));
                var visible=ForWorld(planet);
                planets[key]=surface;
                try
                {
                    if(record.Crash) ImpactField.Apply(planet,record.Slot,record.Stroke,true);
                    else GroundLedger.Apply(planet,record.Change,true);
                }
                finally
                {
                    if(visible==null) planets.Remove(key);
                    else planets[key]=visible;
                }
            }

            internal void Publish(int planet)
            {
                if(surface.marks.Count>0) planets[(planet,Seed(planet))]=surface;
                else planets.Remove((planet,Seed(planet)));
                Version++;
                Still();
                Changed?.Invoke(planet,0,0,float.PositiveInfinity);
            }
        }

        internal static void ForgetLanding(int planet)
        {
            if(!planets.Remove((planet,Seed(planet)))) return;
            Version++;
            Changed?.Invoke(planet,0,0,float.PositiveInfinity);
        }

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
        // The inner 128 m has another 128 m of ground for bank, survey and
        // mesh neighbours. Include entire strokes even across the outer edge.
        internal static MemoryStream Snapshot(int landing=-1,double x=0,double z=0)
        {
            var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes,System.Text.Encoding.UTF8,true);
            bool local=landing>=0;
            bool Near(double e,double n,double margin) => !local ||
                Math.Abs(e-x)<=256+margin && Math.Abs(ImpactField.Wrap(landing,n-z))<=256+margin;
            bool Tile(int i,int j,int width) => Near((i+.5)*width,(j+.5)*width,width*.5);
            void Count(long at,int n)
            {
                bytes.Position=at;
                w.Write(n);
                bytes.Position=bytes.Length;
            }
            // Map each old boundary to the number of included strokes before
            // it. A cell's birth is such a boundary even if its stroke is gone.
            int[] map=local?new int[(For(landing)?.log.Count??0)+1]:null;
            // Distant hulls need their original slot and current state. Keep
            // all replacements of a slot that ever touched a local tile, since
            // tile insertion order determines floating point addition order.
            int[] last=local?new int[ImpactField.Strokes(landing)]:null;
            if(local && last.Length!=0)
            {
                for(int i=0;i<GroundLog.Order.Count;i++)
                {
                    var r=GroundLog.Order[i];
                    if(r.World!=landing || !r.Crash || last[r.Slot]<0) continue;
                    last[r.Slot]=Near(r.Stroke.east,r.Stroke.north,r.Stroke.Extent+IslandStream.Side)?-1:i;
                }
            }
            int records=0,index=0,slots=0;
            w.Write(0);
            for(int at=0;at<GroundLog.Order.Count;at++)
            {
                var record=GroundLog.Order[at];
                if(local)
                {
                    if(record.World!=landing) continue;
                    if(record.Crash)
                    {
                        if(record.Slot==slots) slots++;
                        else if(last[record.Slot]>=0 && last[record.Slot]!=at) continue;
                    }
                    else if(record.Ice)
                    {
                        if(!Near(record.Stroke.east,record.Stroke.north,record.Stroke.Extent+8)) continue;
                    }
                    else
                    {
                        var c=record.Change;
                        // Up to 64 m of run, 30 m of slump and adjacent blocks.
                        bool take=Near(c.X,c.Z,GroundChange.MaxRun+64);
                        if(!c.Block)
                        {
                            map[index+1]=map[index]+(take?1:0);
                            index++;
                        }
                        if(!take) continue;
                    }
                }
                records++;
                record.Write(w);
            }
            Count(0,records);
            int Id(int id) => local?map[id]:id;
            void Key(int3 key) { w.Write(key.x); w.Write(key.y); w.Write(key.z); }
            void Squares(GroundLedger.Squares squares,int width)
            {
                long at=bytes.Position;
                w.Write(0);
                int n=0;
                foreach(var (i,j) in squares)
                    if(Tile(i,j,width)) { w.Write(i); w.Write(j); n++; }
                Count(at,n);
            }
            for(int p=0;p<WorldCount;p++)
            {
                if(local && p!=landing) { w.Write(0); continue; }
                for(int i=0;i<ImpactField.Strokes(p);i++) w.Write(ImpactField.Buried(p,i));
                var world=For(p);
                int count=world?.log.Count??0;
                w.Write(Id(count));
                if(Id(count)==0 && ImpactField.Strokes(p)==0) continue;
                world??=new World();
                for(int i=0;i<count;i++)
                {
                    if(Id(i)==Id(i+1)) continue;
                    var op=world.ops[i];
                    w.Write(op.side);
                    if(op.side>0) { w.Write(op.loose); w.Write(op.top); }
                }
                Squares(world.index,Chunk);
                Squares(world.open,Spacing);
                long chunks=bytes.Position;
                w.Write(0);
                int included=0;
                foreach(var key in world.chunks)
                    if(Tile(key.x,key.z,Chunk)) { Key(key); included++; }
                Count(chunks,included);
                long blocks=bytes.Position;
                w.Write(0);
                included=0;
                foreach(var pair in world.blocks)
                {
                    if(!Tile(pair.Key.x,pair.Key.z,GroundField.Block)) continue;
                    included++;
                    Key(pair.Key);
                    var b=pair.Value;
                    int fresh=b.fresh.Count;
                    while(fresh>0 && b.fresh[fresh-1]>=count) fresh--;
                    w.Write(b.kept.Length);
                    w.Write(fresh);
                    foreach(int id in b.kept) w.Write(Id(id));
                    for(int j=0;j<fresh;j++) w.Write(Id(b.fresh[j]));
                    w.Write(b.born!=null);
                    if(b.born!=null) foreach(int id in b.born) w.Write(id==0?0:1+Id(id-1));
                }
                Count(blocks,included);
            }
            return bytes;
        }

        // Replay the landing planet privately. Shape and press calculations
        // read the current ledger by planet, so bind it only for the duration
        // of a synchronous record, without publishing any intermediate changes.
        internal sealed class CatchUp
        {
            internal readonly int planet;
            internal readonly World world=new();
            readonly ImpactField.CatchUp impacts=new();
            readonly List<GroundStroke> ice=new();

            internal CatchUp(int planet)
            {
                this.planet=planet;
                GroundLog.Order.rebuilding=this;
            }

            internal void Take(in GroundRecord record)
            {
                var key=(planet,Seed(planet));
                var visible=For(planet);
                worlds[key]=world;
                try
                {
                    GroundLog.Order.Add(record);
                    if(record.Ice) ice.Add(record.Stroke);
                    else impacts.Apply(planet,record);
                    // One world-wide notification replaces the old per-cut news.
                    world.news.Clear();
                    Pack();
                }
                finally
                {
                    if(visible==null) worlds.Remove(key);
                    else worlds[key]=visible;
                }
            }

            internal void Publish()
            {
                var held=Lift(planet);
                if(For(planet) is World old)
                {
                    foreach(var plot in old.plots.Values) Retired.Add(plot);
                    foreach(var key in old.crowded) Drop(old.blocks[key]);
                }
                world.shown=world.log.Count;
                world.news.Add((0,0,float.PositiveInfinity,false,false));
                worlds[(planet,Seed(planet))]=world;
                GroundLog.Order.rebuilding=null;
                if(planet==PackIce.Rime)
                {
                    PackIce.Clear();
                    foreach(var stroke in ice) PackIce.Apply(stroke);
                }
                impacts.Publish(planet);
                Show(planet,held);
                Published?.Invoke(planet,0,0,float.PositiveInfinity);
            }
        }

        // Discard the temporary view before replay or a reconnect. Jobs may
        // still be reading plots, just as when replacing a complete snapshot.
        internal static void ForgetLanding(int p)
        {
            var held=Lift(p);
            if(For(p) is World old)
            {
                foreach(var plot in old.plots.Values) Retired.Add(plot);
                foreach(var key in old.crowded) Drop(old.blocks[key]);
                worlds.Remove((p,Seed(p)));
            }
            ImpactField.ForgetLanding(p);
            if(p==PackIce.Rime) PackIce.Clear();
            Published?.Invoke(p,0,0,float.PositiveInfinity);
            Show(p,held);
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
        internal static bool InstallSnapshot(MemoryStream bytes,int end,int landing=-1,int[] prefixMarks=null,int replace=-1)
        {
            try
            {
                bytes.Position=0;
                using var header=new BinaryReader(bytes);
                int size=header.ReadInt32();
                if(size<1 || size>MaxImage || end<1 || end>180*60*120) return false;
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
                int records=r.ReadInt32();
                if(records<0 || records>size/GroundRecord.Least || records>end || landing<0 && records!=end) return false;
                var order=new List<GroundRecord>(records);
                var marks=new int[WorldCount];
                var depths=new float[WorldCount][];
                var next=new World[WorldCount];
                for(int i=0;i<records;i++)
                {
                    if(!GroundRecord.Read(r,marks,out var record)) return false;
                    if(landing>=0 && record.World!=landing) return false;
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
                if(prefixMarks!=null && !marks.AsSpan().SequenceEqual(prefixMarks)) return false;
                if(replace>=0) ForgetLanding(replace);
                if(landing<0) foreach(var record in order) GroundLog.Order.Add(record);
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
