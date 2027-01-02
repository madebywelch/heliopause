using UnityEngine;
using static UnityEngine.Mathf;
using Kind=Heliopause.HullFinish.Kind;
using Aged=Heliopause.HullFinish.Place;

namespace Heliopause
{
    // The printer of a ship. A chamber behind two sliding panes, a bridge on four
    // spindles that rises with the work, and beside it the feed. The pilot stands
    // at +Z and sees the chamber on the left, at +X.
    internal sealed class MakerPrinter : MakerModel
    {
        const int Shell=0, Dark=1, Steel=2, Rubber=3, Orange=4, Liner=5, Bronze=6, Pit=7, Strip=8, Clear=9;
        // Millimetres. The middle of the chamber, its floor, and how far the bed comes out.
        const float Cx=90, Mid=205, Bed=140, Out=175;
        // The cross rail runs this far over the tip of the head, and the head rests up here.
        const float Over=.086f, Rest=.262f;

        readonly Transform upper, lower, bed, frame, bridge, head, screw, flap, thing;
        readonly Transform[] spindles=new Transform[4];
        readonly MeshFilter body;
        readonly MeshRenderer growing;
        readonly Material metal, hose, strip;
        readonly Light room, spark;
        readonly bool focused;
        // A canister that pays for a refill stands here, and a line leads from it into the printer.
        readonly Pose stand;
        // The bar of the canister over its feet. Its litres face the pilot, its pump the wall.
        static readonly Pose Bar=new(new(0,.476f,0),Quaternion.Euler(0,90,0));
        Transform can;
        GameObject running;
        System.Action<float> fill;
        MakerThing now;
        int wanted=-1;
        bool told=true;
        float made, open, slide, heat, white, amber, lit, share, feed, gulp=1;
        // Power for its lamps and small drives. A print can wait for more while this is there.
        bool live;
        readonly Panel screen;
        internal Transform LitScreen => live ? screen?.Mount : null;
        readonly Font type;
        readonly Material ink;
        ItemStore tray;
        HomePower supply;
        bool redraw=true;
        (int recipe,int layers,int seconds,int revision,bool running,bool low,int watts,int charge,bool preview) reading;
        Vector3 tip;
        protected override float Voice => .92f+.16f*Sin(share*2*PI)*Sin(share*2*PI);

        internal MakerPrinter(Transform root,Pose? stand=null,bool home=false,bool focused=false) : base(root,new(new(0,.335f,.205f),new(.82f,.67f,.41f)),false)
        {
            this.focused=focused;
            this.stand=stand.GetValueOrDefault();
            if(stand is {} place) sound.FitCanister(place.position,Way[^1]*.001f);
            finishes=new Material[10];
            finishes[Shell]=Surface("Printer enamel",Kind.Paint,Aged.Entry,0xc4bca9,.44f,.5f);
            finishes[Dark]=Surface("Printer casting",Kind.Oxide,Aged.Entry,0x3a4145,.40f,.7f);
            finishes[Dark].SetFloat("_Relief",.03f);
            finishes[Steel]=Surface("Printer steel",Kind.Metal,Aged.Entry,0xb4b8b8,.30f,.4f,1);
            finishes[Rubber]=Surface("Printer seal",Kind.Rubber,Aged.Entry,0x1b1d1f,.6f,0);
            finishes[Orange]=Surface("Printer grip",Kind.Paint,Aged.Entry,0xd2662a,.42f,.8f);
            finishes[Liner]=Surface("Printer liner",Kind.Paint,Aged.Entry,0x4b4f50,.62f,.3f);
            finishes[Bronze]=Surface("Printer bronze",Kind.Metal,Aged.Entry,0xb98a55,.34f,.3f,1);
            finishes[Pit]=Surface("Printer gap",Kind.Rubber,Aged.Entry,0x08090a,.8f,0);
            if(home)
                for(int i=Shell;i<=Pit;i++) finishes[i].SetFloat("_Wear",0);
            finishes[Strip]=strip=Lamp("Printer work light",new(.55f,.52f,.47f));
            finishes[Clear]=Glass("Printer glass",new(.02f,.03f,.03f,.10f));

            // The first furnace of a home shall not cost a frame.
            MakerFurnace.Ahead();

            Tray=new Vector3(Cx,Bed,Mid+Out)*.001f;
            Mouth=new(-.26f,.485f,.40f);
            Part(root,"Printer",Case,true);
            upper=Part(root,"Upper pane",() => Sash(362,288),false);
            lower=Part(root,"Lower pane",() => Sash(377,122),false);
            bed=Part(root,"Bed",Tablet,false);
            frame=Part(root,"Lift frame",Frame,false);
            bridge=Part(frame,"Bridge",Bridge,false);
            head=Part(bridge,"Head",Head,false);
            for(int i=0;i<4;i++) spindles[i]=Part(root,"Spindle",Spindle,false,new Vector3(Cx+(i%2==0?-1:1)*237,122,i<2?58:340)*.001f);
            screw=Part(root,"Feed screw",Feed,false,new Vector3(-262,128,368)*.001f);
            flap=Part(root,"Mouth flap",Flap,false,new Vector3(-262,592,388)*.001f);

            metal=Hot("Printed metal",0,.2f,.86f);
            thing=Node(bed,"Printed thing",new Vector3(Cx,Bed,Mid)*.001f);
            growing=Draw(thing,null,false,metal);
            body=thing.GetComponent<MeshFilter>();
            growing.enabled=false;

            hose=Hot("Printer hose",1,1,.86f);
            var tube=Shape("Printer hose",Hose);
            Draw(Node(root,"Hose"),tube,false,hose).localBounds=new(new Vector3(Cx,310,Mid)*.001f,new Vector3(520,420,380)*.001f);

            room=Shine(root,"Printer light",new Vector3(Cx,455,250)*.001f,1.7f);
            spark=Shine(head,"Molten light",focused?new Vector3(0,.042f,.014f):new Vector3(0,.035f,.085f),focused?.125f:.8f);

            if(game && game.avionics)
            {
                var glass=Node(root,"Printer screen",new Vector3(Cx,550,407)*.001f);
                glass.localRotation=Quaternion.Euler(0,180,0);
                type=game.avionics.Typeface;
                ink=new Material(game.avionics.Graphics);
                owned.Add(ink);
                screen=new Panel(glass,type,ink);
                works.Add(glass.GetComponent<MeshRenderer>());
                Font.textureRebuilt+=Rebuilt;
            }

            tip=new Vector3(Cx-130,Bed+Rest*1000,110)*.001f;
        }

