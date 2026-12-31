using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The settings, on the left, with the live picture beside them so that
    // every change is seen at once. Mouse, keyboard and controller reach all of it
    // through the same few steps.
    public sealed partial class Instruments
    {
        const float SettingsWidth=844, RowsLeft=212, RowsWidth=592, RowsTop=122, RowHeight=52, KeyRow=30, ControlWidth=214;
        const float KeepSeconds=12;
        static readonly Color backdrop=CabinLight.Alpha(CabinLight.Hull,.975f), rail=CabinLight.Rule, chosenRow=CabinLight.Focus;

        // One line of the page. Keys have a deed, headings only a title.
        struct Row { internal Option option; internal int deed; internal string title, always; internal float height; internal bool layout, swap, restore, follows; internal bool Selectable => option!=null || deed>=0 || layout || swap || restore; }

        readonly List<Row> rows=new();
        string page=SettingsTable.Display, listed;
        int row, dragging=-1, waiting=-1, caughtAt=-1;
        float scroll, rowsBottom;
        bool typingName, confirmReset;
        Vector2 lastMouse;
        string keyNote;
        GUIStyle wrapped;
        // The settings and the window as they were before the picture changed.
        string before;
        Option asked;
        (int w,int h,bool full) window;
        float keepUntil;
        bool choosing;
        int numbersShown=2;

        // A key pressed for the list must not open a map or take a picture.
        internal bool Binding => waiting>=0;
        internal bool Capturing => waiting>=0 || typingName || caughtAt==Time.frameCount || shots && shots.Reviewing;
        internal bool Pending => before!=null;
        internal string SettingsPage => page;
        internal Option Selected => foot<0 && row>=0 && row<rows.Count ? rows[row].option : null;

        static readonly (string title,string always)[] Fixed={
            ("Settings, and back","Esc"),
            ("Toggle full screen",FlightSettings.Windows?"Alt + Enter":"Ctrl + Cmd + F"),
            ("Back to a window","Shift + Esc"),
            ("Chat","Enter"),
            ("Use a hotbar item or put it away","1 to 8"),
            ("Cycle tools on foot","Mouse wheel"),
            ("Cycle while building or digging","Shift + wheel"),
            ("Use what you look at","Left click"),
            ("Closer look, look around at the helm","Right button"),
            ("Speed limit at the helm","Mouse wheel"),
            ("Steer at the helm","Mouse or arrows"),
            ("Fill the view with Navigation","Pointer, double click")
        };

        void List()
        {
            if(listed==page) return;
            listed=page;
            rows.Clear();
            foreach(var option in SettingsTable.All)
                if(option.Page==page) rows.Add(new Row{option=option,deed=-1,height=RowHeight});
            if(page==SettingsTable.Keys)
                for(int i=0;i<KeyMap.Deeds.Length;i++)
                {
                    var place=KeyMap.Deeds[i].Place;
                    if(i==0 || place!=KeyMap.Deeds[i-1].Place)
                        rows.Add(new Row{deed=-1,height=38,title=place switch
                        {
                            KeyMap.Place.Foot=>"On foot", KeyMap.Place.Helm=>"At the helm", KeyMap.Place.Trike=>"In a vehicle", _=>"Everywhere"
                        }});
                    rows.Add(new Row{deed=i,height=KeyRow});
                }
            // What stays as it is belongs here too, or nobody finds it.
            if(page==SettingsTable.Keys)
            {
                rows.Add(new Row{deed=-1,height=38,title="Always the same"});
                foreach(var (title,always) in Fixed) rows.Add(new Row{deed=-1,height=KeyRow,title=title,always=always});
                rows.Add(new Row{deed=-1,height=38,title="Floating in space, with the keys from on foot"});
                foreach(var (keys,action) in LineBindings) rows.Add(new Row{deed=-1,height=KeyRow,title=action,always=keys,follows=true});
            }
            if(page==SettingsTable.Pad)
            {
                rows.Add(new Row{deed=-1,height=RowHeight,swap=true});
                rows.Add(new Row{deed=-1,height=KeyRow,restore=true});
                rows.Add(new Row{deed=-1,height=RowHeight,layout=true});
            }
            firstButton=Btn.None;
            scroll=0;
            // Nothing is chosen yet, so that a stray Enter changes nothing.
            row=foot=-1;
            confirmReset=false;
            keyNote=null;
        }

        internal void OpenPage(string name)
        {
            if(Array.IndexOf(SettingsTable.Pages,name)<0) return;
            page=name;
            waiting=dragging=-1;
            typingName=false;
            List();
        }

        void StepPage(int way)
        {
            int count=SettingsTable.Pages.Length;
            OpenPage(SettingsTable.Pages[(Array.IndexOf(SettingsTable.Pages,page)+way+count)%count]);
        }

        // Below the last line come the buttons at the foot, side by side.
        int foot=-1, feet, footDrawn;
        bool footHit;

        void StepRow(int way)
        {
            if(foot>=0) { if(way<0) { foot=-1; if(row>=0) Reveal(); else StepRow(1); } return; }
            for(int i=row+way;i>=0 && i<rows.Count;i+=way)
                if(rows[i].Selectable) { row=i; Reveal(); return; }
            // The heading above the first key and the lines after the last one
            // come into view as well, and only then the foot.
            if(way>0 && scroll>=farthest-1) foot=0;
            scroll=way<0?0:farthest;
        }

        float farthest;

        void Reveal()
        {
            // The picture of the controller stands below its line.
            if(rows[row].layout) { scroll=farthest; return; }
            float top=0;
            for(int i=0;i<row;i++) top+=rows[i].height;
            float view=rowsBottom-RowsTop;
            if(view<=0) return;
            scroll=Mathf.Clamp(scroll,top+rows[row].height-view,top);
        }

        // Every change goes through here, whoever asks for it.
        internal void Change(Option option,Action<FlightSettings> change)
        {
            var settings=game.Settings;
            if(PictureOptions.Racing || option.Idle?.Invoke(settings)!=null) return;
            // Stepping on through one line is one question, about the picture
            // before the first step. Using anything else means it could be seen.
            bool same=before!=null && option==asked;
            string old=same?before:settings.Write();
            var size=same?window:(Screen.width,Screen.height,Screen.fullScreen);
            before=null;
            bool full=settings.fullscreen;
            change(settings);
            settings.Revision++;
            game.ShowView();
            if(option.Risky && (option.Unsaved || settings.Write()!=old))
            {
                (before,window,asked)=(old,size,option);
                keepUntil=Time.unscaledTime+KeepSeconds;
            }
            if(PictureOptions.Live && settings.fullscreen!=full) PictureOptions.Frame(settings);
        }

        internal void ToggleScreen()
        {
            game.Settings.fullscreen=!game.Settings.fullscreen;
            PictureOptions.Frame(game.Settings);
            Keep();
        }

        void Keep()
        {
            before=null;
            if(!Application.isBatchMode) game.Settings.Save();
        }

        internal void PutBack()
        {
            if(before==null) return;
            bool full=game.Settings.fullscreen;
            bool hud=game.Settings.hud;
            game.Settings=FlightSettings.Parse(before);
            game.Settings.hud=hud;
            before=null;
            if(!PictureOptions.Live) return;
            if(full!=game.Settings.fullscreen || Screen.width!=window.w || Screen.height!=window.h)
            {
                if(window.full || full!=game.Settings.fullscreen && !FlightSettings.TestWindow) PictureOptions.Frame(game.Settings);
                else PictureOptions.Window(new(window.w,window.h));
            }
        }

        bool Choosing => game.AtTitle ? game.TitleSettings && !game.Boarding : game.Paused && !game.Pack.Open && game.Crew?.MenuOpen!=true;

        void SettingsClock()
        {
            if(before!=null && (Time.unscaledTime>=keepUntil || PictureOptions.Racing)) { if(PictureOptions.Racing) before=null; else PutBack(); }
            if(numbersShown!=game.Settings.numbers)
            {
                numbersShown=game.Settings.numbers;
                (ShowFps,Overlay)=(numbersShown>0,false);
            }
            bool was=choosing;
            choosing=Choosing;
            game.Hands.ByLine=choosing;
            if(shots.Reviewing && (!choosing || !shots.SafeReview)) CloseReview();
            if(choosing || !was) return;
            // Whoever leaves the menu has seen the picture.
            before=null;
            if(!Application.isBatchMode) game.Settings.Save();
            firstButton=Btn.None;
            waiting=dragging=foot=-1;
            typingName=confirmReset=confirmQuit=footHit=false;
        }

        // Everything the menu can be asked to do. Keys and buttons
        // ask for the same steps, see Hands.Step.
        internal enum MenuStep { None, Up, Down, Less, More, NextPage, LastPage, Use, Back }

        // Returns true when the menu has used it, so that Back first leaves
        // what is open and only then the menu.
        internal bool Do(MenuStep step)
        {
            if(!Choosing) return false;
            List();
            if(PictureOptions.Racing) return step!=MenuStep.Back;
            switch(step)
            {
                case MenuStep.Up: StepRow(-1); return true;
                case MenuStep.Down: StepRow(1); return true;
                case MenuStep.Less: Turn(-1); return true;
                case MenuStep.More: Turn(1); return true;
                case MenuStep.NextPage: StepPage(1); return true;
                case MenuStep.LastPage: StepPage(-1); return true;
                case MenuStep.Use:
                    if(before!=null) Keep();
                    else if(foot>=0) footHit=true;
                    else if(row>=0 && rows[row].swap) PickButton();
                    else if(row>=0 && rows[row].restore) RestoreButtons();
                    else if(row>=0 && row<rows.Count && rows[row].deed>=0) Await(rows[row].deed);
                    else Turn(1);
                    return true;
                case MenuStep.Back when firstButton!=Btn.None: firstButton=Btn.None; return true;
                case MenuStep.Back when before!=null: PutBack(); return true;
                case MenuStep.Back when confirmReset || confirmQuit: confirmReset=confirmQuit=false; return true;
                default: return false;
            }
        }

        internal bool MenuInput(Hands hands)
        {
            if(shots.Framing) return true;
            if(shots.Reviewing) return ReviewInput(hands);
            if(hands==null || !Choosing) return false;
            List();
            bool escape=hands.Down(Act.Menu);
            if(waiting>=0)
            {
                if(escape) { waiting=-1; keyNote=null; caughtAt=Time.frameCount; return true; }
                if(Hands.Fresh is var key && key!=default)
                {
                    // A picture still being asked about must not take the key back.
                    before=null;
                    keyNote=KeyMap.Assign(game.Settings,waiting,key,out string swapped) ?? swapped;
                    waiting=-1;
                    caughtAt=Time.frameCount;
                }
                return true;
            }
            if(typingName && !escape) return false;
            return Do(hands.Step());
        }

        void Turn(int way)
        {
            if(foot>=0) foot=Mathf.Clamp(foot+way,0,Mathf.Max(0,feet-1));
            else if(Selected is {} option) Change(option,s=>option.Turn(s,way));
            else if(row>=0 && rows[row].swap) StepButton(way);
            else if(row>=0 && row<rows.Count && rows[row].layout) StepLayout(way);
        }

        void Await(int deed)
        {
            waiting=deed;
            keyNote="Press the new key. Esc leaves it as it is.";
        }

        void SettingsPanel(float w,float h)
        {
            if(shots.Framing) return;
            if(shots.Reviewing) { DrawReview(w,h); return; }
            List();
            var e=Event.current;
            float width=Mathf.Min(SettingsWidth,w);
            Fill(0,0,width,h,backdrop);
            Fill(width-1,0,1,h,rail);
            Fill(0,0,width,2,line);
            Fill(0,0,128,2,water);
            if(!emblem) emblem=Insignia();
            Masthead(new Rect(38,16,40,40),emblem);
            Text(345,29,BuildLabel,15,muted,144);
            string status=game.Route.Active?"In warp":game.InOrbit?game.Path.OrbitSafe?"In orbit":"In space":
                game.Afloat?"Afloat":game.Hovering?"In flight":"Landed";
            bool live=game.Crew?.Active==true;
            Plain(RowsLeft+RowsWidth-300,29,game.AtTitle?"Settings":live?"Flight continues in multiplayer":status+"   /   Paused",15,live?amber:water,300,TextAnchor.MiddleRight);
            wrapped??=new GUIStyle(face){wordWrap=true,alignment=TextAnchor.UpperLeft,fontSize=14,clipping=TextClipping.Clip};
            wrapped.normal.textColor=wrapped.hover.textColor=muted;
            bool gone=game.Hands.Unplugged;
            if(gone || !game.AtTitle)
            {
                var place=new Rect(40,64,RowsLeft+RowsWidth-40,42);
                if(!gone && !Capturing)
                {
                    place.width-=200;
                    var book=new Rect(place.xMax+8,60,192,40);
                    Fill(book.x,book.y,book.width,book.height,game.Hands.On(book)?CabinLight.Focus:dim);
                    Text(book.x,book.y+5,"F1   Almanac",16,water,book.width,true);
                    if(GUI.Button(book,GUIContent.none,GUIStyle.none)) game.OpenBook();
                }
                string say=gone?"The controller is gone. Plug it in or switch it on, then press any button. The keyboard works too.":game.Hands.Say(FlightHint());
                if(gone) wrapped.normal.textColor=wrapped.hover.textColor=amber;
                if(Hands.Signed(say)) PadSigns.Write(place,say,game.Hands.Sony,muted,wrapped);
                else GUI.Label(place,say,wrapped);
            }
            Fill(40,110,RowsLeft+RowsWidth-40,1,rail);

            bool enabled=GUI.enabled;
            GUI.enabled=enabled && !PictureOptions.Racing;
            rowsBottom=h-(before!=null || PictureOptions.Racing?146:94);
            // Large words leave less height. The names move closer together.
            float gap=Mathf.Min(42,(rowsBottom-RowsTop)/SettingsTable.Pages.Length);
            for(int i=0;i<SettingsTable.Pages.Length;i++) PageItem(SettingsTable.Pages[i],RowsTop+i*gap);
            Rows(e);
            GUI.enabled=enabled;
            game.Settings.ApplyVolume();

            Fill(40,h-86,RowsLeft+RowsWidth-40,1,rail);
            if(PictureOptions.Racing) MeasureBar(h-138);
            else if(before!=null) KeepBar(h-138);
            Foot(h-66,width);
        }

        void PageItem(string name,float y)
        {
            var r=new Rect(40,y,148,38);
            bool hover=r.Contains(Event.current.mousePosition), on=name==page;
            if(hover) Fill(r.x,r.y,r.width,r.height,chosenRow);
            if(on || hover) Fill(r.x,r.y+8,3,r.height-16,amber);
            Text(r.x+15,r.y+4,name,17,on?frost:hover?amber:muted,130);
            if(GUI.Button(r,GUIContent.none,GUIStyle.none)) OpenPage(name);
        }

        void Rows(Event e)
        {
            var area=new Rect(RowsLeft,RowsTop,RowsWidth+20,rowsBottom-RowsTop);
            float total=page==SettingsTable.Crew?86:page==SettingsTable.Pad?LayoutHeight:0;
            foreach(var r in rows) total+=r.height;
            farthest=Mathf.Max(0,total-area.height);
            scroll=Mathf.Clamp(scroll,0,farthest);
            if(e.type==EventType.ScrollWheel && area.Contains(e.mousePosition))
            {
                scroll=Mathf.Clamp(scroll+e.delta.y*18,0,Mathf.Max(0,total-area.height));
                e.Use();
            }
            // Only a moving mouse takes the mark away from the keyboard.
            bool moved=e.type==EventType.Repaint && (e.mousePosition-lastMouse).sqrMagnitude>.5f;
            if(e.type==EventType.Repaint) lastMouse=e.mousePosition;
            GUI.BeginGroup(area);
            float y=-scroll;
            for(int i=0;i<rows.Count;i++)
            {
                var item=rows[i];
                if(y+item.height>0 && y<area.height)
                {
                    var r=new Rect(0,y,RowsWidth,item.height-2);
                    bool hover=r.Contains(e.mousePosition) && e.mousePosition.y>=0 && e.mousePosition.y<area.height;
                    if(moved && hover && item.Selectable && dragging<0) { row=i; foot=-1; }
                    if(item.option!=null) OptionRow(item.option,i,r);
                    else if(item.deed>=0) KeyLine(item.deed,i,r);
                    else if(item.layout) LayoutRow(i,r);
                    else if(item.swap || item.restore) ButtonRow(i,r,item.restore);
                    else if(item.always!=null) FixedLine(item,r);
                    else Text(12,y+12,item.title,14,water,300);
                }
                y+=item.height;
            }
            if(page==SettingsTable.Crew) PilotName(y+8);
            if(page==SettingsTable.Pad) PadPage(y+6);
            GUI.EndGroup();
            if(total<=area.height) return;
            float share=area.height/total;
            Fill(area.xMax-7,area.y,2,area.height,line);
            Fill(area.xMax-7,area.y+scroll*share,2,area.height*share,muted);
        }

        void OptionRow(Option option,int index,Rect r)
        {
            var s=game.Settings;
            string idle=option.Idle?.Invoke(s);
            bool on=index==row && foot<0;
            if(on) { Fill(r.x,r.y,r.width,r.height,chosenRow); Fill(r.x,r.y+8,3,r.height-16,amber); }
            float text=RowsWidth-24;
            Text(12,r.y,option.Title,16,idle==null?frost:muted,text-ControlWidth);
            string note=idle ?? option.Note?.Invoke(s);
            if(string.IsNullOrEmpty(note)) note=option.Line;
            Line(12,r.y+25,note,idle!=null?amber:muted,text-104);
            Plain(12+text-100,r.y+25,option.Cost,12,option.Cost.StartsWith("Big")?amber:water,100,TextAnchor.MiddleRight);
            Fill(r.x,r.yMax+1,r.width,1,rail);
            bool enabled=GUI.enabled;
            GUI.enabled=enabled && idle==null;
            var box=new Rect(r.xMax-ControlWidth-12,r.y+2,ControlWidth,24);
            if(option.Levels==null) Bar(option,index,box);
            else Levels(option,box);
            GUI.enabled=enabled;
            Fill(r.x,r.yMax+1,r.width,1,rail);
        }

        void Levels(Option option,Rect r)
        {
            int way=0;
            if(Chevron(new Rect(r.x,r.y,26,r.height),-1)) way=-1;
            if(Chevron(new Rect(r.xMax-26,r.y,26,r.height),1)) way=1;
            var middle=new Rect(r.x+26,r.y,r.width-52,r.height);
            if(GUI.Button(middle,GUIContent.none,GUIStyle.none)) way=1;
            Plain(middle.x,middle.y-1,option.Text(game.Settings),15,GUI.enabled?water:muted,middle.width,TextAnchor.MiddleCenter);
            // Small marks say how many levels there are and which one this is.
            int now=(int)option.Get(game.Settings), count=option.Levels.Length;
            float mark=Mathf.Min(16,(middle.width-8)/count);
            for(int i=0;i<count;i++)
                Fill(middle.center.x+(i-count*.5f)*mark+1,r.yMax-1,mark-2,2,i==now && GUI.enabled?amber:line);
            if(way!=0) Change(option,s=>option.Turn(s,way));
        }

        bool Chevron(Rect r,int way)
        {
            bool hover=GUI.enabled && r.Contains(Event.current.mousePosition);
            // A turned matrix would forget that this list scrolls.
            Plain(r.x,r.y-9,way>0?"\u203a":"\u2039",25,hover?amber:GUI.enabled?water:muted,r.width,TextAnchor.MiddleCenter);
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        void Bar(Option option,int index,Rect r)
        {
            var e=Event.current;
            var track=new Rect(r.x+6,r.y,r.width-70,r.height);
            if(GUI.enabled && e.type==EventType.MouseDown && track.Contains(e.mousePosition)) { dragging=index; e.Use(); }
            if(dragging==index)
            {
                if(e.rawType==EventType.MouseUp) { dragging=-1; e.Use(); }
                else
                {
                    float at=Mathf.Lerp(option.Min,option.Max,Mathf.InverseLerp(track.x,track.xMax,e.mousePosition.x));
                    float value=Mathf.Clamp(Mathf.Round(at/option.Step)*option.Step,option.Min,option.Max);
                    if(!Mathf.Approximately(value,option.Get(game.Settings))) Change(option,s=>option.Change(s,value));
                }
            }
            float amount=track.width*Mathf.InverseLerp(option.Min,option.Max,option.Get(game.Settings));
            var tint=GUI.enabled?water:muted;
            Fill(track.x,track.center.y-1,track.width,3,line);
            Fill(track.x,track.center.y-1,amount,3,tint);
            Fill(track.x+amount-3,track.center.y-7,6,15,tint);
            Plain(r.xMax-60,r.y-1,option.Text(game.Settings),15,tint,60,TextAnchor.MiddleRight);
        }

        void KeyLine(int index,int at,Rect r)
        {
            var deed=KeyMap.Deeds[index];
            var key=KeyMap.Bound(index);
            if(at==row && foot<0) { Fill(r.x,r.y,r.width,r.height,chosenRow); Fill(r.x,r.y+5,3,r.height-10,amber); }
            Text(12,r.y-1,deed.Title,15,frost,330);
            var cap=new Rect(r.xMax-172,r.y+2,160,r.height-4);
            bool wait=waiting==index, hover=cap.Contains(Event.current.mousePosition);
            Fill(cap.x,cap.y,cap.width,cap.height,wait?chosenRow:dim);
            Fill(cap.x,cap.yMax-1,cap.width,1,wait || hover?amber:line);
            Plain(cap.x,cap.y-3,wait?"Press a key":KeyMap.Name(key),14,wait?amber:key==deed.Normal?water:amber,cap.width,TextAnchor.MiddleCenter);
            if(GUI.Button(r,GUIContent.none,GUIStyle.none)) Await(index);
        }

        void FixedLine(Row item,Rect r)
        {
            Plain(12,r.y-1,item.title,15,muted,330,TextAnchor.MiddleLeft);
            Plain(r.xMax-172,r.y-1,item.follows && KeyMap.Changed?KeyMap.Tell(item.always,KeyMap.Place.Foot):item.always,14,muted,160,TextAnchor.MiddleCenter);
        }

        // The same name the multiplayer menu asks for.
        void PilotName(float y)
        {
            var crew=game.Crew;
            if(crew==null) return;
            CrewStyles();
            Text(12,y,"Pilot name",16,crew.Active?muted:frost,200);
            Line(12,y+25,crew.Active?"Cannot change during a session":"What your crew calls you, up to 20 letters.",crew.Active?amber:muted,300);
            bool enabled=GUI.enabled;
            GUI.enabled=enabled && !crew.Active;
            string name=CrewField(new Rect(RowsWidth-252,y+2,240,40),PilotInput,crew.Name,20);
            if(name!=crew.Name) crew.Name=name;
            GUI.enabled=enabled;
            if(Event.current.type==EventType.Repaint) typingName=GUI.GetNameOfFocusedControl()==PilotInput;
        }

        void KeepBar(float y)
        {
            float left=Mathf.Max(0,keepUntil-Time.unscaledTime);
            Fill(40,y,RowsLeft+RowsWidth-40,2,line);
            Fill(40,y,(RowsLeft+RowsWidth-40)*left/KeepSeconds,2,amber);
            Text(40,y+8,$"Keep this picture? The old one comes back in {Mathf.CeilToInt(left)} s.",15,amber,480);
            if(Button(new Rect(RowsLeft+RowsWidth-250,y+8,120,34),game.Hands.OnPad?$"{Hands.Sign(Btn.Cross)}   Keep":"Keep",true)) Keep();
            if(before!=null && Button(new Rect(RowsLeft+RowsWidth-120,y+8,120,34),game.Hands.OnPad?$"{Hands.Sign(Btn.Circle)}   Put back":"Put back")) PutBack();
        }

        void MeasureBar(float y)
        {
            float done=game.GetComponent<PictureOptions>()?.Judge?.Progress??0;
            Fill(40,y,RowsLeft+RowsWidth-40,2,line);
            Fill(40,y,(RowsLeft+RowsWidth-40)*done,2,water);
            Text(40,y+8,$"Measuring this {FlightSettings.Machine}. The picture will jump for a few seconds.",15,water,640);
        }

        bool FootButton(Rect r,string label,bool primary=false,bool warn=false)
        {
            bool on=foot==footDrawn++;
            bool hit=Button(r,label,primary,warn);
            if(on) { Fill(r.x,r.y,4,r.height,warn?CabinLight.Flare:amber); Fill(r.x,r.yMax-2,r.width,2,warn?CabinLight.Flare:amber); }
            if(!on || !footHit || Event.current.type!=EventType.Layout) return hit;
            footHit=false;
            return true;
        }

        void Foot(float y,float width)
        {
            footDrawn=0;
            FootButtons(y);
            if(footDrawn>0) feet=footDrawn;
            if(!game.Hands.OnPad) return;
            Text(40,y+43,$"{Hands.Sign(Btn.L1)} {Hands.Sign(Btn.R1)}  Pages        {Hands.Sign(Btn.LS)}  Choose and change        {Hands.Sign(Btn.Cross)}  Press        {Hands.Sign(Btn.Circle)}  Back",12,muted,RowsLeft+RowsWidth-40);
        }

        void FootButtons(float y)
        {
            float right=RowsLeft+RowsWidth;
            if(FootButton(new Rect(40,y,148,42),game.AtTitle || game.Lost?"Back":"Resume",true))
            {
                if(before!=null) Keep();
                game.Settings.Save();
                if(game.AtTitle) game.TitleSettings=false;
                else game.SetPaused(false);
                confirmQuit=false;
                return;
            }
            if(confirmReset)
            {
                Text(RowsLeft,y+6,$"Reset {(page==SettingsTable.Keys?"all keys":"this page")}?",15,amber,150);
                if(FootButton(new Rect(RowsLeft+150,y,96,42),"Reset",false,true)) ResetPage();
                if(FootButton(new Rect(RowsLeft+254,y,96,42),"Cancel")) confirmReset=false;
            }
            else if(!confirmQuit && FootButton(new Rect(RowsLeft,y,130,42),"Reset page")) confirmReset=true;
            if(keyNote!=null && !confirmReset && !confirmQuit) Line(RowsLeft+146,y+6,keyNote,amber,280);
            if(!confirmReset && !confirmQuit && keyNote==null && !Capturing && before==null && !PictureOptions.Racing &&
                (shots.CanReview || shots.CanFrame) &&
                FootButton(new Rect(RowsLeft+146,y,259,42),shots.Pending?(shots.Unreadable?"Discard unreadable report?":"Review saved report"):shots.CanReview?$"Report a problem   /   Shot {shots.Number}":"Report a problem"))
            {
                if(shots.Unreadable) shots.DiscardUnreadable();
                else if(!shots.CanReview) shots.Frame();
                else if(shots.OpenReview()) BeginReview(GUIUtility.keyboardControl);
                else foot=0;
                return;
            }
            if(confirmQuit && !game.AtTitle)
                Text(RowsLeft,y+6,game.TestFlight?"Discard this test flight?":game.Crew.Active?"Leave this crew flight?":"Continue puts you back right here.",15,amber,250);
            if(confirmQuit && FootButton(new Rect(right-250,y,82,42),"Cancel")) confirmQuit=false;
            // Quit stays last when the confirmation replaces Reset and Report with Cancel.
            if(foot>footDrawn) foot=footDrawn;
            if(FootButton(new Rect(right-160,y,160,42),confirmQuit?"End flight and quit":"Quit",false,confirmQuit))
            {
                if(confirmQuit || game.AtTitle) Quit();
                confirmQuit=true;
                confirmReset=false;
            }
        }

        // Only this page, and never the pilot's name.
        internal void ResetPage()
        {
            confirmReset=false;
            before=null;
            if(page==SettingsTable.Keys) { KeyMap.Reset(game.Settings); keyNote=null; return; }
            if(page==SettingsTable.Pad) RestoreButtons();
            var plain=FlightSettings.Fresh();
            bool full=game.Settings.fullscreen;
            foreach(var option in SettingsTable.All)
            {
                if(option.Page!=page || option.Id is "windowSize" or "preset") continue;
                // Calm moves lines of other pages, so it lets go only of what it holds.
                if(option.Id=="calm" && option.Get(game.Settings)==0) continue;
                option.Set(game.Settings,option.Get(plain));
            }
            if(page is SettingsTable.Display or SettingsTable.Graphics) game.Settings.Choose(plain.preset);
            game.Settings.Revision++;
            game.ShowView();
            if(full!=game.Settings.fullscreen && PictureOptions.Live) PictureOptions.Frame(game.Settings);
        }

        void Line(float x,float y,string message,Color tint,float width)
        {
            titleLine.text=message;
            face.fontSize=13;
            while(face.fontSize>10 && face.CalcSize(titleLine).x>width) face.fontSize--;
            Plain(x,y,message,face.fontSize,tint,width,TextAnchor.MiddleLeft);
        }

        // Settings are about the keyboard as it is, so no key is renamed here.
        void Plain(float x,float y,string message,int size,Color tint,float width,TextAnchor anchor)
        {
            face.fontSize=size;
            face.normal.textColor=face.hover.textColor=face.active.textColor=face.focused.textColor=tint;
            face.alignment=anchor;
            var r=new Rect(x,y,width,size+14);
            if(Hands.Signed(message)) PadSigns.Write(r,message,game.Hands.Sony,tint,face);
            else GUI.Label(r,message,face);
        }
    }
}
