using UnityEngine;

namespace Heliopause
{
    // Anything with wheels that a suited pilot can drive. The spec holds the
    // numbers, the model draws it, and this class is the only thing that moves
    // it. The owner is the ship it came with, the serial its place in that
    // ship's fleet, so a pilot can own any number and every pair is unique.
    public abstract partial class Vehicle : System.IDisposable
    {
        private protected readonly Expedition game;
        internal readonly VehicleSpec Spec;
        internal readonly ushort Serial;
        readonly BoxCollider chassis;
        readonly VehicleCells bays;
        readonly VehicleBed bed;
        readonly FloraField flora;
        TrikeRider rider;
        private protected Vector3 skid;
        private protected float speed,steer;
        bool blocked;
        int mountedFrame;
        private protected SternGate Ramp => game.CargoRamp;
        private protected VehicleHold Hold => Frame.Hold;
        internal VehicleModel Frame { get; }
        public Transform Root => Frame.Root;
        internal TrikeTether Tether { get; }
        internal SnowCoat Coat { get; }
        internal bool Owned => Root && game && !game.Lost && !game.AtTitle && game.Crew is { Visiting:false, Connecting:false } &&
            (!game.Crew.Active || game.Crew.Me.Trike);
        // Within reach of hands, eyes and ears. One left on another planet is not.
        public bool Available => Owned && Here;
        internal float Steer => steer;
        internal float Speed => speed;
        internal float Impact {get;private set;}
        internal float Throttle {get;private set;}
        internal bool Braking {get;private set;}
        public bool Powered {get;private set;}
        public bool Riding {get;private set;}
        // Two removable fuel cells, one drawer each side. The ledger keeps the
        // charge with the cell, wherever it is carried next.
        public const float BatteryKWh=(float)(CellLedger.Bays*FuelCell.Capacity);
        private protected CellLedger Ledger => game.Cells.Ledger;
        private protected int Peer => game.FreightPeer;
        private protected double charge => Ledger.Stored(CellPlace.Bay,Peer,Serial);
        public float ChargeKWh => (float)charge;
        public int Fitted => Ledger.Count(CellPlace.Bay,Peer,vehicle:Serial);
        // One cell cannot deliver the current of two.
        internal float Strength => Ledger.Count(CellPlace.Bay,Peer,true,Serial)==1?.64f:1;
        internal TrikeDash.Bays Gauges => TrikeDash.Bays.Read(Ledger,Peer,Serial);
        internal void ShowCells(float dt) => bays.Tick(Peer,dt);
        public bool Inside => Left==null && Ramp!=null && Hold.Holds(Spec,Root.position,Root.rotation);
        // With the ship, whichever way up it lies.
        internal bool Aboard => Inside || Hung || Caged;
        public bool Docked => !Riding && !InAir && !Hung && Inside && !Loose;
        // Straps from its frame to the rails in the floor of the Dray. Whatever moves it
        // undoes them, so they never hold anybody up.
        bool lashed;
        VehicleLash lash;
        internal bool Lashable => Docked && game.Hull==ShipType.Dray;
        internal bool Lashed { get => lashed && Lashable; set => lashed=value; }
        internal void ShowLash()
        {
            if(Lashed) lash??=new VehicleLash(Frame);
            lash?.Show(Lashed);
        }
        // Left the ship through an open stern. A depot brings it back to its berth.
        internal bool Gone { get; private set; }
        // Far below any deck, where no eye, ray or crewmate meets it.
        static readonly Vector3 Away=new(0,-50000,0);
        internal void Cast()
        {
            DisconnectService();
            ReleaseRider();
            Gone=true;
            chassis.enabled=false;
            Rest(Away,Quaternion.identity);
        }

        // Another vehicle or a wall is in the same place.
        internal bool Crowded
        {
            get
            {
                if(Left!=null) return false;
                Physics.SyncTransforms();
                return Obstructed(Root.position,Root.rotation,out _);
            }
        }
        internal bool Solid { set => chassis.enabled=value && Here; }
        public bool Loaded => bed.Kilograms>0;
        internal float FreightKg => bed.Kilograms;
        // From an empty bed to a full one. The trike has one case or none.
        float Laden => !Loaded ? 0 : Spec.Drive.Graded ? Mathf.Clamp01(FreightKg/Spec.FullBed) : 1;
        internal float Kilograms => Spec.Kilograms(Air,Fitted);
        internal Vector3 Exit { get; private set; }
        internal bool CanDrive => Riding && mountedFrame!=Time.frameCount;
        internal float Air => Tether.Seconds; // Breathing gas aboard.
        internal bool Connected => Tether.Connected; // A live air line to a suit.