        void Pour(in MakerState state,bool busy)
        {
            if(state.Can==0) { if(can && can.gameObject.activeSelf) can.gameObject.SetActive(false); return; }
            if(!can)
            {
                can=Node(root,"Canister at the printer");
                var at=Bar.GetTransformedBy(stand);
                var body=Node(can,"Canister",at.position);
                body.localRotation=at.rotation;
                var (mesh,finish)=game.Tools.Real(Inventory.Tool.Canister);
                Draw(body,mesh,true,finish);
                fill=game.Tools.Glazed(body);
                owned.Add(body.GetChild(0).GetComponent<MeshFilter>().sharedMesh);
                Part(can,"Oil line "+stand.position,Line,false);
                running=Part(can,"Oil in the line "+stand.position,Oil,false).gameObject;
            }
            if(!can.gameObject.activeSelf) can.gameObject.SetActive(true);
            if(running.activeSelf!=busy) running.SetActive(busy);
            float left=state.Can-1+Print.Table[state.Recipe-1].OilGrams*(1-made);
            fill(Min(1,left/ItemStack.OilCapacity));
        }

        // ------------------------------------------------------------ castings

        // From the printer into the filler neck, which faces the pilot: out of the cheek, or down out of the foot.
        Vector3[] Way
        {
            get
            {
                var at=Bar.GetTransformedBy(stand);
                var cap=1000*(at.position+at.rotation*HeldTools.OilCan.Filler);
                return stand.position.y<0 ? new Vector3[]{new(cap.x,11,cap.z),cap} : new Vector3[]{new(Sign(cap.x)*398,cap.y+45,375),new(cap.x,cap.y+45,cap.z),cap};
            }
        }
        MakerCasting Line()
        {
            var c=new MakerCasting();
            var way=Way;
            c.Rod(Bronze,way[0],way[0]+(way[1]-way[0]).normalized*14,22,2);
            c.Rod(Bronze,way[^1]+(way[^2]-way[^1]).normalized*8,way[^1]+(way[^1]-way[^2]).normalized*8,20,2);
            Tube(c,Clear,12);
            return c;
        }
        MakerCasting Oil()
        {
            var c=new MakerCasting();
            Tube(c,Pit,8);
            return c;
        }
        // Both rods of a bend reach a little past it, so that no gap shows at the corner.
        void Tube(MakerCasting c,int finish,float d)
        {
            var way=Way;
            for(int i=1;i<way.Length;i++)
            {
                var on=(way[i]-way[i-1]).normalized*(d*.4f);
                c.Rod(finish,way[i-1]-(i>1?on:default),way[i]+(i+1<way.Length?on:default),d,1.5f,0);
            }
        }

        internal const float HomeScale=2;
        internal static readonly Vector3 HomeOffset=new(0,0,-.205f*HomeScale);

        internal static Mesh Likeness(Material[] home,out Material[] used)
        {
            var c=Case();
            c.Add(Tablet(),default);
            c.Add(Flap(),new(-.262f,.592f,.388f));
            var mesh=c.Finish("Printer",new[]{home[2],home[0],home[4],home[0],home[3],home[7],home[1],home[5],home[6],home[11]},out used);
            var points=mesh.vertices;
            for(int i=0;i<points.Length;i++) points[i]=points[i]*HomeScale+HomeOffset;
            mesh.vertices=points;
            mesh.RecalculateBounds();
            return mesh;
        }

