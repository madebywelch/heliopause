using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using UnityEngine;

namespace Heliopause
{
    // One trusted LAN host admits the pilots and owns party and boarding
    // decisions. Each pilot simulates only their own vessel and their suit.
    public sealed partial class CrewSession : IDisposable
    {
        const string Prefs="Heliopause.Crew.";
        const float SnapshotInterval=1f/15f, JoinTimeout=15;
        readonly UTF8Encoding Utf8=new(false,true);
        // The first byte of every message. The three used before admission
        // keep their numbers for good. See CrewHello.
        enum Kind : byte { Hello=1, Welcome, Refusal, Cargo, Roster, Snapshot, Probe, Request, Answer, Replica=11, Bye, CircuitCheck, LegacySettlement }

        // Message 10 was the live share path. Never reuse it.
        const int CargoLayout=12;
        // One connected pilot. A guest has exactly one, the host.
        sealed class Member
        {
            internal readonly int Socket;
            internal readonly CrewSnapshots.Link Frames=new(ordered:true);
            internal readonly CrewMeter Meter=new();
            internal readonly CrewBudget Budget=new();
            internal readonly CrewInterest.List Near=new();
            internal readonly CrewFacts.Link Facts=new();
            internal readonly RosterLink Roster=new();
            // Old records on their way, and how many of them by channel.
            internal readonly Queue<byte[]> Behind=new();
            internal readonly Dictionary<byte,int> Waits=new();
            internal CrewRequest.Allowance Allowance;
            internal double Trip;
            internal int Call;
            internal Member(int socket) => Socket=socket;
        }

        readonly Expedition game;
        // Pilot number to connection, and a socket's private number back to it.
        // Only the code that sends and receives bytes needs either.
        readonly Dictionary<int,Member> members=new();
        readonly Dictionary<int,int> pilots=new();
        readonly HashSet<int> announced=new();
        readonly CrewWire wire=CrewWire.Writer(512),large=CrewWire.Writer(2048),reader=new();
        readonly List<CrewSnapshots.Update> news=new();
        CrewSnapshots frames=new();
        readonly CrewInterest interest=new();
        Member serving;
        readonly Func<int> room;
        readonly Action<byte[]> give;
        CrewProbe probe=new();
        CrewTransport link;
        CrewDisplay display;
        bool wasRunning,urgent,rosterDue,unfit;
        float deadline,statusUntil;
        double due,socketAhead;
        int riding=-1;
        uint seed;
        public string Name { get; set; }
        public string Address { get; set; }
        public int Port => 47835;
        public int LocalPeer => Me?.Peer??-1;
        public bool IsHost { get; private set; }
        public bool Active => Me!=null;
        public bool Connecting => link!=null && !Active;
        public bool MenuOpen { get; private set; }
        string status="";
        public string Status
        {
            get => Active && Time.unscaledTime>statusUntil?"":status;
            private set { status=value; statusUntil=Time.unscaledTime+5; }
        }
        CrewPilot[] pilotList=Array.Empty<CrewPilot>();
        readonly Dictionary<int,CrewPilot> byNumber=new();
        public CrewPilot[] Pilots
        {
            get => pilotList;
            private set
            {
                pilotList=value;
                byNumber.Clear();
                foreach(var p in value) byNumber[p.Peer]=p;
            }
        }
        public CrewPilot Me { get; private set; }
        public bool Visiting => Active && Me.Aboard!=LocalPeer;
        internal bool SeatBusy(Vector3 seat)
        {
            if(!Active || !game.Model) return false;
            foreach(var p in Pilots)
            {
                if(p.Peer==Me.Peer || p.Aboard!=Me.Aboard || !p.Frame.Seated ||
                    !KestrelLounge.Same(seat,p.Frame.Feet)) continue;
                // If both pilots sat between snapshots, the lower peer ID
                // keeps the chair. Every client resolves the same tie.
                if(game.Seat!=Expedition.Station.Window || p.Peer<Me.Peer) return true;
            }
            return false;
        }

        internal CrewSession(Expedition game)
        {
            this.game=game;
            room=() => serving.Budget.Room;
            give=packet => Transmit(serving,packet);
            // Earlier builds showed this to every crewmate. It proves nothing.
            PlayerPrefs.DeleteKey(Prefs+"Identity");
            Name=PlayerPrefs.GetString(Prefs+"Name","Pilot "+Guid.NewGuid().ToString("N").Substring(0,4).ToUpperInvariant());
        }

