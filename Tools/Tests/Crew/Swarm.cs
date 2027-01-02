using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using UnityEngine;
using Kind=Heliopause.CrewHost.Kind;

namespace Heliopause
{
    // One headless test player drives all sockets. No Expedition, rendering,
    // physics, replica replay or per-connection worker threads on the load side.
    internal sealed class Swarm : MonoBehaviour
    {
        static string Env(string key) => Environment.GetEnvironmentVariable("SWARM_"+key);
        static double Now => CrewTransport.Now;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if(Environment.GetEnvironmentVariable("CREW_ROLE")!="swarm") return;
            var server=FindAnyObjectByType<CrewServer>();
            server.enabled=false;
            server.gameObject.AddComponent<Swarm>();
        }

        readonly List<Bot> bots=new();
        readonly Dictionary<int,int> groups=new();
        readonly Dictionary<int,Vector2Int> centres=new();
        IPEndPoint endpoint;
        // One crowd can be shared out between processes. Each drives pilots
        // first to first+count-1 of total, and all measure at the same time.
        int first,count,total,seconds,lost;
        int[] mix;
        bool spread,clusters,measuring,film;
        double next,start,end,origin=double.NaN,worst,distant,gap,longestDig;
        long down,up,asked,receipts,moved,sends,late;
        // Rotate each process's 30-pilot blocks across three clearings. Each sees
        // near and far peers, and each clearing gets all 100 slots with a balanced mix.
        int Group(int i) => clusters ? (i/100+i%100/30)%3 : spread ? i/10 : 0;
        static float Height(double x,double z) => OceanWorld.IntactHeight(0,x,z,0);

        Vector2Int Centre(int group,CrewWelcome welcome)
        {
            if(centres.TryGetValue(group,out var centre)) return centre;
            // In order, so that every process finds the same clearings.
            if(group>0) Centre(group-1,welcome);
            if(group==0)
            {
                ReliefMap.Use(welcome.Terrain);
                centre=welcome.Berths[0];
            }
            else
            {
                // Pick dry clearings across Vesper, beyond ship sight of each other.
                var random=new System.Random(151023+group);
                for(int trial=0;;trial++)
                {
                    if(trial==10000) throw new InvalidOperationException("No dry group centre");
                    centre=new Vector2Int(random.Next(-60000,60000),random.Next(-60000,60000));
                    bool clear=Height(centre.x,centre.y) is >6 and <40;
                    foreach(var other in centres.Values) if((centre-other).magnitude<4000) clear=false;
                    if(clear) break;
                }
            }
            centres.Add(group,centre);
            return centre;
        }

        void Start()
        {
            Application.targetFrameRate=60;
            endpoint=new IPEndPoint(IPAddress.Parse(Env("ADDRESS")),int.Parse(Environment.GetEnvironmentVariable("CREW_PORT")));
            if(!CrewTransport.IsPrivate(endpoint.Address)) throw new InvalidOperationException("Private IPv4 only");
            count=int.Parse(Env("COUNT"));
            first=int.Parse(Env("FIRST"));
            total=int.Parse(Env("TOTAL"));
            seconds=int.Parse(Env("SECONDS"));
            mix=Array.ConvertAll(Env("MIX").Split(','),int.Parse);
            spread=Env("LAYOUT")=="spread";
            clusters=Env("LAYOUT")=="clusters";
            film=Env("LAYOUT")=="film";
            next=Now+first*.08;
        }

        void Update()
        {
            double now=Now;
            if(bots.Count<count && now>=next)
            {
                int i=first+bots.Count,k=i%(mix[0]+mix[1]+mix[2]);
                bots.Add(new Bot(this,i,k<mix[0]?0:k<mix[0]+mix[1]?1:2));
                next=now+.08;
                start=now+15+(total-first-bots.Count)*.08;
            }
            if(!measuring && end==0 && bots.Count==count && now>=start)
            {
                measuring=true;
                start=now;
            }
            if(measuring && now-start>=seconds)
            {
                // Freeze the load window before waiting for the last dig replies.
                end=now;
                foreach(var bot in bots)
                {
                    if(!bot.Ready) lost++;
                    else bot.Finish();
                }
                measuring=false;
            }
            foreach(var bot in bots) bot.Tick();
            if(end==0 || (receipts<asked && now-end<2)) return;
            if(Env("TRAFFIC") is string path)
            {
                using var log=new StreamWriter(path);
                log.WriteLine("pilot,down_KBps,up_KBps");
                foreach(var bot in bots) log.WriteLine(bot.Traffic(1000*(end-start)));
            }
            Debug.Log(FormattableString.Invariant($"DIG max_s={longestDig:F6} missing={asked-receipts}"));
            Debug.Log(FormattableString.Invariant($"SWARM {start:F6} {end:F6} {down} {up} {worst:F6} {distant:F6} {asked} {receipts} {moved} {lost} {gap:F6} {sends} {late}"));
            enabled=false;
            Application.Quit();
        }