        internal void Show(in MakerState state,bool live,float dt)
        {
            this.live=live;
            Show(state,dt);
        }
        float held=-1;
        internal void Receive(ItemStore store,in MakerState state,HomePower power,float dt)
        {
            if(tray!=store) redraw=true;
            tray=store;
            supply=power;
            float kg=store.Kg;
            if(held>=0 && kg>held) gulp=0;
            held=kg;
            Show(state,!power.Dark,dt);
        }

        void Rebuilt(Font font) { if(font==type) redraw=true; }

        protected override void Closing()
        {
            if(screen==null) return;
            Font.textureRebuilt-=Rebuilt;
            screen.Dispose();
        }

        // Four seconds of measured print load. Leave unobserved time blank.
        readonly int[] samples=new int[41];
        int count;
        float elapsed;
        void Sample(int watts,float dt)
        {
            elapsed+=dt;
            if(count>0 && elapsed<.1f) return;
            elapsed=dt>.2f?0:Max(0,elapsed-.1f);
            if(count==samples.Length)
            {
                bool flat=true;
                foreach(int sample in samples) if(sample!=watts) { flat=false; break; }
                if(flat) return;
                count--;
                System.Array.Copy(samples,1,samples,0,count);
            }
            samples[count++]=watts;
            redraw=true;
        }

        void Trace(int watts)
        {
            for(int i=0;i<=8;i++) screen.Bar(112+i*14,-34,.65f,44,CabinLight.Rule);
            for(int i=0;i<=3;i++) screen.Bar(112,-56+i*14.67f,112,.65f,CabinLight.Rule);
            int peak=Max(1,watts);
            for(int i=0;i<count;i++) peak=Max(peak,samples[i]);
            Vector2 point=new(224,-55+39f*watts/peak);
            screen.Circle(point,1.4f,2.8f,CabinLight.Sounding);
            for(int i=count-2;i>=0;i--)
            {
                Vector2 next=new(224-2.8f*(count-1-i),-55+39f*samples[i]/peak);
                screen.Line(point,next,1.2f,CabinLight.Sounding);
                point=next;
            }
        }

        // Project the nozzle paths onto the glass, looking slightly down on the part.
        void Preview(int layers,Color accent)
        {
            const int total=MakerThing.Layers;
            Vector2 centre=new(-169,0);
            for(int i=0;i<total;i++)
            {
                float angle=i*2*PI/total;
                Vector2 radial=new(Sin(angle),Cos(angle));
                screen.Line(centre+radial*63,centre+radial*(i%6==0?69:66),1.3f,i<layers?accent:CabinLight.Rule);
            }
            if(now==null || layers==0) return;
            var size=now.Mesh.bounds.size;
            float scale=Min(91/Max(.001f,size.x),68/Max(.001f,now.High+size.z*.23f));
            for(int k=0;k<layers;k++)
            {
                float y=8+scale*now.High*((k+.5f)/total-.5f);
                Vector2 Project(Vector2 p) => new(centre.x-p.x*scale,y-p.y*.23f*scale);
                int start=k*MakerThing.Stops;
                var last=Project(now.Path[start]);
                for(int j=2;j<=MakerThing.Stops;j+=2)
                {
                    var p=now.Path[start+j%MakerThing.Stops];
                    var end=Project(p);
                    screen.Line(last,end,k==layers-1?1.55f:.8f,k==layers-1?accent:p.y>=0?CabinLight.Rain:CabinLight.Rule);
                    last=end;
                }
            }
        }

        void Readout(in MakerState state,bool close,float dt)
        {
            if(screen==null) return;
            if(screen.Mount.gameObject.activeSelf!=live) screen.Mount.gameObject.SetActive(live);
            if(!live || !close) { count=0; return; }

            bool home=supply!=null;
            int layers=FloorToInt(state.Done*MakerThing.Layers);
            bool low=state.Running && (state.Starved || state.Heat<=0);
            int watts=0;
            float left=0;
            if(state.Running)
            {
                ref readonly var row=ref Print.Table[state.Recipe-1];
                watts=RoundToInt((float)row.KW*state.Heat*1000);
                if(state.Heat>0) left=(1-state.Done)*row.Seconds/state.Heat;
            }
            Sample(watts,dt);
            int seconds=left>0?Max(1,CeilToInt(left)):0;
            // Swift's bus meter already includes the energy paid through Give.
            int charge=home?(supply.Capacity>0?supply.Percent:-1):
                Clamp(RoundToInt(game.Power.Percent-(float)(game.Power.NetKW*left/36d/PowerSupply.CapacityKWh)),0,100);
            var next=(state.Recipe,layers,seconds,state.Waiting?tray.Revision:0,state.Running,low,watts,charge,now!=null);
            if(!redraw && reading==next) return;
            reading=next;

            string status=state.Finished?"READY":state.Waiting?"ORDERED":low?"LOW POWER":state.Running?"PRINTING":"IDLE";
            string title=home?"Large printer":"Printer";
            if(state.Recipe!=0)
            {
                ref readonly var row=ref Print.Table[state.Recipe-1];
                title=row.Makes==Inventory.Tool.Grip?"Multi-tool upgrade":row.Name;
            }
            string detail=state.Waiting?Benches.Missing(tray,state):state.Finished?"Ready in tray":
                state.Running?seconds>0?$"{seconds} s":"Needs power":"Choose a print";
            DrawScreen(status,title,detail,watts,layers,charge,home,state.Running || state.Finished,
                seconds>0,low || state.Waiting);
            redraw=false;
        }

