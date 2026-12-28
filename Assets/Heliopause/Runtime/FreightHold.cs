using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // What the crane and a pair of hands find in the hauler's hold besides the
    // stands: cases on the hook and on the floor, and the places that take one.
    // Positions are on the deck of the ship.
    public sealed partial class FreightRack
    {
        const float StandTurn=90, Feet=.18f; // The feet of a case are this far below its middle.
        struct Seen { internal FreightStage Stage; internal Vector3 At, Slip; internal float Turn; }
        readonly Dictionary<string,Seen> drawn=new();
        readonly BoxCollider[] solid=new BoxCollider[3];
        readonly Transform[] loose=new Transform[3];
        readonly (string id,float condition)[] dressed=new (string,float)[3];
        readonly float[] fall=new float[3];
        readonly Collider[] touched=new Collider[32];
        readonly RaycastHit[] under=new RaycastHit[16];

        Vector3 Stand(int i) => ship.Bay(i)+Vector3.up*DrayCrane.Rise;

        // Places a case where it is. Between two places it takes a moment, on the
        // machine that decides and on every other one.
        void Lay(Expedition game,Cradle item,int i,Shipment job,int peer,float dt)
        {
            bool free=job?.Stage is FreightStage.Deck or FreightStage.Hoisted, locked=job?.Stage==FreightStage.Secured;
            if(loose[i] && loose[i].gameObject.activeSelf!=free) loose[i].gameObject.SetActive(free);
            if(job==null) return;
            Pose at;
            if(locked) at=new Pose(Stand(i),Quaternion.Euler(0,StandTurn,0));
            else if(job.Stage==FreightStage.Hoisted) at=crane.Case();
            else if(job.Stage==FreightStage.Deck) at=new Pose(job.Rest,job.Turn);
            else if(job.Stage!=FreightStage.Strapped || !Mounted(game,peer,job.Bed,out at)) { drawn.Remove(job.Id); return; }
            if(drawn.TryGetValue(job.Id,out var was))
            {
                bool falls=was.Stage==job.Stage && owner && game.Crew?.Visiting!=true;
                if(was.Stage!=job.Stage || job.Stage==FreightStage.Deck && !falls && (was.At-at.position).sqrMagnitude>.0004f)
                {
                    was.Slip+=was.At-at.position;
                    if(was.Slip.sqrMagnitude>1) was.Slip=default;
                }
                was.Slip=was.Slip.sqrMagnitude<1e-6f ? default : was.Slip*Exp(-9*dt);
            }
            drawn[job.Id]=new Seen { Stage=job.Stage,At=at.position,Slip=was.Slip,Turn=at.rotation.eulerAngles.y };
            if(locked)
            {
                item.Case.position=was.Slip==default ? item.Root.position : rig.Root.TransformPoint(at.position+was.Slip);
                return;
            }
            if(!free) return;
            var view=loose[i];
            if(!view)
            {
                view=loose[i]=FreightCase.Build(frame);
                view.name="Loose case "+(i+1);
                dressed[i]=default;
                if(owner)
                {
                    // Boots and wheels pass it. The crane and other cases do not.
                    solid[i]=view.gameObject.AddComponent<BoxCollider>();
                    solid[i].size=FreightCase.Size;
                    solid[i].isTrigger=true;
                }
            }
            if(dressed[i]!=(job.Id,job.Condition)) FreightCase.Condition(view,job.Condition,job.Kind);
            dressed[i]=(job.Id,job.Condition);
            if(solid[i]) solid[i].enabled=job.Stage==FreightStage.Deck;
            view.SetPositionAndRotation(rig.Root.TransformPoint(at.position+was.Slip),rig.Root.rotation*at.rotation);
        }

        Pose Deck(Transform t) => new(rig.Root.InverseTransformPoint(t.position),Quaternion.Inverse(rig.Root.rotation)*t.rotation);

        bool Mounted(Expedition game,int peer,int number,out Pose at)
        {
            at=default;
            foreach(var bed in game.Beds)
                for(int k=0;bed.Ship==peer && k<bed.Count;k++)
                    if(bed.Number(k)==number) { at=Deck(bed.Mount(k)); return true; }
            return false;
        }

        Expedition game;

        // --- What the crane calls. ShipCargo has the same names. ---

        // Onto the hook, from a stand, from the floor or from the bed of a vehicle.
        internal bool Take(Shipment job) => Ask(job,FreightAction.Hook,new Pose(crane.Case().position,Quaternion.identity));

        // Off the hook, at this place. A guest asks the captain.
        internal bool SetDown(Shipment job,Pose at) => Ask(job,FreightAction.Unhook,at);

        bool Ask(Shipment job,FreightAction action,Pose at) => job!=null && (game.Crew?.Visiting==true ?
            game.Crew.RequestFreight(job.Slot,action,0,at) : game.Manifest.Handle(game,job.Slot,action,game.FreightPeer,at));

        // The case whose grip is within reach of the hook.
        internal Shipment Below(Vector3 hook) =>
            Nearest(game,hook+Vector3.down*DrayCrane.Hang,false,true,out _,out int slot) ? game.Freight[slot] : null;

        // Everything that takes the case on the hook, within reach of this place.
        internal bool SeatAt(Expedition game,Vector3 at,out CraneSeat seat) => Nearest(game,at,true,true,out seat,out _);

        // The middle of the place, or of the case, that the crane hangs over.
        internal bool Centre(bool loaded,out Vector3 middle,out float turn)
        {
            middle=default;
            turn=0;
            if(crane==null || !Nearest(game,loaded ? crane.Case().position : crane.Hook,loaded,false,out var seat,out _)) return false;
            (middle,turn)=(seat.At,seat.Turn);
            return true;
        }

        bool Nearest(Expedition game,Vector3 at,bool loaded,bool touching,out CraneSeat seat,out int slot)
        {
            CraneSeat best=default;
            int found=-1;
            float near=Expedition.CraneReach*Expedition.CraneReach;
            seat=default;
            slot=-1;
            var ledger=game.Freight;
            if(ledger==null || rig==null) return false;
            void Offer(int number,int stand,int bed,in Pose p)
            {
                float up=at.y-p.position.y, off=new Vector2(at.x-p.position.x,at.z-p.position.z).sqrMagnitude;
                if(off>=near || up<-.16f || touching && up>(bed>=0 ? .38f : loaded ? .25f : .16f)) return;
                near=off;
                found=number;
                best=new CraneSeat { Stand=stand,Bed=bed,At=p.position,Turn=p.rotation.eulerAngles.y };
            }
            for(int i=0;i<ledger.Capacity;i++)
            {
                var job=ledger[i];
                bool full=job?.Stage==FreightStage.Secured;
                if(full!=loaded) Offer(i,i,-1,new Pose(Stand(i),Quaternion.Euler(0,StandTurn,0)));
                if(!loaded && job?.Stage==FreightStage.Deck) Offer(i,-1,-1,new Pose(job.Rest,job.Turn));
            }
            foreach(var bed in game.Beds)
                for(int k=0;bed.Ship==game.CraneShip && k<bed.Count;k++)
                {
                    var job=ledger.StrappedTo(bed.Number(k));
                    if(loaded ? job==null && bed.Free(k) : job!=null && !job.Afield) Offer(job?.Slot??0,-1,bed.Number(k),Deck(bed.Mount(k)));
                }
            seat=best;
            slot=found;
            return found>=0;
        }

        // Boots do not stop her, and she does not stop herself.
        bool Solid(Expedition game,Collider c) => c.isTrigger ? System.Array.IndexOf(solid,c)>=0 :
            c.transform!=game.transform && crane?.Owns(c.transform)!=true;

        bool Touches(Expedition game,Vector3 at,Vector3 half,Quaternion turn)
        {
            int n=Physics.OverlapBoxNonAlloc(at,half,touched,turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide);
            for(int i=0;i<n;i++) if(Solid(game,touched[i])) return true;
            return false;
        }

        // A case stands on what lies below it, and falls when that goes away.
        void Rest(Expedition game,float dt)
        {
            for(int i=0;i<game.Manifest.Capacity;i++)
            {
                var job=game.Manifest[i];
                if(job?.Stage!=FreightStage.Deck) { fall[i]=0; continue; }
                var from=rig.Root.TransformPoint(job.Rest);
                var down=-rig.Root.up;
                var flat=FreightCase.Size*.42f;
                flat.y=.01f;
                int n=Physics.BoxCastNonAlloc(from,flat,down,under,rig.Root.rotation*job.Turn,8,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide);
                RaycastHit floor=default;
                float way=float.PositiveInfinity;
                for(int k=0;k<n;k++)
                {
                    if(!(under[k].distance>0) || under[k].distance>=way || under[k].collider==solid[i] || !Solid(game,under[k].collider)) continue;
                    floor=under[k];
                    way=floor.distance;
                }
                if(!floor.collider) continue;
                var up=Vector3.up;
                float level=job.Rest.y-way-.01f+Feet;
                // Flat on the leaf of a ramp, as on the floor.
                if(floor.collider.Raycast(new Ray(from,down),out var slope,8))
                {
                    var lean=Quaternion.Inverse(rig.Root.rotation)*slope.normal;
                    if(lean.y is >.86f and <.9998f) (up,level)=(lean,job.Rest.y-slope.distance+Feet/lean.y);
                }
                bool moved=false;
                if(Vector3.Angle(job.Turn*Vector3.up,up)>.4f)
                {
                    job.Turn=(Quaternion.FromToRotation(job.Turn*Vector3.up,up)*job.Turn).normalized;
                    moved=true;
                }
                float gap=job.Rest.y-level;
                if(gap>.004f)
                {
                    fall[i]+=9.81f*dt;
                    job.Rest.y=Max(level,job.Rest.y-fall[i]*dt);
                    if(job.Rest.y==level) { fall[i]=0; moved=true; }
                }
                else
                {
                    fall[i]=0;
                    if(gap<-.004f) { job.Rest.y=level; moved=true; }
                }
                if(moved) job.Revision++;
            }
        }

        // The loose case that the sight line ends on.
        internal int Loose(Expedition game,Ray ray)
        {
            int found=-1;
            var ledger=game.Freight;
            if(rig==null || ledger==null) return found;
            float far=Physics.Raycast(ray,out var hit,LeftCases.Reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ? hit.distance+.1f : LeftCases.Reach;
            for(int i=0;i<ledger.Capacity;i++)
            {
                if(ledger[i]?.Stage!=FreightStage.Deck || !loose[i]) continue;
                var back=Quaternion.Inverse(loose[i].rotation);
                if(!new Bounds(Vector3.zero,FreightCase.Size*1.1f).IntersectRay(new Ray(back*(ray.origin-loose[i].position),back*ray.direction),out float d) || d>=far) continue;
                far=d;
                found=i;
            }
            return found;
        }

        // Clear floor of the hold in front of the boots, or the treads of the open ramp.
        internal bool Floor(Expedition game,Ray ray,out Pose rest)
        {
            rest=default;
            if(crane==null || !Physics.Raycast(ray,out var hit,LeftCases.Reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                Vector3.Dot(hit.normal,rig.Root.up)<.86f) return false;
            var p=rig.Root.InverseTransformPoint(hit.point);
            bool aft=p.z<ship.Aft.Sill.z;
            if(p.z>ship.Air.Bulkhead-.2f || Abs(p.x)>2.15f || p.y>1.2f ||
                aft && !(game.ObservedRamp is { Open:true } ramp && ramp.IsTread(hit))) return false;
            var facing=Vector3.ProjectOnPlane(ray.direction,hit.normal);
            if(facing.sqrMagnitude<.0001f) facing=Vector3.ProjectOnPlane(game.eyes.transform.up,hit.normal);
            var turn=Quaternion.LookRotation(facing,hit.normal);
            var centre=hit.point+hit.normal*(Feet+.02f);
            if(Touches(game,centre,FreightCase.Size*.5f,turn)) return false;
            rest=new Pose(rig.Root.InverseTransformPoint(centre),Quaternion.Inverse(rig.Root.rotation)*turn);
            return true;
        }
    }
}
