using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Heliopause
{
    sealed partial class HullPlating
    {
        // The cabin side of a failure. The broken frame pushes through a split
        // in the lining, trim panels spring off and cables drop. All of it hugs
        // the real walls and stays out of the way of a walking crew.
        sealed class Inside
        {
            readonly struct Hit
            {
                internal readonly Vector3 p,n;
                internal readonly int part;
                internal Hit(Vector3 p,Vector3 n,int part) { this.p=p; this.n=n; this.part=part; }
            }

            const float Bridge=11.4f;
            const int Oxide=0,Cavity=1,Strap=2;
            readonly KestrelModel.Part[] parts;
            readonly Shape[] shapes;
            readonly Material[] looks;
            readonly HullBuckle[] buckles;
            readonly HullWalls walls;
            readonly List<Vertex> vertices=new();
            readonly List<List<int>> faces=new() { new(),new(),new() };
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

            internal static bool Reached(in HullWound w) => w.kind is HullWound.Kind.Frame or HullWound.Kind.Eaten ||
                w.kind==HullWound.Kind.Blow && w.speed>=22 && w.point.z is >-9.6f and <13;
            internal static bool Spans(in HullWound w,in Bounds b) => b.min.z<Deck(w)+1.4f && b.max.z>Deck(w)-1.4f ||
                w.kind!=HullWound.Kind.Blow && b.min.z<Bridge+1.3f && b.max.z>Bridge-1.3f;

            static float Deck(in HullWound w) => Mathf.Clamp(w.point.z,-9.2f,10.6f);

            internal Cut Build(HullWound[] wounds,int state,HullPuncture[] holes)
            {
                foreach(var w in wounds)
                {
                    if(!Reached(w)) continue;
                    float z=Deck(w);
                    Collect(z);
                    if(w.kind==HullWound.Kind.Blow) { Bump(w,z); continue; }
                    Frame(w,z);
                    // The whole hull racked with it. The visor over the helm
                    // springs too, wherever along the ship the frame let go.
                    if(z>9.9f) continue;
                    Collect(Bridge);
                    for(int k=0;k<7;k++) Panel(Bridge,Mathf.Lerp(.62f,Mathf.PI-.62f,k/6f),k%2==0 ? 1 : -1,.03f,.40f+.03f*k,.34f,w.mended ? .010f : .16f+.05f*(k*3%5),false);
                    if(w.mended) continue;
                    for(int k=0;k<7;k++)
                        if(Look(Eye(Bridge),Ray(.80f+.26f*k),out var hang) && hang.p.y>2) Cable(hang,k,w.seed);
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
                var paint=new List<Material> { null,null,null };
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
                return i+3;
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

            void Frame(HullWound w,float z)
            {
                const int Steps=60;
                bool eaten=w.kind==HullWound.Kind.Eaten;
                byte rot=(byte)(eaten ? 255 : 0);
                float anchor=Mathf.Atan2(w.point.y-Eye(z).y,w.point.x);
                var rings=new (bool found,Hit hit)[3,Steps];
                float seed=w.seed;
                Parallel.For(0,3*Steps,Share,k=>
                {
                    int ring=k/Steps,i=k%Steps;
                    float turn=Mathf.Lerp(-.12f,Mathf.PI+.12f,i/(Steps-1f));
                    float wide=ring==1 ? 0 : (ring-1)*(.13f+.10f*Mathf.Abs(HullWound.Fold(new Vector3(turn*2.4f,ring,0),seed)));
                    float wander=.07f*Mathf.Sin(turn*3+seed);
                    bool found=Look(Eye(z)+Vector3.forward*(wide+wander),Ray(turn),out var hit) && hit.p.y>.95f;
                    rings[ring,i]=(found,hit);
                });
                // A run ends at a window, a doorway or the edge of a cupboard.
                bool Joined(int i)
                {
                    for(int r=0;r<3;r++)
                    {
                        if(!rings[r,i].found || !rings[r,i+1].found) return false;
                        if((rings[r,i].hit.p-rings[r,i+1].hit.p).sqrMagnitude>.34f*.34f) return false;
                    }
                    return (rings[0,i].hit.p-rings[2,i].hit.p).sqrMagnitude<.62f*.62f;
                }
                Vector3 Push(int i)
                {
                    float turn=Mathf.Lerp(-.12f,Mathf.PI+.12f,i/(Steps-1f));
                    float side=.45f+.55f*Mathf.Clamp01(Mathf.Cos(turn-anchor));
                    var hit=rings[1,i].hit;
                    float bend=HullWound.Fold(new Vector3(turn*1.9f,.4f,0),seed);
                    return hit.p+hit.n*(.004f+(eaten ? .012f : hit.p.y>2.15f ? .085f : .04f)*side*(1+bend))+Vector3.forward*(.075f*bend*side);
                }
                int parted=Mathf.Clamp(Mathf.RoundToInt((Mathf.Clamp(anchor,.35f,2.8f)+.12f)/(Mathf.PI+.24f)*(Steps-1)),4,Steps-6);
                for(int i=0;i+1<Steps;i++)
                {
                    if(!Joined(i)) continue;
                    Hit a=rings[0,i].hit,b=rings[0,i+1].hit,c=rings[2,i+1].hit,d=rings[2,i].hit;
                    Face(Cavity,a.p+a.n*.005f,b.p+b.n*.005f,c.p+c.n*.005f,d.p+d.n*.005f,a.n,0,0);
                    // The lip of the split lining turns up along both sides.
                    Lip(a,b,-1);
                    Lip(d,c,1);
                    if(i==parted || i==parted+1) continue; // where it broke
                    Vector3 p=Push(i),q=Push(i+1),n=rings[1,i].hit.n,m=rings[1,i+1].hit.n;
                    if(i==parted-1) q+=m*.055f+Vector3.forward*.05f;
                    if(i==parted+2) p+=n*.012f-Vector3.forward*.06f;
                    var half=Vector3.forward*.042f;
                    Quad(Oxide,Point(p-half,n,190,rot),Point(q-half,m,190,rot),Point(q+half,m,190,rot),Point(p+half,n,190,rot));
                    Face(Oxide,p-half-n*.09f,q-half-m*.09f,q-half,p-half,Vector3.back,120,rot);
                    Face(Oxide,p+half,q+half,q+half-m*.09f,p+half-n*.09f,Vector3.forward,120,rot);
                    if(!w.mended || i%9!=4) continue;
                    // Straps bolted across the splice.
                    var u=(q-p).normalized;
                    Slab(Strap,p+n*.012f,u*.055f,Vector3.forward*.19f,n,.014f);
                    foreach(int s in new[]{ -1,1 }) Slab(Oxide,p+n*.026f+Vector3.forward*(.15f*s),u*.016f,Vector3.forward*.016f,n,.012f);
                }
                if(w.mended)
                {
                    int i=parted;
                    if(Joined(i) && Joined(i+1) && Joined(i-1))
                    {
                        Vector3 p=Push(i-1),q=Push(i+2),n=rings[1,i].hit.n;
                        Slab(Strap,(p+q)*.5f+n*.02f,(q-p)*.62f,Vector3.forward*.05f,n,.018f);
                    }
                }
                void Lip(Hit from,Hit to,int side)
                {
                    float lift=w.mended ? .008f : .026f+.018f*HullWound.Fold(from.p*4,seed);
                    int slot=Slot(from.part);
                    var out_=Vector3.forward*(side*.055f);
                    Vector3 a=from.p+from.n*lift,b=to.p+to.n*lift,c=to.p+to.n*.002f+out_,d=from.p+from.n*.002f+out_;
                    var n=(from.n-Vector3.forward*side*.4f).normalized;
                    Quad(slot,Point(a,n,0,0,from.part),Point(b,n,0,0,from.part),Point(c,n,0,0,from.part),Point(d,n,0,0,from.part));
                }

                // Panels on both sides, thrown off by the frame as it moved.
                for(int k=0;k<12;k++)
                {
                    float luck=Mathf.Repeat(seed*1.7f+k*.618f,1);
                    float turn=Mathf.Lerp(.10f,Mathf.PI-.10f,(k+.5f)/12);
                    if(k==0) turn=Mathf.Clamp(anchor,.2f,Mathf.PI-.2f);
                    float open=w.mended ? .012f : k%3==1 ? .02f : .10f+.22f*luck;
                    Panel(z,turn,k%2==0 ? 1 : -1,.27f,.55f+.30f*luck,.50f,open,eaten);
                }
                if(w.mended) return;
                for(int k=0;k<13;k++)
                {
                    int i=Mathf.Clamp(parted+(int)((Mathf.Repeat(seed+k*.618f,1)-.5f)*44),1,Steps-3);
                    if(!Joined(i) || rings[1,i].hit.p.y<1.7f) continue;
                    Cable(rings[1,i].hit,k,seed);
                }
            }

            void Slab(int slot,Vector3 at,Vector3 x,Vector3 y,Vector3 n,float tall)
            {
                var top=n*tall;
                Face(slot,at-x-y+top,at+x-y+top,at+x+y+top,at-x+y+top,n,40,0);
                Face(slot,at-x-y,at+x-y,at+x-y+top,at-x-y+top,-y.normalized,40,0);
                Face(slot,at-x+y+top,at+x+y+top,at+x+y,at-x+y,y.normalized,40,0);
                Face(slot,at-x-y+top,at-x+y+top,at-x+y,at-x-y,-x.normalized,40,0);
                Face(slot,at+x-y,at+x+y,at+x+y+top,at+x-y+top,x.normalized,40,0);
            }

            // A sheet of the wall's own finish, sprung open towards the failure.
            void Panel(float z,float turn,int side,float gap,float length,float width,float open,bool eaten)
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

            void Cable(Hit from,int index,float seed)
            {
                const int Steps=12,Sides=6;
                float luck=Mathf.Repeat(seed*3.3f+index*.414f,1);
                // End above every head in the walkway, and lower beside a wall.
                float floor=Mathf.Abs(from.p.x)<2.5f ? 1.98f : 1.35f;
                float fall=Mathf.Min(.35f+.6f*luck,from.p.y-floor);
                if(fall<.08f) return;
                roots.Add(from.p);
                var start=from.p-from.n*.01f+Vector3.forward*(.10f*(luck-.5f));
                var sway=from.n*(.05f+.10f*luck)+Vector3.forward*(.16f*(Mathf.Repeat(luck*7,1)-.5f));
                float radius=index%3==0 ? .014f : .008f;
                int slot=index%4==1 ? Strap : Cavity,first=vertices.Count;
                Vector3 At(float t) => start+sway*(1.7f*t-.7f*t*t)+Vector3.down*(fall*t*(.35f+.65f*t))+Vector3.forward*(.018f*Mathf.Sin(t*8+index));
                for(int i=0;i<Steps;i++)
                {
                    float t=i/(Steps-1f);
                    var run=(At(t+.02f)-At(t-.02f)).normalized;
                    var x=Vector3.Cross(run,Mathf.Abs(run.z)<.8f ? Vector3.forward : Vector3.right).normalized;
                    var y=Vector3.Cross(run,x);
                    for(int k=0;k<Sides;k++)
                    {
                        float a=k*Mathf.PI*2/Sides;
                        var n=x*Mathf.Cos(a)+y*Mathf.Sin(a);
                        Point(At(t)+n*radius,n,0,0);
                    }
                }
                for(int i=1;i<Steps;i++)
                for(int k=0;k<Sides;k++)
                {
                    int a=first+(i-1)*Sides+k,b=first+(i-1)*Sides+(k+1)%Sides;
                    Quad(slot,a,b,b+Sides,a+Sides);
                }
                var end=At(1);
                for(int k=0;k<3;k++)
                {
                    var stray=new Vector3(Mathf.Sin(k*2.1f+index),-2.2f,Mathf.Cos(k*2.1f+index)).normalized*.045f;
                    var wide=Vector3.Cross(stray,Vector3.forward).normalized*.0022f;
                    Face(Oxide,end-wide,end+wide,end+stray+wide,end+stray-wide,Vector3.Cross(wide,stray).normalized,255,0);
                }
            }

            // A hard blow that the frame survived still springs the trim behind it.
            void Bump(in HullWound w,float z)
            {
                float turn=Mathf.Atan2(w.point.y-Eye(z).y,w.point.x);
                if(turn<-.4f) turn=turn<-Mathf.PI*.5f ? Mathf.PI-.15f : .15f; // from below, the walls open
                for(int k=0;k<4;k++)
                {
                    float luck=Mathf.Repeat(w.seed*1.3f+k*.618f,1);
                    Panel(z,Mathf.Clamp(turn+(k-1.5f)*.34f,.10f,Mathf.PI-.10f),k%2==0 ? 1 : -1,.05f,.42f+.25f*luck,.36f,
                        w.mended ? .010f : (.03f+.09f*luck)*Mathf.Lerp(.6f,1,w.wreck),false);
                }
            }
        }
    }
}