        void DrawScreen(string status,string title,string detail,int watts,int layers,int charge,
            bool home,bool job,bool countdown,bool warning)
        {
            string amount=$"{layers} / {MakerThing.Layers} layers";
            string source=charge<0?"No battery":home?$"Home reserve   {charge}%":
                countdown?$"Battery after print   ~{charge}%":$"Ship battery   {charge}%";
            string battery=home?"HOME RESERVE":"SHIP BATTERY";
            string reserve=charge<0?"No battery":$"{charge}%";
            string draw=$"{watts:N0} W";
            type.RequestCharactersInTexture(status+title+detail+amount+source+battery+reserve+draw+"PRINT POWERleft",64);
            ink.mainTexture=type.material.mainTexture;
            Instruments.KitPane(screen,new Rect(-247,-82,494,164));
            var accent=warning?CabinLight.Cabin:CabinLight.Sounding;
            if(job)
            {
                Preview(layers,accent);
                screen.Text(-169,-43,amount,10,CabinLight.Rain,true,87);
                screen.Text(-83,-60,source,11,CabinLight.Rain,false,163);
            }
            else
            {
                Vector2 centre=new(-169,0);
                screen.Circle(centre,62,1.5f,CabinLight.Rule,300,-150);
                if(charge>0) screen.Circle(centre,62,2,CabinLight.Sounding,3*charge,-150);
                screen.Text(-169,9,battery,11,CabinLight.Rain,true,98);
                screen.Text(-169,-21,reserve,24,CabinLight.Porcelain,true,96);
            }
            screen.Text(-83,51,status,13,accent);
            screen.Text(-83,21,title,19,CabinLight.Porcelain,false,163);
            if(countdown)
            {
                screen.Text(-83,-32,detail,34,CabinLight.Porcelain,false,118);
                screen.Text(Min(42,-80+detail.Length*18),-32,"left",15,CabinLight.Rain);
            }
            else screen.Text(-83,-28,detail,17,accent,false,163);
            screen.Bar(94,0,1,132,CabinLight.Rule);
            screen.Text(112,44,"PRINT POWER",12,CabinLight.Rain,false,114);
            screen.Text(112,13,draw,18,CabinLight.Sounding,false,114);
            Trace(watts);
            screen.Present();
        }

