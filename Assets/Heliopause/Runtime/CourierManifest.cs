using System;
using UnityEngine;

namespace Heliopause
{
    // Stored in the solo ledger and exchanged with the crew. Append only.
    public enum FreightKind { Dispatch, Trade, Premium, Medicinal, Wildlife, Ore, Pillow, BedCase, Satellite }
    // Secured stands anywhere in the ship, Hoisted hangs on her crane. Deck is only
    // read from saves of build 0074, which told a case on the floor from one on a stand.
    // Slung hangs below a ship that has slings, or is on its way there or back.
    public enum FreightStage { Pickup, Carried, Secured, Strapped, Ground, Deck, Hoisted, Slung, Filling, Draining }
    // Secure and Unhook bring a place with them, Hook the place it hangs at.
    public enum FreightAction { Secure=1, Release, Strap=5, Unstrap, SetDown, Lift, Hook, Unhook, Sling, Unsling, SlingAll, UnslingAll, Lash, Unlash, HookVehicle, UnhookVehicle }

    [Serializable]
    public sealed partial class Shipment
    {
        public string Id, Name;
        // Slot is the line of the ledger that it is written on, never a place in the ship.
        public int Slot, Origin, Destination, Fee, Cost, Carrier=-1, Revision;
        public FreightKind Kind;
        public int Grams;
        public FreightStage Stage;
        public float Condition=1;
        public double PickupEast, PickupNorth, DropEast, DropNorth;
        public bool LoadedOnce;
        // While strapped, the receiver of the ship's own vehicle. See VehicleBed.
        // In the slings, its place there.
        public int Bed;
        // How much of its way from the ground into the slings is done, and whether it is
        // being let down again. Rest is where it stands on the ground. See LoadSlings.
        public float Haul;
        public bool Leaving;
        // The ship has gone without the vehicle under it.
        public bool Afield;
        // Where it stands while it is on the ground or with such a vehicle.
        [SerializeField] internal Perch Spot;
        // While secured: a strap holds it to the rails in the floor. See CaseLash.
        public bool Lashed;
        // Where its middle stands in the ship, in ship axes, and how it is turned.
        [SerializeField] internal Vector3 Rest;
        [SerializeField] internal Quaternion Turn=Quaternion.identity;
        internal bool Aboard => Stage is FreightStage.Secured or FreightStage.Hoisted;
        internal Pose Stand => new(Rest,Turn);
        internal bool OnGround => Stage is FreightStage.Ground or FreightStage.Filling or FreightStage.Draining;
        internal bool Away => OnGround || Afield && Stage==FreightStage.Strapped;
        // Older receipts and ordinary ground dispatches pin the terminal only.
        public bool PickupApron;
        bool PickupLeg => Stage==FreightStage.Pickup || !Aboard && !LoadedOnce;
        // Fit to travel, on the deck, on the crane or on a vehicle in the hold.
        internal bool Stowed => Aboard || Stage==FreightStage.Slung || Stage==FreightStage.Strapped && !Afield;
        internal int NextWorld => Away?Spot.World:PickupLeg?Origin:Destination;
        internal const string Isotopes="Isotope samples", OreBox="Ore box";
        internal const int MedicinalSpecies=2;
        bool Premium => Kind==FreightKind.Premium;
        internal string Product => Premium && Name=="Unlicensed isotopes"?Isotopes:Name;
        internal bool Legacy => Premium && Product==Isotopes;
        internal bool Bridge => Kind==FreightKind.BedCase;
        internal const string BedCase="Bed case";
        internal bool Occupies(int receiver) => Bed==receiver || Bridge && Bed+1==receiver;
        internal bool Relay => Kind==FreightKind.Satellite;
        internal Vector3 CaseSize => Relay ? new(.51f,.36f,.31f) : FreightCase.Size;
        internal Transform CaseBody(Transform parent) => Relay ? new SatelliteModel(parent).Case : FreightCase.Build(parent);
        public float Kilograms => Relay ? 20 : Bridge ? Grams/1000f : 5 + Filled*Stuff.LumpKg;
        public string Contents => Relay ? "Satellite   20 kg" : Bridge ? $"{BedCase}   {Kilograms:0.#} kg" : Filled==0?"Empty ore box":$"Ore box   {Kilograms:0} kg";
        internal static int Batch(FreightKind kind) => kind switch
        {
            FreightKind.Medicinal=>40, FreightKind.Wildlife=>4, FreightKind.Premium=>100, _=>1
        };
        internal int Value => Mathf.RoundToInt(Fee*Condition);
        internal void Recall()
        {
            Carrier=-1;
            Stage=FreightStage.Secured;
            Revision++;
        }

        internal Shipment Copy()
        {
            var copy=(Shipment)MemberwiseClone();
            copy.Lumps=(ItemStack[])Lumps?.Clone();
            return copy;
        }
    }

