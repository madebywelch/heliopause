using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // One parked hull for the wheel, the hand and every home. Only crease
    // lines reach the screen, so looking through the ship costs no filled layers.
    internal static class HomeOutline
    {
        static Mesh hull,lines;
        static Material green,amber;
        static Material mask,stroke;
        static readonly MaterialPropertyBlock[] shifts=new MaterialPropertyBlock[8];

        // Mask all parts before drawing shifted copies outside their combined silhouette.
        internal static void Blocking(HomeParts.Part part,in Matrix4x4 pose)
        {
            HomeParts.Load();
            if(!mask)
            {
                var shader=Resources.Load<Shader>("HomeBlocker");
                mask=new Material(shader);
                stroke=new Material(shader) { renderQueue=mask.renderQueue+1 };
                stroke.SetInt("_Compare",(int)CompareFunction.NotEqual);
                stroke.SetInt("_Pass",(int)StencilOp.Keep);
                stroke.SetInt("_Channels",(int)ColorWriteMask.All);
                for(int i=0;i<shifts.Length;i++)
                {
                    float angle=i*Mathf.PI/4;
                    shifts[i]=new MaterialPropertyBlock();
                    shifts[i].SetVector("_Shift",new Vector4(Mathf.Cos(angle),Mathf.Sin(angle),0,0));
                }
            }
            var mesh=HomeParts.Of(part,1);
            var draw=new RenderParams(mask) { shadowCastingMode=ShadowCastingMode.Off,receiveShadows=false };
            Graphics.RenderMesh(draw,mesh,0,pose);
            draw.material=stroke;
            foreach(var shift in shifts)
            {
                draw.matProps=shift;
                Graphics.RenderMesh(draw,mesh,0,pose);
            }
        }

        internal static Mesh Hull
        {
            get
            {
                if(hull) return hull;
                var pack=new ShipPack(Resources.Load<TextAsset>("DrayVeryFar").bytes,null);
                return hull=pack.Join("Dray silhouette",pack.Pieces);
            }
        }

        internal static void Draw(Matrix4x4 pose,bool refused,bool beaconOnly=false)
        {
            if(!lines)
            {
                lines=Trace(Hull);
                var shader=Resources.Load<Shader>("HomeOutline");
                green=new Material(shader) { color=new Color(.06f,2.4f,.68f,.84f) };
                amber=new Material(shader) { color=new Color(2,.38f,.03f,.85f) };
            }
            var draw=new RenderParams(refused?amber:green) { shadowCastingMode=ShadowCastingMode.Off,receiveShadows=false };
            Graphics.RenderMesh(draw,lines,beaconOnly?1:0,pose);
        }

        static Mesh Trace(Mesh model)
        {
            var points=new List<Vector3>();
            var along=new List<Vector3>();
            var widths=new List<Vector2>();
            var indices=new List<int>();
            void Line(Vector3 a,Vector3 b,float width)
            {
                int start=points.Count;
                var axis=(b-a).normalized;
                for(int i=0;i<4;i++)
                {
                    points.Add(i<2?a:b);
                    along.Add(axis);
                    widths.Add(new Vector2(i%2==0?-width:width,0));
                }
                indices.Add(start); indices.Add(start+1); indices.Add(start+2);
                indices.Add(start+2); indices.Add(start+1); indices.Add(start+3);
            }

            // Vertices split at paint and normal boundaries. Match positions
            // across those seams and discard the diagonals of flat faces.
            var edges=new Dictionary<(Vector3,Vector3),Vector3>();
            void Edge(Vector3 a,Vector3 b,Vector3 normal)
            {
                if((a-b).sqrMagnitude<.09f) return;
                if(a.x>b.x || a.x==b.x && (a.y>b.y || a.y==b.y && a.z>b.z)) (a,b)=(b,a);
                if(!edges.TryGetValue((a,b),out var other)) edges[(a,b)]=normal;
                else if(Mathf.Abs(Vector3.Dot(other,normal))>.96f) edges[(a,b)]=Vector3.zero;
            }
            var v=model.vertices;
            var t=model.triangles;
            for(int i=0;i<t.Length;i+=3)
            {
                var a=v[t[i]]; var b=v[t[i+1]]; var c=v[t[i+2]];
                var n=Vector3.Cross(b-a,c-a).normalized;
                Edge(a,b,n); Edge(b,c,n); Edge(c,a,n);
            }
            // DrayPlan measures everything from the hold floor.
            var floor=Vector3.up*1.25f;
            foreach(var (edge,n) in edges)
                if(n!=Vector3.zero) Line(edge.Item1+floor,edge.Item2+floor,.018f);

            // The distant hull omits the pilot chair. Mark its actual place
            // above the ground with the seat and back in brighter lines.
            void Loop(Vector3 centre,Vector3 x,Vector3 y)
            {
                Line(centre-x-y,centre+x-y,.035f);
                Line(centre+x-y,centre+x+y,.035f);
                Line(centre+x+y,centre-x+y,.035f);
                Line(centre-x+y,centre-x-y,.035f);
            }
            var seat=floor+new Vector3(0,1.85f,14.03f);
            Loop(seat,Vector3.right*.28f,Vector3.forward*.34f);
            Loop(seat+new Vector3(0,.46f,-.34f),Vector3.right*.28f,Vector3.up*.46f);
            Line(seat-Vector3.up*.45f,seat,.055f);
            Loop(new Vector3(0,.1f,seat.z),Vector3.right*.4f,Vector3.forward*.4f);
            // A small target for the builder ray, without a physical collider.
            int beacon=indices.Count;
            Loop(Vector3.up*.1f,Vector3.right*.3f,Vector3.forward*.3f);
            Loop(Vector3.up*.55f,Vector3.right*.16f,Vector3.forward*.16f);
            Line(Vector3.up*.1f,Vector3.up*.65f,.08f);
            var mesh=new Mesh { name="Dray outline" };
            mesh.SetVertices(points);
            mesh.SetNormals(along);
            mesh.SetUVs(0,widths);
            // Keep the tray and cancellation target visible after the hull replaces the plan.
            mesh.subMeshCount=2;
            mesh.SetTriangles(indices,0);
            mesh.SetTriangles(indices,beacon,indices.Count-beacon,1);
            mesh.UploadMeshData(true);
            return mesh;
        }

        internal static void Dispose()
        {
            if(mask) Object.Destroy(mask);
            if(stroke) Object.Destroy(stroke);
            if(hull) Object.Destroy(hull);
            if(lines) Object.Destroy(lines);
            if(green) Object.Destroy(green);
            if(amber) Object.Destroy(amber);
        }
    }
}
