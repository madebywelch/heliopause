using UnityEngine;

namespace Heliopause
{
    public sealed partial class Avionics
    {
        const int ModeFocus=LifeFocus+1, NextFocus=ModeFocus+1, PlotFocus=NextFocus+1;
        static readonly Rect ModeTab=new(-235,-146,166,36);
        const float ScopeRadius=84;
        static readonly Vector2 Scope=new(-125,-5);
        static readonly Rect NextTrack=new(137,-146,98,36);
        LifeDetector Detector => game.Fauna?.Detector;
        public bool LifeMap {get;private set;}
        float WildlifeRange => game.ObservedHull?.WildlifeRange??LifeDetector.Range;
        int lifeZoom;
        public float LifeRange => WildlifeRange/(1<<lifeZoom);
        bool fullScope;
        (uint id,bool marine)? selected;

        // A single sweep never changes the continuous scan switch. Keep the
        // prior page underneath SCAN so its return tab still goes there.
        public void Pulse()
        {
            var sensor=Detector;
            if(!CanPulse || !OreMode && sensor==null && !game.InOrbit) return;
            if(AirOnNav) LeaveAir();
            LifeMap=true;
            if(game.InOrbit)
            {
                // Out here one scan looks for rocks, whatever it sought below.
                OreMode=true;
                rocksMissed=game.ScanRocks()?float.NegativeInfinity:Time.time;
                game.SwitchSound(true);
                next=0;
                return;
            }
            bool sent=false;
            if(OreMode) sent=Minerals.Start(game);
            else if(!sensor.Pulsing && !game.InOrbit && game.Local.Clearance<=WildlifeRange)
            {
                sensor.Pulse();
                sent=true;
            }
            if(Ground.Send(game,OreMode,OreMode?game.ObservedHull.OreRange:WildlifeRange) || sent) game.SwitchSound(true);
            next=0;
        }

        // The beam reports horizontal range and clockwise bearing from the bow.
        // A previous fix can now lie outside the display as the ship moves.
        Vector2 Plot(float bearing,float range) =>
            Scope+Direction(bearing)*(ScopeRadius*Mathf.Clamp01(range/LifeRange));

        // A herd at 15 m collapses into a single mark at 200 m. Keep a
        // little hysteresis when changing scales so a pacing animal doesn't
        // flash the map between adjacent ranges.
        void RangeScope(LifeDetector sensor,int index)
        {
            if(fullScope || sensor.Count==0)
            {
                lifeZoom=0;
                return;
            }
            float range=sensor[index].Range;
            while(range>LifeRange && lifeZoom>0) lifeZoom--;
            while(range<LifeRange*.45f && lifeZoom<3) lifeZoom++;
        }

        int ContactAt(Vector2 cursor)
        {
            if(ModeTab.Contains(cursor)) return ModeFocus;
            if(OreMode) return EchoAt(cursor);
            var sensor=Detector;
            if(sensor==null || sensor.Count==0) return -1;
            if(sensor.Count>1 && NextTrack.Contains(cursor)) return NextFocus;
            int hit=-1;
            float best=12*12;
            for(int i=0;i<sensor.Count;i++)
            {
                var track=sensor[i];
                float distance=(Plot(track.Bearing,track.Range)-cursor).sqrMagnitude;
                if(distance>=best) continue;
                best=distance;
                hit=PlotFocus+i;
            }
            return hit;
        }

        // Range sorting can change on every frame. Keep the chosen animal
        // until it leaves the scan, then acquire the nearest remaining fix.
        int SelectedTrack(LifeDetector sensor)
        {
            if(selected.HasValue)
                for(int i=0;i<sensor.Count;i++)
                    if((sensor[i].Id,sensor[i].Marine)==selected.Value) return i;
            return 0;
        }

