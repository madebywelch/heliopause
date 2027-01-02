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
            internal bool ScopeOnly(ShipType ship) => Liquid && !(Pool.Seep && Strata.Regional(Pool.World)) && ship!=ShipType.Turnstone &&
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
        readonly List<Lode> surveyed=new();
        Matter wanted;
        Place? known;
        bool kept;
        Echo objective;
        readonly List<Echo> returns=new();
        internal Echo this[int i] => returns[i];
        internal int Count {get;private set;}
        internal int Target {get;private set;}
        internal bool Returning;
        bool picked;
        internal bool FollowingSelection => picked && !Returning;
        internal void Select(int index)
        {
            Target=index;
            Returning=false;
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
            (game.Seat==Expedition.Station.Helm || game.avionics && game.avionics.ReadingGlass) &&
            game.Crew?.Visiting!=true && !game.Route.InTransitSpace;

        // Seconds down to the ground and seconds out to the rim.
        internal static (float descent,float travel) Pace(double height,float reach) =>
            (Mathf.Clamp((float)height/1200,.16f,1),1.3f+reach/1800);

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
            (Descent,Travel)=Pace(Origin.Level-Ground,Reach);
            game.Drill.Finder.Scan(Origin,Reach,game.Drill.Store,beds);
            wanted=game.PinnedOre();
            known=null;
            // A second pulse from elsewhere must not trade the find the quest
            // already leads to for one that is nearer by now.
            kept=false;
            if(wanted!=Matter.Air && game.Map.Guidance(Origin.World) is { Kind:PlaceKind.Ore } lead && lead.Name==Crafting.Plain(wanted))
            {
                kept=true;
                known=new Place(Origin.World,Metre(lead.Latitude*OceanWorld.Radius),Metre(lead.Longitude*OceanWorld.Radius),0);
            }
            else if(Origin.World==0 && wanted is Matter.Graphite or Matter.Quartz or Matter.Copper)
            {
                // A new guest has no private pins yet. The host's landing survey
                // still describes the same ground for everyone.
                string ore=Crafting.Plain(wanted);
                float best=float.PositiveInfinity;
                void Consider(double lat,double lon)
                {
                    float distance=Expedition.Course(game,Origin.Latitude,Origin.Longitude,lat,lon).sqrMagnitude;
                    if(distance>=best) return;
                    best=distance;
                    known=new Place(0,Math.Round(lat*OceanWorld.Radius),Math.Round(lon*OceanWorld.Radius),0);
                }
                for(int i=0;i<game.Map.SurfacePinCount(0);i++)
                {
                    var pin=game.Map.Place(0,i);
                    if(pin.Kind==PlaceKind.Ore && LandingSite.SurveyName(pin.Latitude,pin.Longitude)==ore)
                        Consider(pin.Latitude,pin.Longitude);
                }
                if(game.Crew is { Active:true })
                    foreach(var (name,lat,lon) in LandingSite.Showings(LandingSite.Host))
                        if(name==ore) Consider(lat,lon);
            }
            worker=Task.Run(Find);
            return true;
        }

        // Survey pins stand on whole metres. Undo the rounding of the angle, so
        // the same pin is found again.
        static double Metre(double x) => Math.Abs(x-Math.Round(x))<1e-4?Math.Round(x):x;

        // The active terrain is initialized by Weather. Only the worker
        // touches the private lists and height field until it has finished.
        void Find()
        {
            PulseVeins.Search(Origin.World,Origin.East,Origin.North,Reach,veins);
            surveyed.Clear();
            if(known is Place mark) Strata.Near(mark.World,mark.East,mark.North,2,surveyed);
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
            Returning=picked=false;
            objective=null;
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
            bool surface=Strata.Regional(Origin.World) && body.ore is Matter.Iron or Matter.Copper or Matter.Quartz or Matter.Graphite;
            var at=new Place(Origin.World,body.x,body.z,0);
            if(PulseVeins.Outcrop(Origin.World,body,out double x,out double z))
            {
                var strike=new Place(Origin.World,x,z,0);
                if(Expedition.Course(game,Origin.Latitude,Origin.Longitude,strike.Latitude,strike.Longitude).sqrMagnitude<=Reach*Reach)
                    at=strike;
                else if(surface) return;
            }
            else if(surface)
                return;
            if(body.ore==wanted && known is Place mark && Under(body,mark)) at=mark;
            Add(game,new Echo { Name=Ore.Of(body.ore).Name, Solid=body, Site=at });
        }

        // Match a dipping sheet to the shallow column the pilot can dig.
        static bool Under(in Lode body,in Place mark)
        {
            double x=mark.East-body.x,z=mark.North-body.z;
            if(Math.Abs(x)>body.Girth || Math.Abs(z)>body.Girth || body.show<=0 || body.rich<=0) return false;
            float top=OceanWorld.IntactHeight(mark.World,mark.East,mark.North,0)-body.y;
            for(float depth=.25f;depth<=6;depth+=.25f)
                if(body.Holds(new((float)x,top-depth,(float)z),depth)) return true;
            return false;
        }

        static bool WantsSeep(Expedition game) => Strata.Regional(OceanWorld.World) && !game.Creative &&
            !game.QuestsHidden && game.QuestPin==Quest.Oil && !game.QuestDone(Quest.Oil) &&
            game.Pack.Store.Holds(Inventory.Tool.Canister)>0 && !game.CarryingOil;

        void QuestReturn(Expedition game)
        {
            if(wanted==Matter.Air) return;
            foreach(var hit in returns)
            {
                if(hit.Solid.ore!=wanted) continue;
                if(kept && known is Place lead && Math.Abs(hit.Site.East-lead.East)<1 && Math.Abs(hit.Site.North-lead.North)<1)
                {
                    objective=hit;
                    return;
                }
                if(objective==null || hit.Distance<objective.Distance) objective=hit;
            }
            // The kept find may lie beyond this pulse. An emptied one gives way to the nearest.
            if(objective!=null && !kept || known is not Place mark) return;
            foreach(var body in surveyed)
            {
                if(body.ore!=wanted || !Under(body,mark) || PulseVeins.Depleted(mark.World,body)) continue;
                objective=new Echo { Name=Ore.Of(wanted).Name,Solid=body,Site=mark };
                Add(game,objective);
                break;
            }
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
                QuestReturn(game);
                foreach(var pool in beds)
                    Add(game,new Echo { Name=Pool.Name(pool.Kind), Pool=pool, Site=pool.Place });
                returns.Sort((a,b)=>a.Distance.CompareTo(b.Distance));
                if(WantsSeep(game)) objective=returns.Find(hit=>hit.Pool.Seep);
                Active=true;
            }
            Age=Mathf.Min(Age+Time.deltaTime,Descent+Travel+GlowSeconds+1);
            while(Count<returns.Count && Age>=returns[Count].Arrives)
            {
                var hit=returns[Count++];
                if(Prefer(returns[Target],hit,hull,picked)) Target=Count-1;
                if(hit==objective && !picked && AtHelm(game) && game.avionics.OreMode && (hit.Liquid?WantsSeep(game):game.PinnedOre()==wanted))
                {
                    Select(Count-1);
                    // The pulse describes the lens. Bring a canister to the wet edge.
                    var goal=hit.Liquid?new Place(0,hit.Pool.East+4,hit.Pool.North+4,0):hit.Site;
                    game.Map.FollowOre(Origin.World,goal.Latitude,goal.Longitude,hit.Liquid?"Oil":Crafting.Plain(wanted));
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
