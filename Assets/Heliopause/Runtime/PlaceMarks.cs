using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Named places seen from the ground. The followed one keeps the full
    // marker with its cue at the edge of the view. The rest stay quiet: only
    // the nearest few, outdoors, and only where they really are on screen.
    public sealed partial class Instruments
    {
        const int QuietPlaces=6;
        const float QuietReach=5000, Arrived=5;
        readonly List<(float metres,Landmark place,string owner)> around=new();
        readonly List<Rect> placeTags=new();

        // A point over the ground at a place, in the frame the camera uses.
        Vector3 PlacePoint(double latitude,double longitude,float lift) => PlacePoint(game,latitude,longitude,lift);

        internal static Vector3 PlacePoint(Expedition game,double latitude,double longitude,float lift)
        {
            double east=latitude*OceanWorld.Radius,north=longitude*OceanWorld.Radius;
            // Anchor open-water marks at mean sea level, independent of wave phase.
            float height=Mathf.Max(OceanWorld.Height(east,north),OceanWorld.Waterline(east,north)-OpenOcean.Draft)+lift;
            var offset=SurfaceOffset(game,east,north,height);
            if(game.Seat!=Expedition.Station.Helm && !game.InOrbit && !game.Hovering)
            {
                // Walks and rides happen on the flat grid beside the ship, so
                // the marker has to use the same grid all the way.
                var grid=new Vector2((float)((latitude-game.Latitude)*OceanWorld.Radius),
                    (float)(Math.IEEERemainder(longitude-game.SurfaceAngle,2*Math.PI)*OceanWorld.Radius));
                if(grid.sqrMagnitude<Expedition.GridReach*Expedition.GridReach)
                    offset=new Vector3(grid.x,height-game.Local.Position.y,grid.y);
            }
            return Quaternion.Inverse(game.Rotation)*offset;
        }

        // The cable in hand owns the last turn even without a pinned workshop quest.
        void CableMark(float w,float h,float scale)
        {
            if(game.Home.Carried is not HomeSite site || !game.Outside || !Inventory.OnFoot(game) ||
                !CanShowPin() || game.InOrbit || game.Home.HighPort(site) ||
                questWorkshop==site && visorPlan.Stage==QuestStage.Stow ||
                !game.Home.CableTarget(site,out var port,out int ship)) return;
            // Leave the detour around Swift to CarryPrompt. Never point through the hull.
            if(ship==game.FreightPeer && game.Crew?.Visiting!=true && game.Hull==ShipType.Swift &&
                game.transform.position.x>game.Hull.Port.Contact.x) return;
            if(game.CableReadyToConnect==site) return;
            game.Home.Locate(site,out var at,out var facing);
            var mark=DrawPin(w,h,scale,at+facing*port,"Ship socket",Brass,top:178,iconOnly:true);
            placeTags.Add(mark.icon);
        }

        void DrawFollowed(float w,float h,float scale,(Rect icon,Rect caption) freight,Rect navigation)
        {
            placeTags.Clear();
            depositsDrawn.Clear();
            placeTags.Add(freight.icon);
            placeTags.Add(freight.caption);
            placeTags.Add(navigation);
            if(questCard.width>0) placeTags.Add(questCard);
            int beforeQuest=placeTags.Count;
            CableMark(w,h,scale);
            if(LumenMark(w,h,scale) || QuestBoarding(w,h,scale)) return;
            int world=OceanWorld.World,index=game.Map.GuidanceIndex(world);
            var guide=game.SurfaceGuide;
            bool visible=SurfacePin(out var point);
            float distance=visible?Vector3.Distance(point,game.eyes.transform.position):0;
            bool near=distance<22 || guide?.Kind!=PlaceKind.Home;
            if(near && questCard.width>0 && visorPlan.Stage!=QuestStage.Stow && (visorQuest==Quest.Room || visorPlan.Machine==HomeKind.Furnace && visorPlan.Stage==QuestStage.Place) && !game.QuestDone(visorQuest))
                PlacementMark(w,h,scale);
            if(questCard.width>0 && visorPlan.Stage==QuestStage.Stow)
            {
                if(questWorkshop!=null) WorkshopMark(questWorkshop,w,h,scale);
            }
            else if(questCard.width>0 && !game.QuestDone(visorQuest) && (visorQuest==Quest.Iron || visorPlan.Gather==Matter.Iron ||
                !game.Outside && visorSite!=null && visorPlan.Stage!=QuestStage.Supplies && visorQuest is Quest.Power or Quest.Furnace or Quest.Steel))
                ExitOrIronMark(w,h,scale);
            else if(questCard.width>0 && visorPlan.Stage is QuestStage.PickBox or QuestStage.LowerBox && !game.QuestDone(visorQuest))
                BoxMark(w,h,scale);
            else if(questCard.width>0 && visorPlan.Oil!=OilTarget.None && !game.QuestDone(visorQuest))
                OilMark(w,h,scale);
            else if(questWorkshop!=null && (near || visorPlan.Stage==QuestStage.Stow)) WorkshopMark(questWorkshop,w,h,scale);
            else if(questCard.width>0 && visorPlan.Machine is HomeKind.Printer or HomeKind.Table or HomeKind.Chair or HomeKind.OilTank &&
                !game.QuestDone(visorQuest)) PrinterOrFurnitureMark(w,h,scale);
            else QuestHelm(w,h,scale);
            bool localQuest=placeTags.Count>beforeQuest;
            Landmark? labeledOre=null;
            (Rect icon,Rect caption) oreMark=default;
            // Reaching a vein still leaves the walker looking for the exact patch to dig.
            bool digging=guide?.Kind==PlaceKind.Ore && Inventory.OnFoot(game);
            if(visible && !localQuest && (digging || distance>Arrived) && guide is Landmark place)
            {
                var tint=Landmark.Tint(place.Kind);
                if(place.Kind is PlaceKind.Home or PlaceKind.Ship)
                    tint.a=Mathf.InverseLerp(Arrived,16,distance);
                var (icon,caption)=DrawPin(w,h,scale,point,place.Label,tint,freight,navigation,place.Kind);
                placeTags.Add(icon);
                placeTags.Add(caption);
                if(place.Kind==PlaceKind.Ore)
                {
                    if(game.Hull==ShipType.Swift && !game.Exterior) oreMark=(icon,caption);
                    if(caption.width>0 || icon.width>0 && OreIconOnly(icon.center,w,h,place.Label))
                        labeledOre=place;
                }
            }
            bool pilot=game.Seat==Expedition.Station.Helm;
            if(CanShowPin() && !game.Route.InTransitSpace && !game.InOrbit &&
                (pilot || game.Outside && Inventory.OnFoot(game)))
            {
                if(pilot) GridHomes(w,h);
                ScanMarks(w,h,scale,pilot,labeledOre,oreMark);
            }
            if(CanShowPin() && game.ReturnMark is Landmark back &&
                (localQuest || guide is not Landmark lead || !StarMap.SameAnchor(lead,back)))
            {
                var target=PlacePoint(back.Latitude,back.Longitude,pilot?0:2);
                if(Vector3.Distance(target,game.eyes.transform.position)>16)
                    placeTags.Add(DrawPin(w,h,scale,target,back.Name,Landmark.Tint(back.Kind),freight,navigation,back.Kind,quiet:true).icon);
            }
            if(CanShowPin() && !game.Route.InTransitSpace && !game.InOrbit &&
                (game.Seat==Expedition.Station.Riding?game.Mounted?.Inside==false:game.Outside && Inventory.OnFoot(game)))
                DrawAround(w,h,scale,index);
            else if(game.Seat==Expedition.Station.Helm && !game.Exterior && !game.InOrbit && CanShowPin()) DrawAround(w,h,scale,index,true);
        }

        // Followed and selected marks get first choice, then the nearest.
        // Group only equal signs, in screen space like the glowing scan labels.
        readonly List<(int sign,Vector2 at)> depositsDrawn=new();
        bool RepeatDeposit(Vector2 pin,PlaceKind kind,string name)
        {
            int sign=DepositSigns.Column(kind,name);
            if(sign<Landmark.Kinds) return false;
            foreach(var other in depositsDrawn)
                if(other.sign==sign && (other.at-pin).sqrMagnitude<96*96) return true;
            depositsDrawn.Add((sign,pin));
            return false;
        }

        // The sign of the ore the quest asks for, or -1 when it asks for none.
        // First iron and Find graphite can give a plain instruction on foot.
        Matter SoughtOre => visorQuest switch
        {
            Quest.Iron=>Matter.Iron,
            Quest.Graphite=>Matter.Graphite,
            _=>visorPlan.Gather
        };
        int SoughtSign => game.QuestsHidden || visorQuest!=game.QuestPin || game.QuestDone(visorQuest) ||
            SoughtOre==Matter.Air?-1:DepositSigns.Column(PlaceKind.Ore,Crafting.Plain(SoughtOre));

        // Other finds step back while the quest names an ore, and come forward when looked at.
        bool Subdued(PlaceKind kind,string name)
        {
            int sign=DepositSigns.Column(kind,name),sought=SoughtSign;
            return sought>=0 && sign>=Landmark.Kinds && sign!=sought;
        }

        static float Gaze(Vector2 at,float w,float h) =>
            Mathf.Lerp(.9f,.5f,Mathf.InverseLerp(50,140,Vector2.Distance(at,new Vector2(w*.5f,h*.5f))));

        bool QuietMark(Vector2 pin,float w,float h,float metres,string name,PlaceKind kind,Color tint)
        {
            var sign=new Rect(pin.x-10,pin.y-10,20,20);
            if(StarMap.Overlaps(placeTags,sign) || RepeatDeposit(pin,kind,name)) return false;
            var center=new Vector2(w*.5f,h*.5f);
            ConsiderMark(pin,center,metres,name,tint);
            if((pin-center).sqrMagnitude<18*18) return true;
            placeTags.Add(sign);
            bool subdued=Subdued(kind,name);
            tint.a=subdued?.4f:.55f;
            game.Map.Signs.Draw(pin,subdued?13:17,kind,tint,name);
            return true;
        }

        // From the helm only what waits to be fetched.
        const float Lost=40;
        readonly Dictionary<(string,string),string> pairs=new();
        void DrawAround(float w,float h,float scale,int skip,bool helm=false)
        {
            around.Clear();
            if(!game.Standing(out int world,out double lat,out double lon)) return;
            void Consider(in Landmark place,string owner)
            {
                float metres=Expedition.Course(game,lat,lon,place.Latitude,place.Longitude).magnitude;
                // An outcrop is marked to the very spot, for it may lie under grass or snow.
                if(metres<QuietReach && metres>(place.Kind==PlaceKind.Ore?1.2f:Arrived)) around.Add((metres,place,owner));
            }
            foreach(var (on,place,_) in game.Strays())
            {
                if(on!=world || game.Map.Marked(world,place)>=0 ||
                    Expedition.Course(game,lat,lon,place.Latitude,place.Longitude).sqrMagnitude<Lost*Lost) continue;
                // What stands together shares one sign.
                int with=around.Count-1;
                while(with>=0 && Avionics.SiteVector(world,around[with].place.Latitude,around[with].place.Longitude,place.Latitude,place.Longitude).sqrMagnitude>15*15) with--;
                if(with<0) { Consider(place,null); continue; }
                var (metres,first,_)=around[with];
                if(!pairs.TryGetValue((first.Name,place.Name),out string both)) pairs[(first.Name,place.Name)]=both=first.Name+", "+place.Name;
                first.Name=both;
                around[with]=(metres,first,null);
            }
            for(int i=0;i<game.Map.SurfacePinCount(world) && !helm;i++) if(i!=skip) Consider(game.Map.Place(world,i).SavedMark,null);
            // Shared places outside the party get one sign under the gaze.
            // Reject other bearings before paying to sample the terrain.
            (float metres,Landmark place,string owner) looked=default;
            if(!helm && game.Crew?.Active==true && game.Crew.Get<CrewPlaces>() is CrewPlaces crew)
            {
                var forward=game.Rotation*game.eyes.transform.forward;
                var bearing=new Vector2(forward.x,forward.z).normalized;
                foreach(var (owner,place,party) in crew.On(world))
                {
                    if(game.Map.Known(world,place)) continue;
                    if(party) { Consider(place.SavedMark,owner); continue; }
                    var delta=Expedition.Course(game,lat,lon,place.Latitude,place.Longitude);
                    float metres=delta.magnitude;
                    if(metres<=Arrived || metres>=QuietReach || looked.owner!=null && metres>=looked.metres ||
                        Vector2.Dot(bearing,delta)<.96f*metres) continue;
                    var p=game.eyes.WorldToViewportPoint(PlacePoint(place.Latitude,place.Longitude,2));
                    if(p.z>0 && new Vector2((p.x-.5f)*w,(p.y-.5f)*h).sqrMagnitude<=52*52)
                        looked=(metres,place.SavedMark,owner);
                }
            }
            around.Sort((a,b)=>a.metres.CompareTo(b.metres));
            if(looked.owner!=null) around.Insert(0,looked);
            for(int i=0;i<Mathf.Min(around.Count,QuietPlaces);i++)
            {
                // Only the few that are drawn pay for a look at the terrain.
                var (metres,place,owner)=around[i];
                var point=PlacePoint(place.Latitude,place.Longitude,2);
                if(game.eyes.transform.InverseTransformPoint(point).z<=0) continue;
                Vector2 pin=game.eyes.WorldToScreenPoint(point)/scale;
                pin.y=h-pin.y;
                if(pin.x<24 || pin.x>w-24 || pin.y<66 || pin.y>(helm?h*.58f:h-146)) continue;
                // Dim until looked at, so a settled valley does not glow.
                float gaze=1-Mathf.Clamp01((Mathf.Abs(pin.x-w*.5f)-60)/160);
                var tint=Landmark.Tint(place.Kind);
                tint.a=Mathf.Lerp(.62f,.95f,gaze);
                var sign=new Rect(pin.x-11,pin.y-11,22,22);
                if(Inventory.OnFoot(game))
                {
                    QuietMark(pin,w,h,metres,place.Label,place.Kind,tint);
                    continue;
                }
                if((pin-new Vector2(w*.5f,h*.5f)).sqrMagnitude<18*18 ||
                    StarMap.Overlaps(placeTags,sign) || RepeatDeposit(pin,place.Kind,place.Label)) continue;
                game.Map.Signs.Draw(pin,21,place.Kind,tint,place.Label);
                placeTags.Add(sign);
                // Name, owner and distance are drawn apart, so that a changing
                // distance does not join a new line of text every frame.
                string range=StarMap.Range(metres);
                face.fontSize=13;
                float name=StarMap.Measure(face,place.Label)+14,by=owner==null?0:StarMap.Measure(face,owner)+14;
                float width=name+by+StarMap.Measure(face,range)+18;
                var tag=new Rect(Mathf.Clamp(pin.x-width*.5f,8,w-width-8),pin.y+14,width,23);
                if(tag.Overlaps(new Rect(w*.5f-18,h*.5f-18,36,36)) || StarMap.Overlaps(placeTags,tag)) continue;
                placeTags.Add(tag);
                var back=panel;
                back.a*=.85f*tint.a;
                Fill(tag.x,tag.y,tag.width,tag.height,back);
                Text(tag.x+9,tag.y-3,place.Label,13,tint,width);
                if(owner!=null) Text(tag.x+9+name,tag.y-3,owner,13,frost,width);
                Text(tag.x+9+name+by,tag.y-3,range,13,tint,width);
            }
        }
    }

    public sealed partial class Avionics
    {
        // The other places within the chart's range, the nearest with a name.
        void PlaceMarks(Panel p,Vector2 centre,float heading)
        {
            int world=OceanWorld.World,count=game.Map.SurfacePinCount(world);
            int nearest=-1;
            float closest=88;
            Vector2 At(int i)
            {
                var place=game.Map.Place(world,i);
                return TerrainChart.Relative(SiteVector(world,game.Latitude,game.SurfaceAngle,place.Latitude,place.Longitude),heading)*(96/chart.Range);
            }
            for(int i=0;i<count;i++)
            {
                float d=At(i).magnitude;
                if(i==game.Map.GuidanceIndex(world) || d>=closest || d<9) continue;
                closest=d;
                nearest=i;
            }
            for(int i=0;i<count;i++)
            {
                var at=At(i);
                if(i==game.Map.GuidanceIndex(world) || at.sqrMagnitude>88*88) continue;
                var place=game.Map.Place(world,i).SavedMark;
                var tint=Landmark.Tint(place.Kind);
                DepositSigns.Plot(p,centre+at,5.5f,1.8f,tint,place.Kind,place.Name);
                if(i==nearest) p.Text(centre.x+at.x,centre.y+at.y-19,place.Label.ToUpperInvariant(),12,tint,true,74);
            }
        }
    }
}
