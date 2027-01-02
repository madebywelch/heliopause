using UnityEngine;
using UnityEngine.SceneManagement;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        public CrewSession Crew { get; private set; }

        internal CrewFrame DepartWithCrew(uint seed,int dock,double epoch,float weatherTime,Vector2Int[] berths,Mooring? saved,bool schist,bool beginning)
        {
            GroundLog.Reset();
            Strata.BaySchist=schist;
            OceanWorld.World=0;
            var site=berths==null
                ? LandingSite.ForCrew(seed,dock,saved,beginning,saved==null ? Journey.Homes : null)
                : LandingSite.ForCrew(berths,dock);
            BinarySystem.Reset(epoch);
            Local.Park(site);
            StopTurn(site.Pose);
            Sun=SolarSystem.Observe(this);
            Manifest.ReadBalance(true);
            Forget();
            // The session runs from here on, so the loading view covers it.
            if(view)
            {
                Embark(new WayIn(Departure.Crew,Hull,seed,false){Aboard=true},false);
                view.Mute();
            }
            BeginSession();
            if(dock!=0)
                weather.Airflow.Seek(weatherTime,Altitude,OceanWorld.Point(Latitude,SurfaceAngle));
            // The title was paused. Refresh the reserved landing before
            // rendering the first frame, even when deltaTime is still zero.
            weather.Simulate(this,.0001f);
            return CaptureShip();
        }

        internal void CrewNotice(string text,float seconds=4) => Notify(text,seconds);
        // The eye rests on something that E works.
        internal bool Using => focus!=Use.None;
        internal bool CrewHatchAim(Ray ray,bool outside)
        {
            const float reach=HandReach+ReleaseSlack;
            bool hit=Physics.Raycast(ray,out var surface,reach,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            float clear=hit?surface.distance:reach;
            return Model && steps.ReachShutter(ray,clear,outside) ||
                hit && (surface.collider==seal || steps.IsSwitch(surface.collider)) ||
                open && Mathf.Abs(ray.direction.x)>.35f && steps.HatchBounds.IntersectRay(ray,out float d) &&
                d>0 && d<=reach && (!hit || clear>d);
        }

        internal void CrewHatch(bool requested)
        {
            if(open!=requested)
                ToggleHatch(true);
        }

        // A crew menu releases the pointer. The pilot's throttle, gravity and
        // life support keep running even while the roster is on screen.
        internal void CrewPointer(bool free)
        {
            pointer.Release();
            mouseAim=Vector2.zero;
            SetPointer(free);
        }

        internal void ReloadCrew(ShipType hull,uint seed)
        {
            Order(Departure.Crew,hull,seed);
            SceneManager.LoadScene(gameObject.scene.buildIndex);
        }

        internal void EndCrew(string reason)
        {
            if(Boarding) { way.Fail(reason); return; }
            // Reset world, damage and ship systems together, as after a loss.
            SceneManager.LoadScene(gameObject.scene.buildIndex);
        }

        bool CrewInput(Hands k)
        {
            if(Crew==null) return false;
            bool wasMenu=Crew.MenuOpen;
            Crew.Tick();
            // A remote removal can arrive while the Almanac covers the
            // machine and Pack.Handle won't run before the next draw.
            if(Pack.Open && Pack.LockerSite is { } site && !site.Lockers.ContainsKey(Pack.Locker))
            {
                Pack.Close(this);
                if(Reading)
                {
                    pointerBeforeBook=false;
                    SetPointer(true);
                }
                return true;
            }
            if(wasMenu && !Crew.MenuOpen) return true;
            bool toggle=k?.Down(Act.Crew)==true;
            if(Crew.MenuOpen)
            {
                if(toggle || k?.Down(Act.Menu)==true)
                    Crew.CloseMenu();
                return true;
            }
            if(!toggle || !Crew.Active || Paused) return false;
            Crew.OpenMenu();
            return true;
        }
    }
}
