using UnityEngine;
using UnityEngine.SceneManagement;

namespace Heliopause
{
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public sealed partial class Expedition
    {
        public readonly FreightRoute Guidance=new();
        public readonly FreightRack Rack=new();
        public readonly FreightDepot Depot=new();
        public CourierManifest Freight => Crew?.Visiting==true ? Crew.VisitingFreight : Manifest;
        public int FreightPeer => Crew?.Active==true ? Crew.LocalPeer : 0;
        public bool FreightLanded => Crew?.Visiting==true ? Crew.FreightLanded :
            !AtTitle && !Lost && !Route.Active && !Route.Assisting && !Route.Waiting &&
            !InOrbit && !Hovering && !WaterSite && !Local.Tumbling && (!steps.Overturned || Local.Embedded) && PilotSpeed<1;

        int freightSlot;
        FreightAction freightAction;

        internal bool AimingAtFreight(int slot) =>
            focus==Use.Freight && freightSlot==slot && freightAction!=FreightAction.Return;

        bool AimFreight(Ray ray)
        {
            if(!Model || Freight==null) return false;
            if(Outside && AimCase(ray)) return true;
            string text;
            bool hit=Outside ? Depot.Aim(this,ray,out freightSlot,out freightAction,out text)
                : Rack.Aim(this,ray,out freightSlot,out freightAction,out text);
            if(!hit) return false;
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
            // The hauler's crates stand under its crane, which is not built yet.
            if(ObservedHull.Plan!=null) return $"{job.Contents}    No crane aboard yet. Set it down on the ground";
            if(ObservedRamp!=null)
                return Outside ? $"{job.Contents}    Stern ramp    Bay {job.Slot+1}" :
                    $"{job.Contents}    Bay {job.Slot+1} aft of engineering";
            return Outside ? $"{job.Contents}    Return to ship    Rack {job.Slot+1}" :
                $"{job.Contents}    Rack {job.Slot+1} beside the hatch";
        }

        void HandleFreight()
        {
            if(freightSlot<0) return;
            bool success=Crew.Visiting ? Crew.RequestFreight(freightSlot,freightAction,freightBed)
                : Manifest.Act(this,freightSlot,freightAction,FreightPeer,freightBed,freightSpot);
            if(!success) SwitchSound(false);
            else if(sounds) sounds.Cargo(freightAction is FreightAction.Secure or FreightAction.Release or FreightAction.Strap or FreightAction.Unstrap);
            if(success && freightAction==FreightAction.SetDown && Freight[freightSlot] is { } put) Notify(put.Contents+" stays here until somebody picks it up",2.4f);
            if(!success) Notify(freightAction is FreightAction.Strap or FreightAction.Unstrap?"Cargo changed. Check the bed.":"Cargo changed. Check the bay.",1.8f);
            else if(!Crew.Visiting && freightAction==FreightAction.Deliver) Notify(Manifest.Message);
        }

        void TickFreight(float dt)
        {
            Guidance.Tick(this,dt);
            Depot.Tick(this,dt);
            TickCells(dt);
            Rack.Tick(this,dt);
            Garage.Track();
            Cases.Draw();
            Journey.Tick(this,dt);
        }

        // Choosing a ship changes only the picture. Commit the choice when
        // gameplay needs its collision, damage and boarding geometry.
        internal enum Departure { Title, Solo, Resume, Crew }
        static Departure nextDeparture;
        static uint? nextSite;
        static bool nextStorm;
        uint siteSeed;
        public string JourneyError {get;private set;}

        public void ChooseShip(ShipType ship)
        {
            if(Boarding || Crew.Connecting || nextSite.HasValue || ship==PreviewShip || !CanChooseShip) return;
            chosen=ship;
            if(view) view.Choose(ship);
            if(ship==Fleet.Active) ShipPack.Ahead.Drop();
        }

        // What the next scene starts with.
        void Order(Departure action,ShipType ship,uint seed)
        {
            nextSite=seed;
            nextStorm=StormDeparture;
            nextDeparture=action;
            Fleet.Select(ship);
        }

        bool PrepareFlight(Departure action,ShipType ship,uint seed)
        {
            if(!AtTitle || Crew.Connecting || nextSite.HasValue) return false;
            if(Fleet.Active==ship && siteSeed==seed && !spent) return true;
            Order(action,ship,seed);
            SceneManager.LoadScene(gameObject.scene.buildIndex);
            return false;
        }

        public void OpenCrew()
        {
            // A crew meets at a new landing, never at the port of a solo flight.
            if(atPort && !spent && PreviewShip==Fleet.Active) MoveSite(FreshSeed());
            if(PrepareFlight(Departure.Crew,PreviewShip,atPort?FreshSeed():siteSeed)) Crew.OpenMenu();
        }

        public void NewJourney()
        {
            if(!PrepareFlight(Departure.Solo,PreviewShip,siteSeed)) return;
            BeginSession();
            Journey.Start(this,siteSeed);
        }

        public void ContinueJourney()
        {
            if(!Journey.Available || !PrepareFlight(Departure.Resume,Journey.SavedShip,Journey.Seed)) return;
            BeginSession();
            if(Journey.Resume(this)) return;
            OpenTitle();
            JourneyError="Could not restore the last flight";
        }

        void ShowDeparture()
        {
            OpenTitle();
            if(nextStorm) SelectDeparture(true);
            nextStorm=false;
            var action=nextDeparture;
            nextDeparture=Departure.Title;
            var carried=WayIn.Carried;
            WayIn.Carried=null;
            if(carried!=null) Adopt(carried);
            else if(action==Departure.Resume) ContinueJourney();
            else if(action==Departure.Solo) NewJourney();
            else if(action==Departure.Crew) Crew.OpenMenu();
        }
    }
}
