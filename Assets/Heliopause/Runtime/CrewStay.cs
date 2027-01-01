using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    [Serializable]
    internal struct GuestReading
    {
        public int Id;
        public double Charge;
    }

    internal enum GuestSave { Legacy, Checkpoint, Final }

    // Kept with a flight in a crew. Aboard is the pilot in whose ship they were, or -1 in their own.
    [Serializable]
    internal struct StayRecord
    {
        public bool Present;
        public int Aboard;
        // Earlier flights used the LAN wallet and saved no cases or receipts.
        public bool Account;
        public string Receipts;
        public int PaidPrint;
        public GuestSave Guest;
        public ItemStack[] WaitingOre;
        public long LockerOrder;
        public int LockerPocket;
        public ItemStack LockerDeposit;
        // The ore box that a tip left open. Empty when the order is for the pocket.
        public string LockerBox;
        internal readonly bool PocketPending => LockerOrder!=0 && string.IsNullOrEmpty(LockerBox);
        public string[] PilotHashes;
        public PilotProgress[] GuestAttributes;
        public int[] Climbers;
        public GuestReading[] GuestCells;
        public CrewSession.CrewShare[] Unpaid,WorkProof;
    }

    // Nobody loses their place by leaving. Each machine keeps the flight of its own
    // pilot, apart from the solo flight, and knows the session again by its seed. The
    // host keeps the clock and the ground as well, so the same session can go on later.
    public sealed partial class CrewSession
    {
        const float Keeping=20;
        // The last state of the own ship. While its pilot visits another it is parked.
        JourneyRecord own;
        // The flight to go on with as soon as the crew is there.
        JourneyRecord coming;
        internal bool RestoringFlight => coming!=null;
        // CrewMortality must set the local ledger aside before loading this one.
        internal FounderCargo[] ResumingCases => IsHost ? coming?.FounderCases : null;
        internal KeeperTray[] ResumingTrays => IsHost ? coming?.Trays : null;
        internal SatelliteRecord[] ResumingSatellites => IsHost ? coming?.Satellites : null;
        internal DungPat[] ResumingDung => IsHost ? coming?.Dung : null;
        internal string ResumingLife => IsHost ? coming?.Life : null;
        // If the solo flight is on different terrain, retain this crew's own survey.
        internal List<SurfacePinRecord> Landmarks => Journey.Keeps ? Journey.Places : coming?.SurfacePins;
        // A session begun without a solo flight keeps its homes in its own save, even if
        // its host starts a journey alone later.
        bool ownHomes;
        internal string LockerPilot(int peer) => core.PilotHashes()[peer-1];
        internal bool OwnHomes => IsHost && ownHomes;
        internal HomeRecord HomesHere => ChangingHomes??(OwnHomes ? coming?.Homes : Journey.Homes);
        FlightRecord flight;
        JourneyStore notes;
        bool continuing,heard;
        float noted;
        JourneyStore Notes(bool host) => Journey.Shelf(Shelf+(host ? "Host" : "Guest"));
        JourneyRecord Saved(bool host) => (notes=Notes(host))?.Latest is { Stay: { Present:true }, Now: { Present:true } } data && (data.Hull==game.Hull || host && data.Parked?.Length>0 && data.Hull?.Model!=null) ? data : null;

        // Asked by the menu in every frame, so look at the disk only once for each ship.
        ShipType looked;
        bool found;
        internal bool HasPlacedShips { get; private set; }
        internal bool SavedCreative { get; private set; }
        internal bool CanContinue
        {
            get
            {
                if(looked==game.Hull) return found;
                looked=game.Hull;
                var saved=Saved(true);
                HasPlacedShips=saved!=null && (!string.IsNullOrEmpty(saved.Placement) ||
                    saved.Parked!=null && Array.Exists(saved.Parked,s=>!string.IsNullOrEmpty(s?.Placement)));
                SavedCreative=saved!=null && (saved.Homes is { Present:true } || !Journey.Available || saved.Terrain!=Journey.Terrain ?
                    saved.Creative : Journey.Creative==true);
                return found=saved!=null;
            }
        }
        internal void Continue()
        {
            if(Saved(true) is { } saved && saved.Hull!=game.Hull)
            {
                ReloadCrew(saved.Hull,saved.Seed,true);
                return;
            }
            continuing=true;
            Connect(true);
        }

        // A broken link keeps the running simulation. Never change the field
        // under a pilot who is already flying, even on a fresh welcome.
        int? previousGravity;
        internal bool UseGravity(int revision)
        {
            if(previousGravity.HasValue) return BinarySystem.GravityRevision==revision;
            previousGravity=BinarySystem.GravityRevision;
            BinarySystem.GravityRevision=revision;
            return true;
        }

        // The session that this host left, or a new one.
        void Open()
        {
            coming=continuing ? Saved(true) : null;
            if(continuing && (coming?.Hull!=game.Hull || expectedSeed.HasValue && coming.Seed!=expectedSeed)) { Fail("The saved crew flight is no longer available."); return; }
            continuing=false;
            // A new crew can share this pilot's solo homes. A returning one
            // must keep the terrain under its own landings and excavations.
            // Keep the whole crew on its saved field, including absent guests
            // whose ships may still be in low flight.
            UseGravity(coming?.GravityRevision??BinarySystem.DefaultGravity);
            game.SelectTerrain(coming?.Terrain??Journey.Terrain);
            ownHomes=coming?.Homes is { Present:true } || !Journey.Keeps;
            var land=coming??Journey.Shared;
            Strata.StandingSchist=land?.StandingSchist??(ReliefMap.Revision is 2 or 3);
            bool schist=land?.BaySchist??true;
            if(coming==null)
            {
                Journey.KeepFormerCrew(Shelf+"Host");
                notes=Notes(true);
                seed=FreshSeed();
                Begin(0,0,0,0,null,schist);
                return;
            }
            seed=coming.Seed;
            if(!core.Restore(coming.Stay.PilotHashes,coming.Stay.Climbers))
            {
                Fail("The saved crew has invalid pilot numbers.");
                return;
            }
            if(coming.Stay.WorkProof!=null) workProof.AddRange(coming.Stay.WorkProof);
            if(coming.Stay.Unpaid!=null) unpaid.AddRange(coming.Stay.Unpaid);
            flight=coming.Now.At(FlightRecord.Now);
            Begin(0,0,Math.Max(flight.Course.Epoch,coming.Epoch),0,null,schist);
            Get<CrewCells>().Resume(coming?.Stay.GuestCells);
            // CrewCells has issued the trike cells. Include the Drover before
            // the first guest sees the ledger. Old flights have no readings.
            if(Me.Trike && coming?.Cells is { Length:>0 } cells)
            {
                var ledger=game.Cells.Ledger;
                ledger.Equip(LocalPeer,1);
                foreach(var saved in cells)
                    if(ledger.Find(saved.Id) is FuelCell cell) cell.Charge=saved.Charge;
            }
        }

        internal static bool GuestFlight(in CrewWelcome welcome,JourneyRecord saved,out JourneyRecord flight)
        {
            flight=null;
            if(saved==null || saved.Seed!=welcome.Seed) return true;
            if(saved.Terrain!=welcome.Terrain || saved.GravityRevision!=welcome.GravityRevision) return false;
            flight=saved;
            return true;
        }

        // After the host's world is there and before anybody hears of it.
        void Reclaim()
        {
            game.Cutter.RestoreTripod(default);
            if(IsHost && coming==null) game.Drill.Open(LandingSite.Host);
            else game.Drill.Open(LandingSite.Host,IsHost ? coming.Wells : default);
            var flora=game.weather.GetComponent<FloraField>();
            if(IsHost && coming!=null && flora)
            {
                // DepartWithCrew set the clock, but Me is not active until after Reclaim.
                flora.tread.Follow(true,game.EcologyTime);
                flora.Restore(coming);
            }
            else flora?.RestoreDamage(null);
            if(!IsHost || coming==null) return;
            GroundLog.Restore(coming.Ground);
            game.SeekSky(coming.Weather,flight.Away);
        }

        // The first pose has to be the landing that the host gave. Everything after
        // that is the pilot's own.
        void Return()
        {
            if(coming==null || !IsHost && !heard) return;
            // The roster can precede the first snapshot with the captain's ladder.
            if(Visiting && coming.Stay.Aboard==Me.Aboard && Find(Me.Aboard) is { Heard:false }) return;
            var data=coming;
            if(!IsHost)
            {
                var gear=Get<CrewGear>();
                if(!gear.Ready) return;
                data=coming.Copy();
                gear.Return(data);
                // Consume the final marker before play. Even a crash before
                // the first autosave must not replay the previous departure.
                if(data.Stay.Guest==GuestSave.Final)
                {
                    data.Stay.Guest=GuestSave.Checkpoint;
                    if(!notes.Write(data)) { Fail(notes.Problem); return; }
                }
            }
            coming=null;
            if(!IsHost) flight=data.Now.Until(BinarySystem.Time);
            own=data;
            game.RestoreCrew(data,flight,data.Stay.Aboard<0);
            if(!IsHost && data.Stay.Unpaid!=null)
            {
                unpaid.AddRange(data.Stay.Unpaid);
                ResumeSettlement(0);
            }
            SyncRide();
            if(Visiting && data.Stay.Aboard==Me.Aboard) game.Wake(flight.Pilot);
        }

        internal bool Keep(bool now=false,bool final=false)
        {
            if(Me==null || coming!=null || notes==null || game.Boarding || game.Lost || game.AtTitle) return false;
            noted=Time.unscaledTime;
            if(!Visiting) own=Journey.CrewPortrait(game,seed,IsHost,own);
            else if(own==null) return false;
            else
            {
                own=own.Copy();
                own.Now.Pilot=game.CapturePilot();
                // The pack goes with the visitor, even if he picked up the kit aboard.
                game.Pack.Capture(own);
                own.Cargo=Array.FindAll(game.Manifest.Snapshot(),job=>job!=null);
                own.Credits=game.Manifest.Credits;
                if(IsHost) (own.Epoch,own.Weather)=(BinarySystem.Time,(float)WeatherTime);
            }
            if(IsHost && Visiting)
            {
                // The ship is parked. Its pilot still owns the live world.
                own.Ground=GroundLog.Capture();
                own.Tripod=game.Cutter.SaveTripod();
                own.Life=LifeLedger.Save();
                own.Satellites=game.Satellites.ConvertAll(s=>s.Capture()).ToArray();
                own.Dung=game.Dung.ToArray();
                own.Trays=game.SaveTrays();
                own.FounderCases=game.SaveCases();
                own.Wells=game.Drill.Capture();
                game.weather.GetComponent<FloraField>()?.Capture(own);
            }
            // The save knows one pilot, numbered zero. A helper's hands
            // disappear with the connection. Recall only the copy on disk.
            foreach(var job in own.Cargo)
                if(job.Stage==FreightStage.Carried)
                {
                    if(job.Carrier==LocalPeer && !Visiting) job.Carrier=0;
                    else job.Recall();
                }
            game.CaptureQuests(own);
            own.Version=JourneyRecord.CrewShares;
            own.Stay=new StayRecord { Present=true, Aboard=Visiting ? Me.Aboard : -1,
                Account=true, Receipts=game.Manifest.CrewReceipts };
            if(!IsHost)
            {
                own.Stay.Guest=final?GuestSave.Final:GuestSave.Checkpoint;
                own.Stay.WaitingOre=Get<CrewGear>().Waiting;
            }
            own.Stay.Unpaid=unpaid.ToArray();
            Get<CrewHomes>().SavePrint(own);
            Get<CrewHomes>().SaveLocker(own);
            if(IsHost)
            {
                own.Homes=OwnHomes ? Get<CrewHomes>().ForChange() : null;
                if(!Visiting && Me.Leader==LocalPeer && game.steps.LadderReady)
                {
                    var gear=Get<CrewGear>();
                    List<int> climbers=null;
                    foreach(var pilot in Pilots)
                        if(pilot!=Me && pilot.Aboard==LocalPeer && pilot.Leader==LocalPeer &&
                            game.steps.OnLadder(pilot.Frame.Feet) && gear.For(pilot.Peer).OnBack)
                            (climbers??=new()).Add(pilot.Peer);
                    own.Stay.Climbers=climbers?.ToArray();
                }
                if(Me.Trike)
                {
                    // Return borrowed cells to their original mounts on disk only.
                    // Match by issue ID even when the guest is carrying one.
                    var mounts=new CellLedger();
                    mounts.Issue(LocalPeer);
                    mounts.Equip(LocalPeer,1);
                    foreach(var cell in mounts.All)
                        if(game.Cells.Ledger.Find(cell.Id) is FuelCell live) cell.Charge=live.Charge;
                    own.Cells=mounts.Snapshot();
                }
                own.Stay.GuestCells=Get<CrewCells>().Readings();
                CaptureGuestAttributes(own);
                own.Stay.WorkProof=workProof.ToArray();
            }
            if(now ? notes.Write(own) : notes.Queue(own)) return true;
            game.CrewNotice(notes.Problem);
            return false;
        }

        // Many cases can move in one turn. Save their final state together.
        internal void FreightChanged() => noted=float.NegativeInfinity;

        // An answered order must not wait in the last save. After a crash the host
        // would know only later orders, and refund this one a second time.
        internal void LockerSettled(long order)
        {
            if(own?.Stay.LockerOrder==order) noted=float.NegativeInfinity;
        }

        void Remember()
        {
            if(notes!=null && !notes.Poll()) game.CrewNotice(notes.Problem);
            if(Time.unscaledTime-noted>Keeping) Keep();
        }

        // Only saved claims and the host's saved work proofs can enter settlement.
        // Live cargo handling never creates either record.
        [Serializable]
        internal struct CrewShare
        {
            public int Helper,Captain,Slot,Amount;
            public string Cargo;
            internal static void Walk(CrewWire w,ref CrewShare s)
            {
                w.Int(ref s.Helper,0,65535);
                w.Int(ref s.Captain,0,65535);
                w.Int(ref s.Slot,0,CourierManifest.Limit-1);
                w.Int(ref s.Amount,1,int.MaxValue);
                Guid.TryParseExact(s.Cargo,"N",out var id);
                w.Id(ref id);
                s.Cargo=id.ToString("N");
            }
        }

        // Guest captains keep claims until the host takes responsibility.
        // The host keeps payments until the helper saves the receipt.
        readonly List<CrewShare> unpaid=new();
        readonly List<CrewShare> workProof=new();
        readonly List<CrewShare> incomingShares=new();
        readonly HashSet<(int peer,CrewShare share)> confirmations=new();
        float retrySettlement;

        void ResumeSettlement(int peer)
        {
            foreach(var s in unpaid)
                if((IsHost ? s.Helper==peer : s.Captain==LocalPeer) && !confirmations.Contains((peer,s))) Post(peer,s);
        }

        void Post(int peer,CrewShare s)
        {
            var w=wire.Write();
            w.Bits((byte)CrewHost.Kind.LegacySettlement,8);
            CrewShare.Walk(w,ref s);
            if(w.Ok) Transmit(peer,w.Written);
        }

        bool RelaySettlement(CrewPilot sender,CrewShare s)
        {
            if(s.Helper==sender.Peer)
            {
                if(!unpaid.Remove(s)) return false;
                FreightChanged();
                return true;
            }
            if(s.Captain!=sender.Peer) return false;
            int index=workProof.FindIndex(p=>p.Captain==s.Captain && p.Helper==s.Helper &&
                p.Slot==s.Slot && p.Cargo==s.Cargo);
            if(index<0)
            {
                // Already consumed, or superseded. Never issue a second payment.
                if(!confirmations.Contains((sender.Peer,s))) Post(sender.Peer,s);
                return false;
            }
            if(s.Amount>workProof[index].Amount) return false;
            if(s.Helper==LocalPeer)
            {
                if(coming!=null || !CreditShare(s)) return false;
            }
            else
            {
                unpaid.Add(s);
                confirmations.Add((s.Helper,s));
            }
            workProof.RemoveAt(index);
            confirmations.Add((sender.Peer,s));
            return true;
        }

        // Only the host can send these. It checked the work before accepting
        // the claim. A new helper process has no copy of the delivered case.
        bool ReceiveSettlement(CrewShare s)
        {
            if(s.Captain==LocalPeer)
            {
                if(!unpaid.Remove(s)) return false;
                FreightChanged();
                return true;
            }
            if(s.Helper!=LocalPeer || s.Cargo==Guid.Empty.ToString("N")) return false;
            incomingShares.Add(s);
            return true;
        }

        bool CreditShare(CrewShare s)
        {
            if(!game.Manifest.PayCrew(s.Cargo,s.Amount)) return game.Manifest.HasReceipt(s.Cargo);
            Status=$"Crew share   +{s.Amount:N0} cr";
            game.CrewNotice(Status);
            return true;
        }

        // Run after Return, even if the first roster and the payment arrived
        // in the same read. Commit credits and receipts before any echo.
        void SettleShares()
        {
            if(coming!=null || Returning || Time.unscaledTime<retrySettlement) return;
            for(int i=incomingShares.Count-1;i>=0;i--)
            {
                var s=incomingShares[i];
                if(!CreditShare(s)) continue;
                confirmations.Add((0,s));
                incomingShares.RemoveAt(i);
            }
            if(confirmations.Count==0) return;
            if(notes!=null && !Keep(true))
            {
                retrySettlement=Time.unscaledTime+1;
                return;
            }
            foreach(var (peer,share) in confirmations) Post(peer,share);
            confirmations.Clear();
        }
    }

    public static partial class Journey
    {
        // Another store beside the solo flight. None where that has none.
        internal static JourneyStore Shelf(string name) => Root is string root ? new JourneyStore(System.IO.Path.Combine(root,"Crew",name)) : null;

        // The booking captain owns the cases, including those strapped to a
        // vehicle. Cells and homes belong to the session. Only the host keeps ground.
        internal static JourneyRecord CrewPortrait(Expedition game,uint session,bool host,JourneyRecord previous)
        {
            var state=Portrait(game);
            var site=LandingSite.Current;
            state.Seed=session;
            state.Parked=previous?.Parked;
            state.Placement=previous?.Placement;
            state.LastDelivery=previous?.LastDelivery;
            state.Port=new Mooring { World=site.World, East=site.East, North=site.North, Deck=site.Deck, Pose=site.Pose };
            (state.Cells,state.Homes)=(null,null);
            if(!host)
            {
                state.Trodden=null;
                state.Satellites=null;
                state.Dung=null;
                state.Trays=null;
                state.FounderCases=null;
                state.Thimblebacks=default;
                state.Reedhart=default;
                state.Ground=state.Life=state.PlantDamage=null;
            }
            return state;
        }
    }

    public sealed partial class Expedition
    {
        internal void SeekSky(float left,double away) =>
            weather.Airflow.Seek(Sky(left,away),Altitude,OceanWorld.Point(Latitude,SurfaceAngle));

        // The crew's clock, sky and ground run already. This is only the own ship.
        internal void RestoreCrew(JourneyRecord state,FlightRecord flight,bool wake)
        {
            ClearScan();
            Manifest.RestoreCrew(state,FreightPeer);
            flight.Bound=state.Now.Bound;
            Stand(flight);
            if(flight.Lies==FlightRecord.Rest.Buried) Local.Restore(flight.Course.Pose);
            Rejoin(flight);
            Sun=SolarSystem.Observe(this);
            Power.Restore(state);
            RestoreClothing(state);
            Pack.Restore(state);
            if(Crew.IsHost) Cutter.RestoreTripod(state.Tripod);
            Stores.Clear();
            if(state.Stores?.Length>0) Stores.Load(state.Stores);
            if(!Crew.Get<CrewHomes>().RestoreLocker(state) &&
                Crew.Get<CrewGear>().Kept is { Pack:not null } newer) RestoreGear(newer);
            Goods.Restore(state);
            Crew.Get<CrewHomes>().PaidPrint=state.Stay.PaidPrint;
            BeginQuests(state);
            Crew?.Get<CrewHomes>()?.Bring(Pack.Store.Holds(Inventory.Tool.Kit),HomeLedger.Unpack(Stores));
            damage.Restore(state);
            EnsureVehicles();
            if(state.Drover.Present || state.Trike.Present) Garage.Restore(state);
            if(state.Air.Present)
            {
                RestoreAir(state.Air);
                systems.RestoreWater(state.Tanks);
            }
            ahead=Lead;
            welcome=null;
            Reopen(flight);
            state.Vessel.Restore(this);
            Restart(flight);
            if(wake) Wake(flight.Pilot);
            Straps.Recount();
            weather.Simulate(this,.0001f);
        }
    }
}
