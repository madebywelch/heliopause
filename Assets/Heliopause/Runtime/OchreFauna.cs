using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaModels
    {
        // The thermal sail, tail and skull are continuous with the trunk. Each
        // station gives distance forward, spine height and the two body radii.
        static void Sailback(Body b)
        {
            Vector4[] spine = {
                new(-1.650f,.382f,.003f,.004f), new(-1.55f,.375f,.017f,.022f),
                new(-1.392f,.409f,.026f,.035f), new(-1.210f,.504f,.039f,.049f),
                new(-1.064f,.591f,.053f,.063f), new(-.890f,.663f,.075f,.088f),
                new(-.757f,.698f,.107f,.113f), new(-.633f,.720f,.165f,.154f),
                new(-.514f,.729f,.210f,.184f), new(-.403f,.738f,.221f,.190f),
                new(-.284f,.746f,.202f,.173f), new(-.149f,.750f,.194f,.176f),
                new(-.024f,.749f,.211f,.204f), new(.114f,.744f,.234f,.226f),
                new(.254f,.748f,.242f,.239f), new(.374f,.758f,.225f,.228f),
                new(.482f,.779f,.193f,.196f), new(.596f,.800f,.145f,.154f),
                new(.690f,.818f,.122f,.131f), new(.763f,.851f,.132f,.140f),
                new(.822f,.880f,.158f,.152f), new(.888f,.882f,.177f,.155f),
                new(.955f,.869f,.182f,.149f), new(1.011f,.851f,.165f,.133f),
                new(1.068f,.830f,.147f,.108f), new(1.150f,.809f,.130f,.093f),
                new(1.201f,.802f,.108f,.077f), new(1.237f,.800f,.064f,.054f),
                new(1.250f,.801f,.003f,.004f)
            };
            bool alpine = b.World==3;
            var scale = Hex(alpine ? 0x495473u : 0x425650u);
            var mask = Hex(alpine ? 0x192237u : 0x233d40u);
            var flank = Hex(alpine ? 0x8495a5u : 0xa66943u);
            var sand = Hex(alpine ? 0xc3dce1u : 0xe4bd85u);
            var throat = Hex(alpine ? 0xe2e9e1u : 0xf4d599u);
            var web = Hex(alpine ? 0x51578cu : 0xc5512fu);
            var rim = Hex(alpine ? 0xaad6cbu : 0x622d2cu);
            void Head() => b.Head(new Vector3(0,.807f,.643f),48);
            var tail = new Vector3(0,.703f,-.69f);
            int sides = b.Detail ? 30 : 12, folds = b.Detail ? 16 : alpine ? 8 : 4;
            int count = sides+folds, prior = -1;
            b.Tail(tail);
            int tip = b.Vertex(new Vector3(0,.382f,-1.654f),mask);

            void Section(Vector4 station)
            {
                float z = station.x;
                bool neck = z > .59f;
                bool whip = z < -.69f;
                if (neck) Head();
                else if (whip) b.Tail(tail);
                else b.Root();
                float weight = neck ? InverseLerp(.59f,.785f,z) : whip ? InverseLerp(-.69f,-1.29f,z) : 1;
                float lift = SmoothStep(0,1,InverseLerp(-.76f,.155f,z))
                    * SmoothStep(0,1,InverseLerp(.575f,.235f,z));
                float phase = 41*z + 1.8f*Sin(4*z);
                float ridge = Pow(.5f+.5f*Cos(phase),4);
                float crest = lift*(alpine ? .281f+.064f*ridge-.052f*Cos(9*z) : .397f+.041f*ridge);
                float opening = alpine ? .24f+.34f*lift : .24f;
                float sweep = -.077f*SmoothStep(0,1,InverseLerp(-.83f,-1.65f,z));
                int first = -1;
                for (int i=0;i<count;i++)
                {
                    // The Frostback folds its membrane into two thick ridges
                    // enclosing an insulated channel along the spine.
                    float cross = 2f*(i-sides)/folds-1;
                    float arc = i <= sides ? opening + (2*PI-2*opening)*i/sides
                        : cross*opening;
                    // Bring two narrow skin folds together at the jawline.
                    // Recessing their seam keeps the mouth part of the muzzle.
                    float jaw = b.Detail ? SmoothStep(0,1,InverseLerp(1.011f,1.106f,z)) : 0;
                    int lip = Min(i,sides-i)-8;
                    if (jaw>0 && Abs(lip)<=1)
                    {
                        float level = .773f+.011f*Cos(19*z);
                        float angle = Acos(Clamp((level-station.y)/station.w,-.43f,-.12f))+.061f*lip;
                        arc = Lerp(arc,i<sides/2 ? angle : 2*PI-angle,jaw);
                    }
                    float y = Cos(arc), x = -Sin(arc);
                    float rise = i <= sides ? 0 : 1-Abs(cross);
                    if(alpine && rise>0)
                        rise = Pow(1-Abs(2*rise-1),.72f)+.12f*Max(0,2*rise-1);
                    var point = new Vector3(sweep + station.z*x,station.y + station.w*y,z);
                    float bars = .5f+.5f*Cos(28*z+1.6f*y+Sin(6*z));
                    float stripe = 1-SmoothStep(0,1,InverseLerp(.038f,.19f,Abs(y-.19f-.083f*Sin(z*13))));
                    var coat = Color.Lerp(flank,scale,SmoothStep(0,1,InverseLerp(-.38f,.44f,y)));
                    coat = Color.Lerp(coat,mask,bars*bars*.61f*Clamp01(.52f+y));
                    coat = Color.Lerp(coat,neck ? throat : sand,SmoothStep(0,1,InverseLerp(-.31f,-.77f,y)));
                    coat = Color.Lerp(coat,sand,stripe*(neck ? .84f : .63f));
                    if (neck && z>.8f)
                    {
                        float cheek = InverseLerp(.32f,.045f,Abs(y-.10f))*InverseLerp(1.17f,.94f,z);
                        coat = Color.Lerp(coat,mask,cheek);
                        coat = Color.Lerp(coat,scale,InverseLerp(1.16f,1.25f,z));
                    }
                    if (lip==0 && jaw>0)
                    {
                        point.x *= 1-.09f*jaw;
                        coat = Color.Lerp(coat,Hex(0x231717),jaw);
                    }
                    if (rise>0 && lift>0)
                    {
                        float membrane = SmoothStep(0,1,InverseLerp(0,.16f,lift))*rise;
                        point.y += crest*rise;
                        if(alpine)
                            point.x -= cross*(.116f+.026f*Sin(phase))*membrane;
                        else
                        {
                            point.x += (.013f*Sin(10*z)*rise+.009f*Sin(phase))*membrane;
                            point.x *= 1-.45f*membrane+.30f*ridge*membrane;
                        }
                        point.z -= .088f*lift*rise*rise;
                        var pigment = Color.Lerp(web,sand,ridge*.72f+.085f*Sin(12*z));
                        pigment = Color.Lerp(pigment,rim,SmoothStep(0,1,InverseLerp(.70f,.96f,rise)));
                        coat = Color.Lerp(coat,pigment,Clamp01(membrane*3.4f));
                    }
                    int vertex = b.Vertex(point,coat,weight);
                    if (i==0) first=vertex;
                }
                for (int i=0;i<count;i++)
                {
                    int next=(i+1)%count;
                    if (prior<0) b.Triangle(tip,first+next,first+i);
                    else
                    {
                        b.Triangle(prior+i,prior+next,first+i);
                        b.Triangle(first+i,prior+next,first+next);
                    }
                }
                prior = first;
            }

            // Sample extra rings where the membrane folds. Both resolutions
            // share the same anatomical landmarks and attachment points.
            for (int i=0;i<spine.Length-1;i++)
            {
                var a=spine[Max(0,i-1)]; var l=spine[i];
                var r=spine[i+1]; var d=spine[Min(i+2,spine.Length-1)];
                bool sail = l.x >= -.89f && l.x < .596f;
                int steps = b.Detail ? (sail ? 6 : 2) : (sail ? 2 : 1);
                for (int j=0;j<steps;j++)
                {
                    float t=(float)j/steps;
                    Section(Vector4.Lerp(l,r,t*t*(3-2*t)) + .5f*t*(1-t)*((1-t)*(r-a)-t*(d-l)));
                }
            }
            Section(spine[^1]);
            int nose = b.Vertex(new Vector3(0,.801f,1.251f),scale);
            for (int i=0;i<count;i++) b.Triangle(nose,prior+i,prior+(i+1)%count);

            foreach (int side in new[]{-1,1})
            {
                Head();
                SailbackFace(b,side,scale,sand,mask);
                SailbackLeg(b,side,true,scale,flank,sand);
                SailbackLeg(b,side,false,scale,flank,sand);
            }
            b.Root();
        }

        static void SailbackFace(Body b,int side,Color scale,Color sand,Color mask)
        {
            Vector3 P(float x,float y,float z) => new(side*x,y,z);
            // Swept auditory vanes, broad at the ear canal and folded into
            // a narrow leading edge. The contrasting fold faces the muzzle.
            b.Tube(Vector3.up,b.Detail ? 14 : 6,
                new Node(P(.109f,.913f,.886f),.043f,.025f,mask),
                new Node(P(.163f,.956f,.848f),.054f,.034f,scale),
                new Node(P(.205f,.991f,.792f),.046f,.022f,scale),
                new Node(P(.255f,1.040f,.709f),.029f,.014f,sand),
                new Node(P(.274f,1.062f,.649f),.003f,.003f,mask));
            if (b.Detail)
            {
                var nostril = P(.100f,.856f,1.173f);
                var axis = P(.61f,.71f,.316f);
                b.Tube(Vector3.forward,12,
                    new Node(nostril-axis*.010f,.021f,.012f,scale),
                    new Node(nostril+axis*.004f,.020f,.011f,scale),
                    new Node(nostril+axis*.005f,.016f,.008f,Hex(0x19191b)));
            }
            // A pigmented eyelid encloses the bowed cornea. Iris fibres run
            // from a horizontal aperture out to a dark limbal ring.
            Vector3 normal = P(.93f,.27f,.24f).normalized;
            Vector3 u = Vector3.Cross(Vector3.up,normal).normalized;
            Vector3 v = Vector3.Cross(normal,u);
            var center = P(.165f,.906f,.955f);
            var dark = Hex(0x0c151b);
            var iris = Hex(b.World==3 ? 0xf1b455u : 0xdd832cu);
            dark.a=iris.a=.08f;
            int segments = b.Detail ? 32 : 10;
            int prior = -1;
            int pole = b.Vertex(center+normal*.028f,dark);
            void Ring(float width,float height,float depth,Color color,bool fleck=false)
            {
                int start = -1;
                for (int i=0;i<segments;i++)
                {
                    float a=2*PI*i/segments;
                    var p=center+normal*depth+u*(width*Cos(a))+v*(height*Sin(a));
                    var pigment=fleck ? Color.Lerp(color,mask,.32f*(.5f+.5f*Cos(15*a))) : color;
                    int vertex=b.Vertex(p,pigment);
                    if(i==0) start=vertex;
                }
                for (int i=0;i<segments;i++)
                {
                    int j=(i+1)%segments;
                    if (prior<0) b.Triangle(pole,start+i,start+j);
                    else
                    {
                        b.Triangle(prior+i,start+i,prior+j);
                        b.Triangle(prior+j,start+i,start+j);
                    }
                }
                prior=start;
            }
            Ring(.024f,.007f,.025f,dark);
            Ring(.026f,.011f,.024f,iris);
            if(b.Detail) Ring(.032f,.022f,.019f,iris,true);
            Ring(.036f,.029f,.013f,dark);
            if(b.Detail) Ring(.043f,.034f,.015f,mask);
            Ring(.052f,.041f,.005f,Color.Lerp(scale,sand,.32f));
            Ring(.066f,.057f,-.023f,scale);
        }

        static void SailbackLeg(Body b,int side,bool front,Color scale,Color flank,Color sand)
        {
            var hip = new Vector3(.158f*side,.745f,front ? .449f : -.570f);
            var knee = new Vector3(.234f*side,.390f,front ? .207f : -.340f);
            int index = (front ? 0 : 2)+(side>0 ? 1 : 0);
            var ankle = Foot(1,index)+Vector3.up*.066f;
            b.Leg(hip,knee,ankle,index);
            var horn = Hex(0x302829);
            float bend = front ? -1 : 1;
            float mass = front ? .94f : 1.06f;
            // The shoulder and haunch enter the rib cage above the joint,
            // leaving room for the elbow and hock to fold under the abdomen.
            Vector3 Upper(float x,float y,float z) => new(side*x,y,hip.z+bend*z);
            Vector3 Lower(float y,float z) => new(side*.241f,y,knee.z-bend*z);
            b.Tube(Vector3.right,b.Detail ? 16 : 7,
                new Node(Upper(.109f,.872f,-.024f),.016f,.028f,scale,0),
                new Node(Upper(.125f,.843f,-.006f),.067f,.096f,scale,0),
                new Node(Upper(.145f,.795f,.022f),.095f,.112f,scale,.10f),
                new Node(Upper(.165f,.738f,.056f),.109f*mass,.123f*mass,scale,.32f),
                new Node(Upper(.183f,.678f,.095f),.107f*mass,.122f*mass,flank,.52f),
                new Node(Upper(.201f,.609f,.142f),.098f*mass,.108f*mass,flank,.70f),
                new Node(Upper(.216f,.535f,.188f),.080f*mass,.088f*mass,flank,.81f),
                new Node(Upper(.226f,.463f,.218f),.065f,.073f,scale,.97f),
                new Node(Lower(.414f,.012f),.063f,.066f,scale),
                new Node(Lower(.368f,.015f),.057f,.059f,scale),
                new Node(Lower(.326f,.044f),.054f,.053f,scale),
                new Node(Lower(.280f,.105f),.043f,.044f,sand),
                new Node(Vector3.Lerp(knee,ankle,.65f),.029f,.032f,flank),
                new Node(Vector3.Lerp(knee,ankle,.87f),.032f,.036f,scale),
                new Node(ankle,.040f,.041f,horn),
                new Node(ankle+Vector3.down*.038f,.026f,.026f,horn));
            var basePoint = ankle-Vector3.up*.025f;
            b.Oval(basePoint,new Vector3(.062f,.041f,.078f),horn);
            // Three spreading digits take the load. Their keratin tips extend
            // beyond the toe pads so the footprint is legible in side view.
            for (int digit=-1;digit<=1;digit++)
            {
                var reach = new Vector3(digit*.061f,0,digit==0 ? .188f : .147f);
                b.Tube(Vector3.right,b.Detail ? 10 : 5,
                    new Node(basePoint+reach*.11f,.017f,scale),
                    new Node(basePoint+reach*.38f-Vector3.up*.004f,.030f,.034f,flank),
                    new Node(basePoint+reach*.65f-Vector3.up*.014f,.024f,.026f,scale),
                    new Node(basePoint+reach*.81f-Vector3.up*.013f,.019f,.020f,horn),
                    new Node(basePoint+reach-Vector3.up*.029f,.003f,horn));
            }
        }
    }
}
