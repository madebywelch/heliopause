using System;
using UnityEngine;

namespace Heliopause
{
    // Everything printed on the curved glass of the visor: fine lines that catch
    // light, a soft shade behind the letters, and digits in cells of one width.
    // Letters stay level. The lines and the height of each part follow the curve.
    public sealed partial class Instruments
    {
        // How far a line falls between its two ends, and how dark the shade is.
        // The blend is linear: below .8 white letters get lost over sunlit leaves.
        internal static float VisorCurve=9, VisorShade=.88f;

        const int Fine=3;           // texels for each unit, sharp up to 4K
        const int Corner=24, Brim=6;  // size of a corner, room beside a line for its halo
        const int Soft=18, Close=9; // how far the shade reaches beyond a card, a line of text

        static Texture2D visorTurn,visorRun,visorSide,visorArc;
        static float bakedCurve;
        static GUIStyle visorShade,visorClose;
        static Font visorType,visorFigures;

        // Hands the letters back when the card is done. Windows keep their own.
        readonly struct Lettering : IDisposable
        {
            readonly GUIStyle face;
            readonly Font before;
            internal Lettering(GUIStyle face,Font type) { this.face=face; before=face.font; face.font=type; }
            public void Dispose() => face.font=before;
        }

        internal static Font VisorType => visorType?visorType:visorType=Resources.Load<Font>("Type/Inter-Regular");

        Lettering Printed() => new(face,VisorType);

        // A thin line in a dark halo, both as white and black in one texture. The
        // tint colours the line and leaves the halo black.
        static Color32 Stroke(float distance,float light,float core=.7f)
        {
            float line=light*Mathf.Clamp01((core-distance)*Fine*.5f+.5f);
            float halo=.5f*light*Mathf.Exp(-distance*distance/5);
            float alpha=line+halo*(1-line);
            byte white=(byte)(255*Mathf.LinearToGammaSpace(alpha>0?line/alpha:0));
            return new Color32(white,white,white,(byte)(255*alpha));
        }

        static Texture2D Bake(int width,int height,string name,Func<float,float,Color32> at)
        {
            var pixels=new Color32[width*height];
            for(int j=0;j<height;j++)
                for(int i=0;i<width;i++) pixels[(height-1-j)*width+i]=at(i+.5f,j+.5f);
            return KitTexture(width,height,pixels,name);
        }

        static void BakeVisor()
        {
            if(visorTurn && bakedCurve==VisorCurve) return;
            foreach(var old in new[]{visorTurn,visorRun,visorSide,visorArc}) if(old) Destroy(old);
            bakedCurve=VisorCurve;
            const float round=Corner-Brim;
            // Light falls on the corner and fades along both lines away from it.
            visorTurn=Bake(Corner*Fine,Corner*Fine,"Visor corner",(i,j)=>
                Stroke(Mathf.Abs(Vector2.Distance(new(i/Fine,j/Fine),new(Corner,Corner))-round),1));
            int tall=Mathf.CeilToInt((VisorCurve+2*Brim)*Fine);
            float unit=(VisorCurve+2*Brim)/tall;
            Texture2D Along(string name,float core,Func<float,float> light) => Bake(256,tall,name,(i,j)=>
                Stroke(Mathf.Abs(j*unit-Brim-Fall(i/256)),light(i/256),core));
            visorRun=Along("Visor line",.7f,u=>Mathf.Lerp(1,.5f,Mathf.SmoothStep(0,1,u*2)));
            visorArc=Along("Visor gauge",1.9f,_=>1);
            visorSide=Bake(2*Brim*Fine,64,"Visor side",(i,j)=>
                Stroke(Mathf.Abs(i/Fine-Brim),1-Mathf.SmoothStep(0,1,j/64)));
        }

        // From the outer end of a line, 0, to the end nearer to the middle, 1.
        static float Fall(float along) => VisorCurve*(1-along)*(1-along);

