using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // A square of light on the ground, pulled from one corner, and the charger with
    // its two robots. Both may stand where there is no house.
    internal sealed partial class HomeBuild
    {
        const float Whole6=PadWork.Half*2, Snap6=4.4f, Sight=26;
        bool stretching, spread;
        Vector2 first6;
        Vector3 cornerSeen;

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

        void AimPad(Hands k,Ray ray)
        {
            choices.Clear();
            joining=already=hinders=onDeck=false;
            if(stretching && site!=null)
            {
                // The plane of the first corner takes over where the look leaves the ground.
                Field.Locate(site,out var at,out var facing);
                var back=Quaternion.Inverse(facing);
                Vector3 from=back*(ray.origin-at), way=back*ray.direction;
                if(way.y>-.02f) way.y=-.02f;
                var p=from+way*Max(0,(cornerSeen.y-from.y)/way.y);
                if(Earth(ray,out var ground)) p=back*(ground.point-at);
                float yaw=spot.Yaw*HomeFitting.Turn;
                var pull=PadWork.Turned(new Vector2(p.x,p.z)-first6,-yaw);
                float side=Clamp(Max(Abs(pull.x),Abs(pull.y)),.3f,Whole6);
                bool full=side>=Snap6;
                if(full && !spread) game.SwitchSound(true);
                spread=full;
                if(full) side=Whole6;
                var span=new Vector2(pull.x<0?-side:side,pull.y<0?-side:side);
                var middle=first6+PadWork.Turned(span/2,yaw);
                site.Plan(new Vector3(middle.x,0,middle.y),out double e,out double n);
                float y=Field.Ground(site.Anchor.World,e,n,out float level)?level-site.Anchor.Level:cornerSeen.y;
                byte turned=spot.Yaw;
                spot=new HomeFitting { Kind=HomeKind.Pad, Mount=HomeMount.Ground, Yaw=turned };
                spot.Set(new Vector3(middle.x,y,middle.y),yaw);
                pulledTo=first6+PadWork.Turned(span,yaw);
                set=true;
                return;
            }
            set=spread=false;
            if(!Earth(ray,out var solid)) return;
            site=Yard(solid.point);
            Field.Locate(site,out var origin,out var axes);
            cornerSeen=Quaternion.Inverse(axes)*(solid.point-origin);
            first6=new Vector2(cornerSeen.x,cornerSeen.z);
            spot=new HomeFitting { Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            spot.Set(cornerSeen,Facing(site));
            key=0;
            set=true;
        }
        Vector2 pulledTo;

        void AimCharger(Ray ray,bool hit,RaycastHit solid)
        {
            choices.Clear();
            joining=already=hinders=onDeck=set=false;
            if(!hit || solid.distance>Reach+2 || !GroundBed.Terrain(solid.collider)) return;
            var home=moveSite??Yard(solid.point);
            Field.Locate(home,out var at,out var facing);
            var p=Quaternion.Inverse(facing)*(solid.point-at);
            // The bays look at him who sets them down.
            spot=new HomeFitting { Kind=HomeKind.Charger, Mount=HomeMount.Ground, Id=moveSite!=null?moveFitting:(ushort)0 };
            spot.Set(p,Facing(home)+180);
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
                bool robots=Served(site,spot,out _);
                var edit=Edit();
                RememberSet(site,spot);
                if(Send(edit)==HomeRefusal.None)
                {
                    if(!robots) game.CrewNotice("Set the robots down within 60 m, then they begin");
                    else if(crates<PadWork.Plates) game.CrewNotice($"{Max(0,crates)} of {PadWork.Plates} crates are here. The robots start with what there is");
                }
                if(site==draft) draft=null;
                site=null;
                set=Aimed=spread=false;
                asked=0;
                return;
            }
            if(k.Down(Act.Place) && !stretching && Aimed && !spent && !Wheel.Open) { stretching=true; spread=false; }
        }

        // A charger near enough to come for this pad, and how far that is.
        static bool Served(HomeSite home,in HomeFitting pad,out float way)
        {
            way=float.PositiveInfinity;
            foreach(var f in home.Fittings.Values) if(f.Kind==HomeKind.Charger) way=Min(way,(f.Position-pad.Position).magnitude);
            return way<=HomeLedger.Hose;
        }

        static bool Pads(HomeField.View view,ushort fixture) => fixture!=0 && view.Site.Fittings.TryGetValue(fixture,out var f) && f.Kind==HomeKind.Pad;

        void DrawPad()
        {
            bool no=Why!=HomeRefusal.None;
            if(stretching) { Field.Pull(site,first6,pulledTo,spot.Yaw*HomeFitting.Turn,no && spread); return; }
            // Only the corner that it would begin at, turned towards where the look goes on.
            float yaw=spot.Yaw*HomeFitting.Turn;
            Field.Pull(site,first6,first6+PadWork.Turned(Vector2.one*.8f,yaw),yaw,false);
        }

        void DrawCharger(in Matrix4x4 frame,bool no)
        {
            for(int i=0;i<RobotCrew.Many;i++)
            {
                var at=RobotPlan.Bay(spot,i);
                Field.Preview(HomeParts.Part.Robot,frame*Matrix4x4.TRS(new Vector3(at.x,spot.Position.y,at.y),spot.Rotation,Vector3.one),no);
            }
        }

        // How long two robots take, for the glass of the tool.
        internal string Minutes => Aimed && site!=null && Served(site,spot,out float way)?$"  {Max(1,RoundToInt(RobotPlan.Minutes(null,way)))} min":"";

        // Both lines on the card for the two of them. Null leaves them as they are.
        string CardOf(HomeFitting f) => Paving?$"Pad 6 x 6 m    {PadWork.Plates} crates{(Aimed && site!=null && Served(site,f,out float way)?$"    about {Max(1,RoundToInt(RobotPlan.Minutes(null,way)))} min":"")}":
            $"Two robots and their charger    {HomeShape.Kg(HomeKind.Charger)} kg";
        string NoteOf()
        {
            if(!Aimed) return Paving?"Aim at open ground to draw a pad":"Aim at open ground to place the pair. Choose Pad to give them work";
            if(Paving)
            {
                if(!stretching) return Served(site,spot,out _)?"Hold and pull the square out from this corner":"Hold and pull the square out. Robots come from a charger within 60 m";
                if(!spread) return "Pull it out to 6 x 6 m";
                if(Why==HomeRefusal.Steep) return "The ground is too uneven here";
                if(Why!=HomeRefusal.None) return HomeLedger.Explain(Why);
                int crates=Stock/Items.KitKg;
                return crates<PadWork.Plates?$"{crates} of {PadWork.Plates} crates are here. They can start anyway":Served(site,spot,out _)?"Let go, and the robots begin":"No robots here yet. Let go to leave the outline";
            }
            if(Why==HomeRefusal.Far) return "More than 60 m from your home";
            if(Why==HomeRefusal.Steep) return "Needs a level place";
            if(Why!=HomeRefusal.None) return HomeLedger.Explain(Why);
            return $"Set within {HomeLedger.Hose} m of your ship or powered home. Then choose Pad and drag a square";
        }
    }
}
