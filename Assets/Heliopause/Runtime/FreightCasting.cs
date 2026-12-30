using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Shared by handheld instruments, freight cases and clamps.
    // Sweep a filleted perimeter through both rolled shoulders of each
    // machined part. Units are millimetres until submitted to the mesh.
    class FreightCasting
    {
        protected readonly List<Vector3> vertices=new(),normals=new();
        protected readonly List<List<int>> faces=new();
        // One batch number per body, read by the hull surface shader.
        protected readonly List<Vector2> batch=new();
        int count;
        // At a distance keep the flat faces and both shoulders, with one facet per bevel.
        internal bool Coarse;

        public void Body(int mat,Vector3 origin,float width,float height,float length,float r,float bevel,Quaternion q=default)
        {
            if(q.Equals(default(Quaternion))) q=Quaternion.identity;
            float x=width*.5f-r,y=height*.5f-r,z=length*.5f;
            while(faces.Count<=mat) faces.Add(new List<int>());
            var index=faces[mat];
            bool round=x==0 && y==0;
            int steps=Coarse ? (round || r>8?2:1) : round?(r<8?6:16):r>8?9:4;
            int stride=4*(steps+(round?0:1));
            int first=vertices.Count;
            var number=new Vector2((count++*.618034f)%1*.98f+.01f,0);
            void Triangle(int a,int b,int c) {index.Add(a);index.Add(b);index.Add(c);}
            int rings=Coarse?4:8;
            for(int ring=0;ring<rings;ring++)
            {
                int start=vertices.Count;
                int profile=Coarse ? ring switch { 0=>0,1=>3,2=>4,_=>7 } : ring;
                float angle=(profile<4?profile-3:profile-4)*PI/6;
                float extent=r-bevel*(1-Cos(angle));
                float depth=(profile<4?-1:1)*(z-bevel)+bevel*Sin(angle);
                for(int i=0;i<stride;i++)
                {
                    int corner=i/(stride/4);
                    float t=(corner+i%(stride/4)/(float)steps)*PI*.5f;
                    var d=new Vector3(Cos(t),Sin(t),0);
                    var c=new Vector3(corner==0 || corner==3?x:-x,corner<2?y:-y,depth);
                    vertices.Add((origin+q*(c+d*extent))*.001f);
                    normals.Add(q*(d*Cos(angle)+Vector3.forward*Sin(angle)));
                    batch.Add(number);
                    if(ring==0) continue;
                    int a=start+i,b=start+(i+1)%stride;
                    Triangle(a-stride,b-stride,a);
                    Triangle(a,b-stride,b);
                }
            }
            int last=first+stride*(rings-1);
            for(int i=1;i<stride-1;i++)
            {
                Triangle(first,first+i+1,first+i);
                Triangle(last,last+i,last+i+1);
            }
        }

        public Mesh Finish(string name,Material[] finishes,out Material[] used)
        {
            var mesh=new Mesh {name=name};
            if(vertices.Count>ushort.MaxValue) mesh.indexFormat=IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0,batch);
            var palette=new List<Material>();
            for(int i=0;i<faces.Count;i++) if(faces[i].Count>0) palette.Add(finishes[i]);
            mesh.subMeshCount=palette.Count;
            int slot=0;
            foreach(var f in faces)
            {
                if(f.Count==0) continue;
                mesh.SetTriangles(f,slot++,false);
                f.Clear();
            }
            mesh.RecalculateBounds();
            vertices.Clear();
            normals.Clear();
            batch.Clear();
            count=0;
            used=palette.ToArray();
            return mesh;
        }
    }
}
