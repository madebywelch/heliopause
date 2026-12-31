using System;
using System.Collections.Generic;
using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // The only memory of the living world: what players changed. A death, or a
    // natural end put off because someone was watching, and a herd's trust. All
    // else follows from the seed.
    [AutoStaticsCleanup]
    internal static partial class LifeLedger
    {
        internal const int Cap=4096;
        internal const byte Nowhere=255;
        internal const byte Version=7;
        // Old flights have one unaddressed family. Keep it outside the rolling
        // history of meadow flights so visiting new places cannot displace it.
        internal static FoldrayFamily Foldrays;
        internal static (int,int)? keptMeadow;
        const int MeadowCap=512;
        internal static readonly Dictionary<(int x,int z),FoldrayFamily> Meadows=new();
        static readonly Queue<(int,int)> meadowOrder=new();

        internal static void Remember(FoldrayFamily family)
        {
            if(family.Legacy) { Foldrays=family; return; }
            if(!Meadows.ContainsKey(family.cell))
            {
                if(Meadows.Count==MeadowCap)
                {
                    if(meadowOrder.Peek()==keptMeadow) meadowOrder.Enqueue(meadowOrder.Dequeue());
                    Meadows.Remove(meadowOrder.Dequeue());
                }
                meadowOrder.Enqueue(family.cell);
            }
            Meadows[family.cell]=family;
        }

        internal struct Record
        {
            public int world;
            public uint seed,herd;
            public byte seat,species,site; // Site: where the herd stood that day
            public int born,next; // Years of birth, of this life and of the one that takes the seat
            public double time;   // End of the life in seconds
            public LifeCause cause;
            public ushort Generation => (ushort)born;
        }

        static readonly Dictionary<(int world,uint seed,uint herd),List<Record>> deaths=new();
        static readonly Queue<(int world,uint seed,uint herd,byte seat,int born)> order=new();
        static readonly Dictionary<(int world,uint seed,uint herd),(sbyte value,double when)> trust=new();
        internal static int Count { get; private set; }
        // Any change to what the herds look like. The stage reads its seats again.
        internal static int Epoch { get; private set; }
        static bool told;

        static (int,uint,uint) Here(uint herd) => (OceanWorld.World,OceanWorld.Seed(OceanWorld.World),herd);
        internal static List<Record> Of(uint herd) => Of(OceanWorld.World,OceanWorld.Seed(OceanWorld.World),herd);
        internal static List<Record> Of(int world,uint seed,uint herd) =>
            Count!=0 && deaths.TryGetValue((world,seed,herd),out var list)?list:null;
        internal static IEnumerable<Record> All { get { foreach(var list in deaths.Values) foreach(var r in list) yield return r; } }

        public static bool Dead(uint herd,int seat,int generation)
        {
            var list=Of(herd);
            if(list!=null) foreach(var r in list) if(r.seat==seat && r.Generation==(ushort)generation && r.time<=LifeClock.Now) return true;
            return false;
        }

        // True for a life that runs on past its natural end.
        internal static bool Lent(uint herd,int seat,int born)
        {
            var list=Of(herd);
            if(list!=null) foreach(var r in list) if(r.seat==seat && r.born==born && r.cause==LifeCause.Age) return true;
            return false;
        }

        // The first birth season a full year after a killing, and no more than two
        // such calves for a herd in one year. An animal that died of age is followed
        // in the next birth season, as if it had died on its day.
        internal static Record Compose(uint herd,int species,int seat,int born,double now,LifeCause cause,bool local=true) =>
            Compose(OceanWorld.World,herd,species,seat,born,now,cause,local);

        internal static Record Compose(int world,uint herd,int species,int seat,int born,double now,LifeCause cause,bool local=false)
        {
            double year=LifeClock.Year(world,herd,now)-LifeClock.Opening(LifeSeason.Birth)+(cause is LifeCause.Age or LifeCause.None?0:1);
            int next=(int)Math.Ceiling(year);
            // The family has one calf each year. A killing leaves that
            // seat empty until its own turn, never an extra calf.
            if(species==FaunaKinds.Lowmane) next=Math.Max(next,born+FaunaPopulation.Of(species).Tenure);
            var list=Of(world,OceanWorld.Seed(world),herd);
            for(bool full=true;full && cause is not (LifeCause.Age or LifeCause.None);)
            {
                int same=0;
                if(list!=null) foreach(var r in list) if(r.next==next && r.seat!=seat) same++;
                full=same>=2;
                if(full) next++;
            }
            return new Record{world=world,seed=OceanWorld.Seed(world),herd=herd,seat=(byte)seat,species=(byte)species,born=born,next=next,time=now,cause=cause,site=local && LifeScript.Where(herd,now,out var plan)?(byte)plan.Site:Nowhere};
        }

        // Add a record, or move the end of one that is already there. False if it
        // told us nothing new.
        internal static bool Add(Record r)
        {
            var key=(r.world,r.seed,r.herd);
            if(!deaths.TryGetValue(key,out var list)) deaths[key]=list=new List<Record>(1);
            for(int i=0;i<list.Count;i++)
            {
                if(list[i].seat!=r.seat || list[i].born!=r.born) continue;
                if(list[i].time==r.time && list[i].cause==r.cause) return false;
                // An end that was put off gives way to one that has come.
                if(list[i].cause!=LifeCause.Age && r.cause==LifeCause.Age) return false;
                list[i]=r;
                Epoch++;
                return true;
            }
            int at=list.Count;
            while(at>0 && list[at-1].time>r.time) at--;
            list.Insert(at,r);
            order.Enqueue((r.world,r.seed,r.herd,r.seat,r.born));
            Count++;
            Epoch++;
            if(Count>Cap)
            {
                if(!told) Debug.Log($"The ledger of the herds is full at {Cap} records. The oldest go first.");
                told=true;
                while(Count>Cap && order.Count>0) { var o=order.Dequeue(); Drop((o.world,o.seed,o.herd),o.seat,o.born); }
            }
            return true;
        }

        internal static void Drop((int,uint,uint) key,byte seat,int born)
        {
            if(!deaths.TryGetValue(key,out var list)) return;
            for(int i=0;i<list.Count;i++)
            {
                if(list[i].seat!=seat || list[i].born!=born) continue;
                list.RemoveAt(i);
                Count--;
                Epoch++;
                break;
            }
            if(list.Count==0) deaths.Remove(key);
        }

        // Look at one old record. What the calendar has overtaken can go.
        internal static void Expire()
        {
            if(order.Count==0) return;
            var o=order.Dequeue();
            if(!deaths.TryGetValue((o.world,o.seed,o.herd),out var list)) return;
            int i=0;
            while(i<list.Count && (list[i].seat!=o.seat || list[i].born!=o.born)) i++;
            if(i==list.Count) return;
            var r=list[i];
            // The calendar of another world is read when someone is there.
            if(o.world==OceanWorld.World && o.seed==OceanWorld.Seed(o.world) &&
                FaunaPopulation.Overtaken(o.herd,r.species,r.seat,r.next,LifeClock.Now)) Drop((o.world,o.seed,o.herd),o.seat,o.born);
            else order.Enqueue(o);
        }

        // From -1, shot at, to 1, long used to people. Whatever it is, it has
        // faded away a year later.
        static float Fades((sbyte value,double when) t,int world) => t.value/127f*Mathf.Clamp01(1-(float)((LifeClock.Now-t.when)/LifeClock.YearSpan(world)));
        public static float Trust(uint herd) => trust.TryGetValue(Here(herd),out var t)?Fades(t,OceanWorld.World):0;
        public static void Judge(uint herd,float change)
        {
            var key=Here(herd);
            if(trust.Count>=Cap && !trust.ContainsKey(key)) Forgive();
            if(trust.Count<Cap || trust.ContainsKey(key)) trust[key]=((sbyte)Mathf.RoundToInt(127*Mathf.Clamp(Trust(herd)+change,-1,1)),LifeClock.Now);
        }

        // Drop what has faded.
        static void Forgive()
        {
            var old=new List<(int,uint,uint)>();
            foreach(var (key,t) in trust) if(Mathf.Abs(Fades(t,key.Item1))<.01f) old.Add(key);
            foreach(var key in old) trust.Remove(key);
        }

        // A herd keeps away for two years from a place where people killed one of it.
        internal static bool Shunned(uint herd,int site,double year)
        {
            var list=Of(herd);
            if(list!=null) foreach(var r in list)
                if(r.cause==LifeCause.People && r.site==site && year-LifeClock.Year(herd,r.time) is >=0 and <2) return true;
            return false;
        }

        internal static void Clear()
        {
            Foldrays=null; Meadows.Clear(); meadowOrder.Clear(); sifted.Clear();
            deaths.Clear(); order.Clear(); trust.Clear();
            Count=0;
            Epoch++;
            told=false;
        }

        internal static void Write(BinaryWriter w,in Record r)
        {
            w.Write((byte)r.world); w.Write(r.seed); w.Write(r.herd); w.Write(r.seat); w.Write(r.species);
            w.Write(r.born); w.Write((byte)Math.Clamp(r.next-r.born,0,255)); w.Write(r.time); w.Write((byte)r.cause); w.Write(r.site);
        }

        internal static bool Read(BinaryReader b,out Record r)
        {
            r=new Record{world=b.ReadByte(),seed=b.ReadUInt32(),herd=b.ReadUInt32(),seat=b.ReadByte(),species=b.ReadByte(),born=b.ReadInt32()};
            r.next=r.born+b.ReadByte();
            r.time=b.ReadDouble();
            r.cause=(LifeCause)b.ReadByte();
            r.site=b.ReadByte();
            return Valid(in r);
        }

        internal static bool Valid(in Record r) => (uint)r.world<OceanWorld.WorldCount && r.seed==OceanWorld.Seed(r.world) &&
            r.species<FaunaKinds.Count && (r.species!=FaunaKinds.Lowmane || r.world==2 || FaunaKinds.Released(r.herd,r.species,r.seat)) && r.seat<FaunaPopulation.Seats(r.species) && r.time is >=0 and <=1e10 && r.cause<=LifeCause.People &&
            r.born is >=0 and <2000000 && r.next>r.born;

        // About twenty bytes for each animal lost. Null when nothing happened.
        internal static string Save()
        {
            Forgive();
            PruneDrifts();
            int families=Meadows.Count+(Foldrays==null?0:1);
            if(Count+trust.Count+sifted.Count==0 && families==0) return null;
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(families==0 && sifted.Count==0?(byte)1:Version);
            w.Write((ushort)Count);
            foreach(var o in order)
                if(deaths.TryGetValue((o.world,o.seed,o.herd),out var list)) foreach(var r in list) if(r.seat==o.seat && r.born==o.born) Write(w,in r);
            w.Write((ushort)trust.Count);
            foreach(var ((world,seed,herd),t) in trust) { w.Write((byte)world); w.Write(seed); w.Write(herd); w.Write(t.value); w.Write(t.when); }
            if(families>0 || sifted.Count>0)
            {
                w.Write((ushort)families);
                Foldrays?.Write(w);
                foreach(var cell in meadowOrder) Meadows[cell].Write(w);
                WriteDrifts(w);
            }
            return Convert.ToBase64String(stream.ToArray());
        }

        // Read everything before believing any of it. Null is a journey from before
        // the ledger. Damage loses the memory, never the journey.
        internal static bool Load(string text)
        {
            Clear();
            if(string.IsNullOrEmpty(text)) return true;
            if(text.Length>400000) return false;
            var records=new List<Record>();
            var trusted=new List<((int,uint,uint),(sbyte,double))>();
            var bytes=new byte[text.Length*3/4+3];
            if(!Convert.TryFromBase64String(text,bytes,out int size)) return false;
            try
            {
                using var b=new BinaryReader(new MemoryStream(bytes,0,size,false));
                byte version=b.ReadByte();
                if(version is <1 or >Version) return false;
                int n=b.ReadUInt16();
                if(n>Cap) return false;
                for(int i=0;i<n;i++) { if(!Read(b,out var r)) return false; records.Add(r); }
                n=b.ReadUInt16();
                if(n>Cap) return false;
                for(int i=0;i<n;i++)
                {
                    int world=b.ReadByte();
                    if((uint)world>=OceanWorld.WorldCount) return false;
                    var key=(world,b.ReadUInt32(),b.ReadUInt32());
                    var t=(value:b.ReadSByte(),when:b.ReadDouble());
                    if(!(t.when is >=0 and <=1e10)) return false;
                    trusted.Add((key,t));
                }
                int count=version switch {
                    1 => 0,
                    6 => b.ReadBoolean()?1:0, // Shell drifts followed an optional bank.
                    >=7 => b.ReadUInt16(),
                    _ => 1
                };
                if(count>MeadowCap+1) return false;
                var families=new List<FoldrayFamily>(count);
                var cells=new HashSet<(int,int)>();
                for(int i=0;i<count;i++)
                {
                    var family=FoldrayFamily.Read(b,version);
                    if(family==null || !cells.Add(family.cell)) return false;
                    families.Add(family);
                }
                if(count>MeadowCap && !cells.Contains(FoldrayFamily.OldBank)) return false;
                if(version>=6 ? !ReadDrifts(b) : b.BaseStream.Position!=size) return false;
                foreach(var family in families) Remember(family);
            }
            catch(EndOfStreamException) { return false; }
            foreach(var r in records) Add(r);
            foreach(var (key,value) in trusted) trust[key]=value;
            return true;
        }
    }
}
