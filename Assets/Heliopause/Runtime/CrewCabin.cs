using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        // The deck is always the walking frame, including on a moving vessel.
        // Sample actual displacement because a tilted exterior uses GravityMotor
        // instead of the character controller.
        Vector3 lastFeet, walkingVelocity;
        double lastWalkTime=-1;

        internal CrewFrame CaptureShip()
        {
            var feet=transform.position;
            bool seated=Seat==Station.Helm || Model && Seat==Station.Window;
            double now=Time.timeAsDouble;
            if(now!=lastWalkTime)
            {
                var dt=(float)(now-lastWalkTime);
                walkingVelocity=lastWalkTime>=0 && dt>0 && Seat==Station.Walking ?
                    (feet-lastFeet)/dt : Vector3.zero;
                if(walkingVelocity.sqrMagnitude>60*60) walkingVelocity=Vector3.zero;
                lastWalkTime=now;
                lastFeet=feet;
            }
            var core=Power.Reactor;
            var frame=new CrewFrame
            {
                World=OceanWorld.World, Latitude=Latitude, Longitude=SurfaceAngle,
                Altitude=InOrbit?Path.Altitude:Local.Position.y, Epoch=BinarySystem.Time,
                Rotation=Rotation, Velocity=InOrbit?Path.LocalVelocity:Local.Velocity,
                Orbit=InOrbit, Warp=Warp, Holding=Holding, Afloat=Afloat,
                Landed=!InOrbit && !Hovering && !WaterSite, Gear=GearDown,
                Lights=systems.IsOn("Landing"),
                Ramp=steps.Deployment, RampPitch=steps.Incline, RampExtension=steps.Reach,
                RampFallback=steps.Fallback, RampStowed=steps.ManuallyStowed, RampBlocked=steps.Blocked,
                RampProgress=CargoRamp?.Progress??0, RampSlope=CargoRamp?.SlopeDegrees??0,
                RampRequested=RampRequested, BayOpen=Bay.Door.Open, BayProgress=Bay.Door.Progress,
                CargoDoorOpen=Bay.CargoDoor?.Open==true, CargoDoorProgress=Bay.CargoDoor?.Progress??0,
                WetOpen=joinery.WetOpen, WetProgress=joinery.WetProgress,
                DeckLight=systems.IsOn("Deck"), DoorsLocked=DoorsLocked,
                Door=HatchAperture, HatchOpen=open, Engine=EngineOn, Limiter=Limiter,
                Output=Output, Spool=EngineSpool, Translation=Translation,
                Drive=weather.exhaust.ChamberDrive, Integrity=damage.Integrity,
                Air=Atmosphere.Capture(), Water=systems.Water, Plumbing=systems.Plumbing,
                Power=PowerPercent, Draw=PowerDraw,
                ReactorOn=core?.Enabled??false, ReactorBoost=core?.Overdrive??false,
                ReactorCooling=core?.Cooling??false, ReactorHeat=core?.Heat??0, ReactorKW=core?.OutputKW??0,
                Feet=feet, Facing=seated?PilotSeat.Facing(feet):transform.rotation,
                Walking=walkingVelocity, Pitch=pitch, Seated=seated,
                Crouched=Feet.Crouched, Outside=Outside, Lost=Lost,
                Floating=Walk.Floating, Hauling=Walk.Hauling, Gripping=Walk.Gripping, Rail=(int)Walk.Line.On, Line=Walk.Line.On==Lifeline.Rail.None?0:Mathf.Min(64,Walk.Line.Out)
            };
            CrewMotion.Normalize(ref frame);
            Route.CapturePassage(ref frame);
            return frame;
        }

        // Keep the actual parked flight, ephemeris and battery objects. They
        // contain contact, navigation and charge state that cannot be recreated
        // exactly from a network frame.
        ProximityFlight parkedFlight;
        Orbit parkedPath;
        Transfer parkedRoute;
        PowerSupply parkedPower;
        Quaternion parkedRotation;
        bool parkedBoarding;

        CrewMotion cabinMotion;
        internal CrewFrame ObserverShip => cabinMotion.Current;

        internal void Ride(in CrewFrame snapshot,bool boarding)
        {
            if(!CrewFrame.Valid(snapshot)) return;
            bool first=parkedFlight==null;
            if(first)
            {
                foreach(var vehicle in Vehicles) vehicle.Visit();
                parkedFlight=Local;
                parkedPath=Path;
                parkedRoute=Route;
                parkedPower=Power;
                parkedRotation=Rotation;
                parkedBoarding=this.boarding;
                Local=new();
                Path=new();
                Route=new();
                Power=new(Model?new Reactor():null);
                steps.enabled=false;
                systems.enabled=false;
            }
            bool changed=first || boarding || OceanWorld.World!=snapshot.World;
            var frame=cabinMotion.Sample(snapshot,Time.unscaledTimeAsDouble,changed);
            bool warp=Route.Active;
            OceanWorld.World=frame.World;
            frame.Epoch=BinarySystem.Time;
            InOrbit=frame.Orbit;
            Local.Follow(frame);
            if(InOrbit) Path.Follow(frame);
            Route.Follow(frame,Path);
            if(warp!=Route.Active) sounds.Warp(Route.Active);
            bool live=Power.Live;
            Power.Follow(frame);
            bool wasOpen=!seal.enabled;
            ApplyCabin(frame,changed,live!=Power.Live);
            // The wire names the destination. Range, angle and lane follow
            // from the pose, so a passenger reads what the captain reads.
            if(InOrbit) Route.Observe(Path,Attitude,Warp);
            // Outside includes the moving stern treads. Only return a walker
            // to the aisle if the ground under them has left the ship.
            // In orbit a guest who leaves the deck is on a line instead.
            bool stranded=!frame.Landed && Outside && !frame.Orbit &&
                Crew.VisitingRamp?.IsRider(transform.position)!=true;
            if(first || boarding || (Seat!=Station.Walking && !(Model && Seat==Station.Window)) || stranded ||
                wasOpen && seal.enabled && InHatch(transform.position))
                EnterAisle(frame.Feet,true);
        }

        internal void ReturnToShip(in CrewFrame home)
        {
            if(parkedFlight==null) return;
            if(Route.Active) sounds.Warp(false);
            bool live=Power.Live;
            Local=parkedFlight;
            Path=parkedPath;
            Route=parkedRoute;
            Power=parkedPower;
            Local.Reclaim(parkedRotation);
            parkedFlight=null;
            parkedPath=null;
            parkedRoute=null;
            parkedPower=null;
            OceanWorld.World=home.World;
            InOrbit=home.Orbit;
            // Keep the parked flight's unwrapped basis. The sky and weather
            // continued advancing during the visit.
            var current=home;
            current.Rotation=parkedRotation;
            ApplyCabin(current,true,live!=Power.Live);
            boarding=parkedBoarding;
            steps.enabled=true;
            systems.enabled=true;
            EnterAisle(default,false);
        }

        void ApplyCabin(in CrewFrame frame,bool changed,bool powerChanged)
        {
            StopTurn(frame.Rotation.normalized*Quaternion.Inverse(Local.SeaRotation));
            Warp=frame.Warp;
            GearDown=frame.Gear;
            Holding=frame.Holding;
            Leveling=false;
            Torque=Vector2.zero;
            RollTorque=0;
            FlightInput=Translation=frame.Translation;
            if(EngineOn!=frame.Engine && !changed) sounds.Ignition(frame.Engine);
            EngineOn=frame.Engine;
            EngineSpool=frame.Spool;
            Output=frame.Output;
            Limiter=frame.Limiter;
            Cruising=Boosting=ThrustCut=AtLimit=false;
            surge=limitHeld=0;
            if(EngineOn && !engines.isPlaying) engines.Play();
            MixEngine(Time.deltaTime);

            if(open!=frame.HatchOpen && !changed) sounds.Hatch(frame.HatchOpen);
            open=frame.HatchOpen;
            // The wire carries the visible aperture. Invert the easing once
            // so the sliding mesh and seal use the ordinary hatch stroke.
            slide=frame.Door is 0 or 1 ? frame.Door : .5f-Mathf.Sin(Mathf.Asin(1-2*frame.Door)/3);
            MoveHatch();
            steps.Follow(frame);
            if(Crew.VisitingRamp is CargoRamp ramp)
            {
                ramp.Pose(frame.RampProgress,frame.RampSlope);
                ramp.LightWork(frame.DeckLight);
                ramp.Bed(this,FreightLanded,Time.deltaTime);
                // Keep the deck under a passenger even while a map or pack
                // consumes movement input. RiderMotion can apply only once.
                if(Seat==Station.Walking && !ChangingSeat) Feet.Ride(ramp);
            }
            Bay.Door.Follow(frame.BayOpen,frame.BayProgress,changed);
            Bay.CargoDoor?.Follow(frame.CargoDoorOpen,frame.CargoDoorProgress,changed);
            joinery.FollowWet(frame.WetOpen,frame.WetProgress,changed);
            damage.Follow(frame);
            RefillingSuit=false;
            RestoreAir(frame.Air);
            systems.FollowWater(frame.Water,frame.Plumbing,changed?0:Time.deltaTime);
            Crew.Get<CrewSystems>()?.Follow(changed,powerChanged);

            Sun=SolarSystem.Observe(this);
            if(changed) weather.Airflow.Tick(0,Altitude,OceanWorld.Point(Latitude,SurfaceAngle));
        }

        internal static Vector3 Aisle(Vector3 captain)
        {
            if(Kestrel.Active) return Mathf.Abs(captain.z-Kestrel.Spawn.z)<.9f ? new(0,.04f,6) : Kestrel.Spawn;
            var feet=new Vector3(0,.035f,-2.72f);
            if(Mathf.Abs(captain.z-feet.z)<.9f) feet.z=-.86f;
            return feet;
        }

        void EnterAisle(Vector3 captain,bool visiting)
        {
            // Cancel any seat transition before swapping reference frames.
            Walk.Release();
            if(Bunk.Moving) Bunk=new Berth(this,motor);
            Seat=Station.Walking;
            SetStation(Station.Walking);
            motor.enabled=false;
            var feet=visiting?Aisle(captain):Model?Kestrel.Spawn:new Vector3(0,.035f,-1.82f);
            if(visiting) yaw=0;
            if(steps.Overturned && Feet.TryExit(true,out var ceiling)) feet=ceiling;
            transform.position=feet;
            transform.rotation=Feet.Facing(yaw);
            motor.enabled=!Feet.GravityWalk;
            RefreshAir();
            lastWalkTime=-1;
            previousVelocity=InOrbit?Path.LocalVelocity:Local.Velocity;
            spring=springRate=Vector2.zero;
        }
    }

    // Replay one short network interval in the pilot's tangent frame. Stop
    // at the last known pose if packets stall. Predicting past it can carry a
    // passenger through the ground after the captain has already landed.
    internal struct CrewMotion
    {
        const double Circle=2*Math.PI, Pole=Math.PI*.5;
        CrewFrame start;
        double lastTick, epoch, began, span;
        internal CrewFrame Current { get; private set; }

        // Local contact simulation can travel beyond ±π or either pole.
        // Reflecting latitude and shifting longitude to the opposite meridian
        // reverses both horizontal axes of the tangent frame. Deck coordinates
        // (including passenger motion and thruster demands) stay unchanged.
        static void AcrossPole(ref CrewFrame frame)
        {
            frame.Latitude=(frame.Latitude>0?Math.PI:-Math.PI)-frame.Latitude;
            frame.Longitude+=Math.PI;
            var halfTurn=new Quaternion(0,1,0,0);
            frame.Rotation=halfTurn*frame.Rotation;
            frame.Velocity=halfTurn*frame.Velocity;
        }

        internal static void Normalize(ref CrewFrame frame)
        {
            frame.Latitude=Math.IEEERemainder(frame.Latitude,Circle);
            if(Math.Abs(frame.Latitude)>Pole) AcrossPole(ref frame);
            frame.Longitude=Math.IEEERemainder(frame.Longitude,Circle);
        }

        internal CrewFrame Sample(in CrewFrame target,double now,bool reset)
        {
            if(reset || epoch!=target.Epoch)
            {
                start=Current;
                double step=target.Epoch-epoch;
                double seconds=step;
                bool continuous=!reset && now>lastTick && now-lastTick<.25 &&
                    seconds>0 && seconds<=.25 && target.World==start.World &&
                    target.Warp==start.Warp && target.Orbit==start.Orbit &&
                    target.InTransfer==start.InTransfer && target.Afloat==start.Afloat &&
                    target.Landed==start.Landed;
                if(continuous && target.InTransfer)
                    continuous=target.TargetWorld==start.TargetWorld && target.TransferTime>=start.TransferTime &&
                        target.TransferDuration==start.TransferDuration;
                if(continuous && !target.InTransfer)
                {
                    var speed=Math.Max(start.Velocity.magnitude,target.Velocity.magnitude);
                    continuous=CrewCoordinates.Distance(start,target)<=3+2*step*target.Warp*speed;
                }
                span=continuous?Math.Min(seconds,.125):0;
                began=lastTick;
                epoch=target.Epoch;
            }
            lastTick=now;
            var pose=target;
            if(span>0 && now-began<span)
            {
                double u=Math.Clamp((now-began)/span,0,1);
                float t=(float)u;
                double angle=Math.IEEERemainder(target.Longitude-start.Longitude,Circle);
                // Interpolate across the pole in a common tangent basis to
                // avoid a spurious half-turn and a momentary stop.
                if(Math.Abs(angle)>Pole && start.Latitude*target.Latitude>0)
                {
                    AcrossPole(ref pose);
                    angle=Math.IEEERemainder(pose.Longitude-start.Longitude,Circle);
                }
                pose.Longitude=start.Longitude+u*angle;
                pose.Latitude=start.Latitude+u*(pose.Latitude-start.Latitude);
                pose.Altitude=start.Altitude+u*(target.Altitude-start.Altitude);
                pose.Epoch=start.Epoch+u*(target.Epoch-start.Epoch);
                pose.Velocity=Vector3.Lerp(start.Velocity,pose.Velocity,t);
                pose.Rotation=Quaternion.Slerp(start.Rotation,pose.Rotation,t);
                Normalize(ref pose);
                pose.Drive=Mathf.Lerp(start.Drive,target.Drive,t);
                pose.Door=Mathf.Lerp(start.Door,target.Door,t);
                pose.Ramp=Mathf.Lerp(start.Ramp,target.Ramp,t);
                pose.RampSlope=Mathf.Lerp(start.RampSlope,target.RampSlope,t);
                pose.RampPitch=Mathf.Lerp(start.RampPitch,target.RampPitch,t);
                pose.RampExtension=Mathf.Lerp(start.RampExtension,target.RampExtension,t);
                pose.RampProgress=Mathf.Lerp(start.RampProgress,target.RampProgress,t);
                pose.BayProgress=Mathf.Lerp(start.BayProgress,target.BayProgress,t);
                pose.CargoDoorProgress=Mathf.Lerp(start.CargoDoorProgress,target.CargoDoorProgress,t);
                pose.WetProgress=Mathf.Lerp(start.WetProgress,target.WetProgress,t);
                if(target.InTransfer) pose.TransferTime=Mathf.Lerp(start.TransferTime,target.TransferTime,t);
            }
            return Current=pose;
        }
    }

    public sealed partial class ProximityFlight
    {
        internal void Follow(in CrewFrame frame)
        {
            Follows=true;
            if(Embedded && frame.Landed && frame.World==OceanWorld.World && Math.Abs(frame.Altitude-altitudeMetres)<.02 &&
                Math.Abs(frame.Latitude-Latitude)+Math.Abs(frame.Longitude-Longitude)<1e-8) return;
            ManualEntry(frame.Latitude,frame.Longitude,frame.Altitude,frame.Velocity);
            // The captain's ship can lie in the ground. Its stroke says so.
            if(frame.Landed && ImpactField.TryPress(frame.World,east,north,HullForm.Current.reach,out _)) Restore(frame.Rotation);
            if(Embedded) return;
            Offshore=frame.Afloat;
            Active=!frame.Orbit && !frame.Landed && !frame.Afloat;
            if(!Active) Clearance=0;
            carried=!frame.Orbit && !frame.Afloat && Sunk(frame.Rotation,HullForm.Current,Vector3.zero,Quaternion.identity);
        }
    }

    public sealed partial class Orbit
    {
        internal void Follow(in CrewFrame frame)
        {
            World=frame.World;
            Epoch=frame.Epoch;
            double lat=frame.Latitude,lon=frame.Longitude;
            position=(OceanWorld.Radius+frame.Altitude)*new double3(
                Math.Sin(lat),Math.Cos(lat)*Math.Cos(lon),Math.Cos(lat)*Math.Sin(lon));
            velocity=Inertial(frame.Velocity);
        }
    }

    public sealed partial class Transfer
    {
        internal void CapturePassage(ref CrewFrame frame)
        {
            frame.TargetWorld=Active || DestinationSet?TargetWorld:-1;
            if(!Active) return;
            frame.InTransfer=true;
            frame.TransferTime=clock;
            frame.TransferDuration=duration;
            frame.ArrivalLatitude=arrival.Latitude;
            frame.ArrivalLongitude=arrival.Angle;
        }

        internal void Follow(in CrewFrame frame,Orbit path)
        {
            int target=selected=frame.TargetWorld;
            Active=frame.InTransfer;
            SetFrame(frame.Orbit?path:null);
            OrbitalHop=Active && target==frame.World && frame.Altitude<=ProximityFlight.DeepAltitude;
            if(!Active) { arrival=null; return; }
            if(arrival==null || arrival.World!=target)
                arrival=new Orbit(frame.ArrivalLongitude,frame.ArrivalLatitude,target);
            clock=frame.TransferTime;
            duration=frame.TransferDuration;
            // Reuse the pilot's curved transit path without integrating it.
            Position(path);
        }
    }

    public sealed partial class HullDamage
    {
        internal void Follow(in CrewFrame frame)
        {
            Integrity=frame.Integrity;
        }
    }

    public sealed partial class PowerSupply
    {
        internal void Follow(in CrewFrame frame)
        {
            energy=CapacityKWh*frame.Power/100;
            Draw=frame.Draw;
            Reactor?.Follow(frame);
        }
    }

    public sealed partial class Reactor
    {
        internal void Follow(in CrewFrame frame)
        {
            Enabled=frame.ReactorOn;
            Overdrive=frame.ReactorBoost;
            Cooling=frame.ReactorCooling;
            heat=frame.ReactorHeat;
            OutputKW=frame.ReactorKW;
        }
    }

    public sealed partial class BoardingSteps
    {
        internal float Reach => extension;
        internal bool ManuallyStowed => manualStow;
        internal bool Blocked => pathBlocked;

        internal void Follow(in CrewFrame frame)
        {
            sampled=false;
            manualStow=frame.RampStowed;
            pathBlocked=frame.RampBlocked;
            Fallback=frame.RampFallback;
            if(Deployment==frame.Ramp && pitch==frame.RampPitch && extension==frame.RampExtension) return;
            pitch=frame.RampPitch;
            extension=frame.RampExtension;
            Deployment=frame.Ramp;
            Pose();
        }
    }
}
