using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The switches, levers and gauges that a hull with a plan has in its rooms.
    // Each does what the same switch does elsewhere in the ship, so a lamp has one
    // state however many ways there are to reach it. What has no machine behind it
    // yet offers nothing to the hand.
    internal sealed class DrayPanel
    {
        sealed class Spot
        {
            internal string Body, Act;
            internal Transform Frame;
            internal Vector3 Grip;
            // Degrees or metres when it is the other way than the parked ship has it.
            internal float Throw;
            internal bool Rests;
            internal float Shown;
        }

        // Every touch in DrayPlan.json that works something. Rests is the state in
        // which the switch lies as it was modelled.
        static readonly (string touch,string act,bool rests)[] works={
            ("Lamps head","Landing",true), ("Overhead head","Landing",true), ("Lamps work","Work",true), ("Overhead work","Work",true),
            ("Overhead boom","Work",true), ("Lamps hold","Hold",true), ("Lamps lock","Deck",true), ("Bench lamp","Deck",true), ("Overhead cab","Cab",true),
            ("Cell lamps switch","Cabin",true), ("Night lamps switch","Cabin",true), ("Galley lamp","Galley",true), ("Table lamp","Chart",true),
            ("Reading lamp","Reading",true), ("Toilet lamp, outside","Washroom",true), ("Toilet lamp, inside","Washroom",true),
            ("Fan switch","Ventilation",true), ("Cab heat","Heater",false), ("Panel light","Instruments",true),
            ("Circuit cabin","Cabin",true), ("Circuit hold","Hold",true), ("Circuit drive","Drive",true), ("Main switch","Reactor",true),
            ("Start core","Reactor",true), ("Start port","Engine",false), ("Start stbd","Engine",false),
            ("Leg lever","Gear",true), ("Ramp switch","Ramp",false), ("Overhead wiper","Wipers",false), ("Hoist pendant","Crane",true)
        };

        // Needles go round 240 degrees for one and two thirds of an atmosphere.
        const float Dial=240/168f;
        static readonly string[] needles={"Outside pressure","Lock pressure","Hold door, hold side","Hold door, lock side","Cell door, lock side","Cell door, crew side","Oxygen","Water tank","Board core"};

        readonly Expedition game;
        readonly ShipRig rig;
        readonly List<Spot> spots=new();
        readonly float[] shown=new float[needles.Length];
        bool wipers;
        float sweep;

        internal DrayPanel(Expedition game,ShipRig rig)
        {
            this.game=game;
            this.rig=rig;
            foreach(var (name,act,rests) in works)
            {
                var touch=rig.Plan.Find(rig.Plan.touch,t=>t.name==name,name);
                // Rockers in a wall belong to the cab and do not move by themselves.
                bool moves=touch.body!="" && touch.body!="Cab" && act is not ("Reading" or "Crane");
                var body=moves ? rig.Plan.Find(rig.Plan.bodies,b=>b.name==touch.body,touch.body) : null;
                spots.Add(new Spot{ Body=moves ? touch.body : null,Act=act,Frame=rig.Body(touch.body),Grip=touch.grip,
                    Throw=body==null ? 0 : body.name=="Cab heat" ? 120 : body.max!=0 ? body.max : body.min,Rests=rests });
            }
        }

        bool On(string act) => act switch
        {
            "Drive"=>!game.Bay.Isolated, "Reactor"=>game.Power.Reactor?.Enabled==true, "Engine"=>game.EngineOn, "Gear"=>game.GearDown,
            "Ramp"=>game.ObservedRamp is { Safe:false }, "Wipers"=>wipers, "Crane"=>true, _=>game.systems.IsOn(act)
        };

        string Label(string act)
        {
            string state=On(act) ? "ON" : "OFF";
            return act switch
            {
                "Drive"=>"Drive circuit    "+(On(act) ? "CLOSED" : "OPEN"),
                "Reactor"=>"Reactor    "+state, "Engine"=>game.EngineOn ? "Cut engines" : "Start engines",
                "Gear"=>game.GearDown ? "Raise the legs" : "Lower the legs", "Ramp"=>On(act) ? "Raise the stern ramp" : "Lower the stern ramp",
                "Wipers"=>"Wipers    "+state, "Crane"=>game.Rack.Crane is DrayCrane crane ? "Send the crane to the "+crane.Name(crane.Next) : null,
                "Landing"=>"Head lamps    "+state, "Work"=>"Work lamps    "+state, "Hold"=>"Hold lamps    "+state, "Deck"=>"Lock lamps    "+state,
                "Cab"=>"Cab lamps    "+state, "Cabin"=>"Cell lamps    "+state, "Chart"=>"Table lamp    "+state, "Reading"=>"Reading lamp    "+state,
                "Washroom"=>"Toilet lamp    "+state, "Galley"=>"Galley lamp    "+state, "Ventilation"=>"Fan    "+state,
                "Heater"=>"Heating    "+state, "Instruments"=>"Screens    "+state, _=>null
            };
        }

        // The control nearest to the sight line. Switches in a row are a thumb apart,
        // so the seated pilot has to point better than somebody who walks past.
        Spot Aim(Ray ray,bool seated)
        {
            Spot best=null;
            float near=seated ? .034f : .075f, reach=seated ? 1.5f : 1.9f;
            foreach(var spot in spots)
            {
                var to=spot.Frame.TransformPoint(spot.Grip)-ray.origin;
                float along=Vector3.Dot(to,ray.direction);
                if(along<.12f || to.sqrMagnitude>reach*reach) continue;
                float off=(to-ray.direction*along).magnitude;
                if(off>=near) continue;
                if(Physics.Raycast(ray.origin,to.normalized,out var hit,to.magnitude-.16f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                    hit.collider.transform!=game.transform) continue;
                near=off;
                best=spot;
            }
            return best;
        }

        internal string PointAt(Ray ray,bool click,bool seated)
        {
            if(game.Crew?.Visiting==true || Aim(ray,seated) is not Spot spot) return null;
            string act=spot.Act;
            // The seat's own controls answer to the seat.
            if(!seated && act is "Engine" or "Gear") return Label(act)+"    from the helm";
            if(click) Work(act,seated);
            return Label(act);
        }

        void Work(string act,bool seated)
        {
            switch(act)
            {
                case "Engine": case "Gear": game.HelmAction(act); break;
                case "Ramp": if(seated) game.HelmAction(act); else game.ToggleCargoRamp(); break;
                case "Drive": game.Bay.Isolate(); break;
                case "Reactor": game.Bay.ToggleReactor(false); break;
                case "Wipers": if(game.Power.Live) { wipers=!wipers; game.SwitchSound(wipers); } break;
                case "Crane": if(game.Power.Live && game.Rack.Crane is DrayCrane crane) { crane.Send(crane.Next); game.SwitchSound(true); } break;
                default:
                    game.systems.Toggle(act);
                    if(seated) game.SwitchSound(game.systems.IsOn(act));
                    break;
            }
        }

        // Where the pad's pointer may rest.
        internal void Marks(Camera camera,List<Vector2> marks)
        {
            foreach(var spot in spots)
            {
                var at=spot.Frame.TransformPoint(spot.Grip);
                if((at-camera.transform.position).sqrMagnitude>1.5f*1.5f) continue;
                var point=camera.WorldToScreenPoint(at);
                if(point.z>0 && camera.pixelRect.Contains(point)) marks.Add(point);
            }
        }

        internal void Tick(float dt)
        {
            foreach(var spot in spots)
            {
                if(spot.Body==null) continue;
                float goal=On(spot.Act)==spot.Rests ? 0 : spot.Throw;
                if(spot.Shown==goal) continue;
                rig.Turn(spot.Body,spot.Shown=Mathf.MoveTowards(spot.Shown,goal,Mathf.Abs(spot.Throw)*dt/.12f));
            }
            // They finish the stroke and lie down at the edge of the glass.
            if(wipers && game.Power.Live || sweep%1>0)
            {
                float next=sweep+dt/1.6f;
                sweep=(!wipers || !game.Power.Live) && Mathf.Floor(next)>Mathf.Floor(sweep) ? 0 : next;
                float angle=39*(1-Mathf.Cos(sweep*2*Mathf.PI));
                rig.Turn("Wiper port",angle);
                rig.Turn("Wiper starboard",angle);
            }
            for(int i=0;i<needles.Length;i++)
            {
                float goal=Mathf.Clamp(Value(i),0,240);
                // A gauge hangs a little behind and never trembles.
                if(Mathf.Abs(goal-shown[i])<.8f) continue;
                shown[i]=Mathf.Lerp(shown[i],goal,1-Mathf.Exp(-4*dt));
                rig.Turn("Needle "+needles[i],shown[i]);
            }
        }

        float Value(int needle)
        {
            var air=game.Atmosphere;
            float hold=air.Pressure(ShipAir.Room.Cargo), room=air.Pressure(ShipAir.Room.Engineering), cell=air.Pressure(ShipAir.Room.Cabin);
            return needle switch
            {
                0=>Dial*game.AmbientPressure, 1=>Dial*room, 2 or 3=>Dial*Mathf.Abs(hold-room), 4 or 5=>Dial*Mathf.Abs(room-cell),
                6=>2.4f*game.CabinOxygen, 7=>240*(float)(game.systems.Water.Fresh/WaterState.FreshCapacity), _=>240*(game.Power.Reactor?.Heat??0)
            };
        }

        internal bool Wipers => wipers;
        internal void Restore(bool on) => wipers=on;
    }
}
