using UnityEngine;

namespace Heliopause
{
    // A virtual pointer keeps the OS mouse locked. Entering or leaving
    // instrument focus never warps the mouse or feeds a warp delta to look.
    public sealed partial class HelmPointer
    {
        public bool Free { get; private set; }
        Vector2 cursor;
        public Vector2 Cursor => cursor;
        bool hot, centeredSelection;
        // Over something that can be pressed.
        internal bool Hot => Free && hot;
        // Degrees a second that a stick at the edge of the view turns the head.
        internal Vector2 Pan { get; private set; }
        readonly System.Collections.Generic.List<Vector2> marks=new();
        Camera inspection;
        Vector3 savedEye;
        Quaternion savedLook;
        float savedFov;
        float firstTap=float.NegativeInfinity;
        Vector2 tapPoint;
        // Both close-ups share the same Back action and keep the helm pointer free.
        public bool MapFocused => inspection!=null;
        internal bool AirFocused { get; private set; }
        int displayedWorld=-1, courseSide=-1;
        Aperture glass;
        public int VisibleCorners { get; private set; }
        public bool Selected { get; private set; }
        public Rect DestinationTag { get; private set; }
        public Rect WarpButton { get; private set; }
        public Vector2 Marker { get; private set; }
        public Vector2 Cue { get; private set; }
        public float DiscRadius { get; private set; }
        public bool OverTag { get; private set; }
        public bool OverWarp { get; private set; }

