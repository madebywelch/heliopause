using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Avionics
    {
        internal bool OverlapsPanel(Camera eye,Rect area)
        {
            bool Over(Panel panel,float width,float height)
            {
                if(panel==null || !panel.Mount.gameObject.activeInHierarchy) return false;
                Vector2 low=Vector2.positiveInfinity, high=Vector2.negativeInfinity;
                for(int i=0;i<4;i++)
                {
                    var p=eye.WorldToScreenPoint(panel.Mount.TransformPoint(
                        (i&1)==0?-width:width,(i&2)==0?-height:height,0));
                    if(p.z<=0) continue;
                    low=Vector2.Min(low,p);
                    high=Vector2.Max(high,p);
                }
                return low.x<area.xMax && high.x>area.xMin && low.y<area.yMax && high.y>area.yMin;
            }
            for(int i=0;i<screens.Length;i++)
                if(Over(screens[i],.25f,.16f) || Over(keys[i],.20f,.025f)) return true;
            return false;
        }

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
                if(!LifeSupport && FlightAirButton && !game.pointer.MapFocused) Tab(1,FlightAirTab);
                if(LifeSupport)
                {
                    Tab(AirScreen,FlightAirTab);
                    if(ServiceAvailable) Tab(AirScreen,ServiceTab);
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
            if(TerrainControl && ShowFlightTabs) { Tab(0,LampsTab); Tab(0,SafeTab); }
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
