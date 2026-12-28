using UnityEngine;

namespace Heliopause
{
    // Keep poses seat-relative so a replicated pilot travels with the vessel.
    internal sealed class PilotSeat
    {
        internal static readonly Vector3 Neck=new(0,1.18f,-.044f);
        readonly Transform body;
        readonly MeshRenderer helmet;
        readonly Arm left, right;
        readonly Mesh glove;
        bool? reclined;

        public static Quaternion Facing(Vector3 feet) => KestrelLounge.Contains(feet) ?
            Quaternion.Euler(0,KestrelLounge.Yaw,0):Quaternion.identity;

        public static PilotSeat Install(Expedition game)
        {
            // Copy the articulated walking suit before any handheld instrument
            // has changed its wrist or narrowed its sleeve for the camera.
            var seat=new GameObject("Kestrel pilot").transform;
            seat.gameObject.SetActive(false);
            seat.SetParent(game.weather.transform,false);
            var suit=Object.Instantiate(game.suit,seat,false);
            suit.name="Suit";
            suit.localPosition=new Vector3(0,-.217f,.092f);
            suit.gameObject.SetActive(true);
            var spine=suit.Find("Spine");
            var helmet=suit.Find("SuitHelmet");
            helmet.name="PilotHelmet";
            helmet.SetParent(spine,true);
            // Sit back against the reclined cushions. The soft neck keeps the
            // dome upright, clear of the headrest.
            spine.position-=seat.forward*.030f;
            spine.rotation=seat.rotation*Quaternion.Euler(-12,0,0);
            helmet.SetParent(seat,true);
            helmet.RotateAround(seat.TransformPoint(Neck),seat.right,12);
            game.pilot=seat;
            return new PilotSeat(seat,ToolGrip.MakeGlove());
        }

        // Crew avatars clone the installed mesh, including its fitted sleeves
        // and glove pair. Only the original owns the generated mesh.
        public PilotSeat(Transform body, Mesh glove=null)
        {
            this.body=body;
            this.glove=glove;
            helmet=body.Find("PilotHelmet").GetComponent<MeshRenderer>();
            left=new Arm(body,-1,glove);
            right=new Arm(body,1,glove);
        }

        public void Sit(Vector3 seat,bool exterior)
        {
            body.SetLocalPositionAndRotation(seat,Facing(seat));
            SuitRig.SetHelmetView(helmet,exterior);
            Pose(seat,false);
        }

        public void Pose(Vector3 seat,bool externalDeck)
        {
            bool lounge=KestrelLounge.Contains(seat);
            if(reclined!=lounge)
            {
                reclined=lounge;
                var suit=body.Find("Suit");
                PlantBoot(body,suit,"Left",-1,lounge);
                PlantBoot(body,suit,"Right",1,lounge);
            }
            bool controls=!lounge;
            left.Pose(body,controls?KestrelHelm.Stick:null,externalDeck,lounge);
            right.Pose(body,controls?KestrelHelm.ThrottleGrip:null,externalDeck,lounge);
        }

        public void Dispose()
        {
            if(glove) Object.Destroy(glove);
        }

        // Each link's end is the next pivot in the walking rig. Adjust its
        // reach independently, restoring unit scale at the boot and wrist.
        internal static void Reach(Transform body, Transform start, Transform end, Vector3 target)
        {
            var delta=body.InverseTransformDirection(target-start.position);
            start.rotation=body.rotation*Quaternion.FromToRotation(end.localPosition,delta);
            start.localScale=Vector3.one*(delta.magnitude/(end.localPosition.magnitude*start.parent.lossyScale.x));
            end.localScale=Vector3.one/start.lossyScale.x;
        }

