using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Body=Heliopause.FaunaField.Remains;
using Key=System.ValueTuple<int,uint,uint>;

namespace Heliopause
{
    // Each ship owns its collision sweep, even when it follows a remote herd.
    // The host commits a death once and retains its identity longer than its pose.
    internal sealed class CrewMortality : CrewReplica
    {
        const int Retain=96,History=4096,Batch=16;
        readonly Dictionary<Key,Record> bodies=new();
        readonly HashSet<Key> dead=new();
        readonly Queue<Key> order=new(),recent=new();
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
            public Key Id => (world,seed,body.pose.Id);
        }

        internal CrewMortality(CrewSession crew,Expedition game):base(crew,game) {}

        internal void Report(int world,uint seed,in Body body)
        {
            if(pending.Count>=Retain) return;
            var record=new Record{world=world,seed=seed,body=body,stamp=game.EcologyTime};
            if(!crew.IsHost)
            {
                if(proposed.Count>=Retain || Awaiting(record.Id)) return;
                proposed.Enqueue((record.Id,record.stamp+2));
            }
            pending.Add(record);
        }

        internal bool Awaiting(Key id)
        {
            if(dead.Contains(id)) return false;
            foreach(var claim in proposed) if(claim.id==id) return true;
            return false;
        }

        internal static double LongitudeDelta(double delta) =>
            Math.IEEERemainder(delta,2*Math.PI*OceanWorld.Radius);

        void Remember(Key key)
        {
            if(!dead.Add(key)) return;
            order.Enqueue(key);
            if(order.Count<=History) return;
            var expired=order.Dequeue();
            dead.Remove(expired);
            game.Fauna?.ForgetDeath(expired);
        }

        bool Accept(Record record)
        {
            var key=record.Id;
            if(!record.update)
            {
                if(dead.Contains(key)) return false;
                Remember(key);
                recent.Enqueue(key);
                if(recent.Count>Retain) bodies.Remove(recent.Dequeue());
            }
            else
            {
                if(!bodies.TryGetValue(key,out var old)) return false;
                var p=record.body.pose;
                var prior=old.body.pose;
                if(record.stamp<old.stamp || p.DeathTime<prior.DeathTime || p.Species!=prior.Species ||
                   p.Rank!=prior.Rank || p.Scale!=prior.Scale || p.AgeYears!=prior.AgeYears ||
                   p.Herd!=prior.Herd || record.body.hunter!=old.body.hunter ||
                   record.body.meat>old.body.meat || p.Clearance>prior.Clearance ||
                   Math.Abs(p.East-prior.East)>8 || Math.Abs(LongitudeDelta(p.North-prior.North))>8) return false;
            }
            bodies[key]=record;
            game.Fauna?.ConfirmDeath(in record);
            return true;
        }

