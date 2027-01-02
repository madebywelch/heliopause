using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class StarMap
    {
        // One unsaved spot across all worlds. The helm previews bare ground
        // before committing a course. Saved guidance stays underneath it.
        int spotWorld=-1;
        Landmark spot;
        bool airborne;
        internal bool SpotVisible => spotWorld>=0 && spotWorld==FocusedWorld && Inspecting;
        bool FollowingSpot => spotWorld>=0 && temporary[spotWorld] is Landmark mark && SameAnchor(mark,spot);

        void ForgetSpot()
        {
            if(FollowingSpot) temporary[spotWorld]=null;
            spotWorld=-1;
        }

        void ChooseSpot(Expedition game,int world,Landmark place)
        {
            if(spotWorld==world && SameAnchor(spot,place)) return;
            ForgetSpot();
            SelectedWorld=spotWorld=world;
            spot=place;
            airborne=!game.Moored(out _,out _,out _);
            if(!AtHelm(game) || place.Kind==PlaceKind.Home) temporary[world]=place;
            game.SwitchSound(true);
        }

        void CheckSpotLanding(Expedition game)
        {
            if(spotWorld<0 || Naming || spot.Kind==PlaceKind.Home) return;
            if(!game.Moored(out int world,out double lat,out double lon)) { airborne=true; return; }
            if(airborne && world==spotWorld && world==OceanWorld.World &&
                Expedition.Course(game,lat,lon,spot.Latitude,spot.Longitude).magnitude<=CourierManifest.Reach)
                ForgetSpot();
            airborne=false;
        }

        // Use the current projection for drawing, pointer hits and controller targets.
        Rect spotCard
        {
            get
            {
                const float width=354,height=362,gap=54,inset=16;
                var area=plot.Area;
                float right=area.xMax-inset-width;
                if(!plot.ProjectSurface(spot.Latitude,spot.Longitude,out var p))
                    return new Rect(right,area.center.y-height/2,width,height);

                float left=placesOpen?Board.xMax+inset:area.xMin+inset;
                float x=p.x+gap<=right?Mathf.Max(left,p.x+gap):p.x-gap-width;
                float y=Mathf.Clamp(p.y-height/2,area.yMin+inset,area.yMax-inset-height);
                return new Rect(x,y,width,height);
            }
        }
        internal Rect VisibleSpotCard => SpotVisible ? spotCard : default;

        static Rect SpotAction(Rect box)=>new(box.x+20,box.y+238,314,46);
        static Rect SpotName(Rect box)=>new(box.x+20,box.y+296,152,44);
        static Rect SpotClear(Rect box)=>new(box.x+182,box.y+296,152,44);

        bool SpotTarget(Expedition game) => FollowingSpot && game.Route.DestinationSet && game.Route.TargetWorld==spotWorld;

        bool SpotInput(Expedition game,bool click,bool right)
        {
            if(!SpotVisible || !click && !right) return false;
            var frame=spotCard;
            if(!frame.Contains(pointer)) return false;
            if(!click) return true;
            if(SpotClear(frame).Contains(pointer))
            {
                if(AtHelm(game) && SpotTarget(game))
                {
                    if(!CanDrop(game)) return true;
                    DropCourse(game);
                }
                ForgetSpot();
                game.SwitchSound(false);
            }
            else if(SpotName(frame).Contains(pointer))
            {
                int world=spotWorld;
                var place=spot;
                if(place.Kind!=PlaceKind.Home) place.Name="";
                bool fresh=Occupied(world,place)<0;
                int index=AddPlace(world,place);
                if(index<0) Say($"{OceanWorld.Name(world)} already holds {SurfacePinLimit} places.");
                else Name(game,world,index,fresh,true);
            }
            else if(SpotAction(frame).Contains(pointer))
            {
                if(!AtHelm(game)) temporary[spotWorld]=spot;
                else if(SpotTarget(game))
                {
                    if(CanJump(game)) CommandWarp(game);
                }
                else if(!game.Route.Active && !game.Route.Assisting)
                {
                    temporary[spotWorld]=spot;
                    if(CanSet(game)) SetWaypoint(game);
                    else game.SwitchSound(true);
                }
            }
            return true;
        }

        void DrawSpot(Expedition game)
        {
            var frame=SpotVisible?spotCard:default;
            if(plot.ProjectSurface(spot.Latitude,spot.Longitude,out var p))
            {
                if(SpotVisible)
                {
                    bool right=frame.x>p.x;
                    float edge=right?frame.x:frame.xMax;
                    float y=Mathf.Clamp(p.y,frame.y+16,frame.yMax-16);
                    Fill(new Rect(right?p.x+20:edge,p.y,Mathf.Abs(edge-p.x)-20,1),gold);
                    if(y!=p.y) Fill(new Rect(edge,Mathf.Min(y,p.y),1,Mathf.Abs(y-p.y)),gold);
                }
                Ring(p,gold);
                if(spot.Kind!=PlaceKind.Home)
                {
                    Fill(new Rect(p.x-4,p.y-4,8,8),panel);
                    Fill(new Rect(p.x-2,p.y-2,4,4),gold);
                }
            }
            if(!SpotVisible) return;
            Instruments.WindowFrame(frame);
            void Line(float y,string text,int size,Color ink,bool bold=false) =>
                Text(new Rect(frame.x+20,frame.y+y,314,29),text,size,ink,bold:bold);
            Line(17,Fit(spot.Name,310,22,true),22,paper,true);
            Line(48,OceanWorld.Name(spotWorld)+"    /    "+Coordinates(spot.Latitude,spot.Longitude),15,muted);
            Fill(new Rect(frame.x+20,frame.y+85,314,1),rule);
            var day=WorldClimate.DayAt(spotWorld,spot.Latitude,spot.Longitude,0,BinarySystem.Time);
            Line(95,day.Sunlit?"Day":"Night",18,aqua,true);
            var (next,seconds)=day.Sunlit?("Sunset",day.Sunset):("Sunrise",day.Sunrise);
            long minutes=(long)Math.Ceiling(seconds/60);
            Text(new Rect(frame.x+90,frame.y+95,244,29),$"{next} in {minutes/60} h {minutes%60} min",15,paper,TextAnchor.MiddleRight);
            bool helm=AtHelm(game),target=SpotTarget(game);
            bool busy=game.Route.Active || game.Route.Assisting;
            bool local=spotWorld==OceanWorld.World && !game.Route.InTransitSpace;
            bool low=local && (!game.InOrbit || game.Path.Altitude<Squall.TopFor(spotWorld));
            bool near=local && !low && !busy && !target && !game.Route.CanHop(game.Path,spot);
            string action=target?game.pointer.Command(game):"Set course";
            bool enabled=target?CanJump(game):!busy;
            string hint="Confirm warp at the helm.";
            if(!helm || near || low)
            {
                action=FollowingSpot?"Following":"Follow";
                enabled=!FollowingSpot;
                if(local) hint=Range(Away(game,spot.Latitude,spot.Longitude))+" away";
            }
            else if(target) hint=game.Manifest.Unsecured?"A case is still in hand":game.damage.Integrity<=0?"Drive locked":game.pointer.Hint(game,true);
            else if(busy) hint=game.pointer.Hint(game,true);
            if(near || low)
            {
                Line(138,near?"Fly directly to the marker.":"Follow the surface marker.",16,paper);
                Line(164,near?"Inside direct flight range.":"Set course from orbit.",15,muted);
            }
            else
            {
                Line(138,"Arrive in orbit short of the spot.",16,paper);
                Line(164,"Fly down from there.",16,muted);
            }
            Line(200,Fit(hint,314,15,false),15,gold);
            Button(SpotAction(frame),action,enabled,true);
            Button(SpotName(frame),spot.Kind==PlaceKind.Home?"Name home":"Name place");
            Button(SpotClear(frame),helm && target?"Drop course":FollowingSpot?"Stop following":"Clear spot",
                !helm || !target || CanDrop(game));
        }
    }
}
