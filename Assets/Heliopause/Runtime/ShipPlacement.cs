using System;
using UnityEngine;

namespace Heliopause
{
    public static partial class Journey
    {
        // Same order as the old F4 choices. The unmodelled Surveyor stays out of the list.
        internal static ShipType ShipChoice(int i) => i switch
        {
            0=>ShipType.Swift, 1=>ShipType.Kestrel, 2=>ShipType.Dray, 3=>ShipType.Turnstone, 4=>ShipType.Heron,
            _=>throw new ArgumentOutOfRangeException(nameof(i))
        };

        // A placed ship and the one left beside it can both be boarded away from home.
        internal static bool PlacedPair(Expedition game,ShipRecord other) =>
            !string.IsNullOrEmpty(other.Placement) ||
            !string.IsNullOrEmpty(game.Crew.Active?game.Crew.HostPlacement:placement);

        static string EditableFleet(Expedition game,out ShipRecord[] fleet)
        {
            var crew=game.Crew;
            fleet=null;
            if(crew.Active && !crew.IsHost) return "Only the host can change the fleet.";
            if(game.AtTitle || game.Lost || game.Boarding || game.TestFlight || crew.Connecting || crew.Visiting ||
                !crew.Active && (game!=owner || !Solo(game))) return "Wait until your flight resumes.";
            fleet=(crew.Active?crew.HostFleet:parked)??Array.Empty<ShipRecord>();
            return null;
        }

        // As with a shipyard delivery, publish only after the whole flight is on disk.
        static bool SaveFleet(Expedition game,ShipRecord[] next)
        {
            if(game.Crew.Active)
            {
                // Keep the last shipyard receipt even if the order is still in the solo save.
                if(!game.Crew.ParkDelivery(next,null)) return false;
            }
            else
            {
                var previous=parked;
                bool saved=false;
                try
                {
                    parked=next;
                    Save(game);
                    saved=store.Problem==null;
                }
                finally { if(!saved) parked=previous; }
                if(!saved) return false;
            }
            game.Crew.SetParked(next);
            return true;
        }

        internal static string PlaceShip(Expedition game,ShipType type,Place point,float heading,out string key)
        {
            key=null;
            var reason=ShipSite(game,type,point,heading,out var port,out var fleet);
            if(reason!=null) return reason;
            var next=new ShipRecord[fleet.Length+1];
            fleet.CopyTo(next,0);
            var ship=new ShipRecord {
                Ship=type.Id, Placement=Guid.NewGuid().ToString("N"), Port=port,
                Charge=PowerSupply.CapacityKWh, Integrity=100, Pressure=(float)ShipAir.Standard,
                Air=new ShipAir().Capture(), Tanks=WaterState.Full,
                Strikes=Array.Empty<HullDamage.StrikeRecord>(), Cargo=Array.Empty<Shipment>()
            };
            next[fleet.Length]=ship;
            if(!SaveFleet(game,next)) return "Could not save the new ship.";
            key=ship.Placement;
            return null;
        }

        // The window supplies the distance to the first obstruction along the aim ray.
        internal static string PlacedShipAt(Expedition game,Ray ray,float distance)
        {
            if(EditableFleet(game,out var fleet)!=null) return null;
            string key=null;
            foreach(var ship in fleet)
            {
                var type=ShipType.Find(ship.Ship);
                if(type?.Gear==null) continue;
                var mark=ship.Port;
                var spot=new Place(mark.World,mark.East,mark.North,mark.Deck);
                if(!CrewCoordinates.Relative(game.Berth,spot,out var at,out var basis)) continue;
                var inverse=Quaternion.Inverse(basis*mark.Pose);
                var local=new Ray(inverse*(ray.origin-at),inverse*ray.direction);
                var box=new Bounds(Vector3.up*(type.Gear.Feet[0].y+type.Size.y*.5f),type.Size);
                if(!box.IntersectRay(local,out float reach) || reach>distance) continue;
                distance=reach;
                key=ship.Placement;
            }
            return key;
        }

        internal static string RemoveShip(Expedition game,string key,bool confirmed,out bool ask)
        {
            ask=false;
            var reason=EditableFleet(game,out var fleet);
            if(reason!=null) return reason;
            // Active ships (including guests) are never in this list. Never match by type or index.
            int index=string.IsNullOrEmpty(key)?-1:Array.FindIndex(fleet,s=>s.Placement==key);
            if(index<0) return "Choose a parked ship you placed.";
            var ship=fleet[index];
            // A ship that has flown may have loose belongings or work in progress.
            if(!confirmed && (ship.Now.Present || ship.Cargo?.Length>0 || ship.Stores?.Length>0 ||
                ship.Closet?.Length>0 || ship.Cells?.Length>0 || ship.Trike.Present || ship.Drover.Present ||
                ship.ParkedDrill.Attached || ship.ParkedDrill.Grams>0 || ship.Vessel.Present || ship.Printing!=0))
            {
                ask=true;
                return "Remove this ship and everything in it?";
            }
            var next=new ShipRecord[fleet.Length-1];
            Array.Copy(fleet,next,index);
            Array.Copy(fleet,index+1,next,index,next.Length-index);
            return SaveFleet(game,next)?null:"Could not save the change. Ship kept.";
        }

