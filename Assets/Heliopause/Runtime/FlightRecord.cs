using System;
using UnityEngine;

namespace Heliopause
{
    // A flight at the moment its pilot left. The ship stays where it is and goes on
    // along its orbit without them. Everything else in the save tells what the ship
    // is and carries. This tells where it is, how it is set and where the pilot sleeps.
    [Serializable]
    internal struct FlightRecord
    {
        internal enum Rest { Flying, Landed, Wreck, Buried, Afloat }

        public bool Present;
        // Seconds of the calendar at that moment, in universal time.
        public double Left;
        public VesselCourse Course;
        public int State;
        // On the water: metres below its surface, the list, and still rolling or sinking.
        public float Depth;
        public Vector2 List;
        public bool Rolling;
        // Thrown about by the ground just then.
        public bool Tumbling;
        public ProximityFlight.SkidRecord Skid;
        internal readonly bool Sliding => Lies==Rest.Flying && Course.Way==VesselCourse.Motion.Moored && Skid.Valid;

        public bool Engine, Holding, Cruising, Cut, Gear;
        public float Spool, Limit, Pace;
        [Serializable]
        internal struct HelmPages
        {
            public bool Air, World, Weather, Scan, Ore;
        }
        public HelmPages Pages;
        public Vector3 CruiseDirection;
        public bool CruiseBoost;
        // The chosen world, or -1.
        public int Bound;
        // On one of the great rocks.
        public bool Moored;
        public int Rock;
        public Vector3 Seat;
        public Quaternion Stance;

        public bool Locked, Hatch, Stern, Stowed, Treads;
        // The doors that close behind whoever goes through. Older saves have none.
        public int Closers;
        public float Slide, Steps, Incline, Reach, Ramp, Slope;
        public PilotRecord Pilot;
        public CabinRecord Cabin;
        public VehicleRecord[] Vehicles;

        // Not saved. Seconds since the pilot left, and what became of the ship.
        [NonSerialized] internal double Away;
        [NonSerialized] internal bool Halted;

        internal static double Now => (DateTime.UtcNow-DateTime.UnixEpoch).TotalSeconds;
        internal readonly Rest Lies => (Rest)State;

        internal readonly bool Valid => Course.Valid && (uint)State<=(uint)Rest.Afloat && Left is >=0 and <=1e12 &&
            float.IsFinite(Depth) && List.sqrMagnitude<100000 && Spool is >=0 and <=1 && Limit is >=0 and <=1 && float.IsFinite(Pace) && CruiseDirection.sqrMagnitude<2 &&
            Slide is >=0 and <=1 && Steps is >=0 and <=1 && Ramp is >=0 and <=1 && float.IsFinite(Slope) && float.IsFinite(Incline) && float.IsFinite(Reach) &&
            (!Moored || Seat.sqrMagnitude<1e6f && Quaternion.Dot(Stance,Stance) is >.99f and <1.01f && Rock is >=0 and <10000) && Pilot.Valid && Cabin.Valid && !(Vehicles?.Length>16);

        // On to a later second of the calendar. A clock that was set back stands still.
        internal readonly FlightRecord At(double now)
        {
            var next=After(Math.Max(0,now-Left));
            next.Left=now;
            return next;
        }

        // On to a second of a clock that others keep.
        internal readonly FlightRecord Until(double epoch)
        {
            var next=After(Math.Max(0,epoch-Course.Epoch));
            next.Course.Epoch=epoch;
            return next;
        }

        readonly FlightRecord After(double gone)
        {
            var next=this;
            next.Away+=gone;
            // A ship that came to rest at the end of its fall waits there.
            next.Course=Halted ? Wait(gone) : Course.After(gone,out next.Halted);
            // Its own drive carried a ship that would have fallen without it.
            if(!Halted && next.Halted && Engine && Cruising) (next.Course,next.Halted)=(Wait(gone),false);
            return next;
        }

        readonly VesselCourse Wait(double gone)
        {
            var course=Course;
            course.Epoch=Math.Min(course.Epoch+gone,Ephemeris.End);
            return course;
        }

        // The mark on the ground of a ship that stands or lies on it.
        internal readonly Mooring Mark
        {
            get
            {
                var path=Course.Path;
                double radius=OceanWorld.RadiusOf(Course.World);
                return new Mooring { World=Course.World, East=path.Latitude*radius, North=path.Angle*radius, Deck=(float)Course.Height,
                    Pose=Course.Pose, Buried=Lies!=Rest.Landed || !Gear };
            }
        }
    }

