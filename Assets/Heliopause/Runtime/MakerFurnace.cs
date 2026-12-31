using UnityEngine;
using static UnityEngine.Mathf;
using Kind=Heliopause.HullFinish.Kind;
using Aged=Heliopause.HullFinish.Place;

namespace Heliopause
{
    // The furnace of a home. Ore goes in under the lid, glows behind a thick
    // round window, and runs from a spout into a mould that comes out below.
    internal sealed class MakerFurnace : MakerModel
    {
        const int Shell=0, Dark=1, Steel=2, Rubber=3, Orange=4, Stone=5, Copper=6, Pit=7, Clear=8;
        const float Eye=690, Out=.26f, Fall=.150f;
        static readonly Vector3 Hinge=new(.285f,1.254f,-.215f);

        readonly Transform lid, drawer, pour;
        readonly Material lining, melt, stream, bars, haze, plate;
        readonly MeshRenderer ingots, air;
        readonly Light window, below, around;
        float fire, made, gulp=1, slide, stay, warm, clock, last, level, force;
        int recipe, poured;
        Substance matter=(Substance)255;

        internal MakerFurnace(Transform root) : base(root,new(new(0,.66f,0),new(.92f,1.32f,.76f)),true)
        {
            finishes=Coat();
            for(int i=0;i<Clear;i++) owned.Add(finishes[i]);
            finishes[Clear]=Glass("Furnace glass",new(.42f,.33f,.22f,.20f));

            Mouth=new(0,1.27f,0);
            Tray=new(0,.25f,.16f+Out);
            Part(root,"Furnace",Body,true);
            lid=Part(root,"Lid",Lid,true,Hinge);
            drawer=Part(root,"Mould",Mould,true);

            const float shelter=.86f;
            lining=Hot("Furnace lining",2,1,shelter);
            Hang("Furnace lining",Bricks,lining);
            melt=Hot("Furnace melt",3,1,shelter);
            Hang("Furnace melt",Pool,melt);
            stream=Hot("Furnace stream",4,Fall,shelter);
            pour=Node(root,"Stream",new(0,.392f,.16f));
            var fall=Shape("Furnace stream",Stream);
            Draw(pour,fall,false,stream).localBounds=new(Vector3.down*Fall*.5f,new(.08f,Fall,.08f));
            pour.gameObject.SetActive(false);

            bars=Hot("Fresh bars",0,.048f,shelter);
            var row=Node(drawer,"Bars",new(0,.206f,.16f));
            ingots=Draw(row,null,false,bars);
            ingots.enabled=false;

            haze=new Material(Resources.Load<Shader>("MakerHaze")){name="Furnace haze"};
            owned.Add(haze);
            var sheet=new Mesh{name="Furnace haze",vertices=new Vector3[]{new(-.32f,0,0),new(-.32f,.95f,0),new(.32f,.95f,0),new(.32f,0,0)},triangles=new[]{0,1,2,0,2,3}};
            sheet.bounds=new(new(0,.47f,0),new(.7f,1,.7f));
            owned.Add(sheet);
            air=Draw(Node(root,"Haze",new(0,1.27f,0)),sheet,false,haze);
            air.enabled=false;

            plate=Plate(new Vector3(-365,790,333)*.001f);
            // The light falls out of the window and out of the mould, never onto the front.
            window=Beam("Furnace light",new(0,.69f,.36f),new(0,.05f,1),5.5f,158);
            below=Beam("Pouring light",new(0,.33f,.30f),new(0,-.45f,1),2.2f,140);

            around=Shine(root,"Furnace bounce",new(0,.62f,1.0f),1.7f);

            Light Beam(string name,Vector3 at,Vector3 way,float range,float wide)
            {
                var light=Shine(root,name,at,range);
                light.type=LightType.Spot;
                light.spotAngle=wide;
                light.innerSpotAngle=wide*.12f;
                light.transform.localRotation=Quaternion.LookRotation(way);
                return light;
            }
            void Hang(string name,System.Func<MakerShape> make,Material m) => Draw(Node(root,name),Shape(name,make),false,m);
        }

