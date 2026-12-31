using System;
using System.Collections.Generic;
using UnityEngine;
using Lack=Heliopause.ShipAir.Cause;
using Control=Heliopause.ShipAir.Control;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    // The rooms of a ship seen from above, nose up, with their air, their doors and the holes in the hull.
    public sealed partial class Avionics
    {
        // The two hulls without a table. The lounge, the helm, the lobby, the washroom and the engine room of the Kestrel.
        static readonly Rect[] cutterRooms={ new(-3.3f,-1.36f,6.6f,9.4f), new(-2.3f,8.04f,4.6f,2.9f), new(-1.25f,-5.45f,3.8f,4.09f),
            new(-3.55f,-5.45f,2.2f,3.9f), new(-2.1f,-9.3f,4.2f,3.7f) };
        static readonly Rect[] surveyorRooms={ new(-1.62f,-4.4f,3.24f,7.8f), new(-1.62f,-3.9f,.85f,1.6f), new(-.95f,-5.8f,1.9f,1.3f) };

        // Where the drawing stands on the page, in its millimetres.
        const float RowTop=55, RowStep=38;

        ShipType drawn;
        readonly List<(Room room,Rect box)> floors=new();
        readonly List<Room> rows=new();
        Rect hull;

        void Survey(ShipType ship)
        {
            if(drawn==ship) return;
            drawn=ship;
            floors.Clear();
            rows.Clear();
            void Add(Vector3 at,Rect box) => floors.Add((ship.Air.At(at),box));
            if(ship.Plan!=null)
            {
                foreach(var space in ShipPlan.Load(ship.Plan).rooms)
                    foreach(var box in space.boxes)
                        Add(box.center,new(box.center.x-box.size.x*.5f,box.center.z-box.size.z*.5f,box.size.x,box.size.z));
            }
            else foreach(var box in ship==ShipType.Kestrel ? cutterRooms : surveyorRooms) Add(new(box.center.x,1,box.center.y),box);
            // A small room lies on the plan of the large one that it is built into.
            floors.Sort((a,b)=>(a.room==Room.Cabin?0:1).CompareTo(b.room==Room.Cabin?0:1));
            hull=floors[0].box;
            foreach(var (_,box) in floors)
                hull=Rect.MinMaxRect(Mathf.Min(hull.xMin,box.xMin),Mathf.Min(hull.yMin,box.yMin),Mathf.Max(hull.xMax,box.xMax),Mathf.Max(hull.yMax,box.yMax));
            for(var room=Room.Cabin;room<=Room.WetRoom;room++) if(floors.Exists(f=>f.room==room)) rows.Add(room);
            rows.Sort((a,b)=>Middle(b).y.CompareTo(Middle(a).y));
        }

        Vector2 Middle(Room room)
        {
            Rect largest=default;
            foreach(var (of,box) in floors) if(of==room && box.width*box.height>largest.width*largest.height) largest=box;
            return largest.center;
        }

        string RoomName(Room room) => room switch
        {
            Room.Cabin=>Swift?"HELM":"CABIN",
            Room.Engineering=>game.ObservedHull.Plan!=null?"LOCK":"ENGINE",
            Room.WetRoom=>game.ObservedHull==ShipType.Heron?"STORE":game.ObservedHull.UtilityRoom?"UTILITY":"WASH",
            _=>Airy?"DRILL":Swift?"CABIN":"CARGO"
        };

        (string word,Color tint) RoomState(Room room)
        {
            var air=game.Atmosphere;
            float pressure=air.Pressure(room), oxygen=air.Oxygen(room);
            // An open door empties a room whatever else is broken in it. The hole keeps its mark.
            if(air.Exposed(room)) return ("OPEN",Gold);
            if(air.Leaking(room)) return ("LEAK",Red);
            if(!air.Pumping(room)) return ("NOT PUMPED",Gold);
            return pressure<ShipAir.Standard-1 || oxygen<99 ? ("FILLING",Cyan) : ("OK",White);
        }

        string OpenWay => game.SideHatchOpen ? "SIDE DOOR OPEN" : game.Skylight is { Aperture: >0 } ? "ROOF WINDOW OPEN" :
            game.RampUnsealed ? "STERN OPEN" : "AIR LET OUT FOR THE DOOR";

        // One line, why a room does not fill.
        string AirFault(out Color tint)
        {
            tint=Gold;
            var air=game.Atmosphere;
            foreach(var room in rows)
            {
                // The drill room is always open to the outside.
                if(Airy && room==Room.Cargo) continue;
                switch(air.Why(room,game.Power.Live,game.systems.IsOn("Ventilation"),game.damage.Integrity>0))
                {
                    case Lack.Switch: return game.systems.IsOn("Heater") ? "VENTILATION OFF" : "FAN + HEATING OFF";
                    case Lack.Door: return OpenWay;
                    case Lack.Leak:
                        tint=Red;
                        var hole=game.damage.StrongestLeak;
                        return $"{LeakAlert(hole)} IN THE {RoomName(game.ObservedHull.Air.At(hole.Point))}";
                    case Lack.Power: return "NO POWER";
                    case Lack.Pump: return "PUMP DAMAGED";
                }
            }
            return null;
        }

        float Stroke(Control control) => control switch
        {
            Control.Hatch=>game.HatchAperture,
            Control.Ramp=>game.Skylight?.Aperture ?? (game.RampUnsealed?1:0),
            Control.Engineering=>game.Bay.Door.Aperture,
            Control.Cargo=>game.Bay.CargoDoor?.Aperture ?? 0,
            _=>game.joinery.WetAperture
        };

        // The opening of a door on the plan, or nothing where the ship has none to draw.
        Rect? Leaf(in ShipAir.Door door)
        {
            var ship=game.ObservedHull;
            string name=door.Leaf ?? (door.Control==Control.Ramp && ship==ShipType.Swift ? RoofWindow.Leaf : null);
            Vector3 at=door.Sill, size=door.Control==Control.Engineering ? new(1.7f,0,.1f) : new(.1f,0,1.2f);
            if(ship.Plan!=null)
            {
                if(name==null) return null;
                var opening=ShipPlan.Load(ship.Plan).Door(name);
                (at,size)=(opening.center,opening.size);
            }
            else if(door.Control==Control.Hatch) at=new(ship==ShipType.Kestrel?KestrelWalk.Seal:1.7f,0,ship.Entry.Z);
            return new(at.x-size.x*.5f,at.z-size.z*.5f,size.x,size.z);
        }

        void Rooms(Panel p)
        {
            Survey(game.ObservedHull);
            // The Heron desk crosses the glass below y=-80 on the left.
            bool heron=drawn==ShipType.Heron;
            Rect planField=heron ? new(-232,-48,76,132) : new(-232,-80,76,164);
            float scale=Mathf.Min(planField.width/hull.width,planField.height/hull.height);
            Vector2 On(float x,float z) => planField.center+(new Vector2(x,z)-hull.center)*scale;
            void Box(Rect r,float grow,Color tint)
            {
                var at=On(r.center.x,r.center.y);
                float wide=r.width*scale+grow;
                p.Bar(at.x-wide*.5f,at.y,wide,r.height*scale+grow,tint);
            }

            foreach(var (room,box) in floors) if(room==Room.Cabin) Box(box,2.5f,Muted);
            foreach(var (room,box) in floors)
            {
                if(room!=Room.Cabin) Box(box,2.5f,Muted);
                Box(box,-1,RoomState(room) is { word: not "OK" } state ? Color.Lerp(CabinLight.Hull,state.tint,.35f) : Grid);
            }
            foreach(var door in game.ObservedHull.Air.Doors)
            {
                if(Leaf(door) is not Rect leaf) continue;
                bool open=Stroke(door.Control)>0, roof=door.Control==Control.Ramp && Swift;
                if(roof && !open) continue;
                Box(leaf,open?5:2.5f,open?Gold:Cyan);
            }
            // Holes and the foam in them stand on the skin, a little outside of the rooms.
            Vector2 Spot(Vector3 at) => On(Mathf.Clamp(at.x,hull.xMin-.2f,hull.xMax+.2f),Mathf.Clamp(at.z,hull.yMin-.2f,hull.yMax+.2f));
            bool foamed=false;
            foreach(var foam in game.Foam.All)
            {
                if(foam.Ship!=FoamClump.Mine || !foam.Seal.Any || foam.Stitched) continue;
                foamed=true;
                p.Circle(Spot(foam.Seal.Hole.Point),4,2.5f,Cyan);
            }
            foreach(var hole in game.damage.Leaks)
            {
                var at=Spot(hole.Point+game.damage.Carried(hole));
                p.Circle(at,2,4,Red);
                p.Circle(at,7,1.8f,Red);
            }

            p.Text(-122,76,"kPa",15,Muted,true);
            p.Text(-71,76,"O2",15,Muted,true);
            p.Text(-24,76,game.Settings.celsius?"°C":"°F",15,Muted,true);
            float y=RowTop;
            foreach(var room in rows)
            {
                float pressure=game.Atmosphere.Pressure(room), oxygen=game.Atmosphere.Oxygen(room), celsius=game.Atmosphere.Celsius(room);
                var (word,tint)=RoomState(room);
                p.Bar(-148,y-3,3,31,tint);
                p.Text(-140,y,RoomName(room),16,White,false,48);
                p.Text(-48,y,word,15,tint,true,84);
                p.Text(-122,y-17,$"{pressure:0}",16,pressure<80?Gold:White,true);
                p.Text(-71,y-17,$"{oxygen:0}%",16,oxygen<85?Gold:White,true);
                p.Text(-24,y-17,$"{(game.Settings.celsius?celsius:celsius*1.8f+32):0}°",16,celsius is <5 or >35?Gold:White,true);
                y-=RowStep;
            }
            string line=AirFault(out var color);
            if(line==null && game.HoldCaution is string caution) line=caution;
            if(line==null && !game.systems.IsOn("Heater")) line="HEATING OFF";
            if(line==null && foamed) (line,color)=("HOLE SEALED WITH FOAM",Cyan);
            if(line!=null) p.Text(-117,heron?-70:-96,line,16,color,true,224);
        }
    }
}
