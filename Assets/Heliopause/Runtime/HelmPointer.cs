using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // A virtual pointer keeps the OS mouse locked. Entering or leaving
    // instrument focus never warps the mouse or feeds a warp delta to look.
    public sealed class HelmPointer
    {
        public bool Free { get; private set; }
        Vector2 cursor;
        bool hot, centeredSelection;
        const float GlassBottom=.45f;
        Renderer windscreen;
        public bool Selected { get; private set; }
        public Rect DestinationTag { get; private set; }
        public Rect WarpButton { get; private set; }
        public Vector2 Marker { get; private set; }
        public Vector2 Cue { get; private set; }
        public float DiscRadius { get; private set; }
        public bool OverTag { get; private set; }
        public bool OverWarp { get; private set; }

        // Use the same tangent-space direction as the sky shader. Keep the
        // selector above the panel rails, including when the world is aft.
        public void Project(Expedition game)
        {
            var route=game.Route;
            if(!game.Power.Live || !game.systems.IsOn("Instruments") ||
                !game.InOrbit && game.Altitude<Squall.AtmosphereTop*.65f || route.TargetRadius<=0)
            {
                DestinationTag=WarpButton=default;
                DiscRadius=0;
                Selected=centeredSelection=false;
                return;
            }
            var camera=game.eyes;
            var view=camera.pixelRect;
            float unit=Mathf.Min(view.width/1280f,view.height/800f);
            if(unit<=0) { Release(); return; }
            Vector3 direction=Quaternion.Inverse(game.Rotation)*(route.Active && route.Returning ? route.Departure : route.Target);
            Vector3 eye=camera.transform.InverseTransformDirection(direction);
            float focal=.5f*view.height/Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
            float radius=route.Active && route.Returning ? route.HomeRadius : route.TargetRadius;
            float lower=view.yMin+view.height*GlassBottom;
            float upper=view.yMin+view.height*.92f;
            var center=view.center;
            var aim=new Vector2(eye.x,eye.y);
            var origin=camera.transform.position;
            Vector2 projected=camera.WorldToScreenPoint(origin+direction*100);
            if(!windscreen) windscreen=game.damage.skin.transform.Find("WindowFront").GetComponent<Renderer>();
            // The viewport may crop a disc even when its centre is beyond an
            // edge. Test the closest visible ray, independently of label margins.
            var nearest=camera.ScreenPointToRay(new Vector2(Mathf.Clamp(projected.x,view.xMin,view.xMax),
                Mathf.Clamp(projected.y,lower,view.yMax)));
            // An unobstructed view of the planet is possible before the ship
            // leaves the atmosphere. Use the same limb as the sky renderer.
            float h=game.Altitude, r=(float)OceanWorld.Radius;
            bool visible=route.Active || route.Target.y>=-Mathf.Sqrt(h*(h+2*r))/(r+h);
            bool inView=eye.z>0 && visible
                && Vector3.Dot(nearest.direction,direction)>=Mathf.Cos(radius*Mathf.Deg2Rad)
                && windscreen.bounds.IntersectRay(nearest);
            float size=168*unit;
            float left=view.xMin+32*unit, right=view.xMax-32*unit;
            DiscRadius=0;
            Cue=Vector2.zero;
            if(inView && radius<12)
            {
                Marker=projected;
                // Perspective magnifies the radial axis towards the screen edge.
                DiscRadius=focal*Mathf.Tan(radius*Mathf.Deg2Rad)/(eye.z*eye.z)+6*unit;
            }
            else
            {
                // A clamped chevron always points towards the hidden world.
                // During close approach let the expanding planet fill the view.
                Cue=aim.sqrMagnitude<.0001f ? Vector2.right : aim.normalized;
                float edge=Cue.y>0 ? upper-center.y : center.y-lower;
                float t=Mathf.Min((right-left)*.5f/Mathf.Max(.001f,Mathf.Abs(Cue.x)),
                    edge/Mathf.Max(.001f,Mathf.Abs(Cue.y)));
                Marker=route.Active ? new Vector2(left,upper) : center+Cue*t;
            }
            float offset=DiscRadius+15*unit;
            float x=Marker.x+offset;
            if(x+size>right) x=Marker.x-offset-size;
            float y=Mathf.Clamp(Marker.y-22*unit,lower+36*unit,upper-44*unit);
            DestinationTag=new Rect(Mathf.Clamp(x,left,right-size),y,size,44*unit);
            WarpButton=Selected && Available(game) ? new Rect(DestinationTag.x,y-34*unit,size,32*unit) : default;
        }

        static bool Available(Expedition game)
        {
            var route=game.Route;
            return route.Active || route.Assisting || game.InOrbit && !game.DoorOpen &&
                game.PowerPercent>=Transfer.WarpReserve && (!route.WaitRequired || route.CanWait);
        }

        public string Hint(Expedition game)
        {
            var route=game.Route;
            if(route.Active) return $"Warp {route.SecondsLeft:0.0} s   J reverse";
            if(route.Waiting && route.CanWait) return $"Wait 30×  {route.WaitSeconds/game.Warp:0} s  J cancel";
            if(route.Assisting) return "Aligning    J cancel";
            if(!game.InOrbit)
            {
                float climb=Mathf.Max(0,Squall.AtmosphereTop-game.Altitude);
                return climb<1000 ? $"Climb {climb:0} m to warp" : $"Climb {climb*.001f:0.0} km to warp";
            }
            if(game.DoorOpen) return "Close the hatch";
            if(game.PowerPercent<Transfer.WarpReserve) return $"Warp needs {Transfer.WarpReserve:0}% battery";
            if(route.WaitRequired && !route.CanWait)
                return route.Clear ? "Climb to clear path" : $"Blocked by {route.Origin}";
            if(Selected)
            {
                if(!game.EngineOn) return "Ignition required";
                if(NeedCoast(game)) return game.Throttle<.2f ? "More thrust needed" : "Coast while waiting";
                if(route.WaitRequired) return $"Clear in {route.WaitSeconds/30:0} s at 30×";
                return route.Aligned ? "Aligned" : "Auto alignment";
            }
            if(game.Warp>1) return $"Time 30×    {game.SurfaceAngle*Mathf.Rad2Deg:0.0}°";
            if(OverTag) return "Click to select";
            if(!game.EngineOn) return "I ignite   /   Opt + click";
            if(game.Throttle<.2f) return "Shift to 20% throttle";
            if(route.WaitRequired) return NeedCoast(game) ? "Ctrl to 20% to wait" : "Blocked   J to wait";
            return Free ? "Select destination" : "J warp   /   Opt + click";
        }

        public string Command(Expedition game)
        {
            var route=game.Route;
            if(route.Active) return "Reverse course";
            if(route.Assisting) return "Cancel guidance";
            if(!game.EngineOn) return "Start engines";
            if(NeedCoast(game)) return "Set 20% throttle";
            return route.WaitRequired ? "Wait 30× + warp" : route.Aligned ? "Warp" : "Align + warp";
        }

        // Long waits at full output can deplete a pack before the lane opens.
        // Offer a positive coast action rather than moving the lever silently.
        static bool NeedCoast(Expedition game) => game.Throttle<.2f ||
            game.InOrbit && game.Route.WaitRequired && game.Throttle>.2f;

        void Activate(Expedition game)
        {
            var route=game.Route;
            if(!route.Active && !route.Assisting)
            {
                if(!game.EngineOn) { game.HelmAction("Engine"); return; }
                if(NeedCoast(game)) { game.SetThrottle(.2f); return; }
            }
            game.HelmAction("Jump");
            Selected=false;
        }

        public void Release()
        {
            Free=Selected=centeredSelection=OverTag=OverWarp=hot=false;
            DestinationTag=WarpButton=default;
            DiscRadius=0;
        }

        public string Use(Expedition game,Mouse mouse,Keyboard keyboard)
        {
            var camera=game.eyes;
            bool option=keyboard!=null && keyboard.leftAltKey.isPressed && mouse!=null;
            bool dismiss=mouse==null || keyboard==null || keyboard.jKey.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame;
            if(dismiss) Selected=false;
            if(option || dismiss) centeredSelection=false;
            bool free=option || centeredSelection;
            bool changed=free!=Free;
            Free=free;
            var bounds=camera.pixelRect;
            if(!free || changed) cursor=bounds.center;
            else
            {
                cursor+=mouse.delta.ReadValue();
                cursor.x=Mathf.Clamp(cursor.x,bounds.xMin,bounds.xMax-1);
                cursor.y=Mathf.Clamp(cursor.y,bounds.yMin,bounds.yMax-1);
            }
            var ray=camera.ScreenPointToRay(cursor);
            if(!free) Selected=false;
            Project(game);
            bool click=!dismiss && mouse.leftButton.wasPressedThisFrame;
            OverWarp=free && WarpButton.Contains(cursor);
            bool planet=DiscRadius>0 && cursor.y>=bounds.yMin+bounds.height*GlassBottom &&
                (Marker-cursor).sqrMagnitude<DiscRadius*DiscRadius;
            // A deliberate click on the world under the reticle opens the same
            // menu as Option. A second click confirms. Dismissal never fires a
            // cockpit switch behind the pointer.
            OverTag=!OverWarp && (free && DestinationTag.Contains(cursor) || planet && (free || Available(game)));
            bool menu=OverTag || OverWarp || centeredSelection;
            var target=game.avionics.PointAt(camera.transform.position,ray.direction,
                click && !menu,mouse!=null && mouse.leftButton.isPressed && !changed && !menu);
            if(OverWarp) target=Command(game);
            else if(OverTag) target=game.Route.Returning ? game.Route.Origin : game.Route.Destination;
            if(click && (free || OverTag))
            {
                if(OverWarp) Activate(game);
                else Selected=OverTag && !Selected;
                Project(game);
            }
            centeredSelection=Selected && !option;
            Free=option || centeredSelection;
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
