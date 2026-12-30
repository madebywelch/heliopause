using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // What the controller adds to the screen: the list, the ring of a button
    // that has to be held, and the page that shows the layout.
    public sealed partial class Instruments
    {
        Ctx shownLayout;
        static readonly (Ctx on,string name)[] Layouts=
        {
            (Ctx.Foot,"On foot"), (Ctx.Flight,"Flight"), (Ctx.Aim,"Screens"), (Ctx.Trike,"Vehicles"), (Ctx.Space,"In space"), (Ctx.Build,"Builder"), (Ctx.Earth,"Soil hose"), (Ctx.Crane,"Crane"), (Ctx.Map,"Map")
        };
        static readonly Btn[] LeftHand={ Btn.L2, Btn.L1, Btn.Up, Btn.Left, Btn.Right, Btn.Down, Btn.LS, Btn.L3, Btn.Create },
            RightHand={ Btn.R2, Btn.R1, Btn.Triangle, Btn.Circle, Btn.Cross, Btn.Square, Btn.RS, Btn.R3, Btn.Touch };
        // Where each button lies on the picture, from its middle, in its own widths.
        static readonly (Btn b,float x,float y)[] Places=
        {
            (Btn.L2,-.34f,-.335f), (Btn.L1,-.34f,-.265f), (Btn.R2,.34f,-.335f), (Btn.R1,.34f,-.265f), (Btn.Create,-.215f,-.165f), (Btn.Options,.215f,-.165f),
            (Btn.Up,-.33f,-.13f), (Btn.Left,-.385f,-.045f), (Btn.Right,-.275f,-.045f), (Btn.Down,-.33f,.04f), (Btn.Triangle,.33f,-.13f), (Btn.Square,.265f,-.045f),
            (Btn.Circle,.395f,-.045f), (Btn.Cross,.33f,.04f), (Btn.LS,-.15f,.012f), (Btn.RS,.15f,.012f), (Btn.Touch,0,-.13f)
        };
        Texture2D body;
        // What a button does there, from the table that does it.
        static readonly Dictionary<(Ctx,Btn),string> layoutLines=new();
        string Does(Ctx on,Btn b)
        {
            b=game.Settings.Logical(on,b);
            if(layoutLines.TryGetValue((on,b),out string line)) return line;
            var said=new List<string>();
            foreach(var r in Hands.Rows)
            {
                if(r.Btn!=b || (r.On & on)==0) continue;
                string label=r.Label+(r.Hold>0?", hold":"");
                int same=said.FindIndex(s=>s==r.Label || s.StartsWith(r.Label+","));
                if(same<0) said.Add(label);
                else if(r.Hold>0) said[same]=r.Label+", hold in flight";
            }
            // The stick steers in flight and looks about everywhere else.
            if(b==Btn.RS && on==Ctx.Flight) said.Remove("Look");
            if(b==Btn.RS && on==Ctx.Aim) { said.Clear(); said.Add("Move the pointer"); }
            if(b==Btn.LS && on==Ctx.Map) said.Add("Move the pointer");
            if(b==Btn.RS && on==Ctx.Map) said.Add("Turn the globe");
            if(on is Ctx.Aim or Ctx.Map && b>=Btn.Up && b<=Btn.Right) { said.Clear(); said.Add("Jump that way"); }
            return layoutLines[(on,b)]=string.Join("  /  ",said);
        }

        int buttonIndex;
        Btn firstButton;
        Btn SelectedButton => FlightSettings.FootButtons[buttonIndex];

        void StepButton(int way)
        {
            int count=FlightSettings.FootButtons.Length;
            buttonIndex=(buttonIndex+way+count)%count;
        }

        void PickButton()
        {
            if(firstButton==Btn.None) firstButton=SelectedButton;
            else
            {
                game.Settings.SwapButtons(firstButton,SelectedButton);
                firstButton=Btn.None;
                shownLayout=Ctx.Foot;
            }
        }

        void RestoreButtons()
        {
            firstButton=Btn.None;
            game.Settings.ResetButtons();
            shownLayout=Ctx.Foot;
        }

        void ButtonRow(int index,Rect r,bool restore)
        {
            if(index==row && foot<0) { Fill(r.x,r.y,r.width,r.height,chosenRow); Fill(r.x,r.y+6,3,r.height-12,amber); }
            if(restore)
            {
                Plain(12,r.y,"Restore on-foot buttons",15,water,330,TextAnchor.MiddleLeft);
                if(GUI.Button(r,GUIContent.none,GUIStyle.none)) RestoreButtons();
                return;
            }
            bool picking=firstButton==Btn.None;
            string label=picking?"Swap buttons on foot":$"Swap  {Hands.Sign(firstButton)}  with";
            Plain(12,r.y,label,16,frost,238,TextAnchor.MiddleLeft);
            Line(12,r.y+25,picking?"Choose two buttons in turn.":"Choose the same button to cancel.",muted,238);
            float x=252;
            if(Chevron(new Rect(x,r.y+10,26,28),-1)) StepButton(-1);
            if(Chevron(new Rect(r.xMax-38,r.y+10,26,28),1)) StepButton(1);
            var box=new Rect(x+26,r.y+6,r.xMax-x-64,36);
            string action=Does(Ctx.Foot,SelectedButton);
            Plain(box.x,box.y+3,$"{Hands.Sign(SelectedButton)}  {action}",action.Length>33?12:14,water,box.width,TextAnchor.MiddleCenter);
            if(GUI.Button(box,GUIContent.none,GUIStyle.none)) PickButton();
        }

        const float LayoutHeight=440;

        void StepLayout(int way)
        {
            int now=System.Array.FindIndex(Layouts,l=>l.on==shownLayout);
            shownLayout=Layouts[(now+way+Layouts.Length)%Layouts.Length].on;
        }

        // Which situation the picture below shows. It starts with the one the player is in.
        void LayoutRow(int index,Rect r)
        {
            if(shownLayout==Ctx.None) shownLayout=game.Seat switch
            {
                Expedition.Station.Helm=>Ctx.Flight, Expedition.Station.Riding=>Ctx.Trike,
                _=>game.Walk?.Floating==true?Ctx.Space:game.Pack.Function switch { Inventory.Tool.Builder=>Ctx.Build, Inventory.Tool.Mover=>Ctx.Earth, _=>Ctx.Foot }
            };
            if(index==row && foot<0) { Fill(r.x,r.y,r.width,r.height,chosenRow); Fill(r.x,r.y+8,3,r.height-16,amber); }
            Text(12,r.y,"What the buttons do",16,frost,330);
            Line(12,r.y+25,"They change with what you are doing.",muted,330);
            var box=new Rect(r.xMax-ControlWidth-12,r.y+2,ControlWidth,24);
            if(Chevron(new Rect(box.x,box.y,26,box.height),-1)) StepLayout(-1);
            if(Chevron(new Rect(box.xMax-26,box.y,26,box.height),1)) StepLayout(1);
            Plain(box.x+26,box.y-1,System.Array.Find(Layouts,l=>l.on==shownLayout).name,15,water,box.width-52,TextAnchor.MiddleCenter);
        }

        void PadPage(float top)
        {
            Picture(new Rect((RowsWidth-218)/2,top+8,218,118));
            for(int side=0;side<2;side++)
            {
                var hand=side==0?LeftHand:RightHand;
                float x=12+290*side,y=top+142;
                foreach(var b in hand)
                {
                    string does=Does(shownLayout,b);
                    face.fontSize=15;
                    var tint=does.Length>0?water:line;
                    float wide=PadSigns.Draw(b,game.Hands.Sony,x,y+13,14,tint,face);
                    if(does.Length>0) Text(x+Mathf.Max(38,wide+7),y-1,does,does.Length>33?12:14,frost,282-Mathf.Max(38,wide+7));
                    y+=28;
                }
            }
            face.fontSize=14;
            Text(12,top+400,Hands.Sign(Btn.Down)+"  opens a list with everything else. Where it says hold, keep the button down until its bar is full.",13,muted,RowsWidth-20);
        }

        // A plain outline with the signs where the fingers find them.
        void Picture(Rect r)
        {
            if(!body) body=MakeBody();
            var saved=GUI.color;
            GUI.color=CabinLight.Rain;
            GUI.DrawTexture(r,body);
            GUI.color=saved;
            foreach(var (b,x,y) in Places)
            {
                float size=b is Btn.LS or Btn.RS?17:b is Btn.Options or Btn.Create or Btn.Touch?7:10;
                bool used=Does(shownLayout,b).Length>0;
                float wide=PadSigns.Width(b,game.Hands.Sony,size);
                PadSigns.Draw(b,game.Hands.Sony,r.center.x+x*r.width-wide/2,r.y+r.height*.56f+y*r.width,size,used?water:muted,face);
            }
        }

        static Texture2D MakeBody()
        {
            const int w=512,h=277;
            var pixels=new Color32[w*h];
            static float Round(Vector2 p,Vector2 half,float radius)
            {
                var d=new Vector2(Mathf.Abs(p.x),Mathf.Abs(p.y))-half+Vector2.one*radius;
                return Vector2.Max(d,Vector2.zero).magnitude+Mathf.Min(0,Mathf.Max(d.x,d.y))-radius;
            }
            static float Blend(float a,float b,float k)
            {
                float t=Mathf.Clamp01(.5f+.5f*(b-a)/k);
                return Mathf.Lerp(b,a,t)-k*t*(1-t);
            }
            for(int i=0;i<pixels.Length;i++)
            {
                var p=new Vector2((i%w+.5f)/w-.5f,(i/w+.5f)/w-.5f*h/w);
                p.x=Mathf.Abs(p.x);
                float middle=Round(p-new Vector2(0,.035f),new Vector2(.40f,.15f),.12f);
                var grip=p-new Vector2(.385f,-.07f);
                grip=new Vector2(grip.x*.96f+grip.y*.27f,-grip.x*.27f+grip.y*.96f);
                float all=Blend(middle,Round(grip,new Vector2(.072f,.165f),.07f),.07f);
                float edge=Mathf.Abs(all+.006f)-.0035f;
                float ink=Mathf.Clamp01(.5f-edge*w), fill=Mathf.Clamp01(.5f-all*w)*.16f;
                pixels[i]=new Color(1,1,1,Mathf.Max(ink,fill));
            }
            var texture=new Texture2D(w,h,TextureFormat.RGBA32,true) { name="Controller outline", filterMode=FilterMode.Trilinear, wrapMode=TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return texture;
        }

        Ctx greeted;
        readonly System.Collections.Generic.HashSet<Ctx> greetings=new();

        string Greeting(Ctx on) => on switch
        {
            Ctx.Foot=>$"{Hands.Sign(game.Settings.Physical(on,Btn.Square))}  Use        {Hands.Sign(game.Settings.Physical(on,Btn.Up))}  Inventory        {Hands.Sign(Btn.Touch)}  Map        {Hands.Sign(Btn.Down)}  More",
            Ctx.Flight=>$"{Hands.Sign(Btn.R2)}  Up        {Hands.Sign(Btn.L2)}  Down        {Hands.Sign(Btn.Square)}  Screens        {Hands.Sign(Btn.Down)}  More        Hold {Hands.Sign(Btn.Triangle)}  Leave",
            Ctx.Aim or Ctx.Dash=>$"{Hands.Sign(Btn.RS)}  Point        {Hands.Sign(Btn.Cross)}  Press        {Hands.Sign(Btn.Circle)}  Back",
            Ctx.Trike=>$"{Hands.Sign(Btn.R2)}  Go        {Hands.Sign(Btn.L2)}  Back up        {Hands.Sign(Btn.Circle)}  Brake        {Hands.Sign(Btn.Triangle)}  Get off        {Hands.Sign(Btn.Down)}  More",
            // The line's own hints say how to get home and how to brake.
            Ctx.Space=>$"{Hands.Sign(Btn.R2)}  Hold on        {Hands.Sign(Btn.Cross)}  Up        {Hands.Sign(Btn.Square)}  Down        {Hands.Sign(Btn.L1)} {Hands.Sign(Btn.R1)}  Roll        {Hands.Sign(Btn.Down)}  More",
            _=>null
        };

        void DrawPad(float w,float h)
        {
            var pad=game.Hands;
            if(!pad.OnPad)
            {
                if(pad.Unplugged) Strip("The controller is gone. Switch it on or use the keyboard.",72,w);
                greeted=Ctx.None;
                return;
            }
            if(pad.Context!=greeted)
            {
                greeted=pad.Context;
                var context=greeted;
                if(!greetings.Contains(context) && Greeting(context) is string help)
                    game.Suggest(help,()=>pad.OnPad && pad.Context==context,()=>greetings.Add(context));
            }
            var lines=pad.Lines;
            if(pad.Line>=0)
            {
                float x=31,y=Mathf.Round((h-lines.Count*27-66)*.5f);
                Fill(x,y,300,lines.Count*27+66,panel);
                Fill(x,y,300,2,water);
                Text(x+16,y+4,"More",16,frost,150);
                for(int i=0;i<lines.Count;i++)
                {
                    bool on=i==pad.Line;
                    if(on) Fill(x,y+34+27*i,300,27,CabinLight.Focus);
                    if(on) Fill(x,y+34+27*i,3,27,amber);
                    string label=Hands.Rows[lines[i]].Label;
                    if(Hands.Rows[lines[i]].Act is Act.LimitUp or Act.LimitDown) label+="     "+game.LimitText;
                    Text(x+16,y+33+27*i,label,15,on?amber:frost,276);
                }
                Text(x+16,y+36+27*lines.Count,$"{Hands.Sign(Btn.Cross)}  Choose        {Hands.Sign(Btn.Circle)}  Close",13,muted,276);
            }
            else if(game.damage.Surveying && pad.Staying) Strip($"{Hands.Sign(Btn.Circle)}   Close the scan",h-57,w);
            if(pad.Charging<0) return;
            var row=Hands.Rows[pad.Charging];
            string held=$"{Hands.Sign(game.Settings.Physical(pad.Context,row.Btn))}   {row.Label}";
            Strip(held,h*.5f+48,w);
            Fill(w*.5f-70,h*.5f+87,140,4,line);
            Fill(w*.5f-70,h*.5f+87,140*pad.Charge,4,amber);
        }
    }
}
