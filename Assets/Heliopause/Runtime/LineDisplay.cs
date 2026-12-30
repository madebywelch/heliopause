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
            if(walk.Left) return;
            float left=walk.AirLeft;
            bool low=game.LineAirLow;
            outside=walk.State==Spacewalk.Phase.Adrift ? outside+Time.unscaledDeltaTime : 0;
            float x=31,y=h-105;
            bool tied=walk.Line.On!=Lifeline.Rail.None;
            float way=walk.Line.Way;
            var tint=low?amber:water;
            Fill(x,y,263,75,panel);
            Fill(x,y,3,75,tint);
            Text(x+16,y+5,"SUIT OXYGEN",13,tint,133);
            Text(x+151,y+3,Avionics.TimeLeft(left),17,frost,105,true);
            Fill(x+16,y+37,229,3,line);
            Fill(x+16,y+37,229*game.Air/100,3,tint);
            var stretch=tied && way>Spacewalk.Reach-4?amber:frost;
            Text(x+16,y+45,tied?$"Line {way:0.0} / {Spacewalk.Reach:0} m":"No line",14,stretch,132);
            // Under load what counts is how much the line still has to give.
            bool loaded=walk.Load>500;
            Text(x+148,y+45,loaded?$"{walk.Load*.001f:0.0} / {Spacewalk.Strength*.001f:0} kN":$"{walk.Velocity.magnitude:0.0} m/s",14,
                walk.Load>.6f*Spacewalk.Strength?amber:muted,105,true);
            if(walk.State==Spacewalk.Phase.Boarding) return;

            if(walk.Returning) Strip(game.Route.Active?"Warp. The reel is bringing you in.":walk.AirLeft<Spacewalk.Recall(game.Outfit)?"Suit air low. The reel is bringing you in.":!game.InOrbit?"Ground below. The reel is bringing you in.":"Air ahead. The reel is bringing you in.",30,w);
            else if(low) Strip($"{Avionics.TimeLeft(left)} of suit air left     Hold F to haul in",30,w);
            else if(walk.ShipBraking) Strip(walk.WindPull?"Ship braking in thin air":"Ship braking",30,w);
            else if(walk.WindPull) Strip("Air drag on the suit",30,w);
            else if(walk.DrivePull) Strip("Ship holding altitude against gravity",30,w);
            string help=walk.Returning || walk.Hauling ? null :
                !tied ? "Use the air jets to reach the hatch" :
                walk.Gripping ? "W A S D   Climb        Space   Push off" :
                outside<14 ? "Hold F   Haul in        W A S D   Air jets        Shift   Brake        R   Level" :
                walk.Within ? "Hold click   Hold on        Space   Push off        Hold F   Haul in" : "Hold F   Haul in";
            if(game.SlingLatch() is Shipment job)
                help=(game.Hands.OnPad ? "L3" : "L")+"   Unlatch "+job.Contents+"     Hold F   Haul in";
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
                Strip(relay.Action,h-135,w);
            }
            if(help!=null) Strip(help,h-57,w);
        }

        // On the treads with the hook already on its rail. True once the air is
        // what matters, and then nothing else is said above.
        bool LineClipped(float w,float h,bool free)
        {
            float left=game.Walk.AirLeft;
            bool low=game.LineAirLow;
            if(low) Strip($"{Avionics.TimeLeft(left)} of suit air left     Step back inside",30,w);
            if(game.Outside && !low && free) Strip("Line on        Space   Push off where you look",h-128,w);
            return low;
        }
    }
}
