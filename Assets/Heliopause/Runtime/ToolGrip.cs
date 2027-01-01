using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // All three instruments share the same 34 x 43 mm handle. Only the glove
    // changes shape. The shoulder, pressure sleeve and wrist lock are the suit's.
    sealed class ToolGrip
    {
        internal static readonly Vector3 Cuff = new(.034f,-.009f,-.100f);
        readonly Transform mount, eye, body, shoulder, elbow, wrist, sleeveAxis, forearm;
        readonly MeshRenderer open, closed;
        readonly Mesh mesh;
        readonly Vector3 cuff;
        readonly float side;

        public static ToolGrip Create(Expedition game, Transform mount, bool left=false) => new(game,mount,left);

        // Where the arm hangs before this grip takes it. Valid until Pose.
        internal Transform Wrist => wrist;
        internal Transform Elbow => elbow;

        ToolGrip(Expedition game, Transform mount, bool left)
        {
            string arm = left ? "Left" : "Right";
            side = left ? -1 : 1;
            cuff = new(side*Cuff.x,Cuff.y,Cuff.z);
            this.mount = mount;
            eye = game.eyes.transform;
            body = game.transform;
            wrist = left ? game.Feet.LeftWrist : game.Feet.RightWrist;
            if (!wrist) return;
            elbow = wrist.parent;
            shoulder = elbow.parent;
            open = wrist.GetComponentInChildren<MeshRenderer>(true);
            forearm = elbow.Find(arm+"Forearm");
            if (!open || !forearm) return;
            sleeveAxis = new GameObject(arm+" sleeve axis").transform;
            sleeveAxis.SetParent(elbow,false);
            sleeveAxis.localRotation = Quaternion.LookRotation(wrist.localPosition);
            forearm.SetParent(sleeveAxis,true);
            mesh = MakeGlove();
            closed = Attach(arm+" grip",mount,mesh,open.sharedMaterials);
            closed.transform.localScale = new(side,1,1);
            closed.enabled = false;
        }

        // In the frame of the handle, whatever shape the hand has.
        internal static Mesh MakeGlove(Glove.Shape shape=Glove.Shape.Handle) =>
            Glove.Cast(shape,Quaternion.identity,Matrix4x4.Translate(-Glove.Grip(Glove.Shape.Handle).position));

        // Another shape of the glove for as long as the grip wears it, null for its own.
        internal void Wear(Mesh shape)
        {
            if (closed) closed.GetComponent<MeshFilter>().sharedMesh = shape ? shape : mesh;
        }

        internal static MeshRenderer Attach(string label,Transform parent,Mesh glove,Material[] fabrics)
        {
            var hand = new GameObject(label);
            hand.transform.SetParent(parent,false);
            hand.AddComponent<MeshFilter>().sharedMesh = glove;
            var renderer = hand.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = fabrics;
            HeldHand.On(hand,label.StartsWith("Left"),false);
            return renderer;
        }

        // Footing poses the free arm before LateUpdate. Blend joint rotations so
        // the elbow follows an arc and the glove stays sealed to the sleeve.
        struct Arm
        {
            public Quaternion Upper, Lower, Palm;
            public float Length, Width, Size;
        }
        Arm previous, start;

        internal void BeginChange(bool fromTool) => start=fromTool?previous:default;

        internal void Instrument(float progress,float scale,bool placed,bool lowering)
        {
            if(!closed || !open || !elbow || !sleeveAxis) return;
            var inverse=Quaternion.Inverse(body.rotation);
            var rest=new Arm {
                Upper=inverse*shoulder.rotation, Lower=inverse*elbow.rotation,
                Palm=Quaternion.LookRotation(wrist.localPosition), Length=1, Width=1, Size=1
            };
            Pose(1,1,scale,placed:placed);
            var held=new Arm {
                Upper=inverse*shoulder.rotation, Lower=inverse*elbow.rotation,
                Palm=Quaternion.Inverse(elbow.rotation)*mount.rotation,
                Length=elbow.localScale.x, Width=sleeveAxis.localScale.x, Size=mount.localScale.x
            };
            if(progress>=1 && !lowering) { previous=held; return; }
            var a=start.Size>0?start:rest;
            var b=lowering?rest:held;
            previous=new Arm {
                Upper=Quaternion.Slerp(a.Upper,b.Upper,progress),
                Lower=Quaternion.Slerp(a.Lower,b.Lower,progress),
                Palm=Quaternion.Slerp(a.Palm,b.Palm,progress),
                Length=Lerp(a.Length,b.Length,progress), Width=Lerp(a.Width,b.Width,progress),
                Size=Lerp(a.Size,b.Size,progress)
            };
            shoulder.rotation=body.rotation*previous.Upper;
            elbow.rotation=body.rotation*previous.Lower;
            elbow.localScale=Vector3.one*previous.Length;
            sleeveAxis.localScale=new Vector3(previous.Width,previous.Width,1);
            mount.localScale=Vector3.one*previous.Size;
            mount.rotation=elbow.rotation*previous.Palm;
            mount.position=wrist.position-mount.TransformVector(cuff);
        }

        // Flare carries the elbow out to the side, clear of what hangs below.
        public void Pose(int tool, float lift, float baseScale, float flare=0, bool placed=false)
        {
            if (!closed || !open || !elbow || !sleeveAxis) return;
            bool hold = tool != 0;
            if (closed.enabled != hold)
            {
                open.enabled = !hold;
                closed.enabled = hold;
                if (!hold) sleeveAxis.localScale = elbow.localScale = Vector3.one;
            }
            if (!hold) return;

            var upper = elbow.localPosition;
            var lower = wrist.localPosition;
            // The device retracts towards the eye near walls. Keep the cuff just
            // inside its rubber gaiter, with the elbow clear of the breastplate.
            float clearance = Clamp01(mount.lossyScale.x / Max(.01f,baseScale));
            float sleeve = Lerp(.78f,1,clearance);
            var origin = eye.position - shoulder.position;
            var ray = mount.TransformPoint(cuff) - eye.position;
            float reach = upper.magnitude + lower.magnitude*sleeve - .004f;
            // What stands in a socket stays there, however far the arm has to go.
            if (!placed && (origin+ray).sqrMagnitude > reach*reach)
            {
                // When looking overhead, slide along the sight line to the
                // arm's reach sphere. Preserve the instrument's projected size.
                float b = Vector3.Dot(ray,origin);
                float c = origin.sqrMagnitude - reach*reach;
                // A downhill boot can lower the shoulders 24 cm while the
                // camera stays level. A missed reach sphere must never pull
                // the grip into the eye. Keep at least 40% of its normal
                // depth unless the wall clearance test already pulled it in.
                float nearest = Min(1,.40f/Max(.01f,clearance));
                float k = Clamp((Sqrt(Max(0,b*b-c*ray.sqrMagnitude))-b)/Max(.00001f,ray.sqrMagnitude),nearest,1);
                mount.localPosition *= k;
                mount.localScale *= k;
                ray *= k;
            }

            var target = origin + ray;
            float distance = Max(.001f,target.magnitude);
            // Let the first-person sleeve take up the residual reach. Keep
            // the wrist sealed to the glove even at the limit of extension.
            sleeve = Max(sleeve,(distance + .004f - upper.magnitude)/lower.magnitude);
            var axis = target / distance;
            // Looking at the boots folds the wrist almost against the shoulder.
            // Flare the elbow out and back instead of rolling the cuff over it.
            float fold = SmoothStep(0,1,InverseLerp(.32f,.11f,distance));
            var pole = body.right*(side*(.71f+flare)) - body.up*((1-.22f*lift-.76f*fold)*(1-flare)) - body.forward*(.18f+.39f*fold);
            var bend = Vector3.ProjectOnPlane(pole,axis).normalized;
            float along = (upper.sqrMagnitude - lower.sqrMagnitude*sleeve*sleeve + distance*distance)/(2*distance);
            var joint = axis*along + bend*Sqrt(Max(0,upper.sqrMagnitude-along*along));
            shoulder.rotation = Quaternion.FromToRotation(body.rotation*upper,joint)*body.rotation;
            elbow.rotation = Quaternion.FromToRotation(body.rotation*lower,target-joint)*body.rotation;
            elbow.localScale = Vector3.one*sleeve;
            // Narrow field of view magnifies the receiver. Match the cuff to
            // the reduced glove without shortening the elbow-to-wrist reach.
            float width = Min(1, mount.lossyScale.x/sleeve);
            sleeveAxis.localScale = new Vector3(width,width,1);
        }

        public void Dispose()
        {
            Pose(0,0,1);
            if (sleeveAxis && elbow)
            {
                if (forearm) forearm.SetParent(elbow,true);
                Object.Destroy(sleeveAxis.gameObject);
            }
            if (closed) Object.Destroy(closed.gameObject);
            if (mesh) Object.Destroy(mesh);
        }
    }
}