    // What stands open, runs or shines aboard. On hulls with a plan VesselRecord has
    // the lockers and the crane as well.
    [Serializable]
    internal struct CabinRecord
    {
        public bool Present, Isolated, Overdrive, Wet, Cell, Hold;
        public float WetAt, CellAt, HoldAt;
        public bool HasTemperatures;
        // Missing in saves from before the heater counted alone.
        public bool HeaterChosen;
        public ShipAir.Temperatures Temperatures;
        public int Switches, Plumbing;
        public string Fittings;

        internal readonly bool Valid => !Present || WetAt is >=0 and <=1 && CellAt is >=0 and <=1 && HoldAt is >=0 and <=1 && (!HasTemperatures || Temperatures.Valid) &&
            Plumbing is >=0 and <256 && CabinSystems.ValidPlumbing((byte)Plumbing);
    }

    [Serializable]
    internal struct VehicleRecord
    {
        public int Serial;
        public bool Lamps, Service;
        public float Steer;
    }

    // Where a pilot is and how they look out of their eyes, in the frame of the ship.
    // Asleep they are nothing but this.
    [Serializable]
    internal struct PilotRecord
    {
        public bool Present;
        public int Seat; // Expedition.Station
        public Vector3 Feet;
        public float Heading, Gaze;
        public bool Crouched;
        // The ladder he hangs on, counted from one. The door has the first.
        public int Ladder;
        public bool Exterior;
        public float Azimuth, Elevation;
        // The item in the hand, and whether it was put away to sit down.
        public int Hand;
        public bool Idle;
        // The home whose power cable is in the hands.
        public int Cable;
        // In a vehicle: its number, whether it was running, and where it stood.
        public int Ride;
        public bool Running;
        public Vector3 At;
        public Quaternion Pose;
        // Off the ground just then, in metres a second.
        public bool Flying;
        public Vector3 Speed;
        public Line Tether;
        public Fall Overboard;

        // On the line in orbit or in thin air, or left behind by the ship.
        [Serializable]
        internal struct Line
        {
            public bool Present, Left;
            public int Rail;
            public Vector3 At, Speed;
            public float Yaw, Pitch;
            public Quaternion Frame, Wear;
            internal readonly bool Valid => !Present || Rail is >=0 and <=2 && float.IsFinite(Yaw) && float.IsFinite(Pitch) && At.sqrMagnitude<1e8f && Speed.sqrMagnitude<1e6f &&
                Quaternion.Dot(Frame,Frame) is >.99f and <1.01f && Quaternion.Dot(Wear,Wear) is >.99f and <1.01f;
        }

        // Below a ship in the air, falling or on their feet. Metres of the planet.
        [Serializable]
        internal struct Fall
        {
            public bool Present, Afoot;
            public double East, North;
            public float Height;
            public Vector3 Speed;
            public float Yaw, Pitch;
            internal readonly bool Valid => !Present || float.IsFinite(Yaw) && float.IsFinite(Pitch) && Math.Abs(East)<1e8 && Math.Abs(North)<1e8 && Height is >-1000 and <1e6f && Speed.sqrMagnitude<1e6f;
        }

        internal readonly bool Valid => !Present || (uint)Seat<=(uint)Expedition.Station.Riding && Feet.sqrMagnitude<1e10f && float.IsFinite(Heading) && float.IsFinite(Gaze) &&
            float.IsFinite(Azimuth) && float.IsFinite(Elevation) && Hand is >=0 and <256 && Ladder is >=0 and <16 && Tether.Valid && Overboard.Valid &&
            (!Flying || Speed.sqrMagnitude<1e6f) && (Seat!=(int)Expedition.Station.Riding || At.sqrMagnitude<1e10f && Quaternion.Dot(Pose,Pose) is >.99f and <1.01f);
    }

    public sealed partial class Expedition
    {
        // The hull without the swell under it.
        internal Quaternion Steering => Quaternion.Euler(Attitude.y,Attitude.x,Bank);
        // Past the horizontal nothing may set her upright again on Continue.
        internal bool OnHerSide => (Rotation*Vector3.up).y<=0;
        // What the pilot is told once they see the flight again.
        string welcome;
        void Greet()
        {
            if(welcome!=null) Notify(welcome,8);
            welcome=null;
        }

