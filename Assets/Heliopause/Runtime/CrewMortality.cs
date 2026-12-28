using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Body=Heliopause.FaunaField.Remains;
using Key=System.ValueTuple<int,uint,uint,byte,ushort>;

namespace Heliopause
{
    // Each ship owns its collision sweep, even when it follows a remote herd.
    // The host commits a death once, and LifeLedger keeps it longer than its pose.
    internal sealed class CrewMortality : CrewReplica
    {
        const int Retain=96,Batch=16,Lines=512;
        const double Near=4000;
        readonly Dictionary<Key,Record> bodies=new();
        readonly Queue<Key> recent=new();
        readonly List<LifeLedger.Record> shared=new();
        // A crew has a calendar of its own. What a pilot did alone comes back afterwards.
        readonly string own;
        readonly List<Record> pending=new(FaunaField.Capacity);
        readonly Queue<(Key id,double until)> proposed=new();
        float next;

        internal struct Record
        {
            public int world;
            public uint seed;
            public Body body;
            public double stamp;
            public bool update;
            public LifeCause cause;
            public byte wait,site; // Years from birth to the calf that takes the seat, and where the herd stood
            public int born;
            public Key Id => (world,seed,body.pose.Herd,body.pose.Seat,body.pose.Generation);
            internal LifeLedger.Record Line => new(){world=world,seed=seed,herd=body.pose.Herd,seat=body.pose.Seat,species=(byte)body.pose.Species,
                born=born,next=born+wait,time=stamp,cause=cause,site=site};
        }

        internal CrewMortality(CrewSession crew,Expedition game):base(crew,game)
        {
            own=LifeLedger.Save();
            if(!LifeLedger.Load(crew.ResumingLife))
                Debug.LogWarning("The crew's herd history could not be read. The herds start from the world seed.");
        }

        // Crews can stand on two worlds. Read the calendar of the one in question.
        internal readonly struct Elsewhere : IDisposable
        {
            readonly int here;
            internal Elsewhere(int world) { here=OceanWorld.World; OceanWorld.World=world; }
            public void Dispose() => OceanWorld.World=here;
        }

        static bool Dead(Key key)
        {
            using var _=new Elsewhere(key.Item1);
            var list=LifeLedger.Of(key.Item3);
            if(list!=null) foreach(var r in list) if(r.seat==key.Item4 && r.Generation==key.Item5 && r.cause!=LifeCause.Age) return true;
            return false;
        }

        // A natural end that was put off changes no body, only the roster.
        internal void Share(in LifeLedger.Record grace) => shared.Add(grace);

        internal void Report(int world,uint seed,in Body body)
        {
            if(pending.Count>=Retain) return;
            var record=new Record{world=world,seed=seed,body=body,stamp=LifeClock.Now,cause=body.hunter!=0?LifeCause.Hunter:LifeCause.People,site=LifeLedger.Nowhere};
            if(!Date(ref record)) return;
            if(!crew.IsHost)
            {
                if(proposed.Count>=Retain || Awaiting(record.Id)) return;
                proposed.Enqueue((record.Id,record.stamp+2));
            }
            pending.Add(record);
        }

        internal bool Awaiting(Key id)
        {
            if(proposed.Count==0 || Dead(id)) return false;
            foreach(var claim in proposed) if(claim.id==id) return true;
            return false;
        }

        // The hunter's own quarry, by the name its pose carries.
        internal bool Pending(uint id)
        {
            foreach(var r in pending) if(r.body.pose.Id==id) return true;
            return false;
        }

        // A record may lie on any world, not only the one underfoot here.
        internal static double LongitudeDelta(int world,double delta) =>
            Math.IEEERemainder(delta,2*Math.PI*OceanWorld.RadiusOf(world));

        // The year in which this life began, and the calf that will follow it.
        static bool Date(ref Record r)
        {
            // Do not ask a remote site's calendar to replace the local atlas.
            bool local=r.world==OceanWorld.World;
            using var _=new Elsewhere(r.world);
            var p=r.body.pose;
            int year=(int)Math.Floor(LifeClock.Year(p.Herd,r.stamp));
            r.born=year-(ushort)(year-p.Generation);
            if(r.born<0) return false;
            var line=LifeLedger.Compose(p.Herd,p.Species,p.Seat,r.born,r.stamp,r.cause,local);
            r.wait=(byte)Math.Clamp(line.next-r.born,1,255);
            // Whoever saw it knows the place. The host may never have been there.
            if(line.site!=LifeLedger.Nowhere) r.site=line.site;
            return true;
        }