        // Electronics, the hub motors and the climb in metres per second. A
        // full pair lasts about half an hour of hard driving on the level.
        internal static double LoadKW(VehicleSpec spec,float drive,float laden,float strength,float rise)
        {
            var use=spec.Use;
            return use.Idle+Mathf.Abs(drive)*((use.Drive+(use.DriveLaden-use.Drive)*laden)*strength+
                (use.Climb+(use.ClimbLaden-use.Climb)*laden)*Mathf.Max(0,rise));
        }

        // Deck coordinates stay fixed as the hull rolls, pitches or enters
        // orbit. Test the whole wheel envelope before authorising takeoff.
        internal static bool InBay(VehicleSpec spec,Vector3 p,Quaternion r) => VehicleHold.Freighter.Holds(spec,p,r);

        public void RestoreCharge(float kWh)
        {
            DisconnectService();
            Ledger.Divide(Peer,float.IsFinite(kWh)?kWh:0,Serial);
        }

        // Back in its own place in the hold.
        internal void Return()
        {
            DisconnectService();
            Fetch();
            var berth=Hold.Start(Spec);
            Rest(berth.position,berth.rotation);
        }

        public bool RestorePark(Vector3 p,Quaternion r) => !Riding && Hold.Holds(Spec,p,r) &&
            Quaternion.Dot(r,r) is >.999f and <1.001f && Place(p,r);

        // Stand on clear deck or ground at rest. The solver takes it from here.
        internal bool Place(Vector3 p,Quaternion r)
        {
            Physics.SyncTransforms();
            if(Obstructed(p,r,out _)) return false;
            DisconnectService();
            Fetch();
            Rest(p,r);
            return true;
        }

        // On all wheels on level ground near a point of the ship's frame.
        internal bool Park(Vector3 near,float yaw)
        {
            Physics.SyncTransforms();
            return Park(near,Quaternion.FromToRotation(Vector3.up,GravityUp)*Quaternion.Euler(0,yaw,0),GravityUp,12,.96f);
        }

        // Level is the least cosine of the slope it may stand on.
        bool Park(Vector3 near,Quaternion yaw,Vector3 up,float reach,float level)
        {
            contact.Reset();
            // Only on dry land.
            if(!Support(near,up,reach,out var ground) || !SeatWheels(ground,yaw,.01f,out var p,out var r) ||
                Vector3.Dot(r*Vector3.up,up)<level || Above(p)<0 || Obstructed(p,r,out _)) return false;
            Rest(p,r);
            return true;
        }

        void Rest(Vector3 p,Quaternion r)
        {
            game.Cargo.Unhook(this);
            Lashed=false;
            Root.SetPositionAndRotation(p,r);
            Frame.Springs.Forget();
            Land();
            velocity=spin=Vector3.zero;
            Loose=false;
            contact.Reset();
            if(Left!=null) Left=Perch.Capture(game,p,r);
        }

        internal bool BlocksRamp
        {
            get
            {
                if(Ramp==null || Inside || !Here) return false;
                var center=Root.position;
                if(Ramp.Blocked(center)) return true;
                // A diagonal crossing can put just one corner on the gate.
                // The chassis collider itself is disabled while riding.
                var half=chassis.size*.5f;
                var fore=Root.forward*half.z;
                var side=Root.right*half.x;
                return Ramp.Blocked(center+fore) || Ramp.Blocked(center-fore) ||
                    Ramp.Blocked(center+fore+side) || Ramp.Blocked(center+fore-side) ||
                    Ramp.Blocked(center-fore+side) || Ramp.Blocked(center-fore-side);
            }
        }
        internal string Guide => Loose ? Resting ? "Rolled over     F   Climb out" : "Rolling" :
            CrewBlocked ? "Crew ahead     Brake or reverse" :
            blocked ? "Path blocked     Reverse or turn" :
            Dead ? Wet ? Spec.Callsign+" drowned     W / S   Push it ashore     F   Dismount" :
                Spec.Callsign+" drowned     W / S   Push     F   Dismount to repair" :
            !flood.Runs ? "Motors flooded     W / S   Push it out to drain     F   Dismount" :
            Filling ? $"Water in motors {100*flood.Motor:0}%     Turn back     F   Dismount" :
            Fitted==0 ? "No fuel cell fitted     W / S   Push     F   Dismount" :
            charge<=0 ? "Fuel cells flat     W / S   Push     F   Dismount" :
            !Powered ? "I   Power on     "+Views+"     F   Dismount" :
            "W / S   Drive     A / D   Steer     Space   Brake     "+Views+"     F   Dismount";
        string Views => game.Behind ? "V   From the seat" : "Option   Display     V   From behind";