        // From the seated eye each inset pane is convex in ray slopes.
        // Reserve the whole graphic, including its expanded action, within
        // one pane so no upright cuts across a tag or receives a click.
        readonly struct Aperture
        {
            readonly Rect view;
            // The middle of each pane, and the one the head is turned to.
            readonly Vector2 bow, port, starboard;
            readonly int facing;
            readonly Vector3 origin, across, up;

            public Aperture(Camera camera,float focal)
            {
                view=camera.pixelRect;
                var eye=camera.transform;
                across=eye.right*(camera.aspect*view.height/(focal*view.width));
                up=eye.up/focal;
                origin=eye.forward-across*view.center.x-up*view.center.y;
                if(Fleet.Active.Plan!=null)
                {
                    // The pilot of a hull with a plan sits amidships behind one front
                    // pane, with a canted pane on each side of it.
                    bow=camera.WorldToScreenPoint(eye.position+Vector3.forward);
                    var panes=Fleet.Active.Panes;
                    port=camera.WorldToScreenPoint(eye.position+new Vector3(-panes.Side,0,1));
                    starboard=camera.WorldToScreenPoint(eye.position+new Vector3(panes.Side,0,1));
                    facing=eye.forward.x<-panes.Turn ? 2 : eye.forward.x>panes.Turn ? 3 : 1;
                    return;
                }
                bow=camera.WorldToScreenPoint(eye.position+(Kestrel.Active ? new Vector3(.06f,0,1) : new Vector3(0,.18f,1)));
                port=camera.WorldToScreenPoint(eye.position+(Kestrel.Active ? new Vector3(-.54f,0,1) : new Vector3(-.705f,.016f,1)));
                starboard=camera.WorldToScreenPoint(eye.position+(Kestrel.Active ? new Vector3(.84f,0,1) : new Vector3(.705f,.016f,1)));
                float x=eye.forward.x;
                facing=x<(Kestrel.Active?-.37f:-.5f) ? 2 : x>(Kestrel.Active?.47f:.5f) ? 3 : 1;
            }

            Vector3 Ray(Vector2 pixel) => origin+across*pixel.x+up*pixel.y;

            // Which pane this column of glass belongs to. Zero on an upright.
            static int Bay(float x,float y)
            {
                if(Fleet.Active.Plan!=null) return Fleet.Active.Panes.Bay(x,y);
                // Kestrel's starboard pilot sits to the right of the bow
                // binding. Allow for the eye offset as the head turns.
                if(Kestrel.Active)
                    return x>-.17f && x<.27f ? 1 : x>-.79f && x<-.30f ? 2 : x>.45f && x<1.66f ? 3 : 0;
                float side=Mathf.Abs(x);
                // Beyond the raked posts the glass goes on to its rim.
                return side<.41f+.5f*y ? 1 : side<.535f+.73f*y || side>.83f ? 0 : x<0 ? 2 : 3;
            }

            // The hauler's screens stand before the lower part of her side panes.
            static float Sill(float x) => Mathf.Abs(x)<.36f ? -.31f : -.22f;

            int Pane(Vector2 pixel)
            {
                var d=Ray(pixel);
                if(d.z<=0) return 0;
                float x=d.x/d.z, y=d.y/d.z;
                if(Fleet.Active.Plan!=null) return Fleet.Active.Panes.Pane(x,y);
                if(Kestrel.Active ? y<-.17f || y>.155f : y<-.04f || y>.35f) return 0;
                int pane=Bay(x,y);
                return !Kestrel.Active && pane==1 && y<=.35f*x-.06f ? 0 : pane;
            }

            // The panes leave a wide margin so that no card touches a frame. A
            // world can be seen, and pointed at, right up to the uprights.
            public bool Window(Vector2 pixel)
            {
                var d=Ray(pixel);
                if(d.z<=0) return false;
                float x=d.x/d.z, y=d.y/d.z;
                if(Fleet.Active.Plan!=null) return Fleet.Active.Panes.Window(x,y);
                if(!Kestrel.Active) return y>-.08f && y<.46f && Mathf.Abs(x)<.84f;
                // The starboard pane is the nearest and reaches higher and
                // lower. Sounder's own nose stands in the one ahead.
                float sill=Fleet.Active==ShipType.Sounder && x>-.4f && x<.1f ? -.135f : -.17f-.3f*Mathf.Max(0,x-.5f);
                return x>-.88f && x<1.85f && y>sill && y<.185f+.13f*Mathf.Max(0,x-.1f);
            }

            // A corner mark needs less room than a card, but no upright either.
            public bool Marks(Vector2 p,float half)
            {
                int bay=0;
                for(int i=0;i<4;i++)
                {
                    var q=p+new Vector2(i%2==0?-half:half,i<2?-half:half);
                    if(!view.Contains(q) || !Window(q)) return false;
                    var d=Ray(q);
                    int here=Bay(d.x/d.z,d.y/d.z);
                    if(here==0 || i>0 && here!=bay) return false;
                    bay=here;
                }
                return true;
            }

            // The pane on whose side of the uprights this lies.
            int Side(Vector2 pixel)
            {
                var d=Ray(pixel);
                float raked=.493f*d.z+.73f*d.y;
                return d.z<=0 ? facing : d.x<(Kestrel.Active?-.235f*d.z:-raked) ? 2 : d.x>(Kestrel.Active?.36f*d.z:raked) ? 3 : 1;
            }

            // Part of a disc in the glass is enough, even with its centre
            // behind an upright.
            public bool Shows(Vector2 centre,float disc)
            {
                for(int i=0;i<9;i++)
                {
                    var p=i==8 ? centre : centre+.6f*disc*new Vector2(Mathf.Cos(i*Mathf.PI/4),Mathf.Sin(i*Mathf.PI/4));
                    if(view.Contains(p) && Window(p)) return true;
                }
                return false;
            }

            public bool Fits(Vector2 p,Vector2 half)
            {
                if(p.x<view.xMin+half.x || p.x>view.xMax-half.x ||
                    p.y<view.yMin+half.y || p.y>view.yMax-half.y) return false;
                int pane=Pane(p-half);
                return pane!=0 && Pane(p+half)==pane &&
                    Pane(new(p.x-half.x,p.y+half.y))==pane && Pane(new(p.x+half.x,p.y-half.y))==pane;
            }

            Vector2 Clamp(Vector2 p,Vector2 half) => new(
                Mathf.Clamp(p.x,view.xMin+half.x,view.xMax-half.x),
                Mathf.Clamp(p.y,view.yMin+half.y,view.yMax-half.y));

            bool Good(Vector2 p,Vector2 half,int pane) => Fits(p,half) && (pane==0 || Pane(p)==pane);

            // Zero takes any pane, and falls back on the one ahead.
            public bool Place(Vector2 desired,Vector2 half,int pane,out Vector2 position)
            {
                position=Clamp(desired,half);
                if(Good(position,half,pane)) return true;
                var outside=position;
                position=Clamp((pane==0?facing:pane) switch { 2=>port, 3=>starboard, _=>bow },half);
                if(!Good(position,half,pane)) return false;
                // Keep the tag near its target, even when only a sliver of
                // the window remains in view under free look or inspection.
                for(int i=0;i<10;i++)
                {
                    var mid=(position+outside)*.5f;
                    if(Good(mid,half,pane)) position=mid;
                    else outside=mid;
                }
                return true;
            }

            // Keep the centre available for a direct click even if the
            // nearest side of the disc lies behind a frame or off screen.
            // An upright between a world and its card would part the two.
            // The card keeps the side it has until another is clearly better. A
            // ship that sways would make it hop around its world otherwise.
            public bool Label(Vector2 marker,float radius,float unit,Sighting[] sky,int self,ref int side,out Vector2 tag) =>
                Label(marker,radius,unit,sky,self,Side(marker),ref side,out tag) || Label(marker,radius,unit,sky,self,0,ref side,out tag);

            bool Label(Vector2 marker,float radius,float unit,Sighting[] sky,int self,int pane,ref int side,out Vector2 tag)
            {
                var half=new Vector2(88,43)*unit;
                int first=marker.x>view.center.x+view.width*.08f ? 1 : 0, kept=side;
                float best=float.NegativeInfinity;
                bool covered=true;
                tag=default;
                // Its present side, then right and left, then above and below.
                for(int n=kept<0?0:-1;n<4;n++)
                {
                    int i=n<0 ? kept : n<2 ? n^first : n;
                    var offset=i<2 ? new Vector2((radius+99*unit)*(i==0?1:-1),radius*.7f-17*unit) :
                        Vector2.up*((radius+58*unit)*(i==2?1:-1));
                    if(!Place(marker+offset,half,pane,out var point)) continue;
                    float gap=Mathf.Max(Mathf.Abs(point.x-marker.x)-half.x,Mathf.Abs(point.y-marker.y)-half.y);
                    if(gap<4*unit) continue;
                    // A card over another world would keep the pointer off it. The present
                    // side gives way later than a new one is taken, or a neighbour at the
                    // edge of the card would send it to and fro.
                    bool covers=false;
                    var edge=n<0 ? half-Vector2.one*(16*unit) : half;
                    for(int w=0;w<sky.Length;w++)
                        covers|=w!=self && sky[w].Seen && Mathf.Abs(sky[w].Point.x-point.x)<edge.x && Mathf.Abs(sky[w].Point.y-point.y)<edge.y;
                    if(covers && !covered || covers==covered && gap<=best) continue;
                    tag=point;
                    side=i;
                    best=n<0 ? gap+15*unit : gap;
                    covered=covers;
                    if(!covered && best>=radius+8*unit) return true;
                }
                return best>=4*unit;
            }
        }

