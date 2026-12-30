using System.Collections.Generic;
using RootSite=System.ValueTuple<int,int,int>;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed class FeedingStone : System.IDisposable
    {
        internal const float Top=.062f;
        const int Capacity=4;
        readonly Mesh slab,half;
        readonly Material skin;
        readonly Matrix4x4[] pieces=new Matrix4x4[2*Capacity];

        // The wind clears loose halves in a minute. Trips are ordered by departure.
        // Read only meals so a burial or recovery can never leave a shell here.
        internal static int Husks(KeepnutCrop crop,RootSite source,double now)
        {
            var meals=crop.eaten;
            int lo=0,hi=meals.Count;
            while(lo<hi)
            {
                int mid=(lo+hi)/2;
                if(meals[mid].when+PocketbillFood.Split<=now) lo=mid+1;
                else hi=mid;
            }
            int n=0;
            while(n<Capacity && lo>0 && meals[lo-1].when+PocketbillFood.Split>now-60)
                if(meals[--lo].source==source) n++;
            return n;
        }

        internal FeedingStone(Material rock)
        {
            skin=new Material(Resources.Load<Shader>("FoldrayNest")) {hideFlags=HideFlags.HideAndDontSave,enableInstancing=true};
            foreach(var map in new[]{"_BaseMap","_Micro"}) skin.SetTexture(map,rock.GetTexture(map));
            slab=Form(true);
            half=Form(false);
        }

        internal void Draw(Matrix4x4 at,KeepnutCrop crop,RootSite source,double now)
        {
            var draw=new RenderParams(skin) {layer=Sightlines.Landscape,receiveShadows=true,
                shadowCastingMode=ShadowCastingMode.On,lightProbeUsage=LightProbeUsage.Off};
            Graphics.RenderMesh(draw,slab,0,at);
            int n=Husks(crop,source,now);
            for(int i=0;i<n;i++)
            {
                (float x,float z,float yaw)=i switch {
                    0=>(-.078f,.023f,53f), 1=>(.056f,-.042f,-38f),
                    2=>(.083f,.031f,32f), _=>(-.064f,-.041f,-16f)
                };
                var centre=at*Matrix4x4.TRS(new(x,Top,z),Quaternion.Euler(0,yaw,0),Vector3.one);
                pieces[2*i]=centre*Matrix4x4.TRS(new(-.025f,0,0),Quaternion.Euler(0,13*i,14),Vector3.one);
                bool down=i==1 || i==3;
                pieces[2*i+1]=centre*Matrix4x4.TRS(new(.025f,down?.017f:0,.009f),
                    Quaternion.Euler(0,123+21*i,down?180:-22),Vector3.one);
            }
            if(n>0) Graphics.RenderMeshInstanced(draw,half,0,pieces,2*n);
        }

        // Trace the outside from below, then turn back over the torn rim to
        // the pale lining. The shader uses UV.x for stone (0) or dry fibre (1).
        static Mesh Form(bool stone)
        {
            const int sides=32;
            var points=new List<Vector3>();
            var colours=new List<Color>();
            var kinds=new List<Vector2>();
            var faces=new List<int>();
            void Ring(float radius,float height,Color colour,float tear=0)
            {
                int start=points.Count;
                for(int i=0;i<sides;i++)
                {
                    float a=2*PI*i/sides;
                    float grain=Sin(7*a)+.6f*Cos(13*a);
                    float r=radius*(stone?1+.064f*Sin(3*a)+.04f*grain:.98f+.035f*grain);
                    points.Add(new(r*Cos(a),height+tear*grain,r*Sin(a)*(stone?.78f:1.24f)));
                    var tint=colour*(1+.13f*grain);
                    tint.a=colour.a;
                    colours.Add(tint);
                    kinds.Add(stone?Vector2.zero:Vector2.right);
                    if(start==0) continue;
                    int j=start+i,k=start+(i+1)%sides;
                    faces.AddRange(new[]{j-sides,j,k,k,k-sides,j-sides});
                }
            }
            if(stone)
            {
                Ring(.143f,-.05f,Color.white);
                Ring(.181f,.015f,Color.white,.006f);
                Ring(.166f,.044f,Color.white,.005f);
                Ring(.141f,Top,Color.white);
                Ring(0,Top,Color.white);
            }
            else
            {
                Color rind=new(.26f,.106f,.025f),inside=new(.61f,.325f,.105f);
                Ring(0,0,rind);
                Ring(.008f,.002f,rind);
                Ring(.014f,.007f,rind);
                Ring(.017f,.016f,rind,.0022f);
                Ring(.015f,.016f,new(.91f,.65f,.29f),.0022f);
                Ring(.012f,.009f,inside);
                Ring(.007f,.005f,new(.36f,.15f,.045f,.68f));
                Ring(0,.004f,new(.24f,.08f,.02f,.48f));
            }
            var mesh=new Mesh {name=stone?"Feeding stone":"Split Keepnut",hideFlags=HideFlags.HideAndDontSave};
            mesh.SetVertices(points);
            mesh.SetColors(colours);
            mesh.SetUVs(0,kinds);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateNormals();
            return mesh;
        }

        public void Dispose() { Object.Destroy(slab); Object.Destroy(half); Object.Destroy(skin); }
    }
}
