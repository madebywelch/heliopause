using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Keep the dead tubes and their open mouths fixed. Only the fringe,
    // melt drops and basal rosette change during a weather study.
    internal sealed class HoarbroomMesh
    {
        readonly List<Vector3> points=new(), normals=new();
        readonly List<Color> colors=new();
        readonly List<int> faces=new();
        readonly List<(Vector3 root,Vector3 tip,float edge,int start)> stems=new();
        readonly Color[] straw;
        readonly int fixedVertices,fixedIndices;
        static readonly Color Frost=new(.95f,.98f,1,0);
        static readonly Vector3 Up=Vector3.up, X=Vector3.right, Z=Vector3.forward;

        void Point(Vector3 p,Vector3 n,Color c)
        {
            points.Add(p);
            normals.Add(n);
            colors.Add(c);
        }

        void Triangle(int a,int b,int c)
        {
            faces.Add(a);
            faces.Add(b);
            faces.Add(c);
        }

        static Vector3 Curve(Vector3 foot,Vector3 tip,float t) =>
            foot+new Vector3(tip.x*t*t,tip.y*t*(1.36f-.36f*t),tip.z*t*t);

        public HoarbroomMesh(int variant)
        {
            var seed=new System.Random(472+variant);
            float Draw() => (float)seed.NextDouble();
            // Equal counts keep the ice budget the same from either wind direction.
            for(int i=0;i<112;i++)
            {
                float edge=(i%2==0?-1:1)*Draw(), depth=2*Draw()-1;
                var foot=new Vector3(.072f*edge,0,.065f*depth);
                var tip=new Vector3(.48f+.95f*edge+.14f*Draw(),
                    1.42f+.85f*Draw()-.38f*edge*edge,.28f*depth);
                stems.Add((foot,tip,edge,points.Count));
                float radius=.003f+.002f*Draw();
                float shade=.73f+.30f*Draw();
                for(int j=0;j<=6;j++)
                {
                    float t=j/6f;
                    var center=Curve(foot,tip,t);
                    var axis=Curve(foot,tip,t+.01f)-Curve(foot,tip,t-.01f);
                    var side=Vector3.Cross(axis,Z).normalized;
                    var front=Vector3.Cross(side,axis).normalized;
                    var color=Color.Lerp(new Color(.25f,.13f,.06f,0),new Color(1,.81f,.49f,0),Sqrt(t))*shade;
                    int start=points.Count;
                    for(int k=0;k<4;k++)
                    {
                        var n=k switch {0=>side,1=>front,2=>-side,_=>-front};
                        Point(center+n*radius*(1-.32f*t),n,color);
                        if(j==0) continue;
                        int a=start+k,b=start+(k+1)%4;
                        Triangle(a-4,a,b);
                        Triangle(a-4,b,b-4);
                    }
                }
            }
            straw=colors.ToArray();
            fixedVertices=points.Count;
            fixedIndices=faces.Count;
        }

        void Spike(Vector3 p,Vector3 length,Vector3 width)
        {
            int a=points.Count;
            var normal=Vector3.Cross(width,length).normalized;
            Point(p-width,normal,Frost);
            Point(p+width,normal,Frost);
            Point(p+length,normal,Frost);
            Triangle(a,a+1,a+2);
        }

        public void Update(Mesh mesh,FloraHoarbroom state,float fallenLeft,float fallenRight,float fallSeconds,float dripSeconds)
        {
            points.RemoveRange(fixedVertices,points.Count-fixedVertices);
            normals.RemoveRange(fixedVertices,normals.Count-fixedVertices);
            colors.RemoveRange(fixedVertices,colors.Count-fixedVertices);
            faces.RemoveRange(fixedIndices,faces.Count-fixedIndices);
            foreach(var (foot,tip,edge,start) in stems)
            {
                float side=Sign(edge);
                float load=side<0?state.Left:state.Right;
                float loose=side<0?fallenLeft:fallenRight;
                float exposure=Sqrt(InverseLerp(0,.75f,Abs(edge)));
                for(int j=1;j<=6;j++)
                {
                    float frost=load*exposure*Min(1,j*.4f);
                    for(int k=start+4*j;k<start+4*j+4;k++)
                        colors[k]=Color.Lerp(straw[k],Frost,frost);
                }
                if(exposure==0 || load+loose==0) continue;
                var outward=side*X;
                for(int i=0;i<74;i++)
                {
                    float t=.19f+.81f*i/73;
                    float phase=i*2.4f+edge*83;
                    var p=Curve(foot,tip,t);
                    float size=exposure*(.78f+.22f*Cos(phase));
                    if(loose>0)
                    {
                        p+=outward*(.26f*size*fallSeconds)-Up*(4.9f*fallSeconds*fallSeconds);
                        if(p.y<0) continue;
                    }
                    float reach=size*(loose>0?loose:load);
                    var length=(outward*.025f+Up*(.021f+.016f*Sin(phase))+Z*.017f*Cos(phase))*reach;
                    Spike(p,length,Up*.008f*reach);
                    Spike(p,length+Up*.008f*reach,Z*.008f*reach);
                }
                if(dripSeconds>=0 && load>0)
                {
                    float t=1-Repeat(dripSeconds*.76f+Abs(edge)*23,1);
                    var drop=Curve(foot,tip,t);
                    Spike(drop,Up*.032f,X*.008f);
                    Spike(drop,-Up*.009f,X*.008f);
                }
            }
            for(int i=0;i<17 && state.Leaves>0;i++)
            {
                float angle=i*2.4f;
                var dir=X*Cos(angle)+Z*Sin(angle);
                var side=Vector3.Cross(Up,dir);
                float reach=(.22f+.13f*(i%5)/4)*state.Leaves;
                for(int j=0;j<=6;j++)
                {
                    float t=j/6f;
                    var p=dir*(.053f+reach*t)+Up*reach*t*(2.1f+.23f*Sin(i)-1.79f*t);
                    var n=(Up-dir*(2.1f+.23f*Sin(i)-3.58f*t)).normalized;
                    float width=.028f*state.Leaves*(.3f+.7f*Sin(PI*t))*(j==6?.05f:1);
                    int a=points.Count;
                    for(int k=-1;k<=1;k++)
                    {
                        Point(p+side*(width*k)+Up*(Abs(k)*width*.35f), (n-side*(k*.35f)).normalized,
                            new Color(.37f,.64f,.09f,0)*(k==0?1.2f:.82f));
                        if(j==0 || k==1) continue;
                        int b=a+k+1;
                        Triangle(b-3,b,b+1);
                        Triangle(b-3,b+1,b-2);
                    }
                }
            }
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(faces,0);
        }
    }
}
