using UnityEngine;
using UnityEngine.SceneManagement;

namespace Heliopause
{
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public sealed partial class Expedition
    {
        public readonly FreightRoute Guidance=new();
        public readonly FreightDepot Depot=new();
        public CourierManifest Freight => Crew?.Visiting==true ? Crew.VisitingFreight : Manifest;
        public int FreightPeer => Crew?.Active==true ? Crew.LocalPeer : 0;
        public bool FreightLanded => Crew?.Visiting==true ? Crew.FreightLanded :
            !AtTitle && !Lost && !Route.Active && !Route.Assisting && !Route.Waiting &&
            !InOrbit && !Hovering && !WaterSite && !Local.Tumbling && (!steps.Overturned || Local.Embedded) && PilotSpeed<1;

        int freightSlot;
        FreightAction freightAction;

        internal bool AimingAtFreight(int slot)
        {
            if(focus!=Use.Freight) return false;
            if(slinging==Slinging.Hang) return true;
            // A patch of ground on the walk back is not the loading point.
            if(freightAction==FreightAction.SetDown && SlingPoint(out _)) return false;
            return freightSlot==slot && freightAction is not (FreightAction.Return or FreightAction.Secure);
        }

        internal bool SlingPoint(out Vector3 point)
        {
            point=default;
            if(!Outside || !FreightLanded || Cargo.Slings is not { } slings) return false;
            var bay=slings.Bay;
            int row=slings.Free(bay.tray.center.z);
            if(row<0) return false;
            // Aim at the reachable flank of a free row, not the bed under the hull.
            point=new(bay.Side*bay.Flank,bay.Rim,bay.Row(row));
            return true;
        }

        bool AimFreight(Ray ray)
        {
            if(!Model || Freight==null) return false;
            if(!Outside) return AimStanding(ray);
            // A box that stands in the way of the slings comes first, for empty hands.
            if(Freight.CarriedBy(FreightPeer)==null && AimCase(ray)) return true;
            if(AimSlings(ray)) return true;
            if(AimCase(ray)) return true;
            if(!Depot.Aim(this,ray,out freightSlot,out freightAction,out string text)) return false;
            if((Cells.Held!=null || Home.Carried!=null) && freightSlot>=0)
            {
                freightSlot=-1;
                text=Cells.Held!=null?"Set down the fuel cell first":"Stow the ship cable first";
            }
            Prompt=text;
            focus=Use.Freight;
            return true;
        }

        string CarryingPrompt(Shipment job)
        {
            bool delivery=job.LoadedOnce && CourierManifest.Near(this,job,false);
            if(delivery && Depot.Terminal(job.Slot) is Transform site)
            {
                // In low visibility the terminal can be beyond sight of the steps.
                return $"{job.Contents}    {Bearing("Depot",site.position)}";
            }
            if(!delivery && SlingPoint(out _)) return $"{job.Contents}    Aim low on the side opposite the door";
            return Outside ? $"{job.Contents}    {(ObservedRamp!=null ? "Ship, stern ramp" : "Ship")}" : job.Contents+"    Set it down on any free floor";
        }

        void HandleFreight()
        {
            if(freightSlot<0) { HandleSlings(); return; }
            bool success=freightAction==FreightAction.Secure ? Cargo.SetDown(Freight[freightSlot],freightStand)
                : Crew.Visiting ? Crew.RequestFreight(freightSlot,freightAction,freightBed)
                : Manifest.Act(this,freightSlot,freightAction,FreightPeer,freightBed,freightSpot,default);
            if(!success) Refused();
            else if(sounds) sounds.Cargo(freightAction is FreightAction.Secure or FreightAction.Release or FreightAction.Strap or FreightAction.Unstrap);
            if(success && freightAction==FreightAction.SetDown && Freight[freightSlot] is { } put) Notify(put.Contents+" stays here until somebody picks it up",2.4f);
            if(!success) Notify(freightAction is FreightAction.Strap or FreightAction.Unstrap?"Cargo changed. Check the bed.":freightAction==FreightAction.Secure?"Something is in the way":"Somebody was faster. Look again.",1.8f);
            else if(!Crew.Visiting && freightAction==FreightAction.Deliver && Manifest[freightSlot]==null) Notify(Manifest.Message);
        }

        void TickFreight(float dt)
        {
            Manifest.PumpFreight(this,dt);
            Guidance.Tick(this,dt);
            Depot.Tick(this,dt);
            TickCells(dt);
            Garage.Track();
            Cargo.Tick(this,dt);
            Straps.Settle();
            Cases.Draw();
            Journey.Tick(this,dt);
        }

        internal enum Departure { Title, Solo, Resume, Crew, Settle, Test }
        static Departure nextDeparture;
        static uint? nextSite;
        uint siteSeed;
        public string JourneyError {get;private set;}

        // A new crew visits its host's homes. A new solo flight starts
        // afresh, even if the menu has prepared an older ship to resume.
        internal static int TerrainFor(Departure action) =>
            action is Departure.Crew or Departure.Resume ? Journey.Terrain : ReliefMap.NewFlight;

        internal void SelectTerrain(int revision) => weather.SelectTerrain(revision);

        // What the next scene starts with.
        void Order(Departure action,ShipType ship,uint seed)
        {
            nextSite=seed;
            nextDeparture=action;
            Fleet.Select(ship);
        }

        bool PrepareFlight(Departure action,ShipType ship,uint seed)
        {
            if(!AtTitle || Crew.Connecting || nextSite.HasValue) return false;
            if(Fleet.Active==ship && siteSeed==seed && !spent && TerrainFor(action)==ReliefMap.Revision) return true;
            Order(action,ship,seed);
            SceneManager.LoadScene(gameObject.scene.buildIndex);
            return false;
        }

        public void OpenCrew()
        {
            // A crew meets at a new landing, never at the port of a solo flight or where journeys begin.
            if((atPort || siteSeed==LandingSite.First) && !spent && Fleet.Starter==Fleet.Active) MoveSite(FreshSeed());
            if(PrepareFlight(Departure.Crew,Fleet.Starter,atPort || siteSeed==LandingSite.First?FreshSeed():siteSeed)) Crew.OpenMenu();
        }

        public void NewJourney()
        {
            if(!PrepareFlight(Departure.Solo,Fleet.Starter,siteSeed)) return;
            BeginSession();
            Journey.Start(this,siteSeed);
        }

        // The poor start, at once. The menu goes through RequestJourney.
        internal void SettleOut()
        {
            if(!PrepareFlight(Departure.Settle,Fleet.Starter,LandingSite.First)) return;
            BeginSession();
            Journey.Start(this,siteSeed,true);
            Begin();
        }

        public void ContinueJourney()
        {
            if(!Journey.Available || !PrepareFlight(Departure.Resume,Journey.SavedShip,Journey.Seed)) return;
            BeginSession();
            if(Journey.Resume(this))
            {
                Greet();
                return;
            }
            OpenTitle();
            JourneyError="Could not restore the last flight";
        }

        void ShowDeparture()
        {
            OpenTitle();
            var action=nextDeparture;
            nextDeparture=Departure.Title;
            var carried=WayIn.Carried;
            WayIn.Carried=null;
            if(carried!=null) Adopt(carried);
            else if(action==Departure.Resume) ContinueJourney();
            else if(action==Departure.Solo) NewJourney();
            else if(action==Departure.Settle) SettleOut();
            else if(action==Departure.Crew) Crew.OpenMenu();
        }
    }
}
