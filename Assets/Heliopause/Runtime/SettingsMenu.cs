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
        const float SettingsWidth=844, RowsLeft=212, RowsWidth=592, RowHeight=56, KeyRow=38, ControlWidth=214;
        internal const float VolumeWidth=370;
        const float KeepSeconds=12;
        static readonly Color backdrop=CabinLight.Alpha(CabinLight.Hull,.975f), rail=CabinLight.Rule, chosenRow=CabinLight.Focus;

        // One line of the page. Keys have a deed, headings only a title.
        struct Row { internal Option option; internal int deed; internal string title, always; internal Func<string> packKeys, packButtons; internal float height; internal bool layout, swap, restore, follows; internal bool Selectable => option!=null || deed>=0 || layout || swap || restore; }

        readonly List<Row> rows=new();
        string page=SettingsTable.Display, listed;
        int row, dragging=-1, waiting=-1, caughtAt=-1;
        float scroll, rowsTop=112, rowsBottom;
        bool typingName, confirmReset;
        Vector2 lastMouse;
        string keyNote;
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
        internal int BindingRow(int deed) => rows.FindIndex(r=>r.deed==deed);
        internal Option Selected => foot<0 && row>=0 && row<rows.Count ? rows[row].option : null;

        static readonly (string title,string always)[] Fixed={
            ("Settings, and back","Esc"),
            ("Toggle full screen",FlightSettings.Windows?"Alt + Enter":"Ctrl + Cmd + F"),
            ("Back to a window","Shift + Esc"),
            ("Chat","Enter"),
            ("Use a belt item or put it away","1 to 8"),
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
            {
                rows.Add(new Row{deed=-1,height=38,title="In the pack",packKeys=()=>"Keyboard and mouse",packButtons=()=>"Controller"});
                string Key(string key) => KeyMap.Cap(KeyMap.Place.Foot,key);
                char Pad(Btn button) => Hands.Sign(game.Settings.Physical(Ctx.Pack,button));
                void PackLine(string title,Func<string> keys,Func<string> buttons) =>
                    rows.Add(new Row{deed=-1,height=KeyRow,title=title,packKeys=keys,packButtons=buttons});
                PackLine("Send stack",()=>$"{Key("T")} or {Key("LeftShift")} + {Hands.LeftClick}",()=>Pad(Btn.Triangle).ToString());
                PackLine("Send half",()=>$"{Key("LeftShift")} + {Key("T")}",()=>Pad(Btn.R1).ToString());
                PackLine("Send one",()=>$"{Key("LeftCtrl")} + {Key("T")}",()=>Pad(Btn.L1).ToString());
                PackLine("Send all of this kind",()=>Key("G"),()=>Pad(Btn.L2).ToString());
                PackLine("Send everything",()=>$"{Key("LeftShift")} + {Key("G")}",()=>Pad(Btn.R2).ToString());
                PackLine("Drop stack",()=>$"{KeyMap.DropCap} or drag outside",()=>Pad(Btn.R3).ToString());
                PackLine("Drop half",()=>$"{Key("LeftShift")} + {KeyMap.DropCap}",()=>$"{Pad(Btn.Square)} then {Pad(Btn.R2)} then {Pad(Btn.R3)}");
                PackLine("Drop one",()=>$"{Key("LeftCtrl")} + {KeyMap.DropCap}",()=>$"{Pad(Btn.Square)} then {Pad(Btn.L2)} then {Pad(Btn.R3)}");
                PackLine("Move stack",()=>"Drag",()=>$"{Pad(Btn.Square)} then {Pad(Btn.Square)}");
                PackLine("Adjust while moving",()=>Hands.MouseWheel.ToString(),()=>$"{Pad(Btn.L1)} or {Pad(Btn.R1)}");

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
                // Fixed controls follow the editable keys.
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
        int foot=-1, feet, footDrawn, returnFoot;
        bool footHit;

        void StepRow(int way)
        {
            if(foot>=0) { if(way<0) { foot=-1; if(row>=0) Reveal(); else StepRow(1); } return; }
            for(int i=row+way;i>=0 && i<rows.Count;i+=way)
                if(rows[i].Selectable) { row=i; Reveal(); return; }
            // The heading above the first key and the lines after the last one
            // come into view as well, and only then the foot.
            if(way>0 && scroll>=farthest-1) foot=0;
            scroll=way<0?0:Mathf.Min(farthest,scroll+Mathf.Max(KeyRow,rowsBottom-rowsTop-KeyRow));
        }

        float farthest;

        void Reveal()
        {
            // The picture of the controller stands below its line.
            if(rows[row].layout && rowsBottom-rowsTop>=LayoutHeight+RowHeight) { scroll=farthest; return; }
            float top=0;
            for(int i=0;i<row;i++) top+=rows[i].height;
            float view=rowsBottom-rowsTop;
            if(view<=0) return;
            if(top<scroll) scroll=top;
            else if(top+rows[row].height>scroll+view)
            {
                float used=rows[row].height;
                for(int i=row-1;i>=0 && used+rows[i].height<=view;i--) used+=rows[i].height;
                scroll=top+rows[row].height-used;
            }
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
            if(!game.AtTitle) titleReturn=null;
            bool was=choosing;
            choosing=Choosing;
            game.Hands.ByLine=choosing || game.QuestsOpen;
            if(shots.Reviewing && (!choosing || !shots.SafeReview)) CloseReview();
            if(!choosing) reportTooLarge=false;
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
            // Page navigation is safe while the graphics trial owns the settings.
            if(PictureOptions.Racing && step==MenuStep.Use && foot<0) return true;
            if((confirmReset || confirmQuit) && step is MenuStep.Up or MenuStep.Down or MenuStep.NextPage or MenuStep.LastPage)
                return true;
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
                    else if(row>=0) Turn(1);
                    return true;
                case MenuStep.Back when firstButton!=Btn.None: firstButton=Btn.None; return true;
                case MenuStep.Back when before!=null: PutBack(); return true;
                case MenuStep.Back when confirmReset || confirmQuit: CancelQuestion(); return true;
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
            if(typingName)
            {
                if(!escape) return false;
                GUIUtility.keyboardControl=0;
                typingName=false;
                return true;
            }
            var step=hands.Step();
            if(Do(step)) return true;
            if(step!=MenuStep.Back) return false;
            LeaveSettings();
            return true;
        }

        void Turn(int way)
        {
            if(foot>=0) foot=Mathf.Clamp(foot+way,confirmReset || confirmQuit?1:0,Mathf.Max(0,feet-1));
            else if(row<0) StepPage(way);
            else if(Selected is {} option) Change(option,s=>option.Turn(s,way));
            else if(row>=0 && rows[row].swap) StepButton(way);
            else if(row>=0 && row<rows.Count && rows[row].layout) StepLayout(way);
        }

        void Await(int deed)
        {
            waiting=deed;
            keyNote="Esc   Cancel";
        }

        void LeaveSettings()
        {
            game.Hands.LeaveMenu();
            game.SetPaused(false);
            confirmQuit=confirmReset=footHit=false;
        }

        void SettingsPanel(float w,float h)
        {
            if(shots.Framing) return;
            if(shots.Reviewing) { DrawReview(w,h); return; }
            if(!game.AtTitle)
            {
                LifeDisplay(w,h);
                h-=122;
            }
            game.Hands.Page(3);
            List();
            var e=Event.current;
            float width=SettingsWidth, height=Mathf.Min(740,h-48);
            var frame=new Rect(Mathf.Clamp((w-1280)*.5f+28,24,(w-width)*.5f),(h-height)*.5f,width,height);
            Plate(frame,backdrop,9);
            Plate(frame,rail,9,1);
            GUI.BeginGroup(frame);
            h=height;
            bool stopped=game.Halted && game.Crew?.Active!=true && Time.timeScale==0;
            string heading=game.AtTitle?"Settings":stopped?"Paused":"The world goes on";
            Text(40,17,heading,25,game.AtTitle || stopped?Ivory:Brass,280);
            string status=game.Route.Active?"In warp":game.InOrbit?game.Path.OrbitSafe?"In orbit":"In space":
                game.Afloat?"Afloat":game.Hovering?"In flight":"Landed";
            Plain(324,23,game.AtTitle?BuildLabel:status,15,water,480,TextAnchor.MiddleRight);
            rowsTop=112;
            bool gone=game.Hands.Unplugged;
            if(gone || reportTooLarge || !game.AtTitle)
            {
                var place=new Rect(40,55,RowsLeft+RowsWidth-40,42);
                if(!gone && !game.AtTitle && !Capturing)
                {
                    string bookLabel=game.Hands.Prompt("F1   Almanac");
                    face.fontSize=17;
                    float bookWidth=Mathf.Max(192,Mathf.Ceil(PadSigns.Measure(bookLabel,game.Hands.Sony,face))+24);
                    place.width-=bookWidth+8;
                    var book=new Rect(place.xMax+8,54,bookWidth,40);
                    if(!game.Lost && CanOpenQuests)
                    {
                        string key=game.Hands.OnPad?Hands.Sign(game.Settings.Physical(Ctx.Menu,Btn.Triangle)).ToString():QuestShortcut;
                        string questLabel=key+"   Quests";
                        // Share the original button space before taking more room from the hint.
                        float questWidth=Mathf.Max(340-bookWidth,Mathf.Ceil(PadSigns.Measure(questLabel,game.Hands.Sony,face))+24);
                        place.width-=questWidth+8;
                        var quests=new Rect(place.xMax+8,54,questWidth,40);
                        if(KitButton(quests,questLabel,focus:GUI.enabled && game.Hands.On(quests))) game.OpenQuests();
                    }
                    if(KitButton(book,bookLabel,focus:game.Hands.On(book))) game.OpenBook();
                }
                string say=gone?"The controller is gone. Plug it in or switch it on, then press any button. The keyboard works too.":
                    reportTooLarge?$"Shot {shots.Number} is saved, but it is too large to report. On the Display page, choose Window and a smaller Window size. Then report again.":
                    game.Hands.Say(FlightHint());
                // Leave room for both shortcut buttons and let long warnings grow down.
                place.y-=4;
                float hintHeight=WrappedLines(place,say,14,gone || reportTooLarge?amber:muted);
                rowsTop+=Mathf.Max(0,hintHeight-40);
            }
            else Text(40,58,page,19,water,700);
            if(!game.AtTitle) Text(324,23,"Settings",16,muted,116);
            Fill(40,rowsTop-12,RowsLeft+RowsWidth-40,1,rail);

            bool enabled=GUI.enabled;
            GUI.enabled=enabled && !confirmReset && !confirmQuit;
            rowsBottom=h-94;
            // Large words leave less height. The names move closer together.
            float gap=Mathf.Min(52,(rowsBottom-rowsTop)/SettingsTable.Pages.Length);
            for(int i=0;i<SettingsTable.Pages.Length;i++) PageItem(SettingsTable.Pages[i],rowsTop+i*gap,gap-5);
            Rows(e);
            GUI.enabled=enabled;
            game.Settings.ApplyVolume();

            Fill(40,h-86,RowsLeft+RowsWidth-40,1,rail);
            if(before!=null) KeepBar(h-76);
            else Foot(h-76);
            GUI.EndGroup();
        }

        void PageItem(string name,float y,float height)
        {
            var r=new Rect(40,y,148,height);
            bool hover=GUI.enabled && !game.Hands.OnPad && r.Contains(Event.current.mousePosition), on=name==page;
            SettingsRow(r,on,hover);
            Text(r.x+12,r.center.y-15,name,16,on?Ivory:hover?Brass:SteelText,134);
            if(GUI.Button(r,GUIContent.none,GUIStyle.none)) OpenPage(name);
        }

        void Rows(Event e)
        {
            var area=new Rect(RowsLeft,rowsTop,RowsWidth+20,rowsBottom-rowsTop);
            float total=page==SettingsTable.Crew?86:page==SettingsTable.Pad?LayoutHeight:0;
            foreach(var r in rows) total+=r.height;
            farthest=Mathf.Max(0,total-area.height);
            scroll=Mathf.Clamp(scroll,0,farthest);
            if(GUI.enabled && e.type==EventType.ScrollWheel && e.delta.y!=0 && area.Contains(e.mousePosition))
            {
                // Keys have shorter lines. Snap to the next line boundary
                // until the controller diagram or name field fills the view.
                float start=0, previous=0;
                foreach(var item in rows)
                {
                    if(start>scroll || start==scroll && e.delta.y<0) break;
                    previous=start;
                    start+=item.height;
                }
                if(scroll>start || scroll==start && e.delta.y>0)
                    scroll=Mathf.Clamp(scroll+Mathf.Sign(e.delta.y)*RowHeight,0,farthest);
                else scroll=Mathf.Clamp(e.delta.y<0?previous:start,0,farthest);
                e.Use();
            }
            // Only a moving mouse takes the mark away from the keyboard.
            bool moved=!game.Hands.OnPad && e.type==EventType.Repaint && (e.mousePosition-lastMouse).sqrMagnitude>.5f;
            if(e.type==EventType.Repaint) lastMouse=e.mousePosition;
            bool enabled=GUI.enabled;
            GUI.enabled=enabled && !PictureOptions.Racing;
            GUI.BeginGroup(area);
            float y=-scroll;
            for(int i=0;i<rows.Count;i++)
            {
                var item=rows[i];
                if(y>=0 && y+item.height<=area.height)
                {
                    var r=new Rect(2,y+2,RowsWidth-4,item.height-6);
                    bool hover=r.Contains(e.mousePosition) && e.mousePosition.y>=0 && e.mousePosition.y<area.height;
                    if(GUI.enabled && (moved || e.type==EventType.MouseDown) && hover && item.Selectable && dragging<0) { row=i; foot=-1; }
                    if(item.Selectable) SettingsRow(r,i==row,i==row && foot<0);
                    if(item.option!=null) OptionRow(item.option,i,r);
                    else if(item.deed>=0) KeyLine(item.deed,r);
                    else if(item.layout) LayoutRow(r);
                    else if(item.swap || item.restore) ButtonRow(r,item.restore);
                    else if(item.packKeys!=null)
                    {
                        var tint=item.title=="In the pack"?water:muted;
                        Plain(12,r.y-1,item.title,15,tint,202,TextAnchor.MiddleLeft);
                        Plain(214,r.y-1,item.packKeys(),14,tint,190,TextAnchor.MiddleCenter);
                        Plain(406,r.y-1,item.packButtons(),14,tint,176,TextAnchor.MiddleCenter);
                    }
                    else if(item.always!=null) FixedLine(item,r);
                    else Text(12,y+6,item.title,14,water,RowsWidth-24);
                }
                y+=item.height;
            }
            if(page==SettingsTable.Crew) PilotName(y+8);
            if(page==SettingsTable.Pad) PadPage(y+6);
            GUI.EndGroup();
            GUI.enabled=enabled;
            if(total<=area.height) return;
            float share=area.height/total;
            Fill(area.xMax-7,area.y,2,area.height,line);
            Fill(area.xMax-7,area.y+scroll*share,2,area.height*share,muted);
        }

        void OptionRow(Option option,int index,Rect r)
        {
            var s=game.Settings;
            string idle=option.Idle?.Invoke(s);
            float text=RowsWidth-24;
            bool volume=option.Page==SettingsTable.Sound && option.Levels==null;
            float width=volume?VolumeWidth:ControlWidth;
            var titleTint=volume && index==row && foot<0?amber:frost;
            Text(12,r.y,option.Title,16,idle==null?titleTint:muted,text-width);
            string note=idle ?? option.Note?.Invoke(s);
            if(string.IsNullOrEmpty(note)) note=option.Line;
            Line(12,r.y+25,note,idle!=null?amber:muted,text-104);
            Plain(12+text-100,r.y+25,option.Cost,12,option.Cost.StartsWith("Big")?amber:water,100,TextAnchor.MiddleRight);
            bool enabled=GUI.enabled;
            GUI.enabled=enabled && idle==null;
            var box=new Rect(r.xMax-width-12,r.y+2,width,24);
            if(option.Levels==null) Bar(option,index,box,volume?titleTint:water);
            else Levels(option,box);
            GUI.enabled=enabled;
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

#if UNITY_EDITOR
        // Hardware pointers are absent from Game View captures.
        internal System.Action<Vector2> captureEnginePointer;
#endif
        void Bar(Option option,int index,Rect r,Color tint)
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
            if(!GUI.enabled) tint=muted;
            Fill(track.x,track.center.y-1,track.width,3,line);
            Fill(track.x,track.center.y-1,amount,3,tint);
            if(option.Page==SettingsTable.Sound)
                Plate(new Rect(track.x+amount-7,track.center.y-7,14,14),tint,7);
            else Fill(track.x+amount-3,track.center.y-7,6,15,tint);
#if UNITY_EDITOR
            if(option.Id=="engine" && e.type==EventType.Repaint)
                captureEnginePointer?.Invoke(new Vector2(track.x+amount,track.center.y));
#endif
            Plain(r.xMax-60,r.y-1,option.Text(game.Settings),15,tint,60,TextAnchor.MiddleRight);
        }

        void KeyLine(int index,Rect r)
        {
            var deed=KeyMap.Deeds[index];
            var key=KeyMap.Bound(index);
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
            string keys=item.always;
            if(item.follows) keys=keys.Length==1?KeyMap.Now(KeyMap.Place.Foot,keys):KeyMap.Tell(keys,KeyMap.Place.Foot);
            Plain(r.xMax-172,r.y-1,keys,14,muted,160,TextAnchor.MiddleCenter);
        }

        // The same name the multiplayer menu asks for.
        void PilotName(float y)
        {
            var crew=game.Crew;
            if(crew==null) return;
            CrewStyles();
            Text(12,y,"Pilot name",16,crew.Active?muted:frost,200);
            Line(12,y+25,crew.Account.PilotName!=null?ReservedName:crew.Active?"Cannot change during a session":"Up to 20 letters.",crew.Active?amber:muted,300);
            bool enabled=GUI.enabled;
            GUI.enabled=enabled && !crew.Active;
            PilotField(crew,new Rect(RowsWidth-252,y+2,240,40));
            GUI.enabled=enabled;
            if(Event.current.type==EventType.Repaint) typingName=GUI.GetNameOfFocusedControl()==PilotInput;
        }

        void KeepBar(float y)
        {
            float left=Mathf.Max(0,keepUntil-Time.unscaledTime);
            Fill(40,y-10,(RowsLeft+RowsWidth-40)*left/KeepSeconds,2,amber);
            Text(204,y+6,$"Return to the old picture in {Mathf.CeilToInt(left)} s",16,amber,420,true);
            if(KitButton(new Rect(40,y,152,42),BackKey+"   Put back")) PutBack();
            else if(KitButton(new Rect(652,y,152,42),UseKey+"   Keep",true)) Keep();
        }

        string BackKey => game.Hands.OnPad?Hands.Sign(Btn.Circle).ToString():KeyMap.Cap("Escape");
        string UseKey => game.Hands.OnPad?Hands.Sign(Btn.Cross).ToString():KeyMap.Cap("Enter");

        void MeasureBar(float y)
        {
            float done=game.GetComponent<PictureOptions>()?.Judge?.Progress??0;
            Fill(40,y,RowsLeft+RowsWidth-40,2,line);
            Fill(40,y,(RowsLeft+RowsWidth-40)*done,2,water);
            Text(40,y,$"Measuring this {FlightSettings.Machine}. The picture will jump for a few seconds.",13,water,640);
        }

        void SettingsRow(Rect r,bool selected,bool focus)
        {
            Plate(r,selected || focus?Burnished:Inset);
            if(selected) Fill(r.x,r.y+7,3,r.height-14,Brass);
            if(focus) KitFocus(r);
        }

        bool FootButton(Rect r,string label,bool primary=false,bool warn=false,bool available=true)
        {
            bool on=foot==footDrawn++;
            bool hover=!game.Hands.OnPad && r.Contains(Event.current.mousePosition);
            bool enabled=GUI.enabled;
            GUI.enabled=enabled && available;
            bool hit=KitButton(r,label,primary,on || hover,warn);
            GUI.enabled=enabled;
            if(!on || !footHit || Event.current.type!=EventType.Layout) return hit;
            footHit=false;
            return available;
        }

        void Foot(float y)
        {
            footDrawn=0;
            FootButtons(y);
            if(footDrawn>0) feet=footDrawn;
            if(PictureOptions.Racing) { MeasureBar(y+44); return; }
            string hint=game.Hands.OnPad ?
                $"{Hands.Sign(Btn.L1)} {Hands.Sign(Btn.R1)}  Pages        {Hands.Sign(Btn.LS)}  Choose and change        {UseKey}  Select" :
                $"{KeyMap.Cap("Tab")}   Pages        {KeyMap.Arrows}   Choose and change        {UseKey}   Select";
            Text(40,y+44,hint,13,muted,RowsLeft+RowsWidth-40);
        }

        void CancelQuestion()
        {
            confirmReset=confirmQuit=false;
            foot=returnFoot;
        }

        void FootButtons(float y)
        {
            float right=RowsLeft+RowsWidth;
            string exit=game.AtTitle || game.Lost?"Back":"Resume";
            if(confirmReset || confirmQuit)
            {
                // Keep the safe answer under the thumb when the question opens.
                footDrawn=1;
                string question=confirmReset ? page==SettingsTable.Keys?"Reset all keys?":"Reset this page?" :
                    game.TestFlight?"Discard this test flight?":game.Crew.Active?"Leave this crew flight?":"Continue puts you back right here.";
                Text(RowsLeft,y+6,question,16,amber,360);
                if(FootButton(new Rect(40,y,148,42),BackKey+"   Cancel")) { CancelQuestion(); return; }
                if(FootButton(new Rect(right-212,y,212,42),confirmReset?"Reset":"End flight and quit",true,true,available:!confirmReset || !PictureOptions.Racing))
                {
                    if(confirmReset) { ResetPage(); foot=returnFoot; }
                    else Quit();
                }
                return;
            }
            if(FootButton(new Rect(40,y,148,42),BackKey+"   "+exit)) { LeaveSettings(); return; }
            if(FootButton(new Rect(RowsLeft,y,130,42),"Reset page",available:!PictureOptions.Racing))
            {
                returnFoot=foot=1;
                confirmReset=true;
                return;
            }
            if(keyNote!=null && !confirmReset && !confirmQuit) Line(RowsLeft+146,y+6,keyNote,amber,280);
            if(!confirmReset && !confirmQuit && keyNote==null && !Capturing && before==null &&
                (shots.CanReview || shots.CanFrame) &&
                FootButton(new Rect(RowsLeft+146,y,259,42),shots.Pending?(shots.Unreadable?"Discard unreadable report?":"Review saved report"):shots.CanReview?$"Report a problem   /   Shot {shots.Number}":"Report a problem",available:!PictureOptions.Racing))
            {
                if(shots.Unreadable) shots.DiscardUnreadable();
                else if(!shots.CanReview) { reportTooLarge=false; shots.Frame(); }
                else if(shots.OpenReview()) BeginReview(GUIUtility.keyboardControl);
                else foot=0;
                return;
            }
            if(foot>footDrawn) foot=footDrawn;
            if(FootButton(new Rect(right-132,y,132,42),"Quit"))
            {
                if(game.AtTitle) Quit();
                else { returnFoot=footDrawn-1; foot=1; confirmQuit=true; }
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
