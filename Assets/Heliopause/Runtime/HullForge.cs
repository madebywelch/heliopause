using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Heliopause
{
    sealed partial class HullPlating
    {
        // Geometry of one sheet under all of its wounds. Runs on a worker and
        // touches nothing that Unity owns.
        sealed class Forge
        {
            const float Step=.03f;
            readonly Sheet sheet;
            readonly Shape shape;
            readonly HullWound[] wounds;
            readonly Tears tears;
            readonly HullWalls walls;
            readonly Vector3 carried;
            readonly List<Vector3> rest,normal;
            readonly List<Color32> used; // null without a wear map
            List<Vertex> vertices;
            readonly List<int>[] faces;
            readonly List<(int slot,int a,int b,int c)> hot=new();
            readonly Dictionary<(int,int),int> middles=new(),seams=new();
            readonly Dictionary<(int,Plate),int> lifted=new();
            readonly Dictionary<int,int> floors=new(),backs=new(),brinks=new();
            readonly HashSet<(int,int)> rim=new();
            List<Vector3> outline=new(8),clipped=new(8);
            int Bare => faces.Length-2;
            int Dark => faces.Length-1;

            internal Forge(Sheet sheet,HullWound[] wounds,Tears tears,HullWalls walls)
            {
                this.sheet=sheet;
                this.tears=tears;
                this.walls=walls;
                shape=sheet.shape;
                this.wounds=Array.FindAll(wounds,w=>w.Near(sheet.reach) && Yields(sheet,w));
                if(sheet.core is Vector3 core) carried=HullWound.Move(core,this.wounds,walls,out _);
                rest=new List<Vector3>(shape.p);
                normal=new List<Vector3>(shape.n);
                if(shape.used!=null) used=new(shape.used);
                faces=new List<int>[shape.faces.Length+2];
                for(int i=0;i<faces.Length;i++) faces[i]=new List<int>(i<shape.faces.Length ? shape.faces[i].Length+1024 : 256);
            }

            // The skin folds round a drive. The drive itself goes where its middle
            // goes and only dents, so that it never flattens into the wing.
            Vector3 Move(Vector3 p,out HullWound.Wear wear)
            {
                if(sheet.door) return HullWound.Door(p,wounds,out wear);
                if(sheet.leaf) return HullWound.Leaf(p,wounds,out wear);
                const float Dent=.34f;
                var shift=HullWound.Move(p,wounds,walls,out wear);
                if(!sheet.core.HasValue) return shift;
                shift-=carried;
                float length=shift.magnitude;
                return carried+(length>1e-5f ? shift*(Dent*(float)Math.Tanh(length/Dent)/length) : Vector3.zero);
            }

            // The new normal follows two short steps along the skin, so every
            // hard edge of the rest shape stays hard.
            Vertex At(Vector3 p,Vector3 n)
            {
                var v=new Vertex { p=p,n=n,rest=p,batch=shape.batch };
                var shift=Move(p,out var wear);
                if(shift==Vector3.zero && wear.crush+wear.soil+wear.eaten==0) return v;
                var side=Vector3.Cross(n,Mathf.Abs(n.y)<.8f ? Vector3.up : Vector3.right).normalized;
                var up=Vector3.Cross(n,side);
                var a=side*Step+Move(p+side*Step,out _)-shift;
                var b=up*Step+Move(p+up*Step,out _)-shift;
                var turned=Vector3.Cross(a,b);
                if(Vector3.Dot(turned,n)>0) v.n=turned.normalized;
                v.p=p+shift;
                Mark(ref v,wear);
                return v;
            }

            static byte Unit(float x) => (byte)(255*Mathf.Clamp01(x)+.5f);
            internal static void Mark(ref Vertex v,in HullWound.Wear wear)
            {
                v.wear=new Color32(Unit(wear.crush),Unit(wear.scrape),Unit(wear.eaten),Unit(wear.soil));
                v.dust=wear.dust;
                v.way=new Color32(Unit(.5f+.5f*wear.way.x),Unit(.5f+.5f*wear.way.y),Unit(.5f+.5f*wear.way.z),Unit(wear.burnt));
            }

            internal Cut Build(int state,HullPuncture[] holes,HullPuncture.Sleeve sleeve)
            {
                Sort();
                // Its box reaches into the damage but none of its metal does.
                if(hot.Count==0 && !Array.Exists(holes,h=>h.Near(sheet.reach))) return new Cut { sheet=sheet,state=state };
                if(sheet.shell) Split();
                vertices=new List<Vertex>(rest.Count+hot.Count/2+1024);
                for(int i=0;i<shape.p.Length;i++) vertices.Add(new Vertex { p=rest[i],n=normal[i],rest=rest[i],batch=shape.batch,used=used?[i]??default });
                for(int i=shape.p.Length;i<rest.Count;i++) vertices.Add(default);
                var bent=new List<int>(hot.Count);
                var seen=new bool[rest.Count];
                foreach(var (_,a,b,c) in hot)
                {
                    if(!seen[a]) { seen[a]=true; bent.Add(a); }
                    if(!seen[b]) { seen[b]=true; bent.Add(b); }
                    if(!seen[c]) { seen[c]=true; bent.Add(c); }
                }
                Parallel.For(0,(bent.Count+255)/256,Share,block=>
                {
                    for(int k=block*256;k<Math.Min(bent.Count,(block+1)*256);k++)
                        {
                        var v=At(rest[bent[k]],normal[bent[k]]);
                        if(used!=null) v.used=used[bent[k]];
                        vertices[bent[k]]=v;
                    }
                });
                if(sheet.shell) Plating();
                else Trim();
                // Nothing of the outside ever shows in a room.
                for(int i=0;i<vertices.Count;i++)
                {
                    var v=vertices[i];
                    var behind=walls.Behind(v.rest,v.p);
                    if(behind==v.p) continue;
                    v.p=behind;
                    vertices[i]=v;
                }
                bool lined=sheet.shell || sheet.leaf;
                Pierce(vertices,faces,holes,sheet.reach,lined ? shape.faces.Length : 0,lined ? sleeve : null);
                var bounds=new Bounds(vertices[0].p,Vector3.zero);
                foreach(var v in vertices) bounds.Encapsulate(v.p);
                var cut=new Cut { sheet=sheet,state=state,vertices=vertices,faces=faces,bounds=bounds };
                if(sheet.leaf) Line(cut,sleeve);
                return cut;
            }

            // Leave distant metal alone and cut the rest finely enough to fold.
            void Sort()
            {
                for(int k=0;k<shape.faces.Length;k++)
                {
                    var face=shape.faces[k];
                    for(int i=0;i<shape.boxes[k].Length;i++)
                    {
                        int end=Math.Min(face.Length,(i+1)*Batch);
                        bool near=false,whole=sheet.core.HasValue;
                        foreach(var w in wounds) near|=w.Near(shape.boxes[k][i]);
                        for(int j=i*Batch;j<end;j+=3)
                        {
                            int a=face[j],b=face[j+1],c=face[j+2];
                            bool reached=whole;
                            if(near)
                            {
                                var box=new Bounds(rest[a],Vector3.zero);
                                box.Encapsulate(rest[b]);
                                box.Encapsulate(rest[c]);
                                foreach(var w in wounds) reached|=w.Near(box);
                            }
                            if(reached) Refine(k,a,b,c);
                            else { faces[k].Add(a); faces[k].Add(b); faces[k].Add(c); }
                        }
                    }
                }
            }

            // Whether an edge is cut depends on that edge alone. Its two
            // triangles always agree and no crack can open between them.
            float Excess(int i,int j)
            {
                var a=rest[i];
                var ab=rest[j]-a;
                float length=ab.magnitude,limit=float.PositiveInfinity;
                if(length<.055f) return 0;
                foreach(var w in wounds)
                {
                    var p=a+ab*Mathf.Clamp01(Vector3.Dot(w.point-a,ab)/(length*length));
                    if(w.kind==HullWound.Kind.Frame)
                    {
                        float dz=Mathf.Max(0,Mathf.Max(Mathf.Min(a.z,rest[j].z)-w.point.z,w.point.z-Mathf.Max(a.z,rest[j].z)));
                        if(dz<HullWound.Belt) limit=Mathf.Min(limit,dz<.3f ? .070f : .085f+.10f*dz/HullWound.Belt);
                        continue;
                    }
                    float r=(p-w.point).magnitude/w.Reach;
                    if(r>=1) continue;
                    float fine=w.kind==HullWound.Kind.Eaten ? .060f : w.torn && r<.25f ? .058f : .078f;
                    limit=Mathf.Min(limit,fine+.10f*Mathf.Max(0,r-.35f));
                }
                return length-limit;
            }

            // A sliver on the very edge of a wound is cut in turns for ever, for its
            // edges disagree by a rounding about whether they are in it. That took the
            // whole game down after a belly landing. Nobody sees a triangle so thin.
            static bool Sliver(Vector3 a,Vector3 b,Vector3 c) => Vector3.Cross(b-a,c-a).sqrMagnitude<1e-11f;
            const int Finest=48;
            void Refine(int slot,int a,int b,int c,int level=0)
            {
                float ab=Excess(a,b),bc=Excess(b,c),ca=Excess(c,a);
                if(!(ab>0 || bc>0 || ca>0) || level>=Finest || Sliver(rest[a],rest[b],rest[c])) { hot.Add((slot,a,b,c)); return; }
                if(bc>ab && bc>=ca) (a,b,c)=(b,c,a);
                else if(ca>ab) (a,b,c)=(c,a,b);
                int m=Between(middles,a,b,.5f);
                Refine(slot,a,m,c,level+1);
                Refine(slot,m,b,c,level+1);
            }

            int Between(Dictionary<(int,int),int> cuts,int a,int b,float t)
            {
                if(a>b) { (a,b)=(b,a); t=1-t; }
                if(cuts.TryGetValue((a,b),out int m)) return m;
                cuts.Add((a,b),m=rest.Count);
                rest.Add(Vector3.Lerp(rest[a],rest[b],t));
                normal.Add(Vector3.Lerp(normal[a],normal[b],t).normalized);
                used?.Add(Color32.Lerp(used[a],used[b],t));
                return m;
            }

            // Cut along the joints of every torn plate, right across the hot
            // metal, so its neighbours keep whole edges.
            void Split()
            {
                var planes=new HashSet<(int axis,float at)>();
                // Flank and crown plates meet where the skin turns through 45 degrees.
                if(tears.open.Count>0) planes.Add((3,0));
                foreach(var plate in tears.open)
                {
                    planes.Add((2,plate.zA));
                    planes.Add((2,plate.zB));
                    int axis=plate.side<2 ? 1 : 0;
                    planes.Add((axis,plate.uA));
                    planes.Add((axis,plate.uB));
                }
                // Which side each vertex is on, once for every plane. A crash opens
                // dozens of plates, and most planes miss most of the triangles.
                var side=new float[2*rest.Count+1024];
                foreach(var (axis,at) in planes)
                {
                    int known=rest.Count;
                    if(side.Length<known) side=new float[2*known];
                    bool over=false,under=false;
                    for(int i=0;i<known;i++)
                    {
                        var p=axis==3 ? normal[i] : rest[i];
                        float d=axis==0 ? p.x-at : axis==1 ? p.y-at : axis==2 ? p.z-at : Mathf.Abs(p.x)-Mathf.Abs(p.y);
                        if(Mathf.Abs(d)<.0004f) d=0;
                        side[i]=d;
                        over|=d>0;
                        under|=d<0;
                    }
                    if(!over || !under) continue;
                    seams.Clear();
                    int count=hot.Count;
                    for(int i=0;i<count;i++)
                    {
                        var (slot,a,b,c)=hot[i];
                        for(int turn=0;turn<3;turn++,(a,b,c)=(b,c,a))
                        {
                            float x=side[a],y=side[b],z=side[c];
                            if(x*y<0)
                            {
                                int m=Between(seams,a,b,x/(x-y));
                                if(z*x<0)
                                {
                                    int k=Between(seams,c,a,z/(z-x));
                                    hot[i]=(slot,a,m,k);
                                    hot.Add((slot,m,b,c));
                                    hot.Add((slot,m,c,k));
                                }
                                else if(z==0)
                                {
                                    hot[i]=(slot,a,m,c);
                                    hot.Add((slot,m,b,c));
                                }
                                else continue; // The corner alone on its side comes up in another turn.
                                break;
                            }
                        }
                    }
                }
            }

            void Plating()
            {
                foreach(var (slot,a,b,c) in hot)
                {
                    var p=(rest[a]+rest[b]+rest[c])/3;
                    var n=normal[a]+normal[b]+normal[c];
                    var plate=tears.Find(p,n);
                    float eaten=(vertices[a].wear.b+vertices[b].wear.b+vertices[c].wear.b)/765f;
                    bool hole=tears.Pierced(p) || tears.Eaten(eaten,p);
                    if(plate==null && !hole || !walls.Outer(p,n.normalized)) { Add(slot,a,b,c); continue; }
                    Behind(a,b,c,plate);
                    if(hole || plate.gone) continue;
                    int x=Lift(a,plate),y=Lift(b,plate),z=Lift(c,plate);
                    Add(slot,x,y,z);
                    Add(Bare,Back(x,plate),Back(z,plate),Back(y,plate));
                }
                foreach(var (a,b) in rim)
                {
                    int c=Floor(a),d=Floor(b),e=Brink(a),f=Brink(b);
                    Add(Dark,e,f,d);
                    Add(Dark,e,d,c);
                }
            }

            void Add(int slot,int a,int b,int c)
            {
                faces[slot].Add(a);
                faces[slot].Add(b);
                faces[slot].Add(c);
            }

            int Lift(int i,Plate plate)
            {
                if(lifted.TryGetValue((i,plate),out int m)) return m;
                lifted.Add((i,plate),m=vertices.Count);
                vertices.Add(Curl(vertices[i],plate));
                return m;
            }

            // Rolled back from its hinge like the lid of a tin.
            Vertex Curl(Vertex v,Plate plate)
            {
                var n=normal.Count>0 ? plate.normal : Vector3.up;
                float run=plate.Run(v.rest);
                var foot=v.rest-plate.along*run;
                float bend=plate.angle*run/plate.length,radius=plate.length/plate.angle;
                float buckle=.045f*plate.angle*run/plate.length*HullWound.Fold(v.rest*1.6f,2.1f);
                var own=v.n;
                v.p=foot+Move(foot,out _)+plate.along*(radius*Mathf.Sin(bend))+n*(radius*(1-Mathf.Cos(bend))+.010f+buckle);
                float x=Vector3.Dot(own,plate.along),y=Vector3.Dot(own,n);
                float sin=Mathf.Sin(bend),cos=Mathf.Cos(bend);
                v.n=(own+plate.along*(x*(cos-1)-y*sin)+n*(x*sin+y*(cos-1))).normalized;
                return v;
            }

            // The thickness follows the roll of the plate. Vertices that share a
            // place can differ in normal, and going by those opened a crack
            // along every triangle.
            int Back(int front,Plate plate)
            {
                if(backs.TryGetValue(front,out int m)) return m;
                backs.Add(front,m=vertices.Count);
                var v=vertices[front];
                float bend=plate.angle*plate.Run(v.rest)/plate.length;
                v.p-=(plate.normal*Mathf.Cos(bend)-plate.along*Mathf.Sin(bend))*.007f;
                v.n=-v.n;
                v.wear.g=v.wear.a=v.way.a=0;
                vertices.Add(v);
                return m;
            }

            // The top of a cut edge. Paint and scrapes stay on the face, or they
            // would smear down the edge.
            int Brink(int i)
            {
                if(brinks.TryGetValue(i,out int m)) return m;
                brinks.Add(i,m=vertices.Count);
                var v=vertices[i];
                v.wear=default;
                v.way.a=0;
                vertices.Add(v);
                return m;
            }

            // What shows through an opening: a dark cavity in front of the
            // pressure liner, with the frames and a stringer still crossing it.
            void Behind(int a,int b,int c,Plate plate)
            {
                Add(Dark,Floor(a),Floor(b),Floor(c));
                Edge(a,b);
                Edge(b,c);
                Edge(c,a);
                if(plate!=null)
                {
                    float span=(plate.zB-plate.zA)/3;
                    Bar(a,b,c,2,plate.zA+span,.030f,.022f,.13f);
                    Bar(a,b,c,2,plate.zB-span,.030f,.022f,.13f);
                    Bar(a,b,c,plate.side<2?1:0,.5f*(plate.uA+plate.uB),.022f,.040f,.10f);
                }
                else
                {
                    float f=HullWound.Frames(rest[a].z)*3;
                    float z=rest[a].z+(Mathf.Round(f)-f)/(2.22f+.54f*Mathf.Cos(rest[a].z*1.13f));
                    Bar(a,b,c,2,z,.030f,.022f,.12f);
                }
            }

            void Edge(int a,int b)
            {
                if(!rim.Remove((b,a))) rim.Add((a,b));
            }

            float Room(Vector3 p) => walls.Clearance(p);

            int Floor(int i)
            {
                if(floors.TryGetValue(i,out int m)) return m;
                floors.Add(i,m=vertices.Count);
                var v=vertices[i];
                v.p=Sunk(i,.17f);
                v.rest=Sunk(rest[i],i,.17f);
                v.wear=default;
                v.way.a=0;
                vertices.Add(v);
                return m;
            }

            // The dark floor and the feet of the bars use most of a thin wall. The faces
            // of the bars stop well before it, or they would flicker in one plane.
            const float Deep=.8f,Proud=.5f;
            Vector3 Sunk(int i,float depth,float share=Deep) => Sunk(vertices[i].p,i,depth,share);
            // Also from the rest shape, so that the walls know it lies behind its plate.
            Vector3 Sunk(Vector3 p,int i,float depth,float share=Deep) => p-normal[i]*Mathf.Min(depth,share*Mathf.Max(.0125f,Room(p)));

            void Bar(int a,int b,int c,int axis,float at,float half,float top,float foot)
            {
                float x=rest[a][axis],y=rest[b][axis],z=rest[c][axis];
                if(Mathf.Min(x,Mathf.Min(y,z))>at+half || Mathf.Max(x,Mathf.Max(y,z))<at-half) return;
                // Clip to the width of the flange, carrying weights of a, b, c.
                outline.Clear();
                outline.Add(Vector3.right);
                outline.Add(Vector3.up);
                outline.Add(Vector3.forward);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    clipped.Clear();
                    for(int i=0;i<outline.Count;i++)
                    {
                        var p=outline[i];
                        var q=outline[(i+1)%outline.Count];
                        float dp=half-sign*(p.x*x+p.y*y+p.z*z-at),dq=half-sign*(q.x*x+q.y*y+q.z*z-at);
                        if(dp>=0) clipped.Add(p);
                        if(dp*dq<0) clipped.Add(Vector3.Lerp(p,q,dp/(dp-dq)));
                    }
                    (outline,clipped)=(clipped,outline);
                    if(outline.Count<3) return;
                }
                Vector3 upA=Sunk(a,top,Proud),upB=Sunk(b,top,Proud),upC=Sunk(c,top,Proud),lowA=Sunk(a,foot),lowB=Sunk(b,foot),lowC=Sunk(c,foot);
                var n=(normal[a]+normal[b]+normal[c]).normalized;
                Vertex Corner(Vector3 w,bool low,Vector3 facing)
                {
                    var v=vertices[a];
                    v.p=low ? lowA*w.x+lowB*w.y+lowC*w.z : upA*w.x+upB*w.y+upC*w.z;
                    float depth=low ? foot : top,share=low ? Deep : Proud;
                    v.rest=Sunk(rest[a],a,depth,share)*w.x+Sunk(rest[b],b,depth,share)*w.y+Sunk(rest[c],c,depth,share)*w.z;
                    v.n=facing;
                    v.wear=new Color32((byte)(v.wear.r/2),0,v.wear.b,(byte)(v.wear.a/3));
                    v.way.a=0;
                    return v;
                }
                int first=vertices.Count;
                foreach(var w in outline) vertices.Add(Corner(w,false,n));
                for(int i=2;i<outline.Count;i++) Add(Bare,first,first+i-1,first+i);
                for(int i=0;i<outline.Count;i++)
                {
                    var p=outline[i];
                    var q=outline[(i+1)%outline.Count];
                    float dp=p.x*x+p.y*y+p.z*z-at,dq=q.x*x+q.y*y+q.z*z-at;
                    if(Mathf.Abs(Mathf.Abs(dp)-half)>.0005f || Mathf.Abs(dp-dq)>.0005f) continue;
                    var facing=Vector3.zero;
                    facing[axis]=Mathf.Sign(dp);
                    int s=vertices.Count;
                    vertices.Add(Corner(p,false,facing));
                    vertices.Add(Corner(q,false,facing));
                    vertices.Add(Corner(q,true,facing));
                    vertices.Add(Corner(p,true,facing));
                    Add(Bare,s,s+1,s+2);
                    Add(Bare,s,s+2,s+3);
                }
            }

            // Bolts, vents, lamps and seams. Small ones move, hang or fall off
            // as a whole. Long ones break with the plate that carried them.
            void Trim()
            {
                if(sheet.door || sheet.leaf || sheet.core.HasValue)
                {
                    foreach(var (slot,a,b,c) in hot) Add(slot,a,b,c);
                    return;
                }
                var weld=new Dictionary<Vector3,int>();
                var root=new int[rest.Count];
                for(int i=0;i<root.Length;i++) root[i]=-1;
                int Find(int i)
                {
                    if(root[i]<0)
                    {
                        if(!weld.TryGetValue(rest[i],out int same)) weld.Add(rest[i],same=i);
                        root[i]=same;
                    }
                    while(root[i]!=i)
                    {
                        if(root[root[i]]<0) root[root[i]]=root[i];
                        i=root[i]=root[root[i]];
                    }
                    return i;
                }
                foreach(var (_,a,b,c) in hot)
                {
                    int r=Find(a);
                    root[Find(b)]=r;
                    root[Find(c)]=r;
                }
                var parts=new Dictionary<int,Bounds>();
                foreach(var (_,a,b,c) in hot)
                {
                    int r=Find(a);
                    if(!parts.TryGetValue(r,out var box)) box=new Bounds(rest[a],Vector3.zero);
                    box.Encapsulate(rest[a]);
                    box.Encapsulate(rest[b]);
                    box.Encapsulate(rest[c]);
                    parts[r]=box;
                }
                foreach(var (slot,a,b,c) in hot)
                {
                    var box=parts[Find(a)];
                    bool small=box.size.sqrMagnitude<.9f*.9f;
                    var p=small ? box.center : (rest[a]+rest[b]+rest[c])/3;
                    if(tears.Pierced(p)) continue;
                    Move(p,out var wear);
                    if(tears.Eaten(wear.eaten,p)) continue;
                    // Paint lies on its plate, also where that plate curves away.
                    var plate=(sheet.plate && !small ? tears.Find(p,normal[a]+normal[b]+normal[c]) : null) ?? tears.Under(p);
                    if(plate!=null)
                    {
                        if(plate.gone || !small) continue;
                        Add(slot,Lift(a,plate),Lift(b,plate),Lift(c,plate));
                        continue;
                    }
                    float luck=Mathf.Repeat(p.x*12.9898f+p.y*78.233f+p.z*37.719f,1);
                    if(small && wear.crush>.55f && luck<1.1f*(wear.crush-.45f)) continue;
                    Add(slot,a,b,c);
                }
            }
        }
    }
}
