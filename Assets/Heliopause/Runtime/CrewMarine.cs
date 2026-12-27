using System;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;
using Swimmer=Heliopause.MarineField.Swimmer;

namespace Heliopause
{
    // Send surface coordinates so pilots can project the same school onto their own deck frames.
    internal sealed class CrewMarine : CrewReplica
    {
        const float Range=CrewWildlife.AuthorityRadius;
        Swimmer[] pending=new Swimmer[MarineField.Capacity],streaming=new Swimmer[MarineField.Capacity];
        int owner=-1,planet=-1,count;
        float received,remaining,next;
        internal CrewMarine(CrewSession crew,Expedition game):base(crew,game) {}

        internal static void Write(BinaryWriter w,Swimmer[] group,int size)
        {
            w.Write((byte)size);
            for(int i=0;i<size;i++)
            {
                ref var a=ref group[i];
                ref var p=ref a.contact;
                w.Write(p.Id); w.Write(p.Group); w.Write((byte)p.Species);
                w.Write((byte)((p.Caring?1:0)|(p.Feeding?2:0)|(p.Juvenile?4:0)|(a.turn<0?8:0)));
                w.Write(p.East); w.Write(p.North); w.Write(a.y);
                w.Write((float)(a.homeX-p.East)); w.Write((float)(a.homeZ-p.North));
                w.Write(Mathf.Atan2(a.heading.x,a.heading.y));
                w.Write(p.course.x); w.Write(p.course.y);
                w.Write(p.Speed); w.Write(p.Depth); w.Write(p.Phase);
                w.Write(a.bank); w.Write(a.climb); w.Write(a.avoid);
                w.Write((byte)Mathf.RoundToInt(255*p.Alarm));
                w.Write((byte)Mathf.RoundToInt(255*p.Hurt));
                w.Write((byte)Mathf.RoundToInt(255*p.Rest));
            }
        }

        internal static bool Read(BinaryReader r,Swimmer[] group,out int size)
        {
            size=r.ReadByte();
            if(size>group.Length || r.BaseStream.Length-r.BaseStream.Position!=size*77) return false;
            for(int i=0;i<size;i++)
            {
                ref var a=ref group[i];
                a=default;
                ref var p=ref a.contact;
                p.Id=r.ReadUInt32(); p.Group=r.ReadUInt32(); p.Species=(MarineSpecies)r.ReadByte();
                int flags=r.ReadByte();
                if(flags>15 || p.Species>MarineSpecies.Ridgewhale) return false;
                for(int j=0;j<i;j++)
                    if(group[j].contact.Id==p.Id && group[j].contact.Group==p.Group) return false;
                p.Caring=(flags&1)!=0; p.Feeding=(flags&2)!=0; p.Juvenile=(flags&4)!=0;
                a.turn=(flags&8)!=0?-1:1;
                p.East=r.ReadDouble(); p.North=r.ReadDouble(); a.y=r.ReadSingle();
                float dx=r.ReadSingle(),dz=r.ReadSingle(),angle=r.ReadSingle();
                if(!(Math.Abs(p.East)<Radius*4 && Math.Abs(p.North)<Radius*4 && Mathf.Abs(a.y)<10000 &&
                    Mathf.Abs(dx)<2000 && Mathf.Abs(dz)<2000 && Mathf.Abs(angle)<=Mathf.PI)) return false;
                a.homeX=p.East+dx; a.homeZ=p.North+dz;
                a.heading=new(Mathf.Sin(angle),Mathf.Cos(angle));
                p.course=new(r.ReadSingle(),r.ReadSingle());
                p.Speed=r.ReadSingle(); p.Depth=r.ReadSingle(); p.Phase=r.ReadSingle();
                a.bank=r.ReadSingle(); a.climb=r.ReadSingle(); a.avoid=r.ReadSingle();
                if(!(p.course.sqrMagnitude<1.01f && p.Speed is >=0 and <=200 && Mathf.Abs(p.Depth)<10000 &&
                    p.Phase is >=0 and <=2*Mathf.PI && Mathf.Abs(a.bank)<=22 && Mathf.Abs(a.climb)<50 &&
                    a.avoid is >=0 and <=1)) return false;
                p.Alarm=r.ReadByte()/255f; p.Hurt=r.ReadByte()/255f; p.Rest=r.ReadByte()/255f;
                p.Scale=(p.Juvenile?.66f:1f)*Mathf.Lerp(.91f,1.07f,(p.Id&65535)/65535f);
                a.offset=2*Mathf.PI*((p.Id>>16)/65535f);
            }
            return true;
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            int body=reader.ReadByte();
            uint seed=reader.ReadUInt32();
            if((uint)body>=WorldCount || !Read(reader,pending,out int size)) return Verdict.Malformed;
            if(body!=World || seed!=Seed(body) || Authority(crew.LocalPeer,Range)!=source) return Verdict.Ignored;
            float now=Time.unscaledTime;
            remaining=owner==source && planet==body ? Mathf.Clamp(now-received,.05f,.2f) : 0;
            received=now;
            owner=source;
            planet=body;
            count=size;
            (pending,streaming)=(streaming,pending);
            return Verdict.Applied;
        }

