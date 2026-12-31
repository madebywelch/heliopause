using UnityEngine;

namespace Heliopause
{
    // The receivers of one vehicle and the cases locked to them. The captain's
    // manifest alone says what is strapped where, so a crewmate's copy of the
    // vehicle shows the same cases without a message of its own.
    internal sealed class VehicleBed : System.IDisposable
    {
        internal const int Receivers=2; // Numbered through a ship's vehicles, as their fuel cell bays are.
        internal const float Reach=Expedition.HandReach;
        readonly Expedition game;
        readonly VehicleModel frame;
        readonly int serial;
        readonly Transform[] cases;
        KeeperBed twin; // The one case over both receivers.
        readonly (string id,float condition,int grams)[] shown;
        Vector4 load;
        bool open;
        internal int Ship { get; private set; }
        internal System.ReadOnlySpan<Transform> Cases => cases;
        internal Vector4 Load => load;
        internal float Kilograms => load.x+load.y+load.z+load.w;

        internal VehicleBed(Expedition game,VehicleModel frame,int serial)
        {
            (this.game,this.frame,this.serial)=(game,frame,serial);
            cases=new Transform[frame.Mounts.Length];
            shown=new (string,float,int)[cases.Length];
            game.Beds.Add(this);
        }

        internal int Number(int receiver) => serial*Receivers+receiver;
        // For the crane: the receivers of a vehicle that stands still, in the world.
        internal int Count => open && frame.Spec.Straps && frame.Root.gameObject.activeInHierarchy ? cases.Length : 0;
        internal Transform Mount(int receiver) => frame.Mounts[receiver];
        internal bool Free(int receiver) => !(load[receiver]>0);

        // Open for hands while it stands still with nobody in the seat. Lent is
        // the case a rider of the trike takes along and has in hand again after.
        internal void Tick(int ship,CourierManifest manifest,bool open,Shipment lent=null)
        {
            (Ship,this.open)=(ship,open);
            for(int i=0;i<cases.Length;i++)
            {
                var job=frame.Spec.Straps ? manifest?.StrappedTo(Number(i)) : i==0 ? lent : null;
                var now=(job?.Id,job?.Condition??0,job?.Grams??0);
                if(now==shown[i]) continue;
                if(job!=null && shown[i].id!=job.Id) Empty(i);
                shown[i]=now;
                if(job==null) Stow(i,0);
                else Stow(i,job.Kilograms,job.Condition,job.Kind,job.Mostly);
            }
            if(twin) twin.Show(game,shown[0].id!=null && game.FounderCases.TryGetValue(shown[0].id,out var cargo)?cargo:null);
        }

        // The straps stay with the bed. Anything stuck to the load leaves with that case.
        void Empty(int receiver)
        {
            var item=cases[receiver];
            if(!item) return;
            if(game.Foam!=null) foreach(var clump in game.Foam.All) clump.Lift(item);
            item.gameObject.SetActive(false);
            Object.Destroy(item.gameObject);
            cases[receiver]=null;
            if(receiver==0) twin=null;
        }

        // Lock a case to one receiver, or lift it off with zero.
        internal void Stow(int receiver,float kilograms,float condition=1,FreightKind kind=FreightKind.Dispatch,Matter ore=Matter.Air)
        {
            // One centred case bears equally on both springs and both clamps.
            bool bridge=kind==FreightKind.BedCase;
            load[receiver]=bridge?kilograms*.5f:kilograms;
            frame.Secure(receiver,kilograms>0,bridge);
            ref var item=ref cases[receiver];
            if(!(kilograms>0) || bridge && receiver!=0)
            {
                Empty(receiver);
                return;
            }
            if(bridge)
            {
                if(twin) return;
                Empty(receiver);
                twin=FreightCase.BuildBed(frame.Mounts[receiver]);
                item=twin.transform;
                item.localPosition=Mount(0).InverseTransformPoint(Mount(1).position)*.5f;
                return;
            }
            if(receiver==0 && twin) Empty(receiver);
            if(!item) item=FreightCase.Build(frame.Mounts[receiver]);
            FreightCase.Condition(item,condition,kind,ore);
            item.gameObject.SetActive(true);
        }

