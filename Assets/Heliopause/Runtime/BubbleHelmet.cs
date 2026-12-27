using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // One mirrored dome in a machined neck ring. Each copy of the suit carries
    // its own marker, so the reflection camera can find every wearer.
    [DisallowMultipleComponent]
    internal sealed class BubbleHelmet : MonoBehaviour
    {
        internal const string Ring="NeckRing", Face="Head";
        internal static readonly List<BubbleHelmet> Worn=new();
        // The middle of the dome in the metres of the rest pose, +Z forward.
        static readonly Vector3 Middle=new(0,1.585f,.014f);
        [SerializeField] Vector3 middle;
        MeshRenderer dome, collar, head;

        internal MeshRenderer Dome => dome ? dome : dome=GetComponent<MeshRenderer>();
        internal MeshRenderer Collar => collar ? collar : collar=transform.Find(Ring).GetComponent<MeshRenderer>();
        // The wearer under the glass. SuitSkin shows it while the visor is up.
        internal MeshRenderer Head => head ? head : head=transform.Find(Face).GetComponent<MeshRenderer>();
        internal Vector3 Eye => transform.TransformPoint(middle);
        // The rig above the neck. It carries every limb of the same wearer.
        internal Transform Wearer => transform.parent;

        void OnEnable() => Worn.Add(this);
        void OnDisable() => Worn.Remove(this);

        // The exported helmet keeps its object, pivot and shadow mode. Only the
        // shape changes, and the ring moves to a child the wearer can see.
        internal static void Fit(Transform suit,Func<string,Material> paint,Matrix4x4 rest,List<UnityEngine.Object> owned)
        {
            var mount=suit.Find("SuitHelmet");
            var shader=Resources.Load<Shader>("BubbleGlass");
            if(!mount || !shader) return;
            var local=rest*mount.localToWorldMatrix;
            var glass=new Material(shader){name="Helmet glass",hideFlags=HideFlags.HideAndDontSave};
            glass.SetMatrix("_Rest",local);
            var skin=new Lathe();
            Blow(skin);
            var shell=skin.Build("Bubble",local.inverse,_=>glass,out var layers);
            mount.GetComponent<MeshFilter>().sharedMesh=shell;
            mount.GetComponent<MeshRenderer>().sharedMaterials=layers;

            var metal=new Lathe();
            Machine(metal);
            var collar=metal.Build(Ring,local.inverse,paint,out layers);
            var ring=new GameObject(Ring){layer=mount.gameObject.layer};
            ring.transform.SetParent(mount,false);
            ring.AddComponent<MeshFilter>().sharedMesh=collar;
            ring.AddComponent<MeshRenderer>().sharedMaterials=layers;
            var hood=new Lathe();
            Hood(hood);
            var skull=hood.Build(Face,local.inverse,paint,out layers);
            var head=new GameObject(Face){layer=mount.gameObject.layer};
            head.transform.SetParent(mount,false);
            head.AddComponent<MeshFilter>().sharedMesh=skull;
            var worn=head.AddComponent<MeshRenderer>();
            worn.sharedMaterials=layers;
            worn.enabled=false;
            owned.Add(glass);
            owned.Add(shell);
            owned.Add(collar);
            owned.Add(skull);
            mount.gameObject.AddComponent<BubbleHelmet>().middle=local.inverse.MultiplyPoint3x4(Middle);
        }

        // Semi-axes, the centre height and the lean of the crown behind the brow.
        const float Wide=.1540f, Deep=1.03f, Tall=.2135f, Centre=1.538f, Lean=.013f, Swell=.06f, Crown=.055f;
        const float Edge=2.0561f; // polar angle where the glass enters the seal

        // A closed form keeps both the shape and its normals free of ripples.
        // Every term is smooth in the squared radius, so the pole is as clean
        // as the brow. An arc of circles would crease each reflected line.
        static (Vector3 point,Vector3 normal) Glass(float t,float turn)
        {
            float s=Sin(t), c=Cos(t), sx=Sin(turn), cx=Cos(turn);
            float k=1+Swell*c+Crown*c*c, r=Wide*s*k;
            float dr=Wide*(c*k-s*s*(Swell+2*Crown*c));
            var p=new Vector3(r*sx,Centre+Tall*c,.004f+Lean*s*s+Deep*r*cx);
            var down=new Vector3(dr*sx,-Tall*s,2*Lean*s*c+Deep*dr*cx);
            var n=Vector3.Cross(down,new Vector3(cx,0,-Deep*sx)).normalized;
            return (p,n);
        }

        static void Blow(Lathe to)
        {
            const int around=120, rows=40;
            to.Sheet("Glass",around,rows,(i,j)=>Glass(Edge*j/rows,2*PI*i/around),0);
            // The foot of the glass, thicker than the wall and fire polished, so
            // its upper fillet runs a thin bright line right round the seal.
            to.Band("Glass",around,.0009f,1,new(-.0150f,1.4325f),new(-.0082f,1.4325f),new(-.0076f,1.4340f),
                new(-.0076f,1.4364f),new(-.0088f,1.4382f),new(-.0108f,1.4392f));
        }

        // A close knitted hood, as pilots wear under a helmet. Turn 0 faces ahead
        // and s runs from the crown to the throat.
        static Vector3 Skull(float turn,float s)
        {
            float t=PI*Lerp(.004f,.86f,s), down=Cos(t), ring=Sin(t), ahead=Cos(turn), side=Sin(turn);
            float y=1.598f+.116f*down;
            float jaw=SmoothStep(0,1,InverseLerp(-.05f,-.95f,down)), back=Clamp01(-ahead), front=Clamp01(ahead);
            float wide=.0775f*(1-.27f*jaw), deep=front>0?.096f*(1-.07f*jaw):.101f*(1-.34f*jaw);
            var p=new Vector3(wide*ring*side,y,.002f+deep*ring*ahead);
            // Knit spans the brow, the nose and the lips without a crease.
            static float Bump(float at,float middle,float width) { at=(at-middle)/width; return Exp(-at*at); }
            float x=Abs(p.x);
            p.z+=front*(.019f*Bump(y,1.573f,.017f)*Bump(x,0,.013f)+.009f*Bump(y,1.592f,.016f)*Bump(x,0,.010f)
                +.006f*Bump(y,1.535f,.013f)*Bump(x,0,.024f)+.007f*Bump(y,1.503f,.013f)*Bump(x,0,.022f)
                +.004f*Bump(y,1.632f,.012f)*Bump(x,.026f,.030f)-.006f*Bump(y,1.553f,.015f)*Bump(x,.042f,.018f));
            p.z-=back*.012f*jaw*Bump(y,1.515f,.02f);
            return p;
        }

        // The cap, a few millimetres of padding over the skull.
        static Vector3 Cap(float turn,float s,float thick)
        {
            var p=Skull(turn,s);
            return p+(p-new Vector3(0,1.590f,0)).normalized*(.0034f*thick);
        }

        static void Hood(Lathe to)
        {
            // A padded cap to the brow, thinner knit over the face and the throat.
            to.Skin("SuitShell",56,24,(turn,s)=>Cap(turn,.47f*s,1));
            to.Skin("SuitFlex",56,26,(turn,s)=>Skull(turn,.45f+.55f*s));
            to.Skin("Bone",56,3,(turn,s)=>Cap(turn,.462f+.012f*s,1.35f));
            // Below the chin it widens into a dam that closes the ring, so the
            // suit under it stays dry and dark.
            to.Skin("SuitFlex",48,14,(turn,s)=>{
                float wide=s*s*s*s, fold=.0022f*Sin(9*PI*s)*wide;
                return new Vector3(Lerp(.051f,.139f,wide)*Sin(turn),Lerp(1.535f,1.4315f,1-(1-s)*(1-s))+fold,Lerp(-.012f,.014f,wide)+Lerp(.054f,.143f,wide)*Cos(turn));
            });
            // One wide pane before both eyes in a soft frame. It rests on the
            // cheeks and the bridge of the nose.
            static Vector3 Pane(float turn,float s,float grow,float proud)
            {
                float u=turn/PI-1, v=2*s-1, a=u*(1.12f+grow*8);
                float y=1.603f-v*(.0245f+grow)+.006f*u*u+.009f*Exp(-u*u*130)*Clamp01(v);
                float lift=proud*Sqrt(Clamp01(1-Pow(Abs(v),7)))*Sqrt(Clamp01(1-Pow(Abs(u),12)));
                return new Vector3((.0745f+lift)*Sin(a),y,.006f+(.0925f+lift)*Cos(a));
            }
            to.Skin("Rubber",48,14,(turn,s)=>Pane(turn,s,.0048f,.0125f));
            to.Skin("Shield",48,14,(turn,s)=>Pane(turn,s,0,.0162f));
            foreach(float side in new[]{-1f,1f})
            {
                var ear=new Vector3(side*.0715f,1.583f,-.010f);
                var away=new Vector3(side,.02f,-.04f).normalized;
                to.Turn("Rubber",ear,away,30,.0022f,new(-.004f,.0335f),new(.0105f,.0335f),new(.0105f,0));
                to.Turn("HullDark",ear,away,30,.0025f,new(.008f,.0275f),new(.0168f,.0255f),new(.0168f,0));
            }
            // The boom of the microphone, from the right ear to the lips.
            static Vector3 Boom(float s)
            {
                float q=1-s;
                return q*q*q*new Vector3(.0850f,1.572f,.004f)+3*q*q*s*new Vector3(.0960f,1.522f,.062f)+
                    3*q*s*s*new Vector3(.0560f,1.520f,.110f)+s*s*s*new Vector3(.0190f,1.531f,.1130f);
            }
            to.Skin("Black",8,20,(turn,s)=>{
                var along=(Boom(s+.01f)-Boom(s-.01f)).normalized;
                var x=Vector3.Cross(along,Vector3.up).normalized;
                float r=s>.86f?.0052f*Sqrt(Clamp01(1-Pow((s-.93f)/.0705f,2)))+.0002f:.0016f;
                return Boom(s)+r*(x*Cos(turn)-Vector3.Cross(x,along)*Sin(turn));
            });
        }

        // From the underside of the ring down to the cloth it is sewn to. The
        // hem follows the chest, which falls away below the chin.
        static Vector3 Yoke(float turn,float s,float lift)
        {
            var (top,_)=Lathe.Rim(turn,1.3990f,.0010f);
            float chin=SmoothStep(0,1,InverseLerp(.573f,.984f,Cos(turn)));
            var hem=new Vector3(.170f*Sin(turn),1.3745f+.0015f*(1-Cos(turn))-.0300f*chin,-.029f+.139f*Cos(turn));
            var along=new Vector3(Cos(turn),0,-Sin(turn));
            return Vector3.Lerp(top,hem,s)+Vector3.Cross(hem-top,along).normalized*lift;
        }

        static void Machine(Lathe to)
        {
            // Out from the bore of the seal, up from the deck, in metres.
            static Vector2 At(float x,float y) => new(x,y);
            const int around=72;
            // A ribbed gaiter runs down to the chest, where a stitched hem of
            // suit cloth holds it. Its lowest rib turns in under the hem.
            to.Skin("Gaiter",around,21,(turn,s)=>Yoke(turn,.76f*s,.0036f*Abs(Sin(3.5f*PI*s))));
            to.Skin("SuitShell",around,7,(turn,s)=>Yoke(turn,.66f+.34f*s,.0056f*Sqrt(Clamp01(1-Pow(2*s-1,6)))-.0008f));
            for(int i=0;i<96;i++)
            {
                float a=i*PI/48;
                to.Skin("Bone",1,1,(turn,s)=>Yoke(a+turn*.036f,.735f+.020f*s,.0056f));
            }
            to.Band("SuitAlloy",around,.0012f,At(-.004f,1.3985f),At(.0095f,1.3985f),At(.0095f,1.4100f),At(.0055f,1.4100f));
            to.Band("Black",around,.0004f,At(.0055f,1.4095f),At(.0055f,1.4128f));
            to.Band("Orange",around,.0007f,At(.0052f,1.4125f),At(.0084f,1.4125f),At(.0084f,1.4160f),At(.0052f,1.4160f));
            to.Band("Black",around,.0004f,At(.0052f,1.4157f),At(.0052f,1.4188f));
            to.Band("SuitAlloy",around,.0014f,At(.005f,1.4185f),At(.0100f,1.4185f),At(.0100f,1.4310f),At(.0060f,1.4355f),At(-.0030f,1.4355f));
            // The dark gap, then the compression seal the glass bears on.
            to.Band("Black",around,.0004f,At(-.0030f,1.4356f),At(-.0030f,1.4290f),At(-.0160f,1.4290f));
            to.Band("Rubber",around,.0010f,At(-.0052f,1.4290f),At(-.0052f,1.4312f),At(-.0068f,1.4326f),At(-.0135f,1.4326f));

            // Eight bayonet lugs, each turned home against a milled hook. A slot
            // is left behind the hook, and the lug stands clear of the ring.
            for(int i=0;i<8;i++)
            {
                float a=(i+.5f)*PI/4;
                to.Arc("SuitAlloy",a-.112f,a+.104f,8,.0010f,.0085f,.0146f,1.4210f,1.4290f);
                to.Arc("Black",a+.104f,a+.118f,1,.0001f,.0085f,.0104f,1.4205f,1.4295f);
                to.Arc("SuitAlloy",a+.118f,a+.156f,3,.0010f,.0085f,.0156f,1.4196f,1.4302f);
                to.Rivet("DarkSteel",a-.23f,1.4042f,.0092f,.0025f,.0012f);
            }
            // Engraved index marks show at a glance that the ring is locked.
            for(int i=0;i<60;i++)
                to.Arc("DarkSteel",i*PI/30-.0055f,i*PI/30+.0055f,1,.0001f,.0090f,.00965f,i%5==0?1.4046f:1.4062f,1.4088f);

            Latch(to,PI*.5f);
            Purge(to,-PI*.42f);
            foreach(float side in new[]{-1f,1f}) Lamp(to,side*.66f);
        }

        // An over-centre lever on the wearer's right, with a lock tab.
        static void Latch(Lathe to,float a)
        {
            to.Arc("DarkSteel",a-.150f,a+.150f,10,.0012f,.0080f,.0135f,1.3995f,1.4320f);
            to.Arc("SuitAlloy",a-.118f,a+.088f,8,.0014f,.0125f,.0188f,1.4095f,1.4225f);
            to.Arc("Orange",a+.090f,a+.122f,3,.0010f,.0125f,.0182f,1.4105f,1.4215f);
            to.Pin("Steel",a-.128f,1.4160f,.0160f,.0028f,.0300f);
            foreach(float y in new[]{1.4040f,1.4280f})
            {
                to.Rivet("Steel",a-.06f,y,.0130f,.0022f,.0010f);
                to.Rivet("Steel",a+.10f,y,.0130f,.0022f,.0010f);
            }
        }

        // A spring relief valve. The wearer thumbs it to flush the glass.
        static void Purge(Lathe to,float a)
        {
            var (p,n)=Lathe.Rim(a,1.4155f,.0070f);
            to.Turn("DarkSteel",p,n,28,.0010f,new(0,.0175f),new(.0060f,.0175f),new(.0085f,.0150f),new(.0085f,.0100f));
            to.Turn("Steel",p,n,28,.0008f,new(.0080f,.0128f),new(.0125f,.0128f),new(.0125f,.0098f),new(.0112f,.0092f),new(.0112f,0));
            to.Turn("Black",p,n,20,.0008f,new(.0110f,.0062f),new(.0150f,.0062f),new(.0162f,.0050f),new(.0162f,0));
            var across=Vector3.Cross(Vector3.up,n).normalized;
            for(int i=0;i<8;i++)
            {
                float t=(i+.5f)*PI/4;
                var spoke=across*Cos(t)+Vector3.up*Sin(t);
                to.Turn("Black",p+n*.0123f+spoke*.0113f,n,8,.0001f,new(0,.0008f),new(.0004f,.0008f),new(.0004f,0));
            }
        }

        // A lamp sunk 5 mm below its hood, aimed a little down and ahead.
        static void Lamp(Lathe to,float a)
        {
            var (p,n)=Lathe.Rim(a,1.4145f,.0045f);
            n=(n+Vector3.forward*.45f+Vector3.down*.12f).normalized;
            to.Turn("HullDark",p,n,28,.0011f,new(-.006f,.0130f),new(.0125f,.0118f),new(.0125f,.0096f),new(.0070f,.0088f));
            to.Turn("Steel",p,n,28,.0004f,new(.0075f,.0090f),new(.0035f,.0045f),new(.0035f,0));
            to.Turn("SuitLamp",p,n,16,.0010f,new(.0030f,.0034f),new(.0060f,.0030f),new(.0068f,0));
        }
    }

    // Swept and turned sections in rest pose metres. Broad faces stay flat and
    // each corner gets a narrow rounded bevel, which is what catches the light.
    internal sealed class Lathe
    {
        readonly List<Vector3> points=new(), normals=new();
        readonly List<Vector2> marks=new();
        readonly SortedDictionary<string,List<int>> layers=new(StringComparer.Ordinal);

        internal void Sheet(string paint,int columns,int rows,Func<int,int,(Vector3,Vector3)> at,float mark)
        {
            int first=points.Count;
            for(int j=0;j<=rows;j++)
            for(int i=0;i<=columns;i++)
            {
                var (p,n)=at(i,j);
                points.Add(p);
                normals.Add(n);
                marks.Add(new(mark,0));
            }
            if(!layers.TryGetValue(paint,out var faces)) layers[paint]=faces=new();
            for(int j=0;j<rows;j++)
            for(int i=0;i<columns;i++)
            {
                int a=first+j*(columns+1)+i, b=a+1, c=a+columns+1, d=c+1;
                Face(faces,a,b,c);
                Face(faces,b,d,c);
            }
        }

        // Wind each triangle to agree with the normals it will be lit by.
        void Face(List<int> faces,int a,int b,int c)
        {
            var side=Vector3.Cross(points[b]-points[a],points[c]-points[a]);
            if(side.sqrMagnitude<1e-18f) return;
            faces.Add(a);
            if(Vector3.Dot(side,normals[a]+normals[b]+normals[c])>0) { faces.Add(b); faces.Add(c); }
            else { faces.Add(c); faces.Add(b); }
        }

        // The seal is oval, like the foot of the glass.
        internal static (Vector3 point,Vector3 normal) Rim(float turn,float y,float outward)
        {
            const float wide=.1445f, deep=.1489f, ahead=.014f;
            float s=Sin(turn), c=Cos(turn);
            var n=new Vector3(s/wide,0,c/deep).normalized;
            return (new Vector3(wide*s,y,ahead+deep*c)+n*outward,n);
        }

        // Any smooth surface that runs round the ring and downwards.
        internal void Skin(string paint,int around,int rows,Func<float,float,Vector3> at)
        {
            float full=around>1?2*PI:1;
            Sheet(paint,around,rows,(i,j)=>{
                const float d=.002f;
                float turn=full*i/around, s=(float)j/rows;
                // Unity rounds a vector this short down to no direction at all.
                return (at(turn,s),Vector3.Cross(1e5f*(at(turn,s+d)-at(turn,s-d)),1e5f*(at(turn+d,s)-at(turn-d,s))).normalized);
            },0);
        }

        // Each corner of an open outline becomes two points a bevel apart.
        static List<(Vector2 p,Vector2 n)> Round(float bevel,Vector2[] outline)
        {
            var path=new List<(Vector2,Vector2)>();
            for(int i=0;i+1<outline.Length;i++)
            {
                var a=outline[i];
                var b=outline[i+1];
                var along=(b-a).normalized;
                float trim=Min(bevel,.45f*(b-a).magnitude);
                var n=new Vector2(along.y,-along.x);
                path.Add((i==0?a:a+along*trim,n));
                path.Add((i+2==outline.Length?b:b-along*trim,n));
            }
            return path;
        }

        // Around the whole ring, listing the outline upwards on the outside.
        internal void Band(string paint,int around,float bevel,params Vector2[] outline) =>
            Band(paint,around,bevel,0,outline);

        internal void Band(string paint,int around,float bevel,float mark,params Vector2[] outline) =>
            Sweep(paint,0,2*PI,around,bevel,mark,outline);

        void Sweep(string paint,float from,float to,int steps,float bevel,float mark,Vector2[] outline)
        {
            var path=Round(bevel,outline);
            Sheet(paint,steps,path.Count-1,(i,j)=>{
                var (p,n)=path[j];
                var (point,side)=Rim(Lerp(from,to,(float)i/steps),p.y,p.x);
                return (point,(side*n.x+Vector3.up*n.y).normalized);
            },mark);
        }

        // A block that follows the ring, closed at both ends.
        internal void Arc(string paint,float from,float to,int steps,float bevel,float inner,float outer,float low,float high)
        {
            Sweep(paint,from,to,steps,bevel,0,new Vector2[]{new(inner,low),new(outer,low),new(outer,high),new(inner,high)});
            foreach(float end in new[]{from,to})
            {
                var (_,side)=Rim(end,low,0);
                var n=Vector3.Cross(Vector3.up,side)*(end==from?-1:1);
                Sheet(paint,1,1,(i,j)=>(Rim(end,j==0?low+bevel*.3f:high-bevel*.3f,i==0?inner:outer-bevel*.3f).point,n),0);
            }
        }

        // Turned about an axis. Each point is the distance along it and the radius.
        internal void Turn(string paint,Vector3 origin,Vector3 axis,int sides,float bevel,params Vector2[] outline)
        {
            var x=Vector3.Cross(Abs(axis.y)>.9f?Vector3.right:Vector3.up,axis).normalized;
            var y=Vector3.Cross(axis,x);
            for(int i=0;i<outline.Length;i++) outline[i]=new(outline[i].y,outline[i].x);
            var path=Round(bevel,outline);
            Sheet(paint,sides,path.Count-1,(i,j)=>{
                var (p,n)=path[j];
                float t=2*PI*i/sides;
                var side=x*Cos(t)+y*Sin(t);
                return (origin+axis*p.y+side*p.x,(side*n.x+axis*n.y).normalized);
            },0);
        }

        internal void Rivet(string paint,float turn,float y,float outward,float radius,float proud)
        {
            var (p,n)=Rim(turn,y,outward);
            Turn(paint,p,n,10,proud*.5f,new(-.001f,radius),new(proud,radius),new(proud,0));
        }

        internal void Pin(string paint,float turn,float y,float outward,float radius,float length)
        {
            var (p,_)=Rim(turn,y,outward);
            foreach(float end in new[]{-1f,1f})
                Turn(paint,p,Vector3.up*end,12,.0006f,new(0,radius),new(length*.5f,radius),new(length*.5f,0));
        }

        internal Mesh Build(string name,Matrix4x4 place,Func<string,Material> paint,out Material[] materials)
        {
            var mesh=new Mesh{name=name,hideFlags=HideFlags.HideAndDontSave,subMeshCount=layers.Count};
            for(int i=0;i<points.Count;i++)
            {
                points[i]=place.MultiplyPoint3x4(points[i]);
                normals[i]=place.MultiplyVector(normals[i]).normalized;
            }
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0,marks);
            materials=new Material[layers.Count];
            int slot=0;
            foreach(var (key,faces) in layers)
            {
                materials[slot]=paint(key);
                mesh.SetTriangles(faces,slot++);
            }
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
