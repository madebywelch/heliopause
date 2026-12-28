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
            ("Shell",new[]{ Room, HomeKind.Deck, HomeKind.Wall, HomeKind.Window, HomeKind.Door, HomeKind.Roof, HomeKind.Steps, HomeKind.None }),
            ("Machines",new[]{ HomeKind.AirUnit, HomeKind.Battery, HomeKind.Solar, HomeKind.Turbine, HomeKind.PowerPost, HomeKind.Dock, HomeKind.Press, HomeKind.Panel }),
            ("Living",new[]{ HomeKind.Lamp, HomeKind.Locker, HomeKind.Bunk, HomeKind.Table, HomeKind.Chair, HomeKind.Shelf, HomeKind.Furnace, HomeKind.Closet }),
            ("Robots",new[]{ HomeKind.Pad, HomeKind.Charger, HomeKind.None, HomeKind.None, HomeKind.None, HomeKind.None, HomeKind.None, HomeKind.None })
        };

        const float Show=.09f, Far=90, Least=42, Settled=.28f;
        internal bool Open { get; private set; }
        internal int Page { get; private set; }
        internal int Place { get; private set; }=-1;
        // From nothing to there, for the drawing.
        internal float Seen { get; private set; }
        // Where the hand pushes, at most one.
        internal Vector2 Push { get; private set; }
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
        static readonly Color WheelPlate=new(.010f,.012f,.013f,.985f);
        Texture2D sector, sectorEdge;

        // One eighth of the ring, pointing up. The others are the same one turned.
        static Texture2D Sector(bool edge)
        {
            const int w=512, h=512;
            var pixels=new Color32[w*h];
            float unit=2*WheelRim*.42f/w;
            for(int i=0;i<pixels.Length;i++)
            {
                // From the middle of the wheel, in units of the screen.
                var p=new Vector2((i%w+.5f-w/2f)*unit,WheelRim+3-(h-1-i/w+.5f)*unit);
                float r=p.magnitude;
                // Straight gaps of the same width from the hub to the rim.
                float side=Abs(p.x)*Cos(PI/HomeWheel.Places)-p.y*Sin(PI/HomeWheel.Places)+3.2f;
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

        // Big and dark enough for snow, and never brighter than a lamp at night.
        void DrawWheel(HomeWheel wheel,float w,float h)
        {
            if(!wheel.Open || wheel.Seen<=0) return;
            if(!sector) { sector=Sector(false); sectorEdge=Sector(true); }
            float seen=SmoothStep(0,1,wheel.Seen);
            var middle=new Vector2(w*.5f,h*.5f-8);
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
                bool free=parts[i]==HomeKind.None, chosen=i==wheel.Place && !free;
                GUI.matrix=grown*Matrix4x4.TRS(middle,Quaternion.Euler(0,0,i*360f/HomeWheel.Places),Vector3.one)*Matrix4x4.Translate(-middle);
                var tint=chosen?new Color(.155f,.078f,.026f,.99f):free?new Color(.010f,.012f,.013f,.80f):WheelPlate;
                tint.a*=seen;
                GUI.color=tint;
                GUI.DrawTexture(box,sector);
                var edge=chosen?Brass:new Color(.30f,.29f,.26f,free?.25f:.55f);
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
                if(game.Tools.Sketch(parts[i]) is Texture2D picture)
                {
                    GUI.color=new Color(1,1,1,seen);
                    GUI.DrawTexture(new Rect(at.x-54,at.y-58,108,76),picture,ScaleMode.ScaleToFit);
                    GUI.color=Color.white;
                }
                Text(at.x-75,at.y+12,HomeWheel.Name(parts[i]),17,chosen?Color.white:Ivory,150,true);
                Text(at.x-75,at.y+33,parts[i]==HomeWheel.Room?"Draw it":parts[i]==HomeKind.Pad?$"{PadWork.Plates} crates":$"{HomeShape.Kg(parts[i])} kg",13,chosen?Brass:SteelText,150,true);
            }
            // The hub names the page, and a short line shows where the hand pushes.
            Plate(new Rect(middle.x-WheelHub+9,middle.y-WheelHub+9,2*WheelHub-18,2*WheelHub-18),WheelPlate,WheelHub-9);
            Text(middle.x-80,middle.y-25,HomeWheel.Pages[wheel.Page].name,21,Ivory,160,true);
            for(int i=0;i<HomeWheel.Pages.Length;i++)
            {
                float x=middle.x+(i-(HomeWheel.Pages.Length-1)*.5f)*17;
                float size=i==wheel.Page?8:6;
                Plate(new Rect(x-size/2,middle.y+22-size/2,size,size),i==wheel.Page?Brass:new Color(.36f,.35f,.31f),size/2);
            }
            if(wheel.Push.magnitude>.08f)
            {
                var tip=middle+new Vector2(wheel.Push.x,-wheel.Push.y).normalized*Lerp(52,WheelHub-13,Clamp01(wheel.Push.magnitude));
                Plate(new Rect(tip.x-4,tip.y-4,8,8),wheel.Place>=0?Brass:Ivory,4);
            }
            GUI.matrix=plain;
            string how=game.Hands.OnPad?$"{Hands.Sign(Btn.R1)}  Next page        Let go to take it":"Click  Next page        Let go to take it";
            Plate(new Rect(middle.x-170,middle.y+WheelRim+12,340,33),new Color(WheelPlate.r,WheelPlate.g,WheelPlate.b,WheelPlate.a*seen));
            Text(middle.x-170,middle.y+WheelRim+13,how,15,Ivory,340,true);
        }
    }
}
