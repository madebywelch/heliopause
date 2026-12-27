using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        float outside;

        readonly (string keys,string action)[] LineBindings={
            ("Hold F","Haul in along the line"),
            ("Space","Push off the hull, or drift up"),
            ("W  A  S  D    /    C","Gas jets    /    Drift down"),
            ("Hold Shift","Brake with gas"),
            ("Hold click","Hold on. W A S D climbs along the hull"),
            ("Q    /    E","Roll left or right"),
            ("R","Level with the ship"),
            ("M    /    F2","Star map    /    Manage crew in multiplayer"),
            ("P    /    F4","Sound names, debug layer or neither    /    Weather controls"),
            ("Shift + Esc","Windowed mode and release mouse"),
            ("Esc","Resume")
        };

        // Only what a drifting pilot has to know: how to get home, how much line
        // is out and how long the air lasts. Said early, then said again.
        void LineDisplay(float w,float h)
        {
            var walk=game.Walk;
            float left=walk.AirLeft;
            bool low=left<Spacewalk.Caution;
            outside=walk.State==Spacewalk.Phase.Adrift ? outside+Time.unscaledDeltaTime : 0;
            float x=31,y=h-141;
            bool tied=walk.Line.On!=Lifeline.Rail.None;
            float way=walk.Line.Way;
            var tint=low?amber:water;
            Fill(x,y,263,111,panel);
            Fill(x,y,3,111,tint);
            Text(x+16,y+5,"SUIT OXYGEN",13,tint,133);
            Text(x+151,y+3,Avionics.TimeLeft(left),17,frost,105,true);
            Fill(x+16,y+37,229,3,line);
            Fill(x+16,y+37,229*game.Air/100,3,tint);
            var stretch=tied && way>Spacewalk.Reach-4?amber:frost;
            Text(x+16,y+45,tied?$"Line {way:0.0} / {Spacewalk.Reach:0} m":"No line",14,stretch,132);
            Text(x+148,y+45,$"{walk.Velocity.magnitude:0.0} m/s",14,muted,105,true);
            float gas=walk.Gas/Spacewalk.Tank;
            Text(x+16,y+75,"Gas",14,muted,60);
            Fill(x+62,y+89,183,3,line);
            Fill(x+62,y+89,183*gas,3,gas<.2f?amber:water);
            if(walk.State==Spacewalk.Phase.Boarding) return;

            if(walk.Returning) Strip("Suit air low. The reel is bringing you in.",30,w);
            else if(low) Strip($"{Avionics.TimeLeft(left)} of suit air left     Hold F to haul in",30,w);
            string help=walk.Returning || walk.Hauling ? null :
                !tied ? "Use the gas to reach the hatch" :
                walk.Gripping ? "W A S D   Climb        Space   Push off" :
                outside<14 ? "Hold F   Haul in        W A S D   Gas        Shift   Brake        R   Level" :
                walk.Within ? "Hold click   Hold on        Space   Push off        Hold F   Haul in" : "Hold F   Haul in";
            if(help!=null) Strip(help,h-57,w);
        }

        // On the treads with the hook already on its rail. True once the air is
        // what matters, and then nothing else is said above.
        bool LineClipped(float w,float h,bool free)
        {
            float left=game.Walk.AirLeft;
            bool low=left<Spacewalk.Caution;
            if(low) Strip($"{Avionics.TimeLeft(left)} of suit air left     Step back inside",30,w);
            if(game.Outside && !low && free) Strip("Line on        Space   Push off where you look",h-128,w);
            return low;
        }
    }
}
