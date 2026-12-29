using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        // A vehicle is a kind and a serial in its owner's fleet. That costs
        // nothing over the trike's old message, whoever owns however many.
        static void RoverPackets()
        {
            static bool Accept(byte[] packet,out CrewTrikes.Pose decoded)
            {
                using var bytes=new MemoryStream(packet);
                using var reader=new BinaryReader(bytes);
                return CrewTrikes.Pose.Read(reader,out decoded,VehicleHold.Hauler) && bytes.Position==bytes.Length;
            }
            const int before=49; // Build 0027, one trike a pilot
            var trike=new CrewTrikes.Pose { Position=new(20,-2,5), Rotation=Quaternion.identity };
            var rover=trike;
            (rover.Kind,rover.Serial)=(VehicleKind.Drover,(ushort)40000);
            Verify(trike.Write().Length==rover.Write().Length && rover.Write().Length<before,
                $"a rover's pose takes {rover.Write().Length} bytes, as the trike's does, against {before} before");
            Verify(Accept(rover.Write(),out var seen) && !seen.Changed(rover) && seen.Serial==40000 && seen.Kind==VehicleKind.Drover,
                "kind and serial arrive with the pose");
            rover.Riding=rover.Powered=true;
            (rover.Speed,rover.Throttle,rover.Steer,rover.Charge)=(6.25f,1,-33.5f,7.5f);
            Verify(Accept(rover.Write(),out seen) && !seen.Changed(rover),"a driven rover keeps its speed, throttle and steering");
            rover.Steer=VehicleSpec.Drover.Drive.Bar+1;
            Verify(!Accept(rover.Write(),out _),"reject a bar turned past the rover's own stop");
            rover.Steer=0;
            rover.Serial=0;
            Verify(!Accept(rover.Write(),out _),"serial zero belongs to the trike");
            rover.Serial=3;
            rover.Kind=(VehicleKind)2; // Only the low three bits carry the kind.
            Verify(!Accept(rover.Write(),out _),"reject an unknown kind");
            rover.Kind=VehicleKind.Drover;
            rover.Loose=true;
            Verify(!Accept(rover.Write(),out _),"a rover on its side is not under way");
            rover.Speed=rover.Throttle=0;
            rover.Rotation=Quaternion.Euler(0,0,110);
            Verify(Accept(rover.Write(),out seen) && seen.Loose && Quaternion.Angle(seen.Rotation,rover.Rotation)<.05f,"a rollover shows as it lies");
            var berth=VehicleHold.Hauler.Start(VehicleSpec.Drover);
            var parked=new CrewTrikes.Pose { Kind=VehicleKind.Drover, Serial=1, Position=berth.position, Rotation=berth.rotation, Docked=true, Servicing=true, Air=300, Charge=2 };
            Verify(Accept(parked.Write(),out seen) && seen.Servicing && !seen.Changed(parked),"it fills up from its own reel in the hold");
            (parked.Position,parked.Rotation)=(new(1.2f,0,-5.8f),Quaternion.Euler(0,180,0));
            Verify(Accept(parked.Write(),out seen) && seen.Servicing && !seen.Changed(parked),"the rover can also charge at the far end of the hold");
            parked.Position.y+=1;
            Verify(!Accept(parked.Write(),out _),"a rover above the deck cannot charge");

            var ledger=new CellLedger();
            ledger.Issue(1);
            ledger.Equip(1,1); ledger.Equip(1,2); ledger.Equip(1,2); ledger.Equip(2,1);
            Verify(ledger.All.Count==10 && CellLedger.Valid(ledger.Snapshot()) && ledger.Count(CellPlace.Bay,1)==2 && ledger.Count(CellPlace.Bay,1,vehicle:2)==2,
                "each vehicle brings two cells once, and no two share a name");
            double full=FuelCell.Capacity;
            ledger.Drain(1,2,2);
            Verify(Math.Abs(ledger.Stored(CellPlace.Bay,1,2)-(2*full-2))<1e-9 && ledger.Stored(CellPlace.Bay,1)==2*full && ledger.Stored(CellPlace.Bay,1,1)==2*full,
                "one vehicle's motors draw on its own cells alone");
            var lent=ledger.At(CellPlace.Bay,1,1);
            var own=ledger.At(CellPlace.Bay,1,4);
            Verify(ledger.Take(lent.Id,lent.Revision,1) && ledger.Fit(lent.Id,lent.Revision,1,CellPlace.Bay,1,4,own.Id,own.Revision) &&
                ledger.Held(1)==own && ledger.Count(CellPlace.Bay,1)==1,"a trike's cell fits a rover");
            ledger.Drain(1,1,1);
            Verify(Math.Abs(ledger.Fill(CellPlace.Bay,1,5,1)-1)<1e-9 && ledger.Stored(CellPlace.Bay,1,1)==2*full,"a service line fills the vehicle it is plugged into");
        }

        // Straps are part of the manifest that every pilot already has.
        static void StrapRecords()
        {
            static Shipment Case(int slot,int bed)
            {
                var job=Box(slot,FreightStage.Strapped);
                job.Bed=bed;
                job.Afield=true;
                job.Spot=new Perch { World=0,Pose=Quaternion.identity };
                return job;
            }
            var one=Case(0,2);
            var two=Case(1,3);
            var ledger=new CourierManifest();
            Verify(ledger.Restore(new[]{one,two},0) && ledger.StrappedTo(2)?.Id==one.Id && ledger.StrappedTo(3)?.Id==two.Id && ledger.StrappedTo(4)==null &&
                !ledger[0].Stowed && ledger.SecuredCount==0,"two cases on one bed, not yet aboard the ship");
            two.Bed=2;
            Verify(!ledger.Restore(new[]{one,two},0),"two cases never share a receiver");
            two.Bed=-1;
            Verify(!ledger.Restore(new[]{one,two},0),"nor stand on one that does not exist");
            two.Bed=3;
            two.Carrier=0;
            Verify(!ledger.Restore(new[]{one,two},0),"nor in somebody's hands as well");
            Verify(ShipType.Kestrel.Garage==null,"a Kestrel has no vehicle bed");
            one.Afield=false;
            Verify(ledger.Restore(new[]{one},0) && ledger[0].Stowed && !ledger.Unsecured && ledger.SecuredCount==1,"a strapped case that is aboard may fly");
        }

        Transform Remote(int peer,int serial) => GameObject.Find($"Crew drover frame {peer} {serial}")?.transform.Find("Drover");

        bool Owns(int peer) => Find(peer).Trike;

        // Whoever flies a Dray brings a Drover in its berth. The captain takes
        // theirs for a drive beside the ship while the other pilot watches.
        IEnumerator CheckRovers()
        {
            Verify(game.Drover!=null==crew.Me.Trike && game.Vehicles.Count==(crew.Me.Trike?2:0),"a Dray has a Drover, a Kestrel none");
            var bike=game.Drover;
            if(bike!=null) Verify(bike is { Serial:1, Docked:true, Fitted:2 } && bike.Air==TrikeTether.Capacity,"it starts in the hold, charged and with full bottles");
            var berth=VehicleHold.Hauler.Start(VehicleSpec.Drover);
            if(Owns(Other))
            {
                yield return Wait("the other pilot's Drover stands in their hold with its cells",()=>Remote(Other,1)?.GetComponent<BoxCollider>()?.enabled==true &&
                    game.Cells.Ledger.Count(CellPlace.Bay,Other,vehicle:1)==2);
                Verify(Vector3.Distance(Remote(Other,1).localPosition,berth.position)<.001f && Remote(Other,1).Find("Chassis/Drover inlet") &&
                    !Remote(Other,2),"in the same berth, and only one");
            }
            Verify(CellLedger.Valid(game.Cells.Ledger.Snapshot()) && (Remote(crew.LocalPeer,1)==null || !Remote(crew.LocalPeer,1).gameObject.activeInHierarchy),
                "every cell has one place and nobody sees their own twice");
            yield return Sync("rovers-ready");
            if(!Owns(host)) yield break;
            var tracks=crew.Get<CrewTrikes>();
            if(IsHost)
            {
                var feet=game.transform.position;
                bool placed=false;
                for(int i=0;i<40 && !placed;i++)
                {
                    float side=i%2==0?1:-1;
                    placed=bike.Park(new Vector3(side*(9+2.5f*(i/10)),0,-4+(i/2%5-2)*3),side>0?0:180);
                }
                Verify(placed && !bike.Docked,"captain's Drover stands beside the ship");
                Place(bike.Root.TransformPoint(1.75f,.1f,0));
                yield return null;
                game.eyes.transform.LookAt(bike.Root.TransformPoint(0,.7f,0));
                game.Mount(bike);
                Verify(bike.Riding && game.Seat==Expedition.Station.Riding,"captain takes the seat");
                yield return null;
                yield return Tap(Key.I);
                Verify(bike.Powered,"and starts it");
                yield return Sync("rover-seated");
                var from=bike.Root.position;
                KeyState(Key.W);
                yield return Wait("captain's Drover drives off on its own air",()=>(Vector3.Distance(bike.Root.position,from)>3 || bike.Guide.Contains("blocked")) &&
                    bike.Connected && bike.Air<TrikeTether.Capacity,12);
                KeyState(Key.Space);
                yield return Wait("and brakes",()=>bike.Speed==0,8);
                yield return Sync("rover-drove");
                yield return Sync("rover-watched");
                yield return Tap(Key.F);
                Verify(!bike.Riding && game.Seat==Expedition.Station.Walking,"captain steps off");
                Place(feet);
                bike.Return();
            }
            else
            {
                yield return Wait("visitor sees who is driving",()=>tracks.Ridden(host,out var pose) && pose.Serial==1 && tracks.Riding(host));
                var there=Remote(host,1);
                var before=there.localPosition;
                yield return Sync("rover-seated");
                yield return Sync("rover-drove");
                yield return Wait("the Drover stops here where it did there",()=>tracks.TryPose(host,1,out var pose) && pose.Speed==0 &&
                    Vector3.Distance(there.localPosition,pose.Position)<.05f);
                Verify(there.Find("Chassis/Drover rider") && there.Find("Chassis/Air swivel/Air hose").GetComponent<MeshRenderer>().enabled,
                    "with its driver in the seat and the hose on their belt");
                Verify(Vector3.Distance(there.localPosition,before)>1,$"{Vector3.Distance(there.localPosition,before):F1} m from where it stood");
                yield return Sync("rover-watched");
            }
            yield return Wait("it is back in the hold for both",()=>IsHost?bike.Docked:tracks.TryPose(host,1,out var pose) && pose.Docked);
            yield return Sync("rovers-parked");
        }

        // The helper straps the case in hand to the captain's Drover and lifts it
        // off again. Only the captain's manifest decides, both decks show it.
        IEnumerator StrapFreight(Shipment order)
        {
            if(!Freighter) yield break;
            var bed=Helper?null:game.Drover;
            int on=2+1; // Its second receiver is the one nearest to the walker.
            if(Helper)
            {
                float height=Remote(Owner,1).InverseTransformPoint(Remote(Owner,1).Find("Chassis/Case receiver 2").position).y;
                Verify(height is >.8f and <1.05f,$"the captain's Drover stands quietly on the deck, bed at {height:F2} m");
                Place(new Vector3(.6f,.09f,3.6f));
                yield return null;
                Verify(!crew.RequestFreight(0,FreightAction.Strap,on),"nobody straps a case down from the far end of the hold");
                var rover=Remote(Owner,1);
                var receiver=rover.Find("Chassis/Case receiver 2").position;
                var beside=receiver+rover.rotation*Vector3.back*.67f;
                beside.y=.09f;
                Place(beside);
                yield return AimControl(receiver);
                yield return Wait("the bed takes the case in hand",()=>game.Prompt.Contains("Strap down"));
                yield return Tap(Key.E);
            }
            yield return Wait("captain and helper see it strapped down",()=>game.Freight[0]?.Stage==FreightStage.Strapped && game.Freight[0].Bed==on);
            var root=Helper?Remote(Owner,1):bed.Root;
            yield return Wait("on the bed under its straps",()=>root.Find("Chassis/Case receiver 2").childCount>0 &&
                root.Find("Chassis/Case receiver 2").GetChild(0).gameObject.activeInHierarchy && root.Find("Chassis/Straps 2").gameObject.activeSelf);
            Verify(game.Mass.CargoKg==order.Kilograms && !game.Manifest.Unsecured && game.Freight[0].Stowed,"it counts once in the ship's mass and may fly");
            if(!Helper) Verify(bed.FreightKg==order.Kilograms && !game.Manifest.Act(game,1,FreightAction.Strap,Owner,on),"the springs carry it and the receiver is taken");
            yield return Sync("strapped");
            if(Helper)
            {
                yield return AimControl(root.Find("Chassis/Case receiver 2").position);
                yield return Wait("the case can be taken off again",()=>game.Prompt.Contains("Unstrap"));
                yield return Tap(Key.E);
            }
            yield return Wait("it is back in the helper's hands",()=>game.Freight[0]?.Carrier==Handler);
            // The bed gives up its case for good, nothing hidden stays behind.
            yield return Wait("and off the bed",()=>root.Find("Chassis/Case receiver 2").childCount==0);
            yield return Sync("unstrapped");
        }
    }
}