        string LifeAction(bool click)
        {
            var sensor=Detector;
            if(focus==ModeFocus)
            {
                string mode=OreMode?"Switch to wildlife":"Switch to ore and liquids";
                if(click) SwitchScan();
                return mode;
            }
            if(OreMode && focus!=LifeFocus) return OreAction(click);
            if(!OreMode && sensor==null) return null;
            string hint;
            if(focus==LifeFocus)
            {
                hint=!LifeMap?(OreMode?"Ore scanner":"Wildlife scanner"):WorldSurvey?"World survey":WeatherChart?"Show surface weather":"Show navigation";
                if(click)
                {
                    LifeMap=!LifeMap;
                    if(LifeMap && !OreMode && !sensor.Pulsing && !sensor.Holding) sensor.Enabled=true;
                    game.SwitchSound(LifeMap);
                }
            }
            else if(focus==WorldFocus)
            {
                hint=sensor.Enabled?"Stop wildlife scan":"Start wildlife scan";
                if(click)
                {
                    sensor.Enabled=!sensor.Enabled;
                    selected=null;
                    game.SwitchSound(sensor.Enabled);
                }
            }
            else
            {
                int index=focus==NextFocus?(SelectedTrack(sensor)+1)%sensor.Count:focus-PlotFocus;
                hint=focus==NextFocus?"Next life contact":"Select life contact";
                if(click)
                {
                    selected=(sensor[index].Id,sensor[index].Marine);
                    game.SwitchSound(true);
                }
            }
            if(click) next=0;
            return hint;
        }

        string LifeStatus()
        {
            var sensor=Detector;
            if(sensor!=null && sensor.Pulsing) return $"PULSE  {sensor.Pulse01*100:0}%";
            if(sensor!=null && sensor.Holding)
                return sensor.Count==0?"NO CONTACTS":sensor.Count==1?"1 FIX HELD":$"{sensor.Count} FIXES HELD";
            if(LifeMap && (game.InOrbit || game.Local.Clearance>WildlifeRange)) return "OUT OF RANGE";
            if(sensor?.Enabled!=true) return "OFF";
            if(!sensor.Operating)
                return game.InOrbit || game.Local.Clearance>WildlifeRange?"OUT OF RANGE":"STARTING";
            return sensor.Count switch { 0=>"NO CONTACTS", 1=>"1 CONTACT", _=>$"{sensor.Count} CONTACTS" };
        }

        void ScopeGrid(Panel p)
        {
            int rear=p.VertexCount;
            if(Swift && game.Settings.reflections)
                p.Circle(Scope,ScopeRadius*.5f,ScopeRadius,CabinLight.Alpha(Sky,.42f*GlassLight));
            for(int i=1;i<=4;i++)
                p.Circle(Scope,ScopeRadius*i*.25f,i==4?2:1.5f,i==4?Muted:Grid);
            if(Swift) p.Recess(rear,.003f);
        }

