using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // hp-gbvs9 enables both the wild shrub and Pocketbill recruitment.
    internal static class KeepnutPair
    {
        internal static bool Arrived;
    }

    // Keepnut, the nut shrub at the sunny edge of Vesper's Tidewillow woods. Many
    // stems from one foot, leaves only in tufts at the tips and nuts in pairs, as
    // in common hazel (Corylus avellana). Each age has a skeleton of its own, and
    // all three resolutions hang on the same one, so no tip moves between them.
    // The leaves and nuts of a season come from Life and are posed by Keepnut in
    // Flora.shader.
    internal static class Keepnut
    {
        internal const int Forms=3, Ages=3, Grown=2;
        // Same as Burial of Rainfern in FloraField, whose places it takes.
        internal const float Soil=.068f;
        // What Keepnut and Margin in Flora.shader read from the texture coordinate.
        const int LeafPart=6, NutPart=7;
        // Species in the joint. Below the fern, so a boot does not press it flat.
        const float Kind=.75f;
        const float Wood=-.5f;

        static readonly Color Bark=new(.35f,.29f,.24f,0), Shoot=new(.37f,.36f,.24f,0),
            Deep=new(.20f,.33f,.13f), Light=new(.37f,.53f,.20f), Husk=new(.47f,.59f,.25f);

        // Fringe is the sheltered outer band of Habitat's canopy. Leave
        // three of four fern sites there to keep the thicket mixed.
        internal static bool Site(int world,float soil,float mean,float fringe,uint site) =>
            world==0 && soil>.45f && mean>4 && fringe>.25f && (site&3)==0;

        // Year is the fraction of LifeClock's year, crop the share of the pairs that
        // nobody has taken. Nuts swell from Birth on and split as Thinning begins.
        // Leaves turn at its end and are gone early in Hard. The second number runs
        // from 0, in bud, over 1, in leaf, to 2, bare again. An empty vector means a
        // plant in a gallery, so the first number never is quite zero.
        internal static Vector4 Life(float year,float crop,float harm)
        {
            float swell=.6f*Ramp(.20f,.56f,year)+.4f*Ramp(.61f,.69f,year);
            float leaves=InverseLerp(0,.13f,year)+InverseLerp(.76f,.92f,year);
            return new Vector4(Max(.001f,swell),harm,leaves,crop*(1-Ramp(.80f,.87f,year)));
        }

        static float Ramp(float from,float to,float x) => SmoothStep(0,1,InverseLerp(from,to,x));
        static Vector3 Ray(float a) => new(Cos(a),0,Sin(a));

        // 1494 triangles, 135 and 18 when grown.
        internal static Mesh Build(int form,int age,int lod) => new Body(form,age,lod).Finish();

        // Height above the soil in metres.
        internal static float Height(int age) => age switch { 0=>.5f, 1=>1.35f, _=>2.6f };

        readonly struct Limb
        {
            internal readonly Vector3 foot,knee,top;
            internal readonly float radius,phase,parent;
            internal readonly bool nuts;

            internal Limb(Vector3 foot,Vector3 knee,Vector3 top,float radius,float phase,float parent,bool nuts) =>
                (this.foot,this.knee,this.top,this.radius,this.phase,this.parent,this.nuts)=(foot,knee,top,radius,phase,parent,nuts);

            internal bool Main => parent<0;
            internal Vector3 At(float t) => (1-t)*(1-t)*foot+2*t*(1-t)*knee+t*t*top;
            internal Vector3 Way(float t) => ((1-t)*(knee-foot)+t*(top-knee)).normalized;
            // Squared weights of stem and shoot, see Bend in Flora.shader.
            internal Vector3 Joint(float t) => Main ? new(t*t,0,phase) : new(parent*parent,t*t,phase);
            // Where a shoot leaves the stem, on the straight pieces that are drawn.
            internal Vector3 Join(float t,int steps)
            {
                float j=Min(Floor(t*steps),steps-1);
                return Vector3.Lerp(At(j/steps),At((j+1)/steps),t*steps-j);
            }
        }

        const int Steps=3;

        static List<Limb> Skeleton(int form,int age)
        {
            var random=new System.Random(733+form+17*age);
            float Draw(float a,float b) => a+(b-a)*(float)random.NextDouble();
            float height=Height(age);
            int stems=age switch { 0=>3, 1=>6, _=>9 }, shoots=age switch { 0=>1, 1=>3, _=>4 };
            var limbs=new List<Limb>();
            float girth=age switch { 0=>.007f, 1=>.016f, _=>.034f };
            for(int i=0;i<stems;i++)
            {
                // The oldest stand steep in the middle, the younger lean out between them.
                float rank=i/(stems-1f), a=form*1.3f+i*2.4f+Draw(-.25f,.25f);
                var o=Ray(a);
                float reach=height*(.12f+.56f*Sqrt(rank))*Draw(.85f,1.12f), tall=height*(1-.42f*rank*rank)*Draw(.88f,1);
                var foot=o*(height*(.012f+.035f*rank))+Vector3.up*(Soil-.05f);
                var top=o*reach+Ray(a+1.6f)*(height*Draw(-.06f,.06f))+Vector3.up*(Soil+tall);
                var knee=o*(reach*Draw(.26f,.52f))+Ray(a+1.6f)*(height*Draw(-.10f,.10f))+Vector3.up*(Soil+tall*.52f);
                float phase=Repeat(.618f*i+.13f*form,1);
                var stem=new Limb(foot,knee,top,girth*Lerp(1,.72f,rank)*Draw(.9f,1.1f),phase,-1,age>0 && i%3!=1);
                limbs.Add(stem);
                for(int k=0;k<shoots;k++)
                {
                    float t=shoots==1 ? .55f : Lerp(.36f,.88f,(k+Draw(-.18f,.18f))/(shoots-1f));
                    // Turn about the stem, never back into the middle of the shrub.
                    var way=stem.Way(t);
                    float round=(k%2==0 ? 1 : -1)*Draw(.55f,1.35f);
                    var side=Vector3.ProjectOnPlane(Ray(a+round),way).normalized;
                    var root=stem.Join(t,Steps);
                    float length=height*Lerp(.30f,.15f,t)*Draw(.85f,1.25f);
                    var tip=root+(way*.62f+side*.78f)*length+Vector3.up*(length*.12f);
                    limbs.Add(new Limb(root,root+(way*.25f+side*.50f)*length,tip,stem.radius*Lerp(.52f,.30f,t),phase,t,
                        age>0 && (k+i)%3==0));
                }
            }
            return limbs;
        }

        sealed class Body
        {
            readonly List<Vector3> points=new(), normals=new();
            readonly List<Color> colors=new();
            readonly List<Vector4> blades=new(), joints=new(), tissue=new(), crowns=new();
            readonly List<int> faces=new();
            readonly float height;
            readonly string name;
            int buds;

            int Point(Vector3 p,Vector3 n,Color c,float x,float y,float flex,Vector3 joint,Vector3 margin,float spare,float blade)
            {
                // Light falls in from above and the side, the middle stays dim.
                var q=new Vector3(p.x/(.62f*height),(p.y-Soil-.55f*height)/(.55f*height),p.z/(.62f*height));
                float shelter=.62f*Clamp01(1.05f-q.magnitude)+.22f*Clamp01(-.4f-q.y);
                var outward=new Vector3(q.x,Max(.05f,q.y+.35f),q.z).normalized;
                points.Add(p); normals.Add(n); colors.Add(c);
                blades.Add(new Vector4(x,y,flex,160));
                joints.Add(new Vector4(joint.x,joint.y,joint.z,Kind));
                tissue.Add(new Vector4(margin.x,margin.y,margin.z,spare));
                crowns.Add(new Vector4(Min(.75f,shelter),outward.x,outward.z,blade));
                return points.Count-1;
            }

            void Face(int a,int b,int c)
            {
                bool turned=Vector3.Dot(Vector3.Cross(points[b]-points[a],points[c]-points[a]),normals[a]+normals[b]+normals[c])<0;
                faces.Add(a); faces.Add(turned ? c : b); faces.Add(turned ? b : c);
            }

            internal Body(int form,int age,int lod)
            {
                name=$"Keepnut {form}.{age}.{lod}";
                height=Height(age);
                var random=new System.Random(977+form+31*age);
                foreach(var limb in Skeleton(form,age))
                {
                    float turn=6.283f*(float)random.NextDouble(), size=Lerp(.72f,1,age/2f)*Lerp(.88f,1.14f,(float)random.NextDouble());
                    if(lod==0)
                    {
                        if(limb.Main) Tube(limb,4,Steps);
                        else Tube(limb,3,1);
                        Tuft(limb,turn,size);
                        if(limb.nuts) Pair(limb,turn);
                    }
                    // Stay under even the four-frond Rainfern's 200 and 20
                    // triangles. Beyond 50 m merge adjacent tips on six stems.
                    else if(lod==1 || limb.Main && (age!=Grown || buds%3!=1))
                    {
                        Splinter(limb);
                        Tassel(limb,turn,lod==1 ? size : size*2.4f);
                    }
                    buds++;
                }
            }

            void Tube(Limb limb,int sides,int steps)
            {
                var u=Vector3.Cross(limb.Way(0),Vector3.right+.2f*Vector3.forward).normalized;
                int start=points.Count;
                for(int j=0;j<=steps;j++)
                {
                    float t=j/(float)steps;
                    var way=limb.Way(t);
                    var v=Vector3.Cross(way,u).normalized;
                    u=Vector3.Cross(v,way);
                    float r=limb.radius*Lerp(1,.32f,t)*(limb.Main && j==0 ? 1.45f : 1);
                    var tint=(limb.Main ? Color.Lerp(Bark,Shoot,.7f*t*t) : Color.Lerp(Bark,Shoot,.35f+.65f*t))*(limb.Main && j==0 ? .72f : 1);
                    tint.a=0;
                    for(int i=0;i<sides;i++)
                    {
                        float a=i*2*PI/sides;
                        var d=u*Cos(a)+v*Sin(a);
                        Point(limb.At(t)+d*r,d,tint,a,t,0,limb.Joint(t),d*r,0,Wood);
                    }
                }
                for(int j=0;j<steps;j++)
                for(int i=0;i<sides;i++)
                {
                    int a=start+j*sides+i, b=start+j*sides+(i+1)%sides;
                    Face(a,b,a+sides);
                    Face(b,b+sides,a+sides);
                }
            }

            // One long triangle for a stem seen from afar.
            void Splinter(Limb limb)
            {
                var way=limb.top-limb.foot;
                var side=Vector3.Cross(way,limb.Main ? new Vector3(way.x,0,way.z) : Vector3.up).normalized*(limb.radius*(limb.Main ? 1.6f : 1.25f));
                // Its light is that of a round stem, brightest on the outer side.
                var n=(limb.top-new Vector3(limb.foot.x,limb.top.y,limb.foot.z)).normalized;
                int a=Point(limb.foot-side,n,Bark,0,0,0,limb.Joint(0),-side,0,Wood);
                Point(limb.foot+side,n,Bark,1,0,0,limb.Joint(0),side,0,Wood);
                Point(limb.top,n,Shoot,.5f,1,0,limb.Joint(1),Vector3.zero,0,Wood);
                Face(a,a+1,a+2);
            }

            // Leaves in a rosette: the young stand up in the middle, the old hang over.
            // Each is a kite of two triangles, bent where it is broadest, and Margin in
            // Flora.shader cuts the leaf out of it.
            void Tuft(Limb limb,float turn,float size)
            {
                const int count=11;
                const float corner=1.5f;
                var axis=(limb.Way(1)+Vector3.up*.55f).normalized;
                var u=Vector3.Cross(axis,Vector3.right+.1f*Vector3.forward).normalized;
                var v=Vector3.Cross(axis,u);
                for(int i=0;i<count;i++)
                {
                    float q=(i+.5f)/count, a=turn+i*2.39996f;
                    var level=u*Cos(a)+v*Sin(a);
                    float rise=Lerp(.86f,-.20f,q);
                    var way=(level*Sqrt(1-rise*rise)+axis*rise).normalized;
                    float length=.185f*size*Lerp(.74f,1.10f,q), wide=corner*length*.20f;
                    var across=Vector3.Cross(axis,level).normalized;
                    var root=limb.top-axis*(.055f*size*q);
                    var mid=root+way*(length*.55f);
                    var tip=root+way*length-Vector3.up*(length*Lerp(.08f,.30f,q));
                    // The fraction names the leaf. It orders unfolding, turning and falling.
                    float blade=1.06f+.88f*Repeat(.618034f*(12*buds+i),1);
                    var joint=limb.Joint(1);
                    var low=Color.Lerp(Deep,Light,.15f+.35f*(1-q)); low.a=1;
                    var high=Color.Lerp(Deep,Light,.55f+.45f*(1-q)); high.a=1;
                    var up=Vector3.Cross(mid-root,across).normalized;
                    if(Vector3.Dot(up,axis+way*.01f)<0) up=-up;
                    var over=Vector3.Cross(tip-mid,across).normalized;
                    if(Vector3.Dot(over,up)<0) over=-over;
                    var middle=((up+over)*.5f).normalized;
                    const float foot=2*LeafPart+.01f;
                    int b=Point(root,up,low,0,foot,0,joint,Vector3.zero,0,blade);
                    for(int k=-1;k<=1;k+=2)
                        Point(mid+across*(k*wide),(middle-across*(k*.6f)).normalized,Color.Lerp(low,high,.6f),
                            k*corner,foot+.49f,.005f,joint,across*(k*wide),0,blade);
                    Point(tip,over,high,0,foot+.98f,.018f,joint,Vector3.zero,0,blade);
                    Face(b,b+1,b+2);
                    Face(b+1,b+3,b+2);
                }
            }

            // Two broad wedges with the leaf area of the whole tuft.
            void Tassel(Limb limb,float turn,float size)
            {
                for(int i=0;i<2;i++)
                {
                    var level=Ray(turn+i*PI);
                    var across=Vector3.Cross(Vector3.up,level)*(.10f*size);
                    // One stands like the young leaves, the other hangs like the old.
                    var root=limb.top-level*(.03f*size)+Vector3.up*(i==0 ? -.03f*size : .03f*size);
                    var end=limb.top+level*(.17f*size)+Vector3.up*(i==0 ? .13f*size : -.12f*size);
                    var n=(Vector3.up*(i==0 ? .8f : 1)+level*(i==0 ? -.6f : .7f)).normalized;
                    float blade=1.06f+.88f*Repeat(.618034f*(2*buds+i),1);
                    var tint=Color.Lerp(Deep,Light,.50f); tint.a=1;
                    // Beside the pale rib, which would else cover the wedge.
                    int b=Point(root,n,tint,.5f,2*LeafPart+.5f,0,limb.Joint(1),Vector3.zero,0,blade);
                    for(int k=-1;k<=1;k+=2)
                        Point(end+across*k,n,tint,.5f,2*LeafPart+.5f,.018f,limb.Joint(1),across*k,0,blade);
                    Face(b,b+1,b+2);
                }
            }

            // Each nut is a square that the shader turns to the eye and cuts out, husk,
            // split and all. The corners lie in the margin, the radius in the spare slot.
            void Pair(Limb limb,float turn)
            {
                float radius=.027f, blade=1.06f+.88f*Repeat(.618034f*buds,1);
                for(int i=0;i<2;i++)
                {
                    var o=Ray(turn+.4f+i*PI);
                    var at=limb.top+o*(radius*.92f)-Vector3.up*(radius*(1.75f+.35f*i));
                    int first=points.Count;
                    for(int c=0;c<4;c++)
                    {
                        float x=(c&1)==0 ? -1 : 1, y=c<2 ? 0 : 1;
                        Point(at,Vector3.up,Husk,x,2*NutPart+.01f+.98f*y,.012f,limb.Joint(1),Vector3.zero,radius,blade);
                    }
                    faces.AddRange(new[]{first,first+2,first+3,first,first+3,first+1});
                }
            }

            internal Mesh Finish()
            {
                var mesh=new Mesh{name=name,hideFlags=HideFlags.DontSave};
                mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetColors(colors);
                mesh.SetUVs(0,blades); mesh.SetUVs(1,joints); mesh.SetUVs(2,tissue); mesh.SetUVs(3,crowns);
                mesh.SetTriangles(faces,0);
                // Include the largest deflection under wind and jet wash.
                var bounds=mesh.bounds;
                bounds.Expand(.8f);
                mesh.bounds=bounds;
                return mesh;
            }
        }
    }
}
