using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        float outside;

        readonly (string keys,string action)[] LineBindings={
            ("Hold F","Haul in along the line"),
            ("Space","Push off the hull, or drift up"),
            ("W  A  S  D","Air jets, they use suit oxygen"),
            ("C","Drift down"),
            ("Hold Shift","Brake with air"),
            ("Hold click","Hold on, then climb along the hull"),
            ("Q    /    E","Roll left or right"),
            ("R","Level with the ship"),
            ("Z","In orbit, twice: the ship leaves without you")
        };

        // Only what a drifting pilot has to know: how to get home, how much line
        // is out and how long the air lasts. Said early, then said again.
        void LineDisplay(float w,float h)
        {
            var walk=game.Walk;
            if(walk.Left)
            {
                if(game.Hull==ShipType.Swift && game.CallingShip) Banner(game.Prompt,h-57,w);
                return;
            }
            outside=walk.State==Spacewalk.Phase.Adrift ? outside+Time.unscaledDeltaTime : 0;
            float x=31;
            bool tied=walk.Line.On!=Lifeline.Rail.None;
            if(walk.State==Spacewalk.Phase.Boarding || game.Danger!=null) return;

            string help=walk.Returning || walk.Hauling ? null :
                outside<4 && walk.DrivePull && !game.Path.OrbitSafe ? "Cruise pulling   No stable orbit" :
                !tied ? "Use the air jets to reach the side door" :
                walk.Gripping ? "W A S D   Climb        Space   Push off" :
                outside<14 ? "Hold F   Haul in   Shift   Brake" :
                walk.Within ? "Hold click   Grip   Hold F   Haul in" : "Hold F   Haul in";
            if(game.SlingLatch() is Shipment job)
                help=(game.Hands.OnPad ? "L3" : "L")+"   Unlatch "+job.Contents;
            if(game.CatchPrompt!=null) help=game.CatchPrompt;
            if(game.RelayHands is SatelliteHands relay)
            {
                var lines=relay.Prediction.Split('\n');
                float width=370;
                foreach(var line in lines) width=Mathf.Max(width,Measured(line,14)+28);
                Fill(x,83,width,149,panel);
                Text(x+14,90,relay.Power,16,relay.Lit?water:amber,350);
                int row=0;
                foreach(var prediction in lines)
                    Text(x+14,120+26*row++,prediction,14,frost,width-28,literal:true);
                Banner(relay.Action,h-135,w);
            }
            if(help!=null) Banner(help,h-57,w);
        }

        // On the treads with the hook already on its rail. True once the air is
        // what matters, and then nothing else is said above.
        void LineClipped(float w,float h,bool free)
        {
            if(game.Outside && !game.LineAirLow && free) Banner("Line on   Space   Push off",h-128,w);
        }
    }
}