        // Keep what is accepted, with the calendar that the host gave it.
        void Sift(List<Record> entries)
        {
            int n=0;
            for(int i=0;i<entries.Count;i++)
            {
                var r=entries[i];
                if(Accept(ref r)) entries[n++]=r;
            }
            entries.RemoveRange(n,entries.Count-n);
        }

        bool Accept(ref Record record)
        {
            var key=record.Id;
            if(!record.update)
            {
                // A newcomer has the line from the ledger and still lacks the body.
                bool known=Dead(key);
                if(bodies.ContainsKey(key) || known && crew.IsHost) return false;
                // The host orders deaths, so it alone says which year brings the calf.
                if(crew.IsHost && !Date(ref record)) return false;
                if(!known) LifeLedger.Add(record.Line);
                recent.Enqueue(key);
                if(recent.Count>Retain) bodies.Remove(recent.Dequeue());
            }
            else
            {
                if(!bodies.TryGetValue(key,out var old)) return false;
                var p=record.body.pose;
                var prior=old.body.pose;
                if(record.stamp<old.stamp || p.DeathTime<prior.DeathTime || p.Species!=prior.Species ||
                   p.Seat!=prior.Seat || p.Scale!=prior.Scale || p.AgeYears!=prior.AgeYears ||
                   p.Herd!=prior.Herd || record.body.hunter!=old.body.hunter ||
                   record.body.meat>old.body.meat || p.Clearance>prior.Clearance ||
                   Math.Abs(p.East-prior.East)>8 || Math.Abs(LongitudeDelta(record.world,p.North-prior.North))>8) return false;
            }
            bodies[key]=record;
            game.Fauna?.ConfirmDeath(in record);
            return true;
        }

        internal override void Tick(float dt,bool publish)
        {
            next-=dt;
            if(!publish || game.Fauna==null) return;
            while(proposed.Count!=0 && proposed.Peek().until<=LifeClock.Now) proposed.Dequeue();
            if(shared.Count!=0) { Lend(shared,crew.IsHost?-1:0); shared.Clear(); }
            if(next<=0)
            {
                next=.25f;
                bool owner=Authority(crew.LocalPeer,CrewWildlife.AuthorityRadius)==crew.LocalPeer;
                foreach(var key in recent)
                {
                    var r=bodies[key];
                    if(!game.Fauna.ObserveDeath(in r,out var local)) continue;
                    if(!owner && local.pose.Clearance>=r.body.pose.Clearance) continue;
                    if(local.pose.DeathTime<=2 && local.pose.DeathTime>=r.body.pose.DeathTime+.2f ||
                       local.pose.DeathTime>=2 && r.body.pose.DeathTime<2 ||
                       local.meat<r.body.meat || local.pose.Clearance<r.body.pose.Clearance)
                    {
                        r.body=local;
                        r.stamp=LifeClock.Now;
                        r.update=true;
                        pending.Add(r);
                    }
                }
            }
            if(pending.Count==0) return;
            if(crew.IsHost) Sift(pending);
            Flush(pending,crew.IsHost?-1:0);
            pending.Clear();
        }

        void Flush(List<Record> entries,int target)
        {
            for(int i=0;i<entries.Count;i+=Batch)
            {
                using var stream=new MemoryStream();
                using var writer=new BinaryWriter(stream);
                int n=Math.Min(Batch,entries.Count-i);
                writer.Write((byte)n);
                for(int j=0;j<n;j++) Write(writer,entries[i+j]);
                Send(stream.ToArray(),target);
            }
        }

        void Lend(List<LifeLedger.Record> lines,int target)
        {
            for(int i=0;i<lines.Count;i+=Lines)
            {
                using var stream=new MemoryStream();
                using var w=new BinaryWriter(stream);
                int n=Math.Min(Lines,lines.Count-i);
                w.Write((byte)0);
                w.Write((ushort)n);
                for(int j=0;j<n;j++) LifeLedger.Write(w,lines[i+j]);
                Send(stream.ToArray(),target);
            }
        }