        public void Project(Expedition game)
        {
            var camera=game.eyes;
            var view=camera.pixelRect;
            float unit=Mathf.Min(view.width/1280f,view.height/800f);
            if(unit<=0) { Release(); return; }
            int prior=Pointed;
            var held=PointedTag;
            Clear();
            if(MapFocused) return;
            float focal=.5f*view.height/Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
            glass=new Aperture(camera,focal);
            Measure(game);
            Survey(game,camera,focal,unit);
            ProjectCourse(game,camera,focal,unit);
            Point(game,unit,prior,held);
        }

        void ProjectCourse(Expedition game,Camera camera,float focal,float unit)
        {
            var route=game.Route;
            // A confirmation belongs to the world the pilot clicked. Do not
            // transfer an open warp action to a newly selected destination.
            int destination=route.TargetWorld;
            if(displayedWorld!=destination)
            {
                displayedWorld=destination;
                courseSide=-1;
                Selected=centeredSelection=OverTag=OverWarp=false;
            }
            if(!route.DestinationSet || !game.Power.Live || !game.systems.IsOn("Instruments") || route.TargetRadius<=0)
            {
                Selected=centeredSelection=false;
                return;
            }
            var view=camera.pixelRect;
            Vector3 direction=Quaternion.Inverse(game.Rotation)*route.Target;
            Vector3 eye=camera.transform.InverseTransformDirection(direction);
            float radius=route.TargetRadius;
            var center=view.center;
            Vector2 projected=camera.WorldToScreenPoint(camera.transform.position+direction*100);
            float h=game.Altitude, r=(float)OceanWorld.Radius;
            bool visible=route.Active || (game.InOrbit ? Exposed(destination) :
                route.Target.y>=-Mathf.Sqrt(h*(h+2*r))/(r+h));
            float disc=eye.z>0 ? Disc(focal,radius,eye.z) : 0;
            if(eye.z>0 && visible && radius<(route.Active?WidestAhead:Widest) && glass.Shows(projected,disc))
            {
                Marker=projected;
                DiscRadius=disc<SmallDisc*unit ? SmallMark*unit : disc+Clearance*unit;
                VisibleCorners=Corners(Marker,DiscRadius,unit);
            }
            else
            {
                var aim=new Vector2(eye.x,eye.y);
                Cue=aim.sqrMagnitude<.0001f ? Vector2.right : aim.normalized;
                var edge=route.Active ? center+Vector2.up*view.height : center+Cue*view.width;
                if(!glass.Place(edge,Vector2.one*(18*unit),0,out var marker))
                {
                    Selected=centeredSelection=false;
                    return;
                }
                Marker=marker;
            }

            // Reserve the button height before selection so the hit target
            // never jumps out from under the cursor when the menu opens.
            if(!glass.Label(Marker,DiscRadius,unit,sky,destination,ref courseSide,out var tag))
            {
                DiscRadius=0;
                VisibleCorners=0;
                Selected=centeredSelection=false;
                return;
            }
            DestinationTag=Face(tag,unit);
            if(Selected && Available(game))
                WarpButton=new Rect(DestinationTag.x,tag.y-39*unit,DestinationTag.width,32*unit);
        }

