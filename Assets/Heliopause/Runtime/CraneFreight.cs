using UnityEngine;

namespace Heliopause
{
    // The one at the control of the hauler's crane.
    public sealed partial class Expedition
    {
        // Metres beside a case or a bed at which the hook still finds it.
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
            if(Outside || Cargo.Crane is not DrayCrane crane) return false;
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
            var crane=Cargo.Crane;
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
            var held=Freight?.Hoisted;
            craneAsked=Mathf.Max(0,craneAsked-dt);
            Shipment near=null;
            bool over=false;
            if(held!=null) over=Cargo.BedAt(crane.Case().position,out _);
            else near=Cargo.Below(crane.Hook);
            if(listening && powered && craneAsked==0)
            {
                var haul=k.Haul;
                // Away from the driver is away, whichever wall she looks at.
                var way=Quaternion.Euler(0,transform.eulerAngles.y,0)*new Vector3(haul.x,0,haul.z);
                if(Mathf.Abs(way.x)<.3f*Mathf.Abs(way.z)) way.x=0;
                else if(Mathf.Abs(way.z)<.3f*Mathf.Abs(way.x)) way.z=0;
                // With the stick let go of she centres herself over what lies below.
                if(way==Vector3.zero && Cargo.Centre(held!=null,out var middle,out float turn))
                {
                    var off=middle-(held!=null ? crane.Case().position : crane.Hook);
                    way=new Vector3(Mathf.Clamp(off.x*3,-.3f,.3f),0,Mathf.Clamp(off.z*2,-.2f,.2f));
                    if(held!=null) crane.Facing=turn;
                }
                crane.Push=new Vector3(way.x,haul.y,way.z);
                if(k.Down(Act.Grab)) Grab(held,near);
            }
            string does=!powered ? "No power" : held!=null ?
                over ? "F   Strap down" : "F   Let go" :
                near!=null ? "F   Grab "+near.Contents : "F   Grab";
            Prompt=does+"     W A S D   Move     Space   Up     Ctrl   Down     E   Leave";
            if(listening && k.Down(Act.Use)) LeaveCrane();
            return true;
        }

        void Grab(Shipment held,Shipment near)
        {
            bool done=held!=null ? Cargo.SetDown(held,Cargo.Crane.Case()) : Cargo.Take(near);
            // Another machine decides for a guest. She waits for its word.
            if(done && Crew.Visiting) craneAsked=.35f;
            if(!done) SwitchSound(false);
            else if(sounds) sounds.Cargo(near!=null);
        }
    }
}
