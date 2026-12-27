using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Heliopause
{
    // Places a pilot chose to show the crew. Each pilot writes only their own
    // list and sends all of it when it changes, at most once a second. The
    // rest of their places never leave their machine.
    internal sealed class CrewPlaces : CrewReplica
    {
        static readonly UTF8Encoding Utf8=new(false,true);
        // Half a turn in 31 bits is 2.5 mm on the ground of any planet, so
        // the message does not depend on how large the planet is.
        const double Grain=int.MaxValue/Math.PI;
        const int NameBytes=3*Landmark.NameLimit;
        readonly Dictionary<int,List<(int world,Landmark place)>> others=new();
        readonly List<(int world,Landmark place)> own=new();
        byte[] sent={0};
        int version=-1;
        float next;

        internal CrewPlaces(CrewSession crew,Expedition game):base(crew,game) => game.Map.RestorePins(Journey.Places);

        internal static byte[] Encode(List<(int world,Landmark place)> places)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            writer.Write((byte)places.Count);
            foreach(var (world,place) in places)
            {
                var name=Utf8.GetBytes(place.Name);
                writer.Write((byte)world);
                writer.Write((byte)place.Kind);
                writer.Write((int)Math.Round(place.Latitude*Grain));
                writer.Write((int)Math.Round(place.Longitude*Grain));
                writer.Write((byte)name.Length);
                writer.Write(name);
            }
            return stream.ToArray();
        }

        // Rounding can carry a pole or the date line a hair past its limit.
        static double Angle(int steps,double limit)
        {
            double angle=steps/Grain;
            return Math.Abs(angle)<=limit+1/Grain?Math.Clamp(angle,-limit,limit):double.NaN;
        }

        // Everything is checked before any of it is used. One bad entry
        // refuses the whole list and the sender with it.
        internal static bool Read(BinaryReader reader,out List<(int world,Landmark place)> places)
        {
            int count=reader.ReadByte();
            places=new(Math.Min(count,StarMap.ShareLimit));
            if(count>StarMap.ShareLimit) return false;
            for(int i=0;i<count;i++)
            {
                int world=reader.ReadByte(),kind=reader.ReadByte();
                double latitude=Angle(reader.ReadInt32(),Math.PI/2),longitude=Angle(reader.ReadInt32(),Math.PI);
                int length=reader.ReadByte();
                if(!Landmark.ValidKind(kind) || !StarMap.ValidSurfacePin(world,latitude,longitude) || length>NameBytes) return false;
                var bytes=reader.ReadBytes(length);
                if(bytes.Length!=length) return false;
                string name=Utf8.GetString(bytes);
                if(!Landmark.ValidName(name)) return false;
                places.Add((world,new Landmark { Latitude=latitude,Longitude=longitude,Name=name,Kind=(PlaceKind)kind }));
            }
            return true;
        }

        internal override void Tick(float dt,bool publish)
        {
            if(!publish || version==game.Map.ShareVersion || Time.unscaledTime<next) return;
            version=game.Map.ShareVersion;
            game.Map.Shared(own);
            var packet=Encode(own);
            if(packet.AsSpan().SequenceEqual(sent)) return;
            sent=packet;
            next=Time.unscaledTime+1;
            Send(packet);
        }

        internal override void Joined(int peer)
        {
            if(sent.Length>1) Replay(crew.LocalPeer,sent,peer);
            foreach(var list in others)
                if(list.Key!=peer && list.Value.Count>0) Replay(list.Key,Encode(list.Value),peer);
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            if(source==crew.LocalPeer || !Read(reader,out var places)) return Verdict.Malformed;
            others[source]=places;
            return Verdict.Applied;
        }

        internal override void Left(int peer) => others.Remove(peer);

        internal IEnumerable<(string owner,Landmark place)> On(int world)
        {
            foreach(var list in others)
            {
                string owner=Pilot(list.Key)?.Name;
                if(owner==null) continue;
                foreach(var (at,place) in list.Value) if(at==world) yield return (owner,place);
            }
        }
    }
}