        static MakerCasting Case()
        {
            var c=new MakerCasting();
            c.Slab(Dark,new(0,336,9),new(790,640,18),20,4);
            for(int s=-1;s<=1;s+=2)
            {
                // A cheek is one plate, rounded at the front, with a steel guard on its edge.
                c.Slab(Shell,new(s*378,336,207),new(44,648,398),42,7,.8f);
                c.Slab(Dark,new(s*354,336,205),new(8,630,384),36,2);
                c.Slab(Steel,new(s*378,336,406),new(30,500,5),6,2,.9f);
                foreach(float y in new[]{98f,336,574}) c.Bolt(Steel,Pit,new(s*378,y,408),13,Quaternion.identity);
                // Lugs that hold it on the wall.
                foreach(float y in new[]{110f,560})
                {
                    c.Slab(Steel,new(s*408,y,7),new(34,54,12),8,3,.7f);
                    c.Bolt(Steel,Pit,new(s*413,y,13),15,Quaternion.identity);
                }
                for(int i=0;i<2;i++) c.Box(Rubber,new(s*320,6,70+i*270),46,46,13,23,3,MakerCasting.Up);
            }
            // The top holds the drives. Ribs carry their heat away.
            c.Slab(Shell,new(0,647,200),new(716,24,388),20,6,.7f);
            c.Slab(Dark,new(0,586,178),new(712,100,330),16,4);
            for(int i=0;i<13;i++) c.Slab(Dark,new(Cx-168+i*28,663,190),new(8,16,250),3,1.5f,.7f);
            c.Slab(Steel,new(-262,662,190),new(118,10,190),16,3,.6f);
            for(int s=-1;s<=1;s+=2) for(int t=-1;t<=1;t+=2) c.Bolt(Steel,Pit,new(-262+s*46,667,190+t*80),11,Quaternion.Euler(-90,0,0));
            // The front of the top, where both panes go.
            c.Slab(Steel,new(Cx,548,398),new(524,192,16),16,4,.4f);
            c.Slab(Pit,new(Cx,550,403),new(517,181,7),13,2,0);
            c.Slab(Clear,new(Cx,550,409),new(514,179,4),12,1.6f,0);
            c.Slab(Dark,new(Cx,455,398),new(524,12,26),5,2,.9f);

            // The foot, a sill that every finished thing slides over, and air slots.
            c.Slab(Shell,new(0,64,200),new(716,100,392),18,5,.7f);
            c.Slab(Dark,new(0,18,196),new(690,14,376),10,3);
            c.Slab(Steel,new(Cx,117,382),new(516,8,58),8,3,1);
            for(int i=0;i<16;i++) c.Slab(Pit,new(Cx-172+i*23,66,396.6f),new(8,46,2),3.5f,.7f,0);

            // The chamber.
            c.Slab(Liner,new(Cx,318,22),new(512,410,8),10,2,.5f);
            for(int i=0;i<6;i++) c.Slab(Dark,new(Cx-200+i*80,318,27),new(5,372,4),2,1,.5f);
            c.Slab(Liner,new(Cx-259,318,200),new(8,410,372),8,2,.5f);
            c.Slab(Liner,new(Cx+259,318,200),new(8,410,372),8,2,.5f);
            c.Slab(Liner,new(Cx,117,195),new(512,8,340),8,2,.8f);
            c.Slab(Dark,new(Cx,530,185),new(512,8,330),8,2);
            foreach(float z in new[]{52f,318})
            {
                c.Slab(Dark,new(Cx,525,z),new(456,5,34),6,2);
                c.Slab(Strip,new(Cx,522,z),new(432,5,20),5,2);
            }
            for(int s=-1;s<=1;s+=2)
            {
                c.Slab(Steel,new(Cx+s*112,129,195),new(14,14,320),3,2,.9f);
                // Rails of the panes.
                c.Slab(Steel,new(Cx+s*251,390,370),new(6,540,34),3,1.5f,.8f);
                c.Slab(Rubber,new(Cx+s*257,286,391),new(8,328,9),3,2);
                foreach(float z in new[]{58f,340})
                {
                    c.Slab(Dark,new(Cx+s*237,126,z),new(38,16,40),8,3);
                    c.Slab(Dark,new(Cx+s*237,518,z),new(38,16,40),8,3);
                }
            }
            c.Box(Bronze,new(Cx+176,474,30),44,44,14,22,4);
            c.Box(Rubber,new(Cx+176,474,40),32,32,14,16,5);

            // The feed: a mouth in its collar above, the conveyor behind glass below.
            c.Slab(Shell,new(-262,272,180),new(176,318,330),14,4);
            c.Slab(Dark,new(-262,525,122),new(176,190,214),14,4);
            for(int s=-1;s<=1;s+=2) c.Slab(Dark,new(-262+s*84,525,290),new(8,190,140),3,1);
            c.Slab(Shell,new(-262,634,392),new(184,34,38),12,5,.8f);
            for(int s=-1;s<=1;s+=2) c.Slab(Shell,new(-262+s*81,378,378),new(22,520,46),8,4,.8f);
            c.Slab(Shell,new(-262,392,382),new(150,46,40),8,4,.8f);
            c.Slab(Shell,new(-262,119,382),new(150,14,40),5,3,.8f);
            // The mouth goes down and back into the dark.
            for(int s=-1;s<=1;s+=2)
            {
                c.Slab(Steel,new(-262+s*62,512,318),new(8,176,168),3,2,1);
                c.Slab(Rubber,new(-262+s*62,512,403),new(13,186,9),5,3,.6f);
            }
            c.Box(Steel,new(-262,468,320),124,7,190,3,2,Quaternion.Euler(-24,0,0),1);
            c.Slab(Steel,new(-262,600,318),new(132,8,168),3,2,.8f);
            c.Slab(Rubber,new(-262,604,404),new(136,12,9),5,3);
            c.Slab(Orange,new(-262,421,406),new(140,13,16),6,4,1);
            c.Slab(Pit,new(-262,512,231),new(128,176,3),6,1,0);
            // The conveyor and its sight glass.
            c.Slab(Pit,new(-262,250,346.6f),new(142,242,3),8,1,0);
            c.Box(Bronze,new(-262,133,368),84,84,14,42,4,MakerCasting.Up);
            c.Box(Bronze,new(-262,362,368),84,84,14,42,4,MakerCasting.Up);
            c.Turn(Clear,new(-262,140,368),new Vector2[]{new(35,0),new(35,215)},40,default,0);
            for(int s=-1;s<=1;s+=2) for(int t=-1;t<=1;t+=2) c.Rod(Steel,new(-262+s*31,140,368+t*26),new(-262+s*31,355,368+t*26),6,1.5f);
            // Power and cooling come down from above, where every place for it has a roof.
            foreach(var (x,d,mat) in new[]{(-300f,26f,Steel),(-262,26,Steel),(-228,18,Rubber)})
            {
                c.Rod(mat,new(x,640,34),new(x,1100,34),d,2);
                if(mat==Steel) c.Box(Bronze,new(x,672,34),38,38,16,19,3,MakerCasting.Up,.5f);
            }
            foreach(float y in new[]{800f,980}) { c.Slab(Dark,new(-264,y,30),new(126,20,50),6,3,.5f); c.Slab(Dark,new(-264,y,6),new(150,34,10),6,2); }
            c.Slab(Dark,new(-264,1096,38),new(150,8,72),10,2);
            return c;
        }

