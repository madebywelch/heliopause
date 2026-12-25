using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaModels
    {
        // The wave of steps runs front to back with three feet in stance.
        // The middle pair plants outboard so the other feet can pass beneath it.
        static void Reedhart(Body b)
        {
            bool coastal=b.World==2;
            var moss=Hex(coastal?0xb87842u:0x49746au);
            var jade=Hex(coastal?0x513947u:0x2f5557u);
            var slate=Hex(coastal?0x233342u:0x203742u);
            var flax=Hex(coastal?0xf7e6bdu:0xe6d3a5u);
            var sand=Hex(coastal?0xdfad65u:0xba9e67u);
            var clay=Hex(coastal?0x307e80u:0xaa593au);
            var soot=Hex(0x202832);
            var right=Vector3.right;
            int fine=b.Detail?10:5;
            var throat=new Vector3(0,.84f,.42f);
            var rump=new Vector3(0,1,-.72f);
            // Each ring shares vertices with the adjacent sections, from the
            // tail through the shoulders and throat to the upper lip.
            Vector4[] stations={
                new(-1.244f,.57f,.004f,.004f),new(-1.207f,.585f,.054f,.03f),
                new(-1.134f,.64f,.058f,.04f),new(-1.059f,.735f,.043f,.05f),
                new(-1.002f,.87f,.061f,.074f),new(-.913f,.97f,.115f,.126f),
                new(-.827f,.996f,.219f,.21f),new(-.703f,.998f,.288f,.277f),
                new(-.54f,.982f,.315f,.310f),new(-.35f,.945f,.288f,.306f),
                new(-.18f,.941f,.314f,.347f),new(.067f,.965f,.35f,.381f),
                new(.238f,1.012f,.345f,.383f),new(.405f,1.057f,.320f,.355f),
                new(.533f,1.093f,.276f,.312f),new(.641f,1.135f,.219f,.276f),
                new(.755f,1.23f,.162f,.225f),new(.836f,1.316f,.14f,.192f),
                new(.911f,1.38f,.136f,.173f),new(.985f,1.409f,.16f,.163f),
                new(1.059f,1.399f,.179f,.173f),new(1.126f,1.38f,.17f,.178f),
                new(1.196f,1.346f,.14f,.153f),new(1.28f,1.296f,.115f,.122f),
                new(1.351f,1.249f,.114f,.11f),new(1.411f,1.214f,.137f,.096f),
                new(1.474f,1.198f,.128f,.078f),new(1.503f,1.196f,.076f,.059f),
                new(1.511f,1.191f,.006f,.006f)
            };
            int sides=b.Detail?32:14, prior=-1;
            void Ring(Vector4 s)
            {
                float z=s.x;
                float weight=1;
                if(z<-.72f) { b.Tail(rump); weight=InverseLerp(-.72f,-1.21f,z); }
                else if(z>.38f) { b.Head(throat,57); weight=SmoothStep(0,1,InverseLerp(.38f,.899f,z)); }
                else b.Root();
                int first=-1;
                for(int i=0;i<sides;i++)
                {
                    float t=2*PI*i/sides;
                    float x=Cos(t), y=Sin(t);
                    float dorsal=Pow(Max(0,y),10);
                    float ridge=SmoothStep(0,1,InverseLerp(-.88f,.31f,z))*(1-InverseLerp(.45f,.97f,z));
                    float breast=Exp(-Sq((z-.418f)/.22f));
                    var point=new Vector3(s.z*x*(1-.14f*y),s.y+s.w*y+.063f*dorsal*ridge-.052f*breast*Pow(Max(0,-y),6),z);
                    var color=Color.Lerp(flax,moss,SmoothStep(0,1,InverseLerp(-.67f,-.18f,y+.066f*Cos(11*z))));
                    color=Color.Lerp(color,jade,InverseLerp(.25f,.86f,y));
                    color=Color.Lerp(color,sand,dorsal*.78f);
                    if(coastal)
                    {
                        // A flattened tail steers in tidal channels. Pale
                        // countershading breaks up the shoulders from below.
                        float rudder=SmoothStep(0,1,InverseLerp(-.88f,-1.17f,z));
                        point.x*=1-.45f*rudder;
                        point.y+=s.w*y*1.29f*rudder;
                        float bib=SmoothStep(0,1,InverseLerp(.15f,.69f,z))*(1-InverseLerp(.78f,.96f,z));
                        color=Color.Lerp(color,flax,bib*SmoothStep(0,1,InverseLerp(.24f,-.31f,y)));
                    }
                    if(z<-.91f)color=Color.Lerp(color,slate,InverseLerp(-.91f,-1.20f,z));
                    if(z>.9f)
                    {
                        float mask=SmoothStep(0,1,InverseLerp(.45f,.08f,Abs(y-.18f+1.23f*(z-1.1f))));
                        color=Color.Lerp(color,slate,mask);
                        color=Color.Lerp(color,soot,InverseLerp(1.34f,1.468f,z));
                    }
                    int n=b.Vertex(point,color,weight);
                    if(i==0)first=n;
                }
                if(prior<0)
                {
                    int cap=b.Vertex(new Vector3(0,s.y,z),slate,weight);
                    for(int j=0;j<sides;j++) b.Triangle(cap,first+(j+1)%sides,first+j);
                }
                else for(int j=0;j<sides;j++)
                {
                    int k=(j+1)%sides;
                    b.Triangle(prior+j,prior+k,first+j);
                    b.Triangle(first+j,prior+k,first+k);
                }
                prior=first;
            }

            for(int i=0;i<stations.Length-1;i++)
            {
                var a=stations[i];
                var c=stations[i+1];
                Ring(a);
                if(b.Detail)
                    Ring((a+c)*.5f+.0625f*(c-stations[Max(0,i-1)]-stations[Min(i+2,stations.Length-1)]+a));
            }
            Ring(stations[^1]);
            int nose=b.Vertex(new Vector3(0,1.191f,1.511f),soot);
            for(int j=0;j<sides;j++) b.Triangle(nose,prior+j,prior+(j+1)%sides);

            for(int sign=-1;sign<=1;sign+=2)
            {
                Vector3 P(float x,float y,float z) => new Vector3(sign*x,y,z);
                b.Head(throat,57,true);
                // Splayed listening vanes curl back over the neck. The raised
                // rim and narrow central spar stiffen the thin acoustic membrane.
                Vector3 Ear(float t,float u,float thickness)
                {
                    float w=Pow(Max(0,Sin(PI*t)),.66f);
                    if(coastal)
                        return P(.118f+.359f*t+.022f*u*w,
                            1.482f+.073f*t-.081f*u*w-.024f*Sin(PI*t),
                            1.02f-.22f*t+.064f*(u*u-.49f)*w+thickness);
                    return P(.118f+.369f*t+.011f*Sin(PI*t)+.083f*u*w,
                        1.482f+.31f*t-.084f*u*w-.054f*Sin(PI*t),
                        1.02f-.37f*t+.075f*t*t+.081f*(u*u-.49f)*w+thickness);
                }
                int rows=b.Detail?17:7, around=b.Detail?20:8;
                int baseRing=-1;
                for(int i=0;i<=rows;i++)
                {
                    float t=Lerp(.008f,.995f,i/(float)rows);
                    int first=-1;
                    for(int j=0;j<around;j++)
                    {
                        float a=PI*2*j/around;
                        float u=Cos(a), v=Sin(a);
                        float seam=SmoothStep(0,1,InverseLerp(.66f,.97f,Abs(u)));
                        var color=Color.Lerp(v>=0?clay:jade,v>=0?flax:sand,seam);
                        color=Color.Lerp(color,slate,InverseLerp(.78f,.98f,t));
                        int idx=b.Vertex(Ear(t,u,v*(.017f-.012f*t)),color);
                        if(j==0)first=idx;
                    }
                    if(i==0||i==rows)
                    {
                        int cap=b.Vertex(Ear(t,0,0),slate);
                        for(int j=0;j<around;j++)
                        {
                            int k=(j+1)%around;
                            if((sign<0)==(i==0)) b.Triangle(cap,first+k,first+j);
                            else b.Triangle(cap,first+j,first+k);
                        }
                    }
                    if(i>0)for(int j=0;j<around;j++)
                    {
                        int k=(j+1)%around;
                        if(sign<0) b.Triangle(baseRing+j,baseRing+k,first+j);
                        else b.Triangle(baseRing+j,first+j,baseRing+k);
                        if(sign<0) b.Triangle(first+j,baseRing+k,first+k);
                        else b.Triangle(first+j,first+k,baseRing+k);
                    }
                    baseRing=first;
                }
                if(b.Detail)
                {
                    var shaft=new Node[12];
                    for(int i=0;i<shaft.Length;i++)
                    {
                        float t=.014f+.083f*i;
                        shaft[i]=new Node(Ear(t,0,.013f-.011f*t),.019f-.015f*t,sand);
                    }
                    b.Tube(Vector3.forward,8,shaft);
                }
                b.Head(throat,57);
                if(coastal)
                {
                    // Each tine grows out of the same tapered beam. It rides
                    // the skull while the short ear turns independently below.
                    var keratin=Hex(0x316970);
                    var tip=Hex(0xb5ead3);
                    var fork=P(.126f,1.686f,1.085f);
                    var hook=P(.215f,1.78f,.996f);
                    b.Tube(Vector3.forward,fine,
                        new(P(.065f,1.494f,1.061f),.055f,jade),
                        new(P(.087f,1.572f,1.099f),.046f,keratin),
                        new(fork,.036f,keratin),new(hook,.024f,keratin),
                        new(P(.311f,1.83f,.899f),.018f,tip),
                        new(P(.378f,1.889f,.81f),.003f,tip));
                    b.Tube(right,fine,new(fork,.029f,keratin),
                        new(P(.122f,1.785f,1.127f),.022f,keratin),
                        new(P(.093f,1.883f,1.103f),.011f,tip),
                        new(P(.086f,1.923f,1.061f),.002f,tip));
                    b.Tube(Vector3.forward,fine,new(hook,.02f,keratin),
                        new(P(.22f,1.861f,1.016f),.015f,tip),
                        new(P(.232f,1.921f,.971f),.002f,tip));
                }
                // Brow, orbital ring, iris and horizontal pupil.
                var iris=Hex(coastal?0x7addccu:0xf1a348u); iris.a=.17f;
                var pupil=Hex(0x10161b); pupil.a=.055f;
                b.Oval(P(.161f,1.416f,1.115f),new Vector3(.039f,.047f,.059f),slate);
                b.Oval(P(.186f,1.42f,1.12f),new Vector3(.021f,.032f,.039f),iris);
                b.Oval(P(.201f,1.421f,1.123f),new Vector3(.009f,.011f,.03f),pupil);
                if(b.Detail)
                {
                    b.Tube(Vector3.right,9,
                        new(P(.13f,1.45f,1.029f),.018f,jade),new(P(.165f,1.459f,1.084f),.017f,sand),
                        new(P(.167f,1.455f,1.132f),.011f,flax),new(P(.125f,1.423f,1.199f),.006f,moss));
                    b.Oval(P(.118f,1.238f,1.441f),new Vector3(.014f,.021f,.032f),pupil);
                    b.Tube(right,6,new(P(.084f,1.189f,1.311f),.005f,slate),
                        new(P(.133f,1.168f,1.419f),.008f,soot),new(P(.123f,1.158f,1.471f),.006f,soot),
                        new(P(.004f,1.159f,1.508f),.003f,soot));
                }
            }

            for(int i=0;i<6;i++)
            {
                int row=i/2;
                float sign=(i&1)==0?-1:1;
                var ground=Foot(0,i);
                var hip=new Vector3(sign*(row==1?.273f:.215f),row==0?1.06f:row==1?.966f:.993f,
                    row==0?.565f:row==1?-.019f:-.55f);
                var knee=new Vector3(ground.x,row==2?.524f:.55f,row==0?.366f:row==1?-.248f:-.912f);
                var ankle=ground+Vector3.up*.091f;
                b.Leg(hip,knee,ankle,i);
                var upper=Vector3.Lerp(hip,knee,.38f);
                var shin=Vector3.Lerp(knee,ankle,.57f);
                b.Tube(right,b.Detail?14:7,
                    new(hip-(knee-hip)*.28f-right*(sign*.045f),.053f,.071f,jade,0),
                    new(hip,.113f,.167f,moss,.15f),
                    new(upper,.115f,.139f,moss,.68f),
                    new(Vector3.Lerp(hip,knee,.77f),.078f,.104f,sand),
                    new(knee,.073f,.077f,jade),
                    new(Vector3.Lerp(knee,ankle,.25f),.063f,.068f,slate),
                    new(shin,.038f,.047f,jade),
                    new(Vector3.Lerp(knee,ankle,.86f),.035f,.039f,slate),
                    new(ankle,.051f,.052f,soot),
                    new(ground+new Vector3(0,.053f,.022f),.062f,.069f,soot),
                    new(ground+new Vector3(0,.033f,.023f),.048f,.043f,soot));
                for(int j=-1;j<=1;j++)
                {
                    float tip=j==0?.165f:.122f;
                    b.Tube(right,fine,
                        new(ground+new Vector3(j*.021f,.057f,.006f),.029f,.034f,soot),
                        new(ground+new Vector3(j*.035f,.036f,.055f),.033f,.035f,slate),
                        new(ground+new Vector3(j*.048f,.024f,tip*.77f),.025f,.024f,sand),
                        new(ground+new Vector3(j*.057f,.016f,tip),.009f,.01f,soot));
                }
            }
        }

        static float Sq(float n) => n*n;
    }
}