        internal override void Tick(float dt,bool publish)
        {
            next-=dt;
            if(!publish || game.Fauna==null) return;
            while(proposed.Count!=0 && proposed.Peek().until<=game.EcologyTime) proposed.Dequeue();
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
                        r.stamp=game.EcologyTime;
                        r.update=true;
                        pending.Add(r);
                    }
                }
            }
            if(pending.Count==0) return;
            if(crew.IsHost) pending.RemoveAll(r=>!Accept(r));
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

        internal override void Joined(int peer)
        {
            var keys=order.ToArray();
            int count=keys.Length-recent.Count;
            for(int i=0;i<count;i+=384)
            {
                using var stream=new MemoryStream();
                using var w=new BinaryWriter(stream);
                w.Write((byte)0);
                int n=Math.Min(384,count-i);
                w.Write((ushort)n);
                for(int j=0;j<n;j++)
                {
                    var (world,seed,id)=keys[i+j];
                    w.Write((byte)world); w.Write(seed); w.Write(id);
                }
                Send(stream.ToArray(),peer);
            }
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
                if(source!=0) return Verdict.Malformed;
                n=reader.ReadUInt16();
                if(n is <1 or >384) return Verdict.Malformed;
                var keys=new Key[n];
                for(int i=0;i<n;i++)
                {
                    keys[i]=(reader.ReadByte(),reader.ReadUInt32(),reader.ReadUInt32());
                    if(!Valid(keys[i])) return Verdict.Malformed;
                }
                if(reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
                foreach(var key in keys)
                {
                    Remember(key);
                    game.Fauna?.MarkDeath(key);
                }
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
                var offset=pilot.Frame.Outside?f.Rotation*pilot.Frame.Feet:Vector3.zero;
                incoming.RemoveAll(r=>
                    f.World!=r.world || f.InTransfer || f.Orbit ||
                    Math.Abs(f.Latitude*OceanWorld.Radius+offset.x-r.body.pose.East)>600 ||
                    Math.Abs(LongitudeDelta(f.Longitude*OceanWorld.Radius+offset.z-r.body.pose.North))>600 ||
                    r.stamp>game.EcologyTime+5 || !r.update && !CurrentGeneration(in r) || !Accept(r));
                Flush(incoming,-1);
            }
            else foreach(var r in incoming) Accept(r);
            return Verdict.Applied;
        }

        static bool Valid(Key key) => (uint)key.Item1<OceanWorld.WorldCount &&
            OceanWorld.Seed(key.Item1)==key.Item2 && key.Item3!=0;

        static bool CurrentGeneration(in Record r)
        {
            // A natural death may arrive just inside a vacant birth slot.
            // Check both sides of the clock adjustment used by CrewWeather.
            var p=r.body.pose;
            uint id=p.Id;
            return FaunaPopulation.Profile(ref p,r.stamp) && p.Id==id ||
                FaunaPopulation.Profile(ref p,Math.Max(0,r.stamp-1)) && p.Id==id ||
                FaunaPopulation.Profile(ref p,r.stamp+1) && p.Id==id;
        }

        internal static void Write(BinaryWriter w,Record r)
        {
            var b=r.body;
            var p=b.pose;
            void Pair(Vector2 v) { w.Write(v.x); w.Write(v.y); }
            w.Write(r.update); w.Write((byte)r.world); w.Write(r.seed); w.Write(r.stamp);
            w.Write(p.Id); w.Write(p.Herd); w.Write((byte)p.Species); w.Write((byte)p.Rank);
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
                p.Species<=FaunaPopulation.Riftstalker && p.Rank<(p.Predator?1:FaunaPopulation.MaxFamily) &&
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
            if(game.Fauna==null) return;
            foreach(var key in order) game.Fauna.ForgetDeath(key);
            foreach(var record in pending) game.Fauna.ForgetDeath(record.Id);
        }
    }

    public sealed partial class FaunaField
    {
        internal bool MarkDeath(Key key)
        {
            bool first=killed.Add(key);
            var (planet,profile,id)=key;
            if(world!=planet || seed!=profile) return first;
            int live=Live(id);
            if(live>=0)
            {
                Detector.Forget(id);
                game.Pack.Scanner.Forget(id);
                Remove(live);
            }
            return first;
        }

        internal void ForgetDeath(Key key)
        {
            var (planet,profile,id)=key;
            killed.Remove(key);
            if(world!=planet || seed!=profile) return;
            for(int i=0;i<CarcassCount;i++)
                if(remains[i].pose.Id==id)
                {
                    remains[i]=remains[--CarcassCount];
                    remains[CarcassCount]=default;
                    break;
                }
        }

        internal void ConfirmDeath(in CrewMortality.Record record)
        {
            if(MarkDeath(record.Id) && record.body.hunter!=0) PredationCount++;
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
            DistanceSq(r.body.pose.East-eyeX,CrewMortality.LongitudeDelta(r.body.pose.North-eyeZ))<Range*Range;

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
            body.pose.North=eyeZ+CrewMortality.LongitudeDelta(body.pose.North-eyeZ);
            float elapsed=(float)Math.Clamp(game.EcologyTime-r.stamp,0,10);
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
