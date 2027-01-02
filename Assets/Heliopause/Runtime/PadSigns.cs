using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // The game writes its hints with keys. While a controller is in use the
    // same words are read once more here, and every key becomes the sign of the
    // button that does its work now. New hints need nothing: write "E   Open".
    public sealed partial class Hands
    {
        // One private character stands for each button inside a text.
        const char Base='\uE100';
        internal static char Sign(Btn b) => (char)(Base+(int)b);
        internal static bool Signed(string text)
        {
            foreach(char c in text) if(Drawn(c)) return true;
            return false;
        }
        // Keys and mouse buttons have characters of their own behind the pad.
        const char MouseBase='\uE1F0', KeyBase='\uE200', KeyEnd='\uE300';
        internal const char LeftClick=MouseBase, RightClick=(char)(MouseBase+1), MouseWheel=(char)(MouseBase+2);
        internal static char Sign(Key key) => (char)(KeyBase+(int)key);
        internal static char UpArrow => Sign(Key.UpArrow);
        internal static char DownArrow => Sign(Key.DownArrow);
        internal static Key Cap(char c) => c>=KeyBase && c<KeyEnd ? (Key)(c-KeyBase) : Key.None;
        internal static bool Drawn(char c) => Button(c)!=Btn.None || Cap(c)!=Key.None || c is LeftClick or RightClick or MouseWheel;
        internal static Btn Button(char c) => c>=Base && c<Base+(int)Btn.List ? (Btn)(c-Base) : Btn.None;

        // Sentences that speak of the mouse, or of holding a key, say it their own way.
        static readonly (string keys,string pad)[] Phrases=
        {
            ("Double-click a world to go there     /     Drag to turn     /     Hold T to look ahead","{Cross} World, twice to go there     /     {RS} Turn     /     Hold {Right} to look ahead"),
            ("Double-click the planet or its moon     /     Hold T to look ahead","{Cross} Planet or moon, twice to go there     /     Hold {Right} to look ahead"),
            ("Drag to turn     /     Scroll to zoom","{RS} Turn     /     {L2} {R2} Zoom"),
            ("Type a name     /     Enter to save","Type a name or keep this one     /     {Square} Save"),
            ("Hold C to land. Release to hover.","Hold {L2} to land. Release to hover."),
            ("Tap X to brake before landing.","Tap {Circle} to brake before landing."),
            ("Tap C to descend. You keep sinking when you let go. X or H brakes and holds.",
                "Squeeze {L2} to descend. You keep sinking when you let go. {Circle} brakes and holds."),
            ("Hold W to go. Pull the nose up or hold Space to climb. The mouse wheel limits your speed. X brakes to a stop.",
                "{LS} goes, {RS} steers and {R2} climbs. {Circle} brakes to a stop. {Cross} keeps the speed. {Down} has the rest."),
            ("Hold Space to lift off, then W to go.","Hold {R2} to lift off, then push {LS} to go."),
            ("move the mouse up for Dig","push {RS} up for Dig"),
            ("Move the mouse to orbit the ship.","{RS} turns the camera around the ship."),
            ("Move the mouse to look for them.","{RS} looks for them."),
            ("Move the mouse to look around.","{RS} looks around."),
            ("Roll the mouse wheel up to go faster.","{Down} opens the list. Raise the speed limit there."),
            ("WHEEL UP TO GO FASTER","{Down} SPEED LIMIT UP"),
            ("HOLD W TO GO. SHIFT ONLY BOOSTS","PUSH {LS} TO GO. {L3} ONLY BOOSTS"),
            (", or hold Option and click the planet.",". The map on {Touch} has it too."),
            ("Hold right click to look around","Hold {R3} and tilt it to look around"),
            ("Option + E","Hold {Circle}, press {Square} to"),
            ("Alt + E","Hold {Circle}, press {Square} to"),
            ("Hold Option","Press {Square}"),
            ("Option + double click","{Cross} twice"),
            ("Opt + click","{Square} aim"),
            ("Drag between slots, or hold Shift and click to send across.","{Cross} Use     /     {Square} Pick up, put down     /     {Triangle} Send across"),
            ("Click to inspect. Drag between slots to move or swap.","{Cross} Use     /     {Square} Pick up, put down"),
            ("Release to","{Square} to"), ("Right click or Esc to cancel","{Circle} to cancel"), ("Tab or Esc to return","{Circle} to return"),
            ("Wheel turn","{Left} {Right} turn"),
            ("W / S   Push","{R2} {L2}   Push"), ("W / S   Drive     A / D   Steer","{R2} {L2}   Drive     {LS}   Steer"),
            ("W A S D","{LS}"),
            ("Hold X to fold","Hold {L2} to fold"),
            ("Left button takes, right button gives, R levels, the wheel sets the width.","{R2} takes, {L2} gives, {R3} levels, {Left} {Right} set the width."),
        };

        // Longest first, because "Right-click" begins like nothing else but holds "click".
        static readonly (string name,Key key)[] Names=
        {
            ("Right-click",Key.None), ("Right click",Key.None), ("right click",Key.None),
            ("`",Key.Backquote), ("Option",Key.LeftAlt), ("OPTION",Key.LeftAlt), ("Space",Key.Space), ("SPACE",Key.Space), ("Shift",Key.LeftShift), ("SHIFT",Key.LeftShift),
            ("Enter",Key.Enter), ("Click",Key.None), ("click",Key.None), ("Ctrl",Key.LeftCtrl), ("Tab",Key.Tab), ("TAB",Key.Tab), ("Esc",Key.Escape),
            ("Alt",Key.LeftAlt), ("F1",Key.F1), ("F2",Key.F2), ("F4",Key.F4)
        };

        readonly Dictionary<string,string> said=new();
        Ctx saidIn;
        float saidUntil;
        readonly StringBuilder words=new();

        // Only prompts painted by PadSigns can carry the private keyboard characters.
        internal string Prompt(string text) => OnPad ? Say(text) : KeyMap.Caps(text);

        // The same text with keys, or with signs while the controller is in use.
        internal string Say(string text)
        {
            if(!OnPad || game==null) return KeyMap.Tell(text);
            if(string.IsNullOrEmpty(text) || text.Length<2) return text;
            // What a button does can change with the ship, so nothing is kept for long.
            if(saidIn!=Context || Time.unscaledTime>saidUntil || said.Count>300)
            {
                said.Clear();
                saidIn=Context;
                saidUntil=Time.unscaledTime+.25f;
            }
            if(!said.TryGetValue(text,out string result)) said[text]=result=Translate(text);
            return result;
        }

        string Translate(string text)
        {
            if(text.Contains("Use keys 1 to 8 on foot"))
                text=text.Replace("Use keys 1 to 8 on foot",$"{Sign(game.Settings.Physical(Ctx.Foot,Btn.L1))} {Sign(game.Settings.Physical(Ctx.Foot,Btn.R1))} on foot");
            foreach(var (keys,own) in Phrases)
            {
                int at=text.IndexOf(keys,StringComparison.Ordinal);
                if(at<0) continue;
                text=text[..at]+Fill(own)+text[(at+keys.Length)..];
            }
            words.Clear();
            for(int i=0;i<text.Length;)
            {
                // [ I ] is a key in its frame.
                if(i+4<text.Length && text[i]=='[' && text[i+4]==']' && Read(text,i+2,out _,out string framed)) { Put(framed); i+=5; continue; }
                if(Read(text,i,out int length,out string sign)) { Put(sign); i+=length; }
                else words.Append(text[i++]);
            }
            return words.ToString();
        }

        static string Fill(string own)
        {
            var filled=new StringBuilder();
            for(int i=0;i<own.Length;i++)
            {
                int end=own[i]=='{'?own.IndexOf('}',i):-1;
                if(end<0) { filled.Append(own[i]); continue; }
                filled.Append(Sign(Enum.Parse<Btn>(own.AsSpan(i+1,end-i-1).ToString())));
                i=end;
            }
            return filled.ToString();
        }

        // A sign that has to be held says so once: "Press F" becomes "Hold" and the sign.
        void Put(string sign)
        {
            if(sign[0] is not ('+' or '=')) { words.Append(sign); return; }
            string before=words.ToString().TrimEnd();
            if(sign[0]=='=')
            {
                // Nobody holds the button of the list. It opens, and the action is in it.
                if(before.EndsWith("hold",StringComparison.OrdinalIgnoreCase))
                {
                    words.Length=before.Length-4;
                    words.Append(before[^4]=='h'?"open ":before[^1]=='D'?"OPEN ":"Open ");
                }
                words.Append(sign,1,sign.Length-1);
                return;
            }
            bool loud=before.EndsWith("PRESS",StringComparison.Ordinal) || saidLoud;
            if(before.EndsWith("press",StringComparison.OrdinalIgnoreCase))
            {
                bool small=before[^5]=='p';
                words.Length=before.Length-5;
                words.Append(loud?"HOLD ":small?"hold ":"Hold ");
            }
            else if(!before.EndsWith("hold",StringComparison.OrdinalIgnoreCase)) words.Append(loud?"HOLD ":before.Length==0 || before[^1] is '.' or '/' ?"Hold ":"hold ");
            words.Append(sign,1,sign.Length-1);
        }
        bool saidLoud;

        bool Read(string text,int at,out int length,out string sign)
        {
            length=0;
            sign=null;
            char before=at>0?text[at-1]:' ';
            if(char.IsLetterOrDigit(before) || before is '\'' or '°' or '-' or '_' or '/') return false;
            bool Ends(int i) => i>=text.Length || !char.IsLetterOrDigit(text[i]) && text[i] is not ('\'' or '-' or '_' or '/');
            foreach(var (name,key) in Names)
            {
                if(string.CompareOrdinal(text,at,name,0,name.Length)!=0 || !Ends(at+name.Length)) continue;
                string rest=text[(at+name.Length)..];
                // Enter is also something to do with an address.
                if(name=="Enter" && (rest.StartsWith(" a ",StringComparison.Ordinal) || rest.StartsWith(" the ",StringComparison.Ordinal))) return false;
                length=name.Length;
                sign=key!=Key.None ? For(key,rest) : name[0] is 'R' or 'r' ? Best(Context==Ctx.Map?Act.Edit:Act.Inspect) :
                    Best((Context & (Ctx.Build|Ctx.Kit))!=0?Act.Place:(Context & Ctx.Earth)!=0?Act.Dig:Act.Click);
                return sign!=null;
            }
            char c=text[at];
            // A lone A is an article. After one blank a letter behind a figure is a unit or a compass point.
            if(c is <'B' or >'Z' || !Ends(at+1) || text.Length==1) return false;
            bool Blank(int i) => i>=0 && i<text.Length && text[i]==' ';
            if(Blank(at-1) && at>1 && text[at-2] is '°' or >='0' and <='9') return false;
            // L 0.2° is a bank to the left, and H E L I O is a word with air in it.
            if(Blank(at+1) && at+2<text.Length && (char.IsDigit(text[at+2]) || char.IsUpper(text[at+2]) && (at+3==text.Length || Blank(at+3)))) return false;
            if(Blank(at-1) && at>1 && char.IsUpper(text[at-2]) && (at==2 || Blank(at-3))) return false;
            length=1;
            sign=For(Key.A+(c-'A'),text[(at+1)..]);
            return sign!=null;
        }

        // The words say what happens, the table says which button does it here.
        string For(Key key,string rest)
        {
            var seat=Under(game);
            if(key==Key.F && rest.Contains("at side door",StringComparison.OrdinalIgnoreCase)) seat=Ctx.Foot;
            else if((Context & Ctx.World)==0)
            {
                // A menu speaks for itself first, then for the seat below it.
                var menu=Context==Ctx.Card?Ctx.Card|Ctx.Map:Context;
                foreach(var (act,keys) in Keys) if(Array.IndexOf(keys,key)>=0 && Found(act,menu,true) is string here) return here;
            }
            if(key is Key.W or Key.S or Key.A or Key.D)
                return (seat & Ctx.Bike)==0 || key is Key.A or Key.D ? Sign(Btn.LS).ToString() : Sign(key==Key.W?Btn.R2:Btn.L2).ToString();
            bool Spoken(Act act) => act is not (Act.RollLeft or Act.RollRight or Act.Restart or Act.Across or Act.CaretLeft or Act.CaretRight);
            for(int pass=0;pass<3;pass++)
                foreach(var (act,keys) in Keys)
                    if(Spoken(act) && Array.IndexOf(keys,key)>=0 &&
                        Found(act,pass<2?seat:Ctx.Any,pass==0) is string sign) return sign;
            return null;
        }

        string Best(Act act) => Found(act,Context,true)??Found(act,Under(game),true)??Found(act,Ctx.Any,false);

        string Found(Act act,Ctx on,bool now)
        {
            foreach(var r in Rows)
            {
                if(r.Act!=act || (r.On & on)==0 || now && r.When?.Invoke(game)==false) continue;
                var button=game.Settings.Physical(on,r.Btn);
                string sign=Sign(button==Btn.List?Btn.Down:button).ToString();
                return button==Btn.List?"="+sign:r.Hold>0?"+"+sign:sign;
            }
            foreach(var (covered,by,where) in Covered) if(covered==act && (where & on)!=0) return Found(by,on & where,now);
            return null;
        }

        // Plain text for surfaces without button glyphs.
        internal static string Print(string text)
        {
            if(current?.OnPad!=true) return KeyMap.Tell(text);
            current.saidLoud=true;
            text=current.Say(text);
            current.saidLoud=false;
            return Spell(text,current.Sony);
        }

        // Every sign as its word, for panels and logs.
        internal static string Spell(string text,bool sony)
        {
            if(!Signed(text)) return text;
            var line=new StringBuilder();
            foreach(char c in text)
            {
                if(Button(c) is var b && b!=Btn.None) line.Append(Word(b,sony));
                else if(Cap(c) is var key && key!=Key.None) line.Append(KeyMap.Name(key));
                else if(c==MouseWheel) line.Append("Wheel");
                else if(c is LeftClick or RightClick) line.Append(c==LeftClick?"Click":"Right click");
                else line.Append(c);
            }
            return line.ToString();
        }

        internal static string Word(Btn b,bool sony) => b switch
        {
            Btn.Cross=>sony?"CROSS":"A", Btn.Circle=>sony?"CIRCLE":"B", Btn.Square=>sony?"SQUARE":"X", Btn.Triangle=>sony?"TRIANGLE":"Y",
            Btn.L1=>sony?"L1":"LB", Btn.R1=>sony?"R1":"RB", Btn.L2=>sony?"L2":"LT", Btn.R2=>sony?"R2":"RT", Btn.L3=>sony?"L3":"LS", Btn.R3=>sony?"R3":"RS",
            Btn.Up=>"D-PAD UP", Btn.Down=>"D-PAD DOWN", Btn.Left=>"D-PAD LEFT", Btn.Right=>"D-PAD RIGHT",
            Btn.Options=>sony?"OPTIONS":"MENU", Btn.Create=>sony?"CREATE":"SHARE", Btn.Touch=>sony?"TOUCHPAD":"VIEW",
            Btn.LS=>"L STICK", Btn.RS=>"R STICK", _=>""
        };
    }

    // The signs themselves: controller buttons, keycaps and the mouse, drawn
    // from plain shapes at one height. The four face buttons keep their colours.
    internal static class PadSigns
    {
        static readonly Dictionary<char,Texture2D> shapes=new();
        const float Tall=1.34f;

        static bool Shaped(Btn b,bool sony) => b is >=Btn.Up and <=Btn.Right || sony && b is >=Btn.Cross and <=Btn.Triangle;
        static bool Round(Btn b) => b is >=Btn.Cross and <=Btn.Triangle or Btn.L3 or Btn.R3 or Btn.LS or Btn.RS;
        static string Cap(Btn b,bool sony) => b switch { Btn.LS=>"L", Btn.RS=>"R", _=>Hands.Word(b,sony) };

        internal static float Width(Btn b,bool sony,float size) => Shaped(b,sony) || Round(b) ? size*Tall : size*(.78f+.56f*Cap(b,sony).Length);

        static bool Arrow(Key key) => key is Key.UpArrow or Key.DownArrow or Key.LeftArrow or Key.RightArrow;

        static float Width(char sign,bool sony,float size)
        {
            if(Hands.Button(sign) is var b && b!=Btn.None) return Width(b,sony,size);
            var key=Hands.Cap(sign);
            return key==Key.None ? size : Arrow(key) ? size*Tall : size*Mathf.Max(Tall,.8f+.45f*KeyMap.Name(key).Length);
        }

        internal static float Draw(char sign,bool sony,float x,float y,float size,Color tint,GUIStyle face)
        {
            if(Hands.Button(sign) is var b && b!=Btn.None) return Draw(b,sony,x,y,size,tint,face);
            float width=Width(sign,sony,size), tall=size*Tall;
            var box=new Rect(x,y-tall/2,width,tall);
            var key=Hands.Cap(sign);
            var ink=Ink(tint);
            if(key==Key.None)
            {
                Stamp(new Rect(box.center.x-tall/2,box.y,tall,tall),sign,ink);
                return width;
            }
            // The heavier foot is the front of the cap.
            Plate(box,CabinLight.Raised,ink,new Vector4(1,1,1,Mathf.Max(2,size*.15f)),Vector4.one*(tall*.2f));
            box.height-=size*.08f;
            if(Arrow(key)) { Stamp(box,sign,ink); return width; }
            string cap=KeyMap.Name(key);
            // A lone accent or comma is hardly seen at the size of a letter.
            bool mark=cap.Length==1 && !char.IsLetterOrDigit(cap[0]);
            if(cap=="`") box.y+=size*.2f;
            Letter(box,cap,size*(mark?1.2f:.85f),ink,face);
            return width;
        }

        // On a light button the sign keeps its dark plate and turns its ink light.
        static Color Ink(Color tint) => tint.maxColorComponent<.1f ? CabinLight.Alpha(CabinLight.Porcelain,tint.a) : tint;

        static Color Paint(Btn b,bool sony,Color ink)
        {
            int rgb=b switch
            {
                Btn.Cross=>sony?0x8FB8F0:0x8FD98A, Btn.Circle=>0xFF8A80,
                Btn.Square=>sony?0xF0A0CF:0x8FB8F0, Btn.Triangle=>sony?0x7FDDB0:0xF2D06B, _=>-1
            };
            if(rgb<0) return ink;
            Color own=new Color32((byte)(rgb>>16),(byte)(rgb>>8&255),(byte)(rgb&255),255);
            return CabinLight.Alpha(own.linear,ink.a);
        }

        static void Plate(Rect box,Color fill,Color rim,Vector4 border,Vector4 round)
        {
            var saved=GUI.color;
            GUI.color=Color.white;
            GUI.DrawTexture(box,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,CabinLight.Alpha(fill,rim.a),Vector4.zero,round);
            GUI.DrawTexture(box,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,CabinLight.Alpha(rim,rim.a*.6f),border,round);
            GUI.color=saved;
        }

        internal static void Stamp(Rect box,char sign,Color ink)
        {
            var saved=GUI.color;
            GUI.color=ink;
            GUI.DrawTexture(box,Shape(sign));
            GUI.color=saved;
        }

        static void Letter(Rect box,string cap,float size,Color ink,GUIStyle face)
        {
            var (font,anchor,colour,style)=(face.fontSize,face.alignment,face.normal.textColor,face.fontStyle);
            face.fontSize=Mathf.RoundToInt(size);
            face.alignment=TextAnchor.MiddleCenter;
            face.fontStyle=FontStyle.Bold;
            face.normal.textColor=face.hover.textColor=ink;
            GUI.Label(new Rect(box.x-8,box.y-6,box.width+16,box.height+12),cap,face);
            (face.fontSize,face.alignment,face.normal.textColor,face.fontStyle)=(font,anchor,colour,style);
            face.hover.textColor=colour;
        }

        // X is the left edge and Y the middle. Returns the width it took.
        internal static float Draw(Btn b,bool sony,float x,float y,float size,Color tint,GUIStyle face)
        {
            float width=Width(b,sony,size), tall=size*Tall;
            var box=new Rect(x,y-tall/2,width,tall);
            var ink=Ink(tint);
            if(b is >=Btn.Up and <=Btn.Right) { Stamp(box,Hands.Sign(b),ink); return width; }
            // Triggers are round at the top, the buttons above them all around.
            float round=Round(b)?tall/2:tall*.28f, top=b is Btn.L2 or Btn.R2?tall/2:round;
            Plate(box,CabinLight.Hull,ink,Vector4.one*Mathf.Max(1,size*.09f),new Vector4(top,top,round,round));
            var paint=Paint(b,sony,ink);
            if(Shaped(b,sony)) { Stamp(box,Hands.Sign(b),paint); return width; }
            string cap=Cap(b,sony);
            Letter(box,cap,size*(cap.Length>2?.66f:.78f),paint,face);
            return width;
        }

        // Distance to a stroke or an outline, sharp at any size through its mips.
        static Texture2D Shape(char sign)
        {
            if(shapes.TryGetValue(sign,out var made) && made) return made;
            const int n=96;
            var b=Hands.Button(sign);
            var pixels=new Color32[n*n];
            static float Segment(Vector2 p,Vector2 a,Vector2 b)
            {
                var ab=b-a;
                return (p-a-ab*Mathf.Clamp01(Vector2.Dot(p-a,ab)/ab.sqrMagnitude)).magnitude;
            }
            static float Box(Vector2 p,Vector2 half)
            {
                var d=new Vector2(Mathf.Abs(p.x),Mathf.Abs(p.y))-half;
                return Vector2.Max(d,Vector2.zero).magnitude+Mathf.Min(0,Mathf.Max(d.x,d.y));
            }
            for(int i=0;i<pixels.Length;i++)
            {
                var p=new Vector2((2*(i%n)+1f)/n-1,(2*(i/n)+1f)/n-1);
                float ink, back;
                if(Arrow(Hands.Cap(sign)))
                {
                    var way=Hands.Cap(sign) switch { Key.UpArrow=>Vector2.up, Key.DownArrow=>Vector2.down,
                        Key.LeftArrow=>Vector2.left, _=>Vector2.right };
                    var q=new Vector2(Mathf.Abs(p.x*way.y-p.y*way.x),Vector2.Dot(p,way));
                    ink=Mathf.Min(Segment(q,new(0,-.49f),new(0,.49f)),Segment(q,new(0,.49f),new(.4f,.08f)))-.085f;
                    back=1;
                }
                else if(b==Btn.None)
                {
                    // A mouse from above, with the button that is meant filled.
                    float body=Box(p,new Vector2(.16f,.44f))-.44f;
                    float side=sign==Hands.LeftClick?-p.x:p.x;
                    float button=Mathf.Max(body+.05f,Mathf.Max(.07f-side,.12f-p.y));
                    float seam=Mathf.Max(body,Mathf.Min(Mathf.Abs(p.y-.05f)-.035f,Mathf.Max(Mathf.Abs(p.x)-.035f,.05f-p.y)));
                    ink=Mathf.Min(Mathf.Min(Mathf.Abs(body+.04f)-.045f,button),seam);
                    if(sign==Hands.MouseWheel)
                        ink=Mathf.Min(Mathf.Abs(body+.04f)-.045f,Box(p-new Vector2(0,.34f),new Vector2(.08f,.21f))-.09f);
                    back=body;
                }
                else if(b>=Btn.Up)
                {
                    // The whole pad in outline and the arm that is meant filled.
                    float cross=Mathf.Min(Box(p,new Vector2(.30f,.86f)),Box(p,new Vector2(.86f,.30f)));
                    var way=b switch { Btn.Up=>Vector2.up, Btn.Down=>Vector2.down, Btn.Left=>Vector2.left, _=>Vector2.right };
                    float arm=Box(p-way*.58f,Mathf.Abs(way.x)>0?new Vector2(.25f,.27f):new Vector2(.27f,.25f));
                    ink=Mathf.Min(Mathf.Abs(cross+.03f)-.05f,arm);
                    back=cross;
                }
                else
                {
                    const float r=.40f, thick=.085f;
                    float shape=b switch
                    {
                        Btn.Cross=>Mathf.Min(Segment(p,new(-r,-r),new(r,r)),Segment(p,new(-r,r),new(r,-r))),
                        Btn.Circle=>Mathf.Abs(p.magnitude-.45f),
                        Btn.Square=>Mathf.Abs(Box(p,new Vector2(.38f,.38f))),
                        _=>Mathf.Min(Segment(p,new(-.47f,-.30f),new(.47f,-.30f)),Mathf.Min(Segment(p,new(-.47f,-.30f),new(0,.50f)),Segment(p,new(.47f,-.30f),new(0,.50f))))
                    };
                    ink=shape-thick;
                    back=1;
                }
                float drawn=Mathf.Clamp01(.5f-ink*n*.5f), plate=Mathf.Clamp01(.5f-back*n*.5f)*.72f;
                // Ink takes the tint. The plate behind stays nearly black under any of them.
                float alpha=drawn+plate*(1-drawn), light=alpha>0?(drawn+.07f*plate*(1-drawn))/alpha:0;
                byte v=(byte)(255*light);
                pixels[i]=new Color32(v,v,v,(byte)(255*alpha));
            }
            var texture=new Texture2D(n,n,TextureFormat.RGBA32,true) { name=(b==Btn.None?"Mouse":b.ToString())+" sign", filterMode=FilterMode.Trilinear, wrapMode=TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return shapes[sign]=texture;
        }

        // Text with signs in it, as long as it will be on the screen.
        static readonly GUIContent run=new();
        internal static float Measure(string text,bool sony,GUIStyle face)
        {
            float width=0;
            for(int from=0;from<text.Length;)
            {
                char sign=text[from];
                if(Hands.Drawn(sign)) { width+=Width(sign,sony,face.fontSize)+face.fontSize*.12f; from++; continue; }
                int to=from;
                while(to<text.Length && !Hands.Drawn(text[to])) to++;
                width+=Length(text.Substring(from,to-from),face);
                from=to;
            }
            return width;
        }

        // The size of a label leaves out blanks at its ends.
        static float Length(string text,GUIStyle face)
        {
            run.text="."+text+".";
            float width=face.CalcSize(run).x;
            run.text="..";
            return width-face.CalcSize(run).x;
        }

        internal static void Write(Rect r,string text,bool sony,Color tint,GUIStyle face)
        {
            float width=Measure(text,sony,face), size=face.fontSize;
            var anchor=face.alignment;
            float x=anchor is TextAnchor.MiddleCenter ? r.x+(r.width-width)/2 : anchor is TextAnchor.MiddleRight ? r.xMax-width : r.x+face.padding.left;
            face.alignment=TextAnchor.MiddleLeft;
            for(int from=0;from<text.Length;)
            {
                char sign=text[from];
                if(Hands.Drawn(sign)) { x+=Draw(sign,sony,x,r.center.y,size,tint,face)+size*.12f; from++; continue; }
                int to=from;
                while(to<text.Length && !Hands.Drawn(text[to])) to++;
                string part=text.Substring(from,to-from);
                float length=Length(part,face);
                GUI.Label(new Rect(x-face.padding.left,r.y,length+face.padding.horizontal+4,r.height),part,face);
                x+=length;
                from=to;
            }
            face.alignment=anchor;
        }
    }
}
