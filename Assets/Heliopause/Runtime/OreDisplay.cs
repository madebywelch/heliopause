using UnityEngine;

namespace Heliopause
{
    public sealed partial class Avionics
    {
        internal bool OreMode {get;private set;}
        internal OreSweep Minerals => game.weather.Minerals;
        float rocksMissed=float.NegativeInfinity;
        // For a while after a scan from orbit that found nothing.
        internal bool NoRocks => game.InOrbit && Time.time-rocksMissed<8;
        bool CanPulse => OreSweep.AtHelm(game) && CanSurvey && MapMount;
        internal void ResetScan()
        {
            RestorePages(default);
            fullScope=false;
            lifeZoom=0;
            selected=null;
            next=0;
        }

        internal void OpenOreScanner()
        {
            OreMode=LifeMap=true;
            next=0;
        }

        internal void SwitchScan()
        {
            if(!CanPulse || OreMode && Detector==null) return;
            if(AirOnNav) LeaveAir();
            OreMode=!OreMode;
            LifeMap=true;
            fullScope=false;
            if(!OreMode) Minerals.Clear();
            game.SwitchSound(true);
            next=0;
        }

        float OreScale
        {
            get
            {
                float span=game.ObservedHull.OreRange;
                if(fullScope || Minerals.Returning || Minerals.Count==0 || Minerals.Running) return span;
                float near=Minerals[Minerals.Target].Offset(game).magnitude;
                while(span>=200 && near<span*.42f) span*=.5f;
                return span;
            }
        }

        Vector2 OnScope(Vector2 offset,float heading,float span) =>
            Scope+Vector2.ClampMagnitude(Drift(new Vector3(offset.x,0,offset.y),Direction(heading))/span,1)*ScopeRadius;

        int EchoAt(Vector2 cursor)
        {
            var sweep=Minerals;
            if(sweep.Count>1 && NextTrack.Contains(cursor)) return NextFocus;
            float heading=TerrainChart.Heading(game), span=OreScale;
            int index=-1;
            float best=12*12;
            for(int i=0;i<sweep.Count;i++)
            {
                var point=OnScope(sweep[i].Offset(game),heading,span);
                float d=(point-cursor).sqrMagnitude;
                if(d>=best) continue;
                best=d;
                index=PlotFocus+i;
            }
            return index;
        }

        string OreAction(bool click)
        {
            if(focus==WorldFocus)
            {
                if(click) Pulse();
                return game.InOrbit?"Scan for rocks":"Scan ore and underground liquids";
            }
            var sweep=Minerals;
            if(sweep.Count==0) return null;
            int choice=focus==NextFocus?(sweep.Target+1)%sweep.Count:focus-PlotFocus;
            if((uint)choice>=sweep.Count) return null;
            if(click)
            {
                sweep.Select(choice);
                game.SwitchSound(true);
                next=0;
            }
            if(focus==NextFocus) return "Next deposit";
            return (sweep[choice].ScopeOnly(game.ObservedHull)?"Select ":"Track ")+sweep[choice].Name;
        }

        void RangeReadout(Panel p,float y,string key,string value,Color color)
        {
            if(!Swift) { Readout(p,y,key,value,color); return; }
            p.Text(8,y+12,key,17,Muted,false,226);
            p.Text(8,y-26,value,SwiftReading,color,false,226,keepHeight:true);
        }

