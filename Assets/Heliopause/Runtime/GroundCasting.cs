using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The portable pump, its hose and tank, and the drill on three legs, drawn with the
    // lathe and the saw of the hand tools. Millimetres, Y up. Where things join: GroundKit.
    // The pump is after the small Honda WX site pumps, a volute and its motor in a tube
    // frame, with cam couplings. The tank is after the pillow tanks of field fuel depots.
    // The drill is after the Winkie, a drill one carries, with the head of a reverse
    // circulation rig: the ore comes up inside the rods and leaves by a hose at the top.
    public sealed partial class HeldTools
    {
        internal const int Cloth=8, Web=9;

        internal static FreightCasting Draw(GroundKit.Part part)
        {
            var c=new Casting();
            switch(part)
            {
                case GroundKit.Part.Pump: c.SitePump(); break;
                case GroundKit.Part.Caps: c.PumpCaps(); break;
                case GroundKit.Part.Coil: c.Coil(); break;
                case GroundKit.Part.Strainer: c.Strainer(default,Vector3.forward); break;
                case GroundKit.Part.Roll: c.Roll(); break;
                case GroundKit.Part.Crown: c.Crown(); break;
                case GroundKit.Part.Leg: c.Leg(false,false); break;
                case GroundKit.Part.HandledLeg: c.Leg(true,false); break;
                case GroundKit.Part.ChuteLeg: c.Leg(false,true); break;
                case GroundKit.Part.Foot: c.Foot(); break;
                case GroundKit.Part.Drum: c.Drum(); break;
                case GroundKit.Part.Chute: c.Chute(); break;
                case GroundKit.Part.Head: c.DrillHead(); break;
                case GroundKit.Part.Spindle: c.Spindle(); break;
                case GroundKit.Part.Table: c.Table(); break;
                case GroundKit.Part.Rod: c.Rod(default,Quaternion.Euler(-90,0,0)); break;
                case GroundKit.Part.Bit: c.Bit(); break;
                case GroundKit.Part.Rack: c.Rack(); break;
            }
            return c;
        }

        internal static FreightCasting DrawTank(float fill) { var c=new Casting(); c.Tank(fill); return c; }

        // A hose along a line in metres. Ribbed hoses carry a coupling at each end, or the
        // strainer, a part of its own, at the last one.
        internal static FreightCasting DrawHose(List<Vector3> path,float radius,bool ribbed)
        {
            var c=new Casting();
            c.Hose(path,radius*1000,ribbed);
            return c;
        }

        sealed partial class Casting
        {
            static Quaternion Along(Vector3 way) => Quaternion.LookRotation(way,Abs(way.normalized.y)>.9f?Vector3.forward:Vector3.up);
            static List<Rim> Rect(float w,float h,float r) => Round(outline,true,new Vector3[]{new(-w/2,-h/2,r),new(w/2,-h/2,r),new(w/2,h/2,r),new(-w/2,h/2,r)});

            // A plate of any outline with rolled edges, from one depth to another.
            void Plate(int mat,Vector3 at,Quaternion q,List<Rim> rim,float from,float to,float edge) =>
                Loft(mat,at,q,rim,true,new(-edge*.6f,from),new(0,from,edge),new(0,to,edge),new(-edge*.6f,to));

            void Tube(int mat,float r,Vector3 a,Vector3 b) => Ring(mat,a,Along(b-a),r,0,(b-a).magnitude,Min(1.5f,r*.3f));

            void Grip(Vector3 at,Quaternion q)
            {
                Body(Rubber,at,36,34,128,15,4,q);
                for(int s=-1;s<=1;s+=2) Body(AmberSeal,at+q*new Vector3(0,0,66*s),37,35,5,16,1.4f,q);
            }

            // Everything drawn since then is moved to its place.
            void Move(int first,Vector3 at,Quaternion q)
            {
                for(int i=first;i<vertices.Count;i++) { vertices[i]=q*vertices[i]+at*.001f; normals[i]=q*normals[i]; }
            }

            // The half of a cam coupling that is fixed: a pipe with a groove for the ears.
            void Spigot(Vector3 at,Vector3 way,float r)
            {
                Turned(Steel,at,Along(way),new(r,-26),new(r+7,-25,1),new(r+7,-17,1),new(r,-16,1),new(r,-11,2),new(r-3.5f,-6,2),new(r,-2,2),new(r,8,1.5f),new(r-6,8),new(r-6,-10));
                Turned(Rubber,at,Along(way),new(r-5,-4),new(0,-4));
            }

            // The half on a hose. Swung out, the two ears let it go. The seat is at the origin.
            void Socket(Vector3 at,Vector3 way,float r)
            {
                var q=Along(way);
                Turned(Steel,at,q,new(r+1,-10),new(r+6,-9,1.5f),new(r+6,20,3),new(r-1,26,2),new(r-1,58));
                for(int i=0;i<2;i++) Turned(Alloy,at,q,new(r+1,31+13*i),new(r+3.5f,31+13*i,1),new(r+3.5f,38+13*i,1),new(r+1,38+13*i));
                for(int s=-1;s<=1;s+=2)
                {
                    Body(Alloy,at+q*new Vector3(s*(r+9),0,16),6,14,46,2.5f,1.4f,q);
                    Body(Steel,at+q*new Vector3(s*(r+5),0,-1),12,18,10,3,1,q);
                    Tube(Steel,3,at+q*new Vector3(s*(r+9),-11,-1),at+q*new Vector3(s*(r+9),11,-1));
                }
            }

            internal void Hose(List<Vector3> path,float r,bool ribbed)
            {
                float run=0;
                for(int i=1;i<path.Count;i++) run+=(path[i]-path[i-1]).magnitude*1000;
                // Steel wire under rubber. A long one is drawn coarser, or it would cost too much.
                float pitch=ribbed?Max(r*.5f,run/260):r*4;
                int rings=Max(4,CeilToInt(run/pitch))*(ribbed?3:1), leg=1;
                float passed=0;
                for(int i=0;i<=rings;i++)
                {
                    float s=run*i/rings, here=(path[leg]-path[leg-1]).magnitude*1000;
                    while(s>passed+here && leg<path.Count-1) { passed+=here; leg++; here=(path[leg]-path[leg-1]).magnitude*1000; }
                    line.Add(Vector3.Lerp(path[leg-1]*1000,path[leg]*1000,(s-passed)/Max(.01f,here)));
                    girth.Add(!ribbed || i%3!=0 ? r : r*.86f);
                }
                Sweep(Rubber,ribbed?14:8);
                if(!ribbed) return;
                Socket(path[0]*1000,path[Min(path.Count-1,2)]-path[0],r);
                Socket(path[^1]*1000,path[Max(0,path.Count-3)]-path[^1],r);
            }

            // ---- The pump ----

            internal void SitePump()
            {
                // Two hoops of tube with cross bars, the base pan and four feet.
                for(int s=-1;s<=1;s+=2)
                {
                    float z=125*s;
                    Bent(Alloy,11,48,new(0,18,z),new(215,18,z),new(215,300,z),new(-215,300,z),new(-215,18,z),new(0,18,z));
                    for(int k=-1;k<=1;k+=2)
                    {
                        Plate(Rubber,new(150*k,0,z),Vertical,Rect(52,36,10),0,24,4);
                        Tube(Alloy,9,new(150*s,k<0?18:300,-125),new(150*s,k<0?18:300,125));
                    }
                }
                Plate(Alloy,new(0,24,0),Vertical,Rect(372,226,16),0,5,1.5f);
                // The bar one lifts it by, over the middle of its weight.
                Bent(Steel,8,40,new(-150,300,0),new(-112,345,0),new(112,345,0),new(150,300,0));
                for(int s=-1;s<=1;s+=2) Tube(Steel,14,new(150*s,300,-16),new(150*s,300,16));
                Grip(new(0,345,0),Quaternion.Euler(0,90,0));

                // The motor cools in its own fins. The fan sits behind a slotted cover.
                var shaft=new Vector3(0,140,0);
                var left=Along(Vector3.left);
                var can=new List<Vector3>{new(60,-24),new(74,-24,1.4f),new(74,-10,1.4f),new(62,-8,1)};
                for(int i=0;i<12;i++) { float z=-4+i*9.6f; can.AddRange(new Vector3[]{new(62,z),new(72,z+.7f,.8f),new(72,z+3.4f,.8f),new(62,z+4.1f)}); }
                can.Add(new(62,114));
                Turned(Alloy,shaft,left,can.ToArray());
                Turned(Pale,shaft,left,new(66,110),new(75,111,1.4f),new(75,152,9),new(54,165,2),new(54,162));
                Turned(Rubber,shaft,left,new(54,161),new(0,161));
                for(int i=0;i<3;i++) Turned(Pale,shaft,left,new(14+i*14,160),new(14+i*14,164.5f,1),new(19+i*14,164.5f,1),new(19+i*14,160));
                for(int i=0;i<3;i++) Body(Pale,shaft+Vector3.left*163,6,112,4,1.6f,1,Quaternion.Euler(i*60,0,0)*Quaternion.Euler(0,90,0));
                for(int i=0;i<4;i++) { var a=(45+90*i)*Deg2Rad; Screw(shaft+new Vector3(-24,0,0)+new Vector3(0,Sin(a),Cos(a))*68,left,7); }
                // It stands on two webs of the base.
                for(int i=0;i<2;i++)
                    Plate(Alloy,new(-22-i*74,0,0),Along(Vector3.right),Round(outline,true,new Vector3[]{new(-62,28,3),new(62,28,3),new(62,38,4),new(46,92,10),new(-46,92,10),new(-62,38,4)}),-6,6,1.6f);

                // The volute widens round to its outlet at the front. Six screws hold its cover.
                var pump=new Vector3(110,140,0);
                var right=Along(Vector3.right);
                // Looking along the shaft the outline's X is the pump's back, so the outlet lies at minus X.
                var scroll=new List<Vector3>{new(-120,94,17),new(-120,38,17),new(-78,38,12)};
                for(int i=0;i<=14;i++)
                {
                    float a=(168+i*20.1f)*Deg2Rad, r=Lerp(72,94,i/14f);
                    scroll.Add(new(Cos(a)*r,Sin(a)*r,30));
                }
                var spiral=scroll.ToArray();
                Loft(Pale,pump,right,Round(outline,true,spiral),true,new(-13,-46),new(0,-40,10),new(0,14,1.5f),new(-2,14));
                Loft(Rubber,pump,right,Round(outline,true,spiral),false,new(-3,13),new(-3,18));
                Loft(Pale,pump,right,Round(outline,true,spiral),true,new(-2,17),new(0,17,1.5f),new(0,30,8),new(-16,44,4),new(-18,44));
                foreach(float turn in new[]{200f,248,296,344,32})
                {
                    float a=turn*Deg2Rad, r=Lerp(72,94,(turn<168?turn+360-168:turn-168)/281)+3;
                    var at=pump+right*new Vector3(Cos(a)*r,Sin(a)*r,0);
                    Ring(Pale,at,right,8,-2,29,1.6f);
                    Screw(at+Vector3.right*29,right,9);
                }
                // Suction in the middle of the cover, the outlet at the end of the scroll.
                Turned(Alloy,pump,right,new(50,40),new(50,49,1.6f),new(34,54,8),new(27,74,2),new(27,104));
                Turned(Alloy,new(110,206,0),Quaternion.identity,new(38,110),new(38,122,1.4f),new(29,126,3),new(27,150));
                for(int i=0;i<4;i++) { float a=(45+90*i)*Deg2Rad; Screw(new Vector3(110+Cos(a)*32,206+Sin(a)*32,122),Quaternion.identity,7); }
                Spigot(GroundKit.Suction.At*1000,Vector3.right,24);
                Spigot(GroundKit.Outlet.At*1000,Vector3.forward,24);
                // Filled here before the first start, emptied below.
                Turned(Alloy,new(104,226,-22),Vertical,new(19,-6),new(19,14,2),new(15,16));
                Turned(AmberSeal,new(104,226,-22),Vertical,new(15,15),new(21,16,1.4f),new(21,27,3),new(0,29));
                Body(AmberSeal,new(104,257,-22),34,8,9,3,2);
                Turned(Steel,new(104,56,40),Along(new(0,-.5f,1)),new(9,-14),new(9,6,1),new(0,6));
                Plate(Alloy,new(104,0,0),right,Round(outline,true,new Vector3[]{new(-58,28,3),new(58,28,3),new(58,36,4),new(34,66,8),new(-34,66,8),new(-58,36,4)}),-16,16,2);

                // The switch box on the motor: draw in, off, push out.
                Plate(Alloy,new(-62,206,0),Vertical,Rect(96,84,8),0,10,2);
                Plate(Pale,new(-62,212,0),Vertical,Rect(112,98,14),0,50,8);
                Loft(Rubber,new(-62,212,0),Vertical,Rect(112,98,14),false,new(.6f,14),new(.6f,16));
                Turned(Alloy,new(-62,239,48),Quaternion.identity,new(22,-2),new(22,3,1),new(17,4));
                Turned(Rubber,new(-62,239,48),Quaternion.identity,new(17,2),new(17,16,2),new(0,17));
                Body(AmberSeal,new(-62,239,68),8,33,12,3,2,Quaternion.Euler(0,0,24));
                for(int s=-1;s<=1;s+=2) for(int k=-1;k<=1;k+=2) Screw(new(-62+46*s,262,38*k),Vertical,6);
                Bent(Rubber,5,20,new(-8,226,-20),new(20,226,-20),new(20,196,-20));
                // The battery of the hand tools, on the side.
                Plate(Alloy,new(-68,140,-66),Quaternion.identity,Rect(76,84,8),-11,8,2);
                int first=vertices.Count;
                Battery();
                Move(first,new(-68,140,-16),Quaternion.LookRotation(Vector3.up,Vector3.forward));
            }

            // Dust caps on both couplings, as long as no hose is on them.
            internal void PumpCaps()
            {
                foreach(var end in new[]{GroundKit.Suction,GroundKit.Outlet})
                {
                    var at=end.At*1000;
                    var q=Along(end.Out);
                    Turned(AmberSeal,at,q,new(25,-13),new(29,-12,1.4f),new(29,10,3),new(0,12));
                    Body(AmberSeal,at+q*Vector3.forward*14,36,8,9,3,2,q);
                }
            }

            // Where a hose sucks. It keeps stones out, and holds the liquid when the pump stops.
            internal void Strainer(Vector3 at,Vector3 way)
            {
                var q=Along(way);
                Turned(Alloy,at,q,new(22,-6),new(30,-4,2),new(40,12,3),new(40,30,2),new(34,31));
                Turned(Rubber,at,q,new(31,28),new(31,112),new(0,112));
                for(int i=0;i<16;i++) Body(Steel,at+q*(Quaternion.Euler(0,0,22.5f*i)*new Vector3(0,36,71)),6,5,90,2,1,q*Quaternion.Euler(0,0,22.5f*i));
                Turned(Steel,at,q,new(32,68),new(39.5f,68,1),new(39.5f,74,1),new(32,74));
                Turned(Alloy,at,q,new(30,108),new(40,109,2),new(40,120,4),new(0,122));
            }

            // Eight metres of suction hose, five turns under three straps. A coupling at one
            // end, a strainer at the other that lies in the pool.
            internal void Coil()
            {
                const float r=225, high=266, pitch=52;
                const int each=66, cuts=3;
                Vector3 On(float turn)
                {
                    float a=turn*2*PI-PI*.42f, wide=r+7*Sin(turn*9.1f)+4*Sin(turn*23);
                    return new(Cos(a)*wide,high+Sin(a)*wide,(turn-2.5f)*pitch+5*Sin(turn*7.3f));
                }
                for(int i=0;i<=5*each*cuts;i++)
                {
                    line.Add(On(i/(float)(each*cuts)));
                    girth.Add(i%cuts==0?20.6f:24);
                }
                Sweep(Rubber,12);
                Socket(On(0)-(On(.02f)-On(0)).normalized*40,On(.02f)-On(0),24);
                Strainer(On(5),On(5)-On(4.98f));
                foreach(float turn in new[]{90f,205,335})
                {
                    var q=Quaternion.Euler(0,0,turn-90);
                    Loft(Web,new Vector3(0,high,0)+q*new Vector3(0,r,0),q*Side,Rect(5*pitch+22,64,30),false,new(0,-19),new(3,-19,1),new(3,19,1),new(0,19));
                    Body(Steel,new Vector3(0,high,0)+q*new Vector3(0,r+36,70),46,9,30,3,1.6f,q);
                }
                // The upper strap carries the grip.
                Plate(Web,new(0,high+r+36,0),Vertical,Rect(150,38,3),0,3,1);
                for(int s=-1;s<=1;s+=2) Plate(Web,new(68*s,high+r+72,0),Side,Rect(34,76,8),-1.5f,1.5f,.8f);
                Grip(GroundKit.CoilGrip.At*1000,Quaternion.Euler(0,90,0));
            }

            // ---- The tank ----

            const float TankX=825, TankZ=1405, FlatX=630, FlatZ=1170, Half=170;

            static float Ease(float t) { t=Clamp01(t); return t*t*(3-2*t); }

            // A point of the skin, one sheet above and one below, from flat to full. U and V
            // run from -1 to 1. A full one draws its sides in.
            static Vector3 Skin(float u,float v,bool top,float fill)
            {
                // The square is pressed into rounded corners.
                float pu=Sign(u)*Max(0,Abs(u)-.7f)/.3f, pv=Sign(v)*Max(0,Abs(v)-.8f)/.2f;
                float su=Sin(pu*PI*.5f), sv=Sin(pv*PI*.5f);
                float x=Clamp(u/.7f,-1,1)*FlatX+(TankX-FlatX)*su*Sqrt(1-sv*sv*.5f);
                float z=Clamp(v/.8f,-1,1)*FlatZ+(TankZ-FlatZ)*sv*Sqrt(1-su*su*.5f);
                float a=Max(0,Abs(x)-FlatX)/(TankX-FlatX), b=Max(0,Abs(z)-FlatZ)/(TankZ-FlatZ);
                float rise=Sqrt(Max(0,1-a*a-b*b));
                float band=0;
                foreach(float row in new[]{300f,900}) band=Max(band,1-Ease((Abs(Abs(z)-row)-23)/60));
                band=Max(band,1-Ease((Abs(Abs(x)-420)-23)/60));
                float pucker=(1-rise)*(5*Sin(.048f*x+.031f*z)+4*Sin(.057f*z-.017f*x));
                float full=Half+(top?1:-1)*rise*(Half-(top?16*band+7*(x*x/(TankX*TankX)+z*z/(TankZ*TankZ)):0)+pucker);
                // Empty it lies in the folds of its bundle, and round the stiff fitting.
                float Crease(float d,float wide) => Exp(-d*d/(wide*wide));
                float fold=9*Crease(x-205+12*Sin(z*.004f),16)+8*Crease(x+215+10*Sin(z*.006f),15)+10*Crease(z-480+20*Sin(x*.005f),18)+8*Crease(z+470+16*Sin(x*.007f),16);
                fold+=7*Pow(Abs(Sin(.0061f*x+.0043f*z+.8f*Sin(.004f*z))),9)+6*Pow(Abs(Sin(.0037f*x-.0052f*z+1.1f*Sin(.005f*x))),11);
                float port=Exp(-(Pow((x+TankX)/120,2)+Pow(z/130,2)))*56;
                float flat=top ? 7+Min(1,rise*2)*(4+fold)+port : 2+port*.22f*(1-rise);
                if(rise<=0) { flat=5+port*.55f; full=Half; }
                return new(x*Lerp(1.045f,1,fill),Lerp(flat,full,fill),z*Lerp(1.025f,1,fill));
            }

            static Vector3 SkinNormal(float u,float v,bool top,float fill)
            {
                const float d=.004f;
                float u0=Max(-1,u-d),u1=Min(1,u+d),v0=Max(-1,v-d),v1=Min(1,v+d);
                var n=Vector3.Cross(Skin(u,v1,top,fill)-Skin(u,v0,top,fill),Skin(u1,v,top,fill)-Skin(u0,v,top,fill)).normalized;
                return top?n:-n;
            }

            void Sheet(int mat,int nu,int nv,System.Func<float,float,(Vector3 at,Vector3 normal)> on,bool turned)
            {
                var index=Faces(mat);
                int start=vertices.Count;
                for(int j=0;j<=nv;j++)
                for(int i=0;i<=nu;i++)
                {
                    var (at,n)=on(-1+2f*i/nu,-1+2f*j/nv);
                    int k=Point(at,n);
                    if(i==0 || j==0) continue;
                    int a=k-nu-2, b=k-nu-1, c=k-1;
                    if(turned) { Face(index,a,b,c); Face(index,b,k,c); }
                    else { Face(index,a,c,b); Face(index,b,c,k); }
                }
            }

            internal void Tank(float fill)
            {
                foreach(bool top in new[]{true,false})
                    Sheet(Cloth,64,96,(u,v) => (Skin(u,v,top,fill),SkinNormal(u,v,top,fill)),!top);
                // The welded edge, 22 mm wide, all the way round.
                var ring=new List<Vector2>();
                for(int i=0;i<64;i++) ring.Add(new(-1+i/32f,-1));
                for(int i=0;i<96;i++) ring.Add(new(1,-1+i/48f));
                for(int i=0;i<64;i++) ring.Add(new(1-i/32f,1));
                for(int i=0;i<96;i++) ring.Add(new(-1,1-i/48f));
                var weld=Faces(Rubber);
                int first=vertices.Count, n=ring.Count;
                for(int i=0;i<n;i++)
                {
                    Vector3 Edge(int k) { var p=ring[(k+n)%n]; return Skin(p.x,p.y,true,fill); }
                    var at=Edge(i);
                    var way=Edge(i+1)-Edge(i-1);
                    way.y=0;
                    var out_=Vector3.Cross(Vector3.up,way).normalized;
                    Point(at-out_*6+Vector3.up*3.5f,Vector3.up);
                    Point(at+out_*20+Vector3.up*2.5f,(Vector3.up+out_).normalized);
                    Point(at+out_*20-Vector3.up*2.5f,(out_-Vector3.up).normalized);
                    Point(at-out_*6-Vector3.up*3.5f,-Vector3.up);
                }
                for(int i=0;i<n;i++) for(int k=0;k<3;k++)
                {
                    int a=first+4*i+k, b=first+4*((i+1)%n)+k;
                    Face(weld,a,b,a+1); Face(weld,a+1,b,b+1);
                }
                // Webbing takes the load of the hooks, four across and two along, above and below.
                void Strap(bool across,float at,bool top)
                {
                    float wide=24/(across?1405f:825f)*.95f;
                    Sheet(Web,across?56:3,across?3:84,(u,v) =>
                    {
                        float pu=across?u:at+u*wide, pv=across?at+v*wide:v;
                        var way=SkinNormal(pu*.999f,pv*.999f,top,fill);
                        return (Skin(pu,pv,top,fill)+way*(Abs(across?v:u)>.9f?.5f:3.4f),way);
                    },!top);
                }
                foreach(bool top in new[]{true,false})
                    for(int s=-1;s<=1;s+=2)
                    {
                        Strap(true,s*300/FlatZ*.8f,top);
                        Strap(true,s*900/FlatZ*.8f,top);
                        Strap(false,s*420/FlatX*.7f,top);
                    }
                // Four eyes for the hooks, on doubled patches.
                for(int s=-1;s<=1;s+=2) for(int k=-1;k<=1;k+=2)
                {
                    float u=s*.7f*420/FlatX, v=k*.8f*900/FlatZ;
                    var up=SkinNormal(u,v,true,fill);
                    var at=Skin(u,v,true,fill)+up*4;
                    var q=Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.forward,up),up);
                    Body(Rubber,at,120,3,150,1.4f,1.2f,q);
                    // Lying flat the loop falls to the side.
                    var lean=q*Quaternion.Euler(0,0,Lerp(74,18,fill)*s);
                    line.Clear(); girth.Clear();
                    for(int i=0;i<=16;i++) { float a=PI*i/16; line.Add(at+up*2+lean*new Vector3(0,Sin(a)*52,Cos(a)*46)); girth.Add(6.5f); }
                    Sweep(Steel,10);
                    for(int e=-1;e<=1;e+=2) Body(Web,at+q*new Vector3(0,5,e*46),46,8,34,3,2,q);
                }
                // The fitting is welded into the side, on a flange with six screws.
                var port=GroundKit.TankPort(fill);
                var mouth=port.At*1000;
                var look=Along(port.Out);
                Turned(Rubber,mouth,look,new(30,-150),new(44,-120,8),new(44,-72,3),new(36,-70));
                Turned(Alloy,mouth,look,new(36,-74),new(46,-73,1),new(46,-64,1.5f),new(30,-60,3),new(26,-54,1),new(26,-20));
                for(int i=0;i<6;i++) Screw(mouth+look*(Quaternion.Euler(0,0,60*i+30)*new Vector3(0,38,-64)),look,7);
                Spigot(mouth,port.Out,24);
                // The valve one shuts before the hose comes off.
                Turned(Steel,mouth-look*Vector3.forward*38,Quaternion.Euler(-90,0,0),new(9,20),new(9,34,1),new(0,34));
                Body(AmberSeal,mouth+look*new Vector3(0,36,-52),14,6,56,3,2,look);
                // Air leaves by the cap on top.
                var crown=SkinNormal(0,0,true,fill);
                var cap=Skin(0,0,true,fill);
                var turn=Quaternion.LookRotation(crown,Vector3.forward);
                Turned(Rubber,cap,turn,new(66,0),new(66,2.5f,1),new(34,4,2),new(34,8));
                Turned(Alloy,cap,turn,new(34,6),new(34,14,2),new(24,16,1),new(24,20));
                Turned(AmberSeal,cap,turn,new(24,17),new(29,18,1.5f),new(29,28,3),new(0,30));
            }

            // The empty tank rolled up, two straps with a grip between them.
            internal void Roll()
            {
                var axis=new Vector3(0,92,0);
                for(int i=0;i<=60;i++)
                {
                    float x=-390+i*13, near=Min(Abs(x-150),Abs(x+150));
                    line.Add(axis+new Vector3(x,0,0));
                    girth.Add(91-9*Exp(-near*near/900)+2.4f*Sin(x*.045f)+1.6f*Sin(x*.11f+1));
                }
                Sweep(Cloth,40);
                // Its ends show the turns of the roll.
                for(int s=-1;s<=1;s+=2)
                {
                    var profile=new List<Vector3>{new(89,0),new(89,4,2)};
                    for(int i=0;i<8;i++) { float r=84-i*10; profile.Add(new(r,5+2*(i%3),2)); profile.Add(new(r-2,-9,1)); profile.Add(new(r-5,-9,1)); profile.Add(new(r-6,4+3*(i%2),1.5f)); }
                    profile.Add(new(0,2));
                    Turned(Cloth,axis+Vector3.right*(390*s),Along(Vector3.right*s),profile.ToArray());
                }
                // The free edge of the sheet with its weld.
                foreach(var (x,wide) in new[]{(-281f,214f),(0f,250f),(281f,214f)})
                    Body(Rubber,axis+Quaternion.Euler(38,0,0)*new Vector3(x,93,0),wide,7,24,2.4f,1.6f,Quaternion.Euler(38,0,0));
                for(int s=-1;s<=1;s+=2)
                {
                    Turned(Web,axis+Vector3.right*(150*s),Along(Vector3.right),new(82,-22),new(88,-22,1),new(88,22,1),new(82,22));
                    var q=Quaternion.Euler(52,0,0);
                    Body(Steel,axis+new Vector3(150*s,0,0)+q*new Vector3(0,90,0),52,8,34,3,1.6f,q);
                    Body(Rubber,axis+new Vector3(150*s,0,0)+q*new Vector3(0,94,0),34,5,12,2,1,q);
                }
                Bent(Web,7,34,new(-150,176,0),new(-112,232,0),new(112,232,0),new(150,176,0));
                Grip(GroundKit.RollGrip.At*1000,Quaternion.Euler(0,90,0));
                // The fitting stays outside the roll, or it would wear a hole.
                Turned(Alloy,axis+Vector3.left*390,Along(Vector3.left),new(40,-6),new(46,4,1),new(46,12,1.5f),new(28,16,2),new(26,50));
                Spigot(axis+Vector3.left*466,Vector3.left,24);
                Turned(AmberSeal,axis+Vector3.left*466,Along(Vector3.left),new(25,-13),new(29,-12,1.4f),new(29,10,3),new(0,12));
            }

            // ---- The drill ----

            const float GuideX=125, GuideR=16, GuideLength=1315;

            // Its origin is the height of the hinges.
            internal void Crown()
            {
                Vector3[] shape={new(-34,-118,10),new(34,-118,10),new(162,-32,22),new(162,34,18),new(120,92,14),new(-120,92,14),new(-162,34,18),new(-162,-32,22)};
                Plate(Pale,default,Vertical,Round(outline,true,shape),6,36,6);
                Loft(Pale,default,Vertical,Round(outline,true,shape),true,new(-11,-10),new(-8,-10,3),new(-8,8));
                for(int i=0;i<3;i++)
                {
                    var q=Quaternion.Euler(0,120*i,0);
                    for(int s=-1;s<=1;s+=2)
                        Plate(Pale,q*new Vector3(27*s,0,0),q*Side,Round(outline,true,new Vector3[]{new(92,-14,8),new(140,-26,16),new(170,-14,20),new(170,14,20),new(140,34,8),new(92,34,4)}),-6,6,2);
                    Ring(Steel,q*new Vector3(0,0,150),q*Along(Vector3.right),8,-37,37,1.5f);
                    for(int s=-1;s<=1;s+=2) Ring(Steel,q*new Vector3(0,0,150),q*Along(Vector3.right*s),13,33,41,2);
                }
                // The guide rods slide through two bushes, each with a wiper against dust.
                for(int s=-1;s<=1;s+=2)
                {
                    var at=new Vector3(GuideX*s,0,0);
                    Turned(Pale,at,Vertical,new(28,-34),new(28,30,2),new(32,34),new(32,54,3),new(GuideR,54));
                    Turned(Pale,at,Vertical,new(GuideR,-34),new(28,-34,2),new(28,-30));
                    Turned(Rubber,at,Vertical,new(24,53),new(24,59,2),new(GuideR,62));
                }
                // Between them the feed: a small motor whose pinion climbs the rack of the right rod.
                Plate(Alloy,new(62,0,0),Vertical,Round(outline,true,new Vector3[]{new(-50,-40,16),new(30,-40,10),new(30,40,10),new(-50,40,16)}),34,84,6);
                for(int s=-1;s<=1;s+=2) for(int k=-1;k<=1;k+=2) Screw(new(56+28*k-10,84,28*s),Vertical,8);
                var can=new List<Vector3>{new(30,80)};
                for(int i=0;i<6;i++) { float y=88+i*8.5f; can.AddRange(new Vector3[]{new(27,y),new(33,y+.6f,.8f),new(33,y+3.4f,.8f),new(27,y+4)}); }
                can.Add(new(27,140)); can.Add(new(33,141,2)); can.Add(new(33,156,6)); can.Add(new(0,158));
                Turned(Alloy,new(34,0,0),Vertical,can.ToArray());
                // The switch box behind: power comes in on the left, the red knob stops everything.
                Plate(Alloy,new(-60,0,-52),Vertical,Rect(104,92,12),34,92,6);
                Plate(Rubber,new(-60,0,-52),Vertical,Rect(106,94,12),60,62,.4f);
                Spigot(new(-60,62,-118),Vector3.back,20);
                Turned(Alloy,new(-60,62,-98),Along(Vector3.back),new(32,-2),new(32,7,2),new(20,8));
                Turned(Steel,new(-76,92,-52),Vertical,new(20,-2),new(20,3,1),new(12,4),new(12,12));
                Turned(AmberSeal,new(-76,92,-52),Vertical,new(12,10),new(23,12,3),new(23,20,4),new(0,25));
                Turned(Alloy,new(-32,92,-52),Vertical,new(13,-2),new(13,3,1),new(6,4),new(6,14));
                Body(Rubber,new(-32,112,-52),9,18,9,4,2);
                var lip=(GroundKit.OilLip-Vector3.up*GroundKit.Hinge)*1000;
                Turned(Steel,lip,Vertical,new(19,-48),new(19,-21),new(29,-8),new(29,-2));
                Turned(AmberSeal,lip,Vertical,new(29,-8),new(32,-7),new(32,0,2),new(24,0),new(24,-6));
                Turned(Rubber,lip,Vertical,new(24,-6),new(0,-6));
                // The lead to the head.
                Turned(Rubber,new(60,-2,-98),Vertical,new(7,-14),new(11,-12,2),new(12,10));
            }

            // Hinged at the origin, hanging down, Z is outside. The lower half slides in it.
            internal void Leg(bool grip,bool chute)
            {
                Turned(Alloy,default,Vertical,new(18,-860),new(24,-860,1),new(24,-64,1),new(18,-60));
                Turned(Pale,default,Vertical,new(24,-110),new(28,-108,2),new(28,-44,4),new(18,-30));
                Plate(Pale,default,Along(Vector3.right),Round(outline,true,new Vector3[]{new(-20,-50,3),new(20,-50,3),new(21,8,18),new(-21,8,18)}),-19,19,3);
                // A split clamp holds the lower half at any length. The lever draws it tight.
                Turned(Pale,default,Vertical,new(18,-886),new(31,-884,2),new(31,-830,3),new(24,-826));
                Plate(Pale,new(0,-857,-36),Side,Rect(26,48,4),-13,13,2);
                Body(Rubber,new(0,-857,-42),2,50,18,.8f,.4f);
                Tube(Steel,5,new(-20,-857,-40),new(24,-857,-40));
                Body(AmberSeal,new(24,-822,-40),7,86,16,3,2);
                if(grip)
                {
                    var at=new Vector3(0,-600,75);
                    Bent(Steel,8,30,new(0,-505,8),new(0,-505,75),new(0,-695,75),new(0,-695,8));
                    Grip(at,Vertical);
                    foreach(float y in new[]{-505f,-695}) Turned(Pale,default,Vertical,new(24,y-18),new(30,y-17,2),new(30,y+17,2),new(24,y+18));
                }
                if(!chute) return;
                Turned(Pale,default,Vertical,new(24,-772),new(31,-770,2),new(31,-712,2),new(24,-710));
                for(int s=-1;s<=1;s+=2)
                {
                    Plate(Pale,new(84*s,0,0),Side,Round(outline,true,new Vector3[]{new(60,-758,5),new(204,-754,15),new(216,-740,14),new(204,-726,13),new(60,-722,5)}),-4,4,1.4f);
                    Plate(Pale,new(0,0,0),Vertical,Round(outline,true,new Vector3[]{new(-88,-70,4),new(88,-70,4),new(88,-58,4),new(26,-14,6),new(-26,-14,6),new(-88,-58,4)}),s<0?-764:-724,s<0?-758:-718,1.4f);
                }
            }

            // The lower half, its origin where it stands on the ground.
            internal void Foot()
            {
                Turned(Steel,default,Vertical,new(14,40),new(18,44,1),new(18,858,2),new(12,860));
                for(int i=0;i<9;i++) Turned(Rubber,default,Vertical,new(17,150+i*70),new(18.4f,150+i*70),new(18.4f,153+i*70),new(17,153+i*70));
                // The pad turns on a ball. In use it lies level, which is why it leans here.
                Turned(Steel,default,Vertical,new(8,8),new(20,22,9),new(20,40,6),new(14,48));
                var level=Quaternion.Euler(GroundKit.Lean,0,0)*Vertical;
                Turned(Pale,default,level,new(24,6),new(58,6,2),new(58,14,4),new(30,22,6),new(26,34,2),new(20,34));
                Turned(Rubber,default,level,new(0,0),new(54,0,2),new(56,7));
                for(int i=0;i<3;i++) { var q=level*Quaternion.Euler(0,0,120*i+60); Turned(Steel,q*new Vector3(0,40,0),level,new(0,-26),new(7,-4,1),new(7,2)); Screw(q*new Vector3(0,40,14),level,12); }
            }

            // Air and ore whirl round in it. The air leaves on top, the ore drops out below.
            // Its origin is the pin it hangs from, so it hangs plumb on any slope.
            internal void Drum()
            {
                Turned(Pale,default,Vertical,new(40,-205),new(46,-204,1),new(46,-190,1.4f),new(42,-186,2),new(68,-126,6),new(68,18,1),new(60,18));
                Turned(Rubber,default,Vertical,new(40,-205),new(39,-196),new(0,-190));
                Turned(Steel,default,Vertical,new(66,8),new(76,9,1.4f),new(76,28,1.4f),new(66,29));
                Turned(Alloy,default,Vertical,new(60,28),new(68,28,1),new(68,36,4),new(34,46,6),new(34,64,2),new(0,64));
                Turned(Rubber,default,Vertical,new(34,48),new(42,50,2),new(42,54),new(35,57));
                Turned(Pale,default,Vertical,new(30,60),new(46,66,2),new(46,74,6),new(0,84));
                foreach(float y in new[]{-60f,-112}) Turned(Pale,default,Vertical,new(67,y-5),new(71,y-4,1.5f),new(71,y+4,1.5f),new(67,y+5));
                for(int s=-1;s<=1;s+=2)
                {
                    Ring(Steel,new(66*s,0,0),Along(Vector3.right*s),9,-2,24,2);
                    Ring(Pale,new(66*s,0,0),Along(Vector3.right*s),17,-6,10,2);
                    // Two toggles let the lid go, for a stone that has stuck.
                    Body(Steel,new(0,18,77*s),22,40,6,2.4f,1.2f);
                    Body(AmberSeal,new(0,4,82*s),18,34,5,2.4f,1.4f);
                }
                // The inlet runs in along the wall.
                var inlet=GroundKit.DrumInlet(1);
                var at=(inlet.At-GroundKit.DrumPin(1))*1000;
                Turned(Pale,at,Along(inlet.Out),new(34,-92),new(34,-30,2),new(28,-22));
                Spigot(at,inlet.Out,28);
            }

            // Bent sheet, open above, with a hard lip. It swings up beside the drum.
            internal void Chute()
            {
                var way=new Vector3(0,-205,225);
                var q=Quaternion.LookRotation(way,Vector3.up);
                float length=way.magnitude;
                // Half a funnel, sides that hold what jumps, open to the front.
                Vector3[] trough={new(-66,62,1),new(-58,62,1),new(-46,6,16),new(46,6,16),new(58,62,1),new(66,62,1),new(52,-2,22),new(-52,-2,22)};
                System.Array.Reverse(trough);
                Loft(Pale,default,q,Round(outline,true,trough),true,new(-.4f,-60),new(0,-59,.8f),new(0,length-14,.8f),new(-.4f,length-13));
                Vector3[] lip={new(-68,64,1),new(-57,64,1),new(-45,7.5f,16),new(45,7.5f,16),new(57,64,1),new(68,64,1),new(54,-5,22),new(-54,-5,22)};
                System.Array.Reverse(lip);
                Loft(Steel,default,q,Round(outline,true,lip),true,new(-.6f,length-34),new(0,length-33,1),new(0,length-1,1.4f),new(-.6f,length));
                Plate(Pale,q*new Vector3(0,30,-58),q,Round(outline,true,new Vector3[]{new(-46,-28,16),new(46,-28,16),new(60,32,2),new(-60,32,2)}),-2,2,.8f);
                Loft(Rubber,q*new Vector3(0,0,0),q,Rect(76,3,1),true,new(0,-40),new(0,length-36));
                for(int s=-1;s<=1;s+=2)
                {
                    Plate(Pale,new(56*s,0,0),Side,Round(outline,true,new Vector3[]{new(-14,-34,6),new(22,-34,6),new(14,14,12),new(-14,14,12)}),-3,3,1);
                    Turned(AmberSeal,default,Along(Vector3.right*s),new(6,46),new(6,60),new(13,61,1.5f),new(13,70,3),new(0,71));
                }
            }

            // The origin lies in the middle of the gear case. The guide rods belong to it: as the
            // hole goes down they sink through the crown, so one sees from afar how far it is.
            internal void DrillHead()
            {
                Vector3[] shape={new(-40,-82,36),new(40,-82,36),new(96,-26,14),new(125,-34,30),new(162,0,34),new(125,34,30),new(96,26,14),new(40,82,36),new(-40,82,36),new(-96,26,14),new(-125,34,30),new(-162,0,34),new(-125,-34,30),new(-96,-26,14)};
                Plate(Pale,default,Vertical,Round(outline,true,shape),-44,-3,8);
                Loft(Rubber,default,Vertical,Round(outline,true,shape),false,new(-2,-4),new(-2,4));
                Plate(Pale,default,Vertical,Round(outline,true,shape),2,42,8);
                foreach(var (x,z) in new[]{(58f,58f),(-58,58),(58,-58),(-58,-58)})
                {
                    Ring(Pale,new(x,0,z),Vertical,11,-30,34,2);
                    Screw(new(x,34,z),Vertical,11);
                }
                for(int s=-1;s<=1;s+=2)
                {
                    var at=new Vector3(GuideX*s,0,0);
                    Turned(Steel,at,Vertical,new(0,-52),new(20,-52,2),new(20,-40),new(GuideR,-38),new(GuideR,GuideLength-14,1),new(12,GuideLength-12,1),new(12,GuideLength-6));
                    Turned(AmberSeal,at,Vertical,new(12,GuideLength-14),new(20,GuideLength-13,2),new(20,GuideLength,4),new(0,GuideLength+2));
                    Turned(Pale,at,Vertical,new(28,40),new(24,58,3),new(GuideR,60));
                }
                Teeth(new(GuideX,70,0),1210,11,14);

                // The motor in its fins, a terminal box behind.
                var can=new List<Vector3>{new(78,40),new(78,52,2),new(66,54,1)};
                for(int i=0;i<10;i++) { float y=57+i*9.6f; can.AddRange(new Vector3[]{new(66,y),new(76,y+.7f,.8f),new(76,y+3.6f,.8f),new(66,y+4.3f)}); }
                can.Add(new(66,152)); can.Add(new(78,153,1.6f)); can.Add(new(78,172,8)); can.Add(new(48,182,3)); can.Add(new(40,182));
                Turned(Alloy,default,Vertical,can.ToArray());
                for(int i=0;i<4;i++) { var a=(45+90*i)*Deg2Rad; Tube(Steel,4,new(Cos(a)*73,50,Sin(a)*73),new(Cos(a)*73,156,Sin(a)*73)); }
                Plate(Alloy,new(0,104,-94),Quaternion.identity,Rect(66,78,8),-22,24,5);
                for(int s=-1;s<=1;s+=2) for(int k=-1;k<=1;k+=2) Screw(new(24*s,104+30*k,-116),Back,6);
                var lead=GroundKit.LeadHead(0,0);
                Turned(Rubber,new(0,100,-125),Along(lead.Out),new(12,-22),new(11,-4,2),new(7,10));

                // The swivel stands still while the rods turn, and leads the ore off to the side.
                Turned(Steel,default,Vertical,new(40,180),new(44,181,1),new(44,190,1),new(36,192),new(36,218,1.5f),new(40,220,1),new(40,230,4),new(0,232));
                for(int i=0;i<6;i++) { var a=60*i*Deg2Rad; Screw(new(Cos(a)*30,230,Sin(a)*30),Vertical,7); }
                var out_=GroundKit.HeadOutlet(0,0);
                var from=out_.At*1000-new Vector3(0,GroundKit.HeadLow*1000,0);
                Turned(Steel,from,Along(out_.Out),new(28,-66),new(28,-14));
                Spigot(from,out_.Out,28);
            }

            // A rack: teeth milled into a strip that is let into the rod.
            void Teeth(Vector3 foot,float length,float pitch,float wide)
            {
                var index=Faces(Alloy);
                int n=(int)(length/pitch);
                // It looks to the left, where the pinion is.
                float back=foot.x-GuideR+3, root=foot.x-GuideR-1, tip=foot.x-GuideR-6;
                void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
                {
                    var normal=Vector3.Cross(b-a,c-a).normalized;
                    int k=Point(a,normal); Point(b,normal); Point(c,normal); Point(d,normal);
                    Face(index,k,k+1,k+2); Face(index,k,k+2,k+3);
                }
                float w=wide*.5f;
                for(int i=0;i<n;i++)
                {
                    float y=foot.y+i*pitch;
                    var cut=new Vector2[]{new(root,y),new(root,y+pitch*.22f),new(tip,y+pitch*.42f),new(tip,y+pitch*.72f),new(root,y+pitch*.92f),new(root,y+pitch)};
                    for(int k=0;k<5;k++)
                    {
                        Vector3 a=cut[k], b=cut[k+1];
                        var z=Vector3.forward*w;
                        Quad(a-z,a+z,b+z,b-z);
                        var a0=new Vector3(back,a.y,0); var b0=new Vector3(back,b.y,0);
                        Quad(a0+z,b0+z,b+z,a+z);
                        Quad(a0-z,a-z,b-z,b0-z);
                    }
                }
            }

            // What turns under the gear case: the collar and the chuck the rods screw into.
            internal void Spindle()
            {
                Turned(Steel,default,Vertical,new(26,-115),new(35,-114,1.6f),new(35,-70,2),new(44,-64,2),new(44,-52,2),new(36,-50),new(36,-40));
                Turned(Rubber,default,Vertical,new(0,-108),new(27,-108),new(27,-115));
                for(int i=0;i<4;i++) { var q=Quaternion.Euler(0,90*i,0); Body(Alloy,q*new Vector3(0,-92,34),22,30,8,3,2,q); Screw(q*new Vector3(0,-92,38),q,10); }
            }

            // Its top face at the origin, one metre down to the shoulder, then the thread that
            // goes into the next one. A second tube inside brings the ore up.
            internal void Rod(Vector3 at,Quaternion q)
            {
                Turned(Steel,at,q,new(20,-1046),new(22,-1044),new(24,-1002),new(28,-1000),new(31,-997),new(31,-930),new(28,-924),
                    new(28,-100),new(31,-94),new(31,-1.5f),new(25,0),new(23,-10));
                for(int i=0;i<5;i++) Turned(Alloy,at,q,new(21,-1039+i*7.5f),new(24.5f,-1036.5f+i*7.5f),new(21,-1034+i*7.5f));
                Turned(Rubber,at,q,new(24,-9),new(0,-9));
                Turned(Alloy,at,q,new(17,-9),new(17,-3),new(13,-3),new(13,-9));
                // Flats for the jaws of the table.
                foreach(float y in new[]{-48f,-962}) Turned(Alloy,at,q,new(30,y-17),new(31.8f,y-16),new(31.8f,y+16),new(30,y+17));
            }

            // It hangs under the first rod, its origin at the shoulder of that rod.
            internal void Bit()
            {
                Turned(Alloy,default,Vertical,new(14,-74),new(34,-70,5),new(38,-52,3),new(36,-10,3),new(31,0,2),new(24,0));
                Turned(Rubber,default,Vertical,new(0,-70),new(14,-70),new(15,-74));
                for(int i=0;i<9;i++)
                {
                    var q=Quaternion.Euler(0,40*i,0);
                    float r=i%3==0?21:31;
                    Turned(Steel,q*new Vector3(0,i%3==0?-70:-66,r),q*Along(new(0,-1,i%3==0?.1f:.8f)),new(5.4f,-6),new(5.4f,2,1),new(3,7,3),new(0,8));
                }
            }

            // It lies over the hole and holds the string while the next rod goes on.
            internal void Table()
            {
                Turned(Pale,default,Vertical,new(44,2),new(134,2,2),new(134,12,4),new(66,22,8),new(60,58,2),new(44,58));
                Turned(Rubber,default,Vertical,new(60,0),new(128,0,1),new(130,4));
                Turned(Rubber,default,Vertical,new(33,64),new(40,66,2),new(44,50));
                for(int i=0;i<6;i++)
                {
                    var q=Quaternion.Euler(0,60*i+30,0);
                    Plate(Pale,default,q*Side,Round(outline,true,new Vector3[]{new(56,10,1),new(122,10,2),new(118,16,4),new(70,52,10),new(56,54,1)}),-4,4,1.4f);
                    if(i%2==0) { var at=q*new Vector3(0,12,104)+q*new Vector3(26,0,0); Turned(Steel,at,Vertical,new(0,-50),new(6,-20),new(6,14),new(11,15,1),new(11,24,3),new(0,25)); }
                }
                for(int s=-1;s<=1;s+=2)
                {
                    var out_=Along(Vector3.right*s);
                    // A jaw on each side, pressed in by its own cylinder.
                    Plate(Pale,new(0,80,0),out_,Rect(76,48,8),40,92,5);
                    Turned(Alloy,new(0,80,0),out_,new(22,88),new(26,90,2),new(26,132,5),new(18,136,2),new(0,136));
                    Turned(AmberSeal,new(0,80,0),out_,new(24,118),new(26.6f,118,.6f),new(26.6f,124,.6f),new(24,124));
                    Plate(Steel,new(0,80,0),out_,Rect(44,30,3),32,44,2);
                    for(int k=-1;k<=1;k+=2) Screw(new(66*s,104,26*k),Vertical,9);
                }
                for(int k=-1;k<=1;k+=2) Tube(Steel,7,new(-66,80,48*k),new(66,80,48*k));
                for(int k=-1;k<=1;k+=2) for(int s=-1;s<=1;s+=2) Plate(Pale,new(66*s,80,46*k),Side,Rect(22,34,5),-20,20,3);
            }

            // Ten rods in notched rubber between two frames, with a grip above.
            internal void Rack()
            {
                foreach(float x in new[]{-330f,330})
                {
                    Plate(Alloy,new(x,0,0),Side,Round(outline,true,new Vector3[]{new(-196,0,8),new(196,0,8),new(196,30,8),new(182,170,14),new(-182,170,14),new(-196,30,8)}),-7,7,2);
                    Plate(Rubber,new(x,0,0),Side,Round(outline,true,new Vector3[]{new(-186,8,4),new(186,8,4),new(174,162,12),new(-174,162,12)}),-16,16,3);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Plate(Rubber,new(x,0,170*s),Vertical,Rect(46,44,8),-6,6,3);
                        Body(Steel,new(x,176,150*s),24,12,34,3,2);
                    }
                    Bent(Steel,7,20,new(x,168,0),new(x,235,0),new(x*.4f,235,0),new(0,235,0));
                }
                for(int s=-1;s<=1;s+=2) Tube(Alloy,9,new(-330,14,182*s),new(330,14,182*s));
                Grip(GroundKit.RackGrip.At*1000,Quaternion.Euler(0,90,0));
                for(int row=0;row<2;row++) for(int i=0;i<5;i++) Rod(new(500,54+68*row,(i-2)*69),Along(Vector3.right));
            }
        }
    }
}
