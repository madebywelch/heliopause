using System;
using System.IO;
using System.Threading.Tasks;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    [AutoStaticsCleanup]
    public static partial class Journey
    {
        static JourneyStore store;
        static Expedition owner;
        static uint seed;
        static Mooring port;
        static ShipRecord[] parked;
        static string placement;
        static bool landed;
        static float elapsed;
        // After a loss the flight continues at its last landing.
        static bool ashore;
        // The saved flight, carried on to the last time that somebody asked.
        static JourneyRecord saved;
        static FlightRecord carried;

        internal static string SaveError { get; private set; }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        // Unity can admit two installations. Hold the handle until process exit,
        // including the last autosave. A leftover file alone locks nothing.
        static FileStream lease;
        internal static bool OwnsLease(string path) =>
            lease!=null && string.Equals(lease.Name,Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase);

        static string Claim(string root)
        {
            if(SaveError!=null) return null;
            if(lease!=null) return root;
            try
            {
                Directory.CreateDirectory(root);
                lease=new FileStream(Path.Combine(root,"Journey.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
                return root;
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException)
            {
                SaveError=(error.HResult & 0xffff)==32 ? "Close the other game and restart." : "Cannot open the save folder.";
                Debug.LogWarning($"{SaveError} {error.Message}");
                return null;
            }
        }
#endif

        // Null where nothing may be saved.
        static string Root
        {
            get
            {
                string root=Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
                if(string.IsNullOrEmpty(root)) root=Application.isBatchMode ? null : Application.persistentDataPath;
                if(!Path.IsPathRooted(root)) return null;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                return Claim(root);
#else
                return root;
#endif
            }
        }
        static JourneyStore Open() => Root is string root ? new JourneyStore(root) : null;

        static JourneyRecord Latest => (store??=Open())?.Latest;
        public static bool Available => Latest!=null;
        internal static int Terrain => Latest?.Terrain??ReliefMap.NewFlight;
        // Crews can visit a different Vesper from the solo journey. Never
        // project a landmark or a house through to that other surface.
        static JourneyRecord Matching => Latest is { } data && data.Terrain==ReliefMap.Revision ? data : null;
        public static bool HasFlight => Available || store?.Problem!=null;
        public static ShipType SavedShip => Latest?.Hull;
        public static int Credits => Latest?.Credits??0;
        public static uint Seed => Latest?.Seed??0;
        // The last dry landing.
        internal static Mooring Port => Latest.Port;
        internal static void ComeAshore() => ashore=true;

        // The world has run on since the pilot left. The ship went on along its
        // orbit and everything aboard stayed as it was.
        static FlightRecord Carry()
        {
            var data=Latest;
            // Select the field before advancing even the preview behind the menu.
            BinarySystem.GravityRevision=data.GravityFor(BinarySystem.DefaultGravity,ashore);
            if(saved!=data) (saved,carried)=(data,data.Now);
            return carried=carried.Present ? carried.At(FlightRecord.Now) : default;
        }

        // The place where the flight will go on, for the ground behind the menu.
        internal static void Stand(Expedition game)
        {
            var data=Latest;
            Strata.StandingSchist=data.StandingSchist;
            Strata.BaySchist=data.BaySchist;
            var flight=Carry();
            if(flight.Present && !ashore) { game.Stand(flight); return; }
            BinarySystem.Reset(data.Epoch+flight.Away);
            game.SetDown(data.Port);
        }
        public static string Summary
        {
            get
            {
                var data=Latest;
                if(data==null) return SaveError??store?.Problem??"";
                string vessel=store.Recovered?"Recovered":data.Hull.Name;
                bool placed=!string.IsNullOrEmpty(data.Placement) ||
                    data.Parked!=null && Array.Exists(data.Parked,s=>!string.IsNullOrEmpty(s.Placement));
                string detail=placed ? "Placed ships" : $"{data.Credits:N0} cr";
                return $"{(data.Creative?"Creative":"Journey")} · {vessel} · {OceanWorld.Name(data.Now.Present ? data.Now.Course.World : data.Port.World)} · {detail}";
            }
        }

        static bool Solo(Expedition game) => game && !game.AtTitle && !game.Lost &&
            game.Crew is { Active:false, Connecting:false };

        static bool OnHerSide(Expedition game) => !game.Local.Embedded && game.OnHerSide;

        // A test ship has its own scene and never takes ownership of this file.
        // Wait for the real checkpoint before giving up the current flight.
        internal static bool ParkForTest(Expedition game)
        {
            if(!Solo(game)) return false;
            if(game!=owner) return Root==null;
            Save(game);
            if(store.Problem!=null) return false;
            owner=null;
            return true;
        }

        internal static bool Board(Expedition game,ShipRecord ship)
        {
            if(game!=owner || !Solo(game) || parked==null) return false;
            int index=Array.IndexOf(parked,ship);
            if(index<0) return false;
            // Flush any pending autosave first. Leave the outgoing flight in
            // charge until both checkpoints are durable, even on a failed write.
            Save(game);
            // Left behind, she would stand at her last port instead of where she lies.
            if(store.Problem!=null || OnHerSide(game) || !store.Write(store.Latest.Board(index))) return false;
            owner=null;
            return true;
        }

        public static void Start(Expedition game,uint sessionSeed,bool poor=false)
        {
            if(!Solo(game)) return;
            if(!PrepareStart(game)) { game.StartFailed(); return; }
            StartPrepared(game,sessionSeed,poor);
        }

        internal static void StartPrepared(Expedition game,uint sessionSeed,bool poor)
        {
            if(!Solo(game)) return;
            BinarySystem.GravityRevision=BinarySystem.DefaultGravity;
            Strata.StandingSchist=ReliefMap.Revision is 2 or 3;
            Strata.BaySchist=poor && ReliefMap.Revision is 2 or 3;
            game.ClearScan();
            game.RestoreSatellites(null);
            game.Rocks.Load(null);
            game.LoadPiles(null);
            game.Foam.Restore(null);
            LifeLedger.Clear();
            game.Dung.Clear();
            game.Trays.Clear();
            game.FounderCases.Clear();
            game.weather.GetComponent<FloraField>()?.RestoreDamage(null);
            game.Drill.Open(LandingSite.Current);
            game.Cutter.RestoreHopper(0);
            game.Cutter.RestoreTripod(default);
            if(game.TestFlight || (store??=Open())==null) { game.Equip(poor); game.BeginQuests(null); return; }
            owner=game;
            seed=sessionSeed;
            parked=Array.Empty<ShipRecord>();
            placement=null;
            game.Map.ClearSurfacePins();
            var site=LandingSite.Current;
            port=new Mooring { World=site.World, East=site.East, North=site.North, Deck=site.Deck, Pose=site.Pose };
            // A new flight starts on untouched planets. Homes come back with the flight they were built in.
            // The same ship over the same site does not load the scene again, so memory is cleared too.
            HomeRecord.Restore(null,game.Home.Ledger,game.FreightPeer,game.Home);
            game.Cells.Ledger.Orphan(game.Home.Seats);
            game.Equip(poor);
            game.BeginQuests(null);
            Times.Start(poor);
            Save(game,true);
        }

        public static bool Resume(Expedition game)
        {
            if(!PrepareResume(game)) return false;
            FinishResume(game);
            return true;
        }

        internal static bool PrepareResume(Expedition game)
        {
            var data=Latest;
            if(data==null || data.Terrain!=ReliefMap.Revision || !Solo(game) || game.TestFlight || game==owner || data.Hull!=game.Hull ||
                !game.Manifest.RestoreSaved(data)) return false;
            var flight=Carry();
            flight.Bound=data.Now.Bound;
            Strata.StandingSchist=data.StandingSchist;
            Strata.BaySchist=data.BaySchist;
            game.RestoreJourney(data,flight,ashore);
            return true;
        }

        // Escape can still cancel a restored cabin behind the loading screen.
        // Only a completed arrival may write the save or consume a rescue.
        internal static void FinishResume(Expedition game)
        {
            var data=Latest;
            bool back=ashore;
            ashore=false;
            owner=game;
            seed=data.Seed;
            port=data.Port;
            parked=data.Parked;
            placement=data.Placement;
            game.Crew.SetParked(parked);
            landed=game.FreightLanded;
            elapsed=0;
            game.BeginQuests(data);
            Times.Resume(data,back);
        }

        public static void Tick(Expedition game,float dt)
        {
            if(store!=null && !store.Poll()) game.CrewNotice(store.Problem);
            if(game!=owner || !(dt>0) || !float.IsFinite(dt)) return;
            elapsed+=dt;
            Times.Tick(game,dt);
            bool dry=game.FreightLanded;
            if(elapsed>=20 || dry && !landed) Save(game,true);
            landed=dry;
        }

        internal static System.Collections.Generic.List<SurfacePinRecord> Places => Matching?.SurfacePins;

        // Places belong to the player, not to a flight. A crew session saves
        // nothing else, but a home named there is still home the next day.
        internal static void KeepPlaces(Expedition game)
        {
            var state=Matching;
            if(state==null) return;
            game.Map.CapturePins(state);
            if(!store.Write(state)) game.CrewNotice(store.Problem);
        }

        // The world of a crew session is the host's own. Its homes go into the
        // solo flight that waits at home, and nothing else of the session does.
        internal static bool? Creative => Matching?.Creative;
        internal static HomeRecord CommittedHomes => store?.Committed?.Homes;
        internal static HomeRecord Homes => Matching?.Homes;
        internal static bool Keeps => Matching!=null;
        internal static JourneyRecord Shared => Matching;
        internal static bool HomeNear(int world,double east,double north,double range)
        {
            if(Homes is { Present:true, Sites:not null } homes)
                foreach(var site in homes.Sites)
                    if(site.Anchor.World==world && Math.Abs(site.Anchor.East-east)<range && Math.Abs(site.Anchor.North-north)<range) return true;
            return false;
        }
        internal static void KeepHomes(Expedition game,bool behind)
        {
            if(game.Crew is { OwnHomes:true } crew)
            {
                if(behind) crew.FreightChanged(); else crew.Keep(true);
                return;
            }
            if(Matching is not JourneyRecord data) return;
            var state=WithHomes(game,data);
            if(!(behind?store.Queue(state):store.Write(state))) game.CrewNotice(store.Problem);
        }

        // The host saves these homes into the solo flight, whose history can
        // be much larger than the crew session in front of the pilot.
        internal static JourneyRecord ForOrders(Expedition game) =>
            game.Crew is { Active:true, IsHost:true, OwnHomes:false } && Matching is JourneyRecord data
                ? WithHomes(game,data) : Portrait(game);

        static JourneyRecord WithHomes(Expedition game,JourneyRecord data)
        {
            var state=data.Copy();
            state.Version=JourneyRecord.Schema; // Reassess the format after the last overlapping job finishes.
            game.Home.Settle();
            state.Homes=HomeRecord.Capture(game.Home.Ledger,game.FreightPeer,game.Home);
            state.Homes.Stock=HomeRecord.Racks(state.Homes.Stock,HomeRecord.Kits(game.Pack.Store.Slots));
            // The clocks of the session run apart from those of the flight.
            for(int i=0;i<state.Homes.Sites.Length;i++) (state.Homes.Sites[i].Epoch,state.Homes.Sites[i].Weather)=(data.Epoch,data.Weather);
            return state;
        }

        // A home that this version cannot read is not lost. Say so.
        internal static void Tell(Expedition game)
        {
            int n=game.Home.Ledger.Unread.Count;
            if(n>0) game.CrewNotice($"{(n==1?"One home":n+" homes")} could not be read. Kept in the save for a later version");
        }

        // Autosaves leave the disk to another thread. Leaving the game waits.
        public static void Save(Expedition game,bool behind=false)
        {
            if(game!=owner || !Solo(game)) return;
            elapsed=0;
            // Retain the last dry landing for a ship that is lost. Everything else
            // always comes from this frame.
            landed=game.FreightLanded;
            // A ship on her side past the horizontal is no port to come back to.
            // Such a mark made the whole save invalid. The flight keeps her pose.
            if(landed && !OnHerSide(game))
            {
                // Low flight counts on past the date line and the poles. A record
                // from there would be refused.
                var place=new CrewFrame { Latitude=game.Latitude, Longitude=game.SurfaceAngle, Rotation=game.Rotation };
                CrewMotion.Normalize(ref place);
                port=new Mooring
                {
                    World=OceanWorld.World, East=place.Latitude*OceanWorld.Radius,
                    North=place.Longitude*OceanWorld.Radius, Deck=game.Local.Position.y, Pose=place.Rotation, Buried=game.Local.Embedded
                };
            }
            game.Home.Settle();
            // A pilot heading back to the saved port wakes up there. Keep the
            // course to the world they were at, chosen before that crossing.
            int target=game.Route.TargetWorld;
            if(target==port.World) target=OceanWorld.World;
            var state=Portrait(game);
            // Landing triggers a checkpoint. Never switch a deferred flight
            // just because it climbed through the top of the fade.
            if(landed) BinarySystem.GravityRevision=state.GravityRevision=state.GravityFor(BinarySystem.DefaultGravity);
            Times.Capture(state);
            (state.Target,state.Plotted)=(target,target!=port.World);
            if(!(behind?store.Queue(state):store.Write(state))) game.CrewNotice(store.Problem);
        }

        // Everything about the flight at this moment, but for where it is bound.
        internal static JourneyRecord Portrait(Expedition game)
        {
            // A strap that has just come off is in the pack before either is written down.
            game.Straps.Settle();
            // GroundLog already includes the cut. Credit its ore before copying cargo and pack.
            game.Goods.Settle();
            var flora=game.weather.GetComponent<FloraField>();
            // Compress a full bundle or more alongside the other records. Only
            // this worker touches the tread until we join it, even on failure.
            Task<string[]> tread=null;
            if(flora!=null && flora.tread.Count>=FloraTread.Bundle)
            {
                int now=FloraTread.Tick(game.EcologyTime);
                var marks=flora.tread;
                tread=Task.Run(()=>FloraField.CaptureTread(marks,now));
            }
            JourneyRecord state;
            string[] trodden;
            try { state=CaptureFlightState(game); }
            finally { trodden=tread?.GetAwaiter().GetResult(); }
            flora?.Capture(state,trodden);
            return state;
        }

        static JourneyRecord CaptureFlightState(Expedition game)
        {
            var core=game.Power.Reactor;
            var ship=game.Hull;
            var state=new JourneyRecord
            {
                Version=JourneyRecord.Schema, Terrain=ReliefMap.Revision, Seed=seed, Port=port, BaySchist=Strata.BaySchist,
                StandingSchist=Strata.StandingSchist, GravityRevision=BinarySystem.GravityRevision,
                Parked=game.Crew?.Active==true ? null : parked,
                Satellites=game.Satellites.ConvertAll(s=>s.Capture()).ToArray(),
                Rocks=game.Rocks.Save(),
                Placement=game.Crew?.Active==true?null:placement,
                Piles=game.SavePiles(), Ship=ship.Id, Ground=GroundLog.Capture(), Tripod=game.Cutter.SaveTripod(),
                Credits=game.Manifest.Credits,
                Cargo=Array.FindAll(game.Manifest.Snapshot(),job=>job!=null),
                Epoch=BinarySystem.Time, Weather=game.weather.Airflow.Seconds, Walked=game.Walked|JourneyRecord.Counted,
                Charge=game.Power.Charge, ReactorOn=core?.Enabled??false, Heat=core?.Heat??0,
                Air=game.Atmosphere.Capture(), Tanks=game.systems.Water,
                TrikeAir=game.Trike?.Air??TrikeTether.Capacity, DroverAir=game.Drover?.Air??TrikeTether.Capacity,
                Trike=TrikeRecord.Capture(game.Trike), Drover=TrikeRecord.Capture(game.Drover),
                Cells=game.Trike!=null || game.Cells.Ledger.All.Count>0?game.Cells.Ledger.Snapshot():null,
                Cooling=core?.Cooling??false, Suit=game.SuitSeconds, Oxygen=game.CabinOxygen, Life=LifeLedger.Save(), Dung=game.Dung.ToArray(),
                Trays=game.SaveTrays(), FounderCases=game.SaveCases(), Now=game.CaptureFlight()
            };
            if(game.Crew?.Active!=true || game.Crew.IsHost) state.Wells=game.Drill.Capture();
            game.Map.CapturePins(state);
            state.LooseSoil=GroundLog.Guest?0:game.Cutter.Hopper;
            game.Pack.Capture(state);
            state.Stores=(ItemStack[])game.Stores.Slots.Clone();
            game.Goods.Capture(state);
            game.CaptureQuests(state);
            state.Closet=(ItemStack[])game.Closet.Slots.Clone();
            state.Worn=1+(int)game.Outfit;
            state.Poor=game.Crew?.Active==true ? !game.Creative : game.Poor;
            state.Clues=game.clues;
            state.Homes=HomeRecord.Capture(game.Home.Ledger,game.FreightPeer,game.Home);
            game.damage.Capture(state);
            state.Foam=game.Foam.Capture();
            state.Vessel=VesselRecord.Capture(game);
            return state;
        }
    }

    public sealed partial class Expedition
    {
        void RestoreClothing(JourneyRecord state)
        {
            Wear(state.Worn>0?(Outfit)(state.Worn-1):Outfit.Field);
            // The doors are shut, but a ship that was open to space has to fill first. The
            // last save before somebody suffocates would suffocate them every time.
            if(!(state.Closet?.Length>0) || !Closet.Load(state.Closet)) FurnishCloset();
            suitSeconds=System.Math.Min(SuitCapacity,System.Math.Max(state.Suit,LeastWaking));
            closets.Hung();
        }

        const double LeastWaking=60;

        // The weather runs on too. Its clock is a single number of 24 bits, and waves
        // stutter once it counts in months, so a long absence starts it anew.
        static float Sky(float left,double away)
        {
            const double turn=1<<17;
            double now=left+away;
            return (float)(away>600 && now>turn ? now%turn : now);
        }

        // Walking feet were saved in ship axes. The landing gear can settle at a
        // different height or angle, while the floor under those feet stays put.
        void ResumeFloor(in FlightRecord flight)
        {
            var pilot=flight.Pilot;
            if(flight.Lies is not (FlightRecord.Rest.Landed or FlightRecord.Rest.Wreck) || !pilot.Present || (Station)pilot.Seat!=Station.Walking ||
                pilot.Tether.Present || pilot.Overboard.Present || Feet.OnRungs || !Outside || Home.Ledger.Sites.Count==0) return;
            var port=flight.Mark;
            if(port.World!=OceanWorld.World) return;
            var offset=port.Pose*pilot.Feet;
            float height=motor.height, skin=motor.skinWidth;
            foreach(var site in Home.Ledger.Sites)
            {
                if(site.Anchor.World!=port.World) continue;
                var p=site.Local(port.East+offset.x,port.North+offset.z);
                float y=port.Deck-site.Anchor.Level+offset.y;
                foreach(var part in site.Parts.Values)
                {
                    if(!HomeShape.Level(part.Kind)) continue;
                    var at=HomeShape.Centre(part.Key);
                    // Either panel can carry the boots on a seam. A platform
                    // clear of the pilot's head belongs to the next storey.
                    const float edge=HomeShape.Cell*.5f+.001f;
                    if(Mathf.Abs(p.x-at.x)>edge || Mathf.Abs(p.y-at.z)>edge || y>at.y+2*skin || y+height<=at.y) continue;
                    float sole=skin+height*.5f-motor.center.y;
                    var feet=new Vector3(p.x,Mathf.Max(y,at.y+sole),p.y);
                    if(way!=null) way.Floor=(site,feet);
                    StandAtHome(site,feet);
                    return;
                }
            }
        }

        internal void RestoreJourney(JourneyRecord state,FlightRecord flight=default,bool ashore=false)
        {
            bool here=flight.Present && !ashore;
            ClearScan();
            RestoreSatellites(state.Satellites);
            Rocks.Load(state.Rocks);
            LoadPiles(state.Piles);
            GroundLog.Restore(state.Ground);
            RestoreDung(state.Dung);
            RestoreTrays(state.Trays);
            RestoreCases(state.FounderCases);
            Drill.Open(LandingSite.Current,state.Wells);
            if(!LifeLedger.Load(state.Life)) Debug.LogWarning("The herds of this journey could not be read. They live on as the seed has them.");
            if(here)
            {
                Stand(flight);
                if(flight.Lies==FlightRecord.Rest.Wreck) Local.ResumeGround();
                if(flight.Lies==FlightRecord.Rest.Buried) Local.Restore(flight.Course.Pose);
            }
            else
            {
                BinarySystem.Reset(state.Epoch+flight.Away);
                InOrbit=false;
                SetDown(state.Port);
                if(state.Port.Buried) Local.Restore(state.Port.Pose);
            }
            // Older journeys did not count. Whoever stands there has walked there.
            Walked=state.Walked!=0 ? state.Walked : 1<<state.Port.World | (InOrbit ? 0 : 1<<OceanWorld.World);
            if(here) Rejoin(flight);
            else
            {
                if(state.Plotted) Route.Select(state.Target);
                Route.Track(Latitude,SurfaceAngle,Altitude);
            }
            Sun=SolarSystem.Observe(this);
            Map.RestorePins(state.SurfacePins);
            Power.Restore(state);
            RestoreClothing(state);
            Poor=state.Poor;
            Home.Ledger.Creative=state.Creative;
            clues=state.Clues;
            Pack.Restore(state);
            Cutter.RestoreHopper(state.LooseSoil);
            Cutter.RestoreTripod(state.Tripod);
            Stores.Clear();
            if(state.Stores?.Length>0) Stores.Load(state.Stores);
            Goods.Restore(state);
            HomeRecord.Restore(state.Homes,Home.Ledger,FreightPeer,Home);
            if(state.LostGear==0 && Home.Ledger.Sites.Count>0 && (!here || flight.Lies==FlightRecord.Rest.Landed))
            {
                var mark=here?flight.Mark:state.Port;
                if(Local.ResumeDeck(mark,Home.Ledger.Sites)) StopTurn(mark.Pose);
            }
            Home.Ledger.Provision(FreightPeer,Home.Ledger.Stock(FreightPeer)+HomeLedger.Unpack(Stores));
            // Homes slept as well. Their clocks stay as far behind as they were.
            float sky=Sky(state.Weather,flight.Away);
            foreach(var site in Home.Ledger.Sites)
                if(!double.IsNaN(site.Epoch)) site.Clock(site.Epoch+flight.Away,System.Math.Max(0,site.Weather+sky-state.Weather));
            weather.Airflow.Seek(sky,Altitude,OceanWorld.Point(Latitude,SurfaceAngle));
            damage.Restore(state);
            Foam.Restore(state.Foam);
            weather.GetComponent<FloraField>()?.Restore(state);
            if(state.Hull.Trike || state.Cells?.Length>0) Cells.Restore(state);
            Home.Recheck();
            Journey.Tell(this);
            EnsureVehicles();
            Garage.Restore(state);
            if(state.Air.Present) RestoreAir(state.Air);
            else
            {
                // Build 0018 kept one shared air reserve and had no water or trike tanks.
                Atmosphere.Reset(state.Pressure,(float)state.Oxygen);
                RefreshAir();
            }
            systems.RestoreWater(state.Tanks);
            ahead=Lead;
            welcome=null;
            if(here) Reopen(flight);
            state.Vessel.Restore(this);
            if(here)
            {
                Restart(flight);
                Wake(flight.Pilot);
                ResumeFloor(flight);
            }
            Straps.Recount();
            // Replace the title camera's landscape before the first rendered frame.
            weather.Simulate(this,.0001f);
        }
    }
}
