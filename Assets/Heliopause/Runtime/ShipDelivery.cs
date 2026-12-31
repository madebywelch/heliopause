using System;
using UnityEngine;

namespace Heliopause
{
    internal sealed partial class HomeField
    {
        float nextDelivery;

        // The slip carries the cab floor and steps. Keep them until everyone is off.
        void DeliverShips()
        {
            if(Time.unscaledTime<nextDelivery) return;
            nextDelivery=Time.unscaledTime+.5f;
            foreach(var site in Ledger.Sites)
            {
                if(site.Owner!=game.FreightPeer) continue;
                foreach(var (id,order) in site.Ships)
                {
                    if(order.Stage!=HomeShipOrder.Step.Complete || !order.Supplied) continue;
                    var f=site.Fittings[id];
                    if(!site.DrayDeck(f,out var deck,out var turn)) continue;
                    if(Trodden(site,deck,f.Yaw*HomeFitting.Turn,new Vector3(4,7,16))) continue;
                    var root=deck+turn*HomeWiring.Floor;
                    site.Plan(root,out double east,out double north);
                    var port=new Mooring {
                        World=site.Anchor.World, East=east, North=north, Deck=site.Anchor.Level+root.y,
                        Pose=Quaternion.Euler(0,site.Anchor.Heading,0)*turn
                    };
                    if(!Journey.Deliver(game,site,id,order,port))
                    {
                        // A failed solo save put the order back. Restart enumeration next time.
                        nextDelivery=Time.unscaledTime+5;
                        return;
                    }
                    Ledger.Delivered(site,id);
                    game.CrewNotice("Dray ready. Board at the port door and connect the ship cable for power.");
                    return;
                }
            }
        }

        // A crash after the host checkpoint can leave the paid order in the solo file.
        // Only a matching durable receipt spends it, even if Continue opens solo first.
        internal void RecoverDelivery(HomeSite site)
        {
            foreach(var (id,order) in site.Ships)
            {
                if(order.Stage!=HomeShipOrder.Step.Complete || string.IsNullOrEmpty(order.Receipt)) continue;
                if(Journey.Shelf(game.Crew.Shelf+"Host")?.Latest?.LastDelivery==order.Receipt)
                {
                    site.Ships.Remove(id);
                    return;
                }
                order.Receipt=null;
            }
        }
    }

    public static partial class Journey
    {
        internal static bool Deliver(Expedition game,HomeSite site,ushort id,HomeShipOrder order,Mooring port)
        {
            var crew=game.Crew;
            bool host=crew.Active && crew.IsHost;
            if(!host && (game!=owner || !Solo(game))) return false;
            var fleet=host?crew.HostFleet:parked;
            int count=fleet?.Length??0;
            if(count>=JourneyRecord.ParkedLimit)
            {
                order.DeliveryStatus=$"Dray complete. Parking full ({count}/{JourneyRecord.ParkedLimit}). Order kept.";
                return false;
            }
            if(!port.Valid)
            {
                order.DeliveryStatus="Dray complete. Invalid platform position. Order kept.";
                return false;
            }
            order.DeliveryStatus="Dray complete. Waiting for a save. Order kept.";
            var next=new ShipRecord[count+1];
            fleet?.CopyTo(next,0);
            next[count]=new ShipRecord {
                Ship=ShipType.Dray.Id, Port=port, Integrity=100, Pressure=(float)ShipAir.Standard,
                Air=new ShipAir().Capture(), Tanks=WaterState.Full,
                Strikes=Array.Empty<HullDamage.StrikeRecord>(), Cargo=Array.Empty<Shipment>()
            };
            if(host)
            {
                // Homes live in the solo flight. Prepare before replacing the host's
                // last receipt, so at most one delivery can need recovery.
                order.Receipt=Guid.NewGuid().ToString("N");
                if(!crew.OwnHomes && Matching is JourneyRecord data && !store.Write(WithHomes(game,data)))
                {
                    game.CrewNotice(store.Problem);
                    return false;
                }
                if(!crew.ParkDelivery(next,order.Receipt)) return false;
                site.Ships.Remove(id);
                KeepHomes(game,false);
            }
            else
            {
                // One solo checkpoint owns both halves of the exchange.
                site.Ships.Remove(id);
                parked=next;
                bool saved=false;
                try
                {
                    Save(game);
                    saved=store.Problem==null;
                }
                finally
                {
                    if(!saved)
                    {
                        parked=fleet;
                        site.Ships.Add(id,order);
                    }
                }
                if(!saved) return false;
            }
            crew.SetParked(next);
            return true;
        }
    }

    public sealed partial class CrewSession
    {
        internal ShipRecord[] HostFleet => own?.Parked;
        internal string HostPlacement => own?.Placement;

        internal bool ParkDelivery(ShipRecord[] fleet,string receipt)
        {
            if(!Keep(true)) return false;
            var next=own.Copy();
            next.Parked=fleet;
            if(receipt!=null) next.LastDelivery=receipt;
            if(!notes.Write(next))
            {
                game.CrewNotice(notes.Problem);
                return false;
            }
            own=next;
            return true;
        }
    }
}