        static string HostAddress()
        {
            string fallback="127.0.0.1";
            try
            {
                foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if(adapter.OperationalStatus!=OperationalStatus.Up) continue;
                    foreach(var info in adapter.GetIPProperties().UnicastAddresses)
                    {
                        var ip=info.Address;
                        if(!CrewTransport.IsPrivate(ip) || IPAddress.IsLoopback(ip)) continue;
                        if(ip.GetAddressBytes()[0]!=100) return ip.ToString();
                        fallback=ip.ToString();
                    }
                }
            }
            catch(Exception ex) when(ex is NetworkInformationException || ex is NotSupportedException)
            {
                Debug.LogWarning("Crew address lookup failed. Enter a local address manually. "+ex.Message);
            }
            return fallback;
        }

        static bool ValidId(string s) => s?.Length==32 && Guid.TryParseExact(s,"N",out var id) && id!=Guid.Empty;
        static bool ValidName(string s)
        {
            if(string.IsNullOrWhiteSpace(s) || s.Length>20 || s.Trim()!=s) return false;
            foreach(char c in s) if(!char.IsLetterOrDigit(c) && c!=' ' && c!='-') return false;
            return true;
        }
        public void OpenMenu()
        {
            if(!Active && !game.AtTitle) return;
            Address??=HostAddress();
            MenuOpen=true;
            game.CrewPointer(true);
        }
        public void CloseMenu()
        {
            if(Connecting) Dispose();
            MenuOpen=false;
            game.CrewPointer(false);
        }
        public void Host() => Connect(true);
        public void Join() => Connect(false);

        void Connect(bool host)
        {
            if(link!=null || !game.AtTitle) return;
            Name=Name?.Trim();
            Address=Address?.Trim();
            if(!ValidName(Name)) { Status="Use 1 to 20 letters, digits, spaces or hyphens."; return; }
            if(!IPAddress.TryParse(Address,out var ip) || !CrewTransport.IsPrivate(ip) || ip.ToString()!=Address)
            {
                Status="Enter a private IPv4 address on your LAN or VPN.";
                return;
            }
            IsHost=host;
            Status=host?"Opening session…":"Connecting…";
            wasRunning=Application.runInBackground;
            Application.runInBackground=true;
            deadline=Time.unscaledTime+JoinTimeout;
            link=new CrewTransport();
            if(host) link.Host(Address,Port);
            else link.Join(Address,Port);
        }

        static CrewPilot NewPilot(int number,int dock,string name) =>
            new() { Peer=number,Leader=number,Aboard=number,Dock=dock,Name=name };

        void Begin(int number,int dock,double epoch,double lead,Vector2Int[] berths)
        {
            var self=NewPilot(number,dock,Name);
            self.Frame=game.DepartWithCrew(seed,dock,epoch,(float)(epoch+lead),berths,IsHost ? coming?.Port : null);
            self.Frame.Deck=number;
            self.Heard=true;
            Reclaim();
            sky.Start(epoch,Time.unscaledTimeAsDouble);
            weatherLead=IsHost ? game.weather.Airflow.Seconds-epoch : lead;
            Me=self;
            Me.Ship=game.Hull.Id;
            Pilots=new[]{self};
            display=new CrewDisplay(game);
            StartReplicas();
            Survey();
            PlayerPrefs.SetString(Prefs+"Name",Name);
            PlayerPrefs.Save();
            Status=IsHost?"Share this address with trusted pilots.":"Connected to "+Address;
            CloseMenu();
            game.CrewNotice((IsHost?"Hosting on "+Address:"Joined "+Address)+"     F2   Crew");
            urgent=rosterDue=true;
        }

        CrewPilot Find(int peer) => byNumber.TryGetValue(peer,out var pilot) ? pilot : null;

        public string DistanceLabel(CrewPilot pilot)
        {
            if(!Active || pilot==null) return "";
            var here=Find(Me.Aboard);
            if(here==null || !pilot.Heard) return "";
            if(here.Frame.InTransfer || pilot.Frame.InTransfer) return "In transit";
            if(here.Frame.World!=pilot.Frame.World) return OceanWorld.Name(pilot.Frame.World);
            float metres=CrewCoordinates.Distance(here.Frame,pilot.Frame);
            return metres>=1000?(metres/1000).ToString("0.0")+" km":metres.ToString("0")+" m";
        }

