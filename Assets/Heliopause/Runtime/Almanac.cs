using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static Heliopause.CabinLight;
using Tool=Heliopause.Inventory.Tool;
using Step=Heliopause.Instruments.MenuStep;

namespace Heliopause
{
    internal sealed partial class Almanac
    {
        static readonly string keyboardHint=$"{KeyMap.Arrows}   Choose       {KeyMap.Cap("Backspace")}   Erase       {KeyMap.Cap("Tab")}   Done";
        internal sealed class Picture
        {
            public string src,alt,large;
            // Catalogue paths never change. Only extract the resource name on first use.
            string resource;
            internal string Resource => resource??=Path.GetFileNameWithoutExtension(src);
        }
        internal sealed class Figures { public string[] columns; public string[][] rows; }
        internal sealed class Section { public string id,heading,text; public Picture picture; public Figures table; }
        internal sealed class Entry
        {
            public string id,kind,name,summary,action;
            public Picture hero;
            public string[] names=Array.Empty<string>(),links=Array.Empty<string>();
            public string[][] facts=Array.Empty<string[]>();
            public Section[] sections=Array.Empty<Section>();
            internal string Label => kind=="World" ? (id=="rime" ? "Moon" : "Planet") : kind;
            internal string Search,buildLine;
            internal Matter ore;
            internal Entry[] Related;
        }

        readonly List<Entry> entries=new(),results=new();
        // Replaced on each query, so history can retain the original targets.
        Dictionary<Entry,int> sectionHits;
        sealed class Search
        {
            internal string Query,Answer;
            internal Entry[] Results;
            internal Dictionary<Entry,int> Sections;
            internal Conversation Talk;
        }
        internal Entry Page { get; private set; }
        internal int Count => results.Count;
        internal bool Open { get; private set; }
        readonly string buildNote;
        string query="";
        int row;
        float scroll;

        internal Almanac(string json,System.Net.Http.HttpClient client=null)
        {
            this.client=client;
            if(string.IsNullOrWhiteSpace(json)) return;
            try
            {
                var root=JObject.Parse(json);
                if(root["format"]?.Type!=JTokenType.Integer || (int)root["format"]!=1 || root["entries"] is not JArray array) return;
                var index=new Dictionary<string,Entry>();
                foreach(var token in array)
                {
                    var e=token.ToObject<Entry>();
                    if(e==null || string.IsNullOrWhiteSpace(e.id) || string.IsNullOrWhiteSpace(e.name) ||
                        string.IsNullOrWhiteSpace(e.kind) || e.summary==null || e.names==null || e.links==null ||
                        e.links.Any(x=>x==null) || e.facts==null || e.facts.Any(f=>f==null || f.Length<2) ||
                        e.sections==null || e.sections.Any(s=>s?.heading==null || s.text==null)) return;
                    if(FlightSettings.Windows)
                        foreach(var section in e.sections) section.text=KeyMap.WindowsHint(section.text);
                    index.Add(e.id,e);
                    e.Search=string.Join(" ",new[]{e.name,e.kind,e.Label,e.summary,e.action}.Concat(e.names)
                        .Concat(e.facts.SelectMany(f=>f)).Concat(e.sections.Select(s=>s.heading)));
                }
                // The field guide covers printing within Furnace. Give it its own
                // destination in game until the guide supplies a dedicated page.
                var furnace=index.Values.FirstOrDefault(e=>e.name=="Furnace");
                if(furnace!=null && !index.Values.Any(e=>e.name is "Printer" or "Large printer"))
                    index.TryAdd("printer",new Entry {
                        id="printer",kind="Machine",name="Printer",
                        summary="A printer turns bars into tools and equipment.",
                        action="Choose a recipe to see the materials it needs. Select Print, then Take when the job finishes.",
                        sections=furnace.sections.Where(s=>s.heading.Contains("print",StringComparison.OrdinalIgnoreCase)).ToArray(),
                        links=new[]{furnace.id},Search="Printer Large printer Machine"
                    });
                foreach(var e in index.Values)
                {
                    BuildRequirements(e);
                    e.Related=e.links.Where(index.ContainsKey).Select(id=>index[id]).ToArray();
                }
                entries.AddRange(index.Values.OrderBy(e=>e.kind).ThenBy(e=>e.name));
                if(root["build"] is JValue { Value: string build } &&
                    !string.IsNullOrWhiteSpace(build) && build!=Instruments.BuildNumber)
                    buildNote="From build "+build+".";
                Filter("");
                Catalogue();
                PrepareLinks();
            }
            catch(Exception ex) when(ex is JsonException or ArgumentException or OverflowException or InvalidCastException)
            {
                Debug.LogWarning("Cannot read the Almanac. "+ex.Message);
            }
        }

