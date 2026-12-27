using System.Collections.Generic;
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

        // The open hand is the same glove with its fingers laid flat.
        internal static Mesh MakeGlove(bool open=false) => new Glove().Build(open);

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
            Material Layer(string name) => System.Array.Find(fabrics, m => m && m.name == name);
            renderer.sharedMaterials = new[]{Layer("Rubber"),Layer("SuitShell"),Layer("SuitFlex"),Layer("Black")};
            return renderer;
        }

        // Flare carries the elbow out to the side, clear of what hangs below.
        public void Pose(int tool, float lift, float baseScale, float flare=0)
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
            if ((origin+ray).sqrMagnitude > reach*reach)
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

        // Cross sections in millimetres about the centre of the handle. Panels
        // share vertices with the underlying sleeve, including the finger bends.
        sealed class Glove
        {
            const int Rubber=0, Shell=1, Flex=2, Seam=3, Sides=24;
            readonly List<Vector3> points=new();
            readonly List<Vector2> uv=new();
            readonly List<int>[] triangles={new(),new(),new(),new()};
            Vector3 previous;
            float length;

            void Ring(Vector3 center, Vector3 x, Vector3 y, int layer, int pad=-1, bool start=false)
            {
                int offset = points.Count;
                length = start ? 0 : length + (center-previous).magnitude;
                previous = center;
                for (int i=0; i<Sides; ++i)
                {
                    float angle=2*PI*i/Sides;
                    points.Add((center+x*Cos(angle)+y*Sin(angle))*.001f);
                    uv.Add(new Vector2(angle*x.magnitude,length)*.001f);
                    if (start) continue;
                    int a = offset-Sides+i, b = offset-Sides+(i+1)%Sides;
                    var face = triangles[pad>=0 && i>=2 && i<=10 ? pad : layer];
                    face.Add(a); face.Add(b); face.Add(a+Sides);
                    face.Add(b); face.Add(b+Sides); face.Add(a+Sides);
                }
            }

            void Palm(int x,int y,int z,float rx,float ry,int layer,bool start=false) =>
                Ring(new(x,y,z),Vector3.right*rx,Vector3.up*ry,layer,-1,start);

            // Each finger curls around the muzzle side, leaving the opposed
            // thumb clear of the top cap and the screen on the wearer side.
            void Digit(bool thumb, params Vector4[] keys)
            {
                const int steps=4;
                int end=steps*(keys.Length-1);
                for (int j=0;j<=end;j++)
                {
                    int k=Min(j/steps,keys.Length-2);
                    float t=(float)j/steps-k;
                    Vector4 a=keys[Max(0,k-1)], b=keys[k], c=keys[k+1], d=keys[Min(keys.Length-1,k+2)];
                    Vector4 m=(c-a)*.5f, n=(d-b)*.5f, u=3*(c-b)-2*m-n, v=m+n-2*(c-b);
                    Vector4 point=b+t*(m+t*(u+t*v));
                    Vector3 tangent=m+t*(2*u+3*t*v);
                    var side=Vector3.Cross(Vector3.up,tangent).normalized;
                    var up=Vector3.Cross(tangent,side).normalized;
                    bool fold=j==8 || j==9 || j==16 || j==17;
                    float radius=point.w*(fold?.94f:1);
                    int layer=fold?Seam:j<=8?Shell:j<=16?Flex:Rubber;
                    int pad=thumb && !fold && j>3 && j<end-2?Shell:-1;
                    Ring(point,side*radius,up*radius,layer,pad,j==0);
                }
            }

            public Mesh Build(bool open)
            {
                // The wrist rotates independently of the sleeve on a lifted
                // case. Round off the pressure seal inside the cuff so the
                // open end of the glove is never exposed when looking up.
                Palm(34,-9,-145,7,7,Rubber,true);
                for(int i=1;i<Sides-1;i++)
                {
                    triangles[Rubber].Add(0);
                    triangles[Rubber].Add(i+1);
                    triangles[Rubber].Add(i);
                }
                Palm(34,-9,-140,19,20,Rubber);
                Palm(34,-9,-133,28,29,Rubber);
                Palm(34,-9,-124,34,36,Rubber);
                Palm(34,-9,-114,36,38,Rubber);
                Palm(34,-9,-103,36,39,Rubber);
                for (int i=0;i<3;i++)
                {
                    Palm(34,-8,-101+6*i,39,42,Seam);
                    Palm(34,-8,-98+6*i,37,40,Flex);
                }
                Palm(33,-6,-78,37,43,Rubber);
                Palm(32,-4,-64,36,47,Rubber);
                Palm(33,-2,-48,34,49,Rubber);
                Palm(36,-1,-34,26,50,Rubber);
                Palm(40,0,-22,22,49,Rubber);
                Palm(41,0,-6,21,48,Rubber);
                Palm(39,0,10,18,46,Rubber);
                Palm(36,1,20,11,42,Rubber);
                Palm(34,2,24,2,37,Rubber);
                // Reinforced dorsal shell tapers into the knuckles.
                Palm(56,-5,-74,5,22,Shell,true);
                Palm(63,-4,-60,10,34,Shell);
                Palm(62,-2,-38,11,41,Shell);
                Palm(60,0,-12,11,45,Shell);
                Palm(56,0,4,8,40,Shell);
                Palm(50,0,11,4,33,Flex);
                for (int i=0;i<4;i++)
                {
                    float y=35-i*23, r=i==3?10:11.7f;
                    if (open)
                    {
                        // Slightly bent, the outer ones a little more, and side by side.
                        float reach=i==1?96:i==3?72:88, bow=15+4*i, spread=1.5f-i;
                        Vector4 At(float t,float radius) => new(43-bow*t*t,y+spread*t,-8+(reach+8)*t,radius);
                        Digit(false,At(0,r),At(.2f,r),At(.42f,r),At(.56f,r),At(.70f,r-.5f),At(.82f,r-.8f),At(.92f,r-1.8f),At(.98f,r-5),At(1,1));
                        continue;
                    }
                    Digit(false,new(43,y,-8,r),new(42,y,11,r),new(34,y,25,r),
                        new(17,y,33,r),new(-4,y,33,r-.6f),new(-21,y,30,r-1),
                        new(-28,y,21,r-1),new(-28,y,10+i*2,r-2),new(-28,y,4+i*2,1));
                }
                // The thumb lies along the first finger.
                if (open) Digit(true,new(23,1,-76,20),new(15,20,-60,20),new(10,35,-43,18),
                    new(8,45,-26,16.5f),new(9,51,-9,15),new(11,54,6,14),
                    new(13,55,17,12),new(14,55,24,7),new(14,55,27,1));
                else Digit(true,new(23,1,-76,20),new(4,13,-64,21),new(-12,21,-51,19),
                    new(-25,27,-39,17),new(-33,29,-25,15),new(-34,28,-15,14),
                    new(-33,26,-9,12),new(-32,24,-3,7),new(-32,23,-1,1));
                var mesh = new Mesh {name="Pressure glove", subMeshCount=triangles.Length};
                mesh.SetVertices(points);
                mesh.SetUVs(0,uv);
                for(int i=0;i<triangles.Length;i++) mesh.SetTriangles(triangles[i],i,false);
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
