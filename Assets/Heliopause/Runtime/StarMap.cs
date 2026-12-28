using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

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
        static readonly Rect restock=new(1081,631,150,28);
        internal Rect StockButton=>Pixels(restock);

        Rect Tab(int world)
        {
            float stride=(888-Left)/OceanWorld.WorldCount;
            return new(Left+stride*world,686,stride-8,57);
        }

        public void Close()
        {
            if(owner)
            {
                Commit(owner);
                owner.CrewPointer(false);
            }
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
            // The ship is already coming apart. A name half typed keeps the
            // suggestion that was saved with the place.
            Release();
            owner=null;
            Close();
            plot.Dispose();
            signs.Dispose();
        }

        // A local freight leg takes precedence until the pilot plots another course.
        public bool LocalGuidance(Expedition game)
        {
            if(game.Route.Active || game.Route.Assisting || game.Route.InTransitSpace || game.Route.DestinationSet) return false;
            var job=game.Freight?.Focus;
            return job?.NextWorld==OceanWorld.World;
        }

        bool CanSet(Expedition game) => game.Crew?.Visiting!=true && (game.Route.CanSelect(SelectedWorld) ||
            SelectedWorld==OceanWorld.World && !game.Route.Active && !game.Route.Assisting &&
            FreightRoute.ForWorld(game.Manifest,SelectedWorld)!=null);

        bool CanJump(Expedition game)
        {
            if(!AtHelm(game)) return false;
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
            // With a stick the second press on the same world is meant, however late.
            bool chosen=game.Hands.OnPad && SelectedWorld==world;
            Select(game,world);
            if(FreightOpen) return;
            double now=Time.unscaledTimeAsDouble;
            bool repeated=chosen || clickWorld==world && now-clickTime<=.42 && (pointer-clickPoint).sqrMagnitude<=100;
            if(FocusedWorld<0 && !repeated)
            {
                clickTime=now;
                clickWorld=world;
                clickPoint=pointer;
                return;
            }
            clickWorld=-1;
            if(FocusedWorld==world) return;
            // A planet with a moon is shown together with it first, so that one
            // sees who belongs to whom. The next press goes in.
            int pair=StarPlot.Group(world);
            if(FocusedWorld<0 && pair>=0 && plot.Family!=pair)
            {
                plot.Enter(pair);
                game.SwitchSound(true);
                return;
            }
            Approach(game,world);
        }

        void Approach(Expedition game,int world)
        {
            if(!TrySurfacePin(world,out double lat,out double lon))
                ChartPosition(game,world,out _,out lat,out lon);
            plot.Focus(world,lat,lon);
            game.SwitchSound(true);
        }

        // The wheel and the triggers go through the same steps. After a step they
        // have to rest for a moment, or one long turn would run through all three.
        float rested=1;
        bool Step(Expedition game,ref float wheel)
        {
            rested=wheel==0?rested+Time.unscaledDeltaTime:Mathf.Min(rested,.22f);
            if(wheel==0 || !plot.Area.Contains(pointer)) return false;
            if(rested<.2f || plot.Moving) { rested=0; wheel=0; return false; }
            if(wheel<0 && plot.Widest) { rested=0; Out(game); return true; }
            if(!(wheel>0) || !plot.Closest) return false;
            int hit=plot.Sought(pointer), pair=StarPlot.Group(hit);
            if(hit<0) return false;
            rested=0;
            Select(game,hit);
            if(pair<0 || plot.Family==pair) Approach(game,hit);
            else
            {
                plot.Enter(pair);
                game.SwitchSound(true);
            }
            return true;
        }

        void Out(Expedition game)
        {
            plot.Back();
            clickWorld=-1;
            if(game.Hands.OnPad) game.Hands.Put(WorldPixel(SelectedWorld));
            game.SwitchSound(false);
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
            if(job.Away) { (lat,lon)=(job.Spot.Latitude,job.Spot.Longitude); return; }
            double r=OceanWorld.RadiusOf(job.PickupLeg?job.Origin:job.Destination);
            lat=(job.PickupLeg?job.PickupEast:job.DropEast)/r;
            lon=(job.PickupLeg?job.PickupNorth:job.DropNorth)/r;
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

        // The suit keeps its own copy of the chart and shows it on the visor,
        // so the map opens anywhere. The world stays visible behind it.
        internal static bool CanShow(Expedition game) =>
            !game.Paused && !game.Lost && !game.AtTitle && !game.ChangingSeat && !game.Pack.Open &&
            game.Crew?.MenuOpen!=true && !game.damage.Surveying;

        // Warp and freight orders need the ship's computer in front of you.
        internal static bool AtHelm(Expedition game) => game.Seat==Expedition.Station.Helm &&
            !game.ChangingSeat && game.Crew?.Visiting!=true && game.avionics.MapMount;

        bool suit;
        // Opened on this planet, not reached from the system view. Escape
        // then puts the reader straight back into the world.
        bool direct;
        // Over the visor everything is glass. At the helm it is a solid screen.
        Color Glass(Color c,float alpha)
        {
            if(suit) c.a*=alpha;
            return c;
        }

        internal void Show(Expedition game)
        {
            if(Open || !CanShow(game)) return;
            owner=game;
            game.CrewPointer(true);
            SelectedWorld=game.Route.TargetWorld;
            plot.Reset();
            plot.Calculate();
            // On foot the question is what lies around here.
            if(!AtHelm(game) && game.Standing(out int world,out double lat,out double lon))
            {
                SelectedWorld=world;
                plot.Focus(world,lat,lon);
            }
            direct=FocusedWorld>=0;
            plot.Calculate();
            game.Hands.Put(direct && OnGlobe(game,false,out var here)?Pixel(here):direct?Pixel(plot.Area.center):WorldPixel(SelectedWorld));
            game.SwitchSound(true);
        }

        public bool Handle(Expedition game,Hands k)
        {
            // The route holds the destination, also after Continue or for a
            // passenger. The map itself only remembers a tracked local depot.
            if(game.Route.DestinationSet) waypoint=game.Route.TargetWorld;
            else if(waypoint!=OceanWorld.World || !LocalGuidance(game) && !game.Route.OrbitalHop) waypoint=-1;
            game.Route.Places=this;
            bool toggle=k.Down(Act.Map);
            if(!Open)
            {
                if(toggle) Show(game);
                else if(k.Down(Act.Mark) && CanShow(game)) Mark(game,false);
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
            suit=!AtHelm(game);
            if(suit) FreightOpen=false;
            bool click=k.Down(Act.Click);
            float wheel=0;
            if(k.Pointing && Scale>0)
            {
                var pos=k.Point;
                pointer=(new Vector2(pos.x,Screen.height-pos.y)-Origin)/Scale;
                wheel=k.Wheel;
            }
            bool right=k.Down(Act.Edit) && !k.Held(Act.Click);
            if(Edit(game,k,click,right)) return true;
            bool escape=k.Down(Act.Menu);
            direct&=FocusedWorld>=0;
            if(!toggle && !FreightOpen && (FocusedWorld>=0 && !direct || plot.Family>=0) && escape ||
                click && !FreightOpen && (FocusedWorld>=0 || plot.Family>=0) && reset.Contains(pointer))
            {
                Out(game);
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
            if(FreightOpen) TurnOrders(wheel);
            else
            {
                if(click && reset.Contains(pointer)) { plot.Reset(); clickWorld=-1; }
                plot.Tick(Time.unscaledDeltaTime,k.Held(Act.Time));
                plot.Calculate();
                // The camera carries the world away from under the cursor of a stick.
                if(plot.Moving && k.OnPad && plot.Family>=0) k.Put(WorldPixel(SelectedWorld));
                if(k.Pointing)
                {
                    if(Scale>0 && Places(game,k,click,right,ref wheel)) return true;
                    if(Step(game,ref wheel)) return true;
                    if(k.Spin!=Vector2.zero) plot.Drag(k.Spin/Mathf.Max(.01f,Scale)*new Vector2(-1,1));
                    int hit=plot.Input(pointer,click,k.Held(Act.Click),k.Up(Act.Click),wheel);
                    if(hit>=0) Inspect(game,hit);
                    else if(wheel!=0 || k.Up(Act.Click) && plot.Area.Contains(pointer))
                        clickWorld=-1;
                }
            }
            int along=(k.Down(Act.NextWorld)?1:0)-(k.Down(Act.PrevWorld)?1:0);
            if(along!=0)
            {
                int next=(SelectedWorld+along+OceanWorld.WorldCount)%OceanWorld.WorldCount;
                if(FocusedWorld>=0) Inspect(game,next);
                else
                {
                    if(plot.Family>=0 && StarPlot.Group(next)!=plot.Family) plot.Back();
                    Select(game,next);
                    if(!FreightOpen) k.Put(WorldPixel(next));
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
            if((k.Down(Act.Warp) || click && jump.Contains(pointer)) && CanJump(game))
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
            if(Hands.Signed(text)) PadSigns.Write(r,text,owner.Hands.Sony,tint,label);
            else GUI.Label(r,text,label);
        }

        void Button(Rect r,string text,bool enabled=true,bool primary=false,int size=16)
        {
            bool hot=enabled && r.Contains(pointer);
            if(enabled)
            {
                Fill(r,hot?new Color(.07f,.25f,.28f):primary?new Color(.035f,.18f,.21f):field);
                Fill(new Rect(r.x,r.yMax-1,r.width,1),hot || primary?aqua:rule);
                if(primary) Fill(new Rect(r.x,r.y,2,r.height),aqua);
            }
            if(enabled) owner.Hands.Offer(r);
            Text(r,owner.Hands.Say(text),size,enabled?paper:muted,TextAnchor.MiddleCenter,primary && enabled);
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
                    Fill(screen,Glass(field,.45f));
                    Fill(new Rect(screen.x,screen.y,screen.width,88-screen.y),Glass(panel,.80f));
                    Fill(new Rect(screen.x,87,screen.width,1),rule);
                    Fill(new Rect(screen.x,676,screen.width,1),rule);
                    FlightStatus(game);
                    var manifest=game.Manifest;
                    Button(freight,FreightOpen?"System map":$"Orders   {manifest.Count}",!suit,!suit);
                    Button(close,FocusedWorld>=0 && !direct || !FreightOpen && plot.Family>=0?"M    Close":"Esc    Close");
                    if(FreightOpen) DrawFreight(game);
                    else
                    {
                        Button(reset,FocusedWorld>=0 && StarPlot.Group(FocusedWorld)>=0?direct?"Back":"Esc    Back":
                            FocusedWorld<0 && plot.Family<0?"Reset view":direct?"System":"Esc    System");
                        plot.Draw(Scale,SelectedWorld,LocalGuidance(game)?OceanWorld.World:game.Route.TargetWorld,game,suit?.42f:0);
                        DrawHomes(game);
                    }
                    DrawLabels(game);
                    DrawInspector(game);
                    if(!FreightOpen) DrawPlaces(game);
                    DrawFreightSummary(game);
                    // What is chosen lights up by itself.
                    if(game.Hands.OnPad && !game.Hands.Resting) DrawPointer();
                }
            }
            finally { GUI.matrix=previous; GUI.color=tint; }
        }

        void DrawPointer()
        {
            for(int pass=0;pass<2;pass++)
            {
                float wide=pass==0?5:2, long_=pass==0?15:12;
                var ink=pass==0?new Color(.004f,.016f,.024f,.9f):Color.white;
                Fill(new Rect(pointer.x-long_,pointer.y-wide/2,2*long_,wide),ink);
                Fill(new Rect(pointer.x-wide/2,pointer.y-long_,wide,2*long_),ink);
            }
        }

        // Homes come from their own list and use up none of the pins.
        float settled=-99;
        void DrawHomes(Expedition game)
        {
            // The charge shown is the charge now, also of a home a world away.
            if(Time.unscaledTime-settled>10) { settled=Time.unscaledTime; game.Home.Settle(); }
            foreach(var site in game.Home.Ledger.Sites)
            {
                if(site.Anchor.World!=FocusedWorld || !site.Standing ||
                    !plot.ProjectSurface(site.Anchor.East/OceanWorld.RadiusOf(FocusedWorld),site.Anchor.North/OceanWorld.RadiusOf(FocusedWorld),out var p)) continue;
                Fill(new Rect(p.x-7,p.y-4,14,9),gold);
                for(int i=0;i<5;i++) Fill(new Rect(p.x-9+i*2,p.y-5-i,18-i*4,1.2f),gold);
                Fill(new Rect(p.x-2,p.y,4,5),field);
                string charge=site.Power.Capacity>0?$"    {site.Power.Percent}%":"";
                Text(new Rect(p.x+13,p.y-14,260,26),(site.Name.Length>0?site.Name:"Home")+charge,14,gold);
            }
        }

        void FlightStatus(Expedition game)
        {
            var route=game.Route;
            string vessel=Fleet.Active.Plate;
            Text(new Rect(Left,17,212,24),(suit?"SUIT":vessel)+"     /     N A V",13,aqua);
            Text(new Rect(Left,37,212,38),FreightOpen?"FREIGHT":FocusedWorld>=0?OceanWorld.Host(FocusedWorld)>=0?"MOON VIEW":"PLANET VIEW":"SYSTEM MAP",23,paper,bold:true);
            Fill(new Rect(Left+195,24,1,46),rule);
            string mode, detail;
            if(suit && !route.Active && !route.Assisting)
            {
                string where=game.Seat==Expedition.Station.Riding?"Riding":game.Walk.Floating?"Outside":game.Outside?"On foot":"Aboard";
                mode=$"{OceanWorld.Name(OceanWorld.World)}  /  {where}";
                detail=game.OpenAir?$"Outside air {game.OpenOxygen:0.0} kPa O2":$"Suit air {game.Air:0}%    {Avionics.TimeLeft(game.Walk.AirLeft)}";
                if(game.Outside) detail+=$"    /    Ship {Range(game.transform.position.magnitude)}";
            }
            else if(route.Active)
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
            if(suit && game.OnSuit && game.Air<25)
                Text(new Rect(891,32,216,43),"Suit air low",18,game.Air<10?warning:gold,TextAnchor.MiddleCenter,true);
            else if(alert?.Seconds>0)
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
                    game.Hands.Offer(tag);
                    Fill(tag,new Color(.012f,.030f,.049f,.82f));
                    if(selected) Fill(new Rect(tag.x,tag.y,2,tag.height),ink);
                    Text(tag,OceanWorld.Name(i),14,ink,TextAnchor.MiddleCenter,selected);
                }
                var row=Tab(i);
                game.Hands.Offer(row);
                Fill(row,row.Contains(pointer) || !FreightOpen && i==plot.Hover?rule:selected?panel:field);
                Fill(new Rect(row.x,row.y,row.width,selected?2:1),selected?ink:rule);
                Text(new Rect(row.x+13,row.y+2,112,53),OceanWorld.Name(i),16,ink,bold:selected);
                if(home || target)
                {
                    string caption=home ? local ? (game.Manifest.Focus.Away?"CASE":game.Manifest.Focus.PickupLeg?"PICKUP":"DELIVERY") :
                        game.Route.OrbitalHop?"ORBITAL":game.Route.Active?"ORIGIN":"LOCAL" : "WAYPOINT";
                    Text(new Rect(row.xMax-101,row.y+2,88,53),caption,13,ink,TextAnchor.MiddleRight);
                }
            }
            if(FreightOpen)
            {
                DrawFreightHint(game);
                return;
            }
            int under=Naming?-1:RowAtPointer();
            string guide=say!=null && Time.unscaledTime<sayUntil?say:
                Naming?"Type a name     /     Enter to save":
                under>=0 && rows[under].Hint is string hint?hint:
                FocusedWorld<0?plot.Family>=0?"Double-click the planet or its moon     /     Hold T to look ahead":
                    "Double-click a world to go there     /     Drag to turn     /     Hold T to look ahead":
                under>=0?"Click to follow     /     Right-click to edit":
                "Right-click to name a place     /     Drag to turn     /     Scroll to zoom";
            Text(new Rect(Left,749,538,40),game.Hands.Say(guide),15,muted);
            string scale=FocusedWorld>=0?"15° grid":plot.Ahead>60?$"In {Hours(plot.Ahead)}":plot.Family>=0?"True to scale":"Worlds enlarged";
            if(plot.Ahead>60) DrawAhead();
            Text(new Rect(567,749,313,40),$"{plot.Zoom:0.0}×    /    {scale}",15,muted,TextAnchor.MiddleRight);
        }

        void DrawAhead()
        {
            var box=new Rect(plot.Area.xMax-196,100,180,46);
            Fill(box,new Color(.012f,.030f,.049f,.88f));
            Fill(new Rect(box.x,box.y,2,box.height),gold);
            Text(new Rect(box.x+12,box.y,160,46),$"In {Hours(plot.Ahead)}",21,gold,bold:true);
        }

        static string Hours(double seconds) => seconds<36000?$"{seconds/3600:0.0} hours":$"{seconds/3600:N0} hours";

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
            bool away=cargo?.Away==true, pickup=cargo?.PickupLeg==true;
            bool sample=plot.Surface(pointer,out double sampleLat,out double sampleLon);
            if(sample) { latitude=sampleLat; longitude=sampleLon; }
            var air=game.weather.Airflow;
            var conditions=air.FrontOn(world,latitude,longitude);
            var atmo=WorldAtmosphere.Sample(world,0,conditions.Hazard.Severity(conditions.Storm));
            Fill(new Rect(906,88,374,712),Glass(panel,.86f));
            Fill(new Rect(906,88,1,712),rule);
            Text(new Rect(929,104,183,48),OceanWorld.Name(world),25,home?aqua:target?gold:paper,bold:true);
            Text(new Rect(1106,104,125,48),home?"LOCAL":target?"TARGET":"SURVEY",13,muted,TextAnchor.MiddleRight);
            Fill(new Rect(929,153,302,1),rule);
            void Read(int y,string key,string value,Color color)
            {
                Text(new Rect(929,y,125,26),key,15,muted);
                Text(new Rect(1055,y,176,26),value,16,color,TextAnchor.MiddleRight);
            }
            bool airy=OceanWorld.HasAir(world);
            int host=OceanWorld.Host(world);
            double epoch=BinarySystem.Time;
            if(host>=0) Read(155,"Moon of",$"{OceanWorld.Name(host)}, {BinarySystem.Month(world)/3600:0} hours",aqua);
            else
            {
                int moon=OceanWorld.Moon(world);
                Read(155,"Moon",moon<0?"None":OceanWorld.Name(moon),moon<0?muted:aqua);
            }
            Read(177,"To the sun",$"{Math.Round(SolarSystem.AtWorld(world,epoch).Distance*1e-6)*1000:N0} km",paper);
            // No world spins, so the way round the sun is a day.
            Read(199,"Once round it",$"{SolarSystem.DayOf(world)/3600:0} hours, one day",paper);
            var (hot,cold)=WorldClimate.Range(world);
            string Warm(float c)=>game.Settings.Heat(c*1.8f+32);
            Read(221,"Day, night",$"{Warm(hot)}   {Warm(cold)}",paper);
            Read(243,"Size, gravity",$"{2*OceanWorld.RadiusOf(world)*.001:N0} km   {atmo.GroundGravity:0.00} m/s²",paper);
            Read(265,"Air",airy?$"{atmo.GroundPressureKPa:0} kPa   {atmo.OxygenPercent:0.0}% O2":"None",paper);
            string range=home && !route.Active?Avionics.SpaceRange(game.Altitude*.001):
                Avionics.SpaceRange(RangeKm(game,world));
            Read(287,home && !route.Active?"Altitude":"To orbit",range,paper);
            Fill(new Rect(929,315,302,1),rule);
            string forecast=away?"Case left behind":pickup?"Pickup terminal":cargo!=null?"Delivery terminal":
                home?(route.Active?"Departure surface":"Surface below ship"):"Arrival forecast";
            if(sample) forecast=Coordinates(latitude,longitude);
            Text(new Rect(929,318,302,25),sample || clear?forecast:"Entry point in eclipse",16,sample || clear?aqua:gold,bold:true);
            string falls=SnowReading.Name(world,latitude,longitude).ToLowerInvariant();
            var now=WorldClimate.DayAt(world,latitude,longitude,world==OceanWorld.World && airy?Mathf.Max(0,OceanWorld.Height(latitude*OceanWorld.Radius,longitude*OceanWorld.Radius)):0,epoch);
            Text(new Rect(1095,318,136,25),Warm(now.Now),16,now.Deadly?warning:paper,TextAnchor.MiddleRight,true);
            for(int i=0;i<3;i++)
            {
                int minute=i==2?5:2*i;
                var f=i==0?conditions:air.FrontOn(world,latitude,longitude,minute*60);
                float y=343+22*i;
                Text(new Rect(929,y,66,25),i==0?"Now":$"+{minute} min",15,muted);
                Text(new Rect(995,y,80,25),$"{f.SurfaceWind.magnitude:0} m/s",15,paper);
                string reading=f.Warning.Length>0?f.Warning:airy?$"{f.Rain:0%} {falls}":"Vacuum";
                Text(new Rect(1078,y,153,25),reading,15,f.Warning.Length>0?gold:paper,TextAnchor.MiddleRight,f.Warning.Length>0);
            }
            // How long an open place can be walked on matters more than the view.
            double kills=now.UntilDeadly;
            if(now.Deadly) Read(409,"Deadly outside",double.IsInfinity(now.UntilSafe)?"always":$"for {Hours(now.UntilSafe)}",warning);
            else if(kills<now.Length) Read(409,"Deadly outside",$"in {Hours(kills)}",gold);
            else Read(409,"Visibility",Avionics.Visibility(conditions.Visibility).ToLowerInvariant(),paper);
            bool sunlit=now.Sunlit;
            double turn=sunlit?now.Sunset:now.Sunrise;
            Read(431,sunlit?"Sun sets":"Sun rises",$"in {Hours(turn)}",sunlit?paper:gold);
            Fill(new Rect(929,466,302,1),rule);
            bool drop=target && CanDrop(game);
            Button(set,drop?"Drop waypoint":target?"Waypoint set":local && home?away?"Tracking case":"Tracking depot":"Set waypoint",
                drop || CanSet(game) && !target && !(local && home));
            bool jumpable=CanJump(game);
            bool marker=home && local && !route.OrbitalHop;
            bool secure=marker && !away && pickup && cargo.Stage!=FreightStage.Pickup;
            string action=marker?(away?"Show case":secure?"Show ship":pickup?"Show pickup":"Show delivery"):jumpable?game.pointer.Command(game):"Warp";
            Button(jump,action,marker || jumpable,true);
            string hint=suit && !marker && target?"Take the helm to warp":route.Active?"J to exit warp":route.Assisting?"J to cancel guidance":
                home && local && route.OrbitalHop ? game.pointer.Hint(game,true):
                secure?"Secure the case before liftoff":
                marker ? (game.FreightLanded?"Follow the marker on foot":"Follow the marker to land") :
                game.Manifest.Unsecured?"A case is still in hand":
                home && FreightOpen?"Reserve freight for pickup":
                home?"Select another world":!target?"Set this world as your waypoint":
                game.damage.Integrity<=0?"Repair the hull at the hatch":game.pointer.Hint(game,true);
            Text(new Rect(929,714,302,28),game.Hands.Say(hint),15,jumpable?aqua:target?gold:muted,TextAnchor.MiddleCenter);
            if(FocusedWorld>=0 && !FreightOpen && !Naming)
            {
                if(TrySurfacePin(FocusedWorld,out var lat,out var lon))
                {
                    var place=pins[FocusedWorld][followed[FocusedWorld]];
                    signs.Draw(new Vector2(938,768),20,place.Kind,Landmark.Tint(place.Kind));
                    string far=home && !route.Active?Range(Away(game,lat,lon)):"";
                    Text(new Rect(955,750,124,36),Fit(place.Name,122,14,false),14,aqua);
                    Text(new Rect(1080,750,69,36),far,13,muted,TextAnchor.MiddleRight);
                    Button(editPin,"Edit");
                }
                else Text(new Rect(929,750,302,36),"Point at the surface for weather",15,muted,TextAnchor.MiddleCenter);
            }
        }

        internal static double RangeKm(Expedition game,int world)
        {
            double epoch=BinarySystem.Time;
            double lat=game.Latitude,lon=game.SurfaceAngle;
            var normal=new double3(Math.Sin(lat),Math.Cos(lat)*Math.Cos(lon),Math.Cos(lat)*Math.Sin(lon));
            var origin=game.Route.Active?game.Route.BarycentricPosition:game.InOrbit?game.Path.BarycentricPosition:
                BinarySystem.Centre(OceanWorld.World,epoch)+(OceanWorld.Radius+game.Altitude)*normal;
            var delta=BinarySystem.Centre(world,epoch)-origin;
            return math.max(0,math.length(delta)-OceanWorld.RadiusOf(world)-ProximityFlight.OrbitHeightOf(world))*.001;
        }
    }
}