        static GUIStyle BakeShade(int reach,string name)
        {
            // One texel for each unit: the nine parts keep their size in units.
            int side=4*reach;
            var texture=Bake(side,side,name,(i,j)=>
            {
                // A card with round corners, half of the reach inside its edge.
                float half=side*.5f, x=Mathf.Max(0,Mathf.Abs(i-half)-half+2*reach-2), y=Mathf.Max(0,Mathf.Abs(j-half)-half+2*reach-2);
                float out01=Mathf.Clamp01(Mathf.Sqrt(x*x+y*y)/(reach*1.5f));
                return new Color32(255,255,255,(byte)(255*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,1,out01)))));
            });
            return new GUIStyle { normal={ background=texture }, border=new RectOffset(2*reach-2,2*reach-2,2*reach-2,2*reach-2) };
        }

        static void Shade(Rect r,GUIStyle style,int reach,Color tint)
        {
            if(Event.current.type!=EventType.Repaint) return;
            GUI.color=tint;
            style.Draw(new Rect(r.x-reach,r.y-reach,r.width+2*reach,r.height+2*reach),false,false,false,false);
            GUI.color=Color.white;
        }

        // Behind a single line of text anywhere on the glass.
        internal static void VisorStrip(Rect r,float opacity=1)
        {
            if(visorClose==null || !visorClose.normal.background) visorClose=BakeShade(Close,"Visor strip");
            Shade(r,visorClose,Close,CabinLight.Alpha(Graphite,VisorShade*opacity));
        }

        static void Slice(Texture2D part,float x,float y,float width,float height,bool right,bool bottom,float from=0,float to=1)
        {
            // Mirrored for the other side of the glass.
            float u=right?1-from:from, across=right?from-to:to-from;
            GUI.DrawTextureWithTexCoords(new Rect(x,y,width,height),part,new Rect(u,bottom?1:0,across,bottom?-1:1),true);
        }

        // A card in a corner of the visor. Its long line lies on the edge next to
        // the rim of the glass and its light comes from the outer corner.
        static void VisorCard(Rect r,bool right,bool bottom,Color line,Color shade,bool window=false)
        {
            BakeVisor();
            if(visorShade==null || !visorShade.normal.background) visorShade=BakeShade(Soft,"Visor shade");
            var dark=r;
            dark.height+=VisorCurve*.5f;
            if(!bottom) dark.y-=VisorCurve*.5f;
            Shade(dark,visorShade,Soft,CabinLight.Alpha(shade,VisorShade));
            if(window) Plate(r,shade,Corner-Brim);
            GUI.color=line;
            for(int end=0;end<2;end++)
            {
                // The outer end lies lower on the brow and higher at the chin.
                bool far=right!=(end==1);
                float lift=end==1?VisorCurve:0;
                float edge=bottom?r.yMax+lift:r.y-lift;
                float x=far?r.xMax+Brim-Corner:r.x-Brim, side=(far?r.xMax:r.x)-Brim;
                float length=r.height*(end==0?.9f:.6f)-Corner+Brim+lift;
                GUI.color=CabinLight.Alpha(line,line.a*(end==0?1:.5f));
                Slice(visorTurn,x,bottom?edge+Brim-Corner:edge-Brim,Corner,Corner,far,bottom);
                Slice(visorSide,side,bottom?edge+Brim-Corner-length:edge-Brim+Corner,2*Brim,length,far,bottom);
            }
            GUI.color=line;
            var run=VisorRun(r,bottom);
            Slice(visorRun,run.x,run.y,run.width,run.height,right,bottom);
            GUI.color=Color.white;
        }

        // Leave space inside the clipping group for the highest point of the arc.
        // The opaque centre keeps pale scenery out of the rows of small print.
        internal static void WindowFrame(Rect pane,bool bottom=false,bool clipped=false)
        {
            if(Event.current.type!=EventType.Repaint) return;
            pane.xMin+=1;
            pane.xMax-=1;
            if(clipped) pane.yMin+=VisorCurve+1;
            VisorCard(pane,false,bottom,CabinLight.Sounding,Inset,true);
        }

        // Nine-slice each finish once. The upper wall shades the well, the lower
        // lip catches light and a short stroke at the corner locates an empty slot.
        enum Finish { Empty, Vacant, Loaded, Held, Selected, Hover, Running, Count }
        static readonly GUIStyle[] wells=new GUIStyle[(int)Finish.Count];

        static GUIStyle BakeWell(Finish state)
        {
            const int side=32, margin=15;
            Color fill=state switch
            {
                Finish.Empty=>Graphite,
                Finish.Vacant=>Color.Lerp(Graphite,Color.black,.55f),
                Finish.Selected=>CabinLight.Selected,
                Finish.Hover or Finish.Running=>Burnished,
                _=>CabinLight.Raised
            };
            Color line=state switch
            {
                Finish.Hover=>Ivory, Finish.Selected=>Brass, Finish.Held=>SteelText, _=>Lip
            };
            bool focus=state is Finish.Selected or Finish.Hover;
            var texture=Bake(side,side,"Window "+state,(x,y)=>
            {
                float dx=Mathf.Min(x,side-x), dy=Mathf.Min(y,side-y);
                float u=Mathf.Max(0,6-dx), v=Mathf.Max(0,6-dy);
                float depth=6-Mathf.Sqrt(u*u+v*v);
                float shadow=.68f*Mathf.Exp(-y*.32f)+.22f*Mathf.Exp(-dx*.42f);
                var face=Color.Lerp(fill,Color.black,shadow);
                float glint=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(8,margin,Mathf.Max(x,y)));
                var edge=focus?line:Color.Lerp(line,CabinLight.Sounding,glint);
                if(!focus && y>side-2) edge=Color.Lerp(edge,SteelText,.14f);
                var pixel=Color.Lerp(face,edge,Mathf.Clamp01((focus?2.5f:1.6f)-depth));
                pixel.a=Mathf.Clamp01(depth+.5f);
                // IMGUI applies the display conversion when drawing this background.
                return pixel;
            });
            return new GUIStyle { normal={ background=texture }, border=new RectOffset(margin,margin,margin,margin) };
        }

        static void Well(Rect r,Finish state)
        {
            if(Event.current.type!=EventType.Repaint) return;
            var style=wells[(int)state];
            if(style==null || !style.normal.background) wells[(int)state]=style=BakeWell(state);
            style.Draw(r,false,false,false,false);
        }

        internal static void WindowRow(Rect r,bool selected=false,bool hover=false) =>
            Well(r,selected?Finish.Selected:hover?Finish.Hover:Finish.Loaded);

        // A place on the belt: shade only, and a lit line under what is in the hand.
        static void VisorSlot(Rect r,bool held)
        {
            VisorStrip(r,held?1:.8f);
            GUI.color=held?Brass:CabinLight.Alpha(SteelText,.45f);
            GUI.DrawTexture(new Rect(r.x+8,r.yMax-1,r.width-16,held?3:1.5f),Texture2D.whiteTexture);
            GUI.color=Color.white;
        }

        static Rect VisorRun(Rect card,bool bottom) => new(card.x+Corner-Brim,
            bottom?card.yMax-Brim:card.y-VisorCurve-Brim,card.width-2*(Corner-Brim),VisorCurve+2*Brim);

        // What is left of something, as a strong stretch of the line under a card.
        static void VisorGauge(Rect card,float left01,Color tint)
        {
            left01=Mathf.Clamp01(left01);
            var run=VisorRun(card,true);
            for(int i=1;i<4;i++)
            {
                float u=i*.25f;
                GUI.color=CabinLight.Alpha(u<=left01?tint:SteelText,.75f);
                GUI.DrawTexture(new Rect(run.x+u*run.width-.75f,run.y+Brim+VisorCurve-Fall(u)-6,1.5f,4),Texture2D.whiteTexture);
            }
            GUI.color=tint;
            if(left01>0) Slice(visorArc,run.x,run.y,run.width*left01,run.height,false,true,0,left01);
            GUI.color=Color.white;
        }

        // Digits in cells of one width, so that a number never shifts. A digit that
        // changes rises a little into its place, the others stand still.
        sealed class VisorFigures
        {
            internal string Shown="";
            internal readonly float[] Since=new float[16];
        }

        void Figures(VisorFigures figures,float x,float y,string text,int size,Color tint)
        {
            if(Event.current.type!=EventType.Repaint) return;
            if(!visorFigures) visorFigures=Resources.Load<Font>("Type/Inter-SemiBold");
            using var type=new Lettering(face,visorFigures);
            if(figures.Shown!=text)
            {
                bool roll=figures.Shown.Length==text.Length;
                for(int i=0;i<text.Length && i<figures.Since.Length;i++)
                    if(!roll) figures.Since[i]=0;
                    else if(figures.Shown[i]!=text[i]) figures.Since[i]=Time.unscaledTime;
                figures.Shown=text;
            }
            float cell=Measured("0",size);
            for(int i=0;i<text.Length;i++)
            {
                char c=text[i];
                float width=char.IsDigit(c)?cell:c==' '?cell*.4f:c is ':' or '.'?cell*.5f:Measured(Letter(c),size);
                float age=i<figures.Since.Length?Mathf.Clamp01((Time.unscaledTime-figures.Since[i])/.18f):1;
                if(c!=' ') Plain(x-8,y+(1-age)*(1-age)*size*.16f,Letter(c),size,CabinLight.Alpha(tint,Mathf.Lerp(.35f,1,age)),width+16,TextAnchor.MiddleCenter);
                x+=width;
            }
        }

        static readonly string[] glyphs=new string[128];
        static string Letter(char c) => c<128?glyphs[c]??=c.ToString():c.ToString();
    }
}