        bool Driving(int peer) => Get<CrewTrikes>()?.Riding(peer)==true;
        public bool Can(CrewAction action,int peer) => Judge(LocalPeer,action,peer)==CrewAnswer.Done;
        // A visitor walks their own deck in the captain's colours. The hauler shares
        // no deck with the cutters, so its rooms are open to haulers alone for now.
        static bool Berths(CrewPilot guest,CrewPilot captain) => guest==null || captain==null || guest.Hull?.Plan==captain.Hull?.Plan;
        CrewAnswer Judge(int sender,CrewAction action,int peer) => !Active ? CrewAnswer.Gone :
            action==CrewAction.Board && Driving(sender) ? CrewAnswer.Trike :
            action==CrewAction.Board && !Berths(Find(sender),Find(peer)) ? CrewAnswer.Unfit :
            CrewParty.Judge(Pilots,sender,action,peer);

        public void Act(CrewAction action,int peer)
        {
            var allowed=Judge(LocalPeer,action,peer);
            if(allowed==CrewAnswer.Unfit && action==CrewAction.Board && !Berths(Me,Find(peer)))
            {
                game.CrewNotice($"Nobody can cross between a {Me.Hull.Name} and a {Find(peer).Hull.Name} yet");
                return;
            }
            if(allowed!=CrewAnswer.Done) { Told(allowed); return; }
            if(action==CrewAction.Hatch) { RequestControl(CrewAsk.Hatch); return; }
            // A board request can switch decks synchronously. Park the latest
            // local ship first, even if its first autosave has yet to run.
            if(action==CrewAction.Board && notes!=null) own=Journey.CrewPortrait(game,seed,IsHost,own?.Parked);
            Ask(new CrewRequest { What=CrewAsk.Party,Ship=LocalPeer,Action=action,Target=peer });
        }

        // Host only.
        CrewAnswer Apply(int sender,CrewAction action,int target)
        {
            // A hatch belongs to its captain and is asked for by hand.
            if(action==CrewAction.Hatch) return CrewAnswer.Unfit;
            var allowed=Judge(sender,action,target);
            if(allowed!=CrewAnswer.Done) return allowed;
            CrewParty.Apply(Pilots,sender,action,target);
            if(action==CrewAction.Board)
            {
                Settle(Find(sender),Find(target));
            }
            if(action==CrewAction.Invite && target==0) Invited(sender);
            if(sender==0 || action==CrewAction.Accept || action==CrewAction.Decline) Status="";
            urgent=rosterDue=true;
            SyncRide();
            return CrewAnswer.Done;
        }

        void Invited(int peer)
        {
            var inviter=Find(peer);
            if(inviter==null) return;
            Status=inviter.Name+" invited you.";
            game.CrewNotice(Status+"     F2   Crew");
        }

        readonly BinarySystem.CrewClock sky=new();

        void Transmit(int peer,ReadOnlySpan<byte> bytes)
        {
            if(members.TryGetValue(peer,out var member)) Transmit(member,bytes);
        }

        void Transmit(Member member,ReadOnlySpan<byte> bytes)
        {
            // Nothing before the host has said that it still knows us.
            if(Returning) return;
            member.Meter.Sent(bytes[0]==(byte)Kind.Replica?CrewMeter.Channels+bytes[1]:bytes[0],bytes.Length);
            member.Budget.Spend(bytes.Length+4);
            link.Send(member.Socket,bytes);
        }

        // Past the door and in the roster.
        bool Joined(Member member) => pilots.TryGetValue(member.Socket,out int number) && Find(number)!=null;

        // Everything that moves. The host speaks for every pilot, a guest only
        // for itself, and nobody is told about their own ship.
        void PublishFrames()
        {
            double now=BinarySystem.Time;
            Survey();
            if(Returning) return;
            if(IsHost)
            {
                foreach(var pilot in Pilots) if(pilot.Heard) frames.Observe(pilot.Peer,pilot.Frame,now);
            }
            else frames.Observe(LocalPeer,Me.Frame,now);
            if(frames.Unfit!=0 && !unfit)
            {
                unfit=true;
                Debug.LogWarning("A crew pose was outside its range and was not sent.");
            }
            foreach(var entry in members)
            {
                var member=entry.Value;
                if(IsHost && Find(entry.Key)==null) continue;
                if(IsHost && interest.Stale(member.Near,entry.Key,now)) interest.Make(member.Near,entry.Key,now);
                var bytes=frames.Write(member.Frames,now,(byte)Kind.Snapshot,entry.Key,IsHost?member.Near:null,member.Budget.Room);
                if(bytes.Length!=0) Transmit(member,bytes);
            }
        }

        // Where everybody is, for every question about who is near whom.
        void Survey()
        {
            interest.Clear();
            foreach(var pilot in Pilots) interest.Add(pilot,Find(pilot.Aboard));
        }

