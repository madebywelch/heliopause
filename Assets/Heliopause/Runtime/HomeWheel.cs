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

        void DrawWheel(HomeWheel wheel,float w,float h)
        {
            if(!wheel.Open || wheel.Seen<=0) return;
            float seen=SmoothStep(0,1,wheel.Seen);
            Fill(0,0,w,h,new Color(0,0,0,.26f*seen));
            var plain=GUI.matrix;
            GUI.matrix=plain*Matrix4x4.Translate(new Vector2(w/2,h/2))*
                Matrix4x4.Scale(Vector3.one*Lerp(.93f,1,seen))*Matrix4x4.Translate(new Vector2(-620,-400));
            var hands=game.Hands;
            var kind=wheel.Choice;
            var site=game.Build.WheelSite;
            int stock=site==null?0:game.Build.WheelStock;
            Plate(new Rect(0,70,1240,74),Graphite,10);
            Text(24,89,"Builder",23,Ivory,180);
            for(int i=0;i<HomeWheel.Pages.Length;i++)
            {
                float x=206+i*145;
                Text(x,92,HomeWheel.Pages[i].name,17,i==wheel.Page?Brass:SteelText,145,true);
                if(i==wheel.Page) Fill(x+20,140,105,3,Brass);
            }
            Text(1140,92,$"{wheel.Page+1} / {HomeWheel.Pages.Length}",16,SteelText,90,true);

            var hub=new Vector2(330,406);
            Plate(new Rect(130,206,400,400),Graphite,200);
            var centre=new Rect(220,296,220,220);
            Plate(centre,Inset,110);
            Plate(centre,Lip,110,1);
            Text(230,360,game.Creative?"Creative":"Building stock",15,SteelText,200,true);
            BlockSign(new Rect(243,393,28,28));
            Text(273,390,game.Creative?"Free":site==null?"?":$"{stock:N0} blocks",21,water,148,true);
            if(!game.Creative) Text(230,425,site==null?"Aim at a site":"In reach",15,SteelText,200,true);
            if(wheel.Push.magnitude>.08f)
            {
                var tip=hub+new Vector2(wheel.Push.x,-wheel.Push.y).normalized*Lerp(85,106,wheel.Push.magnitude);
                Plate(new Rect(tip.x-4,tip.y-4,8,8),wheel.Place>=0?Brass:Ivory,4);
            }
            var parts=HomeWheel.Pages[wheel.Page].parts;
            for(int i=0;i<parts.Length;i++)
            {
                var part=parts[i];
                if(part==HomeKind.None) continue;
                bool focus=i==wheel.Place;
                var at=hub+Vector2.Scale(WheelWay(i),new Vector2(246,193));
                var slot=new Rect(at.x-81,at.y-36,162,72);
                SlotPlate(slot,false,focus,part==wheel.Wanted);
                if(!hands.OnPad) Text(slot.x+6,slot.y+4,BeltKeys[i],13,SteelText,16,true);
                Text(slot.x+15,slot.y+5,HomeWheel.Name(part),16,focus?Brass:Ivory,143,true);
                var price=HomeWheel.Price(part);
                string brief=game.Creative?"Free":part==HomeWheel.Room?"Draw to size":price.Kg==0?"Free":
                    part==HomeKind.Lamp?"Steel, glass, wire":price.Blocks==0?"Materials":price.Kg==price.Blocks?price.Words:
                    price.Kg==price.Blocks+price.Steel?price.Brief:$"{price.Blocks} + materials";
                Text(slot.x,slot.y+32,brief,14,focus?Brass:SteelText,slot.width,true);
            }

            WheelCard(wheel,site,stock);
            Plate(new Rect(0,656,1240,64),Graphite,10);
            string Button(Btn b) => Hands.Sign(game.Settings.Physical(Ctx.Build,b)).ToString();
            string release=hands.OnPad?Button(Btn.L1):KeyMap.Now(KeyMap.Place.Foot,"Q");
            Text(24,673,"Centre to cancel",15,SteelText,206);
            Text(243,673,hands.OnPad?Button(Btn.R1)+"   Change page":"Click or scroll to change page",15,Ivory,310);
            string action=kind==HomeKind.None?"Point to choose a part":$"Release {release} to preview {HomeWheel.Name(kind).ToLowerInvariant()}";
            Plain(552,672,action,17,Brass,660,TextAnchor.MiddleRight);
            GUI.matrix=plain;
        }

        void WheelCard(HomeWheel wheel,HomeSite site,int stock)
        {
            var part=wheel.Choice;
            if(part==HomeKind.None) part=wheel.Wanted;
            var box=new Rect(716,210,524,392);
            CardPlate(box,part==HomeKind.None?"Builder":HomeWheel.Name(part),Ivory);
            Fill(732,262,492,1,Lip);
            if(part==HomeKind.None || part==HomeWheel.Room)
            {
                Text(732,277,game.Creative?"All building parts are free.":part==HomeWheel.Room?"Draw a room to see its full cost.":"Point at a part to see its cost.",17,Ivory,492);
                Text(732,311,wheel.Line,15,Brass,492);
                Text(732,552,"Previewing costs nothing.",16,water,492);
                return;
            }
            var price=HomeWheel.Price(part);
            var bars=price-new HomeCost(price.Blocks);
            int left=stock-price.Blocks;
            string detail=part switch
            {
                HomeKind.Furnace=>"Melts iron with graphite to make steel.",
                HomeKind.PowerPost=>"Transfers power between your ship and home.",
                HomeKind.Pad when !game.Creative=>"Paid one plate at a time.",
                HomeKind.DrayOutline=>"Free preview of the Dray footprint.",
                _ when game.Creative=>"Free in Creative.",
                _ when HomeShape.Framable(part)=>"Full cost including the frame.",
                _=>"Previewing costs nothing."
            };
            Text(732,273,detail,17,Ivory,492);
            string advice="";
            if(game.Creative) advice=part==HomeKind.Furnace?"A furnace needs a floor and power.":"";
            else if(site==null) advice="Aim at the site to check available stock.";
            else if(left<0)
            {
                advice=game.Build.ShipStockDistant(site)
                    ?$"Park within {HomeLedger.Hose} m for ship stock.   Helm > Map > Ship"
                    :"Building crates   /   Helm > Map > Ship";
                Text(732,325,game.StockOffer("blocks"),14,Ivory,492);
            }
            else if(bars.Beyond(game.Build.WheelBars) is { Kg:>0 } missing) advice="Missing "+missing.Words;
            else if(part==HomeKind.Furnace && !site.Standing) advice="A furnace needs a floor.";
            else if(part==HomeKind.Furnace && HomeWheel.NeedsPost(site))
            {
                int post=HomeWheel.Price(HomeKind.PowerPost).Blocks;
                advice=left<post?$"A power post would need {post-left} more blocks.":
                    $"For ship power, Machines / Power post costs {post}, leaving {left-post:N0}.";
            }
            else if(part==HomeKind.PowerPost && HomeWheel.NeedsPost(site)) advice="Plug the cable into your ship to power your home.";
            Text(732,302,advice,15,Brass,492);
            if(part==HomeKind.Furnace)
            {
                KitImage(Stuff.Item(Matter.Iron),RowIcon(new Rect(760,341,78,72)));
                Text(845,357,"+",24,SteelText,52,true);
                KitImage(Stuff.Item(Matter.Graphite),RowIcon(new Rect(918,341,78,72)));
                Text(1014,357,"→",24,water,52,true);
                KitImage(Inventory.Tool.Steel,RowIcon(new Rect(1092,341,78,72)));
            }
            else
            {
                if(game.Tools.Sketch(part) is Texture2D image)
                    GUI.DrawTexture(RowIcon(new Rect(737,337,122,84)),image,ScaleMode.ScaleToFit);
                if(!game.Creative && bars.Kg>0)
                {
                    var items=bars.Words.Split(" + ");
                    for(int i=0;i<items.Length;i++) Text(882+i%2*170,348+i/2*30,items[i],16,SteelText,168);
                }
            }
            Fill(732,437,492,1,Lip);
            if(game.Creative) return;
            Row(451,"Building stock",site==null?null:stock,Ivory);
            Row(497,HomeWheel.Name(part)+" cost",price.Blocks,Ivory);
            Row(543,site!=null && left<0?"Short by":"Left after placing",site==null?null:Abs(left),left<0?Brass:water);
            void Row(float y,string label,int? count,Color tint)
            {
                Text(732,y,label,16,SteelText,285);
                Plain(1017,y,count.HasValue?$"{count:N0} blocks":"?",16,tint,207,TextAnchor.MiddleRight);
            }
        }
    }
}
