using UnityEngine;

namespace Heliopause
{
    // Aboard, the country outside shows only through the glazing, the side
    // hatch and the stern. Project every opening, clipped by the doorways in
    // front of it, and keep the one rectangle of the view that holds them all.
    // The answer is local to this camera and never changes what exists.
    public static class Sightlines
    {
        // Layers the eyes can skip while the room images still see them. The sea
        // casts no shadow, so it can go whenever no opening shows it.
        public const int Landscape=6, Sea=7;
        const float Near=.02f, Reveal=.12f;
        // Look/InsideViews clears this to price the view without the culling.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        internal static bool Culling=true;

        public readonly struct Openings
        {
            public readonly ShipAir.Layout Air;
            public readonly bool Hatch, Bay;
            public Openings(ShipAir.Layout air,bool hatch,bool bay) =>
                (Air,Hatch,Bay)=(air,hatch,bay);
        }

        // Tangents to the left, bottom, right and top of the camera axis.
        public readonly struct Window
        {
            public readonly Vector2 Low, High;
            public bool Empty => !(High.x>Low.x && High.y>Low.y);
            public Window(Vector2 low,Vector2 high) => (Low,High)=(low,high);
            internal static Window Closed => new(Vector2.positiveInfinity,Vector2.negativeInfinity);
            internal Window With(Window other) => other.Empty ? this : Empty ? other :
                new(Vector2.Min(Low,other.Low),Vector2.Max(High,other.High));
        }

        readonly struct Eye
        {
            readonly Vector3 at;
            readonly Quaternion turn;
            internal Eye(Vector3 position,Quaternion rotation) => (at,turn)=(position,Quaternion.Inverse(rotation));

            internal Window Through(Window window,Vector3 centre,Vector3 right,Vector3 up)
            {
                if(window.Empty) return window;
                right+=right.normalized*Reveal;
                up+=up.normalized*Reveal;
                var offset=at-centre;
                // An eye standing in the opening sees past every edge of it.
                if(Mathf.Abs(Vector3.Dot(offset,Vector3.Cross(right,up).normalized))<.35f &&
                    Mathf.Abs(Vector3.Dot(offset,right))<right.sqrMagnitude &&
                    Mathf.Abs(Vector3.Dot(offset,up))<up.sqrMagnitude) return window;
                Vector2 low=Vector2.positiveInfinity, high=Vector2.negativeInfinity;
                var from=turn*(centre-right+up-at);
                for(int i=0;i<4;i++)
                {
                    var to=turn*(centre+(i<2?right:-right)+(i is 0 or 3?up:-up)-at);
                    if(from.z>=Near!=to.z>=Near) Extend(Vector3.Lerp(from,to,(Near-from.z)/(to.z-from.z)),ref low,ref high);
                    if(to.z>=Near) Extend(to,ref low,ref high);
                    from=to;
                }
                return new(Vector2.Max(low,window.Low),Vector2.Min(high,window.High));

                static void Extend(Vector3 p,ref Vector2 low,ref Vector2 high)
                {
                    var q=new Vector2(p.x/p.z,p.y/p.z);
                    low=Vector2.Min(low,q);
                    high=Vector2.Max(high,q);
                }
            }
        }

        public static Window Full(float fov,float aspect)
        {
            float y=Mathf.Tan(fov*.5f*Mathf.Deg2Rad);
            var edge=new Vector2(y*aspect,y);
            return new(-edge,edge);
        }

        // Inside a whole Kestrel hull. A hole can show anything, and the openings of
        // a hull with a plan are not listed here yet, so aboard one all of it is drawn.
        static bool Aboard(Expedition game,Vector3 at) => Culling && game.Model && game.ObservedHull.Plan==null && !game.AtTitle && !game.Exterior &&
            !game.Lost && game.damage.Leaks.Count==0 && !(game.Outside && game.Seat==Expedition.Station.Walking) &&
            // The walk volume is tested at the feet. Seated eyes ride lower.
            !game.ObservedHull.Walls.Outside(new(at.x,Mathf.Clamp(at.y-1.62f,0,2),at.z));

        static Openings Doors(Expedition game) => new(game.ObservedHull.Air,
            game.SideHatchOpen,game.Bay.Door.Progress>0);

        // The part of the game camera that can hold the landscape.
        internal static Window Of(Expedition game,Camera camera)
        {
            var view=Full(camera.fieldOfView,camera.aspect);
            var at=camera.transform.position;
            return !Aboard(game,at) ? view : Look(at,camera.transform.rotation,view,Doors(game));
        }

