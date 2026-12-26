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
        enum Kind { Hello=1, Welcome, Pose, Roster, Action, Hatch, Refused, Handle, Share, Gate, Bay, Cargo, Wet, Fixture, Fitting, Circuit }
        [Serializable]
        sealed class Packet
        {
            public Kind Kind;
            public string Version, Name, Identity;
            public int Peer, Dock, Aboard;
            public uint Seed;
            public double Epoch;
            public CrewWeather Weather;
            public CrewAction Action;
            public CrewFrame Frame;
            public bool Sounder, FreightLanded, Open;
            public string Fixture;
            public byte Plumbing;
            public Vector3 Eye;
            public Shipment[] Freight;
            public int Focus, Slot, Revision, Amount;
            public string FreightId;
            public FreightAction Handling;
            public CrewPilot[] Pilots;
        }
        sealed class Admission
        {
            public float Deadline;
            public CrewPilot Pilot;
        }

        readonly Expedition game;
        readonly Dictionary<int,Admission> waiting=new();
        CrewTransport link;
        CrewDisplay display;
        string identity;
        bool wasRunning;
        float deadline,sendAt,statusUntil;
        int riding=-1;
        uint seed;
        public string Name { get; set; }
        public string Address { get; set; }
        public int Port => 47835;
        public int LocalPeer => Me?.Peer??link?.LocalPeer??-1;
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
        public CrewPilot[] Pilots { get; private set; }=Array.Empty<CrewPilot>();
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
            identity=PlayerPrefs.GetString(Prefs+"Identity","");
            if(!ValidIdentity(identity)) identity=Guid.NewGuid().ToString("N");
            Name=PlayerPrefs.GetString(Prefs+"Name","Pilot "+identity.Substring(0,4).ToUpperInvariant());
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

        static bool ValidIdentity(string s) => s?.Length==32 && Guid.TryParseExact(s,"N",out var id) && id!=Guid.Empty;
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

        static CrewPilot NewPilot(int peer,int dock,string name,string id) =>
            new() { Peer=peer,Leader=peer,Aboard=peer,Dock=dock,Name=name,Identity=id };

        void Begin(int dock,double epoch,float weather)
        {
            var self=NewPilot(LocalPeer,dock,Name,identity);
            self.Frame=game.DepartWithCrew(seed,dock,epoch,weather);
            sky.Start(epoch,Time.unscaledTimeAsDouble);
            departure=game.weather.Airflow.Seconds;
            weatherOffset=departure-Time.unscaledTimeAsDouble;
            Me=self;
            Me.Sounder=game.Model && game.Model.IsSounder;
            Pilots=new[]{self};
            display=new CrewDisplay(game);
            StartReplicas();
            PlayerPrefs.SetString(Prefs+"Identity",identity);
            PlayerPrefs.SetString(Prefs+"Name",Name);
            PlayerPrefs.Save();
            Status=IsHost?"Share this address with trusted pilots.":"Connected to "+Address;
            CloseMenu();
            game.CrewNotice((IsHost?"Hosting on "+Address:"Joined "+Address)+"     F2   Crew");
            sendAt=0;
        }

        CrewPilot Find(int peer)
        {
            foreach(var p in Pilots) if(p.Peer==peer) return p;
            return null;
        }

        public string DistanceLabel(CrewPilot pilot)
        {
            if(!Active || pilot==null) return "";
            var here=Find(Me.Aboard);
            if(here==null) return "";
            if(here.Frame.InTransfer || pilot.Frame.InTransfer) return "In transit";
            if(here.Frame.World!=pilot.Frame.World) return OceanWorld.Name(pilot.Frame.World);
            float metres=CrewCoordinates.Distance(here.Frame,pilot.Frame);
            return metres>=1000?(metres/1000).ToString("0.0")+" km":metres.ToString("0")+" m";
        }

        bool CanLeaveTrike(int peer) => peer==LocalPeer ? game.Trike?.Docked!=false : Get<CrewTrikes>()?.Away(peer)!=true;
        public bool Can(CrewAction action,int peer) => Active && (action!=CrewAction.Board || CanLeaveTrike(LocalPeer)) &&
            CrewParty.Can(Pilots,LocalPeer,action,peer);
        public void Act(CrewAction action,int peer)
        {
            if(action==CrewAction.Board && !CanLeaveTrike(LocalPeer)) { Status="Stow your trike before boarding."; return; }
            if(!Can(action,peer)) { Status="Check the party and landing distance."; return; }
            if(action==CrewAction.Hatch) { RequestControl(Kind.Hatch); return; }
            if(IsHost) Apply(LocalPeer,action,peer);
            else Send(0,new Packet { Kind=Kind.Action,Action=action,Peer=peer });
        }

        void Apply(int sender,CrewAction action,int target)
        {
            if(action==CrewAction.Board && !CanLeaveTrike(sender) || !CrewParty.Apply(Pilots,sender,action,target))
            {
                if(sender!=0) Send(sender,new Packet { Kind=Kind.Refused });
                return;
            }
            if(action==CrewAction.Board)
            {
                // Suppress the old ship-relative pose until the first sample
                // in the destination cabin arrives.
                var passenger=Find(sender);
                passenger.Frame.Feet=Expedition.Aisle(Find(target).Frame.Feet);
                passenger.Frame.Facing=Quaternion.identity;
                passenger.Frame.Seated=passenger.Frame.Outside=passenger.Frame.Crouched=false;
                passenger.Frame.Walking=Vector3.zero;
            }
            if(action==CrewAction.Invite && target==0) Invited(sender);
            if(sender==0 || action==CrewAction.Accept || action==CrewAction.Decline) Status="";
            sendAt=0;
            SyncRide();
        }

        void Invited(int peer)
        {
            var inviter=Find(peer);
            if(inviter==null) return;
            Status=inviter.Name+" invited you.";
            game.CrewNotice(Status+"     F2   Crew");
        }

        // Relays need the same clock as scheduled rosters. A default packet
        // would reset the captain's weather when a guest used a control.
        readonly BinarySystem.CrewClock sky=new();
        Packet CurrentRoster() => new() { Kind=Kind.Roster,Epoch=BinarySystem.Time,Pilots=Pilots,Weather=SharedWeather };
        byte[] Encode(Packet p) => Utf8.GetBytes(JsonUtility.ToJson(p));
        void Send(int peer,Packet p) => link.Send(peer,Encode(p));

        bool Admit(int peer,Packet p)
        {
            if(!waiting.TryGetValue(peer,out var pending) || pending.Pilot!=null ||
               p.Version!=Instruments.BuildNumber || !ValidIdentity(p.Identity) || !ValidName(p.Name)) return false;
            int mask=0;
            foreach(var pilot in Pilots)
            {
                if(string.Equals(pilot.Identity,p.Identity,StringComparison.OrdinalIgnoreCase)) return false;
                mask|=1<<pilot.Dock;
            }
            foreach(var other in waiting.Values)
            {
                if(other.Pilot==null) continue;
                if(string.Equals(other.Pilot.Identity,p.Identity,StringComparison.OrdinalIgnoreCase)) return false;
                mask|=1<<other.Pilot.Dock;
            }
            int dock=1;
            while(dock<CrewCoordinates.Capacity && (mask & (1<<dock))!=0) dock++;
            if(dock>=CrewCoordinates.Capacity) return false;
            pending.Pilot=NewPilot(peer,dock,p.Name,p.Identity);
            pending.Pilot.Sounder=p.Sounder;
            Send(peer,new Packet { Kind=Kind.Welcome,Seed=seed,Peer=peer,Dock=dock,
                Version=Instruments.BuildNumber,Epoch=BinarySystem.Time,Weather=SharedWeather });
            return true;
        }

        // When visiting, the suit moves in the captain's local space. The
        // parked ship keeps its home coordinates for the entire visit.
        static void Record(CrewPilot pilot,in CrewFrame f)
        {
            if(pilot.Aboard==pilot.Peer) { pilot.Frame=f; return; }
            ref var body=ref pilot.Frame;
            body.Feet=f.Feet;
            body.Facing=f.Facing;
            body.Pitch=f.Pitch;
            body.Walking=f.Walking;
            body.Seated=f.Seated && !f.Outside && Kestrel.Active &&
                KestrelLounge.Contains(f.Feet);
            body.Outside=f.Outside;
            body.Crouched=f.Crouched;
        }

        bool HostReceive(int peer,Packet p)
        {
            if(p.Kind==Kind.Hello) return Admit(peer,p);
            var pilot=Find(peer);
            if(p.Kind==Kind.Action && pilot!=null)
            {
                if(p.Action==CrewAction.Hatch) return false;
                Apply(peer,p.Action,p.Peer);
                return true;
            }
            if(pilot!=null && IsControl(p.Kind)) return Access(pilot,p);
            if(pilot!=null && p.Kind==Kind.Handle) return Handle(pilot,p);
            if(pilot!=null && p.Kind==Kind.Share) return RelayShare(pilot,p);
            if(p.Kind!=Kind.Pose || !CrewFrame.Valid(p.Frame)) return false;
            if(pilot==null)
            {
                if(!waiting.TryGetValue(peer,out var pending) || pending.Pilot==null ||
                    p.Aboard!=peer || p.Frame.World!=0) return false;
                pilot=pending.Pilot;
                // No unvalidated pilot may enter the next published roster.
                if(!ReadFreight(pilot,p.Freight,p.Focus,p.FreightLanded)) return false;
                waiting.Remove(peer);
                var roster=Pilots;
                Array.Resize(ref roster,roster.Length+1);
                roster[roster.Length-1]=pilot;
                Pilots=roster;
                arriving.Add(peer);
                Status=pilot.Name+" joined.";
                game.CrewNotice(Status+"     F2   Crew");
                sendAt=0;
            }
            // Ignore the last pose sent before a boarding acknowledgement.
            else if(p.Aboard!=pilot.Aboard) return true;
            else if(pilot.Aboard==peer && !ReadFreight(pilot,p.Freight,p.Focus,p.FreightLanded)) return false;
            Record(pilot,p.Frame);
            return true;
        }

        bool Roster(CrewPilot[] list)
        {
            if(list==null || list.Length<2 || list.Length>CrewCoordinates.Capacity) return false;
            CrewPilot self=null;
            int docks=0;
            foreach(var p in list)
            {
                if(p==null || !ValidName(p.Name) || !ValidIdentity(p.Identity) ||
                    p.Peer<0 || (uint)p.Dock>=CrewCoordinates.Capacity || (docks & (1<<p.Dock))!=0 ||
                    !CrewFrame.Valid(p.Frame)) return false;
                docks|=1<<p.Dock;
                foreach(var other in list)
                    if(other!=null && other!=p && other.Peer==p.Peer) return false;
                var previous=Find(p.Peer);
                if(previous!=null && (previous.Identity!=p.Identity || previous.Sounder!=p.Sounder)) return false;
                if(previous!=null)
                {
                    p.Worked=previous.Worked;
                    p.Assisting=previous.Assisting;
                    p.Mirror=previous.Mirror;
                }
                if(!ReadFreight(p,p.Freight,p.Focus,p.FreightLanded)) return false;
                if(p.Peer==LocalPeer) self=p;
            }
            if(self==null || self.Identity!=identity || list[0].Peer!=0) return false;
            int oldInvite=Me.InvitedBy;
            self.Frame=Me.Frame;
            var previousPilots=Pilots;
            Pilots=list;
            Me=self;
            if(Find(Me.Aboard)==null || Find(Me.Leader)==null) return false;
            foreach(var old in previousPilots)
                if(Find(old.Peer)==null) Departed(old.Peer);
            if(Me.InvitedBy!=oldInvite)
            {
                if(Me.InvitedBy>=0) Invited(Me.InvitedBy);
                else Status="";
            }
            return true;
        }

        bool Receive(int peer,byte[] bytes)
        {
            if(bytes==null || bytes.Length==0) return false;
            if(bytes[0]==ReplicaTag) return ReceiveReplica(peer,bytes);
            if(bytes.Length>(IsHost?6144:24576)) return false;
            Packet p;
            try { p=JsonUtility.FromJson<Packet>(Utf8.GetString(bytes)); }
            catch(ArgumentException) { return false; }
            if(p==null) return false;
            if(IsHost) return HostReceive(peer,p);
            if(!Active)
            {
                if(p.Kind!=Kind.Welcome || p.Peer!=LocalPeer || p.Version!=Instruments.BuildNumber ||
                   p.Dock<=0 || p.Dock>=CrewCoordinates.Capacity || !(p.Epoch is >=0 and <=1e10) ||
                   !p.Weather.Valid()) return false;
                seed=p.Seed;
                Begin(p.Dock,p.Epoch,p.Weather.Seconds);
                FollowWeather(p.Weather);
                return true;
            }
            if(p.Kind==Kind.Roster)
            {
                if(!p.Weather.Valid() || p.Weather.Departure!=departure || !Roster(p.Pilots) ||
                    !sky.Observe(p.Epoch,Time.unscaledTimeAsDouble)) return false;
                FollowWeather(p.Weather);
                return true;
            }
            if(IsControl(p.Kind)) return Access(Find(p.Peer),p);
            if(p.Kind==Kind.Handle) return Handle(Find(p.Peer),p);
            if(p.Kind==Kind.Share) return ReceiveShare(p);
            if(p.Kind==Kind.Refused) { Status="Crew changed. Check distance and party."; return true; }
            return false;
        }

        void Dropped(int peer)
        {
            waiting.Remove(peer);
            var pilot=Find(peer);
            if(pilot==null) return;
            CrewParty.Depart(Pilots,peer);
            Departed(peer);
            Pilots=Array.FindAll(Pilots,p=>p!=pilot);
            Status=pilot.Name+" disconnected.";
            game.CrewNotice(Status);
            sendAt=0;
        }

        void Process(CrewEvent e)
        {
            switch(e.Kind)
            {
                case CrewEventKind.Listening:
                    seed=unchecked((uint)Guid.NewGuid().GetHashCode());
                    Begin(0,0,0);
                    break;
                case CrewEventKind.Connected:
                    if(IsHost) waiting[e.Peer]=new Admission { Deadline=Time.unscaledTime+JoinTimeout };
                    else Send(0,new Packet { Kind=Kind.Hello,Name=Name,Identity=identity,
                        Sounder=game.Model && game.Model.IsSounder,Version=Instruments.BuildNumber });
                    break;
                case CrewEventKind.Data:
                    if(IsHost && !waiting.ContainsKey(e.Peer) && Find(e.Peer)==null) break;
                    if(Receive(e.Peer,e.Payload)) break;
                    if(IsHost) { Dropped(e.Peer); link.Disconnect(e.Peer); }
                    else Fail("Incompatible session. Check both build numbers.");
                    break;
                case CrewEventKind.Disconnected:
                    if(IsHost && e.Peer!=0) Dropped(e.Peer);
                    else Fail(Active?"Host disconnected.":"Join failed. Check the build and pilot identity.");
                    break;
                case CrewEventKind.Error:
                    Fail(e.Error=="Connection refused"?"Connection refused. Check the host address and start hosting first.":
                        e.Error??"Connection failed.");
                    break;
            }
        }

        void SyncRide()
        {
            SyncFreight();
            int next=Visiting?Me.Aboard:-1;
            bool change=next!=riding;
            if(change) display.Board(next<0?null:Find(next));
            if(change && riding>=0) game.ReturnToShip(Me.Frame);
            if(next>=0) game.Ride(Find(next).Frame,change);
            if(change)
            {
                riding=next;
                if(MenuOpen) CloseMenu();
                game.CrewNotice(Visiting?"Aboard "+Find(next).Name+"'s ship.    F2   Return":"Back on your ship.");
            }
        }

        internal void Tick()
        {
            if(link==null) return;
            try
            {
                for(int n=0;n<64 && link!=null && link.TryRead(out var e);n++) Process(e);
                if(Connecting && Time.unscaledTime>deadline) Fail("Connection timed out. Check the host address.");
                if(!Active) return;
                BinarySystem.Follow(sky,Time.unscaledTimeAsDouble);
                foreach(var entry in waiting)
                    if(Time.unscaledTime>entry.Value.Deadline) link.Disconnect(entry.Key);
                SyncRide();
            }
            catch(InvalidOperationException e)
            {
                Debug.LogWarning("Crew session ended. "+e.Message);
                Fail("Could not prepare the shared landing. Try a new session.");
            }
        }

        internal void Present(float dt)
        {
            if(!Active) return;
            var sample=game.CaptureShip();
            Record(Me,sample);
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
                        sendAt=0;
                    }
            }
            display.Tick(Pilots,Me,dt);
            if(Time.unscaledTime<sendAt) { PresentReplicas(dt,false); return; }
            sendAt=Time.unscaledTime+SnapshotInterval;
            PublishFreight();
            if(!IsHost) Pose();
            else if(Pilots.Length>1)
            {
                var data=Encode(CurrentRoster());
                foreach(var pilot in Pilots) if(pilot.Peer!=0) link.Send(pilot.Peer,data);
            }
            PresentReplicas(dt,true);
        }

        void Fail(string reason)
        {
            bool connected=Active;
            Dispose();
            Status=reason;
            if(connected) game.EndCrew();
            else MenuOpen=true;
        }

        public void Disconnect()
        {
            bool connected=Active;
            Dispose();
            if(connected) game.EndCrew();
        }

        public void Dispose()
        {
            if(link!=null) Application.runInBackground=wasRunning;
            EndReplicas();
            link?.Dispose();
            display?.Dispose();
            link=null;
            display=null;
            Me=null;
            riding=-1;
            IsHost=MenuOpen=false;
            waiting.Clear();
            Pilots=Array.Empty<CrewPilot>();
            Status="";
        }
    }
}