        // The case on the sight line, before anything solid but its own vehicle.
        // Cases stand above the solid shape of the frame.
        internal bool Over(Ray ray,float far,out int receiver)
        {
            receiver=-1;
            for(int i=0;i<cases.Length;i++)
            {
                if(!cases[i]) continue;
                var mount=frame.Mounts[i];
                var local=new Ray(mount.InverseTransformPoint(ray.origin),mount.InverseTransformDirection(ray.direction));
                if(!new Bounds(cases[i].localPosition,i==0 && twin?FreightCase.BedSize:FreightCase.Size).IntersectRay(local,out float d) || d>=far) continue;
                far=d;
                receiver=i;
            }
            return receiver>=0;
        }

        // With a case in hand the nearest free receiver answers, or none when
        // the bed is full. Empty hands take the case they look at.
        internal bool Aim(Ray ray,bool carrying,out int receiver,float reach=Reach)
        {
            receiver=-1;
            if(!open || !frame.Spec.Straps || !frame.Root.gameObject.activeInHierarchy) return false;
            bool solid=Physics.Raycast(ray,out var hit,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            bool own=solid && hit.transform==frame.Root;
            bool over=Over(ray,solid && !own?hit.distance:reach,out receiver);
            if(!carrying) return over;
            if(!own && !over) return false;
            receiver=-1;
            float near=reach;
            bool free=false;
            for(int i=0;i<cases.Length;i++)
            {
                if(load[i]>0) continue;
                free=true;
                float d=Vector3.Distance(ray.origin,frame.Mounts[i].position);
                if(d>=near) continue;
                near=d;
                receiver=i;
            }
            return !free || receiver>=0;
        }

        public void Dispose() => game.Beds.Remove(this);
    }

    public sealed partial class Expedition
    {
        internal readonly System.Collections.Generic.List<VehicleBed> Beds=new();
        int freightBed;

        // Beds of the ship whose cargo is at hand, ours or our captain's.
        bool AimBed(Ray ray)
        {
            if(Freight==null || Cells.Held!=null) return false;
            bool guest=Crew?.Visiting==true;
            int ship=guest?Crew.Me.Aboard:FreightPeer;
            var held=Freight.CarriedBy(FreightPeer);
            foreach(var bed in Beds)
            {
                if(bed.Ship!=ship || !bed.Aim(ray,held!=null,out int receiver,FreightReach)) continue;
                var drive=guest?null:Owned(bed.Number(0)/VehicleBed.Receivers);
                string seat=drive==null?"":"     "+(held!=null?drive.Offer:drive.MountPrompt);
                if(receiver<0)
                {
                    Prompt="Both receivers full     Set this case down on the deck";
                    return true;
                }
                freightBed=bed.Number(receiver);
                var job=held??Freight.StrappedTo(freightBed);
                if(job==null) return false;
                if(job.Bridge)
                {
                    if(guest || !TendingBeds || !FounderCases.TryGetValue(job.Id,out var cargo)) return false;
                    reeled=drive;
                    focus=Use.Vehicle;
                    Prompt="Sealed Cellarers     "+cargo.Meter+"     "+drive?.ServicePrompt;
                    return true;
                }
                freightSlot=FreightLanded?job.Slot:-1;
                freightAction=held!=null?FreightAction.Strap:FreightAction.Unstrap;
                focus=Use.Freight;
                Prompt=held!=null?"E   Strap down "+Called(held)+seat:
                    FreightLanded?"E   Unstrap "+Tag(job)+seat:
                    $"Land before unstrapping {Called(job)}"+seat;
                return true;
            }
            return false;
        }

        // Hands may work on a bed only while the vehicle stands still and empty.
        internal bool Receives(int number) => number>=0 && Owned(number/VehicleBed.Receivers) is { Available:true, Riding:false, Loose:false, Hung:false } vehicle &&
            vehicle.Spec.Straps && number%VehicleBed.Receivers<vehicle.Spec.Cargo.Length;
    }
}