        internal FlightRecord CaptureFlight()
        {
            var flight=new FlightRecord
            {
                Present=true, Left=FlightRecord.Now, Course=VesselCourse.Capture(this),
                Engine=EngineOn, Holding=Holding, Cruising=Cruising, Cut=ThrustCut, Gear=GearDown,
                Pages=Hull==ShipType.Swift && avionics ? avionics.Pages : default,
                Spool=EngineSpool, Limit=Limiter, Pace=cruiseSpeed, CruiseDirection=cruiseDirection, CruiseBoost=cruiseBoost, Bound=Route.Selected,
                Locked=doorsLocked, Hatch=open, Closers=Closers, Stern=RampRequested, Treads=spaceSteps, Slide=slide,
                Ramp=CargoRamp?.Progress??0, Slope=CargoRamp?.SlopeDegrees??0, Pilot=CapturePilot(), Cabin=CaptureCabin(),
                Vehicles=Vehicles.ConvertAll(v=>v.Note()).ToArray()
            };
            (flight.Steps,flight.Stowed,flight.Incline,flight.Reach)=(steps.Deployment,steps.ManuallyStowed,steps.Incline,steps.Reach);
            Debris.Capture(ref flight);
            if(InOrbit) return flight;
            if(Local.Embedded) flight.State=(int)FlightRecord.Rest.Buried;
            else if(Waterborne)
            {
                flight.State=(int)FlightRecord.Rest.Afloat;
                (flight.Depth,flight.List,flight.Rolling)=(Local.WaveHeight-Local.Position.y,Local.Heel,Local.Active);
            }
            else if(!Hovering) flight.State=(int)(FreightLanded && !Local.HullRest && !Local.Bedded && !OnHerSide ? FlightRecord.Rest.Landed : FlightRecord.Rest.Wreck);
            else
            {
                flight.Tumbling=Local.Tumbling || Local.Ploughing;
                flight.Skid=Local.CaptureSkid();
            }
            return flight;
        }

        internal PilotRecord CapturePilot()
        {
            var ride=Seat==Station.Riding ? Mounted : null;
            var pilot=new PilotRecord
            {
                Present=true, Seat=(int)Seat, Feet=Seat==Station.Window ? windowSeat : transform.position, Heading=yaw, Gaze=pitch, Crouched=Feet.Crouched, Ladder=Seat==Station.Walking ? Feet.Ladder : 0,
                Exterior=Exterior, Azimuth=azimuth, Elevation=elevation, Tether=Walk.Capture(), Overboard=Fall.Capture()
            };
            (pilot.Hand,pilot.Idle)=Pack.Grip;
            pilot.Cable=Home.Carried?.Id??0;
            if(Seat==Station.Berth && Bunk.Moving && Bunk.Rising) pilot.Seat=(int)Station.Walking;
            if(Seat==Station.Berth) pilot.Feet=Bunk.Way;
            if(ride!=null) (pilot.Ride,pilot.Running,pilot.At,pilot.Pose)=(ride.Serial,ride.Powered,ride.Root.position,ride.Root.rotation);
            if(ride?.InAir==true) (pilot.Flying,pilot.Speed)=(true,ride.Flight);
            return pilot;
        }

        CabinRecord CaptureCabin()
        {
            var cabin=new CabinRecord
            {
                Present=true, Isolated=Bay.Isolated, Overdrive=Power.Reactor?.Overdrive==true, Wet=joinery.WetOpen, WetAt=joinery.WetProgress,
                Cell=Bay.Door.Open, CellAt=Bay.Door.Progress, Hold=Bay.CargoDoor?.Open==true, HoldAt=Bay.CargoDoor?.Progress??0,
                HasTemperatures=true, HeaterChosen=true, Temperatures=Atmosphere.TemperaturesNow, Switches=(int)systems.SwitchState, Plumbing=systems.Plumbing
            };
            if(Hull.Plan!=null) return cabin;
            var fittings=new byte[joinery.FittingCount];
            if(fittings.Length>0) joinery.CaptureFittings(fittings);
            cabin.Fittings=Convert.ToBase64String(fittings);
            return cabin;
        }