    public sealed partial class CourierManifest
    {
        const string Wallet="Heliopause.Crew.Credits", Receipts="Heliopause.Courier.Receipts";
        public const float Reach=150;
        // Lines of the ledger. Room and weight set the limit in a ship. This one is
        // what a crew sends each other, see CrewSeat.MostCargo.
        internal const int Limit=24;
        readonly Shipment[] slots=new Shipment[Limit];
        public int Capacity => Limit;
        public int Credits {get;private set;}
        public int Count {get;private set;}
        public int SecuredCount
        {
            get
            {
                int count=0;
                foreach(var job in slots) if(job?.Stowed==true) count++;
                return count;
            }
        }
        public bool Unsecured
        {
            get
            {
                foreach(var job in slots) if(job?.Stage==FreightStage.Carried) return true;
                return false;
            }
        }
        public Shipment this[int slot] => (uint)slot<Capacity?slots[slot]:null;
        string message, receipts;
        float until;
        public string Message => Time.unscaledTime<until?message:null;

        public void ReadBalance(bool crew=false) => Credits=Application.isBatchMode?1200:
            Math.Max(0,PlayerPrefs.GetInt(crew?Wallet:"Heliopause.Courier.Credits",1200));

        public Shipment CarriedBy(int peer)
        {
            if(peer>=0)
                foreach(var job in slots)
                    if(job?.Carrier==peer) return job;
            return null;
        }

        internal Shipment Hoisted
        {
            get
            {
                foreach(var job in slots) if(job?.Stage==FreightStage.Hoisted) return job;
                return null;
            }
        }

        internal Shipment SlungAt(int place)
        {
            foreach(var job in slots) if(job?.Stage==FreightStage.Slung && job.Bed==place) return job;
            return null;
        }

        internal Shipment StrappedTo(int bed)
        {
            foreach(var job in slots) if(job?.Stage==FreightStage.Strapped && job.Occupies(bed)) return job;
            return null;
        }

        // The host moves one case between its keeper and the Drover. The caller
        // persists both sides of the transfer together after updating the keeper.
        bool CanHandleBed(Expedition game) => game.Manifest==this && game.FreightLanded &&
            game.Crew is not { Active:true, IsHost:false } && game.Crew?.Visiting!=true &&
            game.Drover is { Liftable:true } && game.Receives(VehicleBed.Receivers) && game.Receives(VehicleBed.Receivers+1);

        internal bool AttachBed(Expedition game,string id,int grossGrams)
        {
            if(!CanHandleBed(game) || Count>=Capacity || !Guid.TryParseExact(id,"N",out var key) || key==Guid.Empty ||
                StrappedTo(VehicleBed.Receivers)!=null || StrappedTo(VehicleBed.Receivers+1)!=null) return false;
            foreach(var other in slots) if(other!=null && string.Equals(other.Id,id,StringComparison.OrdinalIgnoreCase)) return false;
            var job=new Shipment { Id=id, Name=Shipment.BedCase, Kind=FreightKind.BedCase, Grams=grossGrams,
                Origin=-1, Destination=-1, LoadedOnce=true, Stage=FreightStage.Strapped, Bed=VehicleBed.Receivers };
            if(!job.Packed) return false;
            while(slots[job.Slot]!=null) job.Slot++;
            slots[job.Slot]=job;
            Count++;
            game.Drover.ShowFreight();
            return true;
        }

        internal bool DetachBed(Expedition game,string id)
        {
            if(!CanHandleBed(game) || StrappedTo(VehicleBed.Receivers) is not { Bridge:true } job || job.Id!=id) return false;
            Remove(job.Slot);
            game.Drover.ShowFreight();
            return true;
        }

        public Shipment[] Snapshot()
        {
            var copy=new Shipment[Limit];
            foreach(var job in slots) if(job!=null) copy[job.Slot]=job.Copy();
            return copy;
        }

        // Validate the whole replacement before changing a case or the pilot's balance.
        public bool Restore(Shipment[] jobs,int credits)
        {
            if(!ValidCargo(jobs,credits,0,false)) return false;
            Array.Clear(slots,0,slots.Length);
            Count=0;
            foreach(var job in jobs) if(job!=null) { slots[job.Slot]=job.Copy(); Count++; }
            Credits=credits;
            message=null;
            return true;
        }

