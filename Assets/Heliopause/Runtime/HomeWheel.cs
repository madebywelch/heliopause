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
        internal const string FurnaceTip="Furnace needs power. Run a power post cable to your ship.";
        internal const string PostTip="Power post. Plug its cable into your ship to power your home.";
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
        Texture2D sector, sectorEdge;

        // One piece of the ring, pointing up. The others are the same one turned.
        static Texture2D Sector(bool edge,int places=HomeWheel.Places)
        {
            const int w=512, h=512;
            var pixels=new Color32[w*h];
            float unit=(places==4?2*(WheelRim+3):2*WheelRim*.42f)/w;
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

        internal void PrepareWheel()
        {
            if(!sector) sector=Sector(false);
            if(!sectorEdge) sectorEdge=Sector(true);
        }

        static Vector2 WheelWay(int place) => new(Sin(place*2*PI/HomeWheel.Places),-Cos(place*2*PI/HomeWheel.Places));

        // Big and dark enough for snow, and never brighter than a lamp at night.
        void DrawWheel(HomeWheel wheel,float w,float h)
        {
            if(!wheel.Open || wheel.Seen<=0) return;
            PrepareWheel();
            float seen=SmoothStep(0,1,wheel.Seen);
            var middle=new Vector2(w*.5f,h*.5f);
            var plain=GUI.matrix;
            GUI.matrix=plain*Matrix4x4.TRS(middle,Quaternion.identity,Vector3.one*Lerp(.93f,1,seen))*Matrix4x4.Translate(-middle);
            var grown=GUI.matrix;
            float unit=2*WheelRim*.42f;
            var box=new Rect(middle.x-unit/2,middle.y-WheelRim-3,unit,unit);
            var parts=HomeWheel.Pages[wheel.Page].parts;
            // The world behind steps back a little, so that the eye finds the ring.
            Fill(0,0,w,h,new Color(0,0,0,.26f*seen));
            for(int i=0;i<parts.Length;i++)
            {
                bool free=parts[i]==HomeKind.None, chosen=i==wheel.Place && !free, next=!free && parts[i]==wheel.Wanted;
                GUI.matrix=grown*Matrix4x4.TRS(middle,Quaternion.Euler(0,0,i*360f/HomeWheel.Places),Vector3.one)*Matrix4x4.Translate(-middle);
                var tint=chosen?Burnished:free?panel:WheelPlate;
                tint.a*=seen;
                GUI.color=tint;
                GUI.DrawTexture(box,sector);
                var edge=chosen || next?Brass:CabinLight.Alpha(SteelText,free?.25f:.55f);
                edge.a*=seen;
                GUI.color=edge;
                GUI.DrawTexture(box,sectorEdge);
            }
            GUI.color=Color.white;
            GUI.matrix=grown;
            for(int i=0;i<parts.Length;i++)
            {
                if(parts[i]==HomeKind.None) continue;
                bool chosen=i==wheel.Place;
                var at=middle+WheelWay(i)*184;
                var price=HomeCost.Of(parts[i]);
                // Two rows stay clear of the shortcut and inside their sector. The battery has the widest.
                // The lower side sectors are too narrow for two items beside each other: three items take three rows.
                string cost=parts[i]==HomeWheel.Room?"Draw it":parts[i]==HomeKind.DrayOutline?"Free":parts[i]==HomeKind.Pad?$"{PadWork.Plates*Items.KitKg} blocks":price.Words;
                bool narrow=i is 3 or 5 && cost.Split(" + ").Length==3;
                float lift=price.Kg==price.Blocks?0:parts[i] is HomeKind.Battery or HomeKind.SolarArray?38:narrow?16:i switch { 0=>12, 1 or 2 or 6 or 7=>28, _=>0 };
                if(game.Tools.Sketch(parts[i]) is Texture2D picture)
                {
                    GUI.color=new Color(1,1,1,seen);
                    GUI.DrawTexture(RowIcon(new Rect(at.x-54,at.y-58,108,70-lift)),picture,ScaleMode.ScaleToFit);
                    GUI.color=Color.white;
                }
                if(!game.Hands.OnPad)
                {
                    var key=middle+WheelWay(i)*112;
                    Plate(new Rect(key.x-10,key.y-10,20,20),chosen?Brass:SteelText,4,1);
                    Text(key.x-16,key.y-14,BeltKeys[i],14,chosen?Brass:Ivory,32,true);
                }
                string title=HomeWheel.Name(parts[i]);
                at.y-=lift;
                Text(at.x-75,at.y+12,title,17,chosen?Color.white:Ivory,150,true);
                if(parts[i]==HomeKind.SolarArray)
                    cost=$"{price.Blocks} blocks + {price.Glass} glass + {price.Aluminium} aluminium + {price.Steel} steel + {price.Wire} wire";
                Materials(at.x,at.y+33,cost,chosen?Brass:SteelText,narrow);
            }
            // Two rows per part, three in a narrow sector, with room for a third row in the hub.
            void Materials(float x,float y,string words,Color tint,bool single=false)
            {
                var items=words.Split(" + ");
                for(int i=0;i<items.Length;i++)
                {
                    string line=items[i];
                    if(!single && i+1<items.Length && (i>0 || items.Length>=4) && !(items.Length==5 && i==2)) line+="   "+items[++i];
                    Text(x-75,y,line,13,tint,150,true);
                    y+=16;
                }
            }
            // Show all pages before the first click, even at the largest text setting.
            int pages=HomeWheel.Pages.Length;
            float width=116*pages, left=middle.x-width/2, y=middle.y-WheelRim-40;
            Plate(new Rect(left,y,width,32),WheelPlate);
            for(int i=0;i<pages;i++)
            {
                float x=left+i*116;
                Text(x,y,HomeWheel.Pages[i].name,16,i==wheel.Page?Ivory:SteelText,116,true);
                if(i==wheel.Page) Fill(x+16,y+29,84,2,Brass);
            }
            Plate(new Rect(middle.x-WheelHub+9,middle.y-WheelHub+9,2*WheelHub-18,2*WheelHub-18),WheelPlate,WheelHub-9);
            Text(middle.x-80,middle.y-51,"Stock",14,SteelText,160,true);
            Text(middle.x-80,middle.y-30,$"{game.Build.Stock:N0} kg",19,Ivory,160,true);
            if(game.Build.Bars is { Kg:>0 } bars) Materials(middle.x,middle.y-3,bars.Words,SteelText);
            if(wheel.Push.magnitude>.08f)
            {
                var tip=middle+new Vector2(wheel.Push.x,-wheel.Push.y).normalized*Lerp(52,WheelHub-13,Clamp01(wheel.Push.magnitude));
                Plate(new Rect(tip.x-4,tip.y-4,8,8),wheel.Place>=0?Brass:Ivory,4);
            }
            GUI.matrix=plain;
            string how=game.Hands.OnPad?$"{Hands.Sign(Btn.R1)}  Next page        Let go to take it":"Click or scroll for pages        Release Q to select";
            Plate(new Rect(left,middle.y+WheelRim+8,width,32),WheelPlate);
            Text(left,middle.y+WheelRim+8,how,15,Ivory,width,true);
            string caption=wheel.Choice==wheel.Wanted?wheel.Line:wheel.Choice switch
            {
                HomeKind.Furnace=>HomeWheel.FurnaceTip,
                HomeKind.PowerPost=>HomeWheel.PostTip,
                _=>wheel.Line
            };
            if(wheel.Choice is not (HomeKind.None or HomeWheel.Room))
            {
                int blocks=wheel.Choice==HomeKind.Pad?PadWork.Plates*Items.KitKg:HomeCost.Of(wheel.Choice).Blocks;
                if(blocks>game.Build.Stock) caption=game.Build.StockShort;
            }
            if(caption.Length>0)
            {
                float span=Max(width,Measured(caption,14)+32);
                Plate(new Rect(middle.x-span/2,y-33,span,32),WheelPlate);
                Text(middle.x-span/2,y-33,caption,14,Brass,span,true);
            }
        }
    }
}
