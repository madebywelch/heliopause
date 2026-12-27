using UnityEngine;

namespace Heliopause
{
    // Reuse the pilot's joint hierarchy, helmet shadow and gripping gloves.
    // Targets are in metres in the vehicle or steering head frame.
    internal sealed class TrikeRider
    {
        readonly Transform body;
        readonly VehicleModel model;
        readonly Limb left,right;
        readonly SuitSkin skin;
        readonly MeshRenderer wearer, dome;
        Respiration lungs;
        Quaternion lastTurn;

        internal TrikeRider(Transform pilot,VehicleModel model,int peer=-1)
        {
            this.model=model;
            var seat=model.Spec.Seat;
            body=Object.Instantiate(pilot,model.Body,false);
            body.name=model.Spec.Callsign+" rider";
            body.SetLocalPositionAndRotation(seat.Body,Quaternion.identity);
            var suit=body.Find("Suit");
            var torso=suit.Find("Spine");
            torso.localPosition=new(0,.875f,0);
            torso.rotation=body.rotation*Quaternion.Euler(seat.Lean,0,0);
            model.Dress(torso);
            var helmet=body.Find("PilotHelmet");
            var chest=torso.Find("Chest");
            // Both were exported about one origin, so the ring stays locked on.
            helmet.SetPositionAndRotation(chest.position,chest.rotation);
            SuitRig.SetHelmetView(helmet.GetComponent<MeshRenderer>(),peer>=0);
            if(peer>=0) CrewSuit.Mark(body,peer);
            // The local rider shares the breath that fogs the player's glass.
            else
            {
                wearer=pilot.Find("Suit/Spine/Chest").GetComponent<MeshRenderer>();
                var bubble=pilot.Find("Suit").GetComponentInChildren<BubbleHelmet>(true);
                if(bubble) dome=bubble.Dome;
            }
            lungs=new Respiration(peer);
            skin=new SuitSkin(body);
            left=new Limb(body,suit,model,"Left",-1);
            right=new Limb(body,suit,model,"Right",1);
            body.gameObject.SetActive(false);
        }

        internal void Show(Transform fork,float shut=1)
        {
            if(!body.gameObject.activeSelf)
            {
                body.gameObject.SetActive(true);
                model.Buckle(true);
            }
            if(wearer) skin.Copy(wearer,dome);
            else
            {
                lungs.Step(Time.deltaTime,.12f,.6f);
                skin.Show(lungs,0,true,shut);
            }
            left.Tread();
            right.Tread();
            if(lastTurn==fork.localRotation) return;
            lastTurn=fork.localRotation;
            left.Follow(fork);
            right.Follow(fork);
        }

        internal void Hide()
        {
            if(!body.gameObject.activeSelf) return;
            body.gameObject.SetActive(false);
            model.Buckle(false);
        }

        sealed class Limb
        {
            readonly Transform root,grip,shoulder,elbow,wrist,knee,ankle,pedal;
            readonly Vector3 hold;
            readonly Quaternion twist;
            readonly int side;

            internal Limb(Transform body,Transform suit,VehicleModel model,string hand,int side)
            {
                var seat=model.Spec.Seat;
                Vector3 Mine(Vector3 p) => new(side*p.x,p.y,p.z);
                this.side=side;
                hold=Mine(seat.Grip);
                twist=Quaternion.Euler(seat.Fist.x,side*seat.Fist.y,side*seat.Fist.z);
                root=model.Body;
                shoulder=suit.Find("Spine/"+hand+"Arm pivot");
                elbow=shoulder.Find(hand+"Forearm pivot");
                wrist=elbow.Find(hand+"Glove pivot");
                wrist.GetComponentInChildren<MeshRenderer>(true).enabled=false;
                grip=body.Find(hand+" grip");
                grip.gameObject.SetActive(true);

                var thigh=suit.Find(hand+"Leg pivot");
                knee=thigh.Find(hand+"Shin pivot");
                ankle=knee.Find(hand+"Boot pivot");
                thigh.position=root.TransformPoint(Mine(seat.Hip));
                PilotSeat.Reach(root,thigh,knee,root.TransformPoint(Mine(seat.Knee)));
                PilotSeat.Reach(root,knee,ankle,root.TransformPoint(Mine(seat.Ankle)));
                ankle.rotation=root.rotation;
                pedal=model.Pedal(side);
            }

            // The boot stays on its pedal and the shin follows.
            internal void Tread()
            {
                if(!pedal || ankle.position==pedal.position && ankle.rotation==pedal.rotation) return;
                PilotSeat.Reach(root,knee,ankle,pedal.position);
                ankle.rotation=pedal.rotation;
            }

            internal void Follow(Transform fork)
            {
                grip.SetPositionAndRotation(fork.TransformPoint(hold),fork.rotation*twist);
                var cuff=grip.TransformPoint(ToolGrip.Cuff);
                // Bend toward the outside of each knee. Both sleeves
                // extend together at full handlebar lock.
                var ray=cuff-shoulder.position;
                var pole=Vector3.ProjectOnPlane(root.right*side*.75f-root.up,ray.normalized).normalized;
                float bend=Mathf.Sqrt(Mathf.Max(.0016f,.284f*.284f-.25f*ray.sqrMagnitude));
                var joint=shoulder.position+ray*.51f+pole*bend;
                PilotSeat.Reach(root,shoulder,elbow,joint);
                PilotSeat.Reach(root,elbow,wrist,cuff);
            }
        }
    }
}
