using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        internal static Mesh CrackedPane()
        {
            const int sides=32;
            var points=new Vector3[sides+1];
            var data=new List<Vector4>();
            var triangles=new int[3*sides];
            for(int i=0;i<=sides;i++)
            {
                float angle=2*PI*i/sides;
                float x=i==sides?0:Cos(angle),z=i==sides?0:Sin(angle);
                points[i]=new Vector3(x,.16f,z);
                data.Add(new Vector4(x,z,1,4));
                if(i==sides) break;
                triangles[3*i]=sides;
                triangles[3*i+1]=(i+1)%sides;
                triangles[3*i+2]=i;
            }
            var mesh=new Mesh {name="Cracked pane",vertices=points,triangles=triangles};
            mesh.SetUVs(0,data);
            mesh.RecalculateNormals();
            return mesh;
        }

        // The skirt and the pane share the
        // same seam. Distances in the shader stay in metres at either detail.
        // The second submesh of a skirt is its outer half and the shade around
        // it. PanewortPlant.Edge blends that part over the lit ground.
        internal static Mesh Panewort(int form,bool pane,bool far)
        {
            float r=.02f+.0025f*form,lip=.006f,phase=Turn*form;
            int sides=pane ? (far?12:36) : (far?20:80);
            var vertices=new List<Vector3>();
            var tint=new List<Color>();
            var data=new List<Vector4>();
            var indices=new List<int>();
            var edge=new List<int>();
            var into=indices;
            int Add(Vector3 p,Color c,float part)
            {
                vertices.Add(p);
                tint.Add(c);
                data.Add(new Vector4(p.x,p.z,r,part));
                return vertices.Count-1;
            }
            void Face(int a,int b,int c)
            {
                into.Add(a); into.Add(b); into.Add(c);
            }
            void Ring(float radius,float y,float wax)
            {
                int first=vertices.Count;
                for(int i=0;i<sides;i++)
                {
                    float a=2*PI*i/sides;
                    // Keels of uneven strength wander a little, with lumps of wax between.
                    float bend=.32f*Sin(2*a+2.3f*phase)+.24f*Sin(3*a-phase);
                    float keel=Pow(.5f+.5f*Cos((9+form%4)*a+phase+bend+wax*.7f),1.4f)*
                        (.68f+.2f*Sin(2*a+1.7f*phase)+.12f*Sin(5*a+.6f*phase));
                    float wobble=.06f*Sin(3*a+phase)+.04f*Sin(5*a-phase);
                    var p=new Vector3(Cos(a),0,Sin(a))*radius*(1+Min(1,wax)*wobble);
                    float lump=Clamp01(PerlinNoise(50+7.3f*form+p.x*62,50+p.z*62));
                    float body=wax<1?Sin(PI*wax):0;
                    p.y=y+body*(.0045f*keel+.005f*(lump-.4f));
                    Color c=Color.Lerp(new Color(.215f,.16f,.105f),new Color(.43f,.375f,.285f),Clamp01(.75f*keel+.5f*lump-.08f));
                    if(wax==0) c=new Color(.103f,.036f,.009f);
                    c.a=wax/PanewortPlant.Hem;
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
                    // The outer half lies on the sand. There it is blended, not cut.
                    into=t>.51f?edge:indices;
                    Ring(Lerp(r+.007f,2.7f*r,t),Max(.0008f,.006f-.009f*t*t),t);
                }
                Ring(LerpUnclamped(r+.007f,2.7f*r,PanewortPlant.Hem),.0008f,PanewortPlant.Hem);
            }
            var mesh=new Mesh {name=pane?"Panewort pane":"Panewort skirt"};
            mesh.SetVertices(vertices);
            mesh.SetColors(tint);
            mesh.SetUVs(0,data);
            if(!pane) mesh.subMeshCount=2;
            mesh.SetTriangles(indices,0);
            if(!pane) mesh.SetTriangles(edge,1);
            mesh.RecalculateNormals();
            return mesh;
        }

        // Instanced separately so changing the crop never changes a pane.
        internal static Mesh PaneStalk(bool seed)
        {
            var vertices=new List<Vector3>();
            var tint=new List<Color>();
            var indices=new List<int>();
            int Add(Vector3 p,Color c)
            {
                vertices.Add(p);
                tint.Add(c);
                return vertices.Count-1;
            }
            void Face(int a,int b,int c)
            {
                indices.Add(a); indices.Add(b); indices.Add(c);
            }
            var heart=PanewortPlant.Heart;
            var foot=heart-up*.066f-right*.009f;
            var stem=new Color(.29f,.19f,.06f);
            for(int i=0;i<6;i++)
            {
                var offset=Quaternion.AngleAxis(i*60,up)*right*.0014f;
                int k=Add(foot+offset,stem);
                Add(heart+offset,stem);
                int next=i==5?k-10:k+2;
                Face(k,next,k+1); Face(next,next+1,k+1);
            }
            if(seed)
            {
                // A single ribbed nut, about 13 cm³, with a dry tip.
                var husk=new Color(.50f,.18f,.035f);
                int baseIndex=Add(heart-up*.016f,stem);
                int tip=Add(heart+up*.019f,new Color(.94f,.70f,.31f));
                for(int i=0;i<12;i++)
                {
                    var axis=Quaternion.AngleAxis(i*30,up)*right;
                    var rib=(i&1)==0;
                    var side=axis*(rib?.015f:.012f);
                    var colour=rib?new Color(.87f,.42f,.08f):husk;
                    int k=Add(heart+side-up*.006f,colour);
                    Add(heart+side*.9f+up*.007f,colour);
                    int next=i==11?tip+1:k+2;
                    Face(baseIndex,next,k);
                    Face(k,next,k+1); Face(next,next+1,k+1);
                    Face(k+1,next+1,tip);
                }
            }
            else
            {
                var rose=new Color(.65f,.055f,.12f);
                var ivory=new Color(.97f,.84f,.67f);
                for(int i=0;i<7;i++)
                {
                    var axis=Quaternion.AngleAxis(i*360f/7,up)*right;
                    var wing=Cross(up,axis)*.007f;
                    var mid=heart+axis*.017f+up*.007f;
                    int k=Add(heart,rose);
                    Add(mid-wing,ivory);
                    Add(mid+wing,ivory);
                    Add(heart+axis*.027f+up*(.004f+.003f*Sin(i*Turn)),ivory);
                    Face(k,k+1,k+2); Face(k+2,k+1,k+3);
                }
            }
            var data=new List<Vector4>();
            foreach(var p in vertices) data.Add(new Vector4(p.x,p.z,.045f,2));
            var mesh=new Mesh {name=seed?"Panewort nut":"Panewort flower"};
            mesh.SetVertices(vertices);
            mesh.SetColors(tint);
            mesh.SetUVs(0,data);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            return mesh;
        }

        // What a plant holds into the sun: 24 triangles. It
        // stays 2 mm inside the plant, so the pane keeps its glints.
        internal static Mesh PanewortShade(int form)
        {
            const int sides=8;
            float r=.02f+.0025f*form;
            var vertices=new List<Vector3>();
            var data=new List<Vector4>();
            var indices=new List<int>();
            int Add(Vector3 p,Color _,float part)
            {
                vertices.Add(p);
                data.Add(new Vector4(p.x,p.z,r,part));
                return vertices.Count-1;
            }
            void Face(int a,int b,int c)
            {
                indices.Add(a); indices.Add(b); indices.Add(c);
            }
            Add(up*(.004f+.2f*r),default,0);
            for(int i=0;i<sides;i++)
            {
                var way=Quaternion.AngleAxis(i*360f/sides,up)*right;
                Add(way*(r+.004f)+up*.0075f,default,0);
                Add(way*2*r-up*.002f,default,0);
                int b=1+2*i,d=1+2*((i+1)%sides);
                Face(0,b,d);
                Face(b,b+1,d); Face(d,b+1,d+1);
            }
            var mesh=new Mesh {name="Panewort shade"};
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,data);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            return mesh;
        }
    }

    internal static class PanewortPlant
    {
        internal const int Largest=10;
        // Keep the original large panes at their sites even on bare evenings.
        internal static int Form(uint site) => OceanWorld.Hash(site+4)<.02f?Largest:Min(9,(int)(OceanWorld.Hash(site+5)*10));
        internal static Vector3 StalkOffset(int form) => right*(.0025f*(form-Largest));
        internal static readonly Vector3 Heart=new(.066f,.066f,0);
        internal const double FirstHour=22.3;
        internal static bool Cracked(FloraTread tread,double x,double z,uint site) =>
            FloraHarm.Cracked(tread.Look(OceanWorld.Ochre,OceanWorld.Seed(OceanWorld.Ochre),x,z,0),site+7);
        internal static bool Blooms(uint site,int evening,bool rain) => rain ||
            Min(49,(int)(OceanWorld.Hash(site+8)*50))==(evening%50+50)%50;
        internal static Quaternion Turn(uint site,Vector3 normal) =>
            Quaternion.FromToRotation(up,normal)*Quaternion.AngleAxis(360*OceanWorld.Hash(site+3),up);

        // The shade around a skirt ends here, in widths of the skirt.
        internal const float Hem=1.4f;

        // Rock is the material of the ground, which covers the skirt.
        internal static Material Paint(Material rock,out Texture2D quartz)
        {
            var plant=new Material(Resources.Load<Shader>("FloraPanewort")) {enableInstancing=true};
            foreach(var map in new[]{"_BaseMap","_Micro"}) plant.SetTexture(map,rock.GetTexture(map));
            quartz=Grains();
            plant.SetTexture("_Quartz",quartz);
            plant.SetTexture("_Ice",Resources.Load<Texture2D>("VisorFrost"));
            return plant;
        }

        // The camera primes depth, so an opaque edge can only be cut. This copy
        // draws the second submesh of a skirt after the ground, without depth.
        internal static Material Edge(Material plant)
        {
            var edge=new Material(plant) {name="Panewort edge",renderQueue=(int)RenderQueue.Transparent-100};
            edge.SetFloat("_Edge",1);
            edge.SetFloat("_Behind",(float)BlendMode.OneMinusSrcAlpha);
            edge.SetFloat("_Solid",0);
            edge.SetShaderPassEnabled("DepthNormalsOnly",false);
            edge.SetShaderPassEnabled("ShadowCaster",false);
            return edge;
        }

        internal static Vector2 State(float ground) =>
            new Vector2(SmoothStep(0,1,InverseLerp(46,44,ground)),SmoothStep(0,1,InverseLerp(0,-1,ground)));

        internal static float Opening(double hours) =>
            SmoothStep(0,1,3*Min((float)hours-(float)FirstHour,31-(float)hours));

        // A repeating 64 mm patch of cemented grains. RG stores facet tilt,
        // B the resin seams, A the colour variation. Mips average distant grains.
        internal static Texture2D Grains()
        {
            const int size=512,cell=32;
            var seeds=new Vector2[256];
            for(uint i=0;i<256;i++) seeds[i]=new Vector2(OceanWorld.Hash(i*5),OceanWorld.Hash(i*5+1));
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                // Whole waves keep the patch seamless and break the straight seams.
                float u=x*(2*PI/size),v=y*(2*PI/size);
                float gx=(float)x/cell+.13f*Sin(11*v+2*Sin(3*u))+.05f*Sin(29*v+5*u);
                float gy=(float)y/cell+.13f*Sin(13*u+2*Sin(2*v))+.05f*Sin(31*u-7*v);
                int left=FloorToInt(gx),low=FloorToInt(gy);
                float first=10,second=10;
                Vector2 near=default,next=default;
                int id=0;
                for(int j=low-1;j<=low+1;j++)
                for(int i=left-1;i<=left+1;i++)
                {
                    int k=(i&15)+16*(j&15);
                    var d=new Vector2(i+seeds[k].x-gx,j+seeds[k].y-gy);
                    float square=d.sqrMagnitude;
                    if(square<first) { second=first; next=near; first=square; near=d; id=k; }
                    else if(square<second) { second=square; next=d; }
                }
                // Distance to the seam in grains. The grain rounds off toward it.
                float seam=(second-first)/(2*Max(.05f,(next-near).magnitude));
                float round=1-SmoothStep(0,1,seam/.16f);
                var lean=near.normalized*(.3f*round);
                uint seed=(uint)id*5;
                pixels[y*size+x]=new Color(Clamp01(OceanWorld.Hash(seed+2)-lean.x),Clamp01(OceanWorld.Hash(seed+3)-lean.y),
                    SmoothStep(0,1,seam/.22f),OceanWorld.Hash(seed+4)*(1-.5f*round));
            }
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,true,true) { name="Panewort quartz" };
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return texture;
        }
    }
}
