using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        public CrewSession Crew { get; private set; }

        internal CrewFrame DepartWithCrew(uint seed,int dock,double epoch,float weatherTime)
        {
            ImpactField.Reset();
            OceanWorld.World=0;
            var site=CrewCoordinates.Landing(seed,dock);
            BinarySystem.Reset(epoch);
            Local.Park(site);
            StopTurn(site.Pose);
            Sun=SolarSystem.Observe(this);
            Manifest.ReadBalance(true);
            BeginSession();
            if(dock!=0)
                weather.Airflow.Seek(weatherTime,Altitude,OceanWorld.Point(Latitude,SurfaceAngle));
            // The title was paused. Refresh the reserved landing before
            // rendering the first frame, even when deltaTime is still zero.
            weather.Simulate(this,.0001f);
            return CaptureShip();
        }

        internal void CrewNotice(string text) => Notify(text,4);
        internal void CrewHatch() => ToggleHatch();

        // A crew menu releases the pointer. The pilot's throttle, gravity and
        // life support keep running even while the roster is on screen.
        internal void CrewPointer(bool free)
        {
            pointer.Release();
            mouseAim=Vector2.zero;
            free|=Paused || AtTitle;
            Cursor.lockState=free?CursorLockMode.None:CursorLockMode.Locked;
            Cursor.visible=free;
        }

        internal void EndCrew()
        {
            // Reset world, damage and ship systems together, as after a loss.
            SceneManager.LoadScene(gameObject.scene.buildIndex);
        }

        bool CrewInput(Keyboard keyboard)
        {
            if(Crew==null) return false;
            bool wasMenu=Crew.MenuOpen;
            Crew.Tick();
            if(wasMenu && !Crew.MenuOpen) return true;
            bool toggle=keyboard!=null && keyboard.f2Key.wasPressedThisFrame;
            if(Crew.MenuOpen)
            {
                if(toggle || keyboard!=null && keyboard.escapeKey.wasPressedThisFrame)
                    Crew.CloseMenu();
                return true;
            }
            if(!toggle || !Crew.Active || Paused) return false;
            Crew.OpenMenu();
            return true;
        }
    }
}
