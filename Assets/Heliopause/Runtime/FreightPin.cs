using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        // Match Orbit.Local at altitude and the metre grid of the terrain tiles near the ship.
        internal static Vector3 SurfaceOffset(Expedition ship,double east,double north,float ground)
        {
            double r=OceanWorld.Radius;
            double a=ship.Latitude,b=east/r,lon=north/r-ship.SurfaceAngle;
            double x=(b-a)*r,z=Math.IEEERemainder(lon,2*Math.PI)*r;
            float height=ship.InOrbit?ship.Altitude:ship.Local.Position.y;
            var grid=new Vector3((float)x,ground-height,(float)z);
            float blend=Mathf.InverseLerp(1000,4000,(float)Math.Sqrt(x*x+z*z));
            if(blend==0) return grid;
            double radial=r+ground,plane=radial*Math.Cos(b)*Math.Cos(lon),axis=radial*Math.Sin(b);
            var delta=new Vector3((float)(axis*Math.Cos(a)-plane*Math.Sin(a)),
                (float)(axis*Math.Sin(a)+plane*Math.Cos(a)-r-height),
                (float)(radial*Math.Cos(b)*Math.Sin(lon)));
            return Vector3.Lerp(grid,delta,blend);
        }

        bool CanShowPin(bool allowBunk=false)
        {
            if(game.pointer.MapFocused || game.Pack.Scoped || game.Pack.Scanner.Aiming ||
                game.ChangingSeat || game.Route.Active || game.Route.Assisting) return false;
            if(game.Seat==Expedition.Station.Helm)
                return game.Power.Live && game.systems.IsOn("Instruments");
            return game.Seat==Expedition.Station.Riding || Inventory.OnFoot(game) || allowBunk && game.Seat==Expedition.Station.Berth;
        }

        public bool SurfacePin(out Vector3 point)
        {
            point=default;
            if(!CanShowPin() || game.Route.InTransitSpace ||
                game.SurfaceGuide is not Landmark guide) return false;
            bool ground=game.Seat==Expedition.Station.Helm || guide.Kind==PlaceKind.Ore && Inventory.OnFoot(game);
            point=PlacePoint(guide.Latitude,guide.Longitude,ground?0:2);
            if(guide.Kind==PlaceKind.Ore && Inventory.OnFoot(game))
                point=game.Cutter.OrePin(point,guide.Name);
            return true;
        }

        string PinText(string label,float range)
        {
            string distance=range<1000?$"{range:0} m":$"{range*.001f:N1} km";
            if(range>=1000 && game.Seat==Expedition.Station.Helm) distance="Direct "+distance;
            return label+"    "+distance;
        }

        // The quest card repeats the caption of the mark it follows, so that a
        // second find of the same ore cannot be taken for the one it means.
        string OreLead(Matter ore)
        {
            if(ore==Matter.Air || game.SurfaceGuide is not { Kind:PlaceKind.Ore } mark || mark.Name!=Crafting.Plain(ore) ||
                !SurfacePin(out var point)) return "";
            float range=Vector3.Distance(point,game.eyes.transform.position);
            return range>Arrived?PinText(mark.Label,range):"";
        }

        // With a case in hand under a ship with slings: where it hangs up.
        public bool SlingPin(out Vector3 point)
        {
            point=default;
            if(questCard.width>0 && visorQuest==Quest.Copper && !game.QuestDone(visorQuest) &&
                visorPlan.Stage!=QuestStage.HangBox) return false;
            return CanShowPin() && Inventory.OnFoot(game) && game.Freight?.CarriedBy(game.FreightPeer)!=null &&
                game.SlingPoint(out point);
        }

        (float range,string name,Color tint,Vector2 pin) aimedMark;

        // All types of ground mark compete for one caption inside the aim circle.
        void ConsiderMark(Vector2 pin,Vector2 center,float range,string name,Color tint)
        {
            if((pin-center).sqrMagnitude<=52*52 && range<aimedMark.range)
                aimedMark=(range,name,tint,pin);
        }

        void DrawPins(float w,float h,float scale)
        {
            aimedMark=(float.PositiveInfinity,null,default,default);
            using var type=Printed();
            Rect navigation=default;
            var card=game.pointer.Card;
            if(game.Seat==Expedition.Station.Helm && !game.Exterior && card.width>0)
                navigation=new Rect(card.x/scale,h-card.yMax/scale,card.width/scale,card.height/scale);
            (Rect icon,Rect caption) sling=default;
            // Until its own use prompt takes over.
            if(SlingPin(out var point) && !game.AimingAtFreight(game.Freight.CarriedBy(game.FreightPeer).Slot))
                sling=DrawPin(w,h,scale,point,"SLINGS",water,default,navigation,keepLabel:true);
            if(game.Satellites.Count>0 && CanShowPin())
            {
                const float nearby=10000;
                foreach(var satellite in game.Satellites)
                {
                    var path=satellite.Path;
                    if(satellite.Lost || path.World!=OceanWorld.World) continue;
                    Vector3 offset=game.InOrbit
                        ? game.Path.Local(satellite.PositionNow-game.Path.RelativePosition)
                        : SurfaceOffset(game,path.Latitude*OceanWorld.Radius,path.Angle*OceanWorld.Radius,(float)path.Altitude);
                    var at=Quaternion.Inverse(game.Rotation)*offset;
                    if((at-game.eyes.transform.position).sqrMagnitude<=nearby*nearby)
                        DrawPin(w,h,scale,at,satellite.Readout,satellite.Transmitting?water:amber,sling,navigation,top:90);
                }
            }
            Rock(w,h,scale,sling);
            DrawFollowed(w,h,scale,sling,navigation);
            if(aimedMark.name!=null)
            {
                string label=aimedMark.name+"    "+StarMap.Range(aimedMark.range);
                face.fontSize=15;
                float width=StarMap.Measure(face,label)+28;
                // Keep the caption next to its own sign, on the side away from the reticle.
                var pin=aimedMark.pin;
                // WalkingAction draws its line just below the aim, over the pins. Lift the name above it.
                bool line=Inventory.OnFoot(game) && !game.CallingShip && (game.Target??game.Prompt).Length>0;
                float Clear(float y) => line && y<h*.5f+46 && y+32>h*.5f+12?h*.5f-48:y;
                var box=new Rect(pin.x-width*.5f,Clear(pin.y+(pin.y<=h*.5f?-50:18)),width,32);
                if(StarMap.Overlaps(placeTags,box))
                {
                    box.x=pin.x+(pin.x<=w*.5f?-width-18:18);
                    box.y=Clear(pin.y-16);
                    if(StarMap.Overlaps(placeTags,box)) return;
                }
                placeTags.Add(box);
                VisorStrip(box);
                Text(box.x,box.y+1,label,15,aimedMark.tint,width,true,literal:true);
            }
        }

        // Leads to a belt that a scan has found, then to its nearest great rock.
        void Rock(float w,float h,float scale,(Rect icon,Rect caption) freight)
        {
            var belt=game.Debris;
            if(game.Seat!=Expedition.Station.Helm || !CanShowPin() || !game.InOrbit || belt.Anchored) return;
            var target=belt.Beacon??belt.Great;
            if(target is { } at)
                DrawPin(w,h,scale,Quaternion.Inverse(game.Rotation)*at,belt.Beacon.HasValue?"RUBBLE BELT":"GREAT ROCK",amber,freight);
        }

        void PinOutline(Vector2 pin,Vector2 direction,Color accent,bool edge,bool diamond,float size=1)
        {
            var old=GUI.matrix;
            float angle=edge?Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg:0;
            GUI.matrix=old*Matrix4x4.TRS(pin,Quaternion.Euler(0,0,angle+45),new Vector3(size,size,1));
            for(int i=0;i<2 && (edge || diamond);i++)
            {
                float t=i==0?4:2;
                Color ink=i==0?CabinLight.Alpha(panel,panel.a*accent.a):accent;
                Fill(-7,-7-t*.5f,14+t*.5f,t,ink);
                Fill(7-t*.5f,-7,t,14,ink);
                if(edge) continue;
                Fill(-7-t*.5f,-7,t,14,ink);
                Fill(-7-t*.5f,7-t*.5f,14+t*.5f,t,ink);
            }
            GUI.matrix=old;
        }

        // Swift's two screens rise independently into view as the pilot looks down.
        // Reserve the bezel above either screen under the full width of the label.
        float SwiftBrow(float left,float right,float h,float scale,float bottom)
        {
            foreach(var screen in ShipPlan.Load(ShipType.Swift.Plan).screens)
            {
                float xMin=float.PositiveInfinity,xMax=float.NegativeInfinity,yMin=float.PositiveInfinity;
                for(int i=0;i<4;i++)
                {
                    var corner=screen.center+screen.right*((i&1)-.5f)*screen.width+
                        screen.up*((i>>1)-.5f)*screen.height;
                    var p=game.eyes.WorldToScreenPoint(corner);
                    if(p.z<=0) continue;
                    xMin=Mathf.Min(xMin,p.x/scale);
                    xMax=Mathf.Max(xMax,p.x/scale);
                    yMin=Mathf.Min(yMin,h-p.y/scale);
                }
                if(left<xMax+16 && right>xMin-16) bottom=Mathf.Min(bottom,yMin-32);
            }
            return bottom;
        }

        // Project the 104 x 64 mm face from ToolCasting.Readout with the moving hand.
        Rect ToolGlass(float h,float scale)
        {
            if(game.Exterior || game.Tools?.Current!=Inventory.Tool.Grip) return default;
            var screen=game.Tools.InHand.Screen;
            Vector2 low=Vector2.positiveInfinity,high=Vector2.negativeInfinity;
            for(int i=0;i<4;i++)
            {
                var corner=new Vector3((i&1)==0?-.052f:.052f,i<2?-.032f:.032f,0);
                var p=game.eyes.WorldToScreenPoint(screen.TransformPoint(corner));
                if(p.z<=0) return default;
                var at=new Vector2(p.x/scale,h-p.y/scale);
                low=Vector2.Min(low,at);
                high=Vector2.Max(high,at);
            }
            return Rect.MinMaxRect(low.x-8,low.y-8,high.x+8,high.y+8);
        }

        // Centre of the 52 mm post along Swift's curved nose, in deck space.
        // Sample the loft in Tools/Blender/swift/ship.py, halfway through the clamp.
        static readonly Vector3[] SwiftPost={
            new(0,-.55f,3.55f),new(0,-.14f,4.05f),new(0,.15f,4.31f),
            new(0,.40f,4.40f),new(0,.69f,4.43f),new(0,.98f,4.40f),
            new(0,1.24f,4.31f),new(0,1.64f,4.05f),new(0,2,3.56f),new(0,2.34f,2.75f)
        };

        bool ClearSwiftPost(ref Rect box,float w,float h,float scale)
        {
            float left=w,right=0;
            // Include clamp depth and a little air on both sides of the post.
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 a=default;
                foreach(var point in SwiftPost)
                {
                    var b=game.eyes.WorldToScreenPoint(point+Vector3.right*(side*.055f));
                    b.x/=scale;
                    b.y=h-b.y/scale;
                    if(a.z>0 && b.z>0 && Mathf.Min(a.y,b.y)<=box.yMax && Mathf.Max(a.y,b.y)>=box.y)
                    {
                        float x0=Mathf.Lerp(a.x,b.x,Mathf.InverseLerp(a.y,b.y,box.y));
                        float x1=Mathf.Lerp(a.x,b.x,Mathf.InverseLerp(a.y,b.y,box.yMax));
                        left=Mathf.Min(left,Mathf.Min(x0,x1));
                        right=Mathf.Max(right,Mathf.Max(x0,x1));
                    }
                    a=b;
                }
            }
            if(box.x<right && box.xMax>left)
            {
                float port=left-box.width,starboard=right;
                bool fitsPort=port>=8, fitsStarboard=starboard+box.width<=w-8;
                if(!fitsPort && !fitsStarboard) return false;
                box.x=fitsPort && (!fitsStarboard || box.x-port<starboard-box.x)?port:starboard;
            }
            return box.yMax<=SwiftBrow(box.x,box.xMax,h,scale,h)+16;
        }

        void GraphiteFlag(Vector2 pin,Rect flag,string text,int letters,bool right)
        {
            float line=pin.y-flag.yMax;
            Fill(pin.x-2,flag.yMax,4,line,panel);
            Fill(pin.x-1,flag.yMax,2,line,amber);
            GUI.DrawTexture(new Rect(pin.x-6,pin.y-6,12,12),Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,panel,0,6);
            GUI.DrawTexture(new Rect(pin.x-4,pin.y-4,8,8),Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,amber,0,4);
            VisorStrip(flag);
            Fill(right?flag.x:flag.xMax-4,flag.y,4,flag.height,amber);
            Text(flag.x,flag.y-1,text,letters,frost,flag.width,true,height:flag.height);
        }

        internal static bool SmallHome(bool onFoot,bool secondary,Vector3 ray) =>
            onFoot && (secondary || ray.z>=ray.magnitude*Mathf.Cos(3*Mathf.Deg2Rad));

        (Rect icon,Rect caption) DrawPin(float w,float h,float scale,Vector3 point,string label,Color accent,
            (Rect icon,Rect caption) freight=default,Rect navigation=default,PlaceKind? sign=null,float top=65,bool selectedOre=false,bool quiet=false,bool keepLabel=false,bool iconOnly=false)
        {
            var cam=game.eyes;
            var ray=cam.transform.InverseTransformPoint(point);
            float range=ray.magnitude;
            if(!float.IsFinite(range) || range<.25f) return default;
            Vector2 center=new(w*.5f,h*.5f);
            Vector2 direction=new(ray.x,-ray.y);
            var projected=cam.WorldToScreenPoint(point);
            Vector2 pin=new(projected.x/scale,h-projected.y/scale);
            bool pilot=game.Seat==Expedition.Station.Helm;
            // Keep a below-screen cue above the physical controls.
            float bottom=pilot?(game.Exterior?h-97:h*.58f):h-143;
            // The call strip starts at h-147 and is drawn over the pins.
            if(keepLabel && game.CallingShip) bottom=h-170;
            // Leave the whole return arrow above the build panel. The caption flips above it.
            bool returning=sign is PlaceKind.Home or PlaceKind.Ship;
            if(returning && Inventory.OnFoot(game) && game.Build?.Active==true)
                bottom=Mathf.Min(bottom,BuildPanelTop(h)-22);
            bool edge=ray.z<=0 || pin.x<108 || pin.x>w-108 || pin.y<top || pin.y>bottom;
            if(edge)
            {
                // A place astern needs a turn cue. Projecting its height onto the
                // short strip above the controls can make it look straight ahead.
                if(pilot && !game.Exterior && sign.HasValue && ray.z<=0)
                    direction=ray.x<0?Vector2.left:Vector2.right;
                if(direction.sqrMagnitude<1e-6f) direction=Vector2.right;
                float span=Mathf.Max(Mathf.Abs(direction.x)/(center.x-108),
                    Mathf.Abs(direction.y)/(direction.y<0?center.y-top:bottom-center.y));
                pin=center+direction/span;
            }
            // A target behind the top-left quest card gets a bearing arrow
            // where the sight line first meets the card from the reticle.
            if(questCard.Overlaps(new Rect(pin.x-16,pin.y-16,32,32)))
            {
                var delta=center-pin;
                float right=(center.x-questCard.xMax-20)/delta.x;
                float below=(center.y-questCard.yMax-20)/delta.y;
                pin=center-delta*Mathf.Min(right,below);
                edge=true;
            }
            var glass=returning?ToolGlass(h,scale):default;
            // Keep the bearing. Stop at the near side of the lower-right display,
            // leaving room for the arrow and the small ship or home behind it.
            if(glass.Overlaps(new Rect(pin.x-16,pin.y-16,32,32)))
            {
                var delta=pin-center;
                float left=Mathf.InverseLerp(center.x,pin.x,glass.xMin-20);
                float above=Mathf.InverseLerp(center.y,pin.y,glass.yMin-20);
                pin=center+delta*Mathf.Max(left,above);
                edge=true;
            }
            bool Obstructed(Rect area) => area.Overlaps(freight.icon) || area.Overlaps(freight.caption) ||
                area.Overlaps(navigation) || area.Overlaps(questCard) || area.Overlaps(glass) ||
                returning && area.Overlaps(new Rect(center.x-6,center.y-6,12,12));
            // DrawFollowed already makes Home secondary when a quest has its own mark.
            bool smallHome=sign==PlaceKind.Home && SmallHome(Inventory.OnFoot(game),quiet,ray);
            if(quiet || smallHome)
            {
                // Leave the dot visible even when looking straight home.
                if(smallHome && (pin-center).sqrMagnitude<20*20) pin.y=center.y-20;
                var box=new Rect(pin.x-10,pin.y-10,20,20);
                if(StarMap.Overlaps(placeTags,box) || (pin-center).sqrMagnitude<20*20) return default;
                game.Map.Signs.Draw(pin,18,sign.Value,accent);
                return (box,default);
            }
            // A full ship or home sign is 30 wide. Leave the dot clear,
            // and let the caption try the opposite side if it crosses the aim.
            if(returning && !edge && (pin-center).sqrMagnitude<24*24) pin.y=center.y-24;
            // Keep the name and range on the followed ore until the reticle takes over.
            bool walking=Inventory.OnFoot(game) && !returning && !keepLabel &&
                (sign!=PlaceKind.Ore || !edge && (pin-center).sqrMagnitude<=52*52);
            string text=null;
            float width=0;
            bool sought=sign==PlaceKind.Ore && DepositSigns.Column(PlaceKind.Ore,label)==SoughtSign;
            int letters=sought?16:14;
            if(!walking && !iconOnly)
            {
                text=PinText(label,range);
                face.fontSize=letters;
                width=face.CalcSize(new GUIContent(text)).x+24;
            }
            bool swiftOre=selectedOre && pilot && !game.Exterior && game.Hull==ShipType.Swift;
            if(swiftOre)
            {
                float left=Mathf.Clamp(pin.x-width*.5f,8,w-width-8);
                bottom=SwiftBrow(left,left+width,h,scale,bottom);
                if(pin.y>bottom)
                {
                    pin.y=bottom;
                    edge=true;
                }
                if(bottom<top) return default;
            }
            // At the edge the arrow takes the place of the sign, so the caption carries it.
            float signed=sought && edge && !walking?22:0;
            width+=signed;
            var icon=new Rect(pin.x-14,pin.y-14,28,28);
            if(Obstructed(icon) || !edge && sign.HasValue && RepeatDeposit(pin,sign.Value,label)) return default;
            if(walking && !edge && !iconOnly)
            {
                ConsiderMark(pin,center,range,label,accent);
                if((pin-center).sqrMagnitude<18*18) return (icon,default);
                accent.a*=.65f;
            }
            // A straight leader keeps the ground position exact. Try the other
            // side of the post before falling back to the ordinary ore sign.
            if(pilot && !game.Exterior && !edge && !iconOnly && sign==PlaceKind.Ore &&
                DepositSigns.Label(label)==Crafting.Plain(Matter.Graphite) && !OreIconOnly(pin,w,h,label))
            {
                float rise=Mathf.Min(120,pin.y-top);
                var stem=new Rect(pin.x-2,pin.y-rise+28,4,rise-28);
                if(rise>=52 && !Obstructed(stem))
                {
                    for(int side=0;side<2;side++)
                    {
                        bool right=side==0;
                        var flag=new Rect(right?pin.x-2:pin.x+2-width,pin.y-rise,width,28);
                        if(flag.x<8 || flag.xMax>w-8 || Obstructed(flag)) continue;
                        var clear=flag;
                        if(game.Hull==ShipType.Swift && (!ClearSwiftPost(ref clear,w,h,scale) || clear.x!=flag.x)) continue;
                        GraphiteFlag(pin,flag,text,letters,right);
                        placeTags.Add(stem);
                        return (icon,flag);
                    }
                }
            }
            PinOutline(pin,direction,accent,edge,sign==null,sought && edge?1.5f:1);
            if(!edge && sign.HasValue) game.Map.Signs.Draw(pin,30,sign.Value,accent,label);
            else if(edge && returning) game.Map.Signs.Draw(pin-direction.normalized*12,19,sign.Value,accent);
            if(iconOnly || walking || sign==PlaceKind.Ore && OreIconOnly(pin,w,h,label)) return (icon,default);
            float y=pin.y+(pin.y>bottom-48?-46:17);
            float x=Mathf.Clamp(pin.x-width*.5f,8,w-width-8);
            var caption=new Rect(x,y,width,28);
            // WalkingAction draws up to two lines just below the reticle.
            // Keep the target exact and lift only its name above the aim.
            if(keepLabel && caption.y<center.y+76 && caption.yMax>center.y-6)
                caption.y=Mathf.Min(pin.y-46,center.y-38);
            if(glass.Overlaps(caption))
            {
                if(pin.y<=glass.yMin) caption.y=pin.y-46;
                else caption.x=pin.x<glass.center.x?glass.xMin-width:glass.xMax;
            }
            // Slide the caption beside the quest before trying the opposite side.
            if(questCard.Overlaps(caption)) caption.x=questCard.xMax+8;
            if((swiftOre && !ClearSwiftPost(ref caption,w,h,scale)) || Obstructed(caption))
            {
                if(swiftOre) caption.x=x;
                caption.y=pin.y+(y>pin.y?-46:17);
                if(caption.y<top-16 || caption.yMax>bottom+16 ||
                    (swiftOre && !ClearSwiftPost(ref caption,w,h,scale)) || Obstructed(caption))
                    return (icon,default);
            }
            VisorStrip(caption,accent.a);
            if(signed>0) game.Map.Signs.Draw(new Vector2(caption.x+20,caption.center.y),20,PlaceKind.Ore,accent,label);
            Text(caption.x+signed,caption.y-1,text,letters,accent,width-signed,true,height:28);
            return (icon,caption);
        }
    }
}
