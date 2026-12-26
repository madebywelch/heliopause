using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        public CourierManifest VisitingFreight => Visiting?Find(Me.Aboard)?.Mirror:null;
        public bool FreightLanded => Visiting && Find(Me.Aboard)?.FreightLanded==true;

        // Only occupied slots travel. Unity's JSON serializer fills null array
        // entries with empty objects, which would look like extra cases.
        void PublishFreight()
        {
            var local=game.Manifest;
            if(Me.Freight.Length!=local.Count) Me.Freight=new Shipment[local.Count];
            int n=0;
            for(int slot=0;slot<local.Capacity;slot++)
                if(local[slot]!=null) Me.Freight[n++]=local[slot];
            Me.Focus=local.ActiveSlot;
            if(!Visiting) Me.FreightLanded=game.FreightLanded;
        }

        void Pose() => Send(0,new Packet {
            Kind=Kind.Pose,Aboard=Me.Aboard,Frame=Me.Frame,
            Freight=Me.Freight,Focus=Me.Focus,FreightLanded=Me.FreightLanded });

        static bool ReadFreight(CrewPilot pilot,Shipment[] jobs,int focus,bool landed)
        {
            int capacity=pilot.Sounder?3:1;
            if(jobs==null || jobs.Length>capacity) return false;
            foreach(var job in jobs)
                if(job==null || job.Id?.Length!=32 || job.Name==null || job.Name.Length>64) return false;
            pilot.Mirror??=new CourierManifest();
            if(!pilot.Mirror.Restore(jobs,0,capacity,focus)) return false;
            pilot.Focus=focus;
            pilot.Freight=jobs;
            pilot.FreightLanded=landed;
            return true;
        }

        static bool Guest(CrewPilot helper,CrewPilot captain) =>
            helper!=null && captain!=null && helper.Peer!=captain.Peer &&
            helper.Aboard==captain.Peer && captain.Aboard==captain.Peer &&
            helper.Leader==captain.Leader && !captain.Frame.Lost;

        void SyncFreight()
        {
            foreach(var p in Pilots)
                if(p.Aboard==p.Peer || p.Aboard!=p.Assisting) p.Worked=null;
            for(int i=0;i<game.Manifest.Capacity;i++)
            {
                var job=game.Manifest[i];
                if(job==null || job.Stage!=FreightStage.Carried) continue;
                if(job.Carrier==LocalPeer?!Visiting:Guest(Find(job.Carrier),Me)) continue;
                game.Manifest.Recall(job.Carrier);
                sendAt=0;
            }
        }

        static void Worked(CrewPilot helper,Shipment job)
        {
            helper.Assisting=helper.Aboard;
            helper.Worked??=new string[3];
            helper.Worked[job.Slot]=job.Id;
        }

        public void FreightHandled(Shipment job,int peer)
        {
            if(!Active || Visiting || peer==LocalPeer) return;
            var helper=Find(peer);
            if(!Guest(helper,Me)) return;
            Worked(helper,job);
            sendAt=0;
        }

        static bool CanHandle(Shipment job,int peer,FreightAction action) => action switch {
            FreightAction.PickUp => job.Stage==FreightStage.Pickup,
            FreightAction.Release => job.Stage==FreightStage.Secured,
            FreightAction.Secure or FreightAction.Deliver or FreightAction.Return =>
                job.Stage==FreightStage.Carried && job.Carrier==peer,
            _ => false
        };

        bool Near(in CrewFrame frame,int slot,FreightAction action)
        {
            if(frame.Seated) return false;
            if(action is FreightAction.Secure or FreightAction.Release)
            {
                var eyes=frame.Feet+Vector3.up*(frame.Crouched?1.06f:1.62f);
                return !frame.Outside && FreightRack.WithinReach(eyes,slot,game.Freight.Capacity==3);
            }
            return frame.Outside && game.Freight?[slot] is Shipment job &&
                game.Depot.CanReach(frame.Feet,slot,job.Id);
        }

        public bool RequestFreight(int slot,FreightAction action)
        {
            var job=VisitingFreight?[slot];
            if(job==null || !CanHandle(job,LocalPeer,action)) return false;
            // A sprint can end between two poses. Send the actor's current
            // feet first so the captain checks reach against the right suit.
            Record(Me,game.CaptureShip());
            if(!Near(Me.Frame,slot,action)) return false;
            var request=new Packet { Kind=Kind.Handle,Peer=LocalPeer,Aboard=Me.Aboard,
                Slot=slot,FreightId=job.Id,Revision=job.Revision,Handling=action };
            if(IsHost) return Handle(Me,request);
            Pose();
            Send(0,request);
            return true;
        }

        bool Handle(CrewPilot helper,Packet p)
        {
            if((uint)p.Slot>=3 || !ValidIdentity(p.FreightId) || p.Revision<0 ||
                (uint)p.Handling>(uint)FreightAction.Return) return false;
            var captain=Find(p.Aboard);
            if(!Guest(helper,captain) || !IsHost && captain!=Me) return true;
            var manifest=captain==Me?game.Manifest:captain.Mirror;
            if((uint)p.Slot>=manifest.Capacity) return true;
            var job=manifest[p.Slot];
            if(job==null || job.Id!=p.FreightId || job.Revision!=p.Revision ||
                !CanHandle(job,helper.Peer,p.Handling)) return true;
            if(captain!=Me)
            {
                // The host assigns the actor from the socket. Relay only the
                // validated fields and send the latest suit pose first.
                Worked(helper,job);
                Send(captain.Peer,CurrentRoster());
                Send(captain.Peer,new Packet { Kind=Kind.Handle,Peer=helper.Peer,Aboard=captain.Peer,
                    Slot=p.Slot,FreightId=job.Id,Revision=job.Revision,Handling=p.Handling });
                return true;
            }
            if(!Near(helper.Frame,p.Slot,p.Handling)) return true;
            if(game.Manifest.Act(game,p.Slot,p.Handling,helper.Peer)) sendAt=0;
            return true;
        }

        // The carrier's captain settles the contract once. An assistant earns
        // one fifth of the net proceeds regardless of the number of handoffs.
        public void FreightDelivered(Shipment job,int earned,int peer)
        {
            if(!Active || Visiting) return;
            FreightHandled(job,peer);
            sendAt=0;
            int amount=Math.Max(0,earned-job.Cost)/5;
            if(amount==0) return;
            foreach(var helper in Pilots)
            {
                if(!Guest(helper,Me) || helper.Worked?[job.Slot]!=job.Id) continue;
                helper.Worked[job.Slot]=null;
                Send(IsHost?helper.Peer:0,new Packet { Kind=Kind.Share,Peer=helper.Peer,
                    Aboard=LocalPeer,Slot=job.Slot,FreightId=job.Id,Amount=amount });
            }
        }

        static bool ValidShare(CrewPilot captain,Packet p)
        {
            if(captain?.Mirror==null || (uint)p.Slot>=captain.Mirror.Capacity ||
                p.Aboard!=captain.Peer || p.Amount<=0) return false;
            var job=captain.Mirror[p.Slot];
            return job!=null && job.Id==p.FreightId && p.Amount<=Math.Max(0,job.Value-job.Cost)/5;
        }

        bool RelayShare(CrewPilot captain,Packet p)
        {
            var helper=Find(p.Peer);
            if(!Guest(helper,captain) || !ValidShare(captain,p) || helper.Worked?[p.Slot]!=p.FreightId)
                return true;
            helper.Worked[p.Slot]=null;
            if(helper==Me) return ReceiveShare(p);
            Send(helper.Peer,new Packet { Kind=Kind.Share,Peer=helper.Peer,Aboard=captain.Peer,
                Slot=p.Slot,FreightId=p.FreightId,Amount=p.Amount });
            return true;
        }

        bool ReceiveShare(Packet p)
        {
            if(!Visiting || p.Peer!=LocalPeer || !ValidShare(Find(Me.Aboard),p)) return true;
            if(game.Manifest.PayCrew(p.FreightId,p.Amount))
            {
                Status=$"Crew share   +{p.Amount:N0} cr";
                game.CrewNotice(Status);
            }
            return true;
        }
    }
}