        internal override void Joined(int peer)
        {
            // What happened near the newcomer first, then the rest.
            var lines=new List<LifeLedger.Record>(LifeLedger.All);
            if(Vessel(peer) is CrewPilot ship)
            {
                var f=ship.Frame;
                double Far(LifeLedger.Record r)
                {
                    if(r.world!=f.World) return double.MaxValue;
                    using var _=new Elsewhere(r.world);
                    var (e,n)=LifeAtlas.Heart(LifeAtlas.DemeOf(r.herd));
                    return Math.Max(Near,Math.Max(Math.Abs(e-f.Latitude*OceanWorld.Radius),Math.Abs(LongitudeDelta(r.world,n-f.Longitude*OceanWorld.Radius))));
                }
                lines.Sort((a,b)=>Far(a).CompareTo(Far(b)));
            }
            Lend(lines,peer);
            var all=new List<Record>(recent.Count);
            foreach(var key in recent)
            {
                var r=bodies[key];
                r.update=false;
                all.Add(r);
            }
            Flush(all,peer);
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            if(crew.IsHost!=(source!=0)) return Verdict.Malformed;
            int n=reader.ReadByte();
            if(n==0)
            {
                n=reader.ReadUInt16();
                if(n is <1 or >Lines) return Verdict.Malformed;
                var lines=new List<LifeLedger.Record>(n);
                for(int i=0;i<n;i++)
                {
                    if(!LifeLedger.Read(reader,out var line)) return Verdict.Malformed;
                    // A guest may only ask for time, never for a death.
                    if(source!=0 && (line.cause!=LifeCause.Age || line.time<LifeClock.Now || line.time>LifeClock.Now+1.5*LifeClock.YearSpan(line.world))) return Verdict.Malformed;
                    lines.Add(line);
                }
                if(reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
                foreach(var line in lines) { LifeLedger.Add(line); if(line.cause!=LifeCause.Age) game.Fauna?.MarkDeath((line.world,line.seed,line.herd,line.seat,line.Generation)); }
                if(source!=0) Lend(lines,-1);
                return Verdict.Applied;
            }

            if(n>Batch) return Verdict.Malformed;
            var incoming=new List<Record>(n);
            for(int i=0;i<n;i++)
            {
                if(!Read(reader,out var r)) return Verdict.Malformed;
                incoming.Add(r);
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
            if(crew.IsHost)
            {
                var pilot=Pilot(source);
                var ship=Vessel(source);
                if(pilot==null || ship==null) return Verdict.Ignored;
                var f=ship.Frame;
                double radius=OceanWorld.RadiusOf(f.World);
                var offset=pilot.Frame.Outside?f.Rotation*pilot.Frame.Feet:Vector3.zero;
                incoming.RemoveAll(r=>
                    f.World!=r.world || f.InTransfer || f.Orbit ||
                    Math.Abs(f.Latitude*OceanWorld.RadiusOf(r.world)+offset.x-r.body.pose.East)>600 ||
                    Math.Abs(LongitudeDelta(r.world,f.Longitude*OceanWorld.RadiusOf(r.world)+offset.z-r.body.pose.North))>600 ||
                    r.stamp>LifeClock.Now+5 || !r.update && !CurrentGeneration(in r));
                Sift(incoming);
                Flush(incoming,-1);
            }
            else Sift(incoming);
            return Verdict.Applied;
        }

        static bool Valid(Key key) => (uint)key.Item1<OceanWorld.WorldCount &&
            OceanWorld.Seed(key.Item1)==key.Item2;

        static bool CurrentGeneration(in Record r)
        {
            // A life may begin or end within the seconds that two clocks differ.
            using var _=new Elsewhere(r.world);
            var p=r.body.pose;
            uint id=p.Id;
            return FaunaPopulation.Profile(ref p,r.stamp) && p.Id==id ||
                FaunaPopulation.Profile(ref p,Math.Max(0,r.stamp-2)) && p.Id==id ||
                FaunaPopulation.Profile(ref p,r.stamp+2) && p.Id==id;
        }

        internal static void Write(BinaryWriter w,Record r)
        {
            var b=r.body;
            var p=b.pose;
            void Pair(Vector2 v) { w.Write(v.x); w.Write(v.y); }
            w.Write(r.update); w.Write((byte)r.world); w.Write(r.seed); w.Write(r.stamp);
            w.Write(p.Id); w.Write(p.Herd); w.Write((byte)p.Species); w.Write((byte)p.Rank);
            w.Write(p.Seat); w.Write(p.Generation); w.Write((byte)r.cause); w.Write(r.wait); w.Write(r.site); w.Write(r.born);
            w.Write(p.East); w.Write(p.North);
            w.Write(p.Scale); w.Write(p.AgeYears); w.Write(p.LifespanYears); w.Write(p.Maturity);
            Pair(p.Direction); Pair(p.Impact); Pair(p.Travel);
            w.Write(p.DeathTime); w.Write(float.IsPositiveInfinity(p.Clearance)?-1:p.Clearance);

            w.Write(p.Phase); w.Write(p.Speed); w.Write(p.Alarm); w.Write(p.Graze);
            w.Write(p.Rest); w.Write(p.Vigilance); w.Write(p.Pounce);
            Pair(b.slide);
            w.Write(b.normal.x); w.Write(b.normal.y); w.Write(b.normal.z);
            w.Write(b.ground); w.Write(b.rise); w.Write(b.lift); w.Write(b.meat); w.Write(b.hunter);
        }

        internal static bool Read(BinaryReader reader,out Record r)
        {
            Vector2 Pair()=>new(reader.ReadSingle(),reader.ReadSingle());
            byte update=reader.ReadByte();
            r=new Record{update=update==1,world=reader.ReadByte(),seed=reader.ReadUInt32(),stamp=reader.ReadDouble()};
            ref var b=ref r.body;
            ref var p=ref b.pose;
            p.Dead=true;
            p.Id=reader.ReadUInt32(); p.Herd=reader.ReadUInt32();
            p.Species=reader.ReadByte(); p.Rank=reader.ReadByte();
            p.Seat=reader.ReadByte(); p.Generation=reader.ReadUInt16(); r.cause=(LifeCause)reader.ReadByte(); r.wait=reader.ReadByte(); r.site=reader.ReadByte(); r.born=reader.ReadInt32();
            p.East=reader.ReadDouble(); p.North=reader.ReadDouble();
            p.Scale=reader.ReadSingle(); p.AgeYears=reader.ReadSingle();
            p.LifespanYears=reader.ReadSingle(); p.Maturity=reader.ReadSingle();
            p.Direction=Pair(); p.Impact=Pair(); p.Travel=Pair();
            p.DeathTime=reader.ReadSingle(); p.Clearance=reader.ReadSingle();
            if(p.Clearance==-1) p.Clearance=float.PositiveInfinity;
            else if(!(p.Clearance is >=0 and <=100)) return false;
            p.Phase=reader.ReadSingle(); p.Speed=reader.ReadSingle();
            p.Alarm=reader.ReadSingle(); p.Graze=reader.ReadSingle();
            p.Rest=reader.ReadSingle(); p.Vigilance=reader.ReadSingle(); p.Pounce=reader.ReadSingle();
            b.slide=Pair();
            b.normal=new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            b.ground=reader.ReadSingle(); b.rise=reader.ReadSingle(); b.lift=reader.ReadSingle();
            b.meat=reader.ReadSingle(); b.hunter=reader.ReadUInt32();

            p.Scuffs=Array.Empty<Vector2>();
            return Valid(r.Id) && update<=1 && r.stamp is >=0 and <=1e10 &&
                p.Species<FaunaKinds.Count && LifeNiche.Native(p.Species,r.world) && p.Rank<FaunaPopulation.MaxFamily && LifeLedger.Valid(r.Line) && (ushort)r.born==p.Generation && r.cause is LifeCause.Hunter or LifeCause.People &&
                Place.Valid(r.world,p.East,p.North,101000) &&
                p.Scale is >=.1f and <=2 && p.AgeYears is >=0 and <=100 &&
                p.LifespanYears is >=1 and <=100 && p.Maturity is >=0 and <=1 &&
                p.Direction.sqrMagnitude is >=.98f and <=1.02f &&
                p.Impact.sqrMagnitude<=144 && p.Travel.sqrMagnitude<=4 &&
                p.DeathTime is >=0 and <=10 && Math.Abs(p.Phase)<=7 && p.Speed is >=0 and <=40 &&
                p.Alarm is >=0 and <=1 && p.Graze is >=0 and <=1 && p.Rest is >=0 and <=1 &&
                p.Vigilance is >=0 and <=1 && p.Pounce is >=0 and <=1 &&
                b.slide.sqrMagnitude<=144 && b.normal.sqrMagnitude is >=.98f and <=1.02f &&
                b.normal.y>0 && Math.Abs(b.ground)<100000 && Math.Abs(b.rise)<100 &&
                b.lift is >=0 and <=100 && b.meat is >=0 and <=2 &&
                (b.hunter==0?b.meat==0:!p.Predator && b.hunter!=p.Id);
        }

        public override void Dispose()
        {
            if(game.Fauna!=null) foreach(var key in recent) game.Fauna.ForgetBody(key);
            LifeLedger.Load(own);
        }
    }

    public sealed partial class FaunaField
    {
        // The ledger already holds the death. Take the animal off the stage.
        internal void MarkDeath(Key key)
        {
            var (planet,profile,herd,seat,generation)=key;
            if(world!=planet || seed!=profile) return;
            for(int i=Count-1;i>=0;i--)
            {
                ref readonly var p=ref animals[i].pose;
                if(p.Herd!=herd || p.Seat!=seat || p.Generation!=generation) continue;
                Detector.Forget(p.Id);
                game.Pack.Scanner.Forget(p.Id);
                Remove(i);
            }
        }

        internal void ForgetBody(Key key)
        {
            for(int i=0;i<CarcassCount;i++)
                if((world,seed,remains[i].pose.Herd,remains[i].pose.Seat,remains[i].pose.Generation)==key)
                {
                    remains[i]=remains[--CarcassCount];
                    remains[CarcassCount]=default;
                    break;
                }
        }

        internal void ConfirmDeath(in CrewMortality.Record record)
        {
            MarkDeath(record.Id);
            if(!record.update) { DeathCount++; if(record.body.hunter!=0) PredationCount++; }
            if(!NearBody(in record)) return;
            for(int i=0;i<CarcassCount;i++)
                if(remains[i].pose.Id==record.body.pose.Id)
                {
                    var current=remains[i];
                    var body=Recover(in record);
                    if(record.update)
                    {
                        body.pose.DeathTime=Math.Max(current.pose.DeathTime,body.pose.DeathTime);
                        body.meat=Math.Min(current.meat,body.meat);
                        body.pose.Clearance=Math.Min(current.pose.Clearance,body.pose.Clearance);
                    }
                    remains[i]=body;
                    return;
                }
            if(CarcassCount==Capacity)
                Array.Copy(remains,1,remains,0,--CarcassCount);
            remains[CarcassCount++]=Recover(in record);
        }

        bool NearBody(in CrewMortality.Record r) => r.world==world && r.seed==seed &&
            DistanceSq(r.body.pose.East-eyeX,CrewMortality.LongitudeDelta(r.world,r.body.pose.North-eyeZ))<Range*Range;

        internal bool ObserveDeath(in CrewMortality.Record r,out Body body)
        {
            body=default;
            if(!NearBody(in r)) return false;
            for(int i=0;i<CarcassCount;i++)
                if(remains[i].pose.Id==r.body.pose.Id)
                {
                    body=remains[i];
                    return true;
                }
            if(CarcassCount==Capacity) return false;
            body=Recover(in r);
            remains[CarcassCount++]=body;
            return true;
        }

        // Revisit a planet or enter an observer's range without replaying
        // the fall and pain call of an animal that died minutes ago.
        Body Recover(in CrewMortality.Record r)
        {
            var body=r.body;
            body.pose.North=eyeZ+CrewMortality.LongitudeDelta(r.world,body.pose.North-eyeZ);
            float elapsed=(float)Math.Clamp(LifeClock.Now-r.stamp,0,10);
            float age=Math.Min(10,body.pose.DeathTime+elapsed);
            for(float left=Math.Min(elapsed,2);left>0;left-=.025f)
            {
                if(body.slide.sqrMagnitude<.0004f && body.lift<=0 && body.rise<=0) break;
                Settle(ref body,Math.Min(.025f,left));
            }
            body.pose.DeathTime=age;
            return body;
        }
    }
}
