using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace Heliopause
{
    public enum CrewEventKind { Listening, Connected, Data, Disconnected, Error }

    public readonly struct CrewEvent
    {
        public readonly CrewEventKind Kind;
        public readonly int Peer;
        public readonly byte[] Payload;
        public readonly string Error;

        internal CrewEvent(CrewEventKind kind,int peer,byte[] payload=null,string error=null)
        {
            Kind=kind;
            Peer=peer;
            Payload=payload;
            Error=error;
        }
    }

    // One session per instance. Only the worker owns sockets. The caller
    // exchanges copies of bounded binary frames, never game objects.
    public sealed class CrewTransport : IDisposable
    {
        public const int MaxPayload=64*1024;
        const int MaxGuests=3, QueueFrames=128, QueueBytes=1024*1024;
        const int HandshakeMs=5000, HeartbeatMs=2000, TimeoutMs=12000, MaxStallMs=15000;
        const int Greeting=0x484C5001; // HLP, protocol version 1.
        readonly object gate=new();
        readonly Queue<CrewEvent> events=new();
        readonly Dictionary<int,Link> active=new();
        int queuedBytes;
        bool started;
        volatile bool disposed;
        volatile int localPeer=-1;
        public int LocalPeer => localPeer;

        // Count only intervals in which the consumer actually prevented
        // reads. Even repeated short stalls share one allowance until the
        // next complete frame, so a dead connection always expires.
        internal struct ReceiveClock
        {
            readonly long received;
            long checkedAt,stall;
            bool blocked;

            internal ReceiveClock(long now)
            {
                received=checkedAt=now;
                stall=0;
                blocked=false;
            }

            internal bool TimedOut(long now,bool ready,bool readable)
            {
                if(!ready) return now-received>HandshakeMs;
                if(blocked) stall=Math.Min(MaxStallMs,stall+now-checkedAt);
                checkedAt=now;
                blocked=!readable;
                return now-received>TimeoutMs+stall;
            }
        }

        sealed class Link
        {
            internal readonly Socket Socket;
            internal readonly int Peer;
            internal readonly Queue<byte[]> Outbox=new();
            internal int OutBytes,InBytes,InFrames;
            internal volatile string Closing;
            internal ReceiveClock Receive;
            internal long Sent;
            internal bool Connecting,Ready;
            internal readonly byte[] Header;
            internal byte[] Incoming,Outgoing;
            internal int Read,Written;
            internal Link(Socket socket,int peer,long now)
            {
                Socket=socket;
                Peer=peer;
                Receive=new(now);
                Sent=now;
                Connecting=peer==0;
                Header=new byte[4];
                Incoming=Connecting ? new byte[8] : Header;
                if(Connecting) Outgoing=Word(Greeting);
            }
        }

        public void Host(string address,int port) => Start(address,port,true);
        public void Join(string address,int port) => Start(address,port,false);

        // No wildcard binds or name resolution. An address filter is not
        // authentication. Host only on an interface shared with trusted crew.
        public static bool IsPrivate(IPAddress ip)
        {
            if(ip==null || ip.AddressFamily!=AddressFamily.InterNetwork) return false;
            var b=ip.GetAddressBytes();
            return b[0]==10 || b[0]==127 ||
                b[0]==192 && b[1]==168 ||
                b[0]==172 && b[1]>=16 && b[1]<=31 ||
                b[0]==100 && b[1]>=64 && b[1]<=127;
        }

        void Start(string address,int port,bool host)
        {
            lock(gate)
            {
                if(disposed) throw new ObjectDisposedException(nameof(CrewTransport));
                if(started) throw new InvalidOperationException("This crew session already started.");
                started=true;
                if(port<1 || port>65535 || !IPAddress.TryParse(address,out var ip) ||
                    !IsPrivate(ip) || ip.ToString()!=address)
                {
                    events.Enqueue(new(CrewEventKind.Error,0,error:"Enter a private IPv4 address and port 1 to 65535."));
                    return;
                }
                var endpoint=new IPEndPoint(ip,port);
                new Thread(()=>Run(endpoint,host)){IsBackground=true,Name="Heliopause crew"}.Start();
            }
        }

        public void Send(int peer,byte[] payload)
        {
            if(payload==null || payload.Length==0 || payload.Length>MaxPayload)
                throw new ArgumentException("Crew payload must contain 1 to 65536 bytes.",nameof(payload));
            lock(gate)
            {
                if(!active.TryGetValue(peer,out var link) || link.Closing!=null) return;
                if(!HasRoom(link.Outbox.Count,link.OutBytes,reserve:payload.Length+4))
                {
                    link.Closing="Crew send queue full.";
                    return;
                }
                var frame=new byte[4+payload.Length];
                BinaryPrimitives.WriteInt32BigEndian(frame,payload.Length);
                Buffer.BlockCopy(payload,0,frame,4,payload.Length);
                link.Outbox.Enqueue(frame);
                link.OutBytes+=frame.Length;
                Monitor.Pulse(gate);
            }
        }

        public bool TryRead(out CrewEvent evt)
        {
            lock(gate)
            {
                if(events.Count==0) { evt=default; return false; }
                evt=events.Dequeue();
                if(evt.Kind==CrewEventKind.Data)
                {
                    queuedBytes-=evt.Payload.Length;
                    if(active.TryGetValue(evt.Peer,out var link))
                    {
                        link.InFrames--;
                        link.InBytes-=evt.Payload.Length;
                    }
                }
                return true;
            }
        }

        public void Disconnect(int peer)
        {
            lock(gate)
            {
                if(active.TryGetValue(peer,out var link)) link.Closing="Disconnected.";
                Monitor.Pulse(gate);
            }
        }

        public void Dispose()
        {
            lock(gate)
            {
                disposed=true;
                localPeer=-1;
                active.Clear();
                events.Clear();
                queuedBytes=0;
                Monitor.Pulse(gate);
            }
        }

        static byte[] Word(int n)
        {
            var word=new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(word,n);
            return word;
        }

        static bool Pending(SocketException ex) => ex.SocketErrorCode is
            SocketError.WouldBlock or SocketError.InProgress or SocketError.AlreadyInProgress;

        void Run(IPEndPoint endpoint,bool host)
        {
            var clock=Stopwatch.StartNew();
            var links=new List<Link>(MaxGuests);
            int next=1;
            try
            {
                if(disposed) return;
                using var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                socket.Blocking=false;
                if(host)
                {
                    socket.Bind(endpoint);
                    socket.Listen(MaxGuests);
                    lock(gate)
                    {
                        if(disposed) return;
                        localPeer=0;
                        events.Enqueue(new(CrewEventKind.Listening,0));
                    }
                }
                else
                {
                    socket.NoDelay=true;
                    links.Add(new(socket,0,clock.ElapsedMilliseconds));
                    try { socket.Connect(endpoint); }
                    catch(SocketException ex) when(Pending(ex)) { }
                }

                while(!disposed)
                {
                    long now=clock.ElapsedMilliseconds;
                    if(host && CanRead() && socket.Poll(0,SelectMode.SelectRead))
                    {
                        // A pending guest can close between Poll and Accept.
                        Socket guest=null;
                        try
                        {
                            guest=socket.Accept();
                            if(links.Count<MaxGuests && next<int.MaxValue &&
                                IsPrivate((guest.RemoteEndPoint as IPEndPoint)?.Address))
                            {
                                guest.Blocking=false;
                                guest.NoDelay=true;
                                links.Add(new(guest,next++,now));
                                guest=null;
                            }
                        }
                        catch(SocketException ex) when(guest!=null || Pending(ex) ||
                            ex.SocketErrorCode is SocketError.ConnectionAborted or SocketError.ConnectionReset) { }
                        finally { guest?.Dispose(); }
                    }
                    for(int i=links.Count-1;i>=0;i--)
                    {
                        var link=links[i];
                        try { Pump(link,now); }
                        catch(SocketException ex) when(Pending(ex)) { }
                        catch(Exception ex) when(ex is IOException or SocketException) { link.Closing=ex.Message; }
                        if(link.Closing==null) continue;
                        links.RemoveAt(i);
                        link.Socket.Dispose();
                        lock(gate)
                        {
                            active.Remove(link.Peer);
                            if(disposed) return;
                            if(link.Ready)
                                events.Enqueue(new(CrewEventKind.Disconnected,link.Peer,error:link.Closing));
                            else if(!host) events.Enqueue(new(CrewEventKind.Error,0,error:link.Closing));
                        }
                        if(!host) return;
                    }
                    // Outbound updates wake immediately. Idle sockets are
                    // checked every 5 ms without blocking the game loop.
                    lock(gate) if(!disposed) Monitor.Wait(gate,5);
                }
            }
            catch(Exception ex)
            {
                lock(gate)
                    if(!disposed) events.Enqueue(new(CrewEventKind.Error,0,error:ex.Message));
            }
            finally
            {
                foreach(var link in links) link.Socket.Dispose();
                lock(gate) { active.Clear(); localPeer=-1; }
            }
        }

        // Backpressure belongs to each sender. One busy guest must not
        // prevent another from joining while the game is loading a scene.
        // The global limit includes frames from recently disconnected peers.
        internal static bool HasRoom(int frames,int bytes,int peers=1,int reserve=MaxPayload) =>
            frames<QueueFrames*peers && bytes<=QueueBytes*peers-reserve;

        bool CanRead(Link link=null)
        {
            lock(gate) return !disposed && HasRoom(events.Count,queuedBytes,MaxGuests) &&
                (link==null || HasRoom(link.InFrames,link.InBytes));
        }

        void Pump(Link link,long now)
        {
            if(link.Closing!=null) return;
            var s=link.Socket;
            bool room=CanRead(link);
            if(link.Receive.TimedOut(now,link.Ready,room))
                throw new IOException("Crew connection timed out.");
            if(link.Connecting)
            {
                if(!s.Poll(0,SelectMode.SelectWrite) && !s.Poll(0,SelectMode.SelectError)) return;
                int code=(int)s.GetSocketOption(SocketOptionLevel.Socket,SocketOptionName.Error);
                if(code!=0) throw new SocketException(code);
                link.Connecting=false;
            }
            // Cap work per pass so a stream of tiny packets cannot starve
            // another peer. Only complete frames count as proof of life.
            for(int i=0;i<32 && room && s.Poll(0,SelectMode.SelectRead);i++,room=CanRead(link))
            {
                var frame=link.Incoming;
                int count=s.Receive(frame,link.Read,frame.Length-link.Read,SocketFlags.None);
                if(count==0) throw new IOException(link.Ready?"Crew left.":"Host declined the connection.");
                link.Read+=count;
                if(link.Read<frame.Length) continue;
                link.Read=0;
                link.Incoming=link.Header;
                if(!link.Ready) Welcome(link,frame);
                else if(frame==link.Header)
                {
                    int size=BinaryPrimitives.ReadInt32BigEndian(frame);
                    if(size<0 || size>MaxPayload) throw new IOException("Invalid crew frame length.");
                    if(size>0) { link.Incoming=new byte[size]; continue; }
                }
                else
                {
                    lock(gate)
                    {
                        if(disposed) return;
                        events.Enqueue(new(CrewEventKind.Data,link.Peer,frame));
                        queuedBytes+=frame.Length;
                        link.InFrames++;
                        link.InBytes+=frame.Length;
                    }
                }
                link.Receive=new(now);
            }
            for(int i=0;i<16 && !disposed && link.Closing==null;i++)
            {
                if(link.Outgoing==null)
                {
                    if(!link.Ready) return;
                    lock(gate)
                    {
                        if(link.Outbox.Count!=0)
                        {
                            link.Outgoing=link.Outbox.Dequeue();
                            link.OutBytes-=link.Outgoing.Length;
                        }
                    }
                    if(link.Outgoing==null && now-link.Sent>=HeartbeatMs) link.Outgoing=Word(0);
                    if(link.Outgoing==null) return;
                }
                var frame=link.Outgoing;
                int n=s.Send(frame,link.Written,frame.Length-link.Written,SocketFlags.None);
                if(n==0) throw new IOException("Crew connection closed.");
                link.Written+=n;
                if(link.Written<frame.Length) return;
                link.Outgoing=null;
                link.Written=0;
                link.Sent=now;
            }
        }

        // Guests send HLP + version first. Only the host assigns IDs. A new
        // socket never inherits a previous guest's ID or queued game commands.
        void Welcome(Link link,byte[] greeting)
        {
            if(BinaryPrimitives.ReadInt32BigEndian(greeting)!=Greeting)
                throw new IOException("Incompatible crew protocol.");
            lock(gate)
            {
                if(disposed) return;
                if(link.Peer==0)
                {
                    int assigned=BinaryPrimitives.ReadInt32BigEndian(greeting.AsSpan(4));
                    if(assigned<=0) throw new IOException("Invalid crew identifier.");
                    localPeer=assigned;
                }
                else
                {
                    link.Outgoing=new byte[8];
                    BinaryPrimitives.WriteInt32BigEndian(link.Outgoing,Greeting);
                    BinaryPrimitives.WriteInt32BigEndian(link.Outgoing.AsSpan(4),link.Peer);
                }
                link.Ready=true;
                active.Add(link.Peer,link);
                events.Enqueue(new(CrewEventKind.Connected,link.Peer));
            }
        }
    }
}
