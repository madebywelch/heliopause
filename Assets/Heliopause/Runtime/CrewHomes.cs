using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // The end of a cable on a guest's ship. Both sides only ever send the total
    // since the plug went in. What is lost on the way was paid for already, so
    // a dropped link can lose energy and never make any.
    internal sealed class HomeLink
    {
        internal const double Ceiling=HomePower.CableKW*1.1;
        internal byte Count;
        internal float At;
        // kWh: given by the ship, taken by it, sent to it and what it has room for.
        internal double Given, Taken, Sent, Room, Want; // Want is in kW.

        // What a guest still has to put into its pack.
        internal double Due => Math.Max(0,Sent-Taken);
        // Room in a guest's pack, less what is still on its way there.
        internal double Free => Math.Max(0,Room-Due);

        // The host books what a ship says it gave, no faster than a cable
        // carries it. Whatever is over that is not owed later either.
        internal double Book(double given,double taken,double room,double seconds)
        {
            double moved=Math.Clamp(given-Given,0,Ceiling*Math.Max(0,seconds)/3600);
            Given=Math.Max(Given,given);
            Taken=Math.Clamp(taken,Taken,Math.Max(Taken,Sent));
            Room=room;
            return moved;
        }

        internal void Hear(double sent,double want)
        {
            Sent=Math.Max(Sent,sent);
            Want=want;
        }
    }

    // The host keeps the only list of homes. Guests ask for one edit and hear
    // either one word or the few parts that changed. Rooms, legs, steps and
    // light are worked out again on every machine.
    internal sealed partial class CrewHomes : CrewReplica
    {
        internal enum Kind : byte { Request, Refused, Done, Site, Gone, Stock, Locker, Ask, Grant, Power, Moved, Order, Answer, Got, Bring, Fire, Robots, Build, Receipt, Waits, BedRefused, Workshop, WorkshopHistory, BuyPrint, PrintReceipt, ChargeRobot, RobotPaid, TipBox, Tipped, CheckLocker }
        const float Patience=1.5f;

        // What the others were last told about one home.
        internal sealed class Told
        {
            internal readonly Dictionary<ushort,HomePart> Parts=new();
            internal readonly Dictionary<ushort,HomeField.DoorMotion> Doors=new();
            internal readonly Dictionary<ushort,HomeFitting> Fittings=new();
            internal readonly Dictionary<ushort,int> Lockers=new();
            internal string Name;
            internal float Level, At, Runoff;
            internal int Stock, Owner;
            internal bool Known, Racked, Extended, Fresh, Approaching, Replaying;
            internal readonly List<ushort> Orders=new();
            internal byte[] Waits; // Null while nothing waits.
            internal readonly Dictionary<ushort,int> Crews=new();
            internal (int world,double east,double north)? Location;
            internal readonly HashSet<int> Nearby=new(), RobotListeners=new();
            internal readonly Deliveries<byte[]> Power=new();
            internal readonly Dictionary<ushort,Deliveries<MakerState>> Fires=new();

            internal void Leave(int peer)
            {
                if(!Nearby.Remove(peer)) return;
                RobotListeners.Remove(peer);
                Power.Remove(peer);
                foreach(var fire in Fires.Values) fire.Remove(peer);
            }
        }

        readonly Dictionary<ushort,Told> told=new();
        readonly Dictionary<ushort,HomeLedger.HomeChange> dirty=new();
        readonly Dictionary<int,int> stock=new();
        readonly List<ushort> gone=new();
        // Taken down during this session. Somebody may have had no line then.
        readonly HashSet<ushort> razed=new();

        readonly Dictionary<ushort,HomeLink> links=new();
        const float Every=1, Report=.5f, Range=2000;
        readonly Dictionary<int,(int world,double latitude,double longitude)> decks=new();
        readonly List<CrewPilot> movedDecks=new();
        float waiting;
        readonly HomeLedger Ledger;
        readonly IHomeWorld world;

        // A listener has no local deck. Resolve each request against the latest
        // pilot and deck frames, in the flat metres used by HomeSite.Plan.
        internal sealed class ServerWorld : IHomeWorld
        {
            readonly CrewSession crew;
            readonly HomeLedger ledger;
            readonly List<FloraField.StandingTrunk> trunks=new();
            internal ServerWorld(CrewSession crew,HomeLedger ledger) => (this.crew,this.ledger)=(crew,ledger);

            public bool Ground(int world,double east,double north,out float height) =>
                HomeField.TerrainHeight(world,east,north,out height);
            public bool MayBuild(int peer,int owner) => crew.Pilot(peer)!=null;
            public bool Celled(int slot) => crew.Get<CrewCells>().Ledger.At(CellPlace.Home,-1,slot)!=null;

            static bool Here(in CrewFrame f,int world) =>
                f.World==world && !f.Orbit && !f.Lost && CrewCoordinates.Valid(f);

            static Vector3 Local(HomeSite site,in CrewFrame deck,Vector3 point)
            {
                var p=deck.Rotation.normalized*point;
                var origin=Place.Of(deck);
                var flat=site.Local(origin.East+p.x,origin.North+p.z);
                return new Vector3(flat.x,(float)(origin.Level+p.y-site.Anchor.Level),flat.y);
            }

            bool Feet(int peer,HomeSite site,out Vector3 feet)
            {
                feet=default;
                if(crew.Pilot(peer) is not CrewPilot pilot || pilot.Frame.Lost ||
                    crew.Pilot(pilot.Aboard) is not CrewPilot deck || !Here(deck.Frame,site.Anchor.World)) return false;
                feet=Local(site,deck.Frame,pilot.Frame.Feet);
                return true;
            }

            public bool Reaches(int peer,HomeSite site,Vector3 local) =>
                Feet(peer,site,out var feet) && (local+Vector3.up*1.2f-feet).sqrMagnitude<=15.5f*15.5f;
            public bool Beside(int peer,HomeSite site,Vector3 local,float reach) =>
                Feet(peer,site,out var feet) && (feet+Vector3.up*.9f-local).sqrMagnitude<=reach*reach;
            public bool Present(int peer,HomeSite site) => Feet(peer,site,out var feet) && feet.sqrMagnitude<120*120;
            public bool AtStock(int peer,HomeSite site) => Feet(peer,site,out var p) && HomeField.AtStock(site,p);
            public bool ShipAtFeet(int peer) => CrewHomes.ShipAtFeet(crew,peer,this);
            public bool ShipNear(int peer,int world,double east,double north) =>
                crew.Pilot(peer) is CrewPilot ship && Here(ship.Frame,world) && ship.FreightLanded &&
                FreightRoute.Offset(world,ship.Frame.Latitude,ship.Frame.Longitude,east,north).magnitude<=HomeLedger.Hose;

            public bool TransferArray(int peer,HomeSite site,in HomeFitting array,bool pack)
            {
                site.Plan(array.Position,out double east,out double north);
                return ShipNear(peer,site.Anchor.World,east,north) && crew.Get<CrewCrane>().TransferArray(peer,pack);
            }

            bool NearShip(HomeSite site,Vector3 point)
            {
                site.Plan(point,out double east,out double north);
                foreach(var ship in crew.Pilots)
                {
                    ref var f=ref ship.Frame;
                    if(!f.Landed || !Here(f,site.Anchor.World)) continue;
                    var offset=FreightRoute.Offset(f.World,f.Latitude,f.Longitude,east,north);
                    var delta=new Vector3(offset.x,(float)(site.Anchor.Level+point.y-f.Altitude),offset.y);
                    if(HomeField.Over(ship.Hull,Quaternion.Inverse(f.Rotation.normalized)*delta)) return true;
                }
                return false;
            }

            static bool Rock(HomeSite site,Vector3 point,float radius)
            {
                site.Plan(point,out double east,out double north);
                return OceanWorld.OverlapsRock(site.Anchor.World,east,north,radius);
            }

            HomeRefusal Clearance(HomeSite site,HomeField.Block volume,bool solids)
            {
                int world=site.Anchor.World;
                site.Plan(volume.Centre,out double east,out double north);
                FloraField.SolidTrunks(world,east,north,volume.Half.magnitude,crew.Flora,OceanWorld.OverlapsRock,trunks);
                foreach(var tree in trunks)
                    if(HomeClearance.Trunk(volume,site.Local(tree.East,tree.North),tree.Bottom-site.Anchor.Level,
                        tree.Top-site.Anchor.Level,tree.Radius)) return HomeRefusal.Tree;

                if(!solids) return HomeRefusal.None;
                foreach(var other in ledger.Sites)
                {
                    if(other.Id==site.Id || other.Anchor.World!=world) continue;
                    var at=other.Local(east,north);
                    var box=volume;
                    box.Centre=new Vector3(at.x,site.Anchor.Level-other.Anchor.Level+volume.Centre.y,at.y);
                    box.Turn=Quaternion.Euler(0,site.Anchor.Heading-other.Anchor.Heading,0)*volume.Turn;
                    if(HomeClearance.Solid(this,other,box)) return HomeRefusal.Room;
                }
                return HomeRefusal.None;
            }

            public HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind)
            {
                var block=HomeField.Bounds(key,kind);
                bool floor=HomeShape.Slot(key)==HomeShape.Floor;
                if(floor && HomeShape.Storey(key)<=HomeShape.Ground+1 && NearShip(site,block.Centre)) return HomeRefusal.Ship;
                if(floor && HomeShape.Storey(key)<=HomeShape.Ground && Rock(site,HomeShape.Centre(key),1.5f)) return HomeRefusal.Rock;
                if((!floor || block.Centre.y>.3f) && Occupied(site,block.Centre-Vector3.up*block.Half.y,
                    block.Turn,new Vector3(block.Half.x,block.Half.y*2,block.Half.z))) return HomeRefusal.Occupied;
                // The preview ignores all home colliders under its shared root for parts.
                return Clearance(site,HomeField.PartClearance(block,kind),false);
            }

            public HomeRefusal Standing(HomeSite site,in HomeFitting spot)
            {
                if(NearShip(site,spot.Position)) return HomeRefusal.Ship;
                if(spot.Mount==HomeMount.Ground && Rock(site,spot.Position,HomeShape.Bulk(spot.Kind).x*.6f)) return HomeRefusal.Rock;
                return Clearance(site,HomeField.YardClearance(spot),spot.Mount==HomeMount.Ground);
            }

            public HomeRefusal Paves(HomeSite site,in HomeFitting spot,PadWork pad)
            {
                for(int i=0;i<9;i++)
                {
                    var point=PadWork.Probe(spot,i);
                    if(NearShip(site,point)) return HomeRefusal.Ship;
                    if(Rock(site,point,1.3f)) return HomeRefusal.Rock;
                }
                return Clearance(site,HomeField.PadClearance(spot,pad),true);
            }

            public bool Trodden(HomeSite site,in HomeFitting spot) =>
                Occupied(site,HomeShape.Bed(spot.Kind)?new Vector3(spot.Position.x,HomeShape.Low(spot),spot.Position.z):spot.Position,
                    spot.Rotation,HomeShape.Bulk(spot.Kind)*(HomeShape.Bed(spot.Kind)?1:.92f));

            bool Occupied(HomeSite site,Vector3 at,Quaternion turn,Vector3 bulk)
            {
                foreach(var pilot in crew.Pilots)
                {
                    if(!pilot.Frame.Outside || !Feet(pilot.Peer,site,out var feet)) continue;
                    var p=Quaternion.Inverse(turn)*(feet-at);
                    if(p.y<bulk.y && p.y>-1.8f && Mathf.Abs(p.x)<bulk.x+.3f && Mathf.Abs(p.z)<bulk.z+.3f) return true;
                }
                return false;
            }

            readonly RobotWay ways=new();
            readonly List<Vector2> turns=new();

            public HomeRefusal CheckBay(HomeSite site,in HomeFitting charger)
            {
                var ground=HomeField.BayGround(this,site,charger,out var centre,out var bulk);
                if(Occupied(site,centre,charger.Rotation,bulk)) return HomeRefusal.Occupied;
                if(ground!=HomeRefusal.None) return ground;
                if(NearShip(site,centre)) return HomeRefusal.BayBlocked;
                foreach(var f in site.Fittings.Values)
                    if(f.Id!=charger.Id && HomeShape.Meets(charger,f)) return HomeRefusal.BayBlocked;
                return HomeRefusal.None;
            }

            public bool CanReserve(HomeSite site)
            {
                // One new dock or order, including its route and a newly sealed room.
                // Existing orders can still move onto a rack or take a longer way home.
                int growth=128+site.Orders.Count*HomeCode.RoomBytes;
                foreach(var c in site.Crews.Values)
                    foreach(var u in c.Units)
                        if(u.Out || site.Queued.HasValue)
                            growth+=4*(RobotWay.Most-u.Way.Length)+HomeCode.RoomBytes;
                return Encode(site,default,null,null,true).Length+growth<=CrewSession.HomeBytes;
            }

            bool Passes(HomeSite site,Vector2 at,ushort id)
            {
                var point=new Vector3(at.x,0,at.y);
                site.Plan(point,out double east,out double north);
                if(!Ground(site.Anchor.World,east,north,out float height) || height<.2f) return false;
                point.y=height-site.Anchor.Level;
                return RobotWay.ClearYard(site,at,id,point.y) && !NearShip(site,point);
            }

            public HomeRefusal Worker(HomeSite site,ushort key,RobotUnit recall,out RobotCrew chosen,out int index,out Vector2[] way)
            {
                bool Free(Vector2 at,ushort id) => Passes(site,at,id);
                Vector2[] Back(ushort id,Vector2 from,Vector2 to) =>
                    ways.Find(from,to,p=>Free(p,id),turns)?turns.ToArray():null;
                var why=HomeField.ChooseWorker(site,key,recall,ways,turns,Free,Back,out chosen,out index,out way);
                // Busy can mean a paid queue entry. Check a route from a busy bay
                // before accepting it, but never dispatch that robot twice.
                if(why!=HomeRefusal.Busy || site.OrderIndex(key)>=0) return why;
                var later=HomeField.ChooseWorker(site,key,null,ways,turns,Free,Back,out _,out _,out _,preview:true);
                return later==HomeRefusal.None?HomeRefusal.Busy:later;
            }

            internal void Builders(HomeLedger ledger,HomeSite site,float dt)
            {
                HomeLedger.Seek(site,this,dt);
                foreach(var c in site.Crews.Values)
                {
                    var bay=site.Fittings[c.Id];
                    for(int i=0;i<c.Units.Length;i++)
                    {
                        var u=c.Units[i];
                        if(u.Out) Step(ledger,site,c,bay,i,u,dt);
                        c.Stand(i,bay);
                    }
                }
            }

            // A trip changes who is docked. Keep power current during orders so
            // a returning builder cannot charge for the time it spent outside.
            // An order that waits for anything but a charge needs no power steps.
            internal static bool WorkingBuilders(HomeSite site)
            {
                foreach(var c in site.Crews.Values) if(!c.Idle) return true;
                return site.Queued.HasValue && site.Power.CanReady(site);
            }

            internal static bool Awake(HomeSite site,bool visited)
            {
                bool awake=visited || WorkingBuilders(site);
                if(awake && site.Dozing) site.Rest=0;
                site.Dozing=!awake;
                return awake;
            }

            bool FrameClear(HomeSite site,in HomePart part)
            {
                if(!site.Parts.TryGetValue(part.Key,out var now) || !part.Alike(now)) return false;
                var block=HomeField.Bounds(part.Key,part.Kind);
                foreach(var pilot in crew.Pilots)
                    if(pilot.Frame.Outside && Feet(pilot.Peer,site,out var feet) && HomeField.InSwing(block,part,feet)) return false;
                return Blocked(site,part.Key,part.Kind)==HomeRefusal.None;
            }

            void Step(HomeLedger ledger,HomeSite site,RobotCrew c,in HomeFitting bay,int i,RobotUnit u,float dt)
            {
                if(!u.Compiled) RobotPlan.Compile(u,i,bay,default,null);
                var leg=u.Legs[u.Leg];
                bool frame=u.Task==RobotTask.Frame;
                bool last=u.Leg+1==u.Legs.Count;
                if(u.Held && (u.Retry-=dt)>0) return;
                void Hold()
                {
                    u.Retry=.5f;
                    u.Pace=0;
                    if(!u.Held) { u.Held=true; c.Revision++; }
                }
                if(frame && (last || leg.Kind==RobotLeg.Sort.Weld) && !FrameClear(site,u.Frame))
                {
                    Hold();
                    return;
                }
                if(u.Time<leg.Seconds)
                {
                    if(u.Held) { u.Held=false; c.Revision++; }
                    u.Pace=Mathf.MoveTowards(u.Pace,1,dt*3);
                    u.Advance(leg,dt,out float before,out float share);
                    if(leg.Kind==RobotLeg.Sort.Take && before<RobotModel.Lifted && share>=RobotModel.Lifted)
                    {
                        u.Laden=true;
                        c.Revision++;
                    }
                    if(leg.Kind==RobotLeg.Sort.Lay && before<RobotModel.Laid && share>=RobotModel.Laid)
                    {
                        u.Laden=false;
                        c.Revision++;
                    }
                    if(u.Time<leg.Seconds) return;
                }
                if(!last) { u.NextLeg(leg); return; }
                if(!frame)
                {
                    u.Begin(RobotTask.Parked);
                    c.Revision++;
                    return;
                }
                // Keep the last leg encodable until there is a way back.
                u.Time=leg.Seconds;
                var paid=u.Frame;
                if(Worker(site,paid.Key,u,out _,out _,out var back)!=HomeRefusal.None)
                {
                    Hold();
                    return;
                }
                HomeLedger.Dispatch(site,paid,c,i,back,true);
                ledger.FinishFrame(site,paid);
            }

            HomeRefusal Port(int ship,HomeSite site,out Vector3 port)
            {
                port=default;
                if(crew.Pilot(ship) is not CrewPilot pilot || !Here(pilot.Frame,site.Anchor.World) ||
                    !pilot.Frame.Landed || pilot.Frame.Afloat || pilot.Frame.Velocity.sqrMagnitude>.09f) return HomeRefusal.Unsettled;
                if(!site.CableOutlet(out var post)) return HomeRefusal.Reach;
                port=Local(site,pilot.Frame,pilot.Hull.Port.Contact);
                return (port-HomeField.Outlet(post)).magnitude<=HomeCable.Length?HomeRefusal.None:
                    pilot.Hull==ShipType.Swift?HomeRefusal.SwiftTooFar:HomeRefusal.ShortCable;
            }

            public HomeRefusal AtPort(int peer,int ship,HomeSite site)
            {
                if(crew.Get<CrewWells>()?.PumpAt(ship)==true) return HomeRefusal.Port;
                var why=Port(ship,site,out var port);
                if(why!=HomeRefusal.None) return why;
                return Beside(peer,site,port,PowerPort.Reach+1.2f)?HomeRefusal.None:HomeRefusal.Reach;
            }

            readonly List<HomeAir.Door> openings=new();

            readonly List<ushort> finished=new();

            bool InDoor(HomeSite site,ushort key,float radius)
            {
                var at=HomeShape.Centre(key);
                foreach(var pilot in crew.Pilots)
                    if(pilot.Frame.Outside && Feet(pilot.Peer,site,out var feet) && HomeField.DoorMotion.Near(feet-at,radius)) return true;
                return false;
            }

            void Doors(HomeLedger ledger,HomeSite site,Told last,float dt)
            {
                openings.Clear();
                foreach(var part in site.Parts.Values)
                    if(HomeShape.Doorway(part.Kind) && !part.Framed && part.Is(HomePart.Open) && !last.Doors.ContainsKey(part.Key))
                        last.Doors.Add(part.Key,new HomeField.DoorMotion());

                // Closing changes the ledger. Walk the moving doors separately from the panels.
                finished.Clear();
                foreach(var (key,door) in last.Doors)
                {
                    if(!site.Parts.TryGetValue(key,out var part) || part.Framed || !HomeShape.Doorway(part.Kind))
                    {
                        finished.Add(key);
                        continue;
                    }
                    bool open=part.Is(HomePart.Open), automatic=site.Power.Closes(part);
                    float radius=door.Radius(open,automatic);
                    if(door.Step(open,automatic,radius>0 && InDoor(site,key,radius),site.Power.Live,dt)) ledger.CloseBehind(site,key);
                    if(door.Aperture>0)
                        openings.Add(new HomeAir.Door { A=site.Side(key,0), B=site.Side(key,1), Aperture=door.Aperture });
                    else finished.Add(key);
                }
                foreach(var key in finished) last.Doors.Remove(key);
            }

            // Feet can be kilometres from the ship. Sort once per publish on the
            // unwrapped axis of HomeSite.Local, then check the actual 3D distance.
            readonly List<(double east,CrewPilot pilot)> walkers=new();

            internal void TrackWalkers()
            {
                walkers.Clear();
                foreach(var pilot in crew.Pilots)
                {
                    if(!pilot.Frame.Outside || pilot.Frame.Lost || crew.Pilot(pilot.Aboard) is not CrewPilot deck ||
                        (uint)deck.Frame.World>=OceanWorld.WorldCount || !Here(deck.Frame,deck.Frame.World)) continue;
                    walkers.Add((Place.Of(deck.Frame).East+(deck.Frame.Rotation.normalized*pilot.Frame.Feet).x,pilot));
                }
                walkers.Sort((a,b)=>a.east.CompareTo(b.east));
            }

            bool Attended(HomeSite site,Told last,float range)
            {
                foreach(int peer in last.Nearby)
                    if(crew.Pilot(peer) is CrewPilot pilot && HomeField.Nearby(crew,pilot,site,range)) return true;
                double east=site.Anchor.East;
                int lo=0, hi=walkers.Count;
                while(lo<hi)
                {
                    int mid=(lo+hi)/2;
                    if(walkers[mid].east<east-range) lo=mid+1;
                    else hi=mid;
                }
                for(int i=lo;i<walkers.Count && walkers[i].east<=east+range;i++)
                    if(Feet(walkers[i].pilot.Peer,site,out var feet) && feet.sqrMagnitude<range*range) return true;
                return false;
            }

            const double Interval=.25;
            const int Batch=64;
            internal const int ReplayLimit=7*Batch;
            readonly List<(HomeSite site,Told last,bool live)> approaches=new();
            readonly List<(HomeSite site,Told last)> sleeping=new();
            int cursor, sleeper, remaining;
            double published;

            // Requests can arrive before the first publish after reconnect. Allow
            // the ordinary fraction of a tick since a completed publish only.
            public bool Ready(HomeSite site) => double.IsNaN(site.Epoch) ||
                published-site.Epoch<Interval && BinarySystem.Time-site.Epoch<2*Interval;

            internal void Begin()
            {
                TrackWalkers();
                published=BinarySystem.Time;
                remaining=ReplayLimit;
                approaches.Clear();
                sleeping.Clear();
            }

            internal void Run(CrewHomes homes,HomeSite site,Told last)
            {
                Watch(ledger,site);
                if(double.IsNaN(site.Epoch) || published<site.Epoch) site.Clock(published,crew.WeatherTime);
                double gap=published-site.Epoch;
                bool replaying=last.Replaying;
                last.Replaying=false;
                if(gap<Interval) return;
                bool live=site.Cable.Plugged || Attended(site,last,HomeField.Working);
                if(!Awake(site,live || last.Approaching && last.Nearby.Count>0))
                {
                    // Keep unattended work in small batches, behind every arrival.
                    // Leave already ancient gaps to the usual settlement on return.
                    if(gap>=4 && (replaying || gap<=2*3600+Interval))
                    {
                        last.Replaying=true;
                        sleeping.Add((site,last));
                    }
                    return;
                }
                // Keep regular ticks and connected ships independent of the backlog.
                // Waiting in line must not push a two-hour return onto coarse settlement.
                bool settle=site.Cable.Plugged?gap>5:!replaying && gap>2*3600+Interval;
                if(site.Cable.Plugged || gap<2*Interval || settle)
                {
                    Produce(site,last,live,settle?0:(int)(gap/Interval),site.Cable.Plugged?homes.RoomOf(site):0);
                    return;
                }
                last.Replaying=true;
                if(live && Attended(site,last,40))
                    Replay(site,last,true,ReplayLimit);
                else approaches.Add((site,last,live));
            }

            // Finish a close arrival first. Rotate the first distant home each
            // publish so a crowd approaching together shares the remaining steps.
            internal void Finish()
            {
                for(int i=0;i<approaches.Count && remaining>0;i++)
                {
                    if(cursor>=approaches.Count) cursor=0;
                    var (site,last,live)=approaches[cursor++];
                    Replay(site,last,live,Batch);
                }
                // At 15 Hz, 300 sleeping homes accrue 80 steps per publish.
                // Eight four-second batches cover 128, still inside ReplayLimit.
                for(int i=0;i<Math.Min(8,sleeping.Count) && remaining>0;i++)
                {
                    if(sleeper>=sleeping.Count) sleeper=0;
                    var (site,last)=sleeping[sleeper++];
                    Replay(site,last,false,Batch);
                }
            }

            void Replay(HomeSite site,Told last,bool live,int limit)
            {
                if(remaining==0) return;
                int steps=Math.Min(Math.Min(limit,remaining),(int)((published-site.Epoch)/Interval));
                Produce(site,last,live,steps,0);
                remaining-=steps;
            }

            void Produce(HomeSite site,Told last,bool live,int steps,double room)
            {
                double now=published, weather=crew.WeatherTime, gap=now-site.Epoch;
                HomeField.Wire(site,crew.Get<CrewCells>().Ledger);
                // Time away from a sleeping home is not observed clearance.
                Doors(ledger,site,last,live?Mathf.Min((float)gap,.5f):0);
                site.Machines(openings);
                // Bound very long skips and never bill a newly attached ship for time away.
                if(steps==0)
                {
                    var sky=new HomeSky(HomePower.Spot(site),now,(float)weather);
                    Atmosphere(site,last,sky,out float ambient,out float fresh);
                    float share=site.Power.Settle(site,now,weather,server:true);
                    site.Air.CatchUp(gap,ambient,openings,share,fresh);
                    HomeLedger.Yield(site);
                    last.Approaching=false;
                    return;
                }
                Advance(site,last,now,weather,steps,room,live);
                if(now-site.Epoch<Interval) last.Approaching=last.Replaying=false;
            }

            static void Atmosphere(HomeSite site,Told last,in HomeSky sky,out float ambient,out float fresh)
            {
                var at=HomePower.Spot(site);
                var gas=WorldAtmosphere.Sample(at.World,at.Height,sky.PressureSeverity);
                ambient=gas.PressureKPa;
                float oxygen=100*gas.OxygenKPa/OutsideAir.SeaLevel;
                last.Fresh=!sky.Foul && OutsideAir.Ambient(at.World,oxygen,ambient,last.Fresh);
                fresh=last.Fresh?Mathf.Min(100,oxygen):0;
            }

            // Keep the fractional remainder on the site clock. A visit must not
            // change the sample times, the last part of a smelt or the lamp bill.
            internal void Advance(HomeSite site,Told last,double now,double weather,int budget,double room,bool live=true)
            {
                var at=HomePower.Spot(site);
                while(now-site.Epoch>=Interval && budget-- > 0)
                {
                    double end=site.Epoch+Interval, seconds=weather-(now-end);
                    bool present=now-end<Interval;
                    var sky=new HomeSky(at,end,(float)seconds);
                    Atmosphere(site,last,sky,out float ambient,out float fresh);
                    foreach(var furnace in site.Furnaces.Values) furnace.ServerTime=end;
                    var load=HomeField.Loads(site,true,end);
                    if(live && present) foreach(var pilot in crew.Pilots)
                    {
                        if(!pilot.Frame.Outside || !Feet(pilot.Peer,site,out var feet)) continue;
                        var state=crew.Get<CrewGear>().For(pilot.Peer);
                        HomeField.Person(ref load,site.Air.At(site.RoomAt(feet+Vector3.up*.35f)),state.OnSuit,state.Refilling);
                    }
                    HomeField.Produce(ledger,site,sky,load,Interval,room,(float)Interval,ref last.Runoff);
                    site.Power.ServerChargers(site,(float)Interval);
                    site.Air.Step(Interval,ambient,openings,site.Power.Share,fresh);
                    site.Clock(end,seconds);
                }
            }

            void Watch(HomeLedger ledger,HomeSite site)
            {
                ref var cable=ref site.Cable;
                if(cable.Plugged)
                {
                    if(Port(cable.Ship,site,out var port)==HomeRefusal.None) cable.Spot=port;
                    else ledger.Release(site,CableEnd.Left);
                }
                else if(cable.Carrier>=0)
                {
                    if(crew.Pilot(cable.Carrier)?.Frame is { Outside:true, Seated:false } &&
                        Feet(cable.Carrier,site,out var feet) && site.CableOutlet(out var post) &&
                        (feet+Vector3.up-HomeField.Outlet(post)).magnitude<=HomeCable.Length+2.5f) cable.Spot=feet;
                    else ledger.Release(site,CableEnd.Stretched);
                }
            }
        }

        internal bool ShipConnected(int ship)
        {
            var sites=Ledger.Sites;
            for(int i=0;i<sites.Count;i++) if(sites[i].Cable.Ship==ship) return true;
            return false;
        }

        internal CellRefusal Socket(int peer,int slot,float reach)
        {
            if(!HomeField.Seat(Ledger,slot,out var site,out var seat) || !world.Ready(site)) return CellRefusal.Moved;
            return world.Beside(peer,site,seat.position,reach)?CellRefusal.None:CellRefusal.Reach;
        }

        internal CrewHomes(CrewSession crew,Expedition game):base(crew,game)
        {
            Ledger=game?.Home.Ledger??new HomeLedger();
            world=game==null?new ServerWorld(crew,Ledger):game.Home;
            if(game==null)
            {
                Homes.Ledger=Ledger;
                Ledger.Changed+=Note;
                return;
            }
            Ledger.Clear();
            // Crews saved before they kept homes have no stock on record. They go on with full racks.
            Ledger.Provision(crew.LocalPeer,crew.RestoringFlight?HomeLedger.Issued:FirstStock);
            if(!crew.IsHost) return;
            packCredit[crew.LocalPeer]=Items.KitKg;
            // Friends visit the host's own world, with the homes that stand in it.
            if(crew.HomesHere is { Present:true } saved)
            {
                HomeRecord.Restore(saved,Ledger,crew.LocalPeer,game.Home);
                game.Home.Rebase();
            }
            Ledger.Changed+=Note;
        }

        // A listener has no captain to inherit the homes. Peer numbers
        // survive in the same journal and still own their original sites.
        [Serializable]
        internal sealed class ServerHomes
        {
            public HomeRecord Record;
            public int[] Owners;

            internal static ServerHomes Capture(HomeLedger ledger)
            {
                var record=HomeRecord.Capture(ledger,0,visitorLimit:int.MaxValue);
                var owners=new int[record.Sites.Length];
                for(int i=0;i<ledger.Sites.Count;i++) owners[i]=ledger.Sites[i].Owner;
                return new ServerHomes { Record=record, Owners=owners };
            }

            internal void Restore(HomeLedger ledger,IHomeWorld world)
            {
                if(Record?.Present!=true || Record.Sites==null || Owners?.Length!=Record.Sites.Length)
                    throw new InvalidDataException("Invalid crew homes");
                HomeRecord.Restore(Record,ledger,0,world);
                for(int i=0;i<Owners.Length;i++)
                    if(ledger.Find((ushort)Record.Sites[i].Id) is HomeSite site) site.Owner=Owners[i];
            }
        }

        GroundJournal journal;
        internal void OpenJournal(GroundJournal file)
        {
            if(file.Crew.TakeHomes() is string saved)
                JsonUtility.FromJson<ServerHomes>(saved).Restore(Ledger,world);
            journal=file;
            kept=Time.unscaledTime;
        }

        internal void KeepServerHomes()
        {
            if(journal==null) return;
            foreach(int peer in guests.Keys) Remember(peer);
            var image=ServerHomes.Capture(Ledger);
            journal.Commit(w=>CrewGroundBook.WriteHomes(w,JsonUtility.ToJson(image)));
            kept=Time.unscaledTime;
            saveLockers=false;
        }

        // What a ship brings when nobody has seen its pilot before.
        int FirstStock => game==null || Ledger.Creative?HomeLedger.Issued:Expedition.PoorStock;

        // Also the homes in the save of a session that has no solo world.
        internal HomeRecord ForChange()
        {
            game.Home.Settle();
            foreach(int peer in guests.Keys) Remember(peer);
            var record=HomeRecord.Capture(Ledger,crew.LocalPeer,game.Home);
            record.Stock=HomeRecord.Racks(record.Stock,HomeRecord.Kits(game.Pack.Store.Slots));
            return record;
        }

        public override void Dispose()
        {
            if(tipping!=null) tipping.TippingPending=false;
            if(pocket>=0)
            {
                game.Pack.Store.Reserved=-1;
                game.Pack.ContinueBatch(false);
            }
            if(BuyingPrint) ReturnBars();
            if(Building!=0 && requested.Action is HomeAction.Repack or HomeAction.Craft) game.Pack.Store.Reserved=-1;
            if(game==null && Homes.Ledger==Ledger) Homes.Ledger=null;
            if(!crew.IsHost) return;
            Ledger.Changed-=Note;
            foreach(int peer in guests.Keys) Remember(peer);
            // A session with homes of its own wrote them with its last save.
            if(game!=null && !crew.OwnHomes) Journey.KeepHomes(game,false);
        }

        // One line for whoever picks up the builder.
        internal string Keeping => !crew.IsHost?"What you build here stays with the host's world":
            crew.OwnHomes?"Homes are kept with this session":"Homes are kept in your solo flight";

        // What every guest had in the ship is kept with the world, or leaving and
        // coming back would load it anew.
        readonly Dictionary<int,(string id,int kits)> guests=new();
        readonly Dictionary<int,int> parted=new();
        // A delayed Gear report must not replace the pack count saved with
        // the ledger debit. The visitor stamps the first settled pack.
        readonly Dictionary<int,long> awaitingHold=new();
        internal void HoldBalance(int actor,long number,int kits,int ship)
        {
            if(guests.TryGetValue(actor,out var guest))
            {
                guests[actor]=(guest.id,kits);
                awaitingHold[actor]=number;
                Remember(actor);
                Send(Holding(ship,Ledger.Stock(ship)),actor);
            }
            Remember(ship);
            if(!crew.OwnHomes && actor!=crew.LocalPeer) Journey.KeepHomes(game,false);
        }

        void Remember(int peer)
        {
            if(guests.TryGetValue(peer,out var guest) && guest.id?.Length>0 && Ledger.Provisioned(peer) && !Ledger.PrintDebits.ContainsKey(guest.id))
                Ledger.Visitors[guest.id]=HomeRecord.VisitorBalance(Ledger.Stock(peer),guest.kits);
        }
        const float Keep=60;
        float kept;
        void Note(HomeSite site,HomeLedger.HomeChange change)
        {
            dirty[site.Id]=change;
            if(game!=null && change.Action==HomeAction.Cable && site.Cable.Plugged && site.Cable.Ship!=crew.LocalPeer)
            {
                site.Cable.GuestPilot=crew.LockerPilot(site.Cable.Ship);
                if(game.Home.Port(site,site.Cable.Ship,out var port)) site.Cable.Spot=port;
            }
        }

        // The first pose is the assigned berth. Allow the guest to load their
        // saved flight and report the parked ship before testing the old plug.
        readonly List<(HomeSite site,int peer,string pilot,float until)> returningShips=new();
        void RestoreCables()
        {
            for(int i=returningShips.Count-1;i>=0;i--)
            {
                var (site,peer,pilot,until)=returningShips[i];
                if(site.Cable.Lies && site.Cable.GuestPilot==pilot && Ledger.Find(site.Id)==site)
                {
                    if(Time.unscaledTime<until)
                    {
                        if(!game.Home.ReturningPort(site,peer,out var port) ||
                            (port-site.Cable.Spot).sqrMagnitude>4) continue;
                        Ledger.ReturnShip(site,peer,port);
                    }
                    else site.Cable.GuestPilot=null;
                }
                returningShips.RemoveAt(i);
            }
        }

        // A stock change in a builder tick must travel with its racks.
        // A home nobody has seen yet will go out whole.
        internal void Racked(HomeSite site)
        {
            if(told.TryGetValue(site.Id,out var last)) last.Racked=true;
        }

        // A guest has one question open at a time.
        internal bool Busy => tipping!=null || Building!=0 || pocket>=0 || Time.unscaledTime<waiting;
        internal bool LockerBusy => Busy || order.open || crew.Returning || crew.Get<CrewWells>() is { Operating:true };
        internal bool AwaitingLocker => pocket>=0;
        internal int Building { get; private set; }
        byte[] pending;
        HomeEdit requested;
        float retry;
        readonly Dictionary<int,(int number,byte[] reply,int returned)> receipts=new();
        internal (int order,int kg) Overflow { get; private set; }

        // A pickup can fill the last pocket in transit. The first pack without
        // those bars credits the stock. A replay of that pack credits nothing.
        internal void Overflowed(int peer,int number,int kg)
        {
            if(!receipts.TryGetValue(peer,out var last) || last.number!=number || kg>last.returned) return;
            Ledger.Provision(peer,Ledger.Stock(peer)+kg);
            last.returned=0;
            receipts[peer]=last;
        }

        internal bool Settled(int peer,int number) => receipts.TryGetValue(peer,out var last) && last.number==number;
        static bool ByHand(HomeAction action) => action is HomeAction.Place or HomeAction.Remove or HomeAction.Set or
            HomeAction.Unpack or HomeAction.Repack or HomeAction.Frame or HomeAction.Move or HomeAction.Strip or HomeAction.Section or HomeAction.DeployArray;
        static bool Numbered(in HomeEdit edit) => ByHand(edit.Action) || edit.Action is HomeAction.Craft or HomeAction.Print or HomeAction.Oil or HomeAction.PackArray or HomeAction.TakeBread ||
            edit.Action==HomeAction.ShipOrder && edit.State==(byte)HomeShipOrder.Request.StartTurnstone;

        // A guest hears later if the host says no.
        internal HomeRefusal Request(in HomeEdit edit)
        {
            if(crew.IsHost) return Ledger.Commit(edit,world,out _);
            if(Busy) return edit.Action is HomeAction.TakeBread or HomeAction.Craft?HomeRefusal.Busy:HomeRefusal.None;
            if(Numbered(edit))
            {
                if(order.open || crew.Returning || (edit.Action is HomeAction.Oil or HomeAction.TakeBread) && (crew.Get<CrewMakers>()?.Asking==true || crew.Get<CrewWells>().Dipping!=0)) return HomeRefusal.Busy;
                // Keep the receiving pocket empty until the numbered reply arrives.
                if(edit.Action is HomeAction.Repack or HomeAction.Craft)
                {
                    if(game.Pack.Store.Reserved>=0 || crew.Get<CrewMakers>()?.Asking==true || crew.Get<CrewWells>().Dipping!=0) return HomeRefusal.Busy;
                    game.Pack.Store.Reserved=edit.State;
                }
                Building=++orders;
                if(Building==0) Building=++orders;
                requested=edit;
                var request=Encode(edit);
                pending=Pack(w=> { w.Write((byte)Kind.Build); w.Write(Building); w.Write(game.Pack.Store.Open); w.Write(request); });
                // Publish this pack ahead of the edit, even if it changed in the same tick.
                crew.Get<CrewGear>().Tick(0,true);
                SendBuild();
                return HomeRefusal.None;
            }
            waiting=Time.unscaledTime+Patience;
            Send(Encode(edit),0);
            return HomeRefusal.None;
        }

        HomeRefusal CommitRequest(in HomeEdit edit,ItemStore pack=null)
        {
            if(edit.Action==HomeAction.TakeBread)
            {
                var site=Ledger.Find(edit.Site);
                if(game==null || pack==null || site==null || site.Revision!=edit.Revision ||
                    !site.Fittings.TryGetValue(edit.Fitting,out var bed) || bed.Kind!=HomeKind.SandBed ||
                    game.FoundersAt(site.Id,bed.Id) is not string id) return HomeRefusal.Changed;
                if(!game.Home.AtBed(edit.Peer,site,bed)) return HomeRefusal.Reach;
                return game.TakeBread(id,pack);
            }
            // The listener only runs frame trips. Both numbered purchases and
            // ordinary requests must stop before the ledger takes their goods.
            if(world is ServerWorld && (edit.Action is HomeAction.Strip or HomeAction.Section or HomeAction.ShipOrder ||
                edit.Action==HomeAction.Place && edit.Kind is HomeKind.Pad or HomeKind.Greenhouse))
                return HomeRefusal.BuilderUnavailable;
            return Ledger.Commit(edit,world,out _,pack,carry:false);
        }

        // The captain runs the printer and holds its bars. Building keeps this
        // pack and the printer free of competing orders until the host answers.
        int printing;
        HomeCost heldPack, heldShip;
        internal bool BuyingPrint => printing!=0;

        internal int PaidPrint;

        // Keep runs before Dispose, and also during a retry. Return the reserved
        // bars only in the snapshot. The live pack still owes them to this order.
        internal void SavePrint(JourneyRecord state)
        {
            state.Stay.PaidPrint=PaidPrint;
            if(!BuyingPrint) return;
            var pack=new ItemStore(ItemStore.Pack);
            var ship=new ItemStore(ItemStore.Ship);
            if(!pack.Load(state.Pack) || !ship.Load(state.Stores)) return;
            HomeLedger.Shift(pack,ship,heldPack);
            HomeLedger.Shift(ship,pack,heldShip);
            state.Pack=pack.Slots;
            state.Stores=ship.Slots;
        }

        // A live retry keeps its receipt. After a permanent departure the first
        // restored pack tells us whether the captain actually started the job.
        internal void ConfirmPrint(int peer,int paid,ItemStack[] pack)
        {
            if(!guests.TryGetValue(peer,out var guest) || string.IsNullOrEmpty(guest.id) ||
                !Ledger.PrintDebits.TryGetValue(guest.id,out var debit)) return;
            bool live=Settled(peer,debit.number);
            if(live && paid!=debit.number) return;
            if(!live && paid==debit.number) Ledger.Provision(peer,debit.paid);
            Ledger.PrintDebits.Remove(guest.id);
            guests[peer]=(guest.id,HomeRecord.Kits(pack));
            Remember(peer);
        }

        internal bool BuyPrint(int recipe)
        {
            if(crew.IsHost || crew.Visiting || Busy || order.open || crew.Returning ||
                crew.Get<CrewMakers>().Asking || crew.Get<CrewWells>().Dipping!=0) return false;
            printing=recipe;
            requested=default;
            do Building=++orders; while(Building==0 || Building==PaidPrint);
            var price=Print.Table[recipe-1].Price;
            var bars=price-new HomeCost(price.Blocks);
            heldShip=bars.Beyond(HomeLedger.Bars(game.Pack.Store,null));
            heldPack=bars-heldShip;
            HomeLedger.Shift(game.Pack.Store,game.Stores,default(HomeCost)-bars);
            pending=Pack(w=> { w.Write((byte)Kind.BuyPrint); w.Write(Building); w.Write((byte)recipe); });
            crew.Get<CrewGear>().Tick(0,true);
            SendBuild();
            game.SwitchSound(true);
            return true;
        }

        void ReturnBars()
        {
            int spilled=HomeLedger.Shift(game.Pack.Store,game.Stores,heldPack);
            spilled+=HomeLedger.Shift(game.Stores,game.Pack.Store,heldShip);
            Overflow=(Building,spilled);
            printing=0;
        }

        // There is no ship id or price in the request. Only the sender's own
        // racks can pay, with whole crates covering any shortfall.
        bool ChargePrint(int source,BinaryReader r)
        {
            int number=r.ReadInt32(), recipe=r.ReadByte();
            if(number==0 || !End(r) || !Print.Aboard(recipe) || Print.Table[recipe-1].Blocks<=0) return false;
            if(Settled(source,number)) { Send(receipts[source].reply,source); return true; }
            var gear=crew.Get<CrewGear>().For(source);
            if(!gear.BuyingPrint || gear.Building!=number || gear.Pack==null) return true;
            int left=Ledger.Stock(source)-Print.Table[recipe-1].Blocks;
            int kits=left<0?(-left+Items.KitKg-1)/Items.KitKg:0;
            var no=HomeRefusal.None;
            if(Pilot(source) is not { Away:false } pilot || pilot.Aboard!=source || pilot.Frame.Outside)
                no=HomeRefusal.Reach;
            else if(!Ledger.Provisioned(source) || HomeRecord.Kits(gear.Pack)<kits) no=HomeRefusal.Stock;
            else
            {
                int paid=left+kits*Items.KitKg;
                if(guests.TryGetValue(source,out var guest) && guest.id?.Length>0)
                {
                    Ledger.Visitors[guest.id]=HomeRecord.VisitorBalance(Ledger.Stock(source),HomeRecord.Kits(gear.Pack));
                    Ledger.PrintDebits[guest.id]=(number,paid);
                }
                if(kits>0) Alter(source,-kits);
                Ledger.Provision(source,paid);
            }
            var reply=Pack(w=>
            {
                w.Write((byte)Kind.PrintReceipt); w.Write(number); w.Write((byte)no);
                w.Write((byte)kits); w.Write(Ledger.Stock(source));
            });
            var price=Print.Table[recipe-1].Price;
            receipts[source]=(number,reply,no==HomeRefusal.None?0:price.Kg-price.Blocks);
            Send(reply,source);
            return true;
        }

        bool PrintReceipt(BinaryReader r)
        {
            int number=r.ReadInt32();
            var no=(HomeRefusal)r.ReadByte();
            int kits=r.ReadByte(), stock=r.ReadInt32();
            if(!End(r) || number==0 || no>HomeRefusal.CatchingUp || stock is <0 or >1000000) return false;
            if(number!=Building || !BuyingPrint) return true;
            int recipe=printing;
            if(kits*Items.KitKg>=Print.Table[recipe-1].Blocks+Items.KitKg ||
                no==HomeRefusal.None && kits>game.Pack.Store.Holds(Inventory.Tool.Kit)) return false;
            if(no!=HomeRefusal.None) ReturnBars();
            printing=0;
            Building=0;
            pending=null;
            Ledger.Provision(crew.LocalPeer,stock);
            if(no!=HomeRefusal.None) game.Build.Heard(no);
            else
            {
                for(int i=0;i<kits;i++) game.Pack.Store.Take(Inventory.Tool.Kit);
                game.Goods.Start(recipe);
                PaidPrint=number;
            }
            game.Pack.Recount();
            return true;
        }

        void SendBuild()
        {
            retry=Time.unscaledTime+Patience;
            Send(pending,0);
        }

        // Apply the run once to the pack kept for reconnect. Only the net change
        // travels back, including refunds and any affordable prefix of a run.
        bool Build(int source,BinaryReader r)
        {
            int number=r.ReadInt32();
            uint open=r.ReadUInt32();
            if(number==0 || (Kind)r.ReadByte()!=Kind.Request || !Decode(r,out var edit) || !End(r) || !Numbered(edit)) return false;
            if(Settled(source,number)) { Send(receipts[source].reply,source); return true; }
            var gear=crew.Get<CrewGear>().For(source);
            var pack=new ItemStore(ItemStore.Pack) { Open=open };
            if(gear.Building!=number || !pack.Load(gear.Pack)) return true;
            edit.Peer=source;
            var before=HomeLedger.Bars(pack,null);
            int crates=edit.Action==HomeAction.Craft?pack.Holds(Inventory.Tool.Kit):0;
            bool allowed=edit.Action==HomeAction.Unpack?gear.CanUnpack && gear.Selected==edit.State:gear.CanBuild;
            var no=ByHand(edit.Action) && !allowed ? HomeRefusal.Changed :
                CommitRequest(edit,pack);
            var delta=HomeLedger.Bars(pack,null)-before;
            pack.Slots.CopyTo(gear.Pack,0);
            if(no==HomeRefusal.None && (edit.Action==HomeAction.Unpack ||
                edit.Action==HomeAction.Craft && gear.Equipped==Inventory.Tool.Kit &&
                Array.FindIndex(gear.Pack,0,Inventory.BeltSize,s=>s.Item==Inventory.Tool.Kit)<0))
                crew.Get<CrewGear>().SpentTool(source);
            var reply=Pack(w=>
            {
                w.Write((byte)Kind.Receipt); w.Write(number); w.Write((byte)no); w.Write((byte)edit.Action);
                w.Write((byte)(no==HomeRefusal.None && edit.Action==HomeAction.Set?Ledger.Left:HomeRefusal.None));
                w.Write(delta.Steel); w.Write(delta.Glass); w.Write(delta.Aluminium); w.Write(delta.Wire); w.Write(delta.Cells); w.Write(delta.Carbon); w.Write(delta.Alloy);
                w.Write(no==HomeRefusal.None && edit.Action!=HomeAction.TakeBread?Ledger.Spilled:0);
                if(edit.Action==HomeAction.Craft && no==HomeRefusal.None)
                {
                    w.Write(crates-pack.Holds(Inventory.Tool.Kit));
                    w.Write(Ledger.CraftBalance.left);
                    w.Write(Ledger.CraftBalance.sent);
                }
                if(edit.Action==HomeAction.Oil && no==HomeRefusal.None) w.Write((int)pack.Slots[edit.State].Charge);
            });
            receipts[source]=(number,reply,delta.Beyond(default).Kg);
            Send(reply,source);
            return true;
        }

        bool Receipt(BinaryReader r)
        {
            int number=r.ReadInt32();
            var no=(HomeRefusal)r.ReadByte();
            var action=(HomeAction)r.ReadByte();
            var left=(HomeRefusal)r.ReadByte();
            var delta=new HomeCost(0,r.ReadInt32(),r.ReadInt32(),r.ReadInt32(),r.ReadInt32(),r.ReadInt32(),r.ReadInt32(),r.ReadInt32());
            int spilled=r.ReadInt32();
            bool crafted=action==HomeAction.Craft && no==HomeRefusal.None;
            int crates=crafted?r.ReadInt32():0;
            (int left,int sent) balance=crafted?(r.ReadInt32(),r.ReadInt32()):default;
            if(balance.left<0 || balance.sent<0 || balance.sent>=Items.KitKg) return false;
            int oil=action==HomeAction.Oil && no==HomeRefusal.None?r.ReadInt32():0;
            if(!End(r) || number==0 || no>HomeRefusal.LockerAbove || left>HomeRefusal.SolarRamp) return false;
            if(number!=Building || BuyingPrint) return true;
            const int limit=ItemStore.Pack*byte.MaxValue;
            if(delta.Steel is <-limit or >limit || delta.Glass is <-limit or >limit || delta.Aluminium is <-limit or >limit ||
                delta.Wire is <-limit or >limit || delta.Cells is <-limit or >limit ||
                delta.Carbon is <-limit or >limit || delta.Alloy is <-limit or >limit || spilled is <0 or >limit ||
                (default(HomeCost)-delta).Short(HomeLedger.Bars(game.Pack.Store,null))!=HomeRefusal.None) return false;
            if(!Numbered(requested) || action!=requested.Action || oil<0 || oil>ItemStack.OilCapacity) return false;
            if(crates<0 || crates>game.Pack.Store.Holds(Inventory.Tool.Kit)) return false;
            if(action is HomeAction.Repack or HomeAction.Craft) game.Pack.Store.Reserved=-1;
            Building=0;
            pending=null;
            if(action==HomeAction.TakeBread)
            {
                // Another pickup may have filled the last pocket in transit.
                if(no==HomeRefusal.None && !game.Pack.Store.Add(Inventory.Tool.Cellarbread,Inventory.BeltSize))
                    game.CrewNotice(game.Stores.Add(Inventory.Tool.Cellarbread)
                        ?"Pack full. The Cellarbread is in the ship stores"
                        :"Pack and ship stores are full. The Cellarbread is lost");
                else game.BreadResult(no);
                return true;
            }
            if(no!=HomeRefusal.None)
            {
                if(action==HomeAction.Craft) game.Pack.CraftResult(requested.Kind,requested.State,no,default);
                game.Build.Heard(no);
                return true;
            }
            if(action is HomeAction.Unpack or HomeAction.Repack or HomeAction.Craft)
            {
                var store=game.Pack.Store;
                ref var slot=ref store.Slots[requested.State];
                if(action==HomeAction.Unpack)
                {
                    if(slot.Fitting!=requested.Kind) return false;
                    slot=default;
                }
                else
                {
                    if(!slot.Empty) return false;
                    for(int i=0;i<crates;i++) store.Take(Inventory.Tool.Kit);
                    slot=ItemStack.Case(crafted?requested.Kind:requested.Found);
                    if(crafted) game.Pack.CraftResult(requested.Kind,requested.State,no,balance);
                }
                store.Revision++;
            }
            if(action==HomeAction.Oil)
            {
                ref var can=ref game.Pack.Store.Slots[requested.State];
                if(can.Item!=Inventory.Tool.Canister) return false;
                double before=can.Charge;
                can.Charge=oil;
                game.Pack.Store.Revision++;
                game.ShowOil(requested,before);
                return true;
            }
            Overflow=(number,HomeLedger.Shift(game.Pack.Store,null,delta));
            spilled+=Overflow.kg;
            game.Pack.Recount();
            game.Build.Settle(action);
            if(left!=HomeRefusal.None) game.Build.Heard(left,requested.MissingSteel);
            if(spilled>0) game.CrewNotice($"{spilled} spare bars became blocks");
            return true;
        }

        static byte[] Pack(Action<BinaryWriter> write)
        {
            using var bytes=new MemoryStream(64);
            using var w=new BinaryWriter(bytes);
            write(w);
            return bytes.ToArray();
        }

        static void Anchor(BinaryWriter w,in HomeAnchor a)
        {
            w.Write((byte)a.World); w.Write(a.East); w.Write(a.North); w.Write(a.Level); w.Write(a.Heading);
        }
        static HomeAnchor Anchor(BinaryReader r) => new() { World=r.ReadByte(), East=r.ReadDouble(), North=r.ReadDouble(), Level=r.ReadSingle(), Heading=r.ReadSingle() };

        internal static byte[] Encode(HomeEdit e) => Pack(w=>
        {
            w.Write((byte)Kind.Request);
            w.Write((byte)e.Action); w.Write(e.Site); w.Write(e.Revision); w.Write(e.Amount);
            w.Write(e.Key); w.Write(e.From); w.Write(e.Fitting);
            w.Write((byte)e.Kind); w.Write(e.State); w.Write((byte)e.Found); w.Write(e.FoundState);
            var spot=new byte[HomeCode.FittingBytes];
            HomeCode.Write(spot,e.Spot);
            w.Write(spot);
            if(e.Site==0) Anchor(w,e.Anchor);
            if(e.Action==HomeAction.Name) w.Write(HomeLedger.Clean(e.Name));
            if(e.Action!=HomeAction.Set) return;
            // Six bytes a face, so the largest room is less than four hundred.
            w.Write((byte)e.Run.Length);
            foreach(var wish in e.Run) { w.Write(wish.Key); w.Write((byte)wish.Kind); w.Write(wish.State); w.Write((byte)wish.Seen); w.Write(wish.SeenState); }
        });

        internal static bool Decode(BinaryReader r,out HomeEdit e)
        {
            e=new HomeEdit { Action=(HomeAction)r.ReadByte(), Site=r.ReadUInt16(), Revision=r.ReadInt32(), Amount=r.ReadInt32(),
                Key=r.ReadUInt16(), From=r.ReadUInt16(), Fitting=r.ReadUInt16(),
                Kind=(HomeKind)r.ReadByte(), State=r.ReadByte(), Found=(HomeKind)r.ReadByte(), FoundState=r.ReadByte() };
            var spot=r.ReadBytes(HomeCode.FittingBytes);
            if(spot.Length!=HomeCode.FittingBytes || e.Action>HomeAction.Craft || e.Action==HomeAction.Lay || Math.Abs((long)e.Amount)>100000) return false;
            if(e.Action==HomeAction.TakeBread && (e.Site==0 || e.Fitting==0 || e.Kind!=HomeKind.SandBed || e.Amount!=0 || !End(r))) return false;
            if(e.Action==HomeAction.Oil && (e.Site==0 || e.Fitting==0 || e.State>=Inventory.BeltSize || e.Amount==0 || Math.Abs(e.Amount)>ItemStack.OilCapacity)) return false;
            if(e.Action==HomeAction.ShipOrder && (e.Site==0 || e.Fitting==0 || e.State>(byte)HomeShipOrder.Request.StartTurnstone || !End(r))) return false;
            if(e.Action==HomeAction.Expand && (e.Site==0 || e.Fitting==0 || e.Kind!=HomeKind.Charger ||
                e.Amount!=0 || e.State!=0 || e.Key!=0 || e.From!=0 || e.Found!=HomeKind.None || e.FoundState!=0 || !End(r))) return false;
            if(e.Action==HomeAction.Print && (e.Site==0 || e.Fitting==0 || !Print.AtHome(e.State==0?e.FoundState:e.State) || e.Amount!=0 || e.Kind!=HomeKind.None)) return false;
            if(e.Action==HomeAction.Frame && (e.Site==0 || e.State>1 || e.Amount!=0 || e.Fitting!=0 || e.Kind!=HomeKind.None ||
                !HomeShape.Fits(e.Found,e.Key) || !new HomePart(e.Key,e.Found,e.FoundState).Framed)) return false;
            bool fits=HomeCode.Read(spot,out e.Spot);
            if(e.Action==HomeAction.Unpack && (e.Site==0 || e.Fitting!=0 || e.State>=Inventory.BeltSize || !fits || e.Spot.Kind!=e.Kind)) return false;
            if(e.Action==HomeAction.Craft && (e.Site!=0 || !HomeRecipe.Known(e.Kind) || e.State>=Inventory.SlotCount)) return false;
            if(e.Action==HomeAction.Repack && (e.Site==0 || e.Fitting==0 || e.State>=Inventory.SlotCount)) return false;
            if(e.Action==HomeAction.PackArray && (e.Site==0 || e.Fitting==0 || e.Found!=HomeKind.SolarArray)) return false;
            if(e.Action==HomeAction.DeployArray && (e.Site==0 || e.Fitting!=0 || e.Kind!=HomeKind.SolarArray || !fits || e.Spot.Kind!=e.Kind)) return false;
            if(HomeShape.Fitted(e.Kind) && e.Action is HomeAction.Place or HomeAction.Move && !fits) return false;
            // A separate request makes older hosts refuse a strip instead of quietly placing half of it.
            if(e.Action is HomeAction.Strip or HomeAction.Section && (!fits || e.Kind!=HomeKind.Pad || e.Spot.Kind!=e.Kind ||
                e.Amount!=0 || e.State>1 || !PadWork.Fits(e.Spot.State,e.Action==HomeAction.Strip,e.State!=0))) return false;
            if(e.Site==0) { e.Anchor=Anchor(r); if(!e.Anchor.Valid) return false; }
            if(e.Action==HomeAction.Name)
            {
                e.Name=r.ReadString();
                if(e.Name.Length>HomeSite.NameLimit) return false;
            }
            if(e.Action!=HomeAction.Set) return true;
            int n=r.ReadByte();
            if(n is 0 or >HomeWish.Most) return false;
            e.Run=new HomeWish[n];
            for(int i=0;i<n;i++)
            {
                var wish=new HomeWish { Key=r.ReadUInt16(), Kind=(HomeKind)r.ReadByte(), State=r.ReadByte(), Seen=(HomeKind)r.ReadByte(), SeenState=r.ReadByte() };
                if(!HomeShape.Legal(wish.Key) || wish.Kind!=HomeKind.None && (HomeShape.Fabric(wish.Kind) || !HomeShape.Fits(wish.Kind,wish.Key))) return false;
                for(int k=0;k<i;k++) if(e.Run[k].Key==wish.Key) return false;
                e.Run[i]=wish;
            }
            return true;
        }

        // Whole for somebody new, otherwise only what differs.
        internal static byte[] Encode(HomeSite site,HomeLedger.HomeChange change,Dictionary<ushort,HomePart> parts,
            Dictionary<ushort,HomeFitting> fittings,bool whole,Dictionary<ushort,int> seen=null) => Pack(w=>
        {
            w.Write((byte)Kind.Site);
            w.Write(site.Id); w.Write(whole); w.Write(site.Revision); w.Write(site.Stock); w.Write(site.Owner);
            Anchor(w,site.Anchor);
            w.Write(site.Name);
            w.Write(site.Cable.Carrier); w.Write(site.Cable.Ship); w.Write((byte)site.Cable.Lever); w.Write(site.Cable.Count); w.Write(site.Cable.Lies);
            w.Write(site.Cable.Spot.x); w.Write(site.Cable.Spot.y); w.Write(site.Cable.Spot.z);
            w.Write((byte)change.Action); w.Write(change.Key); w.Write(change.Fitting); w.Write((byte)change.Kind); w.Write(change.State);
            var set=new List<HomePart>();
            foreach(var p in site.Parts.Values)
                if(whole || !parts.TryGetValue(p.Key,out var had) || had.Kind!=p.Kind || had.State!=p.State || had.Condition!=p.Condition) set.Add(p);
            w.Write((ushort)set.Count);
            foreach(var p in set) { w.Write(p.Key); w.Write((byte)p.Kind); w.Write(p.State); w.Write((byte)p.Condition); }
            var lost=new List<ushort>();
            if(!whole) foreach(var key in parts.Keys) if(!site.Parts.ContainsKey(key)) lost.Add(key);
            w.Write((ushort)lost.Count);
            foreach(var key in lost) w.Write(key);
            var stood=new List<HomeFitting>();
            foreach(var f in site.Fittings.Values)
                if(whole || !fittings.TryGetValue(f.Id,out var had) || !had.Equals(f)) stood.Add(f);
            w.Write((ushort)stood.Count);
            var bytes=new byte[HomeCode.FittingBytes];
            foreach(var f in stood) { HomeCode.Write(bytes,f); w.Write(bytes); if(f.Kind==HomeKind.OilTank) w.Write(f.OilGrams); }
            lost.Clear();
            if(!whole) foreach(var id in fittings.Keys) if(!site.Fittings.ContainsKey(id)) lost.Add(id);
            w.Write((ushort)lost.Count);
            foreach(var id in lost) w.Write(id);
            var air=whole?HomeCode.Air(site):Array.Empty<byte>();
            w.Write((ushort)air.Length);
            w.Write(air);
            // A charger that changed goes with its robots, whatever was heard of them before.
            var works=RobotCode.Write(site,whole || stood.Exists(f=>f.Kind==HomeKind.Charger)?null:seen);
            w.Write((ushort)works.Length);
            w.Write(works);
            HomeShipOrder.Write(w,site);
        });

        internal int WorkshopQuests => Ledger.Workshop;
        internal static byte[] WorkshopMessage(Kind kind,int bits) =>
            Pack(w=> { w.Write((byte)kind); w.Write(bits); });
        int toldWorkshop;

        internal override void Tick(float dt,bool publish)
        {
            var sites=Ledger.Sites;
            if(world is ServerWorld listener && crew.IsHost && dt>0)
                for(int i=0;i<sites.Count;i++)
                {
                    var site=sites[i];
                    if(site.Crews.Count>0) listener.Builders(Ledger,site,Mathf.Min(dt,.1f));
                }
            if(!publish) return;
            if(!crew.IsHost)
            {
                Tell();
                Repeat();
                if((pocket>=0 || tipping!=null) && !crew.Returning && crew.Get<CrewGear>().Ready && Time.unscaledTime>=checkLocker)
                {
                    checkLocker=Time.unscaledTime+Patience;
                    Send(Pack(w=> { w.Write((byte)Kind.CheckLocker); w.Write(lockerOrder); }),0);
                }
                if(Building!=0 && !crew.Returning && Time.unscaledTime>=retry) SendBuild();
                return;
            }
            RestoreCables();
            PublishLockerAnswers();
            TrackDecks();
            var server=world as ServerWorld;
            if(server!=null && sites.Count>0) server.Begin();
            for(int i=0;i<sites.Count;i++)
            {
                var site=sites[i];
                if(!told.TryGetValue(site.Id,out var last)) told[site.Id]=last=new Told();
                Audience(site,last);
                server?.Run(this,site,last);
            }
            if(sites.Count>0) server?.Finish();
            for(int i=0;i<sites.Count;i++)
            {
                var site=sites[i];
                var last=told[site.Id];
                bool known=last.Known;
                // A press fills the yard kilogram by kilogram. Now and then is enough.
                bool shifted=last.Name!=site.Name || last.Level!=site.Anchor.Level || last.Owner!=site.Owner;
                bool edited=dirty.TryGetValue(site.Id,out var change);
                bool racks=known && last.Racked && last.Stock!=site.Stock && !edited && !shifted;
                last.Racked=false;
                // Claim moves a paid frame onto a rack without editing the building.
                // All waiting frames and both racks must travel together.
                bool extended=RobotCode.Extended(site);
                bool orders=last.Extended!=extended || !Queued(last,site);
                if(!known || shifted || edited || racks || orders || last.Stock!=site.Stock && Time.unscaledTime-last.At>5)
                {
                    if(racks) change=new HomeLedger.HomeChange { Action=HomeAction.Haul, Kind=HomeKind.Pad };
                    Send(Encode(site,change,last.Parts,last.Fittings,!known || extended || orders,racks?last.Crews:null));
                    Learn(last,site);
                    foreach(var robots in site.Crews.Values) last.Crews[robots.Id]=robots.Revision;
                    // A whole yard forgets the reasons, so they follow it.
                    last.Waits=null;
                }
                var waits=site.Queued.HasValue?Waits(site):null;
                if(waits!=null && (last.Waits==null || !waits.AsSpan().SequenceEqual(last.Waits))) Send(waits);
                last.Waits=waits;
                // A robot has begun something else, or has to wait. In between everybody
                // follows the same timetable, so nothing is sent.
                if(site.Crews.Count>0) foreach(int peer in last.Nearby)
                {
                    bool arrived=last.RobotListeners.Add(peer);
                    foreach(var robots in site.Crews.Values)
                        if(arrived || !last.Crews.TryGetValue(robots.Id,out int revision) || revision!=robots.Revision) Send(Robots(site,robots),peer);
                }
                foreach(var robots in site.Crews.Values) last.Crews[robots.Id]=robots.Revision;
                foreach(var pair in site.Lockers)
                {
                    if(last.Lockers.TryGetValue(pair.Key,out int seen) && seen==pair.Value.Revision) continue;
                    last.Lockers[pair.Key]=pair.Value.Revision;
                    Send(Contents(site,pair.Key,pair.Value));
                }
            }
            dirty.Clear();
            // Unlike the live glow, completion follows every supply flight.
            if(toldWorkshop!=Ledger.Workshop)
            {
                toldWorkshop=Ledger.Workshop;
                Send(WorkshopMessage(Kind.Workshop,toldWorkshop));
                var attributes=crew.Get<CrewAttributes>();
                foreach(var pilot in crew.Pilots) attributes.Earn(pilot.Peer,toldWorkshop);
            }
            Broadcast();
            gone.Clear();
            // Every live ID was added above, even when a removal and an
            // addition shared a publish. Only extra entries can be gone.
            if(told.Count!=sites.Count)
                foreach(var id in told.Keys) if(Ledger.Find(id)==null) gone.Add(id);
            foreach(var id in gone) { told.Remove(id); razed.Add(id); Send(Gone(id)); }
            if(game!=null && Time.unscaledTime-kept>Keep)
            {
                if(kept>0) Journey.KeepHomes(game,true);
                kept=Time.unscaledTime;
            }
            foreach(var pilot in crew.Pilots)
            {
                if(guests.TryGetValue(pilot.Peer,out var guest))
                {
                    var gear=crew.Get<CrewGear>().For(pilot.Peer);
                    if(gear.Pack!=null && (!awaitingHold.TryGetValue(pilot.Peer,out long number) || gear.LastHold>=number))
                    {
                        awaitingHold.Remove(pilot.Peer);
                        guests[pilot.Peer]=(guest.id,HomeRecord.Kits(gear.Pack));
                    }
                }
                int kg=Ledger.Stock(pilot.Peer);
                if(stock.TryGetValue(pilot.Peer,out int had) && had==kg) continue;
                stock[pilot.Peer]=kg;
                Send(Holding(pilot.Peer,kg));
            }
        }

        static byte[] Gone(ushort id) => Pack(w=> { w.Write((byte)Kind.Gone); w.Write(id); });

        internal static byte[] Robots(HomeSite site,RobotCrew crew) => Pack(w=>
        {
            w.Write((byte)Kind.Robots);
            w.Write(site.Id);
            bool pad=crew.Pad!=0 && site.Pads.ContainsKey(crew.Pad);
            w.Write(pad);
            if(pad)
            {
                var bytes=new byte[PadWork.Bytes];
                site.Pads[crew.Pad].Write(bytes,crew.Pad);
                w.Write(bytes);
            }
            w.Write(crew.Write());
        });

        // One order can be claimed and another paid between two ticks.
        static bool Queued(Told last,HomeSite site)
        {
            if(last.Orders.Count!=site.Orders.Count) return false;
            for(int i=0;i<last.Orders.Count;i++) if(last.Orders[i]!=site.Orders[i].Key) return false;
            return true;
        }

        // Why paid frames wait: one reason for the yard, and one for every
        // face that is barred. Only the host looks for a way.
        internal static byte[] Waits(HomeSite site) => Pack(w=>
        {
            w.Write((byte)Kind.Waits);
            w.Write(site.Id); w.Write((byte)site.Delay); w.Write((byte)site.Barred.Count);
            foreach(var (key,why) in site.Barred) { w.Write(key); w.Write((byte)why); }
        });

        internal static bool Await(HomeLedger ledger,BinaryReader r)
        {
            var site=ledger.Find(r.ReadUInt16());
            var delay=(HomeRefusal)r.ReadByte();
            var barred=new (ushort key,HomeRefusal why)[r.ReadByte()];
            bool fits=delay<=HomeRefusal.Cells;
            for(int i=0;i<barred.Length;i++)
            {
                barred[i]=(r.ReadUInt16(),(HomeRefusal)r.ReadByte());
                fits&=barred[i].why<=HomeRefusal.Cells;
            }
            if(!fits || !End(r)) return false;
            if(site==null) return true;
            site.Delay=delay;
            site.Barred.Clear();
            foreach(var (key,why) in barred) if(site.OrderIndex(key)>=0) site.Barred[key]=why;
            return true;
        }

        // The channel also checks the end, too late to undo a changed yard.
        static bool End(BinaryReader r) => r.BaseStream.Position==r.BaseStream.Length;

        internal static bool Hears(HomeLedger ledger,BinaryReader r)
        {
            var site=ledger.Find(r.ReadUInt16());
            ushort id=0;
            PadWork pad=null;
            if(r.ReadBoolean() && !PadWork.Read(r.ReadBytes(PadWork.Bytes),out id,out pad)) return false;
            if(!RobotCrew.Read(r,out var word) || pad!=null && word.Pad!=id || !End(r)) return false;
            if(site==null) return true;
            // An in-flight solo update can arrive after the second dock was bought.
            if(site.Fittings.TryGetValue(word.Id,out var bay) && bay.Solo!=word.Solo)
                return word.Solo && bay.Kind==HomeKind.Charger;
            if(!word.MatchesFrames(site)) return false;
            if(pad!=null && site.Pads.TryGetValue(id,out var known))
            {
                if(!site.Fittings.TryGetValue(id,out var f) || !pad.Bind(f)) return false;
                pad.Told=known.Told;
                site.Pads[id]=pad;
            }
            if(site.Crews.TryGetValue(word.Id,out var had)) had.Take(word);
            return true;
        }

        static byte[] Holding(int peer,int kg) => Pack(w=> { w.Write((byte)Kind.Stock); w.Write(peer); w.Write(kg); });

        static void Learn(Told last,HomeSite site)
        {
            last.Known=true;
            last.Extended=RobotCode.Extended(site);
            last.Orders.Clear();
            foreach(var frame in site.Orders) last.Orders.Add(frame.Key);
            last.Name=site.Name;
            last.Level=site.Anchor.Level;
            (last.Stock,last.Owner,last.At)=(site.Stock,site.Owner,Time.unscaledTime);
            last.Parts.Clear();
            foreach(var p in site.Parts) last.Parts[p.Key]=p.Value;
            last.Fittings.Clear();
            foreach(var f in site.Fittings) last.Fittings[f.Key]=f.Value;
        }

        static byte[] Contents(HomeSite site,ushort locker,ItemStore store) => Pack(w=>
        {
            w.Write((byte)Kind.Locker);
            w.Write(site.Id); w.Write(locker); w.Write(store.Revision); w.Write((byte)store.Used);
            for(int i=0;i<store.Slots.Length;i++)
                if(!store.Slots[i].Empty) { w.Write((byte)i); CrewGear.State.Write(w,store.Slots[i]); }
            if(store.Bin) w.Write(site.Fittings[locker].State);
        });

        internal override void Joined(int peer)
        {
            // A new pilot brings a stocked ship, and one who was here before what
            // was left in it.
            // Within a session the pilot's number says who that is, and the pack
            // waits as well. From one session to the next there is only the name.
            string id=journal!=null?crew.LockerPilot(peer):crew.Pilot(peer)?.GuestKey;
            guests[peer]=(id,1);
            if(!Ledger.Provisioned(peer))
            {
                if(!parted.Remove(peer,out int left))
                {
                    int balance=id?.Length>0 && Ledger.Visitors.TryGetValue(id,out int waits)?waits:FirstStock;
                    (left,packCredit[peer])=HomeRecord.VisitorStock(balance);
                }
                Ledger.Provision(peer,left);
                if(early.Remove(peer,out var word)) Settle(peer,word.kits,word.kg);
            }
            Send(WorkshopMessage(Kind.WorkshopHistory,Ledger.Workshop),peer);
            ForgetListener(peer);
            foreach(var old in razed) if(Ledger.Find(old)==null) Send(Gone(old),peer);
            string pilotId=game==null?null:crew.LockerPilot(peer);
            returningShips.RemoveAll(entry=>entry.peer==peer);
            foreach(var site in Ledger.Sites)
            {
                if(pilotId!=null && site.Cable.Lies && site.Cable.GuestPilot==pilotId)
                    returningShips.Add((site,peer,pilotId,Time.unscaledTime+15));
                Send(Encode(site,default,null,null,true),peer);
                if(site.Queued.HasValue) Send(Waits(site),peer);
                foreach(var pair in site.Lockers) Send(Contents(site,pair.Key,pair.Value),peer);
            }
            foreach(var pilot in crew.Pilots) Send(Holding(pilot.Peer,Ledger.Stock(pilot.Peer)),peer);
        }

        internal override void Left(int peer)
        {
            stock.Remove(peer);
            awaitingHold.Remove(peer);
            if(!crew.IsHost) return;
            returningShips.RemoveAll(entry=>entry.peer==peer);
            foreach(var site in Ledger.Sites)
                if(site.Cable.Ship==peer) Ledger.WaitForShip(site);
            if(awaitingDisk.Count>0) awaitingDisk.Remove(crew.LockerPilot(peer));
            Recall(peer);
            packCredit.Remove(peer);
            early.Remove(peer);
            Remember(peer);
            // The tentative gear will be skipped. Rejoin with the captain's
            // saved pack and settle its crates as on a new host session.
            if(guests.TryGetValue(peer,out var guest) && guest.id?.Length>0 && Ledger.PrintDebits.ContainsKey(guest.id))
                receipts.Remove(peer);
            else if(Ledger.Provisioned(peer)) parted[peer]=Ledger.Stock(peer);
            guests.Remove(peer);
            // A listener has no captain. Keep the returning builder's peer number.
            Ledger.Depart(peer,game==null?peer:crew.LocalPeer);
            ForgetListener(peer);
        }

        internal HomeLink Of(HomeSite site)
        {
            if(!links.TryGetValue(site.Id,out var link)) links[site.Id]=link=new HomeLink { Count=site.Cable.Count, At=Time.unscaledTime };
            if(link.Count!=site.Cable.Count) links[site.Id]=link=new HomeLink { Count=site.Cable.Count, At=Time.unscaledTime };
            return link;
        }
        // Room in a guest's pack, less what is still on its way there.
        internal double RoomOf(HomeSite site) => Of(site).Free;

        // A guest owns its ship battery. Only the host fills the robot,
        // once, on receipt of the amount that actually left that ship.
        int nextTicket;
        internal void RequestCharge(HomeSite site,RobotCrew bay,int i,float dt)
        {
            var u=bay.Units[i];
            u.SocketSeconds+=dt;
            if(u.SocketSeconds<Report || u.Ticket!=0 && u.SocketSeconds<Patience) return;
            u.Ticket=++nextTicket;
            u.Requested=u.Demand(Report);
            u.SocketSeconds=Math.Min(Report,u.SocketSeconds-Report);
            Send(ChargeMessage(Kind.ChargeRobot,site.Id,bay.Id,i,u.Ticket,u.Requested),bay.Source);
        }

        static byte[] ChargeMessage(Kind kind,ushort site,ushort bay,int i,int ticket,double amount) => Pack(w=>
        {
            w.Write((byte)kind); w.Write(site); w.Write(bay); w.Write((byte)i); w.Write(ticket); w.Write(amount);
        });

        bool ChargeRobot(int source,BinaryReader r)
        {
            ushort id=r.ReadUInt16();
            ushort key=r.ReadUInt16();
            int i=r.ReadByte(), ticket=r.ReadInt32();
            double amount=r.ReadDouble();
            if(!End(r) || i>=RobotCrew.Many || !(amount>=0 && amount<=RobotUnit.FillKW*Report/3600d)) return false;
            var site=Ledger.Find(id);
            if(site==null || !site.Crews.TryGetValue(key,out var bay) || i>=bay.Units.Length) return true;
            var u=bay.Units[i];
            if(crew.IsHost)
            {
                if(bay.Source!=source || ticket==0 || u.Ticket!=ticket) return true;
                u.Ticket=0;
                if(!u.Out && u.Charging) bay.Deliver(u,Math.Min(amount,u.Requested));
                if(amount<u.Requested) bay.Asked=0;
                return true;
            }
            double paid=0;
            if(!crew.Visiting && !crew.Returning && site.Fittings.TryGetValue(key,out var charger))
            {
                site.Plan(charger.Position,out double east,out double north);
                if(game.Home.ShipNear(crew.LocalPeer,site.Anchor.World,east,north)) paid=game.Power.Give(amount);
            }
            Send(ChargeMessage(Kind.RobotPaid,id,key,i,ticket,paid),0);
            return true;
        }

        // Runs on the ship that a guest flies, inside its own flight step.
        internal void Exchange(HomeSite site,float dt)
        {
            var link=Of(site);
            if(site.Cable.Lever==HomeLever.FromShip) link.Given+=game.Power.Give(Math.Clamp(link.Want,0,HomePower.CableKW)*dt/3600);
            link.Taken+=game.Power.Take(link.Due);
        }

        void Tell()
        {
            // The totals keep. Said again after a broken line they are only old.
            if(crew.Returning || game.Home.Fed(crew.LocalPeer) is not HomeSite site) return;
            var link=Of(site);
            if(Time.unscaledTime-link.At<Report) return;
            link.At=Time.unscaledTime;
            Send(Moved(site.Id,link.Count,link.Given,link.Taken,game.Power.Room),0);
        }
        internal static byte[] Moved(ushort site,byte count,double given,double taken,double room) =>
            Pack(w=> { w.Write((byte)Kind.Moved); w.Write(site); w.Write(count); w.Write(given); w.Write(taken); w.Write(room); });

        // Books what the other ship says it gave, as fast as a cable can carry it.
        bool Book(int source,BinaryReader r)
        {
            var site=Ledger.Find(r.ReadUInt16());
            byte count=r.ReadByte();
            double given=r.ReadDouble(), taken=r.ReadDouble(), room=r.ReadDouble();
            if(!double.IsFinite(given) || !double.IsFinite(taken) || !(room is >=0 and <=PowerSupply.CapacityKWh)) return false;
            if(site==null || site.Cable.Ship!=source || site.Cable.Count!=count) return true;
            var link=Of(site);
            double moved=link.Book(given,taken,room,Time.unscaledTime-link.At+Report);
            link.At=Time.unscaledTime;
            site.Power.Book(moved);
            return true;
        }

        void ForgetListener(int peer)
        {
            decks.Remove(peer);
            foreach(var last in told.Values) last.Leave(peer);
        }

        // Nearby depends only on the deck's surface position and the home anchor.
        // A stationary deck in another valley costs one check across all homes.
        void TrackDecks()
        {
            movedDecks.Clear();
            foreach(var pilot in crew.Pilots)
            {
                if(pilot.Peer==crew.LocalPeer) continue;
                var deck=crew.Pilot(pilot.Aboard);
                var position=deck==null || deck.Frame.Orbit ? (-1,0d,0d) :
                    (deck.Frame.World,deck.Frame.Latitude,deck.Frame.Longitude);
                if(decks.TryGetValue(pilot.Peer,out var last) && last==position) continue;
                decks[pilot.Peer]=position;
                movedDecks.Add(pilot);
            }
        }

        readonly List<ushort> cold=new();
        void Audience(HomeSite site,Told last)
        {
            cold.Clear();
            foreach(var id in last.Fires.Keys)
                if(!site.Furnaces.ContainsKey(id) && !site.Printers.ContainsKey(id)) cold.Add(id);
            foreach(var id in cold) last.Fires.Remove(id);

            var location=(site.Anchor.World,site.Anchor.East,site.Anchor.North);
            IReadOnlyList<CrewPilot> check=last.Location==location ? movedDecks : crew.Pilots;
            last.Location=location;
            for(int i=0;i<check.Count;i++)
            {
                var pilot=check[i];
                int peer=pilot.Peer;
                if(peer==crew.LocalPeer) continue;
                if(!HomeField.Nearby(crew,pilot,site,Range)) last.Leave(peer);
                else if(last.Nearby.Add(peer))
                {
                    last.Approaching=true;
                    last.Power.Pending.Add(peer);
                    foreach(var fire in last.Fires.Values) fire.Pending.Add(peer);
                }
            }
        }

        // Listeners who received the same sample together share its cooldown
        // and comparison. A late arrival gets a separate baseline until the
        // next delivery they have in common. Never advance it on a quiet tick.
        internal sealed class Deliveries<T>
        {
            internal readonly List<(float at,T value,List<int> peers)> Sent=new();
            internal List<int> Pending=new();
            List<int> spare;

            internal void Remove(int peer)
            {
                if(Pending.Remove(peer)) return;
                for(int i=0;i<Sent.Count;i++)
                {
                    var peers=Sent[i].peers;
                    if(!peers.Remove(peer)) continue;
                    if(peers.Count==0) Sent.RemoveAt(i);
                    return;
                }
            }

            internal void Changed(int index)
            {
                var peers=Sent[index].peers;
                Sent.RemoveAt(index);
                if(Pending.Count==0) (Pending,peers)=(peers,Pending);
                else Pending.AddRange(peers);
                peers.Clear();
                spare=peers;
            }

            internal void Deliver(CrewHomes homes,float now,T value,byte[] record)
            {
                foreach(int peer in Pending) homes.Send(record,peer);
                Sent.Add((now,value,Pending));
                Pending=spare??new List<int>();
                spare=null;
            }
        }

        readonly PowerReading reading=new();

        void Broadcast()
        {
            float now=Time.unscaledTime;
            var sites=Ledger.Sites;
            for(int i=0;i<sites.Count;i++)
            {
                var site=sites[i];
                var last=told[site.Id];
                if(last.Nearby.Count==0) continue;
                foreach(var pair in site.Furnaces) Burns(last,site,pair.Key,pair.Value.State,now);
                foreach(var pair in site.Printers) Burns(last,site,pair.Key,pair.Value.State,now);

                var power=last.Power;
                // Deliveries are in time order. Collect the remote cable once
                // only when at least one listener is eligible for a reading.
                if(power.Pending.Count==0 && now-power.Sent[0].at<Every) continue;
                bool remote=site.Cable.Plugged && site.Cable.Ship!=crew.LocalPeer;
                HomeLink link=remote?Of(site):null;
                if(remote && site.Power.Out>0) { link.Sent+=site.Power.Out; site.Power.Collect(site.Power.Out); }
                reading.Read(site,remote && site.Cable.Lever==HomeLever.FromShip?site.Power.Want(1,Report)*3600:0,link?.Sent??0);
                for(int j=power.Sent.Count-1;j>=0;j--)
                {
                    var sent=power.Sent[j];
                    if(now-sent.at>=Every && !reading.Same(sent.value,site.Power)) power.Changed(j);
                }
                if(power.Pending.Count==0) continue;
                var record=reading.Packet(site.Power);
                power.Deliver(this,now,record,record);
            }
        }

        void Burns(Told last,HomeSite site,ushort machine,MakerState state,float now)
        {
            if(!last.Fires.TryGetValue(machine,out var fire))
            {
                last.Fires[machine]=fire=new();
                fire.Pending.AddRange(last.Nearby);
            }
            for(int i=fire.Sent.Count-1;i>=0;i--)
            {
                var sent=fire.Sent[i];
                if(now-sent.at>=Every && !sent.value.Same(state)) fire.Changed(i);
            }
            if(fire.Pending.Count==0) return;
            fire.Deliver(this,now,state,Fire(site,machine,state));
        }

        static byte[] Fire(HomeSite site,ushort machine,MakerState state) =>
            Pack(w=> { w.Write((byte)Kind.Fire); w.Write(site.Id); w.Write(machine); state.Write(w); });

        bool Glow(BinaryReader r)
        {
            var site=Ledger.Find(r.ReadUInt16());
            ushort id=r.ReadUInt16();
            if(!MakerState.Read(r,out var state) || state.Kind is not (MakerState.Furnace or MakerState.HomePrinter)) return false;
            if(site?.Lockers.ContainsKey(id)!=true) return true;
            if(state.Kind==MakerState.Furnace) Furnaces.Of(site,id).State=state;
            else Benches.Of(site,id).State=state;
            return true;
        }

        const int Head=4+8, Flows=14;
        // At most 1024 fittings. Send the host's verdict alongside the count,
        // since rounded flows cannot distinguish an exact balance from a slow melt.
        const int MeltFlag=1<<15;
        static ushort BankHeader(HomePower power) =>
            (ushort)(power.Batteries.Count|(power.Now.CanMelt?MeltFlag:0));

        // Compare against each guest's last delivery. Small changes accumulate until
        // they matter, and a change after a quiet spell goes out on the next publish.
        internal sealed class PowerReading
        {
            readonly byte[] header=new byte[Head+Flows*4+2];
            readonly BinaryWriter writer;

            byte[] temperatures=Array.Empty<byte>();
            int temperatureBytes;

            internal PowerReading() => writer=new BinaryWriter(new MemoryStream(header));

            internal void Read(HomeSite site,double want,double sent)
            {
                var p=site.Power;
                temperatureBytes=HomeCode.TemperatureBytes(site);
                if(temperatures.Length<temperatureBytes) temperatures=new byte[temperatureBytes];
                HomeCode.WriteTemperatures(site,temperatures);
                var w=writer;
                w.BaseStream.Position=0;
                w.Write((byte)Kind.Power);
                w.Write(site.Id);
                // Upper six bits give guests the fraction of requested heater power.
                w.Write((byte)((p.Dark?1:0)|(p.Docking?2:0)|((int)Math.Round(p.HeaterShare*63)<<2)));
                w.Write(sent);
                w.Write((float)want);
                w.Write(p.ReserveFraction(site));
                w.Write(p.Share);
                w.Write((float)p.Trend);
                var f=p.Now;
                w.Write((float)f.Sun); w.Write((float)f.Wind); w.Write((float)f.Ship);
                w.Write((float)f.Air); w.Write((float)f.Lights); w.Write((float)f.Charging);
                w.Write((float)f.Draining); w.Write((float)f.Heat); w.Write((float)f.Press);
                w.Write((float)(p.Demand??-1));
                w.Write(BankHeader(p));
            }

            internal bool Same(byte[] last,HomePower power)
            {
                int count=power.Batteries.Count;
                if(last.Length!=header.Length+count*HomePower.ChargeBytes+temperatureBytes ||
                    BitConverter.ToUInt16(last,header.Length-2)!=BankHeader(power)) return false;
                if(!last.AsSpan(0,Head).SequenceEqual(header.AsSpan(0,Head))) return false;
                for(int i=Head;i<Head+Flows*4;i+=4)
                {
                    float x=BitConverter.ToSingle(last,i), y=BitConverter.ToSingle(header,i);
                    if(Math.Abs(x-y)>Math.Max(.002f,.01f*Math.Abs(x))) return false;
                }
                int at=header.Length;
                for(int k=0;k<count;k++,at+=HomePower.ChargeBytes)
                {
                    ushort x=BitConverter.ToUInt16(last,at+2);
                    if(BitConverter.ToUInt16(last,at)!=power.Batteries[k].Id ||
                        !HomePower.SameCharge(x,power.Fraction(k))) return false;
                }
                return last.AsSpan(at).SequenceEqual(temperatures.AsSpan(0,temperatureBytes));
            }

            internal byte[] Packet(HomePower power)
            {
                var bytes=new byte[header.Length+power.Batteries.Count*HomePower.ChargeBytes+temperatureBytes];
                header.CopyTo(bytes,0);
                power.WriteCharges(bytes.AsSpan(header.Length));
                Array.Copy(temperatures,0,bytes,bytes.Length-temperatureBytes,temperatureBytes);
                return bytes;
            }
        }

        internal static byte[] State(HomeSite site,double want,double sent)
        {
            var state=new PowerReading();
            state.Read(site,want,sent);
            return state.Packet(site.Power);
        }

        bool Hear(BinaryReader r)
        {
            var site=Ledger.Find(r.ReadUInt16());
            byte flags=r.ReadByte();
            double sent=r.ReadDouble();
            Span<float> v=stackalloc float[Flows];
            for(int i=0;i<v.Length;i++) { v[i]=r.ReadSingle(); if(!float.IsFinite(v[i])) return false; }
            if(!double.IsFinite(sent) || v[1] is <0 or >1 || v[2] is <0 or >1) return false;
            // Demand is unknown until the host first steps the grid. Zero is a real reading.
            if(v[12]<0 || (v[13]<0 && v[13]!=-1)) return false;
            int bank=r.ReadUInt16(), batteries=bank & ~MeltFlag;
            if(batteries>HomeShape.Fittings) return false;
            var charges=r.ReadBytes(batteries*HomePower.ChargeBytes);
            if(charges.Length!=batteries*HomePower.ChargeBytes) return false;
            int size=(int)(r.BaseStream.Length-r.BaseStream.Position);
            if(size%4!=0 || size>HomeShape.Parts*4+HomeShape.Fittings*HomeCode.BedBytes) return false;
            if(site==null) return true;
            HomeCode.Temperatures(site,r.ReadBytes(size));
            var p=site.Power;
            p.Hear(new HomePower.Flow { CanMelt=(bank&MeltFlag)!=0, Sun=v[4], Wind=v[5], Ship=v[6], Air=v[7], Lights=v[8], Charging=v[9], Draining=v[10], Heat=v[11], Press=v[12] },
                v[2],(flags&1)!=0,(flags&2)!=0,v[3],v[13]==-1?null:v[13]);
            p.HeaterShare=(flags>>2)/63f;
            p.Level(site,charges,v[1]);
            if(site.Cable.Ship!=crew.LocalPeer) return true;
            var link=Of(site);
            link.Hear(sent,v[0]);
            return true;
        }

        // Homes is an ordered log. Only Grant releases this pocket, even
        // when another guest changes the locker while the request is out.
        int pocket=-1;
        ItemStack deposit;
        long lockerOrder;
        float checkLocker;

        internal void SaveLocker(JourneyRecord state)
        {
            if(tipping!=null)
            {
                state.Stay.LockerOrder=lockerOrder;
                state.Stay.LockerBox=tipping.Id;
                return;
            }
            if(pocket<0) return;
            state.Stay.LockerOrder=lockerOrder;
            state.Stay.LockerPocket=pocket;
            state.Stay.LockerDeposit=deposit;
        }

        internal bool RestoreLocker(JourneyRecord state)
        {
            if(crew.IsHost || state.Stay.LockerOrder==0) return false;
            lockerOrder=state.Stay.LockerOrder;
            checkLocker=0;
            if(!state.Stay.PocketPending)
            {
                // The saved pack and box share an award cursor. Restoring a
                // different pack before replaying the tip loses or repeats ore.
                for(int i=0;i<game.Manifest.Capacity && tipping==null;i++)
                    if(game.Manifest[i]?.Id==state.Stay.LockerBox) tipping=game.Manifest[i];
                if(tipping!=null) tipping.TippingPending=true;
                return true;
            }
            game.Pack.Store.Reserved=pocket=state.Stay.LockerPocket;
            deposit=state.Stay.LockerDeposit;
            return true;
        }

        internal bool Swap(int from,int to,int count)
        {
            var pack=game.Pack;
            if(pack.LockerSite==null) return false;
            bool put=from<Inventory.SlotCount;
            return Ask(pack.LockerSite,pack.Locker,(put?to:from)-Inventory.SlotCount,put?from:to,put,count);
        }

        internal bool Fetch(HomeSite site,ushort locker,int slot,int own) =>
            Ask(site,locker,slot,own,false,int.MaxValue);

        bool Ask(HomeSite site,ushort locker,int slot,int own,bool put,int count)
        {
            var pack=game.Pack.Store;
            if(LockerBusy || pack.Reserved>=0 || !site.Lockers.TryGetValue(locker,out var store) ||
                (uint)slot>=store.Slots.Length || (uint)own>=pack.Slots.Length) return false;
            var source=put?pack.Slots[own]:store.Slots[slot];
            var target=put?store.Slots[slot]:pack.Slots[own];
            if(source.Empty || !target.Empty && target.Item!=source.Item ||
                !(put?store.Takes(slot,source.Item):pack.Takes(own,source.Item))) return false;
            count=Math.Min(count,Math.Min(source.Count,Items.Of(source.Item).Limit-target.Count));
            if(count<=0) return false;
            if(put)
            {
                var hand=new ItemStore(1);
                if(!Items.Move(pack,own,pack.Revision,hand,0,0,count)) return false;
                deposit=hand.Slots[0];
            }
            pack.Reserved=pocket=own;
            NumberLocker();
            Send(Pack(w=>
            {
                w.Write((byte)Kind.Ask); w.Write(lockerOrder);
                w.Write(site.Id); w.Write(locker); w.Write(store.Revision);
                w.Write((byte)slot); w.Write((byte)count); w.Write(put);
                if(put) CrewGear.State.Write(w,deposit);
            }),0);
            return true;
        }

        void NumberLocker()
        {
            do lockerOrder=BitConverter.ToInt64(Guid.NewGuid().ToByteArray(),0); while(lockerOrder==0);
            checkLocker=Time.unscaledTime+Patience;
        }

        // Exactly the requested amount or nothing. A second reader of the
        // same revision loses the race even if the first took only half.
        internal static bool Exchange(ItemStore store,int seen,int slot,int count,bool put,ref ItemStack stack)
        {
            if(store==null || store.Revision!=seen || (uint)slot>=store.Slots.Length || count<=0) return false;
            var there=store.Slots[slot];
            var hand=new ItemStore(1);
            if(put)
            {
                if(!stack.Valid || stack.Empty || stack.Count!=count || !there.Empty && there.Item!=stack.Item ||
                    there.Count+count>Items.Of(stack.Item).Limit) return false;
                hand.Slots[0]=stack;
                return Items.Move(hand,0,0,store,slot,seen,count);
            }
            if(there.Count<count || !Items.Move(store,slot,seen,hand,0,0,count)) return false;
            stack=hand.Slots[0];
            return true;
        }

        // The guest owns the box. Freeze its contents until the host answers
        // with exactly what was left over, even if the player sets it down.
        // The order is numbered like a move of the pocket, and only one is open.
        Shipment tipping;
        (ushort site,ushort fitting) tipTarget;
        internal void Tip(HomeSite site,ushort locker,Shipment box)
        {
            if(LockerBusy) return;
            tipping=box;
            tipTarget=(site.Id,locker);
            box.TippingPending=true;
            NumberLocker();
            // Save the full box and its award cursor before the host can spend it.
            if(!crew.KeepTip())
            {
                box.TippingPending=false;
                tipping=null;
                return;
            }
            Send(Pack(w=>
            {
                w.Write((byte)Kind.TipBox); w.Write(lockerOrder);
                w.Write(site.Id); w.Write(locker); w.Write(box.Id); w.Write(box.Revision);
            }),0);
        }

        internal static HomeRecord.LockerReceipt Deposit(HomeLedger ledger,ItemStore store,Shipment box,
            string pilot,long number)
        {
            int moved=Expedition.Unload(ledger,store,box,out var rest);
            if(moved>0) box.Hold(rest);
            var receipt=new HomeRecord.LockerReceipt { Pilot=pilot, Order=number, Accepted=moved>0,
                Tip=true, Moved=moved, Rest=rest?.ToArray() };
            ledger.LockerReceipts[pilot]=receipt;
            return receipt;
        }

        bool ServeTip(int source,BinaryReader r)
        {
            long number=r.ReadInt64();
            var site=Ledger.Find(r.ReadUInt16());
            ushort locker=r.ReadUInt16();
            string id=r.ReadString();
            int revision=r.ReadInt32();
            if(!End(r) || number==0) return false;
            string pilot=crew.LockerPilot(source);
            if(Ledger.LockerReceipts.TryGetValue(pilot,out var last) && last.Order==number) return Grant(source,last);
            var box=Pilot(source)?.Mirror?.CarriedBy(source);
            HomeRecord.LockerReceipt receipt;
            if(box is { Kind:FreightKind.Ore, Filled:>0 } && box.Id==id && box.Revision==revision &&
                site!=null && world.Ready(site) && site.Fittings.TryGetValue(locker,out var oven) && oven.Kind==HomeKind.Furnace &&
                site.Lockers.TryGetValue(locker,out var store) && world.Reaches(source,site,oven.Position))
            {
                receipt=Deposit(Ledger,store,box,pilot,number);
                if(receipt.Accepted) Furnaces.Of(site,locker).Operator=source;
                if(receipt.Accepted) game?.Home.Touch();
                Send(Contents(site,locker,store),source);
            }
            else Ledger.LockerReceipts[pilot]=receipt=new HomeRecord.LockerReceipt {
                Pilot=pilot, Order=number, Tip=true, Moved=-1 };
            return Grant(source,receipt);
        }

        bool Tipped(BinaryReader r)
        {
            long number=r.ReadInt64();
            int moved=r.ReadInt32();
            if(tipping==null || number!=lockerOrder) return true;
            if(moved< -1 || moved>tipping.Filled) return false;
            var rest=new List<ItemStack>();
            if(moved>0)
            {
                int left=tipping.Filled-moved;
                for(int n=r.ReadByte();n>0;n--)
                {
                    var stack=CrewGear.State.Stack(r);
                    if(!stack.Valid || stack.Empty || !Stuff.IsOre(stack.Item)) return false;
                    rest.Add(stack);
                    left-=stack.Count;
                }
                if(left!=0) return false;
            }
            if(!End(r)) return false;
            FinishTip(moved,rest);
            return true;
        }

        void FinishTip(int moved,List<ItemStack> rest)
        {
            var box=tipping;
            tipping=null;
            box.TippingPending=false;
            if(moved>0 && tipTarget.fitting==0) box.Hold(rest);
            else if(moved>0) game.FinishTip(box,moved,rest,tipTarget.site,tipTarget.fitting);
            else game.CrewNotice(moved==0?"The furnace tray is full.":"Hold the box near the furnace and try again.");
            crew.LockerSettled(lockerOrder);
        }

        // A successful answer releases the guest's reserved pocket or box.
        // Until the tray and receipt are committed together, even a repeat
        // request must leave that reservation open. Batch moves per host tick.
        readonly Dictionary<string,int> awaitingDisk=new();
        bool saveLockers;
        float retrySave;

        void PublishLockerAnswers()
        {
            if(journal!=null)
            {
                // A disconnect can remove the listener before this tick. Still
                // flush its debit and receipt before answering any other pilot.
                if(saveLockers || Time.unscaledTime-kept>Keep) KeepServerHomes();
                foreach(var pair in awaitingDisk) SendGrant(pair.Value,Ledger.LockerReceipts[pair.Key]);
                awaitingDisk.Clear();
                return;
            }
            if(awaitingDisk.Count==0) return;
            if(crew.CommittedHomes?.LockerReceipts is { } saved)
                foreach(var receipt in saved)
                    if(receipt.Accepted && receipt.Valid && awaitingDisk.TryGetValue(receipt.Pilot,out int peer) &&
                        Ledger.LockerReceipts.TryGetValue(receipt.Pilot,out var live) && live.Order==receipt.Order)
                    {
                        awaitingDisk.Remove(receipt.Pilot);
                        SendGrant(peer,receipt);
                    }
            if(awaitingDisk.Count==0 || !saveLockers && Time.unscaledTime<retrySave) return;
            saveLockers=false;
            retrySave=Time.unscaledTime+Patience;
            Journey.KeepHomes(game,true);
        }

        // One outstanding move per pilot on the ordered Homes channel. A
        // check after a break never tries the move against a newer tray.
        enum LockerResult : byte { Refused, Accepted, CatchingUp }

        bool Grant(int source,HomeRecord.LockerReceipt receipt,bool catchingUp=false)
        {
            if(receipt.Accepted && (journal!=null || game!=null && crew.SavesHomes))
            {
                if(awaitingDisk.TryAdd(receipt.Pilot,source)) saveLockers=true;
                return true;
            }
            awaitingDisk.Remove(receipt.Pilot);
            SendGrant(source,receipt,catchingUp);
            return true;
        }

        void SendGrant(int source,HomeRecord.LockerReceipt receipt,bool catchingUp=false)
        {
            Send(Pack(w=>
            {
                if(receipt.Tip)
                {
                    w.Write((byte)Kind.Tipped); w.Write(receipt.Order); w.Write(receipt.Moved);
                    if(receipt.Moved<=0) return;
                    w.Write((byte)receipt.Rest.Length);
                    foreach(var stack in receipt.Rest) CrewGear.State.Write(w,stack);
                    return;
                }
                w.Write((byte)Kind.Grant); w.Write(receipt.Order);
                w.Write((byte)(receipt.Accepted?LockerResult.Accepted:catchingUp?LockerResult.CatchingUp:LockerResult.Refused));
                if(!receipt.Withdrawal.Empty) CrewGear.State.Write(w,receipt.Withdrawal);
            }),source);
        }

        bool Serve(int source,BinaryReader r,bool check)
        {
            long number=r.ReadInt64();
            if(number==0) return false;
            string pilot=crew.LockerPilot(source);
            Ledger.LockerReceipts.TryGetValue(pilot,out var last);
            var receipt=new HomeRecord.LockerReceipt { Pilot=pilot, Order=number };
            if(check)
            {
                if(!End(r)) return false;
                if(last.Order==number) return Grant(source,last);
                // No request reached us. Record a refusal before refunding.
                Ledger.LockerReceipts[pilot]=receipt;
                return Grant(source,receipt);
            }
            ushort id=r.ReadUInt16();
            ushort locker=r.ReadUInt16();
            int seen=r.ReadInt32(), slot=r.ReadByte(), count=r.ReadByte();
            bool put=r.ReadBoolean();
            var stack=put?CrewGear.State.Stack(r):default;
            if(!End(r) || slot>=ItemStore.Locker || count==0 || !stack.Valid || put && stack.Count!=count) return false;
            if(last.Order==number) return Grant(source,last);
            var site=Ledger.Find(id);
            ItemStore store=null;
            bool catchingUp=site!=null && !world.Ready(site);
            bool open=site!=null && !catchingUp && site.Lockers.TryGetValue(locker,out store) && site.Fittings.TryGetValue(locker,out var thing) &&
                world.Reaches(source,site,thing.Position);
            var bench=open?Benches.State(site,locker):default;
            bool accepted=open && (!put || !bench.Running) && Exchange(store,seen,slot,count,put,ref stack);
            if(accepted && put && site.Fittings[locker].Kind==HomeKind.Furnace && Stuff.IsOre(store.Slots[slot].Item))
                Furnaces.Of(site,locker).Operator=source;
            if(accepted && !put && bench.Finished && Print.Table[bench.Recipe-1].Thing.Item==stack.Item)
                crew.Get<CrewAttributes>().Award(source,Experience.Craft,Print.Table[bench.Recipe-1].ProductId);
            receipt.Accepted=accepted;
            if(accepted && !put) receipt.Withdrawal=stack;
            Ledger.LockerReceipts[pilot]=receipt;
            // Tray and receipt reach the disk together, soon after the move.
            if(accepted) game?.Home.Touch();
            // The next move needs the host's current slots and revision first.
            if(open) Send(Contents(site,locker,store),source);
            return Grant(source,receipt,catchingUp);
        }

        bool Granted(BinaryReader r)
        {
            long number=r.ReadInt64();
            var result=(LockerResult)r.ReadByte();
            if(result>LockerResult.CatchingUp) return false;
            bool accepted=result==LockerResult.Accepted;
            var withdrawal=End(r)?default:CrewGear.State.Stack(r);
            if(!End(r) || !withdrawal.Valid || !accepted && !withdrawal.Empty) return false;
            if(tipping!=null && number==lockerOrder)
            {
                // The box never reached the host. All of its ore is still in it.
                if(accepted) return false;
                FinishTip(-1,null);
                return true;
            }
            if(pocket<0 || number!=lockerOrder) return true;
            if(accepted && deposit.Empty==withdrawal.Empty) return false;
            var stack=accepted?withdrawal:deposit;
            var pack=game.Pack.Store;
            ref var target=ref pack.Slots[pocket];
            if(!stack.Empty && !target.Empty && (target.Item!=stack.Item ||
                target.Count+stack.Count>Items.Of(stack.Item).Limit)) return false;
            pack.Reserved=-1;
            if(!stack.Empty)
            {
                // The pocket may have closed with a suit change. Its contents
                // still belong there, just like items in other closed pockets.
                if(target.Empty) target=stack;
                else
                {
                    target.Count+=stack.Count;
                    target.Charge+=stack.Charge;
                }
                pack.Revision++;
            }
            pocket=-1;
            deposit=default;
            crew.LockerSettled(number);
            game.Pack.Recount();
            if(!accepted) game.CrewNotice(HomeLedger.Explain(result==LockerResult.CatchingUp?HomeRefusal.CatchingUp:HomeRefusal.Changed));
            game.Pack.ContinueBatch(accepted);
            return true;
        }

        internal override Verdict Receive(int source,BinaryReader r) => Take(source,r)?Verdict.Applied:Verdict.Malformed;

        bool Take(int source,BinaryReader r)
        {
            var kind=(Kind)r.ReadByte();
            if(crew.IsHost)
            {
                if(kind==Kind.TipBox) return ServeTip(source,r);
                if(kind is Kind.Ask or Kind.CheckLocker) return Serve(source,r,kind==Kind.CheckLocker);
                if(kind==Kind.RobotPaid) return ChargeRobot(source,r);
                if(kind==Kind.Moved) return Book(source,r);
                if(kind==Kind.Order) return Fulfil(source,r);
                if(kind==Kind.Got) { Arrived(source,r.ReadInt32()); return true; }
                if(kind==Kind.Bring)
                {
                    int kits=r.ReadUInt16(), kg=r.ReadInt32();
                    if(kits>ItemStore.Pack*CrateShelf.Stack || kg is <0 or >ItemStore.Ship*CrateShelf.Stack*Items.KitKg) return false;
                    Settle(source,kits,kg);
                    return true;
                }
                if(kind==Kind.BuyPrint) return ChargePrint(source,r);
                if(kind==Kind.Build) return Build(source,r);
                if(kind!=Kind.Request || !Decode(r,out var edit) || Numbered(edit)) return false;
                edit.Peer=source;
                double spent=0;
                bool kit=edit.Action==HomeAction.Bundle && Holds(source,out spent);
                // The charge of the kit that the host sees in that pack counts.
                if(kit) edit.Amount=edit.Amount&15|Math.Min(edit.Amount>>4,HomePower.PackedCharge(spent))<<4;
                var no=edit.Action==HomeAction.Bundle && !kit?HomeRefusal.Stock:CommitRequest(edit);
                var refusal=edit.Action==HomeAction.SetState && edit.Kind==HomeKind.SandBed?Kind.BedRefused:Kind.Refused;
                Send(no==HomeRefusal.None?new[]{(byte)Kind.Done,(byte)edit.Action,(byte)(edit.Action==HomeAction.Set?Ledger.Left:HomeRefusal.None)}:new[]{(byte)refusal,(byte)no},source);
                return true;
            }
            if(source!=0) return false;
            switch(kind)
            {
                case Kind.Tipped: return Tipped(r);
                case Kind.Workshop:
                case Kind.WorkshopHistory:
                    int bits=r.ReadInt32();
                    if((bits & ~QuestBits.Workshop)!=0) return false;
                    game.HearWorkshop(bits,kind==Kind.WorkshopHistory);
                    return true;
                case Kind.PrintReceipt: return PrintReceipt(r);
                case Kind.Receipt: return Receipt(r);
                case Kind.BedRefused:
                    waiting=0;
                    game.BedRefused((HomeRefusal)r.ReadByte());
                    return true;
                case Kind.Refused:
                    waiting=0;
                    game.Build.Heard((HomeRefusal)r.ReadByte());
                    return true;
                case Kind.Done:
                    waiting=0;
                    var done=(HomeAction)r.ReadByte();
                    game.Build.Settle(done);
                    if((HomeRefusal)r.ReadByte() is var left && left!=HomeRefusal.None) game.Build.Heard(left);
                    if(done==HomeAction.Repair) game.Mended();
                    return true;
                case Kind.Grant: return Granted(r);
                case Kind.Gone:
                    ushort removed=r.ReadUInt16();
                    if(!End(r)) return false;
                    if(Ledger.Find(removed) is HomeSite old) Ledger.Drop(old);
                    return true;
                case Kind.Stock:
                    int peer=r.ReadInt32(), kg=r.ReadInt32();
                    if(kg is <0 or >1000000 || !End(r)) return false;
                    Ledger.Provision(peer,kg);
                    return true;
                case Kind.Answer: return Answered(r);
                case Kind.Locker: return Fill(r);
                case Kind.ChargeRobot: return ChargeRobot(source,r);
                case Kind.Power: return Hear(r);
                case Kind.Fire: return Glow(r);
                case Kind.Robots: return Hears(Ledger,r);
                case Kind.Waits: return Await(Ledger,r);
                case Kind.Site: return Follow(r);
                default: return false;
            }
        }

        bool Holds(int peer,out double spent)
        {
            spent=0;
            var gear=crew.Get<CrewGear>().For(peer);
            if(gear.Pack==null) return false;
            foreach(var s in gear.Pack) if(s.Item==Inventory.Tool.Kit) { spent=s.Charge/s.Count; return true; }
            return false;
        }

        bool Fill(BinaryReader r)
        {
            var site=Ledger.Find(r.ReadUInt16());
            ushort locker=r.ReadUInt16();
            int revision=r.ReadInt32();
            var fresh=new ItemStack[ItemStore.Locker];
            for(int n=r.ReadByte();n>0;n--)
            {
                int slot=r.ReadByte();
                if(slot>=fresh.Length) return false;
                fresh[slot]=CrewGear.State.Stack(r);
            }
            bool bin=!End(r);
            byte stage=bin?r.ReadByte():(byte)0;
            if(site==null || !site.Lockers.TryGetValue(locker,out var store)) return true;
            if(store.Bin!=bin || !store.Load(fresh)) return false;
            if(bin)
            {
                var f=site.Fittings[locker];
                f.State=stage;
                site.Fittings[locker]=f;
            }
            store.Revision=revision;
            return true;
        }

        // Reuse the staging dictionaries across receipts, especially the short
        // ones for a rack pickup. Never give this site to the live ledger.
        readonly HomeSite incoming=new();

        static void Copy<T>(Dictionary<ushort,T> from,Dictionary<ushort,T> to)
        {
            to.Clear();
            if(from==null) return;
            foreach(var entry in from) to.Add(entry.Key,entry.Value);
        }

        bool Follow(BinaryReader r)
        {
            ushort id=r.ReadUInt16();
            bool whole=r.ReadBoolean();
            int revision=r.ReadInt32(), kg=r.ReadInt32(), owner=r.ReadInt32();
            var anchor=Anchor(r);
            string name=r.ReadString();
            var cable=new HomeCable { Carrier=r.ReadInt32(), Ship=r.ReadInt32(), Lever=(HomeLever)r.ReadByte(), Count=r.ReadByte(), Lies=r.ReadBoolean(),
                Spot=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()) };
            var change=new HomeLedger.HomeChange { Action=(HomeAction)r.ReadByte(), Key=r.ReadUInt16(), Fitting=r.ReadUInt16(), Kind=(HomeKind)r.ReadByte(), State=r.ReadByte() };
            if(id is 0 or >HomeLedger.Homes || kg<0 || !anchor.Valid || name.Length>HomeSite.NameLimit || cable.Lever>HomeLever.ToShip || cable.Carrier<-1 || cable.Ship<-1 || !(cable.Spot.sqrMagnitude<1e6f)) return false;
            var current=Ledger.Find(id);
            bool fresh=current==null;
            if(fresh && !whole) return false;
            bool reseated=!fresh && current.Anchor.Level!=anchor.Level;
            bool racks=!whole && change.Action==HomeAction.Haul && change.Kind==HomeKind.Pad &&
                current.Revision==revision && current.Anchor.Equals(anchor);
            // The crew record refers to the new frames and fittings. Read it
            // against those without touching the live crew or its paid orders.
            var site=fresh ? new HomeSite() : incoming;
            site.Id=id;
            if(!fresh)
            {
                Copy(current.Lockers,site.Lockers);
                Copy(whole?null:current.Parts,site.Parts);
                Copy(whole?null:current.Fittings,site.Fittings);
                Copy(whole?null:current.Pads,site.Pads);
                site.Crews.Clear();
                site.Orders.Clear();
                site.Delay=default;
            }
            var faces=new List<(HomePart was,HomePart now)>();
            for(int n=r.ReadUInt16();n>0;n--)
            {
                racks=false;
                var part=new HomePart(r.ReadUInt16(),(HomeKind)r.ReadByte(),r.ReadByte()) { Condition=(PanelCondition)r.ReadByte() };
                if(!part.ValidCondition || !HomeShape.Fits(part.Kind,part.Key)) return false;
                if(!site.Parts.TryGetValue(part.Key,out var was)) was=new HomePart(part.Key,HomeKind.None);
                if(!was.Alike(part)) faces.Add((was,part));
                site.Parts[part.Key]=part;
            }
            for(int n=r.ReadUInt16();n>0;n--) if(site.Parts.Remove(r.ReadUInt16(),out var was)) faces.Add((was,new HomePart(was.Key,HomeKind.None)));
            // Two changes may arrive as one. What is new shows as if it had come by itself.
            if(faces.Count>0 && (change.Action==HomeAction.Set || !whole && change.Action is not (HomeAction.Bundle or HomeAction.Fold or HomeAction.Move))) change.Faces=faces.ToArray();
            for(int n=r.ReadUInt16();n>0;n--)
            {
                racks=false;
                if(!HomeCode.Read(r.ReadBytes(HomeCode.FittingBytes),out var f) || f.Id==0) return false;
                if(f.Kind==HomeKind.OilTank)
                {
                    f.OilGrams=r.ReadInt32();
                    if(f.OilGrams<0 || f.OilGrams>HomeFitting.OilLimit) return false;
                }
                site.Fittings[f.Id]=f;
                if(HomeShape.Store(f.Kind) is ItemStore store &&
                    (!site.Lockers.TryGetValue(f.Id,out var previous) || previous.Bin!=store.Bin)) site.Lockers[f.Id]=store;
            }
            for(int n=r.ReadUInt16();n>0;n--) { racks=false; ushort lost=r.ReadUInt16(); site.Fittings.Remove(lost); site.Lockers.Remove(lost); }
            if(whole) foreach(var locker in new List<ushort>(site.Lockers.Keys)) if(!site.Fittings.ContainsKey(locker)) site.Lockers.Remove(locker);
            if(site.Parts.Count>HomeShape.Parts || site.Fittings.Count>HomeShape.Fittings) return false;
            int size=r.ReadUInt16();
            if(size%HomeCode.RoomBytes!=0) return false;
            var air=r.ReadBytes(size);
            size=r.ReadUInt16();
            var works=r.ReadBytes(size);
            if(works.Length!=size || !HomeShipOrder.Read(r,site)) return false;
            if(!whole && size>0 && works[0] is not (1 or 4)) return false;
            if(!RobotCode.Read(site,works,network:true)) return false;
            // Late word of the same home. A number can also go to a new home elsewhere.
            if(!fresh && revision<current.Revision && anchor.World==current.Anchor.World && anchor.East==current.Anchor.East && anchor.North==current.Anchor.North) return true;
            // Only an unchanged charger can reuse the guest's robots.
            foreach(var bay in site.Fittings.Values)
                if(bay.Kind==HomeKind.Charger && !site.Crews.ContainsKey(bay.Id) &&
                    (whole || !current.Crews.TryGetValue(bay.Id,out var previous) || previous.Solo!=bay.Solo)) return false;

            // Keep views, power and air bound to the same site. A rack receipt
            // only names the crews that changed and preserves their local pace.
            if(!fresh)
            {
                Copy(site.Parts,current.Parts);
                Copy(site.Fittings,current.Fittings);
                Copy(site.Lockers,current.Lockers);
                Copy(site.Ships,current.Ships);
                Copy(site.Pads,current.Pads);
                // Paid orders travel whole. Adopt prunes any removed chargers.
                if(whole)
                {
                    current.Orders.Clear();
                    current.Orders.AddRange(site.Orders);
                    current.Delay=site.Delay;
                    current.Barred.Clear();
                }
                foreach(var (key,crew) in site.Crews)
                {
                    current.Crews.TryGetValue(key,out var had);
                    if(had!=null && !crew.Solo) had.Expand(site.Fittings[key]);
                    // The number of a charger that was packed can come back with one robot.
                    if(had?.Solo==crew.Solo) had.Take(crew);
                    else current.Crews[key]=crew;
                }
                site=current;
            }
            (site.Owner,site.Revision,site.Stock,site.Anchor,site.Name)=(owner,revision,kg,anchor,name);
            site.Cable=cable;
            if(racks && faces.Count==0 && air.Length==0)
            {
                // No floors, rooms or cables to reconstruct on a pickup.
                site.ClearIdlePiles();
                game.Home.Touch();
                return true;
            }
            Ledger.Adopt(site,game.Home);
            HomeCode.Air(site,air);
            game.Home.Edited(site,whole && !fresh || reseated?default:change);
            return true;
        }
    }
}
