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

        static readonly Rect spotCard=new(910,219,354,362);
        static readonly Rect spotAction=new(930,457,314,46);
        static readonly Rect spotName=new(930,515,152,44),spotClear=new(1092,515,152,44);

        bool SpotTarget(Expedition game) => FollowingSpot && game.Route.DestinationSet && game.Route.TargetWorld==spotWorld;

        bool SpotInput(Expedition game,bool click,bool right)
        {
            if(!SpotVisible || !spotCard.Contains(pointer) || !click && !right) return false;
            if(!click) return true;
            if(spotClear.Contains(pointer))
            {
                if(AtHelm(game) && SpotTarget(game))
                {
                    if(!CanDrop(game)) return true;
                    DropCourse(game);
                }
                ForgetSpot();
                game.SwitchSound(false);
            }
            else if(spotName.Contains(pointer))
            {
                int world=spotWorld;
                var place=spot;
                if(place.Kind!=PlaceKind.Home) place.Name="";
                bool fresh=Occupied(world,place)<0;
                int index=AddPlace(world,place);
                if(index<0) Say($"{OceanWorld.Name(world)} already holds {SurfacePinLimit} places.");
                else Name(game,world,index,fresh,true);
            }
            else if(spotAction.Contains(pointer))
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
            if(plot.ProjectSurface(spot.Latitude,spot.Longitude,out var p))
            {
                if(SpotVisible && p.x+28<spotCard.x && p.y>spotCard.y && p.y<spotCard.yMax)
                    Fill(new Rect(p.x+20,p.y,spotCard.x-p.x-20,1),gold);
                Ring(p,gold);
                if(spot.Kind!=PlaceKind.Home)
                {
                    Fill(new Rect(p.x-4,p.y-4,8,8),panel);
                    Fill(new Rect(p.x-2,p.y-2,4,4),gold);
                }
            }
            if(!SpotVisible) return;
            Instruments.WindowFrame(spotCard);
            void Line(float y,string text,int size,Color ink,bool bold=false) =>
                Text(new Rect(930,y,314,29),text,size,ink,bold:bold);
            Line(236,Fit(spot.Name,310,22,true),22,paper,true);
            Line(267,OceanWorld.Name(spotWorld)+"    /    "+Coordinates(spot.Latitude,spot.Longitude),15,muted);
            Fill(new Rect(930,304,314,1),rule);
            var day=WorldClimate.DayAt(spotWorld,spot.Latitude,spot.Longitude,0,BinarySystem.Time);
            Line(314,day.Sunlit?"Day":"Night",18,aqua,true);
            var (next,seconds)=day.Sunlit?("Sunset",day.Sunset):("Sunrise",day.Sunrise);
            long minutes=(long)Math.Ceiling(seconds/60);
            Text(new Rect(1000,314,244,29),$"{next} in {minutes/60} h {minutes%60} min",15,paper,TextAnchor.MiddleRight);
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
                Line(357,near?"Fly directly to the marker.":"Follow the surface marker.",16,paper);
                Line(383,near?"Inside direct flight range.":"Set course from orbit.",15,muted);
            }
            else
            {
                Line(357,"Arrive in orbit short of the spot.",16,paper);
                Line(383,"Fly down from there.",16,muted);
            }
            Line(419,Fit(hint,314,15,false),15,gold);
            Button(spotAction,action,enabled,true);
            Button(spotName,spot.Kind==PlaceKind.Home?"Name home":"Name place");
            Button(spotClear,helm && target?"Drop course":FollowingSpot?"Stop following":"Clear spot",
                !helm || !target || CanDrop(game));
        }
    }
}
