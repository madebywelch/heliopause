using System;
using UnityEngine;

namespace Heliopause
{
    // Stored in the solo ledger and exchanged with the crew. Append only.
    public enum FreightKind { Dispatch, Trade, Premium, Medicinal, Wildlife, Ore, Pillow }
    // Secured stands anywhere in the ship, Hoisted hangs on her crane. Deck is only
    // read from saves of build 0074, which told a case on the floor from one on a stand.
    // Slung hangs below a ship that has slings, or is on its way there or back.
    public enum FreightStage { Pickup, Carried, Secured, Strapped, Ground, Deck, Hoisted, Slung, Filling, Draining }
    // Secure and Unhook bring a place with them, Hook the place it hangs at.
    public enum FreightAction { PickUp, Secure, Release, Deliver, Return, Strap, Unstrap, SetDown, Lift, Hook, Unhook, Sling, Unsling, SlingAll, UnslingAll }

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
        // Where its middle stands in the ship, in ship axes, and how it is turned.
        [SerializeField] internal Vector3 Rest;
        [SerializeField] internal Quaternion Turn=Quaternion.identity;
        internal bool Aboard => Stage is FreightStage.Secured or FreightStage.Hoisted;
        internal Pose Stand => new(Rest,Turn);
        internal bool OnGround => Stage is FreightStage.Ground or FreightStage.Filling or FreightStage.Draining;
        internal bool Away => OnGround || Afield && Stage==FreightStage.Strapped;
        // Older receipts and ordinary ground dispatches pin the terminal only.
        public bool PickupApron;
        public double PickupLZEast => PickupApron?PickupEast-FreightRoute.Apron:PickupEast;
        public bool PickupLeg => Stage==FreightStage.Pickup || !Aboard && !LoadedOnce;
        // Fit to travel, on the deck, on the crane or on a vehicle in the hold.
        internal bool Stowed => Aboard || Stage==FreightStage.Slung || Stage==FreightStage.Strapped && LoadedOnce && !Afield;
        public int NextWorld => Away?Spot.World:PickupLeg?Origin:Destination;
        // One sealed batch fills one case. Keep the wire and save format
        // stable by deriving its contents from the validated product.
        internal const string Isotopes="Isotope samples", OreBox="Ore box";
        internal const int MedicinalSpecies=2;
        public bool Premium => Kind==FreightKind.Premium;
        // Recognize the original receipt without retaining its old title
        // on the playable manifest, the next save or any network snapshot.
        internal string Product => Premium && Name=="Unlicensed isotopes"?Isotopes:Name;
        internal bool Legacy => Premium && Product==Isotopes;
        public int Species => Kind switch { FreightKind.Medicinal=>MedicinalSpecies, FreightKind.Wildlife=>Origin, _=>-1 };
        public int Units => Legacy?1:Batch(Kind);
        // The sealed container weighs 5 kg. The validated product fixes the
        // payload, so a damaged seal changes its value but never its mass.
        public float Kilograms => 5 + (Kind switch
        {
            FreightKind.Dispatch=>Destination switch { 0=>10, 1=>16, 2=>8, _=>22 },
            FreightKind.Trade=>Origin switch { 0=>22, 1=>32, 2=>17, _=>24 },
            FreightKind.Premium=>Legacy?5:Units*.08f,
            FreightKind.Medicinal=>Units*.1f,
            FreightKind.Wildlife=>Units*2.5f,
            FreightKind.Ore=>Filled*Stuff.LumpKg,
            FreightKind.Pillow=>(Stage==FreightStage.Pickup ? Pillow.Batch(Pillow.Kind(Origin)) : Grams)/1000f,
            _=>throw new ArgumentOutOfRangeException(nameof(Kind))
        });
        internal static int Batch(FreightKind kind) => kind switch
        {
            FreightKind.Medicinal=>40, FreightKind.Wildlife=>4, FreightKind.Premium=>100, _=>1
        };
        public string Unit => Kind switch
        {
            FreightKind.Medicinal=>"doses",
            FreightKind.Wildlife=>"embryos",
            FreightKind.Premium when !Legacy=>"capsules",
            FreightKind.Trade=>"lot",
            FreightKind.Pillow=>"tank",
            _=>"case"
        };
        public int UnitCost => Cost/Units;
        public int UnitPrice => Fee/Units;
        public int Profit => Value-Cost;
        public string Contents => Kind switch
        {
            FreightKind.Ore=>Filled==0?"Empty ore box":$"Ore box   {Kilograms:0} kg",
            FreightKind.Pillow=>$"{Product}   {Pillow.Volume(this)}",
            _=>Units==1?Product:$"{Name}   {Units} {Unit}"
        };
        public int Value => Mathf.RoundToInt(Fee*Condition);
        public int Refund => Mathf.RoundToInt(Cost*Condition);
        internal void Recall()
        {
            Carrier=-1;
            Stage=LoadedOnce?FreightStage.Secured:FreightStage.Pickup;
            Revision++;
        }

