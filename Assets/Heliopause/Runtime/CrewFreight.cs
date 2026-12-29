using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        public CourierManifest VisitingFreight => Visiting?Find(Me.Aboard)?.Mirror:null;
        public bool FreightLanded => Visiting && Find(Me.Aboard)?.FreightLanded==true;

        // A shipment's number and revision identify everything about it, so
        // comparing them finds a change without encoding the whole manifest.
        (string id,int revision)[] carried=Array.Empty<(string,int)>();
        int focused;
        bool freightLanded;

        // Only occupied slots travel. Unity's JSON serializer fills null array
        // entries with empty objects, which would look like extra cases.
        bool NewFreight()
        {
            var local=game.Manifest;
            if(Me.Freight.Length!=local.Count) Me.Freight=new Shipment[local.Count];
            int n=0;
            for(int slot=0;slot<local.Capacity;slot++)
                if(local[slot]!=null) Me.Freight[n++]=local[slot];
            Me.Focus=local.ActiveSlot;
            if(!Visiting) Me.FreightLanded=game.FreightLanded;
            bool changed=carried.Length!=n || focused!=Me.Focus || freightLanded!=Me.FreightLanded;
            if(carried.Length!=n) carried=new (string,int)[n];
            for(int i=0;i<n;i++)
            {
                var next=(Me.Freight[i].Id,Me.Freight[i].Revision);
                changed|=carried[i]!=next;
                carried[i]=next;
            }
            focused=Me.Focus;
            freightLanded=Me.FreightLanded;
            return changed;
        }

        static bool ReadFreight(CrewPilot pilot,Shipment[] jobs,int focus,bool landed)
        {
            if(jobs==null || jobs.Length>CourierManifest.Limit) return false;
            foreach(var job in jobs)
                if(job==null || !ValidId(job.Id) || job.Name==null || job.Name.Length>64 || job.Kind==FreightKind.Pillow && pilot.Hull!=ShipType.Swift) return false;
            pilot.Mirror??=new CourierManifest();
            if(!pilot.Mirror.Restore(jobs,0,focus)) return false;
            pilot.Focus=focus;
            pilot.Freight=jobs;
            pilot.FreightLanded=landed;
            return true;
        }

        static bool Guest(CrewPilot helper,CrewPilot captain) =>
            helper!=null && captain!=null && helper.Peer!=captain.Peer &&
            helper.Aboard==captain.Peer && helper.Frame.Deck==captain.Peer && captain.Aboard==captain.Peer &&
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
                urgent=true;
            }
        }

        static void Worked(CrewPilot helper,Shipment job)
        {
            helper.Assisting=helper.Aboard;
            helper.Worked??=new string[CourierManifest.Limit];
            helper.Worked[job.Slot]=job.Id;
        }

        public void FreightHandled(Shipment job,int peer)
        {
            if(!Active || Visiting || peer==LocalPeer) return;
            var helper=Find(peer);
            if(!Guest(helper,Me)) return;
            Worked(helper,job);
            urgent=true;
        }

        static bool CanHandle(Shipment job,int peer,FreightAction action) => action switch {
            FreightAction.Deliver when job.Kind==FreightKind.Pillow => job.Stage==FreightStage.Ground && job.LoadedOnce,
            FreightAction.PickUp => job.Stage==FreightStage.Pickup,
            FreightAction.Release or FreightAction.Lash or FreightAction.Unlash => job.Stage==FreightStage.Secured,
            FreightAction.Hook => job.Stage is FreightStage.Secured or FreightStage.Strapped,
            FreightAction.Unhook => job.Stage==FreightStage.Hoisted,
            FreightAction.Unstrap => job.Stage==FreightStage.Strapped,
            FreightAction.Sling => job.Stage==FreightStage.Carried && job.Carrier==peer,
            FreightAction.Unsling => job.Stage==FreightStage.Slung && !job.Leaving,
            FreightAction.SlingAll or FreightAction.UnslingAll => true,
            FreightAction.Lift => job.Stage==FreightStage.Ground,
            FreightAction.SetDown or FreightAction.Strap or FreightAction.Secure or FreightAction.Deliver or FreightAction.Return =>
                job.Stage==FreightStage.Carried && job.Carrier==peer,
            _ => false
        };

        bool Near(in CrewFrame frame,int slot,FreightAction action,int bed,Vector3 stand)
        {
            if(frame.Seated) return false;
            // Whoever has the control of the crane stands somewhere in the hold, and her hook is wherever she is.
            if(action is FreightAction.Hook or FreightAction.Unhook)
                return !frame.Outside && game.Cargo.Crane!=null && game.ObservedHull.Air.At(frame.Feet)==ShipAir.Room.Cargo;
            if(action is FreightAction.Strap or FreightAction.Unstrap)
            {
                // The captain and the guest both know the vehicle by its last pose.
                if(Get<CrewTrikes>()?.TryPose(Me.Aboard,bed/VehicleBed.Receivers,out var ride)!=true || ride.Riding || ride.Loose || ride.Hung ||
                    !ride.In(Find(Me.Aboard).Frame,out var at)) return false;
                var beds=VehicleSpec.Of(ride.Kind).Cargo;
                int receiver=bed%VehicleBed.Receivers;
                if(receiver<0 || receiver>=beds.Length) return false;
                var hands=frame.Feet+Vector3.up*(frame.Crouched?1.06f:1.62f);
                return (at.position+at.rotation*new Vector3(0,beds[receiver].Y,beds[receiver].Z)-hands).sqrMagnitude<
                    (VehicleBed.Reach+.3f)*(VehicleBed.Reach+.3f);
            }
            if(action==FreightAction.SetDown) return frame.Outside;
            // At the slings, or at the plate beside the door.
            if(action is FreightAction.Sling or FreightAction.Unsling or FreightAction.SlingAll or FreightAction.UnslingAll)
                return frame.Outside && game.ObservedHull.Slings is { } bay && (new Vector3(bay.tray.center.x,frame.Feet.y,bay.tray.center.z)-frame.Feet).sqrMagnitude<6*6;
            if(action==FreightAction.Lift)
                return frame.Outside && game.Freight?[slot] is Shipment left && left.Spot.Locate(Find(Me.Aboard).Frame,out var there) &&
                    (there.position-frame.Feet).sqrMagnitude<(LeftCases.Reach+.6f)*(LeftCases.Reach+.6f);
            if(action is FreightAction.Secure or FreightAction.Release or FreightAction.Lash or FreightAction.Unlash)
            {
                var eyes=frame.Feet+Vector3.up*(frame.Crouched?1.06f:1.62f);
                var at=action==FreightAction.Secure ? stand : game.Freight?[slot]?.Rest??Vector3.positiveInfinity;
                return !frame.Outside && (at-eyes).sqrMagnitude<(ShipCargo.Arm+.7f)*(ShipCargo.Arm+.7f);
            }
            return frame.Outside && game.Freight?[slot] is Shipment job &&
                game.Depot.CanReach(frame.Feet,slot,job.Id);
        }

        public bool RequestFreight(int slot,FreightAction action,int bed=0) => RequestFreight(slot,action,bed,Pose.identity);
        internal bool RequestFreight(int slot,FreightAction action,int bed,Pose stand)
        {
            var job=VisitingFreight?[slot];
            if(job==null || !CanHandle(job,LocalPeer,action)) return false;
            Record(Me,game.CaptureShip());
            if(action==FreightAction.Unstrap) bed=job.Bed;
            if(!Near(Me.Frame,slot,action,bed,stand.position)) return false;
            Ask(new CrewRequest { What=CrewAsk.Freight,Ship=Me.Aboard,Body=Me.Frame,Slot=slot,
                Cargo=Guid.ParseExact(job.Id,"N"),Revision=job.Revision,Handling=action,Bed=Math.Max(0,bed),Stand=stand });
            return true;
        }

        static bool Same(Shipment job,Guid id) => job!=null && Guid.TryParseExact(job.Id,"N",out var own) && own==id;

        // Asking twice for a case already in hand, or already stowed, is not
        // an error. Anything else that moved on since the asker looked is.
        CrewAnswer Handle(CrewPilot helper,in CrewRequest r)
        {
            var job=r.Slot<game.Manifest.Capacity?game.Manifest[r.Slot]:null;
            if(!Same(job,r.Cargo)) return CrewAnswer.Stale;
            if(job.Revision!=r.Revision || !CanHandle(job,helper.Peer,r.Handling))
                return r.Handling switch
                {
                    FreightAction.PickUp or FreightAction.Release or FreightAction.Unstrap or FreightAction.Lift => job.Carrier==helper.Peer,
                    FreightAction.Lash or FreightAction.Unlash => job.Stage==FreightStage.Secured && job.Lashed==(r.Handling==FreightAction.Lash),
                    FreightAction.Secure => job.Stage==FreightStage.Secured,
                    FreightAction.Unhook => job.Stage is FreightStage.Secured or FreightStage.Strapped,
                    FreightAction.Hook => job.Stage==FreightStage.Hoisted,
                    FreightAction.Strap => job.Stage==FreightStage.Strapped && job.Bed==r.Bed,
                    FreightAction.Return => job.Stage==FreightStage.Pickup,
                    FreightAction.SetDown => job.Stage==FreightStage.Ground,
                    FreightAction.Sling => job.Stage==FreightStage.Slung,
                    FreightAction.Unsling => job.Stage==FreightStage.Ground || job.Leaving,
                    _ => false
                } ? CrewAnswer.Done : CrewAnswer.Stale;
            var body=r.Body;
            body.Settle(Me.Frame);
            if(!Near(body,r.Slot,r.Handling,r.Handling==FreightAction.Unstrap?job.Bed:r.Bed,r.Stand.position)) return CrewAnswer.Reach;
            if(r.Handling is FreightAction.Lash or FreightAction.Unlash && !game.Cargo.Lashable(job)) return CrewAnswer.Unfit;
            if(r.Handling is FreightAction.Secure or FreightAction.Unhook) return game.Cargo.Put(job,helper.Peer,r.Stand) ? CrewAnswer.Done : CrewAnswer.Blocked;
            if(r.Handling is FreightAction.Sling or FreightAction.Unsling or FreightAction.SlingAll or FreightAction.UnslingAll)
                return game.Cargo.Slings?.Ask(job,helper.Peer,r.Handling,r.Bed)==true ? CrewAnswer.Done : CrewAnswer.Unfit;
            return game.Manifest.Act(game,r.Slot,r.Handling,helper.Peer,r.Bed,r.Handling==FreightAction.SetDown?game.Spot(body.Feet,body.Facing):default,r.Stand) ? CrewAnswer.Done : CrewAnswer.Unfit;
        }

        // The carrier's captain settles the contract once. An assistant earns
        // one fifth of the net proceeds regardless of the number of handoffs.
        public void FreightDelivered(Shipment job,int earned,int peer)
        {
            if(!Active || Visiting) return;
            FreightHandled(job,peer);
            urgent=true;
            int amount=Math.Max(0,earned-job.Cost)/5;
            if(amount==0) return;
            foreach(var helper in Pilots)
            {
                if(!Guest(helper,Me) || helper.Worked?[job.Slot]!=job.Id) continue;
                helper.Worked[job.Slot]=null;
                QueueShare(new CrewShare { Helper=helper.Peer,Captain=LocalPeer,Slot=job.Slot,
                    Cargo=job.Id,Amount=amount });
            }
        }

        [Serializable]
        internal struct CrewShare
        {
            public int Helper,Captain,Slot,Amount;
            public string Cargo;
            internal static void Walk(CrewWire w,ref CrewShare s)
            {
                w.Int(ref s.Helper,0,65535);
                w.Int(ref s.Captain,0,65535);
                w.Int(ref s.Slot,0,CourierManifest.Limit-1);
                w.Int(ref s.Amount,1,int.MaxValue);
                Guid.TryParseExact(s.Cargo,"N",out var id);
                w.Id(ref id);
                s.Cargo=id.ToString("N");
            }
        }

        // Guest captains keep claims until the host takes responsibility.
        // The host keeps payments until the helper saves the receipt.
        readonly List<CrewShare> unpaid=new();
        readonly List<CrewShare> workProof=new();
        readonly List<CrewShare> incomingShares=new();
        readonly HashSet<(int peer,CrewShare share)> confirmations=new();
        float retrySettlement;

        // Record the host's evidence while the request, deck and case are
        // together. All three may be gone by the time the captain reconnects.
        void RecordWork(CrewPilot helper,Shipment job)
        {
            int captain=helper.Aboard;
            workProof.RemoveAll(s=>s.Captain==captain && s.Helper==helper.Peer && s.Slot==job.Slot);
            workProof.Add(new CrewShare { Captain=captain,Helper=helper.Peer,Slot=job.Slot,
                Cargo=job.Id,Amount=Math.Max(0,job.Value-job.Cost)/5 });
            FreightChanged();
        }

        void QueueShare(CrewShare s)
        {
            unpaid.Add(s);
            confirmations.Add((IsHost?s.Helper:0,s));
        }

        void ReplayShares(int peer)
        {
            foreach(var s in unpaid)
                if((IsHost ? s.Helper==peer : s.Captain==LocalPeer) && !confirmations.Contains((peer,s))) Post(peer,s);
        }

        partial void BeforeShare(int peer,ref bool drop);

        void Post(int peer,CrewShare s)
        {
            bool drop=false;
            BeforeShare(peer,ref drop);
            if(drop) return;
            var w=wire.Write();
            w.Bits((byte)Kind.Share,8);
            CrewShare.Walk(w,ref s);
            if(w.Ok) Transmit(peer,w.Written);
        }

        bool RelayShare(CrewPilot sender,CrewShare s)
        {
            if(s.Helper==sender.Peer)
            {
                if(!unpaid.Remove(s)) return false;
                FreightChanged();
                return true;
            }
            if(s.Captain!=sender.Peer) return false;
            int index=workProof.FindIndex(p=>p.Captain==s.Captain && p.Helper==s.Helper &&
                p.Slot==s.Slot && p.Cargo==s.Cargo);
            if(index<0)
            {
                // Already consumed, or superseded. Never issue a second payment.
                if(!confirmations.Contains((sender.Peer,s))) Post(sender.Peer,s);
                return false;
            }
            if(s.Amount>workProof[index].Amount) return false;
            if(s.Helper==LocalPeer)
            {
                if(coming!=null || !CreditShare(s)) return false;
            }
            else QueueShare(s);
            workProof.RemoveAt(index);
            confirmations.Add((sender.Peer,s));
            return true;
        }

        // Only the host can send these. It checked the work before accepting
        // the claim. A new helper process has no copy of the delivered case.
        bool ReceiveShare(CrewShare s)
        {
            if(s.Captain==LocalPeer)
            {
                if(!unpaid.Remove(s)) return false;
                FreightChanged();
                return true;
            }
            if(s.Helper!=LocalPeer || s.Cargo==Guid.Empty.ToString("N")) return false;
            incomingShares.Add(s);
            return true;
        }

        bool CreditShare(CrewShare s)
        {
            if(!game.Manifest.PayCrew(s.Cargo,s.Amount)) return game.Manifest.HasReceipt(s.Cargo,out _);
            Status=$"Crew share   +{s.Amount:N0} cr";
            game.CrewNotice(Status);
            return true;
        }

        // Run after Return, even if the first roster and the payment arrived
        // in the same read. Commit credits and receipts before any echo.
        void SettleShares()
        {
            if(coming!=null || Returning || Time.unscaledTime<retrySettlement) return;
            for(int i=incomingShares.Count-1;i>=0;i--)
            {
                var s=incomingShares[i];
                if(!CreditShare(s)) continue;
                confirmations.Add((0,s));
                incomingShares.RemoveAt(i);
            }
            if(confirmations.Count==0) return;
            if(notes!=null && !Keep(true))
            {
                retrySettlement=Time.unscaledTime+1;
                return;
            }
            foreach(var (peer,share) in confirmations) Post(peer,share);
            confirmations.Clear();
        }
    }
}
