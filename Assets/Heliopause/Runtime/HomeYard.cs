using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;
using Part=Heliopause.HomeParts.Part;

namespace Heliopause
{
    // Power as it stands on the ground: what turns, what glows, the sockets,
    // the cables and the ship on the end of one. HomePower does the sums.
    internal sealed partial class HomeField
    {
        internal const float Pivot=1.42f; // Height of a panel's hinge.

        internal sealed class Mover
        {
            internal ushort Id;
            internal Part Part;
            internal Vector3 At;
            internal Quaternion Turn;
            internal Vector4 Shift, Room;
            internal float Angle, Rate, Tilt;
            internal bool Seen, Lee;
            internal Collider Solid;
            internal List<(Part part,Matrix4x4 pose)> ArrayParts;
            internal Vector4 Ground;
            internal float Open=1;
        }

        bool Host => game.Crew?.Active!=true || game.Crew.IsHost;
        double Weather => game.weather.Airflow.Seconds;

        // Fittings and doors by the number of their socket, for the cell ledger.
        internal bool Seat(int slot,out HomeSite site,out Pose seat) => Seat(Ledger,slot,out site,out seat);

        internal static bool Seat(HomeLedger ledger,int slot,out HomeSite site,out Pose seat)
        {
            seat=default;
            site=ledger.Find(HomeSite.SiteOf(slot));
            if(site==null) return false;
            int number=slot&15;
            foreach(var f in site.Fittings.Values)
            {
                if(f.Kind!=HomeKind.Dock || HomeShape.Socket(f.State) is not (>=0 and int n) || number-n is <0 or >1) continue;
                seat=new Pose(f.Position+f.Rotation*new Vector3((number-n)*.41f-.205f,.86f,.118f),f.Rotation*Quaternion.Euler(0,180,0));
                return true;
            }
            foreach(var p in site.Parts.Values)
            {
                if(p.Kind!=HomeKind.FieldDoor || HomeShape.Socket(p.State)!=number) continue;
                var turn=Quaternion.Euler(0,HomeShape.Yaw(p),0);
                seat=new Pose(HomeShape.Centre(p.Key)+turn*new Vector3(.885f,.78f,.222f),turn*Quaternion.Euler(0,180,0));
                return true;
            }
            return false;
        }

        // A cell in a home that could not be read stays with that home.
        internal bool Seats(int slot) => Seat(slot,out _,out _) || Ledger.Unread.Exists(s=>s.Id==HomeSite.SiteOf(slot));

        public bool Celled(int slot) => game.Cells?.Ledger.At(CellPlace.Home,-1,slot)!=null;
        internal bool Charges(FuelCell cell) => cell.Charge<FuelCell.Capacity && Ledger.Find(HomeSite.SiteOf(cell.Slot))?.Power.Docking==true;

        // Where a pilot's feet are, in the axes of a home.
        bool Feet(int peer,HomeSite site,out Vector3 local)
        {
            local=default;
            if(peer==game.FreightPeer && game.Crew?.Visiting!=true)
            {
                if(site.Anchor.World!=OceanWorld.World || game.InOrbit) return false;
                local=Into(site,game.transform.position);
                return true;
            }
            return game.Crew?.Pilot(peer) is CrewPilot pilot && Aboard(pilot.Aboard,site,pilot.Frame.Feet,out local);
        }

        // A point of one ship in the axes of a home, from both positions on the
        // planet, so that it holds however far the host itself is.
        bool Aboard(int ship,HomeSite site,Vector3 point,out Vector3 local)
        {
            local=default;
            double east, north, height;
            Vector3 p;
            if(ship==game.FreightPeer && game.Crew?.Visiting!=true)
            {
                if(game.InOrbit || OceanWorld.World!=site.Anchor.World) return false;
                p=game.Rotation*point;
                (east,north,height)=(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,game.Local.Position.y);
            }
            else
            {
                if(game.Crew?.Pilot(ship) is not CrewPilot pilot || pilot.Frame.Orbit || pilot.Frame.World!=site.Anchor.World) return false;
                p=pilot.Frame.Rotation.normalized*point;
                (east,north,height)=(pilot.Frame.Latitude*OceanWorld.Radius,pilot.Frame.Longitude*OceanWorld.Radius,pilot.Frame.Altitude);
            }
            var flat=site.Local(east+p.x,north+p.z);
            local=new Vector3(flat.x,(float)(height+p.y-site.Anchor.Level),flat.y);
            return true;
        }

        internal bool AtBed(int peer,HomeSite site,HomeFitting bed) =>
            game.Crew.Pilot(peer) is CrewPilot pilot && pilot.Frame.Outside && !pilot.Frame.Lost &&
            Feet(peer,site,out var feet) && site.RoomAt(feet+Vector3.up*.35f) is HomeShape.Room &&
            (feet+Vector3.up*.9f-bed.Position).sqrMagnitude<=4*4;

        public bool Beside(int peer,HomeSite site,Vector3 local,float reach) =>
            Feet(peer,site,out var feet) && (feet+Vector3.up*.9f-local).sqrMagnitude<=reach*reach;

        internal static Block YardClearance(in HomeFitting spot)
        {
            var bulk=HomeShape.Bulk(spot.Kind);
            float margin=spot.Kind==HomeKind.SolarArray?1:.8f;
            return new Block { Centre=spot.Position+Vector3.up*(bulk.y*.5f+.25f), Turn=spot.Rotation,
                Half=new Vector3(bulk.x*margin,bulk.y*.5f-.25f,bulk.z*margin) };
        }

        // Trees, rocks and ships in the way of what stands in the yard.
        public HomeRefusal Standing(HomeSite site,in HomeFitting spot)
        {
            if(site.Anchor.World!=OceanWorld.World) return HomeRefusal.None;
            Locate(site,out var at,out var facing);
            var bulk=HomeShape.Bulk(spot.Kind);
            var foot=at+facing*spot.Position;
            if(NearShip(foot,site.Anchor.Heading)) return HomeRefusal.Ship;
            site.Plan(spot.Position,out double e,out double n);
            if(spot.Mount==HomeMount.Ground && OceanWorld.OverlapsRock(e,n,bulk.x*.6f)) return HomeRefusal.Rock;
            bool array=spot.Kind==HomeKind.SolarArray;
            if(array)
            {
                for(int i=0;i<4;i++)
                {
                    var leg=HomeArray.Foot(i);
                    var point=spot.Position+spot.Rotation*new Vector3(leg.x,0,leg.y);
                    if(!Under(site,point,out float y) || Abs(y-point.y)>.3f) return HomeRefusal.Steep;
                }
            }
            var volume=YardClearance(spot);
            int count=Physics.OverlapBoxNonAlloc(at+facing*volume.Centre,volume.Half,hits,facing*volume.Turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var other=hits[i];
                if(other.transform==game.transform || GroundBed.Terrain(other)) continue;
                // Its own face, when it is moved. The ledger knows all the others.
                if(Sail(other)) continue;
                if(root && other.transform.IsChildOf(root))
                {
                    // A mast between two walls would be in the way of its own rotor.
                    if(spot.Mount==HomeMount.Ground) return HomeRefusal.Room;
                    continue;
                }
                return other.TryGetComponent<FloraTrunk>(out _)?HomeRefusal.Tree:other.name=="Fractured basalt"?HomeRefusal.Rock:HomeRefusal.Room;
            }
            return HomeRefusal.None;
        }

        // The brake is on from the start if the rotor goes up in half a gale.
        void Shy(HomeSite site,ushort id)
        {
            if(!Host || !site.Fittings.TryGetValue(id,out var f)) return;
            var sky=new HomeSky(HomePower.Spot(site),BinarySystem.Time,(float)Weather);
            if(sky.Speed>HomeSources.Shy) f.State|=HomeFitting.Stopped;
            site.Fittings[id]=f;
        }

