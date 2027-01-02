using UnityEngine;

namespace Heliopause
{
    // Keep poses seat-relative so a replicated pilot travels with the vessel.
    internal sealed class PilotSeat
    {
        internal static readonly Vector3 Neck=new(0,1.18f,-.044f);
        // Surveyor's chart stool is 525 mm high. The rig sits 554.5 mm above its origin.
        internal static readonly Vector3 Desk=new(.651f,-.0295f,-1.70f);
        internal static bool AtDesk(Vector3 seat) => KestrelLounge.Same(seat,Desk);
        internal readonly Transform body;
        readonly Expedition game;
        readonly MeshRenderer helmet;
        readonly BubbleHelmet dome;
        readonly Arm left, right;
        readonly Mesh glove;
        bool? reclined;
        float heel;

        public static Quaternion Facing(Vector3 feet) => AtDesk(feet) ? Quaternion.Euler(0,90,0) : KestrelLounge.Contains(feet) ?
            Quaternion.Euler(0,KestrelLounge.Yaw(feet),0):Quaternion.identity;

        public static PilotSeat Install(Expedition game)
        {
            // Copy the articulated walking suit before any handheld instrument
            // has changed its wrist or narrowed its sleeve for the camera.
            var seat=new GameObject(game.Model?"Kestrel pilot":"Chart stool pilot").transform;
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
            PilotBody.Recline(suit,12);
            if(game.Model) game.pilot=seat;
            return new PilotSeat(game,seat,ToolGrip.MakeGlove());
        }

        // Crew avatars clone the installed mesh, including its fitted sleeves
        // and glove pair. Only the original owns the generated mesh.
        public PilotSeat(Expedition game,Transform body, Mesh glove=null)
        {
            this.game=game;
            this.body=body;
            this.glove=glove;
            helmet=body.Find("PilotHelmet").GetComponent<MeshRenderer>();
            dome=helmet.GetComponent<BubbleHelmet>();
            left=new Arm(body,-1,glove);
            right=new Arm(body,1,glove);
        }

        public void Sit(Vector3 seat,bool exterior)
        {
            body.SetLocalPositionAndRotation(seat,Facing(seat));
            SuitRig.SetHelmetView(helmet,exterior);
            Pose(seat,Fleet.Active,false);
        }

        internal void AtHome(Vector3 floor,Quaternion facing,bool exterior=false)
        {
            // The camp chair cloth is 462 mm above the floor.
            const float drop=.5545f-.462f;
            body.SetPositionAndRotation(floor-facing*Vector3.up*drop,facing);
            SuitRig.SetHelmetView(helmet,exterior);
            Pose(default,Fleet.Active,false,homeRise:drop);
        }

        public void Pose(Vector3 seat,ShipType ship,bool externalDeck,float? swiftLift=null,float? homeRise=null)
        {
            var deck=ship.Deck??ShipType.Kestrel.Deck;
            bool desk=!homeRise.HasValue && AtDesk(seat);
            bool sill=!homeRise.HasValue && !desk && KestrelLounge.Same(seat,deck.Sill);
            bool lounge=homeRise.HasValue || desk || KestrelLounge.Contains(seat,deck);
            // The rubber under the desk is 12 mm high.
            float rise=homeRise ?? (desk ? .012f-Desk.y : Support(deck,seat,lounge,sill,externalDeck,swiftLift.GetValueOrDefault()));
            if(reclined!=lounge || heel!=rise)
            {
                (reclined,heel)=(lounge,rise);
                var suit=body.Find("Suit");
                PlantBoot(body,suit,"Left",-1,lounge,sill,rise);
                PlantBoot(body,suit,"Right",1,lounge,sill,rise);
            }
            // A table may be folded away while somebody sits at it.
            if(desk)
            {
                // The walking collider starts before the wood and fills the knee space.
                // The right palm rests on the 29 mm field notebook.
                left.Table=new Vector2(.770f-Desk.y,.849f-Desk.x);
                right.Table=new Vector2(.799f-Desk.y,.849f-Desk.x);
            }
            else if(lounge && (Time.time>=due || externalDeck && (left.Table!=null || right.Table!=null)))
            {
                due=Time.time+.25f;
                (left.Table,right.Table)=externalDeck ? (null,null) : (Table(-1),Table(1));
                PilotBody.Lap(body.Find("Suit"),left.Table==null,right.Table==null);
            }
            var outfit=dome?dome.Style:Outfit.Field;
            bool passenger=!homeRise.HasValue && ship==ShipType.Swift && KestrelLounge.Same(seat,deck.LoungeAft);
            left.Pose(body,ship,externalDeck,lounge,outfit,passenger,desk);
            right.Pose(body,ship,externalDeck,lounge,outfit,passenger,desk);
        }

