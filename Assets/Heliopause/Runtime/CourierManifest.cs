using System;
using UnityEngine;

namespace Heliopause
{
    public enum FreightKind { Dispatch, Trade, Contraband }
    public enum FreightStage { Pickup, Carried, Secured }
    public enum FreightAction { PickUp, Secure, Release, Deliver, Return }

    [Serializable]
    public sealed class Shipment
    {
        public string Id, Name;
        public int Slot, Origin, Destination, Fee, Cost, Carrier=-1, Revision;
        public FreightKind Kind;
        public FreightStage Stage;
        public float Condition=1;
        public double PickupEast, PickupNorth, DropEast, DropNorth;
        public bool Inspected, LoadedOnce;
        public int Value => Mathf.RoundToInt(Fee*Condition);
        public int Refund => Mathf.RoundToInt(Cost*Condition);
        internal Shipment Copy() => (Shipment)MemberwiseClone();
    }

    public sealed partial class CourierManifest
    {
        const string Wallet="Heliopause.Crew.Credits", Receipts="Heliopause.Courier.Receipts";
        public const float Reach=150;
        readonly Shipment[] slots=new Shipment[3];
        public int Capacity {get;private set;}=Sounder.Active?3:1;
        public int Credits {get;private set;}
        public int ActiveSlot {get;private set;}
        public int Count {get;private set;}
        public bool Loaded => Count>0;
        public bool Unsecured
        {
            get
            {
                foreach(var job in slots) if(job?.Stage==FreightStage.Carried) return true;
                return false;
            }
        }
        public int Destination => Focus?.Destination??-1;
        public Shipment Focus => this[ActiveSlot];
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

        public Shipment[] Snapshot()
        {
            var copy=new Shipment[3];
            foreach(var job in slots) if(job!=null) copy[job.Slot]=job.Copy();
            return copy;
        }

        static bool Coordinates(double east,double north) =>
            Math.Abs(east)<=OceanWorld.Radius*Math.PI*.5+.01 && Math.Abs(north)<=OceanWorld.Radius*Math.PI+.01;

        // Validate the whole replacement before changing a case or the pilot's balance.
        public bool Restore(Shipment[] jobs,int credits,int capacity,int focus=0)
        {
            if(capacity is not (1 or 3) || jobs==null || jobs.Length>3 ||
                credits<0 || (uint)focus>=capacity) return false;
            int count=0;
            for(int i=0;i<jobs.Length;i++)
            {
                var job=jobs[i];
                if(job==null) continue;
                if((uint)job.Slot>=capacity || !Guid.TryParseExact(job.Id,"N",out var id) || id==Guid.Empty ||
                    job.Revision<0 || job.Revision==int.MaxValue || job.Condition is not (>=0 and <=1) ||
                    (uint)job.Stage>(uint)FreightStage.Secured ||
                    (job.Stage==FreightStage.Carried?job.Carrier<0:job.Carrier!=-1) ||
                    !Coordinates(job.PickupEast,job.PickupNorth) || !Coordinates(job.DropEast,job.DropNorth))
                    return false;
                var offer=Offer(job.Origin,job.Destination,job.Kind);
                if(offer==null || offer.Name!=job.Name || offer.Cost!=job.Cost || offer.Fee!=job.Fee) return false;
                for(int j=0;j<i;j++)
                {
                    var other=jobs[j];
                    if(other!=null && (other.Slot==job.Slot || other.Id==job.Id ||
                        job.Carrier>=0 && other.Carrier==job.Carrier)) return false;
                }
                count++;
            }
            Array.Clear(slots,0,slots.Length);
            foreach(var job in jobs) if(job!=null) slots[job.Slot]=job.Copy();
            Capacity=capacity;
            Credits=credits;
            Count=count;
            ActiveSlot=focus;
            Refocus();
            message=null;
            return true;
        }

        public bool Select(int slot)
        {
            if(this[slot]==null) return false;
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
            int crossing=Mathf.RoundToInt((float)BinarySystem.Distance(origin,destination)/1_000_000)*10;
            return 500+crossing+(destination==1?450:destination==3?250:0);
        }

        static int Purchase(int origin) => 560+origin*130;

        public static Shipment Offer(int origin,int destination,FreightKind kind)
        {
            int fee=Quote(origin,destination);
            if(fee==0 || (uint)kind>(uint)FreightKind.Contraband) return null;
            var job=new Shipment { Origin=origin, Destination=destination, Kind=kind, Fee=fee };
            if(kind==FreightKind.Trade)
            {
                job.Name=origin switch { 0=>"Desalination cells", 1=>"Catalyst ingots", 2=>"Culture medium", _=>"Cryogenic salts" };
                job.Cost=Purchase(origin);
                job.Fee=job.Cost+fee*((destination-origin+4)%4==1?3:2)/2;
            }
            else if(kind==FreightKind.Contraband)
            {
                job.Name="Unlicensed isotopes";
                job.Fee=fee*3;
            }
            else job.Name=destination switch { 0=>"Tide survey", 1=>"Storm recorder", 2=>"Seed archive", _=>"Ice core" };
            return job;
        }

