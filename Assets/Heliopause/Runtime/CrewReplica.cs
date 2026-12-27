using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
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
        internal abstract bool Receive(int source,BinaryReader reader);
        internal virtual void Joined(int peer) {}
        internal virtual void Left(int peer) {}
        public virtual void Dispose() {}
    }

    public sealed partial class CrewSession
    {
        // Prefix outside the JSON alphabet. Version admission pins the channel
        // order on both ends before any binary messages are accepted.
        const byte ReplicaTag=0xa9;
        const int Header=7, MaxRecord=16384;
        CrewReplica[] channels=Array.Empty<CrewReplica>();
        readonly List<int> arriving=new(CrewCoordinates.Capacity);
        internal CrewPilot Pilot(int peer) => Find(peer);
        internal KestrelModel Deck => display?.Deck ?? game.Model;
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
            channels=new CrewReplica[]
            {
                new CrewTerrain(this,game),new CrewPlants(this,game),new CrewMortality(this,game),
                new CrewWildlife(this,game),new CrewMarine(this,game),new CrewTracks(this,game),
                new CrewGear(this,game),new CrewSystems(this,game),new CrewDamage(this,game),
                new CrewTrikes(this,game),new CrewContacts(this,game),new CrewCells(this,game)
            };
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

        internal bool Nearby(int first,int second,float radius)
        {
            var a=Find(first);
            var b=Find(second);
            if(a==null || b==null || !(radius>0)) return false;
            var x=Find(a.Aboard);
            var y=Find(b.Aboard);
            if(x==null || y==null || x.Frame.Orbit || y.Frame.Orbit || x.Frame.Lost || y.Frame.Lost ||
                !CrewCoordinates.Relative(x.Frame,y.Frame,out var delta,out var basis)) return false;
            if(a.Frame.Outside) delta-=a.Frame.Feet;
            if(b.Frame.Outside) delta+=basis*b.Frame.Feet;
            return delta.sqrMagnitude<radius*radius;
        }

        internal int Authority(int peer,float radius)
        {
            if(!Nearby(peer,peer,radius)) return -1;
            int owner=peer;
            foreach(var pilot in Pilots)
                if(pilot.Peer<owner && Nearby(peer,pilot.Peer,radius)) owner=pilot.Peer;
            return owner;
        }

        // Header: tag, domain, delivery (0 direct or 1 fan-out), source.
        internal void Publish(CrewReplica channel,int source,byte[] payload,int target)
        {
            if(!Active || source<0 || target==LocalPeer || target< -1 ||
                !IsHost && (source!=LocalPeer || target>0 || Pilots.Length==1)) return;
            if(payload==null || payload.Length is <1 or >MaxRecord)
                throw new ArgumentException($"Invalid {channel.GetType().Name} record length");
            if(IsHost && Pilots.Length==1) return;
            var packet=new byte[Header+payload.Length];
            packet[0]=ReplicaTag;
            packet[1]=channel.Channel;
            packet[2]=(byte)(!IsHost && target<0 ? 1 : 0);
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(3),source);
            payload.CopyTo(packet,Header);
            if(!IsHost) link.Send(0,packet);
            else if(target>0)
            {
                if(Find(target)!=null) link.Send(target,packet);
            }
            else Broadcast(packet,source);
        }

        void Broadcast(byte[] packet,int source)
        {
            foreach(var p in Pilots)
                if(p.Peer!=0 && p.Peer!=source && !arriving.Contains(p.Peer)) link.Send(p.Peer,packet);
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
                bool ordered=domain is CrewTerrain or CrewPlants or CrewMortality or CrewCells;
                if(peer<=0 || source!=peer || Find(peer)==null || relay==ordered ||
                    domain is CrewContacts || arriving.Contains(peer)) return false;
            }
            else if(peer!=0 || relay || source<0 || Find(source)==null) return false;

            try
            {
                using var stream=new MemoryStream(packet,Header,packet.Length-Header,false);
                using var reader=new BinaryReader(stream,Utf8);
                if(!domain.Receive(source,reader) || stream.Position!=stream.Length) return false;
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