        internal static bool Available(Expedition game)
        {
            var route=game.Route;
            return route.Active || route.Assisting || (route.DestinationSet || route.OrbitalHop) && game.InOrbit && game.Bay?.Isolated!=true &&
                game.PowerPercent>=Transfer.WarpReserve && (!route.WaitRequired || route.CanWait);
        }

        public string Hint(Expedition game,bool inspecting=false)
        {
            var route=game.Route;
            if(route.Active) return $"Warp {Avionics.TimeLeft(route.SecondsLeft)}   J exit";
            if(route.Waiting && route.CanWait) return $"Wait 30×  {route.WaitSeconds/game.Warp:0} s  J cancel";
            if(route.Assisting) return "Aligning    J cancel";
            if(game.Bay?.Isolated==true) return "Reset drive isolator";
            if(!game.InOrbit)
            {
                float climb=Mathf.Max(0,Squall.AtmosphereTop-game.Altitude);
                return climb<1000 ? $"Climb {climb:0} m to warp" : $"Climb {climb*.001f:0.0} km to warp";
            }
            if(game.PowerPercent<Transfer.WarpReserve) return $"Warp needs {Transfer.WarpReserve:0}% battery";
            if(route.WaitRequired && !route.CanWait && route.Eclipsed) return "Destination in eclipse";
            if(route.Detour) return $"{OceanWorld.Name(route.Obstacle)} is in the way. Jump there first";
            if(route.WaitRequired && !route.CanWait)
                return route.Clear ? "Climb to clear path" : $"Blocked by {route.Origin}";
            if(Selected || inspecting)
            {
                if(!game.EngineOn) return "Ignition required";
                if(route.WaitRequired) return $"Clear in {route.WaitSeconds/30:0} s at 30×";
                if(route.OrbitalHop) return "Follow orbit to depot";
                return route.Aligned ? "Aligned" : "Auto alignment";
            }
            if(game.Warp>1) return "Time 30×    T resume";
            if(OverTag) return "Click to warp";
            if(!game.EngineOn) return "I ignite   /   Opt + click";
            if(route.WaitRequired) return "Blocked   J to wait";
            return Free ? "Click to warp" : "J warp   /   Opt + click";
        }

        public string Command(Expedition game)
        {
            var route=game.Route;
            if(route.Active) return "Exit warp";
            if(route.Assisting) return "Cancel guidance";
            if(!game.EngineOn) return "Start engines";
            if(route.OrbitalHop) return "Orbital warp";
            return route.WaitRequired ? "Wait 30× + warp" : route.Aligned ? "Warp" : "Align + warp";
        }

        internal void Activate(Expedition game)
        {
            var route=game.Route;
            if(!route.Active && !route.Assisting && !game.EngineOn) { game.HelmAction("Engine"); return; }
            game.HelmAction("Jump");
            Selected=false;
        }

        public bool CloseMap()
        {
            firstTap=float.NegativeInfinity;
            if(!MapFocused) return false;
            inspection.transform.SetLocalPositionAndRotation(savedEye,savedLook);
            inspection.fieldOfView=savedFov;
            inspection=null;
            AirFocused=false;
            Free=hot=false;
            return true;
        }

        public void Release()
        {
            CloseMap();
            Free=Selected=centeredSelection=OverTag=OverWarp=hot=false;
            Pan=Vector2.zero;
            Clear();
        }

        void Clear()
        {
            DestinationTag=WarpButton=default;
            DiscRadius=0;
            VisibleCorners=0;
            Cue=Vector2.zero;
            Pointed=-1;
            PointedTag=default;
        }

