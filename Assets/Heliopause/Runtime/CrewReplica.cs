using static Heliopause.CrewHost;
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
    // With a reach, the host keeps the newest record of each pilot and hands it
    // to whoever comes that near. Without one, everybody gets every record.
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
        protected void Send(byte[] payload,int target=-1)
        {
            int source=CrewSession.Contract[Channel].Writer==Writer.Host ? crew.Endpoint : crew.LocalPeer;
            crew.Publish(this,source,payload,target);
        }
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
        // Kept facts reach a late arrival by themselves. This is for channels
        // that send differences, and for what only the newcomer must know.
        internal virtual void Joined(int peer) {}
        // Which record this one replaces, if a pilot has several in a channel
        // with a reach. ~n amends record n and never precedes it.
        internal virtual int Slot(ReadOnlySpan<byte> payload) => 0;
        // Something that stands far from its owner. No reach holds for it.
        internal virtual bool Apart(ReadOnlySpan<byte> payload) => false;
        // Host. Whether a listener within reach would use this pilot's stream.
        internal virtual bool Wanted(int listener,int source) => true;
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
            // Metres to the pilot or their ship. A stream always has one. Give
            // one to a state only if every record says all there is to say.
            internal readonly float Reach;
            internal readonly bool NeedsScene;
            internal bool Kept => Flow==Flow.State && Reach>0;
            internal Channel(string name,Flow flow,Writer writer,int version,Func<CrewSession,Expedition,CrewReplica> create,float reach=0,bool needsScene=false) =>
                (Name,Flow,Writer,Version,Create,Reach,NeedsScene)=(name,flow,writer,version,create,flow==Flow.Stream && reach==0 ? StreamReach : reach,needsScene);
        }

        internal static readonly Channel[] Contract=
        {
            new("Terrain",Flow.Log,Writer.Host,12,(c,g)=>new CrewTerrain(c,g)),
            new("Plants",Flow.Log,Writer.Host,9,(c,g)=>new CrewPlants(c,g)),
            new("Mortality",Flow.Log,Writer.Host,5,(c,g)=>new CrewMortality(c,g)),
            new("Wildlife",Flow.Stream,Writer.Owner,16,(c,g)=>new CrewWildlife(c,g)),
            new("Marine",Flow.Stream,Writer.Owner,2,(c,g)=>new CrewMarine(c,g)),
            new("Tracks",Flow.Stream,Writer.Owner,3,(c,g)=>new CrewTracks(c,g),100),
            new("Gear",Flow.State,Writer.Owner,23,(c,g)=>new CrewGear(c,g),250),
            new("Systems",Flow.State,Writer.Owner,4,(c,g)=>new CrewSystems(c,g),2200),
            new("Damage",Flow.State,Writer.Owner,5,(c,g)=>new CrewDamage(c,g),2200),
            new("Trikes",Flow.State,Writer.Owner,7,(c,g)=>new CrewTrikes(c,g),2200),
            new("Contacts",Flow.Log,Writer.Host,3,(c,g)=>new CrewContacts(c,g)),
            new("Cells",Flow.State,Writer.Host,3,(c,g)=>new CrewCells(c,g)),
            new("Places",Flow.State,Writer.Owner,1,(c,g)=>new CrewPlaces(c,g),float.PositiveInfinity),
            new("Tread",Flow.Log,Writer.Host,2,(c,g)=>new CrewTread(c,g)),
            new("Homes",Flow.Log,Writer.Host,27,(c,g)=>new CrewHomes(c,g)),
            new("Chat",Flow.Log,Writer.Host,2,(c,g)=>new CrewChat(c,g)),
            new("Crane",Flow.State,Writer.Owner,4,(c,g)=>new CrewCrane(c,g),250),
            new("Foam",Flow.Log,Writer.Owner,3,(c,g)=>new CrewFoam(c,g)),
            new("Makers",Flow.State,Writer.Owner,5,(c,g)=>new CrewMakers(c,g),250),
            new("Closets",Flow.Log,Writer.Owner,2,(c,g)=>new CrewClosets(c,g)),
            new("Wells",Flow.Log,Writer.Host,9,(c,g)=>new CrewWells(c,g)),
            new("Touch",Flow.Stream,Writer.Owner,1,(c,g)=>new CrewTouch(c,g),60),
            new("Dung",Flow.Log,Writer.Host,3,(c,g)=>new CrewDung(c,g)),
            new("Hose",Flow.Stream,Writer.Owner,4,(c,g)=>new CrewHose(c,g),80),
            new("Parked",Flow.State,Writer.Host,2,(c,g)=>new CrewParked(c,g)),
            new("Trays",Flow.Log,Writer.Host,9,(c,g)=>new CrewTrays(c,g)),
            new("Sleep",Flow.Log,Writer.Host,9,(c,g)=>new CrewSleep(c,g)),
            new("Foldray",Flow.Log,Writer.Host,4,(c,g)=>new CrewFoldray(c,g)),
            new("Satellites",Flow.Log,Writer.Host,7,(c,g)=>new CrewSatellites(c,g),needsScene:true),
            new("Attributes",Flow.Log,Writer.Host,2,(c,g)=>new CrewAttributes(c,g)),
            new("PrinterOrders",Flow.Log,Writer.Owner,2,(c,g)=>new CrewPrinterOrders(c,g)),
            new("Piles",Flow.Log,Writer.Host,1,(c,g)=>new CrewPiles(c,g)),
            new("Rocks",Flow.Log,Writer.Host,1,(c,g)=>new CrewRocks(c,g))
        };

        const int Header=7;
        internal const int HomeBytes=CrewTransport.MaxPayload-Header;
        static int MaxRecord(CrewReplica domain) => domain is CrewHomes or CrewParked?HomeBytes:16384;
        // Twice the widest rule a stream has on the receiving side, so that the
        // herd is already known when a walker comes within 180 m of its owner.
        const float StreamReach=400;
        CrewReplica[] channels=Array.Empty<CrewReplica>();
        readonly List<int> arriving=new();
        CrewFacts facts;
        // Guest. Craters, trees and tracks from while the line was broken. The
        // host hears of them after the first pose, which shows who was there.
        readonly Queue<byte[]> held=new();
        const int MostHeld=64;
        // Whose history is being gathered. It trickles in behind live news.
        int catching=-1;
        internal CrewPilot Pilot(int peer) => Find(peer);
        internal KestrelModel Deck => display?.Deck ?? game.Model;
        internal SternGate Ramp(int peer) => display?.Ramp(peer);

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
            channels=Array.ConvertAll(Contract,row=>game==null && row.NeedsScene ? null : row.Create(this,game));
            for(byte i=0;i<channels.Length;i++) if(channels[i]!=null) channels[i].Channel=i;
            facts=new CrewFacts(Array.ConvertAll(Contract,row=>row.Kept?row.Reach:0));
        }

        void EndReplicas()
        {
            foreach(var channel in channels) channel?.Dispose();
            arriving.Clear();
            held.Clear();
            channels=Array.Empty<CrewReplica>();
        }

        void Departed(int peer)
        {
            arriving.Remove(peer);
            if(!IsHost) core.frames.Forget(peer);
            facts.Forget(peer);
            foreach(var channel in channels) channel?.Left(peer);
        }

        // Send the roster first. Guests need it to interpret replayed actors.
        void PresentReplicas(float dt,bool publish,bool sendFacts=false)
        {
            if(!IsHost && !heard) return;
            if(IsHost && publish && arriving.Count!=0)
            {
                foreach(int peer in arriving)
                {
                    catching=peer;
                    foreach(var channel in channels) channel?.Joined(peer);
                }
                catching=-1;
                arriving.Clear();
            }
            if(publish && !Returning) while(held.TryDequeue(out var packet)) Deliver(0,packet);
            // Owner ticks sample local equipment and drive presentation.
            foreach(var channel in channels)
                if(channel!=null && (Me!=null || Contract[channel.Channel].Writer==Writer.Host))
                    channel.Tick(dt,publish);
            if(IsHost) Get<CrewPiles>()?.Survey();
            if(!sendFacts) return;
            core.PublishFacts(facts,BinarySystem.Time);
            if(!publish) return;
            // Both hosts have a send budget here, including the pilotless
            // host which never ticks local equipment.
            Get<CrewFoam>()?.CatchUp();
        }

        internal Member Listener(int peer) => core.members.GetValueOrDefault(peer);
        internal bool CanReplay(Member member,byte channel)
        {
            // Transmit only charges replay bytes once the roster queue is empty.
            return member.Roster.Pending.Count==0 && member.Budget.Room>0 &&
                !member.Waits.ContainsKey(channel) &&
                link.Waiting(member.Socket)<16384;
        }

        // Two people share animals because of where they stand. Their ships may
        // be kilometres away, or kilometres apart.
        internal bool Nearby(int first,int second,float radius)
        {
            return radius>0 && core.interest.Down(first) && core.interest.Down(second) && core.interest.Apart(first,second)<radius;
        }

        internal bool AnimalAudience => core.interest.AnimalAudience(LocalPeer);

        internal int Authority(int peer,float radius)
        {
            return radius>0 ? core.interest.Lowest(peer,radius) : -1;
        }

        internal bool HistoryReady(int peer,byte channel) =>
            core.members.TryGetValue(peer,out var member) && !member.Waits.ContainsKey(channel);

        // Header: kind, channel, delivery (0 direct or 1 fan-out), source.
        internal void Publish(CrewReplica channel,int source,byte[] payload,int target,bool history=false)
        {
            if(!Active || source<0 || target==Endpoint || target< -1 ||
                !IsHost && (source!=LocalPeer || target>0 || !heard)) return;
            // Alone, only what a later arrival has to know is worth writing down.
            if(IsHost && Pilots.Length==(Me==null?0:1) && !Contract[channel.Channel].Kept) return;
            var packet=PackReplica(channel,source,payload,!IsHost && target<0);
            if(!IsHost)
            {
                if(target<0 && Contract[channel.Channel].Kept) facts.Keep(channel.Channel,channel.Slot(payload),source,packet,channel.Apart(payload));
                Deliver(0,packet);
            }
            else if(target>0) QueueGuest(target,packet,history);
            else Broadcast(packet,source);
        }

        // Direct packets contain no listener identity. Once packed, the same
        // array can wait behind several guests' histories at different speeds.
        internal static byte[] PackReplica(CrewReplica channel,int source,byte[] payload,bool relay=false)
        {
            if(payload==null || payload.Length<1 || payload.Length>MaxRecord(channel))
                throw new ArgumentException($"Invalid {channel.GetType().Name} record length");
            var packet=new byte[Header+payload.Length];
            packet[0]=(byte)Kind.Replica;
            packet[1]=channel.Channel;
            packet[2]=(byte)(relay ? 1 : 0);
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(3),source);
            payload.CopyTo(packet,Header);
            return packet;
        }

        internal void QueueGuest(int target,byte[] packet,bool history)
        {
            // Someone who has not had the roster yet gets the whole history
            // right after it, and this is part of that by then.
            if(arriving.Contains(target) && catching!=target) return;
            if(Find(target)!=null && core.members.TryGetValue(target,out var member)) Queue(member,packet,history || catching==target);
        }

        void Broadcast(byte[] packet,int source)
        {
            var row=Contract[packet[1]];
            if(row.Kept)
            {
                var payload=packet.AsSpan(Header);
                facts.Keep(packet[1],channels[packet[1]].Slot(payload),source,packet,channels[packet[1]].Apart(payload));
                return;
            }
            // Both streams follow the same direct owner. Membership and
            // delivery limits can change between packets in one survey.
            if(channels[packet[1]] is CrewWildlife or CrewMarine)
            {
                int node=core.interest.AnimalFollowers(source);
                while(node!=0)
                {
                    int peer=core.interest.TakeFollower(ref node);
                    if(core.members.TryGetValue(peer,out var member) && core.Joined(member) && !arriving.Contains(peer) &&
                        core.interest.Apart(peer,source)<row.Reach && channels[packet[1]].Wanted(peer,source)) Deliver(peer,packet);
                }
                return;
            }
            // Boot prints stay nearby. Logs go to everybody.
            bool near=row.Flow==Flow.Stream;
            foreach(var entry in core.members)
                if(entry.Key!=source && core.Joined(entry.Value) && !arriving.Contains(entry.Key) &&
                    (!near || core.interest.Apart(entry.Key,source)<row.Reach && channels[packet[1]].Wanted(entry.Key,source))) Deliver(entry.Key,packet);
        }

        // History goes last, one piece at a time. Whatever a channel says in
        // the meantime queues behind it, so its order never changes.
        void Queue(Member member,byte[] packet,bool history)
        {
            member.Waits.TryGetValue(packet[1],out int waits);
            if(waits==0 && !(history && Contract[packet[1]].Flow==Flow.Log)) { Transmit(member,packet); return; }
            member.Behind.Enqueue(packet);
            member.Waits[packet[1]]=waits+1;
        }

        // A peer that has stopped reading would only find a queue of stale
        // samples when it came back. The next one replaces them.
        void Deliver(int peer,byte[] packet)
        {
            if(Returning)
            {
                if(Contract[packet[1]].Flow==Flow.Log && held.Count<MostHeld) held.Enqueue(packet);
                return;
            }
            if(!core.members.TryGetValue(peer,out var member)) return;
            if(Contract[packet[1]].Flow==Flow.Stream && (member.Roster.Pending.Count!=0 || member.Frames.Stalled || member.Budget.Room<=0)) { member.Meter.Withheld++; return; }
            Queue(member,packet,false);
        }

        bool ReceiveReplica(int peer,byte[] packet)
        {
            if(!Active || packet.Length<=Header ||
                packet[1]>=channels.Length || packet[2]>1) return false;
            var domain=channels[packet[1]];
            if(domain!=null && packet.Length>Header+MaxRecord(domain)) return false;
            int source=BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(3));
            bool relay=packet[2]==1;
            // Only the host can attribute a message to another pilot.
            if(IsHost)
            {
                // Owners publish to everyone. Requests go to the host alone.
                if(peer<=0 || source!=peer || Find(peer)==null || relay!=(Contract[packet[1]].Writer==Writer.Owner) ||
                    arriving.Contains(peer)) return false;
            }
            else
            {
                if(peer!=0 || relay || source<0) return false;
                // Endpoint 0 can write host records without owning a ship.
                bool fromHost=source==0 && (Contract[packet[1]].Writer==Writer.Host || domain is CrewGear);
                if(!fromHost && Find(source)==null) return false;
            }

            // A scene-only host action has no judge in the local server.
            // Never relay it or let it change shared state.
            if(domain==null) { core.members[peer].Meter.Ignored++; return true; }
            try
            {
                using var stream=new MemoryStream(packet,Header,packet.Length-Header,false);
                using var reader=new BinaryReader(stream,Utf8);
                var verdict=domain.Receive(source,reader);
                if(verdict==Verdict.Malformed || stream.Position!=stream.Length) return false;
                if(verdict==Verdict.Ignored)
                {
                    core.members[peer].Meter.Ignored++;
                    // A kept fact is what a later arrival will be told. The
                    // host does not keep what it would not believe itself.
                    if(IsHost && Contract[packet[1]].Kept) return true;
                }
            }
            catch(Exception e) when(e is IOException or ArgumentException or OverflowException or FormatException)
            {
                return false;
            }
            // Printer and hold traffic has one recipient, routed by the channel.
            if(relay && domain is not CrewPrinterOrders)
            {
                packet[2]=0;
                Broadcast(packet,source);
            }
            return true;
        }
    }
}
