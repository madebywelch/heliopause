using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The chat on screen: a quiet feed at the lower left, and the panel that
    // Enter opens in its place. Off while there is nothing to show, so it costs
    // nothing in a silent flight.
    [DisallowMultipleComponent]
    public sealed class ChatPanel : MonoBehaviour
    {
        // Units of the interface: one is min(width/1280, height/800) pixels.
        const float Left=31, FeedWidth=340, Width=560, Pad=14, Top=150, Inner=Width-2*Pad, FeedInner=FeedWidth-2*Pad+6;
        const float Foot=26, Head=60, Row=18, LineLife=8, LetterLife=.05f, LongestLife=20, Fade=1.5f;
        const int FeedLines=4, FeedRows=3, FieldRows=4, Newest=200, SmallLines=16;
        const string Field="Chat";
        static readonly Color Frost=CabinLight.Porcelain, Muted=CabinLight.Rain, Rule=CabinLight.Rule, Dim=CabinLight.Raised,
            Amber=CabinLight.Cabin, Selected=CabinLight.Selected, Panel=CabinLight.Overlay, Deep=CabinLight.Alpha(CabinLight.Recess,.93f);
        // Nearby, Ship, Party, Global. Amber stays for warnings.
        static readonly Color[] Tints={ new(.95f,.90f,.74f),new(.38f,.82f,.42f),new(.46f,.86f,.88f),new(.68f,.64f,.97f) };
        static readonly List<ChatLine> Nothing=new();
        // Outlives the scene. A lost connection loads the title again, and the
        // text somebody was writing must not go with it.
        static readonly ChatComposer composer=new();
        internal ChatComposer Composer => composer;

        Expedition game;
        ChatSettings settings;
        GUIStyle face,field;
        CrewChat chat;
        readonly List<(string name,double metres,string where)> names=new();
        readonly List<ChatLine> shown=new();
        bool only,people,recent,opened;
        float scroll,below;
        int seen,closedAt=-2,composedAt=-2,counted=-1,listeners;
        float whoUntil;
        string who="";

        internal bool Open => composer.Open;
        List<ChatLine> Lines => chat?.Lines ?? Nothing;
        ChatSettings Settings => chat?.Settings ?? (settings??=ChatSettings.Read(game.Crew.Shelf));

        void Awake()
        {
            game=GetComponent<Expedition>();
            composer.Close();
            Array.Clear(composer.Unread,0,composer.Unread.Length);
            useGUILayout=false;
            enabled=false;
        }

        void OnDestroy() => Hands.Compose(null);

        // Once a frame before the ship reads the keyboard. True if the keys
        // belong to the text, also in the frame after the one that closed it.
        internal bool Tick(Hands keys)
        {
            chat=game.Crew?.Get<CrewChat>();
            bool room=!game.AtTitle && !game.Paused && !game.Lost && !game.Boarding && game.Crew?.MenuOpen==false &&
                !game.Naming && !game.Map.Open && !game.Pack.Open && !game.weather.DebugPanel.Open && !game.damage.Surveying;
            if(Open && !room) Close();
            if(!Open && room && keys?.Down(Act.Chat)==true && Time.frameCount>closedAt+1) Show(opened?composer.Channel:Settings.Last);
            else if(Open && keys?.OnPad==true)
            {
                // A controller has no letters, but it can send and leave.
                if(keys.Down(Act.Menu)) Close();
                else if(keys.Down(Act.Enter)) Send(false);
            }
            if(Open && keys?.Held(Act.Chat)!=true) composer.Armed=true;
            // Its clock runs only while it can be seen, so nothing passes by
            // behind a menu.
            bool feed=false;
            if(room)
            {
                var lines=Lines;
                for(int i=lines.Count-1,n=0;i>=0;i--)
                {
                    if(!InFeed(lines[i])) continue;
                    // A line that newer ones pushed out does not come back.
                    if(++n>FeedLines) { lines[i].Shown=float.MaxValue; continue; }
                    lines[i].Shown+=Time.unscaledDeltaTime;
                    feed=true;
                }
            }
            if(enabled!=(Open || feed)) enabled=Open || feed;
            return Open || Time.frameCount<=closedAt+1;
        }

        static float Life(ChatLine line) => Mathf.Min(LongestLife,LineLife+LetterLife*line.Text.Length);
        static bool InFeed(ChatLine line) => line.Shown<Life(line)+Fade;

        internal void Show(int channel)
        {
            bool opening=!Open;
            composer.Begin(channel);
            whoUntil=0;
            if(!opening) return;
            opened=true;
            only=people=recent=false;
            scroll=0;
            Hands.Compose(Compose);
            // The same as taking both hands off the controls.
            game.CrewPointer(true);
        }

        void Close()
        {
            composer.Close();
            closedAt=Time.frameCount;
            Hands.Compose(null);
            if(Settings.Last!=composer.Channel)
            {
                Settings.Last=composer.Channel;
                Settings.Save(game.Crew.Shelf);
            }
            game.CrewPointer(false);
        }

        // The Enter that finishes a Chinese or Japanese word belongs to the input
        // method, and it can arrive just after the word is done.
        void Compose(bool composing)
        {
            composer.Composing=composing;
            composedAt=Time.frameCount;
        }

        void Fill(float x,float y,float w,float h,Color c)
        {
            GUI.color=c;
            GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
            GUI.color=Color.white;
        }

        readonly GUIContent content=new();
        float Tall(string s,int size,float w)
        {
            face.fontSize=size;
            content.text=s;
            return face.CalcHeight(content,w);
        }
        float Wide(string s,int size)
        {
            face.fontSize=size;
            content.text=s;
            return face.CalcSize(content).x;
        }
        void Text(float x,float y,float w,string s,int size,Color c,TextAnchor at=TextAnchor.UpperLeft,float h=0)
        {
            if(Event.current.type!=EventType.Repaint) return;
            face.fontSize=size;
            face.alignment=at;
            face.normal.textColor=c;
            content.text=s;
            GUI.Label(new Rect(x,y,w,h>0?h:face.CalcHeight(content,w)),content,face);
        }

        bool Over(Rect r) => r.Contains(Event.current.mousePosition);
        bool Click(Rect r)
        {
            var e=Event.current;
            if(e.type!=EventType.MouseDown || e.button!=0 || !r.Contains(e.mousePosition)) return false;
            e.Use();
            return true;
        }

        // A word to click. Returns its width in x.
        bool Word(ref float x,float y,string label,bool on,Color tint)
        {
            float w=Wide(label,14);
            var r=new Rect(x-4,y-3,w+8,24);
            bool hover=Over(r);
            Text(x,y,w+4,label,14,on || hover?Frost:Muted);
            if(on || hover) Fill(x,y+19,w,on?2:1,on?tint:Muted);
            x+=w+20;
            return Click(r);
        }

        void OnGUI()
        {
            if(Snapshots.HidingText) return;
            if(KeyMap.ScreenEvent(Event.current)) { Event.current.Use(); return; }
            if(game.Reading || game.QuestsOpen) return;
            var e=Event.current;
            if(e.type is EventType.Used or EventType.Layout || !Open && e.type!=EventType.Repaint) return;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            if(!(scale>0)) return;
            face??=new GUIStyle(GUI.skin.label) { wordWrap=true,richText=false,padding=new RectOffset(),margin=new RectOffset() };
            GUI.depth=-4;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            float h=Screen.height/scale;
            bool helm=game.Seat==Expedition.Station.Helm && !game.Exterior;
            // Above the oxygen display on foot, above the screens at the helm.
            float bottom=helm?h*.58f:h-132;
            if(Open) Whole(bottom,helm);
            else Feed(bottom);
        }

        static Color Dimmed(Color c,float a) => new(c.r,c.g,c.b,c.a*a);

        // Name, channel and place over the words. Lines of one person in a row
        // share the heading.
        static bool Joined(ChatLine a,ChatLine b) => a!=null && a.Channel>=0 && a.Channel==b.Channel && a.Speaker==b.Speaker && a.Name==b.Name && a.Where==b.Where;

        float Entry(float x,float y,float w,ChatLine line,string text,float height,bool head,float alpha,bool time)
        {
            if(line.Channel<0)
            {
                Text(x+11,y+3,w-(time?66:11),text,14,Dimmed(Muted,alpha));
                if(time) Text(x+w-50,y+4,50,line.Clock,13,Dimmed(Muted,alpha),TextAnchor.UpperRight);
                return height+7;
            }
            var tint=Dimmed(Tints[line.Channel],alpha*line.Bright);
            var quiet=Dimmed(Muted,alpha*line.Bright);
            float at=y+1;
            if(head)
            {
                at=y+4;
                Text(x+11,at,220,line.Name,14,tint);
                float n=x+11+Wide(line.Name,14)+12;
                Text(n,at+1,90,ChatText.Names[line.Channel],13,tint);
                n+=Wide(ChatText.Names[line.Channel],13)+12;
                string where=line.Waiting?"sending":line.Unheard?"nobody heard this":line.Where;
                if(where.Length!=0) Text(n,at+1,170,where,13,quiet);
                if(time) Text(x+w-50,at+1,50,line.Clock,13,quiet,TextAnchor.UpperRight);
                at+=Row;
            }
            Text(x+11,at,w-11,text,15,line.Waiting || line.Unheard?quiet:Dimmed(Frost,alpha*line.Bright));
            Fill(x,head?y+6:y,3,at-y+height-(head?6:0),tint);
            return at-y+height+2;
        }

        static float Tall(ChatLine line,float height,bool head) => line.Channel<0?height+7:height+(head?4+Row:1)+2;

        // Three rows at most. The whole line stands in the full view.
        void Measure(ChatLine line)
        {
            if(line.FeedHeight>0) return;
            int size=line.Channel<0?14:15;
            float limit=Tall("A\nA\nA",size,FeedInner-11)+1;
            string text=line.Text;
            if(Tall(text,size,FeedInner-11)>limit)
            {
                int low=0,high=text.Length;
                while(high-low>1)
                {
                    int middle=(low+high)/2;
                    if(Tall(text.Substring(0,middle)+"…",size,FeedInner-11)<=limit) low=middle; else high=middle;
                }
                if(low>0 && char.IsHighSurrogate(text[low-1])) low--;
                text=text.Substring(0,low).TrimEnd()+"…";
            }
            line.Short=text;
            line.FeedHeight=Tall(text,size,FeedInner-11);
        }

        void Feed(float bottom)
        {
            var lines=Lines;
            float x=Left+Pad-3,y=bottom;
            for(int i=lines.Count-1,n=0;i>=0 && n<FeedLines;i--)
            {
                var line=lines[i];
                if(!InFeed(line)) continue;
                n++;
                Measure(line);
                ChatLine above=null;
                for(int k=i-1;n<FeedLines && k>=0 && above==null;k--) if(InFeed(lines[k])) above=lines[k];
                bool head=!Joined(above,line);
                float tall=Tall(line,line.FeedHeight,head);
                // The one above it would not fit, so this one is the topmost.
                if(!head && y-tall-Tall(above,above.FeedHeight>0?above.FeedHeight:3*Row,true)<Top) { head=true; tall=Tall(line,line.FeedHeight,true); n=FeedLines; }
                // On a whole pixel, or the plates leave gaps between them.
                float under=y;
                y=Mathf.Floor((y-tall)*GUI.matrix.m00)/GUI.matrix.m00;
                if(y<Top) return;
                float alpha=Mathf.Clamp01((Life(line)+Fade-line.Shown)/Fade);
                Fill(Left,y,FeedWidth,under-y,Dimmed(Panel,alpha));
                Entry(x,y,FeedInner,line,line.Short,line.FeedHeight,head,alpha,false);
            }
        }

        bool Shows(ChatLine line) => (!only || line.Channel==composer.Channel) && (!recent || (DateTime.Now-line.At).TotalMinutes<10);

        // Who will hear it, in words. People walk, so count again twice a second.
        void Count()
        {
            if(counted==composer.Aim && Time.unscaledTime<whoUntil) return;
            counted=composer.Aim;
            whoUntil=Time.unscaledTime+.5f;
            listeners=chat?.Listeners(counted,names) ?? 0;
            who=chat==null ? "Nobody else is here. You are flying alone." :
                chat.Hidden(counted) ? $"You have hidden {ChatText.Names[counted]} and do not read it." :
                counted==ChatText.Global && !chat.GlobalOn ? "The host has switched Global off." :
                listeners==0 ? counted switch
                {
                    ChatText.Nearby => "Nobody within 100 m. Nearby is suit radio, it also works in a vacuum.",
                    ChatText.Ship => "Nobody else is on this ship.",
                    ChatText.Party => game.Crew.Me.Leader!=game.Crew.Me.Peer?"Nobody else in your party reads this.":
                        game.Hands.OnPad?"No party. Close chat, then choose Crew in More to invite someone.":
                        $"No party. Press Esc, then {KeyMap.Now(KeyMap.Place.Everywhere,"F2")} for Crew and choose Invite.",
                    _ => "Nobody else is in this session."
                } : Described();
        }

        string Described()
        {
            string some=listeners==1?"1 person":listeners+" people";
            string line=ChatText.Names[counted]+", "+some+counted switch
            {
                ChatText.Nearby => " within 100 m.",
                ChatText.Ship => $" on {game.Crew.Pilot(game.Crew.Me.Aboard)?.Hull.Name}.",
                ChatText.Party => ", any distance.",
                _ => " in this session."
            };
            if(counted==ChatText.Nearby) names.Sort((a,b)=>a.metres.CompareTo(b.metres));
            // As many names as one row holds, and how many are left out.
            for(int i=0;i<names.Count;i++)
            {
                string next=line+(i==0?"   ":",  ")+names[i].name+(names[i].where.Length!=0?" "+names[i].where:"");
                int more=names.Count-i-1;
                if(Wide(more>0?next+$"  and {more} more":next,14)>Inner-(composer.Text.Length>=Newest?74:0)) return i==0?line:line+$"  and {more+1} more";
                line=next;
            }
            return line;
        }

        void Whole(float bottom,bool helm)
        {
            var e=Event.current;
            Count();
            if(e.type==EventType.KeyDown && Keys(e)) { e.Use(); return; }
            if(field==null)
            {
                field=new GUIStyle(GUIStyle.none) { fontSize=16,wordWrap=true,richText=false,clipping=TextClipping.Clip };
                field.normal.textColor=field.focused.textColor=field.hover.textColor=field.active.textColor=Frost;
            }
            bool full=composer.Shown==ChatComposer.View.Full;
            int channel=composer.Channel;
            var tint=Tints[composer.Aim];
            float inside=Inner-26;
            content.text=composer.Text.Length==0?" ":composer.Text;
            float box=Mathf.Min(field.CalcHeight(content,inside),FieldRows*field.lineHeight+1)+18;
            float input=bottom-Foot-box, words=input-27, tabs=words-36;
            // The oxygen display stands above the helm screens while it is shown.
            bool air=game.OnSuit || game.RefillingSuit || game.CabinOxygen<85;
            float top=full?(helm && !air?60:Top):Mathf.Max(Top,tabs-(helm?150:190));
            Fill(Left,top,Width,bottom-top,Deep);
            Fill(Left,top,Width,2,Rule);
            Fill(Left,top,96,2,tint);
            float from=top+8;
            if(full) { Header(from,channel); from+=Head-6; }
            var list=new Rect(Left,from,Width,tabs-6-from);
            if(people) Closed(list);
            else History(list);
            Tabs(tabs);
            string call=channel==ChatText.Nearby && listeners>0 && chat?.Hidden(channel)==false &&
                composer.Text.Length==0 && !composer.Composing ? CrewHelp.Call(game.Pack.Function) : null;
            if(call!=null)
            {
                float x=Left+Width-Pad-Wide(call,14)-4;
                Text(Left+Pad,words+4,x-Left-Pad-12,$"Nearby, {listeners} within 100 m.",14,tint,TextAnchor.UpperLeft,20);
                if(Word(ref x,words+4,call,true,Amber))
                {
                    composer.Typed(call,call.Length);
                    Send(false);
                    return;
                }
            }
            else Text(Left+Pad,words+4,Inner,who,14,listeners==0?Muted:tint,TextAnchor.UpperLeft,20);
            Fill(Left+Pad,input,Inner,box,Dim);
            Fill(Left+Pad,input,3,box,tint);
            Fill(Left+Pad,input+box-1,Inner,1,Rule);
            Write(new Rect(Left+Pad+13,input+9,inside,box-18));
            string Button(Btn button) => Hands.Word(game.Settings.Physical(Ctx.Typing,button),game.Hands.Sony);
            string note=composer.Note.Length!=0?composer.Note:
                game.Hands.OnPad?$"{Button(Btn.Cross)}  send      {Button(Btn.Circle)}  close, text stays":
                "Tab  channel      Enter  send      "+(full?"Page Up Down  scroll":"Page Up  history")+"      Esc  close, text stays";
            Text(Left+Pad,bottom-20,Inner,note,13,composer.Note.Length!=0?Frost:Muted,TextAnchor.UpperLeft,18);
            int left=ChatText.Letters-composer.Text.Length;
            if(composer.Text.Length>=Newest) Text(Left+Width-Pad-70,words+5,70,left+" left",13,Frost,TextAnchor.UpperRight);
            // Nothing behind the panel may take a click meant for it.
            if(e.isMouse && e.type!=EventType.Used && Over(new Rect(Left,top,Width,bottom-top)) && !Over(new Rect(Left+Pad,input,Inner,box))) e.Use();
        }

        void Header(float y,int channel)
        {
            float x=Left+Pad;
            Text(x,y+1,50,"Show",13,Muted);
            x+=44;
            if(Word(ref x,y,"All channels",!only,Tints[channel])) { only=false; scroll=0; }
            if(Word(ref x,y,"Only "+ChatText.Names[channel],only,Tints[channel])) { only=true; scroll=0; }
            x+=16;
            if(Word(ref x,y,"Any time",!recent,Tints[channel])) { recent=false; scroll=0; }
            if(Word(ref x,y,"Last 10 min",recent,Tints[channel])) { recent=true; scroll=0; }
            x=Left+Pad;
            y+=26;
            if(chat!=null)
            {
                if(Word(ref x,y,(chat.Hidden(channel)?"Show ":"Hide ")+ChatText.Names[channel],false,Tints[channel])) { chat.Hide(channel); whoUntil=0; }
                if(channel==ChatText.Global && game.Crew.IsHost &&
                    Word(ref x,y,chat.GlobalOn?"Switch Global off for everyone":"Switch Global on",false,Tints[channel])) { chat.SwitchGlobal(); whoUntil=0; }
                int closed=Settings.Muted.Count+Settings.Blocked.Count;
                if((closed>0 || people) && Word(ref x,y,people?"Back to the lines":"Muted people  "+closed,people,Tints[channel])) people=!people;
            }
            Fill(Left,y+25,Width,1,Rule);
        }

        // Muted and blocked people, to let them speak again.
        void Closed(Rect area)
        {
            float y=area.y+6;
            Text(Left+Pad,y,Inner,"Kept by name. Someone else can use the same name.",13,Muted);
            y+=24;
            if(chat==null) return;
            for(int i=0;i<Settings.Blocked.Count+Settings.Muted.Count && y+26<area.yMax;i++,y+=26)
            {
                bool block=i<Settings.Blocked.Count;
                string name=block?Settings.Blocked[i]:Settings.Muted[i-Settings.Blocked.Count];
                Text(Left+Pad,y+3,220,name,15,Frost);
                Text(Left+Pad+230,y+4,120,block?"Blocked":"Muted",14,Muted);
                float x=Left+Width-Pad-60;
                if(!Word(ref x,y+4,"Allow",false,Frost)) continue;
                chat.Allow(name);
                whoUntil=0;
                return;
            }
        }

        void Tabs(float y)
        {
            float tab=(Inner+4)/ChatText.Channels;
            for(int i=0;i<ChatText.Channels;i++)
            {
                var r=new Rect(Left+Pad+i*tab,y,tab-4,32);
                bool on=i==composer.Aim,hidden=chat?.Hidden(i)==true;
                Fill(r.x,y,r.width,32,on?CabinLight.Selected:Over(r)?CabinLight.Focus:Dim);
                Fill(r.x,y+30,r.width,2,on?Tints[i]:Rule);
                Text(r.x+10,y+8,14,Numbers[i],13,Muted);
                Text(r.x+26,y+6,80,ChatText.Names[i],15,on?Tints[i]:hidden?Muted:Color.Lerp(Muted,Tints[i],.55f));
                int unread=composer.Unread[i];
                string mark=hidden?"hidden":unread==0?composer.Draft(i).Length!=0 && i!=composer.Channel?"draft":"":unread>99?"99+":unread.ToString();
                if(mark.Length!=0)
                {
                    float w=Wide(mark,13)+12;
                    if(unread>0 && !hidden) Fill(r.xMax-8-w,y+7,w,18,Rule);
                    Text(r.xMax-8-w,y+8,w,mark,13,unread>0 && !hidden?Frost:Muted,TextAnchor.UpperCenter);
                }
                if(Click(r)) { composer.Go(i); whoUntil=0; }
            }
        }
        static readonly string[] Numbers={"1","2","3","4"};

        void History(Rect area)
        {
            var e=Event.current;
            var lines=Lines;
            bool full=composer.Shown==ChatComposer.View.Full;
            const float w=Inner;
            // Heights once per line. The order and the headings change with the filter.
            shown.Clear();
            float total=0;
            // The small view never scrolls, so only the newest need measuring.
            int from=0;
            if(!full)
            {
                from=lines.Count;
                for(int n=0;from>0 && n<SmallLines;) if(Shows(lines[--from])) n++;
            }
            for(int i=from;i<lines.Count;i++)
            {
                var line=lines[i];
                if(!Shows(line)) continue;
                if(line.Height<=0) line.Height=Tall(line.Text,line.Channel<0?14:15,line.Channel<0?w-66:w-11);
                total+=Tall(line,line.Height,!Joined(shown.Count>0?shown[^1]:null,line));
                shown.Add(line);
            }
            // Reading older lines: new ones must not push them away.
            if(scroll>0 && chat!=null && chat.Added!=seen) scroll+=Mathf.Max(0,total-below);
            seen=chat?.Added ?? 0;
            below=total;
            bool inside=Over(area);
            if(e.type==EventType.ScrollWheel && inside)
            {
                if(e.delta.y<0) composer.Expand(true);
                scroll-=e.delta.y*12;
                e.Use();
            }
            scroll=full?Mathf.Clamp(scroll,0,Mathf.Max(0,total-area.height)):0;
            if(shown.Count==0)
            {
                Text(Left+Pad+11,area.yMax-(chat==null?46:26),w-11,chat==null?
                    "Nobody has written anything. Host a session or join one on the title screen, and your crew reads what you write here.":
                    only || recent?"No such lines yet.":"Nobody has written anything yet.",14,Muted);
                return;
            }
            GUI.BeginClip(area);
            float y=area.height+scroll;
            for(int i=shown.Count-1;i>=0 && y>0;i--)
            {
                var line=shown[i];
                var over=i>0?shown[i-1]:null;
                bool head=!Joined(over,line);
                float tall=Tall(line,line.Height,head);
                if(!full)
                {
                    // Whole lines only, and the topmost has its heading.
                    if(!head && y-tall-Tall(over,over.Height,true)<0) { head=true; tall=Tall(line,line.Height,true); i=0; }
                    if(y-tall<0) break;
                }
                y-=tall;
                if(y<area.height && Drawn(line,Pad,y,w,tall,head,full,inside)) break;
            }
            GUI.EndClip();
            if(scroll<=1) return;
            Fill(Left+Width-Pad-158,area.yMax-20,158,20,Rule);
            Text(Left+Width-Pad-158,area.yMax-18,158,"Page Down  newer lines",13,Frost,TextAnchor.UpperCenter);
        }

        // True if a click on it changed something.
        bool Drawn(ChatLine line,float x,float y,float w,float tall,bool head,bool full,bool inside)
        {
            var row=new Rect(x-6,y,w+12,tall);
            bool person=line.Channel>=0 && line.Speaker>=0, hover=person && inside && Over(row);
            if(hover) Fill(row.x,row.y,row.width,row.height,CabinLight.Focus);
            Entry(x,y,w,line,line.Text,line.Height,head,1,!hover || line.Own);
            if(full && !line.Seen && person && Event.current.type==EventType.Repaint)
            {
                line.Seen=true;
                composer.Unread[line.Channel]=Mathf.Max(0,composer.Unread[line.Channel]-1);
            }
            if(!hover) return false;
            if(!line.Own)
            {
                float b=x+w-186;
                for(int i=0;i<3;i++,b+=64)
                {
                    var r=new Rect(b,y+3,58,20);
                    Fill(r.x,r.y,r.width,r.height,Rule);
                    Fill(r.x+1,r.y+1,r.width-2,r.height-2,Over(r)?CabinLight.Selected:Dim);
                    Text(r.x,r.y+2,r.width,Actions[i],13,i==0?Tints[line.Channel]:Frost,TextAnchor.UpperCenter);
                    if(!Click(r)) continue;
                    if(i==0) Reply(line);
                    else chat.Mute(line.Speaker,line.Name,i==2);
                    whoUntil=0;
                    return true;
                }
            }
            if(!Click(row)) return false;
            composer.Go(line.Channel);
            whoUntil=0;
            return true;
        }
        static readonly string[] Actions={"Reply","Mute","Block"};

        // To the channel it came from, with the name if nothing is written yet.
        void Reply(ChatLine line)
        {
            composer.Go(line.Channel);
            if(composer.Text.Length!=0) return;
            composer.Typed(line.Name+", ",0);
            composer.Caret=composer.Text.Length;
        }

        internal bool Keys(Event e)
        {
            if(Time.frameCount<=composedAt+1 && (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter || e.character is '\n' or '\r')) return true;
            // Control and Alt together write letters on many keyboards.
            bool command=e.command || e.control && !e.alt;
            if(command && e.keyCode==KeyCode.R)
            {
                for(int i=Lines.Count-1;i>=0;i--)
                    if(Lines[i].Channel>=0 && !Lines[i].Own) { Reply(Lines[i]); whoUntil=0; break; }
                return true;
            }
            bool first=true,last=true;
            if(e.keyCode is KeyCode.UpArrow or KeyCode.DownArrow && field!=null && Editor() is TextEditor editor)
            {
                // Inside longer text the arrows move the caret.
                content.text=composer.Text;
                var r=new Rect(0,0,Inner-26,400);
                float here=field.GetCursorPixelPosition(r,content,Mathf.Clamp(editor.cursorIndex,0,composer.Text.Length)).y;
                first=here-field.GetCursorPixelPosition(r,content,0).y<1;
                last=field.GetCursorPixelPosition(r,content,composer.Text.Length).y-here<1;
            }
            int from=composer.Aim;
            var press=composer.Key(e.keyCode,e.character,e.shift,command,first,last);
            if(from!=composer.Aim) whoUntil=0;
            switch(press)
            {
                case ChatComposer.Press.Text: return false;
                case ChatComposer.Press.Send or ChatComposer.Press.SendAndStay: Send(press==ChatComposer.Press.SendAndStay); break;
                case ChatComposer.Press.Close: Close(); break;
                case ChatComposer.Press.Older or ChatComposer.Press.Newer:
                    bool older=press==ChatComposer.Press.Older;
                    people=false;
                    // The first page only opens the full view. Paging down past
                    // the newest line goes back to the small one.
                    if(older?composer.Shown!=ChatComposer.View.Full:scroll<=0) { composer.Expand(older); break; }
                    scroll=Mathf.Max(0,scroll+(older?1:-1)*300);
                    break;
            }
            return true;
        }

        internal void Send(bool stay)
        {
            whoUntil=0;
            if(composer.Wave(game))
            {
                if(!stay && composer.Text.Length==0 && composer.Shown==ChatComposer.View.Typing) Close();
                return;
            }
            // The word at the front decides who hears it, so count for that one.
            int channel=composer.Aim;
            listeners=chat?.Listeners(channel) ?? 0;
            string text=composer.Send(listeners,chat?.Hidden(channel)==true,chat?.GlobalOn==false,chat?.Every??ChatPace.WideEvery,Time.unscaledTimeAsDouble,out bool empty);
            if(text!=null) { chat.Say(channel,text); scroll=0; }
            if(empty && !stay || text!=null && !stay && composer.Shown==ChatComposer.View.Typing) Close();
        }

        static TextEditor Editor() => GUIUtility.keyboardControl==0?null:GUIUtility.GetStateObject(typeof(TextEditor),GUIUtility.keyboardControl) as TextEditor;

        // Unity's own field brings selection, the clipboard, word jumps and the
        // input methods of the system. It also selects everything whenever it
        // gets the focus back, and the next letter would replace the draft. So
        // only keys and the mouse may move the caret.
        void Write(Rect r)
        {
            var e=Event.current;
            // No control has an identity in an event that was used.
            if(e.type==EventType.Used) return;
            bool input=e.type is EventType.KeyDown or EventType.MouseDown or EventType.MouseDrag or EventType.MouseUp or EventType.ExecuteCommand;
            var skin=GUI.skin.settings;
            var (caret,selection)=(skin.cursorColor,skin.selectionColor);
            skin.cursorColor=Frost;
            skin.selectionColor=Selected;
            GUI.SetNextControlName(Field);
            string text=GUI.TextArea(r,composer.Text,field);
            skin.cursorColor=caret;
            skin.selectionColor=selection;
            bool focused=GUI.GetNameOfFocusedControl()==Field;
            if(!focused) GUI.FocusControl(Field);
            if(composer.Text.Length==0 && !composer.Composing) Text(r.x+4,r.y,r.width,"Write to "+ChatText.Names[composer.Aim],16,Muted);
            var editor=focused?Editor():null;
            if(text!=composer.Text) composer.Typed(text,editor?.cursorIndex ?? text.Length);
            if(editor==null) return;
            if(composer.Caret>=0) cursor=anchor=composer.Caret;
            else if(input) (cursor,anchor)=(editor.cursorIndex,editor.selectIndex);
            composer.Caret=-1;
            if(editor.text!=composer.Text) editor.text=composer.Text;
            cursor=Mathf.Clamp(cursor,0,composer.Text.Length);
            anchor=Mathf.Clamp(anchor,0,composer.Text.Length);
            if(editor.cursorIndex!=cursor) editor.cursorIndex=cursor;
            if(editor.selectIndex!=anchor) editor.selectIndex=anchor;
        }
        int cursor,anchor;
    }

    public sealed partial class Expedition
    {
        ChatPanel chatPanel;
        internal ChatPanel Chat => chatPanel?chatPanel:chatPanel=GetComponent<ChatPanel>();
        // Something gets a name, and Enter saves it.
        internal bool Naming => Board?.Typing==true || Map.Naming;
        // Somebody writes a name or a message. No letter is a command now.
        internal bool Writing => weather.DebugPanel.Open || Reading || Naming || Crew?.MenuOpen==true || Chat && Chat.Open;
    }
}