        // Keep the physical face and switch rail in view. The same world
        // rays still hit their original targets at every aspect ratio.
        void FramePanel(Transform panel)
        {
            const float distance=.41f;
            // Swift has no rail. Leave its gauges clear of the sound meter
            // even in a narrow window with the debug layer on.
            float span=Mathf.Max(.365f,(AirFocused?.72f:.54f)/Mathf.Max(.1f,inspection.aspect));
            if(AirFocused) span*=panel.lossyScale.y;
            inspection.fieldOfView=2*Mathf.Atan(span/(2*distance))*Mathf.Rad2Deg;
            var eye=panel.position-panel.forward*distance-panel.up*(AirFocused?0:.017f);
            inspection.transform.SetPositionAndRotation(eye,panel.rotation);
        }

        bool FocusTap(Expedition game,Ray ray)
        {
            float prior=firstTap;
            firstTap=float.NegativeInfinity;
            if(MapFocused || !game.avionics.MapHit(game.eyes.transform.position,ray.direction,out var point)) return false;
            float now=Time.unscaledTime;
            if(now-prior>.48f || (point-tapPoint).sqrMagnitude>16*16)
            {
                firstTap=now;
                tapPoint=point;
                return false;
            }
            Inspect(game,false);
            return true;
        }

        internal void Inspect(Expedition game,bool air)
        {
            Release();
            AirFocused=air;
            inspection=game.eyes;
            savedEye=inspection.transform.localPosition;
            savedLook=inspection.transform.localRotation;
            savedFov=inspection.fieldOfView;
            var panel=game.avionics.InspectionMount;
            FramePanel(panel);
            // Park in the gutter between columns, away from any switches.
            cursor=air ? inspection.pixelRect.center : inspection.WorldToScreenPoint(panel.TransformPoint(-.014f,.004f,0));
            Free=true;
            game.SwitchSound(true);
        }

        // How fast the player has set the view to turn, in degrees for each count.
        internal float Look=.26f;

        // Pixels for each count of the mouse: a little over half of what the
        // same hand moves the view by. It must not depend on the speed of a
        // single frame, or the cursor jerks with every uneven frame. The system
        // already lets quick movements reach further.
        public static float Gain(float look,float fov,float height) =>
            .6f*look*Mathf.Deg2Rad*.5f*height/Mathf.Tan(Mathf.Clamp(fov,5,120)*Mathf.Deg2Rad*.5f);

        internal static bool Option(Hands k) => k?.Pointing==true && k.Held(Act.Pointer);

        // Marks are what a stick finds its way to. The mouse needs none.
        bool Move(bool free,Hands k,Camera camera,Vector2 start)
        {
            var bounds=camera.pixelRect;
            bool changed=free!=Free;
            Free=free;
            Pan=Vector2.zero;
            if(!free || changed) cursor=start;
            else if(k.OnPad) Steer(k,bounds);
            else
            {
                // The map brings its own narrow view, and the hand should not notice.
                cursor+=Hands.Swing*Gain(Look,MapFocused?savedFov:camera.fieldOfView,bounds.height);
                cursor.x=Mathf.Clamp(cursor.x,bounds.xMin,bounds.xMax-1);
                cursor.y=Mathf.Clamp(cursor.y,bounds.yMin,bounds.yMax-1);
            }
            return changed;
        }

        void Steer(Hands k,Rect bounds)
        {
            if(k.Nav!=Vector2Int.zero) { cursor=Hands.Next(cursor,k.Nav,marks); return; }
            Vector2? pull=null;
            float reach=.045f*bounds.height;
            foreach(var mark in marks)
            {
                float d=(mark-cursor).magnitude;
                if(d<reach) { reach=d; pull=mark; }
            }
            var stick=k.PointerStick;
            cursor=Hands.Glide(cursor,stick,pull,bounds,Mathf.Min(Time.unscaledDeltaTime,.1f));
            if(MapFocused) return;
            bool side=stick.x<0?cursor.x<=bounds.xMin+2:cursor.x>=bounds.xMax-3, end=stick.y<0?cursor.y<=bounds.yMin+2:cursor.y>=bounds.yMax-3;
            Pan=new Vector2(side?stick.x:0,end?stick.y:0)*62;
        }

