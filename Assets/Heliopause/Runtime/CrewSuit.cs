using UnityEngine;
using static UnityEngine.Mathf;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Only the load and its closed glove need Unity objects. The worker
    // supplies wrist and spine from the same row the shader will read.
    internal sealed class CrewMount : System.IDisposable
    {
        readonly Expedition game;
        readonly int peer;
        readonly Tool tool;
        readonly Mesh glove;
        readonly MeshRenderer hand;
        readonly HeldTools.ClawMotion claw;
        readonly MoverRig hose;
        readonly FuelCellBody battery;
        readonly Light lamp;
        readonly Vector3 offset;
        internal readonly Transform Root;
        float tuck,lift;
        internal (float tuck,float lift) Raise => (tuck,lift);

        internal CrewMount(Expedition game,int peer,Tool tool,GripMode mode,bool cell=false,CrewSuit previous=null)
        {
            this.game=game;
            this.peer=peer;
            this.tool=tool;
            glove=ToolGrip.MakeGlove();
            var fabrics=game.Feet.RightWrist.GetComponentInChildren<MeshRenderer>(true).sharedMaterials;
            if(tool==Tool.None)
            {
                if(cell)
                {
                    battery=new FuelCellBody(game.Cells,null);
                    battery.Pose(FuelCellKit.Raised,0);
                }
                Root=battery?.Root??FreightCase.Build(null);
                var handle=cell?FuelCellKit.Handle:FreightCase.Handle;
                hand=ToolGrip.Attach("Cargo grip",Root,glove,fabrics);
                hand.transform.SetLocalPositionAndRotation(handle,FreightCase.Glove);
                offset=handle+FreightCase.Glove*ToolGrip.Cuff;
                return;
            }
            hand=ToolGrip.Attach("Crew grip "+peer,null,glove,fabrics);
            Root=hand.transform;
            offset=ToolGrip.Cuff;
            if(tool==Tool.Grip)
            {
                if(previous!=null) (tuck,lift)=previous.Raise;
                claw=game.Tools.Remote(mode,Root);
                claw.Peer=peer;
                return;
            }
            var model=game.Tools.Remote(tool,Root);
            if(tool==Tool.Mover) hose=new MoverRig(game,model);
            if(tool==Tool.Lamp) lamp=model.GetComponentInChildren<Light>();
        }

        internal void Give(Throng crowd)
        {
            bool taken=crowd.Hand(hand,false);
            if(hand.forceRenderingOff!=taken) hand.forceRenderingOff=taken;
        }

        internal bool Matches(Tool item,bool cell) => item==tool && cell==(battery!=null);

        internal void Prepare(Throng crowd,float dt,GripMode mode,ClawFit fit,bool scoped,float fold,float behind,
            Shipment freight=null,FuelCell cell=null,bool light=false)
        {
            float step=Min(dt,.15f);
            if(tool==Tool.None)
            {
                if(battery!=null) battery.Show(cell,false);
                else FreightCase.Condition(Root,freight);
                crowd.Hold(peer,new(){Hang=battery!=null?.16f:.22f,Rotation=Quaternion.Euler(0,battery!=null?-90:90,0)});
                return;
            }
            if(lamp) game.Tools.SetLamp(lamp,light);
            if(claw!=null)
            {
                tuck=CrewSuit.Fold(tuck,fold,behind,step);
                lift=step==0?1:MoveTowards(lift,1,step/.18f);
                claw.Rig.Fit(fit);
                claw.Tick((HeldTools.ClawMode)mode,step);
            }
            crowd.Hold(peer,new(){Scoped=scoped,Tuck=tuck,Lift=claw==null?1:lift});
        }

        internal void Place(Vector3 wrist,Quaternion turn,Vector3 chest,Quaternion torso)
        {
            Root.SetPositionAndRotation(wrist-turn*offset,turn);
            if(claw!=null)
            {
                claw.Rig.Plumb(Matrix4x4.TRS(chest,torso,Vector3.one));
                game.Crew?.Get<CrewHose>()?.Hold(peer,claw);
            }
            else if(hose!=null) game.Crew?.Get<CrewHose>()?.Hold(peer,hose);
        }

        public void Dispose()
        {
            Root.gameObject.SetActive(false);
            if(claw!=null)
            {
                claw.Pull?.Dispose();
                claw.Pull=null;
                claw.Rig.Dispose();
            }
            hose?.Dispose();
            if(battery!=null) battery.Dispose();
            else Object.Destroy(Root.gameObject);
            Object.Destroy(glove);
        }
    }

    // A remote crew member has no local controller or input. The replicated
    // feet drive a copy of the suit, in the same coordinates as the local eye.
    public sealed class CrewSuit : System.IDisposable
    {
        static readonly Color32[] Tabs =
        {
            new(80,195,190,255), new(226,144,60,255),
            new(98,161,230,255), new(218,100,90,255)
        };
        internal static Color32 Tab(int peer) => Tabs[(uint)peer%Tabs.Length];
        readonly Transform body, walking, seatedPilot, helmet, eye;
        readonly Vector3 helmetOrigin;
        readonly Quaternion helmetBind;
        readonly SuitRig rig;
        readonly PilotSeat chair, desk;
        readonly BubbleHelmet walkingHead, seatedHead;
        readonly SuitSkin skin;
        Respiration lungs;
        LandingPose landingPose;
        SuitGait gait=new(){Phase=.5f};
        Tideline soaked;
        bool ported;
        readonly LadderLoad back=new();
        float loadStep;
        bool onRungs;
        Transform parcel;
        FuelCellBody load;
        Mesh glove;
        MeshRenderer palm;
        readonly Expedition game;
        int peer;
        Transform instruments,plantGrip;
        HeldTools.SedgeModel sedge;
        readonly Transform[] tools=new Transform[Stuff.Range];
        MoverRig mover;
        HeldTools.ClawMotion claw;
        internal HeldTools.ClawRig Claw => held==Tool.Grip && instruments.gameObject.activeInHierarchy?claw.Rig:null;
        internal HeldTools.ClawMotion Miner => Claw!=null?claw:null;
        HeldTools.OilCan can;
        internal HeldTools.OilCan Can => held==Tool.Canister?can:null;
        Tool held;
        float clawTuck, clawLift, clasp;
        Quaternion upperGrip, lowerGrip;
        CrewFrame.HandPose rim;
        LineRenderer oilStream;
        AudioClip glug;
        // A crew member outside in orbit, on the same line their own machine
        // pulls on. Only its rail and length arrive. The rest is worked out.
        internal struct Tie
        {
            internal CrewFrame.HandPose Hands;
            internal float Behind, WaveAge;
            internal bool Floating, Hauling, Gripping, Outside, HomeChair;
            internal ShipType Ship;
            internal Lifeline.Rail Rail;
            internal float Line, Gate, Tower;
            internal float? SwiftLift;
            internal Vector3 Deck;
            internal Quaternion Turn;
            // What they climb, or nothing.
            internal Rungway Rungs;
            // The real plates, when it is the ship this player is on as well.
            internal RainContact Plating;
        }
        RainContact touched;
        Lifeline line;
        HullShape hull;
        HullHands gloves;
        readonly LineHands rope=new();
        Vector3 lastPace, drift;
        float cadence;
        // Both gloves are on the line or the hull. A tool in the belt stays there.
        bool working;

        public CrewSuit(Expedition game, int peer)
        {
            this.game=game;
            this.peer=peer;
            eye=game.eyes.transform;
            body=new GameObject("Crew "+peer).transform;
            body.gameObject.SetActive(false);
            if(game.suit)
            {
                walking=Object.Instantiate(game.suit,body,false);
                walking.name="Walking suit";
                rig=new SuitRig(body,walking,game.Feet.SuitRest);
                // The local player may already have a scanner raised. Never
                // copy a hidden open glove or a zoomed first-person cuff.
                var elbow=rig.Right.Wrist.parent;
                elbow.localScale=Vector3.one;
                var sleeve=elbow.Find("Right sleeve axis");
                if(sleeve) sleeve.localScale=Vector3.one;
                palm=rig.Right.Wrist.GetComponentInChildren<MeshRenderer>(true);
                if(palm) palm.enabled=true;
                Glove.Hand.Clear(rig.Left.Wrist);
                Glove.Hand.Clear(rig.Right.Wrist);
                // Cloning from first person also copies its shadow-only helmet.
                rig.ShowHelmet(true);
                walkingHead=walking.Find("SuitHelmet")?.GetComponent<BubbleHelmet>();
            }
            if(game.pilot)
            {
                seatedPilot=Object.Instantiate(game.pilot,body,false);
                seatedPilot.name="Seated suit";
                // Only the old Pilot.fbx was authored in vessel coordinates.
                seatedPilot.localPosition=game.Model?Vector3.zero:new Vector3(0,0,-2.32f);
                if(game.Model)
                {
                    seatedPilot.localRotation=Quaternion.identity;
                    chair=new PilotSeat(game,seatedPilot);
                }
                helmet=seatedPilot.Find("PilotHelmet");
                if(helmet)
                {
                    SuitRig.SetHelmetView(helmet.GetComponent<MeshRenderer>(),true);
                    seatedHead=helmet.GetComponent<BubbleHelmet>();
                    helmetOrigin=helmet.localPosition;
                    helmetBind=helmet.localRotation;
                }
            }
            if(game.DeskPilot)
            {
                var stool=Object.Instantiate(game.DeskPilot,body,false);
                stool.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                SuitRig.SetHelmetView(stool.Find("PilotHelmet").GetComponent<MeshRenderer>(),true);
                desk=new PilotSeat(game,stool);
            }
            Mark(body,peer,worn);
            lungs=new Respiration(peer);
            skin=new SuitSkin(body);
        }

        internal static void Mark(Transform body,int peer,Outfit outfit)
        {
            var trim=new MaterialPropertyBlock();
            trim.SetColor("_BaseColor",Tab(peer));
            // SuitSurface cuts the panels of a cabin suit out of its cloth.
            MaterialPropertyBlock panels=null;
            if(outfit==Outfit.Cabin)
            {
                panels=new MaterialPropertyBlock();
                panels.SetColor("_CrewColor",Tab(peer));
            }
            foreach(var mesh in body.GetComponentsInChildren<MeshRenderer>(true))
            {
                // Match the band on the neck ring to the woven shoulder patches.
                // The pilot model uses the same materials as the walking suit.
                string tab=mesh.name switch
                {
                    "LeftArm" or "RightArm"=>"Wool",
                    BubbleHelmet.Ring=>"Orange",
                    _=>null
                };
                bool cloth=panels!=null && mesh.name is "Chest" or "LeftArm" or "RightArm" or "SuitHelmet" or "PilotHelmet";
                if(tab==null && !cloth) continue;
                var layers=mesh.sharedMaterials;
                for(int i=0;i<layers.Length;i++)
                {
                    if(!layers[i]) continue;
                    if(layers[i].name==tab) mesh.SetPropertyBlock(trim,i);
                    else if(cloth && layers[i].name=="SuitShell") mesh.SetPropertyBlock(panels,i);
                }
            }
        }

        // Hand the suit to somebody else. Building one takes far longer than a
        // frame, and in a crowd the nearest person changes all the time.
        internal void Wear(int wearer)
        {
            if(peer==wearer) return;
            Hide();
            peer=wearer;
            if(claw!=null) claw.Peer=peer;
            body.name="Crew "+peer;
            Dress(worn);
            lungs=new Respiration(peer);
            gloves=null;
            rope.Rest();
        }

        // The suit that this member has on. A copy starts in whatever the local one wears.
        Outfit worn=Outfit.Field;
        bool dressed;
        void Dress(Outfit outfit)
        {
            if(dressed && worn==outfit) { Mark(body,peer,worn); return; }
            Reclaim();
            (worn,dressed)=(outfit,true);
            distant=false;
            game.Suits?.Dress(walking,outfit);
            game.Suits?.Dress(seatedPilot,outfit);
            if(desk!=null) game.Suits?.Dress(desk.body,outfit);
            game.Suits?.Hands(body,outfit);
            Mark(body,peer,worn);
        }

        // Change only the meshes. The rig still solves every joint, including
        // the wrists that drive grips and the boots that meet the rungs.
        readonly System.Collections.Generic.List<(MeshFilter filter,Mesh fine,Mesh coarse)> parts=new();
        bool distant;
        void Detail()
        {
            if(!walking || worn!=Outfit.Field || game.Throng?.Ready(Throng.People)!=true) return;
            float range=(body.position+body.up-eye.position).magnitude;
            bool reduce=Throng.Focus(game.eyes)<range*Throng.FineSuit*(distant?Throng.EnterFine:Throng.Retain);
            if(reduce==distant) return;
            if(parts.Count==0)
            {
                var figure=game.Throng.Figure(Throng.People);
                foreach(var filter in walking.GetComponentsInChildren<MeshFilter>(true))
                {
                    var fine=filter.sharedMesh;
                    if(fine && figure.Reduced(fine) is Mesh coarse) parts.Add((filter,fine,coarse));
                }
            }
            foreach(var part in parts) part.filter.sharedMesh=reduce?part.coarse:part.fine;
            distant=reduce;
        }

        // The crowd draws this suit in a few calls for everybody, from the joints
        // of the rig. What the hands hold stays an object of its own. Call it
        // after the last thing that moves a limb, and every frame.
        readonly Transform[][] joints=new Transform[3][];
        readonly MeshRenderer[][] cloth=new MeshRenderer[3][];
        readonly PilotBody[] men=new PilotBody[3];
        readonly Renderer[] grips=new Renderer[4];
        Renderer toolHand;
        int given=-1; // the figure that the crowd draws now: walking, in a seat, at a desk
        float sealing=1;
        bool exposed, faced;
        internal void Give(Throng crowd,bool wanted)
        {
            int figure=!Shown || worn==Outfit.None?-1:
                walking && walking.gameObject.activeSelf?0:
                seatedPilot && seatedPilot.gameObject.activeSelf?1:desk!=null && desk.body.gameObject.activeSelf?2:-1;
            // Moved in one piece, so every joint is where the crowd has it.
            bool kept=eased && wanted && figure>=0 && given==figure;
            uint away=0;
            if(wanted && figure>=0 && !kept)
            {
                if(cloth[figure]==null) Sort(figure,figure==0?walking:figure==1?seatedPilot:desk.body);
                for(int k=SuitPose.Glove;k<SuitPose.Glove+2;k++)
                {
                    var glove=joints[figure][k];
                    if(glove && (!glove.GetComponent<MeshRenderer>().enabled || Glove.Hand.Busy(glove.parent))) away|=1u<<k;
                }
            }
            // The crowd has one plain colour for skin. Keep the painted face as long
            // as somebody can see its eyes, which is about 14 m without a scope.
            bool own=worn==Outfit.Clothes;
            if(!kept) faced=wanted && figure>=0 && (own || worn==Outfit.Cabin || sealing<1) &&
                Throng.Focus(game.eyes)>(body.position+body.up*1.5f-eye.position).magnitude*60*(faced?Throng.Retain:Throng.EnterFine);
            if(faced) away|=1u<<(own?SuitPose.Helmet:SuitPose.Face);
            bool taken=wanted && figure>=0 && (kept || System.Array.TrueForAll(joints[figure],j=>j)) &&
                crowd.Rig(peer,body,joints[figure],away,gait,lungs.Swell,sealing,exposed,worn,kept);
            if(given>=0 && (!taken || given!=figure)) Reclaim();
            if(!taken) return;
            given=figure;
            DrawHands(figure,crowd);
            if(kept) return;
            // A hand that lets go shows its glove again, so ask each time.
            foreach(var part in cloth[figure])
            {
                bool off=!faced || part.name!=BubbleHelmet.Face;
                if(part.forceRenderingOff!=off) part.forceRenderingOff=off;
            }
            // In everyday clothes the hand at work is his own.
            Lend(figure,true,faced,(away>>SuitPose.Glove&1)!=0,(away>>SuitPose.Glove&2)!=0);
        }

        void Sort(int figure,Transform suit)
        {
            if(figure>0)
            {
                grips[2*figure-2]=suit.Find("Left grip")?.GetComponent<MeshRenderer>();
                grips[2*figure-1]=suit.Find("Right grip")?.GetComponent<MeshRenderer>();
            }
            cloth[figure]=System.Array.FindAll(suit.GetComponentsInChildren<MeshRenderer>(true),part=>Throng.Bone(part.name)>=0);
            var on=joints[figure]=new Transform[SuitPose.Bones];
            foreach(var part in cloth[figure])
                if(part.name!=BubbleHelmet.Ring) on[Throng.Bone(part.name)]=part.transform;
        }

        void Lend(int figure,bool lent,bool face=false,bool left=false,bool right=false)
        {
            if(!men[figure]) men[figure]=(figure==0?walking:figure==1?seatedPilot:desk.body).GetComponentInChildren<PilotBody>(true);
            if(men[figure]) men[figure].Lend(lent,face,left,right);
        }

        void DrawHands(int figure,Throng crowd)
        {
            // The crowd glove uses the field suit's paints. Other outfits keep their own hands.
            if(worn!=Outfit.Field) return;
            void GiveHand(Renderer part,bool left,Glove.Hand moving=null)
            {
                if(!part) return;
                bool taken=crowd!=null && crowd.Hand(part,left,moving);
                if(part.forceRenderingOff!=taken) part.forceRenderingOff=taken;
            }
            if(figure==0)
            {
                GiveHand(toolHand,false);
                if(rig.Left.Working is {} left) GiveHand(left.skin,true,left);
                if(rig.Right.Working is {} right) GiveHand(right.skin,false,right);
            }
            else
            {
                GiveHand(grips[2*figure-2],true);
                GiveHand(grips[2*figure-1],false);
            }
        }

        void Reclaim()
        {
            if(given<0) return;
            Lend(given,false);
            foreach(var part in cloth[given])
                if(part) part.forceRenderingOff=Throng.Bone(part.name)/2==SuitPose.Glove/2 && Glove.Hand.Busy(part.transform.parent);
            DrawHands(given,null);
            given=-1;
        }

        // Take over a stride that the crowd has kept.
        internal (float tuck,float lift) Raise => (clawTuck,clawLift);
        internal void Adopt(in SuitGait stride,(float tuck,float lift) raise=default)
        {
            (clawTuck,clawLift)=raise;
            gait=stride;
            inherited=true;
        }
        internal SuitGait Stride => gait;
        bool inherited;

        internal Transform VisibleHelmet => walkingHead && walkingHead.gameObject.activeInHierarchy ? walkingHead.transform :
            helmet && helmet.gameObject.activeInHierarchy ? helmet : null;

        internal bool Shown => body && body.gameObject.activeSelf;

        internal static float Fold(float tuck,float notch,float behind,float step)
        {
            // The wearer scales the tool almost to zero. At half reach
            // the full-size claw already needs to be alongside the suit.
            float fold=Clamp01(notch/7f);
            // A moving pilot can send several notches at once. Ease the fold
            // only as far as the drawn feet still trail the reported ones.
            // Leave at least 6 cm of extra room per delayed notch, at most two.
            float spare=Min(2,behind/.06f);
            float minimum=Clamp01((notch-spare)/7f);
            return step==0 ? fold : Max(minimum,MoveTowards(tuck,fold,step*10));
        }

        // Between two solves the body carries its joints, the tool in the hand and
        // the mouth of that tool along. False when the pose itself has to change:
        // an arm on its way, a hand on an edge, a can that pours, a turn of the
        // heels or a tool that swings to another aim.
        bool eased;
        float aimed;
        Quaternion solvedHeading=Quaternion.identity;
        internal bool Ease(Vector3 feet,Quaternion facing,float pitch)
        {
            if(!Shown || !walking || !walking.gameObject.activeSelf || held==Tool.Canister || clasp>0 ||
                clawLift is >0 and <1 || back.Swing is >0 and <1 ||
                Abs(pitch-aimed)>3 || Quaternion.Angle(facing,solvedHeading)>3) return false;
            body.SetPositionAndRotation(feet,facing);
            return eased=true;
        }

        internal const float WaveSeconds=1.5f;

        void Wave(float age)
        {
            // Lift the upper arm out beside the head, then rock the open
            // palm twice. Press takes the normal of the surface facing us.
            float lift=SmoothStep(0,1,Min(age,WaveSeconds-age)/.35f);
            float swing=Sin(4*PI*Clamp01((age-.35f)/.8f));
            var fingers=body.TransformDirection(Quaternion.AngleAxis(22*swing,Vector3.forward)*Vector3.up);
            var palmAt=body.TransformPoint(.41f-.075f*swing,1.89f-.40f*gait.Stance,.16f);
            rig.Press(false,palmAt,-body.forward,fingers,lift);
        }

        public void Show(Vector3 feet, Quaternion facing, float pitch, Vector3 velocity,
            bool seated, bool crouched, float dt, Vector3 seat=default, bool externalDeck=false, bool outside=false, float shut=1) =>
            Show(feet,facing,pitch,velocity,seated,crouched,dt,seat,externalDeck,default,outside,shut);

        internal void Show(Vector3 feet, Quaternion facing, float pitch, Vector3 velocity,
            bool seated, bool crouched, float dt, Vector3 seat, bool externalDeck, in Tie tie, bool outside, float shut, Quaternion? floorFacing=null, in CrewTouch.Reach touch=default)
        {
            if(!body) return;
            (eased,aimed,solvedHeading)=(false,pitch,facing);
            var outfit=game.Crew?.Get<CrewGear>()?.Worn(peer)??Outfit.Field;
            if(!dressed || worn!=outfit) Dress(outfit);
            if(tie.Rungs!=null) facing=tie.Turn*tie.Rungs.Facing;
            body.SetPositionAndRotation(feet,facing);
            // Two players can occupy the same patch of deck. Keep the local
            // camera outside the helmet lining, including just after boarding.
            var view=body.InverseTransformPoint(eye.position);
            float crown=seated?1.32f:crouched?1.11f:1.60f;
            view.y-=Clamp(view.y,.28f,crown);
            if(view.sqrMagnitude<.27f*.27f) { Hide(); return; }

            bool snap=!body.gameObject.activeSelf || (walking && walking.gameObject.activeSelf==seated);
            if(walking && walking.gameObject.activeSelf==seated) walking.gameObject.SetActive(!seated);
            bool atDesk=seated && desk!=null && (tie.HomeChair || PilotSeat.AtDesk(seat));
            if(desk!=null && desk.body.gameObject.activeSelf!=atDesk) desk.body.gameObject.SetActive(atDesk);
            if(seatedPilot && seatedPilot.gameObject.activeSelf!=(seated && !atDesk)) seatedPilot.gameObject.SetActive(seated && !atDesk);
            if(!seated && given<0) Detail();
            if(!body.gameObject.activeSelf) body.gameObject.SetActive(true);
            float step=Clamp(dt,0,.15f);
            loadStep=step;
            clawTuck=Fold(clawTuck,tie.Hands.Tuck,tie.Behind,snap && !inherited?0:step);
            if(snap || seated || tie.Floating || tie.Rungs!=null || !outside) clasp=0;
            if(snap && !inherited || seated || tie.Floating || tie.Rungs!=null || touch.Raised>0 && held!=Tool.Grip) clawLift=0;
            onRungs=tie.Rungs!=null;
            // Nothing extra is sent. The pace of the replicated feet sets the
            // effort, and the peer's own air supply moves the visor.
            (sealing,exposed)=(shut,outside && !game.InOrbit);
            lungs.Step(step,seated?0:Pow(velocity.magnitude/Footing.GroundSprint,1.5f),.6f*shut);
            // The water around these feet is the same for everyone who asks.
            float water=outside && !seated ? game.Waters.Depth(feet) : 0;
            soaked.Follow(water,step);
            float wet=water>1.6f ? 1 : game.Waters.Eye>.06f ? 0 : game.Visor.Wetness;
            skin.Show(lungs,outside?wet:0,outside && !game.InOrbit,shut,soaked.Height,outside && !seated ? game.weather.Snow?.Suit ?? 0 : 0);
            if(water>0)
            {
                game.Waters.Wade(feet,body.up,velocity,step);
                if(water>1.6f) game.Waters.Breathe(body.TransformPoint(.19f,1.42f,-.05f),lungs.Flow,step);
            }
            if(!Outfits.Suited(worn) && water<crown)
                skin.Exhale(game,lungs,velocity,outside,step);
            working=tie.Hauling || tie.Gripping;
            if(snap || seated || tie.Floating || tie.Rungs!=null || water>.9f) landingPose=default;
            if(tie.Floating && !seated)
            {
                if(snap) (lastPace,drift)=(velocity,Vector3.zero);
                inherited=false;
                // On the deck again they stand, whatever they did before.
                gait=new(){Phase=.5f,Airborne=1};
                if(walkingHead) walkingHead.Look(0);
                if(walking) Adrift(velocity,step,tie);
                return;
            }
            var travel=body.InverseTransformDirection(velocity);
            bool grounded=seated || Abs(travel.y)<.45f || Physics.Raycast(feet+body.up*.08f,-body.up,.18f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            // Somebody who steps out of the crowd arrives in mid-stride.
            if(snap && !seated && inherited) snap=false;
            inherited=false;
            gait.Step(seated?Vector3.zero:travel,floorFacing??facing,grounded,crouched,pitch,
                outside && !game.InOrbit?Heliopause.Legs.Lope(Orbit.GravityAt(game.Altitude)):1,snap,step,water>.9f && !grounded);
            if(seated)
            {
                var ship=tie.Ship??Fleet.Active;
                var rig=atDesk?desk:chair;
                if(tie.HomeChair && rig!=null)
                {
                    rig.AtHome(feet,facing,true);
                    return;
                }
                // AtHome lowered this clone to the cloth. Ship seats use its origin.
                if(rig!=null) rig.body.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                if(atDesk)
                {
                    desk.Pose(seat,ship,externalDeck);
                    return;
                }
                chair?.Pose(seat,ship,externalDeck,tie.SwiftLift);
                if(helmet)
                {
                    helmet.localPosition=helmetOrigin;
                    helmet.localRotation=helmetBind;
                    var neck=chair!=null?PilotSeat.Neck:new Vector3(0,1.15f,-.042f);
                    float glance=SuitGait.Nod(gait.Look);
                    helmet.RotateAround(body.TransformPoint(neck),body.right,glance*SuitRig.NeckGive);
                    if(seatedHead) seatedHead.Look(glance);
                }
                return;
            }
            if(!walking) return;
            Vector3 direction=gait.Direction, bow=default, touchPalm=default, fingers=default;
            float weight=SmoothStep(0,1,gait.Weight);
            // Each change of feet in the shallows throws up its own water.
            bool stepped=grounded && gait.Weight>0 && (gait.Phase<1)!=ported;
            var sole=ported?rig.Right:rig.Left;
            if(stepped && water is >.02f and <.7f) game.Waters.Splash(sole.Sole,velocity,.45f+.42f*Min(5,velocity.magnitude),.10f);
            else if(stepped && water<=.02f && soaked.Height>0) game.Waters.Drip(sole.Sole,soaked.Height);
            ported=gait.Phase<1;
            gait.Glance(out float lean,out float nod);
            // The rungs dictate the whole lean while climbing.
            if(tie.Rungs!=null) nod=SuitGait.Nod(gait.Look);
            if(walkingHead) walkingHead.Look(nod);
            rig.Left.RemoteTurn=gait.Boot(-1);
            rig.Right.RemoteTurn=gait.Boot(1);
            float turn=0, stance=gait.Stance;
            float reach=tie.Rungs==null ? Bow(touch,grounded ? 1-weight : 0,out bow,ref lean,ref stance,out turn,out touchPalm,out fingers) : 0;
            float tuck=landingPose.Tick(grounded,travel.y,step);
            rig.Pose(gait.Phase,direction,gait.Length,weight,SuitRig.Sway(gait.Phase,direction,weight),stance,gait.Airborne,
                grounded,0,nod,breath:lungs.Swell,lean:lean,bow:bow,turn:turn,tuck:tuck,
                handsFree:tie.WaveAge<=0 && !working && tie.Rungs==null && touch.Raised==0 && held==Tool.None && palm && palm.enabled);
            Tether(step,tie);
            // The wearer's 120 ms catch can arrive in just two samples.
            // Keep the lip fixed through release and lift the fingers clear
            // of the vertical face on the way to the top.
            if(tie.Rungs==null && outside && (tie.Hands.Clasp!=0 || clasp>0))
            {
                if(tie.Hands.Clasp!=0) rim=tie.Hands;
                float weightWanted=tie.Hands.Clasp/15f;
                clasp=snap || step==0 ? weightWanted : MoveTowards(clasp,weightWanted,step/.12f);
            }
            if(clasp>0)
            {
                var grip=rim.Palm;
                var centre=rim.Centre+grip*new Vector3(0,.13f,-.27f)*(4*clasp*(1-clasp));
                rig.Hold(centre,grip*Vector3.up,grip*Vector3.forward,Footing.Apart,clasp);
                working=true;
                return;
            }
            if(tie.WaveAge>0) Wave(tie.WaveAge);
            else if(reach>0) rig.Press(touch.Left,touchPalm,touch.Outward,fingers,reach);
            if(tie.Rungs is not { } rungs) return;
            // Their boots tell how far up they are, and with that where every limb is.
            float up=rungs.Find((Quaternion.Inverse(tie.Turn)*(feet-tie.Deck)).y);
            var (left,right,_)=rungs.Boots(up);
            var (a,b)=rungs.Hands(up);
            rig.Climb(tie.Deck,tie.Turn,left,right,a,b,1,1,rungs.Lean(up),rungs.Splay,lungs.Swell);
            rig.Look(nod);
            working=true;
        }

        // What the arm is short of, the hips, the back and the shoulder give, and for
        // a low drawer the knees. Step only for what is still missing.
        // Nobody reaches behind himself, nor across a room.
        float Bow(in CrewTouch.Reach touch,float planted,out Vector3 hips,ref float lean,ref float stance,out float turn,out Vector3 palm,out Vector3 fingers)
        {
            hips=palm=fingers=default;
            turn=0;
            if(!(touch.Raised>0)) return 0;
            // Fingers up on a wall, ahead on a desk. They lie on the plate, not the palm.
            fingers=Abs(Vector3.Dot(touch.Outward,body.up))>.8f ? body.forward : body.up;
            fingers=Vector3.ProjectOnPlane(fingers,touch.Outward).normalized;
            // The heel of the hand is thicker than the pads and stays out of the glass.
            // On the way it keeps off, or a turning fingertip dips through.
            palm=touch.At-fingers*.07f+touch.Outward*.010f;
            float side=touch.Left?-1:1, upright=lean;
            var to=body.InverseTransformPoint(SuitRig.Limb.Joint(palm,touch.Outward,fingers));
            palm+=touch.Outward*(.2f*(1-touch.Raised));
            Vector3 Hip(float bent) => rig.Hips+new Vector3(0,-.405f,-.095f)*SmoothStep(0,1,bent);
            var hip=Hip(stance);
            var ahead=new Vector3(to.x-hip.x,0,to.z-hip.z).normalized;
            float Lack(float t,float bent,float stride=0) => (to-Hip(bent)-ahead*(.22f*t+stride)-Quaternion.Euler(27*SmoothStep(0,1,bent)+upright+32*t,-25*side*t,0)*new Vector3(side*.224f,.468f,-.008f)).magnitude-rig.Right.Span;
            // When no step is needed, follow the palm through its approach.
            if(Lack(1,stance)<=0 || Lack(1,1)<=0)
            {
                to=body.InverseTransformPoint(SuitRig.Limb.Joint(palm,touch.Outward,fingers));
                ahead=new Vector3(to.x-hip.x,0,to.z-hip.z).normalized;
            }
            float raised=touch.Raised*SmoothStep(0,1,(to.z-hip.z)/.15f)*SmoothStep(0,1,(2.2f-(to-hip).magnitude)/.3f);
            // As little as lets the arm get there, the knees last and only if they help.
            float knees=stance, step=.5f;
            if(Lack(1,stance)>0 && Lack(1,1)<Lack(1,stance))
            {
                knees=1;
                for(float cut=(1-stance)*.5f;cut>.004f;cut*=.5f) if(Lack(1,knees-cut)<=0) knees-=cut;
            }
            float give=1;
            for(int i=0;i<8;i++,step*=.5f) give=Lack(give-step,knees)>0 ? give : give-step;
            // Plan against the final contact so the leading boot stays put while
            // the hand settles. The other sole stays under the trailing leg.
            float stride=0;
            if(planted>0 && Lack(1,knees)>0)
            {
                stride=TouchHand.Step;
                for(float cut=stride*.5f;cut>.001f;cut*=.5f) if(Lack(1,knees,stride-cut)<=0) stride-=cut;
                stride*=planted;
                var lead=touch.Left ? rig.Left : rig.Right;
                float progress=SmoothStep(0,1,raised/.9f);
                lead.RemoteTurn.Step=ahead*(stride*progress);
                lead.RemoteTurn.Lift+=Min(.055f,stride*.2f)*Sin(PI*progress);
            }
            stance=Lerp(stance,knees,raised);
            give*=raised;
            hips=ahead*(.22f*give+stride*raised);
            lean+=32*give;
            turn=-25*side*give;
            return raised;
        }

        void Adrift(Vector3 velocity,float step,in Tie tie)
        {
            var pull=step>0?Vector3.ClampMagnitude((velocity-lastPace)/step,3):Vector3.zero;
            lastPace=velocity;
            drift=Vector3.Lerp(drift,body.InverseTransformDirection(pull),1-Exp(-4*step));
            // A climb covers about two thirds of a metre with every pair of hands.
            cadence=Repeat(cadence+step*(tie.Hauling?.79f:tie.Gripping?velocity.magnitude*1.5f:0),1);
            rig.Float(drift,cadence,0,lungs.Swell,rope.Twist,rope.Heel);
            Tether(step,tie);
        }

        // Off the hull the plates may sleep again, unless this player holds them too.
        void LetGo()
        {
            if(touched && game.Walk?.Floating!=true) touched.Rest();
            touched=null;
        }

        void Tether(float step,in Tie tie)
        {
            if(!tie.Gripping) LetGo();
            if(tie.Rail==Lifeline.Rail.None) { line?.Unclip(); rope.Rest(); rig.Bare(); return; }
            line??=new Lifeline(null);
            hull??=new HullShape();
            line.Place(tie.Deck,tie.Turn);
            line.Ship=tie.Ship;
            hull.Fit(tie.Ship,tie.Gate,tie.Tower);
            // Everything about the line is in the deck it hangs from.
            var back=Quaternion.Inverse(tie.Turn);
            var wear=back*body.rotation;
            var waist=back*(body.position+body.up-tie.Deck);
            // As on their own machine, the hull only counts for someone clear of the door.
            var skin=tie.Floating && tie.Outside ? hull : null;
            if(line.On!=tie.Rail)
            {
                if(skin!=null) line.Trail(tie.Rail,skin,waist);
                else line.Clip(tie.Rail,waist);
            }
            line.Wrap(skin,waist);
            line.Follow(Max(line.Way+.002f,tie.Line));
            var spool=back*(rig.Buckle-tie.Deck);
            var end=line.Fairlead(spool,wear,step);
            if(tie.Floating)
            {
                var to=line.Last-waist;
                rope.Tick(line.Last,line.Beyond,waist,wear,Max(0,Vector3.Dot(back*lastPace,to.normalized)),
                    tie.Hauling && Vector3.Dot(wear*Vector3.forward,to)>-.1f*to.magnitude,step);
            }
            else { rope.Rest(); rig.Bare(); }
            float hold=SmoothStep(0,1,rope.Weight);
            if(hold>0)
            {
                rope.Lay(rig,tie.Deck,tie.Turn,wear);
                end=Vector3.Lerp(end,rope.Front,hold);
            }
            else if(tie.Floating)
            {
                var way=back*lastPace;
                gloves??=new HullHands();
                if(tie.Plating) tie.Plating.Cook();
                if(tie.Gripping) touched=tie.Plating;
                gloves.Tick(hull,tie.Plating,waist,wear,way.sqrMagnitude<.04f?Vector3.zero:way.normalized,cadence,tie.Gripping,step);
                gloves.Lay(rig,tie.Deck,tie.Turn,wear);
            }
            line.Swing(skin,end,tie.Floating?Vector3.zero:Vector3.down*9.81f,step,hold,rope);
            line.Draw(end,spool,wear,Vector3.up,game.eyes);
        }

        internal bool Legs(out Vector3 feet,out Vector3 left,out Vector3 leftKnee,out Vector3 right,
            out Vector3 rightKnee,out Vector3 forward)
        {
            feet=left=leftKnee=right=rightKnee=forward=default;
            if(!body || !walking || !walking.gameObject.activeInHierarchy || rig==null) return false;
            feet=body.position;
            left=rig.Left.Sole;
            leftKnee=rig.Left.Knee;
            right=rig.Right.Sole;
            rightKnee=rig.Right.Knee;
            forward=body.forward;
            return true;
        }

        // The Soil Hose, while it is in this hand.
        internal MoverRig Hose => held==Tool.Mover && instruments && instruments.gameObject.activeInHierarchy?mover:null;

        internal static (FloraField field,CrewPlants.Change plug) SedgeFor(Expedition game,int peer)
        {
            if(game.weather.TryGetComponent<FloraField>(out var field) && (field.CarriedSedge(peer,out var plug) || field.CarryingPair(peer)))
                return (field,plug);
            return default;
        }

        internal void CarryLoad(Shipment job,FuelCell cell,bool strapped,Tool equipped=Tool.None,
            (FloraField field,CrewPlants.Change plug) plant=default)
        {
            if(strapped && back.Swing==0)
            {
                var item=job!=null ? parcel : cell!=null ? load?.Root : Inventory.NeedsStrap(held) ? instruments : null;
                back.From(rig?.Spine,item && item.gameObject.activeSelf ? item : null);
            }
            if(!walking || !walking.gameObject.activeSelf) back.Reset();
            else strapped|=back.Show(game,rig,job,cell,equipped,strapped,loadStep,strapped && onRungs);
            working|=strapped;
            Carry(strapped?null:job);
            Haul(strapped?null:cell);
            if(!plant.field || working || job!=null || cell!=null || held!=Tool.None || !palm || !walking.gameObject.activeInHierarchy)
            {
                if(plantGrip && plantGrip.gameObject.activeSelf) plantGrip.gameObject.SetActive(false);
                return;
            }
            if(!plantGrip)
            {
                if(!glove) glove=ToolGrip.MakeGlove();
                plantGrip=ToolGrip.Attach("Sedge grip",body,glove,palm.sharedMaterials).transform;
                sedge=new HeldTools.SedgeModel(plantGrip,plant.field);
            }
            palm.enabled=false;
            plantGrip.gameObject.SetActive(true);
            PlaceGrip(plantGrip,body.TransformPoint(new Vector3(.21f,1.26f-gait.Stance*.47f,.46f)),
                body.rotation*HeldTools.SedgeModel.Hold(plant.plug.loose),false);
            plantGrip.GetComponent<MeshFilter>().sharedMesh=plant.plug.loose?sedge.Cupped:glove;
            sedge.Show(plant.field,plant.plug);
        }

        internal void Carry(Shipment job)
        {
            if(!palm) return;
            var state=game.Crew?.Get<CrewGear>()?.For(peer)??default;
            bool control=game.Crew?.Get<CrewCrane>()?.Holds(peer)==true;
            bool free=job==null && !working && walking.gameObject.activeInHierarchy;
            var item=free ? control ? CraneRemote.Held : state.Held : Tool.None;
            if(!free || item!=Tool.None && item!=Tool.Grip) clawLift=0;
            if(item==Tool.Grip || clawLift>0) ClawArm(item,state.Scoped,item==Tool.Grip?state.Mode:default,state.Fit);
            else Hold(item,!control && state.Scoped);
            if(held==Tool.Lamp && state[state.Selected]==Tool.Lamp)
                game.Tools.SetLamp(tools[(int)held].GetComponentInChildren<Light>(),state.Pack[state.Selected].LampOn);
            if(job==null)
            {
                if(parcel && parcel.gameObject.activeSelf) parcel.gameObject.SetActive(false);
                palm.enabled=held==Tool.None;
                return;
            }
            if(!parcel)
            {
                parcel=FreightCase.Build(body);
                if(!glove) glove=ToolGrip.MakeGlove();
                var grip=ToolGrip.Attach("Cargo grip",parcel,glove,palm.sharedMaterials);
                grip.transform.SetLocalPositionAndRotation(FreightCase.Handle,FreightCase.Glove);
            }
            palm.enabled=false;
            if(!parcel.gameObject.activeSelf) parcel.gameObject.SetActive(true);
            FreightCase.Condition(parcel,job);
            // Carry the long axis fore and aft. Let the loaded arm swing a
            // fraction of its normal arc and lock the cuff to the actual grip.
            var wrist=rig.Right.Wrist;
            var shoulder=wrist.parent.parent;
            shoulder.rotation=Quaternion.Slerp(body.rotation,shoulder.rotation,.22f);
            var rotation=body.rotation*Quaternion.Euler(0,90,0);
            var offset=FreightCase.Handle+FreightCase.Glove*ToolGrip.Cuff;
            parcel.SetPositionAndRotation(wrist.position-rotation*offset,rotation);
        }

        // The same hanging grip as a freight case, with the window outboard.
        internal void Haul(FuelCell cell)
        {
            if(load!=null) load.Visible=cell!=null;
            if(!palm || cell==null) return;
            if(load==null)
            {
                load=new FuelCellBody(game.Cells,body);
                load.Pose(FuelCellKit.Raised,0);
                if(!glove) glove=ToolGrip.MakeGlove();
                var grip=ToolGrip.Attach("Cell grip",load.Root,glove,palm.sharedMaterials);
                grip.transform.SetLocalPositionAndRotation(FuelCellKit.Handle,FreightCase.Glove);
            }
            Hold(Tool.None,false);
            palm.enabled=false;
            var wrist=rig.Right.Wrist;
            var shoulder=wrist.parent.parent;
            shoulder.rotation=Quaternion.Slerp(body.rotation,shoulder.rotation,.16f);
            var rotation=body.rotation*Quaternion.Euler(0,-90,0);
            var offset=FuelCellKit.Handle+FreightCase.Glove*ToolGrip.Cuff;
            load.Root.SetPositionAndRotation(wrist.position-rotation*offset,rotation);
            load.Show(cell,false);
        }

        // As in ToolGrip.Instrument, turn the joints, then attach the
        // handle to the wrist. On stow only the empty arm finishes the arc.
        void ClawArm(Tool item,bool scoped,GripMode mode,ClawFit fit)
        {
            var wrist=rig.Right.Wrist;
            var elbow=wrist.parent;
            var shoulder=elbow.parent;
            var upper=shoulder.localRotation;
            var lower=elbow.localRotation;
            Hold(item,scoped,mode,fit);
            bool taking=item==Tool.Grip;
            float goal=taking ? 1 : 0;
            clawLift=loadStep==0 ? goal : MoveTowards(clawLift,goal,loadStep/.18f);
            if(taking)
            {
                upperGrip=shoulder.localRotation;
                lowerGrip=elbow.localRotation;
            }
            if(clawLift<=0 || clawLift>=1) return;
            float t=SmoothStep(0,1,clawLift);
            shoulder.localRotation=Quaternion.Slerp(upper,upperGrip,t);
            elbow.localRotation=Quaternion.Slerp(lower,lowerGrip,t);
            if(!taking) return;
            var down=body.rotation*Quaternion.Euler(65,90,0);
            var turn=Quaternion.Slerp(down,instruments.rotation,t);
            instruments.SetPositionAndRotation(wrist.position-turn*ToolGrip.Cuff,turn);
            claw.Rig.Plumb(rig.Spine);
        }

        internal void Hold(Tool item,bool scoped,GripMode mode=default,ClawFit fit=ClawFit.Original)
        {
            if(item!=held)
            {
                Can?.Stow();
                if(held!=Tool.None) tools[(int)held].gameObject.SetActive(false);
                held=item;
                palm.enabled=item==Tool.None;
                if(!instruments)
                {
                    if(!glove) glove=ToolGrip.MakeGlove();
                    toolHand=ToolGrip.Attach("Tool grip",body,glove,palm.sharedMaterials);
                    instruments=toolHand.transform;
                }
                instruments.gameObject.SetActive(item!=Tool.None);
                if(item!=Tool.None)
                {
                    ref var model=ref tools[(int)item];
                    if(!model && item==Tool.Grip)
                    {
                        claw=game.Tools.Remote(mode,instruments);
                        claw.Peer=peer;
                        model=claw.Rig.Root;
                    }
                    if(!model) model=item==CraneRemote.Held?CraneRemote.Copy(instruments):game.Tools.Remote(item,instruments);
                    if(item==Tool.Canister) can??=new HeldTools.OilCan(game.Tools,model);
                    if(item==Tool.Mover) mover??=new MoverRig(game,model);
                    model.gameObject.SetActive(true);
                }
            }
            if(item==Tool.None) return;
            if(item==Tool.Canister)
            {
                // Twenty kilograms hang from a straight arm, flat side along the leg.
                var hanging=rig.Right.Wrist;
                var arm=hanging.parent.parent;
                arm.rotation=Quaternion.Slerp(body.rotation,arm.rotation,.18f);
                var hold=body.rotation*Quaternion.Euler(0,-90,0)*HeldTools.OilCan.Glove;
                var drill=game.Cutter.Tripod;
                float remaining=drill?.Remaining(peer)??0;
                if(oilStream) oilStream.enabled=false;
                var rest=hanging.position-hold*ToolGrip.Cuff;
                bool near=remaining>0 && Vector3.Distance(body.position,drill.Lip)<=2.6f;
                bool flowing=near && remaining>=.25f && remaining<=.75f;
                if(!near)
                {
                    instruments.SetPositionAndRotation(rest,hold);
                    return;
                }
                var up=body.up;
                var turn=body.rotation*Quaternion.Euler(0,32,112);
                var mouth=drill.Lip+up*.175f-Vector3.ProjectOnPlane(turn*Vector3.up,up)*.11f;
                float reach=SmoothStep(0,1,Min(remaining,1-remaining)*4);
                PlaceGrip(instruments,Vector3.Lerp(rest,mouth-turn*HeldTools.OilCan.Filler,reach),
                    Quaternion.Slerp(hold,turn*HeldTools.OilCan.Glove,reach),true);
                if(flowing)
                {
                    var can=tools[(int)item];
                    game.Tools.FlowOil(ref oilStream,can,can.TransformPoint(HeldTools.OilCan.Filler),drill.Lip,up);
                    float distance=Vector3.Distance(game.eyes.transform.position,drill.Lip);
                    if(distance<10 && game.sounds)
                    {
                        if(!glug) glug=Resources.Load<AudioClip>("Ship/RigOil");
                        float gain=.42f*game.Settings.nature*game.sounds.Others*Mathf.InverseLerp(10,6,distance);
                        game.sounds.Nearby.Offer(game,CrewVoices.Kind.Oil,this,drill.Lip,glug,gain/Mathf.Max(1,distance));
                    }
                }
                return;
            }
            // Align the optic to the eye or the reader below the sightline.
            // Preserve both arm lengths without first-person FOV scaling.
            var rotation=body.rotation*Quaternion.Euler(gait.Look,0,0);
            var eyePosition=body.TransformPoint(new Vector3(.042f,1.59f-gait.Stance*.47f,.095f));
            var grip=eyePosition+rotation*(scoped?new Vector3(0,-.115f,.19f):new Vector3(.16f,-.32f,.38f));
            // Swing wide of the sleeve before folding back. Turning straight
            // down would push the raised nose towards the wall.
            if(item==Tool.Grip && clawTuck>0)
            {
                float t=clawTuck;
                grip=Vector3.Lerp(grip,body.TransformPoint(.50f,1.20f-gait.Stance*.47f,.06f),t)
                    +body.right*(.20f*t*(1-t));
                rotation=body.rotation*Quaternion.Euler(Lerp(gait.Look,55,t),90*t,0);
            }
            PlaceGrip(instruments,grip,rotation,scoped || item==Tool.Grip && clawTuck>0);
            if(item==Tool.Grip)
            {
                claw.Rig.Fit(fit);
                claw.Tick((HeldTools.ClawMode)mode,loadStep);
                claw.Rig.Plumb(rig.Spine);
            }
        }

        void PlaceGrip(Transform mount,Vector3 grip,Quaternion rotation,bool scoped)
        {
            var wrist=rig.Right.Wrist;
            var elbow=wrist.parent;
            var shoulder=elbow.parent;
            var upper=elbow.localPosition;
            var lower=wrist.localPosition;
            var target=grip+rotation*ToolGrip.Cuff-shoulder.position;
            // As the shoulder comes forward, leave a forearm of room for the
            // grip. Only a sight held against the eye can come closer.
            if(!scoped) target+=body.forward*Max(0,lower.magnitude-Vector3.Dot(target,body.forward));
            var axis=target.normalized;
            float reach=Clamp(target.magnitude,Abs(upper.magnitude-lower.magnitude)+.001f,
                upper.magnitude+lower.magnitude-.001f);
            var bend=Vector3.ProjectOnPlane(body.right*.7f-body.up-body.forward*.2f,axis).normalized;
            float along=(upper.sqrMagnitude-lower.sqrMagnitude+reach*reach)/(2*reach);
            var joint=axis*along+bend*Sqrt(Max(0,upper.sqrMagnitude-along*along));
            shoulder.rotation=Quaternion.FromToRotation(body.rotation*upper,joint)*body.rotation;
            elbow.rotation=Quaternion.FromToRotation(body.rotation*lower,axis*reach-joint)*body.rotation;
            mount.SetPositionAndRotation(wrist.position-rotation*ToolGrip.Cuff,rotation);
        }

        public void Hide()
        {
            Reclaim();
            claw?.Pull?.Stop();
            Can?.Stow();
            back.Reset();
            line?.Unclip();
            LetGo();
            if(body && body.gameObject.activeSelf) body.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            LetGo();
            back.Dispose();
            load?.Dispose();
            sedge?.Dispose();
            line?.Dispose();
            mover?.Dispose();
            claw?.Pull?.Dispose();
            claw?.Rig.Dispose();
            can?.Dispose();
            if(glove) Object.Destroy(glove);
            if(body) Object.Destroy(body.gameObject);
        }
    }
}