        // A home runs while a pilot is within 400 m or a ship is on its cable.
        // Otherwise it only remembers when it was last worked out.
        void Run(View v,float dt)
        {
            var site=v.Site;
            if(Time.time-v.Looked>.25f)
            {
                v.Looked=Time.time;
                if(v.Awake || site.Cable.Plugged || v.Distance<Working || site.Crews.Count>0 && Attended(site)) v.Sky=new HomeSky(HomePower.Spot(site),BinarySystem.Time,(float)Weather);
            }
            if(v.Awake) Probe(v,dt);
            if(!Host) return;
            foreach(var (id,ship) in site.Ships)
                if(ship.Carrier>=0 && (!Afoot(ship.Carrier) ||
                    !Beside(ship.Carrier,site,site.DrayPose(site.Fittings[id]).MultiplyPoint3x4(HomeShipOrder.Feed.Seat),10)))
                    Ledger.ReleaseWire(site,id);
            double now=BinarySystem.Time;
            if(double.IsNaN(site.Epoch) || now<site.Epoch) site.Clock(now,Weather);
            bool attended=v.Distance<Working || Attended(site);
            bool near=attended || site.Cable.Plugged;
            // A cable can keep the lights on, but only a pilot tends the bin.
            // Never use the power clock's catch-up interval for a pasture.
            if(attended && site.Lockers.Count>0 && (v.CompostSeconds+=dt)>=5)
            {
                v.CompostSeconds-=5;
                if(site.Has(HomeKind.Compost)) HomeCompost.Step(site,attended,HomeCompost.Warm(site));
            }
            double gap=now-site.Epoch;
            if(!near)
            {
                if(!v.Dormant) Depart(v);
                v.Dormant=true;
                if(site.Crews.Count>0 && (gap>=2 || v.Owed>0)) Sleep(v,now);
                return;
            }
            v.Owed=0;
            if(v.Awake && !site.Unsettled) v.Unsafe=false;
            if(gap<=0) return;
            Wire(site);
            if(v.Dormant || gap>90)
            {
                bool back=v.Dormant;
                v.Dormant=false;
                // The air slept since the last visit, not only since the last look.
                if(gap>5) Refresh(v,Math.Max(gap,v.Asleep),site.Power.Settle(site,now,Weather));
                HomeLedger.Yield(site);
                if(back && site.Told>=0 && site.Stock>=site.Told+5) game.CrewNotice($"Soil press made {site.Stock-site.Told:N0} blocks");
                site.Told=site.Stock;
                v.Stale|=HomeParts.Heap(site.Stock)!=v.Heap;
                if(gap>5) return;
            }
            if(v.Sky.Star.Distance==0) return;
            if(!site.Cable.Free && game.Crew?.RestoringFlight!=true) Watch(v);
            var load=Loads(v);
            // Chargers share the lighting circuit. Bill only this frame and
            // credit the same docked units before any can leave the yard.
            double seconds=Math.Min(gap,Math.Min(dt,.1f));
            double builders=BuilderEnergy(site,seconds,false);
            load.Lights+=builders*3600/gap;
            // Only the current attended frame, even if the home clock skipped ahead.
            if(!grass) grass=game.weather.GetComponent<FloraField>();
            var cases=grass && grass.HasCases?grass.FloorCases(site,dt):null;
            if(cases!=null) load.Cases=cases.DemandKWh*3600/gap;
            int produced=Produce(Ledger,site,v.Sky,load,gap,site.Cable.Plugged?ShipRoom(site):0,dt,ref v.Runoff);
            if(produced>0) v.Stale|=HomeParts.Heap(site.Stock)!=v.Heap;
            if(builders>0 && !site.Power.Dark) BuilderEnergy(site,seconds,true);
            cases?.Deliver(grass,site.Power.CaseKWh);
            site.Told=site.Stock;
            site.Clock(now,Weather);
        }

        internal static int Produce(HomeLedger ledger,HomeSite site,in HomeSky sky,HomePower.Load load,double gap,double room,float dt,ref float runoff)
        {
            site.Power.Gather(site,sky,out double sun,out double wind);
            load.Heating=site.Air.Heating(gap,load.Outside);
            site.Power.Step(gap,sun,wind,load,site.Cable.Plugged?site.Cable.Lever:HomeLever.Off,room);
            if(!site.Power.Dark) ledger.CheckRoom(site);
            site.Air.Condition(gap,load.Outside,site.Power.Share,site.Power.HeaterShare);
            site.Nights.Record(site,site.Epoch,site.Epoch+gap,sky.Star.Direction.y<=0,site.Power.Share);
            ledger.CollectRain(site,sky.Rain,load.Outside,dt,ref runoff);
            Furnaces.Run(site,true,gap);
            return HomeLedger.Yield(site);
        }

        internal bool ReadAtPass(HomeSite site,double epoch)
        {
            if(!Host || !double.IsFinite(site.Epoch)) return false;
            if(site.Epoch>=epoch) return true;
            // Crews and connected ships have their own clocks. Leave them
            // alone if they have not yet produced a reading for this tick.
            var view=Of(site);
            if(site.Cable.Plugged || view is { Dormant:false } || view!=null && site.Crews.Count>0) return false;
            double span=BinarySystem.Time-site.Epoch;
            if(span<=0) return false;
            double weather=site.Weather+(Weather-site.Weather)*(epoch-site.Epoch)/span;
            Wire(site);
            site.Power.Settle(site,epoch,weather);
            HomeLedger.Yield(site);
            return true;
        }

        // Every reader sees the store as it is now, near or far.
        internal void Settle()
        {
            if(!Host) return;
            foreach(var site in Ledger.Sites)
            {
                double now=BinarySystem.Time;
                if(double.IsNaN(site.Epoch) || now<site.Epoch) { site.Clock(now,Weather); continue; }
                if(site.Cable.Plugged || Of(site) is { Dormant:false }) continue;
                if(Of(site) is View v && site.Crews.Count>0) Sleep(v,now);
                else
                {
                    Wire(site);
                    site.Power.Settle(site,now,Weather);
                    HomeLedger.Yield(site);
                }
            }
        }

        // A crew session has clocks of its own. The homes keep what they hold.
        internal void Rebase()
        {
            foreach(var site in Ledger.Sites)
                site.Clock(BinarySystem.Time,Weather);
        }

        void Wire(HomeSite site) => Wire(site,game.Cells?.Ledger);

        internal static void Wire(HomeSite site,CellLedger ledger)
        {
            var cells=site.Power.Cells;
            cells.Clear();
            ledger?.Wired(site.Id,cells);
        }

        bool Attended(HomeSite site)
        {
            if(game.Crew?.Active!=true) return false;
            foreach(var pilot in game.Crew.Pilots)
                if(pilot.Peer!=game.FreightPeer && (Nearby(pilot,site,Working) ||
                    pilot.Frame.Outside && Feet(pilot.Peer,site,out var feet) && feet.sqrMagnitude<Working*Working)) return true;
            return false;
        }
        internal bool Nearby(CrewPilot pilot,HomeSite site,float range) => Nearby(game.Crew,pilot,site,range);
        internal static bool Nearby(CrewSession crew,CrewPilot pilot,HomeSite site,float range) => crew.Pilot(pilot.Aboard) is CrewPilot deck && !deck.Frame.Orbit &&
            deck.Frame.World==site.Anchor.World && FreightRoute.Offset(site.Anchor.World,deck.Frame.Latitude,deck.Frame.Longitude,site.Anchor.East,site.Anchor.North).magnitude<range;

        // Air units work harder while a room fills. People breathe, suits drink.
        internal static HomePower.Load Loads(HomeSite site,bool awake,double? epoch=null)
        {
            var load=HomePower.Idle(site,epoch);
            foreach(var g in site.Air.Rooms)
                if(awake && g.Units>0 && !g.Exposed && g.Oxygen<98.5) load.Air+=g.Units*(HomePower.FillKW-HomePower.UnitKW)-HomePower.CellKW*g.Cells;
            return load;
        }

        internal static void Person(ref HomePower.Load load,HomeAir.Gas gas,bool suit,bool filling)
        {
            if(gas==null || gas.Units==0) return;
            if(!suit) load.Air+=HomePower.BreathKW;
            if(filling) load.Air+=HomePower.SuitKW;
        }

        static double BuilderEnergy(HomeSite site,double seconds,bool deliver)
        {
            double total=0;
            foreach(var crew in site.Crews.Values)
            {
                if(crew.Source!=RobotCrew.Home) continue;
                if(!deliver && (!site.Fittings.TryGetValue(crew.Id,out var bay) || !WiredCharger(site,bay,false)))
                {
                    crew.Source=RobotCrew.None;
                    crew.Asked=0;
                    crew.Revision++;
                    continue;
                }
                foreach(var u in crew.Units)
                {
                    if(u.Out || !u.Charging) continue;
                    double want=u.Demand(seconds);
                    total+=want;
                    if(deliver) crew.Deliver(u,want);
                }
            }
            return total;
        }

        HomePower.Load Loads(View v)
        {
            var site=v.Site;
            var load=Loads(site,v.Awake);
            if(Here==site) Person(ref load,Gas,game.OnSuit,game.DrinkingAir);
            if(game.Crew?.Active!=true) return load;
            var gear=game.Crew.Get<CrewGear>();
            foreach(var pilot in game.Crew.Pilots)
            {
                if(pilot.Peer==game.FreightPeer || !pilot.Frame.Outside || !Feet(pilot.Peer,site,out var feet)) continue;
                var state=gear.For(pilot.Peer);
                Person(ref load,site.Air.At(site.RoomAt(feet+Vector3.up*.35f)),state.OnSuit,state.Refilling);
            }
            return load;
        }

        // The cable

        internal HomeSite Carried
        {
            get
            {
                var sites=Ledger.Sites;
                for(int i=0;i<sites.Count;i++) if(sites[i].Cable.Carrier==game.FreightPeer) return sites[i];
                return null;
            }
        }
        internal HomeSite Fed(int ship)
        {
            var sites=Ledger.Sites;
            for(int i=0;i<sites.Count;i++) if(sites[i].Cable.Ship==ship) return sites[i];
            return null;
        }
        // Above zero while the ship feeds the home, below while it is fed.
        internal float ShipKW(int ship) => Fed(ship) is HomeSite site && Abs((float)site.Power.Now.Ship)>=.05f?(float)site.Power.Now.Ship:0;

        ShipType PortHull(int ship) => ship==game.FreightPeer ? game.Hull : game.Crew?.Pilot(ship)?.Hull ?? ShipType.Kestrel;
        PowerPort.Socket Socket(int ship) => PortHull(ship).Port;
        bool Ported(int ship) => ship==game.FreightPeer?game.Model!=null:game.Crew?.Pilot(ship)!=null;
        bool Settled(int ship,bool plugged=false)
        {
            // After Continue the struts can move a parked ship faster than the
            // plug-in limit. Lift clears Lying immediately, even on loaded legs.
            if(ship==game.FreightPeer && game.Crew?.Visiting!=true)
                return Lying(game) && !game.Lost && (game.PilotSpeed<=.3f || plugged && game.Local.Sprung);
            return game.Crew?.Pilot(ship) is CrewPilot pilot && pilot.Frame.Landed && !pilot.Frame.Afloat && !pilot.Frame.Orbit && !pilot.Frame.Lost && pilot.Frame.Velocity.sqrMagnitude<=.09f;
        }

