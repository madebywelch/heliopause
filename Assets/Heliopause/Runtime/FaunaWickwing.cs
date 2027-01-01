using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The body of the Wickwing. One buffer holds everybody in view and the vertex
    // shader beats, folds and reaches, so a crowd costs two draws and no bones.
    internal sealed class WickwingModels : IDisposable
    {
        internal const int Capacity=512;
        // Lift grows with the square of the stroke rate. An insect of this size
        // beats about 30 times a second on Earth, under .18 g 13 will carry it.
        internal static float Beats => FaunaMotion.Wingbeats(13);
        const float Span=.03f,Near=24,Least=.5f; // Metres, then pixels across

        [StructLayout(LayoutKind.Sequential)]
        internal struct Pose
        {
            internal Vector3 at;    // The chest, in the scene
            internal float scale;
            internal Quaternion turn; // Nose along z
            internal float beat;    // Of the wings, in radians
            internal float stroke;  // 0 sails held, 1 beating
            internal float fold;    // 1 shut like an umbrella
            internal float tongue;  // 1 stretched out
            internal float lift;    // How far held sails stand up, in radians
            internal float grip;    // 0 legs trail, 1 they hold on
            internal float pollen;  // On the chest and the hind legs
            internal float seed;
        }

        readonly Pose[] poses=new Pose[Capacity];
        readonly Mesh near,far;

        internal WickwingModels(bool tubes=false)
        {
            near=tubes?Nest(true):Body(true);
            far=tubes?Nest(false):Body(false);
        }

        static Mesh Nest(bool detailed)
        {
            var s=new Shape();
            s.Tube(t=>Vector3.down*(.055f*(1-t)),null,t=>t==1?.010f:.012f,
                t=>Color.Lerp(new Color(.14f,.06f,.02f),new Color(.55f,.31f,.10f),t),4,10,Part.Body);
            // A bead of stored nectar rises inside the cut stem on return.
            s.Egg(Vector3.down*.021f,Vector3.forward*.009f,.009f,new Color(.68f,.29f,.03f),
                5,10,Part.Leg,0,Vector3.up*.01f);
            if(detailed)
            {
                // Two downward-facing mouths shed rain. The plug retracts
                // behind the dark floor after emergence (fold on tube poses).
                var bark=new Color(.32f,.124f,.043f,.22f);
                var straw=new Color(.77f,.46f,.17f,.34f);
                var hollow=new Color(.022f,.007f,.003f,.1f);
                for(int i=0;i<2;i++)
                {
                    var axis=new Vector3(1,-.18f,i==0?-.26f:.26f).normalized;
                    var basePoint=new Vector3(.006f,-.009f-.016f*i,0);
                    var mouth=basePoint+axis*.015f;
                    s.Tube(t=>Vector3.Lerp(basePoint,mouth,t),null,
                        t=>.0074f-.0011f*t+.0004f*Cos(6*PI*t),
                        t=>Color.Lerp(bark,straw,t*t),6,14,Part.Body);
                    // Tube orients each ring by its tangent. Keep the lip
                    // moving outward so adjacent rings never reverse winding.
                    s.Tube(t=>mouth+axis*(.0006f*t),null,
                        t=>.0067f-.0017f*t,t=>Color.Lerp(straw,bark,t),3,14,Part.Body);
                    s.Tube(t=>mouth+axis*(.0006f-.0076f*t),null,t=>.005f,
                        t=>Color.Lerp(bark,hollow,Sqrt(t)),3,14,Part.Body);
                    s.Egg(mouth-axis*.007f,axis*.0006f,.0053f,hollow,4,14);
                    if(i==0)
                        s.Egg(mouth-axis*.010f,axis*.0021f,.0052f,new Color(.93f,.55f,.125f,.65f),
                            8,16,Part.Comb,0,axis*.010f);
                }
            }
            return s.Finish("Wickwing tube");
        }
        readonly Material skin=new(Resources.Load<Shader>("LifeWickwing")) { hideFlags=HideFlags.HideAndDontSave };
        readonly GraphicsBuffer buffer=new(GraphicsBuffer.Target.Structured,Capacity,Marshal.SizeOf<Pose>());
        readonly MaterialPropertyBlock close=new(),away=new();
        int first,last=Capacity; // Close ones fill the buffer from the front, far ones from the back
        Bounds bounds;

        internal int Triangles(bool detailed) => (int)(detailed?near:far).GetIndexCount(0)/3;
        internal int Detailed { get; private set; }
        internal int Distant { get; private set; }

        internal void Draw(in Pose pose,Camera eyes)
        {
            float distance=Max(.01f,Vector3.Distance(pose.at,eyes.transform.position));
            float pixels=Span*pose.scale*eyes.pixelHeight/(2*Tan(eyes.fieldOfView*.5f*Deg2Rad)*distance);
            if(pixels<Least || first==last) return;
            var room=new Bounds(pose.at,Vector3.one*(2*Span));
            if(first==0 && last==Capacity) bounds=room; else bounds.Encapsulate(room);
            poses[pixels>Near?first++:--last]=pose;
        }

        internal void Flush()
        {
            (Detailed,Distant)=(first,Capacity-last);
            (first,last)=(0,Capacity);
            if(!MeadowPair.Arrived) return;
            if(Detailed>0) buffer.SetData(poses,0,0,Detailed);
            if(Distant>0) buffer.SetData(poses,Capacity-Distant,Capacity-Distant,Distant);
            Submit(near,close,0,Detailed);
            Submit(far,away,Capacity-Distant,Distant);
        }

        void Submit(Mesh mesh,MaterialPropertyBlock block,int start,int count)
        {
            if(count==0) return;
            block.SetBuffer("_Wickwings",buffer);
            block.SetInteger("_First",start);
            var draw=new RenderParams(skin) { layer=Sightlines.Landscape,matProps=block,worldBounds=bounds,
                shadowCastingMode=ShadowCastingMode.Off,receiveShadows=true,lightProbeUsage=LightProbeUsage.Off };
            Graphics.RenderMeshPrimitives(draw,mesh,0,count);
        }

        public void Dispose()
        {
            buffer.Dispose();
            Object.Destroy(near); if(far!=near) Object.Destroy(far); Object.Destroy(skin);
        }

        // --- The body, in metres, nose along z ---

        // What moves a vertex. Match LifeWickwing.shader.
        internal enum Part { Body,Sail,Leg,Tongue,Comb }

        internal sealed class Shape
        {
            readonly List<Vector3> points=new(),normals=new(),moves=new();
            readonly List<Color> colors=new(); // Alpha is gloss
            readonly List<Vector4> parts=new();
            readonly List<int> faces=new();

            internal int Point(Vector3 p,Vector3 n,Color c,Vector4 part,Vector3 move=default)
            {
                points.Add(p); normals.Add(n.normalized); colors.Add(c); parts.Add(part); moves.Add(move);
                return points.Count-1;
            }

            internal void Face(int a,int b,int c) { faces.Add(a); faces.Add(b); faces.Add(c); }

            // Rings around a line that has a second place to go to.
            internal void Tube(Func<float,Vector3> line,Func<float,Vector3> other,Func<float,float> radius,Func<float,Color> skin,int steps,int sides,Part part,float dust=0)
            {
                int start=points.Count;
                for(int i=0;i<=steps;i++)
                {
                    float t=i/(float)steps;
                    var p=line(t);
                    var way=(line(Min(1,t+.02f))-line(Max(0,t-.02f))).normalized;
                    var u=Vector3.Cross(way,Abs(way.y)>.8f?Vector3.right:Vector3.up).normalized;
                    var v=Vector3.Cross(way,u);
                    for(int k=0;k<sides;k++)
                    {
                        float a=k*2*PI/sides;
                        var o=u*Cos(a)+v*Sin(a);
                        Point(p+o*radius(t),o,skin(t),new Vector4((int)part,dust,t,0),other==null?default:other(t)-p);
                    }
                    if(i==0) continue;
                    for(int k=0;k<sides;k++)
                    {
                        int b=start+i*sides+k,c=start+i*sides+(k+1)%sides;
                        Face(b-sides,b,c-sides); Face(c-sides,b,c);
                    }
                }
            }

            internal void Egg(Vector3 at,Vector3 axis,float radius,Color skin,int rings,int sides,Part part=Part.Body,float dust=0,Vector3 move=default)
            {
                int start=points.Count;
                var way=axis.normalized;
                var u=Vector3.Cross(way,Vector3.up).normalized;
                var v=Vector3.Cross(way,u);
                for(int i=0;i<=rings;i++)
                for(int k=0;k<sides;k++)
                {
                    float q=PI*i/rings,a=k*2*PI/sides;
                    var o=u*Cos(a)+v*Sin(a);
                    int b=Point(at-axis*Cos(q)+o*(radius*Sin(q)),o*(Sin(q)*axis.magnitude)-way*(Cos(q)*radius),skin,new Vector4((int)part,dust,0,0),move);
                    if(i==0) continue;
                    int c=start+i*sides+(k+1)%sides;
                    if(i>1) Face(b-sides,b,c-sides);
                    if(i<rings) Face(c-sides,b,c);
                }
            }

            // Tufts on an egg, one triangle each.
            internal void Wool(Vector3 at,Vector3 axis,float radius,float length,int count,Color low,Color high,uint seed,Part part=Part.Body,float dust=0,Vector3 move=default)
            {
                float Next() => OceanWorld.Hash(unchecked(seed+=0x9e3779b9u));
                var way=axis.normalized;
                var u=Vector3.Cross(way,Vector3.up).normalized;
                var v=Vector3.Cross(way,u);
                for(int i=0;i<count;i++)
                {
                    float z=1-2*(i+.5f)/count,a=i*2.39996f+.7f*Next(),s=Sqrt(1-z*z);
                    var o=(u*Cos(a)+v*Sin(a))*s;
                    var p=at+axis*z+o*radius;
                    var lie=(o+way*(.7f*z-.35f)).normalized*(length*Lerp(.6f,1.2f,Next()));
                    var side=Vector3.Cross(lie,way+Vector3.up*.1f).normalized*(length*.17f);
                    var n=o+way*(.5f*z);
                    var tag=new Vector4((int)part,dust,0,0);
                    Face(Point(p-side,n,low,tag,move),Point(p+lie,n,high,tag,move),Point(p+side,n,low,tag,move));
                }
            }

            internal Mesh Finish(string name)
            {
                var mesh=new Mesh { name=name,hideFlags=HideFlags.HideAndDontSave };
                mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetColors(colors);
                mesh.SetUVs(0,parts); mesh.SetUVs(1,moves);
                mesh.SetTriangles(faces,0);
                mesh.UploadMeshData(true);
                return mesh;
            }
        }

        static Vector3 Curve(Vector3 a,Vector3 m,Vector3 b,float t) => (1-t)*(1-t)*a+2*t*(1-t)*m+t*t*b;

        // Six ribs on each side, rounded in front, drawn in behind.
        static readonly float[] Bearing={62,38,12,-16,-44,-72},Reach={.0135f,.0165f,.0160f,.0138f,.0118f,.0100f};

        static Mesh Body(bool detailed)
        {
            var s=new Shape();
            Color dark=new(.050f,.028f,.018f,.4f),coat=new(.21f,.105f,.036f,.25f),gold=new(.78f,.46f,.055f,.2f),
                inner=new(.36f,.17f,.045f,.45f),outer=new(.64f,.45f,.155f,.45f),black=new(.012f,.010f,.014f,.92f);
            int down=detailed?4:1,over=detailed?4:2;
            for(int k=-1;k<=1;k+=2)
            for(int r=0;r+1<Bearing.Length;r++)
            {
                int start=-1;
                for(int j=0;j<=over;j++)
                for(int i=0;i<=down;i++)
                {
                    float f=j/(float)over,t=i/(float)down;
                    float q=Lerp(Bearing[r],Bearing[r+1],f)*Deg2Rad,reach=Lerp(Reach[r],Reach[r+1],f);
                    int p=s.Point(new Vector3(k*Cos(q),0,Sin(q))*(reach*t),Vector3.up,Color.Lerp(inner,outer,SmoothStep(0,1,t)),
                        new Vector4((int)Part.Sail,q,t,k),new Vector3(r+f,f,reach));
                    if(start<0) start=p;
                    if(j==0 || i==0) continue;
                    s.Face(p-1,p-down-1,p);
                    if(i>1) s.Face(p-1,p-down-2,p-down-1);
                }
            }
            // A slim ringed belly that hangs.
            static Vector3 Belly(float t) => new(0,-.0003f-.0034f*t*t,-.0030f-.0100f*t);
            if(!detailed)
            {
                s.Tube(t=>Vector3.Lerp(new Vector3(0,.0012f,.0066f),Belly(1),t),null,t=>.0033f*Sin(PI*Pow(t,.75f)),t=>Color.Lerp(coat,gold,.45f),3,4,Part.Body,.6f);
                return s.Finish("Wickwing far");
            }
            var bead=Color.Lerp(coat,outer,.5f);
            s.Tube(Belly,null,t=>t>.99f?.0001f:Lerp(.0021f,.0009f,t)*(RoundToInt(t*12)%2==1?1:.70f),t=>RoundToInt(t*12)%2==1?bead:Color.Lerp(dark,bead,.25f),12,8,Part.Body);
            // A woolly chest, yellow below where it brushes the flowers.
            var axis=new Vector3(0,.0008f,.0036f);
            s.Egg(Vector3.zero,axis,.0026f,coat,6,8);
            s.Wool(Vector3.zero,axis,.0024f,.0021f,170,coat*.8f,Color.Lerp(coat,gold,.45f),7);
            s.Wool(Vector3.zero,axis,.0025f,.0023f,90,coat,gold,19,dust:1);
            s.Wool(Vector3.down*.0008f,new Vector3(0,0,.0028f),.0022f,.0018f,70,gold*.9f,gold,31,dust:1);
            var face=new Vector3(0,.0008f,.0051f);
            s.Egg(face,new Vector3(0,-.0002f,.0016f),.0015f,dark,5,8);
            // The tongue lies rolled under the face or reaches deep into a flower.
            var mouth=face+new Vector3(0,-.0006f,.0013f);
            s.Tube(t=>mouth+new Vector3(0,-.0006f+(.0006f-.0003f*t)*Cos(8*t),(.0006f-.0003f*t)*Sin(8*t)),
                t=>Curve(mouth,mouth+new Vector3(0,.0002f,.0045f),mouth+new Vector3(0,-.0042f,.0085f),t),
                t=>Lerp(.00024f,.00015f,t),t=>{ var c=Color.Lerp(dark,coat,t); c.a=.9f; return c; },9,4,Part.Tongue);
            for(int k=-1;k<=1;k+=2)
            {
                s.Egg(face+new Vector3(k*.0012f,.0004f,.0005f),new Vector3(0,0,.0009f),.0008f,black,5,7);
                // Combs that smell the open flower, laid back when it shuts itself up.
                var a=face+new Vector3(k*.0005f,.0012f,.0006f);
                var up=new[]{a+new Vector3(k*.0010f,.0040f,.0015f),a+new Vector3(k*.0042f,.0050f,.0030f)};
                var back=new[]{a+new Vector3(k*.0024f,.0014f,.0002f),a+new Vector3(k*.0030f,.0004f,-.0058f)};
                s.Tube(t=>Curve(a,up[0],up[1],t),t=>Curve(a,back[0],back[1],t),t=>Lerp(.00016f,.00008f,t),t=>Color.Lerp(dark,coat,t),5,3,Part.Comb);
                for(int i=2;i<13;i++)
                for(int e=-1;e<=1;e+=2)
                {
                    float t=i/13f;
                    Vector3 p=Curve(a,up[0],up[1],t),move=Curve(a,back[0],back[1],t)-p;
                    var tag=new Vector4((int)Part.Comb,0,t,0);
                    var tip=new Vector3(k*.0006f,.0003f,e*.0014f*(1-.6f*t));
                    var broad=(up[1]-a).normalized*.00011f;
                    s.Face(s.Point(p-broad,Vector3.up,coat,tag,move),s.Point(p+tip,Vector3.up,outer,tag,move*.9f),s.Point(p+broad,Vector3.up,coat,tag,move));
                }
                // Four legs. They trail in flight and reach ahead to hold on, the hind pair loaded.
                for(int g=0;g<2;g++)
                {
                    var hip=new Vector3(k*.0014f,-.0018f,.0016f-.0030f*g);
                    var knee=hip+new Vector3(k*.0024f,-.0016f,-.0012f-.0010f*g);
                    var foot=hip+new Vector3(k*.0012f,-.0030f,-.0052f-.0010f*g);
                    var bent=hip+new Vector3(k*.0040f,.0010f,.0020f-.0010f*g);
                    var held=hip+new Vector3(k*(.0022f+.0012f*g),-.0040f-.0010f*g,.0080f-.0020f*g);
                    s.Tube(t=>Curve(hip,knee,foot,t),t=>Curve(hip,bent,held,t),t=>Lerp(.00026f,.00011f,t),t=>Color.Lerp(dark,coat,t),5,3,Part.Leg);
                    if(g==0) continue;
                    var load=Curve(hip,knee,foot,.55f);
                    s.Wool(load,new Vector3(0,.0002f,.0009f),.0004f,.0009f,44,gold*.85f,gold,43,Part.Leg,1,Curve(hip,bent,held,.55f)-load);
                }
            }
            return s.Finish("Wickwing");
        }
    }
}
