using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The one multi-tool. Its body is the same in every mode, and six blades at the nose open,
    // close and stand round a lens. After drill drivers for the body, and after the orange
    // peel grabs that lift scrap and stones for the nose. Millimetres in the frame of the
    // grip, Z to the work and Y up. ClawRig.cs moves what is drawn here.
    public sealed partial class HeldTools
    {
        internal enum ClawMode { Dig, Scan, Look=3 }

        sealed partial class Casting
        {
            // Finishes that only this tool has, behind the common ones.
            internal const int Earth=13, Pane=14, Teal=15;
            internal static readonly Vector3 Bore=new(0,122,0);
            static readonly Vector3 Swivel=new(0,136,-52);
            static readonly Quaternion Faced=Quaternion.Euler(12,20,0);
            // The pins of the blades, the rods that pull them and the collar the rods hang on.
            const float Hinge=35, HingeZ=140, Pull=36, Ride=46;
            // Where a rod takes hold of its blade, seen from the pin.
            static readonly Vector2 Lug=new(2,21);

            // How far the blades stand open and what stands in the throat comes out.
            internal static (float open,float reach) At(ClawMode mode) => mode switch { ClawMode.Dig=>(50,0), ClawMode.Scan=>(88,22), _=>(30,56) };

            // Digging, a basic nose keeps its blades together and an upgraded one spreads them.
            internal static float Spread(ClawMode mode,ClawFit fit) =>
                mode!=ClawMode.Dig?1:fit switch { ClawFit.Basic=>.76f, ClawFit.Upgraded=>1.46f, _=>1 };

            static Quaternion Sixth(int blade) => Quaternion.Euler(0,0,60*blade);
            static Pose Placed(Vector3 mm,Quaternion turn) => new(mm*.001f,turn);

            internal static Pose BladeAt(int blade,float open) =>
                Placed(Bore+Sixth(blade)*new Vector3(0,Hinge,HingeZ),Sixth(blade)*Quaternion.Euler(-open,0,0));

            // The collar goes where rods of one length let it.
            static (Vector2 lug,float collar) Linked(float open)
            {
                float c=Cos(open*Deg2Rad), s=Sin(open*Deg2Rad);
                var lug=new Vector2(Hinge+Lug.x*c+Lug.y*s,HingeZ+Lug.y*c-Lug.x*s);
                return (lug,lug.y-Sqrt(Pull*Pull-(lug.x-Ride)*(lug.x-Ride)));
            }

            internal static Pose CollarAt(float open) => Placed(Bore+Vector3.forward*Linked(open).collar,Quaternion.identity);

            internal static Pose RodAt(int blade,float open)
            {
                var (lug,collar)=Linked(open);
                return Placed(Bore+Sixth(blade)*new Vector3(0,Ride,collar),Sixth(blade)*Quaternion.Euler(-Atan2(lug.x-Ride,lug.y-collar)*Rad2Deg,0,0));
            }

            // The glass rests deep in the throat.
            internal static Pose EyeAt(float reach) => Placed(Bore+Vector3.forward*(106+reach),Quaternion.identity);
            internal static Pose Throat => Placed(Bore,Quaternion.identity);

            // Where the letters lie on the glass.
            internal static Pose Letters => Placed(Swivel+Faced*(new Vector3(0,136,-70.7f)-Swivel),Faced);

            internal void Put(Pose at,Action draw)
            {
                int from=vertices.Count;
                draw();
                for(int i=from;i<vertices.Count;i++) { vertices[i]=at.position+at.rotation*vertices[i]; normals[i]=at.rotation*normals[i]; }
            }

            // All of it as one mesh that nothing moves in, for a picture and for the ground.
            internal void ClawFigure(ClawMode mode,ClawFit fit=ClawFit.Original)
            {
                var (open,reach)=At(mode);
                ClawBody();
                Jaws(open*Spread(mode,fit),fit==ClawFit.Upgraded);
                Put(Throat,()=>Lamps(mode==ClawMode.Dig?Shine:Lens));
                if(mode==ClawMode.Dig) Put(Throat,Grate);
                else Put(EyeAt(reach),()=>{ Eye(); Halo(mode==ClawMode.Scan?Teal:AmberSeal); });
            }

            void Jaws(float open,bool upgraded)
            {
                Put(CollarAt(open),()=>Collar(upgraded));
                for(int i=0;i<6;i++) { Put(BladeAt(i,open),()=>Blade(upgraded)); Put(RodAt(i,open),Link); }
            }

            // What the printer makes for the upgrade: the new jaws, standing on their collar.
            internal void ClawUpgrade() =>
                Put(new Pose(default,Quaternion.Euler(-90,0,0)),()=>Jaws(At(ClawMode.Dig).open*Spread(ClawMode.Dig,ClawFit.Upgraded),true));

            internal void ClawBody()
            {
                Body(Rubber,new(0,0,0),34,43,112,14,4,Vertical);
                // Below the little finger, which would sink into a higher collar.
                Body(Alloy,new(0,-58.5f,0),37,47,4,13,1.6f,Vertical);
                Body(Alloy,new(0,55,0),40,50,12,15,3,Vertical);
                Body(AmberSeal,new(0,60,0),39,49,3,14,1,Vertical);
                Battery();
                Trigger(true);
                Neck(5,82);

                Shells(new Vector3[]{new(-34,100,13),new(-17,82,16),new(42,82,14),new(66,95,12),new(66,149,12),new(48,161,16),new(-20,161,18),new(-34,150,13)},38,9);
                for(int s=-1;s<=1;s+=2)
                {
                    var side=Quaternion.Euler(0,s*90,0);
                    foreach(var (z,y) in new[]{(-20f,99f),(56f,101f),(56f,145f),(-20f,146f)}) Sunk(new(s*37.8f,y,z),side);
                }
                // A window on the way of the earth. The earth itself is a part that moves.
                Loft(Alloy,Window,Side,Round(outline,true,Plan(25,13,12)),true,new(3,34),new(4,40.5f,1.4f),new(1.4f,41,.8f),new(0,38.4f));
                Loft(Rubber,Window,Side,Round(outline,true,Plan(25,13,12)),true,new(0,34),new(0,38.2f));
                Loft(Pane,Window,Side,Round(outline,true,Plan(25,13,12)),true,new(.4f,39.2f),new(.4f,40,.4f));
                // The motor breathes on the other side, above the way of the hose.
                for(int i=0;i<5;i++) Body(Rubber,new(38,142,8+i*8),1.6f,16,3.6f,.7f,.5f,Quaternion.Euler(14,0,0));

                // Where the hose is plugged in: a cam coupling, turned back and down.
                var plug=Quaternion.LookRotation(Plug);
                Turned(Alloy,PlugRoot,plug,new(22,-6),new(22,12,1.6f),new(18,14),new(18,24));
                Turned(Steel,PlugRoot,plug,new(17,20),new(20.6f,20,1),new(20.6f,34,1.4f),new(14,35),new(14,28),new(0,28));
                Turned(AmberSeal,PlugRoot,plug,new(20,25),new(21.6f,25,.6f),new(21.6f,28,.6f),new(20,28));

                // The readout looks at the face of its owner, on an arm of its own.
                Body(Alloy,new(0,132,-40),30,40,22,9,3);
                Put(Placed(Swivel-Faced*(Swivel+Vector3.forward*14),Faced),Readout);

                // The throat, and on its rim the ears that hold the pins of the blades.
                Turned(Alloy,Bore,Ahead,new(30,60),new(46,61,1.6f),new(46,72,1.6f),new(41,74),new(41,80));
                for(int i=0;i<6;i++) Screw(Bore+Quaternion.Euler(0,0,60*i+30)*new Vector3(0,40,73),Ahead,5);
                Turned(Steel,Bore,Ahead,new(36,72),new(36,130,1),new(33,134,1),new(28,134),new(27,96),new(0,96));
                Turned(Rubber,Bore,Ahead,new(27.2f,97),new(0,97));
                Turned(Alloy,Bore,Ahead,new(35,129),new(38,130,.8f),new(38,134.5f,.8f),new(34,134.5f));
                for(int i=0;i<6;i++)
                    Put(new Pose(Bore*.001f,Sixth(i)),()=>{ for(int s=-1;s<=1;s+=2) Body(Alloy,new Vector3(s*14.6f,Hinge-.5f,HingeZ-4.5f),4,9,13,2,1); });
            }

            static readonly Vector3 Window=new(0,122,19);
            static Vector3[] Plan(float w,float h,float r) => new Vector3[]{new(-w,-h,r),new(w,-h,r),new(w,h,r),new(-w,h,r)};

            // What lies behind the window. ClawRig cuts it off at the level of the load.
            internal const float Bed=.110f, Heap=.024f;
            internal void Soil() => Loft(Earth,Window,Side,Round(outline,true,Plan(24.6f,12,11)),true,new(0,38),new(0,38.9f));

            // One blade as it lies closed above the axis, from its pin.
            internal void Blade(bool upgraded)
            {
                int finish=upgraded?AmberSeal:Alloy;
                const float half=PI/6-.028f, tip=.957f;
                // It ends where the driver still passes between all six.
                static Vector3 Lie(float s,float a,float up)
                {
                    float r=35*Cos(1.44f*s)+up;
                    return new Vector3(Sin(a)*r,Cos(a)*r-Hinge,54*s);
                }
                var axis=new Vector3(0,-Hinge,0);
                Skin(finish,(u,v)=>Lie(u*.7f,(2*v-1)*half,0),axis,10,8,2.6f);
                // The working end is bare steel.
                Skin(Steel,(u,v)=>Lie(Lerp(.69f,tip,u),(2*v-1)*half,.5f),axis,7,6,3.4f);
                Skin(finish,(u,v)=>Lie(u*.62f,(2*v-1)*.075f,3.8f-2.8f*u*u),axis,8,2,3.5f);
                Ring(Steel,default,Quaternion.Euler(0,90,0),3.6f,-12,12,.8f);
                Body(finish,new Vector3(0,Lug.x-1.4f,Lug.y),9,6,9,2,1);
                Ring(Steel,new Vector3(0,Lug.x,Lug.y),Quaternion.Euler(0,90,0),2.4f,-8,8,.6f);
            }

            // Two rods from the collar to a blade.
            internal void Link()
            {
                for(int s=-1;s<=1;s+=2) Bent(Steel,1.9f,1,new Vector3(s*6,0,0),new Vector3(s*6,0,Pull));
            }

            // It slides on the throat and draws all six blades at once.
            internal void Collar(bool upgraded)
            {
                Turned(Alloy,default,Ahead,new(36.4f,-9),new(43,-9,1.2f),new(43,2.4f,1.2f),new(36.4f,2.4f));
                Turned(upgraded?Teal:AmberSeal,default,Ahead,new(42,-7),new(43.9f,-7,.6f),new(43.9f,-4,.6f),new(42,-4));
                for(int i=0;i<6;i++) Put(new Pose(default,Sixth(i)),()=>Body(Alloy,new Vector3(0,Ride,0),17,7,8,2,1));
            }

            internal void Lamps(int glass)
            {
                for(int i=0;i<6;i++) Dome(glass,Quaternion.Euler(0,0,60*i+30)*new Vector3(0,31,0),Ahead,3,134,1.6f,6);
            }

            // Two bars across the open throat keep stones out.
            internal void Grate()
            {
                for(int i=0;i<2;i++) Body(Steel,Vector3.forward*128,6,56,6,2.4f,1,Quaternion.Euler(0,0,45+90*i));
            }

            // The glass that slides in the throat, and the ring of light round it.
            internal void Eye()
            {
                Turned(Rubber,default,Ahead,new(26,-44),new(26,6,1.6f),new(23.6f,8,1.4f),new(21,7,1),new(20,0));
                Dome(Lens,default,Ahead,20.6f,2,4.5f,6);
            }
            internal void Halo(int mat) => Turned(mat,default,Ahead,new(25,7),new(24.6f,9,.8f),new(21.4f,9,.8f),new(21,6));

            static readonly Vector3 Plug=new Vector3(.8f,-.25f,-.55f).normalized, PlugRoot=new(30,116,12);

            // Steel wire in rubber, from the coupling to an end in the frame of the grip.
            // It leaves the coupling straight for the length of lead and comes to the end from before.
            internal void Hose(float lead,Vector3 before,Vector3 end,int turns,int cuts,int sides,float travel=0,float pressure=0)
            {
                Vector3 a=PlugRoot+Plug*30, b=a+Plug*lead;
                for(int i=0;i<=turns*cuts;i++)
                {
                    float t=i/(float)(turns*cuts), u=1-t;
                    line.Add(a*(u*u*u)+b*(3*u*u*t)+before*(3*u*t*t)+end*(t*t*t));
                    float wave=Max(0,Cos(2*PI*(3*t-travel)));
                    girth.Add((i%cuts==0?13:15.4f)+3*pressure*wave*wave);
                }
                Sweep(Rubber,sides);
            }

            internal void PackHose(Vector3 slack,Vector3 end,float travel=0,float pressure=0) =>
                Hose(350,slack*1000,end*1000,44,3,10,travel,pressure);

            // Keep the index buffer and UVs of the original hose.
            internal void BendHose(Mesh mesh,Vector3 slack,Vector3 end,float travel,float pressure)
            {
                PackHose(slack,end,travel,pressure);
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                vertices.Clear();
                normals.Clear();
                batch.Clear();
                faces[Rubber].Clear();
            }

            // A plate bent to any shape, the same thickness everywhere. Its outside points
            // away from the given place.
            void Skin(int mat,Func<float,float,Vector3> shape,Vector3 inside,int nu,int nv,float thick)
            {
                var index=Faces(mat);
                Vector3 Normal(float u,float v)
                {
                    const float d=.01f;
                    var a=shape(Min(1,u+d),v)-shape(Max(0,u-d),v); var b=shape(u,Min(1,v+d))-shape(u,Max(0,v-d));
                    var n=Vector3.Cross(a,b).normalized;
                    return Vector3.Dot(n,shape(u,v)-inside)<0?-n:n;
                }
                void Tri(int a,int b,int c)
                {
                    var n=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]);
                    if(Vector3.Dot(n,normals[a]+normals[b]+normals[c])<0) Face(index,a,c,b); else Face(index,a,b,c);
                }
                void Quad(int a,int b,int c,int d) { Tri(a,b,c); Tri(b,d,c); }
                int start=vertices.Count, wide=nv+1, far=(nu+1)*wide;
                for(int side=0;side<2;side++)
                for(int i=0;i<=nu;i++)
                for(int k=0;k<=nv;k++)
                {
                    float u=i/(float)nu, v=k/(float)nv;
                    var n=Normal(u,v);
                    Point(shape(u,v)-n*(thick*side),side==0?n:-n);
                }
                for(int side=0;side<2;side++)
                for(int i=0;i<nu;i++)
                for(int k=0;k<nv;k++)
                {
                    int a=start+side*far+i*wide+k;
                    Quad(a,a+1,a+wide,a+wide+1);
                }
                void Edge(int count,Func<int,int> at,Vector3 way)
                {
                    for(int i=0;i<count;i++)
                    {
                        int a=at(i), b=at(i+1), s=vertices.Count;
                        foreach(int p in new[]{a,b,a+far,b+far}) { vertices.Add(vertices[p]); normals.Add(way); batch.Add(new Vector2(.5f,0)); }
                        Quad(s,s+1,s+2,s+3);
                    }
                }
                var middle=shape(.5f,.5f);
                var up=Normal(.5f,.5f);
                Vector3 Away(Vector3 p) => Vector3.ProjectOnPlane(p-middle,up).normalized;
                Edge(nv,k=>start+k,Away(shape(0,.5f)));
                Edge(nv,k=>start+nu*wide+k,Away(shape(1,.5f)));
                Edge(nu,i=>start+i*wide,Away(shape(.5f,0)));
                Edge(nu,i=>start+i*wide+nv,Away(shape(.5f,1)));
            }
        }
    }
}
