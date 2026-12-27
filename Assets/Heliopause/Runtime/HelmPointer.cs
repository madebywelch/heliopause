using UnityEngine;

namespace Heliopause
{
    // A virtual pointer keeps the OS mouse locked. Entering or leaving
    // instrument focus never warps the mouse or feeds a warp delta to look.
    public sealed class HelmPointer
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
        public bool MapFocused => inspection!=null;
        int displayedWorld=-1;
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
            readonly Vector2 anchor;
            readonly Vector3 origin, across, up;

            public Aperture(Camera camera,float focal)
            {
                view=camera.pixelRect;
                var eye=camera.transform;
                across=eye.right*(camera.aspect*view.height/(focal*view.width));
                up=eye.up/focal;
                origin=eye.forward-across*view.center.x-up*view.center.y;
                Vector3 target=new(0,.18f,1);
                if(Kestrel.Active)
                {
                    float x=eye.forward.x;
                    target=new(x<-.37f ? -.54f : x>.47f ? .84f : .06f,0,1);
                }
                anchor=camera.WorldToScreenPoint(eye.position+target);
            }

            int Pane(Vector2 pixel)
            {
                var d=origin+across*pixel.x+up*pixel.y;
                if(d.z<=0) return 0;
                if(Kestrel.Active)
                {
                    // Kestrel's starboard pilot sits to the right of the bow
                    // binding. Allow for the eye offset as the head turns.
                    if(d.y<-.17f*d.z || d.y>.155f*d.z) return 0;
                    if(d.x>-.17f*d.z && d.x<.27f*d.z) return 1;
                    if(d.x>-.79f*d.z && d.x<-.30f*d.z) return 2;
                    return d.x>.45f*d.z && d.x<1.66f*d.z ? 3 : 0;
                }
                return d.y>-.04f*d.z && d.y<.35f*d.z &&
                    Mathf.Abs(d.x)<.41f*d.z+.5f*d.y && d.y>.35f*d.x-.06f*d.z ? 1 : 0;
            }

            public bool Clear(Vector2 pixel) => Pane(pixel)!=0;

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

            public bool Place(Vector2 desired,Vector2 half,out Vector2 position)
            {
                position=Clamp(desired,half);
                if(Fits(position,half)) return true;
                var outside=position;
                position=Clamp(anchor,half);
                if(!Fits(position,half)) return false;
                // Keep the tag near its target, even when only a sliver of
                // the window remains in view under free look or inspection.
                for(int i=0;i<10;i++)
                {
                    var mid=(position+outside)*.5f;
                    if(Fits(mid,half)) position=mid;
                    else outside=mid;
                }
                return true;
            }