        void LifeDisplay(Panel p)
        {
            if(OreMode) { OreDisplay(p); return; }
            var sensor=Detector;
            bool near=!game.InOrbit && game.Local.Clearance<=WildlifeRange;
            NavigationHeader(p,LifeStatus(),!near);
            float heading=TerrainChart.Heading(game);
            int index=SelectedTrack(sensor);
            RangeScope(sensor,index);
            // Heading up. Register cardinal ticks to the planet, not the ship.
            ScopeGrid(p);
            int pulse=p.VertexCount;
            if(sensor.Pulsing)
            {
                float arc=sensor.Pulse01*360;
                p.Circle(Scope,ScopeRadius*.75f,2.5f,Cyan,arc,sensor.Bearing-arc);
            }
            if(Swift) p.Recess(pulse,.003f);
            Compass(p,Scope,ScopeRadius,heading);
            int beam=p.VertexCount;
            if(sensor.Operating)
            {
                for(int i=16;i>=0;i--)
                {
                    var d=Direction(sensor.Bearing-i);
                    float gain=1-i/16f;
                    p.Line(Scope+d*8,Scope+d*ScopeRadius,1.8f,Color.Lerp(Grid,Cyan,gain*gain*gain));
                }
            }
            if(Swift) p.Recess(beam,.003f);
            Bow(p,Scope);
            p.Bar(-235,-108,470,1.5f,Grid);
            Tab(p,ModeTab,ModeFocus,"WILDLIFE");
            p.Text(-62,-135,$"{LifeRange:0} M",16,White,false,60);
            if(sensor.Count==0)
            {
                selected=null;
                Readout(p,55,"SCAN REACH",$"{WildlifeRange:0} M",White);
                Readout(p,-8,"IDENTIFY WITHIN",$"{LifeDetector.IdentificationRange:0} M",White);
                Readout(p,-71,near?"GROUND CLEARANCE":"ALTITUDE",
                    SpaceRange((near?game.Local.Clearance:game.Altitude)*.001),White);
                if(sensor.Operating) p.Text(8,-135,$"SWEEP   {LifeDetector.SweepSeconds:0.0} S",17,Cyan);
                else if(near) p.Text(8,-135,"READY",17,Cyan,false,226);
                return;
            }

            var fix=sensor[index];
            selected=(fix.Id,fix.Marine);
            for(int i=0;i<sensor.Count;i++)
            {
                var track=sensor[i];
                var pos=Plot(track.Bearing,track.Range);
                var contact=track.Animal?.Predator==true?Red:Cyan;
                var tint=focus==PlotFocus+i?White:Color.Lerp(contact,Muted,.55f*track.Age/LifeDetector.SweepSeconds);
                if(track.Range>LifeRange)
                {
                    // A rim chevron is a direction only, never a false range.
                    var radial=Direction(track.Bearing);
                    var side=Vector2.Perpendicular(radial)*4;
                    p.Line(pos-radial*6+side,pos,2.5f,tint);
                    p.Line(pos-radial*6-side,pos,2.5f,tint);
                    continue;
                }
                if(track.HasPrevious)
                    p.Line(Plot(track.PreviousBearing,track.PreviousRange),pos,2,Muted);
                if(track.Speed>.05f)
                {
                    var d=Direction(track.Course-heading);
                    var wing=Vector2.Perpendicular(d)*4;
                    var tail=pos+d*(i==index?11:6);
                    p.Line(tail-wing,tail+d*5,2.5f,tint);
                    p.Line(tail+wing,tail+d*5,2.5f,tint);
                }
                if(track.Marine) p.Circle(pos,3.3f,1.8f,tint);
                else p.Line(pos-Vector2.one*2,pos+Vector2.one*2,5.66f,tint);
            }
            p.Circle(Plot(fix.Bearing,fix.Range),8,2.5f,White);
            // Activity and position are observations from the same pass.
            // Never reveal what an unidentified return is doing.
            var accent=fix.Animal?.Predator==true?Red:Cyan;
            p.Text(0,74,fix.Name??"UNIDENTIFIED",23,accent,false,232);
            if(fix.Animal is LifeDetector.Profile animal)
            {
                p.Text(0,50,animal.Stage+" / "+animal.Role,17,White,false,232);
                p.Text(0,28,animal.Diet,17,White,false,232);
            }
            else if(fix.Name==null)
                p.Text(0,35,$"ID WITHIN {LifeDetector.IdentificationRange:0} M",18,White,false,232);
            else if(fix.Marine) p.Text(0,45,"MARINE",17,White,false,232);
            if(fix.Activity!=null) p.Text(0,6,fix.Activity,18,accent,false,232);
            p.Bar(0,-4,232,1.5f,Grid);

            // Leave range and bearing at fixed positions across all returns.
            void Metric(float x,float y,string key,string value)
            {
                p.Text(x,y,key,14,Muted,false,109);
                p.Text(x,y-22,value,19,White,false,109);
            }
            float bearing=Mathf.DeltaAngle(0,fix.Bearing);
            Metric(0,-22,"REL BRG",$"{bearing:R 000;L 000;000}°");
            Metric(121,-22,"RANGE",$"{fix.Range:0.0} M");
            if(fix.Marine) Metric(0,-71,"DEPTH",$"{fix.Depth:0.0} M");
            else Metric(0,-71,"FACING",$"{Bearing(Direction(fix.Heading)):000}° T");
            Metric(121,-71,"SPEED",$"{fix.Speed:0.0} M/S");
            p.Text(0,-135,$"FIX {fix.Age:0.0} S",17,White,false,131);
            if(sensor.Count>1) Tab(p,NextTrack,NextFocus,"NEXT >");
        }
    }
}
