using System;
using System.Collections.Generic;
using UnityEngine;
using Kind=Heliopause.WeatherDebug.Kind;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class WeatherDebug
    {
        internal const int ShipCount=5;
        internal static ShipType Choice(int i) => Journey.ShipChoice(i);

        internal const int SupplyKg=10000, MostKg=100000;
        internal static void Deliver(Expedition game)
        {
            var ledger=game.Home.Ledger;
            ledger.Provision(game.FreightPeer,Mathf.Min(MostKg,ledger.Stock(game.FreightPeer)+SupplyKg));
        }

        public bool Open { get; private set; }
        internal bool Aiming { get; private set; }
        internal enum Kind { Ships, Animals, Plants, Items, Parts, Weather }
        internal sealed class Entry
        {
            internal Kind Group;
            internal int Id;
            internal string Name,Detail;
            internal Almanac.Picture Photo;
            internal Vector3 Size;
        }

        internal const int Rows=6;
        internal readonly List<Entry> Results=new();
        readonly List<Entry> all=new();
        internal Kind Tab;
        internal int First,Index;
        internal string Query="",Message;
        internal bool Keyboard;
        internal Entry Current => Results.Count==0?null:Results[Index];
        internal bool Browsable(Expedition game) => !game.AtTitle && !game.Lost && !game.Route.Active &&
            (!game.InOrbit || game.TestFlight);

        internal void Show(Expedition game)
        {
            game.Hands.StopWork();
            game.CrewPointer(true);
            Hands.Listen(Type);
            Open=true;
            confirmation=null;
            if(Aiming)
            {
                Aiming=false;
                Message=null;
                return;
            }
            all.Clear();
            void Add(Kind group,int id,string name,string detail=null,Vector3 size=default)
            {
                var page=group is Kind.Ships or Kind.Animals?game.Book?.Named(name):null;
                var picture=page?.hero;
                if(group==Kind.Plants && game.Book?.Named("Plants of Vesper") is { } flora)
                {
                    var section=Array.Find(flora.sections,s=>s.heading.Contains(name,StringComparison.OrdinalIgnoreCase));
                    picture=section?.picture??flora.hero;
                    if(section?.text is string text)
                    {
                        int end=text.IndexOf(". ",StringComparison.Ordinal);
                        detail=end<0?text:text[..(end+1)];
                    }
                }
                all.Add(new Entry { Group=group, Id=id, Name=name, Detail=detail??page?.summary,
                    Size=size,Photo=picture });
            }
            for(int i=0;i<ShipCount;i++)
            {
                var ship=Choice(i);
                Add(Kind.Ships,i,ship.Name,ship.Role,ship.Size);
            }
            foreach(int species in FaunaField.AnimalChoices)
                Add(Kind.Animals,species,FaunaField.AnimalName(species),null,FaunaField.AnimalSize(species));
            foreach(int species in FloraField.PlantChoices)
                Add(Kind.Plants,species,FloraField.PlantName(species),null,FloraField.PlantSize(species));
            for(int i=1;i<Stuff.Range;i++)
            {
                if((Tool)i==Tool.Fitting || !Items.Known((Tool)i)) continue;
                ref readonly var info=ref Items.Of((Tool)i);
                Add(Kind.Items,i,info.Name,info.Purpose);
            }
            foreach(var page in HomeWheel.Pages)
                foreach(var kind in page.parts)
                    if(kind!=HomeKind.None) Add(Kind.Parts,(int)kind,HomeWheel.Name(kind),page.name);
            bool cold=game.weather.Snow is { } snow && snow.Air.Celsius<.8f;
            Add(Kind.Weather,10,"Building stock","Add 10,000 blocks aboard, up to 100,000.");
            for(int i=0;i<3;i++) Add(Kind.Weather,11+i,"Walk · "+(WalkStyle)i,"Change your walking style.");
            for(int i=0;i<Count;i++)
                Add(Kind.Weather,i,Instruments.WeatherName((WeatherPreset)i,cold),i==0?"Return to the local forecast.":"Change the weather around you.");
            Select(Tab);
        }

        internal void Select(Kind tab)
        {
            Tab=tab;
            Search("");
        }

        void Type(char c)
        {
            if(Open && !Hands.Command && !char.IsControl(c) && Query.Length<36) Search(Query+c);
        }

        internal void Search(string text)
        {
            Query=text;
            Results.Clear();
            foreach(var row in all)
                if(text.Length==0 ? row.Group==Tab : row.Name.Contains(text,StringComparison.OrdinalIgnoreCase))
                    Results.Add(row);
            Index=First=0;
            Message=null;
        }

        internal void Page(int step)
        {
            int next=First+step*Rows;
            if(next<0 || next>=Results.Count) return;
            Index=First=next;
            Message=null;
        }

        internal void Close(Expedition game)
        {
            if(!Open && !Aiming) return;
            if(Open) { Hands.Ignore(Type); game.CrewPointer(false); }
            Open=Aiming=Keyboard=false;
            confirmation=null;
            game.Hands.StopWork();
        }

        internal string Block(Expedition game,Entry row)
        {
            if(FollowsHost(game)) return "Only the host can place things or change the world.";
            if(game.TestFlight) return "Return to your flight first.";
            if(row.Group==Kind.Plants && OceanWorld.World!=0) return "Grows only on Vesper.";
            if(row.Group==Kind.Items) return game.Pack.Store.Fits((Tool)row.Id)>0?null:"No room in your pack.";
            if(row.Group==Kind.Weather)
                return row.Id==10 && game.Home.Ledger.Stock(game.FreightPeer)>=MostKg?"Building stock is full.":null;
            if(!game.Outside || !Inventory.OnFoot(game) || game.InOrbit) return "Step outside on foot to place this.";
            if(!game.Pack.CanDraw(game)) return "Free your hands to place this.";
            if(row.Group==Kind.Parts && game.BeltTool(Tool.Builder)<0)
                return "Put a Builder on your belt.";
            return null;
        }

        internal void Choose(Expedition game)
        {
            var row=Current;
            if(row==null || (Message=Block(game,row))!=null) return;
            switch(row.Group)
            {
                case Kind.Items:
                    var item=(Tool)row.Id;
                    var stack=Stuff.IsOre(item)?Stuff.Lump(Stuff.Ore(item),1):ItemStack.Of(item);
                    Message=game.Pack.Store.Add(stack,Inventory.BeltSize)?row.Name+" added to pack.":"No room in your pack.";
                    break;
                case Kind.Weather:
                    if(row.Id==10) Deliver(game);
                    else if(row.Id>=11) game.Feet.Style=(WalkStyle)(row.Id-11);
                    else if(!Set(game,(WeatherPreset)row.Id)) { Message="Weather unavailable here."; return; }
                    Message=row.Name+" applied.";
                    break;
                case Kind.Parts:
                    Close(game);
                    game.DrawChoice(Tool.Builder);
                    game.Build.Pick((HomeKind)row.Id);
                    break;
                case Kind.Ships:
                case Kind.Animals:
                case Kind.Plants:
                    Close(game);
                    var look=game.Rotation*game.eyes.transform.forward;
                    heading=Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg;
                    Aiming=true;
                    HasSite=false;
                    break;
            }
        }

        internal bool Input(Expedition game,Hands k)
        {
            if(game.Paused || !Browsable(game) || game.Crew?.MenuOpen==true ||
                game.Pack.Open || game.Map.Open || game.damage.Surveying || game.pointer.MapFocused || k==null)
            {
                Close(game);
                return false;
            }
            if(k.Down(Act.Weather))
            {
                if(Open) Close(game);
                else Show(game);
                return true;
            }
            if(!Open && !Aiming) return false;
            if(k.Down(Act.Menu))
            {
                if(Keyboard) Keyboard=false;
                else if(confirmation!=null) confirmation=null;
                else if(Aiming) Show(game);
                else Close(game);
                return true;
            }
            if(Aiming)
            {
                if(Block(game,Current)!=null) Close(game);
                else Aim(game,k);
            }
            else if(!Keyboard)
            {
                if(k.Down(Act.NextPage)) Select((Kind)(((int)Tab+1)%6));
                if(k.Down(Act.PrevPage)) Select((Kind)(((int)Tab+5)%6));
                if(Hands.Scroll!=0) Page(Hands.Scroll<0?1:-1);
                if(k.Down(Act.Erase) && Query.Length>0) Search(Query[..^1]);
                var step=k.OnPad?Instruments.MenuStep.None:k.Step();
                if(Results.Count>0 && step is Instruments.MenuStep.Up or Instruments.MenuStep.Down)
                {
                    int delta=step==Instruments.MenuStep.Up?-1:1;
                    Index=Mathf.Clamp(Index+delta,0,Results.Count-1);
                    First=Index/Rows*Rows;
                    Message=null;
                }
                if(k.Down(Act.Enter)) Choose(game);
            }
            return true;
        }
    }

    public sealed partial class Instruments
    {
        internal static string WeatherName(WeatherPreset preset,bool cold) => preset switch
        {
            WeatherPreset.Rain when OceanWorld.World==OchreStorms.World => "Acid rain",
            WeatherPreset.Clear => "Clear",
            WeatherPreset.Rain => cold ? "Snow" : "Rain",
            WeatherPreset.Gusts => "Gusts",
            WeatherPreset.Squall => "Squall",
            WeatherPreset.Downburst => "Downburst",
            WeatherPreset.Hurricane => "Hurricane",
            WeatherPreset.Tornado => "Tornado",
            _ => "Live"
        };

        static readonly string[] groups={"Ships","Animals","Plants","Items","Parts and machines","Weather and time"};
        internal static Rect CreativeRow(int i) => new(24,246+i*56,564,50);

        Rect CreativeHint(float w) => game.weather.DebugPanel.Browsable(game) && !game.damage.Surveying && !game.pointer.MapFocused
            ? new Rect(w-208,36,190,28) : default;

        void DrawWeatherDebug(float w)
        {
            var hint=CreativeHint(w);
            if(hint.width==0) return;
            Fill(hint.x,hint.y,hint.width,hint.height,panel);
            Text(hint.x,hint.y-1,"F4    Creative",14,water,hint.width,true);
        }

        void CreativeImage(WeatherDebug.Entry row,Rect r)
        {
            if(row.Group==Kind.Items) { KitImage((Tool)row.Id,r); return; }
            var image=row.Group==Kind.Parts?game.Tools.Sketch((HomeKind)row.Id):game.Book?.Texture(row.Photo);
            if(image) GUI.DrawTexture(r,image,ScaleMode.ScaleToFit);
        }

        void DrawCreative(float w,float h)
        {
            var menu=game.weather.DebugPanel;
            var k=game.Hands;
            k.Page(menu.Keyboard?666:660+(int)menu.Tab);
            Fill(0,0,w,h,CabinLight.Alpha(Inset,.62f));
            GUI.BeginGroup(new Rect((w-1242)/2,(h-680)/2,1242,680));
            foreach(float x in new[]{0f,630f})
            {
                var face=new Rect(x,0,612,680);
                Plate(face,Graphite,12);
                Plate(face,Lip,12,1);
                Fill(x+24,68,564,1,Lip);
                Fill(x+24,605,564,1,Lip);
            }
            Text(24,14,"Creative",25,Ivory,160);
            if(k.OnPad) Text(174,19,$"{Hands.Sign(Btn.L1)}   {Hands.Sign(Btn.R1)}   Kinds",15,Brass,190);
            Text(370,19,"The world goes on",15,SteelText,218,true);
            Text(654,15,menu.Query.Length==0?groups[(int)menu.Tab]:"Search results",22,Ivory,370);
            if(game.OnSuit) Text(1024,18,"Oxygen   "+Avionics.TimeLeft(game.Walk.AirLeft),16,game.Air<25?CabinLight.Flare:water,180,true);
            for(int i=0;i<groups.Length;i++)
            {
                var tab=new Rect(24+i%3*190,84+i/3*50,184,42);
                if(KitButton(tab,groups[i])) { menu.Select((Kind)i); menu.Keyboard=false; }
                if(menu.Query.Length==0 && i==(int)menu.Tab) Fill(tab.x+12,tab.yMax-3,tab.width-24,3,Brass);
            }
            var search=new Rect(24,189,452,42);
            k.Offer(search);
            Plate(search,Inset);
            Plate(search,k.On(search)?Brass:Lip,5,1);
            Text(38,194,menu.Query.Length==0?"Search all kinds":menu.Query,16,menu.Query.Length==0?SteelText:Ivory,428,false,true);
            if(k.Push(search) && k.OnPad) menu.Keyboard=!menu.Keyboard;
            if(KitButton(new Rect(484,189,104,42),"Clear")) menu.Search("");
            if(menu.Keyboard)
            {
                const string letters="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
                for(int i=0;i<letters.Length;i++)
                    if(KitButton(new Rect(24+i%9*63,258+i/9*56,58,48),letters[i].ToString()) && menu.Query.Length<36)
                        menu.Search(menu.Query+letters[i]);
                if(KitButton(new Rect(24,495,180,44),"Delete") && menu.Query.Length>0) menu.Search(menu.Query[..^1]);
                if(KitButton(new Rect(214,495,180,44),"Space") && menu.Query.Length<36) menu.Search(menu.Query+" ");
                if(KitButton(new Rect(404,495,184,44),"Done",true)) menu.Keyboard=false;
            }
            else
            {
                for(int i=0;i<WeatherDebug.Rows && i+menu.First<menu.Results.Count;i++)
                {
                    int index=menu.First+i;
                    var row=menu.Results[index];
                    var box=CreativeRow(i);
                    k.Offer(box,index==menu.Index);
                    bool hot=k.On(box);
                    if(hot && index!=menu.Index && (k.OnPad || Hands.Swing!=Vector2.zero) && Event.current.type==EventType.Repaint)
                    {
                        menu.Index=index;
                        menu.Message=null;
                    }
                    bool selected=menu.Index==index;
                    Plate(box,selected?Burnished:Inset);
                    if(selected) Fill(box.x,box.y,3,box.height,Brass);
                    if(hot && k.OnPad) Plate(box,Ivory,5,1.5f);
                    bool weather=row.Group==Kind.Weather;
                    if(!weather) CreativeImage(row,RowIcon(new Rect(32,box.y,72,50)));
                    Text(weather?40:116,box.y+9,row.Name,17,Ivory,316);
                    string state=menu.Query.Length>0?groups[(int)row.Group]:"";
                    if(weather)
                        state=row.Id==10?$"{game.Home.Ledger.Stock(game.FreightPeer):N0} blocks":
                            (row.Id>10?row.Id-11==(int)game.Feet.Style:row.Id==(int)menu.Selected)?"Active":"";
                    else if(row.Group==Kind.Items) state=StackWeight(Items.Of((Tool)row.Id).Kg);
                    else if(row.Group==Kind.Ships) state=row.Detail;
                    else if(row.Group==Kind.Parts) state=row.Detail;
                    Plain(399,box.y+10,state,15,water,174,TextAnchor.MiddleRight);
                    if(k.Push(box))
                    {
                        menu.Index=index;
                        menu.Choose(game);
                        if(!menu.Open) break;
                    }
                }
                if(menu.Results.Count==0) Text(24,300,"No matches. Try a shorter name.",18,SteelText,564,true);
            }
            if(KitButton(new Rect(24,621,142,42),game.Hands.Prompt("Esc   Close"))) menu.Close(game);
            if(menu.First>0 && KitButton(new Rect(212,621,110,42),"Previous")) menu.Page(-1);
            int last=Mathf.Min(menu.First+WeatherDebug.Rows,menu.Results.Count);
            if(last>0) Text(324,627,$"{menu.First+1}–{last} of {menu.Results.Count}",15,SteelText,148,true);
            if(last<menu.Results.Count && KitButton(new Rect(478,621,110,42),"Next")) menu.Page(1);
            if(menu.Current is { } current)
            {
                var row=current;
                if(row.Group==Kind.Weather)
                {
                    var now=BinarySystem.Time;
                    var day=SunClock.At(OceanWorld.World,game.Latitude,game.SurfaceAngle,0,now);
                    bool light=day.Up(now);
                    double left=light?day.UntilSet(now):day.UntilRise(now);
                    Text(654,146,OceanWorld.Name(OceanWorld.World),30,Ivory,564,true);
                    string duration=left<3600?$"{left/60:0} min":$"{(int)(left/3600)} h {(int)(left/60)%60} min";
                    Text(654,205,$"{(light?"Sunset":"Sunrise")} in {duration}",20,water,564,true);
                }
                else CreativeImage(row,new Rect(654,84,564,278));
                Text(654,373,row.Name,25,Ivory,550);
                string details=row.Detail??"";
                if(row.Size!=Vector3.zero)
                    details=$"{row.Size.z:0.#} m long     {row.Size.x:0.#} m wide     {row.Size.y:0.#} m tall\n"+details;
                if(row.Group==Kind.Items) details=game.Hands.Say(details);
                Paragraph(new Rect(654,424,564,95),details,16,SteelText);
                string block=menu.Block(game,row);
                Text(654,521,menu.Message??block??"",16,block==null?water:Brass,564);
                Text(654,561,row.Group==Kind.Animals?"Wild animals can wander away and are not saved.":"Placed ships, plants and buildings are saved with this flight.",15,SteelText,564);
                string action=row.Group switch
                {
                    Kind.Items=>"Add to pack", Kind.Parts=>"Use Builder",
                    Kind.Weather=>row.Id==10?"Add stock":"Apply", _=>"Aim to place"
                };
                if(block==null && !menu.Keyboard && menu.Open &&
                    KitButton(new Rect(984,621,234,42),action,true)) menu.Choose(game);
            }
            if(game.TestFlight && KitButton(new Rect(654,621,275,42),"Return to flight"))
            {
                menu.Close(game);
                game.ReturnFromTest();
            }
            GUI.EndGroup();
        }
    }
}
