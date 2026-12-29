using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    internal static class Thawfold
    {
        // Normalized daylight and soil water. Weak daylight suffices on Lumen.
        public static float Opening(float light,float moisture,float celsius)
        {
            float limit=Min(InverseLerp(0,6,celsius),InverseLerp(.08f,.38f,moisture));
            return SmoothStep(0,1,Min(limit,InverseLerp(0,.22f,light)));
        }

        public static Mesh Build(float opening)
        {
            var points=new List<Vector3>();
            var colors=new List<Color>();
            var blades=new List<Vector4>();
            var joints=new List<Vector4>();
            var crown=new List<Vector4>();
            var faces=new List<int>();
            void Vertex(Vector3 point,Color color,float u,float t)
            {
                points.Add(point);
                colors.Add(color);
                blades.Add(new Vector4(u,t,0,100));
                joints.Add(new Vector4(0,0,.5f,1));
                crown.Add(new Vector4(0,0,0,1));
            }
            void Quad(int a,int b,int c,int d)
            {
                faces.Add(a); faces.Add(b); faces.Add(c);
                faces.Add(c); faces.Add(d); faces.Add(a);
            }

            float spread=SmoothStep(0,1,InverseLerp(.5f,1,opening));
            void Fan(float size,float lean,float yaw,float elevation,float lift=0)
            {
                var rotation=Quaternion.Euler(0,yaw,-lean);
                var side=rotation*right;
                var axis=rotation*new Vector3(0,Sin(elevation),Cos(elevation));
                var face=Cross(axis,side);
                var neck=size*(rotation*up*.17f+forward*.015f)+up*lift;
                const int sides=6;
                for(int row=0;row<=4;row++)
                {
                    float t=row*.25f;
                    var center=neck*(t*t)+up*(.24f*size*t*(1-t));
                    int start=points.Count;
                    for(int i=0;i<sides;i++)
                    {
                        float a=i*2*PI/sides;
                        var offset=side*Cos(a)+rotation*forward*Sin(a);
                        Vertex(center+offset*(size*Lerp(.012f,.005f,t)),new Color(.36f,.31f,.22f,0),0,t);
                        int j=start+i,k=start+(i+1)%sides;
                        if(row>0) Quad(j-sides,j,k,k-sides);
                    }
                }

                // Roll the two edges towards each other around the midrib.
                // Each radial pleat deepens as its projected width contracts.
                const int ribs=32, stride=ribs+1, rows=6, skin=rows*stride;
                int first=points.Count;
                var silver=new Color(.83f,.86f,.84f);
                // One lip leads during the roll. Both ends of the motion stay symmetric.
                float halfway=4*opening*(1-opening);
                float roll=Sign(lean)*.86f*halfway;
                float angle=Lerp(3.10f,.24f,opening)+.43f*halfway;
                for(int back=0;back<2;back++)
                for(int row=0;row<rows;row++)
                for(int i=0;i<=ribs;i++)
                {
                    float u=2f*i/ribs-1;
                    float t=row==rows-1?1:row==rows-2?.982f:row*.25f;
                    // Carry the rim past the widest part of an ellipse, then
                    // bow the outer ribs inward where they meet the stalk.
                    float lobe=1.94f*u;
                    float arc=Lerp(u,Sin(lobe),spread)*angle+roll;
                    float ridge=i%2;
                    float scallop=.009f*Cos(4*PI*u)+.005f*Sin(7*PI*u+yaw);
                    float length=Lerp(.24f-.022f*u*u,.10f+.14f*Cos(lobe),spread)+scallop;
                    float bow=.15f*spread*u*u*u*u*t*(1-t);
                    float radius=(.005f+(.18f+.042f*opening)*t)/angle;
                    radius*=Lerp(.50f,1,opening);
                    float pleat=(ridge-.5f)*t*Lerp(.009f,.005f,opening);
                    var normal=face*Cos(arc)-side*Sin(arc);
                    var point=axis*(length*t-bow)+side*((Sin(arc)-Sin(roll))*radius)
                        +face*((Cos(roll)-Cos(arc))*radius+.046f*t*(1-t))
                        +normal*(pleat-back*.0016f);
                    var green=Color.Lerp(new Color(.30f,.52f,.35f),new Color(.064f,.24f,.22f),Sqrt(t));
                    var color=back==1 || row==rows-1?silver:green;
                    color*=.74f+.28f*ridge+.045f*Sin(17*u);
                    color.a=1;
                    int j=points.Count;
                    Vertex(neck+size*point,color,u,t);
                    if(row>0 && i>0)
                    {
                        if(back==0) Quad(j-stride-1,j-1,j,j-stride);
                        else Quad(j-stride-1,j-stride,j,j-1);
                    }
                }
                void Rim(int a,int b) => Quad(b,a,a+skin,b+skin);
                for(int i=0;i<ribs;i++) Rim(first+skin-stride+i,first+skin-stride+i+1);
                for(int row=0;row<rows-1;row++)
                {
                    int j=first+row*stride;
                    Rim(j,j+stride);
                    Rim(j+ribs+stride,j+ribs);
                }
            }

            Fan(1,-37,-14,.94f);
            Fan(.79f,34,29,.76f);
            Fan(.43f,-61,-39,1.46f,lift:.052f*spread);
            var mesh=new Mesh { name="Thawfold" };
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetUVs(0,blades);
            mesh.SetUVs(1,joints);
            mesh.SetUVs(3,crown);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
