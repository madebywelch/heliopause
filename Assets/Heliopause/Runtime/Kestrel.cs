using UnityEngine;

namespace Heliopause
{
    public static class Kestrel
    {
        // Older flight replays use the original four contact patches. Select the
        // airframe once, before any terrain, physics or rendering cache is built.
        internal static readonly ShipType Rig = System.Environment.GetEnvironmentVariable("HELIOPAUSE_SHIP") switch
        {
            "Kestrel" or "Sounder" => ShipType.Kestrel,
            "Surveyor" => ShipType.Surveyor,
            _ => !Application.isEditor || !Application.isBatchMode ? ShipType.Kestrel : ShipType.Surveyor
        };
        public static bool Active => Fleet.Active!=ShipType.Surveyor;
        public static readonly Vector3 Spawn = ShipType.Kestrel.Deck.Spawn;
    }

    public sealed partial class Expedition
    {
        public KestrelModel Model {get;private set;}
        public KestrelInterior Interior {get;private set;}
        internal VesselLighting VesselLights {get;private set;}
        public MarineField Marine {get;private set;}
        public readonly StarMap Map=new();
        public readonly CourierManifest Manifest=new();

        void Awake()
        {
            if(!weather) return;
            if(!Kestrel.Active)
            {
                WalkHull.BuildSurveyor(weather.transform);
                return;
            }
            // Preserve the authored systems and audio routes. Remove only the old
            // physical surfaces before adding Kestrel's independent pressure hull.
            var ship=weather.transform;
            foreach(var part in ship.GetComponentsInChildren<MeshRenderer>(true))
                part.enabled=false;
            foreach(var light in ship.GetComponentsInChildren<Light>(true))
                light.enabled=false;
            foreach(var shape in ship.GetComponentsInChildren<Collider>(true))
                shape.enabled=false;
            Model=KestrelModel.Load(ship);
            Hull=Model.Type;
            Manifest.Fit(Hull);
            KestrelWalk.Build(ship);
            KestrelHelm.Mount(Model);
            steps.Initialize(this,Model);
            damage.skin.GetComponent<LandingGear>().Initialize(Model,weather.landscape,this);
            weather.exhaust.UseKestrel(Model);
            var controller=GetComponent<CharacterController>();
            controller.enabled=false;
            transform.SetPositionAndRotation(Kestrel.Spawn,Quaternion.identity);
            controller.enabled=true;
            Physics.SyncTransforms();
        }

        void MoveHatch()
        {
            if(Model) steps.Slide(slide);
            else
            {
                hatch.position=closed+HatchTravel(slide);
                seal.enabled=slide<.98f;
            }
        }

        bool surveyCamera;
        float savedAzimuth, savedElevation;
        void Survey(bool held)
        {
            held &= !AtTitle && !Paused && !Lost && !Pack.Open && !Map.Open &&
                !ChangingSeat && Seat!=Station.Berth && !Crew.MenuOpen && !Crew.Visiting;
            if(held==damage.Surveying) return;
            damage.SetSurvey(this,held);
            if(damage.Surveying)
            {
                surveyCamera=!Outside && !Exterior;
                if(!surveyCamera) return;
                pointer.Release();
                savedAzimuth=azimuth;
                savedElevation=elevation;
                Exterior=true;
                azimuth=-44;
                elevation=19;
            }
            else if(surveyCamera)
            {
                surveyCamera=false;
                Exterior=false;
                azimuth=savedAzimuth;
                elevation=savedElevation;
                eyes.transform.localPosition=Seat switch
                {
                    Station.Helm=>HelmEye,
                    Station.Window=>Model?HelmEye:new(0,1.21f,0),
                    _=>new(0,Height,.11f)
                };
                eyes.transform.localRotation=Quaternion.Euler(pitch,0,0);
            }
        }
    }
}
