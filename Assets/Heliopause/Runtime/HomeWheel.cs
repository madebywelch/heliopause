using System;
using Tool = Heliopause.Inventory.Tool;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Building parts on pages of eight. A part never changes its
    // place, so a hand learns it: hold, push towards the part, let go. A flick that is
    // faster than the picture works as well.
    internal sealed class HomeWheel
    {
        // A whole room as a frame. It is never saved or sent, only the panels it is made of.
        internal const HomeKind Room=(HomeKind)255;
        internal const int Places=8;
        // From the top, then clockwise. What comes later takes the free places first.
        internal static readonly (string name,HomeKind[] parts)[] Pages=
        {
            ("Shell",new[]{ Room, HomeKind.Deck, HomeKind.Wall, HomeKind.Window, HomeKind.Door, HomeKind.Roof, HomeKind.Steps, HomeKind.None }),
            ("Yard",new[]{ HomeKind.Pad, HomeKind.Charger, HomeKind.None, HomeKind.DrayOutline, HomeKind.None, HomeKind.None, HomeKind.SolarArray, HomeKind.None }),
            ("Habitat",new[]{ HomeKind.SandBed, HomeKind.PeatBed, HomeKind.None, HomeKind.Greenhouse, HomeKind.None, HomeKind.None, HomeKind.None, HomeKind.None })
        };

        const float Show=.09f, Far=90, Least=42, Settled=.28f;
        internal bool Open { get; private set; }
        internal int Page { get; private set; }
        internal int Place { get; private set; }=-1;
        // From nothing to there, for the drawing.
        internal float Seen { get; private set; }
        // Where the hand pushes, at most one.
        internal Vector2 Push { get; private set; }
        internal static HomeCost Price(HomeKind kind) => kind==HomeKind.Pad?new(PadWork.Plates*Items.KitKg):HomeCost.Of(kind);
        // Full draw, not a start threshold. The press can only spend local generation.
        internal static string DrawCost(HomeKind kind) => kind switch
        {
            HomeKind.Press=>$"-{HomePower.PressKW:0.#} kW · spare sun/wind",
            HomeKind.Furnace=>$"-{Furnace.KW:0} kW max",
            HomeKind.AirUnit=>$"-{HomePower.FillKW:0.#} kW filling",
            HomeKind.Panel or HomeKind.Thermometer=>$"-{HomePower.PanelKW*1000:0} W",
            HomeKind.Lamp=>$"-{HomePower.LampKW*1000:0} W",
            HomeKind.Printer=>$"-{PrinterPeak():0.#} kW max",
            _=>null
        };

        static double PrinterPeak()
        {
            double peak=0;
            foreach(var row in Print.Table) if(row.Home) peak=Math.Max(peak,row.KW);
            return peak+HomePower.PanelKW;
        }

        internal HomeKind Choice => Place<0?HomeKind.None:Pages[Page].parts[Place];
        float held, idle;
        Vector2 travel;

        internal static bool Find(HomeKind kind,out int page,out int place)
        {
            for(page=0;page<Pages.Length;page++)
                if((place=Array.IndexOf(Pages[page].parts,kind))>=0) return true;
            page=place=0;
            return false;
        }
        internal static string Name(HomeKind kind) => kind==Room?"Room":kind==HomeKind.Pad?"Pad 6 x 6 m":HomeShape.Name(kind);

        internal void Close() { Open=false; Seen=0; Place=-1; }

        // True once, when the button is let go of. Taken is what was chosen, and none
        // after a short press, which means the part before.
        internal bool Tick(Hands k,float dt,HomeKind inHand,int notch,out HomeKind taken,out bool tapped)
        {
            taken=HomeKind.None;
            tapped=false;
            if(!Open)
            {
                if(!k.Down(Act.Parts)) return false;
                Open=true;
                Find(inHand,out int page,out _);
                Page=page;
                Place=-1;
                Seen=held=idle=0;
                travel=Push=Vector2.zero;
            }
            if(!k.Held(Act.Parts))
            {
                taken=Choice;
                tapped=Place<0 && held<Hands.Quick;
                Close();
                return true;
            }
            held+=dt;
            if(held>Show) Seen=MoveTowards(Seen,1,dt/.11f);
            int turn=(k.Down(Act.NextPlace) || k.Down(Act.Place)?1:0)+(notch!=0?-notch:k.TurnStep);
            if(turn!=0) Page=((Page+turn)%Pages.Length+Pages.Length)%Pages.Length;
            if(Hands.Digit(Places) is >=0 and int digit) { Place=digit; travel=Push=Vector2.zero; idle=float.NegativeInfinity; return false; }
            var thumb=k.Borrow();
            if(thumb!=Vector2.zero || k.OnPad)
            {
                travel=Vector2.zero;
                Push=thumb;
            }
            else
            {
                // A short way back is enough to change one's mind.
                travel=Vector2.ClampMagnitude(travel+Hands.Swing,Far);
                Push=travel/Far;
            }
            float least=k.OnPad?.5f:Least/Far;
            if(Push.magnitude<least)
            {
                // A thumb lets the stick spring back a moment before the button.
                if((idle+=dt)>Settled) Place=-1;
                return false;
            }
            idle=0;
            float way=Repeat(Atan2(Push.x,Push.y)*Rad2Deg,360);
            // The part that is chosen reaches a little further, so nothing flickers on a border.
            if(Place<0 || Abs(DeltaAngle(way,Place*360f/Places))>180f/Places+4) Place=RoundToInt(way/(360f/Places))%Places;
            return false;
        }
    }

    public sealed partial class Instruments
    {
        const float WheelRim=262, WheelHub=96;
        // Colours blend in linear light here, so a plate that hides the grass behind it is all but solid.
        static readonly Color WheelPlate=CabinLight.Alpha(CabinLight.Hull,.985f);


        // One piece of the ring, pointing up. The others are the same one turned.
        static Texture2D Sector(bool edge,int places=HomeWheel.Places,float rim=WheelRim,float hub=WheelHub,float span=0)
        {
            const int w=512, h=512;
            var pixels=new Color32[w*h];
            float cosine=Cos(PI/places), sine=Sin(PI/places);
            float unit=(span>0?span:places!=HomeWheel.Places?2*(rim+3):2*rim*.42f)/w;
            for(int i=0;i<pixels.Length;i++)
            {
                // From the middle of the wheel, in units of the screen.
                var p=new Vector2((i%w+.5f-w/2f)*unit,rim+3-(h-1-i/w+.5f)*unit);
                float r=p.magnitude;
                // Straight gaps of the same width from the hub to the rim.
                float side=Abs(p.x)*cosine-p.y*sine+3.2f;
                const float round=9;
                var d=new Vector2(Max(r-rim,hub-r)+round,side+round);
                float gap=Vector2.Max(d,Vector2.zero).magnitude+Min(0,Max(d.x,d.y))-round;
                float ink=edge?Clamp01(.5f-(Abs(gap+1.3f)-1.3f)/unit):Clamp01(.5f-gap/unit);
                pixels[i]=new Color(1,1,1,ink);
            }
            var texture=new Texture2D(w,h,TextureFormat.RGBA32,true) { name=edge?"Wheel edge":"Wheel plate", filterMode=FilterMode.Trilinear, wrapMode=TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return texture;
        }

        static Vector2 WheelWay(int place) => new(Sin(place*2*PI/HomeWheel.Places),-Cos(place*2*PI/HomeWheel.Places));

        Texture2D buildSector,buildEdge,pageSector,pageEdge;
        static readonly HomeKind[] PageSigns={HomeWheel.Room,HomeKind.SolarArray,HomeKind.PeatBed};

        void WheelQuest(Vector2 at)
        {
            var before=GUI.matrix;
            GUI.matrix=before*Matrix4x4.TRS(at,Quaternion.identity,Vector3.one*1.5f);
            Plate(new Rect(-12,-12,24,24),Graphite,12);
            QuestSign(0,0,false);
            GUI.matrix=before;
        }

        const int PageDivisions=19;
        const float PageRim=380, PageHub=320, PageSpan=136;

        int wheelFrame=-1;
        internal void PrepareWheel()
        {
            if(wheelFrame==Time.frameCount) return;
            wheelFrame=Time.frameCount;
            PrepareBlock(ref blockSign);
            if(!buildSector) buildSector=Sector(false);
            else if(!buildEdge) buildEdge=Sector(true);
            else if(!pageSector) pageSector=Sector(false,PageDivisions,PageRim,PageHub,PageSpan);
            else if(!pageEdge) pageEdge=Sector(true,PageDivisions,PageRim,PageHub,PageSpan);
        }

        void WheelPages(Matrix4x4 centre,int page,int wanted)
        {
            const int divisions=PageDivisions;
            const float rim=PageRim, hub=PageHub, span=PageSpan;
            var box=new Rect(-span/2,-rim-3,span,span);
            for(int i=0;i<HomeWheel.Pages.Length;i++)
            {
                float angle=(i-(HomeWheel.Pages.Length-1)*.5f)*360f/divisions;
                var turn=Quaternion.Euler(0,0,angle);
                GUI.matrix=centre*Matrix4x4.Rotate(turn);
                GUI.color=i==page?CabinLight.Selected:WheelPlate;
                GUI.DrawTexture(box,pageSector);
                GUI.color=i==page?Brass:SteelText;
                GUI.DrawTexture(box,pageEdge);
                GUI.color=Color.white;
                GUI.matrix=centre;
                var at=turn*new Vector3(0,-(hub+rim)/2);
                if(game.Tools.Sketch(PageSigns[i]) is Texture2D sign)
                    GUI.DrawTexture(new Rect(at.x-16,at.y-21,32,24),sign,ScaleMode.ScaleToFit);
                Text(at.x-50,at.y-2,HomeWheel.Pages[i].name,13,i==page?Brass:Ivory,100,true);
                if(i==wanted && i!=page) WheelQuest(turn*new Vector3(0,-rim-9));
            }
        }

        void DrawWheel(HomeWheel wheel,float w,float h)
        {
            if(!wheel.Open || wheel.Seen<=0 || !pageEdge) return;
            float seen=SmoothStep(0,1,wheel.Seen);
            Fill(0,0,w,h,new Color(0,0,0,.26f*seen));
            var plain=GUI.matrix;
            var parts=HomeWheel.Pages[wheel.Page].parts;
            const float radius=312, unit=2*WheelRim*.42f;
            var box=new Rect(-unit/2,-WheelRim-3,unit,unit);
            // Read the pack and ship once for each site used on this page.
            var build=game.Build;
            var ground=build.WheelSite(HomeWheel.Room);
            var floor=build.WheelSite(HomeKind.Furnace);
            bool pinned=game.Settings.hud && !game.QuestsHidden && !game.QuestDone(game.QuestPin);
            // Keep the quest on the same site while the pointer crosses other parts.
            var plan=pinned?WindowPlan(game.QuestPin,floor??ground):default;
            int category=-1,slot=-1;
            if(plan.Stage==QuestStage.None && plan.Machine!=HomeKind.None &&
                HomeWheel.Find(plan.Machine,out int page,out int place))
            {
                category=page;
                slot=place;
            }
            float scale=Min(1,h/(category>=0?840:800))*Lerp(.93f,1,seen);
            var centre=plain*Matrix4x4.TRS(new Vector2(w/2,h/2),Quaternion.identity,Vector3.one*scale);
            var supplies=build.WheelStock(ground,true);
            var fittings=floor==ground?supplies:build.WheelStock(floor,true);
            HomeCost Stock(HomeKind part,HomeSite target) => part==HomeKind.Pad
                ?build.WheelStock(target,false):target==ground?supplies:fittings;

            Span<bool> dim=stackalloc bool[parts.Length];
            for(int i=0;i<parts.Length;i++)
            {
                bool empty=parts[i]==HomeKind.None, focus=!empty && i==wheel.Place;
                var target=build.WheelSite(parts[i]);
                dim[i]=!empty && !game.Creative && target!=null && parts[i]!=HomeWheel.Room &&
                    HomeWheel.Price(parts[i]).Beyond(Stock(parts[i],target)).Kg>0;
                GUI.matrix=centre*Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(0,0,i*360f/HomeWheel.Places),Vector3.one*(radius/WheelRim));
                GUI.color=empty?panel:focus?CabinLight.Selected:WheelPlate;
                GUI.DrawTexture(box,buildSector);
                GUI.color=focus?Brass:Lip;
                GUI.DrawTexture(box,buildEdge);
            }
            GUI.color=Color.white;
            GUI.matrix=centre;
            for(int i=0;i<parts.Length;i++)
            {
                var part=parts[i];
                if(part==HomeKind.None) continue;
                bool focus=i==wheel.Place;
                if(!game.Hands.OnPad)
                {
                    var key=WheelWay(i)*133;
                    Plate(new Rect(key.x-8,key.y-8,16,16),focus?Brass:SteelText,4,1);
                    Text(key.x-16,key.y-13,BeltKeys[i],12,focus?Brass:SteelText,32,true);
                }
                WheelPart(i,part,dim[i],focus);
            }

            var kind=wheel.Choice;
            var site=build.WheelSite(kind);
            WheelCentre(kind,site,Stock(kind,site));
            if(wheel.Push.magnitude>.08f)
            {
                var tip=new Vector2(wheel.Push.x,-wheel.Push.y).normalized*Lerp(99,102,wheel.Push.magnitude);
                Plate(new Rect(tip.x-4,tip.y-4,8,8),wheel.Place>=0?Brass:Ivory,4);
            }

            WheelPages(centre,wheel.Page,category);
            // The bottom part has its name along the outer edge.
            if(category==wheel.Page && slot!=wheel.Place)
                WheelQuest(WheelWay(slot)*(slot==4?radius-2:radius-11));
            string Button(Btn b) => Hands.Sign(game.Settings.Physical(Ctx.Build,b)).ToString();
            bool pad=game.Hands.OnPad;
            string release=pad?Button(Btn.L1):KeyMap.Cap(KeyMap.Place.Foot,"Q");
            string next=pad?Button(Btn.R1)+"  Next category":$"{Hands.LeftClick} or {Hands.MouseWheel} for categories";
            Plate(new Rect(-256,328,512,34),Graphite,12);
            if(category==wheel.Page && slot==wheel.Place)
            {
                Text(-250,331,$"{next}    ·    Centre to cancel",14,Ivory,300,true);
                WheelQuest(new Vector2(66,345));
                Text(88,331,$"Release {release} to preview",14,Brass,164);
            }
            else
            {
                string action=kind==HomeKind.None?"Point at a part":$"Centre to cancel    ·    Release {release} to preview";
                Text(-250,331,$"{next}    ·    {action}",14,Ivory,500,true);
            }
            GUI.matrix=plain;
        }

        void WheelPart(int i,HomeKind part,bool dim,bool focus)
        {
            // Keep labels horizontal and inside the sloping edges on the diagonals.
            // Centre the 4:3 sketch between the dividers, clear of the key and name.
            var (x,y,width,label)=i switch
            {
                0=>(0,-244,136,-181), 4=>(0,216,128,279),
                1 or 7=>(163,-169,116,-116), 3 or 5=>(157,143,108,196),
                _=>(230,-10,128,51)
            };
            if(i>4) x=-x;
            if(game.Tools.Sketch(part) is Texture2D picture)
            {
                GUI.color=dim?new Color(1,1,1,.38f):Color.white;
                float height=width*.75f;
                GUI.DrawTexture(new Rect(x-width/2,y-height/2,width,height),picture,ScaleMode.ScaleToFit);
                GUI.color=Color.white;
            }
            Text(x-78,label-15,HomeWheel.Name(part),16,focus?Brass:dim?SteelText:Ivory,156,true);
        }

        void WheelCentre(HomeKind part,HomeSite site,HomeCost stock)
        {
            Plate(new Rect(-107,-107,214,214),Graphite,107);
            string balance=game.Creative?"Free":site==null?"Aim at a site":$"{stock.Blocks:N0} blocks";
            if(part==HomeKind.None)
            {
                Text(-100,-34,game.Creative?"Creative":"Building blocks",16,SteelText,200,true);
                Text(-100,-6,balance,22,water,200,true);
                return;
            }

            Text(-85,-84,HomeWheel.Name(part),18,Brass,170,true);
            var cost=HomeWheel.Price(part);
            string draw=HomeWheel.DrawCost(part);
            if(draw!=null) Text(-90,21,draw,14,Brass,180,true);
            if(game.Creative || part==HomeWheel.Room || cost.Kg==0)
                Text(-96,-16,part==HomeWheel.Room?"Draw to size":"Free",16,Ivory,192,true);
            else
            {
                var missing=site==null?default:cost.Beyond(stock);
                int rows=Present(cost.Blocks)+Present(cost.Steel)+Present(cost.Glass)+Present(cost.Aluminium)+Present(cost.Wire)+Present(cost.Cells);
                float step=Min(24,(draw==null?106f:80f)/rows), y=(draw==null?-4:-17)-(rows-1)*step/2;
                Row(Tool.Kit,"blocks",cost.Blocks,missing.Blocks);
                Row(Tool.Steel,"steel",cost.Steel,missing.Steel);
                Row(Tool.Glass,"glass",cost.Glass,missing.Glass);
                Row(Tool.Aluminium,"aluminium",cost.Aluminium,missing.Aluminium);
                Row(Tool.Wire,"wire",cost.Wire,missing.Wire);
                Row(Tool.Cells,"cells",cost.Cells,missing.Cells);

                static int Present(int count) => count>0?1:0;
                void Row(Tool tool,string name,int count,int lack)
                {
                    if(count<=0) return;
                    KitImage(tool,new Rect(-80,y-11,28,22));
                    string line=$"{count:N0} {name}";
                    if(lack>0) line+=$"  ({lack:N0} short)";
                    int size=15;
                    while(size>11 && Measured(line,size)>136) size--;
                    Text(-48,y-(size+14)/2f,line,size,lack>0?CabinLight.Flare:Ivory,138);
                    y+=step;
                }
            }
            Fill(-68,49,136,1,Lip);
            Text(-86,53,game.Creative?"Creative":site==null?balance:"Available   "+balance,14,water,172,true);
        }
    }
}