        // When visiting, the suit moves in the captain's local space. The
        // parked ship keeps its home coordinates for the entire visit.
        void Record(CrewPilot pilot,in CrewFrame f)
        {
            ref var body=ref pilot.Frame;
            if(pilot.Aboard==pilot.Peer) body=f;
            else
            {
                body.Wear(f);
                body.Epoch=f.Epoch;
                KeepSeat(pilot);
            }
            body.Deck=pilot.Aboard;
            body.Stand(f,game.ObservedRamp?.IsRider(f.Feet)==true || pilot==Me && game.Feet?.OnRungs==true,pilot==Me && (game.Fall.Afoot || game.Feet?.OnPack==true));
        }

        // Guests may use the lounge and nothing else to sit on.
        // The cushions are the captain's, whatever ship this machine flies.
        void KeepSeat(CrewPilot guest) => guest.Frame.Seated&=MaySit(guest.Frame,Find(guest.Aboard)?.Hull);
        internal static bool MaySit(in CrewFrame body,ShipType captain) => !body.Outside && captain?.Deck is { } deck &&
            KestrelLounge.Contains(body.Feet,deck);

        // The first pose of a new arrival makes them a member of the crew.
        void Enter(int socket,CrewPilot pilot)
        {
            // Everyone else must see a returning pilot leave before they come
            // back, or their machines would keep the state of the old visit.
            if(announced.Contains(pilot.Peer)) PublishRoster();
            if(announced.Contains(pilot.Peer)) throw new InvalidOperationException("A returning pilot never left.");
            waiting.Remove(socket);
            var roster=Pilots;
            Array.Resize(ref roster,roster.Length+1);
            roster[roster.Length-1]=pilot;
            Pilots=roster;
            Rouse(pilot);
            ResumeSettlement(pilot.Peer);
            arriving.Add(pilot.Peer);
            Survey();
            foreach(var member in members.Values) member.Near.Due=double.NegativeInfinity;
            Status=pilot.Name+" joined.";
            game.CrewNotice(Status+"     F2   Crew");
            urgent=rosterDue=true;
        }

        bool ReadFrames(int peer,byte[] bytes)
        {
            var member=members[peer];
            CrewPilot joining=null;
            if(IsHost && waiting.TryGetValue(member.Socket,out var pending))
            {
                // No unvalidated pilot may enter the next published roster.
                if(!pending.Laden) return false;
                joining=pending.Pilot;
            }
            var result=frames.Read(member.Frames,bytes,id => !IsHost ? Find(id) : id==peer ? joining??Find(id) : null,news);
            if(result==CrewSnapshots.Result.Malformed) return false;
            if(result==CrewSnapshots.Result.Ignored) { member.Meter.Ignored++; return true; }
            foreach(var update in news)
            {
                var pilot=update.Pilot;
                // A machine only ever hears about others.
                if(pilot==Me) return false;
                if(joining!=null && update.Frame.World!=0) return false;
                var before=pilot.Frame;
                pilot.Frame=update.Frame;
                pilot.Heard=true;
                if((update.Parts&(1<<(int)CrewFrame.Part.Body))==0) continue;
                // A step taken before the pilot learned they had boarded or
                // been sent home. Their next one names the new deck.
                if(IsHost && pilot.Frame.Deck!=pilot.Aboard)
                {
                    pilot.Frame.Wear(before);
                    member.Meter.Ignored++;
                }
                else if(pilot.Aboard!=pilot.Peer) KeepSeat(pilot);
                Settle(pilot);
            }
            if(joining!=null && news.Count!=0) Enter(member.Socket,joining);
            return true;
        }

        // Walkers outside have an address. Work out where that is from the
        // deck they belong to, which may have moved under its own weight.
        void SettleWalkers()
        {
            foreach(var pilot in Pilots) if(pilot!=Me) Settle(pilot);
        }

        void Settle(CrewPilot pilot)
        {
            if(pilot.Frame.Grounded && Find(pilot.Aboard) is CrewPilot deck) pilot.Frame.Settle(deck.Frame);
        }