        sealed class Bot
        {
            const int Greeting=0x484C5002;
            static readonly int Gear=Array.FindIndex(CrewSession.Contract,c=>c.Name=="Gear");
            static readonly int Hose=Array.FindIndex(CrewSession.Contract,c=>c.Name=="Hose");
            static readonly int Terrain=Array.FindIndex(CrewSession.Contract,c=>c.Name=="Terrain");
            readonly Swarm run;
            readonly int index,job,group;
            readonly Socket socket=new(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            readonly CrewSnapshots frames=new();
            readonly CrewSnapshots.Link link=new(true);
            readonly CrewWire wire=CrewWire.Writer(512);
            readonly Dictionary<int,CrewPilot> pilots=new();
            readonly List<CrewSnapshots.Update> news=new();
            readonly byte[] input=new byte[CrewTransport.MaxPayload+4],output=new byte[2048];
            long received,sentBytes;
            internal string Traffic(double scale) =>
                FormattableString.Invariant($"{index},{received/scale:F4},{sentBytes/scale:F4}");
            int used,peer;
            bool greeted,dead,equipped;
            double due,bite,last,x,z,baseY;
            readonly Dictionary<uint,double> pendingDigs=new();
            uint serial,acknowledged;
            internal bool Ready => equipped && !dead;

            internal Bot(Swarm run,int index,int job)
            {
                this.run=run; this.index=index; this.job=job; group=run.Group(index);
                socket.NoDelay=true;
                socket.SendTimeout=500;
                try
                {
                    socket.Connect(run.endpoint);
                    BinaryPrimitives.WriteInt32BigEndian(output,Greeting);
                    Flush(4);
                }
                catch(SocketException e) { Drop(e.SocketErrorCode.ToString()); }
            }

            void Drop(string why)
            {
                Debug.Log($"SWARM lost {index} {why}");
                dead=true;
                socket.Dispose();
            }

            void Flush(int size)
            {
                for(int n=0;n<size;)
                {
                    int sent=socket.Send(output,n,size-n,SocketFlags.None);
                    if(sent==0) throw new EndOfStreamException();
                    n+=sent;
                }
                if(run.measuring) { run.up+=size; sentBytes+=size; }
            }

            void Send(ReadOnlySpan<byte> packet)
            {
                if(packet.IsEmpty) return;
                BinaryPrimitives.WriteInt32BigEndian(output,packet.Length);
                packet.CopyTo(output.AsSpan(4));
                Flush(packet.Length+4);
            }

            void Hello()
            {
                var hello=new CrewHello { Build=Instruments.BuildNumber,Protocol=CrewSession.Protocol,
                    Secret=Guid.NewGuid(),Ship=ShipType.Swift.Id,Name="Pilot "+index };
                var w=wire.Write();
                w.Bits((byte)Kind.Hello,8);
                CrewHello.Head(w,ref hello);
                CrewHello.Rest(w,ref hello);
                Send(w.Written);
            }

            void Join(byte[] packet)
            {
                var welcome=new CrewWelcome();
                CrewWelcome.Walk(wire.Read(packet,1),ref welcome);
                if(!wire.Finished) throw new InvalidDataException("Welcome");
                peer=welcome.Number;
                run.groups.Add(peer,group);
                if(double.IsNaN(run.origin)) run.origin=Now-welcome.Epoch;
                var centre=run.Centre(group,welcome);
                int slot=run.clusters ? index%100 : index;
                double angle=slot*2.39996323,r=10+Math.Sqrt(slot%(run.spread?10:100))*5;
                x=centre.x+r*Math.Cos(angle);
                z=centre.y+r*Math.Sin(angle);
                if(run.film)
                {
                    // Three staggered lanes seen from the first berth, facing north.
                    x=centre.x+(index/3-1)*(job==2?15:5);
                    z=centre.y+(job==2?42:job==1?19:24);
                }
                baseY=Height(x,z)+1.2;
                bool landed=true;
                var cargo=Array.Empty<Shipment>();
                wire.Write().Bits((byte)Kind.Cargo,8);
                CrewSession.CrewSeat.Cargo(wire,ref landed,ref cargo);
                Send(wire.Written);
            }

            void Replica(int channel,bool relay,Action<BinaryWriter> write)
            {
                using var stream=new MemoryStream();
                using var writer=new BinaryWriter(stream);
                writer.Write((byte)Kind.Replica);
                writer.Write((byte)channel);
                writer.Write(relay);
                writer.Write(peer);
                write(writer);
                Send(stream.ToArray());
            }

            void Equip()
            {
                var gear=new CrewGear.State { Pack=new ItemStack[ItemStore.Pack] };
                // Every other one in no suit, whose body is a skinned mesh.
                if(run.film && index%2==0) { gear.Outfit=Outfit.Field; gear.VisorNeeded=true; }
                if(job==1)
                {
                    gear.Equipped=gear.Held=Inventory.Tool.Grip;
                    gear.Pack[0]=ItemStack.Of(Inventory.Tool.Grip);
                    gear.Pack[0].Mode=GripMode.Dig;
                }
                if(!gear.Valid) throw new InvalidDataException("Gear");
                Replica(Gear,true,w=>
                {
                    // CrewGear.Update with no previous selection, orders or overflow.
                    w.Write(new byte[20]);
                    gear.Write(w);
                });
                equipped=true;
                bite=Now+1+index%10*.05;
            }

            CrewFrame Pose(double t)
            {
                var f=NetChecks.Parked(peer,x,z);
                f.Altitude=baseY;
                f.Epoch=t;
                if(job==2)
                {
                    // A low circuit with a soft touchdown every 18 seconds.
                    double a=t*Math.PI/9+index,h=1-Math.Cos(a),s=Math.Sin(a);
                    if(run.film)
                    {
                        f.Seated=true;
                        f.Feet=ShipType.Swift.Deck.Helm;
                        h*=.42;
                    }
                    f.Landed=h<.003;
                    f.Engine=true;
                    f.Drive=f.Output=f.Limiter=(float)(h*.4);
                    f.Latitude+=10*h/OceanWorld.RadiusOf(0);
                    f.Longitude+=9*s*h/OceanWorld.RadiusOf(0);
                    f.Altitude+=14*h;
                    f.Velocity=new Vector3((float)(10*s),(float)(14*s),(float)(9*(Math.Cos(a)*h+s*s)))*(Mathf.PI/9);
                    if(run.film) f.Velocity=new Vector3((float)(10*s),(float)(14*s),(float)(9*(Math.Cos(a)*(1-Math.Cos(a))+s*s)))*(.42f*Mathf.PI/9);
                    f.Rotation=Quaternion.Euler(0,(float)(-a*180/Math.PI),0);
                    return f;
                }
                double speed=job==0?4:1.3;
                if(run.film) f.Lost=true;
                double radius=run.film?(job==0?3:1.6):9;
                double turn=t*speed/radius+index;
                double e=x+radius*Math.Cos(turn),n=z+radius*Math.Sin(turn);
                f.Outside=f.Grounded=true;
                f.Spot=new Place(0,e,n,Height(e,n));
                f.Heading=Quaternion.Euler(0,(float)(-turn*180/Math.PI),0);
                f.Stride=f.Heading*Vector3.forward*(float)speed;
                if(job==1) f.Pitch=42;
                return f;
            }

            void StreamTool(CrewFrame f)
            {
                var at=f.Spot.Tread(f.Heading*Vector3.forward*2);
                var tool=new CrewHose.Record { At=new Place(0,at.East,at.North,Height(at.East,at.North)),
                    Outward=Vector3.up,Level=.6f,Brush=.8f,Doing=GroundTool.Work.Take };
                Replica(Hose,true,w=>w.Write(CrewHose.Record.Encode(tool)));
            }

            void Dig(CrewFrame f)
            {
                var at=f.Spot.Tread(f.Heading*Vector3.forward*2);
                var cut=new GroundChange(GroundKind.Dig,at.East,Height(at.East,at.North)-.3-.5*(serial/87),at.North,default,.8f);
                double sent=Now;
                Replica(Terrain,false,w=> { w.Write(++serial); w.Write((byte)0); cut.Write(w); w.Write((byte)0); });
                if(run.measuring)
                {
                    pendingDigs.Add(serial,sent);
                    run.asked++;
                }
            }

            // CrewTerrain.Write follows the seven-byte replica header and version.
            void Slip(byte[] packet)
            {
                uint request=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8));
                uint number=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(12));
                if(number==0 || number>acknowledged+1) throw new InvalidDataException("Terrain receipt");
                bool fresh=number>acknowledged;
                if(fresh) acknowledged=number;
                Replica(Terrain,false,w=>w.Write(acknowledged));