        // Lift the material cost and draw out of the facts table for both previews and articles.
        static void BuildRequirements(Entry e)
        {
            var kind=e.name switch
            {
                "Soil press"=>HomeKind.Press, "Furnace"=>HomeKind.Furnace,
                "Air unit"=>HomeKind.AirUnit, "Home panel"=>HomeKind.Panel,
                "Printer" or "Large printer"=>HomeKind.Printer, _=>HomeKind.None
            };
            if(kind==HomeKind.None) return;
            var cost=HomeWheel.Price(kind);
            string materials=$"{cost.Blocks} blocks";
            if(cost.Steel>0) materials+=$" + {cost.Steel} steel";
            if(cost.Glass>0) materials+=$" + {cost.Glass} glass";
            if(cost.Wire>0) materials+=$" + {cost.Wire} wire";
            e.buildLine=materials+$" ({cost.Kg} kg)     "+HomeWheel.DrawCost(kind);
            e.Search+=" "+e.buildLine;
            e.facts=e.facts.Where(f=>f[0] is not ("Materials" or "Cost" or "Full draw" or "Maximum draw" or "Filling" or "Draw")).ToArray();
        }

        internal void Filter(string input)
        {
            StopAsk();
            Answer=null;
            talk=null;
            if(input!=query) forward.Clear();
            linkFocus=-1;
            query=input;
            Match(input,includeSections:true);
        }