        // False only for bytes that break the format or the contract. That
        // ends the link. Honest disagreement is counted and dropped.
        bool Receive(int peer,byte[] bytes,double at)
        {
            var member=members[peer];
            var kind=(Kind)bytes[0];
            bool replica=kind==Kind.Replica;
            member.Meter.Received(replica && bytes.Length>1 ? CrewMeter.Channels+bytes[1]%(CrewMeter.Slots-CrewMeter.Channels) :
                Math.Min((int)bytes[0],CrewMeter.Channels-1),bytes.Length);
            if(!IsHost && !Active) return false;
            var pilot=Find(peer);
            if(IsHost && pilot==null && kind is not (Kind.Cargo or Kind.Snapshot or Kind.Probe)) return false;
            switch(kind)
            {
                case Kind.Snapshot: return ReadFrames(peer,bytes);
                case Kind.Replica: return ReceiveReplica(peer,bytes);
                case Kind.Probe: return Probed(peer,bytes,at);
                case Kind.Cargo when IsHost:
                {
                    // A returning hold can contain all 24 cases in the first packet.
                    if(bytes.Length>MaxSeat) return false;
                    waiting.TryGetValue(member.Socket,out var pending);
                    bool landed=false;
                    Shipment[] jobs=null;
                    CrewSeat.Cargo(reader.Read(bytes,1),ref landed,ref jobs);
                    if(!reader.Finished || !ReadFreight(pilot??pending.Pilot,jobs,landed)) return false;
                    if(pending!=null) pending.Laden=true;
                    else urgent=rosterDue=true;
                    return true;
                }
                case Kind.Roster when !IsHost: return ReadRoster(bytes);
                case Kind.CircuitCheck when IsHost: return ReadCircuitCheck(peer,bytes);
                case Kind.Request:
                {
                    var request=new CrewRequest();
                    CrewRequest.Walk(reader.Read(bytes,1),ref request);
                    if(!reader.Finished) return false;
                    if(IsHost) { Consider(pilot,request); return true; }
                    // Relayed by the host, which has already named the actor.
                    var actor=Find(request.Actor);
                    var answer=request.Ship!=LocalPeer || request.What==CrewAsk.Party ? CrewAnswer.Unfit :
                        actor==null ? CrewAnswer.Gone : Perform(actor,request);
                    Post(0,new CrewReply { Actor=request.Actor,Number=request.Number,Answer=answer });
                    return true;
                }
                case Kind.Answer:
                {
                    var reply=new CrewReply();
                    CrewReply.Walk(reader.Read(bytes,1),ref reply);
                    return reader.Finished && Answered(peer,reply);
                }
                case Kind.LegacySettlement:
                {
                    var share=new CrewShare();
                    CrewShare.Walk(reader.Read(bytes,1),ref share);
                    if(!reader.Finished) return false;
                    if(!(IsHost?RelaySettlement(pilot,share):ReceiveSettlement(share))) member.Meter.Ignored++;
                    return true;
                }
                default: return false;
            }
        }

        // Ask, and answer, with socket times. Everything the frame loop adds
        // is measured and taken back out.
        void AskTime()
        {
            var w=wire.Write();
            w.Bits((byte)Kind.Probe,8);
            w.Bits((ulong)BitConverter.DoubleToInt64Bits(CrewTransport.Now),64);
            float trip=(float)probe.Trip;
            w.Raw(ref trip);
            Transmit(0,w.Written);
        }

        bool Probed(int peer,byte[] bytes,double at)
        {
            var member=members[peer];
            var r=reader.Read(bytes,1);
            ulong stamp=r.Bits(0,64);
            if(IsHost)
            {
                float trip=0;
                r.Raw(ref trip);
                if(!r.Finished || !(trip is >=0 and <=60)) return false;
                member.Trip=trip;
                var w=wire.Write();
                w.Bits((byte)Kind.Probe,8);
                w.Bits(stamp,64);
                w.Bits((ulong)BitConverter.DoubleToInt64Bits(Math.Max(0,BinarySystem.Time+at+socketAhead-Time.unscaledTimeAsDouble)),64);
                float hold=(float)Math.Max(0,CrewTransport.Now-at);
                w.Raw(ref hold);
                Transmit(peer,w.Written);
                return true;
            }
            double epoch=BitConverter.Int64BitsToDouble((long)r.Bits(0,64));
            float held=0;
            r.Raw(ref held);
            if(!r.Finished) return false;
            if(!probe.Answer(BitConverter.Int64BitsToDouble((long)stamp),at,epoch,held,socketAhead,sky,Time.unscaledTimeAsDouble))
                member.Meter.Ignored++;
            member.Trip=probe.Trip;
            return true;
        }

        void Release(int socket,int number)
        {
            waiting.Remove(socket);
            pilots.Remove(socket);
            members.Remove(number);
        }

        void Dropped(int peer)
        {
            var pilot=Find(peer);
            absent.Remove(peer);
            circuits.Remove(peer);
            if(pilot==null) return;
            slept[peer]=(pilot.Leader,pilot.Aboard);
            CrewParty.Depart(Pilots,peer);
            Departed(peer);
            Pilots=Array.FindAll(Pilots,p=>p!=pilot);
            Survey();
            foreach(var member in members.Values)
                if(member.Roster.Told.Remove(peer)) member.Roster.Gone.Add(peer);
            entries.Remove(peer);
            Orphan(peer);
            Status=pilot.Name+" disconnected.";
            game.CrewNotice(Status);
            urgent=rosterDue=true;
        }

