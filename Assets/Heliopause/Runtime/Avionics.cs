using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    public sealed partial class Avionics : MonoBehaviour
    {
        [SerializeField] Expedition game;
        [SerializeField] Font typeface;
        [SerializeField] Material graphics;
        internal Font Typeface => typeface;
        internal Material Graphics => graphics;
        readonly Panel[] screens=new Panel[3], keys=new Panel[3];
        Material ink;
        float next,nextAttitude,chartHeading;
        int focus=-1;
        string lastWarning;
        bool showedTerrainSwitch;
        bool wide,dragging,wasFocused,wasWarping;
        public bool WeatherChart {get;private set;}
        public bool WorldSurvey {get;private set;}
        TerrainChart chart;
        public float ChartRange => chart?.Range ?? 0;
        internal bool AirOnFlight => game.ObservedHull.Displays is { } displays && displays[2]==null;
        bool habitatAir,swiftAir;
        bool AirOnNav => Swift && swiftAir && CanSurvey;
        bool FlightAirButton => AirOnFlight && (!Swift || CanSurvey && !swiftAir);
        int AirScreen => Swift?0:1;

        // Keep the return path too. A new journey may already have SCAN open.
        internal FlightRecord.HelmPages Pages => new()
        {
            Air=swiftAir, World=WorldSurvey, Weather=WeatherChart, Scan=LifeMap, Ore=OreMode
        };

        internal void RestorePages(FlightRecord.HelmPages pages)
        {
            swiftAir=pages.Air;
            WorldSurvey=pages.World;
            WeatherChart=pages.Weather;
            LifeMap=pages.Scan;
            OreMode=pages.Ore;
            next=0;
        }

        internal void SelectAir()
        {
            swiftAir=Swift;
            next=0;
        }

        void LeaveAir()
        {
            swiftAir=false;
            if(game.pointer.AirFocused) game.pointer.CloseMap();
            next=0;
        }

        public bool LifeSupport => Swift ? AirOnNav : AirOnFlight ? game.pointer.AirFocused : habitatAir;
        const int LimiterFocus=28, BackFocus=29, WorldFocus=30, SealFocus=31, AirFocus=32, ServiceFocus=33,
            DropFocus=34, RampFocus=35, TerrainFocus=36, LampsFocus=38, SafeFocus=39, LifeFocus=40;
        float SafetyWidth => game.Route.DestinationSet?117:156;
        Rect SafeTab => new(-81+SafetyWidth,-146,SafetyWidth,34);
        Rect TerrainTab => ShowFlightTabs?new(-86,-146,SafetyWidth,34):
            new(game.Route.DestinationSet?-72:18,-146,217,34);
        static readonly Rect LampsTab=new(-235,-146,144,34);
        bool ShowFlightTabs => standing==0 || !game.InOrbit && game.Seat==Expedition.Station.Helm && game.Crew?.Visiting!=true;
        bool ShowTerrainSwitch => TerrainControl && (standing==0 || game.pointer.Free || game.pointer.MapFocused);
        bool TerrainControl => CanSurvey && !AirOnNav && !WorldSurvey && !WeatherChart && !LifeMap;

        internal void ToggleTerrain()
        {
            if(!ScreensOn || !TerrainControl || game.Crew?.Visiting==true) return;
            game.Settings.terrainAlerts=!game.Settings.terrainAlerts;
            if(!Application.isBatchMode) game.Settings.Save();
            game.SwitchSound(game.Settings.terrainAlerts);
            next=0;
        }

        internal void ToggleSafe()
        {
            if(!ScreensOn || !TerrainControl || !ShowFlightTabs) return;
            game.Settings.safeAutopilot=!game.Settings.safeAutopilot;
            if(!Application.isBatchMode) game.Settings.Save();
            game.SwitchSound(game.Settings.safeAutopilot);
            next=0;
        }

        void TerrainSwitch(Panel p)
        {
            if(standing==0)
            {
                Tab(p,LampsTab,LampsFocus,"LIGHTS",game.systems.IsOn("Landing"));
                Tab(p,TerrainTab,MapFocus,"MAP");
                Tab(p,SafeTab,GearFocus,"GEAR",game.GearDown);
                return;
            }
            if(ShowFlightTabs)
            {
                Tab(p,LampsTab,LampsFocus,"LANDING",game.systems.IsOn("Landing"));
                bool safe=game.Settings.safeAutopilot;
                Tab(p,SafeTab,SafeFocus,safe?"SAFE AUTOPILOT ON":"SAFE AUTOPILOT OFF",safe);
            }
            bool on=game.Warning.Enabled;
            Tab(p,TerrainTab,TerrainFocus,on?"TERRAIN ALERTS ON":"TERRAIN ALERTS OFF",on);
        }

        static readonly Rect BackTab=new(-237,104,76,38), WorldTab=new(-86,104,102,38), LifeTab=new(24,104,80,38);
        static readonly Rect SealTab=new(78,-145,157,39);
        static readonly Rect FlightAirTab=new(-237,104,126,38);
        static readonly Rect AirTab=new(-113,104,179,38), ServiceTab=new(16,-101,216,35);
        // The second of the door fields. Without a stern ramp nobody sees it.
        Rect RampTab { get { float w=304f/(game.Bay.CargoDoor!=null?4:3); return new Rect(-232+w,-147,w-6,43); } }
        const float CircuitTop=26, CircuitHeight=26;
        const float Sweep=132, Refresh=.10f;
        Vector2 Dial => Swift && !game.Route.Active ? new(0,-6) : new(-121,-6);
        static readonly Color Red=CabinLight.Flare;
        const string Glyphs="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789akm.,-+°:%/ <>×²";
        static readonly Color Cyan=CabinLight.Sounding;
        static readonly Color White=CabinLight.Porcelain;
        static readonly Color Muted=CabinLight.Rain;
        static readonly Color Grid=CabinLight.Rule;
        // The name of the world below, filled so it never reads as a button.
        static readonly Color Here=Cyan;
        static readonly Color Gold=CabinLight.Cabin;
        static readonly string[] Labels={"ZOOM","HOLD","LEVEL","WX","TIME","INST","IGN","SPD-","SPD+","GEAR","MAP","EXT","CAB","TASK","READ","HEAT","FAN","DECK"};
        static readonly string[] Action={"Zoom","Hover","Level","Weather","Warp","Instruments","Engine","Decrease","Increase","Gear","Map","Porch","Cabin","Galley","Reading","Heater","Ventilation","Deck"};
        static readonly string[] Circuits={"Cabin","Galley","Reading","Chart","Heater","Ventilation","Deck","Washroom","Porch","Landing"};

        static readonly string[] CircuitTitles=System.Array.ConvertAll(Circuits,s=>s.ToUpperInvariant());

#if UNITY_EDITOR
        public void Initialize(Expedition owner,Material shader)
        {
            game=owner;
            graphics=shader;
            typeface=UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/TextMesh Pro/Fonts/LiberationSans.ttf");
        }
#endif
        Panel Mount(string id)
        {
            var t=new GameObject(id).transform;
            t.SetParent(transform,false);
            return new Panel(t,typeface,ink);
        }

        void Start()
        {
            ink=new Material(graphics);
            for(int i=0;i<3;i++)
            {
                screens[i]=Mount("MFD "+i);
                keys[i]=Mount("Controls "+i);
            }
            chart=new TerrainChart();
            // The map stands far out, where the finds of the eye have room on it.
            wide=game.Hull.OreEye;
            UseVessel(game.Crew?.Visiting==true ? game.Crew.Deck : game.Model);
            Draw();
        }

        // The glass, pointer hit tests and controller marks share these transforms.
        // Changing decks must never move the pilot's seat or bind a different stick.
        internal void UseVessel(KestrelModel model)
        {
            if(chart==null) return;
            if(surround) surround.ReflectScreens(false);
            surround=model ? model.Works as SwiftModel : null;
            var hull=model ? model.Type : game.Hull;
            static void Place(Panel panel,Vector3 at,Quaternion rotation,float scale,bool fitted)
            {
                panel.Mount.SetPositionAndRotation(at,rotation);
                panel.Mount.localScale=Vector3.one*scale;
                panel.Mount.gameObject.SetActive(fitted);
            }
            Vector3 pivot=new(0,0,2.05f);
            var screen=Quaternion.Euler(18,0,0);
            var rail=Quaternion.Euler(40,0,0);
            for(int i=0;i<3;i++)
            {
                var turn=Quaternion.Euler(0,(i-1)*16.5f,0);
                var face=pivot+turn*new Vector3(0,1.114f,1.307f);
                var strip=pivot+turn*new Vector3(0,.976f,1.242f);
                var look=turn*screen;
                var pitch=turn*rail;
                float scale=.66f;
                if(model) KestrelHelm.PanelPose(i,out face,out look,out strip,out pitch,out scale,hull);
                bool fitted=hull.Displays==null || hull.Displays[i]!=null;
                Place(screens[i],face,look,scale,fitted);
                Place(keys[i],strip,pitch,scale,fitted && hull.Strips);
            }
            if(hull==ShipType.Turnstone)
            {
                // Sloping 700 x 360 mm desk in turnstone/within.py, drill_room.
                rigPanel??=Mount("Drill console");
                var normal=new Vector3(-.4f,.92f,0).normalized;
                Place(rigPanel,new Vector3(-.99f,1.11f,2.8f)+normal*.054f,
                    Quaternion.LookRotation(-normal,Vector3.right),1.08f,true);
            }
            else rigPanel?.Mount.gameObject.SetActive(false);
            board?.Dispose();
            board=null;
            focus=-1;
            dragging=false;
            next=0;
        }

        DrayScreens board;
        SwiftModel surround;

        void OnDestroy()
        {
            board?.Dispose();
            rigPanel?.Dispose();
            foreach(var p in screens) p?.Dispose();
            foreach(var p in keys) p?.Dispose();
            if(ink) Destroy(ink);
        }

        bool ScreensOn => isActiveAndEnabled && game.Power.Live && game.systems.IsOn("Instruments");
        internal Transform MapMount => ScreensOn ? screens[0]?.Mount : null;
        internal Transform InspectionMount => ScreensOn ? screens[game.pointer.AirFocused?AirScreen:0]?.Mount : null;

        internal bool MapHit(Vector3 origin,Vector3 direction,out Vector2 point)
        {
            point=default;
            return MapMount && screens[0].Hit(origin,direction,out point) &&
                Mathf.Abs(point.x)<=237 && Mathf.Abs(point.y)<=146;
        }

        // Standing uses the same glass coordinates as the pilot. Only the nearest
        // visible face owns the press, including the blank space between tabs.
        int standing=-1, lastPoint=-1;
        bool routeMap;
        int world;
        const int MapFocus=-2, GearFocus=-3, CourseFocus=-4, FirstWorld=-5;
        internal bool ReadingGlass => standing>=0 && game.Seat==Expedition.Station.Walking;

        internal int GlassAt(Ray ray)
        {
            if(!Swift || chart==null || game.Crew?.Visiting==true || !MapMount) return -1;
            float reach=1.35f;
            int found=-1;
            for(int i=0;i<2;i++)
            {
                var screen=screens[i];
                if(!screen.Hit(ray.origin,ray.direction,out var at) || Mathf.Abs(at.x)>242 || Mathf.Abs(at.y)>152) continue;
                float distance=Vector3.Distance(ray.origin,screen.Mount.TransformPoint((Vector3)at*.001f));
                if(distance>reach) continue;
                reach=distance;
                found=i;
            }
            if(found>=0 && Physics.Raycast(ray,reach-.025f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return -1;
            return found;
        }

        internal string TouchGlass(Ray ray,int index,bool click,float wheel)
        {
            lastPoint=Time.frameCount;
            if(standing!=index) { standing=index; routeMap=false; dragging=false; next=0; }
            if(!CanSurvey) routeMap=false;
            if(routeMap && screens[0].Hit(ray.origin,ray.direction,out var at))
                return PlotCourse(at,click,wheel);
            if(index==0 && wheel!=0 && LifeMap)
            {
                fullScope=wheel<0;
                next=0;
            }
            return PointAt(ray.origin,ray.direction,click,false);
        }

        static Rect WorldKey(int i) => new(-235+i*95,0,90,90);
        static readonly Rect SetTab=new(-235,-144,470,58);
        string PlotCourse(Vector2 at,bool click,float wheel)
        {
            if(wheel!=0) world=(world+(wheel<0?1:-1)+OceanWorld.WorldCount)%OceanWorld.WorldCount;
            focus=-1;
            next=0;
            if(BackTab.Contains(at))
            {
                focus=BackFocus;
                if(click) routeMap=false;
                return "Back to navigation";
            }
            for(int i=0;i<OceanWorld.WorldCount;i++)
            {
                if(!WorldKey(i).Contains(at)) continue;
                focus=FirstWorld-i;
                if(click) world=i;
                return "Select "+OceanWorld.Name(i);
            }
            if(!SetTab.Contains(at) || !game.Route.CanSelect(world)) return null;
            focus=CourseFocus;
            bool drop=game.Route.DestinationSet && game.Route.TargetWorld==world;
            if(click)
            {
                if(drop) game.Map.DropCourse(game);
                else game.Map.SetCourse(game,world);
            }
            return drop?"Drop course":"Set course";
        }

        void RouteMap(Panel p)
        {
            Tab(p,BackTab,BackFocus,"< NAV");
            p.Text(40,108,"SYSTEM MAP",30,White,true,300);
            for(int i=0;i<OceanWorld.WorldCount;i++)
            {
                var area=WorldKey(i);
                var tint=focus==FirstWorld-i?Gold:i==world?Cyan:White;
                var center=new Vector2(area.center.x,60);
                float radius=Mathf.Clamp(22*(float)(OceanWorld.RadiusOf(i)/2000000),9,23);
                p.Circle(center,radius,3,tint);
                if(game.Route.DestinationSet && game.Route.TargetWorld==i) DestinationMark(p,center,Gold);
                p.Text(center.x,5,OceanWorld.Name(i),23,tint,true,88);
            }
            p.Text(0,-59,game.Route.Origin+"  >  "+OceanWorld.Name(world),32,Cyan,true,450);
            if(game.Route.CanSelect(world))
                Tab(p,SetTab,CourseFocus,game.Route.DestinationSet && game.Route.TargetWorld==world?"DROP COURSE":"SET COURSE");
            else p.Text(0,-125,"HERE",30,Muted,true);
        }

        public string PointAt(Vector3 origin,Vector3 direction,bool click,bool held)
        {
            int previous=focus;
            focus=-1;
            if(chart==null || !isActiveAndEnabled || game.Crew?.Visiting==true || game.PowerPercent<=0) { dragging=false; return null; }
            bool power=game.systems.IsOn("Instruments");
            bool air=game.pointer.AirFocused;
            bool dial=power && !air && !game.Route.Active && !game.Route.Assisting;
            if(!held || click || !dial) dragging=false;

            // Swift opens AIR from flight but keeps its gauges on the left.
            if((standing<0 || standing==(LifeSupport?AirScreen:1)) && AirOnFlight && power && !dragging && (!game.pointer.MapFocused || air || AirOnNav) &&
                screens[LifeSupport?AirScreen:1].Hit(origin,direction,out var flight))
            {
                if((FlightAirButton || LifeSupport) && FlightAirTab.Contains(flight)) focus=AirFocus;
                else if(LifeSupport && ServiceTab.Contains(flight) && ServiceAvailable) focus=ServiceFocus;
            }

            if(Driller && power && screens[1].Hit(origin,direction,out var well) && WellPoint(well,click) is string action)
            {
                dragging=false;
                return action;
            }
            if(standing!=0 && focus<0 && dial && !(Driller && wellPage) && screens[1].Hit(origin,direction,out var cursor))
            {
                var delta=cursor-Dial;
                float angle=Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg;
                bool over=delta.sqrMagnitude>=58*58 && delta.sqrMagnitude<=112*112 && Mathf.Abs(angle)<=Sweep+9;
                if(over || dragging)
                {
                    focus=LimiterFocus;
                    if(standing>=0) return "Sit to change speed";
                    if(click) { dragging=true; game.SwitchSound(true); }
                    if(dragging && delta.sqrMagnitude>24*24)
                    {
                        // Keep the captured thumb on its own end stop when crossing
                        // the gap at six o'clock. Releasing re-arms either endpoint.
                        if(!click)
                        {
                            float current=Mathf.Lerp(-Sweep,Sweep,game.Limiter);
                            angle=current+Mathf.DeltaAngle(current,angle);
                        }
                        game.SetLimiter(Mathf.InverseLerp(-Sweep,Sweep,angle));
                    }
                    return "Speed limit";
                }
            }
            if(dragging) return "Speed limit";
            for(int i=0;!AirOnFlight && i<keys.Length;i++)
            {
                if(!keys[i].Hit(origin,direction,out var k) || Mathf.Abs(k.y)>21 || Mathf.Abs(k.x)>=192) continue;
                int index=i*6+(int)((k.x+192)/64);
                if(Enabled(index,power)) focus=index;
                break;
            }
            if(!AirOnFlight && focus<0 && power && screens[2].Hit(origin,direction,out var p))
            {
                int col=p.x>=0 ? 1 : 0;
                float x=p.x-(col==1 ? 12 : -224);
                int row=Mathf.FloorToInt((CircuitTop-p.y)/CircuitHeight);
                if(SealTab.Contains(p)) focus=SealFocus;
                else if(game.CargoRamp!=null && !game.Crew.Visiting && RampTab.Contains(p)) focus=RampFocus;
                else if(AirTab.Contains(p)) focus=AirFocus;
                else if(LifeSupport)
                {
                    if(ServiceTab.Contains(p) && ServiceAvailable) focus=ServiceFocus;
                }
                else if(x>=0 && x<212 && row>=0 && row<5) focus=18+col*5+row;
            }
            if(standing!=1 && !air && !AirOnNav && focus<0 && power && screens[0].Hit(origin,direction,out var nav))
            {
                if(game.pointer.MapFocused && BackTab.Contains(nav)) focus=BackFocus;
                else if(CanSurvey)
                {
                    if(WorldTab.Contains(nav)) focus=WorldFocus;
                    else if(LifeTab.Contains(nav)) focus=LifeFocus;
                    else if(ShowTerrainSwitch && ShowFlightTabs && LampsTab.Contains(nav)) focus=LampsFocus;
                    else if(standing==0 && ShowTerrainSwitch && TerrainTab.Contains(nav)) focus=MapFocus;
                    else if(standing==0 && ShowTerrainSwitch && SafeTab.Contains(nav)) focus=GearFocus;
                    else if(ShowTerrainSwitch && ShowFlightTabs && SafeTab.Contains(nav)) focus=SafeFocus;
                    else if(ShowTerrainSwitch && TerrainTab.Contains(nav)) focus=TerrainFocus;
                    else if(LifeMap) focus=ContactAt(nav);
                    else if(WeatherChart && !WorldSurvey && WeatherHit(nav,click,out string hint)) return hint;
                    else if(game.Route.DestinationSet && !WorldSurvey && !WeatherChart && DropTab.Contains(nav)) focus=DropFocus;
                }
            }
            if(previous!=focus || click) next=0;
            if(focus==MapFocus)
            {
                if(click)
                {
                    routeMap=true;
                    world=game.Route.DestinationSet?game.Route.TargetWorld:OceanWorld.World;
                }
                return "System map";
            }
            if(focus==GearFocus)
            {
                if(click) game.HelmAction("Gear");
                return game.GearDown?"Raise landing gear":"Lower landing gear";
            }
            if(focus<0)
            {
                if(air || standing>=0) return null;
                var ray=new Ray(origin,direction);
                return game.systems.Board?.PointAt(ray,click) ?? game.systems.Panel?.PointAt(ray,click,true);
            }
            if(focus==AirFocus)
            {
                if(click)
                {
                    if(AirOnFlight)
                    {
                        if(LifeSupport) { LeaveAir(); game.SwitchSound(false); }
                        else if(standing>=0) { SelectAir(); game.SwitchSound(true); }
                        else game.pointer.Inspect(game,true);
                    }
                    else
                    {
                        habitatAir=!habitatAir;
                        game.SwitchSound(habitatAir);
                    }
                    next=0;
                }
                if(!LifeSupport) return "Compartment air and water tanks";
                return Swift?"Back to previous page":AirOnFlight?"Back to flight":"Back to habitat controls";
            }
            if(focus==ServiceFocus)
            {
                if(click && game.systems.ServiceWater())
                {
                    game.SwitchSound(true);
                    next=0;
                }
                if(ReadingGlass) return "Refill water and pump out waste";
                return BlackTank?"Refill fresh water and empty both waste tanks":"Refill fresh water and pump out grey water";
            }
            if(focus==RampFocus)
            {
                if(click)
                {
                    game.HelmAction("Ramp");
                    next=0;
                }
                return game.RampRequested?"Close the stern ramp":"Open the stern ramp";
            }
            if(focus==SealFocus)
            {
                if(!game.DoorsLocked && BlockedDoor is string blocked) return blocked;
                if(click)
                {
                    if(game.DoorsLocked) game.UnlockDoors();
                    else if(!game.SealDoors()) return null;
                    game.SwitchSound(game.DoorsLocked);
                    next=0;
                }
                return game.DoorsLocked?"Unlock exterior doors":"Close doors and lock exterior";
            }
            if(focus==BackFocus)
            {
                if(click && game.pointer.CloseMap()) game.SwitchSound(false);
                return "Back to helm";
            }
            if(focus>=LifeFocus || focus==WorldFocus && LifeMap) return LifeAction(click);
            if(focus==LampsFocus)
            {
                if(click)
                {
                    game.systems.Toggle("Landing");
                    game.SwitchSound(game.systems.IsOn("Landing"));
                    next=0;
                }
                return "Landing lights";
            }
            if(focus==SafeFocus)
            {
                if(click) ToggleSafe();
                return game.Settings.safeAutopilot?"Alt + Shift + Backspace   Disable safe autopilot":"Alt + Shift + Backspace   Enable safe autopilot";
            }
            if(focus==TerrainFocus)
            {
                if(click) ToggleTerrain();
                return game.Settings.terrainAlerts?"Alt + Backspace   Disable terrain alerts":"Alt + Backspace   Enable terrain alerts";
            }
            if(focus==DropFocus)
            {
                string bound=game.Route.Destination;
                if(click)
                {
                    game.Map.DropCourse(game);
                    next=0;
                }
                return "Drop the course to "+bound;
            }
            if(focus==WorldFocus)
            {
                string hint=!WorldSurvey?"World survey":WeatherChart?"Show surface weather":"Show navigation";
                if(click)
                {
                    WorldSurvey=!WorldSurvey;
                    game.SwitchSound(WorldSurvey);
                    next=0;
                }
                return hint;
            }
            string command=focus switch
            {
                0 when game.InOrbit => "Jump",
                <18 => Action[focus],
                _ => Circuits[focus-18]
            };
            if(command=="Map")
            {
                if(click) game.Map.Show(game);
                return "System map";
            }
            if(command=="Jump")
            {
                string hint=game.Route.Active?"Exit warp":game.Route.Assisting?"Cancel assisted warp":
                    NoCourse?"Choose a destination on the map":"Jump to "+game.Route.Destination;
                if(click)
                {
                    game.HelmAction(command);
                    next=0;
                }
                return hint;
            }
            if(click)
            {
                if(command=="Zoom" && LifeMap) fullScope=!fullScope;
                else if(command=="Zoom") { WorldSurvey=false; wide=!wide; }
                else if(command=="Weather") { LifeMap=WorldSurvey=InspectingWeather=false; WeatherChart=!WeatherChart; }
                else if(focus<5 || focus>=6 && focus<=9) game.HelmAction(command);
                else game.systems.Toggle(command=="Cabin" ? TouchBoard.Room : command);
                bool enabled=focus switch
                {
                    0=>RangeActive,4=>game.Warp>1,6=>game.EngineOn,7=>false,9=>game.GearDown,
                    1=>game.Holding || game.Local.Lifting,2=>game.Leveling,3=>WeatherChart,8=>true,
                    _=>game.systems.IsOn(command)
                };
                game.SwitchSound(enabled);
                next=0;
            }
            return focus switch
            {
                0 when LifeMap => fullScope?"Auto range on contact":"Show full scan range",
                0 => wide ? "Zoom in" : "Zoom out",
                1 => game.Holding?"Release hold":game.Hovering || game.InOrbit?"Brake and hold":"Lift off",
                2 => game.Leveling?"Stop leveling":"Level pitch and bank",
                3 => WeatherChart?"Show navigation":"Show surface weather",
                4 => game.Warp>1?"Restore real time":"Advance orbital time 30x",
                6 => game.EngineOn ? "Cut engine" : "Start engine",
                7 => "Lower speed limit",
                8 => "Raise speed limit",
                9 => game.GearDown ? "Raise landing gear" : "Lower landing gear",
                11 => "Porch light",
                _ when command=="Washroom" && game.ObservedHull.UtilityRoom => "Utility lamps",
                _ => command
            };
        }

        bool CanSurvey => !game.Route.Active && !game.Route.Assisting && !game.Route.Waiting;
        bool NoCourse => game.InOrbit && !game.Route.DestinationSet && !game.Route.OrbitalHop;
        bool RangeActive => game.InOrbit?game.Route.Active || game.Route.Assisting:LifeMap?fullScope:wide;

        bool Enabled(int index,bool power)
        {
            if((game.Route.Active || game.Route.Assisting) && index<10) return index is 0 or 5;
            return index switch
            {
                0 when NoCourse => power,
                0 when game.InOrbit => power && game.DriveReady && game.PowerPercent>=Transfer.WarpReserve &&
                    (!game.Route.WaitRequired || game.Route.CanWait),
                0 when LifeMap => power && (OreMode?Minerals.Count>0:Detector?.Count>0),
                0 => power,
                1 => game.DriveReady && game.SwiftUnloadHint==null,
                2 => game.DriveReady && (game.Hovering || game.InOrbit),
                3 => power,
                4 => game.InOrbit && game.Path.OrbitSafe,
                6 => !game.damage.Debris && game.Bay?.Isolated!=true,
                7 => game.Limiter>0,
                8 => game.Limiter<1,
                9 => !game.GearBlocked,
                10 => StarMap.CanShow(game),
                _ => true
            };
        }

        string KeyLabel(int index) => index switch
        {
            0 when game.InOrbit => game.Route.Assisting?"CANCEL":game.Route.Active ? "EXIT WARP":"WARP",
            0 when LifeMap => fullScope?"AUTO":"FULL",
            4 when game.InOrbit => game.Warp>1?"1X":"30X",
            1 when !game.Hovering && !game.InOrbit => "LIFT",
            1 when !game.Holding => "BRAKE",
            1 => "FREE",
            3 when WeatherChart => "NAV",
            6 => game.EngineOn?"STOP":"START",
            _ => Labels[index]
        };

        readonly Plane[] panelPlanes=new Plane[6];
        bool paintPending;
        internal int HiddenRefreshes {get;private set;}

        void OnEnable() => RenderPipelineManager.beginCameraRendering+=BeforeCamera;
        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering-=BeforeCamera;
            if(surround) surround.ReflectScreens(false);
        }

        // Only the parked terrain and ore pages. Wildlife selection and weather
        // inspection can change during painting. Keep those on their usual tick.
        bool CanDeferPaint => Swift && Inventory.OnFoot(game) && game.Outside &&
            !game.Hovering && !game.InOrbit && !game.Afloat && game.Crew?.Visiting!=true &&
            standing<0 && !dragging && CanSurvey && !routeMap && !AirOnNav &&
            !WorldSurvey && !WeatherChart && (!LifeMap || OreMode);

        void BeforeCamera(ScriptableRenderContext context,Camera camera)
        {
            if(!paintPending) return;
            // Every camera, including mirrors. Test the whole glass even if the
            // previous mesh was empty. Swift has two faces and no key strips.
            GeometryUtility.CalculateFrustumPlanes(camera.cullingMatrix,panelPlanes);
            for(int i=0;i<2;i++)
            {
                var face=screens[i].Mount;
                // Enclose the rotated 490 x 316 mm page, with room for its rim.
                var bounds=new Bounds(face.position,Vector3.one*(.7f*face.lossyScale.x));
                if(!GeometryUtility.TestPlanesAABB(panelPlanes,bounds)) continue;
                Draw();
                return;
            }
        }

        void LateUpdate()
        {
            if(standing>=0 && (lastPoint!=Time.frameCount || !ReadingGlass || !ScreensOn))
            {
                standing=-1;
                routeMap=false;
                next=0;
            }
            if(game.Paused || game.Lost || game.Exterior || game.PowerPercent<=0 || game.Seat!=Expedition.Station.Helm && standing<0 || game.Map.Open)
            {
                dragging=false;
                focus=-1;
            }
            game.weather.Minerals.Tick(game);
            if(game.Halted) return;
            // A terrain call can replace BRAKE NOW for the middle of the same approach.
            if(game.Warning is { } risk && (risk.Seconds>0 || risk.Calling)) brakeRearm=Time.time+BrakeClear;
            Ground.Tick(game,LandInSight);
            if(board==null && game.ObservedHull.Boards.Length>0)
            {
                var vessel=game.Crew?.Visiting==true ? game.Crew.Deck : game.Model;
                if(vessel && vessel.Rig!=null) board=new(game,vessel,typeface,ink);
            }
            if(surround) surround.ReflectScreens(ScreensOn);
            board?.Tick();
            // Paint the same frame as the spoken cue, including when alerts
            // are muted or the pilot has zoomed in on another navigation tab.
            string warning=game.Warning?.Text;
            if(showedTerrainSwitch!=ShowTerrainSwitch || wasFocused!=game.pointer.MapFocused || lastWarning!=warning || wasWarping!=game.Route.Active)
            {
                showedTerrainSwitch=ShowTerrainSwitch;
                lastWarning=warning;
                wasFocused=game.pointer.MapFocused;
                wasWarping=game.Route.Active;
                next=0;
            }
            bool due=Time.time>=next;
            bool defer=(due || paintPending) && next>0 && CanDeferPaint;
            if(due || paintPending && !defer)
            {
                // Only count a refresh once a newer one replaces it unseen.
                if(due && paintPending) HiddenRefreshes++;
                paintPending=defer;
                next=Time.time+Refresh;
                if(!paintPending) Draw();
            }
            else if(dragging || game.Seat==Expedition.Station.Helm && !game.Exterior && game.PowerPercent>0 &&
                game.systems.IsOn("Instruments") && Time.time>=nextAttitude)
            {
                nextAttitude=Time.time+1f/30;
                if(LifeMap || !WorldSurvey && !game.Route.Active &&
                    Mathf.Abs(Mathf.DeltaAngle(chartHeading,TerrainChart.Heading(game)))>=.5f)
                {
                    Navigation(screens[0]);
                    screens[0].Present();
                }
                Flight(screens[1]);
                screens[1].Present();
            }
        }

        void Draw()
        {
            paintPending=false;
            typeface.RequestCharactersInTexture(Glyphs+KeyMap.Signs,64);
            typeface.RequestCharactersInTexture(game.Map.Letters,64);
            ink.mainTexture=typeface.material.mainTexture;
            bool power=game.systems.IsOn("Instruments");
            if(power && game.PowerPercent>0)
            {
                Navigation(screens[0]);
                Flight(screens[1]);
                if(!AirOnFlight) Environment(screens[2]);
            }
            else EmergencyLamps(screens[1]);
            if(rigPanel!=null && rigPanel.Mount.gameObject.activeSelf)
            {
                if(power && game.PowerPercent>0 && !game.Exterior &&
                    (game.eyes.transform.position-rigPanel.Mount.position).sqrMagnitude<25) ShowWell(rigPanel);
                rigPanel.Present();
            }
            for(int i=0;i<3;i++)
            {
                screens[i].Present();
                var panel=keys[i];
                if(!panel.Mount.gameObject.activeSelf) continue;
                for(int j=0;j<6 && game.PowerPercent>0;j++)
                {
                    int n=i*6+j;
                    float x=(j-2.5f)*64;
                    bool lit=n switch
                    {
                        0=>RangeActive,1=>game.Holding,2=>game.Leveling,
                        3=>WeatherChart,4=>game.Warp>1,
                        6=>game.EngineOn,7 or 8=>false,9=>game.GearDown,10=>game.Map.Open,_=>game.systems.IsOn(Action[n])
                    };
                    bool active=Enabled(n,power);
                    // The dim key still answers, to say what is missing.
                    if(n==0 && NoCourse) active&=focus==n;
                    panel.Text(x,-6,KeyLabel(n),16,active ? focus==n?Gold:White : Muted,true,54);
                    if(lit) panel.Bar(x-8,12,16,2.5f,Cyan);
                }
                panel.Present();
            }
        }

        // Independent lamps behind the flight glass. Only the legends light
        // when the page is dark, including with instruments switched off.
        void EmergencyLamps(Panel p)
        {
            void Lamp(float y,string legend,Color tint)
            {
                p.Bar(-200,y,8,34,tint);
                p.Text(0,y-12,legend,34,tint,true,362);
                p.Bar(192,y,8,34,tint);
            }

            if(!game.Power.Live) Lamp(-71,"POWER DEPLETED",Gold);

            var air=game.Atmosphere;
            var layout=game.ObservedHull.Air;
            bool lowPressure=false,lowOxygen=false;
            for(var room=ShipAir.Room.Cabin;room<=ShipAir.Room.WetRoom;room++)
            {
                // Turnstone's drill room is always open to the outside.
                if(layout.Volume(room)<=0 || layout.Airy && room==ShipAir.Room.Cargo) continue;
                lowPressure|=air.Pressure(room)<80;
                lowOxygen|=air.Oxygen(room)<85;
            }
            if(!game.damage.CanSeal) Lamp(65,LeakAlert(game.damage.StrongestLeak),Red);
            if(lowPressure || lowOxygen) Lamp(-3,lowPressure?"LOW PRESSURE":"LOW AIR",Red);
        }

        static void Header(Panel p,string name,string state,bool warn=false)
        {
            p.Bar(-235,124,4,19,Cyan);
            p.Text(-221,117,name,20,White);
            p.Text(154,118,state,17,warn?Gold:Cyan,true,158);
            p.Bar(-237,100,474,1.5f,Grid);
        }

        // Swift at 720p and 70% render scale has about 0.30 pixels per panel
        // unit. Liberation Sans capitals occupy 44 of the atlas font's 64 units.
        const float SwiftReading=46;

        static void Readout(Panel p,float y,string key,string value,Color color)
        {
            p.Text(8,y+14,key,17,Muted,false,226);
            p.Text(8,y-14,value,25,color,false,226);
        }

        internal static string SpaceRange(double km) => km>=1e10?$"{km:0.0E+0} km":
            km>=1e7?$"{km*1e-6:0.00} Gm":km>=1e6?$"{km*1e-6:0.0000} Gm":
            km>=1?$"{km:N0} km":$"{km*1000:0} m";

        internal static string TimeLeft(float seconds)
        {
            if(seconds>=86400) return $"{seconds/86400:0.0} D";
            int t=Mathf.CeilToInt(seconds);
            return t>=3600?$"{t/3600}H {t/60%60:00}M":$"{t/60:00}:{t%60:00}";
        }

        static void Steering(Panel p,float y,Vector2 error,Color tint)
        {
            p.Text(8,y,$"{error.x:R 0.0;L 0.0;0}°",19,tint,false,102);
            p.Text(116,y,$"{error.y:UP 0.0;DN 0.0;0}°",19,tint,false,120);
        }

        static void DestinationMark(Panel p,Vector2 center,Color tint)
        {
            for(int i=0;i<4;i++)
                p.Line(center+Direction(i*90)*7,center+Direction((i+1)*90)*7,3,tint);
        }

        static void OrbitTrack(Panel p,float progress)
        {
            var center=new Vector2(0,-316);
            const float radius=389;
            p.Circle(center,radius-26,3,Grid,71,-35.5f);
            p.Circle(center,radius,4,Muted,60,-30);
            p.Circle(center,radius,4,Cyan,60*progress,-30);
            p.Circle(center+Direction(-30)*radius,5,5,Muted);
            DestinationMark(p,center+Direction(30)*radius,Gold);
            var up=Direction(60*progress-30);
            var along=new Vector2(up.y,-up.x);
            var point=center+up*radius;
            p.Line(point-10*along+9*up,point+10*along,4,White);
            p.Line(point-10*along-9*up,point+10*along,4,White);
        }

        static void TransferTrack(Panel p,Transfer route)
        {
            string origin=route.TargetWorld==OceanWorld.World?"DEPARTURE":route.Origin;
            const float y=29;
            for(int i=0;i<2;i++)
            {
                float x=i==0?-186:186;
                var color=i==0?Muted:Cyan;
                p.Circle(new(x,y),24,2,Grid);
                p.Circle(new(x,y),15,3,color);
                p.Text(x,69,i==0?origin:route.Destination,16,color,true,100);
            }
            const float span=146;
            float nose=Mathf.Lerp(-span,span,route.Progress);
            p.Bar(-span,y,span*2,3,Grid);
            p.Bar(-span,y,nose+span,3,Cyan);
            for(int i=1;i<20;i++)
                p.Bar(Mathf.Lerp(-span,span,.05f*i),y,1.8f,i%5==0?18:9,Muted);
            p.Line(new(nose-10,y+9),new(nose+10,y),4,White);
            p.Line(new(nose-10,y-9),new(nose+10,y),4,White);
        }

        void Passage(Panel p)
        {
            var route=game.Route;
            NavigationHeader(p,route.OrbitalHop?"ORBITAL WARP":"IN WARP");
            if(route.OrbitalHop) OrbitTrack(p,route.Progress);
            else TransferTrack(p,route);
            p.Text(-164,-27,"TO",14,Muted,true);
            p.Text(-164,-59,route.Destination,22,Cyan,true,142);
            p.Text(0,-27,"PASSAGE",14,Muted,true);
            p.Text(0,-59,$"{route.Progress*100:0.0}%",22,White,true);
            p.Text(164,-27,"ARRIVAL IN",14,Muted,true);
            p.Text(164,-59,TimeLeft(route.SecondsLeft),22,White,true,136);
        }

        // Project the surveyed clearing onto the local tangent plane. Use the
        // central angle for range, including crossings of the date line.
        internal static Vector2 SiteVector(int world,double latitude,double longitude,double siteLatitude,double siteLongitude)
        {
            double delta=siteLongitude-longitude;
            double x=System.Math.Sin(siteLatitude), y=System.Math.Cos(siteLatitude)*System.Math.Cos(delta);
            double sin=System.Math.Sin(latitude), cos=System.Math.Cos(latitude);
            var bearing=new Vector2((float)(cos*x-sin*y),(float)(System.Math.Cos(siteLatitude)*System.Math.Sin(delta)));
            double angle=System.Math.Atan2(bearing.magnitude,sin*x+cos*y);
            float range=(float)(angle*OceanWorld.RadiusOf(world));
            return bearing.sqrMagnitude<1e-24f ? Vector2.up*range : bearing*(range/bearing.magnitude);
        }

        static string Distance(float m) => m<1000?$"{m:0.#} M":$"{m*.001f:0.#} KM";
        static int Bearing(float x,float z) => Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(x,z)*Mathf.Rad2Deg,360))%360;

        static int Bearing(Vector2 direction) => Bearing(direction.x,direction.y);

        // On all scopes the bow stays up, even in a slip or a vertical climb.
        static void Bow(Panel p,Vector2 c)
        {
            var tip=c+Vector2.up*8;
            for(int pass=0;pass<2;pass++)
            for(int side=-1;side<=1;side+=2)
            {
                var wing=c+new Vector2(side*7,-6);
                p.Line(wing,tip,pass==0?7:3.5f,pass==0?CabinLight.Hull:White);
            }
        }

        static void Compass(Panel p,Vector2 c,float radius,float heading)
        {
            for(int i=0;i<36;i++)
            {
                var d=Direction(i*10-heading);
                bool cardinal=i%9==0;
                p.Line(c+d*(cardinal?8:radius-(i%3==0?10:5)),c+d*radius,1.6f,cardinal?Grid:Muted);
                if(!cardinal) continue;
                var label=c+d*(radius+11);
                p.Text(label.x,label.y-6,i switch {0=>"N",9=>"E",18=>"S",_=>"W"},17,i==0?Cyan:White,true);
            }
        }

        static void North(Panel p,Vector2 c,float heading,float radius=67)
        {
            var d=Direction(-heading);
            var label=c+d*radius;
            p.Bar(label.x-9,label.y,18,18,CabinLight.Hull);
            p.Text(label.x,label.y-6,"N",17,Cyan,true);
            if(radius<80) p.Line(c+d*78,c+d*95,4,Cyan);
        }

        // Surface arc to the geometric terminator. Account for the finite
        // star distance, and keep an eclipse distinct from the night side.
        public static (int heading,float metres,float elevation,bool eclipse) Daylight(
            int world,double latitude,double longitude,double epoch)
        {
            var sun=SolarSystem.Surface(world,latitude,longitude,0,epoch);
            var d=sun.Direction;
            double radius=OceanWorld.RadiusOf(world);
            double horizontal=System.Math.Sqrt(d.x*d.x+d.z*d.z)*sun.Distance;
            double vertical=d.y*sun.Distance+radius;
            double centre=System.Math.Sqrt(horizontal*horizontal+vertical*vertical);
            double angle=System.Math.Atan2(horizontal,vertical)-System.Math.Acos(radius/centre);
            float elevation=Mathf.Asin(Mathf.Clamp(d.y,-1,1))*Mathf.Rad2Deg;
            return (Bearing(d.x,d.z),(float)(System.Math.Max(0,angle)*radius),elevation,
                elevation>=0 && sun.Visibility<.5f);
        }

        // What the thermometer on the hull shows.
        string Air() => "OUT "+game.Settings.Heat(game.Elements.Open*1.8f+32);

        (string label,Color tint) SurfaceLight()
        {
            var light=Daylight(OceanWorld.World,game.Latitude,game.SurfaceAngle,BinarySystem.Time);
            if(light.eclipse) return ("ECLIPSE",Gold);
            if(light.elevation<0) return ($"{Air()[4..]}  TO DAY {light.heading:000}° {SpaceRange(light.metres*.001)}",Gold);
            return ($"{Air()}   SUN +{light.elevation:0}°",Cyan);
        }

        // Swift's glass is 490 x 316 panel units. Leave the cabin reflection
        // visible through the backing and keep the rim outside the touch areas.
        void SwiftGlass(Panel p,bool layered=false)
        {
            p.Bar(-242,0,484,304,CabinLight.Alpha(CabinLight.Hull,.58f));
            // The bezel shades the upper edge. Fade inward behind the page.
            for(int i=0;i<4;i++)
                p.Bar(-238,148-4*i,476,4,CabinLight.Alpha(Color.black,.48f-.12f*i));

            bool aimed=standing>=0 && p==screens[standing];
            var edge=aimed?Gold:CabinLight.Alpha(Cyan,.46f);
            p.Bar(-230,151,460,3,edge);
            p.Bar(-230,-151,460,3,aimed?edge:CabinLight.Alpha(Muted,.25f));
            Side(-1);
            Side(1);

            void Side(int side)
            {
                float x=242*side;
                p.Line(new(x,139),new(x,-139),3,edge);
                p.Line(new(x,139),new(230*side,151),3,edge);
                p.Line(new(x,-139),new(230*side,-151),3,edge);
            }
            if(!layered && !aimed) p.Bar(-230,151,110,3,Cyan);
        }

        void Tab(Panel p,Rect area,int index,string label,bool lit=true,float inset=0)
        {
            var tint=focus==index?Gold:lit?Cyan:White;
            if(Swift)
            {
                p.Bar(area.x,area.center.y,area.width,area.height-4,CabinLight.Alpha(Grid,.68f));
                p.Bar(area.x,area.yMax-3,area.width,2,CabinLight.Alpha(Muted,.28f));
            }
            else p.Bar(area.x,area.center.y,area.width,area.height-4,Grid);
            float size=ReadingGlass?28:20;
            p.Text(area.center.x+inset*.5f,area.center.y-size*.35f,label,size,tint,true,area.width-8-inset,keepHeight:ReadingGlass);
            if(Swift && p==screens[0])
            {
                if(lit || focus==index) GlassEdge(p,area.x,area.y+2,area.width,tint);
                else p.Bar(area.x,area.y+2,area.width,1.5f,Grid);
            }
            else p.Bar(area.x,area.y,area.width,2.5f,lit || focus==index?tint:Muted);
        }

        void NavigationHeader(Panel p,string state,bool warn=false)
        {
            // The world the ship is at is always the selected one. Only a
            // crossing leaves the ship without a world.
            bool close=game.pointer.MapFocused && !game.pointer.AirFocused;
            if(close) Tab(p,BackTab,BackFocus,"< BACK");
            if(!game.Route.Active || game.Route.OrbitalHop)
            {
                var here=close?new Rect(-156,104,65,38):new Rect(-237,104,143,38);
                p.Bar(here.x,here.center.y,here.width,here.height-4,Here);
                p.Text(here.center.x+(close?0:9),116,game.Route.Origin,close?17:22,CabinLight.Hull,true,close?59:108);
                if(!close) DestinationMark(p,new(here.x+15,here.center.y),CabinLight.Hull);
            }
            else if(!close)
            {
                p.Bar(-235,124,4,19,Cyan);
                p.Text(-221,117,"CROSSING",20,White,false,128);
            }
            if(game.Warning is { Seconds: >0 } risk)
            {
                p.Bar(110,123,126,34,risk.Urgent?Red:Gold);
                p.Text(173,115,risk.Text,23,CabinLight.Hull,true,118);
            }
            else p.Text(173,118,state,18,warn?Gold:Cyan,true,124);
            p.Bar(-237,100,474,1.5f,Grid);
            if(!CanSurvey) return;
            bool scanning=Detector?.Enabled==true;
            string back=WeatherChart?"< WX":"< NAV";
            if(LifeMap)
            {
                if(OreMode) Tab(p,WorldTab,WorldFocus,"PULSE",Minerals.Running);
                else Tab(p,WorldTab,WorldFocus,scanning?"AUTO ON":"AUTO OFF",scanning);
                Tab(p,LifeTab,LifeFocus,WorldSurvey?"< WORLD":back);
            }
            else
            {
                Tab(p,WorldTab,WorldFocus,WorldSurvey?back:"WORLD",false);
                Tab(p,LifeTab,LifeFocus,"SCAN",OreMode?Minerals.Active:scanning || Detector?.Pulsing==true || Detector?.Holding==true);
            }
        }

        // Compare the exterior sensor to this column's sea-level atmosphere.
        // The mix belongs to the world even when the local sample is vacuum.
        void Survey(Panel p)
        {
            var wx=game.weather.Airflow;
            var air=WorldAtmosphere.Sample(OceanWorld.World,game.Altitude,wx.PressureSeverity);
            NavigationHeader(p,$"AIR {air.OxygenPercent:0.0}% O2");
            p.Text(-1,74,air.Vacuum?"VACUUM":"AT SHIP",18,air.Vacuum?Gold:Cyan,true);
            p.Text(164,74,"SEA LEVEL",18,Cyan,true);

            static string Pressure(float value) => value>0 && value<.1f?"<0.1":$"{value:0.0}";
            void Compare(float y,string label,string unit,string local,string reference)
            {
                p.Text(-230,y,label,19,White,false,125);
                p.Text(-95,y,unit,17,Muted);
                p.Text(-1,y-1,local,23,White,true,90);
                p.Text(164,y-1,reference,23,White,true,128);
            }
            Compare(42,"PRESSURE","kPa",Pressure(air.PressureKPa),Pressure(air.GroundPressureKPa));
            Compare(11,"O2 PARTIAL","kPa",Pressure(air.OxygenKPa),Pressure(air.GroundOxygenKPa));
            Compare(-20,"GRAVITY","M/S²",air.Gravity is >0 and <.01f?"<0.01":$"{air.Gravity:0.00}",$"{air.GroundGravity:0.00}");
            p.Bar(-235,-35,470,1.5f,Grid);

            float height=chart.Elevation(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,0);
            string ground=height<0?$"OCEAN   {Distance(-height)} DEEP":$"LAND   +{Distance(height)}";
            p.Text(-230,-61,ground,19,White,false,238);
            if(!game.InOrbit && game.Local.Clearance<200 && height>=0 && !game.WaterSite)
            {
                float slope=Vector3.Angle(game.Local.GroundNormal,Vector3.up);
                p.Text(62,-61,$"SLOPE  {slope:0.0}°",19,slope>TerrainChart.MaxSlope?Gold:White);
            }
            else p.Text(62,-61,$"CLOUD BASE {wx.LowestCloud:0} M",17,White,false,171);
            var wind=wx.SurfaceWind;
            var hazard=SurfaceHazard();
            var alert=HazardName(hazard);
            if(alert==null)
            {
                p.Text(-230,-93,$"SFC WIND FROM {Bearing(-wind.x,-wind.z):000}°   {wind.magnitude:0.0} M/S",18,White,false,278);
                p.Text(62,-93,$"STORM  {wx.Storm*100:0}%",19,wx.Storm>.75f?Gold:Cyan);
            }
            else
            {
                p.Text(-230,-93,$"SFC FROM {Bearing(-wind.x,-wind.z):000}°   {wind.magnitude:0.0} M/S",18,White,false,218);
                if(hazard.Acid>.02f) alert=(alert=="ACID RAIN"?"":alert+" / ")+$"ACID {hazard.Acid:0%}";
                p.Text(0,-93,alert,18,Red,false,234);
            }
            p.Bar(-235,-108,470,1.5f,Grid);
            p.Text(-230,-135,"LIFE   "+LifeStatus(),17,Detector?.Operating==true?Cyan:White,false,212);
            var light=SurfaceLight();
            p.Text(12,-135,light.label,17,light.tint,false,221);
        }

        // These pages describe the column below the ship, even from orbit.
        // Local exposure and the flight warning use conditions at the hull.
        OchreStorms.Reading SurfaceHazard() => game.weather.Airflow.Front(game.Latitude,game.SurfaceAngle).Hazard;

        internal static string HazardName(OchreStorms.Reading hazard) =>
            hazard.Tornado>=.2f?"TORNADO":hazard.Eye>.5f?"STORM EYE":hazard.Hurricane>=.4f?"HURRICANE":
            hazard.Acid>.02f?"ACID RAIN":null;

        // Courses span the whole planet, including beyond the weather plot.
        // Like HDG they are true bearings, with distance along the surface.
        internal static Vector2? StormCourse(double latitude,double longitude,float seconds,bool funnel)
        {
            if(OceanWorld.World!=OchreStorms.World) return null;
            Vector2? nearest=null;
            int count=funnel?OchreStorms.TornadoCount:OchreStorms.HurricaneCount;
            for(int i=0;i<count;i++)
            {
                var storm=funnel?OchreStorms.Tornado(i,seconds):OchreStorms.Hurricane(i,seconds);
                if(storm.Strength<.2f) continue;
                var course=SiteVector(OchreStorms.World,latitude,longitude,storm.East/OceanWorld.Radius,storm.North/OceanWorld.Radius);
                if(!nearest.HasValue || course.sqrMagnitude<nearest.Value.sqrMagnitude) nearest=course;
            }
            return nearest;
        }

        static void StormSymbol(Panel p,Vector2 point,bool funnel)
        {
            if(funnel)
            {
                p.Bar(point.x-8,point.y,16,15,CabinLight.Hull);
                for(int j=0;j<3;j++) p.Bar(point.x-6+2*j,point.y+4-4*j,12-4*j,2.5f,Gold);
                return;
            }
            p.Circle(point,5,7,CabinLight.Hull);
            p.Circle(point,5,3,Gold);
            p.Line(point+new Vector2(-5,0),point+new Vector2(-2,8),2.5f,Gold);
            p.Line(point+new Vector2(5,0),point+new Vector2(2,-8),2.5f,Gold);
        }

        void StormMarks(Panel p,Vector2 center,float heading,float seconds)
        {
            // Match TerrainChart's arc-metre grid, including wrapping north.
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            float scale=96/chart.Range;
            bool Project(OchreStorms.Vortex storm,out Vector2 point)
            {
                double z=System.Math.IEEERemainder(storm.North-north,2*System.Math.PI*OceanWorld.Radius);
                var offset=TerrainChart.Relative(new((float)(storm.East-east),(float)z),heading)*scale;
                point=center+offset;
                return Mathf.Max(Mathf.Abs(offset.x),Mathf.Abs(offset.y))<=87 && offset.sqrMagnitude>13*13;
            }
            for(int i=0;i<OchreStorms.HurricaneCount;i++)
            {
                var storm=OchreStorms.Hurricane(i,seconds);
                if(Project(storm,out var eye)) StormSymbol(p,eye,false);
            }
            // At continental scales the funnels would merge into the eye.
            if(chart.Range>100000) return;
            for(int i=0;i<OchreStorms.TornadoCount;i++)
            {
                var storm=OchreStorms.Tornado(i,seconds);
                if(storm.Strength>=.2f && Project(storm,out var tip)) StormSymbol(p,tip,true);
            }
        }

        void MapSurface(Panel p,Vector2 center,bool wide,bool weather=false,float radius=TerrainChart.Radius)
        {
            int rear=p.VertexCount;
            chart.Draw(p,center,game,wide,weather,radius);
            if(Swift) p.Recess(rear,.003f);
        }

        void WeatherMap(Panel p)
        {
            var c=WeatherCentre;
            MapSurface(p,c,Wide,true);
            var air=game.weather.Airflow;
            float heading=TerrainChart.Heading(game);
            // Leave the rim clear for the rotating north indicator.
            const float spacing=.45f;
            double step=chart.Range*spacing/OceanWorld.Radius;
            for(int row=-1;row<=1;row++)
            for(int col=-1;col<=1;col++)
            {
                // Sample the patch under this screen cell, then bring the
                // resulting geographic wind vector back into the bow frame.
                var cell=new Vector2(col,row);
                var offset=TerrainChart.Relative(cell,-heading);
                var wx=air.Forecast(game.Latitude+offset.x*step,game.SurfaceAngle+offset.y*step);
                var flow=TerrainChart.Relative(new Vector2(wx.Wind.x,wx.Wind.z),heading);
                if(flow.magnitude<.2f) continue;
                var tip=flow.normalized;
                var side=Vector2.Perpendicular(tip);
                bool here=col==0 && row==0;
                float length=Mathf.Clamp(flow.magnitude,9,15);
                var point=c+cell*(96*spacing);
                var head=point+tip*(here?length+13:length);
                var tint=here?Cyan:White;
                p.Line(point+tip*(here?13:-length),head,2.5f,tint);
                p.Line(head,head-tip*7+side*5,2.5f,tint);
                p.Line(head,head-tip*7-side*5,2.5f,tint);
            }
            if(OceanWorld.World==OchreStorms.World) StormMarks(p,c,heading,air.Seconds);
            Bow(p,c);
            North(p,c,heading,90);
            if(InspectingWeather && InspectWeather(p,air,heading)) return;
            var surface=air.Front(game.Latitude,game.SurfaceAngle);
            var hazard=surface.Hazard;
            var alert=surface.Warning;
            NavigationHeader(p,alert.Length>0?alert:"SURFACE WX",alert.Length>0);
            var wind=surface.SurfaceWind;
            Readout(p,55,$"WIND FROM {Bearing(-wind.x,-wind.z):000}°",$"{wind.magnitude:0.0} M/S",White);
            if(OceanWorld.World==OchreStorms.World)
            {
                p.Text(8,9,$"CLOUD  {air.CloudBase:0} - {air.CloudTop:0} M",18,White,false,226);
                p.Text(8,-17,$"STORM  {air.Storm*100:0}%",17,air.Storm>.75f?Gold:Cyan,false,114);
                if(hazard.Acid>.02f) p.Text(132,-17,$"ACID {hazard.Acid:0%}",17,Red,false,102);
                p.Bar(8,-31,226,1.5f,Grid);
                for(int i=0;i<2;i++)
                {
                    bool funnel=i==1;
                    if(StormCourse(game.Latitude,game.SurfaceAngle,air.Seconds,funnel) is not Vector2 course) continue;
                    float y=-60-i*32;
                    StormSymbol(p,new(16,y+6),funnel);
                    p.Text(32,y,funnel?"FUNNEL":"EYE",17,White,false,75);
                    float range=course.magnitude;
                    string distance=range>=100000?$"{range*.001f:0} KM":Distance(range);
                    p.Text(111,y,range<1?"HERE":$"{Bearing(course):000}°  {distance}",18,Gold,false,124);
                }
            }
            else
            {
                Readout(p,-8,"CLOUD LAYER",$"{air.CloudBase:0} - {air.CloudTop:0} M",White);
                Readout(p,-71,"STORM BELOW",$"{air.Storm*100:0}%",air.Storm>.75f?Gold:Cyan);
            }
            p.Bar(-235,-111,470,1.5f,Grid);
            p.Text(-233,-135,$"HDG {Bearing(Direction(heading)):000}°   {Distance(chart.Range)}",17,White,false,193);
            WeatherAdvisory(p,air,surface);
        }

        static void House(Panel p,Vector2 marker)
        {
            foreach(var stroke in Landmark.Sign(PlaceKind.Home))
                for(int n=1;n<stroke.Length;n++) p.Line(marker+stroke[n-1]*8,marker+stroke[n]*8,2,Landmark.Tint(PlaceKind.Home));
        }

        void SurfaceReading(Panel p,float y,string key,string value,Color tint)
        {
            if(!Swift) { Readout(p,y,key,value,tint); return; }
            p.Text(8,y+14,key,21,Muted,false,226,keepHeight:true);
            p.Text(8,y-22,value,38,tint,false,226,keepHeight:true);
        }

        void Navigation(Panel p)
        {
            if(Swift)
            {
                SwiftGlass(p,true);
                p.ReadingPower=Mathf.Clamp01(game.PowerPercent/15);
                CanopyReflection(p);
            }
            chartHeading=TerrainChart.Heading(game);
            if(!CanSurvey)
            {
                InspectingWeather=false;
                if(!Swift) WeatherChart=WorldSurvey=LifeMap=false;
            }
            if(routeMap && CanSurvey) { RouteMap(p); return; }
            if(AirOnNav) { Environment(p); return; }
            if(game.Route.Active) { Passage(p); return; }
            if(CanSurvey && LifeMap) { LifeDisplay(p); return; }
            if(CanSurvey && WorldSurvey) { Survey(p); return; }
            if(CanSurvey && WeatherChart) { WeatherMap(p); return; }
            if(game.InOrbit) { Orbital(p); return; }
            bool low=game.Hovering && game.Local.Clearance<80;
            bool acid=game.Exposure.HullAcid>.02f;
            bool leaving=game.Route.DestinationSet;
            string course=$"HDG {Bearing(Direction(TerrainChart.Heading(game))):000}°";
            string state=leaving?course:low?game.WaterSite?"OVER WATER":"OVER LAND":"SURFACE";
            NavigationHeader(p,acid?$"ACID {game.Exposure.HullAcid:0%}":game.Afloat && !leaving?"SWELL":state,acid);

            var c=new Vector2(-125,-6);
            float heading=TerrainChart.Heading(game);
            var nose=Direction(heading);
            var v=game.Local.Velocity;
            const int lookAhead=8;
            var track=new Vector2(v.x,v.z)*lookAhead;
            bool moving=game.Hovering && track.sqrMagnitude>4;
            // The eight-second track is a straight-line advisory. A real
            // warning supersedes it with the predicted powered trajectory.
            var risk=game.Warning;
            bool active=risk is { Seconds: >0 };
            bool water=active && risk.Water;
            float conflict=active?risk.Seconds:
                risk.Enabled && game.Crew?.Visiting!=true && game.Hovering && (moving || v.y<0)?chart.TerrainWarning(game,lookAhead,out water):0;
            var site=LandingSite.Current;
            var guide=game.SurfaceGuide;
            bool pinned=guide.HasValue;
            bool home=guide?.Kind==PlaceKind.Home;
            var pin=pinned?SiteVector(OceanWorld.World,game.Latitude,game.SurfaceAngle,guide.Value.Latitude,guide.Value.Longitude):Vector2.zero;
            if(home && pin.magnitude<5) pinned=false;
            var flat=pinned?pin:site.Valid?SiteVector(OceanWorld.World,game.Latitude,game.SurfaceAngle,site.Latitude,site.Longitude):Vector2.zero;
            MapSurface(p,c,Wide);
            Finds(p,c,heading);
            p.Circle(c,48,1.5f,Muted);
            p.Circle(c,95,1.5f,Muted);
            for(int i=0;i<36;i++)
            {
                var d=Direction(i*10-heading);
                p.Line(c+d*95,c+d*(i%3==0?85:91),1.8f,White);
            }
            North(p,c,heading);
            if(moving)
            {
                var point=active?risk.Contact:track*(conflict>0?conflict/lookAhead:1);
                var nextPoint=c+Vector2.ClampMagnitude(TerrainChart.Relative(point,heading)*(96/chart.Range),96);
                Color color=conflict>0?(active && risk.Urgent?Red:Gold):Cyan;
                p.Line(c,nextPoint,2.5f,color);
                p.Circle(nextPoint,4,2.5f,color);
            }
            if(flat.magnitude>.1f)
            {
                var marker=c+Vector2.ClampMagnitude(TerrainChart.Relative(flat,heading)*(96/chart.Range),87);
                if(home && pinned) House(p,marker);
                else if(pinned) DestinationMark(p,marker,Cyan);
                else p.Circle(marker,7,3,Gold);
            }
            PlaceMarks(p,c,heading);
            Bow(p,c);

            var air=game.weather.Airflow;
            var wind=air.SurfaceWind;

            if(!low && (pinned || site.Valid))
            {
                string bearing=flat.magnitude<.1f?"HERE":$"{Bearing(flat):000}°";
                SurfaceReading(p,55,(pinned?StarMap.ShortName(guide.Value.Name,14):"SITE")+"   /   "+bearing,Distance(flat.magnitude),pinned?Cyan:Gold);
            }
            else if(low)
            {
                if(game.WaterSite)
                    SurfaceReading(p,55,"WIND OVER WATER",$"{wind.magnitude:0.0} M/S   {Bearing(-wind.x,-wind.z):000}°",White);
                else
                {
                    float slope=Vector3.Angle(game.Local.GroundNormal,Vector3.up);
                    int dry=chart.DryPads(game);
                    SurfaceReading(p,55,"SLOPE   /   DRY PADS",$"{slope:0.0}°   /   {dry} OF 4",TerrainChart.LandingTint(slope,dry));
                }
            }
            else
            {
                string label=moving?$"TRACK   /   {Bearing(track):000}°":"GROUND SPEED";
                SurfaceReading(p,55,label,$"{track.magnitude/lookAhead:0.0} M/S",Cyan);
            }
            if(FindsLine(p,-8)) {}
            else if(low || game.Afloat && game.EngineOn)
            {
                var drift=Drift(v,nose);
                SurfaceReading(p,-8,low?"DRIFT   /   M/S":"WAY   /   M/S",$"{drift.x:R 0.0;L 0.0;0}   {drift.y:FWD 0.0;AFT 0.0;0}",
                    drift.magnitude>5?Gold:White);
            }
            else SurfaceReading(p,-8,"SURFACE WIND",$"{wind.magnitude:0} M/S   {Bearing(-wind.x,-wind.z):000}°",White);
            if(game.Afloat)
            {
                float heave=game.Local.Position.y-OceanWorld.Waterline(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius);
                SurfaceReading(p,-71,"HEAVE",$"{heave:+0.00;-0.00;0.00} M",Cyan);
            }
            else if(conflict>0) SurfaceReading(p,-71,water?"WATER IMPACT":"TERRAIN AHEAD",$"{conflict:0.0} S",
                active && risk.Urgent?Red:Gold);
            else if(low)
                SurfaceReading(p,-71,"CLEARANCE",$"{game.Local.Clearance:0.0} M",Cyan);
            else
            {
                // The cyan ground-track dot marks the sampled weather at
                // constant horizontal velocity, independent of nose direction.
                var wx=air.Forecast(game.Latitude+(moving?track.x/OceanWorld.Radius:0),
                    game.SurfaceAngle+(moving?track.y/OceanWorld.Radius:0),moving?lookAhead:0);
                SurfaceReading(p,-71,moving?$"STORM   /   TRACK +{lookAhead} S":"STORM   /   LOCAL",
                    $"{wx.Storm*100:0}%",wx.Storm>.7f?Gold:Cyan);
            }
            var light=SurfaceLight();
            p.Bar(-235,-111,470,1.5f,Grid);
            if(leaving) { DestinationLine(p,Gold); return; }
            // Leave more of the row for the night bearing and distance.
            if(Swift && !ShowTerrainSwitch)
            {
                p.Text(-232,-138,$"{course}  RANGE {Distance(chart.Range)}",26,White,false,207,keepHeight:true);
                p.Text(-14,-138,light.label,26,light.tint,false,247,keepHeight:true);
                return;
            }
            if(!ShowTerrainSwitch || !ShowFlightTabs) p.Text(-232,-135,$"{course}    RANGE {Distance(chart.Range)}",17,White,false,229);
            if(ShowTerrainSwitch) TerrainSwitch(p);
            else p.Text(12,-135,light.label,17,light.tint,false,221);
        }

        // Ground velocity in the ship's horizontal frame, independent of bank.
        public static Vector2 Drift(Vector3 velocity,Vector2 nose) =>
            new(velocity.x*nose.y-velocity.z*nose.x,velocity.x*nose.x+velocity.z*nose.y);

        static Vector2 Direction(float degrees)
        {
            float a=degrees*Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a),Mathf.Cos(a));
        }

        // Aviation convention is positive nose up and right wing down.
        // Use the rendered pose, including the water response and ground slope.
        public static Vector2 AttitudeDegrees(Quaternion rotation,float axialBank=0)
        {
            var vertical=Quaternion.Inverse(rotation)*Vector3.up;
            // Nose vertical has no projected horizon. Retain the commanded
            // bank instead of taking atan2 of two floating-point residuals.
            float bank=vertical.x*vertical.x+vertical.y*vertical.y<1e-8f ? -axialBank:
                Mathf.Atan2(-vertical.x,vertical.y)*Mathf.Rad2Deg;
            return new(Mathf.Asin(Mathf.Clamp(vertical.z,-1,1))*Mathf.Rad2Deg,bank);
        }

        // A continuation of the dial's pitch scale behind both readouts.
        // Clip each parallel to the glass, including during inverted flight.
        static void HorizonBand(Panel p,Vector2 dial,Vector2 attitude,float light,bool reflections)
        {
            int rear=p.VertexCount;
            var up=Direction(-attitude.y);
            var right=new Vector2(up.y,-up.x);
            for(int step=-3;step<=3;step++)
            {
                var center=dial+up*((step*5-attitude.x)*PitchScale);
                float start=-300,end=300;
                if(!Clip(center.x,right.x,232,ref start,ref end) ||
                   !Clip(center.y+5,right.y,87,ref start,ref end)) continue;
                var a=center+right*start;
                var b=center+right*end;
                if(reflections) p.Line(a,b,PitchScale*5,CabinLight.Alpha(Sky,light*(.52f-.11f*Mathf.Abs(step))));
                p.Line(a,b,step==0?3:1.5f,CabinLight.Alpha(Cyan,light*(step==0?.36f:.12f)));
            }
            p.Recess(rear,.003f);

            static bool Clip(float origin,float slope,float half,ref float start,ref float end)
            {
                if(Mathf.Abs(slope)<.00001f) return Mathf.Abs(origin)<=half;
                float mid=-origin/slope, reach=half/Mathf.Abs(slope);
                start=Mathf.Max(start,mid-reach);
                end=Mathf.Min(end,mid+reach);
                return end>start;
            }
        }

        const float PitchScale=2.55f;
        static readonly Color Sky=new(.024f,.14f,.235f);

        float GlassSun => Mathf.InverseLerp(-.1f,.3f,game.Sun.Direction.y);
        float GlassLight => Mathf.Lerp(.55f,1,GlassSun)*Mathf.Lerp(.4f,1,game.PowerPercent/15);

        void CanopyReflection(Panel p)
        {
            if(!game.Settings.reflections) return;
            var eye=p.Mount.InverseTransformPoint(game.eyes.transform.position);
            float x=Mathf.Clamp(eye.x/Mathf.Max(.1f,-eye.z)*180,-150,150);
            p.Line(new(x-44,87),new(x+44,-92),48,CabinLight.Alpha(Muted,.012f+.028f*GlassSun));
        }

        void GlassEdge(Panel p,float x,float y,float width,Color tint)
        {
            float light=GlassLight;
            if(game.Settings.reflections) p.Bar(x,y,width,9,CabinLight.Alpha(tint,.13f*light));
            p.Bar(x,y,width,3,CabinLight.Alpha(tint,light));
        }

        void FlightGlass(Panel p,Vector2 attitude,bool engine,bool gear,Color gearColor,bool takeover)
        {
            HorizonBand(p,Dial,attitude,GlassLight,game.Settings.reflections);
            CanopyReflection(p);
            if(gear && !takeover) GlassEdge(p,-57,107,82,gearColor==White?Cyan:gearColor);
            if(engine) GlassEdge(p,-41,-76,82,game.Boosting?Gold:Cyan);
        }

        static void Horizon(Panel p,Vector2 attitude,Vector2 dial,bool glass)
        {
            const float r=62, scale=PitchScale;
            var up=Direction(-attitude.y);
            var right=new Vector2(up.y,-up.x);
            float offset=-attitude.x*scale;
            int rear=p.VertexCount;
            var earth=new Color(.14f,.062f,.024f);
            if(glass) p.Cap(dial,r,-up,-offset,earth);
            else p.Circle(dial,r*.5f,r,earth);
            p.Cap(dial,r,up,offset,Sky);
            for(int pitch=-85;pitch<=85;pitch+=5)
            {
                float y=pitch*scale+offset;
                if(Mathf.Abs(y)>=r) continue;
                float span=Mathf.Sqrt(r*r-y*y);
                var center=dial+up*y;
                if(pitch==0)
                {
                    p.Line(center-right*span,center+right*span,3.5f,White);
                    continue;
                }
                bool major=pitch%10==0;
                float width=Mathf.Min(span,major?22:10);
                if(pitch<0 && width>5)
                {
                    p.Line(center-right*width,center-right*4,2,White);
                    p.Line(center+right*4,center+right*width,2,White);
                }
                else p.Line(center-right*width,center+right*width,2,White);
            }
            if(glass) p.Recess(rear,.003f);
            p.Circle(dial,r,2,glass?Cyan:Muted);
            for(int i=-6;i<=6;i++)
            {
                var d=Direction(i*15);
                p.Line(dial+d*65,dial+d*(i%2==0?76:70),i==0?4:2,White);
            }
            p.Line(dial+up*76-right*6,dial+up*64,3,Gold);
            p.Line(dial+up*76+right*6,dial+up*64,3,Gold);
            // Fixed aircraft symbol remains visible across the horizon.
            for(int pass=0;pass<2;pass++)
            {
                float thickness=pass==0?8:4;
                Color color=pass==0?CabinLight.Hull:glass?Cyan:Gold;
                for(int side=-1;side<=1;side+=2)
                {
                    Vector2 corner=dial+Vector2.right*(side*17);
                    p.Bar(corner.x,corner.y,side*25,thickness,color);
                    p.Line(corner+Vector2.up*2,corner-Vector2.up*9,thickness,color);
                }
                p.Bar(dial.x-5,dial.y,10,thickness,color);
            }
        }

        // H brakes along the velocity vector. Resolve the stopping range
        // vertically so a fast, shallow approach is not reported as a dive.
        public static float VerticalBrakeDistance(float speed,float verticalSpeed,float accelerationScale=1)
        {
            if(speed<=0 || verticalSpeed>=0) return 0;
            return ProximityFlight.BrakeDistance(speed,accelerationScale)*Mathf.Clamp01(-verticalSpeed/speed);
        }

        // Forecast H in still air. Speed adds lift only while moving, so the
        // engines must support the load unaided at the end of the stop.
        internal static float VerticalBrakeDistance(Vector3 velocity,float altitude,Quaternion pose,
            float scale,float lift,float dragScale,float spool)
        {
            float drop=0;
            for(int i=0;i<128 && velocity.y<0;i++)
            {
                float height=Mathf.Max(0,altitude-drop);
                float pull=Orbit.GravityAt(height);
                if(lift+ShipMass.LiftReserve(height)<=pull) return float.PositiveInfinity;
                if(spool>=1 && velocity.sqrMagnitude<.01f) break;
                float air=Squall.DensityAt(height);
                // Short steps through ignition, then resolve the controller's
                // response time even on a light hull.
                float dt=Mathf.Min(spool<1?.1f:.25f,.16f/scale);
                var gravity=Vector3.down*pull;
                float radius=(float)OceanWorld.Radius+height;
                Vector3 Acceleration(Vector3 v,float engineSpool) => gravity+
                    Vector3.up*((v.x*v.x+v.z*v.z)/radius)+
                    ProximityFlight.Thrust(pose,Vector3.zero,1,true,v,gravity,height,air,dt,
                        Vector3.zero,engineSpool,scale,dragScale,lift:lift)+
                    ProximityFlight.Drag(-v,air,pose,dragScale);
                var mid=velocity+Acceleration(velocity,spool)*(.5f*dt);
                velocity+=Acceleration(mid,DriveResponse.Step(spool,true,.5f*dt))*dt;
                drop-=Mathf.Min(0,mid.y)*dt;
                spool=DriveResponse.Step(spool,true,dt);
            }
            // Finish the trim, or the remaining track of a long orbital burn.
            return drop+VerticalBrakeDistance(velocity.magnitude,velocity.y,scale);
        }

        // The quest and the panel refresh independently. As with terrain and gear,
        // require three clear seconds before treating a prompt as a new approach.
        const float BrakeClear=3;
        float brakeRearm;
        internal void BrakePrompt()
        {
            if(game.Hull!=ShipType.Swift || game.Seat!=Expedition.Station.Helm || game.Halted || AudioListener.pause ||
                !game.EngineOn || game.Holding || game.SafeBraking || !game.Power.Live) return;
            bool entering=Time.time>=brakeRearm;
            brakeRearm=Time.time+BrakeClear;
            if(entering && game.Warning.Seconds<=0 && !game.Warning.Calling) game.sounds.BrakeWarning();
        }

        string OrbitCue()
        {
            var path=game.Path;
            if(path.OrbitSafe) return "ORBIT   /   CUT ENGINES";
            if(path.NeedsOrbitBrake) return "BRAKE AND HOLD";
            var along=path.LocalVelocity;
            along.y=0;
            float turn=along.magnitude<1?0:Vector3.SignedAngle(Vector3.ProjectOnPlane(game.Rotation*Vector3.forward,Vector3.up),along,Vector3.up);
            string way=Mathf.Abs(turn)<5?"AHEAD":$"{(turn>0?"RIGHT":"LEFT")} {Mathf.Abs(turn):0}°";
            double missing=System.Math.Max(1,System.Math.Ceiling(path.AirClearSpeed-along.magnitude));
            return $"HORIZON {way}   +{missing:0} M/S";
        }

        void Flight(Panel p)
        {
            if(Swift) SwiftGlass(p,!game.Route.Active);
            bool takeover=game.SafeBraking && game.Crew?.Visiting!=true;
            if(Driller && wellPage && !takeover) { ShowWell(p); return; }
            var mass=game.Mass;
            bool flying=game.Local.Active;
            bool space=game.InOrbit;
            float rate=game.VerticalSpeed;
            bool approach=flying && game.Local.Clearance<40 && rate<0;
            bool sea=approach && game.WaterSite;
            float contact=sea ? -rate : game.Local.ContactSpeed;
            float limit=sea ? HullDamage.WaterLimit : HullDamage.GearLimit;
            bool warp=game.Route.Active;
            bool fastLevel=space && game.Altitude<=ProximityFlight.DeepAltitude && game.PilotSpeed>6000 &&
                Mathf.Abs(rate)<game.PilotSpeed*.05f;
            // Among orbiting rocks H holds the ship against them.
            bool rocks=space && game.Debris.Traffic.HasValue;
            bool gearRisk=game.LegsOutWarning && game.FlightRefusal==null;
            var gearColor=gearRisk && game.Crew?.Visiting!=true && game.damage.GearLoad>1?Red:
                gearRisk || game.damage.LegsIntact<4 || !game.GearDown && approach?Gold:White;
            bool engine=game.EngineOn;
            bool offAtDial=Swift && !engine && !game.Starting && game.EngineSpool<=0;
            if(!Swift && game.pointer.AirFocused) Environment(p);
            else
            {
                var state=warp?"TRANSFER":game.Debris.Anchored?"ON ROCK":
                    game.Holding?game.PilotSpeed>1?rocks?"MATCHING":"BRAKING":rocks?"WITH ROCKS":"HOLD":rocks?"IN BELT":
                    fastLevel && game.EngineOn && game.Translation.z>0?"TRAVERSE":
                    space?!game.Path.IsBound?"ESCAPE":game.Path.OrbitSafe?"ORBIT":"BALLISTIC":
                    flying?rate>1?"CLIMB":rate< -1?"DESCENT":game.PilotSpeed>1?"CRUISE":"HOVER":
                    game.Local.Aground?"AGROUND":game.Afloat?game.Translation.sqrMagnitude>.01f?"UNDER WAY":"AFLOAT":"LANDED";
                if(!space && !flying && !game.WaterSite && game.Crew?.Visiting!=true && !game.steps.Laddered)
                    state=game.steps.FlightState;
                var hands=game.Hands;
                int hold=hands.Charging;
                bool pending=hold>=0 && Hands.Rows[hold].On==Ctx.Flight;
                if(takeover)
                {
                    // The lower row can be below the windscreen during a dive.
                    p.Bar(-98,123,333,36,Gold);
                    p.Text(68,115,"AUTOPILOT ENGAGED",24,CabinLight.Hull,true,320);
                    p.Bar(-237,100,474,1.5f,Grid);
                }
                else
                {
                    if(pending) state=Hands.Rows[hold].Act switch
                    {
                        Act.Engine=>"ENGINE CUT",
                        Act.Warp=>"WARP",
                        _=>"LEAVE HELM"
                    };
                    Header(p,Driller || FlightAirButton?"":"FLIGHT",state,pending);
                }
                if(pending) p.Bar(-237,100,474*hands.Charge,7,Gold);
                if(FlightAirButton) Tab(p,FlightAirTab,AirFocus,"AIR + H2O");
                if(Driller) Tab(p,WellTab,WellFocus,"WELL >");
                string gear=game.GearDown || game.GearBlocked ? $"GEAR {game.damage.LegsIntact}/4" : "GEAR UP";
                if(!takeover) p.Text(-16,118,gear,17,gearColor,true,150);
                var attitude=warp?Vector2.zero:AttitudeDegrees(game.Rotation,game.Bank);
                bool glass=Swift && !warp;
                if(glass) FlightGlass(p,attitude,engine,game.GearDown,gearColor,takeover);
                float limiter=game.Limiter;
                Color tint=focus==LimiterFocus || game.Boosting?Gold:Cyan;
                p.Circle(Dial,87,8,Grid,2*Sweep,-Sweep);
                // The bar is the ship's speed and the thumb the limit, on one scale.
                if(space || flying || game.Afloat) p.Circle(Dial,87,8,tint,2*Sweep*Expedition.LimiterAt(game.PilotSpeed),-Sweep);
                var thumb=Dial+Direction((2*limiter-1)*Sweep)*87;
                // The tiny knob needs fewer segments than the rail.
                p.Circle(thumb,6,7,White,segmentDegrees:glass?18:6);
                p.Circle(thumb,3,6,tint,segmentDegrees:glass?30:6);
                if(warp)
                {
                    p.Text(Dial.x,Dial.y+10,"SPEED LIMIT",15,Muted,true);
                    p.Text(Dial.x,Dial.y-26,game.LimitText,25,White,true,150);
                    p.Text(Dial.x,Dial.y-63,"LOCKED",16,tint,true);
                    Readout(p,55,"SPEED",$"{game.Route.SpeedKm:0.0} KM/S",White);
                    Readout(p,-8,"RANGE LEFT",SpaceRange(game.Route.DistanceKm),White);
                    float net=game.Power.NetKW;
                    Readout(p,-71,net<0?"BATTERY CHARGING":net>0?"BATTERY DRAIN":"NET POWER",PowerRate(net),Cyan);
                }
                else
                {
                    Horizon(p,attitude,Dial,glass);
                    // Keep the course visible when stopping distance takes the bottom line.
                    string mode=game.Boosting?"BOOST":game.Cruising?"CRUISE":$"LIM  {game.LimitText}";
                    if(game.Cruising && (approach || flying && rate< -limit || fastLevel)) mode=game.CruiseWay+mode;
                    // Wait for the warning row before drawing Swift’s steady off state.
                    if(!offAtDial) p.Text(Dial.x,-99,game.Starting?$"SPOOL  {game.EngineSpool*100:0}%":engine?mode:game.EngineSpool>0?"STOPPING":"ENGINE OFF",19,game.DriveReady?tint:Gold,true,132);

                    if(glass)
                    {
                        p.Text(-167,-57,$"PITCH {attitude.x:+0.0;-0.0;0.0}°",21,White,true,141,keepHeight:true);
                        p.Text(167,-57,$"BANK {attitude.y:R 0.0;L 0.0;0.0}°",21,Mathf.Abs(attitude.y)>45?Gold:White,true,141,keepHeight:true);
                    }
                    else
                    {
                        p.Text(3,72,"PITCH",17,Muted);
                        p.Text(125,72,"BANK",17,Muted);
                        p.Text(3,40,$"{attitude.x:+0.0;-0.0;0.0}°",23,White,false,108);
                        p.Text(125,40,$"{attitude.y:R 0.0;L 0.0;0.0}°",23,Mathf.Abs(attitude.y)>45?Gold:White,false,110);
                        p.Bar(3,24,230,1.5f,Grid);
                    }

                    void Metric(float y,string name,string value,Color color)
                    {
                        if(glass)
                        {
                            p.Text(155,-96,$"{name} {value}",20,color,true,160,keepHeight:true);
                            return;
                        }
                        p.Text(3,y,name,17,Muted);
                        p.Text(65,y,value,23,color,false,170);
                    }
                    void Primary(float y,string name,string value)
                    {
                        if(!glass) { Metric(y,name,value,White); return; }
                        float x=name is "SPD" or "REL"?-167:167;
                        int unit=value.LastIndexOf(' ');
                        string label=name switch { "SPD"=>"SPEED", "ALT"=>"ALTITUDE", _=>name };
                        p.Text(x,55,label+"  "+value.Substring(unit+1),21,Cyan,true,138,keepHeight:true);
                        var ink=Color.Lerp(Muted,White,Mathf.Clamp01(game.PowerPercent/15));
                        p.Text(x,-15,value.Substring(0,unit),54,ink,true,138,keepHeight:true);
                    }
                    Primary(-8,rocks?"REL":"SPD",game.PilotSpeed>=10000?$"{game.PilotSpeed*.001f:0.00} KM/S":$"{game.PilotSpeed:0.0} M/S");
                    if(flying && game.Local.Clearance<200) Primary(-47,"AGL",$"{game.Local.Clearance:0.0} M");
                    else if(rocks && game.Debris.NearestRadius>0) Primary(-47,"ROCK",game.Debris.Clearance>=1000?$"{game.Debris.Clearance*.001f:0.00} KM":$"{game.Debris.Clearance:0.0} M");
                    else if(game.Altitude>ProximityFlight.DeepAltitude) Primary(-47,"ALT",SpaceRange(game.Altitude*.001));
                    else Primary(-47,"ALT",game.Altitude>=1000?$"{game.Altitude*.001f:0.00} KM":$"{game.Altitude:0.0} M");
                    if(!space && !flying && game.Crew?.Visiting!=true)
                    {
                        if(float.IsPositiveInfinity(mass.RatedKg)) Metric(-86,"MASS",$"{mass.Kilograms:N0} KG",White);
                        else Metric(-86,"LOAD",$"{mass.LoadKg/1000:0.0} / {mass.RatedKg/1000:0} T",mass.Strain>=1?Red:mass.Strain>0?Gold:White);
                    }
                    else if(!glass) Metric(-86,"V/S",Mathf.Abs(rate)>=10000?$"{rate*.001f:+0.00;-0.00;0.00} KM/S":$"{rate:+0.0;-0.0;0.0} M/S",
                        approach && contact>limit ? contact>8?Red:Gold:Cyan);
                }
            }
            if(warp)
            {
                p.Bar(-235,-107,470,1.5f,Grid);
                // The field keeps the heat of the star off. Whoever leaves it here burns.
                if(game.Sun.Flux>HullDamage.SolarLimit)
                    p.Text(0,-135,"PASSING THE STAR   /   STAY IN WARP",18,Gold,true,465);
                else if(game.HoldCaution is string transferAlert) p.Text(0,-135,transferAlert,18,Gold,true,465);
                else p.Text(0,-135,"IN WARP   /   AUTO CAPTURE",18,White,true,465);
                return;
            }
            void VerticalSpeed(bool large=false)
            {
                if(!Swift || !(space || flying || game.Crew?.Visiting==true)) return;
                float speed=Mathf.Abs(rate);
                var ink=approach && contact>limit ? contact>8?Red:Gold:Cyan;
                string value=speed>=10000?$"{speed*.001f:0.00} KM/S":$"{speed:0.0} M/S";
                bool moving=speed>=.05f;
                if(moving) p.VerticalArrow(large?-120:88,large?-127:-87,Mathf.Sign(rate)*(large?36:23),ink);
                else value="V/S  "+value;
                p.Text(large?25:168,large?-141:-95,value,large?39:23,large?White:ink,true,large?240:134,keepHeight:true);
            }

            float thrustScale=mass.AccelerationScale;
            bool descending=(space || flying) && rate<0;
            float drop=descending && (rate< -limit || mass.LiftAt(game.Altitude)<=Orbit.GravityAt(game.Altitude))
                ? VerticalBrakeDistance(game.PilotVelocity,game.Altitude,game.Rotation,
                    thrustScale*game.BoostGain,mass.Lift,mass.DragScale,game.EngineSpool) : 0;
            bool insufficient=float.IsPositiveInfinity(drop);
            float clearance=space?game.Altitude:game.Local.Clearance;
            bool urgent=game.Warning.Enabled && (space || flying) && rate< -limit && clearance<=drop-rate*3;
            string cue;
            Color color=White;
            if(game.damage.Debris)
            {
                cue="DRIVE LOCKED   /   HULL LOST";
                color=Red;
            }
            else if(game.Bay?.Isolated==true)
            {
                cue="DRIVE ISOLATED   /   ENGINEERING";
                color=urgent?Red:Gold;
            }
            else if(takeover)
            {
                cue=game.pointer.AirFocused?"AUTOPILOT ENGAGED":"BRAKING";
                color=Gold;
            }
            else if(game.Warning is { Seconds: >0 } risk)
            {
                string action=insufficient?"INSUFFICIENT LIFT":!engine?"ENGINE OFF":game.Holding?"BRAKING":"BRAKE";
                cue=$"{risk.Text}    /    {risk.Seconds:0.0} S    /    {action}";
                color=risk.Urgent?Red:Gold;
            }
            else if(space && game.Debris.Threat>0)
            {
                string action=!engine?"ENGINE OFF":game.Holding?"MATCHING":rocks?"MATCH SPEED":"TURN AWAY";
                cue=$"ROCK AHEAD    /    {game.Debris.Threat:0.0} S    /    {action}";
                color=game.Debris.Threat<5?Red:Gold;
            }
            else if(insufficient)
            {
                cue="INSUFFICIENT LIFT    /    CANNOT HOLD ALTITUDE";
                color=Red;
            }
            else if(urgent)
            {
                if(engine && !game.Holding) BrakePrompt();
                string action=game.Holding?"BRAKING":"BRAKE NOW";
                if(Swift && engine && !game.Local.Embedded)
                {
                    VerticalSpeed();
                    p.Bar(-230,-124,460,46,Red);
                    p.Text(0,-123,action,28,CabinLight.Hull,true);
                    p.Text(0,-142,$"EST DROP  {Distance(drop)}",19,CabinLight.Hull,true);
                    return;
                }
                cue=engine?$"{action}    /    EST DROP  {Distance(drop)}":"ENGINE OFF";
                color=Red;
            }
            else if(HullDamage.SolarHeat(game.Sun.Flux)>0)
            {
                bool burning=game.Sun.Flux>HullDamage.SolarLimit;
                cue=burning?"HULL OVERHEAT   /   FLY AWAY FROM STAR":"SOLAR HEAT   /   TURN AWAY FROM STAR";
                color=burning?Red:Gold;
            }
            else if(game.CrewFlightCue is string crewCue) { cue=crewCue; color=Gold; }
            else if(gearRisk && game.FlightRefusal!=Expedition.BrokenLeg)
            {
                string door=game.DoorLoad(out var bent) ?? bent;
                cue=door==null ? "GEAR DOWN, SLOW DOWN" : door+" / GEAR DOWN, SLOW DOWN";
                color=gearColor;
            }
            else if(game.FlightRefusal is string refusal) { cue=refusal; color=Gold; }
            else if(game.HoldCaution is string holdAlert)
            {
                cue=holdAlert;
                color=Gold;
            }
            else if(!game.damage.CanSeal)
            {
                cue="HULL DAMAGED   /   "+LeakAlert(game.damage.StrongestLeak);
                color=Gold;
            }
            else if(game.OnSuit && !game.systems.IsOn("Ventilation")) { cue="VENTILATION OFF"; color=Gold; }
            // The visor owns automatic answers. Repeat only the live safety cue
            // on the physical panel when the visor is switched off.
            else if(!game.Settings.hud && !game.Walk.Floating && game.Danger is string danger)
            {
                cue=danger;
                color=Red;
            }
            else if(offAtDial) { cue=Prone?Lying:""; color=Gold; }
            else if(!engine) { cue=(Prone?Lying+"    /    ":"")+"ENGINE OFF"; color=Gold; }
            else if(game.Starting) cue="ENGINE STARTING";
            else if(engine && !space && !flying && !game.Local.Settling && game.TooHeavyToLift)
            {
                cue="TOO HEAVY TO LIFT";
                color=Gold;
            }
            else if(game.Local.Embedded) { cue=""; color=Gold; }
            else if(game.Route.Assisting)
            {
                cue=game.Route.Waiting && game.Route.CanWait?
                    $"LANE IN {game.Route.WaitSeconds/game.Warp:0} S":"ALIGNING FOR WARP";
            }
            else if(game.DoorOpen)
            {
                cue=BlockedDoor ?? (game.DoorsLocked?"SEALING DOORS":game.DoorCaution);
                color=Gold;
            }
            else if(flying && rate< -limit)
            {
                string action=game.Holding?"BRAKING":"BRAKE";
                cue=$"{action}    /    EST DROP  {Distance(drop)}";
                color=Gold;
            }
            else if(game.Leveling) cue="LEVELING PITCH AND BANK";
            else if(space && game.Warp>1) { cue="TIME 30X"; color=Gold; }
            else if(space && game.GuidingOrbit && !game.Debris.Anchored)
            {
                p.Bar(-235,-107,470,1.5f,Grid);
                VerticalSpeed();
                p.Text(0,-142,OrbitCue(),34,game.Path.OrbitSafe?Cyan:Gold,true,465,keepHeight:true);
                return;
            }
            else if(fastLevel)
            {
                float stop=ProximityFlight.LevelBrakeDistance(game.PilotSpeed,game.Altitude,thrustScale);
                float surface=(float)(stop*OceanWorld.Radius/(OceanWorld.Radius+game.Altitude));
                cue=$"{(game.Holding?"BRAKING":"BRAKE")}   /   EST STOP {Distance(surface)}";
                color=Cyan;
            }
            else if(game.ThrustCut && flying) { cue="THRUST CUT BY IMPACT"; color=Gold; }
            else if(game.UpsideDown) { cue="UPSIDE DOWN"; color=Gold; }
            else if(game.LimitReached && !game.Cruising)
            {
                cue="AT SPEED LIMIT";
                color=Gold;
            }
            else if(game.Boosting && !game.Cruising && !approach) { cue=$"BOOST    /    BATTERY {game.PowerPercent:0}%"; color=Gold; }
            else if(game.Cruising && !approach) cue=$"CRUISE  {game.CruiseText}";
            else if(game.Debris.Anchored) cue="ANCHORED";
            else if(rocks) { cue=game.Holding?"MATCHING ROCKS":"IN BELT"; color=Cyan; }
            else if(space && !game.Route.DestinationSet && !game.Route.OrbitalHop)
                cue=game.Holding?"HOLDING POSITION":"NO DESTINATION";
            else if(space && game.PowerPercent<Transfer.WarpReserve) { cue="LOW WARP RESERVE"; color=Gold; }
            else if(space && game.Route.WaitRequired && !game.Route.CanWait)
            {
                cue=game.Route.Eclipsed?"DESTINATION IN ECLIPSE":"WARP PATH BLOCKED";
                color=Gold;
            }
            else if(space && game.Holding) cue="HOLDING POSITION";
            else if(space) { cue="WARP COURSE SET"; color=Cyan; }
            else if(game.Local.Aground) { cue="AGROUND"; color=Gold; }
            else if(game.Afloat) cue=game.Holding?"HOLDING POSITION":"AFLOAT";
            else if(!flying && game.Jacking) cue=game.GearDown ? "GEAR LOWERING" : "GEAR RAISING";
            else if(Swift && !space && game.GearDown && game.damage.LegsIntact<4 &&
                !game.WaterSite && !Prone && (!flying || contact<=limit)) cue=Expedition.BrokenLeg;
            else if(!flying) cue=Prone?Lying:game.GearDown?"ENGINE RUNNING":"GEAR RETRACTED";
            else if(flying && game.Local.Sprung && !game.Local.Lifting) cue=game.Holding?"GEAR LOADED":"SETTING DOWN";
            else if(approach && contact>limit)
            {
                cue=Mathf.Abs(game.Bank)>20?"EXCESS BANK":"LATERAL DRIFT";
                color=contact>8?Red:Gold;
            }
            else if(approach && !game.GearDown && !game.WaterSite)
            {
                cue=game.GearBlocked?"NO LEG LEFT TO LAND ON":"LANDING GEAR UP";
                color=Gold;
            }
            else if(approach && game.damage.LegsIntact<3 && !game.WaterSite) { cue="GEAR DAMAGED"; color=Gold; }
            else if(approach) { cue=sea?"WATER ENTRY RATE SAFE":"TOUCHDOWN RATE SAFE"; color=Cyan; }
            else if(game.Holding) cue="HOLDING POSITION";
            else if(Swift && !game.Local.Lifting && !game.Local.Embedded)
            {
                p.Bar(-235,-107,470,1.5f,Grid);
                if(offAtDial) p.Text(Dial.x,-99,"ENGINE OFF",19,Gold,true,132);
                VerticalSpeed(true);
                return;
            }
            else cue=game.Local.Lifting?"LIFTING":"FREE FLIGHT";
            VerticalSpeed();
            if(Swift && cue==Expedition.BrokenLeg && game.damage.LegsIntact<4 && !game.Local.Embedded)
            {
                if(offAtDial) p.Text(Dial.x,-99,"ENGINE OFF",19,Gold,true,132);
                LegDiagram(p);
                return;
            }
            p.Bar(-235,-107,470,1.5f,Grid);
            // A timed hazard or urgent descent can already carry the engine state.
            if(offAtDial && !cue.EndsWith("ENGINE OFF",System.StringComparison.Ordinal))
                p.Text(Dial.x,-99,"ENGINE OFF",19,Gold,true,132);
            // The legs can free a wreck with the engine off. Keep any higher priority warning beside the reading.
            if(game.Local.Embedded)
            {
                string progress=game.Local.Opening || game.Jacking && game.Local.Jacked
                    ? $"BREAKING FREE {100*game.Local.Given:0}%" : $"BURIED {100*game.Local.Buried:0}%";
                cue=cue.Length==0 ? progress : progress+"   /   "+cue;
            }
            // Keep the footer to the right of the Heron desk in the air close-up.
            if(game.pointer.AirFocused && game.ObservedHull==ShipType.Heron)
                p.Text(68,-135,cue,18,color,true,328);
            else p.Text(0,-135,cue,18,color,true,465);
        }

        void LegDiagram(Panel p)
        {
            // The space below PITCH lets the plan extend above the warning row.
            p.Bar(-104,-107,339,1.5f,Grid);
            const float x=-165;
            for(int i=0;i<3;i++) p.ChartPoint(x+25*(i-1),-143,Grid,3,i,0);
            p.ChartPoint(x-25,-94,Grid,3,0,1);
            p.ChartPoint(x,-73,Grid,3,1,1);
            p.ChartPoint(x+25,-94,Grid,3,2,1);

            string location="";
            var legs=ShipType.Swift.Legs;
            for(int i=0;i<legs.Length;i++)
            {
                var sole=legs[i].Sole;
                bool left=sole.x<0, front=sole.z>0;
                Vector2 foot=new(x+(left?-36:36),front?-92:-132);
                if(game.damage.LegIntact(i))
                    p.Circle(foot,4.5f,9,Cyan,segmentDegrees:18);
                else
                {
                    p.Line(foot-new Vector2(9,9),foot+new Vector2(9,9),5,Red);
                    p.Line(foot-new Vector2(9,-9),foot+new Vector2(9,-9),5,Red);
                    location=front ? left?"FRONT LEFT":"FRONT RIGHT" : left?"REAR LEFT":"REAR RIGHT";
                }
            }
            bool single=game.damage.LegsIntact==3;
            p.Text(-31,-137,single?"BROKEN LEG":"BROKEN LEGS",20,Muted,true,145);
            p.Text(142,-139,single?location:$"{4-game.damage.LegsIntact} OF 4",26,Red,true,175,keepHeight:true);
        }

        string Lying => (game.Rotation*Vector3.up).y switch { <-.5f=>"ON HER ROOF", <.5f=>"ON HER SIDE", _=>"ON HER BELLY" };
        bool Prone => !game.InOrbit && !game.Hovering && !game.Afloat && game.Local.Prone;

        string LeakAlert(HullDamage.Opening opening)
        {
            if(opening.Hatch) return opening.Point.z< -17 ? "STERN GATE LEAK" : "DOOR LEAK";
            if(Swift && game.ObservedHull.Walls.OnLeaf(opening.Point)) return "DOOR TORN / SEAL LOST";
            var point=opening.Point;
            return opening.Pane switch
            {
                HullDamage.Pane.Port=>"PORT GLASS LEAK",
                HullDamage.Pane.Starboard=>"STBD GLASS LEAK",
                HullDamage.Pane.Windscreen=>"SCREEN LEAK",
                HullDamage.Pane.Observation=>"WINDOW LEAK",
                _=>HullArea(point)+" HULL LEAK"
            };
        }

        static string HullArea(Vector3 point) => point.z>3?"FWD":point.z< -3?"AFT":
            point.x< -1?"PORT":point.x>1?"STBD":point.y>1?"ROOF":"BELLY";

        static string PowerRate(float net)
        {
            float kw=Mathf.Abs(net);
            if(kw<.001f) return kw==0?"0 kW":"<1 W";
            return kw>=1000?$"{kw*.001f:0.00} MW":kw<10?$"{kw:0.000} kW":$"{kw:0.0} kW";
        }

        string BlockedDoor => game.SideHatchOpen && game.HatchBlocked?"DOOR BLOCKED":
            game.RampUnsealed && game.RampBlocked?"STERN BLOCKED":null;
        bool RampRequested => game.Crew.Visiting?game.Crew.VisitingRampRequested:game.RampRequested;

        // The room behind the inner door is the open drill room and no hold.
        bool Airy => game.ObservedHull.Air.Airy;
        bool Swift => game.ObservedHull==ShipType.Swift;
        string Title(int circuit) => Circuits[circuit] switch
        {
            "Galley" when Airy=>"WORKSHOP",
            "Washroom" when game.ObservedHull.UtilityRoom=>"UTILITY",
            _=>CircuitTitles[circuit]
        };

        void Doors(Panel p)
        {
            bool stern=game.ObservedRamp!=null;
            var cargo=game.Bay.CargoDoor;
            float width=304f/(2+(stern?1:0)+(cargo!=null?1:0));
            float x=-232+width*.5f;
            void Status(string label,bool open,bool closing,bool blocked,bool secured=false,bool bent=false)
            {
                var state=!open?secured?"SECURE":"CLOSED":blocked?"BLOCKED":closing?"CLOSING":"OPEN";
                p.Text(x,-120,bent?label+" BENT":label,15,bent?Red:Muted,true,width-6);
                p.Text(x,-140,state,17,!open?Cyan:blocked?Red:Gold,true,width-6);
                x+=width;
            }
            // A lock request latches before the moving leaves reach their stops.
            bool secure=game.DoorsLocked && !game.DoorOpen;
            Status("DOOR",game.SideHatchOpen,!game.HatchRequested,game.HatchBlocked,secure,game.Bent(game.ObservedHull.Entry.Z));
            if(stern)
            {
                if(game.CargoRamp!=null && !game.Crew.Visiting)
                {
                    var tab=RampTab;
                    p.Bar(tab.x,tab.y+1,tab.width,2.5f,focus==RampFocus?Gold:Cyan);
                }
                Status("STERN",game.RampUnsealed,!RampRequested,game.RampBlocked,secure,game.Bent(game.ObservedHull.Aft.Sill.z));
            }
            var door=game.Bay.Door;
            Status(Airy?"SHOP":Swift?"HELM":game.ObservedHull.Plan!=null?"LOCK":"ENG BAY",door.Open || door.Progress>0,!door.Open,door.Occupied);
            if(cargo!=null) Status(Airy?"DRILL":Swift?"CABIN":"CARGO",cargo.Open || cargo.Progress>0,!cargo.Open,cargo.Open && cargo.Occupied);
            Tab(p,SealTab,SealFocus,game.DoorsLocked?"UNLOCK":"SEAL + LOCK",!game.DoorsLocked);
        }

        // A refit removes the toilet, but waste already aboard still needs pumping out.
        bool BlackTank => !game.ObservedHull.UtilityRoom || game.systems.Water.Black>0;
        bool ServiceAvailable => game.systems.Water.Fresh<WaterState.FreshCapacity && game.systems.CanServiceWater;

        void AirAndWater(Panel p)
        {
            Rooms(p);
            p.Bar(0,-1,1.5f,194,Grid);

            var water=game.systems.Water;
            bool utility=game.ObservedHull.UtilityRoom;
            var sink=game.systems.UtilitySink;
            string flow=sink.Rate>0?$"{sink.Rate} L/MIN":water.CanDraw?"OFF":"NO FLOW";
            string heading=utility && BlackTank?(sink.Basin?"SINK ":"TAP ")+flow:"TANKS";
            p.Text(16,74,heading,16,Muted,false,110);
            p.Text(utility?166:175,74,"L / MAX",16,Muted,true);
            void Tank(float y,string label,double litres,int capacity,bool supply=false)
            {
                float level=(float)(litres/capacity);
                Color tint=(supply?level<.1f:level>.9f)?Gold:Cyan;
                p.Text(16,y,label,17,White);
                if(utility) p.Text(166,y,$"{litres:0.00} / {capacity}",18,tint,true,133);
                else p.Text(175,y,$"{litres:0.0} / {capacity}",18,tint,true,112);
                p.Bar(16,y-8,216,4,Grid);
                if(level>0) p.Bar(16,y-8,216*level,4,tint);
            }
            Tank(44,"FRESH",water.Fresh,WaterState.FreshCapacity,true);
            Tank(6,"GREY",water.Grey,WaterState.GreyCapacity);
            if(BlackTank) Tank(-32,"BLACK",water.Black,WaterState.BlackCapacity);
            else
            {
                p.Text(16,-35,sink.Basin?"SINK":"GALLEY TAP",17,White,false,100);
                p.Text(166,-35,flow,18,!water.CanDraw?Gold:sink.Rate>0?Cyan:Muted,true,96);
            }
            if(ServiceAvailable) Tab(p,ServiceTab,ServiceFocus,"REFILL + PUMP OUT");
            else p.Text(124,-89,water.Fresh==WaterState.FreshCapacity?"TANKS SERVICED":
                game.Crew?.Visiting==true?"SERVICE BY CAPTAIN":$"LAND WITHIN {CourierManifest.Reach} m OF DEPOT",15,Muted,true,216);
        }

        void Environment(Panel p)
        {
            var damage=game.damage;
            float pressure=game.Atmosphere.Pressure(ShipAir.Room.Cabin);
            float cabinAir=game.Atmosphere.Oxygen(ShipAir.Room.Cabin);
            string state="SEALED";
            if(!damage.CanSeal) state=LeakAlert(damage.StrongestLeak);
            else if(Swift && game.Skylight is { Aperture: >0 }) state=game.SideHatchOpen?"DOOR + ROOF":"ROOF OPEN";
            else if(game.DoorOpen) state=BlockedDoor ?? (RampRequested?"STERN OPEN":game.HatchRequested?"DOOR OPEN":"SEALING");
            else if(pressure<80 || cabinAir<85) state=pressure<80?"LOW PRESSURE":Swift?"LOW HELM O2":"LOW CABIN O2";
            else if(game.DoorsLocked) state="SECURE";
            bool warn=state!="SEALED" && state!="SECURE";
            if(AirOnFlight)
            {
                Header(p,"",warn?state:"HULL "+state,warn);
                Tab(p,FlightAirTab,AirFocus,Swift?"< BACK":"< FLIGHT");
                p.Text(-16,118,"AIR + H2O",18,White,true,148);
                AirAndWater(p);
                if(Swift && game.Warning is { Seconds: >0 } risk)
                {
                    p.Bar(-235,-128,470,32,risk.Urgent?Red:Gold);
                    p.Text(0,-136,risk.Text,23,CabinLight.Hull,true,460);
                }
                return;
            }
            Header(p,LifeSupport?"AIR + H2O":"HABITAT",state,warn);
            Tab(p,AirTab,AirFocus,LifeSupport?"< CONTROLS":$"AIR + H2O   {game.systems.Water.Fresh:0} L");
            if(LifeSupport)
            {
                AirAndWater(p);
                Doors(p);
                return;
            }
            float charge=game.PowerPercent;
            float net=game.Power.NetKW;
            var reactor=game.Power.Reactor;
            Color fuel=charge<10 ? Red : charge<25 ? Gold : Cyan;
            double hours=game.Power.HoursLeft;
            string status;
            Color tint=White;
            if(reactor?.Overdrive==true)
            {
                status=game.Power.Draw<=Reactor.RatedKW ? "BOOST ARMED" : $"BOOST  {reactor.Heat:P0} HEAT";
                tint=Gold;
            }
            else if(reactor?.Cooling==true && reactor.Enabled)
                status=$"COOLING  {Mathf.CeilToInt(reactor.CooldownSeconds)} S";
            else if(double.IsFinite(hours))
            {
                // Near-balanced generation can imply centuries of endurance.
                string estimate;
                if(hours>=24000) estimate="999+ D";
                else
                {
                    var left=System.TimeSpan.FromHours(hours);
                    estimate=hours>=48 ? $"{left.Days} D" : hours>=1
                        ? $"{(int)hours}H {left.Minutes:00}M" : $"{left.Minutes}M {left.Seconds:00}S";
                }
                bool offline=reactor?.Enabled==false;
                status=(offline?"CORE OFF  ":"TIME LEFT  ")+estimate;
                tint=hours<5.0/60?Red:offline?Gold:White;
            }
            else status=net<0?"CHARGING":"BALANCED";
            p.Text(-13,71,status,15,tint,true,143);
            p.Text(-224,69,"BATT",15,Muted);
            p.Text(-170,68,$"{charge:0.0}%",20,fuel);
            p.Bar(-84,62,143,4,Grid);
            p.Bar(-84,62,143*charge*.01f,4,fuel);
            p.Text(66,69,net<0?"NET IN":net>0?"NET OUT":"NET",15,Muted,false,69);
            p.Text(141,68,PowerRate(net),18,net<0?Cyan:White,false,91);
            p.Text(-224,37,game.Settings.Heat(game.systems.Fahrenheit),20,White);
            p.Text(-132,37,$"{pressure:0} kPa",20,pressure<80?Gold:White);
            string air=game.OnSuit ? $"SUIT {TimeLeft(game.Walk.AirLeft)}" :
                game.RefillingSuit ? $"SUIT {game.Air:0}%" : $"AIR {cabinAir:0}%";
            Color oxygen=game.OnSuit ? game.Air<25?Red:Gold : game.RefillingSuit?Cyan:cabinAir<85 && !game.OpenAir?Gold:White;
            p.Text(-6,37,air,18,oxygen,false,109);
            if(damage.Debris) p.Text(113,37,"HULL LOST",17,Red);
            else p.Text(113,37,$"HULL  {Mathf.CeilToInt(damage.Integrity)}%",17,damage.CanSeal?White:Gold);
            for(int i=0;i<Circuits.Length;i++)
            {
                float x=i<5?-224:12, y=CircuitTop-16-(i%5)*CircuitHeight;
                bool power=game.systems.IsOn(Circuits[i]);
                p.Bar(x,y+16,212,1.5f,Grid);
                p.Bar(x,y,4,14,power?Cyan:Grid);
                p.Text(x+15,y-6,Title(i),16,focus==18+i?Gold:White);
                p.Text(x+190,y-6,power?"ON":i==0 && game.systems.IsOn("Night")?"NIGHT":"OFF",16,power?Cyan:Muted,true);
            }
            Doors(p);
        }
    }
}
