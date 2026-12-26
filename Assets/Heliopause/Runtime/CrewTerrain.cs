using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Guests report contact impulses, never depths or excavated volumes.
    // The host solves them against earlier cuts. A cursor per crew member
    // streams that same ordered history for live play and late joins.
    internal sealed class CrewTerrain : CrewReplica
    {
        const int Limit=8192, Batch=48, MarkBytes=37, RequestBytes=54;
        sealed class Cursor
        {
            internal int sent;
            internal uint request;
        }

        readonly Dictionary<int,Cursor> cursors=new();
        readonly List<(int world,ImpactField.Scar mark)> history=new();
        readonly Queue<byte[]> pending=new();
        readonly (int world,ImpactField.Scar mark)[] incoming=new (int,ImpactField.Scar)[Batch];
        int applied;
        uint submitted;
        internal bool Host => crew.IsHost;

        internal CrewTerrain(CrewSession crew,Expedition game):base(crew,game)
        {
            ImpactField.Network=this;
        }

        public override void Dispose()
        {
            if(ImpactField.Network==this) ImpactField.Network=null;
        }

        internal bool Commit(int world,in ImpactField.Scar mark)
        {
            if(!Host || history.Count>=Limit) return false;
            history.Add((world,mark));
            return true;
        }

        internal bool Propose(int world,double x,double z,Vector3 velocity,Vector3 normal,
            float penetration,float impulse,bool gear,bool scrape)
        {
            if(Host || crew.Visiting || pending.Count>=16 || applied>=Limit) return false;
            using var bytes=new MemoryStream(RequestBytes);
            using var w=new BinaryWriter(bytes);
            w.Write(++submitted);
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
            pending.Enqueue(bytes.ToArray());
            return true;
        }

        internal override void Tick(float dt,bool publish)
        {
            if(!publish) return;
            if(!Host)
            {
                while(pending.Count>0) Send(pending.Dequeue(),0);
                return;
            }
            foreach(var pair in cursors) Flush(pair.Key,pair.Value);
        }

        internal override void Joined(int peer)
        {
            if(!cursors.TryGetValue(peer,out var cursor)) cursors.Add(peer,cursor=new Cursor());
            Flush(peer,cursor);
        }

        internal override void Left(int peer) => cursors.Remove(peer);

        void Flush(int peer,Cursor cursor)
        {
            int n=Math.Min(Batch,history.Count-cursor.sent);
            if(n<=0) return;
            using var bytes=new MemoryStream(3+n*MarkBytes);
            using var w=new BinaryWriter(bytes);
            w.Write((ushort)cursor.sent);
            w.Write((byte)n);
            for(int i=0;i<n;i++)
            {
                var (world,m)=history[cursor.sent+i];
                w.Write((byte)world);
                w.Write(m.east);
                w.Write(m.north);
                w.Write(m.depth);
                w.Write(m.radius);
                w.Write(m.axis.x);
                w.Write(m.axis.y);
                w.Write(m.length);
            }
            Send(bytes.ToArray(),peer);
            cursor.sent+=n;
        }

        static bool Location(int world,double x,double z) => (uint)world<WorldCount &&
            Math.Abs(x)<=Math.PI*Radius*.5 && Math.Abs(z)<=Math.PI*Radius;

        internal override bool Receive(int source,BinaryReader reader)
        {
            long length=reader.BaseStream.Length-reader.BaseStream.Position;
            if(Host) return source>0 && length==RequestBytes && Request(source,reader);
            if(source!=0 || length<3) return false;
            int start=reader.ReadUInt16(), count=reader.ReadByte();
            if(count is <1 or >Batch || length!=3+MarkBytes*count || start>applied || start+count>Limit)
                return false;
            for(int i=0;i<count;i++)
            {
                int world=reader.ReadByte();
                double x=reader.ReadDouble(),z=reader.ReadDouble();
                float depth=reader.ReadSingle(),radius=reader.ReadSingle();
                var axis=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                float run=reader.ReadSingle();
                if(!Location(world,x,z) || !(depth is >0 and <=5) || !(radius is >=3 and <=16.5f) ||
                    !(axis.sqrMagnitude is >=.995f and <=1.005f) || !(run is >=0 and <=49)) return false;
                incoming[i]=(world,new ImpactField.Scar(world,x,z,depth,radius,axis,run));
            }
            // Nothing touches terrain until every mark in this batch validates.
            while(applied<start+count)
            {
                var (world,mark)=incoming[applied-start];
                ImpactField.Apply(world,mark);
                applied++;
            }
            return true;
        }

        bool Request(int source,BinaryReader reader)
        {
            uint sequence=reader.ReadUInt32();
            int world=reader.ReadByte();
            double x=reader.ReadDouble(),z=reader.ReadDouble();
            var velocity=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            var normal=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            float penetration=reader.ReadSingle(),impulse=reader.ReadSingle();
            byte flags=reader.ReadByte();
            if(sequence==0 || !Location(world,x,z) || !(velocity.sqrMagnitude<=360000f*360000f) ||
                !(normal.sqrMagnitude is >=.995f and <=1.005f) || !(penetration is >=0 and <=2) ||
                !(impulse is >=0 and <=500000) || flags>3) return false;
            var pilot=Pilot(source);
            if(pilot==null) return true;
            if(!cursors.TryGetValue(source,out var cursor)) cursors.Add(source,cursor=new Cursor());
            if(sequence<=cursor.request) return true;
            if(sequence!=cursor.request+1) return false;
            cursor.request=sequence;
            var f=pilot.Frame;
            if(pilot.Aboard!=source || f.World!=world || f.InTransfer || f.Orbit) return true;
            // The accompanying pose is post-impact. Allow for hull length
            // and a short slide, including from dry land into the water.
            double dx=x-f.Latitude*Radius,dz=Math.IEEERemainder(z-f.Longitude*Radius,2*Math.PI*Radius);
            double reach=42+Math.Min(200,velocity.magnitude*.12);
            if(dx*dx+dz*dz>reach*reach || !TryLand(world,x,z,out float deck,out _) ||
                Math.Abs(f.Altitude-deck)>reach) return true;
            ImpactField.Strike(world,x,z,velocity,normal,penetration,impulse,(flags&1)!=0,(flags&2)!=0);
            return true;
        }
    }
}