        // The tube can meet daylight only in squares opened by GroundLedger.Vent.
        // Keep the whole forest if even one of those surface bounds clips the view,
        // including accidental openings on a steep bank. Edits invalidate the bounds.
        internal static bool BelowRock(Camera camera,Quaternion rotation,double east,float height,double north,Plane[] planes)
        {
            var world=GroundLedger.Current;
            if(world==null || !DugGround.Laid) return false;
            const int side=OceanWorld.Spacing;
            foreach(var cave in world.tubes)
            {
                ref var tube=ref cave.tube;
                var p=tube.Local(east,height,north);
                if(tube.Smooth(p)>=0) continue;
                if(GroundLedger.Cover(east,height,north)<1) return false;
                double left=tube.x+tube.low.x-side, right=tube.x+tube.high.x+side;
                double back=tube.z+tube.low.z-side, front=tube.z+tube.high.z+side;
                if(ImpactField.Intersects(left,back,right,front)) return false;
                // A stroke keeps its bounds, so only new ones need a look.
                ref var clear=ref world.clear;
                if(clear.cave!=cave) clear=(cave,0);
                for(int id=clear.strokes;id<world.ops.Count;id++)
                {
                    var op=world.ops[id];
                    if(op.x+op.high.x>=left && op.x+op.low.x<=right &&
                       op.z+op.high.z>=back && op.z+op.low.z<=front) return false;
                }
                clear.strokes=world.log.Count;

                // Work in metres from the eye with the local ground axes.
                var local=Matrix4x4.TRS(camera.transform.position,Quaternion.Inverse(rotation),Vector3.one);
                GeometryUtility.CalculateFrustumPlanes(camera.projectionMatrix*camera.worldToCameraMatrix*local,planes);
                foreach(var square in cave.squares)
                {
                    if(!world.open.Contains((square.x,square.z))) continue;
                    var centre=new Vector3((float)(square.x*(double)side-east)+side*.5f,
                        (square.low+square.high)*.5f-height,(float)(square.z*(double)side-north)+side*.5f);
                    var bounds=new Bounds(centre,new Vector3(side,square.high-square.low,side));
                    bounds.Expand(2*LavaTube.Rough);
                    if(GeometryUtility.TestPlanesAABB(planes,bounds)) return false;
                }
                return true;
            }
            return false;
        }

        // A tree behind the viewer still shades the deck ahead. Only a room
        // that no window lights can do without what stands outside.
        public static bool Daylit(ShipAir.Room room,Openings doors) => room!=ShipAir.Room.Engineering || doors.Bay;

        internal static bool Shaded(Expedition game,Camera camera)
        {
            var at=camera.transform.position;
            return !Aboard(game,at) || game.weather.daylight.intensity>.01f &&
                Daylit(game.ObservedHull.Air.At(at),Doors(game));
        }

        internal static void Mask(Expedition game,Camera camera)
        {
            // The light meter's check blanks the whole view.
            if(camera.cullingMask==0 || game.CraneSeen) return;
            int mask=camera.cullingMask | Outdoors;
            if(Of(game,camera).Empty) mask&=Shaded(game,camera) ? ~(1<<Sea) : ~Outdoors;
            camera.cullingMask=mask;
        }

        internal const int Outdoors=1<<Landscape | 1<<Sea;

        // Culling volume for a view that keeps the camera's up. Shadows still
        // fall into it from plants anywhere in the whole view.
        public static FloraField.PlantView Narrow(Quaternion facing,Window window,Window view)
        {
            var whole=new FloraField.PlantView(facing,view.High);
            if(window.Empty) return whole.Casters();
            var middle=(window.Low+window.High)*.5f;
            var turn=Quaternion.LookRotation(new(middle.x,middle.y,1));
            Vector2 reach=default;
            for(int i=0;i<4;i++)
            {
                var corner=Quaternion.Inverse(turn)*new Vector3(i%2==0?window.Low.x:window.High.x,i<2?window.Low.y:window.High.y,1);
                reach=Vector2.Max(reach,new(Mathf.Abs(corner.x/corner.z),Mathf.Abs(corner.y/corner.z)));
            }
            return whole.Through(facing*turn,reach);
        }

        public static Window Look(Vector3 position,Quaternion rotation,Window view,Openings doors)
        {
            var eye=new Eye(position,rotation);
            var room=doors.Air.At(position);
            Window Cabin(Window w)
            {
                if(w.Empty) return w;
                var seen=doors.Hatch ? eye.Through(w,new(KestrelWalk.Seal,1.03f,KestrelWalk.Entrance),Vector3.forward*.78f,Vector3.up*1.10f)
                    : eye.Through(w,new(KestrelWalk.Seal,1.485f,KestrelWalk.Entrance),Vector3.forward*.36f,Vector3.up*.30f);
                foreach(var pane in KestrelHull.Glass)
                    seen=seen.With(eye.Through(w,pane.center,pane.rotation*Vector3.right*(.5f*pane.size.x),pane.rotation*Vector3.up*(.5f*pane.size.y)));
                return seen;
            }
            // The leaves carry portholes, so a closed door still shows a little.
            Window Bay(Window w) => eye.Through(w,new(0,doors.Bay?1.03f:1.59f,EngineeringDoor.PlaneFor(true)),
                Vector3.right*(doors.Bay?.82f:.70f),Vector3.up*(doors.Bay?1.03f:.24f));
            return Cabin(room==ShipAir.Room.Engineering ? Bay(view) : view);
        }
    }
}