        static string SlotName(int slot) => slot<CrewMeter.Channels ? ((Kind)slot).ToString() :
            slot-CrewMeter.Channels<Contract.Length ? Contract[slot-CrewMeter.Channels].Name : slot.ToString();

        // One line per closed link, for a bug report. Totals and a reason
        // only. Never a name, an address or a secret.
        void Epitaph(Member member,in CrewTraffic t,string reason) =>
            Debug.Log(FormattableString.Invariant($"Crew link closed. {reason} In {t.BytesIn} B {t.FramesIn} frames, out {t.BytesOut} B {t.FramesOut} frames, backlog {t.Backlog} B, trip {member.Trip*1000:F1} ms, ignored {member.Meter.Ignored}, refused {member.Meter.Refused}, withheld {member.Meter.Withheld}, unfit {frames.Unfit}. Bytes in/count/out/count:{member.Meter.Report(SlotName)}"));

        internal string LinkLabel(int peer) => members.TryGetValue(peer,out var member) ?
            $"{member.Trip*1000:0} ms   {member.Meter.KilobytesPerSecond:0.0} KB/s" : "";
        internal string TrafficReport(int peer) => members.TryGetValue(peer,out var member) ?
            member.Meter.Report(SlotName) : "";
        internal double Trip(int peer) => members.TryGetValue(peer,out var member) ? member.Trip : 0;

        // Checks give their copy a fixed one here.
        static uint FreshSeed() => unchecked((uint)Guid.NewGuid().GetHashCode());

        void Process(CrewEvent e)
        {
            switch(e.Kind)
            {
                case CrewEventKind.Listening:
                    Open();
                    break;
                case CrewEventKind.Connected:
                    if(IsHost) waiting[e.Link]=new Admission { Deadline=Time.unscaledTime+JoinTimeout };
                    else
                    {
                        members.Add(0,new Member(0));
                        pilots.Add(0,0);
                        // The host may be loading. It has heard us now.
                        if(Returning) tryAt=Time.unscaledTimeAsDouble+8;
                        Knock();
                    }
                    break;
                case CrewEventKind.Data:
                    if(IsHost && waiting.TryGetValue(e.Link,out var pending) && pending.Pilot==null)
                    {
                        if(e.Payload[0]==(byte)Kind.Hello) Greet(e.Link,pending,e.Payload);
                        else { waiting.Remove(e.Link); link.Disconnect(e.Link,"Malformed greeting."); }
                        break;
                    }
                    if(!IsHost && e.Payload[0]==(byte)Kind.Refusal) { Refused(e.Payload); break; }
                    if(e.Payload[0]==(byte)Kind.Bye && e.Payload.Length==1)
                    {
                        if(!IsHost) { Fail("The host ended the session."); break; }
                        link.Disconnect(e.Link,"Left.");
                        if(!pilots.TryGetValue(e.Link,out int left)) break;
                        Epitaph(members[left],link.Traffic(e.Link),"Left.");
                        Release(e.Link,left);
                        Dropped(left);
                        break;
                    }
                    if(!IsHost && (!Active || Returning))
                    {
                        if(e.Payload[0]!=(byte)Kind.Welcome || !Welcomed(e.Payload)) Fail("The host sent something this build cannot read.");
                        break;
                    }
                    // A socket that has been let go may still have bytes queued.
                    if(!pilots.TryGetValue(e.Link,out int peer) || Receive(peer,e.Payload,e.At)) break;
                    string fault=$"Malformed {(e.Payload.Length>1 && e.Payload[0]==(byte)Kind.Replica ? SlotName(CrewMeter.Channels+e.Payload[1]) : ((Kind)e.Payload[0]).ToString())}.";
                    if(IsHost)
                    {
                        Epitaph(members[peer],link.Traffic(e.Link),fault);
                        link.Disconnect(e.Link,fault);
                        Release(e.Link,peer);
                        Dropped(peer);
                    }
                    else
                    {
                        Epitaph(members[0],link.Traffic(0),fault);
                        members.Clear();
                        Fail("The host sent something this build cannot read.");
                    }
                    break;
                case CrewEventKind.Disconnected:
                    if(pilots.TryGetValue(e.Link,out int gone)) Epitaph(members[gone],e.Traffic,e.Error);
                    if(IsHost)
                    {
                        waiting.Remove(e.Link);
                        if(!pilots.ContainsKey(e.Link)) break;
                        Release(e.Link,gone);
                        // Nobody has heard of a pilot who is not in the roster yet.
                        if(announced.Contains(gone)) Vacate(gone,Time.unscaledTimeAsDouble);
                        else Dropped(gone);
                    }
                    else if(Active) Interrupted(e.Error,Time.unscaledTimeAsDouble);
                    else
                    {
                        members.Clear();
                        Fail("The host closed the connection before answering.");
                    }
                    break;
                case CrewEventKind.Error:
                    if(Active && !IsHost) { Interrupted(e.Error,Time.unscaledTimeAsDouble); break; }
                    Fail(e.Error=="Connection refused"?"Connection refused. Check the host address and start hosting first.":
                        e.Error==CrewTransport.Declined?"The host runs a different build. Both pilots need the same download.":
                        e.Error??"Connection failed.");
                    break;
            }
        }

