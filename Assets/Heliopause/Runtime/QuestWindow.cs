using UnityEngine;
using System.Text.RegularExpressions;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        internal bool PointingAtHelm => focus==Use.Chair;
        internal bool PointingAtTank => focus==Use.Home && promptMachine==HomeKind.OilTank;
        internal bool PointingAtDoor => focus==Use.Hatch;
        internal bool PointingAtCabinDoor => focus==Use.CargoDoor;
        internal bool CabinExitClosed => Hull==ShipType.Swift && !Outside && Seat==Station.Walking &&
            AirRoom==ShipAir.Room.Cargo && Bay.CargoDoor is { Open:false };
        internal HomeSite ShelterCableInReach => focus==Use.Home && atShelter && !Full &&
            homeView?.Site is HomeSite site && site.Cable.Carrier<0 && !site.Cable.Lies && !site.Cable.Plugged ? site : null;
        internal HomeSite LooseCableInReach => focus==Use.Home && atPlug && !Full && Prompt.Length>0 ? homeView?.Site : null;
        // AimShipPort gives the hands focus only after the port accepts the cable.
        internal HomeSite CableReadyToConnect => focus==Use.Home && portShip>=0 && homeView?.Site is HomeSite site &&
            Home.Carried==site && Home.CableTarget(site,out _,out int ship) && ship==portShip ? site : null;
        internal bool PointingAtCable(HomeSite site,in HomeFitting post,bool stow)
        {
            if(focus!=Use.Home || homeView?.Site!=site || Prompt.Length==0) return false;
            if(stow) return post.Kind==HomeKind.FieldDoor?atShelter:homeFitting==post.Id;
            if(Home.Carried==site) return CableReadyToConnect==site;
            if(site.Cable.Lies) return LooseCableInReach==site;
            return atShelter || homeFitting==post.Id && (!site.Cable.Plugged || atLever);
        }

        // The quest mark on screen that E works on. A press that reaches nothing
        // near it says why.
        const float MarkNear=3.5f;
        (Vector3 at,string name,int frame,HomeField.View view,ushort fitting,bool helm) useMark;
        string missedMark;
        float missedUntil;
        internal static string StepCloser(string name) => "Step closer to the "+name;
        internal void MarkForUse(Vector3 at,string name,HomeField.View view=null,ushort fitting=0,bool helm=false) =>
            useMark=(at,name,Time.frameCount,view,fitting,helm);

        // Probe the same surfaces as E, without changing focus or extending the hand.
        bool MeetsMark(Ray ray)
        {
            if(useMark.name=="printer") return !Full && Goods.Aim(ray,MarkNear);
            if(useMark.name=="cabin door") return CabinExitClosed && Feet.Grounded && Bay.CargoDoor.Aim(ray,MarkNear);
            if(useMark.helm) return !Outside && Feet.Grounded && Bay.Door.Aim(ray,MarkNear);
            bool solid=Physics.Raycast(ray,out var hit,MarkNear,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float clear=solid?hit.distance:MarkNear;
            var view=useMark.view;
            if(view==null) return MeetsHatch(ray,MarkNear,solid,hit,Outside);
            if(!Outside || !view.Root || !view.Awake) return false;
            if(useMark.name=="power cable")
                return !Full && Home.AimPlug(ray,Mathf.Min(MarkNear,clear+.25f),out var plug) && plug==view;
            if(useMark.name=="shelter socket")
            {
                var local=new Ray(view.Root.InverseTransformPoint(ray.origin),view.Root.InverseTransformDirection(ray.direction));
                return view.Site.CableOutlet(out var post) && !view.Rising.ContainsKey(post.Id) &&
                    PowerPort.Hit(HomeField.DoorPort(post),local,clear,out _);
            }
            if(!solid || !Home.Struck(hit,out var found,out var key,out var fitting) || found!=view) return false;
            if(useMark.name=="door")
                return fitting==0 && key==useMark.fitting && view.Site.Parts.TryGetValue(key,out var part) && DoorContact(view,part,hit);
            return fitting==useMark.fitting && (useMark.name!="furnace" || !HandsFull);
        }

        void AnswerMissedUse(bool pressed)
        {
            // The display draws after this update, so its last mark is a frame old.
            // Keep the answer in the aim slot only while the same miss still applies.
            if(Time.frameCount-useMark.frame>1) useMark=default;
            if(pressed) { missedMark=useMark.name; missedUntil=Time.time+3; }
            if(missedMark==null) return;
            if(Time.time>=missedUntil || missedMark!=useMark.name ||
                focus!=Use.None || Prompt.Length!=0 || Target!=null || Build.Active ||
                !Inventory.OnFoot(this) || Feet.OnBack || Walk.Floating || Fall.Loose)
            {
                missedMark=null;
                return;
            }
            var eye=eyes.transform;
            var way=useMark.at-eye.position;
            if(way.sqrMagnitude<=MarkNear*MarkNear)
            {
                if(MeetsMark(new Ray(eye.position,eye.forward)))
                {
                    Prompt=StepCloser(missedMark);
                    return;
                }
                // A quest can mark a different door from the one under the aim.
                if(missedMark!="door" && !CanSwitchLamp && MeetsMark(new Ray(eye.position,way)))
                {
                    Prompt="Aim at the "+missedMark;
                    return;
                }
            }
            missedMark=null;
        }

        Quest questPin;
        internal Quest QuestPin
        {
            get => questPin;
            set
            {
                if(questPin!=value) ManualOrePin=false;
                questPin=value;
            }
        }
        internal bool ManualOrePin { get; private set; }

        internal void PinFromWindow(Quest quest)
        {
            // Hiding and showing the current card preserves how it was selected.
            if(quest!=QuestPin)
            {
                QuestPin=quest;
                ManualOrePin=quest is Quest.Iron or Quest.Graphite;
                QuestsHidden=false;
            }
            else QuestsHidden=!QuestsHidden;
        }

        internal float QuestResultUntil;
        internal bool QuestsHidden;
        internal bool QuestsOpen { get; private set; }

        internal void OpenQuests()
        {
            if(Halted) SetPaused(false);
            QuestsOpen=true;
            GetComponent<Instruments>().BrowseQuests(Build.Active?Build.WheelSite(Build.Kind):homeView?.Site);
            if(Build.Active) Build.Drop();
            SetPointer(true);
        }

        internal void CloseQuests()
        {
            QuestsOpen=false;
            Hands.LeaveMenu();
            SetPointer(false);
        }
    }

    public sealed partial class Instruments
    {
        bool Offered(Quest quest) => (quest!=Quest.Copper && quest<Quest.Ridge) ||
            game.QuestDone(Quest.Lamp) || game.QuestPin==quest;
        int QuestCount
        {
            get
            {
                int count=0;
                foreach(var quest in QuestBits.Order) if(Offered(quest)) count++;
                return count;
            }
        }
        static Tool QuestPrint(Quest quest) => quest switch
        {
            Quest.Vacuum=>Tool.FieldSuit, Quest.Copper=>Tool.Box, Quest.Lamp=>Tool.Lamp, _=>Tool.Canister
        };
        Quest preview;
        bool questAction;
        int firstStep,lastStep;
        internal bool CanOpenQuests => !Capturing && !confirmQuit && !confirmReset && before==null && !shots.Framing;
        static string QuestShortcut => KeyMap.Cap(KeyMap.Place.Everywhere,"F5");

        HomeSite questSite;
        readonly System.Collections.Generic.Stack<(Quest quest,int first)> recipes=new();
        Quest? IngredientPlan => preview switch
        {
            Quest.Furnace=>Quest.Room,
            Quest.Power=>Quest.Furnace,
            Quest.Steel=>Quest.Power,
            Quest.Seat or Quest.Canister or Quest.Lamp or Quest.Copper=>Quest.Steel,
            Quest.Oil=>Quest.Canister,
            _=>null
        };

        internal void BrowseQuests(HomeSite site)
        {
            questSite=site;
            recipes.Clear();
            ShowQuest(game.QuestPin);
            game.QuestResultUntil=0;
        }

        void ShowQuest(Quest quest,int first=-1)
        {
            preview=quest;
            firstStep=first; // Resolve a fresh entry once, after measuring wrapped rows.
            questAction=false;
        }

        void PinPreview()
        {
            if(game.QuestDone(preview)) return;
            refreshQuest=0;
            game.PinFromWindow(preview);
            questAction=false;
            game.SwitchSound(!game.QuestsHidden);
        }

        internal bool QuestInput(MenuStep step)
        {
            if(step==MenuStep.NextPage && IngredientPlan is Quest earlier)
            {
                recipes.Push((preview,firstStep));
                ShowQuest(earlier);
                return false;
            }
            if(step==MenuStep.Back && !questAction)
            {
                if(recipes.Count==0) return true;
                var parent=recipes.Pop();
                ShowQuest(parent.quest,parent.first);
                return false;
            }
            if(step is MenuStep.Back or MenuStep.Less) questAction=false;
            if(step==MenuStep.More) questAction=true;
            if(step==MenuStep.Use)
            {
                if(questAction) PinPreview();
                else questAction=true;
            }
            int move=step==MenuStep.Down?1:step==MenuStep.Up?-1:0;
            if(move==0) return false;
            if(questAction) firstStep=Mathf.Clamp(firstStep+move,0,lastStep);
            else
            {
                recipes.Clear();
                var order=QuestBits.Order;
                do preview=order[(System.Array.IndexOf(order,preview)+move+order.Length)%order.Length];
                while(!Offered(preview));
                ShowQuest(preview);
            }
            return false;
        }

        void QuestImage(Quest quest,Rect box,bool large=false,bool bare=false)
        {
            if(!bare) SlotPlate(box,false,false,false,true);
            if(quest==Quest.Horizon && game.Book.Texture(game.Book.Named("Lumen")?.hero) is Texture2D lumen)
            {
                GUI.DrawTexture(box,lumen,ScaleMode.ScaleAndCrop);
                return;
            }
            if(quest==Quest.Orbit && game.Book.Texture(game.Book.Named("Swift")?.hero) is Texture2D swift)
            {
                GUI.DrawTexture(box,swift,ScaleMode.ScaleAndCrop);
                return;
            }
            var kind=quest switch
            {
                Quest.Room=>HomeWheel.Room,
                Quest.Furnace=>HomeKind.Furnace,
                Quest.Power=>HomeKind.PowerPost,
                Quest.Oil=>HomeKind.OilTank,
                Quest.Seat=>HomeKind.Chair,
                Quest.SuitWorkshop=>HomeKind.Printer,
                Quest.Steel when large=>HomeKind.Furnace,
                _=>HomeKind.None
            };
            if(kind!=HomeKind.None)
            {
                var page=quest==Quest.Room?game.Book.Named("Folding shelter"):game.Book.Machine(kind);
                if(game.Book.Texture(page?.hero) is Texture2D photo)
                {
                    GUI.DrawTexture(box,photo,ScaleMode.ScaleAndCrop);
                    return;
                }
                if(quest!=Quest.Room && game.Tools.Sketch(kind) is Texture2D sketch)
                {
                    GUI.DrawTexture(RowIcon(box),sketch,ScaleMode.ScaleToFit);
                    return;
                }
            }
            KitImage(quest switch
            {
                Quest.Iron=>Stuff.Item(Matter.Iron), Quest.Graphite=>Stuff.Item(Matter.Graphite),
                Quest.Room=>Tool.Kit, Quest.Steel=>Tool.Steel, Quest.Canister=>Tool.Canister,
                Quest.Vacuum or Quest.Linger=>Tool.FieldSuit, Quest.Lamp=>Tool.Lamp, Quest.Copper=>Tool.Box, Quest.Ridge or Quest.Nose or Quest.Breath=>Tool.CabinSuit, _=>Tool.Builder
            },RowIcon(box));
        }

        void QuestSign(float x,float y,bool done,float scale=1,Color? tick=null)
        {
            // Stay in the local GUI group, including inside the inventory panes.
            if(done)
            {
                for(int i=-5;i<=10;i++) Fill(x-2+i,y+4-Mathf.Abs(i),2.5f,2.5f,tick??water);
                return;
            }
            for(int i=-8;i<=8;i++)
            {
                int d=8-Mathf.Abs(i);
                Fill(x+(i-1)*scale,y-(d+1)*scale,2*scale,2*scale,Brass);
                Fill(x+(i-1)*scale,y+(d-1)*scale,2*scale,2*scale,Brass);
            }
            Fill(x-2*scale,y-2*scale,4*scale,4*scale,Brass);
        }

        // A named home can contain spaces, punctuation or even the name of an ore.
        // Match it as a unit before looking for individual words.
        static readonly Regex questWords=new(@"(?<=^(?:Fly|Walk) back to )(.+)(?=\.$)|\b\p{L}+\b(?! (?:canister|tank|wire)\b)",RegexOptions.CultureInvariant|RegexOptions.IgnoreCase);

        static (Match word,PlaceKind kind) NextMark(Match word)
        {
            for(;word.Success;word=word.NextMatch())
            {
                string name=word.Value;
                if(word.Groups[1].Success)
                    return (word,PlaceKind.Home);
                switch(name.ToLowerInvariant())
                {
                    case "home": return (word,PlaceKind.Home);
                    case "swift": case "ship": return (word,PlaceKind.Ship);
                    case "flag": return (word,PlaceKind.Flag);
                }
                if(DepositSigns.Column(PlaceKind.Ore,name)>=Landmark.Kinds) return (word,PlaceKind.Ore);
            }
            return (word,default);
        }

        // Reuse waypoint matches across quest rows and layout changes.
        readonly System.Collections.Generic.Dictionary<string,((Match word,PlaceKind kind) first,(Match word,PlaceKind kind) second)> questMarks=new();

        ((Match word,PlaceKind kind) first,(Match word,PlaceKind kind) second) MarksFor(string text)
        {
            if(questMarks.TryGetValue(text,out var pair)) return pair;
            var first=NextMark(questWords.Match(text));
            if(questMarks.Count>=128) questMarks.Clear();
            return questMarks[text]=(first,first.word.Success?NextMark(first.word.NextMatch()):first);
        }

        void QuestLabel(float x,float y,string text,int size,Color ink,float width) =>
            QuestLines(new Rect(x,y,width,0),text,size,ink,wrap:false);

        float QuestLines(Rect box,string text,int size,Color ink,bool draw=true,bool wrap=true) =>
            WrappedLines(box,text,size,ink,draw,true,wrap);

        // One layout per visor row. Positions are relative so the card can move
        // and colours can change without measuring the instruction again.
        sealed class VisorRow
        {
            public (string text,int size,float width,bool pin,bool wrap,bool sony,
                    Font font,FontStyle style,float lineHeight,int padding,bool rich) Key;
            public float Height;
            public readonly System.Collections.Generic.List<(float x,float y,string text,float width,PlaceKind? kind,bool sign,char key)> Runs=new();
        }

        readonly VisorRow visorStep=new(),visorLead=new(),visorDetail=new(),visorTitle=new();

        float LayoutVisorRow(VisorRow row,string text,int size,float width,bool pin=false,bool wrap=true)
        {
            face.fontSize=size;
            var key=(text,size,width,pin,wrap,game.Hands.Sony,face.font?face.font:GUI.skin.font,
                     face.fontStyle,face.lineHeight,face.padding.horizontal,face.richText);
            if(row.Key!=key)
            {
                row.Runs.Clear();
                row.Height=WrappedLines(new Rect(0,0,width,0),text,size,default,false,true,wrap,pin,row);
                row.Key=key;
            }
            return row.Height;
        }

        void PaintVisorRow(VisorRow row,float x,float y,Color ink)
        {
            int size=row.Key.size;
            face.fontSize=size;
            foreach(var run in row.Runs)
            {
                Color tint=run.kind.HasValue?Landmark.Tint(run.kind.Value):ink;
                if(run.sign)
                    game.Map.Signs.Draw(new Vector2(x+run.x+face.padding.left+size*.5f,y+run.y+size*.5f+7),size,run.kind.Value,tint,run.text);
                else if(run.key!=0)
                    PadSigns.Draw(run.key,row.Key.sony,x+run.x+face.padding.left,y+run.y+size*.5f+7,size,tint,face);
                else Plain(x+run.x,y+run.y,run.text,size,tint,run.width,TextAnchor.MiddleLeft);
            }
        }

        // Measure and paint the same runs, including controller signs and the
        // space for up to two waypoint signs across the entire logical row.
        float WrappedLines(Rect box,string text,int size,Color ink,bool draw=true,bool marks=false,bool wrap=true,bool pin=false,VisorRow row=null,bool requireFit=false)
        {
            text=text.TrimStart(KeyMap.Told);
            // The sign already includes a little space on its right.
            if(pin && text.Length>3 && Hands.Drawn(text[0]) && text[1]==' ' && text[2]==' ' && text[3]==' ')
                text=text.Remove(1,2);
            face.fontSize=size;
            var (first,second)=MarksFor(marks?text:"");
            float y=box.y,advance=size+3;
            for(int start=0;start<text.Length;)
            {
                int end=text.Length;
                bool Fits(int from,int to)
                {
                    bool Starts(Match m) => m.Success && m.Index>=from && m.Index<to;
                    float signs=(Starts(first.word)?advance:0)+(Starts(second.word)?advance:0);
                    return PadSigns.Measure(text[from..to],game.Hands.Sony,face)+signs<=box.width-6;
                }
                while(wrap && end>start && !Fits(start,end))
                {
                    int space=text.LastIndexOf(' ',end-1);
                    if(space<=start)
                    {
                        if(requireFit) return float.PositiveInfinity;
                        break;
                    }
                    end=space;
                }
                // Keep a timing cue and its key together when a whole sentence fits.
                if(pin && start==0 && end<text.Length)
                {
                    int split=text.IndexOf(". ",System.StringComparison.Ordinal)+1;
                    if(split>0 && split<=end && Fits(split+1,text.Length)) end=split;
                }
                // Keep a final pair like "side door" together if it fits.
                if(pin && end<text.Length && text.IndexOf(' ',end+1)<0)
                {
                    int split=text.LastIndexOf(' ',end-1);
                    if(split>start && !(split==start+1 && Hands.Drawn(text[start])) && Fits(split+1,text.Length))
                        end=split;
                }
                if(draw || row!=null)
                {
                    float x=box.x;
                    int cursor=start;
                    void Run(int until,PlaceKind? kind=null)
                    {
                        if(until<=cursor) return;
                        string part=text[cursor..until];
                        if(row==null)
                        {
                            Plain(x,y,part,size,kind.HasValue?Landmark.Tint(kind.Value):ink,box.xMax-x,TextAnchor.MiddleLeft);
                            x+=PadSigns.Measure(part,game.Hands.Sony,face);
                        }
                        else
                        {
                            // Match PadSigns.Write's label bounds around embedded keys.
                            bool signed=Hands.Signed(part);
                            for(int from=0;from<part.Length;)
                            {
                                char key=Hands.Drawn(part[from])?part[from]:'\0';
                                int to=from+1;
                                if(key==0) while(to<part.Length && !Hands.Drawn(part[to])) to++;
                                string piece=part[from..to];
                                float length=PadSigns.Measure(piece,game.Hands.Sony,face);
                                float width=signed?length+face.padding.horizontal+4:box.xMax-x;
                                row.Runs.Add((x,y,piece,width,kind,false,key));
                                x+=length;
                                from=to;
                            }
                        }
                        cursor=until;
                    }
                    void Mark((Match word,PlaceKind kind) mark)
                    {
                        var (word,kind)=mark;
                        if(!word.Success || word.Index>=end || word.Index+word.Length<=start) return;
                        Run(word.Index);
                        if(word.Index>=start)
                        {
                            if(row!=null) row.Runs.Add((x,y,word.Value,0,kind,true,'\0'));
                            else game.Map.Signs.Draw(new Vector2(x+face.padding.left+size*.5f,y+size*.5f+7),size,kind,Landmark.Tint(kind),word.Value);
                            x+=advance;
                        }
                        Run(Mathf.Min(end,word.Index+word.Length),kind);
                    }
                    Mark(first);
                    Mark(second);
                    Run(end);
                }
                y+=size+6;
                start=end;
                while(start<text.Length && text[start]==' ') start++;
            }
            return y-box.y;
        }

        static readonly Rect QuestListPane=new(0,0,618,732),QuestDetailPane=new(638,0,618,732);

        internal bool QuestWheel(Vector2 pointer,float delta)
        {
            if(delta==0 || !QuestDetailPane.Contains(pointer)) return false;
            firstStep=Mathf.Clamp(firstStep+(delta>0?1:-1),0,lastStep);
            return true;
        }

        void DrawQuests()
        {
            face??=new GUIStyle(GUI.skin.label);
            presence=1;
            float scale=WindowScale;
            if(scale<=0) return;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            float w=Screen.width/scale,h=Screen.height/scale;
            Fill(0,0,w,h,CabinLight.Alpha(Inset,.58f));
            GUI.BeginGroup(new Rect((w-1256)/2,(WindowHeight/scale-732)/2,1256,732));
            KitFrame(QuestListPane);
            KitFrame(QuestDetailPane);
            Plate(questAction?QuestDetailPane:QuestListPane,Brass,12,2);
            Text(25,24,"Quests",25,Ivory,150);
            int count=0,index=0;
            int pitch=566/QuestCount;
            foreach(var quest in QuestBits.Order)
            {
                if(!Offered(quest)) continue;
                int i=index++;
                bool done=game.QuestDone(quest),pinned=game.QuestPin==quest,selected=quest==preview;
                if(done) count++;
                var row=new Rect(26,88+i*pitch,566,pitch-3);
                bool hover=!game.Hands.OnPad && row.Contains(Event.current.mousePosition);
                KitRow(row,selected,hover);
                QuestImage(quest,new Rect(36,row.y+2,48,pitch-7));
                float top=row.y+Mathf.Min(0,(pitch-51)*.5f);
                Text(96,top+14,$"{i+1:00}",14,SteelText,36);
                QuestLabel(137,top+11,QuestBits.Name(quest),18,selected?Brass:Ivory,322);
                if(done || pinned && !game.QuestsHidden) QuestSign(484,top+27,done);
                Plain(499,top+13,done?game.QuestTick(quest):pinned?game.QuestsHidden?"Hidden":"Current":QuestBits.Optional(quest)?"Optional":"Later",
                    15,done?water:pinned || QuestBits.Optional(quest)?Brass:SteelText,77,TextAnchor.MiddleRight);
                if(GUI.Button(row,GUIContent.none,GUIStyle.none))
                {
                    recipes.Clear();
                    ShowQuest(quest,selected?firstStep:-1);
                }
            }
            Plain(143,29,$"{count} of {QuestCount} done",15,water,120,TextAnchor.MiddleRight);
            for(int x=26;x<=664;x+=638)
            {
                Fill(x,78,566,1,Lip);
                Fill(x,654,566,1,Lip);
            }
            var close=new Rect(26,669,146,44);
            if(KitButton(close,BackKey+"   "+(questAction || recipes.Count>0?"Back":"Close"),focus:game.Hands.On(close)) && QuestInput(MenuStep.Back))
                game.CloseQuests();
            if(!questAction && IngredientPlan.HasValue)
                Plain(192,676,UseKey+"   Details",15,SteelText,170,TextAnchor.MiddleLeft);
            Plain(362,676,"The world goes on",15,SteelText,230,TextAnchor.MiddleRight);
            if(questSite!=null && game.Home.Ledger.Find(questSite.Id)!=questSite) questSite=null;
            QuestDetails(WindowPlan(preview,questSite??game.Home.Carried??game.Home.Here));
            GUI.EndGroup();
        }

        void QuestDetails(QuestPlan plan)
        {
            bool done=game.QuestDone(preview),pinned=preview==game.QuestPin;
            QuestLabel(664,24,plan.Name,25,Ivory,415);
            Plain(1080,29,done?game.QuestTick(preview):!pinned?QuestBits.Optional(preview)?"Optional":"Preview":game.QuestsHidden?"Hidden":"On visor",
                16,done?water:Brass,150,TextAnchor.MiddleRight);
            QuestImage(preview,new Rect(664,96,190,130),true);
            float y=93;
            y+=QuestLines(new Rect(872,y,358,0),plan.Why,18,Ivory)+7;
            foreach(var row in plan.Cost)
            {
                float x=872;
                foreach(var cost in row)
                {
                    var icon=new Rect(x,y+3,30,30);
                    if(cost.Item==Tool.None) BlockSign(icon);
                    else KitImage(cost.Item,icon);
                    float width=Measured(cost.Label,15)+12+(MarksFor(cost.Label).first.word.Success?18:0);
                    QuestLabel(x+34,y-3,cost.Label,15,water,width);
                    Plain(x+34,y+15,$"Have {cost.Have}",14,SteelText,100,TextAnchor.MiddleLeft);
                    x+=34+width;
                }
                y+=42;
            }
            y=Mathf.Max(236,y+5);
            if(!done && plan.Ingredient!=Tool.None)
                y+=QuestLines(new Rect(664,y,566,0),$"{Items.Of(plan.Ingredient).Name}    /    {game.Pack.Store.Holds(plan.Ingredient)} in Pack",15,water)+6;
            if(!done && plan.Missing.Length>0) y+=QuestLines(new Rect(664,y,566,0),plan.Missing,15,Brass)+6;
            Text(664,y,"What it takes",18,Ivory,300);
            y+=37;
            int steps=plan.Steps.Length;
            int unfinished=done?steps:0;
            while(unfinished<steps && plan.Checked(unfinished)) unfinished++;
            float Instruction(int i,float top,bool draw) => i==unfinished
                ? QuestLines(new Rect(736,top,494,0),plan.Steps[i],19,Brass,draw)
                : QuestLines(new Rect(704,top,526,0),plan.Steps[i],15,Ivory,draw);

            System.Span<float> heights=steps<=32?stackalloc float[steps]:new float[steps];
            float total=0;
            for(int i=0;i<steps;i++)
            {
                // Keep single-line rows at the same pitch, including the larger instruction.
                heights[i]=Instruction(i,0,false)+(i==unfinished?7:11);
                total+=heights[i];
            }
            const float bottom=536;
            float heading=y-37;
            lastStep=0;
            while(total>bottom-y && lastStep<steps-1) total-=heights[lastStep++];
            if(firstStep<0) firstStep=unfinished<steps?unfinished:0;
            firstStep=Mathf.Min(firstStep,lastStep);
            if(lastStep>0)
            {
                var e=Event.current;
                if(e.type==EventType.ScrollWheel && QuestWheel(e.mousePosition,e.delta.y)) e.Use();
                if(KitButton(new Rect(1020,heading,100,34),"Previous",focus:false)) firstStep=Mathf.Max(0,firstStep-1);
                if(KitButton(new Rect(1130,heading,100,34),"Next",focus:false)) firstStep=Mathf.Min(lastStep,firstStep+1);
            }
            int end=firstStep;
            while(end<steps && y+heights[end]<=bottom)
            {
                int i=end++;
                Fill(664,y,566,1,Lip);
                if(i==unfinished)
                {
                    for(int dy=-11;dy<=11;dy++)
                        Fill(666,y+16+dy,16-1.3f*Mathf.Abs(dy),1.5f,Brass);
                    Text(690,y,$"{i+1:00}",19,Brass,40);
                }
                else if(plan.Checked(i)) QuestSign(680,y+12,true);
                else Text(664,y+1,$"{i+1:00}",14,water,36);
                Instruction(i,y,true);
                y+=heights[i];
            }
            if(lastStep>0)
                Text(890,heading+3,$"{firstStep+1}–{end} / {steps}",14,questAction?Brass:SteelText,120,true);
            KitCard(new Rect(664,544,566,98),Lip);
            QuestSign(687,570,done);
            string summary=!done?plan.Current:game.CrewQuest(preview) && preview!=Quest.Copper?"Your crew has done this.":
                NoticeLine(plan.Result);
            float next=553+QuestLines(new Rect(710,553,505,0),summary,17,done?water:Brass);
            QuestLines(new Rect(710,next+3,505,0),plan.Next,14,SteelText);
            if(IngredientPlan is Quest prior)
            {
                var recipe=new Rect(664,668,289,46);
                string nextKey=game.Hands.OnPad?Hands.Sign(game.Settings.Physical(Ctx.Menu,Btn.R1)).ToString():KeyMap.Cap("Tab");
                if(KitButton(recipe,nextKey+"   "+QuestBits.Name(prior),focus:game.Hands.On(recipe)))
                {
                    QuestInput(MenuStep.NextPage);
                    return;
                }
            }
            else if(!questAction) Plain(664,675,UseKey+"   Details",15,SteelText,280,TextAnchor.MiddleLeft);
            if(done) Plain(951,675,"Completed",17,water,279,TextAnchor.MiddleRight);
            else
            {
                string label=!pinned?"Pin to visor":game.QuestsHidden?"Show on visor":"Hide from visor";
                var action=new Rect(970,668,260,46);
                if(KitButton(action,(questAction?UseKey+"   ":"")+label,true,questAction || game.Hands.On(action))) PinPreview();
            }
        }

        int resultFrame=-1;
        Quest resultQuest;
        HomeKind resultPlace;
        string resultTitle;
        static readonly Color QuestGreen=new Color(.57f,.94f,.74f).linear;

        int replyFrame=-1;

        string QuestResult(Quest quest,QuestPlan plan)
        {
            replyFrame=Time.frameCount;
            game.DismissPickup(quest);
            bool more=quest==Quest.Lamp && System.Array.Exists(QuestBits.Order,q=>QuestBits.Optional(q) && !game.QuestDone(q));
            return NoticeLine(Completion(plan.Result,more));
        }

        internal static string Completion(string result,bool more) =>
            more?"Lamp ready. More in the quest list.":result;

        void QuestFinished(Quest quest)
        {
            if(quest!=game.QuestPin || game.QuestsHidden || !game.Settings.hud || game.Lost ||
                game.AtTitle || game.Reading || game.QuestsOpen || game.Map.Open || game.Halted || TitleView.Covers) return;
            // Only the display actually painted this frame can claim a result.
            resultQuest=quest;
            resultFrame=Time.frameCount;
            game.QuestResultUntil=0;
        }

        bool QuestVisible(HomeKind machine,out bool done)
        {
            done=game.QuestDone(game.QuestPin);
            if(!game.Settings.hud || game.QuestsHidden || game.Danger!=null || TitleView.Covers) return false;
            if(!done && game.QuestPin==Quest.Nose && game.LookingAtSwift && !game.LineAirLow) return false;
            if(!done) return true;
            if(resultQuest!=game.QuestPin || Event.current.type!=EventType.Repaint) return false;
            if(resultFrame==Time.frameCount)
            {
                resultFrame=-1;
                game.QuestResultUntil=Time.unscaledTime+2;
                resultPlace=machine;
                if(game.sounds) game.sounds.QuestTap();
            }
            return resultPlace==machine && Time.unscaledTime<game.QuestResultUntil;
        }

        // The pack and its machine panel share one plan. Watch discrete changes
        // immediately, leaving travel and aim to the same short refresh as the visor.
        QuestPlan packPlan,windowPlan;
        float refreshWindow;
        (Quest quest,bool done,bool pinned,bool pad,int settings,bool open,Tool tool,int fitting) windowQuest;
        (HomeSite site,bool away,ushort id,ItemStore tray,Furnace oven) windowSources;
        (int pack,int ship,int tray,int site,int blocks,int stock) windowStock;
        (byte furnace,bool starved,bool finished,byte printer,bool ready) windowMachines;

        QuestPlan WindowPlan(Quest quest,HomeSite site=null)
        {
            var kit=game.Pack;
            var key=(quest,game.QuestDone(quest),quest==game.QuestPin && !game.QuestsHidden,
                game.Hands.OnPad,game.Settings.Revision,kit.Open,kit.Function,kit.FittingSlot);
            var sources=game.QuestSources((int)quest,site);
            var stock=(kit.Store.Revision,game.Stores.Revision,sources.tray?.Revision??0,
                sources.site?.Revision??0,sources.site?.Stock??0,game.Home.Ledger.Stock(game.FreightPeer));
            var fire=sources.oven?.State??default;
            var print=game.Goods.State;
            var machines=(fire.Recipe,fire.Starved,fire.Finished,print.Recipe,print.Finished);
            if(windowPlan.Name==null || key!=windowQuest || sources!=windowSources || stock!=windowStock ||
                machines!=windowMachines || Time.unscaledTime>=refreshWindow)
            {
                windowQuest=key;
                windowSources=sources;
                windowStock=stock;
                windowMachines=machines;
                windowPlan=game.BuildQuest((int)quest,sources);
                refreshWindow=Time.unscaledTime+.2f;
            }
            return windowPlan;
        }

        void UpdatePackQuest()
        {
            refreshQuest=0; // Recheck the held item when the pack closes.
            var quest=game.QuestPin;
            if(!game.Settings.hud || game.QuestsHidden || game.QuestDone(quest) ||
                quest is Quest.Room or Quest.Graphite)
            {
                packPlan=default;
                return;
            }
            packPlan=WindowPlan(quest);
        }

        // Same scale and backing as the Builder wheel, in local window coordinates.
        void QuestDiamond(Vector2 at)
        {
            Plate(new Rect(at.x-18,at.y-18,36,36),Graphite,18);
            QuestSign(at.x,at.y,false,1.5f);
        }

        Vector2? TrayTarget(QuestPlan plan)
        {
            if(plan.OvenId==0 || plan.OvenId!=game.Pack.Locker) return null;
            if(plan.Output) return new Vector2(760,350);
            if(plan.Ingredient!=Tool.None) return new Vector2(760,95);
            // Loading starts the furnace automatically. Follow the live batch.
            if(plan.Stage==QuestStage.Melt) return new Vector2(663,601);
            return null;
        }

        void MarkQuestControl(Rect r)
        {
            Plate(r,Brass,5,2);
            QuestDiamond(new Vector2(r.xMax-14,r.y+14));
        }

        bool MachineQuest(HomeKind machine,HomeSite site,Rect box)
        {
            var quest=game.QuestPin;
            bool finish=game.QuestDone(quest);
            bool acceptsResult=machine switch
            {
                HomeKind.Furnace=>quest is Quest.Furnace or Quest.Power or Quest.Steel or Quest.Copper,
                HomeKind.Printer=>quest is Quest.Lamp or Quest.Canister or Quest.Copper,
                _=>false
            };
            if(finish && !acceptsResult || quest is Quest.Iron or Quest.Room) return false;
            if(quest==Quest.Graphite && !game.QuestDone(Quest.Furnace)) return false;
            if(!QuestVisible(machine,out _)) return false;
            var plan=WindowPlan(quest,site);
            // Loading iron or taking bars can send the player away from the furnace.
            // Keep the next step visible in the open tray.
            bool boxOre=machine==HomeKind.Furnace && quest==Quest.Copper && !finish &&
                plan.Gather is Matter.Iron or Matter.Graphite;
            bool furnaceFollowUp=machine==HomeKind.Furnace && game.Pack.Oven!=null &&
                ((game.QuestDone(Quest.Furnace) && quest is Quest.Graphite or Quest.Power) ||
                 (game.QuestDone(Quest.Steel) && quest==Quest.Lamp) ||
                 boxOre || (quest==Quest.Copper && plan.Machine==HomeKind.Printer));
            if(!finish && plan.Machine!=machine && !furnaceFollowUp) return false;
            var target=!finish && machine==HomeKind.Furnace?TrayTarget(plan):null;
            if(target.HasValue && plan.Stage==QuestStage.Melt && game.Pack.Oven.State.Running)
            {
                QuestDiamond(target.Value);
                return true;
            }
            KitCard(box,Lip);
            if(target.HasValue) QuestDiamond(target.Value);
            else QuestSign(box.x+22,box.center.y,finish);
            if(box.height>60)
            {
                string title=plan.Name;
                if(boxOre)
                {
                    string lead=OreLead(plan.Gather);
                    title+="    "+(lead.Length>0?lead:Crafting.Plain(plan.Gather));
                }
                QuestLabel(box.x+44,box.y+3,title,15,finish?water:Brass,box.width-56);
            }
            QuestLines(new Rect(box.x+44,box.y+(box.height>60?29:5),box.width-56,0),
                finish?QuestResult(quest,plan):plan.Current,16,Ivory);
            return true;
        }

        HomeSite crateDraft,markedRoom;
        Vector3 placementPoint;
        float nextPlacement;
        bool placementFound;

        void PlacementMark(float w,float h,float scale)
        {
            if(!CanShowPin() || !Inventory.OnFoot(game) || game.InOrbit || game.Crew.Visiting ||
                game.Map.Guidance(OceanWorld.World)!=null || game.Build.Active && game.Build.Ready) return;
            bool crate=visorQuest==Quest.Room;
            if(crate && visorSite?.Rooms.Count>0) return;
            if(crate && (game.Hull!=ShipType.Swift || !HomeField.Lying(game))) return;
            var room=crate?null:visorSite;
            if(!crate && (room==null || room.Has(HomeKind.Furnace) ||
                game.Home.Of(room) is not { Awake:true } view || !view.Root || view.Rising.Count>0)) return;
            if(markedRoom!=room || Time.unscaledTime>=nextPlacement)
            {
                markedRoom=room;
                nextPlacement=Time.unscaledTime+.3f;
                placementFound=crate?CrateGround(out placementPoint,out _):FurnaceFloor(room,out placementPoint);
            }
            if(!placementFound || game.Prompt.Length>0 && (placementPoint-game.eyes.transform.position).sqrMagnitude<9) return;
            var mark=DrawPin(w,h,scale,placementPoint,crate?Items.Of(Tool.Kit).Name:"Furnace",Brass,top:178);
            placeTags.Add(mark.icon);
            placeTags.Add(mark.caption);
        }

        // Always start at the steps so turning or walking doesn't move the destination.
        internal bool CrateGround(out Vector3 point,out HomeAnchor anchor)
        {
            anchor=default;
            point=default;
            var draft=crateDraft??=new HomeSite();
            draft.Owner=game.FreightPeer;
            var side=game.Hull.Side;
            var edit=new HomeEdit { Peer=draft.Owner, Action=HomeAction.Bundle, Kind=HomeKind.FieldFloor, Key=HomeShape.Origin };
            for(int row=0;row<4;row++)
            for(int i=0;i<7;i++)
            {
                float along=(i%2==0?1:-1)*((i+1)/2)*3;
                var offset=game.Rotation*(side.Sill+side.Out*(9+3*row)+Vector3.forward*along);
                var way=game.Rotation*side.Out;
                draft.Anchor=new HomeAnchor { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius+offset.x,
                    North=System.Math.IEEERemainder(game.SurfaceAngle*OceanWorld.Radius+offset.z,2*System.Math.PI*OceanWorld.Radius),
                    Heading=Mathf.Repeat(Mathf.Round(Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg/5)*5,360) };
                if(!HomeLedger.Relief(draft,edit.Key,game.Home,out _,out float high)) continue;
                draft.Anchor.Level=high+HomeShape.LowLeg+.01f;
                if(!draft.Anchor.Valid || game.Home.Ledger.TestBundle(draft,edit,game.Home,guidance:true)!=HomeRefusal.None ||
                    !game.Home.Ground(draft.Anchor.World,draft.Anchor.East,draft.Anchor.North,out float ground)) continue;
                anchor=draft.Anchor;
                game.Home.Locate(draft,out point,out var turn);
                point+=turn*Vector3.up*(ground-draft.Anchor.Level);
                return true;
            }
            return false;
        }

        bool FurnaceFloor(HomeSite room,out Vector3 point)
        {
            point=default;
            var spot=new HomeFitting { Kind=HomeKind.Furnace, Mount=HomeMount.Floor };
            foreach(ushort cell in room.Cells.Keys)
            {
                var centre=HomeShape.Centre(cell);
                for(int side=0;side<4;side++)
                {
                    float yaw=side*90;
                    var back=Quaternion.Euler(0,yaw,0)*Vector3.back;
                    var p=centre+back*(HomeShape.Cell/2-HomeShape.Bulk(spot.Kind).z-.02f);
                    spot.Set(HomeBuild.Within(room,spot.Kind,p,yaw,p+Vector3.up*.2f),yaw);
                    if(game.Home.Ledger.TestFit(room,spot,game.FreightPeer,game.Home,guidance:true)!=HomeRefusal.None) continue;
                    game.Home.Locate(room,out var at,out var facing);
                    point=at+facing*spot.Position;
                    return true;
                }
            }
            return false;
        }

        QuestPlan visorPlan;
        HomeSite visorSite;
        Quest visorQuest;
        float refreshQuest;
        bool visorPad;
        (Expedition.Station seat,bool flying,bool door,bool cabin,bool cabinAim,bool open,bool outside,HomeSite socket,HomeSite looseCable,HomeSite connect,string ore,Tool tool) questExit;

        Rect questCard;
        // A long binding or an unbroken place name can need more than half
        // the card. Use the same breaks and signs as drawing, once per change.
        (string message,string detail,string route,bool sony) pinContent;
        float pinWidth;

        float QuestPinWidth(string message,string detail,string route)
        {
            var content=(message,detail,route,game.Hands.Sony);
            if(content==pinContent) return pinWidth;
            pinContent=content;
            face.fontSize=13;
            // The shortcut ends 12 px from the edge, after the 190 px title and an 8 px gap.
            pinWidth=Mathf.Max(342,250+Mathf.Ceil(PadSigns.Measure(route,game.Hands.Sony,face)));
            void Fit(string text,int size,bool pin)
            {
                while(WrappedLines(new Rect(0,0,pinWidth-80,0),text,size,Ivory,false,marks:true,pin:pin,requireFit:true)>2*(size+6))
                    pinWidth+=32;
            }
            Fit(message,16,true);
            Fit(detail,14,false);
            return pinWidth;
        }

        static readonly Almanac.Picture buildingCrate=new() { src="building-crate.webp" };

        void DrawQuestPin()
        {
            if(!QuestVisible(HomeKind.None,out bool done)) return;
            // The visor can show both rows. Machine panels and the last quest
            // keep their full result when there is no next card to draw here.
            if(done)
            {
                game.AdvanceQuestPin();
                done=game.QuestPin==resultQuest;
                if(!done) resultTitle=QuestBits.Name(resultQuest)+" complete";
            }
            var quest=game.QuestPin;
            var site=game.Home.Carried??(game.Build.Active?game.Build.WheelSite(game.Build.Kind):null)??game.Home.Here??game.Home.NearestOwn(120);
            bool pad=game.Hands.OnPad;
            var exit=(game.Seat,game.Flying,game.PointingAtDoor,game.CabinExitClosed,game.PointingAtCabinDoor,game.SideHatchOpen,game.Outside,game.ShelterCableInReach,game.LooseCableInReach,game.CableReadyToConnect,game.Pack.ScannedOre,game.Pack.Function);
            if(questExit!=exit || visorPlan.Name==null || quest!=visorQuest || site!=visorSite || visorPad!=pad || Time.unscaledTime>=refreshQuest)
            {
                questExit=exit;
                visorSite=site;
                visorQuest=quest;
                visorPad=pad;
                visorPlan=game.QuestText((int)quest,site);
                furniturePoint=visorPlan.Stage==QuestStage.Place && visorPlan.Machine is HomeKind.Table or HomeKind.Chair or HomeKind.OilTank or HomeKind.Printer && site!=null
                    ?FurniturePoint(site,visorPlan.Machine):null;
                refreshQuest=Time.unscaledTime+.2f;
            }
            var plan=visorPlan;
            if(game.Hands.ToolRing)
            {
                var ore=quest==Quest.Graphite?Matter.Graphite:plan.Gather;
                if(done || ore==Matter.Air || game.Pack.ScannedOre!=Ore.Of(ore).Name) return;
            }
            if(!done && plan.Stage==QuestStage.BrakeNow) game.avionics.BrakePrompt();
            float x=36,y=HelmGauge?137:36;
            using var type=Printed();
            string message=done?QuestResult(quest,plan):plan.Current;
            bool loading=!done && plan.Ingredient!=Tool.None;
            string key=pad?$"{Hands.Sign(game.Settings.Physical(game.Hands.Context,Btn.Down))}  More":QuestShortcut;
            string route=key+(pad?" > Quests":"   Quests");
            string detail=done?"":loading?$"1 lump needed    /    {game.Pack.Store.Holds(plan.Ingredient)} in Pack":plan.Missing;
            string lead=done || quest==Quest.Lamp && plan.Helm?"":OreLead(plan.Gather);
            float width=QuestPinWidth(message,detail,route);
            float height=LayoutVisorRow(visorStep,message,16,width-80,pin:true);
            float range=lead.Length>0?LayoutVisorRow(visorLead,lead,14,width-80):0;
            float below=detail.Length>0?LayoutVisorRow(visorDetail,detail,14,width-80):0;
            bool tick=!done && resultPlace==HomeKind.None && Time.unscaledTime<game.QuestResultUntil;
            float extra=tick?32:0;
            questCard=new Rect(x,y,width,extra+Mathf.Max(110,61+height+range+below));
            VisorCard(questCard,false,false,SteelText,Graphite);
            if(tick)
            {
                QuestSign(x+22,y+21,true,tick:QuestGreen);
                Plain(x+40,y+7,resultTitle,15,QuestGreen,width-52,TextAnchor.MiddleLeft);
                y+=extra;
            }
            bool oreGoal=quest is Quest.Iron or Quest.Graphite;
            if(oreGoal) QuestImage(quest,new Rect(x+6,y+5,32,32),bare:true);
            else QuestSign(x+22,y+22,done);
            LayoutVisorRow(visorTitle,plan.Name,15,190,wrap:false);
            PaintVisorRow(visorTitle,x+40,y+7,done?water:Brass);
            Plain(x+238,y+8,route,13,SteelText,width-250,TextAnchor.MiddleRight);
            Fill(x+14,y+43,width-28,1,CabinLight.Alpha(SteelText,.35f));
            float textX=x+69,textY=y+48;
            var icon=new Rect(x+14,y+54,46,46);
            if(!done && quest==Quest.Room && !plan.Checked(0))
            {
                // Centre the square crop on the orange straps in the freight photo.
                if(game.Book.Texture(buildingCrate) is Texture2D crate)
                    GUI.DrawTextureWithTexCoords(icon,crate,new Rect(.38f,0,(float)crate.height/crate.width,1));
                else KitImage(Tool.Kit,RowIcon(icon));
            }
            else if(oreGoal)
            {
                // The goal stays in the heading even on the way out of Swift.
                // Only the field steps call for a tool. Keep both lines reserved.
                textX=x+14;
                textY+=(questCard.height-extra-61-height-range-below)*.5f;
                icon.x=x+width-60;
                if(done) QuestSign(icon.center.x,icon.center.y,true);
                else if(plan.Checked(0) && plan.Stage!=QuestStage.Stow && game.Pack.Store.Owns(Tool.Mover))
                    KitImage(game.Pack.Store.Owns(Tool.Grip)?Tool.Grip:Tool.Mover,RowIcon(icon));
            }
            else if(loading) KitImage(plan.Ingredient,RowIcon(icon));
            else if(!done && plan.Gather!=Matter.Air) KitImage(Stuff.Item(plan.Gather),RowIcon(icon));
            else if(!done && plan.Stage is QuestStage.Craft or QuestStage.Belt or QuestStage.Select or QuestStage.Place)
                KitImage(ItemStack.Case(plan.Machine),RowIcon(icon));
            else if(!done && plan.Machine==HomeKind.Printer && quest!=Quest.SuitWorkshop)
                KitImage(QuestPrint(quest),RowIcon(icon));
            else QuestImage(quest,icon,bare:true);
            PaintVisorRow(visorStep,textX,textY,Ivory);
            if(range>0) PaintVisorRow(visorLead,textX,textY+height,Ivory);
            if(below>0) PaintVisorRow(visorDetail,textX,textY+height+range,water);
            if(!done && (plan.Machine==HomeKind.PowerPost && plan.Stage is QuestStage.Place or QuestStage.Connect or QuestStage.Stow || plan.OvenId!=0))
                questWorkshop=plan.Stage==QuestStage.Stow?game.Home.Carried:site;
        }

        // Follow owns the destination as soon as there is one. Never look up a seam here.
        void QuestHelm(float w,float h,float scale)
        {
            if(questCard.width==0 || !visorPlan.Helm || game.QuestDone(visorQuest) ||
                game.Hull!=ShipType.Swift || game.InOrbit || game.Crew.Visiting || game.PointingAtHelm ||
                game.Seat is not (Expedition.Station.Walking or Expedition.Station.Berth) ||
                !CanShowPin(allowBunk:true) || game.Map.Guidance(OceanWorld.World)!=null) return;
            HelmMark(w,h,scale);
        }

        void HelmMark(float w,float h,float scale)
        {
            // Centre of the pilot seat back in SwiftPlan, relative to the deck helm.
            var point=game.Hull.Deck.Helm+new Vector3(0,.91f,-.385f);
            string label="Helm";
            // The porch switch faces aft. Open changes at the tap, before the leaf slides clear.
            if(!game.Outside && game.AirRoom!=ShipAir.Room.Cabin && game.Bay.Door.Aperture<1)
            {
                var door=game.Model.Rig.Plan.Door(game.Hull.Air.Leaf(ShipAir.Control.Engineering));
                foreach(var panel in door.panels)
                {
                    if(panel.normal.z>=0) continue;
                    point=panel.position;
                    label="Helm door";
                    game.MarkForUse(point,"door",helm:true);
                    break;
                }
            }
            var mark=DrawPin(w,h,scale,point,label,Brass);
            placeTags.Add(mark.icon);
            placeTags.Add(mark.caption);
        }

        // Keep the next surveyed lamp ore selected for flight, even while a
        // door or seat prompt takes over from the mark on foot.
        bool QuestBoarding(float w,float h,float scale)
        {
            if(questCard.width>0 && (visorQuest==Quest.Ridge && !game.InOrbit || visorQuest==Quest.Nose) &&
                !game.QuestDone(visorQuest) && !game.Crew.Visiting && CanShowPin(allowBunk:true))
            {
                if(visorPlan.Helm) { if(!game.PointingAtHelm) HelmMark(w,h,scale); return true; }
                if(visorQuest==Quest.Nose && visorPlan.Door)
                {
                    if(!game.PointingAtDoor) DoorMark(w,h,scale);
                    return true;
                }
                if(visorPlan.Stage is QuestStage.Nose or QuestStage.Swift)
                {
                    bool drift=visorPlan.Stage==QuestStage.Nose;
                    DrawPin(w,h,scale,drift?game.NoseMark:Expedition.SwiftBow,drift?"Past the nose":"Swift",Brass);
                    return true;
                }
                if(visorPlan.Stage==QuestStage.Ridge && game.RidgeMark() is Vector3 ridge)
                {
                    DrawPin(w,h,scale,ridge,"High ground",Brass);
                    return true;
                }
                if(visorPlan.Stage==QuestStage.LookBack && game.Map.Residence(OceanWorld.World) is Landmark home)
                {
                    var point=PlacePoint(home.Latitude,home.Longitude,game.Seat==Expedition.Station.Helm?0:2);
                    DrawPin(w,h,scale,point,home.Name,Landmark.Tint(PlaceKind.Home),sign:PlaceKind.Home);
                    return true;
                }
            }
            bool bunk=visorQuest==Quest.Iron && game.Seat==Expedition.Station.Berth && !game.Flying &&
                game.Map.Guidance(OceanWorld.World)==null;
            bool orbit=visorQuest==Quest.Orbit;
            if(orbit && questCard.width>0 && game.GuidingOrbit && !visorPlan.Door &&
                game.EngineOn==game.CoastingPath && CanShowPin() &&
                game.systems.Board?.ControlPosition("Engine") is Vector3 engine)
            {
                var mark=DrawPin(w,h,scale,engine,"Engines",Brass);
                placeTags.Add(mark.icon);
                placeTags.Add(mark.caption);
                return true;
            }
            bool board=(game.Outside || visorQuest is Quest.Lamp or Quest.Linger or Quest.SuitWorkshop || orbit) && visorPlan.Helm;
            bool seated=orbit && (game.Seat==Expedition.Station.Berth || visorPlan.Door);
            if(questCard.width==0 || !(visorPlan.Door || bunk || board) || game.QuestDone(visorQuest) ||
                (game.InOrbit && !orbit) || game.Crew.Visiting || game.Hull!=ShipType.Swift ||
                (!bunk && !seated && game.Seat!=Expedition.Station.Walking) || !CanShowPin(allowBunk:true)) return false;
            if(board && !game.Outside)
            {
                if(!game.PointingAtHelm) HelmMark(w,h,scale);
            }
            else if(visorQuest==Quest.Iron && game.CabinExitClosed)
            {
                if(!game.PointingAtCabinDoor) DoorMark(w,h,scale,cabin:true);
            }
            else if(board && !game.InOrbit) SideDoorApproach(w,h,scale);
            else if(!game.PointingAtDoor) DoorMark(w,h,scale);
            return true;
        }

        Vector3? furniturePoint;

        // Suggest a finished floor until the held item has a valid preview.
        Vector3? FurniturePoint(HomeSite site,HomeKind kind)
        {
            bool Clear(Vector3 point)
            {
                var spot=new HomeFitting { Kind=kind, Mount=HomeMount.Floor };
                spot.Set(point,0);
                return game.Home.Ledger.TestFit(site,spot,game.FreightPeer,game.Home,guidance:true)==HomeRefusal.None;
            }
            if(kind==HomeKind.Chair && site.Find(HomeKind.Table,out var table))
            {
                var side=table.Rotation*Vector3.forward;
                if(Clear(table.Position+side)) return table.Position+side;
                if(Clear(table.Position-side)) return table.Position-side;
            }
            foreach(var floor in site.Parts.Values)
            {
                if(floor.Framed || !HomeShape.Legged(floor.Kind)) continue;
                var point=HomeShape.Centre(floor.Key);
                if(Clear(point)) return point;
            }
            return null;
        }

        void SideDoorApproach(float w,float h,float scale)
        {
            var feet=game.transform.position;
            var door=game.steps.HatchBounds;
            if(game.PointingAtDoor) return;
            if(feet.x>=door.min.x && Mathf.Abs(feet.z-door.center.z)<2)
            {
                if(game.steps.Ready && (feet.x>game.steps.RampTip.x+1 ||
                    Mathf.Abs(feet.z-door.center.z)>=door.extents.z))
                {
                    Pin(game.steps.RampTip,"Steps");
                    return;
                }
                if(!game.SideHatchOpen) game.MarkForUse(door.center,"door");
                Pin(door.center,"Side door");
                return;
            }

            // SwiftPlan spans x ±2.37 and z -5.055 to 4.466 in deck metres.
            // Clear the engines before cutting across, then turn for the steps.
            const float lane=3.4f;
            float end=feet.z<-.3f?-5.055f:4.466f;
            if(feet.x>=2.85f || feet.x>=door.min.x && Mathf.Abs(feet.z)<4)
                Pin(new(lane,0,door.center.z),"Around Swift");
            else
            {
                bool across=(feet.z-end)*Mathf.Sign(end)>.55f || feet.x>=0;
                Pin(new(across?lane:-lane,0,end+Mathf.Sign(end)*1.2f),"Around Swift");
            }

            void Pin(Vector3 point,string label)
            {
                var mark=DrawPin(w,h,scale,point,label,Brass);
                placeTags.Add(mark.icon);
                placeTags.Add(mark.caption);
            }
        }

        void PrinterOrFurnitureMark(float w,float h,float scale)
        {
            if(!CanShowPin() || !Inventory.OnFoot(game) || game.Map.Guidance(OceanWorld.World)!=null) return;
            var kind=visorPlan.Machine;
            Vector3 point;
            bool shipPrinter=kind==HomeKind.Printer && visorQuest!=Quest.Vacuum && visorPlan.OvenId==0 && visorPlan.Stage==QuestStage.None;
            if(kind==HomeKind.Printer && visorQuest==Quest.Vacuum)
            {
                if(game.InOrbit || visorSite==null || game.Home.Of(visorSite) is not { Awake:true } home ||
                    !home.Root || !visorSite.Fittings.TryGetValue(visorPlan.PrinterId,out var printer) ||
                    game.AtPrinter(visorSite,printer.Id)) return;
                point=home.Root.TransformPoint(printer.Position+Vector3.up*.9f);
            }
            else if(shipPrinter)
            {
                if(game.Crew.Visiting || game.Hull!=ShipType.Swift || game.AtPrinter() ||
                    !MakerPlaces.Of(game.Hull,out var pose)) return;
                // Keep the mark on the entrance from either side of Swift.
                // Once aboard, the printer itself is the next target.
                if(game.Outside && !game.InOrbit)
                {
                    if(game.PointingAtDoor) return;
                    var door=game.steps.HatchBounds.center;
                    if(!game.SideHatchOpen) game.MarkForUse(door,"door");
                    var entrance=DrawPin(w,h,scale,door,"Side door",Brass);
                    placeTags.Add(entrance.icon);
                    placeTags.Add(entrance.caption);
                    return;
                }
                point=pose.position+pose.rotation*new Vector3(.09f,.28f,.4f);
                if(!game.Outside) game.MarkForUse(point,"printer");
            }
            else
            {
                if(game.InOrbit || !furniturePoint.HasValue ||
                    game.Build.Active && game.Build.Kind==kind && game.Build.Ready ||
                    game.Home.Of(visorSite) is not { Awake:true } view || !view.Root) return;
                point=view.Root.TransformPoint(furniturePoint.Value);
            }
            var mark=DrawPin(w,h,scale,point,shipPrinter?"Printer":HomeShape.Name(kind),Brass);
            placeTags.Add(mark.icon);
            placeTags.Add(mark.caption);
        }

        void DoorMark(float w,float h,float scale,bool cabin=false)
        {
            var point=game.steps.HatchBounds.center;
            if(cabin)
                point=game.Model.Rig.Plan.Door(game.Hull.Air.Leaf(ShipAir.Control.Cargo)).center;
            else if(!game.SideHatchOpen)
            {
                var hatch=game.Model.Rig.Plan.Door(game.Hull.Air.Leaf(ShipAir.Control.Hatch));
                foreach(var panel in hatch.panels)
                    if(visorQuest==Quest.Orbit && game.Outside ? panel.normal.x>0 : panel.normal.x<0) { point=panel.position; break; }
            }
            game.MarkForUse(point,cabin?"cabin door":"door");
            var mark=DrawPin(w,h,scale,point,cabin?"Cabin door":"Door",Brass);
            placeTags.Add(mark.icon);
            placeTags.Add(mark.caption);
        }

        void ExitOrIronMark(float w,float h,float scale)
        {
            if(!game.Outside)
            {
                QuestHelm(w,h,scale);
                return;
            }
            if(game.InOrbit || game.ObservedHull!=ShipType.Swift ||
                !CanShowPin() || game.Seat!=Expedition.Station.Walking) return;
            Vector3 point;
            var face=game.Cutter.Mining;
            if(visorPlan.Gather==Matter.Iron)
            {
                // After a flight Swift may be parked away from the original landing.
                if(face.Aimed && face.Ore==Matter.Iron) point=face.Point;
                else if(!VisibleIron(game.eyes.transform.position,out point) && !StarterRock(out point,returning:true)) return;
            }
            else if(game.Map.Guidance(OceanWorld.World)!=null || face.Aimed && face.Ore==Matter.Iron ||
                !StarterRock(out point)) return;
            var mark=DrawPin(w,h,scale,point,"Iron",Landmark.Tint(PlaceKind.Ore),sign:PlaceKind.Ore);
            placeTags.Add(mark.icon);
            placeTags.Add(mark.caption);
        }

        void BoxMark(float w,float h,float scale)
        {
            if(!CanShowPin() || !Inventory.OnFoot(game) || game.Crew.Visiting ||
                game.Manifest[visorPlan.Slot] is not { Kind:FreightKind.Ore } box || game.AimingAtFreight(box.Slot)) return;
            Vector3 point;
            if(box.Stage==FreightStage.Slung && game.Hull.Slings is { } bay)
                point=new(bay.Side*bay.Flank,bay.Rim,bay.Row(box.Bed/ShipPlan.Slings.Abreast));
            else if(box.Stage==FreightStage.Ground && box.Spot.Locate(game,out var pose)) point=pose.position;
            else if(box.Stage==FreightStage.Secured) point=box.Rest;
            else return;
            var mark=DrawPin(w,h,scale,point,Shipment.OreBox,Brass);
            placeTags.Add(mark.icon);
            placeTags.Add(mark.caption);
        }

        Pool seenSeep;

        void OilMark(float w,float h,float scale)
        {
            if(visorPlan.Oil==OilTarget.None || !Inventory.OnFoot(game) || !CanShowPin() || game.InOrbit ||
                game.Crew.Visiting || game.Map.Guidance(OceanWorld.World)!=null) return;
            Vector3 point;
            string label;
            if(visorPlan.Oil==OilTarget.Seep)
            {
                if(!game.Outside || game.Cutter.FillingOil || !KnownSeep(out point)) return;
                label="Seep";
            }
            else if(visorPlan.Oil==OilTarget.Pump)
            {
                if(!game.Outside || !game.Drill.Portable.Plugged || !game.Drill.Portable.Site.Locate(game,out var pump)) return;
                point=pump.position;
                label="Oil pump";
            }
            else
            {
                if(game.PointingAtTank || visorSite==null || !visorSite.Find(HomeKind.OilTank,out var tank) ||
                    game.Home.Of(visorSite) is not { Awake:true } view || !view.Root) return;
                point=view.Root.TransformPoint(tank.Inlet);
                label="Inlet";
            }
            var mark=DrawPin(w,h,scale,point,label,Brass);
            placeTags.Add(mark.icon);
            placeTags.Add(mark.caption);
        }

        // A bed can exist before the pilot has seen it. Remember only a returned
        // scan or a clear view of the wet surface, without adding a map destination.
        bool KnownSeep(out Vector3 point)
        {
            point=default;
            var observer=game.weather.GroundObserver;
            var bed=game.Drill.Vent(OceanWorld.World,game.Latitude*OceanWorld.Radius+observer.x,
                game.SurfaceAngle*OceanWorld.Radius+observer.y);
            if(!bed.Seep) return false;
            var vent=game.Drill.Seep(OceanWorld.World,bed.East,bed.North);
            if(vent.z<=0) return false;
            double east=bed.East+vent.x,north=bed.North+vent.y;
            if(!OceanWorld.TryFloor(east,north,out float ground)) return false;
            point=Quaternion.Inverse(game.Rotation)*SurfaceOffset(game,east,north,ground);
            if(seenSeep.Key==bed.Key) return true;
            var sweep=game.avionics.Minerals;
            if(sweep.Active)
                for(int i=0;i<sweep.Count;i++)
                    if(sweep[i].Pool.Key==bed.Key) { seenSeep=bed; return true; }
            var eye=game.eyes.transform.position;
            var screen=game.eyes.WorldToViewportPoint(point);
            if(screen.z<=0 || screen.x<0 || screen.x>1 || screen.y<0 || screen.y>1 ||
                (point-eye).sqrMagnitude>40*40 ||
                Physics.Linecast(eye,point+Vector3.up*.05f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            seenSeep=bed;
            return true;
        }

        (double east,double north,ulong terrain,double hostEast,double hostNorth) ironSite;
        Strata.LandingOres nearby;
        Vector3? exposedIron;
        float nextIronLook;
        Vector3? ironApproach;
        float nextApproachLook;
        Collider firstRock;
        Vector3 firstFace;
        float nextLook;

        const float IronReach=15;
        const float ApproachReach=40;
        bool VisibleIron(Vector3 bed,out Vector3 point)
        {
            var eye=game.eyes.transform.position;
            if(Time.unscaledTime>=nextIronLook)
            {
                nextIronLook=Time.unscaledTime+.25f;
                exposedIron=game.weather.Islands.VisibleIron(eye,bed,IronReach,out var face,game.Cutter)?face:null;
            }
            point=exposedIron.GetValueOrDefault();
            return exposedIron.HasValue;
        }

        // Look from the foot of the steps. QuestRun.Rust follows this same mark.
        // Only the first visible surface counts. Never query a buried seam or another landing.
        internal bool StarterRock(out Vector3 point,bool returning=false)
        {
            point=default;
            var site=LandingSite.ForDeck(game.Crew);
            if(!site.Valid || game.Hovering) return false;
            // Regional marks have world coordinates. The old step rays depend on Swift's original pose.
            bool regional=Strata.Regional(site.World);
            int radius=returning && regional?120:1;
            if(System.Math.Abs(game.Latitude*OceanWorld.Radius-site.East)>radius ||
                System.Math.Abs(game.SurfaceAngle*OceanWorld.Radius-site.North)>radius) return false;
            if(regional)
            {
                var host=LandingSite.Host;
                var key=(site.East,site.North,OceanWorld.GroundKey(site.World),host.East,host.North);
                if(ironSite!=key)
                {
                    ironSite=key;
                    nextIronLook=nextApproachLook=0;
                    nearby=Strata.AroundLanding(site.East,site.North,true);
                    // Only the host's starting clearing is chosen for its ore.
                    if(nearby.Iron>150 && host.Valid && (site.East!=host.East || site.North!=host.North))
                        nearby=Strata.AroundLanding(host.East,host.North,true);
                }
                if(nearby.Iron>150) return false;
                point=PlacePoint(nearby.Rust.Latitude,nearby.Rust.Longitude,1);
                var eyePosition=game.eyes.transform.position;
                float distanceSquared=(eyePosition-point).sqrMagnitude;
                if(distanceSquared<=IronReach*IronReach && VisibleIron(point,out var face)) point=face;
                else if(game.Cutter.TryOrePin(point,Crafting.Plain(Matter.Iron),out var seam)) point=seam;
                else if(distanceSquared<=ApproachReach*ApproachReach)
                {
                    if(Time.unscaledTime>=nextApproachLook)
                    {
                        nextApproachLook=Time.unscaledTime+.25f;
                        ironApproach=game.weather.Islands.IronApproach(eyePosition,point,ApproachReach,game.Cutter,out var rock)?rock:null;
                    }
                    if(ironApproach.HasValue) point=ironApproach.Value;
                }
                return true;
            }
            if(site.Finds.Length==0) return false;
            if(firstRock)
            {
                point=firstRock.transform.TransformPoint(firstFace);
                return true;
            }
            if(Time.unscaledTime<nextLook) return false;
            nextLook=Time.unscaledTime+1;
            var foot=game.ObservedHull.Side.Sill+game.ObservedHull.Side.Out*4.1f;
            var offset=game.Rotation*foot;
            float ground=OceanWorld.Height(site.East+offset.x,site.North+offset.z);
            var eye=foot+Vector3.up*(ground-game.Local.Position.y+1.6f-offset.y);
            for(int pitch=22;pitch>=-2;pitch-=4)
            for(int yaw=175;yaw>=5;yaw-=5)
            {
                var ray=Quaternion.Euler(pitch,yaw,0)*Vector3.forward;
                if(!Physics.Raycast(eye,ray,out var hit,40,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    !GroundStream.Iron(hit)) continue;
                firstRock=hit.collider;
                point=hit.point;
                firstFace=firstRock.transform.InverseTransformPoint(point);
                return true;
            }
            return false;
        }

        HomeSite questWorkshop;
        Vector3? postGround;
        float nextGround;
        HomeSite groundSite;

        // Suggest open ground out from the socket until the post has a valid preview.
        Vector3? PostPlace(HomeField.View view)
        {
            if(game.Flying || game.Crew.Visiting || !game.Model) return null;
            var port=game.Hull.Port;
            var build=game.Build;
            if(build.Active && build.Kind==HomeKind.PowerPost && build.Ready && build.WheelSite(build.Kind)==view.Site)
            {
                var preview=view.Root.TransformPoint(build.Spot.Position);
                return Vector3.Distance(view.Root.TransformPoint(HomeField.Outlet(build.Spot)),port.Contact)<=HomeCable.Length?preview:null;
            }
            if(groundSite==view.Site && Time.unscaledTime<nextGround) return postGround;
            groundSite=view.Site;
            nextGround=Time.unscaledTime+.5f;
            postGround=null;
            var spot=new HomeFitting { Kind=HomeKind.PowerPost, Mount=HomeMount.Ground };
            for(int d=4;d<=12;d+=2)
            {
                var p=view.Root.InverseTransformPoint(port.Contact+port.Facing*Vector3.forward*d);
                view.Site.Plan(p,out double east,out double north);
                if(!game.Home.Ground(OceanWorld.World,east,north,out float height) || height<.25f) continue;
                p.y=height-view.Site.Anchor.Level;
                spot.Set(p,0);
                if(view.Site.Lead(spot.Position,out _)>HomeShape.Reach ||
                    game.Home.Standing(view.Site,spot)!=HomeRefusal.None) continue;
                postGround=view.Root.TransformPoint(spot.Position);
                break;
            }
            return postGround;
        }

        bool FurnaceEntrance(HomeField.View view,Vector3 furnace,out Vector3 at,out string name,out ushort key)
        {
            at=default;
            name=null;
            key=0;
            if(game.Home.Here==view.Site || view.Site.RoomAt(furnace+Vector3.up*.35f) is not HomeShape.Room room) return false;
            var eye=view.Root.InverseTransformPoint(game.eyes.transform.position);
            float nearest=float.PositiveInfinity;
            foreach(var door in view.Doors)
            {
                if(door.Fitting!=0 || !(door.Inner==room.Id && door.Outer==HomeAir.Outdoors ||
                    door.Outer==room.Id && door.Inner==HomeAir.Outdoors)) continue;
                var local=door.Pose.inverse.MultiplyPoint3x4(eye);
                if(local.sqrMagnitude>=nearest) continue;
                nearest=local.sqrMagnitude;
                key=door.Key;
                var target=Vector3.up*1.05f;
                name=HomeShape.Name(view.Site.Parts[door.Key].Kind);
                // A door projected through the back wall looks like an entrance there.
                // Walk around the nearer edge of the folding shelter first.
                float inward=door.Inner==room.Id?1:-1;
                if(room.Cells.Count==1 && local.z*inward>0)
                {
                    const float half=HomeShape.Cell*.5f;
                    target.x=Mathf.Sign(local.x)*(half+.65f);
                    bool behind=Mathf.Abs(local.x)<half+.3f && local.z*inward>=HomeShape.Cell;
                    target.z=inward*(behind?HomeShape.Cell+.65f:-.65f);
                    name="Door around corner";
                }
                at=view.Root.TransformPoint(door.Pose.MultiplyPoint3x4(target));
            }
            return name!=null;
        }

        void WorkshopMark(HomeSite site,float w,float h,float scale)
        {
            // The carried cable leads back to its reel even while following Swift.
            bool stow=game.Home.Carried==site && (visorPlan.Stage==QuestStage.Stow ||
                visorPlan.Stage==QuestStage.Connect && game.Home.HighPort(site));
            if(!Inventory.OnFoot(game) || !CanShowPin() || game.InOrbit ||
                !stow && game.Map.Guidance(OceanWorld.World)!=null ||
                game.Home.Of(site) is not { Awake:true } view || !view.Root) return;
            Vector3 at;
            string name,use=null;
            ushort fitting=0;
            bool droppedCable=false,entrance=false;
            if(visorPlan.OvenId!=0)
            {
                ushort id=visorPlan.OvenId;
                if(!site.Fittings.TryGetValue(id,out var oven)) return;
                if(oven.Kind!=HomeKind.Furnace)
                {
                    var point=view.Root.TransformPoint(oven.Position);
                    var pin=DrawPin(w,h,scale,point,HomeShape.Name(oven.Kind),Brass);
                    placeTags.Add(pin.icon);
                    placeTags.Add(pin.caption);
                    return;
                }
                if(game.AtFurnace(out var aimed,out var fit) && aimed==view && fit.Id==id) return;
                entrance=FurnaceEntrance(view,oven.Position,out at,out name,out fitting);
                // The mark at the corner only leads around it.
                use=!entrance?"furnace":name=="Door around corner"?null:"door";
                if(!entrance)
                {
                    fitting=id;
                    at=view.Root.TransformPoint(oven.Position+oven.Rotation*(visorPlan.Output?MakerFurnace.Outlet:MakerFurnace.Inlet));
                    name=visorPlan.Output?"Bars out":"Furnace";
                }
            }
            else if(!site.CableOutlet(out var post))
            {
                if(PostPlace(view) is not Vector3 ground) return;
                at=ground;
                name="Power post";
            }
            else
            {
                fitting=post.Id;
                if(!stow && !HomeField.Cold(site) || game.PointingAtCable(site,post,stow)) return;
                if(game.Home.Carried==site && !stow) return; // CableMark owns the ship end.
                if(!stow && (site.Cable.Lies || site.Cable.Carrier>=0))
                {
                    if(!game.Home.End(site,out var plug,out _,out _)) return;
                    at=view.Root.TransformPoint(plug);
                    droppedCable=site.Cable.Lies;
                    if(droppedCable) use="power cable";
                    name=droppedCable?"Power cable":game.Crew?.Pilot(site.Cable.Carrier)?.Name??"Crewmate";
                }
                else if(site.Cable.Plugged)
                {
                    at=view.Root.TransformPoint(post.Position+post.Rotation*new Vector3(0,.98f,.055f));
                    name="Power post lever";
                    use="power post lever";
                }
                else
                {
                    // Aim at the socket itself. Outlet is the far end of the fitted plug.
                    at=view.Root.TransformPoint(stow && post.Kind==HomeKind.FieldDoor?
                        HomeField.DoorPort(post).Contact:HomeField.Outlet(post));
                    name=post.Kind==HomeKind.FieldDoor?"Shelter socket":"Power post";
                    use=post.Kind==HomeKind.FieldDoor?"shelter socket":"power post";
                }
            }
            if(use!=null) game.MarkForUse(at,use,view,fitting);
            var mark=DrawPin(w,h,scale,at,name,Brass,top:178,keepLabel:stow || droppedCable || entrance);
            placeTags.Add(mark.icon);
            placeTags.Add(mark.caption);
        }
    }
}
