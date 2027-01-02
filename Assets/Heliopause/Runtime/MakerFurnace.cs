using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using Kind=Heliopause.HullFinish.Kind;
using Aged=Heliopause.HullFinish.Place;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The electric furnace of a home. Ore lies in the tray, slides down a chute into an open
    // pot, and a copper coil round the pot melts it. A full pot runs out below into the
    // drawer of bars. Castings are in millimetres. The pilot stands at +Z and sees +X on the left.
    internal sealed class MakerFurnace : MakerModel
    {
        const int Shell=0, Dark=1, Steel=2, Rubber=3, Orange=4, Stone=5, Copper=6, Pit=7, Rim=8, Surfaces=9;
        // The pot, its melt when only the heel is left and when it is full, and how far the drawer comes out.
        static readonly Vector3 Pot=new(150,0,20);
        const float Heel=.712f, Brim=.834f, Out=.20f, Fall=.113f;
        // The middle of the front of the head and how far it leans back. The glass lies in it.
        static readonly Vector3 Face=new(0,1318,212);
        static readonly Quaternion Lean=Quaternion.Euler(-18,0,0);
        const int Lumps=9, Bars=6;
        const float SlotWidth=82, BarHeight=.064f; // Slot pitch in mm, mesh height in metres.

        readonly Transform drawer, pour, bath, charge;
        readonly Material lining, melt, coil, stream, cold, hot, ore, chunk, haze;
        readonly MeshRenderer pool, air, laid, poured, heap, lumps;
        readonly Light bay, front, below;
        readonly Panel screen;
        readonly Material ink;
        readonly Font type;
        float fire, force, level, slide, drop=1, tap, fresh, last, sky=-1, told;
        bool filled, powered;
        int recipe, batches, bright, total, shownRevision=-1;
        Matter fed=(Matter)255;
        ItemStore store, shownStore;
        // The bars that lie in the drawer, the newest at the end.
        readonly List<Substance> row=new();

        // Quest marks also need these points before the model comes into view.
        internal static readonly Vector3 Inlet=new(-.285f,.86f,.42f), Outlet=new(0,.25f,.16f+Out);

        internal MakerFurnace(Transform root) : base(root,new(new(0,.75f,0),new(.92f,1.5f,.76f)),true)
        {
            finishes=Coat();
            owned.AddRange(finishes);
            Mouth=Inlet;
            Tray=Outlet;
            Part(root,"Furnace",Body,true);
            drawer=Part(root,"Furnace drawer",Drawer,true);

            coil=Hot("Furnace coil",0,1,.6f);
            Draw(Node(root,"Coil"),Shape("Furnace coil",Winding),false,coil);
            lining=Hot("Furnace lining",2,1,.6f);
            Draw(Node(root,"Lining"),Shape("Furnace lining",Lining),false,lining);
            melt=Hot("Furnace melt",3,1,.6f);
            bath=Node(root,"Melt",new(Pot.x*.001f,Heel,Pot.z*.001f));
            pool=Draw(bath,Shape("Furnace melt",Pool),false,melt);
            pool.enabled=false;

            stream=Hot("Furnace stream",4,Fall,.6f);
            pour=Node(root,"Stream",new(.150f,.318f,.150f));
            Draw(pour,Shape("Furnace stream",Stream),false,stream).localBounds=new(Vector3.down*Fall*.5f,new(.08f,Fall,.08f));
            pour.gameObject.SetActive(false);

            ore=Hot("Ore in the tray",0,1,.6f);
            heap=Draw(Node(root,"Ore in the tray",new(-.285f,.806f,.405f)),Own("Ore in the tray"),false,ore);
            chunk=Hot("Ore in the pot",0,1,.6f);
            charge=Node(root,"Ore in the pot");
            lumps=Draw(charge,Own("Ore in the pot"),false,chunk);
            cold=Hot("Bars",0,BarHeight,.6f);
            hot=Hot("Fresh bars",0,BarHeight,.6f);
            laid=Draw(Node(drawer,"Bars",new(0,.206f,.16f)),Own("Bars"),false,cold);
            poured=Draw(Node(drawer,"Fresh bars",new(0,.206f,.16f)),Own("Fresh bars"),false,hot);
            foreach(var thing in new[]{heap,lumps,laid,poured}) thing.enabled=false;

            haze=new Material(Resources.Load<Shader>("MakerHaze")){name="Furnace haze"};
            owned.Add(haze);
            var sheet=Own("Furnace haze");
            // Below the rising air, a horizontal sheet just inside the ceramic lip.
            const float foot=.94f, lip=.862f-foot, radius=.158f;
            sheet.vertices=new Vector3[]{
                new(-.32f,0,0),new(-.32f,.95f,0),new(.32f,.95f,0),new(.32f,0,0),
                new(-radius,lip,-radius),new(-radius,lip,radius),new(radius,lip,radius),new(radius,lip,-radius)};
            sheet.triangles=new[]{0,1,2,0,2,3,4,5,6,4,6,7};
            sheet.bounds=new(new(0,.43f,0),new(.7f,1.06f,.7f));
            air=Draw(Node(root,"Haze",Pot*.001f+Vector3.up*foot),sheet,false,haze);
            air.enabled=false;

            // No lamp casts a shadow here. So one stays inside the bay and the other only
            // shines ahead, or the wall behind the furnace would be lit through its back.
            // Keep both sources under the steel so the top of the rim faces away from them.
            bay=Shine(root,"Furnace glow",Pot*.001f+Vector3.up*Heel,.62f);
            front=Shine(root,"Furnace light",new(.150f,Heel,.10f),4.5f);
            front.type=LightType.Spot;
            front.spotAngle=128;
            front.innerSpotAngle=30;
            front.transform.localRotation=Quaternion.LookRotation(new(.05f,-.25f,1));
            below=Shine(root,"Pouring light",new(.15f,.31f,.24f),.8f);

            if(game && game.avionics)
            {
                var glass=Node(root,"Furnace screen",(Face+Lean*Vector3.forward*9.5f)*.001f);
                glass.localRotation=Lean*Quaternion.Euler(0,180,0);
                type=game.avionics.Typeface;
                ink=new Material(game.avionics.Graphics);
                owned.Add(ink);
                screen=new Panel(glass,type,ink);
                works.Add(glass.GetComponent<MeshRenderer>());
                Font.textureRebuilt+=Rebuilt;
            }
        }

        Mesh Own(string name)
        {
            var mesh=new Mesh{name=name};
            owned.Add(mesh);
            return mesh;
        }

        void Rebuilt(Font font) { if(font==type) told=0; }
        protected override void Closing()
        {
            if(screen==null) return;
            Font.textureRebuilt-=Rebuilt;
            screen.Dispose();
        }

        internal bool Close => near;
        internal Transform PoweredGlass => powered?screen?.Mount:null;

        // What the screen says belongs to HomeField. Only somebody near can read it.
        internal void Tell(HomeSite site,ushort id,float dt)
        {
            if(!powered || screen==null || (told-=dt)>0) return;
            var eye=screen.Mount.InverseTransformPoint(game.eyes.transform.position);
            bool reflections=game.Settings.reflections;
            told=reflections && eye.sqrMagnitude<9 ? 1f/15 : .25f;
            float sun=InverseLerp(-.1f,.3f,game.Sun.Direction.y);
            HomeField.DrawFire(screen,type,ink,site,id,eye,sun,reflections);
        }

        // What lies in it, and how much of the sky its place shuts out, from 0 to 1.
        internal void Hold(ItemStore store,float dim,bool supplied)
        {
            powered=supplied;
            if(screen!=null && screen.Mount.gameObject.activeSelf!=powered)
            {
                screen.Mount.gameObject.SetActive(powered);
                told=0;
            }
            this.store=store;
            if(sky==dim) return;
            sky=dim;
            float shelter=Lerp(.30f,.86f,dim/.75f);
            foreach(var m in finishes) m.SetFloat(Shelter,shelter);
            finishes[Pit].SetFloat(Shelter,Max(shelter,.8f));
            foreach(var m in new[]{lining,melt,coil,stream,cold,hot,ore,chunk}) m.SetFloat(Shelter,shelter);
        }
        static readonly int Shelter=Shader.PropertyToID("_Shelter");

        static Material[] Coat()
        {
            var coat=new Material[Surfaces];
            coat[Shell]=Worn("Furnace enamel",Kind.Paint,Aged.Entry,0xc4bca9,.44f,0);
            coat[Dark]=Worn("Furnace casting",Kind.Oxide,Aged.Entry,0x3a4145,.45f,0);
            coat[Steel]=Worn("Furnace steel",Kind.Metal,Aged.Entry,0xb4b8b8,.34f,0,.8f);
            coat[Rubber]=Worn("Furnace rubber",Kind.Rubber,Aged.Entry,0x1b1d1f,.6f,0);
            coat[Orange]=Worn("Furnace grip",Kind.Paint,Aged.Entry,0xd2662a,.42f,0);
            coat[Stone]=Worn("Furnace ceramic",Kind.Grit,Aged.Entry,0xb7a88f,.8f,0);
            coat[Copper]=Worn("Furnace copper",Kind.Metal,Aged.Entry,0xc07a4c,.32f,0,.9f);
            coat[Pit]=Worn("Furnace gap",Kind.Rubber,Aged.Entry,0x08090a,.8f,0);
            coat[Rim]=Worn("Furnace rim",Kind.Grit,Aged.Entry,0x211c19,.95f,0);
            return coat;
        }

        // The whole of it in one piece with the drawer in, for the place where it is
        // to stand and for its picture in the wheel. There the pot is full and hot.
        internal static Mesh Likeness(out Material[] used)
        {
            const int Fire=Surfaces;
            var coat=new Material[Surfaces+1];
            Coat().CopyTo(coat,0);
            coat[Fire]=Worn("Furnace fire",Kind.Glaze,Aged.Machine,0xe0762e,.3f,0);
            var c=Body();
            c.Add(Drawer(),default);
            for(int i=0;i<Turns;i++)
            {
                var ring=new Vector2[13];
                for(int k=0;k<13;k++) { float t=k/12f*2*PI; ring[k]=new(Round+Wire*Sin(t),-Wire*Cos(t)); }
                c.Turn(Copper,Pot+Vector3.up*(Low+(i+.5f)*Pitch),ring,48,default,.2f);
            }
            c.Turn(Fire,Pot+Vector3.up*(Brim*1000-6),new Vector2[]{new(158,0),new(0,6)},48,default,0);
            return c.Finish("Furnace",coat,out used);
        }

        // ------------------------------------------------------------ castings

        internal static void Ahead()
        {
            Ahead("Furnace",Body);
            Ahead("Furnace drawer",Drawer);
            Ahead("Furnace coil",Winding);
            Ahead("Furnace lining",Lining);
        }

        static MakerCasting Body()
        {
            var c=new MakerCasting();
            for(int s=-1;s<=1;s+=2) for(int t=-1;t<=1;t+=2)
            {
                c.Box(Rubber,new(s*360,12,t*270),110,110,24,55,5,MakerCasting.Up);
                c.Box(Steel,new(s*360,32,t*270),64,64,20,32,4,MakerCasting.Up,.6f);
            }
            // The foot with the place of the drawer, and the counter over it.
            c.Slab(Dark,new(0,78,-4),new(900,76,716),34,10,.9f);
            for(int s=-1;s<=1;s+=2)
            {
                c.Slab(Shell,new(s*363,226,-4),new(156,220,690),24,9,.8f);
                c.Slab(Steel,new(s*279,180,150),new(12,14,340),4,2,1);
            }
            c.Slab(Pit,new(0,226,-180),new(580,220,300),8,3,0);
            c.Slab(Dark,new(0,354,-4),new(890,36,706),24,8,.9f);
            // The tap under the pot.
            c.Turn(Stone,new(150,314,150),new Vector2[]{new(0,8),new(15,8),new(15,0),new(26,0),new(40,24)},32,default,0);

            // Where the cable goes in, low on the side: a collar and a rubber gland as wide as the cable (HomeField.FurnaceLead).
            var side=Quaternion.Euler(0,-90,0);
            var outwards=Quaternion.Euler(0,0,90);
            c.Box(Dark,new(-446,230,-40),190,170,22,28,6,side,.6f);
            for(int s=-1;s<=1;s+=2) for(int t=-1;t<=1;t+=2) c.Bolt(Steel,Pit,new(-457,230+t*62,-40+s*72),18,side);
            c.Turn(Steel,new(-450,230,-40),new Vector2[]{new(62,0),new(62,38),new(57,44),new(54,44),new(50,40),new(50,8)},48,outwards,.7f);
            c.Turn(Orange,new(-450,230,-40),new Vector2[]{new(64,14),new(66,16),new(66,28),new(64,30),new(61,30)},48,outwards,.8f);
            c.Turn(Rubber,new(-450,230,-40),new Vector2[]{new(51,38),new(46,58),new(36,64),new(29,64),new(27.5f,60),new(27.5f,8)},48,outwards,0);
            c.Box(Pit,new(-459,230,-40),60,60,6,30,1,side,0);

            // The cabinet with the power for the coil. Ore lies in the tray before it.
            c.Slab(Shell,new(-285,762,-4),new(300,784,690),26,10,.7f);
            for(int i=0;i<7;i++) c.Slab(Pit,new(-285,440+i*30,341.5f),new(210,12,5),5,1,0);
            c.Slab(Pit,new(-285,900,341.5f),new(220,190,5),14,1,0);
            const float x=-285, y=800, back=335, ahead=480, mid=(back+ahead)*.5f, deep=ahead-back;
            c.Slab(Steel,new(x,y,mid),new(236,12,deep),6,3,.9f);
            for(int s=-1;s<=1;s+=2)
            {
                c.Slab(Steel,new(x+s*112,y+44,mid),new(12,92,deep),5,3,.9f);
                // What carries the tray.
                c.Slab(Dark,new(x+s*80,y-30,375),new(14,50,74),5,3,.6f);
            }
            c.Slab(Shell,new(x,y+44,ahead-8),new(256,108,20),12,5,.8f);
            c.Slab(Orange,new(x,y+90,ahead+4),new(146,18,20),8,5,1);
            for(int i=0;i<13;i++) c.Slab(Dark,new(-448,850,(i-6)*44-10),new(34,420,9),6,3,.7f);

            // The bay of the pot: a back with ribs, one cheek, a post and a rail before it.
            c.Slab(Dark,new(150,762,-318),new(570,784,44),10,4,.5f);
            for(int i=0;i<9;i++) c.Slab(Dark,new(-50+i*50,762,-292),new(10,700,20),4,2,.5f);
            c.Slab(Shell,new(405,762,-230),new(62,784,220),18,8,.7f);
            c.Rod(Steel,new(408,368,212),new(408,1215,212),40,4,.6f);
            c.Box(Dark,new(408,380,212),74,74,18,37,5,MakerCasting.Up,.7f);
            c.Rod(Steel,new(-138,440,318),new(420,440,318),24,3,.8f);
            c.Rod(Steel,new(408,366,318),new(408,440,318),24,3,.8f);

            // The pot on its foot, what holds the coil, and the two bars that feed it.
            c.Turn(Dark,Pot+Vector3.up*372,new Vector2[]{new(250,0),new(250,36),new(240,48),new(0,48)},64,default,.6f);
            c.Turn(Stone,Pot+Vector3.up*418,new Vector2[]{new(188,0),new(200,14),new(200,440)},64,default,0);
            c.Turn(Rim,Pot+Vector3.up*418,new Vector2[]{new(200,440),new(190,456),new(170,456),new(160,444)},64,default,0);
            c.Turn(Stone,Pot+Vector3.up*418,new Vector2[]{new(160,444),new(160,262),new(0,260)},64,default,0);
            for(int i=0;i<4;i++)
            {
                float t=(i*90+45)*Deg2Rad;
                c.Slab(Dark,Pot+new Vector3(Cos(t)*257,618,Sin(t)*257),new(26,400,26),6,3,.5f);
            }
            foreach(float h in new[]{Low,Low+Turns*Pitch})
            {
                c.Slab(Copper,new(-108,h,20),new(66,44,24),5,3,.4f);
                c.Bolt(Steel,Pit,new(-108,h,32),20,Quaternion.identity);
            }

            // The chute from the cabinet over the rim of the pot.
            var slope=Quaternion.Euler(0,0,-24);
            c.Slab(Pit,new(-134,1002,20),new(4,120,150),10,1,0);
            c.Box(Steel,new(-76,962,20),148,8,130,3,2,slope,1);
            for(int s=-1;s<=1;s+=2) c.Box(Steel,new Vector3(-76,962,20+s*64)+slope*Vector3.up*18,148,40,7,4,2,slope,.9f);

            // The hood, whose head leans back and carries the screen.
            Vector3 On(float a,float b,float d) => Face+Lean*new Vector3(a,b,d);
            c.Box(Shell,On(0,0,-85),884,336,170,26,10,Lean,.7f);
            c.Box(Dark,On(0,0,2),720,258,8,12,3,Lean,.5f);
            c.Box(Pit,On(0,0,5),690,234,6,6,1,Lean,0);
            for(int s=-1;s<=1;s+=2) for(int t=-1;t<=1;t+=2) c.Bolt(Steel,Pit,On(s*408,t*134,0),18,Lean);
            c.Slab(Shell,new(0,1318,-140),new(884,336,430),30,12,.7f);
            c.Slab(Dark,new(0,1156,-20),new(850,24,560),16,6,.6f);
            for(int i=0;i<12;i++) c.Slab(Dark,new(-275+i*50,1490,-150),new(12,26,300),5,3,.7f);
            return c;
        }

        static MakerCasting Drawer()
        {
            var c=new MakerCasting();
            c.Slab(Dark,new(0,196,160),new(520,18,300),8,3,.6f);
            for(int s=-1;s<=1;s+=2)
            {
                c.Slab(Dark,new(s*254,226,160),new(16,62,300),5,3,1);
                c.Slab(Dark,new(0,226,160+s*142),new(520,62,16),5,3,1);
                c.Slab(Steel,new(s*267,196,160),new(10,16,290),3,2,.8f);
            }
            for(int i=1;i<Bars;i++)
                c.Slab(Dark,new((i-Bars*.5f)*SlotWidth,216,160),new(6,26,268),2,1,.9f);
            // The runner under the tap feeds all six moulds at the foot of the bars.
            c.Slab(Stone,new(0,203,150),new(440,6,26),3,1,0);
            c.Slab(Shell,new(0,222,316),new(556,104,18),14,5,.8f);
            c.Slab(Orange,new(0,266,328),new(360,18,20),8,5,1);
            return c;
        }

        // ------------------------------------------------------- what gets hot

        const float Round=230, Wire=17, Low=462, Pitch=52;
        const int Turns=6;

        // One tube from the lower bar round the pot to the upper one.
        static MakerShape Winding()
        {
            var s=new MakerShape();
            var paint=HullFinish.Rgb(0xc07a4c);
            paint.a=.9f;
            const int sides=12, steps=48*Turns;
            for(int k=0;k<=steps;k++)
            {
                float t=PI+k/48f*2*PI;
                var way=new Vector3(Cos(t),0,Sin(t));
                var at=(Pot+way*Round+Vector3.up*(Low+k/48f*Pitch))*.001f;
                for(int i=0;i<sides;i++)
                {
                    float a=i*2*PI/sides;
                    var n=way*Cos(a)+Vector3.up*Sin(a);
                    s.Add(at+n*(Wire*.001f),n,paint,new(0,.62f,0,0));
                    if(k==0) continue;
                    int here=k*sides, back=here-sides, j=(i+1)%sides;
                    s.Face(back+i,back+j,here+i);
                    s.Face(back+j,here+j,here+i);
                }
            }
            return s;
        }

        // The inside of the pot over the melt. Pass the height of the lip to the shader.
        static MakerShape Lining()
        {
            var s=new MakerShape();
            var stone=new Color(.42f,.31f,.22f,0);
            var heights=new[]{.680f,.862f};
            for(int k=0;k<heights.Length;k++) for(int i=0;i<=48;i++)
            {
                float t=i/48f*2*PI;
                var d=new Vector3(Cos(t),0,Sin(t));
                s.Add(Pot*.001f+d*.1585f+Vector3.up*heights[k],-d,stone,new(1,.18f,heights[1],0));
                if(k==0 || i==0) continue;
                int a=k*49+i, b=a-49;
                s.Face(b-1,b,a-1);
                s.Face(b,a,a-1);
            }
            return s;
        }

        static MakerShape Pool()
        {
            var s=new MakerShape();
            int mid=s.Add(Vector3.zero,Vector3.up,Color.gray,new(1,.6f,1,0));
            for(int i=0;i<=48;i++)
            {
                float t=i/48f*2*PI;
                s.Add(new Vector3(Cos(t),0,Sin(t))*.158f,Vector3.up,Color.gray,new(1,.6f,1,0));
                if(i>0) s.Face(mid,mid+1+i,mid+i);
            }
            return s;
        }

        static MakerShape Stream()
        {
            var s=new MakerShape();
            const int rings=20, sides=10;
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

        // ------------------------------------------------------- what lies in it

        static void Rock(MakerShape s,Matter of,Vector3 at,float size,int seed)
        {
            List<Vector3> points=new(), normals=new();
            List<int> faces=new();
            Rubble.Lump(points,normals,faces,at,Quaternion.Euler(seed*47,seed*83,seed*31),new Vector3(1,.8f,.9f)*size,0,seed);
            var (rock,mineral,metal,smooth)=Wares.Look(of);
            // Every third shows the mineral. Charcoal is made of nuts.
            bool rich=of!=Matter.Air && seed%3==1;
            var paint=HullFinish.Rgb(of==Matter.Air?0x6b4a2cu:rich?mineral:rock);
            paint.a=rich?metal*.6f:0;
            int first=s.Count;
            for(int i=0;i<points.Count;i++) s.Add(points[i],normals[i],paint,new(0,rich?smooth*.8f:.2f,0,0));
            for(int i=0;i<faces.Count;i+=3) s.Face(first+faces[i],first+faces[i+1],first+faces[i+2]);
        }

        static void Fill(MeshRenderer on,MakerShape s)
        {
            on.enabled=s.Count>0;
            if(s.Count>0) s.Into(on.GetComponent<MeshFilter>().sharedMesh);
        }

        // One lump for a few, a heap for many, in the colours of what really lies in the tray.
        void Heap()
        {
            int sum=0;
            foreach(var slot in store.Slots) sum+=Pieces(slot);
            var s=new MakerShape();
            int count=Min(sum,Lumps);
            for(int i=0;i<count;i++)
            {
                int place=(int)((i+.5f)/count*sum);
                var of=Matter.Air;
                foreach(var slot in store.Slots)
                {
                    int n=Pieces(slot);
                    if(place<n) { of=Stuff.Ore(slot.Item); break; }
                    place-=n;
                }
                bool top=i>=6;
                var at=top?new Vector3((i-7)*.055f,.066f,.004f):new Vector3((i%3-1)*.066f,.024f,i<3?-.034f:.030f);
                Rock(s,of,at,.031f+.006f*Repeat(i*.618f,1),i+1);
            }
            Fill(heap,s);

            static int Pieces(in ItemStack slot) => slot.Empty?0:Stuff.IsOre(slot.Item)?slot.Count:slot.Item==Inventory.Tool.Keepnut?(slot.Count+99)/100:0;
        }

        // What the store holds in bars, up to what the drawer has room for.
        int Count(List<Substance> into=null)
        {
            int sum=0;
            foreach(var slot in store.Slots)
            {
                if(slot.Empty || !Stuff.IsMaterial(slot.Item)) continue;
                sum+=slot.Count;
                for(int i=0;into!=null && i<slot.Count && into.Count<Bars;i++) into.Add(Stuff.Made(slot.Item));
            }
            return sum;
        }

        void Lay()
        {
            bright=Min(bright,row.Count);
            Fill(laid,Row(0,row.Count-bright));
            Fill(poured,Row(row.Count-bright,row.Count));
        }
        MakerShape Row(int from,int to)
        {
            var s=new MakerShape();
            for(int i=from;i<to;i++)
            {
                var (paint,gloss)=MakerGoods.Look(row[i]);
                float x=(i-(Bars-1)*.5f)*SlotWidth*.001f;
                s.Bar(new(x,0,0),new(.072f,BarHeight,.252f),.010f,.003f,paint,p=>new(p.y/BarHeight,gloss,0,0));
            }
            return s;
        }

        // -------------------------------------------------------------- motion

        // Seconds of melting that fill the pot, and seconds in which it runs out.
        const float Batch=22, Pouring=3;
        static readonly Color Flame=new(1,.46f,.15f);

        protected override void Move(in MakerState state,bool busy,float dt,bool close)
        {
            float step=Min(dt,.1f);
            // The coil follows the current. The melt takes a while to come to heat and a minute to go dark.
            force=busy ? MoveTowards(force,state.Heat,dt/1.5f) : 0;
            fire=MoveTowards(fire,busy ? .45f+.55f*Sqrt(state.Heat) : 0,dt/(busy ? 9 : 60));

            // A charge is through when its share starts again from nothing. In a hot fire that takes
            // seconds, so as many of them go into one pot as fill it in a good while.
            bool full=state.Finished, through=last>.9f && (state.Recipe==0 || state.Done<last-.5f);
            int fit=1;
            if(state.Recipe!=0) fit=Clamp(CeilToInt(Batch*Furnace.KW*state.Heat/(3600*Furnace.Row(state).KWh)),1,12);
            if(through && (++batches>=fit || recipe!=state.Recipe)) { tap=Pouring; filled=false; batches=0; }
            else if(state.Recipe==0) batches=0;
            if(state.Recipe!=0 && (recipe==0 || through)) drop=0;
            (last,recipe)=(state.Recipe==0 ? 0 : state.Done,state.Recipe);

            // The drawer goes in to be filled and stands out while there is something in it to take.
            Stock();
            if(powered) slide=MoveTowards(slide,tap>0 || row.Count==0 ? 0 : 1,dt/1.1f);
            drawer.localPosition=Vector3.forward*(Out*SmoothStep(0,1,slide));
            bool runs=tap>0 && slide<=0;
            if(runs) tap=Max(0,tap-step);
            float run=runs ? Clamp01((Pouring-tap)/.16f)*Clamp01(tap/.35f) : 0;
            if(runs) level=Min(level,tap/Pouring);
            else if(tap<=0) level=MoveTowards(level,full ? 1 : state.Recipe==0 ? 0 : Min(1,(batches+state.Done)/fit),dt/4);
            // Once it has been used a heel of metal stays in the pot.
            if(state.Recipe!=0) pool.enabled=true;
            bath.localPosition=new(bath.localPosition.x,Lerp(Heel,Brim,level),bath.localPosition.z);

            // Slow swells with a little flicker on them. Never a strobe.
            float swell=.90f+.10f*Sin(Time.time*.9f)*Sin(Time.time*.37f+1)+.06f*(PerlinNoise(Time.time*2.6f,7)-.5f);
            float glow=fire*swell;
            coil.SetFloat(Warm,.62f*force);
            lining.SetFloat(High,bath.localPosition.y);
            lining.SetFloat(Warm,fire*(.66f+.18f*force));
            melt.SetFloat(Warm,fire*(1+.28f*force));
            Burn(bay,(.9f+1.3f*force)*glow*glow,Flame);
            Burn(front,(.9f+1.7f*force)*glow*glow,Flame);
            if(air.enabled!=fire>.06f) air.enabled=fire>.06f;
            haze.SetFloat(Heat,Clamp01(fire*1.2f-.06f));

            // Ore slides down the chute and sinks while it melts.
            bool sinks=state.Recipe!=0 && state.Done<.85f && tap<=0;
            if(busy && tap<=0) drop=MoveTowards(drop,1,dt/.8f);
            if(lumps.enabled!=sinks && lumps.GetComponent<MeshFilter>().sharedMesh.vertexCount>0) lumps.enabled=sinks;
            if(sinks)
            {
                var of=Furnace.Row(state).Main;
                if(of!=fed)
                {
                    fed=of;
                    chunk.SetFloat("_Kind",of==Matter.Iron?6:0);
                    var s=new MakerShape();
                    for(int i=0;i<4;i++) Rock(s,of,new Vector3(Cos(i*1.7f)*.052f,.008f*i,Sin(i*1.7f)*.052f),.036f,i+3);
                    Fill(lumps,s);
                }
                float melted=SmoothStep(0,1,state.Done/.85f);
                Vector3 chute=new(-.09f,1.0f,.02f), lip=new(.0f,.945f,.02f), rest=bath.localPosition+Vector3.up*(.012f-.055f*melted);
                charge.localPosition=drop<.5f ? Vector3.Lerp(chute,lip,drop*2) : Vector3.Lerp(lip,rest,(drop*2-1)*(drop*2-1));
                charge.localScale=Vector3.one*(Lerp(.62f,1,drop)*(1-.35f*melted));
                chunk.SetFloat(Warm,fire*.9f*Clamp01(state.Done*1.8f));
            }

            if(pour.gameObject.activeSelf!=run>0) pour.gameObject.SetActive(run>0);
            sound.Stream(run>0,dt,fire,slide);
            stream.SetFloat(Cut,1-Clamp01((Pouring-tap)/.17f)-.001f);
            stream.SetFloat(Heat,Clamp01(tap/.35f));
            // What has just come in is bright. In the open it goes dark in some seconds.
            fresh=runs ? .75f : MoveTowards(fresh,0,dt*.05f);
            hot.SetFloat(Cut,tap>0 ? Clamp01(1-tap/Pouring)*.9995f : 1);
            hot.SetFloat(Warm,fresh);
            Burn(below,.8f*run*swell+.45f*fresh*fresh,Flame);
        }

        // Bars belong to the store as soon as they are made. Those still in the pot do not
        // lie in the drawer yet, and what somebody takes is gone at once.
        void Stock()
        {
            if(store==null) return;
            bool pending=batches>0;
            bool changed=shownStore!=store || shownRevision!=store.Revision;
            if(changed)
            {
                (shownStore,shownRevision)=(store,store.Revision);
                Heap();
            }
            int now=Count();
            sound.Bars(now);
            if(tap>0)
            {
                if(filled || slide>0) return;
                filled=true;
                // As much as has been made since, the newest at the end.
                int more=Clamp(now-total,1,Bars);
                total=now;
                row.Clear();
                Count(row);
                bright=Min(more,row.Count);
                Lay();
            }
            else if(pending ? now<row.Count : changed || now!=total)
            {
                if(!pending) total=now;
                row.Clear();
                Count(row);
                Lay();
            }
        }
    }
}