        static string Docked(Expedition game) =>
            game.Crew?.Visiting==true?"Captain only":!game.FreightLanded?"Land on dry ground":null;

        public string CanAccept(Expedition game,int destination,FreightKind kind)
        {
            if((uint)kind>(uint)FreightKind.Contraband || Quote(OceanWorld.World,destination)==0)
                return "Choose another world";
            if(Count>=Capacity) return "All racks assigned";
            if(kind==FreightKind.Trade && Credits<Purchase(OceanWorld.World)) return "Insufficient credits";
            return Docked(game);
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
            Persist(game);
            return Report("Collect at the pickup depot");
        }

        public string CanCancel(Expedition game,int slot)
        {
            var job=this[slot];
            if(job==null) return "No cargo assigned";
            if(job.Stage!=FreightStage.Pickup || !Near(game,job,true)) return "Return to pickup depot";
            return Docked(game);
        }

        public bool Cancel(Expedition game,int slot)
        {
            if(CanCancel(game,slot)!=null) return false;
            var job=slots[slot];
            int refund=job.Refund;
            if(Credits>int.MaxValue-refund) return false;
            Remove(slot);
            Credits+=refund;
            Persist(game);
            return Report(refund==0?"Dispatch cancelled":$"Returned  +{refund:N0} cr");
        }

        static bool Near(Expedition game,Shipment job,bool pickup) =>
            OceanWorld.World==(pickup?job.Origin:job.Destination) &&
            FreightRoute.Offset(game,pickup?job.PickupEast:job.DropEast,
                pickup?job.PickupNorth:job.DropNorth).sqrMagnitude<=Reach*Reach;

        public bool Act(Expedition game,int slot,FreightAction action,int peer)
        {
            var job=this[slot];
            if(job==null || peer<0 || game.Lost || game.Crew?.Visiting==true ||
                peer!=game.FreightPeer && game.Crew?.Active!=true ||
                action!=FreightAction.Secure && !game.FreightLanded) return false;
            bool carrying=job.Stage==FreightStage.Carried && job.Carrier==peer;
            switch(action)
            {
                case FreightAction.PickUp:
                    if(job.Stage!=FreightStage.Pickup || CarriedBy(peer)!=null || !Near(game,job,true)) return false;
                    job.Stage=FreightStage.Carried;
                    job.Carrier=peer;
                    break;
                case FreightAction.Secure:
                    if(!carrying) return false;
                    job.Stage=FreightStage.Secured;
                    job.LoadedOnce=true;
                    job.Carrier=-1;
                    break;
                case FreightAction.Release:
                    if(job.Stage!=FreightStage.Secured || CarriedBy(peer)!=null) return false;
                    job.LoadedOnce=true;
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
                    if(!carrying || !job.LoadedOnce || !Near(game,job,false) || Credits>int.MaxValue-job.Value) return false;
                    int gross=job.Value;
                    Remove(slot);
                    Credits+=gross;
                    Persist(game);
                    game.Crew?.FreightDelivered(job,gross,peer);
                    return Report($"Delivered  +{gross:N0} cr");
                default: return false;
            }
            message=null;
            if(action!=FreightAction.Secure || Focus?.Destination!=game.Route.TargetWorld)
                ActiveSlot=slot;
            job.Revision++;
            game.Crew?.FreightHandled(job,peer);
            Persist(game);
            return true;
        }

        public void Recall(int peer)
        {
            var job=CarriedBy(peer);
            if(job==null) return;
            message=null;
            job.Carrier=-1;
            job.Stage=job.LoadedOnce?FreightStage.Secured:FreightStage.Pickup;
            job.Revision++;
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
        public void Shock(float speed,float time)
        {
            if(!Loaded || !float.IsFinite(speed) || speed<=6) return;
            if(time-lastStrike>.6f || time<lastStrike) peak=0;
            lastStrike=time;
            float load=Mathf.Clamp01((speed*speed-36)/950);
            if(load<=peak) return;
            foreach(var job in slots)
            {
                if(job==null || job.Stage==FreightStage.Pickup || !job.LoadedOnce || job.Condition<=0) continue;
                float vulnerability=job.Kind==FreightKind.Dispatch?1:.58f;
                job.Condition=Mathf.Max(0,job.Condition-(load-peak)*vulnerability);
                job.Revision++;
            }
            peak=load;
        }
    }
}
