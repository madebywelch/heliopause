using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // How a channel's records supersede each other.
    // Stream: sampled over and over. A missing record is replaced by the next.
    // State: the newest value wins, but it is sent once. Never leave one out.
    // Log: every record counts, in order.
    internal enum Flow { Stream, State, Log }

    // Who may write. Owner: each pilot writes only their own and the host
    // passes it on. Host: guests may ask, and only the host's record is fact.
    internal enum Writer { Owner, Host }

    // Applied: used. Ignored: well formed but late, elsewhere, or in
    // disagreement with something this machine worked out. Counted, never
    // fatal, and still relayed. Malformed: the bytes break the format.
    internal enum Verdict { Applied, Ignored, Malformed }

    // Roster messages describe pilots. Keep changing world state separate
    // so that idle actors and retained events cost nothing on pose updates.
    internal abstract class CrewReplica : IDisposable
    {
        protected readonly CrewSession crew;
        protected readonly Expedition game;
        internal byte Channel;
        protected CrewReplica(CrewSession crew,Expedition game)
        {
            this.crew=crew;
            this.game=game;
        }

        protected CrewPilot Pilot(int peer) => crew.Pilot(peer);
        protected CrewPilot Vessel(int peer) => Pilot(peer) is CrewPilot p?Pilot(p.Aboard):null;
        protected void Send(byte[] payload,int target=-1) => crew.Publish(this,crew.LocalPeer,payload,target);
        protected void Replay(int source,byte[] payload,int target)
        {
            if(crew.IsHost && target>0) crew.Publish(this,source,payload,target);
        }

        protected int Authority(int peer,float radius=400f) => crew.Authority(peer,radius);
        protected bool Nearby(int a,int b,float radius) => crew.Nearby(a,b,radius);
        internal virtual void Tick(float dt,bool publish) {}
        // Check every range before touching the world, on every machine. Judge
        // distance and plausibility on the host only.
        internal abstract Verdict Receive(int source,BinaryReader reader);
        internal virtual void Joined(int peer) {}
        internal virtual void Left(int peer) {}
        public virtual void Dispose() {}
    }

    public sealed partial class CrewSession
    {
        // The contract, in wire order. A channel cannot exist without stating
        // its flow and its writer. Raise the version when its bytes change.
        // All of this feeds the protocol number that both ends must share.
        internal readonly struct Channel
        {
            internal readonly string Name;
            internal readonly Flow Flow;
            internal readonly Writer Writer;
            internal readonly int Version;
            internal readonly Func<CrewSession,Expedition,CrewReplica> Create;
            internal Channel(string name,Flow flow,Writer writer,int version,Func<CrewSession,Expedition,CrewReplica> create) =>
                (Name,Flow,Writer,Version,Create)=(name,flow,writer,version,create);
        }

        internal static readonly Channel[] Contract=
        {
            new("Terrain",Flow.Log,Writer.Host,2,(c,g)=>new CrewTerrain(c,g)),
            new("Plants",Flow.Log,Writer.Host,1,(c,g)=>new CrewPlants(c,g)),
            new("Mortality",Flow.Log,Writer.Host,1,(c,g)=>new CrewMortality(c,g)),
            new("Wildlife",Flow.Stream,Writer.Owner,1,(c,g)=>new CrewWildlife(c,g)),
            new("Marine",Flow.Stream,Writer.Owner,1,(c,g)=>new CrewMarine(c,g)),
            new("Tracks",Flow.Stream,Writer.Owner,2,(c,g)=>new CrewTracks(c,g)),
            new("Gear",Flow.State,Writer.Owner,2,(c,g)=>new CrewGear(c,g)),
            new("Systems",Flow.State,Writer.Owner,1,(c,g)=>new CrewSystems(c,g)),
            new("Damage",Flow.State,Writer.Owner,2,(c,g)=>new CrewDamage(c,g)),
            new("Trikes",Flow.State,Writer.Owner,3,(c,g)=>new CrewTrikes(c,g)),
            new("Contacts",Flow.Log,Writer.Host,1,(c,g)=>new CrewContacts(c,g)),
            new("Cells",Flow.State,Writer.Host,2,(c,g)=>new CrewCells(c,g)),
            new("Places",Flow.State,Writer.Owner,1,(c,g)=>new CrewPlaces(c,g)),
            new("Tread",Flow.Log,Writer.Host,2,(c,g)=>new CrewTread(c,g)),
            new("Homes",Flow.Log,Writer.Host,1,(c,g)=>new CrewHomes(c,g))
        };

        const int Header=7, MaxRecord=16384;
        // Twice the widest rule a stream has on the receiving side, so that the
        // herd is already known when a walker comes within 180 m of its owner.
        const float StreamReach=400;
        CrewReplica[] channels=Array.Empty<CrewReplica>();
        readonly List<int> arriving=new(CrewCoordinates.Capacity);
        internal CrewPilot Pilot(int peer) => Find(peer);
        internal KestrelModel Deck => display?.Deck ?? game.Model;
        internal CargoRamp Ramp(int peer) => display?.Ramp(peer);

        internal bool DeckPose(int peer,out Vector3 position,out Quaternion rotation)
        {
            position=default;
            rotation=Quaternion.identity;
            return display!=null && display.DeckPose(peer,out position,out rotation);
        }

        internal T Get<T>() where T:CrewReplica
        {
            foreach(var channel in channels) if(channel is T match) return match;
            return null;
        }

        void StartReplicas()
        {
            channels=Array.ConvertAll(Contract,row=>row.Create(this,game));
            for(byte i=0;i<channels.Length;i++) channels[i].Channel=i;
        }

        void EndReplicas()
        {
            foreach(var channel in channels) channel.Dispose();
            arriving.Clear();
            channels=Array.Empty<CrewReplica>();
        }

        void Departed(int peer)
        {
            arriving.Remove(peer);
            frames.Forget(peer);
            foreach(var channel in channels) channel.Left(peer);
        }

        // Send the roster first. Guests need it to interpret replayed actors.
        void PresentReplicas(float dt,bool publish)
        {
            if(!IsHost && Pilots.Length==1) return;
            if(IsHost && publish && arriving.Count!=0)
            {
                foreach(int peer in arriving)
                    foreach(var channel in channels) channel.Joined(peer);
                arriving.Clear();
            }
            foreach(var channel in channels) channel.Tick(dt,publish);
        }

        // Two people share animals because of where they stand. Their ships may
        // be kilometres away, or kilometres apart.
        internal bool Nearby(int first,int second,float radius)
        {
            var a=Find(first);
            var b=Find(second);
            if(a==null || b==null || !(radius>0)) return false;
            var x=Find(a.Aboard);
            var y=Find(b.Aboard);
            return x!=null && y!=null && !x.Frame.Orbit && !y.Frame.Orbit && !x.Frame.Lost && !y.Frame.Lost &&
                a.Frame.Stands(x.Frame,out var here) && b.Frame.Stands(y.Frame,out var there) && Place.Distance(here,there)<radius;
        }

        internal int Authority(int peer,float radius)
        {
            if(!Nearby(peer,peer,radius)) return -1;
            int owner=peer;
            foreach(var pilot in Pilots)
                if(pilot.Peer<owner && Nearby(peer,pilot.Peer,radius)) owner=pilot.Peer;
            return owner;
        }

        // Header: kind, channel, delivery (0 direct or 1 fan-out), source.
        internal void Publish(CrewReplica channel,int source,byte[] payload,int target)
        {
            if(!Active || source<0 || target==LocalPeer || target< -1 ||
                !IsHost && (source!=LocalPeer || target>0 || Pilots.Length==1)) return;
            if(payload==null || payload.Length is <1 or >MaxRecord)
                throw new ArgumentException($"Invalid {channel.GetType().Name} record length");
            if(IsHost && Pilots.Length==1) return;
            var packet=new byte[Header+payload.Length];
            packet[0]=(byte)Kind.Replica;
            packet[1]=channel.Channel;
            packet[2]=(byte)(!IsHost && target<0 ? 1 : 0);
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(3),source);
            payload.CopyTo(packet,Header);
            if(!IsHost) Deliver(0,packet);
            else if(target>0)
            {
                if(Find(target)!=null) Transmit(target,packet);
            }
            else Broadcast(packet,source);
        }

        void Broadcast(byte[] packet,int source)
        {
            // Animals, fish and boot prints are only ever used by someone who
            // stands close to whoever sent them. Facts still go to everybody.
            bool near=Contract[packet[1]].Flow==Flow.Stream;
            foreach(var p in Pilots)
                if(p.Peer!=0 && p.Peer!=source && !arriving.Contains(p.Peer) &&
                    (!near || Nearby(p.Peer,source,StreamReach))) Deliver(p.Peer,packet);
        }

        // A peer that has stopped reading would only find a queue of stale
        // samples when it came back. The next one replaces them.
        void Deliver(int peer,byte[] packet)
        {
            if(!members.TryGetValue(peer,out var member)) return;
            if(member.Frames.Stalled && Contract[packet[1]].Flow==Flow.Stream) { member.Meter.Withheld++; return; }
            Transmit(peer,packet);
        }

        bool ReceiveReplica(int peer,byte[] packet)
        {
            if(!Active || packet.Length<=Header || packet.Length>Header+MaxRecord ||
                packet[1]>=channels.Length || packet[2]>1) return false;
            var domain=channels[packet[1]];
            int source=BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(3));
            bool relay=packet[2]==1;
            // Only the host can attribute a message to another pilot.
            if(IsHost)
            {
                // Owners publish to everyone. Requests go to the host alone.
                if(peer<=0 || source!=peer || Find(peer)==null || relay!=(Contract[packet[1]].Writer==Writer.Owner) ||
                    arriving.Contains(peer)) return false;
            }
            else if(peer!=0 || relay || source<0 || Find(source)==null) return false;

            try
            {
                using var stream=new MemoryStream(packet,Header,packet.Length-Header,false);
                using var reader=new BinaryReader(stream,Utf8);
                var verdict=domain.Receive(source,reader);
                if(verdict==Verdict.Malformed || stream.Position!=stream.Length) return false;
                if(verdict==Verdict.Ignored) members[peer].Meter.Ignored++;
            }
            catch(Exception e) when(e is IOException or ArgumentException or OverflowException or FormatException)
            {
                return false;
            }
            if(relay)
            {
                packet[2]=0;
                Broadcast(packet,source);
            }
            return true;
        }
    }
}