        void OreDisplay(Panel p)
        {
            var sweep=Minerals;
            bool orbit=game.InOrbit;
            bool high=!orbit && game.Local.Clearance>game.ObservedHull.OreRange;
            string reach=orbit?Distance((float)RockFinds.Reach):$"{game.ObservedHull.OreRange:0} M";
            var rock=game.Debris.Beacon??game.Debris.Great;
            bool waiting=!game.Drill.Store.SurveyReady;
            string status=orbit?rock.HasValue?"FOUND":NoRocks?"NO ROCKS":"READY":high?"OUT OF RANGE":waiting?"SYNCING":sweep.Failed?"RETRY":sweep.Running?"SCANNING":
                !sweep.Active?"READY":sweep.Count==0?"NO DEPOSITS":sweep.Count==1?"1 DEPOSIT":$"{sweep.Count} DEPOSITS";
            NavigationHeader(p,status,high || sweep.Failed);
            float heading=TerrainChart.Heading(game),span=OreScale;
            ScopeGrid(p);
            Compass(p,Scope,ScopeRadius,heading);
            if(sweep.Active && sweep.Running)
            {
                int rear=p.VertexCount;
                float radius=Mathf.Max(2,ScopeRadius*sweep.Across);
                if(Swift && game.Settings.reflections)
                    p.Circle(Scope,radius,9,CabinLight.Alpha(Cyan,.13f*GlassLight));
                p.Circle(Scope,radius,Swift?3:2.5f,Swift?CabinLight.Alpha(Cyan,GlassLight):Cyan);
                if(Swift) p.Recess(rear,.003f);
            }
            Bow(p,Scope);
            p.Bar(-235,-108,470,1.5f,Grid);
            Tab(p,ModeTab,ModeFocus,"ORE");
            p.Text(-62,Swift?-144:-135,orbit?reach:$"{span:0} M",Swift?SwiftReading:16,White,false,Swift?90:60,keepHeight:Swift);

            // Swift starts with the scanner open on NAV. Keep the pulse results
            // selectable, but steer home once the sample is aboard.
            var guide=game.SurfaceGuide;
            var house=guide?.Kind==PlaceKind.Home?guide:game.ReturnMark;
            bool returning=false;
            if(house is Landmark home && home.Kind==PlaceKind.Home)
            {
                var offset=SiteVector(OceanWorld.World,game.Latitude,game.SurfaceAngle,home.Latitude,home.Longitude);
                returning=guide?.Kind==PlaceKind.Home && offset.magnitude>5;
                if(offset.magnitude>5) House(p,OnScope(offset,heading,span));
                if(returning)
                {
                    RangeReadout(p,55,StarMap.ShortName(home.Name,14)+"   /   "+$"{Bearing(offset):000}°",Distance(offset.magnitude),Landmark.Tint(home.Kind));
                    RangeReadout(p,-8,"SCAN REACH",reach,White);
                    Readout(p,-71,orbit?"SPACE PULSE":"SURFACE PULSE",status,White);
                }
            }
            // Mining the first lamp ingredient advances the pin without a new pulse.
            // The surveyed mark can lie outside the old sweep. Keep its echoes selectable.
            Landmark? lamp=null;
            if(!sweep.FollowingSelection && game.QuestPin is (Quest.Lamp or Quest.Linger or Quest.SuitWorkshop) && guide is { Kind:PlaceKind.Ore } pin)
            {
                var ore=game.PinnedOre();
                if(ore!=Matter.Air && pin.Name==Crafting.Plain(ore)) lamp=pin;
            }
            if(sweep.Count==0 && lamp==null)
            {
                if(returning) return;
                RangeReadout(p,55,"SCAN REACH",reach,White);
                if(orbit)
                {
                    Readout(p,-8,"LOOKS FOR","ROCKS",Cyan);
                    Readout(p,-71,game.Debris.Beacon.HasValue?"RUBBLE BELT":rock.HasValue?"GREAT ROCK":"SPACE PULSE",
                        rock is { } at?Distance(at.magnitude):NoRocks?"NO ROCKS":"READY",White);
                    return;
                }
                Readout(p,-8,"RESOURCES","ORE + LIQUIDS",Cyan);
                Readout(p,-71,high?"DESCEND TO SCAN":"SURFACE PULSE",
                    high?$"BELOW {game.ObservedHull.OreRange:0} M":waiting?"SYNCING":sweep.Running?"SCANNING":"READY",high?Gold:White);
                return;
            }

            for(int i=0;i<sweep.Count;i++)
            {
                var hit=sweep[i];
                Vector2 point=OnScope(hit.Offset(game),heading,span);
                bool chosen=!returning && lamp==null && sweep.Target==i;
                bool quiet=hit.ScopeOnly(game.ObservedHull);
                var tint=quiet?Muted:focus==PlotFocus+i?White:hit.Tint;
                if(hit.Liquid) p.Circle(point,3.5f,2,tint);
                else p.Bar(point.x-2.5f,point.y,5,5,tint);
                if(chosen) p.Circle(point,8,2,quiet?Muted:White);
            }
            if(returning)
            {
                if(sweep.Count>1) Tab(p,NextTrack,NextFocus,"NEXT >");
                return;
            }
            var fix=lamp==null?sweep[sweep.Target]:null;
            var name=lamp?.Name??fix.Name;
            var readoutTint=fix?.Tint??CabinLight.Cabin;
            bool liquid=fix?.Liquid==true;
            DepositSigns.Plot(p,new Vector2(10,Swift?78:73),Swift?11:8,Swift?3.5f:2.4f,readoutTint,liquid?PlaceKind.Water:PlaceKind.Ore,name);
            p.Text(25,Swift?62:73,DepositSigns.Label(name).ToUpperInvariant(),Swift?SwiftReading:23,readoutTint,false,207,keepHeight:Swift);
            p.Text(0,Swift?34:46,liquid?$"LIQUID  /  {fix.Pool.Depth:0} M DEEP":"MINERAL VEIN",Swift?21:17,White,false,232);
            string warning=fix?.Warning(game.ObservedHull);
            p.Bar(0,26,232,1.5f,Grid);
            bool scopeOnly=fix?.ScopeOnly(game.ObservedHull)==true;
            if(scopeOnly)
            {
                p.Text(0,-32,warning,25,Gold,false,232);
            }
            else
            {
                var delta=lamp is Landmark mark
                    ?Expedition.Course(game,game.Latitude,game.SurfaceAngle,mark.Latitude,mark.Longitude)
                    :fix.Offset(game);
                if(lamp!=null) p.Circle(OnScope(delta,heading,span),8,2,White);
                float angle=Mathf.DeltaAngle(heading,Bearing(delta));
                string turn=delta.magnitude<1?"HERE":Mathf.Abs(angle)<1?"AHEAD":$"{Mathf.Abs(angle):0}° "+(angle<0?"LEFT":"RIGHT");
                Readout(p,-10,"STEER",turn,White);
                RangeReadout(p,-72,"GROUND RANGE",$"{delta.magnitude:0} M",White);
            }
            bool deep=warning!=null && !scopeOnly;
            if(lamp==null) p.Text(Swift?34:0,-135,deep?warning:$"{sweep.Target+1} / {sweep.Count}",Swift?22:17,deep?Gold:White,false,Swift?97:126);
            if(sweep.Count>1) Tab(p,NextTrack,NextFocus,"NEXT >");
        }
    }
}
