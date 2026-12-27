using UnityEngine;
using UnityEngine.InputSystem;
using static Heliopause.TrikeModel;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        public CargoTrike Trike { get; private set; }

        // The captain owns one vehicle for the lifetime of their Sounder.
        // Boarding changes the observed deck, never the parked trike's owner.
        void EnsureTrike()
        {
            if(CargoRamp!=null && !AtTitle && Crew is { Visiting:false, Connecting:false })
            {
                Cells.Provision();
                Trike??=new CargoTrike(this);
            }
        }

        bool AimTrike(Ray ray)
        {
            if(Trike?.Hit(ray)!=true) return false;
            if(Cells.Held!=null)
            {
                Prompt="Fit the fuel cell below the saddle or set it down to ride";
                return true;
            }
            if(Home.Carried!=null) { Prompt="Stow the ship cable to ride"; return true; }
            focus=Use.Trike;
            string service=Trike.ServicePrompt;
            Prompt=Trike.Servicing ? service :
                (Manifest.CarriedBy(FreightPeer)!=null ? "F   Strap case to trike and ride" : "F   Ride cargo trike")+
                (string.IsNullOrEmpty(service)?"":"     "+service);
            return true;
        }

        void MountTrike()
        {
            if(Seat!=Station.Walking || Trike==null || Cells.Held!=null || Home.Carried!=null) return;
            if(!Trike.Mount())
            {
                if(Trike.Servicing) Notify("R   Disconnect charger and O2",1.8f);
                else if(Trike.CrewBlocked) Notify("Seat occupied",1.8f);
                return;
            }
            motor.enabled=false;
            Feet.Reset();
            if(suit) suit.gameObject.SetActive(false);
            Pack.Hide();
            pointer.Release();
            Seat=Station.Riding;
            eyes.fieldOfView=ViewAngle;
            yaw=0;
            pitch=20;
            focus=Use.None;
            Prompt="";
            SwitchSound(true);
        }

        void TickTrike(Keyboard k,float dt)
        {
            EnsureTrike();
            if(Trike==null) return;
            if(weather.DebugPanel.Open) k=null;
            Trike.ShowCells(dt);
            if(Seat==Station.Walking && focus is Use.Trike or Use.Cell && k!=null && k.rKey.wasPressedThisFrame &&
               !Trike.Riding && (Trike.Docked || Trike.Servicing) &&
               Trike.Hit(new Ray(eyes.transform.position,eyes.transform.forward)))
                Notify(Trike.ToggleService(),1.6f);
            Trike.TickService(dt);
            if(Seat!=Station.Riding)
            {
                Trike.Settle(dt);
                Trike.ServiceDisplay();
                return;
            }
            if(k!=null && Mouse.current is Mouse mouse)
            {
                float zoom=mouse.rightButton.isPressed?27:ViewAngle;
                eyes.fieldOfView=Mathf.Lerp(eyes.fieldOfView,zoom,1-Mathf.Exp(-16*dt));
                if(!pointer.Free && !HelmPointer.Option(k,mouse))
                {
                    var look=mouse.delta.ReadValue()*(Settings.look*eyes.fieldOfView/ViewAngle);
                    yaw=Mathf.Clamp(yaw+look.x,-172,172);
                    pitch=Mathf.Clamp(pitch-look.y,-63,72);
                }
                if(mouse.leftButton.wasPressedThisFrame) SetPointer(false);
            }
            if(k!=null && Trike.CanDrive && k.fKey.wasPressedThisFrame &&
               !Trike.TryLeave(motor,out string reason)) Notify(reason,1.7f);
            Trike.Tick(k,dt);
            if(Trike.Riding)
            {
                Footprints.Roll(this,0,Trike.Gear,dt);
                var root=Trike.Root;
                transform.SetPositionAndRotation(root.position,root.rotation);
                Trike.PlaceEyes(eyes.transform,yaw,pitch,dt);
                Target=Trike.Guide;
                return;
            }

            Seat=Station.Walking;
            eyes.fieldOfView=ViewAngle;
            Target=null;
            transform.position=Trike.Exit;
            var facing=Quaternion.Inverse(Feet.Facing(0))*Trike.Root.rotation;
            yaw=facing.eulerAngles.y;
            pitch=9;
            transform.rotation=Feet.Facing(yaw);
            eyes.transform.SetLocalPositionAndRotation(new(0,Height,.11f),Quaternion.Euler(pitch,0,0));
            motor.enabled=!Feet.GravityWalk;
            if(suit) suit.gameObject.SetActive(true);
            SwitchSound(false);
            Focus();
        }
    }

    public sealed partial class CargoTrike : System.IDisposable
    {
        static readonly Vector3 Park=new(ParkX,Deck,TrikeModel.Berth);
        readonly Expedition game;
        readonly BoxCollider chassis;
        readonly FloraField flora;
        TrikeRider rider;
        Transform caseView;
        Vector3 skid;
        float speed,steer;
        bool blocked;
        float freight;
        int mountedFrame;
        CargoRamp Ramp => game.CargoRamp;
        internal TrikeModel Model { get; }
        internal TrikeTether Tether { get; }
        public Transform Root => Model.Root;
        public bool Available => Root && game && !game.Lost && !game.AtTitle &&
            game.Crew is { Visiting:false, Connecting:false } crew && (!crew.Active || crew.Me.Sounder);
        internal float Steer => steer;
        internal float Speed => speed;
        internal float Impact {get;private set;}
        internal float Throttle {get;private set;}
        internal bool Braking {get;private set;}
        public bool Powered {get;private set;}
        public bool Riding {get;private set;}
        // Two removable fuel cells either side of the spine. The ledger keeps
        // the charge with the cell, wherever it is carried next.
        public const float BatteryKWh=(float)(CellLedger.Bays*FuelCell.Capacity);
        readonly TrikeCells bays;
        CellLedger Ledger => game.Cells.Ledger;
        double charge => Ledger.Stored(CellPlace.Bay,game.FreightPeer);
        public float ChargeKWh => (float)charge;
        public int Fitted => Ledger.Count(CellPlace.Bay,game.FreightPeer);
        // One cell cannot deliver the current of two.
        internal float Strength => Ledger.Count(CellPlace.Bay,game.FreightPeer,true)==1?.64f:1;
        // Electronics, the hub motors and the climb in metres per second. A
        // full pair lasts about half an hour of hard driving on the level.
        internal static double LoadKW(float drive,bool loaded,float strength,float rise) =>
            .42+Mathf.Abs(drive)*((loaded?22.5:19)*strength+(loaded?6:5.1)*Mathf.Max(0,rise));
        internal TrikeDash.Bays Gauges => TrikeDash.Bays.Read(Ledger,game.FreightPeer);
        internal void ShowCells(float dt) => bays.Tick(game.FreightPeer,dt);
        public bool Inside => InBay(Root.position,Root.rotation);
        public bool Docked => !Riding && Inside;
        public bool Loaded => caseView && caseView.gameObject.activeSelf;
        internal Vector3 Exit { get; private set; }
        internal bool CanDrive => Riding && mountedFrame!=Time.frameCount;

        // Deck coordinates stay fixed as the hull rolls, pitches or enters
        // orbit. Test the whole wheel envelope before authorising takeoff.
        internal static bool InBay(Vector3 p) => Mathf.Abs(p.y-Deck)<.12f &&
            Mathf.Abs(p.x)<1.72f && p.z>=-17.08f && p.z< -10.16f;

        internal static bool InBay(Vector3 p,Quaternion r)
        {
            if(!InBay(p) || (r*Vector3.up).y<.996f) return false;
            Vector3 f=r*Vector3.forward,s=r*Vector3.right;
            float x=Mathf.Abs(f.x)*1.1f+Mathf.Abs(s.x)*.52f;
            float z=Mathf.Abs(f.z)*1.1f+Mathf.Abs(s.z)*.52f;
            return Mathf.Abs(p.x)+x<2.19f && p.z-z>=-17.58f && p.z+z< -9.69f;
        }

        public void RestoreCharge(float kWh)
        {
            DisconnectService();
            Ledger.Divide(game.FreightPeer,float.IsFinite(kWh)?kWh:0);
        }

        public bool RestorePark(Vector3 p,Quaternion r)
        {
            if(Riding || !InBay(p,r) || !(Quaternion.Dot(r,r) is >.999f and <1.001f)) return false;
            Physics.SyncTransforms();
            if(Obstructed(p,r,out _)) return false;
            DisconnectService();
            Root.SetPositionAndRotation(p,r);
            Model.Springs.Forget();
            return true;
        }

        internal bool BlocksRamp
        {
            get
            {
                if(Inside) return false;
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
        internal string Guide => CrewBlocked ? "Crew ahead     Brake or reverse" :
            blocked ? "Path blocked     Reverse or turn" :
            Fitted==0 ? "No fuel cell fitted     W / S   Push     F   Dismount" :
            charge<=0 ? "Fuel cells flat     W / S   Push     F   Dismount" :
            !Powered ? "I   Power on     Option   Display     F   Dismount" :
            "W / S   Drive     A / D   Steer     Space   Brake     Option   Display     F   Dismount";

        internal CargoTrike(Expedition game)
        {
            this.game=game;
            var ship=game.weather.transform;
            Model=new TrikeModel(ship);
            Root.SetPositionAndRotation(Park,Quaternion.Euler(0,180,0));
            chassis=Model.Contact();
            flora=ship.GetComponent<FloraField>();
            Tether=new TrikeTether(game,this);
            ImpactField.Changed+=Moved;
            bays=new TrikeCells(game.Cells,Model,game.FreightPeer);
        }

        internal bool Hit(Ray ray) => Available && !Riding &&
            Physics.Raycast(ray,out var hit,2.45f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
            && hit.collider==chassis;

        internal bool Mount()
        {
            CrewBlocked=false;
            if(!Available || Riding || Servicing || game.Seat!=Expedition.Station.Walking ||
               !Hit(new Ray(game.eyes.transform.position,game.eyes.transform.forward))) return false;
            ObserveCrew();
            if(CrewInLane(Root.position,Root.rotation))
            {
                CrewBlocked=true;
                return false;
            }
            Riding=true;
            mountedFrame=Time.frameCount;
            chassis.enabled=false;
            if(game.pilot) rider??=new TrikeRider(game.pilot,Model);
            rider?.Show(Model.Fork);
            // The manifest keeps its one carrier. Only the display changes
            // from the gloved hand to the locked receiver until dismount.
            if(game.Manifest.CarriedBy(game.FreightPeer) is Shipment job)
            {
                if(!caseView) caseView=FreightCase.Build(Model.CargoMount);
                FreightCase.Condition(caseView,job.Condition,job.Kind);
                caseView.gameObject.SetActive(true);
                freight=job.Kilograms;
            }
            return true;
        }

        // A boarding acknowledgement can race the original mount input.
        // Resolve it before replacing the local cabin with the host's.
        internal void Visit()
        {
            DisconnectService();
            ReleaseRider();
            bays.Rest();
            Model.Visible(false);
        }

        internal void ReleaseRider()
        {
            if(Riding) Release(Root.position);
        }

        internal bool TryLeave(CharacterController motor,out string reason)
        {
            reason="Brake before dismounting";
            if(!CanDrive || Mathf.Abs(speed)>.38f || skid.sqrMagnitude>.14f) return false;
            reason="Wait for the ramp to settle";
            if(BlocksRamp && Ramp.Moving) return false;
            reason="Move to clear ground to dismount";
            ObserveCrew();
            if(!TryExit(motor,out var feet)) return false;
            Release(feet);
            return true;
        }

        void Release(Vector3 feet)
        {
            Powered=Riding=Braking=blocked=CrewBlocked=false;
            speed=Throttle=Impact=0;
            skid=Vector3.zero;
            chassis.enabled=true;
            if(caseView) caseView.gameObject.SetActive(false);
            rider?.Hide();
            Model.SetPower(false,false);
            ReleaseDash();
            Exit=feet;
        }

        internal bool TogglePower()
        {
            if(!Riding || !Powered && charge<=0) return false;
            Powered=!Powered;
            return true;
        }

        internal void Tick(Keyboard keys,float dt)
        {
            if(!CanDrive || !(dt>0) || !float.IsFinite(dt)) return;
            ObserveCrew();
            CrewBlocked=false;
            Impact=0;
            Follow(dt);
            OnDash(keys,dt);
            Braking=keys==null || keys.spaceKey.isPressed;
            float drive=Braking?0:(keys.wKey.isPressed?1:0)-(keys.sKey.isPressed?1:0);
            float turn=keys==null?0:(keys.dKey.isPressed?1:0)-(keys.aKey.isPressed?1:0);
            if(Powered)
            {
                float rise=game.InOrbit || game.Hovering?0:Vector3.Dot(GravityUp,Root.forward)*speed;
                Ledger.Drain(game.FreightPeer,dt*LoadKW(drive,Loaded,Strength,rise)/3600);
                if(charge<=0) Powered=false;
            }
            Throttle=Powered?drive:0;
            Model.SetPower(Powered,Powered && Headlamp);
            Drive(charge>0?Throttle:drive,turn,Braking,dt);
            Model.Pose();
            rider?.Show(Model.Fork);
        }

        public void Dispose()
        {
            ImpactField.Changed-=Moved;
            DisposeDash();
            Tether?.Dispose();
            bays?.Dispose();
            Model.Dispose();
        }
    }
}
