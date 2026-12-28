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
        static Stamp body=default,meter=default,abrasion=default,lamp=default,outline=default;

        internal readonly struct Stamp
        {
            public readonly Mesh Mesh;
            readonly Material[] paints;

            public Stamp(string name,FreightCasting cast,Material[] paintsOverride=null)
            {
                Mesh=cast.Finish(name,paintsOverride??Palette,out paints);
                Mesh.UploadMeshData(true);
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
            body=new Stamp("Transit case",c);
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

        public static void Condition(Transform root,float condition,FreightKind kind=FreightKind.Dispatch)
        {
            float level=Clamp01(condition);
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
            body=meter=abrasion=lamp=outline=default;
            if(finishes==null) return;
            foreach(var m in finishes) Object.Destroy(m);
            finishes=null;
        }
    }
}
