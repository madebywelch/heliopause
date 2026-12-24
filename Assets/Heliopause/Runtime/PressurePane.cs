using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Pressure glass is subdivided only within reach of an actual impact. Keep
    // the previous topology for subsequent hits and the imported mesh for repair.
    sealed class PressurePane
    {
        readonly MeshFilter pane;
        readonly Mesh pristine;
        readonly bool side;
        readonly int slot;
        Mesh broken;
        int strikes;
        readonly Vector4[] faults=new Vector4[6];
        readonly MaterialPropertyBlock properties=new();
        public bool Punctured {get;private set;}

        public PressurePane(Transform hull,bool side)
        {
            this.side=side;
            pane=hull.Find(side?"WindowSide":"WindowFront").GetComponent<MeshFilter>();
            pristine=pane.sharedMesh;
            slot=System.Array.FindIndex(pane.GetComponent<Renderer>().sharedMaterials,m=>m && m.name=="HullGlass");
        }

        Vector2 Project(Vector3 p) => new(side?p.z:p.x,p.y);

        public void Fracture(Vector3 location,float severity)
        {
            var center=Project(location);
            center.x=side?Mathf.Clamp(center.x,-1.84f,.18f):Mathf.Clamp(center.x,-1.19f,1.19f);
            center.y=side?Mathf.Clamp(center.y,1,1.83f):Mathf.Clamp(center.y,1.48f,2.06f);
            float radius=Mathf.Clamp((severity-.42f)*.49f,0,.72f);
            faults[strikes++%faults.Length]=new(center.x,center.y,radius,severity);
            properties.SetVectorArray("_Faults",faults);
            properties.SetFloat("_FaultCount",Mathf.Min(strikes,faults.Length));
            var renderer=pane.GetComponent<Renderer>();
            if(slot<0) return;
            renderer.SetPropertyBlock(properties,slot);
            if(radius<=.012f) return;

            if(!broken)
            {
                broken=Object.Instantiate(pristine);
                broken.name="Perforated glazing";
            }
            var vertices=new List<Vector3>();
            var normals=new List<Vector3>();
            broken.GetVertices(vertices);
            broken.GetNormals(normals);
            var old=broken.GetTriangles(slot);
            var result=new List<int>(old.Length);
            var matrix=pane.transform.localToWorldMatrix;
            int lost=0;
            void Divide(int a,int b,int c,int depth)
            {
                var x=Project(matrix.MultiplyPoint3x4(vertices[a]))-center;
                var y=Project(matrix.MultiplyPoint3x4(vertices[b]))-center;
                var z=Project(matrix.MultiplyPoint3x4(vertices[c]))-center;
                var middle=(x+y+z)/3;
                float ab=(x-y).sqrMagnitude,bc=(y-z).sqrMagnitude,ca=(z-x).sqrMagnitude;
                float longest=Mathf.Max(ab,Mathf.Max(bc,ca));
                if(middle.magnitude<radius*1.26f+Mathf.Sqrt(longest))
                {
                    if(longest>.00165f && depth<18)
                    {
                        if(bc>ab && bc>=ca) (a,b,c)=(b,c,a);
                        else if(ca>ab) (a,b,c)=(c,a,b);
                        int m=vertices.Count;
                        vertices.Add(Vector3.Lerp(vertices[a],vertices[b],.5f));
                        normals.Add((normals[a]+normals[b]).normalized);
                        Divide(a,m,c,depth+1);
                        Divide(m,b,c,depth+1);
                        return;
                    }
                    float edge=Mathf.PerlinNoise(12+middle.x*15,8+middle.y*17);
                    if(middle.magnitude<radius*(.69f+edge*.59f)) { lost++; return; }
                }
                result.Add(a);
                result.Add(b);
                result.Add(c);
            }
            for(int i=0;i<old.Length;i+=3) Divide(old[i],old[i+1],old[i+2],0);
            if(lost==0) return;
            broken.SetVertices(vertices);
            broken.SetNormals(normals);
            broken.SetTriangles(result,slot);
            pane.sharedMesh=broken;
            Punctured=true;
        }

        public void Repair()
        {
            if(pane)
            {
                pane.sharedMesh=pristine;
                if(slot>=0) pane.GetComponent<Renderer>().SetPropertyBlock(null,slot);
            }
            Punctured=false;
            strikes=0;
            if(broken) Object.Destroy(broken);
        }
    }
}