        // Four parked plus the active ship held 7.7 ms at p95 on apm2, but rebuilding
        // the row already took 0.83 s (hp-ievxm). Keep larger saved fleets intact.
        const int CreativeParkingLimit=4;

        // Heading in degrees from north. Preview and commit use the same ground and clearance checks.
        internal static string ShipSite(Expedition game,ShipType type,Place point,float heading,out Mooring port) =>
            ShipSite(game,type,point,heading,out port,out _);

        static string ShipSite(Expedition game,ShipType type,Place point,float heading,out Mooring port,out ShipRecord[] fleet)
        {
            port=default;
            var reason=EditableFleet(game,out fleet);
            if(reason!=null) return reason;
            if(fleet.Length>=CreativeParkingLimit)
                return $"Flight parking full. {fleet.Length} ships parked. Creative limit is {CreativeParkingLimit}.";
            if(type?.Gear==null || !float.IsFinite(heading)) return "Choose a ship and a direction.";
            var here=game.Berth;
            if(here.Orbit || here.InTransfer || point.World!=here.World ||
                !OceanWorld.TryLand(point.East,point.North,out _,out var normal) ||
                !OceanWorld.TryGround(point.East,point.North,out float ground) || Math.Abs(point.Level-ground)>1)
                return "Aim at dry ground.";
            if(normal.y<.985f) return "Choose a gentler slope.";
            var pose=Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.Euler(0,heading,0);
            var gear=type.Gear;
            // TryLand's deck belongs to the current ship. Fit the chosen ship's loaded feet instead.
            float deck=ground-gear.Feet[0].y/normal.y;
            var centre=new Place(point.World,point.East,point.North,deck);
            foreach(var foot in gear.Feet)
            {
                var at=centre.Tread(pose*foot);
                if(!OceanWorld.TryGround(at.East,at.North,out float y)) return "All four feet need dry ground.";
                float gap=(float)at.Level-y;
                if(gap>gear.UnloadedTravel || gap<gear.LoadedStop) return "The ground is too uneven for the landing gear.";
            }
            port=new Mooring { World=point.World, East=point.East, North=point.North, Deck=deck, Pose=pose };
            if(!port.Valid || !CrewCoordinates.Relative(here,centre,out var origin,out var basis))
                return "Aim closer.";
            var turn=basis*pose;
            // Reject ridges under the belly, even when all four shoes have support.
            for(int i=-1;i<=1;i++)
            for(int j=-2;j<=2;j++)
            {
                var sample=centre.Tread(pose*new Vector3(i*type.Size.x*.4f,gear.Feet[0].y,j*type.Size.z*.2f));
                if(OceanWorld.TryGround(sample.East,sample.North,out float level) && level>sample.Level+.3f)
                    return "Choose flatter ground under the hull.";
            }
            var half=type.Size*.5f+new Vector3(1,.5f,1);
            var box=origin+turn*Vector3.up*(gear.Feet[0].y+half.y);
            var inverse=Quaternion.Inverse(turn);
            bool Inside(Vector3 p,float margin)
            {
                var local=inverse*(p-box);
                return Mathf.Abs(local.x)<half.x+margin && Mathf.Abs(local.y)<half.y+margin && Mathf.Abs(local.z)<half.z+margin;
            }
            if(Inside(Vector3.zero,game.Hull.Reach)) return "Leave room for your ship.";
            if(Inside(game.transform.position,1)) return "Step clear of the landing area.";
            foreach(var ship in fleet)
            {
                var mark=ship.Port;
                var spot=new Place(mark.World,mark.East,mark.North,mark.Deck);
                if(CrewCoordinates.Relative(here,spot,out var at,out _) && Inside(at,ShipType.Find(ship.Ship)?.Reach??18))
                    return "Leave room for the parked ship.";
            }
            if(game.Crew.Active) foreach(var pilot in game.Crew.Pilots)
            {
                if(pilot==game.Crew.Me || !pilot.Heard) continue;
                if(CrewCoordinates.Drawn(here,pilot.Frame,out var at,out _) && Inside(at,pilot.Hull.Reach))
                    return "Leave room for the other ship.";
                if(pilot.Aboard==game.Crew.LocalPeer) at=pilot.Frame.Feet;
                else if(game.Crew.DeckPose(pilot.Aboard,out at,out var facing)) at+=facing*pilot.Frame.Feet;
                else continue;
                if(Inside(at,1)) return "Someone is in the landing area.";
            }
            foreach(var hit in Physics.OverlapBox(box,half,turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(hit.name=="Fractured basalt" || !GroundBed.Terrain(hit)) return "Clear the landing area first.";
            return null;
        }
    }
}
