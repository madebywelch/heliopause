using UnityEngine;
using Stamp=Heliopause.FreightCase.Stamp;
using Kind=Heliopause.HullFinish.Kind;

namespace Heliopause
{
    // All stations share the same pressings. The opposed shutters travel
    // in the slot between the fascia and the load-bearing chassis.
    sealed class FreightDepotBody
    {
        const int Alloy=0, Enamel=1, Seal=2, Rail=3, Glass=4, Lamp=5;
        readonly Material[] finishes=new Material[6];
        readonly Stamp housing, gate, mount, shaft, distant, post, cargo, socket;
        readonly Mesh contact;
        internal readonly Material Ink;

        public FreightDepotBody(Avionics avionics)
        {
            void Coat(int i,string title,Kind kind,uint hex,float roughness,float coat=0) =>
                finishes[i]=HullFinish.Create(title,kind,HullFinish.Place.Depot,HullFinish.Rgb(hex),HullFinish.Rgb(hex),0,roughness,coat);
            Coat(Alloy,"Freight / Titanium",Kind.Metal,0x575e65,.44f);
            Coat(Enamel,"Freight / Rescue orange",Kind.Paint,0xdb7226,.42f,.15f);
            Coat(Seal,"Freight / Graphite",Kind.Rubber,0x22282d,.6f);
            Coat(Rail,"Freight / Nickel",Kind.Metal,0xbfc7c8,.36f);
            var lit=Shader.Find("Universal Render Pipeline/Lit");
            void Lens(int i,string title,uint hex,float smoothness)
            {
                var m=finishes[i]=new Material(lit){name=title};
                m.SetColor("_BaseColor",HullFinish.Rgb(hex).gamma);
                m.SetFloat("_Smoothness",smoothness);
            }
            Lens(Glass,"Freight / Matte glass",0x081a22,.24f);
            Lens(Lamp,"Freight / Task strip",0xffebc7,.49f);
            finishes[Lamp].EnableKeyword("_EMISSION");
            finishes[Lamp].SetColor("_EmissionColor",new Color(2,1.68f,1.25f));
            Ink=new Material(avionics.Graphics);

            var c=new FreightCasting();
            var up=Quaternion.Euler(-90,0,0);
            // Millimetres. Front is -Z. Keep 30 mm clear for the shutters.
            c.Body(Alloy,new(0,564,34),1880,500,662,69,23);
            c.Body(Alloy,new(0,1056,256),1880,484,218,40,16);
            c.Body(Alloy,new(0,1460,34),1880,324,662,53,17);
            c.Body(Seal,new(0,564,-354),1874,500,52,60,14);
            c.Body(Enamel,new(0,554,-393),1850,458,26,57,9);
            c.Body(Seal,new(0,1456,-352),1874,316,48,38,11);
            c.Body(Enamel,new(0,1455,-390),1850,299,28,35,9);
            c.Body(Seal,new(0,1455,-411),1780,232,14,28,4);
            c.Body(Glass,new(0,1455,-422),1756,208,8,21,3);
            c.Body(Seal,new(0,1632,-32),1858,832,20,67,5,up);
            c.Body(Enamel,new(0,1667,-59),1974,902,50,78,15,up);
            c.Body(Lamp,new(0,1636,-478),1720,12,24,5,2);
            c.Body(Seal,new(0,984,374),1770,1150,18,71,8);
            c.Body(Alloy,new(0,984,399),1748,1128,32,63,11);
            for(int i=-3;i<=3;i++)
                c.Body(Alloy,new(i*218,984,424),50,1008,18,22,8);
            foreach(int side in new[]{-1,1})
            {
                c.Body(Alloy,new(side*906,1056,-75),68,484,444,20,8);
                c.Body(Enamel,new(side*912,1056,-342),60,484,90,20,9);
                c.Body(Seal,new(side*945,966,5),656,1140,10,74,4,Quaternion.Euler(0,90,0));
                c.Body(Enamel,new(side*960,966,5),628,1112,20,62,8,Quaternion.Euler(0,90,0));
                foreach(int y in new[]{380,728,1350,1560})
                    c.Body(Rail,new(side*(y<800?854:902),y,y<800?-408:-406),18,18,4,9,1);
                c.Body(Alloy,new(side*295,1056,-105),38,484,504,12,5);
                c.Body(Rail,new(side*295,1056,-369),32,484,24,10,4);
            }
            for(int i=-1;i<=1;i++)
            {
                float x=i*590;
                c.Body(Seal,new(x,1056,137),542,454,20,18,6);
                c.Body(Alloy,new(x,554,-412),512,296,12,31,4);
                c.Body(Seal,new(x,554,-420),486,270,4,19,1);
                // Hooded louvres over each shutter drive.
                var louvre=Quaternion.Euler(-24,0,0);
                for(int j=-3;j<=3;j++)
                    c.Body(Alloy,new(x,554+j*34,-431),448,12,24,5,2,louvre);
                // Each crate rides transverse rollers. Match the case
                // origin to the crowns, 846 mm above the highest shoe.
                for(int j=-2;j<=2;j++)
                    c.Body(Rail,new(x,830,-90+j*76),32,32,490,16,3,Quaternion.Euler(0,90,0));
                for(int s=-1;s<=1;s+=2)
                    c.Body(Alloy,new(x+s*258,829,-87),26,30,405,9,4);
                c.Body(Lamp,new(x,1292,-215),386,12,26,5,2);
            }
            housing=new Stamp("Freight exchange",c,finishes);

            c.Body(Alloy,Vector3.zero,546,239,20,12,4);
            c.Body(Seal,new(0,-120,0),534,2,19,1,.6f);
            for(int j=-1;j<=1;j++) c.Body(Rail,new(0,j*45,-11),462,12,2,5,.8f);
            gate=new Stamp("Shutter",c,finishes);

            // Dry-break manifold. Its flange seats on the back panel at +127 mm.
            // The nose stops 29 mm behind the inside skin of the shutters.
            c.Body(Alloy,new(0,0,109),392,356,36,29,7);
            for(int sx=-1;sx<=1;sx+=2)
                for(int sy=-1;sy<=1;sy+=2)
                    c.Body(Rail,new(sx*162,sy*144,87),22,22,10,11,2);
            c.Body(Seal,new(0,0,82),274,274,18,137,3);
            c.Body(Enamel,new(0,0,29),226,226,88,113,11);
            c.Body(Alloy,new(0,0,-31),188,188,32,94,5);
            c.Body(Rail,new(0,0,-105),124,124,116,62,5);
            c.Body(Seal,new(0,0,-171),148,148,16,74,3);
            c.Body(Enamel,new(0,0,-201),134,134,44,67,6);
            c.Body(Rail,new(0,0,-240),112,112,34,56,4);
            c.Body(Seal,new(0,0,-264),86,86,14,43,3);
            c.Body(Glass,new(0,0,-272),62,62,4,31,1);
            socket=new Stamp("Freight transfer socket",c,finishes);
            c.Body(Seal,new(0,4,0),224,224,22,112,5,up);
            c.Body(Alloy,new(0,31,0),202,202,32,101,10,up);
            c.Body(Rail,new(0,55,0),135,135,16,67.5f,4,up);
            mount=new Stamp("Levelling shoe",c,finishes);
            c.Body(Rail,new(0,500,0),92,92,1000,46,5,up);
            c.Body(Seal,new(0,500,0),116,116,108,58,6,up);
            c.Body(Alloy,new(0,777,0),146,146,446,73,12,up);
            shaft=new Stamp("Screw jack",c,finishes);

            // At range keep the silhouette, status strip and actual case
            // occupancy. The four posts still fit the surveyed contact plane.
            c.Body(Enamel,new(0,564,0),1940,500,820,65,20);
            c.Body(Enamel,new(0,1495,0),1940,394,820,58,18);
            c.Body(Glass,new(0,1455,-420),1756,208,20,21,3);
            c.Body(Lamp,new(0,1620,-420),1720,20,20,5,2);
            c.Body(Alloy,new(0,1056,246),1940,484,328,34,8);
            foreach(int side in new[]{-1,1})
                c.Body(Enamel,new(side*930,1056,-164),80,484,492,8,3);
            for(int i=-1;i<=1;i++)
                c.Body(Alloy,new(i*590,554,-422),512,296,24,16,5);
            distant=new Stamp("Distant freight exchange",c,finishes);
            c.Body(Alloy,new(0,500,0),156,156,1000,8,3,up);
            post=new Stamp("Distant support",c,finishes);
            c.Body(FreightCase.Shell,new(0,-42,0),460,276,260,21,6);
            cargo=new Stamp("Distant transit case",c);

            // HullSweep recognises mesh contacts. A rounded envelope
            // keeps both ship impacts and walking collision independent of LOD.
            c.Body(Alloy,new(0,974,-5),1940,1320,878,63,20);
            c.Body(Alloy,new(0,1663,-59),1974,902,58,78,15,up);
            contact=c.Finish("Freight contact",finishes,out _);
        }