        internal override void Tick(float dt,bool publish)
        {
            if(!publish || crew.Pilots.Length<2 || game.Marine==null || game.InOrbit || game.Route.Active ||
                game.Lost || game.Altitude>270 || Time.unscaledTime<next) return;
            next=Time.unscaledTime+.1f;
            foreach(var pilot in crew.Pilots)
            {
                if(pilot.Peer==crew.LocalPeer || Authority(pilot.Peer,Range)!=crew.LocalPeer) continue;
                using var stream=new MemoryStream(6+77*game.Marine.Count);
                using var w=new BinaryWriter(stream);
                w.Write((byte)World); w.Write(Seed(World));
                game.Marine.WriteSchool(w);
                Send(stream.ToArray());
                break;
            }
        }

        internal bool Follow(MarineField field,float dt)
        {
            if(owner<0 || planet!=World || Time.unscaledTime-received>.65f || owner!=Authority(crew.LocalPeer,Range))
            {
                owner=-1;
                return false;
            }
            field.FollowSchool(streaming,count,remaining>dt?dt/remaining:1);
            remaining=Mathf.Max(0,remaining-dt);
            return true;
        }

        internal override void Left(int peer)
        {
            if(owner==peer) owner=-1;
        }

        internal void Alert(in MarineContact animal,float y,ref float warning,ref Vector2 escape)
        {
            foreach(var pilot in crew.Pilots)
            {
                if(pilot.Peer==crew.LocalPeer || pilot.Frame.Lost) continue;
                var ship=Vessel(pilot.Peer);
                if(ship==null) continue;
                var f=ship.Frame;
                if(f.World!=World || f.Orbit || f.InTransfer || f.Lost) continue;
                var delta=new Vector3((float)(animal.East-f.Latitude*Radius),y-(float)f.Altitude,
                    (float)Math.IEEERemainder(animal.North-f.Longitude*Radius,Math.PI*2*Radius));
                float danger=Mathf.Max(f.Output,Mathf.Clamp01(f.Velocity.magnitude/10));
                float strength=1-Mathf.InverseLerp(14,23+danger*38,delta.magnitude);
                if(pilot.Frame.Outside)
                {
                    Vector3 suit=delta-f.Rotation*pilot.Frame.Feet;
                    float close=1-Mathf.InverseLerp(2,9,suit.magnitude);
                    if(close>strength) { strength=close; delta=suit; }
                }
                if(strength<=warning) continue;
                warning=strength;
                escape=new(delta.x,delta.z);
            }
        }
    }

    public sealed partial class MarineField
    {
        readonly Swimmer[] previous=new Swimmer[Capacity];
        internal void WriteSchool(BinaryWriter w) => CrewMarine.Write(w,animals,world==World?Count:0);

        internal void FollowSchool(Swimmer[] school,int size,float t)
        {
            if(t<1) Array.Copy(animals,previous,Count);
            for(int i=0;i<size;i++)
            {
                ref var a=ref animals[i];
                a=school[i];
                if(t>=1) continue;
                ref var p=ref a.contact;
                for(int j=0;j<Count;j++)
                {
                    ref var b=ref previous[j];
                    ref var q=ref b.contact;
                    if(q.Id!=p.Id || q.Group!=p.Group) continue;
                    p.East=q.East+(p.East-q.East)*t;
                    p.North=q.North+(p.North-q.North)*t;
                    p.Phase=Mathf.Repeat(q.Phase+t*(float)Math.IEEERemainder(p.Phase-q.Phase,Tau),Tau);
                    a.y=Mathf.Lerp(b.y,a.y,t);
                    a.heading=Vector2.Lerp(b.heading,a.heading,t).normalized;
                    a.bank=Mathf.Lerp(b.bank,a.bank,t);
                    a.climb=Mathf.Lerp(b.climb,a.climb,t);
                    break;
                }
            }
            Count=size;
        }
    }
}