        void SyncRide()
        {
            if(coming!=null && Visiting) return;
            SyncFreight();
            int next=Visiting?Me.Aboard:-1;
            bool change=next!=riding;
            if(change)
            {
                // Two pilots can share a hull model without sharing a survey.
                game.ClearScan();
                display.Board(next<0?null:Find(next));
            }
            if(change && riding>=0) game.ReturnToShip(Me.Frame);
            if(next>=0) game.Ride(Find(next).Frame,change);
            if(change)
            {
                riding=next;
                if(MenuOpen) CloseMenu();
                game.CrewNotice(Visiting?"Aboard "+Find(next).Name+"'s ship.    F2   Return":"Back on your ship.");
            }
        }

        // Frame time is stamped when a frame begins, some way before this runs,
        // and a busy frame makes that gap tens of milliseconds. The smallest
        // recent gap is the true distance between the two clocks. Let it creep
        // up, and start over after a suspension.
        void PairClocks()
        {
            double gap=CrewTransport.Now-Time.unscaledTimeAsDouble;
            socketAhead=socketAhead==0 || gap+socketAhead>.5 ? -gap : Math.Max(socketAhead-.00002,-gap);
        }

        // Milliseconds a frame spent on the network lately, on the main thread.
        double work;
        internal double Work => work;

        internal void Tick()
        {
            if(link==null) return;
            double begun=CrewTransport.Now;
            try
            {
                PairClocks();
                if(Active) BinarySystem.Follow(sky,Time.unscaledTimeAsDouble);
                // Read what has come. A flood gets two milliseconds of a frame
                // and never less than a full round from a small crew.
                double full=CrewTransport.Now+.002;
                for(int n=0;link!=null && (n<64 || CrewTransport.Now<full) && link.TryRead(out var e);n++) Process(e);
                if(Connecting && Time.unscaledTime>deadline) Fail("Connection timed out. Check the host address.");
                if(!Active) return;
                double now=Time.unscaledTimeAsDouble;
                if(IsHost) KeepSeats(now);
                else Redial(now);
                if(!Active) return;
                if(!IsHost && !Returning && probe.Due(now)) AskTime();
                Expire(now);
                foreach(var member in members.Values) member.Meter.Tick(now);
                int late=-1;
                foreach(var entry in waiting) if(Time.unscaledTime>entry.Value.Deadline) late=entry.Key;
                if(late>=0)
                {
                    if(pilots.TryGetValue(late,out int number)) Release(late,number);
                    Refuse(late,CrewRefusal.Timeout);
                }
                Return();
                SyncRide();
                SettleShares();
                Remember();
                link?.Push();
                spent=CrewTransport.Now-begun;
            }
            catch(InvalidOperationException e)
            {
                Debug.LogWarning("Crew session ended. "+e.Message);
                Fail("Could not prepare the shared landing. Try a new session.");
            }
        }

        CrewShip parked;
        KestrelModel parkedSource;
        Place berth;
        Quaternion attitude;

        // Test switch. The place is the deck datum, like a landed CrewFrame.
        // No pilot, seat, manifest or network identity belongs to this hull.
        internal void ParkForCheck(int? hull,Place place=default)
        {
            parked?.Dispose();
            parked=null;
            if(parkedSource) UnityEngine.Object.Destroy(parkedSource.gameObject);
            parkedSource=null;
            if(hull==null) return;
            var type=ShipType.Find(hull.Value);
            if(!game.Model || type?.Model==null) throw new ArgumentException("Expected a modelled hull.");
            if(!OceanWorld.TryLand(place.World,place.East,place.North,out _,out var normal))
                throw new ArgumentException("Expected a landing site.");
            berth=place;
            attitude=Quaternion.FromToRotation(Vector3.up,normal);
            var model=game.Model;
            if(type!=model.Type)
            {
                model=parkedSource=KestrelModel.Load(model.transform.parent,type);
                model.gameObject.SetActive(false);
                if(model.Rig!=null && !model.Works) KestrelHelm.PrepareGlass(model);
            }
            parked=new CrewShip(game,model);
        }

