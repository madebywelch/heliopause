using UnityEngine;
using static UnityEngine.Mathf;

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
        readonly Transform body, walking, seatedPilot, visor, eye;
        readonly Vector3 visorOrigin;
        readonly Quaternion visorBind;
        readonly SuitRig rig;
        readonly PilotSeat chair;
        float phase=.5f, gait, stride, stance, airborne, look;
        Vector3 direction;
        Transform parcel;
        Mesh glove;
        MeshRenderer palm;

        public CrewSuit(Expedition game, int peer)
        {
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
                var helmet=walking.Find("SuitHelmet");
                if(helmet) helmet.gameObject.SetActive(true);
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
                visor=seatedPilot.Find("PilotHelmet");
                if(visor)
                {
                    visor.gameObject.SetActive(true);
                    visorOrigin=visor.localPosition;
                    visorBind=visor.localRotation;
                }
            }
            var trim=new MaterialPropertyBlock();
            trim.SetColor("_BaseColor",Tabs[(uint)peer%Tabs.Length]);
            foreach(var mesh in body.GetComponentsInChildren<MeshRenderer>(true))
            {
                // Match the collar and ear tabs to the woven shoulder patches.
                // The pilot model uses the same materials as the walking suit.
                string tab=mesh.name switch
                {
                    "LeftArm" or "RightArm"=>"Wool",
                    "PilotHelmet" or "SuitHelmet"=>"Orange",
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
            if(seated)
            {
                chair?.Pose(seat,externalDeck);
                if(visor)
                {
                    visor.localPosition=visorOrigin;
                    visor.localRotation=visorBind;
                    var neck=chair!=null?PilotSeat.Neck:new Vector3(0,1.15f,-.042f);
                    visor.RotateAround(body.TransformPoint(neck),body.right,look*.63f);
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
            rig.Pose(phase,direction,stride,weight,SuitRig.Sway(phase,direction,weight),stance,airborne,grounded,0,look);
        }

        internal void Carry(Shipment job)
        {
            if(!palm) return;
            if(job==null)
            {
                if(parcel && parcel.gameObject.activeSelf) parcel.gameObject.SetActive(false);
                palm.enabled=true;
                return;
            }
            if(!parcel)
            {
                parcel=FreightCase.Build(body);
                glove=ToolGrip.MakeGlove();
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

        public void Hide()
        {
            if(body && body.gameObject.activeSelf) body.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            if(glove) Object.Destroy(glove);
            if(body) Object.Destroy(body.gameObject);
        }
    }
}