        internal Vehicle(Expedition game,VehicleModel frame,int serial)
        {
            this.game=game;
            Frame=frame;
            Spec=frame.Spec;
            frame.Bind(game.Hull.Garage);
            Serial=(ushort)serial;
            contact=new Contact(Spec);
            chassis=frame.Contact();
            flora=game.weather.GetComponent<FloraField>();
            ImpactField.Changed+=Moved;
            GroundLedger.Published+=Moved;
            Tether=new TrikeTether(game,this);
            Coat=frame.Coat;
            bays=new VehicleCells(game.Cells,frame,game.FreightPeer,serial);
            bed=new VehicleBed(game,frame,serial);
            Return();
        }

        internal bool Hit(Ray ray)
        {
            const float reach=2.45f;
            if(!Available || Riding) return false;
            bool solid=Physics.Raycast(ray,out var hit,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            return solid && hit.collider==chassis || bed.Over(ray,solid?hit.distance:reach,out _);
        }

        // What a pilot on foot is offered at the seat.
        internal string Offer
        {
            get
            {
                if(Hung) return $"The {Name} hangs on the crane";
                if(Loose) return Resting ? $"F   Heave the {Name} back over" : "Stand clear";
                if(game.Cells.Held!=null) return $"Fit the fuel cell {(Spec.Straps?"in the side":"below the saddle")} or set it down to {Spec.Verb.ToLowerInvariant()}";
                if(Servicing) return ServicePrompt;
                string service=ServicePrompt, seat=Dead ? $"F   Push {Name}" : game.Manifest.CarriedBy(Peer)!=null ?
                    $"F   Strap case to {Name} and {Spec.Verb.ToLowerInvariant()}" : $"F   {Spec.Verb} {Name}";
                return service.Length>0 ? seat+"     "+service : seat;
            }
        }
        string Name => Spec.Name;

        internal bool Mount()
        {
            CrewBlocked=false;
            if(!Available || Riding || Loose || Hung || Servicing || game.Seat!=Expedition.Station.Walking ||
               !Hit(new Ray(game.eyes.transform.position,game.eyes.transform.forward))) return false;
            ObserveCrew();
            if(CrewInLane(Root.position,Root.rotation))
            {
                CrewBlocked=true;
                return false;
            }
            var job=game.Manifest.CarriedBy(Peer);
            if(Spec.Straps && job!=null && !StrapDown(job)) return false;
            Fetch();
            game.Manifest.Rejoin(Serial);
            Lashed=false;
            Riding=true;
            mountedFrame=Time.frameCount;
            chassis.enabled=false;
            ShowFreight();
            if(game.pilot) rider??=new TrikeRider(game.pilot,Frame);
            Seat();
            return true;
        }

        // The case a driver walks up with goes on the bed first.
        bool StrapDown(Shipment job)
        {
            for(int i=0;i<Spec.Cargo.Length;i++)
                if(game.Manifest.Act(game,job.Slot,FreightAction.Strap,Peer,bed.Number(i))) return true;
            return false;
        }

        // A sheet without straps keeps the case on the manifest in its rider's
        // hands. Only the picture changes, from the glove to the receiver.
        internal void ShowFreight() => bed.Tick(Peer,game.Manifest,!Riding && !Loose && !Hung,Riding?game.Manifest.CarriedBy(Peer):null);
        internal void Stow(int receiver,float kilograms,float condition=1,FreightKind kind=FreightKind.Dispatch) =>
            bed.Stow(receiver,kilograms,condition,kind);

        // A boarding acknowledgement can race the original mount input.
        // Resolve it before replacing the local cabin with the host's.
        internal void Visit()
        {
            // Nobody is left to hold the crane.
            if(Hung && !(Shelf is Pose shelf && Place(shelf.position,shelf.rotation))) Return();
            DisconnectService();
            ReleaseRider();
            bays.Rest();
            Frame.Visible(false);
        }

        internal void ReleaseRider()
        {
            if(Riding) Release(Root.position);
        }

        const string BrakeFirst="Brake before dismounting";
        const string RampMoving="Wait for the ramp to settle";
        const string ExitBlocked="Move to clear ground to dismount";
        internal static bool ExitRefusal(string text) => text is BrakeFirst or RampMoving or ExitBlocked;

        internal bool TryLeave(CharacterController motor,out string reason)
        {
            reason=BrakeFirst;
            if(!CanDrive || InAir || Loose && !Resting || Mathf.Abs(speed)>.38f || skid.sqrMagnitude>.14f) return false;
            reason=RampMoving;
            if(BlocksRamp && Ramp.Moving) return false;
            reason=ExitBlocked;
            ObserveCrew();
            if(!TryExit(motor,out var feet)) return false;
            Release(feet);
            return true;
        }

        void Release(Vector3 feet)
        {
            Powered=Riding=Braking=blocked=CrewBlocked=false;
            Throttle=Impact=0;
            if(!InAir) { speed=0; skid=Vector3.zero; }
            chassis.enabled=true;
            ShowFreight();
            rider?.Hide();
            Frame.Press(0,false,1);
            Frame.SetPower(false,false);
            ReleaseDash();
            Exit=feet;
        }

        internal bool TogglePower()
        {
            if(!Riding || !Powered && (charge<=0 || !flood.Runs)) return false;
            Powered=!Powered;
            return true;
        }

        internal void Tick(Hands k,float dt)
        {
            if(!CanDrive || !(dt>0) || !float.IsFinite(dt)) return;
            ObserveCrew();
            CrewBlocked=false;
            Impact=0;
            Follow(dt);
            OnDash(k,dt);
            Braking=k==null || k.Held(Act.TrikeBrake);
            float drive=Braking?0:k.Throttle;
            float turn=k==null?0:k.Turn;
            if(Powered)
            {
                float rise=game.InOrbit || game.Hovering?0:Vector3.Dot(GravityUp,Root.forward)*speed;
                Ledger.Drain(Peer,dt*LoadKW(Spec,drive,Laden,Strength,rise)/3600,Serial);
                if(charge<=0) Powered=false;
            }
            Throttle=Powered?drive:0;
            Frame.Press(Pushed?drive:Throttle,Braking,dt);
            Frame.SetPower(Powered || Lit,Lit);
            if(Loose) Tumble(dt);
            else Drive(Pushed?drive:Throttle,turn,Braking,dt);
            Frame.Pose();
            Seat();
            (dust??=new WheelDust(game,this)).Tick(skid.magnitude,dt);
        }

        public void Dispose()
        {
            ImpactField.Changed-=Moved;
            GroundLedger.Published-=Moved;
            Tether.Dispose();
            dust?.Dispose();
            lash?.Dispose();
            DisposeDash();
            bays.Dispose();
            bed.Dispose();
            Frame.Dispose();
        }
    }

    // The Sounder's own three wheeler. It takes no more than its rider can carry.
    public sealed class CargoTrike : Vehicle
    {
        internal TrikeModel Model => (TrikeModel)Frame;

        // The trike's own figures, for the wire and the checks.
        internal static double LoadKW(float drive,bool loaded,float strength,float rise) =>
            LoadKW(VehicleSpec.Trike,drive,loaded?1:0,strength,rise);
        internal static bool InBay(Vector3 p) => VehicleHold.Freighter.Holds(p);
        internal static bool InBay(Vector3 p,Quaternion r) => InBay(VehicleSpec.Trike,p,r);
        internal static float SuitGap(Vector3 local) => SuitGap(VehicleSpec.Trike,local);
        internal static Vector3 Soil(Vector3 position,Quaternion rotation,Vector3 tip) => Soil(VehicleHold.Freighter,VehicleSpec.Trike,position,rotation,tip);

        internal CargoTrike(Expedition game):base(game,new TrikeModel(game.weather.transform),0) {}
    }

    // Four wheels, one seat and a bed that two cases stay strapped to.
    public sealed class Drover : Vehicle
    {
        internal Drover(Expedition game):base(game,new DroverModel(game.weather.transform),1) {}
    }
}
