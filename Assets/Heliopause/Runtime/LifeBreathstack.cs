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
        readonly Material blue=TrikeHose.Finish("Breathstack creases",new Color(.47f,.71f,.82f),0,.8f);
        readonly List<MeshCollider> walls=new();

        void Stacks(Vector3 eye,bool draw)
        {
            int used=0;
            foreach(var lake in lakes)
            foreach(var m in lake.Mouths)
            {
                if(!m.Tower) continue;
                var root=Root(m.East,m.North,m.Height);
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
                int lod=distance<60?0:distance<420?1:2;
                // Keep a narrow shaft from falling between pixels near the far clip.
                float span=Max(1,distance/3200);
                var at=Matrix4x4.TRS(root,pose,new Vector3(span,1,span));
                var look=new RenderParams(crystal) { layer=Sightlines.Landscape,receiveShadows=true,
                    shadowCastingMode=lod==2?ShadowCastingMode.Off:ShadowCastingMode.On };
                var shape=Shape(lod);
                Graphics.RenderMesh(look,shape,0,at);
                if(lod==2) continue;
                look.material=blue;
                Graphics.RenderMesh(look,shape,1,at);
            }
            for(int i=used;i<walls.Count;i++) walls[i].enabled=false;
        }

        void DisposeStacks()
        {
            foreach(var wall in walls) Object.Destroy(wall.gameObject);
            foreach(var mesh in stacks) if(mesh) Object.Destroy(mesh);
            Object.Destroy(blue);
        }

        // Fold three scales of noise over the same leaning centreline at every
        // distance. Only the two closer meshes need an inner wall and a doorway.
        static Mesh Stack(int form,int lod)
        {
            int sides=lod==0?32:lod==1?16:8, rows=lod==0?92:lod==1?38:15;
            bool hollow=lod!=2;
            float high=6+1.92f*form,phase=1.73f*form,lean=.08f*high*Cos(phase);
            int shell=sides*(rows+1);
            var points=new Vector3[hollow?2*shell:shell];
            var folds=new float[shell];
            var snow=new List<int>();
            var creases=new List<int>();
            for(int j=0;j<=rows;j++)
            {
                // The first two courses extend below the snow and up to the lintel.
                float y=j==0?-.65f:j==1?0:Lerp(.65f,high,(j-2f)/(rows-2));
                float h=Max(0,y)/high, free=SmoothStep(0,1,InverseLerp(.65f,1.6f,y));
                var axis=free*new Vector3(lean*h+.21f*Sin(9*h+phase),0,.09f*high*h*Sin(phase));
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
                    folds[k]=Min(large,small+.028f);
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
                bool crease=hollow && folds[a]+folds[b]+folds[c]+folds[d]<.22f;
                Quad(crease?creases:snow,a,b,c,d);
                if(hollow) Quad(snow,a+shell,d+shell,c+shell,b+shell);
            }
            var mesh=new Mesh { name="Breathstack",vertices=points,subMeshCount=hollow?2:1 };
            mesh.SetTriangles(snow,0);
            if(hollow) mesh.SetTriangles(creases,1);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
