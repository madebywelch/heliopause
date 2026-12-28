using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Hooks for sound and haptics. Positions are in the rendered deck frame.
    public enum CellCue { Release, Slide, Latch, SetDown, SetDownGround, ChargeStart, ChargeComplete }

    // Why a cell stayed where it was. Sent to a guest as one byte.
    internal enum CellRefusal : byte { None, Taken, Moved, Changed, Reach, Ridden, Hands, Seated, Room }

    internal struct CellRequest
    {
        internal int Id, Revision, Ship, Slot;
        // The cell seen in the mount when fitting, zero for an empty one.
        internal int Found, FoundRevision;
        internal CellAction Action;
        internal CellPlace Place;
        internal FuelCell Spot;
    }

    // Aiming, handling and drawing of every fuel cell the player can see. The
    // ledger holds the facts. Nothing here can create, copy or lose a cell.
    public sealed class FuelCells
    {
        // Two thirds of the trike line, shared by whatever is docked. One
        // flat cell takes two minutes and a full dock eight.
        internal const double DockPerSecond=.04;
        internal const float Reach=2.1f;
        readonly Expedition game;
        public CellLedger Ledger { get; }=new();
        public event Action<CellCue,Vector3> Cued;
        internal readonly List<CellSocket> Sockets=new();
        internal Font Typeface { get; }
        internal Material Ink { get; }
        internal int Atlas { get; private set; }
        readonly Dictionary<int,Loose> loose=new();
        readonly List<int> stale=new();
        readonly HashSet<int> charging=new();
        readonly Collider[] solids=new Collider[8];
        CellRequest aim;
        bool ready, issued, releasedDrawn;
        int handId, releasedId, placing, lowering;
        Pose hand, released;
        int returning;
        float recoverAt;
        readonly Func<FuelCell,bool> attended;

        sealed class Loose
        {
            internal FuelCellBody Body;
            internal Pose From;
            internal float Approach, Part, Bail;
        }

        internal FuelCells(Expedition game)
        {
            this.game=game;
            attended=cell=>!game.InOrbit && OceanWorld.World==cell.World;
            Typeface=game.avionics.Typeface;
            Ink=new Material(game.avionics.Graphics);
            Font.textureRebuilt+=Rebuilt;
            Lettering();
        }

        void Rebuilt(Font font) { if(font==Typeface) { Atlas++; Lettering(); } }

        void Lettering()
        {
            Typeface.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 %",64);
            Ink.mainTexture=Typeface.material.mainTexture;
        }

        internal int Peer => game.FreightPeer;
        int Observed => game.Crew?.Visiting==true ? game.Crew.Me.Aboard : Peer;
        public FuelCell Held => Ledger.Held(Peer);
        internal string Prompt { get; private set; }

        // A new freighter leaves the yard with both bays full and two spares.
        internal void Provision()
        {
            if(issued) return;
            issued=true;
            Ledger.Issue(Peer);
        }

        internal void Restore(JourneyRecord state)
        {
            issued=true;
            // Older journeys carried one charge for the whole trike.
            if(!(state.Cells?.Length>0) || !Ledger.Restore(state.Cells))
            {
                // A Kestrel brings none of its own. It may still have some at home.
                if(state.Sounder) Ledger.Migrate(Peer,state.Trike.KWh);
                // The first Drays flew without vehicles or cells.
                else if(state.Hull.Trike) Ledger.Issue(Peer);
                else Ledger.Clear();
            }
            Ledger.Orphan(game.Home.Seats);
        }

        internal void Join(bool trike)
        {
            issued=true;
            Ledger.Clear();
            if(trike) Ledger.Issue(Peer);
        }

        internal void Play(CellCue cue,Vector3 at) => Cued?.Invoke(cue,at);

        // Handing over between the world and the glove.
        internal void Released(int id,Pose pose,bool drawn) { releasedId=id; released=pose; releasedDrawn=drawn; }
        internal bool Origin(int id,out Pose pose,out bool drawn) { pose=released; drawn=releasedDrawn; return releasedId==id; }
        internal void Carry(int id,Pose pose) { handId=id; hand=pose; }
        // Once only. The next hand to move this cell may not be ours.
        internal bool FromHand(int id,out Pose pose)
        {
            pose=hand;
            if(handId!=id) return false;
            handId=0;
            return true;
        }
        internal bool Placed(int id)
        {
            if(placing!=id) return false;
            placing=0;
            return true;
        }

        // The cell this pilot's glove is working on, in a mount or on its way
        // to the floor.
        internal bool Grasp(out CellGrasp grasp)
        {
            foreach(var socket in Sockets) if(socket.Grasp(out grasp)) return true;
            grasp=default;
            if(lowering==0) return false;
            if(!loose.TryGetValue(lowering,out var view) || !view.Body.Visible)
            {
                // A guest is still waiting for the host's word.
                if(Ledger.Find(lowering)?.Place!=CellPlace.Hands) lowering=0;
                return false;
            }
            var root=view.Body.Root;
            grasp=new CellGrasp { Id=lowering, At=root.position+root.rotation*FuelCellKit.Grip(view.Bail), Frame=root.rotation,
                Hold=view.Approach>0?1:SmoothStep(0,1,view.Part) };
            if(view.Part<=0) lowering=0;
            return true;
        }

        internal void DropGrasp()
        {
            foreach(var socket in Sockets) socket.Drop();
            lowering=0;
        }

        // One movement at a time. The last part, an empty hand coming home, is free.
        internal bool Busy
        {
            get
            {
                foreach(var socket in Sockets) if(socket.Grasp(out var g) && (g.Drawing || g.Hold==1)) return true;
                return false;
            }
        }
        internal bool Releasing(int id)
        {
            foreach(var socket in Sockets) if(socket.Releasing(id)) return true;
            return false;
        }

        internal bool Charging(FuelCell cell)
        {
            if(cell.Charge>=FuelCell.Capacity) return false;
            bool own=cell.Ship==Peer && game.Crew?.Visiting!=true;
            if(cell.Place==CellPlace.Bay)
                return own ? game.Owned(cell.Slot/CellLedger.Bays)?.Servicing==true :
                    game.Crew?.Get<CrewTrikes>()?.TryPose(cell.Ship,cell.Slot/CellLedger.Bays,out var pose)==true && pose.Servicing;
            if(cell.Place==CellPlace.Home) return game.Home.Charges(cell);
            return cell.Place==CellPlace.Dock && (!own || game.Power.ServiceBudget>0);
        }

        // The bays cannot be opened under a rider or with the motor live.
        bool Locked(CellSocket socket) => socket.Place==CellPlace.Bay && Ridden(socket.Ship,socket.Slot);
        internal bool Ridden(int ship,int slot) => ship==Peer && game.Crew?.Visiting!=true ? game.Owned(slot/CellLedger.Bays) is { Riding:true } :
            game.Crew?.Get<CrewTrikes>()?.TryPose(ship,slot/CellLedger.Bays,out var pose)==true && pose.Riding;

        // Returns true when the sight line ends on a cell or an open mount.
        internal bool Aim(Ray ray)
        {
            aim=default;
            ready=false;
            Prompt=null;
            var held=Held;
            CellSocket socket=null;
            FuelCell cell=null;
            float nearest=Reach;
            bool blocked=Physics.Raycast(ray,out var solid,Reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            foreach(var item in Sockets)
            {
                if(!item.Hit(ray,out float d) || d>=nearest ||
                    blocked && solid.distance<d-.03f && solid.transform!=item.Shield) continue;
                nearest=d;
                socket=item;
            }
            foreach(var pair in loose)
            {
                if(!pair.Value.Body.Visible || !Hit(pair.Value.Body.Root,ray,out float d) || d>=nearest ||
                    blocked && solid.distance<d-.05f) continue;
                nearest=d;
                socket=null;
                cell=Ledger.Find(pair.Key);
            }
            if(socket!=null) cell=socket.Cell;
            if(socket==null && cell==null) return false;
            if(socket==null && held!=null) { Prompt="Hands full"; return true; }
            bool bay=socket?.Place==CellPlace.Bay;
            if(socket!=null && Locked(socket)) { Prompt="Stop and dismount to change fuel cells"; return true; }
            if(held!=null)
            {
                aim=new CellRequest { Id=held.Id, Revision=held.Revision, Action=CellAction.Fit,
                    Place=socket.Place, Ship=socket.Ship, Slot=socket.Slot, Found=cell?.Id??0, FoundRevision=cell?.Revision??0 };
                string verb=bay?"Fit":"Dock";
                Prompt=cell==null ? $"E   {verb} fuel cell {held.Percent}%" :
                    $"E   Swap for fuel cell {cell.Percent}%";
                if(bay) Prompt+=Across(socket);
                ready=true;
                return true;
            }
            if(cell==null) { Prompt=bay?"Empty fuel cell bay"+Across(socket):socket.Place==CellPlace.Home?"Empty fuel cell socket":$"Empty dock slot {socket.Slot+1}"; return true; }
            if(game.Freight?.CarriedBy(Peer)!=null || game.Home.Carried!=null) { Prompt="Hands full"; return true; }
            aim=new CellRequest { Id=cell.Id, Revision=cell.Revision, Action=CellAction.Take };
            Prompt=$"E   {(socket==null?"Pick up":"Release")} fuel cell {cell.Percent}%";
            if(bay) Prompt+=Across(socket);
            ready=true;
            return true;
        }

        // One bay hides the other. Say what the far side holds.
        string Across(CellSocket socket) => Ledger.At(CellPlace.Bay,socket.Ship,socket.Slot^1) is FuelCell other ?
            $"     Far side {other.Percent}%" : "     Far side empty";

        static bool Hit(Transform cell,Ray ray,out float distance)
        {
            // Allow for the bail lying against the front of the case.
            var box=new Bounds(new Vector3(0,0,-.003f),FuelCellKit.Half*2.1f);
            var local=new Ray(cell.InverseTransformPoint(ray.origin),cell.InverseTransformDirection(ray.direction));
            return box.IntersectRay(local,out distance) && distance>0;
        }

        // The hands are free of tools, so any clear floor is an answer. A
        // near surface that will not do says why.
        internal bool AimFloor(Ray ray)
        {
            var held=Held;
            aim=default;
            ready=false;
            Prompt=Guidance(held)+"     Aim at the floor to set down";
            if(!Physics.Raycast(ray,out var hit,Reach+.2f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            float level=Vector3.Dot(hit.normal,game.transform.up);
            if(level<.5f) return false;
            bool No(string why) { Prompt=$"Fuel cell {held.Percent}%     {why}"; return false; }
            if(level<.88f) return No("Too steep");
            var facing=Vector3.ProjectOnPlane(ray.direction,hit.normal);
            if(facing.sqrMagnitude<.0001f) facing=Vector3.ProjectOnPlane(game.eyes.transform.up,hit.normal);
            // The window turns to face whoever put it there.
            var rotation=Quaternion.LookRotation(facing,hit.normal);
            var center=hit.point+hit.normal*.0762f;
            var spot=new FuelCell { Position=center, Rotation=rotation };
            if(hit.collider is MeshCollider && hit.collider.name=="Ocean island")
            {
                if(!Ground(center,rotation,spot)) return No("Too close to the water");
            }
            else
            {
                var p=hit.point;
                if(game.Hull.Walls.Outside(p) || p.z<=game.Hull.Aft.Sill.z+.55f) return No("Too close to the ramp");
                if(p.y is <=-.05f or >=.12f) return No("No room here");
                // Nothing may slide across it.
                if(game.Hull==ShipType.Turnstone ? Abs(p.z-4.14f)<=.45f || Abs(p.x-.3f)<=.45f || p.x>2.02f :
                    game.Hull.Size.z<15 ? System.Array.Exists(game.Hull.Walls.Doors,door=>door.SqrDistance(p)<.45f*.45f) :
                    game.Hull.Plan!=null ? Abs(p.z-4.6f)<=.45f || Abs(p.z-7.72f)<=.45f || p.x<-1.96f :
                    Abs(p.z+9.35f)<=.45f || Abs(p.z+5.42f)<=.45f || Abs(p.x-KestrelWalk.Seal)<=.55f) return No("Keep the doorway clear");
                spot.Place=CellPlace.Deck;
                spot.Ship=Observed;
            }
            int n=Physics.OverlapBoxNonAlloc(center+hit.normal*.012f,FuelCellKit.Half,solids,rotation,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++) if(solids[i]!=hit.collider && solids[i].transform!=game.transform) return No("No room here");
            foreach(var other in loose.Values)
                if(other.Body.Visible && (other.Body.Root.position-center).sqrMagnitude<.2f*.2f) return No("No room here");
            aim=new CellRequest { Id=held.Id, Revision=held.Revision, Action=CellAction.SetDown, Spot=spot };
            ready=true;
            Prompt=$"E   Set down fuel cell {held.Percent}%";
            return true;
        }

        bool Ground(Vector3 center,Quaternion rotation,FuelCell spot)
        {
            if(game.InOrbit) return false;
            var offset=game.Rotation*center;
            spot.Place=CellPlace.Ground;
            spot.World=OceanWorld.World;
            spot.East=game.Latitude*OceanWorld.Radius+offset.x;
            spot.North=Math.IEEERemainder(game.SurfaceAngle*OceanWorld.Radius+offset.z,2*Math.PI*OceanWorld.Radius);
            spot.Position=new Vector3(0,game.Local.Position.y+offset.y,0);
            spot.Rotation=(game.Rotation*rotation).normalized;
            return spot.Position.y>OceanWorld.Waterline(spot.East,spot.North)+.05f;
        }

        // Point to where this cell is worth most. A flat one, or one with half
        // the charge of a docked spare, goes back to be exchanged. Otherwise
        // the nearest vehicle that it would improve comes first.
        string Guidance(FuelCell held)
        {
            string text=$"Fuel cell {held.Percent}%    ";
            if(game.Crew?.Visiting!=true && !Exhausted(held))
            {
                Vehicle nearest=null;
                float far=float.PositiveInfinity;
                foreach(var vehicle in game.Vehicles)
                {
                    if(!vehicle.Available) continue;
                    float d=(vehicle.Root.position-game.transform.position).sqrMagnitude;
                    if(d<far && Improves(held,vehicle.Serial)) (nearest,far)=(vehicle,d);
                }
                if(nearest!=null) return text+game.Bearing(nearest.Spec.Callsign,nearest.Root.position);
            }
            if(game.ObservedRamp is not SternGate ramp) return text.TrimEnd();
            return text+(game.Outside?game.Bearing("Stern ramp",ramp.Walkable?ramp.Tip:ramp.Sill):"Dock on the port wall");
        }

        const double Flat=FuelCell.Capacity*.05;
        bool Exhausted(FuelCell held)
        {
            if(held.Charge<=Flat) return true;
            foreach(var cell in Ledger.All)
                if(cell.Place==CellPlace.Dock && cell.Ship==Peer && cell.Charge>=2*held.Charge) return true;
            return false;
        }

        bool Improves(FuelCell held,int vehicle)
        {
            for(int i=0;i<CellLedger.Bays;i++)
                if(!(Ledger.At(CellPlace.Bay,Peer,vehicle*CellLedger.Bays+i)?.Charge>=held.Charge-Flat)) return true;
            return false;
        }

        internal CellRefusal Handle()
        {
            if(!ready) return CellRefusal.None;
            ready=false;
            var no=game.Crew?.Active==true?game.Crew.Get<CrewCells>().Request(aim):Commit(Peer,aim);
            if(no==CellRefusal.None)
            {
                if(aim.Action==CellAction.Fit) placing=aim.Id;
                if(aim.Action==CellAction.SetDown) lowering=aim.Id;
            }
            return no;
        }

        internal void Refused() => placing=lowering=0;

        // The captain's machine sees what its own hold loses. The host writes it down.
        internal void Spill(FuelCell cell,FuelCell spot)
        {
            var request=new CellRequest { Id=cell.Id, Revision=cell.Revision, Action=CellAction.Spill, Spot=spot };
            if(game.Crew?.Active==true) game.Crew.Get<CrewCells>().Request(request);
            else Commit(Peer,request);
        }

        internal Transform Body(int id) => loose.TryGetValue(id,out var view) && view.Body.Visible ? view.Body.Root : null;

        // The one place a cell changes hands, in solo and on the crew host.
        internal CellRefusal Commit(int peer,in CellRequest r)
        {
            if(r.Action switch
            {
                CellAction.Take=>Ledger.Take(r.Id,r.Revision,peer),
                CellAction.Fit=>Ledger.Fit(r.Id,r.Revision,peer,r.Place,r.Ship,r.Slot,r.Found,r.FoundRevision),
                CellAction.SetDown=>r.Spot!=null && Ledger.SetDown(r.Id,r.Revision,peer,r.Spot),
                CellAction.Recover=>Ledger.Recover(r.Id,r.Revision,peer),
                CellAction.Spill=>r.Spot!=null && Ledger.Spill(r.Id,r.Revision,r.Spot),
                _=>false
            }) return CellRefusal.None;
            var cell=Ledger.Find(r.Id);
            return cell==null || cell.Revision!=r.Revision ?
                    cell?.Place==CellPlace.Hands && cell.Ship!=peer ? CellRefusal.Taken : CellRefusal.Moved :
                r.Action switch { CellAction.Fit=>CellRefusal.Changed, CellAction.Take=>CellRefusal.Hands, _=>CellRefusal.Room };
        }

        internal static string Explain(CellRefusal why) => why switch
        {
            CellRefusal.Taken=>"A crewmate has that fuel cell",
            CellRefusal.Moved=>"The fuel cell has moved",
            CellRefusal.Changed=>"A crewmate got there first",
            CellRefusal.Reach=>"Out of reach",
            CellRefusal.Ridden=>"That vehicle is in use",
            CellRefusal.Hands=>"Hands full",
            CellRefusal.Seated=>"Stand up first",
            _=>"No room here"
        };

        // Runs with the ship's own systems, never during a visit.
        internal void Charge(float dt)
        {
            if(!(dt>0) || !float.IsFinite(dt)) return;
            int docked=Ledger.Count(CellPlace.Dock,Peer);
            double room=docked*FuelCell.Capacity-Ledger.Stored(CellPlace.Dock,Peer);
            if(room>0) Ledger.Fill(CellPlace.Dock,Peer,game.Power.SupplyTrike(Math.Min(DockPerSecond*dt,room),Vehicle.KWhPerCharge));
            foreach(var socket in Sockets)
            {
                if(socket.Ship!=Peer || socket.Cell is not FuelCell cell) continue;
                if(Charging(cell)) { if(charging.Add(cell.Id)) Play(CellCue.ChargeStart,socket.Mount.position); }
                else if(charging.Remove(cell.Id) && cell.Charge>=FuelCell.Capacity) Play(CellCue.ChargeComplete,socket.Mount.position);
            }
            charging.RemoveWhere(id=>Ledger.Find(id)?.Mounted!=true);
        }

        // A cell on the ground waits as long as a ship is still on that world.
        // The host asks the whole crew. A solo flight has only this one.
        internal void Abandon(Func<FuelCell,bool> anyone=null)
        {
            foreach(var cell in Ledger.All)
                if(cell.Place==CellPlace.Ground && !(anyone??attended)(cell)) Ledger.Abandon(cell.Id);
        }

        // Freight keeps what its beacons find. Any depot hands it back.
        internal void Collect()
        {
            if(returning!=0 && Ledger.Find(returning) is { Place:CellPlace.Dock } back)
            {
                returning=0;
                game.CrewNotice($"Freight returned a fuel cell to the dock at {back.Percent}%");
            }
            if(Time.time<recoverAt || !game.FreightLanded || game.Crew?.Visiting==true ||
                Ledger.Missing(Peer) is not FuelCell lost || Ledger.FreeSlot(Peer)<0 || !game.Depot.Attending(game)) return;
            recoverAt=Time.time+2;
            returning=lost.Id;
            var request=new CellRequest { Id=lost.Id, Revision=lost.Revision, Action=CellAction.Recover };
            if(game.Crew?.Active==true) game.Crew.Get<CrewCells>().Request(request);
            else Commit(Peer,request);
        }

        internal int LeftOutside()
        {
            int n=0;
            foreach(var cell in Ledger.All) if(cell.Place==CellPlace.Ground && cell.Home==Peer) n++;
            return n;
        }

        // Cells standing on a deck or on the ground. No colliders, so they
        // can never trip a walker, a wheel or the ramp.
        internal void Draw(float dt)
        {
            stale.Clear();
            foreach(int id in loose.Keys) stale.Add(id);
            foreach(var cell in Ledger.All)
            {
                if(cell.Place is not (CellPlace.Deck or CellPlace.Ground)) continue;
                stale.Remove(cell.Id);
                if(!loose.TryGetValue(cell.Id,out var view))
                {
                    loose[cell.Id]=view=new Loose { Body=new FuelCellBody(this,null) };
                    view.Approach=FromHand(cell.Id,out view.From)?1:0;
                }
                bool visible=Locate(cell,out var at) && (at.position-game.eyes.transform.position).sqrMagnitude<160*160;
                view.Body.Visible=visible;
                if(!visible) { view.Approach=view.Part=0; continue; }
                view.Part=view.Approach>0?1:Max(0,view.Part-dt/.24f);
                if(view.Approach>0)
                {
                    view.Approach=Max(0,view.Approach-dt/.3f);
                    float t=1-view.Approach;
                    at=new Pose(Vector3.Lerp(view.From.position,at.position,t*t),Quaternion.Slerp(view.From.rotation,at.rotation,SmoothStep(0,1,t*1.3f)));
                    if(view.Approach==0) Play(cell.Place==CellPlace.Ground?CellCue.SetDownGround:CellCue.SetDown,at.position);
                }
                // The bail falls over as the grip lets go.
                view.Body.Pose(view.Bail=FuelCellKit.Raised*SmoothStep(0,1,view.Approach*1.6f),0);
                view.Body.Root.SetPositionAndRotation(at.position,at.rotation);
                view.Body.Show(cell,false);
            }
            foreach(int id in stale)
            {
                var body=loose[id].Body;
                Released(id,new Pose(body.Root.position,body.Root.rotation),false);
                // Everybody aboard sees it go, whoever keeps the books.
                if(body.Visible && game.Sweeping && Ledger.Find(id)?.Place==CellPlace.Lost) game.Fling(body.Root,body.Root.position);
                body.Dispose();
                loose.Remove(id);
            }
        }

        internal bool Locate(FuelCell cell,out Pose pose)
        {
            pose=default;
            if(cell.Place==CellPlace.Deck)
            {
                Vector3 deck=default;
                var turn=Quaternion.identity;
                if(cell.Ship!=Observed && game.Crew?.DeckPose(cell.Ship,out deck,out turn)!=true) return false;
                pose=new Pose(deck+turn*cell.Position,turn*cell.Rotation);
                return true;
            }
            if(cell.Place!=CellPlace.Ground || !attended(cell) || game.Altitude>=OceanWorld.LocalRange) return false;
            var delta=FreightRoute.Offset(game,cell.East,cell.North);
            var level=Quaternion.Inverse(game.Rotation);
            pose=new Pose(level*new Vector3(delta.x,cell.Position.y-game.Local.Position.y,delta.y),level*cell.Rotation);
            return true;
        }

        internal void Dispose()
        {
            Font.textureRebuilt-=Rebuilt;
            foreach(var view in loose.Values) view.Body.Dispose();
            loose.Clear();
            FuelCellKit.Dispose();
            if(Ink) Object.Destroy(Ink);
        }
    }

    public sealed partial class Expedition
    {
        public FuelCells Cells { get; private set; }

        bool AimCell(Ray ray)
        {
            if(Cells==null) return false;
            // The prompt waits until the hands have finished.
            if(Cells.Busy) return true;
            if(!Cells.Aim(ray)) return false;
            focus=Use.Cell;
            Prompt=Cells.Prompt;
            // The bays sit where a rider looks to climb on.
            if(Cells.Held==null)
                foreach(var vehicle in Vehicles)
                {
                    if(vehicle.Loose || !vehicle.Hit(ray)) continue;
                    Prompt+="     "+vehicle.MountPrompt;
                    // A drowned one says so wherever on it the eye rests.
                    if(vehicle.Dead) Prompt=vehicle.FloodPrompt+"     "+Prompt;
                }
            return true;
        }

        void HandleCell()
        {
            var no=Cells.Handle();
            if(no!=CellRefusal.None) Notify(FuelCells.Explain(no),1.8f);
        }

        void TickCells(float dt)
        {
            if(CargoRamp!=null && !Crew.Visiting) Cells.Charge(dt);
            if(Crew?.Active!=true) Cells.Abandon();
            Cells.Collect();
        }

        // "Trike 34 m    Ahead", for something the hands are meant to reach.
        internal string Bearing(string name,Vector3 point)
        {
            Vector3 toward=point-transform.position;
            var relative=transform.InverseTransformDirection(toward);
            string turn=relative.z< -Mathf.Abs(relative.x)?"Behind":
                Mathf.Abs(relative.x)<relative.z*.35f?"Ahead":relative.x<0?"Left":"Right";
            return $"{name} {toward.magnitude:0} m    {turn}";
        }
    }
}