        static void PlantBoot(Transform body,Transform suit,string prefix,int side,bool lounge)
        {
            // The heel sits just ahead of the end of the chair track.
            var thigh=suit.Find(prefix+"Leg pivot");
            var knee=thigh.Find(prefix+"Shin pivot");
            var ankle=knee.Find(prefix+"Boot pivot");
            float drop=lounge?KestrelLounge.Drop:0;
            Reach(body,thigh,knee,body.TransformPoint(side*.146f,lounge?.604f:.549f,lounge?.447f:.465f));
            Reach(body,knee,ankle,body.TransformPoint(side*.158f,.0315f+.171f+drop,lounge?.561f:.598f));
            ankle.rotation=body.rotation*Quaternion.Euler(0,side*5,0);
        }

        sealed class Arm
        {
            readonly int side;
            readonly Transform shoulder, elbow, wrist, grip;
            readonly Renderer open;

            public Arm(Transform body,int side,Mesh mesh)
            {
                this.side=side;
                string hand=side<0?"Left":"Right";
                var suit=body.Find("Suit");
                shoulder=suit.Find("Spine/"+hand+"Arm pivot");
                elbow=shoulder.Find(hand+"Forearm pivot");
                wrist=elbow.Find(hand+"Glove pivot");
                open=wrist.GetComponentInChildren<MeshRenderer>(true);
                if(!mesh)
                {
                    grip=body.Find(hand+" grip");
                    return;
                }
                grip=ToolGrip.Attach(hand+" grip",body,mesh,open.sharedMaterials).transform;
                grip.localScale=new Vector3(side*1.10f,1,1.04f);
            }

            public void Pose(Transform body,Transform control,bool externalDeck,bool lounge)
            {
                if(grip.gameObject.activeSelf!=(bool)control) grip.gameObject.SetActive(control);
                if(open.enabled==(bool)control) open.enabled=!control;
                Vector3 cuff;
                if(control)
                {
                    // Re-express the bearing in this deck's coordinates. The
                    // round throttle handle can turn inside the pilot's hand.
                    var bearing=control.parent;
                    bool stick=side<0 || KestrelHelm.Paired;
                    // Distant replica meshes use their exported rest positions.
                    var turn=externalDeck?Quaternion.identity:bearing.localRotation;
                    grip.localPosition=bearing.localPosition-KestrelHelm.Seat+turn*control.localPosition;
                    grip.localRotation=stick ? turn*Quaternion.Euler(9,0,0) : Quaternion.Euler(6,0,90);
                    // Roll the wrist up as the stick bends toward the armrest.
                    var offset=grip.localRotation*Vector3.Scale(grip.localScale,ToolGrip.Cuff);
                    float clear=.802f-grip.localPosition.y;
                    if(offset.y<clear)
                    {
                        float radius=Mathf.Sqrt(offset.y*offset.y+offset.z*offset.z);
                        float tilt=Mathf.Asin(Mathf.Clamp(clear/radius,-1,1))-Mathf.Atan2(offset.y,-offset.z);
                        grip.localRotation=Quaternion.Euler(tilt*Mathf.Rad2Deg,0,0)*grip.localRotation;
                    }
                    cuff=grip.TransformPoint(ToolGrip.Cuff);
                }
                else cuff=lounge?body.TransformPoint(side*.162f,.750f,.287f):body.TransformPoint(side*.349f,.803f,.183f);
                var local=body.InverseTransformPoint(cuff);
                var joint=lounge ? new Vector3(side*.273f,.788f,.034f) :
                    new Vector3(side*.332f,.818f,Mathf.Clamp(local.z-.268f,-.099f,-.05f));
                Reach(body,shoulder,elbow,body.TransformPoint(joint));
                Reach(body,elbow,wrist,cuff);
                if(!control)
                {
                    var palm=Quaternion.FromToRotation(new Vector3(-side*.11f,-.91f,.41f),Vector3.forward);
                    var rest=lounge ? Quaternion.Euler(10,-side*17,side*82):Quaternion.Euler(0,0,side*81);
                    wrist.rotation=body.rotation*rest*palm;
                }
            }
        }
    }
}
