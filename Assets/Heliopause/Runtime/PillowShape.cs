using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using static Heliopause.FreightCase;

namespace Heliopause
{
    // One shared drawing for a tank on the ground, on the hooks or in flight.
    // The deck datum is the centre of a full tank. Emptying it leaves the bottom
    // on the ground and brings the weld, coupling and lifting eyes down with it.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class PillowShape
    {
        const float X=.825f,Z=1.405f,H=Pillow.Above,Weld=.015f;
        const float FlatX=.63f,FlatZ=1.17f;
        const float EyeX=.695f,EyeZ=1.162f,Seat=.104f,Crown=.047f;
        static Mesh bladder,loops,port;
        static int[] hardware;
        static MaterialPropertyBlock cloth,web,brine;

        static float Scale(int kind,int grams)
        {
            int full=Pillow.Capacity(kind);
            // The empty bag still has to wrap the rigid ferrule.
            return Lerp(.41f,1,full>0 ? Clamp01(grams/(float)full) : 0);
        }

        internal static Vector3 Grip(int sx,int sz,int kind,int grams) =>
            new(sx*EyeX,(H+Seat)*Scale(kind,grams)-H+Crown,sz*EyeZ);

        internal static Vector3 Port(int kind,int grams) => new(-.838f,H*(Scale(kind,grams)-1),0);

        static float Fade(float distance,float from,float to) => 1-SmoothStep(0,1,InverseLerp(from,to,distance));
        // A recess in the port weld keeps the coupling within the stowage width.
        static float Shoulder(float x,float z) => X-FlatX-(x<0 ? .083f*Fade(Abs(z),.071f,.20f) : 0);

        static float Skin(float x,float z,bool top)
        {
            float u=Max(0,Abs(x)-FlatX)/Shoulder(x,z), v=Max(0,Abs(z)-FlatZ)/(Z-FlatZ);
            float rise=Sqrt(Max(0,1-u*u-v*v));
            // Pressure rounds the spans between the four cross straps and the
            // two fore-and-aft straps. Each has a 48 mm bearing surface.
            float row=Min(Abs(Abs(z)-.3f),Abs(Abs(z)-.9f));
            float band=Fade(Min(row,Abs(Abs(x)-.42f)),.023f,.066f);
            float fold=(1-rise)*(.0025f*Sin(48*x+26*z)+.0018f*Sin(53*z-17*x));
            float h=.004f+rise*(H-.004f-.006f*band-.003f*(x*x+z*z*.5f)+fold);
            if(!top) return -h;
            // Flat lands under the bonded doublers spread the lift into the cloth.
            float seat=Fade(Abs(Abs(x)-EyeX),.051f,.098f)*Fade(Abs(Abs(z)-EyeZ),.123f,.17f);
            return Lerp(h,Seat,seat);
        }

        // t traverses the lower skin from one weld to the other. Give the
        // curved shoulders half the samples, even on the much longer axis.
        internal static Vector2 Contact(bool along,float offset,float t,int kind,int grams)
        {
            float flat=along ? FlatZ : FlatX;
            float radius=along ? Z-FlatZ : Shoulder(t,offset);
            float f=Min(1,Abs(t))*2;
            float s=Sign(t)*(flat*Min(f,1)+radius*Sin(Max(0,f-1)*PI*.5f));
            float h=along ? Skin(offset,s,false) : Skin(s,offset,false);
            if(f>=2) { s+=Sign(t)*Weld; h=-.003f; }
            return new(s,(H+h)*Scale(kind,grams)-H);
        }

        // The two cut sheets share a rolled, heat-sealed perimeter. Keep the
        // summit and the bottom continuous across the four corner quadrants.
        sealed class Sheets
        {
            readonly List<Vector3> points=new();
            readonly List<int> fabric=new(),edge=new();

            static void Quad(List<int> f,int a,int b,int c,int d)
            {
                f.Add(a); f.Add(b); f.Add(c);
                f.Add(a); f.Add(c); f.Add(d);
            }

            void Join(List<int> f,int[] a,int[] b)
            {
                for(int i=0,j=a.Length-1;i<a.Length;j=i++) Quad(f,a[j],a[i],b[i],b[j]);
            }

            int[] Sheet(bool top)
            {
                // The square-to-disc map rounds the four corners while retaining
                // straight bearing lines under each strap. Core pitch is 30 mm.
                const int end=10,nx=42+2*end,nz=78+2*end;
                int start=points.Count;
                for(int j=0;j<=nz;j++)
                for(int i=0;i<=nx;i++)
                {
                    int a=i-nx/2,b=j-nz/2;
                    float u=Sin(Max(0,Abs(a)-21)*(PI*.5f/end));
                    float v=Sin(Max(0,Abs(b)-39)*(PI*.5f/end));
                    float z=Clamp(b*.03f,-FlatZ,FlatZ)+Sign(b)*(Z-FlatZ)*v*Sqrt(1-u*u*.5f);
                    float x=Clamp(a*.03f,-FlatX,FlatX)+Sign(a)*Shoulder(a,z)*u*Sqrt(1-v*v*.5f);
                    float y=i==0 || i==nx || j==0 || j==nz ? (top ? .004f : -.004f) : Skin(x,z,top);
                    int k=points.Count;
                    points.Add(new(x,y,z));
                    if(i==0 || j==0) continue;
                    if(top) Quad(fabric,k-nx-2,k-1,k,k-nx-1);
                    else Quad(fabric,k-nx-2,k-nx-1,k,k-1);
                }
                int At(int i,int j) => start+j*(nx+1)+i;
                var ring=new int[2*(nx+nz)];
                int p=0;
                for(int j=0;j<nz;j++) ring[p++]=At(nx,j);
                for(int i=nx;i>0;i--) ring[p++]=At(i,nz);
                for(int j=nz;j>0;j--) ring[p++]=At(0,j);
                for(int i=0;i<nx;i++) ring[p++]=At(i,0);
                return ring;
            }

            internal Mesh Bag()
            {
                int[] top=Sheet(true),bottom=Sheet(false),last=top;
                foreach(var (outward,y) in new[]{(.003f,.006f),(.012f,.006f),(Weld,.003f),
                    (Weld,-.003f),(.012f,-.006f),(.003f,-.006f)})
                {
                    int n=top.Length;
                    var next=new int[n];
                    for(int i=0;i<n;i++)
                    {
                        var p=points[top[i]];
                        var d=points[top[(i+1)%n]]-points[top[(i+n-1)%n]];
                        p.y=y;
                        next[i]=points.Count;
                        points.Add(p+Vector3.Cross(Vector3.up,d).normalized*outward);
                    }
                    Join(edge,last,next);
                    last=next;
                }
                Join(edge,last,bottom);
                return Finish("Swift welded reservoir");
            }

            // Rounded webbing section, doubled back to the load patch. The
            // transverse pin runs through the 39 mm clear space under the crown.
            internal Mesh Eyes()
            {
                for(int sx=-1;sx<=1;sx+=2)
                for(int sz=-1;sz<=1;sz+=2)
                {
                    var foot=new Vector3(sx*EyeX,0,sz*EyeZ);
                    void Band(bool backing,float width,float half,float length)
                    {
                        var f=backing ? edge : fabric;
                        int[] last=null;
                        for(int j=-12;j<=12;j++)
                        {
                            float z=j*length/12;
                            float h=backing ? .002f : Lerp(.007f,Crown,Fade(Abs(z),.027f,.081f));
                            float w=width-(backing ? .009f : .003f)*SmoothStep(0,1,InverseLerp(9,12,Abs(j)));
                            int k=points.Count;
                            void Point(float x,float y) => points.Add(foot+new Vector3(x,h+y,z));
                            Point(w,0); Point(w-.002f,half); Point(.002f-w,half);
                            Point(-w,0); Point(.002f-w,-half); Point(w-.002f,-half);
                            var loop=new[]{k,k+1,k+2,k+3,k+4,k+5};
                            if(last!=null) Join(f,last,loop);
                            if(Abs(j)==12)
                            {
                                for(int i=1;i<5;i++)
                                {
                                    f.Add(k); f.Add(k+i+(j<0 ? 1 : 0)); f.Add(k+i+(j>0 ? 1 : 0));
                                }
                            }
                            last=loop;
                        }
                    }
                    Band(true,.036f,.003f,.10f);
                    Band(false,.022f,.003f,.094f);
                }
                return Finish("Swift reservoir lifting eyes");
            }

            Mesh Finish(string name)
            {
                var mesh=new Mesh { name=name,subMeshCount=2 };
                mesh.SetVertices(points);
                mesh.SetTriangles(fabric,0,false);
                mesh.SetTriangles(edge,1,false);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                return mesh;
            }
        }

        static Mesh Coupling()
        {
            // Millimetres in the casting shop. The rubber boot is clamped
            // behind the flange. Two opposing ears let a gloved hand turn the cap.
            var c=new MakerCasting();
            var axis=Quaternion.Euler(0,0,90);
            var outboard=Quaternion.Euler(0,-90,0);
            c.Turn(Boot,default,new Vector2[]{new(53,690),new(54,734),new(51,755),new(47,758),new(36,758)},40,axis);
            c.Turn(Steel,default,new Vector2[]{new(42,752),new(43,760),new(41,764),new(32,764),new(32,786),new(34,790)},40,axis);
            c.Box(Lock,new(-773,0,0),68,68,10,34,1.5f,outboard);
            c.Box(Alloy,new(-801,0,0),78,78,29,39,3,outboard);
            c.Box(Steel,new(-821,0,0),80,80,14,40,2,outboard);
            c.Box(Boot,new(-828,0,0),62,62,7,31,2,outboard);
            c.Box(Alloy,new(-833,0,0),51,51,10,25.5f,2,outboard);
            for(int s=-1;s<=1;s+=2)
                c.Box(Alloy,new(-806,0,s*44),20,19,27,7,2,outboard);
            return c.Cast("Swift reservoir coupling",Palette,out hardware);
        }

        static MaterialPropertyBlock Woven(uint baseColour,uint raised)
        {
            var p=new MaterialPropertyBlock();
            p.SetColor("_BaseColor",HullFinish.Rgb(baseColour).gamma);
            p.SetColor("_Tint",HullFinish.Rgb(raised).gamma);
            p.SetFloat("_Grain",3);
            p.SetFloat("_Pitch",2.2f);
            p.SetFloat("_Relief",.32f);
            p.SetFloat("_Smoothness",.23f);
            return p;
        }

        internal static void Draw(Vector3 centre,Quaternion rotation,int kind,int grams)
        {
            if(!bladder)
            {
                bladder=new Sheets().Bag();
                loops=new Sheets().Eyes();
                port=Coupling();
                cloth=Woven(0x4c5a55,0x586661);
                web=Woven(0x9b5017,0xc47724);
                brine=new MaterialPropertyBlock();
                brine.SetColor("_BaseColor",HullFinish.Rgb(0x448591).gamma);
                brine.SetColor("_Tint",HullFinish.Rgb(0x448591).gamma);
            }
            float s=Scale(kind,grams);
            var pose=Matrix4x4.TRS(centre,rotation,Vector3.one);
            var rim=pose*Matrix4x4.Translate(Vector3.up*(H*(s-1)));
            void Show(Mesh mesh,int slot,int paint,Matrix4x4 at,MaterialPropertyBlock dye=null)
            {
                var draw=new RenderParams(Palette[paint]) { shadowCastingMode=ShadowCastingMode.On,receiveShadows=true,matProps=dye };
                Graphics.RenderMesh(draw,mesh,slot,at);
            }
            var inflated=rim*Matrix4x4.Scale(new(1,s,1));
            var eyes=rim*Matrix4x4.Translate(Vector3.up*(Seat*s));
            Show(bladder,0,Boot,inflated,cloth);
            Show(bladder,1,Boot,inflated);
            Show(loops,0,Boot,eyes,web);
            Show(loops,1,Boot,eyes);
            for(int i=0;i<hardware.Length;i++)
                Show(port,i,hardware[i],rim,hardware[i]==Lock && kind==Pool.Brine ? brine : null);
        }

        internal static void Dispose()
        {
            if(bladder) Object.Destroy(bladder);
            if(loops) Object.Destroy(loops);
            if(port) Object.Destroy(port);
            bladder=loops=port=null;
            hardware=null;
            cloth=web=brine=null;
        }
    }
}
