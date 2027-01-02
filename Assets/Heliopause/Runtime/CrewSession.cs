using static Heliopause.CrewHost;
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
    public sealed partial class CrewSession : IDisposable, CrewHost.Output, CrewHost.Landings
    {
        const string Prefs="Heliopause.Crew.";
        CrewHost core;
        readonly UTF8Encoding Utf8=new(false,true);
        readonly Expedition game;
        internal readonly FloraHistory Flora;
        internal FloraField LocalFlora => game?.weather?.GetComponent<FloraField>();
        readonly CrewWire wire=CrewWire.Writer(512),reader=new();
        readonly List<CrewSnapshots.Update> news=new();
        CrewProbe probe=new();
        CrewTransport link;
        CrewEvent? pendingWelcome;
        CrewDisplay display;
        internal CrewDisplay Display => display;
        bool wasRunning,unfit;
        float deadline,statusUntil;
        double socketAhead;
        int riding=-1;
        uint seed;
        string typedName,sentName;
        public string Name { get => Account.PilotName??typedName; set => typedName=value; }
        public string Address { get; set; }
        public int Port => 47835;
        public int LocalPeer => Me?.Peer??-1;
        internal int Endpoint => IsHost ? 0 : LocalPeer;
        public bool IsHost { get; private set; }
        // A listening host owns the session even when nobody flies here.
        public bool Active => IsHost || Me!=null;
        public bool Connecting => link!=null && !Active;
        public bool MenuOpen { get; private set; }
        string status="";
        public string Status
        {
            get => Active && Time.unscaledTime>statusUntil?"":status;
            private set { status=value; statusUntil=Time.unscaledTime+5; }
        }
        public CrewPilot[] Pilots { get => core.Pilots; private set => core.Pilots=value; }
        CrewPilot Find(int peer) => core.Find(peer);
        public CrewPilot Me { get; private set; }
        public bool Visiting => Me!=null && Me.Aboard!=LocalPeer;
        internal bool SeatBusy(Vector3 seat)
        {
            if(Me==null || !game.Model) return false;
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

        // Use the host's fitting and the pilot's ground address, even when
        // the two pilots arrived on different ships.
        bool BesideChair(CrewPilot pilot,out HomeSite site,out HomeFitting chair)
        {
            ref var f=ref pilot.Frame;
            chair=default;
            site=f.ChairSite==0?null:game?.Home?.Ledger.Find(f.ChairSite);
            if(site==null || pilot.Away || !f.Grounded || f.Spot.World!=site.Anchor.World ||
                !site.Fittings.TryGetValue(f.ChairId,out chair) || chair.Kind!=HomeKind.Chair) return false;
            var flat=site.Local(f.Spot.East,f.Spot.North);
            var feet=new Vector3(flat.x,(float)(f.Spot.Level-site.Anchor.Level),flat.y);
            return (feet-chair.Position).sqrMagnitude<=3.05f*3.05f;
        }

        // As in the lounge, the lower peer wins a simultaneous claim.
        readonly Dictionary<(ushort site,ushort fitting),int> occupiedChairs=new();
        internal bool ChairBusy(HomeSite site,HomeFitting chair,int claimant=int.MaxValue) =>
            Me!=null && occupiedChairs.TryGetValue((site.Id,chair.Id),out int occupant) && occupant<claimant;

        internal bool ChairPose(CrewPilot pilot,out Vector3 floor,out Quaternion facing)
        {
            floor=default;
            facing=default;
            if(!BesideChair(pilot,out var site,out var chair) ||
                game.Home.Of(site) is not HomeField.View view || !view.Root || !view.Awake ||
                ChairBusy(site,chair,pilot.Peer)) return false;
            floor=view.Root.TransformPoint(chair.Position);
            facing=view.Root.rotation*chair.Rotation;
            return true;
        }

        internal CrewSession(Expedition game)
        {
            this.game=game;
            Flora=game?.Flora ?? new FloraHistory();
            core=new CrewHost(this);
            if(game==null) return;
            Account.Resume();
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

        internal readonly CrewAccount Account=new();

        internal bool MegaOpen { get; private set; }

        internal void OpenMega()
        {
            MegaOpen=true;
            if(!Account.SignedIn) Account.Start();
        }

        internal void CloseMega()
        {
            MegaOpen=false;
            if(!Account.Starting) Account.Cancel();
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
            CloseMega();
            if(Connecting) Dispose();
            MenuOpen=false;
            game.CrewPointer(false);
        }
        public void Host() => Connect(true);
        public void Join() => Connect(false);

        internal void ClearSetupStatus()
        {
            if(!Active && !Connecting) Status="";
        }

        const string NoHost="No answer from the host.\nCheck the number and ask if the session has started.";
        const string WrongHostNumber="Wrong number for this computer.\nUse its home or private network address.";

        void Connect(bool host)
        {
            if(link!=null || !game.AtTitle) return;
            CloseMega();
            if(Account.PilotName==null) typedName=typedName?.Trim();
            Address=Address?.Trim();
            if(!ValidName(Name)) { Status="Use 1 to 20 letters, digits, spaces or hyphens."; return; }
            if(!IPAddress.TryParse(Address,out var ip) || !CrewTransport.IsPrivate(ip) || ip.ToString()!=Address)
            {
                Status=host?WrongHostNumber:"Wrong number.\nType the host’s number including all three dots.";
                return;
            }
            Status=host?"Opening session…":"Waiting for the host to answer…";
            wasRunning=Application.runInBackground;
            Application.runInBackground=true;
            deadline=Time.unscaledTime+JoinTimeout;
            link=new CrewTransport();
            if(host) link.Host(Address,Port);
            else link.Join(Address,Port);
        }

        Quest JoiningQuest()
        {
            if(game==null) return Quest.Iron;
            var pin=game.QuestPin;
            return game.Hull==ShipType.Swift && !game.QuestsHidden && !game.QuestDone(pin)
                ? CrewWelcome.StartingQuest(pin) : Quest.Iron;
        }

        void Begin(int number,int dock,double epoch,double lead,Vector2Int[] berths,bool schist)
        {
            // A first shared session is a new journey. One beside a solo flight follows
            // that flight, even when the crew resumes.
            if(IsHost) core.Creative=OwnHomes ? coming?.Creative==true : Journey.Creative==true;
            expectedSeed=null;
            rejoinUntil=0;
            var self=NewPilot(number,dock,Name);
            self.Frame=game.DepartWithCrew(seed,dock,epoch,(float)(epoch+lead),berths,IsHost ? coming?.Port : null,
                schist,IsHost && coming==null && !core.Creative);
            self.Frame.Deck=number;
            self.Heard=true;
            Reclaim();
            sky.Start(epoch,Time.unscaledTimeAsDouble);
            weatherLead=IsHost ? game.weather.Airflow.Seconds-epoch : lead;
            Me=self;
            Me.Ship=game.Hull.Id;
            Pilots=new[]{self};
            display=new CrewDisplay(game);
            game.Home.Ledger.Creative=core.Creative;
            StartReplicas();
            game.EquipCrew(coming==null);
            // The solo homes come along, and so does what their pilot has done.
            game.BeginQuests(coming??(IsHost && !OwnHomes && !core.Creative ? Journey.Shared : null));
            ChangingHomes=null;
            if(IsHost) SetParked(coming?.Parked);
            core.Survey();
            PlayerPrefs.SetString(Prefs+"Name",typedName);
            PlayerPrefs.Save();
            Status=IsHost?"Share this address with trusted pilots.":"Connected to "+Address;
            CloseMenu();
            game.CrewNotice((IsHost?"Hosting on "+Address:"Joined "+Address)+"     F2   Crew");
            core.urgent=core.rosterDue=true;
        }

        // Metres to the ship of this pilot, by the rule of the label below.
        internal float Metres(CrewPilot pilot)
        {
            var here=Me==null?null:Find(Me.Aboard);
            if(here==null || pilot?.Heard!=true || here.Frame.InTransfer || pilot.Frame.InTransfer || here.Frame.World!=pilot.Frame.World) return float.PositiveInfinity;
            return pilot.Aboard==here.Peer?0:CrewCoordinates.Distance(here.Frame,pilot.Frame);
        }

        public string DistanceLabel(CrewPilot pilot)
        {
            if(Me==null || pilot==null) return "";
            var here=Find(Me.Aboard);
            if(here==null || !pilot.Heard) return "";
            if(here.Frame.InTransfer || pilot.Frame.InTransfer) return "In transit";
            if(here.Frame.World!=pilot.Frame.World) return OceanWorld.Name(pilot.Frame.World);
            float metres=CrewCoordinates.Distance(here.Frame,pilot.Frame);
            return metres>=1000?(metres/1000).ToString("0.0")+" km":metres.ToString("0")+" m";
        }

        bool Driving(int peer) => Get<CrewTrikes>()?.Riding(peer)==true;
        public bool Can(CrewAction action,int peer) => Judge(LocalPeer,action,peer)==CrewAnswer.Done;
        CrewAnswer Judge(int sender,CrewAction action,int peer) => !Active ? CrewAnswer.Gone :
            core.Judge(sender,action,peer,action==CrewAction.Board && Driving(sender));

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
            if(action==CrewAction.Board && notes!=null) own=Journey.CrewPortrait(game,seed,IsHost,own);
            Ask(new CrewRequest { What=CrewAsk.Party,Ship=LocalPeer,Action=action,Target=peer });
        }

        CrewAnswer Apply(int sender,CrewAction action,int target)
        {
            var answer=core.Apply(sender,action,target,action==CrewAction.Board && Driving(sender));
            if(answer!=CrewAnswer.Done) return answer;
            if(action==CrewAction.Invite && target==LocalPeer) Invited(sender);
            if(sender==LocalPeer || action==CrewAction.Accept || action==CrewAction.Decline) Status="";
            SyncRide();
            return answer;
        }

        void Invited(int peer)
        {
            var inviter=Find(peer);
            if(inviter==null) return;
            Status=inviter.Name+" invited you.";
            game.CrewNotice(Status+"     F2   Crew");
        }

        readonly BinarySystem.CrewClock sky=new();

        int CrewHost.Output.Backlog(int socket) => link.Waiting(socket);
        void CrewHost.Output.Send(int socket,ReadOnlySpan<byte> bytes) => link.Send(socket,bytes);

        // A notice for everyone who comes or goes. In a crowd one now and then,
        // or nothing else could be read there. The chat counts them all.
        const int FewPilots=8;
        const double CrowdNotice=20;
        double noticeAt;
        void Passing(string hint="")
        {
            double now=Time.unscaledTimeAsDouble;
            if(Me==null || Pilots.Length>FewPilots && now<noticeAt) return;
            noticeAt=now+CrowdNotice;
            game.CrewNotice(Status+hint);
        }

        void CrewHost.Output.Arrived(CrewPilot pilot,bool resumed)
        {
            ResumeSettlement(pilot.Peer);
            if(resumed) arriving.Remove(pilot.Peer);
            arriving.Add(pilot.Peer);
            Status=pilot.Name+(resumed?" is back.":" joined.");
            Passing(resumed?"":"     F2   Crew");
        }

        // A reserved seat can come back, but its hands cannot hold the
        // workshop up. The ledger keeps the last spot and publishes the drop.
        void ReleasePlug(int peer)
        {
            var ledger=game?.Home.Ledger??Homes.Ledger;
            if(ledger==null) return;
            foreach(var site in ledger.Sites)
                if(site.Cable.Carrier==peer) ledger.Release(site,CableEnd.Left);
        }

        void CrewHost.Output.Interrupted(CrewPilot pilot)
        {
            arriving.Remove(pilot.Peer);
            ReleasePlug(pilot.Peer);
            Orphan(pilot.Peer);
            Status=pilot.Name+" lost the connection.";
            Passing();
        }

        void CrewHost.Output.Leaving(int peer)
        {
            ReleasePlug(peer);
            circuits.Remove(peer);
            releases.Remove(peer);
            Departed(peer);
        }

        void CrewHost.Output.Departed(CrewPilot pilot)
        {
            Orphan(pilot.Peer);
            Status=pilot.Name+" disconnected.";
            Passing();
        }

        void Transmit(int peer,ReadOnlySpan<byte> bytes)
        {
            if(core.members.TryGetValue(peer,out var member)) Transmit(member,bytes);
        }

        void Transmit(Member member,ReadOnlySpan<byte> bytes)
        {
            // Nothing before the host has said that it still knows us.
            if(Returning) return;
            core.Transmit(member,bytes);
        }

        // Everything that moves. The host speaks for every pilot, a guest only
        // for itself, and nobody is told about their own ship.
        void PublishFrames()
        {
            double now=BinarySystem.Time;
            core.Survey();
            if(Returning) return;
            if(IsHost) core.PublishFrames(now);
            else
            {
                core.frames.Observe(LocalPeer,Me.Frame,now);
                foreach(var entry in core.members)
                {
                    var member=entry.Value;
                    var bytes=core.frames.Write(member.Frames,now,(byte)Kind.Snapshot,entry.Key,null,member.Budget.Room);
                    if(bytes.Length!=0) Transmit(member,bytes);
                }
            }
            if(core.frames.Unfit!=0 && !unfit)
            {
                unfit=true;
                Debug.LogWarning("A crew pose was outside its range and was not sent.");
            }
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

        bool ReadFrames(int peer,byte[] bytes)
        {
            var member=core.members[peer];
            CrewPilot joining=null;
            if(IsHost && !core.ReadyForFrames(member.Socket,out joining)) return false;
            var result=core.frames.Read(member.Frames,bytes,id => !IsHost ? Find(id) : id==peer ? joining??Find(id) : null,news);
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
                if(IsHost && joining==null && (update.Parts&(1<<(int)CrewFrame.Part.Hull))!=0)
                    Get<CrewSatellites>()?.Flight(pilot);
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
            if(joining!=null && news.Count!=0) core.Enter(member.Socket,joining,SharedWeather,LandingSite.Berths);
            return true;
        }

        // Walkers outside have an address. Work out where that is from the
        // deck they belong to, which may have moved under its own weight.
        void SettleWalkers()
        {
            occupiedChairs.Clear();
            foreach(var pilot in Pilots)
            {
                if(pilot!=Me) Settle(pilot);
                if(!BesideChair(pilot,out var site,out var chair)) continue;
                var key=(site.Id,chair.Id);
                if(!occupiedChairs.TryGetValue(key,out int occupant) || pilot.Peer<occupant)
                    occupiedChairs[key]=pilot.Peer;
            }
        }

        void Settle(CrewPilot pilot)
        {
            if(pilot.Frame.Grounded && Find(pilot.Aboard) is CrewPilot deck) pilot.Frame.Settle(deck.Frame);
        }

        // False only for bytes that break the format or the contract. That
        // ends the link. Honest disagreement is counted and dropped.
        bool Receive(int peer,byte[] bytes,double at)
        {
            var member=core.members[peer];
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
                case Kind.Cargo when IsHost: return core.ReadCargo(member,pilot,bytes);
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
                    var answer=request.Ship!=LocalPeer || request.What is CrewAsk.Party or CrewAsk.Satellite ? CrewAnswer.Unfit :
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
            var member=core.members[peer];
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

        static string SlotName(int slot) => slot<CrewMeter.Channels ? ((Kind)slot).ToString() :
            slot-CrewMeter.Channels<Contract.Length ? Contract[slot-CrewMeter.Channels].Name : slot.ToString();

        // One line per closed link, for a bug report. Totals and a reason
        // only. Never a name, an address or a secret.
        void Epitaph(Member member,in CrewTraffic t,string reason) =>
            Debug.Log(FormattableString.Invariant($"Crew link closed. {reason} In {t.BytesIn} B {t.FramesIn} frames, out {t.BytesOut} B {t.FramesOut} frames, backlog {t.Backlog} B, trip {member.Trip*1000:F1} ms, ignored {member.Meter.Ignored}, refused {member.Meter.Refused}, withheld {member.Meter.Withheld}, unfit {core.frames.Unfit}. Bytes in/count/out/count:{member.Meter.Report(SlotName)}"));

        internal string LinkLabel(int peer) => core.members.TryGetValue(peer,out var member) ?
            $"{member.Trip*1000:0} ms   {member.Meter.KilobytesPerSecond:0.0} KB/s" : "";
        internal string TrafficReport(int peer) => core.members.TryGetValue(peer,out var member) ?
            member.Meter.Report(SlotName) : "";
        internal double Trip(int peer) => core.members.TryGetValue(peer,out var member) ? member.Trip : 0;

        // Checks give their copy a fixed one here.
        static uint FreshSeed() => unchecked((uint)Guid.NewGuid().GetHashCode());

        void Process(CrewEvent e)
        {
            switch(e.Kind)
            {
                case CrewEventKind.Listening:
                    IsHost=true;
                    if(game==null) OpenServer(); else Open();
                    break;
                case CrewEventKind.Connected:
                    if(IsHost) core.Connected(e.Link,Time.unscaledTimeAsDouble);
                    else
                    {
                        core.members.Add(0,new Member(0));
                        core.pilots.Add(0,0);
                        // The host may be loading. It has heard us now.
                        if(Returning) tryAt=Time.unscaledTimeAsDouble+8;
                        Knock();
                    }
                    break;
                case CrewEventKind.Data:
                    if(IsHost && core.AwaitingHello(e.Link))
                    {
                        core.Greet(e.Link,e.Payload,Instruments.BuildNumber,Protocol,work,CrewLimits.Upload,
                            seed,BinarySystem.Time,weatherLead,this,JoiningQuest(),Time.unscaledTimeAsDouble);
                        break;
                    }
                    if(!IsHost && e.Payload[0]==(byte)Kind.Refusal) { Refused(e.Payload); break; }
                    if(!IsHost && Active && e.Payload[0]==(byte)Kind.ChangeShip && e.Payload.Length==1)
                    {
                        SettleOre();
                        if(Keep(true,final:true)) ReloadCrew(game.Hull,seed,false);
                        else Fail("Could not save before the host changed ships.");
                        break;
                    }
                    if(e.Payload[0]==(byte)Kind.Bye && e.Payload.Length==1)
                    {
                        if(!IsHost) { Fail("The host ended the session."); break; }
                        link.Disconnect(e.Link,"Left.");
                        if(!core.pilots.TryGetValue(e.Link,out int left)) break;
                        Epitaph(core.members[left],link.Traffic(e.Link),"Left.");
                        Get<CrewTerrain>()?.Leaving(left);
                        core.Disconnect(e.Link,Time.unscaledTimeAsDouble,false);
                        break;
                    }
                    if(!IsHost && (!Active || Returning))
                    {
                        if(e.Payload[0]!=(byte)Kind.Welcome || !Welcomed(e.Payload)) Fail("The host sent something this build cannot read.");
                        break;
                    }
                    // A socket that has been let go may still have bytes queued.
                    if(!core.pilots.TryGetValue(e.Link,out int peer) || Receive(peer,e.Payload,e.At)) break;
                    string fault=$"Malformed {(e.Payload.Length>1 && e.Payload[0]==(byte)Kind.Replica ? SlotName(CrewMeter.Channels+e.Payload[1]) : ((Kind)e.Payload[0]).ToString())}.";
                    if(IsHost)
                    {
                        Epitaph(core.members[peer],link.Traffic(e.Link),fault);
                        link.Disconnect(e.Link,fault);
                        core.Disconnect(e.Link,Time.unscaledTimeAsDouble,false);
                    }
                    else
                    {
                        Epitaph(core.members[0],link.Traffic(0),fault);
                        core.members.Clear();
                        Fail("The host sent something this build cannot read.");
                    }
                    break;
                case CrewEventKind.Disconnected:
                    if(core.pilots.TryGetValue(e.Link,out int gone)) Epitaph(core.members[gone],e.Traffic,e.Error);
                    if(IsHost) core.Disconnect(e.Link,Time.unscaledTimeAsDouble,true);
                    else if(Active) Interrupted(e.Error,Time.unscaledTimeAsDouble);
                    else
                    {
                        core.members.Clear();
                        Fail("The connection closed before the host answered.\nAsk if the host is still in flight, then try again.");
                    }
                    break;
                case CrewEventKind.Error:
                    if(Active && !IsHost) { Interrupted(e.Error,Time.unscaledTimeAsDouble); break; }
                    if(e.Error=="Connection refused" && Time.unscaledTime<rejoinUntil)
                    {
                        link.Dispose();
                        link=new CrewTransport();
                        retryJoin=Time.unscaledTime+1;
                        break;
                    }
                    Fail(e.Error==CrewTransport.InvalidBind?WrongHostNumber:
                        link.OpeningHost?e.Error??"Could not start hosting.":
                        e.Error==CrewTransport.Declined?"Different game versions.\nBoth players need the same download.":NoHost);
                    break;
            }
        }

        void SyncRide()
        {
            if(Me==null || coming!=null && Visiting) return;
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
                game.CrewNotice(Visiting?"Aboard "+Find(next).Name+"'s ship.    F2   Crew > Return to my ship":"Back on your ship.");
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
                if(retryJoin>0 && Time.unscaledTime>=retryJoin)
                {
                    retryJoin=0;
                    link.Join(Address,Port);
                }
                if(GroundAccounts?.Trail is { } trail)
                {
                    trail.Commit();
                    if(trail.Broken) { Fail("Flight not saved"); return; }
                }
                PairClocks();
                if(Active) BinarySystem.Follow(sky,Time.unscaledTimeAsDouble);
                if(pendingWelcome is CrewEvent welcome)
                {
                    pendingWelcome=null;
                    Process(welcome);
                }
                // Read what has come. A flood gets two milliseconds of a frame
                // and never less than a full round from a small crew.
                double full=CrewTransport.Now+.002;
                for(int n=0;link!=null && (n<64 || CrewTransport.Now<full) && link.TryRead(out var e);n++)
                {
                    // Let the title paint the answer before synchronous world setup.
                    // Keep later packets queued behind the welcome until next frame.
                    if(Connecting && !link.OpeningHost && e.Kind==CrewEventKind.Data && e.Payload[0]==(byte)Kind.Welcome)
                    {
                        Status="Joining your crew…";
                        pendingWelcome=e;
                        return;
                    }
                    Process(e);
                }
                if(Connecting && Time.unscaledTime>deadline) Fail(link.OpeningHost?"Could not start hosting.":NoHost);
                if(!Active) return;
                double now=Time.unscaledTimeAsDouble;
                if(IsHost) core.Tick(now);
                else Redial(now);
                if(!Active) return;
                if(!IsHost && !Returning && probe.Due(now)) AskTime();
                Expire(now);
                foreach(var member in core.members.Values) member.Meter.Tick(now);
                if(Me!=null)
                {
                    Return();
                    if(!Active) return;
                    SyncRide();
                    SettleShares();
                    Remember();
                }
                link?.Push();
                spent=CrewTransport.Now-begun;
            }
            catch(InvalidOperationException e)
            {
                Debug.LogWarning("Crew session ended. "+e.Message);
                Fail("Could not prepare the shared landing. Try a new session.");
            }
        }

        internal void Present(float dt)
        {
            if(game!=null) PresentParked();
            if(!Active)
            {
                // Ships of his own that stand parked.
                if(game!=null) game.Hulls?.Draw(game.eyes);
                return;
            }
            if(Me!=null) Record(Me,game.CaptureShip());
            SettleWalkers();
            if(IsHost)
            {
                int? aboard=Me?.Aboard;
                core.ReturnFromLostShips();
                if(aboard!=Me?.Aboard)
                {
                    SyncRide();
                    Record(Me,game.CaptureShip());
                }
            }
            display?.Tick(Pilots,Me,dt);
            double begun=CrewTransport.Now;
            Exchange(dt);
            work=CrewLimits.Learn(work,1000*(spent+CrewTransport.Now-begun),dt);
            display?.Crowd(dt);
            if(game!=null) game.Hulls?.Draw(game.eyes);
        }
        double spent;

        void Exchange(float dt)
        {
            double now=Time.unscaledTimeAsDouble;
            if(!core.Due(now,CrewLimits.Upload,IsHost)) { PresentReplicas(dt,false); return; }
            bool publish=core.PublishChannels;
            bool cargo=publish && Me!=null && NewFreight();
            // An optional sign-in can finish after the greeting. Publish the
            // change through the reliable roster path without delaying play.
            if(IsHost && publish)
            {
                if(Me!=null && Me.Name!=Name && ValidName(Name))
                {
                    Me.Name=Name;
                    core.rosterDue=true;
                }
                core.ExchangeRoster(cargo,SharedWeather,LandingSite.Berths);
            }
            else if(!IsHost && (cargo || core.rosterDue || sentName!=Name && ValidName(Name))) SendCargo();
            PublishFrames();
            PresentReplicas(dt,publish,sendFacts:IsHost);
            link?.Push();
        }

        void SendCargo()
        {
            core.rosterDue=false;
            page.Write().Bits((byte)Kind.Cargo,8);
            CrewSeat.Cargo(page,ref Me.FreightLanded,ref Me.Freight);
            if(sentName!=Name && ValidName(Name))
            {
                sentName=Name;
                page.Text(ref sentName,80);
            }
            if(!page.Ok) throw new InvalidOperationException("Cargo outgrew its buffer.");
            Transmit(0,page.Written);
        }

        void Fail(string reason)
        {
            bool connected=Me!=null;
            bool reconnect=connected && Returning && !game.Boarding;
            if(connected) { SettleOre(); Keep(true,final:true); }
            Dispose();
            Status=reason;
            if(reconnect)
            {
                failedReturn=(Address,reason);
                game.ReloadCrew(Fleet.Starter,FreshSeed());
            }
            else if(connected) game.EndCrew(reason);
            else MenuOpen=true;
        }

        public void Disconnect()
        {
            bool connected=Me!=null;
            FarewellAndSave();
            Dispose();
            if(connected) game.EndCrew("You left the crew.");
        }

        public void Dispose()
        {
            CloseMega();
            if(link!=null) Application.runInBackground=wasRunning;
            foreach(var member in core.members.Values) Epitaph(member,link.Traffic(member.Socket),"Session ended.");
            EndReplicas();
            if(!retired) link?.Dispose();
            retired=false;
            ClearParked();
            display?.Dispose();
            link=null;
            pendingWelcome=null;
            display=null;
            Me=null;
            riding=-1;
            IsHost=MenuOpen=false;
            core=new CrewHost(this);
            unpaid.Clear();
            workProof.Clear();
            incomingShares.Clear();
            confirmations.Clear();
            if(previousGravity.HasValue) BinarySystem.GravityRevision=previousGravity.Value;
            previousGravity=null;
            own=coming=null;
            looked=null;
            continuing=heard=false;
            expectedSeed=null;
            ChangingHomes=null;
            retryJoin=rejoinUntil=0;
            lostAt=-1;
            calls=0;
            calling=false;
            rosterOpen=invited=false;
            asked.Clear();
            foreach(bool tie in straps.Values) if(tie) game.Straps.Return();
            straps.Clear();
            releases.Clear();
            deployed.Clear();
            pendingRelease=null;
            circuits.Clear();
            pendingCircuit=null;
            checkingCircuit=false;
            relays.Clear();
            probe=new();
            socketAhead=0;
            unfit=false;
            Status="";
        }
    }
}
