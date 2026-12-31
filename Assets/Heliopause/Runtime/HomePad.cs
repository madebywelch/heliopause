using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // One fitting owns the shell. Only its id and state survive, never ten editable panels.
    internal static class Greenhouse
    {
        internal const byte Frame=0, Closed=1, Open=2;
        internal const float Height=3.25f;
        internal const int LoadKg=5000;
        internal static readonly Vector2 Footprint=new(3,6);
        internal static readonly (HomeKind kind,Vector3 at,Quaternion turn)[] Faces=
        {
            (HomeKind.Deck,new(0,.25f,-1.5f),Quaternion.identity),
            (HomeKind.Deck,new(0,.25f,1.5f),Quaternion.identity),
            (HomeKind.Roof,new(0,3.25f,-1.5f),Quaternion.identity),
            (HomeKind.Roof,new(0,3.25f,1.5f),Quaternion.identity),
            (HomeKind.Window,new(-1.5f,.25f,-1.5f),Quaternion.Euler(0,90,0)),
            (HomeKind.Window,new(-1.5f,.25f,1.5f),Quaternion.Euler(0,90,0)),
            (HomeKind.Window,new(1.5f,.25f,-1.5f),Quaternion.Euler(0,-90,0)),
            (HomeKind.Window,new(1.5f,.25f,1.5f),Quaternion.Euler(0,-90,0)),
            (HomeKind.Window,new(0,.25f,3),Quaternion.Euler(0,180,0)),
            (HomeKind.Door,new(0,.25f,-3),Quaternion.identity)
        };
        internal static readonly HomeCost Materials;
        static Greenhouse()
        {
            foreach(var face in Faces) Materials+=HomeCost.Of(face.kind);
        }

        // Home-local pose at the centre of the pad surface. Door on -Z.
        internal static bool Pickup(HomeSite site,ushort id,out Matrix4x4 pose)
        {
            pose=default;
            if(!site.Fittings.TryGetValue(id,out var f) || f.Kind!=HomeKind.Greenhouse || f.State==Frame) return false;
            pose=site.DrayPose(f);
            return true;
        }
        internal static Vector3 RoofCorner(Matrix4x4 pose,int index) =>
            pose.MultiplyPoint3x4(new Vector3((index&1)==0?-1.5f:1.5f,Height,(index&2)==0?-3:3));

        internal static bool InBerth(in HomeFitting house,in HomeFitting berth) =>
            HomeShape.Crossed(new(house.Position.x,house.Position.z),house.Yaw*HomeFitting.Turn,Footprint*.5f,
                new(berth.Position.x,berth.Position.z),berth.Yaw*HomeFitting.Turn,new(9,18));

        internal static bool AcrossCell(in HomeFitting house,Vector3 cell) =>
            HomeShape.Crossed(new(house.Position.x,house.Position.z),house.Yaw*HomeFitting.Turn,Footprint*.5f,
                new(cell.x,cell.z),0,Vector2.one*1.5f);

        internal static bool Across(in HomeFitting house,in HomeFitting pad) =>
            HomeShape.Crossed(new(house.Position.x,house.Position.z),house.Yaw*HomeFitting.Turn,Footprint*.5f-Vector2.one*.05f,
                new(pad.Position.x,pad.Position.z),pad.Yaw*HomeFitting.Turn,PadWork.Span(pad.State));
    }

    // A square of light on the ground, pulled from one corner, and the charger with
    // its robot. Both may stand where there is no house.
    internal sealed partial class HomeBuild
    {
        const float Whole6=PadWork.Half*2, Snap6=4.4f, Sight=26;
        bool stretching, spread;
        Vector2 first6;
        Vector3 cornerSeen;
        byte firstYaw;
        ushort edge;
        bool beganAtEdge;

        bool Paving => Kind==HomeKind.Pad && !Kit && moveSite==null;
        bool Roboting => Kind==HomeKind.Charger && !Kit;

        // The ground that the eye rests on, also a few steps further off than a hand would reach.
        bool Earth(Ray ray,out RaycastHit solid)
        {
            solid=default;
            return Physics.Raycast(ray,out solid,Sight,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && GroundBed.Terrain(solid.collider);
        }

        // The home that this belongs to, or a new one that begins here.
        HomeSite Yard(Vector3 at)
        {
            HomeSite best=null;
            float shortest=HomeLedger.Hose;
            foreach(var v in Field.Near)
            {
                if(!v.Awake || !v.Root || !Field.MayBuild(game.FreightPeer,v.Site.Owner)) continue;
                float d=v.Site.Span(v.Root.InverseTransformPoint(at));
                if(d<shortest) (shortest,best)=(d,v.Site);
            }
            if(best!=null) return best;
            var offset=game.Rotation*at;
            draft??=new HomeSite();
            draft.Id=0;
            draft.Owner=game.FreightPeer;
            draft.Anchor.World=OceanWorld.World;
            draft.Anchor.East=game.Latitude*OceanWorld.Radius+offset.x;
            draft.Anchor.North=Math.IEEERemainder(game.SurfaceAngle*OceanWorld.Radius+offset.z,2*Math.PI*OceanWorld.Radius);
            draft.Anchor.Heading=Repeat(heading,360);
            draft.Anchor.Level=game.Local.Position.y+offset.y;
            return draft;
        }

        float Facing(HomeSite home)
        {
            var way=game.Rotation*game.eyes.transform.forward;
            float look=Atan2(way.x,way.z)*Rad2Deg-home.Anchor.Heading;
            return Repeat(Round((look+turn)/HomeFitting.Turn)*HomeFitting.Turn,360);
        }

        // A full drag can find a neighbour even when it started at the far corner.
        // Keep the hand's original corner and heading so leaving the edge is reversible.
        void PadCentre(Vector2 middle,float yaw)
        {
            spot=new HomeFitting { Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            spot.Set(new Vector3(middle.x,cornerSeen.y,middle.y),yaw);
            site.Plan(spot.Position,out double e,out double n);
            if(Field.Ground(site.Anchor.World,e,n,out float level))
                spot.Y=(short)RoundToInt((level-site.Anchor.Level)/HomeFitting.Step);
        }

        void AimPad(Hands k,Ray ray)
        {
            choices.Clear();
            joining=already=hinders=onDeck=false;
            if(stretching && site!=null)
            {
                // Let go of the exact square last shown, even if the mouse moved on release.
                if(!k.Held(Act.Place)) return;
                Field.Locate(site,out var at,out var facing);
                var back=Quaternion.Inverse(facing);
                Vector3 from=back*(ray.origin-at), way=back*ray.direction;
                if(way.y>-.02f) way.y=-.02f;
                var p=from+way*Max(0,(cornerSeen.y-from.y)/way.y);
                if(Earth(ray,out var ground) || ground.collider && RobotYard.Floors.Contains(ground.collider))
                    p=back*(ground.point-at);
                if(beganAtEdge)
                {
                    var local=Quaternion.Inverse(spot.Rotation)*(p-spot.Position);
                    if(Max(Abs(local.x),Abs(local.z))<=PadWork.Half+PadWork.Plate) return;
                    beganAtEdge=false;
                }
                float yaw=firstYaw*HomeFitting.Turn;
                var pull=PadWork.Turned(new Vector2(p.x,p.z)-first6,-yaw);
                float side=Clamp(Max(Abs(pull.x),Abs(pull.y)),.3f,Whole6);
                bool full=side>=Snap6;
                if(full && !spread) game.SwitchSound(true);
                spread=full;
                if(full) side=Whole6;
                var span=new Vector2(pull.x<0?-side:side,pull.y<0?-side:side);
                var middle=first6+PadWork.Turned(span/2,yaw);
                edge=0;
                if(full && site.PadEdge(middle,false,out var next))
                {
                    edge=next.Id;
                    middle=new(next.Position.x,next.Position.z);
                    yaw=next.Yaw*HomeFitting.Turn;
                }
                PadCentre(middle,yaw);
                pulledTo=first6+PadWork.Turned(span,yaw);
                set=true;
                return;
            }
            set=spread=false;
            edge=0;
            bool earth=Earth(ray,out var solid);
            if(earth) site=Yard(solid.point);
            else if(survey==null && solid.collider && RobotYard.Floors.Contains(solid.collider) &&
                Field.Struck(solid,out var view,out _,out var id) && view.Site.Pads.TryGetValue(id,out var pad) &&
                pad.Full && pad.Shape==0 && Field.MayBuild(game.FreightPeer,view.Site.Owner)) site=view.Site;
            else return;
            Field.Locate(site,out var origin,out var axes);
            cornerSeen=Quaternion.Inverse(axes)*(solid.point-origin);
            first6=new Vector2(cornerSeen.x,cornerSeen.z);
            spot=new HomeFitting { Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            spot.Set(cornerSeen,Facing(site));
            firstYaw=spot.Yaw;
            if(survey==null)
            {
                if(site.PadEdge(first6,true,out var next))
                {
                    edge=next.Id;
                    PadCentre(new(next.Position.x,next.Position.z),next.Yaw*HomeFitting.Turn);
                }
                else if(!earth) return;
            }
            key=0;
            set=true;
        }
        Vector2 pulledTo;

        void AimGroundFitting(bool hit,RaycastHit solid)
        {
            choices.Clear();
            joining=already=hinders=onDeck=set=false;
            if(!hit || solid.distance>Reach+2) return;
            HomeSite home;
            HomeFitting section=default;
            if(Kind!=HomeKind.Greenhouse && GroundBed.Terrain(solid.collider)) home=moveSite??Yard(solid.point);
            else if(Kind is HomeKind.DrayOutline or HomeKind.Greenhouse && RobotYard.Floors.Contains(solid.collider) &&
                Field.Struck(solid,out var view,out _,out var id) && (moveSite==null || moveSite==view.Site) &&
                view.Site.Pads.TryGetValue(id,out var pad) && pad.Full && !pad.Grading &&
                view.Site.Fittings.TryGetValue(id,out section)) home=view.Site;
            else return;
            Field.Locate(home,out var at,out var facing);
            var p=Quaternion.Inverse(facing)*(solid.point-at);
            // The bays look at him who sets them down.
            spot=new HomeFitting { Kind=Kind, Mount=HomeMount.Ground, Id=moveSite!=null?moveFitting:(ushort)0 };
            // One that is moved keeps the robots it has.
            if(Roboting) spot.State=moveSite!=null && home.Fittings.TryGetValue(moveFitting,out var old)?old.State:HomeFitting.OneBay;
            float yaw=Facing(home)+180;
            if(section.Kind==HomeKind.Pad)
            {
                float axis=section.Yaw*HomeFitting.Turn;
                int quarters=RoundToInt((yaw-axis)/90);
                yaw=axis+quarters*90;
                bool house=Kind==HomeKind.Greenhouse;
                if(house) yaw-=180;
                var axes=Quaternion.Euler(0,yaw,0);
                var local=Quaternion.Inverse(axes)*(p-section.Position);
                var half=PadWork.Span(section.State);
                if(quarters%2!=0) half=new(half.y,half.x);
                // A greenhouse spans one cell across and two along. Its centre is
                // halfway between seams across the width, on a seam along its length.
                local.x=house?(half.x<3?0:local.x<0?-1.5f:1.5f):Round((local.x+half.x)/3)*3-half.x;
                local.z=Round((local.z+half.y)/3)*3-half.y;
                p=section.Position+axes*local;
            }
            spot.Set(p,yaw);
            if(Kind is HomeKind.DrayOutline or HomeKind.Greenhouse && home.DrayDeck(spot,out var deck,out _)) spot.Set(deck,yaw);
            (site,key)=(home,0);
            set=true;
        }

        // Down on the corner, pull, and let go when the square is whole.
        void PressPad(Hands k)
        {
            if(!k.Held(Act.Place))
            {
                if(!stretching) return;
                stretching=false;
                if(!spread) { game.CrewNotice("Pull the light out to 6 x 6 m, then let go"); site=null; set=Aimed=false; return; }
                if(Busy) return;
                if(Why!=HomeRefusal.None) { Refuse(Why); site=null; set=Aimed=false; return; }
                int crates=site==draft?Ledger.Stock(game.FreightPeer)/Items.KitKg:Stock/Items.KitKg;
                bool robots=Served(site,spot,out _,out _);
                var edit=Edit();
                RememberSet(site,spot);
                if(Send(edit)==HomeRefusal.None)
                {
                    if(!robots) game.CrewNotice("Set a robot down within 60 m, then it begins");
                    else if(!game.Creative && crates<PadWork.Plates) game.CrewNotice($"{Max(0,crates)} of {PadWork.Plates} crates are here. Work starts with what there is");
                }
                if(site==draft) draft=null;
                site=null;
                set=Aimed=spread=false;
                asked=0;
                return;
            }
            if(k.Down(Act.Place) && !stretching && Aimed && !spent && !Wheel.Open)
            {
                stretching=true;
                spread=beganAtEdge=edge!=0;
                pulledTo=first6;
            }
        }

        // A charger near enough to come for this pad, how far that is, and how many robots it has.
        static bool Served(HomeSite home,in HomeFitting pad,out float way,out int robots)
        {
            way=float.PositiveInfinity;
            robots=0;
            foreach(var f in home.Fittings.Values)
                if(f.Kind==HomeKind.Charger && (f.Position-pad.Position).magnitude is var d && d<way) (way,robots)=(d,f.Solo?1:RobotCrew.Many);
            return way<=HomeLedger.Hose;
        }

        static bool Pads(HomeField.View view,ushort fixture) => fixture!=0 && view.Site.Fittings.TryGetValue(fixture,out var f) && f.Kind==HomeKind.Pad;

        void DrawPad()
        {
            bool no=Why!=HomeRefusal.None;
            if(edge!=0 && site.Fittings.TryGetValue(edge,out var anchor) && site.Pads.TryGetValue(edge,out var pad))
            {
                var centre=new Vector2(spot.Position.x,spot.Position.z);
                var half=PadWork.Turned(Vector2.one*PadWork.Half,spot.Yaw*HomeFitting.Turn);
                Field.Pull(site,centre-half,centre+half,spot.Yaw*HomeFitting.Turn,no,anchor,pad);
                return;
            }
            if(stretching) { Field.Pull(site,first6,pulledTo,spot.Yaw*HomeFitting.Turn,no && spread); return; }
            // Only the corner that it would begin at, turned towards where the look goes on.
            float yaw=spot.Yaw*HomeFitting.Turn;
            Field.Pull(site,first6,first6+PadWork.Turned(Vector2.one*.8f,yaw),yaw,false);
        }

        void DrawCharger(in Matrix4x4 frame,bool no)
        {
            for(int i=0;i<(spot.Solo?1:RobotCrew.Many);i++)
            {
                var at=RobotPlan.Bay(spot,i);
                Field.Preview(HomeParts.Part.Robot,frame*Matrix4x4.TRS(new Vector3(at.x,spot.Position.y,at.y),spot.Rotation,Vector3.one),no);
            }
        }

        // How long the nearest charger takes, for the glass of the tool.
        internal string Minutes => Aimed && site!=null && Served(site,spot,out float way,out int robots)?$"  {Max(1,RoundToInt(RobotPlan.Minutes(null,way,robots)))} min":"";

        // Both lines on the card for pads and chargers. Null leaves them as they are.
        string CardOf(HomeFitting f) => game.Creative?(Paving?"Pad 6 x 6 m":"One robot and its charger"):Paving?$"Pad 6 x 6 m    {PadWork.Plates} crates{(Aimed && site!=null && Served(site,f,out float way,out int robots)?$"    about {Max(1,RoundToInt(RobotPlan.Minutes(null,way,robots)))} min":"")}":
            $"One robot and its charger    {HomeCost.Of(HomeKind.Charger).Words}";
        string NoteOf()
        {
            if(!Aimed) return Paving?"Aim at open ground to draw a pad":"Aim at the ground near a frame or pad";
            if(Paving)
            {
                if(edge!=0 && !stretching) return Why==HomeRefusal.None?"Click to join this edge, or aim away to draw freely":HomeLedger.Explain(Why);
                if(!stretching) return Served(site,spot,out _,out _)?"Hold and pull the square out from this corner":"Hold and pull the square out. Robots come from a charger within 60 m";
                if(!spread) return "Pull it out to 6 x 6 m";
                if(Why==HomeRefusal.Steep) return "The ground is too uneven here";
                if(Why!=HomeRefusal.None) return HomeLedger.Explain(Why);
                int crates=Stock/Items.KitKg;
                return !game.Creative && crates<PadWork.Plates?$"{crates} of {PadWork.Plates} crates are here. Work can start anyway":Served(site,spot,out _,out _)?"Let go, and work begins":"No robot here yet. Let go to leave the outline";
            }
            if(Why==HomeRefusal.Stock) return StockShort;
            if(Why==HomeRefusal.Far) return "More than 60 m from your home";
            if(Why==HomeRefusal.Steep) return "Needs a level place";
            if(Why!=HomeRefusal.None) return HomeLedger.Explain(Why);
            return $"Set within {HomeLedger.Hose} m of your ship or powered home. Then aim at a frame or draw a pad";
        }
    }
}
