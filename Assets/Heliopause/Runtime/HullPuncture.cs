using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The size of a tear, from the blow alone. A straight blow bursts the sheet in a short
    // star. The flatter and faster the hull slid, the longer it is ripped along its way.
    internal readonly struct HullGash
    {
        internal readonly Vector3 Along; // half of its length, the way the hull slid
        internal readonly float Wide;    // half of its width
        internal HullGash(Vector3 along,float wide) { Along=along; Wide=wide; }
        internal bool Any => Wide>0;
        // From 0 for a finger to 1 for a tear that a man could reach through.
        internal float Size => Mathf.Clamp01((Mathf.Sqrt(Along.magnitude*Wide)-.03f)/.16f);

        internal static HullGash Of(in HullDamage.StrikeRecord hit)
        {
            var inward=hit.Normal.normalized;
            // Blows from before build 0370 keep the hand-sized holes that they made.
            if(!hit.Torn) return Round(inward,Mathf.InverseLerp(30,75,hit.Speed),hit.Point);
            var slide=Vector3.ProjectOnPlane(hit.Slide,inward);
            float run=slide.magnitude, flat=run/(run+1.2f*hit.Speed);
            float wide=Mathf.Lerp(.010f,.095f,1-Mathf.Exp(-hit.Speed/38));
            float half=1.35f*wide+.62f*flat*(1-Mathf.Exp(-run/32));
            var course=run>.05f ? slide/run : Course(inward,hit.Point);
            // The leaf of a door ends the tear at its own rim.
            if(hit.OuterDoor) half=Mathf.Min(half,VanWalls.LeafRoom(hit.Point,course));
            return new(course*half,wide);
        }
        internal static HullGash Round(Vector3 inward,float size,Vector3 at)
        {
            float wide=.048f+.010f*size;
            return new(Course(inward,at)*(1.2f*wide),wide);
        }
        // A blow that the glass held. Its cracks run out from a point.
        internal static HullGash Star(Vector3 inward,Vector3 at) => new(Course(inward,at)*.036f,.03f);
        // The rubber of a door parts along the jamb.
        internal static HullGash Rim(Vector3 inward) => new(Vector3.ProjectOnPlane(Vector3.up,inward).normalized*.10f,.026f);

        static Vector3 Course(Vector3 inward,Vector3 at)
        {
            var x=Vector3.ProjectOnPlane(Mathf.Abs(inward.y)>.9f ? Vector3.forward : Vector3.up,inward).normalized;
            float turn=at.x*3.1f+at.y*7.7f+at.z*1.9f;
            return x*Mathf.Cos(turn)+Vector3.Cross(inward,x)*Mathf.Sin(turn);
        }
    }

    // A puncture as it is seen: one ragged tear straight through every sheet between
    // the open air and the room. It follows from the wound alone, so the outside, the
    // inside, a saved game and a guest all cut the same place.
    internal sealed class HullPuncture
    {
        const int Rows=4;
        readonly Vector3 at,axis,x,y;
        readonly float length,seed;
        // Stations along the tear, its two edges there, which way is out and how long the torn tongue is.
        readonly float[] u;
        readonly float[][] edge={ null,null }, tongue={ null,null };
        readonly Vector2[][] away={ null,null };
        readonly float left,right,top,bottom;
        readonly HullGash gash;
        // At the rim of a door, where the leaf is cut together with its frame.
        internal readonly bool Gasket;
        // Through the leaf of a side door and nothing else, in the pose of the shut door.
        internal readonly bool Leaf;
        // Through a window. Shut, foam holds the shards or it never broke, and only the cracks show.
        internal readonly bool Pane,Shut;
        readonly float star; // how badly it cracked without a hole, 0 for one that has or had one
        internal bool Whole => star>0;
        internal int State => HashCode.Combine(at,axis,length,gash.Along,gash.Wide,Shut,star);

        HullPuncture(Vector3 at,Vector3 inner,Vector3 inward,in HullGash gash,float seed,bool gasket,bool pane=false,bool shut=false,float star=0,bool leaf=false)
        {
            this.star=star;
            Leaf=leaf;
            this.at=at;
            this.seed=seed;
            this.gash=gash;
            Gasket=gasket;
            Pane=pane;
            Shut=shut || star>0;
            axis=inner-at;
            length=axis.magnitude;
            if(length>.04f && Vector3.Dot(axis,inward)>0) axis/=length;
            else (axis,length)=(inward,.10f);
            x=Vector3.ProjectOnPlane(gash.Along,axis);
            if(x.sqrMagnitude<1e-8f) x=Vector3.ProjectOnPlane(Mathf.Abs(axis.y)>.9f ? Vector3.forward : Vector3.up,axis);
            x.Normalize();
            y=Vector3.Cross(axis,x);

            float half=gash.Along.magnitude, wide=gash.Wide, lean=Mathf.Clamp01(half/wide/2.5f-.5f);
            int n=Mathf.Clamp(Mathf.RoundToInt(2*half/(pane ? .030f : .036f)),8,26);
            u=new float[n+1];
            for(int side=0;side<2;side++) (edge[side],tongue[side],away[side])=(new float[n+1],new float[n+1],new Vector2[n+1]);
            for(int k=0;k<=n;k++)
            {
                bool tip=k==0 || k==n;
                float s=-1+(2*k+(tip ? 0 : (pane ? 1.4f : .9f)*(Hash(k*1.37f)-.5f)))/n;
                u[k]=s*half;
                // Widest where it began, and it runs out in a wandering crack.
                float body=tip ? 0 : wide*Mathf.Pow(1-Mathf.Pow(Mathf.Abs(s),2.2f),.8f)*(1+.28f*lean*s);
                float drift=tip ? 0 : wide*lean*(1-s*s*s*s)*(.55f*Mathf.Sin(2.6f*s+seed)+.30f*(Hash(k*2.11f+4)-.5f));
                for(int side=0;side<2;side++)
                {
                    float luck=Hash(k*.731f+9*side);
                    float tooth=pane ? .38f+.74f*luck : (k+side)%2==0 ? .88f+.24f*luck : .62f+.28f*luck;
                    edge[side][k]=drift+(side==0 ? 1 : -1)*body*tooth;
                    float share=((k+side)%3) switch { 0=>.25f+.20f*luck, 1=>.75f+.45f*luck, _=>.45f+.30f*luck };
                    tongue[side][k]=tip ? .006f : .006f+share*Mathf.Min(1.2f*body,.075f);
                }
            }
            for(int side=0;side<2;side++)
            {
                Vector2 Normal(int k) => (new Vector2(edge[side][k]-edge[side][k+1],u[k+1]-u[k])*(side==0 ? 1 : -1)).normalized;
                for(int k=1;k<n;k++) away[side][k]=(Normal(k-1)+Normal(k)).normalized;
                (away[side][0],away[side][n])=(Vector2.left,Vector2.right);
            }
            (left,right)=(-half,half);
            (top,bottom)=(Mathf.Max(edge[0]),Mathf.Min(edge[1]));
        }

        internal static HullPuncture[] Of(HullWound[] wounds,List<HullDamage.Opening> gaskets,HullWalls walls)
        {
            if(walls==null || gaskets.Count==0 && !Array.Exists(wounds,Shows)) return Array.Empty<HullPuncture>();
            var buckles=HullBuckle.Of(wounds,walls);
            var found=new List<HullPuncture>();
            for(int i=0;i<wounds.Length;i++)
            {
                var w=wounds[i];
                if(!Shows(w)) continue;
                // The leak was measured when the blow fell, before any later one.
                var outer=w.pane ? w.point : w.point+HullWound.Move(w.point,wounds.AsSpan(0,i+1),walls,out _);
                var inner=walls.Inside(outer);
                found.Add(new(outer,inner+HullBuckle.Move(inner,buckles,walls),w.inward,w.gash,w.seed,false,w.pane,w.mended,Cracks(w)));
            }
            foreach(var hole in gaskets)
            {
                var inner=walls.Inside(hole.Point,true);
                found.Add(new(hole.Point,inner+HullBuckle.Move(inner,buckles,walls),hole.Normal.normalized,hole.Gash,hole.Point.y+hole.Point.z,true));
            }
            return found.ToArray();
        }
        // The paint of the leaf comes in less than half way to its inner face, so its holes
        // stay where the blows fell.
        internal static HullPuncture[] OfLeaf(List<HullWound> blows,HullWalls walls)
        {
            var found=new List<HullPuncture>();
            foreach(var w in blows)
                if(Shows(w)) found.Add(new(w.point,walls.LeafInside(w.point),w.inward,w.gash,w.seed,false,w.pane,w.mended,Cracks(w),true));
            return found.ToArray();
        }
        // Where a window begins to break, its cracks are those of the smallest hole.
        static float Cracks(in HullWound w) => w.torn ? 0 : Mathf.Lerp(.2f,.55f,Mathf.InverseLerp(HullWound.Crazing,13,w.speed));
        static bool Shows(HullWound w) => w.kind==HullWound.Kind.Blow && (w.pane || w.torn && !w.mended);

        internal bool Near(in Bounds b)
        {
            float reach=.5f*length+right+.36f;
            return b.SqrDistance(at+axis*(.5f*length))<reach*reach;
        }

        // For the cracks round it: metres from the tear with its length pressed together,
        // so that they run out from the whole of it. The last two are the size and the harm.
        internal Vector2 Chart(Vector3 p) => new(Vector3.Dot(p-at,x)*Mathf.Max(.6f,1.35f*gash.Wide/right),Vector3.Dot(p-at,y));
        internal Vector4 Fault => Whole ? new(0,0,0,star) : new(0,0,Shut ? .02f : 1.6f*gash.Wide,Mathf.Lerp(.55f,1,gash.Size));
        internal float Away(Vector3 p) => (p-at).sqrMagnitude;
        // Not the window across the room.
        internal bool Reaches(Vector3 p) => Mathf.Abs(Vector3.Dot(p-at,axis))<.9f;

        // What a worker cuts: corners by number, with whatever paint they carry.
        internal abstract class Stock
        {
            internal abstract Vector3 Place(int i);
            internal abstract Vector3 Normal(int i);
            // A corner between three others, moved to p. Torn runs from 0 to 1 at a bare edge.
            internal abstract int Add(int a,int b,int c,Vector3 share,Vector3 p,Vector3 n,float torn);
        }

        // Insulation in the wall of the hole, between skin and lining.
        internal sealed class Sleeve
        {
            internal readonly List<Vector3> p=new(),n=new();
            internal readonly List<int> faces=new();
            internal void Take(Sleeve other)
            {
                int first=p.Count;
                p.AddRange(other.p);
                n.AddRange(other.n);
                foreach(int i in other.faces) faces.Add(first+i);
            }
        }

        float Hash(float t) { t=Mathf.Sin((seed+t)*12.9898f)*43758.547f; return t-Mathf.Floor(t); }

        // Between two stations: the way out of the hole, and how long the tongue is.
        Vector3 Out(int k,int side,float along,out float reach)
        {
            float t=Mathf.InverseLerp(u[k],u[k+1],along);
            reach=Mathf.Lerp(tongue[side][k],tongue[side][k+1],t);
            var o=Vector2.Lerp(away[side][k],away[side][k+1],t).normalized;
            return x*o.x+y*o.y;
        }

        // Metres outside one side of the slice between two stations: aft, fore and the two edges.
        float Past(Vector3 q,int k,int side)
        {
            if(side==0) return u[k]-q.x;
            if(side==1) return q.x-u[k+1];
            var line=edge[side-2];
            float run=u[k+1]-u[k],rise=line[k+1]-line[k];
            float over=((q.y-line[k])*run-(q.x-u[k])*rise)/Mathf.Sqrt(run*run+rise*rise);
            return side==2 ? over : -over;
        }

        // Cuts the tear out of one list of triangles, slice by slice, for its outline is
        // not convex. Skin and lining bend the way the blow went, and their insulation
        // meets half way. Glass breaks off square.
        internal void Cut(Stock stock,List<int> face,bool lining,bool bends,List<int> under,Sleeve sleeve,bool glass=false)
        {
            if(Shut) return;
            if(Pane) sleeve=null;
            // Nothing stands behind a window but the helm, which stays whole.
            float low=-.30f, high=length+(Pane ? .06f : Gasket ? .30f : Leaf ? .15f : lining ? .10f : .35f);
            var fresh=new List<int>();
            var kept=new List<List<Vector3>>();
            var spare=new List<List<Vector3>>();
            var offs=new List<List<Vector3>>();
            var pieces=new List<(List<Vector3> shape,int k,bool lining)>();
            for(int f=face.Count-3;f>=0;f-=3)
            {
                int a=face[f],b=face[f+1],c=face[f+2];
                Vector3 pa=stock.Place(a)-at,pb=stock.Place(b)-at,pc=stock.Place(c)-at;
                Vector3 A=Flat(pa),B=Flat(pb),C=Flat(pc);
                Vector3 least=Vector3.Min(A,Vector3.Min(B,C)), most=Vector3.Max(A,Vector3.Max(B,C));
                if(least.x>right || most.x<left || least.y>top || most.y<bottom || least.z>high || most.z<low) continue;
                // Shares of a, b and c. What a slice leaves over goes on to the next one.
                Vector3 At(Vector3 w) => A*w.x+B*w.y+C*w.z;
                kept.Clear();
                pieces.Clear();
                kept.Add(new() { Vector3.right,Vector3.up,Vector3.forward });
                for(int k=0;k<u.Length-1;k++)
                {
                    if(least.x>u[k+1] || most.x<u[k]) continue;
                    spare.Clear();
                    foreach(var whole in kept)
                    {
                        var hole=whole;
                        offs.Clear();
                        for(int side=0;side<4 && hole.Count>=3;side++)
                        {
                            List<Vector3> next=new(hole.Count+1),off=null;
                            for(int i=0;i<hole.Count;i++)
                            {
                                Vector3 p=hole[i],q=hole[(i+1)%hole.Count];
                                float dp=Past(At(p),k,side),dq=Past(At(q),k,side);
                                if(dp<=0) next.Add(p); else (off??=new()).Add(p);
                                if(dp<=0==dq<=0) continue;
                                var m=Vector3.Lerp(p,q,dp/(dp-dq));
                                next.Add(m);
                                (off??=new()).Add(m);
                            }
                            if(off?.Count>=3) offs.Add(off);
                            hole=next;
                        }
                        float depth=0,area=0;
                        for(int i=0;i<hole.Count;i++) depth+=At(hole[i]).z/hole.Count;
                        for(int i=2;i<hole.Count;i++) area+=Vector3.Cross(At(hole[i-1])-At(hole[0]),At(hole[i])-At(hole[0])).magnitude;
                        if(hole.Count<3 || area<1e-9f || depth<low || depth>high) { spare.Add(whole); continue; }
                        spare.AddRange(offs);
                        pieces.Add((hole,k,Gasket || Leaf ? depth>.5f*length : lining));
                    }
                    (kept,spare)=(spare,kept);
                }
                if(pieces.Count==0) continue;

                int last=face.Count-3;
                (face[f],face[f+1],face[f+2])=(face[last],face[last+1],face[last+2]);
                face.RemoveRange(last,3);
                Vector3 na=stock.Normal(a),nb=stock.Normal(b),nc=stock.Normal(c);
                foreach(var part in kept)
                {
                    int first=Corner(part[0]),before=Corner(part[1]);
                    for(int i=2;i<part.Count;i++)
                    {
                        int now=Corner(part[i]);
                        fresh.Add(first); fresh.Add(before); fresh.Add(now);
                        before=now;
                    }
                }
                int Corner(Vector3 w)
                {
                    if(w.x>=1) return a;
                    if(w.y>=1) return b;
                    if(w.z>=1) return c;
                    return stock.Add(a,b,c,w,at+pa*w.x+pb*w.y+pc*w.z,(na*w.x+nb*w.y+nc*w.z).normalized,0);
                }
                if(!bends && !glass && sleeve==null) continue;
                // A web that stands along the hole is only cut.
                float facing=Vector3.Dot(Vector3.Cross(pb-pa,pc-pa).normalized,axis);
                if(Mathf.Abs(facing)<.4f) continue;
                foreach(var (hole,k,deep) in pieces)
                    for(int i=0;i<hole.Count;i++)
                    {
                        Vector3 p=hole[i],q=hole[(i+1)%hole.Count];
                        if((At(p)-At(q)).sqrMagnitude<1e-10f) continue;
                        for(int side=0;side<2;side++)
                        {
                            if(Mathf.Abs(Past(At(p),k,side+2))>4e-5f || Mathf.Abs(Past(At(q),k,side+2))>4e-5f) continue;
                            if(glass) Snap(p,q,k,side);
                            else if(bends) Tear(p,q,k,side,deep);
                            if(sleeve!=null) Line(sleeve,At(p),At(q),k,side,deep);
                            break;
                        }
                    }

                // One piece of the torn edge, rolled over in the way of the blow.
                void Tear(Vector3 p,Vector3 q,int k,int side,bool deep)
                {
                    float thick=deep ? .006f : .003f;
                    int[] before=null;
                    for(int row=0;row<=Rows;row++)
                    {
                        var now=new[]{ Lip(p,k,side,deep,row,0),Lip(q,k,side,deep,row,0),Lip(p,k,side,deep,row,thick),Lip(q,k,side,deep,row,thick) };
                        if(before!=null)
                        {
                            Quad(fresh,before[0],before[1],now[1],now[0]);
                            Quad(under??fresh,before[2],before[3],now[3],now[2]);
                        }
                        before=now;
                    }
                    Quad(fresh,before[0],before[1],before[3],before[2]);
                }
                int Lip(Vector3 w,int k,int side,bool deep,int row,float thick)
                {
                    var from=At(w);
                    float t=row/(float)Rows;
                    var away=Out(k,side,from.x,out float reach);
                    reach=deep ? .55f*reach : Mathf.Min(reach,Mathf.Max(.02f,.7f*length));
                    // It leaves the sheet at once and turns further along its length.
                    float start=deep ? .30f : .55f, end=deep ? 1.1f : 1.55f, bend=Mathf.Lerp(start,end,t), more=end-start;
                    float across=reach*(Mathf.Sin(bend)-Mathf.Sin(start))/more, along=reach*(Mathf.Cos(start)-Mathf.Cos(bend))/more;
                    var n=(na*w.x+nb*w.y+nc*w.z).normalized;
                    float face=Vector3.Dot(n,axis)<0 ? -1 : 1;
                    if(row>0) n=((axis*Mathf.Cos(bend)+away*Mathf.Sin(bend))*face+.35f*(n-axis*face)).normalized;
                    var place=at+pa*w.x+pb*w.y+pc*w.z-away*across+axis*along-n*thick;
                    return stock.Add(a,b,c,w,place,thick>0 ? -n : n,deep ? 0 : t);
                }
                // The broken thickness of a pane, and the crushed rim on both of its faces.
                void Snap(Vector3 p,Vector3 q,int k,int side)
                {
                    const float Thick=.014f;
                    int Edge(Vector3 w,float depth,float back,float facing)
                    {
                        var away=Out(k,side,At(w).x,out float reach);
                        return stock.Add(a,b,c,w,at+pa*w.x+pb*w.y+pc*w.z+axis*depth+away*(back*(.0015f+Mathf.Min(.007f,.16f*reach))),
                            facing==0 ? -away : axis*facing,1);
                    }
                    void Band(float near,float far,float from,float to,float facing)
                    {
                        int e=Edge(p,near,from,facing),f=Edge(q,near,from,facing),g=Edge(q,far,to,facing),h=Edge(p,far,to,facing);
                        Quad(under,e,f,g,h);
                        Quad(under,h,g,f,e);
                    }
                    Band(-.0015f,-.0015f,1,0,-1);
                    Band(-.0015f,Thick,0,0,0);
                    Band(Thick,Thick,0,1,1);
                }
            }
            face.AddRange(fresh);
        }

        Vector3 Flat(Vector3 p) => new(Vector3.Dot(p,x),Vector3.Dot(p,y),Vector3.Dot(p,axis));

        static void Quad(List<int> to,int a,int b,int c,int d)
        {
            to.Add(a); to.Add(b); to.Add(c);
            to.Add(a); to.Add(c); to.Add(d);
        }

        // Batting that swells a little into the hole.
        void Line(Sleeve sleeve,Vector3 p,Vector3 q,int k,int side,bool deep)
        {
            float middle=.5f*length;
            // Only skin before the middle and lining behind it hold batting between them.
            if(deep ? Mathf.Min(p.z,q.z)<middle || Mathf.Max(p.z,q.z)>length+.10f : Mathf.Max(p.z,q.z)>middle) return;
            int first=sleeve.p.Count;
            for(int row=0;row<=Rows;row++)
            {
                float t=row/(float)Rows;
                for(int end=0;end<2;end++)
                {
                    var from=end==0 ? p : q;
                    float h=Mathf.Lerp(from.z,middle,t);
                    var away=Out(k,side,from.x,out float reach);
                    float swell=row==0 ? 0 : Mathf.Min(.008f,.3f*reach)*(1+.6f*Mathf.Sin(from.x*60+seed+h*70)+.4f*Mathf.Sin(from.x*140-h*110));
                    sleeve.p.Add(at+x*from.x+y*from.y+axis*h-away*swell);
                    sleeve.n.Add((axis*(.35f*Mathf.Sin(h*90+from.x*50))-away).normalized);
                }
            }
            for(int row=0;row<Rows;row++)
            {
                int i=first+2*row;
                Quad(sleeve.faces,i,i+1,i+3,i+2);
            }
        }

        internal static Material Batting(string name) =>
            HullFinish.Create(name,HullFinish.Kind.Rubber,HullFinish.Place.Cabin,new Color(.42f,.36f,.25f),new Color(.42f,.36f,.25f),0,.95f,0);
    }
}
