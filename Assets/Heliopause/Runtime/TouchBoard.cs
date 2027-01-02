using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // What the touch plates in the rooms of a ship do. A plate names its fields
    // with the words of the table below, in the plan of the ship or in
    // KestrelPlates. Each word is one function, and a function has one state
    // however many plates show it, for the captain and for a guest.
    internal sealed class TouchBoard
    {
        // The lamps of the room that a ship is lived in: off, night, full.
        internal const string Room="Room lamps";

        static (Sign sign,string act) Use(string word) => word switch
        {
            "lamps"=>(Sign.Lamps,Room), "lamps toilet" or "lamps store"=>(Sign.Lamps,"Washroom"), "lamps galley"=>(Sign.Light,"Galley"),
            "lamps table"=>(Sign.Light,"Chart"), "lamps lock"=>(Sign.Lamps,"Deck"), "lamps cab"=>(Sign.Lamps,"Cab"),
            "reading"=>(Sign.Reading,"Reading"), "porch"=>(Sign.Porch,"Porch"),
            "head lamps"=>(Sign.HeadLamps,"Landing"), "work lamps"=>(Sign.WorkLamps,"Work"), "hold lamps"=>(Sign.HoldLamps,"Hold"),
            "fan"=>(Sign.Fan,"Ventilation"), "heat"=>(Sign.Heat,"Heater"), "screens"=>(Sign.Screens,"Instruments"),
            "tap"=>(Sign.Tap,"Tap"), "basin"=>(Sign.Tap,"Basin tap"), "basin heat"=>(Sign.HeatWater,"Basin heater"),
            "water"=>(Sign.Water,"Shower"), "water heat"=>(Sign.HeatWater,"Shower temperature"), "flush"=>(Sign.Flush,"Flush"),
            "hob fore"=>(Sign.HobFore,"Forward hob"), "hob aft"=>(Sign.HobAft,"Aft hob"),
            "gear"=>(Sign.Gear,"Gear"), "reactor"=>(Sign.Reactor,"Reactor"), "engines"=>(Sign.Engine,"Engine"),
            "drive"=>(Sign.Drive,"Drive"), "ramp"=>(Sign.Ramp,"Ramp"), "wipers"=>(Sign.Wipers,"Wipers"),
            "slings in"=>(Sign.SlingIn,"Slings in"), "slings out"=>(Sign.SlingOut,"Slings out"),
            _=>throw new System.IO.InvalidDataException($"No touch plate knows '{word}'. See TouchBoard.Use")
        };

        sealed class Spot
        {
            internal TouchPlate Plate;
            internal string[] Acts;
        }

        readonly Expedition game;
        readonly List<Spot> spots=new();

        internal TouchBoard(Expedition game) => this.game=game;

        internal static Sign[] Signs(string[] fields) => Array.ConvertAll(fields,f=>Use(f).sign);
        internal static string[] Acts(string[] fields) => Array.ConvertAll(fields,f=>Use(f).act);

        internal static TouchPlate Build(Transform frame,ShipPlan.Plate p,bool live,TouchPlate.Make make=TouchPlate.Make.Plate) =>
            new(frame,p.center,p.normal,p.up.sqrMagnitude>.1f ? p.up : Vector3.up,Signs(p.fields),live,p.pane ? TouchPlate.Make.Light : make);

        internal void Fit(ShipPlan.Plate[] plates,Func<string,Transform> body,TouchPlate.Make make=TouchPlate.Make.Plate)
        {
            foreach(var p in plates) spots.Add(new Spot{ Plate=Build(body(p.body),p,true,make),Acts=Acts(p.fields) });
            Tick();
        }

        // ---------------------------------------------------------------- state

        internal bool On(string act) => act switch
        {
            Room=>game.systems.IsOn("Cabin"), "Drive"=>!game.Bay.Isolated, "Reactor"=>game.Power.Reactor?.Enabled==true,
            "Engine"=>game.EngineOn, "Gear"=>game.GearDown, "Ramp"=>game.ObservedRamp is { Safe:false },
            "Wipers"=>game.systems.Panel?.Wipers==true, "Slings in"=>game.Cargo.Slings?.Working==1, "Slings out"=>game.Cargo.Slings?.Working==-1, _=>game.systems.IsOn(act)
        };

        TouchPlate.State Level(string act)
        {
            if(act!="Reactor" && !game.Power.Live) return TouchPlate.State.Dead;
            if(act==Room && !On(act)) return game.systems.IsOn("Night") ? TouchPlate.State.Half : TouchPlate.State.Off;
            if(act=="Shower temperature") return TouchPlate.State.Off+game.systems.Heat;
            if(act=="Engine" && game.Starting || act=="Ramp" && game.ObservedRamp is { Moving:true }) return TouchPlate.State.Moving;
            if(act is "Slings in" or "Slings out") return On(act) ? TouchPlate.State.Moving : act=="Slings out" && game.Cargo.Slings?.Hung>0 ? TouchPlate.State.On : TouchPlate.State.Off;
            return On(act) ? TouchPlate.State.On : TouchPlate.State.Off;
        }

        // The same for a friend's ship, as far as his switches are known.
        internal static TouchPlate.State Level(string act,Func<string,bool> on)
        {
            if(act==Room) return on("Cabin") ? TouchPlate.State.On : on("Night") ? TouchPlate.State.Half : TouchPlate.State.Off;
            return on(act) ? TouchPlate.State.On : TouchPlate.State.Off;
        }

        internal string Label(string act)
        {
            if(game.Hull==ShipType.Swift && game.Seat==Expedition.Station.Walking)
            {
                if(act==Room) return game.systems.NextRoomLight switch
                {
                    CabinSystems.RoomLight.Full=>"E   Set cabin lights to full",
                    CabinSystems.RoomLight.Night=>"E   Set cabin lights to night",
                    _=>"E   Turn off cabin lights"
                };
                if(act=="Reading") return On(act) ? "E   Turn off reading lamp" : "E   Turn on reading lamp";
            }
            string state=On(act) ? "ON" : "OFF";
            return act switch
            {
                Room=>(game.Hull.Air.Airy || game.Hull==ShipType.Heron ? "Cab lamps    " : game.Hull.Plan!=null ? "Cell lamps    " : "Cabin lamps    ")+(On(act) ? "FULL" : game.systems.IsOn("Night") ? "NIGHT" : "OFF"),
                "Drive"=>"Drive circuit    "+(On(act) ? "CLOSED" : "OPEN"),
                "Engine" when game.Hull==ShipType.Swift && game.Seat==Expedition.Station.Walking=>"Sit to control engines",
                "Reactor"=>"Reactor    "+state, "Engine"=>game.EngineOn ? "Cut engines" : "Start engines",
                "Gear"=>game.GearDown ? "Raise landing gear" : "Lower landing gear", "Ramp"=>On(act) ? "Raise the stern ramp" : "Lower the stern ramp",
                "Wipers"=>"Wipers    "+state,
                "Slings in"=>On(act) ? "E   Stop" : "E   Take in cargo beside her", "Slings out"=>On(act) ? "E   Stop" : "E   Lower the cargo",
                "Landing"=>"Head lamps    "+state, "Work"=>"Work lamps    "+state, "Hold"=>"Hold lamps    "+state,
                "Deck"=>(game.Hull.Plan!=null ? "Lock lamps    " : "Floor lamps    ")+state, "Porch"=>"Porch lamps    "+state,
                "Cab"=>"Cab lamps    "+state, "Cabin"=>"Cabin lamps    "+state, "Chart"=>(game.ObservedHull==ShipType.Heron ? "Bench lamp    " : "Table lamp    ")+state, "Reading"=>"Reading lamp    "+state,
                "Washroom"=>(game.ObservedHull==ShipType.Heron ? "Store lamp    " : game.ObservedHull.UtilityRoom ? "Utility lamps    " : "Washroom lamps    ")+state, "Galley"=>(game.Hull.Air.Airy ? "Workshop lamps    " : "Galley lamps    ")+state, "Ventilation"=>"Fan    "+state,
                "Heater"=>"Heating    "+state, "Instruments"=>"Screens    "+state, "Basin heater"=>"Warm water    "+state, _=>null
            };
        }

        // ----------------------------------------------------------------- hand

        // What only the board can work. False leaves it to the circuits.
        internal bool Work(string act,bool seated)
        {
            switch(act)
            {
                case "Engine": case "Gear":
                    if(seated || act=="Gear" && game.Hull==ShipType.Swift) game.HelmAction(act);
                    break;
                case "Ramp": if(seated) game.HelmAction(act); else game.ToggleCargoRamp(); break;
                case "Drive": game.Bay.Isolate(); break;
                case "Reactor": game.Bay.ToggleReactor(false); break;
                case "Wipers": game.systems.Panel?.Wipe(); break;
                default: return false;
            }
            return true;
        }

        (Spot spot,int field) Find(Ray ray,float slack)
        {
            Spot found=null;
            int field=-1;
            float reach=slack<.01f ? 1.5f : Expedition.HandReach;
            foreach(var spot in spots)
            {
                int under=spot.Plate.Under(ray,reach,slack,out float d);
                if(under<0) continue;
                (found,field,reach)=(spot,under,d);
            }
            return (found,field);
        }

        // The function under the eye of somebody who stands in the room.
        internal string Target(Ray ray) => Find(ray,.02f) is ({ } spot,int field) ? spot.Acts[field] : null;

        internal string PointAt(Ray ray,bool click)
        {
            if(game.Crew?.Visiting==true || Find(ray,.004f) is not ({ } spot,int field)) return null;
            string act=spot.Acts[field];
            if(click)
            {
                TouchPlate.Press(ray,.004f);
                if(!Work(act,true))
                {
                    bool was=On(act);
                    game.systems.Toggle(act);
                    if(On(act)!=was || act==Room) game.SwitchSound(On(act));
                }
            }
            return game.systems.Describe(act);
        }

        internal Vector3? ControlPosition(string act)
        {
            foreach(var spot in spots)
            {
                int field=Array.IndexOf(spot.Acts,act);
                if(field>=0) return spot.Plate.Middle(field);
            }
            return null;
        }

        // Where the pad's pointer may rest.
        internal void Marks(Camera camera,List<Vector2> marks)
        {
            foreach(var spot in spots)
                for(int i=0;i<spot.Acts.Length;i++)
                {
                    var at=spot.Plate.Middle(i);
                    if((at-camera.transform.position).sqrMagnitude>1.5f*1.5f) continue;
                    var point=camera.WorldToScreenPoint(at);
                    if(point.z>0 && camera.pixelRect.Contains(point)) marks.Add(point);
                }
        }

        internal void Tick()
        {
            foreach(var spot in spots)
                for(int i=0;i<spot.Acts.Length;i++) spot.Plate.Set(i,Level(spot.Acts[i]));
        }
    }
}