        static Material[] Coat()
        {
            var coat=new Material[9];
            coat[Shell]=Worn("Furnace enamel",Kind.Paint,Aged.Machine,0x6d7a6c,.5f,.9f,0,.93f);
            coat[Dark]=Worn("Furnace casting",Kind.Paint,Aged.Machine,0x2b2e30,.55f,.7f,0,.93f);
            coat[Steel]=Worn("Furnace steel",Kind.Metal,Aged.Machine,0x9ba0a0,.38f,.5f,1,.93f);
            coat[Rubber]=Worn("Furnace cable",Kind.Rubber,Aged.Machine,0x1a1c1d,.6f,0);
            coat[Orange]=Worn("Furnace grip",Kind.Paint,Aged.Machine,0xc65f28,.44f,1);
            coat[Stone]=Worn("Furnace ceramic",Kind.Grit,Aged.Machine,0xb7a88f,.8f,0);
            coat[Copper]=Worn("Furnace bus",Kind.Metal,Aged.Machine,0xb87850,.36f,.3f,1);
            coat[Pit]=Worn("Furnace gap",Kind.Rubber,Aged.Machine,0x0a0a0a,.8f,0);
            // A closed room has little sky for bare metal to mirror.
            coat[Steel].SetFloat("_Metallic",.55f);
            return coat;
        }

        // The whole of it in one piece with the drawer in, for the place where it is
        // to stand and for its picture in the wheel. There the fire is lit.
        internal static Mesh Likeness(out Material[] used)
        {
            var coat=Coat();
            coat[Clear]=Worn("Furnace fire",Kind.Glaze,Aged.Machine,0xe0762e,.3f,0);
            var c=Body();
            c.Add(Lid(),Hinge);
            c.Add(Mould(),default);
            return c.Finish("Furnace",coat,out used);
        }

        // ------------------------------------------------------------ castings

        internal static void Ahead()
        {
            Ahead("Furnace",Body);
            Ahead("Lid",Lid);
            Ahead("Mould",Mould);
            Ahead("Furnace lining",Bricks);
        }

