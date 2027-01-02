using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // One draw call per glass face. Geometry is specified in millimetres, including key labels.
    sealed class Panel
    {
        readonly bool translateHints;
        readonly Font font;
        readonly Mesh mesh;
        readonly List<Vector3> vertices=new(2400);
        readonly List<Vector4> uvs=new(2400);
        readonly List<int> tris=new(3600);
        readonly List<Color> colors=new(2400);
        public Transform Mount {get;}

        public Panel(Transform mount, Font typeface, Material material,bool translateHints=false)
        {
            this.translateHints=translateHints;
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

        // Geometry behind the touch plane stays in the same transparent draw.
        public int VertexCount => vertices.Count;
        public void Recess(int first,float metres)
        {
            float depth=metres/Mount.lossyScale.z;
            for(int i=first;i<vertices.Count;i++)
            {
                var v=vertices[i];
                v.z=depth;
                vertices[i]=v;
            }
        }

        void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color color)
        {
            int i=vertices.Count;
            vertices.Add(a*.001f);vertices.Add(b*.001f);vertices.Add(c*.001f);vertices.Add(d*.001f);
            for(int n=0;n<4;n++) colors.Add(color);
            tris.Add(i);tris.Add(i+1);tris.Add(i+2);tris.Add(i);tris.Add(i+2);tris.Add(i+3);
        }

        // Adjacent points share vertices. The chart can scroll over a fixed
        // lattice without building a new mesh or texture at each grid crossing.
        public void ChartPoint(float x,float y,Color tint,int stride,int column,int row)
        {
            int i=vertices.Count;
            vertices.Add(new Vector3(x*.001f,y*.001f,0));
            colors.Add(tint);
            uvs.Add(Vector2.left);
            if(column==0 || row==0) return;
            tris.Add(i-stride-1);tris.Add(i-1);tris.Add(i-stride);
            tris.Add(i-stride);tris.Add(i-1);tris.Add(i);
        }

        // The upper part of the round attitude indicator, cut along a
        // horizon chord. The winding stays front-facing through a full roll.
        public void Cap(Vector2 center,float radius,Vector2 up,float offset,Color tint)
        {
            if(offset>=radius) return;
            if(offset<=-radius)
            {
                Circle(center,radius*.5f,radius,tint);
                return;
            }
            float angle=Mathf.Acos(offset/radius);
            int count=Mathf.Max(4,Mathf.CeilToInt(angle*20));
            int first=vertices.Count;
            vertices.Add((center+up*offset)*.001f);
            colors.Add(tint);
            uvs.Add(Vector2.left);
            Vector2 right=new(up.y,-up.x);
            for(int i=0;i<=count;i++)
            {
                float a=(2f*i/count-1)*angle;
                vertices.Add((center+(right*Mathf.Sin(a)+up*Mathf.Cos(a))*radius)*.001f);
                colors.Add(tint);
                uvs.Add(Vector2.left);
                if(i==0) continue;
                tris.Add(first);tris.Add(first+i);tris.Add(first+i+1);
            }
        }

        // Negative U below -1 selects the cached hull image in the instrument shader.
        internal void HullImage(Rect box)
        {
            Quad(new(box.xMin,box.yMax),box.max,new(box.xMax,box.yMin),box.min,Color.white);
            uvs.Add(new(-3,1,0,0));
            uvs.Add(new(-2,1,0,0));
            uvs.Add(new(-2,0,0,0));
            uvs.Add(new(-3,0,0,0));
        }

        public void Line(Vector2 a,Vector2 b,float size,Color tint)
        {
            var h=Vector2.Perpendicular(b-a).normalized*(size*.5f);
            Quad(a+h,b+h,b-h,a-h,tint);
            for(int i=0;i<4;i++) uvs.Add(Vector2.left);
        }

        public void VerticalArrow(float x,float y,float height,Color tint)
        {
            float w=Mathf.Abs(height)*.38f;
            Bar(x-w*.38f,y-height*.22f,w*.76f,Mathf.Abs(height)*.56f,tint);
            Vector2 tip=new(x,y+height*.5f);
            Quad(tip,new(x+Mathf.Sign(height)*w,y),new(x-Mathf.Sign(height)*w,y),tip,tint);
            for(int i=0;i<4;i++) uvs.Add(Vector2.left);
        }

        public void Bar(float x,float y,float w,float h,Color tint) =>
            Line(new Vector2(x,y),new Vector2(x+w,y),h,tint);

        public void Circle(Vector2 center,float r,float thick,Color c,float degrees=360,float start=0,float segmentDegrees=6)
        {
            if(degrees<=0) return;
            int count=Mathf.Max(8,Mathf.CeilToInt(degrees/segmentDegrees));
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

        // Set for one page draw. Preserve caution, hazard and map symbol colours.
        public float ReadingPower { get; set; }=1;

        public void Text(float x,float y,string text,float size,Color c,bool center=false,float width=0,bool keepHeight=false)
        {
            if(translateHints) text=Hands.Print(text);
            if(ReadingPower<1 && (c==CabinLight.Porcelain || c==CabinLight.Sounding))
                c=Color.Lerp(CabinLight.Rain,c,ReadingPower);
            float scale=size/64;
            if(center || width>0)
            {
                float advance=0;
                foreach(var ch in text)
                    if(font.GetCharacterInfo(ch,out var g,64)) advance+=g.advance+2;
                if(width>0 && advance>0) scale=Mathf.Min(scale,width/advance);
                if(center) x-=advance*scale*.5f;
            }
            // Condense long instrument readings without shrinking their digits.
            float vertical=keepHeight?size/64:scale;
            foreach(var ch in text)
            {
                if(!font.GetCharacterInfo(ch,out var g,64)) continue;
                // A blank has a place in the atlas too, and its neighbours showed there as dots.
                if(ch==' ') { x+=(g.advance+2)*scale; continue; }
                float x0=x+g.minX*scale, x1=x+g.maxX*scale;
                float y0=y+g.minY*vertical, y1=y+g.maxY*vertical;
                Quad(new(x0,y1),new(x1,y1),new(x1,y0),new(x0,y0),c);
                // Carry the opposite corner too. The shader can then confine its
                // filter to this glyph even when Unity rotates it in the atlas.
                static Vector4 Corners(Vector2 a,Vector2 b) => new(a.x,a.y,b.x,b.y);
                uvs.Add(Corners(g.uvTopLeft,g.uvBottomRight));
                uvs.Add(Corners(g.uvTopRight,g.uvBottomLeft));
                uvs.Add(Corners(g.uvBottomRight,g.uvTopLeft));
                uvs.Add(Corners(g.uvBottomLeft,g.uvTopRight));
                x+=(g.advance+2)*scale;
            }
        }

        public void Present()
        {
            ReadingPower=1;
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0,uvs);
            mesh.SetTriangles(tris,0);
            vertices.Clear();colors.Clear();uvs.Clear();tris.Clear();
        }
    }
}
