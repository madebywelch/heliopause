using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // One draw call per glass face. Geometry is specified in millimetres, including key labels.
    sealed class Panel
    {
        readonly Font font;
        readonly Mesh mesh;
        readonly List<Vector3> vertices=new(2400);
        readonly List<Vector2> uvs=new(2400);
        readonly List<int> tris=new(3600);
        readonly List<Color> colors=new(2400);
        public Transform Mount {get;}

        public Panel(Transform mount, Font typeface, Material material)
        {
            Mount=mount;
            font=typeface;
            mesh=new Mesh {name=mount.name};
            mesh.MarkDynamic();
            mount.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=mount.gameObject.AddComponent<MeshRenderer>();
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows=false;
            r.sharedMaterial=material;
        }

        public void Dispose() => Object.Destroy(mesh);

        public bool Hit(Vector3 eye,Vector3 dir, out Vector2 p)
        {
            p=default;
            float d=Vector3.Dot(dir,Mount.forward);
            if(d<=0) return false;
            float t=Vector3.Dot(Mount.position-eye,Mount.forward)/d;
            if(t<=0 || t>2.3f) return false;
            p=Mount.InverseTransformPoint(eye+dir*t)*1000;
            return true;
        }

        void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color color)
        {
            int i=vertices.Count;
            vertices.Add(a*.001f);vertices.Add(b*.001f);vertices.Add(c*.001f);vertices.Add(d*.001f);
            for(int n=0;n<4;n++) colors.Add(color);
            tris.Add(i);tris.Add(i+1);tris.Add(i+2);tris.Add(i);tris.Add(i+2);tris.Add(i+3);
        }

        public void Line(Vector2 a,Vector2 b,float size,Color tint)
        {
            var h=Vector2.Perpendicular(b-a).normalized*(size*.5f);
            Quad(a+h,b+h,b-h,a-h,tint);
            for(int i=0;i<4;i++) uvs.Add(Vector2.left);
        }

        public void Bar(float x,float y,float w,float h,Color tint) =>
            Line(new Vector2(x,y),new Vector2(x+w,y),h,tint);

        public void Circle(Vector2 center,float r,float thick,Color c,float degrees=360,float start=0)
        {
            if(degrees<=0) return;
            int count=Mathf.Max(8,Mathf.CeilToInt(degrees/6));
            float inner=Mathf.Max(0,r-thick*.5f);
            float outer=r+thick*.5f;
            Vector2 Unit(int i)
            {
                float angle=(start+degrees*i/count)*Mathf.Deg2Rad;
                return new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
            }
            // Share exact radial edges to keep the throttle rail continuous.
            var previous=Unit(0);
            for(int i=1;i<=count;i++)
            {
                var next=Unit(i);
                Quad(center+previous*outer,center+next*outer,center+next*inner,center+previous*inner,c);
                for(int v=0;v<4;v++) uvs.Add(Vector2.left);
                previous=next;
            }
        }

        public void Text(float x,float y,string text,float size,Color c,bool center=false)
        {
            float scale=size/64;
            if(center) foreach(var ch in text)
                if(font.GetCharacterInfo(ch,out var g,64)) x-=(g.advance+2)*scale*.5f;
            foreach(var ch in text)
            {
                if(!font.GetCharacterInfo(ch,out var g,64)) continue;
                float x0=x+g.minX*scale, x1=x+g.maxX*scale;
                float y0=y+g.minY*scale, y1=y+g.maxY*scale;
                Quad(new(x0,y1),new(x1,y1),new(x1,y0),new(x0,y0),c);
                uvs.Add(g.uvTopLeft);uvs.Add(g.uvTopRight);uvs.Add(g.uvBottomRight);uvs.Add(g.uvBottomLeft);
                x+=(g.advance+2)*scale;
            }
        }

        public void Present()
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0,uvs);
            mesh.SetTriangles(tris,0);
            vertices.Clear();colors.Clear();uvs.Clear();tris.Clear();
        }
    }
}