        static MakerCasting Body()
        {
            var c=new MakerCasting();
            for(int s=-1;s<=1;s+=2) for(int t=-1;t<=1;t+=2)
            {
                c.Box(Rubber,new(s*360,12,t*270),110,110,24,55,5,MakerCasting.Up);
                c.Box(Steel,new(s*360,32,t*270),64,64,20,32,4,MakerCasting.Up,.6f);
            }
            c.Slab(Dark,new(0,78,-4),new(900,76,716),34,10,.9f);
            // The mass of it, in four heavy pieces round the fire.
            c.Slab(Shell,new(0,560,-186),new(864,900,330),46,14,.6f);
            for(int s=-1;s<=1;s+=2)
            {
                c.Slab(Shell,new(s*365,560,155),new(130,900,356),30,12,.9f);
                c.Slab(Shell,new(s*236,690,140),new(136,344,330),10,3);
                c.Slab(Dark,new(s*297,300,140),new(10,268,330),6,2,.4f,.5f);
            }
            c.Slab(Shell,new(0,476,150),new(612,96,350),16,8,.8f);
            c.Slab(Shell,new(0,936,150),new(612,150,350),18,8,.8f);
            c.Slab(Dark,new(0,142,150),new(604,52,348),12,6,1);
            c.Slab(Stone,new(0,300,-16),new(590,262,12),8,3,0,0);
            c.Slab(Dark,new(0,426,140),new(590,8,330),4,2,0,.6f);
            // Bands hold it together, with a bolt at every corner.
            foreach(float y in new[]{452f,892})
            {
                c.Slab(Steel,new(0,y,336),new(876,34,10),6,2.5f,.7f);
                for(int s=-1;s<=1;s+=2)
                {
                    c.Slab(Steel,new(s*437,y,-10),new(10,34,690),6,2.5f,.6f);
                    foreach(float x in new[]{400f,322}) c.Bolt(Steel,Pit,new(s*x,y,340),22,Quaternion.identity);
                    foreach(float z in new[]{290f,0,-290}) c.Bolt(Steel,Pit,new(s*441,y,z),22,Quaternion.Euler(0,s*90,0));
                }
            }
            // The window: a flange, twelve bolts and the ring that holds the glass.
            var ahead=Quaternion.Euler(90,0,0);
            c.Turn(Dark,new(0,Eye,322),new Vector2[]{new(238,0),new(238,16),new(230,24),new(176,24),new(176,0)},64,ahead,.6f,.2f);
            for(int i=0;i<12;i++)
            {
                float t=(i+.5f)/12*2*PI;
                c.Bolt(Steel,Pit,new(Cos(t)*207,Eye+Sin(t)*207,345),25,Quaternion.identity);
            }
            c.Turn(Steel,new(0,Eye,334),new Vector2[]{new(172,0),new(172,30),new(164,38),new(140,38),new(130,30),new(128,8),new(128,-14)},64,ahead,.9f,.62f);
            c.Turn(Rubber,new(0,Eye,334),new Vector2[]{new(130,22),new(123,24),new(119,20),new(119,4)},64,ahead,0);
            c.Turn(Clear,new(0,Eye,340),new Vector2[]{new(124,8),new(0,11)},64,ahead,0);

            // The crown narrows to the collar of the mouth.
            c.Slab(Dark,new(0,1022,-8),new(848,26,684),40,8,.8f);
            c.Turn(Shell,new(0,1034,0),new Vector2[]{new(322,0),new(322,22),new(312,34),new(236,128),new(226,136)},64,default,.7f);
            c.Turn(Steel,new(0,1166,0),new Vector2[]{new(234,0),new(238,6),new(238,40),new(232,48),new(206,48)},64,default,.9f,.5f);
            c.Turn(Stone,new(0,1166,0),new Vector2[]{new(206,46),new(204,60),new(192,68),new(172,66),new(160,54)},64,default,0);
            for(int i=0;i<8;i++)
            {
                float t=(i+.5f)/8*2*PI;
                var way=Quaternion.Euler(0,90-t*Rad2Deg,0);
                c.Box(Shell,new(Cos(t)*286,1088,Sin(t)*286),18,92,86,5,3,way,1);
                c.Bolt(Steel,Pit,new(Cos(t)*322,1044,Sin(t)*322),18,way);
            }
            // The post that the lid turns on.
            c.Box(Dark,new(285,1130,-215),74,74,190,37,8,MakerCasting.Up,.6f);
            c.Box(Steel,new(285,1238,-215),56,56,28,28,4,MakerCasting.Up,.8f);

            // Ribs carry the heat off one side, the current comes in on the other.
            for(int i=0;i<11;i++) c.Slab(Dark,new(440,672,-230+i*44),new(34,360,9),6,3,.7f);
            c.Slab(Dark,new(-438,700,-150),new(40,300,250),12,6,.7f);
            for(int i=0;i<3;i++)
            {
                float z=-230+i*80;
                c.Slab(Copper,new(-444,560,z),new(16,120,34),4,2,.5f,.25f);
                c.Bolt(Steel,Pit,new(-452,530,z),18,Quaternion.Euler(0,-90,0));
                c.Rod(Rubber,new(-444,490,z),new(-444,120,z),26,3);
            }
            for(int i=0;i<4;i++) c.Bolt(Steel,Pit,new(-458,i<2?590:810,i%2==0?-250:-50),16,Quaternion.Euler(0,-90,0));
            // The spout.
            c.Turn(Stone,new(0,384,160),new Vector2[]{new(0,8),new(15,8),new(15,0),new(26,0),new(46,34),new(46,44)},32,default,0);
            c.Turn(Steel,new(0,404,160),new Vector2[]{new(52,0),new(58,4),new(58,20)},32,default,.4f,.8f);
            // Rails of the mould.
            for(int s=-1;s<=1;s+=2) c.Slab(Steel,new(s*276,176,150),new(24,14,340),4,2,1,.3f);
            return c;
        }