        internal bool Port(HomeSite site,int ship,out Vector3 local) => CableReach(site,ship,out local)==HomeRefusal.None;

        // A long sight line alone can mean poor aim. Only redirect the pilot
        // when Swift's socket faces sky and even the vertical gap beats hand reach.
        internal bool PortFacesSky => game.Hull==ShipType.Swift && game.Crew?.Visiting!=true &&
            (game.Rotation*game.Hull.Port.Facing*Vector3.forward).y>.7f;

        internal bool PumpAt(int ship) => game.Drill.Portable.Plugged && game.Drill.PumpShip==ship;
        internal bool PumpInReach(HomeSite site) => game.Drill.Portable.Plugged &&
            Settled(game.Drill.PumpShip) && Port(site,game.Drill.PumpShip,out _);
        bool Available(int ship) => Settled(ship) && Fed(ship)==null && !PumpAt(ship);

        internal bool HighPort(HomeSite site) => PortFacesSky && Available(game.FreightPeer) &&
            Port(site,game.FreightPeer,out _) &&
            (!game.Outside || (game.Rotation*(game.Hull.Port.Contact-game.eyes.transform.position)).y>
                Expedition.HandReach);

        // Choose a socket before the carrier walks up to it. AtPort also checks hand reach.
        internal bool CableTarget(HomeSite site,out Vector3 local) => CableTarget(site,out local,out _);

        internal bool CableTarget(HomeSite site,out Vector3 local,out int ship)
        {
            int own=game.FreightPeer;
            if(Available(own) && Port(site,own,out local)) { ship=own; return true; }
            if(game.Crew?.Active==true)
                foreach(var pilot in game.Crew.Pilots)
                    if(pilot.Peer!=own && Available(pilot.Peer) && Port(site,pilot.Peer,out local)) { ship=pilot.Peer; return true; }
            ship=-1;
            local=default;
            return false;
        }

        HomeRefusal CableReach(HomeSite site,int ship,out Vector3 local)
        {
            local=default;
            return site.CableOutlet(out var post)?CableReach(site,ship,post,out local):HomeRefusal.Reach;
        }

        internal HomeRefusal CableReach(HomeSite site,int ship,in HomeFitting post,out Vector3 local)
        {
            local=default;
            if(!Ported(ship) || !Aboard(ship,site,Socket(ship).Contact,out local)) return HomeRefusal.Reach;
            return CableReach(local,post);
        }

        internal static HomeRefusal CableReach(Vector3 local,in HomeFitting post) =>
            (local-Outlet(post)).magnitude<=HomeCable.Length?HomeRefusal.None:HomeRefusal.ShortCable;

        internal static PowerPort.Socket DoorPort(in HomeFitting outlet) =>
            new(outlet.Position+Vector3.up*.52f,outlet.Rotation);
        internal static Vector3 Outlet(in HomeFitting post) => post.Kind==HomeKind.FieldDoor?
            DoorPort(post).Contact+post.Rotation*Vector3.forward*.205f:post.Position+post.Rotation*new Vector3(0,.505f,.09f);

        public HomeRefusal AtPort(int peer,int ship,HomeSite site)
        {
            if(PumpAt(ship)) return HomeRefusal.Port;
            if(!Settled(ship)) return HomeRefusal.Unsettled;
            var why=CableReach(site,ship,out var port);
            if(why==HomeRefusal.ShortCable && PortHull(ship)==ShipType.Swift) return HomeRefusal.SwiftTooFar;
            if(why!=HomeRefusal.None) return why;
            return Beside(peer,site,port,PowerPort.Reach+1.2f)?HomeRefusal.None:HomeRefusal.Reach;
        }

        internal bool ReturningPort(HomeSite site,int peer,out Vector3 port)
        {
            port=default;
            return Settled(peer,plugged:true) && !PumpAt(peer) && Fed(peer)==null && Port(site,peer,out port);
        }

        // The host lets go of the plug before anything pulls on it.
        bool Afoot(int peer) => peer==game.FreightPeer?game.Outside && Inventory.OnFoot(game):game.Crew?.Pilot(peer)?.Frame is { Outside:true, Seated:false };

        void Watch(View v)
        {
            var site=v.Site;
            if(site.Cable.Plugged)
            {
                if(Settled(site.Cable.Ship,plugged:true) && Port(site,site.Cable.Ship,out var port)) site.Cable.Spot=port;
                else Ledger.Release(site,CableEnd.Left);
                return;
            }
            if(site.Cable.Lies) return;
            // Nobody drags it through a hatch or onto a trike. It slips from the
            // hand and stays where that happened.
            int peer=site.Cable.Carrier;
            if(!Afoot(peer) || !Feet(peer,site,out var feet) || !Drawn(site,feet,out float length,out _) || length>HomeCable.Length+2.5f)
                Ledger.Release(site,CableEnd.Stretched);
            else if(length<HomeCable.Length+.3f) site.Cable.Spot=feet;
        }

        // After Continue the cable is only kept if both ends still meet.
        internal void Recheck()
        {
            foreach(var site in Ledger.Sites)
                if(site.Cable.Plugged && (!Settled(site.Cable.Ship,plugged:true) || !Port(site,site.Cable.Ship,out _))) Ledger.Release(site,CableEnd.None);
        }

        readonly AudioClip plugIn=Resources.Load<AudioClip>("Outdoors/TripodPlug");
        readonly AudioClip pullOut=Resources.Load<AudioClip>("Outdoors/TripodRelease");

        void Plugged(HomeSite site,in HomeLedger.HomeChange change)
        {
            var end=(CableEnd)change.State;
            if(end!=CableEnd.None) game.CrewNotice(end==CableEnd.Left?"Power cable dropped on the ground":"Power cable lies on the ground");
            if(!site.CableOutlet(out var post) || Of(site) is not View v) return;
            Locate(site,out var at,out var facing);
            var where=at+facing*(post.Position+Vector3.up);
            var ask=(CableAsk)change.Key;
            if(ask==CableAsk.Stow && site.Cable.Free && v.Laid.from!=default) v.Wound=Time.time;
            if(site.Cable.Lies) where=at+facing*site.Cable.Spot;
            // On Take the cable has already left the socket. Follow the hand
            // at Swift, which can be thirty metres from the reel.
            if((ask is CableAsk.Connect or CableAsk.Take) && End(site,out var tip,out _,out _))
                where=at+facing*tip;
            CableSound(ask,where);
        }

        internal void CableSound(CableAsk ask,Vector3 where)
        {
            var clip=ask switch
            {
                CableAsk.Connect=>plugIn,
                CableAsk.Take=>pullOut,
                CableAsk.Lever=>latching.Next(),
                _=>setting.Next()
            };
            // The short detent has about 9 dB less energy than insertion.
            // Leave 3 dB of that difference for its much sharper peak.
            float gain=ask switch { CableAsk.Take=>1.95f, CableAsk.Connect=>1f, CableAsk.Lever=>.38f, _=>.55f };
            Cue(clip,where,gain,workshop:true);
        }

        internal HomeRefusal Ask(HomeSite site,CableAsk ask,int ship=0,HomeLever lever=HomeLever.Off) => Submit(new HomeEdit
        {
            Action=HomeAction.Cable, Site=site.Id, Revision=site.Revision, Amount=(int)ask|ship<<2, State=(byte)lever, FoundState=(byte)site.Cable.Lever
        });

        // Runs inside the ship's own flight step, before its bus is worked out.
        internal void Exchange(float dt)
        {
            if(!(dt>0) || Fed(game.FreightPeer) is not HomeSite site) return;
            if(!Host) { game.Crew.Get<CrewHomes>().Exchange(site,dt); return; }
            var power=site.Power;
            if(site.Cable.Lever==HomeLever.FromShip) power.Book(game.Power.Give(power.Want(dt,.1)));
            if(power.Out>0) power.Collect(game.Power.Take(power.Out));
        }

        double ShipRoom(HomeSite site) => site.Cable.Ship==game.FreightPeer?game.Power.Room:game.Crew?.Get<CrewHomes>()?.RoomOf(site)??0;

        // Moving parts and lights

        void Fixture(View v,HomeFitting f,Vector4 room,float warm,Adder add)
        {
            var shift=Dirt(f.Id*37+(int)f.Kind,warm,warm);
            Mover Move(Part part,Vector3 at)
            {
                var m=v.Movers.Find(o=>o.Id==f.Id && o.Part==part);
                if(m==null) v.Movers.Add(m=new Mover { Id=f.Id, Part=part });
                (m.At,m.Turn,m.Shift,m.Room)=(at,f.Rotation,shift,room);
                return m;
            }
            switch(f.Kind)
            {
                case HomeKind.SolarArray:
                    var array=Move(Part.ArrayBase,f.Position+Vector3.up*HomeArray.Hub);
                    array.ArrayParts??=new(64);
                    if(v.Deploy.Contains(f.Id) || !array.Seen && f.Folded) array.Open=0;
                    for(int i=0;i<4;i++)
                    {
                        var foot=HomeArray.Foot(i);
                        var p=f.Position+f.Rotation*new Vector3(foot.x,0,foot.y);
                        array.Ground[i]=Under(v.Site,p,out float y)?y-p.y:0;
                    }
                    break;
                case HomeKind.Solar: Move(Part.SolarFace,f.Position+Vector3.up*Pivot); break;
                case HomeKind.Turbine: Move(Part.Rotor,f.Position+Vector3.up*(HomeSources.Hub-1.25f)); break;
                case HomeKind.Press:
                    Move(Part.Ram,f.Position+f.Rotation*new Vector3(.17f,.5f,0));
                    Bales(v,f,room,add);
                    break;
                case HomeKind.PowerPost:
                    Move(Part.Lever,f.Position+f.Rotation*new Vector3(0,.98f,.055f));
                    if(v.Site.Cable.Free && v.Wound<0) add(Part.Plug,Outlet(f)+f.Rotation*new Vector3(0,.187f,.02f),f.Rotation*Quaternion.Euler(70,0,0),Vector3.one,room,0,f.Id,false,warm,warm);
                    break;
                case HomeKind.Battery:
                    for(int i=0;i<5;i++)
                    {
                        v.Lights.Add((v.Pieces.Count,f.Id,i));
                        add(Part.Light,f.Position+f.Rotation*new Vector3((2-i)*.062f,.713f,.231f),f.Rotation,new Vector3(1,.45f,1),room,0,f.Id,true);
                    }
                    break;
            }
        }

