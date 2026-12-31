using UnityEngine;

namespace Heliopause
{
    public sealed partial class Avionics
    {
        Panel rigPanel;
        const int WellFocus=300;
        static readonly Rect WellTab=new(-237,104,126,38);
        bool wellPage;
        bool GuestRig => game.Crew is { Active:true,IsHost:false };
        bool Driller => game.ObservedHull==ShipType.Turnstone;
        static Rect WellKey(int i) => new(-234+i*158,-146,151,40);

        // Aiming and drawing use the same list of available orders.
        (string label,WellOrder? order) WellKey(int i,in WellState state)
        {
            if(game.Crew?.Visiting==true || game.Crew?.Get<CrewWells>()?.Taken==true) return default;
            if(i==2)
            {
                if(state.Attached && state.Phase!=Pump.Lifting) return ("RECOVER",WellOrder.Pull);
                return default;
            }
            if(i==1)
            {
                if(state.Phase==Pump.Stopped && state.Clock==state.Bottom && state.Grams>0 && state.Used>0)
                    return ("PUMP BACK",WellOrder.Return);
                if(state.Phase==Pump.Drawing) return (state.Throttled?"FULL FLOW":"HALF FLOW",WellOrder.Rate);
                return default;
            }
            if(state.Phase==Pump.Lifting) return default;
            if(state.Running) return ("STOP",WellOrder.Halt);
            if(state.Phase is Pump.Dry or Pump.Full && state.Grams>0 && state.Used>0) return ("PUMP BACK",WellOrder.Return);
            if(state.Phase==Pump.Stopped) return ("RESUME",WellOrder.Resume);
            if(!state.Attached && game.PowerPercent>1 && game.Drill.Over(game.WellFrame,out var bed) &&
                bed.Depth<=WellState.Reach && (state.Kind==0 || state.Kind==bed.Kind))
            {
                // A stowed guest has no drawdown for the bed under the ship.
                if(GuestRig && state.Room(bed.Kind)==0) return ("ASK HOST",WellOrder.Start);
                if(state.TankAllows(bed,game.Drill.Store)) return ("DRILL",WellOrder.Start);
            }
            return default;
        }

        string WellPoint(Vector2 cursor,bool click)
        {
            if(WellTab.Contains(cursor))
            {
                focus=WellFocus;
                if(click) { wellPage=!wellPage; next=0; game.SwitchSound(wellPage); }
                return wellPage ? "Return to flight instruments" : "Survey for oil or brine";
            }
            return wellPage ? WellCommand(cursor,click) : null;
        }

        internal string RigPoint(Vector3 eye,Vector3 direction,bool click)
        {
            if(rigPanel==null || !rigPanel.Mount.gameObject.activeSelf || !game.AtWellConsole || !rigPanel.Hit(eye,direction,out var cursor) ||
                Mathf.Abs(cursor.x)>240 || Mathf.Abs(cursor.y)>150) return null;
            var point=rigPanel.Mount.TransformPoint((Vector3)cursor*.001f);
            if((point-eye).magnitude>Expedition.HandReach || Physics.Raycast(eye,direction,out var hit,(point-eye).magnitude,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) && hit.collider.name!="Drill console") return null;
            if(!ScreensOn || game.PowerPercent<=0) return "Well console   /   No instrument power";
            return WellCommand(cursor,click) is string action ? "E   "+action : null;
        }

        string WellCommand(Vector2 cursor,bool click)
        {
            for(int i=0;i<3;i++)
            {
                if(!WellKey(i).Contains(cursor) || WellKey(i,game.Well).order is not WellOrder order) continue;
                focus=WellFocus+i+1;
                if(click) { game.SwitchSound(game.WellAction(order)); next=0; }
                return order switch
                {
                    WellOrder.Start when game.Well.Room(game.Well.Kind)==0=>GuestRig ?
                        "Ask the host to drill if this bed can take liquid back" : "Drill here to pump liquid back",
                    WellOrder.Start=>"Set the foot screws, drill and pump",
                    WellOrder.Halt=>"Pause the rig",
                    WellOrder.Resume=>"Continue drilling or pumping",
                    WellOrder.Return=>"Pump liquid back into this bed",
                    WellOrder.Rate=>"Change pump speed",
                    _=>"Pull the string and release the feet"
                };
            }
            return null;
        }

        internal static (string side,string axis) WellBearing(in CrewFrame frame,Vector3 offset)
        {
            var delta=Quaternion.Inverse(frame.Rotation)*offset;
            string Move(float m,string positive,string negative) =>
                Mathf.Abs(m)<.5f ? "" : $"{Mathf.Abs(m):0} M {(m>0?positive:negative)}";
            return (Move(delta.x,"RIGHT","LEFT"),Move(delta.z,"FORWARD","BACK"));
        }

