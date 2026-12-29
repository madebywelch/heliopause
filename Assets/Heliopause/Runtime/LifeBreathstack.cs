using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    internal sealed partial class LifeFrost
    {
        internal const float Horizon=7200;
        const int Towers=6;
        readonly Mesh[,] stacks=new Mesh[Towers,3];
        readonly Material stackIce=StackIce();
        readonly Material distantIce=new(Resources.Load<Shader>("LifeStackIce"));

        // Sample between the two texel centres so a fold can fade across a face.
        static Material StackIce()
        {
            var ramp=new Texture2D(2,1,TextureFormat.RGBA32,false) { name="Breathstack ice",wrapMode=TextureWrapMode.Clamp };
            ramp.SetPixel(0,0,new Color(.90f,.95f,1));
            ramp.SetPixel(1,0,new Color(.60f,.77f,.86f));
            ramp.Apply(false,true);
            var ice=TrikeHose.Finish("Breathstack",Color.white,0,.4f);
            ice.SetTexture("_BaseMap",ramp);
            return ice;
        }
        readonly List<MeshCollider> walls=new();

        // Root is flat. A tower 7 km off would float 22 m over its lake and stand
        // hundreds of metres beside it, so follow the vertex of Highland.shader.
        Vector3 Afar(double e,double n,float y,Vector3 eye)
        {
            float R=(float)OceanWorld.Radius,here=(float)(east/OceanWorld.Radius);
            float dx=(float)(e-east),dz=(float)ImpactField.Wrap(LifeLake.Home,n-north);
            var level=game.Rotation*eye;
            float away=Sqrt((dx-level.x)*(dx-level.x)+(dz-level.z)*(dz-level.z));
            if(!OceanWorld.Highland(OceanWorld.World))
            {
                // RegionalTerrain counts a degree of longitude in full and drops by a
                // parabola round the eye. Past 2944 m its triangles are 128 m wide.
                float x=dx-level.x,z=dz-level.z,reach=Max(Abs(x),Abs(z));
                if(reach>400)
                {
                    int step=reach<640?16:reach<1408?32:reach<2944?64:128;
                    y+=Facet(e,n,step,Min(64,(reach+128)/48))-OceanWorld.IntactHeight(e,n);
                }
                return turn*new Vector3(dx,y-height-(x*x+z*z)/(2*R),dz);
            }
            // Distant land is drawn smoother, as FaunaStage.Ring reads it for the herds.
            float blur=(Max(Abs(dx-level.x),Abs(dz-level.z))-320)/78;
            if(blur>0) y+=OceanWorld.IntactHeight(e,n,blur)-OceanWorld.IntactHeight(e,n);
            float a=dx/R,b=dz/R,half=Sin(a/2),side=Sin(b/2),fall=2*side*side;
            float lat=Cos(here)*Cos(a)-Sin(here)*Sin(a);
            float along=Lerp(1,lat,SmoothStep(0,1,InverseLerp(380,3200,away)))*Sin(b);
            return turn*((R+y)*new Vector3(Sin(a)+lat*Sin(here)*fall,-2*half*half-lat*Cos(here)*fall,along)+Vector3.up*(y-height));
        }

        // The drawn triangle over a place, on the diagonal of the regional grid.
        static float Facet(double e,double n,int step,float blur)
        {
            double x=System.Math.Floor(e/step)*step,z=System.Math.Floor(n/step)*step;
            float u=(float)((e-x)/step),v=(float)((n-z)/step);
            float right=OceanWorld.IntactHeight(x+step,z,blur),top=OceanWorld.IntactHeight(x,z+step,blur);
            float corner=u+v<=1?OceanWorld.IntactHeight(x,z,blur):OceanWorld.IntactHeight(x+step,z+step,blur);
            return u+v<=1?corner*(1-u-v)+right*u+top*v:corner*(u+v-1)+top*(1-u)+right*(1-v);
        }

        void Stacks(Vector3 eye,bool draw)
        {
            int used=0;
            foreach(var lake in lakes)
            foreach(var m in lake.Mouths)
            {
                if(!m.Tower) continue;
                var root=Afar(m.East,m.North,m.Height,eye);
                float distance=(root-eye).magnitude;
                if(distance>Horizon || Homes.Inside(LifeLake.Home,m.East,m.North,2)>0) continue;
                if(distance<Seen && OceanWorld.TryFloor(m.East,m.North,out float floor) && Abs(floor-m.Height)>.18f) continue;
                int form=(int)(m.Seed%Towers);
                // The doorway faces into the lake, across the crack.
                var pose=turn*Quaternion.LookRotation(new Vector3(-m.Along.y,0,m.Along.x));
                Mesh Shape(int level)
                {
                    if(!stacks[form,level]) stacks[form,level]=Stack(form,level);
                    return stacks[form,level];
                }
                if(distance<55 || root.sqrMagnitude<55*55)
                {
                    if(used==walls.Count) walls.Add(new GameObject("Breathstack").AddComponent<MeshCollider>());
                    var wall=walls[used++];
                    wall.transform.SetPositionAndRotation(root,pose);
                    var mesh=Shape(1);
                    if(wall.sharedMesh!=mesh) wall.sharedMesh=mesh;
                    wall.enabled=true;
                }
                if(!draw) continue;
                var tide=lake.Tide(BinarySystem.Time);
                if(tide.Out(m.Set))
                {
                    float high=StackHeight(form),flow=tide.Draught;
                    var lip=root+pose*(StackAxis(form,high,1)+Vector3.up*high);
                    fog.Draw(lip,turn,flow,0,m.Index,BinarySystem.Time,new Vector3(6+4*flow,Sqrt(flow),0));
                }
                else if(distance<60) DrawIn(m,root,tide.Draught);
                int lod=distance<60?0:distance<420?1:2;
                // Keep a narrow shaft from falling between pixels near the far clip.
                float span=Max(1,distance/3200);
                var at=Matrix4x4.TRS(root,pose,new Vector3(span,1,span));
                var look=new RenderParams(lod==2?distantIce:stackIce) { layer=Sightlines.Landscape,receiveShadows=true,
                    shadowCastingMode=lod==2?ShadowCastingMode.Off:ShadowCastingMode.On };
                var shape=Shape(lod);
                Graphics.RenderMesh(look,shape,0,at);
            }
            for(int i=used;i<walls.Count;i++) walls[i].enabled=false;
        }

        void DisposeStacks()
        {
            foreach(var wall in walls) if(wall) Object.Destroy(wall.gameObject);
            foreach(var mesh in stacks) if(mesh) Object.Destroy(mesh);
            if(stackIce) Object.Destroy(stackIce.GetTexture("_BaseMap"));
            Object.Destroy(stackIce);
            Object.Destroy(distantIce);
        }

        static float StackHeight(int form) => 6+1.92f*form;

        static Vector3 StackAxis(int form,float high,float h)
        {
            float phase=1.73f*form;
            return new Vector3(.08f*high*Cos(phase)*h+.21f*Sin(9*h+phase),0,.09f*high*h*Sin(phase));
        }

        // Fold three scales of noise over the same leaning centreline at every
        // distance. Only the two closer meshes need an inner wall and a doorway.
        static Mesh Stack(int form,int lod)
        {
            int sides=lod==0?32:lod==1?16:8, rows=lod==0?92:lod==1?38:15;
            bool hollow=lod!=2;
            float high=StackHeight(form),phase=1.73f*form;
            int shell=sides*(rows+1);
            var points=new Vector3[hollow?2*shell:shell];
            var uv=hollow?new Vector2[points.Length]:null;
            var snow=new List<int>();
            for(int j=0;j<=rows;j++)
            {
                // The first two courses extend below the snow and up to the lintel.
                float y=j==0?-.65f:j==1?0:Lerp(.65f,high,(j-2f)/(rows-2));
                float h=Max(0,y)/high, free=SmoothStep(0,1,InverseLerp(.65f,1.6f,y));
                var axis=free*StackAxis(form,high,h);
                float crown=SmoothStep(0,1,InverseLerp(.83f,1,h));
                for(int i=0;i<sides;i++)
                {
                    float a=2*PI*i/sides,x=Sin(a),z=Cos(a);
                    var p=new Vector3(x+phase,Max(0,y)*.63f,z);
                    float Fold(float scale) => Abs(OceanWorld.Noise(p*scale)-.5f);
                    float large=Fold(1.3f),small=Fold(2.9f),fine=Fold(6.7f);
                    float course=Repeat(y/1.42f+.17f*Sin(3*a+phase+y*.7f),1);
                    float shelf=course*course*course*(1-SmoothStep(0,1,InverseLerp(.84f,1,course)));
                    float lobe=.88f*large+.46f*small+.18f*fine-.23f+.32f*shelf;
                    float waist=1.02f-.31f*h+.16f*Sin(10*h+phase);
                    float radius=Lerp(1.73f+.46f*lobe,waist+lobe,Clamp01(Max(0,y)/1.9f));
                    radius=Lerp(radius,.61f+.35f*lobe,crown);
                    float top=y+crown*(.26f*Sin(5*a+phase)+.35f*(fine-.25f));
                    int k=j*sides+i;
                    if(hollow)
                    {
                        float depth=.7f*Clamp01(1-6*large)+.5f*Clamp01(1-7*small);
                        uv[k].x=SmoothStep(0,1,InverseLerp(.1f,.8f,depth));
                        uv[k+shell].x=1;
                    }
                    for(int side=0;side<(hollow?2:1);side++)
                    {
                        float r=Max(.19f,radius-side*.4f);
                        var v=axis+new Vector3(x*r,top,z*r);
                        if(hollow && (i==1 || i==sides-1)) v.x=Lerp(i==1?.3f:-.3f,v.x,free);
                        points[k+side*shell]=v;
                    }
                }
            }
            static void Quad(List<int> faces,int a,int b,int c,int d)
            {
                faces.Add(a); faces.Add(b); faces.Add(c);
                faces.Add(c); faces.Add(d); faces.Add(a);
            }
            for(int j=0;j<=rows;j++)
            for(int i=0;i<sides;i++)
            {
                int a=j*sides+i,b=j*sides+(i+1)%sides,c=b+sides,d=a+sides;
                if(j==rows)
                {
                    if(hollow) Quad(snow,a,b,b+shell,a+shell);
                    continue;
                }
                if(hollow && j<2 && (i==0 || i==sides-1))
                {
                    if(i==0) Quad(snow,b,c,c+shell,b+shell);
                    else Quad(snow,a,a+shell,d+shell,d);
                    if(j==1) Quad(snow,d,d+shell,c+shell,c);
                    continue;
                }
                Quad(snow,a,b,c,d);
                if(hollow) Quad(snow,a+shell,d+shell,c+shell,b+shell);
            }
            var mesh=new Mesh { name="Breathstack",vertices=points };
            mesh.SetTriangles(snow,0);
            mesh.RecalculateNormals();
            if(hollow)
            {
                var normals=mesh.normals;
                for(int k=0;k<uv.Length;k++)
                {
                    float cover=SmoothStep(0,1,InverseLerp(.1f,.6f,normals[k].y));
                    uv[k]=new Vector2(.25f+.5f*uv[k].x*(1-cover),.5f);
                }
                mesh.uv=uv;
            }
            return mesh;
        }
    }
}