        float due;

        // The nearest top in front of the lap that a hand can lie on: how high it is
        // and where its edge begins, seen from the feet.
        Vector2? Table(int side)
        {
            for(float ahead=.24f;ahead<=.56f;ahead+=.04f)
                if(Physics.Raycast(body.TransformPoint(side*.20f,1.16f,ahead),-body.up,out var top,.58f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                    Vector3.Dot(top.normal,body.up)>.95f && !top.collider.bounds.Contains(body.TransformPoint(0,.45f,.05f)))
                    // The box of the chair he sits in is no table.
                    return new Vector2(1.16f-top.distance,ahead-.04f);
            return null;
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

        // Height under the sole relative to the seat origin. The drill window
        // has its own foot rail, well above the cab floor.
        float Support(ShipType.Layout deck,Vector3 seat,bool lounge,bool sill,bool externalDeck,float stepLift)
        {
            if(deck==ShipType.Layout.Van)
            {
                if(!sill) return -seat.y;
                // The rubber strips stand 1 mm above the upper step.
                float lift=externalDeck ? stepLift : game.Model.Rig.Works["steps lift"];
                return -.329f+lift-seat.y;
            }
            if(deck==ShipType.Layout.Hauler) return deck.Helm.y-seat.y;
            if(deck==ShipType.Layout.Driller && !lounge) return .003f;
            return .030f+(lounge ? KestrelLounge.Heel(deck) : 0);
        }

        static void PlantBoot(Transform body,Transform suit,string prefix,int side,bool lounge,bool sill,float support)
        {
            // The heel sits just ahead of the end of the chair track.
            var thigh=suit.Find(prefix+"Leg pivot");
            var knee=thigh.Find(prefix+"Shin pivot");
            var ankle=knee.Find(prefix+"Boot pivot");
            // Draw the heels back over the 360 mm tread and bend the knees as it rises.
            float kneeHeight=sill ? .604f+Mathf.Max(0,support-.216f)*.5f : lounge?.604f:.549f;
            Reach(body,thigh,knee,body.TransformPoint(side*.146f,kneeHeight,lounge?.447f:.465f));
            Reach(body,knee,ankle,body.TransformPoint(side*.158f,.171f+.0015f+support,sill?.397f:lounge?.561f:.598f));
            ankle.rotation=body.rotation*Quaternion.Euler(0,side*5,0);
        }

        // Fit the bare handle pose to Swift's 47 mm grips before mirroring the hand.
        static readonly Quaternion Index=Quaternion.Euler(10,12,0), Middle=Quaternion.Euler(-6,16.5f,0),
            Ring=Quaternion.Euler(-12,9.5f,0), Thumb=Quaternion.Euler(0,-12.5f,0);
        static readonly Quaternion LittleBase=Quaternion.Euler(-21,2,0), LittleMiddle=Quaternion.Euler(0,16,0),
            LittleTip=Quaternion.Euler(0,-42,0);

        internal static void FitSwiftGrip(Quaternion[] bends)
        {
            bends[0]=Index*bends[0];
            bends[3]=Middle*bends[3];
            bends[6]=Ring*bends[6];
            // The tool pose tucks the little finger behind the handle. Reach around
            // the outside of the stick instead, then turn the tip in towards the palm.
            bends[9]=LittleBase;
            bends[10]=LittleMiddle;
            bends[11]=LittleTip;
            bends[12]=Thumb*bends[12];
        }

        sealed class Arm
        {
            readonly int side;
            readonly Transform shoulder, elbow, wrist, grip;
            readonly Renderer open;
            readonly HeldHand handGrip;
            ShipType restingShip;
            Vector3 restGrip;
            internal Vector2? Table;

            public Arm(Transform body,int side,Mesh mesh)
            {
                this.side=side;
                string hand=side<0?"Left":"Right";
                var suit=body.Find("Suit");
                shoulder=suit.Find("Spine/"+hand+"Arm pivot");
                elbow=shoulder.Find(hand+"Forearm pivot");
                wrist=elbow.Find(hand+"Glove pivot");
                open=wrist.GetComponentInChildren<MeshRenderer>(true);
                grip=mesh ? ToolGrip.Attach(hand+" grip",body,mesh,open.sharedMaterials).transform : body.Find(hand+" grip");
                handGrip=grip.GetComponent<HeldHand>();
            }

            public void Pose(Transform body,ShipType ship,bool externalDeck,bool lounge,Outfit outfit,bool passenger,bool desk)
            {
                var control=side<0 ? KestrelHelm.Stick : KestrelHelm.ThrottleGrip;
                bool holding=!lounge && (externalDeck || control);
                if(grip.gameObject.activeSelf!=holding) grip.gameObject.SetActive(holding);
                if(open.enabled==holding) open.enabled=!holding;
                bool padded=lounge && Table==null && outfit!=Outfit.None;
                bool swift=holding && ship==ShipType.Swift;
                bool suited=swift && outfit!=Outfit.None;
                // The curled fingertips reach below the cuff ring. In body-table
                // the Field glove extends 71 mm below the wrist pivot.
                // Keep the left glove between the coffee cup and pencil.
                bool byCup=desk && side<0;
                float tableRest=outfit==Outfit.None?.064f:.072f;
                Vector3 cuff;
                if(holding)
                {
                    bool stick=side<0 || ship.Plan!=null;
                    var turn=Quaternion.identity;
                    if(externalDeck)
                    {
                        // Replica controls stay at rest. A pooled suit can change ships.
                        if(restingShip!=ship)
                        {
                            restGrip=KestrelHelm.RestGrip(ship,side<0);
                            restingShip=ship;
                        }
                        grip.localPosition=restGrip;
                    }
                    else
                    {
                        var bearing=control.parent;
                        turn=bearing.localRotation;
                        grip.localPosition=bearing.localPosition-KestrelHelm.Seat+turn*control.localPosition;
                    }
                    handGrip.SwiftGrip=swift;
                    if(swift)
                    {
                        // When bare, only the hidden glove's cuff locates the wrist.
                        // Shift it 16.32 mm outwards, keeping the hand itself at unit scale.
                        var scale=suited && outfit!=Outfit.Clothes ? new Vector3(side*1.38f,1,1.18f) : new Vector3(side*1.48f,1,1);
                        if(grip.localScale!=scale) grip.localScale=scale;
                        grip.localPosition+=turn*KestrelHelm.SwiftOffset;
                    }
                    else grip.localScale=new Vector3(side*1.10f,1,1.04f);
                    grip.localRotation=swift ? turn*KestrelHelm.SwiftLean : stick ? turn*Quaternion.Euler(9,0,0) : Quaternion.Euler(6,0,90);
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
                else if(lounge && Table is {} top) cuff=body.TransformPoint(byCup?-.148f:side*.185f,top.x+tableRest,Mathf.Max(.36f,top.y+.13f));
                else if(padded)
                {
                    // Measured at the fingertips against each suit's knee pads in body-lap.
                    // A little outward at the elbow keeps the insulated sleeve off the thigh.
                    float height=outfit switch { Outfit.Cabin or Outfit.Clothes=>.781f, Outfit.Cold=>.811f, _=>.806f };
                    cuff=body.TransformPoint(side*.175f,height,.285f);
                }
                else cuff=lounge?body.TransformPoint(side*.158f,.830f,.262f):body.TransformPoint(side*.349f,.803f,.183f);
                var local=body.InverseTransformPoint(cuff);
                var joint=lounge ? new Vector3(side*.273f,.788f,.034f) :
                    new Vector3(side*.332f,.818f,Mathf.Clamp(local.z-.268f,-.099f,-.05f));
                // Rest the sleeve on the pad. As the wrist dips, lift the elbow to
                // keep the middle of the forearm above the front edge.
                if(suited)
                {
                    float height=outfit switch { Outfit.Cabin or Outfit.Clothes=>.832f, Outfit.Cold=>.860f, _=>.847f };
                    joint=new Vector3(side*.332f,height+Mathf.Max(0,height-local.y),local.z-.245f);
                }
                else if(passenger && Table==null)
                {
                    // The pad peaks at .816 m. Turn sleeves in over its inner edge.
                    // Bare arms use the joint as a bend direction for the two-bone solve.
                    float height=outfit switch { Outfit.Cabin or Outfit.Clothes=>.895f, Outfit.Cold=>.946f, _=>.921f };
                    joint=padded ? new Vector3(side*.248f,height,.068f) : new Vector3(side*.36f,.94f,.04f);
                }
                else if(padded) joint=new Vector3(side*.286f,.830f,.034f);
                else if(lounge && Table is {} edge) joint=new Vector3(side*.315f,edge.x+tableRest+.015f,Mathf.Clamp(local.z-.262f,-.02f,.10f));
                Reach(body,shoulder,elbow,body.TransformPoint(joint));
                Reach(body,elbow,wrist,cuff);
                if(!holding)
                {
                    var palm=Quaternion.FromToRotation(new Vector3(-side*.11f,-.91f,.41f),Vector3.forward);
                    var rest=lounge && Table!=null ? Quaternion.Euler(-4,byCup?8:-side*20,side*88) : lounge ? Quaternion.Euler(padded?9:18,-side*12,side*84):Quaternion.Euler(0,0,side*81);
                    wrist.rotation=body.rotation*rest*palm;
                }
            }
        }
    }
}
