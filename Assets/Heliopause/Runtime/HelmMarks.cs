using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Avionics
    {
        // Where the keys and tabs of the panels stand on the screen, for a
        // pointer that is moved by a stick. The same boxes answer the click.
        internal void Marks(Camera eye,List<Vector2> into)
        {
            if(chart==null || game.PowerPercent<=0) return;
            bool power=game.systems.IsOn("Instruments");
            void Add(Panel face,float x,float y)
            {
                var p=eye.WorldToScreenPoint(face.Mount.TransformPoint(x*.001f,y*.001f,0));
                if(p.z>0 && eye.pixelRect.Contains(p)) into.Add(p);
            }
            void Tab(int screen,Rect box) => Add(screens[screen],box.center.x,box.center.y);
            if(AirOnFlight)
            {
                if(!power) return;
                if(!game.pointer.MapFocused || LifeSupport) Tab(1,FlightAirTab);
                if(LifeSupport)
                {
                    if(ServiceAvailable) Tab(1,ServiceTab);
                    return;
                }
            }
            else
            {
                for(int i=0;i<18;i++) if(Enabled(i,power)) Add(keys[i/6],(i%6-2.5f)*64,0);
                if(!power) return;
                Tab(2,SealTab);
                Tab(2,AirTab);
                if(LifeSupport) { if(ServiceAvailable) Tab(2,ServiceTab); }
                else for(int i=0;i<10;i++) Add(screens[2],(i<5?-224:12)+106,CircuitTop-CircuitHeight*(i%5+.5f));
            }
            if(game.pointer.MapFocused) Tab(0,BackTab);
            if(!CanSurvey) return;
            if(TerrainControl && ShowRadarControls) { Tab(0,LampsTab); Tab(0,RadarTab); Tab(0,SafeTab); }
            if(TerrainControl) Tab(0,TerrainTab);
            Tab(0,WorldTab);
            Tab(0,LifeTab);
            if(game.Route.DestinationSet && !WorldSurvey && !WeatherChart && !LifeMap) Tab(0,DropTab);
            if(LifeMap)
            {
                Tab(0,ModeTab);
                if(OreMode?Minerals.Count>1:Detector?.Count>1) Tab(0,NextTrack);
            }
        }
    }
}
