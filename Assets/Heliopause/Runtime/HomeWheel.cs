using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Every part of a home on pages of eight. A part never changes its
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
            ("Shell",new[]{ Room, HomeKind.Deck, HomeKind.Wall, HomeKind.Window, HomeKind.Door, HomeKind.Roof, HomeKind.Steps, HomeKind.Heater }),
            ("Machines",new[]{ HomeKind.AirUnit, HomeKind.Battery, HomeKind.Solar, HomeKind.Turbine, HomeKind.PowerPost, HomeKind.Dock, HomeKind.Press, HomeKind.Panel }),
            ("Living",new[]{ HomeKind.Lamp, HomeKind.Locker, HomeKind.Bunk, HomeKind.Table, HomeKind.Chair, HomeKind.Shelf, HomeKind.Furnace, HomeKind.Closet }),
            ("Yard",new[]{ HomeKind.Pad, HomeKind.Charger, HomeKind.Printer, HomeKind.DrayOutline, HomeKind.Compost, HomeKind.OilTank, HomeKind.SolarArray, HomeKind.Thermometer }),
            ("Habitat",new[]{ HomeKind.SandBed, HomeKind.PeatBed, HomeKind.Cooler, HomeKind.Greenhouse, HomeKind.None, HomeKind.None, HomeKind.None, HomeKind.None })
        };

        const float Show=.09f, Far=90, Least=42, Settled=.28f;
        internal bool Open { get; private set; }
        internal int Page { get; private set; }
        internal int Place { get; private set; }=-1;
        // From nothing to there, for the drawing.
        internal float Seen { get; private set; }
        // Where the hand pushes, at most one.
        internal Vector2 Push { get; private set; }
        // What a journey needs next, and the line about it. The wheel opens on its page and marks it.
        internal HomeKind Wanted;
        internal static bool NeedsPost(HomeSite site) => site?.Standing==true && !site.Has(HomeKind.PowerPost) &&
            !site.Has(HomeKind.Solar) && !site.Has(HomeKind.SolarArray) && !site.Has(HomeKind.Turbine) && HomeField.Cold(site);

        internal static HomeCost Price(HomeKind kind) => kind==HomeKind.Pad?new(PadWork.Plates*Items.KitKg):HomeCost.Of(kind);
        internal string Line="";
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
                Find(Wanted!=HomeKind.None?Wanted:inHand,out int page,out _);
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
        static Texture2D Sector(bool edge,int places=HomeWheel.Places)
        {
            const int w=512, h=512;
            var pixels=new Color32[w*h];
            float unit=(places!=HomeWheel.Places?2*(WheelRim+3):2*WheelRim*.42f)/w;
            for(int i=0;i<pixels.Length;i++)
            {
                // From the middle of the wheel, in units of the screen.
                var p=new Vector2((i%w+.5f-w/2f)*unit,WheelRim+3-(h-1-i/w+.5f)*unit);
                float r=p.magnitude;
                // Straight gaps of the same width from the hub to the rim.
                float side=Abs(p.x)*Cos(PI/places)-p.y*Sin(PI/places)+3.2f;
                const float round=9;
                var d=new Vector2(Max(r-WheelRim,WheelHub-r)+round,side+round);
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

        Texture2D buildSector,buildEdge;

        void DrawWheel(HomeWheel wheel,float w,float h)
        {
            if(!wheel.Open || wheel.Seen<=0) return;
            if(!buildSector) buildSector=Sector(false);
            if(!buildEdge) buildEdge=Sector(true);
            float seen=SmoothStep(0,1,wheel.Seen);
            Fill(0,0,w,h,new Color(0,0,0,.26f*seen));
            var plain=GUI.matrix;
            float scale=Min(1,h/780)*Lerp(.93f,1,seen);
            var centre=plain*Matrix4x4.TRS(new Vector2(w/2,h/2),Quaternion.identity,Vector3.one*scale);
            var parts=HomeWheel.Pages[wheel.Page].parts;
            const float radius=312, unit=2*WheelRim*.42f;
            var box=new Rect(-unit/2,-WheelRim-3,unit,unit);
            for(int i=0;i<parts.Length;i++)
            {
                bool empty=parts[i]==HomeKind.None, focus=!empty && i==wheel.Place;
                GUI.matrix=centre*Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(0,0,i*360f/HomeWheel.Places),Vector3.one*(radius/WheelRim));
                GUI.color=empty?panel:focus?CabinLight.Selected:WheelPlate;
                GUI.DrawTexture(box,buildSector);
                GUI.color=focus?Brass:empty?Lip:parts[i]==wheel.Wanted?water:SteelText;
                GUI.DrawTexture(box,buildEdge);
            }
            GUI.color=Color.white;
            GUI.matrix=centre;
            // Read the pack and ship once for each site used on this page.
            var build=game.Build;
            var ground=build.WheelSite(HomeWheel.Room);
            var floor=build.WheelSite(HomeKind.Furnace);
            var supplies=build.WheelStock(ground,true);
            var fittings=floor==ground?supplies:build.WheelStock(floor,true);
            HomeCost Stock(HomeKind part,HomeSite target) => part==HomeKind.Pad
                ?build.WheelStock(target,false):target==ground?supplies:fittings;

            for(int i=0;i<parts.Length;i++)
            {
                var part=parts[i];
                if(part==HomeKind.None) continue;
                bool focus=i==wheel.Place;
                var way=WheelWay(i);
                if(!game.Hands.OnPad)
                {
                    var key=way*133;
                    Plate(new Rect(key.x-10,key.y-10,20,20),focus?Brass:SteelText,4,1);
                    Text(key.x-16,key.y-14,BeltKeys[i],14,focus?Brass:Ivory,32,true);
                }
                var price=HomeWheel.Price(part);
                var target=build.WheelSite(part);
                WheelPart(i,part,price,target==null?default:price.Beyond(Stock(part,target)),focus);
            }

            var kind=wheel.Choice;
            var showing=kind==HomeKind.None?wheel.Wanted:kind;
            var site=build.WheelSite(showing);
            var stock=Stock(showing,site);
            var cost=HomeWheel.Price(kind);
            int left=stock.Blocks-cost.Blocks;
            bool preview=!game.Creative && site!=null && kind is not (HomeKind.None or HomeWheel.Room);
            Plate(new Rect(-107,-107,214,214),Graphite,107);
            Text(-100,-61,game.Creative?"Creative":"Building stock",16,SteelText,200,true);
            Text(-100,-33,game.Creative?"Free":site==null?"?":$"{stock.Blocks:N0} blocks",22,water,200,true);
            if(preview)
            {
                Text(-100,4,left<0?"Short by":"Left after placing",15,SteelText,200,true);
                Text(-100,26,$"{Abs(left):N0} blocks",18,left<0?CabinLight.Flare:Ivory,200,true);
            }
            else Text(-100,10,game.Creative?"All parts":site==null?"Aim at a site":"In reach",15,SteelText,200,true);
            if(wheel.Push.magnitude>.08f)
            {
                var tip=new Vector2(wheel.Push.x,-wheel.Push.y).normalized*Lerp(90,102,wheel.Push.magnitude);
                Plate(new Rect(tip.x-4,tip.y-4,8,8),wheel.Place>=0?Brass:Ivory,4);
            }

            Plate(new Rect(-360,-364,720,42),Graphite,8);
            Text(-340,-359,"Builder",18,Ivory,100);
            for(int i=0;i<HomeWheel.Pages.Length;i++)
            {
                float x=-234+i*116;
                Text(x,-358,HomeWheel.Pages[i].name,16,i==wheel.Page?Brass:SteelText,116,true);
                if(i==wheel.Page) Fill(x+16,-325,84,3,Brass);
            }
            string Button(Btn b) => Hands.Sign(game.Settings.Physical(Ctx.Build,b)).ToString();
            bool pad=game.Hands.OnPad;
            string release=pad?Button(Btn.L1):KeyMap.Now(KeyMap.Place.Foot,"Q");
            Plate(new Rect(-360,322,720,64),Graphite,8);
            Text(-354,325,pad?Button(Btn.R1)+"  Next page":"Click or scroll for pages",15,Ivory,242,true);
            Text(-110,325,"Centre to cancel",15,SteelText,220,true);
            Text(112,325,$"Release {release} to preview",15,Ivory,242,true);
            Text(-350,352,WheelAdvice(wheel,site,cost.Beyond(stock),left),15,Brass,700,true);
            GUI.matrix=plain;
        }

        // Keep the type upright. The diagonals narrow at the corners, so stack
        // the lower costs and give the remaining height to the sketch.
        void WheelPart(int i,HomeKind part,HomeCost price,HomeCost missing,bool focus)
        {
            float x=WheelWay(i).x*230;
            var (top,bottom)=i switch
            {
                0=>(-301,-151), 4=>(151,285),
                1 or 7=>(-216,-113), 3 or 5=>(104,216),
                _=>(-74,50)
            };
            var items=new List<(string text,bool shortfall)>();
            void Add(int count,string name,int lack)
            {
                if(count>0) items.Add(($"{count:N0} {name}",lack>0));
            }
            if(game.Creative || part==HomeWheel.Room || price.Kg==0)
                items.Add((!game.Creative && part==HomeWheel.Room?"Draw to size":"Free",false));
            else
            {
                Add(price.Blocks,"blocks",missing.Blocks);
                Add(price.Steel,"steel",missing.Steel);
                Add(price.Glass,"glass",missing.Glass);
                Add(price.Aluminium,"aluminium",missing.Aluminium);
                Add(price.Wire,"wire",missing.Wire);
                Add(price.Cells,"cells",missing.Cells);
            }
            float y=bottom-14;
            for(int n=items.Count-1;n>=0;n--)
            {
                var last=items[n];
                float width=Measured(last.text,14);
                float first=n>0?Measured(items[n-1].text,14):0;
                if(n>0 && i is not (3 or 5) && first+12+width<=126)
                {
                    float start=x-(first+12+width)/2;
                    Draw(items[--n],start+first/2);
                    Draw(last,start+first+12+width/2);
                }
                else Draw(last,x);
                y-=17;
            }
            void Draw((string text,bool shortfall) item,float at) =>
                Text(at-75,y,item.text,14,item.shortfall?CabinLight.Flare:SteelText,150,true);
            Text(x-78,y-6,HomeWheel.Name(part),17,focus?Brass:Ivory,156,true);
            if(game.Tools.Sketch(part) is Texture2D picture)
                GUI.DrawTexture(new Rect(x-72,top,144,y-top-3),picture,ScaleMode.ScaleToFit);
        }

        string WheelAdvice(HomeWheel wheel,HomeSite site,HomeCost missing,int left)
        {
            var part=wheel.Choice;
            if(part==HomeKind.None) return wheel.Line.Length>0?wheel.Line:"Point to choose a part.";
            if(part==HomeWheel.Room) return game.Creative?"Draw a room to size.":"Draw a room to see its full cost.";
            if(part==HomeKind.DrayOutline) return "Free preview of the Dray footprint.";
            if(part==HomeKind.Furnace && (game.Creative || site?.Standing!=true)) return "A furnace needs a floor and power.";
            if(!game.Creative)
            {
                if(site==null) return "Aim at the site to check available stock.";
                if(left<0) return game.Build.ShipStockDistant(site)
                    ?$"Park within {HomeLedger.Hose} m for ship stock.":game.StockOffer("blocks");
                if(missing.Kg>0) return "Missing "+missing.Words;
                if(part==HomeKind.Furnace && HomeWheel.NeedsPost(site))
                {
                    int post=HomeWheel.Price(HomeKind.PowerPost).Blocks;
                    return left<post?$"A power post would need {post-left} more blocks.":
                        $"For ship power, Machines / Power post costs {post}, leaving {left-post:N0}.";
                }
                if(part==HomeKind.Pad) return "Paid one plate at a time.";
            }
            return part switch
            {
                HomeKind.Furnace=>"Melts iron with graphite to make steel.",
                HomeKind.PowerPost=>"Plug the cable into your ship to power your home.",
                _ when !game.Creative && HomeShape.Framable(part)=>"Full cost including the frame.",
                _=>"Previewing costs nothing."
            };
        }
    }
}