        internal static bool ValidCargo(Shipment[] jobs,int credits,int focus,bool historical)
        {
            if(jobs==null || jobs.Length>Limit || credits<0 || (uint)focus>=Limit) return false;
            for(int i=0;i<jobs.Length;i++)
            {
                var job=jobs[i];
                if(job==null) continue;
                if(job.Own ? !job.Packed : !historical || !LegacyFreight.Agreed(job)) return false;
                if((uint)job.Slot>=Limit || !Guid.TryParseExact(job.Id,"N",out var id) || id==Guid.Empty ||
                    job.Revision<0 || job.Revision==int.MaxValue || job.Condition is not (>=0 and <=1) ||
                    !job.Bridge && job.Kind!=FreightKind.Pillow && (job.Grams!=0 || (uint)job.Stage>(uint)FreightStage.Slung) ||
                    job.Stage==FreightStage.Deck || job.Away && !job.Spot.Valid ||
                    (job.Aboard || job.Stage==FreightStage.Slung) && !ShipCargo.Within(job.Stand) ||
                    job.Stage==FreightStage.Slung && ((uint)job.Bed>=ShipPlan.Slings.Most || job.Haul is not (>=0 and <=1)) ||
                    job.Stage==FreightStage.Strapped && (uint)job.Bed>=VehicleBed.Receivers*CellLedger.Garage ||
                    (job.Stage==FreightStage.Carried?job.Carrier<0:job.Carrier!=-1)) return false;
                for(int j=0;j<i;j++)
                {
                    var other=jobs[j];
                    if(other!=null && (other.Slot==job.Slot || other.Id==job.Id ||
                        job.Carrier>=0 && other.Carrier==job.Carrier ||
                        job.Stage==FreightStage.Hoisted && other.Stage==job.Stage ||
                        job.Kind==FreightKind.Pillow && other.Kind==FreightKind.Pillow ||
                        job.Stage is FreightStage.Strapped or FreightStage.Slung && other.Stage==job.Stage &&
                            (other.Occupies(job.Bed) || job.Occupies(other.Bed) || job.Kind==FreightKind.Pillow || other.Kind==FreightKind.Pillow))) return false;
                }
            }
            return true;
        }

        static string Docked(Expedition game) =>
            game.Crew?.Visiting==true?"Captain only":!game.FreightLanded?"Land on dry ground":null;

        internal static string ServiceBlock(Expedition game)
        {
            if(game.Crew?.Visiting==true) return "Captain only";
            if(game.AtTitle || game.Lost) return "Service unavailable";
            if(game.Route.Active || game.Route.Waiting || game.Route.Assisting) return "In transit";
            return game.InOrbit || game.Hovering ? null : Docked(game);
        }

        internal static bool Within(FreightAction action) => action is FreightAction.Secure or FreightAction.Release or FreightAction.Hook or FreightAction.Unhook or FreightAction.Lash or FreightAction.Unlash;

