using System;

namespace Heliopause
{
    // Read and verify old receipts before Continue settles them. These terms
    // also reconstruct fees for journeys saved before the worlds moved apart.
    internal static class LegacyFreight
    {
        const int ProductCount=(int)FreightKind.Pillow+1;
        internal static bool Coordinates(int world,double east,double north) => (uint)world<OceanWorld.WorldCount &&
            Math.Abs(east)<=OceanWorld.RadiusOf(world)*Math.PI*.5+.01 && Math.Abs(north)<=OceanWorld.RadiusOf(world)*Math.PI+.01;

        internal static bool Agreed(Shipment job)
        {
            if(!Coordinates(job.Origin,job.PickupEast,job.PickupNorth) || !Coordinates(job.Destination,job.DropEast,job.DropNorth)) return false;
            if(job.Kind==FreightKind.Pillow && !ValidTank(job)) return false;
            var offer=Terms(job.Origin,job.Destination,job.Kind,job.Legacy);
            return offer.Fee!=0 && offer.Name==job.Product && offer.Cost==job.Cost && offer.Fee==job.Fee;
        }

        static int Quote(int origin,int destination)
        {
            if((uint)origin>=OceanWorld.WorldCount || (uint)destination>=OceanWorld.WorldCount ||
                origin==destination) return 0;
            // Past a short hop the warp field does the work, not the ship.
            double range=BinarySystem.Distance(origin,destination)/1_000_000;
            int crossing=(int)Math.Round(Math.Min(range,31)+.1*Math.Max(0,range-31))*10;
            return 500+crossing+(destination==1?450:destination==3?250:!OceanWorld.HasAir(destination)?170:0);
        }

        // Match the regional names printed on old receipts.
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
                case FreightKind.Pillow when Kind(origin)!=0:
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

        internal const float Above=.17f, Reach=30;
        static int Kind(int origin) => origin switch { 0=>Pool.Oil, OchreStorms.World=>Pool.Brine, _=>0 };

        // One cubic metre. The 1,200 kg sling rating includes the 5 kg wrap.
        static int Capacity(int kind) => Math.Min(1000*Pool.Density(kind),(int)(LoadSlings.Rated-5)*1000);
        // Both terminals dispatch 600 L so that even brine leaves room
        // on a new Swift for 180 kg of stock and the pilot's equipment.
        static int Batch(int kind) => Math.Min(600*Pool.Density(kind),Capacity(kind));

        // Partial transfers stay at their issuing or receiving terminal.
        static bool ValidTank(Shipment job)
        {
            int kind=Kind(job.Origin);
            if(kind==0 || job.Bed!=0 || job.Lumps is { Length:>0 } || job.Afield || job.Carrier!=-1) return false;
            int total=Batch(kind);
            return job.Stage switch
            {
                FreightStage.Pickup=>job.Grams==0 && !job.LoadedOnce,
                FreightStage.Filling=>!job.LoadedOnce && job.Grams>=0 && job.Grams<total && Connected(job,true),
                FreightStage.Ground=>job.Grams==total,
                FreightStage.Slung=>job.Grams==total && job.LoadedOnce,
                FreightStage.Draining=>job.LoadedOnce && job.Grams>0 && job.Grams<=total && Connected(job,false),
                _=>false
            };
        }

        static bool Connected(Shipment job,bool filling)
        {
            if(!job.Spot.Valid || job.Spot.World!=(filling?job.Origin:job.Destination)) return false;
            double dx=job.Spot.East-(filling?job.PickupEast:job.DropEast);
            double dz=Math.IEEERemainder(job.Spot.North-(filling?job.PickupNorth:job.DropNorth),2*Math.PI*OceanWorld.RadiusOf(job.Spot.World));
            return dx*dx+dz*dz<=(Reach+2)*(Reach+2);
        }
    }
}
