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
        // The socket's private number. It never names a pilot: a returning
        // pilot keeps their number and arrives on another link.
        public readonly int Link;
        public readonly byte[] Payload;
        public readonly string Error;
        // Stamped by the worker, so a slow frame is not mistaken for latency.
        public readonly double At;
        // The final totals of a link that has just closed.
        public readonly CrewTraffic Traffic;

        internal CrewEvent(CrewEventKind kind,int link,byte[] payload=null,string error=null,CrewTraffic traffic=default)
        {
            Traffic=traffic;
            Kind=kind;
            Link=link;
            Payload=payload;
            Error=error;
            At=CrewTransport.Now;
        }
    }

    // Totals since the link opened, including length prefixes and heartbeats.
    // Backlog is the most bytes that ever waited behind the socket.
    public struct CrewTraffic
    {
        public long BytesIn,BytesOut;
        public int FramesIn,FramesOut,Backlog;
    }

    // One session per instance. Only the worker owns sockets. The caller
    // exchanges copies of bounded binary frames, never game objects.
    public sealed partial class CrewTransport : IDisposable
    {
        public const int MaxPayload=64*1024;
        // Strangers wait in a pool of their own. A silent socket can only
        // displace another stranger, never one of the crew. The pool has to hold
        // everybody who joins in the same second, or friends displace friends.
        internal const int MaxStrangers=320;
        const int StrangerFrames=8, QueueFrames=128, QueueBytes=1024*1024;
        // What the system may hold for one peer. More would only hide from the
        // budget that a line is full. It still carries 160 KB/s across 200 ms.
        const int SocketBytes=32*1024, SpareBytes=64*1024;
        // A pilot can come back in a moment, so do not wait long for a dead line.
        const int HandshakeMs=5000, HeartbeatMs=1000, TimeoutMs=6000, MaxStallMs=15000, FarewellMs=1000;
        const int Greeting=0x484C5002; // HLP, framing version 2.
        internal static double Now => Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
        internal const string Declined="The other game uses different crew networking.";
        readonly object gate=new();
        readonly byte[] scrap=new byte[4096];
        readonly Queue<CrewEvent> events=new();
        readonly Dictionary<int,Link> active=new();
        int queuedBytes;
        bool started;
        volatile bool disposed,retiring;
        Thread worker;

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
            internal readonly int Id;
            // Messages are laid end to end as they are queued, so everything
            // that waits leaves in one call. OutBytes counts all of it, also
            // the part of Outgoing that the socket has not taken yet.
            internal byte[] Outbox=new byte[1024],Outgoing=new byte[1024];
            internal int OutBytes,Queued,QueuedFrames,Length,LeavingFrames,InBytes,InFrames;
            internal volatile string Closing;
            internal ReceiveClock Receive;
            internal long Sent,Farewell;
            internal bool Connecting,Ready,Crew,Finished;
            internal CrewTraffic Traffic;
            internal readonly byte[] Header;
            internal byte[] Incoming;
            internal int Read,Written;
            internal Link(Socket socket,int id,long now)
            {
                Socket=socket;
                Id=id;
                Receive=new(now);
                Sent=now;
                Connecting=Crew=id==0;
                Header=new byte[4];
                Incoming=Header;
                if(Connecting) { Word(Greeting); OutBytes=4; }
            }

            // One word from the transport itself, only while nothing else leaves.
            internal void Word(int n)
            {
                BinaryPrimitives.WriteInt32BigEndian(Outgoing,n);
                Length=4;
                Written=0;
                LeavingFrames=1;
            }
        }

        internal const string InvalidBind="Address not on this computer.";
        internal bool OpeningHost { get; private set; }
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
                OpeningHost=host;
                if(port<1 || port>65535 || !IPAddress.TryParse(address,out var ip) ||
                    !IsPrivate(ip) || ip.ToString()!=address)
                {
                    events.Enqueue(new(CrewEventKind.Error,0,error:"Enter a private IPv4 address and port 1 to 65535."));
                    return;
                }
                var endpoint=new IPEndPoint(ip,port);
                worker=new Thread(()=>Run(endpoint,host)){IsBackground=true,Name="Heliopause crew"};
                worker.Start();
            }
        }

        public void Send(int id,ReadOnlySpan<byte> payload)
        {
            if(payload.Length==0 || payload.Length>MaxPayload)
                throw new ArgumentException("Crew payload must contain 1 to 65536 bytes.",nameof(payload));
            lock(gate)
            {
                if(!active.TryGetValue(id,out var link) || link.Closing!=null || link.Farewell!=0) return;
                int size=payload.Length+4;
                // Many small messages are no reason to hang up. Only bytes are.
                if(link.OutBytes+size>QueueBytes)
                {
                    link.Closing="Crew send queue full.";
                    return;
                }
                if(link.Queued+size>link.Outbox.Length) Array.Resize(ref link.Outbox,Math.Max(link.Queued+size,2*link.Outbox.Length));
                BinaryPrimitives.WriteInt32BigEndian(link.Outbox.AsSpan(link.Queued),payload.Length);
                payload.CopyTo(link.Outbox.AsSpan(link.Queued+4));
                link.Queued+=size;
                link.QueuedFrames++;
                link.OutBytes+=size;
                link.Traffic.Backlog=Math.Max(link.Traffic.Backlog,link.OutBytes);
            }
        }

        // Call once after a round of sends. The worker looks every 5 ms anyway.
        public void Push() { lock(gate) Monitor.Pulse(gate); }

        // Bytes the socket has not taken yet. Growth means a slower line.
        public int Waiting(int id)
        {
            lock(gate) return active.TryGetValue(id,out var link)?link.OutBytes:0;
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
                    if(active.TryGetValue(evt.Link,out var link))
                    {
                        link.InFrames--;
                        link.InBytes-=evt.Payload.Length;
                    }
                }
                return true;
            }
        }

        public void Disconnect(int id,string reason="Disconnected.")
        {
            lock(gate)
            {
                if(active.TryGetValue(id,out var link)) link.Closing??=reason;
                Monitor.Pulse(gate);
            }
        }

        // Deliver what is queued, then hang up. The peer reads the reason
        // first and normally closes. Never wait more than a second for it.
        public void Dismiss(int id)
        {
            lock(gate)
            {
                if(active.TryGetValue(id,out var link) && link.Farewell==0)
                    link.Farewell=clock.ElapsedMilliseconds+FarewellMs;
                Monitor.Pulse(gate);
            }
        }

        // Deliver what is queued to everybody and close, off the caller's back.
        // A process that is about to end waits a moment for the last bytes.
        public void Retire()
        {
            lock(gate)
            {
                foreach(var link in active.Values) if(link.Farewell==0) link.Farewell=clock.ElapsedMilliseconds+FarewellMs;
                retiring=true;
                Monitor.Pulse(gate);
            }
            worker?.Join(60);
        }

        // The session has read this socket's credentials and given it a place.
        public void Admit(int id)
        {
            lock(gate) if(active.TryGetValue(id,out var link)) link.Crew=true;
        }

        public CrewTraffic Traffic(int id)
        {
            lock(gate) return active.TryGetValue(id,out var link)?link.Traffic:default;
        }

        public void Dispose()
        {
            lock(gate)
            {
                disposed=true;
                active.Clear();
                events.Clear();
                queuedBytes=0;
                Monitor.Pulse(gate);
            }
        }

        static bool Pending(SocketException ex) => ex.SocketErrorCode is
            SocketError.WouldBlock or SocketError.InProgress or SocketError.AlreadyInProgress;

        readonly Stopwatch clock=Stopwatch.StartNew();
        void Run(IPEndPoint endpoint,bool host)
        {
            var links=new List<Link>();
            bool hosting=false;
            int next=1;
            try
            {
                if(disposed) return;
                using var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                socket.Blocking=false;
                if(host)
                {
                    socket.Bind(endpoint);
                    socket.Listen(MaxStrangers);
                    lock(gate)
                    {
                        if(disposed) return;
                        events.Enqueue(new(CrewEventKind.Listening,0));
                    }
                }
                else
                {
                    socket.NoDelay=true;
                    socket.SendBufferSize=SocketBytes;
                    links.Add(new(socket,0,clock.ElapsedMilliseconds));
                    try { socket.Connect(endpoint); }
                    catch(SocketException ex) when(Pending(ex)) { }
                }

                while(!disposed)
                {
                    long now=clock.ElapsedMilliseconds;
                    // The address is free again at once for another session.
                    if(retiring && host) { socket.Close(); host=false; hosting=true; }
                    if(retiring && links.Count==0) return;
                    for(int i=0;i<MaxStrangers && host && CanRead() && socket.Poll(0,SelectMode.SelectRead);i++)
                    {
                        // A pending guest can close between Poll and Accept.
                        Socket guest=null;
                        try
                        {
                            guest=socket.Accept();
                            if(next<int.MaxValue && IsPrivate((guest.RemoteEndPoint as IPEndPoint)?.Address))
                            {
                                MakeRoom(links);
                                guest.Blocking=false;
                                guest.NoDelay=true;
                                guest.SendBufferSize=SocketBytes;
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
                            active.Remove(link.Id);
                            if(disposed) return;
                            if(link.Ready)
                                events.Enqueue(new(CrewEventKind.Disconnected,link.Id,error:link.Closing,traffic:link.Traffic));
                            else if(!host && !hosting) events.Enqueue(new(CrewEventKind.Error,0,error:link.Closing));
                        }
                        if(!host && !hosting) return;
                    }
                    // Outbound updates wake immediately. Idle sockets are
                    // checked every 5 ms without blocking the game loop.
                    lock(gate) if(!disposed) Monitor.Wait(gate,5);
                }
            }
            catch(Exception ex)
            {
                lock(gate)
                    if(!disposed) events.Enqueue(new(CrewEventKind.Error,0,error:
                        host && ex is SocketException { SocketErrorCode: SocketError.AddressNotAvailable }?InvalidBind:ex.Message));
            }
            finally
            {
                foreach(var link in links) link.Socket.Dispose();
                lock(gate) active.Clear();
            }
        }

        // The newest stranger is the likeliest pilot. Drop the oldest one.
        void MakeRoom(List<Link> links)
        {
            int strangers=0;
            Link oldest=null;
            lock(gate)
            {
                foreach(var link in links)
                {
                    if(link.Crew || link.Closing!=null) continue;
                    strangers++;
                    oldest??=link;
                }
                if(strangers>=MaxStrangers) oldest.Closing="Displaced before joining.";
            }
        }

        // Backpressure belongs to each sender. One busy guest must not
        // prevent another from joining while the game is loading a scene.
        // The global limit includes frames from recently disconnected peers.
        internal static bool HasRoom(int frames,int bytes,int peers=1,int reserve=MaxPayload) =>
            frames<QueueFrames*peers && bytes<=QueueBytes*peers-reserve;

        bool CanRead(Link link=null)
        {
            lock(gate) return !disposed && HasRoom(events.Count,queuedBytes,Math.Max(4,active.Count)) &&
                (link==null || (link.Crew || link.InFrames<StrangerFrames) && HasRoom(link.InFrames,link.InBytes));
        }

        void Pump(Link link,long now)
        {
            if(link.Closing!=null) return;
            var s=link.Socket;
            if(link.Farewell!=0) { Part(link,now); return; }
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
                if(count==0) throw new IOException(link.Ready?"Crew left.":Declined);
                link.Traffic.BytesIn+=count;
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
                        link.Traffic.FramesIn++;
                        events.Enqueue(new(CrewEventKind.Data,link.Id,frame));
                        queuedBytes+=frame.Length;
                        link.InFrames++;
                        link.InBytes+=frame.Length;
                    }
                }
                link.Receive=new(now);
            }
            Flush(link,now);
        }

        void Flush(Link link,long now)
        {
            var s=link.Socket;
            for(int i=0;i<16 && !disposed && link.Closing==null;i++)
            {
                if(link.Length==0)
                {
                    if(!link.Ready) return;
                    lock(gate)
                        if(link.Queued!=0)
                        {
                            (link.Outbox,link.Outgoing)=(link.Outgoing,link.Outbox);
                            (link.Length,link.LeavingFrames)=(link.Queued,link.QueuedFrames);
                            link.Queued=link.QueuedFrames=0;
                            // Whoever joined got a lot at once. Do not keep that room.
                            if(link.Outbox.Length>SpareBytes) link.Outbox=new byte[1024];
                        }
                    if(link.Length==0 && now-link.Sent>=HeartbeatMs)
                    {
                        link.Word(0);
                        lock(gate) link.OutBytes+=4;
                    }
                    if(link.Length==0) return;
                }
                int n=s.Send(link.Outgoing,link.Written,link.Length-link.Written,SocketFlags.None);
                if(n==0) throw new IOException("Crew connection closed.");
                link.Traffic.BytesOut+=n;
                link.Written+=n;
                lock(gate) link.OutBytes-=n;
                if(link.Written<link.Length) return;
                link.Length=link.Written=0;
                link.Sent=now;
                link.Traffic.FramesOut+=link.LeavingFrames;
            }
        }

        // Closing a socket with unread input resets it, and a reset can throw
        // away the reason that was just sent. Read and discard until the peer
        // hangs up or the second runs out.
        void Part(Link link,long now)
        {
            if(now>link.Farewell) throw new IOException("Dismissed.");
            var s=link.Socket;
            for(int i=0;i<32 && s.Poll(0,SelectMode.SelectRead);i++)
                if(s.Receive(scrap,0,scrap.Length,SocketFlags.None)==0) throw new IOException("Dismissed.");
            if(link.Finished) return;
            Flush(link,now);
            if(link.Length!=0) return;
            lock(gate) if(link.Queued!=0) return;
            s.Shutdown(SocketShutdown.Send);
            link.Finished=true;
        }

        // Both ends send HLP + framing version first. Nothing else is
        // interpreted here. Names, places and permissions belong to the session.
        void Welcome(Link link,byte[] greeting)
        {
            if(BinaryPrimitives.ReadInt32BigEndian(greeting)!=Greeting)
                throw new IOException(Declined);
            lock(gate)
            {
                if(disposed) return;
                if(link.Id!=0) { link.Word(Greeting); link.OutBytes+=4; }
                link.Ready=true;
                active.Add(link.Id,link);
                events.Enqueue(new(CrewEventKind.Connected,link.Id));
            }
        }
    }
}
