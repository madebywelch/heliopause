using UnityEngine;

namespace Heliopause
{
    // Reuse the pilot's joint hierarchy, helmet shadow and gripping gloves.
    // Targets are in metres in the vehicle or steering head frame.
    internal sealed class TrikeRider
    {
        readonly Transform body;
        readonly Limb left,right;
        Quaternion lastTurn;

        internal TrikeRider(Transform pilot,TrikeModel model,int peer=-1)
        {
            body=Object.Instantiate(pilot,model.Root,false);
            body.name="Trike rider";
            body.SetLocalPositionAndRotation(new(0,.290f,-.127f),Quaternion.identity);
            var suit=body.Find("Suit");
            var torso=suit.Find("Spine");
            torso.localPosition=new(0,.875f,0);
            torso.rotation=body.rotation*Quaternion.Euler(10,0,0);
            var helmet=body.Find("PilotHelmet");
            SuitRig.SetHelmetView(helmet.GetComponent<MeshRenderer>(),peer>=0);
            if(peer>=0) CrewSuit.Mark(body,peer);
            left=new Limb(body,suit,model,"Left",-1);
            right=new Limb(body,suit,model,"Right",1);
            body.gameObject.SetActive(false);
        }

        internal void Show(Transform fork)
        {
            if(!body.gameObject.activeSelf) body.gameObject.SetActive(true);
            if(lastTurn==fork.localRotation) return;
            lastTurn=fork.localRotation;
            left.Follow(fork);
            right.Follow(fork);
        }

        internal void Hide() => body.gameObject.SetActive(false);

        sealed class Limb
        {
            readonly Transform root,grip,shoulder,elbow,wrist;
            readonly int side;

            internal Limb(Transform body,Transform suit,TrikeModel model,string hand,int side)
            {
                this.side=side;
                root=model.Root;
                shoulder=suit.Find("Spine/"+hand+"Arm pivot");
                elbow=shoulder.Find(hand+"Forearm pivot");
                wrist=elbow.Find(hand+"Glove pivot");
                wrist.GetComponentInChildren<MeshRenderer>(true).enabled=false;
                grip=body.Find(hand+" grip");
                grip.gameObject.SetActive(true);

                var thigh=suit.Find(hand+"Leg pivot");
                var knee=thigh.Find(hand+"Shin pivot");
                var ankle=knee.Find(hand+"Boot pivot");
                // The helm cushion supports both thighs together. Spread
                // the hip pivots to straddle the saddle and plant the tread.
                thigh.position=root.TransformPoint(side*.152f,.948f,-.035f);
                PilotSeat.Reach(root,thigh,knee,root.TransformPoint(side*.295f,.736f,.238f));
                PilotSeat.Reach(root,knee,ankle,root.TransformPoint(side*.272f,.477f,.004f));
                ankle.rotation=root.rotation;
            }

            internal void Follow(Transform fork)
            {
                grip.SetPositionAndRotation(fork.TransformPoint(.312f*side,.79f,-.231f),
                    fork.rotation*Quaternion.Euler(0,0,side*90));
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