        // Its zero is the post beside the mouth.
        static MakerCasting Lid()
        {
            var c=new MakerCasting();
            var mid=new Vector3(-285,0,215);
            c.Turn(Dark,mid,new Vector2[]{new(0,-2),new(150,-2),new(196,2),new(204,10),new(204,30),new(196,38),new(120,44),new(0,46)},64,default,.8f,.45f);
            c.Turn(Steel,mid,new Vector2[]{new(208,8),new(212,12),new(212,26),new(208,30)},64,default,.8f,.5f);
            var way=mid.normalized;
            c.Box(Steel,mid*.5f+Vector3.up*50,54,24,mid.magnitude+40,8,5,Quaternion.LookRotation(way),.7f,.2f);
            c.Box(Steel,new(0,30,0),80,80,58,40,6,MakerCasting.Up,.7f);
            c.Bolt(Steel,Pit,new(0,60,0),34,Quaternion.Euler(-90,0,0));
            for(int s=-1;s<=1;s+=2) c.Bolt(Steel,Pit,mid+new Vector3(s*70,46,s*-52),22,Quaternion.Euler(-90,0,0));
            return c;
        }

        static MakerCasting Mould()
        {
            var c=new MakerCasting();
            c.Slab(Dark,new(0,196,160),new(520,18,300),8,3,.6f,.6f);
            for(int s=-1;s<=1;s+=2)
            {
                c.Slab(Dark,new(s*254,226,160),new(16,62,300),5,3,1,.5f);
                c.Slab(Dark,new(0,226,160+s*142),new(520,62,16),5,3,1,.5f);
                c.Slab(Dark,new(s*84,222,160),new(14,52,280),4,3,.9f,.6f);
                c.Slab(Steel,new(s*266,196,160),new(10,16,290),3,2,.8f);
            }
            c.Slab(Dark,new(0,222,160),new(500,52,14),4,3,.9f,.6f);
            // The runner under the spout feeds all six at once.
            c.Slab(Stone,new(0,252,160),new(400,7,30),4,2,0);
            c.Slab(Steel,new(0,222,314),new(560,92,12),12,4,.9f,.25f);
            c.Slab(Orange,new(0,256,318),new(440,10,12),4,3,1);
            for(int s=-1;s<=1;s+=2) for(int t=-1;t<=1;t+=2) c.Bolt(Steel,Pit,new(s*252,222+t*28,320),14,Quaternion.identity);
            return c;
        }

        // Fire brick round the chamber, and the throat below the mouth. The
        // third number says how near a spot lies to the fire.
        static MakerShape Bricks()
        {
            var s=new MakerShape();
            var stone=new Color(.42f,.31f,.22f,0);
            float eye=Eye*.001f;
            // Four courses of a round tunnel, each turned against the last.
            for(int k=0;k<4;k++)
                for(int i=0;i<14;i++)
                {
                    float t=(i+(k&1)*.5f)/14*2*PI, z=.055f+k*.075f, near=1-.22f*k;
                    var d=new Vector3(Cos(t),Sin(t),0);
                    var q=Quaternion.LookRotation(Vector3.forward,-d);
                    s.Bar(new Vector3(0,eye,z)+d*.186f,new(.079f,.044f,.071f),.002f,.004f,stone,p=>new(1,.18f,near*(.8f+.2f*Clamp01((.19f-new Vector2(p.x,p.y-eye).magnitude)/.05f)),0),q);
                }
            // The back wall.
            for(int row=-2;row<=2;row++)
                for(int i=-2;i<=2;i++)
                {
                    float x=(i+(row&1)*.5f)*.092f, y=row*.062f;
                    if(x*x+y*y>.036f) continue;
                    s.Bar(new(x,eye+y,-.012f),new(.087f,.030f,.057f),.002f,.004f,stone,p=>new(1,.18f,1,0),Quaternion.Euler(90,0,0));
                }
            s.Quad(new(.2f,eye-.2f,-.017f),new(.2f,eye+.2f,-.017f),new(-.2f,eye+.2f,-.017f),new(-.2f,eye-.2f,-.017f),stone,p=>new(1,.1f,.75f,0));
            // The throat.
            for(int k=0;k<3;k++)
                for(int i=0;i<16;i++)
                {
                    float t=(i+(k&1)*.5f)/16*2*PI, near=.55f+.2f*(2-k);
                    var d=new Vector3(Cos(t),0,Sin(t));
                    s.Bar(new Vector3(0,1.075f+k*.058f,0)+d*.198f,new(.072f,.040f,.054f),.002f,.004f,stone,p=>new(1,.18f,near,0),Quaternion.LookRotation(Vector3.up,-d));
                }
            int ring=s.Count;
            for(int i=0;i<24;i++) { float t=i/24f*2*PI; s.Add(new(Cos(t)*.2f,1.046f,Sin(t)*.2f),Vector3.up,stone,new(1,.2f,1.15f,0)); }
            for(int i=1;i<23;i++) s.Face(ring,ring+i+1,ring+i);
            return s;
        }

