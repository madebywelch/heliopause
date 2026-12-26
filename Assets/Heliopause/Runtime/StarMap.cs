using System;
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
        readonly Color field=new(.002f,.004f,.008f), panel=new(.007f,.015f,.025f),
            rule=new(.055f,.109f,.15f), paper=new(.88f,.94f,.96f), muted=new(.60f,.72f,.77f),
            aqua=new(.46f,.92f,.90f), gold=new(1,.75f,.42f), warning=new(1,.31f,.19f);
        GUIStyle label;
        Expedition owner;
        int waypoint=-1;
        bool aligning;
        Vector2 pointer;
        public bool Open => owner!=null;
        public bool WaypointSet => waypoint>=0;
        public int SelectedWorld { get; private set; }
        public float Zoom => plot.Zoom;
        static float Scale => Mathf.Min(Screen.width/1280f,Screen.height/800f);
        static Vector2 Origin => new((Screen.width-1280*Scale)*.5f,(Screen.height-800*Scale)*.5f);
        static Vector2 Pixel(Vector2 point)
        {
            var p=Origin+point*Scale;
            return new(p.x,Screen.height-p.y);
        }
        static Rect Pixels(Rect r) => new(Pixel(new Vector2(r.xMin,r.yMax)),r.size*Scale);
        public Vector2 WorldPixel(int world)=>Pixel(plot.Centre(world));
        public Rect WorldLabel(int world)=>Pixels(plot.Tag(world));
        public Rect WaypointButton=>Pixels(set);
        public Rect JumpButton=>Pixels(jump);
        public Rect Dispatch=>new(job.x,job.y+109,job.width,40);
        public Rect DispatchButton=>Pixels(Dispatch);
        static Rect Tab(int world) => new(28+215*world,686,207,57);

        public void Close()
        {
            if(owner) owner.CrewPointer(false);
            owner=null;
            FreightOpen=false;
            ClearConfirmation();
            aligning=false;
            plot.ReleaseFrame();
        }

        public void Dispose()
        {
            Close();
            plot.Dispose();
        }

        bool CanSet(Expedition game) =>
            SelectedWorld!=OceanWorld.World && !game.Route.Active && !game.Route.Assisting && !game.Route.Waiting;

        bool CanJump(Expedition game)
        {
            var route=game.Route;
            if(route.Active || route.Assisting) return true;
            return SelectedWorld==route.TargetWorld && game.damage.Integrity>0 && HelmPointer.Available(game);
        }

        void Select(Expedition game,int world)
        {
            if(world==SelectedWorld) return;
            SelectedWorld=world;
            game.SwitchSound(true);
        }

        public void SetCourse(Expedition game,int world)
        {
            if((uint)world>=OceanWorld.WorldCount) return;
            SelectedWorld=world;
            SetWaypoint(game);
        }

        void SetWaypoint(Expedition game)
        {
            if(!CanSet(game) || !game.Route.Select(SelectedWorld)) return;
            waypoint=SelectedWorld;
            FreightRoute.FocusCourse(game.Manifest,SelectedWorld);
            if(game.InOrbit) game.Route.Observe(game.Path,game.Attitude);
            else game.Route.Track(game.Latitude,game.SurfaceAngle,game.Altitude);
            game.SwitchSound(true);
        }

        internal static bool CanShow(Expedition game) =>
            !game.Paused && !game.Lost && !game.AtTitle && game.Seat==Expedition.Station.Helm &&
            !game.ChangingSeat && game.Crew?.Visiting!=true && game.avionics.MapMount;

        internal void Show(Expedition game)
        {
            if(Open || !CanShow(game)) return;
            owner=game;
            game.CrewPointer(true);
            SelectedWorld=game.InOrbit || WaypointSet?game.Route.TargetWorld:OceanWorld.World;
            plot.Reset();
            plot.Calculate();
            game.SwitchSound(true);
        }

        public bool Handle(Expedition game,Keyboard keyboard)
        {
            if(waypoint!=game.Route.TargetWorld || waypoint==OceanWorld.World) waypoint=-1;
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
            if(toggle || keyboard.escapeKey.wasPressedThisFrame || click && close.Contains(pointer))
            {
                Close();
                game.SwitchSound(false);
                return true;
            }
            if(click && FreightInput(game)) return true;
            if(!FreightOpen)
            {
                if(click && reset.Contains(pointer)) plot.Reset();
                plot.Calculate();
                if(mouse!=null)
                {
                    int hit=plot.Input(pointer,click,mouse.leftButton.isPressed,mouse.leftButton.wasReleasedThisFrame,wheel);
                    if(hit>=0) Select(game,hit);
                }
            }
            if(click)
            {
                for(int i=0;i<OceanWorld.WorldCount;i++)
                    if(Tab(i).Contains(pointer)) Select(game,i);
                if(set.Contains(pointer) && waypoint!=SelectedWorld) SetWaypoint(game);
            }
            if((keyboard.jKey.wasPressedThisFrame || click && jump.Contains(pointer)) && CanJump(game))
            {
                // Mirror the windshield confirmation. Ignition and any lever
                // adjustment remain separate deliberate steps before warp.
                bool cancel=game.Route.Assisting;
                game.pointer.Activate(game);
                aligning=game.Route.Assisting;
                if(game.Route.Active) Close();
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
                Fill(r,hot?aqua:primary?new Color(.13f,.44f,.47f):rule);
                Fill(new Rect(r.x+1,r.y+1,r.width-2,r.height-2),hot?new Color(.04f,.18f,.20f):
                    primary?new Color(.02f,.17f,.20f):field);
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
                    label??=new GUIStyle(GUIStyle.none) {richText=false,clipping=TextClipping.Clip};
                    Fill(new Rect(-Origin/Scale,new Vector2(Screen.width,Screen.height)/Scale),field);
                    FlightStatus(game);
                    var manifest=game.Manifest;
                    Button(freight,FreightOpen?"System map":$"Freight    {manifest.Count}/{manifest.Capacity}",true,true);
                    Button(close,"Esc    Close");
                    if(FreightOpen) DrawFreight(game);
                    else
                    {
                        Button(reset,"Reset view");
                        plot.Draw(Scale,SelectedWorld,game.Route.TargetWorld,game);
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
            Text(new Rect(28,26,212,52),FreightOpen?"Freight":"System map",32,paper);
            string mode, detail;
            if(route.Active)
            {
                mode="Warp to "+(route.Returning?route.Origin:route.Destination);
                detail=$"{Avionics.TimeLeft(route.SecondsLeft)} remaining    /    {Avionics.SpaceRange(route.DistanceKm)}";
            }
            else if(route.Waiting)
            {
                mode="Waiting for "+route.Destination;
                detail=$"Clear in {route.WaitSeconds/game.Warp:0} s at {game.Warp}×";
            }
            else if(route.Assisting)
            {
                mode="Aligning with "+route.Destination;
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
            Text(new Rect(249,26,340,28),mode,18,route.Active || route.Assisting?gold:aqua,bold:true);
            Text(new Rect(249,54,340,24),detail,16,muted);
            var alert=game.Warning;
            if(alert?.Seconds>0)
                Text(new Rect(891,32,216,43),$"{alert.Text}   {alert.Seconds:0.0} s",18,
                    alert.Urgent?warning:gold,TextAnchor.MiddleCenter,true);
            else if(!FreightOpen && game.Inspection.Status is string patrol && patrol.Length>0)
                Text(new Rect(886,32,225,43),patrol,14,gold,TextAnchor.MiddleCenter);
        }

        void DrawLabels(Expedition game)
        {
            for(int i=0;i<OceanWorld.WorldCount;i++)
            {
                bool home=i==OceanWorld.World, target=i==game.Route.TargetWorld;
                var ink=home?aqua:target?gold:paper;
                var tag=plot.Tag(i);
                bool selected=SelectedWorld==i;
                if(!FreightOpen && tag.width>0)
                {
                    Fill(tag,new Color(.002f,.004f,.008f,.32f));
                    Text(tag,OceanWorld.Name(i),15,ink,TextAnchor.MiddleCenter,selected);
                }
                var row=Tab(i);
                Fill(row,row.Contains(pointer) || !FreightOpen && i==plot.Hover?rule:selected?panel:field);
                if(selected) Fill(new Rect(row.x,row.y,row.width,3),ink);
                Text(new Rect(row.x+13,row.y+2,112,53),OceanWorld.Name(i),18,ink,bold:selected);
                if(home || target)
                {
                    string caption=home ? (game.Route.Active?"ORIGIN":"LOCAL") : WaypointSet?"WAYPOINT":"TARGET";
                    Text(new Rect(row.x+106,row.y+2,88,53),caption,13,ink,TextAnchor.MiddleRight);
                }
            }
            if(FreightOpen)
            {
                DrawFreightHint(game);
                return;
            }
            Text(new Rect(28,749,500,40),"Drag to rotate    /    Scroll to zoom    /    Click to inspect",16,muted);
            Text(new Rect(526,749,354,40),$"{plot.Zoom:0.0}×    /    Sizes and orbits enlarged",15,muted,TextAnchor.MiddleRight);
        }

        void DrawInspector(Expedition game)
        {
            int world=SelectedWorld;
            var route=game.Route;
            bool home=world==OceanWorld.World;
            bool target=world==route.TargetWorld;
            double latitude=game.Latitude, longitude=game.SurfaceAngle;
            bool clear=home || route.Insertion(world,out latitude,out longitude);
            var cargo=FreightRoute.ForWorld(game.Manifest,world);
            bool pickup=cargo?.Stage==FreightStage.Pickup;
            if(cargo==null && game.Manifest.Focus?.Destination==world) cargo=game.Manifest.Focus;
            if(cargo!=null)
            {
                latitude=(pickup?cargo.PickupEast:cargo.DropEast)/OceanWorld.Radius;
                longitude=(pickup?cargo.PickupNorth:cargo.DropNorth)/OceanWorld.Radius;
            }
            var air=game.weather.Airflow;
            var conditions=air.FrontOn(world,latitude,longitude);
            var atmo=WorldAtmosphere.Sample(world,0,conditions.Hazard.Severity(conditions.Storm));
            Fill(new Rect(906,100,346,650),panel);
            Text(new Rect(929,111,302,48),OceanWorld.Name(world),26,home?aqua:target?gold:paper,bold:true);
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
            Text(new Rect(929,284,302,27),clear?forecast:"Entry point in eclipse",17,clear?aqua:gold,bold:true);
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
            bool assigned=waypoint==world;
            Button(set,assigned?"Waypoint set":"Set waypoint",CanSet(game) && !assigned);
            bool jumpable=CanJump(game);
            Button(jump,jumpable?game.pointer.Command(game):"Warp",jumpable,true);
            string hint=route.Active?"J to reverse course":route.Assisting?"J to cancel guidance":
                game.Manifest.Unsecured?"Secure cargo before liftoff":
                home?"Select another world":!target?"Set this world as your waypoint":
                game.damage.Integrity<=0?"Repair the hull at the hatch":game.pointer.Hint(game,true);
            Text(new Rect(929,714,302,28),hint,15,jumpable?aqua:target?gold:muted,TextAnchor.MiddleCenter);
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
