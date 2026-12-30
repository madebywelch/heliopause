using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class HeldTools
    {
        // Twenty litres of light oil in the hand. The can hangs upright from its bar,
        // whatever the eye looks at. To fill it, the weighted strainer drops into the
        // puddle on a clear hose, and the oil is seen on its way up.
        // Grams belong to PoolStore and Inventory. Nothing here counts them.
        internal sealed class OilCan : System.IDisposable
        {
            // The frame of the can: X to its front, Y up, origin in the middle of the bar.
            // The wrist comes in from the side and leaves the litres in sight.
            internal static readonly Quaternion Glove=Quaternion.Euler(12,0,0)*FreightCase.Glove;
            internal static readonly Vector3 Head=new(.128f,.030f,0);
            internal static readonly Quaternion Reader=Quaternion.LookRotation(new Vector3(Cos(38*Deg2Rad),-Sin(38*Deg2Rad),0));
            internal static readonly Pose Glass=new(Head-Reader*Vector3.forward*.0208f,Reader);
            internal static readonly Vector3 Port=new(.180f,-.030f,0);
            internal static readonly Vector3 Filler=new(-.127f,-.046f,0);
            static readonly Vector3 Rest=new(.196f,-.262f,0);
            static readonly Vector3 Centre=new(0,-.2f,0), Half=new(.18f,.27f,.083f);
            const float Neck=.082f, Bore=.014f;
            // Metres a second, and metres of hose in one repeat of the pattern.
            const float Flow=1.5f, Repeat=.36f;
            const int Rings=36, Sides=10, Waves=14, Spokes=28;

            readonly HeldTools tools;
            readonly Expedition game;
            readonly Transform item, foot, pool;
            readonly Mesh strainer, hose, ripple;
            readonly Material clear, crude;
            readonly Texture2D bubbles;
            readonly Vector3[] tube=new Vector3[(Rings+1)*(Sides+1)], round=new Vector3[(Rings+1)*(Sides+1)];
            readonly Vector2[] strip=new Vector2[(Rings+1)*(Sides+1)];
            readonly Vector3[] film=new Vector3[(Waves+1)*(Spokes+1)], slope=new Vector3[(Waves+1)*(Spokes+1)];
            readonly Vector3[] line=new Vector3[Rings+1];
            // The oil in the hose reaches from tail to front, measured from the strainer.
            float reach, front, tail, run, stir;
            Vector3 lying, lyingUp=Vector3.up;

            internal OilCan(HeldTools tools,Transform item)
            {
                (this.tools,this.item,game)=(tools,item,tools.game);
                item.localRotation=Quaternion.Inverse(Glove);
                bubbles=Bubbles();
                clear=new Material(tools.finishes[Rubber]) { name="Clear hose" };
                clear.SetColor("_BaseColor",Color.white);
                clear.SetFloat("_Metallic",0);
                clear.SetFloat("_Smoothness",.86f);
                clear.SetTexture("_BaseMap",bubbles);
                crude=new Material(tools.finishes[Rubber]) { name="Disturbed oil" };
                crude.SetColor("_BaseColor",new Color(.011f,.008f,.008f).gamma);
                crude.SetFloat("_Metallic",0);
                crude.SetFloat("_Smoothness",.88f);
                strainer=new Casting().Strainer(tools.finishes,out var paints);
                foot=Part("Strainer",strainer,paints);
                hose=Lattice("Suction hose",tube,Rings,Sides);
                Part("Suction hose",hose,clear);
                ripple=Lattice("Stirred oil",film,Waves,Spokes);
                pool=Part("Stirred oil",ripple,crude);
                pool.gameObject.SetActive(false);
            }

            Transform Part(string name,Mesh mesh,params Material[] paints)
            {
                var part=Child(item,name);
                part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                var draw=part.gameObject.AddComponent<MeshRenderer>();
                draw.sharedMaterials=paints;
                draw.shadowCastingMode=ShadowCastingMode.Off;
                return part;
            }

            // Rows of points, each row closed on itself.
            static Mesh Lattice(string name,Vector3[] points,int rows,int across)
            {
                var order=new int[rows*across*6];
                for(int r=0,k=0;r<rows;r++)
                for(int c=0;c<across;c++)
                {
                    int a=r*(across+1)+c, b=a+across+1;
                    order[k++]=a; order[k++]=a+1; order[k++]=b;
                    order[k++]=a+1; order[k++]=b+1; order[k++]=b;
                }
                var mesh=new Mesh { name=name };
                mesh.MarkDynamic();
                mesh.vertices=points;
                mesh.triangles=order;
                // The shape changes every frame and stays within reach of the arm.
                mesh.bounds=new Bounds(Vector3.zero,Vector3.one*8);
                return mesh;
            }

            // Left half: the empty hose. Right half: dark oil, thin and amber where gas comes along.
            static Texture2D Bubbles()
            {
                const int wide=32, tall=128;
                var pixels=new Color32[wide*tall];
                for(int y=0;y<tall;y++)
                for(int x=0;x<wide;x++)
                {
                    float v=(float)y/tall, u=(x%16)/16f, gas=0;
                    for(int i=0;i<4;i++)
                    {
                        float at=(i*.25f+.06f*Sin(i*2.4f)+1)%1, size=.035f+.035f*((i*3)%4)/3f;
                        float along=Abs(v-at); along=Min(along,1-along)/size;
                        float side=(u-.5f-.18f*Sin(i*1.9f))/.34f;
                        gas=Max(gas,1-SmoothStep(.55f,1,along*along+side*side));
                    }
                    var oil=Color.Lerp(new Color(.30f,.13f,.03f),new Color(1,.80f,.42f),gas);
                    pixels[y*wide+x]=x<wide/2?new Color(.60f,.64f,.62f):oil;
                }
                var image=new Texture2D(wide,tall,TextureFormat.RGBA32,true) { name="Oil in a hose",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear };
                image.SetPixels32(pixels);
                image.Apply(true,true);
                return image;
            }

            internal void Tick(float dt)
            {
                bool filling=game.Cutter.FillingOil && !game.Paused;
                float level=game.Pack.Store.Slots[game.Pack.CanisterSlot].OilLevel;
                Hang(level,dt);
                Suck(filling,dt);
                Read(level);
            }

            void Hang(float level,float dt)
            {
                ref float lift=ref tools.lift;
                lift=MoveTowards(lift,1,dt*game.HandSpeed/.24f);
                float raised=SmoothStep(0,1,lift);
                var cam=game.eyes;
                var eye=cam.transform;
                float half=Tan(cam.fieldOfView*Deg2Rad*.5f), span=Min(half/.5f,half*cam.aspect/.86f), scale=Min(1,.78f*span);
                float sway=SmoothStep(0,1,game.Feet.Gait), phase=game.Feet.StridePhase*PI, give=game.Settings.Motion;
                var up=game.Feet.Stance*Vector3.up;
                var ahead=Vector3.ProjectOnPlane(game.transform.forward,up).normalized;
                var level0=Quaternion.LookRotation(ahead,up);
                // Looking down brings the hand to the hip. Nobody lifts this to look at the sky.
                float pitch=Max(-6,Asin(Clamp(-Vector3.Dot(eye.forward,up),-1,1))*Rad2Deg);
                float bow=Clamp01(pitch/60);
                var grip=new Vector3(Min(.33f,.30f*span),
                    half*(-.27f-.75f*(1-raised)+.016f*sway*Sin(2*phase)),.56f);
                // A full can pulls the shoulder down and swings slower.
                var heave=game.Feet.Heave;
                grip+=new Vector3(heave.x-.6f*game.Feet.Trail,-.4f*heave.magnitude,.8f*heave.z)*(.045f*give);
                grip+=new Vector3(-.03f*reach,-.022f*level,.03f*reach)+(Vector3)game.Tremor*.009f;
                grip=Quaternion.Inverse(eye.rotation)*level0*Quaternion.Euler(pitch,0,0)*grip;
                var turn=level0*Quaternion.Euler((5+7*level)*give*heave.z+7*reach,0,2.2f*(1-.4f*level)*sway*Cos(phase)-6*give*heave.x)*
                    Quaternion.Euler(0,-62-10*bow+5*give*game.Feet.Trail,0);
                turn=Quaternion.Inverse(eye.rotation)*turn;
                // Legs and ground may touch the bottom of it. A wall in front pushes it back.
                tools.Retract(eye,grip,turn,new(Half.x,.09f,Half.z),new(0,.02f,0),scale,dt);
                float close=Max(.5f,tools.clearance);
                grip*=close;
                tools.MeetHandle(ref grip,ref turn);
                tools.mount.localPosition=grip;
                tools.mount.localScale=Vector3.one*(scale*close);
                tools.mount.localRotation=turn*Glove;
                bool pouring=tools.PosePour(level);
                tools.hand.Pose((int)Tool.Canister,raised,scale,.3f,placed:pouring);
            }

            void Suck(bool filling,float dt)
            {
                reach=MoveTowards(reach,filling?1:0,dt*(filling?6:3.2f));
                float size=item.lossyScale.x;
                if(filling)
                {
                    // It is dragged after the eye, not nailed to it.
                    bool fresh=lying==Vector3.zero || stir<=0;
                    float pull=fresh?1:1-Exp(-9*dt);
                    lying=Vector3.Lerp(lying,game.Cutter.Sip,pull);
                    lyingUp=Vector3.Slerp(lyingUp,game.Cutter.SipUp,pull).normalized;
                }
                bool sunk=filling && reach>=1;
                stir=MoveTowards(stir,sunk?1:0,dt*(sunk?5:1.6f));

                // The strainer falls in a bow and stands leaning where it lies.
                float out_=SmoothStep(0,1,reach);
                var rest=item.TransformPoint(Rest);
                var up=game.Feet.Stance*Vector3.up;
                var across=Vector3.ProjectOnPlane(rest-lying,lyingUp).normalized;
                float shake=stir*.004f*Sin(Time.time*31);
                var at=Vector3.Lerp(rest,lying-lyingUp*.012f+across*shake,out_)+up*(.22f*out_*(1-out_)*4*.5f);
                var stand=Quaternion.FromToRotation(Vector3.up,(lyingUp+across*.55f).normalized);
                foot.SetPositionAndRotation(at,Quaternion.Slerp(item.rotation,stand,out_));
                foot.localScale=Vector3.one*Lerp(1,1/Max(.01f,size),out_);

                float length=Lay(size);
                if(filling)
                {
                    if(tail>0) { front=0; tail=0; }
                    if(sunk) front=Min(length,front+Flow*1.6f*dt);
                }
                else if(front>0)
                {
                    // The last of it runs up into the can.
                    front=length;
                    tail+=Flow*1.6f*dt;
                    if(tail>=length || reach<=0) front=tail=0;
                }
                if(!game.Paused) run=(run+Flow*dt/Repeat)%1;
                Wrap(length,size);
                Stir(dt);
            }

            // From the strainer to the port, hanging a little through.
            float Lay(float size)
            {
                Vector3 a=foot.TransformPoint(0,Neck,0), d=item.TransformPoint(Port);
                float gap=(d-a).magnitude;
                Vector3 b=a+foot.up*(.32f*gap), c=d+item.right*Max(.05f*size,.24f*gap)-foot.up*(.04f*gap);
                float length=0;
                for(int i=0;i<=Rings;i++)
                {
                    float t=(float)i/Rings, s=1-t;
                    line[i]=item.InverseTransformPoint(a*(s*s*s)+b*(3*s*s*t)+c*(3*s*t*t)+d*(t*t*t));
                    if(i>0) length+=(line[i]-line[i-1]).magnitude*size;
                }
                return length;
            }

            void Wrap(float length,float size)
            {
                var side=Vector3.forward;
                float s=0, step=length/Rings;
                for(int i=0;i<=Rings;i++)
                {
                    var way=(line[Min(Rings,i+1)]-line[Max(0,i-1)]).normalized;
                    side=Vector3.ProjectOnPlane(side,way).normalized;
                    var over=Vector3.Cross(way,side);
                    if(i>0) s+=(line[i]-line[i-1]).magnitude*size;
                    bool wet=front>0 && s<=front+step*.5f && s>=tail;
                    for(int k=0;k<=Sides;k++)
                    {
                        float a=2*PI*k/Sides;
                        var d=side*Cos(a)+over*Sin(a);
                        int n=i*(Sides+1)+k;
                        tube[n]=line[i]+d*Bore;
                        round[n]=d;
                        // Half a turn mirrors the other half, so the pattern closes without a seam.
                        float u=Abs(2f*k/Sides-1);
                        strip[n]=new Vector2((wet?.53f:.03f)+.44f*u,s/Repeat-run);
                    }
                }
                hose.vertices=tube;
                hose.normals=round;
                hose.uv=strip;
            }

            // Rings run inward to the strainer, where the oil goes down.
            void Stir(float dt)
            {
                bool seen=stir>0;
                if(pool.gameObject.activeSelf!=seen) pool.gameObject.SetActive(seen);
                if(!seen) return;
                const float wide=.21f;
                float size=Max(.01f,item.lossyScale.x), t=Time.time;
                pool.SetPositionAndRotation(lying,Quaternion.FromToRotation(Vector3.up,lyingUp));
                pool.localScale=Vector3.one/size;
                for(int i=0;i<=Waves;i++)
                {
                    float r=(float)i/Waves;
                    for(int k=0;k<=Spokes;k++)
                    {
                        float a=2*PI*(k%Spokes)/Spokes, edge=1+.07f*Sin(3*a+1)+.05f*Sin(5*a+t*.7f);
                        float fade=(1-r)*stir, turn=34*r+7.5f*t+.5f*Sin(2*a);
                        // The rim dives under the ground, so that no edge shows.
                        float high=.0045f*fade*Sin(turn)+.005f*(1-r*r)-.010f*r*r*r-.006f*(1-stir);
                        float lean=.0045f*fade*Cos(turn)*34-.010f*r-.030f*r*r;
                        var d=new Vector3(Cos(a),0,Sin(a));
                        int n=i*(Spokes+1)+k;
                        film[n]=d*(r*wide*edge)+Vector3.up*high;
                        slope[n]=(Vector3.up-d*(lean/wide)).normalized;
                    }
                }
                ripple.vertices=film;
                ripple.normals=slope;
            }

            void Read(float level)
            {
                var type=game.avionics.Typeface;
                type.RequestCharactersInTexture("0123456789. L",64);
                tools.ink.mainTexture=type.material.mainTexture;
                var oil=tools.oil;
                oil.Text(0,17,$"{20*level:0.0} L",14,White,true);
                oil.Bar(-45,-9,90,9,Grid);
                if(level>0) oil.Bar(-45,-9,90*level,9,Amber);
                for(int i=1;i<4;i++) oil.Bar(-45+22.5f*i,-9,1,9,CabinLight.Hull);
                oil.Present();
            }

            public void Dispose()
            {
                foreach(var o in new Object[] { strainer,hose,ripple,clear,crude,bubbles }) if(o) Object.Destroy(o);
            }
        }
    }
}
