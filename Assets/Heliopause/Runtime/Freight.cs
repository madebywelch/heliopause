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
            !InOrbit && !Hovering && !WaterSite && !Local.Tumbling && !steps.Overturned && PilotSpeed<1;

        int freightSlot;
        FreightAction freightAction;

        internal bool AimingAtFreight(int slot) =>
            focus==Use.Freight && freightSlot==slot && freightAction!=FreightAction.Return;

        bool AimFreight(Ray ray)
        {
            if(!Model || Freight==null) return false;
            string text;
            bool hit=Outside ? Depot.Aim(this,ray,out freightSlot,out freightAction,out text)
                : Rack.Aim(this,ray,out freightSlot,out freightAction,out text);
            if(!hit) return false;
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
                Vector3 toward=site.position-transform.position;
                var relative=transform.InverseTransformDirection(toward);
                string turn=relative.z< -Mathf.Abs(relative.x)?"Behind":
                    Mathf.Abs(relative.x)<relative.z*.35f?"Ahead":relative.x<0?"Left":"Right";
                return $"{job.Contents}    Depot {toward.magnitude:0} m    {turn}";
            }
            if(ObservedRamp!=null)
                return Outside ? $"{job.Contents}    Stern ramp    Bay {job.Slot+1}" :
                    $"{job.Contents}    Bay {job.Slot+1} aft of engineering";
            return Outside ? $"{job.Contents}    Return to ship    Rack {job.Slot+1}" :
                $"{job.Contents}    Rack {job.Slot+1} beside the hatch";
        }

        void HandleFreight()
        {
            if(freightSlot<0) return;
            bool success=Crew.Visiting ? Crew.RequestFreight(freightSlot,freightAction)
                : Manifest.Act(this,freightSlot,freightAction,FreightPeer);
            SwitchSound(success);
            if(!success) Notify("Cargo changed. Check the bay.",1.8f);
            else if(!Crew.Visiting && freightAction==FreightAction.Deliver) Notify(Manifest.Message);
        }

        void TickFreight(float dt)
        {
            Guidance.Tick(this,dt);
            Depot.Tick(this,dt);
            Rack.Tick(this,dt);
            Journey.Tick(this,dt);
        }

        // A preview changes only rendering. Commit the choice when gameplay
        // needs the corresponding collision, damage and boarding geometry.
        enum Departure { Title, Solo, Resume, Crew }
        static Departure nextDeparture;
        static uint? nextSite;
        static bool nextStorm;
        static bool nextReveal;
        static bool Launching => nextDeparture is Departure.Solo or Departure.Resume;
        uint siteSeed;
        public string JourneyError {get;private set;}

        public void ChooseShip(bool sounder)
        {
            if(!AtTitle || EnteringWorld || Crew.Connecting || nextSite.HasValue || sounder==PreviewSounder || titlePreview==null) return;
            titlePreview.Select(sounder);
        }

        bool PrepareFlight(Departure action,bool sounder,uint seed)
        {
            if(!AtTitle || Crew.Connecting || nextSite.HasValue) return false;
            if(Sounder.Active==sounder && siteSeed==seed) return true;
            if(Model && Sounder.Active!=sounder && !CanChooseShip) return false;
            nextSite=seed;
            nextStorm=StormDeparture;
            nextDeparture=action;
            Sounder.Select(sounder);
            if(EnteringWorld && action==Departure.Solo)
            {
                // Keep drawing the selected hull over its original landing
                // until the physical version is ready to activate.
                nextReveal=true;
                entry.Load=SceneManager.LoadSceneAsync(gameObject.scene.buildIndex);
            }
            else SceneManager.LoadScene(gameObject.scene.buildIndex);
            return false;
        }

        public void OpenCrew()
        {
            if(PrepareFlight(Departure.Crew,PreviewSounder,siteSeed)) Crew.OpenMenu();
        }

        public void NewJourney()
        {
            if(!PrepareFlight(Departure.Solo,PreviewSounder,siteSeed)) return;
            BeginSession();
            Journey.Start(this,siteSeed);
        }

        public void ContinueJourney()
        {
            if(!Journey.Available || !PrepareFlight(Departure.Resume,Journey.SavedSounder,Journey.Seed)) return;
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
            bool reveal=nextReveal;
            nextReveal=false;
            if(action==Departure.Solo && reveal) RequestWorldEntry();
            else if(action==Departure.Resume) ContinueJourney();
            else if(action==Departure.Solo) NewJourney();
            else if(action==Departure.Crew) Crew.OpenMenu();
        }
    }
}
