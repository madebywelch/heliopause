using System;
using UnityEngine;

namespace Heliopause
{
    // A terminal dispatch has one sealed batch. It belongs to the depot,
    // never to a pilot's well or stockpile. Only the captain advances the
    // transfer and the crew sees the same whole-gram balance in the manifest.
    internal static class Pillow
    {
        internal const float Above=.17f, Reach=30;
        internal static readonly Vector3 Size=new(1.68f,2*Above,2.84f);
        internal static int Kind(int origin) => origin switch { 0=>Pool.Oil, OchreStorms.World=>Pool.Brine, _=>0 };

        // One cubic metre. The 1,200 kg sling rating includes the 5 kg wrap.
        internal static int Capacity(int kind) => Math.Min(1000*Pool.Density(kind),(int)(LoadSlings.Rated-5)*1000);
        // Both terminals dispatch 600 L so that even brine leaves room
        // on a new Swift for 180 kg of stock and the pilot's equipment.
        internal static int Batch(int kind) => Math.Min(600*Pool.Density(kind),Capacity(kind));

        internal static string Volume(Shipment job)
        {
            int kind=Kind(job.Origin);
            int grams=job.Stage==FreightStage.Pickup ? Batch(kind) : job.Grams;
            return $"{grams/(double)Pool.Density(kind):#,##0.#} L";
        }

        // Partial transfers stay at their issuing or receiving terminal.
        internal static bool Valid(Shipment job)
        {
            if(job.Kind!=FreightKind.Pillow) return job.Grams==0 && job.Stage<=FreightStage.Slung;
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

        internal static string Connection(Expedition game,Shipment job,bool filling,out Perch spot)
        {
            spot=default;
            if(game.ObservedHull!=ShipType.Swift || game.Cargo.Slings is not { } slings) return "Swift slings required";
            if(!game.FreightLanded) return "Land first";
            if(!CourierManifest.Near(game,job,filling) || game.Depot.Terminal(job.Slot) is not { } terminal)
                return "Bring Swift to the terminal";
            Pose at;
            if(filling)
            {
                if(job.Stage!=FreightStage.Pickup) return "Already dispatched";
                if(slings.Hung!=0 || slings.Moving) return "Empty the slings first";
                if(!slings.PillowSpot(out at)) return "Clear level ground beside the port slings";
                spot=Perch.Capture(game,at.position,at.rotation);
                if(!spot.Valid || spot.Sunk) return "Land on level ground";
            }
            else
            {
                if(!job.LoadedOnce || job.Stage!=FreightStage.Ground || !job.Spot.Locate(game,out at)) return "Lower the tank beside the terminal";
                spot=job.Spot;
            }
            var outlet=terminal.TransformPoint(game.Depot.Across(job.Slot),1.056f,-.44f);
            var intake=at.position+at.rotation*PillowShape.Port(Kind(job.Origin),job.Grams);
            return (outlet-intake).sqrMagnitude>Reach*Reach ? "Move the tank within 30 m of the terminal" : null;
        }
    }

    public sealed partial class CourierManifest
    {
        float transferClock;

        // Both ends are fixed to the ground. If the pilot takes off early
        // the transfer finishes there, never aboard or while the game is shut.
        internal void PumpFreight(Expedition game,float dt)
        {
            if(!(dt>0) || Count==0 || game.Crew?.Visiting==true) return;
            transferClock+=Math.Min(dt,1);
            int steps=(int)(transferClock/WellState.Step);
            if(steps==0) return;
            transferClock-=steps*WellState.Step;
            foreach(var job in slots)
            {
                if(job?.Stage is not (FreightStage.Filling or FreightStage.Draining)) continue;
                if(job.Spot.Sunk) { Lose(game,job.Slot); continue; }
                int total=Pillow.Batch(Pillow.Kind(job.Origin));
                int amount=steps*(int)(50000*WellState.Step);
                bool filling=job.Stage==FreightStage.Filling;
                if(!filling && Credits>int.MaxValue-job.Value) continue;
                job.Grams=Math.Clamp(job.Grams+(filling?amount:-amount),0,total);
                job.Revision++;
                if(job.Grams==total)
                {
                    job.Stage=FreightStage.Ground;
                    Persist(game);
                    Report($"{job.Contents} ready. Use the sling plate beside the hatch.");
                }
                else if(job.Grams==0)
                {
                    game.Map.Collected(job.Spot,job.Product);
                    Deliver(game,job,game.FreightPeer);
                    game.Tell(Message);
                }
            }
        }
    }
}
