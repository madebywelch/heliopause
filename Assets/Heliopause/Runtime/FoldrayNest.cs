using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The home of six Foldrays: a slab over three stones, a cup of dry blades below it
    // and a row of hollows at the lip, one for each pearl. In metres, z points out of
    // the mouth and the ground lies at zero.
    internal sealed class FoldrayNest : IDisposable
    {
        internal const int Hollows=10;
        // 25 mg of fat in its skin.
        internal const float Pearl=.0021f;
        internal const float Floor=.0098f; // Where the row lies and its keepers stand
        internal static readonly Vector3 Lip=new(.030f,.0072f,.064f);

        const float Stone=0,Straw=1,White=2;
        readonly Mesh home,pearl;
        readonly Material skin;
        readonly Matrix4x4[] places=new Matrix4x4[Hollows+1];

        // The row bends around the front of the cup.
        internal static Vector3 Hollow(int i)
        {
            float x=(i-.5f*(Hollows-1))*.0062f;
            return new Vector3(x,Floor+Pearl,.024f-9*x*x);
        }

        // Where each of the six sleeps, how it is turned and how it leans on the others.
        // Folded it is 11 mm wide: three side by side, two in the hollows between them, one behind.
        internal static (Vector3 at,Quaternion turn) Bed(int i) => i switch {
            0=>(new(-.0098f,.0050f,-.033f),Quaternion.Euler(0,9,-6)),
            1=>(new(.0102f,.0050f,-.035f),Quaternion.Euler(0,-10,6)),
            2=>(new(.0004f,.0050f,-.028f),Quaternion.Euler(0,3,0)),
            3=>(new(-.0052f,.0098f,-.050f),Quaternion.Euler(7,7,-4)),
            4=>(new(.0056f,.0100f,-.052f),Quaternion.Euler(7,-8,5)),
            _=>(new(.0005f,.0120f,-.066f),Quaternion.Euler(8,-3,2))
        };

        // Rock is the material of the ground, see Weather.Rock.
        internal FoldrayNest(Material rock)
        {
            skin=new Material(Resources.Load<Shader>("FoldrayNest")) { hideFlags=HideFlags.HideAndDontSave,enableInstancing=true };
            foreach(var map in new[]{"_BaseMap","_Micro"}) skin.SetTexture(map,rock.GetTexture(map));
            var s=new Shape();
            s.Rock(new(.004f,.083f,-.062f),new(.172f,.030f,.140f),Quaternion.Euler(-7,8,3),3,96,56);
            s.Rock(new(-.132f,.016f,-.050f),new(.046f,.048f,.098f),Quaternion.Euler(2,10,-6),11,48,28);
            s.Rock(new(.134f,.014f,-.058f),new(.044f,.049f,.090f),Quaternion.Euler(-3,-14,5),17,48,28);
            s.Rock(new(.006f,.016f,-.172f),new(.125f,.050f,.040f),Quaternion.Euler(0,4,0),23,48,28);
            s.Rock(new(.010f,-.008f,.054f),new(.094f,.015f,.036f),Quaternion.Euler(1,-3,1),31,56,28,.3f);
            s.Cup();
            home=s.Finish("Foldray nest");
            var p=new Shape();
            p.Ball(Pearl);
            pearl=p.Finish("Foldray pearl");
        }

        // Full hollows from the left. One more pearl may be on its way.
        internal void Draw(Matrix4x4 at,int full,Vector3? rolled=null,Quaternion turn=default)
        {
            var draw=new RenderParams(skin) { layer=Sightlines.Landscape,receiveShadows=true,shadowCastingMode=ShadowCastingMode.On,lightProbeUsage=LightProbeUsage.Off };
            Graphics.RenderMesh(draw,home,0,at);
            int n=0;
            for(int i=0;i<Min(full,Hollows);i++) places[n++]=at*Matrix4x4.Translate(Hollow(i));
            if(rolled is {} p) places[n++]=at*Matrix4x4.TRS(p,turn,Vector3.one);
            if(n>0) Graphics.RenderMeshInstanced(draw,pearl,0,places,n);
        }

        public void Dispose() { Object.Destroy(home); Object.Destroy(pearl); Object.Destroy(skin); }

        sealed class Shape
        {
            readonly List<Vector3> points=new(),normals=new();
            readonly List<Color> colours=new();  // Linear, alpha is how open to the sky
            readonly List<Vector2> kinds=new();
            readonly List<int> faces=new();
            readonly System.Random random=new(29);
            float Any(float a,float b) => Lerp(a,b,(float)random.NextDouble());

            int Point(Vector3 p,Vector3 n,Color c,float kind,float gloss=0)
            {
                points.Add(p); normals.Add(n.normalized); colours.Add(c); kinds.Add(new(kind,gloss));
                return points.Count-1;
            }

            static float Noise(Vector3 p) =>
                (PerlinNoise(p.x+31.7f,p.y+11.3f)+PerlinNoise(p.y+71.1f,p.z+5.9f)+PerlinNoise(p.z+17.3f,p.x+43.9f))/1.5f-1;

            // A block with worn edges.
            internal void Rock(Vector3 middle,Vector3 half,Quaternion turn,int seed,int around,int rings,float worn=1)
            {
                var salt=new Vector3(seed*1.37f,seed*.71f,seed*2.13f);
                Vector3 At(float a,float b)
                {
                    var d=new Vector3(Cos(a)*Sin(b),Cos(b),Sin(a)*Sin(b));
                    float r=Pow(Pow(Abs(d.x),3.4f)+Pow(Abs(d.y),3.4f)+Pow(Abs(d.z),3.4f),-1/3.4f);
                    var p=Vector3.Scale(d*r,half);
                    // Beds of the rock show as steps along the sides.
                    float bed=p.y/.013f+1.3f*Noise(p*9+salt),step=Abs(bed-Round(bed));
                    float rough=.010f*Noise(p*16+salt)+.0060f*Noise(p*41+salt)+.0022f*Noise(p*105+salt)+.0010f*Noise(p*260+salt)
                        -.0020f*(1-d.y*d.y)*Exp(-step*step/.008f);
                    return middle+turn*(p+d*(rough*worn));
                }
                int first=points.Count;
                for(int j=0;j<=rings;j++)
                for(int i=0;i<around;i++)
                {
                    float a=2*PI*i/around,b=PI*j/rings,e=.012f;
                    var p=At(a,b);
                    float c=Clamp(b,.02f,PI-.02f);
                    // Unity makes a vector this short zero when it is normalized.
                    var n=1e4f*Vector3.Cross(At(a,c+e)-At(a,c-e),At(a+e,c)-At(a-e,c));
                    if(Vector3.Dot(n,p-middle)<0) n=-n;
                    Point(p,n,new Color(1,1,1,Under(p,n.normalized)),Stone);
                }
                for(int j=0;j<rings;j++)
                for(int i=0;i<around;i++)
                {
                    int a=first+j*around+i,b=first+j*around+(i+1)%around;
                    Face(a,b,a+around); Face(b,b+around,a+around);
                }
            }

            // Wound so that the front lies on the side of the normals.
            void Face(int a,int b,int c)
            {
                if(Vector3.Dot(Vector3.Cross(points[b]-points[a],points[c]-points[a]),normals[a]+normals[b]+normals[c])<0) (b,c)=(c,b);
                faces.Add(a); faces.Add(b); faces.Add(c);
            }

            // How much sky reaches a place. The hall behind the lip is dark.
            static float Under(Vector3 p,Vector3 n)
            {
                bool inside=Abs(p.x)<.13f && p.y<.075f && p.z<.075f && p.z>-.16f;
                float deep=inside?SmoothStep(0,1,InverseLerp(.055f,-.13f,p.z)):0;
                return Lerp(1,.45f,deep)*Lerp(.62f,1,InverseLerp(-.9f,.2f,n.y));
            }

            // Dry blades laid round and round, the ends sticking out at the front.
            internal void Cup()
            {
                Color pale=new(.50f,.37f,.19f),brown=new(.20f,.125f,.06f);
                for(int k=0;k<330;k++)
                {
                    float level=Pow((float)random.NextDouble(),.8f),start=Any(0,2*PI),sweep=Any(.5f,1.5f)*(random.Next(2)*2-1);
                    float wide=Lerp(.052f,.088f,level),deep=Lerp(.040f,.066f,level),lift=.003f+.017f*level*level,wild=Any(0,1)<.16f?1:0;
                    float girth=Any(.0006f,.0013f),phase=Any(0,6),bow=Any(-.004f,.004f);
                    var colour=Color.Lerp(brown,pale,Any(0,1));
                    Vector3 Line(float t)
                    {
                        float a=start+sweep*t,front=Max(0,Sin(a)),loose=wild*t*t;
                        var p=new Vector3(Cos(a)*(wide+.010f*loose),lift*(1-.55f*front)+bow*Sin(PI*t)+.0012f*Sin(9*t+phase)+.016f*loose,
                            -.044f+Sin(a)*(deep+.014f*loose));
                        p.y=Max(p.y,.0012f);
                        return p;
                    }
                    const int steps=9;
                    int last=0;
                    for(int i=0;i<=steps;i++)
                    {
                        float t=i/(float)steps;
                        var p=Line(t);
                        var way=(Line(t+.03f)-Line(t-.03f)).normalized;
                        var side=Vector3.Cross(way,Vector3.up).normalized;
                        var n=Vector3.Cross(side,way);
                        if(n.y<0) n=-n;
                        float w=girth*(1-.85f*t*t);
                        var c=colour*Lerp(.8f,1.15f,t);
                        c.a=Under(p,n)*Lerp(.45f,1,level);
                        int a=Point(p-side*w,n-side*.8f,c,Straw),m=Point(p+n*(.5f*w),n,c,Straw),b=Point(p+side*w,n+side*.8f,c,Straw);
                        if(i>0) { Face(last,last+1,a); Face(last+1,m,a); Face(last+1,last+2,m); Face(last+2,b,m); }
                        last=a;
                    }
                }
                // Felted bottom.
                int middle=Point(new(0,.0025f,-.044f),Vector3.up,new Color(.17f,.115f,.06f,.32f),Straw);
                for(int i=0;i<=28;i++)
                {
                    float a=2*PI*i/28;
                    var p=new Vector3(.068f*Cos(a),.0045f,-.044f+.052f*Sin(a));
                    Point(p,Vector3.up,new Color(.20f,.135f,.07f,Under(p,Vector3.up)*.7f),Straw);
                    if(i>0) Face(middle,middle+i,middle+i+1);
                }
            }

            internal void Ball(float radius)
            {
                const int around=20,rings=12;
                for(int j=0;j<=rings;j++)
                for(int i=0;i<around;i++)
                {
                    float a=2*PI*i/around,b=PI*j/rings;
                    var d=new Vector3(Cos(a)*Sin(b),Cos(b),Sin(a)*Sin(b));
                    float tone=1-.05f*PerlinNoise(d.x*2+5,d.z*2+d.y+5);
                    Point(d*(radius*(1+.03f*d.z*d.x)),d,new Color(.86f*tone,.82f*tone,.74f*tone,Lerp(.55f,1,.5f+.5f*d.y)),White,1);
                    if(j==0) continue;
                    int k=points.Count-1,left=k-i+(i+around-1)%around;
                    if(i==0) continue;
                    Face(left-around,k-around,k); Face(left-around,k,left);
                    if(i==around-1) { int o=k-around+1; Face(k-around,o-around,o); Face(k-around,o,k); }
                }
            }

            internal Mesh Finish(string name)
            {
                var mesh=new Mesh { name=name,hideFlags=HideFlags.HideAndDontSave,indexFormat=IndexFormat.UInt32 };
                mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetColors(colours); mesh.SetUVs(0,kinds);
                mesh.SetTriangles(faces,0);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
