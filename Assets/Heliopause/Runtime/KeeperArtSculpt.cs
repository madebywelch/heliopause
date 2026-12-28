using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class KeeperArt
    {
        // A continuous skin from the rump to the lips. A fractional joint lies
        // between the frames either side of it, so the same coat fits all poses.
        sealed class Sculpt
        {
            const int Fur=0, Lock=1, Eye=2, Skin=3, Horn=4, Peat=5;
            readonly List<Vector3> points=new(),normals=new();
            readonly List<Vector4> joints=new();
            readonly List<Color> pigment=new();
            readonly List<int> faces=new();
            readonly int level,around;
            readonly System.Random dice=new(701);
            float Unit() => (float)dice.NextDouble();
            float Signed() => Unit()*2-1;
            static readonly Color Tawny=new(.055f,.028f,.013f);
            static readonly Color Guard=new(.018f,.0105f,.006f);
            static readonly Color Bib=new(.26f,.18f,.10f);
            static readonly Color Claw=new(.16f,.096f,.048f);
            static readonly Color Nose=new(.012f,.009f,.008f);

            internal Sculpt(int level)
            {
                this.level=level;
                around=level switch {0=>32,1=>18,2=>12,_=>7};
            }

            int Add(Vector3 p,Vector3 n,float bone,int kind,Color tint,float s=0,float t=0)
            {
                points.Add(p*.001f);
                normals.Add(n);
                joints.Add(new Vector4(bone,kind,s,t));
                pigment.Add(tint);
                return points.Count-1;
            }

            void Tri(int a,int b,int c) { faces.Add(a); faces.Add(b); faces.Add(c); }
            void Join(int first,int count)
            {
                for(int j=0;j<count;j++)
                {
                    int a=first+j,b=first+(j+1)%count;
                    Tri(a,b,a+count);
                    Tri(b,b+count,a+count);
                }
            }

            readonly struct Ring
            {
                public readonly float along,bone,z,width,depth;
                public Ring(float along,float bone,float z,float width,float depth)
                    => (this.along,this.bone,this.z,this.width,this.depth)=(along,bone,z,width,depth);
            }

            // 'along' is the distance in a straightened skin. It controls the
            // pitch of the surface normal, and gives the hair an unbroken grain.
            void Coat(int root,int sides,int tufts,params Ring[] rings)
            {
                bool body=root==Pelvis;
                for(int i=0;i<rings.Length;i++)
                {
                    var ring=rings[i];
                    var prior=rings[Max(0,i-1)];
                    var next=rings[Min(i+1,rings.Length-1)];
                    int first=points.Count;
                    for(int j=0;j<sides;j++)
                    {
                        float angle=Tau*j/sides;
                        float x=Cos(angle),y=Sin(angle);
                        float slope=((next.width-prior.width)*x*x+(next.depth-prior.depth)*y*y)/(next.along-prior.along);
                        var n=new Vector3(x,y*ring.width/ring.depth,-slope).normalized;
                        float flank=SmoothStep(0,1,InverseLerp(-.12f,.9f,y));
                        Color tint=body?Color.Lerp(Tawny,Guard,flank):Tawny*.96f;
                        if(body)
                        {
                            float throat=InverseLerp(289,392,ring.along)*InverseLerp(-.16f,-.84f,y);
                            tint=Color.Lerp(tint,Bib,throat);
                            if(ring.along>394 && y>0) tint=Color.Lerp(tint,Nose,.27f);
                        }
                        var p=new Vector3(x*ring.width,y*ring.depth,ring.z);
                        Add(p,n,ring.bone+root,Fur,tint*(1+.09f*Signed()),ring.along*.001f,(float)j/sides);
                    }
                    if(i>0) Join(first-sides,sides);
                    if(i==0 || i==rings.Length-1)
                    {
                        for(int j=1;j<sides-1;j++)
                        {
                            if(i==0) Tri(first,first+j+1,first+j);
                            else Tri(first,first+j,first+j+1);
                        }
                    }
                }
                // Tapered locks curve back and down. Roots sit in the undercoat.
                // Finer guard hairs break the silhouette without another shell.
                for(int j=0;j<tufts;j++)
                {
                    int i=dice.Next(rings.Length-1);
                    var a=rings[i];
                    var b=rings[i+1];
                    float u=Unit(),angle=Unit()*Tau;
                    float x=Cos(angle),y=Sin(angle);
                    float d=Lerp(a.along,b.along,u);
                    if(body && d>461) continue;
                    if(body && d>414 && d<441 && y>-.02f && y<.62f) continue;
                    float width=Lerp(a.width,b.width,u),depth=Lerp(a.depth,b.depth,u);
                    var p=new Vector3(x*width,y*depth,Lerp(a.z,b.z,u));
                    float slope=((b.width-a.width)*x*x+(b.depth-a.depth)*y*y)/(b.along-a.along);
                    var n=new Vector3(x,y,-slope).normalized;
                    var flow=new Vector3(Signed()*.20f,body?-.46f+.17f*Signed():-.1f,body?-1:1);
                    var tangent=Vector3.ProjectOnPlane(flow,n).normalized;
                    float length=body?Lerp(28,6,InverseLerp(278,413,d)):Lerp(20,5,InverseLerp(105,186,d));
                    length*=.66f+.47f*Unit();
                    float half=length*(level==0?.042f:.080f);
                    if(Unit()<.15f) { length*=1.37f; half*=.32f; }
                    var across=Vector3.Cross(n,tangent)*half;
                    float bone=root+Lerp(a.bone,b.bone,u);
                    var tone=body?Color.Lerp(Tawny,Guard,InverseLerp(-.12f,.9f,y)):Tawny;
                    if(body) tone=Color.Lerp(tone,Bib,InverseLerp(289,392,d)*InverseLerp(-.16f,-.84f,y));
                    tone*=.88f+.43f*Unit();
                    n=(n+across.normalized*Signed()*.16f).normalized;
                    var mid=p+(.46f*tangent+.11f*n)*length;
                    var tip=p+(tangent+.12f*n)*length;
                    p-=n*.64f;
                    int k=Add(p-across,n,bone,Lock,tone*.84f,0,0);
                    Add(p+across,n,bone,Lock,tone*.84f,1,0);
                    Add(mid-across*.88f,n,bone,Lock,tone,0,.53f);
                    Add(mid+across*.88f,n,bone,Lock,tone,1,.53f);
                    Add(tip,n,bone,Lock,Color.Lerp(tone,Bib,.048f),.5f,1);
                    Tri(k,k+1,k+2); Tri(k+1,k+3,k+2); Tri(k+2,k+3,k+4);
                }
            }

            void Oval(int bone,Vector3 p,Vector3 radii,Color tint,int kind,int sides)
            {
                int rows=Max(4,sides/2);
                for(int i=0;i<=rows;i++)
                {
                    float pitch=PI*((float)i/rows-.5f);
                    int first=points.Count;
                    for(int j=0;j<sides;j++)
                    {
                        float a=Tau*j/sides;
                        var n=new Vector3(Cos(pitch)*Cos(a),Cos(pitch)*Sin(a),Sin(pitch));
                        var normal=new Vector3(n.x/radii.x,n.y/radii.y,n.z/radii.z).normalized;
                        Add(p+Vector3.Scale(n,radii),normal,bone,kind,tint,n.x,n.y);
                    }
                    if(i>0) Join(first-sides,sides);
                }
            }

            // Curved horn, vibrissae and toes share this tapered section.
            void Bend(int bone,Vector3 p,Vector3 path,float hook,float width,Color tint,float rake=0)
            {
                int sides=level>0?3:5;
                int steps=level>0?2:4;
                for(int i=0;i<=steps;i++)
                {
                    float t=(float)i/steps;
                    float bend=t*t*t;
                    var q=p+path*t+Vector3.down*(hook*bend)+Vector3.right*(rake*t*t);
                    q.y=Max(-11,q.y);
                    var axis=(path+Vector3.down*(3*hook*t*t)+Vector3.right*(2*rake*t)).normalized;
                    var side=Vector3.Cross(Vector3.up,axis).normalized;
                    var up=Vector3.Cross(axis,side);
                    int first=points.Count;
                    for(int j=0;j<sides;j++)
                    {
                        float a=j*Tau/sides;
                        var n=side*Cos(a)+up*Sin(a);
                        Add(q+n*(width*(1-.94f*t*t)),n,bone,Horn,tint*(.42f+.75f*t));
                    }
                    if(i>0) Join(first-sides,sides);
                }
            }

            void Face(int sign)
            {
                int s=level==0?16:8;
                // Tiny rounded ears nest in the coat, with a darker inner fold.
                var ear=new Vector3(35*sign,31,-11);
                Oval(Skull,ear,new(12,13,8),Tawny*1.2f,Fur,s);
                if(level==0) Oval(Skull,ear+new Vector3(3*sign,1,5),new(7,9,3.5f),new(.042f,.014f,.011f),Skin,10);
                var eye=new Vector3(37*sign,13,27);
                Oval(Skull,eye,new(8.4f,8,8.3f),Guard*.6f,Fur,s);
                Oval(Skull,eye+new Vector3(3.2f*sign,0,2.3f),new(7.6f,7.4f,7.6f),new(.004f,.003f,.002f),Eye,s);
                if(level==0)
                {
                    Oval(Skull,new Vector3(4*sign,4,84),new(2,1.6f,1.6f),Color.black,Skin,8);
                    for(int j=0;j<6;j++)
                        Bend(Skull,new Vector3(19*sign,-2-j*1.4f,63-j),new Vector3(sign*(27+Unit()*14),9-j*3,10+Unit()*16),6,.31f,Claw*.6f);
                }
            }

            void Limbs(int sign)
            {
                int offset=sign<0?0:4;
                int sides=Max(5,around/2);
                int locks=level==0?680:level==1?105:0;
                int leg=Leg+offset,arm=Arm+offset;
                Coat(leg,sides,locks,
                    new(0,0,-27,22,20),new(26,0,0,51,55),new(61,.58f,0,48,46),
                    new(90,1,0,39,34),new(121,1.5f,0,31,29),new(143,2,0,24,17),
                    new(172,2.55f,0,22,15),new(197,3,0,20,13),new(216,3,19,1,1));
                Coat(arm,sides,locks,
                    new(0,0,-25,16,18),new(25,0,0,37,37),new(64,.5f,0,42,39),
                    new(102,1,0,35,30),new(135,1.5f,0,28,25),new(169,2,0,21,18),
                    new(191,2.6f,0,23,17),new(209,3,0,24,15),new(225,3,16,1,1));
                if(level>=2) return;
                for(int k=-8;k<=8;k+=level+1)
                {
                    float q=k/8f;
                    float length=35-9*q*q+2*Signed();
                    var dir=new Vector3(.31f*q+.06f*Signed(),.05f+.05f*Signed(),1).normalized;
                    Bend(arm+3,new Vector3(q*16,1-4*q*q,7-4*q*q),dir*length,
                        12+Signed()*1.2f,.92f+.14f*Signed(),Claw*(1+.18f*Signed()),6*q);
                }
                if(level==0) for(int k=-2;k<=2;k++)
                {
                    var toe=new Vector3(k*7,-3,11);
                    Oval(arm+3,new Vector3(k*7.6f,-1,11-k*k),new(5,7,9),Tawny*.8f,Fur,8);
                    Oval(leg+3,toe,new(4.4f,6,11),Tawny*.55f,Fur,8);
                    Bend(leg+3,toe+Vector3.forward*7,new Vector3(k*1.2f,0,9),4,2,Claw*.75f);
                }
            }

            void Moss()
            {
                Oval(Load,Vector3.zero,new Vector3(85,80,85),new(.085f,.053f,.018f),Peat,around);
                int strands=level switch {0=>760,1=>144,2=>28,_=>0};
                for(int j=0;j<strands;j++)
                {
                    float a=Tau*Unit(),y=Signed(),l=Sqrt(1-y*y);
                    var n=new Vector3(Cos(a)*l,y,Sin(a)*l);
                    var axis=Vector3.Cross(n,new Vector3(Signed(),Signed(),Signed())).normalized;
                    var tint=Color.Lerp(new Color(.076f,.045f,.02f),new Color(.31f,.19f,.074f),Unit());
                    if(j%8==0) tint=new Color(.065f,.093f,.028f);
                    int first=points.Count;
                    float span=.34f+.89f*Unit(),r=83+8*Unit();
                    for(int k=0;k<=6;k++)
                    {
                        float t=span*k/6;
                        var normal=n*Cos(t)+axis*Sin(t);
                        var p=normal*(r+Signed()*3+(k==6?10:0));
                        p.y*=.93f;
                        var across=Vector3.Cross(n,axis)*((level==0?.67f:1.6f)+Unit()*.55f)*(k==6?.06f:1);
                        Add(p-across,normal,Load,Peat,tint*.6f);
                        Add(p+across*(k%2==0?1:2),normal,Load,Peat,tint*1.2f);
                        if(k==0) continue;
                        Tri(first,first+1,first+2); Tri(first+1,first+3,first+2);
                        first+=2;
                    }
                }
            }

            internal Mesh Build()
            {
                Coat(Pelvis,around,level==0?6460:level==1?994:0,
                    new(0,0,-113,1,1),new(10,0,-103,40,36),new(32,0,-81,77,72),
                    new(70,0,-43,103,101),new(113,0,0,114,110),new(153,.5f,0,115,110),
                    new(193,1,0,108,103),new(239,1.5f,0,94,91),new(285,2,0,81,81),
                    new(318,2.5f,0,65,68),new(350,3,0,55,55),new(376,3.5f,0,51,51),
                    new(401,4,0,51,50),new(418,4,17,48,47),new(433,4,32,40,39),
                    new(453,4,52,32,30),new(470,4,69,22,19),new(481,4,80,1,1));
                foreach(int sign in new[]{-1,1})
                {
                    Limbs(sign);
                    if(level<=2) Face(sign);
                }
                if(level<=2) Oval(Skull,new(0,3,78),new(9,6.3f,6.5f),Nose,Skin,level==0?16:8);
                int body=faces.Count;
                Moss();
                var mesh=new Mesh {name="Hearthkeeper "+level};
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                mesh.SetUVs(0,joints);
                mesh.SetColors(pigment);
                mesh.subMeshCount=2;
                mesh.SetTriangles(faces,0,body,0,false);
                mesh.SetTriangles(faces,body,faces.Count-body,1,false);
                mesh.bounds=new Bounds(new Vector3(0,.235f,.06f),new Vector3(.48f,.55f,.89f));
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