        public bool Act(Expedition game,int slot,FreightAction action,int peer,int bed=-1) => Act(game,slot,action,peer,bed,default,default);
        // ShipCargo looks at the place first. This only keeps the books.
        internal bool Act(Expedition game,int slot,FreightAction action,int peer,int bed,in Perch spot,in Pose stand)
        {
            var job=this[slot];
            if(job==null || job.Bridge || peer<0 || game.Lost || game.Crew?.Visiting==true ||
                peer!=game.FreightPeer && game.Crew?.Active!=true ||
                !Within(action) && !(action==FreightAction.Strap && job.Stage==FreightStage.Hoisted) && !game.FreightLanded) return false;
            bool frame=game.Hull==ShipType.Heron;
            bool carrying=job.Stage==FreightStage.Carried && job.Carrier==peer;
            switch(action)
            {
                case FreightAction.Secure:
                case FreightAction.Unhook:
                    if(frame && !carrying) return false;
                    if(action==FreightAction.Secure ? !carrying : job.Stage!=FreightStage.Hoisted) return false;
                    if(!ShipCargo.Within(stand)) return false;
                    (job.Rest,job.Turn)=(stand.position,stand.rotation.normalized);
                    job.Stage=FreightStage.Secured;
                    job.Carrier=-1;
                    break;
                case FreightAction.Hook:
                    if(frame)
                    {
                        if(this!=game.Manifest || !game.ChangeFrame(job,true,peer)) return false;
                        break;
                    }
                    if(Hoisted!=null || game.Cargo.Crane?.Carried!=null || !ShipCargo.Within(stand) || job.Stage!=FreightStage.Secured &&
                        (job.Stage!=FreightStage.Strapped || job.Afield || !game.Receives(job.Bed))) return false;
                    (job.Rest,job.Turn)=(stand.position,stand.rotation.normalized);
                    job.Stage=FreightStage.Hoisted;
                    break;
                case FreightAction.Sling:
                    // LoadSlings has looked at the place and at the ground.
                    if(!carrying && (job.Stage!=FreightStage.Ground || job.Spot.Sunk) || game.Hull.Slings is not { } bay || (uint)bed>=bay.Count ||
                        SlungAt(bed)!=null || !ShipCargo.Within(stand)) return false;
                    if(!carrying) game.Map.Collected(job.Spot,job.Contents);
                    (job.Rest,job.Turn)=(stand.position,stand.rotation.normalized);
                    (job.Stage,job.Bed,job.Haul,job.Leaving)=(FreightStage.Slung,bed,0,false);
                    job.Carrier=-1;
                    break;
                case FreightAction.Unsling:
                    if(job.Stage!=FreightStage.Slung || job.Leaving || !ShipCargo.Within(stand)) return false;
                    (job.Rest,job.Turn)=(stand.position,stand.rotation.normalized);
                    job.Leaving=true;
                    break;
                case FreightAction.Release:
                    if(job.Stage!=FreightStage.Secured || CarriedBy(peer)!=null) return false;
                    job.Stage=FreightStage.Carried;
                    job.Carrier=peer;
                    break;
                case FreightAction.Lash:
                case FreightAction.Unlash:
                    if(job.Stage!=FreightStage.Secured || job.Lashed==(action==FreightAction.Lash)) return false;
                    break;
                case FreightAction.Strap:
                    // Out of a hand, or off the hook of the crane.
                    if(!carrying && job.Stage!=FreightStage.Hoisted || !game.Receives(bed) || StrappedTo(bed)!=null) return false;
                    job.Afield=false;
                    job.Stage=FreightStage.Strapped;
                    job.Bed=bed;
                    job.Carrier=-1;
                    break;
                case FreightAction.Unstrap:
                    if(job.Stage!=FreightStage.Strapped || !game.Receives(job.Bed) || CarriedBy(peer)!=null) return false;
                    job.Stage=FreightStage.Carried;
                    job.Afield=false;
                    job.Carrier=peer;
                    break;
                case FreightAction.SetDown:
                    if(frame && job.Stage==FreightStage.Hoisted)
                    {
                        if(this!=game.Manifest || !game.ChangeFrame(job,false,peer)) return false;
                        break;
                    }
                    if(!carrying || !spot.Valid || spot.Sunk || spot.World!=OceanWorld.World) return false;
                    job.Stage=FreightStage.Ground;
                    job.Spot=spot;
                    job.Carrier=-1;
                    break;
                case FreightAction.Lift:
                    if(job.Stage!=FreightStage.Ground || job.Spot.Sunk || CarriedBy(peer)!=null) return false;
                    game.Map.Collected(job.Spot,job.Contents);
                    job.Stage=FreightStage.Carried;
                    job.Carrier=peer;
                    break;
                default: return false;
            }
            message=null;
            // Whatever else is done with a case, the strap comes off first.
            job.Lashed=action==FreightAction.Lash;
            job.Revision++;
            Persist(game);
            return true;
        }

        // The pilot takes the load directly. The ground winch and crew requests
        // still go through Act, where Unsling needs a place to set it down.
        internal void Unlatch(Expedition game)
        {
            if(this!=game.Manifest || game.SlingLatch() is not Shipment job || this[job.Slot]!=job || job.Bridge) return;
            (job.Stage,job.Carrier,job.Haul)=(FreightStage.Carried,game.FreightPeer,0);
            job.Revision++;
            message=null;
            game.Clamp(false);
            Persist(game);
        }

        // A case that rides into the hold on a vehicle is as good as secured.
        internal void Board(Expedition game,int vehicle)
        {
            foreach(var job in slots)
            {
                if(job?.Stage!=FreightStage.Strapped || !job.Afield || job.Bed/VehicleBed.Receivers!=vehicle) continue;
                job.Afield=false;
                job.Revision++;
                Persist(game);
            }
        }

        public void Recall(int peer)
        {
            var job=CarriedBy(peer);
            if(job==null) return;
            message=null;
            job.Recall();
        }

        // It slid, fell or was put upright. Not worth a write to the save each time.
        internal static void Shifted(Shipment job,in Pose at)
        {
            (job.Rest,job.Turn)=(at.position,at.rotation.normalized);
            job.Lashed=false;
            job.Revision++;
        }

        internal void Lose(Expedition game,int slot)
        {
            if(this[slot] is not Shipment job) return;
            Remove(slot);
            Persist(game);
            Report(job.Contents+" lost",false);
        }

        void Remove(int slot)
        {
            slots[slot]=null;
            Count--;
        }

        // The hardest knock since ShipCargo last asked.
        internal float Struck;
        // The same for what hangs below, which feels the small ones as well.
        internal float Jolt;
        public void Shock(float speed,float time)
        {
            if(Count>0 && float.IsFinite(speed)) Jolt=Math.Max(Jolt,speed);
            if(!float.IsFinite(speed) || speed<=6) return;
            Struck=Math.Max(Struck,speed);
        }
    }
}
