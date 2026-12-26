using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaModels
    {
        // Axial sections from a long balancing tail through a tucked waist,
        // deep sternum, driving shoulders and short, wedge-shaped skull.
        static void Riftstalker(Body b)
        {
            Vector4[] spine={
                new(-1.925f,.543f,.004f,.006f), new(-1.879f,.532f,.024f,.031f),
                new(-1.765f,.506f,.036f,.047f), new(-1.60f,.504f,.034f,.054f),
                new(-1.43f,.527f,.037f,.044f), new(-1.255f,.603f,.044f,.054f),
                new(-1.085f,.735f,.061f,.083f), new(-.936f,.854f,.084f,.114f),
                new(-.812f,.91f,.149f,.151f), new(-.708f,.91f,.215f,.218f),
                new(-.566f,.899f,.253f,.254f), new(-.414f,.886f,.226f,.222f),
                new(-.302f,.887f,.195f,.189f), new(-.16f,.865f,.203f,.216f),
                new(.008f,.831f,.232f,.263f), new(.209f,.826f,.278f,.326f),
                new(.368f,.851f,.288f,.342f), new(.509f,.896f,.264f,.318f),
                new(.643f,.938f,.233f,.266f), new(.79f,.963f,.209f,.225f),
                new(.924f,.973f,.187f,.195f), new(1.016f,.989f,.207f,.19f),
                new(1.116f,.979f,.229f,.182f), new(1.201f,.964f,.198f,.154f),
                new(1.281f,.939f,.164f,.118f), new(1.361f,.919f,.143f,.095f),
                new(1.444f,.911f,.127f,.079f), new(1.496f,.913f,.09f,.068f),
                new(1.515f,.911f,.013f,.014f)
            };
            Color coal=Hex(0x161e29), slate=Hex(0x354454), hide=Hex(0x685650),
                ochre=Hex(0xba623d), cream=Hex(0xe4bf8e), bone=Hex(0xffebc8);
            var nape=new Vector3(0,.865f,.516f);
            var rump=new Vector3(0,.901f,-.68f);
            int sides=b.Detail?44:16;
            int prior=-1;
            void Section(Vector4 station)
            {
                float z=station.x;
                float weight=1;
                if(z<-.68f)
                {
                    b.Tail(rump);
                    weight=SmoothStep(0,1,InverseLerp(-.68f,-1.78f,z));
                }
                else if(z>.49f)
                {
                    b.Head(nape,48);
                    weight=SmoothStep(0,1,InverseLerp(.49f,.95f,z));
                }
                else b.Root();
                int ring=-1;
                for(int i=0;i<sides;i++)
                {
                    float arc=2*PI*i/sides;
                    float x=Cos(arc),y=Sin(arc);
                    float shoulder=Exp(-Sq((z-.392f)/.241f));
                    float crest=Pow(Max(0,y),18);
                    float muzzle=SmoothStep(0,1,InverseLerp(1.135f,1.335f,z));
                    var p=new Vector3(station.z*x*(1+.068f*y),station.y+station.w*y,z);
                    p.y+=.097f*crest*shoulder;
                    p.y+=.029f*muzzle*Pow(Max(-y,0),2);
                    float line=y+.08f*Sin(10*z);
                    Color pigment=Color.Lerp(hide,slate,InverseLerp(.13f,.69f,line));
                    pigment=Color.Lerp(pigment,cream,SmoothStep(0,1,InverseLerp(-.42f,-.87f,line)));
                    pigment=Color.Lerp(pigment,coal,crest*.9f);
                    if(z<-.86f)
                    {
                        float bands=SmoothStep(0,1,InverseLerp(.15f,.7f,Sin(z*25)));
                        pigment=Color.Lerp(pigment,coal,bands*.85f);
                        pigment=Color.Lerp(pigment,ochre,InverseLerp(-1.72f,-1.89f,z));
                    }
                    if(z>.93f)
                    {
                        float mask=InverseLerp(.5f,.13f,Abs(y-.12f+(z-1.2f)*2.7f));
                        pigment=Color.Lerp(pigment,coal,mask);
                        pigment=Color.Lerp(pigment,coal,InverseLerp(1.40f,1.486f,z));
                    }
                    int vertex=b.Vertex(p,pigment,weight);
                    if(i==0) ring=vertex;
                }
                if(prior<0)
                {
                    int pole=b.Vertex(new(0,station.y,z),ochre,weight);
                    for(int i=0;i<sides;i++) b.Triangle(pole,ring+(i+1)%sides,ring+i);
                }
                else for(int i=0;i<sides;i++)
                {
                    int j=(i+1)%sides;
                    b.Triangle(prior+i,prior+j,ring+i);
                    b.Triangle(ring+i,prior+j,ring+j);
                }
                prior=ring;
            }

            for(int i=0;i<spine.Length-1;i++)
            {
                var a=spine[Max(0,i-1)]; var d=spine[Min(spine.Length-1,i+2)];
                var l=spine[i]; var r=spine[i+1];
                Section(l);
                if(b.Detail) Section(.5f*(l+r)+.0625f*(l+r-a-d));
            }
            Section(spine[^1]);
            int tip=b.Vertex(new(0,.911f,1.516f),coal);
            for(int j=0;j<sides;j++) b.Triangle(tip,prior+j,prior+(j+1)%sides);

            // The mandible rotates about a separate hinge within the skull.
            b.Jaw(nape,48);
            b.Tube(Vector3.right,b.Detail?24:10,
                new(new(0,.888f,1.089f),.098f,.045f,hide),
                new(new(0,.837f,1.181f),.134f,.079f,hide),
                new(new(0,.826f,1.265f),.129f,.075f,cream),
                new(new(0,.811f,1.367f),.114f,.055f,cream),
                new(new(0,.823f,1.439f),.088f,.041f,coal),
                new(new(0,.834f,1.467f),.037f,.023f,coal));
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 P(float x,float y,float z)=>new(side*x,y,z);
                b.Jaw(nape,48);
                b.Tube(Vector3.right,b.Detail?10:5,
                    new(P(.088f,.826f,1.178f),.027f,coal),new(P(.121f,.844f,1.271f),.019f,coal),
                    new(P(.109f,.845f,1.354f),.016f,coal),new(P(.055f,.851f,1.449f),.008f,coal));
                b.Head(nape,48);
                b.Tube(Vector3.right,b.Detail?14:6,
                    new(P(.106f,.916f,1.377f),.031f,.034f,coal),
                    new(P(.121f,.868f,1.386f),.025f,.033f,bone),
                    new(P(.124f,.825f,1.378f),.017f,.022f,cream),
                    new(P(.122f,.789f,1.359f),.009f,.012f,bone),
                    new(P(.12f,.772f,1.342f),.002f,bone));
                RiftFace(b,side,coal,slate,ochre,cream);
                b.Head(nape,48,true);
                RiftVane(b,side,coal,slate,ochre,cream);
                RiftLeg(b,side,true,coal,slate,hide,cream);
                RiftLeg(b,side,false,coal,slate,hide,cream);
            }
            b.Root();
        }

        static void RiftFace(Body b,int side,Color coal,Color slate,Color ochre,Color cream)
        {
            Vector3 P(float x,float y,float z)=>new(side*x,y,z);
            // Forward-facing eyes under a bony ridge. The vertical pupil and
            // nested iris rings use the wet cornea finish, not the hide.
            var normal=P(.76f,.22f,.62f).normalized;
            var u=Vector3.Cross(Vector3.up,normal).normalized;
            var v=Vector3.Cross(normal,u);
            var center=P(.166f,1.023f,1.23f);
            var pupil=Hex(0x090f13); pupil.a=.025f;
            var gold=Hex(0xe89b43); gold.a=.07f;
            var limbus=Hex(0x843d19); limbus.a=.08f;
            int count=b.Detail?32:12, prior=-1;
            int pole=b.Vertex(center+normal*.024f,pupil);
            void Orbit(float width,float height,float radius,Color pigment)
            {
                int start=-1;
                for(int j=0;j<count;j++)
                {
                    float a=2*PI*j/count;
                    var pos=center+normal*radius+u*(Cos(a)*width)+v*(Sin(a)*height);
                    var iris=pigment;
                    if(pigment==gold)
                        iris=Color.Lerp(gold,limbus,.22f+.22f*Cos(19*a)+.23f*Sin(a));
                    int idx=b.Vertex(pos,iris);
                    if(j==0) start=idx;
                }
                for(int j=0;j<count;j++)
                {
                    int k=(j+1)%count;
                    if(prior<0) b.Triangle(pole,start+j,start+k);
                    else
                    {
                        b.Triangle(prior+j,start+j,prior+k);
                        b.Triangle(prior+k,start+j,start+k);
                    }
                }
                prior=start;
            }
            Orbit(.008f,.019f,.022f,pupil);
            Orbit(.011f,.021f,.021f,gold);
            Orbit(.022f,.022f,.017f,gold);
            Orbit(.028f,.024f,.014f,limbus);
            Orbit(.034f,.029f,.011f,pupil);
            Orbit(.049f,.037f,.012f,coal);
            Orbit(.071f,.049f,-.018f,slate);
            b.Tube(Vector3.up,b.Detail?12:6,
                new(P(.077f,1.04f,1.307f),.008f,.016f,coal),
                new(P(.15f,1.056f,1.266f),.012f,.023f,slate),
                new(P(.193f,1.079f,1.19f),.023f,.026f,ochre),
                new(P(.20f,1.09f,1.118f),.03f,.032f,slate),
                new(P(.168f,1.073f,1.019f),.025f,.021f,slate));
            if(!b.Detail) return;
            b.Oval(P(.086f,.941f,1.47f),new(.025f,.017f,.021f),pupil);
            for(int j=0;j<3;j++)
            {
                float y=1.006f-.043f*j;
                b.Tube(Vector3.up,9,
                    new(P(.193f,y,1.148f),.015f,.014f,coal),
                    new(P(.234f,y-.008f,1.093f),.019f,.025f,ochre),
                    new(P(.246f,y+.006f,1.016f),.014f,.015f,cream),
                    new(P(.205f,y+.024f,.892f-.05f*j),.002f,coal));
            }
        }

        // Paired hearing cups: curled leading edges, a recessed amber bowl
        // and a longer rear blade that folds back against the nape in pursuit.
        static void RiftVane(Body b,int side,Color coal,Color slate,Color ochre,Color cream)
        {
            int rows=b.Detail?18:7, around=b.Detail?24:10, prior=-1;
            for(int i=0;i<=rows;i++)
            {
                float t=i/(float)rows;
                float width=.008f+.091f*Pow(Max(0,Sin(PI*Pow(t,.67f))),.7f);
                int ring=-1;
                for(int j=0;j<around;j++)
                {
                    float arc=j*2*PI/around;
                    float u=Cos(arc),v=Sin(arc);
                    float x=.123f+.219f*t+.032f*Sin(t*PI)+u*width;
                    float y=1.08f+.245f*t-u*width*.52f;
                    float z=1.062f-.316f*t+.54f*u*u*width+v*(.039f-.035f*t);
                    Color pigment=Color.Lerp(v>0?ochre:slate,cream,InverseLerp(.68f,1,Abs(u)));
                    pigment=Color.Lerp(pigment,coal,InverseLerp(.77f,.95f,t));
                    int vertex=b.Vertex(new(side*x,y,z),pigment);
                    if(j==0) ring=vertex;
                }
                if(i==0 || i==rows)
                {
                    int pole=b.Vertex(new(side*(.123f+.219f*t),1.08f+.245f*t,1.062f-.316f*t),coal);
                    for(int j=0;j<around;j++)
                    {
                        int k=(j+1)%around;
                        if((side<0)==(i==0)) b.Triangle(pole,ring+k,ring+j);
                        else b.Triangle(pole,ring+j,ring+k);
                    }
                }
                if(i>0) for(int j=0;j<around;j++)
                {
                    int k=(j+1)%around;
                    if(side<0)
                    {
                        b.Triangle(prior+j,prior+k,ring+j);
                        b.Triangle(ring+j,prior+k,ring+k);
                    }
                    else
                    {
                        b.Triangle(prior+j,ring+j,prior+k);
                        b.Triangle(ring+j,ring+k,prior+k);
                    }
                }
                prior=ring;
            }
        }

        static void RiftLeg(Body b,int side,bool front,Color coal,Color slate,Color hide,Color cream)
        {
            Vector3 P(float x,float y,float z)=>new(side*x,y,z);
            var hip=P(.191f,.897f,front?.462f:-.56f);
            var knee=P(.239f,.489f,front?.244f:-.322f);
            int index=(front?0:2)+(side>0?1:0);
            var ankle=Foot(Hunter,index)+Vector3.up*.085f;
            b.Leg(hip,knee,ankle,index);
            // Opposing elbows and stifles separate on a crouch. The triceps
            // and hindquarter merge gradually with the moving rib cage.
            float dir=front?-1:1;
            Vector3 Upper(float x,float y,float z)=>P(x,y,hip.z+dir*z);
            Vector3 Lower(float x,float y,float z)=>P(x,y,knee.z-dir*z);
            float mass=front?1:1.15f;
            b.Tube(Vector3.right,b.Detail?20:9,
                new(Upper(.119f,1.03f,-.053f),.059f,.072f,slate,0),
                new(Upper(.148f,.994f,-.018f),.105f,.138f,slate,.03f),
                new(Upper(.186f,.891f,.028f),.121f,.16f*mass,hide,.13f),
                new(Upper(.201f,.799f,.075f),.122f,.151f*mass,hide,.29f),
                new(Upper(.221f,.704f,.109f),.109f,.139f*mass,hide,.63f),
                new(Upper(.241f,.606f,.172f),.089f,.108f*mass,slate,.9f),
                new(knee,.079f,.083f,slate),
                new(Lower(.25f,.422f,.049f),.073f,.081f,hide),
                new(Lower(.259f,.361f,.15f),.059f,.067f,hide),
                new(Lower(.26f,.293f,front?.242f:.294f),.053f,.06f,slate),
                new(Lower(.258f,.233f,front?.279f:.377f),.046f,.052f,coal),
                new(Lower(.256f,.163f,front?.29f:.361f),.038f,.042f,slate),
                new(ankle+Vector3.up*.014f,.053f,.058f,slate),
                new(ankle,.055f,.059f,coal),
                new(ankle+Vector3.down*.018f,.074f,.085f,coal),
                new(ankle+Vector3.down*.04f,.079f,.092f,coal),
                new(ankle+Vector3.down*.069f,.07f,.079f,coal),
                new(ankle+Vector3.down*.085f,.052f,.061f,coal));
            var pad=ankle-Vector3.up*.033f;
            for(int n=0;n<4;n++)
            {
                float x=n-1.5f;
                float length=Abs(x)<1?.191f:.152f;
                Vector3 Toe(float t,float y)=>pad+new Vector3(.058f*x*t,y,length*t);
                b.Tube(Vector3.right,b.Detail?10:5,
                    new(Toe(.18f,.013f),.026f,slate),
                    new(Toe(.42f,.001f),.034f,.04f,slate),
                    new(Toe(.61f,-.012f),.029f,.038f,coal),
                    new(Toe(.77f,-.011f),.024f,.027f,coal),
                    new(Toe(.83f,.002f),.012f,.014f,cream),
                    new(Toe(.949f,-.013f),.007f,.009f,cream),
                    new(Toe(1,-.042f),.001f,coal));
            }
        }
    }
}