        internal Ray DashRay(Camera camera,Hands k,Vector3 display,System.Action<Camera,System.Collections.Generic.List<Vector2>> offer)
        {
            bool free=Option(k);
            var bounds=camera.pixelRect;
            var start=bounds.center;
            if(free && !Free)
            {
                var point=camera.WorldToScreenPoint(display);
                if(point.z>0 && bounds.Contains(point)) start=point;
            }
            marks.Clear();
            if(free) offer(camera,marks);
            Move(free,k,camera,start);
            return camera.ScreenPointToRay(cursor);
        }

        internal void DashHover(bool active) => hot=active;

        public string Use(Expedition game,Hands k)
        {
            var camera=game.eyes;
            if(MapFocused)
            {
                var panel=game.avionics.InspectionMount;
                if(!panel || !k.Pointing || k.Down(Act.Leave)) CloseMap();
                else FramePanel(panel);
            }
            bool option=Option(k);
            bool dismiss=!k.Pointing || k.Down(Act.Warp) || k.Down(Act.Inspect);
            if(!option || dismiss) firstTap=float.NegativeInfinity;
            if(dismiss) Selected=false;
            if(option || dismiss) centeredSelection=false;
            bool free=option || centeredSelection || MapFocused;
            var bounds=camera.pixelRect;
            marks.Clear();
            if(free && k.OnPad)
            {
                game.avionics.Marks(camera,marks);
                if(!AirFocused)
                {
                    game.systems.Panel?.Marks(camera,marks);
                    game.systems.Board?.Marks(camera,marks);
                    if(WarpButton.width>0) marks.Add(WarpButton.center);
                    if(DestinationTag.width>0) marks.Add(DestinationTag.center);
                    for(int i=0;i<sky.Length;i++) if(Sky(i).Seen) marks.Add(Sky(i).Point);
                }
            }
            bool changed=Move(free,k,camera,bounds.center);
            var ray=camera.ScreenPointToRay(cursor);
            if(!free) Selected=false;
            Project(game);
            if(!AirFocused && !offered && !game.Route.DestinationSet && Seen>0) offered=game.OfferWorlds();
            bool click=!dismiss && k.Down(Act.Click);
            OverWarp=free && WarpButton.Contains(cursor);
            bool planet=DiscRadius>0 && glass.Window(cursor) &&
                (Marker-cursor).sqrMagnitude<DiscRadius*DiscRadius;
            // A deliberate click on the world under the reticle opens the same
            // menu as Option. A second click confirms. Dismissal never fires a
            // cockpit switch behind the pointer.
            OverTag=!OverWarp && Pointed<0 && (free && DestinationTag.Contains(cursor) || planet && (free || Available(game)));
            bool menu=OverTag || OverWarp || Pointed>=0 || centeredSelection;
            if(click && option && !menu && FocusTap(game,ray)) return null;
            // Prevent a clipped control on an adjacent panel from engaging
            // when the pointer runs against a window edge.
            if(MapFocused && (Mathf.Abs(cursor.x-bounds.center.x)>.47f*bounds.width ||
                Mathf.Abs(cursor.y-bounds.center.y)>.47f*bounds.height)) click=false;
            var target=game.avionics.PointAt(camera.transform.position,ray.direction,
                click && !menu,k.Held(Act.Click) && !changed && !menu);
            if(game.Map.Open) return null;
            if(OverWarp) target=Command(game);
            else if(OverTag) target=game.Route.Destination;
            else if(Pointed>=0) target=OceanWorld.Name(Pointed);
            if(click && Pointed>=0) Choose(game);
            else if(click && (free || OverTag))
            {
                if(OverWarp) Activate(game);
                else Selected=OverTag && !Selected;
                Project(game);
            }
            centeredSelection=Selected && !option;
            Free=option || centeredSelection || MapFocused;
            hot=target!=null;
            return target;
        }

        public void Draw(float scale)
        {
            if(!Free || scale<=0) return;
            float x=cursor.x/scale;
            float y=(Screen.height-cursor.y)/scale;
            var restore=GUI.color;
            var white=Texture2D.whiteTexture;
            GUI.color=CabinLight.Overlay;
            GUI.DrawTexture(new Rect(x-9,y-2,18,4),white);
            GUI.DrawTexture(new Rect(x-2,y-9,4,18),white);
            GUI.color=hot ? CabinLight.Cabin : CabinLight.Porcelain;
            GUI.DrawTexture(new Rect(x-8,y-1,16,2),white);
            GUI.DrawTexture(new Rect(x-1,y-8,2,16),white);
            GUI.color=restore;
        }
    }
}
