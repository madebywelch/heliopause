using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Why an edit was turned down. Sent as one byte, shown as one sentence.
    internal enum HomeRefusal : byte
    {
        None, Stock, Reach, Steep, Water, GroundHigh, Tree, Rock, Ship, Loose, Bearing, Occupied, Owner, LockerFull, Changed,
        Room, Full, Homes, Pack, Far, Sky, Cell, Single, Sockets, Cable, Port, Plugged, Doorway, Absent
    }
    internal enum HomeAction : byte { Place, Remove, Move, Bundle, SetState, Name, Haul, Fold, Cable, Repair }
    internal enum CableAsk : byte { Take, Connect, Stow, Lever }
    internal enum CableEnd : byte { None, Stretched, Left }

    // The heavy cable of the ground post. In somebody's hands, in the port of
    // one ship, or on its reel.
    internal struct HomeCable
    {
        internal const float Length=30;
        internal int Carrier, Ship;
        internal HomeLever Lever;
        internal byte Count; // Rises with every connection.
        internal static readonly HomeCable Reeled=new() { Carrier=-1, Ship=-1 };
        internal readonly bool Free => Carrier<0 && Ship<0;
        internal readonly bool Plugged => Ship>=0;
    }

    // Everything one edit needs. Found is what the player saw at the address,
    // so two people building at once only meet where they touch the same face.
    internal struct HomeEdit
    {
        internal HomeAction Action;
        internal int Peer, Revision, Amount;
        internal byte Site;            // 0 starts a new home at Anchor.
        internal ushort Key, From, Fitting;
        internal HomeKind Kind, Found;
        internal byte State, FoundState;
        internal HomeFitting Spot;
        internal HomeAnchor Anchor;
        internal string Name;
    }

    // Where the lattice stands. Arc metres like a mooring, on fixed ground.
    [Serializable]
    internal struct HomeAnchor
    {
        public int World;
        public double East, North;
        public float Level, Heading;
        internal readonly bool Valid => (uint)World<OceanWorld.WorldCount && Math.Abs(East)<=OceanWorld.Radius*Math.PI*.5+100 &&
            Math.Abs(North)<=OceanWorld.Radius*Math.PI+.01 && Level is >=-10 and <=10000 && Heading is >=0 and <360;
    }

    // What the ledger has to ask the world. Checks run it on a drawn hill.
    internal interface IHomeWorld
    {
        bool Ground(int world,double east,double north,out float height);
        // Trees, rock, ships, terminals and people in the way of one part.
        HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind);
        bool Reaches(int peer,HomeSite site,Vector3 local);
        // The asker's own ship, landed within the length of a stock hose.
        bool ShipNear(int peer,int world,double east,double north);
        bool MayBuild(int peer,int owner);
        // Rocks, trees and ships in the way of a part in the yard.
        HomeRefusal Standing(HomeSite site,in HomeFitting spot);
        // A fuel cell sits in this socket.
        bool Celled(int slot);
        // This pilot stands at the port of that ship, and the cable reaches it.
        bool AtPort(int peer,int ship,HomeSite site);
        // A pilot's boots where this would stand.
        bool Trodden(HomeSite site,in HomeFitting spot);
        // This pilot is at the home, near enough to say no.
        bool Present(int peer,HomeSite site);
    }

    internal sealed class HomeSite
    {
        internal const int NameLimit=24;
        internal byte Id;
        internal int Owner, Revision, Stock;
        internal int Told=-1; // Stock when somebody was last here. Not saved.
        internal HomeAnchor Anchor;
        internal string Name="";
        internal bool Unsettled=true;
        internal readonly Dictionary<ushort,HomePart> Parts=new();
        internal readonly Dictionary<ushort,HomeFitting> Fittings=new();
        internal readonly Dictionary<ushort,ItemStore> Lockers=new();
        internal readonly HomeAir Air=new();
        internal readonly HomePower Power=new();
        // The planets' clock and the weather's, when the power was last worked out.
        internal double Epoch=double.NaN, Weather;
        internal HomeCable Cable=HomeCable.Reeled;
        internal readonly List<HomeShape.Room> Rooms=new();
        internal readonly Dictionary<ushort,HomeShape.Room> Cells=new();
        internal readonly Dictionary<ushort,int> Bearing=new();
        // Columns with a floor on any storey, a bit for each cell. Plants, rain
        // and animals ask for them far more often than anybody builds.
        readonly uint[] columns=new uint[HomeShape.Decks];

        internal bool Standing => Parts.Count>0;
        internal int StandingKg
        {
            get
            {
                int kg=0;
                foreach(var p in Parts.Values) kg+=HomeShape.Kg(p.Kind);
                foreach(var f in Fittings.Values) kg+=HomeShape.Kg(f.Kind);
                return kg;
            }
        }

        // Plain metres, as the terrain mesh is laid out flat.
        internal void Plan(Vector3 local,out double east,out double north)
        {
            double a=Anchor.Heading*Math.PI/180, c=Math.Cos(a), s=Math.Sin(a);
            east=Anchor.East+local.x*c+local.z*s;
            north=Math.IEEERemainder(Anchor.North-local.x*s+local.z*c,2*Math.PI*OceanWorld.Radius);
        }

        internal Vector2 Local(double east,double north)
        {
            double x=east-Anchor.East, z=Math.IEEERemainder(north-Anchor.North,2*Math.PI*OceanWorld.Radius);
            double a=Anchor.Heading*Math.PI/180, c=Math.Cos(a), s=Math.Sin(a);
            return new((float)(x*c-z*s),(float)(x*s+z*c));
        }

        internal bool Covers(double east,double north,float margin)
        {
            double x=east-Anchor.East, z=Math.IEEERemainder(north-Anchor.North,2*Math.PI*OceanWorld.Radius);
            if(Math.Abs(x)>140 || Math.Abs(z)>140) return false;
            return Gap(Local(east,north),margin)<=margin;
        }

        // Metres to the nearest floor in plan, as far as the margin reaches.
        // Less than zero above or under one.
        float Gap(Vector2 p,float margin)
        {
            int reach=Mathf.CeilToInt((HomeShape.Cell/2+margin)/HomeShape.Cell);
            int cx=Mathf.RoundToInt(p.x/HomeShape.Cell)+HomeShape.First, cz=Mathf.RoundToInt(p.y/HomeShape.Cell)+HomeShape.First;
            float gap=float.PositiveInfinity;
            for(int j=cz-reach;j<=cz+reach;j++)
            for(int i=cx-reach;i<=cx+reach;i++)
                if((uint)i<HomeShape.Decks && (uint)j<HomeShape.Decks && (columns[j]>>i&1)!=0)
                    gap=Mathf.Min(gap,Mathf.Max(Mathf.Abs(p.x-(i-HomeShape.First)*HomeShape.Cell),Mathf.Abs(p.y-(j-HomeShape.First)*HomeShape.Cell))-HomeShape.Cell/2);
            return gap;
        }

        // The same for a body that walks, with what stands in the yard.
        internal float Clearance(double east,double north,float margin)
        {
            double x=east-Anchor.East, z=Math.IEEERemainder(north-Anchor.North,2*Math.PI*OceanWorld.Radius);
            if(Math.Abs(x)>140 || Math.Abs(z)>140) return float.PositiveInfinity;
            var p=Local(east,north);
            float gap=Gap(p,margin);
            foreach(var f in Fittings.Values)
                if(f.Mount==HomeMount.Ground && HomeShape.Stands(f.Kind))
                    gap=Mathf.Min(gap,new Vector2(p.x-f.Position.x,p.y-f.Position.z).magnitude-.5f);
            return gap;
        }

        internal void Survey()
        {
            Array.Clear(columns,0,columns.Length);
            foreach(var key in Parts.Keys) if(HomeShape.Slot(key)==HomeShape.Floor) columns[HomeShape.Z(key)]|=1u<<HomeShape.X(key);
        }

        internal HomeShape.Room RoomAt(Vector3 local) =>
            HomeShape.CellAt(local,out var cell) && Cells.TryGetValue(cell,out var room)?room:null;
        internal bool Has(HomeKind kind) => Find(kind,out _);
        internal bool Find(HomeKind kind,out HomeFitting fitting)
        {
            foreach(var f in Fittings.Values) if(f.Kind==kind) { fitting=f; return true; }
            fitting=default;
            return false;
        }

        internal void Clock(double epoch,double weather) => (Epoch,Weather)=(epoch,weather);

        // Air units, and the shelter doors that hold one, counted by room.
        internal void Machines()
        {
            foreach(var g in Air.Rooms) g.Units=0;
            foreach(var f in Fittings.Values)
                if(f.Kind==HomeKind.AirUnit && Air.At(RoomAt(f.Position+Vector3.up*.3f)) is HomeAir.Gas gas) gas.Units++;
            foreach(var p in Parts.Values)
                if(p.Kind==HomeKind.FieldDoor && HomeShape.Beside(p.Key,p.Is(HomePart.Flipped)?1:0,out var cell) &&
                    Cells.TryGetValue(cell,out var room) && Air.At(room) is HomeAir.Gas gas) gas.Units++;
        }

        // The number that the cell ledger knows a socket by.
        internal int Slot(int socket) => Id<<4|socket;
        internal static int SiteOf(int slot) => slot>>4;

        // First number of so many free ones in a row, or less than zero.
        internal int FreeSocket(int count)
        {
            int taken=0;
            foreach(var f in Fittings.Values) if(f.Kind==HomeKind.Dock && HomeShape.Socket(f.State) is >=0 and int n) taken|=3<<n;
            foreach(var p in Parts.Values) if(p.Kind==HomeKind.FieldDoor && HomeShape.Socket(p.State) is >=0 and int n) taken|=1<<n;
            // Docks sit on even numbers, so that single doors never split a pair.
            for(int i=count==1?HomeShape.Sockets-1:0;i>=0 && i<HomeShape.Sockets;i+=count==1?-1:2)
                if((taken>>i&(1<<count)-1)==0) return i;
            return -1;
        }

        // Shelter doors from before the sockets, and new ones, get a number.
        internal void Number()
        {
            List<ushort> bare=null;
            foreach(var p in Parts.Values) if(p.Kind==HomeKind.FieldDoor && HomeShape.Socket(p.State)<0) (bare??=new()).Add(p.Key);
            if(bare==null) return;
            bare.Sort();
            foreach(var key in bare)
            {
                var p=Parts[key];
                p.State=HomeShape.Socket(p.State,FreeSocket(1));
                Parts[key]=p;
            }
        }

        // Shortest way from a point on the ground to the edge of a deck.
        internal float Lead(Vector3 from,out Vector3 edge)
        {
            float best=float.PositiveInfinity;
            edge=default;
            foreach(var p in Parts.Values)
            {
                if(HomeShape.Slot(p.Key)!=HomeShape.Floor || !HomeShape.Legged(p.Kind)) continue;
                var at=HomeShape.Centre(p.Key);
                const float half=HomeShape.Cell/2;
                var near=new Vector3(Mathf.Clamp(from.x,at.x-half,at.x+half),at.y,Mathf.Clamp(from.z,at.z-half,at.z+half));
                float d=new Vector2(near.x-from.x,near.z-from.z).magnitude;
                if(d>=best) continue;
                best=d;
                edge=near;
            }
            return best;
        }
    }

    // The only place where a home changes. The host runs it, alone or for a
    // crew. Every kilogram taken from the stock stands somewhere afterwards.
    internal sealed class HomeLedger
    {
        internal const int Homes=4, Issued=1200;
        internal const float Hose=60, Neighbour=10;
        readonly List<HomeSite> sites=new();
        // Building stock in each pilot's own ship.
        readonly Dictionary<int,int> stores=new();
        readonly Dictionary<ushort,int> probe=new();
        // Homes drawn from the ledger follow this, never a call from inside it.
        internal event Action<HomeSite,HomeChange> Changed;
        internal IReadOnlyList<HomeSite> Sites => sites;
        // Homes in the save that this build cannot read. They keep their number
        // and go back into the next save as they were.
        internal readonly List<HomeRecord.SiteRecord> Unread=new();
        // By the identity of a friend, not the number of one visit.
        internal readonly Dictionary<string,int> Visitors=new();

        internal struct HomeChange
        {
            internal HomeAction Action;
            internal ushort Key, Fitting;
            internal HomeKind Kind;
            internal byte State;
        }

        internal HomeSite Find(int id)
        {
            foreach(var s in sites) if(s.Id==id) return s;
            return null;
        }

        internal int Stock(int peer) => stores.TryGetValue(peer,out int kg)?kg:0;
        internal bool Provisioned(int peer) => stores.ContainsKey(peer);
        internal void Provision(int peer,int kg=Issued) => stores[peer]=kg;
        // The world belongs to the host, and so does what a friend leaves in it.
        internal void Depart(int peer,int heir)
        {
            stores.Remove(peer);
            foreach(var s in sites) if(s.Owner==peer) s.Owner=heir;
        }
        internal void Clear() { sites.Clear(); stores.Clear(); Unread.Clear(); Visitors.Clear(); }

        internal void Adopt(HomeSite site,IHomeWorld world)
        {
            sites.RemoveAll(s=>s.Id==site.Id);
            sites.Add(site);
            Bear(site,world);
            Settle(site);
        }
        internal void Drop(HomeSite site) => sites.Remove(site);

        internal HomeSite Create(HomeAnchor anchor,int owner)
        {
            byte id=1;
            while(id<255 && (Find(id)!=null || Unread.Exists(s=>s.Id==id))) id++;
            return new HomeSite { Id=id, Anchor=anchor, Owner=owner };
        }

        // Rooms follow from the parts. New rooms take the mean air of their cells.
        internal static void Settle(HomeSite site)
        {
            HomeShape.Rooms(site.Parts,site.Rooms,site.Cells);
            site.Survey();
            site.Air.Follow(site.Rooms);
            site.Number();
            site.Machines();
            site.Power.Follow(site);
        }

        // Ground under the four corners of a deck, close enough for its legs. A
        // new deck needs room below. One that stands already may lie in ground
        // that has risen since.
        internal static bool Grounded(HomeSite site,ushort key,IHomeWorld world,bool standing=false)
        {
            var at=HomeShape.Centre(key);
            float deck=site.Anchor.Level+at.y;
            for(int i=0;i<4;i++)
            {
                site.Plan(at+new Vector3(i<2?-1.4f:1.4f,0,i%2==0?-1.4f:1.4f),out double e,out double n);
                if(!world.Ground(site.Anchor.World,e,n,out float y) || !standing && deck-y<HomeShape.LowLeg-.001f || deck-y>HomeShape.HighLeg+.001f) return false;
            }
            return true;
        }

        // The ground may have changed since the home was built, by an impact, by
        // digging or by a new version of the planet. If it has come up under a
        // deck, or gone from under all of them, the home moves to the level
        // where the most decks find ground again, by the shortest way.
        internal bool Reseat(HomeSite site,IHomeWorld world)
        {
            var spans=new List<(float low,float high)>();
            float level=site.Anchor.Level;
            bool risen=false;
            foreach(var p in site.Parts.Values)
            {
                if(HomeShape.Slot(p.Key)!=HomeShape.Floor || !HomeShape.Legged(p.Kind)) continue;
                bool lowest=true;
                for(int s=HomeShape.Storey(p.Key)-1;s>=0 && lowest;s--) lowest=!site.Parts.ContainsKey(HomeShape.Key(HomeShape.X(p.Key),HomeShape.Z(p.Key),s,HomeShape.Floor));
                if(!lowest) continue;
                var at=HomeShape.Centre(p.Key);
                float least=float.NegativeInfinity, most=float.PositiveInfinity;
                bool dry=true;
                for(int i=0;i<9 && dry;i++)
                {
                    site.Plan(at+new Vector3((i%3-1)*1.4f,0,(i/3-1)*1.4f),out double e,out double n);
                    if(!(dry=world.Ground(site.Anchor.World,e,n,out float y))) break;
                    bool corner=i%3!=1 && i/3!=1;
                    least=Mathf.Max(least,y+(corner?HomeShape.LowLeg:.10f)-at.y);
                    if(corner) most=Mathf.Min(most,y+HomeShape.HighLeg-at.y);
                }
                if(!dry) continue;
                spans.Add((least,most));
                risen|=level<least-.001f;
            }
            int Held(float l) { int n=0; foreach(var s in spans) if(l>=s.low-.001f && l<=s.high+.001f) n++; return n; }
            int best=Held(level);
            bool moved=false;
            if(spans.Count>0 && (risen || best==0))
                foreach(var s in spans)
                    foreach(float l in new[]{s.low+.01f,s.high-.01f})
                    {
                        int held=Held(l);
                        if(held<best || held==best && (!moved || Mathf.Abs(l-level)>=Mathf.Abs(site.Anchor.Level-level))) continue;
                        best=held;
                        site.Anchor.Level=l;
                        moved=true;
                    }
            Bear(site,world);
            return moved;
        }

        // Highest of 25 samples, so that no hump comes up through a floor.
        internal static bool Relief(HomeSite site,ushort key,IHomeWorld world,out float low,out float high)
        {
            var at=HomeShape.Centre(key);
            low=float.PositiveInfinity;
            high=float.NegativeInfinity;
            for(int i=0;i<25;i++)
            {
                site.Plan(at+new Vector3((i%5-2)*.75f,0,(i/5-2)*.75f),out double e,out double n);
                if(!world.Ground(site.Anchor.World,e,n,out float y)) return false;
                low=Mathf.Min(low,y);
                high=Mathf.Max(high,y);
            }
            return true;
        }

        internal HomeRefusal Commit(in HomeEdit edit,IHomeWorld world,out HomeSite site)
        {
            site=Find(edit.Site);
            if(edit.Site==0)
            {
                if(edit.Action is not (HomeAction.Place or HomeAction.Bundle) || !edit.Anchor.Valid) return HomeRefusal.Changed;
                site=Create(edit.Anchor,edit.Peer);
            }
            else if(site==null) return HomeRefusal.Changed;
            if(edit.Action is not (HomeAction.SetState or HomeAction.Cable) && !world.MayBuild(edit.Peer,site.Owner)) return HomeRefusal.Owner;
            var change=new HomeChange { Action=edit.Action, Key=edit.Key, Fitting=edit.Fitting, Kind=edit.Kind,
                State=edit.Action==HomeAction.Bundle?(byte)(edit.Amount&15):edit.State };
            var no=edit.Action switch
            {
                HomeAction.Place=>HomeShape.Fitted(edit.Kind)?Fit(site,edit,world,ref change):Place(site,edit,world),
                HomeAction.Remove=>edit.Fitting!=0?Unfit(site,edit,world,ref change):Remove(site,edit,world,ref change),
                HomeAction.Move=>Move(site,edit,world),
                HomeAction.Bundle=>Bundle(site,edit,world),
                HomeAction.SetState=>SetState(site,edit,world,ref change),
                HomeAction.Name=>Rename(site,edit,world),
                HomeAction.Haul=>Haul(site,edit,world),
                HomeAction.Fold=>Fold(site,edit,world,ref change),
                HomeAction.Cable=>Cable(site,edit,world,ref change),
                HomeAction.Repair=>Repair(site,edit,world),
                _=>HomeRefusal.Changed
            };
            if(no!=HomeRefusal.None) return no;
            site.Revision++;
            if(edit.Site==0) Open(site,edit.Peer);
            if(edit.Action is HomeAction.Place or HomeAction.Remove or HomeAction.Move or HomeAction.Bundle or HomeAction.Fold) Settle(site);
            // A shelter opens with the charge that it was folded with.
            if(edit.Action==HomeAction.Bundle)
                foreach(var part in Kit(edit.Key,edit.Amount&3,edit.Amount>>2&3))
                    if(part.Kind==HomeKind.FieldDoor) site.Power.Set(part.Key,false,Math.Max(0,HomePower.Reserve-(edit.Amount>>4)*.01));
            Changed?.Invoke(site,change);
            // Nothing is left of a home whose last panel and last kilogram are gone.
            if(!site.Standing && site.Stock==0) sites.Remove(site);
            return HomeRefusal.None;
        }

        // A new home takes over what an earlier one nearby left lying in stock.
        void Open(HomeSite site,int peer)
        {
            for(int i=sites.Count-1;i>=0;i--)
            {
                var old=sites[i];
                if(old.Standing || old.Owner!=peer || old.Anchor.World!=site.Anchor.World ||
                    old.Local(site.Anchor.East,site.Anchor.North).magnitude>Hose) continue;
                site.Stock+=old.Stock;
                sites.RemoveAt(i);
            }
            sites.Add(site);
        }

        static bool Seen(HomeSite site,in HomeEdit edit)
        {
            if(site.Revision==edit.Revision) return true;
            var now=site.Parts.TryGetValue(edit.Key,out var p)?p:default;
            return now.Kind==edit.Found && now.State==edit.FoundState;
        }

        // From the home first, then from the asker's ship. A refund goes to the
        // owner's ship if it is near and otherwise stays with the home, whoever
        // took the part down.
        HomeRefusal Pay(HomeSite site,int peer,int kg,IHomeWorld world,bool last=false)
        {
            site.Plan(Vector3.zero,out double e,out double n);
            if(kg<=0) peer=site.Owner;
            bool ship=stores.ContainsKey(peer) && world.ShipNear(peer,site.Anchor.World,e,n);
            if(kg<=0)
            {
                if(ship && last)
                {
                    stores[peer]+=site.Stock-kg;
                    site.Stock=0;
                }
                else if(ship) stores[peer]-=kg;
                else site.Stock-=kg;
                return HomeRefusal.None;
            }
            int near=site.Stock;
            // The first deck may use what an earlier home left lying here.
            if(site.Revision==0)
                foreach(var old in sites)
                    if(!old.Standing && old.Owner==peer && old.Anchor.World==site.Anchor.World && old.Local(e,n).magnitude<=Hose) near+=old.Stock;
            int aboard=ship?stores[peer]:0;
            if(near+aboard<kg) return HomeRefusal.Stock;
            int own=Math.Min(near,kg);
            site.Stock-=own;
            if(kg>own) stores[peer]-=kg-own;
            return HomeRefusal.None;
        }

        internal int Within(int peer,HomeSite site,IHomeWorld world)
        {
            site.Plan(Vector3.zero,out double e,out double n);
            int kg=site.Stock;
            if(site.Revision==0)
                foreach(var old in sites)
                    if(!old.Standing && old.Owner==peer && old.Anchor.World==site.Anchor.World && old.Local(e,n).magnitude<=Hose) kg+=old.Stock;
            return kg+(world.ShipNear(peer,site.Anchor.World,e,n)?Stock(peer):0);
        }

        // Check without changing anything. The preview asks this every frame
        // that its place changes, and Commit asks it again.
        internal HomeRefusal Test(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            if(!HomeShape.Fits(edit.Kind,edit.Key)) return HomeRefusal.Loose;
            if(!world.MayBuild(edit.Peer,site.Owner)) return HomeRefusal.Owner;
            var at=HomeShape.Centre(edit.Key);
            if(!world.Reaches(edit.Peer,site,at)) return HomeRefusal.Reach;
            if(site.Revision==0 && Start(site,edit.Peer) is var crowded && crowded!=HomeRefusal.None) return crowded;
            bool had=site.Parts.TryGetValue(edit.Key,out var old);
            bool moving=edit.Action==HomeAction.Move;
            if(HomeShape.Upright(edit.Kind) && (!had || old.Kind!=edit.Kind))
                foreach(var f in site.Fittings.Values)
                    if(HomeShape.Cuts(f,edit.Key,edit.Kind) is var cut && cut!=HomeRefusal.None) return cut;
            if(!had && !moving && site.Parts.Count>=HomeShape.Parts) return HomeRefusal.Full;
            if(moving && had) return HomeRefusal.Room;
            if(had && old.Kind!=edit.Kind && HomeShape.Upright(edit.Kind) && Hung(site,edit.Key)) return HomeRefusal.Bearing;
            if(had && old.Kind!=edit.Kind && Celled(site,old,world)) return HomeRefusal.Cell;
            if(!had && HomeShape.Slot(edit.Key)==HomeShape.Floor && Over(site,at)) return HomeRefusal.Room;
            if(HomeShape.Level(edit.Kind) && !had)
            {
                if(Beside(site,edit.Key) is var foreign && foreign!=HomeRefusal.None) return foreign;
                bool dry=Relief(site,edit.Key,world,out float low,out float high);
                if(HomeShape.Storey(edit.Key)<=HomeShape.Ground && (!dry || low<.25f)) return HomeRefusal.Water;
                if(dry && high>site.Anchor.Level+at.y-.10f) return HomeRefusal.GroundHigh;
            }
            if(!had)
            {
                var no=world.Blocked(site,edit.Key,edit.Kind);
                if(no!=HomeRefusal.None) return no;
            }
            // Support with the part in place, and without the one it came from.
            site.Parts[edit.Key]=new HomePart(edit.Key,edit.Kind,edit.State);
            HomePart lifted=default;
            if(moving && site.Parts.TryGetValue(edit.From,out lifted)) site.Parts.Remove(edit.From);
            ushort asked=edit.Key;
            HomeShape.Support(site.Parts,key=>Grounded(site,key,world,had || key!=asked),probe);
            bool held=probe.ContainsKey(edit.Key), rests=Fell(site);
            if(moving && lifted.Kind!=HomeKind.None) site.Parts[edit.From]=lifted;
            if(had) site.Parts[edit.Key]=old;
            else site.Parts.Remove(edit.Key);
            if(!held) return HomeShape.Legged(edit.Kind) && site.Parts.Count==0?HomeRefusal.Steep:HomeRefusal.Loose;
            return rests?HomeRefusal.Bearing:HomeRefusal.None;
        }

        static bool Celled(HomeSite site,in HomePart part,IHomeWorld world) =>
            part.Kind==HomeKind.FieldDoor && HomeShape.Socket(part.State) is >=0 and int n && world.Celled(site.Slot(n));
        static bool Celled(HomeSite site,in HomeFitting dock,IHomeWorld world) => dock.Kind==HomeKind.Dock &&
            HomeShape.Socket(dock.State) is >=0 and int n && (world.Celled(site.Slot(n)) || world.Celled(site.Slot(n+1)));

        // A new floor would cut through a panel, a mast or whatever stands on
        // the ground there, or take its sky.
        static bool Over(HomeSite site,Vector3 floor)
        {
            foreach(var f in site.Fittings.Values)
            {
                if(f.Mount!=HomeMount.Ground && !HomeShape.Skyward(f.Kind)) continue;
                var p=f.Position-floor;
                var bulk=HomeShape.Bulk(f.Kind);
                if(Mathf.Abs(p.x)<1.5f+bulk.x && Mathf.Abs(p.z)<1.5f+bulk.z && (p.y<-.1f || f.Mount==HomeMount.Ground)) return true;
            }
            return false;
        }

        static bool Hung(HomeSite site,ushort key)
        {
            foreach(var f in site.Fittings.Values) if(HomeShape.Host(f,out var host) && host==key) return true;
            return false;
        }

        // True if a part that was held no longer is.
        bool Fell(HomeSite site)
        {
            foreach(var key in site.Bearing.Keys)
                if(site.Parts.ContainsKey(key) && !probe.ContainsKey(key)) return true;
            return false;
        }

        void Bear(HomeSite site,IHomeWorld world) => HomeShape.Support(site.Parts,key=>Grounded(site,key,world,true),site.Bearing);

        HomeRefusal Start(HomeSite site,int peer)
        {
            int own=0;
            foreach(var s in sites) if(s.Owner==peer && s.Anchor.World==site.Anchor.World && s.Standing) own++;
            return own>=Homes?HomeRefusal.Homes:HomeRefusal.None;
        }

        // Two lattices may stand side by side but never through each other.
        // Strangers leave ten metres.
        HomeRefusal Beside(HomeSite site,ushort key)
        {
            var at=HomeShape.Centre(key);
            site.Plan(at,out double e,out double n);
            foreach(var other in sites)
            {
                if(other.Id==site.Id || other.Anchor.World!=site.Anchor.World || !other.Standing) continue;
                var p=other.Local(e,n);
                if(p.sqrMagnitude>150*150) continue;
                bool own=other.Owner==site.Owner;
                float half=HomeShape.Cell/2, room=own?0:Neighbour;
                foreach(var part in other.Parts.Keys)
                {
                    if(HomeShape.Slot(part)!=HomeShape.Floor) continue;
                    var q=HomeShape.Centre(part);
                    if(HomeShape.Crossed(new Vector2(q.x,q.z),0,Vector2.one*(half+room),p,site.Anchor.Heading-other.Anchor.Heading,Vector2.one*half))
                        return own?HomeRefusal.Room:HomeRefusal.Owner;
                }
            }
            return HomeRefusal.None;
        }

        HomeRefusal Place(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            if(!Seen(site,edit)) return HomeRefusal.Changed;
            // The panels of a shelter only come out of a kit.
            if(HomeShape.Fabric(edit.Kind)) return HomeRefusal.Changed;
            bool had=site.Parts.TryGetValue(edit.Key,out var old);
            byte state=(byte)(edit.State&(HomePart.Flipped|(HomeShape.Painted(edit.Kind)?HomePart.Paint:0)));
            if(had && old.Kind==edit.Kind && (old.State&(HomePart.Flipped|HomePart.Paint))==state) return HomeRefusal.Changed;
            if(site.Parts.Count==0 && (edit.Site!=0 || edit.Key!=HomeShape.Origin || !HomeShape.Legged(edit.Kind))) return HomeRefusal.Changed;
            var no=Test(site,edit,world);
            if(no==HomeRefusal.None) no=Pay(site,edit.Peer,HomeShape.Kg(edit.Kind)-HomeShape.Kg(old.Kind),world);
            if(no!=HomeRefusal.None) return no;
            site.Parts[edit.Key]=new HomePart(edit.Key,edit.Kind,state);
            Bear(site,world);
            return HomeRefusal.None;
        }

        // Would the rest still stand, and does nothing hang on it?
        internal HomeRefusal TestRemove(HomeSite site,ushort key,IHomeWorld world)
        {
            if(!site.Parts.TryGetValue(key,out var part)) return HomeRefusal.Changed;
            // What stands on the ground nearby still belongs to a home.
            if(Hung(site,key) || site.Parts.Count==1 && site.Fittings.Count>0) return HomeRefusal.Bearing;
            if(Celled(site,part,world)) return HomeRefusal.Cell;
            site.Parts.Remove(key);
            HomeShape.Support(site.Parts,k=>Grounded(site,k,world,true),probe);
            bool rests=Fell(site);
            site.Parts[key]=part;
            return rests?HomeRefusal.Bearing:HomeRefusal.None;
        }

        // A friend builds along at any time, but takes nothing down behind the
        // owner's back.
        internal static HomeRefusal Strips(HomeSite site,int peer,IHomeWorld world) =>
            peer==site.Owner || world.Present(site.Owner,site)?HomeRefusal.None:HomeRefusal.Absent;

        HomeRefusal Remove(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change)
        {
            if(!Seen(site,edit) || !site.Parts.TryGetValue(edit.Key,out var part)) return HomeRefusal.Changed;
            if(!world.Reaches(edit.Peer,site,HomeShape.Centre(edit.Key))) return HomeRefusal.Reach;
            var no=Strips(site,edit.Peer,world);
            if(no==HomeRefusal.None) no=TestRemove(site,edit.Key,world);
            if(no!=HomeRefusal.None) return no;
            site.Parts.Remove(edit.Key);
            Pay(site,edit.Peer,-HomeShape.Kg(part.Kind),world,!site.Standing && site.Fittings.Count==0);
            change.Kind=part.Kind;
            change.State=part.State;
            Bear(site,world);
            return HomeRefusal.None;
        }

        HomeRefusal Move(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            if(edit.Fitting!=0)
            {
                if(!site.Fittings.TryGetValue(edit.Fitting,out var fitting)) return HomeRefusal.Changed;
                var spot=edit.Spot;
                (spot.Id,spot.Kind,spot.State)=(fitting.Id,fitting.Kind,fitting.State);
                var bad=TestFit(site,spot,edit.Peer,world);
                if(bad!=HomeRefusal.None) return bad;
                site.Fittings[edit.Fitting]=spot;
                return HomeRefusal.None;
            }
            if(edit.Key==edit.From || !Seen(site,edit) || !site.Parts.TryGetValue(edit.From,out var part) || part.Kind!=edit.Kind) return HomeRefusal.Changed;
            if(Hung(site,edit.From)) return HomeRefusal.Bearing;
            if(Celled(site,part,world)) return HomeRefusal.Cell;
            var no=Test(site,edit,world);
            if(no!=HomeRefusal.None) return no;
            site.Parts.Remove(edit.From);
            site.Parts[edit.Key]=new HomePart(edit.Key,edit.Kind,(byte)(edit.State&HomePart.Flipped|part.State&(HomeShape.Painted(part.Kind)?HomePart.Paint:0)));
            Bear(site,world);
            return HomeRefusal.None;
        }

        // The six faces of a folded shelter, in the order they open: floor,
        // the wall that takes the wind, the others, the door and the roof.
        internal static HomePart[] Kit(ushort cell,int door,int windward)
        {
            var parts=new HomePart[6];
            int s=HomeShape.Storey(cell), n=0;
            parts[n++]=new HomePart(cell,HomeKind.FieldFloor);
            HomePart Side(int side) => new(HomeShape.Edge(cell,side,s),side==door?HomeKind.FieldDoor:HomeKind.FieldWall,
                (byte)(side is 0 or 1?HomePart.Flipped:0));
            if(windward==door) windward=(door+2)%4;
            parts[n++]=Side(windward);
            for(int side=0;side<4;side++) if(side!=windward && side!=door) parts[n++]=Side(side);
            parts[n++]=Side(door);
            parts[n]=new HomePart((ushort)(cell+(1<<10)),HomeKind.FieldRoof);
            return parts;
        }

        // Amount carries the side of the door, the side the wind is on and the
        // hundredths of a kWh that are missing from the reserve in the door.
        internal HomeRefusal TestBundle(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            if(!HomeShape.Legal(edit.Key) || HomeShape.Slot(edit.Key)!=HomeShape.Floor || HomeShape.Storey(edit.Key)+1>=HomeShape.Storeys) return HomeRefusal.Loose;
            if(site.Parts.Count+6>HomeShape.Parts) return HomeRefusal.Full;
            foreach(var part in Kit(edit.Key,edit.Amount&3,edit.Amount>>2&3))
                if(site.Parts.ContainsKey(part.Key)) return HomeRefusal.Room;
            var floor=edit;
            floor.Kind=HomeKind.FieldFloor;
            var no=Test(site,floor,world);
            return no!=HomeRefusal.None?no:world.Blocked(site,(ushort)(edit.Key+(1<<10)),HomeKind.FieldRoof);
        }

        HomeRefusal Bundle(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            if(edit.Site==0 && edit.Key!=HomeShape.Origin) return HomeRefusal.Changed;
            var no=TestBundle(site,edit,world);
            if(no!=HomeRefusal.None) return no;
            foreach(var part in Kit(edit.Key,edit.Amount&3,edit.Amount>>2&3)) site.Parts[part.Key]=part;
            Bear(site,world);
            return HomeRefusal.None;
        }

        // The cell of an untouched shelter that this panel belongs to.
        internal static bool Whole(HomeSite site,ushort key,out ushort cell)
        {
            cell=0;
            if(!site.Parts.TryGetValue(key,out var part) || !HomeShape.Fabric(part.Kind)) return false;
            Span<ushort> near=stackalloc ushort[2];
            int n=0, slot=HomeShape.Slot(key), s=HomeShape.Storey(key);
            if(slot==HomeShape.Floor) { near[n++]=key; if(s>0) near[n++]=(ushort)(key-(1<<10)); }
            else for(int side=0;side<2;side++) if(HomeShape.Beside(key,side,out var floor)) near[n++]=floor;
            for(int i=0;i<n;i++)
            {
                HomeKind Of(ushort k) => site.Parts.TryGetValue(k,out var p)?p.Kind:HomeKind.None;
                int doors=0, walls=0;
                for(int side=0;side<4;side++)
                {
                    var kind=Of(HomeShape.Edge(near[i],side,HomeShape.Storey(near[i])));
                    if(kind==HomeKind.FieldDoor) doors++;
                    else if(kind==HomeKind.FieldWall) walls++;
                }
                if(Of(near[i])!=HomeKind.FieldFloor || doors!=1 || walls!=3 || HomeShape.Storey(near[i])+1>=HomeShape.Storeys ||
                    Of((ushort)(near[i]+(1<<10)))!=HomeKind.FieldRoof) continue;
                cell=near[i];
                return true;
            }
            return false;
        }

        // All six panels come down together, if nothing else needs them.
        internal HomeRefusal TestFold(HomeSite site,ushort cell,IHomeWorld world)
        {
            var kit=Kit(cell,0,2);
            foreach(var part in kit)
            {
                if(Hung(site,part.Key)) return HomeRefusal.Bearing;
                if(Celled(site,site.Parts[part.Key],world)) return HomeRefusal.Cell;
            }
            if(site.Parts.Count==6 && site.Fittings.Count>0) return HomeRefusal.Bearing;
            Span<HomePart> kept=stackalloc HomePart[6];
            for(int i=0;i<6;i++) { kept[i]=site.Parts[kit[i].Key]; site.Parts.Remove(kit[i].Key); }
            HomeShape.Support(site.Parts,k=>Grounded(site,k,world,true),probe);
            bool rests=Fell(site);
            foreach(var part in kept) site.Parts[part.Key]=part;
            return rests?HomeRefusal.Bearing:HomeRefusal.None;
        }

        HomeRefusal Fold(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change)
        {
            if(!Seen(site,edit) || !Whole(site,edit.Key,out var cell)) return HomeRefusal.Changed;
            if(!world.Reaches(edit.Peer,site,HomeShape.Centre(edit.Key))) return HomeRefusal.Reach;
            var no=Strips(site,edit.Peer,world);
            if(no==HomeRefusal.None) no=TestFold(site,cell,world);
            if(no!=HomeRefusal.None) return no;
            foreach(var part in Kit(cell,0,2)) site.Parts.Remove(part.Key);
            change.Key=cell;
            if(!site.Standing) Pay(site,edit.Peer,0,world,site.Fittings.Count==0);
            Bear(site,world);
            return HomeRefusal.None;
        }

        internal HomeRefusal TestFit(HomeSite site,in HomeFitting spot,int peer,IHomeWorld world)
        {
            if(!HomeShape.Fitted(spot.Kind) || spot.Yaw>23 || spot.Mount>HomeMount.Ground) return HomeRefusal.Changed;
            if(!world.Reaches(peer,site,spot.Position)) return HomeRefusal.Reach;
            if(spot.Mount==HomeMount.Ground)
            {
                site.Plan(spot.Position,out double e,out double n);
                if(site.Lead(spot.Position,out _)>HomeShape.Reach) return HomeRefusal.Far;
                if(!world.Ground(site.Anchor.World,e,n,out float y) || Mathf.Abs(y-site.Anchor.Level-spot.Position.y)>.3f) return HomeRefusal.Loose;
                if(y<.25f) return HomeRefusal.Water;
            }
            else if(!HomeShape.Host(spot,out var host) || !site.Parts.TryGetValue(host,out var face) || face.Kind==HomeKind.Steps ||
                HomeShape.Doorway(face.Kind) || face.Kind==HomeKind.Window && spot.Mount==HomeMount.Wall) return HomeRefusal.Loose;
            else if(face.Kind is HomeKind.Roof or HomeKind.FieldRoof && spot.Kind!=HomeKind.Solar && HomeShape.Wired(spot.Kind)) return HomeRefusal.Loose;
            if(HomeShape.Stands(spot.Kind) && spot.Mount is HomeMount.Wall or HomeMount.Ceiling) return HomeRefusal.Loose;
            // The press lifts the ground that it stands on.
            if(spot.Kind==HomeKind.Press && spot.Mount!=HomeMount.Ground) return HomeRefusal.Loose;
            if(HomeShape.Yard(spot.Kind))
            {
                if(HomeShape.Skyward(spot.Kind) && Roofed(site,spot)) return HomeRefusal.Sky;
                var no=world.Standing(site,spot);
                if(no!=HomeRefusal.None) return no;
            }
            foreach(var other in site.Fittings.Values)
                if(other.Id!=spot.Id && HomeShape.Meets(spot,other)) return HomeRefusal.Room;
            foreach(var part in site.Parts.Values)
                if(HomeShape.Cuts(spot,part.Key,part.Kind) is var cut && cut!=HomeRefusal.None) return cut;
            return HomeShape.Stands(spot.Kind) && world.Trodden(site,spot)?HomeRefusal.Occupied:HomeRefusal.None;
        }

        // Another floor or roof over any corner of it.
        static bool Roofed(HomeSite site,in HomeFitting spot)
        {
            var bulk=HomeShape.Bulk(spot.Kind);
            foreach(var p in site.Parts.Values)
            {
                if(HomeShape.Slot(p.Key)!=HomeShape.Floor) continue;
                var at=HomeShape.Centre(p.Key)-spot.Position;
                if(at.y>.3f && Mathf.Abs(at.x)<1.5f+bulk.x*.8f && Mathf.Abs(at.z)<1.5f+bulk.z*.8f) return true;
            }
            return false;
        }

        HomeRefusal Fit(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change)
        {
            if(edit.Site==0) return HomeRefusal.Loose;
            if(site.Fittings.Count>=HomeShape.Fittings) return HomeRefusal.Full;
            var spot=edit.Spot;
            spot.Kind=edit.Kind;
            spot.State=edit.Kind==HomeKind.Lamp?HomeFitting.On:(byte)0;
            ushort id=1;
            while(site.Fittings.ContainsKey(id)) id++;
            spot.Id=id;
            var no=TestFit(site,spot,edit.Peer,world);
            // One panel speaks for the home.
            if(no==HomeRefusal.None && edit.Kind is HomeKind.Panel or HomeKind.PowerPost && site.Has(edit.Kind)) no=HomeRefusal.Single;
            if(no==HomeRefusal.None && edit.Kind==HomeKind.Dock)
            {
                int socket=site.FreeSocket(2);
                if(socket<0) no=HomeRefusal.Sockets;
                spot.State=HomeShape.Socket(0,socket);
            }
            if(no==HomeRefusal.None) no=Pay(site,edit.Peer,HomeShape.Kg(edit.Kind),world);
            if(no!=HomeRefusal.None) return no;
            site.Fittings[id]=spot;
            if(edit.Kind==HomeKind.Locker) site.Lockers[id]=new ItemStore(ItemStore.Locker);
            change.Fitting=id;
            return HomeRefusal.None;
        }

        HomeRefusal Unfit(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change)
        {
            if(!site.Fittings.TryGetValue(edit.Fitting,out var fitting) || fitting.Kind!=edit.Found) return HomeRefusal.Changed;
            if(!world.Reaches(edit.Peer,site,fitting.Position)) return HomeRefusal.Reach;
            if(Strips(site,edit.Peer,world) is var no && no!=HomeRefusal.None) return no;
            if(site.Lockers.TryGetValue(edit.Fitting,out var locker) && !locker.Empty) return HomeRefusal.LockerFull;
            if(Celled(site,fitting,world)) return HomeRefusal.Cell;
            if(fitting.Kind==HomeKind.PowerPost && !site.Cable.Free) return HomeRefusal.Plugged;
            site.Fittings.Remove(edit.Fitting);
            site.Lockers.Remove(edit.Fitting);
            change.Kind=fitting.Kind;
            Pay(site,edit.Peer,-HomeShape.Kg(fitting.Kind),world,!site.Standing && site.Fittings.Count==0);
            return HomeRefusal.None;
        }

        // Anyone may open a door or a lamp. Only the owner's crew may lock.
        HomeRefusal SetState(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change)
        {
            if(edit.Fitting!=0)
            {
                if(!site.Fittings.TryGetValue(edit.Fitting,out var fitting) || fitting.Kind!=HomeKind.Lamp || edit.State>HomeFitting.On) return HomeRefusal.Changed;
                if(!world.Reaches(edit.Peer,site,fitting.Position)) return HomeRefusal.Reach;
                fitting.State=change.State=edit.State;
                site.Fittings[edit.Fitting]=fitting;
                return HomeRefusal.None;
            }
            if(!site.Parts.TryGetValue(edit.Key,out var part) || !HomeShape.Doorway(part.Kind)) return HomeRefusal.Changed;
            if(!world.Reaches(edit.Peer,site,HomeShape.Centre(edit.Key))) return HomeRefusal.Reach;
            byte next=(byte)(part.State&~(HomePart.Open|HomePart.Locked)|edit.State&(HomePart.Open|HomePart.Locked));
            bool crew=world.MayBuild(edit.Peer,site.Owner);
            if(!crew && (((next^part.State)&HomePart.Locked)!=0 || part.Is(HomePart.Locked) && (next&HomePart.Open)!=0)) return HomeRefusal.Owner;
            part.State=change.State=next;
            site.Parts[edit.Key]=part;
            return HomeRefusal.None;
        }

        internal static string Clean(string name)
        {
            if(name==null) return "";
            var text=new System.Text.StringBuilder(HomeSite.NameLimit);
            foreach(char c in name)
                if(text.Length<HomeSite.NameLimit && Typed(c) && !(c==' ' && (text.Length==0 || text[^1]==' '))) text.Append(c);
            return text.ToString().TrimEnd();
        }
        internal static bool Typed(char c) => c is >='A' and <='Z' or >='a' and <='z' or >='0' and <='9' or ' ' or '-' or '\'' or '.';

        HomeRefusal Rename(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            if(edit.Site==0) return HomeRefusal.Changed;
            site.Name=Clean(edit.Name);
            return HomeRefusal.None;
        }

        // Positive amounts go from the ship to the home. Only the owner loads the
        // other way, or a friend would fly off with the house.
        HomeRefusal Haul(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            site.Plan(Vector3.zero,out double e,out double n);
            if(edit.Site==0 || !stores.ContainsKey(edit.Peer) || !world.ShipNear(edit.Peer,site.Anchor.World,e,n)) return HomeRefusal.Reach;
            if(edit.Amount<0 && edit.Peer!=site.Owner) return HomeRefusal.Owner;
            int kg=edit.Amount>0?Math.Min(edit.Amount,stores[edit.Peer]):-Math.Min(-edit.Amount,site.Stock);
            if(kg==0) return HomeRefusal.Stock;
            stores[edit.Peer]-=kg;
            site.Stock+=kg;
            return HomeRefusal.None;
        }

        // The ship on the cable is mended with building stock. Its own pilot
        // knows the damage and puts it right once the stock is paid.
        HomeRefusal Repair(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            if(edit.Site==0 || edit.Amount<=0 || !site.Cable.Plugged || site.Cable.Ship!=edit.Peer) return HomeRefusal.Changed;
            if(!world.Present(edit.Peer,site)) return HomeRefusal.Reach;
            return Pay(site,edit.Peer,edit.Amount,world);
        }

        // What the presses have finished. The yard holds only so much.
        internal const int Heap=5000;
        internal static int Yield(HomeSite site)
        {
            int kg=Math.Clamp(site.Power.Harvest(),0,Math.Max(0,Heap-site.Stock));
            site.Stock+=kg;
            return kg;
        }

        // The plug and the lever. Everyone may use them, like a door. State is
        // the lever as the asker saw it, or as their ship would like it.
        HomeRefusal Cable(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change)
        {
            if(edit.Site==0 || !site.Find(HomeKind.PowerPost,out var post)) return HomeRefusal.Changed;
            ref var cable=ref site.Cable;
            bool near=world.Reaches(edit.Peer,site,post.Position);
            var ask=(CableAsk)(edit.Amount&3);
            int ship=edit.Amount>>2;
            change.Key=(ushort)ask;
            change.State=0;
            switch(ask)
            {
                case CableAsk.Take:
                    if(!cable.Free) return HomeRefusal.Changed;
                    if(!near) return HomeRefusal.Reach;
                    foreach(var other in sites) if(other.Cable.Carrier==edit.Peer) return HomeRefusal.Cable;
                    cable.Carrier=edit.Peer;
                    return HomeRefusal.None;
                case CableAsk.Connect:
                    if(cable.Carrier!=edit.Peer || edit.State>(byte)HomeLever.ToShip) return HomeRefusal.Changed;
                    foreach(var other in sites) if(other.Cable.Ship==ship) return HomeRefusal.Port;
                    if(!world.AtPort(edit.Peer,ship,site)) return HomeRefusal.Reach;
                    cable=new HomeCable { Carrier=-1, Ship=ship, Lever=(HomeLever)edit.State, Count=(byte)(cable.Count+1) };
                    return HomeRefusal.None;
                case CableAsk.Stow:
                    if(cable.Free) return HomeRefusal.Changed;
                    if(cable.Carrier!=edit.Peer && !near && !(cable.Plugged && world.AtPort(edit.Peer,cable.Ship,site))) return HomeRefusal.Reach;
                    Reel(site);
                    return HomeRefusal.None;
                default:
                    if(!cable.Plugged || (byte)cable.Lever!=edit.FoundState || edit.State>(byte)HomeLever.ToShip) return HomeRefusal.Changed;
                    if(!near) return HomeRefusal.Reach;
                    cable.Lever=(HomeLever)edit.State;
                    if(cable.Lever!=HomeLever.ToShip) site.Power.Unplug();
                    return HomeRefusal.None;
            }
        }

        static void Reel(HomeSite site)
        {
            site.Power.Unplug();
            site.Cable=new HomeCable { Carrier=-1, Ship=-1, Count=site.Cable.Count };
        }

        // The ship moved off or the pilot walked too far. Nothing breaks.
        internal void Release(HomeSite site,CableEnd why)
        {
            if(site.Cable.Free) return;
            Reel(site);
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.Cable, Key=(ushort)CableAsk.Stow, State=(byte)why });
        }

        // Bought at a terminal. The racks of a ship hold what it came with.
        internal int Restock(int peer,int kg)
        {
            int room=Math.Clamp(Issued-Stock(peer),0,kg);
            if(stores.ContainsKey(peer)) stores[peer]+=room;
            return room;
        }

        // Thirty kilograms of stock folded into one more shelter.
        internal bool Pack(int peer)
        {
            if(Stock(peer)<Items.KitKg) return false;
            stores[peer]-=Items.KitKg;
            return true;
        }

        internal static string Explain(HomeRefusal why) => why switch
        {
            HomeRefusal.Stock=>"Not enough stock", HomeRefusal.Reach=>"Out of reach", HomeRefusal.Steep=>"Too steep",
            HomeRefusal.Water=>"Too close to the water", HomeRefusal.GroundHigh=>"Ground too high here", HomeRefusal.Tree=>"Tree in the way",
            HomeRefusal.Rock=>"Rock in the way", HomeRefusal.Ship=>"Too close to the ship", HomeRefusal.Loose=>"Nothing holds it up",
            HomeRefusal.Bearing=>"Something rests on this", HomeRefusal.Occupied=>"Someone is standing there",
            HomeRefusal.Owner=>"Somebody else's home", HomeRefusal.LockerFull=>"Empty the locker first",
            HomeRefusal.Changed=>"That had already changed", HomeRefusal.Room=>"No room here", HomeRefusal.Full=>"This home is complete",
            HomeRefusal.Homes=>"Four homes on this world already", HomeRefusal.Pack=>"No room in the pack",
            HomeRefusal.Far=>"Too far from the home", HomeRefusal.Sky=>"Needs open sky", HomeRefusal.Cell=>"Take the fuel cell out first",
            HomeRefusal.Single=>"This home has one already", HomeRefusal.Sockets=>"No more sockets in this home", HomeRefusal.Cable=>"You hold a cable already",
            HomeRefusal.Port=>"This ship is already connected", HomeRefusal.Plugged=>"Stow the ship cable first",
            HomeRefusal.Doorway=>"In the way of the door", HomeRefusal.Absent=>"Only while its owner is here", _=>""
        };
    }
}