        // The stock of a home lies beside its press, two stacks at most.
        void Bales(View v,HomeFitting f,Vector4 room,Adder add)
        {
            v.Heap=HomeParts.Heap(v.Site.Stock);
            for(int i=0;i<v.Heap;i++)
            {
                var at=f.Position+f.Rotation*new Vector3(1,0,i%2==0?-.29f:.29f);
                if(!Under(v.Site,at,out float y) || Abs(y-f.Position.y)>.5f) continue;
                at.y=y+i/2*.126f;
                add(Part.Bale,at,f.Rotation*Quaternion.Euler(0,(i*37%7-3)*1.3f,0),Vector3.one,room,0,f.Id);
            }
        }

        // Cables from the yard to the nearest deck, and the sockets.
        readonly List<Vector3> path=new();
        void Yard(View v)
        {
            var site=v.Site;
            v.Movers.RemoveAll(m=>!site.Fittings.ContainsKey(m.Id) && Thin(m));
            v.Checked=0;
            YardCords(v,site.Has(HomeKind.Furnace)?Supply(site):FurnaceFeed.None);
            v.Laid=default;
            var kept=new HashSet<int>();
            void Socket(int number,ushort wall=0)
            {
                int slot=site.Slot(number);
                if(number<0 || !Seat(slot,out _,out var seat)) return;
                kept.Add(slot);
                foreach(var (socket,mount,_) in v.Sockets)
                    if(socket.Slot==slot) { mount.SetLocalPositionAndRotation(seat.position,seat.rotation); return; }
                var receiver=new GameObject("Home cell socket").transform;
                receiver.SetParent(v.Root,false);
                receiver.SetLocalPositionAndRotation(seat.position,seat.rotation);
                v.Sockets.Add((new CellSocket(game.Cells,CellPlace.Home,slot,receiver,v.Shell.transform),receiver,wall));
                receiver.gameObject.SetActive(v.Distance<90 && !v.Rising.ContainsKey(wall));
            }
            if(game.Cells!=null)
            {
                foreach(var f in site.Fittings.Values)
                    if(f.Kind==HomeKind.Dock && HomeShape.Socket(f.State) is >=0 and int n) { Socket(n); Socket(n+1); }
                foreach(var p in site.Parts.Values) if(p.Kind==HomeKind.FieldDoor) Socket(HomeShape.Socket(p.State),p.Key);
            }
            for(int i=v.Sockets.Count-1;i>=0;i--)
            {
                if(kept.Contains(v.Sockets[i].socket.Slot)) continue;
                v.Sockets[i].socket.Dispose();
                Object.Destroy(v.Sockets[i].mount.gameObject);
                v.Sockets.RemoveAt(i);
            }
        }

        internal enum FurnaceFeed { None, Cold, Floor, Post }

        // The floor can still feed the controls below the melting reserve.
        static FurnaceFeed Supply(HomeSite site) => !site.Power.PanelsPowered && Cold(site)?FurnaceFeed.Cold:
            site.Cable.Plugged && site.Cable.Lever==HomeLever.FromShip?FurnaceFeed.Post:FurnaceFeed.Floor;

        // One mesh with the other fixed leads. Re-sample when the home,
        // supply or set of visible furnaces changes.
        void YardCords(View v,FurnaceFeed feed)
        {
            var site=v.Site;
            v.Feed=feed;
            HomeFitting post=default;
            bool direct=feed==FurnaceFeed.Post && site.Find(HomeKind.PowerPost,out post);
            v.Cords??=new HomeCord("Home yard cables",v.Root);
            v.Cords.Clear();
            foreach(var f in site.Fittings.Values)
            {
                if(f.Kind==HomeKind.Furnace && feed is FurnaceFeed.Post or FurnaceFeed.Floor)
                {
                    if(v.Stoves.TryGetValue(f.Id,out var stove) && stove.model.ShellVisible) FurnaceLead(v,f,post,direct);
                    continue;
                }
                if(f.Mount!=HomeMount.Ground || !HomeShape.Wired(f.Kind)) continue;
                Lead(site,f,path);
                v.Cords.Add(path,.014f);
            }
            v.Cords.Present();
        }

        const float Jacket=.027f;
        readonly HomeWay fixedWay=new();

        // The circular fittings on the two cheeks of the drum. Use the
        // nearer one and leave the front boot free for the ship.
        static Vector3 Hub(HomeFitting post,Vector3 source,out Vector3 side)
        {
            side=post.Rotation*Vector3.right;
            if(Vector3.Dot(source-post.Position,side)<0) side=-side;
            return post.Position+side*.232f+post.Rotation*new Vector3(0,.235f,-.01f);
        }

        void FurnaceLead(View v,HomeFitting oven,HomeFitting post,bool direct)
        {
            var socket=oven.Position+oven.Rotation*new Vector3(-.45f,.23f,-.04f);
            var outwards=oven.Rotation*Vector3.left;
            if(direct)
            {
                var end=Hub(post,socket,out var side);
                FixedLead(v,path,socket,outwards,end,side,Jacket);
                path.Insert(0,socket-outwards*.05f);
                OverSteel(v.Site);
                HomeCord.RoundBends(path,outwards,side);
                v.Cords.Add(path,Jacket);
                path.Clear();
                path.Add(end);
                path.Add(end+side*.06f);
                v.Cords.Add(path,.04f);
                return;
            }

            if(v.Feed==FurnaceFeed.Post)
                foreach(var door in v.Site.Parts.Values)
                {
                    if(door.Kind!=HomeKind.FieldDoor || door.Framed) continue;
                    // The shelter's air unit covers the inside of the ship port.
                    // Seat the plug under its rubber foot and turn up into the boot.
                    var turn=Quaternion.Euler(0,HomeShape.Yaw(door),0);
                    var foot=HomeShape.Centre(door.Key)+turn*new Vector3(.885f,0,.152f);
                    var inward=turn*Vector3.forward;
                    var plug=new Pose(foot+Vector3.up*.515f,turn*Quaternion.Euler(90,0,0));
                    v.Cords.ShelterPlug=plug;
                    var end=plug.position-Vector3.up*.19f;
                    FixedLead(v,path,socket,outwards,foot+inward*.30f+Vector3.up*.06f,inward,Jacket);
                    path.Insert(0,socket-outwards*.05f);
                    path.Add(end);
                    OverSteel(v.Site);
                    HomeCord.RoundBends(path,outwards,Vector3.down);
                    v.Cords.Add(path,Jacket);
                    return;
                }

            // A quarter turn into the deck. At the edge, finish the
            // half turn below it and run back under the furnace.
            var endOfBend=socket+outwards*(HomeCord.Stiff+HomeCord.Wheel);
            bool edge=oven.Mount==HomeMount.Floor &&
                (!HomeShape.CellAt(endOfBend,out var cell) || !v.Site.Parts.ContainsKey(cell));
            path.Clear();
            path.Add(socket-outwards*.05f);
            var start=socket+outwards*HomeCord.Stiff;
            for(int i=0;i<=(edge?20:10);i++)
            {
                float angle=i*PI/20;
                path.Add(start+HomeCord.Wheel*(Sin(angle)*outwards+(1-Cos(angle))*Vector3.down));
            }
            path.Add(edge?path[^1]-outwards*.6f:endOfBend-Vector3.up*.27f);
            // In a narrow wall gap the first part of the elbow sits
            // inside the casing. Keep the same radius as it moves in.
            for(int i=0;i<6;i++)
            {
                if(!ThroughWall(v.Site)) { v.Cords.Add(path,Jacket); return; }
                for(int j=0;j<path.Count;j++) path[j]-=outwards*.05f;
            }
        }

        // Check the swept jacket, including slack. Count doors as walls
        // so a lead never gets caught in a closing leaf.
        bool ThroughWall(HomeSite site)
        {
            var extent=new UnityEngine.Bounds(path[0],Vector3.zero);
            foreach(var point in path) extent.Encapsulate(point);
            foreach(var part in site.Parts.Values)
            {
                int slot=HomeShape.Slot(part.Key);
                if(slot==HomeShape.Floor || part.Kind==HomeKind.Steps) continue;
                var size=slot==HomeShape.West?new Vector3(.12f,3,3.12f):new Vector3(3.12f,3,.12f);
                var wall=new UnityEngine.Bounds(HomeShape.Centre(part.Key)+Vector3.up*1.5f,size+Vector3.one*(2*Jacket));
                if(!extent.Intersects(wall)) continue;
                for(int i=1;i<path.Count;i++)
                {
                    var a=path[i-1];
                    var leg=path[i]-a;
                    if(wall.Contains(a) || wall.IntersectRay(new Ray(a,leg),out float d) && d<=leg.magnitude) return true;
                }
            }
            return false;
        }