        void Match(string input,bool includeSections=false)
        {
            results.Clear();
            sectionHits=null;
            var words=input.Split(' ',StringSplitOptions.RemoveEmptyEntries);
            bool Matches(string text)
            {
                foreach(var word in words)
                    if(!text.Contains(word,StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            }

            int Rank(Entry e)
            {
                if(Matches(e.name)) return 0;
                if(e.names.Any(alias=>alias!=null && Matches(alias))) return 1;
                return 2;
            }

            // Stable ordering keeps kind and name order within each group.
            if(words.Length==0) results.AddRange(entries);
            else
            {
                var primary=new List<Entry>();
                foreach(var e in entries)
                {
                    if(Matches(e.Search)) primary.Add(e);
                    else if(includeSections)
                    {
                        int section=Array.FindIndex(e.sections,s=>Matches(s.text));
                        if(section<0) continue;
                        (sectionHits??=new())[e]=section;
                        results.Add(e);
                    }
                }
                results.InsertRange(0,primary.OrderBy(Rank));
            }
            first=row=0;
            scroll=0;
        }

        Entry lastScan;

        internal Entry Named(string name)
        {
            if(name!=null)
                foreach(var e in entries)
                    if(string.Equals(e.name,name,StringComparison.OrdinalIgnoreCase)) return e;
            return null;
        }

        // Only a name actually displayed on the scanner can lead to a living thing.
        internal void Remember(HandheldScanner scan)
        {
            if(scan.Name!=null) lastScan=Scan(scan);
        }

        internal Entry Scan(HandheldScanner scan)
        {
            if(scan.Name==null) return null;
            if(scan.Assay.HasValue && Named("Ores") is {sections:{Length:>0}})
                for(int i=0;i<Stuff.Ores;i++)
                {
                    var item=(Tool)(Stuff.FirstOre+i);
                    if(Items.Known(item) && Items.Of(item).Name==scan.Name) return Item(item);
                }
            return Named(scan.Name) ?? (scan.Assay.HasValue ? Named("Ores") :
                scan.Plant.HasValue ? Named(OceanWorld.World switch {
                    0=>"Plants of Vesper",2=>"Plants of Lumen",_=>null }) : null);
        }

        internal Entry Machine(HomeKind kind) => HomeShape.Fabric(kind) ? Named("Folding shelter") :
            Named(kind switch {
                HomeKind.Charger=>"Robot charger", HomeKind.Pad=>"Landing pad", _=>HomeShape.Name(kind)
            }) ?? (kind==HomeKind.Printer ? Named("Printer") : null);

        readonly Dictionary<Tool,Entry> itemPages=new();

        internal Entry Item(Tool item)
        {
            if(itemPages.TryGetValue(item,out var page)) return page;
            ref readonly var info=ref Items.Of(item);
            bool stock=item==Tool.Kit, ore=Stuff.IsOre(item);
            string name=ore?Ore.Of(Stuff.Ore(item)).FullName:info.Name;
            page=Named(name) ?? Named(info.Name);
            if(page==null)
            {
                var related=stock ? new[]{"Soil press","Folding shelter","First home"} :
                    ore || Stuff.IsMaterial(item) ? new[]{"Furnace","Ores","Printer"} : new[]{"Printer","Multi-tool"};
                page=new Entry {
                    id="item-"+(int)item,name=ore?Crafting.Plain(Stuff.Ore(item)):name,ore=Stuff.Ore(item),kind=ore || stock || Stuff.IsMaterial(item)?"Material":"Item",
                    summary=info.Purpose,action=Items.Detail(item),
                    facts=new[]{new[]{"Unit weight",info.Kg>=1?$"{info.Kg:0.##} kg":$"{info.Kg*1000:0.##} g"}},
                    Related=related.Select(Named).Where(e=>e!=null).ToArray()
                };
                if(stock && Named("Soil press") is Entry press)
                    page.sections=new[]{new Section {heading=press.name,text=press.summary+" "+press.action}};
                if(ore && Named("Ores") is Entry ores)
                    page.sections=ores.sections.Select(s=>new Section {heading=s.heading,
                        text=string.Join("\n",s.text.Split('\n').Where(line=>line.Contains(name,StringComparison.OrdinalIgnoreCase)))})
                        .Where(s=>s.text.Length>0).ToArray();
            }
            return itemPages[item]=page;
        }

        internal void Follow(Entry sight)
        {
            var next=sight??lastScan;
            lastScan=null;
            context=next;
            if(next==null || next==Page) return;
            Visit(next,row);
        }

        internal void Visit(int i)
        {
            if(Page!=null) { Visit(Page.Related[i],i); return; }
            var entry=results[i];
            var hits=sectionHits;
            Visit(entry,i);
            if(hits!=null && hits.TryGetValue(entry,out int section))
            {
                row=SectionStart+section;
                if(laidOut==Page) Choose(row);
                else jumpAfterLayout=true;
            }
        }

        void Visit(Entry next,int i)
        {
            row=i;
            Depart();
            Page=lastRead=next;
        }

        const string Letters="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789- ?";
        const int Columns=8, Visible=8, Width=1240, Height=740;
        int letter,first;
        Vector2 lastPointer;
        bool keys,clickHeld;
        float limit;
        GUIStyle face;
        // CalcSize and CalcHeight consume their arguments synchronously.
        readonly GUIContent measureText=new();
        GUIContent MeasureText(string text)
        {
            measureText.text=text;
            return measureText;
        }
        readonly Dictionary<string,Texture2D> pictures=new();
        static float Scale => Instruments.WindowScale;
        static Vector2 Origin => new Vector2(Screen.width/Scale-Width,Instruments.WindowHeight/Scale-Height)*.5f;
        static readonly Rect AskBox=new(1088,22,126,42);
        static readonly Rect SearchBox=new(236,22,840,42);
        static readonly Rect Exit=new(26,678,184,42);
        static readonly Rect Return=new(222,678,148,42);
        static readonly Rect ReadBox=new(1024,678,190,42);
        static Rect KeyBox(int i) => new(26+i%Columns*54,182+i/Columns*54,50,48);
        static Rect Row(int i) => new(26,178+i*56,428,50);

        void StartSearch()
        {
            if(searching || Talking) return;
            Depart();
            searching=true;
        }

        internal void Close()
        {
            if(Open) Hands.Ignore(Type);
            StopAsk();
            ClosePicture();
            Open=keys=false;
            turns.Clear();
            context=null;
            if(talk!=null || history.Any(h=>h.Search?.Talk!=null) || forward.Any(h=>h.Search?.Talk!=null))
            {
                history.Clear();
                forward.Clear();
                shelf=null;
                searching=false;
                Page=null;
                Filter("");
            }
        }

        void Type(char c)
        {
            if(enlarged!=null || char.IsControl(c) || Hands.Command) return;
            StartSearch();
            if(Talking)
            {
                if(!Waiting && talk.Draft.Length<300) talk.Draft+=c;
            }
            else if(query.Length<300) Filter(query+c);
        }

        internal void Input(Hands k,Tool held=Tool.None,bool firstHour=false)
        {
            if(!Open)
            {
                if(context==null && held!=Tool.None) context=Item(held);
                Highlights();
                if(firstHour && gettingStarted!=null && lastRead==null && Browsing && shelf==null)
                    Visit(gettingStarted,highlights.FindIndex(t=>t.book==gettingStarted));
                clickHeld=false;
                Open=true;
                lastPointer=k.Point;
                Hands.Listen(Type);
                return;
            }
            if(k.Down(Act.Almanac)) { Close(); return; }
            var step=k.Step();
            var point=new Vector2(k.Point.x,Screen.height-k.Point.y)/Scale-Origin;
            // Never carry a press through to the card underneath on the next page.
            bool click=!k.OnPad && !clickHeld && k.Down(Act.Click);
            clickHeld=!k.OnPad && k.Held(Act.Click);
            if(enlarged!=null)
            {
                if(click || step is Step.Back or Step.Use) ClosePicture();
                return;
            }
            if(click && Exit.Contains(point)) { Close(); return; }
            if(Talking && InputTalk(k,step,point,click)) return;
            if(step==Step.Back || click && Return.Contains(point) && (keys || history.Count>0))
            {
                if(keys) keys=false;
                else Back();
                return;
            }
            if(entries.Count==0) return;
            if(Online && !Talking && (click && AskBox.Contains(point) || k.AskPressed ||
                searching && !keys && step==Step.More))
            {
                StartTalk();
                return;
            }
            if(step==Step.NextPage && (k.OnPad || Page==null) || click && SearchBox.Contains(point)) StartSearch();
            if(click && ReadBox.Contains(point)) { step=Step.Use; click=false; }
            if(!Talking && JourneyInput(k,step,point,click)) return;
            if(Page==null)
            {
                if(step==Step.NextPage) keys=!keys;
                if(step==Step.LastPage || k.Down(Act.Erase))
                {
                    if(Talking) { if(talk.Draft.Length>0) talk.Draft=talk.Draft[..^1]; }
                    else if(query.Length>0) Filter(query[..^1]);
                }
                if(keys)
                {
                    int delta=step switch { Step.Up=>-Columns,Step.Down=>Columns,Step.Less=>-1,Step.More=>1,_=>0 };
                    letter=Mathf.Clamp(letter+delta,0,Letters.Length-1);
                    if(step==Step.Use) Type(Letters[letter]);
                    if(click) for(int i=0;i<Letters.Length;i++) if(KeyBox(i).Contains(point)) Type(Letters[i]);
                    return;
                }
                if(Talking) return;
            }
            int count=Page!=null?ArticleCount:Count;
            int move=step==Step.Down?1:step==Step.Up?-1:0;
            if(Page!=null)
            {
                if(ArticleInput(k,step,point,click)) return;
                bool overList=!k.OnPad && point.x<474 && k.Wheel!=0;
                float shift=step==Step.NextPage?480:step==Step.LastPage?-480:move*60;
                scroll=Mathf.Clamp(scroll+shift-(overList?0:k.Wheel*52)-k.Borrow().y*Time.unscaledDeltaTime*630,0,limit);
                if(linkFocus>=0 && linkFocus<links.Count && (links[linkFocus].box.yMax<scroll ||
                    links[linkFocus].box.y>scroll+ReadingArea.height)) linkFocus=-1;
                move=overList?(k.Wheel>0?-1:1):0;
                if(move!=0) linkFocus=-1;
            }
            else if(k.Wheel!=0) move=k.Wheel>0?-1:1;
            if(count==0) return;
            row=Mathf.Clamp(row+move,0,count-1);
            if(!k.OnPad && move==0 && k.Point!=lastPointer)
                for(int i=0;i<Visible && first+i<count;i++)
                    if(Row(i).Contains(point)) { row=first+i; linkFocus=-1; break; }
            lastPointer=k.Point;
            first=Mathf.Clamp(first,Math.Max(0,row-Visible+1),row);
            if(step==Step.Use) Choose(row);
            else if(click)
                for(int i=0;i<Visible && first+i<count;i++)
                    if(Row(i).Contains(point)) { Choose(first+i); break; }
        }

        static void Fill(Rect r,Color color)
        {
            GUI.color=color;
            GUI.DrawTexture(r,Texture2D.whiteTexture);
            GUI.color=Color.white;
        }

        float Text(float x,float y,float width,string message,int size,Color color,bool wrap=false)
        {
            face.fontSize=size;
            face.wordWrap=wrap;
            face.normal.textColor=color;
            float height=wrap ? face.CalcHeight(MeasureText(message),width) : size+9;
            GUI.Label(new Rect(x,y,width,height),message,face);
            return y+height;
        }

        int loading;
        internal Texture2D Texture(Picture p)
        {
            if(string.IsNullOrEmpty(p?.src) || p.src.Contains('\0')) return null;
            string name=p.Resource;
            if(string.IsNullOrEmpty(name)) return null;
            if(!pictures.TryGetValue(name,out var texture) && loading<3)
            {
                pictures.Add(name,null);
                loading++;
                var request=Resources.LoadAsync<Texture2D>("AlmanacPictures/"+name);
                request.completed+=_=>{
                    pictures[name]=request.asset as Texture2D;
                    loading--;
                };
            }
            return texture;
        }

        Texture2D largeTexture;
        bool largePending,largeTried;

        void ClosePicture()
        {
            enlarged=null;
            largeTried=false;
            if(largeTexture) Resources.UnloadAsset(largeTexture);
            largeTexture=null;
        }

        Texture2D EnlargedTexture()
        {
            if(largeTexture) return largeTexture;
            var photo=enlarged;
            var preview=Texture(photo);
            // Let a previous request finish before starting another, even after a quick reopen.
            if(largePending || largeTried || loading>=3) return preview;
            largeTried=true;
            if(string.IsNullOrEmpty(photo.large) || photo.large.Contains('\0')) return preview;
            string name=Path.GetFileNameWithoutExtension(photo.large);
            if(string.IsNullOrEmpty(name) || string.Equals(name,photo.Resource,
                StringComparison.OrdinalIgnoreCase)) return preview;

            largePending=true;
            loading++;
            var request=Resources.LoadAsync<Texture2D>("AlmanacPictures/"+name);
            request.completed+=_=>{
                loading--;
                largePending=false;
                var texture=request.asset as Texture2D;
                if(enlarged==photo) largeTexture=texture;
                else if(texture) Resources.UnloadAsset(texture);
            };
            return preview;
        }

        // Graphics.DrawTexture ignores the GUI group's edges, so the crop also cuts at top 0 and at this height.
        void Photo(Picture p,Rect box,float height)
        {
            if(p==null) return;
            var texture=Texture(p);
            if(!texture) return;
            float top=Mathf.Max(0,box.y), bottom=Mathf.Min(height,box.yMax);
            if(bottom<=top) return;
            float across=box.width/box.height*texture.height/texture.width;
            float wide=Mathf.Min(1,across), tall=wide/across;
            var part=new Rect((1-wide)*.5f,(1-tall)*.5f+(box.yMax-bottom)/box.height*tall,wide,(bottom-top)/box.height*tall);
            // The interface's own material applies gamma a second time and makes the picture pale.
            Graphics.DrawTexture(new Rect(box.x,top,box.width,bottom-top),texture,part,0,0,0,0);
        }

        internal void Draw(Expedition game)
        {
            if(Event.current.type!=EventType.Repaint || Scale<=0) return;
            var k=game.Hands;
            reader=game;
            face??=new GUIStyle(GUI.skin.label){richText=false,padding=new RectOffset(),clipping=TextClipping.Clip};
            GUI.depth=-12;
            GUI.matrix=Matrix4x4.Scale(new Vector3(Scale,Scale,1));
            GUI.BeginGroup(new Rect(Origin,new Vector2(Width,Height)));
            Instruments.KitFrame(new Rect(0,0,Width,Height));
            bool Over(Rect r) => !k.OnPad && r.Contains(Event.current.mousePosition);
            string Sign(Btn b) => Hands.Sign(game.Settings.Physical(Ctx.Menu,b)).ToString();
            void Label(Rect box,string label,Color ink,int size=17)
            {
                face.wordWrap=false;
                face.fontSize=size;
                face.alignment=TextAnchor.MiddleCenter;
                face.normal.textColor=ink;
                while(face.fontSize>13 && PadSigns.Measure(label,k.Sony,face)>box.width-12) face.fontSize--;
                PadSigns.Write(box,label,k.Sony,ink,face);
                face.alignment=TextAnchor.UpperLeft;
            }
            void Button(Rect box,string label,bool primary=false,bool focus=false)
            {
                var ink=Instruments.KitButtonFace(box,Over(box)||focus,primary);
                Label(box,label,ink);
            }

            if(enlarged!=null)
            {
                var texture=EnlargedTexture();
                if(texture)
                {
                    float scale=Mathf.Min(1188f/texture.width,628f/texture.height);
                    float w=texture.width*scale,h=texture.height*scale;
                    Graphics.DrawTexture(new Rect((Width-w)/2,24+(628-h)/2,w,h),texture);
                }
                Button(Exit,(k.OnPad?Sign(Btn.Circle):KeyMap.Cap("Escape"))+"   Back");
                Text(232,668,976,enlarged.alt,17,Porcelain,true);
                GUI.EndGroup();
                return;
            }
            Text(26,19,205,"Almanac",29,Porcelain);
            if(buildNote!=null) Text(26,57,202,buildNote,14,Rain);
            Fill(new Rect(26,86,1188,1),Rule);
            Fill(new Rect(26,658,1188,1),Rule);
            Button(Exit,(k.OnPad?"Hold "+Sign(Btn.Touch):Hands.AlmanacCloseCap)+"   Close");
            if(keys || history.Count>0) Button(Return,(k.OnPad?Sign(Btn.Circle):KeyMap.Cap("Escape"))+(Waiting?"   Cancel":keys?"   Done":"   Back"));
            bool ahead=!Waiting && !keys && forward.Count>0;
            if(ahead) Button(Ahead,(k.OnPad?Sign(Btn.L1)+"   ":$"{KeyMap.Cap("LeftShift")} {KeyMap.Cap("Tab")}   ")+"Forward");
            if(entries.Count==0) Text(26,112,980,"Almanac unavailable.",20,Rain);
            else
            {
                Fill(SearchBox,Over(SearchBox)?Focus:Recess);
                string field=Talking?talk.Draft:query;
                bool empty=Page!=null || field.Length==0;
                string input=!empty?field:Waiting?"Ask the Almanac":k.OnPad?Sign(Btn.R1)+"   Keyboard":
                    Talking?"Type a question and press Enter":"Type to search";
                if(empty && k.OnPad) Label(SearchBox,input,Rain);
                else
                {
                    face.fontSize=18;
                    if(face.CalcSize(MeasureText(input)).x>812) face.alignment=TextAnchor.UpperRight;
                    Text(250,30,812,input,18,empty?Rain:Porcelain);
                    face.alignment=TextAnchor.UpperLeft;
                }
                if(Online)
                {
                    string shortcut=k.OnPad?Sign(Btn.Triangle):Hands.AskCap;
                    Button(AskBox,Waiting?"Cancel":Talking?"Ask":shortcut+"   Ask",!Waiting);
                    Text(236,65,970,"Questions without an answer are kept without your name, so that we can add what is missing.",14,Rain);
                }
                bool live=!game.AtTitle && !game.Lost && (!game.Halted || game.Crew.Active);
                if(live)
                {
                    Text(26,97,260,"The world goes on",15,Rain);

                }
                if(Talking)
                {
                    DrawTalk(k,Sign,Label,Button);
                    GUI.EndGroup();
                    return;
                }
                if(!keys && Answer==null) Trail(live?474:26);
                else crumbs.Clear();
                int count=Browsing?BrowseCount:Page!=null?ArticleCount:Count;
                if(Browsing) Browse();
                else
                {
                    Fill(new Rect(474,138,1,498),Rule);
                    Text(26,136,290,keys?"Keyboard":Page==null?"Entries":"On this page",20,Porcelain);
                    if(!keys) Label(new Rect(326,133,128,32),count==0?"0":$"{row+1} / {count}",Sounding,16);
                    if(keys)
                    {
                        for(int i=0;i<Letters.Length;i++)
                            Button(KeyBox(i),Letters[i]==' '?"_":Letters[i].ToString(),i==letter);
                    }
                    else
                    {
                        first=Mathf.Clamp(first,Math.Max(0,row-Visible+1),Math.Min(row,Math.Max(0,count-Visible)));
                        for(int i=first;i<Math.Min(count,first+Visible);i++)
                        {
                            if(Page!=null && i<ContentsCount)
                            {
                                ContentsRow(i);
                                continue;
                            }
                            var e=Page==null?results[i]:Page.Related[i-ContentsCount];
                            var box=Row(i-first);
                            Instruments.KitRow(box,i==row && linkFocus<0,i==row && linkFocus<0);
                            var icon=new Rect(box.x+12,box.y+6,38,38);
                            if(Texture(e.hero)) Photo(e.hero,icon,Height);
                            Text(box.x+62,box.y+12,254,e.name,17,i==row && linkFocus<0?Cabin:Porcelain);
                            Text(box.x+320,box.y+14,102,e.Label,15,Rain);
                        }
                    }
                    if(Page!=null)
                    {
                        Article(Page);
                        if(jumpAfterLayout)
                        {
                            jumpAfterLayout=false;
                            Choose(row);
                        }
                    }
                    else if(Count==0) Text(500,140,704,"No matching entries",22,Rain);
                    else
                    {
                        var e=results[row];
                        float y=140;
                        if(e.hero!=null)
                        {
                            Photo(e.hero,new Rect(500,y,704,280),Height);
                            y+=300;
                        }
                        y=Text(500,y,704,e.name,27,Porcelain)+10;
                        if(sectionHits!=null && sectionHits.TryGetValue(e,out int section))
                            Text(500,y,704,e.sections[section].heading,22,Sounding,true);
                        else
                        {
                            if(e.buildLine!=null) y=Text(500,y,704,e.buildLine,18,Cabin,true)+8;
                            y=Text(500,y,704,e.summary,18,Porcelain,true);
                            Text(500,y+12,704,e.action,17,Sounding,true);
                        }
                    }
                }
                string hint=Browsing ? (k.OnPad?$"{Sign(Btn.Up)} {Sign(Btn.Down)} {Sign(Btn.Left)} {Sign(Btn.Right)}   Choose       {Sign(Btn.R1)}   Search":$"{KeyMap.Arrows}   Choose       Type to search") :
                    k.OnPad ? keys ? $"{Sign(Btn.L1)}   Erase       {Sign(Btn.R1)}   Done" :
                    Page!=null ? $"{Hands.Sign(Btn.RS)}   Scroll       {Sign(Btn.Left)} {Sign(Btn.Right)}   Choose       {Sign(Btn.R1)}   Search" :
                    $"{Sign(Btn.R1)}   Keyboard"+(Online?$"       {Sign(Btn.Right)}   Ask":"") :
                    keys?keyboardHint:
                    Page!=null?$"{KeyMap.VerticalArrows}   Scroll       {KeyMap.HorizontalArrows}   Choose":
                    $"{KeyMap.VerticalArrows}   Choose       {KeyMap.Cap("Backspace")}   Erase"+(Online?$"       {KeyMap.Cap("RightArrow")}   Ask":"");
                Label(ahead?new Rect(558,678,456,42):new Rect(378,678,634,42),hint,Rain,16);
                if(keys || count>0 || Page!=null && links.Count>0)
                    Button(ReadBox,(k.OnPad?Sign(Btn.Cross):KeyMap.Cap("Enter"))+(keys?"   Type":Browsing && shelf==null && row>=highlights.Count?"   Browse":Page!=null?"   "+ArticleAction:"   Read"),true);
            }
            GUI.EndGroup();
        }

        void Article(Entry e)
        {
            float height=ReadingArea.height,width=ReadingArea.width;
            GUI.BeginGroup(ReadingArea);
            float y=-scroll;
            void Show(Picture p)
            {
                if(p==null) return;
                if(measuring) links.Add((new Rect(0,y+scroll,width,300),null,false,p));
                if(y<height && y+300>0) Photo(p,new Rect(0,y,width,300),height);
                y+=320;
            }
            BeginLinks(e);
            Show(e.hero);
            if(e.buildLine!=null) y=Text(0,y,width,e.buildLine,18,Cabin,true)+10;
            y=LinkedText(0,y,width,e.summary,21,Porcelain,true)+12;
            y=LinkedText(0,y,width,e.action,18,Sounding,true)+22;
            if(measuring) LayoutTables(e);
            y=Table(facts,y);
            for(int i=0;i<e.sections.Length;i++)
            {
                var s=e.sections[i];
                y+=26;
                if(measuring) anchors[i]=y+scroll;
                // Keep the first layout for jumps and links. A section outside
                // the viewport needs neither text measurement nor drawing.
                else if(y>=height || anchors[i+1]<=scroll)
                {
                    y=anchors[i+1]-scroll-26;
                    continue;
                }
                y=LinkedText(0,y,width,s.heading,24,Sounding,true)+10;
                y=(tables[i]!=null?Table(tables[i],y,s.id=="all-ores"):LinkedText(0,y,width,s.text,18,Porcelain,true))+18;
                Show(s.picture);
            }
            if(measuring) anchors[^1]=y+scroll+26;
            RelatedCards(e,ref y);
            DrawLinks();
            GUI.EndGroup();
            limit=Mathf.Max(0,y+scroll-height);
            if(limit<=0) return;
            float thumb=height*height/(height+limit);
            Fill(new Rect(1210,148,4,height),Rule);
            Fill(new Rect(1210,148+(height-thumb)*scroll/limit,4,thumb),Sounding);
        }
    }
}
