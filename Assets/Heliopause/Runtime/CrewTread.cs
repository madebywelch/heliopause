using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // The way a vehicle went, never the plants it broke. Riders send quantised
    // steps, the host holds them against the pose it already knows, and every
    // peer lays the accepted ones into its own FloraTread.
    internal sealed class CrewTread : CrewReplica
    {
        const byte Snapshot=2;
        readonly Queue<(int peer,FloraTread.Cursor cursor)> pending=new();
        const float Batch=.2f, Reach=16, Fastest=14;
        readonly FloraField field;
        readonly FloraTread tread;
        readonly FloraPassage[] outgoing={new(),new()};
        readonly FloraPassage incoming=new();
        // How far each pilot may still have driven and how many marks they may
        // still have left, by the time since anyone looked.
        readonly Dictionary<int,(double way,double marks,double at)> allowance=new();
        float due;
        int tail;

        internal long Sent { get; private set; }
        internal int Refused { get; private set; }

        internal CrewTread(CrewSession crew,Expedition game):base(crew,game)
        {
            field=crew.LocalFlora;
            tread=crew.Flora.tread;
            // A guest walks the host's ground, not the ground it left behind.
            if(!crew.IsHost) tread.Clear();
        }

        internal void Add(FloraPassage from,int index)
        {
            if(!crew.Active || crew.Pilots.Length<2) return;
            var to=outgoing[(int)from.kind];
            ref var step=ref from.steps[index];
            if(from.kind==FloraPassage.Kind.Marks)
            {
                bool near=Math.Abs((long)from.east-to.east)<30000 && Math.Abs((long)from.north-to.north)<30000;
                if(!near || !to.Follows(from.world,from.seed,from.kind,from.time) || from.time-tail>255)
                {
                    Flush(to);
                    to.Begin(from.kind,from.world,from.seed,from.east,from.north,from.time);
                    tail=from.time;
                }
                var mark=step;
                (mark.east,mark.north,mark.wait)=((short)(from.east-to.east),(short)(from.north-to.north),(byte)(from.time-tail));
                tail=from.time;
                to.steps[to.count++]=mark;
                return;
            }
            // The last step of one message is where the next one begins.
            int x=from.east,z=from.north,t=from.time;
            for(int i=0;i<index;i++) (x,z,t)=(x+from.steps[i].east,z+from.steps[i].north,t+from.steps[i].wait);
            int ex=to.east,ez=to.north;
            for(int i=0;i<to.count;i++) (ex,ez)=(ex+to.steps[i].east,ez+to.steps[i].north);
            if(!to.Follows(from.world,from.seed,from.kind,to.time,from.ride) || ex!=x || ez!=z)
            {
                Flush(to);
                to.Begin(from.kind,from.world,from.seed,x,z,t,from.ride);
                to.steps[to.count++]=new FloraPassage.Step{yaw=from.steps[index-1].yaw};
            }
            to.steps[to.count++]=step;
        }

        internal static void Write(BinaryWriter w,FloraPassage p)
        {
            // The high half names the vehicle.
            w.Write((byte)((int)p.kind|(int)p.ride<<4));
            w.Write((byte)p.world);
            w.Write(p.seed);
            w.Write(p.east);
            w.Write(p.north);
            w.Write(p.time);
            w.Write((byte)p.count);
            bool four=VehicleSpec.Of(p.ride).Wheels.Length>3;
            for(int i=0;i<p.count;i++)
            {
                ref var s=ref p.steps[i];
                w.Write(s.yaw);
                if(p.kind==FloraPassage.Kind.Marks)
                {
                    w.Write(s.east);
                    w.Write(s.north);
                    w.Write(s.radius);
                    w.Write((byte)s.press);
                    w.Write(s.wait);
                }
                else if(i>0)
                {
                    w.Write((sbyte)s.east);
                    w.Write((sbyte)s.north);
                    w.Write(s.sweep);
                    if(four) { w.Write(s.press); w.Write(s.wait); }
                    else w.Write((ushort)(s.press|s.wait<<12));
                }
            }
        }

        internal static bool Read(BinaryReader r,FloraPassage p)
        {
            int kind=r.ReadByte(), ride=kind>>4;
            kind&=15;
            if(kind>1 || ride>(kind==1?0:(int)VehicleKind.Drover)) return false;
            p.Begin((FloraPassage.Kind)kind,r.ReadByte(),r.ReadUInt32(),r.ReadInt32(),r.ReadInt32(),r.ReadInt32(),(VehicleKind)ride);
            bool four=VehicleSpec.Of(p.ride).Wheels.Length>3;
            int count=r.ReadByte();
            if(count<(kind==0?2:1) || count>FloraPassage.Most || p.world>=WorldCount || p.time<0) return false;
            if(Math.Abs((long)p.east)>FloraPassage.Grid*(RadiusOf(p.world)*Math.PI*.5+12000) ||
                Math.Abs((long)p.north)>FloraPassage.Grid*(RadiusOf(p.world)*Math.PI+12000)) return false;
            for(int i=0;i<count;i++)
            {
                var s=new FloraPassage.Step{yaw=r.ReadByte()};
                if(kind==1)
                {
                    (s.east,s.north,s.radius,s.press,s.wait)=(r.ReadInt16(),r.ReadInt16(),r.ReadByte(),r.ReadByte(),r.ReadByte());
                    if(s.radius==0) return false;
                }
                else if(i>0)
                {
                    (s.east,s.north,s.sweep)=(r.ReadSByte(),r.ReadSByte(),r.ReadByte());
                    int word=r.ReadUInt16();
                    (s.press,s.wait)=four?((ushort)word,r.ReadByte()):((ushort)(word&4095),(byte)(word>>12));
                }
                p.steps[i]=s;
            }
            p.count=count;
            return r.BaseStream.Position==r.BaseStream.Length;
        }

        void Flush(FloraPassage p)
        {
            if(p.count>(p.kind==FloraPassage.Kind.Wheels?1:0))
            {
                using var stream=new MemoryStream(32+8*p.count);
                using var writer=new BinaryWriter(stream);
                Write(writer,p);
                Send(stream.ToArray(),crew.IsHost?-1:0);
                Sent+=stream.Length;
            }
            p.count=0;
        }

        internal override void Tick(float dt,bool publish)
        {
            due-=dt;
            if(!publish) return;
            if(due<=0)
            {
                due=Batch;
                foreach(var p in outgoing) Flush(p);
            }
            // A page already includes the host's unsent steps. Flush those
            // first so the receiver never applies them again over the page.
            if(pending.Count==0 || outgoing[0].count+outgoing[1].count!=0) return;
            CatchUp();
        }

        bool Spend(int peer,double way,double marks)
        {
            double now=Time.unscaledTimeAsDouble;
            var left=allowance.TryGetValue(peer,out var known) ? known : (3*Fastest,60,now);
            left=(Math.Min(3*Fastest,left.way+(now-left.at)*Fastest)-way,Math.Min(60,left.marks+(now-left.at)*30)-marks,now);
            allowance[peer]=left;
            return left.way>=0 && left.marks>=0;
        }

        void Forget(int peer)
        {
            for(int i=pending.Count;i>0;i--)
            {
                var item=pending.Dequeue();
                if(item.peer!=peer) pending.Enqueue(item);
            }
        }

        internal override void Left(int peer)
        {
            allowance.Remove(peer);
            Forget(peer);
        }

        internal override void Joined(int peer)
        {
            Forget(peer);
            if(tread.Count>0) pending.Enqueue((peer,null));
        }

        // Round robin. Bound the work of simultaneous arrivals and never
        // build a second page while the first waits for upload budget.
        void CatchUp()
        {
            int now=FloraTread.Tick(BinarySystem.Time);
            int pages=4;
            var shared=new List<FloraTread.Page>(pages);
            for(int i=pending.Count;i>0 && pages>0;i--)
            {
                var (peer,cursor)=pending.Dequeue();
                if(Pilot(peer) is not CrewPilot pilot || pilot.Away) continue;
                if(!crew.HistoryReady(peer,Channel))
                {
                    pending.Enqueue((peer,cursor));
                    continue;
                }
                pages--;
                if(cursor==null)
                {
                    Place? centre=Vessel(peer) is CrewPilot deck && pilot.Frame.Stands(deck.Frame,out var feet) ? feet : null;
                    cursor=tread.NearFirst(centre,now);
                }
                var record=tread.Next(cursor,now,shared);
                if(record==null) continue;
                var payload=new byte[1+record.Length];
                payload[0]=Snapshot;
                record.CopyTo(payload,1);
                crew.Publish(this,crew.Endpoint,payload,peer,history:true);
                if(cursor.More) pending.Enqueue((peer,cursor));
            }
        }

        // Load, speed and place must be ones the known vehicle can have. A late
        // message is measured against a late pose, so it gets some room.
        bool Plausible(int source,FloraPassage p)
        {
            if(Pilot(source) is not CrewPilot pilot || Vessel(source) is not CrewPilot vessel) return false;
            var frame=vessel.Frame;
            if(frame.World!=p.world || frame.Orbit || frame.InTransfer || pilot.Frame.Lost) return false;
            int now=FloraTread.Tick(BinarySystem.Time);
            if(p.time>now+3*FloraTread.Ticks || p.time<now-15*FloraTread.Ticks) return false;
            bool Near(double x,double z,Vector3 local,float reach)
            {
                var at=frame.Rotation*local;
                double size=RadiusOf(frame.World);
                double dx=x/FloraPassage.Grid-frame.Latitude*size-at.x;
                double dz=Math.IEEERemainder(z/FloraPassage.Grid-frame.Longitude*size-at.z,2*Math.PI*size);
                return dx*dx+dz*dz<reach*reach;
            }
            if(p.kind==FloraPassage.Kind.Marks)
            {
                if(!Spend(source,0,p.count)) return false;
                for(int i=0;i<p.count;i++)
                {
                    ref var s=ref p.steps[i];
                    double x=p.east+s.east,z=p.north+s.north;
                    // A boot. Everything larger belongs to the captain's ship.
                    if(s.radius<=3 && s.press<=.5f*FloraTread.Full && pilot.Frame.Outside && Near(x,z,pilot.Frame.Feet,8)) continue;
                    if(vessel.Peer!=source || s.radius>16*6 || frame.Altitude>60 || !Near(x,z,Vector3.zero,45)) return false;
                }
                return true;
            }
            var trikes=crew.Get<CrewTrikes>();
            if(!trikes.Ridden(source,out var pose) || pose.Kind!=p.ride) return false;
            var spec=VehicleSpec.Of(p.ride);
            var heaviest=Footprints.Rolling.Load(pose.Loaded?120*spec.Cargo.Length:0,0,0,spec);
            double way=0;
            int east=p.east,north=p.north;
            for(int i=1;i<p.count;i++)
            {
                ref var s=ref p.steps[i];
                east+=s.east;
                north+=s.north;
                float step=Mathf.Sqrt(s.east*s.east+s.north*s.north)/FloraPassage.Grid;
                if(step>2.6f || !Near(east,north,pose.Position,Reach)) return false;
                way+=step;
                // Trim what no laden vehicle could weigh instead of losing the way.
                for(int wheel=0;wheel<spec.Wheels.Length;wheel++)
                {
                    float most=1.7f*Mathf.Sqrt(heaviest[wheel]/(2000*spec.Wheels[wheel].Half));
                    int cap=Mathf.Min(15,Mathf.CeilToInt(most*FloraTread.Full/17)), press=s.press>>(4*wheel)&15;
                    if(press>cap) s.press=(ushort)(s.press&~(15<<(4*wheel))|cap<<(4*wheel));
                }
            }
            return Spend(source,way,0);
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            var stream=(MemoryStream)reader.BaseStream;
            int size=(int)(stream.Length-stream.Position);
            if(size<2) return Verdict.Malformed;
            // The first packets can come before the field has seen the crew's clock.
            tread.Follow(true,BinarySystem.Time);
            int kind=reader.ReadByte();
            if(kind==Snapshot)
            {
                if(crew.IsHost || source!=0 || !tread.Read(reader.ReadBytes(size-1),FloraTread.Tick(BinarySystem.Time)))
                    return Verdict.Malformed;
                field?.Regrown();
                return Verdict.Applied;
            }
            stream.Position--;
            if(!Read(reader,incoming)) return Verdict.Malformed;
            if(incoming.seed!=Seed(incoming.world)) return Verdict.Ignored;
            if(crew.IsHost)
            {
                if(!Plausible(source,incoming)) { Refused++; return Verdict.Ignored; }
                using var copy=new MemoryStream(size);
                using var writer=new BinaryWriter(copy);
                Write(writer,incoming);
                var payload=copy.ToArray();
                // In the host's name. The driver may be gone by the time a
                // newcomer gets to this part of the history.
                foreach(var pilot in crew.Pilots) if(pilot.Peer>0 && pilot.Peer!=source) Send(payload,pilot.Peer);
            }
            incoming.Lay(tread);
            field?.RefreshPassage(incoming);
            return Verdict.Applied;
        }
    }

    internal sealed partial class FloraTread
    {
        // Freeze only the addresses. Read current marks just before sending
        // them, since live passages continue between pages.
        internal sealed class Cursor
        {
            internal readonly List<(double distance,int last,(int world,uint seed,int x,int z) key)> entries=new();
            internal int next;
            internal bool More => next<entries.Count;
        }

        internal Cursor NearFirst(Place? centre,int now)
        {
            var cursor=new Cursor();
            foreach(var pair in tiles)
            {
                var key=pair.Key;
                if(now-pair.Value.last>=Lifetime(key.world)) continue;
                double distance=double.PositiveInfinity;
                if(centre is Place at && key.world==at.World)
                {
                    double x=(key.x+.5)*Side-at.East;
                    double z=Math.IEEERemainder((key.z+.5)*Side-at.North,2*Math.PI*RadiusOf(key.world));
                    distance=x*x+z*z;
                }
                cursor.entries.Add((distance,pair.Value.last,key));
            }
            cursor.entries.Sort((a,b)=>a.distance!=b.distance ? a.distance.CompareTo(b.distance) : b.last.CompareTo(a.last));
            return cursor;
        }

        // Valid only within one CatchUp call, while marks and clock are fixed.
        internal sealed class Page
        {
            internal (int world,uint seed,int x,int z)[] keys;
            internal byte[] bytes;
        }

        internal byte[] Next(Cursor cursor,int now,List<Page> shared=null)
        {
            order.Clear();
            Span<int> ends=stackalloc int[Bundle];
            while(cursor.More && order.Count<Bundle)
            {
                var key=cursor.entries[cursor.next++].key;
                if(!tiles.TryGetValue(key,out var tile) || now-tile.last>=Lifetime(key.world)) continue;
                ends[order.Count]=cursor.next;
                order.Add((tile.last,key));
            }
            if(order.Count==0) return null;
            int count=order.Count;
            if(shared!=null)
            foreach(var page in shared)
            {
                int n=page.keys.Length;
                if(n>count) continue;
                int i=0;
                while(i<n && page.keys[i]==order[i].key) i++;
                if(i!=n) continue;
                cursor.next=ends[n-1];
                return page.bytes;
            }
            var bytes=Encode(0,count,now);
            while(bytes.Length>Record && count>1)
            {
                count/=2;
                bytes=Encode(0,count,now);
            }
            if(shared!=null)
            {
                var keys=new (int world,uint seed,int x,int z)[count];
                for(int i=0;i<count;i++) keys[i]=order[i].key;
                shared.Add(new Page {keys=keys,bytes=bytes});
            }
            cursor.next=ends[count-1];
            return bytes;
        }
    }
}