        // Ground, or a deck that lies no higher than the cable comes from.
        float Rest(HomeSite site,Vector3 p)
        {
            float best=Under(site,p,out float y)?y:p.y-1;
            if(!HomeShape.CellAt(new Vector3(p.x,0,p.z),out var cell)) return best;
            for(int s=0;s<HomeShape.Storeys;s++)
            {
                ushort key=HomeShape.Key(HomeShape.X(cell),HomeShape.Z(cell),s,HomeShape.Floor);
                float top=(s-HomeShape.Ground)*HomeShape.Pitch;
                if(top<=p.y+.1f && site.Parts.ContainsKey(key)) best=Max(best,top);
            }
            return best;
        }

        // Leave the sockets horizontally, then lay each leg independently.
        // Preserve corners even on a long run and turn down only beyond the rim.
        void FixedLead(View v,List<Vector3> into,Vector3 from,Vector3 leave,Vector3 to,Vector3 arrive,float radius)
        {
            var start=from+leave*.21f;
            var end=to+arrive*.16f;
            float ceiling=Max(from.y,to.y)+.1f;
            fixedWay.BeginFixed(start);
            foreach(var b in v.Blocks)
            {
                var right=b.Turn*Vector3.right;
                var ahead=b.Turn*Vector3.forward;
                bool stair=Abs(ahead.y)>.001f;
                if(!stair && b.Fitting==0) continue;
                if(b.Centre.y-b.Half.y-Abs(ahead.y)*b.Half.z>ceiling) continue;
                fixedWay.Avoid(b.Centre,right*(b.Half.x+.065f),ahead*(b.Half.z+.065f));
            }
            foreach(var part in v.Site.Parts.Values)
            {
                if(!HomeShape.Doorway(part.Kind)) continue;
                var c=HomeShape.Centre(part.Key);
                if(c.y>ceiling || c.y+HomeShape.Pitch<ceiling) continue;
                var turn=Quaternion.Euler(0,HomeShape.Yaw(part),0);
                fixedWay.Avoid(c,turn*Vector3.right*.72f,turn*Vector3.forward*.22f);
                if(v.Site.Rimmed(part)) fixedWay.Avoid(c+turn*Vector3.back*HomeShape.RimDeep/2,
                    turn*Vector3.right*(HomeShape.RimReach+.065f),turn*Vector3.forward*(HomeShape.RimDeep/2+.065f));
            }
            fixedWay.FixedTo(end,corners);
            corners.Add(end);
            into.Clear();
            into.Add(from);
            into.Add(from+leave*.06f);
            into.Add(from+leave*.12f);
            var a=start;
            foreach(var b in corners)
            {
                int n=Max(1,CeilToInt(Flat(b-a)/.075f));
                for(int i=0;i<n;i++)
                {
                    var p=Vector3.Lerp(a,b,i/(float)n);
                    p.y=ceiling;
                    p.y=Rest(v.Site,p)+radius+.004f;
                    float near=Clamp01(Flat(p-from)/.43f);
                    float far=Clamp01(Flat(p-to)/.36f);
                    p.y=Max(p.y,Max(Lerp(from.y,p.y,SmoothStep(0,1,near)),Lerp(to.y,p.y,SmoothStep(0,1,far))));
                    into.Add(p);
                }
                a=b;
            }
            var tail=end;
            tail.y=Max(tail.y,Rest(v.Site,new Vector3(tail.x,ceiling,tail.z))+radius+.004f);
            into.Add(tail);
            into.Add(to);
            // Ease the turn from the stiff socket sleeve into the floor run.
            into[3]=Vector3.Lerp(into[3],(into[2]+into[4])*.5f,.55f);
            ClearSurfaces(v,into,radius,ceiling);
            for(int i=2;i<into.Count-2;i++)
            {
                var p=into[i];
                p.y=Max(p.y,(into[i-1].y+2*p.y+into[i+1].y)*.25f);
                into[i]=p;
            }
        }

        // A whole span must clear a lip, even when only one ring is on
        // the deck. The raised neighbour puts the drop outside the edge.
        static void ClearSurfaces(View v,List<Vector3> line,float radius,float ceiling)
        {
            var extent=new Bounds(line[0],Vector3.zero);
            foreach(var point in line) extent.Encapsulate(point);
            extent.Expand(2*radius);
            void Across(Vector3 centre,Vector3 right,Vector3 forward,float width,float depth,float top)
            {
                float reach=width+depth;
                if(Abs(centre.x-extent.center.x)>reach+extent.extents.x ||
                    Abs(centre.z-extent.center.z)>reach+extent.extents.z) return;
                float dx=width+radius, dz=depth+radius;
                var a=line[1]-centre;
                float x=Vector3.Dot(a,right), z=Vector3.Dot(a,forward);
                for(int i=2;i<line.Count-1;i++)
                {
                    var b=line[i]-centre;
                    float u=Vector3.Dot(b,right), w=Vector3.Dot(b,forward);
                    if(Min(x,u)<=dx && Max(x,u)>=-dx && Min(z,w)<=dz && Max(z,w)>=-dz)
                    {
                        for(int j=i-1;j<=i;j++)
                        {
                            var p=line[j];
                            p.y=Max(p.y,top+radius+.004f);
                            line[j]=p;
                        }
                    }
                    (x,z)=(u,w);
                }
            }
            foreach(var b in v.Blocks)
            {
                if(b.Fitting==0 && HomeShape.Slot(b.Key)!=HomeShape.Floor) continue;
                float top=b.Centre.y+b.Half.y;
                if(b.Centre.y-b.Half.y>ceiling || b.Fitting==0 && top>ceiling) continue;
                // Leave the two machines themselves through their sockets.
                bool Inside(Vector3 p)
                {
                    var d=Quaternion.Inverse(b.Turn)*(p-b.Centre);
                    return Abs(d.x)<=b.Half.x+.06f && Abs(d.z)<=b.Half.z+.06f;
                }
                if(b.Fitting!=0 && (Inside(line[0]) || Inside(line[^1]))) continue;
                Across(b.Centre,b.Turn*Vector3.right,b.Turn*Vector3.forward,b.Half.x,b.Half.z,top);
            }
            // The side plates of a flight stand above its treads and follow the slope.
            void Plates(Matrix4x4 pose)
            {
                var into=pose.inverse;
                float clear=.016f+radius;
                for(int i=2;i<line.Count-1;i++)
                {
                    Vector3 a=into.MultiplyPoint3x4(line[i-1]), b=into.MultiplyPoint3x4(line[i]);
                    for(int side=-1;side<=1;side+=2)
                    {
                        float x=side*.688f;
                        if(Min(a.x,b.x)>x+clear || Max(a.x,b.x)<x-clear) continue;
                        float t=Abs(b.x-a.x)>.0001f?Clamp01((x-a.x)/(b.x-a.x)):.5f, z=Lerp(a.z,b.z,t);
                        if(z<0 || z>1) continue;
                        float top=pose.MultiplyPoint3x4(new Vector3(x,.026f,z)).y+radius+.004f;
                        for(int j=i-1;j<=i;j++)
                        {
                            var p=line[j];
                            p.y=Max(p.y,top);
                            line[j]=p;
                        }
                    }
                }
            }
            if(v.Steps.Count>0)
                foreach(var step in v.Pieces)
                {
                    if(step.Part==Part.Stringer && step.Centre.y<=ceiling) Plates(step.Pose);
                    if(step.Part!=Part.Step || step.Centre.y>ceiling) continue;
                    var nose=step.Pose.MultiplyPoint3x4(Vector3.zero);
                    var back=step.Pose.MultiplyVector(Vector3.forward*.146f);
                    Across(nose-back,step.Pose.MultiplyVector(Vector3.right),back.normalized,.66f,back.magnitude,nose.y);
                }
        }

        // The line that a yard part lays to the home by itself.
        internal bool Lead(HomeSite site,HomeFitting fitting,List<Vector3> into)
        {
            into.Clear();
            var foot=fitting.Position;
            float span=site.Lead(foot,out var edge);
            if(!(span<=HomeShape.Reach) || Of(site) is not View v) return false;
            foreach(var part in site.Parts.Values)
            {
                if(!HomeShape.Doorway(part.Kind)) continue;
                var centre=HomeShape.Centre(part.Key);
                if((edge-centre).sqrMagnitude>=.8f*.8f) continue;
                var across=Quaternion.Euler(0,HomeShape.Yaw(part),0)*Vector3.right;
                edge=centre+across*(Vector3.Dot(foot-centre,across)<0?-.9f:.9f);
            }
            var way=Vector3.ProjectOnPlane(edge-foot,Vector3.up).normalized;
            var leave=way;
            var from=fitting.Kind==HomeKind.PowerPost?Hub(fitting,edge,out leave):foot+Vector3.up*.16f+way*.13f;
            FixedLead(v,into,from,leave,edge+Vector3.up*.02f+way*.05f,-way,.014f);
            HomeCord.RoundBends(into,leave,-way);
            return true;
        }