        public Transform Install(out MeshCollider collider)
        {
            // AddComponent would immediately cook a sibling MeshFilter.
            // Keep the GPU-only housing separate from the readable proxy.
            var t=new GameObject("Freight terminal").transform;
            collider=t.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh=contact;
            housing.Instance(t);
            return t;
        }

        internal Transform Socket(Transform parent) => socket.Instance(parent);
        public Transform Gate(Transform parent) => gate.Instance(parent);
        public Transform Shoe(Transform parent) => mount.Instance(parent);
        public Transform Jack(Transform parent) => shaft.Instance(parent);

        public MeshRenderer Distant(Transform parent) => distant.Instance(parent).GetComponent<MeshRenderer>();
        public MeshRenderer Post(Transform parent) => post.Instance(parent).GetComponent<MeshRenderer>();
        public MeshRenderer Cargo(Transform parent) => cargo.Instance(parent).GetComponent<MeshRenderer>();

        public void Dispose()
        {
            housing.Dispose();
            gate.Dispose();
            socket.Dispose();
            mount.Dispose();
            shaft.Dispose();
            distant.Dispose();
            post.Dispose();
            cargo.Dispose();
            Object.Destroy(contact);
            Object.Destroy(Ink);
            foreach(var m in finishes) Object.Destroy(m);
        }
    }
}