        // Set and not worked, or every door would swing and every relay click again.
        void Furnish(in CabinRecord cabin)
        {
            if(cabin.Present && cabin.HasTemperatures) Atmosphere.FollowHeat(cabin.Temperatures);
            else Atmosphere.WarmStart();
            if(!cabin.Present) return;
            systems.FollowSwitches((uint)CabinSystems.SavedSwitches(cabin.Switches,cabin.HeaterChosen),true);
            systems.FollowWater(systems.Water,(byte)cabin.Plumbing,1);
            if(Bay.Isolated!=cabin.Isolated) Bay.Isolate();
            Bay.FollowIsolator(cabin.Isolated,true);
            if(cabin.Overdrive && Power.Reactor is { Overdrive:false } core) core.ToggleBoost();
            Bay.Door.Follow(cabin.Cell,cabin.CellAt,true);
            Bay.CargoDoor?.Follow(cabin.Hold,cabin.HoldAt,true);
            joinery.FollowWet(cabin.Wet,cabin.WetAt,true);
            if(Hull.Plan!=null) return;
            var fittings=new byte[joinery.FittingCount];
            if(fittings.Length>0 && Convert.TryFromBase64String(cabin.Fittings??"",fittings,out int count) && count==fittings.Length)
                joinery.RestoreFittings(fittings);
        }

        // Behind the loading view the machinery runs ahead of the world. Whatever is on
        // its way to where it belongs, a leg, a stair, a lid or a visor, arrives before
        // anybody looks. New machines need nothing for that but to move with time.
        const float Swift=.5f, Lead=16;
        float ahead, hasten=1;
        internal float Calm(float dt) => dt/hasten;
        bool Arrived => ahead<=0;
        void Hasten()
        {
            hasten=Mathf.Max(1,Time.timeScale);
            if(ahead<=0) return;
            ahead-=Time.deltaTime;
            Time.timeScale=ahead>0 ? Mathf.Clamp(Swift/Mathf.Max(.001f,Time.captureDeltaTime>0 ? Time.captureDeltaTime : Time.unscaledDeltaTime),1,100) : 1;
        }

        // What began to sound meanwhile was over before anybody could hear it. Loops go on.
        void Quieten()
        {
            foreach(var source in FindObjectsByType<AudioSource>())
                if(source.isPlaying && !source.loop && sounds?.Scoring(source)!=true) source.Stop();
        }

        // The vessel alone, for the ground behind the menu and for the flight itself.
        internal void Stand(in FlightRecord flight)
        {
            var course=flight.Course;
            BinarySystem.Reset(course.Epoch);
            OceanWorld.World=course.World;
            InOrbit=false;
            if(flight.Lies is FlightRecord.Rest.Landed or FlightRecord.Rest.Wreck or FlightRecord.Rest.Buried)
            {
                SetDown(flight.Mark);
                Local.Lie(flight.Lies==FlightRecord.Rest.Wreck,(Rotation*Vector3.up).y>.82f);
                return;
            }
            var path=course.Path;
            StopTurn(course.Pose);
            if(flight.Lies==FlightRecord.Rest.Flying && (course.Way==VesselCourse.Motion.Crossing || path.Altitude>=Squall.TopFor(path.World)))
            {
                Local.Exit();
                Path=path;
                InOrbit=true;
                return;
            }
            // The path itself where the ship still falls freely.
            if(course.Way==VesselCourse.Motion.Moored) Local.ManualEntry(path.Latitude,path.Angle,path.Altitude,path.LocalVelocity);
            else Local.ManualEntry(path);
            if(flight.Sliding) Local.RestoreSkid(flight.Skid,flight.Tumbling);
            else if(flight.Tumbling) Local.Clear();
        }

        // On its mark, at the angle it had there.
        internal void SetDown(in Mooring port)
        {
            var site=LandingSite.Recover(port,keepBerths:Crew?.Active==true);
            Local.Park(site);
            StopTurn(site.World==port.World && site.East==port.East && site.North==port.North
                ? port.Buried ? port.Pose : Quaternion.FromToRotation(port.Pose*Vector3.up,site.Normal)*port.Pose : site.Pose);
        }

