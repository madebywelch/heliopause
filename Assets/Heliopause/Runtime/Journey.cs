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
        public static bool SavedSounder => Latest?.Sounder==true;
        public static int Credits => Latest?.Credits??0;
        public static uint Seed => Latest?.Seed??0;
        public static string Summary
        {
            get
            {
                var data=Latest;
                if(data==null) return store?.Problem??"";
                string vessel=store.Recovered?"Recovered":data.Sounder?"Sounder":"Kestrel";
                return $"{vessel}   ·   {OceanWorld.Name(data.Port.World)}   ·   {data.Credits:N0} cr";
            }
        }

        static bool Solo(Expedition game) => game && !game.AtTitle && !game.Lost &&
            game.Crew is { Active:false, Connecting:false };

        public static void Start(Expedition game,uint sessionSeed)
        {
            if(!Solo(game) || (store??=Open())==null) return;
            owner=game;
            seed=sessionSeed;
            game.Map.ClearSurfacePins();
            var site=LandingSite.Current;
            port=new Mooring { World=site.World, East=site.East, North=site.North, Deck=site.Deck, Pose=site.Pose };
            Save(game);
        }

        public static bool Resume(Expedition game)
        {
            var data=Latest;
            if(data==null || !Solo(game) || game==owner || data.Sounder!=Sounder.Active ||
                !game.Manifest.Restore(data.Cargo,data.Credits,data.Sounder?3:1,data.Focus)) return false;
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
            if(game!=owner || !(dt>0) || !float.IsFinite(dt)) return;
            elapsed+=dt;
            bool dry=game.FreightLanded;
            if(elapsed>=20 || dry && !landed) Save(game);
            landed=dry;
        }

        public static void Save(Expedition game)
        {
            if(game!=owner || !Solo(game)) return;
            elapsed=0;
            // Retain the last dry landing while in transit or adrift. The
            // cargo, payment, wear and equipment always come from this frame.
            landed=game.FreightLanded;
            if(landed)
            {
                port=new Mooring
                {
                    World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius,
                    North=game.SurfaceAngle*OceanWorld.Radius, Deck=game.Local.Position.y, Pose=game.Rotation
                };
            }
            // Warp arrival selects the departed world as a convenient return
            // route. Restoring to that very world must instead target the leg
            // that was in progress, even when it skips the next planet.
            int target=game.Route.TargetWorld;
            if(target==port.World) target=OceanWorld.World;
            // Local guidance can point at an uncollected order while the
            // interplanetary computer still holds a previous destination.
            if(game.Manifest.Focus is { Stage:FreightStage.Pickup } pickup &&
                (!game.Map.WaypointSet || game.Map.LocalGuidance(game))) target=pickup.Origin;
            var core=game.Power.Reactor;
            var state=new JourneyRecord
            {
                Version=JourneyRecord.Schema, Seed=seed, Sounder=Sounder.Active, Port=port,
                Credits=game.Manifest.Credits, Focus=game.Manifest.ActiveSlot,
                Cargo=Array.FindAll(game.Manifest.Snapshot(),job=>job!=null),
                Target=target, Epoch=BinarySystem.Time, Weather=game.weather.Airflow.Seconds,
                Charge=game.Power.Charge, ReactorOn=core?.Enabled??false, Heat=core?.Heat??0,
                Air=game.Atmosphere.Capture(), Tanks=game.systems.Water,
                TrikeAir=game.Trike?.Tether?.Seconds??TrikeTether.Capacity,
                Trike=TrikeRecord.Capture(game.Trike), Cells=game.Trike!=null?game.Cells.Ledger.Snapshot():null,
                Cooling=core?.Cooling??false, Suit=game.SuitSeconds, Oxygen=game.CabinOxygen
            };
            game.Map.CapturePins(state);
            game.Pack.Capture(state);
            game.damage.Capture(state);
            if(!store.Write(state)) game.CrewNotice(store.Problem);
        }
    }

    public sealed partial class Expedition
    {
        internal void RestoreJourney(JourneyRecord state)
        {
            var site=LandingSite.Recover(state.Port);
            BinarySystem.Reset(state.Epoch);
            Local.Park(site);
            StopTurn(site.World==state.Port.World && site.East==state.Port.East && site.North==state.Port.North
                ? Quaternion.FromToRotation(state.Port.Pose*Vector3.up,site.Normal)*state.Port.Pose : site.Pose);
            Sun=SolarSystem.Observe(this);
            Guidance.Tick(this,0);
            Route.Select(state.Target);
            Route.Track(Latitude,SurfaceAngle,Altitude);
            Map.RestorePins(state.SurfacePins);
            // A surveyed pickup can be on another planet than the last safe
            // port. Restore that waypoint or the pilot's explicit diversion.
            if(Manifest.Focus is { Stage:FreightStage.Pickup } pickup &&
                (pickup.PickupApron || pickup.Origin==state.Target)) Map.SetCourse(this,state.Target);
            Power.Restore(state);
            Pack.Restore(state);
            suitSeconds=state.Suit;
            weather.Airflow.Seek(state.Weather,Altitude,OceanWorld.Point(Latitude,SurfaceAngle));
            damage.Restore(state);
            if(state.Sounder) Cells.Restore(state);
            EnsureTrike();
            state.Trike.Restore(Trike,state.Air.Present?state.TrikeAir:TrikeTether.Capacity);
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
            // Replace the title camera's landscape before the first rendered frame.
            weather.Simulate(this,.0001f);
        }
    }
}
