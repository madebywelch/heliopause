using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The tools a pilot works with all day, drawn from the parts a workshop would
    // make them of: turned, cast, bent and bolted. Millimetres in the frame of the
    // grip, Z to the work and Y up.
    public sealed partial class HeldTools
    {
        sealed partial class Casting
        {
            // Looks at a part from its left side: X is the tool's Z, Y stays up.
            static readonly Quaternion Side=Quaternion.Euler(0,-90,0);
            static readonly Quaternion Back=Quaternion.Euler(0,180,0);

            struct Rim { internal Vector2 At, Out; }
            static readonly List<Rim> outline=new(), section=new();

            // Rounds the corners of a line. X and Y are the corner, Z its radius. The
            // outside lies to the right of the way it is walked.
            static List<Rim> Round(List<Rim> into,bool closed,Vector3[] corners)
            {
                into.Clear();
                int n=corners.Length;
                for(int i=0;i<n;i++)
                {
                    Vector2 p=corners[i], a=corners[(i+n-1)%n], b=corners[(i+1)%n];
                    var from=(p-a).normalized; var to=(b-p).normalized;
                    if(!closed && i==0) from=to;
                    if(!closed && i==n-1) to=from;
                    var first=new Vector2(from.y,-from.x); var last=new Vector2(to.y,-to.x);
                    float turn=Atan2(from.x*to.y-from.y*to.x,Vector2.Dot(from,to));
                    float half=Tan(Abs(turn)*.5f);
                    if(half<.001f) { into.Add(new Rim { At=p, Out=first }); continue; }
                    float back=Min(corners[i].z*half,.49f*Min((p-a).magnitude,(b-p).magnitude)), r=back/half, bow=Sign(turn);
                    var centre=p-from*back-first*(r*bow);
                    int steps=Max(1,CeilToInt(Abs(turn)/(PI*.5f)*(r<2.5f?2:r<9?4:7)));
                    for(int k=0;k<=steps;k++)
                    {
                        float t=turn*k/steps, c=Cos(t), s=Sin(t);
                        var way=new Vector2(first.x*c-first.y*s,first.x*s+first.y*c);
                        into.Add(new Rim { At=centre+way*(r*bow), Out=way });
                    }
                }
                return into;
            }

            static List<Rim> Circle(int sides)
            {
                outline.Clear();
                for(int i=0;i<sides;i++) outline.Add(new Rim { Out=new Vector2(Cos(2*PI*i/sides),Sin(2*PI*i/sides)) });
                return outline;
            }

            int Point(Vector3 at,Vector3 normal)
            {
                vertices.Add(at*.001f);
                normals.Add(normal);
                batch.Add(new Vector2(.5f,0));
                return vertices.Count-1;
            }

            List<int> Faces(int mat)
            {
                while(faces.Count<=mat) faces.Add(new List<int>());
                return faces[mat];
            }

            static void Face(List<int> index,int a,int b,int c) { index.Add(a); index.Add(b); index.Add(c); }

            // Carries a section round an outline. The section runs from the back to the
            // front, X is how far it stands out of the outline and Y how far along.
            void Loft(int mat,Vector3 at,Quaternion q,List<Rim> rim,bool capped,params Vector3[] profile)
            {
                var index=Faces(mat);
                var cut=Round(section,false,profile);
                int n=rim.Count, start=vertices.Count;
                foreach(var s in cut)
                foreach(var o in rim)
                {
                    var p=o.At+o.Out*s.At.x;
                    Point(at+q*new Vector3(p.x,p.y,s.At.y),q*new Vector3(o.Out.x*s.Out.x,o.Out.y*s.Out.x,s.Out.y));
                }
                for(int k=0;k+1<cut.Count;k++)
                for(int i=0;i<n;i++)
                {
                    if((cut[k].At-cut[k+1].At).sqrMagnitude<1e-6f) continue;
                    int a=start+k*n+i, b=start+k*n+(i+1)%n;
                    // A turned part may close on its own axis.
                    bool spin=rim[0].At==rim[1].At;
                    if(!spin || cut[k].At.x>.001f) Face(index,a,b,a+n);
                    if(!spin || cut[k+1].At.x>.001f) Face(index,a+n,b,b+n);
                }
                if(!capped) return;
                Lid(index,at,q,rim,cut[0].At,-1);
                Lid(index,at,q,rim,cut[^1].At,1);
            }

            // Closes an outline of any shape, one ear after another.
            void Lid(List<int> index,Vector3 at,Quaternion q,List<Rim> rim,Vector2 cut,int way)
            {
                int start=vertices.Count;
                var flat=new List<Vector2>();
                var left=new List<int>();
                foreach(var o in rim)
                {
                    var p=o.At+o.Out*cut.x;
                    if(flat.Count>0 && (p-flat[^1]).sqrMagnitude<1e-4f) continue;
                    left.Add(flat.Count);
                    flat.Add(p);
                    Point(at+q*new Vector3(p.x,p.y,cut.y),q*new Vector3(0,0,way));
                }
                static float Turn(Vector2 a,Vector2 b,Vector2 c) => (b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);
                while(left.Count>2)
                {
                    int ear=-1;
                    float best=-1;
                    for(int i=0;i<left.Count;i++)
                    {
                        Vector2 a=flat[left[(i+left.Count-1)%left.Count]], b=flat[left[i]], c=flat[left[(i+1)%left.Count]];
                        if(Turn(a,b,c)<=0) continue;
                        bool clear=true;
                        foreach(int k in left)
                        {
                            var p=flat[k];
                            if(p==a || p==b || p==c) continue;
                            if(Turn(a,b,p)>=0 && Turn(b,c,p)>=0 && Turn(c,a,p)>=0) { clear=false; break; }
                        }
                        float shape=-(a-c).sqrMagnitude;
                        if(clear && (ear<0 || shape>best)) { ear=i; best=shape; }
                    }
                    if(ear<0) ear=0;
                    int before=start+left[(ear+left.Count-1)%left.Count], tip=start+left[ear], after=start+left[(ear+1)%left.Count];
                    if(way<0) Face(index,before,after,tip); else Face(index,before,tip,after);
                    left.RemoveAt(ear);
                }
            }

            static int Sides(float r) => r<5?10:r<9?14:r<16?20:r<30?28:r<50?40:52;

            // On the lathe. X is the radius, Y the place along the axis, Z how round the edge is.
            void Turned(int mat,Vector3 at,Quaternion q,params Vector3[] profile)
            {
                float r=0;
                foreach(var p in profile) r=Max(r,p.x);
                Loft(mat,at,q,Circle(Sides(r)),false,profile);
            }

            void Ring(int mat,Vector3 at,Quaternion q,float r,float from,float to,float edge) =>
                Turned(mat,at,q,new(0,from),new(r,from,edge),new(r,to,edge),new(0,to));

            // A cap screw with its socket, seated on the face it looks out of.
            void Screw(Vector3 at,Quaternion q,float d)
            {
                float r=d*.5f;
                Loft(Steel,at,q,Circle(12),false,new(r,-1),new(r,.55f*r,.5f),new(.55f*r,.55f*r,.2f),new(.5f*r,.1f*r));
                Loft(Rubber,at,q,Circle(6),false,new(.55f*r,.12f*r),new(0,.12f*r));
            }

            // A screw sunk in a bore of a moulded shell.
            void Sunk(Vector3 at,Quaternion q)
            {
                Loft(Rubber,at,q,Circle(14),false,new(5.4f,-1),new(5.4f,.25f),new(0,.25f));
                Loft(Steel,at,q,Circle(12),false,new(3.6f,0),new(3.6f,.9f,.4f),new(1.8f,.9f,.2f),new(1.6f,.3f));
            }

            // Along a line in space, a radius for each point of it.
            readonly List<Vector3> line=new();
            readonly List<float> girth=new();
            void Sweep(int mat,int sides)
            {
                var index=Faces(mat);
                int start=vertices.Count, n=line.Count;
                var up=Vector3.zero;
                for(int i=0;i<n;i++)
                {
                    var way=(line[Min(n-1,i+1)]-line[Max(0,i-1)]).normalized;
                    if(i==0) up=Vector3.Cross(way,Abs(way.y)<.8f?Vector3.up:Vector3.right).normalized;
                    up=Vector3.ProjectOnPlane(up,way).normalized;
                    var side=Vector3.Cross(way,up);
                    float run=(line[Min(n-1,i+1)]-line[Max(0,i-1)]).magnitude;
                    float slope=(girth[Min(n-1,i+1)]-girth[Max(0,i-1)])/Max(.01f,run);
                    for(int k=0;k<sides;k++)
                    {
                        float a=2*PI*k/sides;
                        var d=up*Cos(a)+side*Sin(a);
                        Point(line[i]+d*girth[i],(d-way*slope).normalized);
                        if(i==0) continue;
                        int p=start+i*sides+k, o=start+i*sides+(k+1)%sides;
                        Face(index,p-sides,o-sides,p);
                        Face(index,p,o-sides,o);
                    }
                }
                line.Clear();
                girth.Clear();
            }

            // Tube or cable, straight between its bends.
            void Bent(int mat,float r,float bend,params Vector3[] corners)
            {
                line.Add(corners[0]);
                for(int i=1;i+1<corners.Length;i++)
                {
                    Vector3 p=corners[i], a=corners[i-1]-p, b=corners[i+1]-p;
                    float t=Min(bend,.49f*Min(a.magnitude,b.magnitude));
                    for(int k=0;k<=6;k++)
                    {
                        float u=k/6f;
                        line.Add(p+a.normalized*(t*(1-u)*(1-u))+b.normalized*(t*u*u));
                    }
                }
                line.Add(corners[^1]);
                for(int i=0;i<line.Count;i++) girth.Add(r);
                Sweep(mat,r<4?8:12);
            }

            // Paint on a cone, gone where the work has rubbed it off.
            void Worn(int mat,Vector3 at,Quaternion q,float z0,float r0,float z1,float r1,float lost)
            {
                const int sides=144;
                var index=Faces(mat);
                int start=vertices.Count;
                float slope=(r1-r0)/(z1-z0);
                var tilt=new Vector2(1,-slope).normalized;
                for(int ring=0;ring<4;ring++)
                for(int i=0;i<sides;i++)
                {
                    float a=2*PI*i/sides, bite=.5f+.22f*Sin(2*a+.7f)+.15f*Sin(5*a+2.1f)+.09f*Sin(13*a)+.07f*Sin(23*a+1.3f)+.05f*Sin(41*a);
                    float z=ring<2?z0:z1-lost*Clamp01(bite), r=r0+(z-z0)*slope+(ring is 1 or 2?.5f:-.1f);
                    var d=new Vector3(Cos(a),Sin(a),0);
                    Point(at+q*(d*r+Vector3.forward*z),q*(d*tilt.x+Vector3.forward*tilt.y));
                    if(ring==0) continue;
                    int p=start+ring*sides+i, o=start+ring*sides+(i+1)%sides;
                    Face(index,p-sides,o-sides,p);
                    Face(index,p,o-sides,o);
                }
            }

            // A grip ring: lands and grooves round an axis.
            void Knurl(int mat,Vector3 at,Quaternion q,int lands,float r,float deep,params Vector3[] profile)
            {
                var grooves=new Vector3[4*lands];
                for(int i=0;i<lands;i++)
                for(int k=0;k<4;k++)
                {
                    float a=2*PI*(i+new[]{0,.55f,.68f,.87f}[k])/lands, far=k<2?r:r-deep;
                    grooves[4*i+k]=new Vector3(Cos(a)*far,Sin(a)*far,.6f);
                }
                Loft(mat,at,q,Round(outline,true,grooves),true,profile);
            }

            // Two moulded shells that meet over a dark tongue. The seam runs all the way round.
            void Shells(Vector3[] shell,float wide,float edge)
            {
                Loft(Rubber,default,Side,Round(outline,true,shell),true,new(-2.4f,-4),new(-2.4f,4));
                for(int s=-1;s<=1;s+=2)
                {
                    var plan=s<0?shell:System.Array.ConvertAll(shell,p=>new Vector3(-p.x,p.y,p.z));
                    if(s>0) System.Array.Reverse(plan);
                    Loft(Pale,default,s<0?Side:Side*Back,Round(outline,true,plan),true,new(-3,.8f),new(0,.8f,1),new(0,wide-1.25f*edge,1.75f*edge),new(-edge,wide,1.5f*edge),new(-edge-4.5f,wide));
                }
            }

            // What all of them have in common: one battery fits any.
            void Battery(int shell=Pale)
            {
                // The shoe on the handle, and the pack that slides on from the front.
                Loft(Alloy,new(0,-63,0),Vertical,Round(outline,true,new Vector3[]{new(-21,-28,9),new(21,-28,9),new(21,27,9),new(-21,27,9)}),true,
                    new(4,-9,0),new(6,-9,1.5f),new(6,-3,2),new(-1,3,1.5f),new(-6,3));
                Vector3[] plan={new(-33,-46,11),new(33,-46,11),new(33,34,13),new(-33,34,13)};
                Loft(Rubber,new(0,-72,0),Vertical,Round(outline,true,plan),true,new(-6,-32),new(-1,-32,4),new(0,-17,1),new(0,-15.5f,.8f),new(-2,-15.5f));
                Loft(Rubber,new(0,-72,0),Vertical,Round(outline,true,plan),false,new(-2,-16),new(-2,-13));
                Loft(shell,new(0,-72,0),Vertical,Round(outline,true,plan),true,new(-2,-14),new(0,-14,.8f),new(0,0,4),new(-7,0));
                // The latch is pressed to draw it off.
                Loft(AmberSeal,new(0,-79,46),Quaternion.identity,Round(outline,true,new Vector3[]{new(-13,-4,3),new(13,-4,3),new(13,4,3),new(-13,4,3)}),true,
                    new(0,-3),new(0,3,1.2f),new(-2,3));
                for(int i=-1;i<=1;i++) Body(AmberSeal,new(i*6,-79,49),1.6f,5,1.6f,.7f,.5f);
                for(int s=-1;s<=1;s+=2) for(int h=0;h<2;h++) Sunk(new(s*33,-94,-20+h*46),Quaternion.Euler(0,s*90,0));
            }

            // The first finger lies on it, so below the knuckle it is pressed home. Two halves
            // where the tool works both ways.
            void Trigger(bool both)
            {
                Loft(Alloy,new(0,0,0),Side,Round(outline,true,new Vector3[]{new(16,58,1),new(16,30,1),new(21.6f,30,1),new(21.6f,58,1)}),true,new(-1,-8),new(0,-8,.8f),new(0,8,.8f),new(-1,8));
                void Half(params Vector3[] shape) => Loft(AmberSeal,new(0,0,0),Side,Round(outline,true,shape),true,new(-.9f,-6.5f),new(0,-6.5f,.9f),new(0,6.5f,.9f),new(-.9f,6.5f));
                if(!both) Half(new(20,57,1),new(20,31,1),new(21.9f,31,1),new(22.2f,46.5f,4),new(27.5f,50,5),new(31.5f,57,2));
                else
                {
                    Half(new(20,57,1),new(20,45,1),new(21.9f,45,1),new(27,50,5),new(31.5f,57,2));
                    Half(new(20,43.6f,1),new(20,31,1),new(21.9f,31,1),new(21.9f,43.6f,1));
                }
            }

            // The casting that carries a housing on the handle.
            void Neck(float wide,float top)
            {
                Loft(Alloy,default,Vertical,Round(outline,true,new Vector3[]{new(-19,-24,10),new(19,-24,10),new(19,19,10),new(-19,19,10)}),true,
                    new(0,58),new(0,66,6),new(wide,top,2),new(wide,top+5));
            }

            // It throws the locks of a panel from the outside. After the pistol grip tool that
            // astronauts drive bolts with, readout at the back, and an impact wrench of the
            // workshop, two moulded shells round a cast gear case.
            void Driver()
            {
                var axis=new Vector3(0,118,0);
                Battery();
                Trigger(false);
                Neck(5,82);

                Shells(new Vector3[]{new(-37,101,13),new(-19,82,16),new(46,82,22),new(72,91,24),new(98,91,13),new(98,147,13),new(80,161,24),new(-26,161,18),new(-37,152,13)},40,8);
                for(int s=-1;s<=1;s+=2)
                {
                    var out_=Quaternion.Euler(0,s*90,0);
                    // The motor breathes through the shell.
                    for(int i=0;i<5;i++)
                    {
                        var slot=new Vector3(s*39.5f,121,37+i*9);
                        var way=out_*Quaternion.Euler(0,0,s*14);
                        Loft(Rubber,slot,way,Round(outline,true,new Vector3[]{new(-1.9f,-14,1.8f),new(1.9f,-14,1.8f),new(1.9f,14,1.8f),new(-1.9f,14,1.8f)}),true,new(0,0),new(0,.75f));
                        Loft(Pale,slot,way,Round(outline,true,new Vector3[]{new(-1.9f,-14,1.8f),new(1.9f,-14,1.8f),new(1.9f,14,1.8f),new(-1.9f,14,1.8f)}),false,new(1.6f,0),new(1.5f,1.8f,.6f),new(0,1.8f,.5f),new(0,0));
                    }
                    // Where it lies on its side, and where the other hand steadies it.
                    Loft(Rubber,new(s*39.5f,0,0),out_,Round(outline,true,s<0?new Vector3[]{new(-21,108,6),new(-9,97,6),new(24,97,6),new(24,146,6),new(-21,146,6)}:new Vector3[]{new(-24,97,6),new(9,97,6),new(21,108,6),new(21,146,6),new(-24,146,6)}),true,
                        new(0,-1),new(0,3,1.4f),new(-3,3));
                    for(int i=0;i<5;i++) Body(Rubber,new(s*42.6f,108+i*8,2),2.2f,3.2f,34,1,.8f);
                    foreach(var (z,y) in new[]{(29f,97f),(83f,104f),(83f,140f),(29f,147f)}) Sunk(new(s*39.8f,y,z),out_);
                }

                // Gear case: a flange on four screws, webs, and a boot that takes the knocks.
                Vector3[] plate={new(-35,-26,12),new(35,-26,12),new(35,28,12),new(-35,28,12)};
                Loft(Rubber,axis,Quaternion.identity,Round(outline,true,plate),false,new(-1.5f,94),new(-1.5f,102));
                Loft(Alloy,axis,Quaternion.identity,Round(outline,true,plate),true,new(-2,100),new(0,100,1),new(0,108,1.6f),new(-3,108));
                for(int s=-1;s<=1;s+=2) for(int h=-1;h<=1;h+=2) Screw(axis+new Vector3(s*28.5f,h*20.5f+1,108),Quaternion.identity,8);
                Turned(Alloy,axis,Quaternion.identity,new(30,106),new(30,121,4),new(25.5f,128,3),new(24.5f,150,2),new(0,150));
                for(int i=0;i<8;i++)
                {
                    var q=Quaternion.Euler(0,0,45*i+22.5f);
                    Loft(Alloy,axis,q*Side,Round(outline,true,new Vector3[]{new(106,20,1),new(144,20,1),new(144,25.5f,2),new(120,33,5),new(106,34,1)}),true,new(-.8f,-1.7f),new(0,-1.7f,.7f),new(0,1.7f,.7f),new(-.8f,1.7f));
                }
                Turned(Rubber,axis,Quaternion.identity,new(24,140),new(29,140,2),new(30.5f,150,3),new(28,156,2),new(17,156));

                // The chuck: draw the sleeve back and the key drops out.
                Turned(Steel,axis,Quaternion.identity,new(16.5f,152),new(16.5f,162,1),new(14,164),new(14,186,1.4f),new(8,186));
                Knurl(Alloy,axis,Quaternion.identity,14,18.6f,1.6f,new(-2.5f,164),new(0,166.5f,1),new(0,177,1),new(-1.5f,179.5f,.6f),new(-3,179.5f));
                Turned(AmberSeal,axis,Quaternion.identity,new(14,179),new(16.6f,179,.6f),new(16.6f,181.8f,.6f),new(14,181.8f));
                Ring(Steel,axis,Quaternion.identity,8,182,197,1);
                // Three lobes turn the cam of a lock.
                var lobes=new Vector3[6];
                for(int i=0;i<6;i++)
                {
                    float a=PI*i/3+PI/6, r=i%2==0?13.5f:7.2f;
                    lobes[i]=new Vector3(Cos(a)*r,Sin(a)*r,i%2==0?3:4);
                }
                Loft(Steel,axis,Quaternion.identity,Round(outline,true,lobes),true,new(-2,192),new(0,194,.8f),new(0,206,.8f),new(-2,209));

                // The foot stands in the next hole of the panel and takes the twist off the wrist.
                Loft(Alloy,default,Side,Round(outline,true,new Vector3[]{new(106,79,4),new(150,79,5),new(150,90,4),new(128,98,8),new(106,99,2)}),true,new(-1.6f,-9),new(0,-9,1.6f),new(0,9,1.6f),new(-1.6f,9));
                Turned(Steel,new(0,85,0),Quaternion.identity,new(5,140),new(5,193,1),new(3,200,1),new(0,200));
                Turned(AmberSeal,new(0,85,0),Quaternion.identity,new(5,166),new(7,166,.8f),new(7,170,.8f),new(5,170));
                Screw(new(9,86,140),Quaternion.Euler(0,90,0),7);

                // Keys for other locks stand in a rubber rack on a rail.
                Loft(Alloy,new(0,159,30),Vertical,Round(outline,true,new Vector3[]{new(-15,-48,3),new(15,-48,3),new(15,48,3),new(-15,48,3)}),true,new(0,-2),new(0,4,1),new(-1,4));
                Loft(Rubber,new(0,162,30),Vertical,Round(outline,true,new Vector3[]{new(-13,-46,5),new(13,-46,5),new(13,46,5),new(-13,46,5)}),true,new(0,0),new(0,9,2),new(-3,9));
                for(int i=0;i<4;i++)
                {
                    float r=i==3?6.6f:8.4f;
                    Turned(Steel,new(0,168,-4+i*23),Vertical,new(r,0),new(r,14,1),new(r-2.6f,14,.4f),new(r-2.6f,6),new(0,6));
                }
                // Two lamps in hoods, aimed at the joint.
                for(int s=-1;s<=1;s+=2)
                {
                    var at=new Vector3(s*27,152,0);
                    Turned(Alloy,at,Quaternion.identity,new(8,92),new(9.5f,104,2),new(9.5f,122,.8f),new(7.4f,122,.5f),new(7.4f,116));
                    Turned(Lens,at,Quaternion.identity,new(7.5f,116.5f),new(4,118,3),new(0,118.4f));
                }

                Readout();
            }

            // The readout in its frame, on a gasket that keeps the hammering out of it.
            void Readout()
            {
                Vector3[] face={new(-52,-32,10),new(52,-32,10),new(52,32,10),new(-52,32,10)};
                Loft(Rubber,new(0,122,0),Back,Round(outline,true,new Vector3[]{new(-34,-21,14),new(34,-21,14),new(34,33,14),new(-34,33,14)}),false,new(0,34),new(0,37,1),new(-3,39.5f,2),new(0,42,1),new(0,46));
                Loft(Alloy,new(0,136,0),Back,Round(outline,true,face),true,new(-9,43),new(-6,43,1),new(5,49,3),new(6.5f,58,1.6f),new(3.4f,59.6f,.8f),new(1.6f,56.4f),new(1,55));
                Loft(Glass,new(0,136,0),Back,Round(outline,true,face),true,new(2.4f,52),new(2.4f,56.2f));
                for(int s=-1;s<=1;s+=2) for(int h=-1;h<=1;h+=2) Screw(new(s*46,136+h*26,-46),Quaternion.identity,5);
            }

            // A suction lance: what digs with air has a worn mouth, a rubber joint behind it,
            // a blower in a scroll and a clear drum that is emptied by its lid. After the
            // lances of suction excavators, their hoses on cam couplings, and a leaf vacuum
            // that is carried by two handles.
            void Mover()
            {
                var axis=new Vector3(0,122,0);
                var pump=new Vector3(6,124,0);
                var drum=new Vector3(-104,0,-14);
                Battery();
                Trigger(true);
                Neck(4,84);

                // The scroll of the blower widens round to its outlet at the top left.
                var scroll=new List<Vector3>{new(-14,54,10),new(-46,54,10)};
                for(int i=0;i<=15;i++)
                {
                    float a=(180+i*19.2f)*Deg2Rad, r=Lerp(46,40,i/15f);
                    scroll.Add(new Vector3(Cos(a)*r,Sin(a)*r,40));
                }
                var spiral=scroll.ToArray();
                Loft(Pale,pump,Quaternion.identity,Round(outline,true,spiral),true,new(-9,-4),new(0,-4,8),new(0,31,.8f),new(-2,31));
                Loft(Pale,pump,Quaternion.identity,Round(outline,true,spiral),true,new(-2,37),new(0,37,.8f),new(0,73,8),new(-9,73));
                Loft(Alloy,pump,Quaternion.identity,Round(outline,true,spiral),true,new(2.5f,30.5f),new(4,30.5f,1),new(4,37.5f,1),new(2.5f,37.5f));
                foreach(float turn in new[]{-150f,-115,-78,-42,-8,28,62})
                {
                    float a=turn*Deg2Rad, r=Lerp(46,40,(turn+180)/288)+4;
                    var at=pump+new Vector3(Cos(a)*r,Sin(a)*r,0);
                    Ring(Alloy,at,Quaternion.identity,5.6f,30.5f,37.5f,1);
                    Screw(at+Vector3.forward*37.5f,Quaternion.identity,6);
                    Screw(at+Vector3.forward*30.5f,Back,6);
                }
                // Clean air comes from the lid of the drum by a short elbow.
                Loft(Alloy,new(-24.5f,176,34),Vertical,Round(outline,true,new Vector3[]{new(-16,-20,6),new(16,-20,6),new(16,20,6),new(-16,20,6)}),true,new(-2,-4),new(0,-4,1),new(0,3,1),new(-14,10,3),new(-14,12));
                Bent(Rubber,11,18,new(-24.5f,180,34),new(-24.5f,205,30),new(-50,206,-6),new(-72,206,-12));
                Ring(Steel,new(-24.5f,186,33.5f),Vertical,12.4f,-3,3,1);

                // The motor cools in its own fins, a guard keeps it off the sleeve.
                Turned(Alloy,pump,Back,new(34,2),new(40,4,1),new(40,13,2),new(33,16));
                var can=new List<Vector3>{new(33,14)};
                for(int i=0;i<8;i++) { float z=19+i*7.5f; can.AddRange(new Vector3[]{new(33,z,.8f),new(39.5f,z+.6f,.8f),new(39.5f,z+3,.8f),new(33,z+3.6f,.8f)}); }
                can.Add(new(33,80));
                Turned(Alloy,pump,Back,can.ToArray());
                Turned(Pale,pump,Back,new(33,78),new(37,79,1.4f),new(37,92,6),new(25,97,2),new(25,95));
                Turned(Rubber,pump,Back,new(25,96),new(25,99,1),new(20,105,3),new(0,105));
                for(int i=0;i<9;i++)
                {
                    var q=Quaternion.Euler(0,0,40*i);
                    Loft(Rubber,pump+q*new Vector3(0,36.6f,-86),q*Quaternion.Euler(-90,0,0),Round(outline,true,new Vector3[]{new(-6,-2.6f,1.6f),new(6,-2.6f,1.6f),new(6,2.6f,1.6f),new(-6,2.6f,1.6f)}),true,new(0,-1),new(0,.7f,.4f),new(-1,.7f));
                }
                for(int i=0;i<3;i++) Screw(pump+Quaternion.Euler(0,0,120*i)*new Vector3(0,29,-94.8f),Back*Quaternion.Euler(20,0,0),6);
                // Set down, it stands on this foot.
                Loft(Alloy,new(6,83,-50),Vertical,Round(outline,true,new Vector3[]{new(-22,-28,6),new(22,-28,6),new(22,28,6),new(-22,28,6)}),true,new(-2,0),new(0,0,1),new(-6,14,2),new(-6,16));
                Loft(Rubber,new(6,71,-50),Vertical,Round(outline,true,new Vector3[]{new(-33,-34,12),new(33,-34,12),new(33,34,12),new(-33,34,12)}),true,new(-6,0),new(-1,0,3),new(0,8,1),new(-2,13,2),new(-6,13));

                // A bent tube to lift it by.
                Bent(Steel,4.5f,15,new(6,156,58),new(6,194,58),new(6,194,-24),new(6,158,-24));
                for(int i=0;i<2;i++) Turned(Steel,new(6,0,58-i*82),Vertical,new(4,161),new(9,162,1),new(9,167,1),new(5,171));
                Turned(Rubber,new(6,194,17),Quaternion.identity,new(4,-29),new(7,-29,1.5f),new(8,-24,2),new(8,24,2),new(7,29,1.5f),new(4,29));

                // The barrel: a flange, a rubber joint that keeps the shaking out of the
                // handles, and the steel pipe the mouth is welded to.
                Turned(Alloy,axis,Quaternion.identity,new(30,72),new(47,73,1),new(47,81,1.6f),new(40,83,3),new(36,94,2),new(36,102));
                for(int i=0;i<6;i++) { var q=Quaternion.Euler(0,0,60*i+12); Screw(axis+q*new Vector3(0,42.5f,81),Quaternion.identity,7); }
                Turned(Rubber,axis,Quaternion.identity,new(35,96),new(38.5f,96,1),new(38.5f,107,1),new(35,110,2),new(40.5f,115,3),new(35,120,2),new(40.5f,125,3),new(35,130,2),new(40.5f,135,3),new(35,140,2),new(38.5f,143,1),new(38.5f,154,1),new(35,154));
                foreach(float z in new[]{102f,148.5f})
                {
                    Turned(Steel,axis,Quaternion.identity,new(38,z-3.4f),new(39.7f,z-3.4f,.5f),new(39.7f,z+3.4f,.5f),new(38,z+3.4f));
                    Body(Steel,axis+Quaternion.Euler(0,0,-52)*new Vector3(0,42,z),15,6,9,2,1);
                    Screw(axis+Quaternion.Euler(0,0,-52)*new Vector3(7.5f,42,z),Quaternion.Euler(0,0,-52)*Quaternion.Euler(0,90,0),5.5f);
                }
                Turned(Alloy,axis,Quaternion.identity,new(36,150),new(36,214));
                // The clamp of the second handle, drawn together by two screws.
                Turned(Alloy,axis,Quaternion.identity,new(36,162),new(41,162,1.2f),new(41,190,1.2f),new(36,190));
                Loft(Alloy,default,Side,Round(outline,true,new Vector3[]{new(158,76,4),new(194,76,4),new(190,96,5),new(162,96,5)}),true,new(-2,-15),new(0,-15,2),new(0,15,2),new(-2,15));
                for(int s=-1;s<=1;s+=2) for(int i=0;i<2;i++) Screw(new(s*15,87,168+i*16),Quaternion.Euler(0,s*90,0),7);
                Body(Rubber,MoverRig.Fore*1000,33,41,96,14,4,MoverRig.Hold*Vertical);
                Loft(Alloy,new(0,-18,176),MoverRig.Hold*Vertical,Round(outline,true,new Vector3[]{new(-18,-22,13),new(18,-22,13),new(18,22,13),new(-18,22,13)}),true,new(-5,-4),new(0,-1,2),new(0,5,2),new(-3,7));

                // The mouth: one cone of steel, open to the front, bare where stones have
                // had the paint. Six webs stiffen it and a cross keeps boulders out.
                Turned(Steel,axis,Quaternion.identity,new(37,207),new(42,207,1),new(42,216,3),new(68.5f,284,3),new(71,293,1),new(72,298,2),new(69,302,1.6f),new(65,300,1),new(62,284,3),new(38,222));
                Turned(Rubber,axis,Quaternion.identity,new(40,226),new(0,226));
                Worn(Alloy,axis,Quaternion.identity,218,43.3f,284,69.1f,24);
                Ring(AmberSeal,axis,Quaternion.identity,43.4f,213,218,1);
                for(int i=0;i<6;i++)
                    Loft(Alloy,axis,Quaternion.Euler(0,0,60*i+30)*Side,Round(outline,true,new Vector3[]{new(210,38,1),new(224,42,1),new(281,64,1),new(281,72.5f,2),new(262,70.5f,8),new(222,52,8),new(210,48,2)}),true,new(-1,-2.6f),new(0,-2.6f,1),new(0,2.6f,1),new(-1,2.6f));
                for(int i=0;i<2;i++) Body(Steel,axis+Vector3.forward*274,8,118,8,4,1,Quaternion.Euler(0,0,45+90*i));
                // The ring that the lamps sit in.
                Turned(Rubber,axis,Quaternion.identity,new(66,283),new(72,283,1.5f),new(75.5f,289,1),new(75.5f,293,1.5f),new(70,294));

                // The feed of the lamps, clipped along the barrel.
                var up=new Vector3(.8f,.6f,0);
                Bent(Rubber,3,16,axis+up*38+Vector3.forward*70,axis+up*45.5f+Vector3.forward*94,axis+up*45.5f+Vector3.forward*210,axis+up*74+Vector3.forward*280,axis+up*73+Vector3.forward*288);
                foreach(float z in new[]{176f,212f})
                {
                    Turned(Steel,axis+up*45.5f,Quaternion.identity,new(3,z-4),new(4.3f,z-4,.4f),new(4.3f,z+4,.4f),new(3,z+4));
                    Body(Steel,axis+up*41+Vector3.forward*z,3,9,8,1.2f,.6f,Quaternion.Euler(0,0,-53));
                }

                // A clear drum between two caps on four rods. Two toggles let go of the lid.
                Turned(Alloy,drum,Vertical,new(0,44),new(38,44,5),new(48,51,3),new(48,60,1.4f),new(45.5f,62,.8f),new(45.5f,66,1),new(42,66),new(42,62),new(0,62));
                Turned(Rubber,drum,Vertical,new(43,59),new(46.8f,60.5f,1),new(46.8f,64,1),new(43,65));
                Turned(Rubber,drum,Vertical,new(43,195),new(46.8f,196,1),new(46.8f,199.5f,1),new(43,201));
                Turned(Alloy,drum,Vertical,new(0,198),new(42,198),new(42,194),new(45.5f,194,1),new(45.5f,198,.8f),new(48,200,1.4f),new(48,209,3),new(40,214,3),new(24,215,1),new(24,215));
                // The filter unscrews from the lid, by its wings.
                Turned(Pale,drum,Vertical,new(25,212),new(25,219,2),new(21,223,2),new(0,223));
                Body(Pale,drum+Vector3.up*224,40,7,9,3,2);
                Turned(Alloy,new(-72,206,-12),Quaternion.Euler(0,82,0),new(9,-18),new(14,-15,1),new(14,3,1.2f),new(11,5));
                for(int i=0;i<4;i++)
                {
                    var foot=drum+Quaternion.Euler(0,90*i+45,0)*Vector3.forward*46;
                    Ring(Steel,foot,Vertical,2.4f,54,206,.4f);
                    Loft(Steel,foot,Vertical,Circle(6),false,new(5,47),new(5,52.5f,.6f),new(0,52.5f));
                    Loft(Steel,foot,Vertical,Circle(6),false,new(5,206),new(5,214,.6f),new(0,214));
                }
                for(int s=-1;s<=1;s+=2)
                {
                    var q=Quaternion.Euler(0,s*62-90,0);
                    Body(Steel,drum+q*new Vector3(0,203,49),13,22,4,2,1,q);
                    Body(Steel,drum+q*new Vector3(0,193,48),17,4,6,1.6f,1,q);
                }
                // Two pads carry the drum on the side of the blower.
                Loft(Alloy,new(-50,120,-2),Quaternion.identity,Round(outline,true,new Vector3[]{new(-10,-20,3),new(14,-24,3),new(14,24,3),new(-10,20,3)}),true,new(-1,-26),new(0,-26,1.4f),new(0,14,1.4f),new(-1,14));
                for(int s=-1;s<=1;s+=2) Body(Rubber,new(-60,120+s*12,-9),5,12,32,2,1);

                // The hose climbs to the barrel before it meets the wrist. Steel wire in
                // rubber, a cam coupling at each end.
                Vector3 a0=new(-104,42,-14),b=new(-98,-25,72),c=new(-77,175,108),d=new(-34,112,196);
                Vector3 On(float t) { float u=1-t; return a0*(u*u*u)+b*(3*u*u*t)+c*(3*u*t*t)+d*(t*t*t); }
                const int turns=34, cuts=5;
                for(int i=0;i<=turns*cuts;i++)
                {
                    line.Add(On(i/(float)(turns*cuts)));
                    girth.Add((i%cuts) switch { 0=>15.4f, 1=>15.6f, 4=>15.6f, _=>17.8f });
                }
                Sweep(Rubber,22);
                void Coupling(Vector3 at,Vector3 way)
                {
                    var q=Quaternion.LookRotation(way);
                    Turned(Steel,at,q,new(15,-15),new(18.8f,-15,1),new(18.8f,-4,1),new(21.5f,-3,1),new(21.5f,9,1.4f),new(17,10));
                    for(int s=-1;s<=1;s+=2)
                    {
                        // An ear on its pin. Swung out, it lets the hose go.
                        Body(Alloy,at+q*new Vector3(s*23.5f,0,-3),4,9,24,2,1.2f,q);
                        Ring(Steel,at+q*new Vector3(s*22,0,5),q*Quaternion.Euler(90,0,0),3,-7,7,.8f);
                    }
                }
                Coupling(On(.028f),On(.05f)-On(0));
                Coupling(On(.955f),On(1)-On(.93f));
                var into=(d-c).normalized;
                Turned(Alloy,d,Quaternion.LookRotation(into),new(17,-8),new(17,24));
                Turned(Alloy,d,Quaternion.LookRotation(into),new(17,2),new(20,5,1.4f),new(20,9,1.4f),new(17,12));
            }
        }
    }
}
