using System.Collections.Generic;
using UnityEngine;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    // What an open door does to the ship and to whatever is not tied down behind
    // it. Racks, straps, docks and wheels at rest in the hold keep what they hold.
    public sealed partial class Expedition
    {
        // Metres a second near the ground at which the struts of a real ramp give
        // way. Higher up the thin air allows more.
        internal const float Tearing=200;
        // Pressure of the stream on an open leaf, one where it begins to bend.
        internal float Ram => InOrbit || !Aloft ? 0 : Squall.DensityAt(Altitude)*(Local.Velocity-weather.Airflow.Wind).sqrMagnitude/(Tearing*Tearing);
        // How much more the hull drags with its doors in the stream.
        float Trailing => InOrbit || !Aloft || !DoorOpen ? 0 : .9f*(ObservedRamp?.Aperture??0)+.25f*HatchAperture;

        float strain;
        bool strained;
        Vector3 SternRim => new(Hull.Stern ? 1.927f : 1.96f,1.30f,Hull.Aft.Sill.z-.1f);

        // A leaf held out into too much wind bends on its hinges and takes the seal
        // with it. It still moves, but the room behind it leaks until it is patched.
        void Strain(float dt)
        {
            if(InOrbit || !DoorOpen || !Aloft) { strain=0; strained=false; return; }
            float ram=Ram;
            if(ram>.72f && !strained)
            {
                strained=true;
                Notify(OpenDoors+$"   BENDS AT {Tearing/Mathf.Sqrt(Mathf.Max(.02f,Squall.DensityAt(Altitude))):0} M/S",4);
            }
            strain=ram>1 ? strain+dt*(ram-1)*3 : Mathf.Max(0,strain-dt);
            if(strain<.6f) return;
            strain=0;
            bool stern=RampUnsealed && !Bent(Hull.Aft.Sill.z);
            if(!stern && !(SideHatchOpen && !Bent(Hull.Entry.Z))) return;
            if(stern) damage.Wrench(SternRim,Vector3.forward);
            else damage.RackHatch();
            Notify((stern ? "STERN RAMP" : "HATCH")+" BENT   ITS SEAL IS GONE",5);

            bool Bent(float z)
            {
                foreach(var hole in damage.Leaks) if(hole.Hatch && Mathf.Abs(hole.Point.z-z)<1.5f) return true;
                return false;
            }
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
            if(lost!=null) Mourn("Out of your hands: ",lost,0,0);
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
        // Fuel cells and vehicles carry beacons, so any depot hands them back. A
        // case does not, and its contract ends with it.
        void Empty(int rooms)
        {
            var lost=new List<string>();
            int cells=0, contracts=Manifest.Count, goods=0;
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
                    Forfeit(job,lost,ref goods);
                }
            for(int i=0;i<Manifest.Capacity;i++)
                if(Manifest[i] is { Stage:FreightStage.Deck } job && Among(rooms,job.Rest))
                {
                    Fling(null,job.Rest);
                    Forfeit(job,lost,ref goods);
                }
            foreach(var vehicle in Vehicles)
                if(!vehicle.Gone && !vehicle.Docked && Among(rooms,vehicle.Root.position)) Cast(vehicle,lost,ref goods);
            Mourn("Out of the open door: ",lost,contracts-Manifest.Count,goods);
        }

        void Forfeit(Shipment job,List<string> lost,ref int goods)
        {
            goods+=job.Cost;
            lost.Add(job.Contents);
            Manifest.Lose(this,job.Slot);
        }

        void Cast(Vehicle vehicle,List<string> lost,ref int goods)
        {
            Fling(vehicle.Root,vehicle.Root.position);
            for(int i=0;i<Manifest.Capacity;i++)
                if(Manifest[i] is { Stage:FreightStage.Strapped } job && job.Bed/VehicleBed.Receivers==vehicle.Serial) Forfeit(job,lost,ref goods);
            vehicle.Cast();
            lost.Add(vehicle.Spec.Name);
        }

        void Mourn(string how,List<string> lost,int contracts,int goods)
        {
            if(lost.Count==0) return;
            Notify(how+string.Join(", ",lost)+(contracts==0 ? "" : contracts==1 ? "     Contract ended unpaid" : $"     {contracts} contracts ended unpaid")+
                (goods>0 ? $", {goods:N0} cr of goods gone" : ""),7);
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
        // open there is nothing at the end of it. Keys are cells, vehicles below zero,
        // and cases from here on.
        const float Grip=.34f;
        const int CaseKey=1<<24;
        readonly Dictionary<int,Vector3> sliding=new();
        // Cells over the edge whose fall the host has yet to confirm, by revision.
        readonly Dictionary<int,int> fallen=new();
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
            // The feet of a case hold on a ramp that lies on the ground, and on no other.
            for(int i=0;i<Manifest.Capacity;i++)
                if(Manifest[i] is { Stage:FreightStage.Deck } job && job.Rest.z<sill && !(CargoRamp.Open && FreightLanded)) sliding.TryAdd(CaseKey+i,Vector3.zero);
            if(!open && sliding.Count==0) return;
            var fall=Quaternion.Inverse(Rotation)*Vector3.down;
            fall.y=0;
            bool tipped=open && fall.magnitude>Grip;
            if(!tipped && sliding.Count==0) return;
            // Moves whatever it is, and says whether it has left the ramp.
            bool Move(int key,ref Vector3 p,out Vector3 v,bool smooth=false)
            {
                sliding.TryGetValue(key,out v);
                v=Vector3.MoveTowards(v+(open ? fall*(9.81f*dt) : Vector3.zero),Vector3.zero,Grip*.8f*9.81f*dt);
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
                    Notify(spot.Place==CellPlace.Ground ? "A fuel cell fell out of the stern" : "A fuel cell fell into the sea",4);
                }
                // Tell everybody where it came to rest.
                else if(moving && v==Vector3.zero) Cells.Spill(cell,cell);
            }
            for(int i=0;i<Manifest.Capacity;i++)
            {
                int key=CaseKey+i;
                if(Manifest[i] is not { Stage:FreightStage.Deck } job) { sliding.Remove(key); continue; }
                bool moving=sliding.ContainsKey(key);
                if(!tipped && !moving) continue;
                if(!Move(key,ref job.Rest,out var v,true))
                {
                    if(moving && v==Vector3.zero) job.Revision++;
                    continue;
                }
                var lost=new List<string>();
                int contracts=Manifest.Count, goods=0;
                Fling(null,job.Rest,v);
                Forfeit(job,lost,ref goods);
                Mourn("Fell out of the stern: ",lost,contracts-Manifest.Count,goods);
            }
            foreach(var vehicle in Vehicles)
            {
                int key=-1-vehicle.Serial;
                if(vehicle.Gone || vehicle.Docked || vehicle.Riding || !tipped && !sliding.ContainsKey(key)) { sliding.Remove(key); continue; }
                var p=vehicle.Root.position;
                bool gone=Move(key,ref p,out _);
                vehicle.Root.position=p;
                if(!gone) continue;
                var lost=new List<string>();
                int contracts=Manifest.Count, goods=0;
                Cast(vehicle,lost,ref goods);
                Mourn("Fell out of the stern: ",lost,contracts-Manifest.Count,goods);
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