        void Reopen(in FlightRecord flight)
        {
            GearDown=flight.Gear;
            damage.skin.GetComponent<LandingGear>().Restore(GearDown);
            gearApproachWarned=false;
            ClearMessages();
            doorsLocked=flight.Locked;
            Closers=flight.Closers&(1<<Doors)-1;
            open=flight.Hatch;
            slide=flight.Slide;
            MoveHatch();
            spaceSteps=flight.Treads;
            steps.Settle(flight.Steps,flight.Stowed,flight.Incline,flight.Reach,flight.Pilot.Ladder>0);
            RampRequested=flight.Stern && CargoRamp!=null;
            CargoRamp?.Pose(flight.Ramp,flight.Slope);
        }

        // The swell and the drives, once the ship knows what still works.
        void Restart(in FlightRecord flight)
        {
            Furnish(flight.Cabin);
            if(flight.Vehicles!=null) foreach(var saved in flight.Vehicles) Owned(saved.Serial)?.Resume(saved);
            if(flight.Lies==FlightRecord.Rest.Afloat) Local.Moor(this,flight.Depth,flight.List,flight.Rolling);
            Limiter=flight.Limit;
            if(Hull==ShipType.Swift && avionics) avionics.RestorePages(flight.Pages);
            ThrustCut=flight.Cut;
            // In the air nothing holds a ship but its own lift, so it waits in a hover.
            bool aloft=flight.Lies==FlightRecord.Rest.Flying && !InOrbit && flight.Course.Way==VesselCourse.Motion.Moored && !flight.Sliding;
            bool able=Power.Live && damage.Integrity>0 && !Bay.Isolated && Mass.LiftAt(Altitude)>=Orbit.GravityAt(Altitude);
            EngineOn=able && (aloft || flight.Engine);
            EngineSpool=EngineOn ? aloft ? 1 : flight.Spool : 0;
            if(EngineOn && !engines.isPlaying) engines.Play();
            if(aloft && able)
            {
                bool under=Local.Velocity.sqrMagnitude>100;
                Local.Hang();
                ThrustCut=Cruising=false;
                Holding=true;
                if(under) welcome="YOUR SHIP WAITED HERE   /   HOVERING";
            }
            else
            {
                Holding=flight.Holding && EngineOn;
                Cruising=flight.Cruising && EngineOn && !flight.Halted;
                // Older records have no direction and held forward speed only.
                SetCruise(flight.CruiseDirection,flight.CruiseDirection==Vector3.zero && flight.Pace<SlowestCruise ? 0 : flight.Pace,flight.CruiseBoost);
            }
            if(flight.Halted) welcome=OceanWorld.HasAir(OceanWorld.World) ? $"YOUR ORBIT WAS FALLING   /   {OceanWorld.Name(OceanWorld.World).ToUpperInvariant()} IS CLOSE   /   CLIMB"
                : "YOUR ORBIT WAS FALLING   /   THE GROUND IS CLOSE   /   CLIMB";
        }

        // The course to a world, and the warp if it is still under way.
        void Rejoin(in FlightRecord flight)
        {
            bool warped=flight.Course.Way==VesselCourse.Motion.Crossing;
            Route.Restore(flight.Bound,flight.Course,InOrbit?Path:null);
            Debris.Restore(this,flight);
            if(warped)
            {
                Path=Route.Advance(Path,.0001f,BinarySystem.Time);
                StopTurn(Route.Orientation);
                sounds.Warp(true);
            }
            else if(InOrbit) Route.Observe(Path,Attitude,Warp);
            else Route.Track(Latitude,SurfaceAngle,Altitude);
        }