        void Turn(View v,float dt)
        {
            var site=v.Site;
            bool near=v.Distance<90;
            foreach(var (socket,mount,wall) in v.Sockets)
            {
                // Nothing hangs in the air before its wall stands.
                bool shown=near && (wall==0 || !v.Rising.ContainsKey(wall));
                if(mount.gameObject.activeSelf!=shown) mount.gameObject.SetActive(shown);
                if(shown) socket.Tick(dt);
            }
            bool visibilityChanged=Stoke(v,dt);
            if(v.Feed!=FurnaceFeed.None)
            {
                var feed=Supply(site);
                if(feed!=v.Feed || visibilityChanged && feed!=FurnaceFeed.Cold) YardCords(v,feed);
            }
            // Up is the lattice's own up. North of the planet is turned into it.
            var heading=Quaternion.Euler(0,-site.Anchor.Heading,0);
            var sun=heading*v.Sky.Star.Direction;
            // Gather sees daylight even with the drives stopped and an empty bank.
            var flow=site.Power.Now;
            bool powered=flow.Sun>0 || flow.Wind>0 || flow.Ship>0 || site.Power.Held>0;
            foreach(var m in v.Movers)
            {
                if(!site.Fittings.TryGetValue(m.Id,out var f)) continue;
                if(m.Part is Part.SolarFace or Part.ArrayBase)
                {
                    bool flat=v.Sky.Speed>HomeSources.Stow;
                    float yaw=Atan2(sun.x,sun.z)*Rad2Deg, tilt=flat?90:Clamp(Asin(Clamp(sun.y,-1,1))*Rad2Deg,12,88);
                    if(!m.Seen)
                    {
                        m.Angle=powered?yaw:f.Yaw*HomeFitting.Turn;
                        m.Tilt=powered?tilt:90;
                        m.Seen=true;
                    }
                    if(powered) m.Angle=MoveTowardsAngle(m.Angle,yaw,dt*5);
                    // Wind stow and folding remain possible with a dead bus.
                    if(powered || flat) m.Tilt=MoveTowards(m.Tilt,tilt,dt*7);
                    if(m.Part==Part.ArrayBase)
                    {
                        if(powered || f.Folded) m.Open=MoveTowards(m.Open,f.Folded?0:1,dt/6);
                        HomeArray.Pose(m.Open,m.Angle-f.Yaw*HomeFitting.Turn,m.Tilt,m.Ground,m.ArrayParts);
                    }
                    Firm(v,m);
                }
                else if(m.Part==Part.Rotor)
                {
                    bool stopped=(f.State&HomeFitting.Stopped)!=0;
                    float speed=v.Sky.Speed*((f.State&HomeFitting.Shade)!=0?HomeSources.Lee:1);
                    // Slow for its size. It is seen all day from the window.
                    float rate=stopped || speed<1.6f?0:Min(speed,HomeSources.Brake)*50;
                    if(!m.Seen) { m.Rate=rate; m.Seen=true; }
                    m.Rate=stopped?MoveTowards(m.Rate,0,dt*Max(60,m.Rate*.5f+60)):Lerp(m.Rate,rate,1-Exp(-dt/4));
                    m.Angle=Repeat(m.Angle+m.Rate*dt,360);
                    Firm(v,m);
                }
                else if(m.Part==Part.Ram)
                {
                    // Down slowly, a pause under load, and up again.
                    m.Rate=MoveTowards(m.Rate,site.Power.Now.Press>.02?1:0,dt);
                    m.Tilt=Repeat(m.Tilt+dt*m.Rate/6,1);
                    m.Angle=.34f*(1-SmoothStep(0,1,InverseLerp(.05f,.45f,m.Tilt))+SmoothStep(0,1,InverseLerp(.7f,.95f,m.Tilt)));
                }
                else
                {
                    float angle=site.Cable.Plugged?site.Cable.Lever switch { HomeLever.FromShip=>-38, HomeLever.ToShip=>38, _=>0 }:0;
                    if(!m.Seen) { m.Angle=angle; m.Seen=true; }
                    m.Angle=MoveTowards(m.Angle,angle,dt*220);
                }
            }
            if(Time.time-v.Checked>.5f) Glimmer(v);
            Cable(v);
        }

        // Five lights as on a fuel cell. The one being filled blinks.
        void Glimmer(View v)
        {
            v.Checked=Time.time;
            if(v.Lights.Count+v.Climate.Count==0) return;
            bool changed=false;
            double outside=v.Climate.Count>0?HomePower.Outside(v.Site,BinarySystem.Time):0;
            foreach(var (piece,unit) in v.Climate)
            {
                bool idle=!(v.Site.Fittings.TryGetValue(unit,out var f) && v.Site.Facing(f) is HomeAir.Gas g && g.Heater==unit &&
                    v.Site.Power.HeaterShare>.01f && g.Demand(outside,0)>0);
                var p=v.Pieces[piece];
                if(p.Dark==idle) continue;
                p.Dark=idle;
                v.Pieces[piece]=p;
                changed=true;
            }
            foreach(var (piece,battery,number) in v.Lights)
            {
                double level=v.Site.Power.Of(battery)/HomePower.Battery;
                int lit=level<=0?0:level>=.985?5:Clamp((int)(level*5),1,4);
                bool filling=v.Site.Power.Now.Charging>.005 && lit<5 && Repeat(Time.time,1)<.5f;
                float glow=number<lit || filling && number==lit?level<=.05?5:level<=.2?4:3:6;
                var p=v.Pieces[piece];
                if(p.Room.w==glow) continue;
                p.Room.w=glow;
                p.Dark=false;
                v.Pieces[piece]=p;
                changed=true;
            }
            if(changed) edition++;
        }

        // Stagger the work across frames. Only one generator is probed per yard step.
        void Probe(View v,float dt)
        {
            var makers=v.Site.Power.Makers;
            if(makers.Count==0 || (v.Probed+=dt)<2f/makers.Count) return;
            v.Probed=0;
            ushort id=makers[v.Probe=(v.Probe+1)%makers.Count];
            if(!v.Site.Fittings.TryGetValue(id,out var f)) return;
            var inverse=Quaternion.Inverse(game.Rotation);

            if(f.Kind is HomeKind.Solar or HomeKind.SolarArray)
            {
                if(v.Sky.Star.Direction.y<.02f) return;
                // Guests read individual panels locally. The host still owns the bus.
                foreach(var m in v.Movers)
                    if(m.Id==id && m.Solid is BoxCollider face && face.enabled)
                    {
                        f.SolarShade=Shadow(face,inverse*v.Sky.Star.Direction,f.Kind==HomeKind.SolarArray);
                        v.Site.Fittings[id]=f;
                        return;
                    }
                return;
            }
            if(!Host || v.Sky.Speed<1) return;
            var way=inverse*-v.Sky.Wind.normalized;
            var from=v.Root.TransformPoint(f.Position+Vector3.up*HomeSources.Hub);
            bool hidden=Obscured(from+way,way,10,null);
            byte state=(byte)(f.State&~HomeFitting.Shade|(hidden?HomeFitting.Shade:0));
            if(state==f.State) return;
            f.State=state;
            v.Site.Fittings[id]=f;
        }

        bool Obscured(Vector3 from,Vector3 way,float reach,Collider self)
        {
            int count=Physics.RaycastNonAlloc(from,way,sights,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++) if(sights[i].collider!=self && sights[i].transform!=game.transform) return true;
            return false;
        }

        float Shadow(BoxCollider face,Vector3 way,bool array)
        {
            const float reach=60;
            var pose=face.transform.localToWorldMatrix;
            var size=face.size;
            var centre=pose.MultiplyPoint3x4(face.center+Vector3.forward*(size.z*.5f+.01f));
            var across=pose.MultiplyVector(Vector3.right*size.x);
            var up=pose.MultiplyVector(Vector3.up*size.y);
            if(!array) return Shadow(centre,across,up,way,face,reach);
            float shaded=0;
            for(int row=0;row<4;row++)
                for(int column=0;column<5;column++)
                {
                    var leaf=centre+across*((column-2)/5f)+up*((row-1.5f)/4);
                    shaded+=Shadow(leaf,across/5,up/4,way,face,reach);
                }
            return shaded/HomeSources.Leaves(HomeKind.SolarArray);
        }

        float Shadow(Vector3 centre,Vector3 across,Vector3 up,Vector3 way,BoxCollider face,float reach)
        {
            // One ray per cell, with distinct rows and columns so a shadow
            // crossing an edge covers the face in sixteenths instead of quarters.
            Span<Vector3> clear=stackalloc Vector3[16];
            int n=0;
            for(int i=0;i<clear.Length;i++)
            {
                float x=(i+.5f)/16-.5f, y=((i*5%16)+.5f)/16-.5f;
                var point=centre+across*x+up*y;
                if(!Obscured(point,way,reach,face)) clear[n++]=point;
            }
            if(n>0)
            {
                if(!grass) grass=game.weather.GetComponent<FloraField>();
                if(grass) n=grass.Sunlit(clear[..n],way,reach);
            }
            return 1-(float)n/clear.Length;
        }
        readonly RaycastHit[] sights=new RaycastHit[6];

        // Where the plug is, in the axes of the home, and which way its cable leaves.
        internal bool End(HomeSite site,out Vector3 at,out Vector3 way,out Quaternion turn) =>
            End(site,out at,out way,out turn,out _);

        internal bool End(HomeSite site,out Vector3 at,out Vector3 way,out Quaternion turn,out float scale)
        {
            scale=1;
            at=way=default;
            turn=Quaternion.identity;
            if(site.Cable.Plugged)
            {
                var port=Socket(site.Cable.Ship);
                if(!Aboard(site.Cable.Ship,site,port.Contact,out at) || !Aboard(site.Cable.Ship,site,port.Contact+port.Facing*Vector3.forward,out var beyond)) return false;
                way=(beyond-at).normalized;
                turn=Quaternion.LookRotation(way);
                at+=way*.205f;
                return true;
            }
            if(site.Cable.Lies)
            {
                at=site.Cable.Spot;
                at.y=Rest(site,at+Vector3.up*.4f)+.075f;
                if(!Drawn(site,at,out _,out var from)) return false;
                way=new Vector3(from.x-at.x,0,from.z-at.z).normalized;
                turn=way==default?Quaternion.identity:Quaternion.LookRotation(way);
                at+=way*.1f;
                return true;
            }
            return HeldPlug(site,site.Cable.Carrier,true,out at,out way,out turn,out scale);
        }

