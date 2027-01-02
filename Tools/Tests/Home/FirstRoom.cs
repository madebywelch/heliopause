using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public readonly partial struct LandingSite
    {
        internal static void CheckStart(uint seed,LandingSite ship)
        {
            var p=places[seed-1];
            if(ship.East!=p.x || ship.North!=p.z) throw new InvalidOperationException($"Landing fallback at {seed}");
        }
    }

    sealed partial class IslandStream
    {
        // As GeneratedOverlap, but reuse the immutable footprints within each fresh start.
        internal sealed class StartRocks
        {
            readonly Groundwork work=new(null);
            readonly Dictionary<(int,int),List<Vector3>> tiles=new();
            readonly List<Crag> crags=new();

            internal void Reset(double e,double n,float range)
            {
                tiles.Clear();
                crags.Clear();
                int Cell(double x) => (int)Math.Floor(x/CragRule.Side);
                for(int j=Cell(n-range);j<=Cell(n+range);j++)
                for(int i=Cell(e-range);i<=Cell(e+range);i++) CragRule.Lay(i,j,crags);
                crags.RemoveAll(c=>LandingSite.Clear(c.east,c.north,c.Reach) ||
                    LavaTubes.Around(0,c.east,c.north,c.Reach+6).active);
            }

            internal bool At(double e,double n,float r,HomeSite built=null)
            {
                foreach(var c in crags)
                {
                    double dx=c.east-e,dz=c.north-n;
                    if(dx*dx+dz*dz<=(r+c.Reach)*(r+c.Reach)) return true;
                }
                int Tile(double x) => (int)Math.Floor(x/Side);
                double pad=r+Overhang;
                for(int j=Tile(n-pad);j<=Tile(n+pad);j++)
                for(int i=Tile(e-pad);i<=Tile(e+pad);i++)
                {
                    if(!tiles.TryGetValue((i,j),out var list)) tiles[(i,j)]=list=new(work.Generate(0,i,j));
                    if(!Touches(list,e-i*Side,n-j*Side,r)) continue;
                    if(built==null) return true;
                    foreach(var rock in list)
                    {
                        double x=i*Side+(double)rock.x,z=j*Side+(double)rock.z;
                        if((x-e)*(x-e)+(z-n)*(z-n)<=(r+rock.y)*(r+rock.y) && !built.KeepsClear(x,z,rock.y)) return true;
                    }
                }
                return false;
            }
        }
    }

    // Tools/Tests/Home/run.py --starts. No scene, save, stock or crafting simulation.
    // Coordinates in the search and CSV are horizontal metres relative to Swift.
    internal sealed class FirstRoom : IHomeWorld
    {
        readonly IslandStream.StartRocks rocks=new();
        readonly List<FloraField.StandingTrunk> trees=new();
        readonly FloraHistory history=new();
        readonly ShipType swift=ShipType.Swift;
        LandingSite ship;
        Vector2 iron,centre,door,post;
        Vector3 port;
        HomeSite built;
        HomeLedger ledger;
        float eye;
        static Vector2 Flat(Vector3 p) => new(p.x,p.z);
        Vector2 Offset(double e,double n) => new((float)(e-ship.East),(float)(n-ship.North));
        Vector3 Local(HomeSite site,Vector3 p)
        {
            var q=site.Local(ship.East+p.x,ship.North+p.z);
            return new(q.x,p.y-site.Anchor.Level,q.y);
        }
        Vector2 At(HomeSite site,Vector3 p)
        {
            site.Plan(p,out double e,out double n);
            return Offset(e,n);
        }
        public bool Ground(int world,double e,double n,out float y) => HomeField.TerrainHeight(world,e,n,out y);
        bool Height(Vector2 p,out float y) => Ground(0,ship.East+p.x,ship.North+p.y,out y);
        bool Rock(Vector2 p,float r) => rocks.At(ship.East+p.x,ship.North+p.y,r,built);
        bool Tree(Vector2 p,float r)
        {
            foreach(var t in trees)
                if((Offset(t.East,t.North)-p).sqrMagnitude<=Pow(t.Radius+r,2)) return true;
            return false;
        }
        HomeRefusal Obstacle(HomeSite site,Vector3 point,HomeField.Block box,float radius)
        {
            var p=At(site,point);
            var delta=new Vector3(p.x,site.Anchor.Level+point.y-ship.Deck,p.y);
            if(HomeField.Over(swift,Quaternion.Inverse(ship.Pose)*delta)) return HomeRefusal.Ship;
            if(radius>0 && Rock(p,radius)) return HomeRefusal.Rock;
            foreach(var t in trees)
                if((Offset(t.East,t.North)-p).sqrMagnitude<36 &&
                    HomeClearance.Trunk(box,site.Local(t.East,t.North),t.Bottom-site.Anchor.Level,t.Top-site.Anchor.Level,t.Radius))
                    return HomeRefusal.Tree;
            return HomeRefusal.None;
        }
        public HomeRefusal Blocked(HomeSite s,ushort key,HomeKind kind)
        {
            var b=HomeField.Bounds(key,kind);
            return Obstacle(s,b.Centre,HomeField.PartClearance(b,kind),key==HomeShape.Origin?1.5f:0);
        }
        public HomeRefusal Standing(HomeSite s,in HomeFitting f) =>
            Obstacle(s,f.Position,HomeField.YardClearance(f),HomeShape.Bulk(f.Kind).x*.6f);
        // Only the kit must be placed from the ore. The player walks to each later fitting.
        public bool Reaches(int peer,HomeSite s,Vector3 p) => built!=null ||
            (At(s,p)-iron).sqrMagnitude+Pow(s.Anchor.Level+p.y+1.2f-(eye-1.7f),2)<=15.5f*15.5f;
        public bool MayBuild(int peer,int owner) => peer==owner;
        public bool ShipNear(int peer,int world,double e,double n) => Offset(e,n).magnitude<=HomeLedger.Hose;
        public bool Celled(int slot) => false;
        public bool Trodden(HomeSite site,in HomeFitting spot) => false;
        public bool Present(int peer,HomeSite site) => true;
        public HomeRefusal AtPort(int peer,int id,HomeSite s) =>
            s.CableOutlet(out var f) && Vector3.Distance(Local(s,port),HomeField.Outlet(f))<=HomeCable.Length?
                HomeRefusal.None:HomeRefusal.ShortCable;

        bool Place(HomeFitting f) => ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=built.Id,
            Revision=built.Revision, Kind=f.Kind, Spot=f },this,out _)==HomeRefusal.None;

        bool Furnace()
        {
            var f=new HomeFitting { Kind=HomeKind.Furnace, Mount=HomeMount.Floor };
            for(int yaw=0;yaw<360;yaw+=90)
            {
                var p=Quaternion.Euler(0,yaw,0)*Vector3.back*(HomeShape.Cell/2-HomeShape.Bulk(f.Kind).z-.02f);
                f.Set(HomeBuild.Within(built,f.Kind,p,yaw,p+Vector3.up*.2f),yaw);
                if(Place(f)) return true;
            }
            return false;
        }

        // Steepest terrain triangle at the same 25 samples used by HomeLedger.Relief.
        float Slope()
        {
            float up=1;
            for(int i=-2;i<=2;i++)
            for(int j=-2;j<=2;j++)
            {
                built.Plan(new Vector3(i*.75f,0,j*.75f),out double e,out double n);
                if(OceanWorld.TryLand(e,n,out _,out var normal)) up=Min(up,normal.y);
            }
            return Acos(Clamp01(up))*Rad2Deg;
        }

        HomeRefusal Ask(CableAsk ask,HomeLever lever=HomeLever.Off) => ledger.Commit(new HomeEdit { Action=HomeAction.Cable,
            Site=built.Id, Amount=(int)ask, State=(byte)lever },this,out _);

        bool PlugIn() => Ask(CableAsk.Take)==HomeRefusal.None && Ask(CableAsk.Connect,HomeLever.FromShip)==HomeRefusal.None && built.Cable.Plugged;

        bool Connect(out float lead,out float cable)
        {
            lead=cable=float.PositiveInfinity;
            var f=new HomeFitting { Kind=HomeKind.PowerPost, Mount=HomeMount.Ground };
            var socket=Local(built,port);
            // Sample the segment towards the deck first, then fan out around obstructions.
            var toward=centre-Flat(port);
            float angle=Atan2(toward.x,toward.y)*Rad2Deg;
            // Try nearer sockets first. If none can connect, record a legal post
            // and the span rejected by Connect, including on distant starts.
            int first=Max(4,FloorToInt(toward.magnitude-HomeShape.Reach-HomeShape.Cell/Sqrt(2)));
            for(int d=first;d<=Max(HomeCable.Length,toward.magnitude+5);d++)
            for(int turn=0;turn<24;turn++)
            {
                var p=port+Quaternion.Euler(0,angle+15*((turn+1)/2)*(turn%2==0?1:-1),0)*Vector3.forward*d;
                var q=Local(built,p);
                if(built.Lead(q,out _)>HomeShape.Reach+.1f || Abs(q.x)<2.5f && Abs(q.z)<2.5f ||
                    (Flat(p)-door).sqrMagnitude<9 || !Height(Flat(p),out float y)) continue;
                q.y=y-built.Anchor.Level;
                f.Set(q,0);
                float span=Vector3.Distance(socket,HomeField.Outlet(f));
                if(d<=HomeCable.Length && span>HomeCable.Length || !Place(f)) continue;
                post=At(built,f.Position);
                lead=built.Lead(f.Position,out _);
                cable=span;
                return PlugIn();
            }
            return false;
        }

        // A route is a chain of dry boot positions, not a straight sight line.
        // Search a metre grid, sampling every half step and the final approach.
        bool Walk(bool toIron=false)
        {
            var end=iron;
            if(!toIron)
            {
                if(!HomeField.Flight(this,built,Vector3.back*1.5f,Vector3.back,out int steps,out _,out float going)) return false;
                end=At(built,Vector3.back*(1.64f+(steps+.35f)*going));
            }
            var start=Flat(ship.Pose*(swift.Side.Sill+swift.Side.Out*4.1f));
            var seen=new HashSet<Vector2Int>();
            var open=new SortedSet<(float score,int x,int z,float height)>();
            bool Foot(Vector2 p,out float h)
            {
                h=0;
                if(Abs(p.x)<swift.Size.x/2+.3f && Abs(p.y)<swift.Size.z/2+.3f ||
                    (p-iron*.5f).magnitude>iron.magnitude*.5f+24) return false;
                if(!toIron)
                {
                    if((p-post).sqrMagnitude<.8f) return false;
                    var q=built.Local(ship.East+p.x,ship.North+p.y);
                    if(Abs(q.x)<1.8f && Abs(q.y)<1.8f && !(Abs(q.x)<.7f && q.y<=-1.5f)) return false;
                }
                double e=ship.East+p.x,n=ship.North+p.y;
                if(Rock(p,.34f) || Tree(p,.34f) || !OceanWorld.TryLand(e,n,out float deck,out var up) || up.y<Cos(50*Deg2Rad)) return false;
                h=deck+LandingGear.Feet[0].y;
                return h>OceanWorld.Waterline(e,n);
            }
            bool Cross(Vector2 p,float y,Vector2 q,out float h)
            {
                h=0;
                return Foot((p+q)/2,out float mid) && Abs(y-mid)<=SoilMotor.Step &&
                    Foot(q,out h) && Abs(mid-h)<=SoilMotor.Step;
            }
            if((!toIron && !Foot(end,out _)) || !Foot(start,out float first)) return false;
            open.Add((0,0,0,first));
            seen.Add(Vector2Int.zero);
            while(open.Count>0 && seen.Count<6000)
            {
                var next=open.Min;
                open.Remove(next);
                var p=start+new Vector2(next.x,next.z);
                if(toIron && (end-p).sqrMagnitude<=9) return true;
                if(!toIron && (end-p).sqrMagnitude<=1 && Cross(p,next.height,end,out _)) return true;
                for(int k=0;k<4;k++)
                {
                    var cell=new Vector2Int(next.x+(k==0?1:k==1?-1:0),next.z+(k==2?1:k==3?-1:0));
                    var q=start+(Vector2)cell;
                    if(seen.Contains(cell) || !Cross(p,next.height,q,out float h)) continue;
                    seen.Add(cell);
                    open.Add(((q-end).sqrMagnitude,cell.x,cell.y,h));
                }
            }
            return false;
        }

        string Survey(uint seed)
        {
            ship=LandingSite.Find(seed);
            LandingSite.CheckStart(seed,ship);
            Survey(ship,seed,out string row);
            return row;
        }

        // The landing bake must try alternate headings if the first clear door
        // cannot connect directly. The separate post comes later in the quest.
        // Allow a whole cell for the offset from the kit centre to the socket.
        internal const float MaxSpan=HomeCable.Length+HomeBuild.Reach+HomeShape.Cell;
        internal bool PoweredStart(LandingSite landing) => Survey(landing,0,out _);

        bool Survey(LandingSite landing,uint seed,out string best)
        {
            best=null;
            ship=landing;
            var ore=Strata.AroundLanding(ship.East,ship.North,true);
            if(ore.Iron>150) throw new InvalidOperationException($"No iron at {seed}");
            iron=Offset(ore.Rust.East,ore.Rust.North);
            port=ship.Pose*swift.Port.Contact+Vector3.up*ship.Deck;
            if((iron-Flat(port)).magnitude>MaxSpan) return false;
            if(!Height(iron,out eye) || eye<=OceanWorld.Waterline(ore.Rust.East,ore.Rust.North)) return false;
            eye+=1.7f;
            double e=ship.East+iron.x*.5,n=ship.North+iron.y*.5;
            float radius=ore.Iron*.5f+34;
            rocks.Reset(e,n,radius+24);
            FloraField.SolidTrunks(0,e,n,radius,history,(_,x,z,r)=>rocks.At(x,z,r),trees);
            trees.RemoveAll(t=>LandingSite.Clear(t.East,t.North,t.Radius));

            // The pilot has to reach the mark before placing the shelter.
            built=null;
            if(!Walk(toIron:true)) return false;
            string prefix=FormattableString.Invariant($"{seed},{ship.East},{ship.North},{iron.x:F2},{iron.y:F2},{ore.Iron:F2}");
            best=prefix+",,,,,,,0,,,,0,,,,,0,0,no green preview";
            // Optimistic bound even if the player could aim the full 15 m. Add the
            // half diagonal to the nearer corner and the outlet offset from the post.
            float gap=(iron-Flat(port)).magnitude-(15+HomeShape.Cell/Sqrt(2)+HomeShape.Reach+HomeCable.Length+.1f);
            bool tooFar=gap>0;
            int score=0;
            var draft=new HomeSite();
            float bearing=Round(Atan2(port.x-iron.x,port.z-iron.y)*Rad2Deg/5)*5;
            // Aim back towards the ship first, within both the 15 m brief and the actual ray.
            for(int d=11;d>=4;d--)
            for(int k=0;k<24;k++)
            {
                built=null;
                float yaw=Repeat(bearing+15*((k+1)/2)*(k%2==0?1:-1),360);
                centre=iron+Flat(Quaternion.Euler(0,yaw,0)*Vector3.forward)*d;
                if(!Height(centre,out float ground) || d*d+Pow(ground-eye,2)>HomeBuild.Reach*HomeBuild.Reach) continue;
                draft.Anchor=new HomeAnchor { East=ship.East+centre.x, North=ship.North+centre.y, Heading=yaw };
                if(!HomeLedger.Relief(draft,HomeShape.Origin,this,out float low,out float high)) continue;
                draft.Anchor.Level=high+HomeShape.LowLeg+.01f;
                // Local -Z faces the pilot, as in HomeBuild.Sides.
                var kit=new HomeEdit { Action=HomeAction.Bundle, Anchor=draft.Anchor, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor, Amount=2 };
                ledger=new HomeLedger { Creative=true };
                if(!draft.Anchor.Valid || ledger.TestBundle(draft,kit,this)!=HomeRefusal.None ||
                    ledger.Commit(kit,this,out var site)!=HomeRefusal.None) continue;
                built=site;
                door=At(site,Vector3.back*1.5f);
                bool rock=Rock(door,2),tree=Tree(door,2);
                if(rock || tree || !PlugIn() || Ask(CableAsk.Stow)!=HomeRefusal.None) continue;
                bool oven=Furnace();
                site.CableOutlet(out var socket);
                float direct=Vector3.Distance(Local(site,port),HomeField.Outlet(socket));
                if(direct>HomeCable.Length) continue;
                post=new Vector2(float.NaN,float.NaN);
                bool connected=Connect(out float lead,out float cable);
                bool clear=!rock && !tree;
                int rank=1+(clear?16:0)+(oven?8:0)+(connected?4:0);
                if(rank+2<=score) continue;
                bool walk=Walk();
                if(walk) rank+=2;
                if(rank>score)
                {
                    score=rank;
                    string why=!clear?"door":!oven?"furnace":!connected?
                        (tooFar?"beyond combined reach":"post or cable"):
                        !walk?"walk":"pass";
                    best=prefix+FormattableString.Invariant($",{centre.x:F2},{centre.y:F2},{yaw},{d},{high-low:F3},{Slope():F2},1,{rock},{tree},{direct:F2},{oven},{post.x:F2},{post.y:F2},{lead:F2},{cable:F2},{connected},{walk},{why}");
                    if(rank==31) return true;
                }
                // Even the nearest corner at maximum reach cannot span this gap.
                if(clear && oven && walk && tooFar) return false;
            }
            return false;
        }

        static void CheckDoorReach()
        {
            var draft=new HomeSite();
            foreach(float gap in new[]{HomeCable.Length-.25f,HomeCable.Length+.25f})
            foreach(int side in new[]{0,2})
            {
                var local=draft.Local(0,gap);
                var contact=new Vector3(local.x,1,local.y);
                var pending=HomeSite.DoorOutlet(HomeLedger.KitDoor(HomeShape.Origin,side));
                var preview=HomeField.CableReach(contact,pending);
                var placed=new HomeSite { Anchor=draft.Anchor };
                foreach(var part in HomeLedger.Kit(HomeShape.Origin,side,2)) placed.Parts.Add(part.Key,part);
                if(!placed.CableOutlet(out var actual) || HomeField.Outlet(actual)!=HomeField.Outlet(pending) ||
                    preview!=HomeField.CableReach(contact,actual) ||
                    preview!=(side==0?HomeRefusal.None:HomeRefusal.ShortCable) || draft.Parts.Count!=0)
                    throw new InvalidOperationException($"Shelter cable preview disagrees at {gap} m, door side {side}");
            }
        }

        public static void Run()
        {
            try
            {
                OceanWorld.World=0;
                Fleet.Select(ShipType.Swift);
                CheckDoorReach();
                ReliefMap.Use(LandingSite.PreviewTerrain);
                CragRule.Trial=(0,0,200000);
                var test=new FirstRoom();
                using var csv=File.CreateText(Path.Combine(Environment.GetEnvironmentVariable("OUT"),"rooms.csv"));
                csv.WriteLine("seed,east,north,ironX,ironZ,ironM,roomX,roomZ,yaw,previewM,floorReliefM,maxSlopeDeg,green,doorRock2m,doorTrunk2m,doorCableM,furnace,postX,postZ,leadM,cableM,connected,walk,result");
                int pass=0;
                for(uint seed=1;seed<=LandingSite.Clearings.Length;seed++)
                {
                    var row=test.Survey(seed);
                    csv.WriteLine(row);
                    csv.Flush();
                    if(row!=null && row.EndsWith(",pass")) pass++;
                    if(seed%16==0) Debug.Log($"FIRST {pass}/{seed} passed");
                }
                if(pass==0 || pass!=LandingSite.Clearings.Length) throw new InvalidOperationException($"Only {pass} powered starts");
                Debug.Log("PASS first rooms completed");
            }
            finally { CragRule.Trial=null; GroundLedger.Release(); ReliefMap.Use(0); }
        }
    }
}
