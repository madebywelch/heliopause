using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class Transfer
    {
        // Preview the same candidate capture point as Begin. The actual point
        // is committed only when the lane opens and the drive engages.
        internal bool Insertion(int world,out double latitude,out double longitude)
        {
            bool valid=true;
            double3 radial;
            if(Active && arrival.World==world) radial=math.normalize(arrival.RelativePosition);
            else valid=Daylight(OceanWorld.World,world,BinarySystem.Time,out radial);
            latitude=math.asin(math.clamp(radial.x,-1,1));
            longitude=math.atan2(radial.z,radial.y);
            return valid;
        }
    }

    public sealed partial class StarMap : IDisposable
    {
        readonly StarPlot plot=new();
        readonly Rect close=new(1116,33,136,43), reset=new(752,33,128,43);
        readonly Rect set=new(929,663,142,45), jump=new(1081,663,150,45);
        readonly Rect job=new(929,479,302,155);
        readonly Color field=new(.016f,.030f,.049f), panel=new(.035f,.065f,.091f),
            rule=new(.116f,.207f,.252f), paper=new(.88f,.94f,.96f), muted=new(.60f,.72f,.77f),
            aqua=new(.41f,.92f,.91f), gold=new(1,.75f,.42f), warning=new(1,.31f,.19f);
        GUIStyle label;
        Expedition owner;
        public const int SurfacePinLimit=8;
        // Least recently tracked first. This is also the save order.
        readonly List<(double latitude,double longitude)>[] pins=new List<(double,double)>[OceanWorld.WorldCount];
        readonly Rect clearPin=new(1157,750,74,36);
        int waypoint=-1;
        bool aligning;
        Vector2 pointer,clickPoint;
        int clickWorld=-1;
        double clickTime;
        public bool Open => owner!=null;
        public bool WaypointSet => waypoint>=0;
        public int SelectedWorld { get; private set; }
        public float Zoom => plot.Zoom;
        public int FocusedWorld => plot.FocusedWorld;
        static float Scale => Mathf.Min(Screen.width/1280f,Screen.height/800f);
        internal static float ExtraWidth => Scale>0?Mathf.Max(0,Screen.width/Scale-1280):0;
        // Dock the instruments against the right edge. The plot gains all
        // spare width. Fixed freight tables retain their centred columns.
        float Left=>FreightOpen?28:28-ExtraWidth;
        Vector2 Origin => new((Screen.width-1280*Scale)*(FreightOpen?.5f:1),(Screen.height-800*Scale)*.5f);
        Vector2 Pixel(Vector2 point)
        {
            var p=Origin+point*Scale;
            return new(p.x,Screen.height-p.y);
        }
        Rect Pixels(Rect r) => new(Pixel(new Vector2(r.xMin,r.yMax)),r.size*Scale);
        public Vector2 WorldPixel(int world)=>Pixel(plot.Centre(world));
        public Rect WorldLabel(int world)=>Pixels(plot.Tag(world));
        public Rect WaypointButton=>Pixels(set);
        public Rect JumpButton=>Pixels(jump);
        public Rect Dispatch=>new(job.x,job.y+109,job.width,40);
        public Rect DispatchButton=>Pixels(Dispatch);
        internal Rect ClearPinButton=>Pixels(clearPin);

        public static bool ValidSurfacePin(int world,double latitude,double longitude) =>
            (uint)world<OceanWorld.WorldCount && Math.Abs(latitude)<=Math.PI/2 && Math.Abs(longitude)<=Math.PI;

        public int SurfacePinCount(int world) => (uint)world<pins.Length ? pins[world]?.Count??0 : 0;

        public bool SetSurfacePin(int world,double latitude,double longitude)
        {
            if(!ValidSurfacePin(world,latitude,longitude)) return false;
            var list=pins[world]??=new(SurfacePinLimit);
            var pin=(latitude,longitude);
            int index=list.IndexOf(pin);
            if(index>=0) list.RemoveAt(index);
            else if(list.Count>=SurfacePinLimit) return false;
            list.Add(pin);
            return true;
        }

        public bool TrySurfacePin(int world,out double latitude,out double longitude) =>
            TrySurfacePin(world,SurfacePinCount(world)-1,out latitude,out longitude);

        public bool TrySurfacePin(int world,int index,out double latitude,out double longitude)
        {
            latitude=longitude=0;
            if((uint)index>=SurfacePinCount(world)) return false;
            (latitude,longitude)=pins[world][index];
            return true;
        }

        internal string PinName(int world,int index) => index==SurfacePinCount(world)-1?"PIN":$"PIN {index+1}";

        public bool ClearSurfacePin(int world)
        {
            int count=SurfacePinCount(world);
            if(count==0) return false;
            pins[world].RemoveAt(count-1);
            return true;
        }

        public void ClearSurfacePins()
        {
            foreach(var list in pins) list?.Clear();
        }

        bool PinPosition(int index,out Vector2 point)
        {
            point=default;
            return TrySurfacePin(FocusedWorld,index,out var lat,out var lon) && plot.ProjectSurface(lat,lon,out point);
        }

        int PinAtPointer()
        {
            if(!plot.Area.Contains(pointer)) return -1;
            for(int i=SurfacePinCount(FocusedWorld)-1;i>=0;i--)
                if(PinPosition(i,out var p) && ((p-pointer).sqrMagnitude<=81 ||
                    new Rect(p.x-5,p.y-26,23,26).Contains(pointer))) return i;
            return -1;
        }

        bool EditPin(Expedition game,bool click,bool right)
        {
            int world=FocusedWorld;
            if(world<0 || !click && !right) return false;
            int hit=PinAtPointer();
            bool erase=false;
            if(click && clearPin.Contains(pointer))
            {
                if(!ClearSurfacePin(world)) return false;
                erase=true;
            }
            else if(right && hit>=0)
            {
                pins[world].RemoveAt(hit);
                erase=true;
            }
            else if(click && hit>=0)
            {
                if(hit==SurfacePinCount(world)-1) return false;
                var pin=pins[world][hit];
                SetSurfacePin(world,pin.latitude,pin.longitude);
            }
            else if(right && plot.Surface(pointer,out var lat,out var lon))
            {
                if(!SetSurfacePin(world,lat,lon))
                {
                    game.SwitchSound(false);
                    return true;
                }
            }
            else return false;
            game.SwitchSound(!erase);
            Journey.Save(game);
            return true;
        }

        Rect Tab(int world)
        {
            float stride=(888-Left)/OceanWorld.WorldCount;
            return new(Left+stride*world,686,stride-8,57);
        }

        public void Close()
        {
            if(owner) owner.CrewPointer(false);
            owner=null;
            FreightOpen=false;
            ClearOffers();
            aligning=false;
            clickWorld=-1;
            plot.Reset();
            plot.ReleaseFrame();
        }

        public void Dispose()
        {
            Close();
            plot.Dispose();
        }

        // A local freight leg takes precedence until the pilot plots another course.
        public bool LocalGuidance(Expedition game)
        {
            if(game.Route.Active || game.Route.Assisting || game.Route.InTransitSpace || game.Route.DestinationSet) return false;
            var job=game.Freight?.Focus;
            return job?.NextWorld==OceanWorld.World;
        }

        bool CanSet(Expedition game) => game.Route.CanSelect(SelectedWorld) ||
            SelectedWorld==OceanWorld.World && !game.Route.Active && !game.Route.Assisting &&
            FreightRoute.ForWorld(game.Manifest,SelectedWorld)!=null;

        bool CanJump(Expedition game)
        {
            var route=game.Route;
            if(route.Active || route.Assisting) return true;
            return SelectedWorld==route.TargetWorld && game.damage.Integrity>0 && HelmPointer.Available(game);
        }

        void Select(Expedition game,int world)
        {
            ClearOffers();
            if(world==SelectedWorld) return;
            SelectedWorld=world;
            game.SwitchSound(true);
        }

        void Inspect(Expedition game,int world)
        {
            Select(game,world);
            if(FreightOpen) return;
            double now=Time.unscaledTimeAsDouble;
            bool repeated=clickWorld==world && now-clickTime<=.42 && (pointer-clickPoint).sqrMagnitude<=100;
            if(FocusedWorld<0 && !repeated)
            {
                clickTime=now;
                clickWorld=world;
                clickPoint=pointer;
                return;
            }
            clickWorld=-1;
            if(FocusedWorld==world) return;
            if(!TrySurfacePin(world,out double lat,out double lon))
                ChartPosition(game,world,out _,out lat,out lon);
            plot.Focus(world,lat,lon);
            game.SwitchSound(true);
        }

        static bool ChartPosition(Expedition game,int world,out Shipment job,out double lat,out double lon)
        {
            job=FreightRoute.ForWorld(game.Manifest,world);
            if(job!=null)
            {
                DepotPosition(job,out lat,out lon);
                return true;
            }
            lat=game.Latitude;
            lon=game.SurfaceAngle;
            return world==OceanWorld.World && !game.Route.InTransitSpace ||
                game.Route.Insertion(world,out lat,out lon);
        }

        internal static void DepotPosition(Shipment job,out double lat,out double lon)
        {
            lat=(job.PickupLeg?job.PickupEast:job.DropEast)/OceanWorld.Radius;
            lon=(job.PickupLeg?job.PickupNorth:job.DropNorth)/OceanWorld.Radius;
        }

        public void SetCourse(Expedition game,int world)
        {
            ClearOffers();
            if((uint)world>=OceanWorld.WorldCount) return;
            if(FocusedWorld>=0 && world!=FocusedWorld) plot.Focus(-1);
            SelectedWorld=world;
            SetWaypoint(game);
        }

        void SetWaypoint(Expedition game)
        {
            if(!CanSet(game)) return;
            if(game.Route.CanSelect(SelectedWorld) && !game.Route.Select(SelectedWorld)) return;
            waypoint=SelectedWorld;
            FreightRoute.FocusCourse(game.Manifest,SelectedWorld);
            if(game.InOrbit) game.Route.Observe(game.Path,game.Attitude);
            else game.Route.Track(game.Latitude,game.SurfaceAngle,game.Altitude);
            game.CourseChosen();
            game.SwitchSound(true);
        }

        static bool CanDrop(Expedition game) => game.Crew?.Visiting!=true && game.Route.DestinationSet &&
            !game.Route.Active && !game.Route.Assisting;

        public void DropCourse(Expedition game)
        {
            if(!CanDrop(game)) return;
            game.Route.ClearDestination();
            waypoint=-1;
            game.SwitchSound(false);
        }

        internal static bool CanShow(Expedition game) =>
            !game.Paused && !game.Lost && !game.AtTitle && game.Seat==Expedition.Station.Helm &&
            !game.ChangingSeat && game.Crew?.Visiting!=true && game.avionics.MapMount;

        internal void Show(Expedition game)
        {
            if(Open || !CanShow(game)) return;
            owner=game;
            game.CrewPointer(true);
            SelectedWorld=game.Route.TargetWorld;
            plot.Reset();
            plot.Calculate();
            game.SwitchSound(true);
        }

        public bool Handle(Expedition game,Keyboard keyboard)
        {
            // The route holds the destination, also after Continue or for a
            // passenger. The map itself only remembers a tracked local depot.
            if(game.Route.DestinationSet) waypoint=game.Route.TargetWorld;
            else if(waypoint!=OceanWorld.World || !LocalGuidance(game) && !game.Route.OrbitalHop) waypoint=-1;
            bool toggle=keyboard.mKey.wasPressedThisFrame;
            if(!Open)
            {
                if(toggle) Show(game);
                return Open;
            }
            if(!CanShow(game))
            {
                Close();
                return false;
            }
            // Keep the chart alive during the turn. Return to the windscreen
            // when this request engages, but allow reopening the chart in warp.
            if(aligning && game.Route.Active)
            {
                Close();
                return true;
            }
            if(!game.Route.Assisting) aligning=false;
            var mouse=Mouse.current;
            bool click=mouse!=null && mouse.leftButton.wasPressedThisFrame;
            float wheel=0;
            if(mouse!=null && Scale>0)
            {
                var pos=mouse.position.ReadValue();
                pointer=(new Vector2(pos.x,Screen.height-pos.y)-Origin)/Scale;
                wheel=mouse.scroll.ReadValue().y;
                if(Mathf.Abs(wheel)>12) wheel/=120;
            }
            bool escape=keyboard.escapeKey.wasPressedThisFrame;
            if(!toggle && FocusedWorld>=0 && (escape || click && reset.Contains(pointer)))
            {
                plot.Focus(-1);
                game.SwitchSound(false);
                return true;
            }
            if(toggle || escape || click && close.Contains(pointer))
            {
                Close();
                game.SwitchSound(false);
                return true;
            }
            if(click && FreightInput(game))
            {
                clickWorld=-1;
                if(FocusedWorld>=0) plot.Focus(-1);
                return true;
            }
            if(!FreightOpen)
            {
                if(click && reset.Contains(pointer)) { plot.Reset(); clickWorld=-1; }
                plot.Calculate();
                if(mouse!=null)
                {
                    if(Scale>0 && EditPin(game,click,mouse.rightButton.wasPressedThisFrame && !mouse.leftButton.isPressed))
                        return true;
                    int hit=plot.Input(pointer,click,mouse.leftButton.isPressed,mouse.leftButton.wasReleasedThisFrame,wheel);
                    if(hit>=0) Inspect(game,hit);
                    else if(wheel!=0 || mouse.leftButton.wasReleasedThisFrame && plot.Area.Contains(pointer))
                        clickWorld=-1;
                }
            }
            if(click)
            {
                for(int i=0;i<OceanWorld.WorldCount;i++)
                    if(Tab(i).Contains(pointer)) Inspect(game,i);
                if(set.Contains(pointer))
                {
                    if(CanDrop(game) && SelectedWorld==game.Route.TargetWorld) DropCourse(game);
                    else if(waypoint!=SelectedWorld) SetWaypoint(game);
                }
                if(jump.Contains(pointer) && SelectedWorld==OceanWorld.World && LocalGuidance(game) && !game.Route.OrbitalHop)
                {
                    Close();
                    game.SwitchSound(false);
                    return true;
                }
            }
            if((keyboard.jKey.wasPressedThisFrame || click && jump.Contains(pointer)) && CanJump(game))
            {
                // Mirror the windshield confirmation. Ignition and any lever
                // adjustment remain separate deliberate steps before warp.
                bool dropping=game.Route.Active, cancel=game.Route.Assisting;
                game.pointer.Activate(game);
                aligning=game.Route.Assisting;
                if(game.Route.Active || dropping) Close();
                else game.SwitchSound(!cancel);
            }
            return true;
        }

        void Fill(Rect rect,Color tint)
        {
            GUI.color=tint;
            GUI.DrawTexture(rect,Texture2D.whiteTexture);
            GUI.color=Color.white;
        }

        void Text(Rect r,string text,int size,Color tint,TextAnchor anchor=TextAnchor.MiddleLeft,bool bold=false)
        {
            label.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            label.fontSize=size;
            label.alignment=anchor;
            label.normal.textColor=label.hover.textColor=tint;
            GUI.Label(r,text,label);
        }

        void Button(Rect r,string text,bool enabled=true,bool primary=false)
        {
            bool hot=enabled && r.Contains(pointer);
            if(enabled)
            {
                Fill(r,hot?new Color(.07f,.25f,.28f):primary?new Color(.035f,.18f,.21f):field);
                Fill(new Rect(r.x,r.yMax-1,r.width,1),hot || primary?aqua:rule);
                if(primary) Fill(new Rect(r.x,r.y,2,r.height),aqua);
            }
            Text(r,text,16,enabled?paper:muted,TextAnchor.MiddleCenter,primary && enabled);
        }

        public void Draw(Expedition game)
        {
            if(!Open || Scale<=0) return;
            var previous=GUI.matrix;
            var tint=GUI.color;
            GUI.matrix=Matrix4x4.TRS(Origin,Quaternion.identity,new Vector3(Scale,Scale,1));
            try
            {
                if(Event.current.type==EventType.Repaint)
                {
                    label??=new GUIStyle(GUIStyle.none) {font=game.avionics.Typeface,richText=false,clipping=TextClipping.Clip};
                    var screen=new Rect(-Origin/Scale,new Vector2(Screen.width,Screen.height)/Scale);
                    Fill(screen,field);
                    Fill(new Rect(screen.x,screen.y,screen.width,88-screen.y),panel);
                    Fill(new Rect(screen.x,87,screen.width,1),rule);
                    Fill(new Rect(screen.x,676,screen.width,1),rule);
                    FlightStatus(game);
                    var manifest=game.Manifest;
                    Button(freight,FreightOpen?"System map":$"Orders   {manifest.Count}/{manifest.Capacity}",true,true);
                    Button(close,FocusedWorld>=0?"M    Close":"Esc    Close");
                    if(FreightOpen) DrawFreight(game);
                    else
                    {
                        Button(reset,FocusedWorld>=0?"Esc    System":"Reset view");
                        plot.Draw(Scale,SelectedWorld,game.Route.TargetWorld,game);
                        int count=SurfacePinCount(FocusedWorld),hover=PinAtPointer();
                        for(int i=0;i<count;i++)
                            if(PinPosition(i,out var point)) DrawPin(point,i==hover?Color.white:i==count-1?aqua:muted);
                    }
                    DrawLabels(game);
                    DrawInspector(game);
                    DrawFreightSummary(game);
                }
            }
            finally { GUI.matrix=previous; GUI.color=tint; }
        }

        void FlightStatus(Expedition game)
        {
            var route=game.Route;
            string vessel=Fleet.Active.Plate;
            Text(new Rect(Left,17,212,24),vessel+"     /     N A V",13,aqua);
            Text(new Rect(Left,37,212,38),FreightOpen?"FREIGHT":FocusedWorld>=0?"PLANET VIEW":"SYSTEM MAP",23,paper,bold:true);
            Fill(new Rect(Left+195,24,1,46),rule);
            string mode, detail;
            if(route.Active)
            {
                mode=(route.OrbitalHop?"Orbiting ":"Warp to ")+route.Destination;
                detail=$"{Avionics.TimeLeft(route.SecondsLeft)} remaining    /    {Avionics.SpaceRange(route.DistanceKm)}";
            }
            else if(route.Waiting)
            {
                mode="Waiting for "+route.Destination;
                detail=$"Clear in {route.WaitSeconds/game.Warp:0} s at {game.Warp}×";
            }
            else if(route.Assisting)
            {
                mode=route.OrbitalHop?"Aligning for orbital warp":"Aligning with "+route.Destination;
                float angle=Vector3.Angle(game.Rotation*Vector3.forward,route.Target);
                detail=$"{angle:0.0}° remaining";
            }
            else
            {
                string state=game.InOrbit ? (game.Path.OrbitSafe?"Orbit":"Spaceflight") :
                    game.Hovering?"Flight":game.Afloat?"Afloat":"Surface";
                if(!game.InOrbit && !game.Afloat)
                {
                    double x=game.Latitude*OceanWorld.Radius,z=game.SurfaceAngle*OceanWorld.Radius;
                    float height=OceanWorld.Height(x,z);
                    if(height>0) state+="  /  "+Habitat.Sample(x,z,height,Vector3.up).BiomeName;
                }
                mode=$"{route.Origin}  /  {state}";
                detail=$"{Avionics.SpaceRange(game.Altitude*.001)} altitude    /    {game.PilotSpeed:N0} m/s";
            }
            Text(new Rect(Left+221,21,340,28),mode,17,route.Active || route.Assisting?gold:aqua);
            Text(new Rect(Left+221,49,340,24),detail,15,muted);
            var alert=game.Warning;
            if(alert?.Seconds>0)
                Text(new Rect(891,32,216,43),$"{alert.Text}   {alert.Seconds:0.0} s",18,
                    alert.Urgent?warning:gold,TextAnchor.MiddleCenter,true);
        }

        void DrawLabels(Expedition game)
        {
            bool local=LocalGuidance(game);
            for(int i=0;i<OceanWorld.WorldCount;i++)
            {
                bool home=i==OceanWorld.World && !game.Route.InTransitSpace;
                bool target=game.Route.DestinationSet && i==game.Route.TargetWorld;
                var ink=home?aqua:target?gold:paper;
                var tag=plot.Tag(i);
                bool selected=SelectedWorld==i;
                if(!FreightOpen && tag.width>0)
                {
                    Fill(tag,new Color(.012f,.030f,.049f,.82f));
                    if(selected) Fill(new Rect(tag.x,tag.y,2,tag.height),ink);
                    Text(tag,OceanWorld.Name(i),14,ink,TextAnchor.MiddleCenter,selected);
                }
                var row=Tab(i);
                Fill(row,row.Contains(pointer) || !FreightOpen && i==plot.Hover?rule:selected?panel:field);
                Fill(new Rect(row.x,row.y,row.width,selected?2:1),selected?ink:rule);
                Text(new Rect(row.x+13,row.y+2,112,53),OceanWorld.Name(i),16,ink,bold:selected);
                if(home || target)
                {
                    string caption=home ? local ? (game.Manifest.Focus.PickupLeg?"PICKUP":"DELIVERY") :
                        game.Route.OrbitalHop?"ORBITAL":game.Route.Active?"ORIGIN":"LOCAL" : "WAYPOINT";
                    Text(new Rect(row.xMax-101,row.y+2,88,53),caption,13,ink,TextAnchor.MiddleRight);
                }
            }
            if(FreightOpen)
            {
                DrawFreightHint(game);
                return;
            }
            string guide=FocusedWorld<0?"Double-click a world to focus     /     Drag to rotate     /     Scroll to zoom":
                PinAtPointer()>=0?"Click to track this flag     /     Right-click to remove it":
                SurfacePinCount(FocusedWorld)==SurfacePinLimit?"Pin limit reached. Right-click a flag to remove it.":
                "Right-click to add pin     /     Drag to turn     /     Scroll to zoom";
            Text(new Rect(Left,749,538,40),guide,15,muted);
            string scale=FocusedWorld>=0?"15° grid":"Orbits enlarged";
            Text(new Rect(567,749,313,40),$"{plot.Zoom:0.0}×    /    {scale}",15,muted,TextAnchor.MiddleRight);
        }

        void DrawPin(Vector2 point,Color tint)
        {
            // Keep the tip fixed to the sampled surface. Clip the flag itself
            // when zooming a point up against the edge of the plot.
            var area=plot.Area;
            void Mark(float x,float y,float w,float h,Color ink)
            {
                var p=point+new Vector2(x,y);
                var box=Rect.MinMaxRect(Mathf.Max(p.x,area.xMin),Mathf.Max(p.y,area.yMin),
                    Mathf.Min(p.x+w,area.xMax),Mathf.Min(p.y+h,area.yMax));
                if(box.width>0 && box.height>0) Fill(box,ink);
            }
            Mark(-3,-26,6,26,field);
            Mark(-3,-26,21,14,field);
            Mark(-5,-5,10,10,field);
            Mark(-1,-24,2,24,tint);
            Mark(1,-24,15,10,tint);
            Mark(-3,-3,6,6,tint);
        }

        static string Coordinates(double latitude,double longitude) =>
            $"{Math.Abs(latitude)*Mathf.Rad2Deg:0.0}° {(latitude>=0?"N":"S")}    {Math.Abs(longitude)*Mathf.Rad2Deg:0.0}° {(longitude>=0?"E":"W")}";

        void DrawInspector(Expedition game)
        {
            int world=SelectedWorld;
            var route=game.Route;
            bool home=world==OceanWorld.World && !route.InTransitSpace;
            bool local=LocalGuidance(game);
            bool target=route.DestinationSet && world==route.TargetWorld;
            bool clear=ChartPosition(game,world,out var cargo,out double latitude,out double longitude);
            bool pickup=cargo?.PickupLeg==true;
            bool sample=plot.Surface(pointer,out double sampleLat,out double sampleLon);
            if(sample) { latitude=sampleLat; longitude=sampleLon; }
            var air=game.weather.Airflow;
            var conditions=air.FrontOn(world,latitude,longitude);
            var atmo=WorldAtmosphere.Sample(world,0,conditions.Hazard.Severity(conditions.Storm));
            Fill(new Rect(906,88,374,712),panel);
            Fill(new Rect(906,88,1,712),rule);
            Text(new Rect(929,104,183,48),OceanWorld.Name(world),25,home?aqua:target?gold:paper,bold:true);
            Text(new Rect(1106,104,125,48),home?"LOCAL":target?"TARGET":"SURVEY",13,muted,TextAnchor.MiddleRight);
            Fill(new Rect(929,153,302,1),rule);
            void Read(int y,string key,string value,Color color)
            {
                Text(new Rect(929,y,125,26),key,15,muted);
                Text(new Rect(1055,y,176,26),value,16,color,TextAnchor.MiddleRight);
            }
            Read(162,"Gravity",$"{atmo.GroundGravity:0.00} m/s²",paper);
            Read(189,"Sea level",$"{atmo.GroundPressureKPa:0.0} kPa   {atmo.OxygenPercent:0.0}% O2",paper);
            Read(216,"Atmosphere",Avionics.SpaceRange(Squall.TopFor(world)*.001),paper);
            string range=home && !route.Active?Avionics.SpaceRange(game.Altitude*.001):
                Avionics.SpaceRange(RangeKm(game,world));
            Read(243,home && !route.Active?"Altitude":"To orbit",range,paper);
            Fill(new Rect(929,278,302,1),rule);
            string forecast=pickup?"Pickup terminal":cargo!=null?"Delivery terminal":
                home?(route.Active?"Departure surface":"Surface below ship"):"Arrival forecast";
            if(sample) forecast=Coordinates(latitude,longitude);
            Text(new Rect(929,284,302,27),sample || clear?forecast:"Entry point in eclipse",16,sample || clear?aqua:gold,bold:true);
            for(int i=0;i<4;i++)
            {
                int minute=i==3?5:i;
                var f=i==0?conditions:air.FrontOn(world,latitude,longitude,minute*60);
                float y=315+28*i;
                Text(new Rect(929,y,66,25),i==0?"Now":$"+{minute} min",15,muted);
                Text(new Rect(995,y,80,25),$"{f.SurfaceWind.magnitude:0} m/s",15,paper);
                string reading=f.Warning.Length>0?f.Warning:$"{f.Rain:0%} rain";
                Text(new Rect(1078,y,153,25),reading,15,f.Warning.Length>0?gold:paper,TextAnchor.MiddleRight,f.Warning.Length>0);
            }
            Read(430,"Surface visibility",Avionics.Visibility(conditions.Visibility).ToLowerInvariant(),paper);
            Fill(new Rect(929,466,302,1),rule);
            bool drop=target && CanDrop(game);
            Button(set,drop?"Drop waypoint":target?"Waypoint set":local && home?"Tracking depot":"Set waypoint",
                drop || CanSet(game) && !target && !(local && home));
            bool jumpable=CanJump(game);
            bool marker=home && local && !route.OrbitalHop;
            bool secure=marker && pickup && cargo.Stage==FreightStage.Carried;
            string action=marker?(secure?"Show bay":pickup?"Show pickup":"Show delivery"):jumpable?game.pointer.Command(game):"Warp";
            Button(jump,action,marker || jumpable,true);
            string hint=route.Active?"J to exit warp":route.Assisting?"J to cancel guidance":
                home && local && route.OrbitalHop ? game.pointer.Hint(game,true):
                secure?"Secure the case before liftoff":
                marker ? (game.FreightLanded?"Follow the marker on foot":"Follow the marker to land") :
                game.Manifest.Unsecured?"Secure cargo before liftoff":
                home && FreightOpen?"Reserve freight for pickup":
                home?"Select another world":!target?"Set this world as your waypoint":
                game.damage.Integrity<=0?"Repair the hull at the hatch":game.pointer.Hint(game,true);
            Text(new Rect(929,714,302,28),hint,15,jumpable?aqua:target?gold:muted,TextAnchor.MiddleCenter);
            if(FocusedWorld>=0 && !FreightOpen)
            {
                if(TrySurfacePin(FocusedWorld,out var lat,out var lon))
                {
                    Text(new Rect(929,750,220,36),$"PINS {SurfacePinCount(FocusedWorld)}/{SurfacePinLimit}    "+Coordinates(lat,lon),14,aqua);
                    Button(clearPin,"Clear");
                }
                else Text(new Rect(929,750,302,36),"Point at the surface for weather",15,muted,TextAnchor.MiddleCenter);
            }
        }

        static double RangeKm(Expedition game,int world)
        {
            double epoch=BinarySystem.Time;
            double lat=game.Latitude,lon=game.SurfaceAngle;
            var normal=new double3(Math.Sin(lat),Math.Cos(lat)*Math.Cos(lon),Math.Cos(lat)*Math.Sin(lon));
            var origin=game.Route.Active?game.Route.BarycentricPosition:game.InOrbit?game.Path.BarycentricPosition:
                BinarySystem.Centre(OceanWorld.World,epoch)+(OceanWorld.Radius+game.Altitude)*normal;
            var delta=BinarySystem.Centre(world,epoch)-origin;
            return math.max(0,math.length(delta)-OceanWorld.Radius-ProximityFlight.OrbitHeight)*.001;
        }
    }
}