        // In the Heron the lining curves in over the pipes before any roof does. A box lies on it at
        // the same slant and closes over their ends. Measured from the lining in heron/outside.py.
        internal void IntoWall() => Part(root,"Wall socket",Socket,true);
        static MakerCasting Socket()
        {
            var c=new MakerCasting();
            var lean=Quaternion.Euler(23,6,0);
            Vector3 On(float x,float y,float z) => new Vector3(-264,1100,51)+lean*new Vector3(x,y,z);
            c.Box(Dark,On(0,0,0),208,176,15,12,2,lean);
            c.Box(Shell,On(0,0,17),168,150,46,16,5,lean,.7f);
            c.Box(Rubber,On(0,0,41),152,134,5,11,1,lean);
            c.Box(Shell,On(0,0,46),148,130,7,10,2,lean,.8f);
            for(int s=-1;s<=1;s+=2) for(int t=-1;t<=1;t+=2)
            {
                c.Bolt(Steel,Pit,On(s*61,t*52,49.5f),10,lean);
                c.Bolt(Steel,Pit,On(s*94,t*62,7.5f),11,lean);
            }
            // A gland round each line where it goes in.
            foreach(var (x,d,mat) in new[]{(-300f,36f,Bronze),(-262,36,Bronze),(-228,27,Rubber)})
                c.Box(mat,new(x,1020,34),d,d,24,d*.5f,3,MakerCasting.Up,.5f);
            return c;
        }

        static MakerCasting Sash(float z,float foot)
        {
            var c=new MakerCasting();
            const float high=172;
            c.Slab(Clear,new(Cx,foot+high*.5f,z),new(490,high-8,5),4,1,0);
            c.Slab(Dark,new(Cx,foot+3.5f,z),new(498,7,9),2.5f,1.5f,.9f);
            c.Slab(Dark,new(Cx,foot+high-3,z),new(498,6,9),2.5f,1.5f,.6f);
            for(int s=-1;s<=1;s+=2) c.Slab(Dark,new(Cx+s*245,foot+high*.5f,z),new(9,high-14,11),3,2,.5f);
            return c;
        }

        static MakerCasting Tablet()
        {
            var c=new MakerCasting();
            c.Slab(Dark,new(Cx,133,Mid),new(424,6,292),10,2);
            c.Slab(Liner,new(Cx,137,Mid),new(416,6,284),8,1.5f,1);
            c.Slab(Steel,new(Cx,133,Mid+146),new(424,9,5),3,1.5f,.9f);
            return c;
        }

        // Its zero is the height of the tip.
        static MakerCasting Frame()
        {
            var c=new MakerCasting();
            for(int s=-1;s<=1;s+=2)
            {
                c.Slab(Dark,new(Cx+s*222,Over*1000,199),new(16,26,268),4,2,.4f);
                c.Slab(Steel,new(Cx+s*213,Over*1000,199),new(5,12,262),2,1,.9f);
                foreach(float z in new[]{58f,340})
                {
                    c.Slab(Dark,new(Cx+s*232,Over*1000,z),new(40,38,42),8,4,.5f);
                    c.Box(Bronze,new(Cx+s*237,Over*1000+22,z),27,27,9,13.5f,2,MakerCasting.Up);
                }
            }
            return c;
        }

        static MakerCasting Bridge()
        {
            var c=new MakerCasting();
            c.Slab(Dark,new(Cx,Over*1000,0),new(420,30,22),5,3,.4f);
            c.Slab(Steel,new(Cx,Over*1000+4,13),new(404,9,6),3,1.5f,1);
            c.Slab(Steel,new(Cx,Over*1000-8,13),new(404,5,6),2,1.5f,1);
            for(int s=-1;s<=1;s+=2)
            {
                c.Slab(Dark,new(Cx+s*207,Over*1000,0),new(20,42,54),6,3,.5f);
                c.Bolt(Steel,Pit,new(Cx+s*196,Over*1000,14),9,Quaternion.identity);
            }
            return c;
        }