                // Warm-up, repeated slips and crumbs all need the cumulative ack.
                if(!fresh || (packet[20]&16)!=0 || !pendingDigs.Remove(request,out double sent)) return;
                run.longestDig=Math.Max(run.longestDig,Now-sent);
                run.receipts++;
                if(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(25))!=0) run.moved++;
            }

            CrewPilot Find(int id)
            {
                if(!pilots.TryGetValue(id,out var pilot)) pilots.Add(id,pilot=new CrewPilot { Peer=id });
                return pilot;
            }

            // The oldest sample on screen is the one just before replacement.
            // Every sender uses the same monotonic time base, including in flight.
            void Age(CrewPilot pilot,double now)
            {
                if(!run.measuring || !run.groups.TryGetValue(pilot.Peer,out int other)) return;
                double age=pilot.Heard ? now-run.origin-pilot.Frame.Epoch : now-run.start;
                if(group==other) run.worst=Math.Max(run.worst,age);
                else run.distant=Math.Max(run.distant,age);
            }

            internal void Finish()
            {
                double now=Now;
                foreach(int id in run.groups.Keys) if(id!=peer) Age(Find(id),now);
            }

            void Read(byte[] packet)
            {
                switch((Kind)packet[0])
                {
                    case Kind.Refusal: Drop("refusal "+(CrewRefusal)packet[1]); break;
                    case Kind.Welcome: Join(packet); break;
                    case Kind.Snapshot:
                        if(frames.Read(link,packet,Find,news)==CrewSnapshots.Result.Malformed)
                            throw new InvalidDataException("Snapshot");
                        double now=Now;
                        foreach(var update in news)
                        {
                            Age(update.Pilot,now);
                            update.Pilot.Frame=update.Frame;
                            update.Pilot.Heard=true;
                        }
                        break;
                    case Kind.Replica:
                        if(packet[1]==Gear && packet[7]==1 && !equipped) Equip();
                        if(packet[1]==Terrain && packet.Length>=7+20 && packet[7]==(GroundChange.Version|128))
                            Slip(packet);
                        break;
                }
            }

            void Drain()
            {
                while(!dead && socket.Poll(0,SelectMode.SelectRead))
                {
                    int n=socket.Receive(input,used,input.Length-used,SocketFlags.None);
                    if(n==0) { Drop("closed"); return; }
                    used+=n;
                    if(run.measuring) { run.down+=n; received+=n; }
                    int pos=0;
                    while(!dead && used-pos>=4)
                    {
                        int size=BinaryPrimitives.ReadInt32BigEndian(input.AsSpan(pos));
                        if(!greeted)
                        {
                            if(size!=Greeting) throw new InvalidDataException("Greeting");
                            pos+=4;
                            greeted=true;
                            Hello();
                            continue;
                        }
                        if(size<0 || size>CrewTransport.MaxPayload) throw new InvalidDataException("Length");
                        if(used-pos<4+size) break;
                        if(size>0) Read(input.AsSpan(pos+4,size).ToArray());
                        pos+=4+size;
                    }
                    used-=pos;
                    if(used>0) Buffer.BlockCopy(input,pos,input,0,used);
                }
            }

            internal void Tick()
            {
                if(dead) return;
                try
                {
                    Drain();
                    double now=Now;
                    if(dead || run.end!=0 || peer==0 || now<due) return;
                    if(run.measuring && last>0)
                    {
                        run.gap=Math.Max(run.gap,now-last);
                        run.sends++;
                        if(now-due>=1d/15) run.late++;
                    }
                    last=now;
                    due=due+1d/15>now ? due+1d/15 : now+1d/15;
                    var f=Pose(now-run.origin);
                    frames.Observe(peer,f);
                    if(frames.Unfit!=0) throw new InvalidDataException("Pose");
                    Send(frames.Write(link,f.Epoch,(byte)Kind.Snapshot,0));
                    if(run.film && job==1 && equipped) StreamTool(f);
                    if(job==1 && equipped && now>=bite) { Dig(f); bite=now+.5; }
                }
                catch(SocketException e) { Drop(e.SocketErrorCode.ToString()); }
                catch(IOException e) { Drop(e.Message); }
            }
        }
    }
}
