using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Where something stands on a planet once the ship is gone: metres east,
    // north and above the sea, and its attitude to those axes.
    [Serializable]
    internal struct Perch
    {
        public int World;
        public double East,North;
        // Metres of the planet that this was measured on.
        public double Radius;
        public float Level;
        public Quaternion Pose;
        // On the floor of a home, which does not move when the ground does.
        public bool Floored;

        const float Under=-300;
        // The ground beneath it went below the sea.
        internal readonly bool Sunk => Level<=Under;
        internal readonly double Latitude => East/OceanWorld.RadiusOf(World);
        internal readonly double Longitude => Math.IEEERemainder(North/OceanWorld.RadiusOf(World),2*Math.PI);

        internal readonly bool Valid
        {
            get
            {
                if((uint)World>=OceanWorld.WorldCount) return false;
                double r=Radius>1?Radius:OceanWorld.RadiusOf(World);
                return Radius is >=0 and <1e9 && Math.Abs(East)<=r*Math.PI*.5+.01 && Math.Abs(North)<=r*Math.PI+.01 &&
                    Level is >=Under and <=10000 && Quaternion.Dot(Pose,Pose) is >.99f and <1.01f;
            }
        }

        internal readonly bool Same(in Perch o) => World==o.World && East==o.East && North==o.North && Level==o.Level && Pose==o.Pose;

        internal static Perch Capture(Expedition game,Vector3 p,Quaternion r)
        {
            var offset=game.Rotation*p;
            return new Perch { World=OceanWorld.World, Radius=OceanWorld.Radius, East=game.Latitude*OceanWorld.Radius+offset.x,
                North=Math.IEEERemainder(game.SurfaceAngle*OceanWorld.Radius+offset.z,2*Math.PI*OceanWorld.Radius),
                Level=game.Local.Position.y+offset.y, Pose=(game.Rotation*r).normalized };
        }

        // In the deck axes of a ship, on the flat grid that the ground beside it is laid out on.
        readonly Pose From(double latitude,double longitude,float level,Quaternion ship)
        {
            var back=Quaternion.Inverse(ship);
            return new Pose(back*new Vector3((float)(East-latitude*OceanWorld.RadiusOf(World)),Level-level,
                (float)Math.IEEERemainder(North-longitude*OceanWorld.RadiusOf(World),2*Math.PI*OceanWorld.RadiusOf(World))),back*Pose);
        }

        // Only where the ground itself is drawn close up.
        internal readonly bool Locate(Expedition game,out Pose pose)
        {
            pose=default;
            if(Sunk || game.InOrbit || game.Route.Active || World!=OceanWorld.World || game.Altitude>=OceanWorld.LocalRange) return false;
            pose=From(game.Latitude,game.SurfaceAngle,game.Local.Position.y,game.Rotation);
            return true;
        }

        internal readonly bool Locate(in CrewFrame ship,out Pose pose)
        {
            pose=default;
            if(Sunk || ship.Orbit || ship.World!=World) return false;
            pose=From(ship.Latitude,ship.Longitude,(float)ship.Altitude,ship.Rotation.normalized);
            return true;
        }

        // Onto the ground as it is now, leaning the way that leans.
        internal void Ground(float above)
        {
            if(!OceanWorld.TryLand(World,East,North,out float deck,out var normal)) { Level=Under; return; }
            float land=deck+LandingGear.Feet[0].y;
            // What stands in a tunnel or on the floor of a pit stays down there.
            if(World==OceanWorld.World) land=GroundLedger.Floor(East,Level+.5f,North,GroundLedger.Top(East,North,land));
            Level=land+above;
            Pose=(Quaternion.FromToRotation(Pose*Vector3.up,normal)*Pose).normalized;
        }

        // On a planet of another size it keeps its latitude and longitude.
        internal readonly Perch Now(float above)
        {
            var here=this;
            if(!(Radius>1) || Radius==OceanWorld.RadiusOf(World)) return here;
            here.East*=OceanWorld.RadiusOf(World)/Radius;
            here.North*=OceanWorld.RadiusOf(World)/Radius;
            here.Radius=OceanWorld.RadiusOf(World);
            here.Ground(above);
            return here;
        }
    }

    // Cases that stand on the ground, ours and those of the crew. No colliders,
    // so none can trip a walker, a wheel or the ramp.
    internal sealed class LeftCases : IDisposable
    {
        internal const float Stoop=.18f, Reach=2.6f; // The feet of a case are this far below its middle.
        const float Sight=220;
        sealed class View { internal Transform Root; internal float Condition=-1; internal bool Used; }
        readonly Expedition game;
        readonly Dictionary<string,View> views=new();
        readonly List<string> stale=new();
        readonly Collider[] solids=new Collider[8];

        internal IEnumerable<Transform> Bodies
        {
            get { foreach(var view in views.Values) yield return view.Root; }
        }

        internal LeftCases(Expedition game)
        {
            this.game=game;
            ImpactField.Changed+=Moved;
            GroundLedger.Published+=Moved;
        }

        // Ground that rises or sinks takes the case along.
        void Moved(int world,double east,double north,float radius)
        {
            if(float.IsFinite(radius)) game.Manifest.Shift(job=>
            {
                double e=job.Spot.East-east, n=Math.IEEERemainder(job.Spot.North-north,2*Math.PI*OceanWorld.RadiusOf(world)), r=radius+4;
                return job.Spot.World==world && e*e+n*n<r*r;
            });
        }

        internal void Draw()
        {
            foreach(var view in views.Values) view.Used=false;
            Show(game.Manifest);
            if(game.Crew?.Active==true)
                foreach(var pilot in game.Crew.Pilots) if(pilot.Peer!=game.Crew.LocalPeer) Show(pilot.Mirror);
            stale.Clear();
            foreach(var pair in views) if(!pair.Value.Used) stale.Add(pair.Key);
            foreach(var id in stale)
            {
                if(views[id].Root) Object.Destroy(views[id].Root.gameObject);
                views.Remove(id);
            }
        }

        void Show(CourierManifest manifest)
        {
            if(manifest==null) return;
            for(int i=0;i<manifest.Capacity;i++)
            {
                var job=manifest[i];
                if(job?.OnGround!=true || !job.Spot.Locate(game,out var at) ||
                    (at.position-game.eyes.transform.position).sqrMagnitude>Sight*Sight) continue;
                if(job.Kind==FreightKind.Pillow)
                {
                    PillowShape.Draw(at.position,at.rotation,Pillow.Kind(job.Origin),job.Grams);
                    continue;
                }
                if(!views.TryGetValue(job.Id,out var view)) views[job.Id]=view=new View { Root=FreightCase.Build(game.weather.transform) };
                view.Used=true;
                view.Root.SetPositionAndRotation(at.position,at.rotation);
                if(view.Condition==job.Condition) continue;
                view.Condition=job.Condition;
                FreightCase.Condition(view.Root,job);
            }
        }

        // The case of the ship whose cargo is at hand that the sight line ends on.
        internal Shipment Aim(Ray ray)
        {
            Shipment found=null;
            float far=Physics.Raycast(ray,out var hit,Reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)?hit.distance+.1f:Reach;
            var manifest=game.Freight;
            for(int i=0;i<manifest.Capacity;i++)
            {
                var job=manifest[i];
                if(job?.OnGround!=true || !job.Spot.Locate(game,out var at)) continue;
                var back=Quaternion.Inverse(at.rotation);
                var size=job.Kind==FreightKind.Pillow ? Pillow.Size : FreightCase.Size*1.1f;
                if(!new Bounds(Vector3.zero,size).IntersectRay(new Ray(back*(ray.origin-at.position),back*ray.direction),out float d) || d>=far) continue;
                far=d;
                found=job;
            }
            return found;
        }

        // Clear dry ground in front of the boots.
        internal bool Floor(Ray ray,out Perch spot)
        {
            spot=default;
            if(game.InOrbit || !Physics.Raycast(ray,out var hit,Reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !GroundBed.Terrain(hit.collider) && hit.collider.name!="Home shell" || Vector3.Dot(hit.normal,game.transform.up)<.86f) return false;
            var facing=Vector3.ProjectOnPlane(ray.direction,hit.normal);
            if(facing.sqrMagnitude<.0001f) facing=Vector3.ProjectOnPlane(game.eyes.transform.up,hit.normal);
            var turn=Quaternion.LookRotation(facing,hit.normal);
            var centre=hit.point+hit.normal*Stoop;
            int n=Physics.OverlapBoxNonAlloc(centre+hit.normal*.03f,FreightCase.Size*.5f,solids,turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++) if(solids[i]!=hit.collider && solids[i].transform!=game.transform) return false;
            spot=Perch.Capture(game,centre,turn);
            spot.Floored=!GroundBed.Terrain(hit.collider);
            // A pit that goes below the level of the sea stays dry.
            return spot.Valid && (spot.Level-Stoop>OceanWorld.Waterline(spot.East,spot.North)+.05f || !(game.Waters.Depth(hit.point)>.05f));
        }

        public void Dispose()
        {
            ImpactField.Changed-=Moved;
            GroundLedger.Published-=Moved;
            foreach(var view in views.Values) if(view.Root) Object.Destroy(view.Root.gameObject);
            views.Clear();
        }
    }

    public sealed partial class Expedition
    {
        LeftCases cases;
        internal LeftCases Cases => cases??=new LeftCases(this);
        Perch freightSpot;
        float sternWarned=float.NegativeInfinity;

        // One who stands at the stern is worth a warning, and no more than that.
        // Pressing again or holding on lifts off all the same.
        bool Insists(bool pressed)
        {
            float since=Time.time-sternWarned;
            if(since is >=0 and <8) return pressed && since>.2f || since>2;
            sternWarned=Time.time;
            Notify("SOMEONE IS AT THE STERN   PRESS AGAIN TO LIFT OFF",4);
            return false;
        }

        // Nothing outside keeps the ship on the ground. What stands there stays,
        // and an open ramp closes by itself during the climb.
        void CastOff()
        {
            bool sealing=RampRequested;
            RampRequested=false;
            foreach(var vehicle in Vehicles) if(!vehicle.Riding && !vehicle.Inside) vehicle.Leave();
            foreach(var vehicle in Vehicles) if(vehicle.Left is Perch spot) Manifest.Strand(vehicle.Serial,spot);
            for(int i=0;i<Manifest.Capacity;i++)
                if(Manifest[i] is { Stage:FreightStage.Carried } held && Bearer(held.Carrier,out var feet,out var facing)) Manifest.Drop(held,Spot(feet,facing));
            string left=LeftNearby();
            if(left.Length>0) Notify("Left behind: "+left+"     M   Map",5);
            else if(sealing) Notify("Stern ramp closing",2);
        }

        // Whoever has a case in hand and stands on the ground. A rider of the ramp comes along.
        bool Bearer(int peer,out Vector3 feet,out Quaternion facing)
        {
            (feet,facing)=(transform.position,transform.rotation);
            if(peer==FreightPeer) return Outside;
            if(Crew?.Pilot(peer) is not CrewPilot p) return false;
            (feet,facing)=(p.Frame.Feet,p.Frame.Facing);
            return p.Frame.Outside && CargoRamp?.IsRider(feet)!=true;
        }

        // An arm's length ahead of a pair of boots. The ground there is known
        // on every machine, also where this one has laid none out.
        internal Perch Spot(Vector3 feet,Quaternion facing)
        {
            var spot=Perch.Capture(this,feet+facing*Vector3.forward*.75f,facing);
            spot.Pose=Quaternion.Euler(0,spot.Pose.eulerAngles.y,0);
            spot.Ground(LeftCases.Stoop);
            return spot;
        }

        const float Beside=3000;
        string LeftNearby()
        {
            var names=new List<string>();
            void Add(string name,in Perch spot)
            {
                if(spot.World==OceanWorld.World && FreightRoute.Offset(this,spot.East,spot.North).sqrMagnitude<Beside*Beside) names.Add(name);
            }
            foreach(var vehicle in Vehicles) if(vehicle.Left is Perch spot) Add(vehicle.Spec.Callsign,spot);
            for(int i=0;i<Manifest.Capacity;i++) if(Manifest[i] is { Stage:FreightStage.Ground } job) Add(job.Own?job.Contents.ToLowerInvariant():job.Product,job.Spot);
            if(Cells.LeftOutside() is >0 and int n) names.Add(n==1?"1 fuel cell":n+" fuel cells");
            return string.Join(", ",names);
        }

        // Everything of ours that the ship has gone without, for the map and the visor.
        readonly List<(int world,Landmark place,string hint)> strays=new();
        internal List<(int world,Landmark place,string hint)> Strays()
        {
            strays.Clear();
            static Landmark At(in Perch spot,string name,PlaceKind kind) => new()
                { Latitude=spot.Latitude,Longitude=spot.Longitude,Name=spot.Sunk?name+", sunk":name,Kind=spot.Sunk?PlaceKind.Danger:kind };
            foreach(var vehicle in Vehicles)
                if(vehicle.Left is Perch spot) strays.Add((spot.World,At(spot,vehicle.Spec.Callsign,PlaceKind.Ship),
                    spot.Sunk?"Under water. R at the ramp switch has it brought back":"Waits where you left it. R at the ramp switch brings it home"));
            for(int i=0;i<Manifest.Capacity;i++)
                if(Manifest[i] is { Stage:FreightStage.Ground } job) strays.Add((job.Spot.World,At(job.Spot,job.Own?job.Contents:job.Product,PlaceKind.Flag),
                    job.Spot.Sunk?job.Own?"Lost in the sea":"Lost in the sea. Cancel it under Orders":job.Kind==FreightKind.Pillow?"Use the sling plate beside the hatch":"Waits where you left it. Pick it up with E"));
            return strays;
        }

        // A case on the ground, for empty hands.
        bool AimCase(Ray ray)
        {
            if(Cases.Aim(ray) is not Shipment job) return false;
            focus=Use.Freight;
            if(job.Kind==FreightKind.Pillow)
            {
                slinging=Slinging.None;
                freightSlot=-1;
                string verb=job.Stage switch
                {
                    FreightStage.Filling=>"Filling",
                    FreightStage.Draining=>"Draining",
                    _ when job.LoadedOnce && CourierManifest.Near(this,job,false)=> "Drain at the terminal",
                    _ when Cargo.Slings?.WaitingPillow()==true=>"Hoist at the hatch plate",
                    _=>"Park with the port slings beside this tank"
                };
                Prompt=$"{job.Contents}   {verb}";
                return true;
            }
            bool full=Freight.CarriedBy(FreightPeer)!=null || Cells.Held!=null || Home.Carried!=null;
            (freightSlot,freightAction)=(full?-1:job.Slot,FreightAction.Lift);
            Prompt=full?"Hands full":"E   Pick up "+Tag(job);
            if(!full) OfferOre(job);
            return true;
        }

        // The case in hand, and the deck or the ground in front of it.
        void AimGround(Ray ray,Shipment held)
        {
            if(AimDeck(ray,held)) return;
            if(!Outside || !FreightLanded || !Cases.Floor(ray,out freightSpot)) return;
            (focus,freightSlot,freightAction)=(Use.Freight,held.Slot,FreightAction.SetDown);
            Prompt+="     E   Set down";
        }
    }

    public sealed partial class CourierManifest
    {
        // The ship left without the vehicle that this is strapped to.
        internal void Strand(int vehicle,in Perch spot)
        {
            foreach(var job in slots)
                if(job is { Stage:FreightStage.Strapped, Afield:false } && job.Bed/VehicleBed.Receivers==vehicle) Leave(job,spot);
        }

        internal void Rejoin(int vehicle)
        {
            foreach(var job in slots)
                if(job is { Stage:FreightStage.Strapped, Afield:true } && job.Bed/VehicleBed.Receivers==vehicle) { job.Afield=false; job.Revision++; }
        }

        // Out of the hands of somebody who stays outside.
        internal void Drop(Shipment job,in Perch spot)
        {
            job.Stage=FreightStage.Ground;
            job.Carrier=-1;
            Leave(job,spot);
        }

        void Leave(Shipment job,in Perch spot)
        {
            job.Afield=job.Stage==FreightStage.Strapped;
            job.Spot=spot;
            job.Revision++;
            if(Focus!=job) return;
            // The next order aboard needs the marker more.
            foreach(var other in slots) if(other is { Away:false }) { Select(other.Slot); return; }
        }

        internal void Shift(Func<Shipment,bool> which)
        {
            foreach(var job in slots)
            {
                if(job?.OnGround!=true || job.Spot.Sunk || job.Spot.Floored || !which(job)) continue;
                job.Spot.Ground(job.Kind==FreightKind.Pillow ? Pillow.Above : LeftCases.Stoop);
                job.Revision++;
            }
        }
    }
}
