using System;
using System.Collections.Generic;
using System.Text;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Named places: the list beside the globe and the card that names one.
    public sealed partial class StarMap
    {
        // Far more than a globe needs. A full list scrolls by a few rows.
        public const int SurfacePinLimit=24;
        internal const int ShareLimit=8;
        const double SameSpot=3;
        // In the order they were made. At most one on each world is followed.
        readonly List<Landmark>[] pins=new List<Landmark>[OceanWorld.WorldCount];
        readonly int[] followed=NoneFollowed();
        // An unsaved destination can override guidance without displacing
        // a place or changing the saved selection when the list is full.
        readonly Landmark?[] temporary=new Landmark?[OceanWorld.WorldCount];
        readonly List<(int world,int index,Landmark place,bool followed)> deleted=new();
        readonly PlaceSigns signs=new();
        internal PlaceSigns Signs => signs;

        static int[] NoneFollowed()
        {
            var none=new int[OceanWorld.WorldCount];
            Array.Fill(none,-1);
            return none;
        }

        struct Row
        {
            internal int World,Index;     // Index is -1 for a crew mate's place.
            internal string Owner;
            internal Landmark Place;
            internal HomeSite Home;
            internal double Metres;       // Negative on another world.
            internal string Hint;         // What to do about something left behind.
        }
        readonly List<Row> rows=new();
        readonly List<Rect> captions=new();
        readonly List<(Vector2 p,int row,int more)> heads=new();
        int scroll,hoverRow=-1;
        float rolled;
        string say;
        float sayUntil;
        const float ListTop=98, RowHeight=23, ListWidth=306;
        float RowTop=>ListTop+130+(oreHelp?194:0);
        int oreMethod;
        bool oreHelp;
        int RowsShown=>oreHelp?10:owner?.Satellites.Count>0?15:19;
        // How near a right-click has to be to mean the ship or yourself. One
        // pixel of the whole globe is several kilometres of ground.
        const float SnapReach=14;

        // The card. A new place exists while it is being named, and Escape
        // takes it away again, along with any change to what is followed.
        int cardWorld,cardIndex=-1,followedBefore=-1;
        Landmark? temporaryBefore;
        bool fresh,copied,wholeName;
        // The key that opened the card. Its repeats are not part of the name.
        Act? opener;
        readonly StringBuilder draft=new();
        int caret;
        PlaceKind draftKind;
        bool draftShared,renamed;
        Hands typist;
        Vector2? leftAt;
        float repeatAt;
        Rect card;
        internal bool Naming => cardIndex>=0;

        // Counts every change that crew mates should hear about.
        internal int ShareVersion { get; private set; }
        // All characters the glass panels need to print the names.
        internal string Letters { get; private set; }="";

        public static bool ValidSurfacePin(int world,double latitude,double longitude) =>
            (uint)world<OceanWorld.WorldCount && Math.Abs(latitude)<=Math.PI/2 && Math.Abs(longitude)<=Math.PI;

        public int SurfacePinCount(int world) => (uint)world<pins.Length ? pins[world]?.Count??0 : 0;
        internal Landmark Place(int world,int index) => pins[world][index];
        internal string PinName(int world,int index) => pins[world][index].Name;
        internal int Followed(int world) => (uint)world<followed.Length ? followed[world] : -1;

        internal Landmark? Guidance(int world)
        {
            if((uint)world>=pins.Length) return null;
            if(temporary[world] is Landmark home) return home;
            return followed[world]>=0?pins[world][followed[world]]:null;
        }

        internal int GuidanceIndex(int world) => (uint)world<temporary.Length && temporary[world]==null?Followed(world):-1;

        bool Active(in Row row) => temporary[row.World] is Landmark home
            ? row.Home!=null && SameAnchor(row.Place,home)
            : row.Index>=0 && followed[row.World]==row.Index;

        // Add a place, or return to one that is already there, and follow it.
        public bool SetSurfacePin(int world,double latitude,double longitude)
        {
            int index=AddPlace(world,new Landmark { Latitude=latitude,Longitude=longitude });
            if(index<0) return false;
            temporary[world]=null;
            followed[world]=index;
            return true;
        }

        // The followed place, which the marker, the trike and the ship guide to.
        public bool TrySurfacePin(int world,out double latitude,out double longitude)
        {
            if(Guidance(world) is Landmark place)
            {
                (latitude,longitude)=(place.Latitude,place.Longitude);
                return true;
            }
            latitude=longitude=0;
            return false;
        }

        public bool TrySurfacePin(int world,int index,out double latitude,out double longitude)
        {
            latitude=longitude=0;
            if((uint)index>=SurfacePinCount(world)) return false;
            (latitude,longitude)=(pins[world][index].Latitude,pins[world][index].Longitude);
            return true;
        }

        public string FollowedName(int world) => Guidance(world)?.Name??"";

        public bool ClearSurfacePin(int world)
        {
            if((uint)world<temporary.Length && temporary[world]!=null)
            {
                temporary[world]=null;
                return true;
            }
            int index=Followed(world);
            if(index<0) return false;
            RemovePlace(world,index);
            return true;
        }

        public void ClearSurfacePins()
        {
            Release();
            foreach(var list in pins) list?.Clear();
            Array.Fill(followed,-1);
            Array.Clear(temporary,0,temporary.Length);
            deleted.Clear();
            Changed();
        }

        // For whatever else makes a place worth finding, such as a shelter.
        // The name is cleaned. The answer is -1 when the world is full, and the
        // place that is already there when the spot is taken.
        public int AddPlace(int world,double latitude,double longitude,string name,PlaceKind kind) =>
            AddPlace(world,new Landmark { Latitude=latitude,Longitude=longitude,Name=name,Kind=kind });

        // A pilot may have renamed the outcrop or replaced it with a flag.
        internal bool NameOre(double latitude,double longitude,string name)
        {
            int index=Occupied(0,new Landmark { Latitude=latitude,Longitude=longitude });
            if(index<0 || pins[0][index].Kind!=PlaceKind.Ore) return false;
            var place=pins[0][index];
            if(place.Name==Expedition.Unknown)
            {
                place.Name=name;
                pins[0][index]=place;
                Changed();
            }
            return true;
        }

        internal int AddPlace(int world,Landmark place)
        {
            if(!ValidSurfacePin(world,place.Latitude,place.Longitude)) return -1;
            int taken=Occupied(world,place);
            if(taken>=0 || SurfacePinCount(world)>=SurfacePinLimit) return taken;
            if(!Landmark.ValidKind((int)place.Kind)) place.Kind=PlaceKind.Flag;
            place.Name=Landmark.Clean(place.Name);
            if(place.Name.Length==0) place.Name=DefaultName(world,place.Kind);
            var list=pins[world]??=new(SurfacePinLimit);
            list.Add(place);
            Changed();
            return list.Count-1;
        }

        // Two places never share one exact spot.
        int Occupied(int world,in Landmark place)
        {
            for(int i=0;i<SurfacePinCount(world);i++)
                if(pins[world][i].Latitude==place.Latitude && pins[world][i].Longitude==place.Longitude) return i;
            return -1;
        }

        void RemovePlace(int world,int index)
        {
            pins[world].RemoveAt(index);
            if(followed[world]==index) followed[world]=-1;
            else if(followed[world]>index) followed[world]--;
            Changed();
        }

        void Changed()
        {
            ShareVersion++;
            var text=new StringBuilder();
            foreach(var list in pins)
                if(list!=null) foreach(var place in list) text.Append(place.Name.ToUpperInvariant());
            Letters=text.ToString();
        }

        // "Home", then "Home 2". Plain flags are numbered from the start.
        internal string DefaultName(int world,PlaceKind kind,int except=-1)
        {
            string stem=kind==PlaceKind.Flag?"Place":kind.ToString();
            for(int n=1;;n++)
            {
                string name=n==1 && kind!=PlaceKind.Flag?stem:$"{stem} {n}";
                bool taken=false;
                for(int i=0;i<SurfacePinCount(world);i++) taken|=i!=except && pins[world][i].Name==name;
                if(!taken) return name;
            }
        }

        // The name on the small glass of a trike or a flight panel.
        internal string ShortName(int world,int limit)
        {
            string name=FollowedName(world).ToUpperInvariant();
            if(name.Length<=limit) return name;
            int comma=name.IndexOf(','),cut=comma>2 && comma<=limit?comma:name.LastIndexOf(' ',limit);
            return name.Substring(0,cut>2?cut:limit).TrimEnd(' ',',','.','-','&','/',':','(');
        }

        internal void Shared(List<(int world,Landmark place)> into)
        {
            into.Clear();
            for(int world=0;world<pins.Length;world++)
                for(int i=0;i<SurfacePinCount(world);i++)
                    if(pins[world][i].Shared && into.Count<ShareLimit) into.Add((world,pins[world][i]));
        }

        internal bool Share(int world,int index,bool on)
        {
            var place=pins[world][index];
            place.Shared=on && (place.Shared || SharedCount()<ShareLimit);
            pins[world][index]=place;
            Changed();
            return place.Shared==on;
        }

        int SharedCount()
        {
            int count=0;
            foreach(var list in pins) if(list!=null) foreach(var place in list) if(place.Shared) count++;
            return count;
        }

        // Aim an arrival at the place followed on that world.
        internal bool Insertion(int world,out double3 radial) => Insertion(world,out radial,out _);

        internal bool Insertion(int world,out double3 radial,out double3 tangent)
        {
            radial=tangent=default;
            if(!TrySurfacePin(world,out double lat,out double lon)) return false;
            double radius=OceanWorld.RadiusOf(world);
            if(!FreightRoute.Capture(world,lat*radius,lon*radius,out radial)) return false;
            // The great circle to the mark takes precedence even in a moon's belt.
            var site=Orbit.Radial(lat,lon);
            tangent=site-radial*math.dot(site,radial);
            return true;
        }

        static void Keep(Expedition game)
        {
            if(game.Crew?.Active==true) Journey.KeepPlaces(game);
            else Journey.Save(game);
        }

        void Say(string text)
        {
            say=text;
            sayUntil=Time.unscaledTime+4;
        }

        // Metres from the player to a place on this world.
        static double Away(Expedition game,double lat,double lon) =>
            game.Standing(out _,out double a,out double b)?Expedition.Course(game,a,b,lat,lon).magnitude:-1;

        // One press, with the map open or closed. On foot it is the ground
        // under the boots, not the ship.
        internal bool Mark(Expedition game,bool ship,bool follow=false)
        {
            int world;
            double lat,lon;
            if(!(ship?game.Moored(out world,out lat,out lon):game.Standing(out world,out lat,out lon)))
            {
                if(Open) Say(ship?"The ship is under way.":"No ground below.");
                return false;
            }
            int index=-1;
            for(int i=0;i<SurfacePinCount(world) && index<0;i++)
                if(Avionics.SiteVector(world,lat,lon,pins[world][i].Latitude,pins[world][i].Longitude).magnitude<SameSpot) index=i;
            bool known=index>=0;
            if(!known) index=AddPlace(world,new Landmark { Latitude=lat,Longitude=lon,Kind=ship?PlaceKind.Ship:PlaceKind.Flag });
            string full=$"{OceanWorld.Name(world)} already holds {SurfacePinLimit} places.";
            game.SwitchSound(index>=0);
            if(!Open)
            {
                game.CrewNotice(index<0?full:known?pins[world][index].Name+" is already here":pins[world][index].Name+" marked     M   Name it");
                if(index>=0 && !known) Keep(game);
                return index>=0;
            }
            if(index<0) { Say(full); return false; }
            if(SelectedWorld!=world || FocusedWorld!=world)
            {
                SelectedWorld=world;
                plot.Focus(world,lat,lon);
            }
            Name(game,world,index,!known,follow);
            return true;
        }

        // An added place is saved at once, so closing the game loses only the typing.
        void Name(Expedition game,int world,int index,bool added,bool follow=false,bool copy=false)
        {
            Release();
            var place=pins[world][index];
            (cardWorld,cardIndex,fresh,copied)=(world,index,added,copy);
            followedBefore=followed[world];
            temporaryBefore=temporary[world];
            if(follow)
            {
                temporary[world]=null;
                followed[world]=index;
            }
            if(added) Keep(game);
            draft.Clear().Append(place.Name);
            caret=draft.Length;
            wholeName=true;
            renamed=false;
            (draftKind,draftShared)=(place.Kind,place.Shared);
            typist=game.Hands;
            Hands.Listen(Type);
            opener=typist.Held(Act.Mark)?Act.Mark:typist.Held(Act.MarkShip)?Act.MarkShip:null;
            const float width=316;
            float height=game.Crew?.Active==true?242:204;
            var at=plot.ProjectSurface(place.Latitude,place.Longitude,out var point)?point:plot.Area.center;
            // Beside the place, on the side with room, clear of the list.
            float x=at.x+26+width<plot.Area.xMax?at.x+26:at.x-26-width;
            card=new Rect(Mathf.Clamp(x,Left+ListWidth+12,plot.Area.xMax-width-10),
                Mathf.Clamp(at.y-60,plot.Area.y+10,plot.Area.yMax-height-10),width,height);
            if(!game.Hands.OnPad) return;
            // A stick starts on Save and returns to the globe afterwards.
            leftAt=game.Hands.Point;
            game.Hands.Put(Pixel(Keeps.center));
        }

        void Release()
        {
            Hands.Ignore(Type);
            if(leftAt is Vector2 back) typist?.Put(back);
            leftAt=null;
            typist=null;
            cardIndex=-1;
        }

        void Type(char c)
        {
            if(char.IsControl(c) || typist==null || typist.Reading || Hands.Command || !Landmark.Allowed(c)) return;
            if(opener is Act key && typist.Held(key)) return;
            opener=null;
            if(wholeName) { draft.Clear(); caret=0; wholeName=false; }
            if(draft.Length>=Landmark.NameLimit) return;
            draft.Insert(caret++,c);
            renamed=true;
        }

        bool Held(Hands k,Act key)
        {
            float now=Time.unscaledTime;
            if(k.Down(key)) { repeatAt=now+.42f; return true; }
            if(!k.Held(key) || now<repeatAt) return false;
            repeatAt=now+.04f;
            return true;
        }

        void Keys(Hands k)
        {
            if(Hands.Paste)
            {
                string pasted=Landmark.Clean(GUIUtility.systemCopyBuffer);
                if(pasted.Length==0) return;
                if(wholeName) { draft.Clear(); caret=0; wholeName=false; }
                pasted=pasted.Substring(0,Math.Min(pasted.Length,Landmark.NameLimit-draft.Length));
                draft.Insert(caret,pasted);
                caret+=pasted.Length;
                renamed=true;
            }
            else if(Held(k,Act.Erase))
            {
                if(wholeName) { draft.Clear(); caret=0; }
                else if(caret>0) draft.Remove(--caret,1);
                wholeName=false;
                renamed=true;
            }
            else if(Held(k,Act.CaretLeft)) { caret=wholeName?0:Math.Max(0,caret-1); wholeName=false; }
            else if(Held(k,Act.CaretRight)) { caret=wholeName?draft.Length:Math.Min(draft.Length,caret+1); wholeName=false; }
        }

        // Closing the map or clicking elsewhere keeps what was typed.
        void Commit(Expedition game)
        {
            if(!Naming) return;
            var (world,index)=(cardWorld,cardIndex);
            Release();
            var place=pins[world][index];
            string name=Landmark.Clean(draft.ToString());
            place.Kind=draftKind;
            place.Name=name.Length>0?name:DefaultName(world,place.Kind,index);
            pins[world][index]=place;
            Share(world,index,draftShared);
            Keep(game);
        }

        internal void Delete(Expedition game,int world,int index)
        {
            if(deleted.Count==ShareLimit) deleted.RemoveAt(0);
            deleted.Add((world,index,pins[world][index],followed[world]==index));
            Say(pins[world][index].Name+" deleted");
            RemovePlace(world,index);
            Keep(game);
            game.SwitchSound(false);
        }

        internal void Undo(Expedition game)
        {
            if(deleted.Count==0) return;
            var (world,index,place,guiding)=deleted[^1];
            int taken=Occupied(world,place);
            if(taken<0 && SurfacePinCount(world)>=SurfacePinLimit) { Say($"{OceanWorld.Name(world)} is full."); return; }
            deleted.RemoveAt(deleted.Count-1);
            if(taken>=0)
            {
                // The spot was marked again since. The old name returns, and
                // the newer one waits behind every earlier deletion.
                deleted.Insert(0,(world,taken,pins[world][taken],false));
                pins[world][taken]=place;
                index=taken;
            }
            else
            {
                index=Math.Min(index,pins[world].Count);
                pins[world].Insert(index,place);
                if(followed[world]>=index) followed[world]++;
            }
            if(guiding && followed[world]<0) followed[world]=index;
            Changed();
            Keep(game);
            Say(place.Name+" is back");
            game.SwitchSound(true);
        }

        void Turn(int world,in Landmark place)
        {
            SelectedWorld=world;
            if(FocusedWorld==world) plot.Turn(place.Latitude,place.Longitude);
            else plot.Focus(world,place.Latitude,place.Longitude);
        }

        internal void Follow(Expedition game,int world,int index)
        {
            temporary[world]=null;
            followed[world]=index;
            Keep(game);
            game.SwitchSound(index>=0);
        }

        // Keep surface guidance after the crossing or local jump.
        void Travel(Expedition game,int world,int index,Landmark? unsaved=null)
        {
            temporary[world]=unsaved;
            if(unsaved==null) followed[world]=index;
            SelectedWorld=world;
            if(CanSet(game)) SetWaypoint(game);
            else game.SwitchSound(true);
            Keep(game);
        }

        bool OfferCourse(Expedition game) => cardWorld!=OceanWorld.World || game.Route.InTransitSpace ||
            LocalOrbit(game,cardWorld) && !game.Route.OrbitalHop && game.Route.CanHop(game.Path,pins[cardWorld][cardIndex]);

        Rect Field=>new(card.x+16,card.y+38,card.width-32,38);
        Rect KindButton(int i)=>new(card.x+16+i*35.6f,card.y+84,34,34);
        Rect ShareToggle=>new(card.x+16,card.y+126,card.width-32,32);
        Rect Travels=>new(card.x+16,card.yMax-78,card.width-32,32);
        Rect Keeps=>new(card.x+16,card.yMax-40,138,30);
        Rect Discards=>new(card.xMax-154,card.yMax-40,138,30);
        Rect FindOre=>new(Left,ListTop+30,ListWidth,42);
        Rect Method(int i)=>new(Left+i*104,ListTop+80,98,42);
        Rect MarkHere=>new(Left,RowTop-50,86,42);
        Rect MarkShip=>new(Left+92,RowTop-50,126,42);
        Rect Undoes=>new(Left+224,RowTop-50,82,42);
        Rect RowAt(int shown)=>new(Left,RowTop+shown*RowHeight,ListWidth,RowHeight);
        float ListEnd=>RowTop+RowHeight*Math.Min(rows.Count,RowsShown);
        Rect Board=>new(Left-8,ListTop,ListWidth+16,ListEnd-ListTop+6);
        readonly Rect editPin=new(1157,750,74,36);
        internal Rect EditPinButton=>Pixels(editPin);
        internal Rect TravelButton=>Pixels(Travels);
        internal Rect DiscardButton=>Pixels(Discards);
        internal Rect KindPixels(PlaceKind kind)=>Pixels(KindButton((int)kind));
        internal Rect RowPixels(int shown)=>Pixels(RowAt(shown));
        internal string Draft=>draft.ToString();

        // True while the card has the keyboard. A click outside keeps the
        // name and then does whatever it was aimed at.
        bool Edit(Expedition game,Hands k,bool click,bool right)
        {
            if(!Naming) return false;
            if(k.Down(Act.Enter))
            {
                Commit(game);
                game.SwitchSound(true);
                return true;
            }
            if(k.Down(Act.Menu)) { Discard(game); return true; }
            if((click || right) && !card.Contains(pointer)) { Commit(game); return false; }
            Keys(k);
            if(!click) return true;
            for(int i=0;i<Landmark.Kinds;i++)
                if(KindButton(i).Contains(pointer))
                {
                    draftKind=(PlaceKind)i;
                    // The suggestion follows the sign until something is typed.
                    if(fresh && !renamed)
                    {
                        draft.Clear().Append(DefaultName(cardWorld,draftKind,cardIndex));
                        caret=draft.Length;
                        wholeName=true;
                    }
                    game.SwitchSound(true);
                }
            if(Field.Contains(pointer)) { wholeName=false; caret=draft.Length; }
            else if(game.Crew?.Active==true && ShareToggle.Contains(pointer))
            {
                if(!draftShared && SharedCount()>=ShareLimit) Say($"A crew sees up to {ShareLimit} of your places.");
                else { draftShared=!draftShared; game.SwitchSound(draftShared); }
            }
            else if(Travels.Contains(pointer))
            {
                var (world,index)=(cardWorld,cardIndex);
                bool course=OfferCourse(game);
                Commit(game);
                if(!course && temporary[world]==null && followed[world]==index && world==OceanWorld.World) Follow(game,world,-1);
                else Travel(game,world,index);
            }
            else if(Keeps.Contains(pointer)) { Commit(game); game.SwitchSound(true); }
            else if(Discards.Contains(pointer))
            {
                if(fresh) Discard(game);
                else
                {
                    var (world,index)=(cardWorld,cardIndex);
                    Release();
                    Delete(game,world,index);
                }
            }
            return true;
        }

        void Discard(Expedition game)
        {
            var (world,index,added)=(cardWorld,cardIndex,fresh);
            Release();
            if(added)
            {
                // It was added last, so the earlier numbers still hold.
                RemovePlace(world,index);
                followed[world]=followedBefore;
                temporary[world]=temporaryBefore;
                Keep(game);
            }
            game.SwitchSound(false);
        }

        // Every place the player may see on this world, or on all of them in
        // the system view. Nearest first, the followed one above the rest.
        float settled=-99;
        void Survey(Expedition game)
        {
            rows.Clear();
            for(int world=0;world<pins.Length;world++)
            {
                if(FocusedWorld>=0 && world!=FocusedWorld) continue;
                for(int i=0;i<SurfacePinCount(world);i++) Include(game,world,i,null,pins[world][i]);
                var crew=game.Crew?.Active==true?game.Crew.Get<CrewPlaces>():null;
                if(crew!=null) foreach(var (owner,place) in crew.On(world))
                    if(!Known(world,place)) Include(game,world,-1,owner,place);
            }
            // A home costs no pin until selected. Reuse its anchor even
            // after a save rounds the coordinates. Preserve custom names.
            foreach(var home in game.Home.Ledger.Sites)
            {
                int world=home.Anchor.World;
                if(!home.Standing || FocusedWorld>=0 && world!=FocusedWorld) continue;
                var place=HomePlace(home);
                int i=0;
                for(;i<rows.Count;i++)
                {
                    var row=rows[i];
                    if(row.World!=world || row.Index<0 || !SameAnchor(row.Place,place)) continue;
                    row.Home=home;
                    rows[i]=row;
                    break;
                }
                if(i==rows.Count) Include(game,world,-1,null,place,suit?"Click to guide me home     /     Right-click to name a place":"Home guidance",home);
            }
            foreach(var (world,place,hint) in game.Strays())
                if((FocusedWorld<0 || world==FocusedWorld) && Marked(world,place)<0) Include(game,world,-1,null,place,hint);
            rows.Sort(byDistance??=Nearer);
            scroll=Mathf.Clamp(scroll,0,Math.Max(0,rows.Count-RowsShown));
            hoverRow=-1;
            for(int i=0;i<Math.Min(rows.Count,RowsShown);i++) if(RowAt(i).Contains(pointer)) hoverRow=i+scroll;
        }

        Comparison<Row> byDistance;
        int Nearer(Row a,Row b)
        {
            int Rank(in Row r) => Active(r)?0:r.Home!=null?1:2;
            int order=Rank(a).CompareTo(Rank(b));
            if(order==0) order=(a.World==OceanWorld.World?0:1+a.World).CompareTo(b.World==OceanWorld.World?0:1+b.World);
            if(order==0) order=a.Metres.CompareTo(b.Metres);
            return order!=0?order:string.CompareOrdinal(a.Place.Name,b.Place.Name);
        }

        static Landmark HomePlace(HomeSite home)
        {
            double radius=OceanWorld.RadiusOf(home.Anchor.World);
            return new Landmark { Latitude=home.Anchor.East/radius, Longitude=home.Anchor.North/radius,
                Kind=PlaceKind.Home, Name=home.Name.Length>0?home.Name:"Home" };
        }

        internal string HomeLabel(HomeSite home)
        {
            var place=HomePlace(home);
            int world=home.Anchor.World;
            for(int i=0;i<SurfacePinCount(world);i++)
                if(SameAnchor(pins[world][i],place)) return pins[world][i].Name;
            return place.Name;
        }

        // Allow disk roundoff, but a flag one centimetre away is distinct.
        static bool SameAnchor(in Landmark a,in Landmark b) =>
            Math.Abs(a.Latitude-b.Latitude)<1e-12 && Math.Abs(a.Longitude-b.Longitude)<1e-12;

        // Positions are rounded on the way to a crew mate, so a kept copy of
        // their place is the same place within a few centimetres.
        static bool SamePosition(in Landmark a,in Landmark b) =>
            Math.Abs(a.Latitude-b.Latitude)<1e-8 && Math.Abs(a.Longitude-b.Longitude)<1e-8;

        internal bool Known(int world,in Landmark place)
        {
            for(int i=0;i<SurfacePinCount(world);i++)
                if(SamePosition(pins[world][i],place)) return true;
            return false;
        }

        // A place with the name of something left behind, made where it stands.
        internal int Marked(int world,in Landmark thing)
        {
            for(int i=0;i<SurfacePinCount(world);i++)
                if(pins[world][i].Name==thing.Name && Avionics.SiteVector(world,thing.Latitude,thing.Longitude,pins[world][i].Latitude,pins[world][i].Longitude).sqrMagnitude<25) return i;
            return -1;
        }

        // It has been fetched, so the place means nothing any more.
        internal void Collected(in Perch spot,string name)
        {
            int index=Marked(spot.World,new Landmark { Latitude=spot.Latitude,Longitude=spot.Longitude,Name=name });
            if(index>=0) RemovePlace(spot.World,index);
        }

        void Include(Expedition game,int world,int index,string owner,in Landmark place,string hint=null,HomeSite home=null) => rows.Add(new Row
        {
            Home=home,Hint=hint,World=world,Index=index,Owner=owner,Place=place,
            Metres=world==OceanWorld.World?Away(game,place.Latitude,place.Longitude):-1
        });

        // The nearest sign under the pointer. Two homes can share a pixel.
        int RowAtPointer() => RowAtPointer(out _);
        int RowAtPointer(out float away)
        {
            away=0;
            if(hoverRow>=0) return hoverRow;
            if(FocusedWorld<0 || !plot.Area.Contains(pointer) || Board.Contains(pointer)) return -1;
            int hit=-1;
            float near=13*13;
            for(int i=0;i<rows.Count;i++)
            {
                if(!plot.ProjectSurface(rows[i].Place.Latitude,rows[i].Place.Longitude,out var p) ||
                    (p-pointer).sqrMagnitude>=near) continue;
                near=(p-pointer).sqrMagnitude;
                hit=i;
            }
            away=Mathf.Sqrt(near);
            return hit;
        }

        // Where the player stands, or where their ship rests, on this globe.
        bool OnGlobe(Expedition game,bool ship,out Vector2 p)
        {
            p=default;
            return (ship?game.Moored(out int world,out double lat,out double lon):game.Standing(out world,out lat,out lon)) &&
                world==FocusedWorld && plot.ProjectSurface(lat,lon,out p);
        }

        static bool OnGround(Expedition game) => game.Outside && Inventory.OnFoot(game) || game.Seat==Expedition.Station.Riding;

        // A right-click on the ship or on yourself means that exact spot. With
        // both in reach it is where you are, unless you are aboard.
        bool Snap(Expedition game,out bool ship,out float away)
        {
            float me=OnGlobe(game,false,out var p)?(p-pointer).magnitude:SnapReach;
            float hull=OnGlobe(game,true,out p)?(p-pointer).magnitude:SnapReach;
            ship=hull<SnapReach && !(me<SnapReach && OnGround(game));
            away=ship?hull:me;
            return away<SnapReach;
        }

        // The spot under the middle of your marker, for tests and views.
        internal Vector2 HerePixel(Expedition game) => OnGlobe(game,false,out var p)?Pixel(p):default;

        // A crew mate's place is theirs. Using it keeps a copy of your own.
        int Own(Row row)
        {
            if(row.Index>=0) return row.Index;
            var copy=row.Place;
            copy.Shared=false;
            int index=AddPlace(row.World,copy);
            if(index<0) Say($"{OceanWorld.Name(row.World)} already holds {SurfacePinLimit} places.");
            return index;
        }

        bool Places(Expedition game,Hands k,bool click,bool right,ref float wheel)
        {
            Survey(game);
            if(Board.Contains(pointer) && wheel!=0)
            {
                // A trigger rolls by degrees, a wheel by notches.
                rolled+=k.OnPad?wheel:Math.Sign(wheel);
                int by=(int)rolled;
                scroll-=by;
                rolled-=by;
                wheel=0;
            }
            if(click && FindOre.Contains(pointer))
            {
                oreHelp=!oreHelp;
                game.SwitchSound(oreHelp);
                return true;
            }
            if(click && oreHelp)
                for(int i=0;i<3;i++)
                    if(Method(i).Contains(pointer))
                    {
                        oreMethod=i;
                        game.SwitchSound(true);
                        return true;
                    }
            if(k.Down(Act.Mark) || click && MarkHere.Contains(pointer)) { Mark(game,false); return true; }
            if(k.Down(Act.MarkShip) || click && MarkShip.Contains(pointer)) { Mark(game,true); return true; }
            if(k.Down(Act.Undo) || click && Undoes.Contains(pointer)) { Undo(game); return true; }
            if(!click && !right) return false;
            int hit=RowAtPointer(out float far);
            // Your own marker wins over a sign beside it when it is clearly nearer.
            if(hit>=0 && hoverRow<0 && right && Snap(game,out _,out float near) && near+6<far) hit=-1;
            if(hit>=0)
            {
                var row=rows[hit];
                if(row.Home!=null && row.Index<0 && SurfacePinCount(row.World)>=SurfacePinLimit)
                {
                    if(right) { Say("Places full. Select the home for temporary guidance."); return true; }
                    if(hoverRow>=0) Turn(row.World,row.Place);
                    Travel(game,row.World,-1,row.Place);
                    Say("Places full. Guiding home temporarily. Free a place to save.");
                    return true;
                }
                int index=Own(row);
                if(index<0) return true;
                bool active=Active(row);
                if(hoverRow>=0) Turn(row.World,row.Place);
                bool copy=row.Index<0;
                if(right) { game.SwitchSound(true); Name(game,row.World,index,copy,copy:copy); }
                else if(row.Home!=null) Travel(game,row.World,index);
                else if(!active || hoverRow<0) Follow(game,row.World,index);
                return true;
            }
            if(Board.Contains(pointer)) return true;
            int world=FocusedWorld;
            if(world<0)
            {
                // From the system a planet is too small to aim at. Come closer first.
                int planet=right?plot.Hit(pointer):-1;
                if(planet<0) return false;
                SelectedWorld=planet;
                ChartPosition(game,planet,out double a,out double b);
                plot.Focus(planet,a,b);
                Say("Select a place to name.");
                game.SwitchSound(true);
                return true;
            }
            if(click && editPin.Contains(pointer) && temporary[world]!=null)
            {
                temporary[world]=null;
                game.SwitchSound(false);
                Say(followed[world]>=0?"Back to your saved place.":"Home guidance stopped.");
                return true;
            }
            if(click && editPin.Contains(pointer) && followed[world]>=0)
            {
                Turn(world,pins[world][followed[world]]);
                Name(game,world,followed[world],false);
                return true;
            }
            if(!right || !plot.Surface(pointer,out double lat,out double lon)) return false;
            if(Snap(game,out bool ship,out _))
            {
                Mark(game,ship,true);
                return true;
            }
            var spot=new Landmark { Latitude=lat,Longitude=lon };
            bool vacant=Occupied(world,spot)<0;
            int added=AddPlace(world,spot);
            game.SwitchSound(added>=0);
            if(added<0) Say($"{OceanWorld.Name(world)} already holds {SurfacePinLimit} places.");
            else Name(game,world,added,vacant,true);
            return true;
        }

        void DrawPlaces(Expedition game)
        {
            // Show current charge even for a home on another world.
            if(Time.unscaledTime-settled>10) { settled=Time.unscaledTime; game.Home.Settle(); }
            Survey(game);
            captions.Clear();
            captions.Add(Board);
            int hover=Naming?-1:RowAtPointer();
            // Places a few hundred metres apart share a pixel. One sign then
            // stands for all of them, and the list tells them apart.
            heads.Clear();
            for(int pass=0;pass<2 && FocusedWorld>=0;pass++)
                for(int i=0;i<rows.Count;i++)
                {
                    var row=rows[i];
                    bool lead=i==hover || Editing(row);
                    if(lead!=(pass==0) || !plot.ProjectSurface(row.Place.Latitude,row.Place.Longitude,out var p)) continue;
                    int near=0;
                    while(near<heads.Count && (heads[near].p-p).sqrMagnitude>=16*16) near++;
                    if(near==heads.Count) near=-1;
                    if(near<0) heads.Add((p,i,0));
                    else heads[near]=(heads[near].p,heads[near].row,heads[near].more+1);
                }
            foreach(var head in heads) captions.Add(new Rect(head.p.x-13,head.p.y-13,26,26));
            DrawHere(game);
            if(!Naming && !oreHelp && game.Satellites.Count>0) captions.Add(PacketBox);
            foreach(var (p,i,more) in heads)
            {
                var row=rows[i];
                bool named=Editing(row), lead=i==hover || named;
                var kind=named?draftKind:row.Place.Kind;
                var tint=lead?Color.white:row.Home!=null?gold:Landmark.Tint(kind);
                string text=more>0?$"{row.Place.Name}   +{more}":row.Place.Name;
                if(row.Home?.Power.Capacity>0) text+=$"    {row.Home.Power.Percent}%";
                label.fontSize=13;
                label.fontStyle=FontStyle.Normal;
                float width=Measure(label,text)+14;
                var box=new Rect(p.x+18,p.y-11,width,22);
                float top=0;
                bool local=row.Home!=null && plot.GroundWidth<1200 && roofline.TryGetValue(row.Home,out top);
                if(local)
                {
                    box.x=Mathf.Clamp(p.x-width*.5f,plot.Area.xMin,plot.Area.xMax-width);
                    box.y=Mathf.Min(top-27,p.y-42);
                    if(box.y<plot.Area.yMin) box.y=p.y+20;
                }
                if(box.xMax>plot.Area.xMax || Overlaps(captions,box)) box.x=p.x-18-width;
                if(!named && !Overlaps(captions,box))
                {
                    captions.Add(box);
                    Fill(box,CabinLight.Overlay);
                    Text(new Rect(box.x+7,box.y,width,22),text,13,tint);
                }
                if(Active(row)) Ring(p,tint);
                signs.Draw(p,local?12:lead?26:22,kind,tint);
            }
            DrawList(game,hover);
            if(!Naming && !oreHelp && game.Satellites.Count>0) DrawHomePacket(game,hover);
            if(Naming) DrawCard(game);
            foreach(var satellite in game.Satellites)
                if(!satellite.Lost && satellite.Path.World==FocusedWorld) DrawSatelliteCard(satellite);
        }

        // A dot with a tick in the direction you look. On the scale of a planet
        // the ship's own marker stands for both until you are well away from it.
        void DrawHere(Expedition game)
        {
            if(game.InOrbit || !OnGlobe(game,false,out var p) ||
                plot.ProjectSurface(game.Latitude,game.SurfaceAngle,out var hull) && (hull-p).sqrMagnitude<36) return;
            game.Standing(out _,out double lat,out double lon);
            var look=game.Rotation*game.eyes.transform.forward;
            var old=GUI.matrix;
            var ink=CabinLight.Alpha(CabinLight.Recess,.85f);
            double step=Math.Min(.002,plot.GroundWidth*.02/OceanWorld.Radius);
            if(plot.ProjectSurface(lat+look.x*step,lon+look.z*step,out var ahead,false) && (ahead-p).sqrMagnitude>1e-6f)
            {
                GUI.matrix=old*Matrix4x4.TRS(p,Quaternion.Euler(0,0,Mathf.Atan2(ahead.y-p.y,ahead.x-p.x)*Mathf.Rad2Deg),Vector3.one);
                Fill(new Rect(5,-2.5f,18,5),ink);
                Fill(new Rect(5,-1,17,2),Color.white);
            }
            GUI.matrix=old*Matrix4x4.TRS(p,Quaternion.Euler(0,0,45),Vector3.one);
            Fill(new Rect(-6,-6,12,12),ink);
            Fill(new Rect(-4.5f,-4.5f,9,9),Color.white);
            GUI.matrix=old;
            var tag=new Rect(p.x-18,p.y+(ahead.y>p.y?-34:14),36,20);
            captions.Add(new Rect(p.x-9,p.y-9,18,18));
            captions.Add(tag);
            Fill(tag,CabinLight.Overlay);
            Text(tag,"You",13,Color.white,TextAnchor.MiddleCenter);
        }

        internal static bool Overlaps(List<Rect> taken,in Rect box)
        {
            foreach(var rect in taken) if(rect.Overlaps(box)) return true;
            return false;
        }

        // One reused label, because a new one per name per frame feeds the collector.
        static readonly GUIContent gauge=new();
        internal static float Measure(GUIStyle style,string text)
        {
            gauge.text=text;
            return style.CalcSize(gauge).x;
        }

        // The start of a name that fits, with an ellipsis for the rest. Only a
        // name that is too long costs more than one measurement.
        string Fit(string text,float width,int size,bool bold)
        {
            label.fontSize=size;
            label.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            if(Measure(label,text)<=width) return text;
            int keep=text.Length-1;
            while(keep>1 && Measure(label,text.Substring(0,keep)+"…")>width) keep--;
            return text.Substring(0,keep).TrimEnd()+"…";
        }

        bool Editing(in Row row) => Naming && row.World==cardWorld && row.Index==cardIndex;

        void Ring(Vector2 p,Color tint)
        {
            for(int i=0;i<4;i++)
            {
                float sx=i%2==0?-1:1, sy=i<2?-1:1;
                Fill(new Rect(p.x+sx*16-(sx>0?6:0),p.y+sy*16-1,6,2),tint);
                Fill(new Rect(p.x+sx*16-1,p.y+sy*16-(sy>0?6:0),2,6),tint);
            }
        }

        static bool WellGuide(Expedition game) => game.Hull==ShipType.Turnstone && game.Crew?.Visiting!=true;

        void DrawOreHelp(Expedition game)
        {
            bool wells=WellGuide(game);
            Button(Method(0),"Scan",primary:oreMethod==0);
            Button(Method(1),"Dig",primary:oreMethod==1);
            Button(Method(2),wells?"Well":"Helm",primary:oreMethod==2);
            float y=ListTop+127, height=22;
            bool pad=game.Hands.OnPad;
            string pack=pad?Hands.Sign(game.Settings.Physical(Ctx.Foot,Btn.Up)).ToString():KeyMap.Now(KeyMap.Place.Foot,"Tab");
            void Line(string text,bool heading=false)
            {
                Text(new Rect(Left,y,ListWidth,height),text,15,heading?gold:paper,bold:heading);
                y+=height;
            }
            string Equip(Inventory.Tool tool)
            {
                for(int i=0;i<Inventory.BeltSize;i++)
                    if(game.Pack[i]==tool) return !suit?$"Quick slot {i+1}":pad?$"Cycle with {Hands.Sign(game.Settings.Physical(Ctx.Foot,Btn.R1))}":$"Press {i+1}";
                int mode=Hands.ModeIndex(tool);
                if(mode>=0 && game.Pack.GripIndex>=0)
                {
                    if(!suit) return $"Multi-tool   /   {(GripMode)mode}";
                    string key=pad?Hands.Sign(game.Settings.Physical(Ctx.Foot,Btn.Down)).ToString():Hands.ToolsKey;
                    return $"Hold {key} and choose {Hands.ModeAt(mode)}";
                }
                if(game.Pack.Store.Owns(tool)) return !suit?"In inventory":$"Press {pack} to put it on the belt";
                if(game.Stores.Owns(tool)) return "Get it from ship stores";
                return null;
            }

            if(oreMethod==0)
            {
                if(Equip(Inventory.Tool.Detector) is string detector)
                {
                    Line(detector,true);
                    Line($"Aim at bare rock within {HandheldScanner.Range:0} m.");
                    string hold=pad?Hands.Sign(game.Settings.Physical(Ctx.Foot,Btn.L2)).ToString():"right click";
                    if(suit) Line($"Hold {hold} to scan.");
                }
                else
                {
                    Line("No life detector",true);
                    Line("Dig a sample to identify the ore.");
                    Line("Quartz helps make a detector.");
                }
                return;
            }
            if(oreMethod==1)
            {
                if(Equip(Inventory.Tool.Mover) is string mover)
                {
                    Line(mover,true);
                    string hold=pad?Hands.Sign(game.Settings.Physical(Ctx.Earth,Btn.R2)).ToString():"left click";
                    Line(suit?$"Hold {hold} on the rock.":"Dig into the rock.");
                    Line("Dig until a lump lands in your pack.");
                }
                else
                {
                    Line("Look for your soil hose",true);
                    Line("Check lockers and your suit closet.");
                }
                return;
            }
            if(wells)
            {
                var frame=game.WellFrame;
                Line($"Open WELL at the helm   /   {OceanWorld.Name(frame.World)}",true);
                var state=game.Well;
                bool found=game.Drill.Locate(frame,out var bed,out var offset);
                if(state.Attached) bed=state.Bed;
                bool above=found && offset.sqrMagnitude<=bed.Radius*bed.Radius;
                if(found || state.Attached) Line($"{Pool.Name(bed.Kind)}   /   {bed.Depth:0} m deep");
                if(found && !state.Attached && bed.Depth<=WellState.Reach)
                {
                    Line($"Drill to centre   {offset.magnitude:0.0} m across");
                    if(!above)
                    {
                        var (side,axis)=Avionics.WellBearing(frame,offset);
                        Line($"{side}   {axis}".Trim());
                    }
                }
                var (cue,step)=Avionics.WellCue(game,frame,bed,above);
                Line(cue);
                if(step!=null) Line(step);
            }
            else
            {
                Line("At the helm   /   Ore and liquids",true);
                Line(!suit?"Navigation   /   Ore   /   Pulse":pad?$"{Hands.Sign(Btn.Down)}  Scanner mode  /  Scan pulse":
                    $"{KeyMap.Now(KeyMap.Place.Helm,"N")} for Ore  /  {KeyMap.Now(KeyMap.Place.Helm,"Tab")} to scan");
                Line("Outlines fade to markers after 10 s.");
                Line("On the left, choose a dot or NEXT.");
                Line("Follow STEER until it reads AHEAD.");
                Line("Land near a marker to dig for ore.");
            }
        }

        Rect PacketBox=>new(Left-8,Board.yMax+4,510,74);

        static string Elapsed(double seconds) => seconds<60?$"{Math.Floor(seconds)} s":
            seconds<3600?$"{Math.Floor(seconds/60)} min":
            seconds<86400?$"{Math.Floor(seconds/3600)} h {Math.Floor(seconds%3600/60)} min":
            $"{Math.Floor(seconds/86400)} d {Math.Floor(seconds%86400/3600)} h {Math.Floor(seconds%3600/60)} min";

        void DrawHomePacket(Expedition game,int hover)
        {
            // Hover overrides the guided home. Otherwise use the first
            // visible home with a satellite, including on another world.
            int index=hover>=0 && rows[hover].Home!=null?hover:-1;
            if(index<0)
                for(int i=scroll;i<Math.Min(rows.Count,scroll+RowsShown);i++)
                    if(rows[i].Home!=null && game.Satellites.Exists(s=>s.Home==rows[i].Home.Id))
                    { index=i; break; }
            if(index<0) return;
            var row=rows[index];
            HomePacket latest=default;
            bool linked=false, live=false;
            double silent=double.PositiveInfinity;
            foreach(var sat in game.Satellites)
            {
                if(sat.Home!=row.Home.Id) continue;
                linked=true;
                live|=sat.Transmitting;
                // The link went quiet when the last radio stopped.
                silent=Math.Min(silent,sat.SilentSeconds+Math.Max(0,BinarySystem.Time-sat.Path.Epoch));
                if(sat.Packet.Matches(row.Home) && (!latest.Received || sat.Packet.Epoch>latest.Epoch))
                    latest=sat.Packet;
            }
            if(!linked) return;
            string Heat(double c)=>game.Settings.Heat((float)c*1.8f+32);
            string first="No pass yet", second="";
            if(latest.Received)
            {
                double age=Math.Max(0,BinarySystem.Time-latest.Epoch);
                string when=age<60?"just now":Elapsed(age)+" ago";
                first=$"Last pass {when}   {latest.Stored:0.0} kWh left";
                if(latest.HasHall) first+=$"   Hall {Heat(latest.Celsius)}";
                var night=latest.Night;
                if(!night.Recorded) second="No night recorded yet";
                else
                {
                    second=night.Partial?"Partial night":"Last night";
                    second+=$"   Low {night.LowKWh:0.0} kWh";
                    if(night.HasHall) second+=$"   Hall low {Heat(night.LowCelsius)}";
                    if(night.HeatingOff) second+="   Heating off";
                    if(night.ShipFed) second+="   Ship fed";
                }
            }
            var box=PacketBox;
            if(second.Length==0) box.height=52;
            Fill(box,Glass(panel,.94f));
            Fill(new Rect(box.x,box.y,3,box.height),live?aqua:gold);
            string status=live?"Satellite":"Satellite silent for "+Elapsed(silent);
            label.fontSize=14;
            label.fontStyle=FontStyle.Normal;
            float nameWidth=484-Measure(label,status);
            Text(new Rect(Left,box.y+3,nameWidth,22),Fit(row.Place.Name,nameWidth,15,true),15,aqua,bold:true);
            Text(new Rect(Left,box.y+3,494,22),status,14,live?muted:gold,TextAnchor.MiddleRight);
            Line(first,25,15);
            if(second.Length>0) Line(second,47,14);

            void Line(string text,int y,int size)
            {
                label.fontSize=size;
                while(size>11 && Measure(label,text)>494) label.fontSize=--size;
                Text(new Rect(Left,box.y+y,494,22),text,size,paper);
            }
        }

        void DrawList(Expedition game,int hover)
        {
            Fill(Board,Glass(panel,.86f));
            string title=FocusedWorld>=0?$"Places on {OceanWorld.Name(FocusedWorld)}":"Your places";
            Text(new Rect(Left,ListTop,200,28),title,15,paper,bold:true);
            if(FocusedWorld>=0) Text(new Rect(Left+200,ListTop,ListWidth-200,28),$"{SurfacePinCount(FocusedWorld)} / {SurfacePinLimit}",13,muted,TextAnchor.MiddleRight);
            Button(FindOre,oreHelp?"Find ore    /    Hide":"Find ore",size:17);
            if(oreHelp) DrawOreHelp(game);
            Button(MarkHere,suit?"K   Here":"Here",game.Standing(out _,out _,out _),size:14);
            Button(MarkShip,suit?"S   Mark ship":"Mark ship",game.Moored(out _,out _,out _),size:14);
            Button(Undoes,suit?"Z   Undo":"Undo",deleted.Count>0,size:14);
            for(int shown=0;shown<Math.Min(rows.Count,RowsShown);shown++)
            {
                int i=shown+scroll;
                var row=rows[i];
                var r=RowAt(shown);
                game.Hands.Offer(r);
                bool active=Active(row);
                bool editing=Editing(row);
                if(i==hover || editing) Fill(r,rule);
                if(active) Fill(new Rect(r.x-8,r.y,3,r.height),aqua);
                signs.Draw(new Vector2(r.x+11,r.center.y),18,editing?draftKind:row.Place.Kind,Landmark.Tint(editing?draftKind:row.Place.Kind));
                string far=row.Owner??(row.Metres<0?OceanWorld.Name(row.World):Range(row.Metres));
                Text(new Rect(r.x+27,r.y,190,r.height),Fit(editing?Draft:row.Place.Name,184,14,active),14,active?aqua:paper,bold:active);
                Text(new Rect(r.x+214,r.y,ListWidth-218,r.height),far,13,muted,TextAnchor.MiddleRight);
                if(row.Place.Shared && row.Index>=0) Fill(new Rect(r.x+24,r.center.y-7,3,3),gold);
            }
            if(rows.Count<=RowsShown) return;
            float track=RowsShown*RowHeight;
            Fill(new Rect(Left+ListWidth+2,RowTop,3,track),rule);
            Fill(new Rect(Left+ListWidth+2,RowTop+track*scroll/rows.Count,3,track*RowsShown/rows.Count),aqua);
        }

        // Every frame asks for the same few distances. A planet has only some
        // thousands of different ones, so each is written once and kept.
        static readonly Dictionary<int,string> ranges=new();
        internal static string Range(double metres)
        {
            int step=metres<999.5?(int)Math.Round(metres):metres<99950?1000+(int)Math.Round(metres*.01):2000+(int)Math.Round(metres*.001);
            if(!ranges.TryGetValue(step,out string text))
                ranges[step]=text=step<1000?$"{step} m":step<2000?$"{(step-1000)*.1:0.0} km":$"{step-2000:N0} km";
            return text;
        }

        void DrawCard(Expedition game)
        {
            Fill(new Rect(card.x-1,card.y-1,card.width+2,card.height+2),rule);
            Fill(card,panel);
            Fill(new Rect(card.x,card.y,card.width,2),aqua);
            var place=pins[cardWorld][cardIndex];
            // A pixel of the globe is kilometres wide. Say how far the click went.
            double metres=cardWorld==OceanWorld.World?Away(game,place.Latitude,place.Longitude):-1;
            string spot=metres<0?Coordinates(place.Latitude,place.Longitude):metres<SameSpot?"Where you are":Range(metres)+" from you";
            Text(new Rect(card.x+16,card.y+6,150,28),copied?"Keep this place":fresh?"Name this place":"Edit place",15,paper,bold:true);
            Text(new Rect(card.x+150,card.y+6,card.width-166,28),spot,13,muted,TextAnchor.MiddleRight);
            Fill(Field,field);
            Fill(new Rect(Field.x,Field.yMax-2,Field.width,2),aqua);
            var line=new Rect(Field.x+11,Field.y,Field.width-22,Field.height);
            label.fontSize=18;
            label.fontStyle=FontStyle.Normal;
            // CalcSize drops trailing spaces, so measure up to a full stop.
            float Width(string s)=>Measure(label,s+".")-Measure(label,".");
            string text=Draft;
            if(wholeName) Fill(new Rect(line.x-2,line.y+7,Width(text)+4,24),CabinLight.Selected);
            Text(line,text,18,paper);
            if(!wholeName && Mathf.Repeat(Time.unscaledTime,1.06f)<.6f)
                Fill(new Rect(line.x+Width(text.Substring(0,caret)),line.y+8,1.5f,22),aqua);
            for(int i=0;i<Landmark.Kinds;i++)
            {
                var r=KindButton(i);
                game.Hands.Offer(r);
                bool chosen=(int)draftKind==i, hot=r.Contains(pointer);
                Fill(r,chosen || hot?rule:field);
                if(chosen) Fill(new Rect(r.x,r.yMax-2,r.width,2),aqua);
                signs.Draw(r.center,24,(PlaceKind)i,Landmark.Tint((PlaceKind)i));
            }
            if(game.Crew?.Active==true)
            {
                Button(ShareToggle,draftShared?"Shared with the crew":"Private    /    Share with the crew",size:14);
                if(draftShared) Fill(new Rect(ShareToggle.x,ShareToggle.y,3,ShareToggle.height),gold);
            }
            bool here=temporary[cardWorld]==null && followed[cardWorld]==cardIndex;
            Button(Travels,OfferCourse(game)?$"Set course for {OceanWorld.Name(cardWorld)}":here?"Stop guiding me here":"Guide me here",size:15);
            Button(Keeps,suit?"Enter   Save":"Save",true,true,15);
            Button(Discards,fresh?suit?"Esc   Discard":"Discard":"Delete",size:15);
        }
    }

    public sealed partial class Expedition
    {
        // Close to the ship the ground is laid out in metres on a flat grid,
        // so a walker's offset from the ship is their offset on the planet.
        internal bool Standing(out int world,out double latitude,out double longitude)
        {
            world=OceanWorld.World;
            latitude=longitude=0;
            if(AtTitle || Route.Active || Route.InTransitSpace) return false;
            var offset=InOrbit?Vector3.zero:Rotation*transform.position;
            (latitude,longitude)=(Latitude+offset.x/OceanWorld.Radius,Math.IEEERemainder(SurfaceAngle+offset.z/OceanWorld.Radius,2*Math.PI));
            return StarMap.ValidSurfacePin(world,latitude,longitude);
        }

        // The player's own ship at rest, also while they visit another.
        internal bool Moored(out int world,out double latitude,out double longitude)
        {
            world=OceanWorld.World;
            (latitude,longitude)=(Latitude,Math.IEEERemainder(SurfaceAngle,2*Math.PI));
            bool still=!InOrbit && !Hovering && !Route.Active;
            if(Crew?.Visiting==true)
            {
                var own=Crew.Me.Frame;
                (world,latitude,longitude)=(own.World,own.Latitude,own.Longitude);
                still=!own.Orbit && !own.InTransfer && (own.Landed || own.Afloat);
            }
            return !AtTitle && still && StarMap.ValidSurfacePin(world,latitude,longitude);
        }

        // East and north metres. A walk is measured on the grid that is
        // walked, everything farther along the curve of the planet.
        internal static Vector2 Course(Expedition game,double fromLatitude,double fromLongitude,double latitude,double longitude)
        {
            var grid=new Vector2((float)((latitude-fromLatitude)*OceanWorld.Radius),
                (float)(Math.IEEERemainder(longitude-fromLongitude,2*Math.PI)*OceanWorld.Radius));
            return !game.InOrbit && grid.sqrMagnitude<GridReach*GridReach?grid:
                Avionics.SiteVector(OceanWorld.World,fromLatitude,fromLongitude,latitude,longitude);
        }
        internal const float GridReach=20000;
    }
}
