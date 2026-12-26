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
        public readonly Customs Inspection=new();
        public CourierManifest Freight => Crew?.Visiting==true ? Crew.VisitingFreight : Manifest;
        public int FreightPeer => Crew?.Active==true ? Crew.LocalPeer : 0;
        public bool FreightLanded => Crew?.Visiting==true ? Crew.FreightLanded :
            !AtTitle && !Lost && !Route.Active && !Route.Assisting && !Route.Waiting &&
            !InOrbit && !Hovering && !WaterSite && !Local.Tumbling && !steps.Overturned && PilotSpeed<1;

        int freightSlot;
        FreightAction freightAction;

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
            bool delivery=job.LoadedOnce && OceanWorld.World==job.Destination;
            if(delivery && Depot.Terminal(job.Slot) is Transform site)
            {
                // In low visibility the terminal can be beyond sight of the steps.
                Vector3 toward=site.position-transform.position;
                var relative=transform.InverseTransformDirection(toward);
                string turn=relative.z< -Mathf.Abs(relative.x)?"Behind":
                    Mathf.Abs(relative.x)<relative.z*.35f?"Ahead":relative.x<0?"Left":"Right";
                return $"{job.Name}    Depot {toward.magnitude:0} m    {turn}";
            }
            return Outside ? $"{job.Name}    Return to ship    Rack {job.Slot+1}" :
                $"{job.Name}    Rack {job.Slot+1} beside the hatch";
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
            Inspection.Tick(this,dt);
            Journey.Tick(this,dt);
        }

        // Airframe meshes and collision caches are built in Awake. Keep
        // the preview site and weather across one scene reload.
        static uint? nextSite;
        static bool nextStorm,resuming;
        uint siteSeed;
        public string JourneyError {get;private set;}

        public void ChooseShip(bool sounder)
        {
            if(!AtTitle || Sounder.Active==sounder || Crew.Connecting) return;
            nextSite=siteSeed;
            nextStorm=StormDeparture;
            Sounder.Select(sounder);
            SceneManager.LoadScene(gameObject.scene.buildIndex);
        }

        public void NewJourney()
        {
            if(!AtTitle || Crew.Connecting) return;
            BeginSession();
            Journey.Start(this,siteSeed);
        }

        public void ContinueJourney()
        {
            if(!AtTitle || Crew.Connecting || !Journey.Available) return;
            if(Sounder.Active!=Journey.SavedSounder || siteSeed!=Journey.Seed)
            {
                resuming=true;
                nextSite=Journey.Seed;
                Sounder.Select(Journey.SavedSounder);
                SceneManager.LoadScene(gameObject.scene.buildIndex);
                return;
            }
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
            if(!resuming) return;
            resuming=false;
            ContinueJourney();
        }
    }
}
