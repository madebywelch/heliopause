using UnityEngine;

namespace Heliopause
{
    public sealed partial class Avionics
    {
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
                return wellPage ? "Return to flight instruments" : "Survey, drill and manage the tanks";
            }
            if(!wellPage) return null;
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

        void ShowWell(Panel p)
        {
            var state=game.Well;
            var frame=game.WellFrame;
            bool found=game.Drill.Locate(frame,out var bed,out var offset);
            float distance=offset.magnitude;
            bool above=found && distance<=bed.Radius;
            string phase=state.Phase switch
            {
                Pump.Stopped=>"STOPPED", Pump.Full=>"TANK LIMIT", Pump.Dry=>"BED DRY", Pump.Lifting=>"RECOVERING",
                Pump.Drawing=>state.Front<1?"PRIMING":state.Returning?"RETURNING":"PUMPING",
                Pump.Sinking=>state.Clock<5?"ANCHORING":state.Clock<WellState.Raise?"SETTING UP":
                    state.FeedTime<WellState.Joint?"NEXT ROD":"DRILLING",
                _=>above?"ON TARGET":"SURVEY"
            };
            Header(p,"",phase,state.Phase is Pump.Stopped or Pump.Dry);
            Tab(p,WellTab,WellFocus,"< FLIGHT");
            p.Text(-18,117,"WELL",19,White,true);
            if(state.Attached) bed=state.Bed;
            bool target=found || state.Attached;
            p.Text(-227,73,target?Pool.Name(bed.Kind):"NO SIGNAL",20,White,false,210);
            p.Text(-227,47,target?$"{bed.Depth:0} M DEEP":"3 KM RANGE",16,Muted);
            p.Text(-227,18,state.Attached?$"{state.Depth:0.0} M CUT":found?$"{distance:0.0} M OUT":"",18,Cyan);
            if(state.Attached)
            {
                p.Bar(-227,4,189,5,Grid);
                if(state.Depth>0) p.Bar(-227,4,189*state.Depth/bed.Depth,5,Cyan);
                p.Text(-227,-23,$"{state.Head*100:0}% YIELD",16,Muted);
            }
            else if(found)
            {
                var delta=Quaternion.Inverse(frame.Rotation)*offset;
                string side=delta.x>0?"RIGHT":"LEFT", axis=delta.z>0?"FWD":"AFT";
                p.Text(-227,-8,$"{Mathf.Abs(delta.x):0} M {side}",16,above?Cyan:White);
                p.Text(-227,-30,$"{Mathf.Abs(delta.z):0} M {axis}",16,above?Cyan:White);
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
            string cue=game.Crew?.Get<CrewWells>()?.Taken==true ? "CREW   /   PILOT NAME IN USE" :
                game.Crew?.Get<CrewWells>()?.Awaiting==true ? "WAITING FOR HOST" :
                game.PowerPercent<=1 ? "LOW CHARGE   /   START THE REACTOR" :
                state.Attached ? state.Phase==Pump.Lifting ? "WAIT FOR THE FEET TO RELEASE" :
                    state.Phase is Pump.Full or Pump.Dry ? "RETURN LIQUID TO BED OR RECOVER DRILL" :
                    $"FEET LOCKED   /   {state.Stock} RODS LEFT" :
                !found ? frame.Orbit || frame.Altitude>3000 ? "SCAN BELOW 3000 M" : "SEARCH VESPER OR OCHRE" :
                bed.Depth>WellState.Reach ? "BELOW 275 M   /   OUT OF REACH" :
                state.Kind!=0 && state.Kind!=bed.Kind ? "OTHER LIQUID ABOARD   /   CANNOT MIX" :
                !GuestRig && !state.TankAllows(bed,game.Drill.Store) ? "TANKS FULL   /   RETURN TO A USED BED" :
                !above ? $"LAND WITHIN {bed.Radius:0} M OF THE SIGNAL" :
                !Drilling.Fixed(frame) ? "SETTLE ON FOUR FEET ON LEVEL GROUND" :
                state.Room(bed.Kind)>0 ? "READY   /   DRILL THEN PUMP" :
                GuestRig ? "TANKS FULL   /   USED BEDS ONLY" : "READY   /   DRILL TO PUMP BACK";
            p.Text(0,-79,cue,17,state.Attached?Gold:White,true,455);
            for(int i=0;i<3;i++)
            {
                var key=WellKey(i,state);
                if(key.order.HasValue) Tab(p,WellKey(i),WellFocus+i+1,key.label);
            }
        }
    }
}