        // Its zero is the tip of the nozzle, a hand in front of the bridge.
        static MakerCasting Head()
        {
            var c=new MakerCasting();
            c.Turn(Bronze,Vector3.zero,new Vector2[]{new(0,0),new(2.4f,.4f),new(3.4f,2),new(9,14),new(9,20),new(13,21),new(13,29),new(0,29)},24,default,.2f,.55f);
            for(int i=0;i<5;i++) c.Box(Steel,new(0,33+i*5.5f,0),i==4?34:30,i==4?34:30,2.2f,i==4?17:15,.7f,MakerCasting.Up,.3f,i<2?.35f:0);
            c.Slab(Shell,new(0,84,0),new(54,46,44),9,5,.7f);
            c.Slab(Orange,new(0,64,0),new(56,6,46),9,2,.8f);
            c.Slab(Dark,new(0,86,-25),new(64,54,14),6,3,.6f);
            c.Slab(Pit,new(0,87,22.4f),new(30,24,2),5,.7f,0);
            for(int i=0;i<4;i++) c.Slab(Steel,new(-10.5f+i*7,87,23),new(2.4f,20,2),1,.7f,.5f);
            c.Box(Bronze,new(0,109,-10),34,15,26,7,2.5f);
            // Two small lances of gas beside the tip.
            for(int s=-1;s<=1;s+=2)
            {
                c.Rod(Steel,new(s*23,60,6),new(s*19,26,6),5,1.4f);
                c.Rod(Bronze,new(s*19,27,6),new(s*9,9,3),3.6f,1);
            }
            return c;
        }

        static MakerCasting Spindle()
        {
            var c=new MakerCasting();
            c.Box(Steel,new(0,192,0),9,9,384,4.5f,1,MakerCasting.Up,.2f);
            c.Screw(Steel,new(0,10,0),4.4f,6.6f,364,13);
            return c;
        }
        static MakerCasting Feed()
        {
            var c=new MakerCasting();
            c.Box(Steel,new(0,118,0),18,18,222,9,1,MakerCasting.Up);
            c.Screw(Bronze,new(0,14,0),9,31,204,34);
            return c;
        }

        // Hangs from its upper edge.
        static MakerCasting Flap()
        {
            var c=new MakerCasting();
            c.Slab(Dark,new(0,-78,0),new(112,146,6),8,2,.8f);
            c.Slab(Steel,new(0,-142,5),new(84,9,8),4,2.5f,1);
            c.Rod(Steel,new(-58,0,0),new(58,0,0),9,2);
            for(int i=0;i<3;i++) c.Slab(Pit,new(-26+i*26,-66,3.4f),new(9,74,1.4f),4,.5f,0);
            return c;
        }

        // Two lines side by side in their ribbed sleeves.
        static MakerShape Hose()
        {
            var s=new MakerShape();
            const int rings=132, sides=12;
            foreach(var (off,r,tone,metal,gloss) in new[]{(-.0075f,.0082f,new Color(.030f,.032f,.034f),.0f,.42f),(.0085f,.0048f,new Color(.52f,.17f,.035f),0f,.5f)})
            {
                int first=s.Count;
                var paint=new Color(tone.r,tone.g,tone.b,metal);
                for(int k=0;k<=rings;k++)
                {
                    float wide=r*(k%3==0?.86f:1);
                    float lean=k%3==1?-.45f:k%3==2?.45f:0;
                    for(int i=0;i<sides;i++)
                    {
                        float t=2*PI*i/sides;
                        var d=new Vector3(Cos(t),0,Sin(t));
                        s.Add(d*wide+Vector3.right*off,(d+Vector3.up*lean).normalized,paint,new(k/(float)rings,gloss,0,0));
                        if(k==0) continue;
                        int a=first+(k-1)*sides, b=first+k*sides, j=(i+1)%sides;
                        s.Face(a+i,b+i,a+j);
                        s.Face(a+j,b+i,b+j);
                    }
                }
            }
            return s;
        }

        // -------------------------------------------------------------- motion

        static readonly Color Work=new(1,.80f,.58f), White=new(1,.95f,.87f), Amber=new(1,.42f,.08f), Molten=new(1,.48f,.16f);

