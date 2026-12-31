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

        // Positions count from the first of the school, in steps nobody can see
        // from a deck. A school of forty-eight fits in a kilobyte and a half.
        const int FishBytes=40;

        static void Fish(CrewWire w,ref Swimmer a,double east,double north)
        {
            ref var p=ref a.contact;
            w.Number(ref p.Id); w.Number(ref p.Group);
            if(p.Placed)
            {
                w.Flag(ref p.Stranded);
                w.Fraction(ref a.exposure);
            }
            int species=(int)p.Species;
            w.Int(ref species,0,(int)MarineSpecies.Ridgewhale);
            p.Species=(MarineSpecies)species;
            w.Flag(ref p.Caring); w.Flag(ref p.Feeding); w.Flag(ref p.Juvenile);
            bool left=a.turn<0;
            w.Flag(ref left);
            double e=p.East-east,n=p.North-north,x=a.homeX-p.East,z=a.homeZ-p.North;
            w.Step(ref e,-4096,4096,1d/32); w.Step(ref n,-4096,4096,1d/32);
            w.Step(ref x,-2000,2000,.5); w.Step(ref z,-2000,2000,.5);
            w.Step(ref a.y,-10000,10000,1d/32);
            float angle=Mathf.Atan2(a.heading.x,a.heading.y);
            w.Step(ref angle,-4,4,1d/256);
            w.Step(ref p.course.x,-1.01,1.01,1d/64); w.Step(ref p.course.y,-1.01,1.01,1d/64);
            w.Step(ref p.Speed,0,200,1d/32); w.Step(ref p.Depth,-10000,10000,1d/16);
            w.Step(ref p.Phase,0,6.5,1d/64);
            w.Step(ref a.bank,-22,22,1d/8); w.Step(ref a.climb,-50,50,1d/16);
            w.Fraction(ref a.avoid,5); w.Fraction(ref p.Alarm,5); w.Fraction(ref p.Hurt,5); w.Fraction(ref p.Rest,5);
            if(!w.Reading) return;
            a.turn=left?-1:1;
            p.East=east+e; p.North=north+n;
            a.homeX=p.East+x; a.homeZ=p.North+z;
            a.heading=new(Mathf.Sin(angle),Mathf.Cos(angle));
            p.Phase=Mathf.Min(p.Phase,2*Mathf.PI);
        }

        // An animal that has strayed out of these ranges is left out.
        internal static void Write(BinaryWriter w,Swimmer[] group,int size)
        {
            var one=CrewWire.Writer(FishBytes);
            using var bytes=new MemoryStream(FishBytes*size);
            byte count=0;
            double east=size>0?group[0].contact.East:0,north=size>0?group[0].contact.North:0;
            for(int i=0;i<size;i++)
            {
                var a=group[i];
                Fish(one.Write(),ref a,east,north);
                if(!one.Ok) continue;
                bytes.Write(one.Written);
                count++;
            }
            w.Write(count);
            w.Write(east); w.Write(north);
            w.Write(bytes.ToArray());
        }

        internal static bool Read(BinaryReader r,int world,Swimmer[] group,out int size)
        {
            size=r.ReadByte();
            double east=r.ReadDouble(),north=r.ReadDouble();
            if(size>group.Length || !(Math.Abs(east)<RadiusOf(world)*4 && Math.Abs(north)<RadiusOf(world)*4)) return false;
            var w=new CrewWire().Read(r.ReadBytes((int)(r.BaseStream.Length-r.BaseStream.Position)));
            for(int i=0;i<size;i++)
            {
                ref var a=ref group[i];
                a=default;
                Fish(w,ref a,east,north);
                w.Align();
                ref var p=ref a.contact;
                if(!w.Ok || !(p.course.sqrMagnitude<1.1f)) return false;
                for(int j=0;j<i;j++)
                    if(group[j].contact.Id==p.Id && group[j].contact.Group==p.Group) return false;
                p.Scale=p.Placed?1:(p.Juvenile?.66f:1f)*Mathf.Lerp(.91f,1.07f,(p.Id&65535)/65535f);
                a.offset=2*Mathf.PI*((p.Id>>16)/65535f);
            }
            return w.Finished;
        }

        internal override bool Wanted(int listener,int source) => CrewWildlife.Runs(crew,listener,source);

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            int body=reader.ReadByte();
            uint seed=reader.ReadUInt32();
            if((uint)body>=WorldCount || !Read(reader,body,pending,out int size)) return Verdict.Malformed;
            if(crew.LocalPeer<0 || body!=World || seed!=Seed(body) || Authority(crew.LocalPeer,Range)!=source) return Verdict.Ignored;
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
                game.Lost || game.OverGround>270 || Time.unscaledTime<next) return;
            next=Time.unscaledTime+1/7.5f;
            foreach(var pilot in crew.Pilots)
            {
                if(pilot.Peer==crew.LocalPeer || Authority(pilot.Peer,Range)!=crew.LocalPeer) continue;
                using var stream=new MemoryStream(22+FishBytes*game.Marine.Count);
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
