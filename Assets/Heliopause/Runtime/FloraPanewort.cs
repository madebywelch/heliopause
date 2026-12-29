using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        internal static Mesh PaneDisc(bool cracked)
        {
            int sides=cracked?32:8;
            var points=new Vector3[sides+1];
            var data=new List<Vector4>();
            var triangles=new int[3*sides];
            for(int i=0;i<=sides;i++)
            {
                float angle=2*PI*i/sides;
                float x=i==sides?0:Cos(angle),z=i==sides?0:Sin(angle);
                points[i]=new Vector3(x,cracked?.16f:.065f,z);
                data.Add(new Vector4(x,z,1,cracked?4:3));
                if(i==sides) break;
                triangles[3*i]=sides;
                triangles[3*i+1]=(i+1)%sides;
                triangles[3*i+2]=i;
            }
            var mesh=new Mesh {name=cracked?"Cracked pane":"Panewort dot",vertices=points,triangles=triangles};
            mesh.SetUVs(0,data);
            mesh.RecalculateNormals();
            return mesh;
        }

        // The last form carries the evening flower. Both meshes share the
        // same seam. Distances in the shader stay in metres at either detail.
        internal static Mesh Panewort(int form,bool pane,bool far)
        {
            float r=.02f+.0025f*form,lip=.006f,phase=Turn*form;
            int sides=pane ? (far?12:36) : (far?20:80);
            var vertices=new List<Vector3>();
            var tint=new List<Color>();
            var data=new List<Vector4>();
            var indices=new List<int>();
            int Add(Vector3 p,Color c,float part)
            {
                vertices.Add(p);
                tint.Add(c);
                data.Add(new Vector4(p.x,p.z,r,part));
                return vertices.Count-1;
            }
            void Face(int a,int b,int c)
            {
                indices.Add(a); indices.Add(b); indices.Add(c);
            }
            void Ring(float radius,float y,float wax)
            {
                int first=vertices.Count;
                for(int i=0;i<sides;i++)
                {
                    float a=2*PI*i/sides;
                    float keel=Pow(.5f+.5f*Cos((9+form%4)*a+phase+wax*.7f),2);
                    float wobble=.06f*Sin(3*a+phase)+.04f*Sin(5*a-phase);
                    float ridge=Sin(PI*wax)*.005f*keel;
                    var p=new Vector3(Cos(a),0,Sin(a))*radius*(1+wax*wobble)+up*(y+ridge);
                    Color c=Color.Lerp(new Color(.19f,.12f,.065f),new Color(.68f,.53f,.28f),keel);
                    if(wax==0) c=new Color(.103f,.036f,.009f);
                    Add(p,c,pane?1:0);
                    if(first==0) continue;
                    int b=first+i,d=first+(i+1)%sides;
                    if(first==1) Face(0,d,b);
                    else
                    {
                        Face(b-sides,d-sides,b);
                        Face(b,d-sides,d);
                    }
                }
            }
            if(pane)
            {
                Add(up*(lip+.2f*r),Color.white,1);
                int rings=far?2:6;
                for(int i=1;i<=rings;i++)
                {
                    float t=(float)i/rings;
                    Ring(t*r,lip+.2f*r*(1-t*t),0);
                }
            }
            else
            {
                Ring(r,lip,0);
                if(!far) Ring(r+.0015f,.009f,0);
                Ring(r+.004f,.0095f,0);
                if(!far) Ring(r+.0065f,.0075f,0);
                Ring(r+.007f,.006f,0);
                int steps=far?2:6;
                for(int i=1;i<=steps;i++)
                {
                    float t=(float)i/steps;
                    Ring(Lerp(r+.007f,2.7f*r,t),.006f-.009f*t*t,t);
                }
                if(form==PanewortPlant.Flower)
                {
                    var foot=right*(r+.012f);
                    var heart=foot+up*.066f+right*.009f;
                    var stem=new Color(.29f,.19f,.06f);
                    for(int i=0;i<6;i++)
                    {
                        var offset=Quaternion.AngleAxis(i*60,up)*right*.0014f;
                        int k=Add(foot+offset,stem,2);
                        Add(heart+offset,stem,2);
                        int next=i==5?k-10:k+2;
                        Face(k,next,k+1); Face(next,next+1,k+1);
                    }
                    var rose=new Color(.65f,.055f,.12f);
                    var ivory=new Color(.97f,.84f,.67f);
                    for(int i=0;i<7;i++)
                    {
                        var axis=Quaternion.AngleAxis(i*360f/7,up)*right;
                        var wing=Cross(up,axis)*.007f;
                        var mid=heart+axis*.017f+up*.007f;
                        int k=Add(heart,rose,2);
                        Add(mid-wing,ivory,2);
                        Add(mid+wing,ivory,2);
                        Add(heart+axis*.027f+up*(.004f+.003f*Sin(i*Turn)),ivory,2);
                        Face(k,k+1,k+2); Face(k+2,k+1,k+3);
                    }
                }
            }
            var mesh=new Mesh {name=pane?"Panewort pane":"Panewort skirt"};
            mesh.SetVertices(vertices);
            mesh.SetColors(tint);
            mesh.SetUVs(0,data);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            return mesh;
        }
    }

    internal static class PanewortPlant
    {
        internal const int Flower=10;

        internal static Vector2 State(float ground) =>
            new Vector2(SmoothStep(0,1,InverseLerp(46,44,ground)),SmoothStep(0,1,InverseLerp(0,-1,ground)));

        internal static float Opening(double hours) =>
            SmoothStep(0,1,3*Min((float)hours-22.3f,31-(float)hours));

        // A repeating 64 mm patch of cemented grains. RG stores facet tilt,
        // B the resin seams, A the colour variation. Mips average distant grains.
        internal static Texture2D Grains()
        {
            const int size=128;
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                float first=10,second=10;
                uint seed=0;
                for(int j=y/8-1;j<=y/8+1;j++)
                for(int i=x/8-1;i<=x/8+1;i++)
                {
                    uint id=(uint)((i&15)+16*(j&15))*5;
                    float dx=x/8f-i-.2f-.6f*OceanWorld.Hash(id);
                    float dy=y/8f-j-.2f-.6f*OceanWorld.Hash(id+1);
                    float d=dx*dx+dy*dy;
                    if(d<first) { second=first; first=d; seed=id; }
                    else second=Min(second,d);
                }
                pixels[y*size+x]=new Color(OceanWorld.Hash(seed+2),OceanWorld.Hash(seed+3),
                    Clamp01(8*(second-first)),OceanWorld.Hash(seed+4));
            }
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,true,true) { name="Panewort quartz" };
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return texture;
        }
    }
}
