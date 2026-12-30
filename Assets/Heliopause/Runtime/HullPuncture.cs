using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A puncture as it is seen: one straight hole through every sheet between the
    // open air and the room. It follows from the wound alone, so the outside, the
    // inside, a saved game and a guest all cut the same place.
    internal sealed class HullPuncture
    {
        internal const int Sides=20;
        const int Rows=4;
        readonly Vector3 at,axis,x,y;
        readonly float radius,length,seed;
        // At the rim of a door, where the leaf is cut together with its frame.
        internal readonly bool Gasket;
        internal int State => HashCode.Combine(at,axis,length);

        HullPuncture(Vector3 at,Vector3 inner,Vector3 inward,float size,float seed,bool gasket)
        {
            this.at=at;
            this.seed=seed;
            Gasket=gasket;
            axis=inner-at;
            length=axis.magnitude;
            if(length>.04f && Vector3.Dot(axis,inward)>0) axis/=length;
            else (axis,length)=(inward,.10f);
            x=Vector3.ProjectOnPlane(Mathf.Abs(axis.y)>.9f ? Vector3.forward : Vector3.up,axis).normalized;
            y=Vector3.Cross(axis,x);
            radius=Radius(size);
        }

        // Metres, for the size of an opening from 0 to 1. A hand covers it.
        internal static float Radius(float size) => .048f+.010f*size;
        internal static float Radius(in HullDamage.Opening hole) => Radius(hole.Hatch ? 0 : hole.Size);

        internal static HullPuncture[] Of(HullWound[] wounds,List<HullDamage.Opening> gaskets,HullWalls walls)
        {
            if(walls==null || gaskets.Count==0 && !Array.Exists(wounds,Open)) return Array.Empty<HullPuncture>();
            var buckles=HullBuckle.Of(wounds,walls);
            var found=new List<HullPuncture>();
            for(int i=0;i<wounds.Length;i++)
            {
                if(!Open(wounds[i])) continue;
                // The leak was measured when the blow fell, before any later one.
                var p=wounds[i].point;
                var outer=p+HullWound.Move(p,wounds.AsSpan(0,i+1),walls,out _);
                var inner=walls.Inside(outer);
                found.Add(new(outer,inner+HullBuckle.Move(inner,buckles,walls),wounds[i].inward,Mathf.InverseLerp(30,75,wounds[i].speed),wounds[i].seed,false));
            }
            foreach(var hole in gaskets)
            {
                var inner=walls.Inside(hole.Point,true);
                found.Add(new(hole.Point,inner+HullBuckle.Move(inner,buckles,walls),hole.Normal.normalized,0,hole.Point.y+hole.Point.z,true));
            }
            return found.ToArray();
        }
        static bool Open(HullWound w) => w.kind==HullWound.Kind.Blow && w.torn && !w.mended;

        internal bool Near(in Bounds b) => b.SqrDistance(at+axis*(.5f*length))<(.5f*length+.4f)*(.5f*length+.4f);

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

        static float Hash(float t) { t=Mathf.Sin(t*12.9898f)*43758.547f; return t-Mathf.Floor(t); }

        // How long the torn tongue is at a corner of the hole, as a share of the radius.
        float Corner(int i,bool lining)
        {
            i=(i%Sides+Sides)%Sides;
            float luck=Hash(seed+i*.731f+(lining?5:0));
            if(lining) return .10f+(i%3==0 ? .05f : .42f)*luck;
            return (i%4) switch { 0=>.06f+.10f*luck, 2=>.62f+.28f*luck, _=>.28f+.28f*luck };
        }
        float Tongue(float turn,bool lining)
        {
            float u=turn/(2*Mathf.PI)*Sides;
            int i=Mathf.FloorToInt(u);
            return Mathf.Lerp(Corner(i,lining),Corner(i+1,lining),u-i);
        }

        Vector3 Out(float turn) => x*Mathf.Cos(turn)+y*Mathf.Sin(turn);

        // Batting that swells a little into the hole.
        Vector3 Wool(float turn,float h)
        {
            float swell=.09f+.05f*Mathf.Sin(3*turn+seed+h*70)+.04f*Mathf.Sin(7*turn-h*110+2*seed);
            return at+axis*h+Out(turn)*(radius*(1-swell));
        }

        // Cuts the hole out of one list of triangles. Skin and lining bend the way
        // the blow went, and their insulation meets half way.
        internal void Cut(Stock stock,List<int> face,bool lining,bool bends,List<int> under,Sleeve sleeve)
        {
            float low=-.30f, high=length+(Gasket ? .30f : lining ? .10f : .35f), inside=radius*Mathf.Cos(Mathf.PI/Sides);
            var fresh=new List<int>();
            var hole=new List<Vector3>(12);
            var next=new List<Vector3>(12);
            var kept=new List<List<Vector3>>();
            for(int f=face.Count-3;f>=0;f-=3)
            {
                int a=face[f],b=face[f+1],c=face[f+2];
                Vector3 pa=stock.Place(a)-at,pb=stock.Place(b)-at,pc=stock.Place(c)-at;
                Vector3 A=Flat(pa),B=Flat(pb),C=Flat(pc);
                if(Mathf.Min(A.x,Mathf.Min(B.x,C.x))>radius || Mathf.Max(A.x,Mathf.Max(B.x,C.x))<-radius ||
                   Mathf.Min(A.y,Mathf.Min(B.y,C.y))>radius || Mathf.Max(A.y,Mathf.Max(B.y,C.y))<-radius ||
                   Mathf.Min(A.z,Mathf.Min(B.z,C.z))>high || Mathf.Max(A.z,Mathf.Max(B.z,C.z))<low) continue;
                // Take away what lies outside each side of the hole, in shares of a, b and c.
                hole.Clear();
                hole.Add(Vector3.right); hole.Add(Vector3.up); hole.Add(Vector3.forward);
                kept.Clear();
                Vector3 At(Vector3 w) => A*w.x+B*w.y+C*w.z;
                float Past(Vector3 w,int k)
                {
                    float turn=(k+.5f)*2*Mathf.PI/Sides;
                    var q=At(w);
                    return q.x*Mathf.Cos(turn)+q.y*Mathf.Sin(turn)-inside;
                }
                for(int k=0;k<Sides && hole.Count>=3;k++)
                {
                    next.Clear();
                    List<Vector3> off=null;
                    for(int i=0;i<hole.Count;i++)
                    {
                        Vector3 p=hole[i],q=hole[(i+1)%hole.Count];
                        float dp=Past(p,k),dq=Past(q,k);
                        if(dp<=0) next.Add(p); else (off??=new()).Add(p);
                        if(dp<=0==dq<=0) continue;
                        var m=Vector3.Lerp(p,q,dp/(dp-dq));
                        next.Add(m);
                        (off??=new()).Add(m);
                    }
                    if(off!=null) kept.Add(off);
                    (hole,next)=(next,hole);
                }
                if(hole.Count<3) continue;
                float depth=0;
                foreach(var w in hole) depth+=At(w).z/hole.Count;
                if(depth<low || depth>high) continue;
                if(Gasket) lining=depth>.5f*length;

                int last=face.Count-3;
                (face[f],face[f+1],face[f+2])=(face[last],face[last+1],face[last+2]);
                face.RemoveRange(last,3);
                Vector3 na=stock.Normal(a),nb=stock.Normal(b),nc=stock.Normal(c);
                foreach(var part in kept)
                {
                    if(part.Count<3) continue;
                    int first=Corner3(part[0]),before=Corner3(part[1]);
                    for(int i=2;i<part.Count;i++)
                    {
                        int now=Corner3(part[i]);
                        fresh.Add(first); fresh.Add(before); fresh.Add(now);
                        before=now;
                    }
                }
                int Corner3(Vector3 w)
                {
                    if(w.x>=1) return a;
                    if(w.y>=1) return b;
                    if(w.z>=1) return c;
                    return stock.Add(a,b,c,w,at+pa*w.x+pb*w.y+pc*w.z,(na*w.x+nb*w.y+nc*w.z).normalized,0);
                }
                if(!bends && sleeve==null) continue;
                // A web that stands along the hole is only cut.
                float facing=Vector3.Dot(Vector3.Cross(pb-pa,pc-pa).normalized,axis);
                if(Mathf.Abs(facing)<.4f) continue;
                for(int i=0;i<hole.Count;i++)
                {
                    Vector3 p=hole[i],q=hole[(i+1)%hole.Count];
                    if((At(p)-At(q)).sqrMagnitude<1e-10f) continue;
                    bool edge=false;
                    for(int k=0;k<Sides && !edge;k++) edge=Mathf.Abs(Past(p,k))<2e-5f && Mathf.Abs(Past(q,k))<2e-5f;
                    if(!edge) continue;
                    if(bends) Tear(p,q);
                    if(sleeve!=null) Line(sleeve,At(p),At(q),lining);
                }

                // One piece of the torn edge, rolled over in the way of the blow.
                void Tear(Vector3 p,Vector3 q)
                {
                    float thick=lining ? .006f : .003f;
                    int[] before=null;
                    for(int row=0;row<=Rows;row++)
                    {
                        var now=new[]{ Lip(p,row,0),Lip(q,row,0),Lip(p,row,thick),Lip(q,row,thick) };
                        if(before!=null)
                        {
                            Quad(fresh,before[0],before[1],now[1],now[0]);
                            Quad(under??fresh,before[2],before[3],now[3],now[2]);
                        }
                        before=now;
                    }
                    Quad(fresh,before[0],before[1],before[3],before[2]);
                }
                int Lip(Vector3 w,int row,float thick)
                {
                    var from=At(w);
                    float turn=Mathf.Atan2(from.y,from.x), t=row/(float)Rows;
                    float reach=radius*Tongue(turn,lining);
                    if(!lining) reach=Mathf.Min(reach,Mathf.Max(.45f*radius,.7f*length));
                    // It leaves the sheet at once and turns further along its length.
                    float start=lining ? .30f : .55f, end=lining ? 1.1f : 1.55f, bend=Mathf.Lerp(start,end,t), more=end-start;
                    float across=reach*(Mathf.Sin(bend)-Mathf.Sin(start))/more, along=reach*(Mathf.Cos(start)-Mathf.Cos(bend))/more;
                    var away=Out(turn);
                    var n=(na*w.x+nb*w.y+nc*w.z).normalized;
                    float side=Vector3.Dot(n,axis)<0 ? -1 : 1;
                    if(row>0) n=((axis*Mathf.Cos(bend)+away*Mathf.Sin(bend))*side+.35f*(n-axis*side)).normalized;
                    var place=at+pa*w.x+pb*w.y+pc*w.z-away*across+axis*along-n*thick;
                    return stock.Add(a,b,c,w,place,thick>0 ? -n : n,lining ? 0 : t);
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

        void Line(Sleeve sleeve,Vector3 p,Vector3 q,bool lining)
        {
            float middle=.5f*length;
            // Only skin before the middle and lining behind it hold batting between them.
            if(lining ? Mathf.Min(p.z,q.z)<middle || Mathf.Max(p.z,q.z)>length+radius+.04f : Mathf.Max(p.z,q.z)>middle) return;
            int first=sleeve.p.Count;
            for(int row=0;row<=Rows;row++)
            {
                float t=row/(float)Rows;
                for(int k=0;k<2;k++)
                {
                    var from=k==0 ? p : q;
                    float turn=Mathf.Atan2(from.y,from.x), h=Mathf.Lerp(from.z,middle,t);
                    var wool=Wool(turn,h);
                    var place=row==0 ? at+x*from.x+y*from.y+axis*from.z : wool;
                    var n=Vector3.Cross(Wool(turn+.02f,h)-wool,Wool(turn,h+.002f)-wool).normalized;
                    sleeve.p.Add(place);
                    sleeve.n.Add(Vector3.Dot(n,Out(turn))>0 ? -n : n);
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
