using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using Kind=Heliopause.HullFinish.Kind;

namespace Heliopause
{
    // Terminal, deck, glove and remote crew all instance the same hardware.
    // Origin at the envelope centre, front towards -Z. Feet bear at -180 mm.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class FreightCase
    {
        public static readonly Vector3 Size=new(.46f,.36f,.26f);
        internal static readonly Vector3 Handle=new(0,.162f,0);
        internal static readonly Quaternion Glove=Quaternion.Euler(0,0,90);
        internal const int Boot=0,Alloy=1,Shell=2,Lock=3,Steel=4,Ink=5;
        static readonly Quaternion Up=Quaternion.Euler(-90,0,0),Across=Quaternion.Euler(0,90,0);
        static Material[] finishes;
        static Stamp body=default,meter=default,abrasion=default,lamp=default,outline=default,crate=default;

        internal static bool IsCase(Mesh mesh) => mesh==body.Mesh || mesh==crate.Mesh;

        internal readonly struct Stamp
        {
            public readonly Mesh Mesh;
            readonly Material[] paints;

            public Stamp(string name,FreightCasting cast,Material[] paintsOverride=null,bool readable=false)
            {
                Mesh=cast.Finish(name,paintsOverride??Palette,out paints);
                Mesh.UploadMeshData(!readable);
            }

            internal void Wear(MeshFilter filter,MeshRenderer renderer)
            {
                filter.sharedMesh=Mesh;
                renderer.sharedMaterials=paints;
            }

            public Transform Instance(Transform parent)
            {
                var child=new GameObject(Mesh.name);
                child.transform.SetParent(parent,false);
                child.AddComponent<MeshFilter>().sharedMesh=Mesh;
                child.AddComponent<MeshRenderer>().sharedMaterials=paints;
                return child.transform;
            }

            public void Dispose() { if(Mesh) Object.Destroy(Mesh); }
        }

        internal static Material[] Palette => finishes??=Coatings();

        static Material[] Coatings()
        {
            Material Surface(string label,Kind kind,uint hex,float roughness,float coat=0) =>
                HullFinish.Create(label,kind,HullFinish.Place.Case,HullFinish.Rgb(hex),HullFinish.Rgb(hex),0,roughness,coat);
            Material Lens(string label,uint hex,float smooth,float glow)
            {
                var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=label};
                var color=HullFinish.Rgb(hex);
                m.SetColor("_BaseColor",color.gamma);
                m.SetFloat("_Smoothness",smooth);
                if(glow>0)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor",color*glow);
                }
                return m;
            }
            return new[]{
                Surface("Drop shoes",Kind.Rubber,0x23282b,.6f),Surface("Oxide titanium",Kind.Metal,0x59646a,.42f),
                Surface("Ivory enamel",Kind.Paint,0xd6ccb8,.42f,.12f),Surface("Latch enamel",Kind.Paint,0xe07230,.36f,.2f),
                Surface("Brushed collar",Kind.Metal,0xbac3c5,.32f),Lens("Indicator recess",0x101b20,.39f,0),
                Lens("Survey",0x55ebc3,.4f,1.42f),Lens("Trade",0x57b8ff,.4f,1.42f),
                Lens("Premium",0xd88aff,.4f,1.42f),Lens("Seal fault",0xff592d,.4f,1.68f),
                Lens("Medicinal",0xaee65f,.4f,1.42f),Lens("Nursery",0xffcd76,.4f,1.42f)
            };
        }

        // Twin mouldings, an exposed gasket, two over-centre clasps
        // on the front and split hinges on the opposite edge.
        static void Make()
        {
            var c=new FreightCasting();
            c.Body(Shell,new(0,-87,0),440,166,232,32,12);
            c.Body(Alloy,new(0,-8,0),444,12,236,32,3);
            c.Body(Boot,new(0,0,0),443,5,235,32,1.5f);
            c.Body(Alloy,new(0,7,0),444,10,236,32,3);
            c.Body(Shell,new(0,48,0),440,80,232,32,11);

            // Two rails carry the feet of the next case, level with the grip.
            Posts(c,Alloy);

            // The grip matches the suit's closed glove. Its ferrules
            // pass through the uprights rather than ending above the lid.
            c.Body(Boot,new(0,162,0),36,34,128,15,4,Across);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Alloy,new(78*s,93,0),64,77,12,16,4,Up);
                c.Body(Alloy,new(80*s,137,0),36,86,46,17,7);
                c.Body(Steel,new(94*s,162,0),24,24,14,12,2,Across);
                c.Body(Ink,new(101*s,162,0),10,10,2,5,.8f,Across);
                c.Body(Lock,new(60*s,162,0),36,36,5,18,1,Across);
                for(int k=-1;k<=1;k+=2)
                {
                    c.Body(Boot,new(215*s,-42,75*k),30,247,81,14,8);
                    c.Body(Alloy,new(190*s,-42,112*k),44,243,28,16,7);
                    c.Body(Boot,new(190*s,-44,122.5f*k),34,218,14,12,5);
                }
                c.Body(Boot,new(s*158,-170,0),82,222,20,19,6,Up);
                c.Body(Alloy,new(s*129,0,-116),52,98,10,10,3);
                c.Body(Steel,new(s*129,31,-123),12,12,47,6,2,Across);
                c.Body(Steel,new(s*129,-4,-122),35,65,7,7,2);
                c.Body(Lock,new(s*129,-22,-125),38,40,8,6,3);
                c.Body(Boot,new(s*129,-31,-129),24,4,2,2,.7f);
                c.Body(Alloy,new(s*129,0,116),64,65,10,9,3);
                c.Body(Steel,new(s*129,0,120),13,13,67,6.5f,2,Across);
                c.Body(Boot,new(s*129,0,120),19,19,26,9.5f,2,Across);
                for(int i=0;i<3;i++)
                {
                    c.Body(Shell,new(s*(80+i*29),-107,-116),12,79,10,6,4);
                    c.Body(Shell,new(s*(80+i*29),-107,116),12,79,10,6,4);
                    c.Body(Shell,new(s*(125+i*28),87,0),14,175,11,7,4,Up);
                }
            }

            // The witness shrinks with remaining condition. The ticks stay put.
            c.Body(Alloy,new(0,-71,-117),145,62,11,12,4);
            c.Body(Ink,new(0,-71,-122),133,51,4,8,1.6f);
            for(int i=0;i<=10;i++)
                c.Body(Steel,new(-54+i*10.8f,-82,-124),1.4f,i%5==0?10:5,1,.6f,.32f);
            body=new Stamp("Transit case",c,readable:true);
            c.Body(6,new(54,0,0),108,10,2,3,.85f);
            meter=new Stamp("Shock witness",c);
            for(int i=0;i<4;i++)
            {
                var q=Quaternion.Euler(0,0,26-i*4);
                c.Body(Steel,new(190,-94+7*i,-129.5f),24-i*3,i==2?3:1.3f,.8f,.55f,.28f,q);
                c.Body(Steel,new(-190,18+5*i,-129.5f),13+i*2,1.6f,.8f,.7f,.28f,q);
            }
            abrasion=new Stamp("Scored corner pads",c);
            c.Body(6,new(0,0,0),34,9,4,4,1);
            lamp=new Stamp("Grip lamp",c);
            // One plain shape for the place where a case is about to stand.
            c.Body(Shell,new(0,-41,0),440,254,240,30,10);
            Posts(c,Shell);
            c.Body(Shell,new(0,162,0),36,34,160,15,4,Across);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Shell,new(80*s,110,0),36,90,46,14,5);
                c.Body(Shell,new(s*158,-170,0),82,240,20,19,6,Up);
                c.Body(Shell,new(s*129,-4,-122),46,84,14,8,3);
            }
            outline=new Stamp("Case preview",c);
            Crate(c,Shell,Alloy,Boot,Steel,Lock);
            crate=new Stamp("Ore box",c,readable:true);
        }

        // The same feet, corners and grip as a case, so that every bed, stack and crane
        // takes it. In between four ribbed walls, and open above.
        internal static void Crate(FreightCasting c,int shell,int alloy,int boot,int steel,int accent)
        {
            c.Body(alloy,new(0,-160,0),418,226,10,12,3,Up);
            Posts(c,alloy);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(shell,new(0,-40,114*s),418,234,8,8,2);
                c.Body(shell,new(211*s,-40,0),222,234,8,8,2,Across);
                c.Body(alloy,new(0,80,115*s),420,14,14,5,2);
                c.Body(accent,new(0,66,119.5f*s),330,8,3,2,1);
                c.Body(alloy,new(212*s,80,0),226,14,14,5,2,Across);
                for(int i=-2;i<=2;i++) c.Body(alloy,new(i*64,-46,120*s),14,196,7,4,2);
                for(int i=-1;i<=1;i++) c.Body(alloy,new(217*s,-46,i*50),12,196,7,4,2,Across);
                for(int k=-1;k<=1;k+=2)
                {
                    c.Body(boot,new(215*s,-42,75*k),30,247,81,14,8);
                    c.Body(alloy,new(190*s,-42,112*k),44,243,28,16,7);
                    c.Body(boot,new(190*s,-44,122.5f*k),34,218,14,12,5);
                }
                c.Body(boot,new(s*158,-170,0),82,222,20,19,6,Up);
                c.Body(accent,new(68*s,162,0),36,36,5,18,1,Across);
            }
            // The bail between the end rails, with the grip of a case in its middle.
            c.Body(steel,new(0,162,0),20,20,372,10,2,Across);
            c.Body(boot,new(0,162,0),36,34,128,15,4,Across);
        }

        // Lumps in every direction across the whole box. It rises between the walls as the box fills.
        static Mesh heap;
        static readonly Dictionary<Matter,Material[]> ores=new();
        static Mesh Heap()
        {
            if(heap) return heap;
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var faces=new[]{new List<int>(),new List<int>()};
            int id=0;
            float Draw(int k) => Rubble.Chance(0,777+id,k);
            for(int x=-4;x<=4;x++)
                for(int z=-2;z<=2;z++)
                {
                    id++;
                    // Highest in the middle, as it falls in there.
                    float crown=.034f*(1-(x*x/20f+z*z/6f));
                    var at=new Vector3(.043f*x+.012f*(Draw(1)-.5f),crown+.014f*(Draw(2)-.5f),.042f*z+.012f*(Draw(3)-.5f));
                    var half=new Vector3(.030f,.024f,.027f)*Lerp(.8f,1.15f,Draw(4));
                    Rubble.Lump(points,normals,faces[Draw(5)<.3f?1:0],at,Quaternion.Euler(360*Draw(6),360*Draw(7),360*Draw(8)),half,0,900+id);
                }
            // Dark rock under them, so that no floor shines through the gaps.
            int first=points.Count;
            for(int i=0;i<4;i++) { points.Add(new Vector3((i&1)==0?-.203f:.203f,-.006f,(i&2)==0?-.108f:.108f)); normals.Add(Vector3.up); }
            faces[0].AddRange(new[]{first,first+2,first+1,first+1,first+2,first+3});
            heap=new Mesh { name="Ore in a box" };
            heap.SetVertices(points);
            heap.SetNormals(normals);
            heap.subMeshCount=2;
            for(int i=0;i<2;i++) heap.SetTriangles(faces[i],i);
            heap.RecalculateBounds();
            return heap;
        }

        static Material[] Ore(Matter ore)
        {
            if(ores.TryGetValue(ore,out var look) && look[0]) return look;
            var (rock,mineral,metal,smooth)=Wares.Look(ore);
            Material Of(uint hex,float m,float s)
            {
                var made=new Material(Shader.Find("Universal Render Pipeline/Lit")){name="Ore in a box"};
                made.SetColor("_BaseColor",HullFinish.Rgb(hex).gamma);
                made.SetFloat("_Metallic",m);
                made.SetFloat("_Smoothness",s);
                return made;
            }
            return ores[ore]=new[]{Of(rock,.04f,.25f),Of(mineral,metal,smooth)};
        }

        static void Posts(FreightCasting c,int finish)
        {
            for(int s=-1;s<=1;s+=2)
                for(int k=-1;k<=1;k+=2)
                    c.Body(finish,new(188*s,126,88*k),34,78,34,10,5);
            for(int s=-1;s<=1;s+=2) c.Body(finish,new(188*s,170,0),40,20,222,8,4);
        }

        internal static Mesh Likeness
        {
            get
            {
                if(!body.Mesh) Make();
                return outline.Mesh;
            }
        }

        public static Transform Build(Transform parent)
        {
            if(!body.Mesh) Make();
            var root=body.Instance(parent);
            meter.Instance(root).localPosition=new(-.054f,-.062f,-.125f);
            abrasion.Instance(root).gameObject.SetActive(false);
            var light=lamp.Instance(root);
            light.localPosition=new(0,.050f,-.118f);
            Grip(root,0);
            return root;
        }

        internal static void Condition(Transform root,Shipment job) => Condition(root,job.Condition,job.Kind,job.Mostly);

        // A case turns into a box and back, because hands and beds keep one likeness for whatever they hold.
        const string Fill="Ore";
        static bool Boxed(Transform root,float level,bool box,Matter ore)
        {
            var filter=root.GetComponent<MeshFilter>();
            var renderer=root.GetComponent<MeshRenderer>();
            var within=root.Find(Fill);
            if(filter.sharedMesh==crate.Mesh!=box)
            {
                (box?crate:body).Wear(filter,renderer);
                root.GetChild(0).gameObject.SetActive(!box);
                root.GetChild(1).gameObject.SetActive(false);
                root.GetChild(2).localPosition=box?new(0,-.12f,-.121f):new(0,.050f,-.118f);
            }
            bool some=box && level>0;
            if(within && within.gameObject.activeSelf!=some) within.gameObject.SetActive(some);
            if(!some) return box;
            if(!within)
            {
                within=new GameObject(Fill).transform;
                within.SetParent(root,false);
                within.gameObject.AddComponent<MeshFilter>().sharedMesh=Heap();
                within.gameObject.AddComponent<MeshRenderer>().shadowCastingMode=renderer.shadowCastingMode;
            }
            within.localPosition=new(0,Lerp(-.125f,.066f,level),0);
            within.GetComponent<MeshRenderer>().sharedMaterials=Ore(ore);
            return true;
        }

        public static void Condition(Transform root,float condition,FreightKind kind=FreightKind.Dispatch) => Condition(root,condition,kind,Matter.Air);
        internal static void Condition(Transform root,float condition,FreightKind kind,Matter ore)
        {
            float level=Clamp01(condition);
            if(Boxed(root,level,kind==FreightKind.Ore,ore)) return;
            var gauge=root.GetChild(0);
            gauge.localScale=new(Max(.025f,level),1,1);
            var light=gauge.GetComponent<MeshRenderer>();
            int index=level<1 ? 9 : kind switch
            {
                FreightKind.Trade=>7, FreightKind.Premium=>8,
                FreightKind.Medicinal=>10, FreightKind.Wildlife=>11, _=>6
            };
            if(light.sharedMaterial!=Palette[index]) light.sharedMaterial=Palette[index];
            var scuffed=root.GetChild(1).gameObject;
            if(scuffed.activeSelf!=(level<1)) scuffed.SetActive(level<1);
        }

        // The lamp of the feet: dark in a hand, lit where they hold, red where they do not.
        internal static void Grip(Transform root,int state)
        {
            var light=root.GetChild(2).GetComponent<MeshRenderer>();
            var glass=Palette[state==1 ? 6 : state==2 ? 9 : Ink];
            if(light.sharedMaterial!=glass) light.sharedMaterial=glass;
        }

        // The hold owns these session-wide assets, including cases that never
        // activated at a terminal. Unity skips OnDestroy on inactive instances.
        internal static void Dispose()
        {
            body.Dispose();
            meter.Dispose();
            abrasion.Dispose();
            TouchPlate.Dispose();
            CraneRemote.Dispose();
            lamp.Dispose();
            outline.Dispose();
            crate.Dispose();
            body=meter=abrasion=lamp=outline=crate=default;
            if(heap) Object.Destroy(heap);
            heap=null;
            foreach(var pair in ores.Values) foreach(var m in pair) if(m) Object.Destroy(m);
            ores.Clear();
            if(finishes==null) return;
            foreach(var m in finishes) Object.Destroy(m);
            finishes=null;
        }
    }
}