        internal static (string cue,string next) WellCue(Expedition game,in CrewFrame frame,in Pool bed,bool above)
        {
            var crew=game.Crew?.Get<CrewWells>();
            var state=game.Well;
            bool guest=game.Crew is { Active:true,IsHost:false };
            if(crew?.Taken==true) return ("CREW   /   PILOT NAME IN USE",null);
            if(crew?.Awaiting==true) return ("WAITING FOR HOST",null);
            if(game.PowerPercent<=1) return ("LOW CHARGE   /   START THE REACTOR",null);
            if(state.Attached) return (state.Phase==Pump.Lifting ? "WAIT FOR THE FEET TO RELEASE" :
                state.Phase is Pump.Full or Pump.Dry ? "PUMP BACK OR RECOVER DRILL" :
                $"FEET LOCKED   /   {state.Stock} RODS LEFT",null);
            if(frame.World is not (0 or OchreStorms.World)) return ("NO WELLS ON THIS WORLD","OIL ON VESPER, BRINE ON OCHRE");
            if(bed.Kind==0) return frame.Orbit || frame.InTransfer || frame.Altitude>3000 ?
                ("DESCEND BELOW 3000 M TO SCAN",null) : ("NO BED WITHIN 3 KM   /   FLY ON",null);
            if(bed.Depth>WellState.Reach) return ($"TOO DEEP   /   LIMIT {WellState.Reach:0} M","FLY ON TO FIND A SHALLOWER BED");
            if(state.Kind!=0 && state.Kind!=bed.Kind) return ("OTHER LIQUID ABOARD   /   CANNOT MIX",null);
            if(!guest && !state.TankAllows(bed,game.Drill.Store)) return ("TANKS FULL   /   FIND A USED BED",null);
            bool room=state.Room(bed.Kind)>0;
            if(!above) return ($"FLY UNTIL THE DRILL IS WITHIN {bed.Radius:0} M",
                room?"LAND LEVEL ON FOUR FEET, THEN DRILL":"LAND LEVEL ON FOUR FEET");
            if(!frame.Gear) return ("LOWER LANDING GEAR","LAND LEVEL ON ALL FOUR FEET");
            if(!Drilling.Fixed(frame)) return Drilling.Settled(frame) ?
                ("TOO STEEP TO DRILL","TRY FLATTER GROUND OR LEVEL A PAD") :
                ("LAND LEVEL ON ALL FOUR FEET",room?"SELECT DRILL WHEN SETTLED":null);
            return (room?"SELECT DRILL TO START PUMPING":
                guest?"TANKS FULL   /   ASK HOST":"SELECT DRILL TO PUMP BACK",null);
        }

        void ShowWell(Panel p)
        {
            var state=game.Well;
            var frame=game.WellFrame;
            bool found=game.Drill.Locate(frame,out var bed,out var offset);
            float distance=offset.magnitude;
            bool above=found && offset.sqrMagnitude<=bed.Radius*bed.Radius;
            string phase=state.Phase switch
            {
                Pump.Stopped=>"STOPPED", Pump.Full=>"TANK LIMIT", Pump.Dry=>"BED DRY", Pump.Lifting=>"RECOVERING",
                Pump.Drawing=>state.Front<1?"PRIMING":state.Returning?"RETURNING":"PUMPING",
                Pump.Sinking=>state.Clock<5?"ANCHORING":state.Clock<WellState.Raise?"SETTING UP":
                    state.FeedTime<WellState.Joint?"NEXT ROD":"DRILLING",
                _=>above && bed.Depth<=WellState.Reach?"ON TARGET":"SURVEY"
            };
            Header(p,"",phase,state.Phase is Pump.Stopped or Pump.Dry);
            if(p!=rigPanel) Tab(p,WellTab,WellFocus,"< FLIGHT");
            p.Text(-18,117,"WELL",19,White,true);
            if(state.Attached) bed=state.Bed;
            bool target=found || state.Attached;
            p.Text(-227,73,target?Pool.Name(bed.Kind):"NO SIGNAL",20,White,false,210);
            p.Text(-227,47,target?$"{bed.Depth:0} M DEEP":"3 KM RANGE",16,Muted);
            p.Text(-227,18,state.Attached?$"{state.Depth:0.0} M CUT":found?$"{distance:0.0} M TO CENTRE":"",18,Cyan,false,205);
            if(state.Attached)
            {
                p.Bar(-227,4,189,5,Grid);
                if(state.Depth>0) p.Bar(-227,4,189*state.Depth/bed.Depth,5,Cyan);
                string ground=state.Phase==Pump.Sinking && game.Model.Works is TurnstoneModel rig ? rig.Cuttings : null;
                p.Text(-227,-23,ground??$"{state.Head*100:0}% YIELD",16,ground==null?Muted:Gold,false,205);
            }
            else if(found && bed.Depth<=WellState.Reach)
            {
                if(above) p.Text(-227,-8,$"INSIDE {bed.Radius:0} M RADIUS",16,Cyan);
                else
                {
                    var (side,axis)=WellBearing(frame,offset);
                    p.Text(-227,-8,side,16,White);
                    p.Text(-227,-30,axis,16,White);
                }
            }
            p.Bar(-13,27,1.5f,119,Grid);
            p.Text(7,73,state.Grams>0?Pool.Name(state.Kind):"TANKS EMPTY",19,White,false,219);
            p.Text(7,46,$"{state.Volume:0} / {WellState.Litres} L",17,White);
            p.Bar(7,33,219,5,Grid);
            if(state.Grams>0) p.Bar(7,33,219*state.Volume/WellState.Litres,5,Cyan);
            p.Text(7,9,$"{state.Kg:0} / 12000 KG",17,White);
            p.Bar(7,-4,219,5,Grid);
            if(state.Grams>0) p.Bar(7,-4,219f*state.Grams/WellState.Load,5,Cyan);
            float flow=state.Phase==Pump.Drawing && state.Front==1 ? state.Rate*.001f : 0;
            p.Text(7,-29,$"{flow:0.0} KG/S     {state.KW:0} KW",16,Muted);
            var (cue,nextStep)=WellCue(game,frame,bed,above);
            p.Text(0,nextStep==null?-79:-55,cue,17,state.Attached?Gold:White,true,455);
            if(nextStep!=null) p.Text(0,-79,nextStep,15,Muted,true,455);
            for(int i=0;i<3;i++)
            {
                var key=WellKey(i,state);
                if(key.order.HasValue) Tab(p,WellKey(i),WellFocus+i+1,key.label);
            }
        }
    }
}