        static MakerShape Pool()
        {
            var s=new MakerShape();
            float y=(Eye-62)*.001f;
            int first=s.Count;
            const int n=20;
            for(int i=0;i<=n;i++) for(int j=0;j<=n;j++) s.Add(new(-.155f+.31f*i/n,y,-.01f+.33f*j/n),Vector3.up,Color.gray,new(1,.6f,1,0));
            for(int i=0;i<n;i++) for(int j=0;j<n;j++)
            {
                int a=first+i*(n+1)+j;
                s.Face(a,a+1,a+n+1);
                s.Face(a+1,a+n+2,a+n+1);
            }
            return s;
        }

        static MakerShape Stream()
        {
            var s=new MakerShape();
            const int rings=36, sides=10;
            for(int k=0;k<=rings;k++) for(int i=0;i<sides;i++)
            {
                float t=2*PI*i/sides, high=1-k/(float)rings;
                var d=new Vector3(Cos(t),0,Sin(t));
                s.Add(d*.0085f+Vector3.down*(Fall*(1-high)),d,Color.black,new(high,.8f,1,0));
                if(k==0) continue;
                int a=k*sides, b=a-sides, j=(i+1)%sides;
                s.Face(a+i,b+i,a+j);
                s.Face(a+j,b+i,b+j);
            }
            return s;
        }

        static MakerShape Row(Substance matter)
        {
            var s=new MakerShape();
            var (paint,gloss)=MakerGoods.Look(matter);
            for(int x=-1;x<=1;x++) for(int z=-1;z<=1;z+=2)
                s.Bar(new(x*.168f,0,z*.068f),new(.132f,.046f,.100f),-.007f,.003f,paint,p=>new(p.y/.048f,gloss,0,0));
            return s;
        }

        // -------------------------------------------------------------- motion

        // Seconds of melting that go into one mould.
        const float Batch=22;
        static readonly Color Ember=new(1,.30f,.07f), Flame=new(1,.50f,.17f);

