using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Heliopause
{
    // What has weighed on the ground, in cells of a quarter metre. Every peer
    // lays the same quantised passages into the same cells and works out the
    // same broken plants, so no plant is ever sent. A lane driven a thousand
    // times takes the room of a single pass.
    internal sealed partial class FloraTread
    {
        internal const int Side=4, Rows=16, Capacity=4096, Ticks=4;
        internal const float Cell=Side/(float)Rows;
        // Loads are bytes. Full is a laden rear tyre, or a push that folds an
        // eight kilonewton stem. One full pass adds Pass to the wear.
        internal const int Full=170, Pass=16, Scorched=128, Headings=64;
        // The slowest shrub has grown back before its cells are dropped.
        internal const int Expiry=Ticks*12500;
        // A pause after which grass, herbs and shrubs stand again and the next
        // blow is a new one. Wear below Tired kills no turf.
        const int Grass=Ticks*3000, Herb=Ticks*4800, Shrub=Ticks*9600, Tired=34;
        // What a landing shoe or the lip of a stern ramp brings. Turf dies under
        // it as under five wheels in a row. Loose ground swallows the plant.
        internal const int Plate=250, Buried=255;
        // A load up to this is no more than a boot.
        internal const int Tread=90;
        internal const int Bundle=64;
        const int Record=15000;

        internal struct Mark
        {
            internal int last;
            // Ticks up to the last blow, from the one that felled a herb or a
            // shrub and from when the turf tired. No later wheel greens the dead.
            internal ushort herb,shrub,tired;
            // Fresh is the wear of the last pass alone. Trod is the most there
            // was, for herbs and shrubs that outlast the healing of the turf.
            internal byte press,sweep,wear,fresh,trod,way;
            internal readonly bool Live => (press|sweep)!=0;
            internal readonly int Struck(float life) => last-(life<1700?herb:shrub);
            internal readonly int Trod(float life) => life<930?wear:trod;
        }

        sealed class Tile
        {
            internal readonly Mark[] marks=new Mark[Rows*Rows];
            internal int last;
        }

        readonly Dictionary<(int world,uint seed,int x,int z),Tile> tiles=new();
        readonly List<(int last,(int world,uint seed,int x,int z) key)> order=new();
        readonly List<Mark> live=new();
        bool shared;
        double clock;

        internal int Count => tiles.Count;
        internal static int Bytes => Capacity*Rows*Rows*16;
        internal static int Tick(double seconds) => (int)Math.Clamp(seconds*Ticks,0,2e9);
        internal static byte Load(float share) => (byte)Mathf.Clamp(Mathf.RoundToInt(share*Full),0,255);
        // Of what is not a plate, however heavy, so it never reads as one.
        internal static byte Weigh(float share) => (byte)Mathf.Min(Load(share),Plate-1);
        internal static byte Way(float east,float north) =>
            (byte)(Mathf.RoundToInt(Mathf.Atan2(east,north)*(Headings/(2*Mathf.PI)))&(Headings-1));

        internal void Clear() => tiles.Clear();

        // A crew counts ecology from the host's departure and a lone pilot from
        // the epoch. Move the marks when one clock takes over from the other.
        internal void Follow(bool crewed,double now)
        {
            if(crewed!=shared && tiles.Count>0)
            {
                int shift=(int)Math.Clamp((now-clock)*Ticks,-2e9,2e9);
                foreach(var tile in tiles.Values)
                {
                    tile.last+=shift;
                    for(int i=0;i<tile.marks.Length;i++) tile.marks[i].last+=shift;
                }
            }
            shared=crewed;
            clock=now;
        }

        static float Ease(float from,float to,float x)
        {
            float t=Mathf.Clamp01((x-from)/(to-from));
            return t*t*(3-2*t);
        }

        static ushort Span(int span) => (ushort)Math.Clamp(span,0,65535);

        // Independent of the order in which two crews' passages arrive.
        static void Lay(ref Mark m,int t,byte press,byte sweep,byte way,int passes)
        {
            int gap=t-m.last;
            if(m.Live && gap< -Grass) return;
            if(!m.Live || gap>Shrub) (m,gap)=(new Mark{last=t},0);
            // A boot long before the wheel may burst a herb but fells no shrub.
            bool heavy=Math.Max(press,sweep)>Tread, first=heavy && Math.Max(m.press,m.sweep)<=Tread && m.wear<Pass;
            byte worn=(byte)Math.Min(255,press*Pass/Full*passes);
            if(gap>=0)
            {
                m.herb=Span(gap>Herb?0:m.herb+gap);
                m.shrub=Span(first?0:m.shrub+gap);
                m.tired=Span(m.wear<Tired || gap>Grass?0:m.tired+gap);
                if(gap>Grass) m.wear=0;
                if(passes>0) m.fresh=worn;
                m.last=t;
            }
            else
            {
                m.herb=Span(Math.Max(m.herb,-gap));
                if(heavy || Math.Max(m.press,m.sweep)<=Tread) m.shrub=Span(Math.Max(first?0:m.shrub,-gap));
            }
            // The discs of one plate overlap, but it came down once.
            m.wear=(byte)(passes>1 && gap==0 ? Math.Max(m.wear,worn) : Math.Min(255,m.wear+worn));
            m.trod=Math.Max(m.trod,m.wear);
            if(press+sweep+40>=m.press+m.sweep || gap>20*Ticks) m.way=(byte)(way|m.way&Scorched);
            else m.way|=(byte)(way&Scorched);
            m.press=Math.Max(m.press,press);
            m.sweep=Math.Max(m.sweep,sweep);
        }

        Tile At(int world,uint seed,int x,int z,int t)
        {
            var key=(world,seed,x,z);
            if(tiles.TryGetValue(key,out var tile)) return tile;
            if(tiles.Count>=Capacity) Prune(t);
            tiles.Add(key,tile=new Tile{last=t});
            return tile;
        }

        // A broken Hoarbroom can take hundreds of Ochre days to recover.
        static int Lifetime(int world) => world==OceanWorld.Ochre ? int.MaxValue : Expiry;

        // Drop what has grown over, then an eighth of the oldest ground.
        void Prune(int now)
        {
            order.Clear();
            foreach(var pair in tiles) if(now-pair.Value.last>Lifetime(pair.Key.world)) order.Add((pair.Value.last,pair.Key));
            if(order.Count==0)
            {
                foreach(var pair in tiles) order.Add((pair.Value.last,pair.Key));
                order.Sort((a,b)=>a.last.CompareTo(b.last));
                order.RemoveRange(Capacity/8,order.Count-Capacity/8);
            }
            foreach(var (_,key) in order) tiles.Remove(key);
        }

        // One tyre or the belly between two poses, in arc metres. The falloff
        // is half a tuft, so a lane has no saw teeth along the cells.
        internal void Strip(int world,uint seed,double east,double north,double toEast,double toNorth,float half,
            byte press,byte sweep,byte way,int t)
        {
            if((press|sweep)==0) return;
            const float soft=.13f;
            float reach=half+soft;
            int left=(int)Math.Floor((Math.Min(east,toEast)-reach)/Cell), right=(int)Math.Floor((Math.Max(east,toEast)+reach)/Cell);
            int low=(int)Math.Floor((Math.Min(north,toNorth)-reach)/Cell), high=(int)Math.Floor((Math.Max(north,toNorth)+reach)/Cell);
            if(right-left>64 || high-low>64) return;
            float dx=(float)(toEast-east), dz=(float)(toNorth-north), square=dx*dx+dz*dz;
            for(int z=low;z<=high;z++)
            for(int x=left;x<=right;x++)
            {
                float px=(float)((x+.5)*Cell-east), pz=(float)((z+.5)*Cell-north);
                float along=square>1e-6f?(px*dx+pz*dz)/square:0, s=Mathf.Clamp01(along);
                float d=Mathf.Sqrt((px-s*dx)*(px-s*dx)+(pz-s*dz)*(pz-s*dz));
                Put(world,seed,x,z,1-Ease(half+.03f,reach,d),press,sweep,way,t,along>0 && along<=1 ? 1 : 0);
            }
        }

        // A foot, a ramp or a jet. An outward one combs away from its middle.
        internal void Disc(int world,uint seed,double east,double north,float radius,byte press,byte way,bool outward,int t)
        {
            int left=(int)Math.Floor((east-radius)/Cell), right=(int)Math.Floor((east+radius)/Cell);
            int low=(int)Math.Floor((north-radius)/Cell), high=(int)Math.Floor((north+radius)/Cell);
            if(press==0 || right-left>140) return;
            for(int z=low;z<=high;z++)
            for(int x=left;x<=right;x++)
            {
                float px=(float)((x+.5)*Cell-east), pz=(float)((z+.5)*Cell-north);
                float d=Mathf.Sqrt(px*px+pz*pz);
                byte comb=outward?(byte)(Way(px,pz)|way&Scorched):way;
                if(outward && d>.55f*radius) comb&=Headings-1;
                // A boot is narrower than a cell and must still find one.
                float weight=radius<Cell ? (d<.18f?1:0) : 1-Ease((outward?.35f:.8f)*radius,radius,d);
                Put(world,seed,x,z,weight,press,0,comb,t,press==Buried ? 8 : press==Plate ? 5 : 1);
            }
        }

        void Put(int world,uint seed,int x,int z,float weight,byte press,byte sweep,byte way,int t,int passes)
        {
            if(weight<.12f) return;
            var tile=At(world,seed,x>>4,z>>4,t);
            tile.last=Math.Max(tile.last,t);
            ref var cell=ref tile.marks[(z&15)*Rows+(x&15)];
            byte down=(byte)(press*weight+.5f),across=(byte)(sweep*weight+.5f);
            // A later boot must not erase an axle strike.
            if(world==OceanWorld.Ochre && Math.Max(cell.press,cell.sweep)>Tread && Math.Max(down,across)<=Tread) return;
            // A second axle after the shrub clock resets cannot mend a pane.
            byte previous=cell.press;
            Lay(ref cell,t,down,across,way,passes);
            if(world==OceanWorld.Ochre) cell.press=Math.Max(previous,cell.press);
        }

        internal bool Any(int world,uint seed,double east,double north,float side)
        {
            if(tiles.Count==0) return false;
            int right=(int)Math.Floor((east+side+.6)/Side), high=(int)Math.Floor((north+side+.6)/Side);
            for(int z=(int)Math.Floor((north-.6)/Side);z<=high;z++)
            for(int x=(int)Math.Floor((east-.6)/Side);x<=right;x++)
                if(tiles.ContainsKey((world,seed,x,z))) return true;
            return false;
        }

        // The heaviest load on a plant whose crown reaches this far. What
        // passes beside the root counts for less. A crown over several cells
        // was felled by the first and lies until the last of them has healed.
        internal Mark Look(int world,uint seed,double east,double north,float reach)
        {
            Mark found=default;
            float best=0;
            int last=0,struck=0;
            bool felled=false;
            int span=reach<=Cell?0:Mathf.CeilToInt(reach/Cell);
            int cx=(int)Math.Floor(east/Cell), cz=(int)Math.Floor(north/Cell);
            Tile tile=null;
            int tx=int.MinValue,tz=0;
            for(int z=cz-span;z<=cz+span;z++)
            for(int x=cx-span;x<=cx+span;x++)
            {
                if(x>>4!=tx || z>>4!=tz)
                {
                    (tx,tz)=(x>>4,z>>4);
                    tiles.TryGetValue((world,seed,tx,tz),out tile);
                }
                if(tile==null) continue;
                ref var m=ref tile.marks[(z&15)*Rows+(x&15)];
                if(!m.Live) continue;
                float weight=1;
                if(span>0)
                {
                    float px=(float)((x+.5)*Cell-east), pz=(float)((z+.5)*Cell-north);
                    weight=1-Ease(.35f*reach,reach,Mathf.Sqrt(px*px+pz*pz));
                }
                if(weight*Math.Max(m.press,m.sweep)>Tread)
                {
                    int blow=m.last-m.shrub;
                    if(!felled || blow>last+Shrub) (felled,last,struck)=(true,m.last,blow);
                    else if(m.last>=struck-Shrub) (last,struck)=(Math.Max(last,m.last),Math.Min(struck,blow));
                }
                float load=weight*(m.press+m.sweep);
                if(load<=best) continue;
                best=load;
                found=m;
                found.press=(byte)(m.press*weight);
                found.sweep=(byte)(m.sweep*weight);
                found.wear=(byte)(m.wear*weight);
                found.fresh=(byte)(m.fresh*weight);
                found.trod=(byte)(m.trod*weight);
            }
            if(felled && span>0) (found.last,found.shrub)=(last,Span(last-struck));
            return found;
        }

        // Newest ground first, in deflated bundles that fit one replica record.
        // Ages rather than times, so a save or another clock reads them alike.
        internal void Write(List<byte[]> records,int now,int limit)
        {
            order.Clear();
            foreach(var pair in tiles) if(now-pair.Value.last<Lifetime(pair.Key.world)) order.Add((pair.Value.last,pair.Key));
            order.Sort((a,b)=>b.last.CompareTo(a.last));
            int total=0;
            void Add(int from,int count)
            {
                if(count==0 || total>=limit) return;
                var bytes=Encode(from,count,now);
                if(bytes.Length>Record && count>1)
                {
                    Add(from,count/2);
                    Add(from+count/2,count-count/2);
                    return;
                }
                if(total+bytes.Length>limit) { total=limit; return; }
                total+=bytes.Length;
                records.Add(bytes);
            }
            for(int i=0;i<order.Count;i+=Bundle) Add(i,Math.Min(Bundle,order.Count-i));
        }

        byte[] Encode(int from,int count,int now)
        {
            live.Clear();
            using var head=new MemoryStream(count*(13+Rows*Rows/8)+1);
            using var writer=new BinaryWriter(head);
            writer.Write((byte)count);
            for(int i=from;i<from+count;i++)
            {
                var key=order[i].key;
                writer.Write((byte)key.world);
                writer.Write(key.seed);
                writer.Write(key.x);
                writer.Write(key.z);
            }
            for(int i=from;i<from+count;i++)
            {
                int bits=0;
                var marks=tiles[order[i].key].marks;
                for(int k=0;k<marks.Length;k++)
                {
                    if(marks[k].Live)
                    {
                        bits|=1<<(k&7);
                        var m=marks[k];
                        // Ochre has no short-lived herb clock. Use those two
                        // bytes for the upper half of the age in quarter seconds.
                        if(order[i].key.world==OceanWorld.Ochre)
                        {
                            int age=Math.Max(0,now-m.last);
                            m.herb=(ushort)(age>>16);
                            m.last=now-(age&65535);
                        }
                        live.Add(m);
                    }
                    if((k&7)!=7) continue;
                    head.WriteByte((byte)bits);
                    bits=0;
                }
            }
            // Like beside like deflates to a fifth. A save comes every twenty
            // seconds of a drive, so no byte goes through a stream alone.
            int n=live.Count;
            var planes=new byte[14*n];
            for(int i=0;i<n;i++)
            {
                var m=live[i];
                void Wide(int plane,int value) => (planes[plane*n+i],planes[(plane+1)*n+i])=((byte)(value>>8),(byte)value);
                Wide(0,Span(now-m.last));
                Wide(2,m.herb);
                Wide(4,m.shrub);
                Wide(6,m.tired);
                planes[8*n+i]=m.press;
                planes[9*n+i]=m.sweep;
                planes[10*n+i]=m.wear;
                planes[11*n+i]=m.fresh;
                planes[12*n+i]=m.trod;
                planes[13*n+i]=m.way;
            }
            using var stream=new MemoryStream();
            using(var deflate=new DeflateStream(stream,System.IO.Compression.CompressionLevel.Fastest,true))
            {
                deflate.Write(head.GetBuffer(),0,(int)head.Length);
                deflate.Write(planes,0,planes.Length);
            }
            return stream.ToArray();
        }

        // Every length is fixed by the masks, so a hostile record cannot grow.
        internal bool Read(byte[] record,int now)
        {
            if(record==null || record.Length is <4 or >4*Record) return false;
            try
            {
                using var stream=new MemoryStream(record,false);
                using var inflate=new DeflateStream(stream,CompressionMode.Decompress);
                using var reader=new BinaryReader(new BufferedStream(inflate,4096));
                int count=reader.ReadByte();
                if(count is <1 or >Bundle) return false;
                var keys=new (int world,uint seed,int x,int z)[count];
                var cells=new Mark[count*Rows*Rows];
                var mask=new byte[count*Rows*Rows/8];
                for(int i=0;i<count;i++)
                {
                    keys[i]=(reader.ReadByte(),reader.ReadUInt32(),reader.ReadInt32(),reader.ReadInt32());
                    if(!Place.Valid(keys[i].world,(double)keys[i].x*Side,(double)keys[i].z*Side,12000)) return false;
                }
                for(int i=0;i<mask.Length;i++) mask[i]=reader.ReadByte();
                for(int plane=1;plane<15;plane++)
                for(int k=0;k<cells.Length;k++)
                {
                    if((mask[k>>3]&1<<(k&7))==0) continue;
                    int b=reader.ReadByte();
                    ref var m=ref cells[k];
                    switch(plane)
                    {
                        case 1: m.last=b<<8; break;
                        case 2: m.last=now-(m.last|b); break;
                        case 3: m.herb=(ushort)(b<<8); break;
                        case 4: m.herb|=(ushort)b; break;
                        case 5: m.shrub=(ushort)(b<<8); break;
                        case 6: m.shrub|=(ushort)b; break;
                        case 7: m.tired=(ushort)(b<<8); break;
                        case 8: m.tired|=(ushort)b; break;
                        case 9: m.press=(byte)b; break;
                        case 10: m.sweep=(byte)b; break;
                        case 11: m.wear=(byte)b; break;
                        case 12: m.fresh=(byte)b; break;
                        case 13: m.trod=(byte)b; break;
                        default: m.way=(byte)b; break;
                    }
                }
                for(int i=0;i<count;i++)
                {
                    if(keys[i].seed!=OceanWorld.Seed(keys[i].world)) continue;
                    var tile=At(keys[i].world,keys[i].seed,keys[i].x,keys[i].z,now-Lifetime(keys[i].world)+1);
                    for(int k=0;k<tile.marks.Length;k++)
                    {
                        ref var m=ref cells[i*Rows*Rows+k];
                        if(!m.Live) continue;
                        if(keys[i].world==OceanWorld.Ochre)
                        {
                            if(m.herb>32767) return false;
                            m.last-=m.herb<<16;
                            m.herb=0;
                        }
                        if(tile.marks[k].Live && tile.marks[k].last>m.last) continue;
                        tile.marks[k]=m;
                        tile.last=Math.Max(tile.last,m.last);
                    }
                }
                return true;
            }
            catch(Exception e) when(e is IOException or InvalidDataException) { return false; }
        }
    }
}
