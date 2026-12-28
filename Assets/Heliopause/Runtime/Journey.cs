using System;
using System.IO;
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
        static bool landed;
        static float elapsed;

        static JourneyStore Open()
        {
            string root=Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
            if(string.IsNullOrEmpty(root))
            {
                if(Application.isBatchMode) return null;
                root=Application.persistentDataPath;
            }
            return Path.IsPathRooted(root)?new JourneyStore(root):null;
        }

        static JourneyRecord Latest => (store??=Open())?.Latest;
        public static bool Available => Latest!=null;
        public static bool HasFlight => Available || store?.Problem!=null;
        public static ShipType SavedShip => Latest?.Hull;
        public static int Credits => Latest?.Credits??0;
        public static uint Seed => Latest?.Seed??0;
        internal static Mooring Port => Latest.Port;
        internal static double Epoch => Latest.Epoch;
        public static string Summary
        {
            get
            {
                var data=Latest;
                if(data==null) return store?.Problem??"";
                string vessel=store.Recovered?"Recovered":data.Hull.Name;
                return $"{vessel}   ·   {OceanWorld.Name(data.Port.World)}   ·   {data.Credits:N0} cr";
            }
        }

        static bool Solo(Expedition game) => game && !game.AtTitle && !game.Lost &&
            game.Crew is { Active:false, Connecting:false };

        public static void Start(Expedition game,uint sessionSeed)
        {
            if(!Solo(game)) return;
            LifeLedger.Clear();
            if((store??=Open())==null) return;
            owner=game;
            seed=sessionSeed;
            game.Map.ClearSurfacePins();
            var site=LandingSite.Current;
            port=new Mooring { World=site.World, East=site.East, North=site.North, Deck=site.Deck, Pose=site.Pose };
            // A new flight starts on untouched planets. Homes come back with the flight they were built in.
            // The same ship over the same site does not load the scene again, so memory is cleared too.
            HomeRecord.Restore(null,game.Home.Ledger,game.FreightPeer,game.Home);
            game.Cells.Ledger.Orphan(game.Home.Seats);
            Save(game,true);
        }

        public static bool Resume(Expedition game)
        {
            var data=Latest;
            if(data==null || !Solo(game) || game==owner || data.Hull!=game.Hull ||
                !game.Manifest.Restore(data.Cargo,data.Credits,data.Focus)) return false;
            game.RestoreJourney(data);
            owner=game;
            seed=data.Seed;
            port=data.Port;
            landed=true;
            elapsed=0;
            return true;
        }

        public static void Tick(Expedition game,float dt)
        {
            if(store!=null && !store.Poll()) game.CrewNotice(store.Problem);
            if(game!=owner || !(dt>0) || !float.IsFinite(dt)) return;
            elapsed+=dt;
            bool dry=game.FreightLanded;
            if(elapsed>=20 || dry && !landed) Save(game,true);
            landed=dry;
        }

        internal static System.Collections.Generic.List<SurfacePinRecord> Places => Latest?.SurfacePins;

        // Places belong to the player, not to a flight. A crew session saves
        // nothing else, but a home named there is still home the next day.
        internal static void KeepPlaces(Expedition game)
        {
            var state=Latest;
            if(state==null) return;
            game.Map.CapturePins(state);
            if(!store.Write(state)) game.CrewNotice(store.Problem);
        }

        // The world of a crew session is the host's own. Its homes go into the
        // solo flight that waits at home, and nothing else of the session does.
        internal static HomeRecord Homes => Latest?.Homes;
        internal static bool Keeps => Latest!=null;
        internal static void KeepHomes(Expedition game,bool behind)
        {
            if(Latest is not JourneyRecord data) return;
            var state=data.Copy();
            state.Homes=HomeRecord.Capture(game.Home.Ledger,game.FreightPeer);
            state.Homes.Stock=HomeRecord.Racks(state.Homes.Stock,HomeRecord.Kits(game.Pack.Store.Slots)+HomeRecord.Kits(game.Stores.Slots));
            // The clocks of the session run apart from those of the flight.
            for(int i=0;i<state.Homes.Sites.Length;i++) (state.Homes.Sites[i].Epoch,state.Homes.Sites[i].Weather)=(data.Epoch,data.Weather);
            if(!(behind?store.Queue(state):store.Write(state))) game.CrewNotice(store.Problem);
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
            // Retain the last dry landing while in transit or adrift. The
            // cargo, payment, wear and equipment always come from this frame.
            landed=game.FreightLanded;
            if(landed)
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
            // Local guidance can point at an uncollected order while the
            // interplanetary computer still holds a previous destination.
            if(game.Manifest.Focus is { Stage:FreightStage.Pickup } pickup &&
                !game.Route.DestinationSet) target=pickup.Origin;
            var state=Portrait(game);
            (state.Target,state.Plotted)=(target,target!=port.World);
            if(!(behind?store.Queue(state):store.Write(state))) game.CrewNotice(store.Problem);
        }

        // Everything about the flight at this moment, but for where it is bound.
        internal static JourneyRecord Portrait(Expedition game)
        {
            var core=game.Power.Reactor;
            var ship=game.Hull;
            var state=new JourneyRecord
            {
                Version=JourneyRecord.Schema, Seed=seed, Port=port,
                Ship=ship.Id, Sounder=ship==ShipType.Sounder, Ground=GroundLog.Capture(),
                Credits=game.Manifest.Credits, Focus=game.Manifest.ActiveSlot,
                Cargo=Array.FindAll(game.Manifest.Snapshot(),job=>job!=null),
                Epoch=BinarySystem.Time, Weather=game.weather.Airflow.Seconds,
                Charge=game.Power.Charge, ReactorOn=core?.Enabled??false, Heat=core?.Heat??0,
                Air=game.Atmosphere.Capture(), Tanks=game.systems.Water,
                TrikeAir=game.Trike?.Air??TrikeTether.Capacity, DroverAir=game.Drover?.Air??TrikeTether.Capacity,
                Trike=TrikeRecord.Capture(game.Trike), Drover=TrikeRecord.Capture(game.Drover),
                Cells=game.Trike!=null || game.Cells.Ledger.All.Count>0?game.Cells.Ledger.Snapshot():null,
                Cooling=core?.Cooling??false, Suit=game.SuitSeconds, Oxygen=game.CabinOxygen, Life=LifeLedger.Save()
            };
            game.Map.CapturePins(state);
            game.Pack.Capture(state);
            state.Stores=(ItemStack[])game.Stores.Slots.Clone();
            state.Homes=HomeRecord.Capture(game.Home.Ledger,game.FreightPeer);
            game.damage.Capture(state);
            state.Foam=game.Foam.Capture();
            state.Vessel=VesselRecord.Capture(game);
            game.weather.GetComponent<FloraField>()?.Capture(state);
            return state;
        }
    }

    public sealed partial class Expedition
    {
        const double LeastWaking=60;
        internal void RestoreJourney(JourneyRecord state)
        {
            GroundLog.Restore(state.Ground);
            var site=LandingSite.Recover(state.Port);
            BinarySystem.Reset(state.Epoch);
            if(!LifeLedger.Load(state.Life)) Debug.LogWarning("The herds of this journey could not be read. They live on as the seed has them.");
            Local.Park(site);
            StopTurn(site.World==state.Port.World && site.East==state.Port.East && site.North==state.Port.North
                ? state.Port.Buried ? state.Port.Pose : Quaternion.FromToRotation(state.Port.Pose*Vector3.up,site.Normal)*state.Port.Pose : site.Pose);
            if(state.Port.Buried) Local.Restore(state.Port.Pose);
            Sun=SolarSystem.Observe(this);
            Guidance.Tick(this,0);
            if(state.Plotted || FreightRoute.ForWorld(Manifest,state.Target)!=null) Route.Select(state.Target);
            Route.Track(Latitude,SurfaceAngle,Altitude);
            Map.RestorePins(state.SurfacePins);
            // A surveyed pickup can be on another planet than the last safe
            // port. Restore that waypoint or the pilot's explicit diversion.
            if(Manifest.Focus is { Stage:FreightStage.Pickup } pickup &&
                (pickup.PickupApron || pickup.Origin==state.Target)) Map.SetCourse(this,state.Target);
            Power.Restore(state);
            Pack.Restore(state);
            Stores.Clear();
            if(state.Stores?.Length>0) Stores.Load(state.Stores);
            HomeRecord.Restore(state.Homes,Home.Ledger,FreightPeer,Home);
            // The doors are shut, but a ship that was open to space has to fill first. The
            // last save before somebody suffocates would suffocate them every time.
            suitSeconds=System.Math.Max(state.Suit,LeastWaking);
            weather.Airflow.Seek(state.Weather,Altitude,OceanWorld.Point(Latitude,SurfaceAngle));
            damage.Restore(state);
            Foam.Restore(state.Foam);
            weather.GetComponent<FloraField>()?.Restore(state);
            if(state.Hull.Trike || state.Cells?.Length>0) Cells.Restore(state);
            Home.Recheck();
            Journey.Tell(this);
            EnsureVehicles();
            Garage.Restore(state);
            if(state.Air.Present)
            {
                RestoreAir(state.Air);
                systems.RestoreWater(state.Tanks);
            }
            else
            {
                // Build 0018 kept one shared air reserve and had no water or trike tanks.
                Atmosphere.Reset(state.Pressure,(float)state.Oxygen);
                RefreshAir();
            }
            state.Vessel.Restore(this);
            // Replace the title camera's landscape before the first rendered frame.
            weather.Simulate(this,.0001f);
        }
    }
}