        bool HeldPlug(HomeSite site,int peer,bool power,out Vector3 at,out Vector3 way,out Quaternion turn,out float scale)
        {
            scale=1;
            at=way=default;
            turn=Quaternion.identity;
            Vector3 hand, look, shoulder;
            bool strapped;
            float trail=1;
            if(peer==game.FreightPeer)
            {
                var eye=game.eyes.transform;
                strapped=game.Feet.OnBack && game.Feet.Spine;
                hand=strapped ? game.Feet.Spine.TransformPoint(0,.33f,-.32f) : eye.position+eye.forward*.66f+eye.right*.2f-eye.up*.29f;
                look=strapped ? game.Feet.Spine.forward : Vector3.ProjectOnPlane(eye.forward,upright).normalized;
                shoulder=eye.position+eye.right*.24f-upright*.42f;
                // Looking down swings the hand back into the suit. Keep it in
                // front, and let the cable hang instead of running through the legs.
                float inside=strapped ? 0 : .22f-Vector3.Dot(hand-eye.position,look);
                if(inside>0)
                {
                    hand+=look*inside;
                    trail=Mathf.Lerp(1,.25f,inside/.3f);
                }
            }
            else
            {
                if(game.Crew?.Pilot(peer) is not CrewPilot pilot || !game.Crew.DeckPose(pilot.Aboard,out var deck,out var facing)) return false;
                look=facing*pilot.Frame.Facing*Vector3.forward;
                strapped=game.Crew.Get<CrewGear>()?.For(peer).OnBack==true;
                hand=deck+facing*pilot.Frame.Feet+facing*Vector3.up*(strapped?1.2f:1.02f)+look*(strapped?-.32f:.34f);
                shoulder=deck+facing*pilot.Frame.Feet+facing*Vector3.up*1.28f+Vector3.Cross(upright,look)*.2f;
            }
            Locate(site,out var origin,out var axes);
            var back=Quaternion.Inverse(axes);
            var source=Vector3.zero;
            float strain=power && !strapped && Feet(peer,site,out var feet) && Drawn(site,feet,out float length,out source)?Strain(length):0;
            if(strain>0) hand=Vector3.Lerp(hand,shoulder+Arm(look,origin+axes*source-shoulder)*.6f,strain);
            at=back*(hand-origin);
            way=(back*-look*trail+Vector3.down*.8f).normalized;
            if(strain>0) way=Vector3.Slerp(way,(source-at).normalized,strain);
            turn=Quaternion.LookRotation(way);
            if(power && !strapped && peer==game.FreightPeer)
            {
                // Keep the plug below the dot and its cable attached as the
                // hand pulls in. Both the cord and the renderer ask for End.
                var eye=game.eyes.transform;
                var bounds=HomeParts.Of(Part.Plug,0).bounds;
                scale=game.Tools.SightClearance(eye,eye.InverseTransformPoint(hand),
                    Quaternion.Inverse(eye.rotation)*axes*turn,bounds.extents,-bounds.center,1);
                at=back*(Vector3.Lerp(eye.position,hand,scale)-origin);
            }
            at+=way*(.1f*scale);
            return true;
        }
        static readonly Vector3 upright=Vector3.up;

        // The mesh starts at the lower edge, where the dust lies, and turns about its middle.
        internal static Matrix4x4 Face(Vector3 at,float yaw,float tilt) =>
            Matrix4x4.TRS(at,Quaternion.Euler(0,yaw,0)*Quaternion.Euler(-tilt,0,0),Vector3.one)*Matrix4x4.Translate(new Vector3(0,-.9f,0));

        // Parts that turn are drawn one by one, so the sorted ones stay asleep.
        readonly MaterialPropertyBlock single=new();
        readonly Vector4[] shiftOne=new Vector4[1], roomOne=new Vector4[1];
        readonly PowerPort ports=new();
        void Moving()
        {
            var eye=game.eyes.transform.position;
            int panels=0;
            foreach(var v in order)
            {
                if(!v.Root) continue;
                var frame=Matrix4x4.TRS(v.Root.position,v.Root.rotation,Vector3.one);
                if(v.Distance<90)
                    foreach(var (_,mount,_) in v.Sockets)
                        if(mount.gameObject.activeInHierarchy) ports.Receiver(mount.localToWorldMatrix);
                foreach(var m in v.Movers)
                {
                    if(m.Part==Part.ArrayBase)
                    {
                        var pallet=Matrix4x4.TRS(m.At-Vector3.up*HomeArray.Hub,m.Turn,Vector3.one);
                        HomeArray.Draw(frame*pallet,eye,m.ArrayParts,m.Shift,m.Room);
                        continue;
                    }
                    var pose=m.Part==Part.SolarFace?Face(m.At,m.Angle,m.Tilt):m.Part==Part.Ram?Matrix4x4.TRS(m.At+Vector3.up*m.Angle,m.Turn,Vector3.one):
                        Matrix4x4.TRS(m.At,m.Turn*(m.Part==Part.Rotor?Quaternion.Euler(0,m.Angle,0):Quaternion.Euler(m.Angle,0,0)),Vector3.one);
                    float distance=(frame.MultiplyPoint3x4(m.At)-eye).magnitude;
                    One(m.Part,frame*pose,m.Shift,m.Room,distance);
                    if(m.Part!=Part.SolarFace || distance>30 || panels==faces.Length) continue;
                    var face=HomeParts.Of(Part.SolarFace,0).bounds;
                    faces[panels++]=(frame*pose*Matrix4x4.TRS(face.center,Quaternion.identity,new Vector3(face.size.x,face.size.y,1))).inverse;
                }
                if(v.Distance<Solid && v.Site.CableOutlet(out var outlet) && outlet.Kind==HomeKind.FieldDoor && !v.Rising.ContainsKey(outlet.Id))
                {
                    if(v.Cords?.ShelterPlug is Pose plug)
                        ports.Plug(frame*Matrix4x4.TRS(plug.position,plug.rotation,Vector3.one),
                            Vector3.Distance(frame.MultiplyPoint3x4(plug.position),eye));
                    var port=DoorPort(outlet);
                    ports.Add(port,v.Root.position,v.Root.rotation,1);
                    ports.Plug(frame*Matrix4x4.TRS(port.Contact,port.Facing,Vector3.one),
                        Vector3.Distance(frame.MultiplyPoint3x4(port.Contact),eye));
                }
                Slabs(v,frame,eye);
                foreach(var (id,wire) in v.Wiring)
                    if(v.Site.Ships.TryGetValue(id,out var ship) && ship.Stage>=HomeShipOrder.Step.Wiring)
                        DrawWire(v,wire,ship,eye);
                Vector3 at=v.Tip.at, way=v.Tip.way;
                var facing=v.Wound>=0?Quaternion.LookRotation(way==default?Vector3.forward:way):default;
                float plugScale=1;
                if(v.Distance<Solid && (v.Wound>=0 && way!=default || !v.Site.Cable.Free && End(v.Site,out at,out way,out facing,out plugScale)))
                    ports.Plug(frame*Matrix4x4.TRS(at-way*(v.Site.Cable.Plugged?.205f:.1f*plugScale),facing,Vector3.one*plugScale),(frame.MultiplyPoint3x4(at)-eye).magnitude);
            }
            Dry(panels);
            Ports();
        }

        // The rain near the eye stops at these faces. See Rain.shader.
        readonly Matrix4x4[] faces=new Matrix4x4[8];
        int dry;
        void Dry(int count)
        {
            if(count>0) Shader.SetGlobalMatrixArray("_RainPanels",faces);
            if(count!=dry) Shader.SetGlobalInteger("_RainPanelCount",count);
            dry=count;
        }

        void One(Part part,in Matrix4x4 pose,Vector4 shift,Vector4 room,float distance)
        {
            HomeParts.Load();
            ghost[0]=pose;
            shiftOne[0]=shift;
            roomOne[0]=room;
            single.SetVectorArray("_HomeShift",shiftOne);
            single.SetVectorArray("_HomeRoom",roomOne);
            var look=new RenderParams(HomeParts.Solid) { matProps=single, shadowCastingMode=ShadowCastingMode.Off, receiveShadows=true, layer=Sightlines.Landscape };
            Graphics.RenderMeshInstanced(look,HomeParts.Of(part,distance<13?0:distance<46?1:2),0,ghost,1);
            if(distance<95)
                Graphics.RenderMeshInstanced(new RenderParams(HomeParts.Caster) { shadowCastingMode=ShadowCastingMode.ShadowsOnly, receiveShadows=false, layer=Sightlines.Landscape },HomeParts.Shade(part),0,ghost,1);
        }