        protected override void Move(in MakerState state,bool busy,float dt,bool close)
        {
            bool done=state.Done>=1, any=state.Done>0;
            if(wanted!=state.Recipe) { wanted=state.Recipe; now=null; }
            if(now==null && (any || state.Running))
            {
                now=MakerGoods.Thing(game,MakerGoods.Of(state.Kind,state.Recipe));
                if(now!=null)
                {
                    body.sharedMesh=now.Mesh;
                    metal.SetFloat(High,now.High);
                }
            }
            Readout(state,close,dt);
            // News of the work comes in steps. The edge itself never jumps.
            made=state.Done<made-.02f || Abs(state.Done-made)>.2f ? state.Done : MoveTowards(made,state.Done,dt*Max(.004f,Abs(state.Done-made)*3));
            bool here=now!=null && any && made>0;
            if(growing.enabled!=here) growing.enabled=here;

            if(done && !told) Finish();
            told=done || !any && !state.Running || dt>10;

            heat=MoveTowards(heat,busy?1:0,dt/(busy?.8f:5));
            white=MoveTowards(white,done?1:0,dt/.7f);
            amber=MoveTowards(amber,state.Running && state.Starved?1:0,dt/.7f);
            lit=MoveTowards(lit,live?1:0,dt/.3f);
            // Without power everything stays where it stopped. A first look finds it where it ended.
            bool moves=live || dt>10;
            // First the light, then the glass, then the bed.
            if(moves)
            {
                open=MoveTowards(open,done && white>=1 || !done && slide>0 ? 1 : 0,dt/1.1f);
                slide=MoveTowards(slide,done && open>=1 ? 1 : 0,dt/.9f);
            }
            float up=SmoothStep(0,1,open);
            upper.localPosition=Vector3.up*(.164f*up);
            lower.localPosition=Vector3.up*(.322f*up);
            bed.localPosition=Vector3.forward*(Out*.001f*SmoothStep(0,1,slide));

            // On Swift the strip only signals a pause or a finished part.
            float lamps=lit*Max(focused?0:work,Max(white,amber));
            var tone=Color.Lerp(Color.Lerp(Work,Amber,amber),White,white);
            Burn(room,lamps*Lerp(.24f,.5f,white),tone);
            strip.SetColor(Emission,tone.linear*(lamps*Lerp(1.5f,2.8f,Max(made,white))));
            sound.Pour(state,busy,dt);
            if(!close)
            {
                if(focused && spark.enabled) spark.enabled=false;
                return;
            }

            // The head goes round the layer it lays, on the outline of the thing itself.
            float edge=now==null ? 0 : made*now.High;
            Vector3 goal;
            if(busy && now!=null)
            {
                share=Repeat(share+Min(dt,.1f)*.17f/now.Length(made),1);
                var at=now.At(made,share);
                goal=new Vector3(Cx*.001f+at.x,Bed*.001f+edge+.0015f,Mid*.001f+at.y);
                // It comes down to the work before it follows it.
                tip=work<1 ? Vector3.MoveTowards(tip,goal,Min(dt,.1f)*.5f) : Vector3.MoveTowards(tip,goal,Min(dt,.1f)*.9f);
            }
            else if(!moves) goal=tip;
            else
            {
                goal=new Vector3(Cx*.001f-.13f,Bed*.001f+(done || !any ? Rest : Min(Rest,edge+.03f)),.11f);
                // Up first, so the tip never goes through the thing.
                tip.y=MoveTowards(tip.y,goal.y,dt*.12f);
                if(tip.y>=Min(goal.y,Bed*.001f+edge+.02f)) tip=new(MoveTowards(tip.x,goal.x,dt*.16f),tip.y,MoveTowards(tip.z,goal.z,dt*.16f));
            }
            frame.localPosition=Vector3.up*tip.y;
            bridge.localPosition=Vector3.forward*(tip.z-.034f);
            head.localPosition=new(tip.x,0,.034f);
            foreach(var spindle in spindles) spindle.localRotation=Quaternion.Euler(0,tip.y/.013f*360,0);

            float touch=busy && now!=null && (tip-goal).sqrMagnitude<.0001f ? work : 0;
            if(here)
            {
                metal.SetFloat(Cut,done && made>=1 ? 1 : Min(made,.9995f));
                metal.SetFloat(Heat,heat*Lerp(1,.35f,white));
                metal.SetFloat(Warm,done ? .34f*(1-white) : 0);
                var p=tip-new Vector3(Cx,Bed,Mid)*.001f;
                metal.SetVector(Nozzle,new Vector4(p.x,p.y,p.z,touch));
            }
            // Keep the light with the moving head even when it crosses a gap in the layer.
            if(focused) Burn(spark,busy && live && now!=null ? .045f*work : 0,Work);
            else Burn(spark,touch*(.16f+.04f*PerlinNoise(Time.time*9,3)),Molten);
            var port=new Vector3(Cx+176,474,46)*.001f;
            var inlet=tip+new Vector3(0,.109f,-.024f);
            // The slack hangs behind the bridge, or it would lie across the work.
            float gap=(port-inlet).magnitude;
            hose.SetVector(A,port);
            hose.SetVector(B,port+new Vector3(-.02f,-.10f*gap,.05f+.10f*gap));
            hose.SetVector(C,inlet+new Vector3(.02f+.12f*gap,.012f,-.05f-.10f*gap));
            hose.SetVector(D,inlet);

            Pour(state,busy);

            // The mouth swallows once as the work begins, then the screw carries.
            if(state.Running && !any) gulp=0;
            gulp=MoveTowards(gulp,1,dt/1.6f);
            flap.localRotation=Quaternion.Euler(-68*Sin(PI*SmoothStep(0,1,gulp)),0,0);
            feed=Repeat(feed+Min(dt,.1f)*work*75,360);
            screw.localRotation=Quaternion.Euler(0,-feed,0);
        }
    }
}