        internal void Wake(in PilotRecord pilot)
        {
            if(!pilot.Present) return;
            var seat=(Station)pilot.Seat;
            var feet=seat==Station.Walking && !pilot.Tether.Present && !pilot.Overboard.Present
                ? steps.ResumePorch(pilot.Feet) : pilot.Feet;
            float facing=pilot.Heading;
            if(ObservedHull.UtilityRoom && seat is Station.Window or Station.Walking && !pilot.Tether.Present && !pilot.Overboard.Present)
            {
                var clear=Joinery.ResumeStores(ObservedHull,feet,motor);
                if(clear!=feet)
                {
                    seat=Station.Walking;
                    feet=clear;
                    if(ObservedHull==ShipType.Turnstone) facing=90;
                }
            }
            if(seat==Station.Window) windowSeat=pilot.Feet;
            if(seat is Station.Window or Station.Helm)
            {
                SetStation(seat);
                (yaw,pitch)=(pilot.Heading,pilot.Gaze);
                transform.rotation=Quaternion.Euler(0,yaw,0);
            }
            else if(seat==Station.Berth)
            {
                Bunk.Sleep(pilot.Feet);
                Seat=Station.Berth;
                (yaw,pitch)=(pilot.Heading,pilot.Gaze);
            }
            else if(seat!=Station.Riding || !Drive(pilot))
            {
                motor.enabled=false;
                (yaw,pitch)=(facing,pilot.Gaze);
                Feet.Reset();
                Feet.Kneel(pilot.Crouched);
                transform.position=feet;
                transform.rotation=Feet.Facing(yaw);
                motor.enabled=!Feet.GravityWalk;
                if(pilot.Tether.Present && (InOrbit || Hovering && Model)) Walk.Resume(pilot.Tether);
                else if(pilot.Overboard.Present && Hovering) Fall.Resume(pilot.Overboard);
                else if(pilot.Ladder>0) Feet.Regain(pilot.Ladder);
            }
            eyes.fieldOfView=ViewAngle;
            if(Seat==Station.Berth) Bunk.Tick(0,ref yaw,ref pitch);
            else if(!Walk.Floating && !Fall.Loose && Seat!=Station.Riding) eyes.transform.localRotation=Quaternion.Euler(pitch,0,0);
            Pack.Regrip(pilot.Hand,pilot.Idle,Seat);
            Home.Grasp(pilot.Cable);
            (Exterior,azimuth,elevation)=(pilot.Exterior && Seat!=Station.Berth,pilot.Azimuth,pilot.Elevation);
        }

        bool Drive(in PilotRecord pilot)
        {
            if(Owned(pilot.Ride) is not Vehicle ride || !ride.Reseat(pilot.At,pilot.Pose,pilot.Running,pilot.Flying?pilot.Speed:null)) return false;
            driving=ride;
            motor.enabled=false;
            Feet.Reset();
            if(suit) suit.gameObject.SetActive(false);
            Seat=Station.Riding;
            (yaw,pitch)=(pilot.Heading,pilot.Gaze);
            transform.SetPositionAndRotation(pilot.At,pilot.Pose);
            return true;
        }

        // Far above the ground there is none to lay out.
        bool Groundless => (InOrbit || OverGround>=OceanWorld.LocalRange) && Fall?.Active!=true;
    }

    public abstract partial class Vehicle
    {
        internal VehicleRecord Note() => new() { Serial=Serial, Lamps=Headlamp, Service=Servicing, Steer=steer };

        internal void Resume(in VehicleRecord saved)
        {
            Headlamp=saved.Lamps;
            if(float.IsFinite(saved.Steer)) steer=saved.Steer;
            if(saved.Service && !Servicing) ToggleService();
        }

        // Its driver never got out.
        internal bool Reseat(Vector3 position,Quaternion rotation,bool running,Vector3? flight=null)
        {
            if(Riding || !Owned) return false;
            DisconnectService();
            Fetch();
            bool rolled=Loose;
            Rest(position,rotation);
            Loose=rolled;
            if(!rolled && flight is Vector3 way) Throw(way);
            game.Manifest.Rejoin(Serial);
            Riding=true;
            mountedFrame=Time.frameCount;
            chassis.enabled=false;
            Powered=running && charge>0 && flood.Runs;
            ShowFreight();
            if(game.pilot) rider??=new TrikeRider(game.pilot,Frame);
            rider?.Show(Frame.Fork);
            return true;
        }
    }

    internal sealed partial class HomeField
    {
        internal void Grasp(int id)
        {
            if(id==0 || Ledger.Find((byte)id) is not { } site || !site.Cable.Free && !site.Cable.Lies) return;
            site.Cable=new HomeCable { Carrier=game.FreightPeer, Ship=-1, Lever=site.Cable.Lever, Count=site.Cable.Count, Spot=site.Cable.Spot };
        }
    }

    public sealed partial class Inventory
    {
        internal (int tool,bool idle) Grip => ((int)equipped,resting);

        internal void Regrip(int tool,bool idle,Expedition.Station seat)
        {
            place=seat;
            resting=idle;
            equipped=tool!=0 && Array.Exists(Store.Slots,s=>(int)s.Item==tool) ? (Tool)tool : Tool.None;
        }
    }
}
