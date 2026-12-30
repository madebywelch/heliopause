using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Heliopause
{
    // Coordinates stay on the world where the pulse struck. A flight may
    // move the local origin several times while the returns are visible.
    internal sealed class OreSweep
    {
        internal sealed class Echo
        {
            internal string Name;
            internal Place Site;
            internal float Ground, Distance, Arrives;
            internal Pool Pool;
            internal Lode Solid;
            internal bool Liquid => Pool.Kind!=0;
            internal bool ScopeOnly(ShipType ship) => Liquid && ship!=ShipType.Turnstone &&
                (Pool.Kind!=Heliopause.Pool.Oil || Pool.Depth>GroundPump.Limit(Ground,0));
            internal string Warning(ShipType ship) => Liquid && Pool.Depth>WellState.Reach?"TOO DEEP":
                ScopeOnly(ship)?"NEEDS TURNSTONE":null;
            internal Color Tint => Liquid?CabinLight.Sounding:CabinLight.Cabin;
            internal Vector2 Offset(Expedition game) =>
                Expedition.Course(game,game.Latitude,game.SurfaceAngle,Site.Latitude,Site.Longitude);
        }

        internal const float GlowSeconds=10;
        internal readonly PulseGround Land=new();
        readonly List<Lode> veins=new();
        readonly List<Pool> beds=new();
        readonly List<Echo> returns=new();
        internal Echo this[int i] => returns[i];
        internal int Count {get;private set;}
        internal int Target {get;private set;}
        bool picked;
        internal void Select(int index)
        {
            Target=index;
            picked=true;
        }

        // Echoes arrive nearest first. A later vein can replace an automatic liquid fix.
        internal static bool Prefer(Echo current,Echo arriving,ShipType ship,bool picked) =>
            !picked && current.ScopeOnly(ship) && !arriving.Liquid;

        internal Place Origin {get;private set;}
        internal float Age {get;private set;}
        internal float Reach {get;private set;}
        internal float Descent {get;private set;}
        internal float Travel {get;private set;}
        internal float Across => Mathf.Pow(Mathf.Clamp01((Age-Descent)/Travel),2);
        internal bool Running => worker!=null || Active && Age<Descent+Travel;
        internal bool Active {get;private set;}
        internal bool Failed {get;private set;}
        internal float Ground {get;private set;}
        ulong terrain;
        uint surveyRevision;
        ShipType hull;
        Task worker;

        internal static bool AtHelm(Expedition game) =>
            !game.AtTitle && !game.Lost && !game.Paused && !game.ChangingSeat &&
            game.Seat==Expedition.Station.Helm && game.Crew?.Visiting!=true && !game.Route.InTransitSpace;

        internal bool Start(Expedition game)
        {
            if(!AtHelm(game) || Running || !game.Drill.Store.SurveyReady || game.InOrbit || !game.weather.TerrainReady ||
                game.Local.Clearance>game.ObservedHull.OreRange) return false;
            Clear();
            hull=game.ObservedHull;
            surveyRevision=game.Drill.Store.SurveyRevision;
            terrain=OceanWorld.GroundKey(OceanWorld.World);
            Reach=hull.OreRange;
            Origin=new Place(OceanWorld.World,game.Latitude*OceanWorld.Radius,
                game.SurfaceAngle*OceanWorld.Radius,game.Local.Position.y);
            Ground=OceanWorld.Height(Origin.East,Origin.North);
            Descent=Mathf.Clamp((float)(Origin.Level-Ground)/1200,.16f,1);
            Travel=1.3f+Reach/1800;
            game.Drill.Finder.Scan(Origin,Reach,game.Drill.Store,beds);
            worker=Task.Run(Find);
            return true;
        }

        // The active terrain is initialized by Weather. Only the worker
        // touches the private lists and height field until it has finished.
        void Find()
        {
            PulseVeins.Search(Origin.World,Origin.East,Origin.North,Reach,veins);
            Land.Prepare(Origin,Reach);
        }

        bool Collect()
        {
            try { worker.GetAwaiter().GetResult(); return true; }
            catch(Exception ex)
            {
                Debug.LogException(ex);
                Failed=true;
                return false;
            }
            finally { worker=null; }
        }

        internal void Clear()
        {
            if(worker!=null) Collect();
            hull=null;
            returns.Clear();
            Active=Failed=false;
            Age=0;
            Count=Target=0;
            picked=false;
        }

        void Add(Expedition game,Echo echo)
        {
            var site=echo.Site;
            echo.Ground=OceanWorld.Height(site.East,site.North);
            echo.Distance=Expedition.Course(game,Origin.Latitude,Origin.Longitude,site.Latitude,site.Longitude).magnitude;
            echo.Arrives=Descent+Travel*Mathf.Sqrt(Mathf.Min(1,echo.Distance/Reach));
            returns.Add(echo);
        }

        void Solid(Expedition game,in Lode body)
        {
            if(PulseVeins.Depleted(Origin.World,body)) return;
            var at=new Place(Origin.World,body.x,body.z,0);
            if(PulseVeins.Outcrop(Origin.World,body,out double x,out double z))
            {
                var strike=new Place(Origin.World,x,z,0);
                if(Expedition.Course(game,Origin.Latitude,Origin.Longitude,strike.Latitude,strike.Longitude).sqrMagnitude<=Reach*Reach)
                    at=strike;
            }
            Add(game,new Echo { Name=Ore.Of(body.ore).Name, Solid=body, Site=at });
        }

        internal void Tick(Expedition game)
        {
            if(hull==null) return;
            if(game.AtTitle || game.Lost || game.InOrbit || game.Route.InTransitSpace || game.Crew?.Visiting==true ||
                game.ObservedHull!=hull || !game.weather.TerrainReady ||
                !game.Drill.Store.SurveyReady || surveyRevision!=game.Drill.Store.SurveyRevision ||
                OceanWorld.World!=Origin.World || OceanWorld.GroundKey(Origin.World)!=terrain)
            {
                Clear();
                return;
            }
            if(game.Halted || Failed) return;
            if(worker!=null)
            {
                if(!worker.IsCompleted || !Collect()) return;
                foreach(var body in veins) Solid(game,body);
                foreach(var pool in beds)
                    Add(game,new Echo { Name=Pool.Name(pool.Kind), Pool=pool, Site=pool.Place });
                returns.Sort((a,b)=>a.Distance.CompareTo(b.Distance));
                Active=true;
            }
            Age=Mathf.Min(Age+Time.deltaTime,Descent+Travel+GlowSeconds+1);
            while(Count<returns.Count && Age>=returns[Count].Arrives)
            {
                var hit=returns[Count++];
                if(Prefer(returns[Target],hit,hull,picked)) Target=Count-1;
                if(!hit.Liquid && game.RevealOre(hit.Solid,Origin,Reach,out double x,out double z))
                {
                    hit.Site=new Place(Origin.World,x,z,0);
                    hit.Ground=OceanWorld.Height(x,z);
                }
            }
            for(int i=Count-1;i>=0;i--)
            {
                var hit=returns[i];
                if(!hit.Liquid || game.Drill.Store.Used(hit.Pool)<hit.Pool.Stock) continue;
                returns.RemoveAt(i);
                Count--;
                if(i<Target || Target>=Count) Target=Mathf.Max(0,Target-1);
            }
        }
    }
}
