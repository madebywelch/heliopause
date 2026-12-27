using UnityEngine;
using static UnityEngine.Mathf;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // A remote crew member has no local controller or input. The replicated
    // feet drive a copy of the suit, in the same coordinates as the local eye.
    public sealed class CrewSuit : System.IDisposable
    {
        static readonly Color32[] Tabs =
        {
            new(80,195,190,255), new(226,144,60,255),
            new(98,161,230,255), new(218,100,90,255)
        };
        readonly Transform body, walking, seatedPilot, helmet, eye;
        readonly Vector3 helmetOrigin;
        readonly Quaternion helmetBind;
        readonly SuitRig rig;
        readonly PilotSeat chair;
        readonly SuitSkin skin;
        Respiration lungs;
        float phase=.5f, gait, stride, stance, airborne, look;
        Vector3 direction;
        Transform parcel;
        FuelCellBody load;
        Mesh glove;
        MeshRenderer palm;
        readonly Expedition game;
        readonly int peer;
        Transform instruments;
        readonly Transform[] tools=new Transform[4];
        Tool held;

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
                // Cloning from first person also copies its shadow-only helmet.
                rig.ShowHelmet(true);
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
                    chair=new PilotSeat(seatedPilot);
                }
                helmet=seatedPilot.Find("PilotHelmet");
                if(helmet)
                {
                    SuitRig.SetHelmetView(helmet.GetComponent<MeshRenderer>(),true);
                    helmetOrigin=helmet.localPosition;
                    helmetBind=helmet.localRotation;
                }
            }
            Mark(body,peer);
            lungs=new Respiration(peer);
            skin=new SuitSkin(body);
        }

        internal static void Mark(Transform body,int peer)
        {
            var trim=new MaterialPropertyBlock();
            trim.SetColor("_BaseColor",Tabs[(uint)peer%Tabs.Length]);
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
                if(tab==null) continue;
                var layers=mesh.sharedMaterials;
                for(int i=0;i<layers.Length;i++)
                    if(layers[i] && layers[i].name==tab) mesh.SetPropertyBlock(trim,i);
            }
        }

        public void Show(Vector3 feet, Quaternion facing, float pitch, Vector3 velocity,
            bool seated, bool crouched, float dt, Vector3 seat=default, bool externalDeck=false)
        {
            if(!body) return;
            body.SetPositionAndRotation(feet,facing);
            // Two players can occupy the same patch of deck. Keep the local
            // camera outside the helmet lining, including just after boarding.
            var view=body.InverseTransformPoint(eye.position);
            float crown=seated?1.32f:crouched?1.11f:1.60f;
            view.y-=Clamp(view.y,.28f,crown);
            if(view.sqrMagnitude<.27f*.27f) { Hide(); return; }

            bool snap=!body.gameObject.activeSelf || (walking && walking.gameObject.activeSelf==seated);
            if(walking && walking.gameObject.activeSelf==seated) walking.gameObject.SetActive(!seated);
            if(seatedPilot && seatedPilot.gameObject.activeSelf!=seated) seatedPilot.gameObject.SetActive(seated);
            if(!body.gameObject.activeSelf) body.gameObject.SetActive(true);
            float step=Clamp(dt,0,.15f);
            float aim=Clamp(pitch,-36,41);
            look=snap?aim:Lerp(look,aim,1-Exp(-17*step));
            // Nothing extra is sent. The pace of the replicated feet sets the
            // effort, and the peer's own air supply says the helmet is sealed.
            bool exposed=game.Crew?.Get<CrewGear>()?.For(peer).OnSuit==true;
            lungs.Step(step,seated?0:Pow(velocity.magnitude/Footing.GroundSprint,1.5f),exposed?.6f:0);
            skin.Show(lungs,exposed?game.Visor.Wetness:0,exposed && !game.InOrbit);
            if(seated)
            {
                chair?.Pose(seat,externalDeck);
                if(helmet)
                {
                    helmet.localPosition=helmetOrigin;
                    helmet.localRotation=helmetBind;
                    var neck=chair!=null?PilotSeat.Neck:new Vector3(0,1.15f,-.042f);
                    helmet.RotateAround(body.TransformPoint(neck),body.right,look*SuitRig.NeckGive);
                }
                return;
            }
            if(!walking) return;
            var travel=body.InverseTransformDirection(velocity);
            bool grounded=Abs(travel.y)<.45f || Physics.Raycast(feet+body.up*.08f,-body.up,.18f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            travel.y=0;
            float speed=Min(5,travel.magnitude);
            float drive=grounded && speed>.045f?Clamp01(speed/1.12f):0;
            float low=crouched?1:0;
            if(snap)
            {
                gait=drive;
                direction=travel.normalized;
                stance=low;
                airborne=grounded?0:1;
                phase=.5f;
            }
            stance=MoveTowards(stance,low,step/.19f);
            airborne=Lerp(airborne,grounded?0:1,1-Exp(-15*step));
            if(drive>0)
            {
                if(gait==0) phase=travel.x<-.35f?1.5f:.5f;
                direction=Vector3.Lerp(direction,travel.normalized,gait==0?1:1-Exp(-13*step));
                float length=SuitRig.Stride(speed,direction);
                stride=gait==0 || snap?length:Lerp(stride,length,1-Exp(-12*step));
                phase=Repeat(phase+speed*step/stride,2);
            }
            gait=MoveTowards(gait,drive,step/(drive>gait?.155f:.265f));
            float weight=SmoothStep(0,1,gait);
            rig.Pose(phase,direction,stride,weight,SuitRig.Sway(phase,direction,weight),stance,airborne,grounded,0,look,breath:lungs.Swell);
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

        internal void Carry(Shipment job)
        {
            if(!palm) return;
            var state=game.Crew?.Get<CrewGear>()?.For(peer)??default;
            Hold(job==null && walking.gameObject.activeInHierarchy?state.Held:Tool.None,state.Scoped);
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
            FreightCase.Condition(parcel,job.Condition,job.Kind);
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

        void Hold(Tool item,bool scoped)
        {
            if(item!=held)
            {
                if(held!=Tool.None) tools[(int)held].gameObject.SetActive(false);
                held=item;
                if(!instruments)
                {
                    if(!glove) glove=ToolGrip.MakeGlove();
                    instruments=ToolGrip.Attach("Tool grip",body,glove,palm.sharedMaterials).transform;
                }
                instruments.gameObject.SetActive(item!=Tool.None);
                if(item!=Tool.None)
                {
                    ref var model=ref tools[(int)item];
                    if(!model) model=game.Tools.Remote(item,instruments);
                    model.gameObject.SetActive(true);
                }
            }
            if(item==Tool.None) return;
            // Align the optic to the eye or the reader below the sightline.
            // Preserve both arm lengths without first-person FOV scaling.
            var wrist=rig.Right.Wrist;
            var elbow=wrist.parent;
            var shoulder=elbow.parent;
            var rotation=body.rotation*Quaternion.Euler(look,0,0);
            var eyePosition=body.TransformPoint(new Vector3(.042f,1.59f-stance*.47f,.095f));
            var grip=eyePosition+rotation*(scoped?new Vector3(0,-.115f,.19f):new Vector3(.16f,-.32f,.38f));
            var upper=elbow.localPosition;
            var lower=wrist.localPosition;
            var target=grip+rotation*ToolGrip.Cuff-shoulder.position;
            var axis=target.normalized;
            float reach=Clamp(target.magnitude,Abs(upper.magnitude-lower.magnitude)+.001f,
                upper.magnitude+lower.magnitude-.001f);
            var bend=Vector3.ProjectOnPlane(body.right*.7f-body.up-body.forward*.2f,axis).normalized;
            float along=(upper.sqrMagnitude-lower.sqrMagnitude+reach*reach)/(2*reach);
            var joint=axis*along+bend*Sqrt(Max(0,upper.sqrMagnitude-along*along));
            shoulder.rotation=Quaternion.FromToRotation(body.rotation*upper,joint)*body.rotation;
            elbow.rotation=Quaternion.FromToRotation(body.rotation*lower,axis*reach-joint)*body.rotation;
            instruments.SetPositionAndRotation(wrist.position-rotation*ToolGrip.Cuff,rotation);
        }

        public void Hide()
        {
            if(body && body.gameObject.activeSelf) body.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            load?.Dispose();
            if(glove) Object.Destroy(glove);
            if(body) Object.Destroy(body.gameObject);
        }
    }
}
