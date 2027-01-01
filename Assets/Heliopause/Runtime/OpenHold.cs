using System.Collections.Generic;
using UnityEngine;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    // What an open door does to the ship and to whatever is not tied down behind
    // it. Feet, straps, docks and wheels at rest in the hold keep what they hold.
    public sealed partial class Expedition
    {
        // Metres a second near the ground at which the struts of a real ramp give
        // way. Higher up the thin air allows more.
        internal const float Tearing=200;
        // Pressure of the stream on an open leaf, one where it begins to bend.
        internal float Ram => InOrbit || !Aloft ? 0 : Squall.DensityAt(Altitude)*(Local.Velocity-weather.Airflow.Wind).sqrMagnitude/(Tearing*Tearing);
        // How much more the hull drags with its doors in the stream.
        float Trailing => InOrbit || !Aloft ? 0 : (DoorOpen ? .9f*(ObservedRamp?.Aperture??0)+.25f*HatchAperture : 0)+.02f*(Cargo.Slings?.Hung??0);

        float strain;

        // A loss is an event. The other cautions follow the actual opening,
        // wind and seal, so closing a door or patching it clears the right row.
        string cargoReport;
        float cargoUntil;
        internal void CargoReport(string text)
        {
            cargoReport=text.ToUpperInvariant();
            cargoUntil=Time.time+7;
        }

        internal bool Bent(float z)
        {
            foreach(var hole in damage.Leaks) if(hole.Hatch && Mathf.Abs(hole.Point.z-z)<1.5f) return true;
            return false;
        }

        // A torn leaf (including its window) travels with the door. A broken
        // gasket stays on the rim. Both stop leaking when their openings seal.
        internal bool DoorTorn
        {
            get
            {
                if(ObservedHull!=ShipType.Swift) return false;
                foreach(var hole in damage.Leaks)
                    if(!hole.Hatch && ObservedHull.Walls.OnLeaf(hole.Point)) return true;
                return false;
            }
        }

        // The flight panel has one warning row. Keep both airspeed hazards
        // visible there even while the legs are still intact.
        internal string DoorLoad(out string bent)
        {
            bool stern=ObservedRamp!=null && Bent(ObservedHull.Aft.Sill.z);
            bool hatch=Bent(ObservedHull.Entry.Z);
            bent=stern ? "STERN BENT / SEAL LOST" : hatch ? "DOOR BENT / SEAL LOST" : DoorTorn ? "DOOR TORN / SEAL LOST" : null;
            if(!DoorOpen || Ram<=.72f) return null;
            string door=RampUnsealed && !stern ? "STERN" : SideHatchOpen && !hatch ? "DOOR" : null;
            return door==null ? null : $"{door} BENDS AT {Tearing/Mathf.Sqrt(Squall.DensityAt(Altitude)):0} M/S";
        }

        internal string HoldCaution
        {
            get
            {
                if(Local.Diving && (HatchAperture>0 || Skylight?.Aperture>0 || !damage.CanSeal))
                    return "HULL OPEN / WATER CAN GET IN";
                if(DoorLoad(out var bent) is string load) return load;
                if(Time.time<cargoUntil) return cargoReport;
                if(DoorOpen && (Route.Assisting || Route.Active))
                    return OpenDoors+" / WARP TAKES LOOSE CARGO";
                if(bent!=null) return bent;
                if(RampUnsealed && Hovering && !InOrbit) return "STERN OPEN / LOOSE CARGO CAN FALL OUT";
                return null;
            }
        }

        Vector3 SternRim => new(1.96f,1.30f,Hull.Aft.Sill.z-.1f);

        // A leaf held out into too much wind bends on its hinges and takes the seal
        // with it. It still moves, but the room behind it leaks until it is patched.
        void Strain(float dt)
        {
            if(InOrbit || !DoorOpen || !Aloft) { strain=0; return; }
            float ram=Ram;
            strain=ram>1 ? strain+dt*(ram-1)*3 : Mathf.Max(0,strain-dt);
            if(strain<.6f) return;
            strain=0;
            bool stern=RampUnsealed && !Bent(Hull.Aft.Sill.z);
            if(!stern && !(SideHatchOpen && !Bent(Hull.Entry.Z))) return;
            if(stern) damage.Wrench(SternRim,Vector3.forward);
            else damage.RackHatch();
        }

        // Seconds that a warp field still drags at a room it has just reached, and the
        // rooms that it has emptied on this crossing.
        const float Pull=4;
        float undertow;
        int swept;
        internal bool Sweeping => undertow>0;

        void Undertow(float dt)
        {
            Snatched();
            undertow=Mathf.Max(0,undertow-dt);
            if(!Route.Active) { undertow=0; swept=0; return; }
            // A valve lets air out and nothing else.
            int open=0;
            for(int i=0;i<4;i++) if(Atmosphere.Exposed((Room)i) && !Bleeds((Room)i)) open|=1<<i;
            int fresh=open&~swept;
            swept=open;
            if(fresh==0) return;
            undertow=Pull;
            if(Crew?.Visiting!=true) Empty(fresh);
        }

        void Becalm()
        {
            undertow=swept=gripped=0;
            grasped=null;
        }

        // The captain's machine empties the hands of a guest. What is missing from them
        // is named here, or it would go without a word.
        int gripped;
        Shipment grasped;
        void Snatched()
        {
            if(Crew?.Visiting!=true || Freight==null) return;
            var lost=gripped!=0 || grasped!=null ? new List<string>() : null;
            if(gripped!=0 && Cells.Ledger.Find(gripped)?.Place==CellPlace.Lost) lost.Add("fuel cell");
            if(grasped!=null)
            {
                bool listed=false;
                for(int i=0;i<Freight.Capacity;i++) listed|=Freight[i]?.Id==grasped.Id;
                if(!listed) { lost.Add(grasped.Contents); Fling(null,transform.position+Vector3.up); }
            }
            if(lost!=null) Mourn("LOST IN WARP",lost);
            gripped=Cells.Held?.Id??0;
            grasped=Freight.CarriedBy(FreightPeer);
        }

        bool Among(int rooms,Vector3 feet) => (rooms & 1<<(int)ObservedHull.Air.At(feet))!=0;

        // On their feet in one of these rooms with no hand on anything.
        bool Unbraced(int peer,int rooms)
        {
            if(peer==FreightPeer) return Seat==Station.Riding || Seat==Station.Walking && !Feet.Crouched && Among(rooms,transform.position);
            return Crew?.Pilot(peer) is CrewPilot p && p.Aboard==FreightPeer && !p.Frame.Seated && !p.Frame.Crouched && Among(rooms,p.Frame.Feet);
        }

        // The field takes the ship along, not what lies loose behind an open door.
        // Only fuel cells and vehicles have beacons for recovery at SITE.
        void Empty(int rooms)
        {
            var lost=new List<string>();
            int cells=0;
            foreach(var cell in Cells.Ledger.Snapshot())
            {
                if(!(cell.Place==CellPlace.Deck && cell.Ship==FreightPeer && Among(rooms,cell.Position) ||
                    cell.Place==CellPlace.Hands && Unbraced(cell.Ship,rooms))) continue;
                Cells.Spill(cell,new FuelCell { Place=CellPlace.Lost });
                cells++;
            }
            if(cells>0) lost.Add(cells==1 ? "fuel cell" : cells+" fuel cells");
            for(int i=0;i<Manifest.Capacity;i++)
                if(Manifest[i] is { Stage:FreightStage.Carried } job && Unbraced(job.Carrier,rooms))
                {
                    if(job.Carrier==FreightPeer) Fling(null,transform.position+Vector3.up);
                    Forfeit(job,lost);
                }
            // Only what has already come loose. The feet of the others hold against the field.
            for(int i=0;i<Manifest.Capacity;i++)
                if(Manifest[i] is { Stage:FreightStage.Secured } job && Cargo.Loose(job) && Among(rooms,job.Rest))
                {
                    Fling(null,job.Rest);
                    Forfeit(job,lost);
                }
            foreach(var vehicle in Vehicles)
                if(!vehicle.Gone && !vehicle.Docked && !vehicle.Hung && Among(rooms,vehicle.Root.position)) Cast(vehicle,lost);
            Mourn("LOST IN WARP",lost);
        }

        void Forfeit(Shipment job,List<string> lost)
        {
            lost.Add(job.Contents);
            Manifest.Lose(this,job.Slot);
        }

        void Cast(Vehicle vehicle,List<string> lost)
        {
            Fling(vehicle.Root,vehicle.Root.position);
            for(int i=0;i<Manifest.Capacity;i++)
                if(Manifest[i] is { Stage:FreightStage.Strapped } job && job.Bed/VehicleBed.Receivers==vehicle.Serial) Forfeit(job,lost);
            vehicle.Cast();
            lost.Add(vehicle.Spec.Name);
        }

        void Mourn(string how,List<string> lost)
        {
            if(lost.Count==0) return;
            CargoReport(how+" / "+(lost.Count==1 ? lost[0] : $"{lost[0]} + {lost.Count-1} MORE"));
        }

        readonly List<Castoff> castoffs=new();
        // A likeness of what went, tumbling away until it is out of sight. With
        // nothing to copy it is a transit case.
        internal void Fling(Transform source,Vector3 at,Vector3 speed=default) => castoffs.Add(new Castoff(this,source,at,speed));

        void TickCastoffs(float dt)
        {
            for(int i=castoffs.Count-1;i>=0;i--)
            {
                if(castoffs[i].Tick(dt)) continue;
                castoffs[i].Dispose();
                castoffs.RemoveAt(i);
            }
        }

        // What stands loose in the hold slides when the deck tips, and with the stern
        // open there is nothing at the end of it. Keys are cells, or vehicles below zero.
        internal const float Grip=.34f;
        // Half way over, the brakes of a parked vehicle give up as well.
        const float Brakes=.7f;
        readonly Dictionary<int,Vector3> sliding=new();
        // Cells over the edge whose fall the host has yet to confirm, by revision.
        readonly Dictionary<int,int> fallen=new();

        internal void JoltVehicles(Vector3 push,float rebound)
        {
            push.y=0;
            // On a straight drop the wheels rebound with no preferred heading.
            // Let them roll along the deck toward its farther end.
            foreach(var vehicle in Vehicles)
            {
                if(!vehicle.Caged && (!vehicle.Docked || vehicle.Lashed)) continue;
                var kick=push;
                if(kick.sqrMagnitude<.01f)
                {
                    var ends=Hull.Garage.Ends;
                    kick=(vehicle.Root.position.z>(ends.x+ends.y)*.5f ? Vector3.back : Vector3.forward)*rebound;
                }
                vehicle.DisconnectService();
                if(vehicle.Topple(kick)) sliding.Remove(-1-vehicle.Serial);
                else sliding[-1-vehicle.Serial]=kick;
            }
        }

        void Slide(float dt)
        {
            if(CargoRamp==null) return;
            bool open=!InOrbit && Aloft && CargoRamp.Aperture>.6f;
            float sill=Hull.Aft.Sill.z, bulkhead=Hull.Air.Bulkhead;
            // The smooth treads hold no cell. It goes on over the edge, or back in from
            // a leaf that closes under it, and never waits outside a shut ship.
            foreach(var cell in Cells.Ledger.All)
                if(cell.Place!=CellPlace.Deck) fallen.Remove(cell.Id);
                else if(cell.Ship==FreightPeer && cell.Position.z<sill) sliding.TryAdd(cell.Id,Vector3.zero);
            if(!open && sliding.Count==0) return;
            var fall=Quaternion.Inverse(Rotation)*Vector3.down;
            fall.y=0;
            bool tipped=open && fall.magnitude>Grip;
            if(!tipped && sliding.Count==0) return;
            Vector3 Drift(int key)
            {
                sliding.TryGetValue(key,out var v);
                return Vector3.MoveTowards(v+(open ? fall*(9.81f*dt) : Vector3.zero),Vector3.zero,Grip*.8f*9.81f*dt);
            }
            // Moves whatever it is, and says whether it has left the ramp.
            bool Move(int key,ref Vector3 p,out Vector3 v,bool smooth=false)
            {
                v=Drift(key);
                bool inward=smooth && p.z<sill && !(open && RampRequested);
                if(inward) v=Vector3.forward*2;
                else if(smooth && p.z<sill && v.sqrMagnitude<.25f) v=Vector3.back*.5f;
                if(v==Vector3.zero) { sliding.Remove(key); return false; }
                sliding[key]=v;
                p+=v*dt;
                if(Mathf.Abs(p.x)>1.75f) p.x=1.75f*Mathf.Sign(p.x);
                p.z=Mathf.Min(p.z,bulkhead-.6f);
                if(p.z>=CargoRamp.Tip.z || inward) return false;
                sliding.Remove(key);
                return true;
            }
            for(int i=0;i<Cells.Ledger.All.Count;i++)
            {
                var cell=Cells.Ledger.All[i];
                bool moving=sliding.ContainsKey(cell.Id);
                if(cell.Place!=CellPlace.Deck || cell.Ship!=FreightPeer || cell.Position.z>bulkhead ||
                    fallen.TryGetValue(cell.Id,out int told) && told==cell.Revision) { sliding.Remove(cell.Id); continue; }
                if(!tipped && !moving) continue;
                if(Move(cell.Id,ref cell.Position,out var v,true))
                {
                    Fling(Cells.Body(cell.Id),cell.Position,v);
                    var spot=Falling.From(this,cell.Position,v).Land(this,cell);
                    fallen[cell.Id]=cell.Revision;
                    Cells.Spill(cell,spot);
                    CargoReport(spot.Place==CellPlace.Ground ? "FUEL CELL OVER THE STERN" : "FUEL CELL LOST AT SEA");
                }
                // Tell everybody where it came to rest.
                else if(moving && v==Vector3.zero) Cells.Spill(cell,cell);
            }
            foreach(var vehicle in Vehicles)
            {
                int key=-1-vehicle.Serial;
                if(vehicle.Gone || vehicle.Hung || vehicle.Lashed || vehicle.Riding || vehicle.Loose && !vehicle.Resting) { sliding.Remove(key); continue; }
                if(!sliding.ContainsKey(key) && (!tipped || vehicle.Docked && fall.magnitude<=Brakes)) continue;
                if(Hull==ShipType.Dray)
                {
                    var v=Drift(key);
                    if(v==Vector3.zero || !vehicle.SlideOnDeck(v*dt,open)) { sliding.Remove(key); continue; }
                    if(!open || vehicle.Root.position.z>=CargoRamp.Tip.z) { sliding[key]=v; continue; }
                    sliding.Remove(key);
                }
                else
                {
                    var p=vehicle.Root.position;
                    bool gone=Move(key,ref p,out _);
                    vehicle.Root.position=p;
                    if(!gone) continue;
                }
                var lost=new List<string>();
                Cast(vehicle,lost);
                Mourn("OVER THE STERN",lost);
            }
        }
    }

    // A body in the air over a planet, in planet metres, so that it neither turns
    // nor climbs with the ship it came from.
    internal struct Falling
    {
        internal double East, North;
        internal float Height;
        internal Vector3 Speed;

        internal static Falling From(Expedition game,Vector3 deck,Vector3 speed)
        {
            var off=game.Rotation*deck;
            return new Falling
            {
                East=game.Latitude*OceanWorld.Radius+off.x, North=game.SurfaceAngle*OceanWorld.Radius+off.z,
                Height=game.Local.Position.y+off.y,
                Speed=game.Local.Velocity+Vector3.Cross(game.Local.AngularVelocity,off)+game.Rotation*speed
            };
        }

        // Drag is the frontal area with its coefficient, over the mass.
        internal void Step(Vector3 wind,float drag,float dt)
        {
            for(float left=dt;left>0;left-=1f/60)
            {
                float h=Mathf.Min(left,1f/60);
                var air=Speed-wind;
                float loss=.5f*1.225f*Squall.DensityAt(Height)*drag*air.magnitude*h;
                Speed-=air*(loss/(1+loss));
                Speed.y-=Orbit.GravityAt(Mathf.Max(0,Height))*h;
                East+=Speed.x*h;
                North+=Speed.z*h;
                Height+=Speed.y*h;
            }
        }

        internal readonly Vector3 Deck(Expedition game)
        {
            double dz=System.Math.IEEERemainder(North-game.SurfaceAngle*OceanWorld.Radius,2*System.Math.PI*OceanWorld.Radius);
            return Quaternion.Inverse(game.Rotation)*new Vector3((float)(East-game.Latitude*OceanWorld.Radius),Height-game.Local.Position.y,(float)dz);
        }

        // Where a fuel cell on this course ends up. What the sea takes is found by its beacon.
        internal FuelCell Land(Expedition game,FuelCell cell)
        {
            // Nothing to ask the ground above the highest hill, and below it only as often
            // as the way down gets shorter. This is all one frame.
            float ask=OceanWorld.Summit+20;
            for(int i=0;i<60*600;i++)
            {
                Step(game.weather.Airflow.Wind,.09f/FuelCell.Kilograms,1f/30);
                if(Height>ask) continue;
                bool dry=OceanWorld.TryGround(East,North,out float floor);
                if(!dry) floor=OceanWorld.Waterline(East,North);
                if(Height>floor) { ask=Mathf.Lerp(Height,floor,.2f); continue; }
                if(!dry) break;
                OceanWorld.TryGround(East+.4,North,out float side);
                OceanWorld.TryGround(East,North+.4,out float ahead);
                var up=new Vector3(floor-side,.4f,floor-ahead).normalized;
                var spot=new FuelCell { Id=cell.Id, Home=cell.Home, Ship=-1, Place=CellPlace.Ground, World=OceanWorld.World, East=East,
                    North=System.Math.IEEERemainder(North,2*System.Math.PI*OceanWorld.Radius), Position=new Vector3(0,floor+.0762f,0),
                    Rotation=Quaternion.FromToRotation(Vector3.up,up)*Quaternion.Euler(0,cell.Id*67%360,0) };
                if(floor>OceanWorld.Waterline(East,North)+.05f && spot.Valid) return spot;
                break;
            }
            return new FuelCell { Place=CellPlace.Lost };
        }
    }

    // Only a picture. The ledger and the manifest already know that it is gone.
    internal sealed class Castoff : System.IDisposable
    {
        readonly Expedition game;
        readonly Transform root;
        readonly bool space;
        readonly Vector3 axis;
        Falling fall;
        Vector3 at, speed;
        Quaternion turn=Quaternion.identity;
        float age;

        internal Castoff(Expedition game,Transform source,Vector3 at,Vector3 speed)
        {
            this.game=game;
            this.at=at;
            this.speed=speed;
            space=game.InOrbit;
            root=new GameObject("Castoff").transform;
            axis=new Vector3(.5f,Mathf.Sin(at.x*7+at.z),.8f).normalized;
            if(!space) fall=Falling.From(game,at,speed);
            if(!source) FreightCase.Build(root);
            else
                foreach(var part in source.GetComponentsInChildren<MeshRenderer>())
                {
                    if(!part.enabled || part.forceRenderingOff || !part.TryGetComponent<MeshFilter>(out var shape)) continue;
                    var copy=new GameObject(part.name);
                    copy.transform.SetParent(root,false);
                    copy.transform.SetPositionAndRotation(part.transform.position-at,part.transform.rotation);
                    copy.transform.localScale=part.transform.lossyScale;
                    copy.AddComponent<MeshFilter>().sharedMesh=shape.sharedMesh;
                    copy.AddComponent<MeshRenderer>().sharedMaterials=part.sharedMaterials;
                }
            root.position=at;
        }

        internal bool Tick(float dt)
        {
            if(!root || (age+=dt)>(space?9:40) || space!=game.InOrbit) return false;
            turn=Quaternion.AngleAxis(Mathf.Min(1,age)*95*dt,axis)*turn;
            if(space)
            {
                // Towards the middle of the opening first, then straight out of it.
                var ship=game.ObservedHull;
                bool stern=at.z<ship.Air.Bulkhead;
                var mouth=stern ? new Vector3(0,1.25f,ship.Aft.Sill.z) : new Vector3(ship.Entry.Seal*ship.Entry.Out,1.05f,ship.Entry.Z);
                var way=stern ? Vector3.back : ship.Side.Out;
                var to=mouth-at;
                bool within=Vector3.Dot(to,way)>0;
                speed+=(within ? to.normalized*15 : way*42)*dt;
                if(within) speed=Vector3.Lerp(speed,to.normalized*speed.magnitude,1-Mathf.Exp(-4*dt));
                at+=speed*dt;
                root.SetPositionAndRotation(at,turn);
                return at.sqrMagnitude<900*900;
            }
            fall.Step(game.weather.Airflow.Wind,.012f,dt);
            if(OceanWorld.TryGround(fall.East,fall.North,out float floor) ? fall.Height<floor : fall.Height<-1) return false;
            root.SetPositionAndRotation(fall.Deck(game),Quaternion.Inverse(game.Rotation)*turn);
            return true;
        }

        public void Dispose() { if(root) Object.Destroy(root.gameObject); }
    }
}