        protected override void Move(in MakerState state,bool busy,float dt,bool close)
        {
            float step=Min(dt,.1f);
            // It takes a while to come to heat, and a minute to go dark.
            fire=MoveTowards(fire,state.Running ? .45f+.55f*Sqrt(state.Heat) : 0,dt/(state.Running ? 9 : 60));
            force=MoveTowards(force,state.Running ? state.Heat : 0,dt/4);

            // A charge is through when its share starts again from nothing. In a hot fire that takes
            // seconds, so as many of them go into one mould as fill it in a good while. It
            // comes out when it is full, when another metal follows and when the fire has no more.
            bool full=state.Recipe!=0 && state.Done>=1, through=last>.9f && (state.Recipe==0 || state.Done<last-.5f);
            int fit=1;
            if(state.Recipe!=0) fit=Clamp(CeilToInt(Batch*Furnace.KW*state.Heat/(3600*Furnace.Row(state).KWh)),1,12);
            if(through && (++poured>=fit || recipe!=state.Recipe)) { stay=fit>1 ? 4.5f : 8; poured=0; Finish(); }
            if(state.Running && state.Recipe!=0 && poured==0 && (recipe==0 || through)) gulp=0;
            float done=Min(1,(poured+state.Done)/fit);
            if(state.Recipe!=0 && stay<=0) Fill(MakerGoods.Of(state.Kind,state.Recipe).Material ?? Substance.Steel);
            (last,recipe)=(state.Recipe==0 ? 0 : state.Done,state.Recipe);

            stay=MoveTowards(stay,0,dt);
            slide=MoveTowards(slide,stay>1.5f || full ? 1 : 0,dt/1.5f);
            drawer.localPosition=Vector3.forward*(Out*SmoothStep(0,1,slide));
            if(stay>0 || full) level=1;
            else if(slide<=0) level=Abs(level-done)>.3f ? done : MoveTowards(level,done,dt*Max(.03f,1.5f/Batch));
            made=level;

            gulp=MoveTowards(gulp,1,dt/3.4f);
            lid.localRotation=Quaternion.Euler(0,-74*SmoothStep(0,1,Min(gulp,1-gulp)*4),0);

            // Slow swells with a little flicker on them. Never a strobe.
            float swell=.86f+.14f*Sin(Time.time*.9f)*Sin(Time.time*.37f+1)+.10f*(PerlinNoise(Time.time*2.6f,7)-.5f);
            float glow=fire*swell;
            Burn(window,(1.5f+2.9f*force)*glow*glow,Color.Lerp(Ember,Flame,.4f*fire+.6f*force));
            Burn(around,(.07f+.13f*force)*glow*glow,Flame);
            if(air.enabled!=fire>.06f) air.enabled=fire>.06f;
            haze.SetFloat(Heat,Clamp01(fire*1.2f-.06f));
            // White hot only with all its power.
            lining.SetFloat(Warm,fire*(.93f+.07f*swell)*(1+.24f*force));
            melt.SetFloat(Warm,fire*(1+.28f*force));

            // Now and then a stroke runs into the mould, and with all its power hardly a pause between them.
            bool can=busy && fire>.55f && stay<=0 && slide<=0;
            clock=can || clock is >0 and <3.1f ? clock+step : 0;
            if(clock>Lerp(14,3.4f,force)) clock=can ? .001f : 0;
            float run=clock>0 && clock<3 ? Clamp01(clock/.16f)*Clamp01((3-clock)/.35f) : 0;
            if(pour.gameObject.activeSelf!=run>0) pour.gameObject.SetActive(run>0);
            sound.Stream(run>0,dt,fire,slide);
            stream.SetFloat(Cut,1-Clamp01(clock/.17f)-.001f);
            stream.SetFloat(Heat,Clamp01((3-clock)/.35f));
            pour.localScale=new(1+.8f*force,1,1+.8f*force);
            Burn(below,(.8f*run*swell+.5f*warm*warm)*(1-slide),Flame);
            plate.SetFloat(Heat,work);
            plate.SetFloat(Warm,MoveTowards(plate.GetFloat(Warm),state.Running && state.Starved ? 1 : 0,dt));
            plate.SetFloat(Cut,state.Done);

            // What has just come in is bright. In the open it goes dark in some seconds.
            bool any=made>.004f && matter!=(Substance)255;
            if(ingots.enabled!=any) ingots.enabled=any;
            warm=MoveTowards(warm,run>0 ? .66f : slide>.5f ? 0 : any && state.Running ? .45f : 0,dt*(run>0 ? .5f : slide>.5f ? .05f : .06f));
            bars.SetFloat(Cut,Min(made,.9995f));
            bars.SetFloat(Warm,warm);
            bars.SetFloat(Heat,0);
        }

        void Fill(Substance now)
        {
            if(now==matter) return;
            matter=now;
            ingots.GetComponent<MeshFilter>().sharedMesh=Shape("Bars of "+now,() => Row(now));
        }
    }
}