        internal Shipment Copy()
        {
            var copy=(Shipment)MemberwiseClone();
            copy.Name=Product;
            copy.Lumps=(ItemStack[])Lumps?.Clone();
            return copy;
        }
    }

    public sealed partial class CourierManifest
    {
        public const int ProductCount=(int)FreightKind.Pillow+1;
        const string Wallet="Heliopause.Crew.Credits", Receipts="Heliopause.Courier.Receipts";
        public const float Reach=150;
        // Lines of the ledger. Room and weight set the limit in a ship. This one is
        // what a crew sends each other, see CrewSeat.MostCargo.
        internal const int Limit=24;
        readonly Shipment[] slots=new Shipment[Limit];
        public int Capacity => Limit;
        public int Credits {get;private set;}
        public int ActiveSlot {get;private set;}
        public int Count {get;private set;}
        public bool Loaded => Orders>0;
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
        public int Destination => Focus?.Destination??-1;
        // Only an order can be followed. A box of ore lies where its owner put it.
        public Shipment Focus => this[ActiveSlot] is { Own:false } order?order:null;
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
            foreach(var job in slots) if(job?.Stage==FreightStage.Strapped && job.Bed==bed) return job;
            return null;
        }

        public Shipment[] Snapshot()
        {
            var copy=new Shipment[Limit];
            foreach(var job in slots) if(job!=null) copy[job.Slot]=job.Copy();
            return copy;
        }

        internal static bool Coordinates(int world,double east,double north) => (uint)world<OceanWorld.WorldCount &&
            Math.Abs(east)<=OceanWorld.RadiusOf(world)*Math.PI*.5+.01 && Math.Abs(north)<=OceanWorld.RadiusOf(world)*Math.PI+.01;

        // Validate the whole replacement before changing a case or the pilot's balance.
        public bool Restore(Shipment[] jobs,int credits,int focus=0)
        {
            if(jobs==null || jobs.Length>Limit || credits<0 || (uint)focus>=Limit) return false;
            int count=0;
            for(int i=0;i<jobs.Length;i++)
            {
                var job=jobs[i];
                if(job==null) continue;
                if((uint)job.Slot>=Limit || !Guid.TryParseExact(job.Id,"N",out var id) || id==Guid.Empty ||
                    job.Revision<0 || job.Revision==int.MaxValue || job.Condition is not (>=0 and <=1) ||
                    (uint)job.Stage>(uint)FreightStage.Draining || !Pillow.Valid(job) || job.Stage==FreightStage.Deck || job.Away && !job.Spot.Valid || (job.Aboard || job.Stage==FreightStage.Slung) && !ShipCargo.Within(job.Stand) ||
                    job.Stage==FreightStage.Slung && ((uint)job.Bed>=ShipPlan.Slings.Most || job.Haul is not (>=0 and <=1)) ||
                    job.Stage==FreightStage.Strapped && (uint)job.Bed>=VehicleBed.Receivers*CellLedger.Garage ||
                    (job.Stage==FreightStage.Carried?job.Carrier<0:job.Carrier!=-1) || (job.Own?!job.Packed:!Agreed(job))) return false;
                for(int j=0;j<i;j++)
                {
                    var other=jobs[j];
                    if(other!=null && (other.Slot==job.Slot || other.Id==job.Id ||
                        job.Carrier>=0 && other.Carrier==job.Carrier ||
                        job.Stage==FreightStage.Hoisted && other.Stage==job.Stage ||
                        job.Kind==FreightKind.Pillow && other.Kind==FreightKind.Pillow ||
                        job.Stage is FreightStage.Strapped or FreightStage.Slung && other.Stage==job.Stage &&
                            (other.Bed==job.Bed || job.Kind==FreightKind.Pillow || other.Kind==FreightKind.Pillow))) return false;
                }
                count++;
            }
            Array.Clear(slots,0,slots.Length);
            foreach(var job in jobs) if(job!=null) slots[job.Slot]=job.Copy();
            Credits=credits;
            Count=count;
            ActiveSlot=focus;
            Refocus();
            message=null;
            return true;
        }

        // The place and the terms of an order are those that a terminal gives.
        static bool Agreed(Shipment job)
        {
            if(!Coordinates(job.Origin,job.PickupEast,job.PickupNorth) || !Coordinates(job.Destination,job.DropEast,job.DropNorth)) return false;
            var offer=Terms(job.Origin,job.Destination,job.Kind,job.Legacy);
            return offer.Fee!=0 && offer.Name==job.Product && offer.Cost==job.Cost && offer.Fee==job.Fee;
        }

        public bool Select(int slot)
        {
            if(this[slot] is null or { Own:true }) return false;
            if(ActiveSlot!=slot) message=null;
            ActiveSlot=slot;
            return true;
        }

        void Refocus()
        {
            if(Focus!=null) return;
            ActiveSlot=0;
            for(int i=0;i<Capacity;i++) if(Select(i)) return;
        }

        public static int Quote(int origin,int destination)
        {
            if((uint)origin>=OceanWorld.WorldCount || (uint)destination>=OceanWorld.WorldCount ||
                origin==destination) return 0;
            // Past a short hop the warp field does the work, not the ship.
            double range=BinarySystem.Distance(origin,destination)/1_000_000;
            int crossing=(int)Math.Round(Math.Min(range,31)+.1*Math.Max(0,range-31))*10;
            return 500+crossing+(destination==1?450:destination==3?250:!OceanWorld.HasAir(destination)?170:0);
        }

        // The same regional population labels appear on the scanner. Avoid
        // formatting strings or constructing orders in the per-pose LAN check.
        static readonly (string Plant,string Animal)[] native=NativeNames();
        static (string,string)[] NativeNames()
        {
            var names=new (string,string)[OceanWorld.WorldCount];
            for(int i=0;i<names.Length;i++)
            {
                if(!OceanWorld.HasAir(i)) continue;
                string herb=FloraLineage.For(i,Shipment.MedicinalSpecies,0).SpeciesName;
                string animal=new FaunaContact{Species=i}.Name;
                names[i]=(herb,animal[0]+animal.Substring(1).ToLowerInvariant());
            }
            return names;
        }

        // An order from before the worlds moved apart is paid at today's distance.
        internal static void Reprice(Shipment job)
        {
            int fee=Terms(job.Origin,job.Destination,job.Kind,job.Legacy).Fee;
            if(fee>0) job.Fee=fee;
        }

        static (string Name,int Cost,int Fee) Terms(int origin,int destination,FreightKind kind,bool legacy=false)
        {
            int fee=Quote(origin,destination);
            if(fee==0 || (uint)kind>=ProductCount) return default;
            int units=Shipment.Batch(kind);
            switch(kind)
            {
                case FreightKind.Dispatch:
                    string order=destination switch { 0=>"Tide survey", 1=>"Storm recorder", 2=>"Seed archive", 3=>"Ice core", _=>"Seismometers" };
                    return (order,0,fee);
                case FreightKind.Pillow when Pillow.Kind(origin)!=0:
                    return (origin==0?"Light oil":"Lithium brine",0,fee);
                case FreightKind.Trade:
                    string goods=origin switch { 0=>"Desalination cells", 1=>"Catalyst ingots", 2=>"Culture medium", 3=>"Cryogenic salts", _=>"Ilmenite sinter" };
                    int price=560+origin*130;
                    return (goods,price,price+fee*((destination-origin+4)%4==1?3:2)/2);
                // Nothing grows without air, and no nursery lies there.
                case FreightKind.Medicinal when !OceanWorld.HasAir(origin):
                case FreightKind.Wildlife when !OceanWorld.HasAir(origin) || !OceanWorld.HasAir(destination):
                    return default;
                case FreightKind.Medicinal:
                    int dose=12+origin*2;
                    return (native[origin].Plant,units*dose,units*(dose+12+fee/35));
                case FreightKind.Wildlife:
                    // The nursery retains ownership of the live embryos.
                    return (native[origin].Animal,0,units*(115+fee/4));
                case FreightKind.Premium:
                    // Keep accepted 0016 contracts at their original terms.
                    if(legacy) return (Shipment.Isotopes,0,3*fee);
                    int capsule=9+origin;
                    return ("Veil resin",units*capsule,units*(capsule+38+fee/40));
                default: return default;
            }
        }

        // What lives on no world any more is not sold there. An order taken before
        // that keeps its terms, or the flight that carries it would not open.
        static bool Sold(int origin,int destination,FreightKind kind) => kind switch
        {
            FreightKind.Medicinal=>origin==0, // Only Vesper grows the medicinal Lantern Mat.
            // The original freight code is the origin index. Both
            // nurseries must support that species, even on a populated world.
            FreightKind.Wildlife=>(uint)origin<OceanWorld.WorldCount && (uint)destination<OceanWorld.WorldCount &&
                LifeNiche.Native(origin,origin) && LifeNiche.Native(origin,destination),
            _=>true
        };

        public static Shipment Offer(int origin,int destination,FreightKind kind)
        {
            if(!Sold(origin,destination,kind)) return null;
            var offer=Terms(origin,destination,kind);
            return offer.Fee==0 ? null : new Shipment {Origin=origin,Destination=destination,Kind=kind,
                Name=offer.Name,Cost=offer.Cost,Fee=offer.Fee};
        }

        static string Docked(Expedition game) =>
            game.Crew?.Visiting==true?"Captain only":!game.FreightLanded?"Land on dry ground":null;

        internal static string Booking(Expedition game)
        {
            if(game.Crew?.Visiting==true) return "Captain only";
            if(game.AtTitle || game.Lost) return "Service unavailable";
            if(game.Route.Active || game.Route.Waiting || game.Route.Assisting) return "In transit";
            return game.InOrbit || game.Hovering ? null : Docked(game);
        }

        public string CanAccept(Expedition game,int destination,FreightKind kind)
        {
            var offer=Terms(OceanWorld.World,destination,kind);
            if(!game.Hull.Carries) return "No room for cargo";
            if(offer.Fee==0 || !Sold(OceanWorld.World,destination,kind)) return destination==OceanWorld.World?"Choose another world":"Not traded here";
            if(kind==FreightKind.Pillow)
            {
                if(game.Hull!=ShipType.Swift) return "Swift slings required";
                foreach(var job in slots) if(job?.Kind==FreightKind.Pillow) return "Finish the current tank first";
            }
            if(Count>=Capacity) return $"{Limit} orders are open";
            if(Credits<offer.Cost) return "Insufficient credits";
            return Booking(game);
        }

        public bool Accept(Expedition game,int destination,FreightKind kind)
        {
            var reason=CanAccept(game,destination,kind);
            if(reason!=null) return Report(reason,false);
            var job=Offer(OceanWorld.World,destination,kind);
            job.Id=Guid.NewGuid().ToString("N");
            while(slots[job.Slot]!=null) job.Slot++;
            if(!game.Guidance.Prepare(game,job)) return Report("No clear depot site. Reposition the ship.",false);
            Credits-=job.Cost;
            slots[job.Slot]=job;
            Count++;
            ActiveSlot=job.Slot;
            if(this==game.Manifest) game.Map.SetCourse(game,job.Origin);
            Persist(game);
            if(kind==FreightKind.Pillow) return Report($"Reserved {job.Contents}. Land within 30 m and fill beside Swift at the terminal.");
            string booked=job.Cost==0?"Reserved":$"Paid {job.Cost:N0} cr for";
            return Report($"{booked} {job.Contents}. Collect at the {OceanWorld.Name(job.Origin)} terminal before departure.");
        }

        public string CanCancel(Expedition game,int slot)
        {
            var job=this[slot];
            if(job==null) return "No cargo assigned";
            if(job.Stage is FreightStage.Filling or FreightStage.Draining) return "Transfer in progress";
            // What was left behind can be written off from anywhere.
            if(job.Away || job.Stage==FreightStage.Pickup && job.PickupApron) return Booking(game);
            if(job.Stage!=FreightStage.Pickup || !Near(game,job,true)) return "Return to pickup depot";
            return Docked(game);
        }

        public bool Cancel(Expedition game,int slot)
        {
            if(CanCancel(game,slot)!=null) return false;
            var job=slots[slot];
            int refund=job.Away?0:job.Refund;
            if(Credits>int.MaxValue-refund) return false;
            Remove(slot);
            Credits+=refund;
            Persist(game);
            return Report(job.Away?job.Product+" written off":refund==0?"Dispatch cancelled":$"Returned  +{refund:N0} cr");
        }

        internal static bool Near(Expedition game,Shipment job,bool pickup) =>
            OceanWorld.World==(pickup?job.Origin:job.Destination) &&
            FreightRoute.Offset(game,pickup?job.PickupEast:job.DropEast,
                pickup?job.PickupNorth:job.DropNorth).sqrMagnitude<=Reach*Reach;

        // At sea too: what stands aboard can be moved about at any time.
        internal static bool Within(FreightAction action) => action is FreightAction.Secure or FreightAction.Release or FreightAction.Hook or FreightAction.Unhook;

        public bool Act(Expedition game,int slot,FreightAction action,int peer,int bed=-1) => Act(game,slot,action,peer,bed,default,default);
        // ShipCargo looks at the place first. This only keeps the books.
        internal bool Act(Expedition game,int slot,FreightAction action,int peer,int bed,in Perch spot,in Pose stand)
        {
            var job=this[slot];
            if(job==null || peer<0 || game.Lost || game.Crew?.Visiting==true ||
                peer!=game.FreightPeer && game.Crew?.Active!=true ||
                !Within(action) && !(action==FreightAction.Strap && job.Stage==FreightStage.Hoisted) && !game.FreightLanded) return false;
            bool tank=job.Kind==FreightKind.Pillow;
            if(tank && (game.Hull!=ShipType.Swift || action is not (FreightAction.PickUp or FreightAction.Sling or FreightAction.Unsling or FreightAction.Deliver))) return false;
            bool carrying=job.Stage==FreightStage.Carried && job.Carrier==peer;
            bool firstLoad=action is FreightAction.Secure or FreightAction.Unhook or FreightAction.Sling && !job.LoadedOnce;
            switch(action)
            {
                case FreightAction.PickUp:
                    if(job.Stage!=FreightStage.Pickup || CarriedBy(peer)!=null || !Near(game,job,true)) return false;
                    if(tank)
                    {
                        if(Pillow.Connection(game,job,true,out var pad)!=null) return false;
                        job.Spot=pad;
                        job.Stage=FreightStage.Filling;
                        break;
                    }
                    job.Stage=FreightStage.Carried;
                    job.Carrier=peer;
                    break;
                case FreightAction.Secure:
                case FreightAction.Unhook:
                    if(action==FreightAction.Secure ? !carrying : job.Stage!=FreightStage.Hoisted) return false;
                    if(!ShipCargo.Within(stand)) return false;
                    (job.Rest,job.Turn)=(stand.position,stand.rotation.normalized);
                    job.Stage=FreightStage.Secured;
                    job.LoadedOnce=true;
                    job.Carrier=-1;
                    break;
                case FreightAction.Hook:
                    if(Hoisted!=null || game.Cargo.Hanging!=null || !ShipCargo.Within(stand) || job.Stage!=FreightStage.Secured &&
                        (job.Stage!=FreightStage.Strapped || job.Afield || !game.Receives(job.Bed))) return false;
                    (job.Rest,job.Turn)=(stand.position,stand.rotation.normalized);
                    job.Stage=FreightStage.Hoisted;
                    break;
                case FreightAction.Sling:
                    // LoadSlings has looked at the place and at the ground.
                    if(!carrying && (job.Stage!=FreightStage.Ground || job.Spot.Sunk) || game.Hull.Slings is not { } bay || (uint)bed>=bay.Count ||
                        SlungAt(bed)!=null || !ShipCargo.Within(stand)) return false;
                    if(tank && bed!=0) return false;
                    foreach(var other in slots)
                        if(other!=job && (tank || other?.Kind==FreightKind.Pillow) &&
                            other?.Stage is FreightStage.Slung or FreightStage.Filling) return false;
                    if(!carrying) game.Map.Collected(job.Spot,job.Product);
                    (job.Rest,job.Turn)=(stand.position,stand.rotation.normalized);
                    (job.Stage,job.Bed,job.Haul,job.Leaving)=(FreightStage.Slung,bed,0,false);
                    job.LoadedOnce=true;
                    job.Carrier=-1;
                    break;
                case FreightAction.Unsling:
                    if(job.Stage!=FreightStage.Slung || job.Leaving || !ShipCargo.Within(stand)) return false;
                    (job.Rest,job.Turn)=(stand.position,stand.rotation.normalized);
                    job.Leaving=true;
                    break;
                case FreightAction.Release:
                    if(job.Stage!=FreightStage.Secured || CarriedBy(peer)!=null) return false;
                    job.LoadedOnce=true;
                    job.Stage=FreightStage.Carried;
                    job.Carrier=peer;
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
                    if(!carrying || !spot.Valid || spot.Sunk || spot.World!=OceanWorld.World) return false;
                    job.Stage=FreightStage.Ground;
                    job.Spot=spot;
                    job.Carrier=-1;
                    break;
                case FreightAction.Lift:
                    if(job.Stage!=FreightStage.Ground || job.Spot.Sunk || CarriedBy(peer)!=null) return false;
                    game.Map.Collected(job.Spot,job.Product);
                    job.Stage=FreightStage.Carried;
                    job.Carrier=peer;
                    break;
                case FreightAction.Return:
                    if(!carrying || !Near(game,job,true)) return false;
                    job.Stage=FreightStage.Pickup;
                    job.Carrier=-1;
                    job.LoadedOnce=false;
                    break;
                case FreightAction.Deliver:
                    if(!job.LoadedOnce || !Near(game,job,false) || Credits>int.MaxValue-job.Value) return false;
                    if(!tank) return carrying && Deliver(game,job,peer);
                    if(Pillow.Connection(game,job,false,out _)!=null) return false;
                    job.Stage=FreightStage.Draining;
                    break;
                default: return false;
            }
            message=null;
            if(job.Own) { }
            else if(firstLoad && this==game.Manifest) Aboard(game,job);
            // The next case waits at the same depot while the bed has room.
            else if(action==FreightAction.Strap && !job.LoadedOnce) ActiveSlot=Pending()?.Slot??slot;
            else if(action is not (FreightAction.Secure or FreightAction.Unhook or FreightAction.Sling) || Focus?.Destination!=game.Route.TargetWorld)
                ActiveSlot=slot;
            job.Revision++;
            game.Crew?.FreightHandled(job,peer);
            Persist(game);
            return true;
        }

        bool Deliver(Expedition game,Shipment job,int peer)
        {
            int gross=job.Value;
            Remove(job.Slot);
            Credits+=gross;
            Persist(game);
            game.Crew?.FreightDelivered(job,gross,peer);
            return Report($"Delivered  +{gross:N0} cr");
        }

        Shipment Pending()
        {
            Shipment next=null;
            foreach(var pending in slots)
            {
                if(pending==null || pending.Origin!=OceanWorld.World || pending.LoadedOnce) continue;
                next=pending;
                if(pending.Stage==FreightStage.Pickup) break;
            }
            return next;
        }

        // A second handler can still be walking a case to the ship. Only arm
        // the interplanetary leg once all local pickups are in.
        void Aboard(Expedition game,Shipment job)
        {
            var next=Pending();
            game.Map.SetCourse(game,next?.Origin??job.Destination);
            ActiveSlot=next?.Slot??job.Slot;
        }

        // A case that rides into the hold on a vehicle is as good as secured.
        internal void Board(Expedition game,int vehicle)
        {
            foreach(var job in slots)
            {
                if(job?.Stage!=FreightStage.Strapped || job.LoadedOnce && !job.Afield || job.Bed/VehicleBed.Receivers!=vehicle) continue;
                job.LoadedOnce=true;
                job.Afield=false;
                job.Revision++;
                if(!job.Own) Aboard(game,job);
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
            job.Revision++;
        }

        // Gone through an open door. Nobody pays for a case that never arrives,
        // and what was paid for the goods went with it.
        internal void Lose(Expedition game,int slot)
        {
            if(this[slot] is not Shipment job) return;
            Remove(slot);
            Persist(game);
            Report(job.Contents+(job.Own?" lost":" lost. Contract ended"),false);
        }

        void Remove(int slot)
        {
            slots[slot]=null;
            Count--;
            Refocus();
        }

        // All contacts in one suspension stroke share a peak load. The
        // order of panel and gear contacts must not multiply the damage.
        float lastStrike=float.NegativeInfinity,peak;
        // The hardest knock since ShipCargo last asked.
        internal float Struck;
        // The same for what hangs below, which feels the small ones as well.
        internal float Jolt;
        public void Shock(float speed,float time)
        {
            if(Count>0 && float.IsFinite(speed)) Jolt=Math.Max(Jolt,speed);
            if(Count==0 || !float.IsFinite(speed) || speed<=6) return;
            Struck=Math.Max(Struck,speed);
            if(time-lastStrike>.6f || time<lastStrike) peak=0;
            lastStrike=time;
            float load=Mathf.Clamp01((speed*speed-36)/950);
            if(load<=peak) return;
            foreach(var job in slots)
            {
                if(job==null || job.Own || job.Stage==FreightStage.Pickup || job.Away || !job.LoadedOnce || job.Condition<=0) continue;
                float vulnerability=job.Kind==FreightKind.Dispatch?1:.58f;
                job.Condition=Mathf.Max(0,job.Condition-(load-peak)*vulnerability);
                job.Revision++;
            }
            peak=load;
        }
    }
}