        // Every ship that stands near has the socket. Its cover stands open for a plug.
        float lid;
        void Ports()
        {
            if(game.InOrbit || !game.Outside && !game.Exterior && game.Crew?.Active!=true) return;
            var carried=Carried;
            bool own=game.Model && !game.Lost && game.Crew?.Visiting!=true;
            void Show(int peer,PowerPort.Socket port,Vector3 deck,Quaternion turn,bool local)
            {
                bool drill=peer==0 && game.Cutter?.Tripod?.Connected==true;
                bool pump=PumpAt(peer);
                if(drill || pump)
                {
                    var at=deck+turn*port.Contact;
                    ports.Plug(Matrix4x4.TRS(at,turn*port.Facing,Vector3.one),Vector3.Distance(at,game.eyes.transform.position));
                }
                bool connected=drill || pump || Fed(peer)!=null;
                bool near=carried!=null && (deck+turn*port.Seat-game.transform.position).sqrMagnitude<PowerPort.Approach*PowerPort.Approach;
                float open=connected || near?1:0;
                if(local) open=lid=connected?1:MoveTowards(lid,open,Time.deltaTime*2.2f);
                Debug.Assert(!connected || open==1,"A connected power port needs an open cover");
                ports.Add(port,deck,turn,open);
            }
            var kit=game.Drill.Portable;
            if(kit.Plugged && kit.Site.Locate(game,out var pose) && (pose.position-game.eyes.transform.position).sqrMagnitude<150*150)
            {
                var seat=pose.position+pose.rotation*GroundPumpView.Socket;
                var facing=pose.rotation*Quaternion.LookRotation(Vector3.left);
                ports.Plug(Matrix4x4.TRS(seat,facing,Vector3.one*GroundPumpView.PlugScale),
                    Vector3.Distance(seat,game.eyes.transform.position));
            }
            if(own) Show(game.FreightPeer,game.Hull.Port,Vector3.zero,Quaternion.identity,true);
            if(game.Crew?.Active!=true) return;
            foreach(var pilot in game.Crew.Pilots)
                if((pilot.Peer!=game.FreightPeer || !own) && game.Crew.DeckPose(pilot.Peer,out var deck,out var turn) && (deck-game.eyes.transform.position).sqrMagnitude<120*120)
                    Show(pilot.Peer,pilot.Hull.Port,deck,turn,false);
        }

        // The sight line on a port. Zero is this pilot's own ship.
        internal bool AimPort(Ray ray,out int ship,float range=Expedition.HandReach)
        {
            ship=-1;
            if(game.InOrbit || !game.Outside) return false;
            bool Test(int peer,Vector3 deck,Quaternion turn)
            {
                var back=Quaternion.Inverse(turn);
                var local=new Ray(back*(ray.origin-deck),back*ray.direction);
                if(!PowerPort.Hit(Socket(peer),local,range,out float d)) return false;
                // Allow the hull around the recessed port, never a shelter wall.
                return !Physics.Raycast(ray,out var solid,d,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    solid.distance>=d-.4f && !Struck(solid,out _,out _,out _);
            }
            if(game.Model && game.Crew?.Visiting!=true && Test(game.FreightPeer,Vector3.zero,Quaternion.identity)) { ship=game.FreightPeer; return true; }
            if(game.Crew?.Active!=true) return false;
            foreach(var pilot in game.Crew.Pilots)
                if((pilot.Peer!=game.FreightPeer || game.Crew.Visiting) && game.Crew.DeckPose(pilot.Peer,out var deck,out var turn) && Test(pilot.Peer,deck,turn)) { ship=pilot.Peer; return true; }
            return false;
        }

        // The plug goes to the home if the ship has something to give.
        internal HomeLever Wish(int ship)
        {
            if(ship!=game.FreightPeer) return HomeLever.Off;
            return game.Power.Reactor?.Enabled==true || game.Power.Percent>20?HomeLever.FromShip:HomeLever.Off;
        }

        static readonly string closerToSocket=Expedition.StepCloser("ship socket");
        (bool tight,int left,int distance,string turn) cableReading;
        string cablePrompt;

        // Swift is fixed in deck coordinates. Allow room for the walking capsule
        // around each end. Walking distance chooses the shorter detour, but it
        // is the span to the far corner that can stop the carrier.
        // Null when the cable reaches round neither end.
        string AroundSwift(HomeSite site,Vector3 at,Quaternion facing)
        {
            var feet=game.transform.position;
            var socket=game.Hull.Port.Contact;
            float side=game.Hull.Size.x*.5f+.4f, end=game.Hull.Size.z*.5f+.4f;
            (float walk,float span) Via(float z)
            {
                var corner=new Vector3(-side,feet.y,z);
                float walk=Abs(z-socket.z);
                if(feet.z*Sign(z)>=end || feet.x<side)
                    walk+=(feet-corner).magnitude;
                else walk+=2*side+(feet-new Vector3(side,feet.y,z)).magnitude;
                Drawn(site,Quaternion.Inverse(facing)*(corner-at),out float span,out _);
                return (walk,span);
            }
            var nose=Via(end);
            var tail=Via(-end);
            bool front=nose.span<=HomeCable.Length, back=tail.span<=HomeCable.Length;
            if(!front && !back) return null;
            bool forward=front!=back?front:nose.walk<tail.walk;
            return forward?"Walk around Swift’s nose":"Walk around Swift’s tail";
        }

        // The line under the aim: one thing, at most one short warning, 40 characters.
        // No wide gaps, the visor cuts a prompt at the first one.
        internal string CarryPrompt()
        {
            if(Carried is not HomeSite site || !site.CableOutlet(out var outlet)) return "";
            bool shelter=outlet.Kind==HomeKind.FieldDoor;
            if(!game.Model && game.Crew?.Active!=true) return shelter?
                "No ship socket. Stow cable at shelter":"No ship socket. Stow cable at post";
            // The cover opens before the pilot can use the socket. Keep E at normal reach.
            var eye=game.eyes.transform;
            if(HighPort(site)) return shelter?
                "Socket too high. Stow cable at shelter":"Socket too high. Stow cable at post";
            if(AimPort(new Ray(eye.position,eye.forward),out int ship,PowerPort.Approach))
            {
                var why=AtPort(game.FreightPeer,ship,site);
                if(why is not (HomeRefusal.None or HomeRefusal.Reach)) return HomeLedger.Explain(why);
                if(Available(ship) && Port(site,ship,out _)) return closerToSocket;
            }
            Drawn(site,Into(site,game.transform.position),out float length,out _);
            float left=HomeCable.Length-length;
            bool tight=left<.35f, swift=game.Hull==ShipType.Swift && game.Crew?.Visiting!=true;
            int metres=0, distance=0;
            string turn=null;
            if(CableTarget(site,out var port,out int target))
            {
                Locate(site,out var at,out var facing);
                // The socket is on Swift's left. From the right a bearing points through her.
                if(swift && target==game.FreightPeer && game.transform.position.x>game.Hull.Port.Contact.x)
                {
                    turn=AroundSwift(site,at,facing);
                    if(turn==null) return HomeLedger.Explain(HomeRefusal.SwiftTooFar);
                    distance=-1;
                }
                else
                {
                    var bearing=game.BearingReading(at+facing*port);
                    distance=FloorToInt(bearing.distance+.5f);
                    turn=bearing.turn switch { "Ahead"=>"ahead", "Behind"=>"behind you", "Left"=>"to the left", _=>"to the right" };
                }
            }
            else
            {
                if(swift && Settled(game.FreightPeer) && CableReach(site,game.FreightPeer,out _)==HomeRefusal.ShortCable)
                    return HomeLedger.Explain(HomeRefusal.SwiftTooFar);
                if(tight) return shelter?"Cable tight. Stow it at the shelter":"Cable tight. Stow it at the post";
                metres=FloorToInt(Max(1,left)+.5f);
            }
            if(cableReading==(tight,metres,distance,turn)) return cablePrompt;
            cableReading=(tight,metres,distance,turn);
            string way=turn==null?$"{metres} m of power cable left":distance<0?turn:
                tight?$"Ship socket {turn}":$"Ship socket {distance} m {turn}";
            cablePrompt=tight?"Cable tight. "+way:way;
            return cablePrompt;
        }

        // The turbine

        // Three soft strokes in four seconds, drawn from filtered noise.
        static AudioClip Swishes()
        {
            const int rate=22050, length=rate*4;
            var random=new System.Random(41);
            var wave=new float[length];
            float low=0, band=0;
            for(int pass=0;pass<2;pass++)
                for(int i=0;i<length;i++)
                {
                    float t=i/(float)length, stroke=.5f+.5f*Cos(2*PI*(3*t-.12f));
                    float cut=.035f+.05f*stroke*stroke;
                    low+=cut*((float)random.NextDouble()*2-1-low);
                    band+=.012f*(low-band);
                    wave[i]=(low-band)*(.16f+.84f*stroke*stroke*stroke);
                }
            // Fade the seam into itself.
            const int seam=rate/8;
            for(int i=0;i<seam;i++) wave[i]=Lerp(wave[length-seam+i],wave[i],i/(float)seam);
            float peak=0;
            foreach(float s in wave) peak=Max(peak,Abs(s));
            for(int i=0;i<length;i++) wave[i]*=.8f/Max(peak,1e-5f);
            var clip=AudioClip.Create("Turbine",length-seam,1,rate,false);
            clip.SetData(wave[..(length-seam)],0);
            return clip;
        }

        void Swish(float dt)
        {
            float gain=0;
            if(order.Count>0 && order[0].Awake && !Indoors)
            {
                var v=order[0];
                var ear=game.eyes.transform.position;
                float nearest=10*10;
                foreach(var m in v.Movers)
                {
                    if(m.Part!=Part.Rotor) continue;
                    var at=v.Root.TransformPoint(m.At+Vector3.up*1.2f);
                    float range=(at-ear).sqrMagnitude;
                    if(range>=nearest) continue;
                    nearest=range;
                    swish.transform.position=at;
                    float turn=m.Rate/1250;
                    gain=.06f*Clamp01(turn*turn);
                    swish.pitch=Clamp(.45f+.95f*turn,.45f,1.3f);
                }
            }
            // A shut ship keeps it out.
            gain*=game.Settings.cabin*(game.sounds ? game.sounds.Others : 1)*(game.weather.StormSound?.Exposure ?? 1);
            swish.volume=MoveTowards(swish.volume,gain,dt*.25f);
            if(swish.volume>0)
            {
                if(!stroke) swish.clip=stroke=Swishes();
                if(!swish.isPlaying) swish.Play();
            }
            else if(swish.isPlaying) swish.Pause();
        }
    }
}
