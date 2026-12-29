using UnityEngine;
using static Heliopause.FreightCase;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The control of a crane: a grip, a dark glass with the picture of her lens on
    // it and a stick for the thumb. The same thing hangs in its holder on the wall,
    // lies in the hand and is seen in the hand of a friend.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    sealed partial class CraneRemote
    {
        // For the hand of a friend, where every tool has a number. It is no item.
        internal static Inventory.Tool Held => (Inventory.Tool)(Stuff.Range-1);
        const float Fetch=.38f; // Seconds between the wall and the hand.
        static readonly Vector3 Screen=new(0,.126f,-.0195f), Knob=new(0,.067f,-.030f);
        static readonly Vector2 Size=new(.156f,.0878f);
        static readonly Quaternion Vertical=Quaternion.Euler(-90,0,0);
        static Stamp body=default, stick=default, sign=default;

        readonly Expedition game;
        readonly Transform model, thumb, glass;
        readonly Mesh face;
        float raised;
        Vector2 push;
        internal Transform Glass => glass;
        internal static Vector2 Extent => Size;

        static void Cast()
        {
            if(body.Mesh) return;
            var c=new FreightCasting();
            c.Body(Boot,new(0,0,0),34,43,112,14,4,Vertical);
            c.Body(Alloy,new(0,-56,0),37,47,7,13,2,Vertical);
            c.Body(Alloy,new(0,56,-2),42,52,16,15,4,Vertical);
            c.Body(Alloy,new(0,66,-14),40,34,26,9,4);
            c.Body(Ink,new(0,67,-27.5f),30,30,2,15,.8f);
            c.Body(Alloy,new(0,126,-2),176,110,22,14,6);
            c.Body(Boot,new(0,126,-14),172,106,4,12,1.5f);
            c.Body(Ink,new(0,126,-17),166,98,4,9,1.2f);
            // The hand's own lamp at its back edge, seen from across the hold.
            c.Body(6,new(0,182,-2),46,5,5,2.4f,1);
            body=new Stamp("Crane control",c);
            c.Body(Boot,new(0,0,-4),17,17,9,8.5f,3);
            c.Body(6,new(0,0,-8.6f),6,6,1.2f,3,.4f);
            stick=new Stamp("Crane thumb stick",c);
            // A hook in light, while there is no picture.
            for(int i=0;i<10;i++)
            {
                float a=(-150+i*30)*Deg2Rad;
                c.Body(6,new(15*Sin(a),-8-15*Cos(a),0),8.6f,3.4f,1,1.6f,.3f,Quaternion.Euler(0,0,a*Rad2Deg));
            }
            c.Body(6,new(0,20,0),3.4f,27,1,1.6f,.3f);
            sign=new Stamp("Crane sign",c);
        }

        internal static void Dispose()
        {
            body.Dispose();
            stick.Dispose();
            sign.Dispose();
            body=stick=sign=default;
        }

        // In its holder, or in somebody else's hand, with the lit sign on its glass.
        internal static Transform Copy(Transform parent)
        {
            Cast();
            var root=body.Instance(parent);
            stick.Instance(root).localPosition=Knob;
            sign.Instance(root).localPosition=Screen;
            return root;
        }

        internal CraneRemote(Expedition game,Transform mount,CraneSight sight)
        {
            this.game=game;
            Cast();
            model=body.Instance(mount);
            thumb=stick.Instance(model);
            thumb.localPosition=Knob;
            face=CraneSight.Square();
            glass=new GameObject("Crane glass").transform;
            glass.SetParent(model,false);
            glass.localPosition=Screen;
            var sheet=new GameObject("Crane picture").transform;
            sheet.SetParent(glass,false);
            sheet.localScale=new(Size.x,Size.y,1);
            sheet.gameObject.AddComponent<MeshFilter>().sharedMesh=face;
            sheet.gameObject.AddComponent<MeshRenderer>().sharedMaterial=sight.Glass;
            foreach(var part in model.GetComponentsInChildren<MeshRenderer>()) part.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            model.gameObject.SetActive(false);
        }

        internal void Show(bool on)
        {
            if(model.gameObject.activeSelf==on) return;
            model.gameObject.SetActive(on);
            raised=0;
        }

        // Held is false on its way back to the wall. The hand brings it from the
        // holder, or from below if that is out of reach.
        internal void Pose(HeldTools tools,Transform mount,ToolGrip hand,bool held,Pose holder,Vector3 drive,float dt)
        {
            raised=MoveTowards(raised,held ? 1 : 0,dt/Fetch);
            float t=SmoothStep(0,1,raised), give=game.Settings.Motion;
            var cam=game.eyes;
            var eye=cam.transform;
            float half=Tan(cam.fieldOfView*Deg2Rad*.5f), span=Min(half/.5f,half*cam.aspect/.86f), scale=Min(1,.75f*span+.12f);
            float sway=SmoothStep(0,1,game.Feet.Gait), phase=game.Feet.StridePhase*PI, breath=game.Visor.Lungs.Swell-.5f;
            // The thumb leads, and the whole hand goes along a little.
            push=Vector2.Lerp(push,Vector2.ClampMagnitude(new Vector2(drive.x,drive.z)+Vector2.up*(.6f*drive.y),1),1-Exp(-16*dt));
            thumb.localRotation=Quaternion.Euler(-17*push.y,17*push.x,0);
            var at=new Vector3(Min(.215f,.19f*span),half*(-.40f+.012f*breath+.016f*sway*Sin(2*phase)),.41f);
            var heave=game.Feet.Heave;
            at+=new Vector3(heave.x-.5f*game.Feet.Trail,-.4f*heave.magnitude,.8f*heave.z)*(.04f*give);
            // The glass looks back up at him.
            var turn=Quaternion.LookRotation(at+new Vector3(-.05f,.04f,0))*Quaternion.Euler(1.5f*push.y,1.5f*push.x,2*sway*Cos(phase)-1.6f*push.x);
            bool near=(eye.position-holder.position).sqrMagnitude<1.75f*1.75f && eye.InverseTransformPoint(holder.position).z>.15f;
            if(near)
            {
                at=Vector3.Lerp(eye.InverseTransformPoint(holder.position),at,t);
                turn=Quaternion.Slerp(Quaternion.Inverse(eye.rotation)*holder.rotation,turn,t);
                scale=Lerp(1,scale,t);
            }
            else
            {
                at.y-=.34f*(1-t);
                turn*=Quaternion.Euler(24*(1-t),0,0);
            }
            if(t>=1)
            {
                float clear=Max(.45f,tools.Retract(eye,at,turn,new(.09f,.09f,.03f),new(0,-.07f,0),scale,dt));
                at*=clear;
                scale*=clear;
            }
            mount.localPosition=at;
            mount.localRotation=turn;
            mount.localScale=Vector3.one*scale;
            hand.Pose(1,near ? 1 : t,scale);
        }

        internal void Release()
        {
            if(face) Object.Destroy(face);
        }
    }
}
