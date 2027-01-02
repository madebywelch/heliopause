using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    [Serializable]
    internal class ShipRecord
    {
        // Saves from before ship numbers have only the flag. It is still
        // written, so that the build before this one can open these two ships.
        public int Ship;
        // Only a hull placed through F4 can be removed there. Older ships have no key.
        public string Placement;
        // The active drill lives in Wells.Own in existing saves. Only parked hulls use this field.
        public WellState ParkedDrill;
        public bool Sounder;
        public Shipment[] Cargo;
        public Mooring Port;
        public double Charge;
        public bool ReactorOn, Cooling;
        public float Heat, Integrity, Pressure;
        public ShipAir.State Air;
        public WaterState Tanks;
        public int LostGear;
        public Vector3 FrameAnchor;
        public bool FrameEroded;
        public HullDamage.StrikeRecord[] Strikes;
        // Reserved for older journeys. New saves write an empty array.
        public HullDamage.FrameRecord[] Frames;
        public float Erosion;
        public ushort Ice; // Older journeys start with a bare hull and drives.
        public DriftRecord Drift; // Not known in older saves
        public HullDamage.ScourRecord Scour;
        // Sealing foam and the welds it left, with their age. Older saves have none.
        public string Foam;
        // What a pilot left open, lit and lowered. Only hulls with a plan write it.
        public VesselRecord Vessel;

        public ItemStack[] Stores;
        public ItemStack[] Closet;
        public float TrikeAir, DroverAir;
        public TrikeRecord Trike, Drover;
        public FuelCell[] Cells;
        public int Printing;
        public float Printed;
        public FlightRecord Now;

        // Copy just the hull, never the journey or its other parked ships.
        internal void CopyShipTo(ShipRecord target)
        {
            target.Ship=Ship;
            target.Placement=Placement;
            target.Sounder=Sounder;
            target.Cargo=Cargo;
            target.Port=Port;
            target.Charge=Charge;
            target.ReactorOn=ReactorOn;
            target.Cooling=Cooling;
            target.Heat=Heat;
            target.Integrity=Integrity;
            target.Pressure=Pressure;
            target.Air=Air;
            target.Tanks=Tanks;
            target.LostGear=LostGear;
            target.FrameAnchor=default;
            target.FrameEroded=false;
            target.Strikes=Strikes;
            target.Frames=Array.Empty<HullDamage.FrameRecord>();
            target.Erosion=Erosion;
            target.Ice=Ice;
            target.Drift=Drift;
            target.Scour=Scour;
            target.Foam=Foam;
            target.Vessel=Vessel;
            target.Stores=Stores;
            target.Closet=Closet;
            target.TrikeAir=TrikeAir;
            target.DroverAir=DroverAir;
            target.Trike=Trike;
            target.Drover=Drover;
            target.Cells=Cells;
            target.Printing=Printing;
            target.Printed=Printed;
            target.Now=Now;
        }

        internal bool ValidShip(ShipType hull,bool drover,int credits,int focus)
        {
            if(!Port.Valid || !Scour.Valid ||
                !(Charge is >=0 and <=PowerSupply.CapacityKWh && Heat is >=0 and <=1 &&
                  Integrity is >=0 and <=100 && FrameAnchor.sqrMagnitude<10000 &&
                  Pressure is >=0 and <=250 && LostGear is >=0 and <=15) ||
                Air.Present && (!Air.Valid || !Tanks.Valid) ||
                Strikes==null || Strikes.Length>HullDamage.Limit ||
                Cargo==null || Cargo.Length>CourierManifest.Limit) return false;
            foreach(var strike in Strikes) if(!strike.Valid) return false;
            if(!(Erosion is >=0 and <=1) || Frames?.Length>HullDamage.FrameLimit) return false;
            if(Frames!=null) foreach(var frame in Frames) if(!(frame.Point.sqrMagnitude<10000)) return false;
            if(Vessel.Greenhouse.State!=0 && (hull!=ShipType.Heron || !Vessel.Present || !Vessel.Crane || !Vessel.Greenhouse.Valid)) return false;
            foreach(var cargo in Cargo)
                if(cargo==null || Vessel.Greenhouse.State!=0 && cargo.Stage==FreightStage.Hoisted || cargo.Carrier>0 ||
                    hull!=null && (cargo.Kind==FreightKind.Pillow && hull!=ShipType.Swift ||
                        cargo.Stage==FreightStage.Slung && !(cargo.Bed<hull.Slings?.Count) ||
                        cargo.Stage==FreightStage.Hoisted && !hull.Craned && hull!=ShipType.Heron) ||
                    (cargo.Aboard || cargo.Stage==FreightStage.Slung) && !cargo.LoadedOnce ||
                    cargo.Stage==FreightStage.Strapped && (!drover || cargo.Bed/VehicleBed.Receivers!=1) ||
                    cargo.Stage==FreightStage.Pickup && cargo.LoadedOnce) return false;
            return CourierManifest.ValidCargo(Cargo,credits,focus,true);
        }
    }

    [Serializable]
    internal sealed class JourneyRecord : ShipRecord
    {
        // 2: up to 24 named places on a world. 3: a ship after the Sounder, or one
        // in the ground. 4: a case left on the ground. All of them on worlds of
        // one size. 5: every world has a size of its own. 6: cases stand anywhere in
        // the ship. 7: the flight itself, as it was when the pilot left. 8: what a furnace
        // holds and what the pilot has learned. 9: every planet has a ring of its own round the
        // star, and orders are paid for the new distances. 10: the suit he wears and the closet.
        // 11: what robots have laid. 12: ore boxes and new journey progress. 13: liquid freight.
        // Builds that know less must see a newer flight instead of a broken one.
        // 14: the terrain on which the ship, homes and ore surveys stand.
        // 15: overlapping frame orders. 16: those orders beside a completed pad.
        // 17: a charger with one robot.
        // 18: crew pilot numbers and pending freight shares.
        // 19: larger homes, including wide pad links, pad counts and battery banks.
        // 20: ships left at home. Empty flights keep their earlier format.
        // 21: charge of the host ship’s cells across a crew restart, with or without parked ships.
        // 22: parked ships retain their cabin, stores, printer and garage.
        // 23: guest issue numbers and charges kept by the host.
        // 24: a multi-tool with its mode and Level setting.
        // 25: a greenhouse belongs to the lifting frame instead of its home.
        // 26: independently orbiting relays, including the time of loss.
        // 32: additional furniture and printer cases, paid yard jobs and crew print receipts.
        // 33: guest departure status and ore waiting for room.
        // 34: a reserved locker pocket and the last transfer result per guest.
        // 35: home numbers above 255, including their builder orders.
        // 36: the last ore award of a lasting crew world that this inventory holds.
        // 37: a friend host keeps the guest awards with the ground.
        // 38: the next segment of a host ground journal.
        // 39: outstanding printer orders and their receipts.
        // 40: dropped stacks and their floor positions.
        // 41: outstanding hold transfers and their receipts.
        // 42: shared piles and pending guest moves.
        // 43: soil in the hose, hand packing and undelivered crates.
        internal const int Schema=14, CrewShares=18, LargeHomes=19, FirstParked=20, CrewCharge=21,
            ParkedShips=22, GuestCharge=23, Grips=24, RoofFreight=25, Relays=26, StoredDrills=27, Cases=28, PostCases=29, PrintedCases=30, PackCases=31, YardCases=32, GuestOre=33, LockerOrders=34, WideHomes=35, MinedOre=36, GroundAwards=37, GroundTrail=38, PrinterOrders=39, DroppedItems=40, HoldOrders=41, SharedDrops=42, PackedSoil=43, LatestSchema=PackedSoil, Sized=5;
        internal const int ParkedLimit=8;
        public string LastDelivery;
        public ShipRecord[] Parked=Array.Empty<ShipRecord>();
        public int Terrain;
        // Missing on older journeys. Independent of the ground they started on.
        public int GravityRevision;

        // Absent on older flights, even after they are saved again on the same land.
        public bool BaySchist, StandingSchist;
        public int Version;
        public uint Seed;
        public int Credits, Focus;
        // Three unique tools and one bottle, as written before stacks.
        public Inventory.Tool[] Slots;
        public double Reserve;
        public ItemStack[] Pack;
        public float LooseSoil, PackingSeconds;
        public bool PackingSoil, CrateReady;
        public uint LastCrateAward;
        public DroppedPile[] Piles;
        // The last tool of the list that this pilot has been handed.
        public int Issued;
        public bool BuilderIssued;
        // What he wears, counted from 1, and what hangs and lies in the closet of the
        // ship. Older saves have neither. They come back in the field suit.
        public int Worn;
        public HomeRecord Homes;
        public SatelliteRecord[] Satellites;
        // Belts and great rocks that a scan has found, see RockFinds. Older saves have none.
        public int[] Rocks;
        public int Selected;
        public double Suit, Oxygen;
        public int Target;
        // Older saves always held a target, chosen by the pilot or not.
        public bool Plotted;
        public List<SurfacePinRecord> SurfacePins;
        public double Epoch;
        public float Weather;
        // One bit for every world this pilot has set a foot on. Counted tells a pilot who has
        // not been outside yet from a journey that is older than this field.
        public int Walked;
        internal const int Counted=1<<30;
        public WellRecord Wells;
        public GroundTripod.Record Tripod;
        // Deflated bundles of FloraTread. Older saves have none.
        public string[] Trodden;
        public string PlantDamage;
        public SleepingPair Thimblebacks;
        public PastureHart Reedhart;
        public long[] SpentThimbleBanks;
        // Everything that has moved the ground, on every world, in its order, and how deep the hull went
        // through it. Older saves have neither.
        public string Ground;
        public DungPat[] Dung;
        public KeeperTray[] Trays;
        public FounderCargo[] FounderCases;
        public string Life; // What LifeLedger remembers of the herds. Null in older journeys
        // What this pilot has held, what the ship's printer makes and how far it is. Older saves have none.
        public int[] Learned;
        // Seam ore short of a whole lump, by Matter. Older saves have none.
        public GroundJudge.Sample[] Cuts;
        // Keep the original mode bit. Free flights and records predating journeys default to Creative.
        public bool Poor;
        internal bool Creative => !Poor;
        // For the text beside the save: seconds played, and one bit for each first that is written down.
        public double Played;
        public int Firsts;
        public bool HasQuestHistory, SplitQuests, SawSwift;
        public int PersonalQuests, WorkshopQuests, PinnedQuest;
        public bool LumenWalk;
        public bool QuestsHidden, ManualOrePin;
        public PilotProgress Attributes;
        public int Clues; // One bit for each line that a new pilot has been told
        // Only in the flights of a crew, which have files of their own.
        public StayRecord Stay;

        // Permanently reserved on disk, including after the freighter leaves the fleet.
        internal const int SounderId=2;
        bool FromSounder => Sounder && Ship is 0 or SounderId;

        // Null for a ship this build does not know.
        internal ShipType Hull => ShipType.Find(Ship==0 ? Sounder ? SounderId : ShipType.Kestrel.Id : Ship);

        internal int GravityFor(int revision,bool ashore=false)
        {
            if(GravityRevision>=revision) return GravityRevision;
            if(!ashore && !SafeForGravity(this)) return GravityRevision;
            if(Parked!=null && Array.Exists(Parked,s=>!SafeForGravity(s))) return GravityRevision;
            return revision;
        }

        static bool SafeForGravity(ShipRecord ship)
        {
            var flight=ship.Now;
            // Before flight records, a save always woke at its last landing.
            if(!flight.Present) return true;
            var pilot=flight.Pilot;
            if(pilot.Overboard is { Present:true, Afoot:false, Height:<BinarySystem.FadeTop } || pilot.Flying) return false;
            if(flight.Course.Height>=BinarySystem.FadeTop) return true;
            if(flight.Lies is not (FlightRecord.Rest.Landed or FlightRecord.Rest.Buried or FlightRecord.Rest.Wreck)) return false;
            // A case or fitting hanging from a landed ship is still aloft.
            if(ship.Vessel.Solar.Where==SolarPallet.Place.Hook || ship.Vessel.Greenhouse.State!=0) return false;
            return ship.Cargo==null || !Array.Exists(ship.Cargo,job=>job!=null &&
                (job.Stage==FreightStage.Hoisted || LoadSlings.Borne(job)));
        }

        internal JourneyRecord Copy() => (JourneyRecord)MemberwiseClone();

        // A host saves the homes but keeps the solo ship's inventory. Settle both
        // here, before either game takes a copy. Guests only see the cleared site.
        internal void RetireFoldrayFittings()
        {
            if(Homes?.Present!=true || Homes.Sites==null || Homes.Stock is <0 or >1000000) return;
            bool changed=false;
            List<int> empty=null;
            for(int index=Homes.Sites.Length-1;index>=0;index--)
            {
                ref var saved=ref Homes.Sites[index];
                if(string.IsNullOrEmpty(saved.Fittings)) continue;
                var bytes=new byte[saved.Fittings.Length/4*3];
                if(!Convert.TryFromBase64String(saved.Fittings,bytes,out int size)) continue;
                int shutters=0,markers=0;
                for(int i=2;i<size;i+=HomeCode.FittingBytes)
                {
                    if(bytes[i]==63) shutters++;
                    if(bytes[i]==64) markers++;
                }
                if(shutters+markers==0 || !HomeRecord.Read(saved,0,out var site,legacy:true)) continue;
                foreach(var id in new List<ushort>(site.Fittings.Keys))
                    if((byte)site.Fittings[id].Kind is 63 or 64) site.Fittings.Remove(id);

                // As on dismantling, bars without room return as building stock.
                var ship=new ItemStore(ItemStore.Ship);
                if(Stores?.Length>0 && !ship.Load(Stores)) return;
                int steel=shutters+markers;
                int blocks=3*shutters+steel-ship.Put(Stuff.Item(Substance.Steel),steel,-1)
                    +markers-ship.Put(Stuff.Item(Substance.Glass),markers,-1);
                int aboard=Math.Min(blocks,1000000-Homes.Stock);
                if(saved.Stock>1000000-(blocks-aboard)) continue;
                changed=true;
                Homes.Stock+=aboard;
                saved.Stock+=blocks-aboard;
                Stores=ship.Slots;
                saved.Fittings=Convert.ToBase64String(HomeCode.Fittings(site));
                if(!site.Kept && saved.Stock==0) (empty??=new()).Add(index);
            }
            if(empty!=null)
            {
                var kept=new List<HomeRecord.SiteRecord>(Homes.Sites);
                foreach(int index in empty) kept.RemoveAt(index);
                Homes.Sites=kept.ToArray();
            }
            // The last high fitting ID can have been the only reason for schema 19.
            if(changed && Version==LargeHomes) Version=SchemaForOrders();
        }

        // An older flight in the worlds of today. Before schema 5 every world measured 1,700 km. The land is laid out in
        // metres from the first landing, so around it the coasts still lie where
        // they were. Farther out they are others, and climate and daylight go
        // with latitude and longitude, so keep those there. Whatever stood near
        // the ship or a home keeps its distance and bearing from it.
        internal void Resize()
        {
            if(Version is <1 or >=Sized) return;
            using var survey=new ReliefMap.OriginalSurvey(true);
            Version=Sized;
            const double Former=1_700_000, Coast=100_000, Near=50_000;
            static bool Within(double east,double north,double reach) => Math.Abs(east)<reach && Math.Abs(north)<reach;
            static double Scale(int world,double east,double north) =>
                (uint)world>=OceanWorld.WorldCount || Within(east,north,Coast) ? 1 : OceanWorld.RadiusOf(world)/Former;
            var old=Port;
            double scale=Scale(old.World,old.East,old.North);
            Port.East*=scale;
            Port.North*=scale;
            if(!Port.Valid || !(Epoch is >=0 and <=1e10)) return;
            double hour=Epoch;
            Epoch=SameHour(Port.World,Epoch);
            // Level ground for the ship, which leans as the new slope does. A terminal
            // beside it needs room as well, which a small island may not have.
            bool depot=Cargo!=null && Array.Exists(Cargo,job=>job!=null && (Beside(job.Origin,job.PickupEast,job.PickupNorth,1000,out _,out _) ||
                Beside(job.Destination,job.DropEast,job.DropNorth,1000,out _,out _)));
            LandingSite clearing=default;
            bool near=!depot && LandingSite.Level(Port,out clearing);
            if(near) (Port.East,Port.North)=(clearing.East,clearing.North);
            if((near || Settled(Port.World,ref Port.East,ref Port.North)) &&
                OceanWorld.TryLand(Port.World,Port.East,Port.North,out float deck,out var up))
            {
                Port.Deck=deck;
                Port.Pose=Quaternion.FromToRotation(Port.Pose*Vector3.up,up)*Port.Pose;
            }
            // The hole of a buried ship is gone, and so is every other. It stands
            // on its gear again, with the marks of the crash.
            Port.Buried=false;
            Ground=null;
            Tripod=default;
            if((Port.Pose*Vector3.up).y<=0) Port.Pose=Quaternion.identity;
            var homes=new HomeMove();
            // The offset from the ship on its own world.
            bool Beside(int world,double east,double north,double reach,out double x,out double z)
            {
                x=east-old.East;
                z=Math.IEEERemainder(north-old.North,2*Math.PI*Former);
                return world==old.World && Within(x,z,reach);
            }
            void Carry(int world,ref double east,ref double north)
            {
                double factor=Scale(world,east,north);
                bool near=Beside(world,east,north,Near,out double x,out double z);
                if(!homes.Follow(world,ref east,ref north,2*Math.PI*Former,near?Math.Sqrt(x*x+z*z):double.PositiveInfinity))
                    (east,north)=near ? (Port.East+x,Port.North+z) : (east*factor,north*factor);
                if((uint)world<OceanWorld.WorldCount) north=Math.IEEERemainder(north,2*Math.PI*OceanWorld.RadiusOf(world));
            }
            void Settle(int world,ref double east,ref double north,double apron)
            {
                double x=east-apron,z=north;
                bool parked=Beside(world,x,z,1000,out _,out _);
                Carry(world,ref x,ref z);
                if(parked) (x,z)=(Port.East,Port.North);
                if(!LegacyFreight.Coordinates(world,x,z) || !parked && !Settled(world,ref x,ref z)) return;
                (east,north)=(x+FreightRoute.Apron,z);
            }
            if(Cargo!=null) foreach(var job in Cargo)
            {
                if(job==null) continue;
                Settle(job.Origin,ref job.PickupEast,ref job.PickupNorth,job.PickupApron?FreightRoute.Apron:0);
                Settle(job.Destination,ref job.DropEast,ref job.DropNorth,FreightRoute.Apron);
                job.PickupApron=true;
                homes.Keep(job.Origin,job.PickupEast,job.PickupNorth,12);
                homes.Keep(job.Destination,job.DropEast,job.DropNorth,12);
            }
            homes.Move(Homes?.Sites,old,Port,Carry,Settled,2*Math.PI*Former);
            // Their clocks run behind that of the flight by as much as before.
            for(int i=0;i<Homes?.Sites?.Length;i++) Homes.Sites[i].Epoch=Math.Max(0,Epoch-Math.Max(0,hour-Homes.Sites[i].Epoch));
            // What was left outside, on dry ground and beside the ship and the homes.
            void Leave(ref Perch spot,float above)
            {
                if(!spot.Valid) return;
                int on=spot.World;
                double x=spot.East,z=spot.North,turn=2*Math.PI*OceanWorld.RadiusOf(on);
                double apart=Beside(on,x,z,25,out double a,out double b)?Math.Min(25,Math.Sqrt(a*a+b*b)-.1):on==Port.World?25:0;
                Carry(on,ref x,ref z);
                bool Room(double e,double n)
                {
                    double p=e-Port.East,q=Math.IEEERemainder(n-Port.North,turn);
                    return homes.Ground(on,e,n)>.3f && !homes.Covered(on,e,n,2.5f) && (on!=Port.World || p*p+q*q>=apart*apart);
                }
                (spot.East,spot.North,spot.Radius)=(x,z,OceanWorld.RadiusOf(on));
                bool found=false;
                for(int i=0;i<4000 && !found;i++)
                {
                    double range=2*Math.Sqrt(i),angle=i*2.39996323,n=Math.IEEERemainder(z+range*Math.Sin(angle),turn);
                    if(found=Room(x+range*Math.Cos(angle),n)) (spot.East,spot.North)=(x+range*Math.Cos(angle),n);
                }
                if(!found && Settled(on,ref x,ref z)) (spot.East,spot.North)=(x,z);
                spot.Ground(above);
            }
            if(Cargo!=null) foreach(var job in Cargo) if(job?.Away==true) Leave(ref job.Spot,job.Kind==FreightKind.Pillow ? LegacyFreight.Above : job.Stage==FreightStage.Ground?LeftCases.Stoop:0);
            Trike.Resize(Leave);
            Drover.Resize(Leave);
            for(int i=0;i<SurfacePins?.Count;i++)
            {
                var pin=SurfacePins[i];
                if(!StarMap.ValidSurfacePin(pin.World,pin.Latitude,pin.Longitude)) continue;
                double x=pin.Latitude*Former,z=pin.Longitude*Former,size=OceanWorld.RadiusOf(pin.World);
                Carry(pin.World,ref x,ref z);
                // A place that has gone under moves to the next shore, unless
                // somebody already waits there.
                double e=x,n=z;
                if(OceanWorld.HasSea(pin.World) && OceanWorld.IntactHeight(pin.World,x,z,0)<0 && Settled(pin.World,ref e,ref n) &&
                    !SurfacePins.Exists(p=>p.World==pin.World && p.Latitude==e/size && p.Longitude==n/size)) (x,z)=(e,n);
                (pin.Latitude,pin.Longitude)=(Math.Clamp(x/size,-Math.PI/2,Math.PI/2),Math.Clamp(z/size,-Math.PI,Math.PI));
                SurfacePins[i]=pin;
            }
            // A cell left on the ground lay at the height of the old one. It waits
            // at the depot like a lost one. Crushed plants stood on that ground too.
            if(Cells!=null) foreach(var cell in Cells)
                if(cell?.Place==CellPlace.Ground) cell.Place=CellPlace.Lost;
            Trodden=null;
            PlantDamage=null;
            Dung=null;
            Trays=null;
            Life=null; // The herds of other squares
        }

        // Before schema 6 a case aboard stood in a rack, a bay or on a stand of its
        // ship, by its number. Now it stands on the floor there.
        internal void Unrack()
        {
            if(Version is <1 or >=6) return;
            Version=6;
            var hull=FromSounder ? ShipType.Dray : Hull;
            if(Cargo==null || hull==null) return;
            foreach(var job in Cargo)
            {
                if(job==null) continue;
                if(!(Quaternion.Dot(job.Turn,job.Turn) is >.99f and <1.01f)) job.Turn=Quaternion.identity;
                // 0074 had cases on the bare floor already, and one could hang on the crane.
                if(job.Stage==FreightStage.Deck) { job.Stage=FreightStage.Secured; continue; }
                if(job.Stage!=FreightStage.Secured) continue;
                int i=Math.Clamp(job.Slot,0,2);
                (job.Rest,job.Turn)=hull==ShipType.Dray ? (new Vector3(1.42f,.18f,2.9f-1.75f*i),Quaternion.Euler(0,90,0)) : (hull.Floor,Quaternion.Euler(0,180,0));
            }
        }

        // Run after the old world, rack and route upgrades, on the in-memory
        // record only. The next checkpoint goes through the usual backup rotation.
        internal bool TransferSounder()
        {
            if(!FromSounder) return Ship!=SounderId && !Sounder;
            if(!Trike.Valid(VehicleHold.Freighter) || !Drover.Valid(VehicleHold.Freighter,VehicleSpec.Drover)) return false;
            if(!(Cells?.Length>0))
            {
                var ledger=new CellLedger();
                ledger.Migrate(0,Trike.KWh);
                Cells=ledger.Snapshot();
            }

            var dray=ShipType.Dray;
            static void Park(ref TrikeRecord vehicle,VehicleSpec spec)
            {
                if(!vehicle.Parked) return;
                var berth=VehicleHold.Hauler.Start(spec);
                (vehicle.Position,vehicle.Rotation)=(berth.position,berth.rotation);
            }
            Park(ref Trike,VehicleSpec.Trike);
            Park(ref Drover,VehicleSpec.Drover);

            // Both vehicles stand to port. Two rows of twelve .46 x .26 m
            // cases to starboard leave the aisle and the ramp clear.
            int cases=0;
            if(Cargo!=null) foreach(var job in Cargo)
            {
                if(job?.Stage!=FreightStage.Secured) continue;
                if(!ShipCargo.Within(job.Stand)) return false;
                job.Rest=new(1.52f-.60f*(cases/12),ShipCargo.Feet,3.5f-.40f*(cases%12));
                job.Turn=Quaternion.identity;
                cases++;
            }
            // Loose cells are .342 x .11 m. Even a full ledger (227)
            // fits in 46 rows behind the cases, forward of the ramp.
            int loose=0;
            foreach(var cell in Cells)
            {
                if(cell?.Place!=CellPlace.Deck) continue;
                if(!cell.Valid) return false;
                cell.Position=new(1.78f-.38f*(loose%5),.0762f,-1.5f-.13f*(loose/5));
                cell.Rotation=Quaternion.identity;
                loose++;
            }
            if(Now.Present && Now.Valid) TransferPilot(ref Now.Pilot,dray);
            Ship=dray.Id;
            Sounder=false;
            return true;
        }

        static void TransferPilot(ref PilotRecord pilot,ShipType dray)
        {
            static bool OnOldRamp(Vector3 p) => Mathf.Abs(p.x)<2.29f && p.z<=-17.10f && p.z>=-25.28f;
            static bool Outside(Vector3 p) => p.z < -9.35f
                ? p.z < -17.6f || p.y < -.22f || p.y>2.65f || Mathf.Abs(p.x)>2.18f
                : KestrelWalk.Outside(p);
            if(!pilot.Present || pilot.Overboard.Present) return;
            if(pilot.Tether.Present)
            {
                if(pilot.Tether.Left || pilot.Tether.Rail==0) return;
                var exit=dray.Way((Lifeline.Rail)pilot.Tether.Rail);
                pilot.Feet=pilot.Tether.At=exit.Doorway+exit.Out;
                pilot.Tether.Speed=Vector3.zero;
                return;
            }
            switch((Expedition.Station)pilot.Seat)
            {
                case Expedition.Station.Helm: pilot.Feet=dray.Deck.Helm; break;
                case Expedition.Station.Window: pilot.Feet=dray.Deck.LoungeAft; break;
                case Expedition.Station.Berth: pilot.Feet=dray.Deck.BerthApproach; break;
                case Expedition.Station.Riding:
                    if(Outside(pilot.At)) return;
                    var berth=dray.Garage.Start(pilot.Ride==1 ? VehicleSpec.Drover : VehicleSpec.Trike);
                    (pilot.At,pilot.Pose)=(berth.position,berth.rotation);
                    pilot.Feet=pilot.At;
                    break;
                case Expedition.Station.Walking:
                    if(!Outside(pilot.Feet) || OnOldRamp(pilot.Feet))
                        pilot.Feet=dray.Deck.Spawn;
                    break;
            }
        }

        // Before schema 9 the planets shared one ring. Everything stays on its world,
        // but the worlds moved apart, and an order at the old fee is not accepted.
        // It asks nothing but the distances, so it can stand after any other step.
        internal void Spread()
        {
            if(Version is <1 or >=9) return;
            Version=9;
            if(Cargo!=null) foreach(var job in Cargo) if(job!=null) LegacyFreight.Reprice(job);
            if(Now.Present && Now.Course.Valid) Now.Course.Spread();
        }

        // What was a shore can be open sea now. Then try farther and farther along
        // the parallel, and a little toward the equator, for the next island.
        static bool Settled(int world,ref double east,ref double north)
        {
            for(int i=0;i<64;i++)
            {
                double x=east*(1-.005*i);
                double z=Math.IEEERemainder(north+(i%2==0?i:-i)*60000,2*Math.PI*OceanWorld.RadiusOf(world));
                if(!FreightRoute.Nearest(world,ref x,ref z)) continue;
                (east,north)=(x,z);
                return true;
            }
            return false;
        }

        // A day lasted 16.4 days of the clock, and all worlds had the star where
        // Vesper has it now. Resume at the hour the flight was left, or a landing
        // at noon could go on in a night of two days.
        static double SameHour(int world,double epoch)
        {
            epoch*=SolarSystem.Period/1_418_775;
            double3 Star(int from) => math.normalize(SolarSystem.Centre(epoch)-BinarySystem.Centre(from,epoch));
            var then=Star(0);
            var now=Star(world);
            double turn=math.atan2(math.dot(BinarySystem.Pole,math.cross(now,then)),math.dot(now,then));
            epoch+=turn/(2*Math.PI)*SolarSystem.DayOf(world);
            return epoch<0?epoch+SolarSystem.DayOf(world):epoch;
        }

        internal static int FittingSchema(HomeKind kind) => kind switch
        {
            HomeKind.Furnace or HomeKind.Locker=>Cases,
            HomeKind.PowerPost=>PostCases,
            HomeKind.Printer=>PrintedCases,
            HomeKind.Table or HomeKind.Chair or HomeKind.OilTank or HomeKind.Compost=>PackCases,
            _=>YardCases
        };

        internal int SchemaForOrders()
        {
            if(Version>LatestSchema || Version<1) return -1;
            int schema=Stay.Present && Version>=CrewShares ? CrewShares : Schema;
            if(schema==CrewShares && Stay.GuestCells?.Length>0) schema=GuestCharge;
            else if(Parked?.Length>0) schema=ParkedShips;
            else if(schema==CrewShares && Cells?.Length>0) schema=CrewCharge;
            static bool Grip(ItemStack[] slots) => slots!=null && Array.Exists(slots,s=>s.HasGripData);
            if(Grip(Pack) || Grip(Stores) || Grip(Closet) ||
                Parked!=null && Array.Exists(Parked,p=>Grip(p?.Stores) || Grip(p?.Closet))) schema=Grips;
            if(Vessel.Greenhouse.State!=0 || Parked!=null && Array.Exists(Parked,p=>p!=null && p.Vessel.Greenhouse.State!=0))
                schema=RoofFreight;
            static bool HasKit(ShipRecord ship) => ship?.Printing==(int)Inventory.Tool.Satellite ||
                ship?.Cargo!=null && Array.Exists(ship.Cargo,job=>job?.Relay==true);
            if(HasKit(this) || Parked!=null && Array.Exists(Parked,HasKit)) schema=Relays;
            if(Satellites?.Length>0)
            {
                var relays=new HashSet<int>();
                foreach(var s in Satellites)
                    if(!s.Valid || s.Epoch>Epoch || !relays.Add(s.Id)) return -1;
                schema=Relays;
            }
            if(Parked!=null && Array.Exists(Parked,p=>p!=null && (p.ParkedDrill.Attached || p.ParkedDrill.Grams>0)))
                schema=StoredDrills;
            // Earlier readers know the fitting slot but refuse newer kinds in it.
            static int CaseSchema(ItemStack[] slots)
            {
                int version=0;
                if(slots!=null) foreach(var slot in slots)
                    if(slot.Item==Inventory.Tool.Fitting) version=Math.Max(version,FittingSchema(slot.Fitting));
                return version;
            }
            static int ShipCases(ShipRecord ship)
            {
                if(ship==null) return 0;
                int stored=Math.Max(CaseSchema(ship.Stores),CaseSchema(ship.Closet));
                if(ship.Printing<256) return stored;
                int row=Print.SavedRow(ship.Printing);
                return Math.Max(stored,row>0?FittingSchema(Print.Table[row-1].Fitting):PrintedCases);
            }
            if(Stay.PaidPrint!=0 || Homes?.Visitors!=null && Array.Exists(Homes.Visitors,v=>v.PrintNumber!=0))
                schema=Math.Max(schema,YardCases);
            bool hostTrail=Stay.GroundSegment!=0;
            if(Stay.WaitingOre!=null && Array.Exists(Stay.WaitingOre,s=>!Stuff.IsOre(s.Item) || !s.Valid)) return -1;
            if(Stay.Guest!=GuestSave.Legacy || !hostTrail && Stay.WaitingOre?.Length>0)
            {
                if(!Stay.Present || Stay.Guest is not (GuestSave.Checkpoint or GuestSave.Final)) return -1;
                schema=GuestOre;
            }
            if(Stay.LockerOrder!=0)
            {
                if((uint)Stay.LockerPocket>=ItemStore.Pack || !Stay.LockerDeposit.Valid) return -1;
                schema=LockerOrders;
            }
            if(Homes?.LockerReceipts?.Length>0) schema=LockerOrders;
            if(Stay.Mined!=0 || Stay.Miner!=0 || !hostTrail && Stay.Seam!=0 || Stay.PendingReport!=0)
            {
                if(!Stay.Present || !(Stay.Seam is >=0 and <1)) return -1;
                if(Stay.PendingReport!=0 && Stay.Guest==GuestSave.Legacy) return -1;
                if(Stay.Mined==0 ? Stay.Miner!=0 || Stay.PendingReport==0 : Stay.Miner<=0) return -1;
                schema=MinedOre;
            }
            if(!string.IsNullOrEmpty(Stay.GroundAwards))
            {
                if(!Stay.Present || Stay.Guest!=GuestSave.Legacy ||
                    CrewGroundBook.Restore(Stay.PilotHashes,Stay.GroundAwards)==null) return -1;
                schema=GroundAwards;
            }
            if(hostTrail)
            {
                if(!Stay.Present || Stay.GroundSegment<1 || Stay.Guest!=GuestSave.Legacy || Stay.Mined!=0 ||
                    !(Stay.Seam is >=0 and <1)) return -1;
                schema=GroundTrail;
            }
            if(Stay.LastHold<0 || Stay.LastHold>Stay.PrinterSerial) return -1;
            if(Stay.PrinterSerial!=0 || Stay.PrinterOrder.Number!=0 || Stay.PrinterReceipts?.Length>0)
            {
                if(!Stay.Present || Stay.PrinterPilot is <0 or >65535 || Stay.PrinterSerial<0 || Stay.PrinterOrder.Number!=0 &&
                    (Stay.PrinterOrder.Number!=Stay.PrinterSerial || !Stay.PrinterOrder.Valid)) return -1;
                var pilots=new HashSet<int>();
                foreach(var receipt in Stay.PrinterReceipts??Array.Empty<CrewMakers.Receipt>())
                    if(receipt.Pilot is <0 or >65535 || receipt.Number<=0 || !pilots.Add(receipt.Pilot)) return -1;
                schema=Stay.PrinterOrder.Hold.Empty && Stay.LastHold==0?PrinterOrders:HoldOrders;
            }
            if(Piles is { Length:>0 })
            {
                if(!DroppedPile.Valid(Piles)) return -1;
                schema=Math.Max(schema,DroppedItems);
            }
            if(Stay.PileSerial!=0 || Stay.PilePending || !string.IsNullOrEmpty(Stay.SharedPiles))
            {
                if(!Stay.Present || Stay.PileSerial<0 || Stay.PilePending && (Stay.PileSerial==0 ||
                    (uint)Stay.PilePocket>=ItemStore.Pack || !Stay.PileDeposit.Valid) ||
                    PileBook.Restore(Stay.SharedPiles)==null) return -1;
                schema=SharedDrops;
            }
            if(!(LooseSoil>=0 && LooseSoil<=GroundTool.Full && PackingSeconds>=0 && PackingSeconds<=SoilPacking.Duration)) return -1;
            if(LastCrateAward>Stay.Mined) return -1;
            if(LooseSoil>0 || PackingSoil || CrateReady || LastCrateAward!=0) schema=PackedSoil;
            schema=Math.Max(schema,CaseSchema(Pack));
            schema=Math.Max(schema,ShipCases(this));
            if(Parked!=null) foreach(var ship in Parked) schema=Math.Max(schema,ShipCases(ship));
            // A relay can outlive the home it reports on.
            if(Satellites!=null && Array.Exists(Satellites,s=>s.Home>byte.MaxValue) ||
                FounderCases!=null && Array.Exists(FounderCases,c=>c.site>byte.MaxValue) ||
                Vessel.Greenhouse.Site>byte.MaxValue || Parked!=null && Array.Exists(Parked,p=>p!=null && p.Vessel.Greenhouse.Site>byte.MaxValue))
                schema=Math.Max(schema,WideHomes);
            if(Homes?.Sites==null) return schema;
            var ids=new HashSet<int>();
            foreach(var s in Homes.Sites)
            {
                if(!ids.Add(s.Id)) return -1;
                if(s.Id>byte.MaxValue) schema=Math.Max(schema,WideHomes);
                // Older home printers would silently discard a paid fitting job.
                if(s.Prints!=null && Array.Exists(s.Prints,p=>p.Makes>=256)) schema=Math.Max(schema,YardCases);
                // Ordinary home recovery skips unreadable lockers. Grips and packed fittings must survive intact.
                if(s.Lockers!=null && Array.Exists(s.Lockers,l=>Grip(l.Slots) || CaseSchema(l.Slots)>0))
                {
                    if(!Homes.Present || !HomeRecord.Read(s,0,out var home,legacy:true)) return -1;
                    var seen=new HashSet<int>();
                    foreach(var locker in s.Lockers)
                    {
                        if(!seen.Add(locker.Id) || (uint)locker.Id>ushort.MaxValue) return -1;
                        int cases=CaseSchema(locker.Slots);
                        if(cases>0) schema=Math.Max(schema,cases);
                        else if(!Grip(locker.Slots)) continue;
                        if(!home.Lockers.TryGetValue((ushort)locker.Id,out var store) ||
                            !ItemStore.Valid(locker.Slots,store.Slots.Length)) return -1;
                    }
                    schema=Math.Max(schema,Grips);
                }
                byte[] bytes;
                try { bytes=Convert.FromBase64String(s.Works??""); }
                catch(FormatException) { return -1; }
                bool solo=HomeRecord.Solo(s,out bool large,out int packed);
                schema=Math.Max(schema,packed);
                if(large) schema=Math.Max(schema,LargeHomes);
                if(!solo && (bytes.Length==0 || bytes[0] is 1 or 4)) continue;
                if(!Homes.Present || Homes.Stock is <0 or >1000000 || !HomeRecord.Read(s,0,out var site,legacy:true)) return -1;
                if(solo) schema=Math.Max(schema,17);
                if(bytes.Length==0) return -1;
                if(bytes[0] is 1 or 4) continue;
                if(bytes[0] is not (2 or 3) || !solo && !HomeRecord.Batteries(s,site)) return -1;
                schema=Math.Max(schema,bytes[0]==3?16:15);
            }
            return schema;
        }

        internal JourneyRecord Board(int index)
        {
            var next=Copy();
            next.Parked=(ShipRecord[])Parked.Clone();
            var left=new ShipRecord();
            CopyShipTo(left);
            left.Now.Pilot=default;
            // Bed depletion, portable pumps and guest rigs stay with the world.
            left.ParkedDrill=Wells.Own;
            next.Wells.Own=Parked[index].ParkedDrill;
            Parked[index].CopyShipTo(next);
            next.Parked[index]=left;
            // Socketed cells stay in the house. The garage goes with its hull.
            if(Cells?.Length>0)
            {
                left.Cells=Array.FindAll(Cells,c=>c.Place!=CellPlace.Home);
                var cells=new List<FuelCell>(next.Cells??Array.Empty<FuelCell>());
                foreach(var cell in Cells) if(cell.Place==CellPlace.Home) cells.Add(cell);
                next.Cells=cells.ToArray();
            }
            next.Focus=0;
            // The mooring is also what a walker sees. A parked cabin keeps
            // its controls, but never resumes the old pilot, clock or motion.
            var mark=next.Port;
            double radius=OceanWorld.RadiusOf(mark.World);
            if(!next.Now.Present) next.Now=new FlightRecord {
                Present=true, Gear=true, Limit=1,
                State=(int)(mark.Buried?FlightRecord.Rest.Buried:FlightRecord.Rest.Landed)
            };
            next.Now.Course=new VesselCourse {
                Present=true, World=mark.World, Pose=mark.Pose, Epoch=Epoch,
                Position=(radius+mark.Deck)*Orbit.Radial(mark.East/radius,mark.North/radius)
            };
            next.Now.Left=Now.Left;
            next.Now.Bound=Now.Bound;
            next.Now.Pilot=new PilotRecord { Present=true, Seat=(int)Expedition.Station.Walking, Feet=next.Hull.Side.Landing };
            return next;
        }

        internal bool ValidParked()
        {
            if(Parked==null) return true;
            if(Parked.Length>ParkedLimit) return false;
            foreach(var ship in Parked)
            {
                // A missing hull definition only rules out checks against its deck plan.
                if(ship==null || ship.Ship<=0 || !ship.ParkedDrill.Valid ||
                    ship.Ship!=ShipType.Turnstone.Id && (ship.ParkedDrill.Attached || ship.ParkedDrill.Grams>0) ||
                    !ship.Tanks.Valid || !ship.Drift.Valid ||
                    ship.Now.Present && (!ship.Now.Valid || ship.Now.Engine || ship.Now.Lies is not (FlightRecord.Rest.Landed or FlightRecord.Rest.Buried or FlightRecord.Rest.Wreck)) ||
                    ship.Stores?.Length>0 && !ItemStore.Valid(ship.Stores,ItemStore.Ship) ||
                    ship.Closet?.Length>0 && !ItemStore.Valid(ship.Closet,ItemStore.Locker) ||
                    ShipType.Find(ship.Ship) is ShipType type && (!ship.Trike.Valid(type.Garage) ||
                        !ship.Drover.Valid(type.Garage,VehicleSpec.Drover) || !CellRecord.Valid(ship.Cells,type.Trike)) ||
                    !ship.ValidShip(ShipType.Find(ship.Ship),ship.Drover.Present,credits:0,focus:0)) return false;
            }
            return true;
        }

        internal bool Valid()
        {
            // A flight that cannot be read never costs the journey. It continues at its port.
            if(Now.Present && !Now.Valid) { Debug.LogWarning("The saved flight cannot be read. It continues at the last landing."); Now=default; }
            if(!Drift.Valid) Drift=default; // Nor does snow
            var hull=Hull;
            if(hull==null || Sounder || !Wells.Valid(hull) || !Tripod.Valid) return false;
            if(!Attributes.Valid) return false;
            if(Stay.GuestAttributes is { Length:>0 } guests)
            {
                if(!Stay.Present || guests.Length>(Stay.PilotHashes?.Length??0)) return false;
                foreach(var pilot in guests) if(!pilot.Valid) return false;
            }
            if(Stay.GuestCells is { Length:>0 } readings)
            {
                var ids=new HashSet<int>();
                foreach(var reading in readings)
                {
                    int peer=CellLedger.Issuer(reading.Id);
                    if(!Stay.Present || reading.Id<=0 || peer<=0 || peer>(Stay.PilotHashes?.Length??0) ||
                        !ids.Add(reading.Id) || !(reading.Charge is >=0 and <=FuelCell.Capacity)) return false;
                }
            }
            if(GravityRevision is <0 or >BinarySystem.CurrentGravity) return false;
            if(Terrain is <0 or >ReliefMap.Current || Version<14 && Terrain!=0) return false;
            if(Version<1 || Version>LatestSchema || SchemaForOrders()!=Math.Max(Version,Schema) || (uint)Target>=OceanWorld.WorldCount ||
                !GroundLog.Parse(Ground,null) ||
                !(Epoch is >=0 and <=1e10 && Weather is >=0 and <=1e10f &&
                  Suit>=0 && Suit<=Outfits.LargestTank && Worn is >=0 and <=Outfits.Count &&
                  (!(Closet?.Length>0) || ItemStore.Valid(Closet,ItemStore.Locker)) && Oxygen is >=0 and <=100 && Credits>=0) ||
                Air.Present && !(TrikeAir is >=0 and <=TrikeTether.Capacity) ||
                !Trike.Valid(hull.Garage) || !Drover.Valid(hull.Garage,VehicleSpec.Drover) || !(DroverAir is >=0 and <=TrikeTether.Capacity) || !CellRecord.Valid(Cells,hull.Trike) ||
                !Inventory.ValidPack(this) || Trodden?.Length>FloraTread.Capacity) return false;
            return ValidShip(hull,Drover.Present,Credits,Focus) && ValidParked();
        }
    }

    // The rooms of the hauler as her pilot left them. Nothing in here can cost a
    // journey. Whatever a build does not know, it leaves in its parked place.
    [Serializable]
    internal struct VesselRecord
    {
        public bool Present, Ramp, Wipers, HoldDoor, CellDoor, Drive;
        public int Switches;
        // As in CabinRecord.
        public bool HeaterChosen;
        // Where the crane was left. A case may hang on her.
        public bool Crane;
        // Her control was in his hand.
        public bool Control;
        public Vector3 Hook;
        public float HookTurn;
        public SolarPallet Solar;
        public RoofLoad Greenhouse;
        public string Fittings;
        // The window in the roof.
        public bool Roof;

        internal static VesselRecord Capture(Expedition game)
        {
            if(game.Hull.Plan==null || !game.Model || game.Crew?.Visiting==true) return default;
            var fittings=new byte[game.joinery.FittingCount];
            game.joinery.CaptureFittings(fittings);
            var hook=game.Cargo.Controller?.Pose??default;
            // The save has the vehicle on its wheels, so the hook is up and out of its way.
            if(game.Cargo.Hanging!=null) hook.Drop=0;
            return new VesselRecord
            {
                // The ramp only stays down where the ship stands.
                Present=true, Ramp=game.RampRequested && game.FreightLanded, Wipers=game.systems.Panel?.Wipers==true,
                HoldDoor=game.Bay.CargoDoor?.Open==true, CellDoor=game.Bay.Door.Open, Drive=game.Bay.Isolated,
                Switches=(int)game.systems.SwitchState, HeaterChosen=true, Crane=game.Cargo.Controller!=null, Control=game.Craning,
                Solar=game.Cargo.Solar, Greenhouse=game.Cargo.House,
                Hook=new Vector3(hook.At.x,hook.Drop,hook.At.y), HookTurn=hook.Turn, Fittings=Convert.ToBase64String(fittings), Roof=game.Skylight?.Open==true
            };
        }

        internal readonly void Restore(Expedition game)
        {
            if(!Present || game.Hull.Plan==null) return;
            game.systems.FollowSwitches((uint)(CabinSystems.SavedSwitches(Switches,HeaterChosen)&CabinSystems.SwitchMask(game.Hull)),true);
            game.systems.Panel?.Restore(Wipers);
            game.Skylight?.Settle(Roof);
            var hook=new CranePose { At=new(Hook.x,Hook.z),Drop=Hook.y,Turn=HookTurn };
            game.Cargo.Solar=game.Hull==ShipType.Dray && Solar.Valid ? Solar : default;
            game.Cargo.House=game.Hull==ShipType.Heron && Crane && Greenhouse.Valid ? Greenhouse : default;
            game.Cargo.Restore(Crane && hook.Valid ? hook : null);
            game.CraneKept=Crane && Control;
            if(HoldDoor && game.Bay.CargoDoor is { Open:false } hold) hold.Toggle();
            if(CellDoor && !game.Bay.Door.Open) game.Bay.Door.Toggle();
            if(Drive && !game.Bay.Isolated) game.Bay.Isolate();
            if(Ramp && !game.RampRequested) game.ToggleCargoRamp();
            var fittings=new byte[game.joinery.FittingCount];
            // Older saves end after the lockers and leave the blinds as they are.
            game.joinery.CaptureFittings(fittings);
            if(Convert.TryFromBase64String(Fittings??"",fittings,out int count) && count>=Joinery.CutterFittings) game.joinery.RestoreFittings(fittings);
        }
    }

    // Personal landmarks stay in planet-fixed radians. Never derive them from
    // a freight contract, a local terrain tile or the current flight target.
    [Serializable]
    internal struct SurfacePinRecord
    {
        public int World;
        public double Latitude, Longitude;
        // Empty in saves from before places had names. RestorePins cleans or
        // drops whatever does not hold up. A place never costs the journey.
        public string Name;
        public int Kind;
        public bool Followed;
    }

    public sealed partial class StarMap
    {
        internal void CapturePins(JourneyRecord state)
        {
            state.SurfacePins=new(OceanWorld.WorldCount);
            for(int world=0;world<OceanWorld.WorldCount;world++)
                for(int i=0;i<SurfacePinCount(world);i++)
                {
                    var place=Place(world,i);
                    state.SurfacePins.Add(new SurfacePinRecord {World=world,Latitude=place.Latitude,Longitude=place.Longitude,
                        Name=place.Name,Kind=(int)place.Kind,Followed=Followed(world)==i});
                }
        }

        internal void RestorePins(List<SurfacePinRecord> pins)
        {
            ClearSurfacePins();
            if(pins==null) return;
            foreach(var pin in pins)
            {
                string name=pin.Name;
                if(pin.World==0 && pin.Kind==(int)PlaceKind.Ore && name=="Unknown ore")
                    name=LandingSite.SurveyName(pin.Latitude,pin.Longitude)??"Ore";
                int index=AddPlace(pin.World,new Landmark {Latitude=pin.Latitude,Longitude=pin.Longitude,
                    Name=name,Kind=Landmark.ValidKind(pin.Kind)?(PlaceKind)pin.Kind:PlaceKind.Flag});
                // Older saves listed the followed pin of each world last.
                if(index>=0 && (pin.Followed || string.IsNullOrEmpty(pin.Name))) followed[pin.World]=index;
            }
        }
    }

    // Every cell of a solo journey belongs to the one ship. Saves from before
    // the cells have none and keep a single charge in the trike's record.
    internal static class CellRecord
    {
        internal static bool Valid(FuelCell[] cells,bool trike)
        {
            if(!(cells?.Length>0)) return true;
            if(!CellLedger.Valid(cells)) return false;
            // Any ship may have come from a home where a Sounder left some.
            foreach(var cell in cells)
                if(cell.Home!=0 || cell.Ship>0 || !trike && cell.Place!=CellPlace.Home || cell.Place==CellPlace.Bay && cell.Slot>=2*CellLedger.Bays) return false;
            return true;
        }
    }

    // One of these for each vehicle. Journeys from before the Drover have none for it.
    [Serializable]
    internal struct TrikeRecord
    {
        // Gone fell out of an open stern and waits at the next depot.
        public bool Present, Parked, Drowned, Gone;
        // While parked: straps hold it to the floor.
        public bool Lashed;
        // Read from older saves only. First litres out of eight, then the
        // charge of a fixed battery, flagged so that zero can mean flat.
        public float Fuel, Charge;
        public bool Electric;
        public Vector3 Position;
        public Quaternion Rotation;
        // Left on a planet, perhaps on its side. The position is then its height
        // above the sea and the rotation that to the axes of the planet.
        public bool Afield, Lying;
        public int World;
        public double East,North,Radius;

        readonly Perch Spot => new() { World=World,East=East,North=North,Radius=Radius,Level=Position.y,Pose=Rotation };

        internal delegate void Leave(ref Perch spot,float above);
        internal void Resize(Leave leave)
        {
            if(!Afield) return;
            var spot=Spot;
            leave(ref spot,0);
            (East,North,Radius,Position.y,Rotation)=(spot.East,spot.North,spot.Radius,spot.Level,spot.Pose);
        }

        const float FormerTank=8;

        // The earliest saves have neither field. A saved zero is a flat battery.
        internal readonly float KWh => !Present ? CargoTrike.BatteryKWh :
            Electric ? Charge : Fuel/FormerTank*CargoTrike.BatteryKWh;

        internal readonly bool Valid(VehicleHold hold,VehicleSpec spec=null) => !Present ? !Parked && !Afield && !Drowned && !Gone && Fuel==0 && Charge==0 :
            hold!=null && !(Parked && Gone) && Fuel is >=0 and <=FormerTank && Charge is >=0 and <=CargoTrike.BatteryKWh &&
            (!Afield || !Parked && !Gone && Spot.Valid) && (!Parked || Quaternion.Dot(Rotation,Rotation) is >.999f and <1.001f &&
                hold.Holds(spec??VehicleSpec.Trike,Position,Rotation));

        internal static TrikeRecord Capture(Vehicle trike)
        {
            if(trike==null) return default;
            // Tripped motors dry out on the shelf. Ruined electronics do not.
            var record=new TrikeRecord { Present=true, Drowned=trike.Dead, Gone=trike.Gone };
            // Continue always returns to the last safe landing. A dismounted
            // vehicle inside the bay has a pose tied to that deck. One outside
            // stands on its planet, also when its driver is still on it.
            if(trike.Root && trike.Hung)
            {
                // Off the hook and on its wheels. Without a free place it goes to its berth.
                if(trike.Shelf is Pose shelf) (record.Position,record.Rotation,record.Parked)=(shelf.position,shelf.rotation,true);
            }
            else if(trike.Root && trike.Docked)
            {
                record.Position=trike.Root.position;
                record.Rotation=trike.Root.rotation;
                record.Parked=true;
                record.Lashed=trike.Lashed;
            }
            else if(trike.Root && trike.Outside is Perch spot && spot.Valid)
            {
                record.Afield=true;
                record.Lying=trike.Loose;
                (record.World,record.East,record.North,record.Radius)=(spot.World,spot.East,spot.North,spot.Radius);
                record.Position=new Vector3(0,spot.Level,0);
                record.Rotation=spot.Pose;
            }
            return record;
        }

        internal readonly void Restore(Vehicle trike,float oxygen)
        {
            if(trike==null) return;
            // Keep the air reserve, never a live service or suit connection.
            trike.DisconnectService();
            trike.Tether.Restore(oxygen);
            trike.RestoreFlood(Drowned);
            if(Parked && trike.RestorePark(Position,Rotation)) { trike.Lashed=Lashed; return; }
            if(Afield && trike.RestoreLeft(Spot,Lying)) return;
            trike.Return();
            if(Gone) trike.Cast();
            if(Parked) Debug.LogWarning($"Saved {trike.Spec.Name} position unavailable. Using its berth.");
        }
    }

    [Serializable]
    internal struct Mooring
    {
        public int World;
        public double East, North;
        public float Deck;
        public Quaternion Pose;
        // Held in the ground, at any angle and below its surface.
        public bool Buried;

        internal bool Valid => (uint)World<OceanWorld.WorldCount &&
            Math.Abs(East)<=OceanWorld.RadiusOf(World)*Math.PI*.5+.01 && Math.Abs(North)<=OceanWorld.RadiusOf(World)*Math.PI+.01 &&
            Deck is >=-400 and <=10000 && Quaternion.Dot(Pose,Pose) is >.999f and <1.001f &&
            (Buried || (Pose*Vector3.up).y>0);
    }

    public readonly partial struct LandingSite
    {
        internal static LandingSite Recover(Mooring port,bool keepBerths=false)
        {
            if(!OceanWorld.TryLand(port.World,port.East,port.North,out float deck,out var up))
                return Current; // Terrain generator changed. Use the seeded home clearing.
            var site=RestoredSite(port,deck,up);
            // A returning pilot moves one ship. The crew's landing clearings stay on their original world.
            if(keepBerths) return site;
            Reserve(null);
            // The ground that the title laid around this very mark can stay.
            var old=Current;
            if(old.World!=site.World || old.terrainSeed!=site.terrainSeed || old.East!=site.East || old.North!=site.North ||
                old.forward!=site.forward) ReservationEpoch++;
            return Current=site;
        }

        static LandingSite RestoredSite(Mooring port,float deck,Vector3 up)
        {
            if(port.Buried) return new LandingSite(port.World,port.East,port.North,port.Deck,Vector3.up,port.Pose*Vector3.forward);
            // Journeys from before saved ground have no craters. Re-seat the ship
            // if the old mark left the gear below the regenerated surface.
            bool intact=Mathf.Abs(deck-port.Deck)<.6f;
            // A dune can stand where an older generator left level ground.
            if(!intact && up.y<.985f && Level(port,out var shifted)) return shifted;
            var normal=intact?port.Pose*Vector3.up:up;
            var heading=Quaternion.FromToRotation(port.Pose*Vector3.up,normal)*port.Pose*Vector3.forward;
            return new LandingSite(port.World,port.East,port.North,intact?port.Deck:deck,normal,heading);
        }

        // The nearest surveyed clearing, on a spiral out to about a kilometre.
        internal static bool Level(Mooring port,out LandingSite site)
        {
            const int step=OceanWorld.Spacing;
            for(int i=0;i<1200;i++)
            {
                double range=30*Math.Sqrt(i), angle=i*2.39996323;
                int x=(int)Math.Round((port.East+Math.Cos(angle)*range)/step)*step;
                int z=(int)Math.Round((port.North+Math.Sin(angle)*range)/step)*step;
                float y=OceanWorld.IntactHeight(port.World,x,z,0);
                if(y>=3 && Survey(port.World,x,z,y,out site,out _)) return true;
            }
            site=default;
            return false;
        }
    }

    public sealed partial class Inventory
    {
        // Journeys from before stacks carry the three tools and one bottle.
        static bool Former(JourneyRecord data) => !(data.Pack?.Length>0);

        internal static bool ValidPack(JourneyRecord data)
        {
            if((uint)data.Selected>=SlotCount || data.Stores?.Length>0 && !ItemStore.Valid(data.Stores,ItemStore.Ship)) return false;
            if(!Former(data)) return ItemStore.Valid(data.Pack,ItemStore.Pack);
            if(data.Slots?.Length!=SlotCount || !(data.Reserve is >=0 and <=180)) return false;
            int present=0;
            foreach(var tool in data.Slots)
            {
                if(tool==Tool.None) continue;
                if(tool is <Tool.Cartridge or >Tool.Detector || (present & (1<<(int)tool))!=0) return false;
                present|=1<<(int)tool;
            }
            return present==((1<<(int)Tool.Cartridge)|(1<<(int)Tool.Monocular)|(1<<(int)Tool.Detector));
        }

        internal void Capture(JourneyRecord state)
        {
            state.PackingSoil=Packing.Running;
            // Once submitted, only the journal may deliver that crate.
            state.PackingSeconds=Packing.Waiting?0:Packing.Seconds;
            state.LastCrateAward=0; // Only a crew checkpoint has a matching guest account.
            state.CrateReady=Packing.Ready;
            state.Issued=Items.Count-1;
            state.BuilderIssued=!builderDue;
            state.Pack=(ItemStack[])Store.Slots.Clone();
            state.Selected=Math.Min(Selected,SlotCount-1);
        }

        internal void Restore(JourneyRecord state)
        {
            Reset();
            Packing=new SoilPacking { Running=state.PackingSoil, Seconds=state.PackingSeconds, Ready=state.CrateReady, LastAward=state.LastCrateAward };
            if(!Former(state)) Store.Load(state.Pack);
            else
            {
                Store.Clear();
                for(int i=0;i<SlotCount;i++)
                {
                    if(state.Slots[i]==Tool.None) continue;
                    Store.Slots[i]=ItemStack.Of(state.Slots[i]);
                    if(state.Slots[i]==Tool.Cartridge) Store.Slots[i].Charge=state.Reserve;
                    if(state.Slots[i]==Tool.Kit) Store.Slots[i].Charge=0;
                }
                // The new tools take their own keys if those are still free.
                foreach(var item in new[]{Tool.Builder,Tool.Kit,Tool.Mover})
                    if(Store.Slots[(int)item-1].Empty) Store.Slots[(int)item-1]=ItemStack.Of(item);
                    else Store.Add(item);
            }
            // A tool that came with a later build is handed out once. The foam was
            // the last one before anybody counted.
            for(int i=Math.Max(state.Issued,(int)Tool.Foam)+1;i<Items.Count;i++) if(Store.Holds((Tool)i)==0) Store.Add((Tool)i);
            builderDue=!state.BuilderIssued && Store.Holds(Tool.Grip)>0;
            Selected=state.Selected;
            CountStored();
        }

    }

    // Homes stay on their planets from one flight to the next. A home that
    // cannot be read never costs the journey, and the journey never costs a home:
    // it goes back into the next save as it was.
    [Serializable]
    internal sealed class HomeRecord
    {
        public bool Present;
        public int Stock;
        public SiteRecord[] Sites;
        // Shared with the host's solo world. Absent on older saves.
        public bool HasWorkshopHistory;
        public int WorkshopQuests;
        public MakerRecord[] StoredPots;
        // Stock that friends had left in their ships when they last went.
        public VisitorRecord[] Visitors;
        public LockerReceipt[] LockerReceipts;

        [Serializable]
        internal struct LockerReceipt
        {
            public string Pilot;
            public long Order;
            public bool Accepted;
            public ItemStack Withdrawal;
            // A tipped ore box: lumps that went into the tray and what stayed in the box.
            public bool Tip;
            public int Moved;
            public ItemStack[] Rest;

            internal readonly bool Valid => Pilot?.Length>0 && Order!=0 && Withdrawal.Valid &&
                (Rest==null || Array.TrueForAll(Rest,s=>s.Valid && Stuff.IsOre(s.Item))) && (!Tip || Moved<=0 || Rest!=null);
        }

        [Serializable]
        internal struct VisitorRecord
        {
            public string Id;
            public int Kg;
            public int PrintNumber, PaidRacks;
        }

        internal static int Kits(ItemStack[] slots)
        {
            int n=0;
            if(slots!=null) foreach(var s in slots) if(s.Item==Inventory.Tool.Kit) n+=s.Count;
            return n;
        }

        // Stock that the next ship starts with, since its new pack brings one kit.
        internal static int Racks(int stock,int kits) => Math.Max(0,VisitorBalance(stock,kits));

        // A returning guest can bring an empty pack. Keep the shortfall against
        // the starter kit until we know which pack arrived.
        internal static int VisitorBalance(int stock,int kits) => stock+Items.KitKg*(kits-1);
        internal static (int stock,int credit) VisitorStock(int balance) =>
            (Math.Max(0,balance),Items.KitKg+Math.Min(0,balance));

        [Serializable]
        internal struct SiteRecord
        {
            public int Id, Stock, Revision;
            public HomeAnchor Anchor;
            // Metres of the planet that the anchor was measured on.
            public double Radius;
            public string Name;
            // Four bytes for a panel, twelve for a fitting, ten for a room.
            public string Panels, Fittings, Air;
            // One byte per panel in Panels order. Absent when every face is intact.
            public string Conditions;
            // Older homes start at the local ground temperature.
            public string Temperatures;
            // Clocks of the planets and the weather, and the charge of every store.
            public double Epoch, Weather;
            public HomeNights Nights;
            // Last unattended builder settlement in UTC. Zero before this was recorded.
            public double BuilderTime;
            public ChargerRecord[] Chargers;
            public string Power;
            public string CablePilot;
            // Pads, how far they are, and what the robots are doing. Flights before 11 have none.
            public string Works;
            public LockerRecord[] Lockers;
            // Only printers with an order, work in progress or a thing ready. Older saves have none.
            public PrintRecord[] Prints;
            public HomeShipOrder.Record[] Ships;
            public OilRecord[] Tanks;
        }

        [Serializable]
        internal struct OilRecord
        {
            public int Id, Grams;
        }

        // The same product ID as the ship printer, and how far the job has progressed.
        // On its own, so that a locker in a save stays what it was.
        [Serializable]
        internal struct PrintRecord
        {
            public int Id, Makes;
            public float Done;
            public bool Waiting; // Older prints were paid for even at zero progress.
            internal static PrintRecord[] Capture(HomeSite site)
            {
                var prints=new List<PrintRecord>();
                foreach(var id in site.Printers.Keys)
                    if(Benches.State(site,id) is { Recipe:>0 } state)
                        prints.Add(new PrintRecord { Id=id, Makes=Print.Table[state.Recipe-1].ProductId, Done=state.Done, Waiting=state.Waiting });
                return prints.Count==0?null:prints.ToArray();
            }

            internal readonly void Restore(HomeSite site)
            {
                if(Id is >0 and <=ushort.MaxValue && site.Lockers.ContainsKey((ushort)Id) && site.Fittings[(ushort)Id].Kind==HomeKind.Printer)
                    Benches.Restore(site,(ushort)Id,Makes,Done,Waiting);
            }
        }

        // Works also travels on the wire, where a charge is only a byte.
        // Keep the remainder here, or repeated Continue can refill a battery.
        [Serializable]
        internal struct ChargerRecord
        {
            public int Id;
            public float Left, Right;
            public bool Single; // One robot, whose charge is Left.
            internal static ChargerRecord[] Capture(HomeSite site)
            {
                if(site.Crews.Count==0) return null;
                var pairs=new ChargerRecord[site.Crews.Count];
                int i=0;
                foreach(var crew in site.Crews.Values)
                    pairs[i++]=new ChargerRecord { Id=crew.Id, Left=crew.Units[0].Charge, Right=crew.Mate(0)?.Charge??0, Single=crew.Solo };
                return pairs;
            }

            internal readonly void Restore(HomeSite site)
            {
                if(Id is <=0 or >ushort.MaxValue || !site.Crews.TryGetValue((ushort)Id,out var crew)) return;
                static void RestoreOne(RobotUnit u,float charge)
                {
                    if(charge is >=0 and <=1 && Mathf.RoundToInt(charge*250)==Mathf.RoundToInt(u.Charge*250)) u.Charge=charge;
                }
                RestoreOne(crew.Units[0],Left);
                if(crew.Mate(0) is RobotUnit mate) RestoreOne(mate,Right);
            }

            // After Restore. A battery that is not the one in Works has not been taken over.
            internal readonly bool Matches(HomeSite site) => Id is >0 and <=ushort.MaxValue &&
                site.Crews.TryGetValue((ushort)Id,out var crew) && Single==crew.Solo &&
                Left==crew.Units[0].Charge && Right==(crew.Mate(0)?.Charge??0);
        }

        [Serializable]
        internal struct LockerRecord
        {
            public int Id;
            public ItemStack[] Slots;
            // The fire of a furnace. Lockers and older saves have none.
            public MakerRecord Fire;
        }

        internal static HomeRecord Capture(HomeLedger ledger,int peer,HomeField field=null,int visitorLimit=64)
        {
            var record=new HomeRecord { Present=true, Stock=ledger.Stock(peer), HasWorkshopHistory=true, WorkshopQuests=ledger.Workshop };
            if(ledger.StoredPots.Count>0) record.StoredPots=ledger.StoredPots.ToArray();
            var sites=new List<SiteRecord>();
            foreach(var site in ledger.Sites)
            {
                List<OilRecord> tanks=null;
                foreach(var f in site.Fittings.Values)
                    if(f.OilGrams>0) (tanks??=new()).Add(new OilRecord { Id=f.Id, Grams=f.OilGrams });
                var lockers=new List<LockerRecord>();
                foreach(var pair in site.Lockers)
                {
                    if(pair.Value.Empty && site.Fittings[pair.Key].Kind==HomeKind.DrayOutline) continue;
                    lockers.Add(new LockerRecord { Id=pair.Key, Slots=(ItemStack[])pair.Value.Slots.Clone(),
                        Fire=site.Furnaces.TryGetValue(pair.Key,out var fire)?fire.Capture():default });
                }
                sites.Add(new SiteRecord { Id=site.Id, Stock=site.Stock, Revision=site.Revision, Anchor=site.Anchor, Radius=OceanWorld.RadiusOf(site.Anchor.World), Name=site.Name,
                    Panels=Convert.ToBase64String(HomeCode.Panels(site,out var conditions)), Conditions=conditions, Fittings=Convert.ToBase64String(HomeCode.Fittings(site)),
                    Air=Convert.ToBase64String(HomeCode.Air(site)), Temperatures=Convert.ToBase64String(HomeCode.Temperatures(site)),
                    Epoch=double.IsNaN(site.Epoch)?BinarySystem.Time:site.Epoch, Weather=site.Weather, Nights=site.Nights,
                    Power=Convert.ToBase64String(HomeCode.Power(site)), CablePilot=site.Cable.GuestPilot,
                    BuilderTime=field?.BuilderTime(site)??0, Chargers=ChargerRecord.Capture(site),
                    Works=Convert.ToBase64String(RobotCode.Write(site)), Lockers=lockers.ToArray(), Prints=PrintRecord.Capture(site), Ships=HomeShipOrder.Capture(site), Tanks=tanks?.ToArray() });
            }
            sites.AddRange(ledger.Unread);
            record.Sites=sites.ToArray();
            var visitors=new List<VisitorRecord>();
            foreach(var v in ledger.Visitors) if(visitors.Count<visitorLimit)
            {
                ledger.PrintDebits.TryGetValue(v.Key,out var debit);
                visitors.Add(new VisitorRecord { Id=v.Key, Kg=v.Value, PrintNumber=debit.number, PaidRacks=debit.paid });
            }
            record.Visitors=visitors.ToArray();
            record.LockerReceipts=new List<LockerReceipt>(ledger.LockerReceipts.Values).ToArray();
            return record;
        }

        internal static void Restore(HomeRecord record,HomeLedger ledger,int peer,IHomeWorld world)
        {
            ledger.Clear();
            bool known=record?.Present==true;
            ledger.Provision(peer,known && record.Stock is >=0 and <=1000000?record.Stock:HomeLedger.Issued);
            if(known && record.Visitors!=null) foreach(var v in record.Visitors) if(v.Id?.Length>0 && v.Kg>=-Items.KitKg && v.Kg<=1000000)
            {
                ledger.Visitors[v.Id]=v.Kg;
                if(v.PrintNumber!=0 && v.PaidRacks is >=0 and <=1000000) ledger.PrintDebits[v.Id]=(v.PrintNumber,v.PaidRacks);
            }
            if(!known) return;
            if(record.LockerReceipts!=null) foreach(var receipt in record.LockerReceipts)
                if(receipt.Valid)
                    ledger.LockerReceipts[receipt.Pilot]=receipt;
            ledger.Workshop=record.WorkshopQuests & QuestBits.Workshop;
            if(record.StoredPots!=null) ledger.StoredPots.AddRange(record.StoredPots);
            if(record.Sites==null) return;
            foreach(var saved in record.Sites)
            {
                if(!Read(saved,peer,out var site) || ledger.Find(site.Id)!=null)
                {
                    ledger.Unread.Add(saved);
                    Debug.LogWarning($"Home {saved.Id} could not be read. It stays in the save.");
                    continue;
                }
                site.Nights=saved.Nights;
                if(world is HomeField yard) yard.RecoverDelivery(site);
                ledger.Adopt(site,world);
                ledger.CheckWorkshop(site,!record.HasWorkshopHistory);
                HomeCode.Air(site,Convert.FromBase64String(saved.Air??""));
                HomeCode.Temperatures(site,Convert.FromBase64String(saved.Temperatures??""));
                HomeCode.Power(site,Convert.FromBase64String(saved.Power??""),saved.Epoch,saved.Weather);
                if(site.Cable.Lies && !string.IsNullOrEmpty(saved.CablePilot))
                    site.Cable.GuestPilot=saved.CablePilot;
                if(world is HomeField field && site.Crews.Count>0) field.RestoreBuilders(site,saved.BuilderTime);
            }
        }

        // By the fittings and by the batteries, so that a record which has lost one of them is noticed.
        internal static bool Solo(in SiteRecord saved,out bool large,out int packed)
        {
            packed=0;
            // Removing earlier fittings can leave a high pad or charger ID in a small home.
            large=(saved.Panels?.Length??0)>4*((512*HomeCode.PanelBytes+2)/3);
            bool solo=false;
            if(saved.Chargers!=null) foreach(var battery in saved.Chargers) solo|=battery.Single;
            var bytes=new byte[(saved.Fittings?.Length??0)/4*3];
            if(!Convert.TryFromBase64String(saved.Fittings??"",bytes,out int size)) return solo;
            large|=size>128*HomeCode.FittingBytes;
            for(int i=0;i+HomeCode.FittingBytes<=size;i+=HomeCode.FittingBytes)
            {
                if(!HomeCode.Read(bytes.AsSpan(i),out var f,legacy:true)) continue;
                large|=f.Id>128;
                solo|=f.Solo;
                if(f.Packed) packed=Math.Max(packed,JourneyRecord.FittingSchema(f.Kind));
            }
            return solo;
        }

        // Solos and paid order records need one battery per charger.
        // Legacy yards of pairs can still load without battery records.
        internal static bool Batteries(in SiteRecord saved,HomeSite site)
        {
            int chargers=0;
            foreach(var f in site.Fittings.Values) if(f.Kind==HomeKind.Charger) chargers++;
            if(site.Crews.Count!=chargers || saved.Chargers?.Length!=chargers) return false;
            var ids=new HashSet<int>();
            foreach(var battery in saved.Chargers) if(!ids.Add(battery.Id) || !battery.Matches(site)) return false;
            return true;
        }

        internal static bool Read(in SiteRecord saved,int owner,out HomeSite site,bool legacy=false)
        {
            var anchor=saved.Anchor;
            // On a planet of another size a home keeps its latitude and longitude.
            double radius=(uint)anchor.World<OceanWorld.WorldCount?OceanWorld.RadiusOf(anchor.World):saved.Radius;
            if(saved.Radius>1 && saved.Radius!=radius)
            {
                anchor.East*=radius/saved.Radius;
                anchor.North*=radius/saved.Radius;
            }
            site=new HomeSite { Id=(ushort)saved.Id, Owner=owner, Anchor=anchor, Name=HomeLedger.Clean(saved.Name), Stock=saved.Stock, Revision=Math.Max(1,saved.Revision) };
            if(saved.Id is <1 or >HomeLedger.Homes || saved.Stock is <0 or >1000000 || !anchor.Valid) return false;
            try
            {
                if(!HomeCode.Panels(site,Convert.FromBase64String(saved.Panels??""),Convert.FromBase64String(saved.Conditions??"")) ||
                    !HomeCode.Fittings(site,Convert.FromBase64String(saved.Fittings??""),legacy)) return false;
                Convert.FromBase64String(saved.Air??"");
                if(Convert.FromBase64String(saved.Temperatures??"").Length%4!=0) return false;
                Convert.FromBase64String(saved.Power??"");
                if(!RobotCode.Read(site,Convert.FromBase64String(saved.Works??""))) return false;
                if(saved.Chargers?.Length==site.Crews.Count) foreach(var pair in saved.Chargers) pair.Restore(site);
                if(Solo(saved,out _,out _) && !Batteries(saved,site)) return false;
            }
            catch(FormatException) { return false; }
            if(saved.Lockers!=null)
                foreach(var locker in saved.Lockers)
                {
                    // What a locker held can be lost. The home around it stays.
                    if(!site.Lockers.TryGetValue((ushort)locker.Id,out var store) || !store.Load(locker.Slots))
                        Debug.LogWarning($"A locker of home {saved.Id} could not be read.");
                    else if(site.Fittings[(ushort)locker.Id].Kind==HomeKind.Furnace) Furnaces.Of(site,(ushort)locker.Id).Restore(locker.Fire);
                    else site.Stock+=HomeLedger.Unpack(store);
                }
            if(saved.Tanks!=null) foreach(var oil in saved.Tanks)
            {
                if(oil.Id is <1 or >ushort.MaxValue || !site.Fittings.TryGetValue((ushort)oil.Id,out var tank) ||
                    tank.Kind!=HomeKind.OilTank || tank.OilGrams!=0 || oil.Grams<=0 || oil.Grams>HomeFitting.OilLimit) return false;
                tank.OilGrams=oil.Grams;
                site.Fittings[tank.Id]=tank;
            }
            if(saved.Ships!=null) foreach(var ship in saved.Ships) if(!HomeShipOrder.Restore(site,ship)) return false;
            if(saved.Prints!=null) foreach(var print in saved.Prints) print.Restore(site);
            return site.Kept || site.Stock>0;
        }
    }

    // The same few bytes in the save and on the wire.
    internal static class HomeCode
    {
        internal const int PanelBytes=4, FittingBytes=12, RoomBytes=10;

        internal static byte[] Panels(HomeSite site) => Panels(site,out _);

        internal static byte[] Panels(HomeSite site,out string conditions)
        {
            byte[] states=null;
            var bytes=new byte[site.Parts.Count*PanelBytes];
            int i=0;
            foreach(var p in site.Parts.Values)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i),p.Key);
                bytes[i+2]=(byte)p.Kind;
                bytes[i+3]=(byte)p.State;
                if(p.Condition!=PanelCondition.Intact)
                {
                    states??=new byte[site.Parts.Count];
                    states[i/PanelBytes]=(byte)p.Condition;
                }
                i+=PanelBytes;
            }
            conditions=states==null?null:Convert.ToBase64String(states);
            return bytes;
        }

        internal static bool Panels(HomeSite site,ReadOnlySpan<byte> bytes,ReadOnlySpan<byte> conditions=default)
        {
            if(!conditions.IsEmpty && conditions.Length*PanelBytes!=bytes.Length) return false;
            if(bytes.Length%PanelBytes!=0 || bytes.Length>HomeShape.Parts*PanelBytes) return false;
            for(int i=0;i<bytes.Length;i+=PanelBytes)
            {
                var part=new HomePart(BinaryPrimitives.ReadUInt16LittleEndian(bytes[i..]),(HomeKind)bytes[i+2],bytes[i+3]);
                if(!conditions.IsEmpty) part.Condition=(PanelCondition)conditions[i/PanelBytes];
                if(!part.ValidCondition || !HomeShape.Fits(part.Kind,part.Key) || !site.Parts.TryAdd(part.Key,part)) return false;
            }
            return true;
        }

        internal static byte[] Fittings(HomeSite site)
        {
            var bytes=new byte[site.Fittings.Count*FittingBytes];
            int i=0;
            foreach(var f in site.Fittings.Values)
            {
                Write(bytes.AsSpan(i),f);
                i+=FittingBytes;
            }
            return bytes;
        }

        // A compost batch needs the whole state byte. Use a spare mount bit
        // for the bin's origin in both saved homes and crew snapshots.
        const byte BinCase=128;
        internal static void Write(Span<byte> to,in HomeFitting f)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(to,f.Id);
            to[2]=(byte)f.Kind;
            to[3]=f.State;
            BinaryPrimitives.WriteInt16LittleEndian(to[4..],f.X);
            BinaryPrimitives.WriteInt16LittleEndian(to[6..],f.Y);
            BinaryPrimitives.WriteInt16LittleEndian(to[8..],f.Z);
            to[10]=f.Yaw;
            to[11]=(byte)f.Mount;
            if(f.Kind==HomeKind.Compost && f.PackedBin) to[11]|=BinCase;
        }

        internal static bool Read(ReadOnlySpan<byte> from,out HomeFitting f,bool legacy=false)
        {
            f=default;
            if(from.Length<FittingBytes) return false;
            f=new HomeFitting { Id=BinaryPrimitives.ReadUInt16LittleEndian(from), Kind=(HomeKind)from[2], State=from[3],
                X=BinaryPrimitives.ReadInt16LittleEndian(from[4..]), Y=BinaryPrimitives.ReadInt16LittleEndian(from[6..]),
                Z=BinaryPrimitives.ReadInt16LittleEndian(from[8..]), Yaw=from[10], Mount=(HomeMount)from[11] };
            if(f.Kind==HomeKind.Compost && (from[11]&BinCase)!=0)
            {
                f.PackedBin=true;
                f.Mount=(HomeMount)(from[11]&~BinCase);
            }
            return (HomeShape.Fitted(f.Kind) || legacy && (byte)f.Kind is 63 or 64) && f.Yaw<24 && f.Mount<=HomeMount.Ground && (f.Kind!=HomeKind.Pad || f.State<=PadWork.Corner);
        }

        internal static bool Fittings(HomeSite site,ReadOnlySpan<byte> bytes,bool legacy=false)
        {
            if(bytes.Length%FittingBytes!=0 || bytes.Length>HomeShape.Fittings*FittingBytes) return false;
            for(int i=0;i<bytes.Length;i+=FittingBytes)
            {
                if(!Read(bytes[i..],out var f,legacy) || f.Id==0 || !site.Fittings.TryAdd(f.Id,f)) return false;
                if(HomeShape.Store(f.Kind) is ItemStore store) site.Lockers[f.Id]=store;
            }
            return true;
        }

        // Room key and hundredths of a degree. Outdoors is never a room key.
        // It marks a bed record after the rooms in saves and crew snapshots.
        internal const int BedBytes=12;
        internal static int TemperatureBytes(HomeSite site) => site.Air.Rooms.Count*4+site.Beds.Count*BedBytes;
        internal static byte[] Temperatures(HomeSite site)
        {
            var bytes=new byte[TemperatureBytes(site)];
            WriteTemperatures(site,bytes);
            return bytes;
        }

        internal static void WriteTemperatures(HomeSite site,byte[] bytes)
        {
            int i=0;
            void Word(ushort value)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i),value);
                i+=2;
            }
            void Heat(double c) => Word(unchecked((ushort)(short)Math.Clamp(Math.Round(c*100),short.MinValue,short.MaxValue)));
            var rooms=site.Air.Rooms;
            for(int k=0;k<rooms.Count;k++)
            {
                var g=rooms[k];
                Word(g.Room.Id);
                Heat(g.Celsius);
            }
            foreach(var pair in site.Beds)
            {
                Word(HomeAir.Outdoors);
                Word(pair.Key);
                var bed=pair.Value;
                Heat(bed.SandC);
                Heat(bed.TrayC);
                Word((ushort)Math.Round(bed.SandWater*ushort.MaxValue));
                Word((ushort)Math.Round(bed.TrayWater*ushort.MaxValue));
            }
        }

        internal static void Temperatures(HomeSite site,ReadOnlySpan<byte> bytes)
        {
            static ushort Word(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt16LittleEndian(data);
            static double Heat(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadInt16LittleEndian(data)/100d;
            while(bytes.Length>=4)
            {
                ushort id=Word(bytes);
                if(id==HomeAir.Outdoors)
                {
                    if(bytes.Length<BedBytes) return;
                    if(site.Beds.TryGetValue(Word(bytes[2..]),out var bed))
                        bed.Restore(Heat(bytes[4..]),Heat(bytes[6..]),Word(bytes[8..])/(double)ushort.MaxValue,Word(bytes[10..])/(double)ushort.MaxValue);
                    bytes=bytes[BedBytes..];
                }
                else
                {
                    if(site.Air.Of(id) is HomeAir.Gas gas) gas.Celsius=Heat(bytes[2..]);
                    bytes=bytes[4..];
                }
            }
        }

        internal static byte[] Air(HomeSite site)
        {
            var bytes=new byte[site.Air.Rooms.Count*RoomBytes];
            int i=0;
            foreach(var g in site.Air.Rooms)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i),g.Room.Id);
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i+2),(int)Math.Round(g.Pressure*10000));
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i+6),(int)Math.Round(g.Oxygen*10000));
                i+=RoomBytes;
            }
            return bytes;
        }

        internal static void Air(HomeSite site,ReadOnlySpan<byte> bytes)
        {
            for(int i=0;i+RoomBytes<=bytes.Length;i+=RoomBytes)
                site.Air.Set(BinaryPrimitives.ReadUInt16LittleEndian(bytes[i..]),BinaryPrimitives.ReadInt32LittleEndian(bytes[(i+2)..])/10000d,
                    BinaryPrimitives.ReadInt32LittleEndian(bytes[(i+6)..])/10000d);
        }

        // The cable, how many batteries there are, then ten bytes for each store.
        internal const int StoreBytes=10;
        internal static byte[] Power(HomeSite site)
        {
            var power=site.Power;
            // A plug in somebody's hand lies at their feet after Continue. Its place is a last
            // store without a door, which a reader that does not know it passes over.
            // Guest ships return after the host. Until then the plug is at its last port.
            bool lies=site.Cable.Lies || site.Cable.Carrier>=0 || !string.IsNullOrEmpty(site.Cable.GuestPilot);
            var bytes=new byte[2+(power.Batteries.Count+power.Reserves.Count+(lies?1:0))*StoreBytes];
            bytes[0]=(byte)((site.Cable.Plugged && !lies?4:0)|(lies?8:0)|(int)site.Cable.Lever);
            // Flags use the low nibble. Older records always have zero high bits.
            bytes[0]|=(byte)((power.Batteries.Count>>8)<<4);
            bytes[1]=(byte)power.Batteries.Count;
            int i=2;
            void Add(List<HomePower.Store> list)
            {
                foreach(var s in list)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i),s.Id);
                    BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(i+2),BitConverter.DoubleToInt64Bits(s.Charge));
                    i+=StoreBytes;
                }
            }
            Add(power.Batteries);
            Add(power.Reserves);
            if(!lies) return bytes;
            for(int k=0;k<3;k++) BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i+2+2*k),(short)Math.Clamp(site.Cable.Spot[k]*100,short.MinValue,short.MaxValue));
            return bytes;
        }

        // Homes from before there was power start their clocks when they are
        // first seen, with empty batteries and full shelter doors.
        internal static void Power(HomeSite site,ReadOnlySpan<byte> bytes,double epoch,double weather)
        {
            if(bytes.Length==0) foreach(var door in site.Parts.Values) if(door.Kind==HomeKind.FieldDoor) site.Power.Set(door.Key,false,HomePower.Reserve);
            if(bytes.Length<2 || (bytes.Length-2)%StoreBytes!=0 || !(epoch is >=0 and <=1e10) || !(weather is >=0 and <=1e10)) return;
            site.Clock(epoch,weather);
            // Only a cable to the ship of this journey is kept. The game checks its reach.
            if((bytes[0]&4)!=0 && (bytes[0]&3)<=(int)HomeLever.ToShip && site.CableOutlet(out _))
                site.Cable=new HomeCable { Carrier=-1, Ship=site.Owner, Lever=(HomeLever)(bytes[0]&3), Count=1 };
            if((bytes[0]&8)!=0 && bytes.Length>=2+StoreBytes && site.CableOutlet(out _))
            {
                var place=bytes[^(StoreBytes-2)..];
                site.Cable=HomeCable.Reeled;
                site.Cable.Lies=true;
                if((bytes[0]&3)<=(int)HomeLever.ToShip) site.Cable.Lever=(HomeLever)(bytes[0]&3);
                for(int k=0;k<3;k++) site.Cable.Spot[k]=BinaryPrimitives.ReadInt16LittleEndian(place[(2*k)..])/100f;
                bytes=bytes[..^StoreBytes];
            }
            for(int i=0;2+(i+1)*StoreBytes<=bytes.Length;i++)
            {
                var store=bytes[(2+i*StoreBytes)..];
                ushort id=BinaryPrimitives.ReadUInt16LittleEndian(store);
                bool battery=i<(bytes[1]|(bytes[0]>>4)<<8);
                if(battery || site.Parts.TryGetValue(id,out var door) && door.Kind==HomeKind.FieldDoor)
                    site.Power.Set(id,battery,BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(store[2..])));
            }
        }
    }

    public sealed partial class PowerSupply
    {
        internal double Charge => energy;
        internal void Restore(JourneyRecord state)
        {
            energy=state.Charge;
            // Resume parked with the drive shut down. Keep thermal lockout.
            Reactor?.Follow(new CrewFrame { ReactorOn=state.ReactorOn, ReactorHeat=state.Heat,
                ReactorCooling=state.Cooling });
        }
    }

    public sealed partial class HullDamage
    {
        [Serializable]
        internal struct StrikeRecord
        {
            public Vector3 Point, Normal;
            public float Speed;
            public bool Direct, Patched, Slap;
            public bool OuterDoor; // Point is in the sliding cover's rest pose
            public Vector3 Slide; // along the skin, in ship axes
            public int Ground;    // what it struck, see HullWound.Ground
            public bool Torn;     // it opened the hull as HullGash says. Older holes only have the speed
            internal bool Rends => Torn || Speed>=30;
            internal bool Valid => Point.sqrMagnitude<10000 && Normal.sqrMagnitude is >.99f and <1.01f &&
                Speed>=.5f && float.IsFinite(Speed) && Slide.sqrMagnitude<100000 && Ground is >=0 and <=HullWound.Ground.Limit;
        }

        // Legacy save slots only. Keep their names and order for old journeys.
        [Serializable]
        internal struct FrameRecord
        {
            public Vector3 Point;
            public bool Eroded, Braced;
        }
        internal const int FrameLimit=4;

        // Reapply contacts rather than serializing modified vertex buffers.
        // A long scrape can produce many tiny overlapping dents.
        internal const int Limit=64;
        readonly List<StrikeRecord> strikes=new();
        void RecordStrike(in StrikeRecord hit)
        {
            if(strikes.Count==Limit)
            {
                int weakest=0;
                for(int i=1;i<Limit;i++) if(strikes[i].Speed<strikes[weakest].Speed) weakest=i;
                if(hit.Speed<=strikes[weakest].Speed) return;
                strikes.RemoveAt(weakest);
            }
            strikes.Add(hit);
        }

        // How deep the hull went into the ground: up in ship axes, the height of
        // the old surface along it, and what it was. All skin below that line is
        // scoured and soiled until a full service.
        [Serializable]
        internal struct ScourRecord : IEquatable<ScourRecord>
        {
            public Vector3 Up;
            public float Height;
            public int Ground;
            internal bool Any => Up!=Vector3.zero;
            internal Vector4 Line => new(Up.x,Up.y,Up.z,Height);
            public bool Equals(ScourRecord o) => Up==o.Up && Height==o.Height && Ground==o.Ground;
            internal bool Valid => (!Any || Up.sqrMagnitude is >.99f and <1.01f) && Height is >=-100 and <=100 &&
                Ground is >=0 and <=HullWound.Ground.Limit;
        }
        internal ScourRecord Scour { get; private set; }
        internal void Soil(ScourRecord scour)
        {
            Scour=scour;
            Revision++;
            skin.Weather(Erosion,Scour);
        }

        internal void Capture(JourneyRecord state)
        {
            state.Integrity=Integrity;
            state.FrameAnchor=default;
            state.FrameEroded=false;
            state.LostGear=0;
            state.Pressure=Pressure;
            state.Strikes=strikes.ToArray();
            state.Frames=Array.Empty<FrameRecord>();
            state.Erosion=Erosion;
            state.Scour=Scour;
            state.Ice=Ice.Packed;
            state.Drift=Drift.Known ? Drift : default;
            for(int i=0;i<broken.Length;i++) if(broken[i]) state.LostGear|=1<<i;
        }

        internal void Restore(JourneyRecord state)
        {
            Pressure=state.Pressure;
            ambient=WorldAtmosphere.Pressure(OceanWorld.World,game.Altitude,game.weather.Airflow.PressureSeverity);
            strikes.AddRange(state.Strikes);
            foreach(var hit in strikes) Strike(hit,true);
            Erosion=state.Erosion;
            Scour=state.Scour;
            Ice=new IceLoad(state.Ice);
            Drift=state.Drift;
            skin.Weather(Erosion,Scour);
            for(int i=0;i<broken.Length;i++)
            {
                if((state.LostGear & (1<<i))==0) continue;
                broken[i]=true;
                LegsIntact--;
                foreach(var part in gear.Parts(i)) part.gameObject.SetActive(false);
            }
            gear.Refresh();
            // Old zero-integrity hulls resume at their former field repair value.
            Integrity=state.Integrity==0 ? 10 : state.Integrity;
        }
    }
}
