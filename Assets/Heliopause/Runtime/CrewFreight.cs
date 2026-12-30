using System;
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
        bool freightLanded;

        // Only occupied slots travel. Unity's JSON serializer fills null array
        // entries with empty objects, which would look like extra cases.
        bool NewFreight()
        {
            var local=game.Manifest;
            int boxes=0;
            for(int slot=0;slot<local.Capacity;slot++)
                if(local[slot] is { Own:true }) boxes++;
            if(Me.Freight.Length!=boxes) Me.Freight=new Shipment[boxes];
            int n=0;
            for(int slot=0;slot<local.Capacity;slot++)
                if(local[slot] is { Own:true } box) Me.Freight[n++]=box;
            if(!Visiting) Me.FreightLanded=game.FreightLanded;
            bool changed=carried.Length!=n || freightLanded!=Me.FreightLanded;
            if(carried.Length!=n) carried=new (string,int)[n];
            for(int i=0;i<n;i++)
            {
                var next=(Me.Freight[i].Id,Me.Freight[i].Revision);
                changed|=carried[i]!=next;
                carried[i]=next;
            }
            freightLanded=Me.FreightLanded;
            return changed;
        }

        static bool Guest(CrewPilot helper,CrewPilot captain) =>
            helper!=null && captain!=null && helper.Peer!=captain.Peer &&
            helper.Aboard==captain.Peer && helper.Frame.Deck==captain.Peer && captain.Aboard==captain.Peer &&
            helper.Leader==captain.Leader && !captain.Frame.Lost;

        void SyncFreight()
        {
            for(int i=0;i<game.Manifest.Capacity;i++)
            {
                var job=game.Manifest[i];
                if(job==null || job.Stage!=FreightStage.Carried) continue;
                if(job.Carrier==LocalPeer?!Visiting:Guest(Find(job.Carrier),Me)) continue;
                game.Manifest.Recall(job.Carrier);
                core.urgent=true;
            }
        }

        bool CanHandle(Shipment job,int peer,FreightAction action) => action switch {
            FreightAction.Hook when game.ObservedHull==ShipType.Heron => job.Stage==FreightStage.Ground,
            FreightAction.SetDown when game.ObservedHull==ShipType.Heron && job.Stage==FreightStage.Hoisted => true,
            FreightAction.Release or FreightAction.Lash or FreightAction.Unlash => job.Stage==FreightStage.Secured,
            FreightAction.Hook => job.Stage is FreightStage.Secured or FreightStage.Strapped,
            FreightAction.Unhook => job.Stage==FreightStage.Hoisted,
            FreightAction.Unstrap => job.Stage==FreightStage.Strapped,
            FreightAction.Sling => job.Stage==FreightStage.Carried && job.Carrier==peer,
            FreightAction.Unsling => job.Stage==FreightStage.Slung && !job.Leaving,
            FreightAction.SlingAll or FreightAction.UnslingAll => true,
            FreightAction.Lift => job.Stage==FreightStage.Ground,
            FreightAction.SetDown or FreightAction.Strap or FreightAction.Secure =>
                job.Stage==FreightStage.Carried && job.Carrier==peer,
            _ => false
        };

        bool Near(in CrewFrame frame,int slot,FreightAction action,int bed,Vector3 stand)
        {
            if(frame.Seated) return false;
            if(game.Cargo.Controller is HeronCrane && (action==FreightAction.Hook ||
                action==FreightAction.SetDown && game.Freight?[slot]?.Stage==FreightStage.Hoisted))
                return !frame.Outside && game.ObservedHull.Air.At(frame.Feet)==ShipAir.Room.Cabin;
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
            return false;
        }

        public bool RequestFreight(int slot,FreightAction action,int bed=0) => RequestFreight(slot,action,bed,Pose.identity);
        internal bool RequestFreight(int slot,FreightAction action,int bed,Pose stand)
        {
            var job=VisitingFreight?[slot];
            if(job is not { Own:true } || !CanHandle(job,LocalPeer,action)) return false;
            Record(Me,game.CaptureShip());
            if(action==FreightAction.Unstrap) bed=job.Bed;
            if(!Near(Me.Frame,slot,action,bed,stand.position)) return false;
            if(action==FreightAction.Lash && !game.Pack.Store.Take(Inventory.Tool.Strap)) return false;
            Ask(new CrewRequest { What=CrewAsk.Freight,Ship=Me.Aboard,Body=Me.Frame,Slot=slot,
                Cargo=Guid.ParseExact(job.Id,"N"),Revision=job.Revision,Handling=action,Bed=Math.Max(0,bed),Stand=stand });
            return true;
        }

        internal bool RequestHoist(int serial,bool lift)
        {
            if(!Visiting) return false;
            Record(Me,game.CaptureShip());
            if(!Near(Me.Frame,0,FreightAction.Hook,0,default)) return false;
            // Send the last few centimetres before asking the captain to check reach.
            Get<CrewCrane>().Tick(0,true);
            Ask(new CrewRequest { What=CrewAsk.Freight,Ship=Me.Aboard,Body=Me.Frame,Target=serial,
                Handling=lift ? FreightAction.HookVehicle : FreightAction.UnhookVehicle });
            return true;
        }

        static bool Same(Shipment job,Guid id) => job!=null && Guid.TryParseExact(job.Id,"N",out var own) && own==id;

        // Asking twice for a case already in hand, or already stowed, is not
        // an error. Anything else that moved on since the asker looked is, and so
        // is a strap that somebody else tied or undid, because it is in their pack.
        CrewAnswer Handle(CrewPilot helper,in CrewRequest r)
        {
            if(r.Handling is FreightAction.HookVehicle or FreightAction.UnhookVehicle)
            {
                var controls=Get<CrewCrane>();
                if(game.Cargo.Crane==null || game.Craning || controls?.Driver(LocalPeer)!=helper.Peer || !controls.Seen(LocalPeer,out var pose)) return CrewAnswer.Busy;
                if(!Near(helper.Frame,0,FreightAction.Hook,0,default)) return CrewAnswer.Reach;
                // Follow smooths the picture and still trails the driver's hook.
                game.Cargo.Crane.Settle(pose);
                return game.Cargo.Hoist(r.Target,r.Handling==FreightAction.HookVehicle) ? CrewAnswer.Done : CrewAnswer.Blocked;
            }
            var job=r.Slot<game.Manifest.Capacity?game.Manifest[r.Slot]:null;
            if(job is not { Own:true } || !Same(job,r.Cargo)) return CrewAnswer.Stale;
            if(job.Revision!=r.Revision || !CanHandle(job,helper.Peer,r.Handling))
                return r.Handling switch
                {
                    FreightAction.Release or FreightAction.Unstrap or FreightAction.Lift => job.Carrier==helper.Peer,
                    FreightAction.Secure => job.Stage==FreightStage.Secured,
                    FreightAction.Unhook => job.Stage is FreightStage.Secured or FreightStage.Strapped,
                    FreightAction.Hook => job.Stage==FreightStage.Hoisted,
                    FreightAction.Strap => job.Stage==FreightStage.Strapped && job.Bed==r.Bed,
                    FreightAction.SetDown => job.Stage==FreightStage.Ground,
                    FreightAction.Sling => job.Stage==FreightStage.Slung,
                    FreightAction.Unsling => job.Stage==FreightStage.Ground || job.Leaving,
                    _ => false
                } ? CrewAnswer.Done : CrewAnswer.Stale;
            var body=r.Body;
            body.Settle(Me.Frame);
            if(!Near(body,r.Slot,r.Handling,r.Handling==FreightAction.Unstrap?job.Bed:r.Bed,r.Stand.position)) return CrewAnswer.Reach;
            if(r.Handling is FreightAction.Lash or FreightAction.Unlash && !game.Cargo.Lashable(job)) return CrewAnswer.Unfit;
            if(r.Handling==FreightAction.Unlash) game.Straps.Handed(job);
            if(r.Handling is FreightAction.Secure or FreightAction.Unhook) return game.Cargo.Put(job,helper.Peer,r.Stand) ? CrewAnswer.Done : CrewAnswer.Blocked;
            if(r.Handling is FreightAction.Sling or FreightAction.Unsling or FreightAction.SlingAll or FreightAction.UnslingAll)
                return game.Cargo.Slings?.Ask(job,helper.Peer,r.Handling,r.Bed)==true ? CrewAnswer.Done : CrewAnswer.Unfit;
            Perch spot=default;
            if(r.Handling==FreightAction.SetDown && job.Stage!=FreightStage.Hoisted)
            {
                // The guest chooses the chute. Only its owner resolves the actual ground position.
                if(r.Bed==0) spot=game.Spot(body.Feet,body.Facing);
                else if(r.Bed!=1 || game.Cutter.Tripod is not { InPack:true } rig || !rig.UnderChute(body.Feet,out spot))
                    return CrewAnswer.Unfit;
            }
            return game.Manifest.Act(game,r.Slot,r.Handling,helper.Peer,r.Bed,spot,r.Stand) ? CrewAnswer.Done : CrewAnswer.Unfit;
        }
    }
}