        internal void PresentParked()
        {
            if(parked==null) return;
            var observer=Berth;
            if(observer.Orbit || observer.InTransfer || !CrewCoordinates.Relative(observer,berth,out var at,out var basis) ||
                (game.eyes.transform.position-at).sqrMagnitude>CrewInterest.Sight*CrewInterest.Sight)
                parked.Hide();
            else parked.Stand(at,basis*attitude);
        }

        internal void Present(float dt)
        {
            PresentParked();
            if(!Active) return;
            var sample=game.CaptureShip();
            Record(Me,sample);
            SettleWalkers();
            if(IsHost)
            {
                foreach(var p in Pilots)
                    if(p.Aboard!=p.Peer && Find(p.Aboard).Frame.Lost)
                    {
                        p.Aboard=p.Peer;
                        if(p==Me)
                        {
                            SyncRide();
                            Record(Me,game.CaptureShip());
                        }
                        urgent=rosterDue=true;
                    }
            }
            display.Tick(Pilots,Me,dt);
            double begun=CrewTransport.Now;
            Exchange(dt);
            work=CrewLimits.Learn(work,1000*(spent+CrewTransport.Now-begun),dt);
            display?.Crowd(dt);
        }
        double spent;

        void Exchange(float dt)
        {
            double now=Time.unscaledTimeAsDouble;
            if(now<due && !urgent) { PresentReplicas(dt,false); return; }
            // Count from when this was due, not from the frame that got to it.
            // Otherwise 15 a second becomes 12 at 36 frames a second.
            if(now>=due) due=due+SnapshotInterval>now ? due+SnapshotInterval : now+SnapshotInterval;
            urgent=false;
            foreach(var member in members.Values) member.Budget.Tick(now,link.Waiting(member.Socket),CrewLimits.Upload/members.Count);
            bool cargo=NewFreight();
            if(IsHost)
            {
                if(!front.Same(SharedWeather)) { rosterDue=true; foreach(var member in members.Values) member.Roster.Front=false; }
                rosterDue|=cargo;
                if(rosterDue) PublishRoster();
            }
            else if(cargo || rosterDue)
            {
                rosterDue=false;
                page.Write().Bits((byte)Kind.Cargo,8);
                CrewSeat.Cargo(page,ref Me.FreightLanded,ref Me.Freight);
                if(!page.Ok) throw new InvalidOperationException("Cargo outgrew its buffer.");
                Transmit(0,page.Written);
            }
            PublishFrames();
            PresentReplicas(dt,true);
            link?.Push();
        }

        void Fail(string reason)
        {
            bool connected=Active;
            Keep(true);
            Dispose();
            Status=reason;
            if(connected) game.EndCrew(reason);
            else MenuOpen=true;
        }

        public void Disconnect()
        {
            bool connected=Active;
            Keep(true);
            if(connected) Farewell();
            Dispose();
            if(connected) game.EndCrew("You left the crew.");
        }

        public void Dispose()
        {
            if(link!=null) Application.runInBackground=wasRunning;
            foreach(var member in members.Values) Epitaph(member,link.Traffic(member.Socket),"Session ended.");
            EndReplicas();
            if(!retired) link?.Dispose();
            retired=false;
            ParkForCheck(null);
            display?.Dispose();
            link=null;
            display=null;
            Me=null;
            riding=-1;
            IsHost=MenuOpen=false;
            waiting.Clear();
            members.Clear();
            pilots.Clear();
            known.Clear();
            unpaid.Clear();
            workProof.Clear();
            incomingShares.Clear();
            confirmations.Clear();
            announced.Clear();
            entries.Clear();
            interest.Clear();
            absent.Clear();
            slept.Clear();
            own=coming=null;
            looked=null;
            continuing=heard=false;
            lostAt=-1;
            calls=0;
            calling=false;
            rosterOpen=invited=false;
            asked.Clear();
            foreach(bool tie in straps.Values) if(tie) game.Straps.Return();
            straps.Clear();
            circuits.Clear();
            pendingCircuit=null;
            checkingCircuit=false;
            relays.Clear();
            frames=new();
            probe=new();
            issued=0;
            socketAhead=0;
            urgent=rosterDue=unfit=false;
            Pilots=Array.Empty<CrewPilot>();
            Status="";
        }
    }
}
