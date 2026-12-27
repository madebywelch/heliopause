using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // The host owns the ground. Guests report contact impulses, and the strokes
    // their own ships ploughed, and see both once the host has put them in order.
    // A stroke is 29 bytes with its world and its place in the list, and goes to
    // each pilot once. The host alone decides what replaces what. A late join
    // first gets the ground as it is. A still world sends nothing.
    internal sealed class CrewTerrain : CrewReplica
    {
        const int Batch=96, MarkBytes=GroundStroke.Bytes+3, StrikeBytes=54, StrokeBytes=GroundStroke.Bytes+5;
        sealed class Cursor
        {
            internal readonly Queue<(int world,int slot,GroundStroke mark)> due=new();
            internal uint request;
            // Requests may be missing after a broken line, never repeated.
            internal bool gap;
        }

        readonly Dictionary<int,Cursor> cursors=new();
        readonly Queue<byte[]> pending=new();
        readonly (int world,int slot,GroundStroke mark)[] incoming=new (int,int,GroundStroke)[Batch];
        uint submitted;
        float listening;
        internal bool Host => crew.IsHost;

        internal CrewTerrain(CrewSession crew,Expedition game):base(crew,game)
        {
            ImpactField.Network=this;
        }

        public override void Dispose()
        {
            if(ImpactField.Network==this) ImpactField.Network=null;
        }

        internal void Accepted(int world,int slot,in GroundStroke mark)
        {
            foreach(var cursor in cursors.Values) cursor.due.Enqueue((world,slot,mark));
        }

        bool Submit(int size,Action<BinaryWriter> body)
        {
            if(Host || crew.Visiting || pending.Count>=16) return false;
            using var bytes=new MemoryStream(size);
            using var w=new BinaryWriter(bytes);
            w.Write(++submitted);
            body(w);
            pending.Enqueue(bytes.ToArray());
            return true;
        }

        internal bool Propose(int world,double x,double z,Vector3 velocity,Vector3 normal,
            float penetration,float impulse,bool gear,bool scrape) => Submit(StrikeBytes,w=>
        {
            w.Write((byte)world);
            w.Write(x);
            w.Write(z);
            w.Write(velocity.x);
            w.Write(velocity.y);
            w.Write(velocity.z);
            w.Write(normal.x);
            w.Write(normal.y);
            w.Write(normal.z);
            w.Write(Mathf.Clamp(penetration,0,2));
            w.Write(Mathf.Clamp(impulse,0,500000));
            w.Write((byte)((gear?1:0)|(scrape?2:0)));
        });

        internal bool Propose(int world,GroundStroke stroke) => Submit(StrokeBytes,w=>
        {
            w.Write((byte)world);
            stroke.Write(w);
        });

        internal override void Tick(float dt,bool publish)
        {
            listening+=dt;
            if(!publish) return;
            if(!Host)
            {
                while(pending.Count>0) Send(pending.Dequeue(),0);
                return;
            }
            foreach(var pair in cursors) Flush(pair.Key,pair.Value);
        }

        // Also after a broken line. Then all of it goes out again.
        internal override void Joined(int peer)
        {
            cursors.Remove(peer,out var before);
            var cursor=Track(peer);
            cursor.request=before?.request??0;
            cursor.gap=cursor.request!=0;
            Flush(peer,cursor);
        }

        internal override void Left(int peer) => cursors.Remove(peer);

        Cursor Track(int peer)
        {
            if(cursors.TryGetValue(peer,out var cursor)) return cursor;
            cursors.Add(peer,cursor=new Cursor());
            foreach(var mark in ImpactField.Everything()) cursor.due.Enqueue(mark);
            return cursor;
        }

        void Flush(int peer,Cursor cursor)
        {
            int n=Math.Min(Batch,cursor.due.Count);
            if(n==0) return;
            using var bytes=new MemoryStream(1+n*MarkBytes);
            using var w=new BinaryWriter(bytes);
            w.Write((byte)n);
            for(int i=0;i<n;i++)
            {
                var (world,slot,mark)=cursor.due.Dequeue();
                w.Write((byte)world);
                w.Write((ushort)slot);
                mark.Write(w);
            }
            Send(bytes.ToArray(),peer);
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            long length=reader.BaseStream.Length-reader.BaseStream.Position;
            if(Host) return source>0 && (length==StrikeBytes || length==StrokeBytes) ?
                Request(source,reader,length==StrokeBytes) : Verdict.Malformed;
            if(source!=0 || length<1) return Verdict.Malformed;
            int count=reader.ReadByte();
            if(count is <1 or >Batch || length!=1+MarkBytes*count) return Verdict.Malformed;
            Span<int> known=stackalloc int[WorldCount];
            for(int i=0;i<WorldCount;i++) known[i]=ImpactField.Strokes(i);
            for(int i=0;i<count;i++)
            {
                int world=reader.ReadByte();
                int slot=reader.ReadUInt16();
                if(world>=WorldCount || slot>known[world] || slot>=ImpactField.Limit) return Verdict.Malformed;
                if(slot==known[world]) known[world]++;
                var mark=GroundStroke.Read(reader,world);
                if(!mark.Valid) return Verdict.Malformed;
                incoming[i]=(world,slot,mark);
            }
            // Nothing touches terrain until every mark in this batch validates.
            for(int i=0;i<count;i++)
            {
                var (world,slot,mark)=incoming[i];
                // The same ground a second time, after a broken line.
                if(ImpactField.Has(world,slot,mark)) continue;
                ImpactField.Apply(world,slot,mark);
                // The history of a late join arrives silently.
                if(listening>3) game.weather.Crash.Echo(game,world,mark);
            }
            return Verdict.Applied;
        }

        Verdict Request(int source,BinaryReader reader,bool ploughed)
        {
            uint sequence=reader.ReadUInt32();
            int world=reader.ReadByte();
            if(world>=WorldCount) return Verdict.Malformed;
            GroundStroke stroke=default;
            double x,z;
            var velocity=Vector3.zero;
            var normal=Vector3.up;
            float penetration=0,impulse=0;
            byte flags=0;
            if(ploughed)
            {
                stroke=GroundStroke.Read(reader,world);
                x=stroke.east;
                z=stroke.north;
                if(!stroke.Valid) return Verdict.Malformed;
            }
            else
            {
                x=reader.ReadDouble();
                z=reader.ReadDouble();
                velocity=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                normal=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                penetration=reader.ReadSingle();
                impulse=reader.ReadSingle();
                flags=reader.ReadByte();
            }
            if(sequence==0 || !Place.Valid(world,x,z) || !(velocity.sqrMagnitude<=360000f*360000f) ||
                !(normal.sqrMagnitude is >=.995f and <=1.005f) || !(penetration is >=0 and <=2) ||
                !(impulse is >=0 and <=500000) || flags>3) return Verdict.Malformed;
            var pilot=Pilot(source);
            if(pilot==null) return Verdict.Ignored;
            var cursor=Track(source);
            if(sequence<=cursor.request) return Verdict.Ignored;
            if(sequence!=cursor.request+1 && !cursor.gap) return Verdict.Malformed;
            cursor.gap=false;
            cursor.request=sequence;
            var f=pilot.Frame;
            if(pilot.Aboard!=source || f.World!=world || f.InTransfer || f.Orbit) return Verdict.Ignored;
            // The accompanying pose is post-impact. Allow for hull length
            // and a short slide, including from dry land into the water.
            double dx=x-f.Latitude*Radius,dz=Math.IEEERemainder(z-f.Longitude*Radius,2*Math.PI*Radius);
            double reach=ploughed ? 160 : 42+Math.Min(200,velocity.magnitude*.12);
            if(dx*dx+dz*dz>reach*reach || !TryLand(world,x,z,out float deck,out _) ||
                Math.Abs(f.Altitude-deck)>reach) return Verdict.Ignored;
            if(!ploughed)
            {
                ImpactField.Strike(world,x,z,velocity,normal,penetration,impulse,(flags&1)!=0,(flags&2)!=0);
                return Verdict.Applied;
            }
            // Only a hull or its crew can have made it.
            if(stroke.radius>60 || stroke.depth is <0 or >80 || stroke.length>80 || stroke.swell>20) return Verdict.Ignored;
            if(ImpactField.Lay(world,stroke)!=ImpactField.Laid.Done) return Verdict.Ignored;
            game.weather.Crash.Echo(game,world,stroke);
            return Verdict.Applied;
        }
    }
}
