using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A place that locks a case which the crane sets down on it.
    internal struct CraneSeat
    {
        internal int Stand,Bed; // One of the two, the other is -1.
        internal Vector3 At;
        internal float Turn;
    }

    // Cases on the hook of the hauler's crane and loose on the floor of her hold.
    public sealed partial class CourierManifest
    {
        static bool Lies(Vector3 at,Quaternion turn) => Mathf.Abs(at.x)<3 && at.y is >-4 and <3 && at.z is >-18 and <6 &&
            Quaternion.Dot(turn,turn) is >.99f and <1.01f;

        internal Shipment Hooked
        {
            get
            {
                foreach(var job in slots) if(job?.Stage==FreightStage.Hoisted) return job;
                return null;
            }
        }

        // Hook takes a case from wherever it stands aboard, unhook lets go of it at
        // this place, and put is a pair of hands that sets it on the floor.
        internal bool Handle(Expedition game,int slot,FreightAction action,int peer,in Pose at)
        {
            var job=this[slot];
            if(job==null || peer<0 || game.Lost || game.Crew?.Visiting==true || !Lies(at.position,at.rotation)) return false;
            bool first=!job.LoadedOnce;
            switch(action)
            {
                case FreightAction.Hook:
                    if(Hooked!=null || !Hangs(game,job)) return false;
                    job.Stage=FreightStage.Hoisted;
                    break;
                case FreightAction.Unhook:
                    if(job.Stage!=FreightStage.Hoisted) return false;
                    SetDown(game,job,at);
                    break;
                case FreightAction.Put:
                    if(job.Stage!=FreightStage.Carried || job.Carrier!=peer) return false;
                    job.Stage=FreightStage.Deck;
                    job.Carrier=-1;
                    break;
                default: return false;
            }
            (job.Rest,job.Turn)=(at.position,at.rotation.normalized);
            job.LoadedOnce=true;
            job.Afield=false;
            message=null;
            if(first && this==game.Manifest) Aboard(game,job);
            job.Revision++;
            game.Crew?.FreightHandled(job,peer);
            Persist(game);
            return true;
        }

        internal static bool Hangs(Expedition game,Shipment job) => job.Stage is FreightStage.Secured or FreightStage.Deck ||
            job.Stage==FreightStage.Strapped && !job.Afield && (game.Crew?.Visiting==true || game.Receives(job.Bed));

        // The one place that decides where a case ends up that the crane lets go of.
        // It stays where it was let go of and comes to rest on whatever lies below.
        void SetDown(Expedition game,Shipment job,in Pose at)
        {
            job.Stage=FreightStage.Deck;
            if(!game.Rack.SeatAt(game,at.position,out var seat)) return;
            if(seat.Bed>=0)
            {
                if(!game.Receives(seat.Bed)) return;
                (job.Stage,job.Bed)=(FreightStage.Strapped,seat.Bed);
                return;
            }
            // A case takes the number of the stand it is put on. An order that
            // waited for that stand takes the other number.
            if(job.Slot!=seat.Stand)
            {
                int from=job.Slot;
                bool chosen=ActiveSlot==from;
                var other=slots[seat.Stand];
                (slots[seat.Stand],slots[from])=(job,other);
                job.Slot=seat.Stand;
                if(other!=null) { other.Slot=from; other.Revision++; }
                if(chosen) ActiveSlot=job.Slot;
                else if(ActiveSlot==job.Slot && other!=null) ActiveSlot=from;
            }
            job.Stage=FreightStage.Secured;
        }
    }

    public sealed partial class Expedition
    {
        // Metres beside a case or a stand at which the hook still finds it.
        internal const float CraneReach=.32f;
        // Metres from the control within which a hand still holds it.
        const float CraneStep=.7f;
        // The player stands at the control of the crane and drives her.
        internal bool Craning { get; private set; }
        Vector3 craneFeet;
        float craneAsked;

        internal int CraneShip => Crew?.Visiting==true ? Crew.Me.Aboard : FreightPeer;
        bool CranePowered => Crew?.Visiting==true ? Crew.Pilot(Crew.Me.Aboard)?.Frame.Power>0 : Power.Live;
        CrewPilot CraneMate => Crew?.Active==true && Crew.Get<CrewCrane>()?.Driver(CraneShip) is int mate and >=0 ? Crew.Pilot(mate) : null;

        bool AimCrane(Ray ray)
        {
            if(Outside || Rack.Crane is not DrayCrane crane) return false;
            var to=crane.Control-ray.origin;
            float along=Vector3.Dot(to,ray.direction);
            if(along<.12f || to.sqrMagnitude>1.9f*1.9f || (to-ray.direction*along).sqrMagnitude>.11f*.11f ||
                Physics.Raycast(ray.origin,to.normalized,out var hit,to.magnitude-.16f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                hit.collider.transform!=transform) return false;
            focus=Use.Crane;
            Prompt=CraneMate is CrewPilot mate ? mate.Name+" has the crane" : "E   Drive the crane";
            return true;
        }

        void TakeCrane()
        {
            if(CraneMate!=null) { SwitchSound(false); return; }
            Craning=true;
            craneFeet=transform.position;
            craneAsked=0;
            SwitchSound(true);
        }

        void LeaveCrane()
        {
            if(!Craning) return;
            Craning=false;
            SwitchSound(false);
        }

        // One frame at the control. The feet stand, the eyes are free. False once
        // something has taken the player away from it.
        bool DriveCrane(Hands k,float dt,bool listening)
        {
            var crane=Rack.Crane;
            if(crane==null || Seat!=Station.Walking || Outside || Exterior || ChangingSeat || Walk.Floating || Fall.Loose ||
                (transform.position-craneFeet).sqrMagnitude>CraneStep*CraneStep || CraneMate is CrewPilot mate && mate.Peer<FreightPeer)
            {
                LeaveCrane();
                return false;
            }
            focus=Use.None;
            Target=null;
            Feet.Face(ref yaw,ref pitch);
            Feet.Walk(Vector3.zero,false,false,Feet.Crouched,dt,false);
            eyes.transform.localRotation=Feet.Gaze(pitch);
            Walk.Depart(false);
            Fall.Depart();
            bool powered=CranePowered;
            var held=Freight?.Hooked;
            craneAsked=Mathf.Max(0,craneAsked-dt);
            Shipment near=null;
            CraneSeat seat=default;
            bool over=false;
            if(held!=null) over=Rack.SeatAt(this,crane.Case().position,out seat);
            else near=Rack.Below(crane.Hook);
            if(listening && powered && craneAsked==0)
            {
                var haul=k.Haul;
                // Away from the driver is away, whichever wall she looks at.
                var way=Quaternion.Euler(0,transform.eulerAngles.y,0)*new Vector3(haul.x,0,haul.z);
                if(Mathf.Abs(way.x)<.3f*Mathf.Abs(way.z)) way.x=0;
                else if(Mathf.Abs(way.z)<.3f*Mathf.Abs(way.x)) way.z=0;
                // With the stick let go of she centres herself over what lies below.
                if(way==Vector3.zero && Rack.Centre(held!=null,out var middle,out float turn))
                {
                    var off=middle-(held!=null ? crane.Case().position : crane.Hook);
                    way=new Vector3(Mathf.Clamp(off.x*3,-.3f,.3f),0,Mathf.Clamp(off.z*2,-.2f,.2f));
                    if(held!=null) crane.Facing=turn;
                }
                crane.Push=new Vector3(way.x,haul.y,way.z);
                if(k.Down(Act.Grab)) Grab(held,near);
            }
            string does=!powered ? "No power" : held!=null ?
                over ? seat.Stand>=0 ? $"F   Lock on stand {seat.Stand+1}" : "F   Strap down" : "F   Let go" :
                near!=null ? "F   Grab "+near.Contents : "F   Grab";
            Prompt=does+"     W A S D   Move     Space   Up     Ctrl   Down     E   Leave";
            if(listening && k.Down(Act.Use)) LeaveCrane();
            return true;
        }

        void Grab(Shipment held,Shipment near)
        {
            bool done=held!=null ? Rack.SetDown(held,Rack.Crane.Case()) : Rack.Take(near);
            // Another machine decides for a guest. She waits for its word.
            if(done && Crew.Visiting) craneAsked=.35f;
            if(!done) SwitchSound(false);
            else if(sounds) sounds.Cargo(near!=null);
        }

        Pose freightRest;

        // A case that stands loose aboard, for empty hands.
        bool AimLoose(Ray ray)
        {
            int slot=Rack.Loose(this,ray);
            if(slot<0) return false;
            var job=Freight[slot];
            bool full=Freight.CarriedBy(FreightPeer)!=null || Cells.Held!=null || Home.Carried!=null;
            (focus,freightSlot,freightAction)=(Use.Freight,full?-1:slot,FreightAction.Lift);
            Prompt=full?"Hands full":$"E   Pick up {job.Contents}   {Mathf.RoundToInt(100*job.Condition)}%";
            return true;
        }

        // The case in hand, and the floor of the hold in front of it.
        bool AimDeck(Ray ray,Shipment held)
        {
            if(!Rack.Floor(this,ray,out freightRest)) return false;
            (focus,freightSlot,freightAction)=(Use.Freight,held.Slot,FreightAction.Put);
            Prompt+="     E   Set down";
            return true;
        }
    }
}
