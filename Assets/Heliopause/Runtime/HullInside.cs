using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Heliopause
{
    sealed partial class HullPlating
    {
        sealed class Inside
        {
            readonly struct Hit
            {
                internal readonly Vector3 p,n;
                internal readonly int part;
                internal Hit(Vector3 p,Vector3 n,int part) { this.p=p; this.n=n; this.part=part; }
            }

            const int Oxide=0,Cavity=1;
            readonly KestrelModel.Part[] parts;
            readonly Shape[] shapes;
            readonly Material[] looks;
            readonly HullBuckle[] buckles;
            readonly HullWalls walls;
            readonly List<Vertex> vertices=new();
            readonly List<List<int>> faces=new() { new(),new() };
            readonly List<Material> trim=new();
            readonly List<Vector3> roots=new();
            readonly List<(int part,int slot,int from,Bounds box)> near=new();

            internal Inside(KestrelModel.Part[] parts,Shape[] shapes,Material[] looks,HullBuckle[] buckles,HullWalls walls)
            {
                this.buckles=buckles;
                this.walls=walls;
                this.looks=looks;
                this.parts=parts;
                this.shapes=shapes;
            }

            internal static bool Reached(in HullWound w) =>
                w.kind==HullWound.Kind.Blow && w.speed>=22 && w.point.z is >-9.6f and <13;
            internal static bool Spans(in HullWound w,in Bounds b) => b.min.z<Deck(w)+1.4f && b.max.z>Deck(w)-1.4f;

            static float Deck(in HullWound w) => Mathf.Clamp(w.point.z,-9.2f,10.6f);

            internal Cut Build(HullWound[] wounds,int state,HullPuncture[] holes)
            {
                foreach(var w in wounds)
                {
                    if(!Reached(w)) continue;
                    float z=Deck(w);
                    Collect(z);
                    Bump(w,z);
                }
                // It hangs on the lining, which a blow can have bent as well.
                if(buckles.Length>0)
                    for(int i=0;i<vertices.Count;i++)
                    {
                        var v=vertices[i];
                        v.p+=HullBuckle.Move(v.p,buckles,walls);
                        vertices[i]=v;
                    }
                var bounds=new Bounds(vertices.Count>0 ? vertices[0].p : Vector3.zero,Vector3.zero);
                foreach(var v in vertices) bounds.Encapsulate(v.p);
                Pierce(vertices,faces.ToArray(),holes,bounds,0,null);
                var paint=new List<Material> { null,null };
                paint.AddRange(trim);
                return new Cut { vertices=vertices,faces=faces.ToArray(),bounds=bounds,paint=paint.ToArray(),state=state,roots=roots };
            }

            void Collect(float z)
            {
                near.Clear();
                for(int s=0;s<shapes.Length;s++)
                {
                    var shape=shapes[s];
                    for(int k=0;k<shape.faces.Length;k++)
                    for(int i=0;i<shape.boxes[k].Length;i++)
                    {
                        var box=shape.boxes[k][i];
                        if(box.min.z>z+1.3f || box.max.z<z-1.3f) continue;
                        box.Expand(.002f);
                        near.Add((s,k,i*Batch,box));
                    }
                }
            }

            bool Look(Vector3 from,Vector3 way,out Hit hit)
            {
                float best=4.6f;
                int part=-1;
                var normal=Vector3.zero;
                var ray=new Ray(from,way);
                foreach(var (s,slot,first,box) in near)
                {
                    if(!box.IntersectRay(ray,out float entry) || entry>best) continue;
                    var shape=shapes[s];
                    var face=shape.faces[slot];
                    for(int j=first;j<Math.Min(face.Length,first+Batch);j+=3)
                    {
                        Vector3 a=shape.p[face[j]],b=shape.p[face[j+1]],c=shape.p[face[j+2]];
                        var ab=b-a;
                        var ac=c-a;
                        var h=Vector3.Cross(way,ac);
                        float det=Vector3.Dot(ab,h);
                        if(Mathf.Abs(det)<1e-9f) continue;
                        var offset=from-a;
                        float u=Vector3.Dot(offset,h)/det;
                        if(u<0 || u>1) continue;
                        var q=Vector3.Cross(offset,ab);
                        float v=Vector3.Dot(way,q)/det;
                        if(v<0 || u+v>1) continue;
                        float t=Vector3.Dot(ac,q)/det;
                        if(t<.05f || t>=best) continue;
                        best=t;
                        part=s;
                        normal=Vector3.Cross(ab,ac);
                    }
                }
                hit=default;
                if(part<0 || parts[part].Material=="K / silica laminate" || parts[part].Material.Contains("glass")) return false;
                normal.Normalize();
                if(Vector3.Dot(normal,way)>0) normal=-normal;
                hit=new Hit(from+way*best,normal,part);
                return true;
            }

            static Vector3 Eye(float z) => new(0,1.35f,z);
            static Vector3 Ray(float turn) => new(Mathf.Cos(turn),Mathf.Sin(turn),0);

            int Slot(int part)
            {
                int i=trim.IndexOf(looks[part]);
                if(i<0)
                {
                    i=trim.Count;
                    trim.Add(looks[part]);
                    faces.Add(new());
                }
                return i+2;
            }

            int Point(Vector3 p,Vector3 n,byte crush,byte eaten,int part=-1)
            {
                vertices.Add(new Vertex { p=p,n=n,rest=p,wear=new Color32(crush,0,eaten,0),
                    batch=part>=0 ? shapes[part].batch : new Color32(120,120,120,120) });
                return vertices.Count-1;
            }

            void Quad(int slot,int a,int b,int c,int d)
            {
                var face=faces[slot];
                face.Add(a); face.Add(b); face.Add(c);
                face.Add(a); face.Add(c); face.Add(d);
            }

            void Face(int slot,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 n,byte crush,byte eaten) =>
                Quad(slot,Point(a,n,crush,eaten),Point(b,n,crush,eaten),Point(c,n,crush,eaten),Point(d,n,crush,eaten));

            // A sheet of the wall's own finish, sprung open towards the failure.
            void Panel(float z,float turn,int side,float gap,float length,float width,float open)
            {
                const int N=6;
                var grid=new Hit[N,N];
                for(int i=0;i<N;i++)
                for(int j=0;j<N;j++)
                {
                    float at=turn+(j/(N-1f)-.5f)*width/2.2f;
                    if(!Look(Eye(z)+Vector3.forward*(side*(gap+length*i/(N-1))),Ray(at),out grid[i,j]) || grid[i,j].p.y<1.05f) return;
                    if(i>0 && (grid[i,j].p-grid[i-1,j].p).sqrMagnitude>.26f*.26f) return;
                    if(j>0 && (grid[i,j].p-grid[i,j-1].p).sqrMagnitude>.26f*.26f) return;
                    if(Vector3.Dot(grid[i,j].n,grid[0,0].n)<.72f) return;
                }
                int part=grid[N/2,N/2].part,slot=Slot(part);
                var front=new int[N,N];
                var back=new int[N,N];
                for(int i=0;i<N;i++)
                for(int j=0;j<N;j++)
                {
                    var h=grid[i,j];
                    // Below head height a panel only gapes. Nobody walks into it.
                    float s=1-i/(N-1f),lift=.014f+Mathf.Min(open*s*s*(.6f+.8f*j/(N-1f)),h.p.y>2.02f ? h.p.y-1.98f : .07f);
                    var n=(h.n-Vector3.forward*(side*2*open*s/length)).normalized;
                    var p=h.p+h.n*lift;
                    front[i,j]=Point(p,n,0,0,part);
                    back[i,j]=Point(p-n*.009f,-n,60,0);
                }
                for(int i=1;i<N;i++)
                for(int j=1;j<N;j++)
                {
                    Quad(slot,front[i-1,j-1],front[i-1,j],front[i,j],front[i,j-1]);
                    Quad(Oxide,back[i-1,j-1],back[i,j-1],back[i,j],back[i-1,j]);
                    Hit a=grid[i-1,j-1],b=grid[i-1,j],c=grid[i,j],d=grid[i,j-1];
                    Face(Cavity,a.p+a.n*.004f,b.p+b.n*.004f,c.p+c.n*.004f,d.p+d.n*.004f,a.n,0,0);
                }
                // The cut edges show the thickness of the sheet.
                for(int j=1;j<N;j++) Rim(front[0,j-1],front[0,j],back[0,j],back[0,j-1]);
                for(int i=1;i<N;i++)
                {
                    Rim(front[i-1,0],front[i,0],back[i,0],back[i-1,0]);
                    Rim(front[i-1,N-1],front[i,N-1],back[i,N-1],back[i-1,N-1]);
                }
                void Rim(int a,int b,int c,int d)
                {
                    var n=Vector3.Cross(vertices[b].p-vertices[a].p,vertices[d].p-vertices[a].p).normalized;
                    Face(Oxide,vertices[a].p,vertices[b].p,vertices[c].p,vertices[d].p,n,120,0);
                }
            }

            void Bump(in HullWound w,float z)
            {
                float turn=Mathf.Atan2(w.point.y-Eye(z).y,w.point.x);
                if(turn<-.4f) turn=turn<-Mathf.PI*.5f ? Mathf.PI-.15f : .15f; // from below, the walls open
                for(int k=0;k<4;k++)
                {
                    float luck=Mathf.Repeat(w.seed*1.3f+k*.618f,1);
                    Panel(z,Mathf.Clamp(turn+(k-1.5f)*.34f,.10f,Mathf.PI-.10f),k%2==0 ? 1 : -1,.05f,.42f+.25f*luck,.36f,
                        w.mended ? .010f : (.03f+.09f*luck)*Mathf.Lerp(.6f,1,w.wreck));
                }
            }
        }
    }
}