            // Keep the centre available for a direct click even if the
            // nearest side of the disc lies behind a frame or off screen.
            public bool Label(Vector2 marker,float radius,float unit,out Vector2 tag)
            {
                var half=new Vector2(88,43)*unit;
                float span=(radius+99*unit)*(marker.x>view.center.x+view.width*.08f?-1:1);
                float best=float.NegativeInfinity;
                tag=default;
                for(int i=0;i<4;i++)
                {
                    var offset=i<2 ? new Vector2(i==0?span:-span,radius*.7f-17*unit) :
                        Vector2.up*((radius+58*unit)*(i==2?1:-1));
                    if(!Place(marker+offset,half,out var point)) continue;
                    float gap=Mathf.Max(Mathf.Abs(point.x-marker.x)-half.x,Mathf.Abs(point.y-marker.y)-half.y);
                    if(gap>best) { tag=point; best=gap; }
                    if(best>=radius+8*unit) return true;
                }
                return best>=4*unit;
            }
        }

        public void Project(Expedition game)
        {
            DestinationTag=WarpButton=default;
            DiscRadius=0;
            VisibleCorners=0;
            Cue=Vector2.zero;
            if(MapFocused) return;
            var route=game.Route;
            // A confirmation belongs to the world the pilot clicked. Do not
            // transfer an open warp action to a newly selected destination.
            int destination=route.TargetWorld;
            if(displayedWorld!=destination)
            {
                displayedWorld=destination;
                Selected=centeredSelection=OverTag=OverWarp=false;
            }
            if(!route.DestinationSet || !game.Power.Live || !game.systems.IsOn("Instruments") || route.TargetRadius<=0)
            {
                Selected=centeredSelection=false;
                return;
            }
            var camera=game.eyes;
            var view=camera.pixelRect;
            float unit=Mathf.Min(view.width/1280f,view.height/800f);
            if(unit<=0) { Release(); return; }
            Vector3 direction=Quaternion.Inverse(game.Rotation)*route.Target;
            Vector3 eye=camera.transform.InverseTransformDirection(direction);
            float focal=.5f*view.height/Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
            glass=new Aperture(camera,focal);
            float radius=route.TargetRadius;
            var center=view.center;
            Vector2 projected=camera.WorldToScreenPoint(camera.transform.position+direction*100);
            float h=game.Altitude, r=(float)OceanWorld.Radius;
            bool visible=route.Active || route.InTransitSpace && route.TargetWorld==OceanWorld.World ||
                route.Target.y>=-Mathf.Sqrt(h*(h+2*r))/(r+h);
            if(eye.z>0 && visible && radius<12 && view.Contains(projected) && glass.Clear(projected))
            {
                Marker=projected;
                DiscRadius=focal*Mathf.Tan(radius*Mathf.Deg2Rad)/(eye.z*eye.z)+6*unit;
                for(int i=0;i<4;i++)
                {
                    var corner=new Vector2(i%2==0?-1:1,i<2?1:-1);
                    var middle=Marker+corner*(DiscRadius-4*unit);
                    if(glass.Fits(middle,Vector2.one*(7*unit))) VisibleCorners|=1<<i;
                }
            }
            else
            {
                var aim=new Vector2(eye.x,eye.y);
                Cue=aim.sqrMagnitude<.0001f ? Vector2.right : aim.normalized;
                var edge=route.Active ? center+Vector2.up*view.height : center+Cue*view.width;
                if(!glass.Place(edge,Vector2.one*(18*unit),out var marker))
                {
                    Selected=centeredSelection=false;
                    return;
                }
                Marker=marker;
            }

            // Reserve the button height before selection so the hit target
            // never jumps out from under the cursor when the menu opens.
            if(!glass.Label(Marker,DiscRadius,unit,out var tag))
            {
                DiscRadius=0;
                VisibleCorners=0;
                Selected=centeredSelection=false;
                return;
            }
            DestinationTag=new Rect(tag.x-84*unit,tag.y-5*unit,168*unit,44*unit);
            if(Selected && Available(game))
                WarpButton=new Rect(DestinationTag.x,tag.y-39*unit,DestinationTag.width,32*unit);
        }

        internal static bool Available(Expedition game)
        {
            var route=game.Route;
            return route.Active || route.Assisting || (route.DestinationSet || route.OrbitalHop) && game.InOrbit && game.Bay?.Isolated!=true && !game.DoorOpen &&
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
            if(game.DoorOpen) return "Close the hatch";
            if(game.PowerPercent<Transfer.WarpReserve) return $"Warp needs {Transfer.WarpReserve:0}% battery";
            if(route.WaitRequired && !route.CanWait && route.Eclipsed) return "Destination in eclipse";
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
            if(OverTag) return "Click to select";
            if(!game.EngineOn) return "I ignite   /   Opt + click";
            if(route.WaitRequired) return "Blocked   J to wait";
            return Free ? "Select destination" : "J warp   /   Opt + click";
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
            Free=hot=false;
            return true;
        }

        public void Release()
        {
            CloseMap();
            Free=Selected=centeredSelection=OverTag=OverWarp=hot=false;
            Pan=Vector2.zero;
            DestinationTag=WarpButton=default;
            DiscRadius=0;
            VisibleCorners=0;
        }

        // Keep the physical face and switch rail in view. The same world
        // rays still hit their original targets at every aspect ratio.
        void FrameMap(Transform panel)
        {
            const float distance=.41f;
            float span=Mathf.Max(.365f,.54f/Mathf.Max(.1f,inspection.aspect));
            inspection.fieldOfView=2*Mathf.Atan(span/(2*distance))*Mathf.Rad2Deg;
            var eye=panel.position-panel.forward*distance-panel.up*.017f;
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
            Release();
            inspection=game.eyes;
            savedEye=inspection.transform.localPosition;
            savedLook=inspection.transform.localRotation;
            savedFov=inspection.fieldOfView;
            FrameMap(game.avionics.MapMount);
            // Park in the gutter between the plot and its readouts.
            cursor=inspection.WorldToScreenPoint(game.avionics.MapMount.TransformPoint(-.014f,.004f,0));
            Free=true;
            game.SwitchSound(true);
            return true;
        }

        // Preserve single-pixel adjustments over a switch. A quick sweep
        // crosses the same fraction of a Retina or 1080p instrument panel.
        public static float Gain(float speed,float width,float height)
        {
            float scale=Mathf.Max(1,Mathf.Max(width/1920,height/1080));
            return Mathf.SmoothStep(1,4.25f*scale,Mathf.InverseLerp(95,740,speed));
        }

        internal static bool Option(Hands k) => k?.Pointing==true && k.Held(Act.Pointer);

        // Marks are what a stick finds its way to. The mouse needs none.
        bool Move(bool free,Hands k,Rect bounds,Vector2 start)
        {
            bool changed=free!=Free;
            Free=free;
            Pan=Vector2.zero;
            if(!free || changed) cursor=start;
            else if(k.OnPad) Steer(k,bounds);
            else
            {
                var delta=Hands.Swing;
                float speed=delta.magnitude/Mathf.Max(Time.unscaledDeltaTime,.001f);
                if(float.IsFinite(speed)) cursor+=delta*Gain(speed,bounds.width,bounds.height);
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
            Move(free,k,bounds,start);
            return camera.ScreenPointToRay(cursor);
        }

        internal void DashHover(bool active) => hot=active;

        public string Use(Expedition game,Hands k)
        {
            var camera=game.eyes;
            if(MapFocused)
            {
                if(!game.avionics.MapMount || !k.Pointing || k.Down(Act.Leave))
                    CloseMap();
                else FrameMap(game.avionics.MapMount);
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
                if(WarpButton.width>0) marks.Add(WarpButton.center);
                if(DestinationTag.width>0) marks.Add(DestinationTag.center);
            }
            bool changed=Move(free,k,bounds,bounds.center);
            var ray=camera.ScreenPointToRay(cursor);
            if(!free) Selected=false;
            Project(game);
            bool click=!dismiss && k.Down(Act.Click);
            OverWarp=free && WarpButton.Contains(cursor);
            bool planet=DiscRadius>0 && glass.Clear(cursor) &&
                (Marker-cursor).sqrMagnitude<DiscRadius*DiscRadius;
            // A deliberate click on the world under the reticle opens the same
            // menu as Option. A second click confirms. Dismissal never fires a
            // cockpit switch behind the pointer.
            OverTag=!OverWarp && (free && DestinationTag.Contains(cursor) || planet && (free || Available(game)));
            bool menu=OverTag || OverWarp || centeredSelection;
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
            if(click && (free || OverTag))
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
            GUI.color=new Color(.01f,.04f,.06f,.9f);
            GUI.DrawTexture(new Rect(x-9,y-2,18,4),white);
            GUI.DrawTexture(new Rect(x-2,y-9,4,18),white);
            GUI.color=hot ? new Color(1,.70f,.25f) : Color.white;
            GUI.DrawTexture(new Rect(x-8,y-1,16,2),white);
            GUI.DrawTexture(new Rect(x-1,y-8,2,16),white);
            GUI.color=restore;
        }
    }
}
