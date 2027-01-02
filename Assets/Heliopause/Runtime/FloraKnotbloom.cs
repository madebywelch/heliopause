using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Knotbloom, the flower in the gaps of Vesper's Ribbon Sedge. One mesh holds
    // every age: each petal carries its shut, open and hanging place, and Knot in
    // Flora.shader moves it between them. A head flowers from the bottom up and its
    // spent florets fold down below the fresh ones, as in white clover (Trifolium
    // repens), so the lowest petals carry the lowest rank and go first.
    internal static partial class Knotbloom
    {
        // Lineages choose among the ordinary forms only. SelectIvory gives the last one.
        internal const int PinkForms=4, TableForms=3, OrdinaryForms=PinkForms+TableForms, Ivory=OrdinaryForms, Forms=Ivory+1;
        // Same as Burial of low plants in FloraField. The soil lies this high in the mesh.
        internal const float Soil=.032f;
        const int Budget=300;
        // What Knot and Margin in Flora.shader read from the texture coordinate.
        const int BladePart=0, PetalPart=1, MoonPart=2, StemPart=3, StalkPart=4, DiscPart=5;

        static readonly Color Stem=new(.33f,.40f,.20f), Deep=new(.20f,.32f,.20f), Leaf=new(.35f,.48f,.28f),
            Rose=new(.72f,.30f,.33f), Cream=new(.96f,.86f,.66f);

        internal readonly struct Head
        {
            // Middle of the ball of petals, where a visitor lands on the rim.
            internal readonly Vector3 centre;
            internal readonly Vector3 foot,knee,top,axis;
            internal readonly float size,delay;

            internal Head(Vector3 foot,Vector3 knee,Vector3 top,Vector3 axis,float size,float delay)
            {
                (this.foot,this.knee,this.top,this.axis,this.size,this.delay)=(foot,knee,top,axis,size,delay);
                centre=top+axis*(.010f*size);
            }
        }

        // Shut in the cold and after dusk. The sun is the sine of its height: open
        // until it sets, for the Wickwing flies at dusk, and shut eight degrees below.
        internal static float Opening(float sun,float celsius) =>
            SmoothStep(0,1,InverseLerp(-.14f,-.01f,sun))*SmoothStep(0,1,InverseLerp(4,9,celsius));

        // Frost takes the leaves and leaves the stalks. The crown lives below the soil.
        internal static float Leaves(float coldest) => SmoothStep(0,1,InverseLerp(-5,-1,coldest));

        // Season runs from 0, all in bud, to 1, all in seed. Harm is FloraHarm.Pack.
        // An empty vector means a plant in a gallery, so season never is quite zero.
        internal static Vector4 Life(float season,float harm,float opening,float leaves,float remaining=1)
        {
            season=Clamp(season,.001f,1);
            // Negative only during hay regrowth. Integer ticks carry season,
            // the lower half of the fraction carries the missing two thirds.
            if(remaining<1) season=-(Round(season*1024)+.5f*Clamp01((1-remaining)*1.5f));
            return new(season,harm,opening,leaves);
        }

        static Vector3 Ray(float a) => new(Cos(a),0,Sin(a));

        internal static Head[] Heads(int form)
        {
            if(form==Ivory) return new[]{Crest()};
            if(form>=PinkForms) return Tables(form-PinkForms);
            var random=new System.Random(91+form);
            float Draw(float a,float b) => a+(b-a)*(float)random.NextDouble();
            // The tip is also the landing point. Spiral down from it, widening
            // the spread at each step so the spire reads from every side.
            var heads=new Head[form%2==0 ? 9 : 8];
            var soil=Vector3.up*Soil;
            float peak=Draw(.49f,.55f);
            for(int i=0;i<heads.Length;i++)
            {
                float step=i/(heads.Length-1f);
                var o=Ray(i*2.39996f+form);
                float lean=.008f+step*Draw(.115f,.135f);
                float high=peak*(1-.52f*step);
                var axis=(Vector3.up+o*(.08f+.36f*step)).normalized;
                heads[i]=new Head(soil+o*.009f-Vector3.up*.012f,soil+o*(lean*.36f)+Vector3.up*(high*.58f),
                    soil+o*lean+Vector3.up*high,axis,i==0 ? 2.25f : Draw(1.75f,2.05f),.46f-.24f*step);
            }
            // Keep the two stems on the same side together after the tip.
            // Five turns of the golden angle put them about 32 degrees apart.
            (heads[2],heads[6])=(heads[6],heads[2]);
            return heads;
        }

        // Like a wild carrot umbel, longer outer rays bring the flowers
        // to one plane. The central flower is also the visitor's landing.
        static Head[] Tables(int form)
        {
            var up=Vector3.up;
            var root=up*(Soil-.012f);
            var top=up*(Soil+.56f+.045f*form)+Ray(form)*.055f;
            var fork=Vector3.Lerp(root,top-up*.065f,.5f);
            var heads=new Head[3];
            heads[0]=new Head(root,fork,top,up,1,.37f);
            for(int i=1;i<3;i++)
            {
                var outwards=Ray(form+i*2.65f);
                var end=top+outwards*(.13f+.024f*i)-up*(.065f*i+.015f*form);
                heads[i]=new Head(fork,fork+outwards*.14f+up*.035f,end,
                    (up+.18f*outwards).normalized,.90f-.08f*i,.38f+.09f*i);
            }
            return heads;
        }

        // Three resolutions of the same stems. White tables use 298, 117 and 66 triangles.
        internal static Mesh Build(int form,int lod) => new Body(form,lod).Finish();

        sealed partial class Body
        {
            readonly List<Vector3> points=new(), normals=new();
            readonly List<Color> colors=new();
            readonly List<Vector4> blades=new(), joints=new(), tissue=new(), crowns=new();
            readonly List<int> faces=new();
            readonly System.Random random;
            readonly string name;
            readonly bool ivory,table;
            bool mown; // Negative delay marks the parts removed by a hay cut.

            float Draw(float a,float b) => a+(b-a)*(float)random.NextDouble();

            int Point(Vector3 p,Vector3 n,Color c,int part,float x,float t,float flex,float delay,float rank,
                float shade,Vector3 outward,Vector3 shut,Vector3 last)
            {
                points.Add(p); normals.Add(n);
                c.a=1; colors.Add(c);
                blades.Add(new Vector4(x,2*part+.01f+.98f*t,flex,100));
                joints.Add(new Vector4(last.x,last.z,(mown ? -1 : 1)*Max(.02f,delay),3.25f));
                tissue.Add(new Vector4(shut.x,shut.y,shut.z,last.y));
                crowns.Add(new Vector4(shade,.98f*outward.x,.98f*outward.z,1+Clamp(rank,.02f,.98f)));
                return points.Count-1;
            }

            // The first two corners lie at the root. The front is the upper side.
            void Quad(int a,Vector3 front)
            {
                bool turned=Vector3.Dot(Vector3.Cross(points[a+2]-points[a],points[a+3]-points[a]),front)<0;
                faces.AddRange(turned ? new[]{a,a+3,a+2,a,a+1,a+3} : new[]{a,a+2,a+3,a,a+3,a+1});
            }

            internal Body(int form,int lod)
            {
                random=new System.Random(417+form);
                ivory=form==Ivory;
                name=$"Knotbloom {form}.{lod}";
                if(ivory) { Spiral(lod); return; }
                var heads=Heads(form);
                table=form>=PinkForms;
                if(table)
                {
                    WhiteTables(heads,lod);
                    return;
                }
                int leaves=lod==0 ? 8 : lod==1 ? 4 : 0;
                for(int i=0;i<leaves;i++) HalfMoons(i*2.4f+Draw(-.3f,.3f),i/(float)leaves,lod);
                if(lod==2)
                    Disc(new Vector3(0,Soil+.030f,0),.024f,Deep,.5f,.5f,StalkPart,0);
                // Wickwings land on head zero. Keep its early neighbour too
                // where a third rounds to two. Lay the cut ends away from it.
                var tips=new Vector3[heads.Length];
                int keep=RoundToInt(heads.Length/3f);
                var edge=Vector3.ProjectOnPlane(heads[1].top,Vector3.up).normalized;
                for(int i=0;i<heads.Length;i++)
                {
                    mown=i>=keep;
                    int start=points.Count;
                    Stalk(heads[i],lod);
                    if(mown) tips[i]=Stubble(start,heads[i].foot,edge);
                }
                int florets=lod==0 ? (Budget-faces.Count/3)/2-heads.Length : 0;
                float area=0;
                foreach(var h in heads) area+=h.size*h.size;
                int left=florets;
                for(int i=heads.Length-1;i>=0;i--)
                {
                    mown=i>=keep;
                    int start=points.Count;
                    var h=heads[i];
                    int count=lod==0 ? (i==0 ? left : (int)(florets*h.size*h.size/area)) : lod==1 ? 5 : 0;
                    left-=count;
                    for(int f=0;f<count;f++) Floret(h,f,count);
                    // The heart keeps one from looking through a head and becomes the
                    // knot of seed. From afar the same disc stands for all the petals.
                    if(lod==0) Disc(h.centre,.0056f*h.size,Rose*.55f,h.delay,.5f,DiscPart,1);
                    else Disc(h.centre,(lod==1 ? .0105f : .0165f)*h.size,Color.Lerp(Rose,Cream,.60f),h.delay,.5f,DiscPart,0);
                    if(mown) CutHead(start,tips[i]);
                }
            }

            // Stem strips have a spare shut position. Store the cut pose
            // there so the same mesh serves every stage and shadow pass.
            Vector3 Stubble(int start,Vector3 foot,Vector3 edge)
            {
                for(int i=start;i<points.Count;i++)
                {
                    var d=points[i]-foot;
                    var end=points[i]-edge*(.35f*d.y)-Vector3.up*(.58f*d.y);
                    if(table) end=foot+.22f*d;
                    tissue[i]=new Vector4(end.x,end.y,end.z,tissue[i].w);
                }
                return tissue[^1];
            }

            // All vertices above a cut end fold to that same point. Knot
            // restores the common head flex, range and alpha before wind.
            void CutHead(int start,Vector3 tip)
            {
                for(int i=start;i<points.Count;i++)
                {
                    var b=blades[i];
                    blades[i]=new Vector4(b.x,b.y,tip.x,tip.z);
                    var c=colors[i];
                    c.a=tip.y;
                    colors[i]=c;
                }
            }

            void WhiteTables(Head[] heads,int lod)
            {
                var main=heads[0];
                int leaves=lod==0 ? 8 : lod==1 ? 5 : 2;
                for(int j=0;j<leaves;j++)
                {
                    float t=.14f+.5f*j/leaves;
                    var root=Vector3.Lerp(main.foot,main.knee,2*t*.85f);
                    var d=Ray(j*2.4f);
                    var tip=root+d*(.18f-.10f*t)+Vector3.up*.065f;
                    var mid=Vector3.Lerp(root,tip,.55f)+Vector3.down*.045f;
                    Strip(root,mid,tip,.009f,lod==0 ? .023f : .032f,Deep,Leaf,
                        StalkPart,lod==0 ? 3 : 2,.006f,.5f,true);
                }
                for(int i=0;i<heads.Length;i++)
                {
                    var h=heads[i];
                    mown=i!=0;
                    int start=points.Count;
                    var hub=h.centre-h.axis*(.075f*h.size);
                    Strip(h.foot,h.knee,hub,.004f,.0026f,Deep,Leaf,StemPart,lod==0 ? 3 : 1,.012f,h.delay,false);
                    var tip=mown ? Stubble(start,h.foot,Vector3.zero) : Vector3.zero;
                    start=points.Count;
                    for(int j=0;j<8;j++)
                    {
                        float a=j*(2*PI/7)+h.delay*9;
                        var radial=Vector3.ProjectOnPlane(Ray(a),h.axis).normalized;
                        var at=h.centre;
                        if(j>0) at+=(radial*(.059f+.005f*Sin(4*a))-h.axis*.008f)*h.size;
                        if(lod<2 || j==0)
                            Strip(hub,(hub+at)*.5f,at,.0019f,.0012f,Leaf,Cream,StemPart,1,.012f,h.delay,false);
                        float rank=j==0 ? .85f : .55f+.19f*Sin(a*3);
                        if(lod==0) TableFlower(h,at,a,rank);
                        else Disc(at,.026f*h.size,new Color(1,.98f,.89f),h.delay,rank,DiscPart,0);
                    }
                    if(mown) CutHead(start,tip);
                }
            }

            void TableFlower(Head h,Vector3 at,float angle,float rank)
            {
                Disc(at,.006f*h.size,new Color(.97f,.66f,.19f),h.delay,rank,DiscPart,1);
                for(int j=0;j<3;j++)
                {
                    var d=Vector3.ProjectOnPlane(Ray(angle+j*2*PI/3),h.axis).normalized;
                    var across=Vector3.Cross(h.axis,d);
                    int first=points.Count;
                    for(int t=0;t<=1;t++)
                    for(int k=-1;k<=1;k+=2)
                    {
                        var edge=across*(k*(.006f+.014f*t));
                        var p=d*(.002f+.026f*t)+h.axis*(.012f*t)+edge;
                        var bud=d*.004f+h.axis*(.026f*t)+edge*.35f;
                        var spent=d*.009f-h.axis*(.022f*t)+edge*.55f;
                        Point(at+p*h.size,(h.axis-d*.38f).normalized,t==0 ? Cream : Color.white,
                            PetalPart,k,t,.012f,h.delay,rank,0,d,(bud-p)*h.size,(spent-p)*h.size);
                    }
                    Quad(first,h.axis);
                }
            }

            // Each quad holds two narrow petals side by side, cut out by KnotPetal.
            void Floret(Head h,int f,int count)
            {
                float y=1-1.5f*(f+.5f)/count, r=Sqrt(1-y*y), a=f*2.39996f, rank=1-(f+.5f)/count;
                var u=Vector3.Cross(h.axis,Vector3.right).normalized;
                var level=u*Cos(a)+Vector3.Cross(h.axis,u)*Sin(a);
                var round=Vector3.Cross(h.axis,level);
                var d=h.axis*y+level*r;
                // All lean the same way round, so the head looks tied.
                var turn=round*(.85f*r);
                float s=h.size, length=.0125f*s*Draw(.92f,1.08f), wide=.0060f*s*(count<=8 ? 1.25f : 1);
                var from=h.centre+d*(.0045f*s);
                var way=(d+turn*.55f+h.axis*.18f).normalized*length;
                var bend=(turn*.6f+h.axis*.55f-d*.25f)*(length*.62f);
                var across=Vector3.Cross(way,h.axis+turn*.2f+Vector3.right*.01f).normalized;
                if(Vector3.Dot(across,round)<0) across=-across;
                // Shut, the petals wind up into a spindle, the lowest shortest.
                var bud=h.centre+h.axis*(-.005f*s)+level*((.0022f+.0026f*r)*s);
                var point=bud+h.axis*(length*(.75f+.6f*rank))+round*(length*.25f)-level*(.0021f*r*s);
                // Spent, they hang around the stem, the last ones over the first.
                var hinge=h.centre+level*(.0050f*s)+h.axis*((.004f*rank+.0005f)*s);
                var hem=hinge+(level*(.28f+.25f*rank)-h.axis+round*.25f).normalized*(length*1.08f);
                Color tip=Color.Lerp(Color.Lerp(Rose,Cream,.45f),Cream,InverseLerp(1,.35f,y));
                int first=points.Count;
                var face=Vector3.zero;
                for(int t=0;t<2;t++)
                {
                    var along=(way+2*t*bend).normalized;
                    var n=Vector3.Cross(along,across).normalized;
                    if(Vector3.Dot(n,h.axis-.3f*level)<0) n=-n;
                    face+=n;
                    var mid=t==0 ? from : from+way+bend;
                    for(int k=-1;k<=1;k+=2)
                    {
                        var p=mid+across*(k*wide);
                        Point(p,(n-across*(k*.55f)).normalized,t==0 ? Rose : tip,PetalPart,k,t,.012f,h.delay,rank,
                            t==0 ? .30f : 0,Vector3.ClampMagnitude(new Vector3(d.x,0,d.z),1),
                            (t==0 ? bud : point)+round*(k*wide*.8f)-p,(t==0 ? hinge : hem)+round*(k*wide)-p);
                    }
                }
                Quad(first,face);
            }

            // A strip that Knot turns to the eye. Its normal slot holds the axis.
            void Strip(Vector3 a,Vector3 m,Vector3 b,float r0,float r1,Color low,Color high,int part,int steps,float flex,float delay,bool point)
            {
                int first=points.Count;
                for(int i=0;i<=steps;i++)
                {
                    float t=i/(float)steps;
                    var p=(1-t)*(1-t)*a+2*t*(1-t)*m+t*t*b;
                    var way=((1-t)*(m-a)+t*(b-m)).normalized;
                    for(int k=-1;k<=1;k+=2)
                        Point(p,way,Color.Lerp(low,high,t),part,point && i==steps ? 0 : k,t,flex*t*t,delay,.5f,
                            .45f*(1-t),Vector3.zero,Vector3.zero,Vector3.up*Lerp(r0,r1,t));
                }
                for(int i=0;i<steps;i++)
                {
                    int q=first+2*i;
                    faces.AddRange(point && i==steps-1 ? new[]{q,q+2,q+1} : new[]{q,q+2,q+3,q,q+3,q+1});
                }
            }

            void Stalk(Head h,int lod) =>
                Strip(h.foot,h.knee,h.top+h.axis*(.004f*h.size),lod==2 ? .0032f : .0024f,.0018f,Stem,Color.Lerp(Stem,Rose,.35f),
                    StemPart,lod==0 ? 2 : 1,.012f,h.delay,lod==2);

            void Disc(Vector3 at,float radius,Color tint,float delay,float rank,int part,float heart)
            {
                int first=points.Count;
                for(int i=0;i<4;i++)
                {
                    float x=(i&1)==0 ? -1 : 1, y=i<2 ? -1 : 1;
                    // The far ones lose their corners, they need no cut outline.
                    if(heart==0) (x,y)=((x-y)*.5f,(x+y)*.5f);
                    Point(at,Vector3.up,tint,DiscPart,x,.5f+.5f*y,.012f,delay,rank,0,Vector3.zero,
                        new Vector3(y,part==StalkPart ? 2 : heart,0),Vector3.up*radius);
                }
                faces.AddRange(new[]{first,first+2,first+3,first,first+3,first+1});
            }

            // Two half moons on a hinge. By day they lie open like a book, at
            // night they stand closed. Their spare slot holds the shut normal.
            void HalfMoons(float angle,float phase,int lod)
            {
                var o=Ray(angle);
                var side=Vector3.Cross(Vector3.up,o);
                float reach=Draw(.065f,.135f), high=Draw(.085f,.165f);
                var root=Vector3.up*(Soil-.010f);
                var tip=new Vector3(o.x*reach,Soil+high,o.z*reach);
                Strip(root,Vector3.up*(Soil+high*.9f)+o*(reach*.35f),tip,.002f,.0014f,Stem,Stem,StalkPart,1,.004f,phase,false);
                var hinge=(o+Vector3.down*.18f).normalized*(Draw(.047f,.061f)*(lod==0 ? 1 : 1.25f));
                float deep=hinge.magnitude*.62f;
                for(int k=-1;k<=1;k+=2)
                {
                    var open=side*(k*.93f)+Vector3.up*.36f;
                    var shut=(side*(k*.12f)+Vector3.up).normalized;
                    var upper=Vector3.Cross(open,hinge).normalized*k;
                    if(upper.y<0) upper=-upper;
                    int first=points.Count;
                    for(int t=0;t<2;t++)
                    for(int x=0;x<2;x++)
                    {
                        var p=tip+hinge*(t-.12f)+open*(deep*x);
                        Point(p,(upper+Vector3.up*(.2f*x)).normalized,Color.Lerp(Deep,Leaf,.25f+.75f*x),MoonPart,2*x-1,t,.004f,phase,.35f+.4f*phase,
                            .25f*(1-x),o*(reach/.135f*.6f),(shut-open)*(deep*x),side*-k);
                    }
                    Quad(first,upper);
                }
            }

            internal Mesh Finish()
            {
                var mesh=new Mesh{name=name,hideFlags=HideFlags.DontSave};
                mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetColors(colors);
                mesh.SetUVs(0,blades); mesh.SetUVs(1,joints); mesh.SetUVs(2,tissue); mesh.SetUVs(3,crowns);
                mesh.SetTriangles(faces,0);
                // Discs and stems have no width of their own before the shader.
                mesh.bounds=ivory ? new Bounds(new Vector3(0,.52f,0),new Vector3(.90f,1.10f,.90f))
                    : table ? new Bounds(new Vector3(0,.36f,0),new Vector3(.72f,.82f,.72f))
                    : new Bounds(new Vector3(0,.32f,0),new Vector3(.46f,.70f,.46f));
                return mesh;
            }
        }
    }
}
