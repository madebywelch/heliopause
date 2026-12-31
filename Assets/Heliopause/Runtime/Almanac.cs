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
        internal sealed class Picture { public string src,alt; }
        internal sealed class Section { public string heading,text; public Picture picture; }
        internal sealed class Entry
        {
            public string id,kind,name,summary,action;
            public Picture hero;
            public string[] names=Array.Empty<string>(),links=Array.Empty<string>();
            public string[][] facts=Array.Empty<string[]>();
            public Section[] sections=Array.Empty<Section>();
            internal string Search;
            internal Entry[] Related;
        }

        readonly List<Entry> entries=new(),results=new();
        readonly Stack<(Entry page,int row,float scroll)> history=new();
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
                    index.Add(e.id,e);
                    e.Search=string.Join(" ",new[]{e.name,e.kind,e.summary,e.action}.Concat(e.names)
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
                    e.Related=e.links.Where(index.ContainsKey).Select(id=>index[id]).ToArray();
                entries.AddRange(index.Values.OrderBy(e=>e.kind).ThenBy(e=>e.name));
                if(root["build"] is JValue { Value: string build } &&
                    !string.IsNullOrWhiteSpace(build) && build!=Instruments.BuildNumber)
                    buildNote="From build "+build+".";
                Filter("");
                if(Count>0) Texture(results[0].hero);
            }
            catch(Exception ex) when(ex is JsonException or ArgumentException or OverflowException or InvalidCastException)
            {
                Debug.LogWarning("Cannot read the Almanac. "+ex.Message);
            }
        }

        internal void Filter(string input)
        {
            StopAsk();
            Answer=null;
            suggestions=Array.Empty<string>();
            choice=-1;
            askSelected=false;
            query=input;
            results.Clear();
            var words=input.Split(' ',StringSplitOptions.RemoveEmptyEntries);
            bool Matches(string text) => words.All(w=>text.Contains(w,StringComparison.OrdinalIgnoreCase));

            int Rank(Entry e)
            {
                if(Matches(e.name)) return 0;
                if(e.names.Any(alias=>alias!=null && Matches(alias))) return 1;
                return 2;
            }

            // Stable ordering keeps kind and name order within each group.
            if(words.Length==0) results.AddRange(entries);
            else results.AddRange(entries.Where(e=>Matches(e.Search)).OrderBy(Rank));
            row=0;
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
            Named(kind==HomeKind.Charger?"Robot charger":HomeShape.Name(kind)) ?? (kind==HomeKind.Printer ? Named("Printer") : null);

        readonly Dictionary<Tool,Entry> itemPages=new();

        internal Entry Item(Tool item)
        {
            if(itemPages.TryGetValue(item,out var page)) return page;
            ref readonly var info=ref Items.Of(item);
            bool stock=item==Tool.Kit, ore=Stuff.IsOre(item);
            string name=stock?"Building stock":info.Name;
            page=Named(name) ?? Named(info.Name);
            if(page==null)
            {
                var related=stock ? new[]{"Soil press","Folding shelter","First home"} :
                    ore || Stuff.IsMaterial(item) ? new[]{"Furnace","Ores","Printer"} : new[]{"Printer","Multi-tool"};
                page=new Entry {
                    id="item-"+(int)item,name=name,kind=ore || stock || Stuff.IsMaterial(item)?"Material":"Item",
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
            if(next==null || next==Page) return;
            Visit(next,row);
        }

        internal void Visit(int i) => Visit(Page==null ? results[i] : Page.Related[i],i);

        void Visit(Entry next,int i)
        {
            StopAsk();
            history.Push((Page,i,scroll));
            Page=next;
            row=0;
            scroll=0;
        }

        internal void Back()
        {
            if(history.Count>0) (Page,row,scroll)=history.Pop();
            else Close();
        }

        const string Letters="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789- ?";
        const int Columns=8, Visible=9;
        int letter,first;
        bool keys;
        float limit;
        GUIStyle face;
        readonly Dictionary<string,Texture2D> pictures=new();
        static float Scale => Mathf.Min(Screen.width/1280f,Screen.height/800f);
        static Vector2 Origin => new Vector2(Screen.width/Scale-1080,Screen.height/Scale-696)*.5f;
        static readonly Rect AskBox=new(780,20,112,42);
        static readonly Rect Return=new(912,20,140,42);
        static Rect KeyBox(int i) => new(26+i%Columns*38,170+i/Columns*40,36,38);
        static Rect Row(int i) => new(26,156+i*54,304,50);

        internal void Close()
        {
            if(Open) Hands.Ignore(Type);
            StopAsk();
            Open=keys=askSelected=false;
            turns.Clear();
            if(Answer!=null) Filter("");
        }

        void Type(char c)
        {
            if(Page==null && !char.IsControl(c) && !Hands.Command && query.Length<300) Filter(Answer==null?query+c:c.ToString());
        }

        internal void Input(Hands k)
        {
            if(!Open)
            {
                Open=true;
                Hands.Listen(Type);
                return;
            }
            if(k.Down(Act.Almanac)) { Close(); return; }
            var step=k.Step();
            var point=new Vector2(k.Point.x,Screen.height-k.Point.y)/Scale-Origin;
            bool click=!k.OnPad && k.Down(Act.Click);
            if(step==Step.Back || click && Return.Contains(point))
            {
                if(keys) keys=false;
                else Back();
                return;
            }
            if(entries.Count==0) return;
            if(Page==null)
            {
                PollAnswer();
                if(Online && click && AskBox.Contains(point)) { Ask(); return; }
                if(step==Step.NextPage) { keys=!keys; askSelected=false; choice=-1; }
                if((step==Step.LastPage || k.Down(Act.Erase)) && query.Length>0) Filter(query[..^1]);
                if(keys)
                {
                    int delta=step switch { Step.Up=>-Columns,Step.Down=>Columns,Step.Less=>-1,Step.More=>1,_=>0 };
                    letter=Mathf.Clamp(letter+delta,0,Letters.Length-1);
                    if(step==Step.Use) Type(Letters[letter]);
                    if(click) for(int i=0;i<Letters.Length;i++) if(KeyBox(i).Contains(point)) Type(Letters[i]);
                    return;
                }
                if(click) for(int i=0;i<suggestions.Length;i++)
                    if(NextBox(i).Contains(point)) { query=suggestions[i]; Ask(); return; }
                if(askSelected && suggestions.Length>0 && (step==Step.Up || step==Step.Down))
                {
                    choice=Mathf.Clamp(choice+(step==Step.Down?1:-1),-1,suggestions.Length-1);
                    return;
                }
                if(Online && step==Step.More && !Waiting && !string.IsNullOrWhiteSpace(query)) askSelected=true;
                if(step is Step.Less or Step.Up or Step.Down || click) askSelected=false;
                if(!askSelected) choice=-1;
                if(askSelected && step==Step.Use)
                {
                    if(choice>=0) query=suggestions[choice];
                    Ask();
                    return;
                }
            }
            int count=Page?.Related.Length??Count;
            int move=step==Step.Down?1:step==Step.Up?-1:0;
            if(Page!=null)
            {
                float shift=step==Step.NextPage?480:step==Step.LastPage?-480:move*60;
                scroll=Mathf.Clamp(scroll+shift-k.Wheel*52-k.Borrow().y*Time.unscaledDeltaTime*630,0,limit);
                move=step==Step.More?1:step==Step.Less?-1:0;
            }
            else if(k.Wheel!=0) move=k.Wheel>0?-1:1;
            if(count==0) return;
            row=Mathf.Clamp(row+move,0,count-1);
            if(step==Step.Use) Visit(row);
            else if(click)
                for(int i=0;i<Visible && first+i<count;i++)
                    if(Row(i).Contains(point)) { Visit(first+i); break; }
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
            float height=wrap ? face.CalcHeight(new GUIContent(message),width) : size+9;
            GUI.Label(new Rect(x,y,width,height),message,face);
            return y+height;
        }

        Texture2D Texture(Picture p)
        {
            if(string.IsNullOrEmpty(p?.src) || p.src.Contains('\0')) return null;
            string name=Path.GetFileNameWithoutExtension(p.src);
            if(string.IsNullOrEmpty(name)) return null;
            if(!pictures.TryGetValue(name,out var texture))
                pictures[name]=texture=Resources.Load<Texture2D>("AlmanacPictures/"+name);
            return texture;
        }

        // Graphics.DrawTexture ignores the GUI group's edges, so the crop also cuts at top 0 and at this height.
        void Photo(Picture p,Rect box,float height)
        {
            if(p==null) return;
            var texture=Texture(p);
            if(!texture) { Text(box.x,box.y,box.width,p.alt,16,Rain,true); return; }
            float top=Mathf.Max(0,box.y), bottom=Mathf.Min(height,box.yMax);
            if(bottom<=top) return;
            float across=box.width/box.height*texture.height/texture.width;
            float wide=Mathf.Min(1,across), tall=wide/across;
            var part=new Rect((1-wide)*.5f,(1-tall)*.5f+(box.yMax-bottom)/box.height*tall,wide,(bottom-top)/box.height*tall);
            // The interface's own material applies gamma a second time and makes the picture pale.
            Graphics.DrawTexture(new Rect(box.x,top,box.width,bottom-top),texture,part,0,0,0,0);
        }

        internal void Draw(Hands k)
        {
            if(Event.current.type!=EventType.Repaint || Scale<=0) return;
            face??=new GUIStyle(GUI.skin.label){richText=false,padding=new RectOffset(),clipping=TextClipping.Clip};
            GUI.depth=-12;
            GUI.matrix=Matrix4x4.Scale(new Vector3(Scale,Scale,1));
            GUI.BeginGroup(new Rect(Origin,new Vector2(1080,696)));
            Fill(new Rect(0,0,1080,696),Overlay);
            Text(26,20,320,"Almanac",31,Porcelain);
            if(buildNote!=null) Text(26,60,190,buildNote,15,Rain);
            Fill(Return,Return.Contains(Event.current.mousePosition)?Focus:Raised);
            Text(935,29,112,keys?"Done":Page!=null?"Back":"Close",18,Cabin);
            if(entries.Count==0) Text(26,100,980,"Almanac unavailable.",20,Rain);
            else
            {
                Fill(new Rect(352,84,1,540),Rule);
                Fill(new Rect(26,638,1026,1),Rule);
                if(Page==null)
                {
                    Fill(new Rect(224,20,544,42),Recess);
                    string input=query.Length==0?(Online?"Search or type a question":"Search"):query;
                    face.fontSize=18;
                    face.alignment=TextAnchor.UpperRight;
                    if(face.CalcSize(new GUIContent(input)).x<=516) face.alignment=TextAnchor.UpperLeft;
                    Text(238,29,516,input,18,query.Length==0?Rain:Porcelain);
                    face.alignment=TextAnchor.UpperLeft;
                    if(Online)
                    {
                        Fill(AskBox,askSelected && choice<0 || !k.OnPad && AskBox.Contains(Event.current.mousePosition)?Focus:Raised);
                        if(askSelected && choice<0) Fill(new Rect(780,60,112,2),Cabin);
                        Text(802,29,90,Waiting?"Asking...":"Ask",18,Waiting || string.IsNullOrWhiteSpace(query)?Rain:Cabin);
                        Text(224,63,828,"Questions without an answer are kept without your name, so that we can add what is missing.",16,Porcelain);
                    }
                    Text(26,96,304,Count==1?"1 entry":Count+" entries",20,Sounding);
                }
                else
                {
                    Text(26,96,300,"Related entries",20,Sounding);
                    Text(376,30,520,Page.kind+"    /    "+Page.name,20,Sounding);
                }
                if(keys)
                {
                    for(int i=0;i<Letters.Length;i++)
                    {
                        var box=KeyBox(i);
                        Fill(box,i==letter?Focus:Raised);
                        Text(box.x+10,box.y+6,26,Letters[i]==' '?"_":Letters[i].ToString(),17,i==letter?Cabin:Porcelain);
                    }
                }
                else
                {
                    int count=Page?.Related.Length??Count;
                    first=Mathf.Clamp(row-Visible/2,0,Math.Max(0,count-Visible));
                    for(int i=first;i<Math.Min(count,first+Visible);i++)
                    {
                        var e=Page==null?results[i]:Page.Related[i];
                        var box=Row(i-first);
                        if(i==row || !k.OnPad && box.Contains(Event.current.mousePosition)) Fill(box,i==row?Selected:Raised);
                        if(i==row) Fill(new Rect(box.x,box.y,3,box.height),Sounding);
                        Text(40,box.y+11,182,e.name,19,i==row?Sounding:Porcelain);
                        Text(230,box.y+14,98,e.kind,15,Rain);
                    }
                }
                if(Page!=null) Article(Page);
                else if(Answer!=null)
                {
                    face.wordWrap=true;
                    face.fontSize=20;
                    var content=new GUIContent(Answer);
                    while(face.fontSize>14 && face.CalcHeight(content,676)>530-46*suggestions.Length) face.fontSize--;
                    float bottom=Text(376,90,676,Answer,face.fontSize,Porcelain,true)+24;
                    nextTop=bottom-10;
                    for(int i=0;i<suggestions.Length;i++)
                    {
                        var box=NextBox(i);
                        bool focus=choice==i || !k.OnPad && box.Contains(Event.current.mousePosition);
                        Fill(box,focus?Focus:Raised);
                        Text(390,box.y+7,650,suggestions[i],18,focus?Cabin:Porcelain);
                        bottom+=46;
                    }
                    if(Count>0 && bottom<540)
                    {
                        var entry=results[row];
                        Text(376,bottom,676,entry.name,22,Sounding);
                        if(bottom<470) Photo(entry.hero,new Rect(376,bottom+42,676,580-bottom),696);
                    }
                }
                else if(Count==0) Text(376,96,600,"No matching entries",22,Rain);
                else
                {
                    var e=results[row];
                    Photo(e.hero,new Rect(376,84,676,330),696);
                    Text(376,434,660,e.name,32,Porcelain);
                    float y=Text(376,488,666,e.summary,20,Porcelain,true);
                    Text(376,y+16,666,e.action,18,Sounding,true);
                }
                string hint=k.OnPad ? keys ? $"{Hands.Sign(Btn.Cross)}  Type      {Hands.Sign(Btn.L1)}  Erase      {Hands.Sign(Btn.R1)}  Done" :
                    Page==null && askSelected && suggestions.Length>0 ? $"{Hands.Sign(Btn.Down)}  Choose question      {Hands.Sign(Btn.Cross)}  Ask      {Hands.Sign(Btn.Left)}  Entries" :
                    Page==null && askSelected ? $"{Hands.Sign(Btn.Cross)}  Ask online      {Hands.Sign(Btn.Left)}  Entries" :
                    Page==null ? (Online?$"{Hands.Sign(Btn.Right)}  Ask      ":"")+$"{Hands.Sign(Btn.Cross)}  Read      {Hands.Sign(Btn.R1)}  Search      {Hands.Sign(Btn.Circle)}  Close" :
                    $"{Hands.Sign(Btn.RS)}  Scroll      {Hands.Sign(Btn.Left)} {Hands.Sign(Btn.Right)}  Related      {Hands.Sign(Btn.Cross)}  Read      {Hands.Sign(Btn.Circle)}  Back" :
                    keys?"Arrows   Choose      Enter   Type      Backspace   Erase      Tab   Done":
                    Page==null && askSelected && suggestions.Length>0?"Up / Down   Choose question       Enter   Ask       Left   Entries":
                    Page==null && askSelected?"Enter   Ask online       Left   Entries":
                    Page==null?(Online?"Right   Ask       ":"")+"Up / Down   Choose       Enter   Read       Backspace   Erase       F1   Close":
                    "Up / Down   Scroll       Left / Right   Related       Enter   Read       Esc   Back       F1   Close";
                face.fontSize=16;
                face.wordWrap=false;
                face.normal.textColor=Rain;
                PadSigns.Write(new Rect(26,648,1026,34),k.OnPad?hint:KeyMap.Tell(hint),k.Sony,Rain,face);
            }
            GUI.EndGroup();
        }

        void Article(Entry e)
        {
            const float height=540,width=652;
            GUI.BeginGroup(new Rect(376,84,width,height));
            float y=-scroll;
            void Show(Picture p)
            {
                if(p==null) return;
                if(y<height && y+300>0) Photo(p,new Rect(0,y,width,300),height);
                y+=320;
            }
            Show(e.hero);
            y=Text(0,y,width,e.summary,21,Porcelain,true)+12;
            y=Text(0,y,width,e.action,18,Sounding,true)+22;
            foreach(var f in e.facts)
            {
                Fill(new Rect(0,y,width,1),Rule);
                y=Mathf.Max(Text(0,y+7,310,f[0],16,Rain,true),
                    Text(330,y+7,320,string.Join(" ",f,1,f.Length-1),16,Porcelain,true))+7;
            }
            foreach(var s in e.sections)
            {
                y=Text(0,y+26,width,s.heading,24,Sounding,true)+10;
                y=Text(0,y,width,s.text,18,Porcelain,true)+18;
                Show(s.picture);
            }
            GUI.EndGroup();
            limit=Mathf.Max(0,y+scroll-height);
            if(limit<=0) return;
            float thumb=height*height/(height+limit);
            Fill(new Rect(1048,84,4,height),Rule);
            Fill(new Rect(1048,84+(height-thumb)*scroll/limit,4,thumb),Sounding);
        }
    }
}
